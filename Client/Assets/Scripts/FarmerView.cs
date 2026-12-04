using System.Collections.Generic;
using UnityEngine;
using StorybookFarm.Client.World;
using StorybookFarm.Protocol;

namespace StorybookFarm.Client
{
    // The player's avatar: a rigged Kenney character whose walk, run and idle come from its own
    // clips, with the tool of the current region in hand.
    //
    // Crossing into a region hands the player a different character, so the silhouette says where
    // they are before the HUD does. Rigs are built the first time a region asks for one and then
    // kept, so boot only pays for the homestead farmer.
    //
    // The primitive farmer is still here as the fallback. If the models fail to import, the valley
    // is playable with the chubby storybook figure it shipped with instead of an empty scene.
    public sealed class FarmerView
    {
        private readonly Transform root;
        private readonly ModelLibrary models;
        private readonly Dictionary<RoleId, CharacterRig> rigs = new Dictionary<RoleId, CharacterRig>();
        private CharacterRig rig;

        private readonly Transform shoulderLeft, shoulderRight, hipLeft, hipRight;
        private readonly Transform fallback;
        private GameObject farmerKit, villagerKit, rangerKit, delverKit, anglerKit;

        public Transform Root => root;
        public RoleId Role { get; private set; } = RoleId.Farmer;

        public static FarmerView Create(FarmShapes s, StorybookPalette p, Transform parent, string who,
            ModelLibrary models)
        {
            var holder = new GameObject("Farmer " + who).transform;
            holder.SetParent(parent, false);
            return new FarmerView(s, p, holder, models);
        }

        private FarmerView(FarmShapes s, StorybookPalette p, Transform holder, ModelLibrary library)
        {
            root = holder;
            models = library;
            if (models != null && models.Has(Model(RoleId.Farmer)))
            {
                SetRole(RoleId.Farmer);
                return;
            }

            // Chibi storybook proportions: the head is nearly half the silhouette, the body a
            // chubby pear and the limbs stubs, so the farmer reads as a toy from any distance the
            // diorama camera uses (GDD 1.6.1 revised for the chibi pass).
            fallback = new GameObject("Primitive farmer").transform;
            fallback.SetParent(holder, false);
            fallback.localScale = Vector3.one * BodyScale;
            var body = fallback;
            s.Ball("Chubby torso", new Vector3(0, .84f, 0), new Vector3(.7f, .78f, .56f), p.Denim, body);
            s.Ball("Linen shirt", new Vector3(0, 1.1f, -.02f), new Vector3(.62f, .46f, .5f), p.White, body);
            s.Ball("Big round head", new Vector3(0, 1.42f, 0), new Vector3(.8f, .74f, .74f), p.Skin, body);
            s.Ball("Chestnut hair", new Vector3(0, 1.57f, .12f), new Vector3(.78f, .56f, .72f), p.Hair, body);
            s.Ball("Left cheek", new Vector3(-.21f, 1.36f, -.3f), Vector3.one * .13f, p.Flower, body);
            s.Ball("Right cheek", new Vector3(.21f, 1.36f, -.3f), Vector3.one * .13f, p.Flower, body);
            s.Ball("Left eye", new Vector3(-.16f, 1.5f, -.34f), Vector3.one * .1f, p.Dark, body);
            s.Ball("Right eye", new Vector3(.16f, 1.5f, -.34f), Vector3.one * .1f, p.Dark, body);
            s.Ball("Left eye glint", new Vector3(-.135f, 1.53f, -.4f), Vector3.one * .035f, p.White, body);
            s.Ball("Right eye glint", new Vector3(.185f, 1.53f, -.4f), Vector3.one * .035f, p.White, body);
            farmerKit = Kit("Farmer straw hat", body);
            s.Cylinder("Straw hat brim", new Vector3(0, 1.8f, 0), new Vector3(1.12f, .07f, 1.12f), p.Hat, farmerKit.transform);
            s.Ball("Straw hat crown", new Vector3(0, 1.94f, 0), new Vector3(.6f, .38f, .6f), p.Hat, farmerKit.transform);
            shoulderLeft = Pivot("Arm L", new Vector3(-.43f, 1.06f, 0), body);
            shoulderRight = Pivot("Arm R", new Vector3(.43f, 1.06f, 0), body);
            s.Ball("Shoulder", Vector3.zero, Vector3.one * .24f, p.White, shoulderLeft);
            s.Ball("Shoulder", Vector3.zero, Vector3.one * .24f, p.White, shoulderRight);
            s.Box("Sleeve", new Vector3(0, -.2f, 0), new Vector3(.2f, .32f, .2f), p.Denim, shoulderLeft);
            s.Box("Sleeve", new Vector3(0, -.2f, 0), new Vector3(.2f, .32f, .2f), p.Denim, shoulderRight);
            s.Ball("Hand", new Vector3(0, -.42f, -.06f), Vector3.one * .24f, p.Skin, shoulderLeft);
            s.Ball("Hand", new Vector3(0, -.42f, -.06f), Vector3.one * .24f, p.Skin, shoulderRight);
            hipLeft = Pivot("Hip L", new Vector3(-.17f, .4f, 0), body);
            hipRight = Pivot("Hip R", new Vector3(.17f, .4f, 0), body);
            s.Box("Stubby leg", new Vector3(0, -.1f, 0), new Vector3(.26f, .3f, .26f), p.Denim, hipLeft);
            s.Box("Stubby leg", new Vector3(0, -.1f, 0), new Vector3(.26f, .3f, .26f), p.Denim, hipRight);
            s.Box("Chunky boot", new Vector3(0, -.28f, .07f), new Vector3(.3f, .17f, .36f), p.Hair, hipLeft);
            s.Box("Chunky boot", new Vector3(0, -.28f, .07f), new Vector3(.3f, .17f, .36f), p.Hair, hipRight);
            BuildRoles(s, p, body);
            SetRole(RoleId.Farmer);
        }

        // Each region hands the player a different character: a worker on the homestead, a hunter
        // in the wood, a diver's lamp underground. Same body language, different story.
        private static string Model(RoleId role)
        {
            switch (role)
            {
                case RoleId.Villager: return "Characters/character-female-a";
                case RoleId.Ranger: return "Characters/character-female-c";
                case RoleId.Shepherd: return "Characters/character-female-d";
                case RoleId.Delver: return "Characters/character-male-c";
                case RoleId.Archaeologist: return "Characters/character-male-f";
                case RoleId.Angler: return "Characters/character-male-e";
                case RoleId.Wanderer: return "Characters/character-male-a";
                case RoleId.Woodcutter: return "Characters/character-male-b";
                case RoleId.Trapper: return "Characters/character-female-f";
                case RoleId.Prospector: return "Characters/character-male-d";
                default: return "Characters/character-worker";
            }
        }

        // The tool in hand is the region's work: a hoe on the farm, a pick underground, a catch
        // on the coast. It is also the only prop the player sees of their own avatar up close.
        private static string Tool(RoleId role)
        {
            switch (role)
            {
                case RoleId.Villager: return "Survival/bucket";
                case RoleId.Ranger: return "Characters/weapon-bow";
                case RoleId.Shepherd: return "Characters/weapon-spear";
                case RoleId.Delver: return "Survival/tool-pickaxe";
                case RoleId.Archaeologist: return "Survival/tool-shovel";
                case RoleId.Angler: return "Survival/fish-large";
                case RoleId.Wanderer: return null;
                case RoleId.Woodcutter: return "Survival/tool-axe";
                case RoleId.Trapper: return "Survival/fish-large";
                case RoleId.Prospector: return "Survival/tool-pickaxe";
                default: return "Survival/tool-hoe";
            }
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
            if (fallback == null)
            {
                if (rig != null) rig.Root.gameObject.SetActive(false);
                if (!rigs.TryGetValue(role, out rig))
                {
                    rig = CharacterRig.Create(models, Model(role), root, Vector3.zero, Height);
                    if (rig != null && rig.Ready)
                    {
                        var tool = Tool(role);
                        // In the right hand, a little forward: the tool has to clear the body or
                        // the animation drags it through the hip on every stride.
                        if (tool != null) models.Spawn(tool, rig.Root, new Vector3(.32f, .52f, .14f), 0f, .62f);
                    }
                    rigs[role] = rig;
                }
                if (rig != null) rig.Root.gameObject.SetActive(true);
                return;
            }
            // The Wanderer keeps the farmer silhouette but loses the region-specific tools.
            farmerKit.SetActive(role == RoleId.Farmer || role == RoleId.Wanderer);
            villagerKit.SetActive(role == RoleId.Villager);
            // A shepherd keeps the ranger kit and an archaeologist the delver kit; the kit is
            // silhouette, the role is what the HUD and the region call you. The three new far
            // regions reuse the nearest existing kit the same way, in the primitive fallback
            // only - the real character path above gives each one its own model and tool.
            rangerKit.SetActive(role == RoleId.Ranger || role == RoleId.Shepherd || role == RoleId.Woodcutter);
            delverKit.SetActive(role == RoleId.Delver || role == RoleId.Archaeologist || role == RoleId.Prospector);
            anglerKit.SetActive(role == RoleId.Angler || role == RoleId.Trapper);
        }

        private static Transform Pivot(string name, Vector3 pos, Transform parent)
        {
            // Animation pivot (shoulder/hip); limbs are added as children so rotations hinge here.
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localPosition = pos;
            return go.transform;
        }

        // pos in farm space; yaw in degrees; speed01 drives the walk.
        //
        // With a rig the gait is the character's own clip set, so this only places the avatar and
        // tells the rig how fast it is travelling. The primitive fallback keeps its hand-built
        // two-beat waddle: hips lead, shoulders counter, the body rises on the push-off.
        public void SetPose(Vector2 pos, float yaw, float speed01, float time)
        {
            float walk = Mathf.Clamp01(speed01);
            if (fallback == null)
            {
                root.position = new Vector3(pos.x, 0f, pos.y);
                root.localRotation = Quaternion.Euler(0f, yaw, 0f);
                if (rig == null) return;
                float dt = Time.deltaTime;
                rig.Tick(dt);
                rig.Locomote(walk);
                // Weight on top of the clip: lean into a change of speed, bank into a turn.
                // A one-shot (harvest, swing) owns the body, so the lean relaxes under it.
                if (dt > .0001f)
                {
                    float accel = (walk - lastWalk) / dt;
                    float turn = Mathf.DeltaAngle(lastYaw, yaw) / dt;
                    bool free = !rig.Busy;
                    rig.Lean(free ? Mathf.Clamp(accel * 2.2f, -7f, 9f) : 0f,
                        free ? Mathf.Clamp(-turn * .02f * walk, -6f, 6f) : 0f, dt);
                }
                lastWalk = walk; lastYaw = yaw;
                return;
            }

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
            fallback.localScale = new Vector3(BodyScale / squash, BodyScale * squash, BodyScale / squash);
        }

        // The motion for a command the server accepted: reach down to harvest, kneel to plant,
        // tip the can to water, chop the hoe to break ground, swing at a beast. The primitive
        // farmer gets the one-shot squash at a matching strength instead.
        public void Perform(string action)
        {
            string clip; float strength;
            switch (action)
            {
                case "harvest": clip = CharacterRig.PickUp; strength = .9f; break;
                case "plant": clip = CharacterRig.Crouch; strength = .55f; break;
                case "buildPlot": clip = CharacterRig.Swing; strength = .75f; break;
                case "strike": clip = CharacterRig.Swing; strength = .8f; break;
                case "water": case "tend": clip = CharacterRig.Interact; strength = .55f; break;
                default: return;
            }
            if (fallback == null)
            {
                // Crouch is a held pose, not a one-shot: hold it just long enough to read.
                if (rig != null && rig.Ready) rig.PlayOnce(clip, clip == CharacterRig.Crouch ? .55f : 0f);
                return;
            }
            bump = Mathf.Clamp01(bump + strength);
        }

        // Remote players: the snapshot carries position, not input, so the gait comes from how
        // far the avatar actually moved. Standing remotes stand instead of walking on the spot.
        public void SetPoseFromMotion(Vector2 pos, float yaw, float time)
        {
            float dt = Time.deltaTime;
            float speed = hasLast && dt > .0001f ? (pos - lastPos).magnitude / dt : 0f;
            smoothSpeed = Mathf.Lerp(smoothSpeed, speed, 1f - Mathf.Exp(-8f * dt));
            lastPos = pos; hasLast = true;
            SetPose(pos, yaw, smoothSpeed / MoveSpeed, time);
        }

        private Vector2 lastPos; private bool hasLast; private float smoothSpeed;
        private float lastWalk, lastYaw;
        // Server/PlayerSession.Speed: full stick is 3.5 m/s.
        private const float MoveSpeed = 3.5f;

        private float bump;
        // Chibi storybook proportions: the head is nearly half the silhouette.
        private const float BodyScale = .64f;
        // GDD 1.6.1: the local farmer's full silhouette sits at 1.3-1.5 m so doors and props read
        // at the same scale whichever character the region hands over.
        private const float Height = 1.45f;

        public void Destroy() { Object.Destroy(root.gameObject); }
    }

    // Pools farmer avatars for the local player and every remote in SnapshotStore.
    public sealed class FarmerCrowd
    {
        private readonly FarmShapes shapes; private readonly StorybookPalette palette; private readonly Transform root;
        private readonly ModelLibrary models;
        private readonly System.Collections.Generic.Dictionary<string, FarmerView> remoteViews =
            new System.Collections.Generic.Dictionary<string, FarmerView>();
        private readonly System.Collections.Generic.List<string> scratch = new System.Collections.Generic.List<string>();
        public FarmerView Local { get; }

        public FarmerCrowd(FarmShapes shapes, StorybookPalette palette, Transform parent, ModelLibrary models)
        {
            this.shapes = shapes; this.palette = palette; this.models = models; root = parent;
            Local = FarmerView.Create(shapes, palette, parent, "me", models);
        }

        public void SyncRemotes(SnapshotStore store)
        {
            scratch.Clear();
            foreach (var id in remoteViews.Keys) if (!store.Remotes.ContainsKey(id)) scratch.Add(id);
            foreach (var id in scratch) { remoteViews[id].Destroy(); remoteViews.Remove(id); }
            foreach (var id in store.Remotes.Keys)
                if (!remoteViews.ContainsKey(id))
                    remoteViews.Add(id, FarmerView.Create(shapes, palette, root, id, models));
        }

        public void PoseRemotes(SnapshotStore store, float time)
        {
            foreach (var pair in remoteViews)
                if (store.Remotes.TryGetValue(pair.Key, out var remote))
                    pair.Value.SetPoseFromMotion(remote.Position, remote.Yaw, time + pair.Key.GetHashCode() % 7);
        }
    }
}
