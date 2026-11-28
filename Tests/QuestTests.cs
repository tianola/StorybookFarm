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
        Walk(farm, clock, token, 9, 64);
        return (farm, token);
    }

    private static void Walk(FarmService farm, FakeClock clock, string token, float x, float z)
    {
        for (var step = 0; step < 200; step++)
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
