# Chrysalis: developer notes

The working notes of the project (repository name `oni-nextgen`): layout, setup, every command-line flag of the game,
the check scripts and `onitool`. The short introduction is in the [README](../README.md). Paths here are relative to
the repository root.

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
saved folder, for example `ONI_DATA="$ONI_DATA_AE" godot-mono --path game`. Press Shift+F2 in the viewer for the controls.
A Godot launched from the macOS GUI does not see your shell's `ONI_DATA`, so the folder picker is used instead.

**The game (milestone 6).** A plain start plays the intro video once (vanilla; remembered as `[play] intro_seen`),
then shows the main menu. The menus are drawn in our own style: our own vector frames in the original's blue and
orange, the PT Sans font (`game/fonts/`, SIL Open Font License, `game/fonts/OFL.txt`) and our own English and Russian
words (`game/text/strings.tsv`; the language follows the system, Settings → Gameplay → Language changes it). Nothing
in a menu comes from the game data. Every menu works with the mouse (hover and click, the wheel scrolls lists), the
keyboard (arrows, Enter or Space, Esc back, Tab / Shift+Tab between tabs) and a gamepad (D-pad or left stick, A, B,
LB / RB between tabs), at any window size and shape (the menus fit a 1280 × 720 area into the window).
- **Continue** (first, and focused when there is a game): the most recently saved slot, with its difficulty: where
  the quit left her (the suspend save), else the newest autosave of its last level, else that level's start.
  Disabled when no slot holds a game of this data set.
- **New game**: one of three save slots (a used or damaged one asks before it is replaced), then Easy, Normal or
  Hard. The difficulty stays with the slot. For now it changes Konoko's and her enemies' health by the data's own
  difficulty factors (Normal changes nothing); the enemies' fighting follows with milestone 5b.
- **Chapter Select**: a slot, then a level reached in it; the level starts from its first autosave (kept for good),
  else its start. A slot can be deleted here (it asks first). The original game's save points have no list of their
  own any more: the autosaves replace them (mid-level saves, `docs/formats/saves.md`).
- **Movies**: the intro (vanilla), the opening of every level reached in any slot, played on the game engine with
  its sound (it returns here when Konoko would get control; Esc, Enter or the pad's Start or Back return at once), and
  the outro once the last level has been reached.
- **Training room**: level 1 and every level reached, without its scripts (no enemies, no cutscenes): G a sparring
  partner, X clears them, [ and ] their class, P passive, − and = aggression, F10 the sparring panel, B the weapon
  rack, F5 back to the start; Esc opens the pause menu, whose Quit returns to the list. These keys work only here and
  with `--dev`, never in a game.
- **Challenges**: bonus rooms outside the story, built from our own files (`game/challenges/`): the Arena (ten waves,
  one worker up to Muro) and the Shooting Range (eight armed waves at range). No slot, no saves; Easy, Normal or Hard
  is asked at each start. Pause offers Restart and Quit; the end shows waves cleared, time and enemies defeated.
- **F1** (rebindable) in play: the pause screen's pages on the list of moves and combos, with the keys of your bindings. F1 or
  Esc closes it. Not during a cutscene or on a Play screen. The developer overlay's key help is on Shift+F2.
- **Settings** (also from the pause menu; every change applies at once and is saved in `settings.cfg`):
  *Controls*: every action with two keyboard/mouse inputs and one gamepad input. Enter, a click or A on a cell, then
  the new key, button, stick or trigger; Esc or Start cancels. An input another action uses swaps with it (the notice
  names that action; an action left without any input shows red, and the four moves, jump, punch, kick, fire and use
  get their defaults back when you leave the tab). Esc, F2–F12, L, backquote, the Training Room's B, G, X, [, ], P, −
and =, and 1–4 are fixed and cannot be bound (the notice says the key is reserved). *Reset all to
  defaults*, mouse sensitivity, gamepad camera speed, invert vertical look. *Audio*: master, music, effects and voice
  volumes (0–200 %), subtitles and their size. *Gameplay*: language, the current game's difficulty (shown), reload on
  an empty trigger (applies at once), the enemies' awareness marks, the objective marker, a
  mirrored HUD and its size, and *Developer tools* (`[dev] developer_tools`, on by default for now): with it off, a game from the menus
  hides the debug overlay and ignores the developer keys (F2–F9, F11, Shift+F9, 1–4); `--dev` and
  `--level` runs always have them. *Video*: window, borderless or fullscreen, window size, vsync, frame-rate limit, field of view.
- **Quit**.

In a game, Esc opens the **pause menu** (the world, sound and films stop; the mouse is free): Resume, Restart from last
autosave, Earlier autosave, Objectives (as O), the pages (Items, Weapons, Diary, Moves, Help), Settings and Quit to main
menu (it asks; quitting saves where she stands when it is safe, the suspend save). While a cutscene can be
skipped Esc skips it instead, as before; the gamepad's Start pauses and resumes, and Back skips. A gamepad unplugged while
you play with it pauses the game. Each autosave shows "Checkpoint saved" with a small spinning ring at the top right
for 3 s, and Restart from last autosave says how long ago (in play time) that autosave was taken. When Konoko dies the
screen fades and she comes back at the level's newest autosave (older ones, then the level's start, if one does not
restore). A level that cannot be loaded in a game from the menus
returns to the main menu with a short message (nothing is written to the slot).

Gamepad (Xbox names; all rebindable but Start): left stick move (gently: walk), right stick look, A jump, B crouch,
X punch, Y kick, RT fire, LT alternate fire, RB use, LB pick up / holster (Q), D-pad up hypo, down reload, left drop
the weapon, right objective, L3 sprint, R3 walk, Back skip, Start pause. Text pages: A or D-pad right next page,
D-pad left back, B close.

**Save slots.** Three per data set: `saves-ae/slot-1.json` … `slot-3.json` (`saves-vanilla/` for vanilla) in Godot's
user folder (macOS `~/Library/Application Support/Godot/app_userdata/oni-nextgen/`, Linux
`~/.local/share/godot/app_userdata/oni-nextgen/`). A slot file holds the difficulty, the levels reached, the last one,
the play time and the story choices; the game itself is in the slot's folder (`slot-N/`: the autosaves, each level's
first autosave and the suspend save; `docs/formats/saves.md`). A slot is written when New Game starts, at every
autosave (a level's start, a script's `save_game`, a fight won), when a level is won and on quitting; Training and
Movies write nothing. A slot file that cannot be read shows as damaged: Continue and Chapter Select skip it, and New
Game on it asks first and keeps the old file as `slot-N.damaged-<date-time>.json`. A milestone 6 slot file (version 1)
still reads: its levels and story choices stay, its save points go. Milestone 5a's continue file
(`checkpoints-ae.json` / `checkpoints-vanilla.json`) is no longer read.

**For developers.** `--dev` starts on the developer level picker, exactly as every start did before milestone 6
(there Esc in Play toggles the picker); `--level=N` (with or without `--play`), `--character`, `--print-levels` and
every scripted run also start directly, without the menu. The developer picker lists the levels (with *Open level*
and *Play*) and switches to the Characters mode:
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
    arrow when the target is off screen; it fades out close to it). The flash of a hit shows the target's health, from
    green through yellow to red; blue is a block. A small "?" over an enemy means it is suspicious (it heard or glimpsed
    something and looks or goes to check), a "!" that it is alerted (it fights or panics); nothing while it is unaware
    (never over friends, the dead or during cutscenes; the setting `awareness_indicator` turns it off). Text consoles
    and the objective use the original's frames and Tahoma font.
  - Esc or Enter during a cutscene (or a scripted camera shot with her input off): skip it. The screen fades to black,
    the rest of the scene runs unseen (about a second for a long one), and play resumes where it would have; a text
    page or the level's end met on the way stops the skip there. Outside a cutscene Esc opens the pause menu (a game
    from the menus) or the level list (`--dev`, `--level`).
  - Backquote (`` ` ``): the script console: type one line of the level's script language (BSL) and Enter runs it
    (e.g. `chr_set_health 0 200`, `give_powerup hypo 2`, `win`); ok or the error shows above the line; Up and Down
    recall earlier lines; backquote or Esc close it. L: labels over every character (name, team, what it is doing:
    its path point, fight, film or animation, and the script waiting on it; for an AI also `ai: alert · state · top
    contact` and, while it fights hand to hand, `melee: Punch_Cmbo #2 · token · blocked` (milestone 5b-3: its MELE
    technique and move, whether it holds one of its target's two attack tokens, its last reaction to an attack), and
    for anyone following a route `nav: route 2/5`, `plan`, `wait door 16`, `yield NAME`, `nopath
    NoRoute` or `straight`). F11: the AI debug overlay (each AI's vision cones, central green and peripheral blue; the
    rings of the noises AIs could hear in the last second, coloured by type; under each AI its alert, state, top
    contact and clock, then its route line; milestone 5b-2: each AI's route from its feet through its grid waypoints
    and the rooms' crossings to the goal, cyan while walking, yellow waiting for a door, orange yielding, grey queued
    for the search budget, magenta walking straight, and a red cross at a goal it found no route to; milestone 5b-3: the
    melee line while it fights hand to hand; milestone 5b-4: the gun line, `gun pistol 7/10 · Shoot · aim · pulls 3 ·
    dodges 0`).
  - Space: jump (tap for a short jump, hold for higher; no steering in the air).
  - F8: free camera and back (Konoko waits). F9: collision view (green edges of the collision triangles) with the
    trigger-volume boxes.
  - Esc (`--dev`, `--level`): level list (Play pauses and the mouse is released; Esc again resumes). A click takes the
    mouse back. In a game from the menus Esc opens the pause menu instead (above).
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

  **Death, save points and the next level:** in a `--dev` or `--level` run, when Konoko dies the level's own fade
  plays, then a screen offers *Retry from last save point* (Enter) and *Restart level* (R) (and *Quit to main menu* in
  a game from the menus). The level's save points (`save_game`) store a continue only in the runs that enter a level
  through them (`--from-save`, `--drive`, `--fights`, `--saves`), in memory; otherwise Retry is a restart. A game from
  the menus (or `--slot=K`) autosaves instead and brings her back after a death (above). When a level is won the next one
  loads at its start (level 1 → level 2 → 3 → 4 → 6 → 8 …); nothing carries over, as in Oni: each level starts Konoko
  with what it places. After level 19 Play returns to the main menu (the level list with `--dev`).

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
    `target_marker` (true/false), `awareness_indicator` (true/false, default true), `scale`
    (the dials' size, 0.3–1.5, default 0.6) and
    `mirror` (true: health on the left, the weapon on the right), and `[play]` `auto_reload` (true: as in Oni, a click
    on an empty magazine reloads when she carries a spare; default false: only R reloads) and `original_melee_buffer`
    (true: as in Oni, a punch or kick pressed during an attack's recovery pause is dropped; default false: one pressed
    in the pause's last 9 ticks is served when it ends; either way a press counts only in the last 9 frames of the
    move before). Milestone 6 adds (all set
    from Settings): `[text]` `language` (empty = the system's, `en`, `ru`) and `subtitle_size` (0.75–1.5), `[play]`
    `intro_seen`, `[video]` `mode` (`windowed`, `borderless`, `fullscreen`), `width`/`height` (0 = the project's
    1600 × 900), `vsync`, `max_fps` (0 = no limit) and `fov` (50–100, default 70), and `[controls]`
    `mouse_sensitivity` (0.25–4), `invert_y`, `pad_look_sensitivity` (radians per second, 0.5–6, default 2.5) and one
    `bind.<action> = "<keyboard/mouse>;<second>;<gamepad>"` per rebindable action (e.g. `key:32`, `mouse:1`,
    `padbutton:0`, `padaxis:5:1`; empty = none). A value out of range is clamped; a binding that cannot be read keeps
    its default with a warning. Scripted runs never apply the `[video]` and `[controls]` values and never write the
    file.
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
0 or 6; `--aggression=0..1` and `--passive` set the partners; `--duel-ai=CLASS` (milestone 5b-3) spawns instead an AI
partner that fights with the class's MELE profile in that level (its duel-check line, `duel-ai level …`, also counts
its techniques, blocks and dodges). Ranges: `--range=CLASS --weapon=NAME` (implies `--play`)
gives Konoko the weapon (one shot short of full, 3 spares) and spawns an armed partner of CLASS 40 units ahead with
the same weapon (`--partner-weapon=NAME` for another, `--partners=N` for up to 8); with `--input` (actions also `fire`,
`fire2`, `reload`, `swap` = Q, `drop` = E; `punch` is F) the partners hold their fire until she has reloaded and fired,
the camera aims at the nearest partner, and the run prints a range-check line and exits 0 or 7. `--range-ai=CLASS:CMBT`
is that with one partner driven by the gun AI and that CMBT profile (`range-ai level …`, which also counts its pulls,
dodges and ticks per combat mode); `scripts/range-check.sh` runs four per set.
`--freeze-orbit=yaw,pitch,distance` moves the camera around Konoko when a scripted run freezes for its `--screenshot`
(a side view of a range). Unattended runs give up after 180 s.
Level scripts (milestone 5a): `--no-scripts` plays without the level's scripts (nobody spawns, triggers are inert,
every door is unlocked: the sandbox of earlier milestones; the walk, duel and range checks use it),
`--script-trace` prints every script task's start and end and every command with its arguments, `--from-save=K` starts
at save point K (level 1: 1 skips the training; a development aid: `save_game` then stores continues and sets
`save_point`, as the original did, which a game from the menus never does), `--exec=T:LINE` (repeatable) runs one console line before world tick T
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
points in memory and never write a save slot; they never capture the mouse.
Menus, slots and settings (milestone 6): `--dev` (the developer level picker, as before), `--menu=SCREEN` opens a
screen at start, e.g. for `--screenshot` (`main`, `new-game`, `slots`, `chapter`, `movies`, `training`,
`settings-controls`, `settings-audio`, `settings-gameplay`, `settings-video`, `help`, `confirm-delete`, `loading`,
`test` = every widget; `pause`, its pages, `earlier`, `help` and `settings-…` with `--level=N --play` open over the level),
`--language=en|ru` (for this run, not saved), `--menu-input=FILE` (a scripted menu run, below), `--save-root=DIR`
(the save slots in `DIR/saves-ae/` and `DIR/saves-vanilla/` instead of the user folder: checks and screenshots use a
throw-away folder), `--settings=FILE` (read and write the settings there instead of `settings.cfg`), `--slot=1..3`
(with `--level`: play with that slot's autosaves, story choices and difficulty, and write it), `--unlock-all` (Chapter
Select lists every level; a debug aid), `--difficulty=easy|normal|hard` (for a `--level` or scripted run; default Normal; a game
from the menus plays at its slot's).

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
  units up, no jump required) and a run into the corner between the level 1 laser-room crate and the wall behind it
  (a gap narrower than she is: she jumps there and runs off, never hanging on the edge) and a walk off a level 1 desk
  toward the wall behind it and back (the gap narrows down the desk's sloped side: she must stop at the edge, then
  get away). One line per run (34). Windowed by default (about 6 min, FPS measured after 300 frames);
  `WALK_HEADLESS=1 bash scripts/walk-check.sh` runs headless at a fixed 60 ticks per frame in about 30 s without the
  FPS check.
- `scripts/duel-check.sh`: in levels 1, 3, 8, 11, 13 and 19 of both data sets, Konoko duels a sparring partner of a class
  the level places (striker, comguy, tanker, ninja, red, elite) with a fixed 21-second script and checks that nobody
  enters level geometry or another fighter, both lose health, no error is printed, at 60+ FPS. One line per duel (12).
  Then (milestone 5b-3) the AI duels: the same script against `thug_wh_1` and `striker_easy_1` (level 1), `thug_mfg_1`
  (level 2) and `comguy_1` (level 3) driven by their MELE profiles (`--duel-ai`); each `duel-ai` line must also show at
  least 3 distinct techniques of the profile and at least one block or dodge (8 more lines, 20 in all).
  Windowed by default (about 8 min); `DUEL_HEADLESS=1 bash scripts/duel-check.sh` runs headless in about 40 s.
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
  level 2, a chase through a closed unlocked door and none through a locked one; since milestone 5b-3 also two melee
  stages in level 1 (three thugs on Konoko, never more than two attacking: `hold 0 attackers at most 2 for 1200`; a
  striker that throws her: `wait thrown 0`). It and the playthrough check fail on
  any `unstick`, `nopath` or `wallrun` line outside the allow-list in the script (one line each, with its reason). One
  line per level and set (4: `ai level N SET: stages S/S finished at tick T …`); it fails on a stage that does not
  complete, any script error, a stub outside the allow-list and, windowed, under 60 FPS.
  `AI_HEADLESS=1` runs headless (about 35 s); windowed takes about 2 min per run.
- `scripts/menu-check.sh`: each of our own step files in `scripts/menu-runs/` (`new-game-continue.txt`,
  `quit-in-cutscene.txt`, `autosave-death.txt`, `chapter-select.txt`, `slot-files.txt`, `unlock-all.txt` and more; the
  step language is documented on `MenuScript`) drives the game from its main menu with `--menu-input` in both data sets,
  each run with a fresh throw-away save root and settings file: New Game on Hard, the playthrough route until the
  level's scripts have saved once (`play FILE until saved 1`), Quit to main menu, a fresh start and Continue on level 1,
  Hard; a quit during level 1's opening that writes nothing; deaths, restores, damaged files, Chapter Select, slots and
  their files. One line per run and set (`menu RUN SET: steps S/S slot=N level=L difficulty=D`); it fails on any step
  that does not pass, an exception or an ERROR line. `MENU_HEADLESS=1` runs headless (about 2 min); windowed it never captures
  the mouse. A step file may also hold `expect fps 60` (judged only with a window) after a `wait`.
- `scripts/menu-shots.sh` (needs a display): every menu screen (each `--menu` name, the pause menu over level 1, the
  loading and death screens) at 1280×720, 1920×1080, 1024×768 and 2560×1080 in English and Russian, 128 pictures in
  `~/dev/oni-legal-data/screenshots/m6` (`SHOTS=` elsewhere; never the repository), with a prepared throw-away save
  root and settings file; it checks each picture's size and exits 0 when all are right (about 3½ min).
  `MENU_SHOTS_SET=AE` uses the AE data (default vanilla); `SCREENS`, `SHAPES` and `LANGS` narrow the run.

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
