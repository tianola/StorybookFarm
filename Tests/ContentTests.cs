using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// M4 content packs: data only, strictly validated, refused rather than half-loaded.
public sealed class ContentTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "storybook-content-" + Guid.NewGuid().ToString("N"));

    public ContentTests() => Directory.CreateDirectory(root);

    public void Dispose()
    {
        try { Directory.Delete(root, true); } catch (IOException) { }
    }

    private string Pack(string name, string mod, string? items = null, string? recipes = null)
    {
        var folder = Path.Combine(root, name);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "mod.json"), mod);
        if (items is not null) File.WriteAllText(Path.Combine(folder, "items.json"), items);
        if (recipes is not null) File.WriteAllText(Path.Combine(folder, "recipes.json"), recipes);
        return folder;
    }

    private static string Mod(string id) =>
        "{\"id\":\"" + id + "\",\"name\":\"Test pack\",\"version\":\"1.0.0\",\"gameVersion\":\"1.0\"}";

    [Fact]
    public void Valid_pack_is_reported_by_id_without_touching_the_catalog()
    {
        Pack("good", Mod("test.good"),
            "[{\"id\":\"testbloom\",\"name\":\"Test bloom\",\"category\":\"material\",\"weight\":0.1,\"value\":3}]",
            "[{\"id\":\"testbloomTonic\",\"name\":\"Brew\",\"output\":\"testbloom\",\"station\":\"hand\"," +
            "\"difficulty\":0.2,\"cost\":{\"testbloom\":2}}]");

        var before = ItemCatalog.All.Length;
        var manifest = ContentLoader.Validate(root);
        Assert.Equal(new[] { "test.good" }, manifest.Packs);
        Assert.Equal(before, ItemCatalog.All.Length);
        Assert.Matches("^[0-9a-f]{16}$", manifest.Hash);
    }

    [Fact]
    public void Duplicate_item_id_is_refused()
    {
        Pack("dupe", Mod("test.dupe"),
            "[{\"id\":\"fiber\",\"name\":\"Fibre again\",\"category\":\"material\",\"weight\":0.1,\"value\":1}]");
        var error = Assert.Throws<ContentException>(() => ContentLoader.Validate(root));
        Assert.Contains("fiber", error.Message);
    }

    [Fact]
    public void Recipe_that_outputs_or_costs_an_unknown_item_is_refused()
    {
        Pack("badOutput", Mod("test.output"),
            null,
            "[{\"id\":\"mystery\",\"name\":\"Mystery\",\"output\":\"nothingHere\",\"cost\":{\"fiber\":1}}]");
        Assert.Contains("unknown item", Assert.Throws<ContentException>(() => ContentLoader.Validate(root)).Message);

        Directory.Delete(Path.Combine(root, "badOutput"), true);
        Pack("badCost", Mod("test.cost"), null,
            "[{\"id\":\"mystery\",\"name\":\"Mystery\",\"output\":\"bread\",\"cost\":{\"nothingHere\":1}}]");
        Assert.Contains("nothingHere", Assert.Throws<ContentException>(() => ContentLoader.Validate(root)).Message);
    }

    [Fact]
    public void Pack_without_mod_json_is_refused()
    {
        Directory.CreateDirectory(Path.Combine(root, "empty"));
        Assert.Contains("mod.json", Assert.Throws<ContentException>(() => ContentLoader.Validate(root)).Message);
    }

    [Fact]
    public void Unknown_item_field_is_refused_so_typos_do_not_silently_do_nothing()
    {
        Pack("typo", Mod("test.typo"),
            "[{\"id\":\"testrock\",\"name\":\"Test rock\",\"category\":\"material\",\"wieght\":2}]");
        Assert.Contains("not valid", Assert.Throws<ContentException>(() => ContentLoader.Validate(root)).Message);
    }

    // ---- M4 join handshake: the client proves which content set it is running ----

    private static JoinReply? JoinHashed(TestWorld w, string name, string hash, out int status, out string message)
    {
        var result = w.Farm.Join(new JoinRequest { name = name, contentHash = hash });
        status = result.StatusCode;
        message = result.ErrorMessage ?? string.Empty;
        return result.Value;
    }

    [Fact]
    public void A_client_advertising_a_different_content_set_cannot_join_the_world()
    {
        var w = new TestWorld("serverhash000000");
        var reply = JoinHashed(w, "Farmer", "clienthash000000", out var status, out var message);
        Assert.Equal(409, status);
        Assert.Null(reply);
        Assert.Contains("Content mismatch", message);
        Assert.Contains("serverhash000000", message);
    }

    [Fact]
    public void A_client_with_the_matching_hash_joins_and_learns_the_authoritative_hash()
    {
        var w = new TestWorld("serverhash000000");
        var reply = JoinHashed(w, "Farmer", " serverhash000000 ", out var status, out _);
        Assert.Equal(200, status);
        Assert.NotNull(reply);
        Assert.Equal("serverhash000000", reply!.contentHash);
    }

    [Fact]
    public void A_client_that_never_learned_a_hash_still_joins_and_receives_the_real_one()
    {
        var w = new TestWorld("serverhash000000");
        Assert.NotNull(JoinHashed(w, "Farmer", "", out var status, out _));
        Assert.Equal(200, status);

        var blank = new TestWorld("serverhash000000");
        Assert.NotNull(JoinHashed(blank, "Farmer", null!, out var first, out _));
        Assert.Equal(200, first);
    }

    [Fact]
    public void Join_without_any_content_configuration_never_rejects_a_hash()
    {
        var w = new TestWorld();
        var reply = JoinHashed(w, "Farmer", "whatever-the-client-says", out var status, out _);
        Assert.Equal(200, status);
        Assert.Equal(string.Empty, reply!.contentHash);
    }

    [Fact]
    public void Loading_registers_the_pack_into_the_live_catalogs_once()
    {
        Pack("live", Mod("test.live"),
            "[{\"id\":\"testpebble\",\"name\":\"Test pebble\",\"category\":\"material\",\"weight\":0.1,\"value\":2}]",
            "[{\"id\":\"testpebbleStack\",\"name\":\"Stack pebbles\",\"output\":\"testpebble\",\"outputCount\":2," +
            "\"station\":\"hand\",\"difficulty\":0.1,\"cost\":{\"testpebble\":3}}]");

        var manifest = ContentLoader.Load(root);
        Assert.Equal(new[] { "test.live" }, manifest.Packs);
        Assert.True(ItemCatalog.Exists("testpebble"));
        var recipe = RecipeCatalog.Find("testpebbleStack");
        Assert.NotNull(recipe);
        Assert.Equal(2, recipe!.OutputCount);
        Assert.Equal("testpebble", recipe.Output);
    }
}
