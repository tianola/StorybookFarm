using System.Text.Json;
using System.Text.Json.Nodes;
using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

public sealed class SaveMigrationTests
{
    private static readonly JsonSerializerOptions Camel = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    [Fact]
    public void Every_older_save_version_has_a_migration_step()
    {
        for (var version = 1; version < FarmData.CurrentVersion; version++)
            Assert.Contains(version, SaveMigrations.CoveredVersions);
    }

    [Fact]
    public void A_version_6_save_is_walked_forward_to_the_current_schema()
    {
        var old = new FarmData { Version = 6, Harvest = 4 };
        var migrated = old.Normalize(1_800_000_000_000);
        Assert.Equal(FarmData.CurrentVersion, migrated.Version);
        Assert.Equal(4 * FarmRules.StartingRichness, migrated.HarvestPoints);
        Assert.All(migrated.Plots, plot => Assert.Equal(FarmRules.StartingRichness, plot.Richness));
    }

    [Fact]
    public void A_current_save_passes_through_migration_unchanged()
    {
        var current = new FarmData { Harvest = 3, HarvestPoints = 9 };
        Assert.Equal(9, current.Normalize(1).HarvestPoints);
    }

    [Fact]
    public void Booting_a_migrated_save_keeps_the_pre_migration_copy_and_commits_the_new_version()
    {
        using var temp = new TempSave();
        File.WriteAllText(temp.SavePath, JsonSerializer.Serialize(new FarmData { Version = 6, Coins = 55 }, Camel));
        using (var store = new FileFarmStore(temp.SavePath))
            _ = new FarmService(new FakeClock(), store);
        var committed = JsonNode.Parse(File.ReadAllText(temp.SavePath))!;
        Assert.Equal(FarmData.CurrentVersion, (int)committed["version"]!);
        var copies = BootBackups.List(temp.SavePath);
        Assert.Single(copies);
        Assert.Equal(6, (int)JsonNode.Parse(File.ReadAllText(copies[0]))!["version"]!);
    }

    [Fact]
    public void Boot_backups_are_pruned_and_identical_boots_add_nothing()
    {
        using var temp = new TempSave();
        for (var boot = 1; boot <= BootBackups.Keep + 3; boot++)
        {
            using var store = new FileFarmStore(temp.SavePath);
            store.Load();
            store.Save(new FarmData { Coins = boot, Revision = boot });
        }
        using (var store = new FileFarmStore(temp.SavePath)) store.Load();
        using (var store = new FileFarmStore(temp.SavePath)) store.Load();
        var copies = BootBackups.List(temp.SavePath);
        Assert.Equal(BootBackups.Keep, copies.Count);
        using var newest = new FileFarmStore(copies[0]);
        Assert.Equal(BootBackups.Keep + 3, newest.Load()!.Coins);
    }

    [Fact]
    public void A_corrupt_save_and_corrupt_backup_recover_from_the_boot_copy()
    {
        using var temp = new TempSave();
        using (var store = new FileFarmStore(temp.SavePath)) store.Save(new FarmData { Coins = 5, Revision = 1 });
        using (var store = new FileFarmStore(temp.SavePath))
        {
            Assert.Equal(5, store.Load()!.Coins);
            store.Save(new FarmData { Coins = 6, Revision = 2 });
            store.Save(new FarmData { Coins = 7, Revision = 3 });
        }
        File.WriteAllText(temp.SavePath, "{");
        File.WriteAllText(temp.SavePath + ".bak", "{");
        using var recovered = new FileFarmStore(temp.SavePath);
        var farm = new FarmService(new FakeClock(), recovered);
        Assert.Equal(5, TestWorld.Good(farm.Join(new JoinRequest { name = "Iris" })).farm.coins);
    }

    [Fact]
    public void A_corrupt_save_with_no_good_copy_still_refuses_to_reset()
    {
        using var temp = new TempSave();
        File.WriteAllText(temp.SavePath, "{");
        using var store = new FileFarmStore(temp.SavePath);
        Assert.Throws<InvalidDataException>(() => store.Load());
        Assert.Equal("{", File.ReadAllText(temp.SavePath));
    }
}
