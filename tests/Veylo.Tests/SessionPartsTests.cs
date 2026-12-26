using Veylo.Sessions;
using Veylo.Vault;

namespace Veylo.Tests;

/// <summary>Upstream SingleFlightTests.</summary>
public class SingleFlightTests
{
    [Fact]
    public void Overlapping_calls_share_one_run() => UiThread.Run(async () =>
    {
        var flight = new SingleFlight();
        var runs = 0;
        var gate = new TaskCompletionSource();
        Task Work(CancellationToken cancel)
        {
            runs++;
            return gate.Task;
        }

        var first = flight.RunAsync(Work);
        Assert.True(flight.IsRunning);
        var second = flight.RunAsync(Work);
        var third = flight.RunAsync(Work);
        gate.SetResult();
        await Task.WhenAll(first, second, third);

        Assert.Equal(1, runs);
        Assert.False(flight.IsRunning);
    });

    [Fact]
    public void Sequential_calls_each_run() => UiThread.Run(async () =>
    {
        var flight = new SingleFlight();
        var runs = 0;
        Task Work(CancellationToken cancel)
        {
            runs++;
            return Task.CompletedTask;
        }

        await flight.RunAsync(Work);
        await flight.RunAsync(Work);

        Assert.Equal(2, runs);
        Assert.False(flight.IsRunning);
    });

    [Fact]
    public void A_failure_is_shared_and_cleared() => UiThread.Run(async () =>
    {
        var flight = new SingleFlight();
        var gate = new TaskCompletionSource();
        async Task Failing(CancellationToken cancel)
        {
            await gate.Task;
            throw new InvalidOperationException("boom");
        }

        var first = flight.RunAsync(Failing);
        var second = flight.RunAsync(Failing);
        gate.SetResult();

        await Assert.ThrowsAsync<InvalidOperationException>(() => first);
        await Assert.ThrowsAsync<InvalidOperationException>(() => second);
        Assert.False(flight.IsRunning);
        var ran = false;
        await flight.RunAsync(_ =>
        {
            ran = true;
            return Task.CompletedTask;
        });
        Assert.True(ran);
    });

    [Fact]
    public void Wait_returns_after_the_run_ends_however_it_ends() => UiThread.Run(async () =>
    {
        var flight = new SingleFlight();
        var gate = new TaskCompletionSource();
        var run = flight.RunAsync(async _ => await gate.Task);

        var waiting = flight.WaitAsync();
        Assert.False(waiting.IsCompleted);
        gate.SetException(new InvalidOperationException("boom"));
        await waiting;

        Assert.True(run.IsFaulted);
    });

    [Fact]
    public void Cancel_stops_the_run_and_lets_a_new_one_start() => UiThread.Run(async () =>
    {
        var flight = new SingleFlight();
        var first = flight.RunAsync(cancel => Task.Delay(Timeout.Infinite, cancel));

        flight.Cancel();

        Assert.False(flight.IsRunning);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
    });
}

/// <summary>Upstream FolderTreeTests.</summary>
public class FolderTreeTests
{
    private static Grouping Folder(string id, string name, string account) => new(id, name) { AccountId = account, CanWrite = true };

    private static readonly Grouping[] s_folders =
    [
        Folder("a-k1", "K1", "acct-a"), Folder("a-k3", "K3", "acct-a"),
        Folder("b-k2", "K2", "acct-b"), Folder("b-k3", "K3", "acct-b"), Folder("b-k3-sub", "K3/SubB", "acct-b"),
    ];

    private static FolderNode K3(IReadOnlyList<FolderNode> tree) => tree.Single(node => node.Path == "K3");

    [Fact]
    public void All_accounts_merge_same_folder_names_into_one_row()
    {
        var tree = FolderNode.Tree(FolderScope.Visible(s_folders, null));

        Assert.Equal(["K1", "K2", "K3"], tree.Select(node => node.Path));
        Assert.Equal(["a-k3", "b-k3"], K3(tree).FolderIds);
        Assert.Equal(["K3/SubB"], K3(tree).Children.Select(node => node.Path));
    }

    [Fact]
    public void A_focused_account_shows_only_its_own_folders()
    {
        var a = FolderNode.Tree(FolderScope.Visible(s_folders, "acct-a"));
        Assert.Equal(["K1", "K3"], a.Select(node => node.Path));
        Assert.Equal(["a-k3"], K3(a).FolderIds);
        Assert.Empty(K3(a).Children);

        var b = FolderNode.Tree(FolderScope.Visible(s_folders, "acct-b"));
        Assert.Equal(["K2", "K3"], b.Select(node => node.Path));
        Assert.Equal(["b-k3"], K3(b).FolderIds);
        Assert.Equal(["K3/SubB"], K3(b).Children.Select(node => node.Path));
    }

    [Fact]
    public void Unique_names_follow_the_focus()
    {
        Assert.Equal(["K1", "K2", "K3", "K3/SubB"], FolderScope.UniqueSortedNames(FolderScope.Visible(s_folders, null)));
        Assert.Equal(["K1", "K3"], FolderScope.UniqueSortedNames(FolderScope.Visible(s_folders, "acct-a")));
        Assert.Equal(["K2", "K3", "K3/SubB"], FolderScope.UniqueSortedNames(FolderScope.Visible(s_folders, "acct-b")));
    }

    [Fact]
    public void Paths_match_exactly_or_as_virtual_parents()
    {
        var a = FolderScope.Visible(s_folders, "acct-a");
        Assert.True(FolderScope.ContainsPath("K1", a));
        Assert.True(FolderScope.ContainsPath("K3", a));
        Assert.False(FolderScope.ContainsPath("K2", a));
        Assert.False(FolderScope.ContainsPath("K3/SubB", a));

        Grouping[] virtualOnly = [Folder("b-sub", "Work/SubB", "acct-b")];
        Assert.True(FolderScope.ContainsPath("Work", virtualOnly));
        Assert.True(FolderScope.ContainsPath("Work/SubB", virtualOnly));
        Assert.False(FolderScope.ContainsPath("Work2", virtualOnly));
    }
}

public class AccountIdentityTests
{
    private static SavedAccount Account(string email) => new()
    {
        Id = email, Email = email, Environment = ServerEnvironment.Us, Kdf = new Veylo.Crypto.KdfConfig.Pbkdf2(600_000), ProtectedUserKey = "",
    };

    [Theory]
    [InlineData(new[] { "usagi@example.com" }, new[] { "U" })]
    [InlineData(new[] { "sinhong2011@example.com", "sinhong516+test01@example.com" }, new[] { "S2", "ST" })]
    [InlineData(new[] { "kim@one.test", "kim@two.test" }, new[] { "KO", "KT" })]
    [InlineData(new[] { "kim@one.test", "karl@one.test" }, new[] { "K1", "K2" })]
    public void Initials_tell_the_accounts_apart(string[] emails, string[] initials)
    {
        SavedAccount[] accounts = [.. emails.Select(Account)];

        Assert.Equal(initials, accounts.Select(account => AccountIdentity.Initials(account, accounts)));
    }

    [Fact]
    public void A_chosen_label_and_tint_win()
    {
        var chosen = Account("a@b.c") with { BadgeLabel = " Work ", BadgeColor = "gray" };
        var other = Account("d@b.c") with { BadgeColor = "no such colour" };
        SavedAccount[] accounts = [chosen, other];

        Assert.Equal("Wor", AccountIdentity.Initials(chosen, accounts));
        Assert.Equal("gray", AccountIdentity.Tint(chosen, accounts));
        Assert.Equal("orange", AccountIdentity.Tint(other, accounts));
    }
}
