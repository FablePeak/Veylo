using System.Diagnostics;
using System.Globalization;
using Veylo.Bridge;
using Veylo.State;

namespace Veylo.Desktop;

/// <summary>The program's own file, which an update replaces while it runs.</summary>
sealed class RunningProgram(string path, Action close) : IProgram
{
    const string AfterUpdate = "--after-update";

    static readonly TimeSpan LongestClose = TimeSpan.FromSeconds(30);

    public void Replace(byte[] contents) => ProgramFiles.Replace(path, contents);

    public void Restart()
    {
        var start = new ProcessStartInfo(path) { UseShellExecute = false };
        start.ArgumentList.Add(AfterUpdate);
        start.ArgumentList.Add(System.Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        try
        {
            Process.Start(start)?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Windows or a virus scanner did not start it. The new version is in place for the next start.
        }

        close();
    }

    /// <summary>In the first start after an update: waits for the old version to close, then removes its file.</summary>
    public static void WaitForOld(string[] args)
    {
        if (args is not [AfterUpdate, var id] || !int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var old)) return;
        try
        {
            using var process = Process.GetProcessById(old);
            process.WaitForExit(LongestClose);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // It has closed already.
        }

        if (System.Environment.ProcessPath is not { } path) return;
        ProgramFiles.RemoveOld(path);
        if (OperatingSystem.IsWindows()) Installed.NoteVersion(path);
    }
}
