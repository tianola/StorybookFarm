using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// The swap every state file shares. Windows can refuse a replace while a scanner or indexer holds
// the destination, so the helper must retry a few times, and a genuinely stuck volume must still
// fail with the previous file intact rather than a truncated one.
public sealed class AtomicFileTests
{
    [Fact]
    public void Consecutive_writes_keep_the_last_complete_state_and_no_temp_file()
    {
        using var temp = new TempSave();
        var path = Path.Combine(temp.DirectoryPath, "state.json");
        for (var i = 1; i <= 16; i++) AtomicFile.WriteAllText(path, "{\"revision\":" + i + "}");
        Assert.Equal("{\"revision\":16}", File.ReadAllText(path));
        Assert.False(File.Exists(path + ".tmp"), "a committed write must not leave its temporary file behind.");
    }

    [Fact]
    public void A_destination_held_briefly_open_is_retried_instead_of_failing_the_write()
    {
        using var temp = new TempSave();
        var path = Path.Combine(temp.DirectoryPath, "state.json");
        AtomicFile.WriteAllText(path, "{\"revision\":1}");

        // No FileShare.Delete, which is exactly what makes File.Replace fail on Windows. The handle
        // is released after a delay short enough for the helper's backoff to survive.
        var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var release = new Thread(() =>
        {
            Thread.Sleep(70);
            held.Dispose();
        });
        release.Start();
        try
        {
            AtomicFile.WriteAllText(path, "{\"revision\":2}");
        }
        finally
        {
            release.Join();
            held.Dispose();
        }

        Assert.Equal("{\"revision\":2}", File.ReadAllText(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void A_retry_that_never_succeeds_leaves_the_previous_file_untouched()
    {
        using var temp = new TempSave();
        var path = Path.Combine(temp.DirectoryPath, "state.json");
        AtomicFile.WriteAllText(path, "{\"revision\":7}");

        using var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Assert.ThrowsAny<IOException>(() => AtomicFile.WriteAllText(path, "{\"revision\":8}", attempts: 1));

        Assert.Equal("{\"revision\":7}", File.ReadAllText(path));
        Assert.False(File.Exists(path + ".tmp"));
    }
}
