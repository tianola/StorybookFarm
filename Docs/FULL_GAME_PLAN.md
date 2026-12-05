# Storybook Valley — Production Plan v3

## Playable quality guide

Use this as the design bar for every feature, region, quest, and release pass. A system is ready
when a new player can understand it, make a meaningful choice, see the world respond, recover from
a mistake, and carry the result into another system.

1. **Teach by doing.** Introduce one new verb at a time in a safe context, show the control beside
   the target, and let the player try it immediately. Keep optional detail in the journal.
2. **Make choices consequential and legible.** Show costs, risks, rewards, timing, and constraints
   before commitment. A choice should change a later option, not only a number.
3. **Connect loops.** Exploration should produce materials or knowledge; crafting should unlock
   farm, home, travel, or combat options; those options should open new places and stories.
4. **Give every action a readable response.** Input, anticipation, contact, result, and recovery
   should be visible or audible. Camera, animation, sound, UI, and authoritative state must agree.
5. **Keep movement predictable.** Acceleration, braking, collision, slopes, water, knockback, and
   vehicle handling need consistent rules, forgiving recovery, and clear collision feedback.
6. **Design the whole map as a journey.** Every region needs a distinct silhouette, landmark,
   traversal rhythm, useful resource, local story, safe route, and reason to return. Connections
   must be readable before players get lost; generated content must preserve handcrafted places.
7. **Respect player time and access.** Save reliably, allow pause/reconnect where appropriate,
   support remapping and readable scaling, avoid mandatory precision barriers, and test keyboard,
   controller, touch, low resolution, and reduced motion.
8. **Prove the experience.** Pair rule tests with a complete playthrough, real client builds,
   representative captures, performance measurements, and playtests with people unfamiliar with
   the systems. A green server test is not proof of good feel.

For each new slice, record: player promise, first-time teaching moment, decision and trade-off,
failure/recovery path, links to other systems, map/physics impact, acceptance evidence, and known
limits. Do not call the whole game complete while a pillar is only represented by a stub or a plan.

Status: living document. Owner: game director.
Baseline: the co-op life-sim built since v1 — gather/craft/combat/jobs/vehicles/quests/interiors/
trading/law/day-season clock, 4-player shared world, mod packs (`/api/content`), auto-reconnect,
JSON persistence, full server test suite (158+ tests).

This rewrite replaces the original plan after production. The slice grew; the plan now describes
what the prototype does and the requested end state: a broad, seed-based life sandbox with readable
interactions, a player-built farm, usable home, large town, careers, vehicles, shops, people and tasks.
Keep the full ambition in scope and deliver it through tested vertical slices.

---

## 1. The promise of the game

One sentence: *a warm, living storybook sandbox where you shape a farm, make a life and adventure through a valley with friends.*

Everything below is judged against three pillars:

1. **Feel** — every action gets a readable input, physical response, clear result, and a sound or
   visual cue. The valley itself stays painted and alive.
2. **Agency** — players place, grow and improve their own farm instead of tending a fixed set of
   six beds. The world should respond to what they build and choose.
3. **Depth** — farming, work, craft, trade, exploration and social life feed visible short-term
   rewards and longer-term goals.
4. **Reliability** — server-authoritative rules, crash-safe persistence and regression coverage.

## 1.1 Expanded direction — 2026-11-15

The user explicitly expands the intended end state beyond the old 1.0 scope cap: a broad life-sim
sandbox with Minecraft-like player-authored building and meaningful interactions throughout the
valley. Keep the complete direction; deliver it through tested vertical slices rather than claiming
that the current prototype already has every life system.

First priorities:

1. Make planting, watering, harvesting and market transactions visibly/audio-confirmed actions.
2. Replace the six fixed beds with a saved, server-validated, player-expandable farm grid, then add
   placement, storage, upgrades and decorative progression.
3. Tie daily routines, work, relationships, needs, crafting and exploration to player-authored goals.
4. Make the cottage a complete enterable home, then let players expand or acquire homes and businesses.
5. Grow the authored valley into a larger seed-driven world with generated terrain and settlements,
   while preserving handcrafted landmarks and co-op determinism.

---

## 2. Existing implementation baseline (not a scope cap)

| Area | 1.0 target | State |
| --- | --- | --- |
| World | 1 valley, 5 settlements, 4 wilderness regions, 1 ruin complex | Valley + regions live; ruins exist as a hall; the complex needs its levels |
| Interiors | 8 enterable buildings | Shipped (cottage, smithy, office, shop, inn, clinic, police, ruin hall) |
| Quests | 40 quests, 12 NPCs, 6 chained arcs | Engine + content layer shipped; full 40-quest set is content work |
| Life sim | survival, hygiene, temperature, sleep, jobs, rent, injuries, vehicle upkeep | Shipped except hygiene/temperature depth |
| Crafting | 60 items, 45 recipes, 3 stations, quality tiers, minigame | Shipped (32 items / 20 recipes via mod pack, stations, tiers, precision minigame) |
| Combat | melee/ranged, 12 enemy types, 3 bosses, duels, wanted | Melee/ranged/duels/wanted shipped; enemy variety and bosses thin |
| Social | 4-player co-op, voice, emotes, shared quests, trading | Shipped; proximity voice landed; shared quests live |
| Mods | data-only content packs validated + hashed by the server | Shipped; hot reload pending |
| Platforms | Windows 64-bit first; Linux/Deck, Android after | Windows player ships; Android build path exists behind a keystore |
| Art | authored storybook look, 1 palette, painted materials + rigs | Procedural-but-painted; sky/lighting/music pass landed |
| Audio | ambience + music that follows the server clock | Shipped: day/night ambience beds + 2 crossfaded music loops |
| Persistence | crash-safe JSON writes with atomic swap | Shipped; SQLite acceptable later, not 1.0-blocking |
| Performance | 60 fps at 1080p mid-range GPU, 4 players | Unmeasured — needs a profile pass (see §4) |

This table records the earlier release plan and current implementation state; it does not cap the
expanded direction in §1.1. New scope should be added as connected, testable vertical slices.

---

## 3. Milestones after production

### 3.1 M7 — Beauty and feel (this pass, near-complete)

- [x] Continuous atmosphere: gradient sky dome, sun arc, day/dusk/night/fog/ambient blend from
      the server clock, star field, camera-backed background colour.
- [x] Ambient life: butterflies in day, fireflies at night, drifting leaves.
- [x] Music: generated day pastoral + night lullaby loops, crossfaded with the ambience beds.
- [x] Camera feel: velocity lookahead, speed-opened lens.
- [x] Shader pinning: URP Unlit joined Lit in Always Included Shaders so runtime sky survives
      build stripping.
- [x] Post-processing tuning (51ea451, 2026-12-05): white balance, split toning, grain, distant
      depth of field, exposure, contrast and saturation now live in `StorybookVolumeProfile`.
      A rendered review of the new grade is still open.
- [x] Water: a true pond with reflective material + shore foam in the open meadow east of
      homestead: reflective `WaterBody` surface, animated drift, foam ring, lily pads, reeds,
      boulders and a jetty; seeded scenery fenced off by WorldGen (tested).
- [x] Character rigs (51ea451): accepted harvest, plant, water, break-ground and strike commands
      play their own motion; the farmer leans into speed changes and banks into turns; remote
      players walk only when they move. Not reviewed in a running player.

### 3.2 M8 — Depth passes (ranked by felt impact)

1. **Action feel and feedback — implemented, visual QA open.** Action result toast, inventory/currency
   delta, crop pulse, farmer bump and action audio follow the authoritative server reply. `Y` opens the
   market at the stall; shop `T` is contextual. In-game feel and audio still need a playthrough.
2. **Expandable farm — first slice implemented.** `B` toggles placement; `E`/the action button places
   adjacent grid beds. Server validates range, adjacency, collisions, cost and cap (256); snapshots
   stream saved positions. Version 3 saves migrate the six authored beds to version 4. The gold
   placement outline is live. Property boundaries, barn and well upgrades and decorations are in
   (server, snapshot and the `U` screen; `Docs/PROPERTY.md`); decorations still have no model in the
   world, and performance limits are a follow-up slice.
3. **Daily rhythm — done (2026-11, server + client + 11 pinned tests).** The server clock now
   drives village life through `Server/Rhythm.cs`, one pure owner: market stall trades
   07:00–19:00, office shifts run 08:00–17:00, shop counters keep their room's open hours,
   every villager stands on an authored per-hour post with posture + activity (asleep villagers
   lie down on the client), and the chore board on Odo rotates one of three daily chores at each
   dawn. Fresh valleys wake at 10:00. `Tests/RhythmTests.cs` pins the whole schedule; the live
   snapshot was verified against the real save (deep night = all asleep except 24h staff).
4. **Progression economy — tuned by tests and a played-week bot (85e61bc, d9fa51d, 1bc43ab, e056f77).** First
   bed 24 coins, vehicles 1400–3000, faster fallow recovery; the week bot plays 7 days with no
   collapse (spring 22.5, summer 44.5 coins/min; `WeekEconomyTests`). `PlayedWeekTests` adds
   gathering, quests, expeditions and hunting: 7716 coins a week, no source above half, week-one
   property on day 4.3, SUV and truck left for week two; non-boss beast coins doubled. A week
   played by a person is still open. Original brief: a coin sink/income audit: what does a day of play earn, what does
   the mid-game want to buy, and is there scarcity at hour 8? Tune `FarmRules` prices after a
   scripted playthrough of a full in-game week.
5. **Combat brush-up — done on the server (5ca1991, 34b8825).** Ram charge, toad volley, brute
   slam, nine bosses (one per region), wind-ups drawn on the ground, 33 ms hit-stop, 500 ms
   i-frames; details in `OPEN_WORK.md` §1 G. Unity editor check of the client views is open.
   Original brief: 3 more enemy archetypes + 1 boss per wilderness region, telegraphs,
   hit-stop at 2 frames, and a light i-frame rule. Boss dropped materials feed crafting so the
   adventure loop feeds the farm loop.
   First anticipation slice (2026-12-04): autonomous bites require 600 ms of uninterrupted
   close-range preparation, cancelled on separation or loss of target. Server attack-time/radius
   fields drive a client ground warning. Rule tests pass. A real-client Highlands walk/wolf/escape
   run now passes with a visible warning ring, .494 s observed warning lead and health 100→91
   (`Artifacts/highlands-client-20261205/`). Broader combat readability, archetypes, bosses,
   hit-stop and invulnerability timing remain open.
6. **Story arc pass — done (2989555).** Arcs chained by `PrerequisiteId`; `StoryArcTests` walks
   the chain. Not played through by hand. Original brief: The 6 arcs chained end-to-end; side quests teach one system each; final
   arc marked by the ruin complex opening.
7. **Ruin complex — done (2989555).** `ruindepths1` and `ruindepths2`, locked by `ruinKey` and
   `emberKey`, a keeper mini-boss, two ember shades and the beacon quest. Original brief: 2 more dungeon levels, keys, a mini-boss, and the final-arc beacon.

**Regional expeditions — first playable slice:** Pinewood, Lilyfen, and Dustbreak now each have
a local quest giver and an objective tied to a specific far-region gathering node. Local resources
of the same kind do not count. Rewards return tools or travel supplies to the exploration loop.
Add comparable arcs for the remaining regions and playtest route length, tool costs, and rewards.

**Map consistency pass — DONE (2026-12-03):** Wood, Grotto, Highlands, Coast, Meadow and Ruins
combat/gathering content sits at far-region coordinates; Bran and Ada's daily posts follow them
there. Shared nominal anchors feed both server and Unity `WorldGen`, and the generator no longer
shifts a centre to resolve a collision: the centre stays within ±2 m of its anchor and a tight
neighbour loses radius instead (floor 18 m). The 128-seed Unity sweep passes for all nine regions,
the real HTTP `hunt` scenario passes and the server suite is green. Walking the routes for time,
density, enemy visibility, physics and quest access is still a rendered-playthrough job.

**Regional expeditions — complete for every wild region (2026-12-03):** Pinewood, Lilyfen and
Dustbreak have givers; Coast (Sela, node 16), Meadow (Willa, node 26), Highlands (Corin, node 19)
and Grotto (Isolde, node 13) have now joined them. Each objective is bound to a specific node, so
the same item gathered elsewhere does not count. Rewards and counts are a first pass; tune them
after a played week.

### 3.3 M9 — Hardening to ship

1. **Performance profile — measured, one rerun open (2618256, 4f4737c, 8d4def9).** Pinewood at
   1080p holds the 60 fps cap (p95 16.7–17.7 ms) when nothing else uses the GPU; the earlier
   miss was Blender on the GPU. Rerun with other GPU users closed after this pass.
   Original brief: Measure first: frame time breakdown (draw calls are the suspect
   with hundreds of combined meshes + 3 directional lights). Then: static batching, shadow
   distance per quality tier. Target 60 fps at 1080p mid-range.
2. **Load & soak — harness done (56f32b9), 4-hour result pending.** `Tools/soak.ps1` and
   `Tools/soak-4h.ps1`; the 4-hour run started 2026-12-05 16:45 Athens. Original brief: 4 fake players walking for 4 hours in a test harness; watch the save file,
   memory and session prunes.
3. **Save migration — done (50d714f).** `FarmData.CurrentVersion = 8`, forward steps in
   `SaveMigrations.cs`, `SaveMigrationTests`. Original brief: Save version stamp + forward migrations, because hot content updates
   must not corrupt a live save (mods heighten the risk).
4. **Crash & rollback drills — backup-on-boot done (50d714f).** `BootBackups` keeps 5 dated
   copies; corrupt-save recovery from `.bak` was already tested. Original brief: Pstore already writes before publish; add a backup-on-boot
   rotation and a "corrupt save" test.
5. **Ship bucket — main menu done (75418b8).** The game opens on Continue / New game / Quit;
   New game archives the old farm (`GET /api/save`, `POST /api/new-farm`). Not yet run in the
   Unity editor. Still open: installer, settings, credits. Original brief: Installer, first-run welcome (server-down path already states it), settings
   (volume, quality, controls rebind), credits.

---

## 4. Known debts (tracked, not hidden)

- **Windows-only player until M9.** Android path exists; Linux/Steam Deck untested.
- **Voice is proximity-only**; no push-to-talk yet.
- **No automated UI tests** — client EditMode tests cover focus/world; HUD flows need a
  PlayMode smoke test before 1.0.
- **Farm expansion first slice is live** — grid placement, growing costs, 256-plot bound, dynamic
  snapshot/rendering, placement outline and v3→v4 migration are implemented. Needs interactive playtest,
  richer property/upgrade progression and streaming/performance review at scale.
- **World scale and generation** — current regions form a small fixed valley; add a world seed,
  larger generated terrain/settlements and streaming without losing authored landmarks.
- **Home loop** — hearth cooking, a three-level cottage and a buyable per-player hillside cabin
  are in (`Docs/HOME.md`). The cabin has no building art yet, and the loop has not been played by hand.
- **Action feedback** — wired this pass: authoritative toast, inventory/currency delta, crop pulse,
  farmer bump, market `Y`, shop `T` gated to a relevant stall/counter. In-game visual/audio QA remains.
- **Playtest scope**: SampleTour, a real-client farming driver and a Highlands encounter driver
  now write screenshots/results. They exercise automated axes/commands, not hardware controls;
  broader gameplay recording, long sessions and human comfort review remain open.
- **`AmbientLife` materials are per-critter allocations** — fine at this count, revisit if
  populations grow.
- **Camera `fieldOfView` fight**: Bootstrap sets 40 at boot, Atmosphere may drift it; both own
  part of the value — keep the 40 authored baseline in one place when M7 finalises.

## 5. Definition of "done" for the next milestone

M7 is done when: a 60-second flyover gameplay capture shows (a) a full sunset blend, (b) stars
popping as the sun sets, (c) music that carries the night, (d) fireflies and a day butterfly
swarm, (e) no compile or runtime exception in the player log for a full session.
