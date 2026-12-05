using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// A player whose needs ran out collapses on their next command. The collapse is kept even when
// that command is refused: before, the refusal rolled the revival back, so every later command
// collapsed again and nothing the player tried could ever succeed.
public sealed class CollapseTests
{
    // A drink at the well stores the profile; four hours with nothing to eat or drink after it
    // empties every need and then the health bar, which the next command finds.
    private static void Starve(TestWorld w, string t)
    {
        w.Walk(t, 0f, 30f, t);
        Assert.True(w.Act(t, "drink").ok);
        w.Advance(5 * 60 * 60, t);
    }

    [Fact]
    public void A_refused_command_still_keeps_the_collapse()
    {
        var w = new TestWorld();
        var t = w.Player("Starver").token;
        Starve(w, t);

        var first = w.Act(t, "work");
        Assert.False(first.ok);
        Assert.StartsWith("You collapsed", first.message);

        var me = w.Me(t);
        Assert.Equal(60, me.health);
        Assert.Equal(GameWorld.Spawn.X, me.x, 3);
        Assert.Equal(GameWorld.Spawn.Z, me.z, 3);

        var second = w.Act(t, "work");
        Assert.False(second.ok);
        Assert.DoesNotContain("collapsed", second.message);
    }

    [Fact]
    public void A_collapse_survives_a_restart()
    {
        var w = new TestWorld();
        var t = w.Player("Starver").token;
        Starve(w, t);
        Assert.StartsWith("You collapsed", w.Act(t, "work").message);

        w.Restart();
        var again = w.Player("Starver").token;
        Assert.DoesNotContain("collapsed", w.Act(again, "work").message);
    }
}
