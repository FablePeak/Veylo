using System.Text;
using Veylo.Text;
using Veylo.Vault;

namespace Veylo.Browser;

/// <summary>Where the browser extension's host reaches the app.</summary>
public interface IBrowserChannel : IDisposable
{
    /// <param name="answer">Turns one request into its reply. It is called on any thread.</param>
    /// <returns>False when the app cannot listen, such as while another copy does.</returns>
    bool Start(Func<byte[], CancellationToken, Task<byte[]>> answer);

    /// <summary>Stops listening. <see cref="Start"/> may be called again.</summary>
    void Stop();
}

/// <summary>A login the browser saw submitted, waiting for Save or Not Now. In memory only; it prints only its id.</summary>
public sealed record PendingLoginSave
{
    public string Id { get; } = Guid.NewGuid().ToString("N");

    public required string Host { get; init; }

    public required string Scheme { get; init; }

    public required string Username { get; init; }

    public required string Password { get; init; }

    /// <summary>The login whose password this replaces; null saves a new one.</summary>
    public string? ExistingId { get; init; }

    public string? ExistingName { get; init; }

    /// <summary>Where Save writes, decided when the login was submitted.</summary>
    public required string AccountId { get; init; }

    /// <summary>The account's email, with more than one saved: every prompt says which vault Save writes to.</summary>
    public string? AccountEmail { get; init; }

    /// <summary>The page's own card asks about it, so that no notification has to.</summary>
    public bool IsOnPage { get; init; }

    /// <summary>Remembers a "Sign in with" instead of a password, which is then empty.</summary>
    public SignInProvider? Provider { get; init; }

    public bool IsUpdate => ExistingId is not null;

    public string Key => MakeKey(Host, Username, Provider);

    public static string MakeKey(string host, string username, SignInProvider? provider) =>
        host + "\0" + username.ToLowerInvariant() + (provider is { } named ? "\0" + named.Id() : "");

    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(Id)).Append(" = ").Append(Id);
        return true;
    }
}

/// <summary>How a waiting login is worded, in the app's list and in its notification. Never the password.</summary>
public static class PendingSaveText
{
    public static string Title(this PendingLoginSave save, AppText text) =>
        save.Provider is { } provider ? text.RememberSignIn(Site(save), provider.DisplayName())
        : save.ExistingName is { } name ? text.UpdatePasswordFor(name)
        : text.SaveLoginFor(Site(save));

    public static string Detail(this PendingLoginSave save, AppText text) => string.Join(" · ", new[]
    {
        save.Username.Length > 0 ? save.Username : text.NoUsername,
        save.Host,
        save.AccountEmail is { } account ? text.SavesTo(account) : null,
    }.OfType<string>());

    public static string Verb(this PendingLoginSave save, AppText text) => save.IsUpdate ? text.Update : text.Save;

    static string Site(PendingLoginSave save) =>
        save.Host.StartsWith("www.", StringComparison.Ordinal) ? save.Host[4..] : save.Host;
}

/// <summary>A browser waiting for the user to allow something. It is answered once.</summary>
public sealed class BrowserApproval
{
    readonly TaskCompletionSource<bool> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The browser's name.</summary>
    public required string Browser { get; init; }

    /// <summary>What it wants to do, naming the item and the site.</summary>
    public required string Action { get; init; }

    /// <summary>Set when the item asks for the master password before this.</summary>
    public VaultItem? Confirm { get; init; }

    public Task<bool> Answer => _answer.Task;

    public void Allow() => _answer.TrySetResult(true);

    public void Deny() => _answer.TrySetResult(false);
}
