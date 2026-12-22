# Darkfall Depths — visual chapters

The run has no hard final depth. A boss arena appears every 10 levels. Defeating its guardian and continuing starts the next visual chapter.

| Depths | Biome | Visual identity |
|---|---|---|
| 1–10 | Ashen Catacombs | worn neutral stone, ash, warm fire |
| 11–20 | Ember Vaults | scorched basalt, iron ribs, ember fire |
| 21–30 | Drowned Crypt | wet blue-grey slate, verdigris, cold witchlight |
| 31–40 | Charnel Gardens | roots, mineral remains, moss and sickly green light |
| 41–50 | Obsidian Sanctum | ritual obsidian, dark metal, muted violet flame |

## Signature inhabitants and decor

Each chapter keeps the shared underground enemy pool and adds a local inhabitant with a 42% selection weight whenever that biome is active:

- Ashen Catacombs — Ash Warden.
- Ember Vaults — Ember Revenant.
- Drowned Crypt — Drowned Sentinel.
- Charnel Gardens — Spore Stalker.
- Obsidian Sanctum — Obsidian Acolyte.

The four late-game chapters each own a 12-prop atlas: lantern, altar, urn, crystal, rack, container, conduit, statue, basin, post, obelisk and rubble. Ashen Catacombs retain the original 12-prop dungeon set. Pools use both clutter and structural placements, and biome lantern/crystal slots register matching dynamic light sources.

After depth 50 the five visual chapters repeat while gameplay scaling continues. Boss definitions currently cycle through the three catalogued bosses.

## Regional encounters

In addition to the chapter landmark, a regular floor can fit a second event at a free room edge. Its apron connects to one existing passage. The new floor cells are reserved before clutter placement. The event appears on the map in ivory once discovered. Press E at the mechanism.

| Chapter | Space and action | Outcome |
|---|---|---|
| Ashen Catacombs | Ring the bell in a transept. Two sarcophagi open in succession. | Defeat both keepers to release the burial offering. |
| Ember Vaults | Start the stamping line. Watch the marks under the three hammers. | The blows hurt combatants on either side. Collect the casting at the crucible. |
| Drowned Crypt | Turn the winch and wait for the vessel to cross the inlet. | Use the winch again to claim the cargo. |
| Charnel Gardens | Pluck the heart fruit for immediate healing. | Dodge three spores that target successive positions. Their venom also affects ordinary enemies. |
| Obsidian Sanctum | Step through a linked mirror across the star well. | First passage yields gold. The return link stays active. |

On ordinary floors the generator receives the preceding ordinary area, even across a boss. When a smaller random layout would break progression, it fits additional bays with an empty buffer behind them. At depth 51 the recurring chapters use a larger base grid and a gentler growth curve. Enemy count still caps at 80 and both health and damage continue to scale.

## Layout and landmark choices

| Chapter | Route | E | Shift+E |
|---|---|---|---|
| Ashen Catacombs | Branching crypt with side vaults | Barrier | Gold and awakened skeletons |
| Ember Vaults | Two foundry aisles with cross-links and service bays | Cool the channels | Damage bonus for 30 s |
| Drowned Crypt | Staggered islands and crossings | Drain the channels | Speed bonus for 30 s |
| Charnel Gardens | A ring and branching groves | Cleanse and heal | Life steal for 20 s |
| Obsidian Sanctum | Paired chapels and a central crossing | Survey the floor and exit | Invisibility for 12 s |

Each landmark grants one choice for the current floor. On touch devices the two choices appear as buttons. A rotating nine-floor encounter schedule selects shrines, ossuaries, elite arenas and a mimic lair. The tenth floor uses a separate arena with a locked exit.

## Growth and environmental feedback

Ordinary floors gain playable branches, crossings and side rooms. The endpoint is selected on the connected floor graph in the four later chapters. The 5,000-seed suite samples each depth 100 times. Run `python3 Tools/check_progression.py` after the audit to compare mean area and route lengths. Individual floors vary and guardian arenas have their own dimensions.

The generator extends selected rooms into available space after repairing corridors. The
catacombs use shallow four-cell bays, the foundry has broad galleries, the crypt has
stepped apses, the garden has offset wings and the sanctum has wide recessed ends.
The first room keeps its single door. A solid border separates each extension from
other walkable regions. See [the masonry atlas layout](Docs/DungeonArtPass.md#runtime-masonry-in-111)
for surface variants, footprint and sorting rules.

The columns of `Art/ChapterDetails` and `Art/Breakables` follow chapter order. Their registration and wall projection live in `ChapterDressing`. Standards and reliefs hang on interior wall faces. Debris and vessels avoid reserved cells, stairs, doors and hazards. A vessel can crack and collapse once via interaction, footsteps, a dash, melee, a spell or a projectile. Vessels have no collision or rewards, so routes and the economy remain intact.

Each chapter has a separate ambient loop, movement sound and break sound. The visual weather and audio variation use independent sequences to keep them out of combat rolls.

## Extension contract

`DungeonLayoutStrategies.ForDepth` selects the logical layout and `DungeonVisualProfile.ForDepth` selects the art. Ashen Catacombs uses the branching crypt strategy. The other four route builders live in `ChapterLayouts`. Each plan goes through repair, set-piece placement, contouring, population and validation.

Each visual profile owns its floor and wall resource paths, palette, contact shadow, fire colour,
decor tint, decor pools, light spacing and decor density. `DungeonView` consumes the profile without
owning macro layout decisions.

Authored room-scale content is emitted by `DungeonSetPieceFitter`; local 3×3/5×5 substitutions are
emitted by `DungeonMiniSetMatcher`. Both reserve semantic masks before population. Runtime portal,
chests and elite placement consume those records instead of reconstructing intent from decor indices.

New floor and wall textures belong under `Assets/Darkfall/Resources/Textures/Biomes`. Keep them square, tileable, neutral-lit and free of props or baked directional shadows. New standalone decor belongs under `Assets/Darkfall/Resources/Sprites/Environment/Props`; add its index to the corresponding profile pools. Blocking props must remain away from start and exit cells.

`DarkfallBuildTools.Validate Project` verifies that every registered biome texture exists and that all five chapters resolve to different profiles.
