using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// The newcomer guide: one goal at a time, met by the action that names it, in any order, saved
// with the action and never taught twice.
public sealed class GuideTests
{
    [Fact]
    public void A_newcomer_starts_with_sowing_and_is_pointed_at_a_bed()
    {
        var world = new TestWorld();
        var me = world.Player("Iris");
        var player = world.Me(me.token);
        Assert.Equal("sow", player.guideStep);
        Assert.Equal(0, player.guideIndex);
        Assert.Equal(Guide.Steps.Length, player.guideCount);
        Assert.True(player.hasGuideTarget);
        var bed = world.Snapshot(me.token).plots.First(plot => plot.stage == "empty");
        Assert.Equal(bed.x, player.guideX);
        Assert.Equal(bed.z, player.guideZ);
    }

    [Fact]
    public void Planting_meets_the_first_goal_rewards_it_and_names_the_next()
    {
        var world = new TestWorld();
        var me = world.Player("Iris");
        world.Walk(me.token, 0, 0);
        var before = world.Me(me.token).xp;

        var reply = world.Act(me.token, "plant");

        Assert.True(reply.ok);
        Assert.Contains("Next: Water the seedling", reply.message);
        var player = world.Me(me.token);
        Assert.Equal("tend", player.guideStep);
        Assert.Equal(before + Guide.StepXp, player.xp);
        // The goal is saved with the action, not held in the session.
        Assert.Contains("sow", world.Store.Peek()!.Profiles["Iris"].Guide!);
    }

    [Fact]
    public void A_goal_met_early_is_not_taught_again_and_is_never_paid_twice()
    {
        var world = new TestWorld();
        var me = world.Player("Iris");
        world.Walk(me.token, 0, 0);
        world.Grow(me.token, 1);
        var afterOne = world.Me(me.token).xp;
        world.Grow(me.token, 1);

        var player = world.Me(me.token);
        // Sowing, tending and reaping are all met; the next lesson is foraging, which was skipped.
        Assert.Equal("forage", player.guideStep);
        Assert.Equal(afterOne, player.xp);
        Assert.DoesNotContain("Next:", world.Act(me.token, "plant", 1).message);
    }

    [Fact]
    public void Meeting_Mira_points_at_where_her_day_has_put_her()
    {
        var profile = ProfileData.Create("Iris", 0) with
        {
            Guide = Guide.Steps.TakeWhile(step => step.Id != "meet").Select(step => step.Id).ToList()
        };
        var step = Guide.Current(profile)!;
        Assert.Equal("meet", step.Id);
        var mira = NpcCatalog.Find("mira")!;
        var night = WorldClock.At(0, (long)(WorldClock.DaySeconds * 1000 * 23.0 / 24.0));
        var target = Guide.Target(step, new FarmData().Normalize(0), night)!.Value;
        var post = Rhythm.Stage(mira, night);
        Assert.Equal(post.X, target.X);
        Assert.Equal(post.Z, target.Z);
        Assert.NotEqual(mira.X, target.X);
    }

    [Fact]
    public void Finishing_every_goal_says_goodbye_and_stops_pointing()
    {
        var profile = ProfileData.Create("Iris", 0) with
        {
            Guide = Guide.Steps.Select(step => step.Id).ToList()
        };
        Assert.Null(Guide.Current(profile));

        var world = new TestWorld();
        world.Store.Save(new FarmData
        {
            Profiles = new Dictionary<string, ProfileData>(StringComparer.Ordinal) { ["Iris"] = profile }
        }.Normalize(0));
        world.Restart();
        var again = world.Player("Iris");
        var player = world.Me(again.token);
        Assert.Equal(string.Empty, player.guideStep);
        Assert.Equal(Guide.Finished, player.guideText);
        Assert.False(player.hasGuideTarget);
    }

    [Fact]
    public void A_farmer_from_before_the_guide_is_not_sent_back_to_school()
    {
        var veteran = ProfileData.Create("Old Tom", 0) with { Guide = null, Xp = 400 };
        Assert.Null(Guide.Current(veteran));
        var blank = ProfileData.Create("New Nan", 0) with { Guide = null };
        Assert.Equal("sow", Guide.Current(blank)!.Id);
    }

    [Fact]
    public void Guide_progress_survives_a_restart_on_disk()
    {
        using var temp = new TempSave();
        using (var store = new FileFarmStore(temp.SavePath))
        {
            var clock = new FakeClock();
            var farm = new FarmService(clock, store, 1);
            var joined = TestWorld.Good(farm.Join(new JoinRequest { name = "Seedling" }));
            // The newcomer arrives south of the beds; walk north to plot 1 at the farm's centre.
            var z = joined.farm.players.Single().z;
            for (var step = 0; step < 200 && z < -.3f; step++)
            {
                clock.Advance(.05);
                z = TestWorld.Good(farm.Move(joined.token, new MoveRequest { x = 0, z = 1 })).players.Single().z;
            }
            var reply = TestWorld.Good(farm.Act(joined.token, new FarmAction
            {
                commandId = Guid.NewGuid().ToString(), action = "plant", plotId = 1
            }));
            Assert.True(reply.ok, reply.message);
        }
        using var reopened = new FileFarmStore(temp.SavePath);
        var restarted = new FarmService(new FakeClock(), reopened, 1);
        var again = TestWorld.Good(restarted.Join(new JoinRequest { name = "Seedling" }));
        Assert.Equal("tend", again.farm.players.Single().guideStep);
    }
}
