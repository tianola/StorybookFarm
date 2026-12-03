# Performance Profile

What the server actually costs under four-player load, measured by the server itself, and the
budgets a change must stay inside. Numbers are only useful with a date and a machine attached, so
each baseline carries both.

---

## 1. How it is measured

`scenario profile` (`Tools/scenarios.ps1 -Scenario profile`) applies the same load as `scenario soak`
— four clients moving and polling at ~10 Hz plus a committed command every third tick — and reads
`/diagnostics` every two seconds while it runs. `/diagnostics` excludes itself from the request
percentiles, so sampling does not flatter the numbers it reads.

The scenario asserts budgets (below) and writes the full sample series plus the final summary to
`Artifacts/scenarios/run-<timestamp>/profile/profile.json`. Nothing else about the run is
interpreted: the artifact is the record, this file only explains what it means.

```bash
dotnet build Server
powershell.exe -NoProfile -ExecutionPolicy Bypass -File Tools/scenarios.ps1 -Scenario profile
# longer window for a steadier tail:
powershell.exe -NoProfile -ExecutionPolicy Bypass -File Tools/scenarios.ps1 -Scenario profile -ProfileSeconds 120
```

## 2. Budgets the scenario enforces

| Measure | Budget | Why that number |
| --- | --- | --- |
| request p95 | < 25 ms | ~25× the warm p95 on the dev box; catches a rebuild-the-world regression, not a slow machine |
| worst request p99 across samples | < 75 ms | a single bad *sustained* window fails the run; one cold first request does not |
| snapshot p95 | < 8 ms | a four-player snapshot is built in ~0.1 ms; 8 ms means it is being rebuilt per poll |
| snapshot max bytes | < 200 KB | the poll is the wire cost; a four-player valley is ~19 KB |
| save p95 | < 80 ms | generous, but a save that doubles is visible |

## 3. Baseline — 2026-11-28

Dev box, Windows, `net8.0`, Debug build, four players, 30 s window, 51 ticks, 204 moves, 204 polls,
17 committed commands, 21 saves, 413 snapshots. Artifact
`Artifacts/scenarios/run-20261128-183534/profile/profile.json`.

| Measure | p50 | p95 | p99 | max |
| --- | --- | --- | --- | --- |
| HTTP request | 0.399 ms | 8.995 ms | 10.989 ms | 74.859 ms |
| Snapshot build | 0.089 ms | 0.150 ms | 0.215 ms | 21.971 ms |
| Save (persist before publish) | 9.499 ms | 11.629 ms | 23.215 ms | 23.215 ms |

Other numbers: 13.7 requests/s served, snapshot 19 237 B last / 19 297 B max, status histogram
`200: 414`, zero 4xx/5xx.

### What the numbers say

- **Snapshot assembly is not the cost.** 0.089 ms p50 with a 19 KB payload is what "reuse the static
  views" bought; the poll hot path has roughly two orders of magnitude of headroom.
- **The request tail is the save.** Request p50 is 0.4 ms and request p95 is 9.0 ms, i.e. the p95
  request is a persist-before-publish write, not a poll. Every millisecond in `save` shows up as a
  request tail because the world lock is held across it.
- **Save p50 is 9.5 ms for an 8 KB file.** That is the one number worth improving. The code path
  (`FileFarmStore.Save`) performs three durable file operations per save: the temp write with
  `Flush(flushToDisk: true)`, then `RotateBackup` — a `File.Copy` of the save to `.bak.tmp` followed
  by `AtomicFile.Replace` — then the `AtomicFile.Replace` of the temp over the save. Hypothesis: the
  rotation doubles the fsync count. Not yet isolated by measurement; the next step (below) is to
  prove it.
- **Two outliers are warm-up, not steady state.** The 74.9 ms request max and 22.0 ms snapshot max
  appear in the first sample only (JIT, first content/world build). The p95 drifts down across the
  window (20.6 → 9.0 ms) as those samples age out of the 1024-sample ring.
- **13.7 req/s is the client's speed, not the server's ceiling.** The scenario drives requests
  sequentially from one PowerShell process; it measures per-request cost, not capacity.

### Repeatability

The same command inside a full `9/9` gate run (after the soak had already exercised the disk) reported
request p50 0.334 / p95 1.496 / p99 10.540 ms, snapshot p95 0.117 ms and save p95 **29.511 ms**
(`run-20261128-184232/profile/profile.json`). So the request percentiles move by a factor of a few
and the save tail moves by 2–3× with machine load. Compare two runs on the same machine and window,
and prefer the trend across the sample series in `profile.json` over one final number.

**Measured again 2026-12-03 with the same code:** p95 5.80 / p99 15.28 ms and save p95 18.14 ms in
a full run; p95 2.75 / p99 14.51 ms and save p95 16.17 ms alone on a quiet box — both inside the
budgets. With the machine at 79% CPU, the p99 check alone tripped at 84.07 and 152.54 ms while p95
stayed in single digits. The p99 budget therefore measures the box as much as the server; judge a
failure by repeating it on a quiet machine before treating it as a regression.

## 4. Candidate, done on 2026-11-29 — the measurement is in section 6

Rotate the backup with the single atomic replace that already exists:
`File.Replace(temp, save, backup)` moves the old committed file to `.bak` as part of the same
operation, removing the copy, the `.bak.tmp` file and one durable write per save. Test-first: the
existing backup tests (`PersistenceTests`) already pin the semantics — a save leaves one `.bak`
equal to the previous generation, a corrupt save recovers from it, and a recovered save does not
promote the corrupt file. Target: save p50 near the cost of one fsync (~3 ms), measured again with
`scenario profile` and compared against the table above.

## 5. What this profile does not cover

- Frame rate, draw calls, memory and mobile layout: the Unity client cannot be built or run in this
  checkout, so no client-side number exists.
- Long-run drift: the soak's save-size and 5xx budgets cover growth over 40 s (and 128 s with
  `-SoakIdlePrune`), not a multi-hour session.
- Release build and CI hardware: the baseline is a Debug build on one dev machine. Re-run the same
  command elsewhere before comparing across machines.

## 6. Baseline — 2026-11-29, after the save change and the 600 m valley

Dev box, Windows, `net8.0`, Debug build, four players, 30 s window, 67 ticks, 268 moves, 268 polls,
22 committed commands, 27 saves, 555 snapshots. A review player was running on the same machine, so
these are loaded-machine numbers. Artifact `Artifacts/scenarios/run-20261129-193448/profile/profile.json`.

| Measure | p50 | p95 | p99 | max |
| --- | --- | --- | --- | --- |
| HTTP request | 0.341 ms | 3.171 ms | 4.808 ms | 53.178 ms |
| Snapshot build | 0.089 ms | 0.130 ms | 0.160 ms | 15.282 ms |
| Save (persist before publish) | 3.283 ms | 8.876 ms | 15.043 ms | 15.043 ms |

### What changed

- **The save prediction held.** Section 4 expected one fsync, ~3 ms. Save p50 went 9.499 → 3.283 ms
  and the save p95 went 11.6 ms (and 29.5 ms in the loaded gate run) → 8.876 ms. The request tail
  follows it down, 8.995 → 3.171 ms p95, because the world lock is held across the save.
- **The snapshot is now the number to watch.** The payload grew 19.3 KB → 25.1 KB when the valley
  opened to 600 m and gained its animals. Assembly is still 0.089 ms p50, so this is wire cost, not
  CPU: the authored catalogue is re-sent on every poll. The fix is to hand it over once at join —
  `Docs/OPEN_WORK.md` §1.F. `SnapshotBudgetTests` holds a 30 KB ceiling meanwhile.
- **Still a single-client measurement.** 18.3 req/s is the harness driving requests sequentially,
  not a capacity figure.

### Running it while something else holds `Server/bin`

`Tools/scenarios.ps1` takes `-ServerDll <path>`, so a build that had to land elsewhere can still be
profiled:

```bash
dotnet build Server/StorybookFarm.Server.csproj -p:BaseOutputPath=Artifacts/overhaul/profileout/
powershell.exe -NoProfile -File Tools/scenarios.ps1 -Scenario profile -ServerDll Artifacts/overhaul/profileout/Debug/net8.0/StorybookFarm.Server.dll
```

## 7. The poll after the catalogue — 2026-11-29

`678927a` moved the authored valley out of the poll: a client that asks for it at join is sent
state only afterwards. Measured by `scenario profile`, whose four clients now join the way the
Unity player does:

| Measure | Before (section 6) | After |
| --- | --- | --- |
| Snapshot bytes, steady state | 25 101 B | 14 427 B |
| Snapshot build p50 | 0.089 ms | 0.097 ms |
| Request p95 | 3.171 ms | 2.228 ms |
| Save p50 / p95 | 3.283 / 8.876 ms | 3.442 / 8.457 ms |

Artifact `Artifacts/scenarios/run-20261129-205809/profile/profile.json`. The run's `maxBytes`
(40 KB) is the join reply, which carries the complete valley *and* the catalogue once; the number
that matters for the 10 Hz poll is the steady-state one above. Assembly cost did not move, because
the work was never the problem: the bytes were.
