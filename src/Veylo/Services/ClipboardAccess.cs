using AwAUI.Platform;

namespace Veylo.Services;

/// <summary>The system clipboard, as far as the app uses it. Every copy goes through here.</summary>
public interface IClipboardAccess
{
    /// <summary>Puts the text there, marked so that Windows keeps it out of clipboard history.</summary>
    Task<bool> WriteSecretAsync(string text);

    /// <summary>Null when there is no text, or it cannot be read now.</summary>
    Task<string?> ReadTextAsync();

    /// <returns>False when the clipboard could not be cleared now.</returns>
    Task<bool> ClearAsync();
}

/// <summary>The clipboard of the platform the app runs on.</summary>
public sealed class PlatformClipboardAccess(Clipboard clipboard) : IClipboardAccess
{
    /// <summary>
    /// The format that keeps a text out of clipboard history, cloud clipboard and clipboard monitors. Only its
    /// presence counts.
    /// </summary>
    public const string ExcludeFromHistory = "ExcludeClipboardContentFromMonitorProcessing";

    public async Task<bool> WriteSecretAsync(string text) =>
        await clipboard.SetDataAsync(ExcludeFromHistory, [0], text);

    public async Task<string?> ReadTextAsync() => await clipboard.GetTextAsync();

    public async Task<bool> ClearAsync() => await clipboard.ClearAsync();
}
