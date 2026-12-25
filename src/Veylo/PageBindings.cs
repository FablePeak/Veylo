using AwAUI.Mvvm;
using Veylo.Models;
using Veylo.Services;
using Veylo.ViewModels;

namespace Veylo;

/// <summary>The view model properties the page redraws for, each behind a typed adapter.</summary>
sealed class PageBindings : IDisposable
{
    readonly bool _ownsViewModel;

    public PageBindings(VaultViewModel? viewModel)
    {
        _ownsViewModel = viewModel is null;
        Vm = viewModel ?? new VaultViewModel(new SampleVaultSource(TimeProvider.System), TimeProvider.System);

        Search = ObservableStateAdapter.For(Vm, nameof(Vm.SearchText), vm => vm.SearchText);
        Categories = ObservableStateAdapter.For(Vm, nameof(Vm.Categories), vm => vm.Categories);
        CategoryIndex = ObservableStateAdapter.For(Vm, nameof(Vm.CategoryIndex), vm => vm.CategoryIndex);
        IssuesOnly = ObservableStateAdapter.For(Vm, nameof(Vm.IssuesOnly), vm => vm.IssuesOnly);
        IsBusy = ObservableStateAdapter.For(Vm, nameof(Vm.IsBusy), vm => vm.IsBusy);
        Error = ObservableStateAdapter.For(Vm, nameof(Vm.ErrorMessage), vm => vm.ErrorMessage);
        Status = ObservableStateAdapter.For(Vm, nameof(Vm.StatusText), vm => vm.StatusText);
        Selected = ObservableStateAdapter.For(Vm, nameof(Vm.SelectedEntry), vm => vm.SelectedEntry);
    }

    public VaultViewModel Vm { get; }

    public ObservableStateAdapter<string> Search { get; }
    public ObservableStateAdapter<IReadOnlyList<string>> Categories { get; }
    public ObservableStateAdapter<int> CategoryIndex { get; }
    public ObservableStateAdapter<bool> IssuesOnly { get; }
    public ObservableStateAdapter<bool> IsBusy { get; }
    public ObservableStateAdapter<string> Error { get; }
    public ObservableStateAdapter<string> Status { get; }
    public ObservableStateAdapter<VaultEntry?> Selected { get; }

    public void Dispose()
    {
        Search.Dispose();
        Categories.Dispose();
        CategoryIndex.Dispose();
        IssuesOnly.Dispose();
        IsBusy.Dispose();
        Error.Dispose();
        Status.Dispose();
        Selected.Dispose();
        if (_ownsViewModel) Vm.Dispose();
    }
}
