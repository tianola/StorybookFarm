#nullable enable
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StorybookFarm.Protocol;

namespace StorybookFarm.Server;

// One command the valley executed, with the instant it ran and the fingerprint of the world it
// produced. The player is named, never tokenised: a journal is a bug-report artefact, so it must
// not carry a bearer token or a password.
public sealed record JournalEntry(
    long UnixMs, string Player, string Kind, string Payload, long Revision, string StateHash);

// The black box recorder. A sequence-dependent bug (a starvation respawn in the middle of a
// sprint, a trade that duplicated an item) is otherwise retyped by hand from a memory of what
// the player did; with this, the last window of commands replays deterministically and the first
// step that disagrees names itself.
//
// Opt-in by construction: with no journal attached FarmService serializes nothing and the cost
// is a null check. A window is a *segment*: StartSegment() records the world it begins from, and
// when the ring fills a new segment is opened rather than silently dropping the oldest command,
// because a replay that cannot see the command that produced its base state would lie.
public sealed class CommandJournal
{
    // At a 10 Hz poll that is roughly seven minutes of play, and well under a megabyte of
    // records, so a segment is long enough to contain the joins it needs.
    public const int DefaultCapacity = 4096;
    private readonly List<JournalEntry> entries = new();
    private string baseJson = string.Empty;

    public CommandJournal(int capacity = DefaultCapacity)
    {
        if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity), "A journal needs room for one record.");
        Capacity = capacity;
    }

    public int Capacity { get; }
    public IReadOnlyList<JournalEntry> Entries => entries;
    public string BaseJson => baseJson;
    public bool NeedsBase => baseJson.Length == 0;
    // Crop growth is server configuration, but it decides whether a watered bed is ripe at the
    // recorded moment, so a faithful replay needs it alongside the commands.
    public double GrowSeconds { get; private set; } = FarmRules.DefaultGrowSeconds;

    public void StartSegment(string stateJson, double growSeconds = FarmRules.DefaultGrowSeconds)
    {
        if (string.IsNullOrWhiteSpace(stateJson)) throw new ArgumentException("A segment needs a base state.", nameof(stateJson));
        entries.Clear();
        baseJson = stateJson;
        GrowSeconds = double.IsFinite(growSeconds) && growSeconds > 0 ? growSeconds : FarmRules.DefaultGrowSeconds;
    }

    public void Record(JournalEntry entry)
    {
        if (NeedsBase) throw new InvalidOperationException("StartSegment() must open a window before its first record.");
        if (entries.Count >= Capacity)
        {
            // A full window starts over: the next command opens a fresh segment with the state it
            // starts from, so no record ever points at a base the recorder has forgotten.
            entries.Clear();
            baseJson = string.Empty;
            return;
        }
        entries.Add(entry);
    }

    // The artefact itself: base state plus every command, as one JSON document the replay tool
    // (and a bug report) can keep on disk. Tokens never appear because they are never recorded.
    public string Dump() => JsonSerializer.Serialize(
        new JournalFile(baseJson, entries.ToArray(), Capacity, GrowSeconds), JournalJson.Options);

    public static CommandJournal Load(string json)
    {
        var file = JsonSerializer.Deserialize<JournalFile>(json, JournalJson.Options)
            ?? throw new InvalidOperationException("That is not a command journal.");
        var journal = new CommandJournal(Math.Max(1, file.capacity <= 0 ? file.entries.Length : file.capacity));
        if (!string.IsNullOrEmpty(file.baseJson)) journal.StartSegment(file.baseJson, file.growSeconds);
        foreach (var entry in file.entries) journal.Record(entry);
        return journal;
    }

    private sealed record JournalFile(string baseJson, JournalEntry[] entries,
        int capacity = DefaultCapacity, double growSeconds = FarmRules.DefaultGrowSeconds);
}

// Canonical JSON for journal artefacts and state fingerprints. The same options the API replies
// use, so a hash describes exactly what a client would have been sent.
public static class JournalJson
{
    public static readonly JsonSerializerOptions Options = HttpJson.Replies;

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static string Hash(FarmData state) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Serialize(state)))).ToLowerInvariant();
}
