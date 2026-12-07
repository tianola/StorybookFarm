using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// M6 automated playthrough: a scripted session walks the pillars in the order a player meets them
// — farm, market, craft, rest, quests, fight, drive, room, trade, restart — against the real
// FarmService. A failure here is a bug a human would hit twenty minutes into a session, which is
// exactly what the nightly CI gate is supposed to catch before they do.
public sealed class PlaythroughTests
{
    private static void Ok(ActionReply reply, string step) =>
        Assert.True(reply.ok, step + " failed: " + reply.message);

    private static int Count(PlayerSnapshot player, string item) =>
        player.items.Where(slot => slot.item == item).Sum(slot => slot.count);

    private static int Coins(TestWorld w, string token) => w.Snapshot(token).coins;

    private static ActionReply Gather(TestWorld w, string token, int nodeId) =>
        w.Act(token, new FarmAction { action = "gather", nodeId = nodeId });

    // Gathers until the pack holds the wanted amount, waiting out node recoveries as it goes.
    // Everyone is pinged while the clock jumps: the actor would otherwise be pruned for idleness
    // during the very wait the node demands.
    private static void GatherUntil(TestWorld w, string token, string item, int amount,
        int nodeId, params string[] keepAlive)
    {
        var pings = keepAlive.Where(other => other != token).Append(token).Distinct().ToArray();
        for (var attempt = 0; attempt < 12; attempt++)
        {
            if (Count(w.Me(token), item) >= amount) return;
            var node = w.Snapshot(token).nodes.Single(entry => entry.id == nodeId);
            if (!node.ready) w.Advance(node.secondsRemaining + 1, pings);
            Ok(Gather(w, token, nodeId), "gather " + item);
        }
        Assert.Fail("Could not gather " + amount + " " + item + " from node " + nodeId + ".");
    }

    [Fact]
    public void A_session_farms_sells_buys_eats_crafts_and_rests_then_restarts_clean()
    {
        var w = new TestWorld();
        var arlo = w.Player("Arlo");

        var plot = FarmRules.PlotPosition(1);
        w.Walk(arlo.token, plot.X, plot.Z);
        w.Grow(arlo.token, 1);
        Assert.True(w.Snapshot(arlo.token).harvest > 0, "harvest should stock the stall");

        w.Walk(arlo.token, FarmRules.MarketX, FarmRules.MarketZ);
        var before = Coins(w, arlo.token);
        Ok(w.Act(arlo.token, "sell"), "sell at the market");
        Assert.True(Coins(w, arlo.token) > before, "selling should pay out");

        Ok(w.Act(arlo.token, new FarmAction { action = "buyItem", item = "bread" }), "buy bread");
        var bread = Count(w.Me(arlo.token), "bread");
        Assert.True(bread > 0, "the stall should hand over the bread it was paid for");
        Ok(w.Act(arlo.token, new FarmAction { action = "eat", item = "bread" }), "eat the bread");
        Assert.Equal(0, Count(w.Me(arlo.token), "bread"));

        // Bandages are the survival backbone of the fights later in this file: fibre from the
        // patch, no station, three per craft.
        w.Walk(arlo.token, 8f, 10f);
        GatherUntil(w, arlo.token, "fiber", 3, 1, arlo.token);
        Ok(w.Act(arlo.token, new FarmAction { action = "craft", recipe = "bandage" }), "craft a bandage");
        Assert.True(Count(w.Me(arlo.token), "bandage") >= 1, "the craft should produce a bandage");

        w.Walk(arlo.token, -7f, 4.2f);
        Ok(w.Act(arlo.token, new FarmAction { action = "sleep" }), "sleep in the cottage bed");
        Assert.Equal(100, (int)w.Me(arlo.token).fatigue);

        // Restart over the same store: the world must come back exactly as it was left.
        var coinsAtRest = Coins(w, arlo.token);
        w.Restart();
        var rejoined = w.Player("Arlo");
        var player = w.Me(rejoined.token);
        Assert.True(Count(player, "bandage") >= 1, "crafted goods must survive a restart");
        Assert.Equal(coinsAtRest, Coins(w, rejoined.token));
    }

    [Fact]
    public void A_quest_chain_completes_for_the_runner_and_the_ally_sharing_it()
    {
        var w = new TestWorld();
        var arlo = w.Player("Arlo");
        var beke = w.Player("Beke");

        w.Walk(arlo.token, -10f, 29f, beke.token); // Mira, village green
        Ok(w.Act(arlo.token, new FarmAction { action = "acceptQuest", questId = "herbsForMira" }),
            "Arlo accepts Mira's task");
        w.Walk(beke.token, -10f, 29f, arlo.token);
        Ok(w.Act(beke.token, new FarmAction { action = "acceptQuest", questId = "herbsForMira" }),
            "Beke accepts Mira's task");

        w.Walk(arlo.token, -8f, 28f, beke.token); // village berries
        GatherUntil(w, arlo.token, "berry", 5, 6, beke.token);

        // The ally gathered nothing: progress arrives through the shared-quest rule.
        var shared = w.Me(beke.token).quests.Single(quest => quest.id == "herbsForMira");
        Assert.Contains("5/5", shared.progress);
        Assert.True(shared.ready, "the ally's copy should be ready to turn in");

        w.Walk(arlo.token, -10f, 29f, beke.token);
        var coinsBefore = Coins(w, arlo.token);
        var turnIn = w.Act(arlo.token, new FarmAction { action = "turnInQuest", questId = "herbsForMira" });
        Ok(turnIn, "Arlo turns the berries in");
        Assert.Contains("complete", turnIn.message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(coinsBefore + 25, Coins(w, arlo.token));
        Assert.True(Count(w.Me(arlo.token), "bread") >= 1, "Mira's bread reward should be paid");

        w.Walk(beke.token, -10f, 29f, arlo.token);
        Ok(w.Act(beke.token, new FarmAction { action = "turnInQuest", questId = "herbsForMira" }),
            "Beke turns in the same shared progress");
        Assert.Equal(coinsBefore + 50, Coins(w, arlo.token));
    }

    [Fact]
    public void A_session_earns_a_vehicle_stores_goods_in_a_room_trades_and_restarts()
    {
        var w = new TestWorld();
        var cyra = w.Player("Cyra");
        var dune = w.Player("Dune");

        // Two (or three) shifts at the office tower buy the bicycle outright: no other income and
        // no other spending in this session, so the purse is auditable.
        w.Walk(cyra.token, 60f, -57f, dune.token);
        for (var shift = 0; shift < 4 && Coins(w, cyra.token) < 80; shift++)
        {
            Ok(w.Act(cyra.token, new FarmAction { action = "work" }), "clock a shift");
            if (Coins(w, cyra.token) < 80) w.Advance(121, dune.token, cyra.token);
        }
        Assert.True(Coins(w, cyra.token) >= 80, "the shifts should pay for a bicycle");

        w.Walk(cyra.token, 68f, -60f, dune.token); // dealership
        var price = Coins(w, cyra.token);
        Ok(w.Act(cyra.token, new FarmAction { action = "buyVehicle", vehicle = "bicycle" }), "buy the bicycle");
        Assert.Equal(price - 80, Coins(w, cyra.token));
        Ok(w.Act(cyra.token, new FarmAction { action = "mount" }), "mount the bicycle");
        Assert.True(w.Me(cyra.token).mounted, "the ride should show on the snapshot");
        w.Walk(cyra.token, 60f, -57f, dune.token);
        Ok(w.Act(cyra.token, new FarmAction { action = "dismount" }), "dismount at the office door");

        // Barter first: a trade needs both partners in the same space, which stepping through a
        // doorway deliberately breaks — that is why the cottage comes after it.
        w.Walk(dune.token, 8f, 10f, cyra.token);
        GatherUntil(w, dune.token, "fiber", 1, 1, cyra.token);
        w.Walk(cyra.token, 8f, 10f, dune.token);
        var beforeTrade = Count(w.Me(cyra.token), "fiber");
        Ok(w.Act(dune.token, new FarmAction { action = "tradeOffer", target = "Cyra", item = "fiber", amount = 1 }),
            "Dune offers fibre");
        Ok(w.Act(cyra.token, new FarmAction { action = "tradeAccept", target = "Dune" }), "Cyra accepts the barter");
        Assert.True(Count(w.Me(cyra.token), "fiber") == beforeTrade + 1,
            "the trade should deliver exactly one fibre, got " + Count(w.Me(cyra.token), "fiber"));

        // The cottage: enter, use the chest, leave — the room has to remember the goods.
        w.Walk(cyra.token, -7f, 3f, dune.token);
        Ok(w.Act(cyra.token, new FarmAction { action = "enter", interiorId = "cottage" }), "enter the cottage");
        Assert.Equal("cottage", w.Me(cyra.token).interiorId);
        Ok(w.Act(cyra.token, new FarmAction { action = "store", containerId = "chest:cottage", item = "fiber", amount = 1 }),
            "store fibre in the cottage chest");
        var chest = w.Snapshot(cyra.token).containers.Single(box => box.id == "chest:cottage");
        Assert.Equal(1, chest.items.Single(slot => slot.item == "fiber").count);
        Ok(w.Act(cyra.token, new FarmAction { action = "takeItem", containerId = "chest:cottage", item = "fiber", amount = 1 }),
            "take the fibre back");
        Ok(w.Act(cyra.token, new FarmAction { action = "exitInterior" }), "leave the cottage");
        Assert.Equal(string.Empty, w.Me(cyra.token).interiorId);

        var coinsAtRest = Coins(w, cyra.token);
        w.Restart();
        var rejoined = w.Player("Cyra");
        var player = w.Me(rejoined.token);
        Assert.True(player.vehicle == "bicycle",
            "the vehicle is ownership, not connection state (got '" + player.vehicle + "')");
        Assert.Equal(coinsAtRest, Coins(w, rejoined.token));
    }

    [Fact]
    public void A_hunter_crafts_a_bow_hunts_the_wolf_pack_and_turns_the_cull_in()
    {
        var w = new TestWorld();
        var hunter = w.Player("Hunter");
        var mate = w.Player("Mate");

        // Timber is axe-gated, and the market is the only place an axe can come from: this is the
        // intended first unlock of the game, spelled out as a test so it cannot silently break.
        w.Walk(hunter.token, FarmRules.MarketX, FarmRules.MarketZ, mate.token);
        Ok(w.Act(hunter.token, new FarmAction { action = "buyItem", item = "axe" }), "buy the wood axe");
        Assert.True(Count(w.Me(hunter.token), "axe") >= 1, "the axe should be in the pack");

        w.Walk(hunter.token, -13f, -4f, mate.token); // homestead oak
        GatherUntil(w, hunter.token, "wood", 4, 2, mate.token);
        w.Walk(hunter.token, 8f, 10f, mate.token);   // flax
        GatherUntil(w, hunter.token, "fiber", 10, 1, mate.token);

        w.Walk(hunter.token, -5f, 2f, mate.token);   // homestead workbench
        Ok(w.Act(hunter.token, new FarmAction { action = "craft", recipe = "bow" }), "craft the hunting bow");
        Ok(w.Act(hunter.token, new FarmAction { action = "equip", item = "bow" }), "equip the bow");
        Assert.Equal("bow", w.Me(hunter.token).weapon);
        Ok(w.Act(hunter.token, new FarmAction { action = "craft", recipe = "bandage" }), "craft a bandage");

        var bran = NpcCatalog.Find("bran")!;
        w.Walk(hunter.token, bran.X, bran.Z, mate.token);
        Ok(w.Act(hunter.token, new FarmAction { action = "acceptQuest", questId = "wolvesAtTheEdge" }),
            "accept the wolf cull");

        foreach (var enemyId in new[] { 0, 1 })
        {
            var wolf = GameWorld.Enemy(enemyId);
            w.Walk(hunter.token, wolf.X, wolf.Z, mate.token);
            Fight(w, hunter.token, enemyId, "wolf");
            if (w.Me(hunter.token).health < 70)
            {
                Ok(w.Act(hunter.token, new FarmAction { action = "heal" }), "patch up between fights");
            }
        }

        var quest = w.Me(hunter.token).quests.Single(entry => entry.id == "wolvesAtTheEdge");
        Assert.True(quest.ready, "both wolves must count toward the cull");
        w.Walk(hunter.token, bran.X, bran.Z, mate.token);
        var coinsBefore = Coins(w, hunter.token);
        Ok(w.Act(hunter.token, new FarmAction { action = "turnInQuest", questId = "wolvesAtTheEdge" }),
            "turn the cull in");
        Assert.Equal(coinsBefore + 40, Coins(w, hunter.token));
        Assert.True(Count(w.Me(hunter.token), "hide") >= 2, "the pelts are the hunter's reward");
    }

    // The scripted hunter attacks until the rule reports a kill, healing between rounds; the same
    // loop a player runs with the E key, including its refusal messages.
    private static void Fight(TestWorld w, string token, int enemyId, string expects)
    {
        for (var round = 0; round < 60; round++)
        {
            w.Clock.Advance(CombatRules.SwingMs / 1000.0 + .05);
            var reply = w.Act(token, new FarmAction { action = "attack", enemyId = enemyId });
            if (reply.ok && reply.message.Contains("Defeated", StringComparison.Ordinal)) return;
            if (reply.ok && reply.message.Contains("felled", StringComparison.Ordinal)) return;
            if (!reply.ok && reply.message.Contains("already down", StringComparison.Ordinal)) return;
            if (w.Me(token).health <= 25)
            {
                var heal = w.Act(token, new FarmAction { action = "heal" });
                if (!heal.ok) Assert.Fail("The hunter is wounded with no way to heal: " + heal.message);
            }
        }
        Assert.Fail("The " + expects + " never went down.");
    }

    [Fact]
    public void A_grown_hunter_fights_through_to_the_ruined_warden()
    {
        var w = new TestWorld();
        var hunter = w.Player("Hunter");
        Ok(w.Act(hunter.token, new FarmAction { action = "eat", item = "crop" }),
            "touch the world so the profile is written");

        // The boss test starts from the gear a hunter would actually reach it with, so the fight
        // measures the combat rules rather than the twenty minutes of gathering that lead here.
        SeedForBoss(w, "Hunter");
        w.Restart();
        var token = w.Player("Hunter").token;

        // Reach the ruins, take the task from Sister Ada, then walk in to the boss.
        var ada = NpcCatalog.Find("ada")!;
        w.Walk(token, ada.X, ada.Z);
        Ok(w.Act(token, new FarmAction { action = "acceptQuest", questId = "wardenOfTheRuins" }),
            "Sister Ada's task must be available to a hunter who has culled the wolves");

        var warden = GameWorld.Enemy(7);
        w.Walk(token, warden.X, warden.Z);
        var coinsBefore = Coins(w, token);
        Fight(w, token, enemyId: 7, "Ruined Warden");
        Assert.True(Count(w.Me(token), "relic") >= 3, "the warden drops relics");
        Assert.Equal(coinsBefore + 120, Coins(w, token));
    }

    // Puts the profile into the state a hunter reaches the ruins with: weapon, armour and enough
    // medicine to outlast a boss, plus the prerequisite cull already completed.
    private static void SeedForBoss(TestWorld w, string name)
    {
        var data = w.Store.Peek();
        Assert.NotNull(data);
        var profile = data!.Profiles[name] with
        {
            Weapon = "greatsword",
            Armor = "plateArmor",
            Tool = "axe",
            Items = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["greatsword"] = 1,
                ["plateArmor"] = 1,
                ["axe"] = 1,
                ["bandage"] = 12
            },
            Quests = new Dictionary<string, QuestProgress>(StringComparer.Ordinal)
            {
                ["wolvesAtTheEdge"] = new QuestProgress { Status = QuestStatus.Completed }
            }
        };
        w.Store.Save(data with
        {
            Profiles = new Dictionary<string, ProfileData>(data.Profiles, StringComparer.Ordinal)
            {
                [name] = profile
            }
        });
    }
}
