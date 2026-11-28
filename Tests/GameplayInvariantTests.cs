using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

public sealed class GameplayInvariantTests
{
    private static ActionReply Rob(TestWorld world, string token) => world.Try(token, new FarmAction
    {
        action = "rob", commandId = Guid.NewGuid().ToString()
    });

    [Fact]
    public void High_skill_tool_bonus_cannot_overfill_the_backpack()
    {
        var world = new TestWorld();
        var name = "Packrat";
        var profile = ProfileData.Create(name, world.Clock.GetUtcNow().ToUnixTimeMilliseconds()) with
        {
            Items = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["wood"] = 82,
                ["axe"] = 1,
                ["fiber"] = 2,
                ["crop"] = 1
            },
            Skills = new Dictionary<string, int>(StringComparer.Ordinal) { ["gathering"] = 1710 },
            Quality = new Dictionary<string, float>(StringComparer.Ordinal) { ["axe"] = .92f }
        };
        world.Store.Save(new FarmData
        {
            Profiles = new Dictionary<string, ProfileData>(StringComparer.Ordinal) { [name] = profile }
        });
        world.Restart();
        var player = world.Player(name);
        var tree = GameWorld.Node(2);
        world.Walk(player.token, tree.X, tree.Z);

        var reply = world.Try(player.token, new FarmAction
        {
            action = "gather", nodeId = tree.Id
        });

        Assert.False(reply.ok);
        Assert.Contains("pack is full", reply.message, StringComparison.OrdinalIgnoreCase);
        var local = reply.farm.players.Single(entry => entry.name == name);
        Assert.True(local.weight <= local.capacity + .001f,
            $"Gathering raised carried weight to {local.weight:0.00} kg over the {local.capacity:0.00} kg capacity.");
        Assert.Equal(82, local.items.Single(entry => entry.item == "wood").count);
    }

    [Fact]
    public void Repeated_market_robbery_waits_before_awarding_more_coins()
    {
        var world = new TestWorld();
        var player = world.Player("Pip");
        world.Walk(player.token, FarmRules.MarketX, FarmRules.MarketZ);

        var first = Rob(world, player.token);
        Assert.True(first.ok, first.message);
        Assert.Equal(FarmRules.StartingCoins + GameRules.RobCoins, first.farm.coins);

        var spam = Rob(world, player.token);
        Assert.False(spam.ok);
        Assert.Contains("Wait", spam.message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(first.farm.coins, spam.farm.coins);

        world.Advance(GameRules.RobberyCooldownMs / 1000.0, player.token);
        var afterCooldown = Rob(world, player.token);
        Assert.True(afterCooldown.ok, afterCooldown.message);
        Assert.Equal(first.farm.coins + GameRules.RobCoins, afterCooldown.farm.coins);
    }

    [Fact]
    public void Failed_trade_offer_save_does_not_publish_the_offer_to_the_recipient()
    {
        var world = new TestWorld();
        var sender = world.Player("Anla");
        var recipient = world.Player("Boro");
        world.Store.FailWrites = true;

        var result = world.Farm.Act(sender.token, new FarmAction
        {
            action = "tradeOffer", target = "Boro", item = "fiber", amount = 1,
            commandId = Guid.NewGuid().ToString()
        });

        Assert.Equal(503, result.StatusCode);
        Assert.Empty(world.Snapshot(recipient.token).trades);
    }

    [Fact]
    public void Failed_mount_save_restores_the_live_session_vehicle_state()
    {
        var world = new TestWorld();
        const string name = "Rider";
        var profile = ProfileData.Create(name, world.Clock.GetUtcNow().ToUnixTimeMilliseconds()) with
        {
            Vehicle = "bicycle", Fuel = 100, VehicleHealth = 100
        };
        world.Store.Save(new FarmData
        {
            Profiles = new Dictionary<string, ProfileData>(StringComparer.Ordinal) { [name] = profile }
        });
        world.Restart();
        var player = world.Player(name);
        world.Store.FailWrites = true;

        var result = world.Farm.Act(player.token, new FarmAction
        {
            action = "mount", commandId = Guid.NewGuid().ToString()
        });

        Assert.Equal(503, result.StatusCode);
        world.Store.FailWrites = false;
        world.Clock.Advance(.25);
        var moved = TestWorld.Good(world.Farm.Move(player.token, new MoveRequest { z = 1 }));
        var local = moved.players.Single(entry => entry.name == name);
        Assert.False(local.mounted);
        Assert.InRange(local.z - GameWorld.Spawn.Z, .85f, .9f);
    }
}
