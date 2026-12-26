using System.Text;
using System.Text.Json.Nodes;

namespace Veylo.Vault;

/// <summary>What <c>two-factor/get-authenticator</c> answers.</summary>
public sealed record AuthenticatorSetup(
    /// <summary>The secret to scan.</summary>
    string Key,
    bool Enabled,
    /// <summary>
    /// Proves the password was checked, for turning on with this key. Short-lived (5 minutes on Vaultwarden). Null on
    /// servers that check the password again instead (Vaultwarden before 1.37.5).
    /// </summary>
    string? VerificationToken)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(Enabled)).Append(" = ").Append(Enabled);
        return true;
    }

    /// <summary>The key is under <c>authenticator</c> on newer servers and at the top level on older ones.</summary>
    internal static AuthenticatorSetup? Read(WireObject answer)
    {
        var details = answer.Raw("authenticator") is { ValueKind: System.Text.Json.JsonValueKind.Object } nested
            ? WireObject.From(nested, "authenticator")
            : answer;
        return details.Raw("key") is { ValueKind: System.Text.Json.JsonValueKind.String } key && key.GetString() is { Length: > 0 } text
            ? new AuthenticatorSetup(
                text,
                details.Raw("enabled") is { ValueKind: System.Text.Json.JsonValueKind.True },
                StringOrNull(answer, "userVerificationToken"))
            : null;
    }

    internal static string? StringOrNull(WireObject json, string name) =>
        json.Raw(name) is { ValueKind: System.Text.Json.JsonValueKind.String } value ? value.GetString() : null;
}

/// <summary>
/// The two-step login requests that the ported two-factor tests cover. The rest of the account settings belongs to a
/// later phase.
/// </summary>
public sealed partial class VaultClient
{
    /// <summary>A new authenticator secret to scan (or the current one), and whether it is on.</summary>
    public async Task<AuthenticatorSetup> AuthenticatorSetupAsync(string masterPasswordHash, CancellationToken cancel = default)
    {
        var answer = await CallAsync(HttpMethod.Post, "two-factor/get-authenticator",
            new JsonObject { ["masterPasswordHash"] = masterPasswordHash }, cancel);
        return ReadAnswer(answer, AuthenticatorSetup.Read)
            ?? throw new ApiException(new ApiError.UnexpectedResponse(200, "missing authenticator key"));
    }

    /// <summary>Turns the authenticator on. Newer servers check the setup's token, older ones the password.</summary>
    public async Task EnableAuthenticatorAsync(
        AuthenticatorSetup setup, string code, string masterPasswordHash, CancellationToken cancel = default)
    {
        var body = new JsonObject { ["key"] = setup.Key, ["token"] = code, ["masterPasswordHash"] = masterPasswordHash };
        if (setup.VerificationToken is { } token)
        {
            body["userVerificationToken"] = token;
        }

        await CallAsync(HttpMethod.Put, "two-factor/authenticator", body, cancel);
    }

    /// <summary>
    /// Turns one method off. Vaultwarden 1.37.5 and later dropped the shared <c>two-factor/disable</c> (404): there,
    /// each method has its own DELETE, confirmed with a token from reading its settings. The shared one goes first
    /// because older servers can refuse to read a method they are not set up for, yet still turn it off.
    /// </summary>
    public async Task DisableTwoFactorAsync(int type, string masterPasswordHash, CancellationToken cancel = default)
    {
        try
        {
            await CallAsync(HttpMethod.Put, "two-factor/disable",
                new JsonObject { ["type"] = type, ["masterPasswordHash"] = masterPasswordHash }, cancel);
        }
        catch (ApiException error) when (error.Error is ApiError.Http { Status: 404 } && Method(type) is not null)
        {
            var (name, path) = Method(type)!.Value;
            var answer = await CallAsync(HttpMethod.Post, $"two-factor/get-{name}",
                new JsonObject { ["masterPasswordHash"] = masterPasswordHash }, cancel);
            var (token, key) = ReadAnswer(answer, static json => (
                AuthenticatorSetup.StringOrNull(json, "userVerificationToken"), AuthenticatorSetup.Read(json)?.Key));
            if (token is null)
            {
                throw;
            }

            var body = new JsonObject { ["userVerificationToken"] = token };
            if (type == 0 && key is not null)
            {
                body["key"] = key;
            }

            await CallAsync(HttpMethod.Delete, $"two-factor/{path}", body, cancel);
        }

        static (string Name, string Path)? Method(int type) => type switch
        {
            0 => ("authenticator", "authenticator"),
            1 => ("email", "email"),
            2 => ("duo", "duo"),
            3 => ("yubikey", "yubikey"),
            7 => ("webauthn", "webauthn/all"),
            _ => null,
        };
    }

    /// <summary>Emails a code to <paramref name="email"/>, the first step of turning email codes on.</summary>
    public async Task SendTwoFactorEmailAsync(string email, string masterPasswordHash, CancellationToken cancel = default)
    {
        var body = await EmailSetupBodyAsync(new JsonObject { ["email"] = email }, masterPasswordHash, cancel);
        await CallAsync(HttpMethod.Post, "two-factor/send-email", body, cancel);
    }

    public async Task EnableEmailTwoFactorAsync(
        string email, string code, string masterPasswordHash, CancellationToken cancel = default)
    {
        var body = await EmailSetupBodyAsync(new JsonObject { ["email"] = email, ["token"] = code }, masterPasswordHash, cancel);
        await CallAsync(HttpMethod.Put, "two-factor/email", body, cancel);
    }

    /// <summary>
    /// Adds the proof each server wants: older ones the password, newer ones a token from <c>get-email</c>. Asked for
    /// at each step, because the token can run out while the email is on its way.
    /// </summary>
    private async Task<JsonObject> EmailSetupBodyAsync(JsonObject body, string masterPasswordHash, CancellationToken cancel)
    {
        body["masterPasswordHash"] = masterPasswordHash;
        var answer = await CallAsync(HttpMethod.Post, "two-factor/get-email",
            new JsonObject { ["masterPasswordHash"] = masterPasswordHash }, cancel);
        if (ReadAnswer(answer, static json => AuthenticatorSetup.StringOrNull(json, "userVerificationToken")) is { } token)
        {
            body["userVerificationToken"] = token;
        }

        return body;
    }

    /// <summary>An authorized call to the API with an optional JSON body; returns the answer's bytes.</summary>
    private Task<byte[]> CallAsync(HttpMethod method, string path, JsonNode? body, CancellationToken cancel)
    {
        var request = CreateRequest(Environment.ApiUrl, path, method);
        return SendRawAsync(Authorized(body is null ? request : WithJson(request, body)), cancel);
    }

    /// <summary>Reads an answer that may be empty or not an object at all, which counts as having no fields.</summary>
    private static T ReadAnswer<T>(byte[] answer, Func<WireObject, T> read)
    {
        try
        {
            return WireObject.Parse(answer, read);
        }
        catch (WireFormatException)
        {
            return WireObject.Parse("{}"u8.ToArray(), read);
        }
    }
}
