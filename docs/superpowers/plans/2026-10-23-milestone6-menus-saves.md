# Milestone 6: Menus, Save Slots and Settings Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

> **Status: skeleton.** Every task below has its Files, Interfaces and "Scope and tests"; task writers build each task in
> a scratch copy of the repository (branch `plan-m6-scratch`, based on `main` **after milestone 5b-1 has merged**, one
> commit per task, all checks green after each) and expand it into full TDD steps. A writer who has to change an
> interface or a ruling edits this skeleton in place and records it in the rulings as "Amended in Task N" /
> "Measured in Task N".

**Goal:** The game starts like a game: a main menu (New Game, Continue, Load, Movies, Training Room, Settings, Quit), three save slots per data set with Continue and a level-select Load built on the original's automatic save points, difficulty chosen at New Game and fixed for the slot, a pause menu, and a full settings screen (controls with keyboard/mouse and gamepad rebinding, audio and subtitles, gameplay, video), drawn in the original's style from our own vector art, our own free font and our own English and Russian text, usable with mouse, keyboard and gamepad at any window shape, while every existing check keeps bypassing the menu.

**Architecture:** Pure C# models (no Godot types, unit-tested, compiled into the test project by link like `ViewerArgs.cs`) carry every rule: `game/src/Saves/` (slots, slot JSON, migration of the 5a checkpoint files, Continue and Load resolution, the slot-backed `ICheckpointStore`, play sessions), `game/src/Menus/Model/` (the menu navigation model, the virtual-canvas layout fit, the boot and pause rules, the movie catalogue, video options, the scripted menu run), `game/src/Controls/Model/` (rebindable actions, bindings with conflict swap, their codec, pad look maths) and `game/src/Localization/StringTable.cs` (our string tables). Thin Godot layers draw and feed them: `MenuCanvas` (a CanvasLayer with a 1280×720 safe area scaled to the window), widgets and screens drawn by `UiSkin` (cut-corner bevelled panels in the original's blue and orange, PT Sans), `InputMapAdapter` (bindings → Godot `InputMap`), `VideoApplier`, `Strings`. `Main` gains a boot flow (intro once → main menu; launch flags bypass it exactly as today; `--dev` keeps the developer level picker) and a `PlaySession` (story with a slot, training, movie, developer). Simulation gains only `LevelWorldOptions.Difficulty`, the three ONGS columns on `LevelData` and the two health factors that need no AI.

**Tech Stack:** C# 12 / .NET 8 (net8.0, any SDK ≥ 8), xUnit 2.9, Godot 4.7.2 .NET (`godot-mono`), bash 3.2+ (macOS's `/bin/bash`), PT Sans (ParaType, SIL OFL 1.1), macOS dev machine (Apple M1 Max, 120 Hz display).

**Spec:** `docs/superpowers/specs/2026-10-23-milestone6-menus-saves-design.md` — all sections are binding: the user decisions table and the own-art ruling (§1), Done when (§1), key facts (§2), architecture (§3.1–§3.5), testing (§4), risks (§5) and the order of work (§6). It builds on milestone 5a (`docs/superpowers/plans/2026-10-20-milestone5a-scripting.md`: save points, `Checkpoint.cs`, level flow, modal and death screens, the intro video) and on milestone 5b-1 (`docs/superpowers/plans/2026-10-23-milestone5b1-perception.md`: `Difficulty`, `DifficultyFactors`, `DifficultySettings`, `LevelData.Difficulty`, `Settings.AwarenessIndicator`, F11 / `--ai-debug`, `scripts/ai-check.sh`), whose names this plan uses unchanged. The HUD's current fonts and art are described in `docs/formats/hud.md`.

## Global Constraints

- Work happens on branch `m6-menus`, which the controller creates from `main` after milestone 5b-1 has merged (no task creates or switches branches). Every edit of a file 5b-1 also touched (`Settings.cs`, `Main.cs`, `PlayMode.cs`, `ViewerArgs.cs`, `HudLayer.cs`, `LevelData.cs`, `LevelWorld.cs`) is **additive**: new members, new cases, new lines; no reformatting or reordering of existing code.
- Every commit message ends with a blank line and `Co-Authored-By: <the model that writes the commit> <noreply@anthropic.com>`. The shell setup below puts that model's name in `COMMIT_MODEL`; commits use `git commit -m "<subject>" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"`. Stage files with the explicit paths each task lists; never `git add -A` or `git add .`.
- Shell setup for every task. **Run every snippet in this plan with `bash`** (macOS's bash 3.2 is enough):
  ```bash
  cd ~/dev/oni-nextgen
  export PATH="$HOME/.dotnet:$PATH" DOTNET_ROOT="$HOME/.dotnet"
  export ONI_DATA_AE="$HOME/dev/oni-legal-data/Oni/AE/GameDataFolder"
  export ONI_DATA_VANILLA="$HOME/dev/oni-legal-data/Oni/GameDataFolder"
  export ONI_REFERENCE="$HOME/dev/oni-legal-data/reference"
  export COMMIT_MODEL="Claude Sonnet 5"   # your own model name: the model that writes the commit
  SHOTS="$HOME/dev/oni-legal-data/screenshots/m6"; mkdir -p "$SHOTS"
  SAVES="$(mktemp -d)"                    # a throw-away save root for every Godot run that may write slots
  ```
  Godot hangs without `DOTNET_ROOT`; always export it. Unit-test runs that must not touch real data use `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`.
- The project must keep building after every task: `dotnet build game/OniNextgen.Game.csproj` (0 errors) and `dotnet test` (all pass; real-data tests skip without the env vars). **Checks that must stay green** after every task that touches `game/` or Simulation: `WALK_HEADLESS=1 bash scripts/walk-check.sh` (30 `ok` lines), `DUEL_HEADLESS=1 bash scripts/duel-check.sh` (12 duel lines), `RANGE_HEADLESS=1 bash scripts/range-check.sh` (22 range lines), `SCRIPT_HEADLESS=1 bash scripts/script-check.sh`, `PLAYTHROUGH_HEADLESS=1 bash scripts/playthrough-check.sh` and 5b-1's `AI_HEADLESS=1 bash scripts/ai-check.sh`, all exit 0; from Task 11 on also `MENU_HEADLESS=1 bash scripts/menu-check.sh`. **Batch flags bypass the menu**: no existing check script changes its arguments. After every task that touches `game/`, rebuild it (`dotnet build game/OniNextgen.Game.csproj`) so the user only has to run `godot-mono`.
- **No original art, fonts or text in any menu** (spec §1 ruling). Menus, the pause menu, the death and loading screens, the slot, load, movie and training lists and every setting are drawn from our own vector art in the original's style (`UiSkin`), set in **PT Sans** (SIL OFL 1.1, Latin + Cyrillic), bundled in the repository with its licence file (`game/fonts/OFL.txt`), and every word comes from **our own** English and Russian string table (`game/text/strings.tsv`). Nothing in a menu loads a Bungie texture, font, sound, level name, objective or subtitle; level and movie titles are our own descriptive words. The original's menu layouts may be measured for proportions (layout is not an asset). The HUD and the scripts' text consoles keep their current original-style art and fonts until the asset milestone, behind the `UiSkin` seam (Task 12).
- **Never commit** Bungie data (`*.dat`, `*.raw`, `*.sep`, `*.bik`, `*.oni`), OniSplit output, screenshots, decoded audio, converted video, BSL script text or subtitle text. Screenshots go to `$SHOTS` (outside the repository); save slots, settings and caches live only in Godot's user folder (or a `--save-root` folder in checks).
- The leaked Oni engine source may be **read** to understand behaviour (cite it as [L] in docs, describe it in our own words); it is never copied, quoted, paraphrased line by line, linked from the repo or stored in it. File/line citations appear only in agents' messages, never in the repository.
- The user's game data is **read-only**; the user's real save files are never written by a check: every automated run that can write slots passes `--save-root="$SAVES"` (Task 6), and batch runs without it keep slots in memory.
- **Determinism.** Simulation never reads a wall clock and never uses an unseeded `Random`; difficulty is a `LevelWorldOptions` value, so a retry and a fresh load at the same save point and difficulty stay hash-equal (`LevelWorld.StateHash()`). Wall-clock values (slot timestamps, play time) exist only in `game/` and in the Saves model, passed in as parameters (`DateTimeOffset now`), never read inside it.
- **Layering.** `OniNextgen.Formats` references nothing of ours; `OniNextgen.Scripting` nothing; `OniNextgen.Simulation` Formats and Scripting, never Godot; `game/` all three. The pure models live in `game/src/Saves/`, `game/src/Menus/Model/`, `game/src/Controls/Model/` and `game/src/Localization/StringTable.cs`, use **no Godot type** (System.Numerics vectors, ints for key codes) and are compiled into `tests/OniNextgen.Formats.Tests` by `<Compile Include=… Link=…>` (the `ViewerArgs.cs` pattern). Namespaces: `OniNextgen.Game.Saves`, `OniNextgen.Game.Menus`, `OniNextgen.Game.Controls`, `OniNextgen.Game.Localization` — **never** `OniNextgen.Game.Input` (it would shadow Godot's `Input` class everywhere in `OniNextgen.Game`).
- Tests: Saves tests in `tests/OniNextgen.Formats.Tests/Saves/`, menu-model tests in `Menus/`, bindings tests in `Controls/`, string-table tests in `Localization/`, Simulation tests in `Simulation/`, viewer-argument tests in `Viewer/`, real-data tests with `[RealDataFact(RealData.AeVar, RealData.VanillaVar)]` in `RealDataTests/` on both data sets. Unit tests use synthetic data and temporary folders only (`Path.GetTempPath()` + a GUID, deleted in `Dispose`).
- Godot project: `ImplicitUsings` is off in `game/` (explicit `using`s), `TreatWarningsAsErrors` is off there and on everywhere else (the linked pure files must compile warning-free in the test project). The Godot installation is never modified; the project's stretch settings (`[display]`) are not changed (the HUD's own scaling depends on them). Windowed screenshots need a display and use only the game's own `--screenshot` flag (never desktop capture); window shapes come from Godot's own `--resolution WxH` engine option. **FPS below 60 is a failure**, read after `--settle=300` frames in level 1 with scripts and AI running. **Automated runs never capture the mouse** (`ViewerArgs.Batch` gains `--menu-input`; menus never capture it either), batch runs never play the intro video, never apply the stored video settings and never write the player's slots.
- Error policy: an unreadable or invalid slot file is a **damaged** slot (shown, never overwritten silently, Task 4); an unknown string key draws `⟦key⟧` and warns once; an invalid stored binding is dropped with a warning and its default used; an invalid settings value is clamped. None of these throws in the game.
- Leave other processes alone (a foreign `godot …` run may be active; ignore it).

## Review Focus

Five input classes the spec implies but no rule-by-rule test covers, most likely first. Each is pinned by a test in the owning task.

1. **A corrupt or half-written slot file** (truncated JSON after a crash mid-write on a filesystem without atomic rename, a leftover `slot-N.json.<guid>.tmp`, a file of a future version, a hand-edited file with a level out of range, an empty file). Expected: the slot shows as damaged with its reason, Continue and Load ignore it, New Game on it asks to overwrite and then sets the old bytes aside as `slot-N.damaged-<stamp>.json` before writing, temp files are ignored and removed, and no code path writes over a damaged file without that confirmation. Task 4, `A_truncated_slot_file_loads_as_damaged`, `A_damaged_slot_is_never_overwritten_until_set_aside`, `Leftover_temp_files_are_ignored_and_removed`.
2. **A rebinding that leaves an action unbound or binds Esc** (binding the key of an action whose own other slot is empty, so the swap has nothing to give back; binding Esc or an F-key; binding a pad button into a keyboard column; a settings file naming a reserved key or an unknown action). Expected: Esc and F1–F12 are refused (Esc cancels the capture); a swap that leaves the other action without any binding flags it in red; leaving the Controls tab while a required action (the four moves, jump, punch, kick, fire, use) has no keyboard/mouse binding restores that action's defaults with a notice; stored garbage is dropped with a warning. Task 8, `Swapping_into_an_action_without_a_previous_binding_leaves_it_unbound_and_flagged`, `Escape_and_function_keys_are_refused`, `Leaving_with_a_required_action_unbound_restores_its_default`, `Stored_binding_to_a_reserved_key_is_dropped`.
3. **Quit to the main menu during a cutscene, a skip, a modal screen or while dying** (pad Start during level 1's opening; Esc while the skip fast-forwards; pause asked while a text console or splash screen is open; the death screen's fade running). Expected: pause opens only when Play owns the input (no skip running, no Play screen open, not loading); a pause during a cutscene freezes it; Quit stops Play cleanly (no sound, film, skip or modal survives; `PlayMode.Active` false; the mouse is free) and writes nothing to the slot; the death screen offers Quit to main menu itself. Task 3, `Pause_opens_only_when_no_play_screen_or_skip_owns_escape`, `Pause_is_refused_while_loading_or_dying`; Task 6, `Quitting_to_the_menu_writes_nothing`; Task 11, `scripts/menu-runs/quit-in-cutscene.txt`.
4. **Continue or Load when the slot's level is missing from the chosen data set** (a slot made with AE's levels 12/14 opened on vanilla is impossible because slots are per data set, but a user who copies files, a migrated legacy file naming a level the set lacks, or a level folder removed from the data). Expected: Continue resolves to the most recently written **playable** slot (skipping that one), the main menu's Continue is disabled with a reason when none is playable, and Load lists the slot's entries with the missing level greyed out ("not in this data set"), never starting a load that fails. Task 4, `Continue_skips_a_slot_whose_level_the_data_set_lacks`, `Load_list_greys_out_levels_the_data_set_lacks`.
5. **A gamepad unplugged mid-menu, mid-capture or mid-play** (and plugged back in). Expected: menus keep working with keyboard and mouse with the focus unchanged; a capture waiting for a pad button is cancelled; in Play the pause menu opens (the modern convention; the original had no pads); reconnecting changes nothing until a pad input arrives. Task 9, `A_lost_pad_during_capture_cancels_it`, `Pad_lost_in_play_requests_pause_only_when_the_pad_was_in_use`.

Window resizes while a menu is open (Task 2, `ToVirtual_maps_a_click_after_a_resize`) and the four window shapes (Task 12 screenshots) are covered by the layout model.

## Rulings made while planning (deviations from the spec and its rules, with reasons)

These are decided here so the tasks agree; each implementing agent confirms them in its scratch build and records any measured deviation in this section before changing an interface.

- **Task boundaries (spec §6).** Item 1 is Tasks 1–3; item 2 is Tasks 4–6; item 3 is Tasks 7–9; item 4 is Task 10; item 5 is Tasks 11–13. Why: the foundation (text, font, skin, navigation) before any screen; the pure slot model before its screens; the bindings model before rebinding. Cost if wrong: re-sequencing only.
- **Rebasing on 5b-1.** M6 uses 5b-1's names unchanged: `OniNextgen.Formats.Templates.Difficulty { Easy, Normal, Hard }`, `DifficultyFactors` (with `Normal`), `DifficultySettings.Read(InstanceFile level0)`, `LevelData.Difficulty` (stays the Normal column), `Settings.AwarenessIndicator`, F11 and `--ai-debug`, `scripts/ai-check.sh`, `LevelPhase.Perception` (not touched). If 5b-1 merged with different names, the task writer follows `main` and amends this skeleton. Why: M6 is built after 5b-1. Cost if wrong: renames.
- **Pure models in `game/src`, linked into the tests.** Saves, menu navigation, layout, bindings and the string table are pure C# in `game/src/…/Model/` (or `Saves/`, `Localization/StringTable.cs`) and the test project links them with globs (`<Compile Include="..\..\game\src\Saves\**\*.cs" Link="Saves\%(RecursiveDir)%(Filename)%(Extension)" />`, likewise `Menus\Model`, `Controls\Model`). Godot-side files in the same folders never sit under `Model/` (Saves has none). Why: spec §3.1 puts them in `game/src/`; the test project already compiles `ViewerArgs.cs` this way; a new project would need its own references for `Checkpoint` and `Difficulty` anyway. Cost if wrong: moving files into a project, no logic change.
- **Font (spec §3.4).** **PT Sans** Regular and Bold (ParaType, SIL OFL 1.1; Google Fonts repository `ofl/ptsans`), as `game/fonts/PTSans-Regular.ttf`, `game/fonts/PTSans-Bold.ttf` and its licence `game/fonts/OFL.txt` (the task records the files' SHA-256 in the commit message). **Measured in Task 1:** fetched from google/fonts at commit `468fc9162a8de64e4aa49a289b0ddcfc94ba072b` (`PT_Sans-Web-Regular.ttf` SHA-256 `9cc831490532009bae2b3ce0d39c62adfc889060beb421593bfd9d2396d0f10a`, `PT_Sans-Web-Bold.ttf` `3128bd5ecf01816e59a23d54c57a7a6b14615b07db53ff277c77376010265b05`, `OFL.txt` `2758cf7a872827f39661cf8cc24188113c030447aefb5ca7145993650076ca8c`; 0.9 MB together); command-line Godot runs create no `.import` files for them. Loaded at run time with `FontFile.LoadDynamicFont` from the globalized `res://fonts/…` path, so nothing depends on Godot's import step; `.import` files the editor may create are committed with the fonts. Why PT Sans: a humanist sans close in spirit to Tahoma, designed with full Cyrillic by a Russian foundry, about 0.7 MB for both weights; Noto Sans is larger for no gain here. Cost if wrong: swapping two files and one constant.
- **String tables (spec §3.1 "Strings").** One UTF-8 tab-separated file `game/text/strings.tsv`: `key<TAB>en<TAB>ru`, `#` comments and blank lines ignored, `\n` and `\t` escapes, `{0}`-style placeholders filled with the invariant culture. Not Godot's CSV translations: Godot's importer would generate `.translation` files beside a `.csv` and the run would depend on the editor's import; a `.tsv` is read directly with `System.IO` (in Godot from the globalized `res://text/strings.tsv`, in tests from the repository path). Keys are dotted (`menu.main.new_game`); our own writing only, never a line from the data. An export filter for `text/*.tsv` and `fonts/*` is a later packaging task. **Amended in Task 1:** each task adds the keys it uses (Task 1 only the death and loading keys; Task 3 the main menu, pause, help and input-name keys); `Every_key_used_in_game_code_exists` also checks every string literal that starts with a table prefix (`"menu.…"`, `"pause.…"`…), so keys passed as widget data are covered; an empty cell falls back to English. Cost if wrong: a converter to Godot's format.
- **Language default (spec §5 open question, resolved as proposed).** Follow the OS (`OS.GetLocaleLanguage()` is `ru` → Russian, else English), the data set's language ignored; `[text] language` = `""` (auto), `en` or `ru`; a change applies at once (every open screen re-reads its strings via `Strings.Changed`). **Amended in Task 1:** `--language=en|ru` sets the language for one run without saving (screenshots and checks never write `settings.cfg`). Cost if wrong: one default.
- **Level and movie titles are ours.** The Load, Movies and Training lists name levels with our own short descriptive titles (`level.N.title`, e.g. "Warehouse" / "Склад"; unknown numbers "Level N" / "Уровень N"), save points as "Level start" / "Save point K", never the data's level names (the developer picker keeps reading them). **Measured in Task 6:** both data sets have all 14 levels of `LevelOrder`; our titles: 1 Warehouse, 2 Assembly line, 3 Research wing, 4 Airfield, 6 Cargo hangars, 8 Headquarters, 9 Generating station, 10 Reactor halls, 11 Government tower, 12 Above the city, 13 Dreamscape, 14 Mind lab, 18 Headquarters under siege, 19 Fortress (`SlotText.LevelTitle`; Tasks 10's Movies and Training use it). Why: the own-text ruling. Cost if wrong: string edits.
- **Menu look and background (spec §3.4).** `UiSkin` draws cut-corner panels with a 2-pixel bevel in the original's frame blue, orange text, a brighter bevel and a left marker for focus and dim text for disabled items, proportions measured from the original layouts and noted in the code. **Measured in Task 1:** colours sampled from the original's text console as our HUD draws it: the frame is a tube (light edge #6699EE, dark core #14478C, light edge), button fill #114488, text #FF7F00, headings #74D0FF; `UiSkin.Cut` = 16 virtual pixels (panels cut top-left/bottom-right with a slanted tab on the top edge; buttons cut top-right/bottom-left, 0.75 × Cut), the tube 1 + 2 + 1 pixels at scale 1; focus = lighter fill and frame, an orange arrow marker at the left, three slashes at the top-right cut. Widgets are placed in window pixels and fonts rasterised at the scaled size (no node scaling), so every window size is crisp. The background is ours: a dark blue vertical gradient with faint animated scanlines and a slowly drifting grid, drawn by code (no shader file, no level render). Why: the 3D hangar view would load level 1 (seconds, and a Bungie render behind the menu). Cost if wrong: one background class.
- **Menu sounds.** Two short sounds synthesised at start-up (`UiSounds`: a 25 ms focus tick and a 60 ms accept click as `AudioStreamWav`, on the Effects bus so the effects volume applies); nothing from the data. Cost if wrong: silence instead.
- **Layout on a virtual canvas (spec §5 risk).** Every menu is laid out in a 1280×720 safe area scaled uniformly by `min(w/1280, h/720)` (at least 0.5) and centred; the background fills the whole window. A resize re-fits at once (`Viewport.SizeChanged`). The project's stretch mode stays as it is, so the HUD is unaffected. Cost if wrong: per-screen anchors.
- **Boot flow and developer screens (spec §2, §3.2).** With no launch flag: the intro video if not seen yet (`[play] intro_seen`, set after it played or was skipped; never in batch runs or with `--no-intro`) → main menu. `--level`, `--character`, `--print-levels` and every batch flag start exactly as today (no menu). `--dev` starts on the developer level picker exactly as today, where Esc in Play toggles the picker; the main menu has no developer entry. A first start without a configured data folder shows today's folder dialog before the menu. `--menu=SCREEN` opens that screen (for screenshots and debugging; with `--level=N --play` the pause menu opens over Play). **Amended in Task 3:** the intro-once rule applies to every interactive start (also `--level`), and `intro_seen` is written only when the intro file exists (an AE start never marks it); with `--level=N --play` only `pause` and `help` open over Play; `--menu=test` (Task 2's widget screen) stays as a developer screen; a menu screen of a later task shows the main menu with a warning until that task. **Amended in Task 7:** `settings-<tab>` also opens over Play (over the pause menu) with `--level=N --play`. Cost if wrong: a menu entry for developers.
- **Pause, Esc and Start (spec §3.2).** Esc is reserved (pause/back, not rebindable). In story, training and movie Play: Esc skips when a skip is offered (as today), otherwise opens the pause menu; the pad's Start always opens the pause menu (also during a skippable span), the pad's Back skips. Pause is refused while a skip runs, while loading, or while a Play screen (text console, splash, death screen, script console) owns the input — that screen handles Esc. The pause menu sets `PlayMode.Paused` (the world, sound and films freeze as with today's picker) and frees the mouse; Resume captures it again (never in batch runs). "Restart from last save point" is the death screen's retry path (the slot's latest save point of the level, else 0). "Objectives" closes the menu and shows the current objective as the O key does (the level's own text, not menu text); "Help" shows our own controls page built from the current bindings. The death screen gains a third button, "Quit to main menu". **Amended in Task 3:** the pause menu (and the death screen's Quit) exist only in Play started from the menus (`PlayMode.PauseMenuEnabled`/`OffersQuit`); `--dev`, `--level` and batch runs keep Esc → developer picker exactly. Quit to main menu from the pause menu asks first (Yes/No, No focused; the death screen's does not); quitting unloads the level at once without the loading screen (it would only flash). Continue is the main menu's first item (focused when enabled, the modern convention); Settings shows disabled in both menus until Task 7, Continue/Load/Movies/Training disabled until their tasks. Until Task 6 a menu game keeps its continues in a `MemoryCheckpointStore` (never written). Cost if wrong: input mapping only.
- **Slots are the checkpoint store (spec §3.3 "one code path").** A `SaveSlot` holds its continues in a `MemoryCheckpointStore` plus its metadata; `SlotCheckpointStore : ICheckpointStore` is what `LevelWorldOptions.Checkpoints` receives in story Play, and its `Put` (called by `save_game` on the same tick as in 5a) records the checkpoint in the slot and raises `Changed`, on which `Main` writes the slot file (where 5a wrote `checkpoints-<set>.json`). The checkpoint JSON is moved from `JsonCheckpointStore` into a shared `CheckpointJson` (Simulation) used by both; `JsonCheckpointStore` remains only to read legacy files for the migration. Training, Movies, `--dev` and `--level` runs use a memory store and never write; `--level=N --play --slot=K` plays with slot K's store (so `--from-save` keeps working from saved continues). **Measured in Task 6:** a `--slot` run is a story session (its slot's difficulty; the slot is written as it plays) without the pause menu (Esc keeps opening the developer picker); a slot that is empty or damaged is a warning and a developer run. The slots' folder is `--save-root`, else `user://` in an interactive run; a batch run without `--save-root` has three empty slots in memory and reads and writes nothing. `--level` runs no longer read `checkpoints-<set>.json` (it is only migrated). `MemoryCheckpointStore.SetLatest` becomes public (restoring a slot). Cost if wrong: one adapter class.
- **Slot file (spec §3.1).** `<root>/saves-ae/slot-1.json` … `slot-3.json` (`saves-vanilla/` for vanilla), `<root>` = Godot's `user://` globalized, or `--save-root`. JSON: `{"version":1,"difficulty":"normal","created":ISO,"written":ISO,"playSeconds":n,"last":{"level":L,"savePoint":K},"reached":{"1":[0,1,2]},"latest":{"1":2},"checkpoints":[…CheckpointJson…]}`. Atomic writes (temp file + move) as 5a. Timestamps UTC ISO 8601 from the game's clock.
- **Damaged slots (Review Focus 1).** Unreadable, invalid JSON, a missing field, an unknown version or an out-of-range value → `SlotState.Damaged` with a reason; shown as "Damaged"; Continue and Load ignore it; New Game on it asks "overwrite", and on yes the old file is renamed `slot-N.damaged-<yyyyMMdd-HHmmss>.json` before the new slot is written; Delete asks and removes it. `*.tmp` files in the folder are ignored and deleted on load. `SaveSlotFiles.Write` throws `InvalidOperationException` for a slot that is damaged on disk and not set aside. **Measured in Task 4:** damaged = empty text, not JSON, not an object, a missing field, `version` ≠ 1, an unknown difficulty, a bad time, a negative or non-finite play time, a level outside `LevelOrder.Numbers`, a save point outside 0–9 anywhere, or a `last` point not among the reached ones; `Write` reads the file on disk before every write (so a file damaged after loading is protected too); a second set-aside in the same second gets `-2`, `-3`…; times are written as UTC with `Z` (`Utf8JsonWriter` would escape the `+` of `+00:00`). Cost if wrong: a stray backup file.
- **Migration (spec Done-when 3).** When `saves-<set>/` has no `migrated` marker file: if `checkpoints-<set>.json` (same root) parses and holds any continue and `slot-1.json` does not exist, slot 1 is created from it: difficulty Normal, `reached` = every stored (level, save point) plus save point 0 of each such level, `last` = the latest save point of the stored level that comes last in `LevelOrder.Numbers`, created/written = the legacy file's modification time, play time 0. The marker is written in every case (also when the legacy file is missing or corrupt — a warning), so deleting slot 1 never re-migrates. The legacy file is never changed or deleted (the backup). Cost if wrong: one re-migration.
- **Continue and Load (spec §3.3).** Continue = the Ready slot with the newest `Written` whose `Last` level exists in the data set (Review Focus 4). Load = choose a slot → a level → a save point among those reached in that slot (save point 0 "Level start" included for every level entered); `--unlock-all` adds save point 0 of every level in the data set to every slot's list. Loading a save point > 0 starts the level with that slot's store and `SavePoint = K`, exactly as a retry does. Cost if wrong: list contents.
- **Slot updates beyond save points (spec §3.2 "with the slot updated").** New Game writes the new slot at once (its difficulty, level 1's start reached and last), so a quit before the first save point still continues at level 1's start with that difficulty. Winning a level records (next level, 0) as reached and last, written as the next level starts to load; nothing else writes: quitting to the menu, dying, retrying, Training and Movies write nothing. Play time is counted in `game/` (seconds of `_Process` delta while story Play is active, not paused and not loading; with `--fixed-fps` that is game time) and stored with each write; time after the last write is lost on quit (the slot holds the game up to its last save point). Cost if wrong: play time a little short.
- **Difficulty (spec §3.1, R-Difficulty).** `LevelWorldOptions.Difficulty` (default Normal) chooses the column; `LevelData.DifficultyColumns` holds all three ONGS columns (filled where 5b-1's loader calls `DifficultySettings.Read`; a missing column falls back to Normal with one warning); `LevelWorld.Difficulty` returns the chosen `DifficultyFactors`, and **every later 5b reader uses `LevelWorld.Difficulty`** (5b-1's `LevelData.Difficulty` stays the Normal column for its own tests). M6 applies the two factors that need no AI: player health × at the player's creation (before `restore_game`, whose existing max-health scaling then applies) and enemy health × for characters hostile to the player when created. **Measured in Task 5:** "hostile" = the character's team regards Konoko's as hostile (`Teams.Hostile(team, Konoko)`: the Syndicate); the factor applies to the class health plus the placement's extra health, for every character the scripts create (initial placements, `ai2_spawn`, `chr_create`) and F5's respawn of the player; Play's sparring partners (duel, range, G) are not scaled; 150 of 200 saved on Normal restores to 195 of 260 on Easy. The AI factors (melee notice, block, dodge, inaccuracy) and Hard's UpgradeDifficulty class swap stay with 5b. Batch and developer runs are Normal unless `--difficulty=easy|normal|hard`. Why: the choice must be visible now and must not perturb the checks (Normal is ×1). Cost if wrong: Hard is only slightly harder until 5b.
- **Rebindable actions (spec §2, §3.1 "Input").** Rebindable (each with two keyboard/mouse slots and one pad slot): the four moves, walk, sprint, jump, crouch, punch, kick, fire, alternate fire, reload, swap, drop weapon, use, hypo, objective, HUD help (H becomes an action `hud_help`), zoom in/out, skip; pad-only: `look_left/right/up/down` (the right stick). Fixed and not listed: Esc (pause/back), F1–F12, the script console (backquote), labels (L), respawn (F5), weapon rack (B) and the sparring keys (G, X, [, ], P, −, =). Defaults equal today's keys exactly (so the checks see no change). Pad defaults (Xbox names; Godot's `JoyButton` / `JoyAxis` codes): left stick move, right stick look, A jump, B crouch, X punch, Y kick, RT fire, LT alternate fire, RB use, LB swap, D-pad up hypo, D-pad down reload, D-pad left drop weapon, D-pad right objective, L3 sprint, R3 walk, Back skip, Start pause (fixed). Stored in `settings.cfg` `[controls] bind.<action> = "<primary>;<secondary>;<pad>"` with `InputBinding.Encode` (`key:<code>`, `mouse:<button>`, `padbutton:<n>`, `padaxis:<n>:<±1>`, empty = none). **Measured in Task 8:** Godot's codes read from GodotSharp 4.7.2 (Esc 4194305, F1–F12 4194332–4194343, Enter 4194309, keypad Enter 4194310; `JoyButton` A 0 … Back 4, Start 6, L3 7, R3 8, LB 9, RB 10, D-pad 11–14; `JoyAxis` sticks 0–3, triggers 4/5) are `ActionCatalog` constants; 26 rebindable actions in the Controls tab's order (moves, walk, sprint, jump, crouch, punch, kick, fire, `fire2`, reload, swap, drop weapon, use, hypo, objective, `hud_help`, zoom in/out, skip, then the four `look_*`); required (restored on leaving the tab): the four moves, jump, punch, kick, fire, use; labels are our `action.<name>` strings (added in Task 8); `pause` is a fixed action. Load: a stored slot that does not decode, names a reserved key or the wrong family keeps its default with a warning, an empty stored slot stays empty, duplicates are dropped after the first in catalogue order. **Amended in Task 9:** `PlayInput.Register(InputBindings)` registers the rebindable actions through `InputMapAdapter.Apply` (keys by physical code; pad events with `Device = -1`, every pad; a 0.2 action dead zone, none for `look_*`) and the fixed ones as before plus `pause` (Esc, pad Start); Esc left `skip` (Enter, keypad Enter, pad Back) for `pause`, and in Play Esc still skips when a skip is offered; H is the action `hud_help`. Interactive runs load `[controls] bind.*` (garbage dropped, then `RestoreRequired` with a warning); **batch runs use the default bindings, a 1× mouse, no inversion and 2.5 rad/s** (as they ignore the video settings). The Controls tab is one scrolling widget `ControlsTab : MenuWidget` owning every cell as an item `bind.<action>.<0|1|2>` (26 rows do not fit the panel; `MenuWidget.Reveal` scrolls it); Esc or the pad's Start cancel a capture; every accepted change is saved at once; leaving the tab or the screen runs `RestoreRequired` with a notice. Cost if wrong: defaults.
- **Conflicts (spec Done-when 4 "shown and resolved (swap)").** Binding input X to (action A, slot s) when X is held by (B, slot t) of the same device family (keyboard/mouse slots or the pad slot) gives B's slot t A's previous binding in s; if that was empty, B's slot becomes empty and B is flagged (red) when B has no binding left in that family. The notice names B. **Measured in Task 8:** binding the action's own other keyboard slot swaps its two slots without a notice; `Unbound(pad: true)` lists only actions whose default has a pad input (zoom and HUD help have none); `Reset` and `RestoreRequired` take the defaults back from whoever holds them, so a family never holds a duplicate. Cost if wrong: one rule.
- **Menu navigation inputs (fixed, spec §3.1).** `menu_up/down/left/right` (arrows, D-pad, left stick), `menu_accept` (Enter, Space, pad A), `menu_back` (Esc, pad B), `menu_tab_previous/next` (Shift+Tab / Tab; pad LB / RB), mouse hover focuses and a click accepts, the wheel scrolls lists. Registered by `MenuInput`, never in the rebinding list. **Amended in Task 2:** the pad part (D-pad, left stick with a 0.5 push threshold re-armed under 0.25, A, B, LB/RB) is in from Task 2; Task 9 adds only pad loss and capture (`MenuNavigator.DeviceLost`, `PauseGate.PauseOnPadLost`, both with their tests, move to Task 9). **Amended in Task 9:** `MenuNavigator.DeviceLost(bool pad)` returns whether it cancelled a capture (the canvas tells the screen, `MenuScreen.DeviceLost`); `MenuCanvas` and `PlayMode` subscribe to `Input.JoyConnectionChanged` themselves; Play pauses when the pad of the last input (`PlayMode.PadInUse`) is unplugged in Play from the menus; `MenuInput`'s pad events match every device; Play's text console (A/D-pad right next, D-pad left back, B close, up/down scroll), splash screen and intro video take the pad too. Cost if wrong: one table.
- **Mouse and pad look (spec §3.5).** `PlayCamera.MouseSensitivity` (0.003 rad/px) becomes the 1.0× base of a `[controls] mouse_sensitivity` factor (0.25–4); `[controls] invert_y`; the pad's right stick turns the camera at `[controls] pad_look_sensitivity` rad/s at full deflection (default 2.5, 0.5–6) after a 0.15 radial dead zone, through the same `PlayCamera.Look` path as the mouse. **Measured in Task 9** (headless, simulated stick events): `PlayCamera.Look` and `PlayCamera.PadLook` both end in `PlayCamera.Turn(yaw, pitch)`; full right for 518 ms at 4 rad/s turned 2.013 rad, 0.1 turned nothing, −0.575 (half the travel past the dead zone) turned at 2 rad/s; `invert_y` applies to both; the Controls tab shows the stick speed in °/s (0.25 rad/s steps). **Pending the pad:** no gamepad was connected while Task 9 was written; the hands-on list is Task 9 Step 14 (record the pad's model and OS here). Cost if wrong: tuning.
- **Video (spec §3.5).** `[video] mode` (windowed / borderless / fullscreen), `width`/`height` (0 = the project default 1600×900), `vsync` (on), `max_fps` (0 = no limit; 60, 120, 144, 240), `fov` (the gameplay camera's vertical field of view, default 70 = today's `GameplayFieldOfView`, 50–100; cutscene cameras keep the data's 45°). Applied at once from the Video tab and at start-up of **interactive** runs only; batch runs ignore them so screenshots and FPS checks stay reproducible. **Amended in Task 7:** `borderless` is Godot's `WindowMode.Fullscreen` (a borderless window over the screen), `fullscreen` is `ExclusiveFullscreen`; the window size applies in windowed mode only (centred), 0 leaves the window as the project or `--resolution` made it; `VideoApplier` applies only what changed. Every settings change is saved at once (`Settings.Save` raises `Settings.Changed`, Main's `ApplySettings` follows). `--settings=FILE` reads and writes that file instead of `user://settings.cfg`; a batch run without it never writes settings (`Settings.Persist` false), so checks that change settings pass a throw-away `--settings` (and `--save-root`). Volumes are shown 0–200 % (the file's 0–2 range). Cost if wrong: none for the checks.
- **Subtitles (spec §3.5).** `[text] subtitle_size` (0.75–1.5, default 1) scales the subtitle font only (not messages or consoles). Cost if wrong: one factor.
- **Movies (spec §3.1, Done-when 6).** The list: the intro video (vanilla's `intro.bik`, when present), then the **opening** of every level reached in any slot of the data set, in `LevelOrder`, then the outro video (`outro.bik`, when present and the last level of the set has been reached). A level opening plays the level from save point 0 with its scripts, a memory store, Normal difficulty and the player's game input ignored (Esc still skips back), until the cutscene state ends after having begun (or the level ends, or 3 minutes of game time pass), then returns to Movies. Mid-level cutscenes are not listed: they depend on the state the scripts built on the way (cost if wrong: a later "scene replay" with save points). Videos reuse 5a's conversion (`user://video/<name>.ogv`). **Measured in Task 10:** "the cutscene state" is `OpeningWatch`: the opening begins when the scripts take her control (a cutscene, the bars or input off: level 1's opening has no `begin_cutscene`, only input off from tick 1) and ends on the first tick after that with her input back, no cutscene, no bars and the camera following her (level 1 at tick 1309, level 2 at 4667 AE / 4665 vanilla, level 13 at 10117, AE level 14 at 3394), or when the level ends, after 10,800 ticks, or when nothing has begun within 1,800 ticks (AE level 12 and vanilla level 14 never take her control); a movie dismisses the modal screens itself, ignores all game input but Esc, Enter, pad Start and Back (which leave it), never shows the death screen or wins, and has no pause menu; `PlayMode.CutsceneEnded` returns to Movies. AE has `outro.bik` but no `intro.bik`; the main menu's Movies is disabled while the list is empty.
- **Training Room (spec Done-when 6).** A list of the levels reached in any slot (level 1 always), played with scripts off (`Scripts = false`, the sandbox of milestones 3–4b) at Normal with a memory store; the sparring panel, G spawns, B lays out the weapon rack, F5 respawns; a help line (our text) lists those keys. The sparring keys, B and F5 work only in Training and developer runs, never in story Play. Never writes a slot. **Measured in Task 10:** `PlayMode.SandboxKeys` (Training, Developer) gates G, X, [ ], P, − =, B, F5 and Main's F10; the viewer's static placements are hidden too (an empty level); the pause menu works as in a story game and its Quit returns to the Training list; the help line is `TrainingHint` (bottom of the window) and the list's two lines; the sparring panel is in our words (`sparring.*`) and PT Sans. Cost if wrong: one switch.
- **Scripted menu run (spec §4).** `--menu-input=FILE` (a batch run, never captures the mouse) runs our own step file against the menu model and Play: `press <command>`, `choose <item>`, `expect screen <id>`, `expect focus <item>`, `expect continue <level> <point> <difficulty>`, `play <playthrough file> until saved <K>` (5a's Playthrough runner drives the level until the slot records save point K), `pause`, `wait <ticks>`, `restart` (drops every in-memory slot and re-reads the save root, as a fresh start would). `scripts/menu-check.sh` runs `scripts/menu-runs/*.txt` on both sets with a fresh `--save-root` and prints `menu RUN SET: steps S/S slot=N level=L point=K difficulty=D`. **Amended in Task 11:** `play FILE until saved K` watches the story game's slot (`SaveSlot.Last`), so `Playthrough.cs` gains no `wait saved` (it would have been unused); added steps `expect absent ITEM`, `expect play L K D`, `expect cutscene`, `expect slot N empty|ready|damaged`; an expectation is retried for 120 frames, any other step has 120 s (play has the playthrough's 1800 s); exit 10 on a failed step; `--menu-input` also starts on the main menu (`BootFlow`); each run also gets a throw-away `--settings`. **Measured:** the route's first save point is 2 (K = 2); the six runs take about 2 min headless. **Amended in Task 12:** a step `expect fps MINIMUM` (`ExpectFpsStep`, judged at once, only with a window) measures the frame rate in Play started from the menus (Task 12's windowed run; not part of `menu-runs/`). Cost if wrong: step names.
- **Screenshots at four shapes (spec §4, §5).** `--menu=SCREEN --screenshot=PATH` with Godot's `--resolution` at 1280×720, 1920×1080, 1024×768 (4:3) and 2560×1080 (21:9), English and Russian. The script checks each PNG's size; if the OS clamps a window larger than the display, the run is redone at 2240×960 (still 21:9) and the clamp is recorded here. **Measured in Task 12:** no clamp on the M1 Max's display (3456 × 2234 Retina): every picture had its window's size; 16 screens (the 15 `--menu` names, the pause menu over level 1, the death screen via `--exec=0:lose`, and a new `--menu=loading` = `MenuScreenId.Loading`) × 4 × 2 = 128 pictures in about 3½ min, vanilla by default (`MENU_SHOTS_SET`), each run with a throw-away settings file and a prepared save root (slot 1 at level 4 on Hard, slot 2 damaged, slot 3 empty). Found and fixed: the Russian `controls.pad_sensitivity` ran into its slider (now «Камера с геймпада»), and a setting row's label now shrinks to the space left of its value (`MenuWidget.DrawRow`). Cost if wrong: one size.
- **The HUD's skin seam (spec §3.4, §5).** `UiSkin.Hud` (`IHudFonts`) is the one place the HUD, the dials, the weapon HUD and the text consoles get fonts from; its default forwards to today's `UiFonts`, so nothing looks different. The asset milestone swaps it. Done last (Task 12) so 5b-1's HUD edits are already in. **Measured in Task 12:** the lookups are in `HudLayer`, `HudDials`, `HudMarks` (5b-1's awareness marks), `TextConsoleScreen` and `OniTextLayout`; `WeaponHud` has none (not modified); the debug tools keep `UiFonts.Default`; `HudSeamTests` pins that only `UiFonts.cs`/`UiSkin.cs` call `UiFonts.At`; HUD pictures before and after are byte-identical (three shapes, both sets, the bitmap font too). Cost if wrong: a mechanical revert.

## Spec coverage

| Requirement | Tasks |
|---|---|
| Done-when 1: fresh start → main menu; New Game (slot + difficulty) → level 1; save point, quit, Continue resumes there with the slot's difficulty | 3, 5, 6, 11 |
| Done-when 2: Load lists every save point reached per level and starts any; a debug flag unlocks all | 4, 6 |
| Done-when 3: three independent slots; delete asks; legacy checkpoint files appear as slot 1 and stay as a backup | 4, 6 |
| Done-when 4: every action rebindable on keyboard/mouse and pad; persistence; conflicts swap; reset; fully playable with a pad, menus included | 2, 8, 9 |
| Done-when 5: volumes, subtitles, gameplay and video apply at once and persist in `settings.cfg` | 1, 7 |
| Done-when 6: Movies (intro, cutscenes of levels reached); Training Room sandbox | 10 |
| Done-when 7: mouse, keyboard, pad at 1280×720, 1920×1080, 4:3, ultrawide; FPS ≥ 60 in Play | 2, 9, 12 |
| Done-when 8: walk, duel, range, script, playthrough (and ai) checks green; batch runs skip the menu | every task; 3 (BootFlow), 13 |
| Done-when 9: the user's sign-off | 13 (pending the user) |
| §1 own-art ruling: own vector art, free font, own en/ru text, nothing from the data in menus | 1, 2, 12 |
| §3.1 `MenuScreen` stack, widgets, `UiSkin`, screens | 2, 3, 6, 7, 9, 10 |
| §3.1 `SaveSlots`, JSON, atomic, damaged, migration, Continue; pure + thin adapter | 4, 6 |
| §3.1 `InputBindings`: defaults, settings, conflicts, InputMap, pad stick/triggers, menu pad navigation | 2, 8, 9 |
| §3.1 `Strings`: en/ru tables, OS default | 1, 7 |
| §3.2 flow: intro once, menu, loading screen, pause, quit through loading, level end with slot, death screen text, batch bypass | 1, 3, 6 |
| §3.3 slot writes on the save tick, Continue, Load, difficulty per slot, Training/Movies never write | 4, 5, 6, 10 |
| §3.4 look: own frames, background, PT Sans, HUD seam, generated sounds | 1, 2, 12 |
| §3.5 settings tabs | 7, 9 |
| §4 testing: unit (slots, bindings, navigation), screenshots at four shapes, `--menu-input` run | 2, 4, 8, 11, 12 |
| §5 risks: pad rebinding across platforms, layouts, HUD seam, language default | 9, 2/12, 12, 1 |

## File Structure

```
game/text/strings.tsv                              (new) our English + Russian strings: key, en, ru
game/fonts/PTSans-Regular.ttf, PTSans-Bold.ttf      (new) PT Sans (SIL OFL 1.1)
game/fonts/OFL.txt                                 (new) the font's licence
game/src/Localization/StringTable.cs               (new, pure) Language, StringTable (parse, lookup, format, OS default)
game/src/Localization/Strings.cs                   (new) the loaded table, current language, Changed
game/src/Menus/UiSkin.cs                           (new) palette, fonts, panel/button/bevel drawing; IHudFonts seam (Task 12)
game/src/Menus/UiSounds.cs                         (new) generated focus/accept sounds on the Effects bus
game/src/Menus/MenuCanvas.cs                       (new) menu CanvasLayer: background, safe-area fit, screen stack host, --menu
game/src/Menus/MenuBackground.cs                   (new) animated gradient, scanlines, drifting grid
game/src/Menus/MenuInput.cs                        (new) fixed menu_* actions (keys, pad, mouse) → MenuCommand
game/src/Menus/MenuScreen.cs                       (new) base screen: items ↔ MenuPage, focus drawing, strings refresh
game/src/Menus/Widgets.cs                          (new) MenuButton, MenuList, Slider, Toggle, Choice, KeyBindRow, Confirm
game/src/Menus/WidgetTestScreen.cs                 (new) every widget on one page (--menu=test, developers)
game/src/Menus/MainMenu.cs, PauseMenu.cs, HelpScreen.cs        (new) main menu, pause menu, controls help
game/src/Menus/NewGameScreen.cs, SlotScreen.cs, LoadScreen.cs  (new) slot + difficulty, slot list/delete, level/save point
game/src/Menus/SettingsScreen.cs, ControlsTab.cs   (new) Audio/Gameplay/Video tabs; Controls tab (rebinding, sensitivity)
game/src/Menus/MoviesScreen.cs, TrainingScreen.cs  (new) movie list; training level list
game/src/Menus/Model/MenuNavigator.cs              (new, pure) MenuCommand, MenuItem, MenuPage, NavOutcome, MenuNavigator
game/src/Menus/Model/MenuLayout.cs                 (new, pure) 1280×720 safe-area fit, window ↔ virtual points
game/src/Menus/Model/MenuScreenIds.cs              (new, pure) MenuScreenId, --menu names
game/src/Menus/Model/BootFlow.cs                   (new, pure) StartScreen choice, intro rule
game/src/Menus/Model/PauseGate.cs                  (new, pure) PlayState, when pause may open, pad loss
game/src/Menus/Model/VideoOptions.cs               (new, pure) resolutions, frame-rate limits, FOV range, window modes
game/src/Menus/Model/MovieCatalog.cs               (new, pure) MovieEntry, MovieCatalog, TrainingRooms, OpeningWatch
game/src/Menus/Model/MenuScript.cs                 (new, pure) the --menu-input step language
game/src/Saves/SaveSlot.cs                         (new, pure) SavePointRef, SlotState, SaveSlot, LoadEntry
game/src/Saves/SaveSlots.cs                        (new, pure) the three slots, Continue resolution
game/src/Saves/SlotJson.cs                         (new, pure) slot file read/write
game/src/Saves/SlotCheckpointStore.cs              (new, pure) ICheckpointStore over a slot
game/src/Saves/SlotMigration.cs                    (new, pure) legacy checkpoint file → slot 1, marker
game/src/Saves/SaveSlotFiles.cs                    (new, pure System.IO) folders, atomic writes, temp clean-up, set-aside, delete
game/src/Saves/PlaySession.cs                      (new, pure) PlayModeKind, PlaySession (slot, difficulty, play time)
game/src/Controls/Model/InputBinding.cs            (new, pure) BindingKind, InputBinding, codec
game/src/Controls/Model/ActionCatalog.cs           (new, pure) ActionInfo, rebindable actions, defaults, reserved keys
game/src/Controls/Model/InputBindings.cs           (new, pure) BindingColumn, BindResult, InputBindings (bind, swap, reset, store)
game/src/Controls/Model/PadLookMath.cs             (new, pure) dead zone, sensitivity → turn per frame
game/src/Controls/InputMapAdapter.cs               (new) InputBindings ↔ Godot InputMap and InputEvents, labels
game/src/VideoApplier.cs                           (new) applies the video settings to DisplayServer/Engine
game/src/Main.cs                                   boot flow, menu canvas, sessions, slots, Continue/Load, pause, quit to menu, menu runs
game/src/PlayMode.cs                               PauseRequested, Kind gating (sparring/B/F5), movie mode, pad look, CutsceneEnded
game/src/PlayInput.cs                              registers from InputBindings; hud_help, look_* actions
game/src/PlayCamera.cs                             FieldOfView, Sensitivity, InvertY settable
game/src/Settings.cs                               language, subtitle size, video, controls, intro_seen keys
game/src/ViewerArgs.cs                             --dev, --menu, --menu-input, --save-root, --slot, --unlock-all, --difficulty, --settings
game/src/DeathScreen.cs, LoadingScreen.cs          our strings, PT Sans, Quit to main menu
game/src/HudLayer.cs                               subtitle size; fonts via UiSkin.Hud (Task 12)
game/src/HudDials.cs, HudMarks.cs, TextConsoleScreen.cs, OniTextLayout.cs   fonts via UiSkin.Hud (Task 12)
game/src/IntroVideo.cs, IntroConversion.cs         any named video (intro, outro), cache per name
game/src/SparringPanel.cs                          shown in Training only (and developer runs); our words; TrainingHint
src/OniNextgen.Simulation/Level/CheckpointJson.cs  (new) one checkpoint ↔ JSON (shared by JsonCheckpointStore and slots)
src/OniNextgen.Simulation/Level/Checkpoint.cs      JsonCheckpointStore uses CheckpointJson; MemoryCheckpointStore.SetLatest public
src/OniNextgen.Simulation/Level/LevelWorld.cs      LevelWorldOptions.Difficulty, LevelWorld.Difficulty, health factors at creation
src/OniNextgen.Simulation/Level/LevelData.cs       DifficultyColumns
src/OniNextgen.Simulation/Level/ScriptCharacters.cs, PlayerLoader.cs   health factors (enemy, player)
tests/OniNextgen.Formats.Tests/OniNextgen.Formats.Tests.csproj   links Saves/**, Menus/Model/**, Controls/Model/**, StringTable.cs
tests/OniNextgen.Formats.Tests/Localization/StringTableTests.cs  (new)
tests/OniNextgen.Formats.Tests/Menus/MenuNavigatorTests.cs, MenuLayoutTests.cs, BootFlowTests.cs, PauseGateTests.cs,
  VideoOptionsTests.cs, MovieCatalogTests.cs, MenuScriptTests.cs, MenuScreenIdTests.cs, HudSeamTests.cs (new)
tests/OniNextgen.Formats.Tests/Saves/SaveSlotTests.cs, SlotMigrationTests.cs, SaveSlotFilesTests.cs, PlaySessionTests.cs (new)
tests/OniNextgen.Formats.Tests/Controls/InputBindingsTests.cs, InputBindingCodecTests.cs, ActionCatalogTests.cs, PadLookMathTests.cs (new)
tests/OniNextgen.Formats.Tests/Simulation/DifficultyTests.cs     (new); CheckpointTests.cs (modified)
tests/OniNextgen.Formats.Tests/RealDataTests/DifficultyRealDataTests.cs, MovieRealDataTests.cs  (new)
tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs         new flags
tests/OniNextgen.Formats.Tests/Support/LevelWorlds.cs            difficulty columns
scripts/menu-check.sh                              (new) the scripted menu runs, both sets, fresh save root
scripts/menu-runs/new-game-continue.txt, quit-in-cutscene.txt, load-and-delete.txt   (new) our own step files
scripts/menu-shots.sh                              (new) every screen at four shapes, en + ru, into $SHOTS; PNG sizes checked
README.md, docs/viewer-checklist.md, docs/formats/hud.md, docs/formats/cutscenes.md   start flow, menus, saves, settings, pad, flags, seam, movies
```

### Task 1: Our own text, font and skin

The string table (ruling "String tables"), the bundled PT Sans (ruling "Font"), `UiSkin`'s palette and drawing
primitives, the generated menu sounds, and the first users: the death and loading screens move to our strings, our
font and our own drawn panels and buttons.

Measured and ruled while building this task (recorded in the Rulings):
- **Palette.** Sampled from the original's text console as our HUD draws it (`--exec=5:text_console level_1a
  --keep-modals=consoles`, level 1, 1600×900): the frame is a tube — light edge #6699EE, dark core #14478C, light edge
  again (about 5 px at 1.875× the 640×480 original); the button fill #114488; the text orange #FF7F00 (hud.md §3.2);
  the heading blue #74D0FF (hud.md §3.2). `UiSkin` uses these colours and draws its own shapes: panels cut at the
  top-left and bottom-right with a slanted tab on the top edge, buttons cut at the top-right and bottom-left, an orange
  arrow marker and three slashes on the focused button. Lines are anti-aliased polylines over the filled shapes, fonts
  are rasterised at the scaled pixel size (no scaled bitmaps), so every size is crisp.
- **Font files.** google/fonts `ofl/ptsans` at commit `468fc9162a8de64e4aa49a289b0ddcfc94ba072b` (pinned so the
  hashes hold): `PT_Sans-Web-Regular.ttf` (442,960 bytes, SHA-256
  `9cc831490532009bae2b3ce0d39c62adfc889060beb421593bfd9d2396d0f10a`), `PT_Sans-Web-Bold.ttf` (470,240 bytes,
  `3128bd5ecf01816e59a23d54c57a7a6b14615b07db53ff277c77376010265b05`), `OFL.txt` (4,425 bytes,
  `2758cf7a872827f39661cf8cc24188113c030447aefb5ca7145993650076ca8c`), saved as `PTSans-Regular.ttf`,
  `PTSans-Bold.ttf`, `OFL.txt` (renaming the files is allowed by the OFL; the font name is unchanged). Godot run from
  the command line creates no `.import` files for them (they are read with `FontFile.LoadDynamicFont`).
- **`--language=en|ru`** (new, not saved) shows our text in that language for one run, so screenshots and checks never
  write `settings.cfg`. `[text] language` is the stored setting.
- **Death screen text** is ours: "Mission failed" / «Задание провалено». The screen keeps Enter (= the focused choice,
  Retry by default) and R (restart); the arrow keys, the D-pad and the mouse move the focus (Godot's built-in `ui_*`
  actions: this screen lives in Play's screen layer, not in the menu canvas of Task 2).
- `loading.reading` (skeleton) is not needed: the developer picker keeps its own text. The main and pause menu keys are
  added by Task 3, which uses them (each task adds the keys it uses; the test `Every_key_used_in_game_code_exists`
  keeps the table and the code in step).

**Files:**
- Create: `game/text/strings.tsv`, `game/fonts/PTSans-Regular.ttf`, `game/fonts/PTSans-Bold.ttf`, `game/fonts/OFL.txt`, `game/src/Localization/StringTable.cs`, `game/src/Localization/Strings.cs`, `game/src/Menus/UiSkin.cs`, `game/src/Menus/UiSounds.cs`
- Modify: `game/src/Settings.cs` (`Language`), `game/src/DeathScreen.cs`, `game/src/LoadingScreen.cs` (rewritten: our strings, `UiSkin`), `game/src/Main.cs` (`Strings.Load` at start, `UiSounds.Attach`, the loading line), `game/src/ViewerArgs.cs` (`--language`), `tests/OniNextgen.Formats.Tests/OniNextgen.Formats.Tests.csproj` (link `StringTable.cs`)
- Test (create): `tests/OniNextgen.Formats.Tests/Localization/StringTableTests.cs` (with a minimal TrueType `cmap` reader in the test file)
- Test (modify): `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs`

**Interfaces:**
- Consumes: `Settings` (ConfigFile load/save), `UiFonts.Default` / `UiFonts.Bold` (the fallback for glyphs PT Sans lacks), `SoundPlayer.BusNames` and `SoundBus.Effects`, `Settings.MasterVolume` / `EffectsVolume`, `PlayMode`'s use of `DeathScreen.Open`, `Main`'s use of `LoadingScreen.Begin/Report/End`.
- Produces:
  - Namespace `OniNextgen.Game.Localization` (pure, linked into the tests): `enum Language { En, Ru }`; `sealed class StringTable` with `static StringTable Parse(string tsv, Action<string>? warn = null)`, `IReadOnlyCollection<string> Keys`, `bool Has(string key)`, `string Get(string key, Language language)` (missing → `⟦key⟧`, one warning per key; an empty cell falls back to English), `string Format(string key, Language language, params object[] args)` (invariant culture; a broken placeholder warns and returns the text), `static Language DefaultFor(string? osLanguage)`, `static Language? ParseSetting(string value)` (`en`, `ru`; anything else, `""` included, → null = auto).
  - Godot: `static class Strings` with `const string TablePath = "res://text/strings.tsv"`, `static Language Current { get; set; }` (a change raises `Changed`), `static event Action? Changed`, `static StringTable Table`, `static string Get(string key)`, `static string Format(string key, params object[] args)`, `static void Load(string? languageSetting)`.
  - `Settings.Language` (`string`, `""` = auto; `[text] language`; anything but `en`/`ru` loads as `""`). `ViewerArgs.Language` (`string?`, `--language=en|ru`, case-insensitive; not a batch flag).
  - Namespace `OniNextgen.Game.Menus`: `static class UiSkin` with colours `Frame`, `FrameLight`, `FrameDark`, `Panel`, `Button`, `ButtonFocused`, `ButtonPressed`, `ButtonDisabled`, `Text`, `TextFocused`, `TextDisabled`, `Accent`, `Danger`, `Background`; `const float Cut = 16, Bevel = 2, VirtualWidth = 1280, VirtualHeight = 720`; `static Font Regular`, `static Font Bold`; `static float ScaleFor(Vector2 window)`; `static void DrawPanel(CanvasItem c, Rect2 rect, float scale, bool focused = false)`; `static void DrawText(CanvasItem c, Vector2 at, string text, int size, Color color, HorizontalAlignment align = Left, bool bold = false)` (`at` = the top of the line; x left/centre/right by `align`); `static void DrawTextIn(CanvasItem c, Rect2 box, string text, int size, Color color, HorizontalAlignment align = Center, bool bold = false, float pad = 0)`; `static float TextWidth(string text, int size, bool bold = false)`; `static int FontSize(float virtualSize, float scale)`; nested `enum ButtonLook { Normal, Focused, Pressed, Disabled }`; `static void DrawButton(CanvasItem c, Rect2 rect, string text, ButtonLook look, float scale)`; `static void DrawMarker(CanvasItem c, Vector2 tip, float scale, Color color)`; `static void DrawBar(CanvasItem c, Rect2 rect, float fraction, float scale, bool focused = false)`; `static Vector2[] CutRect(Rect2 rect, float topLeft, float bottomRight, float topRight = 0, float bottomLeft = 0)`. `static class UiSounds` with `static void Attach(Node parent, Settings settings)`, `static void Focus()`, `static void Accept()`, `static void Back()`.
  - `DeathScreen.Open(Action retry, Action restart)` unchanged in signature (Task 3 adds the third choice).
  - Strings present after this task: `death.title`, `death.retry`, `death.restart`, `loading.level`.

- [ ] **Step 1: Bundle the font and its licence**

The font files are binary: fetch them from the pinned commit and check the hashes (the only download of this plan):

```bash
mkdir -p game/fonts
base=https://raw.githubusercontent.com/google/fonts/468fc9162a8de64e4aa49a289b0ddcfc94ba072b/ofl/ptsans
curl -sfL -o game/fonts/PTSans-Regular.ttf "$base/PT_Sans-Web-Regular.ttf"
curl -sfL -o game/fonts/PTSans-Bold.ttf "$base/PT_Sans-Web-Bold.ttf"
curl -sfL -o game/fonts/OFL.txt "$base/OFL.txt"
shasum -a 256 game/fonts/*
```
Expected:
```
2758cf7a872827f39661cf8cc24188113c030447aefb5ca7145993650076ca8c  game/fonts/OFL.txt
3128bd5ecf01816e59a23d54c57a7a6b14615b07db53ff277c77376010265b05  game/fonts/PTSans-Bold.ttf
9cc831490532009bae2b3ce0d39c62adfc889060beb421593bfd9d2396d0f10a  game/fonts/PTSans-Regular.ttf
```
Any other hash: stop and report (do not take another revision).

- [ ] **Step 2: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Localization/StringTableTests.cs`:
```csharp
using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using OniNextgen.Game.Localization;

namespace OniNextgen.Formats.Tests.Localization;

/// <summary>
/// Our own string tables (milestone 6, the ruling "String tables"): the parser, lookups and formatting, the language
/// default, and the shipped table, fonts and licence in the repository.
/// </summary>
public class StringTableTests
{
    [Fact]
    public void Parses_keys_with_english_and_russian()
    {
        var table = StringTable.Parse("menu.quit\tQuit\tВыход\ndeath.title\tMission failed\tЗадание провалено\n");
        Assert.Equal(new[] { "death.title", "menu.quit" }, table.Keys.Order(StringComparer.Ordinal));
        Assert.True(table.Has("menu.quit"));
        Assert.False(table.Has("menu.other"));
        Assert.Equal("Quit", table.Get("menu.quit", Language.En));
        Assert.Equal("Выход", table.Get("menu.quit", Language.Ru));
    }

    [Fact]
    public void Comments_and_blank_lines_are_skipped()
    {
        var warnings = new List<string>();
        var table = StringTable.Parse("﻿# a comment\n\n   \r\nmenu.quit\tQuit\tВыход\r\n# another\tcomment\twith tabs\n", warnings.Add);
        Assert.Equal(new[] { "menu.quit" }, table.Keys);
        Assert.Equal("Выход", table.Get("menu.quit", Language.Ru));
        Assert.Empty(warnings);
    }

    [Fact]
    public void Escaped_newline_and_tab_are_unescaped()
    {
        var table = StringTable.Parse("help.text\tOne\\nTwo\\tthree \\\\n\tОдин\\nДва\n");
        Assert.Equal("One\nTwo\tthree \\n", table.Get("help.text", Language.En));
        Assert.Equal("Один\nДва", table.Get("help.text", Language.Ru));
    }

    [Fact]
    public void A_missing_key_returns_a_marker_and_warns_once()
    {
        var warnings = new List<string>();
        var table = StringTable.Parse("menu.quit\tQuit\tВыход\n", warnings.Add);
        Assert.Equal("⟦menu.nothing⟧", table.Get("menu.nothing", Language.En));
        Assert.Equal("⟦menu.nothing⟧", table.Get("menu.nothing", Language.Ru));
        Assert.Equal("⟦menu.nothing⟧", table.Format("menu.nothing", Language.En, 3));
        Assert.Single(warnings);
        Assert.Contains("menu.nothing", warnings[0]);
    }

    [Fact]
    public void Duplicate_key_warns_and_the_first_wins()
    {
        var warnings = new List<string>();
        var table = StringTable.Parse("menu.quit\tQuit\tВыход\nmenu.quit\tLeave\tУйти\n", warnings.Add);
        Assert.Equal("Quit", table.Get("menu.quit", Language.En));
        Assert.Single(warnings);
        Assert.Contains("line 2", warnings[0]);
        Assert.Contains("menu.quit", warnings[0]);
    }

    [Theory]
    [InlineData("menu.quit\tQuit")]
    [InlineData("menu.quit\tQuit\tВыход\textra")]
    [InlineData("menu.quit Quit Выход")]
    [InlineData("\tQuit\tВыход")]
    public void A_row_without_three_columns_warns_and_is_skipped(string row)
    {
        var warnings = new List<string>();
        var table = StringTable.Parse("menu.ok\tOK\tОК\n" + row + "\n", warnings.Add);
        Assert.Equal(new[] { "menu.ok" }, table.Keys);
        Assert.Single(warnings);
        Assert.Contains("line 2", warnings[0]);
    }

    [Fact]
    public void Format_fills_placeholders_with_the_invariant_culture()
    {
        var table = StringTable.Parse("hud.scale\tScale {0:0.0} of {1}\tМасштаб {0:0.0} из {1}\n");
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ru-RU");
            Assert.Equal("Scale 1.5 of 2000", table.Format("hud.scale", Language.En, 1.5, 2000));
            Assert.Equal("Масштаб 1.5 из 2000", table.Format("hud.scale", Language.Ru, 1.5, 2000));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void A_broken_placeholder_warns_and_shows_the_text()
    {
        var warnings = new List<string>();
        var table = StringTable.Parse("menu.bad\tLevel {1}\tУровень {1}\n", warnings.Add);
        Assert.Equal("Level {1}", table.Format("menu.bad", Language.En, 3));
        Assert.Single(warnings);
    }

    [Theory]
    [InlineData("ru", Language.Ru)]
    [InlineData("RU", Language.Ru)]
    [InlineData("ru_RU", Language.Ru)]
    [InlineData("en", Language.En)]
    [InlineData("de", Language.En)]
    [InlineData("", Language.En)]
    [InlineData(null, Language.En)]
    public void Default_language_follows_the_os(string? os, Language expected) => Assert.Equal(expected, StringTable.DefaultFor(os));

    [Theory]
    [InlineData("", null)]
    [InlineData("en", Language.En)]
    [InlineData(" RU ", Language.Ru)]
    [InlineData("fr", null)]
    public void Language_setting_parses_with_empty_as_auto(string value, Language? expected) =>
        Assert.Equal(expected, StringTable.ParseSetting(value));

    [Fact]
    public void Shipped_table_has_every_key_in_both_languages()
    {
        var warnings = new List<string>();
        string path = RepoPath("game", "text", "strings.tsv");
        var table = StringTable.Parse(File.ReadAllText(path), warnings.Add);
        Assert.Empty(warnings);
        Assert.NotEmpty(table.Keys);
        foreach (var key in table.Keys)
        {
            Assert.Matches("^[a-z][a-z0-9_]*(\\.[a-z0-9_]+)+$", key);
            Assert.False(string.IsNullOrWhiteSpace(table.Get(key, Language.En)), key);
            Assert.False(string.IsNullOrWhiteSpace(table.Get(key, Language.Ru)), key);
        }
    }

    [Fact]
    public void Every_key_used_in_game_code_exists()
    {
        var table = StringTable.Parse(File.ReadAllText(RepoPath("game", "text", "strings.tsv")));
        // Keys reach the table through Strings.Get / Strings.Format, or as data (a widget's label key): every string
        // literal that starts with one of the table's first segments ("menu.", "death."…) must be a key.
        var prefixes = table.Keys.Select(k => k[..k.IndexOf('.')]).Distinct().ToList();
        var direct = new Regex("Strings\\.(?:Get|Format)\\(\\s*\"([^\"]+)\"");
        var literal = new Regex("\"((?:" + string.Join("|", prefixes) + ")\\.[a-z0-9_.]+)\"");
        var missing = new List<string>();
        int used = 0;
        foreach (var file in Directory.EnumerateFiles(RepoPath("game", "src"), "*.cs", SearchOption.AllDirectories))
        {
            string code = File.ReadAllText(file);
            foreach (Match match in direct.Matches(code).Concat(literal.Matches(code)))
            {
                used++;
                string key = match.Groups[1].Value;
                if (!table.Has(key)) missing.Add($"{Path.GetFileName(file)}: {key}");
            }
        }
        Assert.True(used > 0);
        Assert.Empty(missing);
    }

    [Theory]
    [InlineData("PTSans-Regular.ttf")]
    [InlineData("PTSans-Bold.ttf")]
    public void Shipped_fonts_cover_latin_and_cyrillic(string file)
    {
        var mapped = TrueTypeCmap.Read(File.ReadAllBytes(RepoPath("game", "fonts", file)));
        var wanted = Enumerable.Range(0x41, 26).Concat(Enumerable.Range(0x61, 26)).Concat(Enumerable.Range(0x410, 0x40))
            .Concat(new[] { 0x401, 0x451, 0x2026, 0x2014, 0x2013, 0xAB, 0xBB, 0xD7 });
        Assert.Empty(wanted.Where(c => !mapped.Contains(c)).Select(c => $"U+{c:X4}"));
    }

    [Fact]
    public void Font_licence_is_the_ofl()
    {
        string text = File.ReadAllText(RepoPath("game", "fonts", "OFL.txt"));
        Assert.Contains("SIL OPEN FONT LICENSE Version 1.1", text);
        Assert.Contains("PT Sans", text);
    }

    private static string RepoPath(params string[] parts) =>
        Path.GetFullPath(Path.Combine(new[] { Here(), "..", "..", ".." }.Concat(parts).ToArray()));

    private static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;

    /// <summary>
    /// The code points a TrueType font maps to a glyph: its Windows Unicode <c>cmap</c> subtable (format 12 for the full
    /// range, else format 4 for the BMP), read from the table directory. Enough to check a bundled font's coverage.
    /// </summary>
    private static class TrueTypeCmap
    {
        public static HashSet<int> Read(byte[] font)
        {
            var data = font.AsSpan();
            int tables = BinaryPrimitives.ReadUInt16BigEndian(data[4..]);
            for (int i = 0; i < tables; i++)
            {
                var record = data[(12 + 16 * i)..];
                if (System.Text.Encoding.ASCII.GetString(record[..4]) != "cmap") continue;
                return ReadCmap(data[(int)BinaryPrimitives.ReadUInt32BigEndian(record[8..])..]);
            }
            throw new InvalidDataException("no cmap table");
        }

        private static HashSet<int> ReadCmap(ReadOnlySpan<byte> cmap)
        {
            int count = BinaryPrimitives.ReadUInt16BigEndian(cmap[2..]);
            int format4 = -1, format12 = -1;
            for (int i = 0; i < count; i++)
            {
                var record = cmap[(4 + 8 * i)..];
                int platform = BinaryPrimitives.ReadUInt16BigEndian(record), encoding = BinaryPrimitives.ReadUInt16BigEndian(record[2..]);
                int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(record[4..]);
                if (platform != 3) continue;
                if (encoding == 10) format12 = offset;
                else if (encoding == 1) format4 = offset;
            }
            var mapped = new HashSet<int>();
            if (format12 >= 0)
            {
                var table = cmap[format12..];
                int groups = (int)BinaryPrimitives.ReadUInt32BigEndian(table[12..]);
                for (int g = 0; g < groups; g++)
                {
                    var group = table[(16 + 12 * g)..];
                    uint start = BinaryPrimitives.ReadUInt32BigEndian(group), end = BinaryPrimitives.ReadUInt32BigEndian(group[4..]);
                    uint glyph = BinaryPrimitives.ReadUInt32BigEndian(group[8..]);
                    for (uint c = start; c <= end; c++)
                        if (glyph + (c - start) != 0) mapped.Add((int)c);
                }
                return mapped;
            }
            if (format4 < 0) throw new InvalidDataException("no Windows Unicode cmap subtable");
            var t = cmap[format4..];
            int segments = BinaryPrimitives.ReadUInt16BigEndian(t[6..]) / 2;
            int ends = 14, starts = ends + 2 * segments + 2, deltas = starts + 2 * segments, ranges = deltas + 2 * segments;
            for (int s = 0; s < segments; s++)
            {
                int end = BinaryPrimitives.ReadUInt16BigEndian(t[(ends + 2 * s)..]);
                int start = BinaryPrimitives.ReadUInt16BigEndian(t[(starts + 2 * s)..]);
                int delta = BinaryPrimitives.ReadInt16BigEndian(t[(deltas + 2 * s)..]);
                int rangeAt = ranges + 2 * s, range = BinaryPrimitives.ReadUInt16BigEndian(t[rangeAt..]);
                for (int c = start; c <= end && c != 0xFFFF; c++)
                {
                    int glyph = range == 0 ? (c + delta) & 0xFFFF : BinaryPrimitives.ReadUInt16BigEndian(t[(rangeAt + range + 2 * (c - start))..]);
                    if (range != 0 && glyph != 0) glyph = (glyph + delta) & 0xFFFF;
                    if (glyph != 0) mapped.Add(c);
                }
            }
            return mapped;
        }
    }
}
```

In `tests/OniNextgen.Formats.Tests/OniNextgen.Formats.Tests.csproj`, replace:
```xml
    <Compile Include="..\..\game\src\FontChoice.cs" Link="Viewer\FontChoice.cs" />
```
with:
```xml
    <Compile Include="..\..\game\src\FontChoice.cs" Link="Viewer\FontChoice.cs" />
    <Compile Include="..\..\game\src\Localization\StringTable.cs" Link="Localization\StringTable.cs" />
```

In `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs`, add before the class's closing brace:
```csharp

    [Theory]
    [InlineData("--language=ru", "ru")]
    [InlineData("--language=EN", "en")]
    [InlineData("--language=de", null)]
    [InlineData("--language=", null)]
    public void Language_flag_takes_en_or_ru_for_the_run(string arg, string? expected)
    {
        var args = ViewerArgs.Parse(new[] { arg });
        Assert.Equal(expected, args.Language);
        Assert.False(args.Batch);
    }
```

- [ ] **Step 3: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~StringTableTests|FullyQualifiedName~ViewerArgsTests"`
Expected: FAIL: the build stops with `error CS2001: Source file '…/game/src/Localization/StringTable.cs' could not be found`.

- [ ] **Step 4: The string table and the `--language` flag**

Create `game/text/strings.tsv`. **The three columns are separated by single TAB characters** (not spaces); the file is
UTF-8 without a BOM, LF line ends:
```text
# Our own English and Russian text for the menus and screens (milestone 6; never a line from the game data).
# One row per key: key<TAB>English<TAB>Russian. \n is a line break, \t a tab; {0}, {1} are filled in by the game.

# The death screen (Play) and the loading screen.
death.title	Mission failed	Задание провалено
death.retry	Retry from last save point	Повторить с последней точки сохранения
death.restart	Restart level	Начать уровень заново
loading.level	Loading level {0}…	Загрузка уровня {0}…
```

Check the separators: `awk -F'\t' '!/^#/ && NF && NF != 3' game/text/strings.tsv` prints nothing.

Create `game/src/Localization/StringTable.cs`:
```csharp
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OniNextgen.Game.Localization;

/// <summary>The languages of our own string tables.</summary>
public enum Language { En, Ru }

/// <summary>
/// Our own English and Russian text for menus and screens (milestone 6, the ruling "String tables"; never a line from
/// the game data). One UTF-8 tab-separated file, <c>key&lt;TAB&gt;en&lt;TAB&gt;ru</c> per row; <c>#</c> comments and
/// blank lines are skipped; <c>\n</c>, <c>\t</c> and <c>\\</c> are unescaped; <c>{0}</c>-style placeholders are filled
/// with the invariant culture. A row without exactly three columns or without a key, and a repeated key, are warned
/// about and skipped (the first row of a key wins); a missing key draws <c>⟦key⟧</c> and warns once. An empty cell
/// falls back to English. Pure C# (no Godot types) so the tests can compile it.
/// </summary>
public sealed class StringTable
{
    private readonly Dictionary<string, (string En, string Ru)> _rows;
    private readonly HashSet<string> _warned = new(StringComparer.Ordinal);
    private readonly Action<string>? _warn;

    private StringTable(Dictionary<string, (string En, string Ru)> rows, Action<string>? warn)
    {
        _rows = rows;
        _warn = warn;
    }

    public IReadOnlyCollection<string> Keys => _rows.Keys;

    public bool Has(string key) => _rows.ContainsKey(key);

    public static StringTable Parse(string tsv, Action<string>? warn = null)
    {
        var rows = new Dictionary<string, (string En, string Ru)>(StringComparer.Ordinal);
        var firstLine = new Dictionary<string, int>(StringComparer.Ordinal);
        string[] lines = tsv.TrimStart('﻿').Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].TrimEnd('\r');
            int number = i + 1;
            if (line.Trim().Length == 0 || line.StartsWith('#')) continue;
            string[] cells = line.Split('\t');
            if (cells.Length != 3 || cells[0].Trim().Length == 0)
            {
                warn?.Invoke($"strings line {number}: expected key, English and Russian separated by tabs, found {cells.Length} column(s)");
                continue;
            }
            string key = cells[0].Trim();
            if (firstLine.TryGetValue(key, out int first))
            {
                warn?.Invoke($"strings line {number}: duplicate key '{key}' (line {first} wins)");
                continue;
            }
            firstLine[key] = number;
            rows[key] = (Unescape(cells[1]), Unescape(cells[2]));
        }
        return new StringTable(rows, warn);
    }

    /// <summary>The text of <paramref name="key"/> in <paramref name="language"/>; <c>⟦key⟧</c> (warned once) when missing.</summary>
    public string Get(string key, Language language)
    {
        if (!_rows.TryGetValue(key, out var row))
        {
            if (_warned.Add(key)) _warn?.Invoke($"strings: no key '{key}'");
            return $"⟦{key}⟧";
        }
        string text = language == Language.Ru ? row.Ru : row.En;
        return text.Length > 0 ? text : row.En;
    }

    /// <summary><see cref="Get"/> with its placeholders filled (invariant culture); a broken placeholder warns and shows the text as is.</summary>
    public string Format(string key, Language language, params object[] args)
    {
        string text = Get(key, language);
        if (!_rows.ContainsKey(key)) return text;
        try
        {
            return string.Format(CultureInfo.InvariantCulture, text, args);
        }
        catch (FormatException)
        {
            if (_warned.Add(key + "#format")) _warn?.Invoke($"strings: bad placeholder in '{key}' for {args.Length} argument(s)");
            return text;
        }
    }

    /// <summary>The ruling "Language default": Russian when the OS language is Russian, English otherwise.</summary>
    public static Language DefaultFor(string? osLanguage) =>
        osLanguage is not null && osLanguage.StartsWith("ru", StringComparison.OrdinalIgnoreCase) ? Language.Ru : Language.En;

    /// <summary>The <c>[text] language</c> setting: <c>en</c> or <c>ru</c>; anything else (<c>""</c> included) is null = follow the OS.</summary>
    public static Language? ParseSetting(string value) => value.Trim().ToLowerInvariant() switch
    {
        "en" => Language.En,
        "ru" => Language.Ru,
        _ => null,
    };

    private static string Unescape(string cell)
    {
        if (cell.IndexOf('\\') < 0) return cell;
        var text = new StringBuilder(cell.Length);
        for (int i = 0; i < cell.Length; i++)
        {
            char c = cell[i];
            if (c == '\\' && i + 1 < cell.Length)
            {
                char next = cell[++i];
                text.Append(next switch { 'n' => '\n', 't' => '\t', _ => next });
            }
            else
            {
                text.Append(c);
            }
        }
        return text.ToString();
    }
}
```

In `game/src/ViewerArgs.cs`, replace:
```csharp
/// where it stopped instead (a route cut short is a way to picture a moment of the level).
```
with:
```csharp
/// where it stopped instead (a route cut short is a way to picture a moment of the level).
/// Menus (milestone 6): --language=en|ru shows our own text in that language for this run (not saved).
```
replace:
```csharp
    bool ShowNavGrid = false)
```
with:
```csharp
    bool ShowNavGrid = false, string? Language = null)
```
replace:
```csharp
        string? range = null, weapon = null, partnerWeapon = null, playthrough = null;
```
with:
```csharp
        string? range = null, weapon = null, partnerWeapon = null, playthrough = null, language = null;
```
replace:
```csharp
                exec.Add((beforeTick, line));
```
with:
```csharp
                exec.Add((beforeTick, line));
            else if (arg.StartsWith("--language=", StringComparison.Ordinal) && arg["--language=".Length..].ToLowerInvariant() is "en" or "ru")
                language = arg["--language=".Length..].ToLowerInvariant();
```
and replace:
```csharp
            aiDebug, navGrid);
```
with:
```csharp
            aiDebug, navGrid, language);
```

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~StringTableTests|FullyQualifiedName~ViewerArgsTests"`
Expected: FAIL: 59 passed, 1 failed — `Every_key_used_in_game_code_exists` (`Assert.True() Failure`: no game code uses a key yet). The two font tests and the licence test pass once Step 1's files are in place.

- [ ] **Step 5: Strings in Godot, the language setting**

Create `game/src/Localization/Strings.cs`:
```csharp
using System;
using System.IO;
using Godot;

namespace OniNextgen.Game.Localization;

/// <summary>
/// The loaded string table (<c>res://text/strings.tsv</c>, read with System.IO from the project folder, so nothing
/// depends on Godot's import step) and the current language (the ruling "Language default": the
/// <c>[text] language</c> setting, or <c>--language</c> for one run, else the OS language). Setting
/// <see cref="Current"/> to another language raises <see cref="Changed"/>; every open screen redraws with it.
/// </summary>
public static class Strings
{
    public const string TablePath = "res://text/strings.tsv";

    private static StringTable _table = StringTable.Parse("");
    private static Language _current = Language.En;

    public static Language Current
    {
        get => _current;
        set
        {
            if (_current == value) return;
            _current = value;
            Changed?.Invoke();
        }
    }

    /// <summary>Raised when <see cref="Current"/> changes.</summary>
    public static event Action? Changed;

    public static StringTable Table => _table;

    public static string Get(string key) => _table.Get(key, _current);

    public static string Format(string key, params object[] args) => _table.Format(key, _current, args);

    /// <summary>Reads the table (a missing or unreadable file leaves every text as its <c>⟦key⟧</c> marker, with a warning) and picks the language.</summary>
    public static void Load(string? languageSetting)
    {
        string path = ProjectSettings.GlobalizePath(TablePath);
        try
        {
            _table = StringTable.Parse(File.ReadAllText(path), w => GD.PushWarning(w));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"strings: {path}: {ex.Message}");
            _table = StringTable.Parse("", w => GD.PushWarning(w));
        }
        Current = StringTable.ParseSetting(languageSetting ?? "") ?? StringTable.DefaultFor(OS.GetLocaleLanguage());
        GD.Print($"strings: {_table.Keys.Count} keys, language {Current}");
    }
}
```

In `game/src/Settings.cs`, replace:
```csharp
/// magazine (R-ManualReload).
/// </summary>
```
with:
```csharp
/// magazine (R-ManualReload).
/// Milestone 6: the menus' language (<c>[text] language</c>: <c>en</c>, <c>ru</c>, or empty to follow the OS).
/// </summary>
```
replace:
```csharp
    public bool AutoReload { get; set; }
```
with:
```csharp
    public bool AutoReload { get; set; }

    /// <summary>The menus' language (milestone 6, the ruling "Language default"): <c>en</c>, <c>ru</c>, or <c>""</c> to follow the OS.</summary>
    public string Language { get; set; } = "";
```
replace:
```csharp
            settings.TextEncoding = encoding.Length > 0 ? encoding : null;
```
with:
```csharp
            settings.TextEncoding = encoding.Length > 0 ? encoding : null;
            var language = config.GetValue("text", "language", "").AsString().Trim().ToLowerInvariant();
            settings.Language = Localization.StringTable.ParseSetting(language) is null ? "" : language;
```
and replace:
```csharp
        config.SetValue("play", "auto_reload", AutoReload);
```
with:
```csharp
        config.SetValue("play", "auto_reload", AutoReload);
        config.SetValue("text", "language", Language);
```

- [ ] **Step 6: The skin and the menu sounds**

Create `game/src/Menus/UiSkin.cs`:
```csharp
using System;
using System.Collections.Generic;
using Godot;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The menus' own look (milestone 6, the rulings "No original art" and "Menu look and background"): our vector-drawn
/// cut-corner panels and buttons in the original's palette, and PT Sans (SIL OFL 1.1, <c>res://fonts</c>). Colours are
/// measured from the original's text console as drawn by the HUD (docs/formats/hud.md §3.2–3.3): the frame is a tube
/// of a light edge #6699EE around a dark core #14478C, the button fill #114488, the text orange #FF7F00 and the
/// heading blue #74D0FF; the shapes are ours. Everything is drawn in window pixels at a <c>scale</c> (window pixels per
/// virtual pixel of the 1280 × 720 safe area), with fonts rasterised at the scaled size, so it is crisp at any window.
/// </summary>
public static class UiSkin
{
    public static readonly Color Frame = new("6699ee");
    public static readonly Color FrameLight = new("c4dcff");
    public static readonly Color FrameDark = new("14478c");
    public static readonly Color Panel = new(0.008f, 0.016f, 0.035f, 0.94f);
    public static readonly Color Button = new("0f3c7a");
    public static readonly Color ButtonFocused = new("1d5cb0");
    public static readonly Color ButtonPressed = new("0a2a58");
    public static readonly Color ButtonDisabled = new(0.04f, 0.09f, 0.17f, 0.85f);
    public static readonly Color Text = new("ff7f00");
    public static readonly Color TextFocused = new("ffc040");
    public static readonly Color TextDisabled = new("7a6550");
    public static readonly Color Accent = new("74d0ff");
    public static readonly Color Danger = new("ff4a30");
    public static readonly Color Background = new("02050c");

    /// <summary>The corner cut and the frame tube's width (virtual pixels).</summary>
    public const float Cut = 16, Bevel = 2;

    /// <summary>The safe area the menus are laid out in (virtual pixels).</summary>
    public const float VirtualWidth = 1280, VirtualHeight = 720;

    public const string RegularPath = "res://fonts/PTSans-Regular.ttf", BoldPath = "res://fonts/PTSans-Bold.ttf";

    private static Font? _regular, _bold;

    /// <summary>PT Sans Regular (the system UI font when the file cannot be read, with a warning).</summary>
    public static Font Regular => _regular ??= LoadFont(RegularPath, bold: false);

    /// <summary>PT Sans Bold.</summary>
    public static Font Bold => _bold ??= LoadFont(BoldPath, bold: true);

    /// <summary>Window pixels per virtual pixel: the 1280 × 720 safe area fitted into the window, at least 0.5.</summary>
    public static float ScaleFor(Vector2 window) => Math.Max(0.5f, Math.Min(window.X / VirtualWidth, window.Y / VirtualHeight));

    /// <summary>
    /// A panel: the cut-corner shape (top-left and bottom-right cut) filled dark, framed by the blue tube, with a short
    /// tab on the top edge; <paramref name="focused"/> lights the frame.
    /// </summary>
    public static void DrawPanel(CanvasItem c, Rect2 rect, float scale, bool focused = false)
    {
        float cut = Cut * scale;
        c.DrawColoredPolygon(CutRect(rect, cut, cut), Panel);
        DrawTube(c, rect, cut, 0, scale, focused ? FrameLight : Frame);
        // The tab: a slanted bar riding on the top edge after the cut (our own detail in the original's spirit).
        float a = rect.Position.X + cut + 10 * scale, b = a + 64 * scale, top = rect.Position.Y, h = 4 * scale;
        c.DrawColoredPolygon(new[] { new Vector2(a, top), new Vector2(a + h, top - h), new Vector2(b + h, top - h), new Vector2(b, top) },
            focused ? FrameLight : Frame);
    }

    /// <summary>
    /// One line of text whose box starts at <paramref name="at"/> (the top; x is the left edge, the centre or the right
    /// edge by <paramref name="align"/>), <paramref name="size"/> window pixels high, snapped to whole pixels.
    /// </summary>
    public static void DrawText(CanvasItem c, Vector2 at, string text, int size, Color color, HorizontalAlignment align = HorizontalAlignment.Left,
        bool bold = false)
    {
        var font = bold ? Bold : Regular;
        float width = font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
        float x = align switch
        {
            HorizontalAlignment.Center => at.X - width / 2,
            HorizontalAlignment.Right => at.X - width,
            _ => at.X,
        };
        c.DrawString(font, new Vector2(MathF.Round(x), MathF.Round(at.Y + font.GetAscent(size))), text, HorizontalAlignment.Left, -1, size, color);
    }

    /// <summary>One line of text centred vertically in <paramref name="box"/> and placed horizontally by <paramref name="align"/> (with <paramref name="pad"/> at the sides).</summary>
    public static void DrawTextIn(CanvasItem c, Rect2 box, string text, int size, Color color, HorizontalAlignment align = HorizontalAlignment.Center,
        bool bold = false, float pad = 0)
    {
        var font = bold ? Bold : Regular;
        float top = box.Position.Y + (box.Size.Y - font.GetHeight(size)) / 2;
        float x = align switch
        {
            HorizontalAlignment.Center => box.Position.X + box.Size.X / 2,
            HorizontalAlignment.Right => box.End.X - pad,
            _ => box.Position.X + pad,
        };
        DrawText(c, new Vector2(x, top), text, size, color, align, bold);
    }

    /// <summary>The width of <paramref name="text"/> at <paramref name="size"/> window pixels.</summary>
    public static float TextWidth(string text, int size, bool bold = false) =>
        (bold ? Bold : Regular).GetStringSize(text, HorizontalAlignment.Left, -1, size).X;

    /// <summary>A font size in window pixels for <paramref name="virtualSize"/> virtual pixels (at least 8).</summary>
    public static int FontSize(float virtualSize, float scale) => Math.Max(8, (int)MathF.Round(virtualSize * scale));

    public enum ButtonLook { Normal, Focused, Pressed, Disabled }

    /// <summary>
    /// A button: the cut-corner shape (top-right and bottom-left cut) filled blue and framed, its label in bold orange
    /// centred. Focused: a lighter fill and frame, the brighter label, an orange marker at the left and three slashes at
    /// the top-right cut. Disabled: dim fill, frame and label.
    /// </summary>
    public static void DrawButton(CanvasItem c, Rect2 rect, string text, ButtonLook look, float scale)
    {
        float cut = Cut * 0.75f * scale;
        var (fill, frame, label) = look switch
        {
            ButtonLook.Focused => (ButtonFocused, FrameLight, TextFocused),
            ButtonLook.Pressed => (ButtonPressed, Frame, Text),
            ButtonLook.Disabled => (ButtonDisabled, FrameDark, TextDisabled),
            _ => (Button, Frame, Text),
        };
        c.DrawColoredPolygon(CutRect(rect, 0, 0, cut, cut), fill);
        c.DrawPolyline(Closed(CutRect(rect.Grow(-0.5f * Math.Max(1, scale)), 0, 0, cut, cut)), frame, Math.Max(1, scale), true);
        if (look == ButtonLook.Focused)
        {
            DrawMarker(c, new Vector2(rect.Position.X - 8 * scale, rect.Position.Y + rect.Size.Y / 2), scale, Text);
            for (int i = 0; i < 3; i++)
            {
                float x = rect.End.X - cut - (22 - 6 * i) * scale, y = rect.Position.Y - 3 * scale;
                c.DrawLine(new Vector2(x, y), new Vector2(x + 4 * scale, y - 5 * scale), FrameLight, Math.Max(1, 1.5f * scale), true);
            }
        }
        DrawTextIn(c, rect, text, FontSize(20, scale), label, HorizontalAlignment.Center, bold: true);
    }

    /// <summary>The focus marker: an orange arrow head pointing right, its tip at <paramref name="tip"/>.</summary>
    public static void DrawMarker(CanvasItem c, Vector2 tip, float scale, Color color)
    {
        float w = 10 * scale, h = 8 * scale;
        var arrow = new[] { tip, new Vector2(tip.X - w, tip.Y - h), new Vector2(tip.X - w * 0.6f, tip.Y), new Vector2(tip.X - w, tip.Y + h) };
        c.DrawColoredPolygon(arrow, color);
        c.DrawPolyline(Closed(arrow), color, 1, true);   // smooths the filled shape's edges
    }

    /// <summary>
    /// A horizontal bar (a slider's track or a progress bar): a framed cut-corner channel with the filled part
    /// (<paramref name="fraction"/> of its width, 0–1) in orange.
    /// </summary>
    public static void DrawBar(CanvasItem c, Rect2 rect, float fraction, float scale, bool focused = false)
    {
        float cut = Math.Min(rect.Size.Y / 2, 6 * scale);
        c.DrawColoredPolygon(CutRect(rect, 0, 0, cut, cut), new Color(0, 0, 0, 0.6f));
        float inset = 3 * scale;
        var inner = rect.Grow(-inset);
        float width = inner.Size.X * Math.Clamp(fraction, 0, 1);
        if (width >= 1)
        {
            var fill = new Rect2(inner.Position, new Vector2(width, inner.Size.Y));
            c.DrawPolygon(new[] { fill.Position, new Vector2(fill.End.X, fill.Position.Y), fill.End, new Vector2(fill.Position.X, fill.End.Y) },
                new[] { TextFocused, focused ? TextFocused : Text, Text, new Color("c05000") });
        }
        c.DrawPolyline(Closed(CutRect(rect.Grow(-0.5f * Math.Max(1, scale)), 0, 0, cut, cut)), focused ? FrameLight : Frame, Math.Max(1, scale), true);
    }

    /// <summary>
    /// The frame tube along a cut-corner shape: the dark core, then a light edge on each side of it (window pixels; at
    /// least one pixel each).
    /// </summary>
    private static void DrawTube(CanvasItem c, Rect2 rect, float cutA, float cutB, float scale, Color edge)
    {
        float line = Math.Max(1, MathF.Round(Bevel * scale * 0.5f, MidpointRounding.AwayFromZero));
        float core = Math.Max(2, MathF.Round(Bevel * scale, MidpointRounding.AwayFromZero));
        c.DrawPolyline(Closed(Inset(rect, line + core / 2, cutA, cutB)), FrameDark, core, true);
        c.DrawPolyline(Closed(Inset(rect, line / 2, cutA, cutB)), edge, line, true);
        c.DrawPolyline(Closed(Inset(rect, line * 1.5f + core, cutA, cutB)), edge with { A = 0.85f }, line, true);
    }

    /// <summary>The shape <paramref name="d"/> pixels inside a cut-corner rectangle (a 45° cut moves in by d·(2 − √2)).</summary>
    private static Vector2[] Inset(Rect2 rect, float d, float cutA, float cutB)
    {
        float shrink = d * (2 - MathF.Sqrt(2));
        return CutRect(rect.Grow(-d), Math.Max(0, cutA - shrink), Math.Max(0, cutA - shrink), Math.Max(0, cutB - shrink), Math.Max(0, cutB - shrink));
    }

    /// <summary>
    /// The outline of <paramref name="rect"/> with 45° cuts at its corners (clockwise from the top-left; a zero cut
    /// keeps the square corner, without repeating a point, so the polygon always triangulates).
    /// </summary>
    public static Vector2[] CutRect(Rect2 rect, float topLeft, float bottomRight, float topRight = 0, float bottomLeft = 0)
    {
        float x0 = rect.Position.X, y0 = rect.Position.Y, x1 = rect.End.X, y1 = rect.End.Y;
        var points = new List<Vector2>(8);
        void Corner(Vector2 a, Vector2 b, float cut)
        {
            points.Add(a);
            if (cut > 0) points.Add(b);
        }
        Corner(new Vector2(x0, y0 + topLeft), new Vector2(x0 + topLeft, y0), topLeft);
        Corner(new Vector2(x1 - topRight, y0), new Vector2(x1, y0 + topRight), topRight);
        Corner(new Vector2(x1, y1 - bottomRight), new Vector2(x1 - bottomRight, y1), bottomRight);
        Corner(new Vector2(x0 + bottomLeft, y1), new Vector2(x0, y1 - bottomLeft), bottomLeft);
        return points.ToArray();
    }

    private static Vector2[] Closed(Vector2[] points)
    {
        var closed = new Vector2[points.Length + 1];
        points.CopyTo(closed, 0);
        closed[^1] = points[0];
        return closed;
    }

    private static Font LoadFont(string resPath, bool bold)
    {
        string path = ProjectSettings.GlobalizePath(resPath);
        var font = new FontFile
        {
            Antialiasing = TextServer.FontAntialiasing.Gray, Hinting = TextServer.Hinting.Light,
            SubpixelPositioning = TextServer.SubpixelPositioning.Disabled, GenerateMipmaps = false,
        };
        if (font.LoadDynamicFont(path) != Error.Ok)
        {
            GD.PushWarning($"ui skin: cannot read {path}; using the system UI font");
            return bold ? UiFonts.Bold : UiFonts.Default;
        }
        // Characters PT Sans lacks (the ⟦key⟧ marker of a missing string) come from the system fonts.
        font.Fallbacks = new Godot.Collections.Array<Font> { bold ? UiFonts.Bold : UiFonts.Default };
        return font;
    }
}
```

Create `game/src/Menus/UiSounds.cs`:
```csharp
using System;
using Godot;
using OniNextgen.Simulation;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The menus' sounds (the ruling "Menu sounds"): three short tones synthesised at start-up, nothing from the data — a
/// 25 ms tick when the focus moves, a 60 ms rising click on accept and a 50 ms falling one on back. They play on the
/// Effects bus at the effects volume × the master volume of <see cref="Settings"/>, read on every play (so a change
/// applies at once); <c>--mute</c> mutes them with everything else.
/// </summary>
public static class UiSounds
{
    private const int MixRate = 22050;

    private static AudioStreamPlayer? _focus, _accept, _back;
    private static Settings? _settings;

    /// <summary>Creates the players under <paramref name="parent"/>; until then every sound is a no-op.</summary>
    public static void Attach(Node parent, Settings settings)
    {
        _settings = settings;
        string bus = SoundPlayer.BusNames[SoundBus.Effects];
        AudioStreamPlayer Make(string name, AudioStreamWav stream)
        {
            var player = new AudioStreamPlayer { Name = name, Stream = stream, Bus = bus };
            parent.AddChild(player);
            return player;
        }
        _focus = Make("UiFocus", Tone(0.025f, 2400, 2000, 0.22f));
        _accept = Make("UiAccept", Tone(0.06f, 880, 1320, 0.3f));
        _back = Make("UiBack", Tone(0.05f, 700, 440, 0.26f));
    }

    public static void Focus() => Play(_focus);

    public static void Accept() => Play(_accept);

    public static void Back() => Play(_back);

    private static void Play(AudioStreamPlayer? player)
    {
        if (player is null || _settings is null || !player.IsInsideTree()) return;
        float volume = _settings.MasterVolume * _settings.EffectsVolume;
        if (volume <= 0) return;
        player.VolumeDb = Mathf.LinearToDb(volume);
        player.Play();
    }

    /// <summary>A sine gliding from <paramref name="startHz"/> to <paramref name="endHz"/> with a 2 ms attack and an exponential decay; 16-bit mono.</summary>
    private static AudioStreamWav Tone(float seconds, float startHz, float endHz, float amplitude)
    {
        int count = (int)(seconds * MixRate);
        var data = new byte[count * 2];
        double phase = 0;
        for (int i = 0; i < count; i++)
        {
            double t = (double)i / count;
            phase += 2 * Math.PI * (startHz + (endHz - startHz) * t) / MixRate;
            double envelope = Math.Min(1, i / (0.002 * MixRate)) * Math.Exp(-4 * t);
            short sample = (short)(Math.Sin(phase) * envelope * amplitude * short.MaxValue);
            data[2 * i] = (byte)sample;
            data[2 * i + 1] = (byte)(sample >> 8);
        }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = MixRate, Stereo = false, Data = data };
    }
}
```

- [ ] **Step 7: The death and loading screens in our skin**

Replace the whole of `game/src/DeathScreen.cs` with:
```csharp
using System;
using System.Collections.Generic;
using Godot;
using OniNextgen.Game.Localization;
using OniNextgen.Game.Menus;

namespace OniNextgen.Game;

/// <summary>
/// The death screen (spec §7.17; the ruling "Checkpoints and level flow"): shown when the level is lost (after the
/// scripts' own fade), it offers "Retry from last save point" and "Restart level"; Enter retries, R restarts.
/// Milestone 6: drawn from our own skin (<see cref="UiSkin"/>, PT Sans) with our own text (<see cref="Strings"/>),
/// centred in the 1280 × 720 safe area at any window size; the arrow keys or the D-pad move the focus, Enter, Space or
/// the pad's A choose it, the mouse focuses and clicks.
/// </summary>
public sealed partial class DeathScreen : Control
{
    private const float PanelWidth = 600, ButtonWidth = 480, ButtonHeight = 46, ButtonGap = 14, TitleHeight = 96;

    private readonly List<(string Key, Action Choose)> _choices = new();
    private readonly List<Rect2> _buttons = new();
    private int _focus;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        Strings.Changed += QueueRedraw;
        Resized += QueueRedraw;
        Hide();
    }

    public override void _ExitTree() => Strings.Changed -= QueueRedraw;

    /// <summary>Shows the choices; the chosen callback runs once (the screen hides).</summary>
    public void Open(Action retry, Action restart)
    {
        _choices.Clear();
        _choices.Add(("death.retry", retry));
        _choices.Add(("death.restart", restart));
        _focus = 0;
        Show();
        QueueRedraw();
    }

    public override void _Draw()
    {
        float scale = UiSkin.ScaleFor(Size);
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0, 0.62f));
        float height = TitleHeight + _choices.Count * (ButtonHeight + ButtonGap) + 30;
        var panel = new Rect2((Size - new Vector2(PanelWidth, height) * scale) / 2, new Vector2(PanelWidth, height) * scale);
        UiSkin.DrawPanel(this, panel, scale);
        UiSkin.DrawText(this, new Vector2(panel.Position.X + panel.Size.X / 2, panel.Position.Y + 30 * scale), Strings.Get("death.title"),
            UiSkin.FontSize(32, scale), UiSkin.Text, HorizontalAlignment.Center, bold: true);
        _buttons.Clear();
        for (int i = 0; i < _choices.Count; i++)
        {
            var at = panel.Position + new Vector2((PanelWidth - ButtonWidth) / 2, TitleHeight + i * (ButtonHeight + ButtonGap)) * scale;
            var rect = new Rect2(at, new Vector2(ButtonWidth, ButtonHeight) * scale);
            _buttons.Add(rect);
            UiSkin.DrawButton(this, rect, Strings.Get(_choices[i].Key), i == _focus ? UiSkin.ButtonLook.Focused : UiSkin.ButtonLook.Normal, scale);
        }
    }

    public override void _Input(InputEvent e)
    {
        if (!Visible || _choices.Count == 0) return;
        if (e.IsActionPressed("ui_up", allowEcho: true)) Move(-1);
        else if (e.IsActionPressed("ui_down", allowEcho: true)) Move(1);
        else if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.R }) Choose(1);
        else if (e.IsActionPressed("ui_accept")) Choose(_focus);
        else return;
        GetViewport().SetInputAsHandled();
    }

    public override void _GuiInput(InputEvent e)
    {
        int over = e is InputEventMouse mouse ? _buttons.FindIndex(r => r.HasPoint(mouse.Position)) : -1;
        if (over < 0) return;
        if (e is InputEventMouseMotion && over != _focus)
        {
            _focus = over;
            UiSounds.Focus();
            QueueRedraw();
        }
        else if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            Choose(over);
        }
    }

    private void Move(int step)
    {
        _focus = (_focus + step + _choices.Count) % _choices.Count;
        UiSounds.Focus();
        QueueRedraw();
    }

    private void Choose(int index)
    {
        if (!Visible || index >= _choices.Count) return;
        var action = _choices[index].Choose;
        Hide();
        _choices.Clear();
        UiSounds.Accept();
        action();
    }
}
```

Replace the whole of `game/src/LoadingScreen.cs` with (it is a `Control` now, not a `CenterContainer`; `Main` uses only
`Begin`, `Report`, `End` and `Visible`):
```csharp
using Godot;
using OniNextgen.Game.Menus;

namespace OniNextgen.Game;

/// <summary>
/// The loading screen: the window filled dark, a panel with the line given to <see cref="Begin"/> (our own text, e.g.
/// <c>loading.level</c>) and a progress bar, drawn from our own skin (milestone 6) and centred in the 1280 × 720 safe
/// area. <see cref="Report"/> is safe to call from the loading thread.
/// </summary>
public partial class LoadingScreen : Control
{
    private const float PanelWidth = 640, PanelHeight = 128;

    private string _text = "";
    private volatile float _progress;
    private float _shown = -1;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Resized += QueueRedraw;
        Hide();
    }

    public void Begin(string text)
    {
        _text = text;
        _progress = 0;
        _shown = -1;
        Show();
        QueueRedraw();
    }

    /// <summary>Safe to call from the loading thread.</summary>
    public void Report(float progress) => _progress = progress;

    public void End() => Hide();

    public override void _Process(double delta)
    {
        if (!Visible || _progress == _shown) return;
        _shown = _progress;
        QueueRedraw();
    }

    public override void _Draw()
    {
        float scale = UiSkin.ScaleFor(Size);
        var top = UiSkin.Background;
        var bottom = new Color(0.03f, 0.07f, 0.15f);
        DrawPolygon(new[] { Vector2.Zero, new Vector2(Size.X, 0), Size, new Vector2(0, Size.Y) }, new[] { top, top, bottom, bottom });
        var size = new Vector2(PanelWidth, PanelHeight) * scale;
        var panel = new Rect2(new Vector2((Size.X - size.X) / 2, Size.Y * 0.62f - size.Y / 2), size);
        UiSkin.DrawPanel(this, panel, scale);
        UiSkin.DrawText(this, panel.Position + new Vector2(40, 26) * scale, _text, UiSkin.FontSize(24, scale), UiSkin.Text, bold: true);
        var bar = new Rect2(panel.Position + new Vector2(40, 74) * scale, new Vector2(PanelWidth - 80, 18) * scale);
        UiSkin.DrawBar(this, bar, Mathf.Max(0, _shown), scale);
    }
}
```

- [ ] **Step 8: Main loads the strings and the sounds**

In `game/src/Main.cs`, replace:
```csharp
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
```
with:
```csharp
using OniNextgen.Formats.Templates;
using OniNextgen.Game.Localization;
using OniNextgen.Game.Menus;
using OniNextgen.Simulation;
```
replace:
```csharp
        RenderingServer.SetDebugGenerateWireframes(true);
```
with:
```csharp
        RenderingServer.SetDebugGenerateWireframes(true);
        // Our own text (milestone 6): --language for this run, else the [text] language setting, else the OS language.
        Strings.Load(_args.Language ?? _settings.Language);
```
replace:
```csharp
        SoundPlayer.CreateBuses(_args.Mute);
```
with:
```csharp
        SoundPlayer.CreateBuses(_args.Mute);
        UiSounds.Attach(this, _settings);
```
and replace:
```csharp
        _loading.Begin($"Loading level {number}…");
```
with:
```csharp
        _loading.Begin(Strings.Format("loading.level", number));
```

- [ ] **Step 9: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~StringTableTests|FullyQualifiedName~ViewerArgsTests"`
Expected: PASS: 60 passed (27 `StringTableTests`, 33 `ViewerArgsTests`).

- [ ] **Step 10: Build, run the whole suite and every check**

Run: `dotnet build game/OniNextgen.Game.csproj`, then `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`
Expected: the game builds with 0 errors and 0 warnings; 1414 passed and 215 skipped without the data (1629 tests); 1629 passed and none skipped with it.

Run: `WALK_HEADLESS=1 bash scripts/walk-check.sh`, `DUEL_HEADLESS=1 bash scripts/duel-check.sh`, `RANGE_HEADLESS=1 bash scripts/range-check.sh`, `SCRIPT_HEADLESS=1 bash scripts/script-check.sh`, `PLAYTHROUGH_HEADLESS=1 bash scripts/playthrough-check.sh`, `AI_HEADLESS=1 bash scripts/ai-check.sh`
Expected: each exits 0; 30 `ok` walk lines, 12 `ok` duel lines, 22 range lines, 28 script-check lines all `errors=0`, both playthrough lines `stages 16/16 level 2 opening reached at tick 38801`, ai-check level 1 `stages 6/6 finished at tick 6968` on both sets and level 2 `stages 4/4` at tick 5711 (AE) / 5709 (vanilla) — the same as on `main`: the screens changed, nothing the checks measure did.

- [ ] **Step 11: Look at the screens**

```bash
for lang in en ru; do
  ONI_DATA="$ONI_DATA_AE" godot-mono --resolution 1280x720 --path game -- --level=1 --play --exec=0:lose --no-overlay \
    --language=$lang --settle=200 --screenshot="$SHOTS/t1-death-$lang.png"
done
ONI_DATA="$ONI_DATA_VANILLA" godot-mono --resolution 2560x1080 --path game -- --level=1 --play --exec=0:lose --no-overlay \
  --language=ru --settle=200 --screenshot="$SHOTS/t1-death-ru-2560x1080.png"
```
(`lose` is the BSL command that loses the level: the death screen opens at once.) Expected, in each picture: the dimmed
level, a dark cut-corner panel with the blue tube frame and the tab on its top edge, the bold orange title "Mission
failed" / «Задание провалено» in PT Sans, two blue buttons with orange labels, the first lit (lighter fill and frame,
the orange arrow at its left, three slashes at its top-right cut). Text and lines are sharp at 2560×1080 (no blurred
scaling), the panel centred. The run prints `strings: 4 keys, language En` (or `Ru`). The loading screen (a dark
gradient, a panel with «Загрузка уровня 1…» and an orange bar) shows for about a second at every level start of an
interactive run (`ONI_DATA="$ONI_DATA_VANILLA" godot-mono --path game -- --level=1 --language=ru`; look, then quit).
`git status` shows no `.import` file and the user's `settings.cfg` is untouched (`--language` is not saved).

- [ ] **Step 12: Commit**

```bash
git add game/text/strings.tsv game/fonts/PTSans-Regular.ttf game/fonts/PTSans-Bold.ttf game/fonts/OFL.txt \
  game/src/Localization/StringTable.cs game/src/Localization/Strings.cs game/src/Menus/UiSkin.cs game/src/Menus/UiSounds.cs \
  game/src/Settings.cs game/src/DeathScreen.cs game/src/LoadingScreen.cs game/src/Main.cs game/src/ViewerArgs.cs \
  tests/OniNextgen.Formats.Tests/OniNextgen.Formats.Tests.csproj tests/OniNextgen.Formats.Tests/Localization/StringTableTests.cs \
  tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs
git commit -m "Our own text, font and skin: string tables, PT Sans, UiSkin, menu sounds; death and loading screens" \
  -m "PT Sans from google/fonts ofl/ptsans at 468fc9162a8de64e4aa49a289b0ddcfc94ba072b:
PTSans-Regular.ttf 9cc831490532009bae2b3ce0d39c62adfc889060beb421593bfd9d2396d0f10a
PTSans-Bold.ttf 3128bd5ecf01816e59a23d54c57a7a6b14615b07db53ff277c77376010265b05
OFL.txt 2758cf7a872827f39661cf8cc24188113c030447aefb5ca7145993650076ca8c" \
  -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---
### Task 2: The menu framework: navigation model, layout, canvas and widgets

The pure navigation model and layout fit (spec §4 "menu navigation model"), and the Godot layer that draws and feeds
them: `MenuCanvas`, `MenuBackground`, `MenuInput`, `MenuScreen` and the widgets. No player screen is reachable yet: a
developer screen with every widget, `WidgetTestScreen`, opens with `--menu=test` (and `--menu=test-confirm` with its
dialog open, for the screenshot; Task 3 replaces that name by `confirm-delete`). The widget test screen stays as a
developer screen (`--menu=test`) for later layout checks.

Measured and ruled while building this task (recorded in the Rulings):
- **Crisp drawing.** Screens are not scaled as Godot nodes (that would scale rasterised text): each widget is placed in
  window pixels from its virtual rectangle (`MenuScreen.ToWindow`) and draws through `UiSkin` at the canvas's scale.
- **Gamepad navigation is in from the start** (`MenuInput`: D-pad, left stick with its own push threshold, A, B, LB/RB),
  so Task 9 only adds pad loss and capture.
- `MenuNavigator.DeviceLost` moves to Task 9 (with its test); this task has `BeginCapture(itemId, pad)`,
  `CapturingPad`, `CaptureItem`, `EndCapture`.
- A widget owns its item(s): `MenuScreen.Activated`/`Adjusted` go to the owning widget unless a screen overrides them;
  a `MenuList` owns one item per row (`prefix + index`). `Confirm.Ask` focuses "No".
- Screens stack: a screen hides the ones below it unless it is an `Overlay` (dialogs); the animated background shows
  behind the lowest visible screen when its `ShowsBackground` is true (the pause menu of Task 3 dims the game instead).
  The canvas is hidden and its process mode disabled while closed.

**Files:**
- Create: `game/src/Menus/Model/MenuNavigator.cs`, `game/src/Menus/Model/MenuLayout.cs`, `game/src/Menus/MenuCanvas.cs`, `game/src/Menus/MenuBackground.cs`, `game/src/Menus/MenuInput.cs`, `game/src/Menus/MenuScreen.cs`, `game/src/Menus/Widgets.cs`, `game/src/Menus/WidgetTestScreen.cs`
- Modify: `tests/OniNextgen.Formats.Tests/OniNextgen.Formats.Tests.csproj` (link `game/src/Menus/Model/**`), `game/src/Main.cs` (the canvas, `--menu=test`), `game/src/ViewerArgs.cs` (`Menu`), `game/text/strings.tsv`
- Test (create): `tests/OniNextgen.Formats.Tests/Menus/MenuNavigatorTests.cs`, `tests/OniNextgen.Formats.Tests/Menus/MenuLayoutTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs`

**Interfaces:**
- Consumes: Task 1 `UiSkin` (`DrawPanel`, `DrawButton`, `DrawText`, `DrawTextIn`, `DrawBar`, `DrawMarker`, `CutRect`, `FontSize`, colours), `UiSounds`, `Strings` (`Get`, `Format`, `Changed`); Godot `CanvasLayer`, `Control`, `InputMap`, `Viewport.SizeChanged`.
- Produces (namespace `OniNextgen.Game.Menus`):
  - Pure: `enum MenuCommand { Up, Down, Left, Right, Accept, Back, NextTab, PreviousTab }`; `sealed record MenuItem(string Id, int Row, int Column = 0, bool Enabled = true, bool Adjustable = false)`; `sealed class MenuPage` with `MenuPage(string id, IReadOnlyList<MenuItem> items, bool wrap = true, IReadOnlyList<string>? tabs = null, bool backCloses = true)`, `string Id`, `IReadOnlyList<MenuItem> Items`, `string? Focus`, `int Tab`, `IReadOnlyList<string> Tabs`, `bool Wrap`, `bool BackCloses`, `MenuItem? Find(string itemId)`; `enum NavResult { None, Moved, Activated, Adjusted, Popped, Closed, TabChanged }`; `readonly record struct NavOutcome(NavResult Result, string? ItemId, int Delta = 0)`; `sealed class MenuNavigator` with `void Push(MenuPage page, string? focus = null)`, `void Replace(MenuPage page, string? focus = null)`, `bool Pop()`, `MenuPage? Top`, `int Depth`, `NavOutcome Handle(MenuCommand command)`, `void Hover(string itemId)`, `void SetEnabled(string itemId, bool enabled)`, `void SetItems(IReadOnlyList<MenuItem> items)` (keeps focus by id), `bool Capturing`, `string? CaptureItem`, `bool CapturingPad`, `void BeginCapture(string itemId, bool pad = false)`, `void EndCapture()`. (`DeviceLost(bool pad)` comes with Task 9.)
  - Pure: `static class MenuLayout` with `const float Width = 1280, Height = 720, MinScale = 0.5f`, `static (float Scale, System.Numerics.Vector2 Offset) Fit(System.Numerics.Vector2 window)`, `static System.Numerics.Vector2 ToVirtual(System.Numerics.Vector2 windowPoint, System.Numerics.Vector2 window)`, `static System.Numerics.Vector2 ToWindow(System.Numerics.Vector2 virtualPoint, System.Numerics.Vector2 window)`.
  - Godot: `sealed partial class MenuCanvas : CanvasLayer` (layer 50) with `MenuNavigator Navigator`, `bool Open`, `MenuScreen? Top`, `event Action? Closed`, `void Show(MenuScreen screen)` (alone), `void Push(MenuScreen screen)`, `void Pop()`, `void CloseAll()`, `void Command(MenuCommand command)` (as if the input arrived; Task 11's runner uses it), `void Hover(MenuScreen screen, string itemId)`, `void Click(MenuScreen screen, string itemId)`.
  - `abstract partial class MenuScreen : Control` with `MenuCanvas? Canvas`, `float UiScale`, `Vector2 Offset`, `virtual bool Overlay` (false), `virtual bool ShowsBackground` (true), `virtual string? InitialFocus` (null), `IReadOnlyList<MenuWidget> Widgets`, `abstract MenuPage BuildPage()`, `virtual void Activated(string itemId)`, `virtual void Adjusted(string itemId, int delta)`, `virtual void TabChanged(int tab)`, `virtual void Refresh()` (strings changed), `virtual void Dismissed()` (closed by Back), `protected T Add<T>(T widget, Rect2 virtualRect)`, `protected MenuPage Page(string id, bool wrap = true, IReadOnlyList<string>? tabs = null, bool backCloses = true)`, `protected void ItemsChanged()`, `Rect2 ToWindow(Rect2 virtualRect)`, `bool IsFocused(string itemId)`, `MenuWidget? WidgetOf(string itemId)`, `void SetItemEnabled(string itemId, bool enabled)`, `void HoverItem(string itemId)`, `void ClickItem(string itemId)`, `void Redraw()`.
  - Widgets (each a `Control` drawn by `UiSkin`): `abstract partial class MenuWidget` (`string ItemId`, `int Row`, `int Column`, `bool Enabled`, `MenuScreen Screen`, `Rect2 Virtual`, `virtual bool Adjustable`, `virtual IEnumerable<MenuItem> Items`, `virtual bool Owns(string itemId)`, `virtual void SetEnabled(string itemId, bool enabled)`, `virtual void Activate(string itemId)`, `virtual void Adjust(string itemId, int delta)`); `MenuButton(string itemId, string labelKey, int row, int column = 0)` with `string LabelKey`, `string? Text`, `event Action? Pressed`; `Slider(string itemId, string labelKey, int row, float min, float max, float step, float value, Func<float, string>? format = null)` with `float Value`, `void Set(float value)`, `event Action<float>? Changed`; `Toggle(string itemId, string labelKey, int row, bool value)` with `bool Value`, `void Set(bool value)`, `event Action<bool>? Changed`; `Choice(string itemId, string labelKey, int row, IReadOnlyList<string> options, int index, bool optionsAreKeys = true)` with `int Index`, `event Action<int>? Changed`; `KeyBindRow(string itemId, string labelKey, int row, IReadOnlyList<string> inputs)` (text only until Task 9); `MenuList(string prefix, int row, int visibleRows)` with `Rows` (`IReadOnlyList<(string Text, string? Detail, bool Enabled)>`), `int IndexOf(string itemId)`, `string IdOf(int index)`, `void EnsureVisible(string? itemId)`, `event Action<int>? Chosen`; `sealed partial class Confirm : MenuScreen` with `static Confirm Ask(string titleKey, string bodyKey, Action yes, Action? no = null, params object[] bodyArgs)`.
  - `static class MenuInput` with action names `menu_up`, `menu_down`, `menu_left`, `menu_right`, `menu_accept`, `menu_back`, `menu_tab_previous`, `menu_tab_next` (constants `Up`, `Down`, `Left`, `Right`, `Accept`, `Back`, `TabPrevious`, `TabNext`), `const float StickThreshold = 0.5f`, `static void Register()`, `static MenuCommand? Read(InputEvent e)`.
  - `sealed partial class WidgetTestScreen : MenuScreen` (`--menu=test`).
  - `string? ViewerArgs.Menu` (`--menu=SCREEN`; a batch run only with `--screenshot` or another batch flag).
  - Strings: `menu.on`, `menu.off`, `confirm.yes`, `confirm.no`, `menu.test.*`.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Menus/MenuNavigatorTests.cs` (the helper is `MainPage`, not `Main`: a static
`Main` method in a test class is taken for an entry point, error CS0028):
```csharp
using OniNextgen.Game.Menus;

namespace OniNextgen.Formats.Tests.Menus;

/// <summary>The menu navigation model (milestone 6, spec §4): focus order, grids, adjusting, the back stack, tabs, capture.</summary>
public class MenuNavigatorTests
{
    private static MenuPage Column(string id, bool wrap = true, bool backCloses = true, params MenuItem[] items) =>
        new(id, items, wrap, backCloses: backCloses);

    private static MenuPage MainPage(bool continueEnabled = true) => Column("main", backCloses: false,
        items: new[] { new MenuItem("continue", 0, Enabled: continueEnabled), new MenuItem("new", 1), new MenuItem("load", 2, Enabled: false),
            new MenuItem("quit", 3) });

    [Fact]
    public void Down_moves_to_the_next_enabled_item_and_wraps()
    {
        var nav = new MenuNavigator();
        nav.Push(MainPage());
        Assert.Equal("continue", nav.Top!.Focus);
        Assert.Equal(new NavOutcome(NavResult.Moved, "new"), nav.Handle(MenuCommand.Down));
        nav.Handle(MenuCommand.Down);
        Assert.Equal("quit", nav.Top.Focus);
        Assert.Equal(new NavOutcome(NavResult.Moved, "continue"), nav.Handle(MenuCommand.Down));
        Assert.Equal(new NavOutcome(NavResult.Moved, "quit"), nav.Handle(MenuCommand.Up));
    }

    [Fact]
    public void Disabled_items_are_skipped()
    {
        var nav = new MenuNavigator();
        nav.Push(MainPage(continueEnabled: false));
        Assert.Equal("new", nav.Top!.Focus);   // the first enabled item
        nav.Handle(MenuCommand.Down);
        Assert.Equal("quit", nav.Top.Focus);   // past the disabled "load"
        nav.Handle(MenuCommand.Down);
        Assert.Equal("new", nav.Top.Focus);    // wrapping past the disabled "continue"
    }

    [Fact]
    public void No_wrap_stops_at_the_ends()
    {
        var nav = new MenuNavigator();
        nav.Push(Column("list", wrap: false, items: new[] { new MenuItem("a", 0), new MenuItem("b", 1) }));
        Assert.Equal(default, nav.Handle(MenuCommand.Up));
        nav.Handle(MenuCommand.Down);
        Assert.Equal(default, nav.Handle(MenuCommand.Down));
        Assert.Equal("b", nav.Top!.Focus);
    }

    [Fact]
    public void Grid_moves_by_row_and_keeps_the_column()
    {
        // A controls grid: label-less rows of three cells (primary, secondary, pad); row 1 has no secondary.
        var items = new List<MenuItem>();
        for (int row = 0; row < 3; row++)
            for (int column = 0; column < 3; column++)
                items.Add(new MenuItem($"r{row}c{column}", row, column, Enabled: !(row == 1 && column == 1)));
        items.Add(new MenuItem("reset", 3));
        var nav = new MenuNavigator();
        nav.Push(new MenuPage("controls", items, wrap: false));
        Assert.Equal("r0c0", nav.Top!.Focus);
        Assert.Equal(new NavOutcome(NavResult.Moved, "r0c1"), nav.Handle(MenuCommand.Right));
        nav.Handle(MenuCommand.Right);
        Assert.Equal(default, nav.Handle(MenuCommand.Right));   // no wrap along a row
        Assert.Equal("r0c2", nav.Top.Focus);
        nav.Handle(MenuCommand.Down);
        Assert.Equal("r1c2", nav.Top.Focus);
        nav.Handle(MenuCommand.Left);
        Assert.Equal("r1c0", nav.Top.Focus);   // past the disabled middle cell
        nav.Handle(MenuCommand.Down);
        Assert.Equal("r2c0", nav.Top.Focus);
        nav.Handle(MenuCommand.Right);
        nav.Handle(MenuCommand.Up);
        Assert.Equal("r1c0", nav.Top.Focus);   // column 1 is disabled there: the nearest column, the lower one first
        nav.Handle(MenuCommand.Down);
        nav.Handle(MenuCommand.Down);
        Assert.Equal("reset", nav.Top.Focus);
    }

    [Fact]
    public void Left_right_adjust_an_adjustable_item()
    {
        var nav = new MenuNavigator();
        nav.Push(Column("audio", items: new[] { new MenuItem("master", 0, Adjustable: true), new MenuItem("back", 1) }));
        Assert.Equal(new NavOutcome(NavResult.Adjusted, "master", -1), nav.Handle(MenuCommand.Left));
        Assert.Equal(new NavOutcome(NavResult.Adjusted, "master", 1), nav.Handle(MenuCommand.Right));
        Assert.Equal("master", nav.Top!.Focus);
        nav.Handle(MenuCommand.Down);
        Assert.Equal(default, nav.Handle(MenuCommand.Right));
    }

    [Fact]
    public void Accept_activates_the_focused_item_and_never_a_disabled_one()
    {
        var nav = new MenuNavigator();
        nav.Push(MainPage());
        Assert.Equal(new NavOutcome(NavResult.Activated, "continue"), nav.Handle(MenuCommand.Accept));
        nav.Hover("load");   // disabled: hovering does not take the focus
        Assert.Equal(new NavOutcome(NavResult.Activated, "continue"), nav.Handle(MenuCommand.Accept));
        var empty = new MenuNavigator();
        empty.Push(Column("none", items: new[] { new MenuItem("a", 0, Enabled: false) }));
        Assert.Null(empty.Top!.Focus);
        Assert.Equal(default, empty.Handle(MenuCommand.Accept));
    }

    [Fact]
    public void Back_pops_to_the_previous_page_restoring_its_focus()
    {
        var nav = new MenuNavigator();
        nav.Push(MainPage());
        nav.Handle(MenuCommand.Down);
        nav.Push(Column("new-game", items: new[] { new MenuItem("slot1", 0), new MenuItem("slot2", 1) }), focus: "slot2");
        Assert.Equal(2, nav.Depth);
        Assert.Equal("slot2", nav.Top!.Focus);
        Assert.Equal(new NavOutcome(NavResult.Popped, "new-game"), nav.Handle(MenuCommand.Back));
        Assert.Equal(1, nav.Depth);
        Assert.Equal("main", nav.Top!.Id);
        Assert.Equal("new", nav.Top.Focus);
    }

    [Fact]
    public void Back_on_a_root_page_closes_only_when_allowed()
    {
        var main = new MenuNavigator();
        main.Push(MainPage());
        Assert.Equal(default, main.Handle(MenuCommand.Back));   // the main menu's root never closes
        Assert.Equal(1, main.Depth);
        var pause = new MenuNavigator();
        pause.Push(Column("pause", items: new[] { new MenuItem("resume", 0) }));
        Assert.Equal(new NavOutcome(NavResult.Closed, "pause"), pause.Handle(MenuCommand.Back));   // = resume
        Assert.Equal(0, pause.Depth);
        Assert.Null(pause.Top);
        Assert.Equal(default, pause.Handle(MenuCommand.Accept));
    }

    [Fact]
    public void Tabs_cycle_with_next_and_previous()
    {
        var nav = new MenuNavigator();
        nav.Push(new MenuPage("settings", new[] { new MenuItem("a", 0) }, tabs: new[] { "controls", "audio", "gameplay", "video" }));
        Assert.Equal(0, nav.Top!.Tab);
        Assert.Equal(new NavOutcome(NavResult.TabChanged, "audio"), nav.Handle(MenuCommand.NextTab));
        Assert.Equal(new NavOutcome(NavResult.TabChanged, "controls"), nav.Handle(MenuCommand.PreviousTab));
        Assert.Equal(new NavOutcome(NavResult.TabChanged, "video"), nav.Handle(MenuCommand.PreviousTab));
        Assert.Equal(3, nav.Top.Tab);
        var plain = new MenuNavigator();
        plain.Push(MainPage());
        Assert.Equal(default, plain.Handle(MenuCommand.NextTab));
    }

    [Fact]
    public void Hover_moves_focus_without_activating()
    {
        var nav = new MenuNavigator();
        nav.Push(MainPage());
        nav.Hover("quit");
        Assert.Equal("quit", nav.Top!.Focus);
        nav.Hover("nothing");
        Assert.Equal("quit", nav.Top.Focus);
        Assert.Equal(new NavOutcome(NavResult.Activated, "quit"), nav.Handle(MenuCommand.Accept));
    }

    [Fact]
    public void Disabling_the_focused_item_moves_focus_to_the_next_enabled()
    {
        var nav = new MenuNavigator();
        nav.Push(MainPage());
        nav.SetEnabled("continue", false);
        Assert.Equal("new", nav.Top!.Focus);
        Assert.False(nav.Top.Find("continue")!.Enabled);
        nav.Hover("quit");
        nav.SetEnabled("quit", false);
        Assert.Equal("new", nav.Top.Focus);   // wraps to the first enabled
        nav.SetEnabled("load", true);
        Assert.Equal("new", nav.Top.Focus);
        nav.Handle(MenuCommand.Down);
        Assert.Equal("load", nav.Top.Focus);
    }

    [Fact]
    public void Replacing_items_keeps_focus_by_id()
    {
        var nav = new MenuNavigator();
        nav.Push(Column("load", items: new[] { new MenuItem("level1", 0), new MenuItem("level2", 1), new MenuItem("level3", 2) }));
        nav.Hover("level2");
        nav.SetItems(new[] { new MenuItem("level0", 0), new MenuItem("level2", 1), new MenuItem("level4", 2) });
        Assert.Equal("level2", nav.Top!.Focus);
        nav.SetItems(new[] { new MenuItem("level5", 0), new MenuItem("level6", 1) });
        Assert.Equal("level5", nav.Top.Focus);
        nav.Replace(Column("other", items: new[] { new MenuItem("x", 0), new MenuItem("y", 1) }), focus: "y");
        Assert.Equal(1, nav.Depth);
        Assert.Equal("y", nav.Top!.Focus);
    }

    [Fact]
    public void While_capturing_navigation_commands_are_ignored()
    {
        var nav = new MenuNavigator();
        nav.Push(MainPage());
        nav.BeginCapture("continue", pad: true);
        Assert.True(nav.Capturing);
        Assert.True(nav.CapturingPad);
        Assert.Equal("continue", nav.CaptureItem);
        foreach (var command in Enum.GetValues<MenuCommand>()) Assert.Equal(default, nav.Handle(command));
        nav.Hover("quit");
        Assert.Equal("continue", nav.Top!.Focus);
        nav.EndCapture();
        Assert.False(nav.Capturing);
        Assert.Equal(new NavOutcome(NavResult.Moved, "new"), nav.Handle(MenuCommand.Down));
    }
}
```

Create `tests/OniNextgen.Formats.Tests/Menus/MenuLayoutTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Game.Menus;

namespace OniNextgen.Formats.Tests.Menus;

/// <summary>The 1280 × 720 safe area fitted into the four window shapes of spec §4 (and a tiny one).</summary>
public class MenuLayoutTests
{
    [Fact]
    public void Sixteen_by_nine_scales_exactly()
    {
        Assert.Equal((1.5f, Vector2.Zero), MenuLayout.Fit(new Vector2(1920, 1080)));
        Assert.Equal((1f, Vector2.Zero), MenuLayout.Fit(new Vector2(1280, 720)));
    }

    [Fact]
    public void Four_by_three_centres_vertically()
    {
        var (scale, offset) = MenuLayout.Fit(new Vector2(1024, 768));
        Assert.Equal(0.8f, scale, 5);
        Assert.Equal(0, offset.X, 3);
        Assert.Equal(96, offset.Y, 3);
    }

    [Fact]
    public void Ultrawide_centres_horizontally()
    {
        Assert.Equal((1.5f, new Vector2(320, 0)), MenuLayout.Fit(new Vector2(2560, 1080)));
    }

    [Fact]
    public void Tiny_windows_clamp_to_min_scale()
    {
        var (scale, offset) = MenuLayout.Fit(new Vector2(320, 200));
        Assert.Equal(MenuLayout.MinScale, scale);
        Assert.Equal(new Vector2((320 - 640) / 2f, (200 - 360) / 2f), offset);   // the safe area overhangs, centred
    }

    [Fact]
    public void ToVirtual_maps_a_click_after_a_resize()
    {
        var click = new Vector2(400, 300);
        var before = MenuLayout.ToVirtual(click, new Vector2(1280, 720));
        var after = MenuLayout.ToVirtual(click, new Vector2(2560, 1080));
        Assert.Equal(click, before);
        Assert.Equal(new Vector2(80f / 1.5f, 200), after);
        Assert.NotEqual(before, after);
        foreach (var window in new[] { new Vector2(1280, 720), new Vector2(1920, 1080), new Vector2(1024, 768), new Vector2(2560, 1080) })
        {
            var centre = MenuLayout.ToVirtual(window / 2, window);
            Assert.Equal(640, centre.X, 3);
            Assert.Equal(360, centre.Y, 3);
            Assert.Equal(window / 2, MenuLayout.ToWindow(new Vector2(640, 360), window));
        }
    }
}
```

In `tests/OniNextgen.Formats.Tests/OniNextgen.Formats.Tests.csproj`, replace:
```xml
    <Compile Include="..\..\game\src\Localization\StringTable.cs" Link="Localization\StringTable.cs" />
```
with:
```xml
    <Compile Include="..\..\game\src\Localization\StringTable.cs" Link="Localization\StringTable.cs" />
    <Compile Include="..\..\game\src\Menus\Model\**\*.cs" Link="Menus\%(RecursiveDir)%(Filename)%(Extension)" />
```

In `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs`, add before the class's closing brace:
```csharp

    [Fact]
    public void Menu_flag_names_a_screen_and_with_a_screenshot_is_a_batch_run()
    {
        var args = ViewerArgs.Parse(new[] { "--menu=test" });
        Assert.Equal("test", args.Menu);
        Assert.False(args.Batch);
        Assert.True(ViewerArgs.Parse(new[] { "--menu=test", "--screenshot=/tmp/menu.png" }).Batch);
        Assert.Null(ViewerArgs.Parse(new[] { "--menu=" }).Menu);
    }
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~Menus|FullyQualifiedName~ViewerArgsTests"`
Expected: FAIL: the build stops with `error CS0234: The type or namespace name 'Menus' does not exist in the namespace 'OniNextgen.Game'`.

- [ ] **Step 3: The navigation model and the layout fit**

Create `game/src/Menus/Model/MenuNavigator.cs`:
```csharp
using System;
using System.Collections.Generic;
using System.Linq;

namespace OniNextgen.Game.Menus;

/// <summary>What a menu input asks for (the fixed menu actions of <c>MenuInput</c>, the ruling "Menu navigation inputs").</summary>
public enum MenuCommand { Up, Down, Left, Right, Accept, Back, NextTab, PreviousTab }

/// <summary>
/// One focusable item of a page, placed on a grid: rows go down, columns across (a settings row is one item; a key
/// binding row has three columns). <paramref name="Adjustable"/> items take Left/Right as a value change.
/// </summary>
public sealed record MenuItem(string Id, int Row, int Column = 0, bool Enabled = true, bool Adjustable = false);

/// <summary>
/// A page of the menu stack: its items, the focused one (kept while other pages are pushed over it), its tabs.
/// <paramref name="wrap"/>: Up from the first row goes to the last and back. <paramref name="backCloses"/>: Back on this
/// page when it is the stack's root closes the menu (the pause menu: resume); the main menu's root never closes.
/// </summary>
public sealed class MenuPage
{
    public MenuPage(string id, IReadOnlyList<MenuItem> items, bool wrap = true, IReadOnlyList<string>? tabs = null, bool backCloses = true)
    {
        Id = id;
        Items = items;
        Wrap = wrap;
        Tabs = tabs ?? Array.Empty<string>();
        BackCloses = backCloses;
    }

    public string Id { get; }
    public IReadOnlyList<MenuItem> Items { get; internal set; }
    public string? Focus { get; internal set; }
    public int Tab { get; internal set; }
    public IReadOnlyList<string> Tabs { get; }
    public bool Wrap { get; }
    public bool BackCloses { get; }

    public MenuItem? Find(string itemId) => Items.FirstOrDefault(i => i.Id == itemId);
}

public enum NavResult { None, Moved, Activated, Adjusted, Popped, Closed, TabChanged }

/// <summary>
/// What a command did: the item moved to, activated or adjusted (with <paramref name="Delta"/> −1 or +1), the page popped,
/// or the tab now shown.
/// </summary>
public readonly record struct NavOutcome(NavResult Result, string? ItemId, int Delta = 0);

/// <summary>
/// The menu navigation model (milestone 6, spec §4): a stack of pages and the focus rules — Up/Down go to the nearest
/// enabled item of the previous/next row with an enabled item (keeping the column where it can, wrapping on a
/// wrapping page), Left/Right adjust an adjustable item or move along the row, Accept activates the focused item (never
/// a disabled one), Back pops to the page below with its focus as it was (or closes a root page that allows it), the tab
/// commands cycle the page's tabs. While a key capture runs (rebinding) every command is ignored: the capture reads the
/// raw input. Pure C# (no Godot types) so the tests can compile it.
/// </summary>
public sealed class MenuNavigator
{
    private readonly List<MenuPage> _stack = new();

    public MenuPage? Top => _stack.Count > 0 ? _stack[^1] : null;

    public int Depth => _stack.Count;

    /// <summary>A key capture runs on <see cref="CaptureItem"/> (<see cref="BeginCapture"/>).</summary>
    public bool Capturing { get; private set; }

    public string? CaptureItem { get; private set; }

    /// <summary>The running capture waits for a gamepad input.</summary>
    public bool CapturingPad { get; private set; }

    /// <summary>Pushes <paramref name="page"/> focused on <paramref name="focus"/> (when it is an enabled item), else on its first enabled item.</summary>
    public void Push(MenuPage page, string? focus = null)
    {
        page.Focus = FirstFocus(page, focus);
        _stack.Add(page);
    }

    /// <summary>Replaces the top page (or pushes onto an empty stack).</summary>
    public void Replace(MenuPage page, string? focus = null)
    {
        if (_stack.Count > 0) _stack.RemoveAt(_stack.Count - 1);
        Push(page, focus);
    }

    /// <summary>Removes the top page; false when the stack was empty.</summary>
    public bool Pop()
    {
        if (_stack.Count == 0) return false;
        _stack.RemoveAt(_stack.Count - 1);
        EndCapture();
        return true;
    }

    public NavOutcome Handle(MenuCommand command)
    {
        if (Top is not { } page || Capturing) return default;
        var focus = page.Focus is { } id ? page.Find(id) : null;
        switch (command)
        {
            case MenuCommand.Up or MenuCommand.Down:
                return MoveTo(page, focus is null ? First(page) : Vertical(page, focus, command == MenuCommand.Down ? 1 : -1));
            case MenuCommand.Left or MenuCommand.Right:
            {
                int step = command == MenuCommand.Right ? 1 : -1;
                if (focus is null) return default;
                if (focus.Adjustable) return new NavOutcome(NavResult.Adjusted, focus.Id, step);
                var along = page.Items.Where(i => i.Enabled && i.Row == focus.Row && Math.Sign(i.Column - focus.Column) == step)
                    .OrderBy(i => Math.Abs(i.Column - focus.Column)).FirstOrDefault();
                return MoveTo(page, along);
            }
            case MenuCommand.Accept:
                return focus is { Enabled: true } ? new NavOutcome(NavResult.Activated, focus.Id) : default;
            case MenuCommand.Back:
                if (_stack.Count > 1)
                {
                    Pop();
                    return new NavOutcome(NavResult.Popped, page.Id);
                }
                if (!page.BackCloses) return default;
                Pop();
                return new NavOutcome(NavResult.Closed, page.Id);
            case MenuCommand.NextTab or MenuCommand.PreviousTab:
            {
                if (page.Tabs.Count < 2) return default;
                int step = command == MenuCommand.NextTab ? 1 : -1;
                page.Tab = (page.Tab + step + page.Tabs.Count) % page.Tabs.Count;
                return new NavOutcome(NavResult.TabChanged, page.Tabs[page.Tab]);
            }
            default:
                return default;
        }
    }

    /// <summary>The mouse is over <paramref name="itemId"/>: it takes the focus if it is enabled (nothing is activated).</summary>
    public void Hover(string itemId)
    {
        if (Top is not { } page || Capturing || page.Find(itemId) is not { Enabled: true }) return;
        page.Focus = itemId;
    }

    /// <summary>Enables or disables an item of the top page; disabling the focused item moves the focus to the next enabled one.</summary>
    public void SetEnabled(string itemId, bool enabled)
    {
        if (Top is not { } page) return;
        var items = page.Items.ToList();
        int index = items.FindIndex(i => i.Id == itemId);
        if (index < 0 || items[index].Enabled == enabled) return;
        items[index] = items[index] with { Enabled = enabled };
        page.Items = items;
        if (enabled && page.Focus is null) page.Focus = itemId;
        if (!enabled && page.Focus == itemId) page.Focus = NextEnabled(page, itemId);
    }

    /// <summary>Replaces the top page's items (a tab or a list changed); the focus stays on its item when it is still there and enabled.</summary>
    public void SetItems(IReadOnlyList<MenuItem> items)
    {
        if (Top is not { } page) return;
        string? focus = page.Focus;
        page.Items = items;
        page.Focus = FirstFocus(page, focus);
    }

    /// <summary>Starts a key capture on <paramref name="itemId"/> (a gamepad capture when <paramref name="pad"/>).</summary>
    public void BeginCapture(string itemId, bool pad = false)
    {
        Capturing = true;
        CaptureItem = itemId;
        CapturingPad = pad;
    }

    public void EndCapture()
    {
        Capturing = false;
        CaptureItem = null;
        CapturingPad = false;
    }

    private static NavOutcome MoveTo(MenuPage page, MenuItem? item)
    {
        if (item is null || item.Id == page.Focus) return default;
        page.Focus = item.Id;
        return new NavOutcome(NavResult.Moved, item.Id);
    }

    private static IEnumerable<MenuItem> Ordered(MenuPage page) => page.Items.OrderBy(i => i.Row).ThenBy(i => i.Column);

    private static MenuItem? First(MenuPage page) => Ordered(page).FirstOrDefault(i => i.Enabled);

    private static string? FirstFocus(MenuPage page, string? wanted) =>
        wanted is not null && page.Find(wanted) is { Enabled: true } ? wanted : First(page)?.Id;

    /// <summary>The enabled item of the next (<paramref name="step"/> 1) or previous (−1) row with one, closest to the focused column.</summary>
    private static MenuItem? Vertical(MenuPage page, MenuItem focus, int step)
    {
        var rows = page.Items.Where(i => i.Enabled).Select(i => i.Row).Distinct().Order().ToList();
        if (rows.Count == 0) return null;
        int at = rows.FindIndex(r => r == focus.Row);
        int target;
        if (at < 0) target = step > 0 ? rows.FindIndex(r => r > focus.Row) : rows.FindLastIndex(r => r < focus.Row);
        else target = at + step;
        if (target < 0 || target >= rows.Count)
        {
            if (!page.Wrap) return null;
            target = step > 0 ? 0 : rows.Count - 1;
        }
        return page.Items.Where(i => i.Enabled && i.Row == rows[target])
            .OrderBy(i => Math.Abs(i.Column - focus.Column)).ThenBy(i => i.Column).First();
    }

    private static string? NextEnabled(MenuPage page, string itemId)
    {
        var ordered = Ordered(page).ToList();
        int at = ordered.FindIndex(i => i.Id == itemId);
        for (int k = 1; k <= ordered.Count; k++)
            if (ordered[(at + k) % ordered.Count] is { Enabled: true } next) return next.Id;
        return null;
    }
}
```

Create `game/src/Menus/Model/MenuLayout.cs`:
```csharp
using System;
using System.Numerics;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The menus' virtual canvas (the ruling "Layout on a virtual canvas"): every screen is laid out in a 1280 × 720 safe
/// area, scaled uniformly by min(width / 1280, height / 720) (at least <see cref="MinScale"/>) and centred in the window;
/// 4:3 windows get bands above and below, ultrawide ones at the sides (the background fills them). Pure C# (no Godot
/// types) so the tests can compile it.
/// </summary>
public static class MenuLayout
{
    public const float Width = 1280, Height = 720, MinScale = 0.5f;

    /// <summary>Window pixels per virtual pixel, and the window position of the safe area's top-left corner.</summary>
    public static (float Scale, Vector2 Offset) Fit(Vector2 window)
    {
        float scale = Math.Max(MinScale, Math.Min(window.X / Width, window.Y / Height));
        return (scale, (window - new Vector2(Width, Height) * scale) / 2);
    }

    /// <summary>The virtual point under <paramref name="windowPoint"/> in a window of size <paramref name="window"/>.</summary>
    public static Vector2 ToVirtual(Vector2 windowPoint, Vector2 window)
    {
        var (scale, offset) = Fit(window);
        return (windowPoint - offset) / scale;
    }

    /// <summary>The window point of <paramref name="virtualPoint"/> (the inverse of <see cref="ToVirtual"/>).</summary>
    public static Vector2 ToWindow(Vector2 virtualPoint, Vector2 window)
    {
        var (scale, offset) = Fit(window);
        return offset + virtualPoint * scale;
    }
}
```

In `game/src/ViewerArgs.cs`, replace:
```csharp
/// Menus (milestone 6): --language=en|ru shows our own text in that language for this run (not saved).
```
with:
```csharp
/// Menus (milestone 6): --language=en|ru shows our own text in that language for this run (not saved); --menu=SCREEN
/// opens that menu screen at start (test: every widget; test-confirm: with its dialog open), e.g. for --screenshot.
```
replace:
```csharp
    bool ShowNavGrid = false, string? Language = null)
```
with:
```csharp
    bool ShowNavGrid = false, string? Language = null, string? Menu = null)
```
replace:
```csharp
        string? range = null, weapon = null, partnerWeapon = null, playthrough = null, language = null;
```
with:
```csharp
        string? range = null, weapon = null, partnerWeapon = null, playthrough = null, language = null, menu = null;
```
replace:
```csharp
                language = arg["--language=".Length..].ToLowerInvariant();
```
with:
```csharp
                language = arg["--language=".Length..].ToLowerInvariant();
            else if (arg.StartsWith("--menu=", StringComparison.Ordinal) && arg.Length > "--menu=".Length)
                menu = arg["--menu=".Length..];
```
and replace:
```csharp
            aiDebug, navGrid, language);
```
with:
```csharp
            aiDebug, navGrid, language, menu);
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~Menus|FullyQualifiedName~ViewerArgsTests"`
Expected: PASS: 52 passed (13 `MenuNavigatorTests`, 5 `MenuLayoutTests`, 34 `ViewerArgsTests`).

- [ ] **Step 5: Menu input, the canvas, the background, screens and widgets**

Create `game/src/Menus/MenuInput.cs`:
```csharp
using System.Collections.Generic;
using Godot;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The fixed menu inputs (the ruling "Menu navigation inputs"; never in the rebinding list): the arrow keys, the D-pad
/// and the left stick move; Enter, Space and the pad's A accept; Esc and the pad's B go back; Shift+Tab / Tab and the
/// pad's shoulder buttons change tabs. The mouse is handled by the widgets themselves (hover focuses, a click accepts,
/// the wheel scrolls a list). Keys are physical, like Play's. Held arrow keys repeat (the OS key repeat); the stick
/// gives one step per push past half its travel.
/// </summary>
public static class MenuInput
{
    public const string Up = "menu_up", Down = "menu_down", Left = "menu_left", Right = "menu_right";
    public const string Accept = "menu_accept", Back = "menu_back", TabPrevious = "menu_tab_previous", TabNext = "menu_tab_next";

    /// <summary>How far the stick must move (0–1) to count as a push; it must come back under half of it to push again.</summary>
    public const float StickThreshold = 0.5f;

    private static readonly HashSet<(JoyAxis Axis, int Sign)> StickHeld = new();

    public static void Register()
    {
        Add(Up, new[] { Key.Up }, JoyButton.DpadUp);
        Add(Down, new[] { Key.Down }, JoyButton.DpadDown);
        Add(Left, new[] { Key.Left }, JoyButton.DpadLeft);
        Add(Right, new[] { Key.Right }, JoyButton.DpadRight);
        Add(Accept, new[] { Key.Enter, Key.KpEnter, Key.Space }, JoyButton.A);
        Add(Back, new[] { Key.Escape }, JoyButton.B);
        Add(TabNext, new[] { Key.Tab }, JoyButton.RightShoulder);
        Add(TabPrevious, System.Array.Empty<Key>(), JoyButton.LeftShoulder);
        if (InputMap.ActionGetEvents(TabPrevious).Count == 1)
            InputMap.ActionAddEvent(TabPrevious, new InputEventKey { PhysicalKeycode = Key.Tab, ShiftPressed = true });
    }

    /// <summary>The menu command of <paramref name="e"/>, or null (mouse events, releases, other keys).</summary>
    public static MenuCommand? Read(InputEvent e)
    {
        if (e is InputEventJoypadMotion motion) return Stick(motion);
        // Shift+Tab also matches the plain Tab action: the previous tab is asked first.
        if (e.IsActionPressed(TabPrevious)) return MenuCommand.PreviousTab;
        if (e.IsActionPressed(TabNext)) return MenuCommand.NextTab;
        if (e.IsActionPressed(Up, allowEcho: true)) return MenuCommand.Up;
        if (e.IsActionPressed(Down, allowEcho: true)) return MenuCommand.Down;
        if (e.IsActionPressed(Left, allowEcho: true)) return MenuCommand.Left;
        if (e.IsActionPressed(Right, allowEcho: true)) return MenuCommand.Right;
        if (e.IsActionPressed(Accept)) return MenuCommand.Accept;
        if (e.IsActionPressed(Back)) return MenuCommand.Back;
        return null;
    }

    /// <summary>The left stick: one command when an axis passes <see cref="StickThreshold"/>, re-armed when it falls back under half of it.</summary>
    private static MenuCommand? Stick(InputEventJoypadMotion motion)
    {
        if (motion.Axis is not (JoyAxis.LeftX or JoyAxis.LeftY)) return null;
        float value = motion.AxisValue;
        foreach (int sign in new[] { -1, 1 })
            if (sign * value < StickThreshold / 2) StickHeld.Remove((motion.Axis, sign));
        int pushed = value >= StickThreshold ? 1 : value <= -StickThreshold ? -1 : 0;
        if (pushed == 0 || !StickHeld.Add((motion.Axis, pushed))) return null;
        return (motion.Axis, pushed) switch
        {
            (JoyAxis.LeftY, -1) => MenuCommand.Up,
            (JoyAxis.LeftY, 1) => MenuCommand.Down,
            (JoyAxis.LeftX, -1) => MenuCommand.Left,
            _ => MenuCommand.Right,
        };
    }

    private static void Add(string action, Key[] keys, JoyButton button)
    {
        if (InputMap.HasAction(action)) return;
        InputMap.AddAction(action);
        foreach (var key in keys) InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
        InputMap.ActionAddEvent(action, new InputEventJoypadButton { ButtonIndex = button });
        // The left stick is read by Stick (with its own push threshold); the actions carry it for completeness.
        if (action is Up or Down) InputMap.ActionAddEvent(action, new InputEventJoypadMotion { Axis = JoyAxis.LeftY, AxisValue = action == Up ? -1 : 1 });
        if (action is Left or Right) InputMap.ActionAddEvent(action, new InputEventJoypadMotion { Axis = JoyAxis.LeftX, AxisValue = action == Left ? -1 : 1 });
    }
}
```

Create `game/src/Menus/MenuScreen.cs`:
```csharp
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace OniNextgen.Game.Menus;

/// <summary>
/// One screen of the menu stack (milestone 6): a full-window control whose widgets are laid out in the 1280 × 720 safe
/// area (<see cref="Add{T}"/> with a virtual rectangle) and placed in window pixels at the canvas's scale, so the skin
/// draws them crisp. Its page (<see cref="BuildPage"/>) is what the <see cref="MenuNavigator"/> moves over; an activated
/// or adjusted item goes to the widget that owns it unless the screen overrides <see cref="Activated"/> or
/// <see cref="Adjusted"/>. <see cref="Refresh"/> runs when the language changes. The screen's own <c>_Draw</c> (panels,
/// titles) is under its widgets.
/// </summary>
public abstract partial class MenuScreen : Control
{
    private readonly List<MenuWidget> _widgets = new();

    /// <summary>The canvas showing this screen (null until it is pushed).</summary>
    public MenuCanvas? Canvas { get; internal set; }

    /// <summary>Window pixels per virtual pixel, and where the safe area starts in the window.</summary>
    public float UiScale { get; private set; } = 1;

    public Vector2 Offset { get; private set; }

    /// <summary>Drawn over the screen below it (a dialog), which stays visible; other screens hide the ones below.</summary>
    public virtual bool Overlay => false;

    /// <summary>The animated menu background shows behind this screen (false over Play: the pause menu dims the game).</summary>
    public virtual bool ShowsBackground => true;

    /// <summary>The item focused when the screen is pushed (null: the first enabled one).</summary>
    public virtual string? InitialFocus => null;

    public IReadOnlyList<MenuWidget> Widgets => _widgets;

    public abstract MenuPage BuildPage();

    public virtual void Activated(string itemId) => WidgetOf(itemId)?.Activate(itemId);

    public virtual void Adjusted(string itemId, int delta) => WidgetOf(itemId)?.Adjust(itemId, delta);

    /// <summary>The page's tab changed (<see cref="MenuCommand.NextTab"/> / <see cref="MenuCommand.PreviousTab"/>).</summary>
    public virtual void TabChanged(int tab) { }

    /// <summary>The strings changed (another language): everything redraws with the new text.</summary>
    public virtual void Refresh() => Redraw();

    /// <summary>The screen was closed by Back (not by its own choice): a dialog answers "no".</summary>
    public virtual void Dismissed() { }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
    }

    /// <summary>Adds <paramref name="widget"/> at <paramref name="virtualRect"/> (safe-area pixels).</summary>
    protected T Add<T>(T widget, Rect2 virtualRect) where T : MenuWidget
    {
        widget.Screen = this;
        widget.Virtual = virtualRect;
        _widgets.Add(widget);
        AddChild(widget);
        Place(widget);
        return widget;
    }

    /// <summary>A page of every widget's items, in the order the widgets were added.</summary>
    protected MenuPage Page(string id, bool wrap = true, IReadOnlyList<string>? tabs = null, bool backCloses = true) =>
        new(id, _widgets.Where(w => w.Visible).SelectMany(w => w.Items).ToList(), wrap, tabs, backCloses);

    /// <summary><paramref name="virtualRect"/> in window pixels.</summary>
    public Rect2 ToWindow(Rect2 virtualRect) => new(Offset + virtualRect.Position * UiScale, virtualRect.Size * UiScale);

    /// <summary><paramref name="itemId"/> has the focus on the top page and this screen is on top.</summary>
    public bool IsFocused(string itemId) => Canvas?.Top == this && Canvas.Navigator.Top?.Focus == itemId;

    public MenuWidget? WidgetOf(string itemId) => _widgets.FirstOrDefault(w => w.Owns(itemId));

    /// <summary>Enables or disables an item (and its widget's look); the navigator follows when this screen is on top.</summary>
    public void SetItemEnabled(string itemId, bool enabled)
    {
        if (WidgetOf(itemId) is { } widget) widget.SetEnabled(itemId, enabled);
        if (Canvas?.Top == this) Canvas.Navigator.SetEnabled(itemId, enabled);
        Redraw();
    }

    /// <summary>The widgets changed (shown, hidden, a list's rows): the navigator gets the new items, keeping the focus.</summary>
    protected void ItemsChanged()
    {
        if (Canvas?.Top == this) Canvas.Navigator.SetItems(BuildPage().Items);
        Redraw();
    }

    /// <summary>The mouse is over <paramref name="itemId"/> (from a widget).</summary>
    public void HoverItem(string itemId) => Canvas?.Hover(this, itemId);

    /// <summary>A click on <paramref name="itemId"/> (from a widget): it takes the focus and is activated.</summary>
    public void ClickItem(string itemId) => Canvas?.Click(this, itemId);

    internal void Layout(float scale, Vector2 offset)
    {
        UiScale = scale;
        Offset = offset;
        foreach (var widget in _widgets) Place(widget);
        Redraw();
    }

    public void Redraw()
    {
        QueueRedraw();
        foreach (var widget in _widgets) widget.QueueRedraw();
    }

    private void Place(MenuWidget widget)
    {
        var rect = ToWindow(widget.Virtual);
        widget.Position = rect.Position;
        widget.Size = rect.Size;
    }
}
```

Create `game/src/Menus/Widgets.cs`:
```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// A widget of a <see cref="MenuScreen"/>: a control placed from its virtual rectangle and drawn by <see cref="UiSkin"/>
/// at the screen's scale. It owns one menu item (a list owns one per row); the mouse over it focuses its item and a
/// left click activates it (through the canvas, as a key would). Labels are string-table keys (<see cref="Strings"/>).
/// </summary>
public abstract partial class MenuWidget : Control
{
    protected MenuWidget(string itemId, int row, int column = 0)
    {
        ItemId = itemId;
        Row = row;
        Column = column;
        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.None;
    }

    public string ItemId { get; }
    public int Row { get; }
    public int Column { get; }
    public bool Enabled { get; private set; } = true;
    public MenuScreen Screen { get; internal set; } = null!;
    public Rect2 Virtual { get; internal set; }

    protected float S => Screen.UiScale;

    protected bool Focused => Screen.IsFocused(ItemId);

    /// <summary>Takes Left/Right as a value change.</summary>
    public virtual bool Adjustable => false;

    public virtual IEnumerable<MenuItem> Items => new[] { new MenuItem(ItemId, Row, Column, Enabled, Adjustable) };

    public virtual bool Owns(string itemId) => itemId == ItemId;

    public virtual void SetEnabled(string itemId, bool enabled) => Enabled = enabled;

    public virtual void Activate(string itemId) { }

    public virtual void Adjust(string itemId, int delta) { }

    /// <summary>The item under <paramref name="local"/> (a list's row), or null.</summary>
    protected virtual string? ItemAt(Vector2 local) => ItemId;

    /// <summary>A left click at <paramref name="local"/>; by default it activates the item under it.</summary>
    protected virtual void Clicked(string itemId, Vector2 local) => Screen.ClickItem(itemId);

    public override void _GuiInput(InputEvent e)
    {
        if (e is not InputEventMouse mouse || ItemAt(mouse.Position) is not { } item) return;
        if (e is InputEventMouseMotion) Screen.HoverItem(item);
        else if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } && Screen.WidgetOf(item) is { } owner && owner.Enabled)
            Clicked(item, mouse.Position);
    }

    /// <summary>
    /// The background of a setting row: a faint band, lit with a frame and the focus marker when focused, and the label
    /// at the left; returns the label's colour for the value drawn by the caller.
    /// </summary>
    protected Color DrawRow(string label)
    {
        var rect = new Rect2(Vector2.Zero, Size);
        bool focused = Focused;
        var cut = UiSkin.Cut * 0.5f * S;
        DrawColoredPolygon(UiSkin.CutRect(rect, 0, 0, cut, cut), focused ? UiSkin.ButtonFocused with { A = 0.45f } : new Color(0.06f, 0.14f, 0.27f, 0.35f));
        if (focused)
        {
            DrawPolyline(Closed(UiSkin.CutRect(rect.Grow(-0.5f), 0, 0, cut, cut)), UiSkin.Frame, Math.Max(1, S), true);
            UiSkin.DrawMarker(this, new Vector2(-8 * S, Size.Y / 2), S, UiSkin.Text);
        }
        var color = !Enabled ? UiSkin.TextDisabled : focused ? UiSkin.TextFocused : UiSkin.Text;
        UiSkin.DrawTextIn(this, rect, label, UiSkin.FontSize(18, S), color, HorizontalAlignment.Left, bold: true, pad: 16 * S);
        return color;
    }

    /// <summary>Where a setting row draws its value: the right 46% of the row.</summary>
    protected Rect2 ValueBox => new(new Vector2(Size.X * 0.54f, 0), new Vector2(Size.X * 0.46f - 16 * S, Size.Y));

    protected static Vector2[] Closed(Vector2[] points) => points.Append(points[0]).ToArray();
}

/// <summary>A push button: its label key, <see cref="Pressed"/> on accept or click. <see cref="Text"/> overrides the label.</summary>
public sealed partial class MenuButton : MenuWidget
{
    public MenuButton(string itemId, string labelKey, int row, int column = 0) : base(itemId, row, column) => LabelKey = labelKey;

    public string LabelKey { get; set; }

    /// <summary>Literal text instead of the label key (e.g. data the player made); null = the key's text.</summary>
    public string? Text { get; set; }

    public event Action? Pressed;

    public override void Activate(string itemId) => Pressed?.Invoke();

    public override void _Draw()
    {
        var look = !Enabled ? UiSkin.ButtonLook.Disabled : Focused ? UiSkin.ButtonLook.Focused : UiSkin.ButtonLook.Normal;
        UiSkin.DrawButton(this, new Rect2(Vector2.Zero, Size), Text ?? Strings.Get(LabelKey), look, S);
    }
}

/// <summary>A setting row with a value from <see cref="Min"/> to <see cref="Max"/> in steps of <see cref="Step"/> (Left/Right, or a click on the bar).</summary>
public sealed partial class Slider : MenuWidget
{
    private readonly Func<float, string> _format;

    public Slider(string itemId, string labelKey, int row, float min, float max, float step, float value, Func<float, string>? format = null)
        : base(itemId, row)
    {
        LabelKey = labelKey;
        Min = min;
        Max = max;
        Step = step;
        Value = Math.Clamp(value, min, max);
        _format = format ?? (v => $"{MathF.Round(v * 100)}%");
    }

    public string LabelKey { get; }
    public float Min { get; }
    public float Max { get; }
    public float Step { get; }
    public float Value { get; private set; }

    public event Action<float>? Changed;

    public override bool Adjustable => true;

    public override void Adjust(string itemId, int delta) => Set(MathF.Round((Value + delta * Step) / Step) * Step);

    public void Set(float value)
    {
        value = Math.Clamp(value, Min, Max);
        if (value == Value) return;
        Value = value;
        QueueRedraw();
        Changed?.Invoke(value);
    }

    protected override void Clicked(string itemId, Vector2 local)
    {
        Screen.HoverItem(itemId);
        var bar = Bar;
        if (!bar.Grow(6 * S).HasPoint(local)) return;
        float fraction = Math.Clamp((local.X - bar.Position.X) / bar.Size.X, 0, 1);
        Set(MathF.Round((Min + fraction * (Max - Min)) / Step) * Step);
        UiSounds.Accept();
    }

    private Rect2 Bar
    {
        get
        {
            var box = ValueBox;
            float h = 14 * S;
            return new Rect2(box.Position.X, (Size.Y - h) / 2, box.Size.X - 64 * S, h);
        }
    }

    public override void _Draw()
    {
        var color = DrawRow(Strings.Get(LabelKey));
        var bar = Bar;
        UiSkin.DrawBar(this, bar, (Value - Min) / (Max - Min), S, Focused);
        UiSkin.DrawTextIn(this, new Rect2(bar.End.X, 0, ValueBox.End.X - bar.End.X, Size.Y), _format(Value), UiSkin.FontSize(16, S), color,
            HorizontalAlignment.Right);
    }
}

/// <summary>A setting row that is on or off: accept, Left/Right or a click flips it.</summary>
public sealed partial class Toggle : MenuWidget
{
    public Toggle(string itemId, string labelKey, int row, bool value) : base(itemId, row)
    {
        LabelKey = labelKey;
        Value = value;
    }

    public string LabelKey { get; }
    public bool Value { get; private set; }

    public event Action<bool>? Changed;

    public override bool Adjustable => true;

    public override void Activate(string itemId) => Set(!Value);

    public override void Adjust(string itemId, int delta) => Set(!Value);

    public void Set(bool value)
    {
        if (value == Value) return;
        Value = value;
        QueueRedraw();
        Changed?.Invoke(value);
    }

    public override void _Draw()
    {
        var color = DrawRow(Strings.Get(LabelKey));
        var box = ValueBox;
        float side = 18 * S;
        var check = new Rect2(box.Position.X, (Size.Y - side) / 2, side, side);
        DrawRect(check, new Color(0, 0, 0, 0.6f));
        DrawRect(check, Focused ? UiSkin.FrameLight : UiSkin.Frame, false, Math.Max(1, S));
        if (Value) DrawRect(check.Grow(-4 * S), color);
        UiSkin.DrawTextIn(this, new Rect2(check.End.X + 12 * S, 0, box.End.X - check.End.X, Size.Y), Strings.Get(Value ? "menu.on" : "menu.off"),
            UiSkin.FontSize(16, S), color, HorizontalAlignment.Left);
    }
}

/// <summary>A setting row choosing one of several options (string-table keys, or literal text): Left/Right step, accept and a click go forward, wrapping.</summary>
public sealed partial class Choice : MenuWidget
{
    private readonly IReadOnlyList<string> _options;
    private readonly bool _keys;

    /// <param name="optionsAreKeys">The options are string-table keys (else they are shown as they are, e.g. "1920 × 1080").</param>
    public Choice(string itemId, string labelKey, int row, IReadOnlyList<string> options, int index, bool optionsAreKeys = true) : base(itemId, row)
    {
        LabelKey = labelKey;
        _options = options;
        _keys = optionsAreKeys;
        Index = Math.Clamp(index, 0, Math.Max(0, options.Count - 1));
    }

    public string LabelKey { get; }
    public int Index { get; private set; }

    public event Action<int>? Changed;

    public override bool Adjustable => true;

    public override void Activate(string itemId) => Adjust(itemId, 1);

    public override void Adjust(string itemId, int delta)
    {
        if (_options.Count < 2) return;
        Index = (Index + delta + _options.Count) % _options.Count;
        QueueRedraw();
        Changed?.Invoke(Index);
    }

    protected override void Clicked(string itemId, Vector2 local)
    {
        Screen.HoverItem(itemId);
        if (local.X < ValueBox.Position.X) return;
        Adjust(itemId, local.X < ValueBox.Position.X + ValueBox.Size.X / 2 ? -1 : 1);
        UiSounds.Accept();
    }

    public override void _Draw()
    {
        var color = DrawRow(Strings.Get(LabelKey));
        var box = ValueBox;
        string text = _options.Count == 0 ? "" : _keys ? Strings.Get(_options[Index]) : _options[Index];
        int size = UiSkin.FontSize(16, S);
        UiSkin.DrawTextIn(this, box, text, size, color, HorizontalAlignment.Center);
        float arrow = 6 * S, y = Size.Y / 2;
        var tint = Focused ? UiSkin.FrameLight : UiSkin.Frame;
        DrawColoredPolygon(new[] { new Vector2(box.Position.X, y), new Vector2(box.Position.X + arrow, y - arrow), new Vector2(box.Position.X + arrow, y + arrow) }, tint);
        DrawColoredPolygon(new[] { new Vector2(box.End.X, y), new Vector2(box.End.X - arrow, y + arrow), new Vector2(box.End.X - arrow, y - arrow) }, tint);
    }
}

/// <summary>
/// A controls row: the action's label and its three inputs (keyboard/mouse primary and secondary, gamepad) as text.
/// Milestone 6 Task 9 makes each cell an item with key capture.
/// </summary>
public sealed partial class KeyBindRow : MenuWidget
{
    public KeyBindRow(string itemId, string labelKey, int row, IReadOnlyList<string> inputs) : base(itemId, row)
    {
        LabelKey = labelKey;
        Inputs = inputs;
    }

    public string LabelKey { get; }
    public IReadOnlyList<string> Inputs { get; set; }

    public override void _Draw()
    {
        var color = DrawRow(Strings.Get(LabelKey));
        var box = ValueBox;
        float gap = 8 * S, width = (box.Size.X - 2 * gap) / 3;
        for (int i = 0; i < 3; i++)
        {
            var cell = new Rect2(box.Position.X + i * (width + gap), 5 * S, width, Size.Y - 10 * S);
            DrawRect(cell, new Color(0, 0, 0, 0.55f));
            DrawRect(cell, UiSkin.FrameDark, false, Math.Max(1, S));
            string text = i < Inputs.Count ? Inputs[i] : "";
            UiSkin.DrawTextIn(this, cell, text.Length > 0 ? text : "—", UiSkin.FontSize(15, S), text.Length > 0 ? color : UiSkin.TextDisabled);
        }
    }
}

/// <summary>
/// A scrolling list of rows (slots, levels, save points): one item per row (<c>prefix + index</c>), <see cref="VisibleRows"/>
/// shown at a time; the focused row is kept in view and the mouse wheel scrolls.
/// </summary>
public sealed partial class MenuList : MenuWidget
{
    private IReadOnlyList<(string Text, string? Detail, bool Enabled)> _rows = Array.Empty<(string, string?, bool)>();
    private int _first;

    public MenuList(string prefix, int row, int visibleRows) : base(prefix, row) => VisibleRows = visibleRows;

    public int VisibleRows { get; }

    /// <summary>The rows' text (shown as given), detail (dimmer, at the right) and whether each can be chosen.</summary>
    public IReadOnlyList<(string Text, string? Detail, bool Enabled)> Rows
    {
        get => _rows;
        set
        {
            _rows = value;
            _first = Math.Clamp(_first, 0, Math.Max(0, value.Count - VisibleRows));
            QueueRedraw();
        }
    }

    /// <summary>The row an item id names, or −1.</summary>
    public int IndexOf(string itemId) =>
        itemId.StartsWith(ItemId, StringComparison.Ordinal) && int.TryParse(itemId[ItemId.Length..], out int i) && i < _rows.Count ? i : -1;

    public string IdOf(int index) => ItemId + index;

    public event Action<int>? Chosen;

    public override IEnumerable<MenuItem> Items => _rows.Select((r, i) => new MenuItem(IdOf(i), Row + i, 0, r.Enabled));

    public override bool Owns(string itemId) => IndexOf(itemId) >= 0;

    public override void SetEnabled(string itemId, bool enabled)
    {
        int i = IndexOf(itemId);
        if (i < 0) return;
        var rows = _rows.ToList();
        rows[i] = rows[i] with { Enabled = enabled };
        _rows = rows;
    }

    public override void Activate(string itemId)
    {
        int i = IndexOf(itemId);
        if (i >= 0 && _rows[i].Enabled) Chosen?.Invoke(i);
    }

    /// <summary>Scrolls so that <paramref name="itemId"/> (a row of this list) is shown.</summary>
    public void EnsureVisible(string? itemId)
    {
        int i = itemId is null ? -1 : IndexOf(itemId);
        if (i < 0) return;
        if (i < _first) _first = i;
        else if (i >= _first + VisibleRows) _first = i - VisibleRows + 1;
        QueueRedraw();
    }

    private float RowHeight => Size.Y / VisibleRows;

    protected override string? ItemAt(Vector2 local)
    {
        int i = _first + (int)(local.Y / RowHeight);
        return i >= 0 && i < _rows.Count && local.Y >= 0 ? IdOf(i) : null;
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel)
        {
            int step = wheel.ButtonIndex == MouseButton.WheelUp ? -1 : 1;
            _first = Math.Clamp(_first + step, 0, Math.Max(0, _rows.Count - VisibleRows));
            QueueRedraw();
            AcceptEvent();
            return;
        }
        base._GuiInput(e);
    }

    public override void _Draw()
    {
        float h = RowHeight, gap = 4 * S;
        for (int k = 0; k < VisibleRows && _first + k < _rows.Count; k++)
        {
            int i = _first + k;
            var (text, detail, enabled) = _rows[i];
            var rect = new Rect2(0, k * h + gap / 2, Size.X, h - gap);
            bool focused = Screen.IsFocused(IdOf(i));
            var look = !enabled ? UiSkin.ButtonLook.Disabled : focused ? UiSkin.ButtonLook.Focused : UiSkin.ButtonLook.Normal;
            UiSkin.DrawButton(this, rect, "", look, S);
            var color = !enabled ? UiSkin.TextDisabled : focused ? UiSkin.TextFocused : UiSkin.Text;
            UiSkin.DrawTextIn(this, rect, text, UiSkin.FontSize(18, S), color, HorizontalAlignment.Left, bold: true, pad: 18 * S);
            if (detail is not null)
                UiSkin.DrawTextIn(this, rect, detail, UiSkin.FontSize(15, S), enabled ? UiSkin.Accent : UiSkin.TextDisabled, HorizontalAlignment.Right,
                    pad: 24 * S);
        }
        // The scroll position: a thin bar at the right when not every row fits.
        if (_rows.Count > VisibleRows)
        {
            float track = Size.Y, bar = track * VisibleRows / _rows.Count, at = track * _first / _rows.Count;
            DrawRect(new Rect2(Size.X + 6 * S, at, 3 * S, bar), UiSkin.Frame);
        }
    }
}

/// <summary>
/// A yes/no dialog over the screen below it (<see cref="Ask"/>): its title and text are string-table keys; Yes closes it
/// and runs the action, No or Back close it (and run the optional one).
/// </summary>
public sealed partial class Confirm : MenuScreen
{
    private const float Width = 620, Height = 260;
    private readonly string _titleKey, _bodyKey;
    private readonly object[] _bodyArgs;
    private readonly Action _yes;
    private readonly Action? _no;

    private Confirm(string titleKey, string bodyKey, Action yes, Action? no, object[] bodyArgs)
    {
        _titleKey = titleKey;
        _bodyKey = bodyKey;
        _yes = yes;
        _no = no;
        _bodyArgs = bodyArgs;
        var origin = new Vector2((MenuLayout.Width - Width) / 2, (MenuLayout.Height - Height) / 2);
        Add(new MenuButton("yes", "confirm.yes", 0, 0), new Rect2(origin + new Vector2(70, Height - 76), new Vector2(220, 46))).Pressed += () =>
        {
            Canvas?.Pop();
            _yes();
        };
        Add(new MenuButton("no", "confirm.no", 0, 1), new Rect2(origin + new Vector2(Width - 290, Height - 76), new Vector2(220, 46))).Pressed += () =>
        {
            Canvas?.Pop();
            _no?.Invoke();
        };
    }

    /// <summary>A dialog asking <paramref name="bodyKey"/> (formatted with <paramref name="bodyArgs"/>) under the title <paramref name="titleKey"/>; push it on the canvas.</summary>
    public static Confirm Ask(string titleKey, string bodyKey, Action yes, Action? no = null, params object[] bodyArgs) =>
        new(titleKey, bodyKey, yes, no, bodyArgs);

    public override bool Overlay => true;

    public override string? InitialFocus => "no";

    public override MenuPage BuildPage() => Page("confirm");

    public override void Dismissed() => _no?.Invoke();

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0, 0.55f));
        var panel = ToWindow(new Rect2((MenuLayout.Width - Width) / 2, (MenuLayout.Height - Height) / 2, Width, Height));
        UiSkin.DrawPanel(this, panel, UiScale, focused: true);
        UiSkin.DrawText(this, panel.Position + new Vector2(Width / 2, 28) * UiScale, Strings.Get(_titleKey), UiSkin.FontSize(26, UiScale), UiSkin.Text,
            HorizontalAlignment.Center, bold: true);
        string body = _bodyArgs.Length > 0 ? Strings.Format(_bodyKey, _bodyArgs) : Strings.Get(_bodyKey);
        var lines = body.Split('\n');
        for (int i = 0; i < lines.Length; i++)
            UiSkin.DrawText(this, panel.Position + new Vector2(Width / 2, 84 + 26 * i) * UiScale, lines[i], UiSkin.FontSize(18, UiScale), UiSkin.Accent,
                HorizontalAlignment.Center);
    }
}
```

Create `game/src/Menus/MenuBackground.cs`:
```csharp
using System;
using Godot;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The menus' background (the ruling "Menu look and background"; ours, drawn by code, no level render): a dark blue
/// vertical gradient over the whole window, a faint grid drifting slowly up and to the left, fine scanlines, and a soft
/// bright band sweeping down every <see cref="SweepSeconds"/>. Redrawn every frame only while visible.
/// </summary>
public sealed partial class MenuBackground : Control
{
    public const float GridSpacing = 64, DriftPerSecond = 6, SweepSeconds = 9;

    private static readonly Color Top = new("01040b"), Bottom = new("0a1a36"), Grid = new Color("6699ee") with { A = 0.06f };

    private double _time;

    /// <summary>The canvas's scale (window pixels per virtual pixel): the grid and the band scale with the menus.</summary>
    public float UiScale { get; set; } = 1;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        _time += delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var size = Size;
        DrawPolygon(new[] { Vector2.Zero, new Vector2(size.X, 0), size, new Vector2(0, size.Y) }, new[] { Top, Top, Bottom, Bottom });

        float spacing = GridSpacing * UiScale, drift = (float)(_time * DriftPerSecond * UiScale % spacing);
        int columns = (int)(size.X / spacing) + 2, rows = (int)(size.Y / spacing) + 2;
        var grid = new Vector2[2 * (columns + rows)];
        int n = 0;
        for (int i = 0; i < columns; i++)
        {
            float x = MathF.Round(i * spacing - drift);
            grid[n++] = new Vector2(x, 0);
            grid[n++] = new Vector2(x, size.Y);
        }
        for (int j = 0; j < rows; j++)
        {
            float y = MathF.Round(j * spacing - drift);
            grid[n++] = new Vector2(0, y);
            grid[n++] = new Vector2(size.X, y);
        }
        DrawMultiline(grid, Grid, 1);

        // Scanlines: a dark line every third pixel row.
        int lines = (int)(size.Y / 3) + 1;
        var scan = new Vector2[2 * lines];
        for (int k = 0; k < lines; k++)
        {
            scan[2 * k] = new Vector2(0, k * 3 + 0.5f);
            scan[2 * k + 1] = new Vector2(size.X, k * 3 + 0.5f);
        }
        DrawMultiline(scan, new Color(0, 0, 0, 0.18f), 1);

        // The sweep: a soft band (transparent, faint blue, transparent) moving down the window.
        float band = 140 * UiScale, at = (float)(_time % SweepSeconds / SweepSeconds) * (size.Y + 2 * band) - band;
        var clear = new Color(0.4f, 0.6f, 0.93f, 0);
        var lit = clear with { A = 0.045f };
        DrawPolygon(new[] { new Vector2(0, at), new Vector2(size.X, at), new Vector2(size.X, at + band / 2), new Vector2(0, at + band / 2) },
            new[] { clear, clear, lit, lit });
        DrawPolygon(new[] { new Vector2(0, at + band / 2), new Vector2(size.X, at + band / 2), new Vector2(size.X, at + band), new Vector2(0, at + band) },
            new[] { lit, lit, clear, clear });
    }
}
```

Create `game/src/Menus/MenuCanvas.cs`:
```csharp
using System;
using System.Collections.Generic;
using Godot;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The menus' layer (milestone 6): above the HUD and Play's screens (layer 50), under the intro video. It holds the
/// stack of <see cref="MenuScreen"/>s with the <see cref="Navigator"/>'s pages beside them, the animated
/// <see cref="MenuBackground"/> (behind screens that want it), fits the 1280 × 720 safe area into the window at once
/// when it is resized, reads the fixed menu inputs (<see cref="MenuInput"/>) before anything else while it is open, and
/// plays the menu sounds. Hidden and not processing while closed, so Play pays nothing for it.
/// </summary>
public sealed partial class MenuCanvas : CanvasLayer
{
    private readonly List<MenuScreen> _screens = new();
    private MenuBackground _background = null!;
    private Control _root = null!;

    public MenuNavigator Navigator { get; } = new();

    public bool Open => _screens.Count > 0;

    public MenuScreen? Top => _screens.Count > 0 ? _screens[^1] : null;

    /// <summary>Raised when the last screen closes (Back on a root page that allows it, <see cref="Pop"/> of the last screen, or <see cref="CloseAll"/>).</summary>
    public event Action? Closed;

    public override void _Ready()
    {
        Layer = 50;
        _background = new MenuBackground { Name = "Background" };
        AddChild(_background);
        _root = new Control { Name = "Screens", MouseFilter = Control.MouseFilterEnum.Ignore };
        _root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);
        GetViewport().SizeChanged += Relayout;
        Strings.Changed += Refresh;
        SetOpen(false);
    }

    public override void _ExitTree() => Strings.Changed -= Refresh;

    /// <summary>Shows <paramref name="screen"/> alone (every other screen closes without raising <see cref="Closed"/>).</summary>
    public void Show(MenuScreen screen)
    {
        while (_screens.Count > 0) RemoveTop(navigatorToo: true);
        Push(screen);
    }

    /// <summary>Opens <paramref name="screen"/> over the current one.</summary>
    public void Push(MenuScreen screen)
    {
        screen.Canvas = this;
        _screens.Add(screen);
        _root.AddChild(screen);
        Navigator.Push(screen.BuildPage(), screen.InitialFocus);
        SetOpen(true);
        Relayout();
    }

    /// <summary>Closes the top screen (by the program, not by Back: no <see cref="MenuScreen.Dismissed"/>).</summary>
    public void Pop()
    {
        if (_screens.Count == 0) return;
        RemoveTop(navigatorToo: true);
        AfterRemove();
    }

    /// <summary>Closes every screen.</summary>
    public void CloseAll()
    {
        if (_screens.Count == 0) return;
        while (_screens.Count > 0) RemoveTop(navigatorToo: true);
        AfterRemove();
    }

    /// <summary>Runs <paramref name="command"/> as if its input arrived (the scripted menu runs use it too).</summary>
    public void Command(MenuCommand command)
    {
        if (Top is not { } screen) return;
        var outcome = Navigator.Handle(command);
        switch (outcome.Result)
        {
            case NavResult.Moved:
                UiSounds.Focus();
                FocusMoved();
                break;
            case NavResult.Activated:
                UiSounds.Accept();
                screen.Activated(outcome.ItemId!);
                break;
            case NavResult.Adjusted:
                UiSounds.Focus();
                screen.Adjusted(outcome.ItemId!, outcome.Delta);
                break;
            case NavResult.TabChanged:
                UiSounds.Focus();
                screen.TabChanged(Navigator.Top!.Tab);
                screen.Redraw();
                break;
            case NavResult.Popped or NavResult.Closed:
                UiSounds.Back();
                RemoveTop(navigatorToo: false);   // the navigator popped its page already
                screen.Dismissed();
                AfterRemove();
                break;
        }
    }

    /// <summary>The mouse is over <paramref name="itemId"/> of <paramref name="screen"/>: it takes the focus when that screen is on top.</summary>
    public void Hover(MenuScreen screen, string itemId)
    {
        if (screen != Top || Navigator.Top is not { } page) return;
        string? before = page.Focus;
        Navigator.Hover(itemId);
        if (page.Focus == before) return;
        UiSounds.Focus();
        FocusMoved();
    }

    /// <summary>A click on <paramref name="itemId"/>: focus, then accept.</summary>
    public void Click(MenuScreen screen, string itemId)
    {
        if (screen != Top) return;
        Hover(screen, itemId);
        if (Navigator.Top?.Focus == itemId) Command(MenuCommand.Accept);
    }

    public override void _Input(InputEvent e)
    {
        if (!Open || Navigator.Capturing || MenuInput.Read(e) is not { } command) return;
        GetViewport().SetInputAsHandled();
        Command(command);
    }

    private void FocusMoved()
    {
        if (Top is not { } screen) return;
        if (Navigator.Top?.Focus is { } focus && screen.WidgetOf(focus) is MenuList list) list.EnsureVisible(focus);
        screen.Redraw();
    }

    private void RemoveTop(bool navigatorToo)
    {
        var screen = _screens[^1];
        _screens.RemoveAt(_screens.Count - 1);
        if (navigatorToo) Navigator.Pop();
        screen.Canvas = null;
        _root.RemoveChild(screen);
        screen.QueueFree();
    }

    private void AfterRemove()
    {
        if (_screens.Count == 0)
        {
            SetOpen(false);
            Closed?.Invoke();
            return;
        }
        Relayout();
    }

    private void SetOpen(bool open)
    {
        Visible = open;
        ProcessMode = open ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
    }

    /// <summary>Fits the safe area into the window; shows only the top screen and the screens under its overlays.</summary>
    private void Relayout()
    {
        if (_screens.Count == 0) return;
        var window = GetViewport().GetVisibleRect().Size;
        var (scale, offset) = MenuLayout.Fit(new System.Numerics.Vector2(window.X, window.Y));
        int lowest = _screens.Count - 1;
        while (lowest > 0 && _screens[lowest].Overlay) lowest--;
        for (int i = 0; i < _screens.Count; i++)
        {
            _screens[i].Visible = i >= lowest;
            if (i >= lowest) _screens[i].Layout(scale, new Vector2(offset.X, offset.Y));
        }
        _background.Visible = _screens[lowest].ShowsBackground;
        _background.UiScale = scale;
    }

    private void Refresh()
    {
        foreach (var screen in _screens) screen.Refresh();
    }
}
```

Create `game/src/Menus/WidgetTestScreen.cs`:
```csharp
using Godot;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// Every widget on one page (<c>--menu=test</c>; <c>--menu=test-confirm</c> with its confirmation dialog open): a
/// developer screen for checking the skin, the layout at any window shape and the inputs. Not reachable from the menus.
/// </summary>
public sealed partial class WidgetTestScreen : MenuScreen
{
    private static readonly Rect2 PanelRect = new(140, 40, 1000, 640);

    public WidgetTestScreen()
    {
        float x = 240, w = 800;
        Add(new MenuButton("button", "menu.test.button", 0), new Rect2(x, 120, 380, 46));
        Add(new MenuButton("disabled", "menu.test.disabled", 0, 1), new Rect2(x + 420, 120, 380, 46)).SetEnabled("disabled", false);
        Add(new Slider("slider", "menu.test.slider", 1, 0, 1, 0.05f, 0.8f), new Rect2(x, 186, w, 40));
        Add(new Toggle("toggle", "menu.test.toggle", 2, true), new Rect2(x, 232, w, 40));
        Add(new Choice("choice", "menu.test.choice", 3, new[] { "menu.test.option_a", "menu.test.option_b", "menu.test.option_c" }, 1),
            new Rect2(x, 278, w, 40));
        Add(new KeyBindRow("keys", "menu.test.keys", 4, new[] { "Space", "", "A" }), new Rect2(x, 324, w, 40));
        var list = Add(new MenuList("row", 5, 4), new Rect2(x, 384, w, 176));
        list.Rows = new (string, string?, bool)[]
        {
            ("1", "Easy", true), ("2", "Normal", true), ("3", null, false), ("4", "Hard", true), ("5", "—", true), ("6", "…", true),
        };
        Add(new MenuButton("ask", "menu.test.ask", 20), new Rect2(x + 210, 584, 380, 46)).Pressed += () =>
            Canvas?.Push(Confirm.Ask("menu.test.confirm_title", "menu.test.confirm_body", () => GD.Print("menu test: yes"), () => GD.Print("menu test: no")));
    }

    public override MenuPage BuildPage() => Page("test");

    public override void _Draw()
    {
        var panel = ToWindow(PanelRect);
        UiSkin.DrawPanel(this, panel, UiScale);
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 22) * UiScale, Strings.Get("menu.test.title"),
            UiSkin.FontSize(30, UiScale), UiSkin.Text, HorizontalAlignment.Center, bold: true);
    }
}
```

Append to `game/text/strings.tsv` (TAB-separated, as in Task 1):
```text

# Widgets and dialogs shared by every menu.
menu.on	On	Вкл.
menu.off	Off	Выкл.
confirm.yes	Yes	Да
confirm.no	No	Нет

# The widget test screen (--menu=test, developers only).
menu.test.title	Widget test	Проверка элементов
menu.test.button	A button	Кнопка
menu.test.disabled	A disabled button	Недоступная кнопка
menu.test.slider	A slider	Ползунок
menu.test.toggle	A switch	Переключатель
menu.test.choice	A choice	Выбор
menu.test.option_a	First	Первый
menu.test.option_b	Second	Второй
menu.test.option_c	Third	Третий
menu.test.keys	Key binding	Назначение клавиш
menu.test.ask	Ask a question	Задать вопрос
menu.test.confirm_title	A question	Вопрос
menu.test.confirm_body	Do you want to go on?\nThis dialog changes nothing.	Продолжить?\nЭтот диалог ничего не меняет.
```

- [ ] **Step 6: Main hosts the canvas**

In `game/src/Main.cs`, replace:
```csharp
    private LevelPicker _picker = null!;
```
with:
```csharp
    private LevelPicker _picker = null!;
    // The menus (milestone 6): hidden until a screen opens.
    private MenuCanvas _menu = null!;
```
replace:
```csharp
        PlayInput.Register();
```
with:
```csharp
        PlayInput.Register();
        MenuInput.Register();
```
replace:
```csharp
        _picker.CharactersRequested += () => _ = EnterCharactersInteractivelyAsync();
```
with:
```csharp
        _picker.CharactersRequested += () => _ = EnterCharactersInteractivelyAsync();
        _menu = new MenuCanvas { Name = "Menus" };
        AddChild(_menu);
        _menu.Closed += OnMenuClosed;
```
replace:
```csharp
            else if (_args.Level is int number) _ = LoadLevelAsync(number, _args.Play, _args.FromSave ?? 0);
        }
```
with:
```csharp
            else if (_args.Level is int number) _ = LoadLevelAsync(number, _args.Play, _args.FromSave ?? 0);
            else if (_args.Menu is not null) OpenMenuFromArgs();
        }
```
replace:
```csharp
            _picker.ShowReading(data.Edition);
```
with:
```csharp
            _picker.ShowReading(data.Edition);
            if (_menu.Open) _picker.Hide();
```
replace:
```csharp
            _picker.SetLevels(levels, data.Edition);
```
with:
```csharp
            _picker.SetLevels(levels, data.Edition);
            if (_menu.Open) _picker.Hide();
```
replace:
```csharp
        bool playing = !_picker.Visible && !_flying;
```
with:
```csharp
        bool playing = !_picker.Visible && !_flying && !_menu.Open;
```
and insert before the line `    /// <summary>F8: the free camera takes over at the play camera's pose and the character freezes; F8 again resumes Play.</summary>`:
```csharp
    /// <summary>
    /// <c>--menu=SCREEN</c> at start: <c>test</c> shows every widget, <c>test-confirm</c> with its dialog open; a
    /// <c>--screenshot</c> is taken after <c>--settle</c> frames.
    /// </summary>
    private void OpenMenuFromArgs()
    {
        if (_args.Menu is not ("test" or "test-confirm"))
        {
            GD.PushWarning($"--menu={_args.Menu}: no such screen (test, test-confirm)");
            return;
        }
        _picker.Hide();
        var screen = new WidgetTestScreen();
        _menu.Show(screen);
        if (_args.Menu == "test-confirm") screen.Activated("ask");
        if (_args.Screenshot is not null) _screenshotCountdown = _args.SettleFrames;
    }

    /// <summary>The last menu screen closed: Play takes the input back, or the level picker shows.</summary>
    private void OnMenuClosed()
    {
        if (!_play.Active && _data is not null && !_loading.Visible) _picker.Show();
        UpdatePlayFocus();
    }

```

- [ ] **Step 7: Build, run the whole suite and every check**

Run: `dotnet build game/OniNextgen.Game.csproj`, then `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`
Expected: the game builds with 0 errors and 0 warnings; 1433 passed and 215 skipped without the data (1648 tests); 1648 passed with it.

Run: walk, duel, range, script, playthrough and ai checks headless (as in Task 1, Step 10).
Expected: each exits 0 with the same lines as after Task 1 (the canvas stays closed in every batch run).

- [ ] **Step 8: Look at the widgets at two window shapes**

```bash
for r in 1280x720 2560x1080; do for m in test test-confirm; do
  ONI_DATA="$ONI_DATA_AE" godot-mono --resolution $r --path game -- --menu=$m --language=en --screenshot="$SHOTS/t2-$m-$r.png"
done; done
```
Expected: over the dark blue gradient with its faint grid and scanlines (filling the side bands at 2560×1080), one
cut-corner panel centred in the safe area with the title "Widget test"; "A button" focused (lighter blue, the orange
arrow, the slashes), "A disabled button" dim; the slider row (bar at 80 %, "80%"), the switch (checked, "On"), the
choice ("‹ Second ›"), the key binding row (three cells: "Space", "—", "A"), the list (four rows of six, row 3 dim, the
scroll bar at the right), "Ask a question". With `test-confirm` the screen below is dimmed and the dialog "A question"
shows two lines of text and Yes / No with No focused. Everything sharp at 2560×1080, nothing outside the panel.
Interactively (`ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- --menu=test`): the arrows move the focus (Right on
the first row stays put: the disabled button is skipped; Left/Right on the slider change it by 5 %), Enter on the
switch flips it, the mouse focuses what it is over and a click activates, the wheel scrolls the list, "Ask a question"
opens the dialog, Esc closes it (a "menu test: no" line), Esc on the test screen closes it and the level picker shows.
With a pad: D-pad and left stick move, A accepts, B goes back.

- [ ] **Step 9: Commit**

```bash
git add game/src/Menus/Model/MenuNavigator.cs game/src/Menus/Model/MenuLayout.cs game/src/Menus/MenuCanvas.cs \
  game/src/Menus/MenuBackground.cs game/src/Menus/MenuInput.cs game/src/Menus/MenuScreen.cs game/src/Menus/Widgets.cs \
  game/src/Menus/WidgetTestScreen.cs game/src/Main.cs game/src/ViewerArgs.cs game/text/strings.tsv \
  tests/OniNextgen.Formats.Tests/OniNextgen.Formats.Tests.csproj tests/OniNextgen.Formats.Tests/Menus/MenuNavigatorTests.cs \
  tests/OniNextgen.Formats.Tests/Menus/MenuLayoutTests.cs tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs
git commit -m "Menu framework: navigation model, safe-area layout, canvas, background, input and widgets" \
  -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---
### Task 3: Boot flow, main menu shell and pause menu

The game starts on the main menu (ruling "Boot flow"); New Game starts level 1 (Normal, no slot yet: a memory store
until Task 6), Quit quits; Esc/Start in Play opens the pause menu (ruling "Pause, Esc and Start") with Resume,
Restart from last save point, Objectives, Controls (the help page), Settings and Quit to main menu; the death screen
gains Quit to main menu. Continue, Load, Movies, Training Room and Settings are present and disabled until their tasks.

Measured and ruled while building this task (recorded in the Rulings):
- **Continue is the first item** of the main menu and takes the focus when enabled (the modern convention; the spec's
  list put New Game first). While it is disabled, New Game has the focus.
- **Settings is shown disabled** in both menus until Task 7 (instead of an empty placeholder screen).
- **Quit to main menu asks first** ("Progress since the last save point will be lost.", Yes / No, No focused) from
  the pause menu; the death screen's Quit does not ask (nothing is lost). Quitting does not pass through the loading
  screen: unloading the level takes less than a frame, so the loading screen would only flash.
- **Esc in Play** opens the pause menu only in Play started from the menus (`PlayMode.PauseMenuEnabled`); `--dev`,
  `--level` and every batch run keep today's behaviour exactly (Esc toggles the developer picker, Start does nothing).
  `--menu=pause` / `--menu=help` with `--level=N --play` open those screens over the level (screenshots).
- **The intro once** applies to every interactive start (also `--level`); `[play] intro_seen` is written only when
  the intro file exists (vanilla), so an AE start never marks it seen.
- **Continues of a menu game** stay in memory until Task 6 (`_menuCheckpoints`); `--level` runs keep 5a's file.
- `PauseGate.PauseOnPadLost` moves to Task 9 with its test. `--menu=test-confirm` (Task 2) is replaced by
  `--menu=confirm-delete` (a confirmation over the main menu; Task 6 gives it the slot text).
- Main menu title: "ONI NEXTGEN" (the project's working name) with our own subtitle; the data set is named at the
  bottom right ("Game data: Anniversary Edition" / "original release").

**Files:**
- Create: `game/src/Menus/Model/BootFlow.cs`, `game/src/Menus/Model/PauseGate.cs`, `game/src/Menus/Model/MenuScreenIds.cs`, `game/src/Menus/MainMenu.cs`, `game/src/Menus/PauseMenu.cs`, `game/src/Menus/HelpScreen.cs`
- Modify: `game/src/Main.cs` (start screen, intro once, menu ↔ Play, pause, quit to menu, `--dev` keeps today's path), `game/src/PlayMode.cs` (`PauseMenuEnabled`, `PauseRequested`, `OffersQuit`, `DeathQuitChosen`, `State`), `game/src/DeathScreen.cs` (third choice), `game/src/ViewerArgs.cs` (`Dev`, `ShowsMenu`), `game/src/Settings.cs` (`IntroSeen`), `game/text/strings.tsv`
- Test (create): `tests/OniNextgen.Formats.Tests/Menus/BootFlowTests.cs`, `tests/OniNextgen.Formats.Tests/Menus/PauseGateTests.cs`, `tests/OniNextgen.Formats.Tests/Menus/MenuScreenIdTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs`

**Interfaces:**
- Consumes: Task 2 framework (`MenuCanvas`, `MenuScreen`, `MenuButton`, `Confirm.Ask`, `WidgetTestScreen`); `ViewerArgs`, `IntroVideo.PlayIfAvailable` / `BinkName`, `LoadingScreen`, `LevelPicker`, `PlayMode` (`Paused`, `Active`, `ScreenOpen`, `SkipInProgress`, `Level.Cutscene.CanSkip`, `Level.Outcome`, `Level.Text.ShowObjective()`, `DeathChosen`, `Stop`), `Main.LoadLevelAsync`, `Main.StopPlay`, `Main.UpdatePlayFocus`, `MemoryCheckpointStore`, `ICheckpointStore.Latest`, `LevelOrder.Numbers`.
- Produces:
  - Pure (`OniNextgen.Game.Menus`): `enum StartScreen { MainMenu, DeveloperPicker, Direct }`; `static class BootFlow` with `static StartScreen Choose(ViewerArgs args)` and `static bool PlaysIntro(ViewerArgs args, bool introSeen)`; `readonly record struct PlayState(bool Active, bool Loading, bool SkipOffered, bool SkipRunning, bool ScreenOpen, bool Dying)`; `static class PauseGate` with `static bool CanPause(PlayState state)`, `static bool EscapeSkips(PlayState state)`; `enum MenuScreenId { Main, NewGame, Slots, Load, Movies, Training, Settings, Pause, Help, Confirm, Test }`; `static class MenuScreenIds` with `static readonly string[] SettingsTabs` (`controls`, `audio`, `gameplay`, `video`), `static bool TryParse(string name, out MenuScreenId id, out int tab)` and `static string Name(MenuScreenId id, int tab = 0)`.
  - `ViewerArgs.Dev` (`--dev`), `bool ViewerArgs.ShowsMenu` (`Menu` given, or no `--dev`, `--level`, `--character`, `--print-levels` or batch flag).
  - Game: `sealed partial class MainMenu : MenuScreen` with `MainMenu(string dataKey)`, events `NewGameChosen`, `ContinueChosen`, `LoadChosen`, `MoviesChosen`, `TrainingChosen`, `SettingsChosen`, `QuitChosen` (all `Action`), `void SetAvailable(bool canContinue, string? continueSummary, bool canLoad, bool hasMovies)` (item ids `continue`, `new_game`, `load`, `movies`, `training`, `settings`, `quit`; Training and Settings are enabled by their tasks with `SetItemEnabled`); `sealed partial class PauseMenu : MenuScreen` with events `Resume`, `RestartFromSave`, `Objectives`, `Help`, `Settings`, `QuitToMenu` (item ids `resume`, `restart`, `objectives`, `help`, `settings`, `quit`); `sealed partial class HelpScreen : MenuScreen` with `HelpScreen(bool overPlay)` (today's keys until Task 9); `DeathScreen.Open(Action retry, Action restart, Action? quit = null)`; `PlayMode.PauseMenuEnabled`, `event Action? PlayMode.PauseRequested`, `PlayMode.OffersQuit`, `event Action? PlayMode.DeathQuitChosen`, `PlayState PlayMode.State` (with `Loading = false`; Main sets it); `Settings.IntroSeen` (`[play] intro_seen`).
  - Strings: `menu.main.*`, `pause.*`, `death.quit`, `help.*`, `input.*`.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Menus/BootFlowTests.cs` (the argument lines are the check scripts' own, with
their default inputs written out):
```csharp
using OniNextgen.Game;
using OniNextgen.Game.Menus;

namespace OniNextgen.Formats.Tests.Menus;

/// <summary>The start of a run (the ruling "Boot flow and developer screens"): the checks never see a menu.</summary>
public class BootFlowTests
{
    private static StartScreen Start(params string[] args) => BootFlow.Choose(ViewerArgs.Parse(args));

    [Fact]
    public void No_flags_start_on_the_main_menu()
    {
        Assert.Equal(StartScreen.MainMenu, Start());
        Assert.Equal(StartScreen.MainMenu, Start("--mute", "--no-intro", "--language=ru"));
        Assert.True(ViewerArgs.Parse(Array.Empty<string>()).ShowsMenu);
    }

    [Theory]
    [InlineData("--level=1")]
    [InlineData("--level=3", "--play")]
    [InlineData("--character=konoko_generic")]
    [InlineData("--print-levels")]
    [InlineData("--level=1", "--dev")]
    public void Level_character_and_print_levels_start_directly(params string[] args)
    {
        Assert.Equal(StartScreen.Direct, Start(args));
        Assert.False(ViewerArgs.Parse(args).ShowsMenu);
    }

    /// <summary>The argument lines of walk-, duel-, range-, script-, playthrough- and ai-check.sh (after "--").</summary>
    [Theory]
    [InlineData("--play --no-scripts --level=1 --input=wait:1s,forward:3s,forward+jump:20t,forward:40t,wait:3s --settle=300")]
    [InlineData("--play --no-scripts --level=1 --spawn=-521,0,-570,0 --input=wait:20t,forward:3s --settle=60")]
    [InlineData("--play --no-scripts --level=3 --duel=comguy_1 --input=wait:1s,forward:40t,punch:1t,wait:8t,punch:1t,wait:20t,punch:1t," +
                "wait:40t,crouch+kick:1t,wait:50t,kick:1t,wait:10t,kick:1t,wait:60t,forward+punch:1t,wait:60t --settle=300")]
    [InlineData("--no-scripts --level=19 --range=elite_med_1 --weapon=w4_psm --input=wait:10t,reload:1t,wait:150t,fire:20t,wait:10t " +
                "--settle=300 --partner-weapon=w2_sap --partners=3")]
    [InlineData("--play --level=4 --script-check=180")]
    [InlineData("--play --level=1 --script-check=10 --settle=300")]
    [InlineData("--level=1 --playthrough=/repo/scripts/playthroughs/level1.txt --settle=300")]
    [InlineData("--level=1 --from-save=0 --playthrough=/repo/scripts/ai-scenarios/level1.txt --settle=300")]
    public void Every_check_scripts_argument_line_starts_directly(string line)
    {
        var args = ViewerArgs.Parse(line.Split(' '));
        Assert.Equal(StartScreen.Direct, BootFlow.Choose(args));
        Assert.False(args.ShowsMenu);
        Assert.False(BootFlow.PlaysIntro(args, introSeen: false) && args.Batch);
    }

    [Fact]
    public void Dev_starts_on_the_developer_picker()
    {
        var args = ViewerArgs.Parse(new[] { "--dev" });
        Assert.True(args.Dev);
        Assert.Equal(StartScreen.DeveloperPicker, BootFlow.Choose(args));
        Assert.False(args.ShowsMenu);
    }

    [Fact]
    public void Menu_flag_shows_that_screen_even_in_a_batch_run()
    {
        Assert.Equal(StartScreen.MainMenu, Start("--menu=main", "--screenshot=/tmp/main.png"));
        Assert.Equal(StartScreen.MainMenu, Start("--menu=help", "--dev"));
        var overPlay = ViewerArgs.Parse(new[] { "--menu=pause", "--level=1", "--play", "--screenshot=/tmp/pause.png" });
        Assert.Equal(StartScreen.Direct, BootFlow.Choose(overPlay));   // the level starts, the pause menu opens over it
        Assert.True(overPlay.ShowsMenu);
        Assert.Equal(StartScreen.Direct, Start("--screenshot=/tmp/nothing.png"));   // a batch flag alone: as before
    }

    [Fact]
    public void Intro_plays_once_unless_batch_or_no_intro()
    {
        var plain = ViewerArgs.Parse(Array.Empty<string>());
        Assert.True(BootFlow.PlaysIntro(plain, introSeen: false));
        Assert.False(BootFlow.PlaysIntro(plain, introSeen: true));
        Assert.True(BootFlow.PlaysIntro(ViewerArgs.Parse(new[] { "--level=1", "--play" }), introSeen: false));
        Assert.False(BootFlow.PlaysIntro(ViewerArgs.Parse(new[] { "--no-intro" }), introSeen: false));
        Assert.False(BootFlow.PlaysIntro(ViewerArgs.Parse(new[] { "--menu=main", "--screenshot=/tmp/m.png" }), introSeen: false));
        Assert.False(BootFlow.PlaysIntro(ViewerArgs.Parse(new[] { "--level=1", "--script-check=5" }), introSeen: false));
    }
}
```

Create `tests/OniNextgen.Formats.Tests/Menus/PauseGateTests.cs`:
```csharp
using OniNextgen.Game.Menus;

namespace OniNextgen.Formats.Tests.Menus;

/// <summary>When Esc and the pad's Start may open the pause menu (the ruling "Pause, Esc and Start"; Review Focus 3).</summary>
public class PauseGateTests
{
    private static readonly PlayState Playing = new(Active: true, Loading: false, SkipOffered: false, SkipRunning: false, ScreenOpen: false, Dying: false);

    [Fact]
    public void Pause_opens_only_when_no_play_screen_or_skip_owns_escape()
    {
        Assert.True(PauseGate.CanPause(Playing));
        Assert.True(PauseGate.CanPause(Playing with { SkipOffered = true }));      // the pad's Start during a skippable span
        Assert.False(PauseGate.CanPause(Playing with { SkipRunning = true }));     // the skip fades or runs
        Assert.False(PauseGate.CanPause(Playing with { ScreenOpen = true }));      // a text console, splash, death screen, script console
        Assert.False(PauseGate.CanPause(Playing with { SkipOffered = true, ScreenOpen = true }));
        Assert.False(PauseGate.CanPause(Playing with { Active = false }));
    }

    [Fact]
    public void Pause_is_refused_while_loading_or_dying()
    {
        Assert.False(PauseGate.CanPause(Playing with { Loading = true }));
        Assert.False(PauseGate.CanPause(Playing with { Dying = true }));
        Assert.False(PauseGate.EscapeSkips(Playing with { Loading = true, SkipOffered = true }));
    }

    [Fact]
    public void Escape_skips_when_a_skip_is_offered_and_pauses_otherwise()
    {
        var offered = Playing with { SkipOffered = true };
        Assert.True(PauseGate.EscapeSkips(offered));
        Assert.False(PauseGate.EscapeSkips(Playing));
        Assert.True(PauseGate.CanPause(Playing));
        Assert.False(PauseGate.EscapeSkips(offered with { SkipRunning = true }));   // Esc does nothing while the skip runs
        Assert.False(PauseGate.CanPause(offered with { SkipRunning = true }));
        Assert.False(PauseGate.EscapeSkips(offered with { ScreenOpen = true }));     // the screen has Esc
    }
}
```

Create `tests/OniNextgen.Formats.Tests/Menus/MenuScreenIdTests.cs`:
```csharp
using OniNextgen.Game.Menus;

namespace OniNextgen.Formats.Tests.Menus;

/// <summary>The <c>--menu=SCREEN</c> names.</summary>
public class MenuScreenIdTests
{
    [Fact]
    public void Every_screen_name_round_trips()
    {
        foreach (var id in Enum.GetValues<MenuScreenId>())
        {
            string name = MenuScreenIds.Name(id);
            Assert.True(MenuScreenIds.TryParse(name, out var parsed, out int tab), name);
            Assert.Equal(id, parsed);
            Assert.Equal(0, tab);
        }
        Assert.Equal("confirm-delete", MenuScreenIds.Name(MenuScreenId.Confirm));
        Assert.Equal("new-game", MenuScreenIds.Name(MenuScreenId.NewGame));
    }

    [Theory]
    [InlineData("settings-controls", 0)]
    [InlineData("settings-audio", 1)]
    [InlineData("settings-gameplay", 2)]
    [InlineData("settings-video", 3)]
    public void Settings_tab_names_select_the_tab(string name, int expected)
    {
        Assert.True(MenuScreenIds.TryParse(name, out var id, out int tab));
        Assert.Equal(MenuScreenId.Settings, id);
        Assert.Equal(expected, tab);
        Assert.Equal(name, MenuScreenIds.Name(MenuScreenId.Settings, tab));
    }

    [Theory]
    [InlineData("")]
    [InlineData("settings")]
    [InlineData("settings-sound")]
    [InlineData("Main")]
    [InlineData("pause ")]
    public void Unknown_name_is_rejected(string name) => Assert.False(MenuScreenIds.TryParse(name, out _, out _));
}
```

In `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs`, add before the class's closing brace:
```csharp

    [Fact]
    public void Dev_and_menu_flags_parse()
    {
        var args = ViewerArgs.Parse(new[] { "--dev", "--menu=settings-audio" });
        Assert.True(args.Dev);
        Assert.Equal("settings-audio", args.Menu);
        Assert.False(ViewerArgs.Parse(Array.Empty<string>()).Dev);
        Assert.False(args.Batch);
    }

    [Fact]
    public void Menu_with_screenshot_is_a_batch_run()
    {
        var args = ViewerArgs.Parse(new[] { "--menu=main", "--screenshot=/tmp/main.png" });
        Assert.True(args.Batch);
        Assert.True(args.ShowsMenu);
        Assert.False(ViewerArgs.Parse(new[] { "--screenshot=/tmp/level.png", "--level=1" }).ShowsMenu);
    }
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~Menus|FullyQualifiedName~ViewerArgsTests"`
Expected: FAIL: the build stops with `error CS0246: The type or namespace name 'StartScreen' could not be found` (and `PlayState`, `MenuScreenId`, `Dev`, `ShowsMenu`).

- [ ] **Step 3: The boot, pause and screen-name rules; `--dev`**

Create `game/src/Menus/Model/BootFlow.cs`:
```csharp
namespace OniNextgen.Game.Menus;

/// <summary>Where a run starts (the ruling "Boot flow and developer screens").</summary>
public enum StartScreen
{
    /// <summary>The player's main menu (no launch flag, or <c>--menu</c>).</summary>
    MainMenu,

    /// <summary><c>--dev</c>: the developer level picker, exactly as before milestone 6 (Esc in Play toggles it).</summary>
    DeveloperPicker,

    /// <summary>A level, the Characters mode or a batch run started by its flags, exactly as before milestone 6.</summary>
    Direct,
}

/// <summary>
/// The start of a run (milestone 6): <c>--level</c>, <c>--character</c>, <c>--print-levels</c> and every batch flag
/// start directly as before (the checks never see a menu; <c>--menu</c> with <c>--level</c> opens that screen over
/// Play once it runs); otherwise <c>--menu</c> shows the menus, <c>--dev</c> the developer picker, and a plain start
/// the main menu. The intro video plays once (<c>[play] intro_seen</c>), never in batch runs or with
/// <c>--no-intro</c>. Pure C# (no Godot types) so the tests can compile it.
/// </summary>
public static class BootFlow
{
    public static StartScreen Choose(ViewerArgs args)
    {
        if (args.Level is not null || args.Character is not null || args.PrintLevels) return StartScreen.Direct;
        if (args.Menu is not null) return StartScreen.MainMenu;
        if (args.Dev) return StartScreen.DeveloperPicker;
        return args.Batch ? StartScreen.Direct : StartScreen.MainMenu;
    }

    public static bool PlaysIntro(ViewerArgs args, bool introSeen) => !args.Batch && !args.NoIntro && !introSeen;
}
```

Create `game/src/Menus/Model/PauseGate.cs`:
```csharp
namespace OniNextgen.Game.Menus;

/// <summary>
/// What Play is doing when Esc or the pad's Start arrives: a level plays (<paramref name="Active"/>), a level loads, a
/// cutscene offers a skip, a skip fades or runs, a Play screen (text console, splash, death screen, script console)
/// owns the input, the level is lost (the death screen follows).
/// </summary>
public readonly record struct PlayState(bool Active, bool Loading, bool SkipOffered, bool SkipRunning, bool ScreenOpen, bool Dying);

/// <summary>
/// The ruling "Pause, Esc and Start": the pause menu opens only while Play owns the input — not while loading, while a
/// skip runs, while a Play screen is up (that screen handles Esc) or once the level is lost; a cutscene without a skip
/// offer may be paused (it freezes). Esc skips when a skip is offered and pauses otherwise; the pad's Start always asks
/// for the pause. Pure C# (no Godot types) so the tests can compile it.
/// </summary>
public static class PauseGate
{
    public static bool CanPause(PlayState state) =>
        state.Active && !state.Loading && !state.SkipRunning && !state.ScreenOpen && !state.Dying;

    public static bool EscapeSkips(PlayState state) =>
        state.Active && !state.Loading && state.SkipOffered && !state.SkipRunning && !state.ScreenOpen;
}
```

Create `game/src/Menus/Model/MenuScreenIds.cs`:
```csharp
using System;

namespace OniNextgen.Game.Menus;

/// <summary>The menu screens (<c>--menu</c> names in <see cref="MenuScreenIds"/>).</summary>
public enum MenuScreenId { Main, NewGame, Slots, Load, Movies, Training, Settings, Pause, Help, Confirm, Test }

/// <summary>
/// The <c>--menu=SCREEN</c> names (screenshots and debugging): <c>main</c>, <c>new-game</c>, <c>slots</c>, <c>load</c>,
/// <c>movies</c>, <c>training</c>, <c>settings-controls</c> / <c>-audio</c> / <c>-gameplay</c> / <c>-video</c> (the
/// tab), <c>pause</c>, <c>help</c>, <c>confirm-delete</c> and <c>test</c> (every widget). Pure C# (no Godot types).
/// </summary>
public static class MenuScreenIds
{
    /// <summary>The settings screen's tabs, in order (<see cref="MenuScreenId.Settings"/>'s tab index).</summary>
    public static readonly string[] SettingsTabs = { "controls", "audio", "gameplay", "video" };

    public static bool TryParse(string name, out MenuScreenId id, out int tab)
    {
        tab = 0;
        if (name.StartsWith("settings-", StringComparison.Ordinal))
        {
            tab = Array.IndexOf(SettingsTabs, name["settings-".Length..]);
            id = MenuScreenId.Settings;
            if (tab >= 0) return true;
            tab = 0;
            return false;
        }
        (bool ok, id) = name switch
        {
            "main" => (true, MenuScreenId.Main),
            "new-game" => (true, MenuScreenId.NewGame),
            "slots" => (true, MenuScreenId.Slots),
            "load" => (true, MenuScreenId.Load),
            "movies" => (true, MenuScreenId.Movies),
            "training" => (true, MenuScreenId.Training),
            "pause" => (true, MenuScreenId.Pause),
            "help" => (true, MenuScreenId.Help),
            "confirm-delete" => (true, MenuScreenId.Confirm),
            "test" => (true, MenuScreenId.Test),
            _ => (false, MenuScreenId.Main),
        };
        return ok;
    }

    public static string Name(MenuScreenId id, int tab = 0) => id switch
    {
        MenuScreenId.Main => "main",
        MenuScreenId.NewGame => "new-game",
        MenuScreenId.Slots => "slots",
        MenuScreenId.Load => "load",
        MenuScreenId.Movies => "movies",
        MenuScreenId.Training => "training",
        MenuScreenId.Settings => "settings-" + SettingsTabs[Math.Clamp(tab, 0, SettingsTabs.Length - 1)],
        MenuScreenId.Pause => "pause",
        MenuScreenId.Help => "help",
        MenuScreenId.Confirm => "confirm-delete",
        _ => "test",
    };
}
```

In `game/src/ViewerArgs.cs`, replace:
```csharp
/// opens that menu screen at start (test: every widget; test-confirm: with its dialog open), e.g. for --screenshot.
```
with:
```csharp
/// opens that menu screen at start (MenuScreenIds: main, help, confirm-delete, test…; pause and help with --level=N --play
/// open over Play), e.g. for --screenshot; --dev starts on the developer level picker (Esc in Play toggles it), as every
/// run did before milestone 6. A plain start shows the main menu; --level, --character, --print-levels and every batch
/// flag start directly as before (BootFlow).
```
replace:
```csharp
    bool ShowNavGrid = false, string? Language = null, string? Menu = null)
```
with:
```csharp
    bool ShowNavGrid = false, string? Language = null, string? Menu = null, bool Dev = false)
```
insert before the line `    /// <summary>--play with --input: an automated Play run.</summary>`:
```csharp
    /// <summary>
    /// The menus show at start: <c>--menu</c> is given, or nothing else starts the run (no <c>--dev</c>, <c>--level</c>,
    /// <c>--character</c>, <c>--print-levels</c> or batch flag).
    /// </summary>
    public bool ShowsMenu => Menu is not null || (!Dev && Level is null && Character is null && !PrintLevels && !Batch);

```
replace:
```csharp
            aiDebug = false;
```
with:
```csharp
            aiDebug = false, dev = false;
```
replace:
```csharp
            else if (arg.StartsWith("--menu=", StringComparison.Ordinal) && arg.Length > "--menu=".Length)
```
with:
```csharp
            else if (arg == "--dev")
                dev = true;
            else if (arg.StartsWith("--menu=", StringComparison.Ordinal) && arg.Length > "--menu=".Length)
```
and replace:
```csharp
            aiDebug, navGrid, language, menu);
```
with:
```csharp
            aiDebug, navGrid, language, menu, dev);
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~Menus|FullyQualifiedName~ViewerArgsTests"`
Expected: PASS: 84 passed (17 `BootFlowTests`, 3 `PauseGateTests`, 10 `MenuScreenIdTests`, 18 from Task 2, 36 `ViewerArgsTests`).

- [ ] **Step 5: The main menu, the pause menu and the controls page**

Create `game/src/Menus/MainMenu.cs`:
```csharp
using System;
using Godot;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The main menu (milestone 6, spec §3.2): Continue (on top and focused when there is something to continue — the
/// modern convention), New Game, Load, Movies, Training Room, Settings, Quit, in a panel at the left of the safe area
/// under our title, with the data set named at the bottom right. Back never closes it. Continue, Load, Movies,
/// Training Room and Settings stay disabled until their tasks enable them (<see cref="SetAvailable"/>).
/// </summary>
public sealed partial class MainMenu : MenuScreen
{
    private static readonly Rect2 PanelRect = new(72, 168, 440, 470);
    private const float ButtonX = 102, ButtonTop = 196, ButtonStep = 58, ButtonWidth = 380, ButtonHeight = 46;

    private readonly string _dataKey;
    private string? _continueSummary;

    /// <param name="dataKey">The string key naming the data set (<c>menu.main.data_ae</c> or <c>menu.main.data_vanilla</c>).</param>
    public MainMenu(string dataKey)
    {
        _dataKey = dataKey;
        Button("continue", "menu.main.continue", 0, () => ContinueChosen?.Invoke(), enabled: false);
        Button("new_game", "menu.main.new_game", 1, () => NewGameChosen?.Invoke());
        Button("load", "menu.main.load", 2, () => LoadChosen?.Invoke(), enabled: false);
        Button("movies", "menu.main.movies", 3, () => MoviesChosen?.Invoke(), enabled: false);
        Button("training", "menu.main.training", 4, () => TrainingChosen?.Invoke(), enabled: false);
        Button("settings", "menu.main.settings", 5, () => SettingsChosen?.Invoke(), enabled: false);
        Button("quit", "menu.main.quit", 6, () => QuitChosen?.Invoke());
    }

    public event Action? NewGameChosen, ContinueChosen, LoadChosen, MoviesChosen, TrainingChosen, SettingsChosen, QuitChosen;

    /// <summary>Enables Continue (with its one-line summary under the panel), Load and Movies.</summary>
    public void SetAvailable(bool canContinue, string? continueSummary, bool canLoad, bool hasMovies)
    {
        _continueSummary = canContinue ? continueSummary : null;
        SetItemEnabled("continue", canContinue);
        SetItemEnabled("load", canLoad);
        SetItemEnabled("movies", hasMovies);
    }

    public override MenuPage BuildPage() => Page("main", backCloses: false);

    public override void _Draw()
    {
        float s = UiScale;
        UiSkin.DrawText(this, ToWindow(new Rect2(76, 54, 0, 0)).Position, Strings.Get("menu.main.title"), UiSkin.FontSize(60, s), UiSkin.Text, bold: true);
        UiSkin.DrawText(this, ToWindow(new Rect2(80, 124, 0, 0)).Position, Strings.Get("menu.main.subtitle"), UiSkin.FontSize(18, s), UiSkin.Accent);
        UiSkin.DrawPanel(this, ToWindow(PanelRect), s);
        if (_continueSummary is not null)
            UiSkin.DrawText(this, ToWindow(new Rect2(ButtonX, PanelRect.End.Y + 14, 0, 0)).Position, _continueSummary, UiSkin.FontSize(16, s), UiSkin.Accent);
        UiSkin.DrawText(this, ToWindow(new Rect2(MenuLayout.Width - 48, MenuLayout.Height - 44, 0, 0)).Position, Strings.Get(_dataKey),
            UiSkin.FontSize(15, s), UiSkin.TextDisabled, HorizontalAlignment.Right);
    }

    private void Button(string id, string labelKey, int row, Action pressed, bool enabled = true)
    {
        var button = Add(new MenuButton(id, labelKey, row), new Rect2(ButtonX, ButtonTop + row * ButtonStep, ButtonWidth, ButtonHeight));
        button.SetEnabled(id, enabled);
        button.Pressed += pressed;
    }
}
```

Create `game/src/Menus/PauseMenu.cs`:
```csharp
using System;
using Godot;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The pause menu (milestone 6, the ruling "Pause, Esc and Start"): over the frozen, dimmed game, a centred panel with
/// Resume, Restart from last save point, Objectives, Controls (the help page), Settings (disabled until Task 7) and Quit
/// to main menu. Back (Esc, the pad's B) resumes: the page closes the menu.
/// </summary>
public sealed partial class PauseMenu : MenuScreen
{
    private const float Width = 460, ButtonWidth = 380, ButtonHeight = 46, Step = 56, Top = 96;
    private static readonly string[] Ids = { "resume", "restart", "objectives", "help", "settings", "quit" };

    public PauseMenu()
    {
        var origin = new Vector2((MenuLayout.Width - Width) / 2, PanelTop);
        for (int i = 0; i < Ids.Length; i++)
        {
            string id = Ids[i];
            var button = Add(new MenuButton(id, "pause." + id, i),
                new Rect2(origin + new Vector2((Width - ButtonWidth) / 2, Top + i * Step), new Vector2(ButtonWidth, ButtonHeight)));
            button.Pressed += () => Chosen(id);
        }
        WidgetOf("settings")!.SetEnabled("settings", false);
    }

    private static float PanelHeight => Top + Ids.Length * Step + 30;

    private static float PanelTop => (MenuLayout.Height - PanelHeight) / 2;

    public event Action? Resume, RestartFromSave, Objectives, Help, Settings, QuitToMenu;

    public override bool ShowsBackground => false;

    public override MenuPage BuildPage() => Page("pause");

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0.01f, 0.03f, 0.66f));
        var panel = ToWindow(new Rect2((MenuLayout.Width - Width) / 2, PanelTop, Width, PanelHeight));
        UiSkin.DrawPanel(this, panel, UiScale);
        UiSkin.DrawText(this, panel.Position + new Vector2(Width / 2, 28) * UiScale, Strings.Get("pause.title"), UiSkin.FontSize(32, UiScale),
            UiSkin.Text, HorizontalAlignment.Center, bold: true);
    }

    private void Chosen(string id)
    {
        var handler = id switch
        {
            "resume" => Resume,
            "restart" => RestartFromSave,
            "objectives" => Objectives,
            "help" => Help,
            "settings" => Settings,
            _ => QuitToMenu,
        };
        handler?.Invoke();
    }
}
```

Create `game/src/Menus/HelpScreen.cs`:
```csharp
using System;
using Godot;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The controls page (the pause menu's "Controls"; our own text): every player action with its inputs, in two columns.
/// Until the rebinding of Task 9 these are the fixed keys of <see cref="PlayInput"/>; Task 9 builds the rows from the
/// current bindings. Over Play it dims the frozen game instead of showing the menu background.
/// </summary>
public sealed partial class HelpScreen : MenuScreen
{
    private static readonly Rect2 PanelRect = new(100, 60, 1080, 600);

    /// <summary>The rows: an action's label key and its inputs (key names are ours: <c>input.*</c>, or the key's letter).</summary>
    private static readonly (string Label, Func<string> Inputs)[] Rows =
    {
        ("help.move", () => "W A S D, " + Strings.Get("input.arrows")),
        ("help.look", () => Strings.Get("input.mouse")),
        ("help.walk", () => Strings.Get("input.alt")),
        ("help.sprint", () => Strings.Get("input.caps_lock") + ", " + Strings.Get("input.double_forward")),
        ("help.jump", () => Strings.Get("input.space")),
        ("help.crouch", () => Strings.Get("input.shift") + ", C"),
        ("help.punch", () => "F"),
        ("help.kick", () => Strings.Get("input.mouse_right")),
        ("help.fire", () => Strings.Get("input.mouse_left")),
        ("help.alt_fire", () => Strings.Get("input.mouse_middle")),
        ("help.reload", () => "R"),
        ("help.swap", () => "Q"),
        ("help.drop", () => "E"),
        ("help.use", () => Strings.Get("input.ctrl")),
        ("help.hypo", () => Strings.Get("input.tab")),
        ("help.objective", () => "O"),
        ("help.hud_help", () => "H"),
        ("help.zoom", () => Strings.Get("input.wheel")),
        ("help.skip", () => Strings.Get("input.enter") + ", " + Strings.Get("input.esc")),
        ("help.pause", () => Strings.Get("input.esc") + ", " + Strings.Get("input.pad_start")),
    };

    private readonly bool _overPlay;

    public HelpScreen(bool overPlay)
    {
        _overPlay = overPlay;
        Add(new MenuButton("back", "help.back", 0), new Rect2(PanelRect.Position.X + (PanelRect.Size.X - 300) / 2, PanelRect.End.Y - 70, 300, 46))
            .Pressed += () => Canvas?.Pop();
    }

    public override bool ShowsBackground => !_overPlay;

    public override MenuPage BuildPage() => Page("help");

    public override void _Draw()
    {
        float s = UiScale;
        if (_overPlay) DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0.01f, 0.03f, 0.75f));
        var panel = ToWindow(PanelRect);
        UiSkin.DrawPanel(this, panel, s);
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 24) * s, Strings.Get("help.title"), UiSkin.FontSize(32, s),
            UiSkin.Text, HorizontalAlignment.Center, bold: true);
        int perColumn = (Rows.Length + 1) / 2;
        for (int i = 0; i < Rows.Length; i++)
        {
            float x = 130 + (i / perColumn) * 530, y = 140 + (i % perColumn) * 38;
            UiSkin.DrawText(this, ToWindow(new Rect2(x, y, 0, 0)).Position, Strings.Get(Rows[i].Label), UiSkin.FontSize(18, s), UiSkin.Text, bold: true);
            UiSkin.DrawText(this, ToWindow(new Rect2(x + 250, y, 0, 0)).Position, Rows[i].Inputs(), UiSkin.FontSize(18, s), UiSkin.Accent);
        }
    }
}
```

Append to `game/text/strings.tsv` (TAB-separated):
```text

# The main menu.
menu.main.title	ONI NEXTGEN	ONI NEXTGEN
menu.main.subtitle	A remaster of the 2001 action game	Ремастер боевика 2001 года
menu.main.continue	Continue	Продолжить
menu.main.new_game	New game	Новая игра
menu.main.load	Load	Загрузить
menu.main.movies	Movies	Видеоролики
menu.main.training	Training room	Тренировочный зал
menu.main.settings	Settings	Настройки
menu.main.quit	Quit	Выход
menu.main.data_ae	Game data: Anniversary Edition	Данные игры: Anniversary Edition
menu.main.data_vanilla	Game data: original release	Данные игры: оригинальное издание

# The pause menu and the death screen's way out.
pause.title	Paused	Пауза
pause.resume	Resume	Продолжить
pause.restart	Restart from last save point	С последней точки сохранения
pause.objectives	Objectives	Задание
pause.help	Controls	Управление
pause.settings	Settings	Настройки
pause.quit	Quit to main menu	Выйти в главное меню
pause.quit_title	Quit to the main menu?	Выйти в главное меню?
pause.quit_body	Progress since the last save point will be lost.	Всё, что сделано после последней точки\nсохранения, будет потеряно.
death.quit	Quit to main menu	Выйти в главное меню

# The controls page (help) and the names of inputs.
help.title	Controls	Управление
help.back	Back	Назад
help.move	Move	Движение
help.look	Look and aim	Обзор и прицел
help.walk	Walk	Шагом
help.sprint	Sprint	Бег
help.jump	Jump	Прыжок
help.crouch	Crouch	Присесть
help.punch	Punch	Удар рукой
help.kick	Kick	Удар ногой
help.fire	Fire	Огонь
help.alt_fire	Alternate fire	Второй режим огня
help.reload	Reload	Перезарядка
help.swap	Pick up, holster	Подобрать, убрать оружие
help.drop	Drop weapon	Бросить оружие
help.use	Use	Использовать
help.hypo	Hypo	Аптечка
help.objective	Objective	Задание
help.hud_help	HUD help	Подсказки интерфейса
help.zoom	Camera distance	Дальность камеры
help.skip	Skip a cutscene	Пропустить сцену
help.pause	Pause	Пауза
input.arrows	arrow keys	стрелки
input.mouse	mouse	мышь
input.alt	Alt	Alt
input.caps_lock	Caps Lock	Caps Lock
input.double_forward	double-tap forward	дважды «вперёд»
input.space	Space	Пробел
input.shift	Shift	Shift
input.ctrl	Ctrl	Ctrl
input.tab	Tab	Tab
input.enter	Enter	Enter
input.esc	Esc	Esc
input.mouse_left	left mouse button	левая кнопка мыши
input.mouse_right	right mouse button	правая кнопка мыши
input.mouse_middle	middle mouse button	средняя кнопка мыши
input.wheel	mouse wheel	колесо мыши
input.pad_start	pad Start	Start на геймпаде
```

- [ ] **Step 6: Play asks for the pause; the death screen's way out; the intro setting**

In `game/src/PlayMode.cs`, replace:
```csharp
    /// <summary>The world freezes (F8 free camera, the level picker, a scripted screenshot).</summary>
    public bool Paused { get; set; }
```
with:
```csharp
    /// <summary>The world freezes (F8 free camera, the level picker, a scripted screenshot).</summary>
    public bool Paused { get; set; }

    /// <summary>
    /// Milestone 6 (the ruling "Pause, Esc and Start"): Play started from the menus. Esc without a skip offer and the
    /// pad's Start raise <see cref="PauseRequested"/> (Main opens the pause menu); otherwise Esc goes on to Main as before
    /// (the developer picker) and Start does nothing.
    /// </summary>
    public bool PauseMenuEnabled { get; set; }

    /// <summary>Raised by Esc (no skip offered, none running) or the pad's Start while <see cref="PauseMenuEnabled"/>.</summary>
    public event Action? PauseRequested;

    /// <summary>The death screen offers "Quit to main menu" (<see cref="DeathQuitChosen"/>): Play started from the menus.</summary>
    public bool OffersQuit { get; set; }

    /// <summary>The death screen's "Quit to main menu".</summary>
    public event Action? DeathQuitChosen;

    /// <summary>What Play is doing, for <see cref="Menus.PauseGate"/> (Main adds whether a level is loading).</summary>
    public Menus.PlayState State => new(Active, Loading: false, SkipOffered: _levelWorld?.Cutscene.CanSkip == true, SkipRunning: SkipInProgress,
        ScreenOpen: ScreenOpen, Dying: _levelWorld?.Outcome == LevelOutcome.Lost);
```
replace:
```csharp
            _deathScreen.Open(() => Choose(true), () => Choose(false));
```
with:
```csharp
            _deathScreen.Open(() => Choose(true), () => Choose(false), OffersQuit ? ChooseQuit : null);
```
replace:
```csharp
    private void Choose(bool retry)
```
with:
```csharp
    private void ChooseQuit()
    {
        ScreensChanged?.Invoke();
        DeathQuitChosen?.Invoke();
    }

    private void Choose(bool retry)
```
replace:
```csharp
        bool captured = Input.MouseMode == Input.MouseModeEnum.Captured;
        if (e is InputEventMouseMotion motion && captured) _camera.Look(motion.Relative);
```
with:
```csharp
        bool captured = Input.MouseMode == Input.MouseModeEnum.Captured;
        if (e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start } && PauseMenuEnabled) PauseRequested?.Invoke();
        else if (e is InputEventMouseMotion motion && captured) _camera.Look(motion.Relative);
```
and replace:
```csharp
            // Esc or Enter skip when a skip is offered; otherwise Esc goes on to Main (the level picker).
            if (_levelWorld is not { Cutscene.CanSkip: true } || SkipInProgress) return;
            _skipRequested = true;
```
with:
```csharp
            // Esc or Enter skip when a skip is offered; otherwise Esc asks for the pause menu (Play from the menus) or goes
            // on to Main (the level picker).
            bool escape = e is InputEventKey { PhysicalKeycode: Key.Escape } or InputEventKey { Keycode: Key.Escape };
            if (_levelWorld is not { Cutscene.CanSkip: true } || SkipInProgress)
            {
                if (!PauseMenuEnabled || !escape || SkipInProgress) return;
                PauseRequested?.Invoke();
            }
            else
            {
                _skipRequested = true;
            }
```

In `game/src/DeathScreen.cs`, replace:
```csharp
/// scripts' own fade), it offers "Retry from last save point" and "Restart level"; Enter retries, R restarts.
```
with:
```csharp
/// scripts' own fade), it offers "Retry from last save point" and "Restart level" (and "Quit to main menu" in Play from
/// the menus, milestone 6); Enter retries, R restarts.
```
and replace:
```csharp
    /// <summary>Shows the choices; the chosen callback runs once (the screen hides).</summary>
    public void Open(Action retry, Action restart)
    {
        _choices.Clear();
        _choices.Add(("death.retry", retry));
        _choices.Add(("death.restart", restart));
```
with:
```csharp
    /// <summary>Shows the choices (<paramref name="quit"/>: "Quit to main menu" too); the chosen callback runs once (the screen hides).</summary>
    public void Open(Action retry, Action restart, Action? quit = null)
    {
        _choices.Clear();
        _choices.Add(("death.retry", retry));
        _choices.Add(("death.restart", restart));
        if (quit is not null) _choices.Add(("death.quit", quit));
```

In `game/src/Settings.cs`, replace:
```csharp
/// Milestone 6: the menus' language (<c>[text] language</c>: <c>en</c>, <c>ru</c>, or empty to follow the OS).
```
with:
```csharp
/// Milestone 6: the menus' language (<c>[text] language</c>: <c>en</c>, <c>ru</c>, or empty to follow the OS); whether the
/// intro video has been seen (<c>[play] intro_seen</c>: it plays once).
```
replace:
```csharp
    public string Language { get; set; } = "";
```
with:
```csharp
    public string Language { get; set; } = "";

    /// <summary>The intro video has played or been skipped once (milestone 6, the ruling "Boot flow"): it does not play again.</summary>
    public bool IntroSeen { get; set; }
```
replace:
```csharp
            settings.Language = Localization.StringTable.ParseSetting(language) is null ? "" : language;
```
with:
```csharp
            settings.Language = Localization.StringTable.ParseSetting(language) is null ? "" : language;
            settings.IntroSeen = config.GetValue("play", "intro_seen", false).AsBool();
```
and replace:
```csharp
        config.SetValue("text", "language", Language);
```
with:
```csharp
        config.SetValue("text", "language", Language);
        config.SetValue("play", "intro_seen", IntroSeen);
```

- [ ] **Step 7: Main starts on the menu and runs the pause menu**

In `game/src/Main.cs`, replace:
```csharp
    // The menus (milestone 6): hidden until a screen opens.
    private MenuCanvas _menu = null!;
```
with:
```csharp
    // The menus (milestone 6): hidden until a screen opens.
    private MenuCanvas _menu = null!;
    // Play started from the main menu keeps its continues here, in memory, until the save slots (Task 6); null otherwise.
    private MemoryCheckpointStore? _menuCheckpoints;
    // --menu with --level: the screen opens over Play once, when the level first starts.
    private bool _menuArgApplied;
```
replace:
```csharp
        _play.DeathChosen += retry => _ = LoadLevelAsync(_levelNumber, play: true, retry ? Checkpoints.Latest(_levelNumber) ?? 0 : 0);
```
with:
```csharp
        _play.DeathChosen += retry => _ = LoadLevelAsync(_levelNumber, play: true, retry ? ActiveCheckpoints.Latest(_levelNumber) ?? 0 : 0);
        _play.DeathQuitChosen += () => Callable.From(QuitToMainMenu).CallDeferred();
        _play.PauseRequested += OpenPauseMenu;
```
replace:
```csharp
            case Key.Escape when !_play.SkipInProgress:
```
with:
```csharp
            case Key.Escape when !_play.SkipInProgress && !_play.PauseMenuEnabled:
```
replace:
```csharp
            else if (_args.Menu is not null) OpenMenuFromArgs();
        }
        // R-VIDEO: the intro plays at start-up (vanilla only; never in batch runs or with --no-intro).
        if (_args.Batch || _args.NoIntro) Continue();
        else IntroVideo.PlayIfAvailable(this, data.Folder, Continue);
```
with:
```csharp
            else if (BootFlow.Choose(_args) == StartScreen.MainMenu) OpenMenuFromArgs();
        }
        // R-VIDEO: the intro plays once (milestone 6: [play] intro_seen; vanilla only; never in batch runs or with
        // --no-intro), then the start screen.
        if (!BootFlow.PlaysIntro(_args, _settings.IntroSeen)) Continue();
        else IntroVideo.PlayIfAvailable(this, data.Folder, () =>
        {
            if (File.Exists(Path.Combine(data.Folder, IntroVideo.BinkName)))
            {
                _settings.IntroSeen = true;
                _settings.Save();
            }
            Continue();
        });
```
replace both lines (after `_picker.ShowReading(data.Edition);` and after `_picker.SetLevels(levels, data.Edition);`):
```csharp
            if (_menu.Open) _picker.Hide();
```
with:
```csharp
            if (_menu.Open || BootFlow.Choose(_args) == StartScreen.MainMenu) _picker.Hide();
```
replace:
```csharp
                StartPlay(_levelData, savePoint);
```
with:
```csharp
                StartPlay(_levelData, savePoint);
                OpenMenuOverPlay();
```
replace:
```csharp
            SavePoint = savePoint, Scripts = !_args.NoScripts, Trace = _args.ScriptTrace, Checkpoints = Checkpoints,
```
with:
```csharp
            SavePoint = savePoint, Scripts = !_args.NoScripts, Trace = _args.ScriptTrace, Checkpoints = ActiveCheckpoints,
```
replace:
```csharp
        if (fromArgs && _args.AiDebug) _play.AiDebugVisible = true;
        GD.Print($"play: level {data.Number} at save point {savePoint}" +
                 (Checkpoints.Latest(data.Number) is { } latest ? $" (latest stored: {latest})" : ""));
```
with:
```csharp
        if (fromArgs && _args.AiDebug) _play.AiDebugVisible = true;
        // Play from the menus: Esc and the pad's Start open the pause menu, the death screen offers the main menu.
        _play.PauseMenuEnabled = _play.OffersQuit = _menuCheckpoints is not null;
        GD.Print($"play: level {data.Number} at save point {savePoint}" +
                 (ActiveCheckpoints.Latest(data.Number) is { } latest ? $" (latest stored: {latest})" : ""));
```
replace:
```csharp
        if (_args.Batch) return;
        try
        {
            Checkpoints.Save(CheckpointsPath);
```
with:
```csharp
        if (_args.Batch || _menuCheckpoints is not null) return;   // Play from the menus keeps them in memory (until Task 6)
        try
        {
            Checkpoints.Save(CheckpointsPath);
```
replace (in `OnLevelWon`):
```csharp
        StopPlay();
        _picker.Show();
        UpdatePlayFocus();
```
with:
```csharp
        if (_menuCheckpoints is not null)
        {
            QuitToMainMenu();   // after the last level, Play from the menus ends at the main menu
            return;
        }
        StopPlay();
        _picker.Show();
        UpdatePlayFocus();
```
replace the whole of Task 2's `OpenMenuFromArgs` (from its `/// <summary>` line, `/// <c>--menu=SCREEN</c> at start: <c>test</c> shows every widget…`, to its closing brace) with:
```csharp
    /// <summary>
    /// The continues Play uses: those of a game started from the main menu (in memory until the save slots of Task 6),
    /// else the data set's file of milestone 5a (<see cref="Checkpoints"/>).
    /// </summary>
    private ICheckpointStore ActiveCheckpoints => _menuCheckpoints ?? (ICheckpointStore)Checkpoints;

    /// <summary>
    /// The menu at start (no launch flag, or <c>--menu=SCREEN</c>; <see cref="MenuScreenIds"/>): <c>main</c> (the
    /// default), <c>help</c> and <c>confirm-delete</c> over it, <c>test</c> (every widget); <c>pause</c> needs a level
    /// in Play (<c>--level=N --play</c>, opened by <see cref="OpenMenuOverPlay"/>). Screens of later tasks show the
    /// main menu with a warning. A <c>--screenshot</c> is taken after <c>--settle</c> frames.
    /// </summary>
    private void OpenMenuFromArgs()
    {
        _picker.Hide();
        var id = MenuScreenId.Main;
        if (_args.Menu is { } name && !MenuScreenIds.TryParse(name, out id, out _))
            GD.PushWarning($"--menu={name}: no such screen; showing the main menu");
        if (id == MenuScreenId.Test) _menu.Show(new WidgetTestScreen());
        else ShowMainMenu();
        switch (id)
        {
            case MenuScreenId.Help:
                _menu.Push(new HelpScreen(overPlay: false));
                break;
            case MenuScreenId.Confirm:
                _menu.Push(Confirm.Ask("menu.test.confirm_title", "menu.test.confirm_body", () => { }));
                break;
            case MenuScreenId.Pause:
                GD.PushWarning("--menu=pause needs --level=N --play");
                break;
            case not (MenuScreenId.Main or MenuScreenId.Test):
                GD.PushWarning($"--menu={_args.Menu}: not built yet; showing the main menu");
                break;
        }
        if (_args.Screenshot is not null) _screenshotCountdown = _args.SettleFrames;
    }

    /// <summary><c>--menu=pause</c> or <c>--menu=help</c> with <c>--level=N --play</c>: that screen over the level, once it plays.</summary>
    private void OpenMenuOverPlay()
    {
        if (_menuArgApplied || _args.Menu is not { } name || !_play.Active) return;
        _menuArgApplied = true;
        if (!MenuScreenIds.TryParse(name, out var id, out _) || id is not (MenuScreenId.Pause or MenuScreenId.Help))
        {
            GD.PushWarning($"--menu={name}: only pause and help open over Play");
            return;
        }
        ShowPauseMenu();
        if (id == MenuScreenId.Help) _menu.Push(new HelpScreen(overPlay: true));
    }

    /// <summary>The main menu: New Game and Quit work; Continue, Load, Movies, Training Room and Settings come with their tasks.</summary>
    private void ShowMainMenu()
    {
        _picker.Hide();
        var edition = _data?.Edition ?? DataEdition.AnniversaryEdition;
        var main = new MainMenu(edition == DataEdition.AnniversaryEdition ? "menu.main.data_ae" : "menu.main.data_vanilla");
        main.NewGameChosen += StartNewGame;
        main.QuitChosen += () => GetTree().Quit();
        _menu.Show(main);
        main.SetAvailable(canContinue: false, continueSummary: null, canLoad: false, hasMovies: false);
    }

    /// <summary>New Game: level 1 from its start at Normal (no slot yet: the continues stay in memory until Task 6).</summary>
    private void StartNewGame()
    {
        _menuCheckpoints = new MemoryCheckpointStore();
        _menu.CloseAll();
        _ = LoadLevelAsync(LevelOrder.Numbers[0], play: true);
    }

    /// <summary>Esc or the pad's Start in Play from the menus (<see cref="PlayMode.PauseRequested"/>): the pause menu, when <see cref="PauseGate"/> allows it.</summary>
    private void OpenPauseMenu()
    {
        if (_menu.Open || !PauseGate.CanPause(_play.State with { Loading = _loading.Visible })) return;
        ShowPauseMenu();
    }

    private void ShowPauseMenu()
    {
        var pause = new PauseMenu();
        pause.Resume += () => _menu.CloseAll();
        pause.RestartFromSave += () =>
        {
            _menu.CloseAll();
            _ = LoadLevelAsync(_levelNumber, play: true, ActiveCheckpoints.Latest(_levelNumber) ?? 0);
        };
        pause.Objectives += () =>
        {
            _menu.CloseAll();
            _play.Level?.Text.ShowObjective();   // as the O key: the level's own objective text
        };
        pause.Help += () => _menu.Push(new HelpScreen(overPlay: true));
        pause.QuitToMenu += () => _menu.Push(Confirm.Ask("pause.quit_title", "pause.quit_body", QuitToMainMenu));
        _menu.Show(pause);
        UpdatePlayFocus();   // the world, its sound and films freeze; the mouse is freed
    }

    /// <summary>
    /// Quit to main menu (the pause menu, the death screen, the end of the last level): Play stops (no sound, film, skip
    /// or screen survives), the level is unloaded, nothing is written, the main menu shows.
    /// </summary>
    private void QuitToMainMenu()
    {
        _menu.CloseAll();
        StopPlay();
        UnloadLevel();
        _menuCheckpoints = null;
        _play.PauseMenuEnabled = _play.OffersQuit = false;
        ShowMainMenu();
    }

    /// <summary>Frees the shown level, its characters and their textures (the menu draws over nothing).</summary>
    private void UnloadLevel()
    {
        _level?.Root.QueueFree();
        _level = null;
        _levelCharacters?.Root.QueueFree();
        _levelCharacters = null;
        foreach (var texture in _characterTextures.Values) texture.Dispose();
        _characterTextures = new Dictionary<OniTexture, ImageTexture>();
    }
```

and in `OnMenuClosed` replace:
```csharp
        if (!_play.Active && _data is not null && !_loading.Visible) _picker.Show();
```
with:
```csharp
        if (!_play.Active && _data is not null && !_loading.Visible && BootFlow.Choose(_args) != StartScreen.MainMenu) _picker.Show();
```

- [ ] **Step 8: Build, run the whole suite and every check**

Run: `dotnet build game/OniNextgen.Game.csproj`, then `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`
Expected: the game builds with 0 errors and 0 warnings; 1465 passed and 215 skipped without the data (1680 tests); 1680 passed with it.

Run: walk, duel, range, script, playthrough and ai checks headless (as in Task 1, Step 10).
Expected: each exits 0 with the same lines as after Task 1: every check passes `--level`, so `BootFlow` starts it directly and `PauseMenuEnabled` stays false.

- [ ] **Step 9: Look at the screens and use them**

```bash
ONI_DATA="$ONI_DATA_AE" godot-mono --resolution 1280x720 --path game -- --menu=main --language=en --screenshot="$SHOTS/t3-main-en.png"
ONI_DATA="$ONI_DATA_VANILLA" godot-mono --resolution 1024x768 --path game -- --menu=main --language=ru --screenshot="$SHOTS/t3-main-ru-1024x768.png"
ONI_DATA="$ONI_DATA_AE" godot-mono --resolution 1920x1080 --path game -- --level=1 --play --menu=pause --no-overlay --language=en --settle=120 --screenshot="$SHOTS/t3-pause-en.png"
ONI_DATA="$ONI_DATA_AE" godot-mono --resolution 2560x1080 --path game -- --level=1 --play --menu=help --no-overlay --language=ru --settle=120 --screenshot="$SHOTS/t3-help-ru.png"
ONI_DATA="$ONI_DATA_AE" godot-mono --resolution 1024x768 --path game -- --menu=help --language=ru --screenshot="$SHOTS/t3-help-ru-1024.png"
```
Expected: the main menu — "ONI NEXTGEN" in large bold orange with the blue subtitle under it, the panel at the left
with seven buttons (Continue, Load, Movies, Training room, Settings dim; New game focused; Quit), the data set at the
bottom right, the animated background behind (and in the 4:3 bands). The pause menu — the level dimmed, a centred
panel "Paused" with six buttons, Resume focused, Settings dim. The controls page — twenty rows in two columns, labels
orange, inputs blue, no text overlapping at 1024×768 or 2560×1080 in Russian, "Назад" focused. No warning in the runs.

Interactively (by the engineer; with a throw-away copy of the user's `settings.cfg` restored afterwards if the run
writes `intro_seen`): `ONI_DATA="$ONI_DATA_VANILLA" godot-mono --path game` plays the intro once (the next start goes
straight to the menu), then the main menu; New game → the loading screen → level 1; during the opening cutscene Esc
skips (as before) and the pad's Start pauses; afterwards Esc opens the pause menu (the world, the sound and the films
stand still, the mouse is free), Esc again or Resume continues and captures the mouse; Objectives shows the level's
objective; Controls shows the page, Esc returns to the pause menu; Restart from last save point reloads the level;
Quit to main menu asks, No returns, Yes ends Play (no sound left, the level gone) and shows the main menu; after dying
(let an enemy win, or type `lose` in the script console, backquote) the death screen has three choices and its Quit
returns to the main menu at once. `godot-mono --path game -- --dev` starts on the developer picker and Esc toggles it, exactly as before; a
`--level=1 --play` run behaves as before (Esc → picker).

- [ ] **Step 10: Commit**

```bash
git add game/src/Menus/Model/BootFlow.cs game/src/Menus/Model/PauseGate.cs game/src/Menus/Model/MenuScreenIds.cs \
  game/src/Menus/MainMenu.cs game/src/Menus/PauseMenu.cs game/src/Menus/HelpScreen.cs game/src/Main.cs game/src/PlayMode.cs \
  game/src/DeathScreen.cs game/src/ViewerArgs.cs game/src/Settings.cs game/text/strings.tsv \
  tests/OniNextgen.Formats.Tests/Menus/BootFlowTests.cs tests/OniNextgen.Formats.Tests/Menus/PauseGateTests.cs \
  tests/OniNextgen.Formats.Tests/Menus/MenuScreenIdTests.cs tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs
git commit -m "Boot flow, main menu shell and pause menu; the death screen's way back to the menu" \
  -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 4: The save slot model

Everything about slots that needs no Godot (rulings "Slots are the checkpoint store" to "Continue and Load"): the
slot, its JSON, damage, the three slots and Continue, the Load list, the slot-backed checkpoint store, the migration of
the 5a continue files and the file adapter. The checkpoint JSON moves into `CheckpointJson`, with `JsonCheckpointStore`
unchanged in behaviour (its file format and its tests stay as they are). No Godot change.

Measured and ruled while building this task (recorded in the Rulings):
- **What makes a slot file damaged.** Empty text, text that is not JSON (a file cut off by a crash), a root that is not
  an object, a missing field, `version` other than 1, an unknown difficulty name, a time that does not parse, a negative
  or non-finite play time, a level outside `LevelOrder.Numbers` (the 14 levels of the game), a save point outside
  0–`LevelFlow.MaxSavePoint` (9) anywhere (reached, latest, a checkpoint, last), and a `last` point that is not among the
  reached ones. `SlotJson.Read` throws `FormatException` whose message is the reason; `SaveSlotFiles` turns it into
  `SaveSlot.Damaged(number, reason)` with one warning.
- **Times** are written as UTC with a `Z` (`2026-10-24T09:50:00.0000000Z`, `SlotJson.Iso`): `Utf8JsonWriter` escapes
  the `+` of `+00:00` as `\u002B`, which would make the files hard to read by hand.
- **`SaveSlotFiles.Write` refuses a damaged file** by reading the file on disk before every write (not by remembering
  what `LoadAll` saw), so a file damaged after loading is protected as well. `SetAsideDamaged` adds `-2`, `-3`… when a
  file of the same second exists already. `LoadAll` deletes every `*.tmp` in the folder (a finished temporary file is
  not a slot either). The migration marker `migrated` holds one line naming the legacy file and the time.
- **Interface changes:** `SlotMigration.FromLegacy(JsonCheckpointStore legacy, DateTimeOffset fileTime)` (the stored
  continues come from the new `JsonCheckpointStore.All` and `LatestByLevel`, so the skeleton's separate
  `IReadOnlyList<Checkpoint> stored` parameter is gone); `SaveSlots.None()` (three empty slots: batch runs and a failed
  read keep these in memory); `SaveSlotFiles.PathOf(int number)`; `SlotJson.IsValid(int level, int savePoint)`,
  `SlotJson.Name(Difficulty)` (`easy`, `normal`, `hard`) and `SlotJson.Iso(DateTimeOffset)` (Task 6 uses them);
  `SaveSlot.Order(int level)` (internal: a level's place in `LevelOrder.Numbers`). Migrated continues naming a level or
  save point a slot cannot hold are left out.

**Files:**
- Create: `src/OniNextgen.Simulation/Level/CheckpointJson.cs`, `game/src/Saves/SaveSlot.cs`, `game/src/Saves/SaveSlots.cs`, `game/src/Saves/SlotJson.cs`, `game/src/Saves/SlotCheckpointStore.cs`, `game/src/Saves/SlotMigration.cs`, `game/src/Saves/SaveSlotFiles.cs`
- Modify: `src/OniNextgen.Simulation/Level/Checkpoint.cs` (`JsonCheckpointStore` writes/reads each checkpoint through `CheckpointJson`; `All`, `LatestByLevel`; `MemoryCheckpointStore.SetLatest` public), `tests/OniNextgen.Formats.Tests/OniNextgen.Formats.Tests.csproj` (link `game/src/Saves/**`)
- Test (create): `tests/OniNextgen.Formats.Tests/Saves/SaveSlotTests.cs`, `tests/OniNextgen.Formats.Tests/Saves/SlotMigrationTests.cs`, `tests/OniNextgen.Formats.Tests/Saves/SaveSlotFilesTests.cs`
- Test (unchanged, must stay green): `tests/OniNextgen.Formats.Tests/Simulation/CheckpointTests.cs`

**Interfaces:**
- Consumes: `Checkpoint`, `WeaponSlot`, `ICheckpointStore`, `MemoryCheckpointStore` (`All`, `LatestByLevel`, `Put`), `JsonCheckpointStore` (`Parse`, `Load`, `Save`, `ToJson`, `FileName`), `LevelOrder.Numbers`, `LevelFlow.MaxSavePoint`, `DataEdition`, 5b-1's `Difficulty`; the test helper `TempDir`.
- Produces:
  - Simulation (`OniNextgen.Simulation`): `static class CheckpointJson` with `static void Write(Utf8JsonWriter writer, Checkpoint checkpoint)` and `static Checkpoint Read(JsonElement element)` (throws `FormatException`); `public void MemoryCheckpointStore.SetLatest(int level, int savePoint)`; `IEnumerable<Checkpoint> JsonCheckpointStore.All`, `IReadOnlyDictionary<int, int> JsonCheckpointStore.LatestByLevel`.
  - Namespace `OniNextgen.Game.Saves` (pure, linked into the tests): `readonly record struct SavePointRef(int Level, int SavePoint)`; `enum SlotState { Empty, Ready, Damaged }`; `sealed record LoadEntry(int Level, int SavePoint, bool Available, string? UnavailableKey)` (`load.missing_level`); `sealed class SaveSlot` with `const int Version = 1`, `int Number`, `SlotState State`, `string? DamageReason`, `Difficulty Difficulty`, `DateTimeOffset Created`, `DateTimeOffset Written`, `double PlaySeconds`, `SavePointRef? Last`, `IReadOnlyDictionary<int, IReadOnlySet<int>> Reached`, `MemoryCheckpointStore Checkpoints`, `static SaveSlot Empty(int number)`, `static SaveSlot Damaged(int number, string reason)`, `static SaveSlot New(int number, Difficulty difficulty, DateTimeOffset now)`, `void Reach(int level, int savePoint, DateTimeOffset now)` (also sets `Last` and `Written`), `void Record(Checkpoint checkpoint, DateTimeOffset now)`, `void AddPlayTime(double seconds)`, `IReadOnlyList<LoadEntry> LoadList(IReadOnlyCollection<int> levelsInData, bool unlockAll)`.
  - `static class SlotJson` with `static string Write(SaveSlot slot)` (a ready slot only; `InvalidOperationException` otherwise), `static SaveSlot Read(int number, string json)` (throws `FormatException` with the reason), `static bool IsValid(int level, int savePoint)`, `static string Name(Difficulty difficulty)`, `static string Iso(DateTimeOffset time)`.
  - `sealed class SaveSlots` with `const int Count = 3`, `SaveSlots(IReadOnlyList<SaveSlot> slots)` (exactly slots 1–3 in order, else `ArgumentException`), `static SaveSlots None()`, `IReadOnlyList<SaveSlot> All`, `SaveSlot this[int number]` (1-based), `void Set(SaveSlot slot)`, `SaveSlot? ContinueSlot(IReadOnlyCollection<int> levelsInData)`, `IEnumerable<int> LevelsReached` (union of every Ready slot, in `LevelOrder`).
  - `sealed class SlotCheckpointStore : ICheckpointStore` with `SlotCheckpointStore(SaveSlot slot, Func<DateTimeOffset> clock)`, `SaveSlot Slot`, `event Action<SaveSlot>? Changed` (raised once per `Put`, after the slot has recorded it).
  - `static class SlotMigration` with `const string MarkerName = "migrated"` and `static SaveSlot? FromLegacy(JsonCheckpointStore legacy, DateTimeOffset fileTime)` (null when it holds no continue a slot can keep).
  - `sealed class SaveSlotFiles` with `SaveSlotFiles(string root, DataEdition edition, Action<string> warn)`, `string Folder` (`<root>/saves-ae` or `saves-vanilla`), `string LegacyPath` (`<root>/checkpoints-<set>.json`), `string PathOf(int number)`, `SaveSlots LoadAll(DateTimeOffset now)` (deletes temp files, migrates once, reads the three files), `void Write(SaveSlot slot)` (atomic; `InvalidOperationException` for a slot whose file on disk is damaged), `void SetAsideDamaged(int number, DateTimeOffset now)`, `void Delete(int number)`.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Saves/SaveSlotTests.cs` (the slot, its JSON, damage, the three slots, Continue and the slot store):
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Game.Saves;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves;

/// <summary>The save slot model: a slot's points, its JSON, damage, the three slots and Continue, the slot-backed store (milestone 6 Task 4).</summary>
public class SaveSlotTests
{
    internal static readonly DateTimeOffset T0 = new(2026, 10, 24, 9, 30, 0, TimeSpan.Zero);

    internal static Checkpoint Point(int level, int savePoint, int health = 150) =>
        new(level, savePoint, new Vector3(30.5f, -2.25f, 40), 1.5f, health, 200, 10, 2, 1, 3, 1, 0, true, 0,
            new[] { new WeaponSlot("w1_tap", 7), new WeaponSlot("w3_phr", 0) }, Ignore: false);

    private static readonly int[] AllLevels = LevelOrder.Numbers.ToArray();

    [Fact]
    public void New_slot_has_its_difficulty_and_no_last_point()
    {
        var slot = SaveSlot.New(2, Difficulty.Hard, T0);
        Assert.Equal(2, slot.Number);
        Assert.Equal(SlotState.Ready, slot.State);
        Assert.Equal(Difficulty.Hard, slot.Difficulty);
        Assert.Equal(T0, slot.Created);
        Assert.Equal(T0, slot.Written);
        Assert.Equal(0, slot.PlaySeconds);
        Assert.Null(slot.Last);
        Assert.Empty(slot.Reached);
        Assert.Null(slot.Checkpoints.Latest(1));
        Assert.Equal(SlotState.Empty, SaveSlot.Empty(3).State);
        var damaged = SaveSlot.Damaged(1, "truncated");
        Assert.Equal(SlotState.Damaged, damaged.State);
        Assert.Equal("truncated", damaged.DamageReason);
    }

    [Fact]
    public void Recording_a_checkpoint_sets_last_reached_latest_and_written()
    {
        var slot = SaveSlot.New(1, Difficulty.Normal, T0);
        var later = T0.AddMinutes(12);
        slot.Record(Point(1, 2), later);
        Assert.Equal(new SavePointRef(1, 2), slot.Last);
        Assert.Equal(new[] { 0, 2 }, slot.Reached[1].Order());
        Assert.Equal(2, slot.Checkpoints.Latest(1));
        Assert.Equal(Point(1, 2), slot.Checkpoints.Get(1, 2));
        Assert.Equal(later, slot.Written);
        Assert.Equal(T0, slot.Created);
    }

    [Fact]
    public void Reaching_a_level_adds_its_start()
    {
        var slot = SaveSlot.New(1, Difficulty.Normal, T0);
        slot.Reach(2, 0, T0.AddHours(1));
        Assert.Equal(new SavePointRef(2, 0), slot.Last);
        Assert.Equal(new[] { 0 }, slot.Reached[2].Order());
        slot.Reach(3, 4, T0.AddHours(2));
        Assert.Equal(new[] { 0, 4 }, slot.Reached[3].Order());
        Assert.Null(slot.Checkpoints.Latest(3));   // reaching stores no continue
    }

    [Fact]
    public void Load_list_shows_only_points_reached_in_this_slot_per_level()
    {
        var slot = SaveSlot.New(1, Difficulty.Normal, T0);
        slot.Reach(1, 0, T0);
        slot.Record(Point(1, 3), T0);
        slot.Record(Point(1, 1), T0);
        slot.Reach(2, 0, T0);
        slot.Record(Point(2, 2), T0);
        var other = SaveSlot.New(2, Difficulty.Normal, T0);
        other.Record(Point(4, 5), T0);
        var list = slot.LoadList(AllLevels, unlockAll: false);
        Assert.Equal(new[] { (1, 0), (1, 1), (1, 3), (2, 0), (2, 2) }, list.Select(e => (e.Level, e.SavePoint)));
        Assert.All(list, e => Assert.True(e.Available));
        Assert.All(list, e => Assert.Null(e.UnavailableKey));
    }

    [Fact]
    public void Unlock_all_adds_every_level_start()
    {
        var slot = SaveSlot.New(1, Difficulty.Normal, T0);
        slot.Record(Point(2, 3), T0);
        var levels = new[] { 1, 2, 3, 4, 6, 8, 9, 10, 11, 13, 18, 19 };   // vanilla's playable levels
        var list = slot.LoadList(levels, unlockAll: true);
        Assert.Equal(levels.Select(l => (l, 0)).Append((2, 3)).OrderBy(e => e.Item1).ThenBy(e => e.Item2),
            list.Select(e => (e.Level, e.SavePoint)));
        Assert.Empty(SaveSlot.New(1, Difficulty.Normal, T0).LoadList(levels, unlockAll: false));
    }

    [Fact]
    public void Load_list_greys_out_levels_the_data_set_lacks()
    {
        // Review Focus 4: a migrated or copied slot names level 12, which vanilla has no level of.
        var slot = SaveSlot.New(1, Difficulty.Normal, T0);
        slot.Record(Point(11, 2), T0);
        slot.Record(Point(12, 1), T0);
        var list = slot.LoadList(new[] { 1, 2, 3, 4, 6, 8, 9, 10, 11, 13, 18, 19 }, unlockAll: false);
        Assert.Equal(new[] { (11, 0, true), (11, 2, true), (12, 0, false), (12, 1, false) }, list.Select(e => (e.Level, e.SavePoint, e.Available)));
        Assert.All(list.Where(e => !e.Available), e => Assert.Equal("load.missing_level", e.UnavailableKey));
    }

    [Fact]
    public void Json_round_trip_keeps_everything()
    {
        var slot = SaveSlot.New(3, Difficulty.Easy, T0);
        slot.Record(Point(1, 2), T0.AddMinutes(5));
        slot.Record(Point(1, 4, health: 80) with { Ignore = true, Weapons = Array.Empty<WeaponSlot>() }, T0.AddMinutes(9));
        slot.Record(Point(1, 2, health: 120), T0.AddMinutes(11));   // point 2 again: the latest of level 1 is 2
        slot.Reach(2, 0, T0.AddMinutes(20));
        slot.AddPlayTime(1234.5);
        string json = SlotJson.Write(slot);
        var back = SlotJson.Read(3, json);
        Assert.Equal(SlotState.Ready, back.State);
        Assert.Equal(3, back.Number);
        Assert.Equal(Difficulty.Easy, back.Difficulty);
        Assert.Equal(slot.Created, back.Created);
        Assert.Equal(slot.Written, back.Written);
        Assert.Equal(1234.5, back.PlaySeconds);
        Assert.Equal(new SavePointRef(2, 0), back.Last);
        Assert.Equal(new[] { 1, 2 }, back.Reached.Keys.Order());
        Assert.Equal(new[] { 0, 2, 4 }, back.Reached[1].Order());
        Assert.Equal(new[] { 0 }, back.Reached[2].Order());
        Assert.Equal(2, back.Checkpoints.Latest(1));
        Assert.Equal(slot.Checkpoints.Get(1, 2), back.Checkpoints.Get(1, 2));
        Assert.Equal(slot.Checkpoints.Get(1, 4), back.Checkpoints.Get(1, 4));
        Assert.Equal(json, SlotJson.Write(back));
        Assert.Contains("\"difficulty\": \"easy\"", json);
        Assert.Contains("\"written\": \"2026-10-24T09:50:00.0000000Z\"", json);
    }

    [Theory]
    [InlineData("", "empty")]
    [InlineData("{\"version\":1,\"difficulty\":\"normal\",\"created\":\"2026-10-24T09:30:00Z\",\"wri", "JSON")]
    [InlineData("{\"version\":2}", "version 2")]
    [InlineData("[]", "object")]
    [InlineData("{\"version\":1}", "difficulty")]
    [InlineData(Valid, null)]
    public void A_truncated_slot_file_loads_as_damaged(string json, string? reason)
    {
        // Review Focus 1: a file cut off by a crash, an empty one, a future version, a hand-edited one.
        if (reason is null)
        {
            Assert.Equal(SlotState.Ready, SlotJson.Read(1, json).State);
            return;
        }
        var error = Assert.Throws<FormatException>(() => SlotJson.Read(1, json));
        Assert.Contains(reason, error.Message);
    }

    private const string Valid = "{\"version\":1,\"difficulty\":\"hard\",\"created\":\"2026-10-24T09:30:00Z\",\"written\":\"2026-10-24T09:30:00Z\"," +
        "\"playSeconds\":0,\"last\":{\"level\":1,\"savePoint\":0},\"reached\":{\"1\":[0]},\"latest\":{},\"checkpoints\":[]}";

    [Theory]
    [InlineData("\"last\":{\"level\":1,\"savePoint\":0}", "\"last\":{\"level\":99,\"savePoint\":0}", "level 99")]
    [InlineData("\"reached\":{\"1\":[0]}", "\"reached\":{\"1\":[0,-1]}", "save point -1")]
    [InlineData("\"reached\":{\"1\":[0]}", "\"reached\":{\"5\":[0]}", "level 5")]
    [InlineData("\"last\":{\"level\":1,\"savePoint\":0}", "\"last\":{\"level\":1,\"savePoint\":3}", "not reached")]
    [InlineData("\"difficulty\":\"hard\"", "\"difficulty\":\"nightmare\"", "difficulty")]
    [InlineData("\"playSeconds\":0", "\"playSeconds\":-5", "play time")]
    [InlineData("\"created\":\"2026-10-24T09:30:00Z\"", "\"created\":\"yesterday\"", "created")]
    [InlineData("\"checkpoints\":[]", "\"checkpoints\":[{\"level\":1}]", "checkpoint")]
    [InlineData("\"latest\":{}", "\"latest\":{\"1\":10}", "save point 10")]
    public void Out_of_range_values_make_a_slot_damaged(string from, string to, string reason)
    {
        Assert.Contains(from, Valid);
        var error = Assert.Throws<FormatException>(() => SlotJson.Read(1, Valid.Replace(from, to)));
        Assert.Contains(reason, error.Message);
    }

    [Fact]
    public void Three_slots_are_independent()
    {
        var slots = new SaveSlots(new[] { SaveSlot.New(1, Difficulty.Easy, T0), SaveSlot.Empty(2), SaveSlot.New(3, Difficulty.Hard, T0) });
        slots[1].Record(Point(1, 2), T0);
        var two = SaveSlot.New(2, Difficulty.Normal, T0.AddDays(1));
        two.Record(Point(2, 5), T0.AddDays(1));
        slots.Set(two);
        Assert.Same(two, slots[2]);
        Assert.Equal(2, slots[1].Checkpoints.Latest(1));
        Assert.Null(slots[1].Checkpoints.Latest(2));
        Assert.Null(slots[3].Checkpoints.Latest(2));
        Assert.Null(slots[3].Last);
        Assert.Equal(Difficulty.Easy, slots[1].Difficulty);
        Assert.Equal(Difficulty.Hard, slots[3].Difficulty);
        Assert.Equal(new[] { 1, 2, 3 }, slots.All.Select(s => s.Number));
        Assert.Throws<ArgumentException>(() => new SaveSlots(new[] { SaveSlot.Empty(1), SaveSlot.Empty(2) }));
        Assert.Throws<ArgumentException>(() => new SaveSlots(new[] { SaveSlot.Empty(1), SaveSlot.Empty(3), SaveSlot.Empty(2) }));
    }

    [Fact]
    public void Continue_is_the_most_recently_written_ready_slot()
    {
        var one = SaveSlot.New(1, Difficulty.Normal, T0);
        one.Record(Point(2, 1), T0.AddHours(3));
        var two = SaveSlot.New(2, Difficulty.Hard, T0);
        two.Record(Point(1, 2), T0.AddHours(5));
        var three = SaveSlot.New(3, Difficulty.Easy, T0);
        three.Reach(1, 0, T0.AddHours(4));
        var slots = new SaveSlots(new[] { one, two, three });
        Assert.Same(two, slots.ContinueSlot(AllLevels));
        one.Reach(3, 0, T0.AddHours(6));
        Assert.Same(one, slots.ContinueSlot(AllLevels));
        Assert.Equal(new[] { 1, 2, 3 }, slots.LevelsReached);
    }

    [Fact]
    public void Continue_skips_a_slot_whose_level_the_data_set_lacks()
    {
        // Review Focus 4: the newest slot's last point is in level 12, which vanilla lacks.
        var one = SaveSlot.New(1, Difficulty.Normal, T0);
        one.Record(Point(12, 1), T0.AddHours(2));
        var two = SaveSlot.New(2, Difficulty.Normal, T0);
        two.Record(Point(11, 3), T0.AddHours(1));
        var slots = new SaveSlots(new[] { one, two, SaveSlot.Empty(3) });
        Assert.Same(one, slots.ContinueSlot(AllLevels));
        Assert.Same(two, slots.ContinueSlot(new[] { 1, 2, 3, 4, 6, 8, 9, 10, 11, 13, 18, 19 }));
        Assert.Null(slots.ContinueSlot(new[] { 1, 2 }));
    }

    [Fact]
    public void Continue_ignores_damaged_and_empty_slots()
    {
        var fresh = SaveSlot.New(3, Difficulty.Normal, T0);   // no point yet: nothing to continue
        var slots = new SaveSlots(new[] { SaveSlot.Damaged(1, "bad"), SaveSlot.Empty(2), fresh });
        Assert.Null(slots.ContinueSlot(AllLevels));
        Assert.Empty(slots.LevelsReached);
        fresh.Reach(1, 0, T0);
        Assert.Same(fresh, slots.ContinueSlot(AllLevels));
    }

    [Fact]
    public void Slot_store_put_raises_changed_once_per_save()
    {
        var slot = SaveSlot.New(1, Difficulty.Normal, T0);
        var clock = T0;
        var store = new SlotCheckpointStore(slot, () => clock);
        var changed = new List<SaveSlot>();
        store.Changed += changed.Add;
        clock = T0.AddMinutes(3);
        store.Put(Point(1, 2));
        Assert.Equal(new[] { slot }, changed);
        Assert.Equal(T0.AddMinutes(3), slot.Written);
        Assert.Equal(new SavePointRef(1, 2), slot.Last);
        Assert.Same(slot, store.Slot);
        _ = store.Get(1, 2);
        _ = store.Latest(1);
        store.Clear(2);
        Assert.Single(changed);   // reading and clearing write nothing
    }

    [Fact]
    public void Slot_store_latest_matches_a_memory_store()
    {
        // The 5a contract (ICheckpointStore): Get, Put, Latest and Clear behave as MemoryCheckpointStore's.
        var memory = new MemoryCheckpointStore();
        var store = new SlotCheckpointStore(SaveSlot.New(1, Difficulty.Normal, T0), () => T0);
        foreach (ICheckpointStore s in new ICheckpointStore[] { memory, store })
        {
            s.Put(Point(1, 3));
            s.Put(Point(1, 1));
            s.Put(Point(2, 2));
            s.Put(Point(1, 3, health: 90));
            s.Clear(2);
        }
        foreach (int level in new[] { 1, 2, 3 })
        {
            Assert.Equal(memory.Latest(level), store.Latest(level));
            for (int point = 0; point <= LevelFlow.MaxSavePoint; point++) Assert.Equal(memory.Get(level, point), store.Get(level, point));
        }
        Assert.Equal(3, store.Latest(1));
        Assert.Equal(90, store.Get(1, 3)!.Health);
    }
}
```

Create `tests/OniNextgen.Formats.Tests/Saves/SlotMigrationTests.cs`:
```csharp
using System.Text;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Game.Saves;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Saves.SaveSlotTests;

namespace OniNextgen.Formats.Tests.Saves;

/// <summary>The 5a continue files become slot 1 once (the ruling "Migration"; spec Done-when 3).</summary>
public class SlotMigrationTests
{
    private static readonly DateTimeOffset FileTime = new(2026, 10, 20, 18, 0, 0, TimeSpan.Zero);

    private static JsonCheckpointStore Legacy(params Checkpoint[] points)
    {
        var store = new JsonCheckpointStore();
        foreach (var p in points) store.Put(p);
        return store;
    }

    /// <summary>A save root holding a 5a continue file for <paramref name="edition"/>, written at <see cref="FileTime"/>.</summary>
    private static string WriteLegacy(TempDir dir, JsonCheckpointStore store, DataEdition edition = DataEdition.AnniversaryEdition)
    {
        string path = Path.Combine(dir.Path, JsonCheckpointStore.FileName(edition));
        store.Save(path);
        File.SetLastWriteTimeUtc(path, FileTime.UtcDateTime);
        return path;
    }

    [Fact]
    public void Legacy_file_becomes_slot_1_with_normal_difficulty()
    {
        var slot = SlotMigration.FromLegacy(Legacy(Point(1, 2), Point(1, 5), Point(2, 1)), FileTime)!;
        Assert.Equal(1, slot.Number);
        Assert.Equal(SlotState.Ready, slot.State);
        Assert.Equal(Difficulty.Normal, slot.Difficulty);
        Assert.Equal(FileTime, slot.Created);
        Assert.Equal(FileTime, slot.Written);
        Assert.Equal(0, slot.PlaySeconds);
        Assert.Equal(new[] { 0, 2, 5 }, slot.Reached[1].Order());
        Assert.Equal(new[] { 0, 1 }, slot.Reached[2].Order());
        Assert.Equal(5, slot.Checkpoints.Latest(1));
        Assert.Equal(Point(1, 2), slot.Checkpoints.Get(1, 2));
        Assert.Null(SlotMigration.FromLegacy(new JsonCheckpointStore(), FileTime));
    }

    [Fact]
    public void Last_point_is_the_latest_of_the_furthest_level_in_level_order()
    {
        // Level 4 comes after level 2 in the game's order; its latest point (2, stored after 6) is the last.
        var store = Legacy(Point(4, 6), Point(2, 7), Point(4, 2), Point(1, 1));
        Assert.Equal(new SavePointRef(4, 2), SlotMigration.FromLegacy(store, FileTime)!.Last);
        var back = JsonCheckpointStore.Parse(store.ToJson());   // the latest points survive the file
        Assert.Equal(new SavePointRef(4, 2), SlotMigration.FromLegacy(back, FileTime)!.Last);
    }

    [Fact]
    public void Existing_slot_1_is_not_replaced()
    {
        using var dir = new TempDir();
        WriteLegacy(dir, Legacy(Point(2, 3)));
        var files = new SaveSlotFiles(dir.Path, DataEdition.AnniversaryEdition, _ => { });
        Directory.CreateDirectory(files.Folder);
        var mine = SaveSlot.New(1, Difficulty.Hard, T0);
        mine.Reach(1, 0, T0);
        files.Write(mine);
        var slots = files.LoadAll(T0);
        Assert.Equal(Difficulty.Hard, slots[1].Difficulty);
        Assert.Equal(new SavePointRef(1, 0), slots[1].Last);
        Assert.Equal(SlotState.Empty, slots[2].State);
        Assert.True(File.Exists(Path.Combine(files.Folder, SlotMigration.MarkerName)));
    }

    [Fact]
    public void Marker_stops_a_second_migration_after_slot_1_is_deleted()
    {
        using var dir = new TempDir();
        WriteLegacy(dir, Legacy(Point(1, 2)));
        var files = new SaveSlotFiles(dir.Path, DataEdition.AnniversaryEdition, _ => { });
        var first = files.LoadAll(T0);
        Assert.Equal(SlotState.Ready, first[1].State);
        Assert.Equal(new SavePointRef(1, 2), first[1].Last);
        Assert.True(File.Exists(Path.Combine(files.Folder, "slot-1.json")));
        files.Delete(1);
        Assert.Equal(SlotState.Empty, files.LoadAll(T0)[1].State);
    }

    [Fact]
    public void Corrupt_legacy_file_migrates_nothing_and_warns()
    {
        using var dir = new TempDir();
        dir.Write(JsonCheckpointStore.FileName(DataEdition.Vanilla), Encoding.UTF8.GetBytes("{\"version\":1,\"latest\":{"));
        var warnings = new List<string>();
        var files = new SaveSlotFiles(dir.Path, DataEdition.Vanilla, warnings.Add);
        Assert.All(files.LoadAll(T0).All, s => Assert.Equal(SlotState.Empty, s.State));
        Assert.Single(warnings);
        Assert.True(File.Exists(Path.Combine(files.Folder, SlotMigration.MarkerName)));
        files.LoadAll(T0);
        Assert.Single(warnings);   // the marker: the corrupt file is not read again
        // No legacy file at all: nothing to migrate, no warning, the marker all the same.
        using var empty = new TempDir();
        var none = new SaveSlotFiles(empty.Path, DataEdition.Vanilla, warnings.Add);
        Assert.All(none.LoadAll(T0).All, s => Assert.Equal(SlotState.Empty, s.State));
        Assert.Single(warnings);
        Assert.True(File.Exists(Path.Combine(none.Folder, SlotMigration.MarkerName)));
    }

    [Fact]
    public void Legacy_file_is_left_in_place_byte_for_byte()
    {
        using var dir = new TempDir();
        string path = WriteLegacy(dir, Legacy(Point(1, 2), Point(3, 1)));
        byte[] before = File.ReadAllBytes(path);
        var files = new SaveSlotFiles(dir.Path, DataEdition.AnniversaryEdition, _ => { });
        var slots = files.LoadAll(T0);
        Assert.Equal(new SavePointRef(3, 1), slots[1].Last);
        Assert.Equal(FileTime, slots[1].Written);
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Equal(FileTime.UtcDateTime, File.GetLastWriteTimeUtc(path));
        // The other data set's folder has its own marker and nothing migrated from this file.
        var vanilla = new SaveSlotFiles(dir.Path, DataEdition.Vanilla, _ => { });
        Assert.Equal(SlotState.Empty, vanilla.LoadAll(T0)[1].State);
    }
}
```

Create `tests/OniNextgen.Formats.Tests/Saves/SaveSlotFilesTests.cs`:
```csharp
using System.Text;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Game.Saves;
using static OniNextgen.Formats.Tests.Saves.SaveSlotTests;

namespace OniNextgen.Formats.Tests.Saves;

/// <summary>The slot files: folders per data set, atomic writes, temporary files, damaged files set aside, delete (the ruling "Damaged slots").</summary>
public class SaveSlotFilesTests
{
    private static SaveSlot Played(int number, Difficulty difficulty = Difficulty.Normal)
    {
        var slot = SaveSlot.New(number, difficulty, T0);
        slot.Record(Point(1, 2), T0.AddMinutes(number));
        return slot;
    }

    [Fact]
    public void Write_is_atomic_and_leaves_no_temp_file()
    {
        using var dir = new TempDir();
        var files = new SaveSlotFiles(dir.Path, DataEdition.AnniversaryEdition, _ => { });
        files.Write(Played(2));
        var again = Played(2, Difficulty.Hard);
        files.Write(again);   // over the existing file
        Assert.Equal(new[] { "slot-2.json" }, Directory.GetFiles(files.Folder).Select(Path.GetFileName));
        Assert.Equal(SlotJson.Write(again), File.ReadAllText(Path.Combine(files.Folder, "slot-2.json")));
        Assert.Equal(Difficulty.Hard, files.LoadAll(T0)[2].Difficulty);
        Assert.Throws<InvalidOperationException>(() => files.Write(SaveSlot.Empty(3)));
    }

    [Fact]
    public void Leftover_temp_files_are_ignored_and_removed()
    {
        // Review Focus 1: a crash between writing the temporary file and moving it leaves it behind.
        using var dir = new TempDir();
        var files = new SaveSlotFiles(dir.Path, DataEdition.AnniversaryEdition, _ => { });
        files.Write(Played(1));
        string temp = Path.Combine(files.Folder, "slot-1.json.0123456789abcdef0123456789abcdef.tmp");
        File.WriteAllText(temp, "{\"version\":1,\"diffi");
        File.WriteAllText(Path.Combine(files.Folder, "slot-3.json.ffff.tmp"), SlotJson.Write(Played(3)));
        var slots = files.LoadAll(T0);
        Assert.Equal(SlotState.Ready, slots[1].State);
        Assert.Equal(SlotState.Empty, slots[3].State);   // a finished temporary file is not a slot either
        Assert.Empty(Directory.GetFiles(files.Folder, "*.tmp"));
    }

    [Fact]
    public void A_damaged_slot_is_never_overwritten_until_set_aside()
    {
        // Review Focus 1: a truncated slot-3.json shows as damaged; writing over it throws until it is set aside.
        using var dir = new TempDir();
        var files = new SaveSlotFiles(dir.Path, DataEdition.AnniversaryEdition, _ => { });
        string json = SlotJson.Write(Played(3));
        string path = Path.Combine(files.Folder, "slot-3.json");
        Directory.CreateDirectory(files.Folder);
        File.WriteAllText(path, json[..(json.Length / 2)]);
        var slots = files.LoadAll(T0);
        Assert.Equal(SlotState.Damaged, slots[3].State);
        Assert.Contains("JSON", slots[3].DamageReason);
        Assert.Throws<InvalidOperationException>(() => files.Write(SaveSlot.New(3, Difficulty.Easy, T0)));
        Assert.Equal(json[..(json.Length / 2)], File.ReadAllText(path));
        files.SetAsideDamaged(3, T0);
        files.Write(SaveSlot.New(3, Difficulty.Easy, T0));
        Assert.Equal(Difficulty.Easy, files.LoadAll(T0)[3].Difficulty);
    }

    [Fact]
    public void Set_aside_keeps_the_damaged_bytes()
    {
        using var dir = new TempDir();
        var files = new SaveSlotFiles(dir.Path, DataEdition.Vanilla, _ => { });
        Directory.CreateDirectory(files.Folder);
        byte[] garbage = Encoding.UTF8.GetBytes("{\"version\":7}");
        File.WriteAllBytes(Path.Combine(files.Folder, "slot-2.json"), garbage);
        Assert.Equal(SlotState.Damaged, files.LoadAll(T0)[2].State);
        files.SetAsideDamaged(2, T0);
        string aside = Path.Combine(files.Folder, "slot-2.damaged-20261024-093000.json");
        Assert.Equal(garbage, File.ReadAllBytes(aside));
        Assert.False(File.Exists(Path.Combine(files.Folder, "slot-2.json")));
        Assert.Equal(SlotState.Empty, files.LoadAll(T0)[2].State);
        // A second damaged file in the same second does not replace the first one set aside.
        File.WriteAllBytes(Path.Combine(files.Folder, "slot-2.json"), Encoding.UTF8.GetBytes("x"));
        files.SetAsideDamaged(2, T0);
        Assert.Equal(garbage, File.ReadAllBytes(aside));
        Assert.Equal("x", File.ReadAllText(Path.Combine(files.Folder, "slot-2.damaged-20261024-093000-2.json")));
    }

    [Fact]
    public void Delete_removes_only_that_slot()
    {
        using var dir = new TempDir();
        var files = new SaveSlotFiles(dir.Path, DataEdition.AnniversaryEdition, _ => { });
        foreach (int n in new[] { 1, 2, 3 }) files.Write(Played(n));
        files.Delete(2);
        files.Delete(2);   // nothing there any more: no error
        var slots = files.LoadAll(T0);
        Assert.Equal(new[] { SlotState.Ready, SlotState.Empty, SlotState.Ready }, slots.All.Select(s => s.State));
    }

    [Fact]
    public void Data_sets_use_separate_folders()
    {
        using var dir = new TempDir();
        var ae = new SaveSlotFiles(dir.Path, DataEdition.AnniversaryEdition, _ => { });
        var vanilla = new SaveSlotFiles(dir.Path, DataEdition.Vanilla, _ => { });
        Assert.Equal(Path.Combine(dir.Path, "saves-ae"), ae.Folder);
        Assert.Equal(Path.Combine(dir.Path, "saves-vanilla"), vanilla.Folder);
        Assert.Equal(Path.Combine(dir.Path, "checkpoints-ae.json"), ae.LegacyPath);
        Assert.Equal(Path.Combine(dir.Path, "checkpoints-vanilla.json"), vanilla.LegacyPath);
        ae.Write(Played(1, Difficulty.Hard));
        Assert.Equal(SlotState.Ready, ae.LoadAll(T0)[1].State);
        Assert.Equal(SlotState.Empty, vanilla.LoadAll(T0)[1].State);
    }
}
```

In `tests/OniNextgen.Formats.Tests/OniNextgen.Formats.Tests.csproj`, replace:
```xml
    <Compile Include="..\..\game\src\Menus\Model\**\*.cs" Link="Menus\%(RecursiveDir)%(Filename)%(Extension)" />
```
with:
```xml
    <Compile Include="..\..\game\src\Menus\Model\**\*.cs" Link="Menus\%(RecursiveDir)%(Filename)%(Extension)" />
    <Compile Include="..\..\game\src\Saves\**\*.cs" Link="Saves\%(RecursiveDir)%(Filename)%(Extension)" />
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~Saves"`
Expected: FAIL: the build stops with `error CS0234: The type or namespace name 'Saves' does not exist in the namespace 'OniNextgen.Game'`.

- [ ] **Step 3: One continue as JSON, shared**

Create `src/OniNextgen.Simulation/Level/CheckpointJson.cs` (the object 5a's `JsonCheckpointStore` wrote and read inline, moved here unchanged):
```csharp
using System.Numerics;
using System.Text.Json;

namespace OniNextgen.Simulation;

/// <summary>
/// One continue as a JSON object (spec §7.30), shared by the 5a continue file (<see cref="JsonCheckpointStore"/>) and the
/// save slots of milestone 6: <c>{"level":1,"savePoint":5,"position":[x,y,z],"facing":f,"health":h,"maxHealth":m,
/// "pendingHypo":p,"clips":c,"cells":c,"hypos":h,"shields":s,"cloaks":c,"lsi":b,"keys":k,"weapons":[{"class":"w1_tap",
/// "magazine":7}],"ignore":b}</c>.
/// </summary>
public static class CheckpointJson
{
    public static void Write(Utf8JsonWriter w, Checkpoint c)
    {
        w.WriteStartObject();
        w.WriteNumber("level", c.Level);
        w.WriteNumber("savePoint", c.SavePoint);
        w.WriteStartArray("position");
        w.WriteNumberValue(c.Position.X);
        w.WriteNumberValue(c.Position.Y);
        w.WriteNumberValue(c.Position.Z);
        w.WriteEndArray();
        w.WriteNumber("facing", c.Facing);
        w.WriteNumber("health", c.Health);
        w.WriteNumber("maxHealth", c.MaxHealth);
        w.WriteNumber("pendingHypo", c.PendingHypo);
        w.WriteNumber("clips", c.Clips);
        w.WriteNumber("cells", c.Cells);
        w.WriteNumber("hypos", c.Hypos);
        w.WriteNumber("shields", c.Shields);
        w.WriteNumber("cloaks", c.Cloaks);
        w.WriteBoolean("lsi", c.Lsi);
        w.WriteNumber("keys", c.Keys);
        w.WriteStartArray("weapons");
        foreach (var slot in c.Weapons)
        {
            w.WriteStartObject();
            w.WriteString("class", slot.Class);
            w.WriteNumber("magazine", slot.Magazine);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteBoolean("ignore", c.Ignore);
        w.WriteEndObject();
    }

    /// <exception cref="FormatException">The element is not a continue (a field missing or of the wrong kind).</exception>
    public static Checkpoint Read(JsonElement c)
    {
        try
        {
            var p = c.GetProperty("position");
            return new Checkpoint(
                c.GetProperty("level").GetInt32(), c.GetProperty("savePoint").GetInt32(),
                new Vector3(p[0].GetSingle(), p[1].GetSingle(), p[2].GetSingle()), c.GetProperty("facing").GetSingle(),
                c.GetProperty("health").GetInt32(), c.GetProperty("maxHealth").GetInt32(), c.GetProperty("pendingHypo").GetInt32(),
                c.GetProperty("clips").GetInt32(), c.GetProperty("cells").GetInt32(), c.GetProperty("hypos").GetInt32(),
                c.GetProperty("shields").GetInt32(), c.GetProperty("cloaks").GetInt32(), c.GetProperty("lsi").GetBoolean(),
                c.GetProperty("keys").GetInt32(),
                c.GetProperty("weapons").EnumerateArray()
                    .Select(w => new WeaponSlot(w.GetProperty("class").GetString() ?? "", w.GetProperty("magazine").GetInt32())).ToList(),
                c.GetProperty("ignore").GetBoolean());
        }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException or FormatException
                                       or OverflowException or ArgumentException)
        {
            throw new FormatException($"not a continue: {e.Message}", e);
        }
    }
}
```

In `src/OniNextgen.Simulation/Level/Checkpoint.cs`, replace:
```csharp
    /// <summary>Sets a level's latest save point without a new continue (reading a store back).</summary>
    internal void SetLatest(int level, int savePoint) => _latest[level] = savePoint;
```
with:
```csharp
    /// <summary>Sets a level's latest save point without a new continue (reading a store or a save slot back).</summary>
    public void SetLatest(int level, int savePoint) => _latest[level] = savePoint;
```
replace:
```csharp
    public void Clear(int level) => _store.Clear(level);

    /// <summary>The continue file of a data set
```
with:
```csharp
    public void Clear(int level) => _store.Clear(level);

    /// <summary>Every stored continue, by level and save point (milestone 6: the migration into save slot 1).</summary>
    public IEnumerable<Checkpoint> All => _store.All;

    /// <summary>Each level's latest save point.</summary>
    public IReadOnlyDictionary<int, int> LatestByLevel => _store.LatestByLevel;

    /// <summary>The continue file of a data set
```
replace:
```csharp
                var p = c.GetProperty("position");
                store._store.Put(new Checkpoint(
                    c.GetProperty("level").GetInt32(), c.GetProperty("savePoint").GetInt32(),
                    new Vector3(p[0].GetSingle(), p[1].GetSingle(), p[2].GetSingle()), c.GetProperty("facing").GetSingle(),
                    c.GetProperty("health").GetInt32(), c.GetProperty("maxHealth").GetInt32(), c.GetProperty("pendingHypo").GetInt32(),
                    c.GetProperty("clips").GetInt32(), c.GetProperty("cells").GetInt32(), c.GetProperty("hypos").GetInt32(),
                    c.GetProperty("shields").GetInt32(), c.GetProperty("cloaks").GetInt32(), c.GetProperty("lsi").GetBoolean(),
                    c.GetProperty("keys").GetInt32(),
                    c.GetProperty("weapons").EnumerateArray()
                        .Select(w => new WeaponSlot(w.GetProperty("class").GetString() ?? "", w.GetProperty("magazine").GetInt32())).ToList(),
                    c.GetProperty("ignore").GetBoolean()));
```
with:
```csharp
                store._store.Put(CheckpointJson.Read(c));
```
and replace:
```csharp
            foreach (var c in _store.All)
            {
                w.WriteStartObject();
                w.WriteNumber("level", c.Level);
                w.WriteNumber("savePoint", c.SavePoint);
                w.WriteStartArray("position");
                w.WriteNumberValue(c.Position.X);
                w.WriteNumberValue(c.Position.Y);
                w.WriteNumberValue(c.Position.Z);
                w.WriteEndArray();
                w.WriteNumber("facing", c.Facing);
                w.WriteNumber("health", c.Health);
                w.WriteNumber("maxHealth", c.MaxHealth);
                w.WriteNumber("pendingHypo", c.PendingHypo);
                w.WriteNumber("clips", c.Clips);
                w.WriteNumber("cells", c.Cells);
                w.WriteNumber("hypos", c.Hypos);
                w.WriteNumber("shields", c.Shields);
                w.WriteNumber("cloaks", c.Cloaks);
                w.WriteBoolean("lsi", c.Lsi);
                w.WriteNumber("keys", c.Keys);
                w.WriteStartArray("weapons");
                foreach (var slot in c.Weapons)
                {
                    w.WriteStartObject();
                    w.WriteString("class", slot.Class);
                    w.WriteNumber("magazine", slot.Magazine);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                w.WriteBoolean("ignore", c.Ignore);
                w.WriteEndObject();
            }
```
with:
```csharp
            foreach (var c in _store.All) CheckpointJson.Write(w, c);
```

- [ ] **Step 4: The slot, the three slots, the slot file and the slot store**

Create `game/src/Saves/SaveSlot.cs`:
```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;

namespace OniNextgen.Game.Saves;

/// <summary>A save point of a level (save point 0 is the level's start).</summary>
public readonly record struct SavePointRef(int Level, int SavePoint);

/// <summary>A slot holds nothing, a game, or a file that could not be read (shown as damaged, never overwritten silently).</summary>
public enum SlotState { Empty, Ready, Damaged }

/// <summary>
/// One row of the Load screen: a save point reached in the slot; <paramref name="Available"/> false (with the string key
/// saying why) when the data set lacks the level (Review Focus 4).
/// </summary>
public sealed record LoadEntry(int Level, int SavePoint, bool Available, string? UnavailableKey);

/// <summary>
/// A save slot (milestone 6, spec §3.3; the ruling "Slots are the checkpoint store"): its difficulty, fixed at New Game;
/// the save points reached in each level (save point 0 of every level entered); the last one reached (what Continue
/// starts); its continues (the 5a <see cref="MemoryCheckpointStore"/>, which the level world reads and writes through
/// <see cref="SlotCheckpointStore"/>); when it was created and last written and the play time. Times come from the
/// caller's clock (the Saves model never reads one). Pure C# (no Godot types) so the tests can compile it.
/// </summary>
public sealed class SaveSlot
{
    public const int Version = 1;

    private readonly SortedDictionary<int, SortedSet<int>> _reached = new();

    private SaveSlot(int number, SlotState state, string? damageReason, Difficulty difficulty, DateTimeOffset created)
    {
        Number = number;
        State = state;
        DamageReason = damageReason;
        Difficulty = difficulty;
        Created = created;
        Written = created;
    }

    /// <summary>1 to <see cref="SaveSlots.Count"/>.</summary>
    public int Number { get; }

    public SlotState State { get; }

    /// <summary>Why a damaged slot could not be read (for the log and the slot list).</summary>
    public string? DamageReason { get; }

    public Difficulty Difficulty { get; }

    public DateTimeOffset Created { get; }

    /// <summary>When the slot last changed (a save point, a level reached): what Continue compares.</summary>
    public DateTimeOffset Written { get; internal set; }

    public double PlaySeconds { get; internal set; }

    /// <summary>The save point reached last (Continue starts there); null before the first.</summary>
    public SavePointRef? Last { get; internal set; }

    /// <summary>The save points reached in each level, ascending.</summary>
    public IReadOnlyDictionary<int, IReadOnlySet<int>> Reached =>
        _reached.ToDictionary(kv => kv.Key, kv => (IReadOnlySet<int>)kv.Value);

    /// <summary>The slot's continues: one per level and save point, and each level's latest.</summary>
    public MemoryCheckpointStore Checkpoints { get; } = new();

    public static SaveSlot Empty(int number) => new(number, SlotState.Empty, null, Difficulty.Normal, default);

    public static SaveSlot Damaged(int number, string reason) => new(number, SlotState.Damaged, reason, Difficulty.Normal, default);

    /// <summary>A new game at <paramref name="difficulty"/>: nothing reached yet.</summary>
    public static SaveSlot New(int number, Difficulty difficulty, DateTimeOffset now) => new(number, SlotState.Ready, null, difficulty, now);

    /// <summary>The player reached <paramref name="savePoint"/> of <paramref name="level"/> (a won level reaches the next one's 0): it is the last point.</summary>
    public void Reach(int level, int savePoint, DateTimeOffset now)
    {
        MarkReached(level, savePoint);
        Last = new SavePointRef(level, savePoint);
        Written = now;
    }

    /// <summary><c>save_game</c> stored <paramref name="checkpoint"/>: the slot keeps it and its save point is reached.</summary>
    public void Record(Checkpoint checkpoint, DateTimeOffset now)
    {
        Checkpoints.Put(checkpoint);
        Reach(checkpoint.Level, checkpoint.SavePoint, now);
    }

    public void AddPlayTime(double seconds)
    {
        if (seconds > 0 && double.IsFinite(seconds)) PlaySeconds += seconds;
    }

    /// <summary>
    /// The Load screen's rows: every save point reached, level by level in the game's order (<see cref="LevelOrder"/>),
    /// save points ascending; <paramref name="unlockAll"/> (<c>--unlock-all</c>) adds the start of every level of the data
    /// set. A level missing from <paramref name="levelsInData"/> is listed but not available.
    /// </summary>
    public IReadOnlyList<LoadEntry> LoadList(IReadOnlyCollection<int> levelsInData, bool unlockAll)
    {
        var points = _reached.ToDictionary(kv => kv.Key, kv => new SortedSet<int>(kv.Value));
        if (unlockAll)
            foreach (int level in LevelOrder.Numbers.Where(levelsInData.Contains))
                if (!points.TryGetValue(level, out var set)) points[level] = new SortedSet<int> { 0 };
                else set.Add(0);
        return points.OrderBy(kv => Order(kv.Key))
            .SelectMany(kv => kv.Value.Select(point => levelsInData.Contains(kv.Key)
                ? new LoadEntry(kv.Key, point, true, null)
                : new LoadEntry(kv.Key, point, false, "load.missing_level")))
            .ToList();
    }

    /// <summary>A level's place in <see cref="LevelOrder.Numbers"/> (levels outside it last, by number).</summary>
    internal static int Order(int level)
    {
        int i = LevelOrder.Numbers.ToList().IndexOf(level);
        return i >= 0 ? i : LevelOrder.Numbers.Count + level;
    }

    /// <summary>A save point and its level's start become reached (no other change: reading a slot back, the migration).</summary>
    internal void MarkReached(int level, int savePoint)
    {
        if (!_reached.TryGetValue(level, out var points)) _reached[level] = points = new SortedSet<int>();
        points.Add(0);
        points.Add(savePoint);
    }
}
```

Create `game/src/Saves/SaveSlots.cs`:
```csharp
using System;
using System.Collections.Generic;
using System.Linq;

namespace OniNextgen.Game.Saves;

/// <summary>
/// The three save slots of a data set (spec §3.3, Done-when 3): independent of each other; Continue is the slot written
/// last among those that hold a game whose last save point the data set can load (Review Focus 4). Pure C# (no Godot
/// types) so the tests can compile it.
/// </summary>
public sealed class SaveSlots
{
    public const int Count = 3;

    private readonly SaveSlot[] _slots;

    /// <exception cref="ArgumentException">Not exactly slots 1, 2 and 3, in order.</exception>
    public SaveSlots(IReadOnlyList<SaveSlot> slots)
    {
        if (slots.Count != Count || slots.Where((s, i) => s.Number != i + 1).Any())
            throw new ArgumentException("save slots must be numbers 1 to 3, in order", nameof(slots));
        _slots = slots.ToArray();
    }

    /// <summary>Three empty slots.</summary>
    public static SaveSlots None() => new(Enumerable.Range(1, Count).Select(SaveSlot.Empty).ToList());

    public IReadOnlyList<SaveSlot> All => _slots;

    /// <summary>Slot <paramref name="number"/> (1 to <see cref="Count"/>).</summary>
    public SaveSlot this[int number] => _slots[number - 1];

    /// <summary>Replaces the slot of the same number (a new game, a deleted slot).</summary>
    public void Set(SaveSlot slot) => _slots[slot.Number - 1] = slot;

    /// <summary>The slot Continue starts: the newest <see cref="SaveSlot.Written"/> among ready slots whose last level is in the data; null when none.</summary>
    public SaveSlot? ContinueSlot(IReadOnlyCollection<int> levelsInData) => _slots
        .Where(s => s.State == SlotState.Ready && s.Last is { } last && levelsInData.Contains(last.Level))
        .OrderByDescending(s => s.Written).ThenBy(s => s.Number).FirstOrDefault();

    /// <summary>Every level reached in any ready slot, in the game's order (Movies and the Training Room list them).</summary>
    public IEnumerable<int> LevelsReached => _slots.Where(s => s.State == SlotState.Ready)
        .SelectMany(s => s.Reached.Keys).Distinct().OrderBy(SaveSlot.Order);
}
```

Create `game/src/Saves/SlotJson.cs`:
```csharp
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;

namespace OniNextgen.Game.Saves;

/// <summary>
/// A slot file (the ruling "Slot file"): <c>{"version":1,"difficulty":"normal","created":ISO,"written":ISO,
/// "playSeconds":n,"last":{"level":L,"savePoint":K},"reached":{"1":[0,1,2]},"latest":{"1":2},"checkpoints":[…]}</c>, the
/// continues in the 5a format (<see cref="CheckpointJson"/>), times in UTC ISO 8601. Reading checks everything: a level
/// outside <see cref="LevelOrder.Numbers"/>, a save point outside 0–<see cref="LevelFlow.MaxSavePoint"/>, a last point
/// never reached, an unknown version or difficulty make the file damaged (Review Focus 1). Pure C# (no Godot types) so
/// the tests can compile it.
/// </summary>
public static class SlotJson
{
    public static string Write(SaveSlot slot)
    {
        if (slot.State != SlotState.Ready) throw new InvalidOperationException($"slot {slot.Number} holds no game to write");
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartObject();
            w.WriteNumber("version", SaveSlot.Version);
            w.WriteString("difficulty", Name(slot.Difficulty));
            w.WriteString("created", Iso(slot.Created));
            w.WriteString("written", Iso(slot.Written));
            w.WriteNumber("playSeconds", slot.PlaySeconds);
            if (slot.Last is { } last)
            {
                w.WriteStartObject("last");
                w.WriteNumber("level", last.Level);
                w.WriteNumber("savePoint", last.SavePoint);
                w.WriteEndObject();
            }
            else w.WriteNull("last");
            w.WriteStartObject("reached");
            foreach (var (level, points) in slot.Reached.OrderBy(kv => kv.Key))
            {
                w.WriteStartArray(level.ToString(CultureInfo.InvariantCulture));
                foreach (int point in points.Order()) w.WriteNumberValue(point);
                w.WriteEndArray();
            }
            w.WriteEndObject();
            w.WriteStartObject("latest");
            foreach (var (level, point) in slot.Checkpoints.LatestByLevel) w.WriteNumber(level.ToString(CultureInfo.InvariantCulture), point);
            w.WriteEndObject();
            w.WriteStartArray("checkpoints");
            foreach (var c in slot.Checkpoints.All) CheckpointJson.Write(w, c);
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Slot <paramref name="number"/> from its file's text.</summary>
    /// <exception cref="FormatException">The text is not a valid slot file; the message is the reason (shown with "Damaged").</exception>
    public static SaveSlot Read(int number, string json)
    {
        if (string.IsNullOrWhiteSpace(json)) throw new FormatException("the file is empty");
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException e)
        {
            throw new FormatException($"not valid JSON: {e.Message}", e);
        }
        using (doc)
        {
            try
            {
                return Read(number, doc.RootElement);
            }
            catch (Exception e) when (e is InvalidOperationException or OverflowException)
            {
                throw new FormatException($"a value of the wrong kind: {e.Message}", e);
            }
        }
    }

    /// <summary>A level of the game (<see cref="LevelOrder.Numbers"/>) and a save point 0–<see cref="LevelFlow.MaxSavePoint"/>.</summary>
    public static bool IsValid(int level, int savePoint) => LevelOrder.Numbers.Contains(level) && savePoint is >= 0 and <= LevelFlow.MaxSavePoint;

    public static string Name(Difficulty difficulty) => difficulty.ToString().ToLowerInvariant();

    /// <summary>A time in UTC ISO 8601 with a <c>Z</c> (no <c>+00:00</c>, which the JSON writer would escape).</summary>
    public static string Iso(DateTimeOffset time) => time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);

    private static SaveSlot Read(int number, JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) throw new FormatException("not a JSON object");
        int version = Field(root, "version").GetInt32();
        if (version != SaveSlot.Version) throw new FormatException($"version {version} is not supported");
        string difficultyName = Field(root, "difficulty").GetString() ?? "";
        var difficulty = Enum.GetValues<Difficulty>().Where(d => Name(d) == difficultyName).Select(d => (Difficulty?)d).FirstOrDefault()
            ?? throw new FormatException($"unknown difficulty '{difficultyName}'");
        var slot = SaveSlot.New(number, difficulty, Time(root, "created"));
        slot.Written = Time(root, "written");
        double seconds = Field(root, "playSeconds").GetDouble();
        if (seconds < 0 || !double.IsFinite(seconds)) throw new FormatException($"play time {seconds} is invalid");
        slot.PlaySeconds = seconds;
        foreach (var level in Field(root, "reached").EnumerateObject())
        {
            int levelNumber = LevelNumber(level.Name);
            foreach (var point in level.Value.EnumerateArray())
            {
                int savePoint = point.GetInt32();
                Check(levelNumber, savePoint);
                slot.MarkReached(levelNumber, savePoint);
            }
        }
        int index = 0;
        foreach (var element in Field(root, "checkpoints").EnumerateArray())
        {
            Checkpoint checkpoint;
            try
            {
                checkpoint = CheckpointJson.Read(element);
            }
            catch (FormatException e)
            {
                throw new FormatException($"checkpoint {index}: {e.Message}", e);
            }
            Check(checkpoint.Level, checkpoint.SavePoint);
            slot.Checkpoints.Put(checkpoint);
            index++;
        }
        foreach (var latest in Field(root, "latest").EnumerateObject())
        {
            int level = LevelNumber(latest.Name), point = latest.Value.GetInt32();
            Check(level, point);
            slot.Checkpoints.SetLatest(level, point);
        }
        var last = Field(root, "last");
        if (last.ValueKind != JsonValueKind.Null)
        {
            var at = new SavePointRef(Field(last, "level").GetInt32(), Field(last, "savePoint").GetInt32());
            Check(at.Level, at.SavePoint);
            if (!slot.Reached.TryGetValue(at.Level, out var points) || !points.Contains(at.SavePoint))
                throw new FormatException($"the last save point {at.Level}:{at.SavePoint} was not reached");
            slot.Last = at;
        }
        return slot;
    }

    private static JsonElement Field(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : throw new FormatException($"{name} is missing");

    private static DateTimeOffset Time(JsonElement root, string name) =>
        DateTimeOffset.TryParse(Field(root, name).GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time)
            ? time
            : throw new FormatException($"{name} is not a date");

    private static int LevelNumber(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int level) ? level : throw new FormatException($"'{text}' is not a level number");

    private static void Check(int level, int savePoint)
    {
        if (!LevelOrder.Numbers.Contains(level)) throw new FormatException($"level {level} is not a level of the game");
        if (savePoint is < 0 or > LevelFlow.MaxSavePoint) throw new FormatException($"save point {savePoint} is not 0–{LevelFlow.MaxSavePoint}");
    }
}
```

Create `game/src/Saves/SlotCheckpointStore.cs`:
```csharp
using System;
using OniNextgen.Simulation;

namespace OniNextgen.Game.Saves;

/// <summary>
/// The continues of story Play (the ruling "Slots are the checkpoint store"): <see cref="LevelWorldOptions.Checkpoints"/>
/// reads and writes the slot's store, and every <see cref="Put"/> (<c>save_game</c>, on the same tick as in 5a) records
/// the checkpoint in the slot (reached, last, written at the <paramref name="clock"/>'s time) and raises
/// <see cref="Changed"/>, on which the game writes the slot's file. Pure C# (no Godot types) so the tests can compile it.
/// </summary>
public sealed class SlotCheckpointStore(SaveSlot slot, Func<DateTimeOffset> clock) : ICheckpointStore
{
    public SaveSlot Slot { get; } = slot;

    /// <summary>Raised once per stored continue, after the slot has recorded it.</summary>
    public event Action<SaveSlot>? Changed;

    public Checkpoint? Get(int level, int savePoint) => Slot.Checkpoints.Get(level, savePoint);

    public void Put(Checkpoint checkpoint)
    {
        Slot.Record(checkpoint, clock());
        Changed?.Invoke(Slot);
    }

    public int? Latest(int level) => Slot.Checkpoints.Latest(level);

    public void Clear(int level) => Slot.Checkpoints.Clear(level);
}
```

- [ ] **Step 5: The migration and the files**

Create `game/src/Saves/SlotMigration.cs`:
```csharp
using System;
using System.Linq;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;

namespace OniNextgen.Game.Saves;

/// <summary>
/// The 5a continue file becomes save slot 1 (the ruling "Migration", spec Done-when 3): difficulty Normal; reached =
/// every stored save point plus the start of each level stored; last = the latest save point of the stored level that
/// comes last in <see cref="LevelOrder.Numbers"/>; created and written = the legacy file's time; no play time. Continues
/// naming a level or save point a slot cannot hold are left out. <see cref="SaveSlotFiles.LoadAll"/> runs it once per
/// data set (the <see cref="MarkerName"/> file) and never changes the legacy file. Pure C# (no Godot types).
/// </summary>
public static class SlotMigration
{
    /// <summary>The file in <see cref="SaveSlotFiles.Folder"/> that says the migration has run.</summary>
    public const string MarkerName = "migrated";

    /// <summary>Slot 1 made of <paramref name="legacy"/>'s continues; null when it holds none a slot can keep.</summary>
    public static SaveSlot? FromLegacy(JsonCheckpointStore legacy, DateTimeOffset fileTime)
    {
        var stored = legacy.All.Where(c => SlotJson.IsValid(c.Level, c.SavePoint)).ToList();
        if (stored.Count == 0) return null;
        var slot = SaveSlot.New(1, Difficulty.Normal, fileTime);
        foreach (var checkpoint in stored)
        {
            slot.Checkpoints.Put(checkpoint);
            slot.MarkReached(checkpoint.Level, checkpoint.SavePoint);
        }
        foreach (var (level, point) in legacy.LatestByLevel)
            if (SlotJson.IsValid(level, point) && slot.Checkpoints.Get(level, point) is not null) slot.Checkpoints.SetLatest(level, point);
        int furthest = stored.Select(c => c.Level).MaxBy(SaveSlot.Order);
        slot.Last = new SavePointRef(furthest, slot.Checkpoints.Latest(furthest) ?? 0);
        return slot;
    }
}
```

Create `game/src/Saves/SaveSlotFiles.cs`:
```csharp
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using OniNextgen.Formats.Container;
using OniNextgen.Simulation;

namespace OniNextgen.Game.Saves;

/// <summary>
/// The slot files of a data set (the rulings "Slot file", "Damaged slots", "Migration"): <c>&lt;root&gt;/saves-ae/</c> or
/// <c>saves-vanilla/</c> holds <c>slot-1.json</c> … <c>slot-3.json</c>, each written atomically (a temporary file moved
/// over the old one, as 5a's continue file); <c>&lt;root&gt;</c> is the game's user folder or <c>--save-root</c>. A file
/// that does not read is a damaged slot: it is never written over until <see cref="SetAsideDamaged"/> has renamed it
/// <c>slot-N.damaged-&lt;stamp&gt;.json</c>. Pure System.IO (no Godot types) so the tests can compile it.
/// </summary>
public sealed class SaveSlotFiles(string root, DataEdition edition, Action<string> warn)
{
    public string Folder { get; } = Path.Combine(root, edition == DataEdition.AnniversaryEdition ? "saves-ae" : "saves-vanilla");

    /// <summary>The data set's 5a continue file (<see cref="JsonCheckpointStore.FileName"/>), migrated into slot 1 once.</summary>
    public string LegacyPath { get; } = Path.Combine(root, JsonCheckpointStore.FileName(edition));

    public string PathOf(int number) => Path.Combine(Folder, $"slot-{number}.json");

    /// <summary>
    /// The three slots: temporary files left by an interrupted write are deleted, the legacy file is migrated into slot 1
    /// the first time (<see cref="SlotMigration"/>), then each slot file is read (missing = empty, unreadable = damaged,
    /// with a warning). <paramref name="now"/> is written into the migration marker.
    /// </summary>
    public SaveSlots LoadAll(DateTimeOffset now)
    {
        Directory.CreateDirectory(Folder);
        foreach (string temp in Directory.GetFiles(Folder, "*.tmp"))
        {
            try
            {
                File.Delete(temp);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                warn($"{temp}: {e.Message}");
            }
        }
        Migrate(now);
        return new SaveSlots(Enumerable.Range(1, SaveSlots.Count).Select(Read).ToList());
    }

    /// <summary>Writes <paramref name="slot"/>'s file atomically.</summary>
    /// <exception cref="InvalidOperationException">The slot holds no game, or its file on disk is damaged and was not set aside.</exception>
    public void Write(SaveSlot slot)
    {
        string text = SlotJson.Write(slot);
        string path = PathOf(slot.Number);
        if (File.Exists(path) && Damage(path) is { } reason)
            throw new InvalidOperationException($"{path} is damaged ({reason}); set it aside before writing slot {slot.Number}");
        Directory.CreateDirectory(Folder);
        string temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temp, text);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    /// <summary>Renames slot <paramref name="number"/>'s file to <c>slot-N.damaged-yyyyMMdd-HHmmss.json</c> (<c>-2</c>, <c>-3</c>… when taken), keeping its bytes.</summary>
    public void SetAsideDamaged(int number, DateTimeOffset now)
    {
        string path = PathOf(number);
        if (!File.Exists(path)) return;
        string stamp = now.ToUniversalTime().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        string aside = Path.Combine(Folder, $"slot-{number}.damaged-{stamp}.json");
        for (int k = 2; File.Exists(aside); k++) aside = Path.Combine(Folder, $"slot-{number}.damaged-{stamp}-{k}.json");
        File.Move(path, aside);
    }

    /// <summary>Deletes slot <paramref name="number"/>'s file (nothing there is no error).</summary>
    public void Delete(int number)
    {
        string path = PathOf(number);
        if (File.Exists(path)) File.Delete(path);
    }

    private SaveSlot Read(int number)
    {
        string path = PathOf(number);
        try
        {
            return File.Exists(path) ? SlotJson.Read(number, File.ReadAllText(path)) : SaveSlot.Empty(number);
        }
        catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException)
        {
            warn($"{path}: damaged: {e.Message}");
            return SaveSlot.Damaged(number, e.Message);
        }
    }

    /// <summary>Why the file at <paramref name="path"/> is not a slot, or null when it reads.</summary>
    private static string? Damage(string path)
    {
        try
        {
            SlotJson.Read(0, File.ReadAllText(path));
            return null;
        }
        catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException)
        {
            return e.Message;
        }
    }

    private void Migrate(DateTimeOffset now)
    {
        string marker = Path.Combine(Folder, SlotMigration.MarkerName);
        if (File.Exists(marker)) return;
        if (File.Exists(LegacyPath) && !File.Exists(PathOf(1)))
        {
            var legacy = JsonCheckpointStore.Load(LegacyPath, warn);
            if (SlotMigration.FromLegacy(legacy, new DateTimeOffset(File.GetLastWriteTimeUtc(LegacyPath), TimeSpan.Zero)) is { } slot) Write(slot);
        }
        File.WriteAllText(marker, $"slots of {LegacyPath} migrated at {SlotJson.Iso(now)}\n");
    }
}
```

- [ ] **Step 6: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~Saves|FullyQualifiedName~CheckpointTests"`
Expected: PASS: 56 passed (28 `SaveSlotTests`, 6 `SlotMigrationTests`, 6 `SaveSlotFilesTests`, the 16 unchanged `CheckpointTests`).

- [ ] **Step 7: Build, run the whole suite and every check**

Run: `dotnet build game/OniNextgen.Game.csproj`, then `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`
Expected: the game builds with 0 errors and 0 warnings; 1505 passed and 215 skipped without the data (1720 tests); 1720 passed with it.

Run: walk, duel, range, script, playthrough and ai checks headless (as in Task 1, Step 10).
Expected: each exits 0 with the same lines as after Task 1 (the continue file's format and every continue the checks
make are unchanged; nothing in the game uses the slots yet).

- [ ] **Step 8: Commit**

```bash
git add src/OniNextgen.Simulation/Level/CheckpointJson.cs src/OniNextgen.Simulation/Level/Checkpoint.cs \
  game/src/Saves/SaveSlot.cs game/src/Saves/SaveSlots.cs game/src/Saves/SlotJson.cs game/src/Saves/SlotCheckpointStore.cs \
  game/src/Saves/SlotMigration.cs game/src/Saves/SaveSlotFiles.cs tests/OniNextgen.Formats.Tests/OniNextgen.Formats.Tests.csproj \
  tests/OniNextgen.Formats.Tests/Saves/SaveSlotTests.cs tests/OniNextgen.Formats.Tests/Saves/SlotMigrationTests.cs \
  tests/OniNextgen.Formats.Tests/Saves/SaveSlotFilesTests.cs
git commit -m "Save slot model: slots, slot JSON, damage, Continue, Load list, slot store, migration, files" \
  -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 5: Difficulty into the level world

`LevelWorldOptions.Difficulty`, the three ONGS columns on `LevelData`, `LevelWorld.Difficulty` and the two health
factors that need no AI (ruling "Difficulty"); `--difficulty` for batch and developer runs.

Measured and ruled while building this task (recorded in the Rulings):
- **Where the factors apply.** The player: `LevelWorld.SpawnPlayer` (her creation at the start and F5's respawn)
  multiplies the class health plus the placement's extra health by `PlayerHealth`. Enemies: `ScriptCharacters` creates
  every scripted character (initially present placements, `ai2_spawn`, `chr_create`); a character whose team regards
  Konoko's as hostile (`Teams.Hostile(team, Teams.Konoko)`: the Syndicate) gets `EnemyHealth` on its health including
  the placement's extra health. Friends (TCTF), neutrals and the sparring partners of the duel and range checks (made by
  Play, not by the scripts) are untouched. `restore_game`'s existing scaling (health × current maximum / saved
  maximum) then measures a continue against the scaled maximum: 150 of 200 saved on Normal restores to 195 of 260 on Easy.
- **Rounding:** `DifficultyRules.ScaleHealth` rounds half away from zero in double precision, never below 1, and a factor
  of exactly 1 returns the health unchanged (so Normal changes nothing at all, also a health of 0).
- **Measured:** the synthetic stick-figure class has 200 health (Easy player 260, Hard Syndicate 250, with 40 extra
  health 300); on level 1 of both sets the player's health on Easy is `ScaleHealth(normal, 1.3)` and a Syndicate
  placement's on Hard `ScaleHealth(normal, 1.25)`.
- **Interface additions:** `static bool DifficultyRules.IsEnemy(int team)`; `DifficultyRules` lives in its own file
  `src/OniNextgen.Simulation/Level/DifficultyRules.cs`; the `play:` line Main prints gains the difficulty
  (`play: level 1 at save point 0, Normal`); `LevelWorlds.Data` (tests) gains `difficultyColumns`.

**Files:**
- Create: `src/OniNextgen.Simulation/Level/DifficultyRules.cs`
- Modify: `src/OniNextgen.Simulation/Level/LevelWorld.cs` (`LevelWorldOptions.Difficulty`, `LevelWorld.Difficulty`, the player's health), `src/OniNextgen.Simulation/Level/LevelData.cs` (`DifficultyColumns`; the loader keeps all three columns), `src/OniNextgen.Simulation/Level/ScriptCharacters.cs` (enemy health at creation), `game/src/ViewerArgs.cs` (`Difficulty`), `game/src/Main.cs` (passes it in `StartPlay`), `tests/OniNextgen.Formats.Tests/Support/LevelWorlds.cs` (difficulty columns parameter)
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/DifficultyTests.cs`, `tests/OniNextgen.Formats.Tests/RealDataTests/DifficultyRealDataTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs`

**Interfaces:**
- Consumes: 5b-1 `Difficulty`, `DifficultyFactors` (`PlayerHealth`, `EnemyHealth`, `Normal`), `DifficultySettings.Read`, `LevelData.Difficulty`; `LevelWorld.SpawnPlayer`, `ScriptCharacters.Create` (placements: initial, `ai2_spawn`; legacy setups: `chr_create`), `CombatWorld.Spawn(…, int? health, …)`, `Teams.Hostile`, `Teams.Konoko`, `LevelFlow`'s `restore_game` health scaling, `LevelWorld.StateHash`, `ScriptLog.Report`; tests: `SpawnTests.Placement`, `CheckpointTests.Pistols`/`Sounds()`/`GameSounds()`.
- Produces: `Difficulty LevelWorldOptions.Difficulty { get; init; } = Difficulty.Normal`; `IReadOnlyDictionary<Difficulty, DifficultyFactors> LevelData.DifficultyColumns` (default `{ Normal: DifficultyFactors.Normal }`; 5b-1's `LevelData.Difficulty` stays the Normal column); `DifficultyFactors LevelWorld.Difficulty` (the chosen column; a missing one → Normal with one warning in the world's log); `static class DifficultyRules` with `static int ScaleHealth(int health, float factor)` (rounded half away from zero, at least 1; factor 1 = unchanged) and `static bool IsEnemy(int team)`; `Difficulty? ViewerArgs.Difficulty` (`--difficulty=easy|normal|hard`, case-insensitive; anything else is ignored).

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/DifficultyTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using F = OniNextgen.Formats.Templates.CharacterFlags;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// The difficulty of a level world (milestone 6 Task 5, R-Difficulty): the chosen ONGS column, and the two factors that
/// need no AI — the player's health when she is created and the health of characters hostile to her when they are.
/// </summary>
public class DifficultyTests
{
    /// <summary>The three columns as ai.md §4.5 gives them (synthetic copies of the data's values).</summary>
    internal static readonly IReadOnlyDictionary<Difficulty, DifficultyFactors> Columns = new Dictionary<Difficulty, DifficultyFactors>
    {
        [Difficulty.Easy] = new(0.7f, 0.6f, 0.8f, 1.2f, 1, 1.3f),
        [Difficulty.Normal] = DifficultyFactors.Normal,
        [Difficulty.Hard] = new(1.4f, 1.3f, 1.5f, 0.6f, 1.25f, 1),
    };

    private static CharacterPlacement Npc(uint id, string name, CharacterTeam team, float x, int extraHealth = 0) =>
        SpawnTests.Placement(id, name, F.None, x, extraHealth, team) with { Scripts = CharacterScripts.None };

    /// <summary>Konoko, a Syndicate guard, a TCTF officer, a neutral and a Syndicate guard placed with 40 extra health, all present at the start.</summary>
    private static LevelData Crowd(IReadOnlyDictionary<Difficulty, DifficultyFactors>? columns = null) =>
        LevelWorlds.Data(new[] { "func void main(void)\n{\n}" },
            placements: new[]
            {
                LevelWorlds.Player(), Npc(2, "guard", CharacterTeam.Syndicate, -40), Npc(3, "officer", CharacterTeam.TCTF, 0),
                Npc(4, "civilian", CharacterTeam.Neutral, 40), Npc(5, "elite", CharacterTeam.Syndicate, 80, extraHealth: 40),
            },
            difficultyColumns: columns ?? Columns);

    private static LevelWorld Started(LevelData data, LevelWorldOptions options)
    {
        var world = LevelWorlds.World(data, options);
        world.Start();
        return world;
    }

    private static Fighter Named(LevelWorld world, string name) => world.Combat.Fighters.Single(f => world.NameOf(f) == name);

    /// <summary>
    /// <see cref="CheckpointTests"/>' retry level with a difficulty: Konoko and four Syndicate guards; main saves point 1
    /// at tick 30 (from point 0) or restores it, then sets the second guard on her and trips an alarm.
    /// </summary>
    private static LevelData RetryLevel()
    {
        var guards = new[] { -60f, -20f, 20f, 60f }.Select((x, i) => Npc((uint)(2 + i), $"guard{i}", CharacterTeam.Syndicate, x) with
        {
            Flags = F.NotInitiallyPresent, FacingDegrees = 0, AlarmGroups = i == 3 ? 2u : 0u,
        }).ToList();
        string spawns = string.Concat(guards.Select(g => $"ai2_spawn {g.Name}\n"));
        string bsl = "func void main(void)\n{\n" + spawns +
                     "if (save_point eq 1)\n{\nrestore_game\n}\nif (save_point eq 0)\n{\nsleep 30\nsave_game 1 autosave\n}\n" +
                     "sleep 5\nai2_attack guard1 0\nai2_tripalarm 1\n}";
        return LevelWorlds.Data(new[] { bsl }, placements: new[] { LevelWorlds.Player() }.Concat(guards).ToList(),
            armory: CheckpointTests.Pistols, sounds: CheckpointTests.Sounds(), gameSounds: CheckpointTests.GameSounds(),
            difficultyColumns: Columns);
    }

    [Fact]
    public void Normal_changes_nothing_and_keeps_the_state_hash()
    {
        var plain = Started(RetryLevel(), new LevelWorldOptions());
        var normal = Started(RetryLevel(), new LevelWorldOptions { Difficulty = Difficulty.Normal });
        Assert.Equal(DifficultyFactors.Normal, normal.Difficulty);
        Assert.Equal(Difficulty.Normal, new LevelWorldOptions().Difficulty);
        for (int i = 0; i < 600; i++)
        {
            plain.Step();
            normal.Step();
            Assert.Equal(plain.StateHash(), normal.StateHash());
        }
        Assert.Equal(plain.Combat.Fighters.Select(f => f.MaxHealth), normal.Combat.Fighters.Select(f => f.MaxHealth));
        Assert.Equal(5, normal.Combat.Fighters.Count);
    }

    [Fact]
    public void Easy_scales_the_players_health_by_its_factor()
    {
        var normal = Started(Crowd(), new LevelWorldOptions());
        var easy = Started(Crowd(), new LevelWorldOptions { Difficulty = Difficulty.Easy });
        Assert.Equal(200, normal.Player!.MaxHealth);
        Assert.Equal(260, easy.Player!.MaxHealth);
        Assert.Equal(260, easy.Player.Health);
        Assert.Equal(Columns[Difficulty.Easy], easy.Difficulty);
        // Easy's enemy factor is 1: the others keep their health.
        Assert.Equal(Named(normal, "guard").MaxHealth, Named(easy, "guard").MaxHealth);
        // F5's respawn makes her again at the scaled health.
        Assert.Equal(260, easy.RespawnPlayer()!.MaxHealth);
    }

    [Fact]
    public void Hard_scales_hostile_characters_health_not_friends_or_neutrals()
    {
        var normal = Started(Crowd(), new LevelWorldOptions());
        var hard = Started(Crowd(), new LevelWorldOptions { Difficulty = Difficulty.Hard });
        Assert.Equal(200, Named(normal, "guard").MaxHealth);
        Assert.Equal(250, Named(hard, "guard").MaxHealth);
        Assert.Equal(250, Named(hard, "guard").Health);
        Assert.Equal(300, Named(hard, "elite").MaxHealth);   // (200 + 40) × 1.25: the placement's extra health is scaled too
        Assert.Equal(Named(normal, "officer").MaxHealth, Named(hard, "officer").MaxHealth);
        Assert.Equal(Named(normal, "civilian").MaxHealth, Named(hard, "civilian").MaxHealth);
        Assert.Equal(200, hard.Player!.MaxHealth);   // Hard's player factor is 1
        // A character the scripts spawn later is scaled when it is created.
        var later = LevelWorlds.Data(new[] { "func void main(void)\n{\nsleep 2\nai2_spawn late\n}" },
            placements: new[] { LevelWorlds.Player(), Npc(6, "late", CharacterTeam.Syndicate, 0) with { Flags = F.NotInitiallyPresent } },
            difficultyColumns: Columns);
        var world = Started(later, new LevelWorldOptions { Difficulty = Difficulty.Hard });
        for (int i = 0; i < 5; i++) world.Step();
        Assert.Equal(250, Named(world, "late").MaxHealth);
    }

    [Fact]
    public void Restore_game_on_easy_restores_the_saved_health_against_the_scaled_maximum()
    {
        // The continue was saved on Normal at 150 of 200: on Easy (maximum 260) restore_game's existing scaling gives 195.
        var store = new MemoryCheckpointStore();
        store.Put(new Checkpoint(1, 2, new Vector3(30, 0, 40), 0, 150, 200, 0, 0, 0, 0, 0, 0, false, 0, Array.Empty<WeaponSlot>(), false));
        var data = LevelWorlds.Data(new[] { "func void main(void)\n{\nrestore_game\n}" }, difficultyColumns: Columns);
        var world = Started(data, new LevelWorldOptions { SavePoint = 2, Checkpoints = store, Difficulty = Difficulty.Easy });
        Assert.Equal(260, world.Player!.MaxHealth);
        Assert.Equal(195, world.Player.Health);
        // A continue saved on Easy at full health comes back at full health.
        store.Put(store.Get(1, 2)! with { Health = 260, MaxHealth = 260 });
        var again = Started(LevelWorlds.Data(new[] { "func void main(void)\n{\nrestore_game\n}" }, difficultyColumns: Columns),
            new LevelWorldOptions { SavePoint = 2, Checkpoints = store, Difficulty = Difficulty.Easy });
        Assert.Equal(260, again.Player!.Health);
    }

    [Fact]
    public void Missing_column_falls_back_to_normal_with_one_warning()
    {
        var onlyNormal = new Dictionary<Difficulty, DifficultyFactors> { [Difficulty.Normal] = DifficultyFactors.Normal };
        var world = Started(Crowd(onlyNormal), new LevelWorldOptions { Difficulty = Difficulty.Hard });
        Assert.Equal(DifficultyFactors.Normal, world.Difficulty);
        Assert.Equal(200, Named(world, "guard").MaxHealth);
        for (int i = 0; i < 10; i++) world.Step();
        var warnings = world.Log.Diagnostics.Where(d => d.Severity == BslSeverity.Warning && d.Message.Contains("difficulty")).ToList();
        Assert.Single(warnings);
        Assert.Contains("Hard", warnings[0].Message);
        // The default data (no columns read) holds Normal only.
        Assert.Equal(new[] { Difficulty.Normal }, LevelWorlds.Data().DifficultyColumns.Keys);
    }

    [Fact]
    public void Retry_on_hard_equals_a_fresh_hard_load()
    {
        // The 5a retry contract with a difficulty: a retry from save point 1 and a fresh load from a copy of the store,
        // both on Hard, stay hash-equal tick for tick.
        var store = new JsonCheckpointStore();
        var first = Started(RetryLevel(), new LevelWorldOptions { Checkpoints = store, Difficulty = Difficulty.Hard });
        first.Scripts.Execute("chr_invincible 0 1");
        for (int i = 0; i < 40; i++) first.Step();
        Assert.Equal(1, store.Latest(1));
        Assert.All(first.Combat.Fighters.Where(f => f != first.Player), f => Assert.Equal(250, f.MaxHealth));
        var retry = Started(RetryLevel(), new LevelWorldOptions { SavePoint = 1, Checkpoints = store, Difficulty = Difficulty.Hard });
        var fresh = Started(RetryLevel(), new LevelWorldOptions
        {
            SavePoint = 1, Checkpoints = JsonCheckpointStore.Parse(store.ToJson()), Difficulty = Difficulty.Hard,
        });
        Assert.Equal(fresh.StateHash(), retry.StateHash());
        for (int i = 0; i < 400; i++)
        {
            first.Step();
            retry.Step();
            fresh.Step();
            Assert.Equal(fresh.StateHash(), retry.StateHash());
        }
        Assert.Equal(0, retry.Log.Errors);
        // Normal from the same store is another world (the guards' health differs).
        var onNormal = Started(RetryLevel(), new LevelWorldOptions { SavePoint = 1, Checkpoints = store });
        onNormal.Step();
        retry.Step();
        Assert.NotEqual(onNormal.Combat.Fighters.Select(f => f.MaxHealth), retry.Combat.Fighters.Select(f => f.MaxHealth));
    }

    [Theory]
    [InlineData(200, 1.3f, 260)]
    [InlineData(200, 1.25f, 250)]
    [InlineData(3, 0.5f, 2)]      // 1.5 rounds away from zero
    [InlineData(5, 0.5f, 3)]      // 2.5 rounds away from zero
    [InlineData(1, 0.1f, 1)]      // never 0
    [InlineData(2, 0f, 1)]
    [InlineData(137, 1f, 137)]
    public void Scale_health_rounds_and_never_reaches_zero(int health, float factor, int expected)
    {
        Assert.Equal(expected, DifficultyRules.ScaleHealth(health, factor));
    }
}
```

Create `tests/OniNextgen.Formats.Tests/RealDataTests/DifficultyRealDataTests.cs`:
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The three ONGS difficulty columns reach the level data and the level world (milestone 6 Task 5; ai.md §4.5), both data sets.</summary>
public class DifficultyRealDataTests
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Three_columns_match_ai_md()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data), new LevelDataOptions(Scripts: false));
            Assert.Equal(new DifficultyFactors(0.7f, 0.6f, 0.8f, 1.2f, 1, 1.3f), level.DifficultyColumns[Difficulty.Easy]);
            Assert.Equal(DifficultyFactors.Normal, level.DifficultyColumns[Difficulty.Normal]);
            Assert.Equal(new DifficultyFactors(1.4f, 1.3f, 1.5f, 0.6f, 1.25f, 1), level.DifficultyColumns[Difficulty.Hard]);
            Assert.Equal(DifficultyFactors.Normal, level.Difficulty);   // 5b-1's property stays the Normal column
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_player_health_on_easy_is_scaled()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data), new LevelDataOptions(Scripts: false));
            var health = new Dictionary<Difficulty, (int Player, int Enemy)>();
            string enemy = level.Placements.First(p => !p.IsPlayer && p.Team == CharacterTeam.Syndicate).Name;
            foreach (var difficulty in Enum.GetValues<Difficulty>())
            {
                var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
                var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { Scripts = false, Difficulty = difficulty });
                world.Start();
                var spawned = world.Characters.Spawn(enemy, force: true)!;
                health[difficulty] = (world.Player!.MaxHealth, spawned.Fighter.MaxHealth);
                Assert.Equal(world.Player.MaxHealth, world.Player.Health);
            }
            Assert.True(health[Difficulty.Normal].Player > 0, set);
            Assert.Equal(DifficultyRules.ScaleHealth(health[Difficulty.Normal].Player, 1.3f), health[Difficulty.Easy].Player);
            Assert.Equal(health[Difficulty.Normal].Player, health[Difficulty.Hard].Player);
            Assert.Equal(health[Difficulty.Normal].Enemy, health[Difficulty.Easy].Enemy);
            Assert.Equal(DifficultyRules.ScaleHealth(health[Difficulty.Normal].Enemy, 1.25f), health[Difficulty.Hard].Enemy);
        }
    }
}
```

In `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs`, add as the first line:
```csharp
using OniNextgen.Formats.Templates;
```

and add before the class's closing brace:
```csharp

    [Theory]
    [InlineData("--difficulty=easy", Difficulty.Easy)]
    [InlineData("--difficulty=Normal", Difficulty.Normal)]
    [InlineData("--difficulty=HARD", Difficulty.Hard)]
    [InlineData("--difficulty=nightmare", null)]
    [InlineData("--difficulty=1", null)]
    [InlineData("--difficulty=", null)]
    public void Difficulty_flag_parses_and_rejects_unknown_names(string arg, Difficulty? expected)
    {
        var args = ViewerArgs.Parse(new[] { arg });
        Assert.Equal(expected, args.Difficulty);
        Assert.False(args.Batch);
        Assert.Null(ViewerArgs.Parse(Array.Empty<string>()).Difficulty);
    }
```

In `tests/OniNextgen.Formats.Tests/Support/LevelWorlds.cs`, replace:
```csharp
    /// <paramref name="combatProfiles"/> the CMBT profiles by id (default none).
    /// </summary>
```
with:
```csharp
    /// <paramref name="combatProfiles"/> the CMBT profiles by id (default none); <paramref name="difficultyColumns"/> the
    /// ONGS difficulty columns (default: Normal only, as <see cref="LevelData.DifficultyColumns"/>).
    /// </summary>
```
replace:
```csharp
        IReadOnlyDictionary<string, FighterSetup>? setups = null, IReadOnlyDictionary<int, CombatProfile>? combatProfiles = null)
    {
```
with:
```csharp
        IReadOnlyDictionary<string, FighterSetup>? setups = null, IReadOnlyDictionary<int, CombatProfile>? combatProfiles = null,
        IReadOnlyDictionary<Difficulty, DifficultyFactors>? difficultyColumns = null)
    {
```
and replace:
```csharp
            CombatProfiles = combatProfiles ?? new Dictionary<int, CombatProfile>(),
        };
```
with:
```csharp
            CombatProfiles = combatProfiles ?? new Dictionary<int, CombatProfile>(),
            DifficultyColumns = difficultyColumns ?? new Dictionary<Difficulty, DifficultyFactors> { [Difficulty.Normal] = DifficultyFactors.Normal },
        };
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~DifficultyTests|FullyQualifiedName~ViewerArgsTests"`
Expected: FAIL: the build stops with errors such as `error CS0117: 'LevelData' does not contain a definition for 'DifficultyColumns'` and `error CS0103: The name 'DifficultyRules' does not exist in the current context`.

- [ ] **Step 3: The columns, the world's difficulty and the two health factors**

Create `src/OniNextgen.Simulation/Level/DifficultyRules.cs`:
```csharp
namespace OniNextgen.Simulation;

/// <summary>
/// R-Difficulty, the factors milestone 6 applies (the AI factors come with 5b): the player's health is multiplied by
/// <see cref="Formats.Templates.DifficultyFactors.PlayerHealth"/> when she is created, a character hostile to her
/// (<see cref="Teams.Hostile"/> from its team towards Konoko's) by <see cref="Formats.Templates.DifficultyFactors.EnemyHealth"/>
/// when it is created; <c>restore_game</c>'s existing scaling then measures a continue against the scaled maximum.
/// </summary>
public static class DifficultyRules
{
    /// <summary><paramref name="health"/> × <paramref name="factor"/>, rounded half away from zero, at least 1; a factor of 1 changes nothing.</summary>
    public static int ScaleHealth(int health, float factor) =>
        factor == 1 ? health : Math.Max(1, (int)Math.Round(health * (double)factor, MidpointRounding.AwayFromZero));

    /// <summary>Whether a character of <paramref name="team"/> gets the enemy health factor.</summary>
    public static bool IsEnemy(int team) => Teams.Hostile(team, Teams.Konoko);
}
```

In `src/OniNextgen.Simulation/Level/LevelData.cs`, replace:
```csharp
    public DifficultyFactors Difficulty { get; init; } = DifficultyFactors.Normal;
```
with:
```csharp
    public DifficultyFactors Difficulty { get; init; } = DifficultyFactors.Normal;

    /// <summary>
    /// The three ONGS difficulty columns (milestone 6, R-Difficulty): what <see cref="LevelWorldOptions.Difficulty"/>
    /// chooses from (<see cref="LevelWorld.Difficulty"/>); Normal only when level0 has no readable settings.
    /// </summary>
    public IReadOnlyDictionary<Formats.Templates.Difficulty, DifficultyFactors> DifficultyColumns { get; init; } =
        new Dictionary<Formats.Templates.Difficulty, DifficultyFactors> { [Formats.Templates.Difficulty.Normal] = DifficultyFactors.Normal };
```
replace:
```csharp
        DifficultyFactors difficulty;
        using (var files
```
with:
```csharp
        IReadOnlyDictionary<Difficulty, DifficultyFactors> difficulty;
        using (var files
```
replace:
```csharp
            Difficulty = difficulty,
        };
```
with:
```csharp
            Difficulty = difficulty[Difficulty.Normal],
            DifficultyColumns = difficulty,
        };
```
replace:
```csharp
    /// The CMBT profiles and the Normal difficulty factors of level0. Lenient unless strict: a list or settings block
    /// that fails to decode leaves no profiles (every id then gets the built-in settings) or the Normal factors of 1.
    /// </summary>
    private static (IReadOnlyDictionary<int, CombatProfile>, DifficultyFactors) LoadAiSettings(InstanceFile level0, LoadOptions load)
```
with:
```csharp
    /// The CMBT profiles and the three difficulty columns of level0. Lenient unless strict: a list or settings block
    /// that fails to decode leaves no profiles (every id then gets the built-in settings) or the Normal factors of 1 alone.
    /// </summary>
    private static (IReadOnlyDictionary<int, CombatProfile>, IReadOnlyDictionary<Difficulty, DifficultyFactors>) LoadAiSettings(
        InstanceFile level0, LoadOptions load)
```
and replace:
```csharp
        var difficulty = DifficultyFactors.Normal;
        if (level0.TryFind(GameSettingsSounds.InstanceName, out _))
        {
            try
            {
                difficulty = DifficultySettings.Read(level0)[Formats.Templates.Difficulty.Normal];
```
with:
```csharp
        IReadOnlyDictionary<Difficulty, DifficultyFactors> difficulty =
            new Dictionary<Difficulty, DifficultyFactors> { [Difficulty.Normal] = DifficultyFactors.Normal };
        if (level0.TryFind(GameSettingsSounds.InstanceName, out _))
        {
            try
            {
                difficulty = DifficultySettings.Read(level0);
```

In `src/OniNextgen.Simulation/Level/LevelWorld.cs`, replace:
```csharp
    public ICheckpointStore Checkpoints { get; init; } = new MemoryCheckpointStore();
}
```
with:
```csharp
    public ICheckpointStore Checkpoints { get; init; } = new MemoryCheckpointStore();

    /// <summary>
    /// The difficulty column the world plays at (milestone 6, R-Difficulty; the save slot's, or <c>--difficulty</c>):
    /// <see cref="LevelWorld.Difficulty"/> holds its factors.
    /// </summary>
    public Difficulty Difficulty { get; init; } = Difficulty.Normal;
}
```
replace:
```csharp
        Log = new ScriptLog { Tracing = options.Trace };
```
with:
```csharp
        Log = new ScriptLog { Tracing = options.Trace };
        if (data.DifficultyColumns.TryGetValue(options.Difficulty, out var factors)) Difficulty = factors;
        else
        {
            Difficulty = data.DifficultyColumns.GetValueOrDefault(Formats.Templates.Difficulty.Normal, DifficultyFactors.Normal);
            Log.Report(new BslDiagnostic(BslSeverity.Warning, new SourcePos("difficulty", 0),
                $"difficulty {options.Difficulty} is not in the level's settings; playing at Normal"));
        }
```
replace:
```csharp
    public LevelData Data { get; }
    public LevelWorldOptions Options { get; }
```
with:
```csharp
    public LevelData Data { get; }
    public LevelWorldOptions Options { get; }

    /// <summary>
    /// The factors of <see cref="LevelWorldOptions.Difficulty"/> (R-Difficulty): the column of <see cref="LevelData.DifficultyColumns"/>,
    /// or Normal's with one warning when the data lacks it. Every reader of a difficulty factor reads it here.
    /// </summary>
    public DifficultyFactors Difficulty { get; }
```
and replace:
```csharp
            setup.Stats.Health + placement.AdditionalHealth, SpawnSearch);
```
with:
```csharp
            DifficultyRules.ScaleHealth(setup.Stats.Health + placement.AdditionalHealth, Difficulty.PlayerHealth), SpawnSearch);
```

In `src/OniNextgen.Simulation/Level/ScriptCharacters.cs`, replace:
```csharp
            fighterSetup.Stats.Health, LevelWorld.SpawnSearch);
```
with:
```csharp
            EnemyHealth((int)setup.Team, fighterSetup.Stats.Health), LevelWorld.SpawnSearch);
```
replace:
```csharp
            (int)placement.Team, Math.Max(1, setup.Stats.Health + placement.AdditionalHealth), LevelWorld.SpawnSearch);
```
with:
```csharp
            (int)placement.Team, EnemyHealth((int)placement.Team, Math.Max(1, setup.Stats.Health + placement.AdditionalHealth)), LevelWorld.SpawnSearch);
```
and replace:
```csharp
    private ScriptCharacter Add(Fighter fighter, string name,
```
with:
```csharp
    /// <summary>R-Difficulty: a character hostile to the player is created with the enemy health factor.</summary>
    private int EnemyHealth(int team, int health) =>
        DifficultyRules.IsEnemy(team) ? DifficultyRules.ScaleHealth(health, _world.Difficulty.EnemyHealth) : health;

    private ScriptCharacter Add(Fighter fighter, string name,
```

- [ ] **Step 4: `--difficulty` for batch and developer runs**

In `game/src/ViewerArgs.cs`, replace:
```csharp
using System.Globalization;

namespace
```
with:
```csharp
using System.Globalization;
using OniNextgen.Formats.Templates;

namespace
```
replace:
```csharp
/// flag start directly as before (BootFlow).
```
with:
```csharp
/// flag start directly as before (BootFlow). --difficulty=easy|normal|hard plays a --level run (and every batch run) at
/// that difficulty (default Normal; a game from the menus plays at its save slot's).
```
replace:
```csharp
    bool ShowNavGrid = false, string? Language = null, string? Menu = null, bool Dev = false)
```
with:
```csharp
    bool ShowNavGrid = false, string? Language = null, string? Menu = null, bool Dev = false, Difficulty? Difficulty = null)
```
replace:
```csharp
        string? range = null, weapon = null, partnerWeapon = null, playthrough = null, language = null, menu = null;
```
with:
```csharp
        string? range = null, weapon = null, partnerWeapon = null, playthrough = null, language = null, menu = null;
        Difficulty? difficulty = null;
```
replace:
```csharp
                menu = arg["--menu=".Length..];
```
with:
```csharp
                menu = arg["--menu=".Length..];
            else if (arg.StartsWith("--difficulty=", StringComparison.Ordinal))
                difficulty = arg["--difficulty=".Length..].ToLowerInvariant() switch
                {
                    "easy" => Formats.Templates.Difficulty.Easy,
                    "normal" => Formats.Templates.Difficulty.Normal,
                    "hard" => Formats.Templates.Difficulty.Hard,
                    _ => null,
                };
```
and replace:
```csharp
            aiDebug, navGrid, language, menu, dev);
```
with:
```csharp
            aiDebug, navGrid, language, menu, dev, difficulty);
```

In `game/src/Main.cs`, replace:
```csharp
            AutoReload = _settings.AutoReload,
```
with:
```csharp
            AutoReload = _settings.AutoReload,
            // R-Difficulty (milestone 6): --difficulty, else Normal.
            Difficulty = _args.Difficulty ?? Difficulty.Normal,
```
and replace:
```csharp
        GD.Print($"play: level {data.Number} at save point {savePoint}" +
```
with:
```csharp
        GD.Print($"play: level {data.Number} at save point {savePoint}, {options.Difficulty}" +
```

- [ ] **Step 5: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~DifficultyTests|FullyQualifiedName~ViewerArgsTests"`
Expected: PASS: 55 passed (13 `DifficultyTests`, 42 `ViewerArgsTests`).

Run: `dotnet test --filter "FullyQualifiedName~DifficultyRealDataTests|FullyQualifiedName~AiDataRealDataTests"`
Expected: PASS: 17 passed (2 `DifficultyRealDataTests` on both sets, the 15 `AiDataRealDataTests` unchanged).

- [ ] **Step 6: Build, run the whole suite and every check**

Run: `dotnet build game/OniNextgen.Game.csproj`, then `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`
Expected: the game builds with 0 errors and 0 warnings; 1524 passed and 217 skipped without the data (1741 tests); 1741 passed with it.

Run: walk, duel, range, script, playthrough and ai checks headless (as in Task 1, Step 10).
Expected: each exits 0 with the same lines as after Task 1 (every check plays at Normal: the same ticks, health and
hashes; the script check's 28 lines keep their hashes).

Run (a developer run at a chosen difficulty, headless):
```bash
for d in easy hard; do
  ONI_DATA="$ONI_DATA_AE" godot-mono --headless --path game -- --level=1 --play --difficulty=$d --exit-after-load 2>&1 | grep "^play: level"
done
```
Expected: `play: level 1 at save point 0, Easy`, then `play: level 1 at save point 0, Hard`.

- [ ] **Step 7: Commit**

```bash
git add src/OniNextgen.Simulation/Level/DifficultyRules.cs src/OniNextgen.Simulation/Level/LevelWorld.cs \
  src/OniNextgen.Simulation/Level/LevelData.cs src/OniNextgen.Simulation/Level/ScriptCharacters.cs game/src/ViewerArgs.cs \
  game/src/Main.cs tests/OniNextgen.Formats.Tests/Support/LevelWorlds.cs tests/OniNextgen.Formats.Tests/Simulation/DifficultyTests.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/DifficultyRealDataTests.cs tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs
git commit -m "Difficulty into the level world: three ONGS columns, LevelWorld.Difficulty, player and enemy health, --difficulty" \
  -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 6: Slots in the game: New Game, Continue, Load, delete

Wires Task 4's model into `Main` and the menus (rulings "Slots are the checkpoint store" to "Slot updates beyond save
points"): per data set `SaveSlotFiles` (migration on the first read), the `PlaySession`, story Play with the slot's
`SlotCheckpointStore` and difficulty, slot writes on the save tick and on a won level, Continue, the slot list (New
Game and Load, with Delete), the difficulty choice and the Load list with their confirmations, and `--save-root`,
`--slot`, `--unlock-all`. Task 3's in-memory continues of a menu game (`_menuCheckpoints`) are replaced by the
session's slot store; nothing writes `checkpoints-<set>.json` any more.

Measured and ruled while building this task (recorded in the Rulings):
- **Screens.** New Game is two screens: the slot list (`SlotScreen` with `SlotPurpose.NewGame`: every slot can be chosen;
  a used one asks "Overwrite this slot?", a damaged one "Replace the damaged slot?" before going on) and then the
  difficulty for that slot (`NewGameScreen(int slot)`: Easy, Normal focused, Hard, the focused one described; nothing
  is written before a difficulty is chosen, Back returns to the slots). Load is the same slot list
  (`SlotPurpose.Load`: only slots with a game can be chosen) → the slot's levels (`LoadScreen`, our level titles, the
  number of save points, a level the data lacks greyed out "Not in this data set") → that level's save points ("Level
  start", "Save point K"). Each used or damaged slot row has a Delete button (column 1 of its row; Right from the row
  reaches it) that asks "Delete this slot?" first. Every screen has a Back button for the mouse; Esc / pad B go back too.
- **Text.** `SlotText` (in `SlotScreen.cs`) makes every slot word from our table: a row reads "Slot 2: Warehouse, Save
  point 4" with "Hard · 0 h 12 min · 2026-10-24 11:05" at the right (local time), "Slot 3: damaged" / "The file cannot be
  read", "Slot 1: empty"; Continue's line under the main menu panel reads "Slot 2: Warehouse, Save point 4 · Hard · 0 h
  12 min". Our level titles (`level.N.title`) for the 14 levels of `LevelOrder` (both data sets have all 14; the
  Load list greys out a level only when a slot names one the data lacks): Warehouse, Assembly line, Research wing,
  Airfield, Cargo hangars, Headquarters, Generating station, Reactor halls, Government tower, Above the city, Dreamscape,
  Mind lab, Headquarters under siege, Fortress (Russian in the table); any other number reads "Level N".
- **The main menu's state.** `MainMenu` and `PauseMenu` need no change: Main computes Continue's line
  (`SlotText.Summary`) and calls `SetAvailable` **before** the menu opens, so an enabled Continue takes the first focus;
  when a slot list closes (its `TreeExiting`), Main sets Continue and Load again (a deleted slot disables them). The
  pause menu's "Restart from last save point" and the death screen's retry already use Main's `ActiveCheckpoints`, which
  is now the session's slot store.
- **Who writes.** Only a story session with a slot (`PlaySession.WritesSlot`): New Game writes the new slot at once
  (level 1's start reached and last); `SlotCheckpointStore.Changed` (the `save_game` tick) and a won level (the next
  level's start reached, written as it loads) write it with the play time counted since the last write
  (`_session.Tick` in `_Process`: real seconds while Play runs, not paused, not loading). Quitting to the menu (pause
  menu, death screen, after the last level) abandons the session: nothing is written. Developer runs (`--level`,
  `--dev`'s picker) keep their continues in memory and never write; `--level=N --play --slot=K` plays slot K's game
  (its continues, so `--from-save` finds them, its difficulty) and writes it like a story game, without the pause menu
  (Esc keeps opening the developer picker). The slots' folder: `--save-root`, else Godot's `user://` in an interactive
  run; a batch run without `--save-root` has three empty slots in memory (nothing read, nothing written). A slot file that
  can not be written (I/O, or damaged on disk) is a warning, never a crash.
- **`--menu` names now built:** `new-game` (the difficulty for slot 1 over the New Game slot list), `slots` (the Load slot
  list), `load` (the Continue slot's levels, else the first slot with a game, over the slot list; a warning and the slot
  list when no slot holds a game), `confirm-delete` (the delete question for slot 1 over the Load slot list: the generic
  question of Task 3 is gone).
- **Interface changes:** `NewGameScreen(int slot)` (the difficulty step only; the slot step and its confirmations are
  `SlotScreen`'s); `SlotScreen` gains `void Update()` and `void AskDelete(int number)`; `LoadScreen(SaveSlot slot,
  IReadOnlyList<LoadEntry> entries, int? level = null)`; `PlaySession` gains `void Abandon()` and `bool Ended`; `static
  class SlotText` (`LevelTitle`, `PointName`, `DifficultyName`, `PlayTime`, `Where`, `Row`, `Summary`). `MainMenu.cs` and
  `PauseMenu.cs` are not modified.

**Files:**
- Create: `game/src/Saves/PlaySession.cs`, `game/src/Menus/NewGameScreen.cs`, `game/src/Menus/SlotScreen.cs`, `game/src/Menus/LoadScreen.cs`
- Modify: `game/src/Main.cs` (slots per data set; session; `StartPlay` gets the store and difficulty from the session; slot writes on `Changed` and on a won level; Continue, New Game, Load, delete; the `--menu` slot screens; no more `checkpoints-<set>.json` writes), `game/src/ViewerArgs.cs` (`SaveRoot`, `Slot`, `UnlockAll`), `game/text/strings.tsv` (slot, difficulty, load, `level.N.title`, `menu.back`, Continue's line)
- Test (create): `tests/OniNextgen.Formats.Tests/Saves/PlaySessionTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs`

**Interfaces:**
- Consumes: Task 4 (all: `SaveSlotFiles`, `SaveSlots` incl. `None()`, `SaveSlot`, `SlotCheckpointStore`, `SlotJson.Name`, `LoadEntry`), Task 5 `LevelWorldOptions.Difficulty` and `ViewerArgs.Difficulty`, Task 3 menus (`MainMenu.SetAvailable` and its events, `PauseMenu`, `Confirm.Ask(titleKey, bodyKey, yes, no, params bodyArgs)`, `MenuScreenId`/`MenuScreenIds`, `_play.PauseMenuEnabled`/`OffersQuit`, `QuitToMainMenu`), Task 2 `MenuList`, `MenuButton`, `MenuScreen` (`Add`, `Page`, `ItemsChanged`, `IsFocused`, `WidgetOf`, `InitialFocus`, `Refresh`), `MenuCanvas.Push/Pop/CloseAll`, `Strings.Get/Format/Table`; `Main.LoadLevelAsync(int level, bool play, int savePoint)`, `PlayMode.CheckpointSaved`, `PlayMode.LevelWon`, `LevelOrder.Next`/`Numbers`, `GameData.LevelNumbers`, `ProjectSettings.GlobalizePath("user://")`.
- Produces:
  - Pure (`OniNextgen.Game.Saves`): `enum PlayModeKind { Story, Training, Movie, Developer }`; `sealed class PlaySession` with `PlaySession(PlayModeKind kind, int? slotNumber, Difficulty difficulty)`, `PlayModeKind Kind`, `int? SlotNumber`, `Difficulty Difficulty`, `bool Ended`, `bool WritesSlot` (`Story` with a slot, not ended), `void Tick(double seconds, bool counting)`, `double TakePlaySeconds()`, `void Abandon()`, `static PlaySession Developer(Difficulty difficulty)`.
  - `string? ViewerArgs.SaveRoot` (`--save-root=DIR`), `int? ViewerArgs.Slot` (`--slot=1..3`; anything else ignored), `bool ViewerArgs.UnlockAll` (`--unlock-all`); none is a batch flag.
  - Game (`OniNextgen.Game.Menus`): `enum SlotPurpose { NewGame, Load }`; `sealed partial class SlotScreen : MenuScreen` with `SlotScreen(SaveSlots slots, SlotPurpose purpose)`, `event Action<int>? Chosen` (for New Game after the overwrite/replace question), `event Action<int>? DeleteConfirmed`, `void Update()`, `void AskDelete(int number)` (item ids `slot0`…`slot2`, `delete1`…`delete3`, `back`); `sealed partial class NewGameScreen : MenuScreen` with `NewGameScreen(int slot)` and `event Action<int, Difficulty>? Start` (item ids `easy`, `normal`, `hard`, `back`; `normal` focused); `sealed partial class LoadScreen : MenuScreen` with `LoadScreen(SaveSlot slot, IReadOnlyList<LoadEntry> entries, int? level = null)` and `event Action<int, int, int>? LoadChosen` (slot, level, save point; item ids `entry0`…, `back`); `static class SlotText` with `LevelTitle(int)`, `PointName(int)`, `DifficultyName(Difficulty)`, `PlayTime(double)`, `Where(SaveSlot)`, `Row(SaveSlot)`, `Summary(SaveSlot)`.
  - Main: `PlaySession? _session`, `SlotCheckpointStore? _slotStore`, `bool _menuGame` (Play from the menus), `SaveSlots Slots` (read on first use), `StartStory(int slot, int level, int savePoint)`, `ContinueGame()`, `StartNewGame(int slot, Difficulty difficulty)`, `WriteSlot(SaveSlot)`; Task 10's Training and Movie sessions set `_session` to their kind with no slot.
  - Strings: `menu.back`, `menu.main.continue_summary`, `slot.*`, `difficulty.*`, `load.*`, `level.unknown`, `level.N.title` (N in `LevelOrder.Numbers`).

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Saves/PlaySessionTests.cs`:
```csharp
using OniNextgen.Formats.Templates;
using OniNextgen.Game.Saves;

namespace OniNextgen.Formats.Tests.Saves;

/// <summary>What a Play session writes and how it counts play time (the ruling "Slot updates beyond save points"; milestone 6 Task 6).</summary>
public class PlaySessionTests
{
    [Fact]
    public void Only_story_sessions_with_a_slot_write()
    {
        Assert.True(new PlaySession(PlayModeKind.Story, 2, Difficulty.Hard).WritesSlot);
        Assert.False(new PlaySession(PlayModeKind.Story, null, Difficulty.Normal).WritesSlot);
        Assert.False(new PlaySession(PlayModeKind.Training, 1, Difficulty.Normal).WritesSlot);
        Assert.False(new PlaySession(PlayModeKind.Movie, 1, Difficulty.Normal).WritesSlot);
        var developer = PlaySession.Developer(Difficulty.Easy);
        Assert.Equal((PlayModeKind.Developer, (int?)null, Difficulty.Easy), (developer.Kind, developer.SlotNumber, developer.Difficulty));
        Assert.False(developer.WritesSlot);
    }

    [Fact]
    public void Play_time_counts_only_while_counting()
    {
        var session = new PlaySession(PlayModeKind.Story, 1, Difficulty.Normal);
        session.Tick(1 / 60.0, counting: true);
        session.Tick(5, counting: false);   // paused, a menu, loading
        session.Tick(2.5, counting: true);
        session.Tick(-1, counting: true);
        session.Tick(double.NaN, counting: true);
        Assert.Equal(2.5 + 1 / 60.0, session.TakePlaySeconds(), 9);
        var training = new PlaySession(PlayModeKind.Training, null, Difficulty.Normal);
        training.Tick(10, counting: true);
        Assert.Equal(0, training.TakePlaySeconds());   // nothing to write it into
    }

    [Fact]
    public void Taking_play_time_resets_it()
    {
        var session = new PlaySession(PlayModeKind.Story, 3, Difficulty.Easy);
        session.Tick(30, counting: true);
        Assert.Equal(30, session.TakePlaySeconds());
        Assert.Equal(0, session.TakePlaySeconds());
        session.Tick(4, counting: true);
        Assert.Equal(4, session.TakePlaySeconds());
    }

    [Fact]
    public void Quitting_to_the_menu_writes_nothing()
    {
        // Review Focus 3: a quit (from the pause menu, the death screen, during a cutscene) drops the time since the
        // last write and the session asks for no write any more: the slot keeps the game up to its last save point.
        var session = new PlaySession(PlayModeKind.Story, 1, Difficulty.Normal);
        session.Tick(42, counting: true);
        session.Abandon();
        Assert.True(session.Ended);
        Assert.False(session.WritesSlot);
        Assert.Equal(0, session.TakePlaySeconds());
        session.Tick(10, counting: true);
        Assert.Equal(0, session.TakePlaySeconds());
    }
}
```

In `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs`, add before the class's closing brace:
```csharp

    [Fact]
    public void Save_root_slot_and_unlock_all_parse()
    {
        var args = ViewerArgs.Parse(new[] { "--level=2", "--play", "--from-save=3", "--slot=2", "--save-root=/tmp/oni saves", "--unlock-all" });
        Assert.Equal("/tmp/oni saves", args.SaveRoot);
        Assert.Equal(2, args.Slot);
        Assert.True(args.UnlockAll);
        Assert.Equal(3, args.FromSave);
        Assert.False(args.Batch);
        var none = ViewerArgs.Parse(Array.Empty<string>());
        Assert.Null(none.SaveRoot);
        Assert.Null(none.Slot);
        Assert.False(none.UnlockAll);
        Assert.Null(ViewerArgs.Parse(new[] { "--save-root=" }).SaveRoot);
    }

    [Theory]
    [InlineData("--slot=0")]
    [InlineData("--slot=4")]
    [InlineData("--slot=-1")]
    [InlineData("--slot=two")]
    [InlineData("--slot=")]
    public void Slot_outside_1_to_3_is_ignored(string arg)
    {
        Assert.Null(ViewerArgs.Parse(new[] { arg }).Slot);
    }
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~PlaySessionTests|FullyQualifiedName~ViewerArgsTests"`
Expected: FAIL: the build stops with `error CS0246: The type or namespace name 'PlaySession' could not be found` (and `'PlayModeKind'`), and `error CS1061: 'ViewerArgs' does not contain a definition for 'SaveRoot'` (and `'Slot'`, `'UnlockAll'`).

- [ ] **Step 3: The play session and the slot flags**

Create `game/src/Saves/PlaySession.cs`:
```csharp
using OniNextgen.Formats.Templates;

namespace OniNextgen.Game.Saves;

/// <summary>What a level is played for: the story (with a save slot), the Training Room, a movie (a level's opening), or a developer run (<c>--level</c>, <c>--dev</c>).</summary>
public enum PlayModeKind { Story, Training, Movie, Developer }

/// <summary>
/// One stretch of Play (milestone 6, the ruling "Slot updates beyond save points"): its kind, its save slot and its
/// difficulty (the slot's, fixed for it). Only a story session with a slot writes, and it counts the play time (real
/// seconds while Play runs, not paused) until the next write takes it (<see cref="TakePlaySeconds"/>). Quitting to the
/// menu abandons it: the time since the last write is dropped and nothing is written. Pure C# (no Godot types).
/// </summary>
public sealed class PlaySession(PlayModeKind kind, int? slotNumber, Difficulty difficulty)
{
    private double _pending;

    public PlayModeKind Kind { get; } = kind;

    public int? SlotNumber { get; } = slotNumber;

    public Difficulty Difficulty { get; } = difficulty;

    /// <summary>The session was abandoned (<see cref="Abandon"/>).</summary>
    public bool Ended { get; private set; }

    /// <summary>A story session with a slot that has not ended: its save points and won levels write the slot.</summary>
    public bool WritesSlot => Kind == PlayModeKind.Story && SlotNumber is not null && !Ended;

    /// <summary>A developer run (<c>--level</c>, <c>--dev</c>): no slot, nothing written.</summary>
    public static PlaySession Developer(Difficulty difficulty) => new(PlayModeKind.Developer, null, difficulty);

    /// <summary><paramref name="seconds"/> of real time passed; they count when <paramref name="counting"/> (Play runs, not paused) and the session writes.</summary>
    public void Tick(double seconds, bool counting)
    {
        if (counting && WritesSlot && seconds > 0 && double.IsFinite(seconds)) _pending += seconds;
    }

    /// <summary>The play time counted since the last call (added to the slot with each write).</summary>
    public double TakePlaySeconds()
    {
        double seconds = _pending;
        _pending = 0;
        return seconds;
    }

    /// <summary>Quit to the main menu: the pending play time is dropped and the session writes nothing any more.</summary>
    public void Abandon()
    {
        _pending = 0;
        Ended = true;
    }
}
```

In `game/src/ViewerArgs.cs`, replace:
```csharp
/// that difficulty (default Normal; a game from the menus plays at its save slot's).
/// Pure C#
```
with:
```csharp
/// that difficulty (default Normal; a game from the menus plays at its save slot's).
/// Save slots (milestone 6): --save-root=DIR keeps the slots (DIR/saves-ae/, DIR/saves-vanilla/) and reads the 5a continue
/// files from DIR instead of the game's user folder (checks and screenshots use a throw-away folder; a batch run without it
/// keeps the slots in memory and writes nothing); --slot=1..3 with --level plays from that slot's game (its continues, so
/// --from-save starts from them, its difficulty, and the slot is written as in a game from the menus); --unlock-all lists
/// the start of every level of the data set in Load (a debug aid).
/// Pure C#
```
replace:
```csharp
    bool ShowNavGrid = false, string? Language = null, string? Menu = null, bool Dev = false, Difficulty? Difficulty = null)
```
with:
```csharp
    bool ShowNavGrid = false, string? Language = null, string? Menu = null, bool Dev = false, Difficulty? Difficulty = null,
    string? SaveRoot = null, int? Slot = null, bool UnlockAll = false)
```
replace:
```csharp
            aiDebug = false, dev = false;
```
with:
```csharp
            aiDebug = false, dev = false, unlockAll = false;
```
replace:
```csharp
        int? fromSave = null, scriptCheck = null;
```
with:
```csharp
        int? fromSave = null, scriptCheck = null, slot = null;
```
replace:
```csharp
        string? range = null, weapon = null, partnerWeapon = null, playthrough = null, language = null, menu = null;
```
with:
```csharp
        string? range = null, weapon = null, partnerWeapon = null, playthrough = null, language = null, menu = null, saveRoot = null;
```
replace:
```csharp
                    _ => null,
                };
```
with:
```csharp
                    _ => null,
                };
            else if (arg.StartsWith("--save-root=", StringComparison.Ordinal) && arg.Length > "--save-root=".Length)
                saveRoot = arg["--save-root=".Length..];
            else if (arg.StartsWith("--slot=", StringComparison.Ordinal) && int.TryParse(arg["--slot=".Length..], NumberStyles.None,
                         CultureInfo.InvariantCulture, out int slotNumber) && slotNumber is >= 1 and <= 3)
                slot = slotNumber;
            else if (arg == "--unlock-all")
                unlockAll = true;
```
and replace:
```csharp
            aiDebug, navGrid, language, menu, dev, difficulty);
```
with:
```csharp
            aiDebug, navGrid, language, menu, dev, difficulty, saveRoot, slot, unlockAll);
```

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~PlaySessionTests|FullyQualifiedName~ViewerArgsTests"`
Expected: PASS: 52 passed (4 `PlaySessionTests`, 48 `ViewerArgsTests`).

- [ ] **Step 4: Our words for slots, difficulties, save points and levels**

Append to `game/text/strings.tsv` (our own titles: descriptive words for each place, never the data's level names):
```

# Save slots, New Game's difficulty and Load (milestone 6 Task 6).
menu.back	Back	Назад
menu.main.continue_summary	Slot {0}: {1} · {2} · {3}	Ячейка {0}: {1} · {2} · {3}
slot.title_new	New game: choose a slot	Новая игра: выберите ячейку
slot.title_load	Load: choose a slot	Загрузка: выберите ячейку
slot.row	Slot {0}: {1}	Ячейка {0}: {1}
slot.where	{0}, {1}	{0}, {1}
slot.detail	{0} · {1} · {2}	{0} · {1} · {2}
slot.play_time	{0} h {1:00} min	{0} ч {1:00} мин
slot.empty	empty	пусто
slot.damaged	damaged	повреждена
slot.damaged_detail	The file cannot be read	Файл не читается
slot.delete	Delete	Удалить
slot.delete_title	Delete this slot?	Удалить ячейку?
slot.delete_body	Slot {0} ({1}) will be deleted.\nThis cannot be undone.	Ячейка {0} ({1}) будет удалена.\nЭто нельзя отменить.
slot.overwrite_title	Overwrite this slot?	Перезаписать ячейку?
slot.overwrite_body	Slot {0} holds a game ({1}).\nA new game replaces it.	В ячейке {0} есть игра ({1}).\nНовая игра заменит её.
slot.damaged_title	Replace the damaged slot?	Заменить повреждённую ячейку?
slot.damaged_body	Slot {0} cannot be read. Its file is kept\nas a backup beside the new game.	Ячейку {0} не удаётся прочитать. Её файл\nостанется рядом как резервная копия.
difficulty.title	New game in slot {0}: difficulty	Новая игра в ячейке {0}: сложность
difficulty.easy	Easy	Легко
difficulty.normal	Normal	Нормально
difficulty.hard	Hard	Сложно
difficulty.easy_body	Konoko has more health.\nEnemies are slower to react\nand miss more often.	У Коноко больше здоровья.\nВраги медленнее реагируют\nи чаще промахиваются.
difficulty.normal_body	The game as it was meant to be played.	Игра в том виде, в каком она задумана.
difficulty.hard_body	Enemies take more punishment,\nreact faster and shoot straighter.	Враги выносливее,\nбыстрее реагируют и метче стреляют.
difficulty.note	The difficulty stays with the slot.	Сложность закрепляется за ячейкой.
load.title	Load: slot {0}	Загрузка: ячейка {0}
load.title_points	Slot {0}: {1}	Ячейка {0}: {1}
load.level_detail	Level {0} · save points: {1}	Уровень {0} · точек сохранения: {1}
load.start	Level start	Начало уровня
load.point	Save point {0}	Точка сохранения {0}
load.missing_level	Not in this data set	Нет в этих данных игры
level.unknown	Level {0}	Уровень {0}

# Our own titles of the levels (descriptive words, never the data's level names).
level.1.title	Warehouse	Склад
level.2.title	Assembly line	Сборочный цех
level.3.title	Research wing	Исследовательский корпус
level.4.title	Airfield	Аэродром
level.6.title	Cargo hangars	Грузовые ангары
level.8.title	Headquarters	Штаб
level.9.title	Generating station	Генераторная станция
level.10.title	Reactor halls	Реакторный зал
level.11.title	Government tower	Правительственная башня
level.12.title	Above the city	Над городом
level.13.title	Dreamscape	Мир снов
level.14.title	Mind lab	Лаборатория разума
level.18.title	Headquarters under siege	Штаб в осаде
level.19.title	Fortress	Крепость
```

- [ ] **Step 5: The slot list, the difficulty choice and the Load list**

Create `game/src/Menus/SlotScreen.cs` (the slot list and `SlotText`, our words for a slot):
```csharp
using System;
using System.Globalization;
using Godot;
using OniNextgen.Formats.Templates;
using OniNextgen.Game.Localization;
using OniNextgen.Game.Saves;

namespace OniNextgen.Game.Menus;

/// <summary>What the slot list is for: choosing the slot of a new game, or the slot to load from.</summary>
public enum SlotPurpose { NewGame, Load }

/// <summary>
/// The three save slots (milestone 6, spec §3.3): each row names the slot, where its game stands (our level title and
/// the save point), its difficulty, play time and when it was written; an empty slot says so, a damaged one shows
/// "Damaged". For a new game every slot can be chosen — a used one asks to be overwritten, a damaged one to be replaced
/// (its file is set aside) — before <see cref="Chosen"/>; for Load only slots with a game. Each used or damaged slot has
/// a Delete button that asks first (<see cref="DeleteConfirmed"/>). Back returns.
/// </summary>
public sealed partial class SlotScreen : MenuScreen
{
    private static readonly Rect2 PanelRect = new(110, 70, 1060, 580);
    private const float ListX = 150, ListY = 160, ListWidth = 770, RowHeight = 96;

    private readonly SaveSlots _slots;
    private readonly SlotPurpose _purpose;
    private readonly MenuList _list;

    public SlotScreen(SaveSlots slots, SlotPurpose purpose)
    {
        _slots = slots;
        _purpose = purpose;
        _list = Add(new MenuList("slot", 0, SaveSlots.Count), new Rect2(ListX, ListY, ListWidth, SaveSlots.Count * RowHeight));
        _list.Chosen += index => Choose(index + 1);
        for (int i = 0; i < SaveSlots.Count; i++)
        {
            int number = i + 1;
            Add(new MenuButton("delete" + number, "slot.delete", i, 1), new Rect2(ListX + ListWidth + 30, ListY + i * RowHeight + 23, 180, 50))
                .Pressed += () => AskDelete(number);
        }
        Add(new MenuButton("back", "menu.back", SaveSlots.Count), new Rect2(PanelRect.Position.X + (PanelRect.Size.X - 300) / 2, PanelRect.End.Y - 76, 300, 46))
            .Pressed += () => Canvas?.Pop();
        Fill();
    }

    /// <summary>A slot was chosen (for a new game: after the overwrite or replace question was answered yes).</summary>
    public event Action<int>? Chosen;

    /// <summary>The player confirmed deleting a slot.</summary>
    public event Action<int>? DeleteConfirmed;

    public override MenuPage BuildPage() => Page("slots");

    /// <summary>The rows again from the slots (after a delete).</summary>
    public void Update()
    {
        Fill();
        ItemsChanged();
    }

    /// <summary>Asks whether to delete slot <paramref name="number"/> (also <c>--menu=confirm-delete</c>).</summary>
    public void AskDelete(int number) =>
        Canvas?.Push(Confirm.Ask("slot.delete_title", "slot.delete_body", () => DeleteConfirmed?.Invoke(number), null,
            number, SlotText.Where(_slots[number])));

    public override void Refresh()
    {
        Fill();
        base.Refresh();
    }

    public override void _Draw()
    {
        float s = UiScale;
        var panel = ToWindow(PanelRect);
        UiSkin.DrawPanel(this, panel, s);
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 26) * s,
            Strings.Get(_purpose == SlotPurpose.NewGame ? "slot.title_new" : "slot.title_load"), UiSkin.FontSize(30, s), UiSkin.Text,
            HorizontalAlignment.Center, bold: true);
    }

    private void Fill()
    {
        var rows = new (string, string?, bool)[SaveSlots.Count];
        foreach (var slot in _slots.All)
        {
            var (text, detail) = SlotText.Row(slot);
            rows[slot.Number - 1] = (text, detail, _purpose == SlotPurpose.NewGame || slot.State == SlotState.Ready);
            WidgetOf("delete" + slot.Number)?.SetEnabled("delete" + slot.Number, slot.State != SlotState.Empty);
        }
        _list.Rows = rows;
    }

    private void Choose(int number)
    {
        var slot = _slots[number];
        if (_purpose == SlotPurpose.Load || slot.State == SlotState.Empty) Chosen?.Invoke(number);
        else if (slot.State == SlotState.Ready)
            Canvas?.Push(Confirm.Ask("slot.overwrite_title", "slot.overwrite_body", () => Chosen?.Invoke(number), null, number, SlotText.Where(slot)));
        else Canvas?.Push(Confirm.Ask("slot.damaged_title", "slot.damaged_body", () => Chosen?.Invoke(number), null, number));
    }
}

/// <summary>Our words for a slot and its places (the ruling "Level and movie titles are ours"): never the data's level names.</summary>
public static class SlotText
{
    /// <summary>Our title of level <paramref name="level"/> (<c>level.N.title</c>), or "Level N" for a number we have no title for.</summary>
    public static string LevelTitle(int level) =>
        Strings.Table.Has($"level.{level}.title") ? Strings.Get($"level.{level}.title") : Strings.Format("level.unknown", level);

    /// <summary>"Level start" for save point 0, else "Save point K".</summary>
    public static string PointName(int savePoint) => savePoint == 0 ? Strings.Get("load.start") : Strings.Format("load.point", savePoint);

    public static string DifficultyName(Difficulty difficulty) => difficulty switch
    {
        Difficulty.Easy => Strings.Get("difficulty.easy"),
        Difficulty.Hard => Strings.Get("difficulty.hard"),
        _ => Strings.Get("difficulty.normal"),
    };

    /// <summary>Hours and minutes of play.</summary>
    public static string PlayTime(double seconds)
    {
        int minutes = (int)(seconds / 60);
        return Strings.Format("slot.play_time", minutes / 60, minutes % 60);
    }

    /// <summary>Where the slot's game stands: "Warehouse, Save point 2" (a slot with nothing reached yet stands at level 1's start).</summary>
    public static string Where(SaveSlot slot) => slot.Last is { } last
        ? Strings.Format("slot.where", LevelTitle(last.Level), PointName(last.SavePoint))
        : Strings.Format("slot.where", LevelTitle(1), PointName(0));

    /// <summary>A slot row: "Slot N: where" and "difficulty · play time · written", or "Empty" / "Damaged".</summary>
    public static (string Text, string? Detail) Row(SaveSlot slot) => slot.State switch
    {
        SlotState.Ready => (Strings.Format("slot.row", slot.Number, Where(slot)),
            Strings.Format("slot.detail", DifficultyName(slot.Difficulty), PlayTime(slot.PlaySeconds),
                slot.Written.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture))),
        SlotState.Damaged => (Strings.Format("slot.row", slot.Number, Strings.Get("slot.damaged")), Strings.Get("slot.damaged_detail")),
        _ => (Strings.Format("slot.row", slot.Number, Strings.Get("slot.empty")), null),
    };

    /// <summary>The main menu's line under Continue: "Slot N: where · difficulty · play time".</summary>
    public static string Summary(SaveSlot slot) =>
        Strings.Format("menu.main.continue_summary", slot.Number, Where(slot), DifficultyName(slot.Difficulty), PlayTime(slot.PlaySeconds));
}
```

Create `game/src/Menus/NewGameScreen.cs`:
```csharp
using System;
using Godot;
using OniNextgen.Formats.Templates;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// New Game's second step (milestone 6; spec §1 "Difficulty: chosen at New Game only, fixed for the slot"): the
/// difficulty for the slot chosen on the <see cref="SlotScreen"/> — Easy, Normal (focused) or Hard, the focused one
/// described at the right — then <see cref="Start"/>. Back returns to the slots; nothing is written before Start.
/// </summary>
public sealed partial class NewGameScreen : MenuScreen
{
    private static readonly Rect2 PanelRect = new(140, 110, 1000, 500);
    private static readonly (string Id, Difficulty Difficulty, string Label, string Body)[] Choices =
    {
        ("easy", Difficulty.Easy, "difficulty.easy", "difficulty.easy_body"),
        ("normal", Difficulty.Normal, "difficulty.normal", "difficulty.normal_body"),
        ("hard", Difficulty.Hard, "difficulty.hard", "difficulty.hard_body"),
    };

    private readonly int _slot;

    public NewGameScreen(int slot)
    {
        _slot = slot;
        for (int i = 0; i < Choices.Length; i++)
        {
            var choice = Choices[i];
            Add(new MenuButton(choice.Id, choice.Label, i), new Rect2(PanelRect.Position.X + 50, PanelRect.Position.Y + 110 + i * 62, 340, 50))
                .Pressed += () => Start?.Invoke(_slot, choice.Difficulty);
        }
        Add(new MenuButton("back", "menu.back", Choices.Length), new Rect2(PanelRect.Position.X + 50, PanelRect.End.Y - 84, 340, 46))
            .Pressed += () => Canvas?.Pop();
    }

    /// <summary>The slot and the difficulty of the new game.</summary>
    public event Action<int, Difficulty>? Start;

    public override string? InitialFocus => "normal";

    public override MenuPage BuildPage() => Page("new_game");

    public override void _Draw()
    {
        float s = UiScale;
        var panel = ToWindow(PanelRect);
        UiSkin.DrawPanel(this, panel, s);
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 26) * s, Strings.Format("difficulty.title", _slot),
            UiSkin.FontSize(30, s), UiSkin.Text, HorizontalAlignment.Center, bold: true);
        // The focused difficulty's description, line by line, at the right of the buttons.
        string? body = null;
        foreach (var choice in Choices)
            if (IsFocused(choice.Id)) body = Strings.Get(choice.Body);
        var lines = (body ?? "").Split('\n');
        for (int i = 0; i < lines.Length; i++)
            UiSkin.DrawText(this, ToWindow(new Rect2(PanelRect.Position.X + 440, PanelRect.Position.Y + 118 + i * 30, 0, 0)).Position, lines[i],
                UiSkin.FontSize(19, s), UiSkin.Accent);
        UiSkin.DrawText(this, ToWindow(new Rect2(PanelRect.Position.X + 440, PanelRect.End.Y - 76, 0, 0)).Position, Strings.Get("difficulty.note"),
            UiSkin.FontSize(16, s), UiSkin.TextDisabled);
    }
}
```

Create `game/src/Menus/LoadScreen.cs`:
```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Game.Localization;
using OniNextgen.Game.Saves;

namespace OniNextgen.Game.Menus;

/// <summary>
/// Load (milestone 6, spec Done-when 2; the ruling "Continue and Load"): the levels reached in one slot, in the game's
/// order, each with the number of its save points; choosing one opens the same screen for that level's save points
/// ("Level start", "Save point K"), and choosing one of those raises <see cref="LoadChosen"/>. The entries come from
/// <see cref="SaveSlot.LoadList"/>: a level the data set lacks is listed greyed out ("Not in this data set") and can not
/// be chosen (Review Focus 4). Back returns one step.
/// </summary>
public sealed partial class LoadScreen : MenuScreen
{
    private static readonly Rect2 PanelRect = new(140, 50, 1000, 620);
    private const int VisibleRows = 7;

    private readonly SaveSlot _slot;
    private readonly IReadOnlyList<LoadEntry> _entries;
    private readonly int? _level;
    private readonly List<(int Level, int Point)> _rows = new();
    private readonly MenuList _list;

    /// <param name="level">Null: the slot's levels; a level: its save points.</param>
    public LoadScreen(SaveSlot slot, IReadOnlyList<LoadEntry> entries, int? level = null)
    {
        _slot = slot;
        _entries = entries;
        _level = level;
        _list = Add(new MenuList("entry", 0, VisibleRows), new Rect2(PanelRect.Position.X + 60, PanelRect.Position.Y + 100, PanelRect.Size.X - 120, VisibleRows * 58));
        _list.Chosen += Choose;
        Fill();
        // Below every row of the list (a slot can hold up to 14 levels or 10 save points of one).
        Add(new MenuButton("back", "menu.back", 1000), new Rect2(PanelRect.Position.X + (PanelRect.Size.X - 300) / 2, PanelRect.End.Y - 76, 300, 46))
            .Pressed += () => Canvas?.Pop();
    }

    /// <summary>The slot, the level and the save point to start.</summary>
    public event Action<int, int, int>? LoadChosen;

    public override MenuPage BuildPage() => Page("load");

    public override void Refresh()
    {
        Fill();
        base.Refresh();
    }

    public override void _Draw()
    {
        float s = UiScale;
        var panel = ToWindow(PanelRect);
        UiSkin.DrawPanel(this, panel, s);
        string title = _level is { } level ? Strings.Format("load.title_points", _slot.Number, SlotText.LevelTitle(level)) : Strings.Format("load.title", _slot.Number);
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 26) * s, title, UiSkin.FontSize(30, s), UiSkin.Text,
            HorizontalAlignment.Center, bold: true);
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 68) * s, SlotText.DifficultyName(_slot.Difficulty),
            UiSkin.FontSize(17, s), UiSkin.Accent, HorizontalAlignment.Center);
    }

    private void Fill()
    {
        _rows.Clear();
        _list.Rows = _level is { } level ? PointRows(level) : LevelRows();
    }

    private IReadOnlyList<(string, string?, bool)> LevelRows()
    {
        var rows = new List<(string, string?, bool)>();
        foreach (var group in _entries.GroupBy(e => e.Level))
        {
            var first = group.First();
            _rows.Add((group.Key, -1));
            string detail = first.Available
                ? Strings.Format("load.level_detail", group.Key, group.Count())
                : Strings.Get(first.UnavailableKey ?? "load.missing_level");
            rows.Add((SlotText.LevelTitle(group.Key), detail, first.Available));
        }
        return rows;
    }

    private IReadOnlyList<(string, string?, bool)> PointRows(int level)
    {
        var rows = new List<(string, string?, bool)>();
        foreach (var entry in _entries.Where(e => e.Level == level))
        {
            _rows.Add((level, entry.SavePoint));
            rows.Add((SlotText.PointName(entry.SavePoint), SlotText.LevelTitle(level), entry.Available));
        }
        return rows;
    }

    private void Choose(int index)
    {
        var (level, point) = _rows[index];
        if (point >= 0)
        {
            LoadChosen?.Invoke(_slot.Number, level, point);
            return;
        }
        var points = new LoadScreen(_slot, _entries, level);
        points.LoadChosen += (slot, l, p) => LoadChosen?.Invoke(slot, l, p);
        Canvas?.Push(points);
    }
}
```

- [ ] **Step 6: Main plays from the slots**

In `game/src/Main.cs`, replace:
```csharp
using OniNextgen.Game.Menus;
using OniNextgen.Simulation;
```
with:
```csharp
using OniNextgen.Game.Menus;
using OniNextgen.Game.Saves;
using OniNextgen.Simulation;
```
replace:
```csharp
/// Characters mode. Milestone 5a Task 30: the level's continues live in <c>user://checkpoints-ae.json</c> or
/// <c>user://checkpoints-vanilla.json</c>, one file per data set (read and written by interactive runs only; unattended runs keep theirs in memory and never touch the file); the death screen retries
/// from the level's latest save point or restarts it; a won level loads the next one (<see cref="LevelOrder"/>) at save
/// point 0 with nothing carried over.
/// </summary>
```
with:
```csharp
/// Characters mode. Milestone 6 Task 6: a game from the menus plays from a save slot (<see cref="SaveSlotFiles"/>, three
/// per data set in <c>user://saves-ae/</c> or <c>saves-vanilla/</c>, or under <c>--save-root</c>), whose store holds the
/// continues and whose file is written on the tick a save point is reached and when a level is won; the 5a files
/// <c>checkpoints-ae.json</c> / <c>checkpoints-vanilla.json</c> are only read once, into slot 1. Developer runs
/// (<c>--level</c>, <c>--dev</c>) keep their continues in memory unless <c>--slot=K</c> names a slot; unattended runs
/// never touch the user's slots. The death screen retries from the level's latest save point or restarts it; a won level
/// loads the next one (<see cref="LevelOrder"/>) at save point 0 with nothing carried over.
/// </summary>
```
replace:
```csharp
    /// <summary>The continues file of the loaded data set (spec §7.30), in the OS user-data folder.</summary>
    private string CheckpointsPath => ProjectSettings.GlobalizePath(
        "user://" + JsonCheckpointStore.FileName(_data?.Edition ?? DataEdition.AnniversaryEdition));

```
with:
```csharp

```
replace:
```csharp
    // Play started from the main menu keeps its continues here, in memory, until the save slots (Task 6); null otherwise.
    private MemoryCheckpointStore? _menuCheckpoints;
```
with:
```csharp
    // The save slots of the loaded data set (read on first use) and their files (null: kept in memory only, e.g. a batch
    // run without --save-root).
    private SaveSlots? _slots;
    private SaveSlotFiles? _slotFiles;
    // What Play is for (a story game with its slot, a developer run…), the slot's store, and whether the game came from
    // the menus (the pause menu, the death screen's Quit).
    private PlaySession? _session;
    private SlotCheckpointStore? _slotStore;
    private bool _menuGame;
    // The current main menu (its Continue and Load follow the slots).
    private MainMenu? _mainMenu;
```
replace:
```csharp
    // The level's continues (R-BslSave): loaded once, written after every save_game in interactive runs.
    private JsonCheckpointStore? _checkpoints;
```
with:
```csharp
    // Continues of Play without a slot (developer runs): in memory, never written.
    private MemoryCheckpointStore? _memoryCheckpoints;
```
replace:
```csharp
        _checkpoints = null;   // each data set has its own continues
```
with:
```csharp
        // Each data set has its own slots and continues.
        _slots = null;
        _slotFiles = null;
        _memoryCheckpoints = null;
```
replace:
```csharp
            else if (_args.Level is int number) _ = LoadLevelAsync(number, _args.Play, _args.FromSave ?? 0);
```
with:
```csharp
            else if (_args.Level is int number)
            {
                BeginArgsSession();
                _ = LoadLevelAsync(number, _args.Play, _args.FromSave ?? 0);
            }
```
replace:
```csharp
            // R-Difficulty (milestone 6): --difficulty, else Normal.
            Difficulty = _args.Difficulty ?? Difficulty.Normal,
```
with:
```csharp
            // R-Difficulty (milestone 6): the session's (a slot's), else --difficulty, else Normal.
            Difficulty = _session?.Difficulty ?? _args.Difficulty ?? Difficulty.Normal,
```
replace:
```csharp
        _play.PauseMenuEnabled = _play.OffersQuit = _menuCheckpoints is not null;
```
with:
```csharp
        _play.PauseMenuEnabled = _play.OffersQuit = _menuGame;
```
replace:
```csharp
    /// <summary>
    /// The continues (spec §7.30): an interactive run reads <see cref="CheckpointsPath"/> once per data set (an unreadable
    /// or corrupt file is logged and replaced by an empty store); an unattended run starts empty and never writes, so checks never touch
    /// the player's saves.
    /// </summary>
    private JsonCheckpointStore Checkpoints
    {
        get
        {
            if (_checkpoints is not null) return _checkpoints;
            _checkpoints = _args.Batch ? new JsonCheckpointStore() : JsonCheckpointStore.Load(CheckpointsPath, w => GD.PushWarning(w));
            return _checkpoints;
        }
    }

    /// <summary><c>save_game</c> stored a continue: the store is written to <see cref="CheckpointsPath"/> (interactive runs).</summary>
    private void OnCheckpointSaved(Checkpoint saved)
    {
        GD.Print($"checkpoint: level {saved.Level} save point {saved.SavePoint}");
        if (_args.Batch || _menuCheckpoints is not null) return;   // Play from the menus keeps them in memory (until Task 6)
        try
        {
            Checkpoints.Save(CheckpointsPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"{CheckpointsPath}: {ex.Message}");
        }
    }
```
with:
```csharp
    /// <summary>
    /// The data set's save slots, read on first use (the ruling "Slot file"): from <c>--save-root</c>, else from the
    /// game's user folder in an interactive run; a batch run without <c>--save-root</c> keeps three empty slots in memory
    /// and writes nothing, so no check touches the player's saves. The first read migrates the 5a continue file into slot 1.
    /// </summary>
    private SaveSlots Slots
    {
        get
        {
            if (_slots is not null) return _slots;
            if (_data is null) return SaveSlots.None();
            string? root = _args.SaveRoot ?? (_args.Batch ? null : ProjectSettings.GlobalizePath("user://"));
            if (root is not null)
            {
                var files = new SaveSlotFiles(root, _data.Edition, w => GD.PushWarning(w));
                try
                {
                    _slots = files.LoadAll(DateTimeOffset.UtcNow);
                    _slotFiles = files;
                    GD.Print($"slots: {files.Folder}: " + string.Join(", ", _slots.All.Select(s => $"{s.Number} {s.State}")));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    GD.PushWarning($"{files.Folder}: {ex.Message}; the slots stay in memory");
                }
            }
            return _slots ??= SaveSlots.None();
        }
    }

    /// <summary><c>save_game</c> stored a continue (a slot's store has recorded it and raised <see cref="SlotCheckpointStore.Changed"/>).</summary>
    private void OnCheckpointSaved(Checkpoint saved) => GD.Print($"checkpoint: level {saved.Level} save point {saved.SavePoint}");

    /// <summary>
    /// The slot of the story game changed (a save point on its tick, a won level): the play time since the last write is
    /// added and its file is written. Nothing is written once the session has ended or when the slots are in memory only.
    /// </summary>
    private void WriteSlot(SaveSlot slot)
    {
        if (_session is not { WritesSlot: true } session || session.SlotNumber != slot.Number) return;
        slot.AddPlayTime(session.TakePlaySeconds());
        WriteSlotFile(slot);
    }

    private void WriteSlotFile(SaveSlot slot)
    {
        if (_slotFiles is null) return;
        try
        {
            _slotFiles.Write(slot);
            GD.Print($"slot {slot.Number}: written ({(slot.Last is { } last ? $"level {last.Level} save point {last.SavePoint}" : "nothing reached")}, " +
                     $"{slot.Difficulty}, {slot.PlaySeconds:0} s)");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            GD.PushWarning($"slot {slot.Number}: not written: {ex.Message}");
        }
    }

    /// <summary>
    /// A story game in slot <paramref name="number"/> from the menus (New Game, Continue, Load): Play uses the slot's
    /// store and difficulty, and the slot is written as the game goes.
    /// </summary>
    private void StartStory(int number, int level, int savePoint)
    {
        BeginSlotSession(number);
        _menuGame = true;
        _menu.CloseAll();
        _ = LoadLevelAsync(level, play: true, savePoint);
    }

    private void BeginSlotSession(int number)
    {
        var slot = Slots[number];
        _session = new PlaySession(PlayModeKind.Story, number, slot.Difficulty);
        _slotStore = new SlotCheckpointStore(slot, () => DateTimeOffset.UtcNow);
        _slotStore.Changed += WriteSlot;
    }

    /// <summary>
    /// <c>--level</c>: a developer run in memory, or with <c>--slot=K</c> slot K's game (its continues, so <c>--from-save</c>
    /// starts from them, and its difficulty).
    /// </summary>
    private void BeginArgsSession()
    {
        _session = PlaySession.Developer(_args.Difficulty ?? Difficulty.Normal);
        _slotStore = null;
        if (_args.Slot is not { } number) return;
        if (Slots[number].State == SlotState.Ready) BeginSlotSession(number);
        else GD.PushWarning($"--slot={number}: slot {number} holds no game ({Slots[number].State}); playing without a slot");
    }
```
replace:
```csharp
        if (next is { } number && _data.LevelNumbers.Contains(number))
        {
            _ = LoadLevelAsync(number, play: true);
            return;
        }
        if (_menuCheckpoints is not null)
```
with:
```csharp
        if (next is { } number && _data.LevelNumbers.Contains(number))
        {
            // The slot reaches the next level's start (its Continue), written now, as the next level starts.
            if (_session is { WritesSlot: true } && _slotStore is { } store)
            {
                store.Slot.Reach(number, 0, DateTimeOffset.UtcNow);
                WriteSlot(store.Slot);
            }
            _ = LoadLevelAsync(number, play: true);
            return;
        }
        if (_menuGame)
```
replace:
```csharp
    /// <summary>
    /// The continues Play uses: those of a game started from the main menu (in memory until the save slots of Task 6),
    /// else the data set's file of milestone 5a (<see cref="Checkpoints"/>).
    /// </summary>
    private ICheckpointStore ActiveCheckpoints => _menuCheckpoints ?? (ICheckpointStore)Checkpoints;
```
with:
```csharp
    /// <summary>The continues Play uses: the session's slot store, else those of a developer run (in memory).</summary>
    private ICheckpointStore ActiveCheckpoints => _slotStore ?? (ICheckpointStore)(_memoryCheckpoints ??= new MemoryCheckpointStore());
```
replace:
```csharp
    /// The menu at start (no launch flag, or <c>--menu=SCREEN</c>; <see cref="MenuScreenIds"/>): <c>main</c> (the
    /// default), <c>help</c> and <c>confirm-delete</c> over it, <c>test</c> (every widget); <c>pause</c> needs a level
    /// in Play (<c>--level=N --play</c>, opened by <see cref="OpenMenuOverPlay"/>). Screens of later tasks show the
    /// main menu with a warning. A <c>--screenshot</c> is taken after <c>--settle</c> frames.
```
with:
```csharp
    /// The menu at start (no launch flag, or <c>--menu=SCREEN</c>; <see cref="MenuScreenIds"/>): <c>main</c> (the
    /// default); over it <c>help</c>, <c>new-game</c> (the difficulty for slot 1 over the slot list), <c>slots</c> (the
    /// Load slot list), <c>load</c> (the Continue slot's levels, else the first slot with a game) and
    /// <c>confirm-delete</c> (deleting slot 1, over the slot list); <c>test</c> (every widget); <c>pause</c> needs a level
    /// in Play (<c>--level=N --play</c>, opened by <see cref="OpenMenuOverPlay"/>). Screens of later tasks show the
    /// main menu with a warning. A <c>--screenshot</c> is taken after <c>--settle</c> frames.
```
replace:
```csharp
            case MenuScreenId.Confirm:
                _menu.Push(Confirm.Ask("menu.test.confirm_title", "menu.test.confirm_body", () => { }));
                break;
```
with:
```csharp
            case MenuScreenId.NewGame:
                _menu.Push(SlotList(SlotPurpose.NewGame));
                _menu.Push(DifficultyScreen(1));
                break;
            case MenuScreenId.Slots:
                _menu.Push(SlotList(SlotPurpose.Load));
                break;
            case MenuScreenId.Load:
                _menu.Push(SlotList(SlotPurpose.Load));
                if ((Slots.ContinueSlot(_data!.LevelNumbers) ?? Slots.All.FirstOrDefault(s => s.State == SlotState.Ready)) is { } loadSlot)
                    _menu.Push(LoadList(loadSlot.Number));
                else GD.PushWarning("--menu=load: no slot holds a game; showing the slot list");
                break;
            case MenuScreenId.Confirm:
            {
                var slots = SlotList(SlotPurpose.Load);
                _menu.Push(slots);
                slots.AskDelete(1);
                break;
            }
```
replace:
```csharp
    /// <summary>The main menu: New Game and Quit work; Continue, Load, Movies, Training Room and Settings come with their tasks.</summary>
    private void ShowMainMenu()
    {
        _picker.Hide();
        var edition = _data?.Edition ?? DataEdition.AnniversaryEdition;
        var main = new MainMenu(edition == DataEdition.AnniversaryEdition ? "menu.main.data_ae" : "menu.main.data_vanilla");
        main.NewGameChosen += StartNewGame;
        main.QuitChosen += () => GetTree().Quit();
        _menu.Show(main);
        main.SetAvailable(canContinue: false, continueSummary: null, canLoad: false, hasMovies: false);
    }

    /// <summary>New Game: level 1 from its start at Normal (no slot yet: the continues stay in memory until Task 6).</summary>
    private void StartNewGame()
    {
        _menuCheckpoints = new MemoryCheckpointStore();
        _menu.CloseAll();
        _ = LoadLevelAsync(LevelOrder.Numbers[0], play: true);
    }
```
with:
```csharp
    /// <summary>The main menu: New Game, Continue, Load and Quit work; Movies, Training Room and Settings come with their tasks.</summary>
    private void ShowMainMenu()
    {
        _picker.Hide();
        var edition = _data?.Edition ?? DataEdition.AnniversaryEdition;
        var main = new MainMenu(edition == DataEdition.AnniversaryEdition ? "menu.main.data_ae" : "menu.main.data_vanilla");
        main.NewGameChosen += () => _menu.Push(SlotList(SlotPurpose.NewGame));
        main.ContinueChosen += ContinueGame;
        main.LoadChosen += () => _menu.Push(SlotList(SlotPurpose.Load));
        main.QuitChosen += () => GetTree().Quit();
        // Continue and Load before the menu opens, so an enabled Continue takes the first focus.
        _mainMenu = main;
        UpdateMainMenu();
        _menu.Show(main);
    }

    /// <summary>Continue and Load follow the slots: Continue names the slot it starts (Review Focus 4: only a slot whose last level the data has).</summary>
    private void UpdateMainMenu()
    {
        if (_mainMenu is not { } main || _data is null) return;
        var levels = _data.LevelNumbers;
        var next = Slots.ContinueSlot(levels);
        bool canLoad = Slots.All.Any(s => s.State == SlotState.Ready && s.LoadList(levels, _args.UnlockAll).Count > 0);
        main.SetAvailable(next is not null, next is null ? null : SlotText.Summary(next), canLoad, hasMovies: false);
    }

    /// <summary>
    /// The slot list of New Game or Load; deleting a slot removes its file at once. When the list closes, the main menu
    /// under it takes the slots' state again (Continue and Load).
    /// </summary>
    private SlotScreen SlotList(SlotPurpose purpose)
    {
        var screen = new SlotScreen(Slots, purpose);
        screen.TreeExiting += UpdateMainMenu;
        screen.Chosen += number => _menu.Push(purpose == SlotPurpose.NewGame ? DifficultyScreen(number) : LoadList(number));
        screen.DeleteConfirmed += number =>
        {
            try
            {
                _slotFiles?.Delete(number);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                GD.PushWarning($"slot {number}: not deleted: {ex.Message}");
                return;
            }
            Slots.Set(SaveSlot.Empty(number));
            GD.Print($"slot {number}: deleted");
            screen.Update();
        };
        return screen;
    }

    private NewGameScreen DifficultyScreen(int number)
    {
        var screen = new NewGameScreen(number);
        screen.Start += StartNewGame;
        return screen;
    }

    private LoadScreen LoadList(int number)
    {
        var slot = Slots[number];
        var screen = new LoadScreen(slot, slot.LoadList(_data!.LevelNumbers, _args.UnlockAll));
        screen.LoadChosen += (s, level, point) => StartStory(s, level, point);
        return screen;
    }

    /// <summary>
    /// New Game in slot <paramref name="number"/> at <paramref name="difficulty"/> (an old game there was confirmed away; a
    /// damaged file is set aside first): the new slot is written at once with level 1's start reached and last, so a quit
    /// before the first save point still continues there; then level 1 starts.
    /// </summary>
    private void StartNewGame(int number, Difficulty difficulty)
    {
        var now = DateTimeOffset.UtcNow;
        if (Slots[number].State == SlotState.Damaged)
        {
            try
            {
                _slotFiles?.SetAsideDamaged(number, now);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                GD.PushWarning($"slot {number}: the damaged file could not be set aside: {ex.Message}");
                return;
            }
        }
        var slot = SaveSlot.New(number, difficulty, now);
        slot.Reach(LevelOrder.Numbers[0], 0, now);
        Slots.Set(slot);
        WriteSlotFile(slot);
        StartStory(number, LevelOrder.Numbers[0], 0);
    }

    /// <summary>Continue: the most recently written playable slot at its last save point (with its difficulty).</summary>
    private void ContinueGame()
    {
        if (_data is null || Slots.ContinueSlot(_data.LevelNumbers) is not { Last: { } last } slot) return;
        StartStory(slot.Number, last.Level, last.SavePoint);
    }
```
replace:
```csharp
    /// Quit to main menu (the pause menu, the death screen, the end of the last level): Play stops (no sound, film, skip
    /// or screen survives), the level is unloaded, nothing is written, the main menu shows.
    /// </summary>
    private void QuitToMainMenu()
    {
        _menu.CloseAll();
        StopPlay();
        UnloadLevel();
        _menuCheckpoints = null;
```
with:
```csharp
    /// Quit to main menu (the pause menu, the death screen, the end of the last level): Play stops (no sound, film, skip
    /// or screen survives), the level is unloaded, the session is abandoned (nothing is written: the slot holds the game
    /// up to its last save point), the main menu shows.
    /// </summary>
    private void QuitToMainMenu()
    {
        _menu.CloseAll();
        StopPlay();
        UnloadLevel();
        _session?.Abandon();
        _session = null;
        _slotStore = null;
        _menuGame = false;
```
and replace:
```csharp
        if (_play.ScriptCheck is { Done: true } check && _scriptLine is null)
```
with:
```csharp
        // Play time of a story game: real seconds while Play runs (not paused, not loading).
        _session?.Tick(delta, _play.Active && !_play.Paused && !_loading.Visible);
        if (_play.ScriptCheck is { Done: true } check && _scriptLine is null)
```

- [ ] **Step 7: Build, run the whole suite and every check**

Run: `dotnet build game/OniNextgen.Game.csproj`, then `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`
Expected: the game builds with 0 errors and 0 warnings; 1534 passed and 217 skipped without the data (1751 tests); 1751 passed with it.

Run: walk, duel, range, script, playthrough and ai checks headless (as in Task 1, Step 10).
Expected: each exits 0 with the same lines as after Task 5 (every check passes `--level` without `--slot`: a developer
session at Normal with its continues in memory; batch runs never read or write the user's slots).

- [ ] **Step 8: Slots written by Play, in a throw-away save root**

A 5a continue file to migrate (our own fixture: level 1, save point 4, at the player start):
```bash
SAVES="$(mktemp -d)"
cat > "$SAVES/checkpoints-ae.json" <<'EOF'
{
  "version": 1,
  "latest": {
    "1": 4
  },
  "checkpoints": [
    {
      "level": 1,
      "savePoint": 4,
      "position": [-1100.95, -340, -126.32],
      "facing": 3.0,
      "health": 180,
      "maxHealth": 200,
      "pendingHypo": 0,
      "clips": 0,
      "cells": 0,
      "hypos": 1,
      "shields": 0,
      "cloaks": 0,
      "lsi": false,
      "keys": 0,
      "weapons": [],
      "ignore": false
    }
  ]
}
EOF
cp "$SAVES/checkpoints-ae.json" "$SAVES/legacy-copy.json"
ONI_DATA="$ONI_DATA_AE" godot-mono --headless --fixed-fps 60 --path game -- --level=1 \
  --playthrough="$PWD/scripts/playthroughs/level1.txt" --settle=300 --slot=1 --save-root="$SAVES" 2>&1 \
  | grep -E "^slots:|^slot |^play: level|^playthrough level"
cmp "$SAVES/checkpoints-ae.json" "$SAVES/legacy-copy.json" && echo legacy-unchanged
```
(The route path must be absolute: Godot runs in `game/`.) Expected, measured (the play seconds are game time here,
`--fixed-fps` makes every frame 1/60 s):
```
slots: …/saves-ae: 1 Ready, 2 Empty, 3 Empty
play: level 1 at save point 0, Normal (latest stored: 4)
slot 1: written (level 1 save point 2, Normal, 416 s)
slot 1: written (level 1 save point 3, Normal, 455 s)
slot 1: written (level 1 save point 4, Normal, 460 s)
slot 1: written (level 1 save point 5, Normal, 485 s)
slot 1: written (level 2 save point 0, Normal, 491 s)
play: level 2 at save point 0, Normal
playthrough level 1 ae: stages 16/16 level 2 opening reached at tick 38801 errors=0 …
legacy-unchanged
```
The first read migrated the 5a file into slot 1 (`saves-ae/slot-1.json`, `saves-ae/migrated`), every save point was
written on its tick, the won level wrote level 2's start as the last point; `slot-1.json` has `"last": {"level": 2,
"savePoint": 0}` and `"reached": {"1": [0, 2, 3, 4, 5], "2": [0]}`.

A Hard slot and a damaged one (hand-made from slot 1), then `--slot` with `--from-save`:
```bash
sed 's/"difficulty": "normal"/"difficulty": "hard"/' "$SAVES/saves-ae/slot-1.json" > "$SAVES/saves-ae/slot-2.json"
printf '{"version":1,"difficulty":"normal","crea' > "$SAVES/saves-ae/slot-3.json"
shasum "$SAVES"/saves-ae/* > "$SAVES/before.txt"
for k in 1 2 3; do
  ONI_DATA="$ONI_DATA_AE" godot-mono --headless --path game -- --level=1 --play --from-save=5 --slot=$k --save-root="$SAVES" \
    --exit-after-load 2>&1 | grep -E "^slots:|^play: level|--slot"
done
shasum "$SAVES"/saves-ae/* | diff - "$SAVES/before.txt" && echo unchanged
```
Expected: `slots: …: 1 Ready, 2 Ready, 3 Damaged` (with a warning naming slot 3's reason) for each run;
`play: level 1 at save point 5, Normal (latest stored: 5)`, then `…, Hard (latest stored: 5)`, then
`--slot=3: slot 3 holds no game (Damaged); playing without a slot` and `play: level 1 at save point 5, Normal`; finally
`unchanged` (loading writes nothing). (`WARNING: 1 ObjectDB instance was leaked at exit` after `--exit-after-load` is
old and harmless.)

- [ ] **Step 9: Look at the screens and use them**

With the same `$SAVES` (slot 1 Normal and slot 2 Hard at level 2's start, slot 3 damaged):
```bash
for s in main slots load confirm-delete; do
  ONI_DATA="$ONI_DATA_AE" godot-mono --resolution 1280x720 --path game -- --menu=$s --language=en --save-root="$SAVES" \
    --screenshot="$SHOTS/t6-$s-en.png"
done
ONI_DATA="$ONI_DATA_AE" godot-mono --resolution 1280x720 --path game -- --menu=new-game --language=ru --save-root="$SAVES" --screenshot="$SHOTS/t6-new-game-ru.png"
ONI_DATA="$ONI_DATA_AE" godot-mono --resolution 1024x768 --path game -- --menu=load --language=ru --save-root="$SAVES" --screenshot="$SHOTS/t6-load-ru-1024x768.png"
ONI_DATA="$ONI_DATA_AE" godot-mono --resolution 2560x1080 --path game -- --menu=slots --language=ru --save-root="$SAVES" --screenshot="$SHOTS/t6-slots-ru-2560x1080.png"
```
Expected: the main menu with Continue enabled and focused, Load enabled, and under the panel "Slot 1: Assembly line,
Level start · Normal · 0 h 08 min"; the slot list "Load: choose a slot" with "Slot 1: Assembly line, Level start" /
"Normal · 0 h 08 min · <date time>", slot 2 the same with "Hard", "Slot 3: damaged" greyed with "The file cannot be
read", a Delete button beside each row and Back at the bottom; Load "Load: slot 1", "Normal" under it, "Warehouse" /
"Level 1 · save points: 5" and "Assembly line" / "Level 2 · save points: 1"; the delete dialog "Delete this slot?" /
"Slot 1 (Assembly line, Level start) will be deleted. / This cannot be undone." with No focused; New Game «Новая игра
в ячейке 1: сложность» with «Нормально» focused and its description at the right, «Сложность закрепляется за
ячейкой.» under it. Russian fits at 1024×768 and 2560×1080. The slot files are unchanged by these runs.

Interactively (by the engineer, with `--save-root` pointing at a throw-away folder so the user's slots are untouched:
`ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- --save-root="$SAVES" --no-intro`): New game → slot 3 (damaged)
asks to replace it → Yes → Hard → level 1 starts (`play: level 1 at save point 0, Hard`, `slot 3: written (level 1
save point 0, Hard, 0 s)`), and `saves-ae/slot-3.damaged-<stamp>.json` holds the old bytes; play to the first save
point (`slot 3: written (level 1 save point …)` on its tick); Esc → Quit to main menu → Yes: Continue's line names
slot 3 on Hard at that save point; Continue resumes there on Hard; Quit again, Load → slot 3 → Warehouse → lists
exactly the reached points and starts any; Load → Delete on slot 2 asks, No keeps it, Yes empties it and the main
menu's Continue and Load follow; `--unlock-all` adds every level's start to Load. The death screen's Quit and the
pause menu's Quit write nothing (the slot keeps its last save point).

- [ ] **Step 10: Commit**

```bash
git add game/src/Saves/PlaySession.cs game/src/Menus/NewGameScreen.cs game/src/Menus/SlotScreen.cs game/src/Menus/LoadScreen.cs \
  game/src/Main.cs game/src/ViewerArgs.cs game/text/strings.tsv tests/OniNextgen.Formats.Tests/Saves/PlaySessionTests.cs \
  tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs
git commit -m "Slots in the game: New Game with difficulty, Continue, Load, delete; --save-root, --slot, --unlock-all" \
  -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 7: Settings: Audio, Gameplay and Video

The settings screen with its four tabs (Controls is a note until Task 9), opened from the main menu and the pause menu
(their Settings items, disabled since Task 3, are enabled here), and immediate apply and persistence for audio,
subtitles, gameplay and video (rulings "Video", "Subtitles", "Language default").

Measured and ruled while building this task (recorded in the Rulings):
- **Every change is saved at once.** Each row writes its value into `Settings` and calls `Settings.Save()`, which now
  raises `Settings.Changed` (also when nothing is written). Main's `ApplySettings` (subscribed in `_Ready` and called
  once there) applies the video settings (`VideoApplier.Apply`) and the gameplay FOV (`PlayCamera.FieldOfView`) in
  interactive runs only. Volumes, subtitles, the subtitle size and the HUD rows need no applier: `SoundPlayer` already
  re-applies every voice's volume from `Settings` each rendered frame (`Sync`; a paused game picks the new volume up when
  it resumes), `UiSounds` reads the volumes on every play, and `HudLayer`/`HudMarks`/`HudDials` read their settings
  every frame. `SoundPlayer.cs` is therefore not modified. A language change sets `Strings.Current` at once (every open
  screen redraws through `Strings.Changed`) and stores `[text] language` (`""` = system language, `en`, `ru`).
- **Never the player's settings in checks: `--settings=FILE`.** A new flag (`ViewerArgs.SettingsFile`, not a batch
  flag) makes the run read and write that file instead of `user://settings.cfg`; a **batch run without it reads the
  player's file but never writes it** (`Settings.Persist` false: `Save` only raises `Changed`). Every check in this plan
  that changes settings passes a throw-away `--settings` and, because a non-batch run opens the slots, a throw-away
  `--save-root` too.
- **Batch runs ignore the stored video settings** (window mode and size, vsync, frame-rate limit, FOV: `ApplySettings`
  returns at once), so screenshots and FPS checks keep the project's 1600 × 900 (or `--resolution`), no frame-rate limit
  and the 70° camera. Measured: a windowed `--screenshot` run with `--resolution 1280x720` and a `--settings` file saying
  `mode="fullscreen"`, `width=1920`, `max_fps=60`, `fov=95` produces 1280 × 720 PNGs.
- **Window modes.** `windowed`; `borderless` = Godot's `WindowMode.Fullscreen` (a borderless window over the screen);
  `fullscreen` = `WindowMode.ExclusiveFullscreen`. The window size applies in windowed mode only (the row is disabled
  otherwise), centred on the window's screen; `[video] width/height` 0 (the default) leaves the window as the project or
  `--resolution` made it; stored sizes outside 320×200–16384×16384 load as 0. `VideoApplier` applies only what changed
  since its last call, so a volume change never snaps a window the player resized. The size list is
  `VideoOptions.Resolutions(screen)` plus the shown size (the stored one, else the window's).
- **Rows.** Audio: master, music, effects, voices (0–200 %, the settings file's existing 0–2 range, step 5 %),
  subtitles, subtitle size (75–150 %, step 5 %). Gameplay: language (System language / English / Русский), "Difficulty
  of this game" (read-only, disabled: the story slot's difficulty over Play, "—" elsewhere), reload on an empty trigger
  (`AutoReload`), enemy awareness marks, enemy health bars, objective marker, mirror the HUD, HUD size (0.30–1.50, step
  0.05). Video: display mode, window size, vertical sync, frame-rate limit (No limit, 60, 120, 144, 240 FPS; a
  hand-edited value shows as the nearest), field of view (50–100°, step 5). Controls: a two-line note until Task 9.
- **Tabs.** Tab / Shift+Tab and the pad's LB / RB cycle (Task 2's `NextTab`/`PreviousTab`), a click on a tab header
  selects it; the shown tab is drawn lit with an orange bar under it, the others darker (the focus marker stays on the
  rows); widgets of the hidden tabs are hidden and the page's items follow (`ItemsChanged`). Back (Esc, pad B, the Back
  button) returns to the menu it came from. A hint line names the tab keys and says that changes apply and are saved at
  once.
- **`--menu=settings-<tab>`** opens the screen on that tab over the main menu; with `--level=N --play` it opens over the
  pause menu over Play (amends Task 3's "only pause and help open over Play").
- **Interface changes:** `SettingsScreen(Settings settings, Difficulty? difficulty, bool overPlay, int tab = 0)`;
  `VideoOptions` gains `DefaultWidth`/`DefaultHeight` (1600 × 900), `FrameRateIndex(int fps)`,
  `ClampSubtitleSize(float)`, `ModeName(WindowModeSetting)` and `ParseMode(string?)`; `Settings` gains
  `Load(string? path, bool persist)` (the old `Load()` stays), `Path`, `Persist`; `string? ViewerArgs.SettingsFile`
  (`--settings=FILE`); Main gains `SettingsPage(int tab, bool overPlay)` and `ApplySettings()`. `MainMenu.cs`,
  `PauseMenu.cs` and `SoundPlayer.cs` are not modified (Main enables the `settings` items with `SetItemEnabled`).

**Files:**
- Create: `game/src/Menus/SettingsScreen.cs`, `game/src/Menus/Model/VideoOptions.cs`, `game/src/VideoApplier.cs`
- Modify: `game/src/Settings.cs` (`SubtitleSize`, `WindowMode`, `WindowWidth`, `WindowHeight`, `Vsync`, `MaxFps`, `FieldOfView`; `Changed` raised by `Save`; `Load(path, persist)`, `Path`, `Persist`), `game/src/HudLayer.cs` (subtitle size), `game/src/PlayCamera.cs` (`FieldOfView` property; the constant stays as its default), `game/src/Main.cs` (settings file and persistence, `ApplySettings`, Settings from both menus, `--menu=settings-*`), `game/src/ViewerArgs.cs` (`--settings`), `game/text/strings.tsv`
- Test (create): `tests/OniNextgen.Formats.Tests/Menus/VideoOptionsTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs`

**Interfaces:**
- Consumes: `Settings` (volumes, `Subtitles`, `TargetMarker`, `HudScale` with `MinHudScale`/`MaxHudScale`, `HudMirror`, `EnemyBars`, `AutoReload`, 5b-1's `AwarenessIndicator`, `Language`), `StringTable.ParseSetting`/`DefaultFor`, `Strings.Current`, `HudLayer.Settings`, `UiFonts.At`, `PlayMode.Camera`, Main's `_session` (`PlayModeKind.Story` with a `SlotNumber`: its `Difficulty`), Task 2 widgets (`Slider`, `Toggle`, `Choice` with keys or literal options, `MenuButton`), `MenuScreen` (`Add`, `Page`, `ItemsChanged`, `SetItemEnabled`, `ToWindow`, `Redraw`), `MenuPage.Tab` (internal setter, same assembly), `UiSkin` (`DrawPanel`, `DrawButton` with `ButtonLook`, `DrawText`, `FontSize`, colours), `UiSounds.Focus`, `MenuScreenIds.SettingsTabs`/`TryParse`, Task 3's `MainMenu.SettingsChosen` and `PauseMenu.Settings` with their `settings` items (disabled until now).
- Produces:
  - Pure (`OniNextgen.Game.Menus`): `enum WindowModeSetting { Windowed, Borderless, Fullscreen }`; `static class VideoOptions` with `const int DefaultWidth = 1600, DefaultHeight = 900`, `static IReadOnlyList<(int Width, int Height)> Resolutions(int screenWidth, int screenHeight)` (16:9, 16:10, 4:3 and 21:9 sizes that fit plus the screen's own, sorted by width then height, no duplicates; an unknown 0 × 0 screen gets the whole list), `static readonly int[] FrameRateLimits = { 0, 60, 120, 144, 240 }`, `static int FrameRateIndex(int fps)`, `const float MinFov = 50, MaxFov = 100, DefaultFov = 70`, `static float ClampFov(float degrees)` (NaN → 70), `const float MinSubtitleSize = 0.75f, MaxSubtitleSize = 1.5f`, `static float ClampSubtitleSize(float size)` (NaN → 1), `static string ModeName(WindowModeSetting mode)`, `static WindowModeSetting ParseMode(string? name)`.
  - `Settings`: `SubtitleSize` (`[text] subtitle_size`), `WindowMode` (`[video] mode`), `WindowWidth`/`WindowHeight` (`[video] width`/`height`, 0 = leave the window), `Vsync` (`[video] vsync`), `MaxFps` (`[video] max_fps`, 0–1000), `FieldOfView` (`[video] fov`), `event Action? Changed`, `static Settings Load(string? path, bool persist)`, `string Path`, `bool Persist`.
  - `static class VideoApplier` with `static void Apply(Settings settings)`; `float PlayCamera.FieldOfView { get; set; }`; `string? ViewerArgs.SettingsFile`.
  - Game: `sealed partial class SettingsScreen : MenuScreen` with `SettingsScreen(Settings settings, Difficulty? difficulty, bool overPlay, int tab = 0)`; item ids `master`, `music`, `effects`, `voice`, `subtitles`, `subtitle_size` (Audio), `language`, `difficulty` (disabled), `auto_reload`, `awareness`, `enemy_bars`, `target_marker`, `hud_mirror`, `hud_scale` (Gameplay), `mode`, `resolution`, `vsync`, `max_fps`, `fov` (Video), `back` (every tab); the page's tabs are `MenuScreenIds.SettingsTabs`.
  - Strings: `settings.*` (title, tabs, hint, the Controls note, every row and option).

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Menus/VideoOptionsTests.cs`:
```csharp
using OniNextgen.Game.Menus;

namespace OniNextgen.Formats.Tests.Menus;

/// <summary>The Video tab's choices (the ruling "Video"): window sizes that fit the screen, frame-rate limits, the field of view.</summary>
public class VideoOptionsTests
{
    [Fact]
    public void Resolutions_fit_the_screen_and_include_native()
    {
        var sizes = VideoOptions.Resolutions(1920, 1080);
        Assert.All(sizes, s => Assert.True(s.Width <= 1920 && s.Height <= 1080, $"{s.Width}×{s.Height}"));
        Assert.Contains((1920, 1080), sizes);
        Assert.Contains((1280, 720), sizes);
        Assert.DoesNotContain((2560, 1440), sizes);
        // A screen size no list has (a MacBook's 1728 × 1117) is offered as it is.
        Assert.Contains((1728, 1117), VideoOptions.Resolutions(1728, 1117));
        Assert.DoesNotContain((1920, 1080), VideoOptions.Resolutions(1728, 1117));
    }

    [Fact]
    public void Resolutions_include_4_3_and_ultrawide_when_they_fit()
    {
        var wide = VideoOptions.Resolutions(3440, 1440);
        Assert.Contains((1024, 768), wide);
        Assert.Contains((1600, 1200), VideoOptions.Resolutions(2560, 1600));
        Assert.Contains((2560, 1080), wide);
        Assert.Contains((3440, 1440), wide);
        Assert.DoesNotContain((2560, 1080), VideoOptions.Resolutions(1920, 1200));
    }

    [Fact]
    public void Resolutions_are_sorted_without_duplicates()
    {
        foreach (var (w, h) in new[] { (1920, 1080), (2560, 1440), (1280, 720), (0, 0) })
        {
            var sizes = VideoOptions.Resolutions(w, h);
            Assert.Equal(sizes.Distinct().Count(), sizes.Count);
            Assert.Equal(sizes.OrderBy(s => s.Width).ThenBy(s => s.Height), sizes);
        }
        Assert.Single(VideoOptions.Resolutions(1280, 720), s => s == (1280, 720));   // native and listed: once
    }

    [Fact]
    public void Unknown_screen_size_offers_the_whole_list()
    {
        // Headless runs and a display server that reports nothing: no filter, no native entry.
        var sizes = VideoOptions.Resolutions(0, 0);
        Assert.Contains((3840, 2160), sizes);
        Assert.Contains((1024, 768), sizes);
        Assert.Contains((VideoOptions.DefaultWidth, VideoOptions.DefaultHeight), sizes);
    }

    [Fact]
    public void Fov_is_clamped_to_its_range()
    {
        Assert.Equal(VideoOptions.MinFov, VideoOptions.ClampFov(10));
        Assert.Equal(VideoOptions.MaxFov, VideoOptions.ClampFov(170));
        Assert.Equal(85, VideoOptions.ClampFov(85));
        Assert.Equal(VideoOptions.DefaultFov, VideoOptions.ClampFov(float.NaN));
        Assert.Equal(70, VideoOptions.DefaultFov);   // today's PlayCamera.GameplayFieldOfView
    }

    [Fact]
    public void Frame_rate_limits_start_with_unlimited()
    {
        Assert.Equal(new[] { 0, 60, 120, 144, 240 }, VideoOptions.FrameRateLimits);
        Assert.Equal(0, VideoOptions.FrameRateIndex(0));
        Assert.Equal(0, VideoOptions.FrameRateIndex(-5));
        Assert.Equal(2, VideoOptions.FrameRateIndex(120));
        Assert.Equal(1, VideoOptions.FrameRateIndex(75));    // a hand-edited value shows as the nearest limit
        Assert.Equal(4, VideoOptions.FrameRateIndex(1000));
    }

    [Fact]
    public void Window_mode_names_round_trip_and_unknown_is_windowed()
    {
        foreach (var mode in Enum.GetValues<WindowModeSetting>())
            Assert.Equal(mode, VideoOptions.ParseMode(VideoOptions.ModeName(mode)));
        Assert.Equal("borderless", VideoOptions.ModeName(WindowModeSetting.Borderless));
        Assert.Equal(WindowModeSetting.Fullscreen, VideoOptions.ParseMode(" Fullscreen "));
        Assert.Equal(WindowModeSetting.Windowed, VideoOptions.ParseMode("exclusive"));
        Assert.Equal(WindowModeSetting.Windowed, VideoOptions.ParseMode(""));
    }

    [Fact]
    public void Subtitle_size_is_clamped_to_its_range()
    {
        Assert.Equal(VideoOptions.MinSubtitleSize, VideoOptions.ClampSubtitleSize(0.2f));
        Assert.Equal(VideoOptions.MaxSubtitleSize, VideoOptions.ClampSubtitleSize(3));
        Assert.Equal(1.25f, VideoOptions.ClampSubtitleSize(1.25f));
        Assert.Equal(1, VideoOptions.ClampSubtitleSize(float.NaN));
    }
}
```

In `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs`, add after `Slot_outside_1_to_3_is_ignored` (before the class's closing brace):
```csharp

    [Fact]
    public void Settings_file_flag_parses_and_is_not_a_batch_flag()
    {
        var args = ViewerArgs.Parse(new[] { "--settings=/tmp/oni check/settings.cfg", "--menu=settings-video" });
        Assert.Equal("/tmp/oni check/settings.cfg", args.SettingsFile);
        Assert.False(args.Batch);
        Assert.Null(ViewerArgs.Parse(Array.Empty<string>()).SettingsFile);
        Assert.Null(ViewerArgs.Parse(new[] { "--settings=" }).SettingsFile);
    }
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~VideoOptionsTests|FullyQualifiedName~ViewerArgsTests"`
Expected: FAIL: the build stops with `error CS0103: The name 'VideoOptions' does not exist in the current context`,
`error CS0246: The type or namespace name 'WindowModeSetting' could not be found` and
`error CS1061: 'ViewerArgs' does not contain a definition for 'SettingsFile'`.

- [ ] **Step 3: The video options and `--settings`**

Create `game/src/Menus/Model/VideoOptions.cs` (the test project links `game/src/Menus/Model/**` since Task 2):
```csharp
using System;
using System.Collections.Generic;
using System.Linq;

namespace OniNextgen.Game.Menus;

/// <summary>How the game's window is shown (<c>[video] mode</c>): a window, a borderless window over the whole screen, or exclusive full screen.</summary>
public enum WindowModeSetting { Windowed, Borderless, Fullscreen }

/// <summary>
/// The choices of the Video and Audio tabs (milestone 6, the rulings "Video" and "Subtitles"): window sizes that fit the
/// screen (16:9, 16:10, 4:3 and 21:9, plus the screen's own), the frame-rate limits, the gameplay camera's vertical
/// field of view and the subtitle size, with the clamps <c>Settings</c> applies to a hand-edited file. Pure C#
/// (no Godot types) so the tests can compile it.
/// </summary>
public static class VideoOptions
{
    /// <summary>The project's window size (<c>project.godot</c>'s viewport size): what <c>[video] width = 0</c> keeps.</summary>
    public const int DefaultWidth = 1600, DefaultHeight = 900;

    public const float MinFov = 50, MaxFov = 100, DefaultFov = 70;

    public const float MinSubtitleSize = 0.75f, MaxSubtitleSize = 1.5f;

    /// <summary>Frames per second at most; 0 = no limit.</summary>
    public static readonly int[] FrameRateLimits = { 0, 60, 120, 144, 240 };

    private static readonly (int Width, int Height)[] Common =
    {
        (1280, 720), (1600, 900), (1920, 1080), (2560, 1440), (3840, 2160),      // 16:9
        (1280, 800), (1440, 900), (1680, 1050), (1920, 1200), (2560, 1600),      // 16:10
        (1024, 768), (1280, 960), (1600, 1200),                                  // 4:3
        (2560, 1080), (3440, 1440),                                              // 21:9
    };

    /// <summary>
    /// The window sizes offered on a <paramref name="screenWidth"/> × <paramref name="screenHeight"/> screen: those of the
    /// list that fit it and the screen's own size, sorted by width then height, each once. An unknown screen (0 × 0: a
    /// headless run) gets the whole list.
    /// </summary>
    public static IReadOnlyList<(int Width, int Height)> Resolutions(int screenWidth, int screenHeight)
    {
        bool known = screenWidth > 0 && screenHeight > 0;
        var sizes = Common.Where(s => !known || s.Width <= screenWidth && s.Height <= screenHeight).ToList();
        if (known) sizes.Add((screenWidth, screenHeight));
        return sizes.Distinct().OrderBy(s => s.Width).ThenBy(s => s.Height).ToList();
    }

    /// <summary>The index in <see cref="FrameRateLimits"/> nearest to <paramref name="fps"/> (0 or less: no limit).</summary>
    public static int FrameRateIndex(int fps)
    {
        if (fps <= 0) return 0;
        int best = 1;
        for (int i = 2; i < FrameRateLimits.Length; i++)
            if (Math.Abs(FrameRateLimits[i] - fps) < Math.Abs(FrameRateLimits[best] - fps)) best = i;
        return best;
    }

    public static float ClampFov(float degrees) => float.IsNaN(degrees) ? DefaultFov : Math.Clamp(degrees, MinFov, MaxFov);

    public static float ClampSubtitleSize(float size) => float.IsNaN(size) ? 1 : Math.Clamp(size, MinSubtitleSize, MaxSubtitleSize);

    /// <summary>The <c>[video] mode</c> value: <c>windowed</c>, <c>borderless</c>, <c>fullscreen</c>.</summary>
    public static string ModeName(WindowModeSetting mode) => mode switch
    {
        WindowModeSetting.Borderless => "borderless",
        WindowModeSetting.Fullscreen => "fullscreen",
        _ => "windowed",
    };

    /// <summary>A <c>[video] mode</c> value (any case, spaces ignored); anything unknown is a window.</summary>
    public static WindowModeSetting ParseMode(string? name) => name?.Trim().ToLowerInvariant() switch
    {
        "borderless" => WindowModeSetting.Borderless,
        "fullscreen" => WindowModeSetting.Fullscreen,
        _ => WindowModeSetting.Windowed,
    };
}
```

In `game/src/ViewerArgs.cs`:
1. In the class summary, after the line `/// the start of every level of the data set in Load (a debug aid).` insert:
```csharp
/// Settings (milestone 6): --settings=FILE reads and writes the settings in FILE instead of the game's user://settings.cfg
/// (checks use a throw-away file); a batch run without it reads the user's settings but never writes them.
```
2. The record's last parameter line becomes:
```csharp
    string? SaveRoot = null, int? Slot = null, bool UnlockAll = false, string? SettingsFile = null)
```
3. In `Parse`, after the line `        Difficulty? difficulty = null;` insert `        string? settingsFile = null;`; after the
   `--unlock-all` branch (`                unlockAll = true;`) insert:
```csharp
            else if (arg.StartsWith("--settings=", StringComparison.Ordinal) && arg.Length > "--settings=".Length)
                settingsFile = arg["--settings=".Length..];
```
4. The constructor call's last line becomes:
```csharp
            aiDebug, navGrid, language, menu, dev, difficulty, saveRoot, slot, unlockAll, settingsFile);
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~VideoOptionsTests|FullyQualifiedName~ViewerArgsTests"`
Expected: PASS: 57 passed (8 `VideoOptionsTests`, 49 `ViewerArgsTests`).

- [ ] **Step 5: The new settings, `Changed` and the settings file**

In `game/src/Settings.cs`:
1. The usings become:
```csharp
using System;
using Godot;
using OniNextgen.Game.Menus;
```
2. In the class summary, replace the line `/// intro video has been seen (<c>[play] intro_seen</c>: it plays once).` with:
```csharp
/// intro video has been seen (<c>[play] intro_seen</c>: it plays once); the subtitles' size (<c>[text] subtitle_size</c>,
/// 0.75–1.5); the video settings (<c>[video]</c>: <c>mode</c> windowed / borderless / fullscreen, <c>width</c> and
/// <c>height</c> of the window, 0 = the project's 1600 × 900, <c>vsync</c>, <c>max_fps</c>, 0 = no limit, and <c>fov</c>,
/// the gameplay camera's vertical field of view, 50–100°), applied in interactive runs only (VideoApplier).
/// <see cref="Save"/> raises <see cref="Changed"/>: the settings screen saves every change at once and Main applies it.
/// A run with <c>--settings=FILE</c> keeps them in that file; a batch run without it never writes (<see cref="Persist"/>).
```
3. After `    public bool IntroSeen { get; set; }` insert:
```csharp

    /// <summary>The subtitles' font size × this (the ruling "Subtitles": 0.75–1.5; messages and consoles keep theirs).</summary>
    public float SubtitleSize { get; set; } = 1;

    /// <summary>The ruling "Video": how the window is shown, its size (0 × 0 = the project default), vsync, the frame-rate limit (0 = none) and the gameplay FOV.</summary>
    public WindowModeSetting WindowMode { get; set; }

    public int WindowWidth { get; set; }

    public int WindowHeight { get; set; }

    public bool Vsync { get; set; } = true;

    public int MaxFps { get; set; }

    public float FieldOfView { get; set; } = VideoOptions.DefaultFov;

    /// <summary>Raised by <see cref="Save"/> (also when nothing is written): whoever applies settings re-reads them.</summary>
    public event Action? Changed;

    /// <summary>The settings file (Godot path or absolute): <c>user://settings.cfg</c>, or <c>--settings=FILE</c>.</summary>
    public string Path { get; private set; } = FilePath;

    /// <summary><see cref="Save"/> writes the file (false: a batch run without <c>--settings</c>, which never touches the player's settings).</summary>
    public bool Persist { get; private set; } = true;
```
4. Replace the first lines of `Load`:
```csharp
    public static Settings Load()
    {
        var settings = new Settings();
        var config = new ConfigFile();
        if (config.Load(FilePath) == Error.Ok)
```
with:
```csharp
    public static Settings Load() => Load(null, persist: true);

    /// <summary>Reads <paramref name="path"/> (null: <c>user://settings.cfg</c>); <paramref name="persist"/> false makes <see cref="Save"/> write nothing.</summary>
    public static Settings Load(string? path, bool persist)
    {
        var settings = new Settings { Path = path ?? FilePath, Persist = persist };
        var config = new ConfigFile();
        if (config.Load(settings.Path) == Error.Ok)
```
5. In `Load`, after `            settings.IntroSeen = config.GetValue("play", "intro_seen", false).AsBool();` insert:
```csharp
            settings.SubtitleSize = VideoOptions.ClampSubtitleSize((float)config.GetValue("text", "subtitle_size", 1f).AsDouble());
            settings.WindowMode = VideoOptions.ParseMode(config.GetValue("video", "mode", "windowed").AsString());
            int width = config.GetValue("video", "width", 0).AsInt32(), height = config.GetValue("video", "height", 0).AsInt32();
            bool sized = width >= 320 && height >= 200 && width <= 16384 && height <= 16384;
            (settings.WindowWidth, settings.WindowHeight) = sized ? (width, height) : (0, 0);
            settings.Vsync = config.GetValue("video", "vsync", true).AsBool();
            settings.MaxFps = Math.Clamp(config.GetValue("video", "max_fps", 0).AsInt32(), 0, 1000);
            settings.FieldOfView = VideoOptions.ClampFov((float)config.GetValue("video", "fov", VideoOptions.DefaultFov).AsDouble());
```
6. In `Save`, replace the line `        config.Save(FilePath);` with:
```csharp
        config.SetValue("text", "subtitle_size", SubtitleSize);
        config.SetValue("video", "mode", VideoOptions.ModeName(WindowMode));
        config.SetValue("video", "width", WindowWidth);
        config.SetValue("video", "height", WindowHeight);
        config.SetValue("video", "vsync", Vsync);
        config.SetValue("video", "max_fps", MaxFps);
        config.SetValue("video", "fov", FieldOfView);
        if (Persist && config.Save(Path) is var error && error != Error.Ok) GD.PushWarning($"settings: {Path} not written: {error}");
        Changed?.Invoke();
```

- [ ] **Step 6: Subtitle size, the camera's field of view and the video applier**

In `game/src/HudLayer.cs`:
1. In the class summary, replace `/// centre, above the messages; R-SubtitlesOn; switchable);</item>` with:
```csharp
/// centre, above the messages; R-SubtitlesOn; switchable; their font × <see cref="Settings.SubtitleSize"/>, milestone 6);</item>
```
2. In `DrawCanvas`, replace `        DrawSubtitle(c, world, size, tick, text, bar, messagesTop);` with:
```csharp
        // The subtitle size (milestone 6) scales the subtitles only; messages keep the original's size.
        var subtitles = Settings.SubtitleSize == 1 ? text : UiFonts.At(MessageSize, false, TextScaleOf(size.Y) * Settings.SubtitleSize);
        DrawSubtitle(c, world, size, tick, subtitles, bar, messagesTop);
```

In `game/src/PlayCamera.cs`:
1. The constant's summary becomes `/// <summary>The gameplay camera's vertical field of view (degrees): the default of <see cref="FieldOfView"/>.</summary>`.
2. After `    private bool _placed;` insert `    private float _fieldOfView = GameplayFieldOfView;`.
3. In `ApplyDirector`, `                _camera.Fov = GameplayFieldOfView;` becomes `                _camera.Fov = FieldOfView;` and
   `        _camera.Fov = director.FieldOfView ?? GameplayFieldOfView;` becomes `        _camera.Fov = director.FieldOfView ?? FieldOfView;`.
4. Before `    /// <summary>Excludes the character's own body from the arm's cast (replaces the body of an earlier Play).</summary>` insert:
```csharp
    /// <summary>
    /// The gameplay camera's vertical field of view in degrees (milestone 6, <c>[video] fov</c>; set at once, also while a
    /// cutscene camera shows, which keeps its own). A director pose without a field of view uses it too.
    /// </summary>
    public float FieldOfView
    {
        get => _fieldOfView;
        set
        {
            _fieldOfView = value;
            if (!_directed) _camera.Fov = value;
        }
    }

```

Create `game/src/VideoApplier.cs`:
```csharp
using Godot;
using OniNextgen.Game.Menus;

namespace OniNextgen.Game;

/// <summary>
/// Applies the video settings (milestone 6, the ruling "Video") to the window and the engine: the window mode
/// (windowed; borderless = Godot's full-screen window; fullscreen = exclusive full screen), the window's size (windowed
/// only, centred on its screen; 0 × 0 leaves the size as it is), vsync and <see cref="Engine.MaxFps"/>. Only what changed
/// since the last call is applied, so a volume change does not snap a window the player has resized. Main calls it at
/// start and on every <see cref="Settings.Changed"/> of an interactive run; batch runs never call it (screenshots and
/// FPS checks stay reproducible).
/// </summary>
public static class VideoApplier
{
    private static WindowModeSetting? _mode;
    private static (int Width, int Height)? _size;
    private static bool? _vsync;
    private static int? _maxFps;

    public static void Apply(Settings settings)
    {
        bool modeChanged = _mode != settings.WindowMode;
        if (modeChanged)
        {
            DisplayServer.WindowSetMode(settings.WindowMode switch
            {
                WindowModeSetting.Borderless => DisplayServer.WindowMode.Fullscreen,
                WindowModeSetting.Fullscreen => DisplayServer.WindowMode.ExclusiveFullscreen,
                _ => DisplayServer.WindowMode.Windowed,
            });
            _mode = settings.WindowMode;
        }
        var size = (settings.WindowWidth, settings.WindowHeight);
        if (settings.WindowMode == WindowModeSetting.Windowed && size.WindowWidth > 0 && (modeChanged || _size != size))
        {
            var window = new Vector2I(size.WindowWidth, size.WindowHeight);
            DisplayServer.WindowSetSize(window);
            var screen = DisplayServer.ScreenGetUsableRect(DisplayServer.WindowGetCurrentScreen());
            DisplayServer.WindowSetPosition(screen.Position + (screen.Size - window) / 2);
            _size = size;
        }
        if (_vsync != settings.Vsync)
        {
            DisplayServer.WindowSetVsyncMode(settings.Vsync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
            _vsync = settings.Vsync;
        }
        if (_maxFps != settings.MaxFps)
        {
            Engine.MaxFps = settings.MaxFps;
            _maxFps = settings.MaxFps;
        }
    }
}
```

- [ ] **Step 7: Our words for the settings**

Append to `game/text/strings.tsv` (a blank line, then):
```
# The settings screen (milestone 6 Task 7).
settings.title	Settings	Настройки
settings.tab.controls	Controls	Управление
settings.tab.audio	Audio	Звук
settings.tab.gameplay	Gameplay	Игра
settings.tab.video	Video	Видео
settings.hint	Tab, Shift+Tab or LB, RB: switch tabs · Changes apply and are saved at once	Tab, Shift+Tab или LB, RB: вкладки · Изменения применяются и сохраняются сразу
settings.controls.note	Rebinding the keys and the gamepad will be here.\nThe pause menu's Controls page lists the current keys.	Здесь появится переназначение клавиш и геймпада.\nТекущие клавиши — на странице «Управление» в меню паузы.
settings.audio.master	Master volume	Общая громкость
settings.audio.music	Music	Музыка
settings.audio.effects	Effects	Эффекты
settings.audio.voice	Voices	Голоса
settings.audio.subtitles	Subtitles	Субтитры
settings.audio.subtitle_size	Subtitle size	Размер субтитров
settings.gameplay.language	Language	Язык
settings.language.auto	System language	Язык системы
settings.language.en	English	English
settings.language.ru	Русский	Русский
settings.gameplay.difficulty	Difficulty of this game	Сложность этой игры
settings.gameplay.no_slot	—	—
settings.gameplay.auto_reload	Reload on an empty trigger	Перезарядка при пустом магазине
settings.gameplay.awareness	Enemy awareness marks	Метки внимания врагов
settings.gameplay.enemy_bars	Enemy health bars	Полоски здоровья врагов
settings.gameplay.target_marker	Objective marker	Маркер цели
settings.gameplay.hud_mirror	Mirror the HUD	Зеркальный интерфейс
settings.gameplay.hud_scale	HUD size	Размер интерфейса
settings.video.mode	Display	Режим экрана
settings.video.windowed	Window	В окне
settings.video.borderless	Borderless full screen	Полный экран без рамки
settings.video.fullscreen	Exclusive full screen	Исключительный полный экран
settings.video.resolution	Window size	Размер окна
settings.video.vsync	Vertical sync	Вертикальная синхронизация
settings.video.max_fps	Frame-rate limit	Ограничение частоты кадров
settings.video.fps_none	No limit	Без ограничения
settings.video.fps_60	60 FPS	60 кадров/с
settings.video.fps_120	120 FPS	120 кадров/с
settings.video.fps_144	144 FPS	144 кадра/с
settings.video.fps_240	240 FPS	240 кадров/с
settings.video.fov	Field of view	Угол обзора
```
(Each row is `key<TAB>English<TAB>Russian`; the separators are real tab characters.)

- [ ] **Step 8: The settings screen**

Create `game/src/Menus/SettingsScreen.cs`:
```csharp
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using OniNextgen.Formats.Templates;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The settings screen (milestone 6, spec §3.5; the rulings "Video", "Subtitles", "Language default"): four tabs —
/// Controls (rebinding comes with Task 9: a note until then), Audio (master, music, effects and voice volumes, subtitles
/// and their size), Gameplay (language, the slot's difficulty read-only, automatic reload, awareness marks, enemy bars,
/// objective marker, mirrored HUD, HUD size) and Video (display mode, window size, vsync, frame-rate limit, field of
/// view). Every change is written to <see cref="Settings"/> and saved at once (<see cref="Settings.Save"/> raises
/// <see cref="Settings.Changed"/>, on which Main applies the video settings); volumes, subtitles and the HUD read the
/// settings live, and a language change switches every open screen. Tab / Shift+Tab, the pad's LB / RB or a click on a
/// tab switch tabs; Back (Esc, the pad's B, the Back button) returns to the menu it came from. Over Play (from the pause
/// menu) the frozen game shows dimmed behind it.
/// </summary>
public sealed partial class SettingsScreen : MenuScreen
{
    private static readonly Rect2 PanelRect = new(100, 36, 1080, 648);
    private const float RowX = 170, RowWidth = 940, RowTop = 180, RowStep = 48, RowHeight = 40, TabTop = 96, TabHeight = 44;

    /// <summary>The Choice keys of <see cref="VideoOptions.FrameRateLimits"/>, in its order.</summary>
    private static readonly string[] FrameRateKeys =
    {
        "settings.video.fps_none", "settings.video.fps_60", "settings.video.fps_120", "settings.video.fps_144", "settings.video.fps_240",
    };

    /// <summary>The tabs' labels, in the order of <see cref="MenuScreenIds.SettingsTabs"/>.</summary>
    private static readonly string[] TabKeys = { "settings.tab.controls", "settings.tab.audio", "settings.tab.gameplay", "settings.tab.video" };

    private static readonly string[] LanguageSettings = { "", "en", "ru" };

    private readonly Settings _settings;
    private readonly bool _overPlay;
    private readonly List<MenuWidget>[] _tabs = { new(), new(), new(), new() };
    private readonly IReadOnlyList<(int Width, int Height)> _sizes;
    private int _tab;

    /// <param name="difficulty">The difficulty of the story game being played (shown read-only), or null outside one.</param>
    /// <param name="tab">The first tab (<see cref="MenuScreenIds.SettingsTabs"/>: 0 controls, 1 audio, 2 gameplay, 3 video).</param>
    public SettingsScreen(Settings settings, Difficulty? difficulty, bool overPlay, int tab = 0)
    {
        _settings = settings;
        _overPlay = overPlay;
        var s = settings;

        // Audio. The volumes keep the settings file's range (0–200 %, 100 % = the original's level).
        Volume("master", "settings.audio.master", 0, s.MasterVolume, v => s.MasterVolume = v);
        Volume("music", "settings.audio.music", 1, s.MusicVolume, v => s.MusicVolume = v);
        Volume("effects", "settings.audio.effects", 2, s.EffectsVolume, v => s.EffectsVolume = v);
        Volume("voice", "settings.audio.voice", 3, s.DialogueVolume, v => s.DialogueVolume = v);
        Switch(1, "subtitles", "settings.audio.subtitles", 4, s.Subtitles, v => s.Subtitles = v);
        Row(1, new Slider("subtitle_size", "settings.audio.subtitle_size", 5, VideoOptions.MinSubtitleSize, VideoOptions.MaxSubtitleSize, 0.05f,
            s.SubtitleSize)).Changed += v => Save(() => s.SubtitleSize = v);

        // Gameplay.
        Row(2, new Choice("language", "settings.gameplay.language", 0, new[] { "settings.language.auto", "settings.language.en", "settings.language.ru" },
            Math.Max(0, Array.IndexOf(LanguageSettings, s.Language)))).Changed += i => Save(() =>
        {
            s.Language = LanguageSettings[i];
            Strings.Current = StringTable.ParseSetting(s.Language) ?? StringTable.DefaultFor(OS.GetLocaleLanguage());
        });
        string difficultyKey = difficulty switch
        {
            Difficulty.Easy => "difficulty.easy",
            Difficulty.Normal => "difficulty.normal",
            Difficulty.Hard => "difficulty.hard",
            _ => "settings.gameplay.no_slot",
        };
        Row(2, new Choice("difficulty", "settings.gameplay.difficulty", 1, new[] { difficultyKey }, 0)).SetEnabled("difficulty", false);
        Switch(2, "auto_reload", "settings.gameplay.auto_reload", 2, s.AutoReload, v => s.AutoReload = v);
        Switch(2, "awareness", "settings.gameplay.awareness", 3, s.AwarenessIndicator, v => s.AwarenessIndicator = v);
        Switch(2, "enemy_bars", "settings.gameplay.enemy_bars", 4, s.EnemyBars, v => s.EnemyBars = v);
        Switch(2, "target_marker", "settings.gameplay.target_marker", 5, s.TargetMarker, v => s.TargetMarker = v);
        Switch(2, "hud_mirror", "settings.gameplay.hud_mirror", 6, s.HudMirror, v => s.HudMirror = v);
        Row(2, new Slider("hud_scale", "settings.gameplay.hud_scale", 7, Settings.MinHudScale, Settings.MaxHudScale, 0.05f, s.HudScale,
            v => v.ToString("0.00", CultureInfo.InvariantCulture))).Changed += v => Save(() => s.HudScale = v);

        // Video. The window size list holds the stored size (or the window's) even when the screen is smaller.
        Row(3, new Choice("mode", "settings.video.mode", 0, new[] { "settings.video.windowed", "settings.video.borderless", "settings.video.fullscreen" },
            (int)s.WindowMode)).Changed += i => Save(() =>
        {
            s.WindowMode = (WindowModeSetting)i;
            SetItemEnabled("resolution", s.WindowMode == WindowModeSetting.Windowed);
        });
        var screen = DisplayServer.ScreenGetSize(DisplayServer.WindowGetCurrentScreen());
        var window = DisplayServer.WindowGetSize();
        (int Width, int Height) shown = s.WindowWidth > 0 ? (s.WindowWidth, s.WindowHeight)
            : window.X > 0 ? (window.X, window.Y) : (VideoOptions.DefaultWidth, VideoOptions.DefaultHeight);
        _sizes = VideoOptions.Resolutions(screen.X, screen.Y).Append(shown).Distinct().OrderBy(z => z.Width).ThenBy(z => z.Height).ToList();
        var resolution = Row(3, new Choice("resolution", "settings.video.resolution", 1,
            _sizes.Select(z => $"{z.Width} × {z.Height}").ToList(), _sizes.ToList().IndexOf(shown), optionsAreKeys: false));
        resolution.Changed += i => Save(() => (s.WindowWidth, s.WindowHeight) = _sizes[i]);
        resolution.SetEnabled("resolution", s.WindowMode == WindowModeSetting.Windowed);
        Switch(3, "vsync", "settings.video.vsync", 2, s.Vsync, v => s.Vsync = v);
        Row(3, new Choice("max_fps", "settings.video.max_fps", 3, FrameRateKeys, VideoOptions.FrameRateIndex(s.MaxFps))).Changed += i =>
            Save(() => s.MaxFps = VideoOptions.FrameRateLimits[i]);
        Row(3, new Slider("fov", "settings.video.fov", 4, VideoOptions.MinFov, VideoOptions.MaxFov, 5, s.FieldOfView,
            v => v.ToString("0", CultureInfo.InvariantCulture) + "°")).Changed += v => Save(() => s.FieldOfView = v);

        Add(new MenuButton("back", "menu.back", 20), new Rect2((MenuLayout.Width - 300) / 2, PanelRect.End.Y - 96, 300, 46)).Pressed += () => Canvas?.Pop();
        ShowTab(Math.Clamp(tab, 0, _tabs.Length - 1));
    }

    public override bool ShowsBackground => !_overPlay;

    public override MenuPage BuildPage()
    {
        var page = Page("settings", tabs: MenuScreenIds.SettingsTabs);
        page.Tab = _tab;
        return page;
    }

    public override void TabChanged(int tab)
    {
        ShowTab(tab);
        ItemsChanged();
    }

    /// <summary>A click on a tab's header selects it (the keys and the pad cycle through <see cref="MenuCommand.NextTab"/>).</summary>
    public override void _GuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click) return;
        for (int i = 0; i < _tabs.Length; i++)
        {
            if (!ToWindow(TabRect(i)).HasPoint(click.Position) || i == _tab) continue;
            if (Canvas?.Top == this && Canvas.Navigator.Top is { } page) page.Tab = i;
            UiSounds.Focus();
            TabChanged(i);
            AcceptEvent();
            return;
        }
    }

    public override void _Draw()
    {
        float s = UiScale;
        if (_overPlay) DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0.01f, 0.03f, 0.75f));
        var panel = ToWindow(PanelRect);
        UiSkin.DrawPanel(this, panel, s);
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 18) * s, Strings.Get("settings.title"), UiSkin.FontSize(30, s),
            UiSkin.Text, HorizontalAlignment.Center, bold: true);
        // The tabs: the shown one lit with an orange bar under it, the others darker (the focus marker stays on the rows).
        for (int i = 0; i < _tabs.Length; i++)
        {
            var rect = ToWindow(TabRect(i));
            UiSkin.DrawButton(this, rect, Strings.Get(TabKeys[i]), i == _tab ? UiSkin.ButtonLook.Normal : UiSkin.ButtonLook.Pressed, s);
            if (i == _tab) DrawRect(new Rect2(rect.Position.X + 12 * s, rect.End.Y + 4 * s, rect.Size.X - 24 * s, 3 * s), UiSkin.Text);
        }
        if (_tab == 0)
        {
            var lines = Strings.Get("settings.controls.note").Split('\n');
            for (int i = 0; i < lines.Length; i++)
                UiSkin.DrawText(this, ToWindow(new Rect2(MenuLayout.Width / 2, RowTop + 40 + 30 * i, 0, 0)).Position, lines[i], UiSkin.FontSize(18, s),
                    UiSkin.Accent, HorizontalAlignment.Center);
        }
        UiSkin.DrawText(this, ToWindow(new Rect2(MenuLayout.Width / 2, PanelRect.End.Y - 38, 0, 0)).Position, Strings.Get("settings.hint"),
            UiSkin.FontSize(14, s), UiSkin.TextDisabled, HorizontalAlignment.Center);
    }

    private static Rect2 TabRect(int i)
    {
        const float gap = 12;
        float width = (RowWidth - 3 * gap) / 4;
        return new Rect2(RowX + i * (width + gap), TabTop, width, TabHeight);
    }

    private void ShowTab(int tab)
    {
        _tab = tab;
        for (int i = 0; i < _tabs.Length; i++)
            foreach (var widget in _tabs[i])
                widget.Visible = i == tab;
        Redraw();
    }

    private T Row<T>(int tab, T widget) where T : MenuWidget
    {
        Add(widget, new Rect2(RowX, RowTop + widget.Row * RowStep, RowWidth, RowHeight));
        _tabs[tab].Add(widget);
        return widget;
    }

    private void Volume(string id, string labelKey, int row, float value, Action<float> set) =>
        Row(1, new Slider(id, labelKey, row, 0, 2, 0.05f, value)).Changed += v => Save(() => set(v));

    private void Switch(int tab, string id, string labelKey, int row, bool value, Action<bool> set) =>
        Row(tab, new Toggle(id, labelKey, row, value)).Changed += v => Save(() => set(v));

    /// <summary>Applies a change to the settings and saves them (which raises <see cref="Settings.Changed"/>).</summary>
    private void Save(Action change)
    {
        change();
        _settings.Save();
        Redraw();
    }
}
```

- [ ] **Step 9: Main opens Settings and applies it**

In `game/src/Main.cs`:
1. Replace `    private readonly Settings _settings = Settings.Load();` with `    private readonly Settings _settings;`, and insert
   before `    public override void _Ready()`:
```csharp
    /// <summary>
    /// The settings: <c>--settings=FILE</c>, else <c>user://settings.cfg</c>; a batch run without <c>--settings</c> reads
    /// the player's file but never writes it (milestone 6: checks and screenshots leave the player's settings alone).
    /// </summary>
    public Main() => _settings = Settings.Load(_args.SettingsFile, persist: _args.SettingsFile is not null || !_args.Batch);

```
   (`_args` is a field initializer, so it is parsed before the constructor body runs.)
2. In `_Ready`, after `        UiFonts.Classic = _settings.ClassicBitmapFont;` insert:
```csharp
        // The video settings (milestone 6): at start and on every change, in interactive runs only (batch runs keep the
        // project's window, vsync, no frame-rate limit and the 70° camera, so screenshots and FPS checks stay as they were).
        _settings.Changed += ApplySettings;
        ApplySettings();
```
3. In `OpenMenuFromArgs`, replace
```csharp
        if (_args.Menu is { } name && !MenuScreenIds.TryParse(name, out id, out _))
```
   with
```csharp
        int tab = 0;
        if (_args.Menu is { } name && !MenuScreenIds.TryParse(name, out id, out tab))
```
   and in its `switch`, before `            case MenuScreenId.Pause:` insert:
```csharp
            case MenuScreenId.Settings:
                _menu.Push(SettingsPage(tab, overPlay: false));
                break;
```
4. In `OpenMenuOverPlay`, replace from `        if (!MenuScreenIds.TryParse(name, out var id, out _) || …` to the end of the method body with:
```csharp
        if (!MenuScreenIds.TryParse(name, out var id, out int tab) || id is not (MenuScreenId.Pause or MenuScreenId.Help or MenuScreenId.Settings))
        {
            GD.PushWarning($"--menu={name}: only pause, help and settings open over Play");
            return;
        }
        ShowPauseMenu();
        if (id == MenuScreenId.Help) _menu.Push(new HelpScreen(overPlay: true));
        if (id == MenuScreenId.Settings) _menu.Push(SettingsPage(tab, overPlay: true));
```
5. `ShowMainMenu`'s summary becomes `/// <summary>The main menu: New Game, Continue, Load, Settings and Quit work; Movies and Training Room come with their tasks.</summary>`;
   after `        main.LoadChosen += () => _menu.Push(SlotList(SlotPurpose.Load));` insert:
```csharp
        main.SetItemEnabled("settings", true);
        main.SettingsChosen += () => _menu.Push(SettingsPage(0, overPlay: false));
```
6. In `ShowPauseMenu`, after `        pause.Help += () => _menu.Push(new HelpScreen(overPlay: true));` insert:
```csharp
        pause.SetItemEnabled("settings", true);
        pause.Settings += () => _menu.Push(SettingsPage(0, overPlay: true));
```
7. Before the summary of `QuitToMainMenu` (`    /// Quit to main menu (the pause menu, the death screen, the end of the last level): …`) insert:
```csharp
    /// <summary>The settings screen on <paramref name="tab"/>; over a story game it shows that game's difficulty.</summary>
    private SettingsScreen SettingsPage(int tab, bool overPlay) =>
        new(_settings, _play.Active && _session is { Kind: PlayModeKind.Story, SlotNumber: not null } session ? session.Difficulty : null, overPlay, tab);

    /// <summary>
    /// A setting changed (or the settings were saved): the window, vsync, the frame-rate limit and the gameplay camera's
    /// field of view follow at once in an interactive run (volumes, subtitles and the HUD read the settings themselves).
    /// </summary>
    private void ApplySettings()
    {
        if (_args.Batch) return;
        VideoApplier.Apply(_settings);
        _play.Camera.FieldOfView = _settings.FieldOfView;
    }

```

- [ ] **Step 10: Build, run the whole suite and every check**

Run: `dotnet build game/OniNextgen.Game.csproj`, then `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`
Expected: the game builds with 0 errors and 0 warnings; 1543 passed and 217 skipped without the data (1760 tests); 1760
passed with it.

Run: walk, duel, range, script, playthrough and ai checks headless (as in Task 1, Step 10).
Expected: each exits 0 with the same lines as after Task 6 (30 `ok` walk lines, 12 duel lines, 22 range lines, 28 script-check lines with `errors=0`, both playthrough lines `stages 16/16 level 2 opening reached at tick 38801 errors=0`, ai-check level 1 `stages 6/6 finished at tick 6968` on both sets and level 2 `stages 4/4` at tick 5711 (AE) / 5709 (vanilla)): batch runs never apply the video
settings and the HUD with a subtitle size of 1 draws exactly as before.

- [ ] **Step 11: Changes apply at once and persist, in a throw-away settings file**

A throw-away driver (never committed) feeds the settings screen the menu commands a player's keys would send
(`MenuCanvas.Command`; 0 Up, 1 Down, 2 Left, 3 Right, 4 Accept, 5 Back, 6 NextTab), then prints what the engine now
has and the file:
```bash
CHECK="$(mktemp -d)"
cat > "$CHECK/settings_check.gd" <<'EOF'
extends SceneTree
# Task 7's check driver (never committed): starts the main scene with the run's arguments, waits for the menu, feeds
# MenuCanvas.Command the commands in $STEPS, then prints the engine's frame-rate limit, vsync and the play camera's FOV
# and the settings file $CHECK_FILE, and quits.
var main: Node
var frame := 0
var steps: PackedStringArray
var done := false

func _initialize() -> void:
	steps = OS.get_environment("STEPS").split(",", false)
	main = load("res://scenes/Main.tscn").instantiate()
	root.add_child(main)

func _process(_delta: float) -> bool:
	frame += 1
	var canvas := main.get_node_or_null("Menus")
	if done or canvas == null or not canvas.visible or frame < 30:
		return false
	if steps.size() > 0:
		canvas.Command(int(steps[0]))
		steps.remove_at(0)
		return false
	done = true
	var camera: Camera3D = main.get_node("Play/PlayCamera/Camera")
	print("check: max_fps=%d vsync=%d fov=%.0f" % [Engine.max_fps, DisplayServer.window_get_vsync_mode(), camera.fov])
	var path := OS.get_environment("CHECK_FILE")
	if path != "":
		print("check: file\n" + FileAccess.get_file_as_string(path))
	quit(0)
	return false
EOF
cp "$CHECK/settings_check.gd" game/settings_check.gd
SAVES="$(mktemp -d)"; CFG="$CHECK/settings.cfg"
# 1. Audio: master −20 %, subtitles off, subtitle size 110 %; Gameplay: language English then Russian, auto-reload on;
#    Video: vsync off, 60 FPS limit, FOV 80. An interactive (non-batch) headless run, so the video settings apply.
STEPS="2,2,2,2,1,1,1,1,4,1,3,3,6,3,3,1,4,6,1,1,4,1,3,1,3,3" CHECK_FILE="$CFG" ONI_DATA="$ONI_DATA_AE" godot-mono --headless --path game \
  -s res://settings_check.gd -- --menu=settings-audio --settings="$CFG" --save-root="$SAVES" --no-intro 2>&1 | grep -E "^check|^\[|^[a-z_]+="
# 2. A restart with the same file: everything comes back and applies at start.
STEPS="" ONI_DATA="$ONI_DATA_AE" godot-mono --headless --path game -s res://settings_check.gd -- --menu=settings-video \
  --settings="$CFG" --save-root="$SAVES" --no-intro 2>&1 | grep -E "^check|^strings"
# 3. A batch run (--screenshot, never taken: the driver quits first) without --settings changes the master volume:
#    nothing is written to the player's settings, and the video settings are not applied.
ls "$HOME/Library/Application Support/Godot/app_userdata/oni-nextgen/settings.cfg" 2>/dev/null | shasum > "$CHECK/before.txt"
STEPS="2,2" ONI_DATA="$ONI_DATA_AE" godot-mono --headless --path game -s res://settings_check.gd -- --menu=settings-audio \
  --save-root="$SAVES" --screenshot="$CHECK/never.png" --settle=100000 2>&1 | grep -E "^check"
ls "$HOME/Library/Application Support/Godot/app_userdata/oni-nextgen/settings.cfg" 2>/dev/null | shasum | diff - "$CHECK/before.txt" && echo player-settings-untouched
rm -f game/settings_check.gd game/settings_check.gd.uid
git status --short game   # nothing from the driver
```
(On Linux the user folder is `~/.local/share/godot/app_userdata/oni-nextgen`; if the player has a `settings.cfg`, compare
its `shasum` before and after instead of its listing.) Expected, measured: run 1 prints `check: max_fps=60 vsync=1 fov=80`
(the headless display server always reports vsync 1) and the file with `master=0.8`, `subtitles=false`,
`language="ru"`, `subtitle_size=1.1`, `auto_reload=true`, and `[video]` `mode="windowed"`, `width=0`, `height=0`,
`vsync=false`, `max_fps=60`, `fov=80.0`; run 2 prints `strings: … language Ru` and `check: max_fps=60 vsync=1 fov=80`
(applied at start); run 3 prints `check: max_fps=0 vsync=1 fov=70` and `player-settings-untouched`.

- [ ] **Step 12: Look at the screen**

```bash
printf '[video]\nmode="fullscreen"\nwidth=1920\nheight=1080\nmax_fps=60\nfov=95.0\n[text]\nsubtitle_size=1.5\n' > "$CHECK/fullscreen.cfg"
shasum "$CHECK/fullscreen.cfg" > "$CHECK/fullscreen.sha"
for tab in controls audio gameplay video; do for lang in en ru; do
  ONI_DATA="$ONI_DATA_AE" godot-mono --resolution 1280x720 --path game -- --menu=settings-$tab --language=$lang \
    --save-root="$SAVES" --settings="$CHECK/fullscreen.cfg" --screenshot="$SHOTS/t7-settings-$tab-$lang.png"
done; done
for r in 1024x768 2560x1080; do
  ONI_DATA="$ONI_DATA_AE" godot-mono --resolution $r --path game -- --menu=settings-gameplay --language=ru --save-root="$SAVES" \
    --settings="$CHECK/fullscreen.cfg" --screenshot="$SHOTS/t7-settings-gameplay-ru-$r.png"
done
ONI_DATA="$ONI_DATA_AE" godot-mono --resolution 1280x720 --path game -- --level=1 --play --menu=settings-audio --language=en \
  --save-root="$SAVES" --settings="$CHECK/fullscreen.cfg" --settle=200 --screenshot="$SHOTS/t7-settings-over-play.png"
shasum -c "$CHECK/fullscreen.sha"
for f in "$SHOTS"/t7-*.png; do sips -g pixelWidth -g pixelHeight "$f" | tail -2 | tr '\n' ' '; echo; done
```
Expected: every 1280×720 run's PNG is 1280 × 720 although the file says fullscreen 1920 × 1080 (batch runs ignore the
stored video settings), the others 1024 × 768 and 2560 × 1080; `fullscreen.cfg: OK` (screenshots write nothing). In
each picture: the panel titled "Settings" / «Настройки», four tab headers (Controls, Audio, Gameplay, Video /
Управление, Звук, Игра, Видео) with the shown one lit and underlined in orange, the rows of that tab with the first
focused (orange arrow, lit row), Back at the bottom and the hint line under it. Audio: four volume bars at 100 %,
Subtitles On, Subtitle size 150 %. Gameplay: language «Язык системы», «Сложность этой игры» greyed with «—», four
switches (reload off, the other three on), mirror off, HUD size 0.60. Video: «Исключительный полный экран», window size
1920 × 1080 greyed (not windowed), vsync on, «60 кадров/с», FOV 95°. Controls: the two-line note, Back focused. Russian
fits at 1024 × 768; at 2560 × 1080 the safe area is centred. Over Play: the frozen level dimmed behind the panel,
"Difficulty of this game" not shown (Audio tab), the overlay's FPS above 60 (measured 111).

- [ ] **Step 13: Use it (the engineer, interactively)**

With a throw-away settings file and save root (`ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- --settings="$CHECK/play.cfg"
--save-root="$SAVES" --no-intro`): Settings from the main menu; Tab, Shift+Tab and clicks switch tabs; a lowered
effects volume is heard on the next menu tick; language Русский switches the screen and the main menu under it at
once; display Borderless and Exclusive full screen and back to Window switch the window, a window size resizes and
centres it; vsync off with No limit shows a higher FPS in the overlay (F3), 60 FPS caps it; New game → a slot → Normal
→ Esc → Settings shows "Difficulty of this game: Normal"; FOV 100 widens the play camera after Resume while the level
1 opening's cutscene camera keeps its own; subtitles off hide the opening's subtitles, 150 % enlarges them; HUD size
and Mirror the HUD change the dials; Back returns to the pause menu. Quit, start again with the same flags: every value
is back. `cat "$CHECK/play.cfg"` shows them.

- [ ] **Step 14: Commit**

```bash
git add game/src/Menus/SettingsScreen.cs game/src/Menus/Model/VideoOptions.cs game/src/VideoApplier.cs game/src/Settings.cs \
  game/src/HudLayer.cs game/src/PlayCamera.cs game/src/Main.cs game/src/ViewerArgs.cs game/text/strings.tsv \
  tests/OniNextgen.Formats.Tests/Menus/VideoOptionsTests.cs tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs
git commit -m "Settings: Audio, Gameplay and Video tabs, applied at once and saved; --settings=FILE" \
  -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 8: The input bindings model

Pure rebindable actions, their defaults, the conflict swap, reset and storage (rulings "Rebindable actions",
"Conflicts"; Review Focus 2). No Godot change: Task 9 registers the input map from this model and builds the Controls
tab on it.

Measured and ruled while building this task (recorded in the Rulings):
- **Godot's integer codes** were read from GodotSharp 4.7.2 (a throw-away console program printing `(long)Key.Escape`
  and the others): Esc 4194305, Tab 4194306, Enter 4194309, keypad Enter 4194310, Left/Up/Right/Down
  4194319–4194322, Shift 4194325, Ctrl 4194326, Alt 4194328, Caps Lock 4194329, F1 4194332 … F12 4194343, Space 32,
  letters their ASCII capitals; mouse Left 1, Right 2, Middle 3, wheel up 4, down 5; `JoyButton` A 0, B 1, X 2, Y 3,
  Back 4, Start 6, L3 7, R3 8, LB 9, RB 10, D-pad up/down/left/right 11–14; `JoyAxis` left X/Y 0/1, right X/Y 2/3,
  triggers left/right 4/5. They are `public const int`s of `ActionCatalog` (`KeyEscape`, `MouseLeft`, `PadA`,
  `AxisTriggerRight`…), pinned by the tests.
- **The catalogue** lists 26 rebindable actions in the Controls tab's order: the four moves, walk, sprint, jump,
  crouch, punch, kick, fire, alternate fire (`fire2`), reload, swap, drop weapon, use, hypo, objective, HUD help
  (`hud_help`), camera zoom in/out, skip, then the pad-only `look_left/right/up/down`. Defaults are 5a's keys (W/Up,
  S/Down, A/Left, D/Right, Alt, Caps Lock, Space, Shift/C, F, right/left/middle mouse button, R, Q, E, Ctrl, Tab, O, H,
  the wheel, Enter/keypad Enter for skip — Esc is the fixed pause/back key now) and the ruling's pad layout. **Required**
  (restored when left without a keyboard/mouse input): the four moves, jump, punch, kick, fire, use. Labels are our own
  `action.<name>` strings, added to `strings.tsv` here (the table test then checks every one; Task 9's Controls tab
  uses them). Fixed actions: `respawn`, `weapon_rack`, the seven `spar_*`, `labels`, `script_console`, `pause`.
- **What "unbound" flags.** `Unbound(pad: false)` lists every action but the pad-only ones that has no keyboard/mouse
  input; `Unbound(pad: true)` lists the actions whose **default** has a pad input and that now have none (zoom, HUD
  help have no pad default and are not flagged). `BindResult.OtherLeftUnbound` is literal: the action that gave its
  input up has nothing left in that family.
- **Swap details.** Binding the input an action already holds is a no-op; binding the action's own other keyboard slot
  swaps its two slots (no `SwappedWith`); binding `InputBinding.None` clears the slot; an unknown action, a reserved key
  (Esc, F1–F12) or an input of the wrong family (a pad input in a keyboard slot, a key or mouse button in the pad slot,
  any keyboard input for a pad-only action) is refused with `RefusedKey` = the input encoded and nothing changes.
- **Reset** sets an action's slots to its defaults and clears those inputs wherever else they are (so a family never
  holds a duplicate); `RestoreRequired` resets only the keyboard/mouse slots of each required action without one and
  repeats while that left another required action without one (a reset can take a default back from another required
  action), returning the restored actions in order.
- **Storage.** `Save()` → `bind.<action>` = `"<primary>;<secondary>;<pad>"` for every action in catalogue order.
  `Load` starts from the defaults; a key that is not `bind.*`, an unknown action or a value without exactly three
  `;`-separated slots is ignored with a warning (that action keeps its defaults); a slot that does not decode, names a
  reserved key or the wrong family is dropped with a warning and keeps its default; an empty stored slot is kept empty
  (the player cleared it). Duplicates within a family are then removed in catalogue order (columns left to right): the
  first action keeps the input, a later one loses it with a warning.
- **Interface additions:** `InputBinding.OfKey/OfMouse/OfPadButton/OfPadAxis` factories and `ToString()` (`none` or the
  encoding); `ActionCatalog`'s code constants; `ActionCatalog.Pause` is in `FixedActions`.

**Files:**
- Create: `game/src/Controls/Model/InputBinding.cs`, `game/src/Controls/Model/ActionCatalog.cs`, `game/src/Controls/Model/InputBindings.cs`
- Modify: `tests/OniNextgen.Formats.Tests/OniNextgen.Formats.Tests.csproj` (link `game/src/Controls/Model/**`), `game/text/strings.tsv` (`action.*`, **added in Task 8**)
- Test (create): `tests/OniNextgen.Formats.Tests/Controls/InputBindingCodecTests.cs`, `tests/OniNextgen.Formats.Tests/Controls/ActionCatalogTests.cs`, `tests/OniNextgen.Formats.Tests/Controls/InputBindingsTests.cs`

**Interfaces:**
- Consumes: the action names of `PlayInput` (`ActionCatalogTests` reads the `public const string` lines of `game/src/PlayInput.cs`), Godot's integer values of `Key`, `MouseButton`, `JoyButton`, `JoyAxis` (as `int` constants), `StringTable.Parse`/`Has` (the labels test reads `game/text/strings.tsv`).
- Produces (namespace `OniNextgen.Game.Controls`, pure, linked into the tests):
  - `enum BindingKind { None, Key, MouseButton, PadButton, PadAxis }`; `readonly record struct InputBinding(BindingKind Kind, int Code, int AxisSign = 0)` with `static readonly InputBinding None`, `static InputBinding OfKey(int keyCode)`, `OfMouse(int button)`, `OfPadButton(int button)`, `OfPadAxis(int axis, int sign)` (sign normalised to ±1), `bool IsPad`, `bool IsNone`, `string Encode()` (`key:<code>`, `mouse:<button>`, `padbutton:<n>`, `padaxis:<n>:+1|-1`, `""`), `static InputBinding Decode(string text)` (trimmed; `""` → None; `FormatException` on garbage, a key or mouse code ≤ 0, an axis sign other than `+1`/`1`/`-1`).
  - `enum BindingColumn { Primary, Secondary, Pad }`; `sealed record ActionInfo(string Action, string LabelKey, bool Required, InputBinding Primary, InputBinding Secondary, InputBinding Pad, bool PadOnly = false)`.
  - `static class ActionCatalog` with `static IReadOnlyList<ActionInfo> Rebindable` (26, in display order), `static ActionInfo? Find(string action)`, `static IReadOnlySet<int> ReservedKeys` (Esc, F1–F12: 13), `static IReadOnlyList<string> FixedActions`, `const string HudHelp = "hud_help", LookLeft = "look_left", LookRight = "look_right", LookUp = "look_up", LookDown = "look_down", Pause = "pause"`, and the code constants `KeyEscape`, `KeyTab`, `KeyEnter`, `KeyKpEnter`, `KeyLeft`, `KeyUp`, `KeyRight`, `KeyDown`, `KeyShift`, `KeyCtrl`, `KeyAlt`, `KeyCapslock`, `KeyF1`, `KeyF12`, `KeySpace`, `MouseLeft`, `MouseRight`, `MouseMiddle`, `MouseWheelUp`, `MouseWheelDown`, `PadA`, `PadB`, `PadX`, `PadY`, `PadBack`, `PadStart`, `PadLeftStick`, `PadRightStick`, `PadLeftShoulder`, `PadRightShoulder`, `PadDpadUp`, `PadDpadDown`, `PadDpadLeft`, `PadDpadRight`, `AxisLeftX`, `AxisLeftY`, `AxisRightX`, `AxisRightY`, `AxisTriggerLeft`, `AxisTriggerRight`.
  - `sealed record BindResult(bool Accepted, string? SwappedWith, bool OtherLeftUnbound, string? RefusedKey)`; `sealed class InputBindings` with `static InputBindings Defaults()`, `InputBinding Get(string action, BindingColumn column)`, `BindResult Bind(string action, BindingColumn column, InputBinding input)`, `void Clear(string action, BindingColumn column)`, `void Reset(string action)`, `void ResetAll()`, `IReadOnlyList<string> Unbound(bool pad)`, `IReadOnlyList<string> RequiredUnbound()`, `IReadOnlyList<string> RestoreRequired()`, `IReadOnlyDictionary<string, string> Save()`, `static InputBindings Load(IReadOnlyDictionary<string, string> stored, Action<string>? warn = null)`.
  - Strings: `action.<name>` for the 26 actions.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Controls/InputBindingCodecTests.cs`:
```csharp
using OniNextgen.Game.Controls;

namespace OniNextgen.Formats.Tests.Controls;

/// <summary>One stored input of <c>[controls] bind.*</c> (the ruling "Rebindable actions": <c>key:</c>, <c>mouse:</c>, <c>padbutton:</c>, <c>padaxis:</c>, empty).</summary>
public class InputBindingCodecTests
{
    [Fact]
    public void Encodes_and_decodes_every_kind()
    {
        var cases = new (InputBinding Binding, string Text)[]
        {
            (InputBinding.OfKey(87), "key:87"),
            (InputBinding.OfKey(ActionCatalog.KeyCapslock), "key:4194329"),
            (InputBinding.OfMouse(ActionCatalog.MouseRight), "mouse:2"),
            (InputBinding.OfPadButton(ActionCatalog.PadA), "padbutton:0"),
            (InputBinding.OfPadAxis(ActionCatalog.AxisTriggerRight, 1), "padaxis:5:+1"),
        };
        foreach (var (binding, text) in cases)
        {
            Assert.Equal(text, binding.Encode());
            Assert.Equal(binding, InputBinding.Decode(text));
        }
        Assert.Equal(InputBinding.OfKey(70), InputBinding.Decode("  key:70 "));
    }

    [Fact]
    public void Axis_sign_is_kept()
    {
        var up = InputBinding.OfPadAxis(ActionCatalog.AxisLeftY, -1);
        Assert.Equal("padaxis:1:-1", up.Encode());
        Assert.Equal(-1, InputBinding.Decode("padaxis:1:-1").AxisSign);
        Assert.Equal(1, InputBinding.Decode("padaxis:1:1").AxisSign);
        Assert.NotEqual(InputBinding.Decode("padaxis:1:-1"), InputBinding.Decode("padaxis:1:+1"));
        Assert.Equal(1, InputBinding.OfPadAxis(3, 7).AxisSign);    // any positive sign is +1
        Assert.Equal(0, InputBinding.OfKey(87).AxisSign);
    }

    [Fact]
    public void None_encodes_empty()
    {
        Assert.Equal("", InputBinding.None.Encode());
        Assert.Equal(InputBinding.None, InputBinding.Decode(""));
        Assert.Equal(InputBinding.None, InputBinding.Decode("   "));
        Assert.True(InputBinding.None.IsNone);
        Assert.False(InputBinding.None.IsPad);
        Assert.True(InputBinding.OfPadButton(0).IsPad);
        Assert.True(InputBinding.OfPadAxis(0, -1).IsPad);
        Assert.False(InputBinding.OfMouse(1).IsPad);
        Assert.False(InputBinding.OfKey(32).IsNone);
    }

    [Theory]
    [InlineData("w")]
    [InlineData("key")]
    [InlineData("key:")]
    [InlineData("key:W")]
    [InlineData("key:0")]
    [InlineData("key:-5")]
    [InlineData("key:87:1")]
    [InlineData("mouse:0")]
    [InlineData("joy:1")]
    [InlineData("padbutton:")]
    [InlineData("padbutton:-1")]
    [InlineData("padaxis:1")]
    [InlineData("padaxis:1:0")]
    [InlineData("padaxis:1:2")]
    [InlineData("padaxis:x:+1")]
    [InlineData("KEY:87")]
    public void Malformed_text_throws_format_exception(string text)
    {
        Assert.Throws<FormatException>(() => InputBinding.Decode(text));
    }
}
```

Create `tests/OniNextgen.Formats.Tests/Controls/ActionCatalogTests.cs`:
```csharp
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using OniNextgen.Game.Controls;
using OniNextgen.Game.Localization;

namespace OniNextgen.Formats.Tests.Controls;

/// <summary>The rebindable actions and their defaults (the ruling "Rebindable actions"): today's keys exactly, the pad layout of the ruling.</summary>
public class ActionCatalogTests
{
    private static InputBinding Key(int code) => InputBinding.OfKey(code);

    private static InputBinding Letter(char c) => InputBinding.OfKey(c);

    private static void AssertDefaults(string action, InputBinding primary, InputBinding secondary, InputBinding pad)
    {
        var info = ActionCatalog.Find(action);
        Assert.NotNull(info);
        Assert.Equal((primary, secondary, pad), (info!.Primary, info.Secondary, info.Pad));
    }

    [Fact]
    public void Defaults_cover_every_rebindable_action_without_duplicates_per_family()
    {
        var actions = ActionCatalog.Rebindable.Select(a => a.Action).ToList();
        Assert.Equal(actions.Distinct().Count(), actions.Count);
        Assert.Equal(26, actions.Count);
        var keyboard = ActionCatalog.Rebindable.SelectMany(a => new[] { a.Primary, a.Secondary }).Where(b => !b.IsNone).ToList();
        var pad = ActionCatalog.Rebindable.Select(a => a.Pad).Where(b => !b.IsNone).ToList();
        Assert.Equal(keyboard.Distinct().Count(), keyboard.Count);
        Assert.Equal(pad.Distinct().Count(), pad.Count);
        Assert.All(keyboard, b => Assert.False(b.IsPad));
        Assert.All(pad, b => Assert.True(b.IsPad));
        Assert.DoesNotContain(keyboard, b => b.Kind == BindingKind.Key && ActionCatalog.ReservedKeys.Contains(b.Code));
        foreach (var info in ActionCatalog.Rebindable)
        {
            Assert.Same(info, ActionCatalog.Find(info.Action));
            if (info.PadOnly) Assert.True(info.Primary.IsNone && info.Secondary.IsNone && !info.Required);
            else Assert.False(info.Primary.IsNone, info.Action);
        }
        Assert.Null(ActionCatalog.Find("respawn"));
        Assert.Null(ActionCatalog.Find("nothing"));
    }

    [Fact]
    public void Defaults_match_the_milestone_5a_keys()
    {
        var none = InputBinding.None;
        AssertDefaults("move_forward", Letter('W'), Key(ActionCatalog.KeyUp), InputBinding.OfPadAxis(ActionCatalog.AxisLeftY, -1));
        AssertDefaults("move_back", Letter('S'), Key(ActionCatalog.KeyDown), InputBinding.OfPadAxis(ActionCatalog.AxisLeftY, 1));
        AssertDefaults("move_left", Letter('A'), Key(ActionCatalog.KeyLeft), InputBinding.OfPadAxis(ActionCatalog.AxisLeftX, -1));
        AssertDefaults("move_right", Letter('D'), Key(ActionCatalog.KeyRight), InputBinding.OfPadAxis(ActionCatalog.AxisLeftX, 1));
        Assert.Equal(Key(ActionCatalog.KeyCapslock), ActionCatalog.Find("sprint")!.Primary);
        Assert.Equal(Key(ActionCatalog.KeyAlt), ActionCatalog.Find("walk")!.Primary);
        Assert.Equal(Key(ActionCatalog.KeySpace), ActionCatalog.Find("jump")!.Primary);
        Assert.Equal((Key(ActionCatalog.KeyShift), Letter('C')), (ActionCatalog.Find("crouch")!.Primary, ActionCatalog.Find("crouch")!.Secondary));
        Assert.Equal(Key(ActionCatalog.KeyCtrl), ActionCatalog.Find("use")!.Primary);
        Assert.Equal(Key(ActionCatalog.KeyTab), ActionCatalog.Find("hypo")!.Primary);
        Assert.Equal(Letter('O'), ActionCatalog.Find("objective")!.Primary);
        Assert.Equal(Letter('F'), ActionCatalog.Find("punch")!.Primary);
        Assert.Equal(Letter('Q'), ActionCatalog.Find("swap")!.Primary);
        Assert.Equal(Letter('E'), ActionCatalog.Find("drop_weapon")!.Primary);
        Assert.Equal(Letter('R'), ActionCatalog.Find("reload")!.Primary);
        Assert.Equal(Letter('H'), ActionCatalog.Find(ActionCatalog.HudHelp)!.Primary);
        Assert.Equal(InputBinding.OfMouse(ActionCatalog.MouseLeft), ActionCatalog.Find("fire")!.Primary);
        Assert.Equal(InputBinding.OfMouse(ActionCatalog.MouseMiddle), ActionCatalog.Find("fire2")!.Primary);
        Assert.Equal(InputBinding.OfMouse(ActionCatalog.MouseRight), ActionCatalog.Find("kick")!.Primary);
        Assert.Equal(InputBinding.OfMouse(ActionCatalog.MouseWheelUp), ActionCatalog.Find("camera_zoom_in")!.Primary);
        Assert.Equal(InputBinding.OfMouse(ActionCatalog.MouseWheelDown), ActionCatalog.Find("camera_zoom_out")!.Primary);
        // 5a's skip was Esc, Enter and keypad Enter: Esc is now the fixed pause/back key, the rest stay rebindable.
        AssertDefaults("skip", Key(ActionCatalog.KeyEnter), Key(ActionCatalog.KeyKpEnter), InputBinding.OfPadButton(ActionCatalog.PadBack));
        Assert.Contains(ActionCatalog.KeyEscape, ActionCatalog.ReservedKeys);
        foreach (var single in new[] { "sprint", "walk", "jump", "use", "hypo", "objective", "punch", "fire", "kick", ActionCatalog.HudHelp })
            Assert.Equal(none, ActionCatalog.Find(single)!.Secondary);
        // Godot's integer codes, as GodotSharp 4.7.2 defines them.
        Assert.Equal((4194305, 4194332, 4194343, 32), (ActionCatalog.KeyEscape, ActionCatalog.KeyF1, ActionCatalog.KeyF12, ActionCatalog.KeySpace));
    }

    [Fact]
    public void Every_play_input_action_is_rebindable_or_fixed()
    {
        var names = PlayInputActionNames();
        Assert.Contains("move_forward", names);
        Assert.Contains("spar_fiercer", names);
        var rebindable = ActionCatalog.Rebindable.Select(a => a.Action).ToHashSet();
        foreach (var name in names)
            Assert.True(rebindable.Contains(name) ^ ActionCatalog.FixedActions.Contains(name), $"{name}: rebindable or fixed, exactly one");
        // The catalogue's actions PlayInput does not register yet are the ones milestone 6 adds (H as an action, the right stick).
        var added = rebindable.Except(names).ToHashSet();
        Assert.Subset(new HashSet<string> { ActionCatalog.HudHelp, ActionCatalog.LookLeft, ActionCatalog.LookRight, ActionCatalog.LookUp, ActionCatalog.LookDown }, added);
        Assert.Contains(ActionCatalog.Pause, ActionCatalog.FixedActions);
    }

    [Fact]
    public void Pad_defaults_follow_the_ruling()
    {
        InputBinding Pad(string action) => ActionCatalog.Find(action)!.Pad;
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadA), Pad("jump"));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadB), Pad("crouch"));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadX), Pad("punch"));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadY), Pad("kick"));
        Assert.Equal(InputBinding.OfPadAxis(ActionCatalog.AxisTriggerRight, 1), Pad("fire"));
        Assert.Equal(InputBinding.OfPadAxis(ActionCatalog.AxisTriggerLeft, 1), Pad("fire2"));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadRightShoulder), Pad("use"));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadLeftShoulder), Pad("swap"));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadDpadUp), Pad("hypo"));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadDpadDown), Pad("reload"));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadDpadLeft), Pad("drop_weapon"));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadDpadRight), Pad("objective"));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadLeftStick), Pad("sprint"));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadRightStick), Pad("walk"));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadBack), Pad("skip"));
        Assert.Equal(InputBinding.OfPadAxis(ActionCatalog.AxisRightX, -1), Pad(ActionCatalog.LookLeft));
        Assert.Equal(InputBinding.OfPadAxis(ActionCatalog.AxisRightX, 1), Pad(ActionCatalog.LookRight));
        Assert.Equal(InputBinding.OfPadAxis(ActionCatalog.AxisRightY, -1), Pad(ActionCatalog.LookUp));
        Assert.Equal(InputBinding.OfPadAxis(ActionCatalog.AxisRightY, 1), Pad(ActionCatalog.LookDown));
        Assert.All(new[] { ActionCatalog.LookLeft, ActionCatalog.LookRight, ActionCatalog.LookUp, ActionCatalog.LookDown },
            a => Assert.True(ActionCatalog.Find(a)!.PadOnly));
        Assert.Equal(InputBinding.None, Pad(ActionCatalog.HudHelp));
        // Start is the fixed pause button: no rebindable action holds it.
        Assert.DoesNotContain(InputBinding.OfPadButton(ActionCatalog.PadStart), ActionCatalog.Rebindable.Select(a => a.Pad));
        Assert.Equal((0, 4, 6, 14), (ActionCatalog.PadA, ActionCatalog.PadBack, ActionCatalog.PadStart, ActionCatalog.PadDpadRight));
        Assert.Equal((0, 1, 2, 3, 4, 5), (ActionCatalog.AxisLeftX, ActionCatalog.AxisLeftY, ActionCatalog.AxisRightX, ActionCatalog.AxisRightY,
            ActionCatalog.AxisTriggerLeft, ActionCatalog.AxisTriggerRight));
    }

    [Fact]
    public void Required_actions_are_the_moves_jump_punch_kick_fire_and_use()
    {
        Assert.Equal(new[] { "move_forward", "move_back", "move_left", "move_right", "jump", "punch", "kick", "fire", "use" },
            ActionCatalog.Rebindable.Where(a => a.Required).Select(a => a.Action));
    }

    [Fact]
    public void Every_label_key_is_in_the_shipped_table()
    {
        var table = StringTable.Parse(File.ReadAllText(RepoPath("game", "text", "strings.tsv")));
        Assert.All(ActionCatalog.Rebindable, a => Assert.True(table.Has(a.LabelKey), a.LabelKey));
        Assert.All(ActionCatalog.Rebindable, a => Assert.Equal("action." + a.Action, a.LabelKey));
    }

    /// <summary>The string values of <c>PlayInput</c>'s <c>public const string</c> declarations (the input map's action names).</summary>
    private static HashSet<string> PlayInputActionNames()
    {
        var names = new HashSet<string>();
        foreach (var line in File.ReadLines(RepoPath("game", "src", "PlayInput.cs")).Where(l => l.TrimStart().StartsWith("public const string ", StringComparison.Ordinal)))
            foreach (Match match in Regex.Matches(line, "\\w+\\s*=\\s*\"([a-z0-9_]+)\""))
                names.Add(match.Groups[1].Value);
        return names;
    }

    private static string RepoPath(params string[] parts) =>
        Path.GetFullPath(Path.Combine(new[] { Here(), "..", "..", ".." }.Concat(parts).ToArray()));

    private static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
}
```

Create `tests/OniNextgen.Formats.Tests/Controls/InputBindingsTests.cs`:
```csharp
using OniNextgen.Game.Controls;

namespace OniNextgen.Formats.Tests.Controls;

/// <summary>Rebinding: one input per family, the swap on a conflict, refused keys, reset and storage (the rulings "Rebindable actions" and "Conflicts"; Review Focus 2).</summary>
public class InputBindingsTests
{
    private static readonly InputBinding W = InputBinding.OfKey('W'), J = InputBinding.OfKey('J'), K = InputBinding.OfKey('K');
    private static readonly InputBinding Space = InputBinding.OfKey(ActionCatalog.KeySpace), Up = InputBinding.OfKey(ActionCatalog.KeyUp);

    [Fact]
    public void Binding_a_free_key_replaces_only_that_slot()
    {
        var bindings = InputBindings.Defaults();
        var result = bindings.Bind("jump", BindingColumn.Primary, J);
        Assert.Equal(new BindResult(true, null, false, null), result);
        Assert.Equal(J, bindings.Get("jump", BindingColumn.Primary));
        Assert.Equal(InputBinding.None, bindings.Get("jump", BindingColumn.Secondary));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadA), bindings.Get("jump", BindingColumn.Pad));
        var defaults = InputBindings.Defaults();
        foreach (var info in ActionCatalog.Rebindable.Where(a => a.Action != "jump"))
            foreach (var column in Enum.GetValues<BindingColumn>())
                Assert.Equal(defaults.Get(info.Action, column), bindings.Get(info.Action, column));
        // Binding what is already there changes nothing.
        Assert.Equal(new BindResult(true, null, false, null), bindings.Bind("jump", BindingColumn.Primary, J));
    }

    [Fact]
    public void Binding_a_used_key_swaps_with_the_other_action()
    {
        var bindings = InputBindings.Defaults();
        // W belongs to move_forward's primary: jump takes it, move_forward gets jump's Space.
        var result = bindings.Bind("jump", BindingColumn.Primary, W);
        Assert.Equal(new BindResult(true, "move_forward", false, null), result);
        Assert.Equal(W, bindings.Get("jump", BindingColumn.Primary));
        Assert.Equal(Space, bindings.Get("move_forward", BindingColumn.Primary));
        Assert.Equal(Up, bindings.Get("move_forward", BindingColumn.Secondary));
        // Within one action the two keyboard slots swap without naming anyone.
        Assert.Equal(new BindResult(true, null, false, null), bindings.Bind("move_forward", BindingColumn.Primary, Up));
        Assert.Equal((Up, Space), (bindings.Get("move_forward", BindingColumn.Primary), bindings.Get("move_forward", BindingColumn.Secondary)));
        // The pad family swaps the same way: jump takes X (punch's), punch gets A.
        Assert.Equal(new BindResult(true, "punch", false, null), bindings.Bind("jump", BindingColumn.Pad, InputBinding.OfPadButton(ActionCatalog.PadX)));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadA), bindings.Get("punch", BindingColumn.Pad));
        Assert.Empty(bindings.Unbound(pad: false));
        Assert.Empty(bindings.Unbound(pad: true));
    }

    [Fact]
    public void Swapping_into_an_action_without_a_previous_binding_leaves_it_unbound_and_flagged()
    {
        var bindings = InputBindings.Defaults();
        // Jump's secondary slot is empty: taking W into it leaves move_forward's primary empty (it keeps Up).
        var first = bindings.Bind("jump", BindingColumn.Secondary, W);
        Assert.Equal(new BindResult(true, "move_forward", false, null), first);
        Assert.Equal(InputBinding.None, bindings.Get("move_forward", BindingColumn.Primary));
        Assert.Empty(bindings.Unbound(pad: false));
        // Walk's empty secondary taking Up too leaves move_forward with no keyboard or mouse binding at all: flagged.
        var second = bindings.Bind("walk", BindingColumn.Secondary, Up);
        Assert.Equal(new BindResult(true, "move_forward", true, null), second);
        Assert.Equal(InputBinding.None, bindings.Get("move_forward", BindingColumn.Secondary));
        Assert.Equal(new[] { "move_forward" }, bindings.Unbound(pad: false));
        Assert.Equal(new[] { "move_forward" }, bindings.RequiredUnbound());
        Assert.Equal(InputBinding.OfPadAxis(ActionCatalog.AxisLeftY, -1), bindings.Get("move_forward", BindingColumn.Pad));   // the pad family is untouched
    }

    [Fact]
    public void Escape_and_function_keys_are_refused()
    {
        var bindings = InputBindings.Defaults();
        foreach (int code in new[] { ActionCatalog.KeyEscape, ActionCatalog.KeyF1, ActionCatalog.KeyF1 + 4, ActionCatalog.KeyF12 })
        {
            var key = InputBinding.OfKey(code);
            Assert.Equal(new BindResult(false, null, false, key.Encode()), bindings.Bind("jump", BindingColumn.Primary, key));
            Assert.Equal(Space, bindings.Get("jump", BindingColumn.Primary));
        }
        Assert.Equal(13, ActionCatalog.ReservedKeys.Count);   // Esc and F1–F12
        Assert.True(bindings.Bind("jump", BindingColumn.Primary, InputBinding.OfKey(ActionCatalog.KeyF12 + 1)).Accepted);   // F13 is an ordinary key
    }

    [Fact]
    public void Pad_inputs_only_go_to_the_pad_column_and_keys_never_do()
    {
        var bindings = InputBindings.Defaults();
        var padA = InputBinding.OfPadButton(ActionCatalog.PadA);
        Assert.False(bindings.Bind("punch", BindingColumn.Primary, padA).Accepted);
        Assert.False(bindings.Bind("punch", BindingColumn.Secondary, InputBinding.OfPadAxis(ActionCatalog.AxisTriggerLeft, 1)).Accepted);
        Assert.False(bindings.Bind("punch", BindingColumn.Pad, J).Accepted);
        Assert.False(bindings.Bind("punch", BindingColumn.Pad, InputBinding.OfMouse(ActionCatalog.MouseLeft)).Accepted);
        Assert.Equal("padbutton:0", bindings.Bind("punch", BindingColumn.Primary, padA).RefusedKey);
        Assert.Equal(InputBindings.Defaults().Save(), bindings.Save());
        // A key held by an action's pad slot can never conflict with a keyboard slot: different families.
        Assert.True(bindings.Bind("punch", BindingColumn.Pad, padA).Accepted);
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadX), bindings.Get("jump", BindingColumn.Pad));
    }

    [Fact]
    public void Pad_only_actions_refuse_keyboard_columns()
    {
        var bindings = InputBindings.Defaults();
        Assert.False(bindings.Bind(ActionCatalog.LookLeft, BindingColumn.Primary, J).Accepted);
        Assert.False(bindings.Bind(ActionCatalog.LookUp, BindingColumn.Secondary, InputBinding.OfMouse(ActionCatalog.MouseRight)).Accepted);
        Assert.True(bindings.Bind(ActionCatalog.LookLeft, BindingColumn.Pad, InputBinding.OfPadAxis(ActionCatalog.AxisLeftX, -1)).Accepted);
        Assert.Equal(InputBinding.OfPadAxis(ActionCatalog.AxisRightX, -1), bindings.Get("move_left", BindingColumn.Pad));   // swapped
        Assert.DoesNotContain(ActionCatalog.LookLeft, bindings.Unbound(pad: false));   // never expected on the keyboard
        Assert.False(bindings.Bind("no_such_action", BindingColumn.Primary, J).Accepted);
    }

    [Fact]
    public void Leaving_with_a_required_action_unbound_restores_its_default()
    {
        var bindings = InputBindings.Defaults();
        bindings.Clear("jump", BindingColumn.Primary);
        bindings.Bind("punch", BindingColumn.Primary, InputBinding.OfMouse(ActionCatalog.MouseLeft));   // fire gets F
        bindings.Clear("fire", BindingColumn.Primary);
        bindings.Bind("walk", BindingColumn.Primary, Space);    // Space is free (jump was cleared)
        bindings.Clear("reload", BindingColumn.Primary);        // not required: stays unbound
        Assert.Equal(new[] { "jump", "fire" }, bindings.RequiredUnbound());
        Assert.Equal(new[] { "jump", "fire", "reload" }, bindings.Unbound(pad: false));
        var restored = bindings.RestoreRequired();
        // Whoever held a restored default loses it; punch (required) lost the left button to fire and gets its own F back.
        Assert.Equal(new[] { "jump", "fire", "punch" }, restored);
        Assert.Equal(Space, bindings.Get("jump", BindingColumn.Primary));
        Assert.Equal(InputBinding.OfMouse(ActionCatalog.MouseLeft), bindings.Get("fire", BindingColumn.Primary));
        Assert.Equal(InputBinding.None, bindings.Get("walk", BindingColumn.Primary));   // gave Space back; not required
        Assert.Empty(bindings.RequiredUnbound());
        Assert.Equal(InputBinding.OfKey('F'), bindings.Get("punch", BindingColumn.Primary));
        Assert.Equal(new[] { "walk", "reload" }, bindings.Unbound(pad: false));
        Assert.Empty(bindings.RestoreRequired());
    }

    [Fact]
    public void Reset_and_reset_all_restore_defaults()
    {
        var bindings = InputBindings.Defaults();
        bindings.Bind("jump", BindingColumn.Primary, W);   // forward gets Space
        bindings.Bind("jump", BindingColumn.Pad, InputBinding.OfPadButton(ActionCatalog.PadY));   // kick gets A
        bindings.Reset("jump");
        Assert.Equal(Space, bindings.Get("jump", BindingColumn.Primary));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadA), bindings.Get("jump", BindingColumn.Pad));
        // Forward lost Space to jump's reset and kick lost A: each family stays free of duplicates.
        Assert.Equal(InputBinding.None, bindings.Get("move_forward", BindingColumn.Primary));
        Assert.Equal(InputBinding.None, bindings.Get("kick", BindingColumn.Pad));
        bindings.ResetAll();
        Assert.Equal(InputBindings.Defaults().Save(), bindings.Save());
    }

    [Fact]
    public void Save_load_round_trip()
    {
        var bindings = InputBindings.Defaults();
        bindings.Bind("jump", BindingColumn.Primary, J);
        bindings.Bind("jump", BindingColumn.Secondary, K);
        bindings.Bind("fire", BindingColumn.Pad, InputBinding.OfPadButton(ActionCatalog.PadRightShoulder));   // use gets RT
        bindings.Clear("reload", BindingColumn.Primary);
        var stored = bindings.Save();
        Assert.Equal(ActionCatalog.Rebindable.Select(a => "bind." + a.Action), stored.Keys);
        Assert.Equal("key:74;key:75;padbutton:0", stored["bind.jump"]);
        Assert.Equal("key:87;key:4194320;padaxis:1:-1", stored["bind.move_forward"]);
        Assert.Equal(";;padaxis:2:-1", stored["bind.look_left"]);
        Assert.Equal(";;padbutton:12", stored["bind.reload"]);
        var warnings = new List<string>();
        var loaded = InputBindings.Load(stored, warnings.Add);
        Assert.Empty(warnings);
        Assert.Equal(stored, loaded.Save());
        Assert.Equal(new[] { "reload" }, loaded.Unbound(pad: false));
    }

    [Fact]
    public void Unknown_action_or_garbage_in_storage_is_ignored_with_a_warning()
    {
        var warnings = new List<string>();
        var loaded = InputBindings.Load(new Dictionary<string, string>
        {
            ["bind.teleport"] = "key:84;;",          // no such action
            ["bind.jump"] = "space;;padbutton:0",    // not an input: the default Space stays
            ["bind.punch"] = "key:71",               // not three slots: the whole entry is ignored
            ["bind.kick"] = "key:75;banana;",        // the good part is kept, the bad slot keeps its default
            ["volume"] = "1",                        // not a binding
        }, warnings.Add);
        Assert.Equal(5, warnings.Count);
        Assert.Contains(warnings, w => w.Contains("teleport"));
        Assert.Equal(Space, loaded.Get("jump", BindingColumn.Primary));
        Assert.Equal(InputBinding.OfKey('F'), loaded.Get("punch", BindingColumn.Primary));
        Assert.Equal(K, loaded.Get("kick", BindingColumn.Primary));
        Assert.Equal(InputBinding.None, loaded.Get("kick", BindingColumn.Secondary));
        Assert.Equal(InputBinding.None, loaded.Get("kick", BindingColumn.Pad));   // stored empty: unbound on purpose
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadY), InputBindings.Defaults().Get("kick", BindingColumn.Pad));
    }

    [Fact]
    public void Stored_binding_to_a_reserved_key_is_dropped()
    {
        var warnings = new List<string>();
        var loaded = InputBindings.Load(new Dictionary<string, string>
        {
            ["bind.jump"] = "key:4194305;;padbutton:0",              // Esc
            ["bind.use"] = "key:4194336;;padbutton:10",              // F5
            ["bind.fire"] = "padbutton:3;;padaxis:5:+1",             // a pad button in a keyboard slot
            [$"bind.{ActionCatalog.LookUp}"] = "key:87;;padaxis:3:-1", // a key for a pad-only action
        }, warnings.Add);
        Assert.Equal(4, warnings.Count);
        Assert.Equal(Space, loaded.Get("jump", BindingColumn.Primary));
        Assert.Equal(InputBinding.OfKey(ActionCatalog.KeyCtrl), loaded.Get("use", BindingColumn.Primary));   // the default stays
        Assert.Equal(InputBinding.OfMouse(ActionCatalog.MouseLeft), loaded.Get("fire", BindingColumn.Primary));
        Assert.Equal(InputBinding.None, loaded.Get(ActionCatalog.LookUp, BindingColumn.Primary));
        Assert.Empty(loaded.RequiredUnbound());
    }

    [Fact]
    public void A_stored_duplicate_keeps_the_first_action_and_unbinds_the_second()
    {
        var warnings = new List<string>();
        var loaded = InputBindings.Load(new Dictionary<string, string>
        {
            ["bind.jump"] = "key:87;;padbutton:2",   // W (forward's) and X (punch's), stored for jump
        }, warnings.Add);
        // Catalogue order decides: move_forward comes first and keeps W; punch comes after jump and loses X.
        Assert.Equal(W, loaded.Get("move_forward", BindingColumn.Primary));
        Assert.Equal(InputBinding.None, loaded.Get("jump", BindingColumn.Primary));
        Assert.Equal(InputBinding.OfPadButton(ActionCatalog.PadX), loaded.Get("jump", BindingColumn.Pad));
        Assert.Equal(InputBinding.None, loaded.Get("punch", BindingColumn.Pad));
        Assert.Equal(2, warnings.Count);
        Assert.Equal(new[] { "jump" }, loaded.RequiredUnbound());
    }
}
```

In `tests/OniNextgen.Formats.Tests/OniNextgen.Formats.Tests.csproj`, after the line linking `game/src/Saves/**` insert:
```xml
    <Compile Include="..\..\game\src\Controls\Model\**\*.cs" Link="Controls\%(RecursiveDir)%(Filename)%(Extension)" />
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~Controls"`
Expected: FAIL: the build stops with `error CS0234: The type or namespace name 'Controls' does not exist in the
namespace 'OniNextgen.Game'` and `error CS0246: The type or namespace name 'InputBinding' could not be found`.

- [ ] **Step 3: One input, encoded**

Create `game/src/Controls/Model/InputBinding.cs`:
```csharp
using System;
using System.Globalization;

namespace OniNextgen.Game.Controls;

/// <summary>What kind of input a binding names (none: the slot is empty).</summary>
public enum BindingKind { None, Key, MouseButton, PadButton, PadAxis }

/// <summary>
/// One input bound to an action (milestone 6, the ruling "Rebindable actions"): a key by Godot's physical key code, a
/// mouse button, a gamepad button, or one direction of a gamepad axis (<see cref="AxisSign"/> −1 or +1; a trigger is
/// +1). Codes are Godot's integer values of <c>Key</c>, <c>MouseButton</c>, <c>JoyButton</c> and <c>JoyAxis</c>
/// (<see cref="ActionCatalog"/> names the ones the defaults use). Stored as text: <c>key:87</c>, <c>mouse:2</c>,
/// <c>padbutton:0</c>, <c>padaxis:1:-1</c>, empty for none. Pure C# (no Godot types) so the tests can compile it.
/// </summary>
public readonly record struct InputBinding(BindingKind Kind, int Code, int AxisSign = 0)
{
    public static readonly InputBinding None = default;

    public static InputBinding OfKey(int keyCode) => new(BindingKind.Key, keyCode);

    public static InputBinding OfMouse(int button) => new(BindingKind.MouseButton, button);

    public static InputBinding OfPadButton(int button) => new(BindingKind.PadButton, button);

    /// <summary>Axis <paramref name="axis"/> pushed towards <paramref name="sign"/> (negative: −1, else +1).</summary>
    public static InputBinding OfPadAxis(int axis, int sign) => new(BindingKind.PadAxis, axis, sign < 0 ? -1 : 1);

    public bool IsNone => Kind == BindingKind.None;

    /// <summary>A gamepad input (it belongs in the pad column; keys and mouse buttons in the two keyboard/mouse columns).</summary>
    public bool IsPad => Kind is BindingKind.PadButton or BindingKind.PadAxis;

    public string Encode() => Kind switch
    {
        BindingKind.Key => "key:" + Number(Code),
        BindingKind.MouseButton => "mouse:" + Number(Code),
        BindingKind.PadButton => "padbutton:" + Number(Code),
        BindingKind.PadAxis => "padaxis:" + Number(Code) + (AxisSign < 0 ? ":-1" : ":+1"),
        _ => "",
    };

    /// <summary>The binding <paramref name="text"/> stores (surrounding spaces ignored; empty = none); <see cref="FormatException"/> for anything else.</summary>
    public static InputBinding Decode(string text)
    {
        string t = text.Trim();
        if (t.Length == 0) return None;
        var parts = t.Split(':');
        return (parts[0], parts.Length) switch
        {
            ("key", 2) => OfKey(Positive(parts[1], t)),
            ("mouse", 2) => OfMouse(Positive(parts[1], t)),
            ("padbutton", 2) => OfPadButton(Natural(parts[1], t)),
            ("padaxis", 3) => OfPadAxis(Natural(parts[1], t), parts[2] switch
            {
                "+1" or "1" => 1,
                "-1" => -1,
                _ => throw new FormatException($"'{t}': an axis direction is +1 or -1"),
            }),
            _ => throw new FormatException($"'{t}' is not an input (key:N, mouse:N, padbutton:N, padaxis:N:±1)"),
        };
    }

    public override string ToString() => IsNone ? "none" : Encode();

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static int Natural(string digits, string text) =>
        int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value
            : throw new FormatException($"'{text}': '{digits}' is not a number");

    private static int Positive(string digits, string text) =>
        Natural(digits, text) is > 0 and var value ? value : throw new FormatException($"'{text}': the code must be above 0");
}
```

- [ ] **Step 4: The catalogue and its labels**

Create `game/src/Controls/Model/ActionCatalog.cs`:
```csharp
using System.Collections.Generic;
using System.Linq;

namespace OniNextgen.Game.Controls;

/// <summary>
/// A rebindable action (the ruling "Rebindable actions"): its input-map name, its label in our string table
/// (<c>action.&lt;name&gt;</c>), whether the game needs it on the keyboard and mouse (<see cref="InputBindings.RequiredUnbound"/>),
/// and its defaults: two keyboard/mouse slots and one gamepad slot. A pad-only action (the right stick's look
/// directions) has no keyboard slots.
/// </summary>
public sealed record ActionInfo(string Action, string LabelKey, bool Required, InputBinding Primary, InputBinding Secondary, InputBinding Pad,
    bool PadOnly = false);

/// <summary>
/// The rebindable actions in the order the Controls tab lists them, with defaults equal to milestone 5a's keys (so the
/// checks see no change; Esc, which also skipped, is the fixed pause/back key now) and the ruling's pad layout (Xbox
/// names): left stick moves, right stick looks, A jump, B crouch, X punch, Y kick, RT fire, LT alternate fire, RB use,
/// LB swap, D-pad up hypo, down reload, left drop, right objective, L3 sprint, R3 walk, Back skip; Start is the fixed
/// pause. The fixed actions (never listed, never rebound) and the reserved keys (Esc, F1–F12: refused for any action)
/// are here too. The integer codes are Godot's, as GodotSharp 4.7.2 defines <c>Key</c>, <c>MouseButton</c>,
/// <c>JoyButton</c> and <c>JoyAxis</c> (read from the engine's assembly when this was written; the tests pin them). Pure
/// C# (no Godot types) so the tests can compile it.
/// </summary>
public static class ActionCatalog
{
    // Godot Key values (physical key codes): letters are their ASCII capitals, Space 32.
    public const int KeyEscape = 4194305, KeyTab = 4194306, KeyEnter = 4194309, KeyKpEnter = 4194310;
    public const int KeyLeft = 4194319, KeyUp = 4194320, KeyRight = 4194321, KeyDown = 4194322;
    public const int KeyShift = 4194325, KeyCtrl = 4194326, KeyAlt = 4194328, KeyCapslock = 4194329;
    public const int KeyF1 = 4194332, KeyF12 = 4194343, KeySpace = 32;

    // Godot MouseButton values.
    public const int MouseLeft = 1, MouseRight = 2, MouseMiddle = 3, MouseWheelUp = 4, MouseWheelDown = 5;

    // Godot JoyButton values (SDL's Xbox layout).
    public const int PadA = 0, PadB = 1, PadX = 2, PadY = 3, PadBack = 4, PadStart = 6, PadLeftStick = 7, PadRightStick = 8;
    public const int PadLeftShoulder = 9, PadRightShoulder = 10, PadDpadUp = 11, PadDpadDown = 12, PadDpadLeft = 13, PadDpadRight = 14;

    // Godot JoyAxis values (sticks: −1 left/up, +1 right/down; triggers 0 to +1).
    public const int AxisLeftX = 0, AxisLeftY = 1, AxisRightX = 2, AxisRightY = 3, AxisTriggerLeft = 4, AxisTriggerRight = 5;

    /// <summary>Action names milestone 6 adds to the input map (H as an action; the right stick; the fixed pause).</summary>
    public const string HudHelp = "hud_help", LookLeft = "look_left", LookRight = "look_right", LookUp = "look_up", LookDown = "look_down",
        Pause = "pause";

    private static InputBinding K(int code) => InputBinding.OfKey(code);

    private static InputBinding M(int button) => InputBinding.OfMouse(button);

    private static InputBinding B(int button) => InputBinding.OfPadButton(button);

    private static InputBinding A(int axis, int sign) => InputBinding.OfPadAxis(axis, sign);

    private static ActionInfo Act(string action, bool required, InputBinding primary, InputBinding secondary, InputBinding pad) =>
        new(action, "action." + action, required, primary, secondary, pad);

    private static ActionInfo Look(string action, InputBinding pad) =>
        new(action, "action." + action, false, InputBinding.None, InputBinding.None, pad, PadOnly: true);

    private static readonly InputBinding None = InputBinding.None;

    public static IReadOnlyList<ActionInfo> Rebindable { get; } = new[]
    {
        Act("move_forward", true, K('W'), K(KeyUp), A(AxisLeftY, -1)),
        Act("move_back", true, K('S'), K(KeyDown), A(AxisLeftY, 1)),
        Act("move_left", true, K('A'), K(KeyLeft), A(AxisLeftX, -1)),
        Act("move_right", true, K('D'), K(KeyRight), A(AxisLeftX, 1)),
        Act("walk", false, K(KeyAlt), None, B(PadRightStick)),
        Act("sprint", false, K(KeyCapslock), None, B(PadLeftStick)),
        Act("jump", true, K(KeySpace), None, B(PadA)),
        Act("crouch", false, K(KeyShift), K('C'), B(PadB)),
        Act("punch", true, K('F'), None, B(PadX)),
        Act("kick", true, M(MouseRight), None, B(PadY)),
        Act("fire", true, M(MouseLeft), None, A(AxisTriggerRight, 1)),
        Act("fire2", false, M(MouseMiddle), None, A(AxisTriggerLeft, 1)),
        Act("reload", false, K('R'), None, B(PadDpadDown)),
        Act("swap", false, K('Q'), None, B(PadLeftShoulder)),
        Act("drop_weapon", false, K('E'), None, B(PadDpadLeft)),
        Act("use", true, K(KeyCtrl), None, B(PadRightShoulder)),
        Act("hypo", false, K(KeyTab), None, B(PadDpadUp)),
        Act("objective", false, K('O'), None, B(PadDpadRight)),
        Act(HudHelp, false, K('H'), None, None),
        Act("camera_zoom_in", false, M(MouseWheelUp), None, None),
        Act("camera_zoom_out", false, M(MouseWheelDown), None, None),
        Act("skip", false, K(KeyEnter), K(KeyKpEnter), B(PadBack)),
        Look(LookLeft, A(AxisRightX, -1)),
        Look(LookRight, A(AxisRightX, 1)),
        Look(LookUp, A(AxisRightY, -1)),
        Look(LookDown, A(AxisRightY, 1)),
    };

    private static readonly Dictionary<string, ActionInfo> ByName = Rebindable.ToDictionary(a => a.Action);

    public static ActionInfo? Find(string action) => ByName.GetValueOrDefault(action);

    /// <summary>Esc (pause and back) and F1–F12 (the developer keys): never bound to a rebindable action.</summary>
    public static IReadOnlySet<int> ReservedKeys { get; } = new HashSet<int>(new[] { KeyEscape }.Concat(Enumerable.Range(KeyF1, KeyF12 - KeyF1 + 1)));

    /// <summary>
    /// Actions with fixed inputs, not in the Controls tab: respawn (F5), the weapon rack (B), the sparring keys (G, X, [,
    /// ], P, −, =), the labels (L), the script console (backquote) and the pause (Esc, the pad's Start).
    /// </summary>
    public static IReadOnlyList<string> FixedActions { get; } = new[]
    {
        "respawn", "weapon_rack", "spar_spawn", "spar_clear", "spar_previous", "spar_next", "spar_passive", "spar_calmer", "spar_fiercer",
        "labels", "script_console", Pause,
    };
}
```

Append to `game/text/strings.tsv` (a blank line, then):
```
# The rebindable actions' names (milestone 6 Task 8; the Controls tab of Task 9 lists them).
action.move_forward	Forward	Вперёд
action.move_back	Back	Назад
action.move_left	Step left	Шаг влево
action.move_right	Step right	Шаг вправо
action.walk	Walk	Шагом
action.sprint	Sprint	Бег
action.jump	Jump	Прыжок
action.crouch	Crouch	Присесть
action.punch	Punch	Удар рукой
action.kick	Kick	Удар ногой
action.fire	Fire	Огонь
action.fire2	Alternate fire	Второй режим огня
action.reload	Reload	Перезарядка
action.swap	Pick up, holster	Подобрать, убрать оружие
action.drop_weapon	Drop weapon	Бросить оружие
action.use	Use	Использовать
action.hypo	Hypo	Аптечка
action.objective	Objective	Задание
action.hud_help	HUD help	Подсказки интерфейса
action.camera_zoom_in	Camera closer	Камера ближе
action.camera_zoom_out	Camera farther	Камера дальше
action.skip	Skip a cutscene	Пропустить сцену
action.look_left	Look left	Обзор влево
action.look_right	Look right	Обзор вправо
action.look_up	Look up	Обзор вверх
action.look_down	Look down	Обзор вниз
```
(Each row is `key<TAB>English<TAB>Russian`; the separators are real tab characters.)

- [ ] **Step 5: The bindings**

Create `game/src/Controls/Model/InputBindings.cs`:
```csharp
using System;
using System.Collections.Generic;
using System.Linq;

namespace OniNextgen.Game.Controls;

/// <summary>An action's three slots: two keyboard/mouse inputs and one gamepad input.</summary>
public enum BindingColumn { Primary, Secondary, Pad }

/// <summary>
/// What a <see cref="InputBindings.Bind"/> did: accepted or not; on a conflict the action that gave its input up
/// (<see cref="SwappedWith"/>, which got the bound slot's previous input) and whether that left it without any input
/// of that family (<see cref="OtherLeftUnbound"/>: shown in red); a refused input, encoded (a reserved key, or an input
/// of the wrong family for the slot).
/// </summary>
public sealed record BindResult(bool Accepted, string? SwappedWith, bool OtherLeftUnbound, string? RefusedKey);

/// <summary>
/// The player's bindings of the rebindable actions (milestone 6, the rulings "Rebindable actions" and "Conflicts";
/// Review Focus 2). Two families never mix: keys and mouse buttons go in the primary and secondary slots, gamepad
/// inputs in the pad slot; pad-only actions take no keyboard input; Esc and F1–F12 are refused. Within a family an input
/// belongs to one slot: binding X to (A, s) when (B, t) holds X gives (B, t) A's previous input of slot s — a swap — and
/// when that was empty B's slot becomes empty (flagged when B has nothing left in the family). Leaving the Controls tab
/// restores the defaults of a required action left without a keyboard/mouse input (<see cref="RestoreRequired"/>).
/// Stored as <c>[controls] bind.&lt;action&gt; = "&lt;primary&gt;;&lt;secondary&gt;;&lt;pad&gt;"</c>; stored garbage, an
/// unknown action, a reserved key or an input of the wrong family is dropped with a warning (that slot keeps its
/// default), and a duplicate keeps the action that comes first in <see cref="ActionCatalog.Rebindable"/>. Pure C# (no
/// Godot types) so the tests can compile it.
/// </summary>
public sealed class InputBindings
{
    private static readonly BindingColumn[] KeyboardColumns = { BindingColumn.Primary, BindingColumn.Secondary };
    private static readonly BindingColumn[] PadColumns = { BindingColumn.Pad };

    // Action → its three slots, indexed by BindingColumn; in catalogue order.
    private readonly Dictionary<string, InputBinding[]> _slots;

    private InputBindings() =>
        _slots = ActionCatalog.Rebindable.ToDictionary(a => a.Action, a => new[] { a.Primary, a.Secondary, a.Pad });

    public static InputBindings Defaults() => new();

    /// <summary>The input in <paramref name="column"/> of <paramref name="action"/> (none for an unknown action).</summary>
    public InputBinding Get(string action, BindingColumn column) => _slots.TryGetValue(action, out var slots) ? slots[(int)column] : InputBinding.None;

    /// <summary>Binds <paramref name="input"/> to one slot (none clears it), swapping with whoever held it in the same family.</summary>
    public BindResult Bind(string action, BindingColumn column, InputBinding input)
    {
        if (ActionCatalog.Find(action) is not { } info || !Fits(info, column, input)) return new BindResult(false, null, false, input.Encode());
        var slots = _slots[action];
        var previous = slots[(int)column];
        if (input.IsNone)
        {
            slots[(int)column] = InputBinding.None;
            return new BindResult(true, null, false, null);
        }
        if (previous == input) return new BindResult(true, null, false, null);
        var holder = Holder(input, except: (action, column));
        slots[(int)column] = input;
        if (holder is not { } held) return new BindResult(true, null, false, null);
        var (other, otherColumn) = held;
        _slots[other][(int)otherColumn] = Fits(ActionCatalog.Find(other)!, otherColumn, previous) ? previous : InputBinding.None;
        if (other == action) return new BindResult(true, null, false, null);   // the action's own other slot: a swap within it
        return new BindResult(true, other, !HasAny(other, input.IsPad), null);
    }

    public void Clear(string action, BindingColumn column)
    {
        if (_slots.TryGetValue(action, out var slots)) slots[(int)column] = InputBinding.None;
    }

    /// <summary>Restores every slot of <paramref name="action"/>; any other action holding one of those defaults loses it.</summary>
    public void Reset(string action) => ResetColumns(action, KeyboardColumns.Concat(PadColumns));

    public void ResetAll()
    {
        foreach (var info in ActionCatalog.Rebindable) _slots[info.Action] = new[] { info.Primary, info.Secondary, info.Pad };
    }

    /// <summary>
    /// The actions without any input of one family that should have one: on the keyboard and mouse every action but
    /// the pad-only ones; on the pad every action whose default has a pad input. In catalogue order.
    /// </summary>
    public IReadOnlyList<string> Unbound(bool pad) =>
        ActionCatalog.Rebindable.Where(a => pad ? !a.Pad.IsNone : !a.PadOnly).Where(a => !HasAny(a.Action, pad)).Select(a => a.Action).ToList();

    /// <summary>The required actions (moves, jump, punch, kick, fire, use) without a keyboard/mouse input.</summary>
    public IReadOnlyList<string> RequiredUnbound() =>
        ActionCatalog.Rebindable.Where(a => a.Required && !HasAny(a.Action, pad: false)).Select(a => a.Action).ToList();

    /// <summary>
    /// Leaving the Controls tab: every required action without a keyboard/mouse input gets its default keyboard/mouse
    /// inputs back (taken from whoever holds them, which may restore another required action in turn); returns the
    /// restored actions in the order they were restored.
    /// </summary>
    public IReadOnlyList<string> RestoreRequired()
    {
        var restored = new List<string>();
        for (int round = 0; round < ActionCatalog.Rebindable.Count; round++)
        {
            var missing = RequiredUnbound();
            if (missing.Count == 0) break;
            foreach (var action in missing.Where(a => !HasAny(a, pad: false)))
            {
                ResetColumns(action, KeyboardColumns);
                restored.Add(action);
            }
        }
        return restored;
    }

    /// <summary>Every action's slots as <c>bind.&lt;action&gt;</c> → <c>"&lt;primary&gt;;&lt;secondary&gt;;&lt;pad&gt;"</c>, in catalogue order.</summary>
    public IReadOnlyDictionary<string, string> Save()
    {
        var stored = new Dictionary<string, string>();
        foreach (var (action, slots) in _slots) stored["bind." + action] = string.Join(";", slots.Select(b => b.Encode()));
        return stored;
    }

    /// <summary>The defaults with the stored slots over them (see the class summary for what is dropped).</summary>
    public static InputBindings Load(IReadOnlyDictionary<string, string> stored, Action<string>? warn = null)
    {
        var bindings = new InputBindings();
        foreach (var (key, value) in stored)
        {
            if (!key.StartsWith("bind.", StringComparison.Ordinal))
            {
                warn?.Invoke($"controls: '{key}' is not a binding; ignored");
                continue;
            }
            string action = key["bind.".Length..];
            if (ActionCatalog.Find(action) is not { } info)
            {
                warn?.Invoke($"controls: no action '{action}'; its binding is ignored");
                continue;
            }
            var parts = value.Split(';');
            if (parts.Length != 3)
            {
                warn?.Invoke($"controls: {key} = '{value}' does not have three slots; the defaults stay");
                continue;
            }
            for (int i = 0; i < 3; i++)
            {
                var column = (BindingColumn)i;
                InputBinding input;
                try
                {
                    input = InputBinding.Decode(parts[i]);
                }
                catch (FormatException ex)
                {
                    warn?.Invoke($"controls: {key}: {ex.Message}; the default stays");
                    continue;
                }
                if (!Fits(info, column, input))
                {
                    warn?.Invoke($"controls: {key}: {input} cannot be bound to the {column} slot; the default stays");
                    continue;
                }
                bindings._slots[action][i] = input;
            }
        }
        bindings.DropDuplicates(warn);
        return bindings;
    }

    /// <summary><paramref name="input"/> may go in <paramref name="column"/> of <paramref name="info"/>: the right family, not a reserved key.</summary>
    private static bool Fits(ActionInfo info, BindingColumn column, InputBinding input)
    {
        if (input.IsNone) return true;
        if (input.Kind == BindingKind.Key && ActionCatalog.ReservedKeys.Contains(input.Code)) return false;
        return column == BindingColumn.Pad ? input.IsPad : !input.IsPad && !info.PadOnly;
    }

    private static BindingColumn[] Family(bool pad) => pad ? PadColumns : KeyboardColumns;

    private bool HasAny(string action, bool pad) => Family(pad).Any(c => !_slots[action][(int)c].IsNone);

    /// <summary>The slot holding <paramref name="input"/> in its family, other than <paramref name="except"/>.</summary>
    private (string Action, BindingColumn Column)? Holder(InputBinding input, (string Action, BindingColumn Column) except)
    {
        foreach (var (action, slots) in _slots)
            foreach (var column in Family(input.IsPad))
                if (slots[(int)column] == input && (action, column) != except)
                    return (action, column);
        return null;
    }

    /// <summary>Sets <paramref name="columns"/> of <paramref name="action"/> to their defaults, clearing those inputs wherever else they are.</summary>
    private void ResetColumns(string action, IEnumerable<BindingColumn> columns)
    {
        var info = ActionCatalog.Find(action);
        if (info is null) return;
        var defaults = new[] { info.Primary, info.Secondary, info.Pad };
        foreach (var column in columns)
        {
            var input = defaults[(int)column];
            if (!input.IsNone && Holder(input, except: (action, column)) is { } held) _slots[held.Action][(int)held.Column] = InputBinding.None;
            _slots[action][(int)column] = input;
        }
    }

    /// <summary>Within each family an input stays only in its first slot in catalogue order (columns left to right).</summary>
    private void DropDuplicates(Action<string>? warn)
    {
        var seen = new Dictionary<InputBinding, string>();
        foreach (var (action, slots) in _slots)
            for (int i = 0; i < 3; i++)
            {
                var input = slots[i];
                if (input.IsNone) continue;
                if (seen.TryGetValue(input, out var first))
                {
                    warn?.Invoke($"controls: {input} is bound to {first} and {action}; {action} loses it");
                    slots[i] = InputBinding.None;
                }
                else seen[input] = action;
            }
    }
}
```

- [ ] **Step 6: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~InputBindingCodecTests|FullyQualifiedName~ActionCatalogTests|FullyQualifiedName~InputBindingsTests|FullyQualifiedName~StringTableTests"`
Expected: PASS: 64 passed (19 `InputBindingCodecTests`, 6 `ActionCatalogTests`, 12 `InputBindingsTests`, 27 `StringTableTests`).

- [ ] **Step 7: Build, run the whole suite and every check**

Run: `dotnet build game/OniNextgen.Game.csproj`, then `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`
Expected: the game builds with 0 errors and 0 warnings (the model is compiled into the game too, unused until Task 9);
1580 passed and 217 skipped without the data (1797 tests); 1797 passed with it.

Run: walk, duel, range, script, playthrough and ai checks headless (as in Task 1, Step 10).
Expected: each exits 0 with the same lines as after Task 7 (nothing in the game uses the model yet).

- [ ] **Step 8: Commit**

```bash
git add game/src/Controls/Model/InputBinding.cs game/src/Controls/Model/ActionCatalog.cs game/src/Controls/Model/InputBindings.cs \
  game/text/strings.tsv tests/OniNextgen.Formats.Tests/OniNextgen.Formats.Tests.csproj \
  tests/OniNextgen.Formats.Tests/Controls/InputBindingCodecTests.cs tests/OniNextgen.Formats.Tests/Controls/ActionCatalogTests.cs \
  tests/OniNextgen.Formats.Tests/Controls/InputBindingsTests.cs
git commit -m "Input bindings model: rebindable actions, defaults, conflict swap, reset, storage" \
  -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---


### Task 9: Rebinding and gamepad in the game

The Controls tab (rebinding with capture, conflict notice, reset, mouse sensitivity, invert Y, the gamepad camera's
speed), `InputMapAdapter`, Play reading the bindings, the right stick turning the camera, menus and Play's own screens
fully driven by a pad, and pad loss (rulings "Rebindable actions", "Conflicts", "Menu navigation inputs", "Mouse and pad
look"; Review Focus 2 and 5; spec §5 risk: a real pad).

Measured and ruled while building this task (recorded in the Rulings):
- **The bindings own the input map.** `PlayInput.Register(InputBindings)` hands every rebindable action to
  `InputMapAdapter.Apply` (erase and re-add its events; keys by physical key code, mouse buttons, pad buttons and axis
  directions with `Device = -1`, Godot's "all devices"), then registers the fixed actions as before plus `pause` (Esc and
  the pad's Start). The moves and triggers get a 0.2 action dead zone; the four `look_*` actions none (Play reads their
  raw strength and applies `PadLookMath`'s radial 0.15). Main loads the bindings from `[controls] bind.*`
  (`InputBindings.Load`, then `RestoreRequired` with a warning: a crash in the middle of the Controls tab cannot leave
  her without a jump), and re-applies them with the camera's look settings on every `Settings.Changed`.
  **Batch runs use the default bindings, a 1× mouse, no inversion and 2.5 rad/s** (as Task 7's batch runs ignore the
  video settings): the checks never depend on the player's keys. The InputScript-driven checks do not read the input
  map at all; the defaults equal 5a's keys exactly.
- **Esc and Start.** `skip`'s defaults are Enter, keypad Enter and the pad's Back (Task 8); Esc moved into the fixed
  `pause` action. Play: Esc skips when a skip is offered and none runs, otherwise Esc and Start raise `PauseRequested` in
  Play from the menus (Start also during a skippable span, `PauseGate` decides); in developer runs Esc goes on to Main's
  picker exactly as before and Start does nothing. H is the action `hud_help` (Main, any input bound to it).
- **The Controls tab is one scrolling widget**, `ControlsTab : MenuWidget` (not a `Control` beside the screen, and not
  26 `KeyBindRow`s): 26 rows do not fit the panel, and a widget that owns every cell as a menu item
  (`bind.<action>.<column>`, rows 0–25, columns 0–2; the look actions' keyboard cells disabled) lets the navigator move
  into rows that are scrolled out (`MenuWidget.Reveal`, which `MenuList` now implements too). Seven rows show at a
  time with column headers; under them two rows of two settings (mouse sensitivity 0.25–4× in 0.05 steps, gamepad camera
  speed 0.5–6 rad/s in 0.25 steps shown as °/s; inverted vertical look, "Reset all to defaults" with a Yes/No
  confirmation), then a notice line, Back (row 100 now, so it stays last) and a Controls hint. `KeyBindRow` stays the
  widget test screen's text row. `Slider` and `Toggle` gained an optional `column`.
- **Capture.** Accept, a click or the pad's A on a cell starts `MenuNavigator.BeginCapture(id, pad)`; while it runs the
  canvas hands every input to `MenuScreen.Capture` (the settings screen → `ControlsTab.Capture`) and marks it handled
  (mouse motion excepted). Esc or the pad's Start cancel. The input (`InputMapAdapter.FromEvent`: a key press, not a
  repeat; a mouse button; a pad button; an axis past 0.5) goes through `InputBindings.Bind`; the notice line says what
  happened: a swap ("F was on “Punch”: the two swapped."), a swap that left the other action without an input of that
  family (in red; its empty cells are framed red), F1–F12 ("F5 is kept for the pause and the developer keys."), the wrong
  family ("This column takes keys and mouse buttons." / "…gamepad buttons, sticks and triggers."). Every accepted
  change is saved at once (`Settings.Bindings = bindings.Save()`, `Settings.Save()`). Leaving the tab (or closing the
  screen on it) runs `RestoreRequired`; the notice names the restored actions. `MenuInput.Read` still sees the events
  during a capture, so a stick just bound does not also move the focus.
- **Pad loss (Review Focus 5).** `MenuNavigator.DeviceLost(bool pad)` **returns `bool`** (amended: true when it
  cancelled a capture) so the canvas can tell the screen (`MenuScreen.DeviceLost(pad, captureCancelled)`: the settings
  screen shows "The gamepad was disconnected: rebinding cancelled."); pages and focus never change. `MenuCanvas` and
  `PlayMode` each subscribe to `Input.JoyConnectionChanged` (Main needs no handler). `PlayMode` remembers the device of
  the last pad input (a button press or an axis past 0.5; a key, a click or a mouse move clears it: `PadInUse`); when
  that device is unplugged in Play from the menus and `PauseGate.PauseOnPadLost(State, inUse)` allows it, it raises
  `PauseRequested`. Reconnecting changes nothing until the pad sends an input.
- **Look.** `PlayCamera.Look(mouseDelta)` = `Turn(dx × 0.003 × Sensitivity, dy × 0.003 × Sensitivity × (InvertY ? −1 :
  1))`; the stick goes through `PlayCamera.PadLook(stick, delta)` → `PadLookMath.Turn(stick, PadSpeed, InvertY, delta)` →
  the same `Turn` (amended: `Turn`, `PadLook` and `PadSpeed` added beside `Sensitivity`/`InvertY`). Play polls the
  stick each rendered frame while it owns the input (not paused, no screen, no input script). Measured headless: the
  stick at full right for 518 ms at 4 rad/s turned 2.013 rad (one frame of latency), 0.1 inside the dead zone turned
  nothing, −0.575 (half the travel past the dead zone) turned at 2 rad/s, stick up with inversion lowered the pitch.
- **Help.** The pause menu's Controls page lists every action from the current bindings (keys and pad in two columns
  each; the look row "Mouse" / "Right stick"; Esc for skip and pause, Start for pause). Labels are ours
  (`InputMapAdapter.Label`: our names for Space, Shift, Ctrl, Alt, Caps Lock, Tab, Enter, keypad Enter, Esc, the arrows,
  the mouse buttons and every pad input in Xbox names; other keys by Godot's key name). The unused `help.<action>`,
  `input.arrows`, `input.double_forward`, `input.wheel` and `settings.controls.note` strings are removed.
- **Play's own screens take the pad** (Done-when 4 "fully playable with a gamepad"; not in the skeleton's file list):
  the text console (A or D-pad right next page, D-pad left previous, B closes, up/down scroll, through `MenuInput.Read`),
  the splash screen and the intro video (any pad button). The death screen already reads Godot's `ui_*` actions, which
  include the pad. `MenuInput`'s pad events now match every device (`Device = -1`).
- **Not verified with a real pad** (none on the writer's machine): every pad path was driven by simulated events
  (`Input.ParseInputEvent`, the `joy_connection_changed` signal emitted by hand). The hands-on pad list is Step 14; the
  ruling "Mouse and pad look" is marked "pending the pad".

**Files:**
- Create: `game/src/Controls/InputMapAdapter.cs`, `game/src/Controls/Model/PadLookMath.cs`, `game/src/Menus/ControlsTab.cs`
- Modify: `game/src/PlayInput.cs` (`Register(InputBindings)`; `HudHelp`, `look_*`, `Pause`), `game/src/PlayMode.cs` (the `pause` action, the skip, right-stick look, `PadInUse`, pause on pad loss), `game/src/PlayCamera.cs` (`Sensitivity`, `InvertY`, `PadSpeed`, `Turn`, `PadLook`), `game/src/Main.cs` (bindings at start and on change, H → `hud_help`, the help and settings screens get the bindings), `game/src/Settings.cs` (`MouseSensitivity`, `InvertY`, `PadLookSensitivity`, `Bindings`), `game/src/Menus/MenuInput.cs` (pad events on every device), `game/src/Menus/MenuCanvas.cs` (capture routing, pad loss, `Reveal`), `game/src/Menus/MenuScreen.cs` (`Capture`, `DeviceLost`), `game/src/Menus/Widgets.cs` (`MenuWidget.Reveal`, `Slider`/`Toggle` column), `game/src/Menus/UiSkin.cs` (`FitSize`), `game/src/Menus/SettingsScreen.cs` (the Controls tab, the notice line), `game/src/Menus/HelpScreen.cs` (current bindings), `game/src/Menus/Model/MenuNavigator.cs` (`DeviceLost`), `game/src/Menus/Model/PauseGate.cs` (`PauseOnPadLost`), `game/src/TextConsoleScreen.cs`, `game/src/SplashScreen.cs`, `game/src/IntroVideo.cs` (the pad), `game/text/strings.tsv`
- Test (create): `tests/OniNextgen.Formats.Tests/Controls/PadLookMathTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Menus/MenuNavigatorTests.cs`, `tests/OniNextgen.Formats.Tests/Menus/PauseGateTests.cs`, `tests/OniNextgen.Formats.Tests/Controls/ActionCatalogTests.cs` (PlayInput now registers every catalogue action)

**Interfaces:**
- Consumes: Task 8 (all; as built: `ActionCatalog` code constants equal Godot's enum values, labels `action.<name>`, `BindResult.RefusedKey`, `InputBindings.Unbound(bool)`, `RestoreRequired()` returning the restored actions, `Save()`/`Load(...)` of `bind.<action>`), Task 7 (`SettingsScreen(Settings, Difficulty?, bool, int)` with the Controls tab at index 0 holding only a note and Back at row 20; `Settings.Save` raises `Changed`; `Main.SettingsPage(tab, overPlay)`; checks pass `--settings=FILE` and `--save-root=DIR`), Task 3 (`HelpScreen(bool overPlay)`, `PauseGate.CanPause`, `PlayMode.PauseMenuEnabled`, `PauseRequested`, `State`, Main's `OpenPauseMenu`), Task 2 (`MenuNavigator.BeginCapture/EndCapture/Capturing/CaptureItem/CapturingPad`, `MenuCanvas._Input`, `MenuScreen`, `MenuWidget`, `MenuList.EnsureVisible`, `Slider`, `Toggle`, `MenuButton`, `Confirm.Ask`, `UiSkin`, `UiSounds`), `PlayInput.Read`, `PlayCamera.Look`, Godot `InputMap`, `InputEventKey.PhysicalKeycode`, `InputEventMouseButton`, `InputEventJoypadButton`, `InputEventJoypadMotion`, `Input.GetActionRawStrength`, `Input.JoyConnectionChanged`, `OS.GetKeycodeString`.
- Produces:
  - Pure: `bool MenuNavigator.DeviceLost(bool pad)` (**amended: returns whether a capture was cancelled**); `static bool PauseGate.PauseOnPadLost(PlayState state, bool padInUse)` (= `padInUse && CanPause(state)`); `static class PadLookMath` with `const float DeadZone = 0.15f` and `static System.Numerics.Vector2 Turn(System.Numerics.Vector2 stick, float radiansPerSecond, bool invertY, float deltaSeconds)` (a turn as the mouse: X right, Y down, radians this frame).
  - Game: `static class InputMapAdapter` (namespace `OniNextgen.Game.Controls`) with `const int AllDevices = -1`, `const float ActionDeadZone = 0.2f`, `const float CaptureThreshold = 0.5f`, `static void Apply(InputBindings bindings)`, `static InputBinding? FromEvent(InputEvent e)`, `static InputEvent? ToEvent(InputBinding binding)`, `static string Label(InputBinding binding)`.
  - `PlayInput.Register(InputBindings bindings)`; constants `PlayInput.HudHelp`, `LookLeft`, `LookRight`, `LookUp`, `LookDown`, `Pause`.
  - `Settings.MouseSensitivity` (`[controls] mouse_sensitivity`, 0.25–4, default 1), `Settings.InvertY` (`[controls] invert_y`), `Settings.PadLookSensitivity` (`[controls] pad_look_sensitivity`, 0.5–6, default 2.5), `Settings.Bindings` (`IReadOnlyDictionary<string,string>`, `[controls] bind.<action>`); constants `MinMouseSensitivity`, `MaxMouseSensitivity`, `DefaultPadLookSensitivity`, `MinPadLookSensitivity`, `MaxPadLookSensitivity`.
  - `PlayCamera.Sensitivity`, `PlayCamera.InvertY`, `PlayCamera.PadSpeed` (rad/s), `void PlayCamera.Turn(float yaw, float pitch)`, `bool PlayCamera.PadLook(Vector2 stick, double delta)`; `bool PlayMode.PadInUse`.
  - `MenuScreen`: `virtual bool Capture(InputEvent e)`, `virtual void DeviceLost(bool pad, bool captureCancelled)`; `MenuWidget`: `virtual void Reveal(string itemId)`; `Slider(…, Func<float,string>? format = null, int column = 0)`, `Toggle(…, bool value, int column = 0)`; `static int UiSkin.FitSize(string text, int size, float width, bool bold = false)`.
  - `sealed partial class ControlsTab : MenuWidget` with `const int VisibleRows = 7`, `const float HeaderHeight = 26, RowHeight = 34`, `ControlsTab(InputBindings bindings, int row, Action<string?, bool> notice, Action changed)`, `static string IdOf(string action, BindingColumn column)` (`bind.<action>.<0|1|2>`), `static bool TryParse(string itemId, out ActionInfo action, out BindingColumn column)`, `bool Capture(InputEvent e)`, `string? Leave()`, `void ResetAll()`.
  - `SettingsScreen(Settings settings, InputBindings bindings, Difficulty? difficulty, bool overPlay, int tab = 0)` (**amended: the bindings**), `string? SettingsScreen.Notice`; Controls item ids: the cells `bind.<action>.<column>`, `mouse_sensitivity`, `pad_sensitivity`, `invert_y`, `reset_controls`, `back` (row 100 on every tab). `HelpScreen(bool overPlay, InputBindings bindings)` (**amended**).
  - Strings: `controls.*`, `settings.controls.hint`, `help.column.keys`, `help.column.pad`, `input.*` names of keys, mouse buttons and pad inputs.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Controls/PadLookMathTests.cs` (the test project links `game/src/Controls/Model/**` since Task 8):
```csharp
using System.Numerics;
using OniNextgen.Game.Controls;

namespace OniNextgen.Formats.Tests.Controls;

/// <summary>The right stick turning the camera (the ruling "Mouse and pad look"): a radial dead zone, then radians per second at full deflection.</summary>
public class PadLookMathTests
{
    private const float Speed = 2.5f, Frame = 1 / 60f;

    [Fact]
    public void Dead_zone_ignores_small_deflection()
    {
        Assert.Equal(0.15f, PadLookMath.DeadZone);
        Assert.Equal(Vector2.Zero, PadLookMath.Turn(Vector2.Zero, Speed, invertY: false, Frame));
        Assert.Equal(Vector2.Zero, PadLookMath.Turn(new Vector2(0.1f, 0.1f), Speed, invertY: false, Frame));   // length 0.141: inside
        Assert.Equal(Vector2.Zero, PadLookMath.Turn(new Vector2(0, -0.15f), Speed, invertY: true, Frame));
        Assert.Equal(Vector2.Zero, PadLookMath.Turn(new Vector2(1, 0), Speed, invertY: false, 0));             // no time, no turn
        Assert.NotEqual(Vector2.Zero, PadLookMath.Turn(new Vector2(0.12f, 0.12f), Speed, invertY: false, Frame));   // length 0.170: outside
    }

    [Fact]
    public void Full_deflection_turns_the_sensitivity_per_second()
    {
        var right = PadLookMath.Turn(new Vector2(1, 0), Speed, invertY: false, 1);
        Assert.Equal(2.5f, right.X, 5);
        Assert.Equal(0, right.Y, 5);
        var down = PadLookMath.Turn(new Vector2(0, 1), 4, invertY: false, 0.5f);
        Assert.Equal(0, down.X, 5);
        Assert.Equal(2, down.Y, 5);
        // A diagonal at full travel turns at the same speed along its direction (radial, not per axis).
        var diagonal = PadLookMath.Turn(Vector2.Normalize(new Vector2(1, -1)), Speed, invertY: false, 1);
        Assert.Equal(2.5f, diagonal.Length(), 4);
        // A stick reporting more than full travel (a corner of a square gate) is not faster.
        Assert.Equal(2.5f, PadLookMath.Turn(new Vector2(1, 1), Speed, invertY: false, 1).Length(), 4);
        // One frame at 60 Hz: a 60th of it.
        Assert.Equal(2.5f / 60, PadLookMath.Turn(new Vector2(-1, 0), Speed, invertY: false, Frame).Length(), 5);
    }

    [Fact]
    public void Deflection_is_rescaled_past_the_dead_zone()
    {
        // Half way between the dead zone's edge and full travel: half the speed, so the turn starts from zero.
        float half = PadLookMath.DeadZone + (1 - PadLookMath.DeadZone) / 2;
        Assert.Equal(1.25f, PadLookMath.Turn(new Vector2(half, 0), Speed, invertY: false, 1).X, 4);
        float justOut = PadLookMath.DeadZone + 0.0085f;
        Assert.Equal(0.025f, PadLookMath.Turn(new Vector2(0, justOut), Speed, invertY: false, 1).Y, 3);
        // Linear past the dead zone: 0.15 + 0.85 × k gives k of the speed.
        Assert.Equal(0.25f * Speed, PadLookMath.Turn(new Vector2(-(0.15f + 0.85f * 0.25f), 0), Speed, invertY: false, 1).Length(), 4);
    }

    [Fact]
    public void Invert_y_flips_pitch_only()
    {
        var stick = new Vector2(0.6f, -0.7f);
        var normal = PadLookMath.Turn(stick, Speed, invertY: false, Frame);
        var inverted = PadLookMath.Turn(stick, Speed, invertY: true, Frame);
        Assert.Equal(normal.X, inverted.X);
        Assert.Equal(-normal.Y, inverted.Y);
        Assert.True(normal.Y < 0);   // the stick pushed up turns up, like the mouse moved up
    }
}
```

In `tests/OniNextgen.Formats.Tests/Menus/MenuNavigatorTests.cs`, add after `While_capturing_navigation_commands_are_ignored` (before the class's closing brace):
```csharp
    [Fact]
    public void A_lost_pad_during_capture_cancels_it()
    {
        var nav = new MenuNavigator();
        nav.Push(MainPage());
        nav.Hover("new");
        nav.BeginCapture("new", pad: true);
        Assert.True(nav.DeviceLost(pad: true));
        Assert.False(nav.Capturing);
        Assert.False(nav.CapturingPad);
        Assert.Null(nav.CaptureItem);
        Assert.Equal(new NavOutcome(NavResult.Moved, "quit"), nav.Handle(MenuCommand.Down));   // the keys work again at once
        // A keyboard capture is not the pad's: it goes on (the player is at the keyboard).
        nav.BeginCapture("quit");
        Assert.False(nav.DeviceLost(pad: true));
        Assert.True(nav.Capturing);
        Assert.Equal("quit", nav.CaptureItem);
        // Losing a pad with no capture running changes nothing.
        nav.EndCapture();
        Assert.False(nav.DeviceLost(pad: true));
        Assert.False(nav.Capturing);
    }

    [Fact]
    public void A_lost_pad_keeps_the_focus()
    {
        var nav = new MenuNavigator();
        nav.Push(MainPage());
        nav.Handle(MenuCommand.Down);
        nav.Push(Column("settings", items: new[] { new MenuItem("a", 0), new MenuItem("b", 1), new MenuItem("back", 2) }), focus: "b");
        nav.BeginCapture("b", pad: true);
        nav.DeviceLost(pad: true);
        Assert.Equal(2, nav.Depth);
        Assert.Equal("b", nav.Top!.Focus);
        Assert.Equal(new NavOutcome(NavResult.Popped, "settings"), nav.Handle(MenuCommand.Back));
        Assert.Equal("new", nav.Top!.Focus);   // the page below kept its focus too
    }
```

In `tests/OniNextgen.Formats.Tests/Menus/PauseGateTests.cs`, add after `Escape_skips_when_a_skip_is_offered_and_pauses_otherwise`:
```csharp
    [Fact]
    public void Pad_lost_in_play_requests_pause_only_when_the_pad_was_in_use()
    {
        Assert.True(PauseGate.PauseOnPadLost(Playing, padInUse: true));
        Assert.False(PauseGate.PauseOnPadLost(Playing, padInUse: false));   // she plays with the keyboard: nothing happens
        Assert.True(PauseGate.PauseOnPadLost(Playing with { SkipOffered = true }, padInUse: true));   // a skippable span pauses as Start would
        // Whatever refuses the pause refuses it here too (the screen or the skip has the input; nothing is playing).
        Assert.False(PauseGate.PauseOnPadLost(Playing with { ScreenOpen = true }, padInUse: true));
        Assert.False(PauseGate.PauseOnPadLost(Playing with { SkipRunning = true }, padInUse: true));
        Assert.False(PauseGate.PauseOnPadLost(Playing with { Loading = true }, padInUse: true));
        Assert.False(PauseGate.PauseOnPadLost(Playing with { Dying = true }, padInUse: true));
        Assert.False(PauseGate.PauseOnPadLost(Playing with { Active = false }, padInUse: true));
    }
```

In `tests/OniNextgen.Formats.Tests/Controls/ActionCatalogTests.cs`, `Every_play_input_action_is_rebindable_or_fixed`, replace
```csharp
        // The catalogue's actions PlayInput does not register yet are the ones milestone 6 adds (H as an action, the right stick).
        var added = rebindable.Except(names).ToHashSet();
        Assert.Subset(new HashSet<string> { ActionCatalog.HudHelp, ActionCatalog.LookLeft, ActionCatalog.LookRight, ActionCatalog.LookUp, ActionCatalog.LookDown }, added);
```
with
```csharp
        // PlayInput registers every catalogue action (milestone 6 Task 9 added H as an action, the right stick and the pause).
        Assert.Subset(names, rebindable);
        Assert.Subset(names, ActionCatalog.FixedActions.ToHashSet());
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~PadLookMathTests|FullyQualifiedName~MenuNavigatorTests|FullyQualifiedName~PauseGateTests|FullyQualifiedName~ActionCatalogTests"`
Expected: FAIL: the build stops with `error CS0103: The name 'PadLookMath' does not exist in the current context`,
`error CS0117: 'PauseGate' does not contain a definition for 'PauseOnPadLost'` and
`error CS1061: 'MenuNavigator' does not contain a definition for 'DeviceLost'`.

- [ ] **Step 3: The pure parts: pad look, pad loss in the navigator and the pause gate**

Create `game/src/Controls/Model/PadLookMath.cs`:
```csharp
using System;
using System.Numerics;

namespace OniNextgen.Game.Controls;

/// <summary>
/// The right stick turning the play camera (milestone 6, the ruling "Mouse and pad look"): a radial dead zone of
/// <see cref="DeadZone"/> (a resting stick drifts a little; radial, so a diagonal is not cut to an axis), the travel
/// past it rescaled to 0–1 so the turn starts from zero, and full travel turning <c>radiansPerSecond</c> along the
/// stick's direction (a square gate's corners are not faster). The result is a turn "as the mouse": X right, Y down,
/// in radians for this frame; <c>invertY</c> flips the pitch only. Pure C# (System.Numerics, no Godot types) so the
/// tests can compile it.
/// </summary>
public static class PadLookMath
{
    public const float DeadZone = 0.15f;

    public static Vector2 Turn(Vector2 stick, float radiansPerSecond, bool invertY, float deltaSeconds)
    {
        float length = stick.Length();
        if (length <= DeadZone || deltaSeconds <= 0 || !float.IsFinite(length)) return Vector2.Zero;
        float travel = Math.Min(1, (length - DeadZone) / (1 - DeadZone));
        var turn = stick / length * (travel * radiansPerSecond * deltaSeconds);
        return new Vector2(turn.X, invertY ? -turn.Y : turn.Y);
    }
}
```

In `game/src/Menus/Model/MenuNavigator.cs`, the class summary's last two lines become
```csharp
/// commands cycle the page's tabs. While a key capture runs (rebinding) every command is ignored: the capture reads the
/// raw input; a gamepad capture ends when the pad is unplugged (<see cref="DeviceLost"/>). Pure C# (no Godot types)
/// so the tests can compile it.
```
and after `EndCapture()` add:
```csharp
    /// <summary>
    /// A device went away (milestone 6, Review Focus 5): a capture waiting for that kind of input
    /// (<paramref name="pad"/>: a gamepad capture) is cancelled; true when one was. The pages and their focus stay as
    /// they are, so the keyboard and the mouse go on where the pad left off.
    /// </summary>
    public bool DeviceLost(bool pad)
    {
        if (!Capturing || CapturingPad != pad) return false;
        EndCapture();
        return true;
    }
```

In `game/src/Menus/Model/PauseGate.cs`, after `EscapeSkips` add:
```csharp
    /// <summary>
    /// A gamepad was unplugged in Play (milestone 6, Review Focus 5; the modern convention, the original had no pads):
    /// the pause menu opens when that pad was what she played with (<paramref name="padInUse"/>: the last input came
    /// from it) and the pause may open now; with the keyboard and mouse in use nothing happens.
    /// </summary>
    public static bool PauseOnPadLost(PlayState state, bool padInUse) => padInUse && CanPause(state);
```

- [ ] **Step 4: Run the tests**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~PadLookMathTests|FullyQualifiedName~MenuNavigatorTests|FullyQualifiedName~PauseGateTests|FullyQualifiedName~ActionCatalogTests"`
Expected: 28 passed, 1 failed: `ActionCatalogTests.Every_play_input_action_is_rebindable_or_fixed` (`Assert.Subset()
Failure`: `PlayInput` does not name `hud_help`, the `look_*` actions and `pause` yet; Step 5 adds them).

- [ ] **Step 5: The bindings into Godot: settings, the input-map adapter, Play's actions, the camera's look**

In `game/src/Settings.cs`: add `using System.Collections.Generic;` after `using System;`; in the class summary, before
the line `/// <see cref="Save"/> raises <see cref="Changed"/>: …`, add
```csharp
/// The controls (<c>[controls]</c>): <c>mouse_sensitivity</c> (0.25–4 × the base mouse look), <c>invert_y</c>,
/// <c>pad_look_sensitivity</c> (the right stick's turn at full deflection, 0.5–6 rad/s) and the bindings
/// (<c>bind.&lt;action&gt; = "&lt;primary&gt;;&lt;secondary&gt;;&lt;pad&gt;"</c>, InputBindings' format; an action not
/// stored keeps its defaults).
```
after `public float FieldOfView { get; set; } = VideoOptions.DefaultFov;` add
```csharp

    /// <summary>The ruling "Mouse and pad look": the mouse look × this, the vertical look inverted (mouse and stick), the stick's speed in rad/s.</summary>
    public float MouseSensitivity { get; set; } = 1;

    public bool InvertY { get; set; }

    public float PadLookSensitivity { get; set; } = DefaultPadLookSensitivity;

    /// <summary>The stored bindings, <c>bind.&lt;action&gt;</c> → its three slots (InputBindings.Save / Load); empty = every default.</summary>
    public IReadOnlyDictionary<string, string> Bindings { get; set; } = new Dictionary<string, string>();

    public const float MinMouseSensitivity = 0.25f, MaxMouseSensitivity = 4f;
    public const float DefaultPadLookSensitivity = 2.5f, MinPadLookSensitivity = 0.5f, MaxPadLookSensitivity = 6f;
```
in `Load`, after the `settings.FieldOfView = …` line, add
```csharp
            settings.MouseSensitivity = Clamped(config.GetValue("controls", "mouse_sensitivity", 1f).AsDouble(), MinMouseSensitivity, MaxMouseSensitivity, 1);
            settings.InvertY = config.GetValue("controls", "invert_y", false).AsBool();
            settings.PadLookSensitivity = Clamped(config.GetValue("controls", "pad_look_sensitivity", DefaultPadLookSensitivity).AsDouble(),
                MinPadLookSensitivity, MaxPadLookSensitivity, DefaultPadLookSensitivity);
            var bindings = new Dictionary<string, string>();
            if (config.HasSection("controls"))
                foreach (var key in config.GetSectionKeys("controls"))
                    if (key.StartsWith("bind.", StringComparison.Ordinal))
                        bindings[key] = config.GetValue("controls", key, "").AsString();
            settings.Bindings = bindings;
```
in `Save`, after `config.SetValue("video", "fov", FieldOfView);`, add
```csharp
        config.SetValue("controls", "mouse_sensitivity", MouseSensitivity);
        config.SetValue("controls", "invert_y", InvertY);
        config.SetValue("controls", "pad_look_sensitivity", PadLookSensitivity);
        foreach (var (key, value) in Bindings) config.SetValue("controls", key, value);
```
and before `private static float Volume(…)` add
```csharp
    /// <summary><paramref name="value"/> within <paramref name="min"/>–<paramref name="max"/> (a value that is not a number: <paramref name="fallback"/>).</summary>
    private static float Clamped(double value, float min, float max, float fallback) =>
        double.IsFinite(value) ? Math.Clamp((float)value, min, max) : fallback;

```

Create `game/src/Controls/InputMapAdapter.cs` (Godot side, beside the pure `Model/` folder; not linked into the tests):
```csharp
using System;
using Godot;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Controls;

/// <summary>
/// The player's <see cref="InputBindings"/> in Godot's <see cref="InputMap"/> (milestone 6, the ruling "Rebindable
/// actions"): every rebindable action gets the events of its three slots — keys by physical key code (WASD stays put on
/// other layouts), mouse buttons, and pad buttons and axis directions on any pad (<see cref="AllDevices"/>). The moves
/// and the triggers count past <see cref="ActionDeadZone"/> (Godot rescales the travel past it); the <c>look_*</c>
/// actions keep no dead zone of their own (Play reads their raw strength and applies <see cref="PadLookMath"/>'s radial
/// one). A captured input (<see cref="FromEvent"/>) is a key or button press, or a stick or trigger pushed past half its
/// travel. <see cref="Label"/> names an input in our words: the keys with our names (Space, Shift, the arrows…), the
/// mouse buttons and every pad input (Xbox names); any other key by Godot's name for it.
/// </summary>
public static class InputMapAdapter
{
    /// <summary>Godot's device id that matches every pad (<c>InputMap.ALL_DEVICES</c>).</summary>
    public const int AllDevices = -1;

    /// <summary>The dead zone of the rebindable actions' pad axes (Godot's default for new actions; the ui_* actions use 0.5).</summary>
    public const float ActionDeadZone = 0.2f;

    /// <summary>How far a stick or trigger must move for a capture to take it.</summary>
    public const float CaptureThreshold = 0.5f;

    private static readonly BindingColumn[] Columns = { BindingColumn.Primary, BindingColumn.Secondary, BindingColumn.Pad };

    /// <summary>Rebuilds every rebindable action's events from <paramref name="bindings"/> (adding the actions the first time).</summary>
    public static void Apply(InputBindings bindings)
    {
        foreach (var info in ActionCatalog.Rebindable)
        {
            if (InputMap.HasAction(info.Action)) InputMap.ActionEraseEvents(info.Action);
            else InputMap.AddAction(info.Action, info.PadOnly ? 0 : ActionDeadZone);
            foreach (var column in Columns)
                if (ToEvent(bindings.Get(info.Action, column)) is { } e)
                    InputMap.ActionAddEvent(info.Action, e);
        }
    }

    /// <summary>The input <paramref name="e"/> names for a capture: a press (not a key's repeat), or an axis past <see cref="CaptureThreshold"/>; else null.</summary>
    public static InputBinding? FromEvent(InputEvent e) => e switch
    {
        InputEventKey { Pressed: true, Echo: false } key when (key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode) is var code && code != Key.None =>
            InputBinding.OfKey((int)code),
        InputEventMouseButton { Pressed: true } mouse when mouse.ButtonIndex != MouseButton.None => InputBinding.OfMouse((int)mouse.ButtonIndex),
        InputEventJoypadButton { Pressed: true } pad => InputBinding.OfPadButton((int)pad.ButtonIndex),
        InputEventJoypadMotion motion when Math.Abs(motion.AxisValue) >= CaptureThreshold => InputBinding.OfPadAxis((int)motion.Axis, Math.Sign(motion.AxisValue)),
        _ => null,
    };

    /// <summary>The input-map event of <paramref name="binding"/> (null for none).</summary>
    public static InputEvent? ToEvent(InputBinding binding) => binding.Kind switch
    {
        BindingKind.Key => new InputEventKey { PhysicalKeycode = (Key)binding.Code },
        BindingKind.MouseButton => new InputEventMouseButton { ButtonIndex = (MouseButton)binding.Code },
        BindingKind.PadButton => new InputEventJoypadButton { ButtonIndex = (JoyButton)binding.Code, Device = AllDevices },
        BindingKind.PadAxis => new InputEventJoypadMotion { Axis = (JoyAxis)binding.Code, AxisValue = binding.AxisSign, Device = AllDevices },
        _ => null,
    };

    /// <summary><paramref name="binding"/> in our words ("" for none).</summary>
    public static string Label(InputBinding binding) => binding.Kind switch
    {
        BindingKind.Key => KeyLabel((Key)binding.Code),
        BindingKind.MouseButton => binding.Code switch
        {
            ActionCatalog.MouseLeft => Strings.Get("input.mouse_left"),
            ActionCatalog.MouseRight => Strings.Get("input.mouse_right"),
            ActionCatalog.MouseMiddle => Strings.Get("input.mouse_middle"),
            ActionCatalog.MouseWheelUp => Strings.Get("input.wheel_up"),
            ActionCatalog.MouseWheelDown => Strings.Get("input.wheel_down"),
            _ => Strings.Format("input.mouse_n", binding.Code),
        },
        BindingKind.PadButton => binding.Code switch
        {
            ActionCatalog.PadA => Strings.Get("input.pad_a"),
            ActionCatalog.PadB => Strings.Get("input.pad_b"),
            ActionCatalog.PadX => Strings.Get("input.pad_x"),
            ActionCatalog.PadY => Strings.Get("input.pad_y"),
            ActionCatalog.PadBack => Strings.Get("input.pad_back"),
            ActionCatalog.PadStart => Strings.Get("input.pad_start"),
            ActionCatalog.PadLeftStick => Strings.Get("input.pad_l3"),
            ActionCatalog.PadRightStick => Strings.Get("input.pad_r3"),
            ActionCatalog.PadLeftShoulder => Strings.Get("input.pad_lb"),
            ActionCatalog.PadRightShoulder => Strings.Get("input.pad_rb"),
            ActionCatalog.PadDpadUp => Strings.Get("input.pad_dpad_up"),
            ActionCatalog.PadDpadDown => Strings.Get("input.pad_dpad_down"),
            ActionCatalog.PadDpadLeft => Strings.Get("input.pad_dpad_left"),
            ActionCatalog.PadDpadRight => Strings.Get("input.pad_dpad_right"),
            _ => Strings.Format("input.pad_button_n", binding.Code),
        },
        BindingKind.PadAxis => (binding.Code, binding.AxisSign) switch
        {
            (ActionCatalog.AxisLeftX, < 0) => Strings.Get("input.pad_ls_left"),
            (ActionCatalog.AxisLeftX, _) => Strings.Get("input.pad_ls_right"),
            (ActionCatalog.AxisLeftY, < 0) => Strings.Get("input.pad_ls_up"),
            (ActionCatalog.AxisLeftY, _) => Strings.Get("input.pad_ls_down"),
            (ActionCatalog.AxisRightX, < 0) => Strings.Get("input.pad_rs_left"),
            (ActionCatalog.AxisRightX, _) => Strings.Get("input.pad_rs_right"),
            (ActionCatalog.AxisRightY, < 0) => Strings.Get("input.pad_rs_up"),
            (ActionCatalog.AxisRightY, _) => Strings.Get("input.pad_rs_down"),
            (ActionCatalog.AxisTriggerLeft, > 0) => Strings.Get("input.pad_lt"),
            (ActionCatalog.AxisTriggerRight, > 0) => Strings.Get("input.pad_rt"),
            _ => Strings.Format("input.pad_axis_n", binding.Code + (binding.AxisSign < 0 ? "−" : "+")),
        },
        _ => "",
    };

    private static string KeyLabel(Key key) => key switch
    {
        Key.Space => Strings.Get("input.space"),
        Key.Shift => Strings.Get("input.shift"),
        Key.Ctrl => Strings.Get("input.ctrl"),
        Key.Alt => Strings.Get("input.alt"),
        Key.Capslock => Strings.Get("input.caps_lock"),
        Key.Tab => Strings.Get("input.tab"),
        Key.Enter => Strings.Get("input.enter"),
        Key.KpEnter => Strings.Get("input.kp_enter"),
        Key.Escape => Strings.Get("input.esc"),
        Key.Up => Strings.Get("input.key_up"),
        Key.Down => Strings.Get("input.key_down"),
        Key.Left => Strings.Get("input.key_left"),
        Key.Right => Strings.Get("input.key_right"),
        _ => OS.GetKeycodeString(key),
    };
}
```

In `game/src/PlayInput.cs`: add `using OniNextgen.Game.Controls;` after `using Godot;`; at the end of the class summary
(after `/// picker).`) add
```csharp
/// Milestone 6 (the rulings "Rebindable actions" and "Mouse and pad look"): the rebindable actions come from the
/// player's <see cref="InputBindings"/> (<see cref="InputMapAdapter.Apply"/>; the defaults are the keys above and the
/// ruling's pad layout), H is the action <see cref="HudHelp"/>, the right stick drives the four <c>look_*</c> actions, and
/// Esc and the pad's Start are the fixed <see cref="Pause"/> (Esc still skips when a skip is offered). The other fixed
/// actions (F5, B, the sparring keys, L, backquote) are registered here as before.
```
after `public const string Labels = "labels", Skip = "skip";` add
```csharp
    public const string HudHelp = "hud_help", LookLeft = "look_left", LookRight = "look_right", LookUp = "look_up", LookDown = "look_down";
    public const string Pause = "pause";
```
replace the whole `Register()` method (the rebindable actions' `Add`/`AddButton` lines go: the adapter registers them;
`skip` loses Esc, which is in `pause` now) with
```csharp
    /// <summary>The rebindable actions from <paramref name="bindings"/>, then the fixed ones (registered once).</summary>
    public static void Register(InputBindings bindings)
    {
        InputMapAdapter.Apply(bindings);
        Add(ScriptConsoleKey, Key.Quoteleft);
        Add(Labels, Key.L);
        if (!InputMap.HasAction(Pause))
        {
            Add(Pause, Key.Escape);
            InputMap.ActionAddEvent(Pause, new InputEventJoypadButton { ButtonIndex = JoyButton.Start, Device = InputMapAdapter.AllDevices });
        }
        Add(Respawn, Key.F5);
        Add(WeaponRack, Key.B);
        Add(SparSpawn, Key.G);
        Add(SparClear, Key.X);
        Add(SparPrevious, Key.Bracketleft);
        Add(SparNext, Key.Bracketright);
        Add(SparPassive, Key.P);
        Add(SparCalmer, Key.Minus);
        Add(SparFiercer, Key.Equal);
    }
```
and delete the `AddButton` method at the end of the class (nothing uses it).

In `game/src/PlayCamera.cs`: add `using OniNextgen.Game.Controls;` after `using OniNextgen.Formats.Domain;`, and replace
```csharp
    public void Look(Vector2 mouseDelta) =>
        Orbit(Yaw - mouseDelta.X * MouseSensitivity, Pitch - mouseDelta.Y * MouseSensitivity, Distance);
```
with
```csharp
    /// <summary>
    /// Milestone 6 (the ruling "Mouse and pad look"): the mouse look × <see cref="Sensitivity"/> (<c>[controls]
    /// mouse_sensitivity</c>; <see cref="MouseSensitivity"/> is its 1×), the vertical look inverted when
    /// <see cref="InvertY"/>, and the right stick's turn at full deflection (<see cref="PadSpeed"/>, rad/s).
    /// </summary>
    public float Sensitivity { get; set; } = 1;

    public bool InvertY { get; set; }

    public float PadSpeed { get; set; } = Settings.DefaultPadLookSensitivity;

    public void Look(Vector2 mouseDelta) =>
        Turn(mouseDelta.X * MouseSensitivity * Sensitivity, mouseDelta.Y * MouseSensitivity * Sensitivity * (InvertY ? -1 : 1));

    /// <summary>Turns by <paramref name="yaw"/> and <paramref name="pitch"/> radians as the mouse would (positive: right and down).</summary>
    public void Turn(float yaw, float pitch) => Orbit(Yaw - yaw, Pitch - pitch, Distance);

    /// <summary>The right stick's look for one frame of <paramref name="delta"/> seconds (<see cref="PadLookMath"/>); false inside the dead zone.</summary>
    public bool PadLook(Vector2 stick, double delta)
    {
        var turn = PadLookMath.Turn(new System.Numerics.Vector2(stick.X, stick.Y), PadSpeed, InvertY, (float)delta);
        if (turn == System.Numerics.Vector2.Zero) return false;
        Turn(turn.X, turn.Y);
        return true;
    }
```

- [ ] **Step 6: Play: the pause action, the skip, the right stick, pad loss**

In `game/src/PlayMode.cs`, replace
```csharp
    /// <summary>Raised by Esc (no skip offered, none running) or the pad's Start while <see cref="PauseMenuEnabled"/>.</summary>
    public event Action? PauseRequested;
```
with
```csharp
    /// <summary>
    /// Raised by Esc (no skip offered, none running) or the pad's Start while <see cref="PauseMenuEnabled"/>; also when the
    /// pad she plays with is unplugged (milestone 6, Review Focus 5: <see cref="Menus.PauseGate.PauseOnPadLost"/>).
    /// </summary>
    public event Action? PauseRequested;

    /// <summary>The last input came from a gamepad (the pad's device id), not from the keyboard or the mouse.</summary>
    public bool PadInUse => _padDevice is not null;

    private int? _padDevice;
```
At the end of `_Ready`, after the `AiDebugOverlay` line, add
```csharp
        Input.JoyConnectionChanged += OnJoyConnectionChanged;
```
replace `public override void _ExitTree() => Stop();` with
```csharp
    public override void _ExitTree()
    {
        Input.JoyConnectionChanged -= OnJoyConnectionChanged;
        Stop();
    }

    /// <summary>What she plays with: a pad's button or a stick past half its travel makes it that pad; a key, a click or a mouse move the keyboard and mouse.</summary>
    public override void _Input(InputEvent e)
    {
        if (e is InputEventJoypadButton { Pressed: true } || e is InputEventJoypadMotion motion && Math.Abs(motion.AxisValue) >= 0.5f) _padDevice = e.Device;
        else if (e is InputEventKey { Pressed: true } or InputEventMouseButton { Pressed: true }) _padDevice = null;
        else if (e is InputEventMouseMotion mouse && mouse.Relative.LengthSquared() > 16) _padDevice = null;
    }

    /// <summary>
    /// A pad was unplugged: when it was the one in use, Play from the menus asks for the pause menu (when the pause may
    /// open). Plugging one in changes nothing until it sends an input.
    /// </summary>
    private void OnJoyConnectionChanged(long device, bool connected)
    {
        if (connected) return;
        bool inUse = _padDevice == (int)device;
        if (inUse) _padDevice = null;
        if (PauseMenuEnabled && Menus.PauseGate.PauseOnPadLost(State, inUse)) PauseRequested?.Invoke();
    }
```
in `_Process`, after `if (ScriptedLook is { } look && !Paused) _camera.Look(look);`, add
```csharp
        // The right stick (milestone 6, the ruling "Mouse and pad look"): the look_* actions' raw strength through PlayCamera's dead zone and speed.
        if (!Paused && _script is null && _camera.Current && !ScreenOpen)
            _camera.PadLook(new Vector2(Input.GetActionRawStrength(PlayInput.LookRight) - Input.GetActionRawStrength(PlayInput.LookLeft),
                Input.GetActionRawStrength(PlayInput.LookDown) - Input.GetActionRawStrength(PlayInput.LookUp)), delta);
```
in the summary of `_UnhandledInput`, after `/// backquote the script console; Esc or Enter skip when a skip is offered (else Esc is left to Main).`, add
```csharp
    /// Milestone 6: the inputs are the player's bindings (the pad's Back skips too); Esc and the pad's Start are the fixed
    /// <see cref="PlayInput.Pause"/>: Esc skips when a skip is offered, otherwise both ask for the pause menu in Play from
    /// the menus (else Esc goes on to Main and Start does nothing).
```
replace its first branch
```csharp
        if (e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start } && PauseMenuEnabled) PauseRequested?.Invoke();
```
with
```csharp
        if (e.IsActionPressed(PlayInput.Pause))
        {
            if (e is InputEventKey && _levelWorld is { Cutscene.CanSkip: true } && !SkipInProgress) _skipRequested = true;
            else if (PauseMenuEnabled && !SkipInProgress) PauseRequested?.Invoke();
            else return;
        }
```
and replace the body of the `PlayInput.Skip` branch
```csharp
            // Esc or Enter skip when a skip is offered; otherwise Esc asks for the pause menu (Play from the menus) or goes
            // on to Main (the level picker).
            bool escape = e is InputEventKey { PhysicalKeycode: Key.Escape } or InputEventKey { Keycode: Key.Escape };
            if (_levelWorld is not { Cutscene.CanSkip: true } || SkipInProgress)
            {
                if (!PauseMenuEnabled || !escape || SkipInProgress) return;
                PauseRequested?.Invoke();
            }
            else
            {
                _skipRequested = true;
            }
```
with
```csharp
            // Enter (or its rebinding) and the pad's Back skip when a skip is offered.
            if (_levelWorld is not { Cutscene.CanSkip: true } || SkipInProgress) return;
            _skipRequested = true;
```

- [ ] **Step 7: Our words for the controls**

In `game/text/strings.tsv`, replace the block from `# The controls page (help) and the names of inputs.` down to
`input.pad_start	pad Start	Start на геймпаде` (the help rows of every action, `input.arrows`, `input.double_forward`
and `input.wheel` go; the mouse names are capitalised: they stand alone in a cell now) with
```
# The controls page (help) and the names of inputs.
help.title	Controls	Управление
help.back	Back	Назад
help.column.keys	Keyboard and mouse	Клавиатура и мышь
help.column.pad	Gamepad	Геймпад
help.look	Look and aim	Обзор и прицел
help.pause	Pause	Пауза
input.mouse	Mouse	Мышь
input.alt	Alt	Alt
input.caps_lock	Caps Lock	Caps Lock
input.space	Space	Пробел
input.shift	Shift	Shift
input.ctrl	Ctrl	Ctrl
input.tab	Tab	Tab
input.enter	Enter	Enter
input.esc	Esc	Esc
input.mouse_left	Left mouse button	Левая кнопка мыши
input.mouse_right	Right mouse button	Правая кнопка мыши
input.mouse_middle	Middle mouse button	Средняя кнопка мыши
input.pad_start	Start	Start
input.kp_enter	Keypad Enter	Enter (цифр.)
input.key_up	Up arrow	Стрелка вверх
input.key_down	Down arrow	Стрелка вниз
input.key_left	Left arrow	Стрелка влево
input.key_right	Right arrow	Стрелка вправо
input.wheel_up	Wheel up	Колесо вверх
input.wheel_down	Wheel down	Колесо вниз
input.mouse_n	Mouse button {0}	Кнопка мыши {0}
input.pad_a	A	A
input.pad_b	B	B
input.pad_x	X	X
input.pad_y	Y	Y
input.pad_back	Back	Back
input.pad_l3	L3	L3
input.pad_r3	R3	R3
input.pad_lb	LB	LB
input.pad_rb	RB	RB
input.pad_lt	LT	LT
input.pad_rt	RT	RT
input.pad_dpad_up	D-pad up	Крестовина вверх
input.pad_dpad_down	D-pad down	Крестовина вниз
input.pad_dpad_left	D-pad left	Крестовина влево
input.pad_dpad_right	D-pad right	Крестовина вправо
input.pad_ls_up	Left stick up	Левый стик вверх
input.pad_ls_down	Left stick down	Левый стик вниз
input.pad_ls_left	Left stick left	Левый стик влево
input.pad_ls_right	Left stick right	Левый стик вправо
input.pad_rs_up	Right stick up	Правый стик вверх
input.pad_rs_down	Right stick down	Правый стик вниз
input.pad_rs_left	Right stick left	Правый стик влево
input.pad_rs_right	Right stick right	Правый стик вправо
input.pad_right_stick	Right stick	Правый стик
input.pad_button_n	Pad button {0}	Кнопка геймпада {0}
input.pad_axis_n	Pad axis {0}	Ось геймпада {0}
```
replace the line `settings.controls.note	…` (the Controls tab's placeholder) with
```
settings.controls.hint	Enter, a click or A: change · Esc or Start: cancel · LB, RB: tabs · Saved at once	Enter, щелчок или A: изменить · Esc или Start: отмена · LB, RB: вкладки · Сохраняется сразу
```
and append at the end of the file (after a blank line):
```
# The Controls tab (milestone 6 Task 9): rebinding, its notices, the look settings.
controls.column.primary	Keys / mouse	Клавиши / мышь
controls.column.secondary	Alternative	Запасная
controls.column.pad	Gamepad	Геймпад
controls.capture.key	Press a key or a mouse button… (Esc cancels)	Нажмите клавишу или кнопку мыши… (Esc — отмена)
controls.capture.pad	Press a gamepad button, or push a stick or a trigger… (Esc or Start cancels)	Нажмите кнопку геймпада или отклоните стик или курок… (Esc или Start — отмена)
controls.mouse_sensitivity	Mouse sensitivity	Чувствительность мыши
controls.pad_sensitivity	Gamepad camera speed	Скорость камеры с геймпада
controls.invert_y	Invert vertical look	Инверсия по вертикали
controls.reset_all	Reset all to defaults	Сбросить всё
controls.reset_title	Reset the controls	Сброс управления
controls.reset_body	Put every key and gamepad button\nback to its default?	Вернуть всем клавишам и кнопкам геймпада\nначальные значения?
controls.notice.swapped	{0} was on “{1}”: the two swapped.	{0} было у действия «{1}»: они поменялись.
controls.notice.unbound	{0} was on “{1}”, which now has no input.	{0} было у действия «{1}», теперь оно ничем не назначено.
controls.notice.reserved	{0} is kept for the pause and the developer keys.	{0} занята: пауза и клавиши разработчика.
controls.notice.keyboard_only	This column takes keys and mouse buttons.	В этом столбце — клавиши и кнопки мыши.
controls.notice.pad_only	This column takes gamepad buttons, sticks and triggers.	В этом столбце — кнопки, стики и курки геймпада.
controls.notice.restored	Back to their defaults (they had no key): {0}.	Возвращены начальные клавиши (их не было): {0}.
controls.notice.reset	Every control is back to its default.	Всё управление возвращено к начальному.
controls.notice.pad_lost	The gamepad was disconnected: rebinding cancelled.	Геймпад отключён: назначение отменено.
```
(Tabs separate the three columns; `\n` in `controls.reset_body` is the table's line-break escape.)

- [ ] **Step 8: The menus: capture, pad loss, the Controls tab, the help page**

In `game/src/Menus/MenuScreen.cs`, after `public virtual void Dismissed() { }` add
```csharp

    /// <summary>
    /// While a key capture runs (<see cref="MenuNavigator.BeginCapture"/>) every input comes here instead of the menu
    /// commands; true when the screen took it (it is then handled: nothing else sees it).
    /// </summary>
    public virtual bool Capture(InputEvent e) => false;

    /// <summary>A device went away (<paramref name="pad"/>: a gamepad); <paramref name="captureCancelled"/>: it ended the screen's capture.</summary>
    public virtual void DeviceLost(bool pad, bool captureCancelled) { }
```

In `game/src/Menus/Widgets.cs`: in `MenuWidget`, after `public virtual void Adjust(string itemId, int delta) { }` add
```csharp

    /// <summary><paramref name="itemId"/> (one of this widget's) took the focus: a scrolling widget brings it into view.</summary>
    public virtual void Reveal(string itemId) { }
```
`Slider`'s and `Toggle`'s constructors take an optional column (two settings side by side on one row):
```csharp
    public Slider(string itemId, string labelKey, int row, float min, float max, float step, float value, Func<float, string>? format = null,
        int column = 0)
        : base(itemId, row, column)
```
```csharp
    public Toggle(string itemId, string labelKey, int row, bool value, int column = 0) : base(itemId, row, column)
```
`KeyBindRow`'s summary becomes
```csharp
/// A controls row: the action's label and its three inputs (keyboard/mouse primary and secondary, gamepad) as text
/// (the widget test screen). The Controls tab's rows, with a focus and a capture per cell, are <see cref="ControlsTab"/>.
```
and in `MenuList`, before `/// <summary>Scrolls so that <paramref name="itemId"/> (a row of this list) is shown.</summary>`, add
```csharp
    public override void Reveal(string itemId) => EnsureVisible(itemId);

```

In `game/src/Menus/UiSkin.cs`, after `FontSize` add
```csharp

    /// <summary><paramref name="size"/>, made smaller (down to 8) until <paramref name="text"/> fits <paramref name="width"/> window pixels (long Russian labels).</summary>
    public static int FitSize(string text, int size, float width, bool bold = false)
    {
        while (size > 8 && TextWidth(text, size, bold) > width) size--;
        return size;
    }
```

In `game/src/Menus/MenuInput.cs`, the class summary's last line `/// gives one step per push past half its travel.` becomes
```csharp
/// gives one step per push past half its travel. The pad inputs match every pad (milestone 6 Task 9: the device id a
/// pad gets is not always 0, e.g. after it was plugged in again).
```
and in `Add` the pad events get `Device = Controls.InputMapAdapter.AllDevices`:
```csharp
        InputMap.ActionAddEvent(action, new InputEventJoypadButton { ButtonIndex = button, Device = Controls.InputMapAdapter.AllDevices });
        // The left stick is read by Stick (with its own push threshold); the actions carry it for completeness.
        if (action is Up or Down)
            InputMap.ActionAddEvent(action, new InputEventJoypadMotion { Axis = JoyAxis.LeftY, AxisValue = action == Up ? -1 : 1, Device = Controls.InputMapAdapter.AllDevices });
        if (action is Left or Right)
            InputMap.ActionAddEvent(action, new InputEventJoypadMotion { Axis = JoyAxis.LeftX, AxisValue = action == Left ? -1 : 1, Device = Controls.InputMapAdapter.AllDevices });
```

In `game/src/Menus/MenuCanvas.cs`: at the end of the class summary (after `/// plays the menu sounds. Hidden and not
processing while closed, so Play pays nothing for it.`) add
```csharp
/// Milestone 6 Task 9: while a key capture runs (rebinding) every input goes to the top screen's
/// <see cref="MenuScreen.Capture"/> instead; an unplugged pad cancels a pad capture (<see cref="MenuNavigator.DeviceLost"/>)
/// and changes nothing else, so the keyboard and the mouse go on with the same focus.
```
in `_Ready`, after `Strings.Changed += Refresh;`, add
```csharp
        Input.JoyConnectionChanged += OnJoyConnectionChanged;
```
replace `public override void _ExitTree() => Strings.Changed -= Refresh;` with
```csharp
    public override void _ExitTree()
    {
        Strings.Changed -= Refresh;
        Input.JoyConnectionChanged -= OnJoyConnectionChanged;
    }
```
replace `_Input` with (and add `OnJoyConnectionChanged` after it)
```csharp
    public override void _Input(InputEvent e)
    {
        if (!Open) return;
        if (Navigator.Capturing)
        {
            // The stick's push state follows even now, so the stick just bound does not also move the focus afterwards.
            MenuInput.Read(e);
            if (Top?.Capture(e) == true) GetViewport().SetInputAsHandled();
            return;
        }
        if (MenuInput.Read(e) is not { } command) return;
        GetViewport().SetInputAsHandled();
        Command(command);
    }

    /// <summary>A pad was unplugged (Review Focus 5): a pad capture is cancelled and the top screen told; nothing else changes.</summary>
    private void OnJoyConnectionChanged(long device, bool connected)
    {
        if (connected || !Open) return;
        bool cancelled = Navigator.DeviceLost(pad: true);
        Top?.DeviceLost(pad: true, cancelled);
        Top?.Redraw();
    }
```
and in `FocusMoved` replace
```csharp
        if (Navigator.Top?.Focus is { } focus && screen.WidgetOf(focus) is MenuList list) list.EnsureVisible(focus);
```
with
```csharp
        if (Navigator.Top?.Focus is { } focus) screen.WidgetOf(focus)?.Reveal(focus);
```

Create `game/src/Menus/ControlsTab.cs`:
```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Game.Controls;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The Controls tab's bindings (milestone 6, the rulings "Rebindable actions" and "Conflicts"; Review Focus 2 and 5): a
/// scrolling grid of every rebindable action in <see cref="ActionCatalog.Rebindable"/>'s order, <see cref="VisibleRows"/>
/// at a time, each with three cells — keys/mouse, the alternative, the gamepad — that are menu items of their own
/// (<c>bind.&lt;action&gt;.&lt;column&gt;</c>; the pad-only look actions have only the pad cell). Accept, a click or the pad's A
/// on a cell starts a capture (<see cref="MenuNavigator.BeginCapture"/>): the next key or mouse button (a keys cell), or
/// pad button or stick or trigger pushed past half way (the pad cell), is bound through <see cref="InputBindings.Bind"/>;
/// Esc or the pad's Start cancel; a reserved key (F1–F12) or an input of the other family is refused with a notice. A
/// conflict swaps (the notice names the other action, in red when that left it without any input of the family); the
/// empty cells of an action left without a family's input are framed in red. Every accepted change is saved at once
/// (<c>changed</c>). Leaving the tab or the screen (<see cref="Leave"/>) gives the required actions without a key their
/// defaults back. Unplugging the pad cancels a pad capture (the canvas, <see cref="MenuNavigator.DeviceLost"/>).
/// </summary>
public sealed partial class ControlsTab : MenuWidget
{
    public const int VisibleRows = 7;
    public const float HeaderHeight = 26, RowHeight = 34;

    /// <summary>The share of the width the action's label takes; the three cells share the rest.</summary>
    private const float LabelShare = 0.36f;

    private static readonly BindingColumn[] Columns = { BindingColumn.Primary, BindingColumn.Secondary, BindingColumn.Pad };
    private static readonly string[] ColumnKeys = { "controls.column.primary", "controls.column.secondary", "controls.column.pad" };

    private readonly InputBindings _bindings;
    private readonly Action<string?, bool> _notice;
    private readonly Action _changed;
    private int _first;

    /// <param name="notice">Shows a line under the tab (null clears it; true: in red).</param>
    /// <param name="changed">The bindings changed: store and apply them.</param>
    public ControlsTab(InputBindings bindings, int row, Action<string?, bool> notice, Action changed) : base("bind", row)
    {
        _bindings = bindings;
        _notice = notice;
        _changed = changed;
    }

    public static string IdOf(string action, BindingColumn column) => $"bind.{action}.{(int)column}";

    /// <summary>The action and column a cell's item id names.</summary>
    public static bool TryParse(string itemId, out ActionInfo action, out BindingColumn column)
    {
        action = null!;
        column = default;
        int dot = itemId.LastIndexOf('.');
        if (!itemId.StartsWith("bind.", StringComparison.Ordinal) || dot <= 5 || !int.TryParse(itemId[(dot + 1)..], out int c) || c is < 0 or > 2
            || ActionCatalog.Find(itemId[5..dot]) is not { } info)
            return false;
        action = info;
        column = (BindingColumn)c;
        return true;
    }

    private static bool CellEnabled(ActionInfo action, BindingColumn column) => !action.PadOnly || column == BindingColumn.Pad;

    public override IEnumerable<MenuItem> Items =>
        ActionCatalog.Rebindable.SelectMany((a, i) => Columns.Select(c => new MenuItem(IdOf(a.Action, c), Row + i, (int)c, Enabled && CellEnabled(a, c))));

    public override bool Owns(string itemId) => TryParse(itemId, out _, out _);

    /// <summary>Starts the capture of a cell: the next input of its family is bound to it.</summary>
    public override void Activate(string itemId)
    {
        if (Screen.Canvas is not { } canvas || !TryParse(itemId, out var action, out var column) || !CellEnabled(action, column)) return;
        canvas.Navigator.BeginCapture(itemId, pad: column == BindingColumn.Pad);
        _notice(Strings.Get(column == BindingColumn.Pad ? "controls.capture.pad" : "controls.capture.key"), false);
        Screen.Redraw();
    }

    public override void Reveal(string itemId)
    {
        int i = IndexOf(itemId);
        if (i < 0) return;
        if (i < _first) _first = i;
        else if (i >= _first + VisibleRows) _first = i - VisibleRows + 1;
        QueueRedraw();
    }

    /// <summary>An input while a capture runs (from the canvas through the screen); true when it was taken (everything but mouse motion).</summary>
    public bool Capture(InputEvent e)
    {
        if (Screen.Canvas?.Navigator is not { Capturing: true, CaptureItem: { } item } navigator || !TryParse(item, out var action, out var column)) return false;
        if (e is InputEventMouseMotion) return false;
        if (e is InputEventKey { Pressed: true, Echo: false } key && (key.PhysicalKeycode == Key.Escape || key.Keycode == Key.Escape)
            || e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start })
        {
            navigator.EndCapture();
            _notice(null, false);
            UiSounds.Back();
            Screen.Redraw();
            return true;
        }
        if (InputMapAdapter.FromEvent(e) is not { } input) return true;   // a release, a key's repeat, a stick not yet half way
        navigator.EndCapture();
        var result = _bindings.Bind(action.Action, column, input);
        _notice(Describe(result, input), !result.Accepted || result.OtherLeftUnbound);
        if (result.Accepted)
        {
            UiSounds.Accept();
            _changed();
        }
        Screen.Redraw();
        return true;
    }

    /// <summary>
    /// Leaving the tab or the settings screen: every required action without a key or mouse button gets its defaults back
    /// (<see cref="InputBindings.RestoreRequired"/>, saved); the notice naming them, or null when none was missing.
    /// </summary>
    public string? Leave()
    {
        var restored = _bindings.RestoreRequired();
        if (restored.Count == 0) return null;
        _changed();
        string names = string.Join(", ", restored.Select(a => Strings.Get(ActionCatalog.Find(a)!.LabelKey)));
        GD.Print($"controls: restored the defaults of {string.Join(", ", restored)}");
        return Strings.Format("controls.notice.restored", names);
    }

    /// <summary>Every binding back to its default (after the confirmation), saved.</summary>
    public void ResetAll()
    {
        _bindings.ResetAll();
        _changed();
        _notice(Strings.Get("controls.notice.reset"), false);
        Screen.Redraw();
    }

    /// <summary>What a bind did, for the notice line (null: nothing to say).</summary>
    private static string? Describe(BindResult result, InputBinding input)
    {
        string name = InputMapAdapter.Label(input);
        if (!result.Accepted)
        {
            if (input.Kind == BindingKind.Key && ActionCatalog.ReservedKeys.Contains(input.Code)) return Strings.Format("controls.notice.reserved", name);
            return Strings.Get(input.IsPad ? "controls.notice.keyboard_only" : "controls.notice.pad_only");
        }
        if (result.SwappedWith is not { } other) return null;
        string otherLabel = Strings.Get(ActionCatalog.Find(other)!.LabelKey);
        return Strings.Format(result.OtherLeftUnbound ? "controls.notice.unbound" : "controls.notice.swapped", name, otherLabel);
    }

    /// <summary>The catalogue index of a cell's action, or −1.</summary>
    private static int IndexOf(string itemId)
    {
        if (!TryParse(itemId, out var action, out _)) return -1;
        for (int i = 0; i < ActionCatalog.Rebindable.Count; i++)
            if (ActionCatalog.Rebindable[i] == action) return i;
        return -1;
    }

    private Rect2 RowRect(int k) => new(0, (HeaderHeight + k * RowHeight) * S, Size.X - 14 * S, (RowHeight - 4) * S);

    private Rect2 CellRect(int k, int column)
    {
        var row = RowRect(k);
        float gap = 8 * S, left = row.Size.X * LabelShare, width = (row.Size.X - left - 2 * gap) / 3;
        return new Rect2(left + column * (width + gap), row.Position.Y + 2 * S, width, row.Size.Y - 4 * S);
    }

    protected override string? ItemAt(Vector2 local)
    {
        if (local.Y < HeaderHeight * S) return null;
        int k = (int)((local.Y - HeaderHeight * S) / (RowHeight * S)), i = _first + k;
        if (k >= VisibleRows || i >= ActionCatalog.Rebindable.Count) return null;
        var action = ActionCatalog.Rebindable[i];
        for (int c = 0; c < Columns.Length; c++)
            if (CellRect(k, c).HasPoint(local)) return IdOf(action.Action, Columns[c]);
        return IdOf(action.Action, action.PadOnly ? BindingColumn.Pad : BindingColumn.Primary);   // the label: its first cell
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel)
        {
            int step = wheel.ButtonIndex == MouseButton.WheelUp ? -1 : 1;
            _first = Math.Clamp(_first + step, 0, ActionCatalog.Rebindable.Count - VisibleRows);
            QueueRedraw();
            AcceptEvent();
            return;
        }
        base._GuiInput(e);
    }

    public override void _Draw()
    {
        float s = S;
        var unboundKeys = _bindings.Unbound(pad: false).ToHashSet();
        var unboundPad = _bindings.Unbound(pad: true).ToHashSet();
        var navigator = Screen.Canvas?.Navigator;
        string? capturing = navigator is { Capturing: true } ? navigator.CaptureItem : null;
        for (int c = 0; c < Columns.Length; c++)
        {
            var cell = CellRect(0, c);
            string title = Strings.Get(ColumnKeys[c]);
            UiSkin.DrawTextIn(this, new Rect2(cell.Position.X, 0, cell.Size.X, HeaderHeight * s), title, UiSkin.FitSize(title, UiSkin.FontSize(15, s), cell.Size.X),
                UiSkin.Accent);
        }
        var cut = UiSkin.Cut * 0.5f * s;
        for (int k = 0; k < VisibleRows && _first + k < ActionCatalog.Rebindable.Count; k++)
        {
            var action = ActionCatalog.Rebindable[_first + k];
            var row = RowRect(k);
            bool rowFocused = Columns.Any(c => Screen.IsFocused(IdOf(action.Action, c)));
            DrawColoredPolygon(UiSkin.CutRect(row, 0, 0, cut, cut), rowFocused ? UiSkin.ButtonFocused with { A = 0.35f } : new Color(0.06f, 0.14f, 0.27f, 0.35f));
            if (rowFocused) UiSkin.DrawMarker(this, new Vector2(-8 * s, row.Position.Y + row.Size.Y / 2), s, UiSkin.Text);
            bool flagged = unboundKeys.Contains(action.Action) || unboundPad.Contains(action.Action);
            string label = Strings.Get(action.LabelKey);
            float labelWidth = row.Size.X * LabelShare - 24 * s;
            UiSkin.DrawTextIn(this, new Rect2(row.Position, new Vector2(row.Size.X * LabelShare, row.Size.Y)), label,
                UiSkin.FitSize(label, UiSkin.FontSize(17, s), labelWidth, bold: true), flagged ? UiSkin.Danger : rowFocused ? UiSkin.TextFocused : UiSkin.Text,
                HorizontalAlignment.Left, bold: true, pad: 16 * s);
            for (int c = 0; c < Columns.Length; c++)
            {
                var column = Columns[c];
                var cell = CellRect(k, c);
                string id = IdOf(action.Action, column);
                if (!CellEnabled(action, column))
                {
                    DrawRect(cell, new Color(0, 0, 0, 0.25f));
                    continue;
                }
                bool focused = Screen.IsFocused(id), capture = capturing == id;
                var input = _bindings.Get(action.Action, column);
                bool missing = input.IsNone && (column == BindingColumn.Pad ? unboundPad : unboundKeys).Contains(action.Action);
                DrawRect(cell, capture ? UiSkin.ButtonFocused : focused ? UiSkin.Button : new Color(0, 0, 0, 0.55f));
                DrawRect(cell, missing ? UiSkin.Danger : focused || capture ? UiSkin.FrameLight : UiSkin.FrameDark, false, Math.Max(1, s));
                string text = capture ? "…" : input.IsNone ? "—" : InputMapAdapter.Label(input);
                var color = missing ? UiSkin.Danger : input.IsNone && !capture ? UiSkin.TextDisabled : focused || capture ? UiSkin.TextFocused : UiSkin.Text;
                UiSkin.DrawTextIn(this, cell, text, UiSkin.FitSize(text, UiSkin.FontSize(15, s), cell.Size.X - 8 * s), color);
            }
        }
        // The scroll position: a thin bar at the right.
        int count = ActionCatalog.Rebindable.Count;
        float top = HeaderHeight * s, track = VisibleRows * RowHeight * s;
        DrawRect(new Rect2(Size.X - 6 * s, top, 3 * s, track), new Color(UiSkin.FrameDark, 0.6f));
        DrawRect(new Rect2(Size.X - 6 * s, top + track * _first / count, 3 * s, track * VisibleRows / count), UiSkin.Frame);
    }
}
```

In `game/src/Menus/SettingsScreen.cs`: add `using OniNextgen.Game.Controls;` after `using OniNextgen.Formats.Templates;`;
the class summary becomes
```csharp
/// The settings screen (milestone 6, spec §3.5; the rulings "Video", "Subtitles", "Language default", "Rebindable
/// actions", "Mouse and pad look"): four tabs — Controls (the bindings, <see cref="ControlsTab"/>; mouse sensitivity,
/// the gamepad camera's speed, inverted vertical look, reset all with a confirmation), Audio (master, music, effects
/// and voice volumes, subtitles and their size), Gameplay (language, the slot's difficulty read-only, automatic reload,
/// awareness marks, enemy bars, objective marker, mirrored HUD, HUD size) and Video (display mode, window size, vsync,
/// frame-rate limit, field of view). Every change is written to <see cref="Settings"/> and saved at once
/// (<see cref="Settings.Save"/> raises <see cref="Settings.Changed"/>, on which Main applies the video settings and the
/// controls); volumes, subtitles and the HUD read the settings live, and a language change switches every open screen.
/// Tab / Shift+Tab, the pad's LB / RB or a click on a tab switch tabs; Back (Esc, the pad's B, the Back button) returns
/// to the menu it came from. Over Play (from the pause menu) the frozen game shows dimmed behind it. A notice line above
/// Back tells what a rebinding did (a swap, a refused key, the capture's prompt, the required controls restored on
/// leaving the Controls tab).
```
add the fields (after `private readonly Settings _settings;` and after `private int _tab;`)
```csharp
    private readonly ControlsTab _controls;
```
```csharp
    private string? _notice;
    private bool _noticeDanger;
```
replace the constructor's signature and its first lines (down to `var s = settings;`) with — the Controls tab is built
before the Audio rows:
```csharp
    /// <param name="bindings">The player's bindings (the Controls tab edits them; every change is stored in <paramref name="settings"/> and saved).</param>
    /// <param name="difficulty">The difficulty of the story game being played (shown read-only), or null outside one.</param>
    /// <param name="tab">The first tab (<see cref="MenuScreenIds.SettingsTabs"/>: 0 controls, 1 audio, 2 gameplay, 3 video).</param>
    public SettingsScreen(Settings settings, InputBindings bindings, Difficulty? difficulty, bool overPlay, int tab = 0)
    {
        _settings = settings;
        _overPlay = overPlay;
        var s = settings;

        // Controls: the bindings' grid, then two rows of two settings (navigation: rows 0–25, 40, 41, then Back).
        _controls = Place(0, new ControlsTab(bindings, 0, SetNotice, () => Save(() => s.Bindings = bindings.Save())),
            new Rect2(RowX, 160, RowWidth, ControlsTab.HeaderHeight + ControlsTab.VisibleRows * ControlsTab.RowHeight));
        const float half = (RowWidth - 16) / 2;
        Place(0, new Slider("mouse_sensitivity", "controls.mouse_sensitivity", 40, Settings.MinMouseSensitivity, Settings.MaxMouseSensitivity, 0.05f,
            s.MouseSensitivity, v => v.ToString("0.00", CultureInfo.InvariantCulture) + "×"), new Rect2(RowX, 434, half, 38)).Changed += v =>
            Save(() => s.MouseSensitivity = v);
        Place(0, new Slider("pad_sensitivity", "controls.pad_sensitivity", 40, Settings.MinPadLookSensitivity, Settings.MaxPadLookSensitivity, 0.25f,
            s.PadLookSensitivity, v => (v * 180 / MathF.PI).ToString("0", CultureInfo.InvariantCulture) + "°/s", column: 1),
            new Rect2(RowX + half + 16, 434, half, 38)).Changed += v => Save(() => s.PadLookSensitivity = v);
        Place(0, new Toggle("invert_y", "controls.invert_y", 41, s.InvertY), new Rect2(RowX, 478, half, 38)).Changed += v => Save(() => s.InvertY = v);
        Place(0, new MenuButton("reset_controls", "controls.reset_all", 41, 1), new Rect2(RowX + half + 16, 478, half, 38)).Pressed += () =>
            Canvas?.Push(Confirm.Ask("controls.reset_title", "controls.reset_body", () => _controls.ResetAll()));
```
at the end of the constructor Back moves to row 100 (it must stay after the Controls rows 0–25, 40 and 41):
```csharp
        Add(new MenuButton("back", "menu.back", 100), new Rect2((MenuLayout.Width - 300) / 2, PanelRect.End.Y - 96, 300, 46)).Pressed += () => Canvas?.Pop();
```
after `public override bool ShowsBackground => !_overPlay;` add
```csharp

    /// <summary>The notice line's text (null: none shown).</summary>
    public string? Notice => _notice;
```
replace `TabChanged` with (and add the three overrides after it)
```csharp
    public override void TabChanged(int tab)
    {
        // Leaving the Controls tab gives the required actions without a key their defaults back (Review Focus 2).
        SetNotice(_tab == 0 && tab != 0 ? _controls.Leave() : null, false);
        ShowTab(tab);
        ItemsChanged();
    }

    /// <summary>A capture runs: the Controls tab takes the input.</summary>
    public override bool Capture(InputEvent e) => _tab == 0 && _controls.Capture(e);

    public override void DeviceLost(bool pad, bool captureCancelled)
    {
        if (captureCancelled) SetNotice(Strings.Get("controls.notice.pad_lost"), true);
    }

    /// <summary>Closing the screen leaves the Controls tab too.</summary>
    public override void _ExitTree()
    {
        if (_tab == 0) _controls.Leave();
    }
```
in `_Draw`, replace the `if (_tab == 0) { … settings.controls.note … }` block and the hint's `UiSkin.DrawText(…
Strings.Get("settings.hint") …)` with
```csharp
        if (_notice is { } notice)
            UiSkin.DrawText(this, ToWindow(new Rect2(MenuLayout.Width / 2, PanelRect.End.Y - 124, 0, 0)).Position, notice,
                UiSkin.FitSize(notice, UiSkin.FontSize(17, s), RowWidth * s), _noticeDanger ? UiSkin.Danger : UiSkin.Accent, HorizontalAlignment.Center);
        string hint = Strings.Get(_tab == 0 ? "settings.controls.hint" : "settings.hint");
        UiSkin.DrawText(this, ToWindow(new Rect2(MenuLayout.Width / 2, PanelRect.End.Y - 38, 0, 0)).Position, hint,
            UiSkin.FitSize(hint, UiSkin.FontSize(14, s), RowWidth * s), UiSkin.TextDisabled, HorizontalAlignment.Center);
```
and before `private T Row<T>(int tab, T widget) where T : MenuWidget` add
```csharp
    private void SetNotice(string? text, bool danger)
    {
        _notice = text;
        _noticeDanger = danger;
        Redraw();
    }

    private T Place<T>(int tab, T widget, Rect2 rect) where T : MenuWidget
    {
        Add(widget, rect);
        _tabs[tab].Add(widget);
        return widget;
    }

```

Replace `game/src/Menus/HelpScreen.cs` with:
```csharp
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Game.Controls;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The controls page (the pause menu's "Controls"; our own text): every player action with its current inputs (the
/// player's bindings, milestone 6 Task 9) — the keys and mouse buttons, and the gamepad's — in two columns; the look
/// (the mouse, the right stick) and the fixed pause (Esc, Start) are listed too, and Esc skips as well as the skip's own
/// inputs. Over Play it dims the frozen game instead of showing the menu background.
/// </summary>
public sealed partial class HelpScreen : MenuScreen
{
    private static readonly Rect2 PanelRect = new(100, 40, 1080, 640);
    private const float ColumnWidth = 500, RowStep = 34, Top = 150;

    private readonly bool _overPlay;
    private readonly InputBindings _bindings;

    public HelpScreen(bool overPlay, InputBindings bindings)
    {
        _overPlay = overPlay;
        _bindings = bindings;
        Add(new MenuButton("back", "help.back", 0), new Rect2(PanelRect.Position.X + (PanelRect.Size.X - 300) / 2, PanelRect.End.Y - 66, 300, 46))
            .Pressed += () => Canvas?.Pop();
    }

    public override bool ShowsBackground => !_overPlay;

    public override MenuPage BuildPage() => Page("help");

    /// <summary>The rows: the label, the keys and mouse buttons, the pad's inputs.</summary>
    private List<(string Label, string Keys, string Pad)> Rows()
    {
        string Join(IEnumerable<InputBinding> inputs) => string.Join(", ", inputs.Where(b => !b.IsNone).Select(InputMapAdapter.Label));
        var rows = new List<(string, string, string)>();
        var look = ActionCatalog.Rebindable.Where(a => a.PadOnly).ToList();
        bool lookIsDefault = look.All(a => _bindings.Get(a.Action, BindingColumn.Pad) == a.Pad);
        rows.Add((Strings.Get("help.look"), Strings.Get("input.mouse"),
            lookIsDefault ? Strings.Get("input.pad_right_stick") : Join(look.Select(a => _bindings.Get(a.Action, BindingColumn.Pad)))));
        foreach (var action in ActionCatalog.Rebindable.Where(a => !a.PadOnly))
        {
            string keys = Join(new[] { _bindings.Get(action.Action, BindingColumn.Primary), _bindings.Get(action.Action, BindingColumn.Secondary) });
            if (action.Action == PlayInput.Skip) keys = keys.Length > 0 ? keys + ", " + Strings.Get("input.esc") : Strings.Get("input.esc");
            rows.Add((Strings.Get(action.LabelKey), keys, Join(new[] { _bindings.Get(action.Action, BindingColumn.Pad) })));
        }
        rows.Add((Strings.Get("help.pause"), Strings.Get("input.esc"), Strings.Get("input.pad_start")));
        return rows;
    }

    public override void _Draw()
    {
        float s = UiScale;
        if (_overPlay) DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0.01f, 0.03f, 0.75f));
        var panel = ToWindow(PanelRect);
        UiSkin.DrawPanel(this, panel, s);
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 22) * s, Strings.Get("help.title"), UiSkin.FontSize(32, s),
            UiSkin.Text, HorizontalAlignment.Center, bold: true);
        var rows = Rows();
        int perColumn = (rows.Count + 1) / 2;
        for (int column = 0; column < 2; column++)
        {
            float x = 130 + column * (ColumnWidth + 30);
            UiSkin.DrawText(this, ToWindow(new Rect2(x + 200, Top - 32, 0, 0)).Position, Strings.Get("help.column.keys"), UiSkin.FontSize(14, s), UiSkin.TextDisabled);
            UiSkin.DrawText(this, ToWindow(new Rect2(x + 380, Top - 32, 0, 0)).Position, Strings.Get("help.column.pad"), UiSkin.FontSize(14, s), UiSkin.TextDisabled);
        }
        for (int i = 0; i < rows.Count; i++)
        {
            var (label, keys, pad) = rows[i];
            float x = 130 + (i / perColumn) * (ColumnWidth + 30), y = Top + (i % perColumn) * RowStep;
            UiSkin.DrawText(this, ToWindow(new Rect2(x, y, 0, 0)).Position, label, UiSkin.FitSize(label, UiSkin.FontSize(16, s), 190 * s, bold: true),
                UiSkin.Text, bold: true);
            UiSkin.DrawText(this, ToWindow(new Rect2(x + 200, y, 0, 0)).Position, keys, UiSkin.FitSize(keys, UiSkin.FontSize(16, s), 172 * s), UiSkin.Accent);
            UiSkin.DrawText(this, ToWindow(new Rect2(x + 380, y, 0, 0)).Position, pad, UiSkin.FitSize(pad, UiSkin.FontSize(16, s), 120 * s), UiSkin.Accent);
        }
    }
}
```

- [ ] **Step 9: Play's own screens take the pad**

In `game/src/TextConsoleScreen.cs`, `_Input` starts with the pad:
```csharp
    public override void _Input(InputEvent e)
    {
        if (Visible && e is InputEventJoypadButton or InputEventJoypadMotion) PadInput(e);
```
(the rest of `_Input` unchanged), and before `private void Scroll(int lines)` add
```csharp
    /// <summary>The pad (milestone 6 Task 9): A or the D-pad right turns the page, the D-pad left back, B closes, up and down scroll (the menu inputs).</summary>
    private void PadInput(InputEvent e)
    {
        switch (Menus.MenuInput.Read(e))
        {
            case Menus.MenuCommand.Back:
                Close();
                break;
            case Menus.MenuCommand.Accept or Menus.MenuCommand.Right:
                Next();
                break;
            case Menus.MenuCommand.Left when _page > 0:
                _page--;
                ShowPage();
                break;
            case Menus.MenuCommand.Up:
                Scroll(-1);
                break;
            case Menus.MenuCommand.Down:
                Scroll(1);
                break;
            default:
                return;
        }
        GetViewport().SetInputAsHandled();
    }

```
(`MenuInput.Read` turns the pad's A, B, D-pad and left stick into menu commands; keys never reach it here.)

In `game/src/SplashScreen.cs`, `_Input`'s first line becomes
```csharp
        if (!Visible || e is not (InputEventKey { Pressed: true, Echo: false } or InputEventMouseButton { Pressed: true } or InputEventJoypadButton { Pressed: true })) return;
```
In `game/src/IntroVideo.cs`, the `Skipper`'s summary becomes `/// <summary>Any key, click or pad button skips.</summary>`
and its `_Input`'s first line
```csharp
            if (e is not (InputEventKey { Pressed: true, Echo: false } or InputEventMouseButton { Pressed: true } or InputEventJoypadButton { Pressed: true })) return;
```

- [ ] **Step 10: Main: the bindings at start and on every change**

In `game/src/Main.cs`: add `using OniNextgen.Game.Controls;` after `using OniNextgen.Formats.Templates;`; after the field
`private readonly Settings _settings;` add
```csharp
    // The player's bindings (milestone 6 Task 9): the input map follows them; the Controls tab edits them.
    private InputBindings _bindings = InputBindings.Defaults();
```
in `_Ready` replace `PlayInput.Register();` with
```csharp
        _bindings = LoadBindings();
        PlayInput.Register(_bindings);
```
after `ApplySettings();` (the line after `_settings.Changed += ApplySettings;`) add
```csharp
        _settings.Changed += ApplyControls;
        ApplyControls();
```
at the start of `_UnhandledInput` (before `if (e is not InputEventKey { Pressed: true, Echo: false } key) return;`) add
```csharp
        // H (or its rebinding, also a pad button): the original HUD help pictures and labels.
        if (e.IsActionPressed(PlayInput.HudHelp) && _play.Active && !_picker.Visible && !_characters.Visible)
        {
            _play.Hud.HelpShown = !_play.Hud.HelpShown;
            GetViewport().SetInputAsHandled();
            return;
        }
```
and delete the case
```csharp
            case Key.H when _play.Active && !_picker.Visible:
                _play.Hud.HelpShown = !_play.Hud.HelpShown;   // the original HUD help pictures and labels
                break;
```
The three `new HelpScreen(overPlay: …)` become `new HelpScreen(overPlay: false, _bindings)` (in `OpenMenuFromArgs`) and
`new HelpScreen(overPlay: true, _bindings)` (in `OpenMenuOverPlay` and `ShowPauseMenu`); `SettingsPage` becomes
```csharp
    private SettingsScreen SettingsPage(int tab, bool overPlay) =>
        new(_settings, _bindings, _play.Active && _session is { Kind: PlayModeKind.Story, SlotNumber: not null } session ? session.Difficulty : null, overPlay, tab);
```
and after `ApplySettings()` add
```csharp

    /// <summary>
    /// The player's bindings from the settings (milestone 6 Task 9; the ruling "Rebindable actions"): stored garbage is
    /// dropped with a warning; a required action left without a key (a crash in the middle of the Controls tab) gets its
    /// defaults back. Batch runs use the defaults, so the checks never depend on the player's keys.
    /// </summary>
    private InputBindings LoadBindings()
    {
        if (_args.Batch) return InputBindings.Defaults();
        var bindings = InputBindings.Load(_settings.Bindings, message => GD.PushWarning(message));
        foreach (var action in bindings.RestoreRequired()) GD.PushWarning($"controls: {action} had no key or mouse button; its defaults are back");
        return bindings;
    }

    /// <summary>
    /// The bindings into the input map, and the mouse and pad look into the play camera: at start and on every settings
    /// change (the Controls tab saves each change at once). Batch runs keep the 1× mouse, no inversion and 2.5 rad/s.
    /// </summary>
    private void ApplyControls()
    {
        InputMapAdapter.Apply(_bindings);
        if (_args.Batch) return;
        _play.Camera.Sensitivity = _settings.MouseSensitivity;
        _play.Camera.InvertY = _settings.InvertY;
        _play.Camera.PadSpeed = _settings.PadLookSensitivity;
    }
```

- [ ] **Step 11: Build, run the whole suite and every check**

Run: `dotnet build game/OniNextgen.Game.csproj`, then `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`
Expected: the game builds with 0 errors and 0 warnings; 1587 passed and 217 skipped without the data (1804 tests: 7
new); 1804 passed and none skipped with it.

Run: walk, duel, range, script, playthrough and ai checks headless (as in Task 1, Step 10).
Expected: each exits 0 with the same lines as after Task 8 (batch runs register the default bindings, which are 5a's
keys; the checks drive Play through input scripts, not the input map).

- [ ] **Step 12: Rebinding and the pad, simulated (no gamepad needed)**

A throw-away driver (never committed) starts the main scene with the run's arguments and feeds it menu commands, keys,
mouse buttons, pad buttons and stick motion through `Input.parse_input_event` (what the OS would deliver), and emits
Godot's `joy_connection_changed` signal by hand for an unplugged pad. **Every run passes a throw-away `--settings` and
`--save-root`**, so the player's settings and saves are never read or written; the user folder is compared before
and after (Godot's own `logs/` aside).
```bash
CHECK_DRIVER="$(mktemp -d)/controls_check.gd"
cat > "$CHECK_DRIVER" <<'GD'
extends SceneTree
# Task 9's check driver (never committed): starts the main scene with the run's arguments and plays the steps of
# $STEPS (separated by ";") one per frame once the menu (or, with "play", Play) is up:
#   cmd:N        MenuCanvas.Command(N)  (0 Up, 1 Down, 2 Left, 3 Right, 4 Accept, 5 Back, 6 NextTab, 7 PreviousTab)
#   key:CODE     a key pressed and released (physical key code)      hold:CODE / up:CODE  pressed only / released only
#   pad:N        pad 0's button N pressed and released               axis:A:V  pad 0's axis A at V
#   mouse:N      mouse button N pressed and released                 lost:D    pad D unplugged (the engine's signal)
#   focus:ID     prints whether the top screen has ID focused        notice    prints the settings screen's notice
#   events:A,B   prints the input map's events of those actions      top       prints the top screen's script and the canvas
#   play         waits until Play runs                               ms:N      waits N milliseconds
#   look         prints the play camera's yaw and pitch              action:A  prints whether A is held
#   help         prints whether the HUD help shows                   prop:NAME prints Play's property NAME
var main: Node
var frame := 0
var steps: PackedStringArray
var wait_until := 0
var waiting_play := false

func _initialize() -> void:
	steps = OS.get_environment("STEPS").split(";", false)
	main = load("res://scenes/Main.tscn").instantiate()
	root.add_child(main)

func _key(code: int, pressed: bool) -> void:
	var e := InputEventKey.new()
	e.physical_keycode = code
	e.keycode = code
	e.pressed = pressed
	Input.parse_input_event(e)

func _pad(button: int, pressed: bool) -> void:
	var e := InputEventJoypadButton.new()
	e.device = 0
	e.button_index = button
	e.pressed = pressed
	Input.parse_input_event(e)

func _process(_delta: float) -> bool:
	frame += 1
	var canvas: Node = main.get_node_or_null("Menus")
	var play: Node = main.get_node_or_null("Play")
	if frame < 30 or canvas == null:
		return false
	if Time.get_ticks_msec() < wait_until:
		return false
	if waiting_play:
		if not play.get("Active"):
			return false
		waiting_play = false
	if steps.size() == 0:
		print("check: done")
		quit(0)
		return false
	var step := steps[0]
	steps.remove_at(0)
	var parts := step.split(":")
	match parts[0]:
		"cmd": canvas.Command(int(parts[1]))
		"key":
			_key(int(parts[1]), true)
			_key(int(parts[1]), false)
		"hold": _key(int(parts[1]), true)
		"up": _key(int(parts[1]), false)
		"pad":
			_pad(int(parts[1]), true)
			_pad(int(parts[1]), false)
		"axis":
			var m := InputEventJoypadMotion.new()
			m.device = 0
			m.axis = int(parts[1])
			m.axis_value = float(parts[2])
			Input.parse_input_event(m)
		"mouse":
			for pressed in [true, false]:
				var b := InputEventMouseButton.new()
				b.button_index = int(parts[1])
				b.pressed = pressed
				Input.parse_input_event(b)
		"lost": Input.joy_connection_changed.emit(int(parts[1]), false)
		"focus": print("check: focus %s %s" % [parts[1], canvas.Top.IsFocused(parts[1]) if canvas.Top != null else "no screen"])
		"notice": print("check: notice %s" % [canvas.Top.get("Notice")])
		"events":
			for action in parts[1].split(","):
				var names := []
				for e in InputMap.action_get_events(action):
					names.append(e.as_text())
				print("check: %s = %s" % [action, ", ".join(names)])
		"top": print("check: menu open=%s top=%s" % [canvas.visible, canvas.Top.get_script().resource_path.get_file() if canvas.Top != null else "none"])
		"play": waiting_play = true
		"ms": wait_until = Time.get_ticks_msec() + int(parts[1])
		"look":
			var cam: Node = play.get_node("PlayCamera")
			print("check: look yaw=%.3f pitch=%.3f at %d ms" % [cam.get("Yaw"), cam.get("Pitch"), Time.get_ticks_msec()])
		"action": print("check: %s held=%s" % [parts[1], Input.is_action_pressed(parts[1])])
		"prop": print("check: %s=%s" % [parts[1], play.get(parts[1])])
		"help": print("check: hud help=%s" % [play.get_node("Hud").get("HelpShown")])
	return false
GD
CHECK="$(mktemp -d)"; SAVES="$(mktemp -d)"; SAVES_D="$(mktemp -d)"
cp "$CHECK_DRIVER" game/controls_check.gd   # the driver below, saved as $CHECK_DRIVER
USERDIR="$HOME/Library/Application Support/Godot/app_userdata/oni-nextgen"   # Linux: ~/.local/share/godot/app_userdata/oni-nextgen
userstate() { ls -1 "$USERDIR"; find "$USERDIR" -type f -not -path "*/logs/*" -not -path "*/shader_cache/*" -exec shasum {} +; }
userstate > "$CHECK/user-before.txt" 2>&1
run() { ONI_DATA="${ONI_DATA:-$ONI_DATA_AE}" godot-mono --headless --path game -s res://controls_check.gd -- "$@" 2>&1 \
  | grep -E "^check|^controls:|^play: level|ERROR"; }
D11="cmd:1;cmd:1;cmd:1;cmd:1;cmd:1;cmd:1;cmd:1;cmd:1;cmd:1;cmd:1;cmd:1"
echo "== A: the Controls tab (an interactive headless run: the stored bindings are used and saved)"
STEPS="focus:bind.move_forward.0;cmd:1;cmd:1;cmd:1;cmd:1;cmd:1;cmd:1;focus:bind.jump.0;cmd:4;notice;key:74;notice;cmd:4;key:70;notice;cmd:4;key:4194305;notice;cmd:4;key:4194336;notice;cmd:3;cmd:3;focus:bind.jump.2;cmd:4;notice;pad:3;notice;cmd:4;lost:0;notice;focus:bind.jump.2;cmd:2;$D11;cmd:1;focus:bind.hud_help.1;cmd:4;key:79;notice;cmd:0;cmd:0;cmd:0;cmd:0;cmd:0;cmd:0;cmd:0;focus:bind.fire2.1;cmd:4;mouse:1;notice;cmd:6;notice;cmd:7" \
  run --menu=settings-controls --settings="$CHECK/controls.cfg" --save-root="$SAVES" --no-intro
grep -c '^bind\.' "$CHECK/controls.cfg"
grep -E '^(mouse_sensitivity|invert_y|pad_look_sensitivity|bind\.(jump|punch|kick|fire|fire2|objective|hud_help))=' "$CHECK/controls.cfg"
cp "$CHECK/controls.cfg" "$CHECK/after-a.cfg"
echo "== B: a restart reads them back; a stick capture; Reset all with its confirmation"
STEPS="events:jump,punch,kick,hud_help,objective,fire;$D11;$D11;focus:bind.look_left.2;cmd:4;axis:0:-0.8;notice;axis:0:0;events:look_left,move_left;cmd:1;cmd:1;cmd:1;cmd:1;focus:pad_sensitivity;cmd:1;focus:reset_controls;cmd:4;focus:no;cmd:2;cmd:4;notice" \
  run --menu=settings-controls --settings="$CHECK/controls.cfg" --save-root="$SAVES" --no-intro
grep -E '^bind\.(jump|punch|kick|fire|objective|move_left|look_left)=' "$CHECK/controls.cfg"
echo "== C: Play (a developer run of level 1) with A's bindings, a 4 rad/s stick and inverted look"
sed -e 's/^invert_y=false/invert_y=true/' -e 's/^pad_look_sensitivity=2.5/pad_look_sensitivity=4.0/' "$CHECK/after-a.cfg" > "$CHECK/play.cfg"
STEPS="play;ms:500;prop:ScreenOpen;ms:10000;prop:ScreenOpen;hold:70;action:jump;action:punch;up:70;hold:74;action:punch;up:74;help;key:72;help;look;axis:2:1.0;ms:500;look;axis:2:0;axis:2:0.1;ms:300;look;axis:2:0;axis:3:-0.575;ms:100;look;axis:3:0;ms:100;look;pad:6;top;prop:Paused" \
  run --level=1 --play --settings="$CHECK/play.cfg" --save-root="$SAVES" --no-intro
echo "== D: the menus by pad, New Game, the pad in use unplugged, the keyboard in use"
STEPS="top;focus:new_game;pad:0;top;focus:slot0;pad:0;top;focus:normal;pad:0;play;ms:11000;prop:ScreenOpen;prop:PauseMenuEnabled;pad:0;prop:PadInUse;lost:0;top;focus:resume;pad:12;focus:restart;pad:1;top;key:87;prop:PadInUse;lost:0;top;pad:6;top;axis:1:0.9;focus:restart;axis:1:0.1;axis:1:0.9;focus:objectives;pad:1;top" \
  run --settings="$CHECK/play.cfg" --save-root="$SAVES_D" --no-intro
ls "$SAVES_D/saves-ae"
userstate 2>&1 | diff - "$CHECK/user-before.txt" && echo user-folder-untouched
rm -f game/controls_check.gd game/controls_check.gd.uid
git status --short game   # nothing from the driver
```
Expected, measured (AE; the `at … ms` times vary):
```
== A: the Controls tab (an interactive headless run: the stored bindings are used and saved)
check: focus bind.move_forward.0 true
check: focus bind.jump.0 true
check: notice Press a key or a mouse button… (Esc cancels)
check: notice 
check: notice F was on “Punch”: the two swapped.
check: notice 
check: notice F5 is kept for the pause and the developer keys.
check: focus bind.jump.2 true
check: notice Press a gamepad button, or push a stick or a trigger… (Esc or Start cancels)
check: notice Y was on “Kick”: the two swapped.
check: notice The gamepad was disconnected: rebinding cancelled.
check: focus bind.jump.2 true
check: focus bind.hud_help.1 true
check: notice O was on “Objective”, which now has no input.
check: focus bind.fire2.1 true
check: notice Left mouse button was on “Fire”, which now has no input.
controls: restored the defaults of fire
check: notice Back to their defaults (they had no key): Fire.
check: done
26
mouse_sensitivity=1.0
invert_y=false
pad_look_sensitivity=2.5
bind.jump="key:70;;padbutton:3"
bind.punch="key:74;;padbutton:2"
bind.kick="mouse:2;;padbutton:0"
bind.fire="mouse:1;;padaxis:5:+1"
bind.fire2="mouse:3;;padaxis:4:+1"
bind.objective=";;padbutton:14"
bind.hud_help="key:72;key:79;"
== B: a restart reads them back; a stick capture; Reset all with its confirmation
check: jump = F - Physical, Joypad Button 3 (Top Action, Sony Triangle, Xbox Y, Nintendo X)
check: punch = J - Physical, Joypad Button 2 (Left Action, Sony Square, Xbox X, Nintendo Y)
check: kick = Right Mouse Button, Joypad Button 0 (Bottom Action, Sony Cross, Xbox A, Nintendo B)
check: hud_help = H - Physical, O - Physical
check: objective = Joypad Button 14 (D-pad Right)
check: fire = Left Mouse Button, Joypad Motion on Axis 5 (Joystick 2 Y-Axis, Right Trigger, Sony R2, Xbox RT) with Value 1.00
check: focus bind.look_left.2 true
check: notice Left stick left was on “Step left”: the two swapped.
check: look_left = Joypad Motion on Axis 0 (Left Stick X-Axis, Joystick 0 X-Axis) with Value -1.00
check: move_left = A - Physical, Left, Joypad Motion on Axis 2 (Right Stick X-Axis, Joystick 1 X-Axis) with Value -1.00
check: focus pad_sensitivity true
check: focus reset_controls true
check: focus no true
check: notice Every control is back to its default.
check: done
bind.move_left="key:65;key:4194319;padaxis:0:-1"
bind.jump="key:32;;padbutton:0"
bind.punch="key:70;;padbutton:2"
bind.kick="mouse:2;;padbutton:3"
bind.fire="mouse:1;;padaxis:5:+1"
bind.objective="key:79;;padbutton:14"
bind.look_left=";;padaxis:2:-1"
== C: Play (a developer run of level 1) with A's bindings, a 4 rad/s stick and inverted look
play: level 1 at save point 0, Normal
check: ScreenOpen=true
check: ScreenOpen=false
check: jump held=true
check: punch held=false
check: punch held=true
check: hud help=false
check: hud help=true
check: look yaw=-0.134 pitch=-0.250 at … ms
check: look yaw=-2.116 pitch=-0.250 at … ms
check: look yaw=-2.173 pitch=-0.250 at … ms
check: look yaw=-2.173 pitch=-0.458 at … ms
check: look yaw=-2.173 pitch=-0.486 at … ms
check: menu open=false top=none
check: Paused=false
check: done
== D: the menus by pad, New Game, the pad in use unplugged, the keyboard in use
check: menu open=true top=MainMenu.cs
check: focus new_game true
check: menu open=true top=SlotScreen.cs
check: focus slot0 true
check: menu open=true top=NewGameScreen.cs
check: focus normal true
play: level 1 at save point 0, Normal
check: ScreenOpen=false
check: PauseMenuEnabled=true
check: PadInUse=true
check: menu open=true top=PauseMenu.cs
check: focus resume true
check: focus restart true
check: menu open=false top=none
check: PadInUse=false
check: menu open=false top=none
check: menu open=true top=PauseMenu.cs
check: focus restart true
check: focus objectives true
check: menu open=false top=none
check: done
migrated
slot-1.json
user-folder-untouched
```
That is: A — J bound to jump, then F swapped with Punch (named), Esc cancels, F5 refused, the pad cell takes Y (swap
with Kick), unplugging cancels a pad capture with the focus kept, O taken from Objective leaves it without a key (red;
not required, so it stays), Fire left without a key gets its default back on leaving the tab; all 26 actions are
stored. B — a restart applies them (Godot's event names), a stick pushed past half way is taken (swap with Step left),
Reset all (after Yes) restores Task 8's defaults. C — F holds `jump` and J `punch`; H toggles the HUD help; level 1
opens with a modal screen (`ScreenOpen=true`: the stick, like the mouse, does nothing then); the stick at full right
for about half a second at 4 rad/s turns about 2 rad (4 × the elapsed time less a frame), 0.1 is inside the dead zone
(the small change after it is the frame before the release arrived), stick up with inversion lowers the pitch; Start
does nothing in a developer run. D — A, B and the D-pad drive every menu; unplugging the pad in use opens the pause
menu; with the keyboard last used it does not; Start opens it; the left stick moves the focus once per push.


- [ ] **Step 13: Look at the screens**

```bash
for lang in en ru; do
  ONI_DATA="$ONI_DATA_AE" godot-mono --resolution 1280x720 --path game -- --menu=settings-controls --language=$lang \
    --settings="$CHECK/play.cfg" --save-root="$SAVES_D" --screenshot="$SHOTS/t9-controls-$lang.png"
  ONI_DATA="$ONI_DATA_AE" godot-mono --resolution 1280x720 --path game -- --menu=help --language=$lang \
    --settings="$CHECK/play.cfg" --save-root="$SAVES_D" --screenshot="$SHOTS/t9-help-$lang.png"
done
ONI_DATA="$ONI_DATA_AE" godot-mono --resolution 1024x768 --path game -- --menu=settings-controls --language=ru \
  --settings="$CHECK/play.cfg" --save-root="$SAVES_D" --screenshot="$SHOTS/t9-controls-ru-1024x768.png"
ONI_DATA="$ONI_DATA_AE" godot-mono --resolution 2560x1080 --path game -- --menu=help --language=ru \
  --settings="$CHECK/play.cfg" --save-root="$SAVES_D" --screenshot="$SHOTS/t9-help-ru-2560x1080.png"
for f in "$SHOTS"/t9-*.png; do sips -g pixelWidth -g pixelHeight "$f" | tail -2 | tr '\n' ' '; echo; done
```
Expected: each PNG has its window's size. Screenshot runs are batch runs, so they show the **default** bindings (the
stored ones are for interactive runs) but the stored look settings (inverted on, 229°/s from `play.cfg`'s 4 rad/s).
Controls tab: "Settings" with Controls lit and underlined; the column headers "Keys / mouse", "Alternative",
"Gamepad" (Клавиши / мышь, Запасная, Геймпад); seven rows Forward … Jump (Вперёд … Прыжок) with W / Up arrow / Left
stick up … Space / — / A, the first cell lit with the orange arrow at its row; the scroll bar at the right (a quarter
of the track); under the grid "Mouse sensitivity 1.00×" and "Gamepad camera speed 229°/s" side by side, "Invert
vertical look On" and the "Reset all to defaults" button; Back; the hint "Enter, a click or A: change · Esc or Start:
cancel · LB, RB: tabs · Saved at once". At 1024 × 768 the Russian labels fit (long ones are drawn a little smaller).
Help: "Controls" / «Управление», two columns of 12 rows with "Keyboard and mouse" / "Gamepad" headers: Look and aim
(Mouse, Right stick), Forward … Fire, Alternate fire … Skip a cutscene (Enter, Keypad Enter, Esc; Back), Pause (Esc;
Start); nothing overlaps at 1280 × 720, and at 2560 × 1080 the panel is centred.

- [ ] **Step 14: With a real gamepad (the user; spec §5 risk)**

No pad was connected while this task was written: Steps 12's simulated events cover the logic, and the following is
for the user with a real pad (record the pad's model and the OS in the ruling "Mouse and pad look", which stays
"pending the pad" until then). With a throw-away settings file and save root
(`ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- --settings="$CHECK/pad.cfg" --save-root="$SAVES_D" --no-intro`):
1. The main menu, New Game, the slot list, the difficulty, Load, Settings (every tab, LB / RB between them), the
   pause menu and its Controls page: D-pad and left stick move the focus (one step per push), A accepts, B goes back.
2. Level 1 played with the pad: left stick moves (gently = walking pace), right stick turns the camera (no drift when
   released), A jump, B crouch, X punch, Y kick, RT fire, LT alternate fire, RB use (a console), LB pick up, D-pad up
   hypo, down reload, left drop, right objective, L3 sprint, R3 walk; the text console turns pages with A and closes
   with B; Back skips the opening when a skip is offered; Start opens the pause menu (also during the opening).
3. Controls tab: a pad cell, A, then a button (e.g. jump → RB) swaps with Use and names it; a stick or trigger pushed
   half way is taken; Esc or Start cancel; a keyboard cell refuses a pad button with the notice; the new button works
   in Play at once and after a restart; Reset all puts everything back.
4. Unplug the pad in Play while using it: the pause menu opens; plug it back: nothing happens until a button; unplug it
   while the keyboard was last used: nothing happens; unplug it during a pad capture: the capture ends with the notice
   and the keyboard keeps the same focus.
5. "Gamepad camera speed" and "Invert vertical look" change the stick's turn after Resume; "Mouse sensitivity"
   changes the mouse's.

- [ ] **Step 15: Commit**

```bash
git add game/src/Controls/InputMapAdapter.cs game/src/Controls/Model/PadLookMath.cs game/src/Menus/ControlsTab.cs \
  game/src/PlayInput.cs game/src/PlayMode.cs game/src/PlayCamera.cs game/src/Main.cs game/src/Settings.cs \
  game/src/Menus/MenuInput.cs game/src/Menus/MenuCanvas.cs game/src/Menus/MenuScreen.cs game/src/Menus/Widgets.cs \
  game/src/Menus/UiSkin.cs game/src/Menus/SettingsScreen.cs game/src/Menus/HelpScreen.cs \
  game/src/Menus/Model/MenuNavigator.cs game/src/Menus/Model/PauseGate.cs game/src/TextConsoleScreen.cs \
  game/src/SplashScreen.cs game/src/IntroVideo.cs game/text/strings.tsv \
  tests/OniNextgen.Formats.Tests/Controls/PadLookMathTests.cs tests/OniNextgen.Formats.Tests/Menus/MenuNavigatorTests.cs \
  tests/OniNextgen.Formats.Tests/Menus/PauseGateTests.cs tests/OniNextgen.Formats.Tests/Controls/ActionCatalogTests.cs
git commit -m "Rebinding and gamepad: Controls tab with capture and swap, input map from the bindings, pad look, pad loss" \
  -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 10: Movies and Training Room

The Movies screen (the data's videos and the openings of the levels reached) and the Training Room (a reached level
without its scripts), and the sandbox keys (sparring, B's weapon rack, F5's respawn, F10's panel) limited to the Training
Room and developer runs (rulings "Movies", "Training Room"; spec Done-when 6).

Measured and ruled while building this task (recorded in the Rulings):
- **When a level opening is over** (`OpeningWatch`, pure, in `MovieCatalog.cs`). Measured at save point 0 on a flat
  floor with every level's scripts (both sets): level 1's opening has **no** `begin_cutscene` — the scripts switch her
  input off at tick 1, the camera follows again at 1055 and her input comes back at 1309; level 2 runs
  `begin_cutscene` with the bars from tick 15 to `end_cutscene` at 4667 (AE) / 4665 (vanilla); level 13, the longest,
  ends at 10117; AE level 14's cutscene ends at 3074 with the camera still moving until 3394; AE level 12 and vanilla
  level 14 never take her control. So "the cutscene state" is: the opening **begins** when the scripts take her control
  (a cutscene, the bars, or input off) and **ends** on the first tick after that with her input back, no cutscene, no
  bars and the camera following her (`cutscene`); also when the level ends (`level`), after 10,800 ticks (`time`), or,
  when nothing has begun within 1,800 ticks (30 s), as a level without an opening (`none`). `SkipRealDataTests` shows
  `swing_cutscene` never calls `end_cutscene`, which is why the bars and the input count, not `InCutscene` alone.
- **A movie session.** `PlayModeKind.Movie`: Normal, a fresh memory store, its scripts, the modal screens dismissed by
  the world (nobody is at the controls), the player's game input ignored (a neutral `PlayerInput` every tick, no mouse or
  stick look, no game keys); Esc, Enter or the pad's Start or Back leave it at once; it never opens the death screen nor
  raises `LevelWon` (the watch ends it). `PlayMode.CutsceneEnded` is raised once for every end, and Main returns to
  Movies (deferred, as the death screen's Quit). No pause menu in a movie (`PauseMenuEnabled` false, so a pad unplugged
  changes nothing); Main's own Esc (the developer picker) is off in every game from the menus (`_menuGame`).
- **A Training session.** `PlayModeKind.Training`: Normal, a fresh memory store, `Scripts = false` (the sandbox of
  milestones 3–4b: nobody spawned, triggers inert), the viewer's static placements hidden too (an empty level), the pause
  menu as in a story game (its Quit returns to the Training list; Restart restarts the level). A help line of ours at the
  bottom of the window names the sandbox keys (`TrainingHint`, in `SparringPanel.cs`), as the Training list does.
- **The sandbox keys** (`PlayMode.SandboxKeys`: Training and Developer): G, X, [ ], P, − =, B and F5 in Play, F10 in
  Main. A story game (also a `--slot` run) ignores them: F5 then reaches Main's viewer-label toggle of the hidden viewer
  characters, as before Play existed. The sparring panel is in our words and PT Sans now (`sparring.*`;
  `SparringPanel.OwnWeapon` became a property).
- **Videos.** `IntroVideo.Play(parent, folder, binkName, done)` plays any data video (`PlayIfAvailable` is the intro);
  each is cached as `user://video/<name>.ogv` (`IntroConversion.CacheName`, `VideoName` for the log lines); the
  "preparing" line is our string `video.preparing` in PT Sans. AE has `outro.bik` but no `intro.bik`; vanilla has both.
  The outro needs the data set's last level (19 in both) reached. A video plays over the Movies list, which stays.
- **Lists.** Movies: the prologue (intro), "<our level title>: the opening" per reached level, the epilogue (outro);
  item ids `entry0`… in list order (`MovieEntry.Id` is `intro`, `level<N>`, `outro`). The main menu's Movies is
  disabled while the list is empty (AE before any game). Training: level 1 always plus every reached level; ids
  `entry0`…. Both focus the entry last chosen when they come back; `--menu=movies` and `--menu=training` show them.
- **Added beyond the skeleton:** `OpeningWatch`/`OpeningState`, `PlayMode.SandboxKeys`, `TrainingHint`,
  `IntroConversion.CacheName`/`VideoName`, the tests `MovieCatalogTests.Opening_*`/`A_cutscene_*`/`A_level_without_*`,
  `MovieRealDataTests.Level_1_and_2_openings_end_when_her_control_returns` and
  `IntroConversionTests.Every_video_has_its_own_cache_file_and_log_name`. `MainMenu.cs` is not modified (Main enables
  Training with `SetItemEnabled` and Movies through `SetAvailable`).

**Files:**
- Create: `game/src/Menus/Model/MovieCatalog.cs`, `game/src/Menus/MoviesScreen.cs`, `game/src/Menus/TrainingScreen.cs`
- Modify: `game/src/IntroVideo.cs`, `game/src/IntroConversion.cs` (any named video, a cache per name), `game/src/PlayMode.cs` (`Kind`, `SandboxKeys`, `CutsceneEnded`, the movie), `game/src/SparringPanel.cs` (our words; `TrainingHint`), `game/src/Main.cs` (Training and Movie sessions, the lists, the return, F10 and Esc gating, `--menu=movies|training`), `game/text/strings.tsv`
- Not modified: `game/src/Menus/MainMenu.cs`
- Test (create): `tests/OniNextgen.Formats.Tests/Menus/MovieCatalogTests.cs`, `tests/OniNextgen.Formats.Tests/RealDataTests/MovieRealDataTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Viewer/IntroConversionTests.cs`

**Interfaces:**
- Consumes: Task 6 `SaveSlots.LevelsReached`, `PlaySession(kind, slotNumber, difficulty)`, `PlayModeKind`, Main's `_session`/`_slotStore`/`_menuGame`/`_memoryCheckpoints`/`ActiveCheckpoints`, `Slots`, `UpdateMainMenu()`, `ShowMainMenu()`, `QuitToMainMenu()`, `SlotText.LevelTitle`; Task 3 `MainMenu` (`MoviesChosen`, `TrainingChosen`, `SetAvailable(..., hasMovies)`, the `training` item disabled), `MenuScreenId.Movies`/`Training` and `OpenMenuFromArgs`; Task 2 `MenuList`, `MenuButton`, `MenuScreen` (`InitialFocus`, `Page`, `Refresh`); Task 9 `PlayInput.Pause`/`Skip`, `PlayMode._UnhandledInput`'s pause branch, `PlayCamera.PadLook` in `PlayMode._Process`; `LevelOrder.Numbers`; `GameData.LevelNumbers`, `GameData.Folder`; `LevelWorld.Cutscene` (`InCutscene`, `LetterboxOn`), `LevelWorld.InputLock.InputEnabled`, `LevelWorld.Camera.Mode`, `LevelWorld.Outcome`; `PlayMode.HandleSparringKey`, `LayOutWeapons`, `RespawnPlayer`.
- Produces:
  - Pure (`OniNextgen.Game.Menus`): `enum MovieKind { Video, LevelOpening }`; `sealed record MovieEntry(string Id, MovieKind Kind, int? Level, string? Video, string TitleKey)`; `static class MovieCatalog` with `const string Intro = "intro.bik", Outro = "outro.bik"` and `static IReadOnlyList<MovieEntry> Build(IEnumerable<int> levelsReached, IReadOnlyCollection<int> levelsInData, Func<string, bool> videoExists)`; `static class TrainingRooms` with `static IReadOnlyList<int> Levels(IEnumerable<int> levelsReached, IReadOnlyCollection<int> levelsInData)`; **added:** `readonly record struct OpeningState(int Tick, bool InCutscene, bool Letterbox, bool InputEnabled, bool CameraFollows, bool Playing)`; `sealed class OpeningWatch` with `const int MaxTicks = 10800, BeginWithin = 1800`, `bool Begun`, `string? EndedBy`, `bool Ended`, `bool Update(OpeningState state)`.
  - Game: `static void IntroVideo.Play(Node parent, string gameDataFolder, string binkName, Action done)`; `static string IntroConversion.CacheName(string binkName)`, `static string IntroConversion.VideoName(string binkPath)`; `PlayModeKind PlayMode.Kind { get; set; }` (default `Developer`), `bool PlayMode.SandboxKeys`, `event Action? PlayMode.CutsceneEnded`; `sealed partial class MoviesScreen : MenuScreen` with `MoviesScreen(IReadOnlyList<MovieEntry> movies, string? focus = null)`, `event Action<MovieEntry>? Chosen`, `static string Title(MovieEntry movie)` (item ids `entry0`…, `back`); `sealed partial class TrainingScreen : MenuScreen` with `TrainingScreen(IReadOnlyList<int> levels, int? focus = null)`, `event Action<int>? Chosen` (item ids `entry0`…, `back`); `partial class TrainingHint : Label`; `static string SparringPanel.OwnWeapon` (a property now). Main: `Movies()`, `MoviesPage()`, `TrainingPage()`, `PlayMovie(MovieEntry)`, `StartTraining(int)`, `BeginMenuSession(PlayModeKind)`.
  - Log lines: `play: level N at save point 0, Normal, Movie` / `…, Training`; `movies: <id>`; `movie: level N: its opening ended at tick T (<reason>)` or `movie: level N: left by the player`.
  - Strings: `movies.*`, `video.preparing`, `training.*`, `sparring.*`.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Menus/MovieCatalogTests.cs`:
```csharp
using OniNextgen.Game.Menus;

namespace OniNextgen.Formats.Tests.Menus;

/// <summary>
/// What Movies and the Training Room list (the rulings "Movies" and "Training Room"), and when a level opening shown as
/// a movie is over (<see cref="OpeningWatch"/>).
/// </summary>
public class MovieCatalogTests
{
    private static readonly int[] Ae = { 1, 2, 3, 4, 6, 8, 9, 10, 11, 12, 13, 14, 18, 19 };

    private static Func<string, bool> Videos(params string[] present) => name => present.Contains(name);

    private static OpeningState Playing(int tick, bool input = true, bool cutscene = false, bool letterbox = false, bool follow = true) =>
        new(tick, cutscene, letterbox, input, follow, Playing: true);

    [Fact]
    public void Intro_comes_first_when_the_file_exists()
    {
        var movies = MovieCatalog.Build(new[] { 1 }, Ae, Videos(MovieCatalog.Intro));
        Assert.Equal(new[] { "intro", "level1" }, movies.Select(m => m.Id));
        Assert.Equal(new MovieEntry("intro", MovieKind.Video, null, "intro.bik", "movies.intro"), movies[0]);
        Assert.Equal(new MovieEntry("level1", MovieKind.LevelOpening, 1, null, "movies.opening"), movies[1]);
        // AE has no intro.bik: the list starts with the openings.
        Assert.Equal(new[] { "level1" }, MovieCatalog.Build(new[] { 1 }, Ae, Videos()).Select(m => m.Id));
    }

    [Fact]
    public void Only_reached_levels_present_in_the_data_are_listed_in_level_order()
    {
        // Reached in some slot in any order (and a level the data set lacks, e.g. a copied slot): the game's order, the missing one left out.
        var movies = MovieCatalog.Build(new[] { 8, 1, 3, 2, 3 }, new[] { 1, 2, 8, 9 }, Videos(MovieCatalog.Intro));
        Assert.Equal(new[] { "intro", "level1", "level2", "level8" }, movies.Select(m => m.Id));
        Assert.Equal(new int?[] { null, 1, 2, 8 }, movies.Select(m => m.Level));
        Assert.All(movies.Skip(1), m => Assert.Equal(MovieKind.LevelOpening, m.Kind));
    }

    [Fact]
    public void Outro_needs_the_last_level_of_the_set_reached_and_its_file()
    {
        var all = Ae.Reverse();
        var movies = MovieCatalog.Build(all, Ae, Videos(MovieCatalog.Intro, MovieCatalog.Outro));
        Assert.Equal(16, movies.Count);
        Assert.Equal(new MovieEntry("outro", MovieKind.Video, null, "outro.bik", "movies.outro"), movies[^1]);
        Assert.Equal("level19", movies[^2].Id);
        // Level 18 reached but not 19: no outro yet; 19 reached without the file: none either.
        Assert.DoesNotContain(MovieCatalog.Build(Ae.Where(n => n != 19), Ae, Videos(MovieCatalog.Outro)), m => m.Id == "outro");
        Assert.DoesNotContain(MovieCatalog.Build(Ae, Ae, Videos()), m => m.Id == "outro");
        // A data set whose last level is 14 (a cut-down set): reaching 14 is the end of it.
        Assert.Equal("outro", MovieCatalog.Build(new[] { 1, 14 }, new[] { 1, 2, 14 }, Videos(MovieCatalog.Outro))[^1].Id);
    }

    [Fact]
    public void Nothing_reached_lists_only_the_videos()
    {
        Assert.Equal(new[] { "intro" }, MovieCatalog.Build(Array.Empty<int>(), Ae, Videos(MovieCatalog.Intro, MovieCatalog.Outro)).Select(m => m.Id));
        Assert.Empty(MovieCatalog.Build(Array.Empty<int>(), Ae, Videos()));   // AE without a game: the menu's Movies is disabled
    }

    [Fact]
    public void Training_lists_level_1_even_without_saves()
    {
        Assert.Equal(new[] { 1 }, TrainingRooms.Levels(Array.Empty<int>(), Ae));
        Assert.Equal(new[] { 1 }, TrainingRooms.Levels(new[] { 1 }, Ae));
    }

    [Fact]
    public void Training_lists_reached_levels_in_level_order()
    {
        Assert.Equal(new[] { 1, 2, 4, 19 }, TrainingRooms.Levels(new[] { 19, 4, 2, 4 }, Ae));
        Assert.Equal(new[] { 1, 2 }, TrainingRooms.Levels(new[] { 2, 12 }, new[] { 1, 2, 3 }));   // 12 is not in this data
    }

    [Fact]
    public void Opening_ends_when_her_control_returns_after_having_begun()
    {
        // Level 1 (measured): input off from tick 1, the camera back in follow mode at 1055, input back at 1309.
        var watch = new OpeningWatch();
        Assert.False(watch.Update(Playing(0)));
        Assert.False(watch.Begun);
        Assert.False(watch.Update(Playing(1, input: false, follow: false)));
        Assert.True(watch.Begun);
        Assert.False(watch.Update(Playing(1055, input: false)));
        Assert.True(watch.Update(Playing(1309)));
        Assert.Equal("cutscene", watch.EndedBy);
        Assert.False(watch.Update(Playing(1310)));   // once
        Assert.True(watch.Ended);
    }

    [Fact]
    public void A_cutscene_ends_only_with_its_bars_gone_and_the_camera_following()
    {
        // Level 2: begin_cutscene with the bars at tick 15, end_cutscene at 4667.
        var watch = new OpeningWatch();
        Assert.False(watch.Update(Playing(15, input: false, cutscene: true, letterbox: true)));
        Assert.False(watch.Update(Playing(4376, input: false, cutscene: true, letterbox: true)));   // the camera follows, still in the cutscene
        Assert.False(watch.Update(Playing(4400, input: true, cutscene: true, letterbox: false)));   // input back but end_cutscene not yet
        Assert.False(watch.Update(Playing(4500, input: true, letterbox: true)));                    // the bars still in
        // AE level 14: the cutscene ends at 3074 with the camera still moving; the opening ends when it follows her (3394).
        Assert.False(watch.Update(Playing(4600, follow: false)));
        Assert.True(watch.Update(Playing(4667)));
        Assert.Equal("cutscene", watch.EndedBy);
    }

    [Fact]
    public void Opening_ends_with_the_level_or_after_three_minutes()
    {
        var lost = new OpeningWatch();
        lost.Update(Playing(10, input: false));
        Assert.True(lost.Update(new OpeningState(500, false, false, false, false, Playing: false)));
        Assert.Equal("level", lost.EndedBy);

        var endless = new OpeningWatch();
        endless.Update(Playing(10, input: false, cutscene: true));
        Assert.False(endless.Update(Playing(OpeningWatch.MaxTicks - 1, input: false, cutscene: true)));
        Assert.True(endless.Update(Playing(OpeningWatch.MaxTicks, input: false, cutscene: true)));
        Assert.Equal("time", endless.EndedBy);
        Assert.Equal(3 * 60 * 60, OpeningWatch.MaxTicks);
    }

    [Fact]
    public void A_level_without_an_opening_ends_after_half_a_minute()
    {
        // AE level 12 and vanilla level 14 never take her control at save point 0; AE level 14's opening begins at tick 1091.
        var none = new OpeningWatch();
        Assert.False(none.Update(Playing(OpeningWatch.BeginWithin - 1)));
        Assert.True(none.Update(Playing(OpeningWatch.BeginWithin)));
        Assert.Equal("none", none.EndedBy);
        Assert.False(none.Begun);

        var late = new OpeningWatch();
        Assert.False(late.Update(Playing(1091, input: false, cutscene: true, letterbox: true)));
        Assert.False(late.Update(Playing(OpeningWatch.BeginWithin + 10, input: false, cutscene: true, letterbox: true)));
        Assert.Equal(1800, OpeningWatch.BeginWithin);
    }
}
```

Create `tests/OniNextgen.Formats.Tests/RealDataTests/MovieRealDataTests.cs`:
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Game.Menus;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// Movies replays a level's opening until <see cref="OpeningWatch"/> says it is over (the ruling "Movies"): measured on
/// levels 1 and 2 of both data sets, played on a flat floor with the scripts from save point 0 as Play's movie session
/// does (Normal, modal screens dismissed).
/// </summary>
public class MovieRealDataTests(ITestOutputHelper output)
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_and_2_openings_end_when_her_control_returns()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            foreach (var (number, endsAt) in new[] { (1, 1309), (2, set == "ae" ? 4667 : 4665) })
            {
                using var level = LevelDataLoader.Load(data, number, armory);
                var floor = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
                var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { SavePoint = 0, AutoDismissModals = true });
                world.Start();
                var watch = new OpeningWatch();
                while (!watch.Update(new OpeningState(world.Tick, world.Cutscene.InCutscene, world.Cutscene.LetterboxOn,
                           world.InputLock.InputEnabled, world.Camera.Mode == CameraMode.Follow, world.Outcome == LevelOutcome.Playing)))
                    world.Step();
                output.WriteLine($"{set} level {number}: the opening ended at tick {world.Tick} ({watch.EndedBy})");
                Assert.Equal("cutscene", watch.EndedBy);
                Assert.Equal(endsAt, world.Tick);
                Assert.Equal(0, world.Log.Errors);
            }
        }
    }
}
```

In `tests/OniNextgen.Formats.Tests/Viewer/IntroConversionTests.cs`, replace the class summary
```csharp
/// <summary>The intro video's conversion (R-VIDEO): its arguments, its temporary file, failures and the timeout.</summary>
```
with
```csharp
/// <summary>The videos' conversion (R-VIDEO; milestone 6: the intro and the outro): its arguments, its files, failures and the timeout.</summary>
```
and insert before the line `    /// <summary>A stand-in for ffmpeg: a shell script that runs <paramref name="body"/> with ffmpeg's arguments.</summary>`:
```csharp
    [Fact]
    public void Every_video_has_its_own_cache_file_and_log_name()
    {
        Assert.Equal("intro.ogv", IntroConversion.CacheName("intro.bik"));
        Assert.Equal("outro.ogv", IntroConversion.CacheName("outro.bik"));
        Assert.Equal("outro.ogv", IntroConversion.CacheName("OUTRO.BIK"));
        Assert.Equal("intro", IntroConversion.VideoName("/data/GameDataFolder/intro.bik"));
        Assert.Equal("outro", IntroConversion.VideoName("outro.bik"));
    }

```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~MovieCatalogTests|FullyQualifiedName~MovieRealDataTests|FullyQualifiedName~IntroConversionTests"`
Expected: FAIL: the build stops with `error CS0246: The type or namespace name 'OpeningState' could not be found`
(the first missing type; `MovieCatalog`, `TrainingRooms`, `OpeningWatch` and `IntroConversion.CacheName` follow once
it exists).

- [ ] **Step 3: The catalogue, the opening watch and the video names**

Create `game/src/Menus/Model/MovieCatalog.cs` (the test project links `game/src/Menus/Model/**` since Task 2):
```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using OniNextgen.Simulation;

namespace OniNextgen.Game.Menus;

/// <summary>What a Movies entry plays: one of the data's videos, or a level's opening on the game engine.</summary>
public enum MovieKind { Video, LevelOpening }

/// <summary>
/// One entry of the Movies list: its item id (<c>intro</c>, <c>outro</c>, <c>level8</c>), what it plays (the video's file
/// name in the data folder, or the level) and the string key of its title (ours: <c>movies.intro</c>, <c>movies.outro</c>,
/// <c>movies.opening</c> with the level's own title of ours).
/// </summary>
public sealed record MovieEntry(string Id, MovieKind Kind, int? Level, string? Video, string TitleKey);

/// <summary>
/// The Movies list (milestone 6, spec Done-when 6; the ruling "Movies"): the intro video when the data has it (vanilla's
/// <c>intro.bik</c>), the opening of every level reached in any slot that the data set has, in the game's order
/// (<see cref="LevelOrder"/>), then the outro video once the data set's last level has been reached and the file exists.
/// Mid-level cutscenes are not listed (they depend on the state the scripts built on the way). Pure C# (no Godot types).
/// </summary>
public static class MovieCatalog
{
    public const string Intro = "intro.bik", Outro = "outro.bik";

    public static IReadOnlyList<MovieEntry> Build(IEnumerable<int> levelsReached, IReadOnlyCollection<int> levelsInData, Func<string, bool> videoExists)
    {
        var reached = levelsReached.ToHashSet();
        var movies = new List<MovieEntry>();
        if (videoExists(Intro)) movies.Add(new MovieEntry("intro", MovieKind.Video, null, Intro, "movies.intro"));
        foreach (int level in LevelOrder.Numbers.Where(n => reached.Contains(n) && levelsInData.Contains(n)))
            movies.Add(new MovieEntry("level" + level, MovieKind.LevelOpening, level, null, "movies.opening"));
        // The end of the game: the last level of the data set (in the game's order) reached.
        if (LevelOrder.Numbers.Where(levelsInData.Contains).Select(n => (int?)n).LastOrDefault() is { } last && reached.Contains(last)
            && videoExists(Outro))
            movies.Add(new MovieEntry("outro", MovieKind.Video, null, Outro, "movies.outro"));
        return movies;
    }
}

/// <summary>
/// The Training Room's levels (the ruling "Training Room"): level 1 always, and every level reached in any slot that the
/// data set has, in the game's order. Pure C# (no Godot types).
/// </summary>
public static class TrainingRooms
{
    public static IReadOnlyList<int> Levels(IEnumerable<int> levelsReached, IReadOnlyCollection<int> levelsInData)
    {
        var reached = levelsReached.ToHashSet();
        reached.Add(LevelOrder.Numbers[0]);
        return LevelOrder.Numbers.Where(n => reached.Contains(n) && levelsInData.Contains(n)).ToList();
    }
}

/// <summary>
/// What a level opening shows after a world tick (<see cref="OpeningWatch"/>): the cutscene state (<c>begin_cutscene</c>
/// … <c>end_cutscene</c>), the letterbox bars told in, the player's input on, the camera following her, the level still
/// being played.
/// </summary>
public readonly record struct OpeningState(int Tick, bool InCutscene, bool Letterbox, bool InputEnabled, bool CameraFollows, bool Playing);

/// <summary>
/// When a level opening played as a movie is over (the ruling "Movies"): the opening begins with the scripts taking her
/// control (input off, a cutscene or the bars; level 1's has no <c>begin_cutscene</c>, only input off and the camera
/// moving) and ends on the first tick after that with her input back, no cutscene, no bars and the camera following her
/// (<c>cutscene</c>); or when the level ends (<c>level</c>), after <see cref="MaxTicks"/> (<c>time</c>), or, when nothing has
/// begun within <see cref="BeginWithin"/> ticks, as a level without an opening (<c>none</c>). Measured at save point 0:
/// level 1 ends at tick 1309, level 2 at 4667 (AE) / 4665 (vanilla), level 13, the longest, at 10117; AE level 12 and
/// vanilla level 14 never take her control (AE level 14 does at tick 1091). Pure C# (no Godot types).
/// </summary>
public sealed class OpeningWatch
{
    /// <summary>Three minutes of game time at 60 ticks a second.</summary>
    public const int MaxTicks = 10800;

    /// <summary>Half a minute: an opening that has not begun by then is none.</summary>
    public const int BeginWithin = 1800;

    /// <summary>The scripts have taken her control since the start.</summary>
    public bool Begun { get; private set; }

    /// <summary>Why the opening is over (<c>cutscene</c>, <c>level</c>, <c>time</c>, <c>none</c>), or null while it runs.</summary>
    public string? EndedBy { get; private set; }

    public bool Ended => EndedBy is not null;

    /// <summary>The state after a tick; true on the one tick the opening ends.</summary>
    public bool Update(OpeningState state)
    {
        if (Ended) return false;
        bool running = state.InCutscene || state.Letterbox || !state.InputEnabled;
        Begun |= running;
        EndedBy = !state.Playing ? "level"
            : Begun && !running && state.CameraFollows ? "cutscene"
            : state.Tick >= MaxTicks ? "time"
            : !Begun && state.Tick >= BeginWithin ? "none"
            : null;
        return Ended;
    }
}
```

In `game/src/IntroConversion.cs`, replace the first summary line
```csharp
/// The intro video's ffmpeg conversion, without Godot (R-VIDEO, spec §7.23; <c>IntroVideo</c> plays the result):
```
with
```csharp
/// The videos' ffmpeg conversion, without Godot (R-VIDEO, spec §7.23; <c>IntroVideo</c> plays the result; milestone 6:
/// the intro and the outro, each into its own cached file, <see cref="CacheName"/>):
```
insert before the line `    /// <summary>The ffmpeg arguments of the conversion (input, output).</summary>`:
```csharp
    /// <summary>The cached file of a data video (<c>intro.bik</c> → <c>intro.ogv</c>, <c>outro.bik</c> → <c>outro.ogv</c>).</summary>
    public static string CacheName(string binkName) => VideoName(binkName) + ".ogv";

    /// <summary>The video's name in the log lines (<c>intro</c>, <c>outro</c>): its file name without the extension, in lower case.</summary>
    public static string VideoName(string binkPath) => Path.GetFileNameWithoutExtension(binkPath).ToLowerInvariant();

```
and in the three log lines of `Run` replace the prefix `intro: not played` with `{VideoName(input)}: not played`, so
they read:
```csharp
                log($"{VideoName(input)}: not played (ffmpeg took longer than {(timeout ?? Timeout).TotalSeconds:0} s)");
```
```csharp
                lock (errors) log($"{VideoName(input)}: not played (ffmpeg exit {process.ExitCode}{(errors.Count > 0 ? ": " + errors[^1] : "")})");
```
```csharp
            log($"{VideoName(input)}: not played ({ex.Message})");
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter "FullyQualifiedName~MovieCatalogTests|FullyQualifiedName~MovieRealDataTests|FullyQualifiedName~IntroConversionTests"` (with the data variables set)
Expected: PASS, 16 tests (10 + 1 + 5); the real-data test takes about 4 s.

- [ ] **Step 5: Any of the data's videos**

Replace `game/src/IntroVideo.cs` with:
```csharp
using System;
using System.IO;
using System.Threading.Tasks;
using Godot;
using OniNextgen.Game.Localization;
using OniNextgen.Game.Menus;

namespace OniNextgen.Game;

/// <summary>
/// The intro video (R-VIDEO, spec §7.23; cutscenes.md §10): the vanilla data's <c>intro.bik</c> (Bink 1, which Godot
/// cannot play) is converted once with ffmpeg to Ogg Theora in the user folder (<c>user://video/intro.ogv</c>; never
/// next to the data or in the repository) and played full screen at start-up; any key or click skips it. Without the
/// file (AE has none), without ffmpeg or when the conversion fails or times out it is skipped (a log line;
/// <see cref="IntroConversion"/>). Milestone 6: Movies plays any of the data's videos the same way (<see cref="Play"/>:
/// the intro, the outro), each cached under its own name (<c>user://video/outro.ogv</c>).
/// </summary>
public static partial class IntroVideo
{
    public const string BinkName = "intro.bik";
    public const string CachePath = "user://video/intro.ogv";

    /// <summary>The intro at start-up (<see cref="Play"/> with <see cref="BinkName"/>).</summary>
    public static void PlayIfAvailable(Node parent, string gameDataFolder, Action done) => Play(parent, gameDataFolder, BinkName, done);

    /// <summary>
    /// Plays the data's video <paramref name="binkName"/> over everything (converting it first if needed, with a
    /// "preparing" line; a key skips that too and the conversion finishes in the background for the next time), then runs
    /// <paramref name="done"/>; runs it at once when there is nothing to play.
    /// </summary>
    public static void Play(Node parent, string gameDataFolder, string binkName, Action done)
    {
        string bink = Path.Combine(gameDataFolder, binkName);
        string name = IntroConversion.VideoName(binkName);
        if (!File.Exists(bink))
        {
            done();
            return;
        }
        var layer = new CanvasLayer { Layer = 100, Name = "IntroVideo" };
        parent.AddChild(layer);
        layer.AddChild(new ColorRect { Color = Colors.Black, AnchorRight = 1, AnchorBottom = 1 });
        var label = new Label
        {
            Text = Strings.Get("video.preparing"), AnchorLeft = 0.5f, AnchorTop = 0.5f, HorizontalAlignment = HorizontalAlignment.Center,
        };
        label.AddThemeFontOverride("font", UiSkin.Regular);
        layer.AddChild(label);
        string output = ProjectSettings.GlobalizePath("user://video/" + IntroConversion.CacheName(binkName));
        bool finished = false;
        void Finish()
        {
            if (finished) return;
            finished = true;
            layer.QueueFree();
            done();
        }
        layer.AddChild(new Skipper { AnchorRight = 1, AnchorBottom = 1, Skipped = Finish });
        Task.Run(() => File.Exists(output) || Convert(bink, output)).ContinueWith(task =>
        {
            bool ready = task.Status == TaskStatus.RanToCompletion && task.Result;
            Callable.From(() =>
            {
                if (finished) return;
                if (!ready)
                {
                    Finish();
                    return;
                }
                label.QueueFree();
                var player = new VideoStreamPlayer
                {
                    Stream = new VideoStreamTheora { File = output }, Expand = true, MouseFilter = Control.MouseFilterEnum.Ignore,
                };
                // The video keeps its 4:3 picture (512 × 384) in any window.
                var box = new AspectRatioContainer
                {
                    Ratio = 4f / 3, StretchMode = AspectRatioContainer.StretchModeEnum.Fit, MouseFilter = Control.MouseFilterEnum.Ignore,
                };
                box.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
                box.AddChild(player);
                layer.AddChild(box);
                layer.MoveChild(box, 1);
                player.Finished += Finish;
                player.Play();
                GD.Print($"{name}: playing {output}");
            }).CallDeferred();
        });
    }

    /// <summary>Converts the Bink file with ffmpeg into <paramref name="output"/>; false when it cannot.</summary>
    private static bool Convert(string bink, string output)
    {
        if (!IntroConversion.Run(bink, output, message => GD.Print(message))) return false;
        GD.Print($"{IntroConversion.VideoName(bink)}: converted {bink} to {output}");
        return true;
    }

    /// <summary>Any key, click or pad button skips.</summary>
    private sealed partial class Skipper : Control
    {
        public Action? Skipped { get; set; }

        public override void _Input(InputEvent e)
        {
            if (e is not (InputEventKey { Pressed: true, Echo: false } or InputEventMouseButton { Pressed: true } or InputEventJoypadButton { Pressed: true })) return;
            GetViewport().SetInputAsHandled();
            var skipped = Skipped;
            Skipped = null;
            skipped?.Invoke();
        }
    }
}
```

- [ ] **Step 6: Play: what it is for, the sandbox keys, the movie**

In `game/src/PlayMode.cs`:

Add after `using OniNextgen.Formats.Domain;`:
```csharp
using OniNextgen.Game.Menus;
using OniNextgen.Game.Saves;
```

At the end of the class summary, after the line
`/// Main turns into checkpoint files and level transitions (<see cref="CheckpointSaved"/>, <see cref="LevelWon"/>).`, add:
```csharp
/// Milestone 6 Task 10: what Play is for (<see cref="Kind"/>): the sandbox keys (the sparring keys, B, F5) work only in
/// the Training Room and developer runs; a level opening shown by Movies ignores the player's game input, ends when its
/// opening is over (<see cref="OpeningWatch"/>) or on Esc, Enter or the pad's Start or Back, and raises
/// <see cref="CutsceneEnded"/>.
```

Insert before `    /// <summary>The death screen offers "Quit to main menu" (<see cref="DeathQuitChosen"/>): Play started from the menus.</summary>`:
```csharp
    /// <summary>
    /// What Play is for (milestone 6; set before <see cref="Start"/>): a story game, the Training Room, a movie (a level's
    /// opening) or a developer run (the default: <c>--level</c>, <c>--dev</c> and every check).
    /// </summary>
    public PlayModeKind Kind { get; set; } = PlayModeKind.Developer;

    /// <summary>The sandbox keys (the sparring keys, B's weapon rack, F5's respawn, F10's panel) work: the Training Room and developer runs.</summary>
    public bool SandboxKeys => Kind is PlayModeKind.Training or PlayModeKind.Developer;

    /// <summary>
    /// A movie (<see cref="PlayModeKind.Movie"/>) is over, once: its opening ended (<see cref="OpeningWatch"/>: the
    /// cutscene, the level's end, the time limit, or no opening at all) or the player left it (Esc, Enter, the pad's Start
    /// or Back). Main returns to Movies.
    /// </summary>
    public event Action? CutsceneEnded;

    private OpeningWatch? _opening;
    private bool _movieEnded;

```

In `Start`, after the lines
```csharp
        _skipRequested = _wonRaised = false;
        _lastContinue = null;
```
add:
```csharp
        _opening = Kind == PlayModeKind.Movie ? new OpeningWatch() : null;
        _movieEnded = false;
```

In `Stop`, after `        _lastContinue = null;` add:
```csharp
        _opening = null;
```

In `_PhysicsProcess`, replace
```csharp
        else if (_console.Visible) brain.Input = new PlayerInput(0, 0, _camera.Yaw, Aim: aimRay);   // typing moves nobody
```
with
```csharp
        else if (_console.Visible || Kind == PlayModeKind.Movie) brain.Input = new PlayerInput(0, 0, _camera.Yaw, Aim: aimRay);   // typing (or a movie) moves nobody
```

In `AfterTicks`, insert before `        if (world.Outcome == LevelOutcome.Lost && !_deathShown)`:
```csharp
        if (_opening is { } opening && opening.Update(new OpeningState(world.Tick, world.Cutscene.InCutscene, world.Cutscene.LetterboxOn,
                world.InputLock.InputEnabled, world.Camera.Mode == CameraMode.Follow, world.Outcome == LevelOutcome.Playing)))
            EndMovie($"its opening ended at tick {world.Tick} ({opening.EndedBy})");
        if (Kind == PlayModeKind.Movie) return;   // a movie neither dies nor wins: it ends (above)
```
and insert before `    private void ChooseQuit()`:
```csharp
    /// <summary>The movie is over (<see cref="CutsceneEnded"/>, once).</summary>
    private void EndMovie(string why)
    {
        if (_movieEnded) return;
        _movieEnded = true;
        GD.Print($"movie: level {_levelWorld?.Data.Number}: {why}");
        CutsceneEnded?.Invoke();
    }

```

In `_Process`, replace
```csharp
        if (!Paused && _script is null && _camera.Current && !ScreenOpen)
```
with
```csharp
        if (!Paused && _script is null && _camera.Current && !ScreenOpen && Kind != PlayModeKind.Movie)
```

In the summary of `_UnhandledInput`, replace the line
```csharp
    /// backquote the script console; Esc or Enter skip when a skip is offered (else Esc is left to Main).
```
with
```csharp
    /// backquote the script console; Esc or Enter skip when a skip is offered (else Esc is left to Main). Milestone 6
    /// Task 10: F5, B and the sparring keys only where <see cref="SandboxKeys"/>; a movie takes only Esc, Enter, Start and Back.
```
after its first line `        if (_player is null || Paused || _script is not null || !_camera.Current || ScreenOpen) return;` add:
```csharp
        if (Kind == PlayModeKind.Movie)
        {
            // A level opening as a movie (milestone 6): no game input; Esc, Enter or the pad's Start or Back leave it.
            if (!e.IsActionPressed(PlayInput.Pause) && !e.IsActionPressed(PlayInput.Skip)) return;
            EndMovie("left by the player");
            GetViewport().SetInputAsHandled();
            return;
        }
```
replace
```csharp
        else if (e.IsActionPressed(PlayInput.Respawn)) RespawnPlayer();
        else if (e.IsActionPressed(PlayInput.WeaponRack)) LayOutWeapons();
```
with
```csharp
        else if (e.IsActionPressed(PlayInput.Respawn) && SandboxKeys) RespawnPlayer();
        else if (e.IsActionPressed(PlayInput.WeaponRack) && SandboxKeys) LayOutWeapons();
```
and replace
```csharp
        else if (!HandleSparringKey(e)) return;
```
with
```csharp
        else if (!SandboxKeys || !HandleSparringKey(e)) return;   // the sandbox keys: the Training Room and developer runs only
```

- [ ] **Step 7: Our words, and the sparring panel in them**

Append to `game/text/strings.tsv` (a blank line, then):
```
# Movies, the Training Room and the sparring panel (milestone 6 Task 10). Our own titles, never the data's.
movies.title	Movies	Видеоролики
movies.intro	Prologue	Пролог
movies.outro	Epilogue	Эпилог
movies.opening	{0}: the opening	{0}: вступление
movies.video	Video	Видеоролик
movies.scene	Level {0} · on the game engine	Уровень {0} · на движке игры
movies.hint	Esc, Enter or the gamepad's Start or Back returns to this list	Esc, Enter, Start или Back на геймпаде — назад к списку
movies.none	Start a story game: the openings of the levels you reach appear here	Начните игру: здесь появятся вступления пройденных уровней
video.preparing	Preparing the video…	Подготовка видеоролика…
training.title	Training room	Тренировочный зал
training.note	Level 1 and every level reached in a slot · no scripts, no enemies	Уровень 1 и все уровни, пройденные в ячейках · без сценариев и врагов
training.detail	Level {0}	Уровень {0}
training.help_1	G: a sparring partner · X: clear them · [ ]: their class · P: passive · − =: aggression	G: спарринг-партнёр · X: убрать · [ ]: класс · P: пассивный · − =: агрессия
training.help_2	B: weapon rack · F5: back to the start · F10: sparring panel · Esc: pause	B: стойка с оружием · F5: в начало · F10: панель спарринга · Esc: пауза
sparring.title	Sparring partners	Спарринг-партнёры
sparring.weapon	Weapon	Оружие
sparring.own_weapon	its own weapon	своё оружие
sparring.passive	Passive (stands and blocks, never attacks)	Пассивный (стоит и блокирует, не атакует)
sparring.aggression	Aggression	Агрессия
sparring.spawn	Spawn (G)	Вызвать (G)
sparring.clear	Clear (X)	Убрать (X)
sparring.close	F10 closes	F10 — закрыть
```

Replace `game/src/SparringPanel.cs` with (our words and font in the panel; the Training Room's help line):
```csharp
using System;
using System.Linq;
using Godot;
using OniNextgen.Game.Localization;
using OniNextgen.Game.Menus;

namespace OniNextgen.Game;

/// <summary>
/// The sparring settings panel (spec §3.2, F10 in Play): the partner class, its weapon (milestone 4b: the class's own
/// starting weapon in the level, none, or one of the real weapons), passive mode, aggression, spawn and clear. It edits
/// <see cref="PlayMode.Roster"/> and follows it when the keys change it. Milestone 6 Task 10: only in the Training Room
/// and developer runs (<see cref="PlayMode.SandboxKeys"/>; Main's F10), in our own words and font
/// (<c>sparring.*</c>); <see cref="TrainingHint"/> names the sandbox keys in the Training Room.
/// </summary>
public partial class SparringPanel : PanelContainer
{
    /// <summary>The weapon choice that gives a partner its class's own starting weapon (<see cref="SparringSettings.Weapon"/> null): our words for it.</summary>
    public static string OwnWeapon => Strings.Get("sparring.own_weapon");

    private readonly OptionButton _classes = new() { CustomMinimumSize = new Vector2(260, 0) };
    private readonly OptionButton _weapons = new() { CustomMinimumSize = new Vector2(260, 0) };
    private readonly CheckBox _passive = new();
    private readonly HSlider _aggression = new() { MinValue = 0, MaxValue = 1, Step = 0.05, CustomMinimumSize = new Vector2(200, 0) };
    private readonly Label _aggressionValue = new();
    private readonly Label _title = new(), _weaponLabel = new(), _aggressionLabel = new(), _close = new();
    private readonly Button _spawn = new(), _clear = new();
    private PlayMode? _play;
    private bool _syncing;

    public override void _Ready()
    {
        Visible = false;
        // Pinned to the top-right corner, 12 px in, growing leftward and downward with its content.
        AnchorLeft = AnchorRight = 1;
        AnchorTop = AnchorBottom = 0;
        OffsetRight = -12;
        OffsetTop = 12;
        GrowHorizontal = GrowDirection.Begin;
        // PT Sans (Latin and Cyrillic) for every label, button and list in the panel.
        Theme = new Theme { DefaultFont = UiSkin.Regular };
        var box = new VBoxContainer();
        AddChild(box);
        box.AddChild(_title);
        box.AddChild(_classes);
        var weaponRow = new HBoxContainer();
        weaponRow.AddChild(_weaponLabel);
        weaponRow.AddChild(_weapons);
        box.AddChild(weaponRow);
        box.AddChild(_passive);
        var row = new HBoxContainer();
        row.AddChild(_aggressionLabel);
        row.AddChild(_aggression);
        row.AddChild(_aggressionValue);
        box.AddChild(row);
        var buttons = new HBoxContainer();
        buttons.AddChild(_spawn);
        buttons.AddChild(_clear);
        box.AddChild(buttons);
        box.AddChild(_close);
        Relabel();
        Strings.Changed += Relabel;

        // Mouse only: a focused control would also react to Play's Space (jump) and arrow keys (movement).
        foreach (var control in new Control[] { _classes, _weapons, _passive, _aggression, _spawn, _clear })
            control.FocusMode = Control.FocusModeEnum.None;

        _classes.ItemSelected += index =>
        {
            if (_syncing || _play is null) return;
            _play.Roster.Select(_classes.GetItemText((int)index));
            _play.UpdatePartners();
        };
        _weapons.ItemSelected += index =>
        {
            if (_syncing || _play is null) return;
            _play.Roster.SetWeapon(index == 0 ? null : _weapons.GetItemText((int)index));
            _play.UpdatePartners();
        };
        _passive.Toggled += on =>
        {
            if (_syncing || _play is null) return;
            _play.Roster.SetPassive(on);
            _play.UpdatePartners();
        };
        _aggression.ValueChanged += value =>
        {
            if (_syncing || _play is null) return;
            _play.Roster.SetAggression((float)value);
            _play.UpdatePartners();
        };
        _spawn.Pressed += () => _play?.SpawnPartner();
        _clear.Pressed += () => _play?.ClearPartners();
    }

    public override void _ExitTree() => Strings.Changed -= Relabel;

    /// <summary>Our words in the current language (and the weapon list's first entry with them).</summary>
    private void Relabel()
    {
        _title.Text = Strings.Get("sparring.title");
        _weaponLabel.Text = Strings.Get("sparring.weapon");
        _passive.Text = Strings.Get("sparring.passive");
        _aggressionLabel.Text = Strings.Get("sparring.aggression");
        _spawn.Text = Strings.Get("sparring.spawn");
        _clear.Text = Strings.Get("sparring.clear");
        _close.Text = Strings.Get("sparring.close");
        Sync();
    }

    public void Bind(PlayMode play)
    {
        _play = play;
        play.RosterChanged += Sync;
        Sync();
    }

    /// <summary>Shows the roster's current state.</summary>
    public void Sync()
    {
        if (_play is null) return;
        _syncing = true;
        var roster = _play.Roster;
        _classes.Clear();
        foreach (var name in roster.ClassNames) _classes.AddItem(name);
        if (roster.ClassNames.Count > 0) _classes.Select(roster.Index);
        _weapons.Clear();
        _weapons.AddItem(OwnWeapon);
        foreach (var name in roster.Weapons) _weapons.AddItem(name);
        _weapons.Select(roster.Settings.Weapon is { } weapon ? roster.Weapons.ToList().IndexOf(weapon) + 1 : 0);
        _passive.ButtonPressed = roster.Settings.Passive;
        _aggression.Value = roster.Settings.Aggression;
        _aggressionValue.Text = $"{roster.Settings.Aggression:0.00}";
        _syncing = false;
    }
}

/// <summary>
/// The Training Room's help line (milestone 6 Task 10; the ruling "Training Room"): the sandbox keys in our own words,
/// at the bottom of the window while a level is trained in (Main shows it when Play runs a Training session and no menu
/// is open).
/// </summary>
public partial class TrainingHint : Label
{
    public override void _Ready()
    {
        Visible = false;
        MouseFilter = MouseFilterEnum.Ignore;
        AnchorLeft = 0;
        AnchorRight = 1;
        AnchorTop = AnchorBottom = 1;
        OffsetTop = -58;
        OffsetBottom = -10;
        HorizontalAlignment = HorizontalAlignment.Center;
        AddThemeFontOverride("font", UiSkin.Regular);
        AddThemeFontSizeOverride("font_size", 15);
        AddThemeColorOverride("font_color", UiSkin.Accent);
        AddThemeColorOverride("font_outline_color", Colors.Black);
        AddThemeConstantOverride("outline_size", 4);
        Relabel();
        Strings.Changed += Relabel;
    }

    public override void _ExitTree() => Strings.Changed -= Relabel;

    private void Relabel() => Text = Strings.Get("training.help_1") + "\n" + Strings.Get("training.help_2");
}
```

- [ ] **Step 8: The Movies and Training lists**

Create `game/src/Menus/MoviesScreen.cs`:
```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// Movies (milestone 6, spec Done-when 6; the ruling "Movies"): the data's videos and the openings of the levels reached
/// (<see cref="MovieCatalog"/>), named with our own titles (the prologue and the epilogue; "Warehouse: the opening"),
/// the kind of each at the right. Choosing one raises <see cref="Chosen"/>; a level opening returns here when it is over
/// or on Esc, a video when it ends or on any key. Back returns to the main menu.
/// </summary>
public sealed partial class MoviesScreen : MenuScreen
{
    private static readonly Rect2 PanelRect = new(140, 50, 1000, 620);
    private const int VisibleRows = 7;

    private readonly IReadOnlyList<MovieEntry> _movies;
    private readonly MenuList _list;
    private readonly string? _focus;

    /// <param name="focus">The id of the entry to focus (the one just played), or null for the first.</param>
    public MoviesScreen(IReadOnlyList<MovieEntry> movies, string? focus = null)
    {
        _movies = movies;
        _list = Add(new MenuList("entry", 0, VisibleRows), new Rect2(PanelRect.Position.X + 60, PanelRect.Position.Y + 100, PanelRect.Size.X - 120, VisibleRows * 58));
        _list.Chosen += index => Chosen?.Invoke(_movies[index]);
        Fill();
        int at = movies.ToList().FindIndex(m => m.Id == focus);
        _focus = at >= 0 ? _list.IdOf(at) : null;
        Add(new MenuButton("back", "menu.back", 1000), new Rect2(PanelRect.Position.X + (PanelRect.Size.X - 300) / 2, PanelRect.End.Y - 76, 300, 46))
            .Pressed += () => Canvas?.Pop();
    }

    /// <summary>The entry to play.</summary>
    public event Action<MovieEntry>? Chosen;

    public override string? InitialFocus => _focus;

    public override MenuPage BuildPage() => Page("movies");

    public override void Refresh()
    {
        Fill();
        base.Refresh();
    }

    public override void _Ready()
    {
        base._Ready();
        if (_focus is not null) _list.EnsureVisible(_focus);
    }

    public override void _Draw()
    {
        float s = UiScale;
        var panel = ToWindow(PanelRect);
        UiSkin.DrawPanel(this, panel, s);
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 26) * s, Strings.Get("movies.title"), UiSkin.FontSize(30, s), UiSkin.Text,
            HorizontalAlignment.Center, bold: true);
        string hint = Strings.Get(_movies.Count == 0 ? "movies.none" : "movies.hint");
        int size = UiSkin.FitSize(hint, UiSkin.FontSize(16, s), (PanelRect.Size.X - 80) * s);
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 68) * s, hint, size, UiSkin.Accent, HorizontalAlignment.Center);
    }

    private void Fill() => _list.Rows = _movies.Select(m => (Title(m), (string?)Detail(m), true)).ToList();

    /// <summary>Our title of an entry: the prologue, the epilogue, or the level's title with "the opening".</summary>
    public static string Title(MovieEntry movie) =>
        movie.Level is { } level ? Strings.Format(movie.TitleKey, SlotText.LevelTitle(level)) : Strings.Get(movie.TitleKey);

    private static string Detail(MovieEntry movie) =>
        movie.Level is { } level ? Strings.Format("movies.scene", level) : Strings.Get("movies.video");
}
```

Create `game/src/Menus/TrainingScreen.cs`:
```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The Training Room (milestone 6, spec Done-when 6; the ruling "Training Room"): the levels to train in
/// (<see cref="TrainingRooms"/>: level 1 and every level reached in any slot), by our own titles; choosing one raises
/// <see cref="Chosen"/>, and the level is played without its scripts (nobody else in it) with the sandbox keys, which
/// the help lines under the list name. Quitting the level from the pause menu returns here. Back returns to the main menu.
/// </summary>
public sealed partial class TrainingScreen : MenuScreen
{
    private static readonly Rect2 PanelRect = new(140, 50, 1000, 620);
    private const int VisibleRows = 6;

    private readonly IReadOnlyList<int> _levels;
    private readonly MenuList _list;
    private readonly string? _focus;

    /// <param name="focus">The level to focus (the one just left), or null for the first.</param>
    public TrainingScreen(IReadOnlyList<int> levels, int? focus = null)
    {
        _levels = levels;
        _list = Add(new MenuList("entry", 0, VisibleRows), new Rect2(PanelRect.Position.X + 60, PanelRect.Position.Y + 100, PanelRect.Size.X - 120, VisibleRows * 58));
        _list.Chosen += index => Chosen?.Invoke(_levels[index]);
        Fill();
        int at = focus is { } level ? levels.ToList().IndexOf(level) : -1;
        _focus = at >= 0 ? _list.IdOf(at) : null;
        Add(new MenuButton("back", "menu.back", 1000), new Rect2(PanelRect.Position.X + (PanelRect.Size.X - 300) / 2, PanelRect.End.Y - 76, 300, 46))
            .Pressed += () => Canvas?.Pop();
    }

    /// <summary>The level to train in.</summary>
    public event Action<int>? Chosen;

    public override string? InitialFocus => _focus;

    public override MenuPage BuildPage() => Page("training");

    public override void Refresh()
    {
        Fill();
        base.Refresh();
    }

    public override void _Ready()
    {
        base._Ready();
        if (_focus is not null) _list.EnsureVisible(_focus);
    }

    public override void _Draw()
    {
        float s = UiScale;
        var panel = ToWindow(PanelRect);
        UiSkin.DrawPanel(this, panel, s);
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 26) * s, Strings.Get("training.title"), UiSkin.FontSize(30, s), UiSkin.Text,
            HorizontalAlignment.Center, bold: true);
        DrawLine(Strings.Get("training.note"), 68, UiSkin.Accent);
        // The sandbox keys, under the list.
        DrawLine(Strings.Get("training.help_1"), 100 + VisibleRows * 58 + 14, UiSkin.Accent);
        DrawLine(Strings.Get("training.help_2"), 100 + VisibleRows * 58 + 40, UiSkin.Accent);
    }

    private void DrawLine(string text, float y, Color color)
    {
        float s = UiScale;
        int size = UiSkin.FitSize(text, UiSkin.FontSize(16, s), (PanelRect.Size.X - 80) * s);
        UiSkin.DrawText(this, ToWindow(PanelRect).Position + new Vector2(PanelRect.Size.X / 2, y) * s, text, size, color, HorizontalAlignment.Center);
    }

    private void Fill() => _list.Rows = _levels.Select(n => (SlotText.LevelTitle(n), (string?)Strings.Format("training.detail", n), true)).ToList();
}
```

- [ ] **Step 9: Main: the sessions, the lists and the way back**

In `game/src/Main.cs`:

In the class summary, replace the line
```csharp
/// loads the next one (<see cref="LevelOrder"/>) at save point 0 with nothing carried over.
```
with
```csharp
/// loads the next one (<see cref="LevelOrder"/>) at save point 0 with nothing carried over. Milestone 6 Task 10: Movies
/// plays the data's videos and the openings of the levels reached, the Training Room a reached level without its scripts
/// (both at Normal with a memory store, writing nothing), and each returns to its list.
```

After the field `    private SparringPanel _sparring = null!;` add:
```csharp
    private TrainingHint _trainingHint = null!;
    // The Movies entry and the training level last chosen (focused again when their list comes back).
    private string? _lastMovie;
    private int? _lastTraining;
```

In `_Ready`, after `        _play.PauseRequested += OpenPauseMenu;` add:
```csharp
        // A movie is over (its opening ended, or Esc): back to Movies, deferred out of Play's tick.
        _play.CutsceneEnded += () => Callable.From(QuitToMainMenu).CallDeferred();
```
and after `        _sparring.Bind(_play);` add:
```csharp
        _trainingHint = new TrainingHint { Name = "TrainingHint" };
        ui.AddChild(_trainingHint);
```

In `_UnhandledInput`, replace
```csharp
            case Key.Escape when !_play.SkipInProgress && !_play.PauseMenuEnabled:
```
with
```csharp
            case Key.Escape when !_play.SkipInProgress && !_play.PauseMenuEnabled && !_menuGame:
```
and
```csharp
            case Key.F10 when _play.Active && !_picker.Visible:
```
with
```csharp
            case Key.F10 when _play.Active && !_picker.Visible && _play.SandboxKeys:
```

In `StartPlay`, replace
```csharp
        var options = new LevelWorldOptions
        {
            SavePoint = savePoint, Scripts = !_args.NoScripts, Trace = _args.ScriptTrace, Checkpoints = ActiveCheckpoints,
            // Modal screens are shown and dismissed by the player; unattended runs dismiss them (unless --keep-modals).
            AutoDismissModals = _args.Batch && !_args.KeepModals,
```
with
```csharp
        // What Play is for (milestone 6): the Training Room plays without the scripts; a movie dismisses the modal screens
        // itself (nobody is at the controls).
        var kind = _session?.Kind ?? PlayModeKind.Developer;
        var options = new LevelWorldOptions
        {
            SavePoint = savePoint, Scripts = !_args.NoScripts && kind != PlayModeKind.Training, Trace = _args.ScriptTrace, Checkpoints = ActiveCheckpoints,
            // Modal screens are shown and dismissed by the player; unattended runs dismiss them (unless --keep-modals).
            AutoDismissModals = _args.Batch && !_args.KeepModals || kind == PlayModeKind.Movie,
```
after `        _play.SetArmory(_weapons ?? new WeaponAssets(Armory.Empty), data.Placements);` add:
```csharp
        _play.Kind = kind;
```
replace
```csharp
        // Play from the menus: Esc and the pad's Start open the pause menu, the death screen offers the main menu.
        _play.PauseMenuEnabled = _play.OffersQuit = _menuGame;
        GD.Print($"play: level {data.Number} at save point {savePoint}, {options.Difficulty}" +
                 (ActiveCheckpoints.Latest(data.Number) is { } latest ? $" (latest stored: {latest})" : ""));
```
with
```csharp
        // Play from the menus: Esc and the pad's Start open the pause menu, the death screen offers the main menu (a movie
        // has no pause menu: Esc leaves it).
        _play.PauseMenuEnabled = _play.OffersQuit = _menuGame;
        if (kind == PlayModeKind.Movie) _play.PauseMenuEnabled = false;
        GD.Print($"play: level {data.Number} at save point {savePoint}, {options.Difficulty}" +
                 (kind is PlayModeKind.Training or PlayModeKind.Movie ? $", {kind}" : "") +
                 (ActiveCheckpoints.Latest(data.Number) is { } latest ? $" (latest stored: {latest})" : ""));
```
and replace
```csharp
        // (F4 still shows them).
        if (!_args.NoScripts) _levelCharacters?.SetEnabled(false);
```
with
```csharp
        // (F4 still shows them). The Training Room is an empty level: no statues either.
        if (!_args.NoScripts || kind == PlayModeKind.Training) _levelCharacters?.SetEnabled(false);
```

In `StopPlay`, after `        _sparring.Visible = false;` add:
```csharp
        _trainingHint.Visible = false;
```

In the summary of `OpenMenuFromArgs`, replace the lines
```csharp
    /// <c>confirm-delete</c> (deleting slot 1, over the slot list); <c>test</c> (every widget); <c>pause</c> needs a level
    /// in Play (<c>--level=N --play</c>, opened by <see cref="OpenMenuOverPlay"/>). Screens of later tasks show the
    /// main menu with a warning. A <c>--screenshot</c> is taken after <c>--settle</c> frames.
```
with
```csharp
    /// <c>confirm-delete</c> (deleting slot 1, over the slot list), <c>movies</c> and <c>training</c> (their lists);
    /// <c>test</c> (every widget); <c>pause</c> needs a level in Play (<c>--level=N --play</c>, opened by
    /// <see cref="OpenMenuOverPlay"/>). A <c>--screenshot</c> is taken after <c>--settle</c> frames.
```
and in its `switch`, insert before `            case MenuScreenId.Pause:`:
```csharp
            case MenuScreenId.Movies:
                _menu.Push(MoviesPage());
                break;
            case MenuScreenId.Training:
                _menu.Push(TrainingPage());
                break;
```

Replace the summary of `ShowMainMenu`
```csharp
    /// <summary>The main menu: New Game, Continue, Load, Settings and Quit work; Movies and Training Room come with their tasks.</summary>
```
with
```csharp
    /// <summary>The main menu: Continue, New Game, Load, Movies, Training Room, Settings and Quit.</summary>
```
and in it, after `        main.LoadChosen += () => _menu.Push(SlotList(SlotPurpose.Load));` add:
```csharp
        main.MoviesChosen += () => _menu.Push(MoviesPage());
        main.SetItemEnabled("training", true);
        main.TrainingChosen += () => _menu.Push(TrainingPage());
```

Replace the summary of `UpdateMainMenu`
```csharp
    /// <summary>Continue and Load follow the slots: Continue names the slot it starts (Review Focus 4: only a slot whose last level the data has).</summary>
```
with
```csharp
    /// <summary>
    /// Continue, Load and Movies follow the slots: Continue names the slot it starts (Review Focus 4: only a slot whose last
    /// level the data has); Movies is enabled when it has something to show.
    /// </summary>
```
and its last line
```csharp
        main.SetAvailable(next is not null, next is null ? null : SlotText.Summary(next), canLoad, hasMovies: false);
    }
```
with
```csharp
        main.SetAvailable(next is not null, next is null ? null : SlotText.Summary(next), canLoad, hasMovies: Movies().Count > 0);
    }

    /// <summary>The Movies list of the loaded data set (<see cref="MovieCatalog"/>): its videos and the openings of the levels reached in any slot.</summary>
    private IReadOnlyList<MovieEntry> Movies()
    {
        if (_data is not { } data) return Array.Empty<MovieEntry>();
        return MovieCatalog.Build(Slots.LevelsReached, data.LevelNumbers, name => File.Exists(Path.Combine(data.Folder, name)));
    }

    private MoviesScreen MoviesPage()
    {
        var screen = new MoviesScreen(Movies(), _lastMovie);
        screen.Chosen += PlayMovie;
        return screen;
    }

    private TrainingScreen TrainingPage()
    {
        var screen = new TrainingScreen(TrainingRooms.Levels(Slots.LevelsReached, _data?.LevelNumbers ?? Array.Empty<int>()), _lastTraining);
        screen.Chosen += StartTraining;
        return screen;
    }

    /// <summary>
    /// A Movies entry: a video plays over the list (which stays, focused as it was); a level opening plays the level from
    /// save point 0 with its scripts and nobody at the controls until its opening is over (<see cref="PlayMode.CutsceneEnded"/>).
    /// </summary>
    private void PlayMovie(MovieEntry movie)
    {
        if (_data is null) return;
        _lastMovie = movie.Id;
        GD.Print($"movies: {movie.Id}");
        if (movie.Kind == MovieKind.Video)
        {
            IntroVideo.Play(this, _data.Folder, movie.Video!, () => GD.Print($"movies: {movie.Id} ended"));
            return;
        }
        BeginMenuSession(PlayModeKind.Movie);
        _ = LoadLevelAsync(movie.Level!.Value, play: true);
    }

    /// <summary>The Training Room in <paramref name="level"/>: no scripts, Normal, the sandbox keys; the pause menu's Quit returns to the list.</summary>
    private void StartTraining(int level)
    {
        _lastTraining = level;
        BeginMenuSession(PlayModeKind.Training);
        _ = LoadLevelAsync(level, play: true);
    }

    /// <summary>
    /// Play from the menus that is not a story game (the Training Room, a movie): Normal, no slot (a fresh memory store, so
    /// <see cref="ActiveCheckpoints"/> writes nothing anywhere).
    /// </summary>
    private void BeginMenuSession(PlayModeKind kind)
    {
        _session = new PlaySession(kind, null, Difficulty.Normal);
        _slotStore = null;
        _memoryCheckpoints = new MemoryCheckpointStore();
        _menuGame = true;
        _menu.CloseAll();
    }
```

Replace the summary of `QuitToMainMenu` and its first line
```csharp
    /// Quit to main menu (the pause menu, the death screen, the end of the last level): Play stops (no sound, film, skip
    /// or screen survives), the level is unloaded, the session is abandoned (nothing is written: the slot holds the game
    /// up to its last save point), the main menu shows.
    /// </summary>
    private void QuitToMainMenu()
    {
        _menu.CloseAll();
```
with
```csharp
    /// Quit to main menu (the pause menu, the death screen, the end of the last level, the end of a movie): Play stops (no
    /// sound, film, skip or screen survives), the level is unloaded, the session is abandoned (nothing is written: the slot
    /// holds the game up to its last save point), the main menu shows (with Movies or the Training Room over it when Play
    /// came from there).
    /// </summary>
    private void QuitToMainMenu()
    {
        // The Training Room and Movies return to their lists.
        var from = _session?.Kind;
        _menu.CloseAll();
```
and its last lines
```csharp
        _play.PauseMenuEnabled = _play.OffersQuit = false;
        ShowMainMenu();
    }
```
with
```csharp
        _play.PauseMenuEnabled = _play.OffersQuit = false;
        ShowMainMenu();
        if (from == PlayModeKind.Movie) _menu.Push(MoviesPage());
        else if (from == PlayModeKind.Training) _menu.Push(TrainingPage());
    }
```

In `UpdatePlayFocus`, after `        _play.MouseFree = _sparring.Visible;` add:
```csharp
        _trainingHint.Visible = _play.Kind == PlayModeKind.Training && !_menu.Open && !_picker.Visible;
```

- [ ] **Step 10: Build, run the whole suite and every check**

Run: `dotnet build game/OniNextgen.Game.csproj`, then `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`
Expected: the game builds with 0 errors and 0 warnings; 1598 passed and 218 skipped without the data
(1816 tests: 12 new); 1816 passed and none skipped with it.

Run: walk, duel, range, script, playthrough and ai checks headless (as in Task 1, Step 10).
Expected: each exits 0 with the same lines as after Task 9: walk 30 `ok`, duel 12, range 22, script every level
`errors=0`, playthrough both sets `stages 16/16 level 2 opening reached at tick 38801`, ai 4 lines (they are developer
runs: `Kind` stays `Developer`, so `--duel`, `--range`, G, B and F5 work as before).

- [ ] **Step 11: Movies and the Training Room, driven (no window needed)**

A throw-away driver (never committed) starts the main scene with the run's arguments and plays steps once the menu is
up; **every run passes a throw-away `--settings` and `--save-root`**, and the user folder is compared before and after
(Godot's own `logs/` aside; the intro's cached `video/intro.ogv` is only read).
```bash
CHECK_DRIVER="$(mktemp -d)/movies_check.gd"
cat > "$CHECK_DRIVER" <<'GD'
extends SceneTree
# Task 10's check driver (never committed): starts the main scene with the run's arguments and plays the steps of
# $STEPS (separated by ";") one per frame once the menu is up:
#   choose:ID   the top screen's item ID clicked        key:CODE  a key pressed and released (physical key code)
#   hold:CODE / up:CODE  a key pressed only / released only        frames:N  waits N frames
#   play        waits until Play has a player            top:NAME  waits (at most 20000 frames) until the top screen's script is NAME.cs
#   status      prints Play's sparring and movement lines, its script status and its children
#   video       prints whether a video layer is up        mtime:PATH  prints the file's modification time
var main: Node
var frame := 0
var steps: PackedStringArray
var wait_frames := 0
var waiting_play := false
var waiting_top := ""
var waited := 0

func _initialize() -> void:
	steps = OS.get_environment("STEPS").split(";", false)
	main = load("res://scenes/Main.tscn").instantiate()
	root.add_child(main)

func _key(code: int, pressed: bool) -> void:
	var e := InputEventKey.new()
	e.physical_keycode = code
	e.keycode = code
	e.pressed = pressed
	Input.parse_input_event(e)

func _top_name(canvas: Node) -> String:
	if canvas.Top == null:
		return "none"
	return canvas.Top.get_script().resource_path.get_file().get_basename()

func _process(_delta: float) -> bool:
	frame += 1
	var canvas: Node = main.get_node_or_null("Menus")
	var play: Node = main.get_node_or_null("Play")
	if frame < 30 or canvas == null:
		return false
	if wait_frames > 0:
		wait_frames -= 1
		return false
	if waiting_play:
		if str(play.get("Status")) == "":
			return false
		waiting_play = false
		print("check: frame %d: playing" % frame)
	if waiting_top != "":
		waited += 1
		if _top_name(canvas) != waiting_top and waited < 20000:
			return false
		print("check: frame %d: top %s after %d frames" % [frame, _top_name(canvas), waited])
		waiting_top = ""
	if steps.size() == 0:
		print("check: done")
		quit(0)
		return false
	var step := steps[0]
	steps.remove_at(0)
	var parts := step.split(":")
	match parts[0]:
		"choose":
			print("check: frame %d: choose %s on %s" % [frame, parts[1], _top_name(canvas)])
			canvas.Top.ClickItem(parts[1])
		"key":
			_key(int(parts[1]), true)
			_key(int(parts[1]), false)
		"hold": _key(int(parts[1]), true)
		"up": _key(int(parts[1]), false)
		"frames": wait_frames = int(parts[1])
		"play": waiting_play = true
		"top":
			waiting_top = parts[1]
			waited = 0
		"status":
			var lines: PackedStringArray = str(play.get("Status")).split("\n")
			var feet := lines[0].substr(lines[0].find("feet"), 22) if lines.size() > 0 else "-"
			print("check: frame %d: %s | %s | %s | children %d | menu %s" % [frame, feet, lines[lines.size() - 1].substr(0, 40), play.get("ScriptStatus"), play.get_child_count(), _top_name(canvas)])
		"video": print("check: frame %d: video layer %s, top %s" % [frame, main.get_node_or_null("IntroVideo") != null, _top_name(canvas)])
		"mtime": print("check: mtime %s = %d" % [parts[1].get_file(), FileAccess.get_modified_time(parts[1])])
	return false
GD
cp "$CHECK_DRIVER" game/movies_check.gd
USERDIR="$HOME/Library/Application Support/Godot/app_userdata/oni-nextgen"   # Linux: ~/.local/share/godot/app_userdata/oni-nextgen
userstate() { ls -1 "$USERDIR"; find "$USERDIR" -type f -not -path "*/logs/*" -not -path "*/shader_cache/*" -exec shasum {} +; }
# run SET STEPS: one driven run on a data set with a fresh settings file and save root ($SLOT in STEPS is its slot 1 file)
run() {
  local check saves data
  check="$(mktemp -d)"; saves="$(mktemp -d)"
  if [ "$1" = vanilla ]; then data="$ONI_DATA_VANILLA"; else data="$ONI_DATA_AE"; fi
  userstate > "$check/user-before.txt" 2>&1
  STEPS="${2//\$SLOT/$saves/saves-$1/slot-1.json}" ONI_DATA="$data" godot-mono --headless --fixed-fps 60 --path game \
    -s res://movies_check.gd -- --settings="$check/play.cfg" --save-root="$saves" --no-intro 2>&1 \
    | grep -E "^check|^play: level|^movie|^movies|intro: |ERROR|Exception|^slot "
  ls "$saves/saves-$1"
  userstate 2>&1 | diff - "$check/user-before.txt" && echo user-folder-untouched
}
echo "== A (vanilla): a story game ignores G, B and F5; Movies plays an opening to its end, Esc leaves one, the intro; the Training Room"
run vanilla 'choose:new_game;choose:slot0;choose:normal;play;frames:3000;status;key:71;frames:5;status;key:66;frames:5;status;hold:87;frames:60;up:87;status;key:4194336;frames:5;status;key:4194305;frames:5;choose:quit;choose:yes;frames:5;mtime:$SLOT;choose:movies;top:MoviesScreen;choose:entry1;play;top:MoviesScreen;choose:entry1;play;frames:100;key:4194305;top:MoviesScreen;choose:entry0;frames:30;video;key:32;frames:5;video;choose:back;choose:training;top:TrainingScreen;choose:entry0;play;frames:60;status;key:71;frames:10;status;key:66;frames:5;status;hold:87;frames:60;up:87;status;key:4194336;frames:5;status;key:4194305;frames:5;choose:quit;choose:yes;top:TrainingScreen;mtime:$SLOT'
echo "== B (AE): Movies is disabled before any game; the opening of an Easy slot's level plays at Normal"
run ae 'choose:movies;frames:2;top:MainMenu;choose:training;top:TrainingScreen;choose:back;top:MainMenu;choose:new_game;choose:slot0;choose:easy;play;frames:3000;key:4194305;frames:5;choose:quit;choose:yes;top:MainMenu;choose:movies;top:MoviesScreen;choose:entry0;play;top:MoviesScreen;mtime:$SLOT'
rm -f game/movies_check.gd game/movies_check.gd.uid
git status --short game   # nothing from the driver
```
Expected, measured (frame numbers vary with the loading time; a `status` line shows her feet, the start of the
sparring line, the script status, Play's child count and the top screen):
```
== A (vanilla): a story game ignores G, B and F5; Movies plays an opening to its end, Esc leaves one, the intro; the Training Room
check: frame 30: choose new_game on MainMenu
check: frame 31: choose slot0 on SlotScreen
check: frame 32: choose normal on NewGameScreen
slot 1: written (level 1 save point 0, Normal, 0 s)
play: level 1 at save point 0, Normal
check: frame 18154: playing
check: frame 21155: feet -1101 -340.0 -126 | sparring: 0 up, 0 down · next thug_wh_5  | scripts: tick 2372 · 1 tasks · 0 errors · 0 stubs used · 0 missing · dprint: train_movement | children 22 | menu none
check: frame 21163: feet -1101 -340.0 -126 | sparring: 0 up, 0 down · next thug_wh_5  | scripts: tick 2380 · 1 tasks · 0 errors · 0 stubs used · 0 missing · dprint: train_movement | children 22 | menu none
check: frame 21171: feet -1101 -340.0 -126 | sparring: 0 up, 0 down · next thug_wh_5  | scripts: tick 2388 · 1 tasks · 0 errors · 0 stubs used · 0 missing · dprint: train_movement | children 22 | menu none
check: frame 21235: feet -1101 -340.0 -126 | sparring: 0 up, 0 down · next thug_wh_5  | scripts: tick 2452 · 1 tasks · 0 errors · 0 stubs used · 0 missing · dprint: train_movement | children 22 | menu none
check: frame 21243: feet -1101 -340.0 -126 | sparring: 0 up, 0 down · next thug_wh_5  | scripts: tick 2460 · 1 tasks · 0 errors · 0 stubs used · 0 missing · dprint: train_movement | children 22 | menu none
check: frame 21251: choose quit on PauseMenu
check: frame 21252: choose yes on 
check: mtime slot-1.json = 1792812501
check: frame 21260: choose movies on MainMenu
check: frame 21262: top MoviesScreen after 1 frames
check: frame 21262: choose entry1 on MoviesScreen
movies: level1
play: level 1 at save point 0, Normal, Movie
check: frame 34706: playing
movie: level 1: its opening ended at tick 1309 (cutscene)
check: frame 36014: top MoviesScreen after 1308 frames
check: frame 36014: choose entry1 on MoviesScreen
movies: level1
play: level 1 at save point 0, Normal, Movie
check: frame 48905: playing
movie: level 1: left by the player
check: frame 49008: top MoviesScreen after 1 frames
check: frame 49008: choose entry0 on MoviesScreen
movies: intro
intro: playing $USERDIR/video/intro.ogv
check: frame 49040: video layer true, top MoviesScreen
movies: intro ended
check: frame 49048: video layer false, top MoviesScreen
check: frame 49049: choose back on MoviesScreen
check: frame 49050: choose training on MainMenu
check: frame 49052: top TrainingScreen after 1 frames
check: frame 49052: choose entry0 on TrainingScreen
play: level 1 at save point 0, Normal, Training
check: frame 60479: playing
check: frame 60540: feet -1101 -340.0 -126 | sparring: 0 up, 0 down · next thug_wh_5  | scripts off (--no-scripts) | children 22 | menu none
check: frame 60553: feet -1101 -340.0 -125 | sparring: 1 up, 0 down · next thug_wh_5  | scripts off (--no-scripts) | children 23 | menu none
check: frame 60561: feet -1101 -340.0 -124 | sparring: 1 up, 0 down · next thug_wh_5  | scripts off (--no-scripts) | children 53 | menu none
check: frame 60625: feet -1095 -340.0 -152 | sparring: 1 up, 0 down · next thug_wh_5  | scripts off (--no-scripts) | children 53 | menu none
check: frame 60633: feet -1101 -340.0 -126 | sparring: 1 up, 0 down · next thug_wh_5  | scripts off (--no-scripts) | children 53 | menu none
check: frame 60641: choose quit on PauseMenu
check: frame 60642: choose yes on 
check: frame 60644: top TrainingScreen after 1 frames
check: mtime slot-1.json = 1792812501
check: done
migrated
slot-1.json
user-folder-untouched
== B (AE): Movies is disabled before any game; the opening of an Easy slot's level plays at Normal
check: frame 30: choose movies on MainMenu
check: frame 35: top MainMenu after 1 frames
check: frame 35: choose training on MainMenu
check: frame 37: top TrainingScreen after 1 frames
check: frame 37: choose back on TrainingScreen
check: frame 39: top MainMenu after 1 frames
check: frame 39: choose new_game on MainMenu
check: frame 40: choose slot0 on SlotScreen
check: frame 41: choose easy on NewGameScreen
slot 1: written (level 1 save point 0, Easy, 0 s)
play: level 1 at save point 0, Easy
check: frame 18416: playing
check: frame 21424: choose quit on PauseMenu
check: frame 21425: choose yes on 
check: frame 21427: top MainMenu after 1 frames
check: frame 21427: choose movies on MainMenu
check: frame 21429: top MoviesScreen after 1 frames
check: frame 21429: choose entry0 on MoviesScreen
movies: level1
play: level 1 at save point 0, Normal, Movie
check: frame 34957: playing
movie: level 1: its opening ended at tick 1309 (cutscene)
check: frame 36265: top MoviesScreen after 1308 frames
check: mtime slot-1.json = 1792812527
check: done
migrated
slot-1.json
user-folder-untouched
```
That is: A — in the story game (level 1 at tick 2372, still in the movement lesson, her keys locked) G spawns nobody
(0 up) and B lays out nothing (22 children), W does not move her; Esc (no skip offered) opens the pause menu and Quit
returns to the main menu. Movies lists the prologue and the Warehouse's opening; the opening plays from save point 0 at
Normal as a `Movie` and ends by itself at tick 1309 (`cutscene`), back on Movies; the second time Esc leaves it at
once; the intro plays over the list and Space ends it with Movies still on top. The Training Room plays level 1 with the
scripts off: G spawns a partner (1 up), B lays out the rack (22 → 53 children: 30 items with their views), W moves her,
F5 puts her back at the start; Esc opens the pause menu and Quit returns to the Training list. Slot 1's file is written
once, by New Game: its modification time is the same before Movies and after the Training Room. B — on AE with no
game, choosing Movies does nothing (disabled: AE has no `intro.bik`); after a game in slot 1 on Easy the list holds the
Warehouse's opening (`entry0`), played at Normal. In both, the save folder holds only `migrated` and `slot-1.json`, and
the user folder is untouched.

- [ ] **Step 12: Look at the screens**

```bash
SHOT_SAVES="$(mktemp -d)"; CHECK="$(mktemp -d)"; mkdir -p "$SHOT_SAVES/saves-vanilla"
cat > "$SHOT_SAVES/saves-vanilla/slot-1.json" <<'JSON'
{"version":1,"difficulty":"normal","created":"2026-10-24T03:00:00Z","written":"2026-10-24T03:00:00Z","playSeconds":3600,
 "last":{"level":4,"savePoint":0},"reached":{"1":[0,2],"2":[0],"3":[0],"4":[0]},"latest":{},"checkpoints":[]}
JSON
for lang in en ru; do for screen in movies training; do
  ONI_DATA="$ONI_DATA_VANILLA" godot-mono --resolution 1280x720 --path game -- --menu=$screen --language=$lang \
    --settings="$CHECK/shots.cfg" --save-root="$SHOT_SAVES" --screenshot="$SHOTS/t10-$screen-$lang.png"
done; done
for f in "$SHOTS"/t10-*.png; do sips -g pixelWidth -g pixelHeight "$f" | tail -2 | tr '\n' ' '; echo; done
```
Expected: four 1280 × 720 PNGs. Movies: the title "Movies" / «Видеоролики», the hint line "Esc, Enter or the gamepad's
Start or Back returns to this list", five rows — Prologue (Video), Warehouse: the opening … Airfield: the opening
(«Склад: вступление»…, "Level 1 · on the game engine" / «Уровень 1 · на движке игры» at the right) — the first lit with
the orange marker, Back at the bottom. Training room: the note "Level 1 and every level reached in a slot · no scripts,
no enemies", four rows Warehouse … Airfield with "Level N" at the right, the two key lines under the list, Back. No
original art or text anywhere.

- [ ] **Step 13: Use it (the engineer, interactively)**

With a throw-away settings file and save root (`ONI_DATA="$ONI_DATA_VANILLA" godot-mono --path game --
--settings="$CHECK/use.cfg" --save-root="$SAVES" --no-intro`): New Game, quit from the pause menu, then Movies: the
prologue plays (any key ends it); the Warehouse's opening plays with sound and the camera's moves, the mouse and keys
do nothing but Esc (back at once) and Enter; left alone it returns to Movies when Konoko can move. Training room →
Warehouse: an empty level with the key lines at the bottom; G, X, [ ], P, − =, B, F5 and F10 (the panel in your
language) work; Esc → pause menu → Quit returns to the Training list. In the story game G, B, F5 and F10 do nothing.

- [ ] **Step 14: Commit**

```bash
git add game/src/Menus/Model/MovieCatalog.cs game/src/Menus/MoviesScreen.cs game/src/Menus/TrainingScreen.cs \
  game/src/IntroVideo.cs game/src/IntroConversion.cs game/src/PlayMode.cs game/src/SparringPanel.cs game/src/Main.cs \
  game/text/strings.tsv tests/OniNextgen.Formats.Tests/Menus/MovieCatalogTests.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/MovieRealDataTests.cs tests/OniNextgen.Formats.Tests/Viewer/IntroConversionTests.cs
git commit -m "Movies and Training Room: level openings and videos, the sandbox without scripts, sandbox keys gated" \
  -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 11: The scripted menu run (`--menu-input`) and `menu-check.sh`

The automated run of spec §4 (ruling "Scripted menu run"): our own step files drive the game from its main menu —
New Game, the first save point, Quit to main menu, Continue; a quit during level 1's opening; Load and Delete over two
slots — in both data sets, each with a fresh throw-away save root and settings file.

Measured and ruled while building this task (recorded in the Rulings):
- **The runner is Main's** (`--menu-input=FILE`, a batch run that starts on the main menu: `ViewerArgs.Batch` and
  `ShowsMenu` are both true, `BootFlow.Choose` gives `MainMenu`; so no intro, no dialogs, no mouse capture, the default
  bindings, no stored video settings, the modal screens dismissed by the world, as every check). One step per frame;
  every step waits while a level loads or waits for its floor; an expectation (`expect …`, `choose`'s item, `pause`'s
  menu) is looked at again each frame for up to 120 frames (a screen comes a frame later) before it fails; any other
  step must be done within 120 s. Each step done prints `menu step line N: <step>: ok`; the end prints
  `menu RUN SET: steps S/S slot=N level=L point=K difficulty=D` (what Continue would start; dashes when nothing) and,
  on a failure, `menu run failed: line N: <step>: <why>`; exit 0, or 10. The batch time-out gains the playthrough's
  1800 s allowance (a windowed run plays about 25,000 ticks of level 1).
- **`play FILE until saved K`** (path relative to the step file) hands the playthrough to Play as `--playthrough` does
  and watches **the slot**: the step is done on the frame the story game's slot records save point K of the level it
  started in (`SaveSlot.Last`), then the playthrough is taken away (she stands; the next step pauses). Its end before
  that fails the step with the route's status. **`Playthrough.cs` and `PlaythroughTests` are not modified** (amended):
  the skeleton's `wait saved <K>` would have been a second, unused way to say the same thing; the run is about the slot.
  Main's `OnPlaythroughEnded` ignores a playthrough it did not start (`_playthrough` null).
- **K = 2**: the route's first save point is 2, saved as the swing cutscene the route skips ends (the step sees it at
  tick 28145 on AE; no save point 1 is recorded on the way). `pause` after it waits until
  the skip's fade is over (`PauseGate` refuses while a skip runs).
- **Steps added to the skeleton's list** (each needed by a run): `expect absent ITEM` (Load lists only what the slot
  reached), `expect play LEVEL POINT DIFFICULTY` (Continue starts Play at K on Hard: the level world's
  `Options.SavePoint` and `Options.Difficulty`, a story session), `expect cutscene` (the quit really happens inside
  level 1's opening: her input is off from tick 1 to 1309), `expect slot N empty|ready|damaged`; `MenuScript.Describe`
  names a step's line. `expect screen` uses `MenuScreenIds` names (`SlotScreen` is `slots` for New Game too; a `Confirm`
  is `confirm-delete`, so the runs check a confirmation by its focus, `expect focus no`).
- **`restart`** drops the slots in memory (`_slots`, `_slotFiles` = null; the next `Slots` reads the save root again,
  printing its `slots:` line) and shows a new main menu, as a fresh start would; it refuses while Play runs.
- **Measured runs** (both sets, headless): new-game-continue 22 steps, quit-in-cutscene 15,
  load-and-delete 44; the whole check takes about 2 min headless and 7½ min windowed.

**Files:**
- Create: `game/src/Menus/Model/MenuScript.cs`, `scripts/menu-check.sh`, `scripts/menu-runs/new-game-continue.txt`, `scripts/menu-runs/quit-in-cutscene.txt`, `scripts/menu-runs/load-and-delete.txt`
- Modify: `game/src/ViewerArgs.cs` (`MenuInput`; part of `Batch` and `ShowsMenu`), `game/src/Menus/Model/BootFlow.cs` (`--menu-input` starts on the main menu), `game/src/Main.cs` (the runner), `README.md` (the check)
- Not modified (**amended**): `src/OniNextgen.Simulation/Level/Playthrough.cs`, `tests/OniNextgen.Formats.Tests/Simulation/PlaythroughTests.cs`
- Test (create): `tests/OniNextgen.Formats.Tests/Menus/MenuScriptTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs`

**Interfaces:**
- Consumes: Tasks 2–10 as built: `MenuCanvas.Command(MenuCommand)`, `MenuCanvas.Click(screen, itemId)` (hover, then accept when focused), `MenuCanvas.Top`, `MenuCanvas.Navigator.Top` (`Find`, `Focus`, `Tab`), `MenuScreen.IsFocused`; `MenuScreenIds.TryParse`/`Name`; the item ids of `MainMenu` (`continue`, `new_game`, `load`, `movies`, `training`, `settings`, `quit`), `SlotScreen` (`slot0`–`slot2`, `delete1`–`delete3`, `back`; New Game on a used slot asks first), `NewGameScreen` (`easy`, `normal` focused, `hard`, `back`), `LoadScreen` (`entry0`… levels, then a pushed screen of save points, `back`), `PauseMenu` (`resume`, `restart`, `objectives`, `help`, `settings`, `quit`), `Confirm` (`yes`, `no` focused); Main's `Slots` (re-read when `_slots` is null), `_slotStore` (`Slot.Last`), `_session`, `OpenPauseMenu()`, `ShowMainMenu()`, `OpenMenuFromArgs()`, `OnPlaythroughEnded`, `_levelNumber`, `_loading`; `SaveSlots.ContinueSlot`, `SlotJson.Name(Difficulty)`, `SlotState`; `Playthrough.Parse`, `DataSet`, `Finished`, `Failed`, `Status`; `PlayMode.Playthrough`, `Player`, `Level` (`Data.Number`, `Options.SavePoint`, `Options.Difficulty`, `Cutscene.InCutscene`, `InputLock.InputEnabled`), `State`.
- Produces:
  - Pure (`OniNextgen.Game.Menus`): `abstract record MenuStep(int Line)` with `sealed record PressStep(int Line, MenuCommand Command)`, `ChooseStep(int Line, string ItemId)`, `ExpectScreenStep(int Line, MenuScreenId Screen, int Tab)`, `ExpectFocusStep(int Line, string ItemId)`, `ExpectContinueStep(int Line, int Level, int SavePoint, Difficulty Difficulty)`, `PlayStep(int Line, string PlaythroughFile, int UntilSaved)`, `PauseStep(int Line)`, `WaitStep(int Line, int Ticks)`, `RestartStep(int Line)`, and (**added**) `ExpectAbsentStep(int Line, string ItemId)`, `ExpectPlayStep(int Line, int Level, int SavePoint, Difficulty Difficulty)`, `ExpectCutsceneStep(int Line)`, `ExpectSlotStep(int Line, int Slot, SlotState State)`; `sealed class MenuScript` with `static MenuScript Parse(string text)` (`FormatException` "menu script line N: …"), `IReadOnlyList<MenuStep> Steps`, **`string Describe(MenuStep step)`** (`line N: <the step as written>`).
  - `string? ViewerArgs.MenuInput` (`--menu-input=FILE`; `Batch` and `ShowsMenu` true; `BootFlow.Choose` → `MainMenu`).
  - Output lines: `menu run: S steps from FILE`, `menu step line N: …: ok`, `menu run: <file> plays level L until slot N records save point K`, `menu run: slot N recorded level L save point K at tick T`, `menu run: restart: the slots are read again`, `menu RUN SET: steps S/S slot=N level=L point=K difficulty=D`, `menu run failed: line N: …: <why>`; exit 0 when every step passed, else 10.
  - `scripts/menu-check.sh`: for each `scripts/menu-runs/*.txt` and set in AE, VANILLA a fresh `mktemp -d` save root (with its `settings.cfg`), `--menu-input=… --save-root=… --settings=…` at `--fixed-fps 60` (`MENU_HEADLESS=1`: `--headless`), retries a Godot exit 134 after its line once, prints `[SET] menu RUN SET: …` per run, exit 0 only if every run passed; macOS's bash 3.2.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Menus/MenuScriptTests.cs` (the test project links `game/src/Menus/Model/**` and `game/src/Saves/**`):
```csharp
using OniNextgen.Formats.Templates;
using OniNextgen.Game.Menus;
using OniNextgen.Game.Saves;

namespace OniNextgen.Formats.Tests.Menus;

/// <summary>The step language of the scripted menu run (<c>--menu-input</c>; the ruling "Scripted menu run").</summary>
public class MenuScriptTests
{
    [Fact]
    public void Parses_every_step()
    {
        var script = MenuScript.Parse(string.Join('\n',
            "press down",
            "press next_tab",
            "choose new_game",
            "expect screen settings-video",
            "expect screen main",
            "expect focus bind.jump.0",
            "expect absent entry1",
            "expect continue 1 2 hard",
            "expect play 3 0 easy",
            "expect cutscene",
            "expect slot 2 empty",
            "play ../playthroughs/level1.txt until saved 2",
            "pause",
            "wait 120",
            "restart"));
        Assert.Equal(new MenuStep[]
        {
            new PressStep(1, MenuCommand.Down),
            new PressStep(2, MenuCommand.NextTab),
            new ChooseStep(3, "new_game"),
            new ExpectScreenStep(4, MenuScreenId.Settings, 3),
            new ExpectScreenStep(5, MenuScreenId.Main, 0),
            new ExpectFocusStep(6, "bind.jump.0"),
            new ExpectAbsentStep(7, "entry1"),
            new ExpectContinueStep(8, 1, 2, Difficulty.Hard),
            new ExpectPlayStep(9, 3, 0, Difficulty.Easy),
            new ExpectCutsceneStep(10),
            new ExpectSlotStep(11, 2, SlotState.Empty),
            new PlayStep(12, "../playthroughs/level1.txt", 2),
            new PauseStep(13),
            new WaitStep(14, 120),
            new RestartStep(15),
        }, script.Steps);
        // Every command has its word.
        Assert.Equal(Enum.GetValues<MenuCommand>(), new[] { "up", "down", "left", "right", "accept", "back", "next_tab", "previous_tab" }
            .Select(word => ((PressStep)MenuScript.Parse("press " + word).Steps[0]).Command));
    }

    [Fact]
    public void Comments_and_blank_lines_are_skipped()
    {
        var script = MenuScript.Parse("# a run\n\n   \nchoose quit   # the last\r\n  # indented comment\nwait 5\n");
        Assert.Equal(new MenuStep[] { new ChooseStep(4, "quit"), new WaitStep(6, 5) }, script.Steps);
        Assert.Equal("line 4: choose quit", script.Describe(script.Steps[0]));
        Assert.Equal("line 6: wait 5", script.Describe(script.Steps[1]));
        Assert.Empty(MenuScript.Parse("# nothing\n").Steps);
    }

    [Theory]
    [InlineData("choose new_game\njump", 2, "unknown step 'jump'")]
    [InlineData("press sideways", 1, "unknown command 'sideways'")]
    [InlineData("expect screen nowhere", 1, "unknown screen 'nowhere'")]
    [InlineData("expect weather", 1, "unknown expectation 'weather'")]
    [InlineData("wait 0", 1, "bad number '0'")]
    [InlineData("wait soon", 1, "bad number 'soon'")]
    [InlineData("expect slot 4 empty", 1, "bad slot '4'")]
    [InlineData("expect slot 1 full", 1, "unknown slot state 'full'")]
    [InlineData("expect continue 1 10 hard", 1, "bad save point '10'")]
    [InlineData("expect play 0 0 hard", 1, "bad level '0'")]
    [InlineData("play level1.txt until 2", 1, "play FILE until saved K")]
    [InlineData("pause now", 1, "unexpected 'now'")]
    public void Unknown_step_is_a_format_error_with_its_line(string text, int line, string message)
    {
        var ex = Assert.Throws<FormatException>(() => MenuScript.Parse(text));
        Assert.StartsWith($"menu script line {line}: ", ex.Message);
        Assert.Contains(message, ex.Message);
    }

    [Theory]
    [InlineData("choose")]
    [InlineData("choose New Game")]
    [InlineData("choose Quit")]
    [InlineData("expect focus")]
    [InlineData("expect absent a b")]
    public void Choose_needs_an_item_id(string text)
    {
        var ex = Assert.Throws<FormatException>(() => MenuScript.Parse(text));
        Assert.StartsWith("menu script line 1: ", ex.Message);
    }

    [Fact]
    public void Expect_continue_parses_the_difficulty_name()
    {
        Assert.Equal(new ExpectContinueStep(1, 1, 0, Difficulty.Easy), MenuScript.Parse("expect continue 1 0 easy").Steps[0]);
        Assert.Equal(new ExpectContinueStep(1, 19, 9, Difficulty.Normal), MenuScript.Parse("expect continue 19 9 Normal").Steps[0]);
        Assert.Equal(new ExpectContinueStep(1, 2, 3, Difficulty.Hard), MenuScript.Parse("expect continue 2 3 HARD").Steps[0]);
        var ex = Assert.Throws<FormatException>(() => MenuScript.Parse("expect continue 1 0 nightmare"));
        Assert.Contains("unknown difficulty 'nightmare'", ex.Message);
    }
}
```

In `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs`, add after `using OniNextgen.Game;`:
```csharp
using OniNextgen.Game.Menus;
```
and after `Settings_file_flag_parses_and_is_not_a_batch_flag` (before the class's closing brace):
```csharp
    [Fact]
    public void Menu_input_is_a_batch_run_that_shows_the_menu()
    {
        var args = ViewerArgs.Parse(new[] { "--menu-input=/repo/scripts/menu-runs/new-game-continue.txt", "--save-root=/tmp/saves" });
        Assert.Equal("/repo/scripts/menu-runs/new-game-continue.txt", args.MenuInput);
        Assert.Null(args.Menu);
        // Unattended (no dialogs, no intro, the mouse never captured, the stored video settings ignored), on the main menu.
        Assert.True(args.Batch);
        Assert.True(args.ShowsMenu);
        Assert.Equal(StartScreen.MainMenu, BootFlow.Choose(args));
        Assert.False(BootFlow.PlaysIntro(args, introSeen: false));
        Assert.Null(ViewerArgs.Parse(Array.Empty<string>()).MenuInput);
        Assert.Null(ViewerArgs.Parse(new[] { "--menu-input=" }).MenuInput);
    }
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~MenuScriptTests|FullyQualifiedName~ViewerArgsTests"`
Expected: FAIL: the build stops with `error CS0246: The type or namespace name 'MenuStep' could not be found`,
`… 'ChooseStep' …`, `… 'ExpectContinueStep' …` (and the other step records), `error CS0103: The name 'MenuScript' does
not exist in the current context` and `error CS1061: 'ViewerArgs' does not contain a definition for 'MenuInput'`.

- [ ] **Step 3: The step language**

Create `game/src/Menus/Model/MenuScript.cs`:
```csharp
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using OniNextgen.Formats.Templates;
using OniNextgen.Game.Saves;

namespace OniNextgen.Game.Menus;

/// <summary>One step of a scripted menu run (<see cref="MenuScript"/>), with its line in the file.</summary>
public abstract record MenuStep(int Line);

/// <summary><c>press up|down|left|right|accept|back|next_tab|previous_tab</c>: the menu command, as if its input arrived.</summary>
public sealed record PressStep(int Line, MenuCommand Command) : MenuStep(Line);

/// <summary><c>choose ITEM</c>: the item of the top screen is clicked (it must be there and enabled).</summary>
public sealed record ChooseStep(int Line, string ItemId) : MenuStep(Line);

/// <summary><c>expect screen NAME</c>: the top screen (a <see cref="MenuScreenIds"/> name; a settings tab by its name).</summary>
public sealed record ExpectScreenStep(int Line, MenuScreenId Screen, int Tab) : MenuStep(Line);

/// <summary><c>expect focus ITEM</c>: the top screen's focus.</summary>
public sealed record ExpectFocusStep(int Line, string ItemId) : MenuStep(Line);

/// <summary><c>expect absent ITEM</c>: the top screen has no such item (a list's length).</summary>
public sealed record ExpectAbsentStep(int Line, string ItemId) : MenuStep(Line);

/// <summary><c>expect continue LEVEL POINT DIFFICULTY</c>: what the main menu's Continue starts.</summary>
public sealed record ExpectContinueStep(int Line, int Level, int SavePoint, Difficulty Difficulty) : MenuStep(Line);

/// <summary><c>expect play LEVEL POINT DIFFICULTY</c>: a story game plays that level, entered at that save point, at that difficulty.</summary>
public sealed record ExpectPlayStep(int Line, int Level, int SavePoint, Difficulty Difficulty) : MenuStep(Line);

/// <summary><c>expect cutscene</c>: Play runs and the scripts hold her control (a cutscene, or input off).</summary>
public sealed record ExpectCutsceneStep(int Line) : MenuStep(Line);

/// <summary><c>expect slot N empty|ready|damaged</c>: the state of save slot N as the game holds it.</summary>
public sealed record ExpectSlotStep(int Line, int Slot, SlotState State) : MenuStep(Line);

/// <summary>
/// <c>play FILE until saved K</c>: the playthrough FILE (path relative to the step file) drives the story game until its
/// slot records save point K of the level it started in.
/// </summary>
public sealed record PlayStep(int Line, string PlaythroughFile, int UntilSaved) : MenuStep(Line);

/// <summary><c>pause</c>: the pause menu opens as the pad's Start would open it (also during a skippable span).</summary>
public sealed record PauseStep(int Line) : MenuStep(Line);

/// <summary><c>wait N</c>: N frames pass (one world tick each in a run at a fixed 60 ticks per frame).</summary>
public sealed record WaitStep(int Line, int Ticks) : MenuStep(Line);

/// <summary><c>restart</c>: every slot is dropped from memory and read again from the save root, and the main menu shows, as a fresh start would.</summary>
public sealed record RestartStep(int Line) : MenuStep(Line);

/// <summary>
/// The scripted menu run's step file (milestone 6, spec §4; the ruling "Scripted menu run"; <c>--menu-input=FILE</c>,
/// <c>scripts/menu-check.sh</c>): our own words, one step per line, <c>#</c> starts a comment. The steps drive the menus
/// by their item ids (the ids of <c>MainMenu</c>, <c>SlotScreen</c>, <c>NewGameScreen</c>, <c>LoadScreen</c>,
/// <c>PauseMenu</c>, <c>Confirm</c>…), play a level with a playthrough until a save point, and check the screens, the
/// focus, Continue, Play and the slots. Pure C# (no Godot types).
/// </summary>
public sealed class MenuScript
{
    private static readonly Regex ItemIdPattern = new("^[a-z0-9_.]+$", RegexOptions.CultureInvariant);

    private static readonly Dictionary<string, MenuCommand> Commands = new(StringComparer.Ordinal)
    {
        ["up"] = MenuCommand.Up, ["down"] = MenuCommand.Down, ["left"] = MenuCommand.Left, ["right"] = MenuCommand.Right,
        ["accept"] = MenuCommand.Accept, ["back"] = MenuCommand.Back, ["next_tab"] = MenuCommand.NextTab,
        ["previous_tab"] = MenuCommand.PreviousTab,
    };

    private readonly Dictionary<int, string> _text;

    private MenuScript(List<MenuStep> steps, Dictionary<int, string> text)
    {
        Steps = steps;
        _text = text;
    }

    public IReadOnlyList<MenuStep> Steps { get; }

    /// <summary>The step's line as written (without its comment): <c>line 7: choose slot0</c>.</summary>
    public string Describe(MenuStep step) => $"line {step.Line}: {_text.GetValueOrDefault(step.Line, step.GetType().Name)}";

    /// <summary>Parses a step file; a <see cref="FormatException"/> names the line and what is wrong with it.</summary>
    public static MenuScript Parse(string text)
    {
        var steps = new List<MenuStep>();
        var lines = new Dictionary<int, string>();
        string[] rows = text.Split('\n');
        for (int i = 0; i < rows.Length; i++)
        {
            int n = i + 1;
            string line = rows[i];
            int hash = line.IndexOf('#');
            if (hash >= 0) line = line[..hash];
            line = line.Trim();
            if (line.Length == 0) continue;
            string[] words = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            try
            {
                steps.Add(Step(n, words));
                lines[n] = string.Join(' ', words);
            }
            catch (FormatException ex)
            {
                throw new FormatException($"menu script line {n}: {ex.Message}");
            }
        }
        return new MenuScript(steps, lines);
    }

    private static MenuStep Step(int n, string[] words)
    {
        switch (words[0])
        {
            case "press":
                Count(words, 2, "press COMMAND");
                return Commands.TryGetValue(words[1], out var command)
                    ? new PressStep(n, command)
                    : throw new FormatException($"unknown command '{words[1]}' (known: {string.Join(", ", Commands.Keys)})");
            case "choose":
                Count(words, 2, "choose ITEM");
                return new ChooseStep(n, ItemId(words[1]));
            case "expect":
                return Expect(n, words);
            case "play":
                if (words.Length != 5 || words[2] != "until" || words[3] != "saved") throw new FormatException("expected 'play FILE until saved K'");
                return new PlayStep(n, words[1], SavePoint(words[4]));
            case "pause":
                Count(words, 1, "pause");
                return new PauseStep(n);
            case "wait":
                Count(words, 2, "wait FRAMES");
                return new WaitStep(n, Positive(words[1]));
            case "restart":
                Count(words, 1, "restart");
                return new RestartStep(n);
            default:
                throw new FormatException($"unknown step '{string.Join(' ', words)}'");
        }
    }

    private static MenuStep Expect(int n, string[] words)
    {
        string what = words.Length > 1 ? words[1] : "";
        switch (what)
        {
            case "screen":
                Count(words, 3, "expect screen NAME");
                return MenuScreenIds.TryParse(words[2], out var screen, out int tab)
                    ? new ExpectScreenStep(n, screen, tab)
                    : throw new FormatException($"unknown screen '{words[2]}'");
            case "focus":
                Count(words, 3, "expect focus ITEM");
                return new ExpectFocusStep(n, ItemId(words[2]));
            case "absent":
                Count(words, 3, "expect absent ITEM");
                return new ExpectAbsentStep(n, ItemId(words[2]));
            case "continue":
                Count(words, 5, "expect continue LEVEL POINT DIFFICULTY");
                return new ExpectContinueStep(n, Level(words[2]), SavePoint(words[3]), DifficultyOf(words[4]));
            case "play":
                Count(words, 5, "expect play LEVEL POINT DIFFICULTY");
                return new ExpectPlayStep(n, Level(words[2]), SavePoint(words[3]), DifficultyOf(words[4]));
            case "cutscene":
                Count(words, 2, "expect cutscene");
                return new ExpectCutsceneStep(n);
            case "slot":
                Count(words, 4, "expect slot N empty|ready|damaged");
                int slot = Int(words[2]);
                if (slot is < 1 or > SaveSlots.Count) throw new FormatException($"bad slot '{words[2]}' (1–{SaveSlots.Count})");
                return new ExpectSlotStep(n, slot, words[3] switch
                {
                    "empty" => SlotState.Empty,
                    "ready" => SlotState.Ready,
                    "damaged" => SlotState.Damaged,
                    _ => throw new FormatException($"unknown slot state '{words[3]}' (empty, ready, damaged)"),
                });
            default:
                throw new FormatException($"unknown expectation '{what}' (screen, focus, absent, continue, play, cutscene, slot)");
        }
    }

    /// <summary>Exactly <paramref name="count"/> words, as <paramref name="form"/> says.</summary>
    private static void Count(string[] words, int count, string form)
    {
        if (words.Length > count) throw new FormatException($"unexpected '{string.Join(' ', words.Skip(count))}' (expected '{form}')");
        if (words.Length < count) throw new FormatException($"expected '{form}'");
    }

    private static string ItemId(string word) =>
        ItemIdPattern.IsMatch(word) ? word : throw new FormatException($"bad item id '{word}' (lower-case letters, digits, '_' and '.')");

    private static int Int(string word) =>
        int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : -1;

    private static int Positive(string word) => Int(word) is > 0 and var value ? value : throw new FormatException($"bad number '{word}'");

    private static int Level(string word) => Int(word) is > 0 and var value ? value : throw new FormatException($"bad level '{word}'");

    private static int SavePoint(string word) => Int(word) is >= 0 and <= 9 and var value ? value : throw new FormatException($"bad save point '{word}' (0–9)");

    private static Difficulty DifficultyOf(string word) => word.ToLowerInvariant() switch
    {
        "easy" => Difficulty.Easy,
        "normal" => Difficulty.Normal,
        "hard" => Difficulty.Hard,
        _ => throw new FormatException($"unknown difficulty '{word}' (easy, normal, hard)"),
    };
}
```

- [ ] **Step 4: `--menu-input` starts on the main menu as a batch run**

In `game/src/ViewerArgs.cs`:

Replace
```csharp
/// (checks use a throw-away file); a batch run without it reads the user's settings but never writes them.
/// Pure C# (no Godot types) so the tests can compile it.
```
with
```csharp
/// (checks use a throw-away file); a batch run without it reads the user's settings but never writes them.
/// --menu-input=FILE (milestone 6 Task 11; unattended, starts on the main menu): our own step file (MenuScript) drives
/// the menus and Play; the run prints its menu line and exits 0 (every step passed) or 10 (scripts/menu-check.sh).
/// Pure C# (no Godot types) so the tests can compile it.
```

Replace
```csharp
    string? SaveRoot = null, int? Slot = null, bool UnlockAll = false, string? SettingsFile = null)
```
with
```csharp
    string? SaveRoot = null, int? Slot = null, bool UnlockAll = false, string? SettingsFile = null, string? MenuInput = null)
```

Replace
```csharp
                         || Playthrough is not null;
```
with
```csharp
                         || Playthrough is not null || MenuInput is not null;
```

Replace
```csharp
    /// The menus show at start: <c>--menu</c> is given, or nothing else starts the run (no <c>--dev</c>, <c>--level</c>,
    /// <c>--character</c>, <c>--print-levels</c> or batch flag).
    /// </summary>
    public bool ShowsMenu => Menu is not null || (!Dev && Level is null && Character is null && !PrintLevels && !Batch);
```
with
```csharp
    /// The menus show at start: <c>--menu</c> or <c>--menu-input</c> is given, or nothing else starts the run (no
    /// <c>--dev</c>, <c>--level</c>, <c>--character</c>, <c>--print-levels</c> or batch flag).
    /// </summary>
    public bool ShowsMenu => Menu is not null || MenuInput is not null || (!Dev && Level is null && Character is null && !PrintLevels && !Batch);
```

Replace
```csharp
        string? settingsFile = null;
```
with
```csharp
        string? settingsFile = null, menuInput = null;
```

After
```csharp
            else if (arg.StartsWith("--settings=", StringComparison.Ordinal) && arg.Length > "--settings=".Length)
                settingsFile = arg["--settings=".Length..];
```
insert:
```csharp
            else if (arg.StartsWith("--menu-input=", StringComparison.Ordinal) && arg.Length > "--menu-input=".Length)
                menuInput = arg["--menu-input=".Length..];
```

Replace
```csharp
            aiDebug, navGrid, language, menu, dev, difficulty, saveRoot, slot, unlockAll, settingsFile);
```
with
```csharp
            aiDebug, navGrid, language, menu, dev, difficulty, saveRoot, slot, unlockAll, settingsFile, menuInput);
```


In `game/src/Menus/Model/BootFlow.cs`:

Replace
```csharp
/// start directly as before (the checks never see a menu; <c>--menu</c> with <c>--level</c> opens that screen over
/// Play once it runs); otherwise <c>--menu</c> shows the menus, <c>--dev</c> the developer picker, and a plain start
/// the main menu.
```
with
```csharp
/// start directly as before (the checks never see a menu; <c>--menu</c> with <c>--level</c> opens that screen over
/// Play once it runs); otherwise <c>--menu</c> and <c>--menu-input</c> (the scripted menu run, a batch run) show the
/// menus, <c>--dev</c> the developer picker, and a plain start the main menu.
```

Replace
```csharp
        if (args.Menu is not null) return StartScreen.MainMenu;
```
with
```csharp
        if (args.Menu is not null || args.MenuInput is not null) return StartScreen.MainMenu;
```


- [ ] **Step 5: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~MenuScriptTests|FullyQualifiedName~ViewerArgsTests|FullyQualifiedName~BootFlowTests"`
Expected: PASS, 87 tests (MenuScriptTests 20; the boot-flow tests unchanged: no check script passes `--menu-input`).

- [ ] **Step 6: Main runs the steps**

In `game/src/Main.cs`:

Replace
```csharp
/// (both at Normal with a memory store, writing nothing), and each returns to its list.
/// </summary>
```
with
```csharp
/// (both at Normal with a memory store, writing nothing), and each returns to its list. Task 11: <c>--menu-input</c>
/// runs our own step file against the menus and Play (<see cref="MenuScript"/>, <c>scripts/menu-check.sh</c>).
/// </summary>
```

After
```csharp
    private const double PlaythroughTimeoutSeconds = 1800;
```
insert:
```csharp

    // --menu-input (milestone 6 Task 11): the scripted menu run, the step it is on, the steps passed, the frames the
    // current step has waited, the save point its play step waits for, and its failure.
    private MenuScript? _menuScript;
    private int _menuStep, _menuPassed, _menuFrames;
    private readonly Stopwatch _menuStepClock = new();
    private (int Level, int SavePoint, Playthrough Run)? _menuPlay;
    private string? _menuFailure;

    /// <summary>A menu run's step (but <c>play</c>, which has the playthrough's allowance) must be done within this many seconds.</summary>
    private const double MenuStepTimeoutSeconds = 120;

    /// <summary>A menu run's expectation must hold within this many frames (a screen comes a frame later), else the step fails.</summary>
    private const int MenuExpectFrames = 120;
```

Replace
```csharp
            else if (BootFlow.Choose(_args) == StartScreen.MainMenu) OpenMenuFromArgs();
```
with
```csharp
            else if (BootFlow.Choose(_args) == StartScreen.MainMenu)
            {
                OpenMenuFromArgs();
                if (_args.MenuInput is not null) BeginMenuRun();
            }
```

Replace
```csharp
    private void OnPlaythroughEnded()
    {
        var run = _playthrough!;
```
with
```csharp
    private void OnPlaythroughEnded()
    {
        if (_playthrough is null) return;   // a menu run's play step: it watches its playthrough itself
        var run = _playthrough;
```

Replace
```csharp
        double timeout = BatchTimeoutSeconds + (_args.ScriptCheck ?? 0) + (_args.Playthrough is null ? 0 : PlaythroughTimeoutSeconds);
```
with
```csharp
        double timeout = BatchTimeoutSeconds + (_args.ScriptCheck ?? 0) + (_args.Playthrough is null && _args.MenuInput is null ? 0 : PlaythroughTimeoutSeconds);
```

After
```csharp
        _session?.Tick(delta, _play.Active && !_play.Paused && !_loading.Visible);
```
insert:
```csharp
        if (_menuScript is not null) StepMenuRun();
```

Before
```csharp
    private async Task EnterCharactersAsync()
    {
```
insert:
```csharp
    /// <summary>
    /// <c>--menu-input=FILE</c> (milestone 6 Task 11; the ruling "Scripted menu run"): the step file is read, and its
    /// steps run from the main menu one per frame (<see cref="StepMenuRun"/>).
    /// </summary>
    private void BeginMenuRun()
    {
        try
        {
            _menuScript = MenuScript.Parse(File.ReadAllText(_args.MenuInput!));
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
        {
            Fail($"Bad --menu-input: {ex.Message}");
            return;
        }
        _menuStepClock.Restart();
        GD.Print($"menu run: {_menuScript.Steps.Count} steps from {_args.MenuInput}");
    }

    /// <summary>
    /// One frame of the menu run: while a level loads or waits for its floor every step waits; a step that is done is
    /// printed and the next one runs on the next frame; a step that fails, throws or is not done within
    /// <see cref="MenuStepTimeoutSeconds"/> ends the run (<see cref="ReportMenuRun"/>), as does the last step.
    /// </summary>
    private void StepMenuRun()
    {
        var script = _menuScript!;
        if (_menuFailure is not null || _menuStep >= script.Steps.Count) return;
        var step = script.Steps[_menuStep];
        bool done = false;
        string? failure = null;
        try
        {
            if (!_loading.Visible && !(_play.Active && _play.Player is null)) (done, failure) = RunMenuStep(step);
        }
        catch (Exception ex)
        {
            failure = ex.ToString();
        }
        if (!done && failure is null && step is not PlayStep && _menuStepClock.Elapsed.TotalSeconds > MenuStepTimeoutSeconds)
            failure = $"not done within {MenuStepTimeoutSeconds} s";
        if (failure is not null)
        {
            _menuFailure = $"{script.Describe(step)}: {failure}";
            ReportMenuRun();
            return;
        }
        if (!done) return;
        GD.Print($"menu step {script.Describe(step)}: ok");
        _menuPassed++;
        _menuStep++;
        _menuFrames = 0;
        _menuStepClock.Restart();
        if (_menuStep == script.Steps.Count) ReportMenuRun();
    }

    /// <summary>Runs or checks one step: (true, null) done, (false, null) not yet, (false, why) failed.</summary>
    private (bool Done, string? Failure) RunMenuStep(MenuStep step)
    {
        switch (step)
        {
            case PressStep press:
                if (!_menu.Open) return (false, "no menu is open");
                _menu.Command(press.Command);
                return (true, null);
            case ChooseStep choose:
                if (_menu.Top is not { } top || _menu.Navigator.Top?.Find(choose.ItemId) is not { } item)
                    return Expect(false, $"no item '{choose.ItemId}' on {MenuRunScreen()}");
                if (!item.Enabled) return Expect(false, $"'{choose.ItemId}' is disabled on {MenuRunScreen()}");
                _menu.Click(top, choose.ItemId);
                return (true, null);
            case ExpectScreenStep expected:
                return Expect(ScreenOf(_menu.Top) is { } shown && shown.Id == expected.Screen
                              && (shown.Id != MenuScreenId.Settings || shown.Tab == expected.Tab), $"the screen is {MenuRunScreen()}");
            case ExpectFocusStep expected:
                return Expect(_menu.Top?.IsFocused(expected.ItemId) == true, $"the focus is on '{_menu.Navigator.Top?.Focus}' of {MenuRunScreen()}");
            case ExpectAbsentStep expected:
                return Expect(_menu.Open && _menu.Navigator.Top?.Find(expected.ItemId) is null, $"'{expected.ItemId}' is on {MenuRunScreen()}");
            case ExpectContinueStep expected:
                return Expect(_data is not null && Slots.ContinueSlot(_data.LevelNumbers) is { Last: { } last } slot && last.Level == expected.Level
                              && last.SavePoint == expected.SavePoint && slot.Difficulty == expected.Difficulty, $"Continue is {MenuRunContinue()}");
            case ExpectPlayStep expected:
            {
                var world = _play.Level;
                return Expect(world is not null && _session is { Kind: PlayModeKind.Story } && world.Data.Number == expected.Level
                              && world.Options.SavePoint == expected.SavePoint && world.Options.Difficulty == expected.Difficulty,
                    world is null
                        ? "nothing is played"
                        : $"Play runs level {world.Data.Number} at save point {world.Options.SavePoint}, {world.Options.Difficulty} ({_session?.Kind})");
            }
            case ExpectCutsceneStep:
                return Expect(_play.Level is { } level && (level.Cutscene.InCutscene || !level.InputLock.InputEnabled),
                    _play.Level is null ? "nothing is played" : "her input is on and no cutscene runs");
            case ExpectSlotStep expected:
                return Expect(Slots[expected.Slot].State == expected.State, $"slot {expected.Slot} is {Slots[expected.Slot].State}");
            case PlayStep play:
                return MenuRunPlay(play);
            case PauseStep:
                if (_play.Active && !_menu.Open) OpenPauseMenu();   // as the pad's Start: PauseGate decides
                return Expect(_menu.Top is PauseMenu, $"the pause menu did not open ({_play.State with { Loading = _loading.Visible }})");
            case WaitStep wait:
                return (++_menuFrames >= wait.Ticks, null);
            case RestartStep:
                if (_play.Active) return (false, "Play runs (quit to the main menu first)");
                // As a fresh start: the slots in memory are dropped and read again from the save root.
                _slots = null;
                _slotFiles = null;
                GD.Print("menu run: restart: the slots are read again");
                ShowMainMenu();
                return (true, null);
            default:
                return (false, $"unknown step {step}");
        }
    }

    /// <summary>An expectation: met, or not yet (the next frame looks again), or failed after <see cref="MenuExpectFrames"/> frames.</summary>
    private (bool Done, string? Failure) Expect(bool met, string otherwise) =>
        met ? (true, null) : ++_menuFrames < MenuExpectFrames ? (false, null) : (false, otherwise);

    /// <summary>
    /// <c>play FILE until saved K</c>: the playthrough (its path relative to the step file) gives the player's input from
    /// now on, as <c>--playthrough</c> does, until the story game's slot records save point K of the level it started in;
    /// then it stops (she is left without input; the next step pauses). Its end before that fails the step.
    /// </summary>
    private (bool Done, string? Failure) MenuRunPlay(PlayStep step)
    {
        if (_menuPlay is not { } watch)
        {
            if (!_play.Active || _slotStore is null || _data is null) return (false, "no story game is played");
            string path = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(_args.MenuInput!))!, step.PlaythroughFile);
            var run = Playthrough.Parse(File.ReadAllText(path));
            run.DataSet = _data.Edition == DataEdition.AnniversaryEdition ? "ae" : "vanilla";
            _play.Playthrough = run;
            _menuPlay = (_levelNumber, step.UntilSaved, run);
            GD.Print($"menu run: {Path.GetFileName(path)} plays level {_levelNumber} until slot {_slotStore.Slot.Number} records save point {step.UntilSaved}");
            return (false, null);
        }
        if (_slotStore?.Slot.Last is { } last && last.Level == watch.Level && last.SavePoint == watch.SavePoint)
        {
            _play.Playthrough = null;
            _menuPlay = null;
            GD.Print($"menu run: slot {_slotStore.Slot.Number} recorded level {last.Level} save point {last.SavePoint} at tick {_play.Level?.Tick}");
            return (true, null);
        }
        if (watch.Run.Finished || watch.Run.Failed)
        {
            _menuPlay = null;
            return (false, $"the playthrough ended before save point {watch.SavePoint}: {watch.Run.Status}");
        }
        return (false, null);
    }

    /// <summary>A menu screen as its <see cref="MenuScreenIds"/> id (with the settings tab); null when no menu is open.</summary>
    private (MenuScreenId Id, int Tab)? ScreenOf(MenuScreen? screen) => screen switch
    {
        null => null,
        MainMenu => (MenuScreenId.Main, 0),
        NewGameScreen => (MenuScreenId.NewGame, 0),
        SlotScreen => (MenuScreenId.Slots, 0),
        LoadScreen => (MenuScreenId.Load, 0),
        MoviesScreen => (MenuScreenId.Movies, 0),
        TrainingScreen => (MenuScreenId.Training, 0),
        SettingsScreen => (MenuScreenId.Settings, _menu.Navigator.Top?.Tab ?? 0),
        PauseMenu => (MenuScreenId.Pause, 0),
        HelpScreen => (MenuScreenId.Help, 0),
        Confirm => (MenuScreenId.Confirm, 0),
        _ => (MenuScreenId.Test, 0),
    };

    private string MenuRunScreen() => ScreenOf(_menu.Top) is { } shown ? MenuScreenIds.Name(shown.Id, shown.Tab) : "no menu";

    /// <summary>What Continue starts: <c>slot=N level=L point=K difficulty=D</c>, or dashes when there is nothing to continue.</summary>
    private string MenuRunContinue() => _data is not null && Slots.ContinueSlot(_data.LevelNumbers) is { Last: { } last } slot
        ? $"slot={slot.Number} level={last.Level} point={last.SavePoint} difficulty={SlotJson.Name(slot.Difficulty)}"
        : "slot=- level=- point=- difficulty=-";

    /// <summary>Prints the menu run's line (and its failure) and quits: 0 every step passed, 10 a step failed.</summary>
    private void ReportMenuRun()
    {
        string set = _data?.Edition == DataEdition.AnniversaryEdition ? "ae" : "vanilla";
        GD.Print($"menu {Path.GetFileNameWithoutExtension(_args.MenuInput!)} {set}: steps {_menuPassed}/{_menuScript!.Steps.Count} {MenuRunContinue()}");
        if (_menuFailure is not null) GD.Print($"menu run failed: {_menuFailure}");
        GetTree().Quit(_menuFailure is null ? 0 : 10);
    }
```


- [ ] **Step 7: Our step files and the check**

Create `scripts/menu-runs/new-game-continue.txt`:
```
# New Game, the first save point, Quit to main menu, Continue (milestone 6 spec Done-when 1 and §4): our own step file
# for scripts/menu-check.sh (the step language is documented on OniNextgen.Game.Menus.MenuScript). A new game on Hard in
# slot 1 plays level 1 with the playthrough route until the slot records save point 2 (the first the route reaches,
# after the swing cutscene), quits from the pause menu, and after a fresh start (the slots read again from the save
# root) Continue starts level 1 at save point 2 on Hard.
expect screen main
expect focus new_game                  # a fresh save root: nothing to continue
choose new_game
expect screen slots
choose slot0
expect screen new-game
expect focus normal
choose hard
play ../playthroughs/level1.txt until saved 2
pause
expect screen pause
expect focus resume
choose quit
expect focus no                        # "Quit to the main menu?" asks first, No focused
choose yes
expect screen main
expect focus continue
restart
expect continue 1 2 hard
expect focus continue
choose continue
expect play 1 2 hard
```

Create `scripts/menu-runs/quit-in-cutscene.txt`:
```
# Quit to the main menu during level 1's opening (Review Focus 3): the pause menu opens over the opening as the pad's
# Start opens it, Quit stops Play and writes nothing, and after a fresh start Continue is still level 1's start on Easy,
# New Game's own record of the slot.
choose new_game
choose slot0
choose easy
wait 120                               # the opening: her input is off from tick 1 to 1309
expect cutscene
pause
expect screen pause
choose quit
expect focus no
choose yes
expect screen main
restart
expect slot 1 ready
expect slot 2 empty
expect continue 1 0 easy
```

Create `scripts/menu-runs/load-and-delete.txt`:
```
# Two slots, Load and Delete (spec Done-when 2 and 3): slot 1 on Normal and slot 2 on Hard each hold level 1's start;
# Load lists only what slot 1 reached; deleting slot 2 asks first; after a fresh start slot 2 is empty, Continue is
# slot 1's and Load starts its level.
choose new_game
choose slot0
choose normal
wait 60
pause
choose quit
choose yes
choose new_game
expect screen slots
choose slot1
expect focus normal
choose hard
wait 60
pause
choose quit
choose yes
expect continue 1 0 hard               # slot 2 was written last
choose load
expect screen slots
choose slot0
expect screen load
expect focus entry0                    # level 1, the only level slot 1 reached
expect absent entry1
choose entry0
expect focus entry0                    # its start, the only save point
expect absent entry1
press back
press back
expect screen slots
choose delete2
expect focus no                        # "Delete this slot?" asks first
choose yes
expect slot 2 empty
press back
expect screen main
restart
expect slot 1 ready
expect slot 2 empty
expect continue 1 0 normal
choose load
choose slot0
choose entry0
choose entry0
expect play 1 0 normal
```

Create `scripts/menu-check.sh` and make it executable (`chmod +x scripts/menu-check.sh`):
```bash
#!/usr/bin/env bash
# Menu check (milestone 6 spec §4, Task 11). Each of our own step files in scripts/menu-runs/ (the step language is
# documented on OniNextgen.Game.Menus.MenuScript) drives the game from its main menu with --menu-input in each data set,
# with a fresh throw-away save root and settings file (the player's saves and settings are never read or written): New
# Game, a save point reached by the playthrough route, Quit to main menu and Continue; a quit during level 1's opening;
# Load and Delete over two slots. One line per run and set: "menu RUN SET: steps S/S slot=N level=L point=K
# difficulty=D" (the slot Continue would start at the end). Pass: exit 0 (every run's every step passed: Godot exits 0,
# never 10) and no exception or ERROR line. MENU_HEADLESS=1 runs headless (about 3 min); otherwise windowed (the mouse is
# never captured), both at a fixed 60 ticks per frame. A run that Godot aborts (exit 134) after printing its line is
# retried once (as playthrough-check.sh does). Works with macOS's bash 3.2.
set -euo pipefail
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
: "${ONI_DATA_AE:?set ONI_DATA_AE}"
: "${ONI_DATA_VANILLA:?set ONI_DATA_VANILLA}"
root="$(cd "$(dirname "$0")/.." && pwd)"
status=0
display=()
[ "${MENU_HEADLESS:-0}" = "1" ] && display=(--headless)

# attempt FOLDER RUN: one Godot run with a fresh save root and settings file; sets out, code and line.
attempt() {
  local saves
  saves="$(mktemp -d)"
  code=0
  out="$(ONI_DATA="$1" "$GODOT" ${display[@]+"${display[@]}"} --fixed-fps 60 --path "$root/game" -- --menu-input="$2" \
    --save-root="$saves" --settings="$saves/settings.cfg" 2>&1)" || code=$?
  rm -rf "$saves"
  line="$(echo "$out" | grep -E '^menu [a-z0-9-]+ (ae|vanilla): ' | tail -1 || true)"
}

for run in "$root"/scripts/menu-runs/*.txt; do
  name="$(basename "$run" .txt)"
  for set in AE VANILLA; do
    var="ONI_DATA_$set"
    folder="${!var}"
    note=""
    attempt "$folder" "$run"
    if [ "$code" -eq 134 ] && [ -n "$line" ]; then
      echo "[$set] Godot aborted (exit 134) after the menu line, retrying once"
      note=" (after a retry)"
      attempt "$folder" "$run"
    fi
    errors="$(echo "$out" | grep -E '^(ERROR|SCRIPT ERROR|USER ERROR)|Exception|^menu run failed' | head -5 || true)"
    if [ "$code" -eq 0 ] && [ -n "$line" ] && [ -z "$errors" ]; then
      echo "[$set] $line$note"
    else
      echo "[$set] menu $name FAILED (exit $code)$note $line"
      [ -n "$errors" ] && echo "$errors"
      [ -z "$line" ] && echo "$out" | tail -20
      status=1
    fi
  done
done
exit $status
```

In `README.md`, after the `scripts/ai-check.sh` entry of "## Scripts" (its last line is
`` `AI_HEADLESS=1` runs headless (about 35 s); windowed takes about 2 min per run.``), add:
```markdown
- `scripts/menu-check.sh`: each of our own step files in `scripts/menu-runs/` (`new-game-continue.txt`,
  `quit-in-cutscene.txt`, `load-and-delete.txt`; the step language is documented on `MenuScript`) drives the game from
  its main menu with `--menu-input` in both data sets, each run with a fresh throw-away save root and settings file: New
  Game on Hard, the playthrough route to the first save point (2), Quit to main menu, a fresh start and Continue at
  save point 2 on Hard; a quit during level 1's opening that writes nothing; Load and Delete over two slots. One line
  per run and set (6: `menu RUN SET: steps S/S slot=N level=L point=K difficulty=D`); it fails on any step that does not
  pass, an exception or an ERROR line. `MENU_HEADLESS=1` runs headless (about 2 min); windowed it never captures
  the mouse.
```

- [ ] **Step 8: Build, run the whole suite and every check**

Run: `dotnet build game/OniNextgen.Game.csproj`, then `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`
Expected: the game builds with 0 errors and 0 warnings; 1619 passed and 218 skipped without the data
(1837 tests: 21 new); 1837 passed and none skipped with it.

Run: walk, duel, range, script, playthrough and ai checks headless (as in Task 1, Step 10).
Expected: each exits 0 with the same lines as after Task 10 (no check passes `--menu-input`).

- [ ] **Step 9: The menu check, headless, with the user folder compared**

```bash
USERDIR="$HOME/Library/Application Support/Godot/app_userdata/oni-nextgen"   # Linux: ~/.local/share/godot/app_userdata/oni-nextgen
userstate() { ls -1 "$USERDIR"; find "$USERDIR" -type f -not -path "*/logs/*" -not -path "*/shader_cache/*" -exec shasum {} +; }
BEFORE="$(mktemp)"; userstate > "$BEFORE" 2>&1
time MENU_HEADLESS=1 bash scripts/menu-check.sh; echo "exit $?"
userstate 2>&1 | diff - "$BEFORE" && echo user-folder-untouched
```
Expected, measured:
```
[AE] menu load-and-delete ae: steps 44/44 slot=1 level=1 point=0 difficulty=normal
[VANILLA] menu load-and-delete vanilla: steps 44/44 slot=1 level=1 point=0 difficulty=normal
[AE] menu new-game-continue ae: steps 22/22 slot=1 level=1 point=2 difficulty=hard
[VANILLA] menu new-game-continue vanilla: steps 22/22 slot=1 level=1 point=2 difficulty=hard
[AE] menu quit-in-cutscene ae: steps 15/15 slot=1 level=1 point=0 difficulty=easy
[VANILLA] menu quit-in-cutscene vanilla: steps 15/15 slot=1 level=1 point=0 difficulty=easy
real	1m50s (about)
exit 0
user-folder-untouched
```
To see a run's steps: `ONI_DATA="$ONI_DATA_AE" godot-mono --headless --fixed-fps 60 --path game --
--menu-input="$PWD/scripts/menu-runs/new-game-continue.txt" --save-root="$(mktemp -d)" --settings="$(mktemp -d)/s.cfg" | grep -E '^menu'`
(measured, AE):
```
menu run: 22 steps from <repo>/scripts/menu-runs/new-game-continue.txt
menu step line 6: expect screen main: ok
menu step line 7: expect focus new_game: ok
menu step line 8: choose new_game: ok
menu step line 9: expect screen slots: ok
menu step line 10: choose slot0: ok
menu step line 11: expect screen new-game: ok
menu step line 12: expect focus normal: ok
menu step line 13: choose hard: ok
menu run: level1.txt plays level 1 until slot 1 records save point 2
menu run: slot 1 recorded level 1 save point 2 at tick 28145
menu step line 14: play ../playthroughs/level1.txt until saved 2: ok
menu step line 15: pause: ok
menu step line 16: expect screen pause: ok
menu step line 17: expect focus resume: ok
menu step line 18: choose quit: ok
menu step line 19: expect focus no: ok
menu step line 20: choose yes: ok
menu step line 21: expect screen main: ok
menu step line 22: expect focus continue: ok
menu run: restart: the slots are read again
menu step line 23: restart: ok
menu step line 24: expect continue 1 2 hard: ok
menu step line 25: expect focus continue: ok
menu step line 26: choose continue: ok
menu step line 27: expect play 1 2 hard: ok
menu new-game-continue ae: steps 22/22 slot=1 level=1 point=2 difficulty=hard
```

- [ ] **Step 10: A failing step fails the run**

```bash
BAD="$(mktemp -d)"
printf 'choose new_game\nchoose slot0\nchoose hard\nwait 10\npause\nchoose quit\nchoose yes\nexpect continue 1 5 hard\n' > "$BAD/bad.txt"
ONI_DATA="$ONI_DATA_AE" godot-mono --headless --fixed-fps 60 --path game -- --menu-input="$BAD/bad.txt" \
  --save-root="$BAD" --settings="$BAD/s.cfg" 2>&1 | grep -E '^menu (bad|run failed)'; echo "exit ${PIPESTATUS[0]}"
printf 'choose new_game\nchoose settings\n' > "$BAD/bad2.txt"
ONI_DATA="$ONI_DATA_AE" godot-mono --headless --fixed-fps 60 --path game -- --menu-input="$BAD/bad2.txt" \
  --save-root="$BAD" --settings="$BAD/s.cfg" 2>&1 | grep -E '^menu (bad2|run failed)'; echo "exit ${PIPESTATUS[0]}"
printf 'choose new_game\nfly away\n' > "$BAD/bad3.txt"
ONI_DATA="$ONI_DATA_AE" godot-mono --headless --fixed-fps 60 --path game -- --menu-input="$BAD/bad3.txt" 2>&1 \
  | grep -E 'menu-input'; echo "exit ${PIPESTATUS[0]}"
```
Expected, measured:
```
menu bad ae: steps 7/8 slot=1 level=1 point=0 difficulty=hard
menu run failed: line 8: expect continue 1 5 hard: Continue is slot=1 level=1 point=0 difficulty=hard
exit 10
menu bad2 ae: steps 1/2 slot=1 level=1 point=0 difficulty=hard
menu run failed: line 2: choose settings: no item 'settings' on slots
exit 10
ERROR: Bad --menu-input: menu script line 2: unknown step 'fly away'
exit 2
```
(the first: Continue is the new Hard game at level 1's start, not save point 5, after 120 frames; the second: the slot
list has no `settings` item; the third: a bad step file is refused before anything runs, exit 2 as every bad batch
argument.)

- [ ] **Step 11: The menu check, windowed**

Run: `bash scripts/menu-check.sh` (windows open and close; the mouse is never captured)
Expected: the same six lines as Step 9, exit 0, in about 7½ min.

- [ ] **Step 12: Commit**

```bash
chmod +x scripts/menu-check.sh
git add game/src/Menus/Model/MenuScript.cs game/src/Menus/Model/BootFlow.cs game/src/ViewerArgs.cs game/src/Main.cs \
  scripts/menu-check.sh scripts/menu-runs/new-game-continue.txt scripts/menu-runs/quit-in-cutscene.txt \
  scripts/menu-runs/load-and-delete.txt README.md tests/OniNextgen.Formats.Tests/Menus/MenuScriptTests.cs \
  tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs
git commit -m "Scripted menu run: --menu-input step files, New Game to Continue, quit in a cutscene, Load and Delete; menu-check.sh" \
  -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 12: Every screen at four window shapes, the HUD skin seam, FPS

Every menu screen photographed at 1280×720, 1920×1080, 1024×768 (4:3) and 2560×1080 (21:9) in English and Russian
(ruling "Screenshots at four shapes"), the fixes the pictures called for, the `UiSkin.Hud` seam every HUD font goes
through (ruling "The HUD's skin seam"), and the frame rate in Play started from the menus (spec Done-when 7).

Measured and ruled while building this task (recorded in the Rulings):
- **The pictures.** `scripts/menu-shots.sh` takes 16 screens × 4 shapes × 2 languages = 128 pictures in about 3½ min
  (vanilla, M1 Max): the 15 `--menu` names (each settings tab), the pause menu over level 1, the **loading screen**
  (a new `--menu=loading`: `MenuScreenId.Loading`, the screen with "Loading level 1…" and its bar at 60 %; a level
  load shows it for about a second only) and the death screen (`--exec=0:lose`). Each run gets a throw-away settings
  file and a prepared save root: slot 1 a game at level 4 on Hard (levels 1–4 reached, save points 0, 2 and 5 of
  level 1), slot 2 a truncated (damaged) file, slot 3 empty, so the slot list, Load, Movies (prologue + four
  openings), Training (four levels), the main menu's Continue line and `confirm-delete` all show real content.
  **No clamp:** on this Mac (3456 × 2234 Retina) every window, 2560×1080 included, gave a PNG of exactly its size; the
  2240×960 fallback is in the script but was not needed.
- **What the pictures showed** (all 128 looked at): everything inside the safe area, centred, the background filling
  the 4:3 and 21:9 margins, the focus marker on every screen, PT Sans sharp at every size, no original art or text in a
  menu (the death and pause screens show the level and its HUD behind them, as Play does). Two faults, both fixed:
  the Russian "Скорость камеры с геймпада" (Controls tab) ran into its slider at every shape (now «Камера с геймпада»),
  and a setting row's label could in general run into its value: `MenuWidget.DrawRow` now shrinks a label to the
  space left of the value box (`UiSkin.FitSize`; no label shipped today needs it after the string fix). Left as they
  are, judged acceptable: the Russian controls page's pad names («Крестовина вправо») shrink to fit their 120-pixel
  column (about 13 instead of 16 virtual pixels; 10 window pixels at 1024×768, still legible); a batch death screen
  has only Retry and Restart (its third button, Quit to main menu, exists only in a game from the menus — Task 3).
- **The seam.** `UiSkin.Hud` (`IHudFonts`, default `OriginalHudFonts` → `UiFonts.At`) is used by every HUD font
  lookup: `HudLayer` (messages, subtitles, the help labels), `HudDials` (ammo numbers, LSI, timer, labels),
  **`HudMarks`** (5b-1's awareness marks and the objective distance: not in the skeleton's list) and the text consoles
  (`TextConsoleScreen` and **`OniTextLayout`**, which lays out their paragraphs). `WeaponHud.cs` looks up no font (it
  draws textures only) and is not modified. The debug tools (`AiDebugOverlay`, `CharacterLabels`, `ScriptConsole`)
  keep `UiFonts.Default`: they are not HUD. `HudSeamTests` pins that nothing outside `UiFonts.cs`/`UiSkin.cs` calls
  `UiFonts.At`. HUD pictures before and after the seam (AE level 1 at 1920×1080 with the help shown; AE with the
  bitmap font at 1280×720; vanilla 1024×768 mirrored; `--fixed-fps 60 --settle=120`) are **pixel-identical** (0
  differing pixels; two runs before the change were identical too, so the comparison is exact).
- **FPS from the menus.** A scripted menu run measures it: a new step **`expect fps MINIMUM`** (`ExpectFpsStep`)
  judges Godot's frame rate at once (not retried; a headless run passes it, having none). Windowed, without
  `--fixed-fps`, after `wait 300` frames: level 1 started by New Game 120/119 FPS (AE/vanilla), again after the pause
  menu and two settings tabs were opened and closed 119/120, level 2 started by Load (`--unlock-all`) 119/120. The
  menu canvas is hidden and not processing while Play runs (`MenuCanvas`: `Visible` and `ProcessMode` follow `Open`,
  since Task 2).

**Files:**
- Create: `scripts/menu-shots.sh`, `tests/OniNextgen.Formats.Tests/Menus/HudSeamTests.cs`
- Modify: `game/src/Menus/UiSkin.cs` (`IHudFonts`, `OriginalHudFonts`, `UiSkin.Hud`), `game/src/HudLayer.cs`, `game/src/HudDials.cs`, `game/src/HudMarks.cs`, `game/src/TextConsoleScreen.cs`, `game/src/OniTextLayout.cs` (font lookups through `UiSkin.Hud`), `game/src/Menus/Widgets.cs` (a row's label fits), `game/src/Menus/Model/MenuScreenIds.cs` (`Loading`), `game/src/Menus/Model/MenuScript.cs` (`expect fps`), `game/src/Main.cs` (`--menu=loading`, the `expect fps` step), `game/text/strings.tsv` (shorter Russian `controls.pad_sensitivity`)
- Not modified: `game/src/WeaponHud.cs` (no font lookups)
- Test (modify): `tests/OniNextgen.Formats.Tests/Menus/MenuScreenIdTests.cs`, `tests/OniNextgen.Formats.Tests/Menus/MenuScriptTests.cs`

**Interfaces:**
- Consumes: `MenuScreenIds` (`TryParse`, `Name`, `SettingsTabs`), Main's `OpenMenuFromArgs` (every `--menu` name since Task 10: `confirm-delete` asks to delete slot 1 of the slot list, `load` opens the Continue slot's level list, `movies`/`training` read the slots of `--save-root`), `--screenshot`, `--settle`, `--exec=0:lose`, `--language`, `--settings`, `--save-root`, Godot's `--resolution`; `LoadingScreen.Begin/Report`, `Strings.Format("loading.level", …)`, `MenuCanvas.CloseAll`; `UiFonts.At`, `UiFont`; `UiSkin.FitSize`, `MenuWidget.ValueBox`; Task 11's `MenuScript`, `RunMenuStep`, `Expect`, the step file format (`wait N` counts frames).
- Produces:
  - `interface IHudFonts { UiFont Get(int size, bool bold, float scale); }`; `sealed class OriginalHudFonts : IHudFonts` (forwards to `UiFonts.At`); `static IHudFonts UiSkin.Hud { get; set; }` (default `OriginalHudFonts`), all in `game/src/Menus/UiSkin.cs`, namespace `OniNextgen.Game.Menus`.
  - `MenuScreenId.Loading` (`--menu=loading`: the loading screen, "Loading level 1…", the bar at 60 %).
  - Pure: `sealed record ExpectFpsStep(int Line, int Minimum) : MenuStep` (`expect fps MINIMUM`).
  - `scripts/menu-shots.sh`: `ALL_SCREENS` (every `--menu` name, `pause`, `death`) × `1280x720 1920x1080 1024x768 2560x1080` × `en ru` into `$SHOTS/<screen>-<w>x<h>-<lang>.png` (`SHOTS` default `~/dev/oni-legal-data/screenshots/m6`); `MENU_SHOTS_SET=AE|VANILLA` (default VANILLA), `SCREENS`, `SHAPES`, `LANGS` narrow it; a 2560×1080 picture of another size is redone at 2240×960 and reported (`clamped: …`); prints `menu-shots SET: N pictures in DIR`; exit 0 when every picture exists with its size, else 1.

- [ ] **Step 1: Write the failing tests**

In `tests/OniNextgen.Formats.Tests/Menus/MenuScreenIdTests.cs`, add to the `using`s at the top (before
`using OniNextgen.Game.Menus;`):
```csharp
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
```
and after `Unknown_name_is_rejected` (the class's last member) add:
```csharp

    [Fact]
    public void Every_screen_id_has_a_menu_name_used_by_the_shots_script()
    {
        // scripts/menu-shots.sh photographs every --menu name (each settings tab) and the death screen; a new screen id
        // without a picture fails here.
        string script = File.ReadAllText(RepoPath("scripts", "menu-shots.sh"));
        var match = Regex.Match(script, "^ALL_SCREENS=\"([a-z -]+)\"$", RegexOptions.Multiline);
        Assert.True(match.Success, "menu-shots.sh has no ALL_SCREENS=\"…\" line");
        var listed = match.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var names = new List<string> { "death" };
        foreach (var id in Enum.GetValues<MenuScreenId>())
            if (id == MenuScreenId.Settings)
                names.AddRange(MenuScreenIds.SettingsTabs.Select((_, tab) => MenuScreenIds.Name(id, tab)));
            else names.Add(MenuScreenIds.Name(id));
        Assert.Equal(Array.Empty<string>(), names.Where(n => !listed.Contains(n)).ToArray());   // a screen without a picture
        Assert.Equal(Array.Empty<string>(), listed.Where(n => !names.Contains(n)).ToArray());   // a picture of no screen
        Assert.Equal("loading", MenuScreenIds.Name(MenuScreenId.Loading));
    }

    private static string RepoPath(params string[] parts) =>
        Path.GetFullPath(Path.Combine(new[] { Here(), "..", "..", ".." }.Concat(parts).ToArray()));

    private static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
```
(`Every_screen_name_round_trips` already walks every `MenuScreenId`, so it covers `Loading` too.)

In `tests/OniNextgen.Formats.Tests/Menus/MenuScriptTests.cs`, after `Expect_continue_parses_the_difficulty_name` (the
class's last member) add:
```csharp

    [Fact]
    public void Expect_fps_parses_its_minimum()
    {
        // Task 12: the frame rate judged where the step stands (with a window; a headless run has none to judge).
        Assert.Equal(new ExpectFpsStep(1, 60), MenuScript.Parse("expect fps 60").Steps[0]);
        Assert.Equal("line 2: expect fps 60", MenuScript.Parse("wait 300\nexpect fps 60   # level 1").Describe(new ExpectFpsStep(2, 60)));
        Assert.Contains("bad number '0'", Assert.Throws<FormatException>(() => MenuScript.Parse("expect fps 0")).Message);
        Assert.Contains("expected 'expect fps MINIMUM'", Assert.Throws<FormatException>(() => MenuScript.Parse("expect fps")).Message);
    }
```

Create `tests/OniNextgen.Formats.Tests/Menus/HudSeamTests.cs`:
```csharp
using System.Runtime.CompilerServices;

namespace OniNextgen.Formats.Tests.Menus;

/// <summary>
/// The HUD's skin seam (the ruling "The HUD's skin seam"): the HUD, its dials and marks, the text consoles and their
/// layout ask <c>UiSkin.Hud</c> for fonts, never <c>UiFonts.At</c> directly, so the asset milestone swaps one object.
/// </summary>
public class HudSeamTests
{
    [Fact]
    public void Hud_fonts_come_only_through_the_skin_seam()
    {
        string src = RepoPath("game", "src");
        var direct = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(f) is not ("UiFonts.cs" or "UiSkin.cs"))
            .SelectMany(f => File.ReadLines(f).Select((line, i) => (File: Path.GetRelativePath(src, f), Line: i + 1, Text: line)))
            .Where(l => l.Text.Contains("UiFonts.At(", StringComparison.Ordinal) && !l.Text.TrimStart().StartsWith("///", StringComparison.Ordinal))
            .Select(l => $"{l.File}:{l.Line}")
            .ToArray();
        Assert.Equal(Array.Empty<string>(), direct);
        foreach (var file in new[] { "HudLayer.cs", "HudDials.cs", "HudMarks.cs", "TextConsoleScreen.cs", "OniTextLayout.cs" })
            Assert.Contains("UiSkin.Hud.Get(", File.ReadAllText(Path.Combine(src, file)));
    }

    private static string RepoPath(params string[] parts) =>
        Path.GetFullPath(Path.Combine(new[] { Here(), "..", "..", ".." }.Concat(parts).ToArray()));

    private static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "MenuScreenIdTests|MenuScriptTests|HudSeamTests"`
Expected: the build fails: `'MenuScreenId' does not contain a definition for 'Loading'` and `The type or namespace
name 'ExpectFpsStep' could not be found`. (With those two in place and the HUD files not yet changed,
`Hud_fonts_come_only_through_the_skin_seam` fails listing `HudLayer.cs:242`, `HudLayer.cs:256`, `HudLayer.cs:285`,
`OniTextLayout.cs:47`, `HudMarks.cs:70`, …; `Every_screen_id_…` fails with `Could not find file …/scripts/menu-shots.sh`.)

- [ ] **Step 3: The loading screen as a menu name, and `expect fps`**

In `game/src/Menus/Model/MenuScreenIds.cs`, replace the enum line and the class comment's last line, and add a name each
way:
```csharp
public enum MenuScreenId { Main, NewGame, Slots, Load, Movies, Training, Settings, Pause, Help, Confirm, Test, Loading }
```
```csharp
/// tab), <c>pause</c>, <c>help</c>, <c>confirm-delete</c>, <c>test</c> (every widget) and <c>loading</c> (the loading
/// screen with a fixed line and bar; milestone 6 Task 12, for <c>scripts/menu-shots.sh</c>). Pure C# (no Godot types).
```
(the replaced line was `` /// tab), <c>pause</c>, <c>help</c>, <c>confirm-delete</c> and <c>test</c> (every widget). Pure C# (no Godot types). ``).
In `TryParse`, after `            "test" => (true, MenuScreenId.Test),` add:
```csharp
            "loading" => (true, MenuScreenId.Loading),
```
In `Name`, after `        MenuScreenId.Confirm => "confirm-delete",` add:
```csharp
        MenuScreenId.Loading => "loading",
```

In `game/src/Menus/Model/MenuScript.cs`, before the comment of `PlayStep` (the line
`` /// <c>play FILE until saved K</c>: the playthrough FILE (path relative to the step file) drives the story game until its ``
and the `/// <summary>` above it) add:
```csharp
/// <summary>
/// <c>expect fps MINIMUM</c>: the frame rate (Godot's, over the last second) is at least MINIMUM now; judged only with a
/// window (a headless run has no frame rate to judge and passes it). Not retried. Milestone 6 Task 12.
/// </summary>
public sealed record ExpectFpsStep(int Line, int Minimum) : MenuStep(Line);

```
and in `Expect`, replace the `default:` case:
```csharp
            case "fps":
                Count(words, 3, "expect fps MINIMUM");
                return new ExpectFpsStep(n, Positive(words[2]));
            default:
                throw new FormatException($"unknown expectation '{what}' (screen, focus, absent, continue, play, cutscene, slot, fps)");
```
(the old message ended `…, cutscene, slot)`).

In `game/src/Main.cs`, `OpenMenuFromArgs`: after the `case MenuScreenId.Pause:` case (its `break;` after
`GD.PushWarning("--menu=pause needs --level=N --play");`) add:
```csharp
            case MenuScreenId.Loading:
                // The loading screen as a level load shows it, with its bar part way (scripts/menu-shots.sh).
                _loading.Begin(Strings.Format("loading.level", 1));
                _loading.Report(0.6f);
                _menu.CloseAll();
                break;
```
(the loading screen begins before the menu closes, so `OnMenuClosed` does not show the developer picker.) In
`RunMenuStep`, before `            case PlayStep play:` add:
```csharp
            case ExpectFpsStep expected:
            {
                // Judged at once (not retried): Godot's frame rate over the last second; a headless run has none.
                if (DisplayServer.GetName() == "headless") return (true, null);
                double fps = Engine.GetFramesPerSecond();
                GD.Print($"menu run: {fps:0} FPS");
                return fps >= expected.Minimum ? (true, null) : (false, $"fps {fps:0} below {expected.Minimum}");
            }
```

- [ ] **Step 4: The HUD's skin seam**

In `game/src/Menus/UiSkin.cs`, after the `Bold` property (`public static Font Bold => _bold ??= LoadFont(BoldPath, bold: true);`)
add:
```csharp

    /// <summary>
    /// The HUD's fonts (the ruling "The HUD's skin seam"): the one place the HUD, its dials and marks, the text consoles
    /// and their paragraph layout get a font from. The default, <see cref="OriginalHudFonts"/>, keeps today's
    /// original-style Tahoma (<see cref="UiFonts"/>); the asset milestone swaps it for our own.
    /// </summary>
    public static IHudFonts Hud { get; set; } = new OriginalHudFonts();
```
and at the end of the file, after the class's closing brace:
```csharp

/// <summary>Where the HUD gets its fonts (<see cref="UiSkin.Hud"/>): original point <paramref name="size"/> at <paramref name="scale"/> screen pixels per original pixel.</summary>
public interface IHudFonts
{
    UiFont Get(int size, bool bold, float scale);
}

/// <summary>Today's HUD fonts: the original's Tahoma design, system or decoded bitmap (<see cref="UiFonts.At"/>), until the asset milestone.</summary>
public sealed class OriginalHudFonts : IHudFonts
{
    public UiFont Get(int size, bool bold, float scale) => UiFonts.At(size, bold, scale);
}
```

In each of `game/src/HudLayer.cs`, `game/src/HudDials.cs`, `game/src/HudMarks.cs`, `game/src/TextConsoleScreen.cs` and
`game/src/OniTextLayout.cs`, add after `using Godot;`:
```csharp
using OniNextgen.Game.Menus;
```
and replace every `UiFonts.At(` with `UiSkin.Hud.Get(` (arguments unchanged): HudLayer 3 (the message font
`var text = …`, the subtitle font in `var subtitles = …`, the help-label font `var font = UiFonts.At(10, true, …)`),
HudDials 7 (`big`, `small`, `spareFont`, the 7-point bold `font`, `lsi`, `timerFont`, the 7-point plain `font`),
HudMarks 2 (the awareness font and the distance font), TextConsoleScreen 2 (`font`, `small`), OniTextLayout 1 (`font`).
For example in HudDials:
```csharp
        var big = UiSkin.Hud.Get(27, true, s);
        var small = UiSkin.Hud.Get(11, true, s);
        var spareFont = UiSkin.Hud.Get(13, true, s);
```
In `OniTextLayout.cs` the class comment's `(<see cref="UiFonts.At"/>)` becomes `(<see cref="UiSkin.Hud"/>)`.
Check: `grep -rn "UiFonts.At(" game/src | grep -v -e UiFonts.cs -e UiSkin.cs -e "///"` prints nothing.

- [ ] **Step 5: A row's label never runs into its value**

In `game/src/Menus/Widgets.cs`, `MenuWidget.DrawRow`, replace
`        UiSkin.DrawTextIn(this, rect, label, UiSkin.FontSize(18, S), color, HorizontalAlignment.Left, bold: true, pad: 16 * S);`
with:
```csharp
        // The label never runs into the value (milestone 6 Task 12: the four-shape screenshots): it shrinks to the space
        // left of the value box.
        int size = UiSkin.FitSize(label, UiSkin.FontSize(18, S), ValueBox.Position.X - 24 * S, bold: true);
        UiSkin.DrawTextIn(this, rect, label, size, color, HorizontalAlignment.Left, bold: true, pad: 16 * S);
```
In `game/text/strings.tsv`, the row `controls.pad_sensitivity` becomes (tab-separated):
```
controls.pad_sensitivity	Gamepad camera speed	Камера с геймпада
```
(it was «Скорость камеры с геймпада», which ran into the slider in the half-width Controls row at every shape.)

- [ ] **Step 6: The screenshot script**

Create `scripts/menu-shots.sh` and `chmod +x` it:
```bash
#!/usr/bin/env bash
# Milestone 6: every menu screen photographed at the four window shapes of the spec (1280x720, 1920x1080, 1024x768 4:3,
# 2560x1080 21:9) in English and Russian, with the game's own --screenshot flag (never a desktop capture) into
# $SHOTS/<screen>-<w>x<h>-<lang>.png (default ~/dev/oni-legal-data/screenshots/m6; never the repository). The screens
# are every --menu name (MenuScreenIds; each settings tab), the pause menu over level 1, the loading screen and the
# death screen (level 1 lost at once). Each run gets a throw-away settings file and a prepared save root (slot 1 a
# game at level 4 on Hard, slot 2 damaged, slot 3 empty), so the player's own settings and saves are never read or
# written. Each PNG's size is checked against its shape; if the OS clamps the 21:9 window (a display smaller than
# 2560x1080), that shape is redone at 2240x960 (still 21:9) and reported. Needs a display (windows open and close;
# the mouse is never captured). MENU_SHOTS_SET=AE|VANILLA picks the data set (default VANILLA: it has the intro, so the
# Movies list is longest); SCREENS, SHAPES and LANGS (space-separated) narrow the run. Exit 0 when every picture exists
# with its size. Works with macOS's bash 3.2.
set -euo pipefail
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
set_name="${MENU_SHOTS_SET:-VANILLA}"
var="ONI_DATA_$set_name"
: "${!var:?set $var}"
folder="${!var}"
root="$(cd "$(dirname "$0")/.." && pwd)"
SHOTS="${SHOTS:-$HOME/dev/oni-legal-data/screenshots/m6}"
mkdir -p "$SHOTS"

# Every screen this script photographs (MenuScreenIdTests reads this line: every screen id must be in it).
ALL_SCREENS="main new-game slots load movies training settings-controls settings-audio settings-gameplay settings-video pause help confirm-delete test loading death"
screens="${SCREENS:-$ALL_SCREENS}"
shapes="${SHAPES:-1280x720 1920x1080 1024x768 2560x1080}"
langs="${LANGS:-en ru}"

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
for sub in saves-ae saves-vanilla; do
  mkdir -p "$work/saves/$sub"
  : > "$work/saves/$sub/migrated"
  cat > "$work/saves/$sub/slot-1.json" <<'JSON'
{"version":1,"difficulty":"hard","created":"2026-10-24T03:00:00Z","written":"2026-10-24T05:30:00Z","playSeconds":5025,
 "last":{"level":4,"savePoint":0},"reached":{"1":[0,2,5],"2":[0,1],"3":[0],"4":[0]},"latest":{},"checkpoints":[]}
JSON
  printf '{"version":1,"difficulty":"normal","created":"2026-10-2' > "$work/saves/$sub/slot-2.json"
done

# args SCREEN: the game's arguments for that screen.
args() {
  case "$1" in
    pause) echo "--level=1 --play --menu=pause --no-overlay --settle=120" ;;
    death) echo "--level=1 --play --exec=0:lose --no-overlay --settle=200" ;;
    *) echo "--menu=$1" ;;
  esac
}

# shoot SCREEN SHAPE LANG: one run; prints the PNG's size ("WxH") or "missing".
shoot() {
  local png="$SHOTS/$1-$2-$3.png"
  rm -f "$png"
  # shellcheck disable=SC2046
  ONI_DATA="$folder" "$GODOT" --resolution "$2" --path "$root/game" -- $(args "$1") --language="$3" \
    --settings="$work/settings.cfg" --save-root="$work/saves" --screenshot="$png" > "$work/run.log" 2>&1 || true
  if [ -f "$png" ]; then
    file "$png" | sed -E 's/.*PNG image data, ([0-9]+) x ([0-9]+).*/\1x\2/'
  else
    echo missing
  fi
}

status=0
count=0
for shape in $shapes; do
  for screen in $screens; do
    for lang in $langs; do
      size="$(shoot "$screen" "$shape" "$lang")"
      taken="$shape"
      if [ "$size" != "$shape" ] && [ "$shape" = "2560x1080" ] && [ "$size" != "missing" ]; then
        echo "clamped: $screen $shape $lang came out $size; redone at 2240x960"
        rm -f "$SHOTS/$screen-$shape-$lang.png"
        taken="2240x960"
        size="$(shoot "$screen" "$taken" "$lang")"
      fi
      if [ "$size" = "$taken" ]; then
        count=$((count + 1))
      else
        echo "FAILED: $screen $taken $lang: $size"
        grep -E '^(ERROR|SCRIPT ERROR)|Exception' "$work/run.log" | head -5 || true
        status=1
      fi
    done
  done
done
echo "menu-shots $(echo "$set_name" | tr 'A-Z' 'a-z'): $count pictures in $SHOTS"
exit $status
```

- [ ] **Step 7: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "MenuScreenIdTests|MenuScriptTests|HudSeamTests"`
Expected: PASS (11 + 21 + 1).

- [ ] **Step 8: Build, run the whole suite and every check**

Run: `dotnet build game/OniNextgen.Game.csproj`, then `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`
Expected: the game builds with 0 errors and 0 warnings; 1622 passed and 218 skipped without the data
(1840 tests: 3 new); 1840 passed and none skipped with it.

Run: walk, duel, range, script, playthrough and ai checks headless (as in Task 1, Step 10), and
`MENU_HEADLESS=1 bash scripts/menu-check.sh`.
Expected: each exits 0 with the same lines as after Task 11 measured: walk 30 `ok`, duel 12, range 22, script every level `errors=0` (28 lines), playthrough both sets
`stages 16/16 level 2 opening reached at tick 38801`, ai level 1 `stages 6/6 finished at tick 6968` and level 2
`stages 4/4` at 5711 / 5709, menu the six lines of Task 11, Step 9; the user folder untouched. Under heavy foreign
load (load average 50–70) one script-check run of AE level 18 printed Godot's exit-time
`ERROR: Leaked unsafe reference to object: <PhysicsRayQueryParameters3D#…>` after a clean line (same hash) and was
counted as failed; `SCRIPT_HEADLESS=1 SCRIPT_LEVELS=18 bash scripts/script-check.sh` passed three times in a row. If
it recurs, re-run that level.

- [ ] **Step 9: Every screen at four shapes, and look at them**

Needs a display; windows open and close (about 3½ min); the user folder is compared before and after:
```bash
USERDIR="$HOME/Library/Application Support/Godot/app_userdata/oni-nextgen"   # Linux: ~/.local/share/godot/app_userdata/oni-nextgen
userstate() { ls -1 "$USERDIR"; find "$USERDIR" -type f -not -path "*/logs/*" -not -path "*/shader_cache/*" -exec shasum {} +; }
BEFORE="$(mktemp)"; userstate > "$BEFORE" 2>&1
bash scripts/menu-shots.sh; echo "exit $?"
userstate 2>&1 | diff - "$BEFORE" && echo user-folder-untouched
```
Expected, measured:
```
menu-shots vanilla: 128 pictures in /Users/<you>/dev/oni-legal-data/screenshots/m6
exit 0
user-folder-untouched
```
(no `clamped:` line on a display of at least 2560 × 1080 pixels.) Open every picture (e.g. a 4 × 4 contact sheet per
shape and language) and check: nothing clipped or overlapping; the orange focus marker on each screen (`confirm-delete`:
on No); the Russian text inside its buttons, rows and cells at 1024×768 (the smallest scale, 0.8); the safe area
centred with the animated background filling the side margins at 2560×1080 and the top and bottom at 1024×768; no
Bungie texture, font or word in any menu. What you will see (vanilla, slot 1 = "Airfield, Level start · Hard · 1 h 23
min"): the main menu with Continue focused and the slot line under the panel; the difficulty screen "New game in slot 1"
with Normal focused; the slot list with slot 2 "damaged" (greyed, "The file cannot be read") and slot 3 "empty"; Load's
four levels with their save-point counts (3, 2, 1, 1); Movies: Prologue and four "…: the opening" rows; Training's four
levels and the two key lines; the four settings tabs (Controls: seven rows of the 26 with the scroll bar, «Камера с
геймпада» clear of its slider); the pause menu over the dimmed level; the controls help (two columns; the Russian pad
names of the D-pad shrink a little to fit); the widget test page; the loading panel with its bar at 60 %; "Mission
failed" over level 1 with Retry and Restart.

- [ ] **Step 10: The HUD is unchanged by the seam (pixel diff 0)**

Before Step 4 (or on the commit before this task, `git stash` the HUD files), take the HUD pictures; after the task take
them again and compare:
```bash
hudshots() {   # TAG
  T="$(mktemp -d)"
  ONI_DATA="$ONI_DATA_AE" godot-mono --resolution 1920x1080 --fixed-fps 60 --path game -- --level=1 --play --no-overlay \
    --hud-help --settle=120 --settings="$T/s.cfg" --save-root="$T" --screenshot="$SHOTS/hud-ae-1080-$1.png"
  ONI_DATA="$ONI_DATA_AE" godot-mono --resolution 1280x720 --fixed-fps 60 --path game -- --level=1 --play --no-overlay \
    --hud-help --classic-font --settle=120 --settings="$T/s.cfg" --save-root="$T" --screenshot="$SHOTS/hud-ae-classic-720-$1.png"
  ONI_DATA="$ONI_DATA_VANILLA" godot-mono --resolution 1024x768 --fixed-fps 60 --path game -- --level=1 --play --no-overlay \
    --hud-help --hud-mirror --settle=120 --settings="$T/s.cfg" --save-root="$T" --screenshot="$SHOTS/hud-vanilla-43-$1.png"
  rm -rf "$T"
}
hudshots before   # before the seam
hudshots after    # after it (dotnet build first)
for f in hud-ae-1080 hud-ae-classic-720 hud-vanilla-43; do cmp "$SHOTS/$f-before.png" "$SHOTS/$f-after.png" && echo "same $f"; done
```
Expected, measured: `same hud-ae-1080`, `same hud-ae-classic-720`, `same hud-vanilla-43` (the PNG files are
byte-identical; two runs before the change were identical too, so the comparison is exact). The pictures show the
HUD help labels in the original's Tahoma (system, and the data's bitmap font with `--classic-font`), Shinatama's
portrait and the subtitle.

- [ ] **Step 11: FPS in Play started from the menus (windowed)**

```bash
FPSRUN="$(mktemp -d)"
cat > "$FPSRUN/fps-from-menu.txt" <<'EOF'
# Task 12: FPS in Play started from the menus (windowed, no --fixed-fps): level 1 by New Game, again after the pause
# menu and the settings were opened and closed, then level 2 by Load (with --unlock-all).
choose new_game
choose slot0
choose normal
expect play 1 0 normal
wait 300
expect fps 60
pause
choose settings
expect screen settings-controls
press next_tab
expect screen settings-audio
press back
expect screen pause
choose resume
wait 300
expect fps 60
pause
choose quit
choose yes
expect screen main
choose load
choose slot0
choose entry1
choose entry0
expect play 2 0 normal
wait 300
expect fps 60
EOF
for set in AE VANILLA; do
  var="ONI_DATA_$set"; T="$(mktemp -d)"
  ONI_DATA="${!var}" godot-mono --path game -- --menu-input="$FPSRUN/fps-from-menu.txt" --unlock-all \
    --save-root="$T" --settings="$T/s.cfg" 2>&1 | grep -E '^menu (run: [0-9]+ FPS|fps-from-menu|run failed)'
  echo "exit ${PIPESTATUS[0]}"; rm -rf "$T"
done
```
Expected, measured (M1 Max, 120 Hz display): AE `120`, `119`, `119 FPS`, then
`menu fps-from-menu ae: steps 27/27 slot=1 level=1 point=0 difficulty=normal`, exit 0; vanilla `119`, `120`,
`120 FPS`, `… steps 27/27 …`, exit 0. A reading under 60 fails the run (`menu run failed: line N: expect fps 60: fps
NN below 60`, exit 10). If another heavy process runs on the machine, run it again and note both readings.

- [ ] **Step 12: Commit**

```bash
git add scripts/menu-shots.sh game/src/Menus/UiSkin.cs game/src/HudLayer.cs game/src/HudDials.cs game/src/HudMarks.cs \
  game/src/TextConsoleScreen.cs game/src/OniTextLayout.cs game/src/Menus/Widgets.cs game/src/Menus/Model/MenuScreenIds.cs \
  game/src/Menus/Model/MenuScript.cs game/src/Main.cs game/text/strings.tsv \
  tests/OniNextgen.Formats.Tests/Menus/HudSeamTests.cs tests/OniNextgen.Formats.Tests/Menus/MenuScreenIdTests.cs \
  tests/OniNextgen.Formats.Tests/Menus/MenuScriptTests.cs
git commit -m "Every menu screen at four window shapes (menu-shots.sh), the HUD font seam, FPS from the menus" \
  -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 13: Documentation and the final verification

The README, the format docs and the viewer checklist describe the game as milestone 6 leaves it (the start flow, the
menus, the save slots and where they live, the migration, the settings keys, the controls and gamepad defaults,
rebinding, Esc and Start, the new flags and scripts, the HUD's font seam, Movies), and every check runs once more,
headless and windowed. Spec Done-when 9 (the user's sign-off) stays pending the user, with the hands-on list in
`docs/viewer-checklist.md`.

Measured and ruled while building this task:
- Documentation only: no code changes, so no new tests (1840 stay). The README's developer paragraphs (the level
  picker, Esc → level list, the 5a checkpoint files) now say they are the `--dev` / `--level` behaviour; the game's
  own start (menus, slots, pause) comes first.
- The viewer checklist's milestone 6 section carries the user's list for every Done-when item (1–9), the real-gamepad
  checks of Task 9 Step 14 (no pad was connected while the milestone was built), the Training room's key line of
  Task 10, a "what you see → where to look" table, and the measured findings.

**Files:**
- Modify: `README.md`, `docs/viewer-checklist.md` (+ milestone 6 section), `docs/formats/hud.md` (R-HudSkinSeam, R-MenuSkin, subtitle size), `docs/formats/cutscenes.md` (§10: the intro once, Movies)

**Interfaces:**
- Consumes: everything above; every check script (`walk-check.sh`, `duel-check.sh`, `range-check.sh`, `script-check.sh`, `playthrough-check.sh`, `ai-check.sh`, `menu-check.sh`) and `menu-shots.sh`; Task 12's FPS step file.
- Produces: no new types.

- [ ] **Step 1: The README**

In `README.md`:

replace
```markdown
The start screen lists the levels (with *Open level* and *Play*) and switches to the Characters mode:
```
with
```markdown
**The game (milestone 6).** A plain start plays the intro video once (vanilla; remembered as `[play] intro_seen`),
then shows the main menu. The menus are drawn in our own style: our own vector frames in the original's blue and
orange, the PT Sans font (`game/fonts/`, SIL Open Font License, `game/fonts/OFL.txt`) and our own English and Russian
words (`game/text/strings.tsv`; the language follows the system, Settings → Gameplay → Language changes it). Nothing
in a menu comes from the game data. Every menu works with the mouse (hover and click, the wheel scrolls lists), the
keyboard (arrows, Enter or Space, Esc back, Tab / Shift+Tab between tabs) and a gamepad (D-pad or left stick, A, B,
LB / RB between tabs), at any window size and shape (the menus fit a 1280 × 720 area into the window).
- **Continue** (first, and focused when there is a game): the most recently saved slot, at its last save point and
  its difficulty. Disabled when no slot holds a game of this data set.
- **New game**: one of three save slots (a used or damaged one asks before it is replaced), then Easy, Normal or
  Hard. The difficulty stays with the slot. For now it changes Konoko's and her enemies' health by the data's own
  difficulty factors (Normal changes nothing); the enemies' fighting follows with milestone 5b.
- **Load**: a slot, then a level, then a save point reached in that slot ("Level start" for every level entered). A
  slot can be deleted here (it asks first).
- **Movies**: the intro (vanilla), the opening of every level reached in any slot, played on the game engine with
  its sound (it returns here when Konoko would get control; Esc, Enter or the pad's Start or Back return at once), and
  the outro once the last level has been reached.
- **Training room**: level 1 and every level reached, without its scripts (no enemies, no cutscenes): G a sparring
  partner, X clears them, [ and ] their class, P passive, − and = aggression, F10 the sparring panel, B the weapon
  rack, F5 back to the start; Esc opens the pause menu, whose Quit returns to the list. These keys work only here and
  with `--dev`, never in a game.
- **Settings** (also from the pause menu; every change applies at once and is saved in `settings.cfg`):
  *Controls*: every action with two keyboard/mouse inputs and one gamepad input. Enter, a click or A on a cell, then
  the new key, button, stick or trigger; Esc or Start cancels. An input another action uses swaps with it (the notice
  names that action; an action left without any input shows red, and the four moves, jump, punch, kick, fire and use
  get their defaults back when you leave the tab). Esc, F1–F12 and the developer keys are fixed. *Reset all to
  defaults*, mouse sensitivity, gamepad camera speed, invert vertical look. *Audio*: master, music, effects and voice
  volumes (0–200 %), subtitles and their size. *Gameplay*: language, the current game's difficulty (shown), reload on
  an empty trigger, the enemies' awareness marks, enemy health bars, the objective marker, a mirrored HUD and its
  size. *Video*: window, borderless or fullscreen, window size, vsync, frame-rate limit, field of view.
- **Quit**.

In a game, Esc opens the **pause menu** (the world, sound and films stop; the mouse is free): Resume, Restart from last
save point, Objectives (as O), Controls (the keys and buttons as currently bound), Settings and Quit to main menu
(it asks; quitting writes nothing, the slot holds the game up to its last save point). While a cutscene can be
skipped Esc skips it instead, as before; the gamepad's Start always pauses and Back skips. A gamepad unplugged while
you play with it pauses the game. The death screen offers Retry from last save point (Enter), Restart level (R) and
Quit to main menu.

Gamepad (Xbox names; all rebindable but Start): left stick move (gently: walk), right stick look, A jump, B crouch,
X punch, Y kick, RT fire, LT alternate fire, RB use, LB pick up / holster (Q), D-pad up hypo, down reload, left drop
the weapon, right objective, L3 sprint, R3 walk, Back skip, Start pause. Text pages: A or D-pad right next page,
D-pad left back, B close.

**Save slots.** Three per data set: `saves-ae/slot-1.json` … `slot-3.json` (`saves-vanilla/` for vanilla) in Godot's
user folder (macOS `~/Library/Application Support/Godot/app_userdata/oni-nextgen/`, Linux
`~/.local/share/godot/app_userdata/oni-nextgen/`). A slot is written when New Game starts, at every save point of
the level's scripts (`save_game`, shown as "autosave"), and when a level is won (the next level's start); quitting,
dying, retrying, Training and Movies write nothing. A slot file that cannot be read shows as damaged: Continue and
Load skip it, and New Game on it asks first and keeps the old file as `slot-N.damaged-<date-time>.json`. The first
start after milestone 6 turns milestone 5a's continue file (`checkpoints-ae.json` / `checkpoints-vanilla.json`) into
slot 1 on Normal and leaves it in place as a backup (a `migrated` file in the slot folder keeps that from happening
again).

**For developers.** `--dev` starts on the developer level picker, exactly as every start did before milestone 6
(there Esc in Play toggles the picker); `--level=N` (with or without `--play`), `--character`, `--print-levels` and
every scripted run also start directly, without the menu. The developer picker lists the levels (with *Open level*
and *Play*) and switches to the Characters mode:
```

replace
```markdown
    page or the level's end met on the way stops the skip there. Outside a cutscene Esc opens the level list.
```
with
```markdown
    page or the level's end met on the way stops the skip there. Outside a cutscene Esc opens the pause menu (a game
    from the menus) or the level list (`--dev`, `--level`).
```

replace
```markdown
  - Esc: level list (Play pauses and the mouse is released; Esc again resumes). A click takes the mouse back.
```
with
```markdown
  - Esc (`--dev`, `--level`): level list (Play pauses and the mouse is released; Esc again resumes). A click takes the
    mouse back. In a game from the menus Esc opens the pause menu instead (above).
```

replace
```markdown
  *Retry from last save point* (Enter) and *Restart level* (R). The level's autosaves (`save_game`, shown as
  "autosave") are kept per level in Godot's user folder, one file per data set (`checkpoints-ae.json`,
  `checkpoints-vanilla.json`; on macOS
  `~/Library/Application Support/Godot/app_userdata/oni-nextgen/`), so a retry also works after quitting. When a
  level is won the next one loads at its start (level 1 → level 2 → 3 → 4 → 6 → 8 …); nothing carries over, as in
  Oni: each level starts Konoko with what it places. After level 19 Play returns to the level list.
```
with
```markdown
  *Retry from last save point* (Enter) and *Restart level* (R) (and *Quit to main menu* in a game from the menus).
  The level's autosaves (`save_game`, shown as "autosave") go into the game's save slot (above); a `--dev` or
  `--level` run keeps them in memory only (`--slot=K` plays with slot K's instead). When a level is won the next one
  loads at its start (level 1 → level 2 → 3 → 4 → 6 → 8 …); nothing carries over, as in Oni: each level starts Konoko
  with what it places. After level 19 Play returns to the main menu (the level list with `--dev`).
```

replace
```markdown
    on an empty magazine reloads when she carries a spare; default false: only R reloads).
```
with
```markdown
    on an empty magazine reloads when she carries a spare; default false: only R reloads). Milestone 6 adds (all set
    from Settings): `[text]` `language` (empty = the system's, `en`, `ru`) and `subtitle_size` (0.75–1.5), `[play]`
    `intro_seen`, `[video]` `mode` (`windowed`, `borderless`, `fullscreen`), `width`/`height` (0 = the project's
    1600 × 900), `vsync`, `max_fps` (0 = no limit) and `fov` (50–100, default 70), and `[controls]`
    `mouse_sensitivity` (0.25–4), `invert_y`, `pad_look_sensitivity` (radians per second, 0.5–6, default 2.5) and one
    `bind.<action> = "<keyboard/mouse>;<second>;<gamepad>"` per rebindable action (e.g. `key:32`, `mouse:1`,
    `padbutton:0`, `padaxis:5:1`; empty = none). A value out of range is clamped; a binding that cannot be read keeps
    its default with a warning. Scripted runs never apply the `[video]` and `[controls]` values and never write the
    file.
```

replace
```markdown
points in memory and never write the checkpoint files; they never capture the mouse.
```
with
```markdown
points in memory and never write a save slot; they never capture the mouse.
Menus, slots and settings (milestone 6): `--dev` (the developer level picker, as before), `--menu=SCREEN` opens a
screen at start, e.g. for `--screenshot` (`main`, `new-game`, `slots`, `load`, `movies`, `training`,
`settings-controls`, `settings-audio`, `settings-gameplay`, `settings-video`, `help`, `confirm-delete`, `loading`,
`test` = every widget; `pause`, `help` and `settings-…` with `--level=N --play` open over the level),
`--language=en|ru` (for this run, not saved), `--menu-input=FILE` (a scripted menu run, below), `--save-root=DIR`
(the save slots in `DIR/saves-ae/` and `DIR/saves-vanilla/` instead of the user folder: checks and screenshots use a
throw-away folder), `--settings=FILE` (read and write the settings there instead of `settings.cfg`), `--slot=1..3`
(with `--level`: play with that slot's save points and difficulty, and write it), `--unlock-all` (Load lists the start
of every level; a debug aid), `--difficulty=easy|normal|hard` (for a `--level` or scripted run; default Normal; a game
from the menus plays at its slot's).
```

replace
```markdown
  the mouse.
```
with
```markdown
  the mouse. A step file may also hold `expect fps 60` (judged only with a window) after a `wait`.
- `scripts/menu-shots.sh` (needs a display): every menu screen (each `--menu` name, the pause menu over level 1, the
  loading and death screens) at 1280×720, 1920×1080, 1024×768 and 2560×1080 in English and Russian, 128 pictures in
  `~/dev/oni-legal-data/screenshots/m6` (`SHOTS=` elsewhere; never the repository), with a prepared throw-away save
  root and settings file; it checks each picture's size and exits 0 when all are right (about 3½ min).
  `MENU_SHOTS_SET=AE` uses the AE data (default vanilla); `SCREENS`, `SHAPES` and `LANGS` narrow the run.
```

- [ ] **Step 2: The HUD and cutscene docs**

In `docs/formats/hud.md`:

replace
```markdown
| Fonts | `game/src/UiFonts.cs` | R-OniFont |
```
with
```markdown
| Fonts | `game/src/UiFonts.cs`, the seam `UiSkin.Hud` in `game/src/Menus/UiSkin.cs` | R-OniFont, R-HudSkinSeam |
```

after the line
```markdown
| Crosshair, laser | `game/src/WeaponHud.cs` | Unchanged; the old ammo meter is gone |
```
add:
```markdown
| Menus (milestone 6) | `game/src/Menus/`, `DeathScreen.cs`, `LoadingScreen.cs` | Our own art, font and words, not the original's (R-MenuSkin) |
```

after the line
```markdown
## 5. Rules
```
add:
```markdown

- **R-HudSkinSeam [R] (milestone 6).** Every font the HUD draws with — the messages, subtitles and help labels
  (`HudLayer`), the dials' numbers and labels (`HudDials`), the awareness marks and the marker's distance
  (`HudMarks`), the text consoles and objective pages (`TextConsoleScreen`, `OniTextLayout`) — comes from
  `UiSkin.Hud` (`IHudFonts.Get(size, bold, scale)`, original point size at screen pixels per original pixel). Its
  default `OriginalHudFonts` forwards to `UiFonts.At` (R-OniFont), so the HUD looks exactly as before (HUD
  screenshots before and after the seam are pixel-identical); the asset milestone swaps in our own fonts there.
  `HudSeamTests` keeps every other caller away from `UiFonts.At`. The HUD's art (dial textures, consoles' frames)
  still comes from the data until then. The debug tools (labels, the AI overlay, the script console) are not HUD and
  keep `UiFonts.Default`.
- **R-MenuSkin [R] (milestone 6).** The menus, the pause menu, the death and loading screens and every list and
  setting are ours, not the original's: `UiSkin` draws cut-corner panels and buttons in the original's palette
  (sampled from the text console as drawn here: frame tube #6699EE around #14478C, text #FF7F00, headings
  #74D0FF), the font is PT Sans (SIL OFL 1.1, `game/fonts/`), the words are our own (`game/text/strings.tsv`,
  English and Russian), the background is drawn by code. Nothing in a menu reads a texture, font, sound or text from
  the data. Menus are laid out in a 1280 × 720 area scaled by min(w/1280, h/720) and centred (4:3 and 21:9 add
  margins), with fonts rasterised at the scaled size; the HUD keeps its own scaling (R-HudScale).
```

replace
```markdown
  choice)**, stacked above the messages when both show.
```
with
```markdown
  choice)**, stacked above the messages when both show. `[text] subtitle_size` (0.75–1.5, default 1; Settings →
  Audio → Subtitle size, milestone 6) scales the subtitles' font only, not the messages or the text consoles.
```

In `docs/formats/cutscenes.md`:

after the line
```markdown

```
add:
```markdown
As built (milestone 6): the intro plays **once** (`[play] intro_seen`, set after it played or was skipped, only when
the data has `intro.bik`), then the main menu. **Movies** replays the data's videos and the levels' openings: the
intro (vanilla only: AE has no `intro.bik`), the opening of every level reached in any save slot of the data set (in
level order), and the outro (`outro.bik`, both sets) once level 19 has been reached. Each video is converted once
into its own `user://video/<name>.ogv`. A level opening is the level played from save point 0 with its scripts,
Normal difficulty and nobody at the controls (the player's input ignored, the modal screens dismissed, no death
screen or win), until "the opening is over" (`OpeningWatch`): it begins when the scripts take her control (a
cutscene, the letterbox, or her input off) and ends on the first tick after that with her input back, no cutscene,
no letterbox and the camera following her; or when the level ends, after 10,800 ticks (3 min), or after 1,800 ticks
(30 s) when nothing has begun. Measured at save point 0 (both sets unless noted): level 1's opening has no
`begin_cutscene` (input off from tick 1, the camera follows again at 1055, input back at 1309); level 2's cutscene
runs from tick 15 to `end_cutscene` at 4667 (AE) / 4665 (vanilla); level 13 ends at 10117; AE level 14's cutscene
ends at 3074 with the camera moving until 3394; AE level 12 and vanilla level 14 never take her control (no
opening). Because `swing_cutscene` never calls `end_cutscene`, the letterbox and her input count, not the cutscene
flag alone. Mid-level cutscenes are not listed: they depend on the state the level built on the way there.

```

- [ ] **Step 3: The viewer checklist**

In `docs/viewer-checklist.md`:

at the end of the file add:
```markdown

# Viewer checklist: milestone 6 (menus, save slots and settings)

Judgments made by Claude from windowed `--screenshot` runs (`scripts/menu-shots.sh`: every screen at 1280×720,
1920×1080, 1024×768 and 2560×1080 in English and Russian) and the checks on 2026-10-24, pending user review. Pictures
stay outside the repository. Rules: docs/formats/hud.md R-MenuSkin and R-HudSkinSeam; the plan's rulings
(docs/superpowers/plans/2026-10-23-milestone6-menus-saves.md).

## Moments
- Main menu (vanilla, slot 1 a game at level 4 on Hard): "ONI NEXTGEN" and our subtitle, seven buttons with Continue
  focused (the orange arrow, the lit frame, three slashes at the cut), "Slot 1: Airfield, Level start · Hard · 1 h 23
  min" under the panel, "Game data: original release" at the bottom right; the grid background fills the 21:9 sides
  and the 4:3 top and bottom.
- Slot list: slot 1 with its summary and date, slot 2 "damaged" (greyed, "The file cannot be read"), slot 3 "empty",
  a Delete button per slot (greyed for the empty one); the delete question over it with No focused.
- New game: Easy / Normal (focused) / Hard, a line about the focused one, "The difficulty stays with the slot".
- Load: four levels by our own titles (Warehouse, Assembly line, Research wing, Airfield) with their save-point counts.
- Movies: Prologue (video) and four "…: the opening" rows ("Level N · on the game engine"); Training room: four
  levels and the two lines of sandbox keys.
- Settings: Controls (seven of the 26 actions at a time with a scroll bar, three columns of cells, the sensitivity
  rows and Reset all), Audio, Gameplay, Video; the tab under the cursor underlined.
- The pause menu over the dimmed level; the controls help built from the current bindings (two columns); the death
  screen; the loading panel.
- Russian at 1024×768 (the smallest scale): every label inside its button, row or cell. Fixed while checking: the
  Controls tab's «Скорость камеры с геймпада» ran into its slider (now «Камера с геймпада»; a setting's label now
  shrinks rather than overlap its value). The help page's Russian D-pad names («Крестовина вправо») are drawn a little
  smaller to fit their column.
- The HUD through the new font seam (`UiSkin.Hud`): pictures before and after identical to the pixel.

## Pending the user (needs a person at the keyboard)
Start with `godot-mono --path game` (your own settings and saves) or, to keep them untouched, add
`-- --settings=/tmp/m6.cfg --save-root=/tmp/m6-saves`.
1. **Start and Continue (Done-when 1).** A fresh start plays the intro once (vanilla), then the main menu. New game →
   slot 1 → Hard → level 1. Play past the first autosave (the training's end), Esc → Quit to main menu (it asks),
   quit the game, start it again: Continue names slot 1, the level and Hard, and starts at that save point.
2. **Load (Done-when 2).** Load → slot 1 → level 1 lists "Level start" and every save point reached; each starts
   there. With `-- --unlock-all` every level's start is listed.
3. **Slots (Done-when 3).** Games in two slots stay independent; Delete asks and empties only that slot; your 5a
   continue file (`checkpoints-ae.json` / `checkpoints-vanilla.json`, if you had one) appears as slot 1 at the first
   start and is still in the user folder afterwards.
4. **Controls (Done-when 4).** Settings → Controls: rebind jump to a free key, then to the key of another action (the
   two swap and the notice names it); a gamepad cell takes a button, a stick or a trigger; Reset all; quit and start
   again: your bindings are kept. Play level 1 with the new keys.
5. **Settings (Done-when 5).** Each volume and the subtitles change at once in Play (pause → Settings → Audio); the
   subtitle size; the HUD toggles and size; window mode, size, vsync, frame-rate limit and field of view; quit and
   start again: all kept.
6. **Movies and Training (Done-when 6).** Movies plays the prologue (vanilla) and the Warehouse's opening, which
   returns to the list when Konoko can move (Esc returns at once). Training room → Warehouse: an empty level with the
   key line at the bottom of the window naming G, X, [ ], P, − =, B, F5 and F10 (in your language); each of those keys
   works there; in a story game they do nothing. Esc → Quit returns to the Training list.
7. **Shapes and FPS (Done-when 7).** Resize the window to a tall, a wide and a small shape with a menu open: it
   re-fits at once and stays readable; mouse, keyboard and pad work in each. The FPS in Play (the overlay's first line, top left) stays ≥ 60.
8. **The pause menu and the death screen.** Esc during level 1's opening (no skip offered) and the pad's Start open
   the pause menu with the world frozen; Resume takes the mouse back; Restart from last save point; Objectives;
   die and use Quit to main menu.
9. **With a real gamepad** (no pad was connected while the milestone was built; note the pad's model and your OS):
   - The menus: D-pad and left stick move the focus one step per push, A accepts, B goes back, LB / RB change the
     settings tab.
   - Level 1 with the pad: left stick moves (gently: walking pace), right stick turns the camera (no drift when let
     go), A jump, B crouch, X punch, Y kick, RT fire, LT alternate fire, RB use (a console), LB pick up, D-pad up hypo,
     down reload, left drop, right objective, L3 sprint, R3 walk; text pages turn with A and close with B; Back skips
     the opening when a skip is offered; Start opens the pause menu (also during the opening).
   - Controls tab: a pad cell, A, then a button (jump → RB) swaps with Use and names it; a stick or trigger pushed
     half way is taken; Esc or Start cancel; a keyboard cell refuses a pad button with the notice; the new button works
     at once and after a restart; Reset all puts everything back.
   - Unplug the pad in Play while using it: the pause menu opens; plug it back: nothing happens until a button;
     unplug it while the keyboard was last used: nothing happens; unplug it during a pad capture: the capture ends with
     the notice and the keyboard keeps the same focus.
   - "Gamepad camera speed" and "Invert vertical look" change the stick's turn after Resume; "Mouse sensitivity" the
     mouse's.
10. **Sign-off (Done-when 9).** When 1–9 are fine, say so; the milestone is then done.

What you see → where to look:

| Seen | Owning task · file · test |
|---|---|
| A label clipped or overlapping, a screen off-centre at some window shape | Task 12 / 2 · the screen in `game/src/Menus/`, `Widgets.cs`, `Model/MenuLayout.cs` · `MenuLayoutTests`, `scripts/menu-shots.sh` |
| A word missing (`⟦key⟧`) or in the wrong language | Task 1 · `game/text/strings.tsv`, `Localization/StringTable.cs` · `StringTableTests` (`Every_key_used_in_game_code_exists`) |
| A key or button that does not rebind, or a swap that loses a binding | Task 8 / 9 · `Controls/Model/InputBindings.cs`, `Controls/InputMapAdapter.cs`, `Menus/ControlsTab.cs` · `InputBindingsTests` |
| A binding forgotten after a restart | Task 8 / 9 · `Settings.cs` (`[controls] bind.*`), `InputBindings.Load` · `InputBindingCodecTests` |
| A slot that does not continue, or continues at the wrong point or difficulty | Task 4 / 6 · `Saves/SaveSlots.cs`, `Saves/SlotCheckpointStore.cs`, `Main.cs` · `SaveSlotTests`, `scripts/menu-runs/new-game-continue.txt` |
| A slot shown as damaged that should not be, or a damaged one overwritten | Task 4 · `Saves/SlotJson.cs`, `Saves/SaveSlotFiles.cs` · `SaveSlotFilesTests` |
| The old continue file not appearing as slot 1 | Task 4 / 6 · `Saves/SlotMigration.cs` · `SlotMigrationTests` |
| Quit to the menu that leaves sound or a film running, or writes the slot | Task 3 / 6 · `Main.cs` (`QuitToMainMenu`), `PlayMode.cs` · `PauseGateTests`, `scripts/menu-runs/quit-in-cutscene.txt` |
| Esc or Start that does not pause, or pauses during a skip or a text page | Task 3 / 9 · `Menus/Model/PauseGate.cs`, `PlayMode._UnhandledInput` · `PauseGateTests` |
| A pad that does not navigate a menu | Task 2 / 9 · `Menus/MenuInput.cs`, `Menus/Model/MenuNavigator.cs` · `MenuNavigatorTests` |
| The right stick turning too fast, too slow, or drifting | Task 9 · `Controls/Model/PadLookMath.cs`, `PlayCamera.cs` · `PadLookMathTests` |
| A setting that does not apply at once or is not kept | Task 7 · `Menus/SettingsScreen.cs`, `VideoApplier.cs`, `Settings.cs` · `VideoOptionsTests` |
| Easy or Hard feeling no different | Task 5 · `LevelWorld.cs` (health factors; AI factors are 5b's) · `DifficultyTests`, `DifficultyRealDataTests` |
| A level opening in Movies that stops too early or never ends | Task 10 · `Menus/Model/MovieCatalog.cs` (`OpeningWatch`) · `MovieCatalogTests`, `MovieRealDataTests` |
| Sandbox keys working in a story game, or not in Training | Task 10 · `PlayMode.cs` (`SandboxKeys`) · Task 10's driven check |
| The HUD looking different from milestone 5b-1 | Task 12 · `Menus/UiSkin.cs` (`UiSkin.Hud`) · `HudSeamTests`, Task 12's HUD pixel diff |
| FPS < 60 in Play from the menus | Task 12 · `Menus/MenuCanvas.cs` (hidden, not processing in Play) · Task 12's `expect fps 60` run |

## Findings
- FPS, windowed, Play started from the menus (scripted: New Game, then the pause menu and two settings tabs opened and
  closed, then level 2 by Load; `wait 300` frames each): AE 120 / 119 / 119, vanilla 119 / 120 / 120 (M1 Max, 120 Hz).
- No window clamp at 2560×1080 on the M1 Max's display; the 2240×960 fallback of `menu-shots.sh` was not needed.
- Batch runs (`--level`, `--play`, every check) still start without the menu and write neither settings nor slots.
- Final verification (2026-10-24): every check passes headless; windowed, walk (114–120 FPS), duel (119–121),
  script (level 1 at 120), playthrough (118/119), ai (117–119) and menu pass. The windowed range check's FPS rule
  failed 2 of 22 runs twice in a row (a different pair each time, 11–37 FPS for 120 frames of heavy fire while
  another project's Godot processes loaded the machine, load average 6–16); under the same conditions the commit
  before milestone 6 (e75f50e) failed 6 of 22 and milestone 6 3 of 22, and the failing cases pass alone on both. The
  same environmental dips as in 5b-1's findings, not a milestone 6 regression; re-run on an idle machine.
```

- [ ] **Step 4: Final verification**

Every automated run below passes a throw-away settings file and save root (the check scripts do it themselves); the
user folder is compared before and after (as in Task 12, Step 9):
```bash
USERDIR="$HOME/Library/Application Support/Godot/app_userdata/oni-nextgen"   # Linux: ~/.local/share/godot/app_userdata/oni-nextgen
userstate() { ls -1 "$USERDIR"; find "$USERDIR" -type f -not -path "*/logs/*" -not -path "*/shader_cache/*" -exec shasum {} +; }
BEFORE="$(mktemp)"; userstate > "$BEFORE" 2>&1
```

Run: `dotnet build game/OniNextgen.Game.csproj`, then `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`
Expected: 0 errors, 0 warnings; 1622 passed and 218 skipped without the data (1840 tests); 1840 passed and none
skipped with it.

Run, headless:
```bash
for c in walk duel range script playthrough ai menu; do
  V="$(echo $c | tr a-z A-Z)_HEADLESS"; env "$V=1" bash scripts/$c-check.sh > "/tmp/m6-$c.log" 2>&1; echo "$c exit $?"
done
```
Expected, measured: every one exits 0 — walk 30 `ok`, duel 12, range 22 `ok`, script 28 lines (every level of both
sets) `errors=0`, playthrough `stages 16/16 level 2 opening reached at tick 38801` on both sets, ai level 1
`stages 6/6 finished at tick 6968` (both) and level 2 `stages 4/4` at 5711 (AE) / 5709 (vanilla), menu the six lines
of Task 11, Step 9 (`load-and-delete` 44/44, `new-game-continue` 22/22 at point 2 on Hard, `quit-in-cutscene` 15/15
on Easy, both sets). Times on the M1 Max: walk 1½ min, duel 1, range 1½, script 12½, playthrough 3, ai 1, menu 2½.

Run the same loop windowed (`env "$V=0"`; windows open and close, the mouse is never captured; about 50 min).
Expected, measured: walk 30 `ok` at 114–120 FPS, duel 12 at 119–121, script (the headless levels plus level 1
windowed per set) at 120, playthrough 118 (AE) / 119 (vanilla), ai 117–119, menu the six lines; all exit 0. The
range check's 22 runs ended at 113–120 FPS, but its rule "under 60 FPS for 120 frames while 200+ particles live"
failed 2 runs in each of two full windowed runs (a different pair each time: 11–37 FPS) while another project's
Godot processes loaded the machine (load average 6–16). Under the same conditions the commit before milestone 6
(e75f50e) failed 6 of 22 and this commit 3 of 22, and the failing cases passed alone on both
(`RANGE_RUNS="19:elite_med_1:w6_vdg 9:red_easy_1:w4_psm" bash scripts/range-check.sh`): the environmental dips 5b-1's
findings describe, not a regression. On an idle machine all 22 pass; if a run fails under load, re-run it and record
both results.

Run: `bash scripts/menu-shots.sh`
Expected, measured: `menu-shots vanilla: 128 pictures in …/screenshots/m6`, exit 0, about 4½ min; look at them as in
Task 12, Step 9.

Run Task 12, Step 11's FPS run (levels 1 and 2 started from the main menu, windowed, both sets).
Expected, measured: `120 FPS` at each of the three `expect fps 60` steps on both sets,
`menu fps-from-menu ae|vanilla: steps 27/27 …`, exit 0.

Finally `userstate 2>&1 | diff - "$BEFORE" && echo user-folder-untouched` prints `user-folder-untouched`, and
`git status` is clean apart from this task's four documents.


- [ ] **Step 5: Commit**

```bash
git add README.md docs/viewer-checklist.md docs/formats/hud.md docs/formats/cutscenes.md
git commit -m "Milestone 6 docs: start flow, menus, slots, settings, pad, flags, the HUD seam, Movies; M6 viewer checklist" \
  -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```
The milestone is then complete except Done-when 9: the user works through `docs/viewer-checklist.md`'s milestone 6
section (including the real gamepad) and signs it off.

## Done when (spec §1)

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
