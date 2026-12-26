using Veylo.Vault;

namespace Veylo.State;

/// <summary>What the search and the palette keep between launches, and the settings of the tray and the shortcuts.</summary>
public sealed partial class AppModel
{
    public const int RecentLimit = 12;

    /// <summary>The filters or the vault changed.</summary>
    public event Action? FiltersChanged;

    public SearchFilters Filters => _settings.Filters;

    /// <summary>"personal", an organization's id, or null for every vault.</summary>
    public string? SearchVault => _settings.SearchVault;

    public void SetFilters(SearchFilters filters, string? vault)
    {
        if (filters == _settings.Filters && vault == _settings.SearchVault) return;
        Change(_settings with { Filters = filters, SearchVault = vault });
        FiltersChanged?.Invoke();
    }

    /// <summary>The ids of the items used last from the palette, newest first.</summary>
    public IReadOnlyList<string> RecentItems => _settings.RecentItems;

    public void NoteUsed(string itemId) => Change(_settings with
    {
        RecentItems = [itemId, .. _settings.RecentItems.Where(id => id != itemId).Take(RecentLimit - 1)],
    });

    public bool MatchOpenPage => _settings.MatchOpenPage;

    public void SetMatchOpenPage(bool match) => Change(_settings with { MatchOpenPage = match });

    /// <summary>The logins of a web page, by each account's own rules for equivalent domains.</summary>
    public IEnumerable<VaultItem> SiteLogins(Uri page) => Sources.SelectMany(source =>
    {
        var matches = source.Equivalents.Matcher(page.Host, page);
        return source.Items.Where(item => item.Kind == ItemKind.Login && item.IsSupported && !item.IsDeleted
            && !item.IsArchived && matches(item));
    });

    public bool KeepInTray => _settings.KeepInTray;

    public void SetKeepInTray(bool keep) => Change(_settings with { KeepInTray = keep });

    public string HotKey(HotKeyAction action) => action switch
    {
        HotKeyAction.Palette => _settings.PaletteHotKey,
        HotKeyAction.Show => _settings.ShowHotKey,
        HotKeyAction.Generate => _settings.GenerateHotKey,
        _ => _settings.LockHotKey,
    };

    public void SetHotKey(HotKeyAction action, string keys) => Change(action switch
    {
        HotKeyAction.Palette => _settings with { PaletteHotKey = keys },
        HotKeyAction.Show => _settings with { ShowHotKey = keys },
        HotKeyAction.Generate => _settings with { GenerateHotKey = keys },
        _ => _settings with { LockHotKey = keys },
    });

    /// <summary>The shortcuts Windows would not register: another program has them.</summary>
    public IReadOnlySet<HotKeyAction> FailedHotKeys { get; private set; } = new HashSet<HotKeyAction>();

    public void ReportHotKeys(IReadOnlySet<HotKeyAction> failed)
    {
        if (FailedHotKeys.SetEquals(failed)) return;
        FailedHotKeys = failed;
        Touch();
    }
}

/// <summary>What a system-wide shortcut does.</summary>
public enum HotKeyAction
{
    Palette,
    Show,
    Generate,
    Lock,
}
