using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Veylo.Bridge;

/// <summary>Which program is at the other end of a pipe, and which one started this one.</summary>
[SupportedOSPlatform("windows")]
public static unsafe partial class PeerProcess
{
    const uint QueryLimitedInformation = 0x1000;
    const uint SnapshotProcesses = 0x2;

    public static int? ClientOf(SafePipeHandle pipe) => GetNamedPipeClientProcessId(pipe, out var id) ? (int)id : null;

    public static int? ServerOf(SafePipeHandle pipe) => GetNamedPipeServerProcessId(pipe, out var id) ? (int)id : null;

    /// <summary>The program file of a running process, or null when Windows does not say.</summary>
    public static string? PathOf(int processId)
    {
        using var process = OpenProcess(QueryLimitedInformation, false, (uint)processId);
        if (process.IsInvalid) return null;

        const int Capacity = 32768;
        var buffer = new char[Capacity];
        var length = (uint)Capacity;
        fixed (char* first = buffer)
        {
            return QueryFullProcessImageName(process, 0, first, ref length) ? new string(first, 0, (int)length) : null;
        }
    }

    /// <summary>Whether two paths name the same program file.</summary>
    public static bool IsSameFile(string? path, string expected) =>
        path is not null && string.Equals(Path.GetFullPath(path), Path.GetFullPath(expected), StringComparison.OrdinalIgnoreCase);

    public static int? ParentOf(int processId)
    {
        using var snapshot = CreateToolhelp32Snapshot(SnapshotProcesses, 0);
        if (snapshot.IsInvalid) return null;

        var entry = new ProcessEntry { Size = (uint)sizeof(ProcessEntry) };
        for (var more = Process32First(snapshot, &entry); more; more = Process32Next(snapshot, &entry))
        {
            if (entry.ProcessId == (uint)processId) return (int)entry.ParentProcessId;
        }

        return null;
    }

    /// <summary>
    /// The program that started this one, such as the browser that started the host. A browser may do that through
    /// <c>cmd.exe</c>, which is passed over.
    /// </summary>
    public static string? StartedBy(int processId)
    {
        var current = processId;
        for (var step = 0; step < 4; step++)
        {
            if (ParentOf(current) is not { } parent || parent == 0 || PathOf(parent) is not { } path) return null;
            if (!Path.GetFileName(path).Equals("cmd.exe", StringComparison.OrdinalIgnoreCase)) return path;
            current = parent;
        }

        return null;
    }

    /// <summary>
    /// Lets another process bring its window to the front. Windows allows that to a program the one in front started,
    /// as a browser starts the host.
    /// </summary>
    public static void AllowForeground(int processId) => AllowSetForegroundWindow((uint)processId);

    [StructLayout(LayoutKind.Sequential)]
    struct ProcessEntry
    {
        public uint Size;
        public uint Usage;
        public uint ProcessId;
        public nint DefaultHeapId;
        public uint ModuleId;
        public uint Threads;
        public uint ParentProcessId;
        public int BasePriority;
        public uint Flags;
        public fixed char ExeFile[260];
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint processId);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint processId);

    [LibraryImport("kernel32.dll")]
    private static partial SafeProcessHandle OpenProcess(
        uint access, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint processId);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, char* name, ref uint size);

    [LibraryImport("kernel32.dll")]
    private static partial SafeFileHandle CreateToolhelp32Snapshot(uint flags, uint processId);

    [LibraryImport("kernel32.dll", EntryPoint = "Process32FirstW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool Process32First(SafeFileHandle snapshot, ProcessEntry* entry);

    [LibraryImport("kernel32.dll", EntryPoint = "Process32NextW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool Process32Next(SafeFileHandle snapshot, ProcessEntry* entry);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllowSetForegroundWindow(uint processId);
}
