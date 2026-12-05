using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// M3 shared quests: in a co-op valley an objective advanced by one player also advances for the
// players who accepted the same quest, in the same transaction, and never past the objective.
public sealed class SocialQuestTests
{
    private static ActionReply Act(TestWorld w, string token, FarmAction action)
    {
        action.commandId = Guid.NewGuid().ToString();
        return TestWorld.Good(w.Farm.Act(token, action));
    }

    // The day's work is the second step of the first arc, so these players arrive having
    // already finished the berry errand before it.
    private static TestWorld SeededWorld()
    {
        var w = new TestWorld();
        var now = w.Clock.GetUtcNow().ToUnixTimeMilliseconds();
        var profiles = new Dictionary<string, ProfileData>(StringComparer.Ordinal);
        foreach (var name in new[] { "Anla", "Boro", "Cim" })
            profiles[name] = ProfileData.Create(name, now) with
            {
                Quests = new Dictionary<string, QuestProgress>(StringComparer.Ordinal)
                    { ["herbsForMira"] = new() { Status = QuestStatus.Completed } }
            };
        w.Store.Save(new FarmData() with { Profiles = profiles });
        w.Restart();
        return w;
    }

    private static ActionReply Accept(TestWorld w, string token, string questId) =>
        Act(w, token, new FarmAction { action = "acceptQuest", questId = questId });

    // The server drops a session that has been silent for 15 s, which a real client never allows
    // because it polls ten times a second; these wrappers keep the walking and the waiting
    // sessions in step through TestWorld's shared helpers.
    private static PlayerSnapshot Me(TestWorld w, string token) => w.Me(token);

    private static QuestSnapshot Quest(TestWorld w, string token, string questId) =>
        w.Me(token).quests.Single(quest => quest.id == questId);

    private static void Walk(TestWorld w, string token, float x, float z, params string[] keepAlive) =>
        w.Walk(token, x, z, keepAlive);

    private static void Advance(TestWorld w, double seconds, params string[] keepAlive) =>
        w.Advance(seconds, keepAlive);

    // The mayor stands at the village well and the office tower is a long walk away, which is
    // exactly the geometry a two-player errand has to survive.
    private static void TakeADaysWork(TestWorld w, string token, params string[] keepAlive)
    {
        Walk(w, token, 2.4f, 32.4f, keepAlive);
        Assert.True(Accept(w, token, "aDaysWork").ok);
        Walk(w, token, 60f, -57f, keepAlive);
    }

    [Fact]
    public void A_shift_taken_by_one_player_completes_the_quest_for_a_partner()
    {
        var w = SeededWorld();
        var anla = w.Player("Anla");
        var boro = w.Player("Boro");
        TakeADaysWork(w, anla.token, boro.token);
        TakeADaysWork(w, boro.token, anla.token);

        var work = Act(w, anla.token, new FarmAction { action = "work" });
        Assert.True(work.ok);
        Assert.Contains("Progress shared with 1 ally", work.message);

        var partner = Quest(w, boro.token, "aDaysWork");
        Assert.Equal("1/1", Objective(partner));
        Assert.True(partner.ready);
    }

    [Fact]
    public void Progress_is_not_shared_with_players_who_never_accepted_the_quest()
    {
        var w = SeededWorld();
        var anla = w.Player("Anla");
        var cim = w.Player("Cim");
        TakeADaysWork(w, anla.token, cim.token);
        Walk(w, cim.token, 60f, -57f, anla.token);

        Assert.True(Act(w, anla.token, new FarmAction { action = "work" }).ok);
        Assert.DoesNotContain(Me(w, cim.token).quests, quest => quest.id == "aDaysWork");
    }

    [Fact]
    public void A_full_objective_is_never_pushed_past_its_count()
    {
        var w = SeededWorld();
        var anla = w.Player("Anla");
        var boro = w.Player("Boro");
        TakeADaysWork(w, anla.token, boro.token);
        TakeADaysWork(w, boro.token, anla.token);
        Assert.True(Act(w, anla.token, new FarmAction { action = "work" }).ok);

        // The cooldown is the only thing stopping a second shift; clear it so the rule, not the
        // clock, is what this test measures.
        Advance(w, 121, anla.token, boro.token);
        Assert.True(Act(w, boro.token, new FarmAction { action = "work" }).ok);
        Assert.Equal("1/1", Objective(Quest(w, anla.token, "aDaysWork")));
    }

    [Fact]
    public void Shared_progress_survives_a_reload_so_the_save_is_the_transaction()
    {
        var w = SeededWorld();
        var anla = w.Player("Anla");
        var boro = w.Player("Boro");
        TakeADaysWork(w, anla.token, boro.token);
        TakeADaysWork(w, boro.token, anla.token);
        Assert.True(Act(w, anla.token, new FarmAction { action = "work" }).ok);

        // A restart drops the sessions but not the world, so the ally rejoins and reads the save.
        var reloaded = new FarmService(w.Clock, w.Store, 1);
        var rejoined = TestWorld.Good(reloaded.Join(new JoinRequest { name = "Boro" }));
        var partner = rejoined.farm.players.Single(p => p.name == "Boro").quests.Single(q => q.id == "aDaysWork");
        Assert.Equal("1/1", Objective(partner));
    }

    // "Completed shift 1/1" -> "1/1".
    private static string Objective(QuestSnapshot quest)
    {
        var first = quest.progress.Split("  ·  ")[0];
        return first[(first.LastIndexOf(' ') + 1)..];
    }
}
