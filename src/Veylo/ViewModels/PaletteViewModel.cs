using AwAUI.Mvvm;
using AwAUI.Platform;
using Veylo.Crypto;
using Veylo.Search;
using Veylo.Services;
using Veylo.Sessions;
using Veylo.State;
using Veylo.Text;
using Veylo.Vault;

namespace Veylo.ViewModels;

/// <summary>A command of the palette. Its title is asked per language, so that it is found in both.</summary>
public sealed record PaletteCommand(string Id, Func<AppText, string> Title, Action Run)
{
    /// <summary>More words it is found by.</summary>
    public string Keywords { get; init; } = "";

    public string? Shortcut { get; init; }
}

/// <summary>One row of the palette.</summary>
public closed record PaletteEntry
{
    private PaletteEntry()
    {
    }

    public sealed record Item(VaultItem Value) : PaletteEntry;

    public sealed record Command(PaletteCommand Value) : PaletteEntry;

    public sealed record Generated(PaletteGenerate Request, string Value) : PaletteEntry
    {
        protected override bool PrintMembers(System.Text.StringBuilder builder) => false;
    }
}

public sealed record PaletteSection(string Title, IReadOnlyList<PaletteEntry> Entries);

/// <summary>
/// The command palette: search over the items and the commands, the actions of one item, and a new password on the spot.
/// </summary>
/// <remarks>
/// Upstream types the login into the other app. Veylo does not fill in: called from another app, Enter on a login copies
/// its password.
/// </remarks>
public sealed class PaletteViewModel : ObservableObject, IDisposable
{
    const int SuggestionLimit = 5;
    const int ResultLimit = 7;
    const int SiteLimit = 6;
    const int CommandLimit = 5;

    static readonly AppText English = new EnglishText();
    static readonly AppText Vietnamese = new VietnameseText();

    readonly AppModel _app;
    string _query = "";
    string _generated = "";
    PaletteGenerate? _generate;
    int _selected;
    Uri? _page;
    // The logins of that page. Typing does not change them, and finding them reads every website of the vault.
    IReadOnlyList<VaultItem>? _pageLogins;
    // What the results on show were found by. An item's actions were not searched for.
    PaletteRank.Matcher? _matcher;
    string[] _commandWords = [];

    public PaletteViewModel(AppModel app, bool fromOtherApp = false)
    {
        _app = app;
        FromOtherApp = fromOtherApp;
        app.SourcesChanged += OnSourcesChanged;
        app.Locked += Reset;
        Build();
    }

    public bool FromOtherApp { get; }

    public int Revision { get; private set; }

    /// <summary>The palette is done; true when the keyboard goes back to where it was.</summary>
    public event Action<bool>? Closed;

    /// <summary>Opens a web page; the view gives it, as it has the platform.</summary>
    public Func<Uri, Task>? Launch { get; set; }

    public IReadOnlyList<PaletteSection> Sections { get; private set; } = [];

    public IReadOnlyList<PaletteEntry> Entries { get; private set; } = [];

    /// <summary>The item whose actions are listed, or null for the results.</summary>
    public VaultItem? ActionsFor { get; private set; }

    /// <summary>A password shown in large type, or null.</summary>
    public string? LargeType { get; private set; }

    /// <summary>The parts of an item's text that the query found.</summary>
    public IReadOnlyList<TextMark> Marks(VaultItem item, SearchField field) => _matcher?.Marks(item, field) ?? [];

    /// <summary>The parts of a command's title that the query found.</summary>
    public IReadOnlyList<TextMark> Marks(PaletteCommand command) =>
        // These two are offered for the query, not found by it.
        command.Id is "show-all" or "create-typed" ? [] : TextMark.Find(command.Title(_app.Text), _commandWords);

    public int Selected => _selected;

    public PaletteEntry? Highlighted => _selected >= 0 && _selected < Entries.Count ? Entries[_selected] : null;

    public string Query
    {
        get => _query;
        set
        {
            if (_query == value) return;
            _query = value;
            _selected = 0;
            ActionsFor = null;
            LargeType = null;
            Build();
        }
    }

    bool Unlocked => _app.Phase is AppPhase.Vault;

    // Offline, or with an expired session, nothing that changes the vault is offered, as in the main window.
    bool CanWrite => _app.Sources.Any(source => source.CanWrite);

    bool CanChange(VaultItem item) => _app.Sources.Any(source => source.CanWrite && source.Account.Id == item.AccountId);

    IEnumerable<VaultItem> Live => _app.Sources.SelectMany(source => source.Items)
        .Where(item => item.IsSupported && !item.IsDeleted && !item.IsArchived);

    public void Move(int by)
    {
        if (Entries.Count == 0) return;
        _selected = ((_selected + by) % Entries.Count + Entries.Count) % Entries.Count;
        Touch();
    }

    public void Highlight(int index)
    {
        if (index < 0 || index >= Entries.Count) return;
        _selected = index;
        Touch();
    }

    /// <summary>Lists what can be done with the highlighted item.</summary>
    public bool OpenActions()
    {
        if (ActionsFor is not null || Highlighted is not PaletteEntry.Item item) return false;
        ActionsFor = item.Value;
        _selected = 0;
        Build();
        return true;
    }

    /// <summary>Escape: leaves the large type, then the actions, then closes.</summary>
    public void Back()
    {
        if (LargeType is not null)
        {
            LargeType = null;
            Touch();
        }
        else if (ActionsFor is not null)
        {
            ActionsFor = null;
            _selected = 0;
            Build();
        }
        else
        {
            Close(returnFocus: true);
        }
    }

    public void Close(bool returnFocus)
    {
        Reset();
        Closed?.Invoke(returnFocus);
    }

    /// <summary>The page the browser shows, once it was read. Kept only while the palette is open.</summary>
    public void ShowOpenPage(Uri page)
    {
        _page = page;
        _pageLogins = null;
        _selected = 0;
        Build();
    }

    /// <summary>Empties the palette, so that nothing of the last search shows when it opens again.</summary>
    public void Reset()
    {
        _query = "";
        _selected = 0;
        _generate = null;
        _generated = "";
        _page = null;
        _pageLogins = null;
        ActionsFor = null;
        LargeType = null;
        Build();
    }

    /// <summary>
    /// A sync comes here when it starts and when it ends, also while someone types: what was typed and picked stays, with
    /// the items as they are now. Locking a vault empties the palette.
    /// </summary>
    void OnSourcesChanged()
    {
        _pageLogins = null;
        if (ActionsFor is { } item)
        {
            ActionsFor = Live.FirstOrDefault(other => other.Id == item.Id && other.AccountId == item.AccountId);
            // The password shown in large type may be the one before.
            if (!ReferenceEquals(ActionsFor, item)) LargeType = null;
        }

        Build(keep: Highlighted);
    }

    /// <summary>Whether two rows stand for the same thing, before and after a sync.</summary>
    static bool IsSame(PaletteEntry one, PaletteEntry other) => (one, other) switch
    {
        (PaletteEntry.Item a, PaletteEntry.Item b) => a.Value.Id == b.Value.Id && a.Value.AccountId == b.Value.AccountId,
        (PaletteEntry.Command a, PaletteEntry.Command b) => a.Value.Id == b.Value.Id,
        (PaletteEntry.Generated, PaletteEntry.Generated) => true,
        _ => false,
    };

    public void Run(PaletteEntry? entry = null, KeyModifiers modifiers = KeyModifiers.None)
    {
        switch (entry ?? Highlighted)
        {
            case PaletteEntry.Command command:
                command.Value.Run();
                break;
            case PaletteEntry.Generated generated:
                if (modifiers.HasFlag(KeyModifiers.Control) && CanWrite) SaveAsLogin(generated.Value);
                else CopyAndClose(generated.Value);
                break;
            case PaletteEntry.Item item:
                Run(item.Value, modifiers);
                break;
        }
    }

    void Run(VaultItem item, KeyModifiers modifiers)
    {
        if (modifiers.HasFlag(KeyModifiers.Shift) && modifiers.HasFlag(KeyModifiers.Control))
        {
            CopyUsername(item);
        }
        else if (modifiers.HasFlag(KeyModifiers.Shift) && Website(item) is { } site)
        {
            OpenPage(item, site);
        }
        else if (modifiers.HasFlag(KeyModifiers.Alt) && item.Totp is { } totp)
        {
            Copy(item, () => totp.Code(_app.Services.Time.GetUtcNow()));
        }
        else if (modifiers.HasFlag(KeyModifiers.Control) && item.Password is { } password)
        {
            Copy(item, () => password);
        }
        else if (FromOtherApp && item is { Kind: ItemKind.Login, Password: { } typed })
        {
            Copy(item, () => typed);
        }
        else
        {
            ShowInVault(item);
        }
    }

    /// <summary>Ctrl+Shift+C on the highlighted item.</summary>
    public void CopyUsername()
    {
        if ((ActionsFor ?? (Highlighted as PaletteEntry.Item)?.Value) is { } item) CopyUsername(item);
    }

    /// <summary>Ctrl+O on the highlighted item: a login whose website is an SSH link connects to it.</summary>
    public void ConnectSsh()
    {
        if ((ActionsFor ?? (Highlighted as PaletteEntry.Item)?.Value) is { } item && SshLink(item) is { } ssh) ConnectSsh(item, ssh);
    }

    static string? SshLink(VaultItem item) => item.Kind == ItemKind.Login
        ? item.Websites.FirstOrDefault(site => SshCommand.Arguments(site) is not null)
        : null;

    void ConnectSsh(VaultItem item, string link)
    {
        _app.NoteUsed(item.Id);
        ToMainWindow(shell => shell.Actions.ConnectSsh(link));
    }

    void CopyUsername(VaultItem item)
    {
        if (item.Username is { Length: > 0 } username) Copy(item, () => username);
    }

    void Copy(VaultItem item, Func<string> value)
    {
        var done = _app.UseItem(item, () => _ = _app.CopyAsync(value()));
        Close(returnFocus: done);
    }

    void CopyAndClose(string value)
    {
        _ = _app.CopyAsync(value);
        Close(returnFocus: true);
    }

    void OpenPage(VaultItem item, Uri site)
    {
        _app.NoteUsed(item.Id);
        _ = Launch?.Invoke(site);
        Close(returnFocus: false);
    }

    void ToMainWindow(Action<Shell> work)
    {
        _app.ShowMainWindow();
        Close(returnFocus: false);
        _app.Request(work);
    }

    void ShowInVault(VaultItem item)
    {
        _app.NoteUsed(item.Id);
        ToMainWindow(shell => Select(shell, item));
    }

    static void Select(Shell shell, VaultItem item)
    {
        var vault = shell.Vault;
        vault.SearchText = "";
        vault.AccountId = null;
        vault.Filter = item.IsDeleted ? new VaultFilter.Trash()
            : item.IsArchived ? new VaultFilter.Archive()
            : new VaultFilter.AllItems();
        var found = vault.Find(item.AccountId, item.Id);
        if (found is null) return;
        // A filter that stays on would hide it.
        if (!vault.View.Contains(found)) vault.ClearFilters();
        vault.Selected = found;
    }

    void SaveAsLogin(string password)
    {
        var page = FromPage();
        ToMainWindow(shell =>
        {
            NewItem(shell, ItemKind.Login, page);
            shell.Actions.Editor?.SetPassword(password);
        });
    }

    // Read before the palette closes and forgets the page.
    BrowserLoginPrefill? FromPage() => _page is null ? null : BrowserLoginPrefill.From(true, _page.Host, _page);

    static void NewItem(Shell shell, ItemKind kind, BrowserLoginPrefill? page)
    {
        shell.Actions.OpenEditor(new EditorMode.Create(kind));
        // A new login made over a browser is for the page it shows.
        if (kind == ItemKind.Login && page is not null) shell.Actions.Editor?.Prefill(page.Name, page.Uri);
    }

    /// <summary>The first website that is a web page.</summary>
    public static Uri? Website(VaultItem item)
    {
        foreach (var address in item.Websites)
        {
            var text = address.Contains("://", StringComparison.Ordinal) ? address : "https://" + address;
            if (System.Uri.TryCreate(text, UriKind.Absolute, out var uri)
                && (uri.Scheme == System.Uri.UriSchemeHttps || uri.Scheme == System.Uri.UriSchemeHttp))
            {
                return uri;
            }
        }

        return null;
    }

    /// <param name="keep">The row that stays highlighted wherever it is now, so that Enter still means it.</param>
    void Build(PaletteEntry? keep = null)
    {
        (_matcher, _commandWords) = (null, []);
        Sections = ActionsFor is { } item ? [new PaletteSection(item.Name, [.. ItemActions(item).Select(Entry)])] : Results();
        Entries = [.. Sections.SelectMany(section => section.Entries)];
        if (keep is not null) _selected = Math.Max(Entries.ToList().FindIndex(entry => IsSame(entry, keep)), 0);
        if (_selected >= Entries.Count) _selected = Math.Max(Entries.Count - 1, 0);
        Touch();

        static PaletteEntry Entry(PaletteCommand command) => new PaletteEntry.Command(command);
    }

    IReadOnlyList<PaletteSection> Results()
    {
        var text = _app.Text;
        var folders = FolderScope.UniqueSortedNames(_app.Sources.SelectMany(source => source.Folders));
        var query = PaletteQuery.Parse(_query, folders,
            _app.Sources.Count > 1 ? [.. _app.Sources.Select(s => (s.Account.Id, s.Account.Email))] : []);
        List<PaletteSection> sections = [];
        _commandWords = TextFold.Words(query.Text);

        var generate = Unlocked ? PaletteGenerate.Parse(query.Text) : null;
        if (generate is not null)
        {
            // The same request keeps its value while the list is built again.
            if (generate != _generate) _generated = generate.Make(_app.Generator);
            sections.Add(new PaletteSection(
                generate.Passphrase ? text.GeneratedPassphrase : text.GeneratedPassword,
                [new PaletteEntry.Generated(generate, _generated)]));
        }

        _generate = generate;

        var total = 0;
        if (Unlocked && !query.CommandsOnly) total = AddItems(sections, query);

        var commands = Commands();
        IReadOnlyList<PaletteCommand> shown;
        if (query.CommandsOnly)
        {
            shown = query.Text.Length == 0 ? commands : [.. commands.Where(c => Matches(c, query.Text))];
        }
        else if (query.Text.Length == 0)
        {
            string[] first = ["unlock", "new-" + ItemKind.Login, "copy-new-password", "watchtower", "lock", "show", "settings"];
            shown = query.HasScope ? [] : [.. commands.Where(c => first.Contains(c.Id))];
        }
        else
        {
            var found = commands.Where(c => Matches(c, query.Text)).Take(CommandLimit).ToList();
            // Nothing by that name: offer to make it, first only when no command matches either.
            if (Unlocked && total == 0 && generate is null && NewLogin(query.Text) is { } create) found.Add(create);
            shown = found;
        }

        if (shown.Count > 0)
        {
            sections.Add(new PaletteSection(text.CommandsSection, [.. shown.Select(c => new PaletteEntry.Command(c))]));
        }

        return sections;
    }

    /// <returns>How many items match.</returns>
    int AddItems(List<PaletteSection> sections, PaletteQuery query)
    {
        var text = _app.Text;
        var names = StringComparer.Create(text.Culture, ignoreCase: true);
        var live = Live.Where(query.Admits);
        var matcher = _matcher = new PaletteRank.Matcher(query.Text);
        var recents = _app.RecentItems;

        // The logins of the open page come first and are not listed again below.
        var onSite = 0;
        if (_page is { } page && !query.HasScope)
        {
            _pageLogins ??= [.. _app.SiteLogins(page)];
            var logins = _pageLogins.Where(i => matcher.Score(i) is not null).Take(SiteLimit).ToList();
            if (logins.Count > 0)
            {
                sections.Add(new PaletteSection(text.LoginsFor(page.Host), [.. logins.Select(i => new PaletteEntry.Item(i))]));
                live = live.Where(item => !logins.Contains(item));
                onSite = logins.Count;
            }
        }

        if (query.Text.Length == 0 && !query.HasScope)
        {
            // Nothing typed: what was used lately, then favorites.
            var slots = SuggestionLimit - onSite;
            if (slots <= 0) return onSite;
            Dictionary<string, VaultItem> byId = [with(comparer: StringComparer.Ordinal)];
            if (recents.Count > 0)
            {
                foreach (var item in live)
                {
                    if (recents.Contains(item.Id)) byId.TryAdd(item.Id, item);
                    if (byId.Count == recents.Count) break;
                }
            }

            var picked = recents.Select(id => byId.GetValueOrDefault(id)).OfType<VaultItem>().Take(slots).ToList();
            if (picked.Count < slots)
            {
                var favorites = live.Where(i => i.Favorite && !byId.ContainsKey(i.Id));
                picked.AddRange(PaletteRank.Top(favorites, matcher, [], names, slots - picked.Count, boost: false).Items);
            }
            if (picked.Count > 0)
            {
                sections.Add(new PaletteSection(
                    byId.Count > 0 ? text.RecentSection : text.SuggestionsSection,
                    [.. picked.Select(i => new PaletteEntry.Item(i))]));
            }

            return onSite + picked.Count;
        }

        var (ranked, total) = PaletteRank.Top(live, matcher, recents, names,
            Math.Max(3, ResultLimit - onSite), boost: query.Text.Length > 0);
        List<PaletteEntry> entries = [.. ranked.Select(i => new PaletteEntry.Item(i))];
        if (total > entries.Count)
        {
            entries.Add(new PaletteEntry.Command(new PaletteCommand(
                "show-all", t => t.ShowAllResults(total + onSite),
                () => ToMainWindow(shell => shell.Vault.ShowPaletteResults(query)))));
        }

        if (entries.Count > 0) sections.Add(new PaletteSection(text.ItemsSection, entries));
        return onSite + total;
    }

    /// <summary>Whether every typed word is in the command's title in either language, or in its keywords.</summary>
    public static bool Matches(PaletteCommand command, string query)
    {
        var haystack = TextFold.Fold($"{command.Title(English)} {command.Title(Vietnamese)} {command.Keywords}");
        return TextFold.Words(query).All(word => haystack.Contains(word, StringComparison.Ordinal));
    }

    /// <summary>A new login from what was typed: a domain becomes the website, and the name without "www.".</summary>
    PaletteCommand? NewLogin(string typed)
    {
        var text = typed.Trim();
        if (text.Length == 0 || !CanWrite) return null;
        var bare = text.Replace("https://", "").Replace("http://", "");
        var name = text;
        string? site = null;
        if (!bare.Contains(' ') && bare.Contains('.') && bare.Split('.')[^1].Length >= 2)
        {
            var host = bare.Split('/')[0];
            name = host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? host[4..] : host;
            site = "https://" + host;
        }

        return new PaletteCommand("create-typed", t => t.NewLoginNamed(name), () => ToMainWindow(shell =>
        {
            shell.Actions.OpenEditor(new EditorMode.Create(ItemKind.Login));
            shell.Actions.Editor?.Prefill(name, site);
        }));
    }

    IEnumerable<PaletteCommand> ItemActions(VaultItem item)
    {
        var now = _app.Services.Time;
        if (SshLink(item) is { } ssh)
        {
            yield return new PaletteCommand("ssh", t => t.ConnectSsh, () => ConnectSsh(item, ssh));
        }

        if (item.Kind == ItemKind.Login && item.Username is { Length: > 0 } username)
        {
            yield return CopyCommand("username", t => t.CopyNamed(t.Label(FieldLabel.Username)), item, () => username, "Ctrl+Shift+C");
        }

        if (item.Password is { Length: > 0 } password)
        {
            yield return CopyCommand("password", t => t.CopyNamed(t.Label(FieldLabel.Password)), item, () => password, "Ctrl+Enter");
        }

        if (item.Totp is { } totp)
        {
            yield return CopyCommand("code", t => t.CopyNamed(t.OneTimeCode), item, () => totp.Code(now.GetUtcNow()), "Alt+Enter");
        }

        foreach (var field in item.Fields.ForDetailDisplay().Where(f => f.Value.Length > 0))
        {
            yield return CopyCommand("field-" + field.Id, t => t.CopyNamed(t.Field(field.Name)), item, () => field.Value);
        }

        if (item.Notes is { Length: > 0 } notes)
        {
            yield return CopyCommand("notes", t => t.CopyNamed(t.Notes), item, () => notes);
        }

        if (Website(item) is { } site)
        {
            yield return new PaletteCommand("open-site", t => t.OpenWebsite, () => OpenPage(item, site)) { Shortcut = "Shift+Enter" };
            yield return new PaletteCommand("copy-site", t => t.CopyWebsite, () =>
            {
                _app.NoteUsed(item.Id);
                CopyAndClose(site.AbsoluteUri);
            });
        }

        if (item.Password is { Length: > 0 } shown)
        {
            yield return new PaletteCommand("large-type", t => t.ShowLargeType, () => ShowLargeType(item, shown));
        }

        yield return new PaletteCommand("show-item", t => t.OpenInVault, () => ShowInVault(item))
        {
            Shortcut = FromOtherApp ? null : "Enter",
        };
        if (!CanChange(item)) yield break;
        yield return new PaletteCommand("edit", t => t.Edit, () =>
        {
            _app.NoteUsed(item.Id);
            ToMainWindow(shell =>
            {
                Select(shell, item);
                shell.Actions.OpenEditor(new EditorMode.Edit(item));
            });
        });
        yield return new PaletteCommand(
            "favorite", t => item.Favorite ? t.RemoveFromFavorites : t.AddToFavorites,
            () =>
            {
                Close(returnFocus: true);
                _app.Request(shell => _ = shell.Actions.ToggleFavoriteAsync(item));
            });
        yield return new PaletteCommand("trash", t => t.MoveToTrash,
            () => ToMainWindow(shell => shell.Actions.AskTrash([item])));
    }

    PaletteCommand CopyCommand(
        string id, Func<AppText, string> title, VaultItem item, Func<string> value, string? shortcut = null) =>
        new(id, title, () => Copy(item, value)) { Shortcut = shortcut };

    // The master password is asked here too: large type shows the whole password.
    void ShowLargeType(VaultItem item, string password)
    {
        _app.NoteUsed(item.Id);
        if (_app.NeedsConfirmation(item))
        {
            ToMainWindow(shell => shell.Actions.Guard(item, () => shell.Actions.Ask(new VaultDialog.LargeType(password))));
            return;
        }

        LargeType = password;
        Touch();
    }

    /// <summary>Every command that applies now. The titles of the settings are those Settings shows.</summary>
    public IReadOnlyList<PaletteCommand> Commands()
    {
        List<PaletteCommand> list = [];
        if (Unlocked && CanWrite)
        {
            foreach (var kind in Kinds)
            {
                list.Add(new PaletteCommand("new-" + kind, t => t.NewItemOfKind(kind), () =>
                {
                    var page = FromPage();
                    ToMainWindow(shell => NewItem(shell, kind, page));
                })
                { Keywords = "new add create them tao" });
            }

            list.Add(new PaletteCommand("new-folder", t => t.NewFolder,
                () => ToMainWindow(shell => shell.Actions.Ask(new VaultDialog.NewFolder()))));
            list.Add(new PaletteCommand("new-send", t => t.NewSend, () => ToMainWindow(shell => shell.Actions.NewSend()))
            { Keywords = "new send share link file text tao chia se" });
        }

        if (Unlocked)
        {
            list.Add(new PaletteCommand("copy-new-password", t => t.CopyNewPassword,
                () => CopyAndClose(_app.Generator.Password.Generate())) { Keywords = "generate generator random tao" });
            list.Add(GoCommand("codes", t => t.OneTimeCodes, new VaultFilter.Codes(), "totp 2fa otp authenticator"));
            list.Add(GoCommand("watchtower", t => t.Watchtower, new VaultFilter.Watchtower(),
                "weak reused breach security yeu dung lai lo bao mat"));
            list.Add(new PaletteCommand("import", t => t.ImportTitle,
                () => ToMainWindow(shell => shell.Actions.OpenImport()))
            { Keywords = "import csv json 1password lastpass bitwarden nhap du lieu" });
            list.Add(new PaletteCommand("import-codes", t => t.CodeImportTitle,
                () => ToMainWindow(shell => shell.Actions.OpenCodeImport()))
            { Keywords = "import google authenticator 2fa totp qr nhap ma xac thuc" });
            list.Add(new PaletteCommand("export", t => t.ExportTitle,
                () => ToMainWindow(shell => shell.Actions.OpenExport()))
            { Keywords = "export backup csv json xuat sao luu" });
            list.Add(new PaletteCommand("sync", t => t.SyncNow, () =>
            {
                Close(returnFocus: true);
                _app.Request(shell => _ = shell.Vault.SyncAsync());
            })
            { Keywords = "refresh dong bo" });
            if (!_app.IsDemo)
            {
                list.Add(new PaletteCommand("lock", t => t.LockAll, () =>
                {
                    Close(returnFocus: true);
                    _ = _app.LockAsync();
                })
                { Keywords = "lock vault khoa" });
                if (_app.Sources.Count > 1)
                {
                    foreach (var account in _app.Sources.Select(s => s.Account))
                    {
                        list.Add(new PaletteCommand("lock-" + account.Id, t => t.LockAccount(account.Email), () =>
                        {
                            Close(returnFocus: true);
                            _ = _app.LockAsync(account.Id);
                        }));
                    }
                }
            }

            list.Add(GoCommand("go-all", t => t.GoTo(t.AllItems), new VaultFilter.AllItems()));
            list.Add(GoCommand("go-favorites", t => t.GoTo(t.Favorites), new VaultFilter.Favorites()));
            foreach (var kind in Kinds)
            {
                list.Add(GoCommand("go-" + kind, t => t.GoTo(VaultViewModel.KindName(kind, t)), new VaultFilter.OfKind(kind)));
            }

            list.Add(GoCommand("go-archive", t => t.GoTo(t.Archive), new VaultFilter.Archive()));
            list.Add(GoCommand("go-trash", t => t.GoTo(t.Trash), new VaultFilter.Trash()));
            list.Add(GoCommand("go-sends", t => t.GoToSends, new VaultFilter.Sends(), "send share link chia se"));
            foreach (var folder in FolderScope.UniqueSortedNames(_app.Sources.SelectMany(s => s.Folders)))
            {
                list.Add(GoCommand("go-folder-" + folder, t => t.GoToFolder(folder), new VaultFilter.InFolder(folder)));
            }
        }
        else
        {
            list.Add(new PaletteCommand("unlock", t => t.UnlockVeylo, () => ToMainWindow(_ => { })) { Keywords = "unlock mo khoa" });
        }

        if (!_app.IsDemo)
        {
            list.Add(new PaletteCommand("add-account", t => t.AddAccount, () =>
            {
                ToMainWindow(_ => { });
                _app.Show(new AppPhase.Login());
            })
            { Keywords = "sign in login dang nhap" });
        }

        list.Add(new PaletteCommand("show", t => t.ShowVeylo, () => ToMainWindow(_ => { })));
        list.Add(new PaletteCommand("shortcuts", t => t.KeyboardShortcuts,
            () => ToMainWindow(shell => shell.OpenSettings(SettingsSection.Keys))) { Keywords = "keys hotkeys help phim tat" });
        list.Add(new PaletteCommand("help", t => t.Help,
            () => ToMainWindow(shell => shell.OpenSettings(SettingsSection.Help))) { Keywords = "guide support tro giup huong dan" });
        list.Add(SettingsCommand("settings", SettingsSection.General, t => t.Settings, "preferences options cai dat"));

        // The settings come after every action, so that a shared word such as "lock" lists the action first.
        list.Add(SettingsCommand("setting-language", SettingsSection.General, t => t.Language, "ngon ngu english vietnamese"));
        list.Add(SettingsCommand("setting-theme", SettingsSection.General, t => t.Theme, "dark light mode colors giao dien sang toi"));
        list.Add(SettingsCommand("setting-icons", SettingsSection.General, t => t.ShowWebsiteIcons, "favicon icons bieu tuong"));
        list.Add(SettingsCommand("setting-motion", SettingsSection.General, t => t.ReduceMotion, "animation accessibility chuyen dong"));
        list.Add(SettingsCommand("setting-lock-after", SettingsSection.Security, t => t.LockAfterInactivity, "auto lock timeout idle"));
        list.Add(SettingsCommand("setting-timeout", SettingsSection.Security, t => t.WhenTimedOut, "timeout log out"));
        list.Add(SettingsCommand("setting-sleep", SettingsSection.Security, t => t.LockOnSleep, "sleep screen lock"));
        list.Add(SettingsCommand("setting-clipboard", SettingsSection.Security, t => t.ClearCopiedAfter, "clipboard"));
        list.Add(SettingsCommand("setting-capture", SettingsSection.Security, t => t.HideFromCapture, "privacy screenshot recording"));
        list.Add(SettingsCommand("setting-pin", SettingsSection.Accounts, t => t.UnlockWithPin, "pin unlock"));
        list.Add(SettingsCommand("setting-tray", SettingsSection.General, t => t.KeepInTray, "tray background khay"));
        list.Add(SettingsCommand("setting-shortcuts", SettingsSection.Shortcuts, t => t.Shortcuts, "hotkey palette show generate lock phim tat"));
        if (_app.Services.StartAtLogin is not null)
        {
            list.Add(SettingsCommand("setting-login", SettingsSection.General, t => t.OpenAtLogin, "startup autostart khoi dong"));
        }

        if (_app.Services.BrowserRegistrar is not null)
        {
            list.Add(SettingsCommand("setting-browser", SettingsSection.Browser, t => t.BrowserExtension, "extension autofill tien ich"));
        }

        if (_app.Services.OpenPage is not null) list.Add(SettingsCommand("setting-open-page", SettingsSection.General, t => t.MatchOpenPage, "browser url site trinh duyet"));
        return list;
    }

    static readonly ItemKind[] Kinds =
    [
        ItemKind.Login, ItemKind.Card, ItemKind.Identity, ItemKind.Note, ItemKind.SshKey,
        ItemKind.BankAccount, ItemKind.DriversLicense, ItemKind.Passport,
    ];

    PaletteCommand GoCommand(string id, Func<AppText, string> title, VaultFilter filter, string keywords = "") =>
        new(id, title, () => ToMainWindow(shell =>
        {
            shell.Vault.SearchText = "";
            shell.Vault.Filter = filter;
        }))
        { Keywords = keywords };

    PaletteCommand SettingsCommand(string id, SettingsSection section, Func<AppText, string> title, string keywords) =>
        new(id, title, () => ToMainWindow(shell => shell.OpenSettings(section))) { Keywords = keywords };

    public void Dispose()
    {
        _app.SourcesChanged -= OnSourcesChanged;
        _app.Locked -= Reset;
    }

    void Touch()
    {
        Revision++;
        RaisePropertyChanged(nameof(Revision));
    }
}
