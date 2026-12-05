# Gameplay Systems (as implemented)

Every rule below exists in code today and has regression coverage unless marked otherwise.
Design ambition lives in `FULL_GAME_PLAN.md`; this file describes **what the server actually
does**. Numeric constants are quoted from source so you can trust them.

---

## 1. World clock and seasons

`Server/GameWorld.cs` (`WorldClock`).

- One real second = one game minute; one game day = 24 real minutes (`DaySeconds = 1440`).
- Seasons: 6 game days each, cycling Spring → Summer → Autumn → Winter (`DaysPerSeason = 6`).
- Night is `hour < 6 || hour >= 20`.
- The clock is derived from `FarmData.WorldStartUnixMs` and the passed `now`; nothing is stored
  per tick.

Season effects on farming (`FarmRules.Farming`):

| Season | Growth rate | Harvest yield | Label |
| --- | --- | --- | --- |
| Spring | 1.25× | 1 | spring rains |
| Summer | 1.5× | 2 | summer sun |
| Autumn | 1.0× | 3 | autumn harvest |
| Winter | 0.55× | 1 | winter dormancy |

The snapshot publishes `world.growthRate`, `world.harvestYield` and `world.seasonFarming` so the
HUD explains what the player feels rather than hard-coding it client-side.

Coverage: `SeasonTests`, `WorldTests`.

## 2. The farm

`Server/FarmRules.cs`, verbs handled in `FarmService.Act`.

- 6 authored beds (`BasePlotCount`), expandable up to 256 (`MaxPlotCount`) on a 3 m grid.
- Layout validation (`ValidPlotLayout`): unique ids, ids form `0..n-1`, cells snapped to the grid
  inside a radius, minimum spacing from the cottage/market, and the original six positions
  preserved exactly. A tampered save fails validation instead of producing a broken farm.
- Costs: `StartingCoins = 30`, `StartingSeeds = 6`, seed price 3, harvest price 8, base plot cost
  24 (`PlotBuildBaseCost`) rising by 6 every 4 plots (`PlotBuildCost`; 85e61bc, pinned by
  `EconomyTuningTests`).
- Seasonal demand (023be7c): `FarmRules.DemandPercent(season, item)` scales sale prices per item
  kind, for example winter crops 150 %, autumn crops 75 %, spring eggs 125 %, summer berries 75 %;
  unlisted pairs pay 100 %. `CropQuality` shifts a harvested crate's quality by the season.
  Hens can be fed with `feed` (`Server/Wildlife.cs`). Coverage: `Tests/SeasonMarketTests.cs`.
- Verbs: `plant`, `water`, `harvest`, `tend`, `sell`, `buySeeds`, `buildPlot`.
- Property upgrades and decorations (`upgrade`, `placeDecor`, `removeDecor`) are in `Docs/PROPERTY.md`.
- The cottage tier (`upgrade` with `item = "home"`), hearth cooking and the buyable hillside cabin
  (`buyHome`) are in `Docs/HOME.md`.
- Growth is stored as `ReadyAtUnixMs`; `stage` is computed at snapshot time from the season-aware
  grow duration (`DefaultGrowSeconds = 60` base).
- Market interaction requires standing within `MarketRadius = 3` of `(6, -3)`.

Coverage: `GameplayTests`, `PlaythroughTests`, `GameplayInvariantTests`, `scenario farm`.

### Soil and produce grade (save v7)

- Each bed has a richness of 0-100 (`StartingRichness = 55`). A harvest takes `HarvestDrain = 14`
  out of the ground; a bare bed recovers `FallowRichnessPerMinute = 6` up to `MaxRichness = 100`.
  The live value is `FarmRules.Richness(plot, now)`, and `Settle` writes it down on every change
  so the recovery is never banked twice.
- What farming pays (`WeekEconomyTests`): a bot on the six starting beds plus office shifts, with
  real walking time, earned 22.5 coins a minute in spring and 44.5 on the first summer day
  (2026-12-05). Summer roughly doubles it: two crates a harvest at 1.5x growth, sold at 90%. The
  test pins spring 18-28 and summer 36-54. This is the floor; the 60 a minute in
  `EconomyTuningTests` assumes gathering as well.
- What a played week pays (`PlayedWeekTests`, e056f77): the same bot also runs village quests
  and the chore board in the morning, gathers the near nodes between shifts, and takes one trip
  each evening (the next expedition, or a wolf hunt with a sword and bandages). Measured: 7716
  coins in 7 days (about 46 a minute), farm 46%, gathering 37%, shifts 7%, quests 5%, combat 3%.
  The week-one property (land, barn, well, cottage, cabin, bicycle, scooter, car: 4150) is
  affordable on day 4.3; the SUV and truck are not reached. Expeditions paid 26-30 coins a minute
  of trip, against 11 for the base shift roster. The test pins: no source above 50%, week-one
  property between day 3.5 and 6.5, budget below week one plus SUV and truck, combat at least
  twice the bandages it uses, and every expedition between 1x and 3x the shift rate.
- `tend` composts one harvested crate into a bare bed for `CompostRichness = 20`. The crate spent
  is of the barn's average quality, so what is left is worth the same per crate as before.
- Quality is money: the barn stores `HarvestPoints` (the summed quality of its crates) and the
  stall pays `Harvest * HarvestPrice + HarvestPoints / QualityBonusDivisor`, so the same crate
  count is worth 8 or 18 coins depending on the ground it came off. Old saves normalize to
  baseline values. The client offers `tend` instead of `plant` on a bare bed below
  `PoorSoil = 40` when there is a crate to feed it with.
- Coverage: `Tests/SoilTests.cs`, persistence migration tests, `scenario farm`.

## 2a. Map placement and region content

- `Shared/Runtime/WorldRegionAnchors.cs` defines nominal region bearings/reaches/radii shared by
  Unity `WorldGen` and server-authored resources/enemies/NPC posts. It is not part of the wire API.
- Resource nodes, enemy home positions and NPC daily schedules must be inside the matching region,
  including the NPC's day and night posts. Server checks live in `WorldTests`.
- Seeded generation may resolve sites away from nominal anchors to avoid overlap/world clipping.
  That currently breaks content alignment for Marsh at seed 0 (88.39 m drift). Unity's
  `SeededRegionCentersStayNearTheirSharedGameplayAnchors` must pass before treating the whole map
  as aligned; no gameplay content may be silently left behind by a seed shift.

## 3. Survival, skills and progression

`Server/Profile.cs` (`ProfileRules`), persisted per name.

- Needs: hunger, thirst, fatigue, hygiene, body temperature. `Survival(profile, now, season,
  night)` advances them lazily from `SurvivalAtUnixMs` — no per-tick writes.
- Verbs: `eat`, `eatBest`, `drink`, `wash`, `sleep`, `heal`.
- Health 0 triggers a collapse: the session respawns at the homestead, health 60, needs floored,
  injury cleared, vehicle/riding reset (`GameRules.Apply` opening block). The next action reports
  the collapse in its message. The collapse is saved even when that action is refused
  (`CommandOutcome.Commits`, `CollapseTests`); before, the refusal undid the revival and every
  later command collapsed again.
- Without food or drink a body lasts about seven game days: thirst empties in ~71 minutes,
  then health drains 1 a minute.
- Skills: gathering, combat, crafting, … each with xp; `MaxLevel = 50`, `XpPerLevel = 220`.
  Skill level feeds gather yields and crafting precision.
- Carry weight and capacity are rule-side (`CanCarry`, `CarryWeight`); the client only displays.
- `Injury` is set by hard hits (e.g. a beast with damage ≥ 12 causes `bleeding`).

Coverage: `GameplayTests`, `PlaythroughTests`, `GameplayInvariantTests`.

## 4. Gathering and crafting

- Nodes are authored in `GameWorld.Nodes` (berry, fiber, tree, mushroom, rock, ore, crystal, fish)
  with a tool requirement and respawn timer. `GatherRadius = 3.2`.
- Yield scales with gathering skill, best tool quality and season (winter reduces berries and
  mushrooms by 1).
- Crafting: `RecipeCatalog`, stations `hand`, `workbench`, `forge`, quality tiers derived from a
  `precision` (0..1) supplied by the client minigame, clamped server-side. Skill and tool quality
  modify the result; the client never asserts quality.
- Mod packs may register items/recipes at startup (see `ARCHITECTURE.md §6`).

Coverage: `GameplayTests`, `ContentTests`, `scenario farm`.

## 5. Combat

Two distinct verbs:

### `attack` (player vs beast)
`GameRules.Attack`.

- Reach is measured from the player to the beast's **live** position (`IEnemyPositions`), not its
  authored spawn: `distance ≤ def.Radius + 2`.
- A blow always wakes the beast (`Alert`), even from behind.
- Non-lethal hit: retaliation damage scales 75–125 % with how wounded the beast is; heavy beasts
  cause bleeding.
- Lethal hit: enemy health 0, respawn timer = `RespawnMs`, loot added if it fits, quest progress
  `defeat:<kind>`, coins and xp awarded. Non-boss beasts pay double since e056f77 (wolf 12,
  highland wolf 16, bandit 36, golem 60, boar 20, rams 18-20, toads 20, brutes 32-40, shades 50);
  bosses are unchanged. See "What a played week pays" above.
- Enemies respawn at full health when their timer elapses (projection in `BuildSnapshot`).

### `strike` (player vs player)
- Requires both players PvP-flagged, both outdoors, attacker not in the village safe zone
  (`SafeZoneRadius = 18` from `(0, 34)`), and within `EnemyRadius = 4.5`.
- A downed victim respawns at the homestead with 50 health; the attacker does not loot them.

### Law
`ProfileRules`: `rob` (60 s cooldown, 15 coins), `payFine`, wanted stars decay over
time and block some services. `togglePvp` is refused inside interiors.

Coverage: `GameplayTests`, `PlaythroughTests`, `scenario combat`.

### Beast attacks, bosses and telegraphs (5ca1991)
`Server/Combat.cs` holds each attack as data: `bite` (follows its prey), `charge` (a lane),
`slam` (a ring around the beast) and `volley` (a circle where the prey stood). Every attack locks
an aim and holds for a wind-up the client draws on the ground, then hits only whoever is still
inside. Rams charge, toads volley, brutes slam; nine bosses, one per region, rotate two or three
styles and recover faster below half health. A landed player blow holds the beast for
`HitStopMs = 33`; one beast hit per player per `InvulnerableMs = 500`. Enemy ids 11–27 are new,
and an older save gains them at full health. Each beast's kind and name travel once in the join
catalogue (34b8825). Coverage: `CombatTests`, `WorldTickTests`, `WorldCatalogTests`. Details and
open items: `OPEN_WORK.md` §1 G.

## 6. Enemy AI (server-side)

`Server/Enemies.cs`. Exists because beasts used to be static decoration with a damage formula.

### Model
- `EnemyBrain` per authored enemy: home position, gaze (toward the village), position, phase,
  target name, last-seen timestamp/position, current visibility, prey position.
- `EnemySimulation` owns all brains, steps them under the world lock, and implements
  `IEnemyPositions` for the combat rules.
- Brains are **not persisted**; health and respawn timers are.

### Perception
- Radius 12 m (boss 16 m).
- While `idle`: a 120° front cone (`FrontArcCos = 0.5`) centred on the beast's gaze. This is what
  makes a careful approach from behind real.
- While engaged (`chasing`/`searching`/`returning`): 360°, no blind side.
- Players inside interiors are invisible (rooms are a separate coordinate space).
- Being struck is an unconditional wake-up.

### Phases and transitions
| Phase | Behaviour | Exit |
| --- | --- | --- |
| `idle` | stands at home, perceives | sees prey → `chasing` |
| `chasing` | runs at 2.2 m/s to the prey, stops at 1.8 m; follows last-known when unsighted | reaches last-known → `searching`; memory 6 s (or leash 22 m) → `returning` |
| `searching` | quarters the ground around the last-known point: one compass leg per second at 1.7 m/s, radius 3.2 m | `SearchMs = 3 s` → `returning` |
| `returning` | walks home at 1.6 m/s | arrives within 0.3 m → `idle` at home |

- `MemoryMs = 6000` measured from the last sighting, applies while chasing.
- **Forgetting grace:** if memory expires while the beast is within 2.4 m of the last-known
  position, it finishes the approach and searches instead of forgetting the prey on its doorstep.
  Arriving at the trail always starts the search, even on the tick the memory ran out.
- **Search sweep:** `searching` is not a pause. The beast walks a small compass rose around the
  last-known point (radius 3.2 m, one leg per second, 1.7 m/s) for a separate 3 s budget, so a
  player who breaks line of sight cannot simply wait the hunt out. If it re-sees the prey during
  the sweep, it resumes the chase normally.
- Leash check is skipped while returning — this was a real bug (a beast that chased past 22 m
  could never walk back). A hunt cut short by the leash goes straight home: it never reached the
  trail to search it.
- Movement clamps `dt` to 1 s, so a delayed poll cannot teleport a beast; movement is a straight
  step toward the goal (no obstacle avoidance data exists).

### Pack behaviour
- A beast that **sees** its prey alerts same-kind neighbours within `PackAlertRadius = 16`, even
  if they are far outside their own sight radius. Pack mates join with the prey's last-known
  position and `Visible = false` (they run to where it was, not to where it is).
- Targeting is sticky: an engaged beast keeps the prey it can still see, otherwise picks the
  nearest perceivable player, ties broken by `string.CompareOrdinal`.

### Observability
- `EnemySnapshot.state` and `.target` are the wire truth; both additive fields.
- Determinism is covered by a two-world identical-script test.
- `scenario hunt` proves it over real HTTP with two clients: approach from behind stays idle, a
  step into the cone starts the chase, a howl wakes a mate 10+ m away, the pack closes distance,
  the hunt survives losing sight beyond 12 m, then ends and the beast returns home.

Coverage: `EnemyAiTests` (6), `scenario hunt` (22 checks, including the observed search sweep).
See `OPEN_WORK.md` for what is deliberately missing (autonomous damage, fleeing wildlife).

## 7. NPCs, rhythm and quests

- `NpcCatalog` authors villagers, greetings, roles and quest ids; `Rhythm.Stage(npc, time)` gives
  the hourly post, posture and activity line.
- `Rhythm.DailyQuest(day + 1)` rotates the steward's (`odo`) daily chore from the quest board.
- Quest verbs: `acceptQuest`, `turnInQuest`. `QuestRules` builds progress/objective/reward labels
  for the client and advances counters on events (`gather`, `craft`, `defeat`, …).
- **Shared co-op progress:** when one player advances an active quest objective, every online
  player with that quest active receives the same delta, clamped to the objective, in the same
  save transaction (`FarmService.ShareQuestProgress`).
- Prerequisites are exposed on the NPC snapshot so the client can explain locked quests.
- **Story arcs (2989555):** the six arcs are chained through `PrerequisiteId`; the last ones send
  the player into the ruin vaults (Warden's key, Vault Keeper, beacon quests with Orrin, Ysolt and
  Anselm). `StoryArcTests` walks the chain; a test that uses a chained quest must seed its
  prerequisite as completed.
- **Regional expeditions:** all nine wild regions have content, and six of them have a local
  giver whose objective names one specific node there — `gatherNode` counters only advance for
  that node id, so the same item from anywhere else does not count. The coast and grotto tasks
  are gated by the rod and pickaxe their regions already require.
- **Expedition pay rules** (`Tests/ExpeditionRouteTests.cs`, read from the catalog so new tasks
  are held to them): the marked node stands in its giver's region within 12 m of the giver; one
  gather at the node's smallest yield finishes the task; the tool is on the market shelf, costs
  less than the coins paid, and is never the reward; coins are 10 to 20 per 100 m of the round
  trip village, giver, node, giver, village. Current pay (round trip / coins): Pinewood 379 m / 55,
  Meadow 351 m / 40, Grotto 373 m / 70, Ruins 442 m / 80, Marsh 460 m / 60, Coast 463 m / 55,
  Highlands 527 m / 70, Badlands 570 m / 75. First pass only; retune after a played week.

Coverage: `QuestTests` (including the six regional-expedition theory rows), `ExpeditionRouteTests`, `SocialQuestTests`,
`RhythmTests`, `scenario interior`.

## 8. Interiors and containers

- `InteriorCatalog.All` defines 11 rooms (cottage, smithy, shop, office, inn, clinic, police,
  ruinhall, the key-locked dungeon rooms `ruindepths1` and `ruindepths2`, and the deedable
  `cabin`); each lives at a fixed offset in the same coordinate
  space (`baseX = 400 + index * 26`) so one snapshot and one movement clamp cover both worlds.
- Entry requires standing at the door within `EnterRadius` and the room being open
  (per-room hours, e.g. smithy 7–19). Entering dismounts and parks the vehicle at the exit.
- Fixtures are static geometry with optional containers (chests, cabinets, shelves).
- `ContainerRules`: one transfer model for chests and vehicle trunks; weight capacity, no storing
  equipped items, replace-never-mutate dictionaries. Trunk access requires being at the parked
  vehicle or riding it.
- The snapshot sends **only** the viewer's accessible containers (current room + own trunk).

Coverage: `InteriorTests`, `scenario interior`.

## 9. Vehicles

- Five vehicles (`bicycle`, `scooter`, `car`, `suv`, `truck`) with price, speed multiplier,
  fuel-per-metre and trunk capacity (`GameWorld.Vehicles`).
- Buy at the dealership POI; `mount`/`dismount`, `refuel` (cost 12 at the pump), `repair`.
- Fuel and health are session state while playing and persisted on leave/unmount/transaction.
- A running vehicle multiplies movement speed and burns fuel per metre; zero fuel forces walking
  speed rather than blocking movement.
- Interior entry always dismounts.

Coverage: `GameplayTests`, `ProbeVehicleTests`, `camera-probe.ps1` (server-authoritative speed
measurement), `scenario combat`.

## 10. Social: trading, emotes, pings

- **Trades** (`Server/Trades.cs`): `tradeOffer` → `tradeAccept` / `tradeDecline`. Range 4.5 m,
  expiry 60 s, max stack 999, both sides' items exchanged atomically inside the world
  transaction. Offers belong to sessions, never the save.
- **Emotes** (`Emotes.cs`): allow-listed catalogue, published as `emote` + `emoteAtUnixMs` so all
  clients show the same bubble for the same window.
- **Pings** (`Pings.cs`): waypoint lifetime 3 s, cooldown 2 s, refused indoors. Expired pings are
  published as zero coordinates, so clients keep no timer of their own.

Coverage: `TradeTests`, `PingTests`, `scenario trade`, `scenario ping`.

## 11. Connection lifecycle

- Join/reconnect/reclaim: see `HTTP_API.md §4`.
- Idle prune after 120 s; same-name reclaim after 10 s of quiet.
- Leaving persists the session's vehicle state, clears its trade offers and removes offers
  addressed to it.
- `PlayerSession` command receipts (64) make retries idempotent across a lost response.

Coverage: `SessionTests`, `SessionMovementTests`, `RobustnessTests`, `scenario reconnect`.

## 12. Snapshot composition and cost

`FarmService.BuildSnapshot` is the hot path (every poll):

1. Step the enemy simulation (one tick).
2. Project plots, nodes, enemies, players, vehicles.
3. Reuse the cached static view (NPCs, interiors) until the game hour or content hash changes.
4. Build viewer-scoped containers and trades.
5. Assemble the immutable DTO.

Rules that keep it cheap: no per-request string catalogs, no dictionary iteration order leaking,
no LINQ over the whole world when an array index will do. `SnapshotBudgetTests` and
`/diagnostics` (`snapshotMs`, snapshot bytes) are the guardrails.
