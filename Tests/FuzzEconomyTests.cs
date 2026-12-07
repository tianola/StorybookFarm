using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// Seeded property-based fuzzing for the last uncovered rules-layer call sites: jobs and law,
// combat, vehicles/fuel, and survival/shop consumables. Same style as the rest of the fuzz suite:
// a seeded Random, command ids derived from that seed, fixed seeds, seed+step in every failure
// message, and minimum-coverage assertions so a run can never pass by only seeing refusals.
internal static class FuzzSeed
{
    // One game hour is one real minute, so a world seeded nine hours back opens mid-morning:
    // the office shift, the market and the shop counters are all open.
    public static long Morning(TestWorld world, int hour = 9)
    {
        var now = world.Clock.GetUtcNow().ToUnixTimeMilliseconds();
        return now - hour * 60_000L;
    }

    public static ProfileData Profile(TestWorld world, string name) =>
        world.Store.Peek()?.Profiles.GetValueOrDefault(name) ?? ProfileData.Create(name, 0);

    // Idle sessions expire after two minutes, so a long cooldown wait is sliced with a heartbeat
    // between the pieces: the world moves for the rule under test, not for the session reaper.
    public static void Wait(TestWorld world, string token, int seconds)
    {
        var remaining = seconds;
        while (remaining > 0)
        {
            var slice = Math.Min(40, remaining);
            world.Clock.Advance(slice);
            remaining -= slice;
            world.Snapshot(token);
        }
    }

    public static void Save(TestWorld world, long worldStart, params (string Name, ProfileData Profile)[] profiles)
    {
        world.Store.Save(new FarmData
        {
            WorldStartUnixMs = worldStart,
            Profiles = profiles.ToDictionary(entry => entry.Name, entry => entry.Profile, StringComparer.Ordinal)
        });
        world.Restart();
    }

}

public sealed class WorkRobFuzzTests
{
    private static readonly int[] Seeds = { 29, 512, 4096 };
    private const int Steps = 45;
    private const string Hand = "Hand";

    [Fact]
    public void Fuzzed_shifts_robberies_and_fines_move_exactly_their_declared_coins()
    {
        foreach (var seed in Seeds)
        {
            var rng = new Random(seed);
            var world = new TestWorld();
            var now = world.Clock.GetUtcNow().ToUnixTimeMilliseconds();
            var profile = ProfileData.Create(Hand, now) with
            {
                Health = 100, Hunger = 100, Thirst = 100, Fatigue = 100, Hygiene = 100
            };
            // Work is only offered during the shift, so start with enough money to also pay a fine.
            world.Store.Save(new FarmData
            {
                WorldStartUnixMs = FuzzSeed.Morning(world),
                Coins = 500,
                Profiles = new Dictionary<string, ProfileData>(StringComparer.Ordinal) { [Hand] = profile }
            });
            world.Restart();
            var token = world.Player(Hand).token;
            FarmAction? previous = null;
            var works = 0; var robs = 0; var fines = 0; var refusals = 0; var replays = 0;

            for (var step = 0; step < Steps; step++)
            {
                var where = $"seed {seed} step {step}";
                var action = Fuzz.Pick(rng, new[] { "work", "work", "rob", "rob", "payFine", "payFine", "wait" });
                if (action == "wait")
                {
                    world.Clock.Advance(rng.Next(0, 40));
                    continue;
                }
                if (rng.Next(5) != 0)
                {
                    var point = action switch
                    {
                        "work" => GameWorld.Point("office"),
                        "rob" => GameWorld.Point("market"),
                        _ => GameWorld.Point("police")
                    };
                    world.Walk(token, point.X, point.Z);
                }
                var before = world.Snapshot(token);
                FuzzAssert.SnapshotIsLegal(before, where);
                var beforeMe = before.players.Single(player => player.name == Hand);
                var beforeItems = FuzzAssert.Items(before, Hand);
                var request = new FarmAction { action = action, commandId = Fuzz.CommandId(rng) };
                var replay = previous is not null && rng.Next(6) == 0;
                if (replay)
                {
                    replays++;
                    request = previous!;
                }
                var reply = world.Act(token, request);
                var after = reply.farm;
                FuzzAssert.SnapshotIsLegal(after, where + " after " + action);
                var afterItems = FuzzAssert.Items(after, Hand);

                if (replay || !reply.ok)
                {
                    if (!reply.ok) refusals++;
                    Assert.True(after.revision == before.revision,
                        $"{where}: a refused {action} bumped revision {before.revision} -> {after.revision}.");
                    Assert.True(after.coins == before.coins,
                        $"{where}: a refused {action} moved the purse {before.coins} -> {after.coins}.");
                    Assert.True(after.players.Single(player => player.name == Hand).wanted == beforeMe.wanted,
                        $"{where}: a refused {action} changed the wanted level.");
                    FuzzAssert.AssertOnly(beforeItems, afterItems, FuzzAssert.NoChange, where + " refused " + action);
                }
                else
                {
                    Assert.True(after.revision == before.revision + 1,
                        $"{where}: a successful {action} bumped revision {before.revision} -> {after.revision}.");
                    FuzzAssert.AssertOnly(beforeItems, afterItems, FuzzAssert.NoChange, where + " " + action);
                    switch (request.action)
                    {
                        case "work":
                        {
                            // A shift pays the authored wage for the labour skill it started with.
                            var labor = beforeMe.skills.FirstOrDefault(skill => skill.id == "labor")?.level ?? 1;
                            Assert.True(after.coins == before.coins + 22 + labor * 3,
                                $"{where}: shift paid {after.coins - before.coins}, expected {22 + labor * 3}.");
                            Assert.True(beforeMe.wanted == after.players.Single(player => player.name == Hand).wanted,
                                $"{where}: a shift changed the wanted level.");
                            works++;
                            break;
                        }
                        case "rob":
                            Assert.True(after.coins == before.coins + GameRules.RobCoins,
                                $"{where}: the robbery paid {after.coins - before.coins}, expected {GameRules.RobCoins}.");
                            Assert.True(after.players.Single(player => player.name == Hand).wanted ==
                                        Math.Min(5, beforeMe.wanted + 2),
                                $"{where}: wanted {beforeMe.wanted} -> " +
                                after.players.Single(player => player.name == Hand).wanted + ", expected " +
                                Math.Min(5, beforeMe.wanted + 2) + ".");
                            robs++;
                            break;
                        default:
                            Assert.True(after.coins == before.coins - beforeMe.wanted * 40,
                                $"{where}: the fine cost {before.coins - after.coins}, expected {beforeMe.wanted * 40}.");
                            Assert.True(after.players.Single(player => player.name == Hand).wanted == 0,
                                $"{where}: paying the fine left a wanted level.");
                            fines++;
                            break;
                    }
                }
                Assert.True(after.coins >= 0, $"{where}: coins went negative.");
                previous = request;
                // Let cooldowns elapse the way a client waiting between shifts would.
                FuzzSeed.Wait(world, token, rng.Next(0, 152));
            }

            Assert.True(works > 0, $"seed {seed}: the fuzz never completed a shift.");
            Assert.True(robs > 0, $"seed {seed}: the fuzz never robbed the stall.");
            Assert.True(fines > 0, $"seed {seed}: the fuzz never paid a fine.");
            Assert.True(refusals > 0, $"seed {seed}: the fuzz never saw a refusal.");
            Assert.True(replays > 0, $"seed {seed}: the fuzz never replayed a receipt.");
        }
    }
}

public sealed class CombatFuzzTests
{
    private static readonly int[] Seeds = { 7, 2024 };
    private const int Steps = 90;
    private const string Fighter = "Fighter";
    private const string Rival = "Rival";

    [Fact]
    public void Fuzzed_attacks_deal_exact_damage_and_pay_exact_loot()
    {
        var wolf = GameWorld.Enemy(0);
        foreach (var seed in Seeds)
        {
            var rng = new Random(seed);
            var world = new TestWorld();
            var now = world.Clock.GetUtcNow().ToUnixTimeMilliseconds();
            var profile = ProfileData.Create(Fighter, now) with
            {
                Weapon = "sword",
                Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["sword"] = 1, ["bread"] = 3 },
                Health = 100, Hunger = 100, Thirst = 100, Fatigue = 100, Hygiene = 100
            };
            FuzzSeed.Save(world, FuzzSeed.Morning(world), (Fighter, profile));
            var token = world.Player(Fighter).token;
            FarmAction? previous = null;
            var hits = 0; var kills = 0; var refusals = 0; var replays = 0;

            for (var step = 0; step < Steps; step++)
            {
                var where = $"seed {seed} step {step}";
                if (rng.Next(8) == 0)
                {
                    world.Clock.Advance(rng.Next(0, 40));
                    continue;
                }
                if (rng.Next(6) != 0) world.Walk(token, wolf.X, wolf.Z);
                // A swing takes CombatRules.SwingMs; wait it out before reading the state
                // the assertions compare against, so a respawn can't slip in between.
                world.Clock.Advance(CombatRules.SwingMs / 1000.0 + .05);
                var before = world.Snapshot(token);
                FuzzAssert.SnapshotIsLegal(before, where);
                var beforeItems = FuzzAssert.Items(before, Fighter);
                var enemy = before.enemies.Single(entry => entry.id == wolf.Id);
                var me = before.players.Single(player => player.name == Fighter);

                var request = new FarmAction
                {
                    action = "attack",
                    commandId = Fuzz.CommandId(rng),
                    // Only the tracked wolf, or a malformed id: the exact-damage assertions below
                    // read that one enemy, so a random *other* target would test the wrong body.
                    enemyId = rng.Next(10) == 0 ? (rng.Next(2) == 0 ? -1 : GameWorld.Enemies.Length + 1) : wolf.Id
                };
                var replay = previous is not null && rng.Next(6) == 0;
                if (replay)
                {
                    replays++;
                    request = previous!;
                }
                // A swing takes CombatRules.SwingMs; the fuzz waits it out so the exact-damage
                // assertions read landed blows rather than "recover from the last swing".
                var result = world.Farm.Act(token, request);
                Assert.True(result.StatusCode is 200 or 400,
                    $"{where}: attack answered {result.StatusCode}: {result.ErrorMessage}");
                var after = world.Snapshot(token);
                FuzzAssert.SnapshotIsLegal(after, where + " after");
                var afterItems = FuzzAssert.Items(after, Fighter);
                var afterMe = after.players.Single(player => player.name == Fighter);
                var afterEnemy = after.enemies.Single(entry => entry.id == wolf.Id);

                if (result.StatusCode == 400)
                {
                    Assert.True(after.revision == before.revision,
                        $"{where}: a rejected attack bumped revision {before.revision} -> {after.revision}.");
                    Assert.True(after.coins == before.coins,
                        $"{where}: a rejected attack moved the purse.");
                    FuzzAssert.AssertOnly(beforeItems, afterItems, FuzzAssert.NoChange, where + " envelope");
                    previous = null;
                    continue;
                }
                var reply = result.Value!;
                if (replay || !reply.ok)
                {
                    if (!reply.ok) refusals++;
                    Assert.True(after.revision == before.revision,
                        $"{where}: a refused attack bumped revision {before.revision} -> {after.revision}.");
                    Assert.True(after.coins == before.coins,
                        $"{where}: a refused attack moved the purse.");
                    FuzzAssert.AssertOnly(beforeItems, afterItems, FuzzAssert.NoChange, where + " refused");
                    previous = request;
                    continue;
                }

                Assert.True(after.revision == before.revision + 1,
                    $"{where}: a landed attack bumped revision {before.revision} -> {after.revision}.");
                var power = ProfileRules.AttackPower(FuzzSeed.Profile(world, Fighter));
                if (!enemy.alive)
                {
                    // A cleared spawn is busy until it respawns: the rule refuses, never re-pays.
                    Assert.Fail($"{where}: the server accepted an attack on a downed enemy.");
                }
                var health = enemy.health - power;
                if (health > 0)
                {
                    Assert.True(afterEnemy.health == health,
                        $"{where}: the wolf has {afterEnemy.health} HP, expected {health}.");
                    Assert.True(after.coins == before.coins, $"{where}: a hit paid coins.");
                    FuzzAssert.AssertOnly(beforeItems, afterItems, FuzzAssert.NoChange, where + " hit");
                    var retaliation = (int)Math.Max(1,
                        wolf.Damage * (0.75f + (1f - health / (float)wolf.Health) * .5f) * CombatRules.RetaliationShare);
                    Assert.True(afterMe.health == Math.Max(0, me.health - retaliation),
                        $"{where}: retaliation took {me.health - afterMe.health} HP, expected {retaliation}.");
                    hits++;
                }
                else
                {
                    Assert.True(afterEnemy.health == 0 && !afterEnemy.alive,
                        $"{where}: a killed wolf still has {afterEnemy.health} HP.");
                    Assert.True(after.coins == before.coins + wolf.Coins,
                        $"{where}: a kill paid {after.coins - before.coins} coins, expected {wolf.Coins}.");
                    // Loot is granted only when the pack can hold it, exactly once.
                    var fits = me.weight + ItemCatalog.Get(wolf.Loot).Weight * wolf.LootCount <= me.capacity + .001f;
                    FuzzAssert.AssertOnly(beforeItems, afterItems,
                        fits ? new Dictionary<string, int>(StringComparer.Ordinal) { [wolf.Loot] = wolf.LootCount }
                             : FuzzAssert.NoChange,
                        where + " kill");
                    kills++;
                }
                previous = request;
            }

            Assert.True(hits > 0, $"seed {seed}: the fuzz never landed a hit.");
            Assert.True(kills > 0, $"seed {seed}: the fuzz never killed the wolf.");
            Assert.True(refusals > 0, $"seed {seed}: the fuzz never saw a refusal.");
            Assert.True(replays > 0, $"seed {seed}: the fuzz never replayed a receipt.");
        }
    }

    [Fact]
    public void Fuzzed_strikes_damage_the_rival_without_moving_items_or_coins()
    {
        foreach (var seed in Seeds)
        {
            var rng = new Random(seed);
            var world = new TestWorld();
            var now = world.Clock.GetUtcNow().ToUnixTimeMilliseconds();
            ProfileData FighterProfile() => ProfileData.Create(Fighter, now) with
            {
                Weapon = "sword", Pvp = true,
                Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["sword"] = 1, ["fiber"] = 2 },
                Health = 100, Hunger = 100, Thirst = 100, Fatigue = 100, Hygiene = 100
            };
            ProfileData RivalProfile() => ProfileData.Create(Rival, now) with
            {
                Pvp = true,
                Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["fiber"] = 3, ["berry"] = 2 },
                Health = 100, Hunger = 100, Thirst = 100, Fatigue = 100, Hygiene = 100
            };
            FuzzSeed.Save(world, FuzzSeed.Morning(world), (Fighter, FighterProfile()), (Rival, RivalProfile()));
            var token = world.Player(Fighter).token;
            world.Player(Rival);
            var hits = 0; var refusals = 0;

            for (var step = 0; step < Steps; step++)
            {
                var where = $"seed {seed} step {step}";
                var before = world.Snapshot(token);
                FuzzAssert.SnapshotIsLegal(before, where);
                var victim = before.players.Single(player => player.name == Rival);
                var attacker = before.players.Single(player => player.name == Fighter);
                var beforeFighter = FuzzAssert.Items(before, Fighter);
                var beforeRival = FuzzAssert.Items(before, Rival);
                var bogus = rng.Next(6) == 0;

                var reply = world.Act(token, new FarmAction
                {
                    action = "strike",
                    commandId = Fuzz.CommandId(rng),
                    target = bogus ? "not-a-session-" + rng.Next(100) : victim.id
                });
                var after = reply.farm;
                FuzzAssert.SnapshotIsLegal(after, where + " after");
                var afterVictim = after.players.Single(player => player.name == Rival);
                Assert.True(after.coins == before.coins, $"{where}: a strike moved coins.");
                FuzzAssert.AssertOnly(beforeFighter, FuzzAssert.Items(after, Fighter), FuzzAssert.NoChange, where + " attacker");
                FuzzAssert.AssertOnly(beforeRival, FuzzAssert.Items(after, Rival), FuzzAssert.NoChange, where + " victim");

                if (!reply.ok)
                {
                    refusals++;
                    Assert.True(after.revision == before.revision,
                        $"{where}: a refused strike bumped revision {before.revision} -> {after.revision}.");
                    Assert.True(afterVictim.health == victim.health,
                        $"{where}: a refused strike dealt damage ({victim.health} -> {afterVictim.health}).");
                    continue;
                }
                Assert.True(after.revision == before.revision + 1,
                    $"{where}: a landed strike bumped revision {before.revision} -> {after.revision}.");
                Assert.True(after.players.Single(player => player.name == Fighter).health == attacker.health,
                    $"{where}: striking back hurt the attacker.");
                var damage = ProfileRules.AttackPower(FuzzSeed.Profile(world, Fighter));
                // Damage is exact; a downed rival is respawned at 50 health instead of going negative.
                Assert.True(afterVictim.health == (victim.health > damage ? victim.health - damage : 50),
                    $"{where}: strike left {afterVictim.health} HP from {victim.health} at {damage} damage.");
                hits++;
            }

            Assert.True(hits > 0, $"seed {seed}: the fuzz never landed a strike.");
            Assert.True(refusals > 0, $"seed {seed}: the fuzz never saw a refused strike.");
        }
    }
}

public sealed class VehicleFuelFuzzTests
{
    private static readonly int[] Seeds = { 13, 888 };
    private const int Steps = 36;
    private const string Driver = "Driver";

    [Fact]
    public void Fuzzed_driving_burns_exactly_the_fuel_the_distance_costs()
    {
        foreach (var seed in Seeds)
        {
            var rng = new Random(seed);
            var world = new TestWorld();
            var now = world.Clock.GetUtcNow().ToUnixTimeMilliseconds();
            var profile = ProfileData.Create(Driver, now) with
            {
                Vehicle = "car", Fuel = 40, VehicleHealth = 50,
                Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["fiber"] = 1 },
                Health = 100, Hunger = 100, Thirst = 100, Fatigue = 100, Hygiene = 100
            };
            world.Store.Save(new FarmData
            {
                WorldStartUnixMs = FuzzSeed.Morning(world), Coins = 400,
                Profiles = new Dictionary<string, ProfileData>(StringComparer.Ordinal) { [Driver] = profile }
            });
            world.Restart();
            var token = world.Player(Driver).token;
            var gas = GameWorld.Point("gas");

            // Deterministic opening so the properties always see a full tank to spend.
            world.Walk(token, gas.X, gas.Z);
            Assert.True(world.Act(token, new FarmAction { action = "mount", commandId = Fuzz.CommandId(rng) }).ok);
            var filled = world.Act(token, new FarmAction { action = "refuel", commandId = Fuzz.CommandId(rng) });
            Assert.True(filled.ok, filled.message);
            Assert.Equal(100f, filled.farm.players.Single(player => player.name == Driver).fuel);

            var drives = 0; var refuels = 1; var refusals = 0;
            for (var step = 0; step < Steps; step++)
            {
                var where = $"seed {seed} step {step}";
                var before = world.Snapshot(token);
                FuzzAssert.SnapshotIsLegal(before, where);
                var me = before.players.Single(player => player.name == Driver);
                var kind = Fuzz.Pick(rng, new[] { "drive", "drive", "drive", "refuel", "repair", "mount", "dismount", "walk" });

                if (kind == "drive")
                {
                    world.Clock.Advance(.25);
                    var moved = TestWorld.Good(world.Farm.Move(token, new MoveRequest
                    {
                        x = (float)(rng.NextDouble() * 2 - 1),
                        z = (float)(rng.NextDouble() * 2 - 1)
                    }));
                    var driven = moved.players.Single(player => player.name == Driver);
                    if (!me.mounted)
                    {
                        // On foot there is no engine to feed: the tank must not move at all.
                        Assert.True(driven.fuel == me.fuel,
                            $"{where}: walking burned fuel {me.fuel} -> {driven.fuel}.");
                        continue;
                    }
                    var distance = Math.Sqrt((driven.x - me.x) * (double)(driven.x - me.x) +
                                             (driven.z - me.z) * (double)(driven.z - me.z));
                    var car = GameWorld.Vehicle("car")!;
                    var expected = Math.Max(0f, me.fuel - (float)(distance * car.FuelPerMeter));
                    Assert.True(Math.Abs(driven.fuel - expected) <= .01f,
                        $"{where}: {distance:0.000} m burned to {driven.fuel:0.000}, expected {expected:0.000}.");
                    Assert.True(driven.fuel is >= 0f and <= 100f,
                        $"{where}: the tank left its 0-100 range at {driven.fuel}.");
                    if (distance > 0) drives++;
                    continue;
                }
                if (kind == "walk")
                {
                    Travel(world, rng, token, gas.X, gas.Z);
                    continue;
                }
                if (rng.Next(4) == 0) Travel(world, rng, token, gas.X, gas.Z);
                // A car covers 3.675 m per request, so walking the test helper's 3.5 m/s stride
                // would oscillate around the target; the fuzz parks first and mounts for service.
                if (kind is "refuel" or "repair" && rng.Next(2) == 0)
                    world.Act(token, new FarmAction { action = "mount", commandId = Fuzz.CommandId(rng) });
                before = world.Snapshot(token);
                me = before.players.Single(player => player.name == Driver);
                var reply = world.Act(token, new FarmAction { action = kind, commandId = Fuzz.CommandId(rng) });
                var after = reply.farm.players.Single(player => player.name == Driver);
                if (!reply.ok)
                {
                    refusals++;
                    Assert.True(after.fuel == before.players.Single(player => player.name == Driver).fuel,
                        $"{where}: a refused {kind} changed the tank.");
                    Assert.True(reply.farm.revision == before.revision,
                        $"{where}: a refused {kind} bumped revision {before.revision} -> {reply.farm.revision}.");
                    continue;
                }
                switch (kind)
                {
                    case "refuel":
                        Assert.True(reply.farm.coins == before.coins - GameRules.GasRefuelCost,
                            $"{where}: a refill cost {before.coins - reply.farm.coins}, expected {GameRules.GasRefuelCost}.");
                        Assert.True(after.fuel == 100f, $"{where}: a refill left the tank at {after.fuel}.");
                        refuels++;
                        break;
                    case "repair":
                        var cost = 15 + (int)Math.Ceiling((100 - me.vehicleHealth) * .8);
                        Assert.True(reply.farm.coins == before.coins - cost,
                            $"{where}: a repair cost {before.coins - reply.farm.coins}, expected {cost}.");
                        Assert.True(after.vehicleHealth == 100f,
                            $"{where}: a repair left health at {after.vehicleHealth}.");
                        break;
                    case "mount":
                        Assert.True(after.mounted, $"{where}: mounting did not mount.");
                        break;
                    case "dismount":
                        Assert.False(after.mounted, $"{where}: dismounting left the driver mounted.");
                        break;
                }
                Assert.True(reply.farm.revision == before.revision + 1,
                    $"{where}: a successful {kind} bumped revision {before.revision} -> {reply.farm.revision}.");
                Assert.True(reply.farm.coins >= 0);
            }

            Assert.True(drives > 0, $"seed {seed}: the fuzz never drove.");
            Assert.True(refuels > 0, $"seed {seed}: the fuzz never refuelled.");
            Assert.True(refusals > 0, $"seed {seed}: the fuzz never saw a refusal.");
        }
    }

    // TestWorld.Walk assumes a walking stride; a mounted car moves faster and would oscillate
    // around the target, so the fuzz parks before every approach.
    private static void Travel(TestWorld world, Random rng, string token, float x, float z)
    {
        var me = world.Snapshot(token).players.Single(player => player.name == Driver);
        if (me.mounted)
            world.Act(token, new FarmAction { action = "dismount", commandId = Fuzz.CommandId(rng) });
        world.Walk(token, x, z);
    }
}

// Survival items and the counter trade share one shape: an action either moves exactly one
// declared stack and the authored price, or it refuses and changes nothing at all.
public sealed class ConsumablesFuzzTests
{
    private static readonly int[] Seeds = { 31, 616 };
    private const int Steps = 28;
    private const string Farmer = "Eater";

    [Fact]
    public void Fuzzed_consumables_and_counter_trades_move_exactly_their_declared_stack()
    {
        foreach (var seed in Seeds)
        {
            var rng = new Random(seed);
            var world = new TestWorld();
            var now = world.Clock.GetUtcNow().ToUnixTimeMilliseconds();
            var profile = ProfileData.Create(Farmer, now) with
            {
                Health = 60, Injury = "bleeding", Hunger = 40, Thirst = 40, Fatigue = 40, Hygiene = 40,
                Items = new Dictionary<string, int>(StringComparer.Ordinal)
                {
                    ["bread"] = 3, ["bandage"] = 2, ["tea"] = 3, ["fiber"] = 4,
                    ["wood"] = 4, ["stone"] = 4, ["axe"] = 1, ["sword"] = 1,
                    ["leatherVest"] = 1, ["crop"] = 2, ["fish"] = 2
                }
            };
            world.Store.Save(new FarmData
            {
                WorldStartUnixMs = FuzzSeed.Morning(world), Coins = 300,
                Profiles = new Dictionary<string, ProfileData>(StringComparer.Ordinal) { [Farmer] = profile }
            });
            world.Restart();
            var token = world.Player(Farmer).token;

            // A deterministic opening per seed: every path runs at least once even when a random
            // sellAll empties the pack before a later eat or sale is drawn.
            static FarmAction Opening(Random rng, string action, string item, int amount = 0) =>
                new() { action = action, item = item, amount = amount, commandId = Fuzz.CommandId(rng) };
            world.Walk(token, FarmRules.MarketX, FarmRules.MarketZ);
            Assert.True(world.Act(token, Opening(rng, "eat", "bread")).ok);
            Assert.True(world.Act(token, Opening(rng, "eatBest", string.Empty)).ok);
            Assert.True(world.Act(token, Opening(rng, "buyItem", "fiber", 1)).ok);
            Assert.True(world.Act(token, Opening(rng, "sellItem", "fiber", 1)).ok);
            Assert.True(world.Act(token, Opening(rng, "equip", "axe")).ok);
            var meals = 1; var bestMeals = 1; var treatments = 0; var buys = 1; var sells = 1; var equips = 1; var refusals = 0;

            for (var step = 0; step < Steps; step++)
            {
                var where = $"seed {seed} step {step}";
                var kind = Fuzz.Pick(rng, new[]
                {
                    "eat", "eat", "eatBest", "heal", "heal", "drink", "wash", "sleep", "equip",
                    "emote", "buyItem", "sellItem", "sellAll"
                });
                if (kind is "drink" or "wash")
                {
                    var well = GameWorld.Point("well");
                    world.Walk(token, well.X, well.Z);
                }
                else if (kind == "sleep")
                {
                    var bed = GameWorld.Point("bed");
                    world.Walk(token, bed.X, bed.Z);
                }
                else if (kind is "buyItem" or "sellItem" or "sellAll")
                    world.Walk(token, FarmRules.MarketX, FarmRules.MarketZ);

                var before = world.Snapshot(token);
                FuzzAssert.SnapshotIsLegal(before, where);
                var me = before.players.Single(player => player.name == Farmer);
                var beforeItems = FuzzAssert.Items(before, Farmer);
                var request = Build(rng, kind, beforeItems);
                var result = world.Farm.Act(token, request);
                Assert.True(result.StatusCode is 200 or 400,
                    $"{where}: {kind} answered {result.StatusCode}: {result.ErrorMessage}");
                if (result.StatusCode == 400)
                {
                    var unchanged = world.Snapshot(token);
                    Assert.True(unchanged.revision == before.revision,
                        $"{where}: a rejected envelope bumped revision {before.revision} -> {unchanged.revision}.");
                    Assert.True(unchanged.coins == before.coins, $"{where}: a rejected envelope moved coins.");
                    FuzzAssert.AssertOnly(beforeItems, FuzzAssert.Items(unchanged, Farmer),
                        FuzzAssert.NoChange, where + " envelope");
                    continue;
                }
                var reply = result.Value!;
                var after = reply.farm;
                FuzzAssert.SnapshotIsLegal(after, where + " after " + kind);
                var afterItems = FuzzAssert.Items(after, Farmer);
                if (!reply.ok)
                {
                    refusals++;
                    Assert.True(after.revision == before.revision,
                        $"{where}: a refused {kind} bumped revision {before.revision} -> {after.revision}.");
                    Assert.True(after.coins == before.coins,
                        $"{where}: a refused {kind} moved coins {before.coins} -> {after.coins}.");
                    FuzzAssert.AssertOnly(beforeItems, afterItems, FuzzAssert.NoChange, where + " refused " + kind);
                    continue;
                }
                Assert.True(after.revision == before.revision + 1,
                    $"{where}: a successful {kind} bumped revision {before.revision} -> {after.revision}.");
                switch (kind)
                {
                    case "eat":
                        FuzzAssert.AssertOnly(beforeItems, afterItems,
                            new Dictionary<string, int>(StringComparer.Ordinal) { [request.item] = -1 }, where + " eat");
                        Assert.True(after.coins == before.coins, $"{where}: eating moved coins.");
                        meals++;
                        break;
                    case "eatBest":
                    {
                        var moved = beforeItems.Keys.Union(afterItems.Keys)
                            .Select(id => (Id: id, Delta: afterItems.GetValueOrDefault(id) - beforeItems.GetValueOrDefault(id)))
                            .Where(entry => entry.Delta != 0).ToArray();
                        Assert.True(moved.Length == 1 && moved[0].Delta == -1,
                            $"{where}: eatBest moved {string.Join(",", moved.Select(entry => entry.Id + "=" + entry.Delta))}.");
                        Assert.True(ItemCatalog.IsFood(moved[0].Id),
                            $"{where}: eatBest consumed {moved[0].Id}, which is not food.");
                        Assert.True(after.coins == before.coins, $"{where}: eatBest moved coins.");
                        bestMeals++;
                        break;
                    }
                    case "heal":
                        FuzzAssert.AssertOnly(beforeItems, afterItems,
                            new Dictionary<string, int>(StringComparer.Ordinal) { ["bandage"] = -1 }, where + " heal");
                        Assert.True(after.coins == before.coins, $"{where}: healing moved coins.");
                        treatments++;
                        break;
                    case "drink" when request.item == "tea":
                        FuzzAssert.AssertOnly(beforeItems, afterItems,
                            new Dictionary<string, int>(StringComparer.Ordinal) { ["tea"] = -1 }, where + " drink");
                        Assert.True(after.coins == before.coins, $"{where}: drinking moved coins.");
                        break;
                    case "drink":
                        FuzzAssert.AssertOnly(beforeItems, afterItems, FuzzAssert.NoChange, where + " well");
                        Assert.True(after.players.Single(player => player.name == Farmer).thirst == 100f,
                            $"{where}: the well did not quench thirst.");
                        Assert.True(after.coins == before.coins, $"{where}: drinking moved coins.");
                        break;
                    case "wash":
                    case "sleep":
                    case "emote":
                        FuzzAssert.AssertOnly(beforeItems, afterItems, FuzzAssert.NoChange, where + " " + kind);
                        Assert.True(after.coins == before.coins, $"{where}: {kind} moved coins.");
                        break;
                    case "equip":
                    {
                        FuzzAssert.AssertOnly(beforeItems, afterItems, FuzzAssert.NoChange, where + " equip");
                        Assert.True(after.coins == before.coins, $"{where}: equipping moved coins.");
                        var equipped = after.players.Single(player => player.name == Farmer);
                        var category = ItemCatalog.Get(request.item).Category;
                        if (category == "tool") Assert.True(equipped.tool == request.item, $"{where}: {request.item} is not the tool.");
                        else if (category == "weapon") Assert.True(equipped.weapon == request.item, $"{where}: {request.item} is not the weapon.");
                        else Assert.True(equipped.armor == request.item, $"{where}: {request.item} is not the armor.");
                        equips++;
                        break;
                    }
                    case "buyItem":
                    {
                        var count = request.amount > 0 ? Math.Min(request.amount, 10) : 1;
                        var cost = ItemCatalog.Get(request.item).Value * count;
                        Assert.True(after.coins == before.coins - cost,
                            $"{where}: buying {count} {request.item} cost {before.coins - after.coins}, expected {cost}.");
                        FuzzAssert.AssertOnly(beforeItems, afterItems,
                            new Dictionary<string, int>(StringComparer.Ordinal) { [request.item] = count }, where + " buy");
                        buys++;
                        break;
                    }
                    case "sellItem":
                    {
                        // The stall pays the season's demand on top of the list price.
                        var value = FarmRules.ApplyDemand((int)Math.Round(ItemCatalog.Get(request.item).Value * 1 *
                            ProfileRules.StatFor(FuzzSeed.Profile(world, Farmer), request.item, "value")),
                            after.world.season, request.item);
                        Assert.True(after.coins == before.coins + value,
                            $"{where}: selling one {request.item} paid {after.coins - before.coins}, expected {value}.");
                        FuzzAssert.AssertOnly(beforeItems, afterItems,
                            new Dictionary<string, int>(StringComparer.Ordinal) { [request.item] = -1 }, where + " sell");
                        sells++;
                        break;
                    }
                    case "sellAll":
                        Assert.True(after.coins >= before.coins, $"{where}: selling everything lost money.");
                        foreach (var id in beforeItems.Keys)
                            Assert.True(afterItems.GetValueOrDefault(id) <= beforeItems[id],
                                $"{where}: sellAll added {id}.");
                        break;
                }
                Assert.True(after.coins >= 0, $"{where}: coins went negative.");
                Assert.True(me.weight >= 0, $"{where}: the pack weighs {me.weight} kg.");
            }

            Assert.True(meals > 0, $"seed {seed}: the fuzz never ate.");
            Assert.True(bestMeals > 0, $"seed {seed}: the fuzz never used eatBest.");
            Assert.True(treatments > 0, $"seed {seed}: the fuzz never healed.");
            Assert.True(buys > 0, $"seed {seed}: the fuzz never bought anything.");
            Assert.True(sells > 0, $"seed {seed}: the fuzz never sold anything.");
            Assert.True(equips > 0, $"seed {seed}: the fuzz never equipped anything.");
            Assert.True(refusals > 0, $"seed {seed}: the fuzz never saw a refusal.");
        }
    }

    private static FarmAction Build(Random rng, string kind, Dictionary<string, int> carried)
    {
        var request = new FarmAction { action = kind, commandId = Fuzz.CommandId(rng) };
        switch (kind)
        {
            case "eat":
            {
                // Only draw food the pack actually holds; "fiber" stands in for the refusal case.
                var foods = carried.Where(pair => ItemCatalog.IsFood(pair.Key))
                    .Select(pair => pair.Key).ToArray();
                request.item = foods.Length == 0 ? "fiber" : Fuzz.Pick(rng, foods);
                break;
            }
            case "heal":
                request.item = "bandage";
                break;
            case "drink":
                request.item = rng.Next(2) == 0 ? "tea" : string.Empty;
                break;
            case "equip":
                request.item = Fuzz.Pick(rng, new[] { "axe", "sword", "leatherVest", "bread" });
                break;
            case "emote":
                request.emote = Fuzz.Pick(rng, new[] { "wave", "moonwalk", "bogus" });
                break;
            case "buyItem":
                request.item = Fuzz.Pick(rng, new[] { "bread", "fiber", "stone", "unobtainium" });
                request.amount = rng.Next(0, 4);
                break;
            case "sellItem":
            {
                var ids = carried.Where(pair => ItemCatalog.IsSellable(pair.Key))
                    .Select(pair => pair.Key).ToArray();
                request.item = ids.Length == 0 ? "fiber" : Fuzz.Pick(rng, ids);
                request.amount = 1;
                break;
            }
        }
        return request;
    }
}

// Doors, PvP flags and the dealership: the last rules verbs that were only covered by targeted
// tests. Entering moves the session into a room, buying charges exactly the list price, and a
// refusal never changes a coin, an item, a room or the revision.
public sealed class TravelFuzzTests
{
    private static readonly int[] Seeds = { 3, 55 };
    private const int Steps = 24;
    private const string Wanderer = "Wanderer";

    [Fact]
    public void Fuzzed_travel_and_purchases_move_only_their_declared_state()
    {
        foreach (var seed in Seeds)
        {
            var rng = new Random(seed);
            var world = new TestWorld();
            var now = world.Clock.GetUtcNow().ToUnixTimeMilliseconds();
            var profile = ProfileData.Create(Wanderer, now) with
            {
                Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["fiber"] = 1 },
                Health = 100, Hunger = 100, Thirst = 100, Fatigue = 100, Hygiene = 100
            };
            world.Store.Save(new FarmData
            {
                WorldStartUnixMs = FuzzSeed.Morning(world), Coins = 3000,
                Profiles = new Dictionary<string, ProfileData>(StringComparer.Ordinal) { [Wanderer] = profile }
            });
            world.Restart();
            var token = world.Player(Wanderer).token;
            var enters = 0; var exits = 0; var toggles = 0; var purchases = 0; var refusals = 0;

            for (var step = 0; step < Steps; step++)
            {
                var where = $"seed {seed} step {step}";
                var kind = Fuzz.Pick(rng, new[] { "enter", "enter", "exitInterior", "togglePvp", "buyVehicle" });
                var room = Fuzz.Pick(rng, InteriorCatalog.All);
                var vehicle = Fuzz.Pick(rng, GameWorld.Vehicles);

                // Walking is only meaningful outdoors; a step that needs the open world leaves first.
                var standing = world.Snapshot(token).players.Single(player => player.name == Wanderer);
                if (kind != "exitInterior" && !string.IsNullOrEmpty(standing.interiorId))
                {
                    if (world.Act(token, new FarmAction { action = "exitInterior", commandId = Fuzz.CommandId(rng) }).ok)
                        exits++;
                }
                if (kind == "enter") world.Walk(token, room.DoorX, room.DoorZ);
                else if (kind == "buyVehicle")
                {
                    var dealer = GameWorld.Point("dealer");
                    world.Walk(token, dealer.X, dealer.Z);
                }
                else if (kind == "togglePvp") world.Walk(token, GameWorld.Spawn.X, GameWorld.Spawn.Z);

                var before = world.Snapshot(token);
                FuzzAssert.SnapshotIsLegal(before, where);
                var me = before.players.Single(player => player.name == Wanderer);
                var beforeItems = FuzzAssert.Items(before, Wanderer);
                var request = kind switch
                {
                    "enter" => new FarmAction { action = "enter", interiorId = room.Id },
                    "buyVehicle" => new FarmAction
                    {
                        action = "buyVehicle",
                        vehicle = rng.Next(8) == 0 ? "rocket" : vehicle.Id
                    },
                    _ => new FarmAction { action = kind }
                };
                request.commandId = Fuzz.CommandId(rng);
                var result = world.Farm.Act(token, request);
                Assert.True(result.StatusCode is 200 or 400,
                    $"{where}: {kind} answered {result.StatusCode}: {result.ErrorMessage}");
                if (result.StatusCode == 400)
                {
                    // An unknown vehicle id is a malformed envelope, not a rule refusal.
                    refusals++;
                    var untouched = world.Snapshot(token);
                    Assert.True(untouched.revision == before.revision,
                        $"{where}: a rejected {kind} bumped revision {before.revision} -> {untouched.revision}.");
                    Assert.True(untouched.coins == before.coins, $"{where}: a rejected {kind} moved coins.");
                    continue;
                }
                var reply = result.Value!;
                var after = reply.farm;
                FuzzAssert.SnapshotIsLegal(after, where + " after " + kind);
                var afterMe = after.players.Single(player => player.name == Wanderer);
                FuzzAssert.AssertOnly(beforeItems, FuzzAssert.Items(after, Wanderer),
                    FuzzAssert.NoChange, where + " " + kind);

                if (!reply.ok)
                {
                    refusals++;
                    Assert.True(after.revision == before.revision,
                        $"{where}: a refused {kind} bumped revision {before.revision} -> {after.revision}.");
                    Assert.True(after.coins == before.coins,
                        $"{where}: a refused {kind} moved coins {before.coins} -> {after.coins}.");
                    Assert.True(afterMe.interiorId == me.interiorId,
                        $"{where}: a refused {kind} moved the player between rooms.");
                    continue;
                }

                Assert.True(after.revision == before.revision + 1,
                    $"{where}: a successful {kind} bumped revision {before.revision} -> {after.revision}.");
                switch (kind)
                {
                    case "enter":
                        Assert.True(afterMe.interiorId == room.Id,
                            $"{where}: entering {room.Id} left the player in '{afterMe.interiorId}'.");
                        Assert.True(after.coins == before.coins, $"{where}: entering cost coins.");
                        enters++;
                        break;
                    case "exitInterior":
                        Assert.True(string.IsNullOrEmpty(afterMe.interiorId),
                            $"{where}: stepping out left the player in '{afterMe.interiorId}'.");
                        Assert.True(after.coins == before.coins, $"{where}: stepping out cost coins.");
                        exits++;
                        break;
                    case "togglePvp":
                        Assert.True(afterMe.pvp == !me.pvp,
                            $"{where}: the PvP flag did not flip ({me.pvp} -> {afterMe.pvp}).");
                        Assert.True(after.coins == before.coins, $"{where}: toggling PvP cost coins.");
                        toggles++;
                        break;
                    default:
                    {
                        var def = GameWorld.Vehicle(request.vehicle)!;
                        Assert.True(after.coins == before.coins - def.Price,
                            $"{where}: a {def.Id} cost {before.coins - after.coins}, expected {def.Price}.");
                        Assert.True(afterMe.vehicle == def.Id,
                            $"{where}: bought {def.Id} but own '{afterMe.vehicle}'.");
                        Assert.False(afterMe.mounted, $"{where}: a new vehicle arrived mounted.");
                        purchases++;
                        break;
                    }
                }
                Assert.True(after.coins >= 0, $"{where}: coins went negative.");
            }

            Assert.True(enters > 0, $"seed {seed}: the fuzz never entered a room.");
            Assert.True(exits > 0, $"seed {seed}: the fuzz never stepped outside.");
            Assert.True(toggles > 0, $"seed {seed}: the fuzz never toggled PvP.");
            Assert.True(purchases > 0, $"seed {seed}: the fuzz never bought a vehicle.");
            Assert.True(refusals > 0, $"seed {seed}: the fuzz never saw a refusal.");
        }
    }
}
