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

## Shape, material and lighting rules

- Use one Unity world unit as one metre. Build doors around 1.7–1.9 m and keep the local farmer's
  full silhouette around 1.3–1.5 m so the chibi proportions stay consistent from prop to prop.
- Use broad, gently irregular silhouettes and a few distinctive landmarks per biome.
- Let the painted texture carry small detail. Keep geometry readable at the normal camera distance.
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

