using System;

namespace StorybookFarm.Protocol
{
    // Shared movement/generation edge, so the authoritative server and every client clamp
    // exploration to the same square.
    public static class WorldBounds
    {
        // 600 m across. Raised from 320 m on 2026-11-29 so the valley has somewhere to go: the
        // biomes sit 190-230 m out and the regions between them are walked, not glimpsed.
        public const float Half = 300f;
    }

    [Serializable]
    public sealed class JoinRequest
    {
        public string name;
        // The content manifest hash the client is running. Empty means "unknown" and is accepted;
        // a *different* hash is refused so two players never share a world with divergent mods.
        public string contentHash;
        // Per-install secret that owns this name. The valley stores only its hash; the first join
        // claims the profile, later joins must match. Empty means "old client" and is only
        // accepted while the name is unclaimed.
        public string claim;
        // Ask for the authored world once, in the join reply, instead of in every snapshot. A
        // client that sets this must keep the catalogue and fill it back into each snapshot; one
        // that leaves it false keeps getting complete snapshots.
        public bool wantsCatalog;
    }

    [Serializable]
    public sealed class JoinReply
    {
        public string token;
        public string playerId;
        // The authoritative hash for this valley, so a client that joined blind can cache it.
        public string contentHash;
        public FarmSnapshot farm;
        // Present only when the join asked for it: the parts of the world that never change
        // while the content set does not. `farm` here is still complete, so a client can show
        // the valley before it has merged anything.
        public WorldCatalog catalog;
    }

    // The authored world, handed over once. Everything in it is a property of the content set,
    // not of the session: labels, dialogue, room geometry and where things stand. The fields a
    // catalogue entry leaves at zero (a node's countdown, an animal's position) are the state the
    // snapshot keeps sending.
    [Serializable]
    public sealed class WorldCatalog
    {
        // The content hash these entries belong to. A client that reconnects to a valley with a
        // different hash throws its copy away.
        public string hash;
        public NodeSnapshot[] nodes;
        public WildlifeSnapshot[] wildlife;
        public NpcSnapshot[] npcs;
        public InteriorSnapshot[] interiors;
        // Additive: each beast's fixed facts (id, kind, name, maxHealth, boss). A snapshot after
        // join leaves kind and name null, and the client fills them back in from here.
        public EnemySnapshot[] enemies;
    }

    // What is left of a room once its geometry has been handed over: whether its door is open
    // right now. The opening rule stays on the server, so the client never recomputes it.
    [Serializable]
    public sealed class InteriorStateSnapshot
    {
        public string id;
        public bool open;
    }

    [Serializable]
    public sealed class MoveRequest
    {
        public float x;
        public float z;
    }

    // One envelope for every world interaction. Only the fields the action needs are read; the
    // rest stay at their defaults, which keeps the Unity client's JsonUtility serialisation simple.
    [Serializable]
    public sealed class FarmAction
    {
        public string commandId;
        public string action;
        public int plotId;
        public float plotX;
        public float plotZ;
        public string item;
        public string recipe;
        public int nodeId = -1;
        public int enemyId = -1;
        public int animalId = -1;
        public string target;
        public string vehicle;
        public string questId;
        public string interiorId;
        public string containerId;
        public int amount;
        public float precision = -1f;
        public string wantItem;
        public int wantAmount;
        public string emote;
    }

    [Serializable]
    public sealed class ActionReply
    {
        public bool ok;
        public string message;
        public FarmSnapshot farm;
    }

    [Serializable]
    public sealed class FarmSnapshot
    {
        public long revision;
        public long serverUnixMs;
        public int coins;
        public int seeds;
        public int harvest;
        // The average soil quality behind the produce in the barn, 0-100, and the word for it.
        // It is what the market pays a bonus on, so two farms with the same crate count can be
        // worth very different money.
        public int harvestQuality;
        public string harvestQualityName;
        // What the market would pay for the whole barn right now: the flat price per crate plus
        // the quality bonus. Sent rather than derived, so the HUD and the ledger agree exactly.
        public int harvestValue;
        public PlotSnapshot[] plots;
        // Property boundary, barn/well levels and decorations; -1 costs mean "already maxed".
        public PropertySnapshot property;
        public PlayerSnapshot[] players;
        public NodeSnapshot[] nodes;
        public WildlifeSnapshot[] wildlife;
        public EnemySnapshot[] enemies;
        public VehicleSnapshot[] vehicles;
        public NpcSnapshot[] npcs;
        public InteriorSnapshot[] interiors;
        // Sent instead of `interiors` to a client that took the catalogue: the door state of each
        // room, by id. Null for a client that gets the rooms in full.
        public InteriorStateSnapshot[] interiorStates;
        public ContainerSnapshot[] containers;
        public TradeSnapshot[] trades;
        public WorldSnapshot world;
    }

    // One open barter: the sender hands over giveItem x giveCount and asks for
    // wantItem x wantCount in return (wantCount 0 is a gift). Both sides are explicit in the
    // offer, so accepting is informed consent rather than a guess.
    [Serializable]
    public sealed class TradeSnapshot
    {
        public string from;
        public string to;
        public string giveItem;
        public string giveName;
        public int giveCount;
        public string wantItem;
        public string wantName;
        public int wantCount;
        public int secondsLeft;
    }

    // NPCs carry the quest definition they offer. Whether the *local* player has taken it is
    // per-player state and travels on PlayerSnapshot.quests.
    [Serializable]
    public sealed class NpcSnapshot
    {
        public string id;
        public string name;
        public string role;
        public float x;
        public float z;
        public string place;
        public string greeting;
        public bool hasQuest;
        public string questId;
        public string questTitle;
        public string questSummary;
        public string questObjective;
        public string questReward;
        public string prerequisiteId;
        public string prerequisiteTitle;
        public string interiorId;
        // The daily rhythm: where the villager is staged this hour. Posture is a terse state
        // ("asleep" stages the villager lying down); activity is the readable line.
        public string posture;
        public string activity;
    }

    // One server-owned room: where its door is in the open world, and the room itself at a fixed
    // offset. Fixtures carry their absolute position so the client draws without extra math.
    [Serializable]
    public sealed class InteriorSnapshot
    {
        public string id;
        public string name;
        public string kind;
        public string doorLabel;
        public float doorX;
        public float doorZ;
        public float doorRadius;
        public float baseX;
        public float baseZ;
        public float halfWidth;
        public float halfDepth;
        public float spawnX;
        public float spawnZ;
        public int openHour;
        public int closeHour;
        public bool open;
        public string hours;
        public FixtureSnapshot[] fixtures;
    }

    [Serializable]
    public sealed class FixtureSnapshot
    {
        public string id;
        public string kind;
        public string label;
        public float x;
        public float z;
        public float radius;
        public string containerId;
    }

    // The shared container model: interior chests, shop stock and vehicle trunks. Contents are
    // world state, so the client shows them but never decides them.
    [Serializable]
    public sealed class ContainerSnapshot
    {
        public string id;
        public string label;
        public string kind;
        public string interiorId;
        public float x;
        public float z;
        public float radius;
        public float capacityKg;
        public float weight;
        public ItemSlot[] items;
    }

    [Serializable]
    public sealed class QuestSnapshot
    {
        public string id;
        public string title;
        public string giver;
        public string status;
        public string progress;
        public string objective;
        public string reward;
        public bool ready;
    }

    [Serializable]
    public sealed class WorldSnapshot
    {
        public int seed;
        public long worldStartUnixMs;
        public int day;
        public float hour;
        public int season;
        public string seasonName;
        public bool night;
        // The season's effect on the beds, published so the HUD can explain what the player
        // feels: growth progress per second relative to the base timer, produce per harvested
        // bed, and a short label such as "autumn harvest".
        public float growthRate;
        public int harvestYield;
        public string seasonFarming;
        // The season's market: what a crate of produce sells for in percent of its list price,
        // how many quality points the weather adds to (or takes from) a crop harvested now, and
        // a short line on what the stall wants, such as "produce glut, wool and hide rising".
        public int cropDemand;
        public int cropQualityShift;
        public string seasonMarket;
    }

    [Serializable]
    public sealed class PropertySnapshot
    {
        public int landTier;
        public float landRadius;
        public int nextLandCost;
        public int barnTier;
        public int barnCapacity;
        public int nextBarnCost;
        public int wellTier;
        public int growPercent;
        public int nextWellCost;
        // The cottage (HomeRules): level, its name, the coins for the next level (-1 at the top),
        // the home chest's capacity and what a night in the cottage bed heals.
        public int homeTier;
        public string homeName;
        public int nextHomeCost;
        public float homeChestKg;
        public int homeSleepHealing;
        // The hillside cabin (HomeRules): who holds its deed ("" while it is for sale) and its price.
        public string cabinOwner;
        public int cabinCost;
        public int charm;
        // The percentage the farm's charm adds to what the stall pays for crops (0 to 10).
        public int charmBonusPercent;
        public DecorSnapshot[] decor;
    }

    [Serializable]
    public sealed class DecorSnapshot
    {
        public int id;
        public string kind;
        public float x;
        public float z;
    }

    [Serializable]
    public sealed class PlotSnapshot
    {
        public int id;
        public float x;
        public float z;
        public string stage;
        public long readyAtUnixMs;
        // How much the soil of this bed has left to give, 0-100, and the word for it. Harvesting
        // takes from it, composting puts back, and a bed left bare recovers on its own.
        public int richness;
        public string soil;
    }

    [Serializable]
    public sealed class ItemSlot
    {
        public string item;
        public string name;
        public int count;
        public float weight;
        public string quality;
    }

    [Serializable]
    public sealed class SkillSnapshot
    {
        public string id;
        public int level;
        public int xp;
    }

    [Serializable]
    public sealed class PlayerSnapshot
    {
        public string id;
        public string name;
        public float x;
        public float z;
        public float yaw;
        public float hunger;
        public float thirst;
        public float fatigue;
        public float hygiene;
        public float bodyTemp;
        public int health;
        public int level;
        public int xp;
        public int wanted;
        public string injury;
        public float weight;
        public float capacity;
        public string tool;
        public string weapon;
        public string armor;
        public string outfit;
        public bool mounted;
        public string vehicle;
        public float fuel;
        public float vehicleHealth;
        public bool pvp;
        public string interiorId;
        public string interiorName;
        public ItemSlot[] items;
        public SkillSnapshot[] skills;
        public QuestSnapshot[] quests;
        // Presentation only: which emote was played and when, so every client shows the same
        // bubble for the same window.
        public string emote;
        public long emoteAtUnixMs;
        // The session's current waypoint, or zero once it expired. The position is the server's
        // own record of where the pinging player stood.
        public float pingX;
        public float pingZ;
        public long pingAtUnixMs;
        // Additive: the last time a beast bit this player, who did it and for how much, and the
        // last time they were knocked down and carried home. Zero/empty when it never happened.
        // Clients use these for hit flashes, shake and the "you were knocked out" card.
        public long hurtAtUnixMs;
        public string hurtBy;
        public int hurtAmount;
        public long downedAtUnixMs;
        // Additive: the newcomer guide. guideStep is empty once every step is met; guideText is
        // then the farewell line. hasGuideTarget says whether guideX/guideZ point somewhere.
        public string guideStep;
        public string guideText;
        public int guideIndex;
        public int guideCount;
        public bool hasGuideTarget;
        public float guideX;
        public float guideZ;
    }

    // An animal that is not an enemy. Position comes from the server every snapshot; `startled`
    // says it is keeping its distance from somebody walking, and `ready` that it has something to
    // give to whoever stands still beside it.
    [Serializable]
    public sealed class WildlifeSnapshot
    {
        public int id;
        public string kind;
        public string name;
        public float x;
        public float z;
        public string posture;
        public bool startled;
        public bool ready;
        public int secondsToReady;
        // The item id this animal gives, empty when it gives nothing. Its readable name comes
        // from the client's own item catalog: a snapshot at ten per second carries no prose.
        public string gift;
        // The homestead's own animals can be fed; a fed hen lays more and sooner, and a hungry one
        // does not lay in winter. Seconds of feed left, 0 when hungry or not livestock.
        public bool livestock;
        public int fedSecondsLeft;
    }

    [Serializable]
    public sealed class NodeSnapshot
    {
        public int id;
        public string kind;
        public float x;
        public float z;
        public string label;
        public bool ready;
        public int secondsRemaining;
    }

    [Serializable]
    public sealed class EnemySnapshot
    {
        public long attackAtUnixMs;
        public float attackRadius;
        // Additive (combat brush-up): the pending attack's style ("bite", "charge", "slam",
        // "volley", "" when none), its locked aim, the lane length for a charge, and the moment
        // the last player blow landed (the client holds the beast's pose for two frames).
        public string attackKind;
        public float attackLength;
        public float aimX;
        public float aimZ;
        public long hitAtUnixMs;
        public int id;
        public string kind;
        public string name;
        public float x;
        public float z;
        public int health;
        public int maxHealth;
        public bool alive;
        public bool boss;
        public int secondsToRespawn;
        // Additive: "idle", "chasing", "searching" or "returning", plus the player being
        // hunted ("" when nobody). Older clients simply ignore both fields.
        public string state;
        public string target;
    }

    [Serializable]
    public sealed class VehicleSnapshot
    {
        public string id;
        public string ownerId;
        public string type;
        public float x;
        public float z;
        public bool mounted;
        public float fuel;
        public float health;
        public float speed;
    }

    [Serializable]
    public sealed class ErrorReply
    {
        public string message;
    }

    // What the title menu shows before anyone joins, read with GET /api/save. `started` is false
    // for a valley nobody has acted in yet, which is when the menu offers New game only. POST
    // /api/new-farm answers with the same shape for the farm that replaced the old one.
    [Serializable]
    public sealed class SaveSummary
    {
        public bool started;
        public int day;
        public string season;
        public int coins;
        public int harvest;
        public int plots;
        public string[] farmers;
        public int online;
        // Where the previous farm was copied before a new one replaced it; empty otherwise.
        public string archived;
    }

    // The body POST /api/new-farm requires, so a stray request cannot wipe a farm by accident.
    [Serializable]
    public sealed class NewFarmRequest
    {
        public const string Phrase = "start a new farm";
        public string confirm;
    }
}
