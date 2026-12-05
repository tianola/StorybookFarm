# Codebase Map

One line of purpose per file, plus the entry points that matter when you need to change it.
Line counts change; the responsibilities do not.

---

## Server (authoritative, .NET 8, `Server/`)

### Core

| File | Responsibility | Key entry points |
| --- | --- | --- |
| `Program.cs` | process entry | `AppHost.Build(args).Run()` |
| `AppHost.cs` | HTTP host: endpoint mapping, method guards, rate limiting, loopback guards, diagnostics endpoint, content bootstrap, config parsing (`Farm:SavePath`, `Farm:GrowSeconds`, `Farm:ModsPath`, `Farm:DiagnosticsToken`, `Farm:JournalPath`, `Farm:ProbeVehicle`), shutdown summary | `Build`, `ResolveUrls`, `GuardAgainstPublicExposure`, `ReadGrowSeconds` |
| `FarmService.cs` | the single world instance: sessions, `gate` lock, join/leave/reclaim, transaction on `Act`, snapshot assembly, static view cache, quest sharing, claim hashing, vehicle persistence, probe grant | `Join`, `GetFarm`, `Move`, `Act`, `Leave`, `BuildSnapshot`, `Snapshot` |
| `FarmData.cs` | persisted world document (version 8) + normalization; also `HomeTier`, `Deeds` | `FarmData`, `Normalize`, `Copy`, `FarmData.CurrentVersion` |
| `FileFarmStore.cs` | atomic JSON persistence, 1 MiB limit, exclusive lock file, validation, archive on New game | `Load`, `Save`, `Validate`, `Archive`, `IFarmStore` |
| `SaveMigrations.cs` | forward-only, one-version-at-a-time save migrations | `SaveMigrations` (coverage test fails while a version has no step) |
| `BootBackups.cs` | dated copy of the save on each boot into `Backups/`, keeps 5 | `Rotate`, `List`, `Folder` |
| `AtomicFile.cs` | durable write helper (temp + flush + replace/rotate) | `Write`, used by the store and logs |
| `ApiResult.cs` | `(status, value, error)` result carrier | `Success`, `Failure` |

### Rules

| File | Responsibility | Key entry points |
| --- | --- | --- |
| `GameRules.cs` | every non-farm verb: validation, apply switch, gathering, crafting, survival verbs, combat, vehicles, work/law, shops, quests, interiors, containers, emotes, pings, trades; collapse/respawn preamble | `Validate`, `Apply`, `Attack`, `Strike`, `Gather`, `Craft`, `Work`, `Rob` |
| `FarmRules.cs` | farm beds: plot geometry/validation, costs, season growth/yield, seasonal demand and crop quality, routing of `upgrade`/decor verbs | `Farming`, `GrowMilliseconds`, `ValidPlotLayout`, `PlotPosition`, `PlotBuildCost` |
| `Profile.cs` | persisted player progression: needs, health, skills, carry weight, outfits, damage, xp, wanted stars | `ProfileRules.Survival`, `Damage`, `AddXp`, `SkillLevel`, `AttackPower`, `CanCarry` |
| `Enemies.cs` | enemy AI: constants, `EnemyBrain`, `EnemySimulation` tick, perception, pack alert, boss cooldowns | `EnemySimulation.Step`, `Brain`, `Position`, `Alert` |
| `Combat.cs` | beast attacks as data (bite, charge, slam, volley), wind-ups, hit-stop, i-frames, boss enrage | `CombatRules`, `AttackStyle` |
| `FarmUpgrades.cs` | land, barn, well upgrades and decorations | `FarmUpgrades.Apply` (see `Docs/PROPERTY.md`) |
| `Home.cs` | cottage tier, sleep healing, chest capacity, hillside cabin deed | `HomeRules.Upgrade`, `HomeRules.WithChestCapacity`, `CabinId` (see `Docs/HOME.md`) |
| `Wildlife.cs` | farm animals and wild critters, hen feeding | `feed`, `coax` |
| `Guide.cs` | nine-goal newcomer guide | |
| `WorldTicker.cs`, `SnapshotStream.cs` | 20 Hz world tick; `/api/stream` WebSocket push | |
| `Interiors.cs` | 11 rooms (incl. dungeon `ruindepths1/2`, deedable `cabin`), geometry, enter/exit and key rules, container transfer model | `InteriorCatalog`, `InteriorRules`, `ContainerRules` |
| `Items.cs` | item and recipe catalogs, shop stock, inventory helpers, tool/quality stats | `ItemCatalog`, `RecipeCatalog`, `Inventory` |
| `Npcs.cs` | villagers and quest catalog/definitions, story arcs chained by `PrerequisiteId`, expedition quests | `NpcCatalog`, `QuestCatalog` |
| `Rhythm.cs` | daily schedule: shop/shift hours, villager posts, daily chore rotation | `Stage`, `DailyQuest`, hour constants |
| `GameWorld.cs` | authored layout: nodes, enemies, POIs, vehicles, village/spawn, bounds, clock; regional content must align to shared anchors | `WorldClock.At`, `Node`, `Enemy`, `Vehicle`, `InSafeZone` |
| `Trades.cs` | per-session barter offers, expiry, atomic exchange | `TradeRules`, `TradeOffer` |
| `Pings.cs` | waypoint lifetime/cooldown and visibility rule | `PingRules` |
| `Emotes.cs` | emote catalog and display window | `EmoteCatalog` |
| `Content/ContentLoader.cs` | data-only mod pack validation/registration and content hash | `Load`, `Validate`, `HashOf` |

### Infrastructure / dev tools

| File | Responsibility |
| --- | --- |
| `HttpJson.cs` | request body limits, JSON options, bearer parsing, error/reply writers |
| `RequestLimiter.cs` | token buckets per session token or remote address |
| `Diagnostics.cs` | fixed-ring p50/p95/p99 for requests, snapshot build and save, status histogram, snapshot bytes, summary |
| `CommandJournal.cs` | opt-in record of pre-command worlds + command envelopes |
| `JournalReplay.cs` | deterministic clock and replay driver used by journal tests |
| `PlayerSession.cs` | connection state: position, movement maths, vehicle in use, emote/ping, trade offers, command receipts, capture/restore, respawn |

## Shared

| File | Responsibility |
| --- | --- |
| `Shared/Runtime/Contracts.cs` | every wire DTO + `WorldBounds`. Plain `[Serializable]` classes, public fields — Unity `JsonUtility` compatible. **Additive changes only.** |
| `Shared/Runtime/WorldCollision.cs` | swept-circle pond collision with shore sliding, used by server and client prediction |
| `Shared/Runtime/WorldRegionAnchors.cs` | shared nominal biome bearings, reaches and radii used by `WorldGen` and server content alignment; not wire data |
| `Shared/Runtime/StorybookFarm.Protocol.asmdef` | Unity assembly definition so the client sees the contracts as a package |
| `Shared/package.json` | package id `com.storybookfarm.protocol` |

## Tests (`Tests/`, xUnit; 479 pass as of 2026-12-05)

| File | Covers |
| --- | --- |
| `TestWorld.cs` | fake clock, in-memory store, join/move/act/advance helpers — the base of almost every test |
| `GameplayTests.cs` | verbs, survival, economy basics |
| `PlaythroughTests.cs` | multi-step player journeys |
| `GameplayInvariantTests.cs` | state invariants that must hold after arbitrary play |
| `FuzzTests.cs`, `FuzzWorldTests.cs`, `FuzzEconomyTests.cs` | randomized command streams, world and economy invariants |
| `EnemyAiTests.cs` | cone/behind, chase, memory/return, pack alert, determinism |
| `InteriorTests.cs` | entry rules, room clamping, containers, trunk access |
| `QuestTests.cs`, `SocialQuestTests.cs` | quest progress, gating, shared co-op progress |
| `TradeTests.cs` | offers, expiry, atomic exchange |
| `PingTests.cs` | lifetime, cooldown, indoor refusal, zeroed expiry |
| `SeasonTests.cs` | season farming modifiers and clock math |
| `RhythmTests.cs` | posts, shop/shift windows, daily quest rotation |
| `PersistenceTests.cs` | save round-trip, corruption refusal, migrations, store failures |
| `AtomicFileTests.cs` | durable write semantics |
| `JournalTests.cs` | record/replay reproduces revisions |
| `ProfileClaimTests.cs` | claim ownership and adoption |
| `SessionTests.cs`, `SessionMovementTests.cs` | lifecycle, reclaim, speed/bounds |
| `HttpTests.cs` | endpoints, methods, auth, error shapes |
| `HostingTests.cs` | host configuration and loopback guards |
| `RateLimitTests.cs` | token buckets and `Retry-After` |
| `RobustnessTests.cs` | malformed input, storage failure paths |
| `SnapshotBudgetTests.cs` | snapshot size/time guardrails |
| `LogVolumeTests.cs` | log noise stays bounded |
| `ContentTests.cs` | pack validation, hashing, duplicate refusal, catalogs |
| `ProbeVehicleTests.cs` | dev-only probe vehicle grant and limits |
| `SeasonMarketTests.cs`, `SoilTests.cs` | seasonal demand, crop quality, hen feeding; soil drain/fallow/compost |
| `SaveMenuTests.cs`, `SaveMigrationTests.cs` | `/api/save`, `/api/new-farm` and archiving; migration steps and boot backups |
| `StoryArcTests.cs` | the six-arc chain and the ruin vault levels |
| `HearthTests.cs`, `HomeTests.cs`, `FarmUpgradeTests.cs` | hearth cooking, cottage tier and cabin, land/barn/well/decor |
| `CombatTests.cs`, `EnemyCourageTests.cs`, `WildlifeTests.cs` | attack styles, bosses, hit-stop, i-frames; fleeing; animals |
| `ExpeditionRouteTests.cs` | pay and placement rules for every gather quest |
| `EconomyTuningTests.cs`, `WeekEconomyTests.cs`, `CollapseTests.cs` | prices, a farm-and-shifts 7-day bot week, collapse on a refused command |
| `PlayedWeekTests.cs` | a mixed 7-day bot week (farm, shifts, gathering, quests, expeditions, hunting) with income by source |
| `WorldTickTests.cs`, `StreamTests.cs`, `WorldCatalogTests.cs`, `WorldTests.cs`, `GuideTests.cs`, `DiagnosticsTests.cs` | tick, WebSocket stream, join catalogue, world layout, guide, diagnostics |

## Tools

| File | Purpose |
| --- | --- |
| `Tools/scenarios.ps1` | end-to-end harness: 10 scenarios on `127.0.0.1:5299` (incl. `pond`), fresh save per scenario, JSON artifacts, pass/fail summary; `profile` writes its measured baseline |
| `Tools/soak.ps1`, `Tools/soak-4h.ps1` | four-player load and soak on `127.0.0.1:5298`: memory, save, census, prune/rejoin; `Artifacts/soak/run-<ts>/summary.json` |
| `Tools/camera-probe.ps1` | camera speed/height measurements against a running player |
| `Tools/generate-audio.py` | generates the shipped audio loops |

## Client (`Client/Assets/Scripts`, Unity 6)

Boot / orchestration:

| File | Responsibility |
| --- | --- |
| `FarmBootstrap.cs` | single scene entry: shader check, stage, world, session, HUD, camera, per-frame game, sample tour |
| `FarmGame.cs` | per-frame input → session axes, prediction vs server correction, camera, prompts |
| `FarmSession.cs` | the only coroutine that talks HTTP; beacon-style polling, reconnect, join, actions |
| `FarmFocus.cs` | coarse connection state driving UI affordances |
| `MainMenu.cs` | title menu: Continue, New game, Quit (reads `/api/save`) |
| `HomeFocus.cs` | in-world offers: buy the cabin, improve the cottage |
| `PropertyMenu.cs`, `FarmUiProperty.cs` | `U` property screen logic and its `FarmUi` partial |
| `ModalNavigation.cs`, `ControlFocus.cs` | **uncommitted** (2026-12-05): controller focus inside the active panel |

Presentation:

| File | Responsibility |
| --- | --- |
| `FarmUi.cs` | runtime UGUI: survival HUD, context actions, journal, shop/craft/trade/map/NPC panels |
| `GameplayView.cs` | renders interactables: nodes, wilderness enemies, drops, pings, prompts |
| `InteriorView.cs` | instantiates only the room the local player is in; draws fixtures |
| `FarmWorld.cs`, `FarmerView.cs` | homestead crops and the farmer avatar |
| `PingMarker.cs`, `EmoteBubble.cs` | co-op waypoint ring/beam and world-space emote label |
| `TouchControls.cs`, `UiArt.cs` | touch stick and soft HUD texture helpers |
| `PerformanceProfile.cs`, `CameraProbeMetric.cs` | switchable performance pass and pure camera-probe rules |

Art / world:

| File | Responsibility |
| --- | --- |
| `FarmShapes.cs`, `PaintedSurface.cs`, `ArtDirection.cs` | locked painted material set and runtime art settings |
| `Atmosphere.cs`, `AmbientLife.cs`, `AudioDirector.cs` | sky/sun/fog from server clock, particles, generated audio |
| `World/WorldGen.cs`, `World/OpenWorldView.cs`, `World/BiomeCatalog.cs` | seeded regions, authored village/landmarks, biome definitions |
| `SampleTour.cs` | cinematic capture tour (`-sampleTour`) used for visual review |
| `FarmPlaytest.cs`, `HighlandsPlaytest.cs` | **uncommitted** (2026-12-05): opt-in real-client drivers (`-farmPlaytest`, `-highlandsPlaytest`) |
| `CharacterRig.cs`, `ModelLibrary.cs`, `WorldMarker.cs` | poseable rigs and action motion, model lookup, ground markers |
| `CameraObstacles.cs`, `CombatReview.cs` | **uncommitted** (2026-12-05): camera scenery clearance and the `-combatReview` fixture |
| `ClientContent.cs`, `ClientLogic.cs` | `/api/content` wire shapes; input/pointer abstractions |

Editor (`Client/Assets/Editor`):

| File | Responsibility |
| --- | --- |
| `StorybookBuild.cs` | batchmode entry points: `Prepare`, `BuildWindows`, `BuildWindowsReview`, `BuildAndroid`; pins URP shaders, writes to `Artifacts/…` |
| `StorybookSceneBuilder.cs` | creates/saves the playable scene |
| `StorybookPaintPass.cs` | bakes the painted surface textures into `Resources` |

Typical Unity batch commands (Editor required, not available in this checkout):

```
Unity.exe -batchmode -quit -projectPath Client \
  -executeMethod StorybookFarm.EditorBuild.StorybookBuild.Prepare
Unity.exe -batchmode -quit -projectPath Client \
  -executeMethod StorybookFarm.EditorBuild.StorybookBuild.BuildWindowsReview
```

## Root files

| File | Purpose |
| --- | --- |
| `Start-StorybookFarm.ps1` | dev launcher: verifies the dotnet/PID identity it later stops, starts the server on 5274, health-checks it, launches the player, rotates logs |
| `Play-StorybookFarm.cmd` | convenience wrapper for the launcher |
| `HANDOFF.md` | entry point for a new engineer/agent (long history in `Docs/HANDOFF_HISTORY.md`) |
| `HANDOVER_2026-10-23.md` | historical snapshot, stale |
| `Mods/sample-pack/` | example data-only pack (`mod.json`, `items.json`, `recipes.json`) |
| `LocalData/` | save (`farm.json`), lock, launcher/server logs |
| `Artifacts/` | build, test, scenario and capture outputs |
