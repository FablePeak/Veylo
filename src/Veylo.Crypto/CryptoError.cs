namespace Veylo.Crypto;

/// <summary>What went wrong, as a kind and not as a sentence: the UI words it. No case carries a secret.</summary>
public closed record CryptoError
{
    /// <summary><paramref name="Detail"/> holds settings (iteration counts and sizes), never input.</summary>
    public sealed record KdfOutOfBounds(string Detail) : CryptoError;

    /// <summary><paramref name="Feature"/> is a fixed name chosen by the code, never input.</summary>
    public sealed record Unsupported(string Feature) : CryptoError;

    public sealed record MalformedEncString : CryptoError;

    public sealed record UnsupportedEncType(int Type) : CryptoError;

    public sealed record MacMismatch : CryptoError;

    public sealed record InvalidKeyLength(int Length) : CryptoError;

    /// <summary>The cipher itself refused the input, for example a wrong padding.</summary>
    public sealed record CipherFailure : CryptoError;
}

public sealed class CryptoException(CryptoError error) : Exception($"Cryptography failed: {error}")
{
    public CryptoError Error { get; } = error;
}
