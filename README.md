# oni-nextgen

A non-commercial, cross-platform engine remaster for Bungie's *Oni* (2001), built with Godot 4 and C#.
**No game data is included.** You need your own copy of Oni; the engine reads its `GameDataFolder`.

## Layout
- `src/OniNextgen.Formats`: reads Oni's `.dat`/`.raw` files: levels, textures, characters, animations (no Godot dependency)
- `src/OniNextgen.Tools`: `onitool`, a CLI for inspecting game data
- `tests/OniNextgen.Formats.Tests`: unit tests, plus real-data tests that run when the env vars below are set
- `game/`: the Godot 4 (.NET) project (currently a level and character viewer)
- `docs/`: specs, plans, format notes, viewer checklists

## Setup
- .NET SDK 8 or newer, Godot 4.7.2 .NET build (`brew install --cask godot-mono`), Rider.
- The .NET SDK may be installed without admin rights into `~/.dotnet`. In that case, `export PATH="$HOME/.dotnet:$PATH" DOTNET_ROOT="$HOME/.dotnet"` before running `dotnet` or Godot.
- Environment (adjust paths to your copy):
```bash
export ONI_DATA="$HOME/dev/oni-legal-data/Oni/AE/GameDataFolder"          # viewer + onitool
export ONI_DATA_AE="$HOME/dev/oni-legal-data/Oni/AE/GameDataFolder"       # real-data tests
export ONI_DATA_VANILLA="$HOME/dev/oni-legal-data/Oni/GameDataFolder"     # real-data tests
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

The start screen has two modes:
- **Levels**: fly through a level (WASD, Q/E, right mouse to look). Placed characters stand at their spots in their idle
  pose; characters that are not present at level start are dimmed. F4 characters on/off, F5 class labels, F6 only the
  characters present at start, F7 character lighting.
- **Characters**: pick a class and an animation (type in the filter box). Space play/pause, Left/Right step a frame,
  the slider sets the speed (0.1×–2×), Loop and Root motion check boxes, L lighting, right mouse drag orbits, the wheel
  zooms, Esc goes back. Overlay animations (recoils, hits) play on top of the idle.

Scripted runs (arguments after `--`): `--level=N`, `--exit-after-load`, `--print-levels`, `--camera=x,y,z,yaw,pitch`,
`--screenshot=PATH` (needs a window), `--settle=N` (frames before the screenshot; use about 300 for a steady FPS
reading, since the first frames include shader compilation), `--character=CLASS` (or `all` with `--exit-after-load`),
`--anim=NAME`, `--frame=N`, `--orbit=yaw,pitch,distance`. Unattended runs give up after 180 s.

Caveats:
- The Godot editor builds C# with the system dotnet (`/usr/local/share/dotnet`, currently 6.0) and ignores `~/.dotnet`.
  If you change code, either install the official .NET 8 SDK `.pkg` (needs admin), or run
  `dotnet build game/OniNextgen.Game.csproj` before launching Godot.
- The scripts are bash. On Windows use Git Bash or WSL, or set variables in PowerShell: `$env:ONI_DATA="C:\path\to\GameDataFolder"`.

## Scripts
- `scripts/make-reference.sh`: one-time OniSplit reference export for the real-data tests (textures, level XML, level0
  XML and Collada, per-frame animation samples, per-level character XML)
- `scripts/viewer-smoke.sh`: loads every level of both data sets in the headless viewer (with their characters) and
  builds every character class, one result line each (28 level lines and 2 character lines)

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
