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

## 4. Next candidate (not done)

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
