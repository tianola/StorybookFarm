#nullable enable
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using StorybookFarm.Protocol;

namespace StorybookFarm.Server;

public static class AppHost
{
    public const string DefaultUrl = "http://127.0.0.1:5274";
    // A well-behaved client polls at 10 Hz, so these are roughly an order of magnitude above
    // honest traffic and still low enough that a runaway loop is stopped in about two seconds.
    private const double SessionRequestsPerSecond = 60;
    private const double SessionRequestBurst = 150;
    private const double EntryRequestsPerSecond = 10;
    private const double EntryRequestBurst = 40;
    private static readonly string[] EveryMethod =
        { "GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS" };

    public static WebApplication Build(string[] args, TimeProvider? clock = null, IFarmStore? store = null)
    {
        clock ??= TimeProvider.System;
        var builder = WebApplication.CreateBuilder(args);
        // A client polls at 10 Hz, and ASP.NET logs every request at Information: one long
        // playtest used to write hundreds of megabytes of "Request starting" lines. Warnings keep
        // the failures (bind, save, unhandled) and drop the per-request chatter. An explicit
        // --Logging:LogLevel:Default (tests use None) still wins, so this is only the default.
        if (string.IsNullOrWhiteSpace(builder.Configuration["Logging:LogLevel:Default"]))
            builder.Logging.SetMinimumLevel(LogLevel.Warning);
        var urls = ResolveUrls(builder.Configuration);
        GuardAgainstPublicExposure(builder.Configuration, urls);
        var growSeconds = ReadGrowSeconds(builder.Configuration);
        var bodyReadSeconds = ReadBodyReadSeconds(builder.Configuration);
        // Content packs are resolved once, before anything can join: a rejected pack refuses the
        // launch instead of silently running half a world.
        var content = ContentLoader.Load(ReadModsPath(builder.Configuration));
        builder.Services.AddSingleton(content);
        Console.WriteLine("[content] hash=" + content.Hash + " packs=" +
            (content.Packs.Length == 0 ? "none" : string.Join(",", content.Packs)) +
            " items=" + content.Items + " recipes=" + content.Recipes);

        // The container owns the store so an app that is disposed without ever starting still
        // releases the save lock, and a refused startup cannot leave it held by a dead process.
        builder.Services.AddSingleton<ServerDiagnostics>();
        builder.Services.AddSingleton<IFarmStore>(sp => store ??
            new FileFarmStore(ReadSavePath(builder.Configuration), sp.GetRequiredService<ServerDiagnostics>()));
        builder.Services.AddSingleton(clock);
        // The command journal is a development affordance: without Farm:JournalPath nothing is
        // recorded, and with it the last commands are written beside the save (never into it) when
        // the server stops. It records player names and command envelopes, never tokens.
        var journalPath = ReadJournalPath(builder.Configuration);
        var journal = journalPath is null ? null : new CommandJournal();
        builder.Services.AddSingleton(sp => new FarmService(clock, sp.GetRequiredService<IFarmStore>(), growSeconds,
            content.Hash, ReadProbeVehicles(builder.Configuration), sp.GetRequiredService<ServerDiagnostics>(),
            journal));
        var tickHz = ReadTickHz(builder.Configuration);
        if (tickHz > 0)
            builder.Services.AddHostedService(sp => new WorldTicker(sp.GetRequiredService<FarmService>(),
                sp.GetRequiredService<ServerDiagnostics>(), tickHz));

        var app = builder.Build();
        try
        {
            app.Services.GetRequiredService<FarmService>();
        }
        catch
        {
            if (app.Services is IDisposable provider) provider.Dispose();
            throw;
        }

        app.UseExceptionHandler(err =>
        {
            err.Run(async ctx =>
            {
                ctx.Response.StatusCode = 500;
                ctx.Response.ContentType = "application/json";
                await ctx.Response.WriteAsync(JsonSerializer.Serialize(new { message = "Internal server error." }, HttpJson.Replies));
            });
        });

        // M6 throttle: sessions are bucketed individually and unknown callers per address, so a
        // flood is answered with a JSON 429 instead of queueing behind the world lock.
        var sessionLimit = new RequestLimiter(clock, SessionRequestsPerSecond, SessionRequestBurst);
        var entryLimit = new RequestLimiter(clock, EntryRequestsPerSecond, EntryRequestBurst);
        app.Use(async (HttpContext context, Func<Task> next) =>
        {
            var started = Stopwatch.GetTimestamp();
            // The probe does not measure itself: reading /diagnostics must not move the p95 it
            // reports, or a monitoring loop would make the server look faster than it is.
            // A stream is one request that lives for the whole session, so it is not a latency.
            var measured = !context.Request.Path.StartsWithSegments("/diagnostics") &&
                           !context.Request.Path.StartsWithSegments("/api/stream");
            var token = HttpJson.BearerToken(context.Request);
            var limiter = token is null ? entryLimit : sessionLimit;
            var key = token ?? "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "local");
            if (!limiter.Allow(key, out var retryAfter))
            {
                // Retry-After is delta-seconds: an integer, or clients (and HttpClient) drop it.
                var retrySeconds = ((int)Math.Ceiling(retryAfter)).ToString(CultureInfo.InvariantCulture);
                context.Response.Headers.RetryAfter = retrySeconds;
                await HttpJson.WriteErrorAsync(context, 429, "Too many requests. Slow down and try again shortly.");
                Observe(context, started, measured);
                return;
            }
            await next();
            Observe(context, started, measured);
        });

        // Loopback-only, like the server itself: a proxy or tunnel in front of this port must not
        // turn the counters into a public view of the process. A shared machine can additionally
        // set Farm:DiagnosticsToken, which turns the counters into a private endpoint.
        var diagnosticsToken = ReadDiagnosticsToken(builder.Configuration);
        app.MapMethods("/diagnostics", EveryMethod, async (HttpContext context, ServerDiagnostics diagnostics) =>
        {
            if (context.Request.Method != HttpMethod.Get.Method)
            {
                await HttpJson.WriteErrorAsync(context, 405, "Use GET for /diagnostics.");
                return;
            }
            if (context.Connection.RemoteIpAddress is { } address && !IPAddress.IsLoopback(address))
            {
                await HttpJson.WriteErrorAsync(context, 404, "Unknown endpoint.");
                return;
            }
            if (diagnosticsToken is not null &&
                !string.Equals(HttpJson.BearerToken(context.Request), diagnosticsToken, StringComparison.Ordinal))
            {
                await HttpJson.WriteErrorAsync(context, 401, "A diagnostics bearer token is required.");
                return;
            }
            await HttpJson.WriteAsync(context, 200, diagnostics.Summary());
        });

        app.MapMethods("/health", EveryMethod, async (HttpContext context, FarmService service) =>
        {
            if (context.Request.Method != HttpMethod.Get.Method)
            {
                await HttpJson.WriteErrorAsync(context, 405, "Use GET for /health.");
                return;
            }
            context.Response.StatusCode = 200;
            await context.Response.WriteAsync("ok", context.RequestAborted);
        });

        app.MapMethods("/api/content", EveryMethod, async (HttpContext context, ContentManifest content) =>
        {
            if (context.Request.Method != HttpMethod.Get.Method)
            {
                await HttpJson.WriteErrorAsync(context, 405, "Use GET for /api/content.");
                return;
            }
            context.Response.StatusCode = 200;
            await context.Response.WriteAsJsonAsync(new
            {
                hash = content.Hash,
                packs = content.Packs,
                shop = ItemCatalog.ShopCatalog.Stocked(),
                items = ItemCatalog.All.Select(item => new
                {
                    id = item.Id, name = item.Name, category = item.Category,
                    weight = item.Weight, value = item.Value
                }),
                recipes = RecipeCatalog.All.Select(recipe => new
                {
                    id = recipe.Id, name = recipe.Name, output = recipe.Output, count = recipe.OutputCount,
                    station = recipe.Station, difficulty = recipe.Difficulty,
                    // An array of pairs, not an object: the Unity client's JsonUtility cannot read
                    // a dictionary, and the client is not allowed to guess the vocabulary.
                    cost = recipe.Cost.Select(pair => new { item = pair.Key, count = pair.Value })
                })
            }, HttpJson.Replies, context.RequestAborted);
        });

        // The title menu reads the save before anyone joins, so these two need no session. Both
        // are loopback-only like every other route; a new farm is also refused while anyone is
        // connected and archives the old file first (FarmService.StartNewFarm).
        app.MapMethods("/api/save", EveryMethod, async (HttpContext context, FarmService service) =>
        {
            if (context.Request.Method != HttpMethod.Get.Method)
            {
                await HttpJson.WriteErrorAsync(context, 405, "Use GET for /api/save.");
                return;
            }
            await HttpJson.WriteAsync(context, 200, service.Summary());
        });

        app.MapMethods("/api/new-farm", EveryMethod, async (HttpContext context, FarmService service) =>
        {
            if (context.Request.Method != HttpMethod.Post.Method)
            {
                await HttpJson.WriteErrorAsync(context, 405, "Use POST for /api/new-farm.");
                return;
            }
            var (status, message, body) = await HttpJson.ReadNewFarmAsync(context.Request, bodyReadSeconds);
            if (body is null)
            {
                await HttpJson.WriteErrorAsync(context, status, message!);
                return;
            }
            var result = service.StartNewFarm();
            if (result.StatusCode != 200 || result.Value is null)
            {
                await HttpJson.WriteErrorAsync(context, result.StatusCode, result.ErrorMessage ?? "The request failed.");
                return;
            }
            await HttpJson.WriteAsync(context, 200, result.Value);
        });

        app.MapMethods("/api/join", EveryMethod, async (HttpContext context, FarmService service, ServerDiagnostics diagnostics) =>
        {
            if (context.Request.Method != HttpMethod.Post.Method)
            {
                await HttpJson.WriteErrorAsync(context, 405, "Use POST for /api/join.");
                return;
            }
            var (status, message, body) = await HttpJson.ReadJoinAsync(context.Request, bodyReadSeconds);
            if (body is null)
            {
                await HttpJson.WriteErrorAsync(context, status, message!);
                return;
            }
            await ReplyAsync(context, service.Join(body), diagnostics);
        });

        // Push instead of poll: a WebSocket that receives this session's snapshot StreamHz times a
        // second, authenticated with the same bearer header as every other call. Commands still go
        // over POST; the stream only replaces GET /api/farm, which keeps working for old clients.
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(15) });
        var streamPeriod = TimeSpan.FromSeconds(1.0 / ReadStreamHz(builder.Configuration));
        app.Map("/api/stream", async (HttpContext context, FarmService service, ServerDiagnostics diagnostics) =>
        {
            if (!context.WebSockets.IsWebSocketRequest)
            {
                await HttpJson.WriteErrorAsync(context, 400, "Open /api/stream as a WebSocket.");
                return;
            }
            var token = HttpJson.BearerToken(context.Request) ?? string.Empty;
            var first = service.GetFarm(token);
            if (first.StatusCode != 200 || first.Value is null)
            {
                await HttpJson.WriteErrorAsync(context, first.StatusCode, first.ErrorMessage ?? "The request failed.");
                return;
            }
            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            await SnapshotStream.RunAsync(socket, service, diagnostics, token, first.Value, streamPeriod,
                app.Lifetime.ApplicationStopping);
        });

        app.MapMethods("/api/farm", EveryMethod, async (HttpContext context, FarmService service,
            ServerDiagnostics diagnostics) =>
        {
            if (context.Request.Method != HttpMethod.Get.Method)
            {
                await HttpJson.WriteErrorAsync(context, 405, "Use GET for /api/farm.");
                return;
            }
            await ReplyAsync(context, service.GetFarm(HttpJson.BearerToken(context.Request) ?? string.Empty), diagnostics);
        });

        app.MapMethods("/api/move", EveryMethod, async (HttpContext context, FarmService service,
            ServerDiagnostics diagnostics) =>
        {
            if (context.Request.Method != HttpMethod.Post.Method)
            {
                await HttpJson.WriteErrorAsync(context, 405, "Use POST for /api/move.");
                return;
            }
            // A dead session is answered before its body is inspected, so an expired token cannot
            // be probed for validation detail.
            var token = HttpJson.BearerToken(context.Request);
            if (token is null || !service.HasSession(token))
            {
                await HttpJson.WriteErrorAsync(context, 401, "Unknown or expired bearer token. Join again.");
                return;
            }
            var (status, message, body) = await HttpJson.ReadMoveAsync(context.Request, bodyReadSeconds);
            if (body is null)
            {
                await HttpJson.WriteErrorAsync(context, status, message!);
                return;
            }
            await ReplyAsync(context, service.Move(token, body), diagnostics);
        });

        app.MapMethods("/api/action", EveryMethod, async (HttpContext context, FarmService service,
            ServerDiagnostics diagnostics) =>
        {
            if (context.Request.Method != HttpMethod.Post.Method)
            {
                await HttpJson.WriteErrorAsync(context, 405, "Use POST for /api/action.");
                return;
            }
            var token = HttpJson.BearerToken(context.Request);
            if (token is null || !service.HasSession(token))
            {
                await HttpJson.WriteErrorAsync(context, 401, "Unknown or expired bearer token. Join again.");
                return;
            }
            var (status, message, body) = await HttpJson.ReadActionAsync(context.Request, bodyReadSeconds);
            if (body is null)
            {
                await HttpJson.WriteErrorAsync(context, status, message!);
                return;
            }
            await ReplyAsync(context, service.Act(token, body), diagnostics);
        });

        app.MapMethods("/api/leave", EveryMethod, async (HttpContext context, FarmService service) =>
        {
            if (context.Request.Method != HttpMethod.Post.Method)
            {
                await HttpJson.WriteErrorAsync(context, 405, "Use POST for /api/leave.");
                return;
            }
            var result = service.Leave(HttpJson.BearerToken(context.Request) ?? string.Empty);
            if (result.StatusCode != 200)
            {
                await HttpJson.WriteErrorAsync(context, result.StatusCode, result.ErrorMessage!);
                return;
            }
            await HttpJson.WriteAsync(context, 200, new ErrorReply { message = "Left the farm." });
        });

        app.MapFallback(async context =>
            await HttpJson.WriteErrorAsync(context, 404, "Unknown endpoint."));

        if (journal is not null)
            app.Lifetime.ApplicationStopping.Register(() => TryDumpJournal(journal, journalPath!));
        // One line instead of a stream: what the run actually cost, so a playtest can be reviewed
        // without grepping a log that no longer records every poll.
        var diagnostics = app.Services.GetRequiredService<ServerDiagnostics>();
        app.Lifetime.ApplicationStopping.Register(() => PrintSessionSummary(diagnostics));

        return app;
    }

    public static async Task RunAsync(string[] args)
    {
        await using var app = Build(args);
        await app.RunAsync();
    }

    private static async Task ReplyAsync<T>(HttpContext context, ApiResult<T> result,
        ServerDiagnostics diagnostics)
    {
        if (result.StatusCode != 200 || result.Value is null)
        {
            await HttpJson.WriteErrorAsync(context, result.StatusCode, result.ErrorMessage ?? "The request failed.");
            return;
        }
        // Every successful API reply carries a farm snapshot, so its size is the poll's wire cost.
        diagnostics.ObserveSnapshotBytes(await HttpJson.WriteAsync(context, 200, result.Value));
    }

    private static void Observe(HttpContext context, long started, bool measured)
    {
        if (!measured) return;
        context.RequestServices.GetRequiredService<ServerDiagnostics>()
            .ObserveRequest(Stopwatch.GetElapsedTime(started).TotalMilliseconds, context.Response.StatusCode);
    }

    // The command line owns "urls"; an in-memory source only supplies the default so a
    // configured address always wins and app.Configuration stays authoritative.
    private static string ReadModsPath(IConfiguration configuration)
    {
        var configured = configuration["Content:ModsPath"];
        return string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(Directory.GetCurrentDirectory(), "Mods")
            : configured;
    }

    private static string ResolveUrls(ConfigurationManager configuration)
    {
        var configured = configuration["urls"];
        if (string.IsNullOrWhiteSpace(configured))
            configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["urls"] = DefaultUrl });
        return string.IsNullOrWhiteSpace(configured) ? DefaultUrl : configured;
    }

    private static void GuardAgainstPublicExposure(IConfiguration configuration, string urls)
    {
        foreach (var entry in urls.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            EnsureLoopback(entry, nameof(urls));
        foreach (var (key, value) in configuration.AsEnumerable())
        {
            if (value is not null &&
                key.StartsWith("Kestrel:", StringComparison.OrdinalIgnoreCase) &&
                key.EndsWith(":Url", StringComparison.OrdinalIgnoreCase))
                EnsureLoopback(value, key);
        }
    }

    private static void EnsureLoopback(string value, string setting)
    {
        static InvalidOperationException Refuse(string url, string reason) => new(
            $"Refusing to bind '{url}' ({reason}). This development farm server is loopback-only; " +
            "publishing it needs a deliberate deployment decision, not a URL change.");

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)) throw Refuse(value, "it is not an absolute http URL");
        if (uri.Scheme != Uri.UriSchemeHttp) throw Refuse(value, "only plain http is supported");
        if (!string.IsNullOrEmpty(uri.UserInfo)) throw Refuse(value, "credentials in the URL are not supported");
        if (uri.AbsolutePath is not ("" or "/") || uri.Query.Length > 1 || uri.Fragment.Length > 1)
            throw Refuse(value, "a path, query or fragment is not a bind address");
        if (!IPAddress.TryParse(uri.IdnHost, out var address) || !IPAddress.IsLoopback(address))
            throw Refuse(value, $"host '{uri.Host}' is not the 127.0.0.1 loopback address");
    }

    // Farm:TickHz: how often the world steps on its own (default 20). 0 turns the tick off, which
    // brings back the old poll-driven world where beasts move only when a client asks.
    private static int ReadTickHz(IConfiguration configuration)
    {
        var raw = configuration["Farm:TickHz"];
        if (string.IsNullOrWhiteSpace(raw)) return WorldTicker.DefaultHz;
        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var hz) || hz is < 0 or > 60)
            throw new ArgumentOutOfRangeException("Farm:TickHz", raw, "Farm:TickHz must be a whole number from 0 to 60.");
        return hz;
    }

    // Farm:StreamHz: snapshots per second pushed down /api/stream (default 10, 1-30).
    private static int ReadStreamHz(IConfiguration configuration)
    {
        var raw = configuration["Farm:StreamHz"];
        if (string.IsNullOrWhiteSpace(raw)) return SnapshotStream.DefaultHz;
        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var hz) || hz is < 1 or > 30)
            throw new ArgumentOutOfRangeException("Farm:StreamHz", raw, "Farm:StreamHz must be a whole number from 1 to 30.");
        return hz;
    }

    private static double ReadGrowSeconds(IConfiguration configuration)
    {
        var raw = configuration["Farm:GrowSeconds"];
        if (string.IsNullOrWhiteSpace(raw)) return FarmRules.DefaultGrowSeconds;
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) ||
            !double.IsFinite(seconds) || seconds < 0.001)
            throw new ArgumentOutOfRangeException("Farm:GrowSeconds", raw,
                "Farm:GrowSeconds must be a finite positive number of seconds.");
        return seconds;
    }

    // Dev-only affordance for the scripted camera probe: with Farm:ProbeVehicle set to one or more
    // comma-separated vehicles ("bicycle,car"), a session whose name starts with "Probe " is
    // granted the vehicle its phase asks for, so the networked probe can exercise real
    // server-authoritative bicycle and car speed instead of faking it client-side. Off by default;
    // the grant still travels through the normal mount action and server rules.
    private static string[] ReadProbeVehicles(IConfiguration configuration)
    {
        var raw = configuration["Farm:ProbeVehicle"];
        if (string.IsNullOrWhiteSpace(raw)) return Array.Empty<string>();
        var ids = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var id in ids)
            if (GameWorld.Vehicle(id) is null)
                throw new ArgumentOutOfRangeException("Farm:ProbeVehicle", raw,
                    "Farm:ProbeVehicle must name known vehicles, comma-separated.");
        return ids;
    }

    private static double ReadBodyReadSeconds(IConfiguration configuration)
    {
        var raw = configuration["Farm:BodyReadSeconds"];
        if (string.IsNullOrWhiteSpace(raw)) return 5;
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) ||
            !double.IsFinite(seconds) || seconds < 0.001)
            throw new ArgumentOutOfRangeException("Farm:BodyReadSeconds", raw,
                "Farm:BodyReadSeconds must be a finite positive number of seconds.");
        return seconds;
    }

    // Optional path for the command journal. Relative paths resolve against the app directory
    // like the save does, so a dev run keeps its artefacts together.
    private static string? ReadDiagnosticsToken(IConfiguration configuration)
    {
        var raw = configuration["Farm:DiagnosticsToken"];
        if (string.IsNullOrWhiteSpace(raw)) return null;
        if (raw.Length > 256)
            throw new ArgumentOutOfRangeException("Farm:DiagnosticsToken",
                "Farm:DiagnosticsToken must be at most 256 characters.");
        return raw;
    }

    private static string? ReadJournalPath(IConfiguration configuration)
    {
        var raw = configuration["Farm:JournalPath"];
        return string.IsNullOrWhiteSpace(raw) ? null : raw;
    }

    private static void PrintSessionSummary(ServerDiagnostics diagnostics) =>
        Console.WriteLine(SessionSummaryLine(diagnostics.Summary()));

    // One bounded line per run in place of the per-request stream the old log level produced.
    public static string SessionSummaryLine(DiagnosticsSummary summary)
    {
        var statuses = string.Join(",", summary.status.OrderBy(pair => pair.Key)
            .Select(pair => pair.Key + ":" + pair.Value));
        return "[StorybookFarm.Summary] uptime=" +
            summary.uptimeSeconds.ToString("0.0", CultureInfo.InvariantCulture) + "s requests=" + summary.requests +
            " p50=" + summary.latency.p50Ms.ToString("0.###", CultureInfo.InvariantCulture) +
            "ms p95=" + summary.latency.p95Ms.ToString("0.###", CultureInfo.InvariantCulture) +
            "ms snapshotP95=" + summary.snapshot.p95Ms.ToString("0.###", CultureInfo.InvariantCulture) +
            "ms snapshotMaxBytes=" + summary.snapshot.maxBytes +
            " saveP95=" + summary.save.p95Ms.ToString("0.###", CultureInfo.InvariantCulture) +
            "ms status=" + (statuses.Length == 0 ? "none" : statuses);
    }

    private static void TryDumpJournal(CommandJournal journal, string path)
    {
        try
        {
            // The same atomic swap the save uses: a killed run must leave either the previous
            // recorder or the new one, never a half-written journal.
            AtomicFile.WriteAllText(path, journal.Dump());
            Console.WriteLine("[StorybookFarm.Journal] wrote " + journal.Entries.Count + " commands to " + path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Losing the recorder is not worth failing a shutdown for.
            Console.Error.WriteLine("[StorybookFarm.Journal] could not write the journal: " + error.Message);
        }
    }

    private static string ReadSavePath(IConfiguration configuration)
    {
        var raw = configuration["Farm:SavePath"];
        return string.IsNullOrWhiteSpace(raw)
            ? Path.Combine(AppContext.BaseDirectory, "LocalData", "farm.json")
            : raw;
    }
}
