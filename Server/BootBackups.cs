#nullable enable
namespace StorybookFarm.Server;

// A dated copy of the committed save, taken each time the server boots with a save that parses.
// The `.bak` generation only covers the save before last; these cover "the whole session went
// wrong" and a migration gone bad, because the copy from before the migration stays on disk.
// Only the newest few are kept, and a copy identical to the newest is skipped so repeated
// restarts never push the older, different ones out.
public static class BootBackups
{
    public const int Keep = 5;

    public static string Folder(string savePath) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(savePath))!, "Backups");

    // Newest first. Names carry a sortable UTC stamp and a two digit counter.
    public static List<string> List(string savePath)
    {
        var folder = Folder(savePath);
        if (!Directory.Exists(folder)) return new List<string>();
        var stem = Path.GetFileNameWithoutExtension(savePath) + "-boot-";
        return Directory.GetFiles(folder, stem + "*.json")
            .OrderByDescending(path => path, StringComparer.Ordinal).ToList();
    }

    public static string? Rotate(string savePath, int keep = Keep)
    {
        try
        {
            var folder = Folder(savePath);
            Directory.CreateDirectory(folder);
            var bytes = File.ReadAllBytes(savePath);
            var existing = List(savePath);
            if (existing.Count > 0 && File.ReadAllBytes(existing[0]).AsSpan().SequenceEqual(bytes)) return null;
            var stem = Path.GetFileNameWithoutExtension(savePath) + "-boot-" +
                       DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff");
            string target;
            var n = 0;
            do { target = Path.Combine(folder, stem + "-" + n++.ToString("D2") + ".json"); }
            while (File.Exists(target));
            var temporary = target + ".tmp";
            File.WriteAllBytes(temporary, bytes);
            File.Move(temporary, target);
            foreach (var old in List(savePath).Skip(keep))
                File.Delete(old);
            return target;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }
}
