using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// /api/stream pushes the same snapshot GET /api/farm returns, so a client can drop polling.
public sealed class StreamTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
    private readonly TempSave temp = new();
    private WebApplication app = null!;
    private HttpClient client = null!;
    private Uri baseUri = null!;

    public async Task InitializeAsync()
    {
        app = AppHost.Build(["--urls", "http://127.0.0.1:0", "--Farm:SavePath", temp.SavePath,
            "--Farm:StreamHz", "20", "--Logging:LogLevel:Default", "None"], TimeProvider.System);
        await app.StartAsync();
        baseUri = new Uri(Assert.Single(app.Urls));
        client = new HttpClient { BaseAddress = baseUri, Timeout = TimeSpan.FromSeconds(10) };
    }

    public async Task DisposeAsync()
    {
        client?.Dispose();
        if (app is not null) { await app.StopAsync(); await app.DisposeAsync(); }
        temp.Dispose();
    }

    private async Task<JoinReply> Join(string name)
    {
        var response = await client.PostAsync("/api/join", new StringContent(
            JsonSerializer.Serialize(new JoinRequest { name = name }, Json), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JoinReply>(Json))!;
    }

    private async Task<ClientWebSocket> Open(string token)
    {
        var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader("Authorization", "Bearer " + token);
        var uri = new UriBuilder(baseUri) { Scheme = "ws", Path = "/api/stream" }.Uri;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await socket.ConnectAsync(uri, timeout.Token);
        return socket;
    }

    private static async Task<FarmSnapshot> Receive(ClientWebSocket socket)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var message = new MemoryStream();
        var buffer = new byte[16 * 1024];
        WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(buffer, timeout.Token);
            Assert.Equal(WebSocketMessageType.Text, result.MessageType);
            message.Write(buffer, 0, result.Count);
        } while (!result.EndOfMessage);
        return JsonSerializer.Deserialize<FarmSnapshot>(message.ToArray(), Json)!;
    }

    [Fact]
    public async Task A_joined_player_receives_a_stream_of_their_own_snapshots()
    {
        var join = await Join("Iris");
        using var socket = await Open(join.token);

        var first = await Receive(socket);
        var second = await Receive(socket);
        var third = await Receive(socket);

        Assert.Contains(first.players, player => player.name == "Iris");
        Assert.True(third.serverUnixMs >= second.serverUnixMs && second.serverUnixMs >= first.serverUnixMs,
            "frames must arrive in time order.");
        Assert.True(third.serverUnixMs > first.serverUnixMs, "the stream must keep sending fresh snapshots.");
        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", CancellationToken.None);
    }

    [Fact]
    public async Task A_stream_shows_a_move_made_over_http()
    {
        var join = await Join("Iris");
        using var socket = await Open(join.token);
        var before = (await Receive(socket)).players.Single(p => p.name == "Iris");

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/move")
        {
            Content = new StringContent(JsonSerializer.Serialize(new MoveRequest { x = 1, z = 0 }, Json),
                Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", join.token);
        await Task.Delay(150);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request)).StatusCode);

        PlayerSnapshot after = before;
        for (var frame = 0; frame < 20 && after.x == before.x; frame++)
            after = (await Receive(socket)).players.Single(p => p.name == "Iris");
        Assert.NotEqual(before.x, after.x);
    }

    [Fact]
    public async Task An_unknown_token_is_refused_before_the_upgrade()
    {
        var error = await Assert.ThrowsAnyAsync<WebSocketException>(() => Open(new string('a', 64)));
        Assert.Contains("401", error.Message);
    }

    [Fact]
    public async Task A_plain_get_is_told_to_open_a_websocket()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/stream")).StatusCode);
    }
}
