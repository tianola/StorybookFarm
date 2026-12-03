using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// Wounded beasts run, and wolves pick off the weakest player. Driven like WorldTickTests: the fake
// clock plus FarmService.Tick, observed only through the wire snapshot.
public sealed class EnemyCourageTests
{
    private static void TickFor(TestWorld world, double seconds)
    {
        for (var elapsed = 0.0; elapsed < seconds; elapsed += .05)
        {
            world.Clock.Advance(.05);
            world.Farm.Tick();
        }
    }

    private static EnemySnapshot Wolf(TestWorld world, string token) =>
        world.Snapshot(token).enemies.Single(enemy => enemy.id == 0);

    // Seeds the saved world, then restarts the service on it, the way a later session would load it.
    private static void Seed(TestWorld world, Func<FarmData, FarmData> change)
    {
        world.Store.Save(change(world.Store.Peek()!));
        world.Restart();
    }

    private static FarmData WoundWolf(FarmData data, int health) => data with
    {
        Enemies = data.Enemies.Select(enemy => enemy.Id == 0 ? enemy with { Health = health } : enemy).ToArray()
    };

    private static string SpottedBy(TestWorld world, string name = "Ada")
    {
        var token = world.Player(name).token;
        var wolf = GameWorld.Enemy(0);
        var dx = GameWorld.Village.X - wolf.X;
        var dz = GameWorld.Village.Z - wolf.Z;
        var length = MathF.Sqrt(dx * dx + dz * dz);
        world.Walk(token, wolf.X + 120, wolf.Z - 100);
        world.Walk(token, wolf.X - 30, wolf.Z - 40);
        world.Walk(token, wolf.X - dx / length * 20 - dz / length * 8,
            wolf.Z - dz / length * 20 + dx / length * 8);
        world.Walk(token, wolf.X - dx / length * 6 - dz / length * 8,
            wolf.Z - dz / length * 6 + dx / length * 8);
        world.Walk(token, wolf.X + dx / length * 7, wolf.Z + dz / length * 7);
        return token;
    }

    [Fact]
    public void A_badly_wounded_wolf_runs_from_the_player_instead_of_hunting()
    {
        var w = new TestWorld();
        Seed(w, data => WoundWolf(data, 10));
        var token = SpottedBy(w);
        TickFor(w, .1);
        var wolf = Wolf(w, token);
        Assert.Equal(EnemyAi.Fleeing, wolf.state);
        Assert.Equal(string.Empty, wolf.target);

        var me = w.Me(token);
        var before = GameWorld.Distance(wolf.x, wolf.z, me.x, me.z);
        TickFor(w, 1.5);
        wolf = Wolf(w, token);
        var after = GameWorld.Distance(wolf.x, wolf.z, me.x, me.z);
        Assert.True(after > before + 2, $"the wolf did not run: {before:F2} m -> {after:F2} m.");
    }

    [Fact]
    public void A_fleeing_wolf_never_bites()
    {
        var w = new TestWorld();
        Seed(w, data => WoundWolf(data, 10));
        var token = SpottedBy(w);
        var health = w.Me(token).health;
        TickFor(w, 3);
        Assert.Equal(health, w.Me(token).health);
    }

    [Fact]
    public void A_wolf_that_has_run_its_course_walks_home()
    {
        var w = new TestWorld();
        Seed(w, data => WoundWolf(data, 10));
        var token = SpottedBy(w);
        // Leave, so the wolf has nobody to flee from once its fear runs out.
        w.Walk(token, -80, -20);
        TickFor(w, EnemyAi.FleeMs / 1000.0 + .5);
        Assert.Contains(Wolf(w, token).state, new[] { EnemyAi.Returning, EnemyAi.Idle });
    }

    [Fact]
    public void A_healthy_wolf_still_hunts()
    {
        var w = new TestWorld();
        Seed(w, data => WoundWolf(data, 40));
        var token = SpottedBy(w);
        TickFor(w, .1);
        Assert.Equal(EnemyAi.Chasing, Wolf(w, token).state);
    }

    [Fact]
    public void A_boar_breaks_earlier_than_a_wolf()
    {
        var boar = GameWorld.Enemy(6);
        var wolf = GameWorld.Enemy(0);
        Assert.True(EnemyAi.Courage(boar) > EnemyAi.Courage(wolf));
        Assert.Equal(0f, EnemyAi.Courage(GameWorld.Enemy(4)));   // golem
        Assert.Equal(0f, EnemyAi.Courage(GameWorld.Enemy(7)));   // the boss
    }

    [Fact]
    public void A_wolf_turns_on_the_weaker_of_two_players_it_can_see()
    {
        var w = new TestWorld();
        var strong = w.Player("Strong").token;
        var weak = w.Player("Weak").token;
        Seed(w, data => data with
        {
            Profiles = new Dictionary<string, ProfileData>(data.Profiles, StringComparer.Ordinal)
            {
                ["Weak"] = ProfileData.Create("Weak", 0) with { Health = 30 }
            }
        });
        strong = w.Player("Strong").token;
        weak = w.Player("Weak").token;
        // Both behind the grazing wolf, so neither is noticed until Strong strikes it.
        var wolf = GameWorld.Enemy(0);
        var dx = GameWorld.Village.X - wolf.X;
        var dz = GameWorld.Village.Z - wolf.Z;
        var length = MathF.Sqrt(dx * dx + dz * dz);
        w.Walk(weak, wolf.X + 120, wolf.Z - 100, strong);
        w.Walk(weak, wolf.X - 30, wolf.Z - 40, strong);
        w.Walk(weak, wolf.X - dx / length * 20 - dz / length * 8,
            wolf.Z - dz / length * 20 + dx / length * 8, strong);
        w.Walk(weak, wolf.X - dx / length * 6 - dz / length * 8,
            wolf.Z - dz / length * 6 + dx / length * 8, strong);
        w.Walk(strong, wolf.X + 120, wolf.Z - 100, weak);
        w.Walk(strong, wolf.X - 30, wolf.Z - 40, weak);
        w.Walk(strong, wolf.X - dx / length * 20 - dz / length * 8,
            wolf.Z - dz / length * 20 + dx / length * 8, weak);
        w.Walk(strong, wolf.X - dx / length * 2 - dz / length * 2,
            wolf.Z - dz / length * 2 + dx / length * 2, weak);

        var attack = w.Act(strong, new FarmAction { action = "attack", enemyId = 0 });
        Assert.True(attack.ok, attack.message);
        TickFor(w, .1);

        Assert.Equal("Weak", Wolf(w, strong).target);
    }
}
