using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Parameters;

namespace Veylo.Crypto;

/// <summary>
/// XChaCha20-Poly1305 (draft-irtf-cfrg-xchacha), which old data envelopes are sealed with: HChaCha20 derives a
/// subkey, then ChaCha20-Poly1305 of BouncyCastle opens the message. Only reading is needed.
/// </summary>
internal static class ChaCha20
{
    private const int TagSize = 16;

    public static byte[] HChaCha20(ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce16)
    {
        if (key.Length != 32 || nonce16.Length != 16)
        {
            throw new CryptoException(new CryptoError.MalformedEncString());
        }

        Span<uint> x = stackalloc uint[16];
        x[0] = 0x61707865;
        x[1] = 0x3320646E;
        x[2] = 0x79622D32;
        x[3] = 0x6B206574;
        for (var i = 0; i < 8; i++)
        {
            x[4 + i] = BinaryPrimitives.ReadUInt32LittleEndian(key[(i * 4)..]);
        }

        for (var i = 0; i < 4; i++)
        {
            x[12 + i] = BinaryPrimitives.ReadUInt32LittleEndian(nonce16[(i * 4)..]);
        }

        for (var round = 0; round < 10; round++)
        {
            Quarter(x, 0, 4, 8, 12);
            Quarter(x, 1, 5, 9, 13);
            Quarter(x, 2, 6, 10, 14);
            Quarter(x, 3, 7, 11, 15);
            Quarter(x, 0, 5, 10, 15);
            Quarter(x, 1, 6, 11, 12);
            Quarter(x, 2, 7, 8, 13);
            Quarter(x, 3, 4, 9, 14);
        }

        var subkey = new byte[32];
        for (var i = 0; i < 4; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(subkey.AsSpan(i * 4), x[i]);
            BinaryPrimitives.WriteUInt32LittleEndian(subkey.AsSpan(16 + (i * 4)), x[12 + i]);
        }

        CryptographicOperations.ZeroMemory(System.Runtime.InteropServices.MemoryMarshal.AsBytes(x));
        return subkey;
    }

    /// <param name="sealedData">The ciphertext followed by the 16-byte tag.</param>
    public static byte[] DecryptXChaCha20Poly1305(
        ReadOnlySpan<byte> key, ReadOnlySpan<byte> nonce24, ReadOnlySpan<byte> sealedData, ReadOnlySpan<byte> aad)
    {
        if (nonce24.Length != 24 || sealedData.Length < TagSize)
        {
            throw new CryptoException(new CryptoError.MalformedEncString());
        }

        var subkey = HChaCha20(key, nonce24[..16]);
        byte[] nonce = [0, 0, 0, 0, .. nonce24[16..]];
        var input = sealedData.ToArray();
        var cipher = new Org.BouncyCastle.Crypto.Modes.ChaCha20Poly1305();
        var output = new byte[sealedData.Length - TagSize];
        try
        {
            cipher.Init(false, new AeadParameters(new KeyParameter(subkey), TagSize * 8, nonce, aad.ToArray()));
            var written = cipher.ProcessBytes(input, 0, input.Length, output, 0);
            cipher.DoFinal(output, written);
            return output;
        }
        catch (InvalidCipherTextException)
        {
            CryptographicOperations.ZeroMemory(output);
            throw new CryptoException(new CryptoError.MacMismatch());
        }
        finally
        {
            CryptographicOperations.ZeroMemory(subkey);
        }
    }

    private static void Quarter(Span<uint> x, int a, int b, int c, int d)
    {
        x[a] += x[b];
        x[d] = BitOperations.RotateLeft(x[d] ^ x[a], 16);
        x[c] += x[d];
        x[b] = BitOperations.RotateLeft(x[b] ^ x[c], 12);
        x[a] += x[b];
        x[d] = BitOperations.RotateLeft(x[d] ^ x[a], 8);
        x[c] += x[d];
        x[b] = BitOperations.RotateLeft(x[b] ^ x[c], 7);
    }
}
