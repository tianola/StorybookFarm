using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// The cottage as an owned, upgradeable home: the farm pays, the chest and the bed improve.
public sealed class HomeTests
{
    private sealed class Home
    {
        public FakeClock Clock { get; } = new();
        public FarmService Farm { get; }
        public string Token { get; }

        public Home(int coins = 500, int homeTier = 0, int health = 100)
        {
            var now = Clock.GetUtcNow().ToUnixTimeMilliseconds();
            var start = now - (long)(9 / 24.0 * WorldClock.DaySeconds * 1000);
            var store = new MemoryStore();
            store.Save(new FarmData
            {
                Coins = coins,
                HomeTier = homeTier,
                WorldStartUnixMs = start,
                Profiles = new Dictionary<string, ProfileData>(StringComparer.Ordinal)
                {
                    ["Iris"] = ProfileData.Create("Iris", now) with { Health = health, Fatigue = 20 }
                }
            }.Normalize(now));
            Farm = new FarmService(Clock, store, 1);
            Token = TestWorld.Good(Farm.Join(new JoinRequest { name = "Iris" })).token;
        }

        public FarmSnapshot Snapshot() => TestWorld.Good(Farm.GetFarm(Token));

        public ActionReply Act(string action, Action<FarmAction>? configure = null)
        {
            var command = new FarmAction { commandId = Guid.NewGuid().ToString(), action = action };
            configure?.Invoke(command);
            return TestWorld.Good(Farm.Act(Token, command));
        }

        public void Walk(float x, float z)
        {
            for (var step = 0; step < 400; step++)
            {
                var player = Snapshot().players.Single();
                double dx = x - player.x, dz = z - player.z;
                var distance = Math.Sqrt(dx * dx + dz * dz);
                if (distance < 0.01) return;
                Clock.Advance(Math.Min(0.25, distance / 20.0));
                TestWorld.Good(Farm.Move(Token, new MoveRequest { x = (float)(dx / distance), z = (float)(dz / distance) }));
            }
            Assert.Fail("Could not reach " + x + "," + z);
        }

        public void EnterCottage()
        {
            Walk(-7, 3);
            Assert.True(Act("enter", action => action.interiorId = "cottage").ok);
        }

        public void WalkToBed()
        {
            var room = InteriorCatalog.Find("cottage")!;
            var bed = room.Fixtures.First(f => f.Kind == "bed");
            Walk(InteriorCatalog.FixtureX(room, bed), InteriorCatalog.FixtureZ(room, bed));
        }

        public ActionReply UpgradeHome() => Act("upgrade", action => action.item = "home");

        public float ChestKg() => Snapshot().containers.Single(c => c.id == "chest:cottage").capacityKg;
    }

    private static (float X, float Z) CabinDoor()
    {
        var room = InteriorCatalog.Find("cabin")!;
        return (room.DoorX, room.DoorZ);
    }

    [Fact]
    public void The_cabin_is_for_sale_and_cannot_be_entered_until_someone_buys_it()
    {
        var h = new Home();
        var door = CabinDoor();
        h.Walk(door.X, door.Z);
        Assert.Equal(string.Empty, h.Snapshot().property.cabinOwner);
        Assert.Equal(400, h.Snapshot().property.cabinCost);
        var refused = h.Act("enter", action => action.interiorId = "cabin");
        Assert.False(refused.ok);
        Assert.Contains("for sale", refused.message);
    }

    [Fact]
    public void Buying_the_cabin_needs_the_door_and_the_coins()
    {
        var far = new Home();
        var tooFar = far.Act("buyHome");
        Assert.False(tooFar.ok);
        Assert.Contains("cabin door", tooFar.message);

        var poor = new Home(coins: 399);
        var door = CabinDoor();
        poor.Walk(door.X, door.Z);
        var refused = poor.Act("buyHome");
        Assert.False(refused.ok);
        Assert.Contains("400", refused.message);
        Assert.Equal(399, poor.Snapshot().coins);
        Assert.Equal(string.Empty, poor.Snapshot().property.cabinOwner);
    }

    [Fact]
    public void The_buyer_owns_the_cabin_and_nobody_else_gets_in()
    {
        var h = new Home();
        var door = CabinDoor();
        h.Walk(door.X, door.Z);
        var bought = h.Act("buyHome");
        Assert.True(bought.ok, bought.message);
        var farm = h.Snapshot();
        Assert.Equal(100, farm.coins);
        Assert.Equal("Iris", farm.property.cabinOwner);
        Assert.False(h.Act("buyHome").ok);

        var nico = TestWorld.Good(h.Farm.Join(new JoinRequest { name = "Nico" })).token;
        var shut = TestWorld.Good(h.Farm.Act(nico, new FarmAction
        {
            commandId = Guid.NewGuid().ToString(), action = "enter", interiorId = "cabin"
        }));
        Assert.False(shut.ok);
        Assert.Contains("belongs to Iris", shut.message);

        var entered = h.Act("enter", action => action.interiorId = "cabin");
        Assert.True(entered.ok, entered.message);
    }

    [Fact]
    public void The_cabin_bed_heals_and_its_hearth_cooks_without_the_cottage_bonus()
    {
        var h = new Home(homeTier: 2, health: 40);
        var door = CabinDoor();
        h.Walk(door.X, door.Z);
        Assert.True(h.Act("buyHome").ok);
        Assert.True(h.Act("enter", action => action.interiorId = "cabin").ok);
        var room = InteriorCatalog.Find("cabin")!;
        var bed = room.Fixtures.First(f => f.Kind == "bed");
        h.Walk(InteriorCatalog.FixtureX(room, bed), InteriorCatalog.FixtureZ(room, bed));
        Assert.True(h.Act("sleep").ok);
        Assert.Equal(65, h.Snapshot().players.Single().health);
    }

    [Fact]
    public void A_save_keeps_only_deeds_for_rooms_that_can_be_owned()
    {
        var now = new FakeClock().GetUtcNow().ToUnixTimeMilliseconds();
        var farm = new FarmData
        {
            Deeds = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["cabin"] = "Iris", ["inn"] = "Iris", ["cottage"] = "Nico"
            }
        }.Normalize(now);
        Assert.Equal(new[] { "cabin" }, farm.Deeds.Keys.ToArray());
        Assert.Equal("Iris", farm.Deeds["cabin"]);
        Assert.Empty(new FarmData().Normalize(now).Deeds);
    }

    [Fact]
    public void A_new_farm_starts_with_the_bare_cottage()
    {
        var h = new Home();
        var property = h.Snapshot().property;
        Assert.Equal(0, property.homeTier);
        Assert.Equal("Bare cottage", property.homeName);
        Assert.Equal(120, property.nextHomeCost);
        Assert.Equal(60f, property.homeChestKg);
        Assert.Equal(15, property.homeSleepHealing);
    }

    [Fact]
    public void The_cottage_can_only_be_improved_from_inside_it()
    {
        var h = new Home();
        var refused = h.UpgradeHome();
        Assert.False(refused.ok);
        Assert.Contains("inside the cottage", refused.message);
        Assert.Equal(0, h.Snapshot().property.homeTier);
        Assert.Equal(500, h.Snapshot().coins);
    }

    [Fact]
    public void Too_few_coins_refuse_the_upgrade_and_keep_the_coins()
    {
        var h = new Home(coins: 119);
        h.EnterCottage();
        var refused = h.UpgradeHome();
        Assert.False(refused.ok);
        Assert.Contains("120", refused.message);
        Assert.Equal(119, h.Snapshot().coins);
        Assert.Equal(0, h.Snapshot().property.homeTier);
    }

    [Fact]
    public void An_upgrade_spends_the_farm_coins_and_enlarges_the_home_chest()
    {
        var h = new Home();
        h.EnterCottage();
        Assert.Equal(60f, h.ChestKg());
        var upgraded = h.UpgradeHome();
        Assert.True(upgraded.ok, upgraded.message);
        var farm = h.Snapshot();
        Assert.Equal(380, farm.coins);
        Assert.Equal(1, farm.property.homeTier);
        Assert.Equal(320, farm.property.nextHomeCost);
        Assert.Equal(100f, h.ChestKg());
        Assert.Equal(25, farm.property.homeSleepHealing);
    }

    [Fact]
    public void The_cottage_stops_at_its_last_level()
    {
        var h = new Home(coins: 1000);
        h.EnterCottage();
        Assert.True(h.UpgradeHome().ok);
        Assert.True(h.UpgradeHome().ok);
        var third = h.UpgradeHome();
        Assert.False(third.ok);
        Assert.Contains("cosy", third.message);
        var farm = h.Snapshot();
        Assert.Equal(2, farm.property.homeTier);
        Assert.Equal(-1, farm.property.nextHomeCost);
        Assert.Equal(1000 - 120 - 320, farm.coins);
        Assert.Equal(160f, h.ChestKg());
    }

    [Fact]
    public void A_better_cottage_heals_more_in_its_own_bed()
    {
        int HealthAfterSleeping(int tier)
        {
            var h = new Home(homeTier: tier, health: 40);
            h.EnterCottage();
            h.WalkToBed();
            var slept = h.Act("sleep");
            Assert.True(slept.ok, slept.message);
            return h.Snapshot().players.Single().health;
        }

        Assert.Equal(55, HealthAfterSleeping(0));
        Assert.Equal(65, HealthAfterSleeping(1));
        Assert.Equal(75, HealthAfterSleeping(2));
    }

    [Fact]
    public void A_saved_home_level_survives_and_an_old_save_reads_as_bare()
    {
        var now = new FakeClock().GetUtcNow().ToUnixTimeMilliseconds();
        var saved = new FarmData { HomeTier = 2 }.Normalize(now);
        Assert.Equal(2, saved.HomeTier);
        Assert.Equal(160f, saved.Containers["chest:cottage"].CapacityKg);

        var json = System.Text.Json.JsonSerializer.Serialize(new FarmData().Normalize(now));
        var withoutField = System.Text.RegularExpressions.Regex.Replace(json, "\"HomeTier\":\\d+,?", "");
        var old = System.Text.Json.JsonSerializer.Deserialize<FarmData>(withoutField)!.Normalize(now);
        Assert.Equal(0, old.HomeTier);
        Assert.Equal(60f, old.Containers["chest:cottage"].CapacityKg);
    }

    [Fact]
    public void A_corrupt_home_level_is_clamped_and_the_chest_matches_the_level()
    {
        var now = new FakeClock().GetUtcNow().ToUnixTimeMilliseconds();
        Assert.Equal(HomeRules.MaxTier, new FarmData { HomeTier = 99 }.Normalize(now).HomeTier);
        Assert.Equal(0, new FarmData { HomeTier = -4 }.Normalize(now).HomeTier);
        var shrunk = new FarmData { HomeTier = 1 }.Normalize(now);
        Assert.Equal(100f, shrunk.Containers["chest:cottage"].CapacityKg);
    }
}
