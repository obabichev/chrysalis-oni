# Challenge levels (our own format)

Bonus levels outside the story (challenge spec `docs/superpowers/specs/2026-11-30-challenge-levels-design.md`): a room
built from boxes and a fixed list of waves, in `game/challenges/<name>.level`. Nothing in these files comes from the game
data: textures, characters, weapons and sounds are named, and found in the player's data folder at run time.

## Syntax

One statement per line; `#` starts a comment; attributes are `key=value` (no spaces around `=`); vectors are `x,y,z`
without spaces, in **metres** (Oni units = metres × 10; +Y up, the CHAR convention: facing 0 looks along +Z, 90 along
+X); colours `r,g,b` from 0 (1 is full); pauses in seconds. Errors name the file and line.

| Statement | Meaning |
|---|---|
| `name NAME` | the level's id (`arena`) |
| `number N` | 90 and up; seeds the AI as a level number would |
| `host N` | the level file whose textures (then level0's) the shapes use; default 1 |
| `sky r,g,b` | the background colour when no fog colour is set |
| `fog r,g,b` | the fog colour (its start and end stay the engine's) |
| `floor`/`wall`/`box`/`pillar`/`low_cover`/`platform at=x,y,z size=w,h,d tex=NAME [uv=F]` | an axis-aligned box: `at` is the centre of its **bottom** face, `size` its full extent, `tex` a TXMP name without the prefix, `uv` repeats per metre (default 0.5) |
| `light ambient color=r,g,b` | added everywhere |
| `light point at=x,y,z color=r,g,b range=M` | falls off as (1 − d / range)², times the facing |
| `light sun dir=x,y,z color=r,g,b` | the direction it shines along, times the facing |
| `spawn NAME at=x,y,z [facing=D]` | a spawn point (before the first wave) |
| `player_start at=x,y,z [facing=D]` | Konoko's start (class `konoko_generic`, unarmed) |
| `item weapon NAME at=…` / `item ammo\|cell\|hypo\|shield at=…` | lying at the start |
| `restock ammo\|cell\|hypo\|shield at=…` | put down after every wave but the last, unless one of that kind already lies within 1 m |
| `wave N` | waves count from 1, in order; only `spawn` and `pause` lines follow |
| `spawn NAME class=C at=POINT [weapon=W\|none] [hypo=yes\|no] [combat=N] [melee=N] [health=N]` | an enemy (inside a wave) |
| `pause S` | the pause after this wave (default 5) |

Exactly one enemy per wave carries the hypo (dropped at its death); with none marked, the first does.

## How a level is built

- **Geometry**: every box face but the bottom becomes quads of at most 4 × 4 m (so the vertex light reads), wound as
  Oni's (counter-clockwise from outside), with planar UVs (`uv` per metre) and the lights baked into the vertex colours.
  The story's `LevelGeometryBuilder` and `LevelCollisionBuilder` make the drawn groups and the character, shot and sight
  collision from them. A texture the data lacks is a neutral grey, with a log line.
- **Navigation**: one room over the floors, a 4-unit grid with origin two cells outside its box (as the data's): cells off
  the floor are danger with four border rings inward, cells within 2 units of a box higher than a step are impassable,
  their clear neighbours near wall (ai.md §5).
