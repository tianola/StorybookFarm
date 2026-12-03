# Storybook Farm

A four-player, server-authoritative co-op storybook life-sim: a painted valley you farm, gather in,
trade inside, and walk out of at night. The server owns every rule; the client owns every pixel and
never decides an outcome.

The design in one sentence: **every world mutation is a validated command applied to an immutable
copy, persisted before it is published, and observable through the wire snapshot.**

## Layout

| Path | What lives there |
| --- | --- |
| `Server/` | ASP.NET Core (.NET 8) authoritative game server: world state, rules, combat, economy, quests, NPCs, interiors, enemy AI, persistence. Loopback-only by design. |
| `Client/` | Unity 6 project (`6000.6.7f1`): procedural valley, HUD, movement, animation, audio. A view that reads snapshots and sends commands. |
| `Shared/Runtime/` | The one package both sides compile against: wire DTOs (`Contracts.cs`) and the region anchors (`WorldRegionAnchors.cs`) that keep generated scenery and authored content on the same map. Unity imports it as `com.storybookfarm.protocol`; the server links the source files. |
| `Tests/` | xUnit suite — rule tests, persistence/migration tests, HTTP tests against a real host, fuzz and invariant tests. |
| `Tools/` | `scenarios.ps1` (end-to-end HTTP harness), the capture/probe scripts and their helpers. |
| `Docs/` | Architecture, implemented gameplay rules, HTTP API, codebase map, workflow, performance, plan, open work, changelog. |
| `LocalData/`, `Artifacts/` | Runtime saves and logs, and harness/Unity result artifacts. Both are gitignored. |
| `Mods/`, `Art/` | Data-only mod packs (items and recipes registered at startup) and art sources. |

## Build and test

```powershell
# server + rule tests (no server process needed)
dotnet build Server -v q --nologo          # expect 0 warnings / 0 errors
cd Tests && dotnet test -v q --nologo      # 348 tests as of 2026-12-03

# end-to-end harness: real HTTP, one fresh save per scenario, artifacts under Artifacts/scenarios/
powershell.exe -NoProfile -ExecutionPolicy Bypass -File Tools/scenarios.ps1                 # all nine
powershell.exe -NoProfile -ExecutionPolicy Bypass -File Tools/scenarios.ps1 -Scenario hunt  # one
```

The harness runs its own server on `127.0.0.1:5299` and prints a PASS/FAIL table; `profile` samples
`/diagnostics` against the budgets in `Docs/PERFORMANCE.md`.

Unity EditMode (client logic, world generation, anchors) runs through the Editor in batch mode:

```powershell
& 'C:\Program Files\Unity\Hub\Editor\6000.6.7f1\Editor\Unity.exe' -batchmode -nographics `
  -projectPath Client -runTests -testPlatform EditMode `
  -testResults "$PWD\Artifacts\unity-world-results.xml" `
  -logFile "$PWD\Artifacts\unity-world-tests.log"
```

Wait for Unity to exit before reading the XML; a returned shell is not a finished run. EditMode
proves compilation and automated behaviour — not rendered quality, PlayMode feel, frame rate or
mobile layout.

## Play it

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File Start-StorybookFarm.ps1
```

The launcher builds or finds the server, refuses to reuse a `127.0.0.1:5274` listener it cannot
identify, waits for `/health`, launches the Unity player and writes its save to `LocalData/farm.json`
with a one-generation `.bak`. `Play-StorybookFarm.cmd` is the same path from Explorer. Server and
launcher logs are in `LocalData/`.

## Where the plan and the status live

- **`HANDOFF.md`** — read this first: verified state, first-ten-minutes commands, repository map,
  the non-negotiable invariants, known gaps, and the gotchas that cost an hour.
- **`Docs/FULL_GAME_PLAN.md`** — the design ambition and milestone history.
- **`Docs/OPEN_WORK.md`** — prioritised backlog, risks, and the do-not-regress list.
- **`Docs/GAMEPLAY_SYSTEMS.md`** — what the server actually does today, with the constants quoted
  from source. `Docs/ARCHITECTURE.md`, `Docs/HTTP_API.md` and `Docs/CODEBASE_MAP.md` cover the rest.
- **`Docs/CHANGELOG.md`** — day-by-day record of what changed and why.

## Status

Verified on 2026-12-03: server builds clean, 348 xUnit tests pass, 125 Unity EditMode tests pass
(including a 128-seed × 9-region alignment sweep), and all nine harness scenarios pass functionally
except `profile`, whose sustained-p99 budget is a machine-load measurement and was tripped at ~79%
CPU while passing at normal load.

Not verified: rendered playthrough, PlayMode behaviour, frame rate, mobile and 4:3 layouts. The
current goals, in order, are in `HANDOFF.md` §3a and the prioritised gaps in `Docs/OPEN_WORK.md`.

## Contributing

`Docs/DEVELOPMENT_WORKFLOW.md` is the working contract: write the failing test first for any
behaviour change, keep wire changes additive, keep rules free of wall-clock time and randomness, and
report what was checked separately from what was not.
