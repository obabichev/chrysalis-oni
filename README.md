# oni-nextgen

A non-commercial, cross-platform engine remaster for Bungie's *Oni* (2001), built with Godot 4 and C#.
**No game data is included.** You need your own copy of Oni; the engine reads its `GameDataFolder`.

## Layout
- `src/OniNextgen.Formats`: reads Oni's `.dat`/`.raw` files (no Godot dependency)
- `src/OniNextgen.Tools`: `onitool`, a CLI for inspecting game data
- `tests/OniNextgen.Formats.Tests`: unit tests, plus real-data tests that run when the env vars below are set
- `game/`: the Godot 4 (.NET) project (currently a level viewer)
- `docs/`: specs, plans, format notes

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
```

## Run the viewer
1. Build the C# first: `dotnet build game/OniNextgen.Game.csproj` (with the `~/.dotnet` PATH above if you use it).
2. Open `game/project.godot` in Godot .NET 4.7.2, or run `godot-mono --path game`.

On first run the viewer asks for your Oni folder (or its `GameDataFolder`) and remembers it. Set `ONI_DATA` to override the
saved folder, for example `ONI_DATA="$ONI_DATA_AE" godot-mono --path game`. Press F1 in the viewer for the controls.
A Godot launched from the macOS GUI does not see your shell's `ONI_DATA`, so the folder picker is used instead.

Caveats:
- The Godot editor builds C# with the system dotnet (`/usr/local/share/dotnet`, currently 6.0) and ignores `~/.dotnet`.
  Either install the official .NET 8 SDK `.pkg` (needs admin), or always run `dotnet build game/OniNextgen.Game.csproj`
  before launching Godot.
- The scripts are bash. On Windows use Git Bash or WSL, or set variables in PowerShell: `$env:ONI_DATA="C:\path\to\GameDataFolder"`.

## Scripts
- `scripts/make-reference.sh`: one-time OniSplit reference export for the real-data tests
- `scripts/viewer-smoke.sh`: loads every level of both data sets in the headless viewer, one result line per level

## onitool commands
`dotnet run --project src/OniNextgen.Tools -- [--data <folder>] <command> <level> [args]`
- `list <level> [--tag TAG]`: instance counts per tag, or the instances of one tag
- `info <level> <index|name>`: parsed fields of one instance
- `dump <level> <index|name>`: hex dump of one instance
- `export-textures <level> <outDir>`: the level's textures as PNG
- `export-obj <level> <outDir>`: the level's geometry as OBJ + MTL + PNG

`<level>` 0 means `level0_Final` (shared data; list/info/dump only). `--data` defaults to `ONI_DATA`.

## Legal
Engine code only. Never commit Bungie data, OniSplit output, or code from leaked sources.
