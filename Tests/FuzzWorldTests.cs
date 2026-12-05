using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// Seeded property-based fuzzing for the world half of the rules layer: gathering, crafting,
// barter and quests. The generator is a seeded Random and command ids come from that seed, so a
// failure names a seed and step that reproduce exactly. The rules may refuse (200 with ok=false)
// or reject a malformed envelope (400); both must leave the world untouched.
public sealed class GatherCraftFuzzTests
{
    private static readonly int[] Seeds = { 5, 21, 777, 20261127 };
    private const int Steps = 50;
    private const string Maker = "Maker";

    [Fact]
    public void Fuzzed_gathering_and_crafting_move_only_their_declared_items()
    {
        foreach (var seed in Seeds)
        {
            var rng = new Random(seed);
            var world = new TestWorld();
            SeedMaker(world);
            var token = world.Player(Maker).token;
            FarmAction? previous = null;
            var gathers = 0;
            var crafts = 0;
            var replays = 0;

            for (var step = 0; step < Steps; step++)
            {
                var where = $"seed {seed} step {step}";
                var before = world.Snapshot(token);
                FuzzAssert.SnapshotIsLegal(before, where);
                var beforeItems = FuzzAssert.Items(before, Maker);

                var request = NextCommand(world, rng, token);
                var replay = previous is not null && rng.Next(4) == 0;
                if (replay)
                {
                    replays++;
                    request = previous!;
                }
                else request.commandId = Fuzz.CommandId(rng);

                var result = world.Farm.Act(token, request);
                Assert.True(result.StatusCode is 200 or 400,
                    $"{where}: {request.action} answered {result.StatusCode}: {result.ErrorMessage}");
                var after = world.Snapshot(token);
                FuzzAssert.SnapshotIsLegal(after, where + " after");
                var afterItems = FuzzAssert.Items(after, Maker);
                Assert.Equal(before.coins, after.coins);
                Assert.Equal(before.seeds, after.seeds);
                Assert.Equal(before.harvest, after.harvest);

                if (result.StatusCode == 400)
                {
                    Assert.Equal(before.revision, after.revision);
                    FuzzAssert.AssertOnly(beforeItems, afterItems, FuzzAssert.NoChange, where + " envelope");
                    previous = null; // a rejected envelope is never remembered
                    continue;
                }
                var reply = result.Value!;
                if (replay || !reply.ok)
                {
                    Assert.Equal(before.revision, after.revision);
                    FuzzAssert.AssertOnly(beforeItems, afterItems, FuzzAssert.NoChange,
                        where + (replay ? " replay" : " refusal"));
                }
                else
                {
                    Assert.Equal(before.revision + 1, after.revision);
                    if (request.action == "gather")
                    {
                        gathers++;
                        AssertGather(beforeItems, afterItems, request, where);
                    }
                    else
                    {
                        crafts++;
                        AssertCraft(beforeItems, afterItems, request, where);
                    }
                }
                previous = request;
            }
            // A property run that only ever saw refusals would prove nothing; the seeds are fixed,
            // so these minimums are stable and a regression in reachability shows up as a failure.
            Assert.True(gathers > 0, $"seed {seed}: the fuzz never completed a gather.");
            Assert.True(crafts > 0, $"seed {seed}: the fuzz never completed a craft.");
            Assert.True(replays > 0, $"seed {seed}: the fuzz never replayed a receipt.");
        }
    }

    private static void AssertGather(Dictionary<string, int> before, Dictionary<string, int> after,
        FarmAction request, string where)
    {
        var node = GameWorld.Node(request.nodeId);
        var gained = after.GetValueOrDefault(node.Item) - before.GetValueOrDefault(node.Item);
        Assert.InRange(gained, 1, node.Max + 1);
        FuzzAssert.AssertOnly(before, after,
            new Dictionary<string, int>(StringComparer.Ordinal) { [node.Item] = gained },
            where + " gather node " + node.Id);
    }

    private static void AssertCraft(Dictionary<string, int> before, Dictionary<string, int> after,
        FarmAction request, string where)
    {
        var recipe = RecipeCatalog.Find(request.recipe)!;
        var deltas = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (id, count) in recipe.Cost) deltas[id] = -count;
        if (deltas.TryGetValue(recipe.Output, out var already)) deltas[recipe.Output] = already + recipe.OutputCount;
        else deltas[recipe.Output] = recipe.OutputCount;
        FuzzAssert.AssertOnly(before, after, deltas, where + " craft " + recipe.Id);
    }

    private static void SeedMaker(TestWorld world)
    {
        world.Store.Save(new FarmData
        {
            Profiles = new Dictionary<string, ProfileData>(StringComparer.Ordinal)
            {
                [Maker] = ProfileData.Create(Maker, world.Clock.GetUtcNow().ToUnixTimeMilliseconds()) with
                {
                    Outfit = "explorer",
                    Tool = "axe",
                    Items = new Dictionary<string, int>(StringComparer.Ordinal)
                    {
                        ["axe"] = 1, ["pickaxe"] = 1, ["rod"] = 1,
                        ["wood"] = 8, ["stone"] = 8, ["fiber"] = 10,
                        ["berry"] = 6, ["mushroom"] = 6, ["crop"] = 4, ["fish"] = 2, ["ironOre"] = 2
                    }
                }
            }
        });
        world.Restart();
    }

    private static FarmAction NextCommand(TestWorld world, Random rng, string token)
    {
        if (rng.Next(3) != 0)
        {
            var node = GameWorld.Nodes[rng.Next(GameWorld.Nodes.Length)];
            if (rng.Next(4) != 0) world.Walk(token, node.X, node.Z);
            var nodeId = rng.Next(8) == 0 ? rng.Next(-1, GameWorld.Nodes.Length + 3) : node.Id;
            return new FarmAction { action = "gather", nodeId = nodeId };
        }
        var recipe = Fuzz.Pick(rng, RecipeCatalog.All);
        if (recipe.Station is "workbench" or "forge" && rng.Next(4) != 0)
        {
            var poi = GameWorld.Point(recipe.Station);
            world.Walk(token, poi.X, poi.Z);
        }
        return new FarmAction
        {
            action = "craft",
            recipe = rng.Next(6) == 0 ? "nope" : recipe.Id,
            precision = rng.Next(-1, 3) * .25f
        };
    }
}

public sealed class TradeFuzzTests
{
    private static readonly int[] Seeds = { 17, 4242 };
    private const int Steps = 80;
    private const string A = "TraderA";
    private const string B = "TraderB";

    [Fact]
    public void Fuzzed_trades_conserve_both_packs_and_never_pay_coins()
    {
        foreach (var seed in Seeds)
        {
            var rng = new Random(seed);
            var world = new TestWorld();
            SeedTraders(world);
            var tokenA = world.Player(A).token;
            var tokenB = world.Player(B).token;
            // Half the draws are stacks the traders were actually seeded with, so the barter paths
            // keep being exercised as the item catalog grows; the rest is the whole catalog plus
            // two impossible ids, which is what makes it a fuzz.
            var held = new[] { "fiber", "crop", "wood", "berry", "stone", "hide", "bread" };
            var items = ItemCatalog.All.Select(item => item.Id)
                .Concat(new[] { "", "unobtainium" })
                .Concat(Enumerable.Repeat(held, Math.Max(1, ItemCatalog.All.Length / held.Length)).SelectMany(ids => ids))
                .ToArray();
            FarmAction? previous = null;
            var offers = 0;
            var trades = 0;
            var replays = 0;

            for (var step = 0; step < Steps; step++)
            {
                var where = $"seed {seed} step {step}";
                var before = world.Snapshot(tokenA);
                FuzzAssert.SnapshotIsLegal(before, where);
                var totalsBefore = FuzzAssert.TotalItems(before, A, B);

                var actor = rng.Next(2) == 0 ? (Token: tokenA, Other: B) : (Token: tokenB, Other: A);
                var request = new FarmAction
                {
                    action = Fuzz.Pick(rng, new[] { "tradeOffer", "tradeOffer", "tradeAccept", "tradeAccept", "tradeDecline" }),
                    commandId = Fuzz.CommandId(rng),
                    target = rng.Next(8) == 0 ? "Nobody" : actor.Other,
                    item = Fuzz.Pick(rng, items),
                    amount = rng.Next(0, 6),
                    wantItem = rng.Next(3) == 0 ? "" : Fuzz.Pick(rng, items),
                    wantAmount = rng.Next(0, 4)
                };
                var replay = previous is not null && rng.Next(5) == 0;
                if (replay)
                {
                    replays++;
                    request = previous!;
                }

                var result = world.Farm.Act(actor.Token, request);
                Assert.True(result.StatusCode is 200 or 400,
                    $"{where}: {request.action} answered {result.StatusCode}: {result.ErrorMessage}");
                var after = world.Snapshot(tokenA);
                FuzzAssert.SnapshotIsLegal(after, where + " after");

                // Coins are one shared purse and barter moves items only, so the purse never moves
                // and the union of both packs is exactly conserved.
                Assert.Equal(before.coins, after.coins);
                Assert.Equal(Fuzz.Describe(totalsBefore), Fuzz.Describe(FuzzAssert.TotalItems(after, A, B)));
                if (result.StatusCode == 400 || replay || !result.Value!.ok)
                    Assert.Equal(before.revision, after.revision);
                else
                {
                    Assert.Equal(before.revision + 1, after.revision);
                    Assert.Equal(before.harvest, after.harvest);
                    Assert.Equal(before.seeds, after.seeds);
                    if (request.action == "tradeOffer") offers++;
                    if (request.action == "tradeAccept")
                    {
                        // A completed barter really moves stacks: the packs differ, the union did not.
                        Assert.NotEqual(Fuzz.Describe(FuzzAssert.Items(before, A)),
                            Fuzz.Describe(FuzzAssert.Items(after, A)));
                        trades++;
                    }
                }
                if (result.StatusCode == 400) previous = null;
                else previous = request;
            }
            Assert.True(offers > 0, $"seed {seed}: the fuzz never placed a barter offer.");
            Assert.True(trades > 0, $"seed {seed}: the fuzz never completed a barter.");
            Assert.True(replays > 0, $"seed {seed}: the fuzz never replayed a receipt.");
        }
    }

    private static void SeedTraders(TestWorld world)
    {
        var now = world.Clock.GetUtcNow().ToUnixTimeMilliseconds();
        world.Store.Save(new FarmData
        {
            Profiles = new Dictionary<string, ProfileData>(StringComparer.Ordinal)
            {
                [A] = ProfileData.Create(A, now) with
                {
                    Items = new Dictionary<string, int>(StringComparer.Ordinal)
                    {
                        ["fiber"] = 6, ["crop"] = 3, ["wood"] = 2, ["berry"] = 4
                    }
                },
                [B] = ProfileData.Create(B, now) with
                {
                    Items = new Dictionary<string, int>(StringComparer.Ordinal)
                    {
                        ["stone"] = 4, ["hide"] = 2, ["fiber"] = 3, ["bread"] = 1
                    }
                }
            }
        });
        world.Restart();
    }
}

public sealed class QuestFuzzTests
{
    private static readonly int[] Seeds = { 61, 90210 };
    private const int Steps = 40;
    private const string Seeker = "Seeker";

    [Fact]
    public void Fuzzed_quest_turn_ins_pay_exactly_the_declared_reward()
    {
        foreach (var seed in Seeds)
        {
            var rng = new Random(seed);
            var world = new TestWorld();
            SeedSeeker(world);
            var token = world.Player(Seeker).token;
            var ids = QuestCatalog.All.Select(quest => quest.Id).Concat(new[] { "", "missing" }).ToArray();
            FarmAction? previous = null;
            var turnIns = 0;
            var replays = 0;

            for (var step = 0; step < Steps; step++)
            {
                var where = $"seed {seed} step {step}";
                var before = world.Snapshot(token);
                FuzzAssert.SnapshotIsLegal(before, where);
                var beforeItems = FuzzAssert.Items(before, Seeker);

                var questId = rng.Next(10) == 0 ? "missing" : Fuzz.Pick(rng, ids);
                var quest = QuestCatalog.Find(questId);
                var accept = rng.Next(4) == 0;
                // Vault keepers stand inside a locked room the fuzz cannot walk into; their quests just get refused.
                if (quest is not null && NpcCatalog.Find(quest.GiverId)!.InteriorId is null && rng.Next(5) != 0)
                {
                    // The giver is met on their scheduled post, exactly as the rules expect.
                    var time = WorldClock.At(before.world.worldStartUnixMs, before.serverUnixMs);
                    var post = Rhythm.Stage(NpcCatalog.Find(quest.GiverId)!, time);
                    world.Walk(token, post.X, post.Z);
                }
                var request = new FarmAction
                {
                    action = accept ? "acceptQuest" : "turnInQuest",
                    commandId = Fuzz.CommandId(rng),
                    questId = questId
                };
                var replay = previous is not null && rng.Next(5) == 0;
                if (replay)
                {
                    replays++;
                    request = previous!;
                }

                var result = world.Farm.Act(token, request);
                Assert.True(result.StatusCode is 200 or 400,
                    $"{where}: {request.action} answered {result.StatusCode}: {result.ErrorMessage}");
                var after = world.Snapshot(token);
                FuzzAssert.SnapshotIsLegal(after, where + " after");
                var afterItems = FuzzAssert.Items(after, Seeker);

                if (result.StatusCode == 400 || replay || !result.Value!.ok)
                {
                    Assert.Equal(before.revision, after.revision);
                    Assert.Equal(before.coins, after.coins);
                    FuzzAssert.AssertOnly(beforeItems, afterItems, FuzzAssert.NoChange,
                        where + (replay ? " replay" : " refusal"));
                    previous = result.StatusCode == 400 ? null : request;
                    continue;
                }

                Assert.Equal(before.revision + 1, after.revision);
                var reward = QuestCatalog.Find(request.questId)!;
                if (request.action == "acceptQuest")
                {
                    Assert.Equal(before.coins, after.coins);
                    FuzzAssert.AssertOnly(beforeItems, afterItems, FuzzAssert.NoChange, where + " accept");
                }
                else
                {
                    // A completed task pays its authored reward once: exact coins, exact items.
                    Assert.Equal(before.coins + reward.RewardCoins, after.coins);
                    FuzzAssert.AssertOnly(beforeItems, afterItems, reward.RewardItems,
                        where + " turn-in " + reward.Id);
                    turnIns++;
                }
                previous = request;
            }
            Assert.True(turnIns >= 2, $"seed {seed}: the fuzz only turned in {turnIns} quests.");
            Assert.True(replays > 0, $"seed {seed}: the fuzz never replayed a receipt.");
        }
    }

    private static void SeedSeeker(TestWorld world)
    {
        // Non-daily quests start complete so every turn-in can be observed; the daily chores stay
        // unaccepted, which exercises the accept path (and its no-reward invariant).
        var quests = QuestCatalog.All.Where(quest => !quest.Daily)
            .ToDictionary(quest => quest.Id, quest => new QuestProgress
            {
                Status = QuestStatus.Active,
                Counts = quest.Objectives.ToDictionary(objective => QuestRules.Key(objective),
                    objective => objective.Count, StringComparer.Ordinal)
            }, StringComparer.Ordinal);
        world.Store.Save(new FarmData
        {
            Profiles = new Dictionary<string, ProfileData>(StringComparer.Ordinal)
            {
                [Seeker] = ProfileData.Create(Seeker, world.Clock.GetUtcNow().ToUnixTimeMilliseconds()) with
                {
                    Quests = quests
                }
            }
        });
        world.Restart();
    }
}
