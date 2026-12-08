# Play-test checklist — the visual loop for StorybookFarm

The repo already has the **automated** loops, and this pack does not replace
them: the xUnit suite (`Tests/`, 480 passed on 2026-12-05), the end-to-end
HTTP harness (`Tools/scenarios.ps1`, 10 scenarios, 9/10), the soak harness
(4-hour soak passed), and Unity EditMode (172/172). What those loops cannot
tell you is what the game **looks and feels like** in a player's hands.

This checklist is that missing visual loop: **build, play, record, review
the footage, fix the biggest issue, repeat.** It is a manual loop.
It is inspired by the Patch play-test loop from the Instagram review
(@yetilearnsai, 2026-11-10 — build, auto-play-test, record, agent reviews
footage, fix bugs), but Patch itself is **not** added as a dependency:
its licence and free status are **UNVERIFIED**, it is Windows-only by the
reel's own claim, and a passed test means it runs, not that it is fun.
If Patch is ever verified free and suitable, the loop below is exactly
what it would automate — until then, a person runs it.

## The loop, one session at a time

1. **Build** the Windows review player from current source
   (method `StorybookFarm.EditorBuild.StorybookBuild.BuildWindowsReview`,
   editor closed; `Artifacts/Windows-review`). Or launch the double-click
   player (`Play/Play-StorybookFarm.cmd`) for a quick session.
2. **Play one session with one goal** — e.g. "finish the first arc's opening
   quest", "play a full in-game day", "run the Highlands route". Write the
   goal down before starting.
3. **Record the session** (video + the session's `LocalData/` save).
   Any free local recorder works; verify its licence before use. Keep the
   recording next to the save, not in the repo (`Artifacts/` is gitignored
   and huge — do not scan it to understand the code, and do not commit
   recordings).
4. **Review the footage** — a person, or an agent given the footage, watches
   it once and writes down the issues in order of how much they hurt the
   session. Note the timestamp of each.
5. **Fix only the biggest issue.** One fix per loop. A loop that fixes five
   things at once cannot tell you which fix helped.
6. **Repeat, max 3 rounds per session.** Then stop, write the notes up,
   and pick the next session goal.

## What to check in the footage (per session)

Tick what you actually watched, not what you assume.

### Look — from `Docs/ART_DIRECTION.md` "Review gate"
- [ ] Windows player reviewed at **16:9, 4:3, and phone-landscape**.
- [ ] Captured: homestead, village, forest, coast, night scene, journal,
      map, and one interaction panel.
- [ ] Reject a pass that only looks good in a single cinematic camera or
      that hides important play feedback.
- [ ] Painted-valley look holds: brush texture, warm natural colour, no
      toy-plastic smoothness, no clipped neon greens, no crushed trunks.

### HUD — from `Docs/ART_DIRECTION.md` "HUD layout"
- [ ] Every plate answers one question; a plate with nothing to say is not
      drawn.
- [ ] Top-left: health first and widest, then Hunger, Thirst, Rest, Clean;
      a need under 25 turns clay-red and bold.
- [ ] Top-centre: place, three wallet chips (coins, seeds, produce), goal
      line, build-mode banner.
- [ ] Top-right: clock with season rule, connection dot, Menu and Sound,
      then Map / Journal / Build / Property with their keys.
- [ ] Bottom-centre: status log, action bar, hearts; needs as icon + bar.
- [ ] Every modal has one owner, a visible close path, keyboard/touch
      controls; every menu focuses the first available control and cycles
      within the active panel.

### Motion — HUD motion lint (from `video-system-storybookfarm.json`)
- [ ] No UI element appears without a transition from the element that
      triggered it (motion carries, don't cut).
- [ ] No orphan labels or counters: every number says what it is.
- [ ] Menus start at the button; cards grow from their origin and shrink back.
- [ ] Primary touch controls at least 44×44 design units.
- [ ] Text contrast holds at small landscape resolutions and inside safe areas.

### Feel — the 12 animation principles, adapted
- [ ] Character/card motion: squash and stretch, anticipation, slow in/out,
      arcs, follow-through, secondary action — where the game actually moves.
- [ ] Feedback is immediate and readable: a hit lands, a pickup confirms,
      a refused action says why.
- [ ] Nothing the player needs is hidden behind a cut or a pop-in.

### Performance — from `Docs/PERFORMANCE.md`
- [ ] Pinewood 1080p: 60 fps cap holds (p95 16.7–17.7 ms) with nothing else
      on the GPU. Close Blender and other GPU users before measuring —
      Blender on the GPU produced the earlier Pinewood p95 miss.
- [ ] No frame hitch that lines up with a save, a snapshot, or a scene load.

### Fun — the one check no test can do
- [ ] Write one sentence: what was fun in this session, and what was not.
- [ ] A passed test means it runs, not that it is fun. If nothing was fun,
      that is the biggest issue — fix that first.

## Session notes template

```
Session: <date> — <goal>
Build: <commit / Artifacts/Windows-review>
Layout checked: 16:9 [ ]  4:3 [ ]  phone-landscape [ ]
Scenes captured: homestead [ ] village [ ] forest [ ] coast [ ]
                  night [ ] journal [ ] map [ ] interaction panel [ ]
Biggest issue: <one line, with footage timestamp>
Fixed: <what changed, commit>
Fun in one sentence: <...>
Not fun in one sentence: <...>
Next session goal: <...>
```

## What this loop does not do

- It does not replace `dotnet test`, `Tools/scenarios.ps1`, the soak
  harness, or Unity EditMode. Run those first; this loop is the visual
  complement.
- It does not change server rules, the wire protocol, or the save format.
  A visual issue is fixed in `Client/`; a rule issue goes through
  `Docs/DEVELOPMENT_WORKFLOW.md` (failing test first).
- It does not add Patch, or any tool, as a dependency. Verify a tool's
  licence and free status before adding it.
- It does not add monitoring or tracking. Recordings stay local, next to
  the save; nothing is uploaded, nothing phones home.
