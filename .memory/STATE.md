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