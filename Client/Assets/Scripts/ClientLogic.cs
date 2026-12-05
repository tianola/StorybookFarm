using System;
using System.Collections.Generic;
using StorybookFarm.Protocol;
using UnityEngine;

namespace StorybookFarm.Client
{
    public static class FarmRules
    {
        public const float PlotRadius = 2.6f;
        public const float MarketRadius = 3f;
        public const int SeedCost = 3;
        public const int ProduceValue = 8;
        // Mirrors the server's FarmRules.PoorSoil. Below it, a bare bed is worth feeding before
        // sowing again, so the one context action offers composting instead of planting.
        public const int PoorSoil = 40;
        public static readonly Vector2 Market = new Vector2(6, -3);

        public static PlotSnapshot SelectPlot(FarmSnapshot farm, Vector2 position)
        {
            PlotSnapshot best = null;
            float distance = PlotRadius * PlotRadius;
            if (farm?.plots == null) return null;
            foreach (var plot in farm.plots)
            {
                float candidate = (new Vector2(plot.x, plot.z) - position).sqrMagnitude;
                if (candidate > distance) continue;
                if (candidate == distance && best != null && plot.id > best.id) continue;
                best = plot; distance = candidate;
            }
            return best;
        }

        public static string ContextAction(FarmSnapshot farm, Vector2 position, bool connected)
        {
            if (!connected) return null;
            var plot = SelectPlot(farm, position);
            if (plot == null) return null;
            switch (plot.stage)
            {
                // Tired ground comes first: a bed this thin pays so little that feeding it a
                // crate is the better move, and the prompt is where the player learns that.
                case "empty":
                    if (plot.richness < PoorSoil && farm.harvest > 0) return "tend";
                    return farm.seeds > 0 ? "plant" : null;
                case "planted": return "water";
                case "ready": return "harvest";
                default: return null;
            }
        }

        public static bool NearMarket(Vector2 position) => (position - Market).sqrMagnitude <= MarketRadius * MarketRadius;

        public static bool CanAct(FarmSnapshot farm, Vector2 position, bool connected, string action, int plotId)
        {
            if (!connected || farm == null) return false;
            if (action == "sell") return NearMarket(position) && farm.harvest > 0;
            if (action == "buySeeds") return NearMarket(position) && farm.coins >= SeedCost;
            var plot = SelectPlot(farm, position);
            return plot != null && plot.id == plotId && action != null && ContextAction(farm, position, true) == action;
        }
    }

    // Anchored to monotonic realtime, not the device's changeable wall clock.
    public sealed class ServerClock
    {
        private double offsetMs;
        public void Observe(long unixMs, double sent, double received)
        {
            offsetMs = unixMs - (sent + received) * 500.0;
        }
        public long UnixMs(double now) => (long)Math.Round(now * 1000.0 + offsetMs);
        public int SecondsRemaining(PlotSnapshot plot, double now)
        {
            if (plot == null || plot.stage != "watered") return 0;
            return (int)Math.Max(0, Math.Ceiling((plot.readyAtUnixMs - UnixMs(now)) / 1000.0));
        }
    }

    public sealed class RemotePlayer
    {
        private const float InterpolationRate = 12f;
        private Vector2 target;
        private float targetYaw;
        public Vector2 Position { get; private set; }
        public float Yaw { get; private set; }
        public string Name { get; private set; }
        public RemotePlayer(PlayerSnapshot player)
        {
            Position = new Vector2(player.x, player.z); Yaw = player.yaw; Update(player);
        }
        public void Update(PlayerSnapshot player)
        {
            target = new Vector2(player.x, player.z); targetYaw = player.yaw; Name = player.name;
        }
        public void Tick(float dt)
        {
            float blend = 1f - Mathf.Exp(-InterpolationRate * dt);
            Position = Vector2.Lerp(Position, target, blend);
            Yaw = Mathf.LerpAngle(Yaw, targetYaw, blend);
        }
    }

    // The authored valley, taken once at join. Snapshots after that carry state only, and this
    // puts the labels, dialogue and rooms back before anything else reads them, so every view
    // keeps working on a complete snapshot and knows nothing about the arrangement.
    public sealed class WorldCatalogStore
    {
        private readonly Dictionary<int, NodeSnapshot> nodes = new Dictionary<int, NodeSnapshot>();
        private readonly Dictionary<int, WildlifeSnapshot> animals = new Dictionary<int, WildlifeSnapshot>();
        private readonly Dictionary<int, EnemySnapshot> beasts = new Dictionary<int, EnemySnapshot>();
        private readonly Dictionary<string, NpcSnapshot> villagers = new Dictionary<string, NpcSnapshot>();
        private InteriorSnapshot[] roomOrder;
        public bool Ready { get; private set; }

        public void Take(WorldCatalog catalog)
        {
            Clear();
            if (catalog == null) return;
            if (catalog.nodes != null) foreach (var node in catalog.nodes) nodes[node.id] = node;
            if (catalog.wildlife != null) foreach (var animal in catalog.wildlife) animals[animal.id] = animal;
            if (catalog.enemies != null) foreach (var beast in catalog.enemies) beasts[beast.id] = beast;
            if (catalog.npcs != null)
                foreach (var npc in catalog.npcs) if (!string.IsNullOrEmpty(npc.id)) villagers[npc.id] = npc;
            roomOrder = catalog.interiors;
            Ready = nodes.Count > 0 || animals.Count > 0 || beasts.Count > 0 || villagers.Count > 0 ||
                (roomOrder != null && roomOrder.Length > 0);
        }

        public void Clear()
        {
            nodes.Clear(); animals.Clear(); beasts.Clear(); villagers.Clear();
            roomOrder = null; Ready = false;
        }

        // A trimmed entry is recognised by the one field the server always sends in full and
        // always clears when it trims: a node's kind, an animal's kind, a villager's name.
        public void Fill(FarmSnapshot farm)
        {
            if (farm == null || !Ready) return;
            if (farm.nodes != null)
                foreach (var node in farm.nodes)
                {
                    if (!string.IsNullOrEmpty(node.kind)) continue;
                    NodeSnapshot def;
                    if (!nodes.TryGetValue(node.id, out def)) continue;
                    node.kind = def.kind; node.label = def.label; node.x = def.x; node.z = def.z;
                }
            if (farm.wildlife != null)
                foreach (var animal in farm.wildlife)
                {
                    if (!string.IsNullOrEmpty(animal.kind)) continue;
                    WildlifeSnapshot def;
                    if (!animals.TryGetValue(animal.id, out def)) continue;
                    animal.kind = def.kind; animal.name = def.name; animal.gift = def.gift;
                }
            if (farm.enemies != null)
                foreach (var enemy in farm.enemies)
                {
                    if (!string.IsNullOrEmpty(enemy.kind)) continue;
                    EnemySnapshot def;
                    if (!beasts.TryGetValue(enemy.id, out def)) continue;
                    enemy.kind = def.kind; enemy.name = def.name;
                }
            if (farm.npcs != null)
                foreach (var npc in farm.npcs)
                {
                    if (!string.IsNullOrEmpty(npc.name) || string.IsNullOrEmpty(npc.id)) continue;
                    NpcSnapshot def;
                    if (!villagers.TryGetValue(npc.id, out def)) continue;
                    npc.name = def.name; npc.role = def.role; npc.place = def.place;
                    npc.greeting = def.greeting; npc.interiorId = def.interiorId;
                }
            if (farm.interiors == null && farm.interiorStates != null && roomOrder != null)
            {
                var filled = new InteriorSnapshot[roomOrder.Length];
                for (var i = 0; i < roomOrder.Length; i++)
                {
                    var def = roomOrder[i];
                    // The door state is the server's, never recomputed here: geometry comes from
                    // the catalogue and `open` comes from this snapshot.
                    filled[i] = Room(def, Open(farm.interiorStates, def.id, def.open));
                }
                farm.interiors = filled;
            }
        }

        private static bool Open(InteriorStateSnapshot[] states, string id, bool fallback)
        {
            foreach (var state in states) if (state.id == id) return state.open;
            return fallback;
        }

        // A copy per snapshot, because `open` is state and the catalogue entry must stay the
        // authored one for the next snapshot to build on.
        private static InteriorSnapshot Room(InteriorSnapshot def, bool open)
        {
            return new InteriorSnapshot
            {
                id = def.id, name = def.name, kind = def.kind, doorLabel = def.doorLabel,
                doorX = def.doorX, doorZ = def.doorZ, doorRadius = def.doorRadius,
                baseX = def.baseX, baseZ = def.baseZ, halfWidth = def.halfWidth, halfDepth = def.halfDepth,
                spawnX = def.spawnX, spawnZ = def.spawnZ, openHour = def.openHour, closeHour = def.closeHour,
                hours = def.hours, fixtures = def.fixtures, open = open
            };
        }
    }

    public sealed class SnapshotStore
    {
        private readonly HashSet<string> present = new HashSet<string>();
        private readonly List<string> removed = new List<string>();
        public WorldCatalogStore Catalog { get; } = new WorldCatalogStore();
        public FarmSnapshot Current { get; private set; }
        public PlayerSnapshot LocalPlayer { get; private set; }
        public Dictionary<string, RemotePlayer> Remotes { get; } = new Dictionary<string, RemotePlayer>();
        public bool Apply(FarmSnapshot snapshot, string localId)
        {
            if (snapshot == null || snapshot.players == null || snapshot.plots == null) return false;
            // Before anything reads it: a state-only snapshot becomes a complete one again.
            Catalog.Fill(snapshot);
            if (Current != null && (snapshot.revision < Current.revision ||
                (snapshot.revision == Current.revision && snapshot.serverUnixMs < Current.serverUnixMs))) return false;
            Current = snapshot; LocalPlayer = null; present.Clear(); removed.Clear();
            foreach (var player in snapshot.players)
            {
                if (player.id == localId) { LocalPlayer = player; continue; }
                if (string.IsNullOrEmpty(player.id)) continue;
                present.Add(player.id);
                if (Remotes.TryGetValue(player.id, out var remote)) remote.Update(player);
                else Remotes.Add(player.id, new RemotePlayer(player));
            }
            foreach (var pair in Remotes) if (!present.Contains(pair.Key)) removed.Add(pair.Key);
            foreach (var id in removed) Remotes.Remove(id);
            return true;
        }
        // A join can meet a world that moved backwards while this client was away: a restarted
        // server on a fresh save (revision 0) or on the one-generation backup a corrupt save
        // recovers from. The gate above drops out-of-order replies inside one session; it must
        // not lock the client out of a world that was legitimately rewound, which is what a join
        // boundary is for. The caller rebases with Reset() once, before applying the join's farm.
        public bool NeedsRebase(long revision) => Current != null && revision < Current.revision;

        public void Reset()
        {
            Current = null; LocalPlayer = null; Remotes.Clear(); present.Clear(); removed.Clear();
        }
    }

    public static class PlayerMotion
    {
        public const float Speed = 3.5f;
        public const float MaxServerStep = 0.25f;
        // Match the authoritative server bounds so prediction never fights the server at the edge.
        public const float MinX = -WorldBounds.Half, MaxX = WorldBounds.Half,
            MinZ = -WorldBounds.Half, MaxZ = WorldBounds.Half;
        private const float ReconciliationRate = 9f;
        public static Vector2 Predict(Vector2 position, Vector2 input, float dt, bool enabled)
        {
            if (!enabled) return position;
            position += Vector2.ClampMagnitude(input, 1) * (Speed * Mathf.Max(0, dt));
            return new Vector2(Mathf.Clamp(position.x, MinX, MaxX), Mathf.Clamp(position.y, MinZ, MaxZ));
        }
        public static Vector2 Reconcile(Vector2 position, Vector2 authority, float dt) =>
            Vector2.Lerp(position, authority, 1f - Mathf.Exp(-ReconciliationRate * Mathf.Max(0, dt)));
    }

    // The follow camera damps toward its wanted pose, which alone turns a hard stop into a snap:
    // the gap built up at car speed (~3 m at 14.7 m/s) is closed in proportion to the gap, so the
    // first frames after braking move faster than the player ever did. This ceiling is the missing
    // rule — the camera may carry the player's own speed plus a fixed lag-closing speed, nothing
    // more — so the same overshoot that looks fine behind a walk cannot teleport behind a car.
    public static class CameraFollow
    {
        // Comfortably under the probe's walking bound (9 m/s), so catching up after a stop reads as
        // a settle instead of a jump; small lag still closes within a frame or two.
        public const float CatchUpSpeed = 7f;

        public static float MaxStep(float playerSpeed, float dt) =>
            (Mathf.Max(0f, playerSpeed) + CatchUpSpeed) * Mathf.Max(0f, dt);

        public static Vector3 Step(Vector3 current, Vector3 wanted, float rate, float playerSpeed, float dt)
        {
            dt = Mathf.Max(0f, dt);
            var next = Vector3.Lerp(current, wanted, 1f - Mathf.Exp(-rate * dt));
            var delta = next - current;
            var limit = MaxStep(playerSpeed, dt);
            return delta.magnitude > limit ? current + delta.normalized * limit : next;
        }
    }

    public static class ClientWire
    {
        public static string MoveJson(Vector2 axes)
        {
            axes = Vector2.ClampMagnitude(axes, 1);
            return JsonUtility.ToJson(new MoveRequest { x = axes.x, z = axes.y });
        }
        public static FarmAction CreateAction(string action, int plotId) =>
            new FarmAction { commandId = Guid.NewGuid().ToString(), action = action, plotId = plotId };
    }

    // Pointer ownership is independent of UI focus; a second finger cannot steal the stick.
    public sealed class PointerStick
    {
        private int? owner;
        public Vector2 Axes { get; private set; }
        public bool Begin(int id)
        {
            if (owner.HasValue) return false;
            owner = id; return true;
        }
        public void Drag(int id, Vector2 normalizedOffset)
        {
            if (owner == id) Axes = Vector2.ClampMagnitude(normalizedOffset, 1);
        }
        public void End(int id) { if (owner == id) Reset(); }
        public void Reset() { owner = null; Axes = Vector2.zero; }
    }
}
