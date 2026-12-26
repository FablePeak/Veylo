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
    string _searchText = "";
    string? _accountId;
    VaultFilter _filter = new VaultFilter.AllItems();
    IReadOnlyList<VaultItem> _selection = [];
    (string AccountId, string Id)? _selectedSend;
    WatchtowerReport? _report;

    public VaultViewModel(AppModel app)
    {
        _app = app;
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

    void Search(string text, bool finishedOnly)
    {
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

    public IReadOnlyList<SearchToken> Suggestions =>
        VaultSearch.Suggestions(_searchText, _app.Filters, FolderNames, Organizations);

    /// <summary>Puts the suggested filter on and takes the half-typed word out of the text.</summary>
    public void Accept(SearchToken suggestion)
    {
        if (VaultSearch.Apply(suggestion, _app.Filters, _app.SearchVault, FolderNames, Organizations) is not { } applied) return;
        IReadOnlyList<string> words = SearchToken.Words(_searchText);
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

    public IReadOnlyList<string> FolderNames => FolderScope.UniqueSortedNames(
        FolderScope.Visible([.. _app.Sources.SelectMany(source => source.Folders)], AccountId));

    public IReadOnlyList<Grouping> Organizations => [.. Shown.SelectMany(source => source.Organizations)];

    /// <summary>The account the list is narrowed to, or null for all vaults.</summary>
    public string? AccountId
    {
        get => _accountId;
        set
        {
            if (_accountId == value) return;
            _accountId = value;
            _report = null;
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
            VaultFilter all = Filter is VaultFilter.Trash or VaultFilter.Archive ? Filter : new VaultFilter.AllItems();
            return _items.Count(item => (AccountId is null || item.AccountId == AccountId) && all.Matches(item));
        }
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
        List<TreeViewItem> entries =
        [
            Entry(new VaultFilter.AllItems(), text.AllItems),
            Entry(new VaultFilter.Favorites(), text.Favorites),
            Entry(new VaultFilter.Codes(), text.OneTimeCodes),
            Entry(new VaultFilter.Sends(), text.Sends),
            Entry(new VaultFilter.Generator(), text.Generator),
            Entry(new VaultFilter.Watchtower(), text.Watchtower),
        ];
        foreach (var kind in Kinds)
        {
            // A kind shows once the vault has one; logins, cards, identities and notes always do.
            if (kind > ItemKind.Identity && kind != ItemKind.Note && _items.All(item => item.Kind != kind)) continue;
            entries.Add(Entry(new VaultFilter.OfKind(kind), KindName(kind, text)));
        }

        var folders = FolderNode.Tree(FolderScope.Visible(
            [.. _app.Sources.SelectMany(source => source.Folders)], AccountId));
        entries.Add(new TreeViewItem("folders", text.Folders,
        [
            .. folders.Select(FolderEntry),
            Entry(new VaultFilter.NoFolder(), text.NoFolder),
        ]));

        var collections = Shown
            .SelectMany(source => source.Organizations)
            .Select(organization => new TreeViewItem("org:" + organization.Id, organization.Name,
                [.. organization.Children.Select(c => Entry(new VaultFilter.InCollection(c.Id), c.Name))]))
            .ToList();
        if (collections.Count > 0) entries.Add(new TreeViewItem("collections", text.Collections, collections));

        entries.Add(Entry(new VaultFilter.Archive(), text.Archive));
        entries.Add(Entry(new VaultFilter.Trash(), text.Trash));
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
        if (_accountId is not null && _app.Sources.All(source => source.Account.Id != _accountId)) _accountId = null;

        // With every vault closed, what was searched for and the folder looked at go too: both name its contents.
        if (_app.Sources.Count == 0)
        {
            _searchText = "";
            _filter = new VaultFilter.AllItems();
            _selectedSend = null;
        }

        var selection = _selection;
        var names = StringComparer.Create(_app.Text.Culture, ignoreCase: true);
        _items.ReplaceAll(_app.Sources
            .SelectMany(source => source.Items)
            .Where(item => item.IsSupported)
            .OrderBy(item => item.Name, names));

        _report = null;

        // The same items keep the selection, as the new objects the sync decoded.
        _selection = [.. selection.Select(item => Find(item.AccountId, item.Id)).OfType<VaultItem>()];
        ApplyFilter();
    }

    bool Matches(VaultItem item)
    {
        if (AccountId is not null && item.AccountId != AccountId) return false;
        if (!Filter.Matches(item)) return false;
        if (!VaultSearch.InVault(item, _app.SearchVault)) return false;
        if (!_app.Filters.IsEmpty
            && !_app.Filters.Matches(item, i => Watchtower.PasswordIssue(i, _app.Breaches) is not null))
        {
            return false;
        }

        var words = TextFold.Words(SearchText);
        return words.Length == 0 || SearchableItem.Of(item).HasEvery(words);
    }

    /// <summary>The findings of Watchtower over the accounts in view, worked out when they are first asked for.</summary>
    public WatchtowerReport Report => _report ??= WatchtowerReport.Of(
        _items.Where(item => AccountId is null || item.AccountId == AccountId),
        _app.Services.Time.GetUtcNow(),
        _app.Breaches,
        _app.TwoFactorSites,
        StringComparer.Create(_app.Text.Culture, ignoreCase: true));

    void OnWatchtowerChanged()
    {
        _report = null;
        ApplyFilter();
    }

    /// <summary>Every change of a filter comes here, so that a hidden row does not stay selected.</summary>
    void ApplyFilter()
    {
        View.Refresh();
        if (!_selection.All(Matches)) _selection = [.. _selection.Where(Matches)];
        Touch();
    }

    void Touch()
    {
        Revision++;
        RaisePropertyChanged(nameof(Revision));
    }
}
