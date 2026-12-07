using System.Collections.Generic;
using StorybookFarm.Protocol;
using UnityEngine;

namespace StorybookFarm.Client
{
    // A room the local player is standing in. Only one interior is ever instantiated: the server
    // says where the player is, and this builds that room's shell and fixtures at the same
    // coordinates the server uses, so the camera simply follows the player inside.
    public sealed class InteriorView
    {
        private readonly FarmShapes s;
        private readonly StorybookPalette p;
        private readonly ModelLibrary models;
        private readonly MarkerKit markers;
        private readonly Transform root;
        private readonly List<Halo> halos = new List<Halo>();
        private GameObject room;
        private string roomId;
        private float time;

        public bool Active => room != null;

        public InteriorView(FarmShapes shapes, StorybookPalette palette, Transform parent,
            ModelLibrary library, MarkerKit kit)
        {
            s = shapes; p = palette; models = library; markers = kit;
            root = new GameObject("Interiors").transform;
            root.SetParent(parent, false);
        }

        // Indoors the halos are the only thing that moves, so the room ticks them itself.
        public void Tick(float dt)
        {
            if (room == null) return;
            time += dt;
            for (int i = 0; i < halos.Count; i++) halos[i].Tick(time, i * .8f);
        }

        public void Show(InteriorSnapshot def)
        {
            if (def == null) { Hide(); return; }
            if (room != null && roomId == def.id) return;
            Hide();
            roomId = def.id;
            room = Build(def);
        }

        public void Hide()
        {
            if (room != null)
            {
                // Editor tests and tooling run outside play mode, where Destroy is deferred for a
                // frame and an immediately re-shown room would overlap the old one.
                if (Application.isPlaying) Object.Destroy(room);
                else Object.DestroyImmediate(room);
            }
            room = null;
            roomId = null;
            halos.Clear();
        }

        public void Dispose() => Hide();

        private GameObject Build(InteriorSnapshot def)
        {
            var holder = new GameObject("Interior " + def.id).transform;
            holder.SetParent(root, false);
            var baseAt = new Vector3(def.baseX, 0, def.baseZ);
            float w = def.halfWidth, d = def.halfDepth;
            const float wall = 3.2f;

            // Floor: alternating planks so the room reads as built, not as a grey box.
            for (int i = 0; i < 10; i++)
            {
                var z = -d + .4f + i * (d * 2f - .8f) / 9f;
                s.Box("Floor plank", baseAt + new Vector3(0, .05f, z),
                    new Vector3(w * 2f, .22f, (d * 2f - .8f) / 9f * .94f),
                    i % 2 == 0 ? p.Wood : p.Bark, holder);
            }
            s.Box("Floor skirt", baseAt + new Vector3(0, -.06f, 0), new Vector3(w * 2f + .6f, .12f, d * 2f + .6f), p.Rock, holder);

            // Three solid walls and a south wall split around the doorway. The hillside cabin is a
            // log house outside, so its walls are timber inside instead of the cottage plaster.
            var wallFace = def.id == HomeFocus.CabinId ? p.Wood : p.Ivory;
            Wall(holder, baseAt + new Vector3(0, wall * .5f, d), new Vector3(w * 2f + .4f, wall, .18f), wallFace);
            Wall(holder, baseAt + new Vector3(-w, wall * .5f, 0), new Vector3(.18f, wall, d * 2f), wallFace);
            Wall(holder, baseAt + new Vector3(w, wall * .5f, 0), new Vector3(.18f, wall, d * 2f), wallFace);
            // Each half spans from the corner to the 1.7 m doorway, never across it.
            var halfWall = (w * 2f - 1.7f) * .5f;
            // The camera sits south of the room, so the south wall stays knee-high: tall, it hid the
            // near half of the floor and the farmer standing on it.
            const float southWall = 1f;
            Wall(holder, baseAt + new Vector3(-(w + .85f) * .5f, southWall * .5f, -d),
                new Vector3(halfWall, southWall, .18f), wallFace);
            Wall(holder, baseAt + new Vector3((w + .85f) * .5f, southWall * .5f, -d),
                new Vector3(halfWall, southWall, .18f), wallFace);

            // Exposed beams only: the camera looks down from above the wall tops, so a solid slab would hide the room.
            for (int i = 0; i < 4; i++)
                s.Beam("Ceiling beam", baseAt + new Vector3(-w + .5f + i * (w * 2f - 1f) / 3f, wall - .16f, -d),
                    baseAt + new Vector3(-w + .5f + i * (w * 2f - 1f) / 3f, wall - .16f, d), .14f, p.Wood, holder);

            // Windows give the interior light so it never reads as a sealed box.
            for (int side = -1; side <= 1; side += 2)
            {
                var at = baseAt + new Vector3(side * (w - .02f), 1.9f, 0);
                s.Box("Window frame", at, new Vector3(.1f, 1.3f, 1.7f), p.Ivory, holder);
                s.Box("Window light", at + new Vector3(side * .04f, 0, 0), new Vector3(.06f, 1.05f, 1.4f), p.Water, holder);
            }
            s.Box("Rug", baseAt + new Vector3(0, .17f, .6f), new Vector3(w * .9f, .04f, d * .8f), p.Flower, holder);

            foreach (var fixture in def.fixtures)
            {
                var at = new Vector3(fixture.x, 0, fixture.z);
                Fixture(holder, fixture, at);
            }
            return holder.gameObject;
        }

        private void Wall(Transform holder, Vector3 at, Vector3 size, Material face) =>
            s.Box("Wall", at, size, face, holder);

        // Fixtures are placed in room space, so each halo is parented at the room root and
        // offset to the floor spot in front of the thing it belongs to.
        private void Halo(Transform holder, Vector3 at, Color color, float radius)
        {
            var halo = markers.Halo(holder, color, radius);
            halo.Root.localPosition = new Vector3(at.x, .035f, at.z);
            halo.Visible = true;
            halos.Add(halo);
        }

        private void Fixture(Transform holder, FixtureSnapshot fixture, Vector3 at)
        {
            switch (fixture.kind)
            {
                case "door":
                    s.Box("Door frame", at + new Vector3(0, 1.4f, 0), new Vector3(1.7f, 2.8f, .14f), p.Wood, holder);
                    s.Box("Door", at + new Vector3(0, 1.3f, .08f), new Vector3(1.4f, 2.5f, .12f), p.Leaf, holder);
                    s.Ball("Door knob", at + new Vector3(.5f, 1.2f, .16f), Vector3.one * .1f, p.Gold, holder);
                    // The way out is marked on the floor the player has to cross, not in the air.
                    Halo(holder, at + new Vector3(0, 0, .45f), GameplayView.Cool, 1.1f);
                    break;
                case "bed":
                case "cot":
                {
                    var length = fixture.kind == "cot" ? 2.2f : 2.6f;
                    s.Box("Bed frame", at + new Vector3(0, .3f, 0), new Vector3(1.6f, .35f, length), p.Wood, holder);
                    s.Box("Mattress", at + new Vector3(0, .55f, 0), new Vector3(1.4f, .26f, length - .2f), p.White, holder);
                    s.Ball("Pillow", at + new Vector3(0, .72f, -length * .32f), new Vector3(.8f, .26f, .5f), p.Ivory, holder);
                    s.Box("Blanket", at + new Vector3(0, .72f, length * .12f), new Vector3(1.42f, .12f, length * .45f), p.Moss, holder);
                    Halo(holder, at + new Vector3(0, 0, -length * .5f - .5f), GameplayView.Linen, 1f);
                    break;
                }
                case "chest":
                    if (models.Spawn("Survival/chest", holder, at, 180f, 1f) == null)
                    {
                        s.Box("Chest body", at + new Vector3(0, .45f, 0), new Vector3(1.5f, .9f, 1.05f), p.Wood, holder);
                        s.Box("Chest lid", at + new Vector3(0, .97f, 0), new Vector3(1.6f, .2f, 1.12f), p.Bark, holder);
                        s.Box("Chest band", at + new Vector3(0, .5f, -.54f), new Vector3(1.55f, .18f, .08f), p.Gold, holder);
                        s.Ball("Chest latch", at + new Vector3(0, .75f, -.56f), Vector3.one * .14f, p.Gold, holder);
                    }
                    models.Spawn("Survival/barrel", holder, at + new Vector3(1.35f, 0, .2f), 20f, .95f);
                    Halo(holder, at + new Vector3(0, 0, -.9f), GameplayView.Warm, 1f);
                    break;
                case "forge":
                    if (models.Spawn("Survival/workbench-anvil", holder, at, 0f, 1.2f) == null)
                    {
                        s.Box("Anvil base", at + new Vector3(0, .45f, 0), new Vector3(1.1f, .9f, .9f), p.Rock, holder);
                        s.Box("Anvil top", at + new Vector3(0, 1f, 0), new Vector3(1.7f, .28f, .65f), p.Dark, holder);
                    }
                    s.Ball("Coals", at + new Vector3(1.5f, .45f, 0), new Vector3(.8f, .5f, .8f), p.Flower, holder);
                    s.Box("Forge hood", at + new Vector3(1.5f, 2.4f, 0), new Vector3(1f, .9f, 1f), p.Rock, holder);
                    models.Spawn("Survival/tool-hammer", holder, at + new Vector3(-.5f, 1.08f, .1f), 30f, .5f);
                    Halo(holder, at + new Vector3(0, 0, -1.1f), GameplayView.Ember, 1.1f);
                    break;
                case "workbench":
                    if (models.Spawn("Survival/workbench", holder, at, 0f, 1.15f) == null)
                    {
                        s.Box("Bench top", at + new Vector3(0, .95f, 0), new Vector3(2.3f, .18f, 1f), p.Wood, holder);
                        for (int side = -1; side <= 1; side += 2)
                            s.Box("Bench leg", at + new Vector3(side * .9f, .5f, 0), new Vector3(.16f, 1f, .9f), p.Wood, holder);
                        s.Ball("Vice", at + new Vector3(.7f, 1.1f, 0), new Vector3(.35f, .28f, .35f), p.Rock, holder);
                    }
                    models.Spawn("Survival/box", holder, at + new Vector3(-1.5f, 0, .3f), 14f, .6f);
                    Halo(holder, at + new Vector3(0, 0, -1f), GameplayView.Warm, 1.1f);
                    break;
                case "counter":
                    s.Box("Counter body", at + new Vector3(0, .55f, 0), new Vector3(2.6f, 1.1f, .8f), p.Wood, holder);
                    s.Box("Counter top", at + new Vector3(0, 1.14f, 0), new Vector3(2.8f, .12f, .95f), p.Ivory, holder);
                    s.Ball("Bell", at + new Vector3(-.9f, 1.28f, 0), Vector3.one * .18f, p.Gold, holder);
                    // Goods on the counter: what the shop sells, readable before the panel opens.
                    models.Spawn("Food/bread", holder, at + new Vector3(.3f, 1.2f, 0), 12f, .22f);
                    models.Spawn("Food/apple", holder, at + new Vector3(.75f, 1.2f, .1f), 0f, .16f);
                    models.Spawn("Food/cheese", holder, at + new Vector3(-.3f, 1.2f, -.05f), -20f, .2f);
                    Halo(holder, at + new Vector3(0, 0, -1f), GameplayView.Warm, 1.1f);
                    break;
                case "hearth":
                    s.Cylinder("Hearth ring", at + new Vector3(0, .2f, 0), new Vector3(1.7f, .4f, 1.7f), p.Rock, holder);
                    s.Ball("Fire", at + new Vector3(0, .42f, 0), new Vector3(.9f, .55f, .9f), p.Flower, holder);
                    s.Box("Chimney", at + new Vector3(0, 2f, 0), new Vector3(.9f, 2.6f, .9f), p.Rock, holder);
                    break;
                case "altar":
                    s.Box("Altar step", at + new Vector3(0, .12f, 0), new Vector3(2.4f, .24f, 2.4f), p.Rock, holder);
                    s.Box("Altar block", at + new Vector3(0, .6f, 0), new Vector3(1.4f, .9f, 1.4f), p.Ivory, holder);
                    // The crystal belongs to the altar, resting on the block instead of hovering.
                    s.Crystal("Altar crystal", at + new Vector3(0, 1.4f, 0), new Vector3(.55f, .9f, .55f), p.Water, holder);
                    Halo(holder, at + new Vector3(0, 0, -1.5f), GameplayView.Cool, 1.2f);
                    break;
                default:
                    if (models.Spawn("Survival/box-large", holder, at, 0f, .9f) == null)
                        s.Box("Fixture", at + new Vector3(0, .4f, 0), new Vector3(1f, .8f, 1f), p.Wood, holder);
                    break;
            }
        }
    }
}
