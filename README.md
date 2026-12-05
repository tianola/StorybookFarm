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
cd Tests && dotnet test -v q --nologo      # 350 tests as of 2026-12-04

# end-to-end harness: real HTTP, one fresh save per scenario, artifacts under Artifacts/scenarios/
powershell.exe -NoProfile -ExecutionPolicy Bypass -File Tools/scenarios.ps1                 # all ten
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

### Double-click player (no Unity Hub)

`Play\` holds a standalone Windows build. Double-click **Storybook Farm** on the Desktop (made by
`Play\Create-Desktop-Shortcut.ps1`) or `Play\Play-StorybookFarm.cmd`. The launcher starts
`Server\bin\Release\net8.0\StorybookFarm.Server.dll` on `127.0.0.1:5274` if nothing healthy is
listening, opens the player at the main menu, and stops only the server it started when the game
closes. A server already running is reused and left running. Rebuild steps are in HANDOFF.md under
"Double-click player".

Gamepad exploration controls: left stick or D-pad to move, South (A/Cross) to interact,
North (Y/Triangle) for the journal, Select/View for the map, East (B/Circle) to close panels
or leave build mode. Menus focus the first available control and cycle within the active panel.
Keyboard and touch remain available. Selected controls have a dark outline, reviewed on the map.
Controller text entry, remapping, all-panel focus review
and device testing are still open.

## Where the plan and the status live

- **`HANDOFF.md`** — read this first: current state, what finished, what is open, first commands,
  the invariants and the gotchas that cost an hour.
- **`Docs/FULL_GAME_PLAN.md`** — the design ambition and milestone history.
- **`Docs/OPEN_WORK.md`** — prioritised backlog, risks, and the do-not-regress list.
- **`Docs/GAMEPLAY_SYSTEMS.md`** — what the server actually does today, with the constants quoted
  from source. `Docs/ARCHITECTURE.md`, `Docs/HTTP_API.md` and `Docs/CODEBASE_MAP.md` cover the rest.
- **`Docs/CHANGELOG.md`** — day-by-day record of what changed and why.

## Status

Verified on 2026-12-05: 479 xUnit tests pass. The last full Unity EditMode run (141/141, 2026-12-04)
predates the menu, property and home-offer tests. The latest full HTTP harness is **9/10**: every
functional scenario passes and `profile` exceeds its request-tail budget.

Playable on the server and covered by tests: seasons with seasonal prices and crop quality, soil,
hens, a main menu with save/load, versioned saves with boot backups, the six-arc story chain and
two ruin vault levels, farm upgrades and the property screen (`U`), hearth cooking, a three-level
cottage and a buyable hillside cabin, beasts and a boss per wild region with telegraphed attacks,
and expedition quests paid by route length.

Not yet verified: the menu, combat views and property screen in the Unity editor, cabin art,
a played-week balance pass, the 4-hour soak result, hardware controls and phone layout.
`HANDOFF.md` §4 and `Docs/OPEN_WORK.md` §0 list what is open, in order.

## Contributing

`Docs/DEVELOPMENT_WORKFLOW.md` is the working contract: write the failing test first for any
behaviour change, keep wire changes additive, keep rules free of wall-clock time and randomness, and
report what was checked separately from what was not.
