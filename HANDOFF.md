# Storybook Farm — Master Handoff

> Read this file first. It is the entry point for any engineer or AI agent taking over the
> project. The stable architecture notes remain useful; verification rows below reflect the live 2026-12-03 worktree.
> Detailed companion documents are listed at the end. For what changed day by day, see `Docs/CHANGELOG.md`.

---

## 1. What this project is

A four-player, server-authoritative **co-op storybook life-sim**:

- **Unity 6 client** (`Client/`) — procedural painted valley, HUD, movement, animation, audio.
  It is a *view*: it reads snapshots and sends commands, never decides outcomes.
- **ASP.NET Core server** (`Server/`, .NET 8) — the whole game: world state, rules, combat,
  economy, quests, NPCs, interiors, enemy AI, persistence. Loopback-only by design.
- **Shared runtime package** (`Shared/Runtime/`) — DTOs and region anchors used by both sides. The
  server links the needed source files and Unity imports the package as `com.storybookfarm.protocol`.
- **Tests and tools** (`Tests/`, `Tools/`) — xUnit rule/HTTP/fuzz suite plus a scripted
  end-to-end scenario harness that drives the real HTTP API.

The design philosophy is one sentence: **every world mutation is a validated command applied to
an immutable copy, persisted before it is published, and observable through the wire snapshot.**

---

## 2. Verified state (2026-12-03, latest evidence)

| Item | State | How it was checked |
| --- | --- | --- |
| Server build | **0 warnings / 0 errors** (`dotnet build Server`) | run in this checkout |
| Test suite | **479 passed, 0 failed** (xUnit, 2026-12-05, whole working tree) | `dotnet test Tests` |
| Week economy bot | **7 days, no collapse**: spring 22.5, summer 44.5 coins/min (farm six beds + shifts) | `WeekEconomyTests`; the first-summer-day hang was a refused command rolling back a collapse (`CollapseTests`) |
| Hunt scenario | **PASS** (approach, chase, pack alert, lost sight, search, return) | full harness run below |
| Farm scenario | **PASS** (soil drain, compost, quality-adjusted sale) | full harness run below |
| Full scenario harness | **all nine scenarios pass functionally**; `profile`'s p99 budget is load-sensitive | `Tools/scenarios.ps1`; `run-20261203-210252` (8 PASS, profile p99 84.07 ms at 79% CPU); two passing profile runs at normal load (p99 15.28 / 14.51 ms, p95 5.80 / 2.75 ms). `Docs/PERFORMANCE.md` §3 notes the variance. |
| Unity EditMode | **125 passed, 0 failed, 125 total** | `Artifacts/unity-world-results.xml`, `Artifacts/unity-world-tests.log` |
| Seeded map/content alignment | **PASS: 128 seeds × 9 regions within 45 m of the shared anchors** | `SeededRegionCentersStayNearTheirSharedGameplayAnchors` (strict; do not relax) |
| Performance baseline | request p50 **0.399 ms** / p95 8.995 ms, snapshot p95 **0.150 ms** (19 KB), save p50 **9.5 ms** (4 players, 30 s) | `scenario profile`, `Docs/PERFORMANCE.md` |
| Server runtime | starts and answers real HTTP actions in `hunt` | current scenario artifact above |
| Save format | `FarmData.CurrentVersion = 7`, atomic write + one-generation `<save>.bak` + lock file | source + `PersistenceTests` |
| Unity compile | completed during EditMode run | Unity 6 `6000.6.7f1` |
| Client visual playtest / PlayMode | **not verified** | no rendered gameplay review in this pass |

Do not treat EditMode compilation as proof of visual quality, PlayMode behavior, frame rate or mobile readiness.

---

## 3. First 10 minutes

```bash
# from the repository root (C:\DATA\Games\StorybookFarm)

# 1. Build + all rule tests (fast, deterministic, no server process needed)
dotnet build Server -v q --nologo
cd Tests && dotnet test -v q --nologo && cd ..

# 2. Full end-to-end harness: fresh save per scenario, real HTTP, artifacts
powershell.exe -NoProfile -ExecutionPolicy Bypass -File Tools/scenarios.ps1

# 3. One scenario only (much faster while iterating)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File Tools/scenarios.ps1 -Scenario hunt

# 4. Four-session soak. Default window is 40 s; add -SoakIdlePrune for the full ~3 min proof
#    (load window, then 128 s of polling to trip the 120 s idle prune).
powershell.exe -NoProfile -ExecutionPolicy Bypass -File Tools/scenarios.ps1 -Scenario soak -SoakIdlePrune

# 4b. Performance profile: 30 s of four-player load sampled through /diagnostics; writes the
#     baseline to Artifacts/scenarios/run-<ts>/profile/profile.json (budgets in Docs/PERFORMANCE.md).
powershell.exe -NoProfile -ExecutionPolicy Bypass -File Tools/scenarios.ps1 -Scenario profile

# 5. Play it locally (server + Unity player, launcher verifies the process it stops)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File Start-StorybookFarm.ps1
```

Artifacts from a harness run: `Artifacts/scenarios/run-<yyyyMMdd-HHmmss>/` with one
`<scenario>.json` per scenario (pass flag, error, every check with its detail, log size) plus each
scenario's `server.log` / `server.err.log`; the PASS/FAIL table is printed to the console.

Unity EditMode command:

```powershell
& 'C:\Program Files\Unity\Hub\Editor\6000.6.7f1\Editor\Unity.exe' -batchmode -nographics `
  -projectPath Client -runTests -testPlatform EditMode `
  -testResults 'C:\DATA\Games\StorybookFarm\Artifacts\unity-world-results.xml' `
  -logFile 'C:\DATA\Games\StorybookFarm\Artifacts\unity-world-tests.log'
```

Wait for Unity to exit before reading the result XML: the shell can return before the batch Editor
finishes. Its immediate shell exit status is not the EditMode result.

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

**Next concrete work:** the client still has no PlayMode smoke test and no rendered playthrough of
this pass (HUD flows, enemy marks, guide pacing, mobile layout, frame rate). The regional quest arcs
now cover every wild region; what remains is balancing them after a played week and the M8 depth
items in `Docs/FULL_GAME_PLAN.md`. In a rendered game inspect route time, resource density, NPC
access, enemy visibility and movement/collision physics.

## 3b. Recent work (2026-12-03)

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
Tools/scenarios.ps1     end-to-end harness (9 scenarios)
Tools/camera-probe.ps1  camera measurements
Docs/                   design, art direction, plans, and this handoff set
Mods/sample-pack/       example data-only content pack
Artifacts/              build/test/scenario outputs (not source)
LocalData/              save file, lock file, launcher and server logs
```

## 5. Where to change what

| I want to… | Start at | Then |
| --- | --- | --- |
| add a player verb | `GameRules.KnownActions` + `Validate` + `Apply` switch | add a rule method, a test, and (if needed) a scenario step |
| add an item or recipe | `Items.cs` catalogs, or a pack under `Mods/` | content tests + `/api/content` shape |
| add a farm rule | `FarmRules.cs` | `FarmRules` tests, `scenario farm` |
| add a village NPC / post | `Npcs.cs`, `Rhythm.cs` | `RhythmTests`, quest wiring |
| add a room | `InteriorCatalog.All` in `Interiors.cs` | interior tests, snapshot/UI |
| change enemy behaviour | `Server/Enemies.cs` only | `Tests/EnemyAiTests.cs`, `scenario hunt` |
| align generated map and server content | `Shared/Runtime/WorldRegionAnchors.cs`, `Client/.../WorldGen.cs`, `Server/GameWorld.cs`, `Server/Rhythm.cs` | xUnit `WorldTests`, Unity `WorldTests`, real scenarios |
| add a wire field | `Shared/Runtime/Contracts.cs` (**additive only**) | server projection, client tolerance |
| change persistence | `FarmData.cs` version + migration | `PersistenceTests`, `JournalTests` |
| improve HUD/visuals | `Client/Assets/Scripts/FarmUi.cs`, `GameplayView.cs` | Unity Editor is required to verify |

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

## 7. Known gaps (details in `Docs/OPEN_WORK.md`)

- Enemies bite on their own since 2026-11-28 (server tick, `Tests/WorldTickTests.cs`). Fleeing
  wildlife and a threat hierarchy (`OPEN_WORK.md` §1.C) are still open.
- The Unity client still polls through its 10 Hz `/api/move` heartbeat; it does not use the
  `/api/stream` WebSocket yet.
- A hunt cut short by the 22 m leash now quarters the ground where the tether stopped it (swept
  legs clamped inside the leash) and then walks home, ignoring that prey until it is back on its
  post (`df6a976`; `EnemyAiTests.A_hunt_the_tether_stops_sweeps_...`).
- Client visual/PlayMode verification and mobile layout are open. The server-side performance
  baseline exists (`Docs/PERFORMANCE.md`, `scenario profile`); the client-side frame rate does not.
- Save backup/recovery and the four-session soak are **done**: every save rotates one
  `<save>.bak` (`Load` recovers from it), and `scenario soak` drives four clients under load with
  budgets on save size, 5xx, wire size and idle prune.
- Git branch is `main`; the worktree is dirty with multiple ongoing edits. Preserve them. Do not
  reset/clean, commit or push unless asked.

## 8. Gotchas that will cost you an hour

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
- **`Artifacts/` is huge.** Do not scan it to understand the code; it holds logs and captures.
- Unity Editor 6 `6000.6.7f1` is available for compile/EditMode tests. EditMode does not establish
  rendered quality, PlayMode interaction, frame rate or mobile behavior.

## 9. Definition of done for any change

1. `dotnet build Server -v q --nologo` → 0 errors (0 warnings preferred).
2. `dotnet test` in `Tests/` → all green, including a test that **fails before** your fix and
   passes after (for behaviour changes).
3. If the change is player-visible through HTTP: `Tools/scenarios.ps1` full run green, with the
   relevant scenario extended and its artifact quoted in the report.
4. Explicitly list what you did **not** verify (Unity visuals, performance, mobile).

## 10. Document index

| File | Contents |
| --- | --- |
| `Docs/ARCHITECTURE.md` | layers, request lifecycle, transactions, persistence, determinism |
| `Docs/GAMEPLAY_SYSTEMS.md` | every implemented rule system with its files and invariants |
| `Docs/PROPERTY.md` | land, barn, well and decoration upgrades: numbers, rules, save and the `U` screen |
| `Docs/HTTP_API.md` | endpoints, auth, status codes, rate limits, snapshot semantics |
| `Docs/CODEBASE_MAP.md` | file-by-file responsibilities and entry points |
| `Docs/DEVELOPMENT_WORKFLOW.md` | build/test/harness workflow, how to add features, debugging |
| `Docs/PERFORMANCE.md` | measured four-player baseline, budgets and how to re-profile |
| `Docs/OPEN_WORK.md` | prioritised backlog, risks, and the "do not regress" list |
| `Docs/CLAUDE_TASK_PROMPT.md` | ready-to-paste bootstrap prompt for another AI agent |
| `Docs/PROGRESS_2026-12-03.md` | latest work, evidence, and exact resume task for the active game goal |
| `Docs/FULL_GAME_PLAN.md` | design ambition and milestone history (living design doc) |
| `Docs/DEBUG_AND_POLISH_PLAN.md` | debug/polish checklist and progress log |
| `Docs/ART_DIRECTION.md` | palette, materials, lighting, UI typography |
| `Docs/GameDesignDocument.md`, `Docs/COMPREHENSIVE_GDD.md` | original long-form GDDs |
| `HANDOVER_2026-10-23.md` | historical snapshot; **stale**, kept for context only |
