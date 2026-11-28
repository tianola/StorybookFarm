using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

public sealed class HostingTests
{
    [Theory]
    [InlineData("http://0.0.0.0:5274")]
    [InlineData("http://[::]:5274")]
    [InlineData("http://192.168.1.1:5274")]
    [InlineData("http://example.com:5274")]
    [InlineData("http://*:5274")]
    [InlineData("http://+:5274")]
    [InlineData("http://127.0.0.1:5274;http://0.0.0.0:5275")]
    [InlineData("http://user:password@localhost:5274")]
    [InlineData("http://localhost:5274/api")]
    public async Task Nonloopback_or_unsafe_URL_configuration_is_rejected_before_listening(string url)
    {
        using var temp = new TempSave();
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await using var app = AppHost.Build(["--urls", url, "--Farm:SavePath", temp.SavePath]);
        });
    }

    [Fact]
    public async Task Kestrel_endpoint_configuration_cannot_bypass_loopback_guard()
    {
        using var temp = new TempSave();
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await using var app = AppHost.Build(["--Kestrel:Endpoints:Public:Url", "http://0.0.0.0:5274", "--Farm:SavePath", temp.SavePath]);
        });
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("not-a-number")]
    public async Task Invalid_growth_configuration_fails_at_startup(string seconds)
    {
        using var temp = new TempSave();
        await Assert.ThrowsAnyAsync<ArgumentException>(async () =>
        {
            await using var app = AppHost.Build(["--urls", "http://127.0.0.1:0", "--Farm:SavePath", temp.SavePath, "--Farm:GrowSeconds", seconds]);
        });
    }

    [Fact]
    public async Task Corrupt_save_fails_before_server_starts_and_does_not_leak_lock()
    {
        using var temp = new TempSave();
        File.WriteAllText(temp.SavePath, "{broken");
        await Assert.ThrowsAsync<InvalidDataException>(async () =>
        {
            await using var app = AppHost.Build(["--urls", "http://127.0.0.1:0", "--Farm:SavePath", temp.SavePath]);
        });
        using var available = new FileFarmStore(temp.SavePath);
        Assert.Equal("{broken", File.ReadAllText(temp.SavePath));
    }

    [Fact]
    public async Task Default_host_is_explicitly_127_0_0_1_port_5274()
    {
        using var temp = new TempSave();
        await using var app = AppHost.Build(["--Farm:SavePath", temp.SavePath]);
        Assert.Equal("http://127.0.0.1:5274", app.Configuration["urls"]);
    }
}
