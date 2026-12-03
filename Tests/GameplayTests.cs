using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

public sealed class GameplayTests
{
    [Fact]
    public void New_farm_has_exact_layout_economy_and_spawn()
    {
        var w = new TestWorld();
        var join = w.Player("  Iris  ");
        Assert.Equal(30, join.farm.coins);
        Assert.Equal(6, join.farm.seeds);
        Assert.Equal(0, join.farm.harvest);
        Assert.Equal(new[] { 0, 1, 2, 3, 4, 5 }, join.farm.plots.Select(p => p.id));
        Assert.Equal(new[] { -3f, 0, 3, -3, 0, 3 }, join.farm.plots.Select(p => p.x));
        Assert.Equal(new[] { 0f, 0, 0, 3, 3, 3 }, join.farm.plots.Select(p => p.z));
        Assert.All(join.farm.plots, p => Assert.Equal("empty", p.stage));
        var player = Assert.Single(join.farm.players);
        Assert.Equal("Iris", player.name);
        Assert.Equal(0, player.x);
        Assert.Equal(-8, player.z);
    }

    [Fact]
    public void Farm_build_mode_adds_a_server_owned_plot_costs_coins_and_survives_restart()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        w.Walk(token, 6, 3);
        var placed = w.Act(token, new FarmAction { action = "buildPlot", plotX = 6, plotZ = 3 });
        Assert.True(placed.ok, placed.message);
        Assert.Equal(18, placed.farm.coins);
        var newPlot = Assert.Single(placed.farm.plots, plot => plot.id == 6);
        Assert.Equal(6, newPlot.x);
        Assert.Equal(3, newPlot.z);
        w.Restart();
        var rejoined = w.Player().farm;
        Assert.Contains(rejoined.plots, plot => plot.id == 6 && plot.x == 6 && plot.z == 3);
        Assert.Equal(18, rejoined.coins);
    }

    [Theory]
    [InlineData(6, -3, "market")]
    [InlineData(9, 3, "beside an existing plot")]
    [InlineData(30, 3, "outside")]
    public void Farm_build_mode_rejects_market_overlap_nonadjacent_and_out_of_bounds(float x, float z, string reason)
    {
        var w = new TestWorld();
        var token = w.Player().token;
        w.Walk(token, x, z);
        var denied = w.Act(token, new FarmAction { action = "buildPlot", plotX = x, plotZ = z });
        Assert.False(denied.ok);
        Assert.Contains(reason, denied.message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(6, denied.farm.plots.Length);
        Assert.Equal(30, denied.farm.coins);
    }

    [Fact]
    public void Plant_water_timestamp_harvest_sell_loop_never_automatically_pays()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        w.Walk(token, 0, 0);
        var plant = w.Act(token, "plant");
        Assert.True(plant.ok);
        Assert.Equal(5, plant.farm.seeds);
        Assert.Equal("planted", plant.farm.plots[1].stage);
        var water = w.Act(token, "water");
        Assert.True(water.ok);
        Assert.Equal("watered", water.farm.plots[1].stage);
        // The world opens in spring, whose rains ripen the configured one-second timer in 800 ms.
        Assert.Equal(w.Clock.GetUtcNow().ToUnixTimeMilliseconds() + 800, water.farm.plots[1].readyAtUnixMs);
        Assert.False(w.Act(token, "harvest").ok);
        w.Clock.Advance(1);
        Assert.Equal("ready", w.Snapshot(token).plots[1].stage);
        var harvest = w.Act(token, "harvest");
        Assert.True(harvest.ok);
        Assert.Equal(1, harvest.farm.harvest);
        Assert.Equal(30, harvest.farm.coins);
        Assert.Equal("empty", harvest.farm.plots[1].stage);
        Assert.Equal(0, harvest.farm.plots[1].readyAtUnixMs);
        Assert.False(w.Act(token, "harvest").ok);
        w.Walk(token, 6, -3);
        var sell = w.Act(token, "sell");
        Assert.True(sell.ok);
        // The stall pays the flat price per crate plus a tenth of what the soil gave it, and a
        // bed worked for the first time is in middling heart.
        var paid = 30 + FarmRules.HarvestPrice + FarmRules.StartingRichness / FarmRules.QualityBonusDivisor;
        Assert.Equal(paid, sell.farm.coins);
        Assert.Equal(0, sell.farm.harvest);
        Assert.False(w.Act(token, "sell").ok);
        Assert.Equal(paid, w.Snapshot(token).coins);
    }

    [Fact]
    public void Dedupe_survives_full_crop_cycle_and_acknowledges_current_state()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        w.Walk(token, 0, 0);
        var id = Guid.NewGuid().ToString();
        Assert.True(w.Act(token, "plant", id: id).ok);
        Assert.True(w.Act(token, "water").ok);
        w.Clock.Advance(1);
        Assert.True(w.Act(token, "harvest").ok);
        var retry = w.Act(token, "plant", id: id.ToUpperInvariant());
        Assert.True(retry.ok);
        Assert.Equal("empty", retry.farm.plots[1].stage);
        Assert.Equal(5, retry.farm.seeds);
        Assert.Equal(1, retry.farm.harvest);
        Assert.Equal(w.Snapshot(token).revision, retry.farm.revision);
        w.Walk(token, 6, -3);
        var sellId = Guid.NewGuid().ToString();
        Assert.True(w.Act(token, "sell", id: sellId).ok);
        w.Walk(token, 0, 0);
        w.Grow(token);
        w.Walk(token, 6, -3);
        var duplicate = w.Act(token, "sell", id: sellId);
        var firstSale = 30 + FarmRules.HarvestPrice + FarmRules.StartingRichness / FarmRules.QualityBonusDivisor;
        Assert.Equal(firstSale, duplicate.farm.coins);
        Assert.Equal(1, duplicate.farm.harvest);
        Assert.True(w.Act(token, "sell").ok);
        // The second crate came off the same bed, which one harvest has already drained.
        var drained = FarmRules.StartingRichness - FarmRules.HarvestDrain;
        Assert.Equal(firstSale + FarmRules.HarvestPrice + drained / FarmRules.QualityBonusDivisor,
            w.Snapshot(token).coins);
    }

    [Fact]
    public async Task Competing_harvests_only_grant_one_item()
    {
        var w = new TestWorld();
        var a = w.Player("A").token;
        var b = w.Player("B").token;
        w.Walk(a, 0, 0);
        w.Walk(b, 0, 0);
        Assert.True(w.Act(a, "plant").ok);
        Assert.True(w.Act(a, "water").ok);
        w.Clock.Advance(1);
        var replies = await Task.WhenAll(Task.Run(() => w.Act(a, "harvest")), Task.Run(() => w.Act(b, "harvest")));
        Assert.Single(replies, r => r.ok);
        Assert.Equal(1, w.Snapshot(a).harvest);
        Assert.Equal(30, w.Snapshot(b).coins);
    }

    [Fact]
    public void Plot_and_market_distances_are_enforced_at_boundaries()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        Assert.False(w.Act(token, "plant").ok);
        Assert.False(w.Act(token, "buySeeds").ok);
        w.Walk(token, 0, -2.61f);
        Assert.False(w.Act(token, "plant").ok);
        w.Walk(token, 0, -2.6f);
        Assert.True(w.Act(token, "plant").ok, $"Boundary position z={w.Snapshot(token).players[0].z:R}");
        w.Walk(token, 6, -6.01f);
        Assert.False(w.Act(token, "buySeeds").ok);
        w.Walk(token, 6, -6);
        Assert.True(w.Act(token, "buySeeds").ok);
    }

    [Fact]
    public void Exhausted_seeds_and_coins_cannot_be_spent_again()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        w.Walk(token, 0, 0);
        for (var i = 0; i < 6; i++) w.Grow(token);
        Assert.False(w.Act(token, "plant").ok);
        Assert.Equal(0, w.Snapshot(token).seeds);
        w.Walk(token, 6, -3);
        for (var i = 0; i < 10; i++) Assert.True(w.Act(token, "buySeeds").ok);
        Assert.False(w.Act(token, "buySeeds").ok);
        Assert.Equal(0, w.Snapshot(token).coins);
        Assert.Equal(10, w.Snapshot(token).seeds);
        Assert.True(w.Act(token, "sell").ok);
        // Six crops came off the same bed without ever feeding it, so each crate carries less
        // than the one before and the stall's quality bonus shrinks with the ground.
        var gave = 0;
        for (var round = 0; round < 6; round++)
            gave += Math.Max(0, FarmRules.StartingRichness - round * FarmRules.HarvestDrain);
        Assert.Equal(6 * FarmRules.HarvestPrice + gave / FarmRules.QualityBonusDivisor,
            w.Snapshot(token).coins);
        Assert.Equal(0, w.Snapshot(token).harvest);
    }

    [Theory]
    [InlineData("", "plant", 1)]
    [InlineData("not-a-guid", "plant", 1)]
    [InlineData("00000000-0000-0000-0000-000000000000", "plant", 1)]
    [InlineData("994c3c28-c2cc-4b9a-adc3-aed83d42806c", "cheat", 1)]
    [InlineData("994c3c28-c2cc-4b9a-adc3-aed83d42806c", "plant", -1)]
    [InlineData("994c3c28-c2cc-4b9a-adc3-aed83d42806c", "water", 6)]
    public void Invalid_actions_are_http_errors(string id, string action, int plot)
    {
        var w = new TestWorld();
        var result = w.Farm.Act(w.Player().token, new FarmAction { commandId = id, action = action, plotId = plot });
        Assert.Equal(400, result.StatusCode);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }

    [Fact]
    public void Failed_save_does_not_publish_candidate_and_same_command_can_retry()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        w.Walk(token, 0, 0);
        var before = w.Snapshot(token);
        var command = new FarmAction { commandId = Guid.NewGuid().ToString(), action = "plant", plotId = 1 };
        w.Store.FailWrites = true;
        var failed = w.Farm.Act(token, command);
        Assert.Equal(503, failed.StatusCode);
        Assert.Contains("save", failed.ErrorMessage!, StringComparison.OrdinalIgnoreCase);
        var after = w.Snapshot(token);
        Assert.Equal(before.revision, after.revision);
        Assert.Equal(before.seeds, after.seeds);
        Assert.Equal("empty", after.plots[1].stage);
        w.Store.FailWrites = false;
        Assert.True(TestWorld.Good(w.Farm.Act(token, command)).ok);
        Assert.Equal(5, w.Snapshot(token).seeds);
    }

    [Fact]
    public void Failed_rule_receipt_is_deduplicated_but_retains_current_snapshot()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        var id = Guid.NewGuid().ToString();
        Assert.False(w.Act(token, "plant", id: id).ok);
        w.Walk(token, 0, 0);
        Assert.True(w.Act(token, "plant").ok);
        var retry = w.Act(token, "plant", id: id);
        Assert.False(retry.ok);
        Assert.Equal("planted", retry.farm.plots[1].stage);
    }

    [Fact]
    public void Only_last_64_command_receipts_are_retained()
    {
        var w = new TestWorld();
        var token = w.Player().token;
        var old = Guid.NewGuid().ToString();
        Assert.False(w.Act(token, "plant", id: old).ok);
        for (var i = 0; i < 63; i++) w.Act(token, "water");
        w.Walk(token, 0, 0);
        Assert.False(w.Act(token, "plant", id: old).ok);
        w.Act(token, "water");
        Assert.True(w.Act(token, "plant", id: old).ok);
    }
}
