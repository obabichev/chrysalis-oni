# Milestone 5a: Level scripts, level objects, sound and cutscenes — Design

- **Date:** 2026-10-20
- **Status:** Approved 2026-10-20; §7 added after the format survey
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

## 7. Amendments after the format survey (2026-10-20)

The survey pages are `docs/formats/bsl.md`, `level-objects.md`, `scripted-characters.md`, `cutscenes.md` and
`sound.md`; each ends with its proposed amendments, all accepted here unless stated otherwise. Where this section
and §1–§6 disagree, this section wins.

**User decisions (2026-10-20)**

1. **Use key = Ctrl, as in Oni.** Crouch becomes Shift and C only (Ctrl leaves crouch). Ctrl uses consoles, talks to
   neutral characters and opens manual doors, priority console > neutral > door; a prompt shows what it will do.
2. **Text comes from the user's files.** Subtitles, `message` text, console pages and objectives are shown in the
   data's language (Russian, Windows-1251, in the user's set) with a Cyrillic-capable font; subtitles on by default.
3. **Routes: straight lines plus an unstick rule.** A character slides along walls and, stuck for about 2 s, skips to
   the next path point. The measured blocked legs (37% in level 1, 52% in level 2) become 5b's first path-finding
   test set.

**Script engine (§3.1)**

4. Grammar as `bsl.md`: old-style calls end at the line break, `#` comments do not end a line, bare names fall back to
   their spelling as strings, `f`-prefixed numbers, optional `;`, optional return type and parameter list; `else`,
   `return`, `and`/`or`/`!`, string literals and `schedule` are cheap and kept; `iterate` is parse-only. Lenient
   unterminated strings (one AE file). IGMD folders are matched case-insensitively.
5. Scheduling (R-BslTask, R-BslEvents): a new task (`fork`, event, `main`) runs at once until it blocks; kept tasks
   resume in slot order in a script phase after the AI update and before doors and characters; trigger-volume,
   console and death calls run at the end of the pass that raised them and receive the character's name (functions
   declared `void` are accepted too).
6. **Blocking:** a `*_block` command waits for the *previous* use of its resource, then starts and returns.
   Only `playback_block`, the `chr_wait_*`/`cm_wait` waits and the modal screens hold a task. `chr_wait_*` are
   re-checked every tick and see overlay animation types; BSL animation-type names go through a name table
   (`Reload_Rifle` → `ReloadPhaseRifle`, …).
7. Error policy: every command the data uses exists in the engine. The six lone names in levels 1–2
   (`sound_dialog_play_pause`, `sleep7`, `rating`, `dprint_disable_obj_trig_1_active`) are silent no-ops
   (R-BslLoneName). References to objects the data lacks (missing consoles, trigger volumes, particle tags) are
   allow-listed warnings, not script errors. The AE `roof` and `neuro` folders are bundled mods: their script errors
   are reported but do not fail the check.
8. **Original-engine bugs are not copied** (ruling): e.g. the assignment that leaks past a skipped branch after a local
   `var` (level 1's `need_ammo` prompt). Each such case is listed in `bsl.md` and pinned by a test.

**Level objects (§3.2)**

9. Doors are the door's environment quads (made solid and visible at start, hidden when open) plus animated panels
   (OBOA driven by the class OBAN): 50 ticks to open, held at least 180, 50 to close, radius 30 units, any living
   character; 16 doors per level open only with the use key. Closed doors stop shots. There is no automatic lock
   light: lock lights are scripted environment particles (load ONLV ENVP).
10. Consoles: the screen is drawn separately (inactive/active/used texture); usable geometry and walk-up as
    `level-objects.md`; an inactive console accepts the use key but only plays a sound; the prompt shows only for
    active, unused consoles.
11. `env_show` hides drawing *and* collision of a group; showing repairs broken glass. Animated scenery (OBOA:
    `obj_create`, `env_anim`, `env_setanim`) joins the scope. Breakables are glass panes only (any particle damage
    breaks one). Laser triggers (TRIG) are in scope for level 1's slide lesson; level 2's trigger→turret events are
    accepted stubs until 5b.
12. Render fixes carried by 5a: DoorFrame quads are not drawn; level 2's start-hidden group 555 is hidden by `main`.

**Characters (§3.3)**

13. No dummy-specific code: the training dummies are five `ninjabot` placements driven by ordinary commands;
    `chr_death_lock` plus `chr_set_health` on a dead character revives it.
14. A minimal neutral interaction (NEUT) is in scope: level 1 cannot be finished without one talk (it activates the
    console that opens the warehouse). An `ai2_doalarm` stand-in (run to the console, use it) is in scope.
15. Stand-in fighting targets any hostile character using Oni's team numbers and friend-or-foe table; teams are mutable
    (`chr_changeteam`, also on the player).
16. **Bodies never fade** (original behaviour, replacing §3.3's claim): they stay in a per-level corpse ring (19
    slots in level 1); `combat.md`'s fade numbers came from unused variables and are corrected.
17. Konoko's death runs her die script (about 480 ticks with a fade); the retry/restart screen appears on `lose`.
    `lock_keys` names the keys still *allowed* and masks buttons only (mouse look stays); `input 0` blocks everything.
18. Legacy creation: AISA setups (`chr_create 1050`, level 2's Muro), `chr_focus`, `ai2_takecontrol` (AE level 2).
    The CHAR Spawned flag is run-time state and ignored.

**Cutscenes (§3.4)**

19. Letterbox, input lock, HUD hiding, AI passivity and the cinematic holster come from `begin_cutscene`/
    `end_cutscene` (and `letterbox`, `input` alone); `cinematic_start`/`stop` are sliding portrait inserts. Letterbox
    bars are 75/480 of the screen height and slide over 60 ticks; fades count ticks.
20. Camera: targets are frame 0 of named OBAN instances with ease-in/out; `cm_anim` plays an OBAN one frame per tick;
    stored quaternions are conjugated (as TRAM); fixed 45° field of view in cutscenes; `cm_reset` is an instant cut;
    `cm_orbit`, `cm_detach` and `chr_envanim` are in scope, `cm_jello` an allow-listed stub.
21. **Films are recorded input** played through the normal character controller for any character (R-FILM-INPUT);
    `playback` modes snap, stay or glide (`interp`, refused beyond 80 units). `cutscene_sync` is a no-op (both run on
    the same ticks). Missing films (the patrol scripts' `alarm*`) warn and continue.
22. Skip covers `begin_cutscene` spans and `input 0` sequences, stops at `letterbox 0`/`end_cutscene`, modal screens
    and level end; sound commands update state silently. Only modal screens and dialogue lengths touch real time;
    dialogue lengths come from the stored sample durations in ticks.
23. Intro video: only `intro.bik` matters (vanilla; AE has none); ffmpeg is installed, so it is in scope as a cheap
    item.

**Sound (§3.5)**

24. Samples are MS-ADPCM (22.05 kHz mono/stereo, 44.1 kHz mono) plus one AE PCM sample, decoded lazily with a per-level
    cache. Music is an ambient (same records and commands); `sound_music_stop` ends the segment and plays the out
    sound; volume fades are linear over seconds.
25. Dialogue: a plain `sound_dialog_play` is dropped while a line plays; `sound_dialog_play_block pause` waits for the
    current line; `sound_dialog_play_interrupt` is added; a line ends after its stored duration in ticks.
26. Placed sound volumes (117 in level 1, 75 in level 2) supply most ambience. Listener: Konoko's head (the camera in
    cutscenes); data distances in feet (×3 units), linear falloff; volume → dB as the original (−33.3 dB × (1 − v)).
27. Game-sound sources as `sound.md` §: TRAM sound lists, sound-animation tables, ONCC pain sounds, footsteps by
    floor material, particle sound actions, door classes, triggers, game-settings event sounds.
28. `text_console` is a modal paged reader that pauses the game; `splash_screen` is modal; both auto-dismiss in
    headless checks and in skips. `message` has its own area with timers and colour markup.
29. Audio uses its own random generator and tick-based timers so it never perturbs the deterministic world.

**Level flow (§3.6)**

30. Checkpoints store position, facing, health (and pending hypo), all inventory counts, keys, LSI and the three weapon
    slots with magazines; `save_point` is an engine variable `main` reads; level 1's save point 1 (skip training)
    exists from the start.
31. Level 1 must-haves added: the countdown timer (`timer_start`, HUD countdown, tick sound, function at 0) and the
    modal screens. Objectives: `OPge` → `IGPA` → `IGPG` → `IGSt` text, the `new_objective` prompt and event sound,
    `objective_set N silent`.

**Testing (§4)**

32. Sound oracles: our WAV header decoded by ffmpeg's `adpcm_ms` (bit-exact) and the stored `Duration`; OniSplit's WAV
    export is wrong for 44.1 kHz samples.
