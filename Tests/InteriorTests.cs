using System.Text.Json;
using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

public sealed class InteriorTests
{
    // A world pinned to a chosen in-game hour, so opening hours are exercised without waiting.
    private sealed class RoomWorld
    {
        public FakeClock Clock { get; } = new();
        public MemoryStore Store { get; } = new();
        public FarmService Farm { get; }
        public string Token { get; private set; } = "";

        public RoomWorld(double hour, int coins = 30, Dictionary<string, int>? items = null)
        {
            var now = Clock.GetUtcNow().ToUnixTimeMilliseconds();
            var start = now - (long)(hour / 24.0 * WorldClock.DaySeconds * 1000);
            var profile = ProfileData.Create("Iris", now);
            if (items is not null) profile = profile with { Items = items };
            Store.Save(new FarmData
            {
                Coins = coins,
                WorldStartUnixMs = start,
                Profiles = new Dictionary<string, ProfileData>(StringComparer.Ordinal) { ["Iris"] = profile }
            }.Normalize(now));
            Farm = new FarmService(Clock, Store, 1);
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
                // Stay under the step of the fastest vehicle (3.5 m/s * 4.2 multiplier) so the
                // walk converges instead of oscillating across the target.
                Clock.Advance(Math.Min(0.25, distance / 20.0));
                TestWorld.Good(Farm.Move(Token, new MoveRequest
                {
                    x = (float)(dx / distance), z = (float)(dz / distance)
                }));
            }
            var last = Snapshot().players.Single();
            Assert.Fail("Could not reach " + x + "," + z + " (at " + last.x + "," + last.z + ").");
        }
    }

    [Fact]
    public void Entering_moves_the_player_into_the_room_and_exiting_returns_to_the_door()
    {
        var w = new RoomWorld(9);
        w.Walk(-7, 3);
        var entered = w.Act("enter", action => action.interiorId = "cottage");
        Assert.True(entered.ok, entered.message);
        var local = entered.farm.players.Single();
        Assert.Equal("cottage", local.interiorId);
        Assert.Equal("Homestead cottage", local.interiorName);
        var room = InteriorCatalog.Find("cottage")!;
        Assert.True(InteriorCatalog.Inside(room, local.x, local.z));
        Assert.Equal(InteriorCatalog.All.Length, entered.farm.interiors.Length);
        var cottage = entered.farm.interiors.Single(interior => interior.id == "cottage");
        Assert.Equal(room.DoorX, cottage.doorX);
        Assert.Contains(cottage.fixtures, fixture => fixture.kind == "chest" && fixture.containerId == "chest:cottage");

        var exited = w.Act("exitInterior");
        Assert.True(exited.ok, exited.message);
        Assert.Equal(string.Empty, exited.farm.players.Single().interiorId);
        Assert.Equal(room.ExitX, exited.farm.players.Single().x);
        Assert.Equal(room.ExitZ, exited.farm.players.Single().z);
    }

    [Fact]
    public void Movement_inside_a_room_is_clamped_to_its_walls_and_world_actions_are_refused()
    {
        var w = new RoomWorld(9);
        w.Walk(7, -8);
        Assert.True(w.Act("enter", action => action.interiorId = "shop").ok);
        var room = InteriorCatalog.Find("shop")!;
        for (var step = 0; step < 80; step++)
        {
            w.Clock.Advance(.25);
            TestWorld.Good(w.Farm.Move(w.Token, new MoveRequest { x = 1, z = 0 }));
        }
        var player = w.Snapshot().players.Single();
        Assert.True(player.x <= room.BaseX + room.HalfWidth + .01f);
        Assert.True(player.x >= room.BaseX + room.HalfWidth - .05f);

        var gather = w.Act("gather", action => action.nodeId = 0);
        Assert.False(gather.ok);
        Assert.Contains("indoors", gather.message);
        var strike = w.Act("mount");
        Assert.False(strike.ok);
        Assert.Contains("indoors", strike.message);
    }

    [Fact]
    public void Interior_stations_are_used_where_the_fixture_is_not_across_the_map()
    {
        var w = new RoomWorld(9, items: new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["wood"] = 8, ["fiber"] = 8
        });
        w.Walk(62, -55.5f);
        Assert.True(w.Act("enter", action => action.interiorId = "smithy").ok);
        var room = InteriorCatalog.Find("smithy")!;
        var bench = room.Fixtures.Single(fixture => fixture.Kind == "workbench");
        w.Walk(InteriorCatalog.FixtureX(room, bench), InteriorCatalog.FixtureZ(room, bench));
        var crafted = w.Act("craft", action => action.recipe = "bow");
        Assert.True(crafted.ok, crafted.message);
        Assert.Contains(crafted.farm.players.Single().items, slot => slot.item == "bow");
    }

    [Fact]
    public void A_shop_door_is_locked_outside_its_opening_hours()
    {
        var closed = new RoomWorld(3);
        closed.Walk(7, -8);
        var denied = closed.Act("enter", action => action.interiorId = "shop");
        Assert.False(denied.ok);
        Assert.Contains("locked", denied.message);
        Assert.Equal(string.Empty, denied.farm.players.Single().interiorId);
        Assert.False(denied.farm.interiors.Single(interior => interior.id == "shop").open);

        var open = new RoomWorld(9);
        open.Walk(7, -8);
        var entered = open.Act("enter", action => action.interiorId = "shop");
        Assert.True(entered.ok, entered.message);
        Assert.True(entered.farm.interiors.Single(interior => interior.id == "shop").open);
    }

    [Fact]
    public void A_chest_only_opens_from_its_own_room_and_moves_items_atomically()
    {
        var w = new RoomWorld(9, items: new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["plateArmor"] = 7, ["fiber"] = 4
        });
        w.Walk(-7, 3);
        Assert.True(w.Act("enter", action => action.interiorId = "cottage").ok);
        var room = InteriorCatalog.Find("cottage")!;
        var chest = room.Fixtures.Single(fixture => fixture.ContainerId == "chest:cottage");
        w.Walk(InteriorCatalog.FixtureX(room, chest), InteriorCatalog.FixtureZ(room, chest));

        // A knight plate is 9 kg, so six fill 54 of the chest's 60 kg.
        var stored = w.Act("store", action =>
        {
            action.containerId = "chest:cottage";
            action.item = "plateArmor";
            action.amount = 6;
        });
        Assert.True(stored.ok, stored.message);
        var box = stored.farm.containers.Single(container => container.id == "chest:cottage");
        Assert.Equal(6, box.items.Single(slot => slot.item == "plateArmor").count);
        Assert.Equal(54f, box.weight, 1);
        Assert.Equal(1, stored.farm.players.Single().items.Single(slot => slot.item == "plateArmor").count);

        // One more would be 63 kg: refused, and neither side may change.
        var overflow = w.Act("store", action =>
        {
            action.containerId = "chest:cottage";
            action.item = "plateArmor";
        });
        Assert.False(overflow.ok);
        Assert.Contains("full", overflow.message);
        Assert.Equal(6, overflow.farm.containers.Single(c => c.id == "chest:cottage")
            .items.Single(slot => slot.item == "plateArmor").count);
        Assert.Equal(1, overflow.farm.players.Single().items.Single(slot => slot.item == "plateArmor").count);

        // The cottage chest is not reachable from the inn.
        Assert.True(w.Act("exitInterior").ok);
        w.Walk(3, 37);
        Assert.True(w.Act("enter", action => action.interiorId = "inn").ok);
        var elsewhere = w.Act("takeItem", action =>
        {
            action.containerId = "chest:cottage";
            action.item = "plateArmor";
        });
        Assert.False(elsewhere.ok);
        Assert.Contains("Homestead cottage", elsewhere.message);

        // Taking one back respects the pack: 9 kg plus the fiber already carried fits in 24 kg.
        Assert.True(w.Act("exitInterior").ok);
        w.Walk(-7, 3);
        Assert.True(w.Act("enter", action => action.interiorId = "cottage").ok);
        var taken = w.Act("takeItem", action =>
        {
            action.containerId = "chest:cottage";
            action.item = "plateArmor";
            action.amount = 1;
        });
        Assert.True(taken.ok, taken.message);
        Assert.Equal(5, taken.farm.containers.Single(c => c.id == "chest:cottage")
            .items.Single(slot => slot.item == "plateArmor").count);
        Assert.Equal(2, taken.farm.players.Single().items.Single(slot => slot.item == "plateArmor").count);
    }

    [Fact]
    public void Container_contents_survive_a_server_restart()
    {
        using var temp = new TempSave();
        var clock = new FakeClock();
        string token;
        using (var store = new FileFarmStore(temp.SavePath))
        {
            var farm = new FarmService(clock, store, 1);
            token = TestWorld.Good(farm.Join(new JoinRequest { name = "Iris" })).token;
            Walk(farm, clock, token, -7, 3);
            Assert.True(TestWorld.Good(farm.Act(token, new FarmAction
            {
                commandId = Guid.NewGuid().ToString(), action = "enter", interiorId = "cottage"
            })).ok);
            Walk(farm, clock, token, 402.2f, -2f);
            var stored = TestWorld.Good(farm.Act(token, new FarmAction
            {
                commandId = Guid.NewGuid().ToString(), action = "store",
                containerId = "chest:cottage", item = "fiber", amount = 2
            }));
            Assert.True(stored.ok, stored.message);
        }
        using var reload = new FileFarmStore(temp.SavePath);
        var restarted = new FarmService(clock, reload, 1);
        var joined = TestWorld.Good(restarted.Join(new JoinRequest { name = "Iris" }));
        // Contents only travel to a viewer who could open them: step inside, then look.
        Walk(restarted, clock, joined.token, -7, 3);
        Assert.True(TestWorld.Good(restarted.Act(joined.token, new FarmAction
        {
            commandId = Guid.NewGuid().ToString(), action = "enter", interiorId = "cottage"
        })).ok);
        var chest = TestWorld.Good(restarted.GetFarm(joined.token)).containers
            .Single(container => container.id == "chest:cottage");
        Assert.Equal(2, chest.items.Single(slot => slot.item == "fiber").count);
    }

    [Fact]
    public void A_vehicle_trunk_is_reachable_only_from_the_vehicle()
    {
        var w = new RoomWorld(9, coins: 2000, items: new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["stone"] = 4
        });
        w.Walk(68, -60);
        var bought = w.Act("buyVehicle", action => action.vehicle = "car");
        Assert.True(bought.ok, bought.message);
        var trunk = bought.farm.containers.Single(container => container.kind == "trunk");
        Assert.Equal("trunk:Iris", trunk.id);

        var stored = w.Act("store", action =>
        {
            action.containerId = trunk.id;
            action.item = "stone";
            action.amount = 2;
        });
        Assert.True(stored.ok, stored.message);
        Assert.Equal(2, stored.farm.containers.Single(c => c.id == trunk.id)
            .items.Single(slot => slot.item == "stone").count);

        w.Walk(20, 20);
        var far = w.Act("store", action =>
        {
            action.containerId = trunk.id;
            action.item = "stone";
            action.amount = 1;
        });
        Assert.False(far.ok);
        Assert.Contains("Walk back", far.message);
    }

    [Fact]
    public void Entering_a_room_parks_and_dismounts_the_vehicle_at_the_door()
    {
        var w = new RoomWorld(9, coins: 2000);
        w.Walk(68, -60);
        Assert.True(w.Act("buyVehicle", action => action.vehicle = "car").ok);
        Assert.True(w.Act("mount").ok);
        w.Walk(-7, 3);
        var entered = w.Act("enter", action => action.interiorId = "cottage");
        Assert.True(entered.ok, entered.message);
        var local = entered.farm.players.Single();
        Assert.False(local.mounted);
        Assert.Equal("car", local.vehicle);
        var trunk = entered.farm.containers.Single(container => container.kind == "trunk");
        var room = InteriorCatalog.Find("cottage")!;
        Assert.Equal(room.ExitX, trunk.x, 1);
        Assert.Equal(room.ExitZ, trunk.z, 1);

        // World verbs stay gated even though the vehicle is still owned.
        var mount = w.Act("mount");
        Assert.False(mount.ok);
        Assert.Contains("indoors", mount.message);
    }

    [Fact]
    public void Interior_and_container_state_serialise_with_unity_field_names()
    {
        var w = new RoomWorld(9);
        w.Walk(-7, 3);
        Assert.True(w.Act("enter", action => action.interiorId = "cottage").ok);
        var json = JsonSerializer.Serialize(w.Snapshot(), new JsonSerializerOptions { IncludeFields = true });
        Assert.Contains("\"interiors\"", json);
        Assert.Contains("\"containers\"", json);
        Assert.Contains("\"doorX\"", json);
        Assert.Contains("\"fixtures\"", json);
        Assert.Contains("\"containerId\":\"chest:cottage\"", json);
        Assert.Contains("\"capacityKg\"", json);
    }

    private static void Walk(FarmService farm, FakeClock clock, string token, float x, float z)
    {
        for (var step = 0; step < 400; step++)
        {
            var player = TestWorld.Good(farm.GetFarm(token)).players.Single();
            double dx = x - player.x, dz = z - player.z;
            var distance = Math.Sqrt(dx * dx + dz * dz);
            if (distance < 0.01) return;
            clock.Advance(Math.Min(0.25, distance / 3.5));
            TestWorld.Good(farm.Move(token, new MoveRequest
            {
                x = (float)(dx / distance), z = (float)(dz / distance)
            }));
        }
        Assert.Fail("Server movement failed to reach the test destination.");
    }
}
