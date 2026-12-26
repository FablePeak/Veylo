using AwAUI.Controls;
using AwAUI.Mvvm;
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
    VaultItem? _selected;

    public VaultViewModel(AppModel app)
    {
        _app = app;
        View = new CollectionView<VaultItem>(_items) { Filter = Matches };
        app.SourcesChanged += Reload;
        Reload();
    }

    public int Revision { get; private set; }

    /// <summary>The filtered rows. The grid binds to this and sorts it itself.</summary>
    public CollectionView<VaultItem> View { get; }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (_searchText == value) return;
            _searchText = value;
            ApplyFilter();
        }
    }

    /// <summary>The account the list is narrowed to, or null for all vaults.</summary>
    public string? AccountId
    {
        get => _accountId;
        set
        {
            if (_accountId == value) return;
            _accountId = value;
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

    public VaultItem? Selected
    {
        get => _selected;
        set
        {
            if (ReferenceEquals(_selected, value)) return;
            _selected = value;
            Touch();
        }
    }

    /// <summary>Items that are neither archived nor in the trash.</summary>
    public int ActiveCount => _items.Count(item => !item.IsDeleted && !item.IsArchived);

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

    static bool SameItem(VaultItem a, VaultItem b) => a.Id == b.Id && a.AccountId == b.AccountId;

    void Reload()
    {
        if (_accountId is not null && _app.Sources.All(source => source.Account.Id != _accountId)) _accountId = null;

        var selected = _selected;
        var names = StringComparer.Create(_app.Text.Culture, ignoreCase: true);
        _items.ReplaceAll(_app.Sources
            .SelectMany(source => source.Items)
            .Where(item => item.IsSupported)
            .OrderBy(item => item.Name, names));

        // The same item keeps the selection, as the new object the sync decoded.
        _selected = selected is null ? null : _items.FirstOrDefault(item => SameItem(item, selected));
        ApplyFilter();
    }

    bool Matches(VaultItem item)
    {
        if (AccountId is not null && item.AccountId != AccountId) return false;
        if (!Filter.Matches(item)) return false;

        var term = SearchText.Trim();
        return term.Length == 0
            || item.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase)
            || item.Username?.Contains(term, StringComparison.OrdinalIgnoreCase) == true
            || item.Uris.Any(uri => uri.Contains(term, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Every change of a filter comes here, so that a hidden row does not stay selected.</summary>
    void ApplyFilter()
    {
        View.Refresh();
        if (_selected is { } selected && !Matches(selected)) _selected = null;
        Touch();
    }

    void Touch()
    {
        Revision++;
        RaisePropertyChanged(nameof(Revision));
    }
}
