namespace Veylo.Services;

/// <summary>
/// The mark that browsers set on files from the internet. Windows then warns before such a file runs, and Office opens
/// it in Protected View.
/// </summary>
static class DownloadMark
{
    public static async Task SetAsync(string path)
    {
        // The save window can also give a place that is no file on disk.
        if (!OperatingSystem.IsWindows() || !File.Exists(path)) return;
        try
        {
            await File.WriteAllTextAsync(path + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A file system without streams, such as FAT on a memory stick. The file itself is written.
        }
    }
}
