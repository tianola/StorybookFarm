using System.Text.Json;
using System.Text.Json.Nodes;
using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

public sealed class TempSave : IDisposable
{
    public string DirectoryPath { get; } = Path.Combine(Path.GetTempPath(), "StorybookFarm.Tests", Guid.NewGuid().ToString("N"));
    public string SavePath => Path.Combine(DirectoryPath, "farm.json");
    public TempSave() => Directory.CreateDirectory(DirectoryPath);
    public void Dispose() => Directory.Delete(DirectoryPath, recursive: true);
}

public sealed class PersistenceTests
{
    [Fact]
    public void Legacy_saves_migrate_fixed_plot_positions_and_receive_legacy_world_seed()
    {
        using var temp = new TempSave();
        var old = new FarmData
        {
            Version = 3,
            Plots = new FarmData().Plots.Select(plot => plot.Id == 1
                ? plot with { Stage = "watered", ReadyAtUnixMs = 1_800_000_001_000 }
                : plot).ToArray()
        };
        var root = JsonNode.Parse(JsonSerializer.Serialize(old, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        }))!;
        foreach (var plot in root["plots"]!.AsArray())
        {
            plot!.AsObject().Remove("x");
            plot.AsObject().Remove("z");
        }
        File.WriteAllText(temp.SavePath, root.ToJsonString());
        using var store = new FileFarmStore(temp.SavePath);
        var farm = new FarmService(new FakeClock(), store);
        var joined = TestWorld.Good(farm.Join(new JoinRequest { name = "Iris" }));
        Assert.Equal(FarmData.CurrentVersion, store.Load()!.Normalize(1).Version);
        Assert.Equal(20261023, joined.farm.world.seed);
        Assert.Equal("watered", joined.farm.plots[1].stage);
        Assert.Equal(0, joined.farm.plots[1].x);
        Assert.Equal(0, joined.farm.plots[1].z);
        Assert.Equal(1_800_000_001_000, joined.farm.plots[1].readyAtUnixMs);
    }

    [Fact]
    public void New_world_seed_is_published_and_persists_after_restart()
    {
        using var temp = new TempSave();
        int seed;
        using (var store = new FileFarmStore(temp.SavePath))
        {
            var farm = new FarmService(new FakeClock(), store);
            var joined = TestWorld.Good(farm.Join(new JoinRequest { name = "Seedling" }));
            seed = joined.farm.world.seed;
            Assert.InRange(seed, 1, int.MaxValue - 1);
        }
        using var reopened = new FileFarmStore(temp.SavePath);
        var restarted = new FarmService(new FakeClock(), reopened);
        var afterRestart = TestWorld.Good(restarted.Join(new JoinRequest { name = "Seedling" }));
        Assert.Equal(seed, afterRestart.farm.world.seed);
    }

    [Fact]
    public void Repeated_saves_replace_the_file_cleanly_and_keep_the_latest_state()
    {
        // A scenario run hit "Unable to remove the file to be replaced" on Windows while another
        // handle briefly held the save; the swap now retries, so a long run of mutations must keep
        // committing and the last write must be the one on disk.
        using var temp = new TempSave();
        using var store = new FileFarmStore(temp.SavePath);
        var seed = new FarmData();
        for (var i = 1; i <= 24; i++) store.Save(seed with { Coins = i, Revision = i });
        var loaded = store.Load()!;
        Assert.Equal(24, loaded.Coins);
        Assert.Equal(24, loaded.Revision);
        Assert.False(File.Exists(temp.SavePath + ".tmp"), "a committed save must not leave a temp file behind.");
    }

    [Fact]
    public void Atomic_reload_advances_growth_offline_without_restoring_sessions()
    {
        using var temp = new TempSave();
        var clock = new FakeClock();
        string oldToken;
        using (var store = new FileFarmStore(temp.SavePath))
        {
            var farm = new FarmService(clock, store, 1);
            oldToken = PrepareWatered(farm, clock);
        }
        Assert.True(File.Exists(temp.SavePath));
        var json = File.ReadAllText(temp.SavePath);
        Assert.DoesNotContain(oldToken, json);
        Assert.DoesNotContain("player", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("token", json, StringComparison.OrdinalIgnoreCase);
        // The name may appear only as a progression record (the newcomer guide saves what Iris
        // learned by planting); nothing about her session is written.
        Assert.All(JsonNode.Parse(json)!.AsObject().Where(pair => pair.Key != "profiles"),
            pair => Assert.DoesNotContain("Iris", pair.Value?.ToJsonString() ?? ""));
        Assert.False(File.Exists(temp.SavePath + ".tmp"));
        clock.Advance(120);
        using var reload = new FileFarmStore(temp.SavePath);
        var restarted = new FarmService(clock, reload, 1);
        Assert.Equal(401, restarted.GetFarm(oldToken).StatusCode);
        var joined = TestWorld.Good(restarted.Join(new JoinRequest { name = "New" }));
        Assert.Single(joined.farm.players);
        Assert.Equal(5, joined.farm.seeds);
        Assert.Equal(30, joined.farm.coins);
        Assert.Equal(2, joined.farm.revision);
        Assert.Equal("ready", joined.farm.plots[1].stage);
        Assert.Equal(-8, joined.farm.players[0].z);
    }

    [Fact]
    public void Default_growth_timer_is_sixty_seconds_before_weather_scaling()
    {
        using var temp = new TempSave();
        using var store = new FileFarmStore(temp.SavePath);
        var clock = new FakeClock();
        var farm = new FarmService(clock, store);
        var token = PrepareWatered(farm, clock);
        var snapshot = TestWorld.Good(farm.GetFarm(token));
        // The 60 s base is the neutral timer; the world opens in spring, whose rains ripen a bed
        // in 48 s. Seasonal scaling itself is covered per season in SeasonTests.
        Assert.Equal(FarmRules.DefaultGrowSeconds, 60);
        Assert.Equal(48_000, snapshot.plots[1].readyAtUnixMs - clock.GetUtcNow().ToUnixTimeMilliseconds());
    }

    [Fact]
    public void Exclusive_save_lock_rejects_second_writer_and_releases_on_dispose()
    {
        using var temp = new TempSave();
        using (var owner = new FileFarmStore(temp.SavePath))
        {
            Assert.Throws<IOException>(() => { using var second = new FileFarmStore(temp.SavePath); });
            owner.Save(new FarmData { Coins = 42 });
        }
        using var nextOwner = new FileFarmStore(temp.SavePath);
        Assert.Equal(42, nextOwner.Load()!.Coins);
    }

    [Theory]
    [InlineData("{broken")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("")]
    public void Corrupt_save_fails_fast_and_is_never_overwritten(string bytes)
    {
        using var temp = new TempSave();
        File.WriteAllText(temp.SavePath, bytes);
        using var store = new FileFarmStore(temp.SavePath);
        Assert.Throws<InvalidDataException>(() => new FarmService(new FakeClock(), store));
        Assert.Equal(bytes, File.ReadAllText(temp.SavePath));
    }

    // Content grows: the far regions added sixteen gathering spots to a valley whose saves
    // already existed. A save written before them must open and gain them, not be refused as
    // missing its world state - otherwise every content release throws away the player's farm.
    [Fact]
    public void A_save_written_before_new_content_opens_and_gains_it()
    {
        using var temp = new TempSave();
        var before = new FarmData
        {
            Coins = 123,
            // As if the save was written when the valley had only its first dozen spots, with
            // one of them gathered and still on its timer.
            Nodes = new FarmData().Nodes[..12]
        };
        before.Nodes[3] = before.Nodes[3] with { ReadyAtUnixMs = 1_800_000_001_000 };
        File.WriteAllText(temp.SavePath, JsonSerializer.Serialize(before,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));

        using var store = new FileFarmStore(temp.SavePath);
        var loaded = store.Load()!.Normalize(1_800_000_000_000);
        Assert.Equal(GameWorld.Nodes.Length, loaded.Nodes.Length);
        Assert.Equal(123, loaded.Coins);
        // The spot that was on a timer keeps it; the new ones arrive ready.
        Assert.Equal(1_800_000_001_000, loaded.Nodes.Single(node => node.Id == before.Nodes[3].Id).ReadyAtUnixMs);
        Assert.All(loaded.Nodes.Where(node => node.Id >= 28), node => Assert.Equal(0, node.ReadyAtUnixMs));
    }

    // The wildlife array had the length check the nodes and beasts had lost: a save written
    // before an animal was authored was refused outright, which is the same release-day crash
    // one layer down. Wildlife arrives with content too, and `Normalize` fills it in by id.
    [Fact]
    public void A_save_written_before_new_animals_opens_and_gains_them()
    {
        using var temp = new TempSave();
        var before = new FarmData
        {
            Coins = 77,
            // As if only the first few animals had been authored when this farm was saved, with
            // one of them already visited and still on its gift timer.
            Wildlife = new FarmData().Wildlife[..3]
        };
        before.Wildlife[1] = before.Wildlife[1] with { ReadyAtUnixMs = 1_800_000_002_000 };
        File.WriteAllText(temp.SavePath, JsonSerializer.Serialize(before,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));

        using var store = new FileFarmStore(temp.SavePath);
        var loaded = store.Load()!.Normalize(1_800_000_000_000);
        Assert.Equal(WildlifeCatalog.All.Length, loaded.Wildlife.Length);
        Assert.Equal(77, loaded.Coins);
        Assert.Equal(1_800_000_002_000,
            loaded.Wildlife.Single(animal => animal.Id == before.Wildlife[1].Id).ReadyAtUnixMs);
        // The animals that did not exist yet arrive with something to give.
        Assert.All(loaded.Wildlife.Where(animal => animal.Id >= 3), animal => Assert.Equal(0, animal.ReadyAtUnixMs));
    }

    [Theory]
    [InlineData("version")]
    [InlineData("negativeCoins")]
    [InlineData("missingPlot")]
    [InlineData("wrongId")]
    [InlineData("wrongStage")]
    [InlineData("missingReadyTime")]
    [InlineData("unexpectedReadyTime")]
    [InlineData("detachedPlot")]
    public void Unsupported_or_semantically_invalid_save_is_rejected(string kind)
    {
        using var temp = new TempSave();
        var data = new FarmData();
        data = kind switch
        {
            "version" => data with { Version = 99 },
            "negativeCoins" => data with { Coins = -1 },
            "missingPlot" => data with { Plots = data.Plots[..5] },
            "detachedPlot" => data with { Plots = data.Plots.Append(new PlotData { Id = 6, X = 9, Z = 9 }).ToArray() },
            _ => data
        };
        if (kind == "wrongId") data.Plots[0] = data.Plots[0] with { Id = 1 };
        if (kind == "wrongStage") data.Plots[0] = data.Plots[0] with { Stage = "ready" };
        if (kind == "missingReadyTime") data.Plots[0] = data.Plots[0] with { Stage = "watered" };
        if (kind == "unexpectedReadyTime") data.Plots[0] = data.Plots[0] with { ReadyAtUnixMs = 1000 };
        var bytes = JsonSerializer.Serialize(data, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        File.WriteAllText(temp.SavePath, bytes);
        using var store = new FileFarmStore(temp.SavePath);
        Assert.Throws<InvalidDataException>(() => store.Load());
        Assert.Equal(bytes, File.ReadAllText(temp.SavePath));
    }

    [Fact]
    public void Real_write_failure_keeps_last_committed_file_and_live_farm_then_allows_retry()
    {
        using var temp = new TempSave();
        using var store = new FileFarmStore(temp.SavePath);
        var clock = new FakeClock();
        var farm = new FarmService(clock, store, 1);
        var token = PrepareWatered(farm, clock);
        Assert.True(File.Exists(temp.SavePath));
        var committed = File.ReadAllText(temp.SavePath);
        clock.Advance(1);
        Directory.CreateDirectory(temp.SavePath + ".tmp");
        var request = new FarmAction { commandId = Guid.NewGuid().ToString(), action = "harvest", plotId = 1 };
        var failed = farm.Act(token, request);
        Assert.Equal(503, failed.StatusCode);
        Assert.Equal(committed, File.ReadAllText(temp.SavePath));
        Assert.Equal(0, TestWorld.Good(farm.GetFarm(token)).harvest);
        Assert.Equal("ready", TestWorld.Good(farm.GetFarm(token)).plots[1].stage);
        Directory.Delete(temp.SavePath + ".tmp");
        Assert.True(TestWorld.Good(farm.Act(token, request)).ok);
        Assert.Equal(1, store.Load()!.Harvest);
        Assert.False(File.Exists(temp.SavePath + ".tmp"));
    }

    [Fact]
    public void Incomplete_temp_save_does_not_replace_committed_state()
    {
        using var temp = new TempSave();
        using var store = new FileFarmStore(temp.SavePath);
        store.Save(new FarmData { Coins = 99 });
        File.WriteAllText(temp.SavePath + ".tmp", "{truncated");
        Assert.Equal(99, Assert.IsType<FarmData>(store.Load()).Coins);
        store.Save(new FarmData { Coins = 101 });
        Assert.Equal(101, Assert.IsType<FarmData>(store.Load()).Coins);
        Assert.False(File.Exists(temp.SavePath + ".tmp"));
    }

    [Fact]
    public void Successful_save_keeps_one_backup_of_the_previous_generation()
    {
        using var temp = new TempSave();
        using var store = new FileFarmStore(temp.SavePath);
        store.Save(new FarmData { Coins = 11, Revision = 1 });
        store.Save(new FarmData { Coins = 22, Revision = 2 });
        Assert.Equal(22, store.Load()!.Coins);
        var backupPath = temp.SavePath + ".bak";
        Assert.True(File.Exists(backupPath), "a committed save must keep the previous generation as .bak.");
        using var backup = new FileFarmStore(backupPath);
        Assert.Equal(11, backup.Load()!.Coins);
    }

    [Fact]
    public void Rotating_the_backup_leaves_no_second_temporary_file_behind()
    {
        // The backup used to be a copy through <save>.bak.tmp, which cost a second durable write
        // per save. The commit swap rotates the generation itself, so neither temp file survives.
        using var temp = new TempSave();
        using var store = new FileFarmStore(temp.SavePath);
        store.Save(new FarmData { Coins = 11, Revision = 1 });
        store.Save(new FarmData { Coins = 22, Revision = 2 });
        Assert.False(File.Exists(temp.SavePath + ".bak.tmp"));
        Assert.False(File.Exists(temp.SavePath + ".tmp"));
        Assert.Equal(new[] { "farm.json", "farm.json.bak", "farm.json.lock" },
            Directory.GetFiles(temp.DirectoryPath).Select(Path.GetFileName).OrderBy(name => name, StringComparer.Ordinal));
    }

    [Fact]
    public void Corrupt_save_is_recovered_from_the_backup_and_the_corrupt_bytes_are_kept()
    {
        using var temp = new TempSave();
        using (var store = new FileFarmStore(temp.SavePath))
        {
            store.Save(new FarmData { Coins = 7, Revision = 1 });
            store.Save(new FarmData { Coins = 8, Revision = 2 });
        }
        File.WriteAllText(temp.SavePath, "{truncated");
        using var recovered = new FileFarmStore(temp.SavePath);
        Assert.Equal(7, Assert.IsType<FarmData>(recovered.Load()).Coins);
        Assert.Equal("{truncated", File.ReadAllText(temp.SavePath));
    }

    [Fact]
    public void Corrupt_save_recovers_from_the_backup_instead_of_refusing_to_start()
    {
        using var temp = new TempSave();
        using (var store = new FileFarmStore(temp.SavePath))
        {
            store.Save(new FarmData { Coins = 30, Seeds = 5, Revision = 1 });
            store.Save(new FarmData { Coins = 30, Seeds = 5, Revision = 2 });
        }
        File.WriteAllText(temp.SavePath, "{");
        using var recovered = new FileFarmStore(temp.SavePath);
        var farm = new FarmService(new FakeClock(), recovered);
        Assert.Equal(30, TestWorld.Good(farm.Join(new JoinRequest { name = "Iris" })).farm.coins);
    }

    [Fact]
    public void A_recovered_save_does_not_promote_the_corrupt_file_over_the_good_backup()
    {
        // After recovering from .bak the main file still holds the corrupt bytes. The next save
        // must commit the live state without copying those bytes into the backup.
        using var temp = new TempSave();
        var backupPath = temp.SavePath + ".bak";
        using (var store = new FileFarmStore(temp.SavePath))
        {
            store.Save(new FarmData { Coins = 7, Revision = 1 });
            store.Save(new FarmData { Coins = 8, Revision = 2 });
        }
        File.WriteAllText(temp.SavePath, "{truncated");
        using var recoveredStore = new FileFarmStore(temp.SavePath);
        var recovered = recoveredStore.Load()!;
        recoveredStore.Save(recovered with { Coins = 9, Revision = 9 });
        Assert.Equal(9, recoveredStore.Load()!.Coins);
        using var backup = new FileFarmStore(backupPath);
        Assert.Equal(7, backup.Load()!.Coins);
    }

    private static string PrepareWatered(FarmService farm, FakeClock clock)
    {
        var token = TestWorld.Good(farm.Join(new JoinRequest { name = "Iris" })).token;
        for (var i = 0; i < 9; i++)
        {
            clock.Advance(0.25);
            TestWorld.Good(farm.Move(token, new MoveRequest { x = 0, z = 1 }));
        }
        foreach (var action in new[] { "plant", "water" })
            Assert.True(TestWorld.Good(farm.Act(token, new FarmAction
            {
                commandId = Guid.NewGuid().ToString(), action = action, plotId = 1
            })).ok);
        return token;
    }
}
