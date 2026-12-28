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

            try
            {
                // A rename over the old file. It takes a tenth of the time of File.Replace, which the window waits for.
                File.Move(temporary, path, overwrite: true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException && File.Exists(path))
            {
                // Windows refuses that while another program, such as a virus scanner, has the old file open.
                Replace(temporary, path, File.Replace, Thread.Sleep);
            }
        }
        finally
        {
            File.Delete(temporary); // Nothing to delete after a successful move.
        }
    }

    // Windows ERROR_UNABLE_TO_REMOVE_REPLACED leaves both names intact. Retry only the
    // rename, keeping the flushed file and never replaying the caller's write.
    internal static void Replace(string temporary, string path, Action<string, string, string?> replace, Action<int> delay)
    {
        const int unableToRemoveReplaced = unchecked((int)0x80070497);
        ReadOnlySpan<int> delaysInMilliseconds = [2, 8, 32];
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                replace(temporary, path, null);
                return;
            }
            catch (IOException error) when (error.HResult == unableToRemoveReplaced && attempt < delaysInMilliseconds.Length)
            {
                delay(delaysInMilliseconds[attempt]);
            }
        }
    }
}
