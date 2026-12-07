using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

public sealed class FarmUpgradeTests
{
    // Join, then give the farm coins by rewriting the save and restarting, the way other tests seed state.
    private static (TestWorld W, string Token) Rich(int coins, Func<FarmData, FarmData>? more = null)
    {
        var w = new TestWorld();
        w.Player();
        w.Store.Save(w.Store.Peek()! with { Coins = coins });
        if (more is not null) w.Store.Save(more(w.Store.Peek()!));
        w.Restart();
        return (w, w.Player().token);
    }

    [Fact]
    public void New_farm_starts_at_tier_zero_with_published_costs()
    {
        var w = new TestWorld();
        var p = w.Player().farm.property;
        Assert.Equal(0, p.landTier);
        Assert.Equal(12f, p.landRadius);
        Assert.Equal(80, p.nextLandCost);
        Assert.Equal(60, p.barnCapacity);
        Assert.Equal(50, p.nextBarnCost);
        Assert.Equal(100, p.growPercent);
        Assert.Empty(p.decor);
    }

    [Fact]
    public void Plots_stop_at_the_property_line_until_the_land_is_upgraded()
    {
        var (w, t) = Rich(1000);
        // Grid cell (5,1) is 15 m out: beyond tier 0 (4 cells), inside tier 1 (6 cells).
        w.Walk(t, 12, 3); // adjacent chain not required to test the boundary message first
        var denied = w.Act(t, new FarmAction { action = "buildPlot", plotX = 15, plotZ = 3 });
        Assert.False(denied.ok);
        Assert.Contains("property", denied.message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1000, denied.farm.coins);
        var up = w.Act(t, new FarmAction { action = "upgrade", item = "land" });
        Assert.True(up.ok, up.message);
        Assert.Equal(920, up.farm.coins);
        Assert.Equal(1, up.farm.property.landTier);
    }

    [Fact]
    public void Upgrades_cost_coins_and_stop_at_the_top_tier()
    {
        var (w, t) = Rich(5);
        Assert.False(w.Act(t, new FarmAction { action = "upgrade", item = "barn" }).ok);
        // An unknown upgrade item is a malformed command, so it is refused outright rather than answered ok=false.
        Assert.Equal(400, w.Farm.Act(t, new FarmAction { commandId = Guid.NewGuid().ToString(), action = "upgrade", item = "castle" }).StatusCode);
        (w, t) = Rich(5000);
        for (var i = 0; i < 3; i++) Assert.True(w.Act(t, new FarmAction { action = "upgrade", item = "barn" }).ok);
        var top = w.Act(t, new FarmAction { action = "upgrade", item = "barn" });
        Assert.False(top.ok);
        Assert.Equal(480, top.farm.property.barnCapacity);
        Assert.Equal(5000 - 50 - 150 - 400, top.farm.coins);
    }

    [Fact]
    public void A_full_barn_blocks_harvest_and_an_upgrade_reopens_it()
    {
        var (w, t) = Rich(500, f => f with { Harvest = 60, HarvestPoints = 60 * 50 });
        w.Walk(t, 0, 0);
        Assert.True(w.Act(t, "plant").ok);
        Assert.True(w.Act(t, "water").ok);
        w.Advance(200, t); // keep the session alive while the crop grows
        var full = w.Act(t, "harvest");
        Assert.False(full.ok);
        Assert.Contains("barn is full", full.message, StringComparison.OrdinalIgnoreCase);
        Assert.True(w.Act(t, new FarmAction { action = "upgrade", item = "barn" }).ok);
        Assert.True(w.Act(t, "harvest").ok);
    }

    [Fact]
    public void Well_upgrade_shortens_growth()
    {
        var (w, t) = Rich(500);
        Assert.True(w.Act(t, new FarmAction { action = "upgrade", item = "well" }).ok);
        w.Walk(t, 0, 0);
        w.Act(t, "plant");
        var before = w.Snapshot(t);
        var watered = w.Act(t, "water");
        var plot = watered.farm.plots.Single(p => p.id == 1);
        var spring = FarmRules.GrowMilliseconds(1000, WorldClock.At(before.world.worldStartUnixMs, before.serverUnixMs).Season);
        Assert.InRange(plot.readyAtUnixMs - watered.farm.serverUnixMs, spring * 90 / 100 - 50, spring * 90 / 100 + 50);
    }

    [Fact]
    public void Decor_is_validated_charged_unlocked_and_persisted()
    {
        var (w, t) = Rich(1000);
        w.Walk(t, -3, 12);
        var near = new FarmAction { action = "placeDecor", item = "lantern", plotX = -3, plotZ = 12 };
        var ok = w.Act(t, near);
        Assert.True(ok.ok, ok.message);
        Assert.Equal(970, ok.farm.coins);
        Assert.Equal(2, ok.farm.property.charm);
        near.commandId = null; // a replayed command id would just return the first answer
        Assert.False(w.Act(t, near).ok); // cell taken
        Assert.False(w.Act(t, new FarmAction { action = "placeDecor", item = "fountain", plotX = -3, plotZ = 6 }).ok); // needs tier 3 (and is it clear?)
        Assert.False(w.Act(t, new FarmAction { action = "placeDecor", item = "hedge", plotX = 0, plotZ = 0 }).ok); // bed there
        Assert.False(w.Act(t, new FarmAction { action = "placeDecor", item = "hedge", plotX = 30, plotZ = 0 }).ok); // outside
        Assert.Equal(400, w.Farm.Act(t, new FarmAction { commandId = Guid.NewGuid().ToString(), action = "placeDecor", item = "gnome", plotX = -3, plotZ = 12 }).StatusCode); // unknown kind is malformed
        w.Restart();
        var rejoined = w.Player();
        var again = rejoined.farm.property;
        Assert.Equal("lantern", Assert.Single(again.decor).kind);
        var removed = w.Act(rejoined.token, new FarmAction { action = "removeDecor", plotId = again.decor[0].id });
        Assert.True(removed.ok);
        Assert.Equal(985, removed.farm.coins);
        Assert.Empty(removed.farm.property.decor);
    }

    [Fact]
    public void An_older_expanded_farm_is_raised_to_the_tier_that_covers_its_beds()
    {
        var plots = Enumerable.Range(0, 6).Select(id => { var p = FarmRules.PlotPosition(id); return new PlotData { Id = id, X = p.X, Z = p.Z }; })
            .Append(new PlotData { Id = 6, X = 6, Z = 3 }).ToArray();
        Assert.Equal(0, FarmUpgrades.TierCovering(plots, null));
        plots[6] = new PlotData { Id = 6, X = 15, Z = 3 }; // cell 5: past radius 4, inside radius 6
        Assert.Equal(1, FarmUpgrades.TierCovering(plots, null));
    }

    // The client menu (PropertyMenu.ShelfSignature, pinned in PropertyMenuTests) lists the shelf
    // itself because the snapshot does not carry it; this keeps the two from drifting apart.
    [Fact]
    public void Decoration_shelf_matches_the_client_menu()
    {
        var shelf = string.Join(",", FarmUpgrades.Decor.Select(d => d.Kind + ":" + d.Cost + ":" + d.Charm + ":" + d.LandTier));
        Assert.Equal("hedge:15:1:0,lantern:30:2:0,flowerbed:45:3:1,scarecrow:80:5:1,bench:120:6:2,fountain:300:15:3", shelf);
    }

    private static FarmData WithDecor(FarmData farm, params string[] kinds) => farm with
    {
        Decor = kinds.Select((kind, i) => new DecorData { Id = i, Kind = kind, X = 3 * i, Z = -9 }).ToArray()
    };

    private static FarmData Barn() => new FarmData
    {
        Harvest = 4, HarvestPoints = 4 * FarmRules.StartingRichness
    }.Normalize(1_000_000_000);

    [Fact]
    public void Charm_adds_one_percent_per_four_points_and_stops_at_ten()
    {
        var barn = Barn();
        Assert.Equal(0, FarmUpgrades.CharmBonusPercent(barn));
        Assert.Equal(0, FarmUpgrades.CharmBonusPercent(WithDecor(barn, "hedge")));                    // charm 1
        Assert.Equal(3, FarmUpgrades.CharmBonusPercent(WithDecor(barn, "fountain")));                  // charm 15
        Assert.Equal(8, FarmUpgrades.CharmBonusPercent(WithDecor(barn, "fountain", "bench", "flowerbed", "lantern", "hedge", "hedge", "scarecrow"))); // charm 33
        Assert.Equal(10, FarmUpgrades.CharmBonusPercent(WithDecor(barn, "fountain", "fountain", "fountain")));  // capped
    }

    [Fact]
    public void A_farm_with_no_decor_sells_at_exactly_the_old_price()
    {
        var barn = Barn();
        Assert.Equal(54, FarmRules.HarvestValue(barn, 0)); // spring list price, as SeasonMarketTests pins
    }

    [Fact]
    public void Charm_raises_the_sale_and_the_snapshot_and_the_message_agree()
    {
        var plain = Barn();
        var pretty = WithDecor(plain, "fountain", "bench");  // charm 21 = 5 %
        var paid = FarmRules.HarvestValue(pretty, 0);
        Assert.Equal(57, paid);                              // 54 * 1.05 = 56.7, rounded half up
        var outcome = FarmRules.Apply(pretty, new FarmAction { action = "sell", commandId = Guid.NewGuid().ToString() },
            FarmRules.MarketX, FarmRules.MarketZ, 1_000_000_000, 60_000, 0, out var sold);
        Assert.True(outcome.Ok, outcome.Message);
        Assert.Equal(pretty.Coins + paid, sold.Coins);
        Assert.Contains("+5% charm", outcome.Message);
    }

    [Fact]
    public void The_snapshot_publishes_the_charm_bonus()
    {
        var (w, t) = Rich(0, f => WithDecor(f, "fountain"));
        var snapshot = w.Snapshot(t);
        Assert.Equal(15, snapshot.property.charm);
        Assert.Equal(3, snapshot.property.charmBonusPercent);
    }
}
