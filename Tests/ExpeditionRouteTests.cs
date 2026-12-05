using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// Every quest whose objective names one node is a trip out of the village. These checks read the
// catalog rather than a fixed list, so a new expedition is held to the same rules on the day it
// is written: the node sits in its giver's region, the tool is buyable and never the prize, one
// gather finishes it, and the coins follow the length of the walk.
public sealed class ExpeditionRouteTests
{
    private const float GiverToNodeLimit = 12f;
    private const double MinCoinsPer100M = 10;
    private const double MaxCoinsPer100M = 20;

    private static IEnumerable<QuestDef> Expeditions() =>
        QuestCatalog.All.Where(quest => quest.Objectives.Any(objective => objective.Kind == "gatherNode"));

    public static IEnumerable<object[]> ExpeditionIds() =>
        Expeditions().Select(quest => new object[] { quest.Id });

    private static GatherNodeDef MarkedNode(QuestDef quest) =>
        GameWorld.Node(int.Parse(quest.Objectives.Single(objective => objective.Kind == "gatherNode").Target));

    private static WorldRegionAnchor RegionOf(float x, float z) =>
        WorldRegionAnchors.All.OrderBy(region => GameWorld.Distance(x, z, region.X, region.Z)).First();

    private static double RoundTrip(QuestDef quest)
    {
        var giver = NpcCatalog.Find(quest.GiverId)!;
        var node = MarkedNode(quest);
        return 2 * GameWorld.Distance(GameWorld.Village.X, GameWorld.Village.Z, giver.X, giver.Z)
            + 2 * GameWorld.Distance(giver.X, giver.Z, node.X, node.Z);
    }

    private static string? ToolItem(GatherNodeDef node) =>
        node.Tool is null ? null : ItemCatalog.All.Single(item => item.Tool == node.Tool).Id;

    [Fact]
    public void Every_wild_region_but_the_wood_sends_someone_on_a_marked_node_expedition()
    {
        // The Whisperwood's task is Bran's wolf hunt, so it is the one region without a node task.
        var regions = Expeditions().Select(quest => RegionOf(MarkedNode(quest).X, MarkedNode(quest).Z).Id)
            .ToHashSet();
        foreach (var region in WorldRegionAnchors.All.Where(region => region.Id != "Wood"))
            Assert.Contains(region.Id, regions);
    }

    [Theory]
    [MemberData(nameof(ExpeditionIds))]
    public void The_marked_node_stands_in_the_givers_region_within_a_short_walk(string questId)
    {
        var quest = QuestCatalog.Find(questId)!;
        var giver = NpcCatalog.Find(quest.GiverId);
        Assert.NotNull(giver);
        Assert.Null(giver!.InteriorId);
        var node = MarkedNode(quest);
        var region = RegionOf(node.X, node.Z);
        Assert.True(GameWorld.Distance(node.X, node.Z, region.X, region.Z) <= region.Radius,
            $"{questId}: node {node.Id} lies outside {region.Id}.");
        Assert.Equal(region.Id, RegionOf(giver.X, giver.Z).Id);
        var leg = GameWorld.Distance(giver.X, giver.Z, node.X, node.Z);
        Assert.True(leg <= GiverToNodeLimit, $"{questId}: {giver.Name} stands {leg:F1} m from node {node.Id}.");
    }

    [Theory]
    [MemberData(nameof(ExpeditionIds))]
    public void One_gather_at_the_smallest_yield_finishes_the_task(string questId)
    {
        var quest = QuestCatalog.Find(questId)!;
        var objective = quest.Objectives.Single(entry => entry.Kind == "gatherNode");
        var node = MarkedNode(quest);
        // A second gather would mean waiting out a respawn of up to four minutes at the far end.
        Assert.True(objective.Count <= node.Min,
            $"{questId} asks for {objective.Count} but node {node.Id} can yield as little as {node.Min}.");
    }

    [Theory]
    [MemberData(nameof(ExpeditionIds))]
    public void The_needed_tool_is_on_the_shelf_costs_less_than_the_pay_and_is_never_the_prize(string questId)
    {
        var quest = QuestCatalog.Find(questId)!;
        var tool = ToolItem(MarkedNode(quest));
        if (tool is null) return;
        Assert.Contains(tool, ItemCatalog.ShopCatalog.Stocked());
        Assert.DoesNotContain(tool, quest.RewardItems.Keys);
        Assert.True(quest.RewardCoins >= ItemCatalog.Get(tool).Value,
            $"{questId} pays {quest.RewardCoins} coins for a trip that needs a {ItemCatalog.Get(tool).Value}-coin {tool}.");
    }

    [Theory]
    [MemberData(nameof(ExpeditionIds))]
    public void The_coins_follow_the_round_trip_from_the_village(string questId)
    {
        var quest = QuestCatalog.Find(questId)!;
        var route = RoundTrip(quest);
        var rate = quest.RewardCoins / route * 100;
        Assert.True(rate >= MinCoinsPer100M && rate <= MaxCoinsPer100M,
            $"{questId}: {quest.RewardCoins} coins for {route:F0} m is {rate:F1} per 100 m.");
    }

    [Theory]
    [MemberData(nameof(ExpeditionIds))]
    public void Only_the_marked_node_advances_the_task_and_the_return_pays_in_full(string questId)
    {
        var quest = QuestCatalog.Find(questId)!;
        var node = MarkedNode(quest);
        var tool = ToolItem(node);
        var other = GameWorld.Nodes
            .Where(entry => entry.Id != node.Id && entry.Item == node.Item && entry.Tool == node.Tool)
            .OrderBy(entry => GameWorld.Distance(entry.X, entry.Z, node.X, node.Z))
            .FirstOrDefault();
        Assert.True(other is not null, $"{questId}: no other {node.Item} node, so the node binding is untested.");

        // The arcs are chains: every step before this one is already behind the player.
        var done = new Dictionary<string, QuestProgress>(StringComparer.Ordinal);
        for (var before = quest.PrerequisiteId; before is not null; before = QuestCatalog.Find(before)!.PrerequisiteId)
            done[before] = new() { Status = QuestStatus.Completed };
        var w = new TestWorld();
        var profile = ProfileData.Create("Iris", w.Clock.GetUtcNow().ToUnixTimeMilliseconds()) with
        {
            Items = tool is null
                ? new Dictionary<string, int>(StringComparer.Ordinal)
                : new Dictionary<string, int>(StringComparer.Ordinal) { [tool] = 1 },
            Quests = done
        };
        w.Store.Save(new FarmData() with
        {
            Profiles = new Dictionary<string, ProfileData>(StringComparer.Ordinal) { ["Iris"] = profile }
        });
        w.Restart();
        var token = w.Player("Iris").token;
        var giver = w.Snapshot(token).npcs.Single(npc => npc.id == quest.GiverId);
        w.Walk(token, giver.x, giver.z);
        var accepted = Act(w, token, "acceptQuest", action => action.questId = questId);
        Assert.True(accepted.ok, accepted.message);

        var objective = quest.Objectives.Single(entry => entry.Kind == "gatherNode");
        w.Walk(token, other!.X, other.Z);
        var elsewhere = Act(w, token, "gather", action => action.nodeId = other.Id);
        Assert.True(elsewhere.ok, elsewhere.message);
        Assert.Equal(0, QuestRules.Count(w.Store.Peek()!.Profiles["Iris"].Quests[questId], objective));

        w.Walk(token, node.X, node.Z);
        var gathered = Act(w, token, "gather", action => action.nodeId = node.Id);
        Assert.True(gathered.ok, gathered.message);
        Assert.True(gathered.farm.players.Single().quests.Single(entry => entry.id == questId).ready);

        w.Walk(token, giver.x, giver.z);
        var coins = w.Snapshot(token).coins;
        var returned = Act(w, token, "turnInQuest", action => action.questId = questId);
        Assert.True(returned.ok, returned.message);
        Assert.Equal(coins + quest.RewardCoins, returned.farm.coins);
        foreach (var reward in quest.RewardItems.Keys)
            Assert.Contains(returned.farm.players.Single().items, item => item.item == reward);
    }

    private static ActionReply Act(TestWorld world, string token, string action, Action<FarmAction> configure)
    {
        var command = new FarmAction { commandId = Guid.NewGuid().ToString(), action = action };
        configure(command);
        return TestWorld.Good(world.Farm.Act(token, command));
    }
}
