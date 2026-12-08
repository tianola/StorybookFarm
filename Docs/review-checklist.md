# Review checklist — complete before any push of the StorybookFarm starter pack

Tick each box with evidence (a file, a command output, a licence page),
not from memory. If a box cannot be ticked, the pack does not go in yet.

## Free and open — verify, do not assume

- [ ] Every named tool, font and sound in the pack has its licence verified:
  - [ ] Inter — OFL (house face, same as Storyloom).
  - [ ] Fraunces (proposed display face) — OFL verified on its licence
        page before use. If it does not fit or the licence is unclear,
        fall back to Inter Display Bold.
  - [ ] uisfx sounds — licence checked **per sound** before use.
  - [ ] Bencho — only the 24 free sounds, not the paid catalogue.
  - [ ] TypeUI — only the 2 free prompts per category.
  - [ ] Klad — **NOT open source.** It is source-available under PolyForm
        Internal Use 1.0.0 (revenue cap €500k). Do not present it as open
        source, and do not add it to the repo without checking that licence.
  - [ ] Cinecode — licence checked in its repo (`sarpstar/cinecode`)
        before any use. Free claim is from a reel, not from the repo.
  - [ ] Patch — licence and free status **UNVERIFIED**. The play-test loop
        in this pack is manual for exactly this reason. Do not add Patch
        until verified.
  - [ ] motionmaxxing — Apache-2.0 claimed by its reels; star/rule counts
        UNVERIFIED. Only the lint idea is used, not its code.
- [ ] No paid tool, model, template or font anywhere in the pack.
      Keyframes itself is paid — only its technique (a named system) is used.

## QC stays strict

- [ ] Novelty and stakes remain **warnings only** — they never fail a gate,
      never block a build, never block a release.
- [ ] No gate was loosened to make the pack fit. The "loosen hard rules"
      tip from the Fable 5.2 reel is rejected by name.
- [ ] `Docs/DEVELOPMENT_WORKFLOW.md` still stands: failing test first for
      behaviour changes, additive wire changes only, honest verification.

## No secrets, no monitoring

- [ ] No keys, tokens, passwords or secrets in any pack file.
- [ ] No monitoring or tracking added: no telemetry, no new watchers, no
      upload of recordings or saves. Recordings stay local, next to the save.

## Fits the actual repo

- [ ] `HANDOFF.md` read first (it is the repo's own "start here").
- [ ] `git status` run in the local checkout before touching anything —
      the working tree can hold another agent's uncommitted work (camera /
      combat review files, uncommitted on 2026-12-05). Do not discard it,
      do not mix the pack into it.
- [ ] Proposed OKLCH palette values in `video-system-storybookfarm.json`
      verified against `Client/Assets/Scripts/FarmShapes.cs` and
      `Client/Assets/Scripts/World/BiomeCatalog.cs`. `Docs/ART_DIRECTION.md`
      is the authority; proposed values are not repo facts until checked.
- [ ] Files land in `Docs/` on a **new branch** (e.g.
      `starter-pack-review`), never committed to `main` directly.
- [ ] Nothing in the pack touches `Server/` rules, `Shared/Runtime/Contracts.cs`
      (additive only), the save format, or the economy. The video system
      covers trailers, dev-logs, cutscenes and title cards only.
- [ ] Push route confirmed: `HANDOFF.md` says the checkout is "local git
      only (`main`, no remote)", while GitHub hosts `tianola/StorybookFarm`.
      Confirm which remote/branch the local checkout uses before pushing.

## Tried before adopting

- [ ] Script warnings run by hand over **one quest chain** (one page of
      notes, no code).
- [ ] **One play-test session** run with the checklist (build, play,
      record, review footage, fix the biggest issue).
- [ ] A `CREDITS.md` started for any third-party asset actually used.

## Decision

- [ ] User reviewed the pack and approved the push — or asked for changes.
      Nothing is pushed on the basis of this checklist alone.
