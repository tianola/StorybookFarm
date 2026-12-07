# The property: land, barn, well and decorations

The farm's property belongs to the farm, not to one player. Every purchase comes out of the shared
purse (`FarmData.Coins`) and is decided by the server. All numbers live in `Server/FarmUpgrades.cs`
(`FarmUpgrades`), so the economy is tuned in one place.

## Upgrades

`upgrade` with `item` = `land`, `barn` or `well`. Each costs the next tier's price, refuses when the
purse is short or the tier is already the last, and bumps `Revision`.

| Item | Tier 0 | Tier 1 | Tier 2 | Tier 3 | Prices to reach tiers 1 / 2 / 3 |
| --- | --- | --- | --- | --- | --- |
| Land (boundary radius) | 12 m | 18 m | 24 m | 30 m | 80 / 200 / 450 |
| Barn (crates held) | 60 | 120 | 240 | 480 | 50 / 150 / 400 |
| Well (growth time) | 100 % | 90 % | 80 % | | 60 / 180 |

- Land: `buildPlot` and `placeDecor` refuse a cell outside the boundary ("beyond your property line").
  Tier 3 is the whole 10-cell expansion area that `ValidPlotLayout` always allowed.
- Barn: a harvest that would push `Harvest` past the capacity is refused with the capacity in the
  message. Selling clears room.
- Well: `water` sets the ready time from the season's grow duration scaled by the tier's percent.

## Decorations

`placeDecor` (`item` = kind, `plotX`/`plotZ` = grid cell) and `removeDecor` (`plotId` = decor id).

| Kind | Price | Charm | Needs land tier |
| --- | --- | --- | --- |
| hedge | 15 | 1 | 0 |
| lantern | 30 | 2 | 0 |
| flowerbed | 45 | 3 | 1 |
| scarecrow | 80 | 5 | 1 |
| bench | 120 | 6 | 2 |
| fountain | 300 | 15 | 3 |

- At most 24 decorations (`MaxDecor`). Placement must be on the 3 m grid, inside the boundary, within
  3 m of the farmer, clear of the cottage and market, and not on a bed or another decoration.
  A bed cannot be built where a decoration stands.
- `removeDecor` refunds half the price, rounded down.
- Charm is the sum over placed decorations. Every four points add one percent to what the stall pays
  for crops, up to ten percent (`FarmUpgrades.CharmBonusPercent`, reached at charm 40). A fountain alone
  is worth 3 %. The bonus is applied inside `FarmRules.HarvestValue`, so the sale, the snapshot's
  `harvestValue` and the sell message all agree, and a farm with no decoration is paid exactly as before.

## Saves and wire

- Save version 8 added `LandTier`, `BarnTier`, `WellTier` and `Decor` (`SaveMigrations`). An older
  farm gets `TierCovering`: the smallest land tier whose boundary already holds every bed, so no
  existing bed ends up outside the line. `FarmUpgrades.ValidState` rejects a tampered save.
- Every snapshot carries `property` (`PropertySnapshot`): tiers, `landRadius`, barn capacity,
  `growPercent`, the next price of each upgrade (`-1` at the top), charm, `charmBonusPercent` and `decor`. Additive.

## Client screen

`U` or the Property button opens it (`Client/Assets/Scripts/FarmUiProperty.cs`, a partial of
`FarmUi`). What it lists and how a tap becomes an action is `PropertyMenu.cs`, which is plain logic
and unit tested. Escape closes it.

- Upgrade rows send `upgrade` straight away. Unaffordable rows are greyed and say why when tapped.
- Picking a decoration closes the screen and reuses build mode (`decorKind` in `FarmGame`): the grid
  marker follows the farmer, `E` places it, `B` or Esc stops.
- Take down nearest sends `removeDecor` for the closest decoration within 3 m.
- The snapshot does not send the decoration shelf, so `PropertyMenu` mirrors it. The same string is
  pinned in `PropertyMenuTests.ShelfMatchesTheServerCatalogue` and
  `FarmUpgradeTests.Decoration_shelf_matches_the_client_menu`: change the server shelf and both.
- The cottage level is a separate button and is described in `Docs/HOME.md`.

## Tests

`Tests/FarmUpgradeTests.cs` (tiers, costs, line, barn, well, decor, migration cover),
`Tests/SaveMigrationTests.cs`, and in Unity `PropertyMenuTests` (rows, gating, actions) and
`PropertyPanelTests` (the panel opens, counts as an open panel, closes).

## In the world

`FarmDecor.cs` mirrors the snapshot: each decoration is built where it stands and taken down when it
leaves the list. The flower bed uses the kit flowers and the hedge and lantern are kit models; the
scarecrow, bench and fountain are plain shapes (the kit has none). The property line, a ring of
ivory-capped posts on the same circle the server enforces, shows only while build mode is on, so the
open farm stays clean. `FarmDecorTests` pins the diffing and the ring geometry.

## Looking at it

`Client/Assets/Editor/PropertyReview.cs` renders the pieces without a server or a player build:

```
Unity.exe -batchmode -projectPath <copy of Client> -executeMethod StorybookFarm.EditorBuild.PropertyReview.Capture -reviewOut <dir>
```

Do not pass `-nographics` (it needs a GPU) and run it on a copy of `Client` plus `Shared`, not the shared
editor project. It writes the farm with and without the line, each decoration close up, and the screen
with a full and an empty purse. Last run: 2026-12-06, in `Artifacts/property-review/`. The UI shots turn
off post-processing, because the look's depth of field blurs a camera-space canvas.

## Not done

- Charm affects crop sales only; it has no effect on moods or visitors.
- Scarecrow, bench and fountain would look better as authored models.
- Nobody has played it: the captures are renders of fixed snapshots, not a session against the server.
