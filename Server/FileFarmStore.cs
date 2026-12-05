#nullable enable
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StorybookFarm.Server;

public sealed class FileFarmStore : IFarmStore, IDisposable
{
    private const long MaxSaveBytes = 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = true
    };
    private readonly string savePath;
    private readonly FileStream ownership;
    private readonly ServerDiagnostics? diagnostics;
    private readonly object gate = new();
    // True only while savePath is known to hold a complete, validated generation. After a load
    // that had to fall back to the backup, the main file still holds the corrupt bytes, so the
    // next save must commit without copying them over the one good copy.
    private bool diskStateTrusted;
    private bool disposed;

    // One previous generation, rotated on every successful save. The value is a recovery aid, not
    // state: nothing ever loads it unless the committed file refuses to parse.
    private string BackupPath => savePath + ".bak";

    public FileFarmStore(string savePath, ServerDiagnostics? diagnostics = null)
    {
        this.savePath = Path.GetFullPath(savePath);
        this.diagnostics = diagnostics;
        Directory.CreateDirectory(Path.GetDirectoryName(this.savePath)!);
        try
        {
            // Keep the lock file itself in place: deleting it creates an inode race on Unix.
            ownership = new FileStream(this.savePath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException error)
        {
            throw new IOException("Cannot acquire exclusive farm save ownership. Another server may be running.", error);
        }
    }

    public FarmData? Load()
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            FarmData? data;
            try
            {
                data = Read(savePath);
            }
            catch (FileNotFoundException)
            {
                diskStateTrusted = false;
                return null;
            }
            catch (InvalidDataException)
            {
                // The committed file is unreadable. Try the one previous generation instead of
                // refusing to start; the corrupt file is left untouched for inspection.
                if (!TryReadBackup(out data)) throw;
                diskStateTrusted = false;
                return data;
            }
            diskStateTrusted = true;
            // A save that parses is worth a dated copy before this boot touches it (or migrates
            // it), so a bad update or a bad session can be rolled back by hand.
            BootBackups.Rotate(savePath);
            return data;
        }
    }

    private bool TryReadBackup(out FarmData? data)
    {
        data = null;
        // The previous generation first, then the dated boot copies, newest to oldest.
        foreach (var path in new[] { BackupPath }.Concat(BootBackups.List(savePath)))
        {
            try
            {
                data = Read(path);
                return true;
            }
            catch (FileNotFoundException) { }
            catch (InvalidDataException) { }
        }
        return false;
    }

    private static FarmData? Read(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (file.Length > MaxSaveBytes) throw new InvalidDataException("Farm save exceeds the supported size.");
            var data = JsonSerializer.Deserialize<FarmData>(file, Json);
            Validate(data);
            return data;
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("Farm save is corrupt or incomplete. Refusing to reset it.", error);
        }
    }

    public void Save(FarmData data)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            Validate(data);
            var started = Stopwatch.GetTimestamp();
            var temporaryPath = savePath + ".tmp";
            var temporaryCreated = false;
            try
            {
                using (var file = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write,
                           FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    temporaryCreated = true;
                    JsonSerializer.Serialize(file, data, Json);
                    file.Flush(flushToDisk: true);
                }
                // One atomic replace both commits the new generation and rotates the one it
                // replaces into the backup, so a save costs a single durable write. After a
                // recovery load the main file holds the corrupt bytes and the existing backup is
                // the only good copy, so that generation is dropped instead of promoted.
                // The bounded retry lives in AtomicFile so every state file shares one rule.
                AtomicFile.Replace(temporaryPath, savePath,
                    backupPath: diskStateTrusted ? BackupPath : null);
                diskStateTrusted = true;
            }
            finally
            {
                // Measured through the failure path too: a slow disk that rejects a write is the
                // cost the next player waiting on the world lock actually pays.
                diagnostics?.ObserveSave(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                if (temporaryCreated && File.Exists(temporaryPath))
                {
                    try { File.Delete(temporaryPath); }
                    catch (IOException) { /* A stale temp file is never loaded as committed state. */ }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }
    }

    // A new farm never deletes the old one: the committed file is copied into `Archive/` beside
    // the save first, so the next Save can rotate it into `.bak` without it being the last copy.
    public string? Archive(string stamp)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (!File.Exists(savePath)) return null;
            var folder = Path.Combine(Path.GetDirectoryName(savePath)!, "Archive");
            Directory.CreateDirectory(folder);
            var name = Path.GetFileNameWithoutExtension(savePath) + "-" + stamp;
            var target = Path.Combine(folder, name + ".json");
            for (var n = 2; File.Exists(target); n++) target = Path.Combine(folder, name + "-" + n + ".json");
            File.Copy(savePath, target, overwrite: false);
            return target;
        }
    }

    private static void Validate(FarmData? data)
    {
        if (data is null || data.Version < 1 || data.Version > FarmData.CurrentVersion)
            throw new InvalidDataException("Unsupported or missing farm save version. Refusing to reset it.");
        if (data.Revision < 0 || data.Coins < 0 || data.Seeds < 0 || data.Harvest < 0 ||
            data.Plots is null || (data.Version < 4 && data.Plots.Length != FarmRules.BasePlotCount) ||
            (data.Version >= 4 && !FarmRules.ValidPlotLayout(data.Plots)))
            throw new InvalidDataException("Farm save has invalid economy or layout.");
        if (data.Version >= 8 && !FarmUpgrades.ValidState(data))
            throw new InvalidDataException("Farm save has invalid upgrades or decorations.");
        for (var i = 0; i < data.Plots.Length; i++)
        {
            var plot = data.Plots[i];
            if (plot is null || (data.Version < 4 && plot.Id != i) || plot.Id < 0 ||
                plot.Stage is not ("empty" or "planted" or "watered") ||
                (plot.Stage == "watered" ? plot.ReadyAtUnixMs <= 0 : plot.ReadyAtUnixMs != 0))
                throw new InvalidDataException("Farm save has an invalid plot or growth timestamp.");
        }
        if (data.Version >= 2)
        {
            // The arrays have to be there and name things this valley knows, but not match the
            // catalogue's length: new gathering spots and beasts are added by content, and
            // `Normalize` fills in the ones a save made before them could not know about. A save
            // from last week must survive the valley growing, which is the whole point of
            // additive content.
            if (data.Nodes is null || data.Enemies is null || data.Profiles is null)
                throw new InvalidDataException("Farm save is missing its world state.");
            if (data.Nodes.Any(node => GameWorld.Nodes.All(def => def.Id != node.Id)))
                throw new InvalidDataException("Farm save has an unknown gathering node.");
            if (data.Enemies.Any(enemy => GameWorld.Enemies.All(def => def.Id != enemy.Id) || enemy.Health < 0))
                throw new InvalidDataException("Farm save has an unknown or invalid enemy.");
            if (data.Profiles.Values.Any(profile => profile is null || profile.Health is < 0 or > 100 ||
                    (profile.Quests is not null && profile.Quests.Values.Any(progress =>
                        progress is null || progress.Status is not ("active" or "completed") ||
                        progress.Counts is null || progress.Counts.Values.Any(count => count < 0)))))
                throw new InvalidDataException("Farm save has an invalid player profile.");
        }
        if (data.Version >= 6)
        {
            // Length is deliberately not checked against the catalogue, for the same reason the
            // node and enemy arrays are not: new animals arrive with content, and `Normalize`
            // fills them in by id. A save written before the hens existed must still load.
            if (data.Wildlife is null ||
                data.Wildlife.Any(animal => animal is null || WildlifeCatalog.Find(animal.Id) is null ||
                    animal.ReadyAtUnixMs < 0))
                throw new InvalidDataException("Farm save has unknown or invalid wildlife.");
        }
        if (data.Version >= 7)
        {
            if (data.HarvestPoints < 0 || data.HarvestPoints > (long)data.Harvest * FarmRules.MaxRichness)
                throw new InvalidDataException("Farm save has an impossible produce quality.");
            if (data.Plots.Any(plot => plot.Richness is < 0 or > FarmRules.MaxRichness || plot.RichnessAtUnixMs < 0))
                throw new InvalidDataException("Farm save has invalid soil.");
        }
        if (data.Version >= 3)
        {
            if (data.Containers is null)
                throw new InvalidDataException("Farm save is missing its container state.");
            foreach (var pair in data.Containers)
            {
                var container = pair.Value;
                if (container is null || container.Id != pair.Key || pair.Key.Length is 0 or > 64)
                    throw new InvalidDataException("Farm save has an invalid container.");
                if (!float.IsFinite(container.CapacityKg) || container.CapacityKg <= 0 || container.CapacityKg > 10_000)
                    throw new InvalidDataException("Farm save has an invalid container capacity.");
                if (container.Coins < 0 || container.Items is null ||
                    container.Items.Any(item => item.Value < 0 || string.IsNullOrEmpty(item.Key)))
                    throw new InvalidDataException("Farm save has invalid container contents.");
            }
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            ownership.Dispose();
        }
    }
}
