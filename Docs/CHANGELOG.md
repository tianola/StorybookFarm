# Changelog

Dated record of what changed in the repository and why, newest first. One entry per working day,
grouped by layer, one line per file. `HANDOFF.md` is the entry point for taking over the project;
this file is the history of how it got to where it is. Commit hashes point at the code, not at the
document, so a squashed or amended branch can move a hash without changing what the entry describes.

---

## 2026-12-05 (late) - played-week balance by a bot

- `Tests/PlayedWeekTests.cs` (e056f77): a 7-day bot that farms, takes shifts, gathers, runs village
  quests, the chore board and the expedition chain, and hunts wolves, with every coin booked to its
  source. Pins source shares, when the week-one property is affordable, the week-two vehicles,
  combat against bandages and expedition pay against the shift rate.
- `Server/GameWorld.cs` (e056f77): every non-boss beast's coin drop doubled (wolf 6 to 12 and so
  on); bosses unchanged. Before, a hunt lost money next to gathering.
- `Tests/EconomyTuningTests.cs`: header comment now quotes the measured 46 coins a minute.
- Docs: `OPEN_WORK.md` section Q with before/after, `GAMEPLAY_SYSTEMS.md` (played week, beast
  coins), `FULL_GAME_PLAN.md` item 4, `CODEBASE_MAP.md`, `HANDOFF.md`. Server suite 480 passed.

## 2026-12-05 — documentation brought in line with the day's commits

No code changed. The docs now match commits `023be7c` to `1bc43ab`.

- `HANDOFF.md`: rewritten short. Start-here pointer, current state table (479 tests re-run on a
  copy of the working tree), a table of the day's milestones with their tests and what is not
  verified, the open list, and the uncommitted camera/HUD work in the tree. The old long body
  moved word for word to `Docs/HANDOFF_HISTORY.md`.
- `Docs/OPEN_WORK.md`: §0 status and ordered open list; DONE sections H–P for the day's work;
  hardening rows for save migration and the 4-hour soak; mis-encoded dashes and section signs fixed.
- `Docs/FULL_GAME_PLAN.md`: M7 post-processing and character motion, M8 economy, combat, story and
  ruins, M9 performance, soak, save migration, boot backups and the main menu marked with their commits.
- `Docs/GAMEPLAY_SYSTEMS.md`, `Docs/ARCHITECTURE.md`, `Docs/HTTP_API.md`, `Docs/CODEBASE_MAP.md`,
  `Docs/PERFORMANCE.md`, `README.md`, `.memory/STATE.md`: new verbs, endpoints, files, save v8 and
  the open items.

### Also on 2026-12-05, not covered by an entry above

- `023be7c` seasonal sale prices (`FarmRules.DemandPercent`), season-shifted crop quality, hen feeding.
- `51ea451` colour grade moved into `StorybookVolumeProfile`; farm and combat commands play their own motion.
- `75418b8` main menu: Continue, New game (archives the old farm), Quit; `GET /api/save`, `POST /api/new-farm`.
- `50d714f` save versioning (`CurrentVersion = 8`, `SaveMigrations`) and 5 dated boot backups.
- `2989555` six-arc chain and the two ruin vault levels behind keys.
- `97aea31`, `d598356` hearth cooking; `47207ac` cottage tier; `7c8117d` hillside cabin; `4416a86` in-world offers (`Docs/HOME.md`).
- `5ca1991`, `34b8825`, `248ebf8` beasts, bosses, telegraphs, hit-stop, i-frames, join catalogue.
- `1a1ed48`, `0d8b4e2`, `d2f5535` Unity `BeastViewTests`; own silhouettes for the ram, stag, matriarch and
  frostmane, the two dog-framed ones tinted through a property block.
- `b25aa5b` `Tools/beasts-live.ps1`: a scratch server on its own port, a real player over HTTP; the Meadow
  ram's charge is announced with its aim and a 7 m lane, a player who steps out is unhurt, one who stays is hit.
- `0c1b43d`, `3b21ae3`, `d4583d4`, `eb86bb1` a second phase at half health for all nine region bosses
  (`CombatRules.PhaseTwo`), added to a rotation that stays whole; `CombatTests` keep each one distinct and readable.
- `6eeedbd` expedition pay by route length (`ExpeditionRouteTests`).
- `85e61bc`, `d9fa51d` economy tuning; `9032edc` pond collision.
- `56f32b9` soak harness; `2618256`, `4f4737c`, `8d4def9` client perf probe and Pinewood findings.

---

## 2026-12-05 — a collapse survives a refused command; the week bot reaches summer

The economy bot hung on day 6, the first day of summer. Summer itself was not the cause: the bot
never ate or drank, so its health ran out about seven game days in. Its next command, an office
shift, found the collapse, moved it to the homestead and was then refused for being away from the
office. A refusal rolled the whole command back, revival included, so the bot stayed at the office
with 0 health and every later command collapsed and failed the same way. The bot also skipped its
5 s wait after a refused shift, so the clock never moved.

- `Server/GameRules.cs`, `Server/FarmService.cs`, `Server/FarmRules.cs`: a refused command that
  found a collapse now saves the revived profile and keeps the homestead respawn
  (`CommandOutcome.Commits`); everything else the command touched is still rolled back.
- `Tests/CollapseTests.cs` (2): the refused command keeps the collapse, also across a restart. Both
  fail on the old code.
- `Tests/WeekEconomyTests.cs`: plays the full week, drinks at the well, waits after a refused
  shift, and pins spring 18-28 and summer 36-54 coins a minute (measured 22.5 and 44.5, no
  collapse).
- `Docs/GAMEPLAY_SYSTEMS.md`: collapse rule and the week figures.

---

## 2026-12-05 — property: land, barn, well and decorations

The farm can now grow past its first fence. The server takes `upgrade` (land, barn, well),
`placeDecor` and `removeDecor`; a `property` block rides on every snapshot; and `U` opens a screen
that buys and places them. Full description in `Docs/PROPERTY.md`.

- `Server/FarmUpgrades.cs`, `Server/FarmRules.cs`, `Server/FarmService.cs`, `Shared/Runtime/Contracts.cs`:
  the three upgrades, the decoration shelf, the property line for new beds, the barn cap on harvest
  and the well's effect on growth. Commit `90aa387`; save version 8 and `TierCovering` came with
  `50d714f`.
- `Client/Assets/Scripts/FarmUiProperty.cs`, `PropertyMenu.cs`, small hunks in `FarmUi.cs` and
  `FarmGame.cs`: the screen, build-mode placement and Take down nearest. Commit `08e2ae2`; Escape
  closing it followed.
- Tests: `FarmUpgradeTests` (8), Unity `PropertyMenuTests` (9) and `PropertyPanelTests` (2). The
  decoration shelf is pinned on both sides.
- `Client/Assets/Scripts/FarmDecor.cs`, `FarmWorld.cs`, `FarmGame.cs`: placed decorations are drawn where
  they stand and the property line shows as gold-capped posts while placing. `FarmDecorTests` (8).
- `Client/Assets/Editor/PropertyReview.cs`: renders the farm, each decoration and the screen to PNGs without a
  server (see `Docs/PROPERTY.md`). Its first run found the property line leaving a stale ring in edit-mode
  renders and the line posts blending into the fence, so the posts are now taller with ivory caps; the
  flower bed uses the kit flowers.
- Charm now adds one percent per four points to crop sales, capped at ten (`FarmUpgrades.CharmBonusPercent`,
  `charmBonusPercent` in the snapshot, shown on the screen). No decoration means the old price exactly.
- Not done: the scarecrow, bench and fountain are plain shapes.

---

## 2026-12-05 — follow-camera scenery clearance

- `Tools/scenarios.ps1`: preserve profile samples before assertions. The full harness passes
  nine functional scenarios but fails profile worst p99 112.401 ms
  (`Artifacts/scenarios/run-20261205-005956/`); formerly that failure lost the sample file.
  Intentional one-second failure now preserves evidence (`run-20261205-010628`). Normal profile
  repeat passes separately (`run-20261205-010639`), worst p99 72.037 ms against unchanged 75 ms.
- `HighlandsPlaytest`, `FarmBootstrap`: added opt-in actual-client walking/wolf/escape scenario.
  Windows build succeeds (`Artifacts/unity-highlands-playtest-build-20261205.log`); first run
  passes in 70.4 s with normal HTTP movement, health 100→91 and .494 s observed warning lead.
  Four PNGs/result: `Artifacts/highlands-client-20261205/`. Sight-line diagnostics still find
  scenery in 28/90 regional samples; continuous player visibility remains open. This uses
  automated axes, not physical controls, and is not a frame-time benchmark.
- `FarmBootstrap`, `FarmGame`: added offline `-cameraProbeRegion <BiomeId>` to start the normal
  scripted camera route at a seeded wild-region centre. Sampled all nine regions at 1080p on
  RX580/D3D11; initial frame p95 3.6–4.4 ms, zero hitches. Highlands exposed 110 angular spikes.
- `CameraObstacles`: keep at least 6 m when shortening the final fallback; if no clear pose is
  found closer obstacles retain the desired framing. This avoids collapsing onto the look target
  but can leave occlusion unresolved. Added enclosed-subject regression; Unity 141/141 at
  `Artifacts/unity-camera-min-distance-20261205.xml`; Windows build succeeds at
  `Artifacts/unity-region-camera-build-20261205.log`. Two Highlands follow-ups both record
  0 spikes; first has 2 hitches/max 133.3 ms, repeat has 0/max 9.1 ms. Cause remains open.
  Detailed region table and limits in `Docs/PERFORMANCE.md`; no post-fix rerun of the other eight.
- `CameraFollow.MaxStep`: constrained walk/bike catch-up to the existing comfort ceilings;
  obstacle avoidance could otherwise move at 10.5 / 13.65 m/s against limits of 9 / 11.6375.
  Added two failing-before regressions and a small rounding margin. Unity 140/140 at
  `unity-camera-speed-final-20261205.xml`; Windows build succeeds at
  `unity-camera-speed-build-20261205.log`. Networked 1080p route records 0 spikes after 395
  before, with unchanged probe thresholds. Frame p95 5.0 ms; one full-report hitch remains.
- Extended camera clearance with lower-body sight checks and lateral/orbit/lower-angle poses.
  The market awning edge was only .26 m from the head query and defeated vertical-only search.
  Full-farm regression now checks a market pose over 10 m away; Unity 138/138 at
  `unity-camera-framing-final-20261205.xml`. Windows build succeeds at
  `unity-camera-framing-build-20261205.log`. Real-client farming passes, and reviewed
  `Artifacts/farm-camera-framing-20261205/4-sell.png` shows the full avatar. After captures,
  a 15-second 720p market sample records elapsed-frame p95 2.6 ms, max 8.6 ms.
- Added `CameraObstacles` and scenery registration in farm/world/chunk builders. Camera-only
  layer-30 mesh colliders do not add server movement rules. Queries include reverse faces,
  try elevated desired poses and fall back to a closer pose before camera smoothing.
- Registered the late-built coop before its moving hens. Playtest diagnostics identified this
  roof as the unregistered object hiding the market avatar. A full-farm EditMode regression also
  found stale child references during immediate parent destruction in `CombineBranch`; cleanup
  now skips those references.
- Unity 138/138 (`unity-camera-elevation-20261205.xml`); Windows build succeeds
  (`unity-camera-elevation-build-20261205.log`). Real-client farm loop passes at
  `Artifacts/farm-camera-elevation-20261205/result.json` with seeds 6→5 and coins 30→43.
  Reviewed `4-sell.png`: head and torso visible, closer framing, legs still partly occluded.
  Broader camera comfort, full-body visibility and performance review remain open.

## 2026-12-04 — pond collision verification and ruins approach

- `FarmPlaytest.cs`, `FarmBootstrap`, `FarmGame`: added an opt-in real-client farm scenario
  (`-farmPlaytest <directory>`), driving movement and the four normal commands against a real
  server. Initial run passes: one seed consumed, quality-adjusted sale 13 coins, balance 30→43.
  Result and PNGs: `Artifacts/farm-client-loop-20261204/`. This exercises the client loop,
  not keyboard/touch hardware. The sale screenshot exposes foreground roof occlusion of the
  local avatar; tracked in open work.
  Final rebuilt run passes again with four action captures at
  `Artifacts/farm-client-loop-final-20261204/`; build log:
  `Artifacts/unity-farm-playtest-final-build-20261204.log`.
- `WorldMarker.cs`, `InteriorView.cs`: raised halos above region plates and room floors instead
  of leaving them at .035 m below the visible surface. Exterior clearance accounts for the
  enemy's downward bob; interior placement shares a named floor-top constant with its planks.
  Two geometric regression assertions failed before the fix and pass afterwards; Unity 135/135
  at `Artifacts/unity-marker-height-20261204.xml`.
  Windows review build succeeds at `Artifacts/unity-marker-height-build-20261204.log`.
- `TouchControls.cs`, `PointerStick`: cancel a gesture on disable/focus loss/pause; reset axes
  and handle together. Drag/release report whether they belong to the owning pointer, so a
  second finger cannot move or release its handle. Two Unity regressions pass (135/135 total,
  `Artifacts/unity-joystick-20261204.xml`). Real touch handling still needs a device playtest.
  Windows review build succeeded: `Artifacts/unity-joystick-build-20261204.log`.
- `FarmUi.cs`: an interactive normal-player review showed the newcomer guide overlapping the
  target/mode text. The guide now has its own wider row below the header/needs. Rebuilt and
  visually verified at 1280×720; `Artifacts/unity-guide-layout-build-20261204.log` records build
  success. Journal opens/closes by click. Keyboard/drag movement and a full farm cycle were not
  verified; an unrelated licensing window remained over the lower-left screen.
- `WorldMarker.cs`: corrected downward-facing halo triangles; new mesh-normal assertion protects
  overhead visibility. `GameplayView`: health/intent anchors billboard toward the camera while
  enemy bodies rotate. `CombatReview.cs` and `FarmBootstrap` add a save-free, offline rendering
  fixture (`-combatReview <directory>`) with synthetic snapshots. Reviewed final 1280×720 PNGs
  at `Artifacts/combat-status-fixed-20261204/`; warning rings and health bars are visible.
  Unity 133/133 (`unity-combat-render-final-20261204.xml`) and Windows build pass
  (`unity-combat-status-build-20261204.log`). Real encounter timing/playability remain open.
- `EnemyViewTests.cs`: added adjacent NPC/wildlife view coverage after finding the enemy-position
  bug. Tests verify scheduled relocation, sleep/wake bedroll and quest-halo transitions,
  animal movement convergence and rest. Existing behavior passes; Unity 133/133 at
  `Artifacts/unity-actor-states-20261204.xml`. No production code change for this follow-up.
- `GameplayView.EnemyView`: fixed enemies remaining at their initial snapshot position. Views
  now interpolate new server positions and face travel; revival and large corrections snap.
  Added a real view regression for movement, heading, warning ownership and revival. The test
  failed before the change with expected x=14, actual x=10.
  Final Unity suite passes 132/132 (`unity-enemy-motion-final-20261204.xml`); Windows build
  succeeds (`unity-enemy-motion-build-20261204.log`).
- Combat-pass HTTP run completed at `run-20261204-165301`: 9/10 PASS including hunt, soak,
  profile. The pond assertion's corrected version passes separately at `run-20261204-165439`.
- `Enemies.cs`: autonomous bites require a 600 ms close-range windup, cancelled by losing reach
  or a valid visible target. Existing bite cooldown still applies. `EnemySnapshot` adds attack
  time/radius; `GameplayView` shows a ground warning halo during preparation. Two server
  regressions cover advance warning and cancellation/re-entry. Server 352/352, Unity 131/131
  (`unity-combat-warning-20261204.xml`), Windows build succeeds
  (`unity-combat-warning-build-20261204.log`). Combat render review remains open.
- `scenarios.ps1`: pond bank assertion now checks distance to the circular boundary. A fixed
  x limit falsely failed when a slightly off-centre approach slid along the bank; collision
  radius assertions remain unchanged.
- `FarmGame.CaptureProbe`: skips screenshot encoding during performance probes. Built the
  Windows review player (`unity-moving-perf-build-20261204.log`) and measured 1080p hub-route
  movement offline and networked: frame p95 5.2 / 5.3 ms, max 6.0 / 13.5 ms. The full networked
  camera report has one hitch outside the frame sample, still unresolved. `Docs/PERFORMANCE.md`
  records full scope and artifact paths.
- `SampleTour.cs`: single-stop performance runs hold their solved camera instead of solving
  again every 2.4 s. `PerformanceProfile.cs` logs hardware/settings and identifies its legacy
  CPU columns as elapsed-frame intervals. Windows build succeeds at
  `Artifacts/unity-perf-build-20261204.log`; 1080p Pinewood sample records frame mean 5.8 ms,
  p95 16.6 ms, maximum 21.2 ms. See `Docs/PERFORMANCE.md` for scope and comparison limits.
- `ControlFocus.cs`: selected modal controls get a dark outline that follows selection and
  clears on deselection/disable. Unity tests pass 131/131 (`unity-focus-20261204.xml`), Windows
  build succeeds (`unity-focus-build-20261204.log`), and the virtual-gamepad review capture
  `Artifacts/tour-gamepad-focus-20261204/12-map.png` shows the selected close button.
  `SampleTour -gamepadReview` enables this review without controller hardware.
- `ModalNavigation.cs`, `FarmUi.cs`: active menus now have controller focus and an explicit
  control cycle contained inside the modal. Dynamic disabled/hidden actions are skipped;
  selection is preserved or repaired, and released when the modal closes. Three EditMode tests
  cover containment, changing actions, close cleanup and mouse-only focus (131/131 total,
  `Artifacts/unity-modal-navigation-20261204.xml`). Hardware and visual focus review remain open.
  Windows review build succeeded: `Artifacts/unity-modal-build-20261204.log`.
- `FarmGame.cs`: added gamepad exploration inputs (stick/D-pad, South interact, North journal,
  Select map, East cancel). Keyboardless play can now reach these actions; full menu navigation
  and hardware verification remain open. Cancel uses the same close path as Escape.
  Windows review build succeeded at `Artifacts/unity-controls-build-20261204.log`.
- `FarmGame.cs`, `ClientLogic.cs`: indoor prediction uses the room's snapshot bounds instead of
  the outdoor ±300 rectangle. Door transitions snap to the server position before predicting;
  missing room metadata pauses prediction. This fixes the x=400 room being pulled toward the
  outdoor map every frame. Unity regression tests pass 128/128 at
  `Artifacts/unity-interior-motion-20261204.xml`.
  Windows review build also succeeded: `Artifacts/unity-interior-build-20261204.log`.
- `Shared/Runtime/WorldCollision.cs`: shared pond boundary, continuous collision check and bank
  sliding; server movement and Unity prediction use the same rule. Generation reads the same
  pond constants. The rule covers the authored village pond only.
- `Tests/SessionMovementTests.cs`: regression failed before implementation; now covers stopping,
  bank travel and a long step crossing the whole pond. Server suite passes 350/350.
- Unity EditMode passes 126/126 (`Artifacts/unity-collision-results-20261203.xml`).
- Existing HTTP harness passes 9/9 (`run-20261203-220035`); new `pond` scenario passes separately
  at `Artifacts/scenarios/run-20261204-163024/pond.json`.
- Windows review player rebuilt successfully with the collision changes:
  `Artifacts/unity-collision-build-20261204.log`.
- `OpenWorldView.Ruins`: broken entrance gate and stone approach make the region's landmark
  visible from its inner edge. Built and reviewed `Artifacts/tour-ruins-gate-20261203/09-ruins.png`.

## 2026-12-03 — rendered tour and map key repair

- Built a Windows review player from the current Unity source and captured the 15-stop tour at
  1280×720 in `Artifacts/tour-visible-20261203/`. The captured map showed its final two entries
  outside the key and beneath the close button.
- `Client/Assets/Scripts/FarmUi.cs`: reduced the key's row height and spacing so all 11 named
  regions stay inside the card with a separate close control.
- Rebuilt the player successfully and captured the tour at 1024×768 in
  `Artifacts/tour-mapfix-4x3-20261203/`; `12-map.png` shows all entries and the close button.
  The tour is rendered evidence only. Interactive controls, mobile layout and frame rate still
  need a played pass.

## 2026-12-03 — soil that runs out, a map that agrees with itself, staying joined across a rewind

Worked day (two sessions). Everything below went into one commit, `501618d` — 42 files,
+1415/−292. The day's work in four moves: the farm gained a soil resource behind its produce
(save v7); server-authored content moved out to the far map and the client's generated biomes were
pinned to the same anchors; the four wild regions that had scenery but no villager got quest
givers; and a client that rejoins a rewound world stops locking itself out.

### Verification

| Check | Result | Evidence |
| --- | --- | --- |
| `dotnet build Server` | 0 warnings / 0 errors | run in this checkout |
| `dotnet test Tests` (xUnit) | **348 passed / 0 failed** | run in this checkout |
| Unity 6 `6000.6.7f1` EditMode | **125 passed / 0 failed / 125 total** | `Artifacts/unity-world-results.xml` |
| Seeded alignment sweep | **PASS: 128 seeds × 9 regions within 45 m of the shared anchors** | `SeededRegionCentersStayNearTheirSharedGameplayAnchors` |
| HTTP scenario harness | **8 PASS / 1 FAIL out of 9** (`farm trade interior combat reconnect ping hunt soak profile`) | `Artifacts/scenarios/run-20261203-210252/` |
| PlayMode, rendered visuals, frame rate, mobile layout | **not verified** | no in-editor playthrough was performed in this pass |

The single failure is `profile`, and it is a load measurement, not a behaviour change: at the time
of that run the machine was at ~79% CPU and the check that tripped was the sustained-request-p99
budget (84.07 ms against a 75 ms budget). Two other `profile` runs on the same code passed at
normal load — p99 15.28 ms / p95 5.80 ms in a full run, and p99 14.51 ms / p95 2.75 ms alone on a
quiet box — with every other budget (snapshot p95, snapshot bytes, save p95) inside its limit in
all three. `Docs/PERFORMANCE.md` §3 records the variance and says explicitly that the p99 budget
measures the machine as much as the server. Nothing in the day's code changes touched the request
path's steady state.

### Rulings taken during the day

- **Code over stale notes.** `HANDOFF.md` and `Docs/PROGRESS_2026-12-03.md` still described the
  Marsh anchor drift as open and Unity at 122/123, while `WorldGen.cs` on disk already held a
  different fix and the result XML showed 124 tests. Ground truth was taken from the source and the
  artifact, the suite was re-run (125/125), and the notes were corrected rather than trusted.
- **Quest counts equal the named node's `Min` yield.** Gathering pays
  `Clamp(def.Min + (skill - 1) / 4, def.Min, def.Max)`, so an objective above `Min` cannot be
  finished in one trip at level 1. Each `gatherNode` objective was set to exactly the node's `Min`
  (1 fish, 2 stone, 3 timber, 1 crystal) so one expedition is one completed task in tests and play.
- **Content load-once, not content-per-poll.** The authored valley and catalogue are handed over at
  join (`wantsCatalog`), so the poll carries state only. That is why the numbers that matter for the
  10 Hz poll are the steady-state bytes, not the join reply's maximum (`Docs/PERFORMANCE.md` §7).
- **No threshold was relaxed to make a test pass.** The 45 m anchor tolerance, the 18 m biome radius
  floor and the 30 KB snapshot ceiling are unchanged. Where generation could not satisfy them it now
  refuses instead of silently moving a biome off its content.
- **Ambiguity in the plan read toward "the map is one world".** The plan asked for far regions and
  for alignment without specifying which side moves. The server's authored positions were treated as
  the authority and the client's generated scenery was pinned to them through a new shared file,
  because scenery that drifts from its content leaves the quest behind.

### Server and shared code

- **`Server/FarmData.cs`** — save schema `6 → 7`. `PlotData` gained `Richness` and
  `RichnessAtUnixMs`; `FarmData` gained `HarvestPoints`, the summed quality of the crates in the
  barn. A farm saved before the soil existed migrates to `StartingRichness` rather than the wire
  default of 0, which would read as ground somebody had already spent.
- **`Server/FarmRules.cs`** — the soil rules and the new `tend` verb. Constants `MaxRichness 100`,
  `StartingRichness 55`, `HarvestDrain 14`, `CompostRichness 20`, `FallowRichnessPerMinute 5`,
  `PoorSoil 40`, `QualityBonusDivisor 10`; helpers `Richness(plot, now)` (live value, so a resting
  bed visibly recovers), `Settle` (writes the recovery down so it is never banked twice), `SoilName`
  (spent/thin/good/rich), `HarvestQuality`, `HarvestValue`. Harvest now drains the bed and records
  what the ground gave; `tend` composts one crate of the barn's average quality into a bare bed;
  the market pays the flat crate price plus a tenth of the stored quality sum. Sale, plant, water,
  harvest and compost messages now state the soil and the money instead of a generic "Harvest sold."
- **`Server/GameRules.cs`** — gathering advances the new `gatherNode` objective kind alongside the
  existing item-based `gather`, keyed by node id.
- **`Server/GameWorld.cs`** — sixteen gather nodes (ids 9–26) and six enemies (wolves 0/1, golem,
  highland wolf, boar, the Ruined Warden) moved from the old village-sized coordinate cluster to
  their far-map regions: Wood, Grotto, Coast, Meadow, Highlands, Ruins. The wolf pair was also
  spaced so a pack alert and two independent sight checks are both meaningful.
- **`Server/Npcs.cs`** — Bran and Ada's home positions followed their regions, and seven new
  entries: three givers recorded from the same pass (Tamsin Pinekeeper, Moss the Ferryman, Sable
  Flint) plus the four that closed the map — Sela the Tidewatcher (145, −141), Willa the Shepherdess
  (−94, 171), Corin the Highlander (−4, −220), Isolde the Delver (113, 176). Corresponding quests in
  `QuestCatalog`, each bound to one specific node through `gatherNode` and gated by the tool its
  region already demands (rod, pickaxe).
- **`Server/Rhythm.cs`** — the hourly posts for the relocated villagers moved with them, day and
  night, so a schedule cannot put a character back at the old coordinates.
- **`Server/FarmService.cs`** — the `tend` verb is accepted and validated like the other plot
  actions; each `PlotSnapshot` now carries live `richness` and a `soil` word; the farm snapshot
  carries `harvestQuality`, `harvestQualityName` and `harvestValue`.
- **`Server/FileFarmStore.cs`** — v7 validation on load: a produce quality sum outside
  `0..Harvest × MaxRichness`, a richness outside `0..100`, or a negative timestamp is an
  `InvalidDataException`, so a tampered save fails closed instead of minting rich soil.
- **`Server/StorybookFarm.Server.csproj`** — links `Shared/Runtime/WorldRegionAnchors.cs` so the
  server's content checks and Unity's generation read one table instead of two copies.
- **`Shared/Runtime/WorldRegionAnchors.cs`** *(new, with its `.meta`)* — nine nominal region
  anchors (bearing/reach/radius/spread) shared by Unity `WorldGen` and the server's authored
  resources, enemies and NPC posts. Not part of the wire API.
- **`Shared/Runtime/Contracts.cs`** — additive wire fields only: `harvestQuality`,
  `harvestQualityName`, `harvestValue` on the farm snapshot, `richness` and `soil` on a plot. Old
  clients ignore them; C# 9 compatible for Unity.

### Client code

- **`Client/Assets/Scripts/World/WorldGen.cs`** — the fix for the map/content mismatch. `Site()` now
  takes a `WorldRegionAnchor` instead of a hand-written bearing/distance pair, keeps the centre
  within ±2 m of it, and when two regions are too tight it **shrinks the radius** instead of moving
  the centre out over its own content. The radius keeps an 18 m floor and generation throws rather
  than placing a biome that cannot hold its content. This removed the old search that walked up to
  180° of bearing offsets, which is what put Marsh 88.39 m away from its server-side nodes at seed 0.
- **`Client/Assets/Scripts/ClientLogic.cs`** — `SnapshotStore.NeedsRebase(revision)`, plus the local
  `PoorSoil = 40` mirror and the context-action rule that offers `tend` on a bare bed below it when
  the player has a crate to spare, and `plant` otherwise.
- **`Client/Assets/Scripts/FarmSession.cs`** — the rebase is applied at both join boundaries: in
  `Adopt()` after the catalogue is taken, and in `Refresh()` on a paused resume (the reply is now
  decoded once into a local so the gate can be checked before `Accept`). Without it, a server
  restarted on a fresh save, or on the one-generation backup a corrupt save recovers from, answers
  with a lower revision, the stale gate rejects every snapshot, and the reconnect loop burns its
  whole budget against a healthy server. The intra-session poll guard stays strict: only the join
  boundary rebases.
- **`Client/Assets/Scripts/FarmFocus.cs`** — the bed card names its soil and richness, and the sell
  action shows the exact coins the stall will pay instead of a bare "Sell harvest".
- **`Client/Assets/Scripts/GameplayView.cs`** — enemy intent markers above the health bar: a gold
  raised mark while `chasing`, a blue forked trail while fleeing. Shape carries the meaning, colour
  only reinforces it. Presentation still needs an in-game review.
- **`Client/Assets/Scripts/FarmGame.cs`** — `tend` added to the plot-targeted action list so the verb
  reaches the server with the right focus.

### Tests

- **`Tests/SoilTests.cs`** *(new, 8 tests)* — a fresh bed starts in middling heart and the snapshot
  names it; harvesting takes from the soil and the crates carry what it gave; the market pays more
  for richer ground; compost spends a crate and feeds a bed; compost is refused without produce, on
  a growing bed, and on ground that needs none; a bare bed recovers and the recovery is never banked
  twice; working the same bed unfed wears the ground out; a save from before v7 opens with good soil.
- **`Tests/QuestTests.cs`** — `Pinewood_expedition_only_counts_the_marked_far_stand`, and the
  regional-expedition theory extended to six rows (ferryman, prospector, tidewatcher, willa, corin,
  delver) each asserting the node, its distance from the village, the required tool, the objective
  count and the reward.
- **`Tests/WorldTests.cs`** — `Resources_npcs_and_encounters_stay_at_their_shared_region_anchors`:
  every node, enemy home and NPC day/night post must sit inside the region it is authored for,
  including the four new givers.
- **`Tests/EnemyAiTests.cs`, `Tests/EnemyCourageTests.cs`, `Tests/WorldTickTests.cs`** — approach
  routes are now derived from `GameWorld.Enemy(0)` and `GameWorld.Village` (a `Behind()`/
  `WolfApproach()` helper) instead of the old literals, so they still describe "behind the wolf's
  gaze" after the relocation.
- **`Tests/PlaythroughTests.cs`** — walks to the hunter's and Sister Ada's actual posts and iterates
  the wolf ids rather than their coordinates.
- **`Tests/GameplayTests.cs`, `Tests/HttpTests.cs`** — the sale assertions now expect the quality
  bonus (`HarvestPrice + StartingRichness / QualityBonusDivisor`) and compare the reply, the
  snapshot and the file on disk.
- **`Tests/FuzzTests.cs`** — `tend` added to the fuzzed verbs, and the ledger invariant extended to
  `harvestValue`, so the sale is an exact transfer rather than an approximate one.
- **`Client/Assets/Tests/EditMode/ClientLogicTests.cs`** — `SpentSoilOffersCompostingBeforeSowing`
  (theory over richness/crate combinations) and `RejoinRebasesTheGateWhenTheWorldRolledBack`, which
  pins the three distinct behaviours: a join rebases, a live poll still drops an older reply, a
  rebased session accepts its world.
- **`Client/Assets/Tests/EditMode/WorldTests.cs`** —
  `SeededRegionCentersStayNearTheirSharedGameplayAnchors` (128 seeds × 9 regions, 45 m) and
  `QuestPostsAndRareResourcesStayInsideTheirNamedRegions` extended with the four new givers.

### Tools and harness

- **`Tools/scenarios.ps1`** — four changes:
  1. `Stop-ScenarioServer` retries each cleanup deletion ten times at 200 ms and swallows the
     failure. With `$ErrorActionPreference = 'Stop'`, one `Remove-Item farm.json.lock` that lost a
     race against a just-killed server aborted the run inside `finally`: `run-20261203-205417` had
     eight green scenario files, no profile artifact and no PASS/FAIL table. Cleanup can no longer
     decide a run's outcome.
  2. `Move-To` defaults to 120 s instead of 40 s (far-region routes are 200+ m) and accepts
     `-KeepAliveToken`, polling a watcher every 20 steps so it survives a long walk instead of being
     idle-pruned at 120 s.
  3. `combat` and `hunt` resolve the wolf's post from the snapshot and derive the behind-approach
     route from its home and gaze vector, so the scenarios follow the map instead of hard-coding it.
  4. `farm` asserts the soil loop end to end: richness after a harvest, the recorded produce quality
     and value, a compost that spends a crate and feeds the bed, a second crop, and a sale that pays
     the exact quality-adjusted figure.

### Docs

- **`Docs/PROGRESS_2026-12-03.md`** *(new)* — the day's resume note: current state, the ten completed
  work items, the next steps, and the dirty-worktree file list.
- **`HANDOFF.md`** — verification table brought to the fresh numbers (348 xUnit, 125 EditMode, the
  qualified harness row, the alignment PASS); §3a rewritten from "immediate map issue" to
  "fixed and verified" with the next concrete work; §3b gained the alignment fix, the regional
  givers and the reconnect rebase; §7's leash gap replaced by the implemented tether sweep.
- **`Docs/OPEN_WORK.md`** — three completed-slice sections (soil/produce, map alignment, regional
  givers), corrected test counts, the tether-sweep entry, and the hot-reload decision.
- **`Docs/FULL_GAME_PLAN.md`** — the map consistency pass marked DONE, the regional expeditions
  marked complete for every wild region, and the playable-quality guide extended.
- **`Docs/GAMEPLAY_SYSTEMS.md`** — new "Soil and produce grade (save v7)" subsection, a new §2a on
  map placement and region content, and §7's regional-expedition paragraph with its coverage line.
- **`Docs/PERFORMANCE.md`** — §3 repeatability now carries the 2026-12-03 re-measurement and the
  explicit warning that a p99 trip on a busy machine is not a regression.
- **`Docs/ARCHITECTURE.md`, `Docs/CODEBASE_MAP.md`** — the shared anchors file, the new save version
  and the current test count.
- **`Docs/DEVELOPMENT_WORKFLOW.md`** — the Unity EditMode command and its "wait for the process,
  not the shell" caveat, plus the current counts.
- **`Docs/DEBUG_AND_POLISH_PLAN.md`** — the P0 reconnect audit ticked with the confirmed rewind gap;
  the P1 save-recovery and soak items ticked.
- **`Docs/CLAUDE_TASK_PROMPT.md`** — the ready-to-paste handoff prompt re-pointed at the verified
  2026-12-03 state, including the honest limits of what EditMode proves.

### Follow-up (same day, docs only)

Two documentation commits after `501618d`. Neither touched code, and neither re-ran a build or a
test, so the verification numbers above still describe `501618d` rather than these files.

- **`c26537a`** — created `Docs/CHANGELOG.md` (this file) and the repository `README.md`, added the
  one-line pointer under `HANDOFF.md`'s header, and replaced the `Docs/OPEN_WORK.md` note that
  claimed no root `README.md` exists (§3, Documentation debt).
- The commit after that corrected this follow-up section to match what actually changed, and rewrote
  the static-view-cache row in `Docs/OPEN_WORK.md` §4 so its key reads `contentHash` + day + hour +
  night. The literal `|` characters inside that cell were read as column breaks, which gave a
  three-column table's row six cells and mangled its rendering.
