namespace Veylo.Crypto;

/// <summary>Key-derivation settings returned by the server's prelogin endpoint.</summary>
public closed record KdfConfig
{
    // Bounds guard against a malicious or misconfigured server downgrading the KDF.
    private const int MinPbkdf2Iterations = 600_000;

    // Password-protected export files: whatever Bitwarden's clients write, including accounts from before the
    // 600,000 default (100,000 was the old one). There's no server to downgrade anything; the user chose the password.
    private const int MinFilePbkdf2Iterations = 5_000;

    private const int MaxPbkdf2Iterations = 2_000_000;

    public sealed record Pbkdf2(int Iterations) : KdfConfig;

    public sealed record Argon2Id(int Iterations, int MemoryMiB, int Parallelism) : KdfConfig;

    public void Validate(bool forFile = false)
    {
        var detail = this switch
        {
            Pbkdf2(var iterations) =>
                iterations >= (forFile ? MinFilePbkdf2Iterations : MinPbkdf2Iterations) && iterations <= MaxPbkdf2Iterations
                    ? null
                    : $"PBKDF2 iterations {iterations}",
            Argon2Id(var iterations, var memory, var parallelism) =>
                iterations is >= 2 and <= 10 && memory is >= 16 and <= 1024 && parallelism is >= 1 and <= 16
                    ? null
                    : $"Argon2id t={iterations} m={memory}MiB p={parallelism}",
        };

        if (detail is not null)
        {
            throw new CryptoException(new CryptoError.KdfOutOfBounds(detail));
        }
    }
}
