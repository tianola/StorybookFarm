using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;
using Xunit.Abstractions;

namespace StorybookFarm.Tests;

// A scripted week: one player who only farms the six starting beds and takes office shifts, with
// real walking time on the clock. It drinks at the well and eats what it carries, because a week
// is longer than a body lasts on nothing. It leaves out gathering, quests, fights and trading, so
// it is the floor of what a week pays, not the ceiling. The sinks in EconomyTuningTests are tuned
// against this figure. Days 0-5 are spring and day 6 is the first day of summer.
public sealed class WeekEconomyTests
{
    private readonly ITestOutputHelper output;
    public WeekEconomyTests(ITestOutputHelper output) => this.output = output;

    public sealed record Week(int Coins, int Shifts, int Harvests, int Collapses, double SpringPerMinute,
        double SummerPerMinute);

    public static Week PlayWeek(int days = 7, ITestOutputHelper? log = null)
    {
        var w = new TestWorld(growSeconds: FarmRules.DefaultGrowSeconds);
        var me = w.Player("Bot");
        var t = me.token;
        var end = days * 1440.0;
        double elapsed = 0, lastShift = -999;
        int shifts = 0, harvests = 0, spentOnSeeds = 0, collapses = 0;
        int? coinsAtSummer = null;
        var springEnd = WorldClock.DaysPerSeason * WorldClock.DaySeconds;
        var started = w.Snapshot(t).serverUnixMs;
        double Now() => (w.Snapshot(t).serverUnixMs - started) / 1000.0;

        while ((elapsed = Now()) < end)
        {
            var snap = w.Snapshot(t);
            var worldTime = WorldClock.At(snap.world.worldStartUnixMs, snap.serverUnixMs);
            if (coinsAtSummer is null && elapsed >= springEnd) coinsAtSummer = snap.coins;
            var body = snap.players.Single(p => p.name == "Bot");
            if (body.thirst < 35)
            {
                w.Walk(t, 0f, 30f, t);
                if (w.Act(t, "drink").message.StartsWith("You collapsed")) collapses++;
            }
            if (body.hunger < 30) w.Act(t, "eatBest");
            var anyReady = false;
            foreach (var plot in snap.plots.Where(p => p.id < FarmRules.BasePlotCount))
            {
                var pos = FarmRules.PlotPosition(plot.id);
                if (plot.stage == "ready")
                {
                    w.Walk(t, pos.X, pos.Z, t);
                    if (w.Act(t, "harvest", plot.id).ok) harvests++;
                    anyReady = true;
                }
                else if (plot.stage == "empty" && plot.richness >= FarmRules.PoorSoil && snap.seeds > 0)
                {
                    w.Walk(t, pos.X, pos.Z, t);
                    if (w.Act(t, "plant", plot.id).ok) w.Act(t, "water", plot.id);
                }
            }
            snap = w.Snapshot(t);
            if (snap.harvest > 0 && (snap.harvest >= 6 || !anyReady))
            {
                w.Walk(t, FarmRules.MarketX, FarmRules.MarketZ, t);
                w.Act(t, "sell");
                snap = w.Snapshot(t);
                for (var i = snap.seeds; i < 6 && snap.coins >= FarmRules.SeedPrice; i++)
                {
                    if (!w.Act(t, "buySeeds").ok) break;
                    spentOnSeeds += FarmRules.SeedPrice;
                    snap = w.Snapshot(t);
                }
            }
            elapsed = Now();
            if (Rhythm.ShiftOpen((float)worldTime.Hour) && elapsed - lastShift >= 120 + 60)
            {
                w.Walk(t, 60f, -57f + 3f, t);
                var shift = w.Act(t, "work");
                if (shift.message.StartsWith("You collapsed")) collapses++;
                if (shift.ok) { shifts++; lastShift = Now(); }
                // A refused shift still lets time pass, so the loop can never spin on one instant.
                else w.Advance(5, t);
            }
            else w.Advance(5, t);
        }
        var coins = w.Snapshot(t).coins;
        var springDays = Math.Min(days, WorldClock.DaysPerSeason);
        var springCoins = coinsAtSummer ?? coins;
        var spring = springCoins / (springDays * 24.0);
        var summer = days > springDays ? (coins - springCoins) / ((days - springDays) * 24.0) : 0;
        log?.WriteLine($"days={days} coins={coins} shifts={shifts} harvests={harvests} seedsSpent={spentOnSeeds} " +
                       $"collapses={collapses} springPerMin={spring:F1} summerPerMin={summer:F1}");
        return new Week(coins, shifts, harvests, collapses, spring, summer);
    }

    [Fact]
    public void A_scripted_week_runs_into_summer_and_prints_its_income()
    {
        var week = PlayWeek(7, output);
        // Measured 2026-12-05: spring 22.5, summer 44.5 coins a minute. Summer pays about double:
        // two crates a harvest and 1.5x growth against spring's one crate and 1.25x, less the 90%
        // summer crop price, with the soil drain still the cap.
        Assert.Equal(0, week.Collapses);
        Assert.InRange(week.SpringPerMinute, 18, 28);
        Assert.InRange(week.SummerPerMinute, 36, 54);
    }
}
