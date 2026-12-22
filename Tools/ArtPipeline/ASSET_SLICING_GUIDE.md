# Darkfall asset slicing guide

## Runtime contract

- Hero, enemy and boss images are read as atlases. Maintain transparent gutters, preserve the native proportions, and register the stance independently of weapons and loose cloth.
- Active hero sheets are `Resources/Sprites/Directional/hero-*.png`. Use four independent directions, including distinct left and right grips. See [the animation guide](../../Docs/CharacterAnimationGuide.md) for action columns and timing.
- Run `python3 Tools/ArtPipeline/measure_frames.py` from the project root after changing an atlas. Check the resulting pivots and run the Unity validator.
- Items use a single PNG per `baseId`. The item importer limits textures to 256 px and leaves mipmaps disabled. Character sheets use native dimensions up to 2048 px. Both use bilinear filtering.
- Previous individual hero frames, UI idle cycles, the unused character painting and the first VFX set are retained in `Assets/Darkfall/ArtSources/ArchivedFrames`. Keep them outside `Resources` to avoid bundling them in the game.

## Current grids

- Equipment: `1536×768`, `6×3`, cell `256×256`.
- Potions: `1536×512`, `6×2`, cell `256×256`.
- Scrolls: `1536×512`, `6×2`, cell `256×256`.
- Heroes use an 8×4 action atlas and a 4×4 breathing atlas.
- Large directional enemy sheets use 8×4. Pick the right-facing profile from the per-sheet convention table. The nine compact creatures and three bosses use 4×3.
- `Art/Sorcery` uses four rows of four poses. The projectile core, fire impact, blood magic and ice each have a separate row.

## Standalone item exports

For a grid cell `(column, row)`, use `x = column * 256`, `y = row * 256`.

```bash
swift Tools/ArtPipeline/SliceAtlas.swift source.png x y 256 256 output.png
```

## Individual cell validation

1. Output dimensions are exactly `256×256`.
2. Corners and cell borders are transparent.
3. No pixels from adjacent cells are visible.
4. Character feet remain on the same baseline in every state and direction.
5. Every catalog `baseId` resolves to exactly one individual item PNG.
6. Inspect first, middle and last cells visually before deleting or quarantining a source atlas.

Run the automated size and border check on every final set:

```bash
swiftc Tools/ArtPipeline/ValidateSprite.swift -o /tmp/darkfall-validate-sprite
/tmp/darkfall-validate-sprite path/to/frame.png path/to/next-frame.png
```

## Legacy sources

The following cleanup tools apply to older individual-frame and chroma sources. Keep transparent runtime atlases intact and edit their manifests when a slice needs adjustment.

After extracting a generated grid, normalize every frame against the shipped directional `idle.png`.
This preserves both apparent character height and the visible foot baseline instead of independently
enlarging every silhouette to fill its cell:

```bash
swift Tools/ArtPipeline/NormalizeToReference.swift input.png direction/idle.png output.png
```

For legacy grids with a uniform `#ff00ff` matte, convert the background before slicing.

```bash
swift Tools/ArtPipeline/RemoveChroma.swift hero-grid-chroma.png hero-grid-alpha.png
```
## Cleaning generated animation cells

Generated atlases may visually resemble a regular grid while a weapon or foot from an adjacent
pose crosses the mathematical cell boundary. Never ship the raw crop. After `SliceAtlas.swift`,
run `KeepMainSprite.swift` on each 256x256 cell to retain the centered connected silhouette, then
run `InsetSprite.swift` with an 8-12 pixel inset. Finish with `ValidateSprite.swift`; every frame
must report a clean 2px alpha gutter before it is placed under `Resources/Sprites`.

When poses are not centered consistently enough for mathematical crops, use
`ExtractConnectedGrid.swift <alpha-sheet> <columns> <rows> <output-directory>` instead. It detects
complete silhouettes on the full sheet before assigning and centering them, so a pose crossing a
nominal cell boundary is not cut in half.
