using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;
using Xunit.Abstractions;

namespace StorybookFarm.Tests;

// A scripted week: one player who only farms the six starting beds and takes office shifts, with
// real walking time on the clock. It leaves out gathering, quests, fights and trading, so it is
// the floor of what a week pays, not the ceiling. The sinks in EconomyTuningTests are tuned
// against this figure.
public sealed class WeekEconomyTests
{
    private readonly ITestOutputHelper output;
    public WeekEconomyTests(ITestOutputHelper output) => this.output = output;

    public static (int Coins, int Shifts, int Harvests, int Minutes) PlayWeek(int days = 7, ITestOutputHelper? log = null)
    {
        var w = new TestWorld(growSeconds: FarmRules.DefaultGrowSeconds);
        var me = w.Player("Bot");
        var t = me.token;
        var end = days * 1440.0;
        double elapsed = 0, lastShift = -999;
        int shifts = 0, harvests = 0, spentOnSeeds = 0;
        var started = w.Snapshot(t).serverUnixMs;
        double Now() => (w.Snapshot(t).serverUnixMs - started) / 1000.0;

        while ((elapsed = Now()) < end)
        {
            var snap = w.Snapshot(t);
            var worldTime = WorldClock.At(snap.world.worldStartUnixMs, snap.serverUnixMs);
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
                if (w.Act(t, "work").ok) { shifts++; lastShift = Now(); }
            }
            else w.Advance(5, t);
        }
        var coins = w.Snapshot(t).coins;
        log?.WriteLine($"days={days} coins={coins} shifts={shifts} harvests={harvests} seedsSpent={spentOnSeeds} perMin={coins / (days * 24.0):F1}");
        return (coins, shifts, harvests, days * 24);
    }

    [Fact]
    public void A_scripted_week_prints_its_income()
    {
        var result = PlayWeek(1, output);
        Assert.True(result.Coins > 0);
    }
}
