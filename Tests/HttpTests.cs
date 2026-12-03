using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

public sealed class HttpTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
    private readonly TempSave temp = new();
    private readonly FakeClock clock = new();
    private WebApplication app = null!;
    private HttpClient client = null!;

    public async Task InitializeAsync()
    {
        app = AppHost.Build(["--urls", "http://127.0.0.1:0", "--Farm:SavePath", temp.SavePath,
            "--Farm:GrowSeconds", "1", "--Logging:LogLevel:Default", "None"], clock);
        await app.StartAsync();
        client = new HttpClient { BaseAddress = new Uri(Assert.Single(app.Urls)), Timeout = TimeSpan.FromSeconds(10) };
    }

    public async Task DisposeAsync()
    {
        client?.Dispose();
        if (app is not null) { await app.StopAsync(); await app.DisposeAsync(); }
        temp.Dispose();
    }

    [Fact]
    public async Task Health_join_and_snapshot_use_Unity_lowercase_fields_without_tokens()
    {
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        var join = await Join("  Iris  ");
        Assert.Equal(64, join.token.Length);
        var second = await Join("Other");
        Assert.NotEqual(join.token, second.token);
        var response = await Send("GET", "/api/farm", token: join.token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(text);
        Assert.Equal(30, document.RootElement.GetProperty("coins").GetInt32());
        Assert.Equal(6, document.RootElement.GetProperty("plots").GetArrayLength());
        Assert.False(document.RootElement.TryGetProperty("Coins", out _));
        Assert.DoesNotContain("token", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(join.token, text);
        var farm = JsonSerializer.Deserialize<FarmSnapshot>(text, Json)!;
        Assert.Equal("Iris", farm.players.Single(p => p.id == join.playerId).name);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Basic abc")]
    [InlineData("Bearer unknown")]
    [InlineData("Bearer")]
    [InlineData("Bearer abc def")]
    public async Task Invalid_bearer_headers_return_JSON_401(string? header)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/farm");
        if (header is not null) request.Headers.TryAddWithoutValidation("Authorization", header);
        await Error(await client.SendAsync(request), 401);
    }

    [Fact]
    public async Task Query_token_is_not_authentication_and_expired_or_left_tokens_are_rejected()
    {
        var a = await Join("A");
        var b = await Join("B");
        await Error(await Send("GET", "/api/farm?token=" + a.token), 401);
        var leave = await Send("POST", "/api/leave", token: a.token);
        Assert.Equal(HttpStatusCode.OK, leave.StatusCode);
        await Error(await Send("GET", "/api/farm", token: a.token), 401);
        Assert.Equal(HttpStatusCode.OK, (await Send("GET", "/api/farm", token: b.token)).StatusCode);
        clock.Advance(PlayerSession.IdleSeconds);
        await Error(await Send("POST", "/api/move", "{\"x\":0,\"z\":1}", b.token), 401);
        await Error(await Send("POST", "/api/action", "{}", b.token), 401);
    }

    [Theory]
    [InlineData("{broken")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"name\":17}")]
    [InlineData("{\"name\":\"\"}")]
    [InlineData("{\"name\":\"12345678901234567\"}")]
    [InlineData("{\"name\":\"A\",\"coins\":999}")]
    [InlineData("{\"Name\":\"A\"}")]
    [InlineData("{\"name\":\"A\",\"name\":\"B\"}")]
    public async Task Malformed_join_and_forged_fields_return_JSON_400(string body)
    {
        await Error(await Send("POST", "/api/join", body), 400);
    }

    [Fact]
    public async Task Capacity_returns_JSON_conflict_and_reclaims_expired_slots()
    {
        for (var i = 0; i < 4; i++) await Join("Player" + i);
        await Error(await Send("POST", "/api/join", "{\"name\":\"Fifth\"}"), 409);
        clock.Advance(PlayerSession.IdleSeconds);
        var joined = await Join("New");
        Assert.Single(joined.farm.players);
    }

    [Theory]
    [InlineData("{\"x\":1e100,\"z\":0}")]
    [InlineData("{\"x\":\"NaN\",\"z\":0}")]
    [InlineData("{\"x\":1,\"z\":0,\"time\":999}")]
    [InlineData("{\"x\":1}")]
    public async Task Malformed_movement_cannot_supply_time_or_nonfinite_axes(string body)
    {
        var join = await Join();
        await Error(await Send("POST", "/api/move", body, join.token), 400);
        var response = await Send("GET", "/api/farm", token: join.token);
        var farm = (await response.Content.ReadFromJsonAsync<FarmSnapshot>(Json))!;
        Assert.Equal(0, farm.players[0].x);
        Assert.Equal(-8, farm.players[0].z);
    }

    [Fact]
    public async Task HTTP_crop_loop_deduplicates_across_requests_and_saves_market_money()
    {
        var join = await Join();
        for (var i = 0; i < 9; i++)
        {
            clock.Advance(0.25);
            Assert.Equal(HttpStatusCode.OK, (await Send("POST", "/api/move", "{\"x\":0,\"z\":1}", join.token)).StatusCode);
        }
        var id = Guid.NewGuid().ToString();
        Assert.True((await Act(join.token, "plant", id)).ok);
        Assert.True((await Act(join.token, "water")).ok);
        clock.Advance(1);
        Assert.True((await Act(join.token, "harvest")).ok);
        var retry = await Act(join.token, "plant", id);
        Assert.Equal("empty", retry.farm.plots[1].stage);
        Assert.Equal(5, retry.farm.seeds);
        Assert.Equal(1, retry.farm.harvest);
        // Move near market (6, -3), using only authoritative direction axes.
        for (var i = 0; i < 7; i++)
        {
            clock.Advance(0.25);
            Assert.Equal(HttpStatusCode.OK, (await Send("POST", "/api/move", "{\"x\":1,\"z\":0}", join.token)).StatusCode);
        }
        var sellId = Guid.NewGuid().ToString();
        var sold = await Act(join.token, "sell", sellId);
        Assert.True(sold.ok);
        // Flat price per crate plus a tenth of what the soil gave: the bed was worked once.
        var paid = 30 + FarmRules.HarvestPrice + FarmRules.StartingRichness / FarmRules.QualityBonusDivisor;
        Assert.Equal(paid, sold.farm.coins);
        Assert.Equal(paid, (await Act(join.token, "sell", sellId)).farm.coins);
        using var file = JsonDocument.Parse(File.ReadAllText(temp.SavePath));
        Assert.Equal(paid, file.RootElement.GetProperty("coins").GetInt32());
    }

    [Fact]
    public async Task HTTP_build_plot_binds_placement_coordinates_and_returns_expanded_farm()
    {
        var join = await Join();
        for (var step = 0; step < 100; step++)
        {
            var farm = (await (await Send("GET", "/api/farm", token: join.token))
                .Content.ReadFromJsonAsync<FarmSnapshot>(Json))!;
            var player = farm.players.Single();
            var dx = 6 - player.x; var dz = 3 - player.z;
            var distance = Math.Sqrt(dx * dx + dz * dz);
            if (distance < .05) break;
            clock.Advance(.25);
            var move = await Send("POST", "/api/move", JsonSerializer.Serialize(new MoveRequest
            {
                x = (float)(dx / distance), z = (float)(dz / distance)
            }, Json), join.token);
            Assert.Equal(HttpStatusCode.OK, move.StatusCode);
        }
        var response = await Send("POST", "/api/action", JsonSerializer.Serialize(new FarmAction
        {
            commandId = Guid.NewGuid().ToString(), action = "buildPlot", plotX = 6, plotZ = 3
        }, Json), join.token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var reply = (await response.Content.ReadFromJsonAsync<ActionReply>(Json))!;
        Assert.True(reply.ok, reply.message);
        Assert.Contains(reply.farm.plots, plot => plot.id == 6 && plot.x == 6 && plot.z == 3);
        Assert.Equal(18, reply.farm.coins);
    }

    [Fact]
    public async Task Rule_failures_have_current_farm_and_invalid_actions_have_ErrorReply()
    {
        var join = await Join();
        var denied = await Act(join.token, "plant");
        Assert.False(denied.ok);
        Assert.False(string.IsNullOrWhiteSpace(denied.message));
        Assert.Equal(6, denied.farm.seeds);
        await Error(await Send("POST", "/api/action", "{\"commandId\":\"\",\"action\":\"plant\",\"plotId\":1}", join.token), 400);
        var invalid = JsonSerializer.Serialize(new FarmAction { commandId = Guid.NewGuid().ToString(), action = "cheat", plotId = 1 }, Json);
        await Error(await Send("POST", "/api/action", invalid, join.token), 400);
    }

    // JsonElement.TryGetInt32 throws instead of answering false when the value is not a number,
    // so a typed mistake in plotId must still be a JSON 400 rather than the last-resort 500.
    [Theory]
    [InlineData("\"one\"")]
    [InlineData("true")]
    [InlineData("1.5")]
    [InlineData("[]")]
    [InlineData("{}")]
    public async Task Non_numeric_plotId_is_a_json_400(string plotId)
    {
        var join = await Join();
        var body = "{\"commandId\":\"994c3c28-c2cc-4b9a-adc3-aed83d42806c\",\"action\":\"plant\",\"plotId\":" +
                   plotId + "}";
        await Error(await Send("POST", "/api/action", body, join.token), 400);
        Assert.Equal(6, (await Snapshot(join.token)).seeds);
    }

    // Named coverage for every typed field the action binder reads. JsonElement.TryGetInt32 and
    // TryGetDouble throw on a wrong ValueKind, so each of these used to be a candidate for the
    // exception handler's 500; they must all be a clean JSON 400.
    [Theory]
    [InlineData("plotId", "\"one\"")]
    [InlineData("plotId", "1.5")]
    [InlineData("plotId", "true")]
    [InlineData("plotX", "false")]
    [InlineData("plotZ", "\"far\"")]
    [InlineData("nodeId", "\"tree\"")]
    [InlineData("enemyId", "[]")]
    [InlineData("amount", "\"three\"")]
    [InlineData("wantAmount", "true")]
    [InlineData("precision", "\"high\"")]
    [InlineData("item", "7")]
    [InlineData("recipe", "{}")]
    [InlineData("target", "[]")]
    [InlineData("vehicle", "true")]
    [InlineData("questId", "3")]
    [InlineData("interiorId", "false")]
    [InlineData("containerId", "1.5")]
    [InlineData("wantItem", "0")]
    [InlineData("emote", "[]")]
    public async Task Action_fields_of_the_wrong_json_type_are_a_json_400(string field, string literal)
    {
        var join = await Join();
        var body = "{\"commandId\":\"994c3c28-c2cc-4b9a-adc3-aed83d42806c\",\"action\":\"plant\"" +
                   (field == "plotId" ? string.Empty : ",\"plotId\":1") +
                   ",\"" + field + "\":" + literal + "}";
        await Error(await Send("POST", "/api/action", body, join.token), 400);
    }

    [Theory]
    [InlineData("plotId", "1e999")]
    [InlineData("plotX", "1e999")]
    [InlineData("precision", "1e999")]
    [InlineData("amount", "1e999")]
    [InlineData("nodeId", "-1e999")]
    public async Task Out_of_range_numbers_are_a_json_400(string field, string literal)
    {
        var join = await Join();
        var body = "{\"commandId\":\"994c3c28-c2cc-4b9a-adc3-aed83d42806c\",\"action\":\"plant\",\"plotId\":1" +
                   ",\"" + field + "\":" + literal + "}";
        await Error(await Send("POST", "/api/action", body, join.token), 400);
    }

    [Fact]
    public async Task Join_contentHash_of_the_wrong_type_is_a_json_400()
    {
        await Error(await Send("POST", "/api/join", "{\"name\":\"A\",\"contentHash\":7}"), 400);
        await Error(await Send("POST", "/api/join", "{\"name\":\"A\",\"contentHash\":[\"x\"]}"), 400);
    }

    [Fact]
    public async Task Null_optional_action_fields_mean_absent_not_an_error()
    {
        var join = await Join();
        var body = "{\"commandId\":\"994c3c28-c2cc-4b9a-adc3-aed83d42806c\",\"action\":\"plant\"," +
                   "\"plotId\":null,\"plotX\":null,\"item\":null,\"precision\":null,\"amount\":null}";
        var response = await Send("POST", "/api/action", body, join.token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var reply = (await response.Content.ReadFromJsonAsync<ActionReply>(Json))!;
        // The envelope is valid; the farmer is simply nowhere near a bed.
        Assert.False(reply.ok);
        Assert.False(string.IsNullOrWhiteSpace(reply.message));
    }

    [Fact]
    public async Task Invalid_utf8_and_deeply_nested_bodies_are_a_json_400()
    {
        var invalidUtf8 = Encoding.UTF8.GetBytes("{\"name\":\"A\"}").Concat(new byte[] { 0xFF }).ToArray();
        var nested = Encoding.ASCII.GetBytes(new string('[', 200) + new string(']', 200));
        foreach (var bytes in new[] { invalidUtf8, nested })
        {
            using var content = new ByteArrayContent(bytes);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/join") { Content = content };
            using var response = await client.SendAsync(request);
            Assert.Equal(400, (int)response.StatusCode);
            Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
            var error = await response.Content.ReadFromJsonAsync<ErrorReply>(Json);
            Assert.False(string.IsNullOrWhiteSpace(error?.message));
        }
    }

    private async Task<FarmSnapshot> Snapshot(string token) =>
        (await (await Send("GET", "/api/farm", token: token)).Content.ReadFromJsonAsync<FarmSnapshot>(Json))!;

    [Fact]
    public async Task Bodies_over_4KB_are_rejected_even_when_chunked_and_boundary_size_is_accepted()
    {
        const string prefix = "{\"name\":\"A\"}";
        var exact = prefix.PadRight(4096);
        Assert.Equal(HttpStatusCode.OK, (await Send("POST", "/api/join", exact)).StatusCode);
        await Error(await Send("POST", "/api/join", exact + " "), 413);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/join")
        {
            Content = new ChunkedJsonContent(Encoding.UTF8.GetBytes(exact + " "))
        };
        await Error(await client.SendAsync(request), 413);
    }

    [Fact]
    public async Task Missing_routes_wrong_methods_and_content_types_use_ErrorReply()
    {
        await Error(await Send("GET", "/missing"), 404);
        await Error(await Send("GET", "/api/join"), 405);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/join") { Content = new StringContent("{\"name\":\"A\"}") };
        await Error(await client.SendAsync(request), 415);
    }

    [Fact]
    public async Task Interior_and_container_fields_survive_the_http_binder()
    {
        var join = await Join("Iris");
        // Walk to the cottage door with authoritative direction axes.
        for (var step = 0; step < 60; step++)
        {
            var snapshot = (await (await Send("GET", "/api/farm", token: join.token))
                .Content.ReadFromJsonAsync<FarmSnapshot>(Json))!;
            var player = snapshot.players.Single();
            double dx = -7 - player.x, dz = 3 - player.z;
            var distance = Math.Sqrt(dx * dx + dz * dz);
            if (distance < 0.05) break;
            clock.Advance(0.25);
            Assert.Equal(HttpStatusCode.OK, (await Send("POST", "/api/move",
                JsonSerializer.Serialize(new MoveRequest { x = (float)(dx / distance), z = (float)(dz / distance) }, Json),
                join.token)).StatusCode);
        }
        var entered = await Send("POST", "/api/action", JsonSerializer.Serialize(new FarmAction
        {
            commandId = Guid.NewGuid().ToString(), action = "enter", interiorId = "cottage"
        }, Json), join.token);
        Assert.Equal(HttpStatusCode.OK, entered.StatusCode);
        var enterReply = (await entered.Content.ReadFromJsonAsync<ActionReply>(Json))!;
        Assert.True(enterReply.ok, enterReply.message);
        var inside = enterReply.farm.players.Single();
        Assert.Equal("cottage", inside.interiorId);
        Assert.Contains(enterReply.farm.interiors, room => room.id == "cottage" && room.open);
        Assert.Contains(enterReply.farm.containers, box => box.id == "chest:cottage");

        for (var step = 0; step < 12; step++)
        {
            clock.Advance(0.25);
            await Send("POST", "/api/move", "{\"x\":1,\"z\":0}", join.token);
        }
        var stored = await Send("POST", "/api/action", JsonSerializer.Serialize(new FarmAction
        {
            commandId = Guid.NewGuid().ToString(), action = "store",
            containerId = "chest:cottage", item = "fiber", amount = 1
        }, Json), join.token);
        Assert.Equal(HttpStatusCode.OK, stored.StatusCode);
        var storeReply = (await stored.Content.ReadFromJsonAsync<ActionReply>(Json))!;
        Assert.True(storeReply.ok, storeReply.message);
        Assert.Equal(1, storeReply.farm.containers.Single(box => box.id == "chest:cottage")
            .items.Single(slot => slot.item == "fiber").count);
    }

    private async Task<JoinReply> Join(string name = "Farmer")
    {
        var response = await Send("POST", "/api/join", JsonSerializer.Serialize(new JoinRequest { name = name }, Json));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var reply = (await response.Content.ReadFromJsonAsync<JoinReply>(Json))!;
        Assert.NotNull(reply.farm);
        Assert.False(string.IsNullOrEmpty(reply.token));
        return reply;
    }
    private async Task<ActionReply> Act(string token, string action, string? id = null)
    {
        var response = await Send("POST", "/api/action", JsonSerializer.Serialize(new FarmAction
        {
            commandId = id ?? Guid.NewGuid().ToString(), action = action, plotId = 1
        }, Json), token);
        Assert.True(response.StatusCode == HttpStatusCode.OK,
            "Action " + action + " failed: " + await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<ActionReply>(Json))!;
    }
    private async Task<HttpResponseMessage> Send(string method, string path, string? body = null, string? token = null)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (body is not null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        if (token is not null) request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        return await client.SendAsync(request);
    }
    private static async Task Error(HttpResponseMessage response, int status)
    {
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var error = await response.Content.ReadFromJsonAsync<ErrorReply>(Json);
        Assert.NotNull(error);
        Assert.False(string.IsNullOrWhiteSpace(error.message));
    }

    private sealed class ChunkedJsonContent(byte[] bytes) : HttpContent
    {
        protected override bool TryComputeLength(out long length) { length = 0; return false; }
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(bytes).AsTask();
    }
}
