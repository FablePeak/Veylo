using System.Globalization;
using Veylo.Icons;
using Veylo.Services;
using Veylo.Sessions;
using Veylo.Vault;

namespace Veylo.State;

/// <summary>What the app needs from outside. The demo has no <see cref="Sessions"/>: no network and no disk.</summary>
public sealed class AppServices
{
    public TimeProvider Time { get; init; } = TimeProvider.System;

    public SessionServices? Sessions { get; init; }

    public SettingsStore? Settings { get; init; }

    public ISsoBrowser? Sso { get; init; }

    public IconStore? Icons { get; set; }

    public CultureInfo SystemCulture { get; init; } = CultureInfo.CurrentUICulture;

    /// <summary>The vaults the demo starts with.</summary>
    public IReadOnlyList<IVaultSource> DemoSources { get; init; } = [];
}
