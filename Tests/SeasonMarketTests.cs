using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// The season decides what the stall pays and how good a crop comes out of the ground, and the
// homestead hens need feeding to lay well, and in winter to lay at all.
public sealed class SeasonMarketTests
{
    private const long Hour = (long)(WorldClock.DaySeconds * 1000 / 24);
    private const long Season = (long)(WorldClock.DaysPerSeason * WorldClock.DaySeconds * 1000);

    // A barn of four crates of starting-quality produce, standing at the open stall.
    private static FarmData Barn(long now) => new FarmData
    {
        Harvest = 4,
        HarvestPoints = 4 * FarmRules.StartingRichness,
        WorldStartUnixMs = now - 10 * Hour
    }.Normalize(now);

    private static FarmAction Command(string action, int plot = -1) =>
        new() { action = action, commandId = Guid.NewGuid().ToString(), plotId = plot };

    [Theory]
    [InlineData(0, 54)]  // spring: list price, 4 x 8 + 220 / 10
    [InlineData(1, 49)]  // summer: 90 %
    [InlineData(2, 41)]  // autumn glut: 75 %
    [InlineData(3, 81)]  // winter scarcity: 150 %
    public void The_same_crates_sell_for_the_seasons_price(int season, int expected)
    {
        const long now = 1_000_000_000;
        var barn = Barn(now);
        Assert.Equal(expected, FarmRules.HarvestValue(barn, season));
        var outcome = FarmRules.Apply(barn, Command("sell"), FarmRules.MarketX, FarmRules.MarketZ,
            now, 60_000, season, out var sold);
        Assert.True(outcome.Ok, outcome.Message);
        Assert.Equal(barn.Coins + expected, sold.Coins);
        Assert.Contains(FarmRules.DemandPercent(season, "crop") + "% of list", outcome.Message);
        Assert.Contains(FarmRules.Market(season).Label, outcome.Message);
    }

    [Fact]
    public void Keeping_autumn_crates_until_winter_doubles_their_price()
    {
        var barn = Barn(1_000_000_000);
        Assert.True(FarmRules.HarvestValue(barn, 3) >= 2 * FarmRules.HarvestValue(barn, 2) - 1);
    }

    [Theory]
    [InlineData(0, 55)]  // spring: what the soil gave
    [InlineData(1, 65)]  // summer sun ripens it
    [InlineData(2, 60)]
    [InlineData(3, 35)]  // winter frost takes from it
    public void A_crops_quality_is_the_soil_moved_by_the_season(int season, int quality)
    {
        const long now = 1_000_000_000;
        var farm = new FarmData { WorldStartUnixMs = now - 10 * Hour }.Normalize(now);
        var ripe = farm.Copy();
        ripe.Plots[1] = ripe.Plots[1] with { Stage = "watered", ReadyAtUnixMs = now - 1 };
        var position = FarmRules.PlotPosition(ripe.Plots[1]);
        var outcome = FarmRules.Apply(ripe, Command("harvest", 1), position.X, position.Z,
            now, 60_000, season, out var reaped);
        Assert.True(outcome.Ok, outcome.Message);
        var crates = FarmRules.Farming(season).HarvestYield;
        Assert.Equal(crates * quality, reaped.HarvestPoints);
        Assert.Equal(quality, FarmRules.HarvestQuality(reaped));
        Assert.Contains("quality " + quality, outcome.Message);
        Assert.Contains(FarmRules.Market(season).Ripeness, outcome.Message);
        // The soil pays the same in every season: weather changes the crop, not the ground.
        Assert.Equal(FarmRules.StartingRichness - FarmRules.HarvestDrain, reaped.Plots[1].Richness);
    }

    [Fact]
    public void Quality_never_leaves_the_zero_to_hundred_scale()
    {
        Assert.Equal(100, FarmRules.CropQuality(95, 1));
        Assert.Equal(0, FarmRules.CropQuality(10, 3));
    }

    [Fact]
    public void Item_prices_follow_the_seasons_demand_and_round_the_same_way_every_time()
    {
        Assert.Equal(5, FarmRules.ApplyDemand(4, 0, "egg"));     // spring eggs, 125 %
        Assert.Equal(1, FarmRules.ApplyDemand(2, 3, "berry"));   // winter berries, 50 %
        Assert.Equal(7, FarmRules.ApplyDemand(5, 3, "wool"));    // winter wool, 140 %
        Assert.Equal(3, FarmRules.ApplyDemand(3, 2, "stone"));   // nothing seasonal about stone
        Assert.Equal(0, FarmRules.ApplyDemand(0, 3, "crop"));
        Assert.Equal(FarmRules.DemandPercent(0, "crop"), FarmRules.DemandPercent(4, "crop"));
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(2, 75)]
    [InlineData(3, 150)]
    public void Snapshot_publishes_the_seasons_market(int season, int demand)
    {
        var world = new TestWorld();
        var now = world.Clock.GetUtcNow().ToUnixTimeMilliseconds();
        world.Store.Save(new FarmData { WorldStartUnixMs = now - season * Season - 10 * Hour }.Normalize(now));
        world.Restart();
        var snapshot = world.Snapshot(world.Player().token);
        Assert.Equal(season, snapshot.world.season);
        Assert.Equal(demand, snapshot.world.cropDemand);
        Assert.Equal(FarmRules.Market(season).QualityShift, snapshot.world.cropQualityShift);
        Assert.Equal(FarmRules.Market(season).Label, snapshot.world.seasonMarket);
    }

    // ---- hens ----

    private static TestWorld Yard(int season, out string token, params (string Item, int Count)[] pack)
    {
        var world = new TestWorld();
        var now = world.Clock.GetUtcNow().ToUnixTimeMilliseconds();
        var profile = ProfileData.Create("Iris", now) with
        {
            Items = pack.ToDictionary(entry => entry.Item, entry => entry.Count, StringComparer.Ordinal)
        };
        world.Store.Save(new FarmData
        {
            WorldStartUnixMs = now - season * Season - 10 * Hour,
            Profiles = new Dictionary<string, ProfileData>(StringComparer.Ordinal) { ["Iris"] = profile }
        }.Normalize(now));
        world.Restart();
        token = world.Player("Iris").token;
        return world;
    }

    private static WildlifeSnapshot Hen(TestWorld world, string token) =>
        world.Snapshot(token).wildlife.Single(animal => animal.id == 0);

    private static void ApproachHen(TestWorld world, string token)
    {
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var hen = Hen(world, token);
            world.Walk(token, hen.x, hen.z, token);
        }
        world.Clock.Advance(4);
    }

    private static int Count(TestWorld world, string token, string item) =>
        world.Me(token).items.FirstOrDefault(slot => slot.item == item)?.count ?? 0;

    private static ActionReply Feed(TestWorld world, string token, int animal = 0, string? item = null) =>
        world.Act(token, new FarmAction { action = "feed", animalId = animal, item = item });

    [Fact]
    public void A_hungry_hen_does_not_lay_in_winter_and_a_fed_one_lays_more_and_sooner()
    {
        var world = Yard(3, out var token, ("crop", 2));
        var hungry = Hen(world, token);
        Assert.True(hungry.livestock);
        Assert.Equal(0, hungry.fedSecondsLeft);
        Assert.False(hungry.ready, "a hungry hen has nothing to give in winter.");

        ApproachHen(world, token);
        var cold = world.Act(token, new FarmAction { action = "coax", animalId = 0 });
        Assert.False(cold.ok);
        Assert.Contains("too cold and hungry", cold.message);

        var wrong = Feed(world, token, item: "wool");
        Assert.False(wrong.ok);
        Assert.Contains("will not eat", wrong.message);

        var fed = Feed(world, token);
        Assert.True(fed.ok, fed.message);
        Assert.Equal(1, Count(world, token, "crop"));
        var content = Hen(world, token);
        Assert.True(content.ready);
        Assert.Equal((int)WorldClock.DaySeconds, content.fedSecondsLeft);

        var twice = Feed(world, token);
        Assert.False(twice.ok);
        Assert.Contains("still full", twice.message);
        Assert.Equal(1, Count(world, token, "crop"));

        var now = world.Clock.GetUtcNow().ToUnixTimeMilliseconds();
        var laid = world.Act(token, new FarmAction { action = "coax", animalId = 0 });
        Assert.True(laid.ok, laid.message);
        Assert.Contains("well fed", laid.message);
        // A new farmer's hand gets the hen's minimum, and the feed adds one.
        Assert.Equal(WildlifeCatalog.Find(0)!.GiftMin + 1, Count(world, token, "egg"));

        var saved = world.Store.Peek()!.Wildlife.Single(animal => animal.Id == 0);
        Assert.Equal(now + WildlifeCatalog.Find(0)!.RestMs * 3 / 4, saved.ReadyAtUnixMs);
        Assert.True(saved.FedUntilUnixMs > now);
    }

    [Fact]
    public void A_hungry_hen_still_lays_outside_winter()
    {
        var world = Yard(1, out var token);
        Assert.True(Hen(world, token).ready);
        ApproachHen(world, token);
        var laid = world.Act(token, new FarmAction { action = "coax", animalId = 0 });
        Assert.True(laid.ok, laid.message);
        Assert.DoesNotContain("well fed", laid.message);
    }

    [Fact]
    public void Only_the_homestead_hens_take_feed_and_only_from_a_pack_that_has_it()
    {
        var world = Yard(0, out var token, ("berry", 1));
        var wild = Feed(world, token, animal: 7);
        Assert.False(wild.ok);
        Assert.Contains("finds its own food", wild.message);
        Assert.False(world.Snapshot(token).wildlife.Single(animal => animal.id == 7).livestock);

        var far = Feed(world, token);
        Assert.False(far.ok);
        Assert.Contains("too far", far.message);

        ApproachHen(world, token);
        var none = Feed(world, token, item: "crop");
        Assert.False(none.ok);
        Assert.Contains("no feed", none.message);
        var berries = Feed(world, token);
        Assert.True(berries.ok, berries.message);
        Assert.Equal(0, Count(world, token, "berry"));
    }

    [Fact]
    public void Feeding_is_an_outdoor_verb_and_a_world_action()
    {
        Assert.True(GameRules.IsWorldAction("feed"));
        Assert.Null(GameRules.Validate(new FarmAction { action = "feed", animalId = 0, commandId = Guid.NewGuid().ToString() }));
        Assert.NotNull(GameRules.Validate(new FarmAction { action = "feed", animalId = 999, commandId = Guid.NewGuid().ToString() }));
    }
}
