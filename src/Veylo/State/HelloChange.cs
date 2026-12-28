namespace Veylo.State;

/// <summary>How turning Windows Hello on or off for an account ended.</summary>
public enum HelloChange
{
    Done,
    WrongPassword,
    /// <summary>This Windows user has no Windows Hello yet.</summary>
    NotSetUp,
    /// <summary>Refused at the prompt of Windows, or locked meanwhile.</summary>
    Cancelled,
    Failed,
}
