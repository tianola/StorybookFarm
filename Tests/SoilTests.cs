using System.Text.Json;
using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// The soil is the farm's memory. A bed that is harvested over and over gets poorer, produce from
// poor ground is worth less at the stall, and the only way back is to rest the bed or feed it a
// crate of your own produce. That last one is the decision the system exists for: the crate you
// compost is the crate you do not sell. These tests drive it all through the real service.
public sealed class SoilTests
{
    private static PlotSnapshot Bed(TestWorld world, string token, int plot = 1) =>
        world.Snapshot(token).plots.Single(entry => entry.id == plot);

    [Fact]
    public void A_fresh_bed_starts_in_middling_heart_and_the_snapshot_names_it()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        var bed = Bed(w, token);
        Assert.Equal(FarmRules.StartingRichness, bed.richness);
        Assert.Equal("good", bed.soil);
        // Nothing in the barn yet, so there is no quality to speak of and nothing to pay for.
        var farm = w.Snapshot(token);
        Assert.Equal(0, farm.harvestQuality);
        Assert.Equal(0, farm.harvestValue);
    }

    [Fact]
    public void Harvesting_takes_from_the_soil_and_the_crates_carry_what_it_gave()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        w.Walk(token, 0, 0);
        Assert.True(w.Act(token, "plant", 1).ok);
        Assert.True(w.Act(token, "water", 1).ok);
        w.Clock.Advance(1);
        var harvested = w.Act(token, "harvest", 1);
        Assert.True(harvested.ok, harvested.message);

        var yield = harvested.farm.world.harvestYield;
        Assert.Equal(FarmRules.StartingRichness - FarmRules.HarvestDrain,
            harvested.farm.plots.Single(plot => plot.id == 1).richness);
        // Every crate is worth the flat price plus a tenth of what the ground gave it.
        Assert.Equal(FarmRules.StartingRichness, harvested.farm.harvestQuality);
        Assert.Equal(yield * FarmRules.HarvestPrice + yield * FarmRules.StartingRichness / 10,
            harvested.farm.harvestValue);
        Assert.Contains("good soil", harvested.message);
    }

    [Fact]
    public void The_market_pays_more_for_produce_from_richer_ground()
    {
        static int Sold(int richness)
        {
            var w = new TestWorld();
            var seeded = new FarmData();
            // The same farm twice, differing only in the heart of bed 1.
            w.Store.Save(seeded with
            {
                Plots = seeded.Plots.Select(plot => plot.Id == 1 ? plot with { Richness = richness } : plot).ToArray()
            });
            w.Restart();
            var token = w.Player("Second").token;
            w.Walk(token, 0, 0);
            Assert.True(w.Act(token, "plant", 1).ok);
            Assert.True(w.Act(token, "water", 1).ok);
            w.Clock.Advance(1);
            Assert.True(w.Act(token, "harvest", 1).ok);
            var before = w.Snapshot(token).coins;
            w.Walk(token, FarmRules.MarketX, FarmRules.MarketZ);
            var sale = w.Act(token, new FarmAction { action = "sell" });
            Assert.True(sale.ok, sale.message);
            return sale.farm.coins - before;
        }

        var thin = Sold(20);
        var rich = Sold(100);
        Assert.True(rich > thin,
            $"rich ground paid {rich} and thin ground paid {thin}; the soil has to be worth something.");
    }

    [Fact]
    public void Composting_spends_a_crate_of_produce_and_feeds_the_bed()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        w.Walk(token, 0, 0);
        w.Grow(token, 1);
        var afterHarvest = Bed(w, token);
        var stock = w.Snapshot(token).harvest;
        Assert.True(stock >= 1);

        var fed = w.Act(token, "tend", 1);
        Assert.True(fed.ok, fed.message);
        Assert.Equal(stock - 1, fed.farm.harvest);
        Assert.Equal(Math.Min(FarmRules.MaxRichness, afterHarvest.richness + FarmRules.CompostRichness),
            fed.farm.plots.Single(plot => plot.id == 1).richness);
        Assert.Contains("Composted", fed.message);
        // What is left in the barn is worth the same per crate as before: the crate that went
        // into the ground was an average one. In a one-crate season there is nothing left.
        Assert.Equal(fed.farm.harvest > 0 ? FarmRules.StartingRichness : 0, fed.farm.harvestQuality);
    }

    [Fact]
    public void Compost_is_refused_without_produce_on_a_growing_bed_and_on_ground_that_needs_none()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        w.Walk(token, 0, 0);
        // Nothing in the barn yet.
        var empty = w.Act(token, "tend", 1);
        Assert.False(empty.ok);
        Assert.Contains("crate of produce", empty.message);

        w.Grow(token, 1);
        w.Walk(token, 3, 0);
        Assert.True(w.Act(token, "plant", 2).ok);
        var growing = w.Act(token, "tend", 2);
        Assert.False(growing.ok);
        Assert.Contains("bare bed", growing.message);

        // A bed already in full heart has nothing to gain from another crate.
        var seeded = w.Store.Load()!;
        w.Store.Save(seeded with
        {
            Plots = seeded.Plots.Select(plot =>
                plot.Id == 3 ? plot with { Richness = FarmRules.MaxRichness } : plot).ToArray()
        });
        w.Restart();
        var token2 = w.Player("Second").token;
        w.Walk(token2, -3, 3);
        var full = w.Act(token2, "tend", 3);
        Assert.False(full.ok);
        Assert.Contains("best heart", full.message);
    }

    [Fact]
    public void A_bare_bed_recovers_while_it_rests_and_the_recovery_is_never_banked_twice()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        w.Walk(token, 0, 0);
        w.Grow(token, 1);
        var drained = Bed(w, token).richness;

        // Four minutes of rest at five points a minute.
        w.Advance(240, token);
        var rested = Bed(w, token).richness;
        Assert.Equal(Math.Min(FarmRules.MaxRichness, drained + 4 * FarmRules.FallowRichnessPerMinute), rested);

        // Sowing writes the recovered value down. Four more minutes under a crop add nothing,
        // and the value does not jump when the bed is read again.
        Assert.True(w.Act(token, "plant", 1).ok);
        Assert.Equal(rested, Bed(w, token).richness);
        w.Advance(240, token);
        Assert.Equal(rested, Bed(w, token).richness);
    }

    [Fact]
    public void Working_the_same_bed_without_feeding_it_wears_the_ground_out()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        w.Walk(token, 0, 0);
        var payouts = new List<int>();
        for (var round = 0; round < 4; round++)
        {
            Assert.True(w.Act(token, "plant", 1).ok, "round " + round);
            Assert.True(w.Act(token, "water", 1).ok);
            w.Clock.Advance(1);
            var reaped = w.Act(token, "harvest", 1);
            Assert.True(reaped.ok, reaped.message);
            payouts.Add(reaped.farm.harvestValue);
        }
        Assert.Equal(4, payouts.Count);

        var bed = Bed(w, token);
        Assert.True(bed.richness < FarmRules.PoorSoil,
            $"four crops off the same bed left it at {bed.richness}; the ground should be tired.");
        Assert.Equal(FarmRules.SoilName(bed.richness), bed.soil);
        // The barn's average quality falls with the ground it came from.
        Assert.True(w.Snapshot(token).harvestQuality < FarmRules.StartingRichness);
    }

    // The soil arrived in save version 7. A farm saved before it must open with beds in good
    // heart and its stored produce worth a middling price, not dead ground and worthless crates.
    [Fact]
    public void A_farm_saved_before_the_soil_opens_with_ground_in_good_heart()
    {
        using var temp = new TempSave();
        var before = new FarmData { Version = 6, Harvest = 4, Coins = 10 };
        File.WriteAllText(temp.SavePath, JsonSerializer.Serialize(before,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));

        using var store = new FileFarmStore(temp.SavePath);
        var loaded = store.Load()!.Normalize(1_800_000_000_000);
        Assert.Equal(FarmData.CurrentVersion, loaded.Version);
        Assert.All(loaded.Plots, plot => Assert.Equal(FarmRules.StartingRichness, plot.Richness));
        Assert.Equal(4 * FarmRules.StartingRichness, loaded.HarvestPoints);
        Assert.Equal(FarmRules.StartingRichness, FarmRules.HarvestQuality(loaded));
    }
}
