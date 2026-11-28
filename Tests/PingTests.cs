using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// A ping is a co-op waypoint: the server places it at its own record of the sender's position,
// publishes it to every session for three seconds, and refuses a second one per cooldown. These
// tests drive the real service so the wire fields a second client reads are the ones asserted.
public sealed class PingTests
{
    private static FarmAction PingCommand() =>
        new() { commandId = Guid.NewGuid().ToString(), action = "ping" };

    [Fact]
    public void A_ping_publishes_the_senders_server_position_to_another_session()
    {
        var world = new TestWorld();
        var ada = world.Player("Ada");
        var bo = world.Player("Bo");
        world.Walk(ada.token, 6, -3);

        var reply = world.Act(ada.token, PingCommand());
        Assert.True(reply.ok, reply.message);
        Assert.Equal("Pinged the map.", reply.message);

        // The second client's snapshot is the contract: it sees where the server says Ada stood,
        // not a coordinate Ada supplied.
        var seen = world.Snapshot(bo.token).players.Single(player => player.name == "Ada");
        Assert.InRange(seen.pingX, 5.5f, 6.5f);
        Assert.InRange(seen.pingZ, -3.5f, -2.5f);
        Assert.True(seen.pingAtUnixMs > 0);

        // The marker belongs to the session that placed it, not to everyone.
        var own = world.Snapshot(bo.token).players.Single(player => player.name == "Bo");
        Assert.Equal(0, own.pingAtUnixMs);
        Assert.Equal(0f, own.pingX);
    }

    [Fact]
    public void A_second_ping_inside_the_cooldown_is_refused_and_the_wait_is_named()
    {
        var world = new TestWorld();
        var ada = world.Player("Ada");

        Assert.True(world.Act(ada.token, PingCommand()).ok);
        var quick = world.Act(ada.token, PingCommand());
        Assert.False(quick.ok);
        Assert.Contains("cooling down", quick.message);

        world.Clock.Advance(PingRules.CooldownMs / 1000.0 + .1);
        Assert.True(world.Act(ada.token, PingCommand()).ok);
    }

    [Fact]
    public void A_ping_disappears_from_the_snapshot_once_its_lifetime_ends()
    {
        var world = new TestWorld();
        var ada = world.Player("Ada");
        var bo = world.Player("Bo");
        Assert.True(world.Act(ada.token, PingCommand()).ok);
        Assert.True(world.Snapshot(bo.token).players.Single(p => p.name == "Ada").pingAtUnixMs > 0);

        world.Clock.Advance(PingRules.LifetimeMs / 1000.0 + .1);

        var expired = world.Snapshot(bo.token).players.Single(p => p.name == "Ada");
        Assert.Equal(0, expired.pingAtUnixMs);
        Assert.Equal(0f, expired.pingX);
        Assert.Equal(0f, expired.pingZ);
    }

    [Fact]
    public void A_ping_is_refused_indoors_where_the_room_has_its_own_space()
    {
        var world = new TestWorld();
        var ada = world.Player("Ada");
        world.Walk(ada.token, -7f, 4.4f);
        Assert.True(world.Act(ada.token, new FarmAction
        {
            commandId = Guid.NewGuid().ToString(), action = "enter", interiorId = "cottage"
        }).ok);

        var reply = world.Act(ada.token, PingCommand());
        Assert.False(reply.ok);
        Assert.Equal(PingRules.IndoorRefusal, reply.message);
        Assert.Equal(0f, world.Me(ada.token).pingX);
    }

    [Fact]
    public void A_failed_save_leaves_no_ping_on_the_session()
    {
        var world = new TestWorld();
        var ada = world.Player("Ada");
        world.Store.FailWrites = true;

        var reply = world.Farm.Act(ada.token, PingCommand());
        Assert.Equal(503, reply.StatusCode);
        Assert.Equal(0, world.Me(ada.token).pingAtUnixMs);
    }
}
