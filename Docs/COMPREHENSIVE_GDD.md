# STORYBOOK WORLD - Comprehensive Game Design Document

**Version:** 2.0  
**Status:** Pre-Production Blueprint  
**Date:** 2026-10-23  
**Engine:** Unity 6 (URP), ASP.NET Core Dedicated Servers  
**Target Platforms:** PC (Windows/Linux), Mobile (iOS/Android)  
**Monetization:** Buy-to-Play (Premium) - No Pay-to-Win, Cosmetic-Only Microtransactions  
**Player Count:** 1-120 players per shard, 1-4 per homestead instance  
**Genre:** Open-World Multiplayer Sandbox Life-Sim RPG  

---

## Table of Contents

1. [Executive Summary](#1-executive-summary)
2. [Core Gameplay Loop Architecture](#2-core-gameplay-loop-architecture)
3. [Seamless World & Dynamic Ecosystem](#3-seamless-world--dynamic-ecosystem)
4. [Character Simulation, Health & Daily Routines](#4-character-simulation-health--daily-routines)
5. [Vehicles, Modular Customization & Logistics](#5-vehicles-modular-customization--logistics)
6. [Precision Manual Crafting & Quality Grades](#6-precision-manual-crafting--quality-grades)
7. [Dynamic Outfits & Tactical Loadouts](#7-dynamic-outfits--tactical-loadouts)
8. [Combat, Random Encounters & World Bosses](#8-combat-random-encounters--world-bosses)
9. [Multiplayer, Server Infrastructure & Proximity Audio](#9-multiplayer-server-infrastructure--proximity-audio)
10. [User Interface (UI) & HUD Design](#10-user-interface-ui--hud-design)
11. [Player Progression & Skill Trees](#11-player-progression--skill-trees)
12. [Co-Op Synergy Framework](#12-co-op-synergy-framework)
13. [Modding Support](#13-modding-support)
14. [Technical Specifications](#14-technical-specifications)
15. [Art Direction & Visual Style](#15-art-direction--visual-style)
16. [Audio Design](#16-audio-design)
17. [Balancing & Economy](#17-balancing--economy)
18. [Roadmap & Milestones](#18-roadmap--milestones)

---

## 1. Executive Summary

### 1.1 Vision
Storybook World is a seamless, persistent online sandbox that blends the cozy comfort of life-sims like Stardew Valley with the scale and freedom of an MMO. Players can live any life they choose - from humble farmer to corporate executive, from rugged miner to master craftsman, from peaceful townsperson to dungeon-delving adventurer - all within the same character and persistent world.

### 1.2 Core Pillars
- **Freedom Without Restriction** - No class locks, players can switch roles fluidly at any time
- **Tactile Authenticity** - Manual, skill-based interactions over mindless clicking
- **Living World** - NPCs, economy, and environment persist regardless of player presence
- **Meaningful Consequences** - Actions have lasting repercussions
- **Cooperative First** - Synergy rewards groups working together
- **Player Agency** - Build, create, trade, explore on your own terms

### 1.3 Target Audience
Primary: 18-35 year olds who enjoy sandbox RPGs, life sims, and multiplayer co-op. Secondary: Creative builders, economy-focused players, and combat enthusiasts.

---

## 2. Core Gameplay Loop Architecture

### 2.1 Daily Routine Loop (15-60 Minutes)
```
Morning (Dawn) → Check Needs → Plan Day → Work/Trade → Evening → Relax/Socialize → Night (Rest)
```
- **Morning:** Check survival stats, review market prices, plan tasks
- **Midday:** Execute primary role activities (farm, work, mine, craft)
- **Evening:** Socialize, trade goods, tend to home
- **Night:** Rest for stamina recovery, save progress, plan next day

### 2.2 Economic Loop (Hours-Days)
```
Produce → Refine/Craft → Transport → Sell/Trade → Reinvest → Scale Operations
```
- **Production:** Gather raw materials through labor
- **Value-Add:** Craft higher-tier goods with quality grades
- **Logistics:** Transport goods using vehicles/trailers
- **Market:** Sell at optimal times/locations for profit
- **Growth:** Reinvest profits into better tools, land, vehicles

### 2.3 Exploration/Combat Loop (Variable)
```
Prepare Loadout → Scout/Explore → Encounter → Loot/Resources → Return/Sell → Upgrade
```
- **Preparation:** Match loadout to threat level
- **Exploration:** Discover new areas, resources, secrets
- **Engagement:** Tactical combat with risk/reward
- **Rewards:** Rare materials, blueprints, currency
- **Progression:** Upgrade gear for harder content

---

## 3. Seamless World & Dynamic Ecosystem

### 3.1 Regional Divide

#### 3.1.1 The Countryside & Farming Hub
- **Size:** ~4km²
- **Features:** Fertile farmland, rolling hills, barns, silos, wells, personal workshops
- **Purpose:** Peaceful starting area, homestead building, agriculture focus
- **NPCs:** Farmers, ranchers, tradespeople
- **Special:** Modular plot system, irrigation, livestock pens

#### 3.1.2 The Modern Metropolis
- **Size:** ~3.5km²
- **Features:** Grid-based streets, high-rise buildings (10-40 floors), traffic system, subway, parking garages
- **Districts:**
  - *Financial District:* Banks, stock exchange, corporate HQs
  - *Commercial District:* Malls, restaurants, boutiques, car dealerships
  - *Industrial District:* Warehouses, garages, scrap yards
  - *Recreational District:* Golf course, parks, bars, cinemas, nightclubs
  - *Residential District:* Apartments, condos
- **Purpose:** Urban life, white-collar jobs, commerce, social hub

#### 3.1.3 The Wilderness & Dungeons
- **Size:** ~12km²
- **Features:** Dense forests, mountain ranges, rivers, caves, ruins
- **Areas:**
  - *Whisperwood Forest:* Timber, mushrooms, wildlife
  - *Highland Peaks:* Rare ores, harsh climate
  - *Sunken Grotto:* Crystal deposits, subterranean dangers
  - *Tideflats:* Fishing, salt, driftwood
  - *Abandoned Industrial Complex:* High-tier loot, tech components
- **Dungeons:** Instanced/seamless, multi-level, puzzle-based, boss arenas

### 3.2 Environmental Simulation

#### 3.2.1 Seasons (Server-Synced)
| Season | Duration | Effects |
|---|---|---|
| **Spring** | 14 days | Increased rainfall, faster crop growth, wildflowers bloom, moderate temperatures |
| **Summer** | 14 days | Heatwaves possible, drought risk, peak crop yields, increased tourism, longer days |
| **Autumn** | 14 days | Harvest season, falling leaves, fog, crop variety at peak, hunting season |
| **Winter** | 14 days | Snowfall/blizzards, reduced crop growth, heating required, shorter days, ice on roads |

#### 3.2.2 Weather System
- **Dynamic Forecasting:** 3-day weather predictions
- **Effects:** Crop growth rates, soil moisture, vehicle traction (-30% on ice/snow), stamina drain (+15% in heat/cold), visibility (fog/rain/snow), NPC behavior changes
- **Extreme Events:** Thunderstorms, hail, blizzards (rare, high impact)

#### 3.2.3 Day/Night Cycle
- **Duration:** 90 minutes real-time (configurable per server)
- **Dawn/Dusk:** Golden hour, reduced visibility transitions
- **Night:** Wildlife becomes more aggressive (+40% aggression), visibility reduced, businesses close, city lights activate, increased criminal activity risk
- **Lighting:** Dynamic sun/moon, artificial lighting, fog

---

## 4. Character Simulation, Health & Daily Routines

### 4.1 Survival Stats
| Stat | Range | Decay Rate | Effects of Depletion |
|---|---|---|---|
| **Hunger** | 0-100 | -1 per 10 min | -15% stamina regen, -10% movement speed, health drain at 0 |
| **Thirst** | 0-100 | -1 per 7 min | -20% stamina regen, blurred vision, health drain at 0 |
| **Fatigue** | 0-100 | -0.8 per 10 min (awake) | -25% action speed, -15% accuracy, yawning, forced sleep at 95+ |
| **Hygiene** | 0-100 | -0.5 per 15 min | Social debuffs, NPC dialogue changes, stink radius attracts pests |
| **Body Temp** | 35-40°C | Weather dependent | Hypothermia/Hyperthermia debuffs, frostbite/heatstroke at extremes |

### 4.2 Health & Injury System
- **Base Health:** 100 HP
- **Injury Types:**
  - *Cuts/Abrasions:* Minor bleeding, bandage required
  - *Fractures:* Movement penalties, splint required, long healing
  - *Burns:* Debuffs over time, special treatment
  - *Poisoning:* DOT damage, antidote/antibiotics needed
  - *Concussion:* Screen effects, impaired movement
- **Healing:** Rest, medical items, hospital treatment (city), natural regen slow without treatment
- **Status Effects:** Stacked debuffs, visible UI indicators

### 4.3 Residential & Indoor Mechanics
- **Building Access:** All buildings enterable, multi-floor with stairs/elevators
- **Furniture Interaction:**
  - *Bed:* Sleep (skip time 6-12 hours), restore fatigue, save game (manual/world save)
  - *Refrigerator:* Store perishables, view contents, organize
  - *Stove/Oven:* Cook recipes, requires ingredients, fuel
  - *Sink:* Wash hands/dishes, restore hygiene
  - *Shower/Bath:* Full hygiene restoration
  - *Couch/Chair:* Sit, relax, restore small fatigue
  - *TV/Radio:* Entertainment, mood boost
  - *Wardrobe:* Change outfits, manage loadouts
- **Home Storage:** Chests, cabinets, fridges with weight limits
- **Utilities:** Electricity/water conceptual (no resource micromanagement, just functional)

### 4.4 Careers & Daily Life
| Career | Location | Activities | Pay Range | Skill Focus |
|---|---|---|---|---|
| **Farmer** | Countryside | Planting, harvesting, livestock | $50-500/day | Agriculture, Animal Husbandry |
| **Miner** | Wilderness/Caves | Ore extraction, exploration | $80-800/day | Mining, Survival, Combat |
| **Mechanic** | Garage (City) | Repairs, upgrades, diagnostics | $70-600/day | Mechanical, Engineering |
| **Courier/Delivery** | City-wide | Package delivery, timed routes | $40-400/day | Driving, Navigation |
| **Office Worker** | Skyscrapers | Computer minigames, tasks | $100-1000/day | Computer, Social |
| **Construction** | Various | Building projects, contracts | $60-650/day | Construction, Crafting |
| **Service Industry** | Restaurants/Bars | Serving, bartending | $30-300/day + tips | Social, Cooking |

---

## 5. Vehicles, Modular Customization & Logistics

### 5.1 Vehicle Fleet
| Vehicle | Class | Speed | Fuel | Capacity | Price Range | Notes |
|---|---|---|---|---|---|---|
| **Bicycle** | Human-Powered | 15-20 mph | None | Minimal (backpack only) | $150-500 | Stamina-based, silent, parking anywhere |
| **Scooter** | Light | 30-40 mph | Gas/Electric | Small trunk (15 slots) | $800-2000 | Great for city, easy parking |
| **Moped** | Light | 35-45 mph | Gas | Small trunk (20 slots) | $1200-2500 | More stable than scooter |
| **Sedan** | Compact Car | 80-110 mph | Gas | Trunk (40 slots) | $5000-15000 | Versatile, good fuel economy |
| **SUV** | Mid-Size | 90-120 mph | Gas | Large trunk (60 slots) | $8000-25000 | Good for passengers+cargo |
| **Pickup Truck** | Utility | 85-110 mph | Gas/Diesel | Bed (80 slots) + cab | $10000-30000 | Best for hauling bulk goods |
| **Van** | Cargo | 80-100 mph | Gas/Diesel | Large cargo area (120 slots) | $15000-35000 | Logistics workhorse |

### 5.2 Fuel & Maintenance
- **Fuel Types:** Gasoline, Diesel, Electric (charging stations)
- **Gas Stations:** Located in city, countryside outposts
- **Fuel Consumption:** Based on weight, terrain, driving style
- **Maintenance:**
  - *Oil Change:* Every 3000-5000 miles
  - *Tire Pressure/Punctures:* Affects traction
  - *Engine Wear:* Performance degradation over time
  - *Battery:* For electric vehicles
- **Repair:** At garages with parts/currency

### 5.3 Modular Customization
- **Performance:** Engine swaps, intake/exhaust, turbo, transmission, differential
- **Handling:** Suspension (lift/lower), coilovers, sway bars, tires
- **Protection:** Bumpers, skid plates, armor plating
- **Cosmetic:** Paint (solid/metallic/pearl/matte), wraps, decals, rims, lights
- **Utility:** Towing hitch, roof rack, bed covers, toolboxes
- **Garages:** Full customization shops in Industrial District

### 5.4 Cargo System
- **Volumetric:** Items take space based on size/weight
- **Weight Limits:** Affect acceleration, braking, fuel consumption
- **Loading:** Manual loading with physics
- **Secure Storage:** Lockable trunks/beds
- **Logistics Contracts:** Delivery jobs reward based on distance/time/cargo value

---

## 6. Precision Manual Crafting & Quality Grades

### 6.1 Crafting Philosophy
Crafting is skill-based with interactive mini-games. Success depends on player precision, timing, and skill level rather than just materials.

### 6.2 Crafting Stations
| Station | Purpose | Skills |
|---|---|---|
| **Workbench** | Basic tools, furniture | Carpentry, General Crafting |
| **Anvil/Forge** | Metalworking, weapons, armor | Blacksmithing, Metalworking |
| **Tanning Rack** | Leather goods | Leatherworking |
| **Cooking Stove** | Recipes, preserved foods | Cooking |
| **Mechanic Bench** | Vehicle parts, repairs | Mechanical Engineering |
| **Tailoring Table** | Clothing, fabric goods | Tailoring |
| **Alchemy Table** | Potions, medical items | Alchemy, Herbalism |

### 6.3 Mini-Game Mechanics
- **Blacksmithing:** Heat management (forge temperature gauge), hammer timing/rhythm, quenching control
- **Woodworking:** Precise cuts, joinery, sanding
- **Tailoring:** Pattern cutting, stitching precision
- **Cooking:** Timing, temperature control, ingredient ratios
- **Mechanical:** Assembly order, torque precision

### 6.4 Quality Grading System
| Grade | Multiplier | Requirements | Properties |
|---|---|---|---|
| **Poor** | 0.7x | Failed mini-game badly | Reduced durability, poor stats |
| **Common** | 1.0x | Passable execution | Baseline stats |
| **Uncommon** | 1.15x | Good precision | Slight stat boost |
| **Rare** | 1.3x | Very good execution | Notable boost, minor special property |
| **Epic** | 1.5x | Excellent execution | Major boost, unique property |
| **Masterwork** | 1.8x | Near-perfect execution + high skill | Max stats, unique passive trait, prestige |

**Quality Factors:** Skill level, station quality, material quality, mini-game score, buffs

### 6.5 Masterwork Benefits
- **Tools:** +25-40% durability, +15-30% gathering speed, special effects
- **Weapons:** +20-35% damage, increased crit chance, unique modifiers
- **Armor:** +20-35% protection, reduced weight, special resistances
- **Vehicles/Parts:** Improved performance, longevity

---

## 7. Dynamic Outfits & Tactical Loadouts

### 7.1 Functional Outfits
| Outfit | Location | Bonuses | Compatible Gear | Drawbacks |
|---|---|---|---|---|
| **Farmer Attire** | Countryside | -25% stamina drain for farming, +10% crop yield perception | Hoe, watering can, sickle, axe, basket | Minimal armor, not suited for combat |
| **Explorer/Miner Gear** | General/Wilderness | +20% carry weight, better cave visibility, +15% mining speed | Pickaxe, shovel, headlamp, sidearm, backpack | Moderate mobility reduction, limited social appeal |
| **Mechanic Coveralls** | Industrial | +15% repair speed, tool organization, oil/stain resistant | Wrench set, diagnostic tools, parts | Bulky, mediocre protection |
| **Office Attire** | Metropolis | +10% social, better job performance, climate controlled | Briefcase, laptop | No utility for manual labor/combat |
| **Knight/Warrior Armor** | Combat | +40% damage reduction, +25% poise, intimidation | Longswords, greatswords, shields, bows | -15% movement speed, -20% stamina regen, heat issues |
| **Tactical Gear** | Hybrid | Balanced protection/mobility | Versatile loadouts | Jack of all trades, master of none |
| **Weather Gear** | Seasonal | Cold/heat resistance, waterproof | All-weather use | Situational, less specialized |

### 7.2 Loadout System
- **Quick Swap:** Save up to 5 loadout presets
- **Hotbar Integration:** Weapons/tools per loadout
- **Weight System:** Total carried weight affects movement/stamina
- **Inventory Tetris:** Grid-based with weight calculation
- **Outfit Stats Display:** Clear UI showing active bonuses

---

## 8. Combat, Random Encounters & World Bosses

### 8.1 Combat System
- **Third-Person Action:** Melee combos, blocking, dodging, parrying
- **Ranged:** Bows, crossbows, firearms (if implemented), throwables
- **Stamina-Based:** Attacks, blocks, dodges consume stamina
- **Poise System:** Heavy attacks can stagger, armor affects poise
- **Hit Detection:** Accurate collision, hit reactions
- **Status Effects:** Bleed, burn, poison, stun

### 8.2 Random Encounters (Wilderness)
| Encounter | Threat | Spawn Conditions | Rewards |
|---|---|---|---|
| **Wild Wolves** | Low-Mid | Forests, dusk/night | Meat, pelts |
| **Boars** | Low-Mid | Woodlands | Meat, tusks |
| **Bandits** | Mid-High | Roads, ruins, night | Currency, gear, contraband |
| **Scavengers** | Mid-High | Abandoned areas | Scrap, rare parts |
| **Predators** | High | Deep wilderness, night | Rare pelts, trophies |

### 8.3 Urban Crime & Law Enforcement
- **Crime Types:** Theft, vandalism, assault, reckless driving, trespassing
- **Witness System:** NPCs witness crimes, call police
- **Wanted Levels:** 1-5 stars, escalating response
- **Police Response:** Patrols, roadblocks, pursuit vehicles
- **Consequences:** Fines, jail time (minigame), reputation loss
- **Avoidance:** Stealth, escape, bribery (risky)

### 8.4 Dungeons & World Bosses
- **Dungeon Types:** Cave systems, ruins, industrial complexes
- **Design:** Linear + exploratory, traps, puzzles, locked doors
- **Boss Encounters:** Multi-phase, unique mechanics, telegraphed attacks
- **Loot:** Guaranteed rare materials, blueprints, cosmetics
- **Difficulty Scaling:** Scales with party size
- **Respawn Timer:** Daily/weekly lockouts for rewards

**Example Bosses:** "The Grotto Colossus", "Rustheart Mechanism", "Warden of the Old Woods"

---

## 9. Multiplayer, Server Infrastructure & Proximity Audio

### 9.1 Server Architecture
- **Dedicated Servers:** Authoritative, persistent
- **Sharding:** Multiple shards for population management
- **Tick Rate:** 30-60 Hz depending on mode
- **Save System:** Periodic autosaves + manual, persistent world state
- **Anti-Cheat:** Server validation, sanity checks
- **Regions:** Support for different regions

### 9.2 Multiplayer Features
- **Co-op:** Up to 4 in homestead, larger groups for activities
- **Companies/Syndicates:** Player-created organizations, shared storage, permissions
- **Trading:** Player-to-player trade windows
- **Economy:** Shared market, player-driven pricing
- **Social:** Friends list, groups, messaging

### 9.3 Proximity Voice Chat
- **Spatial Audio:** 3D positional, distance-based falloff
- **Occlusion:** Walls, buildings muffle/block audio
- **Echo/Reverb:** Different environments affect audio
- **Falloff Curve:** Realistic distance attenuation
- **Push-to-Talk/Voice Activation:** Configurable
- **Volume Controls:** Per-player, master
- **Range:** Configurable (default ~50m)
- **Visual Indicator:** Speaker icon above players when talking
- **Mute/Block:** Full moderation tools

### 9.4 PvP Rules
- **PvP Flagging:** Only outside villages
- **Inside Villages:** Strictly safe, no PvP, no friendly fire
- **Open Wilderness/City:** PvP enabled with flagging
- **Consent-Based:** Flagging system prevents griefing
- **Consequences:** Wanted level for PvP murders in safe zones (heavily penalized)
- **Duels:** Optional consensual duels anywhere

---

## 10. User Interface (UI) & HUD Design

### 10.1 Main HUD
- **Health/Stamina Bars:** Bottom-left or contextual
- **Survival Stats:** Hunger, Thirst, Fatigue, Temp (compact)
- **Minimap:** Top-right, shows map, players, POIs
- **Hotbar:** Bottom center, quick access
- **Crosshair:** Contextual, changes by action
- **Interaction Prompt:** "[E] Interact" contextual

### 10.2 Specialized Indicators
| Element | Location | Purpose |
|---|---|---|
| **Outfit Indicator** | Top-left near stats | Shows current outfit with icon, displays active bonuses on hover |
| **Cargo Weight Meter** | Near inventory | Color-coded (green/yellow/red), shows current/max weight, movement penalty warning |
| **Proximity Voice Visualizer** | Above players / Voice panel | Speaker icons, distance rings, muted indicators, talking animation |
| **Wanted Level** | Top-center | Star display when wanted, police distance indicator |
| **Vehicle HUD** | When driving | Speed, fuel, RPM, damage, cargo weight |
| **Crafting Progress** | Center | Mini-game UI, quality meter, timer |
| **Zone Indicator** | Top-center fade | "Entering [Region Name]" on zone change |

### 10.3 Menus
- **Inventory:** Grid + weight, sorting, quick use
- **Character:** Stats, skills, outfit, loadouts
- **Map:** Full map, waypoints, player markers, POIs
- **Crafting:** Recipe browser, station filter, quality preview
- **Vehicle:** Customization UI, stats, garage
- **Social:** Friends, group, company, trade
- **Settings:** Graphics, audio, controls, voice chat

### 10.4 UI Design Principles
- **Diegetic Where Possible:** In-world UI elements
- **Minimal Clutter:** Contextual, hides when not needed
- **Readable:** High contrast, scalable
- **Consistent:** Unified art style matching storybook theme
- **Accessible:** Colorblind options, UI scaling

---

## 11. Player Progression & Skill Trees

### 11.1 Skill Categories
| Category | Skills | Focus |
|---|---|---|
| **Physical** | Endurance, Strength, Agility, Vitality | Stamina, carry weight, movement |
| **Farming** | Tilling, Planting, Harvesting, Animal Husbandry | Crop yields, efficiency, livestock |
| **Crafting** | Carpentry, Blacksmithing, Tailoring, Cooking, Alchemy | Quality, speed, unlock recipes |
| **Mining/Extraction** | Mining, Prospecting, Excavation | Ore yield, find rare materials |
| **Mechanical** | Repair, Engineering, Driving | Vehicles, parts, efficiency |
| **Combat** | Melee, Ranged, Defense, Tactics | Damage, survivability |
| **Social/Business** | Negotiation, Trading, Leadership | Prices, jobs, company management |
| **Survival** | Foraging, Hunting, First Aid, Navigation | Wilderness prowess |

### 11.2 Progression System
- **Experience:** Earned by using skills/actions
- **Leveling:** Per-skill levels 1-100
- **Skill Points:** Granted on level up, spend in trees
- **Milestones:** Unlock perks at levels 10,25,50,75,100
- **Synergy:** Using related skills grants bonus XP
- **No Global Level Cap Pressure:** Horizontal progression encouraged

### 11.3 Key Perks Examples
- **Endurance 50:** +25% max stamina
- **Blacksmithing 75:** Chance for Rare+ quality
- **Mining 50:** Detect nearby ores on compass
- **Driving 40:** Reduced fuel consumption
- **Combat 60:** Improved parry window

---

## 12. Co-Op Synergy Framework

### 12.1 Role Archetypes
| Role | Primary Focus | Equipment | Strengths |
|---|---|---|---|
| **Farmer** | Agriculture, food production | Farmer attire, tools | Sustainable food, cheap supplies |
| **Miner/Prospector** | Resource extraction | Explorer gear, pickaxe | Raw materials, ores, gems |
| **Logistics Driver** | Transportation | Vehicle, cargo gear | Moving bulk goods efficiently |
| **Crafter/Artisan** | Refining, crafting | Workstation access, tools | Value-add, quality goods |
| **Combat Tank** | Protection, aggro | Knight armor, shield, heavy weapons | Frontline, boss tanking |
| **Medic/Support** | Healing, buffs | Medical gear | Sustain, status cure |
| **Trader/Negotiator** | Sales, deals | Office attire | Best prices, contracts |

### 12.2 Synergy Examples
- **Farm-to-Market:** Farmer grows → Driver transports → Trader sells (max profit)
- **Expedition Team:** Tank + Miner + Medic + Driver (safe resource runs)
- **Construction Project:** All roles contribute materials/labor
- **Company Operations:** Shared goals, split profits

### 12.3 Group Benefits
- **Shared Experience:** Bonus XP in groups
- **Efficiency Bonuses:** Role coverage synergies
- **Company Features:** Shared storage, funds, permissions, contracts
- **Communication:** Proximity voice essential for coordination

---

## 13. Modding Support

### 13.1 Philosophy
Mods will be supported **after** initial stable build to ensure core systems are solid.

### 13.2 Modding Scope (Planned)
- **Cosmetic:** Skins, decals, custom paint
- **Content:** New furniture, props (client-side safe)
- **Gameplay Tweaks:** Configurable values (server-approved)
- **Tools:** Modding SDK, documentation

### 13.3 Safety & Moderation
- **Server-Side Validation:** Critical systems server-authoritative
- **Whitelist/Approval:** For public servers
- **Sandboxed:** Limited file access
- **Version Control:** Mod compatibility checking

---

## 14. Technical Specifications

### 14.1 Engine & Tech Stack
- **Client:** Unity 6, Universal Render Pipeline (URP)
- **Server:** ASP.NET Core 9, C#
- **Networking:** Custom authoritative server + client prediction
- **Database:** PostgreSQL/SQLite for persistence
- **Voice:** WebRTC for proximity voice chat

### 14.2 Performance Targets
| Platform | Resolution | Target FPS | Notes |
|---|---|---|---|
| **PC (Mid)** | 1080p | 60 | Medium settings |
| **PC (High)** | 1440p/4K | 60-90 | High/Ultra |
| **Mobile (Mid)** | 720p-1080p | 30-60 | Optimized settings |

### 14.3 Technical Features
- **Occlusion Culling:** Large world optimization
- **LOD System:** Multiple detail levels
- **Streaming:** Chunk-based world streaming
- **Object Pooling:** For performance
- **Multithreading:** Where applicable
- **Save Compression:** Efficient storage

---

## 15. Art Direction & Visual Style

### 15.1 Style
**Hand-Painted Storybook Diorama** - Warm, whimsical, illustrated look
- Soft lighting, golden hour bias
- Exaggerated proportions (chibi characters)
- Vibrant colors, painterly textures
- Charming details everywhere

### 15.2 Color Palette
See existing palette in project, expanded for new biomes/city

### 15.3 Asset Guidelines
- **Low Poly Stylized:** Optimized for performance
- **Hand-Painted Textures:** 1024-2048px
- **Consistent Scale:** 1 unit = 1 meter
- **Modular:** Kitbash friendly

---

## 16. Audio Design

### 16.1 Music
- **Ambient:** Region-specific tracks
- **Dynamic:** Changes by time/weather/activity
- **Calm & Cozy:** Fits life-sim vibe

### 16.2 SFX
- **Foley:** Footsteps, interactions, tools
- **Environmental:** Weather, wildlife, city ambience
- **UI:** Satisfying feedback sounds
- **Combat:** Impactful without being harsh

### 16.3 Voice
- **Proximity Spatial:** 3D positioned with occlusion
- **Natural Falloff:** Realistic distance attenuation

---

## 17. Balancing & Economy

### 17.1 Economy Principles
- **Player-Driven:** Mostly player-to-player trade
- **Inflation Control:** Sinks and faucets balanced
- **No Pay-to-Win:** Buy-to-play only, cosmetics optional
- **Hard Work Rewarded:** Time investment pays off
- **Specialization Valuable:** Different roles needed

### 17.2 Pricing Philosophy
- **Starter Gear:** Affordable
- **Progression Items:** Earned through gameplay
- **Vehicles:** Significant investment, worth it
- **Properties:** Long-term goals

---

## 18. Roadmap & Milestones

### Phase 1: Foundation (Months 1-3)
- [ ] Core world streaming
- [ ] Basic survival systems
- [ ] Farming & inventory
- [ ] Multiplayer networking
- [ ] Basic UI

### Phase 2: Systems (Months 4-6)
- [ ] Crafting mini-games
- [ ] Vehicles
- [ ] Combat
- [ ] Skills/progression
- [ ] Proximity voice

### Phase 3: Content (Months 7-9)
- [ ] Full metropolis
- [ ] Dungeons & bosses
- [ ] Jobs/careers
- [ ] Polish & balancing

### Phase 4: Launch Prep (Months 10-12)
- [ ] Beta testing
- [ ] Optimization
- [ ] Server infrastructure
- [ ] Buy-to-play release
- [ ] Post-launch modding prep

---

**Document Status:** Living Document - Subject to iteration based on playtesting and feedback.  
**Last Updated:** 2026-10-23  
**Maintained By:** Lead Systems & Game Director Team
