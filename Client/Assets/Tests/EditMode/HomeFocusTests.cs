using NUnit.Framework;
using StorybookFarm.Protocol;

namespace StorybookFarm.Client.Tests
{
    public sealed class HomeFocusTests
    {
        private static FarmSnapshot Farm(string cabinOwner = "", int cabinCost = 400, int nextHomeCost = 120) =>
            new FarmSnapshot
            {
                property = new PropertySnapshot
                {
                    cabinOwner = cabinOwner, cabinCost = cabinCost, nextHomeCost = nextHomeCost
                }
            };

        private static InteriorSnapshot Room(string id) => new InteriorSnapshot { id = id, name = "Hillside cabin" };

        [Test] public void AnUnownedCabinLeadsWithThePurchase()
        {
            var focus = new FarmFocus();
            focus.actions.Add(new FocusAction { action = "enter", label = "Enter" });
            HomeFocus.AddDoorActions(focus, Room("cabin"), Farm());
            Assert.That(focus.Primary.action, Is.EqualTo("buyHome"));
            Assert.That(focus.Primary.label, Is.EqualTo("Buy the cabin (400 coins)"));
            Assert.That(focus.actions.Count, Is.EqualTo(2));
        }

        [Test] public void AnOwnedCabinKeepsEnterAndNamesTheOwner()
        {
            var focus = new FarmFocus();
            focus.actions.Add(new FocusAction { action = "enter", label = "Enter" });
            HomeFocus.AddDoorActions(focus, Room("cabin"), Farm(cabinOwner: "Iris"));
            Assert.That(focus.Primary.action, Is.EqualTo("enter"));
            Assert.That(focus.title, Does.Contain("Iris"));
            Assert.That(focus.actions.Count, Is.EqualTo(1));
        }

        [Test] public void OtherDoorsAndOlderServersAreLeftAlone()
        {
            var shop = new FarmFocus();
            HomeFocus.AddDoorActions(shop, Room("shop"), Farm());
            Assert.That(shop.actions.Count, Is.EqualTo(0));
            var old = new FarmFocus();
            HomeFocus.AddDoorActions(old, Room("cabin"), Farm(cabinCost: 0));
            Assert.That(old.actions.Count, Is.EqualTo(0));
        }

        [Test] public void TheCottageHearthOffersTheUpgradeWhileOneRemains()
        {
            var focus = new FarmFocus();
            HomeFocus.AddIndoorActions(focus, "cottage", "hearth", Farm(nextHomeCost: 120));
            Assert.That(focus.actions.Count, Is.EqualTo(1));
            Assert.That(focus.Primary.action, Is.EqualTo("upgrade"));
            Assert.That(focus.Primary.item, Is.EqualTo("home"));
            Assert.That(focus.Primary.label, Is.EqualTo("Improve the cottage (120 coins)"));
        }

        [Test] public void NoUpgradeAtTheTopOrAwayFromTheCottageHearth()
        {
            var top = new FarmFocus();
            HomeFocus.AddIndoorActions(top, "cottage", "hearth", Farm(nextHomeCost: -1));
            var bed = new FarmFocus();
            HomeFocus.AddIndoorActions(bed, "cottage", "bed", Farm());
            var inn = new FarmFocus();
            HomeFocus.AddIndoorActions(inn, "inn", "hearth", Farm());
            Assert.That(top.actions.Count + bed.actions.Count + inn.actions.Count, Is.EqualTo(0));
        }

        [Test] public void TheCommandCarriesTheUpgradeItem()
        {
            var focus = new FarmFocus();
            HomeFocus.AddIndoorActions(focus, "cottage", "hearth", Farm());
            var command = focus.Primary.ToCommand();
            Assert.That(command.action, Is.EqualTo("upgrade"));
            Assert.That(command.item, Is.EqualTo("home"));
        }
    }
}
