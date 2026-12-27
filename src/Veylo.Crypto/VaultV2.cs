using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Veylo.Crypto;

/// <summary>
/// The definite-length COSE encodings that Bitwarden's SDK writes for V2 accounts: the user key and an Encrypt0
/// message sealed with XAES-256-GCM. The whole protected header (algorithm, content type and key id) has to match
/// before a message is opened.
/// </summary>
internal static class VaultV2
{
    public const int KeyLength = 69;
    public const int KeyIdLength = 16;

    private const int TagSize = 16;
    private const int NonceSize = 24;
    private const int TextPadding = 32;

    /// <summary>The content type, which says what the plaintext is.</summary>
    public enum Format
    {
        Text,
        Binary,
        LegacyKey,
        CoseKey,
        PrivateKey,
        Cbor,
    }

    // -70010, XAES-256-GCM.
    private static ReadOnlySpan<byte> Algorithm => [0x3A, 0, 1, 0x11, 0x79];

    private static ReadOnlySpan<byte> KeyPrefix => [0xA5, 1, 4, 2, 0x50];

    private static ReadOnlySpan<byte> KeyParameters => [3, 0x3A, 0, 1, 0x11, 0x79, 4, 0x84, 3, 4, 5, 6, 0x20, 0x58, 32];

    /// <summary>
    /// A user key: COSE_Key, symmetric, 16-byte kid, encrypt, decrypt, wrap and unwrap, 32 bytes of key and one byte
    /// of Bitwarden's legacy-key padding. The caller clears the secret.
    /// </summary>
    public static (byte[] KeyId, byte[] Secret) ParseKey(ReadOnlySpan<byte> data)
    {
        if (data.Length != KeyLength
            || !data.StartsWith(KeyPrefix)
            || !data[21..].StartsWith(KeyParameters)
            || data[^1] != 1)
        {
            throw new CryptoException(new CryptoError.InvalidKeyLength(data.Length));
        }

        return (data.Slice(KeyPrefix.Length, KeyIdLength).ToArray(), data[^33..^1].ToArray());
    }

    /// <summary>The stored form of a user key, the reverse of <see cref="ParseKey"/>.</summary>
    public static byte[] EncodeKey(ReadOnlySpan<byte> keyId, ReadOnlySpan<byte> secret) =>
        [.. KeyPrefix, .. keyId, .. KeyParameters, .. secret, 1];

    /// <summary>A CBOR byte string: its head, then the bytes.</summary>
    public static byte[] ByteString(ReadOnlySpan<byte> data) => [.. ByteStringHead(data.Length), .. data];

    private static byte[] ByteStringHead(int length)
    {
        if (length < 24)
        {
            return [(byte)(0x40 + length)];
        }

        if (length <= byte.MaxValue)
        {
            return [0x58, (byte)length];
        }

        if (length <= ushort.MaxValue)
        {
            return [0x59, (byte)(length >> 8), (byte)length];
        }

        Span<byte> size = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(size, length);
        return [0x5A, .. size];
    }

    /// <summary>C2SP XAES-256-GCM: the key of one message, from the first half of the nonce. The caller clears it.</summary>
    public static byte[] Subkey(ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce)
    {
        if (key.Length != 32 || nonce.Length != NonceSize)
        {
            throw Malformed();
        }

        var keyCopy = key.ToArray();
        Span<byte> first = stackalloc byte[16];
        Span<byte> subkeyOfCmac = stackalloc byte[16];
        Span<byte> input = stackalloc byte[16];
        try
        {
            using var aes = Aes.Create();
            aes.Key = keyCopy;
            aes.EncryptEcb(new byte[16], first, PaddingMode.None);

            // K1 of CMAC: the block shifted left by one bit, with 0x87 folded in when a bit falls out.
            for (var i = 0; i < 16; i++)
            {
                subkeyOfCmac[i] = (byte)((first[i] << 1) | (i < 15 ? first[i + 1] >> 7 : 0));
            }

            subkeyOfCmac[15] ^= (byte)((0 - (first[0] >> 7)) & 0x87);

            var derived = new byte[32];
            for (var counter = 1; counter <= 2; counter++)
            {
                input.Clear();
                input[1] = (byte)counter;
                input[2] = 0x58;
                nonce[..12].CopyTo(input[4..]);
                for (var i = 0; i < 16; i++)
                {
                    input[i] ^= subkeyOfCmac[i];
                }

                aes.EncryptEcb(input, derived.AsSpan((counter - 1) * 16, 16), PaddingMode.None);
            }

            return derived;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(keyCopy);
            CryptographicOperations.ZeroMemory(first);
            CryptographicOperations.ZeroMemory(subkeyOfCmac);
        }
    }

    /// <summary>XAES-256-GCM. <paramref name="sealedData"/> is the ciphertext followed by the tag.</summary>
    public static byte[] OpenXaes(
        ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> sealedData, ReadOnlySpan<byte> aad)
    {
        var subkey = Subkey(key, nonce);
        try
        {
            return OpenGcm(subkey, nonce[12..], sealedData, aad);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(subkey);
        }
    }

    public static byte[] SealXaes(
        ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> aad)
    {
        var output = new byte[plaintext.Length + TagSize];
        SealXaes(key, nonce, plaintext, aad, output);
        return output;
    }

    private static void SealXaes(
        ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> aad, Span<byte> output)
    {
        var subkey = Subkey(key, nonce);
        try
        {
            SealGcm(subkey, nonce[12..], plaintext, aad, output);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(subkey);
        }
    }

    public static byte[] OpenGcm(
        ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> sealedData, ReadOnlySpan<byte> aad)
    {
        if (sealedData.Length < TagSize)
        {
            throw Malformed();
        }

        var plain = new byte[sealedData.Length - TagSize];
        try
        {
            using var gcm = new AesGcm(key, TagSize);
            gcm.Decrypt(nonce, sealedData[..^TagSize], sealedData[^TagSize..], plain, aad);
            return plain;
        }
        catch (AuthenticationTagMismatchException)
        {
            throw new CryptoException(new CryptoError.MacMismatch());
        }
    }

    public static byte[] SealGcm(
        ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> aad)
    {
        var output = new byte[plaintext.Length + TagSize];
        SealGcm(key, nonce, plaintext, aad, output);
        return output;
    }

    private static void SealGcm(
        ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> aad, Span<byte> output)
    {
        using var gcm = new AesGcm(key, TagSize);
        gcm.Encrypt(nonce, plaintext, output[..^TagSize], output[^TagSize..], aad);
    }

    /// <summary>Opens an Encrypt0 message sealed under the key with this id. The caller clears the plaintext.</summary>
    public static (byte[] Plaintext, Format Format) Open(
        ReadOnlySpan<byte> message, ReadOnlySpan<byte> keyId, ReadOnlySpan<byte> secret)
    {
        var reader = new CoseReader(message);
        reader.Consume([0x83]);
        var header = reader.ByteString();
        var format = FormatOf(header, keyId);
        reader.Consume([0xA1, 5]);
        var nonce = reader.ByteString();
        var body = reader.ByteString();
        if (!reader.AtEnd || nonce.Length != NonceSize || body.Length < TagSize)
        {
            throw Malformed();
        }

        var plain = OpenXaes(secret, nonce, body, Aad(header));
        if (format != Format.Text)
        {
            return (plain, format);
        }

        try
        {
            return (Unpad(plain), format);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    /// <summary>Seals a message under the key with this id, with a fresh random nonce.</summary>
    public static byte[] Seal(ReadOnlySpan<byte> data, ReadOnlySpan<byte> keyId, ReadOnlySpan<byte> secret, Format format,
        bool file = false)
    {
        var header = Header(format, keyId);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        byte[]? padded = null;
        if (format == Format.Text)
        {
            var count = TextPadding - (data.Length % TextPadding);
            padded = new byte[data.Length + count];
            data.CopyTo(padded);
            padded.AsSpan(data.Length).Fill((byte)count);
            data = padded;
        }

        try
        {
            // Frame the message before encryption so the ciphertext and tag go straight into the file.
            var size = checked(data.Length + TagSize);
            byte[] prefix = [0x83, .. ByteString(header), 0xA1, 5, .. ByteString(nonce), .. ByteStringHead(size)];
            var offset = file ? 1 : 0;
            var output = new byte[checked(offset + prefix.Length + size)];
            if (file) output[0] = EncString.CoseEncrypt0;
            prefix.CopyTo(output, offset);
            SealXaes(secret, nonce, data, Aad(header), output.AsSpan(offset + prefix.Length));
            return output;
        }
        finally
        {
            if (padded is not null) CryptographicOperations.ZeroMemory(padded);
        }
    }

    private static byte[] Header(Format format, ReadOnlySpan<byte> keyId) =>
        [0xA3, 1, .. Algorithm, 3, .. ContentType(format), 4, .. ByteString(keyId)];

    private static byte[] ContentType(Format format) => format switch
    {
        Format.Text => TextContentType("application/x.bitwarden.utf8-padded"),
        Format.LegacyKey => TextContentType("application/x.bitwarden.legacy-key"),
        Format.Binary => [0x18, 42],
        Format.CoseKey => [0x18, 101],
        Format.PrivateKey => [0x19, 1, 28],
        Format.Cbor => [0x18, 60],
        _ => throw Malformed(),
    };

    private static byte[] TextContentType(string name) => [0x78, (byte)name.Length, .. Encoding.UTF8.GetBytes(name)];

    private static Format FormatOf(ReadOnlySpan<byte> header, ReadOnlySpan<byte> keyId)
    {
        foreach (var format in Enum.GetValues<Format>())
        {
            if (header.SequenceEqual(Header(format, keyId)))
            {
                return format;
            }
        }

        throw Malformed();
    }

    private static byte[] Aad(ReadOnlySpan<byte> header) =>
        [0x83, 0x68, .. "Encrypt0"u8, .. ByteString(header), 0x40];

    private static byte[] Unpad(ReadOnlySpan<byte> padded)
    {
        if (padded.Length == 0 || padded.Length % TextPadding != 0)
        {
            throw Malformed();
        }

        var count = padded[^1];
        if (count is 0 or > TextPadding || padded[^count..].ContainsAnyExcept(count))
        {
            throw Malformed();
        }

        return padded[..^count].ToArray();
    }

    private static CryptoException Malformed() => new(new CryptoError.MalformedEncString());
}

/// <summary>
/// Reads a fixed COSE layout front to back: an expected run of bytes, or a byte string. Anything else than what is
/// expected is <see cref="CryptoError.MalformedEncString"/>.
/// </summary>
internal ref struct CoseReader(ReadOnlySpan<byte> data)
{
    private ReadOnlySpan<byte> _rest = data;

    public readonly bool AtEnd => _rest.IsEmpty;

    public void Consume(ReadOnlySpan<byte> expected)
    {
        if (!_rest.StartsWith(expected))
        {
            throw Malformed();
        }

        _rest = _rest[expected.Length..];
    }

    public ReadOnlySpan<byte> ByteString()
    {
        var first = Take(1)[0];
        if (first is < 0x40 or > 0x5A)
        {
            throw Malformed();
        }

        long length = first - 0x40;
        if (length >= 24)
        {
            var width = 1 << (int)(length - 24);
            length = 0;
            foreach (var next in Take(width))
            {
                length = (length << 8) | next;
            }
        }

        return length <= _rest.Length ? Take((int)length) : throw Malformed();
    }

    private ReadOnlySpan<byte> Take(int count)
    {
        if (count > _rest.Length)
        {
            throw Malformed();
        }

        var taken = _rest[..count];
        _rest = _rest[count..];
        return taken;
    }

    private static CryptoException Malformed() => new(new CryptoError.MalformedEncString());
}
