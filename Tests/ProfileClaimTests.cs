using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// Profiles are keyed by name, so a name is the account. The claim secret is what stops the next
// visitor from typing "Iris" and inheriting her coins, bag and quests.
public sealed class ProfileClaimTests
{
    private static FarmData WithLegacyProfile(long now, int coins = 275) => new()
    {
        WorldStartUnixMs = now - 9 * 60_000,
        Coins = 40,
        Profiles = new Dictionary<string, ProfileData>(StringComparer.Ordinal)
        {
            ["Iris"] = ProfileData.Create("Iris", now) with { Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["axe"] = 1 } }
        }
    };

    [Fact]
    public void The_first_install_claims_a_legacy_profile_once_and_keeps_its_progress()
    {
        var world = new TestWorld();
        var now = world.Clock.GetUtcNow().ToUnixTimeMilliseconds();
        world.Store.Save(WithLegacyProfile(now));
        world.Restart();

        var first = world.Farm.Join(new JoinRequest { name = "Iris", claim = "install-alpha" });
        Assert.Equal(200, first.StatusCode);

        // The claim is durable before the name is handed out, and only its hash is stored.
        var saved = world.Store.Peek()!;
        Assert.False(string.IsNullOrEmpty(saved.Profiles["Iris"].ClaimHash));
        Assert.DoesNotContain("install-alpha", System.Text.Json.JsonSerializer.Serialize(saved));
        Assert.Equal(1, saved.Profiles["Iris"].Items["axe"]);

        // A fresh service (a server restart) accepts the same install again.
        world.Restart();
        var again = world.Farm.Join(new JoinRequest { name = "Iris", claim = "install-alpha" });
        Assert.Equal(200, again.StatusCode);
        Assert.Single(again.Value!.farm.players);
    }

    [Fact]
    public void Another_install_cannot_take_a_claimed_name()
    {
        var world = new TestWorld();
        var now = world.Clock.GetUtcNow().ToUnixTimeMilliseconds();
        world.Store.Save(WithLegacyProfile(now));
        world.Restart();
        Assert.Equal(200, world.Farm.Join(new JoinRequest { name = "Iris", claim = "install-alpha" }).StatusCode);
        world.Restart();

        var stolen = world.Farm.Join(new JoinRequest { name = "Iris", claim = "install-beta" });
        Assert.Equal(409, stolen.StatusCode);
        Assert.Contains("claimed", stolen.ErrorMessage);
        Assert.False(world.Farm.HasSession(stolen.Value?.token ?? string.Empty));

        // An old client that presents no secret cannot slip in either.
        var silent = world.Farm.Join(new JoinRequest { name = "Iris" });
        Assert.Equal(409, silent.StatusCode);

        // The refused attempts never rewrote the owner's claim.
        Assert.Equal(200, world.Farm.Join(new JoinRequest { name = "iris", claim = "install-beta" }).StatusCode);
        var owner = world.Store.Peek()!.Profiles["Iris"];
        Assert.NotEqual(world.Store.Peek()!.Profiles["iris"].ClaimHash, owner.ClaimHash);
    }

    [Fact]
    public void An_unclaimed_legacy_profile_still_lets_a_claimless_client_play()
    {
        // Migration policy: an old save with no owner is not locked out; the first install that
        // *does* present a secret adopts it, and claimless joins only ever reach unclaimed names.
        var world = new TestWorld();
        var now = world.Clock.GetUtcNow().ToUnixTimeMilliseconds();
        world.Store.Save(WithLegacyProfile(now));
        world.Restart();
        var legacy = world.Farm.Join(new JoinRequest { name = "Iris" });
        Assert.Equal(200, legacy.StatusCode);
        Assert.Single(legacy.Value!.farm.players);
        Assert.Equal(string.Empty, world.Store.Peek()!.Profiles["Iris"].ClaimHash);
    }
}
