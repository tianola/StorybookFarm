#nullable enable
namespace StorybookFarm.Server;

// Drives FarmService.Tick at a fixed rate so the valley lives on its own: beasts hunt and bite
// between polls, and the pace no longer depends on how often a client happens to ask.
// Farm:TickHz sets the rate (default 20; 0 disables the tick and restores poll-driven stepping).
public sealed class WorldTicker : BackgroundService
{
    public const int DefaultHz = 20;
    private readonly FarmService farm;
    private readonly TimeSpan period;
    private readonly ServerDiagnostics diagnostics;

    public WorldTicker(FarmService farm, ServerDiagnostics diagnostics, int hz)
    {
        if (hz is < 1 or > 60) throw new ArgumentOutOfRangeException(nameof(hz), "Farm:TickHz must be 0 (off) or 1-60.");
        this.farm = farm;
        this.diagnostics = diagnostics;
        period = TimeSpan.FromSeconds(1.0 / hz);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(period);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                farm.Tick();
            }
            catch (Exception error)
            {
                // One bad tick must not stop the world; it is logged and the next tick retries.
                Console.Error.WriteLine("{0} [StorybookFarm.Tick] {1}: {2}",
                    DateTime.UtcNow.ToString("O"), error.GetType().Name, error.Message);
            }
            diagnostics.ObserveTick(System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
    }
}
