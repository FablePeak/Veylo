using AwAUI.Controls;
using AwAUI.Mvvm;
using Veylo.Search;
using Veylo.Services;
using Veylo.Sessions;
using Veylo.State;
using Veylo.Text;
using Veylo.Vault;

namespace Veylo.ViewModels;

/// <summary>The item list: the sidebar filter, the search text and the selected item of the unlocked vaults.</summary>
public sealed class VaultViewModel : ObservableObject, IDisposable
{
    static readonly ItemKind[] Kinds =
    [
        ItemKind.Login, ItemKind.Card, ItemKind.Identity, ItemKind.Note, ItemKind.SshKey,
        ItemKind.BankAccount, ItemKind.DriversLicense, ItemKind.Passport,
    ];

    readonly AppModel _app;
    readonly BulkObservableCollection<VaultItem> _items = [];
    readonly Func<VaultItem, bool> _hasIssue;
    string _searchText = "";
    PaletteRank.Matcher? _paletteMatcher;
    IReadOnlyList<SearchToken>? _suggestions;
    IReadOnlyList<string>? _folderNames;
    IReadOnlyList<Grouping>? _organizations;
    (AppText Text, IReadOnlyList<TreeViewItem> Items)? _sidebar;
    (int Active, int Archive, int Trash)? _totals;
    string? _accountId;
    VaultFilter _filter = new VaultFilter.AllItems();
    IReadOnlyList<VaultItem> _selection = [];
    (string AccountId, string Id)? _selectedSend;
    readonly Dictionary<VaultFilter, int> _counts = [];
    IReadOnlyCollection<object> _unfolded = ["folders"];
    (DateTime Day, WatchtowerReport Report)? _report;
    // What the list was last made from: see Contents.
    object[] _contents = [];

    public VaultViewModel(AppModel app)
    {
        _app = app;
        _hasIssue = item => Watchtower.PasswordIssue(item, _app.Breaches) is not null;
        View = new CollectionView<VaultItem>(_items) { Filter = Matches };
        app.SourcesChanged += Reload;
        app.FiltersChanged += ApplyFilter;
        app.WatchtowerChanged += OnWatchtowerChanged;
        Reload();
    }

    public int Revision { get; private set; }

    /// <summary>The filtered rows. The grid binds to this and sorts it itself.</summary>
    public CollectionView<VaultItem> View { get; }

    /// <summary>What is typed. A finished token, such as "type:card ", leaves it and becomes a filter.</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (_searchText == value) return;
            Search(value, finishedOnly: true);
        }
    }

    /// <summary>Enter: the last word counts as finished too.</summary>
    public void SubmitSearch() => Search(_searchText, finishedOnly: false);

    /// <summary>Keep the palette's matching rules until the user edits the query.</summary>
    internal void ShowPaletteResults(PaletteQuery query)
    {
        if (_accountId != query.AccountId)
        {
            _accountId = query.AccountId;
            InvalidateScope();
        }

        _filter = query.Folder is { } folder ? new VaultFilter.InFolder(folder)
            : query.Kind is { } kind ? new VaultFilter.OfKind(kind) : new VaultFilter.AllItems();
        _searchText = query.Text;
        _paletteMatcher = query.Text.Length > 0 ? new PaletteRank.Matcher(query.Text) : null;
        var filters = new SearchFilters { Type = query.Folder is null ? null : query.Kind };
        if (filters == _app.Filters && _app.SearchVault is null) ApplyFilter();
        else _app.SetFilters(filters, null);
    }

    /// <summary>
    /// What the list is narrowed to by the text of the search field, or null without one. The list marks what it found.
    /// </summary>
    public ISearchMatch? SearchedFor { get; private set; }

    void Search(string text, bool finishedOnly)
    {
        _paletteMatcher = null;
        if (text.Contains(':') || text.Contains('#'))
        {
            var filters = _app.Filters;
            var vault = _app.SearchVault;
            var (tokens, rest) = SearchToken.Extract(text, finishedOnly, token =>
            {
                if (VaultSearch.Apply(token, filters, vault, FolderNames, Organizations) is not { } applied) return false;
                (filters, vault) = applied;
                return true;
            });
            if (tokens.Count > 0)
            {
                _searchText = string.IsNullOrWhiteSpace(rest) ? "" : rest;
                if (filters == _app.Filters && vault == _app.SearchVault) ApplyFilter();
                else _app.SetFilters(filters, vault);
                return;
            }
        }

        _searchText = text;
        ApplyFilter();
    }

    public IReadOnlyList<SearchToken> Suggestions => _suggestions ??=
        VaultSearch.Suggestions(_searchText, _app.Filters, FolderNames, Organizations);

    /// <summary>Puts the suggested filter on and takes the half-typed word out of the text.</summary>
    public void Accept(SearchToken suggestion)
    {
        if (VaultSearch.Apply(suggestion, _app.Filters, _app.SearchVault, FolderNames, Organizations) is not { } applied) return;
        IReadOnlyList<string> words = SearchToken.Words(_searchText);
        _paletteMatcher = null;
        _searchText = words.Count > 1 ? string.Join(' ', words.SkipLast(1)) + " " : "";
        if (applied.Filters == _app.Filters && applied.Vault == _app.SearchVault) ApplyFilter();
        else _app.SetFilters(applied.Filters, applied.Vault);
    }

    /// <summary>The filters that are on: the vault first, then the others.</summary>
    public IReadOnlyList<SearchToken> Chips =>
    [
        .. _app.SearchVault is { } vault ? [new SearchToken.InVault(vault)] : Array.Empty<SearchToken>(),
        .. _app.Filters.Tokens,
    ];

    public void RemoveChip(SearchToken chip) =>
        _app.SetFilters(_app.Filters.Without(chip), chip is SearchToken.InVault ? null : _app.SearchVault);

    public void ClearFilters() => _app.SetFilters(new SearchFilters(), null);

    public IReadOnlyList<string> FolderNames => _folderNames ??= FolderScope.UniqueSortedNames(
        FolderScope.Visible([.. _app.Sources.SelectMany(source => source.Folders)], AccountId));

    public IReadOnlyList<Grouping> Organizations => _organizations ??= [.. Shown.SelectMany(source => source.Organizations)];

    void InvalidateScope()
    {
        _report = null;
        _folderNames = null;
        _organizations = null;
        _sidebar = null;
        _totals = null;
        _counts.Clear();
    }

    /// <summary>The account the list is narrowed to, or null for all vaults.</summary>
    public string? AccountId
    {
        get => _accountId;
        set
        {
            if (_accountId == value) return;
            _accountId = value;
            InvalidateScope();
            ApplyFilter();
        }
    }

    public VaultFilter Filter
    {
        get => _filter;
        set
        {
            if (_filter == value) return;
            _filter = value;
            ApplyFilter();
        }
    }

    /// <summary>The one selected item; null when none or several are.</summary>
    public VaultItem? Selected
    {
        get => _selection.Count == 1 ? _selection[0] : null;
        set => Select(value is null ? [] : [value]);
    }

    public IReadOnlyList<VaultItem> Selection => _selection;

    /// <summary>The Send shown on the Sends page.</summary>
    public (string AccountId, string Id)? SelectedSend
    {
        get => _selectedSend;
        set
        {
            if (_selectedSend == value) return;
            _selectedSend = value;
            Touch();
        }
    }

    /// <summary>The Sends of the accounts in view.</summary>
    public IReadOnlyList<SendItem> Sends => [.. Shown.SelectMany(source => source.Sends)];

    /// <summary>The entries of the sidebar whose own entries show. The folders do from the start: rows are dragged to them.</summary>
    public IReadOnlyCollection<object> Unfolded
    {
        get => _unfolded;
        set
        {
            _unfolded = value;
            Touch();
        }
    }

    /// <summary>Opens every folder above this one, so that it can be seen.</summary>
    public void Unfold(string path)
    {
        var keys = new HashSet<object>(_unfolded) { "folders" };
        for (var end = path.IndexOf('/'); end > 0; end = path.IndexOf('/', end + 1)) keys.Add(new VaultFilter.InFolder(path[..end]));
        Unfolded = keys;
    }

    /// <summary>Keeps the folder and the ones below it as open as they were: their keys hold the path.</summary>
    public void FolderMoved(string path, string renamed) => Unfolded = _unfolded
        .Select(key => key is VaultFilter.InFolder folder
            && (folder.Path == path || folder.Path.StartsWith(path + "/", StringComparison.Ordinal))
                ? new VaultFilter.InFolder(renamed + folder.Path[path.Length..])
                : key)
        .ToHashSet();

    public void Select(IReadOnlyList<VaultItem> items)
    {
        if (_selection.SequenceEqual(items, ReferenceEqualityComparer.Instance)) return;
        _selection = [.. items];
        Touch();
    }

    /// <summary>The listed item of that account and id.</summary>
    public VaultItem? Find(string accountId, string id) =>
        _items.FirstOrDefault(item => item.Id == id && item.AccountId == accountId);

    /// <summary>
    /// The total beside the count shown: all items of the trash, of the archive, or all the others, of the account chosen
    /// or of every account. A search, its filters and its vault narrow what is shown, not this.
    /// </summary>
    public int TotalCount
    {
        get
        {
            var totals = _totals ??= CountItems();
            return Filter is VaultFilter.Trash ? totals.Trash
                : Filter is VaultFilter.Archive ? totals.Archive : totals.Active;
        }
    }

    (int Active, int Archive, int Trash) CountItems()
    {
        var (active, archive, trash) = (0, 0, 0);
        foreach (var item in _items)
        {
            if (AccountId is not null && AccountId != item.AccountId) continue;
            if (item.IsDeleted) trash++;
            else if (item.IsArchived) archive++;
            else active++;
        }

        return (active, archive, trash);
    }

    /// <summary>How many items an entry of the sidebar stands for in the account chosen, whatever is searched for.</summary>
    public int CountOf(VaultFilter filter)
    {
        if (filter is VaultFilter.Watchtower) return Report.ProblemCount;
        if (filter is VaultFilter.Sends) return Shown.Sum(source => source.Sends.Count);
        if (_counts.TryGetValue(filter, out var known)) return known;
        return _counts[filter] = _items.Count(item => (AccountId is null || item.AccountId == AccountId) && filter.Matches(item));
    }

    public int HiddenCount => Shown.Sum(source => source.HiddenCount);

    public bool IsSyncing => Shown.Any(source => source.IsSyncing);

    /// <summary>The worst problem of the accounts in view. One expired account does not stop the others.</summary>
    public SyncProblem Problem => Shown.Select(source => source.Problem).DefaultIfEmpty().Max();

    public DateTimeOffset? LastSynced => Shown.Select(source => source.LastSynced).Min();

    IEnumerable<IVaultSource> Shown =>
        _app.Sources.Where(source => AccountId is null || source.Account.Id == AccountId);

    /// <summary>Syncs the accounts in view. One that fails does not stop the ones after it.</summary>
    public Task SyncAsync() => SyncBatch.RunAsync(Shown.ToList(), source => source.RefreshAsync());

    /// <summary>The sidebar tree. Its keys are filters; the group headings have a text key.</summary>
    public IReadOnlyList<TreeViewItem> Sidebar(AppText text)
    {
        if (_sidebar is { } cached && cached.Text == text) return cached.Items;

        List<TreeViewItem> entries =
        [
            Entry(new VaultFilter.AllItems(), text.AllItems),
            Entry(new VaultFilter.Favorites(), text.Favorites),
        ];
        foreach (var kind in Kinds)
        {
            // A kind shows once the vault has one; logins, cards, identities and notes always do.
            if (kind > ItemKind.Identity && kind != ItemKind.Note && _items.All(item => item.Kind != kind)) continue;
            entries.Add(Entry(new VaultFilter.OfKind(kind), KindName(kind, text)));
        }

        entries.Add(Entry(new VaultFilter.Codes(), text.OneTimeCodes));
        entries.Add(Entry(new VaultFilter.Sends(), text.Sends));
        entries.Add(Entry(new VaultFilter.Generator(), text.Generator));
        entries.Add(Entry(new VaultFilter.Watchtower(), text.Watchtower));

        var folders = FolderNode.Tree(FolderScope.Visible(
            [.. _app.Sources.SelectMany(source => source.Folders)], AccountId));
        entries.Add(new TreeViewItem("folders", text.Folders,
        [
            .. folders.Select(FolderEntry),
            Entry(new VaultFilter.NoFolder(), text.NoFolder),
        ]));

        var collections = Organizations
            .Select(organization => new TreeViewItem("org:" + organization.Id, organization.Name,
                [.. organization.Children.Select(c => Entry(new VaultFilter.InCollection(c.Id), c.Name))]))
            .ToList();
        if (collections.Count > 0) entries.Add(new TreeViewItem("collections", text.Collections, collections));

        entries.Add(Entry(new VaultFilter.Archive(), text.Archive));
        entries.Add(Entry(new VaultFilter.Trash(), text.Trash));
        _sidebar = (text, entries);
        return entries;

        static TreeViewItem Entry(VaultFilter filter, string header) => new(filter, header);

        static TreeViewItem FolderEntry(FolderNode node) => new(
            new VaultFilter.InFolder(node.Path),
            node.Name,
            node.Children.Count == 0 ? null : [.. node.Children.Select(FolderEntry)]);
    }

    public void Dispose()
    {
        _app.SourcesChanged -= Reload;
        _app.FiltersChanged -= ApplyFilter;
        _app.WatchtowerChanged -= OnWatchtowerChanged;
        View.Dispose();
    }

    public static string KindName(ItemKind kind, AppText text) => kind switch
    {
        ItemKind.Login => text.Logins,
        ItemKind.Card => text.Cards,
        ItemKind.Identity => text.Identities,
        ItemKind.Note => text.SecureNotes,
        ItemKind.SshKey => text.SshKeys,
        ItemKind.BankAccount => text.BankAccounts,
        ItemKind.DriversLicense => text.DriversLicenses,
        ItemKind.Passport => text.Passports,
        _ => "",
    };

    void Reload()
    {
        var closed = _accountId is not null && _app.Sources.All(source => source.Account.Id != _accountId);
        if (closed) _accountId = null;

        // With every vault closed, what was searched for and the folder looked at go too: both name its contents.
        if (_app.Sources.Count == 0)
        {
            _searchText = "";
            _paletteMatcher = null;
            _filter = new VaultFilter.AllItems();
            _selectedSend = null;
        }
        else if (!closed && Contents().SequenceEqual(_contents, ReferenceEqualityComparer.Instance))
        {
            // A sync comes here when it starts and when it ends, and mostly it finds nothing new: only its state is drawn
            // again. Cards run out and passwords grow old without a change, though.
            if (_report?.Day != Today) _report = null;
            Touch();
            return;
        }

        InvalidateScope();
        ApplyFilter(reload: true);
    }

    /// <summary>
    /// All that the list, the sidebar and their numbers are worked out from. None of it changes once it was made: a sync
    /// that finds something new brings new objects.
    /// </summary>
    IEnumerable<object> Contents()
    {
        yield return _app.Text.Culture;
        foreach (var source in _app.Sources)
        {
            yield return source;
            foreach (var folder in source.Folders) yield return folder;
            foreach (var organization in source.Organizations) yield return organization;
            foreach (var item in source.Items) yield return item;
        }
    }

    void ReplaceItems()
    {
        _contents = [.. Contents()];
        var selection = _selection;
        var names = StringComparer.Create(_app.Text.Culture, ignoreCase: true);
        _items.ReplaceAll(_app.Sources
            .SelectMany(source => source.Items)
            .Where(item => item.IsSupported)
            .OrderBy(item => item.Name, names));

        // The same items keep the selection, as the new objects the sync decoded.
        _selection = [.. selection.Select(item => Find(item.AccountId, item.Id)).OfType<VaultItem>()];
    }

    bool Matches(VaultItem item)
    {
        if (AccountId is not null && item.AccountId != AccountId) return false;
        if (!Filter.Matches(item)) return false;
        if (!VaultSearch.InVault(item, _app.SearchVault)) return false;
        if (!_app.Filters.Matches(item, _hasIssue)) return false;

        return SearchedFor?.Matches(item) != false;
    }

    /// <summary>The findings of Watchtower over the accounts in view, worked out when they are first asked for.</summary>
    public WatchtowerReport Report => (_report ??= (Today, WatchtowerReport.Of(
        _items.Where(item => AccountId is null || item.AccountId == AccountId),
        _app.Services.Time.GetUtcNow(),
        _app.Breaches,
        _app.TwoFactorSites,
        StringComparer.Create(_app.Text.Culture, ignoreCase: true)))).Report;

    DateTime Today => _app.Services.Time.GetUtcNow().UtcDateTime.Date;

    void OnWatchtowerChanged()
    {
        _report = null;
        ApplyFilter();
    }

    void ApplyFilter() => ApplyFilter(reload: false);

    /// <summary>Every change of a filter comes here, so that a hidden row does not stay selected.</summary>
    void ApplyFilter(bool reload)
    {
        _suggestions = null;
        SearchedFor = _paletteMatcher is { } matcher ? matcher : WordMatch.Of(SearchText);
        // ReplaceAll already refreshes the view through its Reset notification.
        if (reload) ReplaceItems();
        else View.Refresh();
        if (!_selection.All(Matches)) _selection = [.. _selection.Where(Matches)];
        Touch();
    }

    void Touch()
    {
        Revision++;
        RaisePropertyChanged(nameof(Revision));
    }
}
