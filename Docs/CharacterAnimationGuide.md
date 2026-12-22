# Character animation guide

## Runtime contract

- Heroes have four authored views. Keep the left and right hands distinct. Each view loads four walk, three attack and two hit frames. Down, up and right have four idle frames, while left uses one static `idle.png`.
- Hero textures import at up to 256 px. The source canvas can be larger. A single median height per view and per-frame foot registration preserve scale and ground contact. Gameplay collider sizes are independent.
- Original enemy sheets use 8 columns and 4 rows. Register the canonical right-facing row in `DirectionalSpriteAtlas`. The two sides of each enemy use the same poses mirrored in the renderer.
- The nine `creature-*` and three `boss-*` sheets use front, right and back rows. Each row has an idle, two opposing steps and a strike. Windup and hit feedback also use timing, tint and secondary effects. Boss cuts and pivots are measured separately in `BossFrame`.
- Keep the body grounded when a weapon swings or a wing moves. Inspect the spitter and overhanging weapon overrides in the measurement script after changing an atlas.
- From the project root, run `python3 Tools/ArtPipeline/measure_frames.py` with Python 3.10+, Pillow and NumPy to regenerate `Resources/Data/frame-metrics.json`. It reads source images without modifying them. Commit the manifest with the art and run `Darkfall > Validate Project`.
- To rebuild the original sound cues, use `python3 Tools/ArtPipeline/synthesize_cues.py` with NumPy. This overwrites the 18 generated WAVs. Keep music and other effects separate.

## Walk-cycle contract

1. `walk_1` — first contact pose.
2. `walk_2` — first passing pose.
3. `walk_3` — opposite contact pose.
4. `walk_4` — opposite passing pose.

Frames 1 and 3 must visibly use opposite leading legs. Frames 2 and 4 must transfer body weight
between those contacts. The head and torso may bob, but the foot-contact line must not move.

## Asset checks

- No neighbouring animation cell may leak into an exported PNG.
- Canvas, PPU, filter mode and alpha treatment are identical for the complete character set.
- Transparent gutter differences are handled by authored layout metadata, not by moving colliders.
- Attack flourishes, weapons and coat tails are not used to calculate the foot pivot.
- Switching direction on the same logical position must not make the actor float or sink.
- Spawn scale and animated scale must be identical; animation code never silently resizes actors.
- Idle includes breathing or secondary motion without changing the contact foot.

## Acceptance pass

For every hero, enemy and boss, review idle, walk, attack and hit while facing down, up, right and
mirrored left. Test direction changes while moving, movement into walls, attack during movement and
return from hit to idle. A clip is accepted only when scale, pivot, phase and gameplay hit direction
remain stable.
