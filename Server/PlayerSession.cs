#nullable enable
using StorybookFarm.Protocol;

namespace StorybookFarm.Server;

public sealed class PlayerSession
{
    public sealed record MutableState(float X, float Z, float Yaw, long LastActivity, long LastMove,
        string? InteriorId, bool TransportMounted, string? VehicleType, float VehicleSpeed,
        float Fuel, float VehicleHealth, string? Emote, long EmoteAtUnixMs,
        float PingX, float PingZ, long PingAtUnixMs, TradeOffer[] Offers);
    public const int CommandCapacity = 64;
    // Two minutes of silence is a doze, not a goodbye: the client heartbeat runs every 0.1 s
    // while the game runs, so only a killed process or a real quit goes quiet this long.
    // 15 s pruned players who merely alt-tabbed; this is the reconnect grace window (plan §9.1).
    public const double IdleSeconds = 120;

    // How long a same-name session may sit quiet before a reconnecting join may evict it.
    // Short enough that the client's backoff loop clears the window quickly; long enough that
    // a merely slow heartbeat can never hand a live player's name to a stranger.
    public const double ReclaimSeconds = 10;
    public const int PlayerCapacity = 4;
    private const double Speed = 3.5;
    private const double MaxMoveSeconds = 0.25;
    // The open world is walked between the authored hub and the generated regions, so the
    // authoritative bounds cover the whole map rather than the original farm square.
    private const float MinX = -WorldBounds.Half, MaxX = WorldBounds.Half,
        MinZ = -WorldBounds.Half, MaxZ = WorldBounds.Half;
    private readonly Dictionary<Guid, CommandOutcome> commands = new();
    private readonly Queue<Guid> commandOrder = new();
    public string Id { get; } = Guid.NewGuid().ToString("N");
    public string Name { get; }
    public float X { get; private set; } = GameWorld.Spawn.X;
    public float Z { get; private set; } = GameWorld.Spawn.Z;
    public float Yaw { get; private set; }
    public long LastActivity { get; set; }
    // This client took the authored world in its join reply, so its snapshots carry state only.
    // Decided once at join: a session cannot forget the catalogue half way through play.
    public bool HasCatalog { get; init; }
    // Null while outdoors. Rooms are server-owned: the position is already in interior space.
    public string? InteriorId { get; private set; }
    private long lastMove;

    // Transport lives on the session: it is per-connection state, while ownership of the vehicle
    // itself lives in the persisted profile.
    public bool TransportMounted { get; set; }
    public string? VehicleType { get; set; }
    public float VehicleSpeed { get; set; } = 1f;
    public float Fuel { get; set; } = 100f;
    public float VehicleHealth { get; set; } = 100f;

    // Emotes and barter offers are presentation/social state: they belong to the connection, not
    // to the save file, so a restart never resurrects a stale offer.
    public string? Emote { get; private set; }
    public long EmoteAtUnixMs { get; private set; }
    // Presentation of the last beast bite and knock-down. Session state on purpose: the health
    // they cost is persisted in the profile, the flash that announces it is not.
    // The last time this player actually covered ground, in server time. Wildlife minds a player
    // who is walking and ignores one who has stopped, so "standing still" has to be a fact the
    // rules can read, not a guess from the input axes.
    public long MovedAtUnixMs { get; set; }
    public long HurtAtUnixMs { get; set; }
    // The last swing that reached a beast. A swing takes time, so the next one waits for it.
    public long LastSwingUnixMs { get; set; }
    public string HurtBy { get; set; } = string.Empty;
    public int HurtAmount { get; set; }
    public long DownedAtUnixMs { get; set; }
    public List<TradeOffer> Offers { get; } = new();

    // The last waypoint this session placed. Like an emote it belongs to the connection: it is
    // never saved, so a restart cannot resurrect a stale marker.
    public float PingX { get; private set; }
    public float PingZ { get; private set; }
    public long PingAtUnixMs { get; private set; }

    public void ShowEmote(string emote, long now)
    {
        Emote = emote;
        EmoteAtUnixMs = now;
    }

    public void ShowPing(float x, float z, long now)
    {
        PingX = x;
        PingZ = z;
        PingAtUnixMs = now;
    }

    // GameRules.Apply may update connection state before its world save commits. FarmService
    // keeps this before-image so a failed save cannot publish half of an action to live sessions.
    public MutableState CaptureMutableState() => new(X, Z, Yaw, LastActivity, lastMove,
        InteriorId, TransportMounted, VehicleType, VehicleSpeed, Fuel, VehicleHealth,
        Emote, EmoteAtUnixMs, PingX, PingZ, PingAtUnixMs, Offers.Select(offer => new TradeOffer
        {
            FromId = offer.FromId, FromName = offer.FromName, GiveItem = offer.GiveItem,
            GiveCount = offer.GiveCount, WantItem = offer.WantItem, WantCount = offer.WantCount,
            ExpiresAtUnixMs = offer.ExpiresAtUnixMs
        }).ToArray());

    public void RestoreMutableState(MutableState state)
    {
        X = state.X; Z = state.Z; Yaw = state.Yaw; LastActivity = state.LastActivity;
        lastMove = state.LastMove; InteriorId = state.InteriorId;
        TransportMounted = state.TransportMounted; VehicleType = state.VehicleType;
        VehicleSpeed = state.VehicleSpeed; Fuel = state.Fuel; VehicleHealth = state.VehicleHealth;
        Emote = state.Emote; EmoteAtUnixMs = state.EmoteAtUnixMs;
        PingX = state.PingX; PingZ = state.PingZ; PingAtUnixMs = state.PingAtUnixMs;
        Offers.Clear(); Offers.AddRange(state.Offers);
    }

    public PlayerSession(string name, long timestamp)
    {
        Name = name;
        LastActivity = lastMove = timestamp;
    }

    public double Move(MoveRequest request, TimeProvider clock, long timestamp)
    {
        var seconds = Math.Clamp(clock.GetElapsedTime(lastMove, timestamp).TotalSeconds, 0, MaxMoveSeconds);
        lastMove = timestamp;
        LastActivity = timestamp;
        double x = request.x, z = request.z;
        var magnitude = Math.Sqrt(x * x + z * z);
        if (magnitude == 0) return 0;
        var divisor = Math.Max(1, magnitude);
        var speedFactor = TransportMounted && Fuel > 0 ? Math.Max(1f, VehicleSpeed) : 1f;
        var step = Speed * speedFactor * seconds;
        var beforeX = X;
        var beforeZ = Z;
        var room = InteriorCatalog.Find(InteriorId);
        if (room is null)
        {
            WorldCollision.WalkAroundPond(X, Z, (float)(x / divisor * step),
                (float)(z / divisor * step), out var nextX, out var nextZ);
            X = Math.Clamp(nextX, MinX, MaxX);
            Z = Math.Clamp(nextZ, MinZ, MaxZ);
        }
        else
        {
            // Inside, the walls are the bounds: a room has no way out except its door command.
            X = (float)Math.Clamp(X + x / divisor * step, room.BaseX - room.HalfWidth, room.BaseX + room.HalfWidth);
            Z = (float)Math.Clamp(Z + z / divisor * step, room.BaseZ - room.HalfDepth, room.BaseZ + room.HalfDepth);
        }
        Yaw = (float)((Math.Atan2(x, z) * 180 / Math.PI + 360) % 360);
        var dx = X - beforeX;
        var dz = Z - beforeZ;
        return Math.Sqrt(dx * dx + dz * dz);
    }

    // A collapsed player wakes at the homestead with enough food to try again.
    public void Respawn()
    {
        InteriorId = null;
        X = GameWorld.Spawn.X;
        Z = GameWorld.Spawn.Z;
        TransportMounted = false;
    }

    // Entering a room always dismounts: a car does not fit through a cottage door.
    public void Enter(InteriorDef room)
    {
        InteriorId = room.Id;
        X = room.SpawnX;
        Z = room.SpawnZ;
        TransportMounted = false;
    }

    public void LeaveInterior(InteriorDef room)
    {
        InteriorId = null;
        X = room.ExitX;
        Z = room.ExitZ;
    }

    public void SyncVehicle(string? type, bool mounted, float fuel, float health)
    {
        VehicleType = type;
        TransportMounted = mounted && !string.IsNullOrEmpty(type);
        Fuel = Math.Clamp(fuel, 0, 100);
        VehicleHealth = Math.Clamp(health, 0, 100);
        VehicleSpeed = GameWorld.Vehicle(type)?.Speed ?? 1f;
    }

    public CommandOutcome? FindCommand(Guid id) => commands.GetValueOrDefault(id);

    public void Remember(Guid id, CommandOutcome outcome)
    {
        if (commands.Count == CommandCapacity) commands.Remove(commandOrder.Dequeue());
        commands.Add(id, outcome);
        commandOrder.Enqueue(id);
    }
}
