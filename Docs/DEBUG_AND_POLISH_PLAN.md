# Storybook Farm — Debug and Polish Plan

**Status:** active  
**Updated:** 2026-11-15  
**Goal:** turn the existing co-op prototype into a reliable, coherent indie release without hiding unfinished pillars behind the scope of the original blueprint.

## Baseline

- The repository contains a Unity 6 client, an authoritative ASP.NET Core server, shared protocol/content, and a substantial automated rules suite.
- Baseline verification on 2026-11-15: 175 server tests passed; 91 Unity EditMode tests passed. Latest verification: 186 server tests and 94 Unity EditMode tests passed.
- Earlier local static/security reviews found no critical or high-severity server security issue. The server is intentionally loopback-only and four-player; the 120-player blueprint is not implemented scope.
- The existing production plan remains the source of truth for game content gaps. This document tracks the cross-project debugging and polish work that can be implemented and verified in this checkout.

## Prioritized work

### P0 — Correctness and session reliability

- [x] Reject invisible Unicode formatting and control characters in player names; add regression coverage while retaining visible non-ASCII names.
- [x] Remove client compile warnings caused by an obsolete renderer lookup and an unused camera-probe field.
- [x] Keep a throttled client session alive when the server returns HTTP 429; respect `Retry-After` instead of treating load shedding as a dead connection.
- [x] Make server rate-limit refill use the monotonic `TimeProvider` timestamp, not wall-clock UTC, so clock corrections cannot drain or overfill token buckets.
- [x] Audit reconnect, pause/resume, pending actions, and stale snapshot handling; add focused regressions for any confirmed gaps. **Confirmed gap (2026-12-03):** a server restarted on a fresh save or on the one-generation backup answers a rejoin with a lower world revision, and the client's stale-snapshot gate then rejected every reply until the reconnect budget ran out. Joins (and paused resumes) now rebase the gate once; `ClientLogicTests.RejoinRebasesTheGateWhenTheWorldRolledBack` pins the rewind, the still-guarded poll path and the rebased accept. A queued-but-unsent command is still dropped on a lost wire on purpose: it was never sent, so nothing can double-apply.
- [x] Preserve the persist-before-publish contract for session-only side effects (vehicle, interior, PvP and social state); a failed save must leave both the persistent world and live sessions unchanged.
- [x] Route successful and refused action replies to a short-lived result toast; show authoritative inventory/currency deltas, wire crop pulse and farmer bump, and gate market `Y` / shop `T` to nearby stalls and counters.

### P1 — Ship hardening

- [x] Add general save recovery/backup policy; the targeted v3→v4 farm-layout migration is implemented and regression-tested. Done 2026-11-28: every save rotates one `<save>.bak` inside the committing `File.Replace`, and `Load` recovers from it when the committed file is corrupt (`PersistenceTests`).
- [x] Add a bounded four-session soak check that observes persistence, memory, and idle-session cleanup. Done 2026-11-28: `scenario soak` (14 checks, 19 with `-SoakIdlePrune`).
- [x] Rebuild the Windows player from this checkout into `Artifacts/Windows-review`; keep the old executable untouched. Latest build: 181,880,631 bytes, build succeeded. Current player joined the isolated server; no runtime exception/error/crash markers in the smoke log. Full interaction/visual QA remains open.
- [ ] Add a PlayMode smoke path for connection, HUD, one farm loop, pause/resume, and shutdown.

### P1 — Visual and interaction redesign

- [x] Keep the user-selected Storybook direction (middle panel of `Art/ArtDirections.png`) and define a single palette, material language, scale guide, lighting rules, and UI typography/hierarchy in `Docs/ART_DIRECTION.md`.
- [ ] Rework the environment read: reduce harsh neon greens and crushed tree shadows, improve layered silhouettes and ground transitions, and give each biome a distinctive but related palette and landmark language.
- [ ] Redesign the HUD and every interaction panel as a coherent field journal: compact hierarchy, legible labels, accessible contrast, reusable components, and layouts that adapt to safe area, aspect ratio, mouse, and touch.
- [x] Replace the always-on crowded HUD with a compact exploration layout and contextual expansion; keep survival, currency, active task and connection state at a glance, and move skills/bag detail into a scrollable Field Journal.
- [ ] Set physical minimum sizes for text and touch targets on low-resolution/mobile screens; test 16:9, 4:3, phone landscape and notched safe areas.
- [ ] Route all modal panels through one owner so keyboard/touch shortcuts cannot stack hidden shop, craft, trade, map, dialogue or bag panels. (Partial: map, NPC, container, and trade opening paths now close conflicting modals.)
- [ ] Add keyboard/gamepad focus navigation and a control-remap/settings path; make key prompts reflect the active input device.
- [x] Add a first illustrated world-map screen with all eight regions, connecting trails, a player marker, mouse/touch button, M shortcut, and Escape close.
- [x] Give each biome a hand-authored icon/landmark silhouette and painted region contour so the map reads like a place rather than a legend of dots.
- [x] Keep generated biome discs inside server movement bounds, separate from the hub/village and from each other; verify across 128 seeds.
- [ ] Replace the placeholder-like runtime character presentation with a consistent character silhouette, authored gait/interaction motion, and a palette that reads against every biome.
- [ ] Rebuild from current source and capture the same representative scenes after each visual pass. Current player build and startup were verified; current-source scene captures and in-game panel interaction remain open. Existing `Artifacts/audit-final` screenshots are from an older player and must not be treated as current-source approval.

### P2 — Make the 1.0 gameplay loops hold together

- [ ] Script a full in-game week and report coin income, recurring expenses, and meaningful mid-game purchases before tuning prices.
- [ ] Tighten combat feedback (readable telegraphs, hit pause, defensive window) and ensure drops connect combat to crafting.
- [ ] Verify the authored quest chains and ruin progression end-to-end; fill content gaps only where the current systems can support them cleanly.
- [x] Replace fixed six-bed rules with server-validated adjacent build-grid plots, scaling coin cost, 256-cell bound, variable snapshots/rendering, a placement preview and v3→v4 save migration. In-game placement/visual QA remains.
- [ ] Grow the bounded valley into a larger seed-driven, streamed world while retaining deterministic co-op landmarks; complete the cottage home loop.
- [ ] Expand daily life into connected career, property, vehicle, shop, social and task loops. Preserve the broad life-sandbox direction; stage delivery in play-tested vertical slices.

### P3 — Presentation and release readiness

- [ ] Profile a representative 1080p scene and four-player state; tune the measured bottleneck against a 60 fps target.
- [ ] Confirm the 60-second day-to-night presentation and check the player log for runtime exceptions.
- [ ] Finish the release settings, first-run flow, controls, credits, installer, and platform notes in the production plan.

## Working rules

1. Confirm a bug with source tracing or a reproducible test before changing gameplay behavior.
2. Keep server-owned state authoritative and persist successful mutations before publishing them.
3. Add focused regression coverage for correctness fixes and run the relevant suites after each milestone.
4. Keep the plan honest: performance, presentation, and balance claims require measured runs, not code inspection alone.

## Progress log

- **2026-11-15:** fixed player-name validation for Unicode control/format characters; added four rejection cases and a visible emoji acceptance case. Removed an obsolete Unity renderer lookup and an unused camera-probe flag. Made server rate limiting monotonic and covered forward/backward wall-clock changes. The client now retains its session on 429/503 during movement and retries a post-pause refresh using `Retry-After`. Added rollback for session-only gameplay mutations when persistence fails, plus regressions for mount/trade state and fixes for gathering bonuses and robbery cooldown. Latest verification: 179 server tests and 93 Unity EditMode tests passed; Unity compile completed without C# warnings. Rebuilt a review player from current source with zero build errors or warnings. Added modal conflict fixes for NPC, container, trade, and map panels.
- **2026-11-15:** expanded scope to the full Storybook art, environment, map, and UI redesign. Added `Docs/ART_DIRECTION.md` to lock palette/material/scale/lighting/type rules. The procedural environment still needs an in-game visual pass; current-source screenshots are not yet available.
- **2026-11-15:** reproduced two map-geography defects: regions extended beyond the server's ±80 movement bound, and neighboring generated biome discs could overlap (e.g. Coast/Highlands at seed 0). Region placement now searches nearby bearings and sizes against the world edge, hub, village, and prior regions; cached seeded sites keep streaming lookups cheap. Added an initial cartographic overlay and modal routing. Independent rendering pass made flower/grass detail deterministic, fixed inward-facing/fading night stars, and removed per-critter material instancing.
- **2026-11-15:** server audit confirmed a transaction gap: `GameRules` changed live session/social state before persistence, so a failed save could return 503 while still changing a vehicle or trade offer. Added rollback and regression tests; also corrected gathering tool/skill bonus handling and robbery cooldown.


- **2026-11-15:** redesigned exploration HUD into needs/currency/task glance plus a scrollable Field Journal for profile, pack, skills, and quests; added Journal/J shortcut. Reworked the map with biome washes, contour dabs, winding trails, and eight bespoke landmark glyphs. Removed per-snapshot string work for hidden HUD lines. Final Windows-review build succeeded (181,873,411 bytes; 0 errors/warnings); 179 server tests and 93 Unity EditMode tests passed. Latest player joined an isolated server and logged no runtime exception/error/crash markers. UI inspector did not expose the player window, so layout and interaction capture remains open.
- **2026-11-15:** began the expanded life-sandbox pass. Action replies now drive an authoritative toast and state delta; crop pulse and farmer bump are wired; planting/watering/harvest use distinct status audio; market opens with `Y` at the stall and the target HUD advertises the key; `T` is limited to a nearby stall/counter. Market UI exposes seeds, harvest and goods transactions. Full direction now explicitly includes a player-built farm, cottage home, seed-driven larger world, city careers, vehicles, shops and tasks.
- **2026-11-15:** implemented farm expansion: `B` toggles grid mode; `E`/touch places an adjacent plot; gold outline previews placement; costs scale with farm size; server verifies coordinates, bounds, adjacency, duplicates, resources and 256-plot cap. Plot positions persist in variable snapshots; dynamic beds render from authoritative state. V3 saves migrate the original six beds to v4. Added tests for placement, denials, persistence, migration, HTTP binding and detached-save rejection. Verification: .NET 186/186; Unity EditMode 94/94; review build 181,880,631 bytes; current player joined isolated server without runtime errors. In-game placement/visual QA remains open.



- **2026-11-15:** seeded-world milestone: added persistent random valley seed in schema v5 (legacy saves use compatibility seed), snapshot authority, client world/map rebuild, shared ±160 bounds and expanded biome site ring. Verified .NET 187/187, Unity EditMode 94/94, Windows review build 181,882,675 bytes, isolated join and seed persistence. Visual world-density/streaming QA remains open.

