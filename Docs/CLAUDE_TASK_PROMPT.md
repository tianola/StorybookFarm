# Ready-to-paste prompt for Claude (or any coding agent)

Copy the block below as the first message of a new session opened in this repository.
It assumes the agent has file and terminal access to `C:\DATA\Games\StorybookFarm`.

---

```
You are taking over the StorybookFarm repository at C:\DATA\Games\StorybookFarm.
It is a 4-player, server-authoritative co-op storybook life-sim: Unity 6 client in Client/,
ASP.NET Core .NET 8 server in Server/, shared wire DTOs in Shared/Runtime/Contracts.cs,
xUnit tests in Tests/, and an end-to-end HTTP harness in Tools/scenarios.ps1.
There is no git repository here; every change is a working-tree edit.

Before changing anything:
1. Read HANDOFF.md in full.
2. Read Docs/ARCHITECTURE.md, Docs/GAMEPLAY_SYSTEMS.md, Docs/HTTP_API.md,
   Docs/CODEBASE_MAP.md and Docs/OPEN_WORK.md.
3. Run the baseline yourself and record the numbers:
   dotnet build Server -v q --nologo
   cd Tests && dotnet test -v q --nologo && cd ..
   powershell.exe -NoProfile -ExecutionPolicy Bypass -File Tools/scenarios.ps1
   The expected baseline on 2026-11-28 is 0 warnings/0 errors, 289 tests passing, 9/9 scenarios.

Non-negotiable rules:
- The server is the only authority. The client sends commands and renders snapshots.
- Every successful action is persisted BEFORE it is published; a failed save changes nothing and
  returns 503. Use the existing `GameRules.Apply` / `FarmService.Act` transaction path.
- World state is immutable: rules operate on a `with`-copy. Never mutate published arrays or
  dictionaries in place.
- No wall-clock time, randomness, or dictionary-order tie-breaking inside rules or AI. `now` is
  passed in; enemy AI is ticked from `FarmService.BuildSnapshot` with a clamped dt.
- Wire changes are additive only (`Shared/Runtime/Contracts.cs`), because the Unity client cannot
  be rebuilt in this environment.
- Do not install software, do not use sudo, do not touch other projects, do not commit or push.
- No Unity Editor is guaranteed here: client `.cs` edits cannot be visually verified. Say so.

Working method:
- Pick ONE vertical slice from Docs/OPEN_WORK.md §1 or §2. The enemy search sweep (§1.A) is
  already done; the recommended next is the save backup policy (§2), or autonomous enemy damage
  (§1.B) if the human has chosen one of its three options. Read the code it touches first.
- For behaviour changes, write the test first and make sure it fails against the current code.
- Add a focused test in Tests/ (use TestWorld: fake clock, Walk, Act, Advance, Snapshot) and, if the
  behaviour is player-visible over HTTP, extend the matching scenario in Tools/scenarios.ps1.
- Run the narrowest check that covers the change, then the full gate before reporting.
- Do not refactor unrelated code, do not restyle, do not add dependencies.

Definition of done for each change:
1. dotnet build Server -> 0 warnings / 0 errors.
2. dotnet test -> all green, including the new failing-before test.
3. Full Tools/scenarios.ps1 -> 9/9 PASS (quote the artifact path and the relevant numbers).
4. Report: what changed and why, exact commands + results, what was NOT verified (Unity visuals,
   framerate, mobile, manual play), and what remains open.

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
