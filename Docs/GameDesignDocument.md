# Storybook World — Game Design Document

**Working title:** Storybook World (successor to the *Storybook Farm* prototype)
**Document status:** v1.0 — design baseline for production
**Author role:** Lead Systems & Game Director
**Date:** 2026-10-23
**Engine:** Unity 6000.6.7f1 (URP), authoritative ASP.NET Core server
**Platforms:** Windows first, then Linux server / Android client
**Mode:** Persistent online co-op sandbox, 1–4 players per homestead, up to 120 per shard

---

## 0. Document control

| Item | Value |
|---|---|
| Source prototype | `C:\DATA\Games\StorybookFarm` — 6-region seeded sample, 95 server tests, 78 client tests |
| Design pillars | Freedom of role, tactile work, a world that runs without you, consequence |
| Content rating target | T (violence, alcohol, simulated gambling in city venues) |
| Monetisation | Premium box, cosmetic-only store, no power sales, no paid currency for progression |
| Anti-goals | Class locks, pay-to-win, forced PvP, always-online for single-player homesteads |

### 0.1 Relationship to the current build

The prototype already proves four things this document depends on:

1. **Seeded regions + authored hub.** `WorldGen` builds biome sites, chunk plans and props from one integer seed; `OpenWorldView` streams a 2-chunk radius. The GDD scales this up rather than replacing it.
2. **Server authority over movement and actions.** `FarmService` serialises commands under a lock, validates proximity, persists before publishing, and dedupes by command id. Every system below inherits that contract.
3. **Character-per-region.** The sample swaps Farmer / Villager / Ranger / Delver / Angler / Wanderer silhouettes on region entry. The GDD turns "silhouette swap" into a real **loadout and skill context** system.
4. **A real economy loop.** Coins, seeds, produce, market distance and growth timers already exist with tests. The GDD extends them into a regional economy.

Anything in this document that is not yet built is marked **[planned]**; anything already in the repository is marked **[exists]**.

---

## 1. Vision

### 1.1 Elevator

> A seamless world where the same character can plough a field at dawn, drive a truckload of ore into a city, close an office deal at noon, craft a masterwork blade in the evening, and hold a dungeon gate with three friends at night — and where the world keeps living when nobody is watching.

### 1.2 Player fantasy

The fantasy is **competence without commitment**. Players should feel that any role they pick up is deep enough to master, but that no role is a prison. A farmer is not "the farming class"; a farmer is someone who currently has soil under their nails, a truck outside, and a company payroll to meet.

### 1.3 Design pillars

| Pillar | What it means in practice | What it forbids |
|---|---|---|
| **Freedom of role** | Every activity is available to every character; gear and skills express current intent | Hard classes, exclusive quest lines, role-gated content |
| **Tactile work** | Farming, crafting, mining and driving are manual, physical and readable | One-click "craft 50", instant travel, abstract menus replacing action |
| **A world that runs without you** | Crops grow, NPCs commute, markets drift, weather damages structures | Frozen instances, world state that only advances for the logged-in player |
| **Consequence** | Crime, debt, injury, reputation and land claims persist and follow the character | Free reset buttons, crime with no witnesses, damage with no cost |
| **Cooperation over competition** | Group efficiency comes from *different* work, not from stacking DPS | Mandatory PvP, loot stealing, shared-pool griefing |

### 1.4 Audience

- **Primary:** 18–40, life-sim and sandbox players who want Stardew/Animal Crossing comfort with the systems depth of RimWorld and the social texture of an MMO.
- **Secondary:** co-op groups of 2–4 who want a shared project (a homestead, a company, a town).
- **Tertiary:** systems tinkerers who enjoy logistics, markets and optimisation.

### 1.5 Session shapes the design must serve

| Session length | Must be satisfying |
|---|---|
| 15 min | Tend crops, run one delivery, craft one item, check the market |
| 60 min | A full day cycle: work shift, errand run, one dungeon room, sell haul |
| 3 h | Multi-day project: build a barn wing, clear a dungeon, fulfil a company contract |
| Weeks | Homestead expansion, company growth, mastery of a discipline, seasonal goals |

### 1.6 Tone and art direction

**Reference:** the painted storybook diorama supplied by the user on 2026-10-23 (cottage, garden rows, chibi farmer with watering can, church on the hill). That image is the style target; the flat pastel low-poly look of the current sample is **retired** and must not be used as the benchmark.

**One sentence:** a warm hand-painted storybook diorama you can walk into — lush, edible-looking gardens, soft golden light, chunky characters with huge hats, and so much small detail that every screen looks illustrated.

#### 1.6.1 The look

| Dimension | Target |
|---|---|
| **Rendering language** | Hand-painted albedo, stylised proportions, no outlines, no photoreal PBR. Value contrast and painted ambient occlusion do the shape work, not outlines. |
| **Camera** | 3/4 top-down diorama. Pitch 35–45°, FOV 38–42°, distance 12–16 m. Slight perspective, never orthographic-flat, so roofs and hillsides read. |
| **Character proportions** | 3.25 heads tall. Oversized head (0.5–0.55 m wide), stubby limbs, big hands and feet, huge hats. Faces painted, two dark eyes, blush cheeks, no lip sync. |
| **Vegetation** | Clustered painted foliage blobs, 8+ leaf variants, grass tufts, flower clusters in threes, vegetable rows with readable produce shapes (cabbage heads, carrot tops, pumpkins, turnips). |
| **Density** | Every screen has foreground, midground and background interest: pebbles, daisies, fence knots, lanterns, chimney smoke, hanging herbs, carts. Target ≈ 120 props per 32 m chunk. |
| **Weather/mood** | Golden-hour warmth as default; seasons repaint the palette rather than only swapping assets. |

#### 1.6.2 Palette (locked swatches)

| Use | Hex |
|---|---|
| Sky | `#BFD9E6` |
| Grass mid / light | `#7FA653` / `#A8C46B` |
| Soil | `#6B4A32` |
| Path / cream stone | `#DCC59A` |
| Stone / rock | `#B7AE9B` |
| Roof terracotta | `#C2683F` |
| Timber | `#8A5A3B` |
| Plaster / linen | `#F2E7CE` |
| Sunflower / hay | `#F2C230` |
| Pumpkin | `#E08A2B` |
| Cabbage | `#9DBE63` |
| Tomato / flower red | `#D4553F` |
| Water | `#5E9C9A` |
| Night sky | `#2C3A4E` |

Season variants shift hue ±8° and saturation ±10% rather than introducing new palettes.

#### 1.6.3 Lighting and post

- Directional sun `#FFE3B0` at 1.35–1.5 intensity, 48° elevation, soft PCF shadows, shadow strength 0.55–0.65.
- Ambient: sky `#A9C3D6` × warm ground bounce `#C9B08A` (gradient ambient).
- Baked/painted AO in the albedo plus SSAO at 0.35 intensity for contact shadows.
- Exponential fog tinted `#DDE8EE`, density 0.005–0.008, for depth layers and distant hills.
- Bloom threshold 1.05, intensity 0.2; ACES filmic tonemap with a warm LUT; vignette 0.12; **no** film grain, **no** chromatic aberration, **no** heavy DOF.
- Night: cool moonlight `#7E9BC4`, warm window/lantern pools, fireflies in the meadow; the world stays readable, never pitch black except in the Grotto (where the headlamp is the mechanic).

#### 1.6.4 Craft-specific material language

| Domain | Language |
|---|---|
| Farm / village | Painted plaster, terracotta, honey timber, linen, hand-painted flowers, moss on stone |
| Wilderness | Layered canopies, moss, ferns, dappled light, mushrooms, painted bark |
| Grotto | Cool desaturated rock, painted crystal glow, wet specular streaks, lamplight falloff |
| Tideflats | Wet sand, painted foam, driftwood, rope, salt stains |
| City | Same painterly hand, but cooler palette: asphalt with painted wear, brick, glass with painted reflections, neon as soft painted glow |

#### 1.6.5 Animation

- 12–24 fps feel on 60 fps playback: holds and snaps rather than smooth eases.
- Squash and stretch on steps, tool swings, harvest pops; plants bounce when picked; animals waddle.
- Idle breathing, hat bob, blinking; NPC gestures during dialogue.
- Everything readable at 12 m camera distance: exaggerate silhouettes, not detail.

#### 1.6.6 UI art

Painted paper and wood panels, cream `#F2E7CE` surfaces, soft brown shadows, rounded corners, hand-lettered display font (OFL/CC0), stamped icons. No flat material-design boxes, no pure white, no thin grey hairlines.

#### 1.6.7 Asset policy and provenance

- **Free assets only:** CC0 / CC-BY (Poly Haven, ambientCG, OpenGameArt, Sketchfab CC, Kenney for layout references), plus assets authored in free tools (Krita, Blender). No paid packs.
- **Style lock:** every imported asset is re-tinted to the palette and given the painted treatment; nothing enters the build in its raw photoreal state.
- **Provenance:** one row per asset in `Art/provenance.json` (source, licence, author, URL, modifications) — existing practice, enforced by a build check.
- **Scale:** 1 Unity unit = 1 m. Chibi character 1.25 m tall. Doors 2.0 m. Road lane 3.5 m. This keeps the diorama scale consistent even though characters are not human-proportioned.

#### 1.6.8 Technical art budget

| Budget | Target (1080p60, GTX 1660) |
|---|---|
| Visible triangles | ≤ 350 k |
| Draw calls | ≤ 900 (SRP batcher + GPU instancing) |
| Texture memory | ≤ 1.2 GB; 2K atlas per domain, 1K props |
| Materials | 1 per prop class; vertex-colour tint variations instead of new materials |
| Shadow casters | ≤ 120 within 60 m; baked for static architecture |
| Foliage | 3 LODs with crossfade; billboards past 45 m |
| UI overdraw | ≤ 2 full-screen layers |

#### 1.6.9 Art production plan (M1)

1. **Palette + lighting pass** — apply swatches, sun/ambient/fog/post to the existing sample. Acceptance: a farm screenshot matches the reference's warmth and depth within one value step.
2. **Atlas repaint** — replace the flat quadrant atlas with a hand-painted 2K atlas (grass, soil, path, stone, timber, plaster, roof, foliage ×8, produce ×6, cloth ×4). Acceptance: no visible tiling at 3 m; every surface reads as painted.
3. **Foliage system** — clustered leaf cards + tufts + flowers, instanced, LOD'd. Acceptance: canopy silhouettes match the reference's lumpy tree crowns.
4. **Prop density pass** — cottage dressing, garden rows with 6 produce types, fence knots, pebbles, lanterns, chimney smoke. Acceptance: reference-level busy-ness without frame drops.
5. **Character repaint** — 3.25-head farmer, huge straw hat, painted face, overalls with stitched detail; Ranger/Delver/Angler/Villager kits repainted to match.
6. **UI repaint** — paper/wood HUD, hand-lettered font, stamped icons.
7. **City language test** — one painted city block to prove the style survives asphalt and glass.

#### 1.6.10 First art pass — status (2026-10-23)

| M1 step | State | Where it lives |
|---|---|---|
| 1. Palette + lighting | **Done (Homestead)** | Locked swatches in `StorybookPalette`; sun 28°/1.55 + shadowless cool fill, trilight ambient, `#DDE8EE` fog 0.006, 40° FOV, 220 m far clip in `FarmBootstrap`; ACES + bloom 0.2/1.05 + vignette 0.12 + warm grade in `StorybookVolumeProfile.asset` |
| 2. Atlas repaint | **Partly** | The AI-painted atlas quadrants (plaster, terracotta, timber) are kept for architecture. Grass, soil, path, stone, foliage, water, cloth and produce are generated painted tiles (`PaintedSurface`, written to `Resources/Storybook/Painted` by `StorybookPaintPass`). |
| 3. Foliage system | **First pass** | 10-blob layered canopies with dark undersides and sunlit tops, bushes, grass tufts, daisies and flower clusters. No leaf cards, no LOD/billboard tier yet. |
| 4. Prop density | **Done (Homestead)** | Six distinct crops, garden tools, cottage dressing (bench, barrels, crates, woodpile, water butt, herbs, gate, ivy), market dressing (valance, back panel, cart, sacks), flower borders, seeded tuft/pebble scatter. |
| 5. Character repaint | **Proportions only** | 1.25 m / 3.25-head scale in `FarmerView`; the body is still the old primitive build, and the other five kit silhouettes are unchanged. |
| 6. UI repaint | **Not started** | HUD is hidden for review captures; the paper/wood repaint is still owed. |
| 7. City language test | **Not started** | — |

Known gaps after this pass: the village and the four wild regions still use the old geometry (new materials only), foliage is sphere-based rather than card-based, there is no night/season repaint, and crystals/water remain primitives.


---

## 2. World structure

### 2.1 The seamless map

One contiguous map, no loading screens between surface regions. Dungeons and large interiors are additively streamed sub-scenes behind short "door" transitions (≤ 1.5 s).

| Layer | Extent | Contents |
|---|---|---|
| **Homestead belt** | 1.2 × 1.2 km | Player farms, barns, workshops, wells, dirt roads |
| **Willowbrook Village** | 0.4 × 0.4 km | Shops, request board, clinic, school, inn, town hall |
| **Countryside** | 3 × 3 km ring | Fields, orchards, ranches, quarries, windmills, rivers |
| **Metropolis (New Hearth)** | 1.6 × 1.6 km | Downtown grid, 4 districts, transit, port, industrial edge |
| **Wilderness ring** | outer 2 km | Whisperwood, Sunken Grotto, Tideflats, highlands, ruins |
| **Underground** | instance graph | Caves, mines, crypts, bunkers, boss arenas |

Total surface: **6 × 6 km**, streamed in **64 m chunks** (see §14.2). The existing prototype's 12 m chunks are a sample-scale implementation; the production grid is larger because the city needs coarser cells and the wilderness needs finer prop density inside them.

### 2.2 Region identity matrix

| Region | Fantasy | Primary loop | Signature resource | Dominant hazard |
|---|---|---|---|---|
| Storybook Farm | Build something that is yours | Farming, animals, building | Seed stock, milk, wool | Weather, blight |
| Willowbrook | Belong to a community | Quests, trade, reputation | Contracts, recipes | Social (reputation) |
| New Hearth | Make it in the city | Careers, logistics, crime | Capital, electronics | Traffic, law |
| Whisperwood | Read the land | Foraging, hunting, tracking | Timber, herbs, pelts | Predators, disorientation |
| Sunken Grotto | Go where light does not | Mining, spelunking, secrets | Ore, crystal, relics | Collapse, darkness, gas |
| Tideflats | Work with water | Fishing, salvage, sailing | Fish, salvage, salt | Tide, storms |
| Golden Meadow | Slow down | Foraging, beekeeping, leisure | Honey, flowers, dyes | Heat, hayfire |
| Highlands **[planned]** | Earn altitude | Herding, climbing, wind power | Stone, wool, wind | Cold, falls |
| Ruins **[planned]** | Read the past | Archaeology, salvage, danger | Relics, schematics | Traps, hostiles |

Each region owns **one signature mechanic**, **one signature resource** and **one signature hazard**. The signature mechanic is what a player comes for; the resource is what the economy trades; the hazard is what makes gear meaningful.

### 2.3 Region transitions and the character context

**[exists, sample]** Crossing a boundary swaps the avatar's role kit and HUD mode. **[planned]** In production this becomes **Context Loadout**:

- Each region declares a **recommended loadout profile** (insulation, tool slots, footwear, light source).
- On first entry the game offers a one-click **"dress for the region"** preset from owned items; declining is always allowed.
- The HUD shows the active profile and any mismatched slots (e.g. "No headlamp — cave visibility reduced").
- Region entry is a *soft* gate: you can enter the Grotto in overalls, you will simply be cold, blind and slow.

This preserves the sample's "you become the region's character" feel without a class system.

### 2.4 Seamless streaming rules

| Rule | Value |
|---|---|
| Chunk size | 64 m (surface), 32 m (dense city blocks), 16 m (interiors) |
| Load radius | 3 chunks (192 m) gameplay, 5 chunks (320 m) low-LOD |
| LOD tiers | L0 full props, L1 merged static, L2 impostor/terrain only |
| Budget | ≤ 4 ms main-thread streaming per frame; uploads on worker threads |
| Prefetch | Along velocity axis + 1 chunk in travel direction |
| Determinism | All generated content derives from `worldSeed + chunkKey` (existing hash in `WorldGen`) |
| Persistence | Authored/buildable objects stored as records, not baked into chunks |

---

## 3. Environmental simulation

### 3.1 Time

| Parameter | Default | Server-config |
|---|---|---|
| Full day | 96 real minutes | 48–240 |
| Game hour per real minute | 0.25 h | configurable |
| Night | 22:00–06:00 | fixed |
| Sleep | Player sleep advances to 06:00 of the next day; needs tick in fast-forward | |
| Season | 28 game days | 14–56 |

The server owns the clock; clients interpolate. Sleeping is a *server transaction*: it validates that the player is in a bed, not in combat, not wanted by police, then advances that player's need state and applies overnight crop/animal simulation for their owned plots.

### 3.2 Weather model

Weather is a **server-side Markov chain** per region cluster, seeded per season.

| State | Transition weight (spring) | Effects |
|---|---|---|
| Clear | 0.45 | Baseline |
| Overcast | 0.20 | −5% solar (wind power), +5% fishing |
| Rain | 0.20 | Crops +30% water, traction −25%, NPC indoor bias +60% |
| Downpour | 0.07 | Rivers rise, roads flood at low elevation, traction −45%, visibility −30% |
| Fog | 0.05 | Visibility 40 m, AI detection −40%, driving speed −30% |
| Storm | 0.03 | Lightning damage to ungrounded structures, flights/traffic halted |
| Snow (winter) | 0.35 in winter | Traction −50%, crops dormant, heating demand +100% |
| Blizzard (winter) | 0.05 | Visibility 15 m, exposure damage outside shelter, roads close |
| Heatwave (summer) | 0.08 | Water needs +50%, crop stress, tyre wear +20% |

Weather is announced 1 in-game hour ahead through radio, forecast board and NPC chatter. **Forecast accuracy** is 80% at 1 hour, 55% at 6 hours, 30% at 24 hours — enough to plan, never enough to be certain.

### 3.3 Seasons

| Season | Farming | Foraging | City | Wilderness |
|---|---|---|---|---|
| Spring | Planting, lambing | Herbs, mushrooms | Rain traffic, hiring fairs | Predator cubs, flooded caves |
| Summer | Peak growth, irrigation | Berries, honey | Tourism, festivals | Heat, fire risk, dry wells |
| Autumn | Harvest, preservation | Nuts, game | Back-to-school, retail peak | Rutting beasts, fog |
| Winter | Greenhouse only, animals indoors | Almost none | Snow clearance contracts, heating demand | Blizzards, wolves in packs, ice fishing |

Season change triggers: crop stage transition, market supply shift, NPC wardrobe and schedule change, region decoration swap, festival calendar.

### 3.4 Ecology

Each wilderness chunk carries an **ecological budget**: vegetation mass, herbivore count, predator count. Predators hunt herbivores; herbivores graze vegetation; harvesting reduces vegetation and pushes herbivores to migrate. Over-hunting predators causes herbivore bloom and crop raiding near farms — a real, visible consequence chain.

```
vegetation(t+1) = vegetation + growthRate * (1 - vegetation/capacity) - grazing
herbivores(t+1) = herbivores + birthRate*herbivores*(1 - herbivores/K(vegetation)) - predation - hunted
predators(t+1)  = predators + birthRate*predators*(1 - predators/K(herbivores)) - starved - hunted
```

Rates are tuned per biome; the sim runs at 1 Hz on the server for loaded chunks and at 0.1 Hz for unloaded ones (coarse step), so the wilderness changes over a play session without costing full simulation everywhere.

### 3.5 NPC daily routines

Every named NPC has a **schedule**: a list of `(startHour, locationId, activity, needsSatisfied)`. Schedules are data, not code, and they respond to weather and events.

Example: **Mara the blacksmith**

| Time | Location | Activity |
|---|---|---|
| 06:00 | Home | Breakfast, hygiene |
| 07:30 | Forge | Unlock shop, restock |
| 12:00 | Inn | Lunch, social |
| 13:00 | Forge | Crafting work |
| 18:00 | Market | Buy supplies |
| 20:00 | Inn / home | Social / family |
| 22:30 | Home | Sleep |

Schedule interruption rules: rain pushes outdoor activities indoors; festivals override the whole day; emergencies (fire, crime, storm damage) override with priority. If an NPC cannot reach a location (road blocked), they reroute and, failing that, skip to the next block and log a "frustrated" state that affects dialogue.

### 3.6 Simulation tiers (heavy simulation, bounded cost)

| Tier | Simulated at | Contents |
|---|---|---|
| **Hot** | 10 Hz | Players, animals near players, vehicles, projectiles, active combat |
| **Warm** | 1 Hz | NPCs and ecology in loaded chunks, crop growth, weather effects |
| **Cool** | 0.1 Hz | Unloaded-but-relevant chunks, NPC commuting between chunks |
| **Cold** | On demand | Offline homestead production, market settlement, contracts |
| **Frozen** | Never | Untouched wilderness beyond play radius until first visit |

This is the budget that makes "heavy simulation" affordable: cost scales with *attention*, not with map size.

---

## 4. Character simulation

### 4.1 Attributes and needs

| Stat | Range | Decay / regen | Failure state |
|---|---|---|---|
| Health | 0–100 | Damage only; 0.05/s regen when fed and rested | Death → clinic respawn, item loss rules |
| Stamina | 0–100 | −(action cost); +4/s idle, +8/s sitting, +12/s sleeping | Actions blocked; forced slow walk |
| Hunger | 0–100 | −0.09/min awake (−0.12 in cold, −0.15 at sprint) | 0 → starvation damage 0.5/s |
| Thirst | 0–100 | −0.13/min | 0 → dehydration damage 0.8/s |
| Fatigue | 0–100 | −0.08/min awake; −0.15 sprinting; −0.03 mining | 0 → micro-sleeps (2 s blackout), −30% XP |
| Hygiene | 0–100 | −0.02/min; −0.4 per dirty job | <20 → social penalty, NPC refusal |
| Temperature | 28–42 °C body | Driven by insulation, weather, shelter, wetness | <35 hypothermia; >39 heatstroke |
| Weight | 0–limit kg | Inventory + carried items | >100% → no sprint, −40% speed |
| Toxicity | 0–100 | Food poisoning, gas, bad water | >60 → vomiting loop, stat drain |

Timings are tuned so a **full need cycle is roughly one in-game day**: hunger empty after ~18 h, thirst after ~12 h, fatigue after ~20 h, hygiene degrading over two days. A player who eats, drinks and sleeps twice per session never sees a failure state; one who ignores them does.

### 4.2 Temperature model

```
insulation = Σ clothing.insulation − wetnessPenalty
comfort    = 22 + insulation*0.8 − windChill − wetness*3
bodyTemp'  = bodyTemp + (comfort − bodyTemp) * 0.02  per second
```

- Below 35 °C: shivering (stamina drain ×2), −25% fine-motor accuracy (crafting).
- Above 39 °C: blurred HUD, −30% stamina regen.
- Shelter reduces windChill by 80%; a lit fire adds +8 comfort in a 4 m radius.

### 4.3 Injury and medicine

Injuries are **typed, located and staged**, not a single health bar.

| Injury | Cause | Effect | Treatment | Heal time |
|---|---|---|---|---|
| Bruise | Blunt hit | −5% action speed (limb) | Rest, ice | 1 day |
| Laceration | Blade/claw | Bleeding 0.4/s | Bandage → stop bleed; stitches → 2× heal | 2 days |
| Fracture | Fall > 4 m, heavy hit | Limb unusable, −60% speed | Splint (field) → cast (clinic) | 7 days / 3 days |
| Concussion | Head hit | Blurred vision, −40% XP | Rest in dark, no screens | 3 days |
| Infection | Untreated wound | Fever, −0.1 health/s | Antibiotics | 2 days |
| Poisoning | Bad food, gas | Vomiting, stat drain | Charcoal, antitoxin | 1 day |
| Burn | Fire, steam | Continuous damage until cooled | Cool water, salve, bandage | 4 days |
| Exhaustion collapse | Fatigue 0 + sprint | Forced sleep 30 s | Sleep, food | Immediate |

**Medical items are craftable** (bandage ← cloth; splint ← wood + cloth; salve ← herb + fat) and **purchasable** at the clinic at a markup. Field medicine is worse than clinic medicine: a splint lets you walk out, a cast actually fixes the leg.

### 4.4 Interiors

Every enterable building has an interior cell with:

- **Doors** with lock states (open, locked, owned, broken).
- **Containers** (fridge, cupboard, chest, vehicle trunk) with capacity, temperature and spoilage rules.
- **Appliances** (stove, sink, shower, washing machine, TV, computer, bed) that satisfy needs or host minigames.
- **Light switches**, window states, and heating that affects the temperature model.
- **Ownership**: trespassing in an owned interior is a crime when witnessed.

**Interactive object contract** (server-authoritative):

```
Interact(objectId, interactionId, args) → Result
  validate: distance ≤ 2.5m, object exists, player allowed (ownership/lock)
  apply:    atomic state change + need change + inventory change
  persist:  before broadcast
  broadcast: to interest set only
```

Beds save the character and advance time; **saving is a server commit**, not a client file write, so co-op players cannot desync by sleeping.

### 4.5 Careers

Careers are **contracts with a schedule**, not classes. A player can hold one active career contract and any number of freelance jobs.

| Track | Example roles | Core loop | Pay model |
|---|---|---|---|
| Agriculture | Farmhand, rancher, agronomist | Tend plots/animals, hit quality quotas | Per unit + bonus for grade |
| Trades | Miner, logger, mechanic, builder | Extract, repair, construct | Per unit + contract completion |
| Logistics | Courier, trucker, forklift operator | Move cargo between nodes on time | Distance × weight × urgency |
| Service | Cook, bartender, cleaner | Serve NPCs, keep hygiene/quality up | Hourly + tips |
| Office | Data clerk, trader, developer | Terminal minigames, reports, deals | Salary + performance bonus |
| Public | Ranger, medic, firefighter | Respond to world events | Stipend + outcome bonus |
| Enterprise | Company founder/manager | Hire players/NPCs, own land, set prices | Profit, risk of loss |

**Office minigames** are short, skill-based and skippable with a penalty:

- *Data management*: sort/verify records against rules under time pressure.
- *Trading*: read a price chart, place buy/sell within a volatility window; profit is real in-game currency at a capped daily rate.
- *Software dev*: assemble a small logic graph that must satisfy test cases; better solutions pay more.

Office work pays **more per hour but yields no materials and no skill in physical disciplines** — the explicit trade-off that keeps city careers from trivialising the farm.

### 4.6 Reputation and social state

Per region and per faction:

- **Reputation** −100…+100. Affects prices (±15%), quest access, NPC greeting, service speed.
- **Notoriety** 0–100 (criminal). Affects police attention and some black-market access.
- **Trust** per NPC 0–100. Unlocks personal quests, discounts, and schedule hints.
- **Hygiene and outfit** modify first impressions: entering a shop filthy and bloodied lowers service quality and can trigger refusal.

---

## 5. Vehicles, logistics and transport

### 5.1 Fleet

| Class | Seats | Cargo | Speed | Fuel | Cost | Notes |
|---|---|---|---|---|---|---|
| Bicycle | 1 | 15 kg | 6 m/s | Stamina | 120 | Silent, no licence, fits alleys |
| Scooter | 1 | 25 kg | 12 m/s | 2.5 L/100 km | 900 | Nimble, low protection |
| Pickup | 2 | 900 kg bed | 22 m/s | 9 L/100 km | 12 000 | Workhorse, modular bed |
| Van | 3 | 1 400 kg | 19 m/s | 11 L/100 km | 18 000 | Courier favourite |
| SUV | 5 | 500 kg | 24 m/s | 12 L/100 km | 26 000 | Passenger comfort, towing |
| Truck | 2 | 6 000 kg | 16 m/s | 22 L/100 km | 55 000 | Company logistics |
| Tractor | 1 | 1 200 kg + implements | 9 m/s | 14 L/100 km | 30 000 | Field work, towing |
| Boat | 4 | 700 kg | 14 kn | 18 L/h | 40 000 | Tideflats access, fishing |
| Horse | 1 | 60 kg saddlebags | 11 m/s | Feed/water | 6 000 | Off-road, bonds with player |

### 5.2 Vehicle simulation

Not a full rigid-body sim; a **four-wheel raycast model** with arcade tuning:

```
engineForce = throttle * torqueCurve(rpm) * gearRatio * efficiency(wear)
drag        = 0.5 * airDensity * Cd * A * v²
rollResist  = Crr * mass * g
traction    = friction(weather, tyre) * normalForce
slip        = clamp((lateralSpeed - gripLimit) / gripLimit, -1, 1)
```

- **Fuel**: consumption scales with throttle² and load; empty tank stalls the engine.
- **Wear**: engine wear per 1 000 km, tyre wear per 500 km, brake wear per 300 hard brakes. Wear modifies torque, grip and stopping distance.
- **Damage**: impacts above 4 m/s cause panel damage, above 9 m/s can disable steering; repairs need parts and a garage bay.
- **Towing**: tractors and trucks tow trailers; a trailer changes mass, braking and turn radius.
- **Traffic**: city traffic lights, lane following, NPC pedestrians with right-of-way; hitting a pedestrian is a crime and a reputation event.

### 5.3 Cargo and logistics

Cargo is **volumetric and weighted**:

```
slotCount = vehicle.cargoSlots           // e.g. pickup: 12 slots
weightCap = vehicle.cargoKg              // e.g. pickup: 900 kg
itemLoad  = ceil(item.volume / slotVolume)
overload  = totalWeight > weightCap      // → speed −25%, suspension damage
```

Loading is physical: crates must be carried from a pallet to the bed (or bulk-loaded with a forklift at the depot). Cargo can be **secured** (straps) or left loose; loose cargo shifts on hard turns (handling penalty) and can fall out at speed.

**Delivery contracts** specify item, quantity, destination, deadline and condition (e.g. "eggs, undamaged, within 2 in-game hours"). Late or damaged deliveries pay pro-rata; repeated failures end the contract and cost reputation.

---

## 6. Gathering, crafting and quality

### 6.1 Resource nodes

| Node | Tool | Yield | Respawn | Grade effect |
|---|---|---|---|---|
| Soil plot | Hoe | Crop slot | Immediate | Soil quality affects yield |
| Tree | Axe | Logs ×2–4 | 3 in-game days | Tree age affects log grade |
| Ore vein | Pickaxe | Ore ×1–3 | 2 days | Depth affects purity |
| Crystal cluster | Pickaxe (fine) | Crystal ×1 | 5 days | Light level affects clarity |
| Herb patch | Hand / sickle | Herb ×2 | 1 day | Season affects potency |
| Fishing spot | Rod | Fish ×1 | 20 min | Water quality affects size |
| Salvage wreck | Crowbar | Parts ×1–2 | 4 days | Tide state affects access |
| Animal | Bow / rifle | Meat, pelt | Population-limited | Shot placement affects pelt grade |

### 6.2 Manual crafting

Crafting is a **minigame with a skill check at each stage**, not a progress bar.

**Blacksmithing (blade)**

1. **Heat** — hold the billet in the forge; temperature must stay in the 900–1100 °C band. Overshoot burns carbon (quality −), undershoot prevents shaping.
2. **Hammer** — timed strikes on a moving hotspot; each strike moves the hotspot and adds shape progress. Precision = distance from centre.
3. **Quench** — choose oil/water/brine; wrong medium adds a temper flaw (durability −20%).
4. **Grind** — a rhythmic alignment bar; keeps the edge angle within tolerance.

```
quality = clamp(0.40*precisionAvg + 0.20*heatScore + 0.15*quenchScore +
                0.15*materialPurity + 0.10*toolCondition, 0, 1)
```

**Other crafts** follow the same four-stage grammar with different verbs: cooking (sear, season, plate), sewing (cut, stitch, fit), carpentry (measure, saw, join), mechanics (diagnose, disassemble, reassemble, torque).

### 6.3 Quality grades

| Grade | Score | Durability | Performance | Market multiplier |
|---|---|---|---|---|
| Poor | < 0.35 | 0.6× | −15% | 0.6× |
| Common | 0.35–0.6 | 1.0× | baseline | 1.0× |
| Fine | 0.6–0.8 | 1.4× | +10% | 1.8× |
| Rare | 0.8–0.92 | 1.9× | +22% + 1 trait | 3.2× |
| Masterwork | > 0.92 | 2.5× | +35% + 2 traits | 6.0× |

Traits are drawn from a per-recipe pool (e.g. *Keen* +5% crit, *Balanced* +10% swing speed, *Deep Draw* +8% ore yield). Masterwork items carry the crafter's name and appear in the market with that provenance.

### 6.4 Durability and repair

```
durability -= baseWear * actionIntensity / (1 + toolSkill*0.01)
repairCost  = (1 - durabilityFraction) * itemValue * 0.45
```

Repair restores up to 90% of max durability and reduces max durability by 5% per repair — old tools die. This keeps the crafting economy alive without punishing casual players.

### 6.5 Recipe knowledge

Recipes are **learned, not unlocked by level**:

- **Discovery:** experiment with plausible combinations at a workbench (validates against a hidden recipe graph).
- **Teaching:** NPC apprenticeship, quest rewards, schematics in ruins.
- **Reverse engineering:** disassemble an item at sufficient skill to learn its recipe at −10% quality ceiling until practised.

---

## 7. Outfits and loadouts

Clothing is **functional first**. Every garment has physical properties; appearance follows.

### 7.1 Slots

`Head · Torso (inner) · Torso (outer) · Hands · Legs · Feet · Back · Accessory ×2 · Tool (main) · Tool (off) · Consumable ×4`

### 7.2 Properties

| Property | Effect |
|---|---|
| Insulation | Temperature model comfort |
| Waterproof | Wetness gain rate |
| Armor (impact / cut / pierce) | Damage reduction per type |
| Weight | Carry weight, stamina drain |
| Mobility | Sprint speed, dodge distance |
| Stealth | NPC detection radius |
| Storage | Extra inventory slots |
| Specialty | Farming stamina −15%, mining yield +10%, etc. |

### 7.3 Archetype loadouts

| Loadout | Pieces | Strengths | Costs |
|---|---|---|---|
| **Farmer** | Overalls, sun hat, boots, work gloves | −20% stamina on till/plant/harvest, +1 crop yield chance | No armor, no headlamp |
| **Ranger** | Hooded cloak, leather vest, soft boots, quiver | −30% animal detection, +20% tracking range, +15% bow draw | Light armor only |
| **Delver** | Helmet lamp, padded jacket, reinforced boots, tool belt | +120% cave visibility, +15 kg capacity, +10% ore | Heavy, noisy |
| **Angler** | Wide hat, oilskin coat, waders | Immune to wetness penalty, +20% fishing window | Slow in water |
| **Knight** | Plate, chainmail, great helm, shield | 60% impact reduction, poise 80 | −25% speed, −40% stamina regen |
| **City professional** | Suit, coat, dress shoes | +15% office pay, NPC respect | No utility, poor weather |
| **Courier** | Jacket, cap, gloves, satchel | +2 cargo slots, +10% delivery speed | Light protection |

### 7.4 Wardrobe and cosmetics

Cosmetic skins override appearance only, never stats. Dyes are crafted from region-specific pigments (meadow flowers, grotto crystal dust, tideflat shells) and are tradeable — a genuine player-driven cosmetic economy.

---

## 8. Combat, crime and danger

### 8.1 Combat model

Third-person, stamina-driven, directional. Light and heavy attacks, block, parry, dodge, kick, and a context grapple. No lock-on requirement, but soft aim assist for ranged.

```
damage = weaponBase * skillMultiplier * qualityMultiplier *
         zoneMultiplier * (1 - armorReduction) * random(0.9, 1.1)

armorReduction = armorValue / (armorValue + 100)   // 50 armor = 33% reduction
```

| Zone | Multiplier |
|---|---|
| Head | 1.75× |
| Torso | 1.0× |
| Limbs | 0.7× (and injury chance) |
| Back (unaware) | 2.0× |

**Poise** breaks guard: heavy hits fill a poise meter; at 100 the target staggers for 1.2 s. Plate armor has high poise but poor stamina economy.

**Stamina economy** is the real skill: attacking, blocking and dodging all cost; a player who spams dies tired.

### 8.2 Enemy archetypes

| Archetype | Behaviour | Threat | Counter |
|---|---|---|---|
| Beast (wolf, boar, bear) | Pack/flank/charge | Physical, knockdown | Spear wall, terrain |
| Scavenger (human) | Ranged harass, retreat | Chip damage, theft | Close fast, cut escape |
| Outlaw band | Roles (bruiser, archer, leader) | Coordinated | Focus leader, break morale |
| Construct (ruins) | Slow, armored, area attacks | High armor | Blunt, joints, lightning |
| Cave horror | Ambush in dark, fear aura | Burst | Light, fire, group |
| Boss | Phased, telegraphed, mechanics | Coordination | See §8.5 |

### 8.3 Spawn director

Encounters are **directed**, not random noise:

- Each region has a threat budget that refills over time and is spent on spawns near but not on top of players (minimum 40 m).
- Budget scales with group size and average gear score, capped so a solo player is never swarmed by group content.
- Repeated farming of one spot raises local "hunt pressure", which increases spawns briefly then suppresses them (diminishing returns that push players to move).

### 8.4 Crime and law

| Crime | Heat | Fine | Witness requirement |
|---|---|---|---|
| Trespass | 5 | 50 | Owner/NPC sees you |
| Theft | 15 | item value × 2 | Witness or camera |
| Assault | 25 | 400 | Witness |
| Vehicle theft | 30 | 1 200 | Alarm triggers police |
| Reckless driving | 10 | 250 | Traffic camera |
| Murder | 60 | 5 000 + jail | Witness/camera |

```
heat decays 1/min when unseen; wanted level = floor(heat/20) capped at 5
police response: level 1–2 patrol car, 3–4 two units + roadblocks,
                 5 armed response + helicopter
```

Surrender or capture leads to a **jail sentence** (real-time minutes = fine unpaid / 20, capped 30 min) with a cell interaction loop (work detail reduces time, bribe is a crime, escape is possible and escalates). Jail is not a dead end; it is content.

### 8.5 Dungeons and world bosses

Dungeons are **fixed layouts with seeded variation** (rooms authored, loot/enemies seeded). Each has:

- A **key mechanic** (light and gas in the Grotto; tide timing in the coastal caves; collapsing floors in the ruins).
- **Shortcut unlocks** so groups can resume without full clears.
- **A boss with phases and role demands.**

**Example boss — The Tidewarden** (coastal dungeon, 4 players)

| Phase | Trigger | Mechanics |
|---|---|---|
| 1 — Rising Water | 100–70% HP | Arena floods on a 45 s cycle; players must reach high ground; two players hold valves to slow the flood |
| 2 — The Warden Wakes | 70–40% | Adds spawn from side tunnels; a *Delver* must break crystal chains to stop reinforcements |
| 3 — Undertow | 40–0% | Boss drags players inward; a *Knight* anchors with a shield wall while ranged players break tentacle nodes |
| Enrage | 8 min | Water level no longer falls; DPS check |

Boss loot uses **personal loot + shared materials**: everyone gets a personal roll, the group shares a guaranteed rare material pool. No loot stealing, no master-looter drama.

---

## 9. Multiplayer, persistence and voice

### 9.1 Server topology

| Layer | Responsibility |
|---|---|
| **Gateway** | Auth, session, rate limits, TLS termination for voice signalling |
| **World shard** | Authoritative simulation for one 6×6 km map, ~120 players, 10 Hz tick |
| **Region workers** | Optional split of hot regions (city, dungeon instances) into processes |
| **Persistence** | Transactional store for characters, homesteads, companies, market, world deltas |
| **Voice relay** | SFU for spatial audio rooms, positional metadata only |
| **Directory** | Shard list, population, join tokens |

Shards are independent worlds with their own economy. Cross-shard transfer is **character-only** (with a wealth cap) so economies cannot be arbitraged instantly.

### 9.2 Authority and netcode budgets

| System | Authority | Tick | Notes |
|---|---|---|---|
| Movement | Server, client prediction | 10 Hz | Existing command/receipt model extends to it |
| Actions (use, craft, gather) | Server | On request | Command-id dedupe (already implemented) |
| Combat | Server rolls, client animation | 20 Hz for combat ticks | No client hit registration |
| Vehicles | Client physics, server validation | 10 Hz | Server checks speed/position plausibility |
| NPCs | Server | 1 Hz decisions, interpolation on client | |
| Economy | Server | Event-driven | Prices recomputed on settlement |
| Voice | Peer/SFU audio, server position | 10 Hz position | Server never stores audio |

Bandwidth target: **≤ 40 kbit/s per player** at 120 players with interest management (150 m radius, 64 m for far LOD updates).

### 9.3 Homesteads, land and companies

- **Land claim**: a homestead plot is a lease (in-game currency, renewable) with a build volume. Claims cannot overlap; disputes resolve by first-claim + upkeep.
- **Permissions**: owner, co-owner, worker, visitor. Each controls doors, containers, machines and build rights.
- **Companies**: player-founded legal entities with a treasury, roles, contracts and (optionally) NPC employees. Companies can own land, vehicles and shops.
- **Shared homesteads**: co-op groups share a claim; production (crops, animals) is attributed to the plot, not the player, so anyone with worker rights can tend it. Attribution for XP/coins is per action.
- **Offline production**: while offline, crops grow, animals produce, machines finish — settled on login with a cap (e.g. 24 in-game hours) so absence is not punished or exploitable.

### 9.4 Proximity voice

| Property | Design |
|---|---|
| Codec | Opus, 32 kbit/s mono, 20 ms frames, VAD + FEC |
| Transport | WebRTC (UDP), SFU relay, per-room keys |
| Range | 2 m whisper … 25 m shout; rolloff curve ≈ inverse-square with a 1.5 m near field |
| Occlusion | 3 raycasts (head, chest, feet) against walls; each blocked ray adds 6 dB attenuation and a 900 Hz low-pass |
| Environment | Cave/indoor reverb presets; outdoor air absorption |
| Channels | Proximity, party (radio), emergency (all nearby), mute/block per player |
| Safety | Push-to-talk default, per-player mute, voice reporting, no always-on recording, server keeps positions only |

**HUD voice visualiser**: a ring per speaking player around the crosshair direction — radius = distance, brightness = loudness, dashed arc = wall between you.

### 9.5 Moderation and anti-cheat

- Server-side validation of every item, currency and position transition; clients never send final values.
- Rate limits per command type; anomaly detection on wealth and item creation.
- Report → review queue with server-side replay of the last 60 s of positions/actions.
- Bans are account-level with an appeals path; voice bans are separate from game bans.

---

## 10. Core gameplay loop architecture

### 10.1 Three nested loops

```
            ┌──────────────── DAILY ROUTINE (real day) ────────────────┐
            │  wake → needs → work shift → errands → social → sleep   │
            └───────────────┬──────────────────────────┬──────────────┘
                            │                          │
                 ECONOMIC LOOP (hours–days)     EXPLORATION / COMBAT (minutes–weeks)
                 produce → haul → sell/build      scout → delve → fight → loot
                            │                          │
                            └────── PROGRESSION (weeks) ┘
                            skill, reputation, land, company
```

### 10.2 Daily routine loop (target: 20–35 real minutes per day cycle)

| Beat | Typical time | Player decisions | Reward |
|---|---|---|---|
| **Wake / needs** | 2–4 min | Eat, wash, dress for the day's weather and plan | Removes debuffs, sets insulation/loadout |
| **Tend** | 4–8 min | Water, weed, feed animals, repair fences | Crop progress, animal products, small XP |
| **Work shift** | 8–15 min | Career contract or freelance job | Coins, reputation, discipline XP |
| **Errand / social** | 3–8 min | Shop, quest board, talk, deliver | Recipes, quests, trust |
| **Optional expedition** | 15–40 min | Cave, city, coast | Materials, relics, combat XP |
| **Close out** | 2–4 min | Sell haul, store goods, plan tomorrow, sleep | Market price, saved state |

Rules that keep it from becoming a chore:
- **No daily punishment.** Missed watering slows growth, it does not kill the crop. Missed animal care lowers mood, not death.
- **Needs are a rhythm, not a threat.** Two meals and one sleep per day are enough; the failure states only appear if the player ignores them for a full cycle.
- **The day can be skipped.** Sleeping early is always allowed and always beneficial (stamina reset, overnight production).

### 10.3 Economic loop (target: 1–3 days per cycle)

```
Gather/raw → process (craft, cook, refine) → move (haul) → sell (market/contract/player)
     ↑                                                                       │
     └──────────────── invest (tools, land, vehicles, upgrades) ←───────────┘
```

Each step has a **choice with a trade-off**:

| Step | Decision | Trade-off |
|---|---|---|
| Gather | Which node, which tool, how long | Time vs. quality; tool wear |
| Process | Sell raw or craft finished | Immediate small profit vs. delayed bigger profit |
| Move | Own vehicle, contract haulier, or player courier | Cost vs. risk vs. time |
| Sell | Local stall, city market, player order, contract | Price vs. speed vs. reputation |
| Invest | Tool, vehicle, land, recipe, employee | Short-term liquidity vs. long-term throughput |

**Profit identity** (used to keep the economy honest):

```
profit = revenue − (seed + feed + fuel + repairs + fees + wages)
revenue = Σ (units × price × qualityMultiplier × reputationMultiplier)
```

No single step may exceed ~35% of the total value chain; if it does, players skip the rest of the game. This is the first tuning check on every new item.

### 10.4 Exploration and combat loop (target: 10–40 minute runs)

```
Prepare (loadout, food, light, ammo) → Travel (route, weather, risk)
   → Scout (read the space, find the seam) → Engage (fight or avoid)
   → Loot (weights, encumbrance) → Extract (shortcut, haul back) → Bank
```

- **Risk is carried, not rolled.** The loot is in your bag; dying drops a percentage of it. This makes extraction decisions real.
- **Preparation is content.** A cave run that fails because you forgot the headlamp teaches more than one that fails because of a dice roll.
- **Combat is optional in most spaces.** Stealth, terrain and daylight are valid answers; only bosses and lairs demand a fight.
- **Every dungeon has a reason to return**: rotating contracts, rare node respawns, shortcuts, story beats.

### 10.5 Loop cross-feeding (why all three exist)

| From → To | Mechanism |
|---|---|
| Daily → Economic | Work shifts produce goods and reputation that unlock better prices |
| Economic → Exploration | Money buys gear, vehicles and supplies needed for deep runs |
| Exploration → Daily | Materials and relics improve tools, home and town services |
| Daily → Social | Neighbours, shopkeepers, co-op partners become contacts and quest givers |
| Social → All | Companies pool capital, land and labour; group projects need every loop |

### 10.6 First 60 minutes (onboarding spine)

| Minute | Beat | Teach |
|---|---|---|
| 0–3 | Wake in the cottage, storm damage outside | Movement, camera, interaction |
| 3–8 | Fix the fence, water three beds | Needs, tools, stamina |
| 8–15 | Harvest, carry to the stall, first sale | Inventory, weight, market |
| 15–25 | Walk to Willowbrook, meet Mara, take a request | NPCs, quests, reputation |
| 25–35 | Buy a better hoe, clear a second plot | Economy, crafting, progression |
| 35–45 | First night: lanterns, cooking, sleep | Day cycle, sleep, save |
| 45–60 | Choice: help the courier (city) or follow tracks (wood) | Two divergent loops, no lock-in |

The first hour never shows a stat screen the player has not already used.

---

## 11. User interface and HUD

### 11.1 Principles

1. **The world is the interface.** Prompts appear on objects, not in menus.
2. **Two numbers at a time.** The HUD shows only what is decision-relevant right now; everything else is one radial press away.
3. **Painted, not printed.** Paper/wood panels, warm palette, hand-lettered type.
4. **No fail-silent states.** Every blocked action says why (distance, stamina, weight, permission, tool).
5. **Controller, keyboard and touch are equal citizens.** Same actions, same layout logic.

### 11.2 HUD layout (1080p reference)

```
┌──────────────────────────────────────────────────────────────────────┐
│ [region · role]        [time 06:42 · ☀ 12°C]        [coins 1 240]    │
│ [objective line]                                  [wanted ★★☆☆☆]    │
│                                                                      │
│                                                        ◉ voice rings │
│                     (reticle / interaction)                          │
│                                                                      │
│ [needs: 🍗 72  💧 58  😴 81  🧼 44]        [cargo ▮▮▮▮▯▯ 62/90 kg]   │
│ [stamina bar]                              [vehicle: fuel ▮▮▮▯ 42 L]  │
│ [hotbar 1–4]                                     [prompt: E · Plant] │
└──────────────────────────────────────────────────────────────────────┘
```

| Element | Placement | Rules |
|---|---|---|
| Region · role chip | top-left | Changes only on region entry; shows character name |
| Objective line | under chip | One line, max 60 chars; hides after 8 s unless pinned |
| Clock + weather + temperature | top-centre | Temperature is felt temperature, not air |
| Coins | top-right | Always visible; brief pulse on change |
| Wanted stars | under coins | Only when heat > 0; decays visibly |
| Needs strip | bottom-left | Four icons: hunger, thirst, fatigue, hygiene; red only below 20 |
| Stamina bar | under needs | Thin, contextual; expands in combat |
| Hotbar | bottom-centre | 4 slots: tool, consumable, placeable, free |
| Interaction prompt | bottom-right | Verb + object + keybind; becomes a wheel when multiple |
| Cargo meter | bottom-right above prompt | Weight and slot usage; turns amber at 90%, red at 100% |
| Vehicle block | replaces cargo when driving | Fuel, wear, speed, gear |
| Voice rings | around reticle | See §11.4 |

### 11.3 Cargo weight meter (explicit spec)

- A **segmented bar**: 10 segments, each = 10% of capacity.
- Under the bar: `kg used / kg cap` and, if a vehicle is open, `vehicle slots used / slots`.
- Colour: cream < 70%, amber 70–90%, red > 90%.
- At > 100%: the bar flashes once, a weight icon appears next to the stamina bar, and sprint is disabled — with the reason shown, not just the effect.
- Hovering the meter (or holding the inventory button) expands to a per-container breakdown: pockets, backpack, hands, vehicle.

### 11.4 Proximity voice visualiser (explicit spec)

| Cue | Meaning |
|---|---|
| Ring at reticle, radius by distance | One per speaking player, in the direction of their voice |
| Ring brightness | Loudness (RMS), smoothed 150 ms |
| Dashed arc | A wall is between you (occlusion) |
| Filled wedge | Party-radio channel, not proximity |
| Small name tag on ring | Speaker identity, only if you have met them |
| Muted icon | Player you blocked; ring never appears |

Rings appear only while someone speaks, fade over 400 ms, and never stack more than four; extra speakers collapse into a “+2” counter.

### 11.5 Screens

| Screen | Content | Access |
|---|---|---|
| Inventory | Grid + weight, containers side by side, drag or controller cursor | Tab / hold Y |
| Character | Needs, injuries, temperature, outfit slots, resistances | C |
| Skills | Discipline levels, XP bars, perk picks | K |
| Crafting | Recipe list, material check, minigame launch | Workbench / B |
| Map | Fog of war, discovered POIs, player pins, region legend | M |
| Quest log | Active, tracked, completed, company contracts | J |
| Market | Buy/sell, price history (7 days), contracts, player orders | Market NPC |
| Company | Members, roles, treasury, assets, contracts | Office / phone |
| Social | Friends, party, voice settings, blocks, reports | O |
| Settings | Graphics, audio, controls, accessibility, voice | Esc |

### 11.6 Interaction and feedback rules

- Highlight within 2.5 m; prompt names the verb and the object (“E · Water the tomatoes”).
- Hold-to-act for destructive or costly actions (repair, dismantle, sell stack, leave company).
- All progress bars show a reason when interrupted (“Moved away”, “Out of stamina”, “Inventory full”).
- Damage and needs use the same colour language: amber = warning, red = failing, blue = cold, orange = heat.

### 11.7 Accessibility

- Full remapping, hold/toggle options, aim assist, colour-blind palettes (deuteranopia/protanopia/tritanopia), UI scale 80–150%, subtitle size, motion reduction (camera shake, head bob, foliage sway), dyslexia-friendly font, screen-reader for menus, audio cues for all visual warnings, one-hand layout, difficulty presets that scale combat only (never economy).

---

## 12. Player progression and skill trees

### 12.1 Philosophy

Progression is **practice made visible**. There are no classes and no level-gated content; there are disciplines you get better at by doing, and perks that change *how* you do them. A player who spends a week farming becomes genuinely better at farming, not a “Level 30 Farmer”.

### 12.2 Attributes (secondary, slow)

| Attribute | Grows from | Effects |
|---|---|---|
| Strength | Carrying, mining, melee | Carry capacity +0.5 kg/point, melee damage +0.6%/point |
| Endurance | Sprinting, labour, cold exposure | Stamina pool +1/point, stamina regen +0.4%/point |
| Dexterity | Crafting, ranged, driving | Craft precision +0.5%/point, reload +0.4%/point |
| Perception | Foraging, tracking, combat awareness | Detection radius +0.5%/point, node highlight range |
| Intellect | Office work, research, trading | XP gain +0.4%/point, market insight accuracy |
| Charisma | Social, trading, leading | Prices ±0.4%/point, NPC trust gain +0.5%/point |

Attributes cap at 50 and grow at roughly 1 point per 8–12 hours of relevant activity — a background track, not the main progression.

### 12.3 Disciplines (primary)

| Discipline | XP sources | Cap | Key unlocks |
|---|---|---|---|
| Farming | Till, plant, water, harvest, animal care | 100 | Crop quality, multi-plant, irrigation, greenhouse |
| Foraging | Herbs, mushrooms, berries, tracking | 100 | Rare nodes, yield, seasonal finds |
| Woodcutting | Felling, chopping, carpentry assist | 100 | Felling speed, log grade, stump yield |
| Mining | Ore, crystal, excavation | 100 | Vein reading, deep nodes, blast control |
| Fishing | Casting, reeling, netting | 100 | Cast distance, rare fish, tidal windows |
| Cooking | Recipes, preservation, plating | 100 | Buff strength, batch cooking, fermentation |
| Crafting | Smithing, sewing, carpentry, mechanics | 100 | Quality ceiling, traits, repair efficiency |
| Combat (melee) | Hits, parries, kills | 100 | Combo chains, poise damage, counter window |
| Combat (ranged) | Shots, hunts | 100 | Draw speed, steady aim, trick shots |
| Survival | Cold, hunger management, field medicine | 100 | Insulation efficiency, field treatment, weather sense |
| Driving | Distance, off-road, precision | 100 | Traction, fuel efficiency, repair |
| Social | Quests, trade, company | 100 | Better prices, trust gain, contract slots |

### 12.4 XP curve

```
XP to next level L:  X(L) = 60 * L^1.35
Total XP to 100:     ≈ 1.9M
Time to 100 in one discipline: ≈ 120–160 hours of focused play
Time to 50:                     ≈ 30–40 hours
```

XP awards scale with **difficulty and novelty**, not repetition:

```
award = base * qualityMultiplier * noveltyFactor * (1 + 0.01 * relevantAttribute)
noveltyFactor = 1.0 for a new resource, decaying to 0.35 for the same node type within 30 min
```

This stops “water the same plant 900 times” from being optimal and rewards breadth.

### 12.5 Perks (every 10 levels, choice of 2–3)

Examples:

| Discipline | Perk | Effect |
|---|---|---|
| Farming 10 | Steady Hands | +10% planting speed, −15% seed waste |
| Farming 30 | Companion Planting | Two crops per bed, second at 60% yield |
| Farming 50 | Soil Whisperer | See soil quality and moisture in-world |
| Mining 20 | Vein Reader | Ore outlines pulse through 3 m of rock |
| Mining 40 | Controlled Blast | Explosives damage nodes but not supports |
| Crafting 30 | Signature Work | Masterwork items carry your name and +5% value |
| Combat 20 | Guard Break | Parry window +40 ms, riposte damage +25% |
| Driving 25 | Load Balance | Overloaded vehicles lose 10% less speed |
| Social 40 | Contract Broker | One extra active contract slot |

Perks are **respecable** at a town hall for in-game currency; the currency cost scales with total perks taken, so builds can change without being free.

### 12.6 Mastery and titles

At 100 in a discipline the player earns a **mastery title** (e.g. *Master of the Forge*), a unique tool skin, and the ability to teach NPC apprentices — which creates passive income and a reason for other players to seek them out. Mastery is per character, not per account.

---

## 13. Co-op synergy framework

### 13.1 Principle

Co-op efficiency must come from **different work**, not from four people doing the same thing. Every group activity is designed so a balanced group beats four identical players by 40–70%, and so no single role is a bystander.

### 13.2 Role matrix

| Role | Primary contribution | Secondary | Group buff |
|---|---|---|---|
| **Producer** (farmer/rancher) | Food, materials, consumables | Base upkeep | +10% group food duration |
| **Logistics** (driver/courier) | Hauling, timings, vehicle repair | Scouting routes | −15% group travel time |
| **Extractor** (miner/logger/angler) | Raw materials, rare nodes | Terrain knowledge | +10% node yield nearby |
| **Artisan** (smith/cook/mechanic) | Quality gear, repairs | Upgrades | +8% item quality ceiling |
| **Guard** (knight/archer) | Threat control, bodyguard duty | Frontline crafting mats | −10% damage taken by group |
| **Scout** (ranger) | Detection, tracking, mapping | Ranged damage | +15 m detection radius |
| **Medic** (survival/social) | Injuries, buffs, morale | Negotiation | −25% injury downtime |

### 13.3 Synergy bonuses (stacking rules)

```
groupEfficiency = 1 + Σ roleBonus (max 4 distinct roles) + proximityBonus
proximityBonus  = 0.05 if all members within 8 m, else 0
```

- Bonuses require **proximity or shared task**, not just party membership.
- Duplicate roles give diminishing returns: second copy at 50%, third at 25%, fourth 0.
- Bonuses are displayed in the party panel so players can see why a composition works.

### 13.4 Division-of-labour example: the ore contract

A company accepts “120 iron ore, delivered to New Hearth foundry within 6 in-game hours”.

| Role | Task | Time |
|---|---|---|
| Scout | Finds a rich vein cluster, marks route, clears threats | 40 min |
| Extractor | Mines 120 ore, grades it, manages tool wear | 90 min |
| Logistics | Brings the truck to the cave mouth, loads, secures cargo | 30 min |
| Guardian | Holds the cave mouth against scavengers during loading | 30 min |
| Artisan | Repairs pickaxes mid-run, sharpens drills | 15 min |
| Producer | Supplies food and light, keeps the group buffed | passive |

The contract pays 4 200 coins; a solo player could do it in ~4 hours for the same money, but the group does it in 1.5 hours and with less risk. That is the intended 2.5–3× efficiency gap.

### 13.5 Group content scaling

| Group size | Enemy budget | Boss mechanics | Loot |
|---|---|---|---|
| 1 | 1.0× | Reduced adds, longer enrage | Personal roll |
| 2 | 1.6× | One role mechanic | Personal + 1 shared |
| 3 | 2.2× | Two role mechanics | Personal + 2 shared |
| 4 | 2.8× | Full mechanics | Personal + 3 shared |

Solo players never face mechanics that require a second person; the solo version of a boss swaps coordination checks for timing/positioning checks.

### 13.6 Anti-leech and fair attribution

- XP and coins are attributed to the **action**, not the party: the miner gets mining XP, the driver gets driving XP.
- Loot from a node belongs to the player who extracted it; shared materials use a need/greed roll with a 2-minute timer.
- AFK detection: no input for 5 minutes in group content removes buffs and stops shared-XP accrual.
- Company contracts log contributions, so payouts can be split by recorded work rather than trust.

### 13.7 Communication design

- Ping wheel (look here, need help, on my way, danger, loot) with world markers.
- Voice channels: proximity by default, party radio optional; push-to-talk default.
- Shared map pins and a company board for asynchronous coordination.
- No text chat requirement for any mechanic; every group action has a non-verbal cue.

---

## 14. Technical architecture and production constraints

### 14.1 Client architecture (Unity 6000.6.7f1, URP)

| Layer | Responsibility | Existing precedent |
|---|---|---|
| **Simulation core** (pure C#) | Rules, world gen, focus resolution, prediction math | `WorldGen`, `FarmRules`, `PlayerMotion`, `SnapshotStore` |
| **View layer** (MonoBehaviour) | Builds geometry, streams chunks, animates | `OpenWorldView`, `FarmWorld`, `FarmerView` |
| **Session/network** | Join, move, actions, retries, snapshot gate | `FarmSession`, `SnapshotStore` |
| **UI** | Painted UGUI, no gameplay logic | `FarmUi` |
| **Tools** | Capture, debug overlay, seed inspector | `SampleTour` |

The rule that keeps this maintainable: **if it can be a pure function, it is one**, and it gets an EditMode test without a scene.

### 14.2 Streaming, scale and world representation (see §2.1)

| Concern | Decision |
|---|---|
| Surface grid | 64 m chunks, 6 × 6 km map = 9 216 chunks, only ~50 resident |
| Representation | Heightmap + splat (4 layers) + prop/scatter lists + authored objects |
| Generation | Deterministic hash (`worldSeed, chunkX, chunkZ`) — existing `WorldGen.Hash` pattern |
| Streaming budget | ≤ 4 ms/frame main thread; background mesh build via Jobs/Burst |
| Persistence of edits | Delta records per chunk (harvested nodes, built objects, damage) |
| Collision | Unity physics for local props; analytic ground plane for terrain (no per-chunk mesh colliders at distance) |
| Navmesh | Baked per 128 m tile, streamed with the tile; NPCs use flow-field fallback off-mesh |

### 14.3 Server simulation

- One authoritative world process per shard, 10 Hz world tick, 20 Hz combat resolution.
- Systems updated at their own rate (see §3.6), never all at 10 Hz.
- Interest management: 150 m radius for players, 64 m for NPC/crop updates, dungeon instances isolated.
- Commands are idempotent with client-generated GUIDs and receipts — already implemented in `FarmService` and proven by the dedupe tests.
- Persistence-before-broadcast: a save failure returns 503 and publishes nothing (existing behaviour, extended to all mutations).
- Crash recovery: write-ahead command log per shard; replay since last snapshot on restart.

### 14.4 Data model (persistence sketch)

```
Account(id, email_hash, created_at, banned, roles)
Character(id, account_id, name, appearance, position, needs_json, skills_json, injuries_json)
Inventory(character_id, item_id, quality, durability, container, slot)
Homestead(id, owner_type, owner_id, region, polygon, lease_until, permissions_json)
Structure(id, homestead_id, type, transform, condition, contents_json)
CropPlot(id, homestead_id, crop, stage, ready_at, soil_quality, watered_by)
Animal(id, homestead_id, species, name, mood, fed_at, product_ready_at)
Vehicle(id, owner_id, class, condition_json, fuel, cargo_json, plate)
Company(id, name, treasury, members_json, contracts_json, assets_json)
MarketOrder(id, region, item, side, price, quantity, expires_at)
Contract(id, issuer, type, requirements_json, reward, deadline, state)
WorldDelta(chunk_key, entity_id, type, payload_json, updated_at)
EventLog(shard_id, tick, type, actor_id, payload_json)   -- telemetry + moderation replay
```

Indexing rules: every table that the tick touches is indexed by `shard_id` and hot keys (`character_id`, `chunk_key`); JSON columns are for cold data only.

### 14.5 Testing strategy

| Level | Scope | Existing basis |
|---|---|---|
| Unit (server) | Rules, validation, economy math, command dedupe | 95 xUnit tests |
| Unit (client, EditMode) | World gen determinism, prediction, focus, catalog | 78 tests |
| Contract | JSON shape, status codes, auth failures | `HttpTests` |
| Integration | Server + real HTTP + persistence | `RobustnessTests`, live smoke |
| Simulation soak | 10 000 ticks, ecology and market sanity | new |
| Performance | 120 bots, 10 Hz tick budget | new |
| Build/visual | Capture tour per region, palette diff | `SampleTour` |

Rule: **every bug fix gets a failing test first**, and every tuning constant lives in one data file with a test that asserts its bounds.

### 14.6 Telemetry (design-facing, privacy-respecting)

Events: session start/end, loop completion (day, contract, dungeon), death cause, time-to-first-income, market volume, node depletion, boss attempt/wipe, quit points. No personal data, no voice content, opt-out respected. The purpose is to prove the loops work, not to profile players.

### 14.7 Build and CI

- Server: `dotnet test` + `dotnet build -c Release`; packable single-file publish per shard.
- Client: Unity batchmode EditMode tests + Windows player build in CI; artifact retention 30 days.
- Data: recipe/economy tables validated on load (schema + bounds + no negative prices).
- Asset provenance check fails the build if an asset lacks a licence row.

### 14.8 Performance budgets

| Target | Budget |
|---|---|
| Client frame (1080p60) | 16.6 ms: 6 ms render, 4 ms streaming, 3 ms sim, 3.6 ms UI/other |
| Server tick (120 players) | 50 ms p99: 20 ms movement, 10 ms AI, 8 ms economy, 12 ms network |
| Memory | Client ≤ 6 GB, server ≤ 8 GB per shard |
| Load time | Cold start ≤ 25 s; region transition ≤ 1.5 s |
| Network | ≤ 40 kbit/s per player down, ≤ 8 kbit/s up |

---

## 15. Economy design

### 15.1 Currency and stores of value

| Currency | Source | Sink | Notes |
|---|---|---|---|
| Coins | Sales, contracts, wages | Purchases, fees, leases, repairs | Soft currency, tradeable |
| Company scrip | Internal payroll | Internal purchases | Cannot leave the company |
| Tokens (premium) | Purchase only | Cosmetics, account services | Never converts to coins |
| Resources | Gathering | Crafting, building | Physical, lossy on death |
| Reputation | Quests, fair dealing | Crimes, broken contracts | Non-tradeable |

### 15.2 Faucets and sinks (steady-state targets)

| Faucet | Share of inflow | Sink | Share of outflow |
|---|---|---|---|
| Crop/animal sales | 22% | Seeds, feed, fuel | 20% |
| Contracts | 30% | Repairs, tools, parts | 22% |
| Dungeon loot sales | 18% | Land lease, property tax | 18% |
| Wages (office/service) | 20% | Market fees (5%) | 10% |
| Player-to-player trade | 10% | Cosmetics (coin-priced) | 15% |
| | | Fines and jail fees | 8% |
| | | Company wages | 7% |

Target: **inflow − outflow ≈ +1.5% per player-day** while the player is active, so a working player slowly gets richer, and idle wealth is bled by leases and taxes.

### 15.3 Price model

```
price = basePrice * qualityMultiplier * reputationMultiplier *
        seasonMultiplier * supplyMultiplier * eventMultiplier

supplyMultiplier = clamp((targetStock / currentStock)^0.5, 0.6, 1.8)
```

- Regional markets clear independently; arbitrage is the logistics loop's reward, bounded by hauling cost and time.
- NPC buyers have budgets; selling 500 pumpkins to one stall crashes that stall's price for days.
- Player orders let groups buy/sell directly; the broker takes 5%.

### 15.4 Inflation and exploit control

| Risk | Control |
|---|---|
| Money printing via price gaps | Region price caps, daily trade volume limits per account |
| Bot farming | Novelty XP decay, node depletion, anomaly detection on wealth curves |
| Alt-account laundering | Company treasuries logged; large transfers flagged |
| Duping | Server-authoritative inventory with transaction ids; no client item creation |
| RMT | No direct player-to-player currency gifts above a cap without a company contract |

### 15.5 Player-facing clarity

Every price screen shows **why** the price is what it is: base, quality, reputation, season, supply. No hidden multipliers in a game about markets.

---

## 16. Content plan and live operations

### 16.1 Launch content targets

| Content | Launch target |
|---|---|
| Surface regions | 8 (Farm, Willowbrook, New Hearth, Whisperwood, Grotto, Tideflats, Meadow, Highlands) |
| Interiors | 140 enterable buildings (40 city, 60 village/country, 40 wilderness/ruins) |
| Named NPCs | 60 with schedules and dialogue trees |
| Quests | 90 (40 village, 20 city, 20 wilderness, 10 company) |
| Dungeons | 6 (2 grotto, 2 coastal, 1 ruin, 1 city underground) |
| World bosses | 4 |
| Recipes | 180 (60 cooking, 40 smithing, 30 carpentry, 30 sewing, 20 mechanics) |
| Crops | 24 across four seasons |
| Animals | 8 species |
| Vehicles | 9 classes, 60 modular parts |
| Outfits | 40 sets, 120 cosmetic variants |
| Seasonal events | 8 per year (2 per season) |

### 16.2 Live operations cadence

| Cadence | Content |
|---|---|
| Weekly | Contract rotation, market event, one community goal |
| Monthly | Seasonal festival, new cosmetic set, balance patch |
| Quarterly | New dungeon or region expansion, new discipline tier |
| Yearly | Major expansion (new map sector, new career track) |

### 16.3 Post-launch health metrics

- Day-1 / Day-7 / Day-30 retention by loop preference (farming vs city vs wilderness).
- Median time to first 1 000 coins (target ≤ 90 min).
- Contract completion rate (target 65–80%; below = too hard, above = too easy).
- Dungeon wipe rate (target 25–40% first attempt).
- Market price volatility (target ≤ 25% week over week for staples).
- Report rate and action rate for moderation.

---

## 17. Production plan

### 17.1 Milestones

| Milestone | Scope | Exit criteria | Estimate |
|---|---|---|---|
| **M0 — Sample** ✅ | Seeded 6-region world, biome characters, streaming, 95 server + 78 client tests, Windows build, capture tour | Approved look and concept | done |
| **M1 — Art + vertical slice** | New painterly art pass, farm loop depth (animals, seasons basics), village NPCs + 5 quests, one cave with combat, vehicles (bicycle, pickup), inventory, needs | 60–90 min of coherent play; art matches reference | 8–10 weeks |
| **M2 — Systems alpha** | Crafting minigames, full economy, city block, careers, crime, company basics, proximity voice prototype | 4-player co-op session of 3 h with all loops | 14–18 weeks |
| **M3 — Content beta** | Full map, 60 NPCs, 90 quests, 6 dungeons, 4 bosses, seasons/weather complete, performance targets | 20+ h of content, 120-player soak passes | 20–26 weeks |
| **M4 — Launch** | Polish, accessibility, moderation tooling, live-ops pipeline, localisation | Cert + store readiness | 10–12 weeks |

Estimates assume a small team (see §17.2); they are planning ranges, not commitments.

### 17.2 Team shape

| Role | Count | Notes |
|---|---|---|
| Design (systems, content, economy) | 2 | One owns loops/economy, one owns world/quests |
| Engineering (client, server) | 3 | One netcode/server, two gameplay |
| Technical art | 1 | Pipeline, shaders, streaming budgets |
| Art (environment, character, UI) | 3 | Painterly style is labour-intensive |
| Audio | 1 | Ambience, foley, spatial voice integration |
| QA | 1–2 | Automation plus soak testing |
| Production | 1 | Schedule, vendors, certification |

### 17.3 Risks and mitigations

| Risk | Likelihood | Impact | Mitigation |
|---|---|---|---|
| Painterly art at open-world density is too expensive | High | High | Atlas + modular kits + instancing; art budget locked in M1; city uses same painterly kits |
| Heavy simulation cost explodes with players | Medium | High | Simulation tiers (§3.6), interest management, soak tests from M2 |
| Scope: 4 loops × 8 regions is a decade of content | High | High | M1 proves one loop chain deeply; regions share systems, not bespoke code |
| Proximity voice moderation burden | Medium | Medium | Push-to-talk, per-player mute, report tooling, voice bans |
| Netcode for vehicles and combat | Medium | High | Server validation with client prediction; start with 4-player co-op, scale later |
| Economy exploit or inflation | Medium | High | Server authority, audit logs, weekly economic review |

---

## 18. Decisions (answered by the user, 2026-10-23)

1. **Art direction:** the painted storybook reference image in §1.6 is the target. The low-poly pastel sample is retired as a benchmark.
2. **Hosting:** self-hosted on the player's own PC at launch — a local / peer-to-peer dedicated server. Managed hosting is a later optional service, not a launch dependency.
3. **Business model:** **buy-to-play** (one-time purchase). No subscription, no free-to-play limits. Cosmetics, if any, must not gate content.
4. **Platform order:** **PC first**, then mobile with cross-platform play once the PC build is stable. PC is the reference platform for every budget and control decision.
5. **Voice:** **proximity voice chat at launch** — spatial audio that fades with distance and is occluded by walls/buildings/terrain (§9.4). Party-only voice is not the launch scope.
6. **Mod support:** **post-launch**, after the core build is stable. Data-driven recipes, regions and item definitions are authored with that in mind from M2, but no mod API ships at launch.
7. **PvP:** **Village = safe zone** (friendly fire disabled). **Outside the village = open PvP flagging** — wilderness and city outskirts carry danger, and the flagging rules in §8.6 apply there.

### 18.1 Consequences to keep coherent

- Self-hosting + buy-to-play means the server binary must ship with the game, run on a player machine with no external accounts, and stay within a domestic upload budget. The 4–8 player shard target in §15 stands; 32+ is a hosted-tier feature, not launch.
- Mobile after PC means touch controls, a lower art budget (LOD/billboard tiers) and a separate input pass are M4 work, but no system may assume a keyboard-only player.
- Launch proximity voice raises the moderation work in §17: push-to-talk default, per-player mute, report tooling and voice bans must be in the M3 milestone, not after.
- Open PvP flagging outside the village requires the consent affordances in §8.6 (flag states, opt-out zones, safe logging) to ship with combat, not later.

---

## 19. Appendices

### 19.1 Master formula sheet

| System | Formula |
|---|---|
| XP to level | `X(L) = 60 * L^1.35` |
| XP award | `base * quality * novelty * (1 + 0.01*attr)` |
| Craft quality | `0.40*precision + 0.20*heat + 0.15*quench + 0.15*purity + 0.10*tool` |
| Damage | `weapon * skill * quality * zone * (1 − armor/(armor+100)) * 0.9–1.1` |
| Armor reduction | `armor / (armor + 100)` |
| Carry penalty | `>100% → no sprint, ×0.6 speed` |
| Temperature | `bodyTemp += (comfort − bodyTemp) * 0.02` per second |
| Price | `base * quality * reputation * season * supply * event` |
| Supply | `clamp((target/current)^0.5, 0.6, 1.8)` |
| Group efficiency | `1 + Σ distinct role bonuses + 0.05 proximity` |
| Heat decay | `−1/min unseen`; wanted = `floor(heat/20)` |
| Fuel | `throttle² * loadFactor * baseConsumption` |
| Repair | `(1 − durability) * value * 0.45`; max durability −5%/repair |

### 19.2 Tuning knobs (single source of truth)

`Data/tuning.json` — day length, need rates, XP curve, quality thresholds, price base and elasticity, spawn budgets, vehicle wear, crime heat, boss timers. Every value has a documented range and a test asserting it stays inside sane bounds.

### 19.3 Glossary

| Term | Meaning |
|---|---|
| Region | A named area with its own identity, hazard and loop emphasis |
| Discipline | A skill track advanced by doing |
| Loadout | The currently equipped functional outfit and tools |
| Hot / Warm / Cool / Cold | Simulation tiers by attention |
| Delta | A persisted change to a chunk |
| Interest set | Players who need a given update |
| Receipt | Server acknowledgement of a command id (dedupe) |

### 19.4 Changelog

| Version | Date | Change |
|---|---|---|
| 1.0 | 2026-10-23 | Initial baseline: world, simulation, character, vehicles, crafting, outfits, combat, multiplayer, loops, UI, progression, co-op, economy, tech, production |
| 1.1 | 2026-10-23 | Art direction replaced with the painted storybook reference; retired the flat pastel low-poly target; added art production plan and budgets |
