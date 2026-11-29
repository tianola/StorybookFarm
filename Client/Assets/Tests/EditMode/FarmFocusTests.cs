using System;
using NUnit.Framework;
using StorybookFarm.Protocol;
using UnityEngine;

namespace StorybookFarm.Client.Tests
{
    // Covers the pure logic introduced for the resume pass: nearest-target action
    // choice (plot vs market), range gating, HUD text derived from the server clock,
    // input gating (typing / failure phases) and retry affordances.
    public sealed class FarmFocusTests
    {
        private static FarmSnapshot Farm(long revision = 1, long time = 100000,
            int coins = 30, int seeds = 6, int harvest = 0)
        {
            return new FarmSnapshot
            {
                revision = revision, serverUnixMs = time, coins = coins, seeds = seeds, harvest = harvest,
                plots = new[] {
                    new PlotSnapshot { id = 0, x = -3, z = 0, stage = "empty" },
                    new PlotSnapshot { id = 1, x = 0, z = 0, stage = "planted" },
                    new PlotSnapshot { id = 2, x = 3, z = 0, stage = "watered", readyAtUnixMs = time + 45000 },
                    new PlotSnapshot { id = 3, x = -3, z = 3, stage = "ready" },
                    new PlotSnapshot { id = 4, x = 0, z = 3, stage = "empty" },
                    new PlotSnapshot { id = 5, x = 3, z = 3, stage = "empty" }
                },
                players = new[] { new PlayerSnapshot { id = "me", x = 0, z = -8 } }
            };
        }

        [Test]
        public void ResolvePrefersPlotWhenPlotIsCloser()
        {
            // Plot 2 sits at (3,0): distance ~1.44 from the probe point; market (6,-3) is ~2.84 away but still inside 3.
            var focus = FocusResolver.Resolve(Farm(), new Vector2(4.2f, -0.8f), true);
            Assert.That(focus, Is.Not.Null);
            Assert.That(focus.isMarket, Is.False);
            Assert.That(focus.plotId, Is.EqualTo(2));
        }

        [Test]
        public void ResolvePrefersMarketWhenMarketIsCloser()
        {
            var focus = FocusResolver.Resolve(Farm(), new Vector2(6, -2), true);
            Assert.That(focus, Is.Not.Null);
            Assert.That(focus.isMarket, Is.True);
            Assert.That(focus.plotId, Is.EqualTo(-1));
        }

        [TestCase(0, -2.6f, 1)]  // exactly on the plot boundary still resolves the plot
        [TestCase(6, 0, -1)]     // exactly on the market boundary resolves the market
        public void ResolveKeepsInclusiveRanges(float x, float z, int expectedPlotId)
        {
            var focus = FocusResolver.Resolve(Farm(), new Vector2(x, z), true);
            Assert.That(focus, Is.Not.Null);
            Assert.That(focus.plotId, Is.EqualTo(expectedPlotId));
        }

        [Test]
        public void ResolveIsNullOutOfRangeOrDisconnected()
        {
            Assert.That(FocusResolver.Resolve(Farm(), new Vector2(0, -8), true), Is.Null);
            Assert.That(FocusResolver.Resolve(Farm(), Vector2.zero, false), Is.Null);
            Assert.That(FocusResolver.Resolve(null, Vector2.zero, true), Is.Null);
        }

        [TestCase(1, 0, 0, "planted", "water")]
        [TestCase(2, 3, 0, "watered", null)]   // growing: no context action, only a countdown
        [TestCase(3, -3, 3, "ready", "harvest")]
        public void PlotFocusCarriesContextAction(int expectedId, float x, float z, string stage, string expectedAction)
        {
            var focus = FocusResolver.Resolve(Farm(), new Vector2(x, z), true);
            Assert.That(focus.plotId, Is.EqualTo(expectedId));
            Assert.That(focus.stage, Is.EqualTo(stage));
            Assert.That(focus.Primary?.action, Is.EqualTo(expectedAction));
        }

        [Test]
        public void EmptyPlotOnlyRecommendsPlantWhenSeedsRemain()
        {
            var focus = FocusResolver.Resolve(Farm(), new Vector2(-3, 0), true);
            Assert.That(focus.Primary?.action, Is.EqualTo("plant"));
            Assert.That(FocusResolver.Resolve(Farm(seeds: 0), new Vector2(-3, 0), true).Primary, Is.Null);
        }

        [Test]
        public void MarketFocusRecommendsSellThenBuyThenSellGoods()
        {
            Assert.That(FocusResolver.Resolve(Farm(harvest: 2), new Vector2(6, -2), true).Primary.action, Is.EqualTo("sell"));
            Assert.That(FocusResolver.Resolve(Farm(harvest: 0, coins: 30), new Vector2(6, -2), true).Primary.action, Is.EqualTo("buySeeds"));
            // With no harvest and no seed money the stall still offers selling your pack and robbing it.
            var broke = FocusResolver.Resolve(Farm(harvest: 0, coins: 2), new Vector2(6, -2), true);
            Assert.That(broke.Primary.action, Is.EqualTo("sellAll"));
            Assert.That(broke.actions.Exists(a => a.action == "rob"), Is.True);
        }

        [TestCase(0, "")]
        [TestCase(-3, "")]
        [TestCase(59, "0:59")]
        [TestCase(60, "1:00")]
        [TestCase(65, "1:05")]
        [TestCase(3600, "60:00")]
        public void CountdownFormatsClockTime(int seconds, string expected)
        {
            Assert.That(HudText.Countdown(seconds), Is.EqualTo(expected));
        }

        [Test]
        public void CountdownUsesServerClockNotWallEstimates()
        {
            var clock = new ServerClock();
            clock.Observe(100000, 20, 20);                 // server is 80s ahead of monotonic time 0
            var watered = Farm().plots[2];                 // readyAt = 145000
            Assert.That(clock.SecondsRemaining(watered, 25), Is.EqualTo(40));
            Assert.That(HudText.Countdown(clock.SecondsRemaining(watered, 25)), Is.EqualTo("0:40"));
        }

        [Test]
        public void TargetLabelsNameBedOrMarketOrNothing()
        {
            Assert.That(HudText.Target(null), Is.EqualTo("No target"));
            var plot = FocusResolver.Resolve(Farm(), new Vector2(0, 0), true);
            Assert.That(HudText.Target(plot), Is.EqualTo("Bed 2 (planted)"));
            var market = FocusResolver.Resolve(Farm(), new Vector2(6, -2), true);
            Assert.That(HudText.Target(market), Is.EqualTo("Market stall  ·  Y Browse"));
        }

        [Test]
        public void WildlifeOffersCoaxOnlyWhileTheAnimalWillStandForIt()
        {
            var farm = Farm();
            farm.wildlife = new[]
            {
                new WildlifeSnapshot
                {
                    id = 3, kind = "hen", name = "Speckled hen", x = 20, z = 0,
                    gift = "egg", ready = true, posture = "grazing"
                }
            };
            // Within reach and calm: the verb says what you get.
            var near = FocusResolver.Resolve(farm, new Vector2(19, 0), true);
            Assert.That(near.title, Is.EqualTo("Speckled hen"));
            Assert.That(near.Primary.action, Is.EqualTo("coax"));
            Assert.That(near.Primary.animalId, Is.EqualTo(3));
            // Without a content payload loaded the item id is its own label.
            Assert.That(near.Primary.label, Is.EqualTo("Take the egg"));

            // A few steps away the prompt is the thing to do about it.
            var walking = FocusResolver.Resolve(farm, new Vector2(16, 0), true);
            Assert.That(walking.Primary.label, Is.EqualTo("Stand still"));

            // Startled, or with nothing to give, the animal is named but offers nothing.
            farm.wildlife[0].startled = true;
            var spooked = FocusResolver.Resolve(farm, new Vector2(19, 0), true);
            Assert.That(spooked.title, Is.EqualTo("Speckled hen (keeping its distance)"));
            Assert.That(spooked.Primary.label, Is.EqualTo("Stand still"));
            farm.wildlife[0].startled = false;
            farm.wildlife[0].ready = false;
            var spent = FocusResolver.Resolve(farm, new Vector2(19, 0), true);
            Assert.That(spent.title, Is.EqualTo("Speckled hen (nothing to spare yet)"));
            Assert.That(spent.Primary, Is.Null);

            // Out of earshot it is not the focus at all.
            var away = FocusResolver.Resolve(farm, new Vector2(0, 0), true);
            Assert.That(away?.title, Is.Not.EqualTo("Speckled hen"));
        }

        [Test]
        public void GoalLineCountsStepsAndDistanceUntilThePlayerArrives()
        {
            var local = new PlayerSnapshot
            {
                guideStep = "sell", guideText = "Sell it.", guideIndex = 5, guideCount = 9,
                hasGuideTarget = true, guideX = 6, guideZ = -3
            };
            Assert.That(HudText.Goal(local, 6, 9), Is.EqualTo("Goal 6/9  ·  Sell it.  ·  12 m"));
            Assert.That(HudText.Goal(local, 6, -2), Is.EqualTo("Goal 6/9  ·  Sell it."));
            local.guideStep = "";
            Assert.That(HudText.Goal(local, 0, 0), Is.Empty);
            // An older server sends no guide at all.
            Assert.That(HudText.Goal(new PlayerSnapshot(), 0, 0), Is.Empty);
            Assert.That(HudText.Goal(null, 0, 0), Is.Empty);
        }

        [Test]
        public void InventoryLineShowsAllThreeCounters()
        {
            Assert.That(HudText.Inventory(null), Is.EqualTo(""));
            Assert.That(HudText.Inventory(Farm(coins: 12, seeds: 4, harvest: 7)),
                Is.EqualTo("Coins 12 / Seeds 4 / Produce 7"));
        }

        [Test]
        public void ClockLineNamesTheSeasonAndHowItTreatsTheBeds()
        {
            var autumn = new WorldSnapshot
            {
                hour = 9.5f, day = 7, season = 2, seasonName = "Autumn",
                growthRate = 1.5f, harvestYield = 3, seasonFarming = "summer sun"
            };
            Assert.That(HudText.Clock(autumn), Is.EqualTo("Day 09:30  ·  Autumn 8  ·  growth 1.5x, yield 3"));
            // A server without the farming profile (or a missing world) must not grow a stray suffix.
            Assert.That(HudText.Clock(new WorldSnapshot { hour = 9, seasonName = "Spring" }),
                Is.EqualTo("Day 09:00  ·  Spring 1"));
            Assert.That(HudText.Clock(null), Is.EqualTo(""));
        }

        [TestCase(false, ConnectionPhase.Connected, true)]
        [TestCase(true, ConnectionPhase.Connected, false)]
        [TestCase(false, ConnectionPhase.Connecting, false)]
        [TestCase(false, ConnectionPhase.Paused, false)]
        [TestCase(false, ConnectionPhase.Unauthorized, false)]
        [TestCase(false, ConnectionPhase.Full, false)]
        [TestCase(false, ConnectionPhase.Unavailable, false)]
        public void MovementOnlyWhenConnectedAndNotTyping(bool typing, ConnectionPhase phase, bool expected)
        {
            Assert.That(InputGate.AllowsMovement(typing, phase), Is.EqualTo(expected));
        }

        [Test]
        public void DeadZoneSwallowsSlackButNeverStealsRealAxes()
        {
            Assert.That(InputGate.DeadZone(new Vector2(0.1f, 0.05f), 0.15f), Is.EqualTo(Vector2.zero));
            Assert.That(InputGate.DeadZone(new Vector2(0.9f, 0f), 0.15f), Is.EqualTo(new Vector2(0.9f, 0f)));
            Assert.That(InputGate.DeadZone(new Vector2(0.1f, 0.05f), 0f), Is.EqualTo(new Vector2(0.1f, 0.05f)));
        }

        [TestCase(ConnectionPhase.Idle, true)]
        [TestCase(ConnectionPhase.Unauthorized, true)]
        [TestCase(ConnectionPhase.Full, true)]
        [TestCase(ConnectionPhase.Unavailable, true)]
        [TestCase(ConnectionPhase.Connecting, false)]
        [TestCase(ConnectionPhase.Connected, false)]
        [TestCase(ConnectionPhase.Paused, false)]
        public void RetryOfferedOnlyForHaltedPhases(ConnectionPhase phase, bool expected)
        {
            Assert.That(FailureNotice.CanRetry(phase), Is.EqualTo(expected));
        }

        [TestCase(ConnectionPhase.Unauthorized)]
        [TestCase(ConnectionPhase.Full)]
        [TestCase(ConnectionPhase.Unavailable)]
        [TestCase(ConnectionPhase.Paused)]
        public void EveryFailurePhaseHasReadableCopy(ConnectionPhase phase)
        {
            Assert.That(FailureNotice.Title(phase), Is.Not.Empty);
            Assert.That(FailureNotice.Detail(phase), Is.Not.Empty);
        }

        [Test]
        public void ConnectedPhaseHasNoFailurePanelCopy()
        {
            Assert.That(FailureNotice.Title(ConnectionPhase.Connected), Is.Empty);
        }
    }
}
