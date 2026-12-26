namespace Veylo.Vault;

/// <summary>
/// How a login's website is compared with the page: Bitwarden's "Match detection", stored per website as this number.
/// None stored means the default, which is <see cref="Domain"/>.
/// </summary>
public enum UriMatch
{
    Domain = 0,
    Host = 1,
    StartsWith = 2,
    Exact = 3,
    RegularExpression = 4,
    Never = 5,
}

public static class UriMatches
{
    /// <summary>Compares the whole address, so its path must not be trimmed off.</summary>
    public static bool UsesFullAddress(this UriMatch match) =>
        match is UriMatch.StartsWith or UriMatch.Exact or UriMatch.RegularExpression;
}
