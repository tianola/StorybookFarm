# State — 2026-12-05 (evening)

- Start at `HANDOFF.md` (short, current); open work in order is `Docs/OPEN_WORK.md` §0.
- Committed today (023be7c..1bc43ab): seasonal market, grade + action motion, main menu + save/load, save v8 migrations + boot backups, six-arc chain + two ruin levels, farm upgrades + `U` screen, hearth/cottage tier/hillside cabin, beasts + bosses + telegraphs, expedition pay, economy tuning, collapse-on-refusal fix, soak harness, Pinewood perf findings.
- Verified: 479/479 xUnit (re-run 2026-12-05). Unity EditMode 141/141 on 2026-12-04, before the menu/property/home-offer tests. Scenario harness 9/10 (profile p99 tail).
- Open: 4-hour soak result (run-20261205-164525, due ~20:45 Athens); Unity editor checks for menu, combat, property screen; cabin art; played-week balance; GPU rerun with Blender closed.
- Working tree holds another agent's uncommitted camera/HUD/combat-review client code (`CameraObstacles.cs`, `CombatReview.cs`, edits to FarmUi/FarmGame/etc.). Do not discard it.
- Local git `main`, no remote. Stage only your own paths.

# State — 2026-11-28

- Overhaul in progress (owner asked for a professional-quality game, fundamental changes allowed).
- Project is under local git now (`main`, no remote). Commit every change; art/HUD work happens in a parallel thread.
- Real-time core landed: `WorldTicker` steps the world at 20 Hz; beasts bite on their own; `/api/stream` WebSocket pushes snapshots (client does not use it yet). Client enemy views now actually move.
- Verified: 299/299 server tests; scenarios each pass (hunt and profile are timing-sensitive and failed once each under machine load, passed alone); client type-checks against Unity assemblies.
- Next: smarter AI (flee/threat hierarchy, NPC needs), first-30-minutes loop, client stream + interpolation.

# State — 2026-11-15

- Active: life-sandbox debug/polish. Source of truth: `Docs/FULL_GAME_PLAN.md`, `Docs/DEBUG_AND_POLISH_PLAN.md`.
- Stack: Unity 6 URP client; ASP.NET Core 8 authoritative loopback server; schema v5; shared world bounds ±160.
- Reliability fixes: Unicode validation, monotonic limiter, transient retries, persist-before-publish rollback, gathering/cooldown fixes.
- Action feel: authoritative result feedback/state deltas, crop pulse/farmer bump/audio; contextual market `Y` / shop `T`.
- Farm: server-validated adjacent build mode (`B`, `E`/touch), scaling cost, 256 cap, dynamic snapshots/visuals; schema v3/v4 migration.
- World milestone: each valley persists a random seed; legacy saves use compatibility seed; snapshots hand seed to clients; client rebuilds terrain/map from same seed; region ring widened for ±160 exploration.
- Unity project registered and favorited in Unity Hub: `C:\DATA\Games\StorybookFarm\Client` (Unity 6000.6.7f1).
- Verified: .NET 187/187; Unity EditMode 94/94; Windows review build 181,882,675 bytes; isolated client joined; v5 seed persisted; no player runtime exception/error/crash markers.
- Open: visual gameplay QA, home loop, larger streamed content density, town/jobs/property/vehicles/NPC/task loops, full art/UI redesign, save recovery, soak and profiling.
- Preserve `Artifacts/Windows`; loopback only; no git repo.