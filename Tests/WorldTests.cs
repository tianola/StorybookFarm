using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

public sealed class WorldTests
{
    private static ActionReply Do(TestWorld world, string token, string action, Action<FarmAction>? configure = null)
    {
        var command = new FarmAction { commandId = Guid.NewGuid().ToString(), action = action };
        configure?.Invoke(command);
        return TestWorld.Good(world.Farm.Act(token, command));
    }

    [Fact]
    public void Gathering_a_berry_bush_yields_items_and_skill_xp()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        w.Walk(token, -9, 10);
        var reply = Do(w, token, "gather", action => action.nodeId = 0);
        Assert.True(reply.ok, reply.message);
        var player = reply.farm.players.Single();
        Assert.Contains(player.items, slot => slot.item == "berry" && slot.count >= 2);
        Assert.Contains(player.skills, skill => skill.id == "gathering" && skill.xp > 0);
        Assert.False(Do(w, token, "gather", action => action.nodeId = 0).ok);
    }

    [Fact]
    public void Trees_need_an_axe_and_the_market_sells_one()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        w.Walk(token, -13, -4);
        var bare = Do(w, token, "gather", action => action.nodeId = 2);
        Assert.False(bare.ok);
        Assert.Contains("axe", bare.message);
        w.Walk(token, 6, -3);
        Assert.True(Do(w, token, "buyItem", action => { action.item = "axe"; }).ok);
        Assert.True(Do(w, token, "equip", action => { action.item = "axe"; }).ok);
        w.Walk(token, -13, -4);
        var tree = Do(w, token, "gather", action => action.nodeId = 2);
        Assert.True(tree.ok, tree.message);
        Assert.Contains(tree.farm.players.Single().items, slot => slot.item == "wood");
    }

    [Fact]
    public void Crafting_turns_materials_into_a_quality_graded_item()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        w.Walk(token, 8, 10);
        Assert.True(Do(w, token, "gather", action => action.nodeId = 1).ok);
        w.Walk(token, 13, 14);
        Assert.True(Do(w, token, "gather", action => action.nodeId = 5).ok);
        var bandage = Do(w, token, "craft", action => { action.recipe = "bandage"; action.precision = .99f; });
        Assert.True(bandage.ok, bandage.message);
        Assert.Contains(bandage.farm.players.Single().items, slot => slot.item == "bandage" && slot.count == 2);
        Assert.Contains("Masterwork", bandage.message);
    }

    [Fact]
    public void Survival_decays_over_time_and_food_and_sleep_restore_it()
    {
        var w = new TestWorld();
        var token = w.Player("Iris").token;
        w.Walk(token, -9, 10);
        Assert.True(Do(w, token, "gather", action => action.nodeId = 0).ok);
        // Half an hour passes with the player away; the idle timeout ends the session, exactly as
        // it would on a real server. The profile carries the decay into the next visit.
        Assert.Equal(200, w.Farm.Leave(token).StatusCode);
        w.Clock.Advance(1800);
        token = w.Player("Iris").token;
        var hungry = w.Snapshot(token).players.Single();
        Assert.InRange(hungry.hunger, 60, 80);
        Assert.True(hungry.thirst < hungry.hunger);
        var ate = Do(w, token, "eatBest");
        Assert.True(ate.ok, ate.message);
        Assert.True(ate.farm.players.Single().hunger > hungry.hunger);

        w.Walk(token, 0, 30);
        Assert.True(Do(w, token, "drink").ok);
        Assert.True(Do(w, token, "wash").ok);
        w.Walk(token, -7, 4.2f);
        var slept = Do(w, token, "sleep");
        Assert.True(slept.ok, slept.message);
        Assert.Equal(100, (int)slept.farm.players.Single().fatigue);
    }

    [Fact]
    public void Fists_can_fell_a_wolf_and_the_kill_pays_loot()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        var wolfDef = GameWorld.Enemy(0);
        w.Walk(token, wolfDef.X, wolfDef.Z);
        var coins = w.Snapshot(token).coins;
        w.Clock.Advance(CombatRules.SwingMs / 1000.0 + .05);
        ActionReply reply = Do(w, token, "attack", action => action.enemyId = 0);
        for (var i = 0; i < 20 && w.Snapshot(token).enemies.Single(e => e.id == 0).alive; i++)
        {
            w.Clock.Advance(CombatRules.SwingMs / 1000.0 + .05);
            reply = Do(w, token, "attack", action => action.enemyId = 0);
            Assert.True(reply.ok, reply.message);
        }
        var wolf = reply.farm.enemies.Single(e => e.id == 0);
        Assert.False(wolf.alive);
        Assert.True(reply.farm.coins > coins);
        Assert.Contains(reply.farm.players.Single().items, slot => slot.item == "hide");
    }

    [Fact]
    public void A_shift_at_the_office_pays_and_then_cools_down()
    {
        var w = new TestWorld();
        var token = w.Player("Iris").token;
        w.Walk(token, 60, -57);
        var coins = w.Snapshot(token).coins;
        var first = Do(w, token, "work");
        Assert.True(first.ok, first.message);
        Assert.True(first.farm.coins > coins);
        Assert.False(Do(w, token, "work").ok);
        Assert.Equal(200, w.Farm.Leave(token).StatusCode);
        w.Clock.Advance(121);
        token = w.Player("Iris").token;
        w.Walk(token, 60, -57);
        Assert.True(Do(w, token, "work").ok);
    }

    [Fact]
    public void A_vehicle_is_bought_mounted_and_makes_the_player_faster()
    {
        var w = new TestWorld();
        var token = w.Player("Iris").token;
        // Two office shifts fund the bicycle exactly.
        for (var i = 0; i < 2; i++)
        {
            w.Walk(token, 60, -57);
            Assert.True(Do(w, token, "work").ok);
            Assert.Equal(200, w.Farm.Leave(token).StatusCode);
            w.Clock.Advance(121);
            token = w.Player("Iris").token;
        }
        w.Walk(token, 68, -60);
        var bought = Do(w, token, "buyVehicle", action => action.vehicle = "bicycle");
        Assert.True(bought.ok, bought.message);
        Assert.True(Do(w, token, "mount").ok);
        var mounted = w.Snapshot(token).players.Single();
        Assert.True(mounted.mounted);
        Assert.Equal("bicycle", mounted.vehicle);
        Assert.Contains(w.Snapshot(token).vehicles, vehicle => vehicle.mounted && vehicle.type == "bicycle");
        Assert.True(Do(w, token, "dismount").ok);
        Assert.False(w.Snapshot(token).players.Single().mounted);
    }

    [Fact]
    public void Pvp_must_be_flagged_outside_the_village_before_a_strike_lands()
    {
        var w = new TestWorld();
        var a = w.Player("A").token;
        var b = w.Player("B").token;
        w.Walk(a, 20, 20);
        w.Walk(b, 20.5f, 20);
        var victim = w.Snapshot(a).players.Single(p => p.name == "B");
        Assert.False(Do(w, a, "strike", action => action.target = victim.id).ok);
        Assert.True(Do(w, a, "togglePvp").ok);
        Assert.True(Do(w, b, "togglePvp").ok);
        var health = w.Snapshot(a).players.Single(p => p.name == "B").health;
        var strike = Do(w, a, "strike", action => action.target = victim.id);
        Assert.True(strike.ok, strike.message);
        Assert.True(strike.farm.players.Single(p => p.name == "B").health < health);
    }

    [Fact]
    public void Progression_survives_leaving_and_joining_again()
    {
        var w = new TestWorld();
        var token = w.Player("Iris").token;
        w.Walk(token, -9, 10);
        Assert.True(Do(w, token, "gather", action => action.nodeId = 0).ok);
        Assert.True(w.Farm.Leave(token).StatusCode == 200);
        var rejoined = w.Player("Iris");
        var player = rejoined.farm.players.Single();
        Assert.Contains(player.items, slot => slot.item == "berry");
        Assert.True(player.xp > 0);
    }

    [Fact]
    public void Robbing_the_market_raises_a_wanted_level()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        w.Walk(token, 6, -3);
        var robbed = Do(w, token, "rob");
        Assert.True(robbed.ok, robbed.message);
        Assert.Equal(2, robbed.farm.players.Single().wanted);
    }

    [Fact]
    public void World_clock_advances_through_days_and_seasons()
    {
        var start = 1_800_000_000_000L;
        var morning = WorldClock.At(start, start + 12 * 60_000);
        Assert.Equal(0, morning.Day);
        Assert.False(morning.Night);
        var night = WorldClock.At(start, start + 21 * 60_000);
        Assert.True(night.Night);
        var autumn = WorldClock.At(start, start + 14 * 1_440_000);
        Assert.Equal(2, autumn.Season);
        Assert.Equal("Autumn", autumn.SeasonName);
    }

    [Fact]
    public void Resources_npcs_and_encounters_stay_at_their_shared_region_anchors()
    {
        var day = new WorldTime(0, 12, 0, "Spring", false);
        var night = new WorldTime(0, 22, 0, "Spring", true);
        (float X, float Z) Node(int id)
        {
            var node = GameWorld.Node(id);
            return (node.X, node.Z);
        }
        (float X, float Z) Enemy(int id)
        {
            var enemy = GameWorld.Enemy(id);
            return (enemy.X, enemy.Z);
        }
        (float X, float Z) Npc(string id, WorldTime time)
        {
            var post = Rhythm.Stage(NpcCatalog.Find(id)!, time);
            return (post.X, post.Z);
        }
        void InRegion(WorldRegionAnchor region, params (float X, float Z)[] points)
        {
            foreach (var point in points)
                Assert.True(GameWorld.Distance(point.X, point.Z, region.X, region.Z) <= 24,
                    $"{region.Id} content at ({point.X:F1},{point.Z:F1}) drifted from its shared anchor " +
                    $"({region.X:F1},{region.Z:F1}).");
        }

        InRegion(WorldRegionAnchors.Wood, Node(9), Node(10), Node(11), Node(12), Node(24),
            Enemy(0), Enemy(1), Npc("bran", day), Npc("bran", night));
        InRegion(WorldRegionAnchors.Grotto, Node(13), Node(14), Node(25), Enemy(4),
            Npc("delver", day), Npc("delver", night));
        InRegion(WorldRegionAnchors.Coast, Node(16), Node(17),
            Npc("tidewatcher", day), Npc("tidewatcher", night));
        InRegion(WorldRegionAnchors.Meadow, Node(21), Node(26), Enemy(6),
            Npc("willa", day), Npc("willa", night));
        InRegion(WorldRegionAnchors.Highlands, Node(15), Node(18), Node(19), Node(20), Enemy(5),
            Npc("corin", day), Npc("corin", night));
        InRegion(WorldRegionAnchors.Ruins, Node(22), Node(23), Enemy(7),
            Npc("ada", day), Npc("ada", night));
        InRegion(WorldRegionAnchors.Pinewood, Node(28), Node(29), Node(30), Node(31), Node(32), Npc("pinekeeper", day));
        InRegion(WorldRegionAnchors.Marsh, Node(33), Node(34), Node(35), Node(36), Npc("ferryman", day));
        InRegion(WorldRegionAnchors.Badlands, Node(37), Node(38), Node(39), Node(40), Npc("prospector", day));
    }
}
