# Storybook Farm — Master Handoff

> Read this file first. It is the entry point for any engineer or AI agent taking over the
> project. Everything it claims was verified against this checkout on **2026-11-28**.
> Detailed companion documents are listed at the end.

---

## 1. What this project is

A four-player, server-authoritative **co-op storybook life-sim**:

- **Unity 6 client** (`Client/`) — procedural painted valley, HUD, movement, animation, audio.
  It is a *view*: it reads snapshots and sends commands, never decides outcomes.
- **ASP.NET Core server** (`Server/`, .NET 8) — the whole game: world state, rules, combat,
  economy, quests, NPCs, interiors, enemy AI, persistence. Loopback-only by design.
- **Shared protocol** (`Shared/Runtime/Contracts.cs`) — the DTOs both sides serialize; it is
  compiled into the server csproj *and* exposed to Unity as the package
  `com.storybookfarm.protocol`.
- **Tests and tools** (`Tests/`, `Tools/`) — xUnit rule/HTTP/fuzz suite plus a scripted
  end-to-end scenario harness that drives the real HTTP API.

The design philosophy is one sentence: **every world mutation is a validated command applied to
an immutable copy, persisted before it is published, and observable through the wire snapshot.**

---

## 2. Verified state (2026-11-28)

| Item | State | How it was checked |
| --- | --- | --- |
| Server build | **0 warnings / 0 errors** (`dotnet build Server`) | run in this checkout |
| Test suite | **289 passed, 0 failed** (xUnit, ~3 s) | `dotnet test` in `Tests/` |
| Scenario harness | **9/9 scenarios PASS** (`hunt` = 22 checks, `soak` = 14, +5 more with `-SoakIdlePrune`) | `Tools/scenarios.ps1` full run |
| Performance baseline | request p50 **0.399 ms** / p95 8.995 ms, snapshot p95 **0.150 ms** (19 KB), save p50 **9.5 ms** (4 players, 30 s) | `scenario profile`, `Docs/PERFORMANCE.md` |
| Server runtime | starts, answers `/health`, serves `/api/content` | scenario harness starts it 7× |
| Save format | `FarmData.CurrentVersion = 5`, atomic write + one-generation `<save>.bak` + lock file | source + `PersistenceTests` |
| Unity client build | **not rebuilt here** (no Editor guaranteed) | — |
| Client visuals / PlayMode | **unverified in this checkout** | — |

Do not upgrade those last two rows to "working" without an actual Editor build and play test.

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
Shared/Runtime/         Contracts.cs (single source of wire truth) + asmdef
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
- A hunt cut short by the leash walks home without searching the trail (it never reached it).
- Client visual/PlayMode verification and mobile layout are open. The server-side performance
  baseline exists (`Docs/PERFORMANCE.md`, `scenario profile`); the client-side frame rate does not.
- Save backup/recovery and the four-session soak are **done**: every save rotates one
  `<save>.bak` (`Load` recovers from it), and `scenario soak` drives four clients under load with
  budgets on save size, 5xx, wire size and idle prune.
- No git repository is present in this folder; all changes are uncommitted working-tree edits.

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
- **No Unity Editor here.** Client `.cs` edits are unverifiable in this environment; keep them
  small, compile-safe by inspection, and flag them as unbuilt in your report.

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
| `Docs/HTTP_API.md` | endpoints, auth, status codes, rate limits, snapshot semantics |
| `Docs/CODEBASE_MAP.md` | file-by-file responsibilities and entry points |
| `Docs/DEVELOPMENT_WORKFLOW.md` | build/test/harness workflow, how to add features, debugging |
| `Docs/PERFORMANCE.md` | measured four-player baseline, budgets and how to re-profile |
| `Docs/OPEN_WORK.md` | prioritised backlog, risks, and the "do not regress" list |
| `Docs/CLAUDE_TASK_PROMPT.md` | ready-to-paste bootstrap prompt for another AI agent |
| `Docs/FULL_GAME_PLAN.md` | design ambition and milestone history (living design doc) |
| `Docs/DEBUG_AND_POLISH_PLAN.md` | debug/polish checklist and progress log |
| `Docs/ART_DIRECTION.md` | palette, materials, lighting, UI typography |
| `Docs/GameDesignDocument.md`, `Docs/COMPREHENSIVE_GDD.md` | original long-form GDDs |
| `HANDOVER_2026-10-23.md` | historical snapshot; **stale**, kept for context only |
