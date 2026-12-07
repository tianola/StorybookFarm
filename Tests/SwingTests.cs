using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// Duel model (2026-12-07): the beast's retaliation used to dominate the damage a player took,
// so a swing now takes SwingMs and the answering blow is a quarter of the old size.
public sealed class SwingTests
{
    private static ActionReply Attack(TestWorld w, string token) =>
        TestWorld.Good(w.Farm.Act(token, new FarmAction
        {
            commandId = Guid.NewGuid().ToString(), action = "attack", enemyId = 0
        }));

    [Fact]
    public void A_second_swing_inside_the_recovery_is_refused_and_costs_nothing()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        var wolf = GameWorld.Enemy(0);
        w.Walk(token, wolf.X, wolf.Z);
        w.Clock.Advance(CombatRules.SwingMs / 1000.0 + .05);
        var first = Attack(w, token);
        Assert.True(first.ok, first.message);
        var hp = first.farm.players.Single().health;
        var wolfHp = first.farm.enemies.Single(e => e.id == 0).health;

        w.Clock.Advance(CombatRules.SwingMs / 2000.0);
        var second = Attack(w, token);
        Assert.False(second.ok);
        Assert.Equal(hp, second.farm.players.Single().health);
        Assert.Equal(wolfHp, second.farm.enemies.Single(e => e.id == 0).health);

        w.Clock.Advance(CombatRules.SwingMs / 1000.0);
        Assert.True(Attack(w, token).ok);
    }

    [Fact]
    public void Retaliation_is_a_quarter_share_and_never_below_one()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        var wolf = GameWorld.Enemy(0);
        w.Walk(token, wolf.X, wolf.Z);
        var before = w.Snapshot(token).players.Single().health;
        w.Clock.Advance(CombatRules.SwingMs / 1000.0 + .05);
        var reply = Attack(w, token);
        Assert.True(reply.ok, reply.message);
        var taken = before - reply.farm.players.Single().health;
        var expected = (int)System.Math.Max(1, wolf.Damage * 0.75f * CombatRules.RetaliationShare);
        Assert.InRange(taken, 1, System.Math.Max(expected, 1) + 2);
        Assert.True(taken < wolf.Damage, "retaliation must stay well below a full bite");
    }
}
