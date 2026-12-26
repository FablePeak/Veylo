namespace Veylo.State;

/// <summary>Which screen the app is on.</summary>
public closed record AppPhase
{
    private AppPhase()
    {
    }

    public sealed record Login : AppPhase;

    /// <summary>The server asked for a two-step code. <see cref="Providers"/> are its provider numbers.</summary>
    public sealed record TwoFactor(IReadOnlyList<string> Providers) : AppPhase;

    /// <summary>The server emailed a code because it does not know this device.</summary>
    public sealed record DeviceVerification : AppPhase;

    /// <summary>Single sign-on succeeded; the master password still has to decrypt the vault.</summary>
    public sealed record SsoPassword(string Email) : AppPhase;

    public sealed record Locked : AppPhase;

    public sealed record Vault : AppPhase;
}
