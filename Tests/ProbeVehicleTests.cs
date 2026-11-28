using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// The camera probe needs real server-authoritative mounts to measure bicycle and car speed, and
// the dev-only Farm:ProbeVehicle flag is how it gets them. These tests pin down that the grant
// needs both the flag and the scripted probe's session name, that it only ever hands out vehicles
// named on that flag, and that the speeds it measures are the server's own.
public sealed class ProbeVehicleTests
{
    // A world whose server was launched with Farm:ProbeVehicle=<vehicles>.
    private static FarmService Flagged(TestWorld world, params string[] vehicles) =>
        new(world.Clock, world.Store, 1, null, vehicles);

    private static ActionReply Do(FarmService farm, string token, string action, string? vehicle = null) =>
        TestWorld.Good(farm.Act(token, new FarmAction
        {
            commandId = Guid.NewGuid().ToString(), action = action, vehicle = vehicle
        }));

    [Fact]
    public void The_probe_name_gets_no_vehicle_without_the_flag()
    {
        var w = new TestWorld();
        var probe = w.Player("Probe 101");
        var action = Do(w.Farm, probe.token, "mount");
        Assert.False(action.ok);
        Assert.Equal("You do not own a vehicle.", action.message);
        var me = w.Me(probe.token);
        Assert.True(string.IsNullOrEmpty(me.vehicle));
        Assert.False(me.mounted);
    }

    [Fact]
    public void The_flag_does_not_reach_a_session_that_is_not_the_probe()
    {
        var w = new TestWorld();
        var farm = Flagged(w, "bicycle");
        var joined = TestWorld.Good(farm.Join(new JoinRequest { name = "Farmer" }));
        var action = Do(farm, joined.token, "mount");
        Assert.False(action.ok);
        var me = action.farm.players.Single(player => player.name == "Farmer");
        Assert.True(string.IsNullOrEmpty(me.vehicle));
        Assert.False(me.mounted);
    }

    [Fact]
    public void The_flag_grants_the_probe_a_bicycle_at_the_servers_sprint_speed()
    {
        var w = new TestWorld();
        const string name = "Probe 102";
        var farm = Flagged(w, "bicycle");
        var joined = TestWorld.Good(farm.Join(new JoinRequest { name = name }));
        var action = Do(farm, joined.token, "mount", "bicycle");
        Assert.True(action.ok, action.message);
        var me = action.farm.players.Single(player => player.name == name);
        Assert.Equal("bicycle", me.vehicle);
        Assert.True(me.mounted);
        // Sprint is authority speed: a second of movement covers 3.5 m/s × 1.9, not walk speed.
        // The server clamps one request to 0.25 s, so the second is four requests.
        var startZ = me.z;
        for (var quarter = 0; quarter < 4; quarter++)
        {
            w.Clock.Advance(.25);
            TestWorld.Good(farm.Move(joined.token, new MoveRequest { x = 0, z = 1 }));
        }
        var after = TestWorld.Good(farm.GetFarm(joined.token)).players.Single(player => player.name == name);
        Assert.InRange(after.z - startZ, 6.3f, 6.9f);
    }

    [Fact]
    public void The_probe_gets_the_car_its_phase_asks_for_at_authority_speed()
    {
        var w = new TestWorld();
        const string name = "Probe 201";
        var farm = Flagged(w, "bicycle", "car");
        var joined = TestWorld.Good(farm.Join(new JoinRequest { name = name }));
        var action = Do(farm, joined.token, "mount", "car");
        Assert.True(action.ok, action.message);
        var me = action.farm.players.Single(player => player.name == name);
        Assert.Equal("car", me.vehicle);
        Assert.True(me.mounted);
        // The drive phase must be the server's 3.5 m/s × 4.2 car = 14.7 m/s, not the client's
        // idea of it: four clamped quarter-second requests cover one second of driving.
        var startZ = me.z;
        for (var quarter = 0; quarter < 4; quarter++)
        {
            w.Clock.Advance(.25);
            TestWorld.Good(farm.Move(joined.token, new MoveRequest { x = 0, z = 1 }));
        }
        var after = TestWorld.Good(farm.GetFarm(joined.token)).players.Single(player => player.name == name);
        Assert.InRange(after.z - startZ, 14.2f, 15.2f);
    }

    [Fact]
    public void The_probe_can_swap_its_granted_bicycle_for_the_car()
    {
        var w = new TestWorld();
        const string name = "Probe 202";
        var farm = Flagged(w, "bicycle", "car");
        var joined = TestWorld.Good(farm.Join(new JoinRequest { name = name }));
        Assert.Equal("bicycle", Do(farm, joined.token, "mount", "bicycle")
            .farm.players.Single(player => player.name == name).vehicle);
        Assert.True(Do(farm, joined.token, "dismount").ok);
        var drive = Do(farm, joined.token, "mount", "car");
        Assert.True(drive.ok, drive.message);
        var me = drive.farm.players.Single(player => player.name == name);
        Assert.Equal("car", me.vehicle);
        Assert.True(me.mounted);
    }

    [Fact]
    public void The_flag_never_grants_a_vehicle_it_was_not_launched_with()
    {
        var w = new TestWorld();
        const string name = "Probe 203";
        var farm = Flagged(w, "bicycle");
        var joined = TestWorld.Good(farm.Join(new JoinRequest { name = name }));
        // A scripted probe (or anyone pretending to be one) cannot name its own vehicle: the
        // request falls back to the allowlist, so the flag stays the whole authority.
        var action = Do(farm, joined.token, "mount", "car");
        Assert.True(action.ok, action.message);
        Assert.Equal("bicycle", action.farm.players.Single(player => player.name == name).vehicle);
    }

    [Fact]
    public void The_flag_never_replaces_a_vehicle_the_probe_already_owns()
    {
        var w = new TestWorld();
        const string name = "Probe 103";
        var now = w.Clock.GetUtcNow().ToUnixTimeMilliseconds();
        var profile = ProfileData.Create(name, now) with { Vehicle = "scooter", Fuel = 100, VehicleHealth = 100 };
        w.Store.Save(new FarmData
        {
            WorldStartUnixMs = now,
            Profiles = new Dictionary<string, ProfileData>(StringComparer.Ordinal) { [name] = profile }
        }.Normalize(now));
        var farm = Flagged(w, "bicycle", "car");
        var joined = TestWorld.Good(farm.Join(new JoinRequest { name = name }));
        var action = Do(farm, joined.token, "mount", "car");
        Assert.True(action.ok, action.message);
        Assert.Equal("scooter", action.farm.players.Single(player => player.name == name).vehicle);
    }
}
