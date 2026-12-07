using UnityEngine;
using UnityEngine.UI;

namespace StorybookFarm.Client
{
    // The play HUD. Every plate answers one question the player has while walking around:
    //   top-left   how am I?            health first, then the four needs
    //   top-centre where am I, what do I have, what am I doing   place, purse, goal
    //   top-right  when is it, where do I go    clock, menu and sound, the four screens
    //   bottom     what can I do right now      prompt, quick actions, status, toast
    //   corners    thumbs                       joystick left, Act and its options right
    // Plates that have nothing to say (no target, no goal, no mode, no log line) are not drawn.
    public sealed partial class FarmUi
    {
        private GameObject modePlate, statusPlate;
        private readonly Text[] walletTexts = new Text[3];
        private Image toolBuildImage;

        private static Vector2 Edge(Vector2 anchor, Vector2 size, float marginX, float marginY) => new Vector2(
            anchor.x < .5f ? marginX + size.x * .5f : anchor.x > .5f ? -(marginX + size.x * .5f) : 0f,
            anchor.y < .5f ? marginY + size.y * .5f : -(marginY + size.y * .5f));

        // Light text with a hard 1 px shadow, readable on grass, sand and snow alike.
        private static Text Lit(Text text)
        {
            var shadow = text.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, .85f); shadow.effectDistance = new Vector2(1f, -1f);
            return text;
        }

        private void BuildHud(Transform root)
        {
            var topLeft = new Vector2(0f, 1f); var topRight = new Vector2(1f, 1f);
            var topMid = new Vector2(.5f, 1f); var bottomMid = new Vector2(.5f, 0f);

            Survival(root);

            // Place name: small, top-centre, so the middle of the screen stays the world.
            var place = Pill("Place card", root, topMid, new Vector2(250, 28), new Vector2(0, -26), HudPlate);
            zoneText = Lit(Caption(place, "Storybook Valley", 16, HudInk, TextAnchor.MiddleCenter, 8, 8));
            zoneText.fontStyle = FontStyle.Bold;

            // Purse sits with the clock, top-right, where Stardew keeps its gold.
            var chipIcons = new[] { UiArt.Icon.Coin, UiArt.Icon.Seed, UiArt.Icon.Apple };
            var chipTints = new[] { new Color(1f, .82f, .30f), new Color(.60f, .86f, .40f), new Color(.92f, .36f, .30f) };
            for (int i = 0; i < 3; i++)
            {
                var chipPlate = Pill("Wallet chip " + i, root, topRight, new Vector2(60, 22), new Vector2(-109 + (i - 1) * 65, -71), HudPlate);
                var icon = new GameObject("Icon").AddComponent<Image>();
                icon.rectTransform.SetParent(chipPlate.transform, false);
                icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(0f, .5f);
                icon.rectTransform.sizeDelta = new Vector2(14, 14); icon.rectTransform.anchoredPosition = new Vector2(12, 0);
                icon.sprite = UiArt.IconSprite(chipIcons[i]); icon.color = chipTints[i]; icon.raycastTarget = false;
                walletTexts[i] = Lit(Caption(chipPlate, "", 14, HudInk, TextAnchor.MiddleCenter, 22, 4));
                walletTexts[i].fontStyle = FontStyle.Bold;
            }
            inventoryText = walletTexts[0];

            // Quest tracker, right edge below the tiles (the MMO / Stardew habit): small, wrapped,
            // and out of the middle of the screen.
            goalPlate = Pill("Goal plate", root, topRight, new Vector2(190, 64), new Vector2(-109, -294), HudPlate);
            goalText = Lit(Caption(goalPlate, "", 13, HudInk, TextAnchor.MiddleLeft, 8, 8));
            goalText.resizeTextForBestFit = true; goalText.resizeTextMinSize = 10; goalText.resizeTextMaxSize = 13;
            goalText.horizontalOverflow = HorizontalWrapMode.Wrap; goalText.verticalOverflow = VerticalWrapMode.Truncate;
            goalPlate.SetActive(false);

            modePlate = Pill("Mode plate", root, topRight, new Vector2(190, 34), new Vector2(-109, -347), Apricot);
            modeText = Caption(modePlate, "", 12, Ink, TextAnchor.MiddleLeft, 8, 8);
            modeText.resizeTextForBestFit = true; modeText.resizeTextMinSize = 10; modeText.resizeTextMaxSize = 12;
            modeText.horizontalOverflow = HorizontalWrapMode.Wrap; modeText.verticalOverflow = VerticalWrapMode.Truncate;
            modePlate.SetActive(false);

            // Clock: the time is the headline, the season's farming rule is the footnote.
            var clock = Pill("Clock plate", root, topRight, new Vector2(190, 44), Edge(topRight, new Vector2(190, 44), 14, 12), HudPlate);
            clockText = Lit(Caption(clock, "", 14, HudInk, TextAnchor.MiddleLeft, 10, 18));
            clockText.supportRichText = true;
            // One square says the line to the valley is alive. Nothing else on screen repeats it.
            var dot = Pill("Connection dot", clock.transform, topRight, new Vector2(8, 8), new Vector2(-9, -9), Moss);
            connImage = dot.GetComponent<Image>();
            connText = Text(dot, "", 12, Ink);
            connText.gameObject.SetActive(false);

            ActionButtons(root);
            Joystick(root);
            Quicks(root);

            // Bottom stack, nearest the player's thumbs first: status log, quick actions,
            // what the cursor is pointing at, and the toast for the action just taken.
            var status = Pill("Status", root, bottomMid, new Vector2(440, 22), new Vector2(0, 12), HudPlate);
            statusPlate = status;
            statusText = Lit(Text(status, "", 13, HudInk));
            ((RectTransform)statusText.transform).sizeDelta = new Vector2(424, 20);
            status.SetActive(false);
            targetPlate = Pill("Prompt", root, bottomMid, new Vector2(380, 28), new Vector2(0, 118), HudPlate);
            targetText = Lit(Text(targetPlate, "", 16, HudInk));
            ((RectTransform)targetText.transform).sizeDelta = new Vector2(364, 26);
            targetPlate.SetActive(false);
            var feedback = Pill("Action feedback", root, bottomMid, new Vector2(460, 34), new Vector2(0, 154), HudPlate);
            feedbackText = Lit(Text(feedback, "", 17, HudInk));
            feedback.SetActive(false);
        }

        private void Survival(Transform parent)
        {
            var bottomMid = new Vector2(.5f, 0f);
            // Minecraft's rule: the body sits just above the action bar, centred. Ten pixel hearts on the left,
            // the four needs as icon + bar on the right.
            var empty = new GameObject("Hearts empty").AddComponent<Image>();
            empty.rectTransform.SetParent(parent, false);
            empty.rectTransform.anchorMin = empty.rectTransform.anchorMax = bottomMid; empty.rectTransform.pivot = new Vector2(0f, .5f);
            empty.rectTransform.sizeDelta = new Vector2(200, 18); empty.rectTransform.anchoredPosition = new Vector2(-246, 86);
            empty.sprite = UiArt.HeartStrip(false); empty.raycastTarget = false;
            var fill = new GameObject("Hearts full").AddComponent<Image>();
            fill.rectTransform.SetParent(empty.rectTransform, false);
            fill.rectTransform.anchorMin = Vector2.zero; fill.rectTransform.anchorMax = Vector2.one;
            fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
            fill.sprite = UiArt.HeartStrip(true); fill.raycastTarget = false;
            fill.type = Image.Type.Filled; fill.fillMethod = Image.FillMethod.Horizontal; fill.fillAmount = 1f;
            var number = Lit(Text(empty.gameObject, "100", 14, HudInk));
            number.fontStyle = FontStyle.Bold; number.alignment = TextAnchor.MiddleLeft;
            var nr = number.rectTransform;
            nr.anchorMin = nr.anchorMax = new Vector2(1f, .5f); nr.pivot = new Vector2(0f, .5f);
            nr.sizeDelta = new Vector2(34, 20); nr.anchoredPosition = new Vector2(6, 0);
            survivalFills[4] = fill; survivalLabels[4] = number;

            var colors = new[]
            {
                new Color(.96f, .66f, .24f), new Color(.30f, .62f, .92f), new Color(.70f, .52f, .90f), new Color(.38f, .78f, .52f)
            };
            var labels = new[] { "Hunger", "Thirst", "Rest", "Clean" };
            var icons = new[] { UiArt.Icon.Drumstick, UiArt.Icon.Drop, UiArt.Icon.Rest, UiArt.Icon.Clean };
            for (int i = 0; i < 4; i++) Bar(parent, labels[i], i, colors[i], icons[i]);
        }

        private void Bar(Transform parent, string label, int index, Color color, UiArt.Icon iconKind)
        {
            var bottomMid = new Vector2(.5f, 0f);
            var icon = new GameObject(label + " icon").AddComponent<Image>();
            icon.rectTransform.SetParent(parent, false);
            icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = bottomMid; icon.rectTransform.pivot = new Vector2(0f, .5f);
            icon.rectTransform.sizeDelta = new Vector2(16, 16);
            icon.rectTransform.anchoredPosition = new Vector2(4 + index * 62, 86);
            icon.sprite = UiArt.IconSprite(iconKind); icon.color = HudInk; icon.raycastTarget = false;
            var shadow = icon.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, .85f); shadow.effectDistance = new Vector2(1f, -1f);
            var name = Text(icon.gameObject, label, 10, HudInk); name.enabled = false;
            var track = new GameObject("Track").AddComponent<Image>();
            track.rectTransform.SetParent(icon.rectTransform, false);
            track.rectTransform.anchorMin = track.rectTransform.anchorMax = new Vector2(1f, .5f);
            track.rectTransform.pivot = new Vector2(0f, .5f);
            track.rectTransform.sizeDelta = new Vector2(38, 8); track.rectTransform.anchoredPosition = new Vector2(3, 0);
            track.color = new Color(0f, 0f, 0f, .7f); track.raycastTarget = false;
            var fillImage = new GameObject("Fill").AddComponent<Image>();
            fillImage.rectTransform.SetParent(track.rectTransform, false);
            fillImage.rectTransform.anchorMin = Vector2.zero; fillImage.rectTransform.anchorMax = Vector2.one;
            fillImage.rectTransform.offsetMin = new Vector2(1, 1); fillImage.rectTransform.offsetMax = new Vector2(-1, -1);
            fillImage.sprite = UiArt.Square(); fillImage.color = color; fillImage.raycastTarget = false;
            fillImage.type = Image.Type.Filled; fillImage.fillMethod = Image.FillMethod.Horizontal; fillImage.fillAmount = 1f;
            survivalFills[index] = fillImage; survivalLabels[index] = name;
        }

        private void Joystick(Transform parent)
        {
            joystickPad = Pill("Joystick pad", parent, new Vector2(0f, 0f), new Vector2(144, 144), new Vector2(92, 92),
                new Color(1f, .96f, .86f, .20f));
            joystickPad.GetComponent<Image>().sprite = circle; joystickPad.GetComponent<Image>().type = Image.Type.Simple;
            joystickPad.AddComponent<JoystickZone>();
            var handle = Pill("Stick", joystickPad.transform, new Vector2(.5f, .5f), new Vector2(60, 60), Vector2.zero,
                new Color(.96f, .70f, .34f, .85f));
            handle.GetComponent<Image>().sprite = circle; handle.GetComponent<Image>().type = Image.Type.Simple;
            joystickPad.GetComponent<JoystickZone>().Handle = (RectTransform)handle.transform;
        }

        // Four verbs for the body, grouped in one row above the status log. Ride and PvP are
        // modes, so they sit at the far end away from Eat and Heal, which are taps in a hurry.
        private void Quicks(Transform parent)
        {
            var specs = new[] { "Eat", "Heal", "PvP", "Ride" };
            var actions = new[] { "eatBest", "heal", "togglePvp", "mount" };
            var slots = new[] { -123f, -41f, 123f, 41f };
            for (int i = 0; i < 4; i++)
            {
                var button = Button(specs[i], parent, new Vector2(.5f, 0f), new Vector2(78, 32),
                    new Vector2(slots[i], 52), HudPlate, 15, out var label, out _);
                Lit(label);
                var action = actions[i];
                button.onClick.AddListener(() => RaiseQuick(action));
                quickButtons[i] = button; quickLabels[i] = label;
            }
        }

        private void ActionButtons(Transform parent)
        {
            var bottomRight = new Vector2(1f, 0f);
            actButton = Button("Act", parent, bottomRight, new Vector2(150, 56), Edge(bottomRight, new Vector2(150, 56), 14, 16),
                Apricot, 18, out actLabel, out actImage);
            actButton.onClick.AddListener(() => RaisePrimary());
            FitLabel(actLabel, 18);
            for (int i = 0; i < 4; i++)
            {
                var index = i;
                var pos = Edge(bottomRight, new Vector2(150, 34), 14, 16 + 56 + 6 + i * 38);
                var button = Button("Context", parent, bottomRight, new Vector2(150, 34), pos, HudPlate, 14, out var label, out _);
                Lit(label);
                button.onClick.AddListener(() =>
                {
                    if (contextActions[index] != null && ContextRequested != null) ContextRequested(contextActions[index]);
                });
                FitLabel(label, 14);
                contextButtons[i] = button; contextLabels[i] = label;
                button.gameObject.SetActive(false);
            }

            // Six tiles in a 2 x 3 grid under the clock: icon, name and key on each.
            var topRight = new Vector2(1f, 1f);
            var tile = new Vector2(52, 52);
            Vector2 At(int col, int row) => new Vector2(-(14 + 26 + (1 - col) * 56), -(88 + 26 + row * 56));
            ToolButton("Map", "M", UiArt.Icon.Map, parent, topRight, tile, At(0, 0), out _)
                .onClick.AddListener(() => ToggleMap());
            journalButton = ToolButton("Journal", "J", UiArt.Icon.Journal, parent, topRight, tile, At(1, 0), out _);
            journalButton.onClick.AddListener(() => ToggleBag());
            farmBuildButton = ToolButton("Build", "B", UiArt.Icon.Build, parent, topRight, tile, At(0, 1), out _);
            farmBuildButton.onClick.AddListener(() => FarmBuildModeRequested?.Invoke());
            toolBuildImage = farmBuildButton.GetComponent<Image>();
            BuildPropertyButton(parent, At(1, 1), tile);
            leaveButton = ToolButton("Menu", "", UiArt.Icon.Menu, parent, topRight, tile, At(0, 2), out _);
            var sound = ToolButton("Sound on", "", UiArt.Icon.Speaker, parent, topRight, tile, At(1, 2), out soundLabel);
            sound.onClick.AddListener(() => { if (MuteRequested != null) MuteRequested(); });
        }

        // A long offer ("E: Buy the cabin (400 coins)") shrinks and wraps inside its button instead of
        // spilling past both edges of the screen.
        private static void FitLabel(Text text, int maxSize)
        {
            var rt = text.rectTransform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(10, 2); rt.offsetMax = new Vector2(-10, -2);
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 11; text.resizeTextMaxSize = maxSize;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
        }

        private Button ToolButton(string label, string key, UiArt.Icon icon, Transform parent, Vector2 anchor, Vector2 size, Vector2 pos, out Text text)
        {
            var button = Button(label, parent, anchor, size, pos, HudPlate, 10, out text, out _);
            Lit(text);
            var rt = text.rectTransform;
            rt.anchorMin = new Vector2(0f, 0f); rt.anchorMax = new Vector2(1f, 0f);
            rt.offsetMin = new Vector2(0, 4); rt.offsetMax = new Vector2(0, 16);
            text.fontStyle = FontStyle.Bold;
            var glyph = new GameObject("Icon").AddComponent<Image>();
            glyph.rectTransform.SetParent(button.transform, false);
            glyph.rectTransform.anchorMin = glyph.rectTransform.anchorMax = new Vector2(.5f, 1f);
            glyph.rectTransform.sizeDelta = new Vector2(24, 24); glyph.rectTransform.anchoredPosition = new Vector2(0, -19);
            glyph.sprite = UiArt.IconSprite(icon); glyph.color = HudInk; glyph.raycastTarget = false;
            if (!string.IsNullOrEmpty(key))
            {
                var keyText = Lit(Text(button.gameObject, key, 10, new Color(HudInk.r, HudInk.g, HudInk.b, .7f)));
                keyText.fontStyle = FontStyle.Bold;
                var kr = keyText.rectTransform;
                kr.anchorMin = kr.anchorMax = Vector2.one; kr.sizeDelta = new Vector2(14, 12); kr.anchoredPosition = new Vector2(-8, -8);
            }
            return button;
        }

        // Button fill and label colour change together, so a lit button never keeps a label
        // that was chosen for its resting colour.
        private static void Recolor(Image image, Color color)
        {
            image.color = color;
            var label = image.GetComponentInChildren<Text>();
            if (label != null) label.color = TextOn(color);
        }

        private static Color TextOn(Color fill) =>
            fill.r * .2126f + fill.g * .7152f + fill.b * .0722f > .5f ? Ink : Color.white;

        private Text Caption(GameObject parent, string value, int size, Color color, TextAnchor align, float padLeft, float padRight)
        {
            var text = Text(parent, value, size, color);
            var rt = text.rectTransform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padLeft, 0); rt.offsetMax = new Vector2(-padRight, 0);
            text.alignment = align;
            return text;
        }

        private void SetWallet(string line)
        {
            if (string.IsNullOrEmpty(line) || line == lastInventory) return;
            lastInventory = line;
            var parts = line.Split(new[] { " / " }, System.StringSplitOptions.None);
            for (int i = 0; i < walletTexts.Length; i++)
                if (walletTexts[i] != null) walletTexts[i].text = i < parts.Length ? parts[i].Substring(parts[i].LastIndexOf(' ') + 1) : "";
        }

        private void ShowIf(GameObject plate, bool visible)
        {
            if (plate != null && plate.activeSelf != visible) plate.SetActive(visible);
        }

        private void SetClockLine(string line)
        {
            if (line == null) return;
            var cut = line.IndexOf('\n');
            var styled = cut < 0 ? "<b>" + line + "</b>" :
                "<b>" + line.Substring(0, cut) + "</b>\n<size=14>" + line.Substring(cut + 1) + "</size>";
            Set(ref lastClock, clockText, styled);
        }

        private void SetVitalLabel(int index, string name, float value)
        {
            var rounded = Mathf.RoundToInt(value);
            if (index == 4) { survivalLabels[4].text = rounded.ToString(); return; }
            // A low need turns its name clay-red; the bar itself is the number.
            survivalLabels[index].text = name;
            survivalLabels[index].transform.parent.GetComponent<Image>().color = rounded < 25 ? new Color(1f, .45f, .38f) : HudInk;
        }
    }
}
