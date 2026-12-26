namespace Veylo.Vault;

/// <summary>Writes a file so that it holds either the old content or the new one, never half of it.</summary>
internal static class AtomicFile
{
    public static void Write(string path, byte[] data) => Write(path, stream => stream.Write(data));

    public static void Write(string path, Action<Stream> write)
    {
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                write(stream);
                stream.Flush(flushToDisk: true);
            }

            if (File.Exists(path))
            {
                File.Replace(temporary, path, destinationBackupFileName: null);
            }
            else
            {
                File.Move(temporary, path);
            }
        }
        finally
        {
            File.Delete(temporary); // Nothing to delete after a successful move.
        }
    }
}
