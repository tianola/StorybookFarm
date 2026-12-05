using System.Diagnostics;
using System.Text.Json;
using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// The poll is the hot path: four clients at 10 Hz ask for the world forty times a second. These
// tests pin the cost of that answer (bytes on the wire, milliseconds to assemble it) and the
// fairness rule that a viewer only receives storage it could actually open.
public sealed class SnapshotBudgetTests
{
    // Generous on purpose: a CI machine may be ten times slower than the dev box, and the point is
    // to catch a regression that rebuilds the world (tens of milliseconds per snapshot), not to
    // benchmark the machine.
    // Measured on the dev box: 18.7 KB and 0.05 ms for four seated players, and 24.8 KB once the
    // far regions, their wildlife and the newcomer guide landed (2026-11-29). The budgets leave
    // roughly 25x time headroom for a slow machine while still failing if the world is rebuilt or
    // the payload doubles.
    //
    // Most of those bytes are authored data that never changes between polls: villager dialogue
    // and room geometry are 11.6 KB of the 24.8 KB, and node and animal names another 4 KB. The
    // fix is to hand a session the catalogue once and keep snapshots to state, which is the next
    // candidate in OPEN_WORK; raising this ceiling is the holding position, not the answer.
    private const double BudgetMsPerSnapshot = 1.5;
    private const int BudgetBytes = 40 * 1024;

    [Fact]
    public void A_four_player_snapshot_stays_inside_its_time_and_byte_budget()
    {
        var world = new TestWorld();
        var tokens = new[] { "Iris", "Nico", "Ada", "Tomas" }.Select(name => world.Player(name).token).ToArray();

        // The authored parts are built once per game hour and then shared, not rebuilt per poll.
        var first = world.Snapshot(tokens[0]);
        var second = world.Snapshot(tokens[0]);
        Assert.Same(first.npcs, second.npcs);
        Assert.Same(first.interiors, second.interiors);

        const int samples = 200;
        var started = Stopwatch.GetTimestamp();
        for (var i = 0; i < samples; i++) world.Snapshot(tokens[i % tokens.Length]);
        var averageMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds / samples;
        Assert.True(averageMs < BudgetMsPerSnapshot,
            $"snapshot build averaged {averageMs:F2} ms over {samples} polls; budget is {BudgetMsPerSnapshot} ms.");

        var bytes = JsonSerializer.SerializeToUtf8Bytes(second, JournalJson.Options).Length;

        Assert.True(bytes < BudgetBytes, $"a four-player snapshot is {bytes} bytes; budget is {BudgetBytes}.");
    }

    [Fact]
    public void A_viewer_only_receives_the_storage_it_could_open()
    {
        var world = new TestWorld();
        var now = world.Clock.GetUtcNow().ToUnixTimeMilliseconds();
        world.Store.Save(new FarmData
        {
            WorldStartUnixMs = now - 9 * 60_000,
            Coins = 100,
            Profiles = new Dictionary<string, ProfileData>(StringComparer.Ordinal)
            {
                ["Iris"] = ProfileData.Create("Iris", now) with { Vehicle = "car" },
                ["Nico"] = ProfileData.Create("Nico", now) with { Vehicle = "car" }
            },
            Containers = new Dictionary<string, ContainerData>(StringComparer.Ordinal)
            {
                [ContainerRules.TrunkId("Iris")] = new ContainerData
                {
                    Id = ContainerRules.TrunkId("Iris"), OwnerName = "Iris", CapacityKg = 40,
                    Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["bread"] = 3 }
                },
                [ContainerRules.TrunkId("Nico")] = new ContainerData
                {
                    Id = ContainerRules.TrunkId("Nico"), OwnerName = "Nico", CapacityKg = 40,
                    Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["stone"] = 1 }
                },
                ["chest:cottage"] = new ContainerData
                {
                    Id = "chest:cottage",
                    Items = new Dictionary<string, int>(StringComparer.Ordinal) { ["axe"] = 1 }
                }
            }
        });
        world.Restart();
        var iris = world.Player("Iris").token;
        var nico = world.Player("Nico").token;

        var irisView = world.Snapshot(iris);
        Assert.Contains(irisView.containers, container => container.id == ContainerRules.TrunkId("Iris"));
        Assert.Equal(3, irisView.containers.Single(container => container.id == ContainerRules.TrunkId("Iris"))
            .items.Single(slot => slot.item == "bread").count);
        // Another farmer's trunk is refused by the transfer rules, so its contents must never
        // reach the client in the first place.
        Assert.DoesNotContain(irisView.containers, container => container.id == ContainerRules.TrunkId("Nico"));
        Assert.DoesNotContain(world.Snapshot(nico).containers, container => container.id == ContainerRules.TrunkId("Iris"));

        // Room storage belongs to the room you are standing in, not to the whole valley.
        Assert.DoesNotContain(irisView.containers, container => container.id == "chest:cottage");
        world.Walk(iris, -7, 3);
        Assert.True(world.Act(iris, new FarmAction { commandId = Guid.NewGuid().ToString(), action = "enter", interiorId = "cottage" }).ok);
        var inside = world.Snapshot(iris);
        Assert.Contains(inside.containers, container => container.id == "chest:cottage");
        Assert.All(inside.containers, container =>
            Assert.True(container.kind == "trunk" || container.interiorId == "cottage",
                $"leaked {container.id} from {container.interiorId}"));
    }

}
