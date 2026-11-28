using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// M6 throttle: the token bucket bounds a single runaway session without punishing its neighbours,
// and unauthenticated traffic has its own budget. The clock is frozen, so a burst is exactly a
// burst and the tests are not racing a refill.
public sealed class RateLimitTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
    private readonly TempSave temp = new();
    private readonly FakeClock clock = new();
    private WebApplication app = null!;
    private HttpClient client = null!;

    [Fact]
    public void Wall_clock_adjustments_do_not_change_token_bucket_refill()
    {
        var limiter = new RequestLimiter(clock, requestsPerSecond: 1, burst: 1);
        Assert.True(limiter.Allow("player", out _));
        Assert.False(limiter.Allow("player", out var retryAfter));
        Assert.Equal(1, retryAfter, precision: 3);

        // NTP or a manual system clock correction must not grant free requests or lock out a
        // player. Refill follows the monotonic timestamp used by the rest of the server.
        clock.UtcAdjustmentMilliseconds = (long)TimeSpan.FromDays(1).TotalMilliseconds;
        Assert.False(limiter.Allow("player", out retryAfter));
        Assert.Equal(1, retryAfter, precision: 3);
        clock.Advance(.5);
        clock.UtcAdjustmentMilliseconds = -(long)TimeSpan.FromDays(1).TotalMilliseconds;
        Assert.False(limiter.Allow("player", out retryAfter));
        Assert.Equal(.5, retryAfter, precision: 2);
        clock.Advance(.5);
        Assert.True(limiter.Allow("player", out _));
    }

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
    public async Task One_session_floods_gets_429_and_a_neighbour_still_plays()
    {
        var noisy = await Join("Noisy");
        var sent = 0;
        HttpResponseMessage throttled = null!;
        while (sent < 400)
        {
            sent++;
            var response = await Send("/api/farm", noisy.token);
            if (response.StatusCode == HttpStatusCode.TooManyRequests) { throttled = response; break; }
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.NotNull(throttled);
        Assert.InRange(sent, 100, 200);
        Assert.NotNull(throttled.Headers.RetryAfter);
        Assert.Equal("application/json", throttled.Content.Headers.ContentType?.MediaType);
        var error = (await throttled.Content.ReadFromJsonAsync<ErrorReply>(Json))!;
        Assert.False(string.IsNullOrWhiteSpace(error.message));

        // The neighbour's own bucket is untouched, so the flood is the flooder's problem.
        var quiet = await Join("Quiet");
        Assert.Equal(HttpStatusCode.OK, (await Send("/api/farm", quiet.token)).StatusCode);

        // And a bucket refills from the same clock the world uses.
        clock.Advance(2);
        Assert.Equal(HttpStatusCode.OK, (await Send("/api/farm", noisy.token)).StatusCode);
    }

    [Fact]
    public async Task Callers_without_a_session_share_a_smaller_entry_budget()
    {
        var attempts = 0;
        while (attempts < 60)
        {
            attempts++;
            var response = await client.GetAsync("/health");
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                Assert.InRange(attempts, 1, 41);
                Assert.NotNull(response.Headers.RetryAfter);
                return;
            }
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        Assert.Fail("The entry throttle never engaged for unauthenticated traffic.");
    }

    private async Task<JoinReply> Join(string name)
    {
        var response = await client.PostAsJsonAsync("/api/join", new JoinRequest { name = name }, Json);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JoinReply>(Json))!;
    }

    private async Task<HttpResponseMessage> Send(string path, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        return await client.SendAsync(request);
    }
}
