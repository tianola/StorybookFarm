using NUnit.Framework;
using StorybookFarm.Protocol;
using UnityEngine;

namespace StorybookFarm.Client.Tests
{
    public sealed class PropertyMenuTests
    {
        private static PropertySnapshot Property(int landTier = 0, int nextLand = 80, int nextBarn = 50, int nextWell = 60,
            params DecorSnapshot[] decor) => new PropertySnapshot
        {
            landTier = landTier, landRadius = 12f, nextLandCost = nextLand,
            barnTier = 0, barnCapacity = 60, nextBarnCost = nextBarn,
            wellTier = 0, growPercent = 100, nextWellCost = nextWell,
            decor = decor
        };

        // The same line sits in FarmUpgradeTests.Decoration_shelf_matches_the_client_menu: change
        // the server's shelf and both pins have to move together.
        [Test] public void ShelfMatchesTheServerCatalogue() =>
            Assert.That(PropertyMenu.ShelfSignature(),
                Is.EqualTo("hedge:15:1:0,lantern:30:2:0,flowerbed:45:3:1,scarecrow:80:5:1,bench:120:6:2,fountain:300:15:3"));

        [Test] public void UpgradesAreOfferedForLandBarnAndWell()
        {
            var rows = PropertyMenu.Upgrades(Property(), 100);
            Assert.That(rows.Length, Is.EqualTo(3));
            Assert.That(rows[0].Item, Is.EqualTo("land"));
            Assert.That(rows[1].Item, Is.EqualTo("barn"));
            Assert.That(rows[2].Item, Is.EqualTo("well"));
            Assert.That(rows[0].ButtonText, Is.EqualTo("Land  ·  80c"));
        }

        [Test] public void AnUpgradeIsEnabledOnlyWhenTheFarmCanPayForIt()
        {
            var rows = PropertyMenu.Upgrades(Property(), 60);
            Assert.That(rows[0].Enabled, Is.False);   // land 80
            Assert.That(rows[1].Enabled, Is.True);    // barn 50
            Assert.That(rows[2].Enabled, Is.True);    // well 60 exactly
        }

        [Test] public void AMaxedUpgradeShowsBestAndCannotBeBought()
        {
            var rows = PropertyMenu.Upgrades(Property(nextWell: -1), 5000);
            Assert.That(rows[2].Cost, Is.EqualTo(-1));
            Assert.That(rows[2].Enabled, Is.False);
            Assert.That(rows[2].ButtonText, Is.EqualTo("Well  ·  best"));
        }

        [Test] public void TheSummaryNamesTheCharmBonusOnlyWhenThereIsOne()
        {
            var plain = Property(); plain.charm = 3;
            Assert.That(PropertyMenu.Summary(plain, 50), Does.Not.Contain("on crops"));
            var pretty = Property(); pretty.charm = 21; pretty.charmBonusPercent = 5;
            Assert.That(PropertyMenu.Summary(pretty, 50), Does.Contain("charm 21 (+5% on crops)"));
        }

        [Test] public void NoPropertyMeansNoRows()
        {
            Assert.That(PropertyMenu.Upgrades(null, 100), Is.Empty);
            Assert.That(PropertyMenu.Summary(null, 100), Does.Contain("Connect"));
        }

        [Test] public void DecorNeedsTheLandTierAndTheCoins()
        {
            var rows = PropertyMenu.DecorShelf(Property(landTier: 0), 1000);
            Assert.That(rows[0].Enabled, Is.True);    // hedge, tier 0
            Assert.That(rows[2].Enabled, Is.False);   // flower bed needs tier 1
            Assert.That(rows[2].Why, Does.Contain("tier 1"));
            var poor = PropertyMenu.DecorShelf(Property(landTier: 3), 20);
            Assert.That(poor[0].Enabled, Is.True);    // hedge 15
            Assert.That(poor[1].Enabled, Is.False);   // lantern 30
            Assert.That(poor[1].Why, Does.Contain("30"));
        }

        [Test] public void AFullGardenTakesNoMoreDecor()
        {
            var many = new DecorSnapshot[PropertyMenu.MaxDecor];
            for (int i = 0; i < many.Length; i++) many[i] = new DecorSnapshot { id = i, kind = "hedge", x = i * 3, z = 0 };
            var rows = PropertyMenu.DecorShelf(Property(landTier: 3, decor: many), 1000);
            Assert.That(rows[0].Enabled, Is.False);
            Assert.That(rows[0].Why, Does.Contain("full"));
        }

        [Test] public void NearestDecorIsTheClosestOneInReach()
        {
            var p = Property(decor: new[]
            {
                new DecorSnapshot { id = 1, kind = "hedge", x = 3, z = 0 },
                new DecorSnapshot { id = 2, kind = "lantern", x = 0, z = 0 },
                new DecorSnapshot { id = 3, kind = "bench", x = 30, z = 30 }
            });
            Assert.That(PropertyMenu.NearestDecor(p, new Vector2(.5f, 0)).id, Is.EqualTo(2));
            Assert.That(PropertyMenu.NearestDecor(p, new Vector2(20, 20)), Is.Null);
            Assert.That(PropertyMenu.NearestDecor(null, Vector2.zero), Is.Null);
        }

        [Test] public void TapsBecomeTheServersActions()
        {
            var upgrade = PropertyMenu.Upgrade("barn").ToCommand();
            Assert.That(upgrade.action, Is.EqualTo("upgrade"));
            Assert.That(upgrade.item, Is.EqualTo("barn"));
            var place = PropertyMenu.PlaceDecor("lantern", new Vector2(6, -3)).ToCommand();
            Assert.That(place.action, Is.EqualTo("placeDecor"));
            Assert.That(place.item, Is.EqualTo("lantern"));
            Assert.That(place.plotX, Is.EqualTo(6f));
            Assert.That(place.plotZ, Is.EqualTo(-3f));
            var remove = PropertyMenu.RemoveDecor(4).ToCommand();
            Assert.That(remove.action, Is.EqualTo("removeDecor"));
            Assert.That(remove.plotId, Is.EqualTo(4));
        }
    }

    // The screen is a real panel of the HUD, so these build one and drive it the way the keys do:
    // Escape in FarmGame calls ToggleProperty(false) along with the other panels.
    public sealed class PropertyPanelTests
    {
        private FarmUi ui;
        private GameObject hud;

        [SetUp] public void Build()
        {
            ui = new FarmUi();
            ui.Build("Tester", "http://127.0.0.1:1");
            hud = GameObject.Find("Valley HUD");
        }

        [TearDown] public void Clear()
        {
            if (hud != null) Object.DestroyImmediate(hud);
        }

        [Test] public void OpeningTheScreenCountsAsAnOpenPanelAndEscapeClosesIt()
        {
            Assert.That(ui.PropertyOpen, Is.False);
            ui.ToggleProperty(true);
            Assert.That(ui.PropertyOpen, Is.True);
            Assert.That(ui.PanelsOpen, Is.True);   // movement and the action keys stand down while it is up
            ui.ToggleProperty(false);               // what the Escape key does
            Assert.That(ui.PropertyOpen, Is.False);
            Assert.That(ui.PanelsOpen, Is.False);
        }

        [Test] public void ToggleWithoutAnArgumentFlipsIt()
        {
            ui.ToggleProperty();
            Assert.That(ui.PropertyOpen, Is.True);
            ui.ToggleProperty();
            Assert.That(ui.PropertyOpen, Is.False);
        }
    }
}
