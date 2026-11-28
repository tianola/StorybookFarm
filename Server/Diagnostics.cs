#nullable enable
using System.Diagnostics;

namespace StorybookFarm.Server;

// Loopback-only performance counters for the dev server. Each measure is a fixed-size ring, so a
// request costs one stopwatch read and one array write, and percentiles are computed only when
// /diagnostics is asked for: measuring must never become the load it is measuring.
public sealed class ServerDiagnostics
{
    private const int Capacity = 1024;
    private readonly object gate = new();
    private readonly double[] requests = new double[Capacity];
    private readonly double[] snapshots = new double[Capacity];
    private readonly double[] saves = new double[Capacity];
    private readonly double[] ticks = new double[Capacity];
    private int tickSamples, tickNext;
    private long tickTotal;
    private readonly Dictionary<int, int> statuses = new();
    private readonly long startedAt = Stopwatch.GetTimestamp();
    private int requestSamples, requestNext;
    private int snapshotSamples, snapshotNext;
    private int saveSamples, saveNext;
    private long requestTotal, snapshotTotal, saveTotal;
    private double lastRequestMs, lastSnapshotMs, lastSaveMs;
    private int lastSnapshotBytes, maxSnapshotBytes;

    // Every HTTP request the server answers, with the status it actually produced. 429 (throttle)
    // and 503 (save refused) are read straight out of the status map, so the counter cannot drift
    // from the responses.
    public void ObserveRequest(double milliseconds, int status)
    {
        lock (gate)
        {
            lastRequestMs = milliseconds;
            requestTotal++;
            Add(requests, ref requestNext, ref requestSamples, milliseconds);
            statuses[status] = statuses.GetValueOrDefault(status) + 1;
        }
    }

    // Time FarmService spends building the world snapshot, which is the cost every poll pays.
    public void ObserveSnapshot(double milliseconds)
    {
        lock (gate)
        {
            lastSnapshotMs = milliseconds;
            snapshotTotal++;
            Add(snapshots, ref snapshotNext, ref snapshotSamples, milliseconds);
        }
    }

    // Bytes of the snapshot-bearing reply, so a growing world shows up as bytes before it shows up
    // as latency.
    public void ObserveSnapshotBytes(int bytes)
    {
        lock (gate)
        {
            lastSnapshotBytes = bytes;
            if (bytes > maxSnapshotBytes) maxSnapshotBytes = bytes;
        }
    }

    // Time a persist-before-publish write takes; this is the serialized cost of a mutation.
    public void ObserveSave(double milliseconds)
    {
        lock (gate)
        {
            lastSaveMs = milliseconds;
            saveTotal++;
            Add(saves, ref saveNext, ref saveSamples, milliseconds);
        }
    }

    // Time one world tick takes under the world lock; it competes with every request for that lock.
    public void ObserveTick(double milliseconds)
    {
        lock (gate)
        {
            tickTotal++;
            Add(ticks, ref tickNext, ref tickSamples, milliseconds);
        }
    }

    public DiagnosticsSummary Summary()
    {
        lock (gate)
        {
            var elapsed = Stopwatch.GetElapsedTime(startedAt).TotalSeconds;
            var latency = Sorted(requests, requestSamples);
            var snapshot = Sorted(snapshots, snapshotSamples);
            var save = Sorted(saves, saveSamples);
            var tick = Sorted(ticks, tickSamples);
            return new DiagnosticsSummary(
                Math.Round(elapsed, 3),
                requestTotal,
                elapsed <= 0 ? 0 : Math.Round(requestTotal / elapsed, 1),
                new LatencyStats(requestSamples, At(latency, .50), At(latency, .95), At(latency, .99),
                    Max(latency), Math.Round(lastRequestMs, 3)),
                new SnapshotStats(snapshotTotal, snapshotSamples, At(snapshot, .50), At(snapshot, .95),
                    At(snapshot, .99), Max(snapshot), Math.Round(lastSnapshotMs, 3), lastSnapshotBytes,
                    maxSnapshotBytes),
                new SaveStats(saveTotal, saveSamples, At(save, .50), At(save, .95), At(save, .99),
                    Max(save), Math.Round(lastSaveMs, 3)),
                new Dictionary<int, int>(statuses),
                new TickStats(tickTotal, tickSamples, At(tick, .50), At(tick, .95), At(tick, .99), Max(tick)));
        }
    }

    private static void Add(double[] ring, ref int next, ref int samples, double value)
    {
        ring[next] = value;
        next = (next + 1) % ring.Length;
        if (samples < ring.Length) samples++;
    }

    private static double[] Sorted(double[] ring, int samples)
    {
        var values = new double[samples];
        Array.Copy(ring, values, samples);
        Array.Sort(values);
        return values;
    }

    // Nearest-rank percentile: with 100 samples, p95 is the 95th smallest. The ring holds the most
    // recent samples, so a long run reports its current cost rather than its worst hour.
    private static double At(double[] sorted, double at) =>
        sorted.Length == 0 ? 0 : Math.Round(sorted[Math.Clamp((int)Math.Ceiling(at * sorted.Length) - 1, 0, sorted.Length - 1)], 3);

    private static double Max(double[] sorted) => sorted.Length == 0 ? 0 : Math.Round(sorted[^1], 3);
}

public sealed record LatencyStats(
    int samples, double p50Ms, double p95Ms, double p99Ms, double maxMs, double lastMs);

// Snapshot and save are the two costs a poll and a mutation pay internally, so each reports the
// same p50/p95/p99/max shape as request latency: a profile run can then say which of the three
// moved when a change is suspected of making the server slower.
public sealed record SnapshotStats(
    long total, int samples, double p50Ms, double p95Ms, double p99Ms, double maxMs, double lastMs,
    int lastBytes, int maxBytes);

public sealed record SaveStats(
    long total, int samples, double p50Ms, double p95Ms, double p99Ms, double maxMs, double lastMs);

public sealed record DiagnosticsSummary(
    double uptimeSeconds,
    long requests,
    double requestsPerSecond,
    LatencyStats latency,
    SnapshotStats snapshot,
    SaveStats save,
    Dictionary<int, int> status,
    TickStats tick);

public sealed record TickStats(long total, int samples, double p50Ms, double p95Ms, double p99Ms, double maxMs);
