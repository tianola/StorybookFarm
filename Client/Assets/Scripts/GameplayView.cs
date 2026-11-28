using System.Collections.Generic;
using StorybookFarm.Protocol;
using UnityEngine;

namespace StorybookFarm.Client
{
    // Renders everything the server says is interactable: gathering nodes, wilderness enemies,
    // town fixtures and the vehicle the local player is riding. Scenery stays in OpenWorldView;
    // this layer only owns state that changes during play.
    public sealed class GameplayView
    {
        private readonly FarmShapes s;
        private readonly StorybookPalette p;
        private readonly Transform root;
        private readonly Dictionary<int, NodeView> nodes = new Dictionary<int, NodeView>();
        private readonly Dictionary<int, EnemyView> enemies = new Dictionary<int, EnemyView>();
        private readonly Dictionary<string, NpcView> npcs = new Dictionary<string, NpcView>();
        private readonly Dictionary<string, Transform> pois = new Dictionary<string, Transform>();
        private readonly Dictionary<string, GameObject> doors = new Dictionary<string, GameObject>();
        private readonly InteriorView interior;
        private string interiorRoom;
        private Transform vehicle;
        private string vehicleType;
        private float time;

        public GameplayView(FarmShapes shapes, StorybookPalette palette, Transform parent)
        {
            s = shapes; p = palette;
            root = new GameObject("Gameplay markers").transform;
            root.SetParent(parent, false);
            interior = new InteriorView(shapes, palette, parent);
            // The market stall already exists in FarmWorld; the other fixtures are new markers.
            foreach (var poi in WorldPoints.All)
                if (poi.id != "market") pois[poi.id] = Poi(poi);
        }

        public void Apply(FarmSnapshot farm, PlayerSnapshot local)
        {
            var room = local == null ? string.Empty : local.interiorId ?? string.Empty;
            var inside = !string.IsNullOrEmpty(room);
            SetIndoor(inside, room, farm);
            if (farm?.nodes != null)
                foreach (var node in farm.nodes)
                {
                    if (!nodes.TryGetValue(node.id, out var view))
                    {
                        view = new NodeView(s, p, root, node);
                        nodes.Add(node.id, view);
                    }
                    view.SetReady(node.ready);
                }
            if (farm?.enemies != null)
                foreach (var enemy in farm.enemies)
                {
                    if (!enemies.TryGetValue(enemy.id, out var view))
                    {
                        view = new EnemyView(s, p, root, enemy);
                        enemies.Add(enemy.id, view);
                    }
                    view.Apply(enemy);
                }
            if (farm?.npcs != null)
                foreach (var npc in farm.npcs)
                {
                    if (!npcs.TryGetValue(npc.id, out var view))
                    {
                        view = new NpcView(s, p, root, npc);
                        npcs.Add(npc.id, view);
                    }
                    // A villager belongs to exactly one place: their room or the open world.
                    var present = inside
                        ? npc.interiorId == room
                        : string.IsNullOrEmpty(npc.interiorId);
                    view.SetPresent(present);
                    QuestSnapshot quest = null;
                    if (local?.quests != null)
                        foreach (var entry in local.quests)
                            if (entry.id == npc.questId) { quest = entry; break; }
                    var prerequisiteMet = string.IsNullOrEmpty(npc.prerequisiteId);
                    if (!prerequisiteMet && local?.quests != null)
                        foreach (var entry in local.quests)
                            if (entry.id == npc.prerequisiteId && entry.status == "completed")
                            {
                                prerequisiteMet = true; break;
                            }
                    view.Apply(npc, quest, prerequisiteMet);
                }
        }

        // Hiding the open world is deliberate: a room is a different space, and the client only
        // instantiates the one the local player is standing in.
        private void SetIndoor(bool inside, string room, FarmSnapshot farm)
        {
            foreach (var view in nodes.Values) view.gameObject.SetActive(!inside);
            foreach (var view in enemies.Values) view.SetHidden(inside);
            foreach (var poi in pois.Values) poi.gameObject.SetActive(!inside);
            if (interiorRoom != room)
            {
                interiorRoom = room;
                if (inside && farm?.interiors != null)
                {
                    foreach (var def in farm.interiors)
                        if (def.id == room) { interior.Show(def); break; }
                }
                else interior.Hide();
            }
            else if (inside)
            {
                if (farm?.interiors != null)
                    foreach (var def in farm.interiors)
                        if (def.id == room) { interior.Show(def); break; }
            }
            Doors(farm, inside);
        }

        private void Doors(FarmSnapshot farm, bool inside)
        {
            if (farm?.interiors == null) return;
            foreach (var def in farm.interiors)
            {
                if (!doors.TryGetValue(def.id, out var door))
                {
                    door = BuildDoor(def);
                    doors.Add(def.id, door);
                }
                door.SetActive(!inside);
            }
        }

        private GameObject BuildDoor(InteriorSnapshot def)
        {
            var holder = new GameObject("Door " + def.id).transform;
            holder.SetParent(root, false);
            holder.position = new Vector3(def.doorX, 0, def.doorZ);
            var accent = def.open ? p.Gold : p.Rock;
            s.Box("Door frame", new Vector3(0, 1.1f, 0), new Vector3(1.5f, 2.2f, .2f), p.Wood, holder);
            s.Box("Door panel", new Vector3(0, 1f, .14f), new Vector3(1.2f, 1.95f, .12f), def.open ? p.Leaf : p.Dark, holder);
            s.Ball("Door handle", new Vector3(.42f, .95f, .22f), Vector3.one * .1f, p.Gold, holder);
            s.Diamond("Door marker", new Vector3(0, 2.6f, 0), Vector3.one * .38f, accent, holder);
            return holder.gameObject;
        }

        public void Tick(float dt, Vector2 player, bool mounted, string type)
        {
            time += dt;
            foreach (var view in nodes.Values) view.Tick(time);
            foreach (var view in enemies.Values) view.Tick(dt);
            foreach (var view in npcs.Values) view.Tick(time);
            SetVehicle(mounted, type, player);
        }

        private void SetVehicle(bool mounted, string type, Vector2 at)
        {
            if (!mounted || string.IsNullOrEmpty(type))
            {
                if (vehicle != null) vehicle.gameObject.SetActive(false);
                return;
            }
            if (vehicle == null || vehicleType != type)
            {
                if (vehicle != null) Object.Destroy(vehicle.gameObject);
                vehicleType = type;
                vehicle = BuildVehicle(type);
            }
            vehicle.gameObject.SetActive(true);
            vehicle.position = new Vector3(at.x, .06f, at.y);
        }

        private Transform BuildVehicle(string type)
        {
            var holder = new GameObject("Vehicle " + type).transform;
            holder.SetParent(root, false);
            var body = type == "bicycle" ? new Vector3(.5f, .3f, 1.5f)
                : type == "scooter" ? new Vector3(.7f, .5f, 1.6f)
                : type == "truck" ? new Vector3(1.9f, .9f, 3.2f)
                : new Vector3(1.7f, .8f, 3f);
            var material = type == "bicycle" ? p.Flower : type == "scooter" ? p.Water : p.Roof;
            s.Box("Vehicle body", Vector3.up * (body.y * .5f + .25f), body, material, holder);
            if (type != "bicycle")
                s.Box("Cabin", new Vector3(0, body.y + .45f, -.1f),
                    new Vector3(body.x * .8f, .55f, body.z * .45f), p.Water, holder);
            for (int side = -1; side <= 1; side += 2)
                for (int end = -1; end <= 1; end += 2)
                    s.Cylinder("Wheel", new Vector3(side * body.x * .52f, .28f, end * body.z * .3f),
                        new Vector3(.5f, .16f, .5f), p.Dark, holder);
            return holder;
        }

        private Transform Poi(PoiInfo poi)
        {
            var holder = new GameObject("POI " + poi.id).transform;
            holder.SetParent(root, false);
            holder.position = new Vector3(poi.x, 0, poi.z);
            var accent = p.Gold;
            switch (poi.id)
            {
                case "bed":
                    s.Box("Bed frame", new Vector3(0, .3f, 0), new Vector3(2f, .4f, 2.6f), p.Wood, holder);
                    s.Box("Mattress", new Vector3(0, .58f, 0), new Vector3(1.7f, .25f, 2.2f), p.White, holder);
                    s.Ball("Pillow", new Vector3(0, .75f, -.7f), new Vector3(.8f, .3f, .5f), p.Ivory, holder);
                    accent = p.White;
                    break;
                case "well":
                    // The authored village well (OpenWorldView) is the landmark; this POI only
                    // owns the floating reference marker so the two never duplicate geometry.
                    accent = p.Water;
                    break;
                case "workbench":
                    s.Box("Bench top", new Vector3(0, .95f, 0), new Vector3(2.4f, .18f, 1.2f), p.Wood, holder);
                    for (int side = -1; side <= 1; side += 2)
                        s.Box("Bench leg", new Vector3(side * .95f, .5f, 0), new Vector3(.18f, 1f, 1f), p.Wood, holder);
                    s.Ball("Vice", new Vector3(.7f, 1.1f, 0), new Vector3(.4f, .3f, .4f), p.Rock, holder);
                    accent = p.Wood;
                    break;
                case "forge":
                    s.Box("Anvil base", new Vector3(0, .45f, 0), new Vector3(1.2f, .9f, .9f), p.Rock, holder);
                    s.Box("Anvil top", new Vector3(0, 1f, 0), new Vector3(1.8f, .3f, .7f), p.Dark, holder);
                    s.Ball("Forge coals", new Vector3(1.6f, .5f, 0), new Vector3(.9f, .5f, .9f), p.Flower, holder);
                    accent = p.Flower;
                    break;
                case "office":
                    s.Box("Office tower", new Vector3(0, 3.2f, 0), new Vector3(2.6f, 6.4f, 2.6f), p.Ivory, holder);
                    for (int floor = 0; floor < 3; floor++)
                        s.Box("Office glass", new Vector3(0, 1.4f + floor * 1.8f, -1.31f),
                            new Vector3(2f, .8f, .06f), p.Water, holder);
                    accent = p.Water;
                    break;
                case "gas":
                    s.Box("Pump", new Vector3(0, .9f, 0), new Vector3(.9f, 1.8f, .7f), p.Ivory, holder);
                    s.Box("Pump glass", new Vector3(0, 1.2f, -.37f), new Vector3(.6f, .6f, .06f), p.Water, holder);
                    s.Beam("Hose", new Vector3(.5f, 1.2f, 0), new Vector3(.9f, .5f, 0), .1f, p.Dark, holder);
                    accent = p.Water;
                    break;
                case "dealer":
                    s.Box("Dealer plinth", new Vector3(0, .25f, 0), new Vector3(2.8f, .5f, 2.8f), p.Roof, holder);
                    s.Beam("Flag pole", new Vector3(-1.2f, .4f, 0), new Vector3(-1.2f, 3.4f, 0), .12f, p.Rock, holder);
                    s.Box("Flag", new Vector3(-.6f, 3.1f, 0), new Vector3(1.2f, .7f, .06f), p.Flower, holder);
                    accent = p.Flower;
                    break;
                case "police":
                    s.Box("Police sign", new Vector3(0, 1.5f, 0), new Vector3(1.8f, .8f, .16f), p.Water, holder);
                    s.Beam("Sign post", new Vector3(0, 0, 0), new Vector3(0, 1.2f, 0), .16f, p.Rock, holder);
                    accent = p.Water;
                    break;
                default:
                    s.Box("Marker", new Vector3(0, .3f, 0), new Vector3(1.4f, .6f, 1.4f), p.Gold, holder);
                    break;
            }
            // A floating marker makes the fixture readable from the diorama camera.
            s.Diamond("Marker spark", new Vector3(0, 2.6f, 0), new Vector3(.5f, .8f, .5f), accent, holder);
            return holder;
        }

        public void Dispose()
        {
            if (vehicle != null) Object.Destroy(vehicle.gameObject);
            foreach (var view in nodes.Values) Object.Destroy(view.gameObject);
            foreach (var view in enemies.Values) Object.Destroy(view.gameObject);
            foreach (var view in npcs.Values) Object.Destroy(view.gameObject);
            foreach (var poi in pois.Values) Object.Destroy(poi.gameObject);
            foreach (var door in doors.Values) Object.Destroy(door);
            interior.Dispose();
            Object.Destroy(root.gameObject);
        }

        private sealed class NodeView
        {
            private readonly GameObject root;
            private readonly Transform glow;
            private readonly float phase;

            public GameObject gameObject => root;

            public NodeView(FarmShapes s, StorybookPalette p, Transform parent, NodeSnapshot node)
            {
                root = new GameObject("Node " + node.id + " " + node.kind);
                var at = root.transform;
                at.SetParent(parent, false);
                at.position = new Vector3(node.x, 0, node.z);
                phase = node.id * 1.7f;
                switch (node.kind)
                {
                    case "tree":
                        s.Cylinder("Trunk", new Vector3(0, .8f, 0), new Vector3(.5f, 1.6f, .5f), p.Bark, at);
                        s.Facet("Canopy", new Vector3(0, 2.1f, 0), new Vector3(2.2f, 1.8f, 2.2f), p.Leaf, at, false, 1);
                        s.Facet("Canopy top", new Vector3(.2f, 2.9f, -.2f), new Vector3(1.4f, 1.2f, 1.4f), p.LeafLight, at, false, 0);
                        break;
                    case "rock":
                    case "ore":
                        s.Box("Boulder", new Vector3(0, .55f, 0), new Vector3(1.9f, 1.1f, 1.6f), p.Rock, at);
                        s.Box("Boulder small", new Vector3(.8f, .3f, .5f), new Vector3(.9f, .6f, .8f), p.Rock, at);
                        if (node.kind == "ore")
                            for (int i = 0; i < 4; i++)
                                s.Diamond("Ore vein", new Vector3(-.5f + i * .35f, .95f, .1f), Vector3.one * .22f, p.Gold, at);
                        break;
                    case "crystal":
                        s.Diamond("Crystal A", new Vector3(0, .9f, 0), new Vector3(.7f, 1.8f, .7f), p.Water, at);
                        s.Diamond("Crystal B", new Vector3(.45f, .55f, .2f), new Vector3(.45f, 1.1f, .45f), p.Water, at);
                        s.Diamond("Crystal C", new Vector3(-.4f, .4f, -.25f), new Vector3(.4f, .8f, .4f), p.Water, at);
                        break;
                    case "fish":
                        s.Cylinder("Water", new Vector3(0, .03f, 0), new Vector3(2.4f, .05f, 2.4f), p.Water, at);
                        for (int i = 0; i < 3; i++)
                            s.Beam("Reed", new Vector3(-.9f + i * .5f, 0, .8f), new Vector3(-.9f + i * .5f, 1.2f, .8f),
                                .07f, p.LeafDeep, at);
                        break;
                    case "berry":
                        s.Ball("Bush", new Vector3(0, .7f, 0), new Vector3(1.5f, 1.2f, 1.5f), p.LeafDeep, at);
                        for (int i = 0; i < 6; i++)
                            s.Diamond("Berry", new Vector3(Mathf.Cos(i) * .5f, .9f + (i % 2) * .25f, Mathf.Sin(i) * .5f),
                                Vector3.one * .18f, p.Flower, at);
                        break;
                    case "mushroom":
                        for (int i = 0; i < 3; i++)
                        {
                            var offset = new Vector3((i - 1) * .5f, 0, (i % 2) * .4f);
                            s.Cylinder("Stem", offset + Vector3.up * .25f, new Vector3(.16f, .5f, .16f), p.Ivory, at);
                            s.Cone("Cap", offset + Vector3.up * .6f, new Vector3(.6f, .35f, .6f), p.Flower, at);
                        }
                        break;
                    default:
                        for (int i = 0; i < 4; i++)
                            s.Cone("Flax", new Vector3((i - 1.5f) * .3f, .3f, 0), new Vector3(.16f, .7f, .16f), p.LeafLight, at);
                        break;
                }
                glow = s.Diamond("Ready spark", new Vector3(0, 1.9f, 0), Vector3.one * .38f, p.Gold, at);
            }

            public void SetReady(bool ready) => glow.gameObject.SetActive(ready);

            public void Tick(float time) =>
                glow.localPosition = new Vector3(0, 1.9f + Mathf.Sin(time * 2f + phase) * .12f, 0);

            public void Dispose() { }
        }

        // Villagers are readable from the diorama camera by silhouette and by their floating quest
        // marker: gold = available, water = in progress, flower = ready to hand in, rock = done.
        private sealed class NpcView
        {
            private readonly GameObject root;
            private readonly Transform available, active, ready, done;
            // The figure is posed separately from the root so the quest marker stays upright
            // above a sleeping villager instead of swinging down beside them.
            private readonly Transform figure, bedroll, leftEye, rightEye;
            private readonly float phase;
            private bool asleep;

            public GameObject gameObject => root;
            public void SetPresent(bool present)
            {
                if (root.activeSelf != present) root.SetActive(present);
            }

            public NpcView(FarmShapes s, StorybookPalette p, Transform parent, NpcSnapshot npc)
            {
                root = new GameObject("NPC " + npc.id);
                var at = root.transform;
                at.SetParent(parent, false);
                at.position = new Vector3(npc.x, 0, npc.z);
                phase = npc.id.Length * 1.3f;
                var clothes = npc.role == "Herbalist" ? p.Moss
                    : npc.role == "Hunter" ? p.Bark
                    : npc.role == "Smith" ? p.Dark
                    : npc.role == "Mayor" ? p.Denim
                    : p.Hat;
                figure = new GameObject("Figure").transform;
                figure.SetParent(at, false);
                var f = figure;
                s.Cylinder("Stubby leg L", new Vector3(-.17f, .34f, 0), new Vector3(.24f, .68f, .28f), p.Dark, f);
                s.Cylinder("Stubby leg R", new Vector3(.17f, .34f, 0), new Vector3(.24f, .68f, .28f), p.Dark, f);
                s.Ball("Chubby body", new Vector3(0, .98f, 0), new Vector3(.72f, .68f, .58f), clothes, f);
                s.Ball("Round head", new Vector3(0, 1.56f, 0), new Vector3(.64f, .6f, .58f), p.Skin, f);
                s.Cone("Beanie", new Vector3(0, 1.92f, 0), new Vector3(.82f, .36f, .82f), clothes, f);
                leftEye = s.Ball("Left eye", new Vector3(-.13f, 1.62f, -.27f), Vector3.one * .09f, p.Dark, f);
                rightEye = s.Ball("Right eye", new Vector3(.13f, 1.62f, -.27f), Vector3.one * .09f, p.Dark, f);
                // A bedroll and blanket so a villager asleep outdoors reads as camping, not fallen.
                bedroll = new GameObject("Bedroll").transform;
                bedroll.SetParent(at, false);
                s.Box("Mat", new Vector3(0, .06f, .95f), new Vector3(1.0f, .12f, 2.5f), p.Denim, bedroll);
                s.Box("Pillow", new Vector3(0, .2f, 1.9f), new Vector3(.7f, .18f, .42f), p.Ivory, bedroll);
                s.Box("Blanket", new Vector3(0, .6f, .45f), new Vector3(.8f, .12f, .95f), p.Hat, bedroll);
                available = s.Diamond("Quest available", new Vector3(0, 2.7f, 0), Vector3.one * .34f, p.Gold, at);
                active = s.Diamond("Quest active", new Vector3(0, 2.7f, 0), Vector3.one * .34f, p.Water, at);
                ready = s.Diamond("Quest ready", new Vector3(0, 2.7f, 0), Vector3.one * .4f, p.Flower, at);
                done = s.Diamond("Quest done", new Vector3(0, 2.7f, 0), Vector3.one * .28f, p.Rock, at);
                Apply(npc, null, true);
            }

            public void Apply(NpcSnapshot npc, QuestSnapshot quest, bool prerequisiteMet)
            {
                // The server's daily rhythm owns where villagers stand and how they are staged:
                // shifts move the villager between posts, and an asleep villager lies down.
                root.transform.position = new Vector3(npc.x, 0, npc.z);
                SetAsleep(npc.posture == "asleep");
                var hasQuest = npc.hasQuest && !string.IsNullOrEmpty(npc.questId);
                var completed = quest != null && quest.status == "completed";
                var inProgress = quest != null && quest.status == "active" && !quest.ready;
                var isReady = quest != null && quest.status == "active" && quest.ready;
                available.gameObject.SetActive(hasQuest && quest == null && prerequisiteMet);
                active.gameObject.SetActive(hasQuest && inProgress);
                ready.gameObject.SetActive(hasQuest && isReady);
                done.gameObject.SetActive(hasQuest && (completed || (quest == null && !prerequisiteMet)));
            }

            // Asleep: lie on the back along +Z with the head on the pillow, eyes shut, resting on
            // the bedroll. Rotating +90 about X maps the figure's up axis onto +Z and its face
            // (-Z) onto +Y, so the villager faces the sky.
            private void SetAsleep(bool value)
            {
                asleep = value;
                figure.localRotation = value ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity;
                figure.localPosition = value ? new Vector3(0, .42f, 0) : Vector3.zero;
                var eye = value ? new Vector3(.1f, .02f, .1f) : Vector3.one * .09f;
                leftEye.localScale = eye; rightEye.localScale = eye;
                bedroll.gameObject.SetActive(value);
            }

            public void Tick(float time)
            {
                var bob = Mathf.Sin(time * 2f + phase) * .08f;
                Bob(available, bob); Bob(active, bob); Bob(ready, bob); Bob(done, bob);
                // Slow breathing for sleepers, a faint idle sway for everyone else.
                figure.localScale = asleep
                    ? new Vector3(1f, 1f, 1f + Mathf.Sin(time * 1.1f + phase) * .025f)
                    : new Vector3(1f, 1f + Mathf.Sin(time * 2.4f + phase) * .015f, 1f);
            }

            private static void Bob(Transform marker, float bob)
            {
                if (!marker.gameObject.activeSelf) return;
                marker.localPosition = new Vector3(0, 2.7f + bob, 0);
            }
        }

        private sealed class EnemyView
        {
            private readonly GameObject root;
            private readonly Transform healthFill;
            private readonly float phase;
            // The server moves beasts (hunt, search, walk home); the view eases toward the latest
            // authoritative position and turns to face where it is going.
            private Vector3 position, target;
            private float yaw, gait;
            private string state = "idle";

            public GameObject gameObject => root;
            private bool alive;
            private bool hidden;

            public void SetHidden(bool value)
            {
                hidden = value;
                root.SetActive(alive && !hidden);
            }

            public EnemyView(FarmShapes s, StorybookPalette p, Transform parent, EnemySnapshot enemy)
            {
                root = new GameObject("Enemy " + enemy.id + " " + enemy.kind);
                var at = root.transform;
                at.SetParent(parent, false);
                at.position = new Vector3(enemy.x, 0, enemy.z);
                position = target = at.position;
                phase = enemy.id * 2.1f;
                switch (enemy.kind)
                {
                    case "wolf":
                        s.Box("Body", new Vector3(0, .55f, 0), new Vector3(.7f, .7f, 1.5f), p.Dark, at);
                        s.Ball("Head", new Vector3(0, .75f, .9f), Vector3.one * .55f, p.Dark, at);
                        s.Cone("Snout", new Vector3(0, .68f, 1.2f), new Vector3(.25f, .4f, .25f), p.Dark, at);
                        s.Beam("Tail", new Vector3(0, .7f, -.7f), new Vector3(0, .95f, -1.1f), .15f, p.Dark, at);
                        for (int i = 0; i < 2; i++)
                            s.Ball("Eye", new Vector3(-.16f + i * .32f, .9f, 1.15f), Vector3.one * .1f, p.Gold, at);
                        break;
                    case "golem":
                        s.Box("Chest", new Vector3(0, 1f, 0), new Vector3(1.4f, 1.6f, 1f), p.Rock, at);
                        s.Box("Head", new Vector3(0, 2f, 0), new Vector3(.8f, .7f, .8f), p.Rock, at);
                        s.Diamond("Crystal core", new Vector3(0, 1.2f, -.55f), new Vector3(.4f, .6f, .3f), p.Water, at);
                        for (int side = -1; side <= 1; side += 2)
                        {
                            s.Box("Arm", new Vector3(side * 1f, 1.1f, 0), new Vector3(.4f, 1.3f, .5f), p.Rock, at);
                            s.Box("Leg", new Vector3(side * .4f, .3f, 0), new Vector3(.45f, .7f, .5f), p.Rock, at);
                        }
                        break;
                    case "boar":
                        s.Box("Body", new Vector3(0, .7f, 0), new Vector3(.9f, .9f, 1.7f), p.Hair, at);
                        s.Ball("Head", new Vector3(0, .8f, 1f), Vector3.one * .6f, p.Hair, at);
                        for (int side = -1; side <= 1; side += 2)
                            s.Cone("Tusk", new Vector3(side * .2f, .7f, 1.3f), new Vector3(.12f, .35f, .12f), p.Ivory, at);
                        break;
                    case "warden":
                        s.Box("Robe", new Vector3(0, 1.4f, 0), new Vector3(2.2f, 2.8f, 1.4f), p.Dark, at);
                        s.Ball("Hood", new Vector3(0, 3.1f, 0), Vector3.one * 1.1f, p.Dark, at);
                        s.Diamond("Crown", new Vector3(0, 3.8f, 0), new Vector3(.7f, .7f, .7f), p.Gold, at);
                        for (int side = -1; side <= 1; side += 2)
                            s.Beam("Staff", new Vector3(side * 1.3f, .2f, 0), new Vector3(side * 1.3f, 3f, 0), .16f, p.Wood, at);
                        s.Ball("Ward", new Vector3(0, 1.8f, -.8f), Vector3.one * .9f, p.Water, at);
                        break;
                    default:
                        s.Box("Torso", new Vector3(0, .9f, 0), new Vector3(.9f, 1.4f, .6f), p.Hat, at);
                        s.Ball("Head", new Vector3(0, 1.9f, 0), Vector3.one * .6f, p.Skin, at);
                        s.Cylinder("Hat", new Vector3(0, 2.2f, 0), new Vector3(.9f, .1f, .9f), p.Hair, at);
                        break;
                }
                s.Box("Health back", new Vector3(0, enemy.boss ? 4.4f : 2.6f, 0),
                    new Vector3(enemy.boss ? 2.4f : 1.2f, .14f, .14f), p.Dark, at);
                healthFill = s.Box("Health fill", new Vector3(0, enemy.boss ? 4.4f : 2.6f, -.02f),
                    new Vector3(enemy.boss ? 2.4f : 1.2f, .14f, .14f), p.Flower, at);
            }

            public void Apply(EnemySnapshot enemy)
            {
                // A beast that just respawned appears at its post instead of sliding there.
                if (enemy.alive && !alive) position = new Vector3(enemy.x, 0, enemy.z);
                target = new Vector3(enemy.x, 0, enemy.z);
                state = string.IsNullOrEmpty(enemy.state) ? "idle" : enemy.state;
                alive = enemy.alive;
                root.SetActive(alive && !hidden);
                if (!enemy.alive) return;
                var fraction = enemy.maxHealth <= 0 ? 0 : Mathf.Clamp(enemy.health / (float)enemy.maxHealth, 0, 1);
                var width = (enemy.boss ? 2.4f : 1.2f) * fraction;
                var scale = healthFill.localScale;
                healthFill.localScale = new Vector3(width, scale.y, scale.z);
                healthFill.localPosition = new Vector3(-(enemy.boss ? 2.4f : 1.2f) * (1 - fraction) * .5f,
                    healthFill.localPosition.y, healthFill.localPosition.z);
            }

            public void Tick(float dt)
            {
                if (!root.activeSelf) return;
                var before = position;
                position = Vector3.Lerp(position, target, 1f - Mathf.Exp(-10f * Mathf.Max(0f, dt)));
                var step = position - before;
                var speed = dt > 0f ? step.magnitude / dt : 0f;
                if (step.sqrMagnitude > 1e-6f)
                    yaw = Mathf.LerpAngle(yaw, Mathf.Atan2(step.x, step.z) * Mathf.Rad2Deg,
                        1f - Mathf.Exp(-8f * dt));
                // Idle beasts breathe; moving ones bound, faster while hunting.
                gait += dt * (state == "chasing" ? 11f : 7f) * Mathf.Clamp01(speed / 1.5f);
                var bob = speed > .2f
                    ? Mathf.Abs(Mathf.Sin(gait)) * .12f
                    : Mathf.Sin(Time.time * 1.4f + phase) * .04f;
                root.transform.SetPositionAndRotation(position + Vector3.up * bob, Quaternion.Euler(0f, yaw, 0f));
            }

            public void Dispose() { }
        }
    }
}
