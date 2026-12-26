using System.Collections.Frozen;
using Veylo.Vault;

namespace Veylo.State;

/// <summary>What Watchtower knows while a vault is open: the breach counts, the 2FA list and the reuse cleanup.</summary>
public sealed partial class AppModel
{
    readonly HashSet<(string AccountId, string Id)> _reuseKeepers = [];
    readonly List<(string AccountId, string Id)> _reuseFollowUps = [];
    CancellationTokenSource? _breachCheck;

    /// <summary>How often each password appears in known breaches; null until the user runs a check.</summary>
    public IReadOnlyDictionary<string, int>? Breaches { get; private set; }

    public DateTimeOffset? BreachesCheckedAt { get; private set; }

    public bool BreachCheckFailed { get; private set; }

    public bool IsCheckingBreaches => _breachCheck is not null;

    /// <summary>False with sample data, which goes nowhere near the network.</summary>
    public bool CanCheckBreaches => _services.Web is not null;

    /// <summary>Sites that offer two-step login, by domain, with their setup guide.</summary>
    public IReadOnlyDictionary<string, Uri> TwoFactorSites { get; private set; } = FrozenDictionary<string, Uri>.Empty;

    /// <summary>Logins picked in the reuse cleanup to keep their password.</summary>
    public IReadOnlySet<(string AccountId, string Id)> ReuseKeepers => _reuseKeepers;

    /// <summary>Logins given a new password from the cleanup, whose site may still have the old one.</summary>
    public IReadOnlyList<(string AccountId, string Id)> ReuseFollowUps => _reuseFollowUps;

    public event Action? WatchtowerChanged;

    /// <summary>
    /// Asks Have I Been Pwned about the passwords of the open vaults. Only the start of each password's hash is sent.
    /// </summary>
    public async Task CheckBreachesAsync()
    {
        if (_services.Web is not { } web || _breachCheck is not null) return;

        string[] passwords =
        [
            .. _sources.SelectMany(source => source.Items)
                .Where(item => item is { Kind: ItemKind.Login, IsDeleted: false, Password.Length: > 0 })
                .Select(item => item.Password!),
        ];

        using var check = new CancellationTokenSource();
        _breachCheck = check;
        BreachCheckFailed = false;
        WatchtowerTouched();
        try
        {
            var counts = await PwnedPasswords.CheckAsync(passwords, web, check.Token);
            // A lock meanwhile: the answers are about a vault that is closed.
            if (_breachCheck != check) return;
            Breaches = counts;
            BreachesCheckedAt = _services.Time.GetUtcNow();
        }
        catch (ApiException)
        {
            if (_breachCheck == check) BreachCheckFailed = true;
        }
        catch (OperationCanceledException) when (check.IsCancellationRequested)
        {
        }
        finally
        {
            if (_breachCheck == check)
            {
                _breachCheck = null;
                WatchtowerTouched();
            }
        }
    }

    /// <summary>The 2FA list, downloaded at most once a week. Nothing about the vault is sent.</summary>
    public async Task LoadTwoFactorSitesAsync()
    {
        if (_services.TwoFactor is not { } directory) return;
        var sites = await directory.LoadAsync();
        if (sites.Count == 0 && TwoFactorSites.Count == 0) return;
        TwoFactorSites = sites;
        WatchtowerTouched();
    }

    public void KeepReused(VaultItem item, IReadOnlyList<VaultItem> group)
    {
        foreach (var other in group) _reuseKeepers.Remove((other.AccountId, other.Id));
        _reuseKeepers.Add((item.AccountId, item.Id));
        WatchtowerTouched();
    }

    public void AddReuseFollowUp(VaultItem item)
    {
        if (_reuseFollowUps.Contains((item.AccountId, item.Id))) return;
        _reuseFollowUps.Add((item.AccountId, item.Id));
        WatchtowerTouched();
    }

    public void FinishReuseFollowUp(VaultItem item)
    {
        if (_reuseFollowUps.Remove((item.AccountId, item.Id))) WatchtowerTouched();
    }

    void ClearWatchtower()
    {
        _breachCheck?.Cancel();
        _breachCheck = null;
        Breaches = null;
        BreachesCheckedAt = null;
        BreachCheckFailed = false;
        _reuseKeepers.Clear();
        _reuseFollowUps.Clear();
        WatchtowerTouched();
    }

    void WatchtowerTouched()
    {
        WatchtowerChanged?.Invoke();
        Touch();
    }
}
