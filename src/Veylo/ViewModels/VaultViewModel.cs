using AwAUI.Mvvm;
using Veylo.Models;
using Veylo.Services;

namespace Veylo.ViewModels;

public sealed class VaultViewModel : ObservableObject, IDisposable
{
    public const string AllCategories = "All categories";

    readonly IVaultSource _source;
    readonly BulkObservableCollection<VaultEntry> _entries = [];

    string _searchText = "";
    IReadOnlyList<string> _categories = [AllCategories];
    int _categoryIndex;
    bool _issuesOnly;
    bool _isBusy;
    string _errorMessage = "";
    string _statusText = "";
    VaultEntry? _selectedEntry;

    public VaultViewModel(IVaultSource source, TimeProvider time)
    {
        _source = source;
        Today = DateOnly.FromDateTime(time.GetLocalNow().DateTime);
        View = new CollectionView<VaultEntry>(_entries) { Filter = Matches };
        ReloadCommand = new AsyncRelayCommand(ReloadAsync, () => !IsBusy);
        MarkRotatedCommand = new AsyncRelayCommand(MarkRotatedAsync, () => !IsBusy && SelectedEntry is not null);
        ClearFiltersCommand = new RelayCommand(ClearFilters);
        UpdateStatus();
    }

    public DateOnly Today { get; }

    /// <summary>The filtered rows. The grid binds to this and sorts it itself.</summary>
    public CollectionView<VaultEntry> View { get; }

    public AsyncRelayCommand ReloadCommand { get; }

    public AsyncRelayCommand MarkRotatedCommand { get; }

    public RelayCommand ClearFiltersCommand { get; }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value)) ApplyFilter();
        }
    }

    public IReadOnlyList<string> Categories
    {
        get => _categories;
        private set => SetProperty(ref _categories, value);
    }

    public int CategoryIndex
    {
        get => _categoryIndex;
        set
        {
            if (value < 0 || value >= Categories.Count) return;
            if (SetProperty(ref _categoryIndex, value)) ApplyFilter();
        }
    }

    public bool IssuesOnly
    {
        get => _issuesOnly;
        set
        {
            if (SetProperty(ref _issuesOnly, value)) ApplyFilter();
        }
    }

    public VaultEntry? SelectedEntry
    {
        get => _selectedEntry;
        set
        {
            if (SetProperty(ref _selectedEntry, value)) MarkRotatedCommand.NotifyCanExecuteChanged();
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!SetProperty(ref _isBusy, value)) return;
            ReloadCommand.NotifyCanExecuteChanged();
            MarkRotatedCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>Empty when the last command succeeded.</summary>
    public string ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public void Dispose()
    {
        ReloadCommand.Cancel();
        View.Dispose();
    }

    async Task ReloadAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;
        ErrorMessage = "";
        try
        {
            var entries = await _source.LoadAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            var category = Categories[CategoryIndex];
            SelectedEntry = null;
            Categories = [AllCategories, .. entries.Select(e => e.Category).Distinct().Order(StringComparer.OrdinalIgnoreCase)];
            _categoryIndex = Math.Max(0, Categories.ToList().IndexOf(category));
            RaisePropertyChanged(nameof(CategoryIndex));
            _entries.ReplaceAll(entries);
            ApplyFilter();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The rows already on screen stay as they are.
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not load the vault: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    async Task MarkRotatedAsync()
    {
        if (SelectedEntry is not { } target) return;

        IsBusy = true;
        ErrorMessage = "";
        try
        {
            var updated = target with { ChangedOn = Today };
            await _source.SaveAsync(updated, CancellationToken.None);

            var index = _entries.IndexOf(target);
            if (index < 0) return;
            _entries[index] = updated;
            SelectedEntry = updated;
            ApplyFilter();
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not save '{target.Title}': {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    void ClearFilters()
    {
        SearchText = "";
        CategoryIndex = 0;
        IssuesOnly = false;
    }

    bool Matches(VaultEntry entry)
    {
        if (IssuesOnly && !entry.HasIssue(Today)) return false;
        if (CategoryIndex > 0 && entry.Category != Categories[CategoryIndex]) return false;

        var term = SearchText.Trim();
        return term.Length == 0
            || entry.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
            || entry.UserName.Contains(term, StringComparison.OrdinalIgnoreCase)
            || entry.Website.Contains(term, StringComparison.OrdinalIgnoreCase);
    }

    void ApplyFilter()
    {
        View.Refresh();
        // A row the filter hides must not stay the target of a command.
        if (SelectedEntry is { } selected && !Matches(selected)) SelectedEntry = null;
        UpdateStatus();
    }

    void UpdateStatus()
    {
        var issues = _entries.Count(e => e.HasIssue(Today));
        StatusText = $"{View.Count:N0} of {_entries.Count:N0} entries · {issues:N0} with issues";
    }
}
