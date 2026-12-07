# The cottage home loop

The homestead cottage is the farm's home. It belongs to the farm (not to one player), and what it
gives back is decided by the server. Numbers live in `Server/Home.cs` (`HomeRules`).

## A day at home

| Step | Where | Rule |
| --- | --- | --- |
| Cook | the cottage hearth (or the inn's) | the five cooked recipes use station `hearth`; `AtStation` needs the room kind `home` or `rest` and the player near a `hearth` fixture |
| Drink, wash | the same hearth | `Drink` and `Wash` accept a `hearth` fixture as a water source |
| Store | the home chest (`chest:cottage`) | capacity follows the cottage level |
| Sleep | the cottage bed | restores fatigue; heals by the cottage level (below) |

Cooking outdoors is refused with "Cook at a hearth", and nothing is spent.

## Levels

`FarmData.HomeTier` (0 to 2), paid from the farm's coins with `upgrade` and `item = "home"`, only
while standing inside the cottage.

| Level | Name | Cost to reach | Home chest | Sleep heals |
| --- | --- | --- | --- | --- |
| 0 | Bare cottage | start | 60 kg | 15 |
| 1 | Furnished cottage | 120 | 100 kg | 25 |
| 2 | Cosy cottage | 320 | 160 kg | 35 |

- Only the cottage bed carries the level. The inn bed, the clinic cot and the open-air bed heal 15.
- The chest never shrinks: `HomeRules.WithChestCapacity` raises the stored capacity on upgrade and
  on every load, so a save with a higher level and a smaller chest repairs itself.
- Additive wire change: `PropertySnapshot` gains `homeTier`, `homeName`, `nextHomeCost` (-1 at the
  top), `homeChestKg`, `homeSleepHealing`. A save without `HomeTier` reads as level 0; no version bump.

## Tests

`Tests/HearthTests.cs` (cooking and the hearth's water), `Tests/HomeTests.cs` (upgrade rules,
chest, sleep, persistence and clamping).

## Not done

- Coins are one farm pot, so the cabin is paid from it even though one player owns it.
- Walking in and out of the cabin has not been watched in a played build. The building
  (`OpenWorldView.HillsideCabin`) and its timber interior are checked by `CabinViewTests` and by
  `CabinReview` renders, and `HomeFocusTests` passes in the Unity editor.

## Client

`HomeFocus` adds two offers to the focus list (two one-line hooks in `FarmFocus`): at the cabin
door, "Buy the cabin (400 coins)" while it is for sale (the door shows the owner once bought); at the
cottage hearth, "Improve the cottage (N coins)" while a better level remains. Zeros from an older
server mean no offer.

## The hillside cabin (per-player home)

A second home at the cabin door (-14, 24). `buyHome` at the door costs 400 farm coins and records
the buyer in `FarmData.Deeds["cabin"]`. Only the owner can enter (others hear "belongs to X", and
anyone hears "for sale" before it is bought), so the cabin chest (80 kg, `chest:cabin`) is theirs
alone. Its bed heals 25, its hearth cooks (without the cottage's bonus). A save keeps only deeds for
deedable rooms. `PropertySnapshot` gains `cabinOwner` and `cabinCost`.

## Cooking at the cottage hearth

The cottage's own hearth adds to the cook's precision (+0.08 at level 1, +0.16 at level 2) and at
level 2 makes one extra portion per batch. The inn's hearth never gets either (`HomeRules.CookQuality`,
`HomeRules.ExtraPortions`; checked in `GameRules.Craft`).
