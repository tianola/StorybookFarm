# Handoff history (moved out of HANDOFF.md on 2026-12-05)

These sections were the long body of `HANDOFF.md` up to 2026-12-05. They are kept word for word
so no evidence path or ruling is lost. They describe the state at the time each line was written;
for the current state read `HANDOFF.md`, `Docs/OPEN_WORK.md` and `Docs/CHANGELOG.md`.

## Verified-state table as of the morning of 2026-12-05

| Item | State | How it was checked |
| --- | --- | --- |
| Server build | **0 warnings / 0 errors** (`dotnet build Server`) | run in this checkout |
| Test suite | **479 passed, 0 failed** (xUnit, 2026-12-05, whole working tree) | `dotnet test Tests` |
| Week economy bot | **7 days, no collapse**: spring 22.5, summer 44.5 coins/min (farm six beds + shifts) | `WeekEconomyTests`; the first-summer-day hang was a refused command rolling back a collapse (`CollapseTests`) |
| Hunt scenario | **PASS** (approach, chase, pack alert, lost sight, search, return) | full harness run below |
| Farm scenario | **PASS** (soil drain, compost, quality-adjusted sale) | full harness run below |
| Latest full scenario harness | **9/10 PASS**; profile fails worst request p99 112.401 ms against 75 ms | `Artifacts/scenarios/run-20261205-005956/`; all nine functional scenarios, including pond/hunt/soak, pass. Separate profile repeat passes at `run-20261205-010639` (worst p99 72.037 ms). No single 10/10 run yet. |
| Unity EditMode | **141 passed, 0 failed** | `Artifacts/unity-camera-min-distance-20261205.xml` |
| Pond movement | **PASS**: blocks water entry and slides along bank | `Artifacts/scenarios/run-20261204-163024/pond.json`; shared server/client swept-circle rule |
| Windows review build with Highlands real-client playtest | **succeeded** (2026-12-05) | `Artifacts/unity-highlands-playtest-build-20261205.log`; `Artifacts/Windows-review/StorybookFarm.exe` |
| Regional movement sample | **9 regions sampled offline**, one seed; Highlands camera spikes 110 before, 0 in both follow-ups | Full table and limits in `Docs/PERFORMANCE.md`; latest `Artifacts/highlands-traversal-repeat-20261205/player.log` |
| Networked Highlands encounter | **PASS**: walk from farm, observe warning, take bite, escape | `Artifacts/highlands-client-20261205/result.json`; health 100→91, warning lead .494 s; 28/90 head sight lines obstructed during regional movement |
| Real-client automated farm loop | **PASS twice**: plant/water/harvest/sell | `Artifacts/farm-client-loop-final-20261204/result.json`, four action PNGs; 8 s grow time, automated input |
| Full harness after pond collision | **9/9 PASS**, including profile | `Artifacts/scenarios/run-20261203-220035/`; pond scenario added and run separately afterwards |
| Seeded map/content alignment | **PASS: 128 seeds × 9 regions within 45 m of the shared anchors** | `SeededRegionCentersStayNearTheirSharedGameplayAnchors` (strict; do not relax) |
| Performance baseline | request p50 **0.399 ms** / p95 8.995 ms, snapshot p95 **0.150 ms** (19 KB), save p50 **9.5 ms** (4 players, 30 s) | `scenario profile`, `Docs/PERFORMANCE.md` |
| Server runtime | starts and answers real HTTP actions in `hunt` | current scenario artifact above |
| Save format | `FarmData.CurrentVersion = 7`, atomic write + one-generation `<save>.bak` + lock file | source + `PersistenceTests` |
| Unity compile | completed during EditMode run | Unity 6 `6000.6.7f1` |
| Rendered Windows tour | **15 scenes captured at 1280×720; map fix rechecked at 1024×768** | `Artifacts/tour-visible-20261203/`, `Artifacts/tour-mapfix-4x3-20261203/` |
| Hardware playthrough / phone layout | **not verified** | Automated real-client farming and short frame samples exist; they do not establish hardware controls or mobile readiness. |

Do not treat EditMode compilation as proof of visual quality, PlayMode behavior, frame rate or mobile readiness.

---

## 3a. Active goal and next action

The user's active goal is the whole game: continue improving the full map, mechanics, movement and
physics, progression and presentation toward a complete high-quality game. This is not complete.
Continue making concrete changes; do not stop at this handoff or turn the goal into a plan-only
deliverable.

**Map/content mismatch — fixed and verified (2026-12-03, later session).** `WorldGen.Site` no
longer moves a generated centre to resolve a collision: it stays within ±2 m of the shared nominal
anchor and a tight neighbour gives up radius instead (floor 18 m, else generation refuses). The
128-seed Unity sweep passes for all nine regions. Keep that strict assertion; do not relax the
45 m threshold.

**Next concrete work:** address Highlands visibility during camera transitions. The real-client
route now proves warning/bite/escape, but 28/90 head sight-line samples hit scenery. Capture the
first obstruction and distinguish smoothing across scenery from a blocked desired pose before
choosing a fix. The fallback preserves distance but may leave occlusion. Add timing evidence if >50 ms hitches recur; their cause
is not isolated. Check physical keyboard/controller/touch input, enemy warnings, room transitions,
route time, resource density and NPC access. The nine-region offline sample below does not cover
server actors, actual vehicle mounts, every route or seed. Balance regional quests after a played
week and continue the M8 depth items in `Docs/FULL_GAME_PLAN.md`.

**HTTP verification (2026-12-04 combat pass):** full run
`Artifacts/scenarios/run-20261204-165301/` completed: 9/10 PASS, including hunt/soak/profile.
The pond scenario falsely failed on a fixed-x test during valid shoreline sliding; the corrected
radial assertion passed separately at `Artifacts/scenarios/run-20261204-165439/pond.json`.
Latest full rerun `Artifacts/scenarios/run-20261205-005956/` confirms pond and all other
functional scenarios pass, but profile fails worst request p99 112.401 ms. Separate profile
repeat passes at `run-20261205-010639` with worst p99 72.037 ms. There is still no single
10/10 run. Profile samples are now saved before assertions, so a failed budget preserves the
evidence; verified with an intentionally insufficient one-second run `run-20261205-010628`.

## 3b. Recent work (through 2026-12-05)

- **Harness evidence preservation (2026-12-05):** full ten-scenario run gives 9 PASS, profile
  tail FAIL at 112.401 ms. It exposed `Scenario-Profile` writing samples only after assertions,
  losing the detailed data precisely on failure. Moved writing before checks; thresholds unchanged.
  An intentional one-second insufficient-load failure now preserves one sample. Normal 30-second
  repeat passes all ten profile checks: request p95 8.730 ms, final p99 21.528 ms, worst sample
  p99 72.037 ms; save p95 22.631 ms. These are separate runs, not a 10/10 full gate. Early
  percentiles include join/startup requests cumulatively; dropping the first sample does not
  remove those observations from later percentiles. See `Docs/PERFORMANCE.md` for limits.
- **Actual Highlands encounter (2026-12-05):** opt-in `-highlandsPlaytest <directory>` walks from
  farm spawn to (-8,-200), approaches the live wolf through snapshots, observes its windup,
  takes a bite, then walks to (-8,-180) and verifies targeting ends. No spawn override, synthetic
  actors, damage injection or vehicle grants. Built player passes in 70.4 s, seed 341446286:
  warning observed .494 s before its due time, authoritative bite timestamp equals that due
  time, health 100→91, escape confirmed. `Artifacts/highlands-client-20261205/result.json`
  and four PNGs; reviewed arrival/warning/escape, player and warning ring visible in those
  captures. Visibility diagnostics still record 28/90 obstructed camera-to-head segments during
  the regional portion; minimum camera/head distance 8.33 m. This count is diagnostic, not a
  pass condition, percentage of gameplay frames or proof of human readability. First five
  blockers are logged. Build: `Artifacts/unity-highlands-playtest-build-20261205.log`.
  Both owned player/server processes stopped after completion. Hardware input remains untested.
- **Regional camera traversal (2026-12-05):** added offline `-cameraProbeRegion <BiomeId>`
  for all nine wild regions using seed 20261023. The initial visible 1080p RX580/D3D11 batch
  records frame p95 3.6–4.4 ms, zero hitches, but 110 angular spikes in Highlands. Its final
  obstruction fallback could collapse the camera near the look target. It now only shortens
  to a clear distance of at least 6 m; otherwise it retains the desired pose, possibly occluded.
  Enclosed-subject regression added; Unity **141/141**, Windows build succeeds. Highlands
  follow-ups both record **0 spikes**: first p95 4.2 ms/max 133.3 ms with 2 hitches; repeat
  p95 4.1 ms/max 9.1 ms with 0 hitches. Tail cause remains unknown. Evidence/table/reproduction:
  `Docs/PERFORMANCE.md`, `Docs/DEVELOPMENT_WORKFLOW.md`. Other eight regions were sampled before
  this fallback change; no claim that all nine were rerun afterwards. Probe phases use speed
  multipliers, not real offline mounts or server enemies. Short numeric samples do not establish
  human camera comfort or continuous player visibility.

- **Moving camera comfort (2026-12-05):** the obstacle-aware networked route initially recorded
  395 translational spikes. CameraFollow allowed 10.5 m/s at walk and 13.65 on a bike, above
  the existing comfort checks (9 / 11.6375). MaxStep now respects those limits and leaves a
  .00005 m float-rounding margin. Two tests failed before and pass after (140 Unity tests).
  The rebuilt networked route records 0 spikes, max correction .061 m, frame p95 5.0 ms at
  1080p on RX580/D3D11. Evidence: `Artifacts/camera-transition-fixed-20261205/player.log`;
  before: `camera-transition-net-20261205/player.log`. A full-run hitch remains outside the
  narrower 15-second frame sample. Dense-region traversal and human comfort review remain open.
- **Full-body market framing (2026-12-05):** camera clearance checks both the upper-body volume
  and a lower-body sight line, tries lateral/orbit poses and lower angles under awnings before
  elevation/close fallback. The full-farm geometry regression now requires a market pose over
  10 m away below the awning. Real-client farm loop passes at
  `Artifacts/farm-camera-framing-20261205/result.json`; reviewed `4-sell.png`, with the complete
  avatar visible and no tight zoom. A post-capture 15 s sample at 1280×720 on RX580/D3D11 gives
  frame mean 2.3 ms, p95 2.6 ms, max 8.6 ms; GPU mean 1.7 ms/p95 2.2 ms, uncapped development
  player. This is a stationary market sample, not dense traversal/transition comfort proof.
- **Market camera clearance (2026-12-05):** `CameraObstacles` registers scenery mesh colliders
  on layer 30 and queries both faces. FollowCamera resolves its desired pose before smoothing,
  trying elevated positions before a closer fallback. Diagnostics identified the actual blocker
  as the late-built chicken-coop roof; it is now registered before moving hens are created.
  Tests cover unrelated geometry, both sides of a surface, coop coverage and hens exclusion.
  Full farm construction in EditMode exposed parent-before-child cleanup in CombineBranch;
  destroyed child references are now skipped. Unity 138/138, Windows build succeeds.
  Real-client farm scenario still passes (`Artifacts/farm-camera-elevation-20261205/result.json`).
  Its `4-sell.png` now shows the avatar's head/torso; framing is closer and part of the legs is
  still behind the roof. Camera comfort, dense scenery cost and broader occlusion remain open.
- **Real-client farm loop (2026-12-04):** `-farmPlaytest <directory>` uses FarmGame input and
  FarmSession commands against a real fresh server. First run passes plant/water/harvest/sell,
  seeds 6→5, coins 30→43, sale value 13. Evidence:
  `Artifacts/farm-client-loop-20261204/result.json`, water/harvest/sale PNGs. Server grow time
  was 8 seconds for this scenario. The market screenshot shows a foreground roof obscuring
  the avatar; camera/scenery occlusion remains open. This is automated input, not a physical
  keyboard/touch validation. `Docs/DEVELOPMENT_WORKFLOW.md` gives reproduction steps.
  Final rebuilt run also passes at `Artifacts/farm-client-loop-final-20261204/result.json`,
  with all four action PNGs after spacing captures between commands. Owned processes stopped.
- **Marker surface clearance (2026-12-04):** upward-facing halos were still placed at y=.035,
  below raised region plates (.05) and interior floors (.16). External halos now clear the
  region top even at the bottom of enemy bobbing; room halos use `InteriorView.FloorTop + .035`.
  Both geometric regressions failed before the change and pass after (135/135 total).
  Evidence: `unity-marker-height-before-20261204.xml`, `unity-marker-height-20261204.xml`.
  Interior/raised-region rendered playtesting remains open.
- **Interrupted touch gestures (2026-12-04):** the joystick now resets pointer ownership, axes
  and handle when disabled, paused or losing application focus. Foreign pointer drags/releases
  no longer move/reset the owner's handle. This prevents a lost pointer-up leaving stale
  movement when the pad returns. Two new regressions pass (135 Unity tests total), covering
  cancellation, a new pointer taking ownership and another finger's release. This does not
  explain or validate the earlier native automation movement attempt; hardware/touch playtest
  remains open.
- **Interactive HUD review (2026-12-04):** launched the normal Windows player against a private
  temporary save at `Artifacts/interactive-farm-20261204/`. Clicked Journal and its Close button
  successfully. The guide overlapped target/mode rows at 1280×720; moved it to a centred row
  below those controls and needs, widened its text area, rebuilt and visually verified the normal
  player's guide no longer overlaps. An unrelated topmost software licensing window obscured
  part of the screen; it was not touched. Keyboard and drag movement were not confirmed, so
  this is not a completed farming playthrough. Owned player/server processes were stopped.
- **Combat rendering review and fixes (2026-12-04):** the ground halo mesh faced downward,
  hiding warnings from an overhead camera. Reversed the triangle winding and added a normals
  assertion in the view regression. Enemy health bars/intent now face the camera instead of
  rotating edge-on with the body. `-combatReview <directory>` runs an isolated synthetic-snapshot
  fixture using the shipping views, with idle/chase/prepare/flee PNGs and no server/save.
  Reviewed `Artifacts/combat-status-fixed-20261204/3-preparing.png`: visible ground rings and
  readable horizontal health bars. This verifies rendering, not real combat timing or control.
  Unity 133/133 and Windows build pass; final evidence paths are in the verification table.
- **Actor state review (2026-12-04):** inspected NPC and wildlife snapshot application after the
  enemy position bug. Added a real view test for scheduled NPC relocation, sleeping/waking
  bedroll and quest halo state, wildlife convergence and resting pose. Existing behavior passes;
  no production actor logic changed in this follow-up. Unity 133/133 at
  `Artifacts/unity-actor-states-20261204.xml`. This is geometry/state evidence, not a played review.
- **Moving enemy views (2026-12-04):** the client previously retained each enemy's first
  snapshot position, and unrigged beasts returned to that position each tick. `EnemyView` now
  interpolates snapshot coordinates, faces its movement direction, keeps bobbing separate from
  horizontal travel and snaps on revival/large corrections. The warning halo is parented to
  the moving enemy. The view regression failed before the fix (expected x=14, actual x=10).
- **Close-range attack warning (2026-12-04):** autonomous bites require at least 600 ms of
  uninterrupted close-range preparation as well as their existing cooldown. Leaving reach,
  losing visibility, entering safety/interiors or changing prey cancels preparation. Additive
  enemy snapshot fields `attackAtUnixMs` and `attackRadius` drive a ground warning halo. Server
  tests pin warning-before-damage and cancellation/re-entry; suite 352/352, Unity 131/131,
  Windows build succeeds. The warning's rendered combat readability still needs a player review.
- **Moving client sample (2026-12-04):** the 1080p hub route measured offline frame p95 5.2 ms,
  max 6.0 ms; networked p95 5.3 ms, max 13.5 ms over 15 seconds. Real server mounts are
  confirmed (bike 6.6 m/s, car 14.8 m/s); maximum correction is 0.078 m. The full networked
  camera report has one >50 ms hitch outside the narrower frame sample; cause remains open.
  `Docs/PERFORMANCE.md` links logs and reproduction settings. Camera probes now skip PNG
  captures when measuring performance. Dense far-region traversal and combat remain unmeasured.
- **Client performance sample (2026-12-04):** Pinewood held at 1080p on RX 580/D3D11 in a
  development player, uncapped, 20 s after 5 s discard: frame mean 5.8 ms, p95 16.6 ms,
  max 21.2 ms; GPU mean 5.2 ms/p95 14.5 ms. `Docs/PERFORMANCE.md` records settings and limits.
  Single-stop performance tours now hold the camera instead of re-solving it every 2.4 s.
  Probe logs identify elapsed-frame metric, resolution, device, build mode, cap and VSync.
  Moving gameplay/streaming and other scenes remain unmeasured.
- **Visible modal focus (2026-12-04):** `ControlFocus` draws a dark outline around the selected
  control and removes it on deselection/disable. Navigation tests verify the outline follows
  selection (131/131 total). `SampleTour -gamepadReview` creates a virtual gamepad for review;
  a visible Windows player capture shows the selected map close button at
  `Artifacts/tour-gamepad-focus-20261204/12-map.png`. This proves rendered focus on the map,
  not hardware navigation through every panel.
- **Modal controller navigation (2026-12-04):** `ModalNavigation` gives the active panel a
  cycle of available controls, excludes hidden/disabled controls and background HUD buttons,
  preserves a valid selection and repairs one removed by a dynamic content refresh. A connected
  gamepad gets the first available control on opening; mouse-only use does not take focus.
  Closing clears the panel's selection so Submit returns to gameplay. Three regression tests
  pass (131 Unity tests total). Physical controller behavior and focus styling need review.
- **Gamepad exploration inputs (2026-12-04):** left stick/D-pad now join keyboard and touch
  movement, with magnitude capped at one across devices. South interacts, North opens journal,
  Select opens map and East closes panels/build mode. Typing, panel and connection gates apply;
  an active UI selection owns Submit so South does not also dispatch a world action. Full
  controller menu navigation, rebinding and hardware playtesting remain open.
- **Indoor prediction (2026-12-04):** rooms start at x=400, outside the outdoor ±300 bounds.
  The client previously clamped each predicted step back into the outdoor map, then reconciled
  toward the room. Prediction now clamps to the snapshot's room rectangle, and a change of
  interior snaps to the authoritative position before prediction and camera placement. If the
  room catalogue has not arrived, indoor prediction waits. Unity regression tests cover room
  walls and both doorway directions (128/128 total). Active player handling still needs review.
- **Pond movement (verified 2026-12-04):** `Shared/Runtime/WorldCollision.cs` supplies one swept
  circle with tangent sliding for the authored village pond, used by server movement and client
  prediction. `WorldGen` uses its position/radius too. Server tests cover bank stopping, sliding
  and a step that crosses the entire pond; Unity tests cover prediction. Existing nine HTTP
  scenarios pass, and the added `pond` scenario passes separately. Buildings, generated props,
  regional water, slopes and interior prediction still need collision/traversal work.
- **Ruins approach landmark:** added a broken stone gateway and approach slabs in
  `OpenWorldView.Ruins`. Windows build succeeded; reviewed
  `Artifacts/tour-ruins-gate-20261203/09-ruins.png`. The gateway is visible from the established
  tour camera. Geometry remains decorative until shared collision covers it.
- **Rendered review and map legibility (later 2026-12-03):** built the current Windows player and
  captured the 15-stop tour at 1280×720. The map's 11-entry legend overflowed its card and the
  close button covered the last row. `FarmUi.WorldMap` now uses 30-unit rows on 31-unit centres;
  a rebuilt player capture at 1024×768 shows every name and a clear close button. The first
  hidden-window capture was black; use a visible player for future render evidence. This tour
  does not verify active play or frame time.
- **Soil and produce quality:** save v7 adds soil richness and quality per harvest crate; harvest
  drains richness, fallow time recovers it, one crate composts a bed, and quality changes sale
  value. Migration, `Tests/SoilTests.cs`, and `scenario farm` cover the slice.
- **Regional quests:** Pinewood, Marsh and Badlands have local quest givers and objectives bound
  to specific node IDs, so gathering the same item elsewhere does not count.
- **Regional map placement:** Wood, Grotto, Coast, Meadow, Highlands and Ruins content moved out of
  the hub; Bran/Ada schedules follow those regions by day/night; wolf pack spacing and scripted
  playthrough routes were adapted.
- **Enemy feedback:** client chase/flee markers distinguish authoritative enemy states; readable
  size and occlusion still need player-side verification.
- **Shared region anchors:** added `Shared/Runtime/WorldRegionAnchors.cs`, wired `WorldGen` to it,
  and added server content-anchor plus Unity multi-seed tests. Server is green at 344 tests; Unity
  found the Marsh seed-0 drift above (122/123).
- **Map alignment fix (later 2026-12-03):** centres are clamped to their anchors and radius gives
  way instead of scenery moving away from its content; Unity EditMode is green across all 128 seeds.
- **Regional givers for the last four regions (later 2026-12-03):** Sela (Coast, node 16), Willa
  (Meadow, node 26), Corin (Highlands, node 19) and Isolde (Grotto, node 13), each bound to its
  own node and gated by the region's tool. Rewards feed the crafting loop (wool, pickaxe, splint).
  `QuestTests` theory now covers all six regional rows; server and Unity anchor tests include the
  four new posts.
- **Reconnect against a rewound world (later 2026-12-03):** a server restarted on a fresh save or
  on the one-generation backup hands back a lower revision; the client's stale-revision gate used
  to reject every snapshot and burn the whole reconnect budget. A join (and a paused resume) now
  rebases the gate once; `ClientLogicTests.RejoinRebasesTheGateWhenTheWorldRolledBack` pins it.
- **Long-route scenario support:** `Tools/scenarios.ps1` resolves wolf post from the snapshot,
  uses a far-map approach, keeps both sessions active during travel and allows longer routes.
  `hunt` passed at `Artifacts/scenarios/run-20261203-161542/hunt.json`.

---


## 4. Repository map

```
Server/                 authoritative game (ASP.NET Core, net8.0)
  AppHost.cs            HTTP endpoints, rate limits, diagnostics, content bootstrap
  FarmService.cs        the world lock, sessions, transactions, snapshot assembly
  GameRules.cs          every non-farm action (combat, economy, quests, social, vehicles)
  FarmRules.cs          the six-plus farm beds, seasons, market pricing
  Profile.cs            persisted player progression + survival/skill rules
  Enemies.cs            server-side enemy AI (perception, memory, pack, search)
  FarmData.cs           persisted world document + version migrations
  FileFarmStore.cs      atomic persistence, size limit, single-writer lock
  Npcs.cs / Rhythm.cs   villagers, daily posts, daily quest steward
  Interiors.cs          room catalog, entry rules, containers (chests, trunks)
  Items.cs              item and recipe catalogs (plus mod registration)
  GameWorld.cs          authored layout: nodes, enemies, vehicles, POIs, bounds
  Content/              data-only mod pack loader
  Trades.cs, Pings.cs, Emotes.cs, CrimeService.cs, VehicleService.cs, ...
  CommandJournal.cs     optional record/replay of commands (dev only)
  Diagnostics.cs        loopback-only percentiles and counters
Shared/Runtime/         Contracts.cs, WorldRegionAnchors.cs + asmdef
Client/Assets/Scripts/  Unity view: FarmSession, FarmGame, FarmUi, GameplayView, views
Client/Assets/Editor/   StorybookBuild (menu items), scene + paint-pass builders
Tests/                  xUnit: rules, HTTP, persistence, fuzz, invariants, AI
Tools/scenarios.ps1     end-to-end harness (10 scenarios)
Tools/camera-probe.ps1  camera measurements
Docs/                   design, art direction, plans, and this handoff set
Mods/sample-pack/       example data-only content pack
Artifacts/              build/test/scenario outputs (not source)
LocalData/              save file, lock file, launcher and server logs
```


## 7. Known gaps (details in `Docs/OPEN_WORK.md`)

- Enemies bite on their own since 2026-11-28 (server tick, `Tests/WorldTickTests.cs`). Fleeing
  wildlife and target switching are server-tested; their client presentation still needs playtesting.
- The Unity client still polls through its 10 Hz `/api/move` heartbeat; it does not use the
  `/api/stream` WebSocket yet.
- A hunt cut short by the 22 m leash now quarters the ground where the tether stopped it (swept
  legs clamped inside the leash) and then walks home, ignoring that prey until it is back on its
  post (`df6a976`; `EnemyAiTests.A_hunt_the_tether_stops_sweeps_...`).
- Full hardware playthrough and mobile layout are open. Server profiles and short client frame
  samples exist in `Docs/PERFORMANCE.md`; combat, longer regional routes and hitch causes remain open.
- Save backup/recovery and the four-session soak are **done**: every save rotates one
  `<save>.bak` (`Load` recovers from it), and `scenario soak` drives four clients under load with
  budgets on save size, 5xx, wire size and idle prune.
- Check `git status` before touching the worktree; preserve any existing edits.
