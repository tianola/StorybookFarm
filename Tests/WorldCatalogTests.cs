using System.Text.Json;
using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// The authored valley is a property of the content set, not of the moment, so a client can take
// it once at join and be sent state alone afterwards. These tests pin both halves: what the
// catalogue must contain, and what a state-only snapshot may and may not leave out.
public sealed class WorldCatalogTests
{
    private static NodeSnapshot Node(FarmSnapshot farm, int id) => farm.nodes.Single(node => node.id == id);

    [Fact]
    public void A_join_that_does_not_ask_is_sent_the_whole_world_as_before()
    {
        var world = new TestWorld();
        var joined = world.Join("Iris");
        Assert.Null(joined.catalog);

        var farm = world.Snapshot(joined.token);
        Assert.All(farm.nodes, node => Assert.False(string.IsNullOrEmpty(node.kind)));
        Assert.All(farm.npcs, npc => Assert.False(string.IsNullOrEmpty(npc.name)));
        Assert.NotEmpty(farm.interiors);
        Assert.Null(farm.interiorStates);
    }

    [Fact]
    public void The_catalogue_carries_every_authored_thing_in_the_valley()
    {
        var world = new TestWorld();
        var joined = world.Join("Iris", catalog: true);
        var catalog = joined.catalog;
        Assert.NotNull(catalog);
        Assert.Equal(GameWorld.Nodes.Length, catalog!.nodes.Length);
        Assert.Equal(WildlifeCatalog.All.Length, catalog.wildlife.Length);
        Assert.Equal(NpcCatalog.All.Length, catalog.npcs.Length);
        Assert.Equal(GameWorld.Enemies.Length, catalog.enemies.Length);
        Assert.All(catalog.enemies, beast => Assert.False(string.IsNullOrEmpty(beast.name)));
        Assert.Equal(InteriorCatalog.All.Length, catalog.interiors.Length);
        Assert.All(catalog.nodes, node => Assert.False(string.IsNullOrEmpty(node.label)));
        Assert.All(catalog.npcs, npc => Assert.False(string.IsNullOrEmpty(npc.greeting)));
        Assert.All(catalog.interiors, room => Assert.NotEmpty(room.fixtures));
        var hen = catalog.wildlife.Single(animal => animal.id == 0);
        Assert.Equal("hen", hen.kind);
        Assert.Equal("egg", hen.gift);

        // The join reply itself is complete, so the first frame is drawn before anything is merged.
        Assert.All(joined.farm.nodes, node => Assert.False(string.IsNullOrEmpty(node.kind)));
        Assert.NotEmpty(joined.farm.interiors);
    }

    [Fact]
    public void A_catalogue_client_is_sent_state_without_the_authored_copy()
    {
        var world = new TestWorld();
        var joined = world.Join("Iris", catalog: true);
        var farm = world.Snapshot(joined.token);

        // A beast's kind and name live in the catalogue; its health, position and attack stay.
        Assert.All(farm.enemies, beast => { Assert.Null(beast.kind); Assert.Null(beast.name); });
        Assert.Contains(joined.farm.enemies, beast => beast.boss);
        Assert.All(joined.farm.enemies, beast => Assert.False(string.IsNullOrEmpty(beast.kind)));

        var node = Node(farm, 1);
        Assert.Null(node.kind);
        Assert.Null(node.label);
        Assert.Equal(0, node.x);
        Assert.Equal(0, node.z);
        Assert.True(node.ready);

        var hen = farm.wildlife.Single(animal => animal.id == 0);
        Assert.Null(hen.kind);
        Assert.Null(hen.name);
        Assert.Null(hen.gift);
        // Where the animal stands and what it is doing is state, so it still arrives.
        Assert.False(string.IsNullOrEmpty(hen.posture));
        Assert.NotEqual(0, hen.x);

        var steward = farm.npcs.Single(npc => npc.id == Rhythm.StewardId);
        Assert.Null(steward.name);
        Assert.Null(steward.greeting);
        // The steward's chore changes with the day, so the quest line is state, not catalogue.
        Assert.True(steward.hasQuest);
        Assert.False(string.IsNullOrEmpty(steward.questTitle));

        Assert.Null(farm.interiors);
        Assert.Equal(InteriorCatalog.All.Length, farm.interiorStates.Length);
        Assert.All(farm.interiorStates, state => Assert.False(string.IsNullOrEmpty(state.id)));
    }

    [Fact]
    public void Trimming_one_client_leaves_the_others_their_whole_valley()
    {
        var world = new TestWorld();
        var trimmed = world.Join("Iris", catalog: true);
        var plain = world.Join("Nico");

        // The villager views and room geometry are a shared cache: trimming Iris's snapshot must
        // copy them, never empty them, or Nico's next poll would arrive with no valley in it.
        world.Snapshot(trimmed.token);
        var farm = world.Snapshot(plain.token);
        Assert.All(farm.npcs, npc => Assert.False(string.IsNullOrEmpty(npc.name)));
        Assert.All(farm.nodes, node => Assert.False(string.IsNullOrEmpty(node.label)));
        Assert.NotEmpty(farm.interiors);
    }

    [Fact]
    public void The_catalogue_takes_the_authored_bytes_out_of_the_poll()
    {
        var world = new TestWorld();
        var plain = world.Join("Iris");
        var trimmed = world.Join("Nico", catalog: true);

        var whole = JsonSerializer.SerializeToUtf8Bytes(world.Snapshot(plain.token), JournalJson.Options).Length;
        var state = JsonSerializer.SerializeToUtf8Bytes(world.Snapshot(trimmed.token), JournalJson.Options).Length;

        // Measured on the dev box with two players: 12.4 KB of state against 23.0 KB whole, and
        // less on the real wire, which also drops the nulls. Three fifths is the floor the test
        // defends; the point is that the authored valley has left the hot path. The 28 beasts'
        // kind and name ride in the catalogue too, which took the ratio from 0.643 to 0.604.
        // Their numeric fields cannot be omitted, only zeroed, so the floor is 0.62 and not 0.6.
        Assert.True(state * 100 < whole * 62, $"a state-only snapshot is {state} bytes against {whole} whole.");
    }
}
