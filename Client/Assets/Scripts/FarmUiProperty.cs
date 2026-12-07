using System;
using StorybookFarm.Protocol;
using UnityEngine;
using UnityEngine.UI;

namespace StorybookFarm.Client
{
    // The property screen: buy land, barn and well upgrades, pick a decoration to place, and take
    // the nearest one down. It draws what PropertyMenu says and raises events; FarmGame turns them
    // into server actions, so nothing here decides a price or a rule.
    public sealed partial class FarmUi
    {
        public event Action<FocusAction> PropertyActionRequested;
        public event Action<string> DecorPlaceRequested;
        public event Action RemoveNearestDecorRequested;

        private GameObject propertyPanel;
        private Text propertySummary;
        private readonly Button[] upgradeButtons = new Button[3];
        private readonly Text[] upgradeLabels = new Text[3];
        private readonly Text[] upgradeDetails = new Text[3];
        private readonly Button[] decorButtons = new Button[6];
        private readonly Text[] decorLabels = new Text[6];
        private PropertyRow[] upgradeRows = Array.Empty<PropertyRow>();
        private DecorRow[] decorRows = Array.Empty<DecorRow>();
        private string propertySignature = "!";

        public bool PropertyOpen => propertyPanel != null && propertyPanel.activeSelf;

        private void BuildPropertyButton(Transform parent, Vector2 pos, Vector2 size)
        {
            ToolButton("Property", "U", UiArt.Icon.Property, parent, new Vector2(1f, 1f), size, pos, out _).onClick.AddListener(() => ToggleProperty());
        }

        private void BuildPropertyPanel(Transform parent)
        {
            propertyPanel = Stretch("Property overlay", parent).gameObject;
            propertyPanel.AddComponent<Image>().color = Dim;
            var card = Pill("Property card", propertyPanel.transform, new Vector2(.5f, .5f), new Vector2(680, 600), Vector2.zero, Panel);
            Text(card, "Your property", 30, Ink, new Vector2(0, 245));
            propertySummary = Text(card, "", 16, Ink, new Vector2(0, 210));
            ((RectTransform)propertySummary.transform).sizeDelta = new Vector2(620, 30);
            Text(card, "Upgrades", 19, Moss, new Vector2(0, 170));
            for (int i = 0; i < upgradeButtons.Length; i++)
            {
                var index = i;
                upgradeButtons[i] = Button("Upgrade", card.transform, new Vector2(.5f, .5f), new Vector2(250, 44),
                    new Vector2(-170, 125 - i * 54), Cream, 16, out upgradeLabels[i], out _);
                upgradeButtons[i].onClick.AddListener(() => UpgradeTapped(index));
                upgradeDetails[i] = Text(card, "", 14, Ink, new Vector2(170, 125 - i * 54));
                ((RectTransform)upgradeDetails[i].transform).sizeDelta = new Vector2(300, 40);
            }
            Text(card, "Decorations", 19, Moss, new Vector2(0, -50));
            for (int i = 0; i < decorButtons.Length; i++)
            {
                var index = i;
                decorButtons[i] = Button("Decor", card.transform, new Vector2(.5f, .5f), new Vector2(300, 44),
                    new Vector2(i % 2 == 0 ? -160 : 160, -95 - (i / 2) * 54), Cream, 15,
                    out decorLabels[i], out _);
                decorButtons[i].onClick.AddListener(() => DecorTapped(index));
            }
            Button("Take down nearest", card.transform, new Vector2(.5f, 0f), new Vector2(240, 44), new Vector2(-150, 40),
                Sky, 16, out _, out _).onClick.AddListener(() => RemoveNearestDecorRequested?.Invoke());
            Button("Close", card.transform, new Vector2(.5f, 0f), new Vector2(180, 44), new Vector2(150, 40),
                Terracotta, 18, out _, out _).onClick.AddListener(() => ToggleProperty(false));
            propertyPanel.SetActive(false);
        }

        public void ToggleProperty(bool? open = null)
        {
            if (propertyPanel == null) return;
            var next = open ?? !propertyPanel.activeSelf;
            propertyPanel.SetActive(next);
            if (!next) return;
            propertySignature = "!";
            craftPanel.SetActive(false); shopPanel.SetActive(false); bagPanel.SetActive(false);
            ToggleMap(false); CloseTrade(); HideContainer(); CloseDialogue();
        }

        // Redrawn only when a price, a tier or the purse changes, so an open screen costs nothing
        // on the frames in between.
        public void RefreshProperty(FarmSnapshot farm)
        {
            if (!PropertyOpen) return;
            var property = farm?.property;
            var coins = farm?.coins ?? 0;
            var signature = coins + "|" + (property == null ? "-" : property.landTier + "," + property.barnTier + "," +
                                           property.wellTier + "," + (property.decor?.Length ?? 0));
            if (signature == propertySignature) return;
            propertySignature = signature;
            propertySummary.text = PropertyMenu.Summary(property, coins);
            upgradeRows = PropertyMenu.Upgrades(property, coins);
            for (int i = 0; i < upgradeButtons.Length; i++)
            {
                var row = i < upgradeRows.Length ? (PropertyRow?)upgradeRows[i] : null;
                upgradeButtons[i].gameObject.SetActive(row.HasValue);
                upgradeDetails[i].gameObject.SetActive(row.HasValue);
                if (!row.HasValue) continue;
                upgradeLabels[i].text = row.Value.ButtonText;
                upgradeDetails[i].text = row.Value.Detail;
                upgradeButtons[i].GetComponent<Image>().color = row.Value.Enabled ? Cream : Grey;
            }
            decorRows = PropertyMenu.DecorShelf(property, coins);
            for (int i = 0; i < decorButtons.Length && i < decorRows.Length; i++)
            {
                decorLabels[i].text = decorRows[i].ButtonText;
                decorButtons[i].GetComponent<Image>().color = decorRows[i].Enabled ? Cream : Grey;
            }
        }

        private void UpgradeTapped(int index)
        {
            if (index >= upgradeRows.Length) return;
            var row = upgradeRows[index];
            if (row.Cost < 0) { ShowFeedback("The " + row.Item + " is already at its best.", false); return; }
            if (!row.Enabled) { ShowFeedback("You need " + row.Cost + " coins for that.", false); return; }
            PropertyActionRequested?.Invoke(PropertyMenu.Upgrade(row.Item));
        }

        private void DecorTapped(int index)
        {
            if (index >= decorRows.Length) return;
            var row = decorRows[index];
            if (!row.Enabled) { ShowFeedback(row.Why, false); return; }
            ToggleProperty(false);
            DecorPlaceRequested?.Invoke(row.Kind);
        }
    }
}
