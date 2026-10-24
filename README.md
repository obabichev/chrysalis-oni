# oni-nextgen

A non-commercial, cross-platform engine remaster for Bungie's *Oni* (2001), built with Godot 4 and C#.
**No game data is included.** You need your own copy of Oni; the engine reads its `GameDataFolder`.

## Layout
- `src/OniNextgen.Formats`: reads Oni's `.dat`/`.raw` files: levels, collision, textures, characters, animations (no Godot dependency)
- `src/OniNextgen.Simulation`: movement and combat rules: the animation lookup, the 60 Hz character controller, the
  combat world (attacks, combos, hits, blocks, throws, reactions, health), weapons and the data-driven particle engine
  (shots, impacts, explosions, homing), items, the player and sparring brains, the level world that runs the scripts,
  and the enemy AI's perception (vision, the AI-noise channel, knowledge, alert, investigation, alarms; no Godot dependency)
- `src/OniNextgen.Tools`: `onitool`, a CLI for inspecting game data
- `tests/OniNextgen.Formats.Tests`: unit tests (formats, movement, combat, weapons, particles), plus real-data tests that run when the env vars below are set
- `game/`: the Godot 4 (.NET) project: level viewer, character viewer and Play
- `docs/`: specs, plans, format notes, viewer checklists

## Setup
- .NET SDK 8 or newer, Godot 4.7.2 .NET build (`brew install --cask godot-mono`), Rider.
- The .NET SDK may be installed without admin rights into `~/.dotnet`. In that case, `export PATH="$HOME/.dotnet:$PATH" DOTNET_ROOT="$HOME/.dotnet"` before running `dotnet` or Godot.
- Environment (adjust paths to your copy):
```bash
export ONI_DATA="$HOME/dev/oni-legal-data/Oni/AE/GameDataFolder"          # viewer + onitool
export ONI_DATA_AE="$HOME/dev/oni-legal-data/Oni/AE/GameDataFolder"       # real-data tests, scripts
export ONI_DATA_VANILLA="$HOME/dev/oni-legal-data/Oni/GameDataFolder"     # real-data tests, scripts
export ONI_REFERENCE="$HOME/dev/oni-legal-data/reference"                 # OniSplit exports (outside repo)
export ONISPLIT="$HOME/dev/oni-legal-data/Oni/AE/Tools/OniSplit.exe"      # needs mono
```

## Commands
```bash
dotnet test                                   # unit tests (+ real-data tests if env vars set)
scripts/make-reference.sh                     # one-time OniSplit reference export
dotnet run --project src/OniNextgen.Tools -- list 1
dotnet run --project src/OniNextgen.Tools -- export-char konoko_generic out/konoko
```

## Run the viewer
```bash
godot-mono --path game
```
That is the only command for day-to-day use (or open `game/project.godot` in Godot .NET 4.7.2).

The compiled C# is not in git, so a fresh clone must build it once before the first run:
`dotnet build game/OniNextgen.Game.csproj` (with the `~/.dotnet` PATH above if you use it). The same build is needed
after every code change. When the assistant changes code it runs this build for you, so you only run
`godot-mono --path game`.

On first run the viewer asks for your Oni folder (or its `GameDataFolder`) and remembers it. Set `ONI_DATA` to override the
saved folder, for example `ONI_DATA="$ONI_DATA_AE" godot-mono --path game`. Press F1 in the viewer for the controls.
A Godot launched from the macOS GUI does not see your shell's `ONI_DATA`, so the folder picker is used instead.

The start screen lists the levels (with *Open level* and *Play*) and switches to the Characters mode:
- **Levels**: *Open level* (or Enter, double-click) flies through a level (WASD, Q/E, right mouse to look). Placed
  characters stand at their spots in their idle pose; characters that are not present at level start are dimmed. F4
  characters on/off, F5 class labels, F6 only the characters present at start, F7 character lighting, F9 the collision
  triangles (green edges; invisible blockers show up), Shift+F9 the AI pathfinding grids (cells coloured by type:
  green clear, yellow near wall, orange borders/semi-passable, red impassable, blue stair outlets, purple danger = no
  floor) and the room connections (white ghost, cyan door frame, blue stairs; a post at each midpoint). In Play the
  view adds the live navigation overlay (milestone 5b-2): each door connection green (open), yellow (closed, a route
  may open it) or red (no route crosses it: locked, jammed, a OneWay door's locked side), each direction drawn a unit
  towards its own room, and magenta crosses on the cells the characters stamp for the AIs' route planning.
- **Play** (button): control Konoko from the level's player start, with the
  camera behind her. The level's own scripts run (milestone 5a): characters spawn and walk their paths, doors,
  consoles, trigger volumes and cutscenes work, dialogue, music and sounds play with subtitles, and the level's end
  loads the next level (below). Keys:
  - W/A/S/D (or the arrows): move relative to the camera; W is always into the screen.
  - Mouse: look (orbits the camera around her); wheel: zoom.
  - Sprint: double-tap W (or any direction: release and press it again quickly), as in Oni, or Caps Lock (held; on
    macOS Caps Lock reports its lock state, so there it switches sprint on and off).
  - Alt: walk.
  - Shift (as in Oni) or C: hold to crouch (with a direction: crouch-walk or crouch-run). Pressing crouch while running or
    sprinting rolls or slides instead (below).
  - Ctrl: use (Oni's action key): a console in front of her, then a neutral character to talk to, then a manual door;
    the prompt at the bottom says what Ctrl will do. Tab: use a hypo. O: show the current objective again (in the
    original's objective frame). H: the original HUD help (labels for every part of both dials).
  - The HUD (docs/formats/hud.md) is the original's two round dials, redrawn sharp at any resolution: the weapon dial
    bottom left (the magazine as the weapon's own ring of rounds, spare clips up and cells down the left edge, the
    weapon icon, the compass arc toward the objective with an up/down arrow) with a large ammo number beside it (the
    magazine, /its size, and the spares below; a spinner while reloading), the health dial bottom right (health in the
    original's colour ramp, over-health, the hypo and damage shadows, hypos carried, the side a hit came from, the
    countdown). An objective marker floats over the target with its distance in metres (at the screen edge with an
    arrow when the target is off screen; it fades out close to it). Enemies you fight, or that hurt you, show a health
    bar for 4 s after the last exchange. A small "?" over an enemy means it is suspicious (it heard or glimpsed
    something and looks or goes to check), a "!" that it is alerted (it fights or panics); nothing while it is unaware
    (never over friends, the dead or during cutscenes; the setting `awareness_indicator` turns it off). Text consoles
    and the objective use the original's frames and Tahoma font.
  - Esc or Enter during a cutscene (or a scripted camera shot with her input off): skip it. The screen fades to black,
    the rest of the scene runs unseen (about a second for a long one), and play resumes where it would have; a text
    page or the level's end met on the way stops the skip there. Outside a cutscene Esc opens the level list.
  - Backquote (`` ` ``): the script console: type one line of the level's script language (BSL) and Enter runs it
    (e.g. `chr_set_health 0 200`, `give_powerup hypo 2`, `win`); ok or the error shows above the line; Up and Down
    recall earlier lines; backquote or Esc close it. L: labels over every character (name, team, what it is doing:
    its path point, fight, film or animation, and the script waiting on it; for an AI also `ai: alert · state · top
    contact`, and for anyone following a route `nav: route 2/5`, `plan`, `wait door 16`, `yield NAME`, `nopath
    NoRoute` or `straight`). F11: the AI debug overlay (each AI's vision cones, central green and peripheral blue; the
    rings of the noises AIs could hear in the last second, coloured by type; under each AI its alert, state, top
    contact and clock, then its route line; milestone 5b-2: each AI's route from its feet through its grid waypoints
    and the rooms' crossings to the goal, cyan while walking, yellow waiting for a door, orange yielding, grey queued
    for the search budget, magenta walking straight, and a red cross at a goal it found no route to).
  - Space: jump (tap for a short jump, hold for higher; no steering in the air).
  - F8: free camera and back (Konoko waits). F9: collision view (green edges of the collision triangles) with the
    trigger-volume boxes.
  - Esc: level list (Play pauses and the mouse is released; Esc again resumes). A click takes the mouse back.
  - F (or left click with no weapon drawn): punch. Right click: kick. With a direction: forward, back and side attacks; crouched: low attacks;
    running: running attacks; in the air: jump attacks, and crouch is the jump flip. Press again during an attack for
    the combos (punch, punch, punch; punch, punch, kick; kick, kick, kick; kick, kick, forward + kick). Crouch, release,
    punch (or kick) is Rising Fury (Devil Spin). Forward + punch or kick next to an opponent throws him.
  - Combat stance (no target lock, as in Oni): a punch or kick, or a hit dealt or taken, puts her in it for about 5 s
    after the last exchange. In it she faces where the camera looks, so you aim with the mouse; W/S/A/D are her forward,
    back (Oni's back run) and sidesteps, which is what makes the direction attacks and throws. Outside it she moves as
    usual. Standing in her combat stance she blocks attacks from the front.
  - A lying opponent takes one hit; further hits glance off (shown as blocked) until he is up again.
  - Lying down: a direction gets up that way; punch or kick gets up attacking. F5: respawn at the player start (full
    health, her starting weapon; the fight goes on).
  - Weapons (Oni's layout): left click fires while a weapon is drawn (hold for automatic weapons; the Campbell
    Equalizer, `w1_tap`, fires one shot per click), middle click fires
    the secondary mode (only Barabas's Wave Motion Cannon, `w11_ba1`, has one), R reloads (a spare clip or energy cell
    is spent; only R reloads: an empty weapon clicks and its ammo number pulses red with an "R" until you reload —
    the setting `auto_reload` brings back Oni's reload on a click on an empty magazine), Q picks up the
    weapon or ammo she stands next to (a held weapon is dropped for it), otherwise holsters or draws her weapon, E drops
    it. B (a testing aid) lays every real weapon (w1–w9, w11) in a row on the floor in front of her, full, each with two
    spare clips or cells; B again replaces the row. F punches with a gun drawn (a rifle butt-strikes). You aim with the camera: shots go to where the crosshair at
    the screen centre meets a wall or a character (no auto-aim); the crosshair changes shape on a character. The weapon
    dial bottom left and the number beside it show the magazine and the spares; `w1_tap` and `w3_phr` have a laser sight.
    Holstered weapons are not drawn. A forward throw next to an armed opponent while she is unarmed or holstered takes
    his gun (disarm); knockdowns and blow-ups make the victim drop it. Konoko starts armed in levels 2, 3, 4 and 18;
    weapons, clips, cells and power-ups lie where the levels place them (hypos heal with Tab; shields and cloaks are
    counted but have no effect yet).
  - Sparring partners: G spawns one in front of her (the class shown on the overlay's sparring line), [ and ] change the
    class, P makes them passive (they block and never attack or shoot), − and = change their aggression, X clears them,
    F10 opens the settings panel (also the partners' weapon: the class's own in this level, none, or one of the ten
    real weapons; armed partners keep their distance, shoot, reload and fight hand to hand up close) (the fight goes on; the mouse is free while it is open, a click in the world neither takes
    it back nor attacks, and the wheel still zooms).

  **Roll vs slide:** press crouch while *running* and she rolls forward (`KONCOMcrouch_fw`); press it while
  *sprinting* (double-tapped or Caps Lock) and she slides feet first (`KONOKOrun_slide`).

  **Death, save points and the next level:** when Konoko dies the level's own fade plays, then a screen offers
  *Retry from last save point* (Enter) and *Restart level* (R). The level's autosaves (`save_game`, shown as
  "autosave") are kept per level in Godot's user folder, one file per data set (`checkpoints-ae.json`,
  `checkpoints-vanilla.json`; on macOS
  `~/Library/Application Support/Godot/app_userdata/oni-nextgen/`), so a retry also works after quitting. When a
  level is won the next one loads at its start (level 1 → level 2 → 3 → 4 → 6 → 8 …); nothing carries over, as in
  Oni: each level starts Konoko with what it places. After level 19 Play returns to the level list.

  **Before you play:**
  - Level 1's training teaches Oni's own controls, where the mouse always turned Konoko: while a lesson waits for a
    move she faces where the camera looks (S with crouch is the back roll), and while the training locks the
    movement keys moving the mouse turns her where she stands. Elsewhere the camera turns freely as usual.
  - On macOS, Ctrl+Space (switch input source) and Ctrl+arrows (switch Spaces) are system shortcuts, so using (Ctrl)
    while jumping or with the arrow keys can trigger them instead; move with W/A/S/D.
  - The vanilla data set plays Oni's intro video first (converted once with ffmpeg if it is installed; any key skips
    it). The settings file `settings.cfg` in the same user folder holds the sound volumes (`[audio]` `master`,
    `effects`, `dialogue`, `music`, each 0–2), `[text]` `subtitles` (true/false) and `text_encoding` (empty = detect;
    e.g. `windows-1252` for an English data set that is detected wrongly) and `classic_bitmap_font` (true: the data's
    own bitmap Tahoma even where the system has Tahoma; without Tahoma, as on Linux, it is used anyway), and `[hud]`
    `target_marker` (true/false), `enemy_bars` (true/false), `awareness_indicator` (true/false, default true), `scale`
    (the dials' size, 0.3–1.5, default 0.6) and
    `mirror` (true: health on the left, the weapon on the right), and `[play]` `auto_reload` (true: as in Oni, a click
    on an empty magazine reloads when she carries a spare; default false: only R reloads).
- **Characters**: pick a class and an animation (type in the filter box). Space play/pause, Left/Right step a frame,
  the slider sets the speed (0.1×–2×), Loop and Root motion check boxes, L lighting, right mouse drag orbits, the wheel
  zooms, Esc goes back. Overlay animations (recoils, hits) play on top of the idle.

Scripted runs (arguments after `--`): `--level=N`, `--exit-after-load`, `--print-levels`, `--camera=x,y,z,yaw,pitch`,
`--screenshot=PATH` (needs a window), `--settle=N` (frames before the screenshot; use about 300 for a steady FPS
reading, since the first frames include shader compilation), `--collision`, `--nav-grid` (Shift+F9's view), `--character=CLASS` (or `all` with
`--exit-after-load`), `--anim=NAME`, `--frame=N`, `--orbit=yaw,pitch,distance`. Play: `--play` (with `--level=N`),
`--input=SCRIPT` (for example `wait:1s,forward:3s,forward+jump:20t,wait:2s`; actions `wait forward back left right walk
sprint jump crouch punch kick use hypo skip objective`, joined with `+` (`use` is Ctrl, `hypo` Tab, `skip` asks for a cutscene
skip as Esc does, `objective` is the O key), durations `s`, `ms` or `t` ticks; the run then either freezes for `--screenshot`
or prints a walk-check line and exits 0 or 5), `--spawn=x,y,z,facing` (Oni units, degrees), `--orbit` relative to
Konoko's facing, `--look=dx,dy` (turns the play camera by that much mouse motion, in pixels, every frame),
`--flip-lift` (the jump flip's optional extra lift), `--weapon-fade` (dropped weapons fade out as in the original:
after 80 s they fade over 10 s and are gone; by default they stay), `--armory` (lays out the weapon rack, as B, once
Konoko stands on the floor). Duels: `--duel=CLASS` spawns a sparring partner of a class the level
places in front of her; with `--input` (which also knows `punch` and `kick`) the run prints a duel-check line and exits
0 or 6; `--aggression=0..1` and `--passive` set the partners. Ranges: `--range=CLASS --weapon=NAME` (implies `--play`)
gives Konoko the weapon (one shot short of full, 3 spares) and spawns an armed partner of CLASS 40 units ahead with
the same weapon (`--partner-weapon=NAME` for another, `--partners=N` for up to 8); with `--input` (actions also `fire`,
`fire2`, `reload`, `swap` = Q, `drop` = E; `punch` is F) the partners hold their fire until she has reloaded and fired,
the camera aims at the nearest partner, and the run prints a range-check line and exits 0 or 7.
`--freeze-orbit=yaw,pitch,distance` moves the camera around Konoko when a scripted run freezes for its `--screenshot`
(a side view of a range). Unattended runs give up after 180 s.
Level scripts (milestone 5a): `--no-scripts` plays without the level's scripts (nobody spawns, triggers are inert,
every door is unlocked: the sandbox of earlier milestones; the walk, duel and range checks use it),
`--script-trace` prints every script task's start and end and every command with its arguments, `--from-save=K` starts
at save point K (level 1: 1 skips the training), `--exec=T:LINE` (repeatable) runs one console line before world tick T
(e.g. `"--exec=60:win"`), `--script-check=S` plays S seconds of game time and prints the script-check line (exit 0 or
8), `--labels` starts with the character labels on, `--ai-debug` with the AI debug overlay (F11) on,
`--playthrough=FILE` plays the level with a step file (below;
exit 0 or 9; with `--screenshot` a finished route saves the picture of where it stopped, so a route cut short
pictures a moment deep in the level, and still exits 9 after script errors or stubs outside the allow-list). Sound and text: `--mute` (the sound player runs, silently),
`--no-intro` (no intro video), `--keep-modals` (an unattended run shows the scripts' text pages and splash screens
instead of closing them, for screenshots; `--keep-modals=consoles` keeps only the text pages). HUD screenshots:
`--no-overlay` (no debug overlay), `--hud-help` (the HUD help shown), `--classic-font` and `--hud-mirror` (those settings
on for the run, never saved). `--input`, `--exec`, `--spawn`, `--duel`, `--range`, `--from-save` and
`--script-check` apply to the level `--level` names, not to the next level a win loads. Unattended runs keep save
points in memory and never write the checkpoint files; they never capture the mouse.

Caveats:
- The Godot editor builds C# with the system dotnet (`/usr/local/share/dotnet`, currently 6.0) and ignores `~/.dotnet`.
  If you change code, either install the official .NET 8 SDK `.pkg` (needs admin), or run
  `dotnet build game/OniNextgen.Game.csproj` before launching Godot.
- The scripts are bash (macOS's bash 3.2 is enough). On Windows use Git Bash or WSL, or set variables in PowerShell:
  `$env:ONI_DATA="C:\path\to\GameDataFolder"`.

## Scripts
- `scripts/make-reference.sh`: one-time OniSplit reference export for the real-data tests (textures, level XML, level0
  XML and Collada, per-frame animation samples, per-level character XML)
- `scripts/viewer-smoke.sh`: loads every level of both data sets in the headless viewer (with their characters) and
  builds every character class, one result line each (28 level lines and 2 character lines)
- `scripts/walk-check.sh`: in every level of both data sets, Play runs Konoko from the player start (stand 1 s, run
  3 s, jump with the key held 20 ticks, run 40 ticks, stop) and checks that she never enters level geometry, always has
  a floor under her on the ground, ends on a floor, actually ran (at least 30 units) and jumped (at least 20 ticks in
  the air), with no error in the output, at 60+ FPS; plus a climb of the level 1 stairs per data set (at least 24
  units up, no jump required). One line per run (30). Windowed by default (about 6 min, FPS measured after 300 frames);
  `WALK_HEADLESS=1 bash scripts/walk-check.sh` runs headless at a fixed 60 ticks per frame in about 30 s without the
  FPS check.
- `scripts/duel-check.sh`: in levels 1, 3, 8, 11, 13 and 19 of both data sets, Konoko duels a sparring partner of a class
  the level places (striker, comguy, tanker, ninja, red, elite) with a fixed 21-second script and checks that nobody
  enters level geometry or another fighter, both lose health, no error is printed, at 60+ FPS. One line per duel (12).
  Windowed by default (about 5 min); `DUEL_HEADLESS=1 bash scripts/duel-check.sh` runs headless in about 25 s.
- `scripts/range-check.sh`: in levels 1, 3, 8, 9, 11 and 19 of both data sets, Konoko reloads and fires each of the ten
  real weapons at an armed partner of a class the level places, who shoots back (plus one heavy-fire run per set: her
  w4_psm against three w2_sap partners), and checks that she fired, the ammo spent matches her shots, she reloaded, both
  sides took shot damage, no particle crossed a wall without a hit or was dropped, no error is printed, and the frame
  rate held: the average over the final settle frames is 60+ and it never stays below 60 for 120 consecutive frames
  while 200+ particles live. One line per run (22). Windowed by default (about 15 min);
  `RANGE_HEADLESS=1 bash scripts/range-check.sh` runs headless in about 45 s.
- `scripts/script-check.sh`: every level of both data sets plays 3 minutes of game time with its scripts running and
  prints one line per level (ticks, tasks, errors, unknown commands, stubs used, missing objects, lone names, state
  hash), the path points scripted characters skipped as stuck (`unstick`: the straight 5a mover, used only without
  navigation or from outside every room) and, since milestone 5b-2, their navigation path errors (`nopath CHARACTER
  PATH #POINT`: a point skipped after four, a pursuit or alarm run ended by one) and wall runs (`wallrun CHARACTER
  ACTIVITY`); it fails on any interpreter error, and in levels 1 and 2 on unknown commands and on stubs outside the frozen allow-list (`cm_jello`). AE's bundled mods (levels 12 and
  14) are only reported. `SCRIPT_HEADLESS=1` runs it headless (about 20 min); otherwise a windowed level 1 run per set
  checks 60+ FPS. `SCRIPT_LEVELS="1 2"` limits the levels.
- `scripts/playthrough-check.sh`: in both data sets, our own route (`scripts/playthroughs/level1.txt`, identifiers
  only) plays level 1 from the training to the warehouse's end (every lesson with the keys, fights and travel by
  cheats, cutscenes skipped), follows the level's win into level 2 and runs its opening for 600 ticks; it fails on a
  stage that does not complete, any script error, a stub outside the allow-list and, windowed, under 60 FPS.
  `PLAYTHROUGH_HEADLESS=1` runs headless (about 70 s per set); windowed takes about 4½ min per set.
- `scripts/ai-check.sh`: in levels 1 (from save point 4) and 2 of both data sets, our own scenario files
  (`scripts/ai-scenarios/level1.txt`, `level2.txt`, identifiers only, in the playthrough's step language plus
  `wait aware CHARACTER KEYWORD` and `hold CHARACTER KEYWORD for TICKS`) check what the enemies perceive with the levels'
  scripts running: walking up behind a guard goes unnoticed, sprinting draws a glance and a fight, fighting behind a
  closed door is not heard but a shot is (the guard investigates, then gives up), console 6's alarm in level 1 and the
  alarm groups of level 2; since milestone 5b-2 also the navigation stages (`wait route CHARACTER done|nopath`): a
  guard round a crate stack, one up a staircase, an alarm run to console 9 in level 1, the partner cops' path legs in
  level 2, a chase through a closed unlocked door and none through a locked one. It and the playthrough check fail on
  any `unstick`, `nopath` or `wallrun` line outside the allow-list in the script (one line each, with its reason). One
  line per level and set (4: `ai level N SET: stages S/S finished at tick T …`); it fails on a stage that does not
  complete, any script error, a stub outside the allow-list and, windowed, under 60 FPS.
  `AI_HEADLESS=1` runs headless (about 35 s); windowed takes about 2 min per run.
- `scripts/menu-check.sh`: each of our own step files in `scripts/menu-runs/` (`new-game-continue.txt`,
  `quit-in-cutscene.txt`, `load-and-delete.txt`; the step language is documented on `MenuScript`) drives the game from
  its main menu with `--menu-input` in both data sets, each run with a fresh throw-away save root and settings file: New
  Game on Hard, the playthrough route to the first save point (2), Quit to main menu, a fresh start and Continue at
  save point 2 on Hard; a quit during level 1's opening that writes nothing; Load and Delete over two slots. One line
  per run and set (6: `menu RUN SET: steps S/S slot=N level=L point=K difficulty=D`); it fails on any step that does not
  pass, an exception or an ERROR line. `MENU_HEADLESS=1` runs headless (about 2 min); windowed it never captures
  the mouse.

## onitool commands
`dotnet run --project src/OniNextgen.Tools -- [--data <folder>] <command> [args]`
- `list <level> [--tag TAG]`: instance counts per tag, or the instances of one tag
- `info <level> <index|name>`: parsed fields of one instance (levels, textures, bodies, animations, classes, placements)
- `dump <level> <index|name>`: hex dump of one instance
- `export-textures <level> <outDir>`: the level's textures as PNG
- `export-obj <level> <outDir>`: the level's geometry as OBJ + MTL + PNG
- `chars`: the character classes with body, texture and animation counts
- `anims <class> [--level N]`: the class's animations, merged through its collection's parents (`*` marks the idle)
- `export-char <class> <outDir> [--anim NAME] [--frame N] [--level N]`: the posed character as OBJ + MTL + PNG (idle frame 0 by default)

`<level>` 0 means `level0_Final` (shared data; list/info/dump only). `<class>` has no `ONCC` prefix. `--data` defaults to `ONI_DATA`.

## Legal
Engine code only. Never commit Bungie data, OniSplit output, or code from leaked sources.
