using System.Buffers;
using System.Security.Cryptography;
using System.Text.Json;

namespace Veylo.Crypto;

/// <summary>Content-encryption algorithms of Bitwarden's <c>DataEnvelope</c> (COSE_Encrypt0).</summary>
public enum DataEnvelopeAlgorithm
{
    Aes256Gcm = 3,
    Xaes256Gcm = -70010,
    XChaCha20Poly1305 = -70000,
}

/// <summary>A single-use COSE_Key that seals or opens one <c>DataEnvelope</c>. Dispose it to clear the key.</summary>
public sealed class ContentEncryptionKey : IDisposable
{
    private const int EncodedMinimum = 65;

    private readonly byte[] _keyId;
    private readonly byte[] _key;

    public ContentEncryptionKey(DataEnvelopeAlgorithm algorithm, ReadOnlySpan<byte> keyId, ReadOnlySpan<byte> key)
    {
        if (keyId.Length != 16 || key.Length != 32)
        {
            throw new CryptoException(new CryptoError.InvalidKeyLength(key.Length));
        }

        Algorithm = algorithm;
        _keyId = keyId.ToArray();
        _key = key.ToArray();
    }

    public DataEnvelopeAlgorithm Algorithm { get; }

    public ReadOnlySpan<byte> KeyId => _keyId;

    public ReadOnlySpan<byte> Key => _key;

    /// <summary>Reads a padded COSE_Key as Bitwarden's <c>SymmetricCryptoKey::to_encoded()</c> writes it.</summary>
    public static ContentEncryptionKey Parse(ReadOnlySpan<byte> encoded)
    {
        var cbor = CborDecoder.Decode(DataEnvelope.Unpad(encoded));
        if (cbor.Get(1).AsInt() != 4 // kty: symmetric
            || cbor.Get(2).AsBytes() is not { Length: 16 } keyId
            || cbor.Get(3).AsInt() is not { } algorithm
            || algorithm is not (3 or -70010 or -70000)
            || cbor.Get(-1).AsBytes() is not { Length: 32 } secret)
        {
            throw new CryptoException(new CryptoError.MalformedEncString());
        }

        return new ContentEncryptionKey((DataEnvelopeAlgorithm)algorithm, keyId, secret);
    }

    /// <summary>A fresh AES-256-GCM key with a random key id.</summary>
    public static ContentEncryptionKey Generate()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        try
        {
            return new ContentEncryptionKey(DataEnvelopeAlgorithm.Aes256Gcm, RandomNumberGenerator.GetBytes(16), key);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>
    /// A decrypt-only COSE_Key, padded to 65 bytes or more so that it differs from a 64-byte legacy key. The caller
    /// clears the copy.
    /// </summary>
    public byte[] EncodedForDecryption()
    {
        var encoded = CborValue.Map(
            (CborValue.Int(1), CborValue.Int(4)),                        // kty: symmetric
            (CborValue.Int(2), CborValue.Bytes(_keyId)),                 // kid
            (CborValue.Int(3), CborValue.Int((long)Algorithm)),          // alg
            (CborValue.Int(4), CborValue.Array(CborValue.Int(4))),       // key_ops: decrypt
            (CborValue.Int(-1), CborValue.Bytes(_key))).Encode();        // k
        return DataEnvelope.Pad(encoded, EncodedMinimum);
    }

    public void Dispose() => CryptographicOperations.ZeroMemory(_key);
}

/// <summary>
/// Bitwarden's <c>DataEnvelope</c> (COSE_Encrypt0 over CBOR padded to 64 bytes) and the <c>SealedCipherBlob</c>
/// that carries it with its wrapped key.
/// </summary>
public static class DataEnvelope
{
    public const long VaultItemNamespace = 1;

    private const long ObjectNamespaceLabel = -80002;
    private const long ContentNamespaceLabel = -80001;
    private const long DataEnvelopeObject = 2;
    private const string ContentType = "application/x.bitwarden.cbor-padded";
    private const int PaddingSize = 64;

    /// <summary>Opens a base64 envelope with its key and returns the value inside.</summary>
    public static CborValue Unseal(
        string envelope, ContentEncryptionKey key, long expectedContentNamespace = VaultItemNamespace)
    {
        if (Base64Text.Decode(envelope) is not { } raw
            || CborDecoder.Decode(raw).AsList() is not { Count: 3 } parts
            || parts[0].AsBytes() is not { } protectedBytes
            || parts[1] is not CborValue.Table unprotected
            || parts[2].AsBytes() is not { Length: >= 16 } ciphertext)
        {
            throw Malformed();
        }

        var header = CborDecoder.Decode(protectedBytes);
        if (header.Get(1).AsInt() != (long)key.Algorithm
            || header.Get(3).AsText() != ContentType
            || header.Get(4).AsBytes() is not { } keyId
            || !key.KeyId.SequenceEqual(keyId))
        {
            throw Malformed();
        }

        // Domain separation. A namespace may be missing in old data, but never differ.
        if (header.Get(ObjectNamespaceLabel) is { } objectNamespace && objectNamespace.AsInt() != DataEnvelopeObject)
        {
            throw Malformed();
        }

        if (header.Get(ContentNamespaceLabel) is { } contentNamespace && contentNamespace.AsInt() != expectedContentNamespace)
        {
            throw Malformed();
        }

        if (unprotected.Get(5).AsBytes() is not { } iv)
        {
            throw Malformed();
        }

        var aad = Aad(protectedBytes);
        byte[] plain = key.Algorithm switch
        {
            DataEnvelopeAlgorithm.Aes256Gcm when iv.Length == 12 => VaultV2.OpenGcm(key.Key, iv, ciphertext, aad),
            DataEnvelopeAlgorithm.Xaes256Gcm when iv.Length == 24 => VaultV2.OpenXaes(key.Key, iv, ciphertext, aad),
            DataEnvelopeAlgorithm.XChaCha20Poly1305 when iv.Length == 24 =>
                ChaCha20.DecryptXChaCha20Poly1305(key.Key, iv, ciphertext, aad),
            _ => throw Malformed(),
        };

        try
        {
            return CborDecoder.Decode(Unpad(plain));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    /// <summary>Seals a value with a fresh AES-256-GCM key. The caller disposes the key.</summary>
    public static (string Envelope, ContentEncryptionKey Key) Seal(
        CborValue value, long contentNamespace = VaultItemNamespace)
    {
        var key = ContentEncryptionKey.Generate();
        var encoded = value.Encode();
        var padded = Pad(encoded, PaddingSize);
        CryptographicOperations.ZeroMemory(encoded);
        var protectedBytes = CborValue.Map(
            (CborValue.Int(1), CborValue.Int((long)DataEnvelopeAlgorithm.Aes256Gcm)),
            (CborValue.Int(3), CborValue.Text(ContentType)),
            (CborValue.Int(4), CborValue.Bytes(key.KeyId)),
            (CborValue.Int(ObjectNamespaceLabel), CborValue.Int(DataEnvelopeObject)),
            (CborValue.Int(ContentNamespaceLabel), CborValue.Int(contentNamespace))).Encode();
        var iv = RandomNumberGenerator.GetBytes(12);
        var ciphertext = VaultV2.SealGcm(key.Key, iv, padded, Aad(protectedBytes));
        CryptographicOperations.ZeroMemory(padded);
        var message = CborValue.Array(
            CborValue.Bytes(protectedBytes),
            CborValue.Map((CborValue.Int(5), CborValue.Bytes(iv))),
            CborValue.Bytes(ciphertext)).Encode();
        return (Convert.ToBase64String(message), key);
    }

    /// <summary>Opens a sealed blob: <c>{"format_version":1,"wrapped_cek":…,"envelope":…}</c>.</summary>
    public static CborValue UnsealBlob(
        string blob, SymmetricKeyPair wrappingKey, long expectedContentNamespace = VaultItemNamespace)
    {
        var (wrappedKey, envelope) = ReadBlob(blob);
        var encoded = EncString.Parse(wrappedKey).Decrypt(wrappingKey);
        try
        {
            using var key = ContentEncryptionKey.Parse(encoded);
            return Unseal(envelope, key, expectedContentNamespace);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(encoded);
        }
    }

    /// <summary>Seals a value into a blob whose key is wrapped under <paramref name="wrappingKey"/>.</summary>
    public static string SealBlob(
        CborValue value, SymmetricKeyPair wrappingKey, long contentNamespace = VaultItemNamespace)
    {
        var (envelope, key) = Seal(value, contentNamespace);
        using (key)
        {
            var encoded = key.EncodedForDecryption();
            try
            {
                var buffer = new ArrayBufferWriter<byte>();
                using (var writer = new Utf8JsonWriter(buffer))
                {
                    writer.WriteStartObject();
                    writer.WriteNumber("format_version", 1);
                    writer.WriteString("wrapped_cek", EncString.WrapCoseKey(encoded, wrappingKey).ToString());
                    writer.WriteString("envelope", envelope);
                    writer.WriteEndObject();
                }

                return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(encoded);
            }
        }
    }

    /// <summary>PKCS7-like padding to at least <paramref name="minimum"/> bytes: 1 to 255 bytes are added.</summary>
    internal static byte[] Pad(ReadOnlySpan<byte> data, int minimum)
    {
        var count = Math.Max(1, minimum - data.Length);
        if (count > byte.MaxValue)
        {
            throw Malformed();
        }

        var output = new byte[data.Length + count];
        data.CopyTo(output);
        output.AsSpan(data.Length).Fill((byte)count);
        return output;
    }

    internal static ReadOnlySpan<byte> Unpad(ReadOnlySpan<byte> padded)
    {
        if (padded.IsEmpty || padded[^1] == 0 || padded[^1] > padded.Length)
        {
            throw Malformed();
        }

        return padded[..^padded[^1]];
    }

    private static (string WrappedKey, string Envelope) ReadBlob(string blob)
    {
        try
        {
            using var document = JsonDocument.Parse(blob);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("format_version", out var version)
                && version.ValueKind == JsonValueKind.Number
                && version.TryGetInt32(out var number)
                && number == 1
                && root.TryGetProperty("wrapped_cek", out var wrappedKey)
                && wrappedKey.ValueKind == JsonValueKind.String
                && root.TryGetProperty("envelope", out var envelope)
                && envelope.ValueKind == JsonValueKind.String)
            {
                return (wrappedKey.GetString()!, envelope.GetString()!);
            }
        }
        catch (JsonException)
        {
            // Said as a malformed value below.
        }

        throw Malformed();
    }

    private static byte[] Aad(byte[] protectedBytes) => CborValue.Array(
        CborValue.Text("Encrypt0"), CborValue.Bytes(protectedBytes), CborValue.Bytes([])).Encode();

    private static CryptoException Malformed() => new(new CryptoError.MalformedEncString());
}
