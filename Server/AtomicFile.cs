#nullable enable
using System.Text;

namespace StorybookFarm.Server;

// One place for the atomic swap every state file uses. Windows can transiently refuse to replace
// a destination that another handle (a search indexer, a virus scanner, a backup agent) holds
// open without delete sharing. The temporary file already holds the complete new state, so the
// swap is safe to repeat; doing the retry here means no writer can reintroduce the raw
// File.Replace call that once surfaced as a random 503 to a player.
public static class AtomicFile
{
    // Four attempts with a 20/40/60 ms backoff: long enough to outlast a scanner's handle, short
    // enough that a genuinely broken volume still fails a save in well under a quarter second.
    public const int Attempts = 4;

    // Swaps a fully written temporary file into place. The caller keeps ownership of the
    // temporary file (and its cleanup) when every attempt fails. With a backupPath the file being
    // replaced becomes that backup as part of the same operation, so keeping one previous
    // generation costs no extra copy and no second durable write.
    public static void Replace(string temporaryPath, string destinationPath, int attempts = Attempts,
        string? backupPath = null)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                if (File.Exists(destinationPath)) File.Replace(temporaryPath, destinationPath, backupPath);
                else File.Move(temporaryPath, destinationPath);
                return;
            }
            catch (IOException) when (attempt + 1 < attempts && File.Exists(temporaryPath))
            {
                Thread.Sleep(20 * (attempt + 1));
            }
        }
    }

    // Writes one blob through a temporary file and swaps it in, for state files that are produced
    // whole rather than streamed (the command journal, for example). A reader either sees the old
    // complete file or the new complete file, never a truncated one.
    public static void WriteAllText(string path, string contents, int attempts = Attempts)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        var temporary = path + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write,
                       FileShare.None, 4096, FileOptions.WriteThrough))
            using (var writer = new StreamWriter(file, new UTF8Encoding(false)))
            {
                writer.Write(contents);
                writer.Flush();
                file.Flush(flushToDisk: true);
            }
            Replace(temporary, path, attempts);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                // A stale temporary file is never read as committed state.
                try { File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
