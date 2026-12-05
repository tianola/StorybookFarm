# Architecture

Companion to `HANDOFF.md`. This document explains *how the machine works*, not what the game
contains (see `GAMEPLAY_SYSTEMS.md`) or how to work on it day to day (`DEVELOPMENT_WORKFLOW.md`).

---

## 1. Layers

```
Unity client (view)                    Server (authority)                Save file
──────────────────                     ──────────────────                ─────────
FarmUi / GameplayView / views   ──►    AppHost (HTTP, limits)            LocalData/farm.json
FarmSession (HTTP + polling)    ◄──    FarmService (lock, tx, snapshot)  + .lock (exclusive)
FarmGame (per-frame input)             GameRules / FarmRules             + .tmp (atomic swap)
                                       Profile / Enemies / World catalogs
Shared/Runtime/Contracts.cs + WorldRegionAnchors.cs ── shared runtime data for both sides ──
```

The client is intentionally thin: it posts *intent* (`move`, `action`) and renders the
authoritative snapshot it gets back. Nothing in the client is trusted or persisted.

## 2. Threading model

- One `FarmService` instance per process, holding a single `gate` object.
- Join / GetFarm / Move / Act / Leave all take that lock. The world is therefore serialized:
  no rule runs concurrently with another, and snapshots are consistent.
- `ServerDiagnostics` and the save store have their own small locks; neither is ever taken while
  another component's lock is held in the reverse order.
- **One background timer: the world tick** (since 2026-11-28). `WorldTicker` calls
  `FarmService.Tick()` at `Farm:TickHz` (default 20 Hz). Under the world lock it prunes idle
  sessions, steps `EnemySimulation` and applies the bites it returns as one persist-before-publish
  transaction (one save per tick that landed a bite; a failed save drops the bite). With nobody
  connected a tick returns immediately. Once the tick has run, `BuildSnapshot` no longer steps the
  simulation; without it (`Farm:TickHz=0`, or unit tests that never call `Tick`) polls step it as
  before, and poll steps never bite, so a GET still never writes the save. Determinism holds:
  the tick reads `TimeProvider`, and `WorldTickTests` drives it with the fake clock.

## 3. Request lifecycle

### Join — `POST /api/join`
1. Validate name (1–16 printable runes; control/format/surrogate/line-separator rejected).
2. Content-hash guard: a client claiming a different content set is refused with 409.
3. Claim guard: profile names are owned by an install secret (`ClaimHash`); a legacy profile with
   no hash is adopted once. A replay bypasses this.
4. Name collision: a live name is refused unless its session has been quiet for
   `ReclaimSeconds` (10 s), in which case the stale slot is evicted and the reconnect proceeds.
5. Capacity: 4 sessions (`PlayerSession.PlayerCapacity`).
6. Create session, return `token`, `playerId`, authoritative `contentHash` and the first snapshot.

Joining is read-only — no save is written unless a claim is adopted.

### Poll — `GET /api/farm`
Authenticate bearer token → refresh activity → `SyncSession` → `Snapshot`.
`BuildSnapshot` steps the enemy simulation, projects the world, and returns the DTO.

### Move — `POST /api/move`
Validated finite axes → `PlayerSession.Move` (server-side speed, vehicle multiplier, bounds,
interior clamp) → fuel burn while mounted → journal → snapshot. Movement is *not* persisted:
position belongs to the session.

### Act — `POST /api/action`
This is the transaction core:

1. Authenticate; validate the envelope (`commandId` GUID, known action, per-action fields).
2. Idempotency: a repeated `commandId` returns the remembered `CommandOutcome`.
3. Capture `sessionBefore` for every live session (rules may change connection state).
4. Branch: farm verbs → `FarmRules.Apply`; world verbs → `GameRules.Apply`.
5. On success: share co-op quest progress, `store.Save(candidate)`, swap `state`, publish.
6. On failure: restore every session's mutable state; nothing is persisted.
7. `IOException`/`UnauthorizedAccessException` → 503 "Nothing changed; please retry.";
   `OverflowException` → friendly refusal. A failed save is *not* remembered, so the command is
   retryable.

Note: a **rule denial is HTTP 200** with `ok=false` and the current snapshot. Only malformed
envelopes, dead tokens and storage failures are HTTP errors. This is deliberate: the client must
always receive the latest world to re-render.

## 4. State split

| State | Where | Survives restart? |
| --- | --- | --- |
| plots, nodes, enemy health/respawn, coins, seeds, harvest, containers, profiles, world seed/time, revision | `FarmData` (save) | yes |
| position, yaw, vehicle fuel/health in use, emote, ping, trade offers, command receipts | `PlayerSession` | no |
| enemy brain (phase, target, last-known, visibility) | `EnemySimulation` | no (by design) |
| NPC posts/dialogue, interior static view | `StaticView` cache in `FarmService` | rebuilt |

The split is the design rule: **anything a restart may legitimately forget stays out of the save**
(presentation, social offers, chases), and anything the player would notice losing is persisted.

## 5. Persistence

`FileFarmStore`:
- One exclusive `<save>.lock` file opened at construction; a second server on the same save
  cannot start ("Another server may be running").
- `Load` rejects saves over 1 MiB and validates required fields. A corrupt save never resets:
  it falls back to `<save>.bak` (the one previous generation) and only throws when no usable
  backup exists. The corrupt bytes are left in place for inspection.
- `Save` validates, writes `<save>.tmp`, flushes to disk, rotates the committed generation to
  `<save>.bak`, then atomically moves the new file over the save (`AtomicFile` handles the
  move/rotation semantics). After a load that used the backup, the rotation is skipped once so
  the corrupt main file can never overwrite the good backup.
- Serialization is camelCase, indented, `UnmappedMemberHandling.Disallow`, with `[JsonRequired]`
  on identity fields. `CurrentVersion` is 8 (2026-12-05). `SaveMigrations` walks an older save
  forward one version at a time (an identity step when a change is purely additive), then
  `FarmData.Normalize` repairs what it can; `SaveMigrationTests` fails while a version has no step.
- On every boot with a save that parses, `BootBackups.Rotate` copies it to
  `<save folder>/Backups/<name>-boot-<utc stamp>-NN.json`, skipping a copy identical to the newest
  and keeping 5. This covers a whole bad session or a bad migration, which `.bak` does not.
- `POST /api/new-farm` (refused while anyone is connected) archives the current save through
  `FileFarmStore.Archive` before the fresh farm is written, and reports where it went.

`CommandJournal` (opt-in via `--Farm:JournalPath=...`) records the pre-command world and each
command envelope (never tokens) so `JournalReplay` can re-run a session and compare revision
hashes. Tests use it to prove replay reproduces a playthrough.

## 6. Content packs

`ContentLoader.Load(ModsPath)` at startup:
- One folder per pack with `mod.json` (+ optional `items.json`, `recipes.json`).
- Strict validation: id shape, category/station vocabulary, duplicate detection, caps
  (16 packs, 200 entries each), unknown JSON members rejected.
- Validation completes for **all** packs before any registration, so a bad pack refuses startup
  instead of half-loading; `ContentException` is the only failure type.
- The resolved content hash is order-independent and published on join; a mismatch is a 409.

## 7. Contracts and compatibility

`Shared/Runtime/Contracts.cs` is the single source of wire truth: plain `[Serializable]` classes
with public fields, because Unity's `JsonUtility` cannot handle dictionaries or properties.
Consequences:
- No nullable reference types, no records, no `init` on the wire (the server csproj has
  `Nullable=disable` for exactly this reason).
- Collections that would be dictionaries are arrays of `{ id, ... }` pairs.
- Changes must be **additive**. `EnemySnapshot.state` / `.target` are the most recent example:
  older clients simply ignore unknown fields.
- The server csproj `<Compile Include="../Shared/Runtime/Contracts.cs" Link="Protocol/Contracts.cs" />`
  and the Unity asmdef must both keep seeing this one file.
- Shared runtime files are also imported as the local Unity package `com.storybookfarm.protocol`;
  server source files that use them must be explicitly linked in `Server.csproj`.
- `Shared/Runtime/WorldRegionAnchors.cs` is separate non-wire shared data. It defines nominal
  biome bearings/reaches/radii for server-authored content and Unity `WorldGen`; it must remain
  compatible with the package's C# 9 compiler. Current open risk: `WorldGen` may shift a generated
  site during overlap/bounds resolution while server resources/NPCs/enemies remain at nominal
  positions. Unity test `SeededRegionCentersStayNearTheirSharedGameplayAnchors` currently catches
  this for Marsh at seed 0 (88.39 m drift). Do not weaken the test; resolve placement or make the
  server project content from the exact seeded site.

## 8. Security and exposure posture

- Deliberately **loopback-only**: `ResolveUrls` refuses non-loopback bind addresses and
  `GuardAgainstPublicExposure` blocks public host configuration. Four players, one valley.
- Bearer tokens are 32 random bytes hex; sessions idle out after 120 s.
- Rate limiting: 60 req/s + burst 150 per session token, 10 req/s + burst 40 per address for
  unauthenticated callers, answered as JSON 429 with `Retry-After`.
- `/diagnostics` is loopback-only and can additionally require `Farm:DiagnosticsToken`.
- Names are claim-hashed (SHA-256 of a per-install secret); the secret itself never reaches the
  server or the save.
- Container views are per-viewer: another player's trunk and other rooms' chests are not sent.
- No credentials exist in the repository; there is no cloud dependency and no telemetry.

## 9. Determinism

- All rules receive `now` (Unix ms) from the caller; the server's only clock is a `TimeProvider`.
- `TestWorld` uses a fake clock with 0.25 s movement slices, so tests are exact, not probabilistic.
- The enemy tick clamps `dt` to 1 s (`EnemyAi.MaxStepSeconds`) so a late poll cannot teleport a
  beast; the first tick after startup has `dt = 0`.
- Tie-breaking in AI targeting uses `string.CompareOrdinal`, never dictionary order.
- `The_same_script_produces_the_same_hunt_in_two_worlds` is the regression test for this.

## 10. Known architectural debts

1. **Autonomous damage is not implemented.** Enemies chase, but only retaliation on `attack`
   damages a player. Applying damage on a poll would require persisting from a GET path; batching
   it would let a player "flee to safety" carrying unapplied damage. Decide deliberately before
   changing this.
2. **`BuildSnapshot` steps the simulation.** Correct and cheap, but it means a GET mutates
   ephemeral state, and a valley with no pollers has frozen wildlife. Acceptable for co-op;
   document it if you add a timer.
3. **Static view cache key** is `contentHash|day|hour|night`; changing NPC posts more often than
   once per game hour requires extending the key.
4. **Save is one JSON document** rewritten per successful action. Fine at this scale; SQLite was
   explicitly deferred.
5. **Client has no automated PlayMode coverage** for connection/HUD/shutdown.
