using System.Text;
using System.Text.Json;
using Veylo.Crypto;

namespace Veylo.Vault;

/// <summary>The account's key-derivation settings, as <c>accounts/prelogin</c> answers.</summary>
public sealed partial record PreloginResponse(int Kdf, int KdfIterations, int? KdfMemory, int? KdfParallelism, string? Salt)
{
    internal static PreloginResponse Read(WireObject json)
    {
        var salt = json.OptionalString("salt");
        if (json.OptionalObject("kdfSettings") is { } settings)
        {
            return new(settings.RequiredInt("kdfType"), settings.RequiredInt("iterations"),
                settings.OptionalInt("memory"), settings.OptionalInt("parallelism"), salt);
        }

        return new(json.RequiredInt("kdf"), json.RequiredInt("kdfIterations"),
            json.OptionalInt("kdfMemory"), json.OptionalInt("kdfParallelism"), salt);
    }
}

/// <summary>The answer of <c>connect/token</c>.</summary>
public sealed record TokenResponse(
    string AccessToken,
    string? RefreshToken,
    int ExpiresIn,
    /// <summary>The user key, encrypted with the stretched master key.</summary>
    string? Key,
    AccountKeys? AccountKeys,
    string? PrivateKey)
{
    internal static TokenResponse Read(WireObject json) => new(
        json.RequiredString("access_token"),
        json.OptionalString("refresh_token"),
        json.RequiredInt("expires_in"),
        json.OptionalString("key"),
        json.Optional("accountKeys", AccountKeysJson.Read),
        json.OptionalString("privateKey"));

    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(ExpiresIn)).Append(" = ").Append(ExpiresIn);
        return true;
    }
}

/// <summary>The error body of a failed call; two-step challenges arrive this way.</summary>
public sealed record TokenErrorResponse(
    string? Error,
    string? ErrorDescription,
    string? Message,
    IReadOnlyList<string>? TwoFactorProviders)
{
    internal static TokenErrorResponse Read(WireObject json) => new(
        json.OptionalString("error"),
        json.OptionalString("error_description"),
        json.OptionalString("message"),
        // Provider ids arrive as strings or numbers depending on server version.
        json.OptionalList("twoFactorProviders", static (element, name) => element.ValueKind == JsonValueKind.Number
            ? WireObject.ReadInt(element, name).ToString(System.Globalization.CultureInfo.InvariantCulture)
            : WireObject.ReadString(element, name)));
}

/// <summary>Reads the V2 account keys, which live in <see cref="Veylo.Crypto"/> and know nothing about JSON.</summary>
internal static class AccountKeysJson
{
    public static AccountKeys Read(WireObject json) => new(
        json.Optional("signatureKeyPair", static keys => new AccountKeys.SignatureKeyPair(
            keys.RequiredString("wrappedSigningKey"), keys.RequiredString("verifyingKey"))),
        json.Optional("publicKeyEncryptionKeyPair", static keys => new AccountKeys.EncryptionKeyPair(
            keys.RequiredString("wrappedPrivateKey"), keys.OptionalString("publicKey"), keys.OptionalString("signedPublicKey"))),
        json.Optional("securityState", static state => new AccountKeys.SecurityStateProof(
            state.RequiredString("securityState"), state.RequiredInt("securityVersion"))));
}
