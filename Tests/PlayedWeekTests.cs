using StorybookFarm.Protocol;
using StorybookFarm.Server;
using Xunit;
using Xunit.Abstractions;

namespace StorybookFarm.Tests;

// A played week: one player on the real server, with real walking time, who does what a player
// does in a day instead of only farming. Mornings: village quests, the chore board and the near
// gathering nodes. Office hours: shifts, with gathering and the beds in the gaps. Evenings: one
// trip out, either the next regional expedition or a wolf hunt in the Whisperwood. Every coin is
// booked to the source that paid it, so the test can check that no source carries the week.
// WeekEconomyTests stays the farm-and-shifts floor; this is the week a player actually plays.
public sealed class PlayedWeekTests
{
    private readonly ITestOutputHelper output;
    public PlayedWeekTests(ITestOutputHelper output) => this.output = output;

    // Land 80+200+450, barn 50+150+400, well 60+180, cottage 120+320, cabin, bicycle, scooter, car.
    public static int WeekOneCosts =>
        new[] { 0, 1, 2 }.Sum(t => FarmUpgrades.NextLandCost(t) ?? 0) +
        new[] { 0, 1, 2 }.Sum(t => FarmUpgrades.NextBarnCost(t) ?? 0) +
        new[] { 0, 1 }.Sum(t => FarmUpgrades.NextWellCost(t) ?? 0) +
        new[] { 0, 1 }.Sum(t => HomeRules.NextCost(t) ?? 0) +
        HomeRules.CabinCost +
        GameWorld.Vehicles.Where(v => v.Id is "bicycle" or "scooter" or "car").Sum(v => v.Price);

    public static int WeekTwoVehicles => GameWorld.Vehicles.Where(v => v.Id is "suv" or "truck").Sum(v => v.Price);

    public sealed record Trip(string QuestId, int Coins, double Seconds, double Meters);

    public sealed class Ledger
    {
        public readonly Dictionary<string, int> Earned = new(StringComparer.Ordinal);
        public readonly Dictionary<string, int> Spent = new(StringComparer.Ordinal);
        public readonly List<Trip> Expeditions = new();
        public readonly List<Trip> Hunts = new();
        // Real seconds spent on each kind of errand, walking included.
        public readonly Dictionary<string, double> Seconds = new(StringComparer.Ordinal);
        public int Collapses, Kills, Shifts, Harvests, QuestsDone;
        public int EndCoins;
        public double? WeekOneReachedDay;
        public int Total => Earned.Values.Sum();
        public int Get(string source) => Earned.TryGetValue(source, out var v) ? v : 0;
        public double Share(string source) => Total == 0 ? 0 : Get(source) / (double)Total;
        // What the player could spend on the farm: coins in hand plus what went on tools and
        // weapons, which a player who only wanted the property would not have bought.
        public int Budget => EndCoins + (Spent.TryGetValue("gear", out var g) ? g : 0);
    }

    private sealed class Bot
    {
        private const string Name = "Bot";
        private readonly TestWorld w;
        private readonly string t;
        private readonly long started;
        public readonly Ledger L = new();
        private readonly HashSet<string> taken = new(StringComparer.Ordinal);
        private readonly HashSet<string> done = new(StringComparer.Ordinal);
        private double lastShift = -999;
        private int lastTripDay = -1;
        private int lastVillageDay = -1;

        // Chain order, with the node each one asks for and the tool that node needs.
        private static readonly (string Quest, int Node, string? Tool)[] Expeditions =
        {
            ("heartwoodForTamsin", 30, "axe"),
            ("clearTheMarshChannel", 35, null),
            ("ironFromDustbreak", 38, "pickaxe"),
            ("theTideflatsHaul", 16, "rod"),
            ("pinesForThePass", 19, "axe"),
            ("lightForTheGrotto", 13, "pickaxe"),
            ("stoneForTheSheepfold", 26, null),
        };

        private static readonly int[] NearNodes = { 27, 0, 1, 2, 3, 4, 5, 6, 7, 8 };
        private static readonly int[] WoodNodes = { 9, 10, 24, 11, 12 };
        private static readonly HashSet<string> Loot = new(StringComparer.Ordinal) { "hide", "relic" };
        private static readonly HashSet<string> Gathered = new(StringComparer.Ordinal)
            { "berry", "fiber", "wood", "stone", "mushroom", "ironOre", "crystal", "fish" };

        public Bot()
        {
            w = new TestWorld(growSeconds: FarmRules.DefaultGrowSeconds);
            t = w.Player(Name).token;
            started = w.Snapshot(t).serverUnixMs;
        }

        public FarmSnapshot Snap() => w.Snapshot(t);
        public double Now() => (Snap().serverUnixMs - started) / 1000.0;
        private PlayerSnapshot Me(FarmSnapshot s) => s.players.Single(p => p.name == Name);
        private WorldTime Time(FarmSnapshot s) => WorldClock.At(s.world.worldStartUnixMs, s.serverUnixMs);
        // The pack and the quest log are not in the farm snapshot; the saved profile holds them.
        private ProfileData Profile() => w.Store.Peek()!.Profiles[Name];
        private int Count(FarmSnapshot _, string item) => Inventory.Count(Profile().Items, item);
        private void Go(float x, float z) => w.Walk(t, x, z, t);
        private void Wait(double seconds) => w.Advance(seconds, t);

        // Every command goes through here so its coins land on one source.
        private ActionReply Do(string source, FarmAction a)
        {
            var before = Snap().coins;
            var reply = w.Act(t, a);
            if (reply.message?.StartsWith("You collapsed") == true) L.Collapses++;
            var delta = Snap().coins - before;
            if (delta > 0) L.Earned[source] = L.Get(source) + delta;
            if (delta < 0) L.Spent[source] = (L.Spent.TryGetValue(source, out var s) ? s : 0) - delta;
            return reply;
        }

        private ActionReply Do(string source, string action, int plot = -1, int node = -1, int enemy = -1,
            string? item = null, string? quest = null, int amount = 0) =>
            Do(source, new FarmAction
            {
                action = action, plotId = plot, nodeId = node, enemyId = enemy, item = item, questId = quest,
                amount = amount
            });

        public void Upkeep()
        {
            var me = Me(Snap());
            if (me.thirst < 35)
            {
                Go(0f, 30f);
                Do("upkeep", "drink");
            }
            if (me.hunger < 30) Do("upkeep", "eatBest");
            me = Me(Snap());
            if ((me.health < 55 || me.injury == "bleeding") && Count(Snap(), "bandage") > 0) Do("upkeep", "heal");
        }

        public void Farm()
        {
            var snap = Snap();
            var anyReady = false;
            foreach (var plot in snap.plots.Where(p => p.id < FarmRules.BasePlotCount))
            {
                var pos = FarmRules.PlotPosition(plot.id);
                if (plot.stage == "ready")
                {
                    Go(pos.X, pos.Z);
                    if (Do("farm", "harvest", plot: plot.id).ok) L.Harvests++;
                    anyReady = true;
                }
                else if (plot.stage == "empty" && plot.richness >= FarmRules.PoorSoil && snap.seeds > 0)
                {
                    Go(pos.X, pos.Z);
                    if (Do("farm", "plant", plot: plot.id).ok) Do("farm", "water", plot: plot.id);
                }
            }
            snap = Snap();
            if (snap.harvest > 0 && (snap.harvest >= 6 || !anyReady) && Rhythm.MarketOpen(Time(snap).Hour))
            {
                Go(FarmRules.MarketX, FarmRules.MarketZ);
                Do("farm", "sell");
                snap = Snap();
                for (var i = snap.seeds; i < 6 && snap.coins >= FarmRules.SeedPrice; i++)
                {
                    if (!Do("seeds", "buySeeds").ok) break;
                    snap = Snap();
                }
            }
        }

        public bool ShiftDue()
        {
            var hour = Time(Snap()).Hour;
            return Rhythm.ShiftOpen(hour) && Now() - lastShift >= 180;
        }

        public void Shift()
        {
            Go(60f, -54f);
            var shift = Do("shifts", "work");
            if (shift.ok)
            {
                L.Shifts++;
                lastShift = Now();
            }
            else Wait(5);
        }

        // Sell what the pack holds at the stall, keep a few things to eat, tools and medicine.
        public void Sell()
        {
            var snap = Snap();
            if (!Rhythm.MarketOpen(Time(snap).Hour)) return;
            Go(FarmRules.MarketX, FarmRules.MarketZ);
            foreach (var id in Profile().Items.Keys.ToArray())
            {
                if (!ItemCatalog.Exists(id)) continue;
                var def = ItemCatalog.Get(id);
                if (def.Category is "tool" or "weapon" or "armor" or "medical" or "part" || def.Value == 0) continue;
                var keep = def.Category == "food" ? 3 : 0;
                var count = Count(Snap(), id) - keep;
                if (count <= 0) continue;
                var source = Loot.Contains(id) ? "combat" : Gathered.Contains(id) ? "gathering" : "quests";
                Do(source, "sellItem", item: id, amount: count);
            }
            Gear();
        }

        // The tools a week needs, bought only with a cushion left for seeds.
        private void Gear()
        {
            void Buy(string id, bool equip = false)
            {
                if (Count(Snap(), id) > 0) return;
                if (Snap().coins < ItemCatalog.Get(id).Value + 40) return;
                if (Do("gear", "buyItem", item: id).ok && equip) Do("gear", "equip", item: id);
            }
            Buy("axe");
            Buy("sword", equip: true);
            if (done.Contains("clearTheMarshChannel")) Buy("pickaxe");
            if (Count(Snap(), "sword") > 0)
                while (Count(Snap(), "bandage") < 4 && Snap().coins >= 5 + 40)
                    if (!Do("medicine", "buyItem", item: "bandage").ok) break;
        }

        public void GatherNear(double seconds)
        {
            var until = Now() + seconds;
            var snap = Snap();
            var me = Me(snap);
            foreach (var id in NearNodes.OrderBy(id => Dist(me.x, me.z, GameWorld.Node(id))))
            {
                if (Now() > until) break;
                if (!Gather(id)) continue;
            }
        }

        private static double Dist(float x, float z, GatherNodeDef n) => GameWorld.Distance(x, z, n.X, n.Z);

        private bool Gather(int id)
        {
            var node = Snap().nodes.First(n => n.id == id);
            var def = GameWorld.Node(id);
            if (!node.ready) return false;
            if (def.Tool is "tree" && Count(Snap(), "axe") == 0) return false;
            if (def.Tool is "ore" && Count(Snap(), "pickaxe") == 0) return false;
            if (def.Tool is "fish" && Count(Snap(), "rod") == 0) return false;
            var profile = Profile();
            if (ProfileRules.CarryWeight(profile) > ProfileRules.Capacity(profile) - 3) return false;
            Go(def.X, def.Z);
            return Do("gathering", "gather", node: id).ok;
        }

        // Walk to where the villager stands right now, which moves with their day.
        private ActionReply? Talk(string npcId, string action, string quest)
        {
            var npc = NpcCatalog.Find(npcId);
            if (npc is null) return null;
            ActionReply? reply = null;
            for (var attempt = 0; attempt < 3; attempt++)
            {
                var post = Rhythm.Stage(npc, Time(Snap()));
                if (Math.Abs(post.X) > 290 || Math.Abs(post.Z) > 290) return null;
                Go(post.X, post.Z);
                reply = Do("quests", action, quest: quest);
                if (reply.ok) return reply;
                if (!reply.message.StartsWith("Find") && !reply.message.StartsWith("Return")) return reply;
            }
            return reply;
        }

        private bool Ready(string quest)
        {
            var quests = Profile().Quests;
            return quests is not null && quests.TryGetValue(quest, out var p) && p is not null &&
                   p.Status == QuestStatus.Active && QuestRules.IsComplete(QuestCatalog.Find(quest)!, p);
        }

        private void Accept(string quest)
        {
            if (taken.Contains(quest) || done.Contains(quest)) return;
            var def = QuestCatalog.Find(quest)!;
            if (Talk(def.GiverId, "acceptQuest", quest)?.ok == true) taken.Add(quest);
        }

        private bool TurnIn(string quest)
        {
            if (!taken.Contains(quest) || !Ready(quest)) return false;
            var def = QuestCatalog.Find(quest)!;
            if (Talk(def.GiverId, "turnInQuest", quest)?.ok != true) return false;
            taken.Remove(quest);
            if (!def.Daily) done.Add(quest);
            L.QuestsDone++;
            return true;
        }

        // Once a day: hand in what is finished, take what the village offers.
        public void Village()
        {
            var time = Time(Snap());
            if (lastVillageDay == time.Day) return;
            lastVillageDay = time.Day;
            foreach (var q in taken.ToArray()) TurnIn(q);
            // Yesterday's chore, if unfinished, is dropped from the bot's list; the board rotates.
            foreach (var q in taken.Where(q => QuestCatalog.Find(q)!.Daily).ToArray()) taken.Remove(q);
            Accept("herbsForMira");
            if (done.Contains("herbsForMira")) Accept("aDaysWork");
            Accept(Rhythm.DailyQuestId(time.Day + 1));
        }

        public void TurnInVillage()
        {
            foreach (var q in taken.Where(q => QuestCatalog.Find(q)!.GiverId is "mira" or "holt" or Rhythm.StewardId).ToArray())
                TurnIn(q);
        }

        public bool TripDue()
        {
            var time = Time(Snap());
            return time.Hour >= 17 && time.Hour < 20 && lastTripDay != time.Day;
        }

        public void Trip()
        {
            var time = Time(Snap());
            lastTripDay = time.Day;
            var next = Expeditions.FirstOrDefault(e => !done.Contains(e.Quest) && Offered(e.Quest) &&
                                                       (e.Tool is null || Count(Snap(), e.Tool) > 0));
            if (next.Quest is not null && (time.Day % 2 == 0 || Count(Snap(), "sword") == 0)) Expedition(next);
            else if (Count(Snap(), "sword") > 0 && Count(Snap(), "bandage") >= 2) Hunt();
            else if (next.Quest is not null) Expedition(next);
        }

        private bool Offered(string quest)
        {
            var pre = QuestCatalog.Find(quest)!.PrerequisiteId;
            return pre is null || done.Contains(pre);
        }

        private void Expedition((string Quest, int Node, string? Tool) e)
        {
            var start = Now();
            var me = Me(Snap());
            double meters = 0;
            var giver = NpcCatalog.Find(QuestCatalog.Find(e.Quest)!.GiverId)!;
            var node = GameWorld.Node(e.Node);
            meters += GameWorld.Distance(me.x, me.z, giver.X, giver.Z) * 2;
            var coinsBefore = L.Get("quests");
            Accept(e.Quest);
            if (!taken.Contains(e.Quest)) return;
            for (var i = 0; i < 40 && !Ready(e.Quest); i++)
            {
                Upkeep();
                if (!Gather(e.Node)) Wait(10);
            }
            TurnIn(e.Quest);
            Go(0f, 0f);
            L.Expeditions.Add(new Trip(e.Quest, L.Get("quests") - coinsBefore, Now() - start, meters));
        }

        private void Hunt()
        {
            var start = Now();
            var kills = L.Kills;
            var paid = L.Get("combat");
            try { HuntOnce(); }
            finally
            {
                L.Hunts.Add(new Trip("wolves x" + (L.Kills - kills), L.Get("combat") - paid, Now() - start, 0));
            }
        }

        private void HuntOnce()
        {
            Accept("wolvesAtTheEdge");
            Go(-170f, -86f);
            for (var round = 0; round < 2; round++)
            {
                foreach (var id in new[] { 0, 1 })
                {
                    if (!Fight(id)) { TurnIn("wolvesAtTheEdge"); Go(0f, 0f); return; }
                }
                foreach (var n in WoodNodes) Gather(n);
                // Wait for the pack to come back, but not past the evening.
                for (var i = 0; i < 12 && !Snap().enemies.First(e => e.id == 0).alive; i++) Wait(10);
            }
            TurnIn("wolvesAtTheEdge");
            Go(0f, 0f);
        }

        private bool Fight(int id)
        {
            for (var swing = 0; swing < 30; swing++)
            {
                var e = Snap().enemies.First(x => x.id == id);
                if (!e.alive) return true;
                var me = Me(Snap());
                if (me.health < 40 || me.injury == "bleeding")
                {
                    if (Count(Snap(), "bandage") == 0) return false;
                    Do("upkeep", "heal");
                    continue;
                }
                if (GameWorld.Distance(me.x, me.z, e.x, e.z) > GameWorld.Enemy(id).Radius + 1.5f) Go(e.x, e.z);
                var reply = Do("combat", "attack", enemy: id);
                if (reply.ok && reply.message.StartsWith("Defeated")) { L.Kills++; return true; }
                if (!reply.ok) Wait(1);
            }
            return true;
        }

        public void Idle() => Wait(5);
        public WorldTime Clock() => Time(Snap());

        public void Track(double budgetGoal)
        {
            if (L.WeekOneReachedDay is not null) return;
            var budget = Snap().coins + (L.Spent.TryGetValue("gear", out var g) ? g : 0);
            if (budget >= budgetGoal) L.WeekOneReachedDay = Now() / WorldClock.DaySeconds;
        }

        public void Finish() => L.EndCoins = Snap().coins;
    }

    public static Ledger PlayWeek(int days = 7, ITestOutputHelper? log = null)
    {
        var bot = new Bot();
        var end = days * WorldClock.DaySeconds;
        void Timed(string kind, Action act)
        {
            var from = bot.Now();
            act();
            bot.L.Seconds[kind] = (bot.L.Seconds.TryGetValue(kind, out var s) ? s : 0) + bot.Now() - from;
        }
        while (bot.Now() < end)
        {
            Timed("upkeep", bot.Upkeep);
            Timed("farm", bot.Farm);
            var hour = bot.Clock().Hour;
            if (hour >= 6 && hour < 8) Timed("quests", bot.Village);
            if (bot.ShiftDue()) Timed("shifts", bot.Shift);
            else if (bot.TripDue()) Timed("trips", bot.Trip);
            else if (hour >= 6 && hour < 19)
            {
                Timed("gathering", () => bot.GatherNear(60));
                Timed("quests", bot.TurnInVillage);
                Timed("selling", bot.Sell);
                Timed("idle", bot.Idle);
            }
            else Timed("idle", bot.Idle);
            bot.Track(WeekOneCosts);
        }
        bot.Finish();
        var l = bot.L;
        log?.WriteLine($"days={days} earned={l.Total} endCoins={l.EndCoins} budget={l.Budget} " +
                       $"weekOneCosts={WeekOneCosts} reachedDay={l.WeekOneReachedDay:F2} collapses={l.Collapses}");
        log?.WriteLine($"shifts={l.Shifts} harvests={l.Harvests} kills={l.Kills} quests={l.QuestsDone}");
        foreach (var pair in l.Earned.OrderByDescending(p => p.Value))
            log?.WriteLine($"  earned {pair.Key,-10} {pair.Value,6} ({l.Share(pair.Key):P0})");
        foreach (var pair in l.Spent.OrderByDescending(p => p.Value))
            log?.WriteLine($"  spent  {pair.Key,-10} {pair.Value,6}");
        foreach (var pair in l.Seconds.OrderByDescending(p => p.Value))
            log?.WriteLine($"  time   {pair.Key,-10} {pair.Value / 60,6:F1} min");
        foreach (var trip in l.Hunts)
            log?.WriteLine($"  hunt {trip.QuestId,-22} coins={trip.Coins,4} seconds={trip.Seconds,5:F0} " +
                           $"perMin={trip.Coins / Math.Max(1, trip.Seconds) * 60:F1}");
        foreach (var trip in l.Expeditions)
            log?.WriteLine($"  trip {trip.QuestId,-22} coins={trip.Coins,4} seconds={trip.Seconds,5:F0} " +
                           $"perMin={trip.Coins / Math.Max(1, trip.Seconds) * 60:F1}");
        return l;
    }

    [Fact]
    public void A_played_week_pays_from_every_source_and_reaches_the_week_one_property()
    {
        var week = PlayWeek(7, output);
        Assert.Equal(0, week.Collapses);
        Assert.True(week.Kills > 0 && week.QuestsDone > 0 && week.Expeditions.Count > 0);

        // Every source pays something and none carries more than half the week.
        foreach (var source in new[] { "farm", "gathering", "shifts", "quests", "combat" })
            Assert.True(week.Get(source) > 0, source + " paid nothing");
        Assert.All(week.Earned, pair => Assert.True(week.Share(pair.Key) <= .5,
            $"{pair.Key} paid {week.Share(pair.Key):P0} of the week"));

        // The week-one property (land, barn, well, cottage, cabin, bicycle, scooter, car) is
        // reachable inside the week but not in its first half; the SUV and truck are week two.
        Assert.NotNull(week.WeekOneReachedDay);
        Assert.InRange(week.WeekOneReachedDay!.Value, 3.5, 6.5);
        Assert.True(week.Budget < WeekOneCosts + WeekTwoVehicles,
            $"budget {week.Budget} already covers the week-two vehicles");

        // A hunt pays for the bandages it uses, twice over.
        var medicine = week.Spent.TryGetValue("medicine", out var m) ? m : 0;
        Assert.True(week.Get("combat") >= 2 * medicine, $"combat {week.Get("combat")} against bandages {medicine}");

        // An expedition pays at least what the office pays for the same minutes (a 22-coin
        // base shift per 2-minute roster) and not more than three times that.
        var shiftPerMinute = 22 / (GameRules.WorkCooldownMs / 60_000.0);
        Assert.All(week.Expeditions, trip =>
            Assert.InRange(trip.Coins / (trip.Seconds / 60), shiftPerMinute, 3 * shiftPerMinute));
    }
}
