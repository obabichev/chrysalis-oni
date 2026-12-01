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

## The wave director

`ChallengeDirector` (a level system of the world that `LevelData.Challenge` makes) stands where a story level's BSL would.
It starts wave 1 after 2 s. Each enemy is a run-time placement created as `ai2_spawn` creates a placed one, with these
properties:
- team Syndicate, omniscient, hunting her on every contact;
- its class's CMBT and MELE ids unless `combat=`/`melee=` say otherwise;
- its weapon full with 3 spare clips and cells;
- the wave's hypo as death candy.

It is forced onto her as `ai2_attack` does.

A spawn point she can see (a clear line within 30 m) gives way to the nearest free point she cannot see. A point with
someone within 0.8 m waits a tick.

A wave ends when all its enemies are dead. The restock spots then get their power-ups (all waves but the last), the
wave's pause runs in ticks (so the pause menu freezes it), and the next wave begins.

A living enemy that has not been within 4 m of her, hurt her, hit her with a shot nor fired at her for 30 s, or has fallen
out of the room, is deleted and created again from the same placement with its health. An enemy that fires at her counts
as fighting her, so a gunman that keeps its distance and misses is not moved. It comes back at the free point nearest her that she cannot see
(else the nearest free one), never within 4 m of where it got stuck.

The level ends in three ways:
- her death loses after 1.5 s;
- leaving the room (2 m beyond its box, or 5 m under its floor) loses at once;
- the last wave cleared wins after 3 s.

The director is in `LevelWorld.StateHash`. It is never saved: a challenge has no saves, and the save format's field guard
lists it as never in a story world.

## The check

`scripts/challenges-check.sh` loads both levels on both data sets headless (`--challenge=NAME
--challenge-check=WAVES`). `ChallengeCheck` keeps her invincible, kills each enemy 30 ticks after it reached her, and
prints `challenge NAME SET: waves=W/W spawned=S reached=R killed=K respawned=X ticks=T hash=H`. It fails if a wave takes
more than two minutes, naming the enemies that never reached her, and if the run wrote any file under its save root.
`CHALLENGES_FPS=1` adds a windowed frame-rate run (`--frame-stats=10 --settle=300`, at least 60 fps).

## Known limits

- Navigation treats an overhead box as blocking its cells, even where one could walk under it.
- "Near her" (the 4 m of the reach and stuck rules) is flat distance, not a path length or a height-aware one.
- A gunman holds fire while cover blocks its line to her. A stuck armed enemy is created again at the nearest free point
  with a line of fire to her.
- An enemy whose named spawn point is taken (someone within 0.8 m) or seen by her spawns at the nearest free hidden point.
