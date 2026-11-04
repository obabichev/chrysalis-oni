Oni Nextgen: notes for testers
==============================

(Русская версия: README-ru.txt.)

What this is
------------
Oni Nextgen is a fan remake of Oni, the 2001 action game by Bungie West, built on the Godot engine. It plays the
original levels, characters and story, read from your own copy of the game. This is an early test build: thank you
for trying it. The version label in the bottom-left corner of the main menu (for example "v0.1.0 (1a2b3c4)") names
the build; please quote it in every report.

You need your own Oni
---------------------
The build contains no game data. You need an installed copy of Oni (the original PC release; the Anniversary Edition
also works). The original release is the recommended one for this test.

On the first start the game asks for your Oni folder: choose the folder Oni is installed in (the one that contains
GameDataFolder) or GameDataFolder itself. The choice is remembered. If the folder is wrong the game says so and asks
again.

Starting on macOS
-----------------
1. Unzip, and move "Oni Nextgen.app" wherever you like (e.g. Applications).
2. The app is not notarized by Apple, so the first start is blocked ("cannot be opened" or "could not verify").
   Open System Settings > Privacy & Security, scroll down and click "Open Anyway", then confirm.
   Or, in Terminal: xattr -dr com.apple.quarantine "/path/to/Oni Nextgen.app"
3. macOS may ask whether the game may read the folder you choose (Documents, Downloads, an external drive): allow it.
Requires macOS 11 or newer (Apple Silicon or Intel).

Starting on Windows
-------------------
1. Unzip the whole folder (the .exe needs the files next to it) and run OniNextgen.exe.
2. Windows SmartScreen may say "Windows protected your PC": click "More info", then "Run anyway".
Requires 64-bit Windows 10 or 11 and a graphics card with Vulkan or Direct3D 12.

Controls (defaults; change them in Settings > Controls)
-------------------------------------------------------
Move                  W A S D (or the arrow keys)      Look        mouse
Jump                  Space                            Crouch      Shift or C
Punch                 F                                Kick        right mouse button
Fire                  left mouse button                Alt fire    middle mouse button
Walk                  Alt                              Sprint      Caps Lock
Use / pick up         Ctrl                             Reload      R
Swap weapon           Q                                Drop weapon E
Hypo                  Tab                              Objective   O
Skip a cutscene       Enter                            Key help    H
Pause menu            Esc                              Screenshot  F12
A gamepad (Xbox layout) works too: the sticks move and look, A jumps, X punches, Y kicks, RT fires, Start pauses.

Developer tools are on in this build (Settings > Gameplay > Developer tools switches them off): the text at the top left
shows the frame rate and state, F1 opens its key list. F2/F3 wireframe and material views, F4-F7 character display,
F8 free camera (F8 again returns), F9 collision, Shift+F9 navigation grid, F11 AI overlay, 1-4 camera bookmarks,
` script console, L character labels. None of the controls above is one of these keys, so normal play never triggers them.

Saves, settings and the log
---------------------------
Everything the game writes is in one folder:
  macOS:   ~/Library/Application Support/Godot/app_userdata/oni-nextgen/
  Windows: %APPDATA%\Godot\app_userdata\oni-nextgen\
settings.cfg holds the settings, saves-* the save slots, logs/godot.log the log of the last run (older runs are kept
next to it, with the date in the name). Settings > Gameplay > "Open log folder" opens the log folder.

Reporting a bug
---------------
Please send:
- what you did and what happened (a screenshot helps: F12 saves one into the screenshots folder next to the logs),
- the version label from the main menu,
- logs/godot.log from the run where it happened (copy it before starting the game again: each start begins a new log).
- if the game crashed: also the crash report, which holds what the log cannot. On macOS it is the newest file with the
  game's name in ~/Library/Logs/DiagnosticReports (the .ips file, also shown by Console.app under Crash Reports). On
  Windows, start the build's console version and copy the last lines of its window.

If a level cannot be finished
-----------------------------
Settings > Gameplay > "Unlock all levels" lets Load start any level from its beginning (in a slot that has a save).
Please report the level you were stuck in.

Known gaps in this build
------------------------
- Enemies with guns do not shoot yet, and they do not run to alarms; some bosses are missing.
- Some special effects and sounds are missing or simplified.
- Shield and cloak power-ups are counted but do nothing yet.
- The opening video plays only if ffmpeg is installed; without it the game skips it quietly.
- Not every level has been played to its end in this build.
