# Open Work, Risks and Guardrails

What is genuinely unfinished, why it is unfinished, and what must not break while fixing it.
Ordered by value per unit of risk. Verification for every item is described in
`DEVELOPMENT_WORKFLOW.md`.

---

## 0. Where things stand (2026-12-05 evening)

Finished and committed since `023be7c`, each with its tests (server suite 479 green): seasonal
prices and crop quality, storybook grade and action motion, main menu and save/load, save
versioning with boot backups, the six-arc chain and two ruin levels, farm upgrades and the property
screen, hearth cooking, cottage tier and hillside cabin, combat beasts and bosses, expedition pay,
economy tuning, the collapse-on-refusal fix, the soak harness and the Pinewood perf findings.
Sections H to P below record each one; `HANDOFF.md` §3 has the commit table.

Open, in order:

1. **4-hour soak result: passed 2026-12-05** (memory slope 0.8 MB/h, 0 errors, 12 rest cycles). Original note: `Tools/soak-4h.ps1` started 16:45 Athens; read
   `Artifacts/soak/run-20261205-164525/summary.json` after about 20:45. Of the short runs, one
   passed (41.7 MB/h) and one failed the memory check (1284 MB/h, no heap cap).
2. **Looked at in a player (2026-12-05 evening, review build from the working tree).** Main menu
   (no farm: "Start farming"; with a farm: Continue, New game, Quit), New game's two presses and the
   archive, Escape closing the `U` screen, the cabin offer at its door, the clock HUD at 16:9, 19.5:9
   and 4:3, and all 15 beast kinds with their attack telegraphs (`-combatReview`, now a two-scene
   fixture: regular beasts, nine bosses) were all seen. Fixed on the way: the boot-time auto-join
   that put the Retry/Quit card in front of the menu (`FarmSession.OnApplicationPause`), the
   property screen's bottom buttons covering the last decoration row, the Act button's long label
   ("E: Buy the cabin (400 coins)") spilling off screen, Quit sitting off-centre without a farm, and
   the Mire Horror drawn black on the meadow, and the cottage interior hidden behind a solid ceiling
   slab (the camera sits above the wall tops, so the room showed as one cream plane; the slab is
   gone, the beams stay). "Improve the cottage" at the hearth was then seen working (120 coins,
   label fits, tier 1 "Furnished cottage", next cost 320). **Still not seen:** a gamepad on the menu
   (no pad on the review PC). Beasts moving were seen through `-highlandsPlaytest` (the Highland
   wolf chases, the wind-up ring shows 0.5 s ahead, the bite lands; shots in `.sbf-qa/hl/`); that
   script reports FAIL when the scratch farmer starts at 0 health, which is the fixture and not the
   telegraph. The cottage south wall hid the near half of the room and the farmer, so it is now
   knee-high (`southWall` in `InteriorView.cs`, checked in a rebuilt player); committed. The ram, stag, matriarch and Frostmane are now
   box-built with their own bodies (woolly ram, long-legged stag, dark spined matriarch, slate-blue Frostmane
   with a white ruff), seen in `-combatReview` (`.sbf-qa/combat3/`), not yet on snow. Open polish: the combat shots have depth-of-field blur at
   the boss camera. Screenshots: `.sbf-qa/shots/` (untracked, 17 MB).
3. **Cabin building art: done 2026-12-07.** A log cabin with a turf roof stands behind the cabin
   door (see "Cabin building" below). Still to see in a played build: walking in and out of it.
4. **Played-week balance pass: bot week done (`e056f77`, section Q).** Farm, shifts, gathering,
   quests, expeditions and hunting balance in `PlayedWeekTests`; non-boss beast coins doubled.
   Still open: beast damage against armour and bosses (the bot fights only wolves) and a week
   played by a person.
5. **Fresh GPU measurement** of Pinewood at 1080p with Blender and other GPU users closed.
6. The items in §1 below (profile tail, camera sight lines, HUD clock, controller menus,
   collision), most of which belong to uncommitted camera/HUD work in the working tree.

## 1. Highest-value next steps

### Profile tail — full gate still fails intermittently
`Artifacts/scenarios/run-20261205-005956/` passes nine functional scenarios but profile fails
worst p99 112.401 ms against 75 ms. Separate profile repeat passes at 72.037 ms, near the limit.
Detailed samples are now persisted before assertions, verified on an intentional short failure.
The percentile ring includes startup requests; skipping the first sample does not remove them
from later percentiles. Isolate cold-start versus steady-load observations without relaxing the
budget or dropping the failed run. Root cause remains open; see `PERFORMANCE.md`.

### Camera visibility at the market — demonstrated obstruction
`Artifacts/farm-client-loop-20261204/4-sell.png` shows a foreground cottage roof covering the
avatar at the market. The real-client automated planting-to-sale loop passes, but the normal
camera needs scenery occlusion handling/cutaway or equivalent framing that keeps the player
visible. Fix against the actual market route; avoid only improving a cinematic review frame.
2026-12-05 update: registered the late-built coop as camera scenery and added desired-pose
clearance with elevation/closer fallback. The real-client loop passes; latest `4-sell.png` at
`Artifacts/farm-camera-elevation-20261205/` shows the head/torso, but framing is close and legs
remain partly occluded. Continue camera comfort/full-body visibility and performance review.
Later 2026-12-05: this market framing case is now visually resolved. Lateral/orbit/lower-angle
poses and a lower-body sight line produce a complete visible avatar at
`Artifacts/farm-camera-framing-20261205/4-sell.png`; the real-client farm loop passes.
The post-capture market sample has frame p95 2.6 ms at 720p. Remaining work is transition comfort,
rapid direction changes, forests/other buildings and worst-case query/streaming cost.
Latest 2026-12-05: sampled short offline routes in all nine wild regions at 1080p. Highlands
exposed 110 angular spikes when the final fallback collapsed near the look target. A 6 m
minimum for shortening that fallback gives 0 spikes in two follow-ups (Unity 141/141).
If no clear pose exists it retains normal framing, which can still be occluded. First follow-up
has two >50 ms hitches/max 133.3 ms, repeat has none/max 9.1 ms; cause remains unknown.
Next: actual networked Highlands encounter/visibility review, then other routes/seeds and
query/streaming timing if hitches recur. Offline speed phases do not validate actual mounts,
server actors or hardware input. Full evidence is in `PERFORMANCE.md`.
The next actual-client route now passes warning/bite/escape at
`Artifacts/highlands-client-20261205/result.json` (seed 341446286, health 100→91). Arrival,
warning and escape captures show the player, with a visible wolf warning ring. However, 28/90
camera-to-head sight-line samples hit scenery in the regional portion. Capture the first blocked
moment next, distinguish transition smoothing from an unresolved desired pose, then fix against
that actual route. Do not equate this encounter PASS with continuous visibility.

### Marker surface clearance — geometry fixed, regional/interior render review open
Halos now clear raised biome plates and the interior plank floor. Tests failed at the original
.035 m height and pass at the corrected heights, including the lowest enemy bob. Verify actual
interior and raised-region markers in a player before closing the visibility review.

### Normal-player HUD review — guide overlap fixed, farming playthrough open
The Highlands encounter PNGs at 1920×1080 also expose the long clock/growth/yield string
overflowing its 250-unit clock plate at the right edge. Fit or split that content within the
safe area and verify at 16:9 and 4:3; keep the game world readable behind the HUD.
The guide now occupies a separate row below the header and needs; a 1280×720 normal player
confirmed it no longer overlaps target/mode labels. Journal open/close via pointer worked.
Keyboard/drag movement and planting-to-sale playthrough remain unverified in this pass; an
unrelated software licensing window obscured the screen during native automation.

### Combat anticipation — server windup implemented, player review open
Autonomous bites now require 600 ms in reach before landing, with cooldown preserved. Breaking
reach/visibility or target validity cancels preparation and re-entry starts it again. Snapshot
attack time/radius drives a client ground halo. Server warning and cancellation regressions pass;
check halo occlusion, timing and readability during real combat before calling this polished.
Actual networked Highland wolf warning/bite/escape now passes: observed warning lead .494 s,
bite timestamp equals the announced due time and health falls 100→91. Reviewed warning PNG at
`Artifacts/highlands-client-20261205/2-warning.png` shows the ring. Other enemies, night scenes,
camera obstructions, hardware avoidance controls and human readability remain unverified.
Synthetic Windows rendering review now shows ground warnings and camera-facing health bars at
`Artifacts/combat-status-fixed-20261204/3-preparing.png`. It found/fixed downward halo triangles
and edge-on status bars. Actual encounter timing and foliage occlusion still need player review.
Enemy views now follow snapshot movement (a regression proved they previously stayed at spawn),
face travel and carry the warning ring with them. Revival/large corrections snap to authority.

### Controller access — exploration inputs implemented, menu work open
Stick/D-pad movement and interact/journal/map/cancel buttons are wired in `FarmGame`.
`ModalNavigation` now focuses and cycles available controls inside the active modal, repairs
selection after content changes and releases selection on close. Unity tests pass 131/131.
Map focus styling now has rendered evidence using a virtual gamepad:
`Artifacts/tour-gamepad-focus-20261204/12-map.png`. All-panel hardware playtesting, remapping and controller text entry
remain open. Do not treat these bindings and automated checks as complete controller support.

### Collision coverage — village pond implemented, whole-world traversal open
The authored pond uses `WorldCollision` on server and client: swept circle, player clearance,
and tangent sliding. Server tests (350 total), Unity prediction tests (126 total) and the HTTP
`pond` scenario pass. The nine existing HTTP scenarios also pass after this change.
Buildings, procedural props, regional water and slopes remain open. Indoor prediction now uses
the room's bounds and snaps on doorway transitions (128 Unity tests pass); rendered interactive
verification of those transitions remains open.
The new ruins gateway has rendered evidence but no collision yet. The village jetty and
shoreline need an interactive traversal review before calling pond movement polished.

### Completed slice — soil and produce quality (2026-12-03)
Soil quality now drains on harvest, recovers while a bed lies fallow, and can be restored by composting one crate. The market pays a quality bonus carried by each crate. Save v7 migrates older beds and stored produce to starting quality. Focused server tests pass; the `farm` scenario now covers soil drain, compost and quality-adjusted sale. Unity visual behavior is still unverified in a running player.

### Completed slice — map and content alignment (2026-12-03, later session)
`WorldGen.Site` no longer moves a region's centre to resolve a collision; the centre stays within
±2 m of the shared nominal anchor and a tight neighbour gives up radius instead. The radius floor
still holds: every region keeps at least 18 m, otherwise generation refuses. The Unity seed
sweep over 128 seeds and all nine regions now passes, so scenery and the server's resources,
enemies and NPC posts occupy the same part of the valley. Evidence: `Artifacts/unity-world-results.xml`.
Visual playthrough, travel time, gather density, NPC access and physics remain unverified.

### Rendered review — map key repaired (2026-12-03, later session)
A Windows review build captured all 15 scripted tour stops at 1280×720. The map key overflowed
its card and the close button covered the final entry. `FarmUi.WorldMap` now fits all 11 entries;
the rebuilt player at 1024×768 shows the corrected `12-map.png` in
`Artifacts/tour-mapfix-4x3-20261203/`. This is a camera tour, not an interactive playthrough:
movement, HUD actions, enemy feedback, phone layout and frame time remain open.

### Completed slice — regional quest givers for the remaining regions (2026-12-03, later session)
Coast, Meadow, Highlands and Grotto had scenery but no one to speak for it. Each now has a local
giver standing in its own region, metres from the node its task names:
Sela the Tidewatcher (Coast, node 16), Willa the Shepherdess (Meadow, node 26),
Corin the Highlander (Highlands, node 19) and Isolde the Delver (Grotto, node 13).
Objectives are `gatherNode`-bound, so the same item from anywhere else never counts; the Coast and
Grotto tasks are gated by the rod and pickaxe the far regions already require. Rewards introduce
wool to the crafting loop and hand out the Highlands pickaxe that opens the grotto crystals.
Coverage: `QuestTests.Far_region_expedition_requires_its_marked_node_and_pays_on_return`
(all six regional rows), server and Unity content-anchor tests. Rewards and counts are a first
pass — the plan's rule still stands: tune prices only after a played week.

### Recent slice — soil and produce quality (implemented 2026-12-03)
Soil richness drains on harvest, recovers during fallow time and can be restored by composting one crate. Produce quality is carried per crate and changes market sale value. Save v7 migrates old beds and stored produce. `Tests/SoilTests.cs` and `scenario farm` cover the rules; Unity presentation still needs playtesting.

### A. Enemy search sweep — DONE (2026-11-28)
A beast that loses the trail now walks a compass rose around the last-known point (`SearchRadius =
3.2 m`, one leg per second, `SearchSpeed = 1.7 m/s`) for `SearchMs = 3 s` before returning. It also
finishes an approach when memory expires within `ForgetGraceRadius = 2.4 m` of the trail.
**Proven by:** `Tests/EnemyAiTests.A_wolf_that_loses_the_trail_quarters_the_ground_instead_of_freezing`
(failed before the change with "the beast stood still while searching: swept 0.00 m") and
`scenario hunt` (search observed over the wire: 24 samples, 1.13 m of movement, bounded drift).
**Tether sweep (2026-12-03, `df6a976`):** a hunt the 22 m leash cuts short now quarters the ground
where the tether stopped it — each swept leg is clamped inside the leash — and then walks home,
ignoring that prey until it is back on its own ground.
`EnemyAiTests.A_hunt_the_tether_stops_sweeps_the_ground_and_then_leaves_the_prey_alone` pins the
sweep, the leash bound and the return, so a "search" that freezes, escapes the tether or re-engages
the prey fails loudly.

### B. Autonomous enemy damage — DONE (2026-11-28), option 3 variant
Implemented as a server-owned tick (`WorldTicker`, 20 Hz) that saves only on ticks that land a
bite, so persist-before-publish is unchanged and no periodic checkpoint was needed. Bites need the
prey visible, outdoors, outside the village safe ring and within `StopRadius + BiteReach`; cadence
`BiteCooldownMs` 1.6 s (bosses 1.2 s) after a wind-up of the same length. Health 0 knocks the player
out: respawn at home with 60 health, and every beast hunting them gives up. Snapshots carry the
additive `hurtAtUnixMs`/`hurtBy`/`hurtAmount`/`downedAtUnixMs`. Proven by `Tests/WorldTickTests.cs`.
The original analysis is kept below for context.

#### Original analysis
**Current:** only `attack` damages a player (retaliation). A chasing beast is a threat that never
bites.
**Constraint:** damage on a poll would mean persisting from a GET path; batching it in session
state would let a fleeing player carry unapplied damage (and `move` never persists).
**Options:**
1. Bite during `Move`/`Act` only, persist health with that transaction; document that standing
   still is safe. (Cheap, wrong feel.)
2. Give `EnemySimulation.Step` a bounded "pending bites" queue applied by `FarmService` inside the
   next transaction, plus a periodic save. (Correct feel, more moving parts, needs a soak test.)
3. Add a server-owned tick loop that persists at most once per N seconds. (Largest change; breaks
   the "no background timers" property.)
**Do not** implement option 1 silently and call the feature done.

### C. Fleeing wildlife / threat hierarchy (medium)
**Implemented in this checkout; server-tested, client presentation open.** Wounded boars, wolves,
and bandits break off at species-specific health thresholds, flee for a bounded time, and do not
bite while running. Wolves may switch to a clearly weaker visible player; golems and bosses hold
their ground. `Tests/EnemyCourageTests.cs` covers the behavior, and `fleeing` is an additive snapshot
state. Verify animation and threat readability in a Unity playthrough before tuning speeds.

### D. Enemy visibility in the UI (client, unverified here)
**Partly implemented; visual verification remains open.** Enemy views ease toward the snapshot
position, face their heading, show health, and bound faster while chasing; bites show a message and
play `Sfx.Hit`. The current client pass adds a gold pursuit mark and a blue retreat mark from the
authoritative `state`. Still open: test the marks in a running player, check occlusion/readability
at normal camera distance, and add a hunting line only if playtesting shows the mark is insufficient.

`EnemySnapshot.state` drives the pursuit/retreat marker; `target` remains unused. A hunting line
is optional and should only be added if playtesting shows the marker is not legible. Requires a
Unity playthrough for visual verification.

### E. Newcomer guide — DONE (2026-11-29)
`Server/Guide.cs`: nine goals (sow, tend, forage, make, reap, sell, meet Mira, finish a favour,
grow the farm). Each is met by the action that names it, in any order, pays 10 XP, and is saved
with that action on `ProfileData.Guide`. A profile saved before the guide with XP or quests skips
it. Snapshots carry `guideStep/guideText/guideIndex/guideCount/hasGuideTarget/guideX/guideZ`; the
client shows the goal under the clock and a gold waypoint at the target. Proven by
`Tests/GuideTests.cs` and `FarmFocusTests.GoalLine...`. **Not yet seen in a running player**, and
the goal order has not been play-tested for pacing.

### F. The snapshot carries the catalogue every poll (open, measured)
A four-player snapshot is **24.8 KB**, and 15.6 KB of that never changes between polls: villager
dialogue and posts (5.9 KB), room and fixture geometry (5.7 KB), and the names, labels and
positions of 44 gather nodes and 21 animals (4 KB). At the stream's 10 Hz that is a quarter of a
megabyte a second per client for data the client already has.

**Done 2026-11-29 (`678927a`).** A join may now carry `wantsCatalog`; the reply then holds a
`WorldCatalog` with the nodes, animals, villager prose and room geometry, and every snapshot after
it is state only: countdowns, positions, postures and `interiorStates` for the doors. The client
fills the catalogue back in inside `SnapshotStore.Apply`, so no view had to change, and a client
that does not ask keeps getting complete snapshots. Measured: a four-player poll fell from 25.1 KB
to 14.4 KB, and the first attempt's problem is gone because the omission is an explicit protocol
choice rather than a nullable field a test could trip over.

What is left in those 14.4 KB is per-player state and quest lines, which change with the day. The
`SnapshotBudgetTests` ceiling still measures a complete snapshot, so it stays at 30 KB.

### G. Combat brush-up: beasts, bosses, telegraphs — DONE on the server (2026-12-05, `5ca1991`, catalogue `34b8825`)
**What exists.** `Server/Combat.cs` holds every attack as data: bite (follows its prey), charge
(a lane `Length` long and 2 x `Radius` wide, the beast ends it at the far end), slam (a ring around
the beast) and volley (a circle on the spot the prey stood when the wind-up began). Every attack
announces itself: the beast locks an aim, holds still for the wind-up, then resolves against
whoever is still inside the shape. Three archetypes use one style each (ram charges, toad spits and
keeps 6 m off, brute slams), and nine bosses, one per region, rotate two or three (`Styles`).
Below half health a boss recovers 30 % faster; wind-ups never shrink. Every region boss also gets a
second phase (`CombatRules.PhaseTwo`), added to a rotation that stays whole. All of them use a
shape the client already draws and change what the player must do about it: the Warden a 5.5 m
nova (1.4 s wind-up), the Matriarch starts to charge, the Stag a 10 m rush (0.8 s), the Tide Crab a
close 4.2 m pincer ring (0.9 s), the Briar Heart small rapid thorn spits (0.7 s), Frostmane a wide
1.7 m glacier lane, the Crystal Wyrm a 2.8 m shard burst from 13 m, the Mire Horror the largest,
slowest ring (6.5 m, 2 s) and the Badland Tyrant a quick 4.8 m stomp plus a 14 m decree. A test
keeps every second phase distinct, readable (wind-up of 0.7 s or more) and drawable. A landed player blow freezes
the beast for `HitStopMs` (33 ms) and pushes a pending attack back by the same amount, and one
beast hit per player per `InvulnerableMs` (500 ms) is applied across all beasts, so a pack or a
combo cannot land twice on the same frame. Enemy ids 11-27 are new; ids only ever grow, and a farm
saved earlier gains them in `Normalize` at full health.

**Wire.** Additive on `EnemySnapshot`: `attackKind`, `attackLength`, `aimX`, `aimZ`, `hitAtUnixMs`
(beside the older `attackAtUnixMs`, `attackRadius`). `WorldCatalog.enemies` carries each beast's id,
kind, name, max health and boss flag; polls leave kind, name and an idle beast's `attackKind` null.

**Proven by** `Tests/CombatTests.cs` (one boss per region, ids contiguous, a ram's announced charge
misses a player who leaves the lane and hits one who stays, a toad's volley lands on the old spot,
hit-stop delay, i-frame window, enrage cooldown, old save gains the beasts), `WorldTickTests` and
`WorldCatalogTests`.

**Open.**
- Nothing here has been seen in a running Unity player: the new models are primitives (hog for rams,
  stags, matriarchs and frostmanes; balls for toads, mires and briars; boxes for brutes, crabs,
  wyrms and tyrants), the charge lane is five rings and the volley a ring at the aim point, and the
  client holds a struck beast for 33 ms. Check readability at normal camera distance and at night.
- Damage, health and respawns are a first pass. Tune only after a played week.
- No boss has an arena (a bounded ring the player cannot be chased out of); the nova's 5.5 m is the
  first piece of "space" and nothing like a leash boundary is built. The second phases are proven in
  `CombatTests` as rotation and geometry, not yet watched in a live fight, and their numbers are a
  first pass.
- The state-only share of a four-player poll is 0.604 of the whole (the floor is 0.62) and a
  four-player snapshot is about 39.9 KB against a 40 KB budget. A numeric field cannot be omitted,
  only zeroed, so the next saving is a smaller `EnemySnapshot` for beasts that are idle and far away.

### H. Seasonal market, crop quality, hens — DONE (2026-12-05, `023be7c`)
`FarmRules.DemandPercent` sets each season's sale price per item kind (for example winter crops
150 %, summer berries 75 %), the season shifts crop quality at harvest, and hens can be fed
(`feed`). `Tests/SeasonMarketTests.cs`. Not seen in a running player.

### I. Main menu and save/load — DONE on the server (2026-12-05, `75418b8`)
Continue, New game and Quit. `GET /api/save` summarises the save before join; `POST /api/new-farm`
archives the old file and is refused while anyone is connected. `SaveMenuTests`, `MainMenuTests`.
Open: run the menu in the Unity editor.

### J. Save versioning and boot backups — DONE (2026-12-05, `50d714f`)
`FarmData.CurrentVersion = 8`; `SaveMigrations` walks an old save forward one version at a time and
its coverage test fails while a version has no step. `BootBackups` keeps 5 dated copies of the
save, skipping a copy identical to the newest. `SaveMigrationTests`.

### K. Story arcs and ruin levels — DONE (2026-12-05, `2989555`)
Arcs chained by `PrerequisiteId`; the Warden's key, Vault Keeper and beacon quests; `ruindepths1`
and `ruindepths2` locked by `ruinKey` / `emberKey`, with attacks allowed only in dungeon rooms.
`StoryArcTests`. Tests that use a chained quest must seed its prerequisite as completed.
Open: a played run of the arc.

### L. Farm upgrades and the property screen — DONE (2026-12-05, `90aa387`, `08e2ae2`, `7311390`)
Land, barn, well and decorations, the `U` screen, Escape to close. Full rules in `PROPERTY.md`.
`FarmUpgradeTests`, `PropertyMenuTests`. Open: decorations have no world model; the screen has not
been used by hand in a player.

### M. Home: hearth, cottage tier, hillside cabin — DONE on the server (2026-12-05)
`97aea31`, `d598356` (hearth cooking and bigger batches), `47207ac` (cottage tier), `7c8117d`
(cabin), `4416a86` (in-world offers). Rules in `HOME.md`. `HearthTests`, `HomeTests`,
`HomeFocusTests`. The cabin building and its log interior are drawn (2026-12-07); `HomeFocusTests`
passes inside Unity.

### N. Expedition pay by route — DONE (2026-12-05, `6eeedbd`)
`ExpeditionRouteTests` reads every gather quest and requires its node in the giver's region within
12 m, a count no larger than the node's minimum yield, a tool cheaper than the pay and never the
reward, and 10–20 coins per 100 m of village round trip. New expedition quests must fit.

### O. Economy tuning and the collapse fix — DONE by tests (2026-12-05, `85e61bc`, `d9fa51d`, `1bc43ab`)
First bed 24 coins, vehicles 1400–3000, faster fallow recovery. The week bot plays 7 days (spring
22.5, summer 44.5 coins/min, 0 collapses). A refused command that finds health 0 now still saves the
revival (`CollapseTests`); before, it rolled back and the player collapsed on every command.
Open: a played week. The bot half is done in section Q.

### Q. Played-week balance - DONE by a bot (2026-12-05, `e056f77`)
`Tests/PlayedWeekTests.cs` plays 7 days on the real server with real walking: village quests and
the chore board each morning, near gathering between office shifts, and one evening trip (the
next expedition in chain order, or a Whisperwood wolf hunt with a sword and bandages). Every coin
is booked to its source.

| | Before (beast coins as authored) | After (non-boss beast coins x2) |
| --- | --- | --- |
| Week total | 7656 | 7716 (about 46 coins/min) |
| Farm / gathering / shifts / quests / combat | 47 / 38 / 8 / 5 / 3 % | 46 / 37 / 7 / 5 / 3 % |
| Wolf hunt, coins a minute from drops | 4.6-5.2 | 9.3-10.5 |
| Combat earned against bandages bought | 198 vs 80 | 258 vs 80 |
| Week-one property (4150) affordable | day 4.3 | day 4.3 |
| Expeditions, coins a minute of trip | 25.8-30.0 | unchanged |

The one change: every non-boss beast's coin drop doubled (wolf 6 to 12, highland wolf 8 to 16,
bandit 18 to 36, golem 30 to 60, boar 10 to 20, rams 9/10 to 18/20, toads 10 to 20, brutes
20/20/16 to 40/40/32, ember shades 25 to 50). At the old rate a kill paid 6 coins for about a
minute of fighting and about 8 coins of bandages. Nothing else needed a change: the farm stays
under half, the week-one property lands on day 4.3, and the SUV and truck stay out of reach
(end budget 7054 against 9550). The SUV alone would fit at the very end of the week (6550), but
only for a bot that never wastes a minute; a person will get there in week two.

Pinned: no source above 50%, week-one property between day 3.5 and 6.5, budget below week one
plus SUV and truck, combat at least twice its bandages, every expedition 1x to 3x the base shift
rate a minute (11), and 0 collapses.

Watch next: near-home gathering pays about 69 coins a minute of attention (berries and fiber on
45 s respawns), more than an expedition. It is under the 50% line, so it was left alone; lowering
it alone would push the farm over half. The bot never fights bosses, wears armour or reinvests in
land, so beast damage and late upgrade costs are still untested by play.

### P. Soak harness and client perf probe — DONE, results partly pending
`56f32b9`: `Tools/soak.ps1` (about 4 minutes) and `Tools/soak-4h.ps1`; 4-hour result pending (§0).
`2618256`, `4f4737c`, `8d4def9`: perf probe with render counters, VSync/cap switches and a
per-frame series; Pinewood's p95 miss was GPU contention from Blender. See `PERFORMANCE.md`.

### Cabin building (home loop): DONE 2026-12-07

`OpenWorldView.HillsideCabin` draws a log cabin with a turf roof, a stone chimney and a woodpile,
backed into a grassy slope just north of the cabin door (-14, 24). Its front wall stands past the
point where the server puts a player leaving the cabin (door z + 1.8), so nobody steps out inside a
wall; flagstones carry the door point and stepping stones lead toward the farm. `GameplayView`
leaves out its kit door panel for this room only, since the building has its own door. Seeded
scenery keeps off the lot (`WorldGen.CabinLot`), and the village's south-west corner tree moved
4.5 m west so it no longer stands between the follow camera and the door. Inside, the cabin uses the
shared room builder with timber walls instead of plaster. `CabinReview` renders it outside and in
(`-executeMethod StorybookFarm.EditorBuild.CabinReview.Capture -reviewOut <dir>`). Tests:
`CabinViewTests`, `WorldTests.SeededPropsKeepOffTheCabinLot`; the full EditMode suite (176, with
`HomeFocusTests`) passed in Unity 6000.6.7f1 batchmode. Not yet seen: walking in and out in a
played build, and the homestead cottage still has the kit door panel 1.4 m in front of its own door.

## 2. Hardening backlog

| Item | Evidence it is missing | Suggested proof |
| --- | --- | --- |
| ~~Save backup/recovery policy~~ **DONE 2026-11-28** | every save now rotates one `<save>.bak`; `Load` recovers from it when the committed file is corrupt and throws only when no usable backup exists | `PersistenceTests`: backup generation, corrupt-save recovery, boot after recovery, backup not overwritten by the corrupt file |
| ~~Four-session soak~~ **DONE 2026-11-28** | `scenario soak` joins four clients, moves/polls/commands for `-SoakSeconds` (default 40 s) and asserts: no non-429 failures, four live sessions, save < 64 KiB and no growth with uptime, one `.bak`, zero 5xx, save path exercised, snapshot max < 200 KB, measured p95, uptime ≥ window. `-SoakIdlePrune` adds the 128 s phase that proves the 120 s idle prune on somebody else's request and the freed slot accepting a new player. | `scenario soak` (14 checks; 19 with `-SoakIdlePrune`) |
| ~~Save migration + backup on boot~~ **DONE 2026-12-05** (`50d714f`) | version stamp with forward steps; 5 dated boot copies | `SaveMigrationTests` |
| Four-hour soak | harness done (`56f32b9`); first 4-hour run in progress | `Artifacts/soak/run-20261205-164525/summary.json` |
| PlayMode smoke test | none; connection/HUD/pause/shutdown only verified by hand | Unity PlayMode test or a scripted player launch with log assertions |
| Client reconnect edge cases | `DEBUG_AND_POLISH_PLAN.md` P0 item still open | tests/scenario for 429 during reconnect, stale snapshot, pending command retry |
| ~~Performance profile~~ **DONE 2026-11-28** | `scenario profile` runs four clients for `-ProfileSeconds` (default 30 s), samples `/diagnostics` every 2 s and enforces budgets (request p95 < 25 ms, worst p99 < 75 ms, snapshot p95 < 8 ms / < 200 KB, save p95 < 80 ms). `/diagnostics` now reports p50/p95/p99 for snapshot and save as well as requests. Baseline recorded in `Docs/PERFORMANCE.md`; artifact `run-20261128-183534/profile/profile.json`. | `scenario profile` |
| Save cost dominates the request tail | baseline save p50 **9.5 ms** for an 8 KB file, and request p95 (9.0 ms) is a save, not a poll; snapshot assembly is 0.09 ms | rotate the backup with one `File.Replace(temp, save, backup)` instead of copy + replace, then re-profile against `Docs/PERFORMANCE.md`; `PersistenceTests` already pin the semantics |
| Mobile layout | HUD adapts but is untested at 4:3/phone/notch sizes | Editor device previews, screenshots |
| Content hot reload | packs load once at startup by design | **Decision 2026-12-03: keep load-once.** The content hash guard refuses a divergent client at join, so a live reload would need an atomic swap plus a rejoin refusal to stay honest — more moving parts than a restart costs. Revisit only if mod iteration becomes a real workflow. |

## 3. Documentation debt

- `Docs/DEBUG_AND_POLISH_PLAN.md` contains older test counts. Latest verified on 2026-12-05 is
  **479 passing xUnit tests**; treat counts in older notes as historical.
- `Docs/FULL_GAME_PLAN.md` and the two GDDs describe ambition, not implementation. Do not plan work
  from them without checking `GAMEPLAY_SYSTEMS.md` first.
- `HANDOVER_2026-10-23.md` is a stale snapshot; keep it for history, not as truth.
- `README.md` at the root is an orientation page only (what the project is, how to build, test and
  play it). `HANDOFF.md` remains the entry point for verified state and the next action.
- The day-by-day record of what changed lives in `Docs/CHANGELOG.md`; `2026-12-03` is its first entry.
- No license file and no contribution guide exist.

## 4. Known bugs / sharp edges (not yet fixed)

| Area | Symptom | Notes |
| --- | --- | --- |
| ~~`CrimeService.cs`~~ **deleted** | used `DateTime.UtcNow` and its own in-memory wanted map, while gameplay law uses `ProfileRules.WantedStars` | a repo-wide grep found only the class definition, no call sites; the file is now gone from `Server/`, so there is nothing left to wire up. |
| ~~`VehicleService.cs`~~ **deleted** | legacy in-memory vehicle spawner disconnected from the profile/session model | confirmed unused for the same reason; the shipped vehicle model is `ProfileData.Vehicle` + `PlayerSession` state, and the file is now gone from `Server/`. |
| `FarmService.GrantProbeVehicle` | dev-only grant keyed on a name prefix (`Probe `) | documented feature, but any player could name themselves `Probe X` on a server launched with the flag; only safe because it is a dev flag |
| ~~Static view cache~~ **fixed 2026-11-29** | key is `contentHash` + day + hour + night | while any villager walks between posts the bucket is a quarter game-minute (`Rhythm.AnyoneWalking`) |
| Enemy `dt` on first tick | `lastStepUnixMs == 0` makes the first tick `dt = 0` | intentional (no teleport on boot), but a test that expects movement from the very first poll will fail |
| `searching` | a hunt cut short by the leash returns without quartering the ground | see §1.A |

## 5. Do not regress (the guardrail list)

These behaviours have cost real debugging time. Any change that touches their area must keep the
corresponding test/scenario green:

1. **Leash vs. returning** — the leash check must never apply to the `returning` phase, or a beast
   that chased past 22 m is stranded forever. (`EnemyAiTests`, `scenario hunt`)
2. **Persist-before-publish** — session side effects are restored on any failed save, and the
   command is retryable (`PersistenceTests`, `RobustnessTests`).
3. **Idempotent commands** — the same `commandId` must not act twice or regrant loot.
4. **Interior coordinate space** — combat/robbery/PvP are refused indoors; interior positions must
   never be compared to outdoor ones.
5. **Viewer-scoped containers** — never send another player's trunk or another room's chests.
6. **Content hash guard** — a divergent client is refused at join, never silently mixed.
7. **Atomic save** — never write the save in place; the temp+replace path and lock file are the
   crash guarantee.
8. **Determinism** — no wall clock, no randomness, no dictionary-order ties in rules or AI.
9. **Additive contracts** — old Unity clients must keep working; unknown fields are ignored.
10. **Rate limiting** — 429 must remain a "slow down" signal, not a disconnect, and must not be
    removed to "fix" a test.

## 6. Suggested first week for a new agent

1. Read `HANDOFF.md`, `ARCHITECTURE.md`, then `Enemies.cs` + `EnemyAiTests.cs` (small, self-contained,
   high signal).
2. Run the three verification levels once, unmodified, and record the numbers.
3. Do §1.A (search sweep) as the first change: it is the smallest complete vertical slice and it
   exercises code, tests and the scenario harness together.
4. Then pick exactly one of §2. Save backup/recovery, the four-session soak, the performance
   profile **and** the save-cost rewrite (single `File.Replace`, save p50 9.5 → 3.3 ms in
   `Docs/PERFORMANCE.md` §6) are all done; pick from what remains in §2 instead.
5. ~~Delete the dead `CrimeService`/`VehicleService` surfaces~~ **done** — both files are gone
   from `Server/` and nothing referenced them.
6. Rebuild the Unity player on a licensed machine and run the manual QA list in
   `DEBUG_AND_POLISH_PLAN.md`; that is the only way the client rows in this doc can move.

## HUD and menu redesign (in progress)
- Done and seen on screen at 1280x720 in a review player: play HUD, title card, journal tabs (Pack, Skills, Quests), map,
  property card; EditMode 172/172 passed.
- Slice 3 done: shop/market, crafting, dialogue, container and trade now share one card system
  (`FarmUiPanels.cs`: title + reason, rule line, framed columns, Close bottom-right). Checked on screen at 16:9, 21:9
  (2560x1080), 4:3 (1024x768) and phone landscape (1600x740); EditMode 172/172 passed.
- Review harness: `StorybookFarm.exe -uiPreview <folder>` writes a screenshot of every panel and quits (inert otherwise).
- Still to do: the map key's glyphs are clipped by the row's rounded end; the dialogue card has spare space above its buttons.
- Restart pass (wood and paper material, icon tiles, health medallion): on screen at 16:9, 4:3, phone landscape; EditMode
  not rerun (editor held the lock). Map key glyphs still clip at the row end; journal Pack page is sparse.
- Pixel layout pass (hearts and needs bottom-centre, quest tracker right edge): seen at 16:9 and 4:3; EditMode not rerun.
