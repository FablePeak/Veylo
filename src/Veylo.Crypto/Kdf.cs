using System.Security.Cryptography;
using System.Text;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;

namespace Veylo.Crypto;

/// <summary>
/// Master keys and login hashes. A password is used as the exact UTF-8 bytes typed: it is never normalized.
/// The caller clears every key it gets back.
/// </summary>
public static class Kdf
{
    // Argon2 divides its work into lanes so that they run side by side; without this they run one after the other.
    private static readonly TaskFactory s_lanes = new(TaskScheduler.Default);

    /// <summary>
    /// Only the legacy fallback, the email, is normalized. A salt the server provides is case-sensitive.
    /// </summary>
    public static byte[] MasterKey(string password, string email, KdfConfig config, string? salt = null)
    {
        config.Validate();
        var value = salt ?? NormalizedEmail(email);
        var saltBytes = Encoding.UTF8.GetBytes(value);
        if (saltBytes.Length is 0 or > 1024)
        {
            throw new CryptoException(new CryptoError.KdfOutOfBounds("Invalid salt length"));
        }

        return Derive(password, saltBytes, config);
    }

    /// <summary>
    /// A key from a password and a salt used exactly as given (no email normalisation), stretched for
    /// encryption: Bitwarden's password-protected export key (<c>makePinKey(password, salt, kdf)</c>).
    /// </summary>
    public static SymmetricKeyPair PasswordKey(string password, string salt, KdfConfig config)
    {
        config.Validate(forFile: true);
        var raw = Derive(password, Encoding.UTF8.GetBytes(salt), config);
        try
        {
            return SymmetricKeyPair.Stretched(raw);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(raw);
        }
    }

    /// <summary>The hash sent to the server as the login secret: PBKDF2(masterKey, password, 1).</summary>
    public static string MasterPasswordHash(ReadOnlySpan<byte> masterKey, string password)
    {
        var passwordBytes = Encoding.UTF8.GetBytes(password);
        try
        {
            return Convert.ToBase64String(
                Rfc2898DeriveBytes.Pbkdf2(masterKey, passwordBytes, 1, HashAlgorithmName.SHA256, 32));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
        }
    }

    public static string NormalizedEmail(string email) =>
        // U+0130 lower-cases to "i" and a combining dot upstream; the invariant culture gives one "i".
        email.Trim().Replace("\u0130", "i\u0307", StringComparison.Ordinal).ToLowerInvariant();

    /// <summary>Raw Argon2id with a 32-byte output and no bounds check: callers choose and check their own parameters.</summary>
    public static byte[] Argon2id(byte[] password, byte[] salt, int iterations, int memoryKiB, int parallelism)
    {
        var parameters = new Argon2Parameters.Builder(Argon2Parameters.Argon2id)
            .WithVersion(Argon2Parameters.Version13)
            .WithSalt(salt)
            .WithIterations(iterations)
            .WithMemoryAsKB(memoryKiB)
            .WithParallelism(parallelism)
            .Build();
        var generator = new Argon2BytesGenerator(s_lanes);
        generator.Init(parameters);
        var output = new byte[32];
        generator.GenerateBytes(password, output);
        return output;
    }

    private static byte[] Derive(string password, byte[] salt, KdfConfig config)
    {
        var passwordBytes = Encoding.UTF8.GetBytes(password);
        try
        {
            return config switch
            {
                KdfConfig.Pbkdf2(var iterations) =>
                    Rfc2898DeriveBytes.Pbkdf2(passwordBytes, salt, iterations, HashAlgorithmName.SHA256, 32),
                // Bitwarden salts Argon2 with the SHA-256 of the salt.
                KdfConfig.Argon2Id(var iterations, var memoryMiB, var parallelism) =>
                    Argon2id(passwordBytes, SHA256.HashData(salt), iterations, memoryMiB * 1024, parallelism),
            };
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
        }
    }
}
