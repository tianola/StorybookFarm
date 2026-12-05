# HTTP API Reference

The Unity client and the scenario harness use exactly this surface. There is no other transport.
Base URL in normal play: `http://127.0.0.1:5274`. The harness starts its own server on
`http://127.0.0.1:5299`; paths are identical.

All bodies are JSON, camelCase (Unity `JsonUtility` field names). Error bodies are
`{ "message": "..." }`.

---

## 1. Endpoints

| Method | Path | Auth | Success | Purpose |
| --- | --- | --- | --- | --- |
| GET | `/health` | – | 200 `ok` (text) | readiness probe used by the launcher and harness |
| GET | `/diagnostics` | optional token | 200 counters | loopback-only percentiles, status counts, session summary |
| GET | `/api/content` | – | 200 manifest | item shop, item catalog, recipe catalog + content hash |
| GET | `/api/save` | – | 200 `SaveSummary` | title-menu summary of the save before anyone joins: started, day, season, coins, harvest, plots, farmers, online |
| POST | `/api/new-farm` | – | 200 `SaveSummary` | start a fresh farm; refused while anyone is connected; the old save is archived first and its path returned |
| POST | `/api/join` | – | 200 `JoinReply` | claim a name, get a token and the first snapshot |
| GET | `/api/farm` | Bearer | 200 `FarmSnapshot` | poll the world view (steps the simulation only when the world tick is off) |
| GET (WebSocket) | `/api/stream` | Bearer | 101, then text frames | pushes this session's `FarmSnapshot` `Farm:StreamHz` times a second (default 10). A plain GET gets 400; a bad token gets the normal 401 before the upgrade; an expired session is closed with status 4401. Frames are the same JSON as `/api/farm`. |
| POST | `/api/move` | Bearer | 200 `FarmSnapshot` | server-validated movement step |
| POST | `/api/action` | Bearer | 200 `ActionReply` | every interaction (rule denial is still 200) |
| POST | `/api/leave` | Bearer | 200 `{message}` | graceful disconnect |
| any | anything else | – | 404 | JSON "Unknown endpoint." |

Wrong method on a known path returns **405** with a readable "Use GET/POST …" message.

## 2. Authentication

```
Authorization: Bearer <token>
```

Tokens are 32 random bytes, hex-encoded, issued only by `/api/join`. They live in memory:
a server restart invalidates every session, and the client must re-join (it does so
automatically). A dead token on `/api/move` or `/api/action` is answered **401 before the body is
parsed**, so an expired token cannot probe validation detail.

Sessions expire after 120 s without activity. A same-name join may reclaim a session that has
been quiet for 10 s; inside that window it gets 409 "That name is already playing."

## 3. Status codes

| Code | Meaning |
| --- | --- |
| 200 | success — including rule denials on `/api/action` (`ok=false`) |
| 400 | malformed envelope / invalid field (name, finite axes, unknown plot, bad `commandId`) |
| 401 | missing/expired bearer token |
| 404 | unknown path (also used to hide `/diagnostics` from non-loopback callers) |
| 405 | wrong HTTP method for a known path |
| 409 | name busy / claimed by another install / content hash mismatch / valley full |
| 429 | rate limited; `Retry-After` is integer seconds |
| 503 | save failed — the action did not happen and can be retried |

## 4. `POST /api/join`

Request:
```json
{ "name": "Ada", "contentHash": "<optional>", "claim": "<per-install secret, optional>" }
```

Rules:
- `name` 1–16 printable characters. Control/format/surrogate/unassigned/line separators rejected.
- `contentHash` empty = unknown (accepted, reply hands back the authoritative hash). A non-empty
  different hash = 409 content mismatch.
- `claim` empty = legacy client (accepted only while the name is unclaimed). Otherwise the first
  join binds `SHA-256("storybookfarm.claim.v1|" + claim)` to the profile; later joins must match.
- Valley capacity is 4 live sessions.

Reply (`JoinReply`): `token`, `playerId`, `contentHash`, `farm` (a full `FarmSnapshot`).

## 5. `POST /api/move`

```json
{ "x": -0.7, "z": 0.7 }
```
`x`/`z` are a **direction**, not a destination. The server normalizes, applies walking speed
(3.5 m/s, multiplied by the mounted vehicle's speed while fuel remains), clamps to
`WorldBounds.Half = 160` outdoors or to the current room's walls indoors, updates yaw, burns fuel
per metre, and returns the new snapshot. `dt` is clamped to 0.25 s per request, so a spamming
client cannot outrun the world.

## 6. `POST /api/action` — the command envelope

```json
{
  "commandId": "<guid>",
  "action": "attack",
  "plotId": 0, "plotX": 0, "plotZ": 0,
  "item": "", "recipe": "", "nodeId": -1, "enemyId": 0,
  "target": "", "vehicle": "", "questId": "", "interiorId": "",
  "containerId": "", "amount": 0, "precision": -1,
  "wantItem": "", "wantAmount": 0, "emote": ""
}
```

Only the fields the action uses are read. `commandId` must be a non-empty GUID and is the
idempotency key: replaying it returns the remembered outcome instead of acting twice (64-entry
per-session ring).

`ActionReply` is `{ ok, message, farm }`. **A refusal is not an HTTP error**: it is `ok=false`
plus the latest snapshot, so the client can always re-render and show the message.

### Farm verbs (routed to `FarmRules`)

`plant`, `water`, `harvest`, `tend`, `sell`, `buySeeds`, `buildPlot` — the bed verbs take `plotId`
and are validated against the saved plot layout. `upgrade` (`item` = land, barn, well, or `home`
for the cottage tier), `placeDecor` and `removeDecor` are routed to `FarmUpgrades` / `HomeRules`;
see `PROPERTY.md` and `HOME.md`.

### World verbs (routed to `GameRules`)

`gather`, `craft`, `eat`, `eatBest`, `heal`, `drink`, `wash`, `sleep`, `equip`, `attack`,
`strike`, `buyVehicle`, `mount`, `dismount`, `refuel`, `repair`, `work`, `payFine`, `rob`,
`sellItem`, `sellAll`, `buyItem`, `togglePvp`, `acceptQuest`, `turnInQuest`, `enter`,
`exitInterior`, `store`, `takeItem`, `emote`, `ping`, `tradeOffer`, `tradeAccept`,
`tradeDecline`, `coax`, `feed`, `buyHome`. Cooking is `craft` with a hearth recipe and must be done
at a hearth.

Outdoors-only verbs (refused indoors with "You are indoors. Step outside to do that."):
`gather`, `attack`, `strike`, `rob`, `buyVehicle`, `mount`, `refuel`, `repair`, `togglePvp`,
`coax`, `feed`, `buyHome` (and `ping`, which has its own indoor refusal). `attack` is allowed indoors
only in dungeon rooms (`ruindepths1`, `ruindepths2`).

## 7. `GET /api/farm` — snapshot semantics

One `FarmSnapshot` contains:

| Field | Semantics |
| --- | --- |
| `revision` | monotonic counter; increments once per successful world mutation |
| `serverUnixMs` | authoritative clock used for the whole snapshot |
| `coins`, `seeds`, `harvest` | shared valley wallet and farm counters |
| `plots[]` | `id, x, z, stage, readyAtUnixMs` (`stage` computed for the current season) |
| `players[]` | the live sessions, with needs, skills, quests, bag, vehicle, emote, ping |
| `nodes[]` | gathering nodes with `ready` and `secondsRemaining` |
| `enemies[]` | health, respawn timer, `state` (`idle|chasing|searching|returning`), `target` |
| `vehicles[]` | one entry per owned vehicle of a live session |
| `npcs[]` | position for the current game hour, posture, activity, quest metadata |
| `interiors[]` | room geometry, hours, open flag, fixtures |
| `containers[]` | **only what this viewer may open**: current room's chests + own trunk |
| `trades[]` | offers held *for* this viewer |
| `world` | seed, day, hour, season, night, season growth/yield labels |

Expired pings are published as zeros rather than with a timestamp, so clients need no timers.
Dead enemies publish `alive=false` and `secondsToRespawn`; `state`/`target` are only meaningful
while alive. Unknown/additive fields must be ignored by clients.

## 8. `GET /api/content`

```json
{
  "hash": "<content hash>",
  "packs": ["sample-pack"],
  "shop": [ ... ],
  "items": [ { "id", "name", "category", "weight", "value" } ],
  "recipes": [ { "id", "name", "output", "count", "station", "difficulty",
                 "cost": [ { "item", "count" } ] } ]
}
```

`cost` is an array of pairs on purpose: Unity's `JsonUtility` cannot deserialize dictionaries.
The client caches this catalog and the hash, and sends the hash on join.

## 9. Rate limits

| Caller | Rate | Burst |
| --- | --- | --- |
| request with a bearer token | 60 req/s | 150 |
| unauthenticated (per remote address) | 10 req/s | 40 |

Exceeding it returns 429 with `Retry-After` (integer seconds). The client treats 429 as
"slow down", not "disconnected", and backs off.

## 10. `/diagnostics`

Counters: request/snapshot/save latency (last, p50/p95/p99), status-code histogram, snapshot byte
size (last/max), session and world summary. Loopback-only; if `Farm:DiagnosticsToken` is set,
`Authorization: Bearer <token>` is required. Measuring is excluded from its own numbers.
