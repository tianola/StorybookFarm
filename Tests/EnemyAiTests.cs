using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// The beasts used to be decoration: a fixed point with a retaliation formula. These tests pin the
// behaviour that replaced that — a vision cone, a hunt that survives losing sight for a bounded
// window, a leash, and a pack that answers a howl — all driven by the same deterministic clock
// and observable only through the wire snapshot a client receives.
public sealed class EnemyAiTests
{
    private static EnemySnapshot Beast(TestWorld world, string token, int id) =>
        world.Snapshot(token).enemies.Single(enemy => enemy.id == id);

    private static PlayerSnapshot Player(TestWorld world, string token) =>
        world.Snapshot(token).players.Single();

    private static double Gap(EnemySnapshot enemy, PlayerSnapshot player) =>
        Math.Sqrt(Math.Pow(enemy.x - player.x, 2) + Math.Pow(enemy.z - player.z, 2));

    // The wolf at (-45, 22) watches the village road, so its back is to the west. Any point west
    // or south of it is inside its sight radius but outside its vision cone.
    private static void ApproachFromBehind(TestWorld world, string token, params string[] keepAlive)
    {
        world.Walk(token, -60, 10, keepAlive);
        world.Walk(token, -45, 16, keepAlive);
    }

    [Fact]
    public void A_grazing_wolf_ignores_a_player_who_approaches_from_behind()
    {
        var w = new TestWorld();
        var token = w.Player("Ada").token;
        ApproachFromBehind(w, token);

        var wolf = Beast(w, token, 0);
        var me = Player(w, token);
        Assert.True(Gap(wolf, me) < EnemyAi.PerceptionRadius,
            $"the player is {Gap(wolf, me):F1} m away, so only the vision cone can explain the wolf.");
        Assert.Equal("idle", wolf.state);
        Assert.Equal(string.Empty, wolf.target);
        Assert.Equal(-45, wolf.x, 2);
        Assert.Equal(22, wolf.z, 2);
    }

    [Fact]
    public void A_wolf_that_sees_the_player_gives_chase_and_closes_the_distance()
    {
        var w = new TestWorld();
        var token = w.Player("Ada").token;
        ApproachFromBehind(w, token);
        Assert.Equal("idle", Beast(w, token, 0).state);

        // Step into the cone: the same radius, now inside its field of view.
        w.Walk(token, -38, 24);
        var spotted = Beast(w, token, 0);
        Assert.Equal("chasing", spotted.state);
        Assert.Equal("Ada", spotted.target);
        Assert.True(GameWorld.Distance(spotted.x, spotted.z, -45, 22) > .5,
            "a wolf that noticed the player must leave its post.");

        var before = Gap(spotted, Player(w, token));
        w.Advance(1.5, token);
        var after = Beast(w, token, 0);
        var closer = Gap(after, Player(w, token));
        Assert.Equal("chasing", after.state);
        Assert.True(closer < before, $"the wolf did not close in: {before:F2} m -> {closer:F2} m.");
    }

    [Fact]
    public void A_wolf_keeps_hunting_through_its_memory_then_gives_up_and_goes_home()
    {
        var w = new TestWorld();
        var hunter = w.Player("Ada").token;
        var watcher = w.Player("Watch").token;
        ApproachFromBehind(w, hunter, watcher);
        w.Walk(hunter, -38, 24, watcher);
        w.Advance(1, hunter, watcher);
        Assert.Equal("chasing", Beast(w, watcher, 0).state);

        // The prey vanishes. A beast without memory would snap back to its post on the next tick.
        Assert.Equal(200, w.Farm.Leave(hunter).StatusCode);
        var lost = Beast(w, watcher, 0);
        Assert.Equal("chasing", lost.state);
        Assert.Equal("Ada", lost.target);

        // Seven seconds later the hunt is over — but the walk home is not.
        for (var tick = 0; tick < 28; tick++) w.Advance(.25, watcher);
        var givingUp = Beast(w, watcher, 0);
        Assert.Equal("returning", givingUp.state);
        Assert.Equal(string.Empty, givingUp.target);

        for (var tick = 0; tick < 60; tick++) w.Advance(.25, watcher);
        var home = Beast(w, watcher, 0);
        Assert.Equal("idle", home.state);
        Assert.Equal(string.Empty, home.target);
        Assert.Equal(-45, home.x, 2);
        Assert.Equal(22, home.z, 2);
    }

    // Losing the trail is not the same as giving up on it. A beast that cannot see the prey any
    // more must search the ground where the scent went cold — standing still over that spot is
    // indistinguishable from the old "snap back to the post" behaviour on the wire.
    [Fact]
    public void A_wolf_that_loses_the_trail_quarters_the_ground_instead_of_freezing()
    {
        var w = new TestWorld();
        var hunter = w.Player("Ada").token;
        var watcher = w.Player("Watch").token;
        ApproachFromBehind(w, hunter, watcher);
        w.Walk(hunter, -38, 24, watcher);
        w.Advance(1, hunter, watcher);
        Assert.Equal("chasing", Beast(w, watcher, 0).state);

        Assert.Equal(200, w.Farm.Leave(hunter).StatusCode);

        var searched = new List<(float X, float Z)>();
        var returned = false;
        for (var tick = 0; tick < 60; tick++)
        {
            w.Advance(.25, watcher);
            var wolf = Beast(w, watcher, 0);
            if (wolf.state == "searching") searched.Add((wolf.x, wolf.z));
            if (wolf.state == "returning") { returned = true; break; }
        }

        Assert.True(searched.Count >= 4,
            $"only {searched.Count} searching ticks were observed; the beast must actually search.");
        var first = searched[0];
        var last = searched[^1];
        var swept = Math.Sqrt(Math.Pow(last.X - first.X, 2) + Math.Pow(last.Z - first.Z, 2));
        Assert.True(swept > .5, $"the beast stood still while searching: swept {swept:F2} m.");
        Assert.All(searched, point =>
        {
            var drift = Math.Sqrt(Math.Pow(point.X - first.X, 2) + Math.Pow(point.Z - first.Z, 2));
            // The sweep stays on the compass rose around the last known point, so two opposite
            // legs are at most 2 * SearchRadius apart (plus margin for the step overshoot).
            Assert.True(drift <= 2 * EnemyAi.SearchRadius + 1,
                $"the search wandered {drift:F2} m from the last known position.");
        });
        Assert.True(returned, "the search must end and the beast walk home.");
    }

    [Fact]
    public void A_struck_wolf_wakes_its_pack_even_outside_their_own_sight()
    {
        var w = new TestWorld();
        var token = w.Player("Ada").token;
        ApproachFromBehind(w, token);
        w.Walk(token, -45, 17);
        Assert.Equal("idle", Beast(w, token, 0).state);

        // A blow from behind turns the wolf onto the attacker, and the howl carries to its mate.
        var reply = w.Act(token, new FarmAction { action = "attack", enemyId = 0 });
        Assert.True(reply.ok, reply.message);
        var me = reply.farm.players.Single();
        var caller = reply.farm.enemies.Single(enemy => enemy.id == 0);
        var mate = reply.farm.enemies.Single(enemy => enemy.id == 1);
        Assert.Equal("chasing", caller.state);
        Assert.Equal("Ada", caller.target);
        var distance = Math.Sqrt(Math.Pow(mate.x - me.x, 2) + Math.Pow(mate.z - me.z, 2));
        Assert.True(distance > EnemyAi.PerceptionRadius,
            $"the answering wolf is {distance:F1} m away, which is inside its own sight radius.");
        Assert.Equal("chasing", mate.state);
        Assert.Equal("Ada", mate.target);
    }

    [Fact]
    public void The_same_script_produces_the_same_hunt_in_two_worlds()
    {
        static (string State, string Target, float X, float Z)[] Run()
        {
            var w = new TestWorld();
            var token = w.Player("Ada").token;
            ApproachFromBehind(w, token);
            w.Walk(token, -38, 24);
            w.Advance(2, token);
            w.Walk(token, -30, 20);
            w.Advance(3, token);
            return w.Snapshot(token).enemies.Select(enemy => (enemy.state, enemy.target, enemy.x, enemy.z)).ToArray();
        }

        Assert.Equal(Run(), Run());
    }
}
