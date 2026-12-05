# Chrysalis

**A fan-made engine for Oni (2001).**

Chrysalis is a new, open engine for *Oni*, the 2001 third-person action game by Bungie West. It is written from scratch
in C# on top of [Godot 4](https://godotengine.org/) and reads the data files of the original game, so you play Oni
itself (its levels, characters, animations, scripts and sound) on a modern, cross-platform engine.

**No game data is included.** You need your own copy of Oni. Not affiliated with Bungie or Take-Two Interactive.

![The main menu of Chrysalis](docs/images/main-menu.png)

## What works

- The whole story campaign can be played from the first level to the last, with the original retail data or the
  Anniversary Edition.
- Hand-to-hand combat (combos, throws, blocks, special moves), all the weapons, enemy AI, level scripts, cutscenes,
  sound, the HUD.
- Menus, three save slots with autosaves, Chapter Select, a training room for sparring, and two bonus challenge
  levels of our own (Arena and Shooting Range).
- Keyboard and mouse or a gamepad; English and Russian interface.

It is a work in progress (version 0.1.0): expect rough edges.

## Run it from source

You need:

- your own copy of Oni (the folder that holds `GameDataFolder`);
- the [.NET SDK 8](https://dotnet.microsoft.com/download) or newer;
- [Godot 4.7.2, the .NET build](https://godotengine.org/download) (on macOS: `brew install --cask godot-mono`).

Then:

```bash
git clone https://github.com/obabichev/chrysalis-oni.git
cd chrysalis-oni

dotnet build game/OniNextgen.Game.csproj      # build the game's C# code
godot-mono --path game --import               # once: let Godot import the project's own files (font, icon)
godot-mono --path game                        # run
```

`godot-mono` is the name Homebrew gives the Godot .NET executable; elsewhere use the executable you downloaded, for
example `Godot_v4.7.2-stable_mono_win64.exe --path game`. Rebuild with `dotnet build` after changing the code.

On the first start the game asks for your Oni folder (the one holding `GameDataFolder`, or `GameDataFolder` itself) and
remembers it. You can also name it yourself:

```bash
ONI_DATA="/path/to/Oni/GameDataFolder" godot-mono --path game
```

The controls and other notes for players are in [docs/TESTERS.md](docs/TESTERS.md)
([по-русски](docs/TESTERS.ru.md)).

## Tests

```bash
dotnet test
```

runs the unit tests, which need no game data. The tests that read real levels, and the check scripts in `scripts/`, run
when `ONI_DATA_VANILLA` and `ONI_DATA_AE` point to the two data sets; see
[docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).

## Layout

| Path | What it is |
| --- | --- |
| `src/OniNextgen.Formats` | Reads Oni's `.dat`/`.raw` files: levels, textures, characters, animations, sounds. No Godot dependency. |
| `src/OniNextgen.Scripting` | The interpreter for Oni's level scripts (BSL). |
| `src/OniNextgen.Simulation` | The game rules at 60 ticks per second: movement, combat, weapons, particles, AI, level scripts, saves. No Godot dependency. |
| `src/OniNextgen.Tools` | `onitool`, a command-line tool for looking into the game data. |
| `game/` | The Godot project: rendering, sound, input, HUD and menus. |
| `tests/` | Unit tests, and tests that run against your own copy of the data. |
| `scripts/` | Check scripts and the build export. |
| `docs/` | [Developer notes](docs/DEVELOPMENT.md), notes on the game's file formats (`docs/formats/`), tester notes. |

## Legal

Chrysalis is a non-commercial fan project. *Oni* is a trademark of its owner; the game and its data belong to their
copyright holders. This repository contains engine code only: no levels, models, textures, sounds, videos, scripts or
text of the original game, and builds made from it contain none either.

The interface font is PT Sans, under the SIL Open Font License (`game/fonts/OFL.txt`).
