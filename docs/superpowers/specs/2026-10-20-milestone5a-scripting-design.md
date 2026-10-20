# Milestone 5a: Level scripts, level objects, sound and cutscenes — Design

- **Date:** 2026-10-20
- **Status:** Design approved section by section 2026-10-20; awaiting review of this written spec
- **Project:** oni-nextgen (working name)
- **Builds on:** milestones [3](2026-10-12-milestone3-movement-design.md), [4](2026-10-12-milestone4-melee-combat-design.md)
  (with its §8 combat stance) and [4b](2026-10-18-milestone4b-firearms-design.md). Their principles, layering and
  error policy apply unchanged unless stated here.

## 1. Goal and scope

**Roadmap change (decided).** The old milestone 5 "AI and BSL scripting: playable levels from start to finish" is split:

- **5a (this spec):** Oni's level scripting language (BSL) running the original scripts, the level objects scripts
  drive, script-controlled characters, cutscenes, basic sound with subtitles, level flow and checkpoints.
- **5b (later spec):** real enemy AI — perception, alarms, patrol/combat behaviour from the data, path finding,
  turrets, hearing.

Until 5b, enemies spawned by scripts fight with the milestone 4/4b sparring brain.

**Goal:** level 1 (`level1_Final`, IGMD `EnvWarehouse`: the training, then the warehouse) is playable from start to
finish, and its end loads level 2 with level 2's opening running.

| In scope | Out of scope |
|---|---|
| A BSL parser and interpreter running the original `.bsl` files read-only from the user's data | Rewriting or converting scripts; any script text in the repo |
| The script commands levels 1 and 2 use; every other command warns once and returns a default | Completability of levels other than 1 (they must load and run their scripts without errors only) |
| Doors, consoles, trigger volumes, scripted scenery (show/hide/animate, forcefields), breakable glass and objects | Turrets (none in level 1; 5b) |
| Script-spawned characters, paths followed in straight lines, scripted animations, dummies' training behaviour | Path finding around obstacles, perception, alarms, real combat AI (5b) |
| Cutscenes: letterbox, input lock, camera interpolation and camera animations, recorded character moves (films), fades, a skip key | — |
| Sound: decoding Oni's sounds, positional effects, dialogue, music, ambient loops; footsteps, combat, weapon and door sounds named by the data | Reverb, occlusion, AI hearing (5b), surround mixing polish |
| Subtitles and script text messages | Localisation beyond what the data holds |
| Objectives and target marker, checkpoints at save points, level end → next level | Full save/load menu, settings menu (milestone 6) |
| Intro/outro videos, only if cheap (optional) | — |

### Done when

1. The parser reads every `.bsl` file of both data sets (vanilla and Anniversary Edition) without errors.
2. Levels 1 and 2 run their scripts with zero script errors and only allow-listed unknown commands; every other level
   loads and runs its scripts for the check's duration without an interpreter error.
3. A scripted level 1 playthrough check (scripted input plus script cheats for fights needing skill) goes through the
   training, opens the doors, triggers the cutscenes and reaches the level end, then level 2 loads and its opening runs.
4. Walk, duel and range checks stay green; FPS ≥ 60 after `--settle=300` in level 1 with scripts running.
5. The user has played level 1 start to finish and seen level 2's opening.

## 2. Key facts that shape the design

- Level 1's scripts are 7 files, about 3,600 lines. Most-used commands: `sleep` (315), `sound_dialog_play_block`
  (115), `message`/`message_remove` (186), `trigvolume_enable` (83), `ai2_spawn` (83), `particle` (167),
  `ai2_dopath` (42), `ai2_setjobstate` (35), `cm_interpolate` (33+11 blocking), `env_show` (30), `door_unlock`/`lock`
  (43), `chr_animate` (23), `chr_wait_animtype` (23), `cinematic_start`/`stop` (31), `fade_in`/`out` (29),
  `lock_keys` (14), `fork` (12), `dum_train_*` (40), `playback` (20), `cm_anim` (9), `cutscene_sync` (9).
- Every script waits on the game: sleeps in ticks, blocking dialogue, blocking camera moves, waiting for animations
  and deaths. Script execution must therefore be cooperative and tick-driven, inside the deterministic 60 Hz world.
- Characters marked "not initially present" in the level are spawned by scripts; today every placed character appears.
- The level 1 forcefields are particles plus collision that scripts switch off; today they are invisible walls.
- The leaked engine source may be read to understand behaviour (cited [L], described in our own words), never copied.

## 3. Architecture

### 3.1 Script engine (`OniNextgen.Scripting`, new, no Godot)

- **Parser:** `.bsl` text → syntax tree, with file and line on every node. Language: `func` definitions with typed or
  `void` parameters and return types, `var` declarations with types `int`, `float`, `bool`, `string`, `if`/`else`,
  `return`, `fork`, `sleep N`, operators `eq ne and or not`, arithmetic and comparisons, and `iterate`/`schedule` if
  levels 1–2 use them. The survey pins the exact grammar against every `.bsl` file of both data sets.
- **Interpreter:** each running function is a lightweight task (an explicit state machine, no threads). Tasks are
  stepped in a fixed order once per world tick; `sleep`, blocking dialogue, blocking camera moves and waits pause only
  their own task. Global variables are evaluated at load, then `main` runs.
- **Command registry:** command name → handler with typed parameters. Game systems register their commands through
  narrow interfaces (doors, characters, camera, sound, text, level), so the interpreter is testable without Godot or
  data. Events (trigger volume entered, console used, character died) call script functions by name.
- **Error policy:** an unknown command logs one warning per name and returns the type's default value. A runtime
  error (wrong type, unknown variable) logs file and line and ends that task only; the game keeps running.
- **Debugging:** `dprint` goes to the debug overlay; an optional console (backquote key) runs one line of script;
  `--script-trace` logs every command call.

### 3.2 Level objects (`OniNextgen.Simulation` + formats)

All read from the level data and addressable from scripts by name or ID.

- **Doors:** open when a character approaches and close after a delay, with the original door animations; scripts
  lock and unlock them; a locked door shows its locked light and stays shut; a closed door blocks movement and shots.
- **Consoles:** near an active console a prompt shows the action key; pressing it plays her console animation,
  switches the console screen to "used" and runs the console's script. Scripts activate, deactivate and reset them.
- **Trigger volumes:** invisible boxes that call their script function when a character enters, filtered (player only
  or by team/group), once or every time; scripts enable, disable and reset them; the F9 collision view draws them.
- **Scripted scenery:** object groups and animated scenery that scripts show, hide or animate (`env_show`,
  `env_setanim`), including level 1's forcefields becoming visible and switching off on cue; `particle` commands
  start and stop level particle effects.
- **Breakable glass and objects:** shots and blasts break them (the gap left by milestone 4b). Doors and consoles
  absorb hits.
- **Scripted items:** scripts create and delete weapons and power-ups through the 4b item system.

### 3.3 Characters under script control

- **Spawning:** "not initially present" characters stay out until a script spawns them, with the level's stored setup
  (class, team, weapon, health, starting script).
- **Script control:** follow a path (`ai2_dopath`, points with waits and loops), walk/run/face to a point, play a named
  animation and wait for its type (`chr_animate`, `chr_wait_animtype`), teleport, delete, set health, ignore the
  player, invulnerability. Movement between path points is straight-line with wall sliding (no path finding: 5b).
- **Stand-in fighting:** an enemy with no script task driving it uses the sparring brain and attacks Konoko when near
  and visible. Training dummies follow the scripted `dum_*` behaviour (block, throw on command).
- **Deaths:** notify scripts (waits on deaths work), drop weapons (4b), bodies fade after a while as in the original.
- **Konoko:** scripts lock her keys, make her move or animate, give weapons and health. Her death fails the level: a
  screen offers "Retry from last save point" and "Restart level", with no penalty.
- **Debug:** a key shows each character's name, team and current script task above its head.

### 3.4 Cutscenes and camera

- `cinematic_start`/`stop`: letterbox bars slide in/out, Konoko's input is locked, the HUD hides.
- Camera: `cm_interpolate` (to a named camera spot over N frames; `_block` waits), `cm_anim` (play a recorded camera
  animation from the level data), `cm_reset` (back behind Konoko with a short blend).
- Films: `playback` and animation sequences play recorded character movement from the level data, synchronised with
  the camera by `cutscene_sync`; a character in a film ignores its brain.
- Fades: `fade_out`/`fade_in` to and from black; letterbox without input lock where scripts ask.
- **Skip (modern):** Esc or Enter during a cutscene runs it to its end immediately and invisibly (no drawing, no sound,
  dialogue skipped), leaving camera, characters and doors exactly as if it had played. Determinism makes this safe.
  Ignored outside cutscenes and during a cutscene's first half second.
- Intro/outro videos (`intro.bik`, `outro.bik`, Bink): optional; if done, converted once with ffmpeg into a local cache
  (never committed) and played by Godot's video player; skipped when ffmpeg is missing.

### 3.5 Sound

- **Formats:** decode the level's sound records and sample data (ADPCM and raw PCM, sound groups, ambient loops, impulse
  sounds); the survey pins both vanilla and AE layouts. Decoded at level load; nothing is cached in the repo.
- **Playback (Godot):** positional sounds through 3D audio players (distance attenuation); dialogue and music
  unpositioned. Buses: master, effects, dialogue, music, volumes saved in the settings file (menu in milestone 6).
- **Script sounds:** `sound_dialog_play` / `_block` (waits for the line), `sound_music_start` / `stop` / `volume` with
  fades, ambient start/stop and impulse sounds by name.
- **Subtitles:** dialogue shows its subtitle text from the level data if the survey finds it; on by default. Script
  `message` and `text_console` text uses the same text display.
- **Game sounds named by the data:** footsteps (animation sound markers, floor material), melee swooshes and impacts,
  weapon fire/reload/impact/explosion (4b weapon and particle data), doors. Nothing invented.
- Sound events record position and loudness for 5b's hearing.

### 3.6 Level flow

- **Objectives:** `objective_set` / `target_set` (and diary text where set) show briefly on change; a play key (picked
  by the plan from the free keys) re-shows the current objective. `target_set` draws a small waypoint marker (a modern
  hint, switchable in the settings file).
- **Checkpoints:** `save_game` / `my_save_point` record a checkpoint (level, save point number, Konoko's health, weapon
  and ammo). Restart reloads the level and resumes the script from that save point's branch, as the original did.
  Saved in Godot's user folder; the full save/load menu is milestone 6.
- **Level end:** the end-of-level command loads the next level with the loading screen; Konoko keeps what the original
  kept.
- **Launch options:** `--level=N --play` unchanged; `--from-save=K` starts at a save point; `--no-scripts` gives the
  current sandbox. Sparring keys (G, X, F10…) and B (weapon row) stay as debug tools.

## 4. Testing and verification

- Parser and interpreter unit tests without data (grammar, tasks, sleep, fork, blocking calls, error policy).
- A real-data test parsing every `.bsl` file in both data sets.
- `scripts/script-check.sh`: each level headless for a few minutes of game time; reports unknown commands and errors;
  levels 1 and 2 must have zero errors and only allow-listed unknown commands.
- A level 1 playthrough check (scripted input plus script cheats) reaching level 2's opening.
- Format tests for doors, consoles, trigger volumes, films, camera animations, sounds and subtitles against OniSplit
  output where OniSplit exports them.
- Walk, duel and range checks stay green; FPS ≥ 60 after settle.

## 5. Risks and open questions

- **Script semantics** (task ordering, what blocks, return-value conventions) are only partly documented; the survey
  reads the wiki, OniSplit and, for behaviour only, the leaked engine [L].
- **Film and camera-animation formats** may need decoding work beyond OniSplit's exports.
- **Sound formats** differ between vanilla (Mac/PC) and AE; ADPCM variants must be pinned.
- **Checkpoint resume** depends on how `main` branches on the save point; the survey confirms it for levels 1–2.
- **Skip** depends on every cutscene command being runnable without rendering; anything that waits on real time
  (not ticks) must be found.

## 6. Order of work (for the plan)

1. Survey: BSL grammar and semantics, the command list levels 1–2 use, doors/consoles/trigger volumes/objects/films/
   camera animations/sounds/subtitles formats; amendments to this spec (§7).
2. Parser and interpreter with the command registry and error policy; real-data parse test.
3. Level objects: trigger volumes, doors, consoles, scenery/forcefields, breakables, scripted items.
4. Script-controlled characters: spawning, paths, animations, deaths, Konoko control, stand-in fighting, dummies.
5. Sound decoding and playback; dialogue, music, subtitles, messages; game sounds.
6. Cutscenes: cinematic mode, camera commands, films, fades, skip.
7. Level flow: objectives, target marker, checkpoints, death screen, level end → next level.
8. Script check and level 1 playthrough check; docs; optional intro/outro videos.
