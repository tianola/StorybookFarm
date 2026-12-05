using System.Text.Json;
using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

public sealed class QuestTests
{
    private static ActionReply Do(TestWorld world, string token, string action,
        Action<FarmAction>? configure = null)
    {
        var command = new FarmAction { commandId = Guid.NewGuid().ToString(), action = action };
        configure?.Invoke(command);
        return TestWorld.Good(world.Farm.Act(token, command));
    }

    [Fact]
    public void Snapshot_carries_npcs_and_quest_definitions_for_the_client()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        var farm = w.Snapshot(token);
        Assert.Equal(NpcCatalog.All.Length, farm.npcs.Length);
        var mira = farm.npcs.Single(npc => npc.id == "mira");
        Assert.Equal("Herbs for Mira", mira.questTitle);
        Assert.Contains("Wild berries x5", mira.questObjective);
        Assert.Contains("Baked bread x1", mira.questReward);
        Assert.Contains("25 coins", mira.questReward);
        Assert.Equal(3.4f, NpcCatalog.TalkRadius);
    }

    [Fact]
    public void Pinewood_expedition_only_counts_the_marked_far_stand()
    {
        var w = new TestWorld();
        var saved = new FarmData();
        var profile = ProfileData.Create("Iris", w.Clock.GetUtcNow().ToUnixTimeMilliseconds()) with
        {
            Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["axe"] = 1 }
        };
        w.Store.Save(saved with
        {
            Profiles = new Dictionary<string, ProfileData>(StringComparer.Ordinal) { ["Iris"] = profile }
        });
        w.Restart();
        var token = w.Player("Iris").token;

        w.Walk(token, -32, 218);
        var pinekeeper = w.Snapshot(token).npcs.Single(npc => npc.id == "pinekeeper");
        Assert.Equal("heartwoodForTamsin", pinekeeper.questId);
        var accepted = Do(w, token, "acceptQuest", action => action.questId = pinekeeper.questId);
        Assert.True(accepted.ok, accepted.message);

        // Ordinary timber elsewhere in the valley cannot satisfy a map expedition.
        w.Walk(token, -13, -4);
        var localWood = Do(w, token, "gather", action => action.nodeId = 2);
        Assert.True(localWood.ok, localWood.message);
        var afterLocal = w.Me(token).quests.Single(quest => quest.id == "heartwoodForTamsin");
        Assert.Equal("Heartwood from the north stand 0/2", afterLocal.progress);

        w.Walk(token, -34, 220);
        var heartwood = Do(w, token, "gather", action => action.nodeId = 30);
        Assert.True(heartwood.ok, heartwood.message);
        var ready = w.Me(token).quests.Single(quest => quest.id == "heartwoodForTamsin");
        Assert.True(ready.ready);
        Assert.Contains("Heartwood from the north stand 2/2", ready.progress);

        w.Walk(token, -32, 218);
        var coins = w.Snapshot(token).coins;
        var turnedIn = Do(w, token, "turnInQuest", action => action.questId = "heartwoodForTamsin");
        Assert.True(turnedIn.ok, turnedIn.message);
        Assert.Equal(coins + 55, turnedIn.farm.coins);
        Assert.Contains(turnedIn.farm.players.Single().items, item => item.item == "bandage");
    }

    [Theory]
    [InlineData("ferryman", "clearTheMarshChannel", 35, 1, "fiber", 4, 60)]
    [InlineData("prospector", "ironFromDustbreak", 38, 15, "pickaxe", 2, 75)]
    // The four regions that only just got a voice: each giver stands in its own region and its
    // task names one node there, so the same item gathered elsewhere never counts.
    [InlineData("tidewatcher", "theTideflatsHaul", 16, 34, "rod", 1, 55)]
    [InlineData("willa", "stoneForTheSheepfold", 26, 3, "stone", 2, 40)]
    [InlineData("corin", "pinesForThePass", 19, 2, "axe", 3, 70)]
    [InlineData("delver", "lightForTheGrotto", 13, 15, "pickaxe", 1, 70)]
    public void Far_region_expedition_requires_its_marked_node_and_pays_on_return(
        string npcId, string questId, int nodeId, int alternateNode, string tool, int required, int reward)
    {
        var w = new TestWorld();
        var profile = ProfileData.Create("Iris", w.Clock.GetUtcNow().ToUnixTimeMilliseconds()) with
        {
            Items = new Dictionary<string, int>(StringComparer.Ordinal) { [tool] = 1 },
            // The arcs are chains: the step before this one is already behind the player.
            Quests = QuestCatalog.Find(questId)!.PrerequisiteId is { } before
                ? new Dictionary<string, QuestProgress>(StringComparer.Ordinal)
                    { [before] = new() { Status = QuestStatus.Completed } }
                : new Dictionary<string, QuestProgress>(StringComparer.Ordinal)
        };
        var saved = new FarmData();
        w.Store.Save(saved with
        {
            Profiles = new Dictionary<string, ProfileData>(StringComparer.Ordinal) { ["Iris"] = profile }
        });
        w.Restart();
        var token = w.Player("Iris").token;
        var npc = w.Snapshot(token).npcs.Single(entry => entry.id == npcId);
        w.Walk(token, npc.x, npc.z);
        Assert.True(Do(w, token, "acceptQuest", action => action.questId = questId).ok);

        var other = GameWorld.Node(alternateNode);
        w.Walk(token, other.X, other.Z);
        Assert.True(Do(w, token, "gather", action => action.nodeId = alternateNode).ok);
        Assert.Equal(0, QuestRules.Count(
            w.Store.Peek()!.Profiles["Iris"].Quests[questId], QuestCatalog.Find(questId)!.Objectives[0]));

        var node = GameWorld.Node(nodeId);
        w.Walk(token, node.X, node.Z);
        var gathered = Do(w, token, "gather", action => action.nodeId = nodeId);
        Assert.True(gathered.ok, gathered.message);
        Assert.True(QuestRules.Count(w.Store.Peek()!.Profiles["Iris"].Quests[questId],
            QuestCatalog.Find(questId)!.Objectives[0]) >= required);
        Assert.True(gathered.farm.players.Single().quests.Single(quest => quest.id == questId).ready);
        w.Walk(token, npc.x, npc.z);
        var coins = w.Snapshot(token).coins;
        var returned = Do(w, token, "turnInQuest", action => action.questId = questId);
        Assert.True(returned.ok, returned.message);
        Assert.Equal(coins + reward, returned.farm.coins);
    }

    [Fact]
    public void A_quest_must_be_accepted_next_to_its_giver_and_only_once()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        var far = Do(w, token, "acceptQuest", action => action.questId = "herbsForMira");
        Assert.False(far.ok);
        Assert.Contains("Mira", far.message);

        w.Walk(token, -10, 29);
        var accepted = Do(w, token, "acceptQuest", action => action.questId = "herbsForMira");
        Assert.True(accepted.ok, accepted.message);
        var quest = accepted.farm.players.Single().quests.Single();
        Assert.Equal("active", quest.status);
        Assert.Equal("Wild berries 0/5", quest.progress);
        Assert.False(Do(w, token, "acceptQuest", action => action.questId = "herbsForMira").ok);
    }

    [Fact]
    public void Gathering_advances_only_active_quests_and_turn_in_pays_exactly_once()
    {
        var w = new TestWorld();
        var token = w.Player("Iris").token;
        // Waiting out a node's respawn idles the session out, exactly like a real server, so the
        // player leaves and rejoins between gathers.
        void WaitForRespawn()
        {
            Assert.Equal(200, w.Farm.Leave(token).StatusCode);
            w.Clock.Advance(46);
            token = w.Player("Iris").token;
        }

        // Berries gathered before the quest exists must not count.
        w.Walk(token, -9, 10);
        Assert.True(Do(w, token, "gather", action => action.nodeId = 0).ok);
        WaitForRespawn();

        w.Walk(token, -10, 29);
        Assert.True(Do(w, token, "acceptQuest", action => action.questId = "herbsForMira").ok);
        w.Walk(token, -9, 10);
        var first = Do(w, token, "gather", action => action.nodeId = 0);
        Assert.True(first.ok, first.message);
        Assert.Equal("Wild berries 2/5", first.farm.players.Single().quests.Single().progress);

        WaitForRespawn();
        w.Walk(token, -9, 10);
        Assert.True(Do(w, token, "gather", action => action.nodeId = 0).ok);
        w.Walk(token, -10, 29);
        var early = Do(w, token, "turnInQuest", action => action.questId = "herbsForMira");
        Assert.False(early.ok);
        Assert.Contains("Not finished", early.message);

        w.Walk(token, -9, 10);
        WaitForRespawn();
        w.Walk(token, -9, 10);
        Assert.True(Do(w, token, "gather", action => action.nodeId = 0).ok);
        w.Walk(token, -10, 29);

        var coins = w.Snapshot(token).coins;
        var done = Do(w, token, "turnInQuest", action => action.questId = "herbsForMira");
        Assert.True(done.ok, done.message);
        Assert.Equal(coins + 25, done.farm.coins);
        Assert.Contains(done.farm.players.Single().items, slot => slot.item == "bread" && slot.count == 1);
        var quest = done.farm.players.Single().quests.Single();
        Assert.Equal("completed", quest.status);
        Assert.True(quest.ready == false);
        Assert.False(Do(w, token, "turnInQuest", action => action.questId = "herbsForMira").ok);
    }

    [Fact]
    public void Quest_progress_survives_leaving_and_rejoining()
    {
        var w = new TestWorld();
        var token = w.Player("Iris").token;
        w.Walk(token, -10, 29);
        Assert.True(Do(w, token, "acceptQuest", action => action.questId = "herbsForMira").ok);
        w.Walk(token, -9, 10);
        Assert.True(Do(w, token, "gather", action => action.nodeId = 0).ok);
        Assert.Equal(200, w.Farm.Leave(token).StatusCode);

        var rejoined = w.Player("Iris");
        var quest = rejoined.farm.players.Single().quests.Single();
        Assert.Equal("active", quest.status);
        Assert.Equal("Wild berries 2/5", quest.progress);
    }

    [Fact]
    public void Quest_state_round_trips_through_the_save_file()
    {
        using var temp = new TempSave();
        var clock = new FakeClock();
        string token;
        using (var store = new FileFarmStore(temp.SavePath))
        {
            var farm = new FarmService(clock, store, 1);
            token = TestWorld.Good(farm.Join(new JoinRequest { name = "Iris" })).token;
            Walk(farm, clock, token, -10, 29);
            var accepted = TestWorld.Good(farm.Act(token, new FarmAction
            {
                commandId = Guid.NewGuid().ToString(), action = "acceptQuest", questId = "herbsForMira"
            }));
            Assert.True(accepted.ok, accepted.message);
        }
        using var reload = new FileFarmStore(temp.SavePath);
        var restarted = new FarmService(clock, reload, 1);
        var joined = TestWorld.Good(restarted.Join(new JoinRequest { name = "Iris" }));
        var quest = joined.farm.players.Single().quests.Single();
        Assert.Equal("herbsForMira", quest.id);
        Assert.Equal("active", quest.status);
        Assert.Equal("Wild berries 0/5", quest.progress);
    }

    [Fact]
    public void A_prerequisite_quest_blocks_the_next_offer_until_it_is_completed()
    {
        var blocked = SeededWorld(prerequisiteDone: false);
        var denied = TestWorld.Good(blocked.farm.Act(blocked.token, new FarmAction
        {
            commandId = Guid.NewGuid().ToString(), action = "acceptQuest", questId = "wardenOfTheRuins"
        }));
        Assert.False(denied.ok);
        Assert.Contains("Wolves at the Edge", denied.message);

        var allowed = SeededWorld(prerequisiteDone: true);
        var accepted = TestWorld.Good(allowed.farm.Act(allowed.token, new FarmAction
        {
            commandId = Guid.NewGuid().ToString(), action = "acceptQuest", questId = "wardenOfTheRuins"
        }));
        Assert.True(accepted.ok, accepted.message);
        Assert.Contains(accepted.farm.players.Single().quests, quest => quest.id == "wardenOfTheRuins");
    }

    private static (FarmService farm, string token) SeededWorld(bool prerequisiteDone)
    {
        var now = DateTimeOffset.FromUnixTimeMilliseconds(1_800_000_000_000).ToUnixTimeMilliseconds();
        var prerequisite = QuestCatalog.Find("wolvesAtTheEdge")!;
        var profile = ProfileData.Create("Ada", now);
        if (prerequisiteDone)
            profile = QuestRules.Complete(QuestRules.Accept(profile, prerequisite, now), prerequisite, now);
        var store = new MemoryStore();
        store.Save(new FarmData().Normalize(now) with
        {
            Profiles = new Dictionary<string, ProfileData>(StringComparer.Ordinal) { ["Ada"] = profile }
        });
        var clock = new FakeClock();
        var farm = new FarmService(clock, store, 1);
        var token = TestWorld.Good(farm.Join(new JoinRequest { name = "Ada" })).token;
        Walk(farm, clock, token, 210, 29);
        return (farm, token);
    }

    private static void Walk(FarmService farm, FakeClock clock, string token, float x, float z)
    {
        for (var step = 0; step < 600; step++)
        {
            var player = TestWorld.Good(farm.GetFarm(token)).players.Single();
            double dx = x - player.x, dz = z - player.z;
            var distance = Math.Sqrt(dx * dx + dz * dz);
            if (distance < 0.001) return;
            clock.Advance(Math.Min(0.25, distance / 3.5));
            TestWorld.Good(farm.Move(token, new MoveRequest
            {
                x = (float)(dx / distance), z = (float)(dz / distance)
            }));
        }
        Assert.Fail("Server movement failed to reach the test destination.");
    }

    [Fact]
    public void Unknown_quest_ids_and_missing_ids_are_rejected_as_bad_requests()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        var missing = w.Farm.Act(token, new FarmAction
        {
            commandId = Guid.NewGuid().ToString(), action = "acceptQuest"
        });
        Assert.Equal(400, missing.StatusCode);
        var unknown = w.Farm.Act(token, new FarmAction
        {
            commandId = Guid.NewGuid().ToString(), action = "acceptQuest", questId = "notAQuest"
        });
        Assert.Equal(400, unknown.StatusCode);
    }

    [Fact]
    public void Quest_snapshot_serialises_with_unity_field_names()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        w.Walk(token, -10, 29);
        Assert.True(Do(w, token, "acceptQuest", action => action.questId = "herbsForMira").ok);
        var json = JsonSerializer.Serialize(w.Snapshot(token), new JsonSerializerOptions { IncludeFields = true });
        Assert.Contains("\"npcs\"", json);
        Assert.Contains("\"questId\":\"herbsForMira\"", json);
        Assert.Contains("\"quests\"", json);
        Assert.Contains("\"progress\":\"Wild berries 0/5\"", json);
    }
}
