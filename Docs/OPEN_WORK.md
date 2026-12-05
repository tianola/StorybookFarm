# Open Work, Risks and Guardrails

What is genuinely unfinished, why it is unfinished, and what must not break while fixing it.
Ordered by value per unit of risk. Verification for every item is described in
`DEVELOPMENT_WORKFLOW.md`.

---

## 1. Highest-value next steps

### Completed slice — soil and produce quality (2026-12-03)
Soil quality now drains on harvest, recovers while a bed lies fallow, and can be restored by composting one crate. The market pays a quality bonus carried by each crate. Save v7 migrates older beds and stored produce to starting quality. Focused server tests pass; the `farm` scenario now covers soil drain, compost and quality-adjusted sale. Unity visual behavior is still unverified in a running player.

### Completed slice — map and content alignment (2026-12-03, later session)
`WorldGen.Site` no longer moves a region's centre to resolve a collision; the centre stays within
±2 m of the shared nominal anchor and a tight neighbour gives up radius instead. The radius floor
still holds: every region keeps at least 18 m, otherwise generation refuses. The Unity seed
sweep over 128 seeds and all nine regions now passes, so scenery and the server's resources,
enemies and NPC posts occupy the same part of the valley. Evidence: `Artifacts/unity-world-results.xml`.
Visual playthrough, travel time, gather density, NPC access and physics remain unverified.

### Completed slice — regional quest givers for the remaining regions (2026-12-03, later session)
Coast, Meadow, Highlands and Grotto had scenery but no one to speak for it. Each now has a local
giver standing in its own region, metres from the node its task names:
Sela the Tidewatcher (Coast, node 16), Willa the Shepherdess (Meadow, node 26),
Corin the Highlander (Highlands, node 19) and Isolde the Delver (Grotto, node 13).
Objectives are `gatherNode`-bound, so the same item from anywhere else never counts; the Coast and
Grotto tasks are gated by the rod and pickaxe the far regions already require. Rewards introduce
wool to the crafting loop and hand out the Highlands pickaxe that opens the grotto crystals.
Coverage: `QuestTests.Far_region_expedition_requires_its_marked_node_and_pays_on_return`
(all six regional rows), server and Unity content-anchor tests. Rewards and counts are a first
pass — the plan's rule still stands: tune prices only after a played week.

### Recent slice — soil and produce quality (implemented 2026-12-03)
Soil richness drains on harvest, recovers during fallow time and can be restored by composting one crate. Produce quality is carried per crate and changes market sale value. Save v7 migrates old beds and stored produce. `Tests/SoilTests.cs` and `scenario farm` cover the rules; Unity presentation still needs playtesting.

### A. Enemy search sweep â€” DONE (2026-11-28)
A beast that loses the trail now walks a compass rose around the last-known point (`SearchRadius =
3.2 m`, one leg per second, `SearchSpeed = 1.7 m/s`) for `SearchMs = 3 s` before returning. It also
finishes an approach when memory expires within `ForgetGraceRadius = 2.4 m` of the trail.
**Proven by:** `Tests/EnemyAiTests.A_wolf_that_loses_the_trail_quarters_the_ground_instead_of_freezing`
(failed before the change with "the beast stood still while searching: swept 0.00 m") and
`scenario hunt` (search observed over the wire: 24 samples, 1.13 m of movement, bounded drift).
**Tether sweep (2026-12-03, `df6a976`):** a hunt the 22 m leash cuts short now quarters the ground
where the tether stopped it â€” each swept leg is clamped inside the leash â€” and then walks home,
ignoring that prey until it is back on its own ground.
`EnemyAiTests.A_hunt_the_tether_stops_sweeps_the_ground_and_then_leaves_the_prey_alone` pins the
sweep, the leash bound and the return, so a "search" that freezes, escapes the tether or re-engages
the prey fails loudly.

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
**Implemented in this checkout; server-tested, client presentation open.** Wounded boars, wolves,
and bandits break off at species-specific health thresholds, flee for a bounded time, and do not
bite while running. Wolves may switch to a clearly weaker visible player; golems and bosses hold
their ground. `Tests/EnemyCourageTests.cs` covers the behavior, and `fleeing` is an additive snapshot
state. Verify animation and threat readability in a Unity playthrough before tuning speeds.

### D. Enemy visibility in the UI (client, unverified here)
**Partly implemented; visual verification remains open.** Enemy views ease toward the snapshot
position, face their heading, show health, and bound faster while chasing; bites show a message and
play `Sfx.Hit`. The current client pass adds a gold pursuit mark and a blue retreat mark from the
authoritative `state`. Still open: test the marks in a running player, check occlusion/readability
at normal camera distance, and add a hunting line only if playtesting shows the mark is insufficient.

`EnemySnapshot.state` drives the pursuit/retreat marker; `target` remains unused. A hunting line
is optional and should only be added if playtesting shows the marker is not legible. Requires a
Unity playthrough for visual verification.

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

### G. Combat brush-up: beasts, bosses, telegraphs ΓÇö DONE on the server (2026-12-05, `5ca1991`, catalogue `34b8825`)
**What exists.** `Server/Combat.cs` holds every attack as data: bite (follows its prey), charge
(a lane `Length` long and 2 x `Radius` wide, the beast ends it at the far end), slam (a ring around
the beast) and volley (a circle on the spot the prey stood when the wind-up began). Every attack
announces itself: the beast locks an aim, holds still for the wind-up, then resolves against
whoever is still inside the shape. Three archetypes use one style each (ram charges, toad spits and
keeps 6 m off, brute slams), and nine bosses, one per region, rotate two or three (`Styles`).
Below half health a boss recovers 30 % faster; wind-ups never shrink. A landed player blow freezes
the beast for `HitStopMs` (33 ms) and pushes a pending attack back by the same amount, and one
beast hit per player per `InvulnerableMs` (500 ms) is applied across all beasts, so a pack or a
combo cannot land twice on the same frame. Enemy ids 11-27 are new; ids only ever grow, and a farm
saved earlier gains them in `Normalize` at full health.

**Wire.** Additive on `EnemySnapshot`: `attackKind`, `attackLength`, `aimX`, `aimZ`, `hitAtUnixMs`
(beside the older `attackAtUnixMs`, `attackRadius`). `WorldCatalog.enemies` carries each beast's id,
kind, name, max health and boss flag; polls leave kind, name and an idle beast's `attackKind` null.

**Proven by** `Tests/CombatTests.cs` (one boss per region, ids contiguous, a ram's announced charge
misses a player who leaves the lane and hits one who stays, a toad's volley lands on the old spot,
hit-stop delay, i-frame window, enrage cooldown, old save gains the beasts), `WorldTickTests` and
`WorldCatalogTests`.

**Open.**
- Nothing here has been seen in a running Unity player: the new models are primitives (hog for rams,
  stags, matriarchs and frostmanes; balls for toads, mires and briars; boxes for brutes, crabs,
  wyrms and tyrants), the charge lane is five rings and the volley a ring at the aim point, and the
  client holds a struck beast for 33 ms. Check readability at normal camera distance and at night.
- Damage, health and respawns are a first pass. Tune only after a played week.
- Bosses share the generic `StopRadius` approach; none of them has a phase or an arena yet.
- The state-only share of a four-player poll is 0.604 of the whole (the floor is 0.62) and a
  four-player snapshot is about 39.9 KB against a 40 KB budget. A numeric field cannot be omitted,
  only zeroed, so the next saving is a smaller `EnemySnapshot` for beasts that are idle and far away.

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
| Content hot reload | packs load once at startup by design | **Decision 2026-12-03: keep load-once.** The content hash guard refuses a divergent client at join, so a live reload would need an atomic swap plus a rejoin refusal to stay honest — more moving parts than a restart costs. Revisit only if mod iteration becomes a real workflow. |

## 3. Documentation debt

- `Docs/DEBUG_AND_POLISH_PLAN.md` contains older test counts. Latest verified on 2026-12-03 is
  **348 passing xUnit tests**; treat counts in older notes as historical.
- `Docs/FULL_GAME_PLAN.md` and the two GDDs describe ambition, not implementation. Do not plan work
  from them without checking `GAMEPLAY_SYSTEMS.md` first.
- `HANDOVER_2026-10-23.md` is a stale snapshot; keep it for history, not as truth.
- `README.md` at the root is an orientation page only (what the project is, how to build, test and
  play it). `HANDOFF.md` remains the entry point for verified state and the next action.
- The day-by-day record of what changed lives in `Docs/CHANGELOG.md`; `2026-12-03` is its first entry.
- No license file and no contribution guide exist.

## 4. Known bugs / sharp edges (not yet fixed)

| Area | Symptom | Notes |
| --- | --- | --- |
| ~~`CrimeService.cs`~~ **deleted** | used `DateTime.UtcNow` and its own in-memory wanted map, while gameplay law uses `ProfileRules.WantedStars` | a repo-wide grep found only the class definition, no call sites; the file is now gone from `Server/`, so there is nothing left to wire up. |
| ~~`VehicleService.cs`~~ **deleted** | legacy in-memory vehicle spawner disconnected from the profile/session model | confirmed unused for the same reason; the shipped vehicle model is `ProfileData.Vehicle` + `PlayerSession` state, and the file is now gone from `Server/`. |
| `FarmService.GrantProbeVehicle` | dev-only grant keyed on a name prefix (`Probe `) | documented feature, but any player could name themselves `Probe X` on a server launched with the flag; only safe because it is a dev flag |
| ~~Static view cache~~ **fixed 2026-11-29** | key is `contentHash` + day + hour + night | while any villager walks between posts the bucket is a quarter game-minute (`Rhythm.AnyoneWalking`) |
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
4. Then pick exactly one of Â§2. Save backup/recovery, the four-session soak, the performance
   profile **and** the save-cost rewrite (single `File.Replace`, save p50 9.5 â†’ 3.3 ms in
   `Docs/PERFORMANCE.md` Â§6) are all done; pick from what remains in Â§2 instead.
5. ~~Delete the dead `CrimeService`/`VehicleService` surfaces~~ **done** â€” both files are gone
   from `Server/` and nothing referenced them.
6. Rebuild the Unity player on a licensed machine and run the manual QA list in
   `DEBUG_AND_POLISH_PLAN.md`; that is the only way the client rows in this doc can move.
