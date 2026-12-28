using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Veylo.Crypto;

namespace Veylo.Vault;

/// <summary>A device signed in to the account. The app words what <c>Type</c> is.</summary>
public sealed record DeviceInfo(
    string Id,
    string Name,
    /// <summary>Bitwarden's device type: 6 Windows desktop, 7 macOS desktop, 9 Chrome, 14 web vault…</summary>
    int Type,
    string Identifier,
    string? Created,
    string? LastActive,
    /// <summary>This app's own sign-in (the device identifier it signs in with).</summary>
    bool IsCurrent)
{
    internal static DeviceInfo? From(JsonObject json, string currentIdentifier)
    {
        var id = json["id"] switch
        {
            JsonValue value when value.GetValueKind() is JsonValueKind.String or JsonValueKind.Number => value.ToString(),
            _ => null,
        };
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        var identifier = json["identifier"].Text() ?? "";
        return new DeviceInfo(
            id,
            json["name"].Text() ?? "",
            json["type"].Number() ?? -1,
            identifier,
            json["creationDate"].Text(),
            json["lastActivityDate"].Text() ?? json["revisionDate"].Text(),
            currentIdentifier.Length > 0 && string.Equals(identifier, currentIdentifier, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>Another device asking to sign in without the master password.</summary>
public sealed record SignInRequest(
    string Id,
    /// <summary>Base64 SubjectPublicKeyInfo of the asking device.</summary>
    string PublicKey,
    string DeviceType,
    string IpAddress,
    string? Created)
{
    internal static SignInRequest? From(JsonObject json) => json["id"].Text() is { } id && json["publicKey"].Text() is { } key
        ? new SignInRequest(
            id, key, json["requestDeviceType"].Text() ?? "", json["requestIpAddress"].Text() ?? "", json["creationDate"].Text())
        : null;
}

public enum EmergencyStatus
{
    Invited = 0,
    Accepted = 1,
    Confirmed = 2,
    RecoveryInitiated = 3,
    RecoveryApproved = 4,
}

/// <summary>One emergency access relationship, from either side.</summary>
public sealed record EmergencyContact(
    string Id,
    EmergencyStatus Status,
    /// <summary>Takeover (a new master password) rather than view only.</summary>
    bool Takeover,
    int WaitDays,
    /// <summary>The other person's user id.</summary>
    string? UserId,
    string Email,
    string? Name)
{
    internal static EmergencyContact? From(JsonObject json)
    {
        if (json["id"].Text() is not { Length: > 0 } id)
        {
            return null;
        }

        var status = (EmergencyStatus)(json["status"].Number() ?? 0);
        return new EmergencyContact(
            id,
            Enum.IsDefined(status) ? status : EmergencyStatus.Invited,
            json["type"].Number() == 1,
            json["waitTimeDays"].Number() ?? 7,
            json["granteeId"].Text() ?? json["grantorId"].Text(),
            json["email"].Text() ?? "",
            json["name"].Text());
    }
}

/// <summary>One entry of an organization's event log.</summary>
public sealed record OrgEvent(
    int Type,
    string? ActingUserId,
    string? MemberId,
    string? CipherId,
    string? CollectionId,
    string Date,
    string? IpAddress,
    int? DeviceType)
{
    internal static OrgEvent? From(JsonObject json) => json["type"].Number() is { } type && json["date"].Text() is { } date
        ? new OrgEvent(
            type,
            json["actingUserId"].Text() ?? json["userId"].Text(),
            json["organizationUserId"].Text(),
            json["cipherId"].Text(),
            json["collectionId"].Text(),
            date,
            json["ipAddress"].Text(),
            json["deviceType"].Number())
        : null;
}

/// <summary>A new master password or key settings: what the server stores.</summary>
public sealed record MasterPasswordChange(
    string Email,
    KdfConfig Kdf,
    string Salt,
    string NewHash,
    /// <summary>The user key, wrapped with the new master key.</summary>
    string ProtectedUserKey)
{
    /// <summary>Derives the new master key, which takes as long as a sign-in: call it off the UI thread.</summary>
    public static MasterPasswordChange Create(
        string email, string newPassword, KdfConfig kdf, SymmetricKeyPair userKey, string? salt = null)
    {
        var normalized = Crypto.Kdf.NormalizedEmail(email);
        var effectiveSalt = salt ?? normalized;
        var masterKey = Crypto.Kdf.MasterKey(newPassword, email, kdf, effectiveSalt);
        var combined = userKey.Combined();
        try
        {
            using var stretched = SymmetricKeyPair.Stretched(masterKey);
            return new MasterPasswordChange(
                normalized,
                kdf,
                effectiveSalt,
                Crypto.Kdf.MasterPasswordHash(masterKey, newPassword),
                EncString.Encrypt(combined, stretched).ToString());
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(masterKey);
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(combined);
        }
    }

    /// <summary>Vaultwarden 1.30.5 also reads the KDF fields at the root of a key settings change.</summary>
    internal JsonObject Body(string currentHash, bool changingKdf = false)
    {
        var body = changingKdf ? KdfJson() : new JsonObject();
        body["masterPasswordHash"] = currentHash;
        body["authenticationData"] = new JsonObject
        {
            ["salt"] = Salt, ["kdf"] = KdfJson(), ["masterPasswordAuthenticationHash"] = NewHash,
        };
        body["unlockData"] = new JsonObject
        {
            ["salt"] = Salt, ["kdf"] = KdfJson(), ["masterKeyWrappedUserKey"] = ProtectedUserKey,
        };
        body["newMasterPasswordHash"] = NewHash;
        body["key"] = ProtectedUserKey;
        return body;
    }

    private JsonObject KdfJson() => Kdf switch
    {
        KdfConfig.Pbkdf2 settings => new JsonObject
        {
            ["kdf"] = 0, ["kdfIterations"] = settings.Iterations, ["kdfMemory"] = null, ["kdfParallelism"] = null,
        },
        KdfConfig.Argon2Id settings => new JsonObject
        {
            ["kdf"] = 1,
            ["kdfIterations"] = settings.Iterations,
            ["kdfMemory"] = settings.MemoryMiB,
            ["kdfParallelism"] = settings.Parallelism,
        },
    };

    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(Kdf)).Append(" = ").Append(Kdf);
        return true;
    }
}
