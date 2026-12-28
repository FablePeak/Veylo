using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Veylo.Crypto;

namespace Veylo.Vault;

/// <summary>A two-step login code. <c>Provider</c> is Bitwarden's id ("0" is the authenticator app).</summary>
public sealed record TwoFactorCode(string Provider, string Token)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(Provider)).Append(" = ").Append(Provider);
        return true;
    }
}

/// <summary>
/// A sign-in with the master password. Everything needed to unlock later without the network; all of it is safe to
/// store except <c>RefreshToken</c> and <c>UserKey</c>. The caller disposes the key.
/// </summary>
public sealed record LoginResult(
    SymmetricKeyPair UserKey, string ProtectedUserKey, KdfConfig Kdf, string? Salt, string? RefreshToken)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(Kdf)).Append(" = ").Append(Kdf);
        return true;
    }
}

/// <summary>A sign-in that another device approved. The user key itself came with the approval.</summary>
public sealed record ApprovedLogin(string ProtectedUserKey, KdfConfig Kdf, string? Salt, string? RefreshToken)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(Kdf)).Append(" = ").Append(Kdf);
        return true;
    }
}

public sealed partial class VaultClient
{
    private const string HintPrefix = "Your password hint is: ";

    public async Task<PreloginResponse> PreloginAsync(string email, CancellationToken cancel = default)
    {
        var body = new JsonObject { ["email"] = Crypto.Kdf.NormalizedEmail(email) };

        // Newest servers: identity/accounts/prelogin/password. Cloud and recent Vaultwarden:
        // identity/accounts/prelogin. Older Vaultwarden only has api/accounts/prelogin.
        (Uri Base, string Path)[] candidates =
        [
            (Environment.IdentityUrl, "accounts/prelogin/password"),
            (Environment.IdentityUrl, "accounts/prelogin"),
            (Environment.ApiUrl, "accounts/prelogin"),
        ];
        ApiException? last = null;
        foreach (var (baseUrl, path) in candidates)
        {
            var request = PostJson(baseUrl, path, body);

            // Veylo names itself to the cloud here: with "desktop", an Argon2id account has received the PBKDF2
            // defaults instead of its own settings (upstream issue 321).
            if (Environment.IsOfficialCloud)
            {
                request.Headers["Bitwarden-Client-Name"] = DeviceName;
            }

            try
            {
                return await SendAsync(request, PreloginResponse.Read, cancel);
            }
            catch (ApiException error) when (error.Error is ApiError.Http { Status: 404 or 405 })
            {
                last = error;
            }
        }

        throw last!;
    }

    /// <summary>Signs in with the master password and opens the user key.</summary>
    /// <param name="twoFactor">After <see cref="ApiError.TwoFactorRequired"/>.</param>
    /// <param name="newDeviceOtp">The emailed code, after <see cref="ApiError.NewDeviceVerificationRequired"/>.</param>
    public async Task<LoginResult> LoginAsync(
        string email,
        string password,
        TwoFactorCode? twoFactor = null,
        string? newDeviceOtp = null,
        CancellationToken cancel = default)
    {
        var (config, salt) = await KeySettingsAsync(email, cancel);
        byte[]? masterKey = null;
        SymmetricKeyPair? userKey = null;
        try
        {
            // Argon2id takes long enough to stall a caller's UI thread.
            masterKey = await Task.Run(() => Crypto.Kdf.MasterKey(password, email, config, salt), cancel);
            var form = PasswordForm(email, Crypto.Kdf.MasterPasswordHash(masterKey, password));
            if (twoFactor is not null)
            {
                AddTwoFactor(form, twoFactor);
            }

            if (newDeviceOtp is not null)
            {
                form["newDeviceOtp"] = newDeviceOtp;
            }

            var token = await PasswordGrantAsync(form, cancel);
            var protectedKey = token.Key ?? throw new ApiException(new ApiError.MissingUserKey());
            userKey = OpenUserKey(protectedKey, masterKey);
            if (userKey.IsV2)
            {
                Verify(token.AccountKeys, userKey, token.PrivateKey);
            }

            _accessToken = token.AccessToken;
            _refreshToken = token.RefreshToken;
            var result = new LoginResult(userKey, protectedKey, config, salt, token.RefreshToken);
            userKey = null;
            return result;
        }
        catch (CryptoException error)
        {
            throw new ApiException(new ApiError.Crypto(error.Error), error);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(masterKey);
            userKey?.Dispose();
        }
    }

    /// <summary>
    /// Finishes "log in with device": once another device approved the request, sign in with its access code. The
    /// answer carries the master-password-wrapped copy of the user key for later unlocks.
    /// </summary>
    /// <param name="twoFactor">After <see cref="ApiError.TwoFactorRequired"/>; the approval still counts then.</param>
    public async Task<ApprovedLogin> LoginWithApprovedRequestAsync(
        string email, string requestId, string accessCode, TwoFactorCode? twoFactor = null, CancellationToken cancel = default)
    {
        var (config, salt) = await KeySettingsAsync(email, cancel);
        var form = PasswordForm(email, accessCode);
        form["authRequest"] = requestId;
        if (twoFactor is not null) AddTwoFactor(form, twoFactor);
        var token = await PasswordGrantAsync(form, cancel);
        _accessToken = token.AccessToken;
        _refreshToken = token.RefreshToken;
        var protectedKey = token.Key ?? throw new ApiException(new ApiError.MissingUserKey());
        return new ApprovedLogin(protectedKey, config, salt, token.RefreshToken);
    }

    /// <summary>
    /// Asks the server to email the master password hint. A Vaultwarden without mail may answer with the hint itself,
    /// which is returned; null when it was sent by email.
    /// </summary>
    public async Task<string?> RequestPasswordHintAsync(string email, CancellationToken cancel = default)
    {
        var body = new JsonObject { ["email"] = Crypto.Kdf.NormalizedEmail(email) };
        try
        {
            await SendRawAsync(PostJson(Environment.ApiUrl, "accounts/password-hint", body), cancel);
            return null;
        }
        catch (ApiException error) when (error.Error is ApiError.Http { Message: { } message }
            && message.StartsWith(HintPrefix, StringComparison.Ordinal))
        {
            return message[HintPrefix.Length..];
        }
    }

    private async Task<(KdfConfig Config, string? Salt)> KeySettingsAsync(string email, CancellationToken cancel)
    {
        var parameters = await PreloginAsync(email, cancel);
        var config = parameters.Config();
        return (config, await EffectivePreloginSaltAsync(parameters.Salt, email, cancel));
    }

    /// <summary>
    /// The official cloud: the server's salt only when the flag <c>pm-27060-password-prelogin-from-sdk</c> is on; with
    /// the flag off, missing, or <c>/config</c> failing, null (the email). A self-hosted server's salt stays as sent.
    /// </summary>
    private async Task<string?> EffectivePreloginSaltAsync(string? salt, string email, CancellationToken cancel)
    {
        if (!Environment.IsOfficialCloud)
        {
            return salt;
        }

        if (salt is null)
        {
            return null;
        }

        var normalized = Crypto.Kdf.NormalizedEmail(salt);

        // No configuration request when both give the same bytes.
        if (string.Equals(normalized, Crypto.Kdf.NormalizedEmail(email), StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            return (await ConfigAsync(cancel)).PasswordPreloginFromSdk == true ? normalized : null;
        }
        catch (ApiException)
        {
            return null;
        }
    }

    private Dictionary<string, string> PasswordForm(string email, string secret) => new()
    {
        ["grant_type"] = "password",
        ["username"] = Crypto.Kdf.NormalizedEmail(email),
        ["password"] = secret,
        ["scope"] = "api offline_access",
        ["client_id"] = ClientName,
        ["deviceType"] = DeviceType,
        ["deviceIdentifier"] = _deviceIdentifier,
        ["deviceName"] = DeviceName,
    };

    private static void AddTwoFactor(Dictionary<string, string> form, TwoFactorCode code)
    {
        form["twoFactorProvider"] = code.Provider;
        form["twoFactorToken"] = code.Token;
        form["twoFactorRemember"] = "0";
    }

    private Task<TokenResponse> PasswordGrantAsync(Dictionary<string, string> form, CancellationToken cancel)
    {
        var request = PostForm(Environment.IdentityUrl, "connect/token", form);

        // Official clients retired Auth-Email. Kept for older self-hosted servers.
        if (!Environment.IsOfficialCloud)
        {
            request.Headers["Auth-Email"] = System.Buffers.Text.Base64Url.EncodeToString(Encoding.UTF8.GetBytes(form["username"]));
        }

        return SendAsync(request, TokenResponse.Read, cancel);
    }

    private static SymmetricKeyPair OpenUserKey(string protectedKey, byte[] masterKey)
    {
        using var stretched = SymmetricKeyPair.Stretched(masterKey);
        var raw = EncString.Parse(protectedKey).Decrypt(stretched);
        try
        {
            return SymmetricKeyPair.FromCombined(raw);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(raw);
        }
    }

    private static void Verify(AccountKeys? keys, SymmetricKeyPair userKey, string? privateKey)
    {
        if (keys is null)
        {
            throw new ApiException(new ApiError.AccountVerificationFailed());
        }

        try
        {
            keys.Validate(userKey, privateKey);
        }
        catch (CryptoException error)
        {
            throw new ApiException(new ApiError.AccountVerificationFailed(), error);
        }
    }
}
