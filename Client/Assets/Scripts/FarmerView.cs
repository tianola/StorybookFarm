using UnityEngine;
using StorybookFarm.Client.World;
using StorybookFarm.Protocol;

namespace StorybookFarm.Client
{
    // One rounded storybook farmer: head, hair, straw hat, overalls, boots.
    // Built from shared FarmShapes meshes + atlas materials; ~13 small renderers per farmer.
    public sealed class FarmerView
    {
        private readonly Transform root, shoulderLeft, shoulderRight, hipLeft, hipRight;
        private GameObject farmerKit, villagerKit, rangerKit, delverKit, anglerKit;
        public Transform Root => root;
        public RoleId Role { get; private set; } = RoleId.Farmer;

        public static FarmerView Create(FarmShapes s, StorybookPalette p, Transform parent, string who)
        {
            var holder = new GameObject("Farmer " + who).transform;
            holder.SetParent(parent, false);
            var v = new FarmerView(s, p, holder);
            return v;
        }

        private FarmerView(FarmShapes s, StorybookPalette p, Transform holder)
        {
            root = holder;
            // Chibi storybook proportions: the head is nearly half the silhouette, the body is a
            // chubby pear and the limbs are stubs, so the farmer reads as a toy from any distance
            // the diorama camera uses (GDD 1.6.1 revised for the chibi pass).
            holder.localScale = Vector3.one * BodyScale;
            s.Ball("Chubby torso", new Vector3(0, .84f, 0), new Vector3(.7f, .78f, .56f), p.Denim, holder);
            s.Ball("Linen shirt", new Vector3(0, 1.1f, -.02f), new Vector3(.62f, .46f, .5f), p.White, holder);
            s.Ball("Big round head", new Vector3(0, 1.42f, 0), new Vector3(.8f, .74f, .74f), p.Skin, holder);
            s.Ball("Chestnut hair", new Vector3(0, 1.57f, .12f), new Vector3(.78f, .56f, .72f), p.Hair, holder);
            s.Ball("Left cheek", new Vector3(-.21f, 1.36f, -.3f), Vector3.one * .13f, p.Flower, holder);
            s.Ball("Right cheek", new Vector3(.21f, 1.36f, -.3f), Vector3.one * .13f, p.Flower, holder);
            s.Ball("Left eye", new Vector3(-.16f, 1.5f, -.34f), Vector3.one * .1f, p.Dark, holder);
            s.Ball("Right eye", new Vector3(.16f, 1.5f, -.34f), Vector3.one * .1f, p.Dark, holder);
            s.Ball("Left eye glint", new Vector3(-.135f, 1.53f, -.4f), Vector3.one * .035f, p.White, holder);
            s.Ball("Right eye glint", new Vector3(.185f, 1.53f, -.4f), Vector3.one * .035f, p.White, holder);
            farmerKit = Kit("Farmer straw hat", holder);
            s.Cylinder("Straw hat brim", new Vector3(0, 1.8f, 0), new Vector3(1.12f, .07f, 1.12f), p.Hat, farmerKit.transform);
            s.Ball("Straw hat crown", new Vector3(0, 1.94f, 0), new Vector3(.6f, .38f, .6f), p.Hat, farmerKit.transform);
            shoulderLeft = Pivot("Arm L", new Vector3(-.43f, 1.06f, 0), holder);
            shoulderRight = Pivot("Arm R", new Vector3(.43f, 1.06f, 0), holder);
            s.Ball("Shoulder", Vector3.zero, Vector3.one * .24f, p.White, shoulderLeft);
            s.Ball("Shoulder", Vector3.zero, Vector3.one * .24f, p.White, shoulderRight);
            s.Box("Sleeve", new Vector3(0, -.2f, 0), new Vector3(.2f, .32f, .2f), p.Denim, shoulderLeft);
            s.Box("Sleeve", new Vector3(0, -.2f, 0), new Vector3(.2f, .32f, .2f), p.Denim, shoulderRight);
            s.Ball("Hand", new Vector3(0, -.42f, -.06f), Vector3.one * .24f, p.Skin, shoulderLeft);
            s.Ball("Hand", new Vector3(0, -.42f, -.06f), Vector3.one * .24f, p.Skin, shoulderRight);
            hipLeft = new GameObject("Hip L").transform; hipLeft.SetParent(holder, false); hipLeft.localPosition = new Vector3(-.17f, .4f, 0);
            hipRight = new GameObject("Hip R").transform; hipRight.SetParent(holder, false); hipRight.localPosition = new Vector3(.17f, .4f, 0);
            s.Box("Stubby leg", new Vector3(0, -.1f, 0), new Vector3(.26f, .3f, .26f), p.Denim, hipLeft);
            s.Box("Stubby leg", new Vector3(0, -.1f, 0), new Vector3(.26f, .3f, .26f), p.Denim, hipRight);
            s.Box("Chunky boot", new Vector3(0, -.28f, .07f), new Vector3(.3f, .17f, .36f), p.Hair, hipLeft);
            s.Box("Chunky boot", new Vector3(0, -.28f, .07f), new Vector3(.3f, .17f, .36f), p.Hair, hipRight);
            BuildRoles(s, p, holder);
            SetRole(RoleId.Farmer);
        }

        // Each biome hands the player a different character: same body, different silhouette,
        // hat and held tool, so a region change reads instantly without rebuilding the avatar.
        private void BuildRoles(FarmShapes s, StorybookPalette p, Transform holder)
        {
            villagerKit = Kit("Villager apron and basket", holder);
            s.Box("Villager apron", new Vector3(0, .72f, -.27f), new Vector3(.52f, .8f, .05f), p.Ivory, villagerKit.transform);
            s.Ball("Market basket", new Vector3(-.62f, .48f, -.08f), new Vector3(.44f, .34f, .44f), p.Wood, villagerKit.transform);
            s.Ball("Basket handle", new Vector3(-.62f, .72f, -.08f), new Vector3(.34f, .12f, .34f), p.Hair, villagerKit.transform);

            rangerKit = Kit("Ranger hood and bow", holder);
            s.Ball("Ranger hood", new Vector3(0, 1.58f, .08f), new Vector3(.76f, .56f, .72f), p.Leaf, rangerKit.transform);
            s.Ball("Ranger face", new Vector3(0, 1.5f, -.3f), new Vector3(.58f, .5f, .4f), p.Skin, rangerKit.transform);
            s.Ball("Hood eye L", new Vector3(-.15f, 1.56f, -.44f), Vector3.one * .09f, p.Dark, rangerKit.transform);
            s.Ball("Hood eye R", new Vector3(.15f, 1.56f, -.44f), Vector3.one * .09f, p.Dark, rangerKit.transform);
            s.Box("Ranger quiver", new Vector3(.26f, 1.05f, .32f), new Vector3(.22f, .7f, .22f), p.Wood, rangerKit.transform);
            s.Beam("Ranger bow", new Vector3(-.34f, .7f, -.12f), new Vector3(.3f, 1.42f, -.12f), .06f, p.Wood, rangerKit.transform);

            delverKit = Kit("Delver helmet and pick", holder);
            s.Ball("Delver helmet", new Vector3(0, 1.62f, .05f), new Vector3(.76f, .52f, .72f), p.Rock, delverKit.transform);
            s.Ball("Delver face", new Vector3(0, 1.48f, -.28f), new Vector3(.56f, .48f, .44f), p.Skin, delverKit.transform);
            s.Ball("Helmet eye L", new Vector3(-.14f, 1.52f, -.42f), Vector3.one * .08f, p.Dark, delverKit.transform);
            s.Ball("Helmet eye R", new Vector3(.14f, 1.52f, -.42f), Vector3.one * .08f, p.Dark, delverKit.transform);
            s.Ball("Helmet lamp", new Vector3(0, 1.68f, -.38f), Vector3.one * .18f, p.Gold, delverKit.transform);
            s.Beam("Pick handle", new Vector3(-.06f, 1.02f, -.24f), new Vector3(.06f, .1f, -.24f), .07f, p.Wood, delverKit.transform);
            s.Box("Pick head", new Vector3(0, .1f, -.24f), new Vector3(.62f, .12f, .12f), p.Rock, delverKit.transform);

            anglerKit = Kit("Angler hat and rod", holder);
            s.Cylinder("Angler wide brim", new Vector3(0, 1.78f, 0), new Vector3(1.24f, .06f, 1.24f), p.Water, anglerKit.transform);
            s.Ball("Angler hat crown", new Vector3(0, 1.92f, 0), new Vector3(.56f, .32f, .56f), p.Water, anglerKit.transform);
            s.Beam("Fishing rod", new Vector3(-.3f, .85f, -.1f), new Vector3(-.9f, 2.2f, -.9f), .05f, p.Wood, anglerKit.transform);
            s.Ball("Fishing float", new Vector3(-.9f, 2.2f, -.9f), Vector3.one * .12f, p.Flower, anglerKit.transform);
        }

        private static GameObject Kit(string name, Transform holder)
        {
            var kit = new GameObject(name);
            kit.transform.SetParent(holder, false);
            return kit;
        }

        public void SetRole(RoleId role)
        {
            Role = role;
            // The Wanderer keeps the farmer silhouette but loses the region-specific tools.
            farmerKit.SetActive(role == RoleId.Farmer || role == RoleId.Wanderer);
            villagerKit.SetActive(role == RoleId.Villager);
            // A shepherd keeps the ranger kit and an archaeologist the delver kit; the kit is
            // silhouette, the role is what the HUD and the region call you.
            rangerKit.SetActive(role == RoleId.Ranger || role == RoleId.Shepherd);
            delverKit.SetActive(role == RoleId.Delver || role == RoleId.Archaeologist);
            anglerKit.SetActive(role == RoleId.Angler);
        }

        private static Transform Pivot(string name, Vector3 pos, Transform parent)
        {
            // Animation pivot (shoulder/hip); limbs are added as children so rotations hinge here.
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localPosition = pos;
            return go.transform;
        }

        // pos in farm space; yaw in degrees; speed01 drives the walk. The gait is a two-beat
        // waddle: hips lead, shoulders counter, the body rises on the push-off and rolls into
        // the stride. At rest the same rig settles into a slow breath and a weight shift, so a
        // standing farmer never looks like a switched-off toy.
        public void SetPose(Vector2 pos, float yaw, float speed01, float time)
        {
            float walk = Mathf.Clamp01(speed01);
            float idle = 1f - walk;
            float gait = time * 8.6f;
            float step = Mathf.Sin(gait);
            float lift = Mathf.Abs(step);
            float breathe = Mathf.Sin(time * 1.65f);
            float shift = Mathf.Sin(time * .53f);

            root.position = new Vector3(
                pos.x + shift * .022f * idle,
                lift * .052f * walk + breathe * .012f * idle,
                pos.y);
            // Yaw from the controller, plus gait roll and a little lean into the direction of travel.
            root.localRotation = Quaternion.Euler(
                step * 2.8f * walk,
                yaw,
                step * 3.2f * walk + shift * 1.1f * idle);

            float swing = step * 34f * walk;
            float armSway = Mathf.Sin(gait + .55f) * 3.4f * walk;
            shoulderLeft.localEulerAngles = new Vector3(swing, 0, 9f + armSway + breathe * .8f * idle);
            shoulderRight.localEulerAngles = new Vector3(-swing, 0, -9f + armSway - breathe * .8f * idle);
            hipLeft.localEulerAngles = new Vector3(-swing, 0, 0);
            hipRight.localEulerAngles = new Vector3(swing, 0, 0);

            // Landing squash: the silhouette compresses briefly, then springs back.
            bump = Mathf.MoveTowards(bump, 0f, Time.deltaTime * 4.5f);
            float squash = 1f - bump * .055f;
            root.localScale = new Vector3(BodyScale / squash, BodyScale * squash, BodyScale / squash);
        }

        // One-shot squash on landing a step or a tool swing: the head and torso dip while the
        // boots stay planted, which is the cheapest way to make an impact read.
        public void Bump(float strength)
        {
            bump = Mathf.Clamp01(bump + strength);
        }

        private float bump;
        // Chibi storybook proportions: the head is nearly half the silhouette.
        private const float BodyScale = .64f;

        public void Destroy() { Object.Destroy(root.gameObject); }
    }

    // Pools farmer avatars for the local player and every remote in SnapshotStore.
    public sealed class FarmerCrowd
    {
        private readonly FarmShapes shapes; private readonly StorybookPalette palette; private readonly Transform root;
        private readonly System.Collections.Generic.Dictionary<string, FarmerView> remoteViews =
            new System.Collections.Generic.Dictionary<string, FarmerView>();
        private readonly System.Collections.Generic.List<string> scratch = new System.Collections.Generic.List<string>();
        public FarmerView Local { get; }

        public FarmerCrowd(FarmShapes shapes, StorybookPalette palette, Transform parent)
        {
            this.shapes = shapes; this.palette = palette; root = parent;
            Local = FarmerView.Create(shapes, palette, parent, "me");
        }

        public void SyncRemotes(SnapshotStore store)
        {
            scratch.Clear();
            foreach (var id in remoteViews.Keys) if (!store.Remotes.ContainsKey(id)) scratch.Add(id);
            foreach (var id in scratch) { remoteViews[id].Destroy(); remoteViews.Remove(id); }
            foreach (var id in store.Remotes.Keys)
                if (!remoteViews.ContainsKey(id)) remoteViews.Add(id, FarmerView.Create(shapes, palette, root, id));
        }

        public void PoseRemotes(SnapshotStore store, float time)
        {
            foreach (var pair in remoteViews)
                if (store.Remotes.TryGetValue(pair.Key, out var remote))
                    pair.Value.SetPose(remote.Position, remote.Yaw, .4f, time + pair.Key.GetHashCode() % 7);
        }
    }
}
