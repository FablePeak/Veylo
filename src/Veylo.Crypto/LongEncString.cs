using System.Buffers;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Veylo.Crypto;

/// <summary>
/// A whole file as one <see cref="EncString"/> of type 2. It goes through in pieces: the usual way holds the text, its
/// ciphertext, the Base64 and the string of it in memory at once.
/// </summary>
public static class LongEncString
{
    /// <summary>Whole AES blocks and whole groups of three bytes, so that a piece needs no Base64 padding.</summary>
    private const int Piece = 48 * 1024;

    /// <summary>Takes the next part of the encrypted string, which is ASCII.</summary>
    public delegate void Sink(ReadOnlySpan<byte> text, bool isLast);

    /// <param name="write">Writes the text to encrypt.</param>
    public static void Encrypt(SymmetricKeyPair key, Action<Stream> write, Sink sink)
    {
        if (key.IsV2) throw new CryptoException(new CryptoError.CipherFailure());

        using var aes = Aes.Create();
        aes.SetKey(key.EncryptionKey);
        aes.IV = RandomNumberGenerator.GetBytes(16);
        using var hmac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, key.MacKey);
        hmac.AppendData(aes.IV);
        sink(Encoding.ASCII.GetBytes($"2.{Convert.ToBase64String(aes.IV)}|"), isLast: false);
        using (var output = new Base64Output(hmac, sink))
        {
            using var encryptor = aes.CreateEncryptor();
            using var stream = new CryptoStream(output, encryptor, CryptoStreamMode.Write, leaveOpen: true);
            write(stream);
            stream.FlushFinalBlock();
            output.Finish();
        }

        sink(Encoding.ASCII.GetBytes($"|{Convert.ToBase64String(hmac.GetHashAndReset())}"), isLast: true);
    }

    /// <summary>The text. The MAC is compared before anything is decrypted. The caller clears the result.</summary>
    /// <exception cref="CryptoException">It is not an encrypted string, or not of this key.</exception>
    public static ArraySegment<byte> Decrypt(ReadOnlySpan<byte> text, SymmetricKeyPair key)
    {
        if (key.IsV2 || !text.StartsWith("2."u8))
        {
            return EncString.Parse(Encoding.UTF8.GetString(text)).Decrypt(key);
        }

        var body = text[2..];
        Span<Range> parts = stackalloc Range[4];
        var count = 0;
        foreach (var part in body.Split((byte)'|'))
        {
            if (count == 3) throw Malformed();
            parts[count++] = part;
        }

        Span<byte> iv = stackalloc byte[18];
        Span<byte> mac = stackalloc byte[33];
        if (count != 3 || Decoded(body[parts[0]], iv) != 16 || Decoded(body[parts[2]], mac) != 32) throw Malformed();
        iv = iv[..16];

        var encoded = body[parts[1]];
        if (encoded.IsEmpty || encoded.Length % 4 != 0) throw Malformed();
        var length = encoded.Length / 4 * 3 - (encoded[^1] != '=' ? 0 : encoded[^2] == '=' ? 2 : 1);
        var piece = ArrayPool<byte>.Shared.Rent(Piece);
        try
        {
            using (var hmac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, key.MacKey))
            {
                hmac.AppendData(iv);
                for (var rest = encoded; !rest.IsEmpty;) hmac.AppendData(piece, 0, Next(ref rest, piece));
                if (!CryptographicOperations.FixedTimeEquals(hmac.GetHashAndReset(), mac[..32]))
                {
                    throw new CryptoException(new CryptoError.MacMismatch());
                }
            }

            if (length % 16 != 0) throw new CryptoException(new CryptoError.CipherFailure());
            var plain = new byte[length];
            var written = 0;
            using var aes = Aes.Create();
            aes.SetKey(key.EncryptionKey);
            for (var rest = encoded; !rest.IsEmpty;)
            {
                var part = piece.AsSpan(0, Next(ref rest, piece));
                written += aes.DecryptCbc(part, iv, plain.AsSpan(written), rest.IsEmpty ? PaddingMode.PKCS7 : PaddingMode.None);
                part[^16..].CopyTo(iv);
            }

            return new ArraySegment<byte>(plain, 0, written);
        }
        catch (CryptographicException)
        {
            throw new CryptoException(new CryptoError.CipherFailure());
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(piece);
        }
    }

    private static int Next(ref ReadOnlySpan<byte> encoded, byte[] piece)
    {
        var size = Math.Min(encoded.Length, Piece / 3 * 4);
        var written = Decoded(encoded[..size], piece);
        encoded = encoded[size..];
        // Padding before the end would make a short piece.
        return written >= 0 && (encoded.IsEmpty || written == Piece) ? written : throw Malformed();
    }

    /// <summary>How many bytes it is, or -1. White space is refused, as <see cref="Base64Text"/> does.</summary>
    private static int Decoded(ReadOnlySpan<byte> encoded, Span<byte> bytes) =>
        !encoded.ContainsAny(" \t\r\n"u8)
        && Base64.DecodeFromUtf8(encoded, bytes, out var read, out var written) == OperationStatus.Done && read == encoded.Length
            ? written
            : -1;

    private static CryptoException Malformed() => new(new CryptoError.MalformedEncString());

    /// <summary>Takes the ciphertext, adds it to the MAC and passes it on as Base64.</summary>
    private sealed class Base64Output(IncrementalHash hmac, Sink sink) : Stream
    {
        private readonly byte[] _bytes = new byte[Piece];
        private readonly byte[] _text = new byte[Piece / 3 * 4];
        private int _held;

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            hmac.AppendData(buffer);
            while (!buffer.IsEmpty)
            {
                var size = Math.Min(buffer.Length, Piece - _held);
                buffer[..size].CopyTo(_bytes.AsSpan(_held));
                buffer = buffer[size..];
                _held += size;
                if (_held == Piece) Finish();
            }
        }

        public void Finish()
        {
            Base64.EncodeToUtf8(_bytes.AsSpan(0, _held), _text, out _, out var written);
            _held = 0;
            if (written > 0) sink(_text.AsSpan(0, written), isLast: false);
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
