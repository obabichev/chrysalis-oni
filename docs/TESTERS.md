Chrysalis — a fan-made engine for Oni (2001)
============================================

Not affiliated with Bungie or Take-Two Interactive. Requires your own copy of Oni.

Notes for testers.

(Русская версия: README-ru.txt.)

What this is
------------
Chrysalis is a fan-made engine for Oni, the 2001 action game by Bungie West, built on the Godot engine. It plays the
original levels, characters and story, read from your own copy of the game. This is an early test build for poking
around: thank you for trying it. The version label in the bottom-left corner of the main menu (for example
"v0.1.0 (1a2b3c4)") names the build; please quote it in every report.

You need your own Oni
---------------------
The build contains no game data. You need an installed copy of Oni (the original PC release; the Anniversary Edition
also works).

Installing on Windows
---------------------
1. Unzip the archive INTO your Oni folder (the folder Oni is installed in, the one that contains GameDataFolder).
   You get a new folder next to GameDataFolder:
     Oni\
       GameDataFolder\
       Chrysalis\
         Chrysalis.exe             the game
         Chrysalis.console.exe     the same game with a console window (for crash reports)
         README.txt, README-ru.txt
2. Run Chrysalis\Chrysalis.exe. It finds GameDataFolder by itself (it looks in its own folder and up to two folders
   above). Nothing in your Oni install is changed, and the original Oni.exe keeps working.
3. Windows SmartScreen may say "Windows protected your PC": click "More info", then "Run anyway".
4. The first start takes a few seconds longer: the game unpacks its .NET runtime (about 80 MB) into your local
   application data folder (%LOCALAPPDATA%) and reuses it afterwards.
If you put the Chrysalis folder somewhere else, the game asks for your Oni folder instead: choose the folder Oni is
installed in, or GameDataFolder itself. That choice is remembered; if the folder disappears later, the game says so and
asks again.
Requires 64-bit Windows 10 or 11 and a graphics card with Vulkan or Direct3D 12.

Installing on macOS
-------------------
1. Unzip the archive: you get Chrysalis.app (for Apple Silicon and Intel Macs) and this README.
2. The app is not signed with an Apple developer certificate, so macOS refuses the first start ("Apple could not
   verify..."): press Done, open System Settings > Privacy & Security, scroll down and press "Open Anyway" beside
   Chrysalis, then confirm. Once is enough.
3. On the first start the game asks for your Oni folder: choose the folder that holds GameDataFolder (a copy of the
   Windows install is fine), or GameDataFolder itself. The choice is remembered.
On a Mac, Alt below is the Option key.

Every level is open
-------------------
In this build Chapter Select can start any level from its beginning, in any save slot: choose Chapter Select in the
main menu, pick a slot (an empty one asks for the difficulty first), then the level. (Settings > Gameplay > "Unlock all
levels" switches this off, if you want to play the levels in order.)
Level 1 can also be started at the warehouse, skipping the training: the "Syndicate Warehouse" row right after it.

Challenges
----------
Two bonus levels outside the story, built for this project: main menu > Challenges > Arena (10 waves of enemies, from
one worker up to Muro, melee first) or Shooting Range (8 waves of armed enemies in a long hall, weapons and ammo laid
out). Pick a difficulty; each wave has one enemy carrying a hypo. They use no save slot and never save. Pause has
Restart; at the end a results screen shows waves cleared, time and kills.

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
Pause menu            Esc                              Info screen F1
Screenshot            F12                              Full screen Alt+Enter
A gamepad (Xbox layout) works too: the sticks move and look, A jumps, X punches, Y kicks, RT fires, Start pauses.
The game starts in borderless full screen; Alt+Enter (or Settings > Video > Display) switches to a window and back.

Debug keys
----------
The developer tools are on in this build (Settings > Gameplay > Developer tools switches them off). The text at the top
left shows the frame rate and the game's state; Shift+F2 lists its keys.
  F9          back to full health
  F8          free camera (F8 again returns to the game)
  F11         AI overlay (what each enemy sees and wants)
  F10         sparring panel in the Training Room
  `           script console (the key left of 1)
  L           character labels
  F2 / F3     wireframe / material views
  Page Up     fog mode            Page Down   draw distance
  1-4         camera bookmarks (Shift+1-4 stores one)
None of the controls above is one of these keys, so normal play never triggers them.

Saves, settings and the log
---------------------------
Everything the game writes is in one folder (still named oni-nextgen, the project's earlier name):
  %APPDATA%\Godot\app_userdata\oni-nextgen\
  (paste that into the Explorer address bar; it is usually C:\Users\<you>\AppData\Roaming\Godot\app_userdata\oni-nextgen)
  on macOS: ~/Library/Application Support/Godot/app_userdata/oni-nextgen/
settings.cfg holds the settings, saves-* the save slots, logs\godot.log the log of the last run (older runs are kept
next to it, with the date in the name), screenshots\ the F12 screenshots. Settings > Gameplay > "Open log folder" opens
the log folder.

Reporting a bug
---------------
Please send:
- what you did and what happened, and the level and difficulty (a screenshot helps: F12),
- the version label from the main menu,
- logs\godot.log from the run where it happened (copy it before starting the game again: each start begins a new log),
- if the game crashed or would not start: start Chrysalis.console.exe instead, do the same again, and copy the last
  lines of its console window (or a screenshot of them) as well,
- your Windows version and graphics card, if it is about graphics or speed.

Known gaps in this build
------------------------
- Some bosses, special effects and sounds are missing or simplified.
- The opening video plays only if ffmpeg is installed; without it the game skips it quietly.
- Not every level has been played to its end in this build.
