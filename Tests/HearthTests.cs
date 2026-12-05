using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// Cooking is a hearth thing: a cottage or inn fixture, never a point in the open world.
public sealed class HearthTests
{
    private sealed class Kitchen
    {
        public FakeClock Clock { get; } = new();
        public FarmService Farm { get; }
        public string Token { get; }

        public Kitchen(Dictionary<string, int> items, int homeTier = 0)
        {
            var now = Clock.GetUtcNow().ToUnixTimeMilliseconds();
            var start = now - (long)(9 / 24.0 * WorldClock.DaySeconds * 1000);
            var store = new MemoryStore();
            store.Save(new FarmData
            {
                HomeTier = homeTier,
                WorldStartUnixMs = start,
                Profiles = new Dictionary<string, ProfileData>(StringComparer.Ordinal)
                {
                    ["Iris"] = ProfileData.Create("Iris", now) with { Items = items }
                }
            }.Normalize(now));
            Farm = new FarmService(Clock, store, 1);
            Token = TestWorld.Good(Farm.Join(new JoinRequest { name = "Iris" })).token;
        }

        public FarmSnapshot Snapshot() => TestWorld.Good(Farm.GetFarm(Token));

        public ActionReply Act(string action, Action<FarmAction>? configure = null)
        {
            var command = new FarmAction { commandId = Guid.NewGuid().ToString(), action = action };
            configure?.Invoke(command);
            return TestWorld.Good(Farm.Act(Token, command));
        }

        public void Walk(float x, float z)
        {
            for (var step = 0; step < 400; step++)
            {
                var player = Snapshot().players.Single();
                double dx = x - player.x, dz = z - player.z;
                var distance = Math.Sqrt(dx * dx + dz * dz);
                if (distance < 0.01) return;
                Clock.Advance(Math.Min(0.25, distance / 20.0));
                TestWorld.Good(Farm.Move(Token, new MoveRequest { x = (float)(dx / distance), z = (float)(dz / distance) }));
            }
            Assert.Fail("Could not reach " + x + "," + z);
        }

        public void EnterCottage()
        {
            Walk(-7, 3);
            var entered = Act("enter", action => action.interiorId = "cottage");
            Assert.True(entered.ok, entered.message);
        }

        public void WalkTo(string room, string fixtureKind)
        {
            var def = InteriorCatalog.Find(room)!;
            var fixture = def.Fixtures.First(f => f.Kind == fixtureKind);
            Walk(InteriorCatalog.FixtureX(def, fixture), InteriorCatalog.FixtureZ(def, fixture));
        }

        public int Count(string item) =>
            Snapshot().players.Single().items.Where(slot => slot.item == item).Sum(slot => slot.count);
    }

    private static Dictionary<string, int> Pack(params (string Item, int Count)[] items) =>
        items.ToDictionary(pair => pair.Item, pair => pair.Count, StringComparer.Ordinal);

    [Fact]
    public void Every_cooked_recipe_is_a_hearth_recipe_and_the_cottage_has_a_hearth()
    {
        foreach (var id in new[] { "bread", "stew", "grilledFish", "tea", "omelette" })
            Assert.Equal("hearth", RecipeCatalog.Find(id)!.Station);
        Assert.Contains(InteriorCatalog.Find("cottage")!.Fixtures, fixture => fixture.Kind == "hearth");
    }

    [Fact]
    public void Cooking_in_the_open_is_refused_and_keeps_the_ingredients()
    {
        var k = new Kitchen(Pack(("crop", 2)));
        var cooked = k.Act("craft", action => action.recipe = "bread");
        Assert.False(cooked.ok);
        Assert.Contains("hearth", cooked.message);
        Assert.Equal(2, k.Count("crop"));
        Assert.Equal(0, k.Count("bread"));
    }

    [Fact]
    public void Standing_in_the_cottage_away_from_the_hearth_does_not_cook()
    {
        var k = new Kitchen(Pack(("crop", 2)));
        k.EnterCottage();
        k.WalkTo("cottage", "bed");
        var cooked = k.Act("craft", action => action.recipe = "bread");
        Assert.False(cooked.ok);
        Assert.Equal(2, k.Count("crop"));
    }

    [Fact]
    public void The_cottage_hearth_turns_ingredients_into_food()
    {
        var k = new Kitchen(Pack(("crop", 2)));
        k.EnterCottage();
        k.WalkTo("cottage", "hearth");
        var cooked = k.Act("craft", action => action.recipe = "bread");
        Assert.True(cooked.ok, cooked.message);
        Assert.Equal(0, k.Count("crop"));
        Assert.Equal(1, k.Count("bread"));
    }

    [Theory]
    [InlineData(0, "Common", 1)]
    [InlineData(1, "Rare", 1)]
    [InlineData(2, "Rare", 2)]
    public void A_better_cottage_cooks_better_and_at_the_top_in_bigger_batches(int tier, string label, int bread)
    {
        var k = new Kitchen(Pack(("crop", 2)), tier);
        k.EnterCottage();
        k.WalkTo("cottage", "hearth");
        var cooked = k.Act("craft", action => { action.recipe = "bread"; action.precision = .72f; });
        Assert.True(cooked.ok, cooked.message);
        Assert.Contains(label, cooked.message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(bread, k.Count("bread"));
    }

    [Fact]
    public void The_cottage_bonus_does_not_follow_the_cook_to_the_inn_hearth()
    {
        var def = InteriorCatalog.Find("inn")!;
        var k = new Kitchen(Pack(("crop", 2)), 2);
        k.Walk(def.DoorX, def.DoorZ);
        var entered = k.Act("enter", action => action.interiorId = "inn");
        Assert.True(entered.ok, entered.message);
        k.WalkTo("inn", "hearth");
        var cooked = k.Act("craft", action => { action.recipe = "bread"; action.precision = .72f; });
        Assert.True(cooked.ok, cooked.message);
        Assert.Contains("Common", cooked.message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, k.Count("bread"));
    }

    [Fact]
    public void A_missing_ingredient_is_named_and_nothing_is_spent()
    {
        var k = new Kitchen(Pack(("egg", 2)));
        k.EnterCottage();
        k.WalkTo("cottage", "hearth");
        var cooked = k.Act("craft", action => action.recipe = "omelette");
        Assert.False(cooked.ok);
        Assert.Contains("Mushroom", cooked.message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, k.Count("egg"));
    }

    [Fact]
    public void The_hearth_also_gives_a_drink_and_a_wash()
    {
        var k = new Kitchen(Pack());
        k.EnterCottage();
        k.WalkTo("cottage", "hearth");
        Assert.True(k.Act("drink").ok);
        Assert.True(k.Act("wash").ok);
    }
}
