using System.Collections.Generic;
using UnityEngine;
using StorybookFarm.Protocol;

namespace StorybookFarm.Client
{
    // Six starter crops make the homestead readable at first join; added beds are rendered from
    // the same server-owned plot snapshot and rotate through the produce silhouettes.
    public enum ProduceKind { Cabbage, Carrot, Pumpkin, Tomato, Turnip, Sunflower }

    // The authored homestead: cottage and its dressing, fenced meadow, market stall, starter beds,
    // layered trees and a seeded scatter of tufts, daisies and pebbles.
    // Everything static is combined into one mesh per material at the end of construction.
    public sealed class FarmWorld
    {
        private readonly FarmShapes s;
        private readonly StorybookPalette p;
        private readonly ModelLibrary models;
        private readonly Transform props;
        private readonly Dictionary<int, CropView> beds = new Dictionary<int, CropView>();
        private readonly Transform root;
        private Transform buildPreview;
        private FarmDecor decor;
        private readonly List<Rect> blocked = new List<Rect>();
        private readonly List<Transform> chickens = new List<Transform>();
        private readonly float[] chickenSeed = new float[5];
        private Rng rng = new Rng(20261023u);

        public FarmWorld(FarmShapes shapes, StorybookPalette palette, Transform root, ModelLibrary library)
        {
            s = shapes; p = palette; this.root = root; models = library;
            // Kit props live in their own branch so they can be merged into one mesh per kit
            // material at the end of the build, the same deal the authored primitives get.
            props = new GameObject("Homestead props").transform;
            props.SetParent(root, false);
            Ground();
            Cottage(new Vector3(-7, 0, 6));
            CottageDressing();
            Fence();
            Market();
            MarketDressing();
            GardenBeds(root);
            Orchard();
            Scatter();
            HomesteadLife();
            s.CombineScenery();
            if (!PerformanceProfile.Baseline) s.CombineBranch(props);
            // The hens are the only homestead props that move, so they are built after the
            // scenery has been batched and ticked on their own.
            Livestock(root);
        }

        // ---- ground ----

        private void Ground()
        {
            s.Box("Storybook meadow", new Vector3(0, -.32f, 1), new Vector3(32, .6f, 31), p.Grass, combine: true);
            s.Slab("Arrival path", new Vector3(0, .015f, -5.5f), new Vector3(2, .06f, 11), p.Path, combine: true);
            s.Slab("Bed walkway", new Vector3(0, .025f, 1.5f), new Vector3(8.5f, .06f, 1), p.Path, combine: true);
            s.Slab("Market path", new Vector3(3.2f, .018f, -3), new Vector3(7.5f, .05f, 1.5f), p.Path, combine: true);
            s.Slab("Cottage path", new Vector3(-6, .02f, 1.9f), new Vector3(1.4f, .06f, 4), p.Path, combine: true);
            s.Slab("Cottage turning", new Vector3(-4.8f, .021f, -.2f), new Vector3(3, .06f, 1.3f), p.Path, combine: true);
            Block(-1.4f, -11.4f, 2.8f, 11.6f);
            Block(-4.6f, .8f, 9.2f, 1.6f);
            Block(-.8f, -4.0f, 8.4f, 2.4f);
            Block(-7.0f, -.3f, 2.4f, 4.8f);
            for (int i = 0; i < 9; i++)
                s.Ball("Cream stepping stone", new Vector3(-.38f + (i % 2) * .6f, .055f, -9.6f + i * .8f),
                    new Vector3(.55f, .06f, .4f), p.Ivory, combine: true);
        }

        // ---- cottage ----

        private void Cottage(Vector3 o)
        {
            s.Box("Stone foundation", o + new Vector3(0, .3f, 0), new Vector3(4.05f, .6f, 3.35f), p.Rock, combine: true);
            s.Box("Ivory cottage", o + new Vector3(0, 1.62f, 0), new Vector3(3.9f, 2.64f, 3.2f), p.Ivory, combine: true);
            s.MeshObject("Chunky terracotta gable", s.GableRoof(), o, Vector3.one, Quaternion.identity, p.Roof, combine: true);
            // Solid upper gable under the roof, with decorative timber following the pitch.
            for (int step = 0; step < 7; step++)
            {
                float y = 2.9f + step * .2f;
                s.Box("Gable plaster", o + new Vector3(0, y, 0), new Vector3(3.8f - step * .48f, .24f, 3.05f), p.Ivory, combine: true);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                s.Box("Corner timber", o + new Vector3(side * 1.82f, 1.4f, -1.65f), new Vector3(.19f, 2.9f, .2f), p.Wood, combine: true);
                s.Box("Corner timber", o + new Vector3(side * 1.82f, 1.4f, 1.65f), new Vector3(.19f, 2.9f, .2f), p.Wood, combine: true);
                s.Beam("Gable fascia", o + new Vector3(side * 2.25f, 2.81f, -2), o + new Vector3(0, 4.45f, -2), .23f, p.Wood, combine: true);
                s.Beam("Gable brace", o + new Vector3(side * 1.72f, 2.72f, -1.7f), o + new Vector3(side * .32f, 3.9f, -1.7f), .16f, p.Wood, combine: true);
                s.Box("Window shutter", o + new Vector3(side * 1.52f, 1.8f, -1.7f), new Vector3(.36f, .92f, .1f), p.Leaf, combine: true);
            }
            s.Box("Cross timber", o + new Vector3(0, 2.77f, -1.7f), new Vector3(3.85f, .21f, .2f), p.Wood, combine: true);
            s.Box("Gable king post", o + new Vector3(0, 3.4f, -1.67f), new Vector3(.17f, 1.3f, .18f), p.Wood, combine: true);
            s.Box("Arched door frame", o + new Vector3(0, 1.03f, -1.73f), new Vector3(1.26f, 2.06f, .22f), p.Wood, combine: true);
            s.Box("Sage front door", o + new Vector3(0, .96f, -1.88f), new Vector3(.95f, 1.86f, .15f), p.Leaf, combine: true);
            s.Ball("Brass doorknob", o + new Vector3(.28f, .92f, -1.99f), Vector3.one * .12f, p.Gold, combine: true);
            s.Box("Doorstep", o + new Vector3(0, .12f, -2), new Vector3(1.6f, .24f, .72f), p.Rock, combine: true);
            s.Ball("Round window timber rim", o + new Vector3(-1.05f, 1.9f, -1.72f), new Vector3(.83f, .83f, .15f), p.Wood, combine: true);
            s.Ball("Round blue glass", o + new Vector3(-1.05f, 1.9f, -1.81f), new Vector3(.64f, .64f, .1f), p.Water, combine: true);
            s.Box("Window mullion", o + new Vector3(-1.05f, 1.9f, -1.88f), new Vector3(.07f, .62f, .06f), p.Ivory, combine: true);
            s.Box("Window crossbar", o + new Vector3(-1.05f, 1.9f, -1.88f), new Vector3(.62f, .07f, .06f), p.Ivory, combine: true);
            for (int side = -1; side <= 1; side += 2)
            {
                s.Box("Flower box", o + new Vector3(side * 1.25f, .66f, -1.96f), new Vector3(.85f, .32f, .45f), p.Wood, combine: true);
                Flowers(o + new Vector3(side * 1.25f, .8f, -1.96f), p.Flower);
            }
            s.Box("Chimney", o + new Vector3(1, 3.85f, .5f), new Vector3(.68f, 1.65f, .75f), p.Ivory, combine: true);
            s.Box("Chimney cap", o + new Vector3(1, 4.71f, .5f), new Vector3(.84f, .2f, .9f), p.Roof, combine: true);
            s.Ball("Lantern glow", o + new Vector3(.85f, 1.85f, -1.84f), new Vector3(.25f, .35f, .2f), p.Gold, combine: true);
            // Dressing the doorway: a lantern on its post, pots on the step and a hedge along the
            // front wall, so the cottage sits in a garden instead of on bare grass.
            models.Spawn("Town/lantern", props, o + new Vector3(2.35f, 0, -2.3f), -25f, 2.1f);
            models.Fit("Nature/pot_large", props, o + new Vector3(-1.95f, 0, -2.25f), 20f,
                new Vector3(.65f, .55f, .65f));
            models.Spawn("Nature/pot_small", props, o + new Vector3(1.55f, 0, -2.35f), -40f, .38f);
            models.Spawn("Nature/flower_redA", props, o + new Vector3(-1.95f, .5f, -2.25f), 0f, .38f);
            models.Spawn("Nature/flower_yellowA", props, o + new Vector3(1.55f, .34f, -2.35f), 60f, .3f);
            for (int i = 0; i < 3; i++)
                models.Fit("Town/hedge", props, o + new Vector3(-2.4f + i * 2.4f, 0, 2.35f), 0f,
                    new Vector3(2.3f, .9f, .9f));
            // Ivy climbing the front corner.
            for (int i = 0; i < 9; i++)
                s.Diamond("Ivy leaf", o + new Vector3(-1.75f + Mathf.Sin(i * 1.7f) * .18f, .7f + i * .26f, -1.68f),
                    new Vector3(.22f, .16f, .05f), i % 3 == 0 ? p.LeafLight : p.Leaf, combine: true);
            Block(-9.5f, 3.7f, 5.2f, 4.6f);
        }

        private void CottageDressing()
        {
            // Bench by the path.
            var bench = new Vector3(-9.9f, 0, 4.1f);
            s.Box("Bench seat", bench + Vector3.up * .45f, new Vector3(1.7f, .16f, .52f), p.Wood, combine: true);
            s.Box("Bench back", bench + new Vector3(0, .78f, -.22f), new Vector3(1.7f, .5f, .12f), p.Wood, combine: true);
            for (int side = -1; side <= 1; side += 2)
                s.Box("Bench leg", bench + new Vector3(side * .65f, .22f, 0), new Vector3(.16f, .44f, .44f), p.Wood, combine: true);
            // Barrels and crates around the yard.
            Barrel(new Vector3(-5.1f, 0, 4.35f), .55f);
            Barrel(new Vector3(-4.45f, 0, 5.05f), .43f);
            Crate(new Vector3(-9.7f, 0, 8.1f), .8f, 0f);
            Crate(new Vector3(-9.65f, .82f, 8.05f), .62f, 18f);
            Crate(new Vector3(-8.85f, 0, 8.35f), .68f, -12f);
            // Water butt and firewood.
            s.Cylinder("Water butt", new Vector3(-4.35f, .62f, 7.4f), new Vector3(.9f, 1.24f, .9f), p.Wood, combine: true);
            s.Cylinder("Water butt lid", new Vector3(-4.35f, 1.28f, 7.4f), new Vector3(.96f, .1f, .96f), p.Rock, combine: true);
            s.Ball("Butt water", new Vector3(-4.35f, 1.32f, 7.4f), new Vector3(.78f, .06f, .78f), p.Water, combine: true);
            for (int row = 0; row < 2; row++)
                for (int i = 0; i < 4; i++)
                {
                    var log = s.Cylinder("Firewood log", new Vector3(-10.3f + (row == 1 ? .22f : 0), .18f + row * .3f, 2.2f + i * .26f),
                        new Vector3(.28f, .9f, .28f), p.Wood, combine: true);
                    log.localRotation = Quaternion.Euler(0, 0, 90);
                }
            // Tools left where they are used: by the beds, not in a shed the player never opens.
            models.Spawn("Survival/tool-hoe", props, new Vector3(-4.1f, 0, 2.1f), 18f, 1.25f);
            models.Spawn("Survival/bucket", props, new Vector3(-4.6f, 0, 6.65f), -12f, .45f);
            models.Fit("Survival/resource-wood", props, new Vector3(-10.2f, 0, 1.1f), 8f,
                new Vector3(.9f, .5f, .9f));
            // Hanging herbs beside the door.
            for (int i = 0; i < 5; i++)
                s.Diamond("Hanging herb", new Vector3(-5.75f, 1.95f - i * .09f, -1.95f) + new Vector3((i % 2) * .07f, 0, 0),
                    new Vector3(.09f, .3f, .09f), i % 2 == 0 ? p.Moss : p.LeafDeep, combine: true);
            s.Beam("Herb string", new Vector3(-5.75f, 2.12f, -1.95f), new Vector3(-5.75f, 2.32f, -1.95f), .03f, p.White, combine: true);
            // Picket gate where the cottage path meets the yard.
            for (int i = 0; i < 4; i++)
            {
                var gate = s.Box("Gate picket", new Vector3(-6.6f + i * .24f, .52f, 2.9f), new Vector3(.13f, 1.04f, .09f), p.White, combine: true);
                gate.localRotation = Quaternion.Euler(0, 0, i % 2 == 0 ? 2f : -2f);
            }
            s.Beam("Gate rail", new Vector3(-6.65f, .82f, 2.9f), new Vector3(-5.7f, .82f, 2.9f), .1f, p.Wood, combine: true);
            Block(-10.6f, 2.0f, 2.0f, 2.8f);
        }

        private void GardenBeds(Transform root)
        {
            for (int bedIndex = 0; bedIndex < 6; bedIndex++)
            {
                Vector3 position = new Vector3(-3 + (bedIndex % 3) * 3, 0, bedIndex / 3 * 3);
                Bed(position);
                beds.Add(bedIndex, new CropView(s, p, root, position, (ProduceKind)bedIndex));
                Block(position.x - 1.35f, position.z - 1.35f, 2.7f, 2.7f);
            }
            // Garden tools: watering can, basket, markers.
            var can = new Vector3(-4.55f, 0, 1.0f);
            s.Cylinder("Watering can", can + Vector3.up * .3f, new Vector3(.42f, .58f, .42f), p.Water, combine: true);
            var spout = s.Cone("Watering can spout", can + new Vector3(.34f, .34f, 0), new Vector3(.16f, .52f, .16f), p.Water, combine: true);
            spout.localRotation = Quaternion.Euler(0, 0, -52f);
            s.Beam("Watering can handle", can + new Vector3(-.2f, .5f, 0), can + new Vector3(.05f, .72f, 0), .06f, p.Water, combine: true);
            s.Cylinder("Harvest basket", new Vector3(4.7f, .22f, 1.15f), new Vector3(.72f, .44f, .72f), p.Wood, combine: true);
            for (int i = 0; i < 4; i++)
                s.Ball("Basket produce", new Vector3(4.55f + (i % 2) * .26f, .5f, 1.02f + (i / 2) * .24f), Vector3.one * .24f,
                    i % 2 == 0 ? p.Gold : p.Flower, combine: true);
            for (int i = 0; i < 6; i++)
            {
                var marker = new Vector3(-3.9f + (i % 3) * 3f, 0, .45f + (i / 3) * 3f);
                s.Box("Seed marker post", marker + Vector3.up * .28f, new Vector3(.08f, .56f, .08f), p.Wood, combine: true);
                s.Box("Seed marker board", marker + Vector3.up * .58f, new Vector3(.34f, .26f, .06f), p.White, combine: true);
            }
            // Wheelbarrow beside the turning circle.
            var barrow = new Vector3(-3.6f, 0, -1.5f);
            s.Box("Wheelbarrow tray", barrow + new Vector3(0, .48f, 0), new Vector3(1.0f, .34f, .62f), p.Wood, combine: true);
            for (int side = -1; side <= 1; side += 2)
                s.Beam("Wheelbarrow handle", barrow + new Vector3(side * .34f, .52f, -.3f), barrow + new Vector3(side * .34f, .62f, -.95f), .07f, p.Wood, combine: true);
            var wheel = s.Cylinder("Wheelbarrow wheel", barrow + new Vector3(0, .22f, .52f), new Vector3(.5f, .12f, .5f), p.Dark, combine: true);
            wheel.localRotation = Quaternion.Euler(90, 0, 0);
            for (int i = 0; i < 3; i++)
                s.Ball("Barrel load", barrow + new Vector3(-.26f + i * .26f, .62f, 0), Vector3.one * .3f, p.Gold, combine: true);
        }

        private void Bed(Vector3 o, bool combine = true, Transform parent = null)
        {
            s.Box("Raised soil bed", o + Vector3.up * .15f, new Vector3(1.82f, .3f, 1.82f), p.Soil, parent, combine);
            for (int side = -1; side <= 1; side += 2)
            {
                s.Box("Bed timber", o + new Vector3(side * .96f, .22f, 0), new Vector3(.15f, .3f, 2), p.Wood, parent, combine);
                s.Box("Bed timber", o + new Vector3(0, .22f, side * .96f), new Vector3(2, .3f, .15f), p.Wood, parent, combine);
            }

        }

        // ---- fence and market ----

        private void Fence()
        {
            for (int i = 0; i < 12; i++)
            {
                float z = -10.7f + i * 2.15f;
                FenceSegment(new Vector3(-12.8f, 0, z), new Vector3(-12.8f, 0, z + 2.15f));
                FenceSegment(new Vector3(12.8f, 0, z), new Vector3(12.8f, 0, z + 2.15f));
            }
            for (int i = 0; i < 12; i++)
            {
                float x = -12.8f + i * 2.13f;
                FenceSegment(new Vector3(x, 0, 12.8f), new Vector3(x + 2.13f, 0, 12.8f));
                if (i != 5 && i != 6) FenceSegment(new Vector3(x, 0, -10.7f), new Vector3(x + 2.13f, 0, -10.7f));
            }
            s.Box("Entrance sign post", new Vector3(2.1f, .9f, -9.9f), new Vector3(.2f, 1.8f, .2f), p.Wood, combine: true);
            s.Box("Entrance sign", new Vector3(2.1f, 1.55f, -9.9f), new Vector3(1.5f, .56f, .15f), p.Wood, combine: true);
        }

        private void FenceSegment(Vector3 start, Vector3 end)
        {
            s.Box("Fence post", start + Vector3.up * .6f, new Vector3(.22f, 1.2f, .22f), p.Wood, combine: true);
            s.Box("Post cap", start + Vector3.up * 1.24f, new Vector3(.28f, .1f, .28f), p.Wood, combine: true);
            s.Beam("Fence lower rail", start + Vector3.up * .4f, end + Vector3.up * .4f, .12f, p.Wood, combine: true);
            s.Beam("Fence upper rail", start + Vector3.up * .87f, end + Vector3.up * .87f, .14f, p.Wood, combine: true);
            if (rng.Next() > .55f)
                s.Diamond("Fence knot", start + new Vector3(.1f, .66f, .1f), new Vector3(.12f, .1f, .12f), p.Wood, combine: true);
        }

        private void Market()
        {
            Vector3 o = new Vector3(6, 0, -3);
            s.Box("Market counter", o + new Vector3(0, .7f, .8f), new Vector3(2.4f, 1.2f, 1.2f), p.Wood, combine: true);
            for (int side = -1; side <= 1; side += 2)
                s.Beam("Awning post", o + new Vector3(side * 1.2f, 0, .7f), o + new Vector3(side * 1.2f, 2.65f, .7f), .16f, p.Wood, combine: true);
            for (int i = 0; i < 7; i++)
            {
                s.Box("Striped market canopy", o + new Vector3(-1.23f + i * .41f, 2.55f, .65f), new Vector3(.43f, .18f, 1.8f), i % 2 == 0 ? p.Ivory : p.Leaf, combine: true);
                // Hanging valance and a back panel: without them the awning reads as a plank
                // when the diorama camera looks down on the stall.
                s.Box("Awning valance", o + new Vector3(-1.23f + i * .41f, 2.32f, -.26f), new Vector3(.43f, .3f, .08f), i % 2 == 0 ? p.Ivory : p.Leaf, combine: true);
            }
            s.Box("Stall back panel", o + new Vector3(0, 1.3f, 1.52f), new Vector3(2.5f, 2.6f, .12f), p.Wood, combine: true);
            // What is for sale, on the counter: five named vegetables beat five tinted balls at
            // telling the player this is a greengrocer and not a potting table.
            var stock = new[] { "Food/pumpkin-basic", "Food/cabbage", "Food/carrot", "Food/tomato", "Food/leek" };
            for (int i = 0; i < stock.Length; i++)
            {
                var spot = o + new Vector3(-.8f + i * .4f, 1.32f, .7f);
                if (models.Spawn(stock[i], props, spot, i * 37f, .3f) != null) continue;
                s.Ball("Market produce", spot + Vector3.up * .1f, Vector3.one * .32f, i % 2 == 0 ? p.Gold : p.Leaf, combine: true);
                s.Diamond("Produce leaf", spot + Vector3.up * .28f, new Vector3(.25f, .12f, .15f), p.LeafLight, combine: true);
            }
            Block(4.5f, -3.8f, 3f, 3.2f);
        }

        private void MarketDressing()
        {
            Crate(new Vector3(4.95f, 0, -2.3f), .62f, 14f);
            Crate(new Vector3(5.65f, 0, -2.25f), .54f, -8f);
            // Sacks of grain leaning on the stall, tied at the neck.
            for (int i = 0; i < 2; i++)
            {
                var sack = new Vector3(4.6f + i * .5f, .34f, -1.65f);
                s.Ball("Grain sack", sack, new Vector3(.48f, .62f, .42f), p.Ivory, combine: true);
                s.Cylinder("Sack tie", sack + Vector3.up * .3f, new Vector3(.2f, .1f, .2f), p.Wood, combine: true);
            }
            // Handcart parked past the stall.
            var cart = new Vector3(8.6f, 0, -4.1f);
            if (models.Spawn("Town/cart", props, cart, 12f, 1.5f) != null)
            {
                for (int i = 0; i < 3; i++)
                    models.Spawn("Food/pumpkin-basic", props, cart + new Vector3(-.3f + i * .3f, .78f, -.2f + (i % 2) * .4f),
                        i * 50f, .42f);
                return;
            }
            s.Box("Handcart bed", cart + new Vector3(0, .55f, 0), new Vector3(1.2f, .2f, 1.9f), p.Wood, combine: true);
            for (int side = -1; side <= 1; side += 2)
                s.Box("Handcart side", cart + new Vector3(side * .58f, .7f, 0), new Vector3(.1f, .3f, 1.9f), p.Wood, combine: true);
            for (int side = -1; side <= 1; side += 2)
            {
                var wheel = s.Cylinder("Handcart wheel", cart + new Vector3(side * .72f, .38f, -.3f), new Vector3(.72f, .14f, .72f), p.Wood, combine: true);
                wheel.localRotation = Quaternion.Euler(0, 0, 90);
                s.Beam("Handcart handle", cart + new Vector3(side * .5f, .62f, .95f), cart + new Vector3(side * .5f, .85f, 1.9f), .08f, p.Wood, combine: true);
            }
            for (int i = 0; i < 4; i++)
                s.Ball("Cart pumpkin", cart + new Vector3(-.35f + (i % 2) * .7f, .78f, -.5f + (i / 2) * .7f),
                    new Vector3(.52f, .38f, .52f), p.Gold, combine: true);
        }

        // ---- trees, bushes, scatter ----

        private void Orchard()
        {
            Vector3[] trees = { new Vector3(-13.7f, 0, 5), new Vector3(-12.9f, 0, 10), new Vector3(-8, 0, 13.5f),
                new Vector3(-2, 0, 14), new Vector3(6, 0, 14), new Vector3(12.7f, 0, 10), new Vector3(13.5f, 0, 3) };
            for (int i = 0; i < trees.Length; i++) Tree(trees[i], .9f + (i % 3) * .08f);

            Bush(new Vector3(-11.9f, 0, 1.6f), 1.1f);
            Bush(new Vector3(-12.2f, 0, 8.2f), .95f);
            Bush(new Vector3(-6.2f, 0, 12.1f), 1.2f);
            Bush(new Vector3(3.2f, 0, 12.4f), 1.05f);
            Bush(new Vector3(11.9f, 0, 6.6f), 1.15f);
            Bush(new Vector3(12.2f, 0, -2.2f), .9f);
            Bush(new Vector3(-10.6f, 0, -3.4f), 1f);
            Bush(new Vector3(8.4f, 0, 9.6f), 1.25f);
            Bush(new Vector3(-4.2f, 0, 9.8f), .85f);
            Bush(new Vector3(1.2f, 0, -9.4f), .8f);
            Bush(new Vector3(9.9f, 0, -6.9f), .9f);

            MossyRock(new Vector3(-11.2f, 0, -6.2f), .9f);
            MossyRock(new Vector3(-8.6f, 0, -8.8f), .7f);
            MossyRock(new Vector3(6.4f, 0, -8.4f), 1.05f);
            MossyRock(new Vector3(10.8f, 0, 1.2f), .8f);
            MossyRock(new Vector3(-12.4f, 0, 3.4f), .75f);
            MossyRock(new Vector3(2.9f, 0, 10.9f), .85f);
            MossyRock(new Vector3(-3.4f, 0, -9.6f), .6f);
        }

        private void Tree(Vector3 o, float scale)
        {
            // Orchard trees are kit models: six silhouettes seeded off the position, so the row
            // reads as an orchard someone planted rather than one tree repeated.
            var pick = Mathf.Abs(Mathf.RoundToInt(o.x * 3f + o.z * 7f)) % 5;
            var model = pick == 0 ? "Nature/tree_oak" : pick == 1 ? "Nature/tree_default"
                : pick == 2 ? "Nature/tree_detailed" : pick == 3 ? "Nature/tree_fat" : "Nature/tree_small";
            if (models.Spawn(model, props, o, (o.x * 23f + o.z * 11f) % 360f, 5.4f * scale) != null)
            {
                models.Fit("Nature/grass_large", props, o + new Vector3(.95f * scale, 0, .6f * scale), o.x * 31f,
                    new Vector3(.8f, .55f, .8f));
                for (int i = 0; i < 4; i++)
                {
                    float fall = i * 1.9f;
                    s.Diamond("Fallen leaf", o + new Vector3(Mathf.Cos(fall) * 1.6f, .03f, Mathf.Sin(fall) * 1.5f),
                        new Vector3(.3f, .02f, .22f), i % 2 == 0 ? p.LeafDeep : p.Gold, combine: true);
                }
                return;
            }
            s.Beam("Tree trunk", o + Vector3.down * .1f, o + new Vector3(.14f, 2.4f, 0) * scale, .34f * scale, p.Bark, combine: true);
            for (int i = 0; i < 3; i++)
            {
                float angle = i * Mathf.PI * 2f / 3f + .5f;
                var tip = o + new Vector3(Mathf.Cos(angle) * .95f, 2.9f + i * .14f, Mathf.Sin(angle) * .85f) * scale;
                s.Beam("Tree branch", o + Vector3.up * 1.7f * scale, tip, .2f * scale, p.Bark, combine: true);
            }
            // Lumpy painted canopy: a dark underside mass, mid clumps, then sunlit clusters.
            // Small overlapping blobs read as foliage; one big sphere reads as broccoli.
            Vector3 crown = o + Vector3.up * 2.85f * scale;
            // Faceted clumps, same trick as the open world: flat normals split the canopy into
            // readable planes, and rotating nothing keeps the clumps merged into one mass.
            s.Facet("Canopy underside", crown + Vector3.down * .5f * scale, new Vector3(2.4f, 1.15f, 2.3f) * scale,
                p.LeafDeep, null, true, 1);
            for (int i = 0; i < 10; i++)
            {
                float angle = i * 2.39996f;
                // Tight ring so the clumps merge into one canopy mass instead of separate balls.
                float ring = i == 0 ? 0f : .8f + (i % 4) * .13f;
                var at = crown + new Vector3(Mathf.Cos(angle) * ring, (i % 4) * .24f - .3f, Mathf.Sin(angle) * ring) * scale;
                float size = (i == 0 ? 1.6f : .92f + (i % 3) * .16f) * scale;
                var tone = i % 3 == 0 ? p.LeafDeep : i % 3 == 1 ? p.Leaf : p.LeafLight;
                s.Facet("Leaf clump", at, new Vector3(size * 1.1f, size * (.76f + (i % 3) * .08f), size * .96f), tone, null, true, i % 3);
            }
            s.Ball("Sunlit crown", crown + new Vector3(.5f, 1.1f, .25f) * scale, new Vector3(1.35f, .9f, 1.25f) * scale, p.LeafLight, combine: true);
            // Leaf litter and mushrooms under the canopy.
            for (int i = 0; i < 5; i++)
            {
                float angle = i * 1.9f;
                s.Diamond("Fallen leaf", o + new Vector3(Mathf.Cos(angle) * 1.6f, .03f, Mathf.Sin(angle) * 1.5f),
                    new Vector3(.3f, .02f, .22f), i % 2 == 0 ? p.LeafDeep : p.Gold, combine: true);
            }
        }

        private void Bush(Vector3 o, float scale)
        {
            var leafy = Mathf.Abs(Mathf.RoundToInt(o.x * 5f + o.z * 3f)) % 2 == 0
                ? "Nature/plant_bushDetailed" : "Nature/plant_bushLarge";
            if (models.Fit(leafy, props, o, (o.x * 17f + o.z * 29f) % 360f,
                    new Vector3(1.8f, 1.3f, 1.8f) * scale) != null) return;
            s.Ball("Bush body", o + Vector3.up * .36f * scale, new Vector3(1.35f, .92f, 1.25f) * scale, p.LeafDeep, combine: true);
            s.Ball("Bush crown", o + new Vector3(.3f, .62f, -.18f) * scale, new Vector3(.95f, .72f, .88f) * scale, p.Leaf, combine: true);
            s.Ball("Bush top", o + new Vector3(-.28f, .78f, .16f) * scale, new Vector3(.8f, .66f, .76f) * scale, p.LeafLight, combine: true);
            for (int i = 0; i < 5; i++)
            {
                float angle = i * 1.7f;
                s.Diamond("Bush berry", o + new Vector3(Mathf.Cos(angle) * .55f, .5f + (i % 3) * .18f, Mathf.Sin(angle) * .5f) * scale,
                    Vector3.one * .11f * scale, i % 2 == 0 ? p.Flower : p.Gold, combine: true);
            }
        }

        private void MossyRock(Vector3 o, float scale)
        {
            var stone = Mathf.Abs(Mathf.RoundToInt(o.x * 7f + o.z * 5f)) % 3;
            var model = stone == 0 ? "Nature/rock_largeB" : stone == 1 ? "Nature/stone_largeA" : "Nature/rock_largeC";
            if (models.Fit(model, props, o, (o.x * 13f + o.z * 41f) % 360f,
                    new Vector3(2.2f, 1.2f, 2.2f) * scale) != null)
            {
                // The moss cap is the valley's own touch: the kit stone is bare, and a mossy
                // shoulder is what ties it to the painted meadow around it.
                s.Facet("Moss cap", o + new Vector3(-.2f, .72f * scale, .1f) * scale,
                    new Vector3(.6f, .2f, .52f) * scale, p.LeafDeep, null, true, 1);
                return;
            }
            s.Facet("Weathered boulder", o + Vector3.up * .2f * scale, new Vector3(1.15f, .62f, .95f) * scale,
                p.Rock, null, true, 2);
            s.Facet("Moss cap", o + new Vector3(-.2f, .44f, .1f) * scale, new Vector3(.68f, .24f, .58f) * scale,
                p.LeafDeep, null, true, 1);
            for (int i = 0; i < 2; i++)
                s.Diamond("Pebble", o + new Vector3(.7f + i * .26f, .06f, -.35f + i * .3f) * scale,
                    new Vector3(.24f, .16f, .2f) * scale, p.Rock, combine: true);
        }

        private void Scatter()
        {
            for (int i = 0; i < 420; i++)
            {
                var at = new Vector3(rng.Range(-12.2f, 12.2f), 0, rng.Range(-10.2f, 12.4f));
                if (Blocked(at.x, at.z)) continue;
                if (rng.Next() < .12f) continue;
                Tuft(at, rng.Range(.45f, .8f));
            }
            for (int i = 0; i < 90; i++)
            {
                var at = new Vector3(rng.Range(-12.2f, 12.2f), 0, rng.Range(-10.2f, 12.4f));
                if (Blocked(at.x, at.z)) continue;
                Daisy(at, rng.Range(.8f, 1.3f));
            }
            for (int i = 0; i < 120; i++)
            {
                var at = new Vector3(rng.Range(-12.4f, 12.4f), 0, rng.Range(-10.4f, 12.6f));
                if (!Blocked(at.x, at.z) && rng.Next() < .5f) continue;
                s.Diamond("Pebble", at + Vector3.up * .04f, new Vector3(rng.Range(.16f, .4f), rng.Range(.1f, .2f), rng.Range(.16f, .34f)),
                    rng.Next() < .3f ? p.Ivory : p.Rock, combine: true);
            }
            // Flowers in threes along the fence and path, like the reference borders.
            for (int i = 0; i < 14; i++)
            {
                float t = i / 13f;
                var at = i % 2 == 0
                    ? new Vector3(-12.1f + t * 24.2f, 0, i < 7 ? -10.0f : 12.1f)
                    : new Vector3(i < 7 ? 12.1f : -12.1f, 0, -9.6f + t * 21.6f);
                Flowers(at + new Vector3(rng.Range(-.4f, .4f), 0, rng.Range(-.4f, .4f)), i % 3 == 0 ? p.Flower : p.White);
            }
            for (int i = 0; i < 10; i++)
                Daisy(new Vector3(rng.Range(-11.5f, 11.5f), 0, rng.Range(-9.5f, 11.5f)), rng.Range(.9f, 1.2f));
            // Denser flower borders along the arrival path: the reference foreground is busy.
            for (int i = 0; i < 26; i++)
            {
                float t = i / 25f;
                float z = -10.1f + t * 9f;
                float side = i % 2 == 0 ? -1f : 1f;
                var at = new Vector3(side * (1.55f + rng.Range(0, .5f)), 0, z + rng.Range(-.4f, .4f));
                Daisy(at, rng.Range(.85f, 1.2f));
                if (i % 3 == 0) Flowers(at + new Vector3(.35f, 0, .3f), i % 6 == 0 ? p.Flower : p.White);
            }
        }

        private void Tuft(Vector3 o, float scale)
        {
            for (int i = 0; i < 4; i++)
            {
                var blade = s.Diamond("Grass blade", o + new Vector3((i - 1.5f) * .07f * scale, .1f * scale, (i % 2) * .06f),
                    new Vector3(.07f, .23f, .03f) * scale, p.LeafLight, combine: true);
                blade.localRotation = Quaternion.Euler(0, rng.Range(0, 360), (i - 1.5f) * 12f);
            }
        }

        private void Daisy(Vector3 o, float scale)
        {
            s.Beam("Daisy stem", o, o + Vector3.up * .24f * scale, .03f, p.Leaf, combine: true);
            for (int i = 0; i < 5; i++)
            {
                float angle = i * Mathf.PI * 2f / 5f;
                var petal = s.Diamond("Daisy petal", o + new Vector3(Mathf.Cos(angle) * .1f, .25f, Mathf.Sin(angle) * .1f) * scale,
                    new Vector3(.12f, .03f, .08f) * scale, p.White, combine: true);
                petal.localRotation = Quaternion.Euler(0, -angle * Mathf.Rad2Deg, 0);
            }
            s.Diamond("Daisy heart", o + Vector3.up * .26f * scale, new Vector3(.08f, .06f, .08f) * scale, p.Gold, combine: true);
        }

        private void Flowers(Vector3 o, Material petals)
        {
            for (int i = 0; i < 3; i++)
            {
                Vector3 stem = o + new Vector3((i - 1) * .22f, .24f + .05f * (i % 2), .1f * (i % 2));
                s.Beam("Flower stem", o + new Vector3(stem.x - o.x, 0, stem.z - o.z), stem, .045f, p.Leaf, combine: true);
                for (int petal = 0; petal < 5; petal++)
                {
                    float angle = petal * Mathf.PI * 2f / 5f + i;
                    var petalTransform = s.Diamond("Flower petals", stem + new Vector3(Mathf.Cos(angle) * .1f, .02f, Mathf.Sin(angle) * .1f),
                        new Vector3(.13f, .03f, .09f), petals, combine: true);
                    petalTransform.localRotation = Quaternion.Euler(0, -angle * Mathf.Rad2Deg, 0);
                }
                s.Diamond("Flower heart", stem + Vector3.up * .04f, Vector3.one * .07f, p.Gold, combine: true);
            }
        }

        private void Barrel(Vector3 o, float size)
        {
            if (models.Spawn("Survival/barrel", props, o, (o.x * 37f) % 360f, size * 2.1f) != null) return;
            s.Cylinder("Barrel", o + Vector3.up * size, Vector3.one * size * 2f, p.Wood, combine: true);
            for (int band = 0; band < 2; band++)
                s.Cylinder("Barrel band", o + Vector3.up * (size * (.55f + band * .9f)), new Vector3(size * 2.08f, size * .1f, size * 2.08f),
                    p.Dark, combine: true);
            s.Ball("Barrel lid", o + Vector3.up * (size * 2.02f), new Vector3(size * 1.9f, size * .12f, size * 1.9f), p.Wood, combine: true);
        }

        private void Crate(Vector3 o, float size, float yaw)
        {
            if (models.Spawn(size > .7f ? "Survival/box-large" : "Survival/box", props, o, yaw, size) != null) return;
            s.Box("Crate", o + Vector3.up * size * .5f, new Vector3(size, size, size), p.Wood, combine: true)
                .localRotation = Quaternion.Euler(0, yaw, 0);
            for (int side = -1; side <= 1; side += 2)
                s.Box("Crate slat", o + new Vector3(side * size * .52f, size * .5f, 0), new Vector3(.04f, size * .94f, size * .9f), p.Ivory, combine: true);
        }

        private bool Blocked(float x, float z)
        {
            for (int i = 0; i < blocked.Count; i++)
                if (blocked[i].Contains(new Vector2(x, z))) return true;
            return false;
        }

        private void Block(float x, float z, float width, float depth) =>
            blocked.Add(new Rect(x, z, width, depth));

        // ---- server-driven beds ----

        public void Apply(FarmSnapshot snapshot, int selectedId)
        {
            // Offline (and review captures, which never join) have no snapshot to mirror.
            if (snapshot?.plots == null) return;
            decor ??= new FarmDecor(s, p, models, root);
            decor.Apply(snapshot.property);
            foreach (var plot in snapshot.plots)
            {
                if (!beds.TryGetValue(plot.id, out var bed))
                {
                    var position = new Vector3(plot.x, 0, plot.z);
                    Bed(position, combine: true, parent: root);
                    s.CombineScenery();
                    bed = new CropView(s, p, root, position, (ProduceKind)(plot.id % 6));
                    beds.Add(plot.id, bed);
                }
                bed.Apply(plot, plot.id == selectedId);
            }
        }

        public void Pulse(int plotId, FarmSnapshot snapshot)
        {
            if (beds.TryGetValue(plotId, out var bed)) bed.Pulse();
        }

        // The property line is drawn only while placing, so the open farm stays clean.
        public void SetPropertyLine(PropertySnapshot property, bool visible)
        {
            decor ??= new FarmDecor(s, p, models, root);
            decor.SetBoundary(property, visible);
        }

        public void SetBuildPreview(Vector2 point, bool visible)
        {
            if (buildPreview == null)
            {
                buildPreview = new GameObject("Garden placement preview").transform;
                buildPreview.SetParent(root, false);
                const float half = 1.22f, line = .09f;
                s.Box("Preview edge", new Vector3(0, .12f, -half), new Vector3(half * 2, line, line), p.Gold, buildPreview);
                s.Box("Preview edge", new Vector3(0, .12f, half), new Vector3(half * 2, line, line), p.Gold, buildPreview);
                s.Box("Preview edge", new Vector3(-half, .12f, 0), new Vector3(line, line, half * 2), p.Gold, buildPreview);
                s.Box("Preview edge", new Vector3(half, .12f, 0), new Vector3(line, line, half * 2), p.Gold, buildPreview);
                buildPreview.gameObject.SetActive(false);
            }
            if (buildPreview.gameObject.activeSelf != visible) buildPreview.gameObject.SetActive(visible);
            if (visible) buildPreview.localPosition = new Vector3(point.x, 0, point.y);
        }

        public void Tick(float dt)
        {
            foreach (var bed in beds.Values) bed.Tick(dt);
            float t = Time.timeSinceLevelLoad;
            for (int i = 0; i < chickens.Count; i++)
            {
                var hen = chickens[i];
                if (hen == null) continue;
                float seed = chickenSeed[i];
                // A slow wander inside the yard plus a pecking bob: enough life to read from the
                // diorama camera without a navmesh or an animator.
                float angle = t * (.11f + i * .013f) + seed;
                hen.localPosition = new Vector3(Mathf.Cos(angle) * (1.4f + i * .18f),
                    Mathf.Abs(Mathf.Sin(t * (5f + i * .4f) + seed)) * .04f,
                    Mathf.Sin(angle) * (1.2f + i * .12f));
                hen.localRotation = Quaternion.Euler(0f, -angle * Mathf.Rad2Deg + 90f + Mathf.Sin(t * .8f + seed) * 18f, 0f);
                float peck = Mathf.Clamp01(Mathf.Sin(t * .9f + seed * 2f));
                hen.GetChild(0).localRotation = Quaternion.Euler(peck * 34f, 0f, 0f);
            }
        }

        // A garden scarecrow, straw bales and three beehives: the props that read as "someone
        // lives here" from any camera angle, all static and batched except the hens.
        private void HomesteadLife()
        {
            // Scarecrow at the head of the garden.
            var scare = new Vector3(2.6f, 0, 5.6f);
            s.Beam("Scarecrow post", scare, scare + Vector3.up * 2.2f, .12f, p.Wood, combine: true);
            s.Beam("Scarecrow cross", scare + new Vector3(-.9f, 1.55f, 0), scare + new Vector3(.9f, 1.55f, 0), .09f, p.Wood, combine: true);
            s.Box("Scarecrow shirt", scare + new Vector3(0, 1.45f, 0), new Vector3(.9f, .8f, .4f), p.Leaf, combine: true);
            s.Box("Scarecrow patch", scare + new Vector3(.2f, 1.3f, -.21f), new Vector3(.26f, .26f, .02f), p.Flower, combine: true);
            s.Ball("Scarecrow head", scare + new Vector3(0, 2.02f, 0), new Vector3(.5f, .46f, .44f), p.Hat, combine: true);
            s.Box("Scarecrow hat brim", scare + new Vector3(0, 2.2f, 0), new Vector3(.86f, .06f, .78f), p.Wood, combine: true);
            s.Box("Scarecrow hat crown", scare + new Vector3(0, 2.32f, 0), new Vector3(.44f, .24f, .4f), p.Wood, combine: true);
            for (int i = 0; i < 5; i++)
                s.Diamond("Straw tuft", scare + new Vector3(-.3f + i * .15f, 1.02f, 0), new Vector3(.1f, .3f, .05f), p.Hat, combine: true);
            Block(scare.x - .6f, scare.z - .6f, 1.2f, 1.2f);

            // Hay bales stacked by the north fence.
            for (int i = 0; i < 3; i++)
            {
                var bale = s.Cylinder("Hay bale", new Vector3(-6.4f + i * 1.35f, .55f, 8.6f), new Vector3(1.2f, .9f, 1.2f), p.Hat, combine: true);
                bale.localRotation = Quaternion.Euler(90f, i * 18f, 0f);
                s.Box("Bale twine", new Vector3(-6.4f + i * 1.35f, .55f, 8.6f), new Vector3(1.28f, .06f, 1.28f), p.Wood, combine: true);
            }
            Block(-6.9f, 7.9f, 4.2f, 1.4f);

            // Beehives under the orchard trees.
            for (int h = 0; h < 3; h++)
            {
                var hive = new Vector3(5.4f + h * 1.15f, 0, 7.4f - h * .35f);
                s.Box("Hive stand", hive + Vector3.up * .14f, new Vector3(.5f, .12f, .42f), p.Wood, combine: true);
                for (int tier = 0; tier < 3; tier++)
                    s.Box("Hive box", hive + new Vector3(0, .35f + tier * .28f, 0), new Vector3(.44f, .26f, .38f), p.Hat, combine: true);
                s.Box("Hive roof", hive + new Vector3(0, 1.22f, 0), new Vector3(.6f, .12f, .5f), p.Wood, combine: true);
                s.Box("Hive entrance", hive + new Vector3(0, .42f, -.2f), new Vector3(.18f, .08f, .04f), p.Dark, combine: true);
            }
            Block(4.9f, 6.8f, 3.1f, 1.2f);
        }

        private void Livestock(Transform root)
        {
            var pen = new GameObject("Chicken yard").transform;
            pen.SetParent(root, false);
            pen.localPosition = new Vector3(7.2f, 0, -6.4f);
            // Coop: built in the pen's own space so it never drifts from the hens.
            s.Box("Coop body", new Vector3(0, .5f, 0), new Vector3(1.9f, 1f, 1.4f), p.Wood, pen);
            s.MeshObject("Coop roof", s.GableRoof(), new Vector3(0, .1f, 0),
                new Vector3(.9f, .55f, .9f), Quaternion.identity, p.Roof, pen);
            s.Box("Coop door", new Vector3(0, .38f, -.72f), new Vector3(.5f, .5f, .05f), p.Dark, pen);
            s.Beam("Coop ramp", new Vector3(0, .05f, -.7f), new Vector3(0, .34f, -1.3f), .28f, p.Wood, pen);
            for (int i = 0; i < 5; i++)
            {
                var hen = new GameObject("Hen " + i).transform;
                hen.SetParent(pen, false);
                hen.localPosition = new Vector3(i * .1f, 0f, -1.4f);
                if (models.Spawn("Animals/animal-chick", hen, Vector3.zero, 180f, .42f) == null)
                {
                    var head = new GameObject("Hen head").transform;
                    head.SetParent(hen, false);
                    head.localPosition = new Vector3(0, .3f, -.16f);
                    s.Ball("Hen body", Vector3.zero, new Vector3(.3f, .26f, .34f), i % 2 == 0 ? p.White : p.Hat, hen);
                    s.Ball("Hen head", new Vector3(0, .1f, -.08f), new Vector3(.15f, .16f, .15f), p.Ivory, head);
                    s.Cone("Hen beak", new Vector3(0, .09f, -.18f), new Vector3(.07f, .12f, .07f), p.Gold, head).localRotation = EulerX(90f);
                    s.Diamond("Hen comb", new Vector3(0, .2f, -.04f), new Vector3(.06f, .1f, .04f), p.Flower, head);
                    s.Diamond("Hen tail", new Vector3(0, .12f, .18f), new Vector3(.12f, .18f, .06f), p.Wood, hen);
                }
                chickens.Add(hen);
                chickenSeed[i] = i * 1.37f;
            }
        }

        private static Quaternion EulerX(float x) => Quaternion.Euler(x, 0f, 0f);

        // Review captures only: the tour shows every bed at harvest so the garden reads like the
        // reference garden. Normal play keeps the server's stage and never calls this.
        public void PreviewHarvest() { foreach (var bed in beds.Values) bed.Preview(); }

        private struct Rng
        {
            private uint state;
            public Rng(uint seed) { state = seed == 0 ? 1u : seed; }
            public float Next()
            {
                state = unchecked(state * 1664525u + 1013904223u);
                return (state >> 8) / 16777215f;
            }
            public float Range(float min, float max) => min + (max - min) * Next();
        }
    }

    // One bed's crop, swapped per stage by the server snapshot. Each bed grows a different crop
    // so the garden has six readable silhouettes.
    public sealed class CropView
    {
        public Vector2 Position { get; }
        private readonly Transform root;
        private readonly GameObject sprouts, growing, ready, selection;
        private string stage;
        private float pulse;
        private bool preview;

        public CropView(FarmShapes shapes, StorybookPalette p, Transform parent, Vector3 position, ProduceKind produce)
        {
            Position = new Vector2(position.x, position.z);
            root = new GameObject("Server-driven crop bed").transform;
            root.SetParent(parent, false);
            root.localPosition = position;
            sprouts = Group(root, "Planted sprouts");
            growing = Group(root, "Watered growing");
            ready = Group(root, "Ready produce");
            selection = Group(root, "Selected bed border");
            for (int i = 0; i < 3; i++)
            {
                var plant = new Vector3((i - 1) * .56f, .34f, i == 1 ? .24f : -.22f);
                Sprout(shapes, p, sprouts.transform, plant, .55f);
                Sprout(shapes, p, growing.transform, plant, .95f);
                Produce(shapes, p, produce, ready.transform, plant, 1f);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                shapes.Box("Selection edge", new Vector3(side * 1.07f, .13f, 0), new Vector3(.06f, .08f, 2.18f), p.Gold, selection.transform);
                shapes.Box("Selection edge", new Vector3(0, .13f, side * 1.07f), new Vector3(2.18f, .08f, .06f), p.Gold, selection.transform);
            }
            sprouts.SetActive(false); growing.SetActive(false); ready.SetActive(false); selection.SetActive(false);
        }

        private static GameObject Group(Transform parent, string name)
        {
            var group = new GameObject(name);
            group.transform.SetParent(parent, false);
            return group;
        }

        private static void Sprout(FarmShapes shapes, StorybookPalette p, Transform parent, Vector3 at, float scale)
        {
            for (int i = 0; i < 3; i++)
            {
                var leaf = shapes.Diamond("Seedling leaf",
                    at + new Vector3((i - 1) * .12f * scale, .18f * scale, (i % 2) * .06f) * 1f,
                    new Vector3(.26f, .16f, .1f) * scale, i == 1 ? p.LeafLight : p.LeafDeep, parent);
                leaf.localRotation = Quaternion.Euler(0, (i - 1) * 55f, (i - 1) * 18f);
            }
        }

        // The produce silhouettes: cabbage heads, carrot tops, pumpkins, tomatoes, turnips and
        // sunflowers. Cheap primitives only, so a full garden stays inside the triangle budget.
        private static void Produce(FarmShapes shapes, StorybookPalette p, ProduceKind kind, Transform parent, Vector3 at, float scale)
        {
            switch (kind)
            {
                case ProduceKind.Cabbage:
                    shapes.Ball("Cabbage heart", at + Vector3.up * .16f * scale, new Vector3(.34f, .3f, .34f) * scale, p.Leaf, parent);
                    shapes.Ball("Cabbage leaf", at + new Vector3(-.12f, .26f, .04f) * scale, new Vector3(.34f, .3f, .32f) * scale, p.LeafDeep, parent);
                    shapes.Ball("Cabbage leaf", at + new Vector3(.14f, .28f, -.05f) * scale, new Vector3(.3f, .28f, .3f) * scale, p.LeafLight, parent);
                    break;
                case ProduceKind.Carrot:
                    shapes.Cone("Carrot root", at + new Vector3(0, .2f, 0) * scale, new Vector3(.2f, .34f, .2f) * scale, p.Gold, parent)
                        .localRotation = Quaternion.Euler(180, 0, 0);
                    for (int i = 0; i < 4; i++)
                    {
                        var leaf = shapes.Diamond("Carrot top", at + new Vector3((i - 1.5f) * .07f, .52f, (i % 2) * .05f) * scale,
                            new Vector3(.09f, .42f, .06f) * scale, p.LeafLight, parent);
                        leaf.localRotation = Quaternion.Euler(0, i * 40f, (i - 1.5f) * 12f);
                    }
                    break;
                case ProduceKind.Pumpkin:
                    shapes.Ball("Pumpkin", at + Vector3.up * .2f * scale, new Vector3(.5f, .4f, .5f) * scale, p.Gold, parent);
                    for (int i = 0; i < 4; i++)
                        shapes.Diamond("Pumpkin rib", at + new Vector3(Mathf.Cos(i * Mathf.PI * 2f / 4f) * .24f, .2f,
                            Mathf.Sin(i * Mathf.PI * 2f / 4f) * .24f) * scale, new Vector3(.12f, .3f, .12f) * scale, p.Gold, parent);
                    shapes.Cylinder("Pumpkin stem", at + Vector3.up * .44f * scale, new Vector3(.07f, .12f, .07f) * scale, p.Moss, parent);
                    break;
                case ProduceKind.Tomato:
                    shapes.Beam("Tomato stake", at, at + Vector3.up * .8f * scale, .05f, p.Wood, parent);
                    for (int i = 0; i < 4; i++)
                        shapes.Ball("Tomato", at + new Vector3(Mathf.Cos(i * 1.9f) * .16f, .28f + (i % 2) * .24f, Mathf.Sin(i * 1.9f) * .16f) * scale,
                            Vector3.one * .26f * scale, p.Flower, parent);
                    shapes.Diamond("Tomato leaf", at + new Vector3(0, .62f, 0) * scale, new Vector3(.34f, .1f, .34f) * scale, p.Leaf, parent);
                    break;
                case ProduceKind.Turnip:
                    shapes.Ball("Turnip bulb", at + Vector3.up * .16f * scale, new Vector3(.36f, .32f, .36f) * scale, p.White, parent);
                    shapes.Ball("Turnip crown", at + Vector3.up * .3f * scale, new Vector3(.24f, .18f, .24f) * scale, p.Flower, parent);
                    for (int i = 0; i < 3; i++)
                    {
                        var leaf = shapes.Diamond("Turnip leaf", at + new Vector3((i - 1) * .1f, .5f, (i % 2) * .06f) * scale,
                            new Vector3(.14f, .38f, .08f) * scale, p.Leaf, parent);
                        leaf.localRotation = Quaternion.Euler(0, i * 60f, (i - 1) * 20f);
                    }
                    break;
                default:
                    shapes.Beam("Sunflower stalk", at, at + Vector3.up * 1.05f * scale, .07f, p.Leaf, parent);
                    for (int i = 0; i < 2; i++)
                        shapes.Diamond("Sunflower leaf", at + new Vector3(i == 0 ? -.16f : .16f, .42f, 0) * scale,
                            new Vector3(.3f, .05f, .2f) * scale, p.LeafDeep, parent);
                    shapes.Cylinder("Sunflower disc", at + Vector3.up * 1.05f * scale, new Vector3(.34f, .1f, .34f) * scale, p.Gold, parent)
                        .localRotation = Quaternion.Euler(28, 0, 0);
                    for (int i = 0; i < 8; i++)
                    {
                        float angle = i * Mathf.PI * 2f / 8f;
                        shapes.Diamond("Sunflower petal", at + new Vector3(Mathf.Cos(angle) * .24f, 1.05f + Mathf.Sin(angle) * .05f,
                            Mathf.Sin(angle) * .2f + .04f) * scale, new Vector3(.18f, .05f, .1f) * scale, p.Gold, parent);
                    }
                    shapes.Diamond("Sunflower heart", at + Vector3.up * 1.08f * scale, new Vector3(.16f, .07f, .16f) * scale, p.Dark, parent);
                    break;
            }
        }

        public void Preview()
        {
            if (preview) return;
            preview = true;
            sprouts.SetActive(false); growing.SetActive(false); ready.SetActive(true);
        }

        public void Apply(PlotSnapshot plot, bool selected)
        {
            if (preview) { if (selection.activeSelf != selected) selection.SetActive(selected); return; }
            string next = plot?.stage ?? "empty";
            if (next != stage)
            {
                stage = next; sprouts.SetActive(stage == "planted"); growing.SetActive(stage == "watered"); ready.SetActive(stage == "ready");
            }
            if (selection.activeSelf != selected) selection.SetActive(selected);
        }

        public void Pulse() { pulse = .55f; }

        public void Tick(float dt)
        {
            if (pulse <= 0) return;
            pulse = Mathf.Max(0, pulse - dt); root.localScale = Vector3.one * (1f + Mathf.Sin(pulse / .55f * Mathf.PI) * .1f);
        }
    }
}
