#nullable enable
using System.Text.Json.Serialization;

namespace StorybookFarm.Server;

// Everything that follows a player between sessions. FarmData owns these by player name, so a
// reconnect picks up the same bag, skills and wounds; sessions only carry position.
public sealed record ProfileData
{
    [JsonRequired] public string Name { get; init; } = "Farmer";
    public int Xp { get; init; }
    public int Level { get; init; } = 1;
    public Dictionary<string, int> Items { get; init; } = new(StringComparer.Ordinal);
    public Dictionary<string, int> Skills { get; init; } = new(StringComparer.Ordinal);
    public Dictionary<string, float> Quality { get; init; } = new(StringComparer.Ordinal);
    public string Weapon { get; init; } = ItemCatalog.Fists;
    public string Armor { get; init; } = ItemCatalog.None;
    public string Tool { get; init; } = ItemCatalog.None;
    public string Outfit { get; init; } = "farmer";
    public float Hunger { get; init; } = 100f;
    public float Thirst { get; init; } = 100f;
    public float Fatigue { get; init; } = 100f;
    public float Hygiene { get; init; } = 100f;
    public float BodyTemp { get; init; } = 36.6f;
    public long SurvivalAtUnixMs { get; init; }
    public int Health { get; init; } = 100;
    public string Injury { get; init; } = "none";
    public int Wanted { get; init; }
    public long LastCrimeUnixMs { get; init; }
    public long LastWorkUnixMs { get; init; }
    public string? Vehicle { get; init; }
    public bool Mounted { get; init; }
    public float Fuel { get; init; } = 100f;
    public float VehicleHealth { get; init; } = 100f;
    // Where the vehicle was left. A trunk is only reachable from this spot (or while riding).
    public float VehicleX { get; init; }
    public float VehicleZ { get; init; }
    public bool Pvp { get; init; }
    public Dictionary<string, QuestProgress> Quests { get; init; } = new(StringComparer.Ordinal);
    // SHA-256 of the install's claim secret. Empty on a legacy profile, which the first join that
    // presents a secret adopts; a claimless client only ever reaches an unclaimed name.
    public string ClaimHash { get; init; } = string.Empty;
    // The newcomer guide steps this player has met (Guide.Steps ids). Null on a profile saved
    // before the guide existed; Guide.Done decides what that means.
    public List<string>? Guide { get; init; }

    public ProfileData Copy() => this with
    {
        Items = new Dictionary<string, int>(Items, StringComparer.Ordinal),
        Skills = new Dictionary<string, int>(Skills, StringComparer.Ordinal),
        Quality = new Dictionary<string, float>(Quality, StringComparer.Ordinal),
        Quests = (Quests ?? new Dictionary<string, QuestProgress>(StringComparer.Ordinal))
            .ToDictionary(pair => pair.Key, pair => (pair.Value ?? new QuestProgress()).Copy(),
                StringComparer.Ordinal),
        Guide = Guide is null ? null : new List<string>(Guide)
    };

    public static ProfileData Create(string name, long now) => new()
    {
        Name = name,
        SurvivalAtUnixMs = now,
        Guide = new List<string>(),
        Items = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["fiber"] = 2,
            ["crop"] = 1
        }
    };
}

public static class ProfileRules
{
    public const int MaxLevel = 50;
    public const int XpPerLevel = 220;

    public static int LevelFor(int xp) => Math.Clamp(1 + Math.Max(0, xp) / XpPerLevel, 1, MaxLevel);

    public static int SkillLevel(ProfileData profile, string skill)
    {
        var xp = profile.Skills.TryGetValue(skill, out var value) ? value : 0;
        return Math.Clamp(1 + xp / 90, 1, 20);
    }

    public static ProfileData AddXp(ProfileData profile, string skill, int xp)
    {
        var skills = new Dictionary<string, int>(profile.Skills, StringComparer.Ordinal);
        skills[skill] = (skills.TryGetValue(skill, out var current) ? current : 0) + xp;
        var total = profile.Xp + xp;
        return profile with { Skills = skills, Xp = total, Level = LevelFor(total) };
    }

    // Survival is a pure function of the stored state and elapsed time, so the server never needs
    // a background timer to tick every player and a restart cannot skip or double-count decay.
    public static ProfileData Survival(ProfileData profile, long nowUnixMs, int season, bool night)
    {
        var elapsed = (nowUnixMs - profile.SurvivalAtUnixMs) / 60000.0;
        if (!double.IsFinite(elapsed) || elapsed <= 0) return profile;
        elapsed = Math.Min(elapsed, 240);

        var hunger = Math.Max(0, (float)(profile.Hunger - elapsed * 0.9));
        var thirst = Math.Max(0, (float)(profile.Thirst - elapsed * 1.4));
        var hygiene = Math.Max(0, (float)(profile.Hygiene - elapsed * 0.5));
        var fatigue = Math.Max(0, (float)(profile.Fatigue - elapsed * 0.45));
        var health = profile.Health;
        if (hunger <= 0 || thirst <= 0) health -= (int)Math.Ceiling(elapsed * 1.0);
        if (fatigue <= 0) health -= (int)Math.Ceiling(elapsed * .5);
        if (profile.Injury == "bleeding") health -= (int)Math.Ceiling(elapsed * 2.0);

        var targetTemp = night ? 36.1f : 36.6f;
        if (season == 3) targetTemp -= .4f;          // Winter
        else if (season == 1) targetTemp += .2f;     // Summer
        var temp = profile.BodyTemp + (targetTemp - profile.BodyTemp) * (float)Math.Min(1, elapsed / 30.0);

        return profile with
        {
            Hunger = hunger, Thirst = thirst, Fatigue = fatigue, Hygiene = hygiene,
            BodyTemp = temp, Health = Math.Clamp(health, 0, 100), Injury = profile.Injury,
            SurvivalAtUnixMs = nowUnixMs
        };
    }

    public static float Capacity(ProfileData profile)
    {
        var gathering = SkillLevel(profile, "gathering");
        return ItemCatalog.DefaultCapacity + (gathering - 1) * 1.5f + (profile.Outfit == "explorer" ? 6f : 0f);
    }

    public static float CarryWeight(ProfileData profile) => Inventory.Weight(profile.Items);

    public static bool CanCarry(ProfileData profile, string item, int amount = 1) =>
        CarryWeight(profile) + ItemCatalog.Get(item).Weight * amount <= Capacity(profile) + .001f;

    public static float StatFor(ProfileData profile, string item, string field)
    {
        var quality = profile.Quality.TryGetValue(item, out var value) ? value : .5f;
        var multiplier = Quality.Multiplier(Quality.Tier(quality));
        return field switch
        {
            "damage" => ItemCatalog.Get(item).Damage * multiplier,
            "armor" => ItemCatalog.Get(item).Armor * Math.Min(1.35f, multiplier),
            "tool" => ItemCatalog.Get(item).ToolPower * multiplier,
            _ => multiplier
        };
    }

    // Damage the player deals with whatever is in hand. Fists always work.
    public static int AttackPower(ProfileData profile)
    {
        var weapon = profile.Weapon;
        var baseDamage = weapon == ItemCatalog.Fists ? 6f : StatFor(profile, weapon, "damage");
        return Math.Max(1, (int)Math.Round(baseDamage * (1 + (SkillLevel(profile, "combat") - 1) * .05f)));
    }

    public static float DamageReduction(ProfileData profile)
    {
        var armor = profile.Armor == ItemCatalog.None ? 0f : StatFor(profile, profile.Armor, "armor");
        return Math.Clamp(armor, 0, .7f);
    }

    public static ProfileData Damage(ProfileData profile, int amount, string? injury = null)
    {
        var reduced = (int)Math.Max(1, Math.Round(amount * (1 - DamageReduction(profile))));
        var health = Math.Max(0, profile.Health - reduced);
        return profile with
        {
            Health = health,
            Injury = health == 0 ? "none" : injury ?? profile.Injury
        };
    }

    public static int WantedStars(ProfileData profile, long now)
    {
        if (profile.Wanted <= 0) return 0;
        var minutes = (now - profile.LastCrimeUnixMs) / 60000.0;
        var stars = profile.Wanted - (int)Math.Max(0, Math.Floor(minutes / 10));
        return Math.Clamp(stars, 0, 5);
    }

    public static string OutfitForArmor(string armor) => armor switch
    {
        "leatherVest" => "explorer",
        "plateArmor" => "knight",
        _ => "farmer"
    };
}
