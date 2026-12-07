# Storybook Farm — Handoff

> **Start here.** Read this page, then `Docs/OPEN_WORK.md` (what is open, in order) and
> `Docs/CHANGELOG.md` (what changed, newest first). Run `git status` before you touch anything:
> the working tree can hold another agent's uncommitted work (see §4). Updated 2026-12-05 evening.
> The long body this file used to carry is kept word for word in `Docs/HANDOFF_HISTORY.md`.

## 1. What this project is

A four-player, server-authoritative co-op storybook life-sim, local git only (`main`, no remote).

- **Unity 6 client** (`Client/`, 6000.6.7f1, URP): a view. It reads snapshots and sends commands.
- **ASP.NET Core 8 server** (`Server/`): the whole game, loopback-only, 20 Hz world tick.
- **Shared DTOs** (`Shared/Runtime/Contracts.cs`): additive changes only.
- **Tests and tools** (`Tests/`, `Tools/`): xUnit suite, HTTP scenario harness, soak harness.

Every world mutation is a validated command applied to an immutable copy, persisted before it is
published, and observable through the wire snapshot.

## 2. State on 2026-12-05

| Item | State | Evidence |
| --- | --- | --- |
| Server tests | **480 passed, 0 failed** | `dotnet test` on a copy of the working tree, run 2026-12-05 ~23:00 Athens (479 at ~19:00, plus `PlayedWeekTests`) |
| Unity EditMode | **172/172** on 2026-12-05 (batch, editor closed) | `Artifacts/editmode-20261205b.xml`. The first run (`editmode-20261205.xml`) was 161/162 (the first run, before other threads added tests): `FarmFocusTests.ClockLineNamesTheSeasonAndHowItTreatsTheBeds` still expected the old one-line clock; the working-tree `FarmFocus.cs` now writes two lines, so the test was updated to match. Commit that test together with `FarmFocus.cs`. |
| Scenario harness | **9/10**: every functional scenario passes, `profile` p99 112 ms against 75 ms | `Artifacts/scenarios/run-20261205-005956/`; profile alone passed at `run-20261205-010639` (72 ms). No single 10/10 run yet. |
| Short soak (4 game hours) | 1 pass, 1 memory-slope fail, 1 short run with no rest cycle | `Artifacts/soak/run-20261205-163949` (pass, 41.7 MB/h), `run-20261205-163517` (fail, 1284 MB/h, no heap cap) |
| 4-hour soak | **passed** (14401 s, 12 rest cycles, 0 failures, 0 5xx) | `Artifacts/soak/soak-4h.out.log`, `run-20261205-164525/samples.csv`. Working set 64 to 92 MB (slope 0.8 MB/h), request p95 0.47 ms at the end, save 10.5 KB flat, threads 26 to 22, handles 413 to 560. |
| Week economy bot | 7 days, no collapse; spring 22.5, summer 44.5 coins/min | `Tests/WeekEconomyTests.cs` |
| Played-week bot (e056f77) | 7716 coins; farm 46%, gathering 37%, shifts 7%, quests 5%, combat 3%; week-one property on day 4.3, SUV/truck week two | `Tests/PlayedWeekTests.cs`; full suite 480 passed on a copy of the working tree, 2026-12-05 ~23:00 Athens |
| Save format | `FarmData.CurrentVersion = 8`, forward migrations, `.bak` + 5 dated boot copies | `Server/SaveMigrations.cs`, `Server/BootBackups.cs`, `Tests/SaveMigrationTests.cs` |
| Pinewood 1080p | 60 fps cap holds (p95 16.7–17.7 ms) with nothing else on the GPU | `Docs/PERFORMANCE.md` (top two sections) |
| Hardware playthrough, phone layout | **not verified** | automated drivers only |

## 3. Finished since 2026-12-03 (commit 023be7c onward)

| Milestone | Commits | Tested by | Not verified |
| --- | --- | --- | --- |
| Seasonal prices, crop quality, hen feeding | 023be7c | `SeasonMarketTests` | in a running player |
| Storybook grade and action-driven farmer motion | 51ea451 | — (art) | rendered review of the new grade |
| Main menu: Continue, New game (archives old farm), Quit | 75418b8 | `SaveMenuTests`, `MainMenuTests` | gamepad on the menu (menu seen in a player 2026-12-05) |
| Save versioning, migrations, boot backups | 50d714f | `SaveMigrationTests` | — |
| Six-arc story chain, two ruin vault levels | 2989555 | `StoryArcTests` | played arc |
| Hearth cooking | 97aea31, d598356 | `HearthTests` | — |
| Farm upgrades (land, barn, well, decorations) and the `U` screen | 90aa387, 08e2ae2, 7311390 | `FarmUpgradeTests`, `PropertyMenuTests` | decorations have no world model; screen not played by hand |
| Cottage home tier, hillside cabin, in-world offers | 47207ac, 7c8117d, 4416a86 | `HomeTests`, `HomeFocusTests` (outside Unity) | cabin has no building art; `HomeFocusTests` not run in Unity |
| Combat: three beasts and a boss per region, telegraphs, hit-stop, i-frames; join catalogue; own looks for the ram, stag, matriarch and frostmane; a second phase at half health for all nine bosses | 5ca1991, 34b8825, 248ebf8, 1a1ed48, 0d8b4e2, d2f5535, b25aa5b, 0c1b43d, d4583d4, 3b21ae3, eb86bb1 | `CombatTests` (phases and shapes), `WorldTickTests`, `WorldCatalogTests`, `BeastViewTests` (Unity), `Tools/beasts-live.ps1` (live ram dodge and hit); full suite 487 passed on a copy of the working tree | the toad, the brute and the second phases in a live fight; boss arenas; tuning after a played week |
| Expedition pay by route length | 6eeedbd | `ExpeditionRouteTests` | played routes |
| Economy tuning (bed 24, vehicles 1400–3000, faster fallow) | 85e61bc, d9fa51d | `EconomyTuningTests`, `WeekEconomyTests` | a played week |
| Played-week bot; non-boss beast coins doubled | e056f77 | `PlayedWeekTests` | a week played by a person; bosses and armour |
| Collapse kept when the command is refused | 1bc43ab | `CollapseTests` | — |
| Pond collision | 9032edc | `SessionMovementTests`, `scenario pond` | — |
| Load and soak harness | 56f32b9 | short runs above | 4-hour result |
| Client perf probe and Pinewood findings | 2618256, 4f4737c, 8d4def9 | probe runs in `Docs/PERFORMANCE.md` | measurement with other GPU users closed, after this pass |

Rule notes for each are in `Docs/GAMEPLAY_SYSTEMS.md`, `Docs/HOME.md`, `Docs/PROPERTY.md` and
`Docs/OPEN_WORK.md` §1 G (combat).

## 4. Open now

1. ~~Read the 4-hour soak~~ done, passed (see §2). No `summary.json` was written for that run; the verdict is in `Artifacts/soak/soak-4h.out.log`.
2. **In-player checks, mostly done 2026-12-05 evening** (menu, New game, `U` screen, cabin offer,
   clock HUD at three aspects, all 15 beast kinds with telegraphs; details and the fixes in
   `Docs/OPEN_WORK.md` item 2). Cottage hearth upgrade seen working; the interior camera no longer
   looks at a ceiling slab. Beasts in motion seen with `-highlandsPlaytest`; cottage south wall knee-high. Left: a gamepad on the menus. Committed fix: boot auto-join in `FarmSession.cs`, Mire colour in
   `GameplayView.cs`. **Uncommitted, sitting in other agents' files:** `-server <url>` in
   `FarmBootstrap.cs` (point a player at a scratch server), the two-scene `CombatReview.cs`, the
   Act-label fit in `FarmUiHud.cs`, the taller property card in `FarmUiProperty.cs`, the centred
   Quit in `FarmUi.cs`. Review build: `Artifacts/Windows-review` (method
   `StorybookFarm.EditorBuild.StorybookBuild.BuildWindowsReview`, editor closed).
3. **Cabin building art**: the cabin works from the snapshot but nothing is drawn at (-14, 24).
4. **A played-week balance pass**: the bot week is done (e056f77, `Docs/OPEN_WORK.md` Q; non-boss
   beast coins doubled). Open: beast damage against armour and bosses, and a week played by a person.
5. **Fresh GPU measurement** of Pinewood with Blender and other GPU users closed.
6. Profile p99 tail, Highlands camera sight lines, HUD clock overflow, controller menus: see
   `Docs/OPEN_WORK.md` §1.

**Uncommitted in the working tree (not part of any commit above).** Camera obstacle and combat
review work from another agent. New files: `CameraObstacles.cs`, `CombatReview.cs`,
`ControlFocus.cs`, `ModalNavigation.cs`, `FarmPlaytest.cs`, `HighlandsPlaytest.cs` (all in
`Client/Assets/Scripts/`), EditMode tests `CameraObstaclesTests`, `EnemyViewTests`,
`JoystickZoneTests`, `ModalNavigationTests`, and `Shared/Runtime/WorldCollision.cs.meta`. Edits to `ClientLogic`, `FarmBootstrap`, `FarmFocus`, `FarmGame`, `FarmShapes`, `FarmUi`,
`FarmWorld`, `InteriorView`, `SampleTour`, `TouchControls`, `OpenWorldView`, `WorldGen`,
`WorldMarker`, three EditMode test files, `Server/Content/ContentLoader.cs`, `Tools/scenarios.ps1`
and `Docs/PROGRESS_2026-12-03.md`. The Unity 141/141 run and the real-client drivers ran against
this uncommitted code. The docs describe its evidence (camera, Highlands, HUD) but the code is not
committed. Whoever owns it should commit it with its tests; do not discard it.

## Double-click player

Launch: double-click **Storybook Farm** on the Desktop, or run `Play\Play-StorybookFarm.cmd`.

Rebuild the player (Unity 6000.6.7f1; close the Unity editor first, batch mode fails on the project lock):

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.6.7f1\Editor\Unity.exe" -batchmode -nographics -quit -projectPath "C:\DATA\Games\StorybookFarm\Client" -executeMethod StorybookFarm.EditorBuild.StorybookBuild.BuildWindowsPlay -logFile "C:\DATA\Games\StorybookFarm\Play\unity-build.log"
```

Build the server (after server changes too): `dotnet build Server -c Release -v q --nologo`.
Recreate the Desktop shortcut: `powershell -NoProfile -ExecutionPolicy Bypass -File Play\Create-Desktop-Shortcut.ps1`.

`Play\` is gitignored except its launcher scripts. The launcher refuses to start when the player or
the Release server is missing, and never builds anything itself.

## 5. First 10 minutes

```powershell
# from C:\DATA\Games\StorybookFarm
dotnet build Server -v q --nologo
cd Tests; dotnet test -v q --nologo; cd ..        # 479 on 2026-12-05
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/scenarios.ps1            # 10 scenarios
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/scenarios.ps1 -Scenario hunt
powershell -NoProfile -ExecutionPolicy Bypass -File Tools/soak.ps1                 # ~4 min soak
powershell -NoProfile -ExecutionPolicy Bypass -File Start-StorybookFarm.ps1        # play locally
```

A running server often locks `Server/bin`: run tests on a robocopy of `Server`, `Shared`, `Tests`
and `Mods` in `%TEMP%` instead of stopping it. Unity EditMode:

```powershell
& 'C:\Program Files\Unity\Hub\Editor\6000.6.7f1\Editor\Unity.exe' -batchmode -nographics `
  -projectPath Client -runTests -testPlatform EditMode `
  -testResults 'C:\DATA\Games\StorybookFarm\Artifacts\unity-results.xml'
```

The shell returns before Unity exits: wait for the XML, then read its `test-run` result.

## 5a. Where to change what

| I want to… | Start at | Then |
| --- | --- | --- |
| add a player verb | `GameRules.KnownActions` + `Validate` + `Apply` | a rule test, a scenario step if HTTP-visible |
| add a farm or property rule | `FarmRules.cs`, `FarmUpgrades.cs`, `Home.cs` | `FarmUpgradeTests`, `HomeTests`, `scenario farm` |
| add an item or recipe | `Items.cs`, or a pack under `Mods/` | content tests |
| add a beast or attack | `GameWorld.cs` (roster), `Combat.cs` (styles), `Enemies.cs` (brain) | `CombatTests`, `EnemyAiTests`, `scenario hunt` |
| add a quest or arc | `Npcs.cs` (chain by `PrerequisiteId`) | `StoryArcTests`, `ExpeditionRouteTests` for gather quests |
| add a room | `InteriorCatalog` in `Interiors.cs` | `InteriorTests` |
| add a wire field | `Shared/Runtime/Contracts.cs` (additive only) | server projection, client tolerance |
| change the save | `FarmData.CurrentVersion` + a step in `SaveMigrations.cs` | `SaveMigrationTests` fails until the step exists |
| HUD or visuals | `FarmUi*.cs`, `GameplayView.cs` | needs the Unity editor or a player to verify |

## 6. Non-negotiable invariants

1. **Server authority.** The client never computes state. Any new client feature must be
   expressible as commands + snapshot fields.
2. **Persist before publish.** A successful action is saved, *then* `state` is swapped and the
   reply/snapshot published. A failed save restores session side effects
   (`RestoreSessions`) and returns 503.
3. **Immutable world copies.** Rules take `FarmData` and return a `with`-copy. Never mutate the
   published state, dictionaries or arrays in place.
4. **Determinism.** Nothing in the rules may read wall-clock time directly; `now` /
   `TimeProvider` is passed in. The enemy simulation is stepped by `FarmService.Tick`, which
   `WorldTicker` calls at `Farm:TickHz` (default 20); with `Farm:TickHz=0` (and in unit tests
   that never call `Tick`) polls step it instead, and poll steps never bite.
5. **Additive wire changes only.** New snapshot fields are fine; renaming/removing existing ones
   breaks Unity clients that cannot be rebuilt here.
6. **Bounded work per request.** A poll must stay cheap: reuse static views, avoid per-request
   world rebuilds, keep `SnapshotBudgetTests` green.
7. **Data-only mods.** Never load code/assemblies from `Mods/`; validation failures must refuse
   startup rather than half-load.
8. **Honest verification.** Say "compiled" when you compiled, "ran" when you ran it. Do not
   claim Unity visuals, framerate or balance numbers from source inspection.

## 7. Gotchas that will cost you an hour

- **Two ports.** Launcher/player use `127.0.0.1:5274`; the scenario harness starts its own
  server on `127.0.0.1:5299`. Do not assume one port for both.
- **Save lock.** `FileFarmStore` takes an exclusive `farm.json.lock`. A second server pointed at
  the same save refuses to start — stop the first one instead of deleting the lock.
- **Absolute save path.** The launcher passes `--Farm:SavePath=<absolute>`; relative paths are
  resolved against the working directory.
- **Windows PowerShell 5.1 quirks** are already handled in the scripts; if you edit them, keep
  `Set-StrictMode` compatibility and avoid `??`/ternary operators.
- **`Tests/FuzzEconomyTests.cs` has a UTF-8 BOM.** Edit it with a BOM-preserving tool or the
  diff will rewrite the whole file.
- **Shared working tree.** Several agents work in one checkout. Stage only your own paths
  (`git commit -F msg -- <paths>`), run git from the Windows shell (a Linux mount leaves `.lock`
  files), and check `git diff <yours> HEAD -- <paths>` after committing.
- **Close GPU users before perf runs.** Blender on the GPU produced the earlier Pinewood p95 miss.
- **`Artifacts/` is huge.** Do not scan it to understand the code; it holds logs and captures.
- Unity Editor 6 `6000.6.7f1` is available for compile/EditMode tests. EditMode does not establish
  rendered quality, PlayMode interaction, frame rate or mobile behavior.

## 8. Definition of done for any change

1. `dotnet build Server -v q --nologo` → 0 errors (0 warnings preferred).
2. `dotnet test` in `Tests/` → all green, including a test that **fails before** your fix and
   passes after (for behaviour changes).
3. If the change is player-visible through HTTP: `Tools/scenarios.ps1` full run green, with the
   relevant scenario extended and its artifact quoted in the report.
4. Explicitly list what you did **not** verify (Unity visuals, performance, mobile).

## 9. Document index

| File | Contents |
| --- | --- |
| `Docs/OPEN_WORK.md` | prioritised backlog, risks and the "do not regress" list |
| `Docs/CHANGELOG.md` | what changed, newest first |
| `Docs/FULL_GAME_PLAN.md` | design ambition and milestone checklist (M7–M9) |
| `Docs/GAMEPLAY_SYSTEMS.md` | every implemented rule system with its files |
| `Docs/HOME.md` | cottage tier, hearth cooking, hillside cabin |
| `Docs/PROPERTY.md` | land, barn, well and decorations; the `U` screen |
| `Docs/ARCHITECTURE.md` | layers, request lifecycle, persistence, determinism |
| `Docs/HTTP_API.md` | endpoints, verbs, auth, status codes |
| `Docs/CODEBASE_MAP.md` | file-by-file responsibilities |
| `Docs/DEVELOPMENT_WORKFLOW.md` | build/test/harness workflow and real-client drivers |
| `Docs/PERFORMANCE.md` | server profile, client frame samples, budgets |
| `Docs/HANDOFF_HISTORY.md` | the old long handoff body, verbatim |
| `Docs/PROGRESS_2026-12-03.md` | the 2026-12-03 session report |
| `Docs/ART_DIRECTION.md` | palette, materials, lighting, UI typography |
| `Docs/CLAUDE_TASK_PROMPT.md` | bootstrap prompt for another agent |
| `Docs/DEBUG_AND_POLISH_PLAN.md`, `Docs/GameDesignDocument.md`, `Docs/COMPREHENSIVE_GDD.md` | older plans and GDDs |
| `.memory/STATE.md` | one-screen state for agents |
| `HANDOVER_2026-10-23.md` | historical, stale |

## HUD redesign, slice 1
`FarmUiHud.cs` builds the play HUD (vitals, place + wallet, goal, clock, tools, quick actions, prompt, toast). `FarmUi.cs`
now uses a parchment/ink palette for all panels; `Button` picks label colour by luminance and `Pill` adds a wood outline.
Checked in a review player (1280x720) and by the EditMode run (172/172). Slice 2 added the title card layout, journal tabs
and a cleaner map. See ART_DIRECTION.md, "HUD layout".

## HUD redesign, slice 3 (panels)
Shop, market, crafting, dialogue, container and trade are re-laid out in `Client/Assets/Scripts/FarmUiPanels.cs` on a shared
card: bold title, one-line reason, rule line, framed columns for lists, Close bottom-right. `-uiPreview <folder>`
(`FarmUiPreview.cs`) screenshots every panel and quits; checked at 16:9, 21:9, 4:3 and phone landscape. EditMode 172/172.

## HUD redesign, restart (wood and paper)
The first pass was rejected as bland, so the look was redone. `UiArt.Plaque/Card/Chip` paint grey, grained, wood-rimmed
paper that `Image.color` tints; `UiArt.IconSprite` paints stroke icons (map, book, hammer, house, menu, speaker, coin,
seed, apple). HUD: health medallion with a radial ring, four slim need bars, hanging place sign with three token chips,
2 x 3 tile grid (Map, Journal, Build, Property, Menu, Sound) under the clock. Every card inherits the new material.
Compiled with the verify csproj and looked at on screen at 16:9, 4:3 and 1600x740. EditMode was NOT rerun: another
editor holds the project lock, so rerun it before merging.

## HUD redesign, pixel layout
Pixel frames (`UiArt.PixelFrame`), pixel hearts and icons, dark see-through HUD plates (`HudPlate`). Layout follows other games:
bottom-centre = Minecraft (status log, action bar, hearts with the four needs as icon + bar above it); top-right = Stardew
(clock, purse, tiles, then the quest tracker and mode hint); top-centre = place name only; bottom corners = thumbs.
`Play-Fresh.cmd` rebuilds the Windows player (Unity batchmode, only when no editor is open) and launches via
`Play-StorybookFarm.cmd`; a desktop shortcut "Storybook Farm (fresh)" points at it. Not run end to end yet.
Verify csproj was regenerated by hand (`Client/Verify.Client.csproj`, Compile items replaced by `Assets\Scripts\**\*.cs`).
