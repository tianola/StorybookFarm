using System.Collections.Generic;
using UnityEngine;

namespace StorybookFarm.Client
{
    // A skinned character driven by its own legacy clips: idle and walk cross-fade from the
    // movement speed, one-shots layer on top for tool swings and emotes, and sleeping holds the
    // lie-down pose on its last frame instead of rotating the whole body by hand.
    //
    // Everything here is runtime: the clips come from the imported model, so there is no Animator
    // Controller asset to author and a character can be swapped by changing one id.
    public sealed class CharacterRig
    {
        // Logical names a caller asks for. The mini-characters kit and the KayKit adventurers
        // ship different clip names for the same motion ("walk" vs "Walking_A"), so the rig
        // resolves each logical name to whichever the character actually has once, at
        // construction, rather than every view needing to know which kit it is driving.
        public const string Idle = "idle";
        public const string Walk = "walk";
        public const string Run = "sprint";
        public const string Sit = "sit";
        public const string LieDown = "die";
        public const string PickUp = "pick-up";
        public const string Crouch = "crouch";
        public const string Swing = "attack-melee-right";
        public const string Interact = "interact-right";
        public const string Nod = "emote-yes";
        public const string Shake = "emote-no";

        private static readonly Dictionary<string, string[]> Aliases = new Dictionary<string, string[]>
        {
            { Idle, new[] { "idle", "Idle" } },
            { Walk, new[] { "walk", "Walking_A" } },
            { Run, new[] { "sprint", "Running_A" } },
            { LieDown, new[] { "die", "Death_A" } },
            { Crouch, new[] { "crouch", "PickUp" } },
            { PickUp, new[] { "pick-up", "PickUp" } },
            { Swing, new[] { "attack-melee-right", "1H_Melee_Attack_Chop" } },
            { Interact, new[] { "interact-right", "1H_Ranged_Shoot" } },
            { Nod, new[] { "emote-yes", "Cheer" } },
        };

        private readonly Dictionary<string, string> resolved = new Dictionary<string, string>();
        private readonly Animation animation;
        private readonly Transform root;
        private string oneShot;
        private float oneShotLeft;
        private bool lying;
        private readonly Quaternion rest;
        private float pitch, roll;

        public Transform Root => root;
        // False when the model or its clips are missing, which is the signal for a view to keep
        // its primitive build instead of showing an empty transform.
        public bool Ready => animation != null;

        public static CharacterRig Create(ModelLibrary models, string characterId, Transform parent,
            Vector3 position, float height)
        {
            var at = models.Spawn(characterId, parent, position, 0f, height);
            return at == null ? null : new CharacterRig(at, characterId);
        }

        private CharacterRig(Transform at, string characterId)
        {
            root = at;
            rest = at.localRotation;
            animation = at.GetComponent<Animation>() ?? at.GetComponentInChildren<Animation>();
            if (animation == null)
            {
                Debug.LogWarning("[StorybookFarm.Rig] " + characterId +
                    " imported without legacy clips; the villager will stand still");
                return;
            }
            animation.playAutomatically = false;
            animation.wrapMode = WrapMode.Loop;
            animation.cullingType = AnimationCullingType.BasedOnRenderers;
            foreach (var pair in Aliases)
                foreach (var candidate in pair.Value)
                    if (animation[candidate] != null) { resolved[pair.Key] = candidate; break; }
            Play(Resolve(Idle), WrapMode.Loop, 0f);
        }

        // The actual clip name for a logical one, on this character. A logical name with no
        // match at all (KayKit has no equivalent of a wheelchair "sit") returns unchanged, and
        // every caller already treats a missing state as a safe no-op.
        private string Resolve(string clip) => resolved.TryGetValue(clip, out var found) ? found : clip;

        // speed01: 0 standing, 1 at the run cap. The cross-fade is what stops the two-frame snap
        // between a standing villager and a walking one.
        public void Locomote(float speed01)
        {
            if (animation == null || lying) return;
            if (oneShotLeft > 0f) return;
            var clip = Resolve(speed01 < .06f ? Idle : speed01 < .62f ? Walk : Run);
            // Legacy walk cycles are authored at one pace; retiming them to the real speed keeps
            // the feet from sliding across the ground.
            var rate = clip == Resolve(Idle) ? 1f : Mathf.Lerp(.75f, 1.45f, Mathf.Clamp01(speed01));
            Play(clip, WrapMode.Loop, .18f);
            var state = animation[clip];
            if (state != null) state.speed = rate;
        }

        // A one-shot owns the body until it finishes, then locomotion takes over again.
        public void PlayOnce(string clip, float holdSeconds = 0f)
        {
            if (animation == null || lying) return;
            clip = Resolve(clip);
            var state = animation[clip];
            if (state == null) return;
            oneShot = clip;
            oneShotLeft = holdSeconds > 0f ? holdSeconds : state.length;
            Play(clip, WrapMode.Once, .08f);
        }

        // Asleep holds the lie-down pose on its final frame, so a villager in a bedroll reads as
        // resting rather than as a toppled standing model.
        public void SetSleeping(bool value)
        {
            if (animation == null || lying == value) return;
            lying = value;
            if (value)
            {
                oneShotLeft = 0f;
                var clip = Resolve(LieDown);
                var state = animation[clip];
                if (state == null) { lying = false; return; }
                Play(clip, WrapMode.ClampForever, .25f);
                state.speed = 1f;
            }
            else Play(Resolve(Idle), WrapMode.Loop, .2f);
        }

        public void Tick(float dt)
        {
            if (oneShotLeft <= 0f) return;
            oneShotLeft -= dt;
            if (oneShotLeft <= 0f) oneShot = null;
        }

        // Body lean layered over the clips: pitch into acceleration (forward on a push-off, back
        // when braking) and roll into a turn, so a stop or a sharp corner shows weight instead
        // of the walk cycle carrying on unchanged. Degrees, eased so a noisy speed cannot jitter.
        public void Lean(float pitchDeg, float rollDeg, float dt)
        {
            if (root == null) return;
            float k = 1f - Mathf.Exp(-10f * dt);
            pitch = Mathf.Lerp(pitch, lying ? 0f : pitchDeg, k);
            roll = Mathf.Lerp(roll, lying ? 0f : rollDeg, k);
            root.localRotation = rest * Quaternion.Euler(pitch, 0f, roll);
        }

        public bool Busy => oneShotLeft > 0f;
        public string Current => oneShot;

        private void Play(string clip, WrapMode wrap, float fade)
        {
            var state = animation[clip];
            if (state == null) return;
            state.wrapMode = wrap;
            state.speed = 1f;
            if (fade > 0f) animation.CrossFade(clip, fade);
            else animation.Play(clip);
        }
    }
}
