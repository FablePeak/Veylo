using Veylo.Bridge;
using Veylo.Services;
using Veylo.Vault;

namespace Veylo.Browser;

/// <summary>Logins the browser saw submitted. Nothing is written until the user answers.</summary>
public sealed partial class BrowserBridge
{
    public const int MaxPendingSaves = 8;

    readonly List<PendingLoginSave> _pending = [];

    // Discarded: quiet until the vault locks. A new password for the same login asks again.
    readonly HashSet<string> _declined = [with(StringComparer.Ordinal)];

    /// <summary>What waits for Save or Discard, newest last, with the choices and names of this moment.</summary>
    public IReadOnlyList<PendingLoginSave> PendingSaves
    {
        get
        {
            if (_pending.Count == 0) return [];
            var labels = PendingSaveText.AccountLabels(_app.Accounts);
            return [.. _pending.Select(pending => Current(pending, labels))];
        }
    }

    /// <summary>How many wait. It looks nothing up.</summary>
    public int PendingSaveCount => _pending.Count;

    public event Action? PendingSavesChanged;

    void ClearSaves()
    {
        _declined.Clear();
        if (_pending.Count == 0) return;
        _pending.Clear();
        PendingSavesChanged?.Invoke();
    }

    BridgeReply Save(BridgeRequest request)
    {
        if (!IsUnlocked) return Locked();
        if (Page(request.Url) is not { } page) return BridgeReply.Failure(_app.Text.BrowserNothingToSave);

        var host = page.Host.ToLowerInvariant();
        var username = (request.Username ?? "").Trim();
        // "Sign in with": only a provider of our own list. An account name the page made up that is not an email is
        // dropped, not the save: how to sign in is still worth keeping.
        if (request.Provider is { } id)
        {
            if (SignInProviders.FromId(id) is not { } provider || request.Password is not null)
            {
                return BridgeReply.Failure(_app.Text.BrowserNothingToSave);
            }

            var email = SignInProviders.IsEmail(username) ? username : "";
            return BridgeReply.Success(Queue(host, page.Scheme, email, "", null, provider));
        }

        if (request.Password is not { Length: > 0 } password)
        {
            return BridgeReply.Failure(_app.Text.BrowserNothingToSave);
        }

        // Filled from a search a moment ago, by choice without adding the site: not a new login.
        if (_filledFromSearch.TryGetValue(host, out var filled) && Items.Any(item =>
                filled.Contains(item.Id) && item.Password == password
                && (username.Length == 0 || (item.Username ?? "").Equals(username, StringComparison.OrdinalIgnoreCase))))
        {
            return BridgeReply.Success("unchanged");
        }

        return BridgeReply.Success(Queue(host, page.Scheme, username, password, request.CurrentPassword, null));
    }

    /// <returns><c>unchanged</c>, <c>ignored</c>, <c>skipped</c> (discarded before) or <c>pending</c>.</returns>
    string Queue(
        string host, string scheme, string username, string password, string? currentPassword, SignInProvider? provider)
    {
        var decision = provider is { } named
            ? LoginSaveRules.Decide(host, username, named, Items)
            : LoginSaveRules.Decide(host, username, password, currentPassword, Items);
        IReadOnlyList<LoginUpdateTarget> targets = [];
        switch (decision)
        {
            case LoginSaveDecision.Unchanged:
                return "unchanged";
            case LoginSaveDecision.Ignore:
                return "ignored";
            case LoginSaveDecision.Update update:
                targets = update.Targets;
                break;
            case LoginSaveDecision.Add:
                break;
        }

        var key = PendingLoginSave.MakeKey(host, username, provider);
        if (_declined.Contains(key + "\0" + password)) return "skipped";

        // Where Save writes is decided now, so that unlocking another account later does not change it. An update stays
        // in the login's account; a new login goes to the first one. With several accounts every prompt names it.
        var account = targets is [var only] ? only.AccountId : _app.Sources[0].Account.Id;

        // One entry per site and username: a retry after a typo takes the place of the first attempt. The same password
        // under another username on the site is the same attempt with the username edited, so it replaces too.
        if (_pending.Find(save => save.Key == key) is { } same && same.Password == password
            && same.Targets.SequenceEqual(targets))
        {
            return "pending";
        }

        _pending.RemoveAll(save => save.Key == key || (save.Host == host && save.Password == password));
        _pending.Add(new PendingLoginSave
        {
            Host = host,
            Scheme = scheme,
            Username = username,
            Password = password,
            Targets = targets,
            Destination = new SaveDestination(account),
            Provider = provider,
        });
        while (_pending.Count > MaxPendingSaves) _pending.RemoveAt(0);
        PendingSavesChanged?.Invoke();
        return "pending";
    }

    PendingLoginSave Current(PendingLoginSave pending, IReadOnlyDictionary<string, string> labels)
    {
        var current = pending.WithChoices(
            target => Existing(target) is null ? null : _app.Accounts.Count > 1 ? labels.GetValueOrDefault(target.AccountId, "") : "",
            _app.Text);
        var source = Unlocked(pending.Destination.AccountId);
        return current with
        {
            AccountLabel = source is null ? _app.Text.AccountUnavailable
                : _app.Accounts.Count > 1 ? labels.GetValueOrDefault(source.Account.Id) : null,
            FolderName = source is null || pending.Destination.FolderId is not { } id ? null
                : source.Folders.FirstOrDefault(folder => folder.Id == id)?.Name ?? _app.Text.FolderUnavailable,
        };
    }

    PendingLoginSave Current(PendingLoginSave pending) => Current(pending, PendingSaveText.AccountLabels(_app.Accounts));

    // The login as it was when the other one was submitted, or null.
    VaultItem? Existing(LoginUpdateTarget target) => Unlocked(target.AccountId)?.Items.FirstOrDefault(target.Matches);

    // The page's own save card: the same waiting logins as the app's list, for this site only.
    async Task<BridgeReply> PendingAsync(BridgeRequest request)
    {
        if (!IsUnlocked) return Locked();
        if (Page(request.Url) is not { } page) return new BridgeReply { Ok = true, Rows = [] };

        var host = page.Host.ToLowerInvariant();
        if (request.Query is not { } id) return Listed(host);
        if (_pending.Find(save => save.Id == id && save.Host == host) is not { } waiting) return SaveGone();
        if (waiting.IsSaving) return SaveBusy();
        var pending = Current(waiting);
        switch (request.Field)
        {
            case "shown":
                SetOnPage(waiting);
                return BridgeReply.Success("shown");
            case "folders":
                return await FoldersAsync(pending, request);
            case "never":
                return await AnswerSaveAsync(id, save: false);
            case "save":
                break;
            default:
                return BridgeReply.Failure(_app.Text.BrowserUnsupported);
        }

        // Replacing a password from a page is asked about every time, also while an approval stands: a script of the page
        // could submit its own form.
        switch (pending.ActionFor(request.LoginChoice))
        {
            case null:
                return ChooseLogin();
            case SaveAction.Add:
                break;
            case SaveAction.Update(var target):
                // An account and a folder picked on the card: only for a new login, since an update stays where the
                // login is.
                if ((request.Account ?? request.Folder) is not null) return ChooseAccount();
                if (Existing(target) is not { } existing) return LoginUnavailable();
                var source = Unlocked(target.AccountId);
                var action = Named(pending, target, request.LoginChoice, host);
                if (!await ApproveAsync(action, request.Browser, existing, once: true)) return Denied();

                // Read again: it may have been answered in the app while the approval waited.
                if (_pending.Find(save => save.Id == id) is not { } still) return SaveGone();
                if (still.IsSaving) return SaveBusy();
                if (!ReferenceEquals(Unlocked(target.AccountId), source)) return LoginUnavailable();
                break;
        }

        return await AnswerSaveAsync(id, save: true, request.Account, request.Folder, request.LoginChoice);
    }

    BridgeReply Listed(string host)
    {
        var offers = PendingSaves.Where(save => save.Host == host).ToList();
        var open = offers.FindAll(save => !save.IsSaving);
        // Not an empty list, which would take the card away in the middle of its own answer.
        if (open.Count == 0 && offers.Count > 0) return SaveBusy();

        var labels = PendingSaveText.AccountLabels(_app.Accounts);
        return new BridgeReply
        {
            Ok = true,
            Rows =
            [
                .. open.Select(save => new BridgeRow
                {
                    Id = save.Id,
                    Name = save.ExistingName ?? "",
                    Detail = save.Username,
                    Account = save.AccountLabel,
                    AccountId = save.Destination.AccountId,
                    FolderId = save.Destination.FolderId,
                    LoginChoices = save.Choices is { } choices
                        ? [.. choices.Select(choice => new BridgeRow { Id = choice.Id, Name = choice.Name, Detail = choice.Detail })]
                        : null,
                    LoginChoice = save.Choices is null ? null : save.ChosenLogin,
                    Provider = save.Provider?.Id(),
                }),
            ],
            // A new login can go to another account that is unlocked. That is a choice also with a single one, when it is
            // not the one the login was meant for.
            Accounts = _app.Sources.Count > 1 || open.Exists(save => Unlocked(save.Destination.AccountId) is null)
                ? [.. _app.Sources.Select(source => new BridgeRow { Id = source.Account.Id, Name = labels[source.Account.Id] })]
                : null,
            CanChooseFolder = true,
            CanReportShown = true,
        };
    }

    // The question names the login, and beside it what tells it from others of that name.
    string Named(PendingLoginSave pending, LoginUpdateTarget target, string? choice, string host)
    {
        var detail = pending.Choices?.FirstOrDefault(login => login.Id == choice)?.Detail ?? pending.AccountLabel;
        return pending.Provider is null
            ? _app.Text.BrowserUpdatePassword(target.Name, detail, host)
            : _app.Text.BrowserAddUsername(target.Name, detail, host);
    }

    IVaultSource? Unlocked(string accountId) => _app.Sources.FirstOrDefault(source => source.Account.Id == accountId);

    BridgeReply ChooseAccount() => BridgeReply.Failure(_app.Text.BrowserChooseAccount, BridgeCodes.SaveAccount);

    BridgeReply ChooseFolder() => BridgeReply.Failure(_app.Text.BrowserChooseFolder, BridgeCodes.SaveFolder);

    BridgeReply ChooseLogin() => BridgeReply.Failure(_app.Text.BrowserChooseLogin, BridgeCodes.SaveLogin);

    BridgeReply LoginUnavailable() => BridgeReply.Failure(_app.Text.BrowserLoginChanged, BridgeCodes.SaveLogin);

    BridgeReply SaveGone() => BridgeReply.Failure(_app.Text.BrowserAlreadyAnswered, BridgeCodes.SaveGone);

    BridgeReply SaveBusy() => BridgeReply.Failure(_app.Text.BrowserSaving, BridgeCodes.SaveBusy);

    void SetOnPage(PendingLoginSave pending)
    {
        if (!pending.IsOnPage) Replace(pending with { IsOnPage = true });
    }

    void Replace(PendingLoginSave pending)
    {
        var index = _pending.FindIndex(save => save.Id == pending.Id);
        if (index < 0 || _pending[index] == pending) return;
        _pending[index] = pending;
        PendingSavesChanged?.Invoke();
    }

    // The names of folders can be private, so they are told only when the list on the card is opened, and approved.
    async Task<BridgeReply> FoldersAsync(PendingLoginSave pending, BridgeRequest request)
    {
        var accountId = request.Account ?? pending.Destination.AccountId;
        if (pending.IsUpdate || Unlocked(accountId) is not { } source) return ChooseAccount();
        if (source.Folders.Count == 0) return new BridgeReply { Ok = true, Rows = [] };
        var label = PendingSaveText.AccountLabels(_app.Accounts).GetValueOrDefault(accountId, source.Account.Email);
        if (!await ApproveAsync(_app.Text.BrowserShowFolders(label), request.Browser)) return Denied();

        // Read again: the login may have been answered in the app while the approval waited.
        if (_pending.Find(save => save.Id == pending.Id) is not { } still) return SaveGone();
        if (still.IsSaving) return SaveBusy();
        if (Current(still).IsUpdate || !ReferenceEquals(Unlocked(accountId), source)) return ChooseAccount();
        return new BridgeReply
        {
            Ok = true,
            Rows =
            [
                .. source.Folders.OrderBy(folder => folder.Name, VaultOrder.Names)
                    .Select(folder => new BridgeRow { Id = folder.Id, Name = folder.Name }),
            ],
        };
    }

    /// <summary>
    /// Saves a waiting login, or drops it with Discard. What cannot be written stays in the list with the destination
    /// that was chosen, and never goes anywhere else by itself.
    /// </summary>
    /// <param name="accountId">Another unlocked account for a new login than the one the prompt named.</param>
    /// <param name="folderId">The folder of that account for a new login. Empty is none; null keeps the one from before.</param>
    /// <param name="choice">See <see cref="PendingLoginSave.ActionFor"/>.</param>
    public async Task<BridgeReply> AnswerSaveAsync(
        string id, bool save, string? accountId = null, string? folderId = null, string? choice = null)
    {
        if (_pending.Find(waiting => waiting.Id == id) is not { } pending) return SaveGone();
        if (pending.IsSaving) return SaveBusy();
        if (!save)
        {
            _pending.Remove(pending);
            _declined.Add(pending.Key + "\0" + pending.Password);
            PendingSavesChanged?.Invoke();
            return BridgeReply.Success("done");
        }

        if (!IsUnlocked) return Locked();
        Func<Task> write;
        switch (Current(pending).ActionFor(choice))
        {
            case null:
                return ChooseLogin();
            case SaveAction.Update(var target):
                if ((accountId ?? folderId) is not null) return ChooseAccount();
                if (Existing(target) is null || Unlocked(target.AccountId) is not { } owner) return LoginUnavailable();
                pending = pending with { ChosenLogin = choice };
                // A "Sign in with" login gets the email it was missing; it has no password to replace.
                var edit = pending.Provider is null
                    ? new CipherEdit { Password = pending.Password }
                    : new CipherEdit { Username = pending.Username };
                write = () => owner.UpdateAsync(target.ItemId, edit);
                break;
            case SaveAction.Add:
                if (accountId is not null && _app.Accounts.All(account => account.Id != accountId)) return ChooseAccount();
                pending = pending with { ChosenLogin = choice, Destination = pending.Destination.With(accountId, folderId) };
                Replace(pending);
                if (Unlocked(pending.Destination.AccountId) is not { } source) return ChooseAccount();
                if (!pending.Destination.IsAvailable(source.Folders)) return ChooseFolder();
                write = () => CreateAsync(source, pending);
                break;
        }

        Replace(pending with { IsSaving = true, Problem = null });
        var written = await TryAsync(write);
        // Answered while it was written: a lock took it away, or a newer login its place. It does not come back.
        if (_pending.Find(waiting => waiting.Id == id) is not { } kept)
        {
            return written ? BridgeReply.Success("done") : SaveGone();
        }

        if (written)
        {
            _pending.Remove(kept);
            PendingSavesChanged?.Invoke();
            return BridgeReply.Success("done");
        }

        // Offline or refused: it is there to try again.
        Replace(kept with { IsSaving = false, Problem = _app.Text.BrowserCouldNotSave });
        return BridgeReply.Failure(_app.Text.BrowserCouldNotSave);
    }

    static Task CreateAsync(IVaultSource source, PendingLoginSave pending)
    {
        var name = pending.Host.StartsWith("www.", StringComparison.Ordinal) ? pending.Host[4..] : pending.Host;
        var edit = new CipherEdit
        {
            Name = name,
            Username = pending.Username,
            Uris = [$"{pending.Scheme}://{pending.Host}"],
            Folder = pending.Destination.FolderId is { } folder ? new FolderChoice(folder) : null,
        };
        // A plain custom field, so that every Bitwarden client shows it and an export keeps it.
        edit = pending.Provider is { } provider
            ? edit with { CustomFields = [new CustomField(SignInProviders.FieldName, provider.DisplayName(), CustomFieldKind.Text)] }
            : edit with { Password = pending.Password };
        return source.CreateAsync(CipherKind.Login, edit);
    }
}
