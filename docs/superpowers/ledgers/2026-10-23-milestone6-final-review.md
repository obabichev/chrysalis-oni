# Milestone 6 final whole-branch review (main e1654d7..HEAD b8b6902, m6-menus)

Reviewer: final cross-task pass. I read the plan's header, Global Constraints, Review Focus and Rulings, and the per-task
reviews and progress.md. I then read the integration code itself: all of Main.cs; the PlayMode, PlayInput and
PlayCamera diffs; MenuCanvas, MenuInput, SlotScreen, SettingsScreen, DeathScreen, IntroVideo, VideoApplier, Settings and
Strings; Saves/*, PauseGate, BootFlow, ActionCatalog, InputMapAdapter, PadLookMath and UiSkin.LoadFont; the Simulation
difficulty diff; menu-check.sh and the step files. I did not run Godot or the check scripts. I ran focused unit tests:
`dotnet test --filter Saves|Menus|Controls|Localization|Difficulty` without data gave 228 passed, 3 skipped (real-data
tests), 0 failed.

## Strengths

- **Layering is clean.** No file under `game/src/Saves/`, `Menus/Model/`, `Controls/Model/` or
  `Localization/StringTable.cs` has `using Godot`. They are compiled into the test project by glob, which proves it.
  Simulation gained only `LevelWorldOptions.Difficulty`, `LevelData.DifficultyColumns`, `LevelWorld.Difficulty` and
  `DifficultyRules`.
- **Slot safety is solid.**
  - Writes are atomic: a temp file, then a move.
  - `SaveSlotFiles.Write` re-reads the file on disk and refuses to write over a damaged one.
  - A damaged file is set aside under a unique name, and only after the player confirms.
  - Leftover temp files are removed when the slots load.
  - Migration runs once: the `migrated` marker is written in every case, and the legacy file is never touched.
  - Quit, death, retry, Training and Movies write nothing. `PlaySession.Abandon` and `WritesSlot` enforce this, and
    `BeginMenuSession` gives Training and Movies a fresh memory store.
  - New Game over a ready slot asks first.
- **The player's real folder is protected.**
  - The slot root is `--save-root`, else `user://` only when the run is not a batch run (Main.cs:694).
  - `Settings.Persist` is false for batch runs without `--settings`.
  - Batch runs use the default bindings and never apply the video settings.
  - `menu-check.sh` and `menu-shots.sh` pass a throw-away `--save-root` and `--settings`.
  - The unit tests use temporary folders only.
  - No other check script changed its arguments.
- **The boot flow follows the ruling.** `BootFlow.Choose` sends `--level`, `--character`, `--print-levels` and every
  batch flag straight on, as before. `--menu-input` is a batch run that still starts on the menu. The intro never plays
  in a batch run.
- **Pause, skip and Esc are layered correctly.**
  - `MenuCanvas._Input` marks the input as handled, so Esc that closes the pause menu never reaches PlayMode.
  - `OpenPauseMenu` checks `PauseGate` with the loading state added and returns early when a menu is open. Pad loss
    over an open menu is therefore safe.
  - A movie takes only the leave keys, and neither dies nor wins.
- **Interplay with 5b-1 and 5b-2 is fine.**
  - Nothing in 5b reads `LevelData.Difficulty`; the only factor readers are M6's two health factors, through
    `LevelWorld.Difficulty`.
  - The awareness marks, enemy bars, subtitle size and HUD scale are read live from `Settings` by HudLayer and HudDials,
    so the Gameplay tab applies them at once.
  - The awareness marks go through the `UiSkin.Hud` seam.
- **Licence:** `game/fonts/OFL.txt` (ParaType copyright, Reserved Font Name, full OFL 1.1) sits beside the TTFs, and
  README credits it.
- **Own text:** I found no Bungie text, texture or font in the menu screens. The loading and death screens use our
  strings and PT Sans. The fallback font is the system UI font.

## Issues

### Critical (Must Fix)

None.

### Important (Should Fix)

1. **A level that fails to load or start, in a game from the menus, drops the player into the developer picker, and the
   story session stays live there.**
   - Where: Main.cs:503 (`LoadLevelAsync` catch → `Fail(..., () => _picker.Show())`) and Main.cs:181 (`StartFailed`,
     same).
   - In a menu game `_menuGame` is still true, so Esc does nothing (Main.cs:225 needs `!_menuGame`). The player has no
     way back to the main menu.
   - `_session` and `_slotStore` stay set. A level played from the picker (Main.cs:202) is therefore played as a story
     game of that slot: its save points and wins rewrite the slot's `Last` and Continue to whatever level was picked.
   - Reachable through Continue or Load on a level present in `LevelNumbers` whose files fail to decode, and through
     New Game.
   - Task 3's review raised this as Minor #2 and it was parked. It is the player-facing end of Review Focus 4.
   - Fix: when `_menuGame`, the dialog's `then` should be `QuitToMainMenu` (which abandons the session), not
     `_picker.Show`.

2. **The developer overlay shows over story Play from the menus.**
   - Where: Main.cs:185-191. `DebugOverlay` is visible by default and is hidden only by `--no-overlay` or the
     Characters mode.
   - A player who chooses New Game sees FPS, primitives and draw calls; the level's original data name
     (`level.Name`, Bungie text); the data folder path; the script status; and nine lines of developer key help that
     list F2–F11, sparring and B.
   - It also shows under the pause menu, which has no background over Play.
   - Every M6 screenshot of Play passes `--no-overlay`, so the Task 12 pictures hide it.
   - This works against the milestone goal ("the game starts like a game"). It also puts original text on screen in a
     menu game, though not in a menu.
   - Fix: hide the overlay while `_menuGame` (F1 could still toggle it for developers). This goes with the developer-key
     gating in the fix list below.

3. **Exported-build readiness covers more than `Strings.Load`.**
   - Where: Strings.cs:43 and **UiSkin.cs:230** (`LoadFont`). Both turn `res://` into an OS path with
     `GlobalizePath`. In an exported build that path does not exist (the files are inside the .pck), so the menus would
     lose PT Sans and every string.
   - Task 1's review flagged both; progress.md lists only Strings.
   - Fix: read the table with `Godot.FileAccess.GetFileAsString(TablePath)`, and pass the `res://` path itself to
     `FontFile.LoadDynamicFont` (it reads through FileAccess).
   - Also record for the packaging task: an export `include_filter` for `text/*.tsv`, `fonts/*.ttf` and
     `fonts/OFL.txt`, which the OFL requires to ship with the fonts.
   - I found no other editor-only path: user:// is globalized correctly for slots, videos and screenshots.

### Minor (new ones only; the task reviews' minors are not repeated)

4. **The auto-reload switch does not apply at once.** Main.cs:631 passes `AutoReload` into `LevelWorldOptions` at level
   start, and the player's `ReloadRule` is set at spawn. Toggling it in the Gameplay tab over Play takes effect only
   at the next level, retry or load (spec Done-when 5: "apply at once"). Either push it to the player's fighter on
   `Settings.Changed`, or label the row "from the next level".
5. **The pad's Start does not close the pause menu.** `MenuInput` has no Start mapping, so the event falls through to
   PlayMode, which ignores it while paused. By modern convention Start toggles the pause; B and Esc do close it. Add
   `JoyButton.Start` to `menu_back` while the pause menu is on top, or make PauseMenu handle `PlayInput.Pause`.
6. **A slot write failure is silent to the player.** Main.cs:740-743 logs only. With `_slotFiles` null after an
   IOException in `LoadAll` (Main.cs:703-706), a whole game runs in memory and Continue shows nothing on the next start.
   A one-line HUD or menu notice, like the Controls notice, would help.
7. **The main menu's Load is enabled when every row is unavailable.** `UpdateMainMenu` counts `LoadList(...)` entries,
   which include rows greyed out as "not in this data set". Count `Available` entries instead.
8. **Stick motion reaches the menu behind a Movies video.** IntroVideo's `Skipper` takes keys, clicks and pad buttons
   but not `InputEventJoypadMotion`. The left stick still moves the Movies focus, with sounds, under the video.

## The controller's final-round list, confirmed and adjusted

| Item in progress.md | Verdict |
|---|---|
| Strings.Load reads res:// with System.IO | **Confirmed, widen**: UiSkin.LoadFont (UiSkin.cs:230) has the same problem (Important 3). |
| DeathScreen R picks by index | Confirmed (DeathScreen.cs:72 `Choose(1)`): find the `death.restart` entry by key. |
| F5/F8 act during a movie | **Confirmed, widen.** In a movie F8 also makes Esc dead: PlayMode needs `_camera.Current`, and Main's Esc needs `!_menuGame`. The player is stuck until F8 again. The developer keys F2–F4, F6–F9, Shift+F9, F11 and 1–4 are also live in story Play and Training from the menus (Task 3 Minor #1). Recommended: Main's developer keys work only when `!_menuGame` (or `Kind == Developer`), together with Important 2. Whether F11's AI overlay stays available to players is the user's call (original Oni: no such key; modern convention: debug views hidden in a release; my recommendation: hide it). |
| Fixed developer keys bindable to rebindable actions | Confirmed (ActionCatalog.cs:98: only Esc and F1–F12 are reserved). Also reserve B, G, X, [, ], P, −, =, L, backquote and keys 1–4 (Main.cs:286 bookmarks), or once the item above lands, reserve only the keys that stay live in story Play (L and backquote). |
| The look stick has no dead zone | **Adjust.** The look already has a radial 0.15 dead zone (`PadLookMath.DeadZone`, applied in `PlayCamera.PadLook`). The real defect is Task 9 Minor #1: `InputMapAdapter.cs:36` registers `look_*` with an action dead zone of 0, so after any stick motion Godot reports both opposite directions as pressed while the stick rests. This is latent because only the raw strength is read. Fix: use `ActionDeadZone` for every action (PadLook is unchanged). |
| cutscenes.md stale intro text | Confirmed (cutscenes.md:474 "plays at every interactive start"): mark it superseded by the "As built (milestone 6)" paragraph. |

## Declined to judge (outside the plan or spec, one line each)

- The AI difficulty factors (melee notice, block, dodge, weapon inaccuracy): the ruling defers them to 5b. 5b-1 and
  5b-2 are merged and read none of them, so Hard today means only more enemy health and less player health. Flag this
  for the 5b follow-up; it is not an M6 defect.
- Behaviour with a real gamepad (Task 9 Step 14) is pending the user's hands-on session.
- Export presets and packaging filters: the plan names a later packaging task. Only the code-side `res://` reads are
  judged (Important 3).
- No "game finished" state after the last level (Continue replays the final level's last save point): the spec does
  not mention it, and it is the original's behaviour.
- The headless checks (walk, duel, range, script, playthrough, ai, menu) are running separately; I did not run them as
  instructed. The 1965-test suite passing with real data is the controller's evidence.
- Task 3 Minor #3 (`CloseAll` before `StopPlay` in `QuitToMainMenu`, a one-frame mouse capture): already in the parked
  list. Not repeated as a finding.

## Assessment

**Ready to merge: With fixes.**

**Reasoning:** The models, slot safety, batch bypass and protection of the user's folder are sound and well tested.
Nothing loses or overwrites progress on the normal paths. Before the user's sign-off, three player-facing integration
gaps should close:
- a failed load strands the player in the developer picker with a live story session;
- the developer overlay and keys are live in a menu game;
- the fonts and the strings would not load in an exported build.

## Recommended final fix list

1. Load or start failure in a menu game → error dialog → `QuitToMainMenu` (Main.cs:181, 503) (Important 1).
2. Hide `DebugOverlay` and gate Main's developer keys (F2–F11, 1–4) when `_menuGame`. This covers "F5/F8 during a
   movie", the dead Esc while flying, and the overlay (Important 2).
3. Read `strings.tsv` with `Godot.FileAccess` and load the fonts from `res://` directly (Strings.cs:43, UiSkin.cs:230)
   (Important 3).
4. Reserve the remaining fixed keys for binding (ActionCatalog.cs:98). Fewer are needed once item 2 lands.
5. `look_*` action dead zone → `ActionDeadZone` (InputMapAdapter.cs:36).
6. DeathScreen R → find the `death.restart` entry by key (DeathScreen.cs:72).
7. cutscenes.md:474 → mark the 5a intro paragraph as superseded.
8. Optional, quick: auto-reload applied live or labelled (Minor 4); the pad's Start closes the pause menu (Minor 5);
   Load enabled only with an available row (Minor 7).
