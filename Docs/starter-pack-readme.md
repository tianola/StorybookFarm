# StorybookFarm starter pack — review pack (NOT pushed)

Prepared 2026-12-08 from the Instagram-review techniques mapping
(`~/workspace/other-projects-techniques.md`, StorybookFarm section) and the
Storyloom techniques applied on 2026-12-08. Destination chosen by the user:
the StorybookFarm repo on GitHub (`tianola/StorybookFarm`). **Nothing in
this folder has been pushed, merged, or put in the repo.** Read it first,
then decide.

## What each file is

| File | What it is | Where it would go |
| --- | --- | --- |
| `video-system-storybookfarm.json` | A named video system for StorybookFarm: look, fonts, colours (OKLCH), timing, easing, motion per element, per-scene overrides, HUD motion-lint rules, free SFX sources. Adapted from Storyloom's `workflow/video_system.json`. | `Docs/` (as a reference doc) — it is a design token file, not code that runs. |
| `script-warnings.md` | Novelty + stakes warnings for quest/dialogue/arc writing, adapted from Storyloom's `tools/qc_script.py`. Warnings only, never a gate. | `Docs/` |
| `play-test-checklist.md` | The visual play-test loop: build, play, record, review footage, fix the biggest issue, repeat (max 3 rounds). Manual loop; Patch is **not** added. | `Docs/` |
| `review-checklist.md` | Checks to complete **before any push**. Read it before deciding anything. | `Docs/` (or keep here until approved) |

## How to drop it into the repo (after approval)

1. Read `HANDOFF.md` first, then run `git status` — the working tree can
   hold another agent's uncommitted work (camera/combat review files were
   uncommitted on 2026-12-05). Do not discard it.
2. Copy the four files into `Docs/` on a new branch (e.g.
   `starter-pack-review`). Do not commit them to `main` directly.
3. Verify the proposed OKLCH palette values in
   `video-system-storybookfarm.json` against
   `Client/Assets/Scripts/FarmShapes.cs` and
   `Client/Assets/Scripts/World/BiomeCatalog.cs` — they are labelled
   PROPOSED, not repo facts. `Docs/ART_DIRECTION.md` is the authority.
4. Run the script warnings over **one quest chain** by hand (one page of
   notes, no code) before adopting them anywhere else.
5. Run **one play-test session** with the checklist before adopting the loop.

## What it does NOT do

- **No code that runs.** Nothing here touches `Server/`, `Client/`,
  `Shared/Runtime/Contracts.cs`, the save format, or any rule. The video
  system covers trailers, dev-logs, cutscenes and title cards only — the
  gameplay camera belongs to the player.
- **No monitoring or tracking.** Nothing phones home, logs play, or watches
  the player. The user tracks StorybookFarm in his own way.
- **No loosened gates.** Novelty/stakes are warnings, never errors. The
  "loosen hard rules" tip from the Fable 5.2 reel is rejected. The repo's
  own contract (`Docs/DEVELOPMENT_WORKFLOW.md`: failing test first,
  additive wire changes, honest verification) stays in force.
- **No paid tools.** Keyframes itself is paid — only its technique (a named
  system) is used. Fonts are OFL. SFX are free tiers only, licence per
  sound, with a `CREDITS.md`.
- **No push or merge.** This folder is a review copy in the VM only.

## What the repo actually is (checked 2026-12-08)

`tianola/StorybookFarm`, public, read at commit `aa3bed59`. Four-player,
server-authoritative co-op storybook life-sim: ASP.NET Core (.NET 8) server
owns every rule; Unity 6 client (`6000.6.7f1`, URP) owns the pixels and
never decides an outcome; shared wire protocol in `Shared/Runtime/`;
xUnit suite (480 passed on 2026-12-05); end-to-end HTTP harness
(`Tools/scenarios.ps1`, 9/10); `Docs/` with architecture, API, performance
budgets and open work. Root folders: `Server/`, `Client/`, `Shared/`,
`Tests/`, `Tools/`, `Docs/`, `Art/`, `Mods/`, `Play/`, `.github/`,
`.memory/`. Files of note: `HANDOFF.md` (read first), `Start-StorybookFarm.ps1`,
`Play-StorybookFarm.cmd`, `Play-Fresh.cmd/.ps1`.

Two things to know before any push:

- `HANDOFF.md` says the checkout is "local git only (`main`, no remote)".
  GitHub nevertheless hosts `tianola/StorybookFarm` — so before pushing,
  confirm which remote/branch the local checkout actually uses. Do not
  assume.
- The working tree held uncommitted camera/combat-review work on 2026-12-05
  (`CameraObstacles.cs`, `CombatReview.cs`, `FarmPlaytest.cs` and others in
  `Client/Assets/Scripts/`). Whoever owns it should commit it with its
  tests; do not discard it, and do not mix the starter pack into it.

## Sources

- StorybookFarm mapping: `~/workspace/other-projects-techniques.md`
  (section 1), compiled from the Instagram saved review
  (`~/workspace/your_files/instagram-production-techniques.txt`).
- Storyloom video system: `~/workspace/storyloom/workflow/video_system.json`.
- Storyloom novelty/stakes warnings:
  `~/workspace/storyloom/tools/qc_script.py` (lines ~235–440).
- Repo facts: `README.md`, `HANDOFF.md`, `Docs/ART_DIRECTION.md` and the
  root listing, read from GitHub on 2026-12-08. No repo was edited.
