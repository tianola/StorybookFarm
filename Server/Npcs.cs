#nullable enable
using System.Text.Json.Serialization;

namespace StorybookFarm.Server;

// A villager the player can talk to. Dialogue is presentation; the quest it points at is the
// server-owned part. Positions are authored next to the fixtures they belong to.
public sealed record NpcDef(string Id, string Name, string Role, float X, float Z, string Place,
    string Greeting, string? QuestId, string? InteriorId = null);

public sealed record QuestObjective(string Kind, string Target, int Count, string Label);

public sealed record QuestDef(string Id, string Title, string GiverId, string Summary,
    QuestObjective[] Objectives, IReadOnlyDictionary<string, int> RewardItems, int RewardCoins,
    int RewardXp, string? PrerequisiteId = null, bool Daily = false);

public static class NpcCatalog
{
    public const float TalkRadius = 3.4f;

    public static readonly NpcDef[] All =
    {
        new("mira", "Mira the Herbalist", "Herbalist", -10f, 29f, "the village green",
            "The hedgerows are full this season. Bring me berries and I will show you what the valley can become.",
            "herbsForMira"),
        new("holt", "Mayor Holt", "Mayor", 2.4f, 32.4f, "the village well",
            "A valley runs on honest work. Clock a shift at the city office and I will make it worth your while.",
            "aDaysWork"),
        new("bran", "Bran the Hunter", "Hunter", -177f, -89f, "the Whisperwood",
            "Wolves have been circling the wood again. Thin the pack and the pelts are yours to keep.",
            "wolvesAtTheEdge"),
        new("tomas", "Tomas the Smith", "Smith", 59f, -59f, "the city forge",
            "A blade is a promise you can hold. Forge one and I will judge your hand myself.",
            "firstBlade"),
        new("ada", "Sister Ada", "Wanderer", 210f, 29f, "the ruins",
            "The Warden still keeps its vigil. Put it to rest and the ruins will remember your name.",
            "wardenOfTheRuins"),
        new("pinekeeper", "Tamsin Pinekeeper", "Forester", -32f, 218f, "Blackneedle Pines",
            "The old stand is thinning. Bring back sound heartwood from the marked trees, not the young growth.",
            "heartwoodForTamsin"),
        new("ferryman", "Moss the Ferryman", "Ferryman", 202f, 126f, "Lilyfen marsh channel",
            "The channel is closing with reed. Cut a bundle from the deep marsh and I can keep the ferry moving.",
            "clearTheMarshChannel"),
        new("prospector", "Sable Flint", "Prospector", 196f, -162f, "Dustbreak badlands",
            "The ridge is split open after last week's storm. Bring me iron from the deep seam before it slumps.",
            "ironFromDustbreak"),
        // The four regions that had scenery but no one to speak for it. Each giver stands inside
        // their authored region, metres from the node their task names, so the walk out is the
        // point: the same item gathered anywhere else in the valley does not count.
        new("tidewatcher", "Sela the Tidewatcher", "Tidewatcher", 145f, -141f, "the Tideflats",
            "The tide leaves more than fish on the flats. Bring me a catch and I will share what the sea forgot.",
            "theTideflatsHaul"),
        new("willa", "Willa the Shepherdess", "Shepherdess", -94f, 171f, "the meadow sheepfold",
            "The flock needs a fold before the cold. Cut stone from the outcrop and I will make it worth the carrying.",
            "stoneForTheSheepfold"),
        new("corin", "Corin the Highlander", "Highlander", -4f, -220f, "the highland pass",
            "Only the tall pines hold the pass in winter. Bring sound timber and the climb will pay.",
            "pinesForThePass"),
        new("delver", "Isolde the Delver", "Delver", 113f, 176f, "the crystal grotto",
            "The grotto keeps its light in the stone. A pick, a steady hand, and the crystals are yours to trade.",
            "lightForTheGrotto"),
        // The ruin complex arc: Orrin keeps the outer door, the two vault keepers sit inside.
        new("orrin", "Orrin the Archivist", "Archivist", 214f, 33f, "the ruin gate",
            "The Warden is quiet now. Bring iron from the old seam and I will cut you the key to the vaults.",
            "keyOfTheDepths"),
        new("ysolt", "Ysolt the Lamplighter", "Lamplighter", 608f - 3f, -1f, "the first vault",
            "Something stirs below. The Keeper holds the ember key, and it will not hand it over.",
            "vaultKeeper", "ruindepths1"),
        new("anselm", "Anselm the Beaconkeeper", "Beaconkeeper", 634f - 3f, -1f, "the second vault",
            "The beacon has been dark since the Warden fell. Drive off the shades and I will light it.",
            "lightTheBeacon", "ruindepths2"),
        // The steward carries today's chore, not a fixed one: the FarmService snapshot attaches
        // whatever Rhythm.DailyQuest(day) offers, and only the board accepts him by id.
        new(Rhythm.StewardId, "Odo the Steward", "Steward", 5f, 29f, "the village green",
            "One chore a day, whoever wants it. The board decides; I only chalk it.",
            null),
        // Indoor villagers: they exist in the room, so the client hides them everywhere else.
        new("brenna", "Brenna", "Apprentice", 400f + 26f + .6f, 1.4f, "the city smithy",
            "Mind the sparks. Tomas lets me keep the forge hot while he argues with the mayor.",
            null, "smithy"),
        new("pike", "Pike", "Shopkeeper", 400f + 2 * 26f, 1.4f, "the general store",
            "Everything on the shelf is for sale. The crate behind me is not, so do not ask.",
            null, "shop"),
        new("aldous", "Aldous", "Clerk", 400f + 3 * 26f, .6f, "the city office",
            "Applications are reviewed on the hour. The water cooler is free; the advice is not.",
            null, "office"),
        new("nell", "Nell", "Innkeeper", 400f + 4 * 26f, 1.2f, "the Wayfarer inn",
            "Beds are always made and the hearth is always lit. Stay as long as the road allows.",
            null, "inn"),
        new("wren", "Doctor Wren", "Physician", 400f + 5 * 26f + 1.2f, .4f, "the village clinic",
            "Sit down before you fall down. The cot is clean and the cabinet is stocked.",
            null, "clinic"),
        new("reed", "Constable Reed", "Constable", 400f + 6 * 26f, .2f, "the police post",
            "Fines are settled at the desk. Evidence stays in the locker where I can see it.",
            null, "police")
    };

    public static NpcDef? Find(string? id) =>
        id is null ? null : All.FirstOrDefault(npc => npc.Id == id);

    public static NpcDef? ForQuest(string? questId) =>
        questId is null ? null : All.FirstOrDefault(npc => npc.QuestId == questId);
}

public static class QuestCatalog
{
    public static readonly QuestDef[] All =
    {
        new("herbsForMira", "Herbs for Mira", "mira",
            "Mira needs wild berries for her remedies before the season turns.",
            new[] { new QuestObjective("gather", "berry", 5, "Wild berries") },
            Rewards(("bread", 1)), 25, 40),
        new("aDaysWork", "A Day's Work", "holt",
            "The mayor wants proof that you can hold a job in the city.",
            new[] { new QuestObjective("work", "", 1, "Completed shift") },
            Rewards(("tea", 2)), 30, 50, "herbsForMira"),
        new("wolvesAtTheEdge", "Wolves at the Edge", "bran",
            "Two wolves have been taking sheep from the Whisperwood edge.",
            new[] { new QuestObjective("defeat", "wolf", 2, "Wolves hunted") },
            Rewards(("hide", 2)), 40, 60),
        new("firstBlade", "First Blade", "tomas",
            "Tomas will only call you a smith once you have forged a longsword at his anvil.",
            new[] { new QuestObjective("craft", "sword", 1, "Longsword forged") },
            Rewards(("ironOre", 2)), 50, 80, "aDaysWork"),
        new("wardenOfTheRuins", "Warden of the Ruins", "ada",
            "The Ruined Warden has guarded the ruins since before the village had a name.",
            new[] { new QuestObjective("defeat", "warden", 1, "Ruined Warden felled") },
            Rewards(("crystal", 3)), 150, 300, "wolvesAtTheEdge"),
        // Regional expeditions. Coins follow the round trip from the village (giver, node and
        // back) at 10 to 20 per 100 m, one gather at the node's smallest yield finishes the
        // task, and no task pays out the tool it needs. ExpeditionRouteTests holds all three.
        new("heartwoodForTamsin", "Heartwood for Tamsin", "pinekeeper",
            "Tamsin needs timber from the old stand, far beyond the village road.",
            new[] { new QuestObjective("gatherNode", "30", 2, "Heartwood from the north stand") },
            Rewards(("bandage", 2)), 55, 90),
        new("clearTheMarshChannel", "Clear the Marsh Channel", "ferryman",
            "The ferry needs reed cut from the deep channel in Lilyfen.",
            new[] { new QuestObjective("gatherNode", "35", 4, "Reed from the marsh channel") },
            Rewards(("rod", 1)), 60, 100),
        new("ironFromDustbreak", "Iron from Dustbreak", "prospector",
            "Sable will trade a field repair kit for ore from the far badland seam.",
            new[] { new QuestObjective("gatherNode", "38", 2, "Iron from the deep seam") },
            Rewards(("tires", 1)), 75, 120),
        new("theTideflatsHaul", "The Tideflats Catch", "tidewatcher",
            "Sela needs a catch from the Tideflats before the ferry carries the day's trade away.",
            new[] { new QuestObjective("gatherNode", "16", 1, "Fish from the Tideflats") },
            Rewards(("grilledFish", 2)), 55, 80, "clearTheMarshChannel"),
        new("stoneForTheSheepfold", "Stone for the Sheepfold", "willa",
            "Willa is walling the flock in before the cold, and the outcrop by the road holds the stone.",
            new[] { new QuestObjective("gatherNode", "26", 2, "Stone for the sheepfold") },
            Rewards(("wool", 2)), 40, 70, "pinesForThePass"),
        new("pinesForThePass", "Pines for the Pass", "corin",
            "Corin needs timber from the highland pines to brace the pass road against winter.",
            new[] { new QuestObjective("gatherNode", "19", 3, "Timber from the highland pines") },
            Rewards(("pickaxe", 1)), 70, 110, "heartwoodForTamsin"),
        new("lightForTheGrotto", "Light for the Grotto", "delver",
            "Isolde knows the grotto's light is worth the climb, once the stone is opened with a pick.",
            new[] { new QuestObjective("gatherNode", "13", 1, "Crystal from the grotto") },
            Rewards(("splint", 2)), 70, 140, "ironFromDustbreak"),
        // Arc 6, the ruin complex: warden -> key -> vault keeper -> beacon. Keys are rewards, so
        // each door opens only to someone who finished the step before.
        new("keyOfTheDepths", "Key of the Depths", "orrin",
            "Orrin will cut a key to the vaults once he has iron from the ruined seam.",
            new[] { new QuestObjective("gatherNode", "23", 1, "Iron from the ruined seam") },
            Rewards(("ruinKey", 1)), 80, 140, "wardenOfTheRuins"),
        new("vaultKeeper", "The Vault Keeper", "ysolt",
            "The Keeper of the first vault holds the ember key to the level below.",
            new[] { new QuestObjective("defeat", "keeper", 1, "Vault Keeper felled") },
            Rewards(("emberKey", 1)), 150, 260, "keyOfTheDepths"),
        new("lightTheBeacon", "Light the Beacon", "anselm",
            "Two ember shades keep the final beacon dark. Drive them off and it burns again.",
            new[] { new QuestObjective("defeat", "shade", 2, "Ember shades driven off") },
            Rewards(("relic", 2)), 250, 400, "vaultKeeper"),
        // The chore-board rotation (Rhythm.DailyQuestId): the id's trailing digit is the
        // rotation index, so the pool must stay ordered dailyChore1..3.
        new("dailyChore1", "Berries for the Pantry", Rhythm.StewardId,
            "Odo is filling the pantry before the market bell: a basket of wild berries.",
            new[] { new QuestObjective("gather", "berry", 6, "Wild berries") },
            Rewards(("tea", 1)), 20, 35, Daily: true),
        new("dailyChore2", "Twine for the Fields", Rhythm.StewardId,
            "The field lines need redressing: fiber, and plenty of it.",
            new[] { new QuestObjective("gather", "fiber", 6, "Wild fiber") },
            Rewards(("bread", 1)), 18, 35, Daily: true),
        new("dailyChore3", "Boughs for the Hearth", Rhythm.StewardId,
            "Winter stores never hurt a valley: split firewood for the hearth.",
            new[] { new QuestObjective("gather", "wood", 6, "Firewood") },
            Rewards(("hide", 1)), 24, 40, Daily: true),
    };

    private static readonly Dictionary<string, QuestDef> Index =
        All.ToDictionary(quest => quest.Id, StringComparer.Ordinal);

    public static QuestDef? Find(string? id) =>
        id is not null && Index.TryGetValue(id, out var quest) ? quest : null;

    private static IReadOnlyDictionary<string, int> Rewards(params (string Item, int Count)[] items) =>
        items.ToDictionary(entry => entry.Item, entry => entry.Count, StringComparer.Ordinal);
}

public static class QuestStatus
{
    public const string Active = "active";
    public const string Completed = "completed";
}

// Stored per player profile. "Available" is the absence of an entry, never a status value.
public sealed record QuestProgress
{
    [JsonRequired] public string Status { get; init; } = QuestStatus.Active;
    public Dictionary<string, int> Counts { get; init; } = new(StringComparer.Ordinal);
    public long AcceptedAtUnixMs { get; init; }
    public long CompletedAtUnixMs { get; init; }

    public QuestProgress Copy() => this with
    {
        Counts = Counts is null
            ? new Dictionary<string, int>(StringComparer.Ordinal)
            : new Dictionary<string, int>(Counts, StringComparer.Ordinal)
    };
}

public static class QuestRules
{
    public static string Key(QuestObjective objective) => objective.Kind + ":" + objective.Target;

    public static int Count(QuestProgress? progress, QuestObjective objective) =>
        progress is not null && progress.Counts is not null &&
        progress.Counts.TryGetValue(Key(objective), out var count) ? count : 0;

    public static bool IsComplete(QuestDef quest, QuestProgress? progress) =>
        progress is not null && quest.Objectives.All(objective => Count(progress, objective) >= objective.Count);

    public static string ProgressLabel(QuestDef quest, QuestProgress? progress)
    {
        var parts = new List<string>(quest.Objectives.Length);
        foreach (var objective in quest.Objectives)
        {
            var count = Math.Min(Count(progress, objective), objective.Count);
            parts.Add(objective.Label + " " + count + "/" + objective.Count);
        }
        return string.Join("  ·  ", parts);
    }

    public static string ObjectiveLine(QuestDef quest) =>
        string.Join("  ·  ", quest.Objectives.Select(objective => objective.Label + " x" + objective.Count));

    public static string RewardLabel(QuestDef quest)
    {
        var parts = new List<string>(quest.RewardItems.Count + 1);
        foreach (var pair in quest.RewardItems)
            parts.Add(ItemCatalog.Get(pair.Key).Name + " x" + pair.Value);
        if (quest.RewardCoins > 0) parts.Add(quest.RewardCoins + " coins");
        if (quest.RewardXp > 0) parts.Add(quest.RewardXp + " XP");
        return string.Join(", ", parts);
    }

    // Called from the successful outcome of a world action. Only active quests count, progress is
    // clamped to the objective, and a kind with an empty target matches any target of that kind.
    public static ProfileData Advance(ProfileData profile, string kind, string target, int amount)
    {
        if (profile.Quests is null || profile.Quests.Count == 0 || amount <= 0) return profile;
        Dictionary<string, QuestProgress>? quests = null;
        foreach (var pair in profile.Quests)
        {
            if (pair.Value is null || pair.Value.Status != QuestStatus.Active) continue;
            var quest = QuestCatalog.Find(pair.Key);
            if (quest is null) continue;
            QuestProgress? updated = null;
            foreach (var objective in quest.Objectives)
            {
                if (objective.Kind != kind) continue;
                if (!string.IsNullOrEmpty(objective.Target) && objective.Target != target) continue;
                var current = Count(pair.Value, objective);
                if (current >= objective.Count) continue;
                var counts = updated?.Counts ?? new Dictionary<string, int>(pair.Value.Counts, StringComparer.Ordinal);
                counts[Key(objective)] = Math.Min(objective.Count, current + amount);
                updated = pair.Value with { Counts = counts };
            }
            if (updated is null) continue;
            quests ??= new Dictionary<string, QuestProgress>(profile.Quests, StringComparer.Ordinal);
            quests[pair.Key] = updated;
        }
        return quests is null ? profile : profile with { Quests = quests };
    }

    public static ProfileData Accept(ProfileData profile, QuestDef quest, long now)
    {
        var quests = new Dictionary<string, QuestProgress>(
            profile.Quests ?? new Dictionary<string, QuestProgress>(StringComparer.Ordinal), StringComparer.Ordinal)
        {
            [quest.Id] = new QuestProgress
            {
                Status = QuestStatus.Active,
                Counts = new Dictionary<string, int>(StringComparer.Ordinal),
                AcceptedAtUnixMs = now
            }
        };
        return profile with { Quests = quests };
    }

    public static ProfileData Complete(ProfileData profile, QuestDef quest, long now)
    {
        var quests = new Dictionary<string, QuestProgress>(
            profile.Quests ?? new Dictionary<string, QuestProgress>(StringComparer.Ordinal), StringComparer.Ordinal);
        var progress = quests.TryGetValue(quest.Id, out var current) ? current : new QuestProgress();
        quests[quest.Id] = progress with { Status = QuestStatus.Completed, CompletedAtUnixMs = now };
        return profile with { Quests = quests };
    }
}
