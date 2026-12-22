# Character animation guide

## Runtime contract

- Each of the three heroes has action, idle and strike atlases in `Resources/Sprites/Directional`. The original action and idle rows face down, right, left and up. Keep authored shield and weapon handedness on both sides.
- Action columns 0–7 hold the ready stance, four strides, anticipation, contact and recovery from damage. Movement plays columns 1, 2, 4 and 3. The dedicated strike sheet uses six poses per row, facing down, right and up. Mirror the side row when facing left. The contact phase begins at 80 ms.
- Each idle row has four poses. The character settles after 0.38 seconds and breathes on a ten-beat cycle. Store previews use the same poses with unscaled time and registered feet.
- The nine atlases contain 198 hero poses. Import them at native dimensions with bilinear filtering, no mipmaps, and the 2048 px upper limit. Recheck face, grip, boot and hem positions whenever changing the source. Collision stays in logical dungeon units.
- Original enemy sheets use 8 columns and 4 rows. Register the canonical right-facing row in `DirectionalSpriteAtlas`. The two sides of each enemy use the same poses mirrored in the renderer.
- The nine `creature-*` and three `boss-*` sheets use front, right and back rows. Each row has an idle, two opposing steps and a strike. Windup and hit feedback also use timing, tint and secondary effects. Boss cuts and pivots are measured separately in `BossFrame`.
- Keep the body grounded when a weapon swings or a wing moves. Inspect the spitter and overhanging weapon overrides in the measurement script after changing an atlas.
- From the project root, run `python3 Tools/ArtPipeline/measure_frames.py` with Python 3.10+, Pillow and NumPy to regenerate `Resources/Data/frame-metrics.json`. It reads source images without modifying them. Commit the manifest with the art and run `Darkfall > Validate Project`.
- Run `python3 Tools/ArtPipeline/synthesize_encounters.py` with NumPy and SciPy to rebuild the seven spatial event sounds.
- Run `python3 Tools/ArtPipeline/synthesize_combat.py` with NumPy to rebuild the 42 contact sounds. Each `ContactSound` value has three variants indexed from 0 to 2. Validation checks for a transient in the first 20 ms of each imported clip.
- Trigger weapon air during windup. Let the damage receiver choose the impact after reflection, immunity and barrier checks. A projectile that hits a wall plays its wall contact separately. An expired projectile stays silent. The sound path is independent of the spark particle budget.
- Four contact voices serve hero actions and incoming hits, and four serve other nearby sources. Identical area hits share a short time window. A louder source can still replace a quiet one. Use the SFX slider to verify silence while the music continues.
- To rebuild the original sound cues, use `python3 Tools/ArtPipeline/synthesize_cues.py` with NumPy. This rebuilds 28 one-shot WAVs plus five 13-second ambience loops. Spatial effects pan according to isometric screen position and lose level behind obstacles. Keep music and other effects separate.

## Walk-cycle contract

1. Column 1 — first contact pose.
2. Column 2 — first passing pose.
3. Column 4 — opposite contact pose.
4. Column 3 — opposite passing pose.

Beats 1 and 3 must visibly use opposite leading legs. Beats 2 and 4 must transfer body weight
between those contacts. The head and torso may bob, but the foot-contact line must not move.

## Asset checks

- No neighbouring animation cell may leak into an exported PNG.
- Compute pixels per unit from the registered body height. Maintain the same visual scale across directions.
- Transparent gutter differences are handled by authored layout metadata, not by moving colliders.
- Attack flourishes, weapons and coat tails are not used to calculate the foot pivot.
- Switching direction on the same logical position must not make the actor float or sink.
- Spawn scale and animated scale must be identical; animation code never silently resizes actors.
- Idle includes breathing or secondary motion without changing the contact foot.

## Acceptance pass

For every hero, enemy and boss, review idle, walk, attack and hit while facing down, up, right and
left. Only mirror sheets with a canonical side row. Test direction changes while moving, movement into walls, attack during movement and
return from hit to idle. A clip is accepted only when scale, pivot, phase and gameplay hit direction
remain stable.
