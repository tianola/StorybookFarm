using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// A 10 Hz client used to make ASP.NET log every request at Information, which turned one
// playtest into hundreds of megabytes of log. The default level is now Warning: the failures stay
// visible while per-request chatter is gone.
public sealed class LogVolumeTests
{
    [Fact]
    public async Task Request_logging_is_off_by_default_while_warnings_stay_on()
    {
        using var temp = new TempSave();
        var app = AppHost.Build(["--urls", "http://127.0.0.1:0", "--Farm:SavePath", temp.SavePath],
            new FakeClock());
        try
        {
            var logger = app.Services.GetRequiredService<ILoggerFactory>()
                .CreateLogger("Microsoft.AspNetCore.Hosting.Diagnostics");
            Assert.False(logger.IsEnabled(LogLevel.Information));
            Assert.False(logger.IsEnabled(LogLevel.Debug));
            Assert.True(logger.IsEnabled(LogLevel.Warning));
            Assert.True(logger.IsEnabled(LogLevel.Error));
        }
        finally
        {
            await app.DisposeAsync();
        }
    }

    [Fact]
    public void The_shutdown_summary_is_one_line_with_the_measured_numbers()
    {
        var diagnostics = new ServerDiagnostics();
        diagnostics.ObserveRequest(1, 200);
        diagnostics.ObserveRequest(9, 429);
        diagnostics.ObserveSnapshot(2);
        diagnostics.ObserveSnapshotBytes(1234);
        diagnostics.ObserveSave(3);

        var line = AppHost.SessionSummaryLine(diagnostics.Summary());

        Assert.StartsWith("[StorybookFarm.Summary]", line);
        Assert.Contains("requests=2", line);
        Assert.Contains("snapshotMaxBytes=1234", line);
        Assert.Contains("429:1", line);
        Assert.DoesNotContain("\n", line);
    }
}
