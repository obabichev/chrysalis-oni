# Milestone 6: Menus, saves and settings — Design

- **Date:** 2026-10-23
- **Status:** Draft, waiting for the user's review
- **Project:** oni-nextgen (working name)
- **Builds on:** milestones [5a](2026-10-20-milestone5a-scripting-design.md) (save points, checkpoints, level flow,
  modal screens) and the HUD work merged after it (`docs/formats/hud.md`: original-style dials, fonts, consoles).
  Their principles, layering and error policy apply unchanged unless stated here.
- **Scheduling:** designed in parallel with 5b; built after 5b-1 at the earliest (it touches `Main`, `PlayMode` and
  `Settings`, which 5b-1 also touches).

## 1. Goal and scope

**Goal:** the game starts like a game: a main menu, save slots with Continue and Load, a pause menu, and a full
settings screen (controls with rebinding and gamepad, audio and subtitles, gameplay, video), in the original's style
with modern behaviour.

**User decisions (2026-10-23):**

| Topic | Decision |
|---|---|
| Saving | Original save points (automatic, as now) **plus save slots** and Continue; no save-anywhere |
| Menu look | Original style, modern use: mouse, keyboard and gamepad; hover/focus; scales to any window |
| Settings | Controls, Audio + subtitles, Gameplay, Video (all four) |
| Difficulty | Chosen at New Game only, fixed for the slot (original) |
| Main menu extras | Level select (Load), cutscene/movie viewer, training room |
| Slots | 3 (design accepted) |
| **Long-term asset direction** | Eventually **all assets are recreated** and the original game's assets are no longer used (models, textures, sounds, fonts, UI art, text). Texts become our own English (and Russian) writing, possibly richer than the original |

**Consequence of the asset direction for M6 (ruling):** the menus are drawn from **our own art in the original's
style**, not from the original's UI textures: vector-drawn frames, bevels and buttons in the original's blue/orange
palette, our own icons, and a free font (see §3.4). The original's menu layouts may be measured as a reference
(layout is not an asset), but nothing in a menu loads Bungie art or text. All menu text is ours, in English and
Russian, from our own string tables. Cost if wrong: the menus look a little less like the original; a skin could
later add the original art as an option.

| In scope | Out of scope |
|---|---|
| Main menu: New Game, Continue, Load (level select), Movies, Training Room, Settings, Quit | Save anywhere / quicksave |
| Pause menu (Esc): Resume, Restart from last save point, Objectives, Help, Settings, Quit to main menu | Cloud saves, achievements |
| 3 save slots per data set; migration of today's checkpoint files into slot 1 | Graphics quality options (M7) |
| Settings: controls (rebinding, gamepad, sensitivity, invert), audio (4 volumes), subtitles (on/off, size), gameplay, video | A data-set chooser in the menu (stays a launch option, user's choice) |
| Difficulty Easy/Normal/Hard wired to the ONGS factors 5b reads | Rewriting the game's story text (a later asset milestone) |
| Our own English + Russian string tables for all menu/UI text; a free font | Replacing the HUD's original art (later asset milestone; the HUD gets the same skin seam) |

### Done when

1. A fresh start shows the main menu; New Game (slot + difficulty) starts level 1; reaching a save point and quitting,
   then Continue, resumes at that save point with the slot's difficulty.
2. Load lists every save point reached in the slot, per level, and starts any of them; a debug flag unlocks all.
3. Three slots are independent; deleting a slot asks for confirmation; today's `checkpoints-ae.json` /
   `checkpoints-vanilla.json` appear as slot 1 after the first start of M6 (and are left in place as a backup).
4. Every action can be rebound on keyboard/mouse and gamepad; bindings survive a restart; conflicts are shown and
   resolved (swap); "reset to defaults" works; the game is fully playable with a gamepad, menus included.
5. Volumes, subtitles, gameplay and video settings apply immediately and persist in `settings.cfg`.
6. Movies replays the intro and the cutscenes of levels reached; Training Room opens the sandbox (sparring partners,
   weapon rack, spawns) from the menu.
7. Menus work with mouse, keyboard and gamepad at 1280×720, 1920×1080, 4:3 and ultrawide; FPS stays ≥ 60 in Play.
8. Walk, duel, range, script and playthrough checks stay green (batch runs skip the menu).
9. The user has used the menus, saves and settings and signed them off.

## 2. Key facts that shape the design

- 5a already has save points, `Checkpoint.cs` (per-data-set JSON in the user folder, atomic writes, corrupt = empty)
  and the level flow (level end → next level, retry after death). M6 wraps this; it does not change when the game
  saves.
- Today `Main` starts on the `LevelPicker` (a developer screen) and Esc in Play returns to it; launch flags start
  levels directly. The developer screens stay reachable (a launch flag / a debug menu entry), never in the player's way.
- Settings already exist in `game/src/Settings.cs` (`settings.cfg`), including the HUD and gameplay switches added
  since 5a; M6 adds a UI and new keys, not a new store.
- Input today is Godot input actions plus a few hard-coded keys (debug keys F1–F11 etc.). Rebinding needs every
  player action to be an input action; debug keys stay fixed and are not shown in the rebinding list.
- The original's difficulty factors (ai.md §4.5) are read in 5b; M6 makes them selectable per slot.

## 3. Architecture

### 3.1 Layers
- **Simulation:** nothing new except `Difficulty` passed into the level world at start (5b already applies factors).
- **`game/src/Menus/`** (new): a small menu framework — `MenuScreen` (a stack of screens with focus navigation),
  widgets (`MenuButton`, `MenuList`, `Slider`, `Toggle`, `Choice`, `KeyBindRow`, `Confirm`), the skin (`UiSkin`: palette,
  frame/bevel drawing, fonts, sounds) and the screens: `MainMenu`, `NewGameScreen`, `LoadScreen`, `MoviesScreen`,
  `PauseMenu`, `SettingsScreen` (tabs Controls / Audio / Gameplay / Video), `SlotScreen`.
- **`game/src/Saves/`** (new): `SaveSlots` (3 slots per data set: difficulty, save points reached per level, last
  save point, play time, timestamps; JSON in the user folder `saves-<set>/slot-N.json`, atomic writes, corrupt =
  shown as damaged and never overwritten silently), migration from the 5a checkpoint files, `Continue` resolution.
  Pure logic (no Godot types) so it is unit-tested; the file I/O is a thin adapter.
- **Input:** `InputBindings` — the list of rebindable actions with defaults (keyboard/mouse and gamepad), load/save in
  `settings.cfg`, conflict detection, applying to Godot's `InputMap`. Gamepad: movement on the left stick, camera on
  the right stick with its own sensitivity, triggers for punch/kick/fire; menus navigable by D-pad/stick and A/B.
- **Strings:** `Strings` — our own English and Russian tables (`game/text/en.csv`, `ru.csv` or Godot's translation
  files), language setting with default from the OS, Russian by default if the data set is Russian. No string is
  taken from the game data.

### 3.2 Flow
`Main` → (intro video if not seen, skippable) → **MainMenu** → New Game (slot, difficulty) / Continue / Load (slot →
level → save point) → loading screen → Play. Esc in Play → **PauseMenu** (world frozen as today). Quit to main menu
returns through the loading screen. Level end → next level as today, with the slot updated. Death → today's death
screen (retry from the last save point); its text moves to our string table. Batch flags (`--level`, `--play`,
`--script-check`, `--playthrough`, …) bypass the menu exactly as today.

### 3.3 Saves and slots
- A save point reached writes the slot (the level, the save point, the time) the same tick 5a writes its checkpoint;
  the 5a checkpoint store becomes the slot's storage (one code path, not two).
- Continue = the most recently written slot's last save point. Load shows only save points reached in that slot.
- Difficulty is stored in the slot at New Game and passed into every level world started from that slot.
- Training Room and Movies never write a slot.

### 3.4 Look (our own art, original style)
- Frames and buttons drawn by code (bevelled, cut-corner panels in the original's blue frame colour and orange text),
  measured from the original layouts for proportions; a subtle animated background (our own: a slow 3D view of the
  level-1 hangar or a dark gradient with scanlines; no Bungie render).
- Font: a free font with Cyrillic close in spirit to Tahoma (e.g. **Noto Sans** or **PT Sans**, OFL), bundled in the
  repo. The HUD and consoles keep their current font choice until the asset milestone, behind the same `UiSkin` seam.
- Menu sounds: none from the data; short generated clicks or silence until the asset milestone.

### 3.5 Settings
| Tab | Items |
|---|---|
| Controls | every player action (keyboard/mouse + gamepad columns), mouse sensitivity, invert Y, gamepad camera sensitivity, reset |
| Audio | master, music, effects, voice volumes; subtitles on/off; subtitle size |
| Gameplay | language, auto-reload, awareness marks, enemy bars, objective marker, mirror HUD, HUD scale; difficulty shown read-only (set per slot) |
| Video | resolution, window / borderless / fullscreen, vsync, frame-rate limit, field of view |

## 4. Testing and verification
- Unit tests (no Godot): slot model (write, continue, load list, migration, corrupt file, three slots independent),
  bindings (defaults, conflicts, swap, persistence round trip), menu navigation model (focus order, back stack).
- Godot-side: `--screenshot` runs of every screen at four window shapes; a scripted `--menu-input` run that starts a
  new game, reaches the first save point, quits and continues (like the playthrough runner).
- Existing checks unchanged (batch flags bypass the menu).
- The user's sign-off.

## 5. Risks and open questions
- **Godot InputMap rebinding with gamepads** across platforms (Windows/macOS): test early with a real pad.
- **Ultrawide/4:3 layouts:** menus are laid out on a virtual canvas with safe margins; test all four shapes.
- **Asset direction:** the HUD and text consoles still use original art and fonts; they get the `UiSkin` seam now,
  their replacement is part of the later asset milestone.
- Open: the language default when the data set is Russian but the OS is English — proposed: follow the OS, with the
  setting one click away.

## 6. Order of work
1. Menu framework, skin, strings, main menu shell (New Game starts level 1; Quit), pause menu.
2. Save slots + migration, Continue, Load (level select), difficulty per slot.
3. Settings: audio, gameplay, video; then controls with rebinding and gamepad.
4. Movies and Training Room.
5. Polish, screenshots at four shapes, menu-input check, docs.

## 7. Roadmap note (asset direction)
A later milestone ("own assets") replaces every remaining use of the original data in steps — UI art and fonts,
text (our own writing, English and Russian), sounds and voice, textures, models and animations, levels — keeping the
original data as an optional source until each replacement exists. A straight translation of the original's text would
still be the original's writing; the text pass writes new text of our own.
