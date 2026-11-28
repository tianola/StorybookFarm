using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// /diagnostics is how a run proves its own cost: request p95, snapshot build ms and bytes, save ms,
// and the 429/503 counters. The numbers must come from traffic this server actually served.
public sealed class DiagnosticsTests : IAsyncLifetime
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
        client = new HttpClient { BaseAddress = new Uri(Assert.Single(app.Urls)), Timeout = TimeSpan.FromSeconds(20) };
    }

    public async Task DisposeAsync()
    {
        client?.Dispose();
        if (app is not null) { await app.StopAsync(); await app.DisposeAsync(); }
        temp.Dispose();
    }

    [Fact]
    public void Percentiles_use_the_measured_samples_and_the_ring_stays_bounded()
    {
        var diagnostics = new ServerDiagnostics();
        for (var i = 1; i <= 100; i++) diagnostics.ObserveRequest(i, 200);
        var summary = diagnostics.Summary();
        Assert.Equal(100, summary.requests);
        Assert.Equal(100, summary.latency.samples);
        Assert.Equal(50, summary.latency.p50Ms);
        Assert.Equal(95, summary.latency.p95Ms);
        Assert.Equal(100, summary.latency.maxMs);
        Assert.Equal(100, summary.latency.lastMs);

        // 2000 samples into a 1024-sample ring: the totals keep growing, the latency window does
        // not, so the percentiles describe the recent run instead of the whole process.
        for (var i = 101; i <= 2000; i++) diagnostics.ObserveRequest(i, i == 2000 ? 429 : 200);
        summary = diagnostics.Summary();
        Assert.Equal(2000, summary.requests);
        Assert.Equal(1024, summary.latency.samples);
        Assert.Equal(2000, summary.latency.maxMs);
        Assert.Equal(1999, summary.status[200]);
        Assert.Equal(1, summary.status[429]);
    }

    [Fact]
    public void Snapshot_and_save_report_their_own_tails_not_only_p95()
    {
        // A p95 alone hides the difference between "every snapshot costs 1 ms" and "one poll in a
        // hundred costs 40 ms". The profile run needs the tail of the work it is actually
        // measuring, so both internal timers get the same percentile shape as request latency.
        var diagnostics = new ServerDiagnostics();
        for (var i = 1; i <= 100; i++)
        {
            diagnostics.ObserveSnapshot(i);
            diagnostics.ObserveSave(i);
        }

        var summary = diagnostics.Summary();
        Assert.Equal(50, summary.snapshot.p50Ms);
        Assert.Equal(95, summary.snapshot.p95Ms);
        Assert.Equal(99, summary.snapshot.p99Ms);
        Assert.Equal(100, summary.snapshot.maxMs);
        Assert.Equal(50, summary.save.p50Ms);
        Assert.Equal(95, summary.save.p95Ms);
        Assert.Equal(99, summary.save.p99Ms);
        Assert.Equal(100, summary.save.maxMs);
    }

    [Fact]
    public async Task Diagnostics_report_latency_snapshot_save_and_throttle_from_real_traffic()
    {
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        var join = await client.PostAsJsonAsync("/api/join", new JoinRequest { name = "Iris" }, Json);
        var reply = await join.Content.ReadFromJsonAsync<JoinReply>(Json);
        Assert.NotNull(reply);
        client.DefaultRequestHeaders.Authorization = new("Bearer", reply!.token);
        for (var poll = 0; poll < 5; poll++)
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/farm")).StatusCode);
        var action = await client.PostAsJsonAsync("/api/action",
            new FarmAction { commandId = Guid.NewGuid().ToString(), action = "plant", plotId = 1 }, Json);
        Assert.Equal(HttpStatusCode.OK, action.StatusCode);

        // Flood one caller so the 429 counter has something real to report, then let the bucket
        // refill before asking for the summary itself.
        client.DefaultRequestHeaders.Authorization = null;
        var throttled = 0;
        for (var flood = 0; flood < 80; flood++)
            if ((await client.GetAsync("/health")).StatusCode == HttpStatusCode.TooManyRequests) throttled++;
        Assert.True(throttled > 0, "the burst must be throttled at least once");
        clock.Advance(30);

        using var document = JsonDocument.Parse(await client.GetStringAsync("/diagnostics"));
        var root = document.RootElement;
        Assert.True(root.GetProperty("uptimeSeconds").GetDouble() > 0);
        Assert.True(root.GetProperty("requests").GetInt64() >= 10);
        Assert.True(root.GetProperty("requestsPerSecond").GetDouble() > 0);

        var latency = root.GetProperty("latency");
        Assert.True(latency.GetProperty("samples").GetInt32() > 0);
        Assert.True(latency.GetProperty("p50Ms").GetDouble() >= 0);
        Assert.True(latency.GetProperty("p95Ms").GetDouble() >= latency.GetProperty("p50Ms").GetDouble());
        Assert.True(latency.GetProperty("maxMs").GetDouble() >= latency.GetProperty("p95Ms").GetDouble());
        Assert.True(latency.GetProperty("lastMs").GetDouble() >= 0);

        // Every poll pays the snapshot build; the payload size must be the real reply size.
        var snapshot = root.GetProperty("snapshot");
        Assert.True(snapshot.GetProperty("total").GetInt64() >= 6);
        Assert.True(snapshot.GetProperty("samples").GetInt32() > 0);
        Assert.True(snapshot.GetProperty("p95Ms").GetDouble() >= 0);
        Assert.True(snapshot.GetProperty("lastBytes").GetInt32() > 1000);
        Assert.True(snapshot.GetProperty("maxBytes").GetInt32() >= snapshot.GetProperty("lastBytes").GetInt32());

        // The plant is a persist-before-publish write through the real file store.
        var save = root.GetProperty("save");
        Assert.True(save.GetProperty("total").GetInt64() > 0);
        Assert.True(save.GetProperty("p95Ms").GetDouble() >= 0);
        Assert.True(save.GetProperty("maxMs").GetDouble() >= save.GetProperty("p95Ms").GetDouble());

        var status = root.GetProperty("status");
        Assert.True(status.GetProperty("200").GetInt32() >= 6);
        Assert.True(status.GetProperty("429").GetInt32() >= throttled);
    }

    [Fact]
    public async Task A_refused_save_is_counted_as_503()
    {
        var failing = new MemoryStore();
        var refused = AppHost.Build(["--urls", "http://127.0.0.1:0", "--Farm:GrowSeconds", "1",
            "--Logging:LogLevel:Default", "None"], clock, failing);
        try
        {
            await refused.StartAsync();
            using var http = new HttpClient
            {
                BaseAddress = new Uri(Assert.Single(refused.Urls)), Timeout = TimeSpan.FromSeconds(10)
            };
            var join = await http.PostAsJsonAsync("/api/join", new JoinRequest { name = "Iris" }, Json);
            var reply = await join.Content.ReadFromJsonAsync<JoinReply>(Json);
            Assert.NotNull(reply);
            http.DefaultRequestHeaders.Authorization = new("Bearer", reply!.token);
            failing.FailWrites = true;
            // An emote is a real world action that persists from the spawn point, so the failing
            // write reaches the 503 path instead of a rule denial.
            var action = await http.PostAsJsonAsync("/api/action",
                new FarmAction { commandId = Guid.NewGuid().ToString(), action = "emote", emote = "wave" }, Json);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, action.StatusCode);

            // Save milliseconds are measured by the file store, which this test does not use; the
            // status is what the endpoint must count here, so the 503 is visible to a load run.
            var body = await http.GetStringAsync("/diagnostics");
            using var document = JsonDocument.Parse(body);
            var counted = document.RootElement.GetProperty("status");
            Assert.True(counted.TryGetProperty("503", out var refused503) && refused503.GetInt32() >= 1,
                "503 must be counted: " + body);
        }
        finally
        {
            await refused.StopAsync();
            await refused.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_configured_token_keeps_the_counters_private()
    {
        using var temp = new TempSave();
        var tokenised = AppHost.Build(["--urls", "http://127.0.0.1:0", "--Farm:SavePath", temp.SavePath,
            "--Farm:DiagnosticsToken", "s3cret-diagnostics", "--Logging:LogLevel:Default", "None"], clock);
        try
        {
            await tokenised.StartAsync();
            using var http = new HttpClient
            {
                BaseAddress = new Uri(Assert.Single(tokenised.Urls)), Timeout = TimeSpan.FromSeconds(10)
            };
            Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/diagnostics")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await http.SendAsync(new HttpRequestMessage(HttpMethod.Get, "/diagnostics")
                {
                    Headers = { Authorization = new("Bearer", "wrong") }
                })).StatusCode);
            var allowed = new HttpRequestMessage(HttpMethod.Get, "/diagnostics");
            allowed.Headers.Authorization = new("Bearer", "s3cret-diagnostics");
            Assert.Equal(HttpStatusCode.OK, (await http.SendAsync(allowed)).StatusCode);
        }
        finally
        {
            await tokenised.StopAsync();
            await tokenised.DisposeAsync();
        }
    }

    [Fact]
    public async Task Diagnostics_reject_non_GET_without_counting_themselves()
    {
        var before = await client.GetStringAsync("/diagnostics");
        var rejected = await client.PostAsync("/diagnostics", null);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, rejected.StatusCode);
        using var document = JsonDocument.Parse(await client.GetStringAsync("/diagnostics"));
        // Two reads and one 405: none of them may appear in the numbers they report.
        var total = document.RootElement.GetProperty("requests").GetInt64();
        var original = JsonDocument.Parse(before).RootElement.GetProperty("requests").GetInt64();
        Assert.Equal(original, total);
        Assert.False(document.RootElement.GetProperty("status").TryGetProperty("405", out _));
    }
}
