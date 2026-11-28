#nullable enable
namespace StorybookFarm.Server;

// A token bucket per key, so one runaway loop (or a retry storm from a client that is already
// disconnected) cannot monopolise the world lock that every command has to take.
//
// Authenticated traffic is bucketed per session token: a noisy client throttles itself and never
// its neighbours. Unauthenticated traffic is bucketed per remote address, which is what the plan's
// "per-IP rate limit" means: joins, health checks and content fetches have no session yet.
public sealed class RequestLimiter
{
    public const int MaxBuckets = 2048;

    private sealed class Bucket
    {
        public double Tokens;
        public long LastTimestamp;
    }

    private readonly object gate = new();
    private readonly Dictionary<string, Bucket> buckets = new(StringComparer.Ordinal);
    private readonly TimeProvider clock;
    private readonly double refillPerSecond;
    private readonly double burst;

    public RequestLimiter(TimeProvider clock, double requestsPerSecond, double burst)
    {
        if (!double.IsFinite(requestsPerSecond) || requestsPerSecond <= 0)
            throw new ArgumentOutOfRangeException(nameof(requestsPerSecond), "Rate must be positive and finite.");
        if (!double.IsFinite(burst) || burst < 1)
            throw new ArgumentOutOfRangeException(nameof(burst), "Burst must be at least one request.");
        this.clock = clock;
        this.burst = burst;
        refillPerSecond = requestsPerSecond;
    }

    // false means the key is out of budget; retryAfter is when one token is available again.
    public bool Allow(string key, out double retryAfterSeconds)
    {
        lock (gate)
        {
            var now = clock.GetTimestamp();
            if (!buckets.TryGetValue(key, out var bucket))
            {
                Prune(now);
                bucket = new Bucket { Tokens = burst, LastTimestamp = now };
                buckets[key] = bucket;
            }
            else
            {
                Refill(bucket, now);
            }
            if (bucket.Tokens >= 1)
            {
                bucket.Tokens -= 1;
                retryAfterSeconds = 0;
                return true;
            }
            retryAfterSeconds = (1 - bucket.Tokens) / refillPerSecond;
            return false;
        }
    }

    // Idle keys are full of tokens and cost nothing to drop, so pressure on the cap mostly evicts
    // entries that are about to be rebuilt anyway.
    private void Prune(long now)
    {
        if (buckets.Count < MaxBuckets) return;
        var idle = new List<string>(buckets.Count);
        foreach (var (key, bucket) in buckets)
        {
            Refill(bucket, now);
            if (bucket.Tokens >= burst) idle.Add(key);
        }
        foreach (var key in idle) buckets.Remove(key);
        // Everything left is genuinely hot; dropping the table is the defensive last resort
        // rather than letting an unbounded map grow on an untrusted key space.
        if (buckets.Count >= MaxBuckets) buckets.Clear();
    }

    private void Refill(Bucket bucket, long now)
    {
        var elapsed = Math.Max(0, clock.GetElapsedTime(bucket.LastTimestamp, now).TotalSeconds);
        bucket.Tokens = Math.Min(burst, bucket.Tokens + elapsed * refillPerSecond);
        bucket.LastTimestamp = now;
    }
}
