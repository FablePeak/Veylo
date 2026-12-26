using AwAUI.Mvvm;
using Veylo.Crypto;
using Veylo.State;
using Veylo.Vault;

namespace Veylo.ViewModels;

public enum TrayTab
{
    Favorites,
    Codes,
    Recent,

    /// <summary>The logins of the page the browser shows. Only there when it has any.</summary>
    Page,
}

/// <summary>The small panel behind the tray icon: a few items to copy from, and a new password.</summary>
public sealed class TrayViewModel : ObservableObject, IDisposable
{
    public const int Limit = 6;

    readonly AppModel _app;

    public TrayViewModel(AppModel app)
    {
        _app = app;
        app.SourcesChanged += Touch;
        app.Locked += Forget;
    }

    public int Revision { get; private set; }

    /// <summary>The panel is done.</summary>
    public event Action? Closed;

    public TrayTab Tab { get; private set; }

    // Kept only while the panel is open.
    Uri? _page;
    bool _chosen;

    /// <summary>The site of the open page, or null when it is not known or has no login.</summary>
    public string? Site => Unlocked && _page is { } page && _app.SiteLogins(page).Any() ? page.Host : null;

    /// <summary>The page the browser shows, once it was read. Its logins come first, unless another list was picked.</summary>
    public void ShowOpenPage(Uri page)
    {
        if (!Unlocked) return;
        _page = page;
        if (!_chosen && Site is not null) Tab = TrayTab.Page;
        Touch();
    }

    public bool Unlocked => _app.Phase is AppPhase.Vault;

    /// <summary>The new password on offer, made when it is first asked for.</summary>
    public string Password => _password ??= _app.Generator.Password.Generate();

    string? _password;

    public IReadOnlyList<VaultItem> Items
    {
        get
        {
            if (!Unlocked) return [];
            if (Tab == TrayTab.Page) return _page is { } page ? [.. _app.SiteLogins(page).Take(Limit)] : [];
            var live = _app.Sources.SelectMany(source => source.Items)
                .Where(item => item.IsSupported && !item.IsDeleted && !item.IsArchived);
            if (Tab == TrayTab.Recent)
            {
                var byId = live.GroupBy(i => i.Id).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
                return [.. _app.RecentItems.Select(id => byId.GetValueOrDefault(id)).OfType<VaultItem>().Take(Limit)];
            }

            var names = StringComparer.Create(_app.Text.Culture, ignoreCase: true);
            return
            [
                .. live.Where(i => Tab == TrayTab.Codes ? i.Totp is not null : i.Favorite)
                    .OrderBy(i => i.Name, names).Take(Limit),
            ];
        }
    }

    /// <summary>The current code of an item and the seconds it stays valid.</summary>
    public (string Shown, int Seconds)? Code(VaultItem item)
    {
        if (item.Totp is not { } totp) return null;
        var now = _app.Services.Time.GetUtcNow();
        return (totp.DisplayCode(now), totp.SecondsRemaining(now));
    }

    public void Show(TrayTab tab)
    {
        _chosen = true;
        Tab = tab;
        Touch();
    }

    public void CopyUsername(VaultItem item)
    {
        if (item.Username is { Length: > 0 } username) Copy(item, () => username);
    }

    public void CopyPassword(VaultItem item)
    {
        if (item.Password is { Length: > 0 } password) Copy(item, () => password);
    }

    public void CopyCode(VaultItem item)
    {
        if (item.Totp is { } totp) Copy(item, () => totp.Code(_app.Services.Time.GetUtcNow()));
    }

    public void Regenerate()
    {
        _password = null;
        Touch();
    }

    public void CopyNewPassword()
    {
        _ = _app.CopyAsync(Password);
        Close();
    }

    public void OpenMainWindow()
    {
        _app.ShowMainWindow();
        Close();
    }

    public void LockAll()
    {
        _ = _app.LockAsync();
        Close();
    }

    public void Close()
    {
        Forget();
        Closed?.Invoke();
    }

    void Copy(VaultItem item, Func<string> value)
    {
        _app.UseItem(item, () => _ = _app.CopyAsync(value()));
        Close();
    }

    void Forget()
    {
        _password = null;
        _page = null;
        if (Tab == TrayTab.Page) Tab = TrayTab.Favorites;
        Touch();
    }

    /// <summary>Draws again, as for the next second of the codes.</summary>
    public void Touch()
    {
        Revision++;
        RaisePropertyChanged(nameof(Revision));
    }

    public void Dispose()
    {
        _app.SourcesChanged -= Touch;
        _app.Locked -= Forget;
    }
}
