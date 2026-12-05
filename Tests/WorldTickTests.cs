using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// The world tick moves the valley on its own clock and lets a hunting beast bite. These tests drive
// FarmService.Tick directly with the fake clock, which is exactly what WorldTicker does at 20 Hz.
public sealed class WorldTickTests
{
    private const double TickSeconds = .05;

    private static void TickFor(TestWorld world, double seconds)
    {
        for (var elapsed = 0.0; elapsed < seconds; elapsed += TickSeconds)
        {
            world.Clock.Advance(TickSeconds);
            world.Farm.Tick();
        }
    }

    private static (float X, float Z) WolfApproach(float distance, bool behind)
    {
        var wolf = GameWorld.Enemy(0);
        var dx = GameWorld.Village.X - wolf.X;
        var dz = GameWorld.Village.Z - wolf.Z;
        var length = MathF.Sqrt(dx * dx + dz * dz);
        var direction = behind ? -1f : 1f;
        var lateral = behind ? 8f : 0f;
        return (wolf.X + direction * dx / length * distance - dz / length * lateral,
            wolf.Z + direction * dz / length * distance + dx / length * lateral);
    }

    private static string HuntedPlayer(TestWorld world)
    {
        var token = world.Player("Ada").token;
        var wolf = GameWorld.Enemy(0);
        world.Walk(token, wolf.X + 120, wolf.Z - 100);
        world.Walk(token, wolf.X - 30, wolf.Z - 40);
        var far = WolfApproach(20, true);
        var near = WolfApproach(6, true);
        var spotted = WolfApproach(7, false);
        world.Walk(token, far.X, far.Z);
        world.Walk(token, near.X, near.Z);
        world.Walk(token, spotted.X, spotted.Z);
        Assert.Equal("chasing", world.Snapshot(token).enemies.Single(enemy => enemy.id == 0).state);
        return token;
    }

    [Fact]
    public void Leaving_bite_reach_cancels_the_warning_and_requires_a_new_windup()
    {
        var w = new TestWorld();
        var simulation = new EnemySimulation();
        var def = GameWorld.Enemy(0);
        var prey = new PlayerSession("Ada", 0);
        prey.RestoreMutableState(prey.CaptureMutableState() with { X = def.X, Z = def.Z });
        var sessions = new[] { prey };
        simulation.Step(w.Farm.StateSnapshot(), sessions, 1000);
        var brain = simulation.Brain(0);
        Assert.True(brain.AttackAtUnixMs > 1000);
        prey.RestoreMutableState(prey.CaptureMutableState() with { X = def.X + 30 });
        simulation.Step(w.Farm.StateSnapshot(), sessions, 1500);
        Assert.Equal(0, brain.AttackAtUnixMs);
        prey.RestoreMutableState(prey.CaptureMutableState() with { X = brain.X, Z = brain.Z });
        var bites = simulation.Step(w.Farm.StateSnapshot(), sessions, 5000);
        Assert.DoesNotContain(bites, bite => bite.EnemyId == 0);
        Assert.True(brain.AttackAtUnixMs >= 5000 + EnemyAi.BiteWindupMs);
    }

    [Fact]
    public void A_close_wolf_announces_its_attack_before_the_bite_lands()
    {
        var w = new TestWorld();
        var token = HuntedPlayer(w);
        EnemySnapshot? warning = null;
        for (var i = 0; i < 160; i++)
        {
            TickFor(w, TickSeconds);
            warning = w.Snapshot(token).enemies.Single(enemy => enemy.id == 0);
            if (warning.attackAtUnixMs > 0) break;
        }
        Assert.NotNull(warning);
        var now = w.Clock.GetUtcNow().ToUnixTimeMilliseconds();
        Assert.True(warning!.attackAtUnixMs >= now + EnemyAi.BiteWindupMs - 50,
            "The player must get a full close-range warning before the first bite.");
        Assert.Equal(EnemyAi.StopRadius + EnemyAi.BiteReach, warning.attackRadius);
        var hurt = w.Me(token).hurtAtUnixMs;
        TickFor(w, .4);
        Assert.Equal(hurt, w.Me(token).hurtAtUnixMs);
        for (var i = 0; i < 80 && w.Me(token).hurtAtUnixMs == hurt; i++) TickFor(w, TickSeconds);
        Assert.True(w.Me(token).hurtAtUnixMs > hurt);
    }

    [Fact]
    public void A_wolf_that_reaches_a_player_who_stands_still_bites_them()
    {
        var w = new TestWorld();
        var token = HuntedPlayer(w);
        var before = w.Me(token).health;
        var revision = w.Snapshot(token).revision;

        TickFor(w, 6);

        var me = w.Me(token);
        Assert.True(me.health < before, $"health stayed at {me.health}: the wolf never bit.");
        Assert.Equal(GameWorld.Enemy(0).Name, me.hurtBy);
        Assert.True(me.hurtAmount > 0);
        Assert.True(me.hurtAtUnixMs > 0);
        Assert.True(w.Snapshot(token).revision > revision, "a bite must be saved as a world revision.");
        Assert.Equal(me.health, w.Store.Load()!.Profiles["Ada"].Health);
    }

    [Fact]
    public void Bites_keep_a_cadence_instead_of_landing_every_tick()
    {
        var w = new TestWorld();
        var token = HuntedPlayer(w);
        var revision = w.Snapshot(token).revision;

        TickFor(w, 5);

        var bites = w.Snapshot(token).revision - revision;
        // Two wolves may join the same fight; each still obeys its 1.6 s cooldown.
        Assert.InRange(bites, 1, 2L * (long)Math.Ceiling(5000.0 / EnemyAi.BiteCooldownMs));
    }

    [Fact]
    public void Polling_without_a_world_tick_never_bites()
    {
        // A GET must not write the save, so poll-driven stepping moves beasts but never bites.
        var w = new TestWorld();
        var token = HuntedPlayer(w);
        var before = w.Me(token).health;

        w.Advance(6, token);

        Assert.Equal(before, w.Me(token).health);
        Assert.Equal(0, w.Me(token).hurtAtUnixMs);
    }

    [Fact]
    public void A_player_who_keeps_being_bitten_is_knocked_out_and_carried_home()
    {
        var w = new TestWorld();
        var token = HuntedPlayer(w);

        // Stand there until the wolf brings Ada down; health only drops, so this ends.
        for (var guard = 0; guard < 200 && w.Me(token).downedAtUnixMs == 0; guard++)
            TickFor(w, 1);

        var me = w.Me(token);
        Assert.True(me.downedAtUnixMs > 0, "the player was never knocked out.");
        Assert.Equal(GameWorld.Spawn.X, me.x, 2);
        Assert.Equal(GameWorld.Spawn.Z, me.z, 2);
        Assert.Equal(60, me.health);
        TickFor(w, .1);
        Assert.NotEqual("chasing", w.Snapshot(token).enemies.Single(enemy => enemy.id == 0).state);
    }

    [Fact]
    public void An_empty_valley_ticks_without_saving()
    {
        var w = new TestWorld();
        var saves = w.Store.Saves;
        TickFor(w, 2);
        Assert.Equal(saves, w.Store.Saves);
    }

    [Fact]
    public void Two_worlds_driven_by_the_same_ticks_bite_identically()
    {
        PlayerSnapshot Run()
        {
            var w = new TestWorld();
            var token = HuntedPlayer(w);
            TickFor(w, 7);
            return w.Me(token);
        }
        var a = Run();
        var b = Run();
        Assert.Equal(a.health, b.health);
        Assert.Equal(a.hurtAtUnixMs, b.hurtAtUnixMs);
        Assert.Equal(a.x, b.x);
    }
}
