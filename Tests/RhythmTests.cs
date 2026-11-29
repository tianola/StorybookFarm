using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;

namespace StorybookFarm.Tests;

// The daily rhythm: market hours, office shifts, villager posts and the chore-board rotation,
// all driven purely by the server clock. Each world is pinned to an authored game hour, so no
// test ever waits for time to pass.
public sealed class RhythmTests
{
    // A world pinned to a chosen game day and hour, exercised at speed like InteriorTests.
    private sealed class RoomWorld
    {
        public FakeClock Clock { get; } = new();
        public MemoryStore Store { get; } = new();
        public FarmService Farm { get; }
        public string Token { get; private set; } = "";

        public RoomWorld(double hour, int day = 1, int coins = 30,
            Dictionary<string, int>? items = null, Dictionary<string, QuestProgress>? quests = null)
        {
            var now = Clock.GetUtcNow().ToUnixTimeMilliseconds();
            // The world started long enough ago that today is day `day` and the clock reads
            // `hour` right now.
            var elapsed = ((day - 1) * WorldClock.DaySeconds + hour / 24.0 * WorldClock.DaySeconds) * 1000;
            var profile = ProfileData.Create("Iris", now);
            if (items is not null) profile = profile with { Items = items };
            if (quests is not null) profile = profile with { Quests = quests };
            Store.Save(new FarmData
            {
                Coins = coins,
                WorldStartUnixMs = now - (long)elapsed,
                Profiles = new Dictionary<string, ProfileData>(StringComparer.Ordinal) { ["Iris"] = profile }
            }.Normalize(now));
            Farm = new FarmService(Clock, Store, 1);
            Token = TestWorld.Good(Farm.Join(new JoinRequest { name = "Iris" })).token;
        }

        public FarmSnapshot Snapshot() => TestWorld.Good(Farm.GetFarm(Token));

        public ActionReply Act(string action, Action<FarmAction>? configure = null)
        {
            var command = new FarmAction { commandId = Guid.NewGuid().ToString(), action = action };
            configure?.Invoke(command);
            return TestWorld.Good(Farm.Act(Token, command));
        }

        public void Walk(float x, float z)
        {
            for (var step = 0; step < 400; step++)
            {
                var player = Snapshot().players.Single();
                double dx = x - player.x, dz = z - player.z;
                var distance = Math.Sqrt(dx * dx + dz * dz);
                if (distance < 0.01) return;
                Clock.Advance(Math.Min(0.25, distance / 20.0));
                TestWorld.Good(Farm.Move(Token, new MoveRequest
                {
                    x = (float)(dx / distance), z = (float)(dz / distance)
                }));
            }
            var last = Snapshot().players.Single();
            Assert.Fail("Could not reach " + x + "," + z + " (at " + last.x + "," + last.z + ").");
        }

        public NpcSnapshot Npc(string id) => Snapshot().npcs.Single(npc => npc.id == id);
    }

    // ---- shop hours: the open-world market stall ----

    [Fact]
    public void MarketStallKeepsFarmerHours()
    {
        // 20:30 — shut for the night, an hour after closing.
        var late = new RoomWorld(hour: 20.5);
        late.Walk(FarmRules.MarketX + 1f, FarmRules.MarketZ);
        var refused = late.Act("buySeeds");
        Assert.False(refused.ok);
        Assert.Contains("closed", refused.message);

        // 10:00 — the stall trades; coins pay for the seed.
        var day = new RoomWorld(hour: 10.0);
        day.Walk(FarmRules.MarketX + 1f, FarmRules.MarketZ);
        var sold = day.Act("buySeeds");
        Assert.True(sold.ok, sold.message);
        Assert.Equal(30 - FarmRules.SeedPrice, sold.farm.coins);
    }

    [Fact]
    public void MarketRefusesLastSaleAtClosingMinute()
    {
        // 19:00 exactly is closed: the window is [07:00, 19:00).
        var boundary = new RoomWorld(hour: 19.0);
        boundary.Walk(FarmRules.MarketX + 1f, FarmRules.MarketZ);
        Assert.False(boundary.Act("buySeeds").ok);
    }

    // ---- shop hours: the store counter inside the trade room ----

    [Fact]
    public void StoreCounterKeepsRoomHours()
    {
        // Inside the shop while the doors are open, buying is fine.
        var day = new RoomWorld(hour: 12.0, coins: 40,
            items: new Dictionary<string, int> { ["wood"] = 4 });
        day.Walk(InteriorCatalog.Find("shop")!.DoorX, InteriorCatalog.Find("shop")!.DoorZ);
        var entered = day.Act("enter", command => command.interiorId = "shop");
        Assert.True(entered.ok, entered.message);
        // Walk from the door to the counter: the room base is 400 + 2*26, counter is at (0,-2).
        day.Walk(InteriorCatalog.Offset + 2 * InteriorCatalog.Spacing,
            InteriorCatalog.FixtureZ(InteriorCatalog.Find("shop")!,
                InteriorCatalog.Find("shop")!.Fixtures.First(fixture => fixture.Id == "counter")));
        Assert.True(day.Act("sellItem", command => command.item = "wood").ok);

        // Pinned before opening: the room itself refuses entry, and no counter can be reached.
        var early = new RoomWorld(hour: 6.0);
        early.Walk(InteriorCatalog.Find("shop")!.DoorX, InteriorCatalog.Find("shop")!.DoorZ);
        var refused = early.Act("enter", command => command.interiorId = "shop");
        Assert.False(refused.ok);
    }

    // ---- job shifts at the city office ----

    [Fact]
    public void OfficeShiftsRunWithinTheirWindow()
    {
        // 17:30 — the room is technically open until 18:00, but the shift roster is closed.
        var evening = new RoomWorld(hour: 17.5);
        // The office tower POI sits at (60,-57) and accepts walk-in shifts.
        evening.Walk(GameWorld.Point("office").X, GameWorld.Point("office").Z - 1.5f);
        var refused = evening.Act("work");
        Assert.False(refused.ok);
        Assert.Contains("17:00", refused.message);

        // 10:00 — the roster is open and a shift pays.
        var day = new RoomWorld(hour: 10.0);
        day.Walk(GameWorld.Point("office").X, GameWorld.Point("office").Z - 1.5f);
        var shift = day.Act("work");
        Assert.True(shift.ok, shift.message);

        // One shift at a time: the second clocks nothing but the cooldown message.
        Assert.Contains("roster", day.Act("work").message);
    }

    // ---- villager posts and postures ----

    [Fact]
    public void VillagersFollowTheirDaySchedule()
    {
        var noon = new RoomWorld(hour: 12.0);

        var mira = noon.Npc("mira");
        Assert.Equal(-10f, mira.x);
        Assert.Equal(29f, mira.z);
        Assert.Equal("working", mira.posture);
        Assert.Equal("Tending the hedgerows", mira.activity);

        // The steward is at the board, offering today's chore.
        var odo = noon.Npc(Rhythm.StewardId);
        Assert.Equal(5f, odo.x);
        Assert.True(odo.hasQuest);
        Assert.Equal(Rhythm.DailyQuestId(1), odo.questId);
    }

    [Fact]
    public void VillagersSleepAfterTheDayEnds()
    {
        var night = new RoomWorld(hour: 23.0);

        var mira = night.Npc("mira");
        Assert.Equal("asleep", mira.posture);
        Assert.Equal(-6.6f, mira.x);
        // Nobody keeps a full day at one spot: the sleep post differs from the day post.
        Assert.NotEqual(-10f, mira.x);

        // Bran does not mirror Mira's timetable; his own blocks hold.
        var bran = night.Npc("bran");
        Assert.Equal("asleep", bran.posture);
    }

    [Fact]
    public void SleepersStayInBedPastMidnight()
    {
        // The night block runs 21..31; before the wrap fix hours 0-7 matched nothing and Mira
        // was back at her hedgerow post in the dark.
        var small = new RoomWorld(hour: 2.0);
        var mira = small.Npc("mira");
        Assert.Equal("asleep", mira.posture);
        Assert.Equal(-6.6f, mira.x);
        Assert.Equal(5.6f, mira.z);
    }

    [Fact]
    public void VillagersWalkToTheirNextPost()
    {
        // Just after seven Mira is on the road from the cottage to the hedgerows.
        var commute = new RoomWorld(hour: 7.05);
        var walking = commute.Npc("mira");
        Assert.Equal(Rhythm.Walking, walking.posture);
        Assert.InRange(walking.x, -10f, -6.6f);
        Assert.InRange(walking.z, 5.6f, 29f);
        Assert.NotEqual(-10f, walking.x);

        // Half an hour later she has arrived and is at work.
        var later = new RoomWorld(hour: 7.5);
        var working = later.Npc("mira");
        Assert.Equal("working", working.posture);
        Assert.Equal(-10f, working.x);
        Assert.Equal(29f, working.z);
    }

    [Fact]
    public void WalkingVillagersMoveBetweenSnapshots()
    {
        var commute = new RoomWorld(hour: 7.02);
        var first = commute.Npc("mira");
        commute.Clock.Advance(2.0);
        var second = commute.Npc("mira");
        Assert.Equal(Rhythm.Walking, second.posture);
        Assert.True(second.z > first.z, "Mira should be further along the road two seconds later.");
    }

    [Fact]
    public void SnapshotStagesEveryVillager()
    {
        var world = new RoomWorld(hour: 15.0);
        foreach (var npc in world.Snapshot().npcs)
        {
            Assert.False(string.IsNullOrEmpty(npc.posture), npc.id + " has no posture.");
            Assert.False(string.IsNullOrEmpty(npc.activity), npc.id + " has no activity.");
        }
    }

    // ---- the chore board rotation ----

    [Fact]
    public void ChoreBoardRotatesEveryDay()
    {
        Assert.Equal("dailyChore1", Rhythm.DailyQuestId(1));
        Assert.Equal("dailyChore2", Rhythm.DailyQuestId(2));
        Assert.Equal("dailyChore3", Rhythm.DailyQuestId(3));
        // The cycle repeats every three days.
        Assert.Equal(Rhythm.DailyQuestId(1), Rhythm.DailyQuestId(4));
        Assert.Equal(Rhythm.DailyQuestId(2), Rhythm.DailyQuestId(5));
    }

    [Fact]
    public void OnlyTodaysChoreCanBeAccepted()
    {
        // Day 2 puts the fiber chore on the board.
        var world = new RoomWorld(hour: 9.0, day: 2);
        Assert.Equal(Rhythm.DailyQuestId(2), world.Npc(Rhythm.StewardId).questId);

        world.Walk(world.Npc(Rhythm.StewardId).x, world.Npc(Rhythm.StewardId).z);

        // Yesterday's berries are off the board.
        var stale = world.Act("acceptQuest", command => command.questId = Rhythm.DailyQuestId(1));
        Assert.False(stale.ok);
        Assert.Contains("swaps chores", stale.message);

        var today = world.Act("acceptQuest", command => command.questId = Rhythm.DailyQuestId(2));
        Assert.True(today.ok, today.message);
    }

    [Fact]
    public void StewardPaysOutACompletedChore()
    {
        // Iris arrives with tomorrow's… no: today's chore already gathered and still active.
        var count = new Dictionary<string, int> { ["gather:berry"] = 6 };
        var progress = new Dictionary<string, QuestProgress>(StringComparer.Ordinal)
        {
            [Rhythm.DailyQuestId(1)] = new QuestProgress { Status = QuestStatus.Active, Counts = count }
        };
        var world = new RoomWorld(hour: 11.0, quests: progress);

        var odo = world.Npc(Rhythm.StewardId);
        world.Walk(odo.x, odo.z);

        var turnIn = world.Act("turnInQuest", command => command.questId = Rhythm.DailyQuestId(1));
        Assert.True(turnIn.ok, turnIn.message);
        Assert.Equal(30 + 20, turnIn.farm.coins);
    }

    [Fact]
    public void StaleChoreTurnInStillPaysHonestWork()
    {
        // Accepted yesterday (day 1), finished overnight, rotation moved on: the completed work
        // is still paid, so nobody loses a finished evening.
        var count = new Dictionary<string, int> { ["gather:berry"] = 6 };
        var progress = new Dictionary<string, QuestProgress>(StringComparer.Ordinal)
        {
            [Rhythm.DailyQuestId(1)] = new QuestProgress { Status = QuestStatus.Active, Counts = count }
        };
        var world = new RoomWorld(hour: 9.0, day: 2, quests: progress);

        var odo = world.Npc(Rhythm.StewardId);
        world.Walk(odo.x, odo.z);
        Assert.True(world.Act("turnInQuest", command => command.questId = Rhythm.DailyQuestId(1)).ok);
    }
}
