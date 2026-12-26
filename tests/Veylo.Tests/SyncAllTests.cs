using Veylo.Sessions;
using Veylo.State;
using Veylo.ViewModels;
using Veylo.Vault;

namespace Veylo.Tests;

public sealed class SyncAllTests : IDisposable
{
    readonly FakeVaultSource _expired = new("one")
    {
        Failure = new ApiException(new ApiError.Http(401, null)),
        Problem = SyncProblem.SignInExpired,
    };

    readonly FakeVaultSource _working = new("two", "sam@example.com");
    readonly AppModel _app;
    PageHost? _opened;

    public SyncAllTests()
    {
        _app = new AppModel(new AppServices
        {
            Time = new FixedTimeProvider(),
            DemoSources = [_expired, _working],
            SystemCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US"),
        });
        _app.Start();
    }

    // Opened in the test, not in the constructor: xUnit sets its own synchronization context in between.
    PageHost _page => _opened ??= new PageHost(_app);

    public void Dispose() => _page.Dispose();

    [Fact]
    public void Sync_now_reaches_the_accounts_after_one_that_fails()
    {
        _page.Click("sync");

        Assert.Equal(1, _expired.Refreshes);
        Assert.Equal(1, _working.Refreshes);
        Assert.Contains(_page.App.Text.SessionExpired, _page.Text);
    }

    [Fact]
    public async Task The_failure_is_still_reported_to_the_caller()
    {
        using var vault = new VaultViewModel(_page.App);

        await Assert.ThrowsAsync<ApiException>(vault.SyncAsync);

        Assert.Equal(1, _working.Refreshes);
    }

    [Fact]
    public async Task Only_the_chosen_account_is_synced()
    {
        using var vault = new VaultViewModel(_page.App) { AccountId = "two" };

        await vault.SyncAsync();

        Assert.Equal(0, _expired.Refreshes);
        Assert.Equal(1, _working.Refreshes);
    }
}
