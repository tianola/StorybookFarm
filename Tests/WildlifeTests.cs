using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// The animals that are not enemies: they roam on the world clock, they mind a player who is
// walking, and they hand something over to one who stands still beside them.
public sealed class WildlifeTests
{
    private static TestWorld Valley(out string token, double hour = 10)
    {
        var world = new TestWorld();
        var now = world.Clock.GetUtcNow().ToUnixTimeMilliseconds();
        world.Store.Save(new FarmData
        {
            WorldStartUnixMs = now - (long)(WorldClock.DaySeconds * 1000 * hour / 24.0)
        }.Normalize(now));
        world.Restart();
        token = world.Player("Iris").token;
        return world;
    }

    private static WildlifeSnapshot Animal(FarmSnapshot farm, int id) =>
        farm.wildlife.Single(animal => animal.id == id);

    // Animals keep their distance from anyone walking, so closing in means walking at where the
    // animal is now, several times over, exactly as a player does.
    private static void Approach(TestWorld world, string token, int id)
    {
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var animal = Animal(world.Snapshot(token), id);
            world.Walk(token, animal.x, animal.z, token);
        }
    }

    [Fact]
    public void Every_animal_is_published_with_its_gift_and_where_it_lives()
    {
        var world = Valley(out var token);
        var farm = world.Snapshot(token);
        Assert.Equal(WildlifeCatalog.All.Length, farm.wildlife.Length);
        var hen = Animal(farm, 0);
        Assert.Equal("hen", hen.kind);
        Assert.Equal("egg", hen.gift);
        Assert.Equal("Fresh egg", ItemCatalog.Get(hen.gift).Name);
        Assert.True(hen.ready, "a fresh valley's animals start with something to give.");
        Assert.Equal(WildlifeCatalog.Grazing, hen.posture);
        // The fox is there for the life of the place, not for loot.
        var fox = Animal(farm, 6);
        Assert.Equal(string.Empty, fox.gift);
        Assert.False(fox.ready);
    }

    [Fact]
    public void An_animal_roams_on_the_world_clock_and_sleeps_at_night()
    {
        var world = Valley(out var token);
        var first = Animal(world.Snapshot(token), 4);
        world.Advance(6, token);
        var later = Animal(world.Snapshot(token), 4);
        Assert.NotEqual(first.x, later.x);
        var def = WildlifeCatalog.Find(4)!;
        Assert.True(GameWorld.Distance(later.x, later.z, def.HomeX, def.HomeZ) <= def.Range + 0.01,
            "a roaming animal stays around its home range.");

        // 22:00: the valley is dark and the doe is bedded down at home.
        var night = Valley(out var nightToken, hour: 22);
        var resting = Animal(night.Snapshot(nightToken), 4);
        Assert.Equal(WildlifeCatalog.Resting, resting.posture);
        Assert.Equal(def.HomeX, resting.x, 3);
        Assert.Equal(def.HomeZ, resting.z, 3);
    }

    [Fact]
    public void A_walking_player_startles_an_animal_and_it_keeps_its_distance()
    {
        var world = Valley(out var token);
        var def = WildlifeCatalog.Find(0)!;
        Approach(world, token, 0);
        var startled = Animal(world.Snapshot(token), 0);
        Assert.True(startled.startled, "walking up to an animal startles it.");
        Assert.Equal(WildlifeCatalog.Startled, startled.posture);
        var me = world.Me(token);
        Assert.True(GameWorld.Distance(startled.x, startled.z, me.x, me.z) >= def.ShyRadius,
            "a startled animal is never left inside the ring it minds.");

        // Standing still for a moment is all it takes: the server's own memory of movement
        // expires, and then the hen closes the gap on her own.
        world.Clock.Advance(1.2);
        var calm = Animal(world.Snapshot(token), 0);
        Assert.False(calm.startled);
        world.Clock.Advance(3);
        var waiting = Animal(world.Snapshot(token), 0);
        var still = world.Me(token);
        Assert.True(GameWorld.Distance(waiting.x, waiting.z, still.x, still.z) <= WildlifeCatalog.CoaxRadius,
            "a hen comes within reach of a player who waits.");
    }

    [Fact]
    public void Coaxing_needs_reach_and_stillness_and_then_gives_the_gift_once()
    {
        var world = Valley(out var token);
        var def = WildlifeCatalog.Find(0)!;

        var far = world.Act(token, new FarmAction { action = "coax", animalId = 0 });
        Assert.False(far.ok);
        Assert.Contains("out of reach", far.message);

        Approach(world, token, 0);
        var chased = world.Act(token, new FarmAction { action = "coax", animalId = 0 });
        Assert.False(chased.ok);
        Assert.Contains("Stand still", chased.message);

        world.Clock.Advance(4);
        var eggs = world.Me(token).items.FirstOrDefault(slot => slot.item == "egg")?.count ?? 0;
        var given = world.Act(token, new FarmAction { action = "coax", animalId = 0 });
        Assert.True(given.ok, given.message);
        Assert.Contains("Fresh egg", given.message);
        Assert.True((world.Me(token).items.FirstOrDefault(slot => slot.item == "egg")?.count ?? 0) > eggs);
        Assert.False(Animal(world.Snapshot(token), 0).ready, "the hen needs to rest before the next egg.");

        var again = world.Act(token, new FarmAction { action = "coax", animalId = 0 });
        Assert.False(again.ok);
        Assert.Contains("nothing to spare", again.message);
    }

    [Fact]
    public void An_animal_with_nothing_to_give_says_so_instead_of_paying_out()
    {
        var world = Valley(out var token);
        var def = WildlifeCatalog.Find(12)!;
        Approach(world, token, 12);
        world.Clock.Advance(4);
        var reply = world.Act(token, new FarmAction { action = "coax", animalId = 12 });
        Assert.False(reply.ok);
        Assert.Contains("that is all it has", reply.message);
    }

    [Fact]
    public void The_rest_timer_is_the_only_wildlife_state_that_is_saved()
    {
        var world = Valley(out var token);
        var def = WildlifeCatalog.Find(0)!;
        Approach(world, token, 0);
        world.Clock.Advance(4);
        Assert.True(world.Act(token, new FarmAction { action = "coax", animalId = 0 }).ok);

        var saved = world.Store.Peek()!;
        Assert.Equal(WildlifeCatalog.All.Length, saved.Wildlife.Length);
        Assert.True(saved.Wildlife.Single(animal => animal.Id == 0).ReadyAtUnixMs > 0);
        Assert.All(saved.Wildlife.Where(animal => animal.Id != 0),
            animal => Assert.Equal(0, animal.ReadyAtUnixMs));

        // A restart keeps the timer and nothing else: the animal is wherever the clock says.
        world.Restart();
        var rejoined = world.Player("Iris").token;
        Assert.False(Animal(world.Snapshot(rejoined), 0).ready);
    }

    [Fact]
    public void A_save_from_before_the_wildlife_existed_gains_the_whole_catalog()
    {
        var world = new TestWorld();
        var now = world.Clock.GetUtcNow().ToUnixTimeMilliseconds();
        var old = new FarmData { Version = 5, Wildlife = System.Array.Empty<WildlifeData>() };
        world.Store.Save(old.Normalize(now));
        world.Restart();
        var token = world.Player("Iris").token;
        Assert.Equal(WildlifeCatalog.All.Length, world.Snapshot(token).wildlife.Length);
        Assert.All(world.Snapshot(token).wildlife, animal => Assert.True(animal.secondsToReady == 0));
    }

    [Fact]
    public void Indoors_the_player_neither_startles_nor_coaxes_anything()
    {
        var world = Valley(out var token);
        var room = InteriorCatalog.All.First();
        world.Walk(token, room.DoorX, room.DoorZ, token);
        Assert.True(world.Act(token, new FarmAction { action = "enter", interiorId = room.Id }).ok);
        var reply = world.Act(token, new FarmAction { action = "coax", animalId = 0 });
        Assert.False(reply.ok);
        Assert.Contains("Step outside", reply.message);

        Assert.All(world.Snapshot(token).wildlife, animal => Assert.False(animal.startled));
    }
}
