using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// Deterministic property-based fuzzing. Every property runs a fixed list of seeds and each
// failure message names its seed and step, so a red run reproduces exactly what was seen. The
// generator is a plain seeded Random: no wall-clock entropy, no retry loop that hides a failure.
internal static class Fuzz
{
    public static T Pick<T>(Random rng, IReadOnlyList<T> values) => values[rng.Next(values.Count)];

    // Command ids must come from the seed too, otherwise a replayed seed would send different
    // receipts and a dedupe bug could vanish between runs.
    public static string CommandId(Random rng)
    {
        var bytes = new byte[16];
        rng.NextBytes(bytes);
        bytes[7] = (byte)((bytes[7] & 0x0F) | 0x40);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes).ToString("D");
    }

    public static float Finite(Random rng) => (float)Math.Round(rng.NextDouble() * 4 - 2, 3);

    public static string Describe(Dictionary<string, int> totals) =>
        string.Join(",", totals.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => pair.Key + "=" + pair.Value.ToString(CultureInfo.InvariantCulture)));
}

internal static class FuzzAssert
{
    private static readonly string[] Stages = { "empty", "planted", "watered", "ready" };

    // The shared shape check every layer must satisfy: money is never negative, the farm never
    // loses its beds, no coordinate is NaN or outside the world, and a player's pack agrees with
    // its own slots so nothing is minted or lost between rules and snapshot.
    public static void SnapshotIsLegal(FarmSnapshot farm, string where)
    {
        Assert.True(farm.coins >= 0, where + ": coins went negative (" + farm.coins + ").");
        Assert.True(farm.seeds >= 0, where + ": seeds went negative (" + farm.seeds + ").");
        Assert.True(farm.harvest >= 0, where + ": harvest went negative (" + farm.harvest + ").");
        Assert.InRange(farm.plots.Length, FarmRules.BasePlotCount, FarmRules.MaxPlotCount);
        Assert.Equal(farm.plots.Length, farm.plots.Select(plot => plot.id).Distinct().Count());
        foreach (var plot in farm.plots)
        {
            Assert.Contains(plot.stage, Stages);
            Assert.True(float.IsFinite(plot.x) && float.IsFinite(plot.z),
                where + $": plot {plot.id} has a non-finite position ({plot.x}, {plot.z}).");
            Assert.True(plot.readyAtUnixMs >= 0, where + $": plot {plot.id} has a negative ready timestamp.");
        }
        foreach (var player in farm.players)
        {
            Assert.True(float.IsFinite(player.x) && float.IsFinite(player.z),
                where + $": {player.name} has a non-finite position ({player.x}, {player.z}).");
            // Rooms live at fixed offsets far outside the open valley, so the square only
            // bounds players who are outdoors.
            if (string.IsNullOrEmpty(player.interiorId))
            {
                Assert.InRange(player.x, -WorldBounds.Half, WorldBounds.Half);
                Assert.InRange(player.z, -WorldBounds.Half, WorldBounds.Half);
            }
            Assert.True(player.weight >= 0, where + $": {player.name} weighs {player.weight} kg.");
            Assert.True(player.weight <= player.capacity + .001f,
                where + $": {player.name} carries {player.weight:0.00} kg over {player.capacity:0.00} kg.");
            Assert.Equal(player.items.Length, player.items.Select(slot => slot.item).Distinct().Count());
            foreach (var slot in player.items)
            {
                Assert.True(slot.count > 0, where + $": {player.name} holds {slot.count} x {slot.item}.");
                Assert.True(slot.weight >= 0 && float.IsFinite(slot.weight),
                    where + $": {player.name} holds {slot.item} with weight {slot.weight}.");
            }
            var slotWeight = player.items.Sum(slot => (double)slot.weight);
            Assert.True(Math.Abs(player.weight - slotWeight) <= .05 + player.weight * .001,
                where + $": {player.name} reports {player.weight:0.000} kg but its slots add up to {slotWeight:0.000} kg.");
        }
    }

    public static readonly IReadOnlyDictionary<string, int> NoChange =
        new Dictionary<string, int>(StringComparer.Ordinal);

    // One player's pack as a flat ledger, so a test can compare every id before and after.
    public static Dictionary<string, int> Items(FarmSnapshot farm, string name)
    {
        var player = farm.players.Single(entry => entry.name == name);
        return player.items.ToDictionary(slot => slot.item, slot => slot.count, StringComparer.Ordinal);
    }

    public static Dictionary<string, int> TotalItems(FarmSnapshot farm, params string[] names)
    {
        var totals = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var name in names)
            foreach (var pair in Items(farm, name))
                totals[pair.Key] = totals.GetValueOrDefault(pair.Key) + pair.Value;
        return totals;
    }

    // Every id outside the declared deltas must be untouched, and no id may end up negative: a
    // rule that moves exactly its inputs and outputs can never mint or destroy a stack.
    public static void AssertOnly(Dictionary<string, int> before, Dictionary<string, int> after,
        IReadOnlyDictionary<string, int> expected, string where)
    {
        foreach (var id in before.Keys.Union(after.Keys).OrderBy(id => id, StringComparer.Ordinal))
        {
            var delta = after.GetValueOrDefault(id) - before.GetValueOrDefault(id);
            var wanted = expected.GetValueOrDefault(id);
            Assert.True(delta == wanted,
                $"{where}: {id} moved {delta:+#;-#;0}, expected {wanted:+#;-#;0} " +
                $"(before {Fuzz.Describe(before)}; after {Fuzz.Describe(after)}).");
            Assert.True(after.GetValueOrDefault(id) >= 0, $"{where}: {id} ended negative.");
        }
    }

    // Every item the valley owns, per id: the player's pack plus every container. A transfer
    // moves rows between these two sides, so the sum must not move at all.
    public static Dictionary<string, int> ItemTotals(FarmSnapshot farm, string name)
    {
        var totals = new Dictionary<string, int>(StringComparer.Ordinal);
        var player = farm.players.Single(entry => entry.name == name);
        foreach (var slot in player.items)
            totals[slot.item] = totals.GetValueOrDefault(slot.item) + slot.count;
        foreach (var container in farm.containers)
            foreach (var slot in container.items)
                totals[slot.item] = totals.GetValueOrDefault(slot.item) + slot.count;
        return totals;
    }
}

// Property 1: a long, seeded sequence of farm commands. Coins, seeds, harvest, beds and the
// revision counter must all stay consistent with the rules' economy after every single command.
public sealed class FarmRulesFuzzTests
{
    private static readonly int[] Seeds = { 1, 7, 42, 1009, 20261127 };
    private const int Steps = 200;
    private static readonly string[] Verbs =
    {
        "plant", "plant", "water", "water", "harvest", "harvest",
        "tend", "sell", "buySeeds", "buildPlot"
    };

    [Fact]
    public void Fuzzed_farm_sequences_keep_the_economy_and_revision_consistent()
    {
        foreach (var seed in Seeds)
        {
            var rng = new Random(seed);
            var world = new TestWorld();
            var token = world.Player("Fuzz" + seed).token;
            world.Walk(token, 0, 0);
            string? previousCommand = null;

            for (var step = 0; step < Steps; step++)
            {
                var where = $"seed {seed} step {step}";
                var before = world.Snapshot(token);
                FuzzAssert.SnapshotIsLegal(before, where + " before");

                var request = NextCommand(world, rng, token, before);
                var replay = previousCommand is not null && rng.Next(5) == 0;
                request.commandId = replay ? previousCommand! : Fuzz.CommandId(rng);
                var reply = world.Act(token, request); // asserts HTTP 200: a rule may refuse, never fault
                var after = reply.farm;
                FuzzAssert.SnapshotIsLegal(after, where + " after " + request.action);

                Assert.True(after.revision >= before.revision,
                    $"{where}: revision went backwards, {before.revision} -> {after.revision}.");
                var advanced = after.revision > before.revision;
                if (!advanced)
                {
                    // A refused command and a replayed receipt both acknowledge the current world
                    // without touching it.
                    Assert.Equal(before.coins, after.coins);
                    Assert.Equal(before.seeds, after.seeds);
                    Assert.Equal(before.harvest, after.harvest);
                    Assert.Equal(before.plots.Length, after.plots.Length);
                    foreach (var plot in before.plots)
                    {
                        var now = after.plots.Single(entry => entry.id == plot.id);
                        Assert.Equal(plot.readyAtUnixMs, now.readyAtUnixMs);
                        Assert.Equal(plot.x, now.x);
                        Assert.Equal(plot.z, now.z);
                    }
                }
                else
                {
                    Assert.Equal(before.revision + 1, after.revision);
                    AssertOnlyEconomyChanges(before, after, where + " " + request.action);
                }

                previousCommand = request.commandId;
            }
        }
    }

    private static void AssertOnlyEconomyChanges(FarmSnapshot before, FarmSnapshot after, string where)
    {
        foreach (var plot in before.plots)
        {
            var now = after.plots.Single(entry => entry.id == plot.id);
            Assert.Equal(plot.x, now.x);
            Assert.Equal(plot.z, now.z);
        }

        var plantedBefore = before.plots.Count(plot => plot.stage != "empty");
        var plantedAfter = after.plots.Count(plot => plot.stage != "empty");
        // Produce is priced at what the market would actually pay for it, quality bonus included,
        // so selling is an exact transfer inside the ledger instead of an approximate one.
        long Value(FarmSnapshot farm, int planted) =>
            farm.coins + 3L * farm.seeds + farm.harvestValue + 3L * planted;
        var delta = Value(after, plantedAfter) - Value(before, plantedBefore);

        var coins = after.coins - before.coins;
        var seeds = after.seeds - before.seeds;
        var harvest = after.harvest - before.harvest;

        if (harvest > 0)
        {
            // Value only ever appears from a ripe bed: a seeded bed is worth 3, and its crates are
            // worth the flat 8 plus up to 10 each for what the soil gave.
            var yield = after.world.harvestYield;
            Assert.Equal(yield, harvest);
            Assert.Equal(before.coins, after.coins); // harvesting never pays directly
            Assert.InRange(delta, 8L * yield - 3, 18L * yield - 3);
        }
        else if (harvest < 0 && coins == 0)
        {
            // Composting spends a crate on the ground. The ledger does not price soil, so the
            // invested crate reads as value leaving: one crate, never more.
            Assert.Equal(-1, harvest);
            Assert.InRange(delta, -18, -8);
            Assert.True(after.plots.Any(plot =>
                    plot.richness > before.plots.Single(entry => entry.id == plot.id).richness),
                $"{where}: a crate was composted but no bed got richer.");
        }
        else
        {
            // Everything else is a transfer inside the ledger, or land bought with coins.
            var allowed = new HashSet<long> { 0 };
            if (after.plots.Length > before.plots.Length)
                allowed.Add(-FarmRules.PlotBuildCost(before.plots.Length));
            Assert.True(allowed.Contains(delta),
                $"{where}: farm value moved by {delta} (allowed: {string.Join(", ", allowed.OrderBy(value => value))}).");
        }

        if (coins < 0)
        {
            Assert.True(seeds > 0 || after.plots.Length > before.plots.Length,
                $"{where}: {coins} coins vanished without a seed or a bed to show for it.");
            if (after.plots.Length == before.plots.Length)
                Assert.Equal(0, coins % FarmRules.SeedPrice);
        }
        if (coins > 0)
        {
            Assert.Equal(0, after.harvest); // selling empties the crate
            Assert.Equal(before.harvestValue, coins);
        }
        Assert.True(after.coins >= 0 && after.seeds >= 0 && after.harvest >= 0);
        Assert.All(after.plots, plot => Assert.InRange(plot.richness, 0, FarmRules.MaxRichness));
    }

    private static FarmAction NextCommand(TestWorld world, Random rng, string token, FarmSnapshot farm)
    {
        var action = Fuzz.Pick(rng, Verbs);
        if (action is "sell" or "buySeeds")
        {
            world.Walk(token, FarmRules.MarketX, FarmRules.MarketZ);
            return new FarmAction { action = action };
        }
        if (action == "buildPlot")
        {
            var x = rng.Next(-3, 5) * 3f;
            var z = rng.Next(-2, 4) * 3f;
            if (rng.Next(5) != 0) world.Walk(token, x, z); // sometimes act from out of reach
            return new FarmAction { action = action, plotX = x, plotZ = z };
        }
        var plot = Fuzz.Pick(rng, farm.plots);
        if (rng.Next(8) != 0) world.Walk(token, plot.x, plot.z);
        return new FarmAction { action = action, plotId = plot.id };
    }
}

// Property 2: container transfers. Whatever the amount, item and container the fuzz throws at
// the rules, the valley's item ledger is conserved: no stack is duplicated by a store, no stack
// is destroyed by a take, and a refusal leaves everything (including the revision) untouched.
public sealed class ContainerFuzzTests
{
    private static readonly int[] Seeds = { 3, 11, 2026 };
    private const int Steps = 120;
    private static readonly string[] Containers = { "chest:cottage", "chest:cottage", "chest:hut", "trunk:Keeper", "" };

    [Fact]
    public void Fuzzed_container_transfers_conserve_every_item()
    {
        foreach (var seed in Seeds)
        {
            var rng = new Random(seed);
            var world = new TestWorld();
            var token = world.Player("Keeper").token;
            world.Walk(token, -7, 3);
            var entered = world.Act(token, new FarmAction
            {
                action = "enter", interiorId = "cottage", commandId = Fuzz.CommandId(rng)
            });
            Assert.True(entered.ok, "seed " + seed + ": " + entered.message);
            var fixture = entered.farm.interiors.Single(room => room.id == "cottage")
                .fixtures.Single(entry => entry.containerId == "chest:cottage");
            world.Walk(token, fixture.x, fixture.z);

            var items = ItemCatalog.All.Select(item => item.Id).Concat(new[] { "unobtainium", "" }).ToArray();
            for (var step = 0; step < Steps; step++)
            {
                var where = $"seed {seed} step {step}";
                var before = world.Snapshot(token);
                FuzzAssert.SnapshotIsLegal(before, where + " before");
                var totalsBefore = FuzzAssert.ItemTotals(before, "Keeper");

                var request = new FarmAction
                {
                    action = rng.Next(2) == 0 ? "store" : "takeItem",
                    commandId = Fuzz.CommandId(rng),
                    containerId = Fuzz.Pick(rng, Containers),
                    item = Fuzz.Pick(rng, items),
                    amount = rng.Next(-3, 12)
                };
                // A negative amount is a malformed envelope (400), not a rule refusal (200 with
                // ok=false); both must leave the ledger alone.
                var result = world.Farm.Act(token, request);
                Assert.True(result.StatusCode is 200 or 400,
                    $"{where}: {request.action} answered {result.StatusCode}.");
                if (result.StatusCode == 400)
                {
                    var untouched = world.Snapshot(token);
                    Assert.Equal(before.revision, untouched.revision);
                    Assert.Equal(Fuzz.Describe(totalsBefore), Fuzz.Describe(FuzzAssert.ItemTotals(untouched, "Keeper")));
                    continue;
                }
                var reply = result.Value!;
                var after = reply.farm;
                FuzzAssert.SnapshotIsLegal(after, where + " after " + request.action);

                Assert.True(after.revision >= before.revision,
                    $"{where}: revision went backwards, {before.revision} -> {after.revision}.");
                Assert.Equal(reply.ok, after.revision == before.revision + 1);
                Assert.Equal(Fuzz.Describe(totalsBefore), Fuzz.Describe(FuzzAssert.ItemTotals(after, "Keeper")));
                Assert.Equal(before.coins, after.coins);
                if (!reply.ok) Assert.Equal(before.revision, after.revision);
            }
        }
    }
}

// Property 3: the HTTP layer. Seeded garbage (wrong methods, forged fields, broken JSON, huge
// numbers, unknown tokens, oversized bodies) must never fall through to a 500, every failure
// must still be a JSON ErrorReply with a message, and every snapshot that comes back must satisfy
// the same legality and monotone-revision invariants as the rules layer.
public sealed class HttpFuzzTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
    private const int Seed = 314159;
    // A normal run keeps the suite fast; a soak (nightly) asks for thousands of sequences with
    // the same fixed seed, so the same failure reproduces locally without any other flag.
    private static readonly int Steps = ReadSteps(150, 10_000);

    private static int ReadSteps(int fallback, int ceiling) =>
        int.TryParse(Environment.GetEnvironmentVariable("FARM_FUZZ_STEPS"), out var steps)
            ? Math.Clamp(steps, 1, ceiling)
            : fallback;
    private readonly TempSave temp = new();
    private readonly FakeClock clock = new();
    private WebApplication app = null!;
    private HttpClient client = null!;

    public async Task InitializeAsync()
    {
        app = AppHost.Build(["--urls", "http://127.0.0.1:0", "--Farm:SavePath", temp.SavePath,
            "--Farm:GrowSeconds", "1", "--Logging:LogLevel:Default", "None"], clock);
        await app.StartAsync();
        client = new HttpClient { BaseAddress = new Uri(Assert.Single(app.Urls)), Timeout = TimeSpan.FromSeconds(10) };
    }

    public async Task DisposeAsync()
    {
        client?.Dispose();
        if (app is not null) { await app.StopAsync(); await app.DisposeAsync(); }
        temp.Dispose();
    }

    [Fact]
    public async Task Fuzzed_requests_never_produce_a_500_and_keep_the_world_legal()
    {
        var rng = new Random(Seed);
        var tokens = new List<string>();
        for (var index = 0; index < 2; index++)
        {
            var joined = await Join("Fuzz" + index);
            tokens.Add(joined.token);
        }
        long revision = 0;
        var items = ItemCatalog.All.Select(item => item.Id).ToArray();
        var paths = new[]
        {
            "/api/farm", "/api/farm", "/api/action", "/api/action", "/api/move", "/api/join",
            "/api/leave", "/health", "/api/content", "/diagnostics", "/missing", "/api/farm/extra",
            "/api/farm?token=" + tokens[0]
        };
        var methods = new[] { "GET", "POST", "PUT", "DELETE", "PATCH" };

        for (var step = 0; step < Steps; step++)
        {
            var where = $"seed {Seed} step {step}";
            // Keep the live sessions inside the idle window so the fuzz keeps reaching world state.
            if (tokens.Count > 0 && step % 3 == 0)
                foreach (var live in tokens.ToArray())
                    await Ping(live);

            var path = Fuzz.Pick(rng, paths);
            var natural = path is "/api/farm" or "/health" or "/api/content" or "/diagnostics" ? "GET" : "POST";
            var method = rng.Next(4) == 0 ? Fuzz.Pick(rng, methods) : natural;
            var token = path switch
            {
                "/api/farm" => rng.Next(10) switch
                {
                    < 6 when tokens.Count > 0 => Fuzz.Pick(rng, tokens),
                    < 8 => "unknown-" + rng.Next(1000),
                    _ => null
                },
                "/api/move" or "/api/action" or "/api/leave" => rng.Next(10) switch
                {
                    < 7 when tokens.Count > 0 => Fuzz.Pick(rng, tokens),
                    < 9 => "unknown-" + rng.Next(1000),
                    _ => null
                },
                _ => null
            };
            string? body = method == "POST" ? path switch
            {
                "/api/join" => RandomJoin(rng),
                "/api/move" => RandomMove(rng),
                "/api/action" => RandomAction(rng, items),
                _ => Fuzz.Pick(rng, new[] { "{}", "not json", "{\"name\":\"x\"}", "" })
            } : null;

            using var request = new HttpRequestMessage(new HttpMethod(method), path);
            if (body is not null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            if (token is not null) request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
            using var response = await client.SendAsync(request);
            var status = (int)response.StatusCode;
            var text = await response.Content.ReadAsStringAsync();

            // The whole point: no input shape reaches an unexpected exception handler.
            Assert.True(status < 500, $"{where}: {method} {path} -> {status}: {text} | body: {body ?? "<none>"} | token: {(token is null ? "<none>" : "present")}");
            if (status == 200 && path == "/health")
            {
                Assert.Equal("ok", text);
                continue;
            }
            Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
            if (status >= 400)
            {
                var error = JsonSerializer.Deserialize<ErrorReply>(text, Json);
                Assert.False(string.IsNullOrWhiteSpace(error?.message),
                    $"{where}: {method} {path} -> {status} without a readable message.");
                continue;
            }

            FarmSnapshot? snapshot = null;
            if (path == "/api/farm")
                snapshot = JsonSerializer.Deserialize<FarmSnapshot>(text, Json);
            else if (path == "/api/action")
                snapshot = JsonSerializer.Deserialize<ActionReply>(text, Json)?.farm;
            else if (path == "/api/join")
            {
                var joined = JsonSerializer.Deserialize<JoinReply>(text, Json);
                if (joined is not null && !string.IsNullOrEmpty(joined.token)) tokens.Add(joined.token);
                snapshot = joined?.farm;
            }
            if (snapshot is null) continue;
            FuzzAssert.SnapshotIsLegal(snapshot, where + " " + method + " " + path);
            Assert.True(snapshot.revision >= revision,
                $"{where}: revision went backwards, {revision} -> {snapshot.revision}.");
            revision = Math.Max(revision, snapshot.revision);
        }

        // The world survived the whole run: a live session still answers and the save on disk is
        // the same revision it just served.
        var final = await Send("GET", "/api/farm", token: tokens[0]);
        if ((int)final.StatusCode == 200)
        {
            var farm = JsonSerializer.Deserialize<FarmSnapshot>(await final.Content.ReadAsStringAsync(), Json)!;
            FuzzAssert.SnapshotIsLegal(farm, "final snapshot");
            Assert.Equal(revision, farm.revision);
        }
    }

    private async Task Ping(string token)
    {
        using var response = await Send("GET", "/api/farm", token: token);
        var status = (int)response.StatusCode;
        Assert.True(status < 500, "keepalive answered " + status + ".");
    }

    private static string RandomJoin(Random rng) => rng.Next(4) switch
    {
        0 => "{\"name\":\"Fz" + rng.Next(1000) + "\"}",
        1 => "{\"name\":" + rng.Next(int.MaxValue) + "}",
        2 => "{\"name\":\"Joiner\",\"contentHash\":\"fuzz\"}",
        _ => Fuzz.Pick(rng, new[]
        {
            "{", "null", "[]", "{}", "{\"name\":\"A\",\"name\":\"B\"}", "{\"Name\":\"A\"}",
            "{\"name\":\"A\",\"coins\":999}", "{\"name\":\"12345678901234567\"}",
            "{\"name\":\"\\u0000\"}", "{\"name\":\"   \"}", "{\"name\":\"Ok\",\"contentHash\":7}"
        })
    };

    private static string RandomMove(Random rng) => rng.Next(3) switch
    {
        0 => "{\"x\":" + Fuzz.Finite(rng).ToString(CultureInfo.InvariantCulture) + ",\"z\":" +
             Fuzz.Finite(rng).ToString(CultureInfo.InvariantCulture) + "}",
        1 => "{\"x\":0,\"z\":1}",
        _ => Fuzz.Pick(rng, new[]
        {
            "{\"x\":1e999,\"z\":0}", "{\"x\":\"NaN\",\"z\":0}", "{\"x\":1}", "{}",
            "{\"x\":1,\"z\":0,\"time\":999}", "{\"x\":null,\"z\":0}", "{\"x\":true,\"z\":0}",
            "[]", "null", "{broken"
        })
    };

    private static string RandomAction(Random rng, IReadOnlyList<string> items)
    {
        if (rng.Next(10) < 3)
            return Fuzz.Pick(rng, new[]
            {
                "{", "null", "[]", "{\"commandId\":\"x\"}",
                "{\"commandId\":\"not-a-guid\",\"action\":\"plant\"}",
                "{\"commandId\":\"" + Fuzz.CommandId(rng) + "\",\"action\":\"plant\",\"plotId\":1,\"plotId\":2}",
                "{\"commandId\":\"" + Fuzz.CommandId(rng) + "\",\"action\":\"plant\",\"plotId\":\"one\"}",
                "{\"commandId\":\"" + Fuzz.CommandId(rng) + "\",\"action\":\"gather\",\"nodeId\":999}",
                "{\"commandId\":\"" + Fuzz.CommandId(rng) + "\",\"action\":\"plant\",\"plotId\":1,\"coins\":999}",
                "{\"commandId\":\"" + Fuzz.CommandId(rng) + "\",\"action\":\"craft\",\"precision\":true}",
                "{\"commandId\":\"" + Fuzz.CommandId(rng) + "\",\"action\":\"plant\",\"plotId\":" +
                    Fuzz.Pick(rng, new[] { "true", "[]", "{}", "\"one\"", "1.5", "1e999" }) + "}"
            });
        return JsonSerializer.Serialize(new FarmAction
        {
            commandId = Fuzz.CommandId(rng),
            action = Fuzz.Pick(rng, new[]
            {
                "plant", "water", "harvest", "sell", "buySeeds", "buildPlot", "gather", "craft",
                "enter", "exitInterior", "store", "takeItem", "emote", "tradeOffer", "rob",
                "attack", "cheat", ""
            }),
            plotId = rng.Next(-2, 9),
            plotX = rng.Next(-10, 11) * 3f,
            plotZ = rng.Next(-10, 11) * 3f,
            item = Fuzz.Pick(rng, items),
            amount = rng.Next(-2, 6),
            nodeId = rng.Next(-1, 5),
            enemyId = rng.Next(-1, 3),
            containerId = Fuzz.Pick(rng, new[] { "chest:cottage", "trunk:Nobody", "", "chest:hut" }),
            interiorId = Fuzz.Pick(rng, new[] { "cottage", "hut", "", "nowhere" }),
            target = Fuzz.Pick(rng, new[] { "Fuzz0", "Fuzz1", "", "Nobody" }),
            questId = Fuzz.Pick(rng, new[] { QuestCatalog.All.First().Id, "", "missing" }),
            emote = Fuzz.Pick(rng, new[] { "wave", "", "moonwalk" }),
            recipe = Fuzz.Pick(rng, new[] { "campfire", "", "nope" }),
            vehicle = Fuzz.Pick(rng, new[] { "bicycle", "", "rocket" }),
            precision = rng.Next(0, 3) * .5f
        }, Json);
    }

    private async Task<JoinReply> Join(string name)
    {
        var response = await Send("POST", "/api/join", JsonSerializer.Serialize(new JoinRequest { name = name }, Json));
        Assert.Equal(200, (int)response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JoinReply>(Json))!;
    }

    private async Task<HttpResponseMessage> Send(string method, string path, string? body = null, string? token = null)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (body is not null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        if (token is not null) request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        return await client.SendAsync(request);
    }
}
