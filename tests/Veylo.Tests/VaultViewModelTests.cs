using Veylo.ViewModels;

namespace Veylo.Tests;

public sealed class VaultViewModelTests
{
    readonly FakeVaultSource _source = new();

    async Task<VaultViewModel> LoadedAsync()
    {
        var vm = new VaultViewModel(_source, new FixedTimeProvider());
        await vm.ReloadCommand.ExecuteAsync(null);
        return vm;
    }

    static int[] Ids(VaultViewModel vm) => [.. vm.View.Select(e => e.Id)];

    [Theory]
    [InlineData("PAYROLL", new[] { 3 })]
    [InlineData("alex", new[] { 1, 3 })]
    [InlineData("forum.example", new[] { 4 })]
    [InlineData("  bank  ", new[] { 2 })]
    [InlineData("nothing", new int[0])]
    public async Task Search_matches_title_user_and_website(string term, int[] expected)
    {
        using var vm = await LoadedAsync();

        vm.SearchText = term;

        Assert.Equal(expected, Ids(vm));
    }

    [Fact]
    public async Task Category_and_issue_filters_combine_and_clear()
    {
        using var vm = await LoadedAsync();
        Assert.Equal(["All categories", "Finance", "Personal", "Work"], vm.Categories);

        vm.IssuesOnly = true;
        Assert.Equal([2, 3, 4], Ids(vm)); // weak, stale, reused

        vm.CategoryIndex = vm.Categories.ToList().IndexOf("Finance");
        Assert.Equal([2, 3], Ids(vm));

        vm.SearchText = "pay";
        Assert.Equal([3], Ids(vm));
        Assert.Equal("1 of 5 entries · 3 with issues", vm.StatusText);

        vm.ClearFiltersCommand.Execute(null);
        Assert.Equal([1, 2, 3, 4, 5], Ids(vm));
        Assert.Equal("5 of 5 entries · 3 with issues", vm.StatusText);
    }

    [Fact]
    public async Task Reload_is_busy_and_disabled_until_the_load_completes()
    {
        _source.PendingLoad = new();
        using var vm = new VaultViewModel(_source, new FixedTimeProvider());

        var running = vm.ReloadCommand.ExecuteAsync(null);

        Assert.True(vm.IsBusy);
        Assert.False(vm.ReloadCommand.CanExecute(null));
        Assert.Empty(vm.View);

        _source.PendingLoad.SetResult(_source.Entries);
        await running;

        Assert.False(vm.IsBusy);
        Assert.True(vm.ReloadCommand.CanExecute(null));
        Assert.Equal(5, vm.View.Count);
    }

    [Fact]
    public async Task Cancelling_a_reload_keeps_the_rows_and_reports_no_error()
    {
        using var vm = await LoadedAsync();
        _source.PendingLoad = new();

        var running = vm.ReloadCommand.ExecuteAsync(null);
        vm.ReloadCommand.Cancel();
        await running;

        Assert.False(vm.IsBusy);
        Assert.Equal("", vm.ErrorMessage);
        Assert.Equal(5, vm.View.Count);
    }

    [Fact]
    public async Task A_failed_load_is_reported_and_cleared_by_the_next_one()
    {
        _source.LoadError = new IOException("disk gone");
        using var vm = await LoadedAsync();

        Assert.Equal("Could not load the vault: disk gone", vm.ErrorMessage);
        Assert.False(vm.IsBusy);

        _source.LoadError = null;
        await vm.ReloadCommand.ExecuteAsync(null);

        Assert.Equal("", vm.ErrorMessage);
        Assert.Equal(5, vm.View.Count);
    }

    [Fact]
    public async Task Mark_rotated_needs_a_selection()
    {
        using var vm = await LoadedAsync();
        Assert.False(vm.MarkRotatedCommand.CanExecute(null));

        var changes = 0;
        vm.MarkRotatedCommand.CanExecuteChanged += (_, _) => changes++;
        vm.SelectedEntry = vm.View[0];

        Assert.True(vm.MarkRotatedCommand.CanExecute(null));
        Assert.True(changes > 0);
    }

    [Fact]
    public async Task Mark_rotated_saves_today_and_updates_the_row()
    {
        using var vm = await LoadedAsync();
        vm.SelectedEntry = vm.View.Single(e => e.Id == 3);

        await vm.MarkRotatedCommand.ExecuteAsync(null);

        var saved = Assert.Single(_source.Saved);
        Assert.Equal(FixedTimeProvider.Today, saved.ChangedOn);
        Assert.Equal(saved, vm.View.Single(e => e.Id == 3));
        Assert.Equal(saved, vm.SelectedEntry);
        Assert.Equal("5 of 5 entries · 2 with issues", vm.StatusText);
    }

    [Fact]
    public async Task A_row_that_stops_matching_after_rotation_is_deselected()
    {
        using var vm = await LoadedAsync();
        vm.IssuesOnly = true;
        vm.SelectedEntry = vm.View.Single(e => e.Id == 3);

        await vm.MarkRotatedCommand.ExecuteAsync(null);

        Assert.Equal([2, 4], Ids(vm));
        Assert.Null(vm.SelectedEntry);
        Assert.False(vm.MarkRotatedCommand.CanExecute(null));
    }

    [Fact]
    public async Task A_failed_save_leaves_the_row_as_it_was()
    {
        using var vm = await LoadedAsync();
        var target = vm.View.Single(e => e.Id == 3);
        vm.SelectedEntry = target;
        _source.SaveError = new IOException("read only");

        await vm.MarkRotatedCommand.ExecuteAsync(null);

        Assert.Equal("Could not save 'Payroll': read only", vm.ErrorMessage);
        Assert.Equal(target, vm.View.Single(e => e.Id == 3));
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task Filtering_out_the_selected_row_disables_the_command()
    {
        using var vm = await LoadedAsync();
        vm.SelectedEntry = vm.View.Single(e => e.Id == 1);

        vm.SearchText = "bank";

        Assert.Null(vm.SelectedEntry);
        Assert.False(vm.MarkRotatedCommand.CanExecute(null));
    }
}
