# Storybook Farm — Art Direction

**Selected reference:** panel 2, “Storybook”, in `Art/ArtDirections.png`.

## Visual promise

The valley should feel like a small, lovingly painted picture book that the player can walk
through. Keep the existing rounded, readable 3D forms, but give surfaces brush texture, warm
natural color, and visible material character. Avoid both toy-plastic smoothness and the sharp,
high-contrast facets of a low-poly diorama.

## Palette

| Use | Direction | Existing source |
| --- | --- | --- |
| Paper, plaster, UI panels | warm cream and oat | `Ivory`, journal panel colors |
| Main ground | sage, olive and sunlit straw | `Grass`, `GrassLight`, `GrassWarm` |
| Foliage | layered leaf green with deep moss shadows | `Leaf`, `LeafLight`, `LeafDeep`, `Moss` |
| Paths and soil | pale limestone against warm dark earth | `Path`, `Soil`, `Rock` |
| Timber and roofs | honey wood with muted terracotta | `Wood`, `Roof`, `Timber` |
| Water and distant sky | dusty blue-green, softened by warm light | `Water`, `WaterBody`, `Sky` |
| Interaction accent | apricot, terracotta and moss | `Apricot`, `Terracotta`, `Moss` |

Current material definitions live in `Client/Assets/Scripts/FarmShapes.cs`; the biome swatches
live in `Client/Assets/Scripts/World/BiomeCatalog.cs`. Keep new assets inside this family and
use restrained value contrast so white flowers, paths, and character faces remain legible.

## Models

Characters, props, trees, crops and town fixtures come from six CC0 Kenney kits, curated to the
models the game uses and kept in `Client/Assets/Resources/Kenney/<Kit>/`. Licences sit beside
them; the full downloads live outside the project in `Art/KenneySource/` and are not committed.

- Load a model through `ModelLibrary.Spawn("<Kit>/<model>", parent, position, yaw, height)`.
  Height is the finished silhouette in metres, measured off the template, so the metre rules
  above hold whatever units a kit was exported in. Never scale a model by eye.
- Nature kit models ship untextured with named flat materials (`grass`, `woodBark`, `leafsGreen`).
  `ModelLibrary` maps those names onto the painted palette, which is what keeps a kit tree and an
  authored cottage in the same picture book. A new material name needs a line in that table.
- The other kits each sample one flat colour atlas, so each kit is a single material and a whole
  chunk of props batches into one mesh.
- Every model build keeps its primitive version behind a null check. A model that fails to import
  must leave a readable valley, not an invisible one.
- Characters are imported as Legacy animation and driven by `CharacterRig`, so clips play from
  code with no Animator Controller asset to author.

## Interaction feedback

Interaction is marked on the ground, never floating over it. A `Halo` is a flat ring under the
thing it belongs to, which also tells the player where to stand. Above head height, only a quest
glyph: `!` to take a quest, `?` to hand one in, and nothing for a quest the journal already
tracks. Markers are unlit on purpose, so dusk cannot dim the feedback exactly when the valley is
hardest to read.

## Shape, material and lighting rules

- Use one Unity world unit as one metre. Build doors around 1.7–1.9 m and keep the local farmer's
  full silhouette around 1.3–1.5 m so the chibi proportions stay consistent from prop to prop.
- Use broad, gently irregular silhouettes and a few distinctive landmarks per biome.
- Let the painted texture carry small detail. Keep geometry readable at the normal camera distance.
- Kit geometry is flat-shaded: one face is one value. The sun sits lower (1.32) and the shadow-side
  fill higher (0.42) than the painted-tile pass needed, and the grade carries less saturation,
  because the kits' own atlas already supplies it.
- Separate foreground, play space, and distant treeline with warm/cool shifts and value, not fog alone.
- Keep shadows soft enough to preserve foliage detail; avoid clipped neon greens and crushed trunks.
- Reserve bright accents for harvest, interactable objects, water sparkle, and quest feedback.
- Give each biome one unmistakable material, landmark, and local color cue while retaining the shared palette.

## Interface rules

- Treat the interface as a field journal: parchment, ink, restrained foliage accents, clear section titles.
- Keep a deliberate type scale: 28–32 px for screen titles, 18–20 px for section headings, 16–18 px
  for primary body text, and 14 px as the smallest secondary label at the 1280×720 design reference.
- Keep primary touch controls at least 44×44 design units and increase them on touch-first layouts.
- Exploration keeps only health/needs, currency and produce, time/season, connection, and the current interaction.
- Put inventory, skills, level, weight, and quest details in the journal; use contextual panels for actions.
- Give every modal one owner, a visible close path, and keyboard/touch-friendly controls.
- Maintain text contrast and readable touch targets at small landscape resolutions and inside safe areas.

## Review gate

Review a Windows player built from current source at 16:9, 4:3, and phone-landscape layouts. Capture the
homestead, village, forest, coast, night scene, journal, map, and one interaction panel. Reject a pass
that only looks good in a single cinematic camera or that hides important play feedback.


## HUD layout (field-journal pass)

Every plate answers one question, and a plate with nothing to say is not drawn.

| Where | Question | Contents |
| --- | --- | --- |
| top-left | How am I? | Health first and widest, then Hunger, Thirst, Rest, Clean; a need under 25 turns clay-red and bold |
| top-centre | Where am I, what do I have, what next? | Place, three wallet chips (coins, seeds, produce), goal line, build-mode banner |
| top-right | When is it, where do I go? | Clock with season rule, one dot for the connection, Menu and Sound, then Map / Journal / Build / Property with their keys |
| bottom-centre | What can I do right now? | Prompt for the target, Eat / Heal / Ride / PvP, status log, toast |
| bottom corners | Thumbs | Joystick left; Act and its context options right |

Palette is parchment (`Panel`, `PanelSoft`) with ink text and a thin wood outline; Moss, Terracotta, Apricot and Sky are the
only accents. Button text colour is chosen from the fill's luminance (`TextOn`), so a lit button never keeps a label picked
for its resting colour. The old "Connected" pill, the always-on "No target" plate and the stacked mode plate are gone.
Code: `FarmUiHud.cs` (layout) and `FarmUi.cs` (palette, `Pill`, `Button`).

## Card layout (panels)
Every modal card: 30px bold title, a one-line reason under it, a thin rule, content in framed PanelSoft columns or
cream rows with Apricot price chips, primary action in Moss bottom-centre/left, Close (Esc) bottom-right in PanelSoft.
Review any change with `StorybookFarm.exe -uiPreview <folder>`.

## UI material (restart)
UI surfaces are grained cream paper with a dark wood rim and a soft drop shadow (`UiArt.Plaque`, `Card`, `Chip`), tinted
per role. Icons are painted strokes, tinted Ink. Round things (health medallion, joystick) use the plain circle.
