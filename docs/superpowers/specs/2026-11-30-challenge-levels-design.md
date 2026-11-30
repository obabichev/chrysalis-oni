# Challenge levels: Arena and Shooting Range (design)

Approved in conversation 2026-11-30: own rooms built in code; a fixed set of waves; menu entry "Challenges".

## Goal

Two bonus levels outside the story, built with our engine, to show it to the people we share the game with:

- **Arena**: a room where waves of enemies arrive, from one worker up to Muro; melee focus; some cover.
- **Shooting Range**: a long hall with many obstacles, weapons and ammo laid out, waves of armed enemies at range.

Both open from the main menu, with no slot, no autosaves, no saves inside.

## Constraints

- No Bungie data in the repo: level descriptions are our own text files; characters, weapons, textures, sounds come
  from the player's data folder at run time, as for the story (AE and vanilla both work).
- No changes to the story levels' behaviour. All story checks (levels 54/56, walk-levels, saves, fights…) stay as they
  are.
- Simulation stays deterministic per tick (same rules as the story), so headless runs are reproducible.
- FPS ≥ 60 after --settle=300 on the user's machine (M1 Max), as for story levels.

## 1. Room builder

A level is a list of shapes in a text file (`game/challenges/<name>.level`, our own format, documented in
`docs/formats/challenge-levels.md`):

- `floor`, `wall`, `box` (crate), `pillar`, `low_cover`, `platform`: axis-aligned boxes with position, size, a
  texture name from the player's data (e.g. a warehouse concrete or metal texture), and UV scale;
- `light` (ambient and a few point/directional lights), `spawn` points (named, for the director), `player_start`,
  `item` (weapon / ammo / hypo placed at start), `sky`/fog colour.

From this list we build, through the same paths the story levels use:

- the visible geometry (Godot meshes with the data's textures; missing texture → a neutral fallback and a log line);
- collision (the same character/particle collision the story uses);
- navigation for the AI: one room (or a few rooms, one per hall section) with a grid; boxes, pillars and walls are
  blocked cells, low cover is blocked for walking. The story's grid search and planner run on it unchanged;
- simple lighting.

A level outside the play area (fell off / out of bounds) counts as a defeat (§4).

## 2. Wave director

Our own code instead of BSL. It reads the waves from the same level file:

```
wave 3
  spawn guard_a  class=<data class>  at=north  weapon=none  hypo=yes
  spawn guard_b  class=<data class>  at=east
  pause 5
```

- A wave starts with a "Wave N of M" message, spawns its enemies at the named spawn points (out of the player's sight
  where the layout allows), and sets them hostile and hunting her (the story's melee/gun AI, no scripts).
- One enemy per wave carries a hypo (`hypo=yes`; if none is marked, the director picks the first). Weapons given
  with `weapon=` drop on death as in the story.
- The wave ends when all its enemies are dead; then a pause (default 5 s), then the next wave.
- Stuck enemy: an enemy that has not reached her and has not damaged her for 30 s while alive and not fighting is
  re-spawned at the nearest free spawn point (a wave must never hang).
- Health does not regenerate; only hypos heal (as the story).
- Range only: after each wave, ammo for the weapons in play appears at the cover rows (`restock` lines in the file).
- The director's state (wave, enemies alive, timers) lives in the simulation and is fingerprinted like the rest, so
  headless checks are reproducible.

Character classes are picked from the data during implementation (by name in the data's class list) and written into
the level files; a class missing in the player's data falls back to the nearest one of the same kind with a log line.

## 3. The two levels

**Arena**: a medium room (about 40 × 40 m) with pillars and crates; Konoko starts unarmed.

| Wave | Enemies |
|---|---|
| 1 | 1 worker |
| 2 | 2 workers |
| 3 | 2 guards |
| 4 | 3 Strikers |
| 5 | 2 Strikers, 1 Black Ops with a pistol |
| 6 | 2 Black Ops |
| 7 | 2 ninjas |
| 8 | 1 elite, 2 Black Ops |
| 9 | ninja, elite, Striker |
| 10 | Muro |

Weapons are rare (one gun in a few waves); one hypo per wave.

**Shooting Range**: a long hall (about 20 × 80 m) with rows of low and high cover; 4–6 kinds of weapons and their ammo
laid out at the start near Konoko's end; enemies armed, spawning at the far end (30–60 m away); 8 waves rising from
2 guards with pistols to elite and Black Ops with heavy weapons; the last wave: snipers and 2 heavy gunners. A hypo
per wave; ammo restocked after each wave.

## 4. Menu, flow and results

- Main menu gets "Challenges" / «Испытания» → "Arena" / «Арена», "Shooting Range" / «Тир» (localised like the other
  menu strings).
- A challenge runs with no slot: no autosaves, no Continue, no suspend; the slot system is not touched.
- Difficulty is the one in Settings.
- Pause works; its menu has "Restart" and "Quit to menu" (no save options).
- Victory (last wave cleared) and defeat (death, or out of the level) show a results screen: waves cleared, time,
  enemies killed; buttons "Again" and "Menu".

## 5. Tests and checks

- Unit tests: the level file parser (good and bad input, line-numbered errors), the room builder's geometry/collision/
  grid for a small room, the director's rules (wave order, hypo carrier, end of wave, pause, stuck re-spawn, restock,
  defeat out of bounds), fingerprint stability.
- Real-data tests: every class named in the two level files exists in AE and vanilla data.
- `scripts/challenges-check.sh` (headless, added to all-checks.sh): loads both levels on both data sets, runs the
  director with an invulnerable driven player for the first waves and checks enemies spawn, reach her and die;
  plus an FPS check with --settle=300.

## Out of scope (for now)

Endless mode and high scores; our own models and sounds; a level editor; more challenge levels.
