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

        private void BuildHud(Transform root)
        {
            var topLeft = new Vector2(0f, 1f); var topRight = new Vector2(1f, 1f);
            var topMid = new Vector2(.5f, 1f); var bottomMid = new Vector2(.5f, 0f);

            Survival(root);

            // A hanging sign names the place; the purse sits under it as three painted tokens.
            for (int r = -1; r <= 1; r += 2)
            {
                var rope = new GameObject("Rope").AddComponent<Image>();
                rope.rectTransform.SetParent(root, false);
                rope.rectTransform.anchorMin = rope.rectTransform.anchorMax = topMid;
                rope.rectTransform.sizeDelta = new Vector2(4, 22); rope.rectTransform.anchoredPosition = new Vector2(r * 128, -11);
                rope.color = new Color(.38f, .27f, .17f); rope.raycastTarget = false;
            }
            var place = Pill("Place card", root, topMid, new Vector2(336, 40), new Vector2(0, -34), Panel);
            zoneText = Caption(place, "Storybook Valley", 19, Ink, TextAnchor.MiddleCenter, 12, 12);
            zoneText.fontStyle = FontStyle.Bold;
            var chipTints = new[] { new Color(1f, .86f, .52f), new Color(.80f, .88f, .64f), new Color(.94f, .76f, .58f) };
            var chipIcons = new[] { UiArt.Icon.Coin, UiArt.Icon.Seed, UiArt.Icon.Apple };
            for (int i = 0; i < 3; i++)
            {
                var chipPlate = Pill("Wallet chip " + i, root, topMid, new Vector2(104, 32), new Vector2((i - 1) * 110, -78), chipTints[i]);
                var icon = new GameObject("Icon").AddComponent<Image>();
                icon.rectTransform.SetParent(chipPlate.transform, false);
                icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(0f, .5f);
                icon.rectTransform.sizeDelta = new Vector2(22, 22); icon.rectTransform.anchoredPosition = new Vector2(20, 0);
                icon.sprite = UiArt.IconSprite(chipIcons[i]); icon.color = Ink; icon.raycastTarget = false;
                walletTexts[i] = Caption(chipPlate, "", 17, Ink, TextAnchor.MiddleCenter, 36, 8);
                walletTexts[i].fontStyle = FontStyle.Bold;
            }
            inventoryText = walletTexts[0];

            goalPlate = Pill("Goal plate", root, topMid, new Vector2(520, 34), new Vector2(0, -119), PanelSoft);
            goalText = Text(goalPlate, "", 15, Ink);
            ((RectTransform)goalText.transform).sizeDelta = new Vector2(496, 30);
            goalPlate.SetActive(false);

            modePlate = Pill("Mode plate", root, topMid, new Vector2(560, 32), new Vector2(0, -168), Apricot);
            modeText = Text(modePlate, "", 15, Ink);
            ((RectTransform)modeText.transform).sizeDelta = new Vector2(540, 28);
            modePlate.SetActive(false);

            // Clock: the time is the headline, the season's farming rule is the footnote.
            var clock = Pill("Clock plate", root, topRight, new Vector2(248, 58), Edge(topRight, new Vector2(248, 58), 22, 18), Panel);
            clockText = Caption(clock, "", 15, Ink, TextAnchor.MiddleLeft, 14, 24);
            clockText.supportRichText = true;
            // One dot says the line to the valley is alive. Nothing else on screen repeats it.
            var dot = Pill("Connection dot", clock.transform, topRight, new Vector2(14, 14), new Vector2(-14, -14), Moss);
            dot.GetComponent<Image>().sprite = circle; dot.GetComponent<Image>().type = Image.Type.Simple;
            connImage = dot.GetComponent<Image>();
            connText = Text(dot, "", 12, Ink);
            connText.gameObject.SetActive(false);

            ActionButtons(root);
            Joystick(root);
            Quicks(root);

            // Bottom stack, nearest the player's thumbs first: status log, quick actions,
            // what the cursor is pointing at, and the toast for the action just taken.
            var status = Pill("Status", root, bottomMid, new Vector2(520, 28), new Vector2(0, 18), PanelSoft);
            statusPlate = status;
            statusText = Text(status, "", 15, Ink);
            ((RectTransform)statusText.transform).sizeDelta = new Vector2(500, 26);
            status.SetActive(false);
            targetPlate = Pill("Prompt", root, bottomMid, new Vector2(420, 36), new Vector2(0, 118), Panel);
            targetText = Text(targetPlate, "", 17, Ink);
            ((RectTransform)targetText.transform).sizeDelta = new Vector2(400, 32);
            targetPlate.SetActive(false);
            var feedback = Pill("Action feedback", root, bottomMid, new Vector2(540, 50), new Vector2(0, 176), Panel);
            feedbackText = Text(feedback, "", 19, Ink);
            feedback.SetActive(false);
        }

        private void Survival(Transform parent)
        {
            var topLeft = new Vector2(0f, 1f);
            // Four needs as slim bars on one card; health is the round medallion pinned over its edge.
            var card = Pill("Vitals card", parent, topLeft, new Vector2(196, 100), Edge(topLeft, new Vector2(196, 100), 80, 26), Panel);
            var colors = new[]
            {
                new Color(.93f, .62f, .28f), new Color(.38f, .64f, .80f), new Color(.64f, .52f, .76f), new Color(.46f, .72f, .56f)
            };
            var labels = new[] { "Hunger", "Thirst", "Rest", "Clean" };
            for (int i = 0; i < 4; i++) Bar(card.transform, labels[i], i, colors[i]);

            var ring = Pill("Health medallion", parent, topLeft, new Vector2(84, 84), Edge(topLeft, new Vector2(84, 84), 20, 16), new Color(.40f, .28f, .18f));
            ring.GetComponent<Image>().sprite = circle; ring.GetComponent<Image>().type = Image.Type.Simple;
            var fill = new GameObject("Fill").AddComponent<Image>();
            fill.rectTransform.SetParent(ring.transform, false);
            fill.rectTransform.anchorMin = Vector2.zero; fill.rectTransform.anchorMax = Vector2.one;
            fill.rectTransform.offsetMin = new Vector2(4, 4); fill.rectTransform.offsetMax = new Vector2(-4, -4);
            fill.sprite = circle; fill.color = new Color(.80f, .29f, .25f);
            fill.type = Image.Type.Filled; fill.fillMethod = Image.FillMethod.Radial360;
            fill.fillOrigin = (int)Image.Origin360.Top; fill.fillClockwise = true; fill.fillAmount = 1f; fill.raycastTarget = false;
            var inner = Pill("Health inner", ring.transform, new Vector2(.5f, .5f), new Vector2(62, 62), Vector2.zero, Panel);
            inner.GetComponent<Image>().sprite = circle; inner.GetComponent<Image>().type = Image.Type.Simple;
            var number = Text(inner, "100", 26, Ink, new Vector2(0, 6)); number.fontStyle = FontStyle.Bold;
            ((RectTransform)number.transform).sizeDelta = new Vector2(62, 32);
            var word = Text(inner, "HEALTH", 10, Ink, new Vector2(0, -15));
            ((RectTransform)word.transform).sizeDelta = new Vector2(62, 14);
            survivalFills[4] = fill; survivalLabels[4] = number;
        }

        private void Bar(Transform parent, string label, int index, Color color)
        {
            var row = new GameObject(label + " row").AddComponent<RectTransform>();
            row.SetParent(parent, false);
            row.anchorMin = new Vector2(0f, 1f); row.anchorMax = new Vector2(1f, 1f);
            row.pivot = new Vector2(.5f, 1f);
            row.anchoredPosition = new Vector2(10, -(9 + 21 * index));
            row.sizeDelta = new Vector2(-32, 18);
            var back = row.gameObject.AddComponent<Image>();
            back.sprite = chip; back.type = Image.Type.Sliced; back.color = new Color(.74f, .66f, .50f, .85f);
            var fill = new GameObject("Fill").AddComponent<RectTransform>();
            fill.SetParent(row, false);
            fill.anchorMin = Vector2.zero; fill.anchorMax = Vector2.one;
            fill.offsetMin = new Vector2(2, 2); fill.offsetMax = new Vector2(-2, -2);
            var fillImage = fill.gameObject.AddComponent<Image>();
            fillImage.sprite = flat; fillImage.color = color;
            fillImage.type = Image.Type.Filled; fillImage.fillMethod = Image.FillMethod.Horizontal;
            fillImage.fillAmount = 1f;
            var text = Caption(row.gameObject, label, 13, Ink, TextAnchor.MiddleLeft, 9, 6);
            survivalFills[index] = fillImage; survivalLabels[index] = text;
        }

        private void Joystick(Transform parent)
        {
            joystickPad = Pill("Joystick pad", parent, new Vector2(0f, 0f), new Vector2(188, 188), new Vector2(124, 122),
                new Color(.97f, .92f, .80f, .38f));
            joystickPad.GetComponent<Image>().sprite = circle; joystickPad.GetComponent<Image>().type = Image.Type.Simple;
            joystickPad.AddComponent<JoystickZone>();
            var handle = Pill("Stick", joystickPad.transform, new Vector2(.5f, .5f), new Vector2(76, 76), Vector2.zero, Apricot);
            handle.GetComponent<Image>().sprite = circle; handle.GetComponent<Image>().type = Image.Type.Simple;
            joystickPad.GetComponent<JoystickZone>().Handle = (RectTransform)handle.transform;
        }

        // Four verbs for the body, grouped in one row above the status log. Ride and PvP are
        // modes, so they sit at the far end away from Eat and Heal, which are taps in a hurry.
        private void Quicks(Transform parent)
        {
            var specs = new[] { "Eat", "Heal", "PvP", "Ride" };
            var actions = new[] { "eatBest", "heal", "togglePvp", "mount" };
            var slots = new[] { -153f, -51f, 153f, 51f };
            for (int i = 0; i < 4; i++)
            {
                var button = Button(specs[i], parent, new Vector2(.5f, 0f), new Vector2(96, 42),
                    new Vector2(slots[i], 66), Panel, 17, out var label, out _);
                var action = actions[i];
                button.onClick.AddListener(() => RaiseQuick(action));
                quickButtons[i] = button; quickLabels[i] = label;
            }
        }

        private void ActionButtons(Transform parent)
        {
            var bottomRight = new Vector2(1f, 0f);
            actButton = Button("Act", parent, bottomRight, new Vector2(200, 74), Edge(bottomRight, new Vector2(200, 74), 22, 22),
                Apricot, 21, out actLabel, out actImage);
            actButton.onClick.AddListener(() => RaisePrimary());
            FitLabel(actLabel, 21);
            for (int i = 0; i < 4; i++)
            {
                var index = i;
                var pos = Edge(bottomRight, new Vector2(200, 44), 22, 22 + 74 + 8 + i * 50);
                var button = Button("Context", parent, bottomRight, new Vector2(200, 44), pos, Panel, 16, out var label, out _);
                button.onClick.AddListener(() =>
                {
                    if (contextActions[index] != null && ContextRequested != null) ContextRequested(contextActions[index]);
                });
                FitLabel(label, 16);
                contextButtons[i] = button; contextLabels[i] = label;
                button.gameObject.SetActive(false);
            }

            // Six tiles in a 2 x 3 grid under the clock: icon, name and key on each.
            var topRight = new Vector2(1f, 1f);
            var tile = new Vector2(64, 64);
            Vector2 At(int col, int row) => new Vector2(-(22 + 32 + (1 - col) * 70), -(86 + 32 + row * 70));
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
            var button = Button(label, parent, anchor, size, pos, PanelSoft, 12, out text, out _);
            var rt = text.rectTransform;
            rt.anchorMin = new Vector2(0f, 0f); rt.anchorMax = new Vector2(1f, 0f);
            rt.offsetMin = new Vector2(2, 5); rt.offsetMax = new Vector2(-2, 19);
            text.fontStyle = FontStyle.Bold;
            var glyph = new GameObject("Icon").AddComponent<Image>();
            glyph.rectTransform.SetParent(button.transform, false);
            glyph.rectTransform.anchorMin = glyph.rectTransform.anchorMax = new Vector2(.5f, 1f);
            glyph.rectTransform.sizeDelta = new Vector2(32, 32); glyph.rectTransform.anchoredPosition = new Vector2(0, -23);
            glyph.sprite = UiArt.IconSprite(icon); glyph.color = Ink; glyph.raycastTarget = false;
            if (!string.IsNullOrEmpty(key))
            {
                var keyText = Text(button.gameObject, key, 11, new Color(Ink.r, Ink.g, Ink.b, .6f));
                keyText.fontStyle = FontStyle.Bold;
                var kr = keyText.rectTransform;
                kr.anchorMin = kr.anchorMax = Vector2.one; kr.sizeDelta = new Vector2(16, 14); kr.anchoredPosition = new Vector2(-10, -9);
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
            survivalLabels[index].text = name + " " + rounded;
            // A low need keeps its ink label but its empty track turns clay-red, so the warning
            // is read from the bar and never from text laid over the fill.
            survivalLabels[index].fontStyle = rounded < 25 ? FontStyle.Bold : FontStyle.Normal;
            survivalLabels[index].transform.parent.GetComponent<Image>().color =
                rounded < 25 ? new Color(.86f, .58f, .50f, .95f) : new Color(.74f, .66f, .50f, .85f);
        }
    }
}
