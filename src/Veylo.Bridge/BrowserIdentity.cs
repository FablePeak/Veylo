namespace Veylo.Bridge;

/// <summary>
/// The name an approval prompt gives a browser, and the key that remembers the approval. The key is the browser's
/// program file, so one browser's approval does not cover another.
/// </summary>
public static class BrowserIdentity
{
    const int LongestPath = 1024;

    /// <summary>A usable program path, or null when there is none.</summary>
    public static string? Normalized(string? path)
    {
        var trimmed = path?.Trim();
        return trimmed is { Length: > 0 and < LongestPath } ? trimmed : null;
    }

    public static string GrantKey(string? path) => "browser:" + (Normalized(path)?.ToLowerInvariant() ?? "unknown");

    /// <summary>The title of a browser known by its program's file name.</summary>
    public static string? KnownTitle(string? path) => FileName(path)?.ToLowerInvariant() switch
    {
        "chrome.exe" => "Google Chrome",
        "chromium.exe" => "Chromium",
        "msedge.exe" => "Microsoft Edge",
        "firefox.exe" => "Firefox",
        "brave.exe" => "Brave",
        "vivaldi.exe" => "Vivaldi",
        _ => null,
    };

    /// <param name="productName">What the program file says it is.</param>
    /// <returns>Null when nothing names it.</returns>
    public static string? DisplayName(string? path, Func<string, string?> productName)
    {
        if (Normalized(path) is not { } program) return null;
        // What the file says comes first: Chromium builds are also called chrome.exe.
        var named = productName(program)?.Trim();
        return !string.IsNullOrEmpty(named) ? named : KnownTitle(program) ?? FileName(program);
    }

    static string? FileName(string? path) => Normalized(path) is { } program ? Path.GetFileName(program) : null;
}
