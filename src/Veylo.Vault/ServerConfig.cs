using System.Text.Json;

namespace Veylo.Vault;

/// <summary><c>GET /api/config</c>: public, no sign-in. Shows the server before signing in.</summary>
public sealed record ServerConfig(string? Version, string? ServerName, bool? PasswordPreloginFromSdk)
{
    /// <summary>"Vaultwarden" for a self-hosted Vaultwarden, otherwise "Bitwarden".</summary>
    public string ProductName => ServerName ?? "Bitwarden";

    internal static ServerConfig Read(WireObject json)
    {
        // One flag from featureStates; other keys and non-boolean values are ignored.
        bool? fromSdk = null;
        if (json.Raw("featureStates") is { ValueKind: JsonValueKind.Object } states
            && states.TryGetProperty("pm-27060-password-prelogin-from-sdk", out var flag)
            && flag.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            fromSdk = flag.GetBoolean();
        }

        return new(
            json.OptionalString("version"),
            json.OptionalObject("server")?.OptionalString("name"),
            fromSdk);
    }
}
