using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// The seasons are gameplay, not decoration: a bed watered in spring ripens faster than one in
// winter, and the same bed pays a different number of crates per season. These tests pin one
// world to each season and drive the real farm loop through the service.
public sealed class SeasonTests
{
    // A valley whose clock starts on the first minute of the wanted season: WorldClock derives
    // the season from whole days since WorldStartUnixMs, six days per season.
    private static TestWorld WorldIn(int season)
    {
        var world = new TestWorld(growSeconds: 60);
        var now = world.Clock.GetUtcNow().ToUnixTimeMilliseconds();
        world.Store.Save(new FarmData
        {
            WorldStartUnixMs = now - (long)(season * WorldClock.DaysPerSeason * WorldClock.DaySeconds * 1000)
        });
        world.Restart();
        return world;
    }

    private static (TestWorld World, string Token) Prepared(int season)
    {
        var world = WorldIn(season);
        var token = world.Player().token;
        world.Walk(token, 0, 0);
        Assert.True(world.Act(token, "plant", 1).ok);
        return (world, token);
    }

    [Theory]
    [InlineData(0, "Spring", 48_000)]   // 1.25x: spring rains quicken the base 60 s
    [InlineData(1, "Summer", 40_000)]   // 1.5x: peak summer growth
    [InlineData(2, "Autumn", 60_000)]   // 1.0x: the base timer at harvest season
    [InlineData(3, "Winter", 109_091)]  // 0.55x: dormancy stretches it past 109 s
    public void Watering_schedules_growth_on_the_seasons_timer(int season, string name, long expectedMs)
    {
        var (world, token) = Prepared(season);
        var watered = world.Act(token, "water", 1);
        Assert.True(watered.ok, watered.message);
        Assert.Equal(name, watered.farm.world.seasonName);
        var now = world.Clock.GetUtcNow().ToUnixTimeMilliseconds();
        Assert.Equal(expectedMs, watered.farm.plots[1].readyAtUnixMs - now);
        // The reply names the timer and the season that set it, which is what the HUD repeats.
        Assert.Contains("Ready in", watered.message);
        Assert.Contains(FarmRules.Farming(season).Label, watered.message);
    }

    [Theory]
    [InlineData(0, 1)]  // spring: one crate
    [InlineData(1, 2)]  // summer: peak yields
    [InlineData(2, 3)]  // autumn: the harvest season pays three
    [InlineData(3, 1)]  // winter: dormant, one crate
    public void Harvest_yield_follows_the_season(int season, int expected)
    {
        var (world, token) = Prepared(season);
        Assert.True(world.Act(token, "water", 1).ok);
        // Longer than any season's timer, so the assertion is about yield, not timing.
        world.Advance(112, token);
        var harvested = world.Act(token, "harvest", 1);
        Assert.True(harvested.ok, harvested.message);
        Assert.Equal(expected, harvested.farm.harvest);
        Assert.Contains(expected + " produce", harvested.message);
        Assert.Equal("empty", harvested.farm.plots[1].stage);
    }

    [Fact]
    public void A_crop_ripens_only_after_the_seasons_full_timer()
    {
        var (world, token) = Prepared(3);
        Assert.True(world.Act(token, "water", 1).ok);
        // Winter needs 109.091 s: just short of it the bed is still growing and harvest is refused.
        world.Advance(108.5, token);
        Assert.Equal("watered", world.Snapshot(token).plots[1].stage);
        Assert.False(world.Act(token, "harvest", 1).ok);
        world.Advance(1, token);
        Assert.Equal("ready", world.Snapshot(token).plots[1].stage);
        Assert.True(world.Act(token, "harvest", 1).ok);
    }

    [Theory]
    [InlineData(0, 1.25f, 1, "spring rains")]
    [InlineData(1, 1.5f, 2, "summer sun")]
    [InlineData(2, 1.0f, 3, "autumn harvest")]
    [InlineData(3, 0.55f, 1, "winter dormancy")]
    public void Snapshot_publishes_the_season_farming_profile(int season, float rate, int yield, string label)
    {
        var world = WorldIn(season);
        var snapshot = world.Snapshot(world.Player().token);
        Assert.Equal(season, snapshot.world.season);
        Assert.Equal(rate, snapshot.world.growthRate, 3);
        Assert.Equal(yield, snapshot.world.harvestYield);
        Assert.Equal(label, snapshot.world.seasonFarming);
    }

    [Fact]
    public void Season_numbers_wrap_so_the_fifth_day_is_spring_again()
    {
        Assert.Equal(FarmRules.Farming(0), FarmRules.Farming(4));
        Assert.Equal(FarmRules.Farming(3), FarmRules.Farming(-1));
        Assert.Equal(48_000, FarmRules.GrowMilliseconds(60_000, 4));
        // A tiny configured base timer still keeps a positive deadline instead of rounding to 0.
        Assert.Equal(2, FarmRules.GrowMilliseconds(1, 3));
    }
}
