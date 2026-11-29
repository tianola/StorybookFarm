using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

public sealed class FakeClock : TimeProvider
{
    private long elapsedTicks;
    private readonly DateTimeOffset epoch = DateTimeOffset.FromUnixTimeMilliseconds(1_800_000_000_000);
    public long UtcAdjustmentMilliseconds { get; set; }
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => Interlocked.Read(ref elapsedTicks);
    public override DateTimeOffset GetUtcNow() => epoch.AddTicks(GetTimestamp()).AddMilliseconds(UtcAdjustmentMilliseconds);
    // Round travel duration up to a clock tick so Walk does not stop just outside a boundary.
    public void Advance(double seconds) => Interlocked.Add(ref elapsedTicks, (long)Math.Ceiling(seconds * TimestampFrequency));
}

public sealed class MemoryStore : IFarmStore
{
    private FarmData? saved;
    public bool FailWrites { get; set; }
    public int Saves { get; private set; }
    public FarmData? Load() => saved;
    // Lets a test seed the save between services, which is how a playthrough reaches boss gear
    // without scripting twenty minutes of gathering first.
    public FarmData? Peek() => saved;
    public void Save(FarmData data)
    {
        if (FailWrites) throw new IOException("Injected disk failure");
        saved = data;
        Saves++;
    }
}

public sealed class TestWorld
{
    public FakeClock Clock { get; } = new();
    public MemoryStore Store { get; } = new();
    public FarmService Farm { get; private set; }
    private readonly string? contentHash;
    private readonly double growSeconds;
    // A one-second base timer keeps most tests quick; season tests ask for the shipped 60 s base
    // so the real durations can be asserted instead of their one-second fractions.
    public TestWorld(string? contentHash = null, double growSeconds = 1, CommandJournal? journal = null)
    {
        this.contentHash = contentHash;
        this.growSeconds = growSeconds;
        this.Journal = journal;
        Farm = new FarmService(Clock, Store, growSeconds, contentHash, journal: journal);
    }
    // The optional black-box recorder a test attaches to prove a replay reproduces the run.
    public CommandJournal? Journal { get; }
    // What the launcher does between sessions: a fresh service over the same save, so every
    // session is gone and every persisted byte must come back on its own.
    public void Restart() => Farm = new FarmService(Clock, Store, growSeconds, contentHash, journal: Journal);
    // `catalog: true` is the real client's join: it takes the authored world once and gets
    // state-only snapshots afterwards. The default stays the old shape, so every other test
    // keeps asserting on complete snapshots.
    public JoinReply Join(string name = "Farmer", bool catalog = false) =>
        Good(Farm.Join(new JoinRequest { name = name, wantsCatalog = catalog }));
    public FarmSnapshot Snapshot(string token) => Good(Farm.GetFarm(token));
    public ActionReply Act(string token, string action, int plot = 1, string? id = null) =>
        Act(token, new FarmAction { commandId = id ?? Guid.NewGuid().ToString(), action = action, plotId = plot });
    // A commanded action always answers HTTP 200: a refused *rule* is ok=false plus the current
    // world, which is exactly what a playthrough script asserts on. Only a malformed envelope
    // or a dead session is an error, and those still assert as 200 because the tests drive
    // validated commands.
    public ActionReply Act(string token, FarmAction action)
    {
        action.commandId = string.IsNullOrEmpty(action.commandId) ? Guid.NewGuid().ToString() : action.commandId;
        return Good(Farm.Act(token, action));
    }
    // Same command, but the caller wants the refusal: returns the reply without requiring ok.
    public ActionReply Try(string token, FarmAction action) => Act(token, action);
    public PlayerSnapshot Me(string token) =>
        Snapshot(token).players.Single(player => player.name == Names_[token]);
    // Time only advances while somebody is playing: slices with every other session pinging in
    // between, which is what the real clients do ten times a second.
    public void Advance(double seconds, params string[] keepAlive)
    {
        var remaining = seconds;
        while (remaining > 0)
        {
            var slice = Math.Min(10, remaining);
            Clock.Advance(slice);
            remaining -= slice;
            foreach (var token in keepAlive) Good(Farm.GetFarm(token));
        }
    }
    public void Walk(string token, float x, float z, params string[] keepAlive)
    {
        // Long enough for the walk from the village well to the city office tower in one call.
        // The valley is 600 m across: the budget follows the distance instead of assuming the
        // old 320 m square, so a fuzz that picks a far node still gets there.
        var budget = 200 + (int)(Math.Sqrt(Math.Pow(x - Me(token).x, 2) + Math.Pow(z - Me(token).z, 2)) / 0.8);
        for (var step = 0; step < budget; step++)
        {
            var player = Me(token);
            double dx = x - player.x, dz = z - player.z;
            var distance = Math.Sqrt(dx * dx + dz * dz);
            if (distance < 0.001) return;
            Clock.Advance(Math.Min(0.25, distance / 3.5));
            Good(Farm.Move(token, new MoveRequest { x = (float)(dx / distance), z = (float)(dz / distance) }));
            foreach (var other in keepAlive) Good(Farm.GetFarm(other));
        }
        Assert.Fail("Server movement failed to reach the test destination.");
    }
    private string PlayerId(string token) => Good(Farm.GetFarm(token)).players.Single(p => p.name == Names[token]).id;
    // Tokens are opaque; tests that walk one session while another waits need the name behind one.
    public IReadOnlyDictionary<string, string> Names => Names_;
    private readonly Dictionary<string, string> Names_ = new();
    public JoinReply Player(string name = "Farmer")
    {
        var joined = Join(name);
        Names_[joined.token] = name.Trim();
        return joined;
    }
    public void Grow(string token, int plot = 1)
    {
        Assert.True(Act(token, "plant", plot).ok);
        Assert.True(Act(token, "water", plot).ok);
        Clock.Advance(1);
        Assert.True(Act(token, "harvest", plot).ok);
    }
    public static T Good<T>(ApiResult<T> result)
    {
        Assert.Equal(200, result.StatusCode);
        Assert.NotNull(result.Value);
        return result.Value!;
    }
}
