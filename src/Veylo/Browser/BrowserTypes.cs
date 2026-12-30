using System.Globalization;
using System.Text;
using Veylo.Text;
using Veylo.Vault;

namespace Veylo.Browser;

/// <summary>Where the browser extension's host reaches the app.</summary>
public interface IBrowserChannel : IDisposable
{
    /// <param name="answer">Turns one request into its reply. It is called on any thread.</param>
    /// <returns>False when the app cannot listen, such as while another copy does.</returns>
    bool Start(Func<byte[], CancellationToken, Task<byte[]>> answer);

    /// <summary>Stops listening. <see cref="Start"/> may be called again.</summary>
    void Stop();
}

/// <summary>
/// A login the browser saw submitted, waiting for Save or Discard. In memory only; it prints only its id. What
/// depends on the vault as it is now (<see cref="Choices"/>, <see cref="AccountLabel"/>, <see cref="FolderName"/>) is
/// looked up each time the list is read.
/// </summary>
public sealed record PendingLoginSave
{
    public string Id { get; } = Guid.NewGuid().ToString("N");

    public required string Host { get; init; }

    public required string Scheme { get; init; }

    public required string Username { get; init; }

    public required string Password { get; init; }

    /// <summary>The logins it may replace the password of; none for a new login.</summary>
    public IReadOnlyList<LoginUpdateTarget> Targets { get; init; } = [];

    /// <summary>
    /// The logins to choose from, when a plain yes is not enough: several match, or the only one changed or went away,
    /// which leaves an empty list. Null when there is nothing to choose.
    /// </summary>
    public IReadOnlyList<LoginChoice>? Choices { get; init; }

    /// <summary>What was chosen at the last attempt: the id of a choice, or empty for a new login.</summary>
    public string? ChosenLogin { get; init; }

    /// <summary>Where Save writes a new login: decided when it was submitted, until the user chooses another.</summary>
    public required SaveDestination Destination { get; init; }

    /// <summary>The account's name, with more than one saved: every prompt says which vault Save writes to.</summary>
    public string? AccountLabel { get; init; }

    public string? FolderName { get; init; }

    /// <summary>The page's own card asks about it, so that no notification has to.</summary>
    public bool IsOnPage { get; init; }

    /// <summary>It is being written. It stays in the list, to be there again when that fails.</summary>
    public bool IsSaving { get; init; }

    /// <summary>What went wrong at the last attempt.</summary>
    public string? Problem { get; init; }

    /// <summary>Remembers a "Sign in with" instead of a password, which is then empty.</summary>
    public SignInProvider? Provider { get; init; }

    public bool RequiresChoice =>
        Choices is not null || Targets.Count > 1 || (Targets.Count > 0 && ChosenLogin is not null);

    /// <summary>A plain yes updates a login.</summary>
    public bool IsUpdate => Targets.Count == 1 && !RequiresChoice;

    public string? ExistingName => IsUpdate ? Targets[0].Name : null;

    public string Key => MakeKey(Host, Username, Provider);

    public static string MakeKey(string host, string username, SignInProvider? provider) =>
        host + "\0" + username.ToLowerInvariant() + (provider is { } named ? "\0" + named.Id() : "");

    /// <summary>The id of a choice belongs to this login that waits, so that the one of another never fits.</summary>
    public string ChoiceId(int target) => Id + "-" + target.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// What Save does with that choice. Null when it may do nothing: no choice where one is needed, or one that is
    /// unknown or no longer there.
    /// </summary>
    public SaveAction? ActionFor(string? choice)
    {
        if (!RequiresChoice)
        {
            return choice is not null ? null : IsUpdate ? new SaveAction.Update(Targets[0]) : new SaveAction.Add();
        }

        if (choice is null) return null;
        if (choice.Length == 0) return new SaveAction.Add();
        if (Choices is { } open && open.All(login => login.Id != choice)) return null;
        for (var i = 0; i < Targets.Count; i++)
        {
            if (ChoiceId(i) == choice) return new SaveAction.Update(Targets[i]);
        }

        return null;
    }

    /// <summary>This with the choices there are now. A login that changed or went away is left out.</summary>
    /// <param name="account">The name of a login's account, empty when there is only one; null when the login is not there.</param>
    public PendingLoginSave WithChoices(Func<LoginUpdateTarget, string?> account, AppText text)
    {
        if (Targets.Count == 0) return this with { Choices = null };
        List<(int Index, LoginUpdateTarget Target, string Detail)> there = [with(capacity: Targets.Count)];
        for (var i = 0; i < Targets.Count; i++)
        {
            if (account(Targets[i]) is not { } name) continue;
            var username = Targets[i].Username is { Length: > 0 } user ? user : text.NoUsername;
            there.Add((i, Targets[i], name.Length > 0 ? username + " · " + name : username));
        }

        var unasked = this with { Choices = null };
        // The only login it could update is gone: a yes to that must not quietly become a new login.
        if (there.Count > 0 && !unasked.RequiresChoice) return unasked;
        return unasked with
        {
            Choices =
            [
                .. there.Select(row => new LoginChoice(ChoiceId(row.Index), row.Target.Name, there.Exists(other =>
                        other.Index != row.Index && other.Target.Name == row.Target.Name && other.Detail == row.Detail)
                    ? Distinct(row.Index, row.Detail, text)
                    : row.Detail)),
            ],
        };
    }

    // Two that look alike: what tells them apart comes first, so that a narrow list does not cut it off. No folder, no
    // password and not the whole id.
    string Distinct(int index, string detail, AppText text)
    {
        const int Shown = 6;
        var target = Targets[index];
        var end = target.ItemId.Length > Shown ? target.ItemId[^Shown..] : null;
        var unique = end is not null
            && Targets.Count(other => other.ItemId.EndsWith(end, StringComparison.Ordinal)) == 1;
        var tag = "#" + (unique ? end : (index + 1).ToString(CultureInfo.InvariantCulture));
        return target.Revised is { } revised
            ? $"{tag} · {text.EditedOn(revised.ToLocalTime().ToString("g", text.Culture))} · {detail}"
            : $"{tag} · {detail}";
    }

    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(Id)).Append(" = ").Append(Id);
        return true;
    }
}

/// <summary>A login that a waiting one can update.</summary>
/// <param name="Id">Good only for that waiting login. It says nothing about the item.</param>
public sealed record LoginChoice(string Id, string Name, string Detail);

/// <summary>What Save does.</summary>
public closed record SaveAction
{
    public sealed record Add : SaveAction;

    public sealed record Update(LoginUpdateTarget Target) : SaveAction;
}

/// <summary>Where a new login goes.</summary>
/// <param name="FolderId">Null for no folder.</param>
public sealed record SaveDestination(string AccountId, string? FolderId = null)
{
    /// <summary>Another account starts without a folder. Null keeps what is there; an empty folder takes it away.</summary>
    public SaveDestination With(string? account, string? folder)
    {
        var next = account is null || account == AccountId ? this : new SaveDestination(account);
        return folder is null ? next : next with { FolderId = folder.Length > 0 ? folder : null };
    }

    /// <param name="folders">Those of the account; null while it is not unlocked.</param>
    public bool IsAvailable(IReadOnlyList<Grouping>? folders) =>
        folders is not null && (FolderId is null || folders.Any(folder => folder.Id == FolderId));
}

/// <summary>How a waiting login is worded, in the app's list and in its notification. Never the password.</summary>
public static class PendingSaveText
{
    public static string Title(this PendingLoginSave save, AppText text) =>
        save.Choices is { Count: > 0 } ? text.ChooseLoginFor(Site(save))
        : save.Provider is { } provider ? text.RememberSignIn(Site(save), provider.DisplayName())
        : save.ExistingName is { } name ? text.UpdatePasswordFor(name)
        : text.SaveLoginFor(Site(save));

    public static string Login(this PendingLoginSave save, AppText text) =>
        (save.Username.Length > 0 ? save.Username : text.NoUsername) + " · " + save.Host;

    /// <summary>Where it goes, when that is worth saying: one of several accounts, or a folder.</summary>
    public static string? Goal(this PendingLoginSave save, AppText text) => (save.AccountLabel, save.FolderName) switch
    {
        (null, null) => null,
        ({ } account, null) => text.SavesTo(account),
        (null, { } folder) => text.SavesTo(folder),
        ({ } account, { } folder) => text.SavesTo(account + " › " + folder),
    };

    public static string Verb(this PendingLoginSave save, AppText text) => save.IsUpdate ? text.Update : text.Save;

    /// <summary>The names of accounts. Two servers can have an account with the same email.</summary>
    public static IReadOnlyDictionary<string, string> AccountLabels(IEnumerable<SavedAccount> accounts)
    {
        Dictionary<string, string> labels = [with(StringComparer.Ordinal)];
        foreach (var same in accounts.GroupBy(account => account.Email, StringComparer.OrdinalIgnoreCase))
        {
            var several = same.Skip(1).Any();
            foreach (var account in same)
            {
                labels[account.Id] = several ? account.Email + " · " + account.Environment.DisplayHost : account.Email;
            }
        }

        return labels;
    }

    static string Site(PendingLoginSave save) =>
        save.Host.StartsWith("www.", StringComparison.Ordinal) ? save.Host[4..] : save.Host;
}

/// <summary>A browser waiting for the user to allow something. It is answered once.</summary>
public sealed class BrowserApproval
{
    readonly TaskCompletionSource<bool> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The browser's name.</summary>
    public required string Browser { get; init; }

    /// <summary>What it wants to do, naming the item and the site.</summary>
    public required string Action { get; init; }

    /// <summary>Set when the item asks for the master password before this.</summary>
    public VaultItem? Confirm { get; init; }

    public Task<bool> Answer => _answer.Task;

    public void Allow() => _answer.TrySetResult(true);

    public void Deny() => _answer.TrySetResult(false);
}
