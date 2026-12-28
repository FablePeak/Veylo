using System.ComponentModel;
using System.Diagnostics;
using Veylo.Services;

namespace Veylo.Desktop;

/// <summary>Starts the OpenSSH client of Windows, or the one on the path, in a console window of its own.</summary>
sealed class SshLauncher : ISshLauncher
{
    public bool Start(IReadOnlyList<string> arguments)
    {
        if (Find() is not { } program) return false;
        var start = StartInfo(program, arguments);
        try
        {
            using var process = Process.Start(start);
            return process is not null;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }

    static ProcessStartInfo StartInfo(string program, IReadOnlyList<string> arguments)
    {
        if (OperatingSystem.IsWindows() && SshCommand.KeepingErrors(program, arguments) is { } line)
        {
            var shell = Path.Combine(
                System.Environment.GetFolderPath(System.Environment.SpecialFolder.System), "cmd.exe");
            return new ProcessStartInfo(shell, line) { UseShellExecute = false };
        }

        var start = new ProcessStartInfo(program) { UseShellExecute = false };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        return start;
    }

    // A full path, so that a program of this name beside Veylo or in the working folder is never run instead.
    static string? Find()
    {
        var system = Path.Combine(
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.System), "OpenSSH", "ssh.exe");
        if (File.Exists(system)) return system;

        var name = OperatingSystem.IsWindows() ? "ssh.exe" : "ssh";
        return (System.Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(Path.IsPathFullyQualified)
            .Select(folder => Path.Combine(folder, name))
            .FirstOrDefault(File.Exists);
    }
}
