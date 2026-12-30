using System.Text;
using System.Text.Json.Serialization;

namespace Veylo.Bridge;

/// <summary>What the browser extension asks. The names are those of <c>extension/lib/protocol.ts</c>.</summary>
public static class BrowserCommands
{
    /// <summary>The logins of a page: names and usernames only.</summary>
    public const string Match = "match";

    /// <summary>One login's username, password and code, to put into the page.</summary>
    public const string Fill = "fill";

    /// <summary>Offers to save what was typed into the page.</summary>
    public const string Save = "save";

    /// <summary>Copies one field to the clipboard. The app copies, so the value never reaches the extension.</summary>
    public const string Copy = "copy";

    public const string Generate = "generate";

    /// <summary>The logins waiting to be saved for the page's site, and the answer to one.</summary>
    public const string Pending = "pending";

    /// <summary>Looks up a login by name, for a page that has none.</summary>
    public const string Search = "search";

    /// <summary>Adds the page's site to the login a <see cref="Fill"/> was just approved for.</summary>
    public const string Remember = "remember";
}

/// <summary>One request of the extension. It does not print what was typed.</summary>
public sealed record BridgeRequest
{
    public string? Command { get; init; }

    public string? Query { get; init; }

    /// <summary>The page's address, as the browser gave it to the extension.</summary>
    public string? Url { get; init; }

    public string? Username { get; init; }

    public string? Password { get; init; }

    /// <summary>For <c>copy</c>: username, password or totp. For <c>generate</c>: password, passphrase, username or email.</summary>
    public string? Field { get; init; }

    public int? Length { get; init; }

    public bool? Uppercase { get; init; }

    public bool? Lowercase { get; init; }

    public bool? Digits { get; init; }

    public bool? Symbols { get; init; }

    public bool? AvoidAmbiguous { get; init; }

    public int? MinNumbers { get; init; }

    public int? MinSpecial { get; init; }

    public string? Separator { get; init; }

    public bool? Capitalize { get; init; }

    public bool? IncludeNumber { get; init; }

    public bool? Codes { get; init; }

    /// <summary>The person asked, with the icon or the shortcut.</summary>
    public bool? Reveal { get; init; }

    public bool? Foreground { get; init; }

    public bool? Silent { get; init; }

    public bool? CopyTotp { get; init; }

    /// <summary>The login was picked from a search, so it may be for another site.</summary>
    public bool? AnySite { get; init; }

    public bool? Remember { get; init; }

    /// <summary>Added by the host: the extension that started it.</summary>
    public string? Origin { get; init; }

    /// <summary>Added by the host: the program that started it.</summary>
    public string? Browser { get; init; }

    /// <summary>For <c>pending</c>: the unlocked account picked on the page's card.</summary>
    public string? Account { get; init; }

    /// <summary>
    /// For <c>pending</c>, with <c>save</c>: the folder of that account. Empty is no folder; null keeps the one of the
    /// attempt before.
    /// </summary>
    public string? Folder { get; init; }

    /// <summary>
    /// For <c>pending</c>, with <c>save</c>: which of the row's <see cref="BridgeRow.LoginChoices"/> to update. Empty
    /// saves a new login; null is no choice, which is not enough when there are several.
    /// </summary>
    public string? LoginChoice { get; init; }

    public string? Provider { get; init; }

    public string? CurrentPassword { get; init; }

    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(Command)).Append(" = ").Append(Command);
        return true;
    }
}

/// <summary>One login, or one account, in a reply. It does not print its code.</summary>
public sealed record BridgeRow
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public string Detail { get; init; } = "";

    public int? TotpPeriod { get; init; }

    /// <summary>The site's icon as a PNG in base64.</summary>
    public string? Icon { get; init; }

    public string? Code { get; init; }

    public bool? Exact { get; init; }

    public bool? Passkey { get; init; }

    /// <summary>For <c>pending</c>: how the account that Save writes to is called. It is no identifier.</summary>
    public string? Account { get; init; }

    public string? AccountId { get; init; }

    /// <summary>For <c>pending</c>: the folder of an attempt before. Its name is told only by <c>folders</c>.</summary>
    public string? FolderId { get; init; }

    /// <summary>
    /// For <c>pending</c>: the logins that can be updated, when the user has to say which. Empty when none of them is
    /// there any more.
    /// </summary>
    public IReadOnlyList<BridgeRow>? LoginChoices { get; init; }

    /// <summary>For <c>pending</c>: what was chosen at an attempt before.</summary>
    public string? LoginChoice { get; init; }

    public string? Provider { get; init; }

    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(Id)).Append(" = ").Append(Id);
        return true;
    }
}

/// <summary>The answer to a request. It does not print what it carries.</summary>
public sealed record BridgeReply
{
    public required bool Ok { get; init; }

    public string? Value { get; init; }

    public string? Username { get; init; }

    public string? Password { get; init; }

    public string? Totp { get; init; }

    public int? TotpRemaining { get; init; }

    public int? TotpPeriod { get; init; }

    public bool? TotpCopied { get; init; }

    public IReadOnlyList<BridgeRow>? Rows { get; init; }

    public string? Error { get; init; }

    /// <summary>Why it failed, for the extension to word: see <see cref="BridgeCodes"/>.</summary>
    public string? Code { get; init; }

    public bool? AutoShow { get; init; }

    public bool? CanSearch { get; init; }

    /// <summary>For <c>pending</c>: the unlocked accounts a new login can go to, when there is a choice.</summary>
    public IReadOnlyList<BridgeRow>? Accounts { get; init; }

    // The extension is updated apart from the app. An app without these two takes "folders" and "shown" for Discard.

    /// <summary>For <c>pending</c>: the app lists the folders of an account, and saves a new login to one.</summary>
    public bool? CanChooseFolder { get; init; }

    /// <summary>For <c>pending</c>: the app wants to know when the page's card is seen.</summary>
    public bool? CanReportShown { get; init; }

    public int? Length { get; init; }

    public bool? Uppercase { get; init; }

    public bool? Lowercase { get; init; }

    public bool? Digits { get; init; }

    public bool? Symbols { get; init; }

    public bool? AvoidAmbiguous { get; init; }

    public int? MinNumbers { get; init; }

    public int? MinSpecial { get; init; }

    public string? Separator { get; init; }

    public bool? Capitalize { get; init; }

    public bool? IncludeNumber { get; init; }

    public double? EntropyBits { get; init; }

    public static BridgeReply Success(string value) => new() { Ok = true, Value = value };

    public static BridgeReply Failure(string error, string? code = null) => new() { Ok = false, Error = error, Code = code };

    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(Ok)).Append(" = ").Append(Ok).Append(", ").Append(nameof(Code)).Append(" = ").Append(Code);
        return true;
    }
}

public static class BridgeCodes
{
    public const string AppNotRunning = "app_not_running";
    public const string ConnectionDisabled = "connection_disabled";
    public const string VaultLocked = "vault_locked";

    /// <summary>The account a login should go to is not unlocked.</summary>
    public const string SaveAccount = "save_account";

    /// <summary>The folder a login should go to is not in that account.</summary>
    public const string SaveFolder = "save_folder";

    /// <summary>It has to be said which login to update, or the one that was said changed or went away.</summary>
    public const string SaveLogin = "save_login";

    /// <summary>The login no longer waits: it was answered elsewhere, or a newer one took its place.</summary>
    public const string SaveGone = "save_gone";

    /// <summary>The login is being saved at the moment.</summary>
    public const string SaveBusy = "save_busy";
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(BridgeRequest))]
[JsonSerializable(typeof(BridgeReply))]
public sealed partial class BridgeJson : JsonSerializerContext;
