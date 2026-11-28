using StorybookFarm.Protocol;
using Xunit;

namespace StorybookFarm.Tests;

public sealed class SessionTests
{
    [Fact]
    public void A_name_can_only_be_played_once_at_a_time()
    {
        var w = new TestWorld();
        var first = w.Join("Robin");
        var second = w.Farm.Join(new JoinRequest { name = "robin" });
        Assert.Equal(409, second.StatusCode);
        Assert.Contains("already playing", second.ErrorMessage);

        w.Farm.Leave(first.token);
        var again = w.Farm.Join(new JoinRequest { name = "Robin" });
        Assert.Equal(200, again.StatusCode);
    }

    [Fact]
    public void A_full_valley_refuses_a_fifth_player()
    {
        var w = new TestWorld();
        foreach (var name in new[] { "Ada", "Bo", "Cy", "Di" })
            Assert.Equal(200, w.Farm.Join(new JoinRequest { name = name }).StatusCode);
        var fifth = w.Farm.Join(new JoinRequest { name = "Eli" });
        Assert.Equal(409, fifth.StatusCode);
        Assert.Contains("full", fifth.ErrorMessage);
    }

    [Theory]
    [InlineData("Robin\u200B")]
    [InlineData("Robin\u202E")]
    [InlineData("Robin\uFEFF")]
    [InlineData("Ro\u0085bin")]
    public void Player_names_reject_invisible_or_direction_control_unicode(string name)
    {
        var w = new TestWorld();

        var result = w.Farm.Join(new JoinRequest { name = name });

        Assert.Equal(400, result.StatusCode);
    }

    [Fact]
    public void Player_names_accept_visible_non_ascii_characters()
    {
        var w = new TestWorld();

        var result = w.Farm.Join(new JoinRequest { name = "Milo 🌱" });

        Assert.Equal(200, result.StatusCode);
    }
}
