#nullable enable
namespace StorybookFarm.Server;

// The first half hour in the valley. A newcomer gets one plain goal at a time, in the order a
// farming day teaches the game: sow, tend, forage while it grows, make something, reap, sell,
// meet the village, finish a favour, and grow the farm. Each goal is met by the action that
// names it, in any order, so a player who strikes out alone never gets a lesson they already
// learned. Progress lives on the profile and is saved in the same transaction as the action.
public static class Guide
{
    public sealed record Step(string Id, string Action, string Text, string Where);

    public const int StepXp = 10;

    public static readonly Step[] Steps =
    {
        new("sow", "plant", "Plant a seed in one of the garden beds by the cottage.", "plot"),
        new("tend", "water", "Water the seedling so it starts to grow.", "plot"),
        new("forage", "gather", "While it grows, gather wild fiber in the meadow north of the farm.", "fiber"),
        new("make", "craft", "Craft linen bandages from three fiber. Out in the wild they stop bleeding.", ""),
        new("reap", "harvest", "Your crop is ready. Harvest it.", "plot"),
        new("sell", "sell", "Take the produce to the market stall and sell it.", "market"),
        new("meet", "acceptQuest", "Find Mira the Herbalist. She has work for a newcomer.", "mira"),
        new("favour", "turnInQuest", "Bring a villager what they asked for and claim the reward.", ""),
        new("grow", "buildPlot", "Grow the farm: prepare a new garden bed beside the others.", ""),
    };

    public const string Finished = "You know the valley now. Follow the villagers' work, or strike out on your own.";

    // The steps a profile has met. A profile saved before the guide existed has no list; if it
    // already played, it is treated as a seasoned farmer instead of being taught from scratch.
    public static IReadOnlyCollection<string> Done(ProfileData profile)
    {
        if (profile.Guide is not null) return profile.Guide;
        return profile.Xp > 0 || profile.Quests is { Count: > 0 }
            ? Steps.Select(step => step.Id).ToArray()
            : Array.Empty<string>();
    }

    public static Step? Current(ProfileData profile)
    {
        var done = Done(profile);
        foreach (var step in Steps)
            if (!done.Contains(step.Id)) return step;
        return null;
    }

    // Marks the step a successful action meets. Returns the candidate unchanged when nothing new
    // was learned, so the common case costs no copy.
    public static FarmData Advance(FarmData candidate, string name, string action, long now, out Step? met)
    {
        met = null;
        if (!Steps.Any(s => s.Action == action)) return candidate;
        // A farmer who has only ever tended the shared beds has no stored profile yet; the
        // first lesson they meet is what creates it.
        var profile = candidate.Profiles.TryGetValue(name, out var stored) ? stored : ProfileData.Create(name, now);
        var done = Done(profile);
        var step = Steps.FirstOrDefault(s => s.Action == action && !done.Contains(s.Id));
        if (step is null) return candidate;
        met = step;
        var updated = profile with
        {
            Guide = done.Append(step.Id).ToList(),
            Xp = profile.Xp + StepXp,
            Level = ProfileRules.LevelFor(profile.Xp + StepXp)
        };
        var profiles = new Dictionary<string, ProfileData>(candidate.Profiles, StringComparer.Ordinal)
        {
            [name] = updated
        };
        return candidate with { Profiles = profiles };
    }

    // Where the current goal is, when it has a place. Mira is found where her day has put her,
    // not at her authored post.
    public static (float X, float Z)? Target(Step step, FarmData state, WorldTime time)
    {
        switch (step.Where)
        {
            case "plot":
                var plot = state.Plots.FirstOrDefault(p => step.Action switch
                {
                    "plant" => p.Stage == "empty",
                    "water" => p.Stage == "planted",
                    "harvest" => p.Stage == "watered",
                    _ => false
                }) ?? state.Plots.FirstOrDefault();
                return plot is null ? null : (plot.X, plot.Z);
            case "market":
                return (FarmRules.MarketX, FarmRules.MarketZ);
            case "fiber":
                var node = GameWorld.Nodes.FirstOrDefault(n => n.Id == 1);
                return node is null ? null : (node.X, node.Z);
            case "mira":
                var mira = NpcCatalog.Find("mira");
                if (mira is null) return null;
                var post = Rhythm.Stage(mira, time);
                return (post.X, post.Z);
            default:
                return null;
        }
    }
}
