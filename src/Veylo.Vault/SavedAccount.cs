using System.Security.Cryptography;
using System.Text;
using Veylo.Crypto;

namespace Veylo.Vault;

/// <summary>
/// What is kept on disk to unlock an account without the network. Nothing here decrypts the vault on its own:
/// <see cref="ProtectedUserKey"/> needs the master password.
/// </summary>
public sealed record SavedAccount
{
    /// <summary>Stable per server and email (<see cref="MakeId"/>), so signing in again replaces the account.</summary>
    public required string Id { get; init; }

    public required string Email { get; init; }

    public required ServerEnvironment Environment { get; init; }

    public required KdfConfig Kdf { get; init; }

    /// <summary>Null when the server gave no salt: the normalized email is then used.</summary>
    public string? PasswordSalt { get; init; }

    /// <summary>The user key, encrypted with the key derived from the master password.</summary>
    public required string ProtectedUserKey { get; init; }

    public DateTimeOffset AddedAt { get; init; }

    /// <summary>The letters in the account's avatar (1 to 3), chosen in Settings; null is automatic.</summary>
    public string? BadgeLabel { get; init; }

    /// <summary>The key of the avatar's tint, chosen in Settings; null is automatic.</summary>
    public string? BadgeColor { get; init; }

    /// <summary>This account's own minutes of inactivity before it times out; null follows the app, 0 is never.</summary>
    public int? AutoLockMinutes { get; init; }

    /// <summary>What happens then; null follows the app.</summary>
    public TimeoutAction? TimeoutAction { get; init; }

    /// <summary>The first 8 bytes, in hex, of SHA-256 over "server|email".</summary>
    public static string MakeId(ServerEnvironment environment, string email)
    {
        var server = environment switch
        {
            ServerEnvironment.BitwardenUs => "bitwardenUS",
            ServerEnvironment.BitwardenEu => "bitwardenEU",
            ServerEnvironment.SelfHosted own => Anchor(own.Base),
            ServerEnvironment.Custom custom => Anchor(custom.Urls.Base ?? custom.Urls.WebVault ?? custom.Urls.Api),
        };
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes($"{server}|{Crypto.Kdf.NormalizedEmail(email)}"));
        return Convert.ToHexStringLower(digest.AsSpan(0, 8));
    }

    private static string Anchor(Uri? url) => url?.AbsoluteUri.ToLowerInvariant().Trim('/', ' ') ?? "";

    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(Id)).Append(" = ").Append(Id);
        return true;
    }
}
