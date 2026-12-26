using System.Security.Cryptography;
using System.Text;
using Veylo.Crypto;

namespace Veylo.Vault;

/// <summary>
/// A single sign-on that finished. The vault still needs the master password (there is no trusted-device or Key
/// Connector decryption): finish with <see cref="VaultClient.UnlockSso"/>.
/// </summary>
public sealed record SsoSession(
    string Email, KdfConfig Kdf, string? Salt, string ProtectedUserKey, string? RefreshToken)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(Kdf)).Append(" = ").Append(Kdf);
        return true;
    }
}

/// <summary>A single sign-on that waits for the browser to come back.</summary>
public sealed record SsoStart(Uri AuthorizeUrl, string State, string Verifier)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(AuthorizeUrl)).Append(" = ").Append(AuthorizeUrl.GetLeftPart(UriPartial.Path));
        return true;
    }
}

public sealed partial class VaultClient
{
    /// <summary>
    /// Where the server sends the browser back for <c>client_id=desktop</c>. Bitwarden's own app owns the
    /// <c>bitwarden</c> scheme too.
    /// </summary>
    public const string SsoRedirectUri = "bitwarden://sso-callback";

    /// <summary>Step 1: ask the server for an SSO token and build the browser URL (PKCE S256).</summary>
    public async Task<SsoStart> BeginSsoAsync(string identifier, CancellationToken cancel = default)
    {
        var prevalidate = CreateRequest(Environment.IdentityUrl, "sso/prevalidate?domainHint=" + Uri.EscapeDataString(identifier));
        var ssoToken = await SendAsync(prevalidate, static json => json.RequiredString("token"), cancel);

        var verifier = Tokens.RandomUrlSafe(64);
        var state = Tokens.RandomUrlSafe(32);
        KeyValuePair<string, string>[] query =
        [
            new("client_id", ClientName), new("redirect_uri", SsoRedirectUri),
            new("response_type", "code"), new("scope", "api offline_access"),
            new("state", state), new("code_challenge", Tokens.Challenge(verifier)),
            new("code_challenge_method", "S256"), new("response_mode", "query"),
            new("domain_hint", identifier), new("ssoToken", ssoToken),
        ];
        var authorize = new UriBuilder(Environment.IdentityUrl.Append("connect/authorize"))
        {
            Query = string.Join("&", query.Select(item => $"{item.Key}={Uri.EscapeDataString(item.Value)}")),
        };
        return new SsoStart(authorize.Uri, state, verifier);
    }

    /// <summary>The query items of a callback address. A <c>+</c> stays a plus.</summary>
    internal static IReadOnlyList<(string Name, string Value)> QueryItems(Uri url) =>
    [
        .. url.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries).Select(item =>
        {
            var parts = item.Split('=', 2);
            return (Uri.UnescapeDataString(parts[0]), parts.Length == 2 ? Uri.UnescapeDataString(parts[1]) : "");
        }),
    ];

    /// <summary>The code of a callback that belongs to <paramref name="start"/>.</summary>
    internal static string AuthorizationCode(Uri callback, SsoStart start)
    {
        var items = QueryItems(callback);
        string? First(params ReadOnlySpan<string> names)
        {
            foreach (var (name, value) in items)
            {
                if (names.Contains(name))
                {
                    return value;
                }
            }

            return null;
        }

        if (First("state") != start.State)
        {
            throw new ApiException(new ApiError.SsoStateMismatch());
        }

        return First("code") ?? throw new ApiException(new ApiError.SsoRejected(First("error_description", "error")));
    }

    /// <summary>
    /// Step 2: exchange the callback's code for tokens. After <see cref="ApiError.TwoFactorRequired"/> the same call is
    /// made again with the two-step code, as the official clients do.
    /// </summary>
    public async Task<SsoSession> FinishSsoAsync(
        Uri callback, SsoStart start, TwoFactorCode? twoFactor = null, CancellationToken cancel = default)
    {
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = AuthorizationCode(callback, start),
            ["code_verifier"] = start.Verifier,
            ["redirect_uri"] = SsoRedirectUri,
            ["client_id"] = ClientName,
            ["scope"] = "api offline_access",
            ["deviceType"] = DeviceType,
            ["deviceIdentifier"] = _deviceIdentifier,
            ["deviceName"] = DeviceName,
        };
        if (twoFactor is not null)
        {
            AddTwoFactor(form, twoFactor);
        }

        var token = await SendAsync(PostForm(Environment.IdentityUrl, "connect/token", form), SsoToken.Read, cancel);
        _accessToken = token.AccessToken;
        _refreshToken = token.RefreshToken;
        var email = Tokens.Claim("email", token.AccessToken)
            ?? throw new ApiException(new ApiError.UnexpectedResponse(200, "the access token has no email claim"));
        var key = token.Key ?? throw new ApiException(new ApiError.NoMasterPassword());
        KdfConfig config = token.Kdf == 1
            ? new KdfConfig.Argon2Id(token.KdfIterations ?? 3, token.KdfMemory ?? 64, token.KdfParallelism ?? 4)
            : new KdfConfig.Pbkdf2(token.KdfIterations ?? 600_000);
        try
        {
            config.Validate();
        }
        catch (CryptoException error)
        {
            throw new ApiException(new ApiError.Crypto(error.Error), error);
        }

        return new SsoSession(email, config, token.Salt, key, token.RefreshToken);
    }

    /// <summary>Step 3: the master password opens the user key. Nothing is sent. The caller disposes the key.</summary>
    public static SymmetricKeyPair UnlockSso(SsoSession session, string password)
    {
        byte[]? masterKey = null;
        try
        {
            masterKey = Crypto.Kdf.MasterKey(password, session.Email, session.Kdf, session.Salt);
            return OpenUserKey(session.ProtectedUserKey, masterKey);
        }
        catch (CryptoException error) when (error.Error is CryptoError.MacMismatch)
        {
            throw new ApiException(new ApiError.WrongMasterPassword(), error);
        }
        catch (CryptoException error)
        {
            throw new ApiException(new ApiError.Crypto(error.Error), error);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(masterKey);
        }
    }

    private sealed record SsoToken(
        string AccessToken, string? RefreshToken, string? Key, int? Kdf, int? KdfIterations, int? KdfMemory,
        int? KdfParallelism, string? Salt)
    {
        public static SsoToken Read(WireObject json) => new(
            json.RequiredString("access_token"),
            json.OptionalString("refresh_token"),
            json.OptionalString("key"),
            json.OptionalInt("kdf"),
            json.OptionalInt("kdfIterations"),
            json.OptionalInt("kdfMemory"),
            json.OptionalInt("kdfParallelism"),
            json.OptionalObject("userDecryptionOptions")?.OptionalObject("masterPasswordUnlock")?.OptionalString("salt")
                ?? json.OptionalObject("masterPasswordUnlock")?.OptionalString("salt"));

        private bool PrintMembers(StringBuilder builder)
        {
            builder.Append(nameof(Kdf)).Append(" = ").Append(Kdf);
            return true;
        }
    }
}
