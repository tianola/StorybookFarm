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
        new("bran", "Bran the Hunter", "Hunter", -42f, 18f, "the Whisperwood",
            "Wolves have been circling the wood again. Thin the pack and the pelts are yours to keep.",
            "wolvesAtTheEdge"),
        new("tomas", "Tomas the Smith", "Smith", 59f, -59f, "the city forge",
            "A blade is a promise you can hold. Forge one and I will judge your hand myself.",
            "firstBlade"),
        new("ada", "Sister Ada", "Wanderer", 9f, 64f, "the ruins",
            "The Warden still keeps its vigil. Put it to rest and the ruins will remember your name.",
            "wardenOfTheRuins"),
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
            Rewards(("tea", 2)), 30, 50),
        new("wolvesAtTheEdge", "Wolves at the Edge", "bran",
            "Two wolves have been taking sheep from the Whisperwood edge.",
            new[] { new QuestObjective("defeat", "wolf", 2, "Wolves hunted") },
            Rewards(("hide", 2)), 40, 60),
        new("firstBlade", "First Blade", "tomas",
            "Tomas will only call you a smith once you have forged a longsword at his anvil.",
            new[] { new QuestObjective("craft", "sword", 1, "Longsword forged") },
            Rewards(("ironOre", 2)), 50, 80),
        new("wardenOfTheRuins", "Warden of the Ruins", "ada",
            "The Ruined Warden has guarded the ruins since before the village had a name.",
            new[] { new QuestObjective("defeat", "warden", 1, "Ruined Warden felled") },
            Rewards(("crystal", 3)), 150, 300, "wolvesAtTheEdge"),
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
