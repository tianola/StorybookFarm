using UnityEngine;
using UnityEngine.UI;

namespace StorybookFarm.Client
{
    // The contextual cards: crafting, shop and market, conversation, storage and trade.
    // They share one page: a title and a one-line reason at the top, a ruled line, the work in
    // the middle (two framed columns when there are two sides to the deal), and the way out at
    // the bottom. Every card closes the same way: a Close button bottom-right and Esc.
    public sealed partial class FarmUi
    {
        private static readonly Color Muted = new Color(.38f, .32f, .23f, 1f);
        private Text shopPurse;

        private GameObject Modal(string name, Transform parent, Vector2 size, string title, string subtitle, out Text subtitleText)
        {
            var overlay = Stretch(name + " overlay", parent).gameObject;
            overlay.AddComponent<Image>().color = Dim;
            var card = Pill(name + " card", overlay.transform, new Vector2(.5f, .5f), size, Vector2.zero, Panel);
            var half = size.y * .5f;
            var heading = Text(card, title, 30, Ink, new Vector2(0, half - 34));
            heading.fontStyle = FontStyle.Bold;
            subtitleText = Text(card, subtitle, 16, Muted, new Vector2(0, half - 68));
            ((RectTransform)subtitleText.transform).sizeDelta = new Vector2(size.x - 60, 24);
            Rule(card, half - 90, size.x - 60);
            return card;
        }

        private void Rule(GameObject card, float y, float width)
        {
            var line = Pill("Rule", card.transform, new Vector2(.5f, .5f), new Vector2(width, 2), new Vector2(0, y), Wood);
            line.GetComponent<Image>().raycastTarget = false;
        }

        private Button CloseButton(GameObject card, System.Action action)
        {
            var close = Button("Close  Esc", card.transform, new Vector2(1f, 0f), new Vector2(150, 44), new Vector2(-96, 40), PanelSoft, 17, out _, out _);
            close.onClick.AddListener(() => action());
            return close;
        }

        // A framed column for one side of a deal. Children are positioned from its centre.
        private GameObject Column(GameObject card, string name, Vector2 size, Vector2 pos)
        {
            var column = Pill(name, card.transform, new Vector2(.5f, .5f), size, pos, PanelSoft);
            column.GetComponent<Image>().sprite = page;
            return column;
        }

        // A list row: the name on the left, an optional chip on the right.
        private Button RowButton(string label, string chip, Transform parent, Vector2 size, Vector2 pos, out Text text, out Image image)
        {
            var button = Button(label, parent, new Vector2(.5f, .5f), size, pos, Cream, 17, out text, out image);
            var rt = text.rectTransform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(16, 0); rt.offsetMax = new Vector2(chip == null ? -12 : -82, 0);
            text.alignment = TextAnchor.MiddleLeft;
            if (chip != null)
            {
                var tag = Pill("Price", button.transform, new Vector2(1f, .5f), new Vector2(66, size.y - 16), new Vector2(-42, 0), Apricot);
                tag.GetComponent<Image>().raycastTarget = false;
                var price = Text(tag, chip, 16, Ink);
                ((RectTransform)price.transform).sizeDelta = new Vector2(64, 24);
            }
            return button;
        }

        private void Panels(Transform parent)
        {
            // ---- crafting ----
            var craft = Modal("Craft", parent, new Vector2(680, 560), "Crafting", "Pick a recipe, then press Craft with the marker in the gold.", out _);
            craftPanel = craft.transform.parent.gameObject;
            var strip = Pill("Recipe detail", craft.transform, new Vector2(.5f, .5f), new Vector2(620, 34), new Vector2(0, 160), PanelSoft);
            recipeDetail = Text(strip, "", 16, Ink);
            ((RectTransform)recipeDetail.transform).sizeDelta = new Vector2(600, 30);
            var bar = Pill("Precision back", craft.transform, new Vector2(.5f, .5f), new Vector2(420, 22), new Vector2(0, 116), new Color(.42f, .30f, .19f, .75f));
            var sweet = Pill("Sweet spot", bar.transform, new Vector2(.5f, .5f), new Vector2(90, 18), Vector2.zero, new Color(1f, .85f, .4f, .75f));
            sweet.transform.SetAsFirstSibling();
            var markerGo = Pill("Marker", bar.transform, new Vector2(0f, .5f), new Vector2(10, 30), Vector2.zero, Color.white);
            markerRect = (RectTransform)markerGo.transform;
            markerFill = Pill("Marker fill", bar.transform, new Vector2(0f, .5f), new Vector2(0, 18), Vector2.zero, Apricot).GetComponent<Image>();
            markerFill.rectTransform.pivot = new Vector2(0f, .5f);
            precisionLabel = Text(craft, "Precision", 15, Muted, new Vector2(0, 90));
            for (int i = 0; i < 8; i++)
            {
                var index = i;
                var button = Button("Recipe", craft.transform, new Vector2(.5f, .5f), new Vector2(300, 42),
                    new Vector2(i % 2 == 0 ? -160 : 160, 50 - (i / 2) * 50), Cream, 16, out var label, out var image);
                image.sprite = pill;
                button.onClick.AddListener(() => SelectRecipe(index));
                recipeButtons[i] = button; recipeLabels[i] = label;
            }
            Button("More recipes", craft.transform, new Vector2(0f, 0f), new Vector2(150, 44), new Vector2(96, 40), Sky, 17, out _, out _)
                .onClick.AddListener(() => { recipePage = (recipePage + 1) % RecipePageCount(); RefreshRecipes(); });
            Button("Craft", craft.transform, new Vector2(.5f, 0f), new Vector2(200, 52), new Vector2(0, 40), Moss, 22, out _, out _)
                .onClick.AddListener(() => { if (CraftRequested != null) CraftRequested(selectedRecipe, Precision); });
            CloseButton(craft, () => ToggleCraft(false));
            craftPanel.SetActive(false);

            // ---- shop and market ----
            var shop = Modal("Shop", parent, new Vector2(680, 560), "General store", "Seeds, tools and provisions.", out _);
            shopPanel = shop.transform.parent.gameObject;
            shopCard = shop;
            shopTitle = shop.transform.Find("Text").GetComponent<Text>();
            var purse = Pill("Purse", shop.transform, new Vector2(1f, 1f), new Vector2(120, 30), new Vector2(-84, -34), new Color(1f, .86f, .52f));
            shopPurse = Text(purse, "", 16, Ink);
            ((RectTransform)shopPurse.transform).sizeDelta = new Vector2(116, 26);
            BuildShopEntries();
            marketActions = new GameObject("Market produce actions", typeof(RectTransform));
            marketActions.transform.SetParent(shop.transform, false);
            var slots = new[] { -210f, 0f, 210f };
            var labels = new[] { "Buy seeds  3c", "Sell harvest", "Sell goods" };
            var verbs = new[] { "buySeeds", "sell", "sellAll" };
            for (int i = 0; i < 3; i++)
            {
                var verb = verbs[i];
                Button(labels[i], marketActions.transform, new Vector2(.5f, .5f), new Vector2(196, 46), new Vector2(slots[i], -150), Cream, 17, out _, out _)
                    .onClick.AddListener(() => MarketRequested?.Invoke(verb));
            }
            marketActions.SetActive(false);
            CloseButton(shop, () => ToggleShop(false));
            shopPanel.SetActive(false);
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
                var button = RowButton(entry[1], entry[2] + "c", shopCard.transform, new Vector2(300, 54),
                    new Vector2(i % 2 == 0 ? -160 : 160, 120 - (i / 2) * 64), out _, out var image);
                image.sprite = pill;
                var id = entry[0];
                button.onClick.AddListener(() => { if (BuyRequested != null) BuyRequested(id); });
                shopEntries.Add(button.gameObject);
            }
        }

        // A conversation card built entirely from snapshot data: the server sends the greeting,
        // quest, objective and reward text, so content lives in one place.
        private void Dialogue(Transform parent)
        {
            var card = Modal("Dialogue", parent, new Vector2(680, 580), "", "", out npcRoleText);
            npcPanel = card.transform.parent.gameObject;
            npcNameText = card.transform.Find("Text").GetComponent<Text>();
            var greeting = Pill("Greeting", card.transform, new Vector2(.5f, .5f), new Vector2(620, 90), new Vector2(0, 144), PanelSoft);
            greeting.GetComponent<Image>().sprite = page;
            npcGreetingText = Text(greeting, "", 18, Ink);
            ((RectTransform)npcGreetingText.transform).sizeDelta = new Vector2(580, 80);
            npcGreetingText.fontStyle = FontStyle.Italic;
            var quest = Pill("Quest", card.transform, new Vector2(.5f, .5f), new Vector2(620, 232), new Vector2(0, -36), Cream);
            quest.GetComponent<Image>().sprite = page;
            var tag = Text(quest, "QUEST", 14, Moss, new Vector2(0, 98));
            tag.fontStyle = FontStyle.Bold;
            npcQuestTitleText = Text(quest, "", 24, Terracotta, new Vector2(0, 68));
            npcQuestTitleText.fontStyle = FontStyle.Bold;
            npcQuestSummaryText = Text(quest, "", 16, Ink, new Vector2(0, 24));
            ((RectTransform)npcQuestSummaryText.transform).sizeDelta = new Vector2(580, 60);
            npcProgressText = Text(quest, "", 16, Muted, new Vector2(0, -30));
            ((RectTransform)npcProgressText.transform).sizeDelta = new Vector2(580, 30);
            npcRewardText = Text(quest, "", 16, Moss, new Vector2(0, -58));
            ((RectTransform)npcRewardText.transform).sizeDelta = new Vector2(580, 28);
            npcStatusText = Text(quest, "", 15, Muted, new Vector2(0, -88));
            ((RectTransform)npcStatusText.transform).sizeDelta = new Vector2(580, 26);
            npcAcceptButton = Button("Accept quest", card.transform, new Vector2(0f, 0f), new Vector2(190, 48),
                new Vector2(120, 40), Moss, 19, out _, out _);
            npcAcceptButton.onClick.AddListener(() => ChooseQuest("acceptQuest"));
            npcTurnInButton = Button("Turn in", card.transform, new Vector2(0f, 0f), new Vector2(190, 48),
                new Vector2(120, 40), Apricot, 19, out _, out _);
            npcTurnInButton.onClick.AddListener(() => ChooseQuest("turnInQuest"));
            CloseButton(card, HideNpc);
            npcPanel.SetActive(false);
        }

        // Chests and trunks share one panel: the container on the left, the pack on the right,
        // with one row per item so a controller or touch screen can reach every transfer.
        private void Containers(Transform parent)
        {
            var card = Modal("Container", parent, new Vector2(800, 580), "Storage", "Move things between the chest and your pack.", out _);
            containerPanel = card.transform.parent.gameObject;
            containerTitle = card.transform.Find("Text").GetComponent<Text>();
            var left = Column(card, "Stored column", new Vector2(360, 340), new Vector2(-196, -10));
            var right = Column(card, "Pack column", new Vector2(360, 340), new Vector2(196, -10));
            containerLeft = Text(left, "", 18, Ink, new Vector2(0, 148));
            ((RectTransform)containerLeft.transform).sizeDelta = new Vector2(330, 30);
            containerLeft.fontStyle = FontStyle.Bold;
            containerRight = Text(right, "", 18, Ink, new Vector2(0, 148));
            ((RectTransform)containerRight.transform).sizeDelta = new Vector2(330, 30);
            containerRight.fontStyle = FontStyle.Bold;
            for (int i = 0; i < 5; i++)
            {
                var index = i;
                var take = RowButton("Take", null, left.transform, new Vector2(330, 46), new Vector2(0, 96 - i * 54), out var takeLabel, out var takeImage);
                takeImage.sprite = pill;
                take.onClick.AddListener(() => Transfer("takeItem", takeItems[index]));
                takeButtons[i] = take; takeLabels[i] = takeLabel;
                take.gameObject.SetActive(false);

                var store = RowButton("Store", null, right.transform, new Vector2(330, 46), new Vector2(0, 96 - i * 54), out var storeLabel, out var storeImage);
                storeImage.sprite = pill;
                store.onClick.AddListener(() => Transfer("store", storeItems[index]));
                storeButtons[i] = store; storeLabels[i] = storeLabel;
                store.gameObject.SetActive(false);
            }
            Button("More pack items", card.transform, new Vector2(0f, 0f), new Vector2(170, 44), new Vector2(110, 40),
                Sky, 17, out _, out _).onClick.AddListener(() => { storePage++; containerSignature = "!"; });
            CloseButton(card, HideContainer);
            containerPanel.SetActive(false);
        }

        // ---- social: the barter composer and the incoming-offer banner ----

        private void Trade(Transform parent)
        {
            var card = Modal("Trade", parent, new Vector2(800, 580), "Trade", "Pick one thing to give and one to get. Leave the second empty for a gift.", out _);
            tradePanel = card.transform.parent.gameObject;
            tradeTitle = card.transform.Find("Text").GetComponent<Text>();
            var give = Column(card, "Give column", new Vector2(360, 330), new Vector2(-196, -6));
            var get = Column(card, "Get column", new Vector2(360, 330), new Vector2(196, -6));
            tradeGiveLabel = Text(give, "You give", 19, Ink, new Vector2(0, 144));
            tradeGiveLabel.fontStyle = FontStyle.Bold;
            ((RectTransform)tradeGiveLabel.transform).sizeDelta = new Vector2(330, 30);
            tradeWantLabel = Text(get, "You get", 19, Ink, new Vector2(0, 144));
            tradeWantLabel.fontStyle = FontStyle.Bold;
            ((RectTransform)tradeWantLabel.transform).sizeDelta = new Vector2(330, 30);
            for (int i = 0; i < 4; i++)
            {
                var index = i;
                var mine = RowButton("Give", null, give.transform, new Vector2(330, 46), new Vector2(0, 90 - i * 56), out var mineLabel, out var mineImage);
                mineImage.sprite = pill;
                mine.onClick.AddListener(() => SelectTradeItem(true, index));
                tradeMineButtons[i] = mine; tradeMineLabels[i] = mineLabel;
                mine.gameObject.SetActive(false);

                var theirs = RowButton("Get", null, get.transform, new Vector2(330, 46), new Vector2(0, 90 - i * 56), out var theirLabel, out var theirImage);
                theirImage.sprite = pill;
                theirs.onClick.AddListener(() => SelectTradeItem(false, index));
                tradeTheirsButtons[i] = theirs; tradeTheirsLabels[i] = theirLabel;
                theirs.gameObject.SetActive(false);
            }
            Button("Send offer", card.transform, new Vector2(0f, 0f), new Vector2(210, 52), new Vector2(125, 40),
                Moss, 22, out _, out _).onClick.AddListener(SendTradeOffer);
            Button("Clear", card.transform, new Vector2(0f, 0f), new Vector2(120, 44), new Vector2(312, 40),
                Sky, 18, out _, out _).onClick.AddListener(() =>
            {
                tradeGiveItem = ""; tradeWantItem = ""; tradeSignature = "!"; RefreshTradeLabels();
            });
            CloseButton(card, CloseTrade);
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
    }
}
