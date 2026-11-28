#nullable enable
using System.Text.Json;
using StorybookFarm.Protocol;

namespace StorybookFarm.Server;

// A clock the replay drives: SetUnixMs() places both wall time and the monotonic timestamp, so a
// command sees exactly the elapsed seconds the live server saw. TimeProvider's default
// GetElapsedTime() divides timestamps by TimestampFrequency, so the two must agree.
public sealed class ReplayClock : TimeProvider
{
    private long unixMs = DateTimeOffset.UnixEpoch.ToUnixTimeMilliseconds();
    private long timestamp;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => timestamp;
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeMilliseconds(unixMs);

    public void SetUnixMs(long value)
    {
        unixMs = value;
        timestamp = (long)(value / 1000.0 * TimestampFrequency);
    }
}

public sealed record ReplayResult(bool Identical, int Steps, string? Divergence, FarmData State);

// Replays a journal into a clean FarmService and checks every step: the world after the replayed
// command must have the same fingerprint the live server recorded. The first disagreement names
// its step, so the minimal repro is the records before it.
public static class JournalReplay
{
    public static ReplayResult Run(CommandJournal journal) =>
        Run(journal.BaseJson, journal.Entries, journal.GrowSeconds);

    public static ReplayResult Run(string baseJson, IReadOnlyList<JournalEntry> entries,
        double growSeconds = FarmRules.DefaultGrowSeconds)
    {
        var data = JsonSerializer.Deserialize<FarmData>(baseJson, JournalJson.Options)
            ?? throw new InvalidOperationException("The journal's base state is not FarmData JSON.");
        var clock = new ReplayClock();
        var store = new MemoryJournalStore(data);
        var service = new FarmService(clock, store, growSeconds, replay: true);
        var tokens = new Dictionary<string, string>(StringComparer.Ordinal);
        var steps = 0;

        ReplayResult Fail(string message) => new(false, steps, message, service.StateSnapshot());

        foreach (var entry in entries)
        {
            clock.SetUnixMs(entry.UnixMs);
            if (entry.Kind == "join")
            {
                // The live join may have been a reconnect for a name this replay already holds;
                // a refused re-join changes no persisted state, so it is not a divergence.
                var replayJoin = service.Join(new JoinRequest { name = entry.Player });
                if (replayJoin.StatusCode == 200 && replayJoin.Value is not null)
                    tokens[entry.Player] = replayJoin.Value.token;
                else if (replayJoin.StatusCode != 409)
                    return Fail($"join '{entry.Player}' answered {replayJoin.StatusCode}: {replayJoin.ErrorMessage}");
            }
            else
            {
                if (!tokens.TryGetValue(entry.Player, out var token))
                {
                    var joined = service.Join(new JoinRequest { name = entry.Player });
                    if (joined.StatusCode != 200 || joined.Value is null)
                        return Fail($"'{entry.Player}' could not be seated: {joined.StatusCode} {joined.ErrorMessage}");
                    tokens[entry.Player] = token = joined.Value.token;
                }
                int status;
                switch (entry.Kind)
                {
                    case "move":
                    {
                        var move = JsonSerializer.Deserialize<MoveRequest>(entry.Payload, JournalJson.Options);
                        if (move is null) return Fail($"step {steps}: unreadable move payload.");
                        status = service.Move(token, move).StatusCode;
                        break;
                    }
                    case "action":
                    {
                        var action = JsonSerializer.Deserialize<FarmAction>(entry.Payload, JournalJson.Options);
                        if (action is null) return Fail($"step {steps}: unreadable action payload.");
                        status = service.Act(token, action).StatusCode;
                        break;
                    }
                    default:
                        return Fail($"step {steps}: unknown command kind '{entry.Kind}'.");
                }
                // A rule refusal is a 200 with ok=false; a malformed envelope answers 400. Only a
                // dead session or a save failure is a replay failure, and neither leaves state.
                if (status is not (200 or 400))
                    return Fail($"step {steps} ({entry.Player} {entry.Kind}) answered {status}");
            }
            var state = service.StateSnapshot();
            var hash = JournalJson.Hash(state);
            if (hash != entry.StateHash)
                return Fail($"step {steps} ({entry.Player} {entry.Kind}) diverged: " +
                            $"hash {Shorter(hash)} != recorded {Shorter(entry.StateHash)}");
            steps++;
        }
        return new ReplayResult(true, steps, null, service.StateSnapshot());
    }

    private static string Shorter(string hash) => hash.Length <= 12 ? hash : hash[..12];

    private sealed class MemoryJournalStore : IFarmStore
    {
        private FarmData data;
        public MemoryJournalStore(FarmData data) => this.data = data;
        public FarmData? Load() => data;
        public void Save(FarmData value) => data = value;
    }
}
