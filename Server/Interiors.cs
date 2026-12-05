#nullable enable
using StorybookFarm.Protocol;

namespace StorybookFarm.Server;

// A fixture inside a room. The container ones are the chests, cabinets and shelves that hold
// player property; the rest are interaction stations the client renders and the rules recognise.
public sealed record FixtureDef(string Id, string Kind, string Label, float X, float Z, float Radius,
    string? ContainerId = null, float CapacityKg = 0f);

// Rooms are server-owned state, not scene loads. Every interior lives at a fixed offset in the
// same coordinate space as the open world (x = 400 + index * 26), so one snapshot, one movement
// clamp and one action pipeline describe both places.
public sealed record InteriorDef(string Id, string Name, string Kind, string DoorLabel,
    float DoorX, float DoorZ, float DoorRadius, float BaseX, float BaseZ, float HalfWidth,
    float HalfDepth, float SpawnX, float SpawnZ, int OpenHour, int CloseHour,
    FixtureDef[] Fixtures, string? NpcId = null, string? KeyItem = null)
{
    public float ExitX => DoorX;
    public float ExitZ => DoorZ + 1.8f;
    public bool HasHours => OpenHour != 0 || CloseHour != 24;
}

public static class InteriorCatalog
{
    public const float EnterRadius = 2.6f;
    public const float Offset = 400f;
    public const float Spacing = 26f;

    public static readonly InteriorDef[] All =
    {
        Room("cottage", "Homestead cottage", "home", "Cottage door", -7f, 3f, 2.4f, 0,
            3.8f, 3.2f, 0f, 24f, new[]
            {
                new FixtureDef("bed", "bed", "Cottage bed", -1.6f, -1.2f, 2.2f),
                new FixtureDef("chest", "chest", "Home chest", 2.2f, -2f, 1.8f, "chest:cottage", 60f),
                new FixtureDef("hearth", "hearth", "Cottage hearth", 2.2f, 2f, 2f)
            }),
        Room("smithy", "City smithy", "craft", "Smithy door", 62f, -55.5f, 2.4f, 1,
            4.2f, 3.4f, 7f, 19f, new[]
            {
                new FixtureDef("forge", "forge", "Smith's anvil", -1.5f, -2.2f, 2.6f),
                new FixtureDef("bench", "workbench", "Smith's bench", 1.4f, 2.2f, 2f),
                new FixtureDef("chest", "chest", "Smithy strongbox", -3f, 2.2f, 1.8f, "chest:smithy", 120f)
            }, "brenna"),
        Room("shop", "Village general store", "trade", "Store door", 7f, -8f, 2.6f, 2,
            4.2f, 3.4f, 8f, 18f, new[]
            {
                new FixtureDef("counter", "counter", "Shop counter", 0f, -2f, 2.4f),
                new FixtureDef("shelf", "chest", "Stock shelf", -3f, 1.6f, 2f, "chest:shop", 150f),
                new FixtureDef("crate", "chest", "Delivery crate", 3f, 1.8f, 1.8f, "chest:shop.crate", 80f)
            }, "pike"),
        Room("office", "City office", "work", "Office door", 57f, -60f, 2.4f, 3,
            4.4f, 3.2f, 8f, 18f, new[]
            {
                new FixtureDef("desk", "counter", "Office desk", 0f, -1.8f, 2.2f),
                new FixtureDef("cabinet", "chest", "Filing cabinet", 3f, 2f, 1.8f, "chest:office", 80f),
                new FixtureDef("cooler", "hearth", "Water cooler", -3f, 2f, 1.8f)
            }, "aldous"),
        Room("inn", "The Wayfarer inn", "rest", "Inn door", 3f, 37f, 2.6f, 4,
            4.4f, 3.6f, 0f, 24f, new[]
            {
                new FixtureDef("bedA", "bed", "Inn bed", -2.4f, -1.6f, 2.2f),
                new FixtureDef("bedB", "bed", "Inn bed", 2.4f, -1.6f, 2.2f),
                new FixtureDef("hearth", "hearth", "Inn hearth", 0f, 2.2f, 2.4f),
                new FixtureDef("chest", "chest", "Guest chest", 3.4f, 2.4f, 1.6f, "chest:inn", 60f)
            }, "nell"),
        Room("clinic", "Village clinic", "care", "Clinic door", -5f, 38f, 2.4f, 5,
            4f, 3.2f, 8f, 20f, new[]
            {
                new FixtureDef("cot", "cot", "Clinic cot", -1.8f, -1.4f, 2.2f),
                new FixtureDef("cabinet", "chest", "Medicine cabinet", 2.6f, 2f, 1.8f, "chest:clinic", 60f),
                new FixtureDef("desk", "counter", "Clinic desk", 2f, -1.8f, 2f)
            }, "wren"),
        Room("police", "Village police post", "law", "Police door", 52f, -62f, 2.4f, 6,
            4.2f, 3.2f, 0f, 24f, new[]
            {
                new FixtureDef("desk", "counter", "Duty desk", 0f, -1.8f, 2.2f),
                new FixtureDef("locker", "chest", "Evidence locker", -3f, 2f, 1.8f, "chest:police", 100f),
                new FixtureDef("cot", "cot", "Holding cot", 2.6f, 2f, 2f)
            }, "reed"),
        Room("ruinhall", "Ruined hall", "ruin", "Ruin doorway", 10f, 62f, 2.8f, 7,
            5f, 4f, 0f, 24f, new[]
            {
                new FixtureDef("altar", "altar", "Ruin altar", 0f, -1f, 2.6f),
                new FixtureDef("chest", "chest", "Relic cache", 3.2f, 2.6f, 1.8f, "chest:ruinhall", 120f),
                new FixtureDef("brazier", "hearth", "Brazier", -3.2f, 2.4f, 2f)
            }),
        // The ruin complex: two fought-through levels behind keys. Kind "dungeon" is the one room
        // kind where attacking is allowed (GameRules), so the keeper and the shades can be fought.
        Room("ruindepths1", "Ruin vaults, first level", "dungeon", "Warden's door", 215f, 36f, 2.6f, 8,
            5f, 4.5f, 0f, 24f, new[]
            {
                new FixtureDef("brazier", "hearth", "Vault brazier", -3.6f, -2.6f, 2f)
            }, "ysolt", "ruinKey"),
        Room("ruindepths2", "Ruin vaults, second level", "dungeon", "Ember door", 217f, 21f, 2.6f, 9,
            5f, 4.5f, 0f, 24f, new[]
            {
                new FixtureDef("beacon", "altar", "The final beacon", 0f, 2.6f, 2.6f)
            }, "anselm", "emberKey"),
        // A second home one player can buy (HomeRules): a bed, a hearth and a private chest.
        Room("cabin", "Hillside cabin", "home", "Cabin door", -14f, 24f, 2.4f, 10,
            3.4f, 3f, 0f, 24f, new[]
            {
                new FixtureDef("bed", "bed", "Cabin bed", -1.4f, -1f, 2.2f),
                new FixtureDef("chest", "chest", "Cabin chest", 2.2f, -1.8f, 1.6f, "chest:cabin", 80f),
                new FixtureDef("hearth", "hearth", "Cabin hearth", 2f, 1.8f, 2f)
            })
    };

    private static readonly Dictionary<string, InteriorDef> Index =
        All.ToDictionary(room => room.Id, StringComparer.Ordinal);

    public static InteriorDef? Find(string? id) =>
        id is not null && Index.TryGetValue(id, out var room) ? room : null;

    public static FixtureDef? Fixture(string? interiorId, string? fixtureId)
    {
        var room = Find(interiorId);
        if (room is null || fixtureId is null) return null;
        foreach (var fixture in room.Fixtures) if (fixture.Id == fixtureId) return fixture;
        return null;
    }

    // A container id names the room and fixture ("chest:cottage") so the rule layer never has to
    // search the world to know where property is allowed to live.
    public static InteriorDef? RoomOfContainer(string? containerId)
    {
        if (string.IsNullOrEmpty(containerId)) return null;
        foreach (var room in All)
            foreach (var fixture in room.Fixtures)
                if (fixture.ContainerId == containerId) return room;
        return null;
    }

    public static bool IsOpen(InteriorDef room, float hour)
    {
        if (!room.HasHours) return true;
        return room.OpenHour < room.CloseHour
            ? hour >= room.OpenHour && hour < room.CloseHour
            : hour >= room.OpenHour || hour < room.CloseHour;
    }

    public static string HoursLabel(InteriorDef room) =>
        room.HasHours ? room.OpenHour.ToString("00") + ":00–" + room.CloseHour.ToString("00") + ":00" : "Always open";

    private static InteriorDef Room(string id, string name, string kind, string doorLabel,
        float doorX, float doorZ, float doorRadius, int index, float halfWidth, float halfDepth,
        float openHour, float closeHour, FixtureDef[] fixtures,
        string? npcId = null, string? keyItem = null)
    {
        var baseX = Offset + index * Spacing;
        var baseZ = 0f;
        // Door fixtures sit on the room's south wall; the client draws the frame there.
        var door = new FixtureDef("door", "door", "Door to " + name, 0f, -halfDepth + .35f, 1.6f);
        var all = new List<FixtureDef>(fixtures.Length + 1) { door };
        all.AddRange(fixtures);
        return new InteriorDef(id, name, kind, doorLabel, doorX, doorZ, doorRadius, baseX, baseZ,
            halfWidth, halfDepth, baseX, baseZ - halfDepth + 2f, (int)openHour, (int)closeHour,
            all.ToArray(), npcId, keyItem);
    }

    public static bool Inside(InteriorDef room, float x, float z) =>
        Math.Abs(x - room.BaseX) <= room.HalfWidth + .001f &&
        Math.Abs(z - room.BaseZ) <= room.HalfDepth + .001f;

    public static float FixtureX(InteriorDef room, FixtureDef fixture) => room.BaseX + fixture.X;
    public static float FixtureZ(InteriorDef room, FixtureDef fixture) => room.BaseZ + fixture.Z;
}

public static class InteriorRules
{
    public static bool TryEnter(InteriorDef room, PlayerSession session, float hour, out string message)
    {
        if (session.InteriorId is not null)
        {
            message = "You are already inside. Step back outside first.";
            return false;
        }
        if (GameWorld.Distance(session.X, session.Z, room.DoorX, room.DoorZ) > room.DoorRadius)
        {
            message = "Walk up to " + room.DoorLabel.ToLowerInvariant() + " first.";
            return false;
        }
        if (!InteriorCatalog.IsOpen(room, hour))
        {
            message = room.Name + " is locked. Open " + InteriorCatalog.HoursLabel(room) + ".";
            return false;
        }
        session.Enter(room);
        message = "You step into " + room.Name + ".";
        return true;
    }

    public static bool TryExit(PlayerSession session, out string message)
    {
        var room = InteriorCatalog.Find(session.InteriorId);
        if (room is null)
        {
            message = "You are already outside.";
            return false;
        }
        session.LeaveInterior(room);
        message = "You step back outside.";
        return true;
    }
}

// One transfer model for every container in the world. Replace, never mutate: both dictionaries
// are rebuilt, so a failed rule leaves the save exactly as it was.
public static class ContainerRules
{
    public const float TrunkReach = 4f;

    public static string TrunkId(string name) => "trunk:" + name;

    public static bool IsTrunk(string? id) =>
        id is not null && id.StartsWith("trunk:", StringComparison.Ordinal);

    public static float Weight(Dictionary<string, int> items)
    {
        var total = 0f;
        foreach (var pair in items) total += ItemCatalog.Get(pair.Key).Weight * pair.Value;
        return total;
    }

    public static bool Store(FarmData state, ref ProfileData profile, PlayerSession session,
        FarmAction request, out FarmData updated, out string message)
    {
        updated = state;
        if (!TryLocate(state, session, profile, request.containerId, out var container, out message)) return false;
        var id = request.item;
        if (string.IsNullOrWhiteSpace(id) || !ItemCatalog.Exists(id))
        {
            message = "Unknown item.";
            return false;
        }
        var def = ItemCatalog.Get(id);
        var carried = Inventory.Count(profile.Items, id);
        if (carried <= 0)
        {
            message = "You are not carrying " + def.Name + ".";
            return false;
        }
        if (id == profile.Weapon || id == profile.Armor || id == profile.Tool)
        {
            message = "Unequip " + def.Name + " before storing it.";
            return false;
        }
        var count = Math.Clamp(request.amount <= 0 ? 1 : request.amount, 1, carried);
        var weight = Weight(container.Items);
        if (weight + def.Weight * count > container.CapacityKg + .001f)
        {
            message = containerLabel(container) + " is full (" + (int)Math.Ceiling(container.CapacityKg) + " kg).";
            return false;
        }
        var containers = new Dictionary<string, ContainerData>(state.Containers, StringComparer.Ordinal)
        {
            [container.Id] = container with { Items = Inventory.Add(container.Items, id, count) }
        };
        profile = profile with { Items = Inventory.Add(profile.Items, id, -count) };
        updated = state with { Containers = containers };
        message = "Stored " + count + " x " + def.Name + ".";
        return true;
    }

    public static bool Take(FarmData state, ref ProfileData profile, PlayerSession session,
        FarmAction request, out FarmData updated, out string message)
    {
        updated = state;
        if (!TryLocate(state, session, profile, request.containerId, out var container, out message)) return false;
        var id = request.item;
        if (string.IsNullOrWhiteSpace(id) || !ItemCatalog.Exists(id))
        {
            message = "Unknown item.";
            return false;
        }
        var stored = Inventory.Count(container.Items, id);
        if (stored <= 0)
        {
            message = "There is no " + ItemCatalog.Get(id).Name + " in there.";
            return false;
        }
        var count = Math.Clamp(request.amount <= 0 ? 1 : request.amount, 1, stored);
        var def = ItemCatalog.Get(id);
        if (!ProfileRules.CanCarry(profile, id, count))
        {
            message = "Your pack is full.";
            return false;
        }
        var containers = new Dictionary<string, ContainerData>(state.Containers, StringComparer.Ordinal)
        {
            [container.Id] = container with { Items = Inventory.Add(container.Items, id, -count) }
        };
        profile = profile with { Items = Inventory.Add(profile.Items, id, count) };
        updated = state with { Containers = containers };
        message = "Took " + count + " x " + def.Name + ".";
        return true;
    }

    // Reachability is the only thing that decides whether a transfer is legal: the same room and
    // arm's length for a chest, and the vehicle under you (or the spot you left it) for a trunk.
    public static bool TryLocate(FarmData state, PlayerSession session, ProfileData profile,
        string? containerId, out ContainerData container, out string message)
    {
        container = null!;
        message = string.Empty;
        if (string.IsNullOrWhiteSpace(containerId))
        {
            message = "Unknown container.";
            return false;
        }
        if (IsTrunk(containerId))
        {
            if (containerId != TrunkId(profile.Name))
            {
                message = "That vehicle belongs to someone else.";
                return false;
            }
            var def = GameWorld.Vehicle(profile.Vehicle);
            if (def is null || def.Capacity <= 0)
            {
                message = "Your vehicle has no trunk.";
                return false;
            }
            var x = session.TransportMounted ? session.X : profile.VehicleX;
            var z = session.TransportMounted ? session.Z : profile.VehicleZ;
            if (GameWorld.Distance(session.X, session.Z, x, z) > TrunkReach)
            {
                message = "Walk back to your vehicle.";
                return false;
            }
            container = state.Containers.TryGetValue(containerId, out var trunk)
                ? trunk
                : new ContainerData { Id = containerId, OwnerName = profile.Name, CapacityKg = def.Capacity };
            message = "Vehicle trunk";
            return true;
        }
        var room = InteriorCatalog.RoomOfContainer(containerId);
        if (room is null)
        {
            message = "Unknown container.";
            return false;
        }
        if (session.InteriorId != room.Id)
        {
            message = "That is inside " + room.Name + ".";
            return false;
        }
        var fixture = room.Fixtures.First(entry => entry.ContainerId == containerId);
        var fx = InteriorCatalog.FixtureX(room, fixture);
        var fz = InteriorCatalog.FixtureZ(room, fixture);
        if (GameWorld.Distance(session.X, session.Z, fx, fz) > fixture.Radius + .6f)
        {
            message = "Step closer to the " + fixture.Label.ToLowerInvariant() + ".";
            return false;
        }
        container = state.Containers.TryGetValue(containerId, out var stored)
            ? stored
            : new ContainerData
            {
                Id = containerId,
                CapacityKg = fixture.CapacityKg > 0 ? fixture.CapacityKg : 60f
            };
        message = fixture.Label;
        return true;
    }

    private static string containerLabel(ContainerData container) =>
        IsTrunk(container.Id) ? "The trunk" : "That container";
}
