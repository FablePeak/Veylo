namespace Veylo.Bridge;

/// <summary>Replaces a program that may be running: Windows lets its file be renamed, though not overwritten.</summary>
public static class ProgramFiles
{
    const string New = ".new";
    const string Old = ".old";

    /// <summary>Puts the contents at that place. The program that was there stays when anything fails.</summary>
    /// <exception cref="IOException">The file could not be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder does not allow it.</exception>
    public static void Replace(string path, ReadOnlySpan<byte> contents)
    {
        var fresh = path + New;
        try
        {
            File.WriteAllBytes(fresh, contents);
            if (!File.Exists(path))
            {
                File.Move(fresh, path);
                return;
            }

            RemoveOld(path);
            // A copy from before may still run, so the name is a new one each time.
            var old = path + "." + Guid.NewGuid().ToString("N")[..8] + Old;
            File.Move(path, old);
            try
            {
                File.Move(fresh, path);
            }
            catch
            {
                File.Move(old, path);
                throw;
            }

            RemoveOld(path);
        }
        catch
        {
            TryDelete(fresh);
            throw;
        }
    }

    /// <summary>Removes what a replacement left behind; what still runs is left for the next time.</summary>
    public static void RemoveOld(string path)
    {
        try
        {
            foreach (var old in Directory.GetFiles(Path.GetDirectoryName(path)!, Path.GetFileName(path) + ".????????" + Old))
            {
                TryDelete(old);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Nothing is lost: the files are only leftovers.
        }
    }

    internal static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // It is still running.
        }
    }
}
