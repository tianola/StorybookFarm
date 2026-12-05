using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

public sealed class SessionMovementTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("12345678901234567")]
    [InlineData("Bad\nName")]
    [InlineData("\u202EAnna")]
    [InlineData("Jo\uFEFFhn")]
    [InlineData("A\uFFF0")]
    [InlineData("Line\u2028Break")]
    public void Invalid_names_are_rejected(string? name)
    {
        var w = new TestWorld();
        Assert.Equal(400, w.Farm.Join(new JoinRequest { name = name }).StatusCode);
    }

    [Theory]
    [InlineData("Άννα")]
    [InlineData("🌻Sunny")]
    [InlineData("Zoë")]
    public void Printable_unicode_names_are_accepted(string name)
    {
        var w = new TestWorld();
        Assert.Equal(200, w.Farm.Join(new JoinRequest { name = name }).StatusCode);
    }

    [Fact]
    public void Four_player_limit_expiry_and_leave_preserve_other_session_and_farm()
    {
        var w = new TestWorld();
        var a = w.Player("A");
        var b = w.Player("B");
        w.Player("C");
        w.Player("D");
        Assert.Equal(409, w.Farm.Join(new JoinRequest { name = "E" }).StatusCode);
        w.Walk(a.token, 0, 0);
        Assert.True(w.Act(a.token, "plant").ok);
        Assert.Equal(200, w.Farm.Leave(a.token).StatusCode);
        Assert.Equal(401, w.Farm.GetFarm(a.token).StatusCode);
        Assert.Equal(5, w.Snapshot(b.token).seeds);
        w.Player("E");
        w.Clock.Advance(PlayerSession.IdleSeconds - 1);
        w.Snapshot(b.token);
        w.Clock.Advance(1);
        Assert.Single(w.Snapshot(b.token).players);
        Assert.Equal(401, w.Farm.GetFarm("unknown").StatusCode);
        Assert.Equal(200, w.Farm.Join(new JoinRequest { name = "F" }).StatusCode);
        w.Clock.Advance(PlayerSession.IdleSeconds);
        Assert.Equal(401, w.Farm.GetFarm(b.token).StatusCode);
    }

    [Fact]
    public void Valid_action_activity_keeps_session_alive_without_movement()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        w.Clock.Advance(PlayerSession.IdleSeconds - 1);
        Assert.False(w.Act(token, "plant").ok);
        w.Clock.Advance(PlayerSession.IdleSeconds - 1);
        Assert.Equal(200, w.Farm.GetFarm(token).StatusCode);
    }

    [Fact]
    public void Rejoin_after_idle_evicts_the_stale_session_and_fresh_token_works()
    {
        var w = new TestWorld();
        var gone = w.Player("Nova");
        w.Walk(gone.token, 1, 0);
        // Old token is still parked but quiet: the client lost its wire and stopped heartbeating.
        w.Clock.Advance(PlayerSession.ReclaimSeconds);
        var again = TestWorld.Good(w.Farm.Join(new JoinRequest { name = "Nova" }));
        Assert.NotEqual(gone.token, again.token);
        // The evicted token is dead; the new one owns the name and sees the reclaiming player.
        var p = Assert.Single(again.farm.players);
        Assert.Equal("Nova", p.name);
        w.Clock.Advance(0.1);
        Assert.Equal(200, w.Farm.GetFarm(again.token).StatusCode);
        Assert.Equal(401, w.Farm.GetFarm(gone.token).StatusCode);
    }

    [Fact]
    public void Rejoin_while_the_same_name_is_still_active_is_refused_not_stolen()
    {
        var w = new TestWorld();
        var live = w.Player("Spark");
        w.Walk(live.token, 0, 0);
        w.Clock.Advance(PlayerSession.ReclaimSeconds - 1);
        var stolen = w.Farm.Join(new JoinRequest { name = "Spark" });
        Assert.Equal(409, stolen.StatusCode);
        // The live session is untouched and still works.
        Assert.Equal(200, w.Farm.GetFarm(live.token).StatusCode);
    }

    [Fact]
    public void Movement_normalizes_diagonal_caps_elapsed_and_polling_does_not_reset_clock()
    {
        var w = new TestWorld();
        var join = w.Player();
        w.Clock.Advance(0.1);
        w.Snapshot(join.token);
        w.Clock.Advance(0.1);
        var moved = TestWorld.Good(w.Farm.Move(join.token, new MoveRequest { x = 1, z = 1 }));
        var p = Assert.Single(moved.players);
        Assert.InRange(p.x, 0.49497f, 0.49498f);
        Assert.InRange(p.z, -7.50503f, -7.50502f);
        Assert.Equal(45, p.yaw);
        w.Clock.Advance(5);
        p = Assert.Single(TestWorld.Good(w.Farm.Move(join.token, new MoveRequest { x = 1000, z = 0 })).players);
        Assert.InRange(p.x, 1.36997f, 1.36998f);
        Assert.Equal(90, p.yaw);
        var burst = TestWorld.Good(w.Farm.Move(join.token, new MoveRequest { x = 1, z = 0 }));
        Assert.Equal(p.x, burst.players[0].x);
    }

    [Fact]
    public void The_village_pond_blocks_a_walk_through_water_but_allows_shoreline_travel()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        w.Walk(token, 21f, 28f);
        for (var i = 0; i < 12; i++)
        {
            w.Clock.Advance(.25);
            var player = TestWorld.Good(w.Farm.Move(token, new MoveRequest { x = 1 })).players.Single();
            var distance = Math.Sqrt(Math.Pow(player.x - 29f, 2) + Math.Pow(player.z - 28f, 2));
            Assert.True(distance >= 7.84, $"Player entered the pond at ({player.x}, {player.z}).");
        }
        var againstBank = w.Me(token);
        Assert.InRange(againstBank.x, 21f, 21.17f);
        for (var i = 0; i < 8; i++)
        {
            w.Clock.Advance(.25);
            TestWorld.Good(w.Farm.Move(token, new MoveRequest { x = 1, z = 1 }));
        }
        var alongBank = w.Me(token);
        Assert.True(alongBank.z > againstBank.z + 2f);
        Assert.True(Math.Sqrt(Math.Pow(alongBank.x - 29f, 2) + Math.Pow(alongBank.z - 28f, 2)) >= 7.84);
    }

    [Fact]
    public void Pond_collision_sweeps_the_whole_step_instead_of_checking_only_its_end()
    {
        WorldCollision.WalkAroundPond(15f, 28f, 30f, 0f, out var x, out var z);
        Assert.InRange(x, 21.14f, 21.17f);
        Assert.Equal(28f, z);
    }

    [Fact]
    public void Movement_is_bounded_handles_huge_finite_axes_and_zero_input()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        FarmSnapshot state = w.Snapshot(token);
        // Walking the diagonal covers WorldBounds.Half on each axis in Half / (3.5 * 0.25 / sqrt 2)
        // steps; the loops take the long way with room to spare so the clamp, not the budget, ends them.
        var corner = (int)(WorldBounds.Half / (3.5 * 0.25 / Math.Sqrt(2)) + 40);
        for (var i = 0; i < corner; i++)
        {
            w.Clock.Advance(0.25);
            state = TestWorld.Good(w.Farm.Move(token, new MoveRequest { x = float.MaxValue, z = float.MaxValue }));
        }
        Assert.Equal(WorldBounds.Half, state.players[0].x);
        Assert.Equal(WorldBounds.Half, state.players[0].z);
        for (var i = 0; i < corner * 2; i++)
        {
            w.Clock.Advance(0.25);
            state = TestWorld.Good(w.Farm.Move(token, new MoveRequest { x = -1, z = -1 }));
        }
        Assert.Equal(-WorldBounds.Half, state.players[0].x);
        Assert.Equal(-WorldBounds.Half, state.players[0].z);
        var yaw = state.players[0].yaw;
        w.Clock.Advance(1);
        state = TestWorld.Good(w.Farm.Move(token, new MoveRequest()));
        Assert.Equal(-WorldBounds.Half, state.players[0].x);
        Assert.Equal(-WorldBounds.Half, state.players[0].z);
        Assert.Equal(yaw, state.players[0].yaw);
    }

    [Theory]
    [InlineData(float.NaN, 0)]
    [InlineData(0, float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity, 0)]
    public void Nonfinite_movement_cannot_mutate_or_keep_session_alive(float x, float z)
    {
        var w = new TestWorld();
        var token = w.Player().token;
        w.Clock.Advance(PlayerSession.IdleSeconds - 1);
        Assert.Equal(400, w.Farm.Move(token, new MoveRequest { x = x, z = z }).StatusCode);
        w.Clock.Advance(1);
        Assert.Equal(401, w.Farm.Move(token, new MoveRequest { x = 0, z = 1 }).StatusCode);
    }
}
