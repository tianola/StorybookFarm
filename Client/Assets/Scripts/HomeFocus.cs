using StorybookFarm.Protocol;

namespace StorybookFarm.Client
{
    // The two home actions the world offers next to the rest of the focus list: buy the cabin at
    // its door, and improve the cottage at its hearth. The server decides everything (price,
    // ownership, whether the farm can pay); this only words the offer from the snapshot. A server
    // that predates the home fields sends zeros, which read here as "nothing to offer".
    public static class HomeFocus
    {
        public const string CottageId = "cottage";
        public const string CabinId = "cabin";

        // At a room's door. An unowned cabin leads with the purchase, because entering it would only
        // be refused; an owned one names the owner so a second player knows why the door is shut.
        public static void AddDoorActions(FarmFocus focus, InteriorSnapshot room, FarmSnapshot farm)
        {
            if (focus == null || room == null || room.id != CabinId || farm?.property == null) return;
            var property = farm.property;
            if (property.cabinCost <= 0) return;
            if (string.IsNullOrEmpty(property.cabinOwner))
            {
                focus.title = room.name + "  for sale";
                focus.actions.Insert(0, new FocusAction
                {
                    action = "buyHome", label = "Buy the cabin (" + property.cabinCost + " coins)"
                });
            }
            else focus.title = room.name + "  " + property.cabinOwner + "'s";
        }

        // At the cottage hearth, while a better cottage is still on offer.
        public static void AddIndoorActions(FarmFocus focus, string roomId, string fixtureKind, FarmSnapshot farm)
        {
            if (focus == null || roomId != CottageId || fixtureKind != "hearth" || farm?.property == null) return;
            var cost = farm.property.nextHomeCost;
            if (cost <= 0) return;
            focus.actions.Add(new FocusAction
            {
                action = "upgrade", item = "home", label = "Improve the cottage (" + cost + " coins)"
            });
        }
    }
}
