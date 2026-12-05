using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// The title menu: GET /api/save tells Continue from New game, POST /api/new-farm replaces the
// farm after keeping a copy, and a farm saved by an older build still opens behind Continue.
public sealed class SaveMenuTests
{
    private static readonly JsonSerializerOptions Camel = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    [Fact]
    public void A_valley_nobody_has_acted_in_is_not_started()
    {
        var world = new TestWorld();
        var summary = world.Farm.Summary();
        Assert.False(summary.started);
        Assert.Equal(1, summary.day);
        Assert.Empty(summary.farmers);
        Assert.Equal(0, summary.online);

        // Joining alone writes nothing, so the menu still offers a new farm only.
        world.Join("Iris");
        summary = world.Farm.Summary();
        Assert.False(summary.started);
        Assert.Equal(1, summary.online);
    }

    [Fact]
    public void The_first_action_makes_the_farm_worth_continuing()
    {
        var world = new TestWorld();
        var iris = world.Player("Iris");
        world.Walk(iris.token, 0, 0);
        Assert.True(world.Act(iris.token, "plant").ok);
        var summary = world.Farm.Summary();
        Assert.True(summary.started);
        Assert.Equal(new[] { "Iris" }, summary.farmers);
        Assert.Equal(FarmRules.StartingCoins, summary.coins);
    }

    [Fact]
    public void A_new_farm_waits_for_everyone_to_leave_then_starts_over()
    {
        var world = new TestWorld();
        var iris = world.Player("Iris");
        world.Walk(iris.token, 0, 0);
        Assert.True(world.Act(iris.token, "plant").ok);
        var oldSeed = world.Store.Peek()!.WorldSeed;

        var refused = world.Farm.StartNewFarm();
        Assert.Equal(409, refused.StatusCode);
        Assert.Equal(oldSeed, world.Store.Peek()!.WorldSeed);

        Assert.Equal(200, world.Farm.Leave(iris.token).StatusCode);
        var fresh = world.Farm.StartNewFarm();
        Assert.Equal(200, fresh.StatusCode);
        Assert.False(fresh.Value!.started);
        Assert.Empty(fresh.Value.farmers);

        var saved = world.Store.Peek()!;
        Assert.NotEqual(oldSeed, saved.WorldSeed);
        Assert.Empty(saved.Profiles);
        Assert.All(saved.Plots, plot => Assert.Equal("empty", plot.Stage));

        // The next join lands in the new valley, and a restart reopens the same one.
        var again = world.Join("Iris");
        Assert.Equal(saved.WorldSeed, again.farm.world.seed);
        world.Restart();
        Assert.Equal(saved.WorldSeed, world.Join("Mira").farm.world.seed);
    }

    [Fact]
    public void A_failed_write_leaves_the_current_farm_in_place()
    {
        var world = new TestWorld();
        var iris = world.Player("Iris");
        world.Walk(iris.token, 0, 0);
        Assert.True(world.Act(iris.token, "plant").ok);
        world.Farm.Leave(iris.token);
        var before = world.Store.Peek()!;
        world.Store.FailWrites = true;
        Assert.Equal(503, world.Farm.StartNewFarm().StatusCode);
        world.Store.FailWrites = false;
        Assert.Same(before, world.Store.Peek());
        Assert.True(world.Farm.Summary().started);
        Assert.Equal(before.WorldSeed, world.Join("Iris").farm.world.seed);
    }

    [Fact]
    public void The_old_farm_file_is_archived_before_it_is_replaced()
    {
        using var temp = new TempSave();
        var clock = new FakeClock();
        string oldJson;
        using (var store = new FileFarmStore(temp.SavePath))
        {
            var farm = new FarmService(clock, store, 1);
            var iris = farm.Join(new JoinRequest { name = "Iris" }).Value!;
            farm.Act(iris.token, new FarmAction { commandId = "c1", action = "plant", plotId = 1 });
            farm.Leave(iris.token);
            oldJson = File.ReadAllText(temp.SavePath);
            var fresh = farm.StartNewFarm();
            Assert.Equal(200, fresh.StatusCode);
            Assert.StartsWith("farm-", fresh.Value!.archived);
            var kept = Path.Combine(temp.DirectoryPath, "Archive", fresh.Value.archived);
            Assert.Equal(oldJson, File.ReadAllText(kept));
            // A second new farm in the same second does not overwrite the first copy.
            var second = farm.StartNewFarm();
            Assert.NotEqual(fresh.Value.archived, second.Value!.archived);
            Assert.Equal(oldJson, File.ReadAllText(kept));
        }
        using (var reopened = new FileFarmStore(temp.SavePath))
        {
            var loaded = reopened.Load()!;
            Assert.Empty(loaded.Profiles);
            Assert.Equal(0, loaded.Revision);
        }
    }

    // Continue has to open farms written by earlier builds. Version 5 predates wildlife and soil;
    // version 6 knew only some of today's animals (the list a recent Validate change refused).
    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    public void Continue_opens_a_farm_saved_by_an_older_build(int version)
    {
        using var temp = new TempSave();
        var old = new FarmData { Version = version, Revision = 12, Coins = 77, Wildlife = new FarmData().Wildlife[..3] };
        var json = JsonNode.Parse(JsonSerializer.Serialize(old, Camel))!.AsObject();
        json.Remove("harvestPoints");
        foreach (var plot in json["plots"]!.AsArray()) { plot!.AsObject().Remove("richness"); plot.AsObject().Remove("richnessAtUnixMs"); }
        if (version < 6) json.Remove("wildlife");
        File.WriteAllText(temp.SavePath, json.ToJsonString());

        using var store = new FileFarmStore(temp.SavePath);
        var farm = new FarmService(new FakeClock(), store, 1);
        var summary = farm.Summary();
        Assert.True(summary.started);
        Assert.Equal(77, summary.coins);
        var joined = farm.Join(new JoinRequest { name = "Iris" });
        Assert.Equal(200, joined.StatusCode);
        Assert.Equal(77, joined.Value!.farm.coins);
        Assert.Equal(WildlifeCatalog.All.Length, joined.Value.farm.wildlife.Length);
        // Opening it committed the upgrade, so the next start reads a current-version file.
        Assert.Equal(FarmData.CurrentVersion, JsonNode.Parse(File.ReadAllText(temp.SavePath))!["version"]!.GetValue<int>());
    }

    [Fact]
    public async Task Save_and_new_farm_routes_speak_lowercase_JSON_and_guard_the_wipe()
    {
        using var temp = new TempSave();
        var clock = new FakeClock();
        var app = AppHost.Build(["--urls", "http://127.0.0.1:0", "--Farm:SavePath", temp.SavePath,
            "--Farm:GrowSeconds", "1", "--Logging:LogLevel:Default", "None"], clock);
        await app.StartAsync();
        try
        {
            using var client = new HttpClient { BaseAddress = new Uri(Assert.Single(app.Urls)), Timeout = TimeSpan.FromSeconds(10) };
            var json = new JsonSerializerOptions { IncludeFields = true };
            var response = await client.GetAsync("/api/save");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var text = await response.Content.ReadAsStringAsync();
            Assert.Contains("\"started\":false", text);
            Assert.Equal(HttpStatusCode.MethodNotAllowed, (await client.PostAsync("/api/save", null)).StatusCode);

            async Task<HttpResponseMessage> NewFarm(string body) =>
                await client.PostAsync("/api/new-farm", new StringContent(body, Encoding.UTF8, "application/json"));
            var ok = "{\"confirm\":\"" + NewFarmRequest.Phrase + "\"}";
            Assert.Equal(HttpStatusCode.BadRequest, (await NewFarm("{}")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await NewFarm("{\"confirm\":\"yes\"}")).StatusCode);

            var join = await client.PostAsync("/api/join", new StringContent("{\"name\":\"Iris\"}", Encoding.UTF8, "application/json"));
            var token = (await join.Content.ReadFromJsonAsync<JoinReply>(json))!.token;
            Assert.Equal(HttpStatusCode.Conflict, (await NewFarm(ok)).StatusCode);

            using (var leave = new HttpRequestMessage(HttpMethod.Post, "/api/leave"))
            {
                leave.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
                Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(leave)).StatusCode);
            }
            var fresh = await NewFarm(ok);
            Assert.Equal(HttpStatusCode.OK, fresh.StatusCode);
            var summary = (await fresh.Content.ReadFromJsonAsync<SaveSummary>(json))!;
            Assert.False(summary.started);
            Assert.Equal(0, summary.online);
        }
        finally
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }
}
