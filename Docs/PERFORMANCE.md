# Performance Profile


**Open on 2026-12-05 evening.** (1) Rerun the Pinewood 1080p probe with Blender and every other GPU
user closed (check `\GPU Engine(*)\Utilization Percentage` first); the numbers below were taken on
a shared GPU or reconstructed after the fact. (2) Read the 4-hour soak at
`Artifacts/soak/run-20261205-164525/summary.json` (started 16:45 Athens, `Tools/soak-4h.ps1`,
heap capped at 100 MB). Short soaks: `run-20261205-163949` passed (memory slope 41.7 MB/h);
`run-20261205-163517` failed only the memory check (1284 MB/h, no heap cap). (3) The scenario
`profile` p99 tail (§ "Server profile gate" below).

## Pinewood slow-frame investigation: display, VSync, caps and background load — 2026-12-05

Same scene, build and settings as the section below (PC tier, held `13-pinewood`, 1920×1080,
2× MSAA, two cascades, 20 s sample after a 5 s discard), plus `-perfTarget N`, `-perfVsync N` and
`-perfSeries <file>` on the probe. The desktop is 3440×1440 at **100 Hz** and the player ran in a
1920×1080 window unless marked fullscreen. Per-frame series and GPU load: `Artifacts/pinewood-perf-20261205/<run>/series.csv`, `gpu3d.csv`.

| Windowed run | Frame p50 / p95 / max (ms) | Note |
| --- | --- | --- |
| Cap 60, three clean-ish runs | 16.7 / 16.7–17.7 / 24.9–44.5 | other GPU load 19% (two runs) |
| Cap 60, earlier run (section below) | 16.7 / 20.3 / 37.8 | GPU p95 19.8 ms; Blender was on the GPU |
| Cap 50 | 20.0 / 20.0 / 25.5 | GPU mean 3.3 ms, p95 3.5 |
| Cap 100 | 10.0 / 11.9 / 18.1 | |
| VSync on (100 Hz), 3 runs | 10.0 / 20.0 / 30–72 | every run: about 5% of frames take two refreshes |
| Uncapped, 2 runs | 5.9–6.7 / 14.7–15.7 / 22–30 | split distribution again; other GPU load 43–45% |
| Fullscreen, cap 60 | 16.7 / 16.7 / **469** | one hitch of 469 ms |
| Fullscreen, VSync on | 10.0 / 20.9 / **300** | one hitch of 300 ms; fps 81 |

Findings:

- **The slow frames at the 60 fps cap came from other programs.** At the time of the check
  Blender held 61–66% of the 3D engine, the machine was at 97–100% CPU, and the run with p95
  20.3 ms is the one with GPU p95 19.8 ms. Three later cap-60 runs, with the other load at
  about 19%, sit at p95 16.7–17.7 ms. The GPU's own time in the clean cap-50 and cap-60 runs is
  3.3–3.6 ms. This points at GPU contention; it does not rule out a GPU clock effect, because
  no clock reading was available (no vendor tool is installed, and the Windows GPU counters give
  utilisation, not clock speed).
- **The uncapped split distribution is not scene cost.** Its fast mode (3–4 ms) and slow mode
  (10 ms and up) appear with the same draw calls and the same main-thread time, and the clean
  cap-100 run has a flat 10.0 ms median. With another process on the GPU it comes back.
- **VSync on this desktop is worse than the cap.** At 100 Hz one in twenty frames misses a
  refresh and takes 20 ms. VSync also overrides the 60 fps cap.
- **Fullscreen did not help.** Both fullscreen runs recorded a single 300–470 ms hitch inside the
  sample window, and the counters show a doubled frame (SetPass 41/82, draw calls 351/704).
  Cause unknown; both runs saw it, so it is more than one-off noise, but with two runs that is not established.
- **Nothing to fix in the PC tier.** The settings stay as they are. The measurements rule out
  the scene's CPU cost, its draw calls and its shadow load as the cause of the slow frames.
- **Open, not measured:** a 60 fps cap on a 100 Hz desktop cannot be shown evenly (frames land
  on 10 ms ticks, alternating 10 and 20 ms), so motion may judder even though the elapsed
  interval reads a flat 16.7 ms. The probe cannot see that. A clean run needs the GPU idle, or
  a 60 Hz display.

Reproduce, for example the capped run: `-sampleTour <dir> -onlyStop 13-pinewood -perfProbe 20 -perfDiscard 5 -perfSeries <dir>\series.csv -perfTarget 60 -screen-width 1920 -screen-height 1080 -screen-fullscreen 0`.

## Pinewood 1080p render counters and tier comparison — 2026-12-05

Visible Windows development player, Radeon RX 580/D3D11, 1920×1080 windowed, VSync off,
held `13-pinewood` tour stop, 5-second discard plus the one-second guard, 20-second sample.
The probe now also logs main/render-thread execution time from FrameTimingManager and the
per-frame render counters. "Before" is `-perfBaseline` in the same build (4× MSAA, four cascades
at 50 m, per-clump draws). Frame columns are the elapsed frame interval, which includes scheduling and presentation waits.

| Run | Frames | Frame mean / p95 / max (ms) | GPU mean / p95 | Main thread mean / p95 | Draw calls | Shadow casters | Triangles |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Baseline, uncapped | 2656 | 7.5 / 16.0 / 41.2 | 4.3 / 13.7 | 2.8 / 3.8 | 1016 | 466 | 89k |
| Baseline, repeat | 2930 | 6.8 / 15.6 / 17.1 | 4.9 / 13.8 | 2.2 / 3.1 | 1003 | 465 | 89k |
| PC tier, uncapped | 2639 | 7.6 / 15.6 / 33.0 | 6.8 / 15.5 | 2.5 / 3.6 | 341 | 93 | 76k |
| PC tier, repeat | 2367 | 8.5 / 18.8 / 38.7 | 7.4 / 17.7 | 2.4 / 3.6 | 360 | 106 | 82k |
| PC tier, rebuilt player | 3185 | 6.3 / 14.1 / 19.5 | 5.9 / 14.1 | 2.0 / 2.9 | 336 | 94 | 74k |
| PC tier, 60 fps cap | 1192 | 16.8 / 20.3 / 37.8 | 7.3 / 19.8 | 3.1 / 4.4 | 349 | 105 | 80k |
| Mobile tier, uncapped | 3786 | 5.3 / 12.5 / 32.3 | 2.8 / 12.1 | 1.8 / 2.9 | 179 | 41 | 40k |
| Mobile tier, repeat | 3875 | 5.2 / 12.4 / 26.5 | 3.0 / 12.2 | 1.8 / 2.8 | 176 | 38 | 38k |

Render-thread time stayed under 1 ms p95 in every run. SetPass calls: 41–43 (PC and
baseline), 33 (Mobile). The `Batches Count` recorder reads 0 in this player and carries no data.

What this shows:

- The main thread peaks at 4.4 ms p95 and the render thread under 1 ms, so Pinewood is not
  CPU-bound at 1080p on this machine.
- The PC tier cuts draw calls by about two thirds (≈1010 → ≈345) and shadow casters by about
  four fifths (≈466 → ≈98) against the baseline. The frame p95 did not follow: 14.1–18.8 ms
  against 15.6–16.0 ms, and the PC runs' GPU mean was higher (5.9–7.4 against 4.3–4.9 ms).
- Every configuration, Mobile included, has the same split distribution (p25 about 2–3.6 ms,
  p75 about 8–12 ms). Because it does not track scene cost, it may come from GPU clock states or
  windowed presentation. These logs do not establish the cause.
- **60 fps at 1080p is met on average but not at p95 in this run** (see the investigation above: the p95 miss came from other programs on the GPU). With the cap the mean is 60 fps
  (16.8 ms) and the median 16.7 ms, but p95 is 20.3 ms and max 37.8 ms: at least 5% of frames
  miss the 16.7 ms budget. The capped GPU p95 (19.8 ms) is above every uncapped PC run, which
  would fit the GPU clocking down under a cap. This has not been tested.
- The Mobile tier (24 m, one cascade) halves draw calls, shadow casters and triangles against
  PC and gives the lowest p95 (12.4–12.5 ms). An RX 580 is not phone hardware, so this measures
  the settings' relative cost only, not mobile frame rate.

The Mobile rows came from a temporary build with Mobile allowed on Standalone in
`QualitySettings.asset`, launched with the new `-perfQuality Mobile` switch. The setting was
restored and the review player rebuilt; that rebuilt player logs `quality=PC` (the
"rebuilt player" row). In the shipped Windows player `-perfQuality Mobile` logs "unknown" and
leaves PC in place, because Mobile is excluded there.

The tour joins the loopback server on 5274. For these runs that was an idle server left over
from `Artifacts/hud-clock-16x9-20261205/`, so its `farm.json` gained visitor entries; the
untouched copy is `Artifacts/pinewood-perf-20261205/hud-clock-farm-before.json`.

Evidence: `Artifacts/pinewood-perf-20261205/<run>/player.log`, runner `run.ps1` in the same
folder. Builds: `Artifacts/unity-pinewood-perf-build-20261205.log`,
`Artifacts/pinewood-perf-20261205/unity-build-mobile-tier.log`, `unity-build-restored.log`.
One held stop on one machine in a development build; not traversal, combat, streaming or
release evidence.

Reproduce (PC tier, capped):

```powershell
Artifacts\Windows-review\StorybookFarm.exe -sampleTour Artifacts\pinewood-review -onlyStop 13-pinewood -perfProbe 20 -perfDiscard 5 -screen-width 1920 -screen-height 1080 -screen-fullscreen 0
```

Add `-perfUncapped` for raw cost and `-perfBaseline` for the before state.

## Server profile gate and evidence preservation — 2026-12-05

Full `Tools/scenarios.ps1` run `Artifacts/scenarios/run-20261205-005956/` passes all nine
functional scenarios, including pond/hunt/40-second soak, but profile fails worst sampled
request p99 **112.401 ms** against 75 ms. Final request p95/p99 are 5.937/17.596 ms;
252 moves, 252 polls, 21 actions, 13 samples, zero request failures/5xx. Detailed samples were
lost because the script wrote them after the throwing budget assertions. The cause of the
112 ms observation therefore cannot be isolated from this run's retained data.

`Scenario-Profile` now writes the sample series/final diagnostics before any assertion, with
all budgets unchanged. Negative verification: `-Scenario profile -ProfileSeconds 1` fails
insufficient load as expected but preserves its one sample at
`Artifacts/scenarios/run-20261205-010628/profile/profile.json`.

A separate normal 30-second repeat passes all ten profile checks:
`Artifacts/scenarios/run-20261205-010639/profile/profile.json`. Four clients, 116 moves,
116 polls, 9 actions, 12 samples, zero request failures/5xx. Request p50/p95/final p99:
0.479/8.730/21.528 ms; worst sampled p99 **72.037 ms**, close to the 75 ms budget. Snapshot
p95 .312 ms, max payload 47,203 B (includes catalogue joins); final state-only reply 17,817 B.
Save p50/p95 13.892/22.631 ms over 14 saves. This lower-throughput sequential harness run
does not establish server capacity or a tail improvement. There is no single full 10/10 gate.

The repeat's 72.037 ms p99 appears at uptime 1.229, 3.618 and 5.754 s, then falls to 21.528 ms.
Percentiles include earlier requests cumulatively until the diagnostic ring rolls over. The
script excludes the first *sample* for its worst-p99 check, but that does not remove startup
observations from later percentiles. Separate cold-start from steady-load timing before
attributing this tail to saves or host load; neither cause is proven by these artifacts.

## Nine-region offline movement sample, camera fallback fix — 2026-12-05

Visible Windows development player, Radeon RX580/D3D11, 1920×1080, uncapped, VSync off,
2× MSAA, two cascades. Each run starts at `WorldGen.Site(20261023, region).Center`, then uses
the existing northbound camera script through idle/walk/turn/sprint/reverse/drive/stop phases.
These are offline speed multipliers; there are no actual vehicle mounts or server actors.
Frame samples last 15 seconds after a 2-second discard plus a one-second guard. Camera
spikes/hitches cover the full script, so their window differs from the frame percentiles.

Initial batch, before the minimum-distance fallback fix:

| Region | Frame p95 / max (ms) | Camera spikes | Hitches >50 ms |
| --- | --- | --- | --- |
| Pinewood | 4.4 / 19.4 | 0 | 0 |
| Wood | 4.0 / 9.6 | 0 | 0 |
| Grotto | 3.8 / 9.0 | 0 | 0 |
| Coast | 4.0 / 5.5 | 0 | 0 |
| Meadow | 3.8 / 10.9 | 0 | 0 |
| Highlands | 3.9 / 5.8 | 110 | 0 |
| Ruins | 3.8 / 5.3 | 0 | 0 |
| Marsh | 4.1 / 5.8 | 0 | 0 |
| Badlands | 3.6 / 12.7 | 0 | 0 |

Evidence: `Artifacts/pinewood-traversal-20261205/player.log` and
`Artifacts/region-traversal-20261205/<Region>/player.log`; parsed summary:
`Artifacts/region-traversal-20261205/summary-before.json`.

Highlands exposed a final camera fallback that moved too close to the look target when no
clear lateral/orbit/lower/elevated pose existed. The fallback now shortens only when its clear
distance is at least 6 m; otherwise it retains the desired camera pose. This preserves framing
but may leave unresolved scenery occlusion. The enclosed-subject regression passes with the
full 141-test Unity suite; rebuilt player log `Artifacts/unity-region-camera-build-20261205.log`.

| Highlands after fix | Frame p95 / max (ms) | Camera spikes | Full-script hitches |
| --- | --- | --- | --- |
| First follow-up | 4.2 / 133.3 | 0 | 2 |
| Repeat | 4.1 / 9.1 | 0 | 0 |

Logs: `Artifacts/highlands-traversal-fixed-20261205/player.log` and
`Artifacts/highlands-traversal-repeat-20261205/player.log`. The repeat samples 4438 frames,
frame mean 3.4 ms, GPU mean/p95 3.3/4.0 ms; camera max rotation step .256 degrees and max jerk
44 degrees/s. Probe thresholds were unchanged. The two hitches did not recur; their cause is
unknown, so they remain part of the evidence. The other eight regions have not been rerun on
this build. One seed and a short route per region do not establish full-map traversal, combat,
continuous visibility, human comfort, release performance or long-session stability.

Reproduction and process ownership notes: `Docs/DEVELOPMENT_WORKFLOW.md` §12.

## Moving obstacle-aware camera — 2026-12-05

The networked hub route after adding scenery clearance initially recorded 395 translational
spikes (`Artifacts/camera-transition-net-20261205/player.log`). CameraFollow's catch-up allowance
exceeded the existing walk/bike comfort ceilings. Constraining actual motion, without relaxing
the probe, gives 0 spikes in `Artifacts/camera-transition-fixed-20261205/player.log`.
The full camera report records bicycle/car mounts, maximum camera step .111 m, rotation step
.209 degrees, correction .061 m, and one >50 ms hitch. Human comfort is not established by this
metric alone.

The narrower 15-second performance window (2-second discard plus one-second guard) samples
3688 frames: elapsed-frame mean 4.1 ms, p95 5.0 ms, max 15.8 ms; GPU mean 4.0 ms/p95 4.9 ms.
Hardware/settings: RX580, D3D11, 1920×1080, development build, uncapped, VSync off, 2× MSAA,
two cascades. The full-report hitch lies outside that sampled window; timing/cause remains open.
This remains a short hub route, not a dense-region streaming, long-soak or human-playtest claim.

## Market camera solver sample — 2026-12-05

After the real-client farming scenario finished its PNG captures, the visible player sampled
15 seconds following a 25-second discard (plus the probe's one-second guard). At 1280×720,
RX 580/D3D11, uncapped development player, VSync off, 2× MSAA/two cascades: elapsed-frame mean
2.3 ms, p95 2.6 ms, maximum 8.6 ms; GPU mean 1.7 ms/p95 2.2 ms. Thirds were 2.3/2.3/2.3 ms.
Evidence: `Artifacts/farm-camera-framing-20261205/player.log` (6567 sampled frames).
The same run's result confirms plant/water/harvest/sell and its sale PNG shows the complete
avatar using the lateral/lower-angle camera solver. This stationary market sample cannot
establish transition comfort, 1080p performance or dense streaming cost.

## Moving client samples — 2026-12-04

Windows development player, Radeon RX 580/D3D11, 1920×1080, VSync off, uncapped, 2× MSAA,
two shadow cascades. The existing camera route walks north from the homestead through the
village, with bicycle and car phases and a stop. A 15-second frame sample starts after the
probe's 2-second discard policy (plus its initial one-second guard). PNG capture is disabled
when a performance probe is active, so image encoding does not contaminate the run.

| Run | Frames | Frame mean / p95 / max | GPU mean / p95 |
| --- | --- | --- | --- |
| Offline scripted movement | 3614 | 4.2 / 5.2 / 6.0 ms | 4.1 / 5.1 ms |
| Networked movement, real server mounts | 3549 | 4.2 / 5.3 / 13.5 ms | 4.2 / 5.2 ms |

Artifacts: `Artifacts/perf-moving-20261204/player.log`,
`Artifacts/perf-moving-net-20261204/player.log`. The networked camera report confirms bicycle
6.6 m/s, car 14.8 m/s, maximum correction 0.078 m and camera step 0.201 m. It records one
>50 ms hitch over its entire run, while the narrower frame sample above has no >50 ms frame;
the hitch's cause/timing has not been isolated. Offline camera report records zero hitches.

These are short hub routes, not full-map traversal or combat/soak evidence. Do not extrapolate
them to all regions, low-end hardware, streaming into dense woodland or a release player.

Reproduce the networked pass using a fresh save and a server with the development-only
`--Farm:ProbeVehicle=bicycle,car` setting, then launch the visible player with:

```powershell
Artifacts\Windows-review\StorybookFarm.exe -cameraProbeNet -cameraProbeDir Artifacts\moving-review -perfProbe 15 -perfDiscard 2 -perfUncapped -screen-width 1920 -screen-height 1080 -screen-fullscreen 0
```

## Client scene sample — 2026-12-04

A visible Windows development player held the Pinewood tour stop at 1920×1080 on a Radeon
RX 580 using Direct3D11, 2× MSAA, two shadow cascades, VSync off and no frame cap. After a
5-second discard it sampled 20 seconds (3462 frames): elapsed frame interval mean **5.8 ms**,
p95 **16.6 ms**, maximum **21.2 ms**; GPU mean **5.2 ms**, p95 **14.5 ms**. Window-third means
were 5.8 / 5.7 / 5.9 ms. Evidence: `Artifacts/perf-pinewood-held-20261204/player.log`.

The legacy probe labels `cpuAvg`/`cpuP95` describe elapsed frame intervals, including scheduling
and presentation waits, not CPU execution time. Logs now state this and record hardware,
resolution, development-build status and frame limiting settings.

The first run (`Artifacts/perf-pinewood-20261204/player.log`) re-solved the tour camera every
2.4 seconds: mean 5.6 ms, p95 13.4 ms, max 73.3 ms. Single-stop performance runs now hold the
camera without repeatedly solving it. The later maximum is lower but the p95 is higher; these
two samples do not establish an overall speed improvement. This is one stationary scene,
not a 60-fps guarantee for traversal, combat, streaming, every region or a release build.

Reproduce with a local server listening on 5274 and a visible review player:

```powershell
Artifacts\Windows-review\StorybookFarm.exe -sampleTour Artifacts\perf-review -onlyStop 13-pinewood -perfProbe 20 -perfDiscard 5 -perfUncapped -screen-width 1920 -screen-height 1080 -screen-fullscreen 0
```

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

- Client frame samples now exist in the dated sections above. The server profile itself does not
  measure frame rate, draw calls, memory or mobile layout.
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
