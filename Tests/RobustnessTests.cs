using System.Diagnostics;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

public sealed class RobustnessTests
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };

    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public async Task An_unexpected_fault_returns_a_JSON_500_without_leaking_details(string environment)
    {
        using var temp = new TempSave();
        var clock = new FakeClock();
        var app = AppHost.Build(
        [
            "--urls", "http://127.0.0.1:0", "--environment", environment,
            "--Farm:SavePath", temp.SavePath, "--Farm:GrowSeconds", "1",
            "--Logging:LogLevel:Default", "None"
        ], clock, new ThrowingStore("internal detail that must not escape"));
        await app.StartAsync();
        try
        {
            using var client = new HttpClient
            {
                BaseAddress = new Uri(Assert.Single(app.Urls)), Timeout = TimeSpan.FromSeconds(10)
            };
            using var join = await client.PostAsync("/api/join",
                new StringContent("{\"name\":\"Fault\"}", Encoding.UTF8, "application/json"));
            Assert.Equal(200, (int)join.StatusCode);
            var joined = (await join.Content.ReadFromJsonAsync<JoinReply>(Json))!;

            // A rule-valid action is required for the store to be reached at all, so the farmer
            // walks to plot 1 exactly as a client would before sending the failing command.
            await WalkAsync(client, clock, joined.token, 0, 0);

            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/action")
            {
                Content = new StringContent(JsonSerializer.Serialize(new FarmAction
                {
                    commandId = Guid.NewGuid().ToString(), action = "plant", plotId = 1
                }, Json), Encoding.UTF8, "application/json")
            };
            request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + joined.token);
            using var response = await client.SendAsync(request);

            Assert.Equal(500, (int)response.StatusCode);
            Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
            var text = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain("internal detail that must not escape", text);
            Assert.DoesNotContain("InvalidOperationException", text);
            var error = JsonSerializer.Deserialize<ErrorReply>(text, Json);
            Assert.False(string.IsNullOrWhiteSpace(error?.message));
        }
        finally
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_stalled_request_body_is_answered_with_408_instead_of_holding_the_handler()
    {
        using var temp = new TempSave();
        var app = AppHost.Build(
        [
            "--urls", "http://127.0.0.1:0", "--Farm:SavePath", temp.SavePath,
            "--Farm:BodyReadSeconds", "0.5", "--Logging:LogLevel:Default", "None"
        ], new FakeClock());
        await app.StartAsync();
        try
        {
            var address = new Uri(Assert.Single(app.Urls));
            using var socket = new TcpClient();
            await socket.ConnectAsync(address.Host, address.Port);
            var stream = socket.GetStream();
            // A complete header block with a declared body that never arrives past the first brace.
            var head = $"POST /api/join HTTP/1.1\r\nHost: {address.Authority}\r\n" +
                       "Content-Type: application/json\r\nContent-Length: 4096\r\nConnection: close\r\n\r\n{";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(head));

            var started = Stopwatch.StartNew();
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var reply = await ReadToEndAsync(stream, limit.Token);
            started.Stop();

            Assert.Contains(" 408 ", reply.Split("\r\n")[0]);
            Assert.Contains("application/json", reply);
            Assert.True(started.Elapsed < TimeSpan.FromSeconds(6),
                $"The 408 took {started.Elapsed}; the handler waited for a body that never arrived.");
        }
        finally
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }

    private static async Task WalkAsync(HttpClient client, FakeClock clock, string token, float x, float z)
    {
        for (var step = 0; step < 120; step++)
        {
            using var farmRequest = new HttpRequestMessage(HttpMethod.Get, "/api/farm");
            farmRequest.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
            using var farmReply = await client.SendAsync(farmRequest);
            Assert.Equal(200, (int)farmReply.StatusCode);
            var farm = (await farmReply.Content.ReadFromJsonAsync<FarmSnapshot>(Json))!;
            var player = Assert.Single(farm.players);
            double dx = x - player.x, dz = z - player.z;
            var distance = Math.Sqrt(dx * dx + dz * dz);
            if (distance < 0.001) return;
            clock.Advance(Math.Min(0.25, distance / 3.5));
            using var move = new HttpRequestMessage(HttpMethod.Post, "/api/move")
            {
                Content = new StringContent(JsonSerializer.Serialize(new MoveRequest
                {
                    x = (float)(dx / distance), z = (float)(dz / distance)
                }, Json), Encoding.UTF8, "application/json")
            };
            move.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
            using var moved = await client.SendAsync(move);
            Assert.Equal(200, (int)moved.StatusCode);
        }
        Assert.Fail("Server movement failed to reach the test destination.");
    }

    private static async Task<string> ReadToEndAsync(NetworkStream stream, CancellationToken token)
    {
        var buffer = new byte[1024];
        using var received = new MemoryStream();
        while (true)
        {
            var read = await stream.ReadAsync(buffer, token);
            if (read == 0) break;
            received.Write(buffer, 0, read);
        }
        return Encoding.UTF8.GetString(received.ToArray());
    }

    private sealed class ThrowingStore(string detail) : IFarmStore
    {
        public FarmData? Load() => null;
        public void Save(FarmData data) => throw new InvalidOperationException(detail);
    }
}
