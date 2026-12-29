using Veylo.Bridge;
using Veylo.Services;
using Veylo.Vault;

namespace Veylo.Browser;

/// <summary>Logins the browser saw submitted. Nothing is written until the user answers.</summary>
public sealed partial class BrowserBridge
{
    public const int MaxPendingSaves = 8;

    readonly List<PendingLoginSave> _pending = [];

    // Said Not Now to: quiet until the vault locks. A new password for the same login asks again.
    readonly HashSet<string> _declined = [with(StringComparer.Ordinal)];

    /// <summary>What waits for Save or Not Now, newest last.</summary>
    public IReadOnlyList<PendingLoginSave> PendingSaves => _pending;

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

    /// <returns><c>unchanged</c>, <c>ignored</c>, <c>skipped</c> (said Not Now to) or <c>pending</c>.</returns>
    string Queue(
        string host, string scheme, string username, string password, string? currentPassword, SignInProvider? provider)
    {
        var decision = provider is { } named
            ? LoginSaveRules.Decide(host, username, named, Items)
            : LoginSaveRules.Decide(host, username, password, currentPassword, Items);
        LoginSaveDecision.Update? update = null;
        switch (decision)
        {
            case LoginSaveDecision.Unchanged:
                return "unchanged";
            case LoginSaveDecision.Ignore:
                return "ignored";
            case LoginSaveDecision.Update changed:
                update = changed;
                break;
            case LoginSaveDecision.Add:
                break;
        }

        var key = PendingLoginSave.MakeKey(host, username, provider);
        if (_declined.Contains(key + "\0" + password)) return "skipped";

        // Where Save writes is decided now, so that unlocking another account later does not change it. An update stays
        // in the login's account; a new login goes to the first one. With several accounts every prompt names it.
        var account = (Login(update?.ExistingId) is { } existing ? SourceOf(existing) : _app.Sources[0]).Account;

        // One entry per site and username: a retry after a typo takes the place of the first attempt. The same password
        // under another username on the site is the same attempt with the username edited, so it replaces too.
        if (_pending.Find(save => save.Key == key) is { } same && same.Password == password
            && same.ExistingId == update?.ExistingId)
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
            ExistingId = update?.ExistingId,
            ExistingName = update?.Name,
            AccountId = account.Id,
            AccountEmail = _app.Accounts.Count > 1 ? account.Email : null,
            Provider = provider,
        });
        while (_pending.Count > MaxPendingSaves) _pending.RemoveAt(0);
        PendingSavesChanged?.Invoke();
        return "pending";
    }

    // The page's own save card: the same waiting logins as the app's list, for this site only.
    async Task<BridgeReply> PendingAsync(BridgeRequest request)
    {
        if (!IsUnlocked) return Locked();
        if (Page(request.Url) is not { } page) return new BridgeReply { Ok = true, Rows = [] };

        var host = page.Host.ToLowerInvariant();
        if (request.Query is not { } id)
        {
            return new BridgeReply
            {
                Ok = true,
                Rows =
                [
                    .. _pending.Where(save => save.Host == host).Select(save => new BridgeRow
                    {
                        Id = save.Id,
                        Name = save.ExistingName ?? "",
                        Detail = save.Username,
                        Account = save.AccountEmail,
                        Provider = save.Provider?.Id(),
                    }),
                ],
                // With several accounts, the card can send a new login to another one that is unlocked.
                Accounts = _app.Accounts.Count > 1
                    ? [.. _app.Sources.Select(source => new BridgeRow { Id = source.Account.Id, Name = source.Account.Email })]
                    : null,
                CanChooseFolder = true,
                CanReportShown = true,
            };
        }

        if (_pending.Find(save => save.Id == id && save.Host == host) is not { } pending)
        {
            return BridgeReply.Failure(_app.Text.BrowserAlreadyAnswered);
        }

        if (request.Field == "shown")
        {
            SetOnPage(pending);
            return BridgeReply.Success("shown");
        }

        if (request.Field == "folders") return await FoldersAsync(pending, request);

        var saving = request.Field == "save";
        // An account and a folder picked on the card: only for a new login, since an update stays where the login is.
        if (saving && pending.IsUpdate && (request.Account ?? request.Folder) is not null) return ChooseAccount();
        if (saving && !pending.IsUpdate)
        {
            if (Unlocked(request.Account ?? pending.AccountId) is not { } source) return ChooseAccount();
            if (request.Folder is { } folder && source.Folders.All(existing => existing.Id != folder))
            {
                return BridgeReply.Failure(_app.Text.BrowserChooseFolder, BridgeCodes.SaveFolder);
            }
        }

        // Replacing a password from a page is approved like a fill: a script of the page could submit its own form.
        if (saving && pending.ExistingName is { } name
            && !await ApproveAsync(_app.Text.BrowserUpdatePassword(name, host), request.Browser, Login(pending.ExistingId)))
        {
            return Denied();
        }

        return await AnswerSaveAsync(id, saving, request.Account, request.Folder)
            ? BridgeReply.Success("done")
            : BridgeReply.Failure(_app.Text.BrowserCouldNotSave);
    }

    IVaultSource? Unlocked(string accountId) => _app.Sources.FirstOrDefault(source => source.Account.Id == accountId);

    BridgeReply ChooseAccount() => BridgeReply.Failure(_app.Text.BrowserChooseAccount, BridgeCodes.SaveAccount);

    void SetOnPage(PendingLoginSave pending)
    {
        if (pending.IsOnPage) return;
        _pending[_pending.IndexOf(pending)] = pending with { IsOnPage = true };
        PendingSavesChanged?.Invoke();
    }

    // The names of folders can be private, so they are told only when the list on the card is opened, and approved.
    async Task<BridgeReply> FoldersAsync(PendingLoginSave pending, BridgeRequest request)
    {
        var accountId = request.Account ?? pending.AccountId;
        if (pending.IsUpdate || Unlocked(accountId) is not { } asked) return ChooseAccount();
        if (asked.Folders.Count == 0) return new BridgeReply { Ok = true, Rows = [] };
        if (!await ApproveAsync(_app.Text.BrowserShowFolders(asked.Account.Email), request.Browser)) return Denied();

        // Read again: the login may have been answered in the app while the approval waited.
        if (!_pending.Exists(save => save.Id == pending.Id)) return BridgeReply.Failure(_app.Text.BrowserAlreadyAnswered);
        if (Unlocked(accountId) is not { } source) return ChooseAccount();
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

    /// <summary>Saves a waiting login, or drops it with Not Now.</summary>
    /// <param name="accountId">Another unlocked account for a new login than the one the prompt named.</param>
    /// <param name="folderId">The folder of that account for a new login.</param>
    /// <returns>False when it could not be written; it then stays in the list.</returns>
    public async Task<bool> AnswerSaveAsync(string id, bool save, string? accountId = null, string? folderId = null)
    {
        if (_pending.Find(waiting => waiting.Id == id) is not { } pending) return false;
        _pending.Remove(pending);
        PendingSavesChanged?.Invoke();
        if (!save)
        {
            _declined.Add(pending.Key + "\0" + pending.Password);
            return true;
        }

        if (!IsUnlocked) return false;
        var locks = _locks;
        // The login it would update may have gone since: then it is a new login after all.
        var written = Login(pending.ExistingId) is { } existing
            // A "Sign in with" login gets the email it was missing; it has no password to replace.
            ? await TryAsync(() => SourceOf(existing).UpdateAsync(existing.Id, pending.Provider is null
                ? new CipherEdit { Password = pending.Password }
                : new CipherEdit { Username = pending.Username }))
            // Never to another account than the one that was named.
            : Unlocked(accountId ?? pending.AccountId) is { } source
                && await TryAsync(() => CreateAsync(source, pending, folderId));

        // Offline or refused: it stays in the list to try again, unless the vault locked meanwhile.
        if (!written && locks == _locks && !_pending.Exists(waiting => waiting.Key == pending.Key))
        {
            _pending.Add(pending);
            PendingSavesChanged?.Invoke();
        }

        return written;
    }

    static Task CreateAsync(IVaultSource source, PendingLoginSave pending, string? folderId)
    {
        var name = pending.Host.StartsWith("www.", StringComparison.Ordinal) ? pending.Host[4..] : pending.Host;
        var edit = new CipherEdit
        {
            Name = name,
            Username = pending.Username,
            Uris = [$"{pending.Scheme}://{pending.Host}"],
            Folder = folderId is null ? null : new FolderChoice(folderId),
        };
        // A plain custom field, so that every Bitwarden client shows it and an export keeps it.
        edit = pending.Provider is { } provider
            ? edit with { CustomFields = [new CustomField(SignInProviders.FieldName, provider.DisplayName(), CustomFieldKind.Text)] }
            : edit with { Password = pending.Password };
        return source.CreateAsync(CipherKind.Login, edit);
    }
}
