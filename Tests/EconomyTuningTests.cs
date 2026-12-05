using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// Pins the coin economy chosen in the M8 audit. A played week (7 days of 24 real minutes) earns
// about 46 coins a minute once farm, shifts, gathering, quests and hunting run together
// (PlayedWeekTests, 2026-12-05), so the week-one property and the car land around day 4 and the
// SUV and truck are week two. Change a number here only on purpose.
public class EconomyTuningTests
{
    [Fact]
    public void The_first_bed_is_affordable_from_the_starting_purse_but_not_free()
    {
        Assert.Equal(24, FarmRules.PlotBuildCost(FarmRules.BasePlotCount));
        Assert.True(FarmRules.PlotBuildCost(FarmRules.BasePlotCount) <= FarmRules.StartingCoins);
    }

    [Fact]
    public void Land_gets_dearer_in_steps_of_six_every_four_beds()
    {
        Assert.Equal(24, FarmRules.PlotBuildCost(9));
        Assert.Equal(30, FarmRules.PlotBuildCost(10));
        Assert.Equal(54, FarmRules.PlotBuildCost(26));
        Assert.True(FarmRules.PlotBuildCost(FarmRules.MaxPlotCount - 1) > 300);
    }

    [Fact]
    public void Vehicle_prices_climb_with_capacity()
    {
        Assert.Equal(new[] { 80, 260, 1400, 2400, 3000 }, GameWorld.Vehicles.Select(v => v.Price).ToArray());
    }
}
