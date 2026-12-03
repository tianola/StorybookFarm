using System;
using NUnit.Framework;
using StorybookFarm.Protocol;
using UnityEngine;

namespace StorybookFarm.Client.Tests
{
    public sealed class ClientLogicTests
    {
        private static FarmSnapshot Farm(long revision = 1, long time = 100000)
        {
            return new FarmSnapshot
            {
                revision = revision, serverUnixMs = time, coins = 30, seeds = 6, harvest = 0,
                plots = new[] {
                    new PlotSnapshot { id = 1, x = 0, z = 0, stage = "empty" },
                    new PlotSnapshot { id = 2, x = 3, z = 0, stage = "planted" }
                },
                players = new[] { new PlayerSnapshot { id = "me", x = 0, z = -8 } }
            };
        }

        [Test] public void SelectionChoosesNearestBedNotArrayOrder()
        {
            var selected = FarmRules.SelectPlot(Farm(), new Vector2(2.8f, 0));
            Assert.That(selected, Is.Not.Null);
            Assert.That(selected.id, Is.EqualTo(2));
        }

        [Test] public void FarmFocusUsesServerAddedPlotsWithoutFixedArrayAssumptions()
        {
            var farm = Farm();
            Array.Resize(ref farm.plots, farm.plots.Length + 1);
            farm.plots[2] = new PlotSnapshot { id = 6, x = 6, z = 3, stage = "empty" };
            var selected = FarmRules.SelectPlot(farm, new Vector2(6, 3));
            Assert.That(selected, Is.Not.Null);
            Assert.That(selected.id, Is.EqualTo(6));
            Assert.That(FarmRules.ContextAction(farm, new Vector2(6, 3), true), Is.EqualTo("plant"));
        }

        [Test] public void SelectionTieUsesStablePlotId()
        {
            var farm = Farm();
            Array.Reverse(farm.plots);
            var selected = FarmRules.SelectPlot(farm, new Vector2(1.5f, 0));
            Assert.That(selected, Is.Not.Null);
            Assert.That(selected.id, Is.EqualTo(1));
        }

        [TestCase(0, -2.6f, true)]
        [TestCase(0, -2.61f, false)]
        [TestCase(0, -8, false)]
        public void PlotRangeIncludesBoundaryOnly(float x, float z, bool expected)
        {
            Assert.That(FarmRules.SelectPlot(Farm(), new Vector2(x, z)) != null, Is.EqualTo(expected));
        }

        [TestCase("empty", "plant")]
        [TestCase("planted", "water")]
        [TestCase("watered", null)]
        [TestCase("ready", "harvest")]
        public void ContextActionUsesServerStage(string stage, string expected)
        {
            var farm = Farm(); farm.plots[0].stage = stage;
            Assert.That(FarmRules.ContextAction(farm, Vector2.zero, true), Is.EqualTo(expected));
        }

        [Test] public void DisconnectedOrDistantPlayerCannotAct()
        {
            Assert.That(FarmRules.ContextAction(Farm(), Vector2.zero, false), Is.Null);
            Assert.That(FarmRules.ContextAction(Farm(), new Vector2(0, -8), true), Is.Null);
        }

        // Tired ground changes the one context action from sowing to feeding, but only when
        // there is a crate to feed it with — otherwise the prompt would offer nothing to do.
        [TestCase(20, 2, "tend")]
        [TestCase(20, 0, "plant")]
        [TestCase(80, 2, "plant")]
        public void SpentSoilOffersCompostingBeforeSowing(int richness, int harvest, string expected)
        {
            var farm = Farm();
            farm.harvest = harvest;
            farm.plots[0].richness = richness;
            Assert.That(FarmRules.ContextAction(farm, Vector2.zero, true), Is.EqualTo(expected));
        }

        [Test] public void EmptySeedInventoryDisablesPlant()
        {
            var farm = Farm(); farm.seeds = 0;
            Assert.That(FarmRules.ContextAction(farm, Vector2.zero, true), Is.Null);
        }

        [TestCase(6, -6, true)]
        [TestCase(6, -6.01f, false)]
        public void MarketControlsRespectThreeUnitRadius(float x, float z, bool expected)
        {
            Assert.That(FarmRules.NearMarket(new Vector2(x, z)), Is.EqualTo(expected));
        }

        [Test] public void MarketChecksResourcesConnectionAndRange()
        {
            var farm = Farm(); farm.harvest = 2;
            Assert.That(FarmRules.CanAct(farm, new Vector2(6, -3), true, "sell", -1), Is.True);
            Assert.That(FarmRules.CanAct(farm, new Vector2(6, -3), true, "buySeeds", -1), Is.True);
            farm.coins = 2; farm.harvest = 0;
            Assert.That(FarmRules.CanAct(farm, new Vector2(6, -3), true, "sell", -1), Is.False);
            Assert.That(FarmRules.CanAct(farm, new Vector2(6, -3), true, "buySeeds", -1), Is.False);
            Assert.That(FarmRules.CanAct(Farm(), Vector2.zero, true, "buySeeds", -1), Is.False);
            Assert.That(FarmRules.CanAct(Farm(), new Vector2(6, -3), false, "buySeeds", -1), Is.False);
        }

        [Test] public void ActionCannotTargetADifferentDistantBed()
        {
            Assert.That(FarmRules.CanAct(Farm(), Vector2.zero, true, "water", 2), Is.False);
            Assert.That(FarmRules.CanAct(Farm(), Vector2.zero, true, "plant", 1), Is.True);
        }

        [Test] public void ClockUsesRequestMidpointAndMonotonicElapsedTime()
        {
            var clock = new ServerClock(); clock.Observe(100000, 10, 10.2);
            Assert.That(clock.UnixMs(11.1), Is.EqualTo(101000).Within(1));
            var plot = new PlotSnapshot { stage = "watered", readyAtUnixMs = 160000 };
            Assert.That(clock.SecondsRemaining(plot, 11.1), Is.EqualTo(59));
        }

        [Test] public void CountdownDoesNotPromoteWateredCropLocally()
        {
            var clock = new ServerClock(); clock.Observe(100000, 10, 10);
            var plot = new PlotSnapshot { stage = "watered", readyAtUnixMs = 160000 };
            Assert.That(clock.SecondsRemaining(plot, 20), Is.EqualTo(50));
            Assert.That(clock.SecondsRemaining(plot, 80), Is.Zero);
            Assert.That(plot.stage, Is.EqualTo("watered"));
        }

        [Test] public void SnapshotGateRejectsOldRevisionAndOldSameRevisionTime()
        {
            var store = new SnapshotStore();
            Assert.That(store.Apply(Farm(5, 200000), "me"), Is.True);
            Assert.That(store.Apply(Farm(4, 210000), "me"), Is.False);
            Assert.That(store.Apply(Farm(5, 199000), "me"), Is.False);
            Assert.That(store.Current.serverUnixMs, Is.EqualTo(200000));
            Assert.That(store.Apply(Farm(5, 201000), "me"), Is.True);
        }

        [Test] public void RejoinRebasesTheGateWhenTheWorldRolledBack()
        {
            var store = new SnapshotStore();
            Assert.That(store.Apply(Farm(9, 200000), "me"), Is.True);
            // A restart on a fresh save or the recovered backup answers with a lower revision.
            Assert.That(store.NeedsRebase(3), Is.True, "a join must notice the world moved back");
            Assert.That(store.Apply(Farm(3, 100000), "me"), Is.False,
                "the poll guard still drops older replies while a session is live");
            store.Reset(); // what the join does once it sees the rewind
            Assert.That(store.Apply(Farm(3, 100000), "me"), Is.True, "the rebased session accepts its world");
            Assert.That(store.NeedsRebase(10), Is.False);
            Assert.That(store.Apply(Farm(10, 101000), "me"), Is.True);
        }

        [Test] public void RemoteUpdatesRetainStableIdentityAndRemoveMissingPlayers()
        {
            var store = new SnapshotStore(); var farm = Farm();
            farm.players = new[] { farm.players[0], new PlayerSnapshot { id = "other", x = 2, z = 3, yaw = 10 } };
            Assert.That(store.Apply(farm, "me"), Is.True);
            Assert.That(store.Remotes.ContainsKey("other"), Is.True);
            Assert.That(store.Remotes.ContainsKey("me"), Is.False);
            var remote = store.Remotes["other"];
            var next = Farm(2); next.players = new[] { farm.players[0], new PlayerSnapshot { id = "other", x = 4, z = 3, yaw = 80 } };
            store.Apply(next, "me");
            Assert.That(store.Remotes["other"], Is.SameAs(remote));
            remote.Tick(0.05f);
            Assert.That(remote.Position.x, Is.InRange(2.01f, 3.99f));
            Assert.That(remote.Yaw, Is.InRange(10.01f, 79.99f));
            store.Apply(Farm(3), "me");
            Assert.That(store.Remotes, Is.Empty);
        }

        [Test] public void PredictionNormalizesDiagonalAndClampsWorld()
        {
            var moved = PlayerMotion.Predict(new Vector2(0, -8), new Vector2(1, 1), 1, true);
            Assert.That(Vector2.Distance(moved, new Vector2(0, -8)), Is.EqualTo(3.5f).Within(0.001));
            // Start less than a second's walk from the edge, so the push runs into the wall
            // however wide the valley has grown.
            float edge = WorldBounds.Half - .1f;
            Assert.That(PlayerMotion.Predict(new Vector2(edge, edge), Vector2.one, 1, true), Is.EqualTo(new Vector2(WorldBounds.Half, WorldBounds.Half)));
            Assert.That(PlayerMotion.Predict(new Vector2(-edge, -edge), -Vector2.one, 1, true), Is.EqualTo(new Vector2(-WorldBounds.Half, -WorldBounds.Half)));
        }

        [Test] public void DisabledInputCannotPredictMovement()
        {
            Assert.That(PlayerMotion.Predict(new Vector2(0, -8), Vector2.up, 1, false), Is.EqualTo(new Vector2(0, -8)));
        }

        [Test] public void ReconciliationConvergesWithoutOvershoot()
        {
            var position = PlayerMotion.Reconcile(new Vector2(2, 0), Vector2.zero, 0.05f);
            Assert.That(position.x, Is.InRange(0.01f, 1.99f));
            for (int i = 0; i < 100; i++) position = PlayerMotion.Reconcile(position, Vector2.zero, 0.05f);
            Assert.That(position.magnitude, Is.LessThan(0.001f));
        }

        [Test] public void WireMoveContainsDirectionNotPredictedWorldPosition()
        {
            var request = JsonUtility.FromJson<MoveRequest>(ClientWire.MoveJson(new Vector2(4, -4)));
            Assert.That(request.x, Is.EqualTo(0.7071068f).Within(0.0001));
            Assert.That(request.z, Is.EqualTo(-0.7071068f).Within(0.0001));
            var idle = JsonUtility.FromJson<MoveRequest>(ClientWire.MoveJson(Vector2.zero));
            Assert.That(idle.x, Is.Zero); Assert.That(idle.z, Is.Zero);
        }

        [Test] public void EconomicCommandRetainsIdWhenSerializedAgain()
        {
            var action = ClientWire.CreateAction("plant", 2);
            Assert.That(action, Is.Not.Null);
            Assert.That(Guid.TryParse(action.commandId, out _), Is.True);
            var copy = JsonUtility.FromJson<FarmAction>(JsonUtility.ToJson(action));
            Assert.That(copy.commandId, Is.EqualTo(action.commandId));
            Assert.That(copy.action, Is.EqualTo("plant")); Assert.That(copy.plotId, Is.EqualTo(2));
            Assert.That(ClientWire.CreateAction("plant", 2).commandId, Is.Not.EqualTo(action.commandId));
        }

        [Test] public void TouchStickIgnoresOtherFingerIncludingItsRelease()
        {
            var stick = new PointerStick();
            Assert.That(stick.Begin(10), Is.True);
            Assert.That(stick.Begin(11), Is.False);
            stick.Drag(10, new Vector2(2, 0));
            Assert.That(stick.Axes, Is.EqualTo(Vector2.right));
            stick.Drag(11, Vector2.down); stick.End(11);
            Assert.That(stick.Axes, Is.EqualTo(Vector2.right));
            stick.End(10); Assert.That(stick.Axes, Is.EqualTo(Vector2.zero));
            Assert.That(stick.Begin(11), Is.True);
        }
    }
}
