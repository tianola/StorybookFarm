using System.Collections.Generic;
using UnityEngine;

namespace StorybookFarm.Client
{
    // A small world-space label above a character. Emotes are pure presentation: the server says
    // who played what and when, and the bubble lives exactly as long as that timestamp allows.
    public sealed class EmoteBubble
    {
        private static readonly Dictionary<string, string> Lines = new Dictionary<string, string>
        {
            { "wave", "waves" }, { "bow", "bows" }, { "cheer", "cheers" },
            { "dance", "dances" }, { "laugh", "laughs" }, { "shrug", "shrugs" }
        };

        private readonly Transform transform;
        private readonly TextMesh text;
        private double untilUnixMs;

        public EmoteBubble(Transform parent, string name)
        {
            var go = new GameObject("Emote " + name);
            go.transform.SetParent(parent, false);
            text = go.AddComponent<TextMesh>();
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.font = font;
            text.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            text.fontSize = 52;
            text.characterSize = .075f;
            text.anchor = TextAnchor.LowerCenter;
            text.alignment = TextAlignment.Center;
            text.color = new Color(1f, .98f, .90f, 1f);
            transform = go.transform;
            go.SetActive(false);
        }

        public static string Line(string emoteId) =>
            emoteId != null && Lines.TryGetValue(emoteId, out var verb) ? verb : "moves";

        public void Show(string emoteId, Vector3 position, long nowUnixMs, int seconds)
        {
            text.text = Line(emoteId);
            transform.position = position;
            untilUnixMs = nowUnixMs + seconds * 1000.0;
            if (!transform.gameObject.activeSelf) transform.gameObject.SetActive(true);
        }

        public void Tick(Vector3 position, long nowUnixMs)
        {
            if (!transform.gameObject.activeSelf) return;
            // Follow the character while the bubble is up, then drop it.
            transform.position = position;
            if (nowUnixMs > untilUnixMs) transform.gameObject.SetActive(false);
        }

        public void Dispose()
        {
            if (transform != null) Object.Destroy(transform.gameObject);
        }
    }
}
