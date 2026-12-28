using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Veylo.Crypto;

namespace Veylo.Vault;

/// <summary>
/// Organizations, bulk edits, account security, devices, sign-in requests, emergency access, equivalent domains and
/// event logs.
/// </summary>
public sealed partial class VaultClient
{
    // Organizations and bulk edits

    /// <summary>
    /// Moves a personal item into an organization, into the given collections. <paramref name="cipher"/> comes from
    /// <see cref="CipherEditor.SharedCipher"/>.
    /// </summary>
    public Task ShareCipherAsync(
        string id, JsonObject cipher, IReadOnlyList<string> collectionIds, CancellationToken cancel = default)
    {
        var copy = (JsonObject)cipher.DeepClone();
        if (CipherOwner is { } owner)
        {
            copy["encryptedFor"] = owner;
        }

        return CallAsync(HttpMethod.Put, $"ciphers/{Segment(id)}/share",
            new JsonObject { ["cipher"] = copy, ["collectionIds"] = WireJson.Strings(collectionIds) }, cancel);
    }

    /// <summary>Sets which collections an organization item is in.</summary>
    public Task SetCollectionsAsync(string cipherId, IReadOnlyList<string> collectionIds, CancellationToken cancel = default) =>
        CallAsync(HttpMethod.Put, $"ciphers/{Segment(cipherId)}/collections_v2",
            new JsonObject { ["collectionIds"] = WireJson.Strings(collectionIds) }, cancel);

    /// <summary>Moves personal items into a folder, or out of any folder with null.</summary>
    public Task MoveCiphersAsync(CipherBatch items, string? folderId, CancellationToken cancel = default) =>
        CallAsync(HttpMethod.Put, "ciphers/move",
            new JsonObject { ["ids"] = WireJson.Strings(items.Ids), ["folderId"] = folderId }, cancel);

    public Task TrashCiphersAsync(CipherBatch items, CancellationToken cancel = default) =>
        CallAsync(HttpMethod.Put, "ciphers/delete", Ids(items), cancel);

    public Task RestoreCiphersAsync(CipherBatch items, CancellationToken cancel = default) =>
        CallAsync(HttpMethod.Put, "ciphers/restore", Ids(items), cancel);

    public Task DeleteCiphersAsync(CipherBatch items, CancellationToken cancel = default) =>
        CallAsync(HttpMethod.Delete, "ciphers", Ids(items), cancel);

    public Task ArchiveCiphersAsync(CipherBatch items, CancellationToken cancel = default) =>
        CallAsync(HttpMethod.Put, "ciphers/archive", Ids(items), cancel);

    public Task LeaveOrganizationAsync(string id, CancellationToken cancel = default) =>
        CallAsync(HttpMethod.Post, $"organizations/{Segment(id)}/leave", null, cancel);

    // Account security

    /// <summary>A user's public key (base64 SubjectPublicKeyInfo), as the server holds it.</summary>
    public async Task<string?> PublicKeyAsync(string userId, CancellationToken cancel = default) =>
        (await CallJsonAsync(HttpMethod.Get, $"users/{Segment(userId)}/public-key", null, cancel))["publicKey"].Text();

    /// <summary>Devices signed in to the account: this one first, then the most recently active.</summary>
    public async Task<IReadOnlyList<DeviceInfo>> DevicesAsync(CancellationToken cancel = default) =>
    [
        .. Data(await CallJsonAsync(HttpMethod.Get, "devices", null, cancel))
            .Select(device => DeviceInfo.From(device, _deviceIdentifier))
            .OfType<DeviceInfo>()
            .OrderByDescending(device => device.IsCurrent)
            .ThenByDescending(device => device.LastActive ?? device.Created ?? "", StringComparer.Ordinal),
    ];

    /// <summary>Signs out every session, this one too.</summary>
    public Task DeauthorizeSessionsAsync(string masterPasswordHash, CancellationToken cancel = default) =>
        CallAsync(HttpMethod.Post, "accounts/security-stamp", new JsonObject { ["masterPasswordHash"] = masterPasswordHash }, cancel);

    public Task ChangeMasterPasswordAsync(
        string currentHash, MasterPasswordChange change, string? hint, CancellationToken cancel = default)
    {
        var body = change.Body(currentHash);
        body["masterPasswordHint"] = hint;
        return CallAsync(HttpMethod.Post, "accounts/password", body, cancel);
    }

    public Task ChangeKdfAsync(string currentHash, MasterPasswordChange change, CancellationToken cancel = default) =>
        CallAsync(HttpMethod.Post, "accounts/kdf", change.Body(currentHash, changingKdf: true), cancel);

    // Sign-in requests ("log in with device")

    /// <summary>Requests of devices waiting for this one to approve their sign-in.</summary>
    public async Task<IReadOnlyList<SignInRequest>> PendingSignInsAsync(CancellationToken cancel = default) =>
    [
        .. Data(await CallJsonAsync(HttpMethod.Get, "auth-requests/pending", null, cancel))
            .Select(SignInRequest.From).OfType<SignInRequest>(),
    ];

    /// <summary>Approves or denies a request. The key is the user key wrapped with the request's public key.</summary>
    public Task AnswerSignInAsync(string id, string? key, bool approve, CancellationToken cancel = default) =>
        CallAsync(HttpMethod.Put, $"auth-requests/{Segment(id)}", new JsonObject
        {
            ["deviceIdentifier"] = _deviceIdentifier,
            ["key"] = key ?? "",
            ["masterPasswordHash"] = null,
            ["requestApproved"] = approve,
        }, cancel);

    /// <summary>As the device asking: a sign-in to be approved from another device. Returns the request id.</summary>
    public async Task<string> RequestSignInAsync(
        string email, byte[] publicKeySpki, string accessCode, CancellationToken cancel = default)
    {
        var answer = await CallJsonAsync(HttpMethod.Post, "auth-requests", new JsonObject
        {
            ["email"] = email,
            ["publicKey"] = Convert.ToBase64String(publicKeySpki),
            ["deviceIdentifier"] = _deviceIdentifier,
            ["accessCode"] = accessCode,
            ["type"] = 0,
        }, cancel);
        return answer["id"].Text() ?? throw new ApiException(new ApiError.UnexpectedResponse(200, "missing request id"));
    }

    /// <summary>
    /// As the device asking: the answer so far, null while there is none. The wrapped user key comes once approved.
    /// </summary>
    public async Task<(bool? Approved, string? Key)> SignInResponseAsync(
        string id, string accessCode, CancellationToken cancel = default)
    {
        var answer = await CallJsonAsync(
            HttpMethod.Get, $"auth-requests/{Segment(id)}/response?code={Segment(accessCode)}", null, cancel);
        var approved = answer["requestApproved"].Boolean();
        // Bitwarden says false from the start: only with the date of the answer does it mean that someone said no.
        if (approved == false && answer["responseDate"].Text() is null) approved = null;
        return (approved, answer["key"].Text());
    }

    // Emergency access

    /// <summary>People this account trusts, or (granted) accounts that trust this one.</summary>
    public async Task<IReadOnlyList<EmergencyContact>> EmergencyContactsAsync(bool granted, CancellationToken cancel = default) =>
    [
        .. Data(await CallJsonAsync(HttpMethod.Get, $"emergency-access/{(granted ? "granted" : "trusted")}", null, cancel))
            .Select(EmergencyContact.From).OfType<EmergencyContact>(),
    ];

    /// <summary>As the invited contact: accepts with the token from the invitation email's link.</summary>
    public Task AcceptEmergencyInviteAsync(string id, string token, CancellationToken cancel = default) =>
        CallAsync(HttpMethod.Post, $"emergency-access/{Segment(id)}/accept", new JsonObject { ["token"] = token }, cancel);

    public Task InviteEmergencyContactAsync(string email, bool takeover, int waitDays, CancellationToken cancel = default) =>
        CallAsync(HttpMethod.Post, "emergency-access/invite",
            new JsonObject { ["email"] = email, ["type"] = takeover ? 1 : 0, ["waitTimeDays"] = waitDays }, cancel);

    /// <summary>Action: confirm (with the key), initiate, approve, reject, delete or reinvite.</summary>
    public Task EmergencyAccessAsync(string action, string id, string? key = null, CancellationToken cancel = default) =>
        action == "delete"
            ? CallAsync(HttpMethod.Delete, $"emergency-access/{Segment(id)}", null, cancel)
            : CallAsync(HttpMethod.Post, $"emergency-access/{Segment(id)}/{Segment(action)}",
                key is null ? null : new JsonObject { ["key"] = key }, cancel);

    /// <summary>
    /// As the trusted contact, once approved: the other account's items and its user key wrapped for this account.
    /// </summary>
    public async Task<(byte[] Ciphers, string? WrappedKey)> EmergencyViewAsync(string id, CancellationToken cancel = default)
    {
        var root = await CallJsonAsync(HttpMethod.Post, $"emergency-access/{Segment(id)}/view", null, cancel);
        return (WireJson.Bytes(root["ciphers"] ?? new JsonArray()), root["keyEncrypted"].Text());
    }

    /// <summary>As the trusted contact, takeover: the other account's key settings and wrapped user key.</summary>
    public async Task<(KdfConfig Kdf, string? WrappedKey)> EmergencyTakeoverAsync(string id, CancellationToken cancel = default)
    {
        var answer = await CallJsonAsync(HttpMethod.Post, $"emergency-access/{Segment(id)}/takeover", null, cancel);
        KdfConfig kdf = answer["kdf"].Number() == 1
            ? new KdfConfig.Argon2Id(
                answer["kdfIterations"].Number() ?? 3, answer["kdfMemory"].Number() ?? 64, answer["kdfParallelism"].Number() ?? 4)
            : new KdfConfig.Pbkdf2(answer["kdfIterations"].Number() ?? 600_000);
        return (kdf, answer["keyEncrypted"].Text());
    }

    public Task EmergencySetPasswordAsync(string id, MasterPasswordChange change, CancellationToken cancel = default) =>
        CallAsync(HttpMethod.Post, $"emergency-access/{Segment(id)}/password",
            new JsonObject { ["newMasterPasswordHash"] = change.NewHash, ["key"] = change.ProtectedUserKey }, cancel);

    // Equivalent domains

    public async Task<DomainRules> DomainRulesAsync(CancellationToken cancel = default) =>
        DomainRules.FromJson(await CallJsonAsync(HttpMethod.Get, "settings/domains", null, cancel));

    /// <summary>Replaces the account's own groups and which built-in groups are off.</summary>
    public Task SaveDomainRulesAsync(DomainRules rules, CancellationToken cancel = default) =>
        CallAsync(HttpMethod.Put, "settings/domains", rules.Body(), cancel);

    // Event logs

    /// <summary>An organization's events between two times (owners and admins).</summary>
    public async Task<IReadOnlyList<OrgEvent>> OrganizationEventsAsync(
        string id, DateTimeOffset start, DateTimeOffset end, CancellationToken cancel = default)
    {
        var path = $"organizations/{Segment(id)}/events?start={Segment(CipherEditor.PreciseTimestamp(start))}"
            + $"&end={Segment(CipherEditor.PreciseTimestamp(end))}";
        return [.. Data(await CallJsonAsync(HttpMethod.Get, path, null, cancel)).Select(OrgEvent.From).OfType<OrgEvent>()];
    }

    /// <summary>Member and user ids to names or emails, for the event log.</summary>
    public async Task<IReadOnlyDictionary<string, string>> OrganizationMembersAsync(string id, CancellationToken cancel = default)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var member in Data(await CallJsonAsync(HttpMethod.Get, $"organizations/{Segment(id)}/users", null, cancel)))
        {
            var label = member["name"].Text() is { Length: > 0 } name ? name : member["email"].Text() ?? "";
            if (member["userId"].Text() is { } user)
            {
                result[user] = label;
            }

            if (member["id"].Text() is { } memberId)
            {
                result[memberId] = label;
            }
        }

        return result;
    }

    // Two-step login (the rest is in VaultClient.TwoStep.cs)

    /// <summary>Each provider's type and whether it is on (0 authenticator, 1 email, 7 WebAuthn, 3 YubiKey, 2 Duo).</summary>
    public async Task<IReadOnlyDictionary<int, bool>> TwoFactorProvidersAsync(CancellationToken cancel = default)
    {
        var result = new Dictionary<int, bool>();
        foreach (var provider in Data(await CallJsonAsync(HttpMethod.Get, "two-factor", null, cancel)))
        {
            if (provider["type"].Number() is { } type)
            {
                result.TryAdd(type, provider["enabled"].Boolean() ?? false);
            }
        }

        return result;
    }

    /// <summary>The one-time code that turns two-step login off if every method is lost.</summary>
    public async Task<string?> TwoFactorRecoveryCodeAsync(string masterPasswordHash, CancellationToken cancel = default) =>
        (await CallJsonAsync(HttpMethod.Post, "two-factor/get-recover",
            new JsonObject { ["masterPasswordHash"] = masterPasswordHash }, cancel))["code"].Text();

    // Plumbing

    /// <summary>The answer as an object with camelCase keys; an empty or unreadable answer has no fields.</summary>
    private async Task<JsonObject> CallJsonAsync(HttpMethod method, string path, JsonNode? body, CancellationToken cancel)
    {
        var answer = await CallAsync(method, path, body, cancel);
        return WireJson.ParseObject(answer) is { } root ? WireJson.NormalizedObject(root) : [];
    }

    private static IEnumerable<JsonObject> Data(JsonObject answer) => (answer["data"] as JsonArray ?? []).OfType<JsonObject>();

    private static JsonObject Ids(CipherBatch items) => new() { ["ids"] = WireJson.Strings(items.Ids) };
}
