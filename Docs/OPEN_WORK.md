# Open Work, Risks and Guardrails

What is genuinely unfinished, why it is unfinished, and what must not break while fixing it.
Ordered by value per unit of risk. Verification for every item is described in
`DEVELOPMENT_WORKFLOW.md`.

---

## 1. Highest-value next steps

### A. Enemy search sweep â€” DONE (2026-11-28)
A beast that loses the trail now walks a compass rose around the last-known point (`SearchRadius =
3.2 m`, one leg per second, `SearchSpeed = 1.7 m/s`) for `SearchMs = 3 s` before returning. It also
finishes an approach when memory expires within `ForgetGraceRadius = 2.4 m` of the trail.
**Proven by:** `Tests/EnemyAiTests.A_wolf_that_loses_the_trail_quarters_the_ground_instead_of_freezing`
(failed before the change with "the beast stood still while searching: swept 0.00 m") and
`scenario hunt` (search observed over the wire: 24 samples, 1.13 m of movement, bounded drift).
**Known boundary:** a hunt cut short by the 22 m leash goes straight home â€” it never reached the
trail, so there is nothing to quarter. If that feels wrong in play, the next step is to let a
leashed hunt search around the point where the tether stopped it (keep it inside the leash).

### B. Autonomous enemy damage â€” DONE (2026-11-28), option 3 variant
Implemented as a server-owned tick (`WorldTicker`, 20 Hz) that saves only on ticks that land a
bite, so persist-before-publish is unchanged and no periodic checkpoint was needed. Bites need the
prey visible, outdoors, outside the village safe ring and within `StopRadius + BiteReach`; cadence
`BiteCooldownMs` 1.6 s (bosses 1.2 s) after a wind-up of the same length. Health 0 knocks the player
out: respawn at home with 60 health, and every beast hunting them gives up. Snapshots carry the
additive `hurtAtUnixMs`/`hurtBy`/`hurtAmount`/`downedAtUnixMs`. Proven by `Tests/WorldTickTests.cs`.
The original analysis is kept below for context.

#### Original analysis
**Current:** only `attack` damages a player (retaliation). A chasing beast is a threat that never
bites.
**Constraint:** damage on a poll would mean persisting from a GET path; batching it in session
state would let a fleeing player carry unapplied damage (and `move` never persists).
**Options:**
1. Bite during `Move`/`Act` only, persist health with that transaction; document that standing
   still is safe. (Cheap, wrong feel.)
2. Give `EnemySimulation.Step` a bounded "pending bites" queue applied by `FarmService` inside the
   next transaction, plus a periodic save. (Correct feel, more moving parts, needs a soak test.)
3. Add a server-owned tick loop that persists at most once per N seconds. (Largest change; breaks
   the "no background timers" property.)
**Do not** implement option 1 silently and call the feature done.

### C. Fleeing wildlife / threat hierarchy (medium)
Boars and non-predators could flee when wounded instead of chasing forever; wolves could prefer the
weakest or nearest target once a pack is engaged. This is `EnemyBrain`-local work, but it changes
the meaning of `attack` retaliation and needs new tests (a wounded boar must break off, not teleport
home). Keep the `state` vocabulary backwards-compatible (add `fleeing` only as an additive value
that old clients can treat as a non-idle state).

### D. Enemy visibility in the UI (client, unverified here)
**Partly done 2026-11-28:** enemy views used to stay frozen at their posts (`EnemyView.Tick` reset
them to `home` every frame). They now ease toward the snapshot position, face their heading and
bound faster while chasing; bites show a message and play `Sfx.Hit`. Type-checked against the Unity
assemblies, not yet seen in a running player. Alert icon and hunting line are still open.

`EnemySnapshot.state`/`target` are already on the wire and unused by the client. A health bar,
"!" alert indicator, and a hunting line would make the AI legible. Requires Unity; cannot be
verified in this checkout.

### E. Newcomer guide â€” DONE (2026-11-29)
`Server/Guide.cs`: nine goals (sow, tend, forage, make, reap, sell, meet Mira, finish a favour,
grow the farm). Each is met by the action that names it, in any order, pays 10 XP, and is saved
with that action on `ProfileData.Guide`. A profile saved before the guide with XP or quests skips
it. Snapshots carry `guideStep/guideText/guideIndex/guideCount/hasGuideTarget/guideX/guideZ`; the
client shows the goal under the clock and a gold waypoint at the target. Proven by
`Tests/GuideTests.cs` and `FarmFocusTests.GoalLine...`. **Not yet seen in a running player**, and
the goal order has not been play-tested for pacing.

### F. The snapshot carries the catalogue every poll (open, measured)
A four-player snapshot is **24.8 KB**, and 15.6 KB of that never changes between polls: villager
dialogue and posts (5.9 KB), room and fixture geometry (5.7 KB), and the names, labels and
positions of 44 gather nodes and 21 animals (4 KB). At the stream's 10 Hz that is a quarter of a
megabyte a second per client for data the client already has.

**Done 2026-11-29 (`678927a`).** A join may now carry `wantsCatalog`; the reply then holds a
`WorldCatalog` with the nodes, animals, villager prose and room geometry, and every snapshot after
it is state only: countdowns, positions, postures and `interiorStates` for the doors. The client
fills the catalogue back in inside `SnapshotStore.Apply`, so no view had to change, and a client
that does not ask keeps getting complete snapshots. Measured: a four-player poll fell from 25.1 KB
to 14.4 KB, and the first attempt's problem is gone because the omission is an explicit protocol
choice rather than a nullable field a test could trip over.

What is left in those 14.4 KB is per-player state and quest lines, which change with the day. The
`SnapshotBudgetTests` ceiling still measures a complete snapshot, so it stays at 30 KB.

## 2. Hardening backlog

| Item | Evidence it is missing | Suggested proof |
| --- | --- | --- |
| ~~Save backup/recovery policy~~ **DONE 2026-11-28** | every save now rotates one `<save>.bak`; `Load` recovers from it when the committed file is corrupt and throws only when no usable backup exists | `PersistenceTests`: backup generation, corrupt-save recovery, boot after recovery, backup not overwritten by the corrupt file |
| ~~Four-session soak~~ **DONE 2026-11-28** | `scenario soak` joins four clients, moves/polls/commands for `-SoakSeconds` (default 40 s) and asserts: no non-429 failures, four live sessions, save < 64 KiB and no growth with uptime, one `.bak`, zero 5xx, save path exercised, snapshot max < 200 KB, measured p95, uptime â‰¥ window. `-SoakIdlePrune` adds the 128 s phase that proves the 120 s idle prune on somebody else's request and the freed slot accepting a new player. | `scenario soak` (14 checks; 19 with `-SoakIdlePrune`) |
| PlayMode smoke test | none; connection/HUD/pause/shutdown only verified by hand | Unity PlayMode test or a scripted player launch with log assertions |
| Client reconnect edge cases | `DEBUG_AND_POLISH_PLAN.md` P0 item still open | tests/scenario for 429 during reconnect, stale snapshot, pending command retry |
| ~~Performance profile~~ **DONE 2026-11-28** | `scenario profile` runs four clients for `-ProfileSeconds` (default 30 s), samples `/diagnostics` every 2 s and enforces budgets (request p95 < 25 ms, worst p99 < 75 ms, snapshot p95 < 8 ms / < 200 KB, save p95 < 80 ms). `/diagnostics` now reports p50/p95/p99 for snapshot and save as well as requests. Baseline recorded in `Docs/PERFORMANCE.md`; artifact `run-20261128-183534/profile/profile.json`. | `scenario profile` |
| Save cost dominates the request tail | baseline save p50 **9.5 ms** for an 8 KB file, and request p95 (9.0 ms) is a save, not a poll; snapshot assembly is 0.09 ms | rotate the backup with one `File.Replace(temp, save, backup)` instead of copy + replace, then re-profile against `Docs/PERFORMANCE.md`; `PersistenceTests` already pin the semantics |
| Mobile layout | HUD adapts but is untested at 4:3/phone/notch sizes | Editor device previews, screenshots |
| Content hot reload | packs load once at startup by design | decide whether to keep it (recommended) or implement atomic reload + rejoin refusal |

## 3. Documentation debt

- `Docs/DEBUG_AND_POLISH_PLAN.md` quotes 175/186 server tests; the real number is **289**. Treat
  its numbers as historical and its checklists as current intent.
- `Docs/FULL_GAME_PLAN.md` and the two GDDs describe ambition, not implementation. Do not plan work
  from them without checking `GAMEPLAY_SYSTEMS.md` first.
- `HANDOVER_2026-10-23.md` is a stale snapshot; keep it for history, not as truth.
- There is no `README.md` at the root; `HANDOFF.md` serves that purpose.
- No license file and no contribution guide exist.

## 4. Known bugs / sharp edges (not yet fixed)

| Area | Symptom | Notes |
| --- | --- | --- |
| `CrimeService.cs` | uses `DateTime.UtcNow` and its own in-memory wanted map, while gameplay law uses `ProfileRules.WantedStars` | **confirmed unused**: a repo-wide grep finds only the class definition, no call sites. Safe to delete (with its tests, if any) rather than wire up. |
| `VehicleService.cs` | legacy in-memory vehicle spawner disconnected from the profile/session model | **confirmed unused** for the same reason; the shipped vehicle model is `ProfileData.Vehicle` + `PlayerSession` state. Safe to delete. |
| `FarmService.GrantProbeVehicle` | dev-only grant keyed on a name prefix (`Probe `) | documented feature, but any player could name themselves `Probe X` on a server launched with the flag; only safe because it is a dev flag |
| ~~Static view cache~~ **fixed 2026-11-29** | key is `contentHash|day|hour|night` | while any villager walks between posts the bucket is a quarter game-minute (`Rhythm.AnyoneWalking`) |
| Enemy `dt` on first tick | `lastStepUnixMs == 0` makes the first tick `dt = 0` | intentional (no teleport on boot), but a test that expects movement from the very first poll will fail |
| `searching` | a hunt cut short by the leash returns without quartering the ground | see Â§1.A |

## 5. Do not regress (the guardrail list)

These behaviours have cost real debugging time. Any change that touches their area must keep the
corresponding test/scenario green:

1. **Leash vs. returning** â€” the leash check must never apply to the `returning` phase, or a beast
   that chased past 22 m is stranded forever. (`EnemyAiTests`, `scenario hunt`)
2. **Persist-before-publish** â€” session side effects are restored on any failed save, and the
   command is retryable (`PersistenceTests`, `RobustnessTests`).
3. **Idempotent commands** â€” the same `commandId` must not act twice or regrant loot.
4. **Interior coordinate space** â€” combat/robbery/PvP are refused indoors; interior positions must
   never be compared to outdoor ones.
5. **Viewer-scoped containers** â€” never send another player's trunk or another room's chests.
6. **Content hash guard** â€” a divergent client is refused at join, never silently mixed.
7. **Atomic save** â€” never write the save in place; the temp+replace path and lock file are the
   crash guarantee.
8. **Determinism** â€” no wall clock, no randomness, no dictionary-order ties in rules or AI.
9. **Additive contracts** â€” old Unity clients must keep working; unknown fields are ignored.
10. **Rate limiting** â€” 429 must remain a "slow down" signal, not a disconnect, and must not be
    removed to "fix" a test.

## 6. Suggested first week for a new agent

1. Read `HANDOFF.md`, `ARCHITECTURE.md`, then `Enemies.cs` + `EnemyAiTests.cs` (small, self-contained,
   high signal).
2. Run the three verification levels once, unmodified, and record the numbers.
3. Do Â§1.A (search sweep) as the first change: it is the smallest complete vertical slice and it
   exercises code, tests and the scenario harness together.
4. Then pick exactly one of Â§2. Save backup/recovery, the four-session soak and the performance
   profile are done. The next cheapest real win is the save-cost row: the profile shows 9.5 ms per
   save for an 8 KB file (`Docs/PERFORMANCE.md`), and rotating the backup with a single
   `File.Replace` should remove one durable write per save.
5. Delete or wire the dead `CrimeService`/`VehicleService` surfaces â€” but only after a grep proves
   they have no callers.
6. Rebuild the Unity player on a licensed machine and run the manual QA list in
   `DEBUG_AND_POLISH_PLAN.md`; that is the only way the client rows in this doc can move.
