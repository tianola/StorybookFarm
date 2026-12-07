using System.Collections.Generic;
using StorybookFarm.Protocol;
using UnityEngine;

namespace StorybookFarm.Client
{
    // Everything the server says is interactable: gathering nodes, wilderness beasts, villagers,
    // town fixtures and the vehicle the local player is riding. Scenery stays in OpenWorldView;
    // this layer only owns what changes during play.
    //
    // Props and characters come from the Kenney kits through ModelLibrary. Every build keeps its
    // primitive version as the fallback, so a model that failed to import leaves a readable farm
    // rather than an invisible one.
    public sealed class GameplayView
    {
        private readonly ViewKit kit;
        private readonly Transform root;
        private readonly Dictionary<int, NodeView> nodes = new Dictionary<int, NodeView>();
        private readonly Dictionary<int, EnemyView> enemies = new Dictionary<int, EnemyView>();
        private readonly Dictionary<int, CritterView> critters = new Dictionary<int, CritterView>();
        private readonly Dictionary<string, NpcView> npcs = new Dictionary<string, NpcView>();
        private readonly Dictionary<string, Transform> pois = new Dictionary<string, Transform>();
        private readonly Dictionary<string, GameObject> doors = new Dictionary<string, GameObject>();
        private readonly List<Halo> placeHalos = new List<Halo>();
        private readonly InteriorView interior;
        private string interiorRoom;
        private Transform vehicle;
        private string vehicleType;
        private float time;

        private FarmShapes s => kit.Shapes;
        private StorybookPalette p => kit.Palette;

        public GameplayView(FarmShapes shapes, StorybookPalette palette, Transform parent,
            ModelLibrary models, MarkerKit markers)
        {
            kit = new ViewKit(shapes, palette, models, markers);
            root = new GameObject("Gameplay markers").transform;
            root.SetParent(parent, false);
            interior = new InteriorView(shapes, palette, parent, models, markers);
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
                        view = new NodeView(kit, root, node);
                        nodes.Add(node.id, view);
                    }
                    view.SetReady(node.ready);
                }
            if (farm?.wildlife != null)
                foreach (var animal in farm.wildlife)
                {
                    if (!critters.TryGetValue(animal.id, out var critter))
                    {
                        critter = new CritterView(kit, root, animal);
                        critters.Add(animal.id, critter);
                    }
                    critter.Apply(animal);
                }
            if (farm?.enemies != null)
                foreach (var enemy in farm.enemies)
                {
                    if (!enemies.TryGetValue(enemy.id, out var view))
                    {
                        view = new EnemyView(kit, root, enemy);
                        enemies.Add(enemy.id, view);
                    }
                    view.Apply(enemy);
                }
            if (farm?.npcs != null)
                foreach (var npc in farm.npcs)
                {
                    if (!npcs.TryGetValue(npc.id, out var view))
                    {
                        view = new NpcView(kit, root, npc);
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
            foreach (var view in critters.Values) view.SetHidden(inside);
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
            // The hillside cabin's own building (OpenWorldView) has a door, so a kit door panel
            // here would stand in front of it like a second one; the glow and lantern still mark it.
            var drawnByBuilding = def.id == HomeFocus.CabinId;
            if (!drawnByBuilding && kit.Models.Spawn("Town/wall-door", holder, Vector3.zero, 0f, 2.4f) == null)
            {
                s.Box("Door frame", new Vector3(0, 1.1f, 0), new Vector3(1.5f, 2.2f, .2f), p.Wood, holder);
                s.Box("Door panel", new Vector3(0, 1f, .14f), new Vector3(1.2f, 1.95f, .12f),
                    def.open ? p.Leaf : p.Dark, holder);
                s.Ball("Door handle", new Vector3(.42f, .95f, .22f), Vector3.one * .1f, p.Gold, holder);
            }
            // A lit doorway is the invitation: a lantern beside an open door, and a threshold glow
            // on the ground the player has to stand on to use it.
            if (def.open) kit.Models.Spawn("Town/lantern", holder, new Vector3(1.05f, 0f, -.2f), -20f, 1.6f);
            Place(holder, def.open ? Warm : Cool, 1.15f);
            return holder.gameObject;
        }

        public void Tick(float dt, Vector2 player, bool mounted, string type)
        {
            time += dt;
            foreach (var view in nodes.Values) view.Tick(time);
            foreach (var view in enemies.Values) view.Tick(dt);
            foreach (var view in critters.Values) view.Tick(dt, Time.time);
            foreach (var view in npcs.Values) view.Tick(dt, time);
            for (int i = 0; i < placeHalos.Count; i++) placeHalos[i].Tick(time, i * .7f);
            interior.Tick(dt);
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

        // The valley runs on carts, so every ride is a wooden one: a handcart for the light
        // vehicles and a tall waggon for the heavy ones, sized by what the server called it.
        private Transform BuildVehicle(string type)
        {
            var holder = new GameObject("Vehicle " + type).transform;
            holder.SetParent(root, false);
            var heavy = type == "truck" || type == "car";
            var height = type == "bicycle" ? 1.1f : type == "scooter" ? 1.3f : type == "truck" ? 2.2f : 1.9f;
            if (kit.Models.Spawn(heavy ? "Town/cart-high" : "Town/cart", holder, Vector3.zero, 0f, height) != null)
                return holder;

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
            var accent = Warm;
            var models = kit.Models;
            switch (poi.id)
            {
                case "bed":
                    if (models.Fit("Nature/bed", holder, Vector3.zero, 180f, new Vector3(1.9f, 1f, 2.6f)) == null)
                    {
                        s.Box("Bed frame", new Vector3(0, .3f, 0), new Vector3(2f, .4f, 2.6f), p.Wood, holder);
                        s.Box("Mattress", new Vector3(0, .58f, 0), new Vector3(1.7f, .25f, 2.2f), p.White, holder);
                        s.Ball("Pillow", new Vector3(0, .75f, -.7f), new Vector3(.8f, .3f, .5f), p.Ivory, holder);
                    }
                    accent = Linen;
                    break;
                case "well":
                    // The authored village well (OpenWorldView) is the landmark; this POI only
                    // owns the ground halo, so the two never duplicate geometry.
                    accent = Cool;
                    break;
                case "workbench":
                    if (models.Spawn("Survival/workbench", holder, Vector3.zero, 0f, 1.15f) == null)
                    {
                        s.Box("Bench top", new Vector3(0, .95f, 0), new Vector3(2.4f, .18f, 1.2f), p.Wood, holder);
                        for (int side = -1; side <= 1; side += 2)
                            s.Box("Bench leg", new Vector3(side * .95f, .5f, 0), new Vector3(.18f, 1f, 1f), p.Wood, holder);
                        s.Ball("Vice", new Vector3(.7f, 1.1f, 0), new Vector3(.4f, .3f, .4f), p.Rock, holder);
                    }
                    models.Spawn("Survival/tool-hammer", holder, new Vector3(.55f, 1.02f, .1f), 24f, .5f);
                    models.Fit("Survival/resource-planks", holder, new Vector3(-1.4f, 0f, .35f), 12f,
                        new Vector3(1f, .4f, 1.2f));
                    break;
                case "forge":
                    if (models.Spawn("Survival/workbench-anvil", holder, Vector3.zero, 0f, 1.2f) == null)
                    {
                        s.Box("Anvil base", new Vector3(0, .45f, 0), new Vector3(1.2f, .9f, .9f), p.Rock, holder);
                        s.Box("Anvil top", new Vector3(0, 1f, 0), new Vector3(1.8f, .3f, .7f), p.Dark, holder);
                    }
                    if (models.Fit("Survival/campfire-pit", holder, new Vector3(1.9f, 0f, .1f), 0f,
                            new Vector3(1.4f, .6f, 1.4f)) == null)
                        s.Ball("Forge coals", new Vector3(1.6f, .5f, 0), new Vector3(.9f, .5f, .9f), p.Flower, holder);
                    accent = Ember;
                    break;
                case "office":
                    s.Box("Office tower", new Vector3(0, 3.2f, 0), new Vector3(2.6f, 6.4f, 2.6f), p.Ivory, holder);
                    for (int floor = 0; floor < 3; floor++)
                        s.Box("Office glass", new Vector3(0, 1.4f + floor * 1.8f, -1.31f),
                            new Vector3(2f, .8f, .06f), p.Water, holder);
                    accent = Cool;
                    break;
                case "gas":
                    s.Box("Pump", new Vector3(0, .9f, 0), new Vector3(.9f, 1.8f, .7f), p.Ivory, holder);
                    s.Box("Pump glass", new Vector3(0, 1.2f, -.37f), new Vector3(.6f, .6f, .06f), p.Water, holder);
                    s.Beam("Hose", new Vector3(.5f, 1.2f, 0), new Vector3(.9f, .5f, 0), .1f, p.Dark, holder);
                    accent = Cool;
                    break;
                case "dealer":
                    if (models.Spawn("Town/stall-green", holder, Vector3.zero, 180f, 3.2f) == null)
                    {
                        s.Box("Dealer plinth", new Vector3(0, .25f, 0), new Vector3(2.8f, .5f, 2.8f), p.Roof, holder);
                        s.Box("Flag", new Vector3(-.6f, 3.1f, 0), new Vector3(1.2f, .7f, .06f), p.Flower, holder);
                    }
                    models.Spawn("Town/wheel", holder, new Vector3(-1.5f, 0f, -.9f), 8f, .9f);
                    models.Spawn("Town/wheel", holder, new Vector3(1.45f, 0f, -1.1f), -14f, .9f);
                    accent = Ember;
                    break;
                case "police":
                    if (models.Spawn("Nature/sign", holder, Vector3.zero, 180f, 1.9f) == null)
                    {
                        s.Box("Police sign", new Vector3(0, 1.5f, 0), new Vector3(1.8f, .8f, .16f), p.Water, holder);
                        s.Beam("Sign post", new Vector3(0, 0, 0), new Vector3(0, 1.2f, 0), .16f, p.Rock, holder);
                    }
                    accent = Cool;
                    break;
                default:
                    if (models.Spawn("Nature/sign", holder, Vector3.zero, 180f, 1.7f) == null)
                        s.Box("Marker", new Vector3(0, .3f, 0), new Vector3(1.4f, .6f, 1.4f), p.Gold, holder);
                    break;
            }
            // The halo lies where the player has to stand, which is the thing the old floating
            // shard never told them.
            Place(holder, accent, 1.5f);
            return holder;
        }

        // A standing glow on a fixed place: visible from the moment it is built and pulsed by Tick.
        private void Place(Transform holder, Color color, float radius)
        {
            var halo = kit.Markers.Halo(holder, color, radius);
            halo.Visible = true;
            placeHalos.Add(halo);
        }

        // Interaction accents, in the art direction's apricot, terracotta and dusty blue family.
        internal static readonly Color Warm = new Color(1f, .74f, .36f, .85f);
        internal static readonly Color Cool = new Color(.56f, .80f, .88f, .80f);
        internal static readonly Color Ember = new Color(1f, .52f, .33f, .85f);
        internal static readonly Color Linen = new Color(1f, .97f, .90f, .70f);
        internal static readonly Color Ready = new Color(1f, .62f, .55f, .90f);

        public void Dispose()
        {
            if (vehicle != null) Object.Destroy(vehicle.gameObject);
            foreach (var view in nodes.Values) Object.Destroy(view.gameObject);
            foreach (var view in enemies.Values) Object.Destroy(view.gameObject);
            foreach (var view in critters.Values) Object.Destroy(view.gameObject);
            foreach (var view in npcs.Values) Object.Destroy(view.gameObject);
            foreach (var poi in pois.Values) Object.Destroy(poi.gameObject);
            foreach (var door in doors.Values) Object.Destroy(door);
            interior.Dispose();
            Object.Destroy(root.gameObject);
        }

        private sealed class NodeView
        {
            private readonly GameObject root;
            private readonly Halo halo;
            private readonly float phase;

            public GameObject gameObject => root;

            public NodeView(ViewKit kit, Transform parent, NodeSnapshot node)
            {
                var s = kit.Shapes; var p = kit.Palette; var models = kit.Models;
                root = new GameObject("Node " + node.id + " " + node.kind);
                var at = root.transform;
                at.SetParent(parent, false);
                at.position = new Vector3(node.x, 0, node.z);
                phase = node.id * 1.7f;
                // A deterministic variant and spin per node id: a stand of trees reads as a wood
                // rather than as one tree stamped twenty times.
                var variant = (node.id * 7 + 3) % 4;
                var yaw = (node.id * 47) % 360;
                switch (node.kind)
                {
                    case "tree":
                    {
                        var tree = variant == 0 ? "Nature/tree_oak" : variant == 1 ? "Nature/tree_default"
                            : variant == 2 ? "Nature/tree_detailed" : "Nature/tree_fat";
                        if (models.Spawn(tree, at, Vector3.zero, yaw, 5.2f + variant * .4f) == null)
                        {
                            s.Cylinder("Trunk", new Vector3(0, .8f, 0), new Vector3(.5f, 1.6f, .5f), p.Bark, at);
                            s.Facet("Canopy", new Vector3(0, 2.1f, 0), new Vector3(2.2f, 1.8f, 2.2f), p.Leaf, at, false, 1);
                            s.Facet("Canopy top", new Vector3(.2f, 2.9f, -.2f), new Vector3(1.4f, 1.2f, 1.4f), p.LeafLight, at, false, 0);
                        }
                        models.Fit("Nature/grass", at, new Vector3(.9f, 0f, .5f), yaw * 2f,
                            new Vector3(.6f, .4f, .6f));
                        break;
                    }
                    case "rock":
                    case "ore":
                    {
                        var boulder = variant % 2 == 0 ? "Nature/rock_largeA" : "Nature/rock_largeC";
                        if (models.Fit(boulder, at, Vector3.zero, yaw, new Vector3(2.8f, 1.6f, 2.8f)) == null)
                        {
                            s.Box("Boulder", new Vector3(0, .55f, 0), new Vector3(1.9f, 1.1f, 1.6f), p.Rock, at);
                            s.Box("Boulder small", new Vector3(.8f, .3f, .5f), new Vector3(.9f, .6f, .8f), p.Rock, at);
                        }
                        models.Fit("Nature/rock_smallB", at, new Vector3(1.05f, 0f, .45f), yaw + 40f,
                            new Vector3(.9f, .55f, .9f));
                        // Ore is the vein the pick goes into: gold facets bedded into the stone, so
                        // the node still reads as mineable at a glance.
                        if (node.kind == "ore")
                            for (int i = 0; i < 4; i++)
                                s.Diamond("Ore vein", new Vector3(-.5f + i * .35f, .72f + (i % 2) * .16f, -.46f),
                                    Vector3.one * .22f, p.Gold, at);
                        break;
                    }
                    case "crystal":
                        // The crystal shard is the one prop the kits have no answer for, and its
                        // flat facets already sit in the storybook family.
                        s.Crystal("Crystal A", new Vector3(0, .9f, 0), new Vector3(.7f, 1.8f, .7f), p.Water, at);
                        s.Crystal("Crystal B", new Vector3(.45f, .55f, .2f), new Vector3(.45f, 1.1f, .45f), p.Water, at);
                        s.Crystal("Crystal C", new Vector3(-.4f, .4f, -.25f), new Vector3(.4f, .8f, .4f), p.Water, at);
                        models.Fit("Nature/rock_smallA", at, new Vector3(.2f, 0f, -.5f), yaw,
                            new Vector3(.8f, .5f, .8f));
                        break;
                    case "fish":
                        s.Cylinder("Water", new Vector3(0, .03f, 0), new Vector3(2.4f, .05f, 2.4f), p.WaterBody, at);
                        if (models.Fit("Nature/lily_large", at, new Vector3(.5f, .06f, -.3f), yaw,
                                new Vector3(.9f, .2f, .9f)) == null)
                            for (int i = 0; i < 3; i++)
                                s.Beam("Reed", new Vector3(-.9f + i * .5f, 0, .8f), new Vector3(-.9f + i * .5f, 1.2f, .8f),
                                    .07f, p.LeafDeep, at);
                        models.Fit("Nature/lily_small", at, new Vector3(-.6f, .06f, .4f), yaw + 90f,
                            new Vector3(.6f, .15f, .6f));
                        models.Fit("Nature/grass_leafs", at, new Vector3(-1f, 0f, -.9f), yaw,
                            new Vector3(.7f, .5f, .7f));
                        break;
                    case "berry":
                        if (models.Fit("Nature/plant_bushLarge", at, Vector3.zero, yaw,
                                new Vector3(1.9f, 1.4f, 1.9f)) == null)
                            s.Ball("Bush", new Vector3(0, .7f, 0), new Vector3(1.5f, 1.2f, 1.5f), p.LeafDeep, at);
                        for (int i = 0; i < 5; i++)
                        {
                            var angle = i * Mathf.PI * 2f / 5f + variant;
                            var spot = new Vector3(Mathf.Cos(angle) * .45f, .62f + (i % 2) * .2f, Mathf.Sin(angle) * .45f);
                            if (models.Spawn("Food/strawberry", at, spot, angle * Mathf.Rad2Deg, .16f) == null)
                                s.Diamond("Berry", spot, Vector3.one * .18f, p.Flower, at);
                        }
                        break;
                    case "mushroom":
                        if (models.Fit("Nature/mushroom_redGroup", at, Vector3.zero, yaw,
                                new Vector3(1f, .6f, 1f)) == null)
                            for (int i = 0; i < 3; i++)
                            {
                                var offset = new Vector3((i - 1) * .5f, 0, (i % 2) * .4f);
                                s.Cylinder("Stem", offset + Vector3.up * .25f, new Vector3(.16f, .5f, .16f), p.Ivory, at);
                                s.Cone("Cap", offset + Vector3.up * .6f, new Vector3(.6f, .35f, .6f), p.Flower, at);
                            }
                        models.Fit("Nature/mushroom_tanGroup", at, new Vector3(.7f, 0f, .45f), yaw + 120f,
                            new Vector3(.8f, .45f, .8f));
                        break;
                    default:
                        if (models.Fit("Nature/crops_wheatStageB", at, Vector3.zero, yaw,
                                new Vector3(1.6f, 1.1f, 1.6f)) == null)
                            for (int i = 0; i < 4; i++)
                                s.Cone("Flax", new Vector3((i - 1.5f) * .3f, .3f, 0), new Vector3(.16f, .7f, .16f), p.LeafLight, at);
                        break;
                }
                halo = kit.Markers.Halo(at, node.kind == "crystal" || node.kind == "fish" ? Cool : Warm, 1.35f);
            }

            public void SetReady(bool ready) => halo.Visible = ready;

            public void Tick(float time) => halo.Tick(time, phase);
        }

        // Villagers are rigged Kenney characters: they idle, lie down to sleep, and carry their
        // quest state as a ground halo plus the genre's own "!" and "?" glyph.
        private sealed class NpcView
        {
            private readonly GameObject root;
            private readonly CharacterRig rig;
            private readonly Transform figure;
            private readonly Transform bedroll;
            private readonly Halo halo;
            private readonly Glyph available, ready;
            private readonly float phase;
            private bool asleep;
            private Vector3 last;

            public GameObject gameObject => root;
            public void SetPresent(bool present)
            {
                if (root.activeSelf != present) root.SetActive(present);
            }

            public NpcView(ViewKit kit, Transform parent, NpcSnapshot npc)
            {
                var s = kit.Shapes; var p = kit.Palette; var models = kit.Models;
                root = new GameObject("NPC " + npc.id);
                var at = root.transform;
                at.SetParent(parent, false);
                at.position = new Vector3(npc.x, 0, npc.z);
                last = at.position;
                phase = npc.id.Length * 1.3f;
                rig = CharacterRig.Create(models, Character(npc), at, Vector3.zero, 1.5f);
                if (rig != null && rig.Ready) figure = rig.Root;
                else
                {
                    // The chubby storybook silhouette the valley shipped with, kept as the
                    // fallback so a failed import never leaves an empty villager.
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
                    s.Ball("Left eye", new Vector3(-.13f, 1.62f, -.27f), Vector3.one * .09f, p.Dark, f);
                    s.Ball("Right eye", new Vector3(.13f, 1.62f, -.27f), Vector3.one * .09f, p.Dark, f);
                }
                Tool(models, npc.role, figure);
                // A bedroll so a villager asleep outdoors reads as camping, not as fallen.
                bedroll = new GameObject("Bedroll").transform;
                bedroll.SetParent(at, false);
                // Long enough for the sleeper to lie on and wide enough to still read around
                // them: at half this size the mat disappeared under the villager and they were
                // back to sleeping on bare grass.
                if (models.Fit("Survival/bedroll", bedroll, Vector3.zero, 0f, new Vector3(.95f, .5f, 2.3f)) == null)
                {
                    s.Box("Mat", new Vector3(0, .06f, .95f), new Vector3(1.0f, .12f, 2.5f), p.Denim, bedroll);
                    s.Box("Pillow", new Vector3(0, .2f, 1.9f), new Vector3(.7f, .18f, .42f), p.Ivory, bedroll);
                }
                bedroll.gameObject.SetActive(false);
                halo = kit.Markers.Halo(at, Warm, 1.1f);
                available = kit.Markers.Glyph(at, "!", new Color(1f, .82f, .38f), 2.15f);
                ready = kit.Markers.Glyph(at, "?", new Color(1f, .64f, .52f), 2.15f);
                Apply(npc, null, true);
            }

            // Villagers differ by role first and by name second, so the smith is always the smith
            // and two farmhands are still two different people.
            private static string Character(NpcSnapshot npc)
            {
                switch (npc.role)
                {
                    // KayKit's Mage: hood, potion flask and a satchel of books baked into the
                    // mesh, which is the herbalist's whole job description without one extra
                    // prop. ModelLibrary falls back to the Kenney villager if it ever fails to
                    // import, so the role never goes silently unstaffed.
                    case "Herbalist": return "KayKit/Mage";
                    case "Hunter": return "Characters/character-raider";
                    case "Smith": return "Characters/character-worker";
                    case "Mayor": return "Characters/character-male-g";
                }
                var roster = new[]
                {
                    "Characters/character-female-a", "Characters/character-male-b",
                    "Characters/character-female-e", "Characters/character-male-d",
                    "Characters/character-female-c", "Characters/character-male-e",
                };
                var hash = 0;
                foreach (var c in npc.id ?? string.Empty) hash = hash * 31 + c;
                return roster[Mathf.Abs(hash) % roster.Length];
            }

            // What a villager is holding is how the player tells a hunter from a herbalist across
            // the square, before either of them says anything.
            private static void Tool(ModelLibrary models, string role, Transform figure)
            {
                switch (role)
                {
                    case "Smith": models.Spawn("Survival/tool-hammer", figure, new Vector3(.34f, .62f, .16f), 0f, .46f); break;
                    case "Hunter": models.Spawn("Characters/weapon-bow", figure, new Vector3(-.36f, .78f, .05f), 0f, .78f); break;
                    // The Mage's own flask and books stand in for a herbalist's pot. The Kenney
                    // fallback figure still needs one, so this only runs when the figure actually
                    // is the chubby fallback - the pot would otherwise float beside KayKit's own
                    // held props with nothing to hold it.
                    case "Herbalist" when figure.Find("Round head") != null:
                        models.Spawn("Nature/pot_small", figure, new Vector3(.3f, .66f, .2f), 0f, .3f); break;
                    case "Mayor": models.Spawn("Food/bread", figure, new Vector3(.3f, .7f, .18f), 0f, .22f); break;
                }
            }

            public void Apply(NpcSnapshot npc, QuestSnapshot quest, bool prerequisiteMet)
            {
                // The server's daily rhythm owns where villagers stand and how they are staged:
                // shifts move the villager between posts, and an asleep villager lies down.
                root.transform.position = new Vector3(npc.x, 0, npc.z);
                SetAsleep(npc.posture == "asleep");
                var hasQuest = npc.hasQuest && !string.IsNullOrEmpty(npc.questId);
                var offering = hasQuest && quest == null && prerequisiteMet;
                var handIn = hasQuest && quest != null && quest.status == "active" && quest.ready;
                // In-progress and finished quests live in the journal. Keeping them off the
                // villager's head is what stops the square reading as a field of markers.
                available.Visible = offering && !asleep;
                ready.Visible = handIn && !asleep;
                halo.Visible = (offering || handIn) && !asleep;
                halo.SetColor(handIn ? Ready : Warm);
            }

            // Asleep plays the rig's lie-down clip and holds its last frame on the bedroll, so the
            // pose is authored rather than a standing body rotated flat.
            private void SetAsleep(bool value)
            {
                if (asleep == value) return;
                asleep = value;
                bedroll.gameObject.SetActive(value);
                if (rig != null && rig.Ready) { rig.SetSleeping(value); return; }
                figure.localRotation = value ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity;
                figure.localPosition = value ? new Vector3(0, .42f, 0) : Vector3.zero;
            }

            public void Tick(float dt, float time)
            {
                halo.Tick(time, phase);
                available.Tick(time, phase);
                ready.Tick(time, phase);
                var now = root.transform.position;
                var step = now - last;
                last = now;
                if (rig == null || !rig.Ready)
                {
                    figure.localScale = asleep
                        ? new Vector3(1f, 1f, 1f + Mathf.Sin(time * 1.1f + phase) * .025f)
                        : new Vector3(1f, 1f + Mathf.Sin(time * 2.4f + phase) * .015f, 1f);
                    return;
                }
                rig.Tick(dt);
                // Villagers are moved by snapshots rather than by a controller, so the walk cycle
                // is driven by how far they actually travelled, and they face where they went.
                rig.Locomote(dt > .0001f ? Mathf.Clamp01(step.magnitude / dt / 3.2f) : 0f);
                if (!asleep && step.sqrMagnitude > .000004f)
                    root.transform.rotation = Quaternion.Slerp(root.transform.rotation,
                        Quaternion.LookRotation(new Vector3(step.x, 0f, step.z).normalized, Vector3.up),
                        1f - Mathf.Exp(-8f * dt));
            }
        }

        // An animal that is not a threat. It is drawn from the snapshot and nothing else: the
        // server owns where it is, and the view only eases between the positions it is handed,
        // turns the body to face the way it went, and lies the creature down at night.
        private sealed class CritterView
        {
            private readonly GameObject root;
            private readonly Transform body;
            private readonly float phase;
            private readonly float bob;
            private Vector3 target;
            private Vector3 last;
            private bool hidden;
            private bool resting;

            public GameObject gameObject => root;

            public CritterView(ViewKit kit, Transform parent, WildlifeSnapshot animal)
            {
                var s = kit.Shapes; var p = kit.Palette; var models = kit.Models;
                root = new GameObject("Wildlife " + animal.id + " " + animal.kind);
                var at = root.transform;
                at.SetParent(parent, false);
                at.position = new Vector3(animal.x, 0, animal.z);
                target = last = at.position;
                phase = animal.id * 1.7f;
                var holder = new GameObject("Body").transform;
                holder.SetParent(at, false);
                body = holder;
                switch (animal.kind)
                {
                    case "hen":
                    case "duck":
                        bob = .05f;
                        if (models.Spawn("Animals/animal-chick", body, Vector3.zero, 180f, .5f) == null)
                        {
                            s.Ball("Body", new Vector3(0, .22f, 0), new Vector3(.34f, .3f, .4f), p.Ivory, body);
                            s.Ball("Head", new Vector3(0, .42f, .14f), Vector3.one * .18f, p.Ivory, body);
                            s.Cone("Beak", new Vector3(0, .42f, .26f), new Vector3(.07f, .1f, .07f), p.Flower, body);
                        }
                        break;
                    case "bunny":
                        bob = .09f;
                        if (models.Spawn("Animals/animal-bunny", body, Vector3.zero, 180f, .5f) == null)
                        {
                            s.Ball("Body", new Vector3(0, .2f, 0), new Vector3(.3f, .28f, .4f), p.Ivory, body);
                            s.Box("Ear", new Vector3(.06f, .45f, .08f), new Vector3(.06f, .24f, .05f), p.Ivory, body);
                            s.Box("Ear 2", new Vector3(-.06f, .45f, .08f), new Vector3(.06f, .24f, .05f), p.Ivory, body);
                        }
                        break;
                    case "deer":
                        bob = .04f;
                        if (models.Spawn("Animals/animal-deer", body, Vector3.zero, 180f, 1.1f) == null)
                        {
                            s.Box("Body", new Vector3(0, .8f, 0), new Vector3(.5f, .6f, 1.2f), p.Hair, body);
                            s.Ball("Head", new Vector3(0, 1.25f, .6f), Vector3.one * .34f, p.Hair, body);
                            s.Box("Leg", new Vector3(.18f, .35f, .4f), new Vector3(.1f, .7f, .1f), p.Hair, body);
                            s.Box("Leg 2", new Vector3(-.18f, .35f, -.4f), new Vector3(.1f, .7f, .1f), p.Hair, body);
                        }
                        break;
                    case "fox":
                        bob = .06f;
                        if (models.Spawn("Animals/animal-fox", body, Vector3.zero, 180f, .7f) == null)
                        {
                            s.Box("Body", new Vector3(0, .35f, 0), new Vector3(.32f, .34f, .8f), p.Flower, body);
                            s.Ball("Head", new Vector3(0, .5f, .42f), Vector3.one * .26f, p.Flower, body);
                            s.Cone("Tail", new Vector3(0, .4f, -.52f), new Vector3(.2f, .4f, .2f), p.Ivory, body);
                        }
                        break;
                    case "goat":
                        bob = .04f;
                        if (models.Spawn("Animals/animal-pig", body, Vector3.zero, 180f, .9f) == null)
                        {
                            s.Box("Body", new Vector3(0, .6f, 0), new Vector3(.46f, .5f, .9f), p.Ivory, body);
                            s.Ball("Head", new Vector3(0, .9f, .48f), Vector3.one * .3f, p.Ivory, body);
                        }
                        break;
                    case "crab":
                        bob = .02f;
                        if (models.Spawn("Animals/animal-crab", body, Vector3.zero, 180f, .6f) == null)
                            s.Ball("Shell", new Vector3(0, .16f, 0), new Vector3(.4f, .2f, .34f), p.Flower, body);
                        break;
                    case "crow":
                        bob = .12f;
                        if (models.Spawn("Animals/animal-parrot", body, Vector3.zero, 180f, .5f) == null)
                        {
                            s.Ball("Body", new Vector3(0, .9f, 0), new Vector3(.24f, .22f, .34f), p.Dark, body);
                            s.Ball("Head", new Vector3(0, 1.06f, .14f), Vector3.one * .15f, p.Dark, body);
                        }
                        break;
                    default:
                        // Bees and anything a content pack adds: a small drifting cluster.
                        bob = .22f;
                        if (models.Spawn("Animals/animal-bee", body, new Vector3(0, .9f, 0), 0f, .4f) == null)
                        {
                            s.Ball("Swarm", new Vector3(0, .9f, 0), Vector3.one * .28f, p.Hat, body);
                            s.Ball("Swarm 2", new Vector3(.22f, 1.1f, .1f), Vector3.one * .18f, p.Hat, body);
                        }
                        break;
                }
            }

            public void SetHidden(bool value)
            {
                hidden = value;
                root.SetActive(!hidden);
            }

            public void Apply(WildlifeSnapshot animal)
            {
                target = new Vector3(animal.x, 0, animal.z);
                resting = animal.posture == "resting";
                // A snapshot that moves the animal a long way is a respawn or a rejoin, not a walk.
                if ((target - root.transform.position).sqrMagnitude > 400f) root.transform.position = target;
            }

            public void Tick(float dt, float time)
            {
                var at = root.transform;
                var position = at.position;
                at.position = Vector3.Lerp(position, target, 1f - Mathf.Exp(-6f * dt));
                var step = at.position - last;
                last = at.position;
                // Resting animals settle; moving ones bob along at their own gait and look where
                // they are going, which is what makes a herd read as alive rather than as props.
                var height = resting ? 0f : Mathf.Abs(Mathf.Sin(time * 3.4f + phase)) * bob;
                body.localPosition = new Vector3(0f, height, 0f);
                body.localRotation = resting
                    ? Quaternion.Euler(72f, 0f, 0f)
                    : Quaternion.identity;
                if (!resting && step.sqrMagnitude > .000004f)
                    at.rotation = Quaternion.Slerp(at.rotation,
                        Quaternion.LookRotation(new Vector3(step.x, 0f, step.z).normalized, Vector3.up),
                        1f - Mathf.Exp(-6f * dt));
            }
        }

        private sealed class EnemyView
        {
            private readonly GameObject root;
            private readonly Transform healthFill;
            private readonly GameObject intentMarker;
            private readonly Transform statusAnchor;
            private readonly Halo attackWarning;
            // A volley lands on one spot and a charge sweeps a lane, so each draws its own shape.
            // The radii match CombatRules.VolleyStyle and CombatRules.ChargeStyle on the server.
            private readonly Halo spotWarning;
            private readonly Halo[] laneWarning = new Halo[LaneMarks];
            private const int LaneMarks = 5;
            // Hit-stop: when a player's blow lands the beast holds its pose for the same two
            // frames the server delays its movement by (CombatRules.HitStopMs).
            private long lastHitAt;
            private float holdUntil;
            private readonly CharacterRig rig;
            private Vector3 targetPosition;
            private readonly float phase;
            private readonly float barWidth;
            private Vector3 last;

            public GameObject gameObject => root;
            private bool alive;
            private bool hidden;

            // The Kenney animals all share one orange atlas, so a kind that needs its own coat
            // multiplies the texture by a tint through a property block, which leaves the shared
            // material alone and leaks nothing into the scene.
            private static void Tint(Transform model, Color tint)
            {
                if (model == null) return;
                var block = new MaterialPropertyBlock();
                foreach (var drawn in model.GetComponentsInChildren<Renderer>())
                {
                    drawn.GetPropertyBlock(block);
                    block.SetColor("_BaseColor", tint);
                    drawn.SetPropertyBlock(block);
                }
            }

            public void SetHidden(bool value)
            {
                hidden = value;
                root.SetActive(alive && !hidden);
            }

            // Four boxy legs: x/z are the stance offsets, width the leg thickness, top the leg height.
            private static void BoxLegs(FarmShapes s, Transform at, float h, float stanceX, float stanceZ,
                float top, float width, Material material)
            {
                foreach (var sx in new[] { -1f, 1f })
                    foreach (var sz in new[] { -1f, 1f })
                        s.Box("Leg", new Vector3(sx * stanceX * h, top * .5f * h, sz * stanceZ * 1.35f * h),
                            new Vector3(width, top, width) * h, material, at);
            }

            public EnemyView(ViewKit kit, Transform parent, EnemySnapshot enemy)
            {
                var s = kit.Shapes; var p = kit.Palette; var models = kit.Models;
                root = new GameObject("Enemy " + enemy.id + " " + enemy.kind);
                var at = root.transform;
                at.SetParent(parent, false);
                at.position = new Vector3(enemy.x, 0, enemy.z);
                targetPosition = last = at.position;
                last = at.position;
                phase = enemy.id * 2.1f;
                // The bar hangs just over each beast's own silhouette instead of at one height for
                // a wolf and a four-metre warden alike.
                float bar;
                switch (enemy.kind)
                {
                    case "wolf":
                        if (models.Spawn("Animals/animal-dog", at, Vector3.zero, 0f, 1.1f) == null)
                        {
                            s.Box("Body", new Vector3(0, .55f, 0), new Vector3(.7f, .7f, 1.5f), p.Dark, at);
                            s.Ball("Head", new Vector3(0, .75f, .9f), Vector3.one * .55f, p.Dark, at);
                            s.Cone("Snout", new Vector3(0, .68f, 1.2f), new Vector3(.25f, .4f, .25f), p.Dark, at);
                        }
                        bar = 1.6f;
                        break;
                    case "golem":
                        if (models.Spawn("Nature/statue_block", at, Vector3.zero, 0f, 2.6f) == null)
                        {
                            s.Box("Chest", new Vector3(0, 1f, 0), new Vector3(1.4f, 1.6f, 1f), p.Rock, at);
                            s.Box("Head", new Vector3(0, 2f, 0), new Vector3(.8f, .7f, .8f), p.Rock, at);
                        }
                        // The lit core is what says this boulder is awake and hostile.
                        s.Crystal("Crystal core", new Vector3(0, 1.35f, -.62f), new Vector3(.42f, .7f, .32f), p.Water, at);
                        bar = 3.1f;
                        break;
                    case "boar":
                        if (models.Spawn("Animals/animal-hog", at, Vector3.zero, 0f, 1.2f) == null)
                        {
                            s.Box("Body", new Vector3(0, .7f, 0), new Vector3(.9f, .9f, 1.7f), p.Hair, at);
                            s.Ball("Head", new Vector3(0, .8f, 1f), Vector3.one * .6f, p.Hair, at);
                        }
                        bar = 1.7f;
                        break;
                    case "ram":
                    {
                        // A woolly, wide-shouldered block with a dark face and two heavy horns that
                        // curl down and forward: it reads as "this one charges" from every side.
                        var h = enemy.boss ? 2.6f : 1.5f;
                        BoxLegs(s, at, h, .24f, .26f, .52f, .26f, p.Dark);
                        s.Box("Wool body", new Vector3(0, .5f * h, 0), new Vector3(.62f, .5f, .9f) * h, p.Ivory, at);
                        s.Box("Wool shoulders", new Vector3(0, .6f * h, .28f * h), new Vector3(.7f, .5f, .4f) * h, p.Ivory, at);
                        s.Box("Face", new Vector3(0, .58f * h, .62f * h), new Vector3(.3f, .32f, .34f) * h, p.Dark, at);
                        s.Box("Muzzle", new Vector3(0, .5f * h, .8f * h), new Vector3(.2f, .16f, .14f) * h, p.Hair, at);
                        foreach (var side in new[] { -1f, 1f })
                        {
                            s.Box("Horn base", new Vector3(side * .26f * h, .74f * h, .56f * h), new Vector3(.14f, .14f, .22f) * h, p.Ivory, at);
                            s.Box("Horn curl", new Vector3(side * .36f * h, .66f * h, .54f * h), new Vector3(.14f, .3f, .14f) * h, p.Ivory, at);
                            s.Box("Horn tip", new Vector3(side * .34f * h, .5f * h, .66f * h), new Vector3(.12f, .12f, .24f) * h, p.Gold, at);
                        }
                        bar = 1.25f * h;
                        break;
                    }
                    case "stag":
                    {
                        // Tall and lean on long legs with a branching rack of antlers and a pale
                        // rump: the one beast in the valley whose outline is mostly vertical.
                        var h = enemy.boss ? 3.4f : 2.2f;
                        BoxLegs(s, at, h, .13f, .2f, .5f, .09f, p.Bark);
                        s.Box("Body", new Vector3(0, .6f * h, 0), new Vector3(.3f, .3f, .8f) * h, p.Timber, at);
                        s.Box("Rump", new Vector3(0, .62f * h, -.4f * h), new Vector3(.24f, .24f, .06f) * h, p.Ivory, at);
                        s.Box("Neck", new Vector3(0, .8f * h, .34f * h), new Vector3(.16f, .38f, .16f) * h, p.Timber, at);
                        s.Box("Head", new Vector3(0, .98f * h, .44f * h), new Vector3(.18f, .16f, .3f) * h, p.Timber, at);
                        s.Box("Nose", new Vector3(0, .96f * h, .62f * h), new Vector3(.1f, .1f, .08f) * h, p.Dark, at);
                        foreach (var side in new[] { -1f, 1f })
                        {
                            s.Box("Antler beam", new Vector3(side * .1f * h, 1.14f * h, .38f * h), new Vector3(.05f, .3f, .05f) * h, p.Ivory, at);
                            s.Box("Antler fork", new Vector3(side * .17f * h, 1.3f * h, .38f * h), new Vector3(.05f, .24f, .05f) * h, p.Ivory, at);
                            s.Box("Antler tine", new Vector3(side * .15f * h, 1.18f * h, .5f * h), new Vector3(.05f, .05f, .2f) * h, p.Ivory, at);
                            s.Box("Antler tip", new Vector3(side * .24f * h, 1.42f * h, .38f * h), new Vector3(.05f, .2f, .05f) * h, p.Ivory, at);
                        }
                        bar = 1.62f * h;
                        break;
                    }
                    case "matriarch":
                    {
                        // The biggest hog: a dark slab of a body, a raised shoulder hump with a ridge
                        // of spines, a pink snout and two ivory tusks jutting forward.
                        var h = enemy.boss ? 3.3f : 2f;
                        BoxLegs(s, at, h, .3f, .3f, .3f, .22f, p.Dark);
                        s.Box("Body", new Vector3(0, .5f * h, -.04f * h), new Vector3(.78f, .5f, 1.05f) * h, p.Bark, at);
                        s.Box("Hump", new Vector3(0, .8f * h, .2f * h), new Vector3(.62f, .26f, .5f) * h, p.Bark, at);
                        s.Box("Head", new Vector3(0, .5f * h, .66f * h), new Vector3(.46f, .4f, .38f) * h, p.Bark, at);
                        s.Box("Snout", new Vector3(0, .42f * h, .88f * h), new Vector3(.3f, .2f, .14f) * h, p.Skin, at);
                        for (var spine = 0; spine < 5; spine++)
                            s.Box("Spine", new Vector3(0, (.98f - Mathf.Abs(spine - 2) * .03f) * h, (.42f - spine * .17f) * h),
                                new Vector3(.09f, .2f, .09f) * h, p.Dark, at);
                        foreach (var side in new[] { -1f, 1f })
                        {
                            s.Box("Tusk", new Vector3(side * .2f * h, .38f * h, .9f * h), new Vector3(.08f, .08f, .32f) * h, p.Ivory, at);
                            s.Box("Tusk tip", new Vector3(side * .2f * h, .46f * h, 1.06f * h), new Vector3(.07f, .14f, .08f) * h, p.Ivory, at);
                        }
                        bar = 1.2f * h;
                        break;
                    }
                    case "frostmane":
                    {
                        // A big wolf in dark slate blue with a ruff of white around the neck and
                        // ice crystals down the spine. The dark body is what keeps it readable on
                        // pale snow; white and ice blue sit on top of it.
                        var h = enemy.boss ? 3.2f : 2f;
                        BoxLegs(s, at, h, .2f, .2f, .42f, .13f, p.Denim);
                        s.Box("Body", new Vector3(0, .52f * h, -.02f * h), new Vector3(.4f, .36f, .9f) * h, p.Denim, at);
                        s.Box("Ruff", new Vector3(0, .58f * h, .36f * h), new Vector3(.52f, .46f, .26f) * h, p.White, at);
                        s.Box("Head", new Vector3(0, .6f * h, .6f * h), new Vector3(.28f, .26f, .28f) * h, p.Denim, at);
                        s.Box("Muzzle", new Vector3(0, .54f * h, .78f * h), new Vector3(.18f, .14f, .16f) * h, p.White, at);
                        s.Box("Nose", new Vector3(0, .56f * h, .87f * h), new Vector3(.08f, .07f, .04f) * h, p.Dark, at);
                        foreach (var side in new[] { -1f, 1f })
                        {
                            s.Box("Ear", new Vector3(side * .1f * h, .8f * h, .56f * h), new Vector3(.08f, .14f, .08f) * h, p.Denim, at);
                            s.Box("Eye", new Vector3(side * .08f * h, .64f * h, .75f * h), new Vector3(.05f, .05f, .03f) * h, p.Water, at);
                        }
                        s.Box("Tail", new Vector3(0, .6f * h, -.52f * h), new Vector3(.12f, .12f, .3f) * h, p.White, at);
                        for (var shard = 0; shard < 4; shard++)
                            s.Box("Ice shard", new Vector3(0, (.78f + (shard % 2) * .04f) * h, (.08f - shard * .16f) * h),
                                new Vector3(.09f, .22f, .09f) * h, p.Water, at);
                        bar = 1.12f * h;
                        break;
                    }
                    case "toad":
                    case "mire":
                    case "briar":
                    {
                        var big = enemy.boss ? 2.4f : 1f;
                        var skin = enemy.kind == "briar" ? p.LeafDeep : enemy.kind == "mire" ? p.Bark : p.Grass;
                        s.Ball("Body", new Vector3(0, .45f * big, 0), new Vector3(1f, .8f, 1.1f) * big, skin, at);
                        s.Ball("Eye left", new Vector3(-.28f * big, .85f * big, .35f * big), Vector3.one * .26f * big, p.Gold, at);
                        s.Ball("Eye right", new Vector3(.28f * big, .85f * big, .35f * big), Vector3.one * .26f * big, p.Gold, at);
                        bar = 1.3f * big;
                        break;
                    }
                    case "brute":
                    case "crab":
                    case "wyrm":
                    case "tyrant":
                    {
                        var big = enemy.boss ? 1.9f : 1.2f;
                        var hide = enemy.kind == "crab" ? p.Roof : p.Rock;
                        s.Box("Torso", new Vector3(0, 1f * big, 0), new Vector3(1.3f, 1.4f, 1f) * big, hide, at);
                        s.Box("Head", new Vector3(0, 1.9f * big, .1f * big), new Vector3(.7f, .6f, .7f) * big, hide, at);
                        s.Box("Fist left", new Vector3(-.95f * big, .5f * big, .3f * big), new Vector3(.5f, .7f, .5f) * big, hide, at);
                        s.Box("Fist right", new Vector3(.95f * big, .5f * big, .3f * big), new Vector3(.5f, .7f, .5f) * big, hide, at);
                        bar = 2.7f * big;
                        break;
                    }
                    case "warden":
                        // The valley's one boss gets the valley's one storybook knight: KayKit's
                        // Knight, CC0, already in full plate with its own sword and shield baked
                        // onto the mesh, and a dozen combat clips (Block, Hit, Death, Cheer) that
                        // nothing in the Kenney kit carries. A boss is where a second, distinct
                        // silhouette earns its keep instead of reading as a style mismatch.
                        rig = CharacterRig.Create(models, "KayKit/Knight", at, Vector3.zero, 3.4f);
                        if (rig == null || !rig.Ready)
                        {
                            rig = CharacterRig.Create(models, "Characters/character-knight", at, Vector3.zero, 3.4f);
                            if (rig != null && rig.Ready)
                                models.Spawn("Characters/weapon-spear", rig.Root, new Vector3(.3f, .45f, .12f), 0f, .95f);
                        }
                        if (rig == null || !rig.Ready)
                        {
                            s.Box("Robe", new Vector3(0, 1.4f, 0), new Vector3(2.2f, 2.8f, 1.4f), p.Dark, at);
                            s.Ball("Hood", new Vector3(0, 3.1f, 0), Vector3.one * 1.1f, p.Dark, at);
                            rig = null;
                        }
                        bar = 4.1f;
                        break;
                    default:
                        rig = CharacterRig.Create(models, "Characters/character-raider", at, Vector3.zero, 1.6f);
                        if (rig == null || !rig.Ready)
                        {
                            s.Box("Torso", new Vector3(0, .9f, 0), new Vector3(.9f, 1.4f, .6f), p.Hat, at);
                            s.Ball("Head", new Vector3(0, 1.9f, 0), Vector3.one * .6f, p.Skin, at);
                            rig = null;
                        }
                        else models.Spawn("Characters/weapon-sword", rig.Root, new Vector3(.3f, .5f, .1f), 0f, .7f);
                        bar = 2.2f;
                        break;
                }
                barWidth = enemy.boss ? 2.4f : 1.2f;
                if (enemy.boss) bar += .6f;
                statusAnchor = new GameObject("Enemy status").transform;
                statusAnchor.SetParent(at, false);
                statusAnchor.localPosition = new Vector3(0, bar, 0);
                s.Box("Health back", Vector3.zero, new Vector3(barWidth, .14f, .14f), p.Dark, statusAnchor);
                healthFill = s.Box("Health fill", new Vector3(0, 0, -.02f), new Vector3(barWidth, .14f, .14f), p.Flower, statusAnchor);

                // A compact shape above the health bar makes server AI state readable at a glance.
                // The two silhouettes share the same anchor: a raised exclamation for pursuit,
                // and a forked trail for retreat. Colour is reinforced by shape, not relied on alone.
                intentMarker = new GameObject("Enemy intent");
                var marker = intentMarker.transform;
                marker.SetParent(statusAnchor, false);
                marker.localPosition = new Vector3(0, .65f, 0);
                var pursuit = new GameObject("Pursuit mark").transform;
                pursuit.SetParent(marker, false);
                s.Box("Alert stem", new Vector3(0, .13f, 0), new Vector3(.12f, .38f, .12f), p.Gold, pursuit);
                s.Ball("Alert point", new Vector3(0, -.12f, 0), Vector3.one * .12f, p.Gold, pursuit);
                var retreat = new GameObject("Retreat mark").transform;
                retreat.SetParent(marker, false);
                s.Cone("Retreat arrow", new Vector3(0, 0, -.03f), new Vector3(.36f, .44f, .28f), p.Water, retreat);
                s.Box("Retreat trail", new Vector3(0, -.2f, -.02f), new Vector3(.12f, .22f, .1f), p.Water, retreat);
                intentMarker.SetActive(false);
                attackWarning = kit.Markers.Halo(at, Ready, enemy.attackRadius > 0 ? enemy.attackRadius : 2f);
                attackWarning.Visible = false;
                spotWarning = kit.Markers.Halo(at, Ready, 1.6f);
                spotWarning.Visible = false;
                for (var i = 0; i < LaneMarks; i++)
                {
                    laneWarning[i] = kit.Markers.Halo(at, Ready, .7f);
                    laneWarning[i].Visible = false;
                }
            }

            public void Apply(EnemySnapshot enemy)
            {
                var wasAlive = alive;
                alive = enemy.alive;
                root.SetActive(alive && !hidden);
                if (!enemy.alive) return;
                targetPosition = new Vector3(enemy.x, 0, enemy.z);
                if (!wasAlive || (targetPosition - root.transform.position).sqrMagnitude > 400f)
                    last = root.transform.position = targetPosition;
                ShowAttackShape(enemy);
                if (enemy.hitAtUnixMs != lastHitAt)
                {
                    if (lastHitAt != 0) holdUntil = Time.time + .033f;
                    lastHitAt = enemy.hitAtUnixMs;
                }
                var pursuing = enemy.state == "chasing";
                var fleeing = enemy.state == "fleeing";
                intentMarker.SetActive(pursuing || fleeing);
                intentMarker.transform.GetChild(0).gameObject.SetActive(pursuing);
                intentMarker.transform.GetChild(1).gameObject.SetActive(fleeing);
                var fraction = enemy.maxHealth <= 0 ? 0 : Mathf.Clamp(enemy.health / (float)enemy.maxHealth, 0, 1);
                var scale = healthFill.localScale;
                healthFill.localScale = new Vector3(barWidth * fraction, scale.y, scale.z);
                healthFill.localPosition = new Vector3(-barWidth * (1 - fraction) * .5f,
                    healthFill.localPosition.y, healthFill.localPosition.z);
            }

            // The server announces the shape of the coming attack; the client only draws it. A bite
            // or a slam is a ring on the beast, a volley a ring on the spot the prey stood, and a
            // charge a lane of rings from the beast towards the locked aim.
            private void ShowAttackShape(EnemySnapshot enemy)
            {
                var pending = enemy.attackAtUnixMs > 0;
                var charge = pending && enemy.attackKind == "charge";
                var volley = pending && enemy.attackKind == "volley";
                attackWarning.Visible = pending && !charge && !volley;
                spotWarning.Visible = volley;
                if (volley) PlaceMark(spotWarning, enemy.aimX, enemy.aimZ);
                var dx = enemy.aimX - enemy.x;
                var dz = enemy.aimZ - enemy.z;
                var length = Mathf.Sqrt(dx * dx + dz * dz);
                for (var i = 0; i < LaneMarks; i++)
                {
                    laneWarning[i].Visible = charge;
                    if (!charge || length < .001f) continue;
                    var along = enemy.attackLength * i / (LaneMarks - 1);
                    PlaceMark(laneWarning[i], enemy.x + dx / length * along, enemy.z + dz / length * along);
                }
            }

            private static void PlaceMark(Halo halo, float x, float z)
            {
                var at = halo.Root;
                at.position = new Vector3(x, at.position.y, z);
            }

            public void Tick(float dt)
            {
                if (!root.activeSelf) return;
                attackWarning.Tick(Time.time, phase);
                spotWarning.Tick(Time.time, phase);
                foreach (var mark in laneWarning) mark.Tick(Time.time, phase);
                if (Time.time < holdUntil) return;
                var at = root.transform;
                var flat = Vector3.Lerp(new Vector3(at.position.x, 0, at.position.z), targetPosition,
                    1f - Mathf.Exp(-12f * Mathf.Max(0f, dt)));
                at.position = flat + (rig == null ?
                    Vector3.up * (Mathf.Sin(Time.time * 1.4f + phase) * .04f) : Vector3.zero);
                var step = at.position - last;
                step.y = 0;
                last = at.position;
                if (rig != null)
                {
                    rig.Tick(dt);
                    rig.Locomote(dt > .0001f ? Mathf.Clamp01(step.magnitude / dt / 4f) : 0f);
                }
                if (step.sqrMagnitude > .000004f)
                    at.rotation = Quaternion.Slerp(at.rotation,
                        Quaternion.LookRotation(new Vector3(step.x, 0f, step.z).normalized, Vector3.up),
                        1f - Mathf.Exp(-7f * dt));
                var camera = Camera.main;
                if (camera != null) statusAnchor.rotation = camera.transform.rotation;
            }
        }
    }

    // The four things every view needs to build itself, handed around as one value so a new
    // dependency does not mean another parameter on every constructor.
    public sealed class ViewKit
    {
        public FarmShapes Shapes { get; }
        public StorybookPalette Palette { get; }
        public ModelLibrary Models { get; }
        public MarkerKit Markers { get; }

        public ViewKit(FarmShapes shapes, StorybookPalette palette, ModelLibrary models, MarkerKit markers)
        {
            Shapes = shapes; Palette = palette; Models = models; Markers = markers;
        }
    }
}
