using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// The black box recorder must earn its name: replaying the recorded window has to reproduce the
// world exactly, a changed command has to be caught at the step it changed, and the artefact must
// never carry a bearer token.
public sealed class JournalTests
{
    private static (TestWorld World, CommandJournal Journal, string Iris, string Nico) Play()
    {
        var journal = new CommandJournal();
        var world = new TestWorld(journal: journal);
        var iris = world.Player("Iris").token;
        var nico = world.Player("Nico").token;
        world.Walk(iris, 0, 0);
        Assert.True(world.Act(iris, "plant", 1).ok);
        Assert.True(world.Act(iris, "water", 1).ok);
        world.Advance(2, iris, nico);
        Assert.True(world.Act(iris, "harvest", 1).ok);
        world.Walk(nico, 6, -3);
        Assert.True(world.Act(nico, new FarmAction
        {
            commandId = Guid.NewGuid().ToString(), action = "buyItem", item = "bread", amount = 1
        }).ok);
        // A refusal is recorded too: replaying it must also change nothing.
        Assert.False(world.Act(iris, new FarmAction
        {
            commandId = Guid.NewGuid().ToString(), action = "takeItem",
            containerId = "chest:nowhere", item = "bread"
        }).ok);
        Assert.True(world.Act(iris, new FarmAction
        {
            commandId = Guid.NewGuid().ToString(), action = "emote", emote = "wave"
        }).ok);
        return (world, journal, iris, nico);
    }

    [Fact]
    public void Replaying_a_recorded_run_reproduces_the_world_step_by_step()
    {
        var (world, journal, _, _) = Play();
        Assert.True(journal.Entries.Count > 5, $"only {journal.Entries.Count} commands were recorded.");

        var replay = JournalReplay.Run(journal);
        Assert.True(replay.Identical, replay.Divergence);
        Assert.Equal(journal.Entries.Count, replay.Steps);
        Assert.Equal(JournalJson.Hash(world.Farm.StateSnapshot()), JournalJson.Hash(replay.State));
    }

    [Fact]
    public void The_dumped_artefact_replays_identically_and_contains_no_token()
    {
        var (_, journal, iris, nico) = Play();
        var dump = journal.Dump();
        Assert.DoesNotContain(iris, dump);
        Assert.DoesNotContain(nico, dump);

        var loaded = CommandJournal.Load(dump);
        Assert.Equal(journal.BaseJson, loaded.BaseJson);
        Assert.Equal(journal.Entries.Count, loaded.Entries.Count);
        var replay = JournalReplay.Run(loaded);
        Assert.True(replay.Identical, replay.Divergence);
    }

    [Fact]
    public async Task The_running_server_writes_a_replayable_recorder_file_on_shutdown()
    {
        using var temp = new TempSave();
        var journalPath = Path.Combine(temp.DirectoryPath, "journal.json");
        var json = new JsonSerializerOptions { IncludeFields = true };
        var app = AppHost.Build(["--urls", "http://127.0.0.1:0", "--Farm:SavePath", temp.SavePath,
            "--Farm:JournalPath", journalPath, "--Farm:GrowSeconds", "1",
            "--Logging:LogLevel:Default", "None"], new FakeClock());
        await app.StartAsync();
        using (var http = new HttpClient
               { BaseAddress = new Uri(Assert.Single(app.Urls)), Timeout = TimeSpan.FromSeconds(10) })
        {
            var join = await http.PostAsJsonAsync("/api/join",
                new JoinRequest { name = "Iris", claim = "install-e2e" }, json);
            var reply = await join.Content.ReadFromJsonAsync<JoinReply>(json);
            Assert.NotNull(reply);
            http.DefaultRequestHeaders.Authorization = new("Bearer", reply!.token);
            var action = await http.PostAsJsonAsync("/api/action", new FarmAction
            {
                commandId = Guid.NewGuid().ToString(), action = "emote", emote = "wave"
            }, json);
            Assert.Equal(HttpStatusCode.OK, action.StatusCode);
        }
        await app.StopAsync();
        await app.DisposeAsync();

        Assert.True(File.Exists(journalPath), "shutdown must write the recorder file.");
        var loaded = CommandJournal.Load(await File.ReadAllTextAsync(journalPath));
        Assert.True(loaded.Entries.Count >= 2, $"only {loaded.Entries.Count} commands were recorded.");
        var replay = JournalReplay.Run(loaded);
        Assert.True(replay.Identical, replay.Divergence);
    }

    [Fact]
    public async Task Consecutive_runs_rewrite_the_recorder_file_atomically()
    {
        // The journal is a state file too: two server runs over the same path must each leave a
        // complete, loadable recorder behind, never a half-written one.
        using var temp = new TempSave();
        var journalPath = Path.Combine(temp.DirectoryPath, "journal.json");
        var json = new JsonSerializerOptions { IncludeFields = true };
        for (var run = 1; run <= 2; run++)
        {
            var app = AppHost.Build(["--urls", "http://127.0.0.1:0", "--Farm:SavePath", temp.SavePath,
                "--Farm:JournalPath", journalPath, "--Farm:GrowSeconds", "1",
                "--Logging:LogLevel:Default", "None"], new FakeClock());
            await app.StartAsync();
            using (var http = new HttpClient
                   { BaseAddress = new Uri(Assert.Single(app.Urls)), Timeout = TimeSpan.FromSeconds(10) })
            {
                var join = await http.PostAsJsonAsync("/api/join",
                    new JoinRequest { name = "Journal Keeper", claim = "install-journal" }, json);
                var reply = await join.Content.ReadFromJsonAsync<JoinReply>(json);
                Assert.NotNull(reply);
                http.DefaultRequestHeaders.Authorization = new("Bearer", reply!.token);
                var action = await http.PostAsJsonAsync("/api/action", new FarmAction
                {
                    commandId = Guid.NewGuid().ToString(), action = "emote", emote = "wave"
                }, json);
                Assert.Equal(HttpStatusCode.OK, action.StatusCode);
            }
            await app.StopAsync();
            await app.DisposeAsync();

            Assert.True(File.Exists(journalPath), $"run {run} wrote no recorder file.");
            Assert.False(File.Exists(journalPath + ".tmp"), $"run {run} left a temporary recorder file.");
            var loaded = CommandJournal.Load(await File.ReadAllTextAsync(journalPath));
            Assert.True(loaded.Entries.Count >= 2, $"run {run} recorded only {loaded.Entries.Count} commands.");
        }
    }

    [Fact]
    public void A_changed_command_is_caught_at_the_step_that_changed_the_world()
    {
        var (_, journal, _, _) = Play();
        var entries = journal.Entries.ToArray();
        var index = Array.FindIndex(entries, entry =>
            entry.Kind == "action" && entry.Payload.Contains("\"action\":\"plant\""));
        Assert.True(index >= 0, "the recorded run has no plant to tamper with.");

        // Same command id, same timestamp, but the plot is watered instead of planted: exactly the
        // kind of sequence bug the recorder exists to reproduce.
        entries[index] = entries[index] with
        {
            Payload = entries[index].Payload.Replace("\"action\":\"plant\"", "\"action\":\"water\"")
        };
        var broken = JournalReplay.Run(journal.BaseJson, entries, journal.GrowSeconds);
        Assert.False(broken.Identical);
        Assert.Contains("diverged", broken.Divergence);
        Assert.Contains($"step {index}", broken.Divergence);
    }
}

