using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

public sealed class StoryArcTests
{
    // The six arcs, each a prerequisite chain ending where the arc ends.
    public static readonly string[][] Arcs =
    {
        new[] { "herbsForMira", "aDaysWork", "firstBlade" },
        new[] { "heartwoodForTamsin", "pinesForThePass", "stoneForTheSheepfold" },
        new[] { "clearTheMarshChannel", "theTideflatsHaul" },
        new[] { "ironFromDustbreak", "lightForTheGrotto" },
        new[] { "wolvesAtTheEdge", "wardenOfTheRuins", "keyOfTheDepths", "vaultKeeper", "lightTheBeacon" },
        new[] { "dailyChore1", "dailyChore2", "dailyChore3" }
    };

    [Fact]
    public void Every_story_arc_chains_from_a_free_first_quest_through_its_prerequisites()
    {
        foreach (var arc in Arcs.Take(5))
        {
            Assert.Null(QuestCatalog.Find(arc[0])!.PrerequisiteId is null ? null : QuestCatalog.Find(arc[0])!.PrerequisiteId);
            for (var i = 1; i < arc.Length; i++)
                Assert.Equal(arc[i - 1], QuestCatalog.Find(arc[i])!.PrerequisiteId);
        }
        // Every non-daily quest has a living giver, and each giver only offers one quest at a time.
        foreach (var quest in QuestCatalog.All.Where(q => !q.Daily))
            Assert.Equal(quest.Id, NpcCatalog.Find(quest.GiverId)!.QuestId);
    }

    [Fact]
    public void Every_side_quest_teaches_one_system_through_a_single_objective_kind()
    {
        foreach (var quest in QuestCatalog.All)
            Assert.Single(quest.Objectives.Select(o => o.Kind).Distinct());
    }

    [Fact]
    public void Ruin_doors_stay_sealed_without_their_key()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        w.Walk(token, 215f, 36f);
        var refused = w.Try(token, new FarmAction { commandId = Guid.NewGuid().ToString(), action = "enter", interiorId = "ruindepths1" });
        Assert.False(refused.ok);
        Assert.Contains("sealed", refused.message);
    }

    [Fact]
    public void The_ruin_arc_completes_from_the_warden_to_the_final_beacon()
    {
        var w = new TestWorld();
        var now = w.Clock.GetUtcNow().ToUnixTimeMilliseconds();
        var profile = ProfileData.Create("Iris", now) with
        {
            Weapon = "greatsword",
            Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["pickaxe"] = 1, ["greatsword"] = 1, ["bandage"] = 60 },
            Quests = new Dictionary<string, QuestProgress>(StringComparer.Ordinal)
            {
                ["wolvesAtTheEdge"] = new() { Status = QuestStatus.Completed },
                ["wardenOfTheRuins"] = new() { Status = QuestStatus.Completed }
            }
        };
        w.Store.Save(new FarmData() with
        {
            Profiles = new Dictionary<string, ProfileData>(StringComparer.Ordinal) { ["Iris"] = profile }
        });
        w.Restart();
        var token = w.Player("Iris").token;

        // Keep health topped up: the test is about the chain, not about surviving the keeper.
        void Heal() { for (var i = 0; i < 4; i++) w.Try(token, new FarmAction { commandId = Guid.NewGuid().ToString(), action = "heal" }); }
        ActionReply Do(string action, Action<FarmAction>? c = null)
        {
            var a = new FarmAction { commandId = Guid.NewGuid().ToString(), action = action };
            c?.Invoke(a);
            return w.Try(token, a);
        }
        void Accept(string id) { var r = Do("acceptQuest", a => a.questId = id); Assert.True(r.ok, r.message); }
        void TurnIn(string id) { var r = Do("turnInQuest", a => a.questId = id); Assert.True(r.ok, r.message); }
        void Slay(int enemyId)
        {
            for (var i = 0; i < 40; i++)
            {
                Heal();
                w.Clock.Advance(CombatRules.SwingMs / 1000.0 + .05);
                var r = Do("attack", a => a.enemyId = enemyId);
                if (r.ok && r.message.StartsWith("Defeated") || r.message.StartsWith("You felled")) return;
                Assert.True(r.ok, r.message);
            }
            Assert.Fail("enemy " + enemyId + " never fell");
        }

        // Level 0: the key quest, gathered from the ruined seam.
        w.Walk(token, 214f, 33f);
        Accept("keyOfTheDepths");
        w.Walk(token, 213f, 27f);
        for (var i = 0; i < 2; i++)
        {
            var g = Do("gather", a => a.nodeId = 23);
            Assert.True(g.ok, g.message);
            w.Advance(130, token);
        }
        w.Walk(token, 214f, 33f);
        TurnIn("keyOfTheDepths");
        Assert.Contains(w.Me(token).items, s => s.item == "ruinKey");

        // Level 1: the Vault Keeper and its ember key.
        w.Walk(token, 215f, 36f);
        Assert.True(Do("enter", a => a.interiorId = "ruindepths1").ok);
        w.Walk(token, 605f, -1f);
        Accept("vaultKeeper");
        w.Walk(token, 608f, -1f);
        Slay(8);
        w.Walk(token, 605f, -1f);
        TurnIn("vaultKeeper");
        Assert.Contains(w.Me(token).items, s => s.item == "emberKey");
        Assert.True(Do("exitInterior").ok);

        // Level 2: two shades and the beacon.
        w.Walk(token, 217f, 21f);
        Assert.True(Do("enter", a => a.interiorId = "ruindepths2").ok);
        w.Walk(token, 631f, -1f);
        Accept("lightTheBeacon");
        w.Walk(token, 634f, 0f);
        Slay(9);
        Slay(10);
        w.Walk(token, 631f, -1f);
        TurnIn("lightTheBeacon");
        Assert.Equal("completed", w.Me(token).quests.Single(q => q.id == "lightTheBeacon").status);
    }
}
