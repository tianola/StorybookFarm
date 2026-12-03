# Ready-to-paste prompt for Claude (or any coding agent)

Copy the block below as the first message of a new session opened in this repository.
It assumes the agent has file and terminal access to `C:\DATA\Games\StorybookFarm`.

---

```
You are taking over the active StorybookFarm game-completion goal at C:\DATA\Games\StorybookFarm.
It is a 4-player, server-authoritative co-op storybook life-sim: Unity 6 client in Client/,
ASP.NET Core .NET 8 server in Server/, shared runtime package in Shared/Runtime/ (wire DTOs plus
WorldRegionAnchors.cs), xUnit tests in Tests/, and an end-to-end HTTP harness in Tools/scenarios.ps1.
The user's scope is the whole game and whole map: improve the mechanics, movement/physics,
progression, content and presentation until the intended complete experience is built and verified.
This is a persistent active goal. Do not stop at another plan or narrow one passing slice; keep
working and record remaining work accurately in HANDOFF.md and Docs/OPEN_WORK.md.
The Git repository is on branch `main` and currently has uncommitted changes. Inspect `git status`
first and preserve all existing edits; do not reset, clean, commit or push unless asked.

Before changing anything:
1. Read HANDOFF.md in full.
2. Read Docs/ARCHITECTURE.md, Docs/GAMEPLAY_SYSTEMS.md, Docs/HTTP_API.md,
   Docs/CODEBASE_MAP.md and Docs/OPEN_WORK.md.
3. Check HANDOFF.md §2 and §3a for the latest evidence and exact next step, then revalidate it.
   At the last verified pass (2026-12-03, later session): server build 0 warnings/0 errors;
   348 xUnit tests passed; every harness scenario passes functionally, and `profile` was green on
   a quiet box (p99 14.51 ms) while its p99 budget tripped at 79% machine CPU; Unity EditMode
   passed 125/125, including the 128-seed × 9-region anchor sweep. What remains is the rendered
   side: no PlayMode smoke test and no visual playthrough of this pass.

Non-negotiable rules:
- The server is the only authority. The client sends commands and renders snapshots.
- Every successful action is persisted BEFORE it is published; a failed save changes nothing and
  returns 503. Use the existing `GameRules.Apply` / `FarmService.Act` transaction path.
- World state is immutable: rules operate on a `with`-copy. Never mutate published arrays or
  dictionaries in place.
- No wall-clock time, randomness, or dictionary-order tie-breaking inside rules or AI. `now` is
  passed in; enemy AI is ticked from `FarmService.BuildSnapshot` with a clamped dt.
- Wire changes are additive only (`Shared/Runtime/Contracts.cs`). Shared package code must compile
  under Unity's C# 9 language version; Unity 6 `6000.6.7f1` is available here for batch tests.
- Do not install software, do not use sudo, do not touch other projects, do not commit or push.
- EditMode proves compilation and automated behavior, not rendered quality, PlayMode feel, FPS or
  mobile readiness. State the exact evidence and limits.

Working method:
- Continue the current map/content alignment issue in HANDOFF.md §3a before choosing another slice.
  The shared nominal anchor catalog is in `Shared/Runtime/WorldRegionAnchors.cs`; Unity
  `WorldGen.Site` resolves centers around it, while server nodes/NPCs/enemies remain static. The
  strict multi-seed test currently fails for Marsh at seed 0 (88.39 m drift). Fix the underlying
  data relationship; do not relax/delete the test. Then keep advancing the full-map/mechanics goal
  from Docs/OPEN_WORK.md and Docs/FULL_GAME_PLAN.md.
- For behaviour changes, write the test first and make sure it fails against the current code.
- Add a focused test in Tests/ (use TestWorld: fake clock, Walk, Act, Advance, Snapshot) and, if the
  behaviour is player-visible over HTTP, extend the matching scenario in Tools/scenarios.ps1.
- Run the narrowest check that covers the change, then the full gate before reporting.
- Do not refactor unrelated code, do not restyle, do not add dependencies.

Definition of done for each change:
1. dotnet build Server -> 0 warnings / 0 errors.
2. dotnet test -> all green, including the new failing-before test.
3. Run the relevant real HTTP scenarios; run the full harness, soak and profile when appropriate.
   The last full harness was not rerun in this pass; do not report 9/9 without fresh artifacts.
4. Report: what changed and why, exact commands + results, what was NOT verified (Unity visuals,
    framerate, mobile, manual play), and what remains open. Keep the master handoff current so
    another AI can resume without repeating exploration.

Start by summarising the baseline and the one slice you intend to do. Then do it.
```

---

## Notes for the human

- If the agent starts from a different machine, replace the absolute path and remember that the
  launcher expects absolute paths (`Start-StorybookFarm.ps1 -Root <path>`).
- Ask it to paste the artifact path for scenarios, not just "all tests pass" — the JSON contains
  every individual check.
- If it proposes autonomous enemy damage, point it at `Docs/OPEN_WORK.md §1.B`: the three options
  and their trade-offs are already written down, and option 1 alone is not acceptable.
