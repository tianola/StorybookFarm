using System;
using System.Collections.Generic;
using StorybookFarm.Client.World;
using StorybookFarm.Protocol;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace StorybookFarm.Client
{
    // Screen-space UGUI built entirely at runtime: survival HUD, context actions, quick actions,
    // crafting and shop panels, touch joystick and the connect/retry overlay.
    // All per-frame mutation goes through cached setters; text is only re-assigned when it changes.
    public sealed partial class FarmUi
    {
        public readonly PointerStick Stick = new PointerStick();
        public event Action<string, string> ConnectRequested;
        public event Action LeaveRequested;
        public event Action MuteRequested;
        public event Action<FocusAction> ContextRequested;
        public event Action<string, float> CraftRequested;
        public event Action<string> BuyRequested;
        public event Action<string> MarketRequested;
        public event Action<string> QuickRequested;
        public event Action FarmBuildModeRequested;

        private Canvas canvas; private RectTransform safeRoot;
        private readonly ModalNavigation modalNavigation = new ModalNavigation();
        private Font font; private Sprite pill, circle, page;
        private Text inventoryText, targetText, statusText, connText, actLabel, zoneText, modeText;
        private Text clockText;
        private Text goalText;
        private GameObject goalPlate;
        private string lastGoal = "!";
        private Text feedbackText;
        private float feedbackUntil;
        private Image actImage, connImage;
        private Button actButton, leaveButton, connectButton, journalButton;
        private Button farmBuildButton;
        private Text soundLabel;
        private GameObject overlay, joystickPad, targetPlate;
        private InputField nameField, urlField; private Text cardTitle, cardDetail, connectLabel;
        // Title menu (MainMenu drives it): a line about the save, New game and Quit beside the
        // join button, which reads Continue once the valley has a farm.
        private Text menuSummary, newGameLabel;
        private Button newGameButton, quitButton;
        private string menuPrimary;
        public event Action NewGameRequested;
        public event Action QuitRequested;
        public string MenuName => nameField != null ? nameField.text : "Farmer";
        public string MenuUrl => urlField != null ? urlField.text : "";
        private Rect lastSafe = new Rect(-1, -1, -1, -1);
        private string lastInventory = "!", lastTarget = "!", lastStatus = "!", lastConn = "!";
        private string lastZone = "!", lastMode = "!", lastClock = "!";
        private bool cinematic;
        private ConnectionPhase lastPhase = ConnectionPhase.Idle;
        private bool lastActOn; private string lastActText = "!";

        private readonly Image[] survivalFills = new Image[5];
        private readonly Text[] survivalLabels = new Text[5];
        private readonly Button[] contextButtons = new Button[4];
        private readonly Text[] contextLabels = new Text[4];
        private readonly FocusAction[] contextActions = new FocusAction[4];
        private readonly Button[] quickButtons = new Button[4];
        private readonly Text[] quickLabels = new Text[4];
        private int quickMounted;

        private GameObject craftPanel, shopPanel, bagPanel;
        private GameObject shopCard;
        private Text shopTitle;
        private GameObject marketActions;
        private readonly List<GameObject> shopEntries = new List<GameObject>();
        private int contentVersion = -1;
        private readonly Button[] recipeButtons = new Button[8];
        private readonly Text[] recipeLabels = new Text[8];
        private Text recipeDetail, precisionLabel;
        private Image markerFill;
        private RectTransform markerRect;
        private int recipePage;
        private string selectedRecipe = "axe";
        private float marker = .1f; private float markerDirection = 1f;

        private GameObject npcPanel;
        private Text npcNameText, npcRoleText, npcGreetingText, npcQuestTitleText;
        private Text npcQuestSummaryText, npcProgressText, npcRewardText, npcStatusText;
        private Button npcAcceptButton, npcTurnInButton;
        private string npcQuestId = "";
        public event Action<string, string> QuestRequested;
        // (store|takeItem, containerId, item)
        public event Action<string, string, string> ContainerRequested;

        // Social layer: a composer for the partner in reach and a banner for offers sent to you.
        private GameObject tradePanel, tradeBanner;
        private Text tradeTitle, tradeGiveLabel, tradeWantLabel, tradeBannerText;
        private readonly Button[] tradeMineButtons = new Button[4];
        private readonly Text[] tradeMineLabels = new Text[4];
        private readonly Button[] tradeTheirsButtons = new Button[4];
        private readonly Text[] tradeTheirsLabels = new Text[4];
        private readonly string[] tradeMineItems = new string[4];
        private readonly string[] tradeTheirsItems = new string[4];
        private readonly string[] tradeMineNames = new string[4];
        private readonly string[] tradeTheirsNames = new string[4];
        private string tradePartner = "", tradeGiveItem = "", tradeWantItem = "", incomingFrom = "";
        private string tradeSignature = "!";
        public event Action<string, string, string> TradeOfferRaised;
        public event Action<string, bool> TradeRespondRaised;
        public bool TradeOpen => tradePanel != null && tradePanel.activeSelf;

        private GameObject containerPanel;
        private Text containerTitle, containerLeft, containerRight;
        private readonly Button[] takeButtons = new Button[5];
        private readonly Text[] takeLabels = new Text[5];
        private readonly Button[] storeButtons = new Button[5];
        private readonly Text[] storeLabels = new Text[5];
        private readonly string[] takeItems = new string[5];
        private readonly string[] storeItems = new string[5];
        private string containerId = "";
        private string containerSignature = "!";
        private int storePage;

        private GameObject mapPanel;
        private RectTransform mapSurface, mapPlayerMarker;
        private Transform mapArt;
        private int mapSeed = 20261023;
        private Vector2 playerPosition;

        // Field-journal palette: parchment pages, ink, and the same four accents the world uses.
        private static readonly Color Ink = new Color(.20f, .15f, .10f, 1f);
        private static readonly Color Panel = new Color(.97f, .92f, .80f, .95f);
        private static readonly Color PanelSoft = new Color(.91f, .84f, .68f, .96f);
        private static readonly Color Cream = new Color(1f, .99f, .94f, 1f);
        private static readonly Color Wood = new Color(.42f, .30f, .19f, .60f);
        private static readonly Color Moss = new Color(.30f, .44f, .24f, 1f);
        private static readonly Color Terracotta = new Color(.72f, .34f, .24f, 1f);
        private static readonly Color Apricot = new Color(.96f, .70f, .34f, 1f);
        private static readonly Color Grey = new Color(.78f, .74f, .66f, 1f);
        private static readonly Color Dim = new Color(.16f, .11f, .07f, .74f);
        private static readonly Color Sky = new Color(.30f, .50f, .58f, 1f);

        public bool IsTyping => (nameField != null && nameField.isFocused) || (urlField != null && urlField.isFocused);
        public event Action OverlayWantsRelaunch;
        public bool CurrentFocusIsSafeRoot { get; private set; }
        public void HideOverlayAndStartPlaying()
        {
            if (overlay != null) overlay.SetActive(false);
            CurrentFocusIsSafeRoot = (uiRootFocused() == safeRoot);
            if (safeRoot != null) safeRoot.gameObject.SetActive(!cinematic);
        }
        public void WantOverlayRelaunch()
        {
            OverlayWantsRelaunch?.Invoke();
        }
        private RectTransform uiRootFocused()
        {
            var current = UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
            while (current != null)
            {
                var parent = current.transform.parent as RectTransform;
                if (parent == safeRoot) return safeRoot;
                current = parent?.GetComponentInParent<RectTransform>()?.gameObject;
            }
            return null;
        }
        public Vector2 TouchAxes => InputGate.DeadZone(Stick.Axes, InputGate.StickDeadZone);
        public float Precision => 1f - Mathf.Abs(marker - .5f) * 2f;
        public bool PanelsOpen => TradeOpen ||
            (craftPanel != null && craftPanel.activeSelf) ||
            (shopPanel != null && shopPanel.activeSelf) ||
            (bagPanel != null && bagPanel.activeSelf) || DialogueOpen || ContainerOpen || PropertyOpen ||
            (mapPanel != null && mapPanel.activeSelf);

        public bool DialogueOpen => npcPanel != null && npcPanel.activeSelf;
        public bool ContainerOpen => containerPanel != null && containerPanel.activeSelf;

        public void Build(string defaultName, string defaultUrl, int worldSeed = 20261023)
        {
            mapSeed = worldSeed;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            pill = UiArt.Pill(); circle = UiArt.Circle(); page = UiArt.Page();
            var go = new GameObject("Valley HUD");
            canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 10;
            go.AddComponent<GraphicRaycaster>();
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720); scaler.matchWidthOrHeight = .5f;

            safeRoot = Stretch("Safe Root", go.transform);
            BuildHud(safeRoot);
            Bag(safeRoot);
            Panels(safeRoot);
            BuildPropertyPanel(safeRoot);
            Dialogue(safeRoot);
            Containers(safeRoot);
            Trade(safeRoot);
            WorldMap(safeRoot);
            Overlay(go.transform, defaultName, defaultUrl);
        }

        public void SetPlayerPosition(Vector2 position)
        {
            playerPosition = position;
            if (mapPlayerMarker != null && mapSurface != null)
                mapPlayerMarker.anchoredPosition = MapPoint(position);
        }

        public void SetWorldSeed(int seed)
        {
            if (mapSeed == seed) return;
            mapSeed = seed;
            if (mapSurface == null || mapArt == null) return;
            UnityEngine.Object.Destroy(mapArt.gameObject);
            mapArt = null;
            BuildMapArt();
        }

        public void ToggleMap(bool? open = null)
        {
            if (mapPanel == null) return;
            bool show = open ?? !mapPanel.activeSelf;
            if (show)
            {
                craftPanel?.SetActive(false); shopPanel?.SetActive(false); bagPanel?.SetActive(false);
                npcPanel?.SetActive(false); containerPanel?.SetActive(false); tradePanel?.SetActive(false);
                mapPlayerMarker.anchoredPosition = MapPoint(playerPosition);
            }
            mapPanel.SetActive(show);
        }

        private void WorldMap(Transform parent)
        {
            mapPanel = Stretch("Valley map overlay", parent).gameObject;
            var dim = mapPanel.AddComponent<Image>(); dim.color = new Color(.12f, .16f, .14f, .78f);
            var card = Pill("Valley map card", mapPanel.transform, new Vector2(.5f, .5f),
                new Vector2(960, 590), Vector2.zero, new Color(.94f, .89f, .75f, 1f));
            Text(card, "THE VALLEY", 30, Ink, new Vector2(-120, 260));
            Text(card, "Places to wander · roads to follow", 15, new Color(.35f, .31f, .24f), new Vector2(-120, 230));

            var surface = Pill("Illustrated map", card.transform, new Vector2(.5f, .5f),
                new Vector2(540, 430), new Vector2(-190, -8), new Color(.90f, .86f, .70f, 1f));
            surface.GetComponent<Image>().sprite = page;
            mapSurface = (RectTransform)surface.transform;
            // A paper-colored inset gives the map a clear readable boundary over the landscape green.

            BuildMapArt();
            var locations = BiomeCatalog.All;
            Text(card, "N  ↑", 16, new Color(.35f, .31f, .24f), new Vector2(40, 186));
            var legend = Pill("Region key", card.transform, new Vector2(.5f, .5f),
                new Vector2(245, 430), new Vector2(320, -8), new Color(.87f, .80f, .64f, 1f));
            Text(legend, "PLACES", 18, Ink, new Vector2(0, 190));
            for (int i = 0; i < locations.Length; i++)
            {
                var row = Pill("Map key " + locations[i].Name, legend.transform, new Vector2(.5f, .5f),
                    new Vector2(220, 30), new Vector2(0, 150 - i * 31), new Color(.97f, .93f, .82f, 1f));
                MapGlyph(row.transform, locations[i]);
                var label = Caption(row, (i + 1) + "  " + locations[i].Name, 14, Ink, TextAnchor.MiddleLeft, 46, 8);
            }
                        Button("Close map  M", card.transform, new Vector2(.5f, .5f), new Vector2(130, 42),
                new Vector2(385, -260), Terracotta, 16, out _, out _).onClick.AddListener(() => ToggleMap(false));
            mapPanel.SetActive(false);
        }

        private void BuildMapArt()
        {
            if (mapArt != null) UnityEngine.Object.Destroy(mapArt.gameObject);
            var artRect = new GameObject("Seeded map artwork").AddComponent<RectTransform>();
            mapArt = artRect;
            mapArt.SetParent(mapSurface, false);
            artRect.anchorMin = Vector2.zero; artRect.anchorMax = Vector2.one;
            artRect.offsetMin = artRect.offsetMax = Vector2.zero;
            var locations = BiomeCatalog.All;
            var positions = new Vector2[locations.Length];
            for (int i = 0; i < locations.Length; i++)
            {
                var id = locations[i].Id;
                positions[i] = id switch
                {
                    BiomeId.Homestead => Vector2.zero,
                    BiomeId.Village => WorldGen.VillageCenter,
                    _ => WorldGen.Site(mapSeed, id).Center
                };
            }
            for (int i = 0; i < locations.Length; i++) MapRegion(mapArt, locations[i], positions[i]);
            Route(mapArt, positions[0], positions[1]);
            for (int i = 2; i < positions.Length; i++) Route(mapArt, positions[1], positions[i]);
            for (int i = 0; i < locations.Length; i++) MapMarker(mapArt, positions[i], i + 1, locations[i].Accent);
            var you = Pill("You are here", mapArt, new Vector2(.5f, .5f), new Vector2(20, 20),
                MapPoint(playerPosition), Terracotta);
            you.GetComponent<Image>().sprite = circle;
            mapPlayerMarker = (RectTransform)you.transform;
        }
        private Vector2 MapPoint(Vector2 world)
        {
            if (mapSurface == null) return Vector2.zero;
            float halfWidth = mapSurface.sizeDelta.x * .5f - 28f;
            float halfHeight = mapSurface.sizeDelta.y * .5f - 28f;
            float scale = Mathf.Min(halfWidth, halfHeight) / WorldGen.WorldHalf;
            return world * scale;
        }

        private void MapRegion(Transform parent, BiomeInfo info, Vector2 worldCenter)
        {
            float radius = info.Id switch
            {
                BiomeId.Homestead => 14f,
                BiomeId.Village => 12f,
                _ => WorldGen.Site(mapSeed, info.Id).Radius
            };
            var center = MapPoint(worldCenter);
            float size = radius * 2f * Mathf.Min(mapSurface.sizeDelta.x * .5f - 28f,
                mapSurface.sizeDelta.y * .5f - 28f) / WorldGen.WorldHalf;
            var tint = Color.Lerp(info.Ground, info.Accent, .32f);
            tint.a = .32f;
            var outer = Pill("Painted region edge " + info.Name, parent, new Vector2(.5f, .5f),
                new Vector2(size + 14f, size + 9f), center, new Color(.43f, .38f, .28f, .23f));
            outer.transform.localRotation = Quaternion.Euler(0, 0, MapRegionAngle(info.Id));
            outer.GetComponent<Image>().raycastTarget = false;

            var wash = Pill("Painted region " + info.Name, parent, new Vector2(.5f, .5f),
                new Vector2(size, size * .82f), center, tint);
            wash.transform.localRotation = Quaternion.Euler(0, 0, MapRegionAngle(info.Id));
            wash.GetComponent<Image>().raycastTarget = false;

            // A few offset dabs make each wash organic without changing the region's map position.
            float dab = size * .38f;
            var offsets = info.Id switch
            {
                BiomeId.Coast => new[] { new Vector2(-dab, .12f * size), new Vector2(.34f * size, -.18f * size) },
                BiomeId.Highlands => new[] { new Vector2(-.3f * size, -.12f * size), new Vector2(.3f * size, .12f * size) },
                BiomeId.Grotto => new[] { new Vector2(-.28f * size, .08f * size), new Vector2(.24f * size, -.1f * size) },
                _ => new[] { new Vector2(-dab, -.12f * size), new Vector2(.28f * size, .17f * size) }
            };
            for (int i = 0; i < offsets.Length; i++)
            {
                var dabImage = Pill("Painted contour dab " + info.Name, parent, new Vector2(.5f, .5f),
                    new Vector2(size * (i == 0 ? .44f : .34f), size * .28f), center + offsets[i], tint);
                dabImage.GetComponent<Image>().raycastTarget = false;
            }
        }

        private static float MapRegionAngle(BiomeId id) => id switch
        {
            BiomeId.Meadow => -16f,
            BiomeId.Wood => 24f,
            BiomeId.Grotto => -28f,
            BiomeId.Coast => 12f,
            BiomeId.Highlands => -12f,
            BiomeId.Ruins => 32f,
            _ => 0f
        };

        private void MapGlyph(Transform parent, BiomeInfo info)
        {
            var root = new GameObject("Landmark " + info.Name).AddComponent<RectTransform>();
            root.SetParent(parent, false); root.anchorMin = root.anchorMax = new Vector2(0f, .5f);
            root.sizeDelta = new Vector2(36, 34); root.anchoredPosition = new Vector2(18, 0);
            var dark = new Color(.27f, .24f, .18f, 1f);
            switch (info.Id)
            {
                case BiomeId.Homestead:
                case BiomeId.Village:
                    GlyphPart(root, new Vector2(17, -4), new Vector2(20, 12), info.Accent);
                    GlyphPart(root, new Vector2(11, 3), new Vector2(13, 4), dark, -34f);
                    GlyphPart(root, new Vector2(23, 3), new Vector2(13, 4), dark, 34f);
                    GlyphPart(root, new Vector2(17, -7), new Vector2(4, 6), dark);
                    break;
                case BiomeId.Meadow:
                    for (int i = 0; i < 5; i++)
                    {
                        float angle = i * 72f * Mathf.Deg2Rad;
                        GlyphDot(root, new Vector2(18 + Mathf.Cos(angle) * 7f, Mathf.Sin(angle) * 7f),
                            7, info.Accent);
                    }
                    GlyphDot(root, new Vector2(18, 0), 6, dark);
                    break;
                case BiomeId.Wood:
                    GlyphPart(root, new Vector2(18, -7), new Vector2(5, 9), dark);
                    GlyphPart(root, new Vector2(18, 1), new Vector2(9, 9), info.Accent, 45f);
                    GlyphPart(root, new Vector2(18, 8), new Vector2(8, 8), info.Accent, 45f);
                    GlyphPart(root, new Vector2(18, 14), new Vector2(6, 6), info.Accent, 45f);
                    break;
                case BiomeId.Grotto:
                    GlyphPart(root, new Vector2(18, 0), new Vector2(12, 18), info.Accent, 45f);
                    GlyphPart(root, new Vector2(18, 0), new Vector2(4, 14), Color.white, 45f);
                    break;
                case BiomeId.Coast:
                    GlyphPart(root, new Vector2(18, -8), new Vector2(23, 3), info.Accent, -8f);
                    GlyphPart(root, new Vector2(18, -1), new Vector2(18, 3), info.Accent, 8f);
                    GlyphPart(root, new Vector2(18, 6), new Vector2(23, 3), info.Accent, -8f);
                    break;
                case BiomeId.Highlands:
                    GlyphPart(root, new Vector2(13, -1), new Vector2(13, 17), info.Accent, 45f);
                    GlyphPart(root, new Vector2(23, -2), new Vector2(10, 13), dark, 45f);
                    GlyphPart(root, new Vector2(13, -5), new Vector2(7, 3), Color.white);
                    break;
                case BiomeId.Ruins:
                    GlyphPart(root, new Vector2(18, 9), new Vector2(25, 4), dark);
                    GlyphPart(root, new Vector2(18, -10), new Vector2(25, 4), dark);
                    for (int i = 0; i < 3; i++) GlyphPart(root, new Vector2(9 + i * 9, 0), new Vector2(4, 18), info.Accent);
                    break;
            }
        }

        private void GlyphPart(Transform parent, Vector2 position, Vector2 size, Color color, float rotation = 0)
        {
            var part = Pill("Landmark shape", parent, new Vector2(0f, 0f), size, position, color);
            part.GetComponent<Image>().raycastTarget = false;
            part.transform.localRotation = Quaternion.Euler(0, 0, rotation);
        }

        private void GlyphDot(Transform parent, Vector2 position, float size, Color color)
        {
            var dot = Pill("Landmark petal", parent, new Vector2(0f, 0f), new Vector2(size, size), position, color);
            dot.GetComponent<Image>().sprite = circle;
            dot.GetComponent<Image>().raycastTarget = false;
        }

        private void MapMarker(Transform parent, Vector2 world, int number, Color color)
        {
            var marker = Pill("Map marker " + number, parent, new Vector2(.5f, .5f),
                new Vector2(28, 28), MapPoint(world), color);
            marker.GetComponent<Image>().sprite = circle;
            var numberText = Text(marker, number.ToString(), 14, Color.white);
            ((RectTransform)numberText.transform).sizeDelta = new Vector2(24, 22);
        }

        private void Route(Transform parent, Vector2 from, Vector2 to)
        {
            var a = MapPoint(from); var b = MapPoint(to); var delta = b - a;
            var route = Pill("Winding trail", parent, new Vector2(.5f, .5f),
                new Vector2(delta.magnitude, 5), (a + b) * .5f, new Color(.62f, .48f, .32f, .75f));
            route.transform.localRotation = Quaternion.Euler(0, 0, Vector2.SignedAngle(Vector2.right, delta));
        }

        private void Bag(Transform parent)
        {
            // The bag panel is toggled with I; the compact line in the HUD is always visible.
            bagPanel = Stretch("Bag overlay", safeRoot).gameObject;
            var dim = bagPanel.AddComponent<Image>(); dim.color = Dim;
            var card = Pill("Field journal", bagPanel.transform, new Vector2(.5f, .5f), new Vector2(780, 540), Vector2.zero,
                new Color(.96f, .92f, .80f, 1f));
            Text(card, "FIELD JOURNAL", 30, Ink, new Vector2(0, 232)).fontStyle = FontStyle.Bold;
            journalHeader = Text(card, "", 16, new Color(.38f, .32f, .23f), new Vector2(0, 202));
            var tabNames = new[] { "Pack", "Skills", "Quests" };
            for (int i = 0; i < 3; i++)
            {
                var tab = i;
                journalTabs[i] = Button(tabNames[i], card.transform, new Vector2(.5f, .5f), new Vector2(150, 38),
                    new Vector2((i - 1) * 160, 166), PanelSoft, 18, out _, out _);
                journalTabs[i].onClick.AddListener(() => ShowJournalTab(tab));
            }
            var viewport = new GameObject("Journal pages").AddComponent<RectTransform>();
            viewport.SetParent(card.transform, false);
            viewport.anchorMin = viewport.anchorMax = new Vector2(.5f, .5f);
            viewport.anchoredPosition = new Vector2(0, -36);
            viewport.sizeDelta = new Vector2(700, 320);
            viewport.gameObject.AddComponent<RectMask2D>();
            var list = Text(viewport.gameObject, "", 18, Ink);
            var listRect = (RectTransform)list.transform;
            listRect.anchorMin = new Vector2(0, 1); listRect.anchorMax = new Vector2(1, 1);
            listRect.pivot = new Vector2(0, 1); listRect.anchoredPosition = Vector2.zero;
            listRect.sizeDelta = new Vector2(-12, 320);
            list.alignment = TextAnchor.UpperLeft;
            list.verticalOverflow = VerticalWrapMode.Overflow;
            var fitter = list.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport; scroll.content = listRect;
            scroll.horizontal = false; scroll.vertical = true; scroll.inertia = true; scroll.scrollSensitivity = 28;
            bagList = list;
            var hint = Text(card, "J  Open or close\nEsc  Close", 14, new Color(.38f, .32f, .23f), new Vector2(-270, -226));
            ((RectTransform)hint.transform).sizeDelta = new Vector2(200, 44);
            hint.alignment = TextAnchor.MiddleLeft;
            Button("Close", card.transform, new Vector2(.5f, 0f), new Vector2(160, 46), new Vector2(0, 26), Terracotta, 20, out _, out _)
                .onClick.AddListener(() => ToggleBag(false));
            ShowJournalTab(0);
            bagPanel.SetActive(false);
        }

        private Text bagList, journalHeader;
        private int journalTab;
        private readonly string[] journalPages = { "", "", "" };
        private readonly Button[] journalTabs = new Button[3];

        private void ShowJournalTab(int index)
        {
            journalTab = Mathf.Clamp(index, 0, journalPages.Length - 1);
            for (int i = 0; i < journalTabs.Length; i++)
                if (journalTabs[i] != null) Recolor(journalTabs[i].GetComponent<Image>(), i == journalTab ? Apricot : PanelSoft);
            if (bagList != null && bagList.text != journalPages[journalTab]) bagList.text = journalPages[journalTab];
        }

        private void Panels(Transform parent)
        {
            // Crafting
            craftPanel = Stretch("Craft overlay", safeRoot).gameObject;
            var craftDim = craftPanel.AddComponent<Image>(); craftDim.color = Dim;
            var card = Pill("Craft card", craftPanel.transform, new Vector2(.5f, .5f), new Vector2(660, 540), Vector2.zero, Panel);
            Text(card, "Crafting", 30, Ink, new Vector2(0, 240));
            recipeDetail = Text(card, "", 16, Ink, new Vector2(0, 205));
            ((RectTransform)recipeDetail.transform).sizeDelta = new Vector2(600, 30);
            // Precision bar
            var bar = Pill("Precision back", card.transform, new Vector2(.5f, .5f), new Vector2(420, 22), new Vector2(0, 170), new Color(.25f, .2f, .15f, .75f));
            var sweet = Pill("Sweet spot", bar.transform, new Vector2(.5f, .5f), new Vector2(90, 18), Vector2.zero,
                new Color(1f, .85f, .4f, .55f));
            sweet.transform.SetAsFirstSibling();
            var markerGo = Pill("Marker", bar.transform, new Vector2(0f, .5f), new Vector2(10, 30), Vector2.zero, Color.white);
            markerRect = (RectTransform)markerGo.transform;
            markerFill = Pill("Marker fill", bar.transform, new Vector2(0f, .5f), new Vector2(0, 18), Vector2.zero, Apricot).GetComponent<Image>();
            precisionLabel = Text(card, "Precision", 15, Ink, new Vector2(0, 148));
            for (int i = 0; i < 8; i++)
            {
                var index = i;
                var button = Button("Recipe", card.transform, new Vector2(.5f, .5f), new Vector2(280, 40),
                    new Vector2(i % 2 == 0 ? -150 : 150, 100 - (i / 2) * 46), Cream, 15,
                    out var label, out var image);
                image.sprite = pill;
                button.onClick.AddListener(() => SelectRecipe(index));
                recipeButtons[i] = button; recipeLabels[i] = label;
            }
            Button("More", card.transform, new Vector2(.5f, 0f), new Vector2(120, 40), new Vector2(-190, 30), Sky, 16, out _, out _)
                .onClick.AddListener(() => { recipePage = (recipePage + 1) % RecipePageCount(); RefreshRecipes(); });
            Button("Craft", card.transform, new Vector2(.5f, 0f), new Vector2(180, 46), new Vector2(-20, 30), Moss, 20, out _, out _)
                .onClick.AddListener(() => { if (CraftRequested != null) CraftRequested(selectedRecipe, Precision); });
            Button("Close", card.transform, new Vector2(.5f, 0f), new Vector2(140, 46), new Vector2(170, 30), Terracotta, 20, out _, out _)
                .onClick.AddListener(() => ToggleCraft(false));
            craftPanel.SetActive(false);

            // Shop
            shopPanel = Stretch("Shop overlay", safeRoot).gameObject;
            var shopDim = shopPanel.AddComponent<Image>(); shopDim.color = Dim;
            shopCard = Pill("Shop card", shopPanel.transform, new Vector2(.5f, .5f), new Vector2(620, 480), Vector2.zero, Panel);
            shopTitle = Text(shopCard, "General store", 30, Ink, new Vector2(0, 205));
            Text(shopCard, "Seeds, tools and provisions.", 16, Ink, new Vector2(0, 172));
            BuildShopEntries();
            marketActions = new GameObject("Market produce actions");
            marketActions.transform.SetParent(shopCard.transform, false);
            Button("Buy seeds  ·  3c", marketActions.transform, new Vector2(.5f, .5f), new Vector2(250, 44), new Vector2(-135, -85),
                Cream, 16, out _, out _).onClick.AddListener(() => MarketRequested?.Invoke("buySeeds"));
            Button("Sell harvest", marketActions.transform, new Vector2(.5f, .5f), new Vector2(250, 44), new Vector2(135, -85),
                Cream, 16, out _, out _).onClick.AddListener(() => MarketRequested?.Invoke("sell"));
            Button("Sell goods", marketActions.transform, new Vector2(.5f, .5f), new Vector2(250, 44), new Vector2(0, -137),
                Cream, 16, out _, out _).onClick.AddListener(() => MarketRequested?.Invoke("sellAll"));
            marketActions.SetActive(false);
            Button("Close", shopCard.transform, new Vector2(.5f, 0f), new Vector2(160, 46), new Vector2(0, 26), Terracotta, 20, out _, out _)
                .onClick.AddListener(() => ToggleShop(false));
            shopPanel.SetActive(false);
        }

        // A conversation card built entirely from snapshot data: the server sends the greeting,
        // quest, objective and reward text, so content lives in one place.
        private void Dialogue(Transform parent)
        {
            npcPanel = Stretch("Dialogue overlay", safeRoot).gameObject;
            var dim = npcPanel.AddComponent<Image>(); dim.color = Dim;
            var card = Pill("Dialogue card", npcPanel.transform, new Vector2(.5f, .5f), new Vector2(680, 560),
                Vector2.zero, Panel);
            npcNameText = Text(card, "", 30, Ink, new Vector2(0, 232));
            npcRoleText = Text(card, "", 16, new Color(.35f, .30f, .22f, 1f), new Vector2(0, 200));
            npcGreetingText = Text(card, "", 18, Ink, new Vector2(0, 142));
            ((RectTransform)npcGreetingText.transform).sizeDelta = new Vector2(610, 80);
            npcGreetingText.fontStyle = FontStyle.Italic;
            npcQuestTitleText = Text(card, "", 24, Terracotta, new Vector2(0, 82));
            npcQuestSummaryText = Text(card, "", 16, Ink, new Vector2(0, 38));
            ((RectTransform)npcQuestSummaryText.transform).sizeDelta = new Vector2(610, 60);
            npcProgressText = Text(card, "", 16, new Color(.30f, .25f, .16f, 1f), new Vector2(0, -14));
            ((RectTransform)npcProgressText.transform).sizeDelta = new Vector2(610, 34);
            npcRewardText = Text(card, "", 15, Moss, new Vector2(0, -50));
            ((RectTransform)npcRewardText.transform).sizeDelta = new Vector2(610, 30);
            npcStatusText = Text(card, "", 14, new Color(.40f, .36f, .28f, 1f), new Vector2(0, -84));
            ((RectTransform)npcStatusText.transform).sizeDelta = new Vector2(610, 28);
            npcAcceptButton = Button("Accept quest", card.transform, new Vector2(.5f, 0f), new Vector2(190, 48),
                new Vector2(-200, 42), Moss, 18, out _, out _);
            npcAcceptButton.onClick.AddListener(() => ChooseQuest("acceptQuest"));
            npcTurnInButton = Button("Turn in", card.transform, new Vector2(.5f, 0f), new Vector2(160, 48),
                new Vector2(0, 42), Apricot, 18, out _, out _);
            npcTurnInButton.onClick.AddListener(() => ChooseQuest("turnInQuest"));
            Button("Close", card.transform, new Vector2(.5f, 0f), new Vector2(140, 48), new Vector2(190, 42),
                Terracotta, 18, out _, out _).onClick.AddListener(HideNpc);
            npcPanel.SetActive(false);
        }

        // Chests and trunks share one panel: the container on the left, the pack on the right,
        // with one row per item so a controller or touch screen can reach every transfer.
        private void Containers(Transform parent)
        {
            containerPanel = Stretch("Container overlay", safeRoot).gameObject;
            var dim = containerPanel.AddComponent<Image>(); dim.color = Dim;
            var card = Pill("Container card", containerPanel.transform, new Vector2(.5f, .5f),
                new Vector2(780, 560), Vector2.zero, Panel);
            containerTitle = Text(card, "Storage", 28, Ink, new Vector2(0, 232));
            containerLeft = Text(card, "", 18, Ink, new Vector2(-190, 190));
            ((RectTransform)containerLeft.transform).sizeDelta = new Vector2(330, 40);
            containerRight = Text(card, "", 18, Ink, new Vector2(190, 190));
            ((RectTransform)containerRight.transform).sizeDelta = new Vector2(330, 40);
            for (int i = 0; i < 5; i++)
            {
                var index = i;
                var take = Button("Take", card.transform, new Vector2(.5f, .5f), new Vector2(320, 40),
                    new Vector2(-190, 120 - i * 46), Cream, 16, out var takeLabel, out var takeImage);
                takeImage.sprite = pill;
                take.onClick.AddListener(() => Transfer("takeItem", takeItems[index]));
                takeButtons[i] = take; takeLabels[i] = takeLabel;
                take.gameObject.SetActive(false);

                var store = Button("Store", card.transform, new Vector2(.5f, .5f), new Vector2(320, 40),
                    new Vector2(190, 120 - i * 46), Cream, 16, out var storeLabel, out var storeImage);
                storeImage.sprite = pill;
                store.onClick.AddListener(() => Transfer("store", storeItems[index]));
                storeButtons[i] = store; storeLabels[i] = storeLabel;
                store.gameObject.SetActive(false);
            }
            Button("More", card.transform, new Vector2(.5f, 0f), new Vector2(130, 38), new Vector2(190, -140),
                Sky, 16, out _, out _).onClick.AddListener(() => { storePage++; containerSignature = "!"; });
            Button("Close", card.transform, new Vector2(.5f, 0f), new Vector2(160, 46), new Vector2(0, 26),
                Terracotta, 20, out _, out _).onClick.AddListener(HideContainer);
            containerPanel.SetActive(false);
        }

        private void Transfer(string action, string item)
        {
            if (string.IsNullOrEmpty(item) || string.IsNullOrEmpty(containerId)) return;
            if (ContainerRequested != null) ContainerRequested(action, containerId, item);
        }

        public void ShowContainer(ContainerSnapshot box)
        {
            if (box == null) return;
            containerId = box.id;
            craftPanel.SetActive(false); shopPanel.SetActive(false); bagPanel.SetActive(false); CloseDialogue();
            ToggleMap(false); CloseTrade();
            containerPanel.SetActive(true);
            storePage = 0;
            containerSignature = "!";
        }

        public void HideContainer()
        {
            if (containerPanel != null) containerPanel.SetActive(false);
        }

        // ---- social: the barter composer and the incoming-offer banner ----

        private void Trade(Transform parent)
        {
            tradePanel = Stretch("Trade overlay", parent).gameObject;
            var dim = tradePanel.AddComponent<Image>(); dim.color = Dim;
            var card = Pill("Trade card", tradePanel.transform, new Vector2(.5f, .5f),
                new Vector2(760, 540), Vector2.zero, Panel);
            tradeTitle = Text(card, "Trade", 28, Ink, new Vector2(0, 224));
            tradeGiveLabel = Text(card, "You give", 20, Ink, new Vector2(-180, 182));
            tradeWantLabel = Text(card, "You get", 20, Ink, new Vector2(180, 182));
            for (int i = 0; i < 4; i++)
            {
                var index = i;
                var mine = Button("Give", card.transform, new Vector2(.5f, .5f), new Vector2(320, 42),
                    new Vector2(-180, 130 - i * 50), Cream, 17, out var mineLabel, out var mineImage);
                mineImage.sprite = pill;
                mine.onClick.AddListener(() => SelectTradeItem(true, index));
                tradeMineButtons[i] = mine; tradeMineLabels[i] = mineLabel;
                mine.gameObject.SetActive(false);

                var theirs = Button("Get", card.transform, new Vector2(.5f, .5f), new Vector2(320, 42),
                    new Vector2(180, 130 - i * 50), Cream, 17, out var theirLabel, out var theirImage);
                theirImage.sprite = pill;
                theirs.onClick.AddListener(() => SelectTradeItem(false, index));
                tradeTheirsButtons[i] = theirs; tradeTheirsLabels[i] = theirLabel;
                theirs.gameObject.SetActive(false);
            }
            Button("Send offer", card.transform, new Vector2(.5f, 0f), new Vector2(220, 52), new Vector2(-110, -190),
                Moss, 22, out _, out _).onClick.AddListener(SendTradeOffer);
            Button("Clear", card.transform, new Vector2(.5f, 0f), new Vector2(130, 44), new Vector2(80, -190),
                Sky, 18, out _, out _).onClick.AddListener(() =>
            {
                tradeGiveItem = ""; tradeWantItem = ""; tradeSignature = "!"; RefreshTradeLabels();
            });
            Button("Close", card.transform, new Vector2(.5f, 0f), new Vector2(130, 44), new Vector2(230, -190),
                Terracotta, 18, out _, out _).onClick.AddListener(CloseTrade);
            tradePanel.SetActive(false);

            tradeBanner = Pill("Trade banner", parent, new Vector2(.5f, 1f), new Vector2(820, 62),
                new Vector2(0, -214), Panel);
            tradeBannerText = Text(tradeBanner, "", 18, Ink, new Vector2(-90, 0));
            ((RectTransform)tradeBannerText.transform).sizeDelta = new Vector2(560, 50);
            tradeBannerText.alignment = TextAnchor.MiddleLeft;
            Button("Accept", tradeBanner.transform, new Vector2(1f, .5f), new Vector2(110, 42),
                new Vector2(-140, 0), Moss, 18, out _, out _).onClick.AddListener(() => RespondToTrade(true));
            Button("Decline", tradeBanner.transform, new Vector2(1f, .5f), new Vector2(110, 42),
                new Vector2(-24, 0), Terracotta, 16, out _, out _).onClick.AddListener(() => RespondToTrade(false));
            tradeBanner.SetActive(false);
        }

        public void ShowTrade(string partner, PlayerSnapshot me, PlayerSnapshot them)
        {
            if (tradePanel == null || string.IsNullOrEmpty(partner)) return;
            tradePartner = partner;
            tradeGiveItem = ""; tradeWantItem = ""; tradeSignature = "!";
            craftPanel.SetActive(false); shopPanel.SetActive(false); bagPanel.SetActive(false);
            ToggleMap(false); HideContainer(); CloseDialogue();
            tradeTitle.text = "Trade with " + partner;
            FillTrade(tradeMineButtons, tradeMineLabels, tradeMineItems, tradeMineNames, me?.items);
            FillTrade(tradeTheirsButtons, tradeTheirsLabels, tradeTheirsItems, tradeTheirsNames, them?.items);
            RefreshTradeLabels();
            tradePanel.SetActive(true);
        }

        public void CloseTrade()
        {
            if (tradePanel != null) tradePanel.SetActive(false);
            tradePartner = ""; tradeGiveItem = ""; tradeWantItem = "";
        }

        // The composer follows the snapshot: counts and partner items update while the card is open.
        public void RefreshTrade(FarmSnapshot farm, PlayerSnapshot local)
        {
            if (!TradeOpen || farm?.players == null || local == null) return;
            PlayerSnapshot partner = null;
            foreach (var player in farm.players) if (player.name == tradePartner) { partner = player; break; }
            if (partner == null) { CloseTrade(); return; }
            var signature = tradePartner + "|" + tradeGiveItem + "|" + tradeWantItem;
            if (local.items != null) foreach (var slot in local.items) signature += "|" + slot.item + "x" + slot.count;
            if (partner.items != null) foreach (var slot in partner.items) signature += "|" + slot.item + "x" + slot.count;
            if (signature == tradeSignature) return;
            tradeSignature = signature;
            FillTrade(tradeMineButtons, tradeMineLabels, tradeMineItems, tradeMineNames, local.items);
            FillTrade(tradeTheirsButtons, tradeTheirsLabels, tradeTheirsItems, tradeTheirsNames, partner.items);
            RefreshTradeLabels();
        }

        public void SetIncomingTrade(TradeSnapshot offer)
        {
            if (tradeBanner == null) return;
            if (offer == null || string.IsNullOrEmpty(offer.from))
            {
                incomingFrom = "";
                if (tradeBanner.activeSelf) tradeBanner.SetActive(false);
                return;
            }
            incomingFrom = offer.from;
            if (!tradeBanner.activeSelf) tradeBanner.SetActive(true);
            tradeBannerText.text = offer.wantCount == 0
                ? offer.from + " offers " + offer.giveCount + " " + offer.giveName + " (gift)  ·  " + offer.secondsLeft + "s"
                : offer.from + " offers " + offer.giveCount + " " + offer.giveName + " for " + offer.wantCount +
                  " " + offer.wantName + "  ·  " + offer.secondsLeft + "s";
        }

        private void SelectTradeItem(bool mine, int index)
        {
            if (mine) tradeGiveItem = tradeMineItems[index];
            else tradeWantItem = tradeTheirsItems[index];
            tradeSignature = "!";
            RefreshTradeLabels();
        }

        private void RefreshTradeLabels()
        {
            tradeGiveLabel.text = "You give: " + (string.IsNullOrEmpty(tradeGiveItem)
                ? "—" : NameOf(tradeGiveItem, tradeMineItems, tradeMineNames));
            tradeWantLabel.text = "You get: " + (string.IsNullOrEmpty(tradeWantItem)
                ? "— (gift)" : NameOf(tradeWantItem, tradeTheirsItems, tradeTheirsNames));
        }

        private static string NameOf(string item, string[] items, string[] names)
        {
            for (int i = 0; i < items.Length; i++) if (items[i] == item) return names[i];
            return item;
        }

        private static void FillTrade(Button[] buttons, Text[] labels, string[] items, string[] names, ItemSlot[] slots)
        {
            for (int i = 0; i < buttons.Length; i++)
            {
                var slot = slots != null && i < slots.Length ? slots[i] : null;
                items[i] = slot?.item ?? "";
                names[i] = slot?.name ?? "";
                buttons[i].gameObject.SetActive(slot != null);
                if (slot != null) labels[i].text = slot.name + "  x" + slot.count;
            }
        }

        private void SendTradeOffer()
        {
            if (string.IsNullOrEmpty(tradePartner)) return;
            TradeOfferRaised?.Invoke(tradePartner, tradeGiveItem ?? "", tradeWantItem ?? "");
        }

        private void RespondToTrade(bool accept) => TradeRespondRaised?.Invoke(incomingFrom, accept);

        public void RefreshContainer(FarmSnapshot farm, PlayerSnapshot local)
        {
            if (!ContainerOpen || farm?.containers == null) return;
            ContainerSnapshot box = null;
            foreach (var entry in farm.containers)
                if (entry.id == containerId) { box = entry; break; }
            if (box == null) { HideContainer(); return; }

            var signature = box.id + "|" + box.weight + "|" + storePage;
            if (box.items != null)
                foreach (var slot in box.items) signature += "|" + slot.item + "x" + slot.count;
            if (local?.items != null)
                foreach (var slot in local.items) signature += "|" + slot.item + "x" + slot.count;
            if (signature == containerSignature) return;
            containerSignature = signature;

            containerTitle.text = box.label;
            containerLeft.text = "Stored  " + Mathf.RoundToInt(box.weight) + "/" +
                                 Mathf.RoundToInt(box.capacityKg) + " kg";
            containerRight.text = local == null ? "Pack" :
                "Pack  " + Mathf.RoundToInt(local.weight) + "/" + Mathf.RoundToInt(local.capacity) + " kg";
            for (int i = 0; i < 5; i++)
            {
                var stored = box.items != null && i < box.items.Length ? box.items[i] : null;
                takeButtons[i].gameObject.SetActive(stored != null);
                takeItems[i] = stored == null ? null : stored.item;
                if (stored != null) takeLabels[i].text = "Take " + stored.name + " x" + stored.count;

                var carriedIndex = storePage * 5 + i;
                var carried = local != null && local.items != null && carriedIndex < local.items.Length
                    ? local.items[carriedIndex] : null;
                storeButtons[i].gameObject.SetActive(carried != null);
                storeItems[i] = carried == null ? null : carried.item;
                if (carried != null) storeLabels[i].text = "Store " + carried.name + " x" + carried.count;
            }
        }

        public void ShowNpc(NpcSnapshot npc, PlayerSnapshot local)
        {
            if (npc == null) { return; }
            npcQuestId = npc.questId ?? "";
            npcNameText.text = npc.name;
            npcRoleText.text = npc.role + "  ·  " + npc.activity + "  ·  " + npc.place;
            npcGreetingText.text = "\u201c" + npc.greeting + "\u201d";

            QuestSnapshot quest = null;
            if (local?.quests != null)
                foreach (var entry in local.quests)
                    if (entry.id == npc.questId) { quest = entry; break; }

            var hasQuest = npc.hasQuest && !string.IsNullOrEmpty(npc.questId);
            var completed = quest != null && quest.status == "completed";
            var active = quest != null && quest.status == "active";
            var ready = active && quest.ready;
            var prerequisiteMet = string.IsNullOrEmpty(npc.prerequisiteId);
            if (!prerequisiteMet && local?.quests != null)
                foreach (var entry in local.quests)
                    if (entry.id == npc.prerequisiteId && entry.status == "completed")
                    {
                        prerequisiteMet = true; break;
                    }

            npcQuestTitleText.text = hasQuest ? npc.questTitle : "No task right now";
            npcQuestSummaryText.text = hasQuest
                ? npc.questSummary
                : "Come back after the next harvest and we will talk.";
            if (!hasQuest)
            {
                npcProgressText.text = "";
                npcRewardText.text = "";
                npcStatusText.text = "";
            }
            else if (completed)
            {
                npcProgressText.text = "Completed";
                npcRewardText.text = "Reward: " + npc.questReward;
                npcStatusText.text = "Nothing more to do here.";
            }
            else if (active)
            {
                npcProgressText.text = "Progress: " + quest.progress;
                npcRewardText.text = "Reward: " + npc.questReward;
                npcStatusText.text = ready ? "Ready to hand in." : "Objective: " + npc.questObjective;
            }
            else if (!prerequisiteMet)
            {
                npcProgressText.text = "Locked";
                npcRewardText.text = "Reward: " + npc.questReward;
                npcStatusText.text = "Finish '" + npc.prerequisiteTitle + "' first.";
            }
            else
            {
                npcProgressText.text = "Objective: " + npc.questObjective;
                npcRewardText.text = "Reward: " + npc.questReward;
                npcStatusText.text = "Not started.";
            }

            npcAcceptButton.gameObject.SetActive(hasQuest && !active && !completed && prerequisiteMet);
            npcTurnInButton.gameObject.SetActive(ready);
            craftPanel.SetActive(false);
            shopPanel.SetActive(false);
            bagPanel.SetActive(false);
            ToggleMap(false); HideContainer(); CloseTrade();
            npcPanel.SetActive(true);
        }

        public void HideNpc()
        {
            CloseDialogue();
        }

        private void ChooseQuest(string action)
        {
            var questId = npcQuestId;
            CloseDialogue();
            if (string.IsNullOrEmpty(questId)) return;
            if (QuestRequested != null) QuestRequested(action, questId);
        }

        public void ToggleCraft(bool? open = null)
        {
            var next = open ?? !craftPanel.activeSelf;
            craftPanel.SetActive(next);
            if (next) { RefreshRecipes(); shopPanel.SetActive(false); bagPanel.SetActive(false); ToggleMap(false); CloseTrade(); HideContainer(); CloseDialogue(); }
        }

        // The shelf is rebuilt whenever it opens: the server may have just delivered a content
        // payload that changed what the stall stocks.
        private void BuildShopEntries()
        {
            if (shopCard == null) return;
            foreach (var entry in shopEntries)
                if (entry != null) UnityEngine.Object.Destroy(entry);
            shopEntries.Clear();
            var stock = ClientContent.Shop;
            for (int i = 0; i < stock.Length && i < ClientContent.ShopSlots; i++)
            {
                var entry = stock[i];
                var button = Button(entry[1] + "  ·  " + entry[2] + "c", shopCard.transform, new Vector2(.5f, .5f),
                    new Vector2(250, 44), new Vector2(i % 2 == 0 ? -135 : 135, 100 - (i / 2) * 54), Cream, 16,
                    out _, out var image);
                image.sprite = pill;
                var id = entry[0];
                button.onClick.AddListener(() => { if (BuyRequested != null) BuyRequested(id); });
                shopEntries.Add(button.gameObject);
            }
        }

        public void ToggleShop(bool? open = null)
        {
            var next = open ?? !shopPanel.activeSelf;
            shopPanel.SetActive(next);
            if (next)
            {
                shopTitle.text = "General store";
                marketActions.SetActive(false);
                BuildShopEntries();
                craftPanel.SetActive(false); bagPanel.SetActive(false); ToggleMap(false); CloseTrade(); HideContainer(); CloseDialogue();
            }
        }

        public void ToggleMarket(bool? open = null)
        {
            var next = open ?? !shopPanel.activeSelf;
            shopPanel.SetActive(next);
            if (next)
            {
                shopTitle.text = "Market stall";
                marketActions.SetActive(true);
                BuildShopEntries();
                craftPanel.SetActive(false); bagPanel.SetActive(false); ToggleMap(false); CloseTrade(); HideContainer(); CloseDialogue();
            }
        }

        public void ShowFeedback(string message, bool success, string detail = "")
        {
            if (feedbackText == null) return;
            feedbackText.text = (success ? "✓  " : "!  ") + (message ?? "Action complete.") +
                (string.IsNullOrEmpty(detail) ? "" : "  ·  " + detail);
            feedbackText.color = success ? Ink : Terracotta;
            feedbackText.transform.parent.gameObject.SetActive(true);
            feedbackUntil = Time.unscaledTime + 2.4f;
            feedbackText.transform.parent.localScale = Vector3.one * .88f;
        }

        public void ToggleBag(bool? open = null)
        {
            var next = open ?? !bagPanel.activeSelf;
            bagPanel.SetActive(next);
            if (next) { craftPanel.SetActive(false); shopPanel.SetActive(false); ToggleMap(false); CloseTrade(); HideContainer(); CloseDialogue(); }
        }

        private void CloseDialogue()
        {
            if (npcPanel != null) npcPanel.SetActive(false);
        }

        private RecipeView[] PageRecipes()
        {
            var all = ClientContent.Recipes;
            var page = new RecipeView[8];
            for (int i = 0; i < 8; i++)
            {
                var index = recipePage * 8 + i;
                page[i] = index < all.Length ? all[index] : null;
            }
            return page;
        }

        // Mods can grow the recipe book past three screens, so the page count is data too.
        private int RecipePageCount() => Math.Max(1, (ClientContent.Recipes.Length + 7) / 8);

        private void RefreshRecipes()
        {
            var page = PageRecipes();
            for (int i = 0; i < 8; i++)
            {
                var recipe = page[i];
                if (recipe == null) { recipeButtons[i].gameObject.SetActive(false); continue; }
                recipeButtons[i].gameObject.SetActive(true);
                recipeLabels[i].text = recipe.name;
                var id = recipe.id;
                var selected = id == selectedRecipe;
                recipeButtons[i].GetComponent<Image>().color = selected ? new Color(1f, .88f, .62f, 1f)
                    : Cream;
            }
        }

        private void SelectRecipe(int index)
        {
            var recipe = PageRecipes()[index];
            if (recipe == null) return;
            selectedRecipe = recipe.id;
            recipeDetail.text = recipe.name + "  ·  " + recipe.cost + "  ·  " + recipe.station;
            RefreshRecipes();
        }

        public void OpenCraft()
        {
            recipePage = 0;
            ToggleCraft(true);
            SelectRecipe(0);
        }

        // ---- per-frame refresh ----

        public void SetMuteState(bool muted)
        {
            if (soundLabel != null) soundLabel.text = muted ? "Sound off" : "Sound on";
        }

        public void SetZone(string zone, string character, string mode)
        {
            Set(ref lastZone, zoneText, string.IsNullOrEmpty(character) ? zone : zone + "  ·  " + character);
            Set(ref lastMode, modeText, mode ?? "");
            ShowIf(modePlate, !string.IsNullOrEmpty(lastMode));
        }

        public void SetFarmMode(bool on)
        {
            // Biome/farm context hook retained for the bootstrap. Build placement is separate.
        }

        public void SetBuildMode(bool on)
        {
            if (toolBuildImage != null) Recolor(toolBuildImage, on ? Apricot : PanelSoft);
            Set(ref lastMode, modeText, on ? "BUILD MODE  ·  choose land and press E to place a garden bed" : "");
            ShowIf(modePlate, !string.IsNullOrEmpty(lastMode));
        }

        public void SetCinematic(bool on)
        {
            cinematic = on;
            var wantOverlay = !on && lastPhase != ConnectionPhase.Connected;
            if (wantOverlay && overlay != null && !overlay.activeSelf) { overlay.SetActive(true); safeRoot?.gameObject.SetActive(false); }
            else if (!wantOverlay && overlay != null && overlay.activeSelf) { overlay.SetActive(false); safeRoot?.gameObject.SetActive(true); }
        }

        public void Tick(FarmSnapshot farm, string targetLine, string statusLine)
        {
            // A content payload arriving mid-session swaps the lists underneath the panels, so an
            // open shelf or recipe book is redrawn instead of showing the previous packs.
            if (contentVersion != ClientContent.Version)
            {
                contentVersion = ClientContent.Version;
                if (shopPanel != null && shopPanel.activeSelf) BuildShopEntries();
                if (craftPanel != null && craftPanel.activeSelf) RefreshRecipes();
            }
            ApplySafeArea();
            var modal = ActiveModal();
            modalNavigation.Update(modal == null ? null : modal.transform,
                EventSystem.current, Gamepad.current != null);
            if (feedbackText != null && feedbackText.transform.parent.gameObject.activeSelf)
            {
                var left = Mathf.Max(0f, feedbackUntil - Time.unscaledTime);
                feedbackText.transform.parent.localScale = Vector3.one * Mathf.Lerp(1f, .94f, Mathf.Clamp01((2.4f - left) * 2f));
                if (left <= 0f) feedbackText.transform.parent.gameObject.SetActive(false);
            }
            Marker(Time.deltaTime);
            RestoreSafeRootWhenOverlayIsDown();
            Set(ref lastTarget, targetText, targetLine);
            ShowIf(targetPlate, !string.IsNullOrEmpty(targetLine) && targetLine != "No target");
            Set(ref lastStatus, statusText, statusLine ?? "");
            ShowIf(statusPlate, !string.IsNullOrEmpty(statusLine));
        }

        private GameObject ActiveModal()
        {
            if (overlay != null && overlay.activeInHierarchy) return overlay;
            if (mapPanel != null && mapPanel.activeInHierarchy) return mapPanel;
            if (tradePanel != null && tradePanel.activeInHierarchy) return tradePanel;
            if (containerPanel != null && containerPanel.activeInHierarchy) return containerPanel;
            if (propertyPanel != null && propertyPanel.activeInHierarchy) return propertyPanel;
            if (npcPanel != null && npcPanel.activeInHierarchy) return npcPanel;
            if (bagPanel != null && bagPanel.activeInHierarchy) return bagPanel;
            if (shopPanel != null && shopPanel.activeInHierarchy) return shopPanel;
            if (craftPanel != null && craftPanel.activeInHierarchy) return craftPanel;
            return null;
        }

        private void RestoreSafeRootWhenOverlayIsDown()
        {
            if (CurrentFocusIsSafeRoot)
            {
                var showingOverlay = overlay != null && overlay.activeSelf;
                if (!showingOverlay)
                {
                    safeRoot?.gameObject.SetActive(true);
                    CurrentFocusIsSafeRoot = false;
                }
                else if (!safeRoot.gameObject.activeSelf)
                {
                    safeRoot.gameObject.SetActive(true);
                    CurrentFocusIsSafeRoot = false;
                }
            }
        }

        private void Marker(float dt)
        {
            if (markerRect == null) return;
            marker += markerDirection * dt * .5f;
            if (marker >= 1f) { marker = 1f; markerDirection = -1f; }
            if (marker <= 0f) { marker = 0f; markerDirection = 1f; }
            markerRect.anchorMin = new Vector2(marker, .5f);
            markerRect.anchorMax = new Vector2(marker, .5f);
            if (markerFill != null) markerFill.rectTransform.sizeDelta = new Vector2(marker * 420f, 18f);
            if (precisionLabel != null) precisionLabel.text = "Precision " + Mathf.RoundToInt(Precision * 100f) + "%";
        }

        public void SetProfile(PlayerSnapshot local, WorldSnapshot world, FarmSnapshot farm)
        {
            if (farm != null) SetWallet(HudText.Inventory(farm));
            if (local != null)
            {
                survivalFills[0].fillAmount = local.hunger / 100f;
                survivalFills[1].fillAmount = local.thirst / 100f;
                survivalFills[2].fillAmount = local.fatigue / 100f;
                survivalFills[3].fillAmount = local.hygiene / 100f;
                survivalFills[4].fillAmount = local.health / 100f;
                SetVitalLabel(0, "Hunger", local.hunger); SetVitalLabel(1, "Thirst", local.thirst);
                SetVitalLabel(2, "Rest", local.fatigue); SetVitalLabel(3, "Clean", local.hygiene);
                SetVitalLabel(4, "Health", local.health);
                journalPages[0] = HudText.Bag(local);
                journalPages[1] = HudText.Skills(local);
                journalPages[2] = HudText.Journal(local);
                if (journalHeader != null) journalHeader.text = HudText.Profile(local);
                ShowJournalTab(journalTab);
            }
            SetClockLine(HudText.Clock(world));
        }

        public void SetGoal(string line)
        {
            if (goalPlate == null || line == null || line == lastGoal) return;
            lastGoal = line;
            goalText.text = line;
            goalPlate.SetActive(line.Length > 0);
        }

        public void SetFocus(FarmFocus focus, int countdown)
        {
            var primary = focus?.Primary;
            currentPrimary = primary;
            if (primary == null)
            {
                actLabel.text = "Act";
                actImage.color = Grey;
                actButton.interactable = false;
                lastActText = "Act";
            }
            else
            {
                var label = "E: " + primary.label;
                if (countdown > 0) label += "  " + HudText.Countdown(countdown);
                if (label != lastActText) { lastActText = label; actLabel.text = label; }
                actImage.color = Apricot;
                actButton.interactable = true;
            }
            for (int i = 0; i < 4; i++)
            {
                var action = focus != null && focus.actions.Count > i + 1 ? focus.actions[i + 1] : null;
                contextActions[i] = action;
                contextButtons[i].gameObject.SetActive(action != null);
                if (action != null) contextLabels[i].text = action.label;
            }
        }

        public void SetQuickState(bool connected, bool mounted, bool pvp)
        {
            quickMounted = mounted ? 1 : 0;
            quickLabels[3].text = mounted ? "On foot" : "Ride";
            quickLabels[2].text = pvp ? "PvP on" : "PvP off";
            Recolor(quickButtons[2].GetComponent<Image>(), pvp ? Terracotta : Panel);
            foreach (var button in quickButtons) button.interactable = connected;
        }

        public void SetPhase(ConnectionPhase phase, FarmSession session)
        {
            // The welcome/retry card and the HUD are siblings under the canvas and are never
            // visible together: the card owns the screen until the session reports Connected.
            var connected = phase == ConnectionPhase.Connected;
            var showOverlay = !cinematic && !connected;
            // Cinematic (the sample tour's review captures) means the art only: no HUD plates,
            // minimap, quick buttons or joystick baked into the screenshot.
            var showHud = !showOverlay && !cinematic;
            if (overlay != null && overlay.activeSelf != showOverlay) overlay.SetActive(showOverlay);
            if (safeRoot != null && safeRoot.gameObject.activeSelf != showHud)
                safeRoot.gameObject.SetActive(showHud);
            if (phase != lastPhase)
            {
                lastPhase = phase;
                joystickPad.SetActive(connected && !cinematic);
                if (phase != ConnectionPhase.Connected) { CloseDialogue(); HideContainer(); CloseTrade(); SetIncomingTrade(null); }
                leaveButton.gameObject.SetActive(phase == ConnectionPhase.Connected);
                actButton.gameObject.SetActive(phase == ConnectionPhase.Connected);
                foreach (var button in quickButtons) button.gameObject.SetActive(phase == ConnectionPhase.Connected);
                if (phase != ConnectionPhase.Connected)
                    foreach (var button in contextButtons) button.gameObject.SetActive(false);
                connImage.color = phase == ConnectionPhase.Connected ? Moss :
                    phase == ConnectionPhase.Connecting || phase == ConnectionPhase.Reconnecting ? Apricot : Terracotta;
                if (showOverlay) ShowFailure(phase, session?.Status);
            }
            var conn = phase switch
            {
                ConnectionPhase.Connected => "Connected",
                ConnectionPhase.Connecting => "Connecting...",
                ConnectionPhase.Reconnecting => "Reconnecting...",
                ConnectionPhase.Paused => "Paused",
                _ => "Offline"
            };
            Set(ref lastConn, connText, conn);
        }

        // Kept for the connect overlay wiring; action availability now flows through SetFocus.
        public void SetActions(string actText, bool connected, bool canAct, bool canPlant, bool canWater,
            bool canHarvest, bool canSell, bool canBuy) { }

        public void WireCallbacks(Action<string, string> connect, Action leave, Action act,
            Action plant, Action water, Action harvest, Action sell, Action buy)
        {
            ConnectRequested = connect; LeaveRequested = leave;
            connectButton.onClick.AddListener(() =>
            {
                if (ConnectRequested != null) ConnectRequested(nameField.text, urlField.text);
                else WantOverlayRelaunch();
            });
            leaveButton.onClick.AddListener(() => { if (LeaveRequested != null) LeaveRequested(); });
            actButton.onClick.AddListener(() => ActPressed());
            joystickPad.GetComponent<JoystickZone>().Stick = Stick;
            RaisePrimaryAction = act; RaisePlant = plant; RaiseWater = water; RaiseHarvest = harvest;
            RaiseSell = sell; RaiseBuy = buy;
        }

        private Action RaisePrimaryAction, RaisePlant, RaiseWater, RaiseHarvest, RaiseSell, RaiseBuy;
        private FocusAction currentPrimary;

        public void SetPrimary(FocusAction action)
        {
            currentPrimary = action;
        }

        private void ActPressed()
        {
            if (currentPrimary != null) { if (ContextRequested != null) ContextRequested(currentPrimary); return; }
            if (RaisePrimaryAction != null) RaisePrimaryAction();
        }

        private void RaisePrimary() => ActPressed();

        private void RaiseQuick(string action)
        {
            if (QuickRequested != null) QuickRequested(action);
        }

        private void ShowFailure(ConnectionPhase phase, string status)
        {
            cardTitle.text = FailureNotice.Title(phase);
            cardDetail.text = string.IsNullOrEmpty(status) ? FailureNotice.Detail(phase) : status;
            var retry = FailureNotice.CanRetry(phase);
            connectButton.gameObject.SetActive(retry);
            connectLabel.text = phase == ConnectionPhase.Idle ? menuPrimary ?? "Connect" : "Retry";
            if (phase == ConnectionPhase.Idle) cardTitle.text = MenuText.Title;
        }

        public void SetMenu(string summary, string primaryLabel, string newGame, bool idle)
        {
            if (menuSummary == null) return;
            if (menuSummary.text != summary) menuSummary.text = summary;
            menuPrimary = primaryLabel;
            if (idle && connectLabel.text != primaryLabel) connectLabel.text = primaryLabel;
            var showNew = idle && !string.IsNullOrEmpty(newGame);
            if (newGameButton.gameObject.activeSelf != showNew) newGameButton.gameObject.SetActive(showNew);
            if (showNew && newGameLabel.text != newGame) newGameLabel.text = newGame;
            // Without a farm to restart, Quit takes the middle of the row instead of hanging right.
            ((RectTransform)quitButton.transform).anchoredPosition = new Vector2(showNew ? 122 : 0, -180);
        }

        private void ApplySafeArea()
        {
            var safe = Screen.safeArea;
            if (safe == lastSafe) return;
            lastSafe = safe;
            var full = new Vector2(Screen.width, Screen.height);
            safeRoot.anchorMin = safe.position / full;
            safeRoot.anchorMax = (safe.position + safe.size) / full;
        }

        private void Overlay(Transform root, string defaultName, string defaultUrl)
        {
            overlay = Stretch("Connect overlay", root).gameObject;
            var dim = overlay.AddComponent<Image>(); dim.color = Dim;
            var card = Pill("Card", overlay.transform, new Vector2(.5f, .5f), new Vector2(560, 600), Vector2.zero, Panel);
            cardTitle = Text(card, MenuText.Title, 36, Ink, new Vector2(0, 256));
            cardTitle.fontStyle = FontStyle.Bold;
            cardDetail = Text(card, "Farm, craft, trade and explore.", 18, new Color(.38f, .32f, .23f), new Vector2(0, 208));
            ((RectTransform)cardDetail.transform).sizeDelta = new Vector2(500, 54);
            // The save line gets its own inset, so it reads as the state of the farm and never
            // runs into the tagline or the failure message above it.
            var summaryPlate = Pill("Save summary", card.transform, new Vector2(.5f, .5f), new Vector2(480, 70), new Vector2(0, 136), PanelSoft);
            summaryPlate.GetComponent<Image>().sprite = page;
            menuSummary = Text(summaryPlate, MenuText.Summary(null), 16, Ink);
            ((RectTransform)menuSummary.transform).sizeDelta = new Vector2(450, 62);
            FieldLabel(card, "Farmer name", new Vector2(0, 82));
            nameField = Field("Farmer name", card.transform, defaultName, new Vector2(0, 48));
            FieldLabel(card, "Valley server", new Vector2(0, 8));
            urlField = Field("Server URL", card.transform, defaultUrl, new Vector2(0, -26));
            connectButton = Button("Connect", card.transform, new Vector2(.5f, .5f), new Vector2(280, 68), new Vector2(0, -112), Moss, 26, out connectLabel, out _);
            newGameButton = Button("New game", card.transform, new Vector2(.5f, .5f), new Vector2(230, 50), new Vector2(-122, -212), Apricot, 18, out newGameLabel, out _);
            newGameButton.onClick.AddListener(() => NewGameRequested?.Invoke());
            newGameButton.gameObject.SetActive(false);
            quitButton = Button("Quit", card.transform, new Vector2(.5f, .5f), new Vector2(230, 50), new Vector2(122, -212), PanelSoft, 18, out _, out _);
            quitButton.onClick.AddListener(() => QuitRequested?.Invoke());
        }

        private void FieldLabel(GameObject card, string label, Vector2 pos)
        {
            var text = Text(card, label, 14, new Color(.38f, .32f, .23f), pos);
            ((RectTransform)text.transform).sizeDelta = new Vector2(460, 20);
            text.alignment = TextAnchor.MiddleLeft;
        }

        private RectTransform Stretch(string name, Transform parent)
        {
            var rt = new GameObject(name).AddComponent<RectTransform>();
            rt.SetParent(parent, false); rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero; return rt;
        }

        private GameObject Pill(string name, Transform parent, Vector2 anchor, Vector2 size, Vector2 pos, Color color)
        {
            var rt = new GameObject(name).AddComponent<RectTransform>();
            rt.SetParent(parent, false); rt.anchorMin = rt.anchorMax = anchor;
            rt.sizeDelta = size; rt.anchoredPosition = pos;
            var image = rt.gameObject.AddComponent<Image>();
            // A capsule is right for a button and wrong for a page: past roughly a button's
            // height the shape becomes a lozenge, so anything bigger gets the page corner.
            image.sprite = size.y > 110f || size.x > 620f ? page : pill;
            image.type = Image.Type.Sliced;
            image.color = color;
            // A thin wood line gives plates and buttons an edge on any ground; chips and dots
            // smaller than a button stay clean.
            if (size.y >= 28f && color.a > .5f)
            {
                var edge = rt.gameObject.AddComponent<Outline>();
                edge.effectColor = Wood; edge.effectDistance = new Vector2(1.5f, -1.5f);
            }
            return rt.gameObject;
        }

        private Button Button(string label, Transform parent, Vector2 anchor, Vector2 size, Vector2 pos, Color color,
            int fontSize, out Text text, out Image image)
        {
            var go = Pill(label + " button", parent, anchor, size, pos, color);
            image = go.GetComponent<Image>();
            text = Text(go, label, fontSize, TextOn(color));
            return go.AddComponent<Button>();
        }

        private InputField Field(string label, Transform parent, string value, Vector2 pos)
        {
            var go = Pill(label, parent, new Vector2(.5f, .5f), new Vector2(460, 54), pos, new Color(1f, 1f, .97f, 1f));
            var field = go.AddComponent<InputField>();
            var area = Text(go, value, 20, Ink);
            ((RectTransform)area.transform).sizeDelta = new Vector2(420, 44);
            area.alignment = TextAnchor.MiddleLeft;
            field.textComponent = area;
            field.targetGraphic = go.GetComponent<Image>();
            field.text = value;
            return field;
        }

        private Text Text(GameObject parent, string value, int size, Color color, Vector2? pos = null)
        {
            var rt = new GameObject("Text").AddComponent<RectTransform>();
            rt.SetParent(parent.transform, false); rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f);
            rt.sizeDelta = new Vector2(520, size + 14); rt.anchoredPosition = pos ?? Vector2.zero;
            var text = rt.gameObject.AddComponent<Text>();
            text.font = font; text.text = value; text.fontSize = size; text.color = color;
            text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false;
            return text;
        }

        private static void Set(ref string cache, Text label, string value)
        {
            if (label == null || value == null || cache == value) return;
            cache = value; label.text = value;
        }

        public void ForceDismissOverlayAndRestoreSafeRoot()
        {
            if (overlay != null && overlay.activeSelf) overlay.SetActive(false);
            if (safeRoot != null) safeRoot.gameObject.SetActive(true);
        }
    }
}
