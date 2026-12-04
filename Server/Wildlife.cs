#nullable enable
namespace StorybookFarm.Server;

// The animals that are not enemies. They make the valley feel inhabited and they are worth
// walking to: an animal that trusts you hands over something no node drops. Their whole motion is
// a pure function of the world clock and where the players are standing, so nothing about them is
// stored, ticked or saved except the one thing that must be - when each of them can give again.
public sealed record WildlifeDef(int Id, string Kind, string Label, string Place,
    float HomeX, float HomeZ, float Range, float Speed, float ShyRadius,
    string? Gift, int GiftMin, int GiftMax, long RestMs, string Note);

public static class WildlifeCatalog
{
    // Close enough to touch, which is nearer than the gathering radius: an animal is not a bush.
    public const float CoaxRadius = 2.4f;
    // Inside this ring an animal minds a player who is walking, and keeps its distance.
    public const float StartleMemoryMs = 700;
    // How far a startled animal will give ground beyond the ring it was startled in.
    public const float FleeMargin = 1.6f;
    // Standing still is how a player gets near an animal: inside this ring a calm animal grows
    // curious and closes the gap over ApproachMs, which is the only way to come within reach.
    public const float CuriousFactor = 2.5f;
    public const float ApproachMs = 2500;
    public const float ApproachGap = 1.2f;
    public const string Resting = "resting";
    public const string Grazing = "grazing";
    public const string Startled = "startled";

    public static readonly WildlifeDef[] All =
    {
        new(0, "hen", "Speckled hen", "the homestead yard", -4.5f, 6.5f, 2.6f, .55f, 2.2f,
            "egg", 1, 2, 240_000, "Scratching about the yard. Stand still and she will come to you."),
        new(1, "hen", "Brown hen", "the homestead yard", -2.8f, 8.2f, 2.2f, .5f, 2.2f,
            "egg", 1, 1, 240_000, "Pecking at the fiber patch."),
        new(2, "bunny", "Meadow bunny", "the near meadow", 11f, 12f, 5f, 1.1f, 4.5f,
            "wool", 1, 2, 300_000, "Fast, and gone the moment you hurry."),
        new(3, "bunny", "Hedgerow bunny", "the village green", -7.5f, 26f, 4.2f, 1f, 4.5f,
            "wool", 1, 1, 300_000, "Lives in Mira's hedgerows."),
        new(4, "deer", "Whisperwood doe", "the Whisperwood", -46f, 26f, 9f, .9f, 7f,
            "hide", 1, 2, 420_000, "She will let you near if you stop walking."),
        new(5, "deer", "Young stag", "the Whisperwood", -52f, 16f, 10f, 1f, 8f,
            "hide", 1, 1, 420_000, "Keeps the treeline between you and him."),
        new(6, "fox", "Red fox", "the Whisperwood edge", -38f, 34f, 12f, 1.6f, 9f,
            null, 0, 0, 0, "Crosses the clearing at a trot and does not stop for anyone."),
        new(7, "duck", "River duck", "the river bend", -19f, 54f, 6f, .7f, 3.6f,
            "egg", 1, 2, 240_000, "Nests in the reeds by the water."),
        new(8, "duck", "Tideflats duck", "the Tideflats", 21f, 58f, 6.5f, .75f, 3.6f,
            "egg", 1, 1, 240_000, "Walks the shallows at the flats."),
        new(9, "goat", "Highland goat", "the highlands", 57f, 23f, 7f, .8f, 4f,
            "wool", 1, 2, 300_000, "Unbothered by anything smaller than a wolf."),
        new(10, "bee", "Meadow bees", "the meadow berries", 44f, 41f, 3.4f, 1.4f, 2.6f,
            "honey", 1, 2, 360_000, "A drowsy swarm over the berry canes."),
        new(11, "bee", "Hedgerow bees", "the village berries", -8.6f, 29f, 3f, 1.3f, 2.6f,
            "honey", 1, 1, 360_000, "Mira keeps them for her remedies."),
        new(12, "crab", "Ruin crab", "the ruins", 11f, 65f, 4.5f, .6f, 2.4f,
            null, 0, 0, 0, "Sidles between the fallen stones, minding its own business."),
        new(13, "crow", "Ruin crow", "the ruins", 7f, 62f, 8f, 1.5f, 6f,
            null, 0, 0, 0, "Watches the Warden's steps from the broken arch."),
        // The far regions, 2026-11-29: the animals that make the long walk feel inhabited.
        new(14, "deer", "Pinewood hind", "the north pines", -22f, 202f, 14f, 1f, 8f,
            "hide", 2, 3, 420_000, "Grazes the needle floor where the light comes through."),
        new(15, "deer", "Pinewood fawn", "the north pines", -16f, 214f, 8f, .9f, 6f,
            "hide", 1, 2, 420_000, "Never far from the hind."),
        new(16, "fox", "Pine fox", "the north pines", -32f, 190f, 16f, 1.7f, 10f,
            null, 0, 0, 0, "Hunts the clearing edges and ignores you."),
        new(17, "duck", "Marsh duck", "the lily marsh", 200f, 120f, 9f, .7f, 3.6f,
            "egg", 2, 3, 240_000, "Dabbles between the lily pads."),
        new(18, "bee", "Marsh bees", "the lily marsh", 190f, 132f, 4f, 1.3f, 2.6f,
            "honey", 2, 3, 360_000, "The marsh flowers keep them busy all day."),
        new(19, "goat", "Badland goat", "the rocky badland", 192f, -158f, 11f, .9f, 4.5f,
            "wool", 2, 3, 300_000, "Stands on the scree as if it were flat ground."),
        new(20, "crow", "Badland crow", "the rocky badland", 200f, -170f, 13f, 1.6f, 7f,
            null, 0, 0, 0, "Calls once, then watches you work the seam."),
    };

    public static WildlifeDef? Find(int id) => All.FirstOrDefault(animal => animal.Id == id);

    // ---- livestock ----
    // The hens in the homestead yard are the farm's animals, not wild ones: they can be fed, a fed
    // hen lays more and sooner, and in winter a hungry hen does not lay at all.
    public const float FeedRadius = 4.5f;
    public static readonly long FedMs = (long)(WorldClock.DaySeconds * 1000);
    public static readonly string[] Feed = { "crop", "berry" };

    public static bool IsLivestock(WildlifeDef animal) => animal.Kind == "hen";

    public static bool Fed(WildlifeData animal, long now) => animal.FedUntilUnixMs > now;

    // Whether the animal would give something to a player beside it right now.
    public static bool CanGive(WildlifeDef def, WildlifeData animal, int season, long now) =>
        def.Gift is not null && animal.ReadyAtUnixMs <= now &&
        !(IsLivestock(def) && season == 3 && !Fed(animal, now));

    // A fed hen gives one more than a hungry one, and rests a quarter less before the next.
    public static int CareBonus(WildlifeDef def, WildlifeData animal, long now) =>
        IsLivestock(def) && Fed(animal, now) ? 1 : 0;

    public static long RestMs(WildlifeDef def, WildlifeData animal, long now) =>
        CareBonus(def, animal, now) > 0 ? def.RestMs * 3 / 4 : def.RestMs;

    public readonly record struct Sighting(float X, float Z, bool Startled);

    // Where an animal is now. The loop around its home is a pure function of the world clock, so
    // every client draws the same path from the same snapshot; walking players push it outward.
    public static Sighting Where(WildlifeDef animal, FarmData world, WorldTime time, long now,
        IEnumerable<PlayerSession> players)
    {
        var x = animal.HomeX;
        var z = animal.HomeZ;
        if (!time.Night)
        {
            // A per-animal phase keeps two animals of one kind from pacing in lockstep.
            var seconds = (now - world.WorldStartUnixMs) / 1000.0;
            var angle = Phase(animal.Id) + seconds * animal.Speed / Math.Max(.5f, animal.Range);
            x += animal.Range * (float)Math.Cos(angle);
            z += animal.Range * (float)Math.Sin(angle);
        }
        var startled = false;
        PlayerSession? nearestStill = null;
        var nearestStillDistance = float.MaxValue;
        var curious = animal.ShyRadius * CuriousFactor;
        foreach (var player in players)
        {
            // Indoors is another coordinate space, and a player standing still is no threat.
            if (player.InteriorId is not null) continue;
            var dx = x - player.X;
            var dz = z - player.Z;
            var distance = (float)Math.Sqrt(dx * dx + dz * dz);
            if (now - player.MovedAtUnixMs > StartleMemoryMs)
            {
                if (distance < curious && distance < nearestStillDistance)
                {
                    nearestStill = player;
                    nearestStillDistance = distance;
                }
                continue;
            }
            if (distance >= animal.ShyRadius) continue;
            startled = true;
            // Give ground along the line away from the player, out past the ring it minds.
            var push = animal.ShyRadius + FleeMargin - distance;
            if (distance < .01f)
            {
                x += push;
                continue;
            }
            x += dx / distance * push;
            z += dz / distance * push;
        }
        // Nobody is walking and somebody is waiting: the animal comes to them, slowly, and stops
        // an arm's length short. The longer they hold still, the nearer it gets.
        if (!startled && nearestStill is not null && nearestStillDistance > ApproachGap)
        {
            var still = Math.Max(0, now - nearestStill.MovedAtUnixMs - (long)StartleMemoryMs);
            var t = (float)Math.Clamp(still / ApproachMs, 0, 1);
            if (t > 0)
            {
                var dx = x - nearestStill.X;
                var dz = z - nearestStill.Z;
                var nearX = nearestStill.X + dx / nearestStillDistance * ApproachGap;
                var nearZ = nearestStill.Z + dz / nearestStillDistance * ApproachGap;
                x += (nearX - x) * t;
                z += (nearZ - z) * t;
            }
        }
        return new Sighting(
            Math.Clamp(x, -StorybookFarm.Protocol.WorldBounds.Half, StorybookFarm.Protocol.WorldBounds.Half),
            Math.Clamp(z, -StorybookFarm.Protocol.WorldBounds.Half, StorybookFarm.Protocol.WorldBounds.Half),
            startled);
    }

    public static string Posture(WildlifeDef animal, WorldTime time, bool startled) =>
        startled ? Startled : time.Night ? Resting : Grazing;

    private static double Phase(int id) => (id * 2.399963f) % (Math.PI * 2);
}
