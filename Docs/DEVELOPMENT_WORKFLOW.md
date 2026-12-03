# Development Workflow

How to make a change here without breaking the valley. Commands assume Git Bash on Windows from
the repository root (`C:\DATA\Games\StorybookFarm`).

---

## 1. Prerequisites

- .NET 8 SDK (server + tests).
- Windows PowerShell 5.1 (launcher and harness; the scripts are written for it).
- Unity 6 (`6000.6.7f1` installed here) for client builds, capture tours and EditMode tests.
  Nothing in `Server/`, `Tests/`, `Tools/` needs Unity.
- No package installs, no services, no cloud credentials. The server is loopback-only.

## 2. The three verification levels

### Level 1 — rules (seconds)
```bash
dotnet build Server -v q --nologo        # expect: 0 Warning(s), 0 Error(s)
cd Tests && dotnet test -v q --nologo    # 348 passed on 2026-12-03; expect all current tests green
```

### Level 2 — one end-to-end scenario (tens of seconds)
```bash
dotnet build Server
powershell.exe -NoProfile -ExecutionPolicy Bypass -File Tools/scenarios.ps1 -Scenario hunt
```
The harness starts its own server on `127.0.0.1:5299`, with a fresh save in
`Artifacts/scenarios/run-<timestamp>/<scenario>/farm.json`. It prints a PASS/FAIL line per scenario
and writes `run-<timestamp>/<scenario>.json` (pass flag, error, every check name/ok/detail, log
size) beside that scenario's `server.log` and `server.err.log`.
A green run deletes the save; a red run keeps it for inspection.
Far-region scenarios can take longer than the old village-map checks: `Move-To` now allows 120 s
and can keep a second client alive during travel with `-KeepAliveToken`.

### Level 3 — everything
```bash
powershell.exe -NoProfile -ExecutionPolicy Bypass -File Tools/scenarios.ps1
```
Nine scenarios: `farm`, `trade`, `interior`, `combat`, `reconnect`, `ping`, `hunt`, `soak`,
`profile`. Expect `9/9` PASS. Two are long: the soak's `-SoakSeconds` (default 40) sets its load
window and `-SoakIdlePrune` adds the ~128 s idle-prune phase; the profile's `-ProfileSeconds`
(default 30) sets how long it samples `/diagnostics` and how much of a baseline it records in
`Artifacts/scenarios/run-<timestamp>/profile/profile.json` (see `Docs/PERFORMANCE.md`). Run either
alone with `-Scenario soak` / `-Scenario profile`. The runner always finishes every scenario and
always writes artifacts, even after a failure.

### Unity EditMode

On the current machine, run Unity batch tests with `-runTests -testPlatform EditMode` and write
XML output under `Artifacts/`. The command may return before its Unity process exits: wait for that
process, then inspect the XML's `test-run` result and failures. EditMode proves compilation and
the selected pure/client tests; it does not replace rendered playtesting.

### Manual play
```bash
powershell.exe -NoProfile -ExecutionPolicy Bypass -File Start-StorybookFarm.ps1
```
It refuses to reuse or kill a port 5274 listener it cannot identify, starts the server, waits for
`/health`, then launches the player. Server logs live in `LocalData/`.

## 3. How to add a player verb

1. Add the name to `GameRules.KnownActions`.
2. Validate its envelope in `GameRules.Validate` (required fields, ranges, catalogue lookups).
3. Add a `case` in `Apply` calling a new `private static bool YourVerb(...)` that:
   - takes `FarmAction`, `FarmData next`, `PlayerSession`, `now`, `out string message`;
   - mutates only the immutable `next` copy (or returns a new one);
   - never writes to disk, never touches another session unless the design says so.
4. If it is outdoors-only, add it to `IndoorForbidden`.
5. Add a test in `GameplayTests`/a focused file. Include the refusal cases (too far, wrong tool,
   indoors, not enough coins) — the refusal is part of the contract.
6. If the client must expose it, add the UI affordance in `FarmUi`/`GameplayView` — and mark it
   unverified until an Editor build confirms it.
7. If it is player-visible over HTTP, extend the matching scenario and quote the artifact.

## 4. How to change enemy AI

Everything lives in `Server/Enemies.cs`:
- Constants at the top of `EnemyAi` (perception, cone, memory, speeds, leash, pack radius).
- Behaviour in `EnemyBrain` (pure transitions) and `EnemySimulation` (`Step`, `Perceive`,
  `AlertPack`, `Move`).
- Combat integration is only `IEnemyPositions.Position` and `.Alert`, called from
  `GameRules.Attack`.

Rules of the road:
- Keep it deterministic: no `DateTime.UtcNow`, no random, no dictionary-order iteration.
- Keep movement a straight step (`StepToward`) with `dt` clamped; there is no navmesh data.
- Update `Tests/EnemyAiTests.cs` **and** `Scenario-Hunt` in `Tools/scenarios.ps1`.
- Assert on the wire snapshot (`EnemySnapshot.state`, `.target`, positions), not on internals.
- Write the test first when changing behaviour: it must fail on the old code.

## 5. How to write a server test

Use `TestWorld` (see `Tests/TestWorld.cs`):

```csharp
var w = new TestWorld();
var token = w.Player("Ada").token;
w.Walk(token, -45, 16);                 // advances the fake clock in 0.25 s slices
var reply = w.Act(token, new FarmAction { action = "attack", enemyId = 0 });
var snapshot = w.Snapshot(token);       // what a client would receive
w.Advance(1.5, token);                  // time passes, sessions keep polling
```

- The clock is fake and exact; never `Thread.Sleep`.
- `w.Act` asserts HTTP 200 and returns the reply; a rule refusal is `ok=false`.
- `MemoryStore.FailWrites` injects disk failure to prove the 503/rollback path.
- `w.Restart()` simulates a process restart over the same save.
- Prefer asserting user-visible invariants over internal fields.

## 6. How to write/extend a scenario

Inside `Tools/scenarios.ps1`:

```powershell
Start-ScenarioServer 'mycase' | Out-Null      # fresh save, own server
$alice = Join-Farmer 'Case Alice' 'case-claim'
Move-To $alice 'Case Alice' -45 16
$farm = Get-Farm $alice
Check 'the server agrees the player arrived' (...[bool expression]...) "detail=$x"
$reply = Act $alice @{ action = 'ping' }
```

- `Check` throws on failure, which records the failure and stops that scenario (others still run).
- Use `[Math]::Round(..., 2)` in details so the artifact is readable.
- Never assume a listener you did not start; `Start-ScenarioServer` enforces that.
- Prefer polling the wire (`Get-Farm`, `Enemy-Of`, `Player-Of`, `Distance-Between`) over `sleep`.

## 7. Coding conventions

- `Server/` and `Tests/` use nullable enabled, `#nullable enable` per file; `Contracts.cs` and the
  server csproj keep nullable **disabled** for Unity's `JsonUtility`.
- Records + `with` for world state. Replace dictionaries/arrays, never mutate shared instances.
- Comments explain *why* (a rule, a past bug, a trade-off), not what the next line does.
- Errors surfaced to the player are short sentences with a next step ("Walk closer to the oven.").
- Server-side logging is `Console.Error` with an ISO timestamp and a `[StorybookFarm.X]` tag, and
  only for failures/refusals worth diagnosing. Do not log per poll.
- Keep `BuildSnapshot` allocation-light; no catalogs or LINQ rebuilds per poll beyond what exists.

## 8. Debugging toolkit

| Tool | Use |
| --- | --- |
| `GET /diagnostics` | p50/p95/p99 request/snapshot/save ms, status histogram, snapshot bytes, sessions |
| `--Farm:JournalPath=...` | records commands + pre-command worlds; `JournalReplay` re-runs them |
| `--Farm:ProbeVehicle=...` | dev-only mount grant for the camera probe (name must start `Probe `) |
| `Tools/scenarios.ps1 -Scenario x` | reproduce a bug through the real wire |
| `--Logging:LogLevel:Default=None` | silence ASP.NET request logs in tests |
| `LocalData/*.log` | launcher and server stdout/stderr, rotated by size and age |

## 9. Continuous integration

`.github/workflows/ci.yml` runs on every push/PR on `windows-latest`:
- `dotnet build Server/StorybookFarm.Server.csproj -c Release`
- `dotnet test Tests/StorybookFarm.Tests.csproj`

The Unity player is deliberately not built in CI (license + time); client changes require a local
Editor build and a visual pass before they can be called verified.

## 10. Common failures and what they mean

| Symptom | Cause / fix |
| --- | --- |
| `Cannot acquire exclusive farm save ownership` | another server on the same save; stop it, do not delete `.lock` |
| `Port 5299 is already in use` | a previous harness server survived; kill that PID (the script names it) |
| `Server build not found at …` | run `dotnet build Server` first |
| Save refused, action returns 503 | injected/real disk failure; nothing changed, retry is safe |
| 409 at join | name busy/claimed, content hash mismatch, or valley full |
| Tests fail only in a full run | a static catalog was mutated by a test; `ContentLoader`/catalog registration is process-global |
| Snapshot budget test fails | you added per-poll work or widened viewer-scoped data |

## 11. Honest reporting

End every change with:
1. what you changed and why (one paragraph);
2. the exact commands you ran and their results (build/tests/scenarios, with counts);
3. what you did **not** verify (Unity visuals, framerate, mobile, manual play);
4. any remaining risk or follow-up.
