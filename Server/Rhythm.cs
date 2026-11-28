#nullable enable
namespace StorybookFarm.Server;

// The village's daily schedule, authored against the server clock (WorldClock hour 0-24).
// One owner: the market's shop hours, the office's shift window, where each villager stands
// and what they are doing this hour, and which chore the task board offers today. Everything
// here is a pure function of the WorldTime, so a snapshot, an action and a test all agree
// without shared mutable state.
public static class Rhythm
{
    // The steward runs the chore board; the board's quest rotates on him alone.
    public const string StewardId = "odo";

    // The open-world market stall keeps farmer hours, planted and tended independently.
    public const float MarketOpenHour = 7f, MarketCloseHour = 19f;

    // The office accepts walk-in shifts until an hour before its doors close, so nobody is
    // clocked in when the room shuts for the night.
    public const float ShiftOpenHour = 8f, ShiftCloseHour = 17f;

    public static bool MarketOpen(float hour) => hour >= MarketOpenHour && hour < MarketCloseHour;

    public static string MarketHoursLabel =>
        MarketOpenHour.ToString("00") + ":00\u2013" + MarketCloseHour.ToString("00") + ":00";

    public static bool ShiftOpen(float hour) => hour >= ShiftOpenHour && hour < ShiftCloseHour;

    public static string ShiftHoursLabel =>
        ShiftOpenHour.ToString("00") + ":00\u2013" + ShiftCloseHour.ToString("00") + ":00";

    // ---- daily chores ----

    // One of three chores is on the board each game day, rotating from day 1 at seed 1:
    // day 1 berries, day 2 fiber, day 3 wood, day 4 berries again. The rotation is a pure
    // function of the day, so every client and every test sees the same board.
    public static string DailyQuestId(int day) => "dailyChore" + (1 + Mod(day - 1, 3));

    public static QuestDef DailyQuest(int day) => QuestCatalog.Find(DailyQuestId(day))!;

    // Only the chore currently published on the board can be accepted; chores rotate out at
    // midnight of the server clock. Turn-ins stay valid after rotation so honest work done
    // the evening before is never lost.
    public static bool IsOfferedToday(QuestDef quest, int day) =>
        quest.Daily && quest.Id == DailyQuestId(day);

    public static string BoardLabel(int day) => DailyQuest(day).Title;

    private static int Mod(int value, int m) => ((value % m) + m) % m;

    // ---- villager posts ----

    // Where a villager stands and what they are doing this hour. Posture is a terse state the
    // client stages ("asleep" is staged lying down, everything else stands); the activity is
    // the readable line the focus card shows.
    public sealed record Post(float X, float Z, string Posture, string Activity);

    // One authored block: applies from From (inclusive) while hour < To; To may spill past 24
    // to express a wrap past midnight. Rows are checked in order, first match wins.
    private sealed record Shift(int From, int To, float X, float Z, string Posture, string Activity);

    private static readonly Dictionary<string, Shift[]> Schedules = new(StringComparer.Ordinal)
    {
        ["mira"] = new[]
        {
            new Shift( 7, 19, -10f, 29f, "working", "Tending the hedgerows"),
            new Shift(19, 21,  -1.5f, 11.5f, "trading", "Selling remedies at the market"),
            new Shift(21, 31, -6.6f, 5.6f, "asleep", "Asleep by the cottage"),
        },
        ["holt"] = new[]
        {
            new Shift( 8, 19, 2.4f, 32.4f, "working", "Holding court at the well"),
            new Shift(19, 21, -3f, 30.5f, "strolling", "Strolling the village green"),
            new Shift(21, 32, -6.6f, 5.6f, "asleep", "Asleep by the cottage"),
        },
        ["bran"] = new[]
        {
            new Shift( 5, 19, -42f, 18f, "working", "Watching the treeline"),
            new Shift(19, 21, -40.5f, 16.2f, "idle", "Sitting by his campfire"),
            new Shift(21, 29, -40.6f, 15.8f, "asleep", "Asleep in the bracken"),
        },
        ["tomas"] = new[]
        {
            new Shift( 7, 19, 59f, -59f, "working", "Hammering at the forge"),
            new Shift(19, 21, 58.4f, -57.6f, "trading", "Polishing locks and hinges"),
            new Shift(21, 31, 58.1f, -60.9f, "asleep", "Asleep over the forge"),
        },
        ["ada"] = new[]
        {
            new Shift( 6, 21, 9f, 64f, "working", "Wandering the ruins"),
            new Shift(21, 30, 8.2f, 62.2f, "asleep", "Asleep on the ruin steps"),
        },
        [StewardId] = new[]
        {
            new Shift( 6, 20, 5f, 29f, "working", "Tending the chore board"),
            new Shift(20, 30, 5.4f, 31.2f, "asleep", "Asleep by the well"),
        },
    };

    public static Post Stage(NpcDef npc, WorldTime time)
    {
        var hour = Mod2(time.Hour);
        if (Schedules.TryGetValue(npc.Id, out var blocks))
        {
            foreach (var block in blocks)
                if (hour >= block.From && hour < block.To)
                    return new Post(block.X, block.Z, block.Posture, block.Activity);
        }
        // Authored schedule misses and villagers without one: indoor staff keep the room's
        // clock (awake at their post while the doors are open, asleep once it shuts), outdoor
        // regulars keep their place through the dark hours.
        var room = InteriorCatalog.Find(npc.InteriorId);
        if (room is not null)
        {
            return InteriorCatalog.IsOpen(room, hour)
                ? new Post(npc.X, npc.Z, "working", "At their post in " + room.Name)
                : new Post(npc.X, npc.Z, "asleep", "Asleep while " + room.Name + " is shut");
        }
        return time.Night
            ? new Post(npc.X, npc.Z, "asleep", "Asleep at their post")
            : new Post(npc.X, npc.Z, "working", "Minding " + npc.Place);
    }

    private static float Mod2(float hour)
    {
        while (hour >= 24f) hour -= 24f;
        while (hour < 0f) hour += 24f;
        return hour;
    }
}
