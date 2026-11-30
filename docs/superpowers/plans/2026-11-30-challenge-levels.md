# Challenge Levels (Arena, Shooting Range) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

> **Status: plan.** Written against `main` at `adf3a10`, reading only. Every type, method and signature named below was
> read on `main` (symbols, not lines). The class, texture and weapon names were checked against both data sets with the
> repo's own `onitool chars` and `onitool list <level> --tag TXMP` (the outputs stayed in the session scratchpad). No code
> in this plan was compiled. An implementer who has to change an interface edits this plan in place and records it as
> "Amended in Task N".

**Goal:** Two bonus levels outside the story, Arena and Shooting Range, built from our own room files. Each runs waves of real enemies from the player's data, opens from a "Challenges" menu, and never touches the save slots.

**Architecture:** A challenge file (`game/challenges/<name>.level`) is parsed into a `ChallengeLevel`. The room builder turns its boxes into the same `EnvironmentData` quads the story levels are made of. The story's own builders (`LevelGeometryBuilder`, `LevelCollisionBuilder`) then make the geometry and collision of an ordinary `Formats.Domain.Level`, and a grid rasteriser makes its one-room `LevelNavigation`. So the Godot `LevelBuilder`, `GodotCollisionWorld`, `NavSystem`, the scripted AI and the HUD run unchanged. A `LevelData` with `Challenge` set makes `LevelWorld` add a `ChallengeDirector` system. The director stands in for BSL: it spawns run-time placements through `ScriptCharacters`, forces each AI onto her (`AiBrain.Force`, as `ai2_attack` does), and ends the level with `LevelFlow.Win/Lose`. It is hashed in `StateHash`, and the save-format guard lists it as never in a story world.

**Tech Stack:** C# 12 / .NET 8 (net8.0), xUnit 2.9, Godot 4.7.2 .NET (`godot-mono`), bash 3.2+ (macOS `/bin/bash`).

**Spec:** `docs/superpowers/specs/2026-11-30-challenge-levels-design.md` (approved, binding).

## Spec issues for the controller

None of these changes the design. Each item says what the plan does where the spec cannot be built as written, or where it says nothing. Say if you want otherwise.

1. **"Difficulty is the one in Settings" (§4): Settings has no difficulty.** The Gameplay tab only shows a story slot's
   difficulty, read-only (`SettingsScreen`, `settings.gameplay.difficulty`, "Difficulty of this game"). **The plan adds a
   challenge difficulty**: `Settings.ChallengeDifficulty` (`[play] challenge_difficulty`, default Normal). The same row
   becomes an editable Easy / Normal / Hard choice whenever no story game is being played. Over a story game it stays
   read-only and shows the slot's difficulty. A change made from a challenge's pause menu takes effect at the next
   Restart. *Original vs modern:* the original had no challenge mode. Recommended: this setting. The alternative is
   asking for the difficulty each time a challenge starts, as New Game does.
2. **FPS ≥ 60 (§ Constraints, §5) cannot be measured headless.** The repo rule (and the user's) is that automated runs
   stay headless and that windows open only when the user is away. `scripts/challenges-check.sh` therefore measures FPS
   only with `CHALLENGES_FPS=1` (windowed, `--frame-stats=10 --settle=300`). Workers report FPS as **unverified**, with
   the exact command, and never open a window.
3. **"fog colour" (§1):** a `fog r,g,b` line sets the colour of `LevelWorld.Fog`. The fog's start, end and far clip keep
   `FogState.Default`'s values. **`sky r,g,b`** is the background colour, since a challenge has no sky box.
4. **Class names (§3).** Oni has no class literally called "worker". The plan picks (all present in both sets):
   - worker = `thug_wh_1..2` (the warehouse thugs);
   - guard = `comguy_1..3`;
   - Striker = `striker_easy_1..3`, `striker_med_1..2`, `striker_hard_1`;
   - Black Ops = `TCTF_lite_blackops_1`, `TCTF_swat_blackops_1`;
   - ninja = `ninja_med_1..2`, `ninja_hard_1`;
   - elite = `elite_med_1..3`;
   - sniper = `sniper_generic`;
   - heavy gunner = `tanker_med_1`;
   - Muro = `muro_generic`.

   Rejected alternatives: `security_guard_1` (the airport's civilian guards) for "guard", and `mutantmuro` (the final
   boss, body scale 1.745) for "Muro". The user decides at the Task 8 gate.
5. **Vanilla keeps classes in 14 level files, AE in level0.** `CharacterCatalog.List` finds each class's file, and the
   loader opens each of those files once. Vanilla's class pain sounds are named per class. The plan loads the
   `OnccSounds` from each class's own file, but the sound records come from the host level's `SoundLibrary`. A class
   whose sound records live only in another vanilla level file plays no pain sound, and logs it once (`SoundPlayer`'s
   missing-sound path). Accepted for now; listed under Risks.
6. **One navigation room per level** (§1 allows "one room (or a few rooms…)"): the floors' box with a 4-unit grid,
   rasterised the way ai.md §5 says the data's grids were made.
7. **Level numbers.** `LevelData.Number` seeds the AI and the R-Class draws, so each challenge carries a number ≥ 90
   (`number` line; Arena 90, Range 91), outside the story's 1–19.
8. **"Re-spawned at the nearest free spawn point" (§2)** = the character is deleted (R-Delete: no drops) and created
   again from the same run-time placement at that point, keeping its health. The point is the free one nearest her that
   she cannot see, else the nearest free one, never within 4 m of where it got stuck. A fallen enemy (out of the play
   area) is re-spawned at once.
9. **"out of the player's sight where the layout allows" (§2)** = a spawn point she has an unblocked sight line to,
   within 30 m, gives way to the nearest free point she cannot see. If every point is seen, the named one is used.
10. **"carries a hypo" (§2)** = the placement's death candy (`CharacterDrops.Hypos = 1`, dropped by R-Death in
    `CharacterLifecycle.Drop`). It is not a hypo the AI could use itself.
11. **The director is not saved** (§2 says "fingerprinted", not saved; §4 says no saves). It is in `StateHash`, and the
    test `StateManifest` lists it as `Static` ("never in a story world"). So `Snapshot.FormatVersion` does not move and
    the players' story autosaves stay valid (`StateFormatTests.Expected` must stay at whatever main holds when the work starts (6:1205e3a9babc8008 at adf3a10; the pending body-rest merge makes it format 7)).

## Global Constraints

- From the spec:
  - No Bungie data in the repo. Level descriptions are our own text files; characters, weapons, textures and sounds come from the player's data folder at run time, and AE and vanilla must both work.
  - The story levels' behaviour does not change. All story checks stay as they are: `levels-check` 54/56, `walk-levels-check` 28/30, and the saves, fights, playthrough, menu, ai, range, duel, script and walk checks.
  - The simulation stays deterministic per tick, with the story's rules: no wall clock and no unseeded `Random`. Headless runs reproduce.
  - FPS ≥ 60 after `--settle=300` on the user's M1 Max, as for the story levels (measured windowed only: Spec issue 2).
- Repo rules:
  - Never commit Bungie data, OniSplit output, screenshots, script text, sound or subtitle text. The leaked source is never searched for or copied. Never run `strings`, a disassembler or any analysis tool on `Oni.exe`.
  - `git add` takes explicit paths only, never `-A` or `.`.
  - Every commit ends with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`, written as `git commit -m "<subject>" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"`.
  - Every game run is `--headless`, with `--log-file` in a fresh temp folder and `--settings="$SCRATCH/settings.cfg" --save-root="$SCRATCH/saves"`. Never open a window and never touch `~/Library/Application Support/Godot/app_userdata/oni-nextgen`.
  - Layering: `OniNextgen.Formats` and `OniNextgen.Scripting` reference nothing of ours; `OniNextgen.Simulation` references both and never Godot; `game/` references all three.
  - `game/` has `ImplicitUsings` off and explicit `using`s. `game/src/Menus/Model/**` and `game/src/Saves/**` stay free of Godot types, because the tests compile them.
  - `TreatWarningsAsErrors` is on outside `game/`: no unread primary-constructor parameters and no unused fields.
- Workflow:
  - Work on branch `challenge-levels` in worktree `~/dev/oni-nextgen-challenges`, which the controller makes from `main`. No task creates or switches branches. Commit on the branch; the controller merges.
  - After every task that touches `game/` or `src/OniNextgen.Simulation`, rebuild the game with `dotnet build game/OniNextgen.Game.csproj` (0 errors), so the user only runs `godot-mono`.
  - Run check scripts one at a time. Leave other agents' processes alone.
  - Shell setup for every task (run with `bash`):
    ```bash
    cd ~/dev/oni-nextgen-challenges
    export PATH="$HOME/.dotnet:$PATH" DOTNET_ROOT="$HOME/.dotnet"
    export ONI_DATA_AE="$HOME/dev/oni-legal-data/Oni/AE/GameDataFolder" ONI_DATA_VANILLA="$HOME/dev/oni-legal-data/Oni/GameDataFolder"
    SCRATCH="${SCRATCH:-$TMPDIR/challenges}"; mkdir -p "$SCRATCH"
    GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
    T=tests/OniNextgen.Formats.Tests/OniNextgen.Formats.Tests.csproj
    unit() { env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test "$T" "$@"; }
    real() { dotnet test "$T" "$@"; }
    ```
    Godot hangs without `DOTNET_ROOT`.

## Review Focus

These are the five input classes most likely to break the feature without a test noticing. Each is pinned by a test in the task that owns it.

1. **A class missing in one data set**, or present but in another file (vanilla keeps `ninja_med_1` in level 12,
   `elite_med_1` in 19, `sniper_generic` in 6, `muro_generic` in 2). Expected:
   - every class the two files name loads in both sets, from its own file;
   - a missing one falls back to the nearest of its kind with a log line;
   - one with no kind at all fails the load with the file's line.

   Tests:
   - Task 4: `Substitute_picks_the_same_kind_first_then_the_family`, `A_class_with_no_stand_in_fails_naming_its_line` and the real-data test `A_challenge_loads_classes_from_every_file_that_holds_them`.
   - Task 8: `Every_class_texture_and_weapon_of_both_challenges_is_in_both_data_sets`.
2. **An enemy stuck behind cover, or fallen out.** Expected:
   - an enemy that neither came within 4 m of her nor hurt her for 30 s is re-spawned at the nearest free point;
   - one that is near her never is;
   - a fallen one is re-spawned at once;
   - a wave never hangs.

   Tests:
   - Task 3: `A_route_goes_round_low_cover_through_its_gap`.
   - Task 7: `An_enemy_that_never_comes_near_her_is_moved_to_the_nearest_free_point_after_30_seconds`, `An_enemy_near_her_is_never_moved`, `A_fallen_enemy_is_moved_back_at_once`.
   - Task 9: `The_check_fails_naming_the_enemy_that_never_reached_her`.
3. **Restart mid-wave, and pause during a wave pause.** Expected:
   - Restart builds a new world over the same level data that starts at wave 1 and agrees tick by tick with a first run (no state leaks between worlds);
   - the pause between waves counts world ticks, so a paused game (no ticks) never starts the next wave.

   Tests: Task 7 `A_restart_mid_wave_starts_again_at_wave_one_with_the_first_runs_fingerprints`; Task 6 `A_wave_ends_when_its_last_enemy_dies_and_the_next_begins_after_its_pause_in_ticks`.
4. **A challenge leaking into slots or autosaves.** Expected:
   - a challenge session never writes a slot, autosaves or suspend saves;
   - Quit goes to the Challenges list;
   - the slots stay empty, and the save root stays empty after the check.

   Tests:
   - Task 9: `PlaySessionTests.Only_story_sessions_with_a_slot_write` (extended).
   - Task 10: `scripts/menu-runs/challenge-no-slot.txt`.
   - Task 11: `challenges-check.sh`'s save-root check.
   - Task 5: `StateFormatTests.Format_version_moves_with_the_field_list` passes **unchanged** (the story save format does not move).
5. **Running on both AE and vanilla, with textures missing.** Expected:
   - both levels load and play their first waves in both sets;
   - every texture they name decodes from level 1 in both sets;
   - a texture the data lacks becomes a neutral grey with a log line, never the magenta checkerboard and never a crash.

   Tests:
   - Task 2: `A_texture_the_data_lacks_is_neutral_grey_with_a_log_line`.
   - Task 8: `Both_challenges_play_their_first_wave_in_both_data_sets`.
   - Task 11: `challenges-check.sh` (both sets, three waves each).

---

## Names chosen (both data sets checked)

| Use | Name | AE | vanilla |
|---|---|---|---|
| Konoko | `konoko_generic` | level0 | level1 |
| worker | `thug_wh_1`, `thug_wh_2` | level0 | level1 |
| guard | `comguy_1`, `comguy_2`, `comguy_3` | level0 | level1 |
| Striker | `striker_easy_1..3`, `striker_med_1..2`, `striker_hard_1` | level0 | level1, level2, level3 |
| Black Ops | `TCTF_lite_blackops_1`, `TCTF_swat_blackops_1` | level0 | level11 |
| ninja | `ninja_med_1..2`, `ninja_hard_1` | level0 | level12 |
| elite | `elite_med_1..3` | level0 | level19 |
| sniper | `sniper_generic` (idle `TANKERidle1` resolves in both) | level0 | level6 |
| heavy gunner | `tanker_med_1` | level0 | level4 |
| Muro | `muro_generic` | level0 | level2 |
| floor | `WH_CONCRETE_256` | level1 | level1 |
| walls | `WH_METWALL_BOTTOM`, `WH_INTWALL` | level1 | level1 |
| crate | `CRATE_A1` | level1 | level1 |
| low cover | `COVCRATE_1` | level1 | level1 |
| pillar | `CONCRETE_11` | level1 | level1 |
| platform | `WH_PLATFORM` | level1 | level1 |
| weapons | `w1_tap`, `w2_sap`, `w3_phr`, `w5_sbg`, `w6_vdg`, `w7_scc`, `w8_mbo`, `w9_scr` | level0 armory | level0 armory |

All the textures are TXMP instances of `level1_Final.dat` in both sets, so the host level is 1 (`NamedTextures.Load` looks in the level file, then level0).

## File Structure

**Create:**

Simulation:
- `src/OniNextgen.Simulation/Challenges/ChallengeLevel.cs`: the parsed level (shapes, lights, points, items, waves) and its records.
- `src/OniNextgen.Simulation/Challenges/ChallengeParser.cs`: the file reader and `ChallengeFormatException` (file + line).
- `src/OniNextgen.Simulation/Challenges/ChallengeRoomBuilder.cs`: boxes → `EnvironmentData` quads (tiled, lit, planar UVs) → `Level` (geometry, collision, shots, sight, bounds, neutral texture); `BoxWorld` for the tests.
- `src/OniNextgen.Simulation/Challenges/ChallengeNavBuilder.cs`: floors and obstacles → one `NavRoom` with a 4-unit `NavGrid` (impassable, near-wall, danger, border rings).
- `src/OniNextgen.Simulation/Challenges/ChallengeData.cs`: `ChallengeAssets`, `ChallengeData.Create` (→ `LevelData`), `ChallengeClasses` (catalogue, substitutes, loading per file, sounds), `ChallengeDataLoader.Load`.
- `src/OniNextgen.Simulation/Challenges/ChallengeDirector.cs`: the wave director (`ILevelSystem`), `WaveEnemy`, `ChallengeSummary`, `ChallengeBanner`.
- `src/OniNextgen.Simulation/Challenges/ChallengeCheck.cs`: the headless check's driver (invincible player; reach, then kill).

Game:
- `game/challenges/arena.level`, `game/challenges/range.level`: our two levels.
- `game/src/Main.Challenges.cs`: `partial class Main`, holding the challenge load, start, pause menu, results, restart and Challenges list.
- `game/src/ChallengeHud.cs`: the wave banner and enemies-left line.
- `game/src/Menus/ChallengesScreen.cs`: the list (Arena, Shooting Range).
- `game/src/Menus/ChallengeResultsScreen.cs`: victory or defeat, waves, time, kills; Again and Menu.
- `game/src/Menus/Model/ChallengeCatalog.cs`: ids, string keys, time formatting, the difficulty setting's names (pure C#).

Scripts and docs:
- `scripts/challenges-check.sh`: the headless check (both levels, both sets) and the opt-in windowed FPS check.
- `scripts/menu-runs/challenge-no-slot.txt`: the menu run proving no slot is touched.
- `docs/formats/challenge-levels.md`: the file format, the director's rules and the check.

Tests:
- `tests/OniNextgen.Formats.Tests/Challenges/ChallengeParserTests.cs`, `ChallengeRoomTests.cs`, `ChallengeNavTests.cs`, `ChallengeDataTests.cs`, `ChallengeWorldTests.cs`, `ChallengeDirectorTests.cs`, `ChallengeHuntTests.cs`, `ChallengeFilesTests.cs`, `ChallengeCheckTests.cs`.
- `tests/OniNextgen.Formats.Tests/Menus/ChallengeCatalogTests.cs`.
- `tests/OniNextgen.Formats.Tests/Support/ChallengeWorlds.cs`: the unit test rooms and worlds.
- `tests/OniNextgen.Formats.Tests/RealDataTests/ChallengeRealDataTests.cs`.

**Modify:**

Simulation:
- `src/OniNextgen.Simulation/Level/LevelData.cs`: `LevelData.Challenge`; `LevelDataLoader.LoadAiSettings` becomes `internal`.
- `src/OniNextgen.Simulation/Level/LevelWorld.cs`: add the director for challenge data; `LevelWorld.Challenge`.
- `src/OniNextgen.Simulation/Level/ScriptCharacters.cs`: `SpawnPlacement(CharacterPlacement)`.

Game:
- `game/src/Saves/PlaySession.cs`: `PlayModeKind.Challenge`.
- `game/src/PlayMode.cs`: a challenge fades out on death like a story game; `ChallengeCheck`; the HUD.
- `game/src/Main.cs`: start a challenge from the arguments; `StartPlay`'s options; the branches in `OnLevelWon`, `OnDeathFaded`, `ShowPauseMenu`, `QuitToMainMenu`, `ShowMainMenu`, `OpenMenuFromArgs`, `ScreenOf`; reporting the check.
- `game/src/ViewerArgs.cs`: `--challenge=NAME`, `--challenge-check=WAVES`.
- `game/src/Menus/MainMenu.cs`: the Challenges button.
- `game/src/Menus/PauseMenu.cs`: an id list for a challenge (Resume, Restart, Moves, Help, Settings, Quit).
- `game/src/Menus/Model/MenuScreenIds.cs`: `challenges`, `challenge-results`.
- `game/src/Settings.cs`, `game/src/Menus/SettingsScreen.cs`: the challenge difficulty.
- `game/text/strings.tsv`: the English and Russian strings.
- `game/export_presets.cfg`: `challenges/*.level` in both presets.

Tests, scripts and docs:
- `tests/OniNextgen.Formats.Tests/Saves/State/StateManifest.Lists.cs`: list the director as never in a story world.
- `tests/OniNextgen.Formats.Tests/Saves/PlaySessionTests.cs`, `Viewer/ViewerArgsTests.cs`, `Menus/MenuScreenIdTests.cs`: the new cases.
- `scripts/all-checks.sh`: run `challenges`.
- `README.md`: one line under the game's menu entries.

---

## Task 1: The level file format and parser

**Files:**
- Create: `src/OniNextgen.Simulation/Challenges/ChallengeLevel.cs`, `src/OniNextgen.Simulation/Challenges/ChallengeParser.cs`, `docs/formats/challenge-levels.md`
- Test: `tests/OniNextgen.Formats.Tests/Challenges/ChallengeParserTests.cs`

**Interfaces:**
- Consumes: `OniSpace.Scale` (0.1 m per Oni unit).
- Produces:
  - `ChallengeParser.Parse(string text, string file) → ChallengeLevel`; positions in Oni units, pause in ticks.
  - `ChallengeFormatException(string file, int line, string message) : FormatException`, with `File` and `Line`.
  - Records `ChallengeLevel`, `ChallengeShape`, `ChallengeLight`, `ChallengePoint`, `ChallengeItem`, `ChallengeEnemy`, `ChallengeWave`, and enums `ChallengeShapeKind`, `ChallengeLightKind`, `ChallengeItemKind`.
  - Constants `ChallengeLevel.PlayerClass = "konoko_generic"`, `FirstNumber = 90`, `DefaultPauseTicks = 300`.

- [ ] **Step 1: Write the failing test**

`tests/OniNextgen.Formats.Tests/Challenges/ChallengeParserTests.cs`:

```csharp
using System.Numerics;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Challenges;

/// <summary>The challenge level file (docs/formats/challenge-levels.md; challenge spec §1, §2): good input, and bad input named by file and line.</summary>
public class ChallengeParserTests
{
    // Lines: 1 name, 2 number, 3 host, 4 sky, 5 floor, 6 box, 7-9 lights, 10-11 spawn points, 12 player_start,
    // 13-14 items, 15 restock, 16 wave 1, 17-18 its enemies, 19 pause, 20 wave 2, 21 its enemy.
    private const string Valid = """
        name test
        number 90
        host 1
        sky 0.1,0.2,0.3
        floor at=0,-1,0 size=10,1,10 tex=FLOOR uv=0.25
        box at=2,0,2 size=1,1,1 tex=CRATE_A1
        light ambient color=0.5,0.5,0.5
        light point at=0,5,0 color=1,0.9,0.8 range=12
        light sun dir=0,-2,0 color=0.2,0.2,0.2
        spawn north at=0,0,-4 facing=0
        spawn east at=4,0,0 facing=270
        player_start at=0,0,4 facing=180
        item weapon w1_tap at=1,0.5,3
        item hypo at=-1,0.5,3
        restock ammo at=0,0.5,2
        wave 1
          spawn a class=thug_wh_1 at=north
          spawn b class=comguy_1 at=east weapon=w1_tap combat=2 melee=4 health=50
          pause 2.5
        wave 2
          spawn c class=muro_generic at=north hypo=yes weapon=none
        """;

    [Fact]
    public void A_small_room_parses_with_its_waves_in_Oni_units()
    {
        var level = ChallengeParser.Parse(Valid, "test.level");
        Assert.Equal(("test", 90, 1), (level.Name, level.Number, level.HostLevel));
        Assert.Equal(new Vector3(0.1f, 0.2f, 0.3f), level.Sky);
        Assert.Null(level.Fog);
        var floor = level.Shapes[0];
        Assert.Equal((ChallengeShapeKind.Floor, new Vector3(0, -10, 0), new Vector3(100, 10, 100), "FLOOR", 0.25f),
            (floor.Kind, floor.At, floor.Size, floor.Texture, floor.UvScale));
        Assert.Equal((new Vector3(-50, -10, -50), new Vector3(50, 0, 50)), (floor.Min, floor.Max));
        Assert.Equal(0.5f, level.Shapes[1].UvScale);   // the default
        Assert.Equal(0f, level.FloorTop);
        Assert.Equal(new[] { ChallengeLightKind.Ambient, ChallengeLightKind.Point, ChallengeLightKind.Sun }, level.Lights.Select(l => l.Kind));
        Assert.Equal(120f, level.Lights[1].Range);
        Assert.Equal(new Vector3(0, -1, 0), level.Lights[2].Direction);   // normalised
        Assert.Equal(new[] { "north", "east" }, level.SpawnPoints.Select(p => p.Name));
        Assert.Equal((new Vector3(40, 0, 0), 270f), (level.SpawnPoint("east").At, level.SpawnPoint("east").FacingDegrees));
        Assert.Equal((new Vector3(0, 0, 40), 180f), (level.PlayerStart.At, level.PlayerStart.FacingDegrees));
        Assert.Equal((ChallengeItemKind.Weapon, "w1_tap", new Vector3(10, 5, 30)), (level.Items[0].Kind, level.Items[0].Weapon, level.Items[0].At));
        Assert.Equal(ChallengeItemKind.Hypo, level.Items[1].Kind);
        Assert.Equal(ChallengeItemKind.Ammo, Assert.Single(level.Restock).Kind);
        Assert.Equal(2, level.Waves.Count);
        var first = level.Waves[0];
        Assert.Equal((1, 150, 16), (first.Number, first.PauseTicks, first.Line));
        Assert.Equal(new[] { "a", "b" }, first.Enemies.Select(e => e.Name));
        Assert.True(first.Enemies[0].Hypo);   // none marked: the first carries it
        Assert.False(first.Enemies[1].Hypo);
        var b = first.Enemies[1];
        Assert.Equal(("comguy_1", "east", "w1_tap", 2, 4, 50, 18), (b.ClassName, b.SpawnPoint, b.Weapon, b.CombatId, b.MeleeId, b.ExtraHealth, b.Line));
        var c = Assert.Single(level.Waves[1].Enemies);
        Assert.Equal((true, (string?)null, (int?)null, ChallengeLevel.DefaultPauseTicks), (c.Hypo, c.Weapon, c.CombatId, level.Waves[1].PauseTicks));
    }

    [Theory]
    [InlineData("number 90", "number 12", 2, "story level")]
    [InlineData("size=1,1,1", "size=1,1", 6, "is not x,y,z")]
    [InlineData("tex=CRATE_A1", "tex=CRATE-A1", 6, "is not a name")]
    [InlineData("tex=CRATE_A1", "tex=CRATE_A1 colour=1,1,1", 6, "unknown attribute colour=")]
    [InlineData("spawn c class=muro_generic at=north", "spawn c class=muro_generic at=south", 21, "no spawn point 'south'")]
    [InlineData("wave 2", "wave 3", 20, "out of order")]
    [InlineData("host 1", "door at=0,0,0", 3, "unknown statement 'door'")]
    [InlineData("spawn east at=4,0,0 facing=270", "spawn north at=4,0,0 facing=270", 11, "defined twice")]
    [InlineData("player_start at=0,0,4 facing=180", "# no start", 21, "no player_start")]
    [InlineData("range=12", "range=0", 8, "range must be positive")]
    public void Errors_name_the_file_and_line(string from, string to, int line, string fragment)
    {
        var e = Assert.Throws<ChallengeFormatException>(() => ChallengeParser.Parse(Valid.Replace(from, to), "test.level"));
        Assert.Equal(("test.level", line), (e.File, e.Line));
        Assert.Contains(fragment, e.Message);
        Assert.StartsWith($"test.level line {line}: ", e.Message);
    }

    [Fact]
    public void Two_hypo_carriers_in_a_wave_are_an_error_at_the_second()
    {
        string text = Valid.Replace("spawn a class=thug_wh_1 at=north", "spawn a class=thug_wh_1 at=north hypo=yes")
            .Replace("combat=2", "combat=2 hypo=yes");
        var e = Assert.Throws<ChallengeFormatException>(() => ChallengeParser.Parse(text, "test.level"));
        Assert.Equal(18, e.Line);
        Assert.Contains("second hypo carrier (a carries it)", e.Message);
    }

    [Fact]
    public void Only_wave_spawn_and_pause_lines_may_follow_the_first_wave()
    {
        var e = Assert.Throws<ChallengeFormatException>(() => ChallengeParser.Parse(Valid + "\nitem ammo at=0,0,0", "test.level"));
        Assert.Equal(22, e.Line);
        Assert.Contains("after the waves began", e.Message);
    }

    [Fact]
    public void A_wave_without_enemies_is_an_error_at_its_line()
    {
        var e = Assert.Throws<ChallengeFormatException>(() => ChallengeParser.Parse(Valid + "\nwave 3", "test.level"));
        Assert.Equal(22, e.Line);
        Assert.Contains("wave 3 has no enemies", e.Message);
    }
}
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `unit --filter "FullyQualifiedName~ChallengeParserTests"`
Expected: build FAIL, `error CS0246: The type or namespace name 'ChallengeParser' could not be found`.

- [ ] **Step 3: Write the level records**

`src/OniNextgen.Simulation/Challenges/ChallengeLevel.cs`:

```csharp
using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>What a challenge shape is (challenge spec §1). Every one is an axis-aligned box.</summary>
public enum ChallengeShapeKind { Floor, Wall, Box, Pillar, LowCover, Platform }

/// <summary>
/// One box of a challenge room, in Oni units (the file's metres × 10). <see cref="At"/> is the centre of its bottom face,
/// <see cref="Size"/> its full extent, <see cref="Texture"/> a TXMP name without the prefix (from the player's data) and
/// <see cref="UvScale"/> the texture's repeats per metre.
/// </summary>
public sealed record ChallengeShape(ChallengeShapeKind Kind, Vector3 At, Vector3 Size, string Texture, float UvScale, int Line)
{
    public Vector3 Min => new(At.X - Size.X / 2, At.Y, At.Z - Size.Z / 2);
    public Vector3 Max => new(At.X + Size.X / 2, At.Y + Size.Y, At.Z + Size.Z / 2);

    /// <summary>Walls, crates, pillars, low cover and platforms stand on the floor and block walking; floors are walked on.</summary>
    public bool Obstacle => Kind != ChallengeShapeKind.Floor;
}

public enum ChallengeLightKind { Ambient, Point, Sun }

/// <summary>
/// A light baked into the room's vertex colours: ambient (its colour), point (position and range in Oni units) or sun
/// (the unit direction it shines along). Colours are 0–1 per channel; their sum is clamped.
/// </summary>
public sealed record ChallengeLight(ChallengeLightKind Kind, Vector3 Color, Vector3 At, Vector3 Direction, float Range, int Line);

/// <summary>A named spot on the floor (Oni units) and a facing in degrees, as CHAR objects face (0: +Z).</summary>
public sealed record ChallengePoint(string Name, Vector3 At, float FacingDegrees, int Line);

public enum ChallengeItemKind { Weapon, Ammo, Cell, Hypo, Shield }

/// <summary>An item lying at the start (<c>item</c>) or put down after each wave (<c>restock</c>); <see cref="Weapon"/> names a weapon class.</summary>
public sealed record ChallengeItem(ChallengeItemKind Kind, string? Weapon, Vector3 At, float FacingDegrees, int Line);

/// <summary>
/// One enemy of a wave: its name (unique in the wave), class, spawn point, weapon (null: none), whether it carries the
/// wave's hypo, its CMBT and MELE ids (null: the class's defaults) and extra health.
/// </summary>
public sealed record ChallengeEnemy(string Name, string ClassName, string SpawnPoint, string? Weapon, bool Hypo, int? CombatId,
    int? MeleeId, int ExtraHealth, int Line);

/// <summary>A wave: its enemies (exactly one carries the hypo once parsed) and the pause after it, in 60 Hz ticks.</summary>
public sealed record ChallengeWave(int Number, IReadOnlyList<ChallengeEnemy> Enemies, int PauseTicks, int Line);

/// <summary>
/// A challenge level (challenge spec §1–§3), read by <see cref="ChallengeParser"/> from our own text file: the room's
/// boxes and lights, the spawn points, her start, the items, the restock spots and the waves. <see cref="HostLevel"/> is
/// the level file the textures are looked up in (then level0); <see cref="Number"/> (90 and up) seeds the AI as a level
/// number would.
/// </summary>
public sealed record ChallengeLevel(string Name, int Number, int HostLevel, Vector3 Sky, Vector3? Fog, IReadOnlyList<ChallengeShape> Shapes,
    IReadOnlyList<ChallengeLight> Lights, IReadOnlyList<ChallengePoint> SpawnPoints, ChallengePoint PlayerStart, IReadOnlyList<ChallengeItem> Items,
    IReadOnlyList<ChallengeItem> Restock, IReadOnlyList<ChallengeWave> Waves)
{
    /// <summary>Konoko's class: she starts as every story level's player does.</summary>
    public const string PlayerClass = "konoko_generic";

    /// <summary>Challenge numbers start here, past the story's levels 1–19.</summary>
    public const int FirstNumber = 90;

    /// <summary>The pause after a wave when its <c>pause</c> line is missing: 5 s (spec §2).</summary>
    public const int DefaultPauseTicks = 300;

    public ChallengePoint SpawnPoint(string name) => SpawnPoints.First(p => p.Name == name);

    /// <summary>The highest floor top (Oni units): the room's ground.</summary>
    public float FloorTop => Shapes.Where(s => s.Kind == ChallengeShapeKind.Floor).Max(s => s.Max.Y);
}
```

- [ ] **Step 4: Write the parser**

`src/OniNextgen.Simulation/Challenges/ChallengeParser.cs`:

```csharp
using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using OniNextgen.Formats.Domain;

namespace OniNextgen.Simulation;

/// <summary>A challenge level file that does not read, with the file and line it failed at.</summary>
public sealed class ChallengeFormatException(string file, int line, string message) : FormatException($"{file} line {line}: {message}")
{
    public string File { get; } = file;
    public int Line { get; } = line;
}

/// <summary>
/// Reads a challenge level file (docs/formats/challenge-levels.md). It is our own text: one statement per line, <c>#</c>
/// starts a comment, attributes are <c>key=value</c>, vectors <c>x,y,z</c> in metres (stored in Oni units, ×
/// <see cref="UnitsPerMetre"/>), angles in degrees, pauses in seconds (stored in ticks). Every error names the file and
/// the line.
/// </summary>
public static partial class ChallengeParser
{
    public static readonly float UnitsPerMetre = 1 / OniSpace.Scale;

    private static readonly Dictionary<string, ChallengeShapeKind> ShapeWords = new(StringComparer.Ordinal)
    {
        ["floor"] = ChallengeShapeKind.Floor, ["wall"] = ChallengeShapeKind.Wall, ["box"] = ChallengeShapeKind.Box,
        ["pillar"] = ChallengeShapeKind.Pillar, ["low_cover"] = ChallengeShapeKind.LowCover, ["platform"] = ChallengeShapeKind.Platform,
    };

    private static readonly Dictionary<string, ChallengeItemKind> ItemWords = new(StringComparer.Ordinal)
    {
        ["weapon"] = ChallengeItemKind.Weapon, ["ammo"] = ChallengeItemKind.Ammo, ["cell"] = ChallengeItemKind.Cell,
        ["hypo"] = ChallengeItemKind.Hypo, ["shield"] = ChallengeItemKind.Shield,
    };

    [GeneratedRegex("^[A-Za-z0-9_]+$", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();

    public static ChallengeLevel Parse(string text, string file)
    {
        string? name = null;
        int? number = null;
        int host = 1, waveLine = 0, pause = ChallengeLevel.DefaultPauseTicks, last = 1;
        var sky = new Vector3(0.05f, 0.06f, 0.08f);
        Vector3? fog = null;
        ChallengePoint? start = null;
        var shapes = new List<ChallengeShape>();
        var lights = new List<ChallengeLight>();
        var points = new List<ChallengePoint>();
        var items = new List<ChallengeItem>();
        var restock = new List<ChallengeItem>();
        var waves = new List<ChallengeWave>();
        List<ChallengeEnemy>? enemies = null;

        void CloseWave()
        {
            if (enemies is null) return;
            if (enemies.Count == 0) throw new ChallengeFormatException(file, waveLine, $"wave {waves.Count + 1} has no enemies");
            var carriers = enemies.Where(e => e.Hypo).ToList();
            if (carriers.Count > 1)
                throw new ChallengeFormatException(file, carriers[1].Line, $"wave {waves.Count + 1} has a second hypo carrier ({carriers[0].Name} carries it)");
            if (carriers.Count == 0) enemies[0] = enemies[0] with { Hypo = true };
            waves.Add(new ChallengeWave(waves.Count + 1, enemies, pause, waveLine));
            enemies = null;
        }

        string[] rows = text.Split('\n');
        for (int i = 0; i < rows.Length; i++)
        {
            string row = rows[i];
            int hash = row.IndexOf('#');
            if (hash >= 0) row = row[..hash];
            string[] words = row.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) continue;
            last = i + 1;
            var s = new Statement(file, i + 1, words);
            if (enemies is not null && words[0] is not ("wave" or "spawn" or "pause"))
                throw s.Error($"'{words[0]}' after the waves began: only wave, spawn and pause lines may follow");
            switch (words[0])
            {
                case "name":
                    s.Only();
                    name = s.Word(s.Single());
                    break;
                case "number":
                    s.Only();
                    number = s.Int(s.Single(), "number");
                    if (number < ChallengeLevel.FirstNumber)
                        throw s.Error($"number {number} is in the story levels' range: challenges are {ChallengeLevel.FirstNumber} and up");
                    break;
                case "host":
                    s.Only();
                    host = s.Int(s.Single(), "host");
                    if (host < 1) throw s.Error("host must be a level number (1 and up)");
                    break;
                case "sky":
                    s.Only();
                    sky = s.Colour(s.Single());
                    break;
                case "fog":
                    s.Only();
                    fog = s.Colour(s.Single());
                    break;
                case var word when ShapeWords.TryGetValue(word, out var kind):
                {
                    s.Positionals(0);
                    s.Only("at", "size", "tex", "uv");
                    var size = s.Vector("size");
                    if (size.X <= 0 || size.Y <= 0 || size.Z <= 0) throw s.Error("size must be positive on every axis");
                    float uv = s.Float("uv", 0.5f);
                    if (uv <= 0) throw s.Error("uv must be positive");
                    shapes.Add(new ChallengeShape(kind, s.Vector("at"), size, s.Name("tex"), uv, s.Line));
                    break;
                }
                case "light":
                    lights.Add(Light(s));
                    break;
                case "spawn" when enemies is null:
                {
                    string point = s.Word(s.Single());
                    s.Only("at", "facing");
                    if (points.Any(p => p.Name == point)) throw s.Error($"spawn point {point} is defined twice");
                    points.Add(new ChallengePoint(point, s.Vector("at"), s.Float("facing", 0), s.Line));
                    break;
                }
                case "spawn":
                    enemies!.Add(Enemy(s, points, enemies));
                    break;
                case "player_start":
                    s.Positionals(0);
                    s.Only("at", "facing");
                    if (start is not null) throw s.Error("a second player_start");
                    start = new ChallengePoint("player_start", s.Vector("at"), s.Float("facing", 0), s.Line);
                    break;
                case "item":
                    items.Add(Item(s, allowWeapon: true));
                    break;
                case "restock":
                    restock.Add(Item(s, allowWeapon: false));
                    break;
                case "wave":
                {
                    s.Only();
                    CloseWave();
                    int n = s.Int(s.Single(), "wave");
                    if (n != waves.Count + 1) throw s.Error($"wave {n} out of order: expected wave {waves.Count + 1}");
                    enemies = new List<ChallengeEnemy>();
                    waveLine = s.Line;
                    pause = ChallengeLevel.DefaultPauseTicks;
                    break;
                }
                case "pause":
                {
                    s.Only();
                    if (enemies is null) throw s.Error("pause outside a wave");
                    float seconds = s.FloatValue(s.Single(), "pause");
                    if (seconds < 0) throw s.Error("pause must not be negative");
                    pause = (int)MathF.Round(seconds * 60);
                    break;
                }
                default:
                    throw s.Error($"unknown statement '{words[0]}'");
            }
        }
        CloseWave();
        if (name is null) throw new ChallengeFormatException(file, 1, "no name line");
        if (number is null) throw new ChallengeFormatException(file, 1, "no number line");
        if (start is null) throw new ChallengeFormatException(file, last, "no player_start line");
        if (shapes.All(sh => sh.Kind != ChallengeShapeKind.Floor)) throw new ChallengeFormatException(file, last, "no floor");
        if (waves.Count == 0) throw new ChallengeFormatException(file, last, "no wave");
        return new ChallengeLevel(name, number.Value, host, sky, fog, shapes, lights, points, start, items, restock, waves);
    }

    private static ChallengeLight Light(Statement s)
    {
        string kind = s.Single();
        switch (kind)
        {
            case "ambient":
                s.Only("color");
                return new ChallengeLight(ChallengeLightKind.Ambient, s.ColourAttribute("color"), Vector3.Zero, Vector3.Zero, 0, s.Line);
            case "point":
            {
                s.Only("at", "color", "range");
                float range = s.Float("range") * UnitsPerMetre;
                if (range <= 0) throw s.Error("range must be positive");
                return new ChallengeLight(ChallengeLightKind.Point, s.ColourAttribute("color"), s.Vector("at"), Vector3.Zero, range, s.Line);
            }
            case "sun":
            {
                s.Only("dir", "color");
                var direction = s.Vector("dir", metres: false);
                if (direction == Vector3.Zero) throw s.Error("dir must not be zero");
                return new ChallengeLight(ChallengeLightKind.Sun, s.ColourAttribute("color"), Vector3.Zero, Vector3.Normalize(direction), 0, s.Line);
            }
            default:
                throw s.Error($"unknown light '{kind}' (ambient, point or sun)");
        }
    }

    private static ChallengeEnemy Enemy(Statement s, List<ChallengePoint> points, List<ChallengeEnemy> wave)
    {
        string name = s.Word(s.Single());
        s.Only("class", "at", "weapon", "hypo", "combat", "melee", "health");
        if (wave.Any(e => e.Name == name)) throw s.Error($"enemy {name} twice in this wave");
        string at = s.Name("at");
        if (points.All(p => p.Name != at))
            throw s.Error($"no spawn point '{at}' (defined: {string.Join(", ", points.Select(p => p.Name))})");
        string? weapon = s.Optional("weapon") is { } w && w != "none" ? s.Word(w) : null;
        bool hypo = s.Optional("hypo") switch
        {
            null or "no" => false,
            "yes" => true,
            var v => throw s.Error($"hypo={v}: yes or no"),
        };
        int? combat = s.Optional("combat") is { } c ? s.Int(c, "combat") : null;
        int? melee = s.Optional("melee") is { } m ? s.Int(m, "melee") : null;
        int health = s.Optional("health") is { } h ? s.Int(h, "health") : 0;
        return new ChallengeEnemy(name, s.Name("class"), at, weapon, hypo, combat, melee, health, s.Line);
    }

    private static ChallengeItem Item(Statement s, bool allowWeapon)
    {
        var words = s.PositionalWords;
        string first = words.Count == 0 ? "" : words[0];
        if (!ItemWords.TryGetValue(first, out var kind) || (kind == ChallengeItemKind.Weapon && !allowWeapon))
            throw s.Error($"'{first}': expected {(allowWeapon ? "weapon NAME, ammo, cell, hypo or shield" : "ammo, cell, hypo or shield")}");
        string? weapon = null;
        if (kind == ChallengeItemKind.Weapon)
        {
            if (words.Count != 2) throw s.Error("item weapon needs the weapon's name");
            weapon = s.Word(words[1]);
        }
        else if (words.Count != 1) throw s.Error($"{first} takes no name");
        s.Only("at", "facing");
        return new ChallengeItem(kind, weapon, s.Vector("at"), s.Float("facing", 0), s.Line);
    }

    /// <summary>One line: its words before the attributes and its <c>key=value</c> attributes.</summary>
    private sealed class Statement
    {
        private readonly string _file;
        private readonly Dictionary<string, string> _attributes = new(StringComparer.Ordinal);

        public Statement(string file, int line, string[] words)
        {
            _file = file;
            Line = line;
            var positional = new List<string>();
            foreach (string w in words.Skip(1))
            {
                int eq = w.IndexOf('=');
                if (eq < 0)
                {
                    positional.Add(w);
                    continue;
                }
                if (!_attributes.TryAdd(w[..eq], w[(eq + 1)..])) throw Error($"{w[..eq]}= given twice");
            }
            PositionalWords = positional;
        }

        public int Line { get; }

        public IReadOnlyList<string> PositionalWords { get; }

        public ChallengeFormatException Error(string message) => new(_file, Line, message);

        public void Positionals(int count)
        {
            if (PositionalWords.Count != count) throw Error($"expected {count} word(s) before the attributes, got {PositionalWords.Count}");
        }

        public string Single()
        {
            Positionals(1);
            return PositionalWords[0];
        }

        public void Only(params string[] keys)
        {
            foreach (string key in _attributes.Keys)
                if (Array.IndexOf(keys, key) < 0)
                    throw Error(keys.Length == 0 ? $"unknown attribute {key}= (this line takes none)" : $"unknown attribute {key}= (known: {string.Join(", ", keys)})");
        }

        public string? Optional(string key) => _attributes.GetValueOrDefault(key);

        public string Required(string key) => _attributes.TryGetValue(key, out var value) ? value : throw Error($"missing {key}=");

        public string Word(string text) => NamePattern().IsMatch(text) ? text : throw Error($"'{text}' is not a name (letters, digits and _)");

        public string Name(string key) => Word(Required(key));

        public int Int(string text, string what) =>
            int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int v) ? v : throw Error($"{what} '{text}' is not a whole number");

        public float FloatValue(string text, string what) =>
            float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && float.IsFinite(v) ? v : throw Error($"{what} '{text}' is not a number");

        public float Float(string key, float? fallback = null) =>
            Optional(key) is { } text ? FloatValue(text, key + "=") : fallback ?? throw Error($"missing {key}=");

        public Vector3 Vector(string key, bool metres = true) => Triple(Required(key), key + "=") * (metres ? UnitsPerMetre : 1);

        public Vector3 Colour(string text)
        {
            var c = Triple(text, "colour");
            if (c.X < 0 || c.Y < 0 || c.Z < 0) throw Error("a colour is three numbers from 0 up (1 = full)");
            return c;
        }

        public Vector3 ColourAttribute(string key) => Colour(Required(key));

        private Vector3 Triple(string text, string what)
        {
            string[] parts = text.Split(',');
            if (parts.Length != 3) throw Error($"{what} '{text}' is not x,y,z");
            return new Vector3(FloatValue(parts[0], what), FloatValue(parts[1], what), FloatValue(parts[2], what));
        }
    }
}
```

- [ ] **Step 5: Run the test to verify it passes**

Run: `unit --filter "FullyQualifiedName~ChallengeParserTests"`
Expected: PASS (14 tests).

- [ ] **Step 6: Write the format document**

`docs/formats/challenge-levels.md` (our own format; Task 11 adds the check's section):

````markdown
# Challenge levels (our own format)

Bonus levels outside the story (challenge spec `docs/superpowers/specs/2026-11-30-challenge-levels-design.md`): a room
built from boxes and a fixed list of waves, in `game/challenges/<name>.level`. Nothing in these files comes from the game
data: textures, characters, weapons and sounds are named, and found in the player's data folder at run time.

## Syntax

One statement per line; `#` starts a comment; attributes are `key=value` (no spaces around `=`); vectors are `x,y,z`
without spaces, in **metres** (Oni units = metres × 10; +Y up, the CHAR convention: facing 0 looks along +Z, 90 along
+X); colours `r,g,b` from 0 (1 is full); pauses in seconds. Errors name the file and line.

| Statement | Meaning |
|---|---|
| `name NAME` | the level's id (`arena`) |
| `number N` | 90 and up; seeds the AI as a level number would |
| `host N` | the level file whose textures (then level0's) the shapes use; default 1 |
| `sky r,g,b` | the background colour |
| `fog r,g,b` | the fog colour (its start and end stay the engine's) |
| `floor`/`wall`/`box`/`pillar`/`low_cover`/`platform at=x,y,z size=w,h,d tex=NAME [uv=F]` | an axis-aligned box: `at` is the centre of its **bottom** face, `size` its full extent, `tex` a TXMP name without the prefix, `uv` repeats per metre (default 0.5) |
| `light ambient color=r,g,b` | added everywhere |
| `light point at=x,y,z color=r,g,b range=M` | falls off as (1 − d / range)², times the facing |
| `light sun dir=x,y,z color=r,g,b` | the direction it shines along, times the facing |
| `spawn NAME at=x,y,z [facing=D]` | a spawn point (before the first wave) |
| `player_start at=x,y,z [facing=D]` | Konoko's start (class `konoko_generic`, unarmed) |
| `item weapon NAME at=…` / `item ammo\|cell\|hypo\|shield at=…` | lying at the start |
| `restock ammo\|cell\|hypo at=…` | put down after every wave but the last, unless one of that kind already lies within 1 m |
| `wave N` | waves count from 1, in order; only `spawn` and `pause` lines follow |
| `spawn NAME class=C at=POINT [weapon=W\|none] [hypo=yes\|no] [combat=N] [melee=N] [health=N]` | an enemy (inside a wave) |
| `pause S` | the pause after this wave (default 5) |

Exactly one enemy per wave carries the hypo (dropped at its death); with none marked, the first does.

## How a level is built

- **Geometry**: every box face but the bottom becomes quads of at most 4 × 4 m (so the vertex light reads), wound as
  Oni's (counter-clockwise from outside), with planar UVs (`uv` per metre) and the lights baked into the vertex colours.
  The story's `LevelGeometryBuilder` and `LevelCollisionBuilder` make the drawn groups and the character, shot and sight
  collision from them. A texture the data lacks is a neutral grey, with a log line.
- **Navigation**: one room over the floors, a 4-unit grid with origin two cells outside its box (as the data's): cells off
  the floor are danger with four border rings inward, cells within 2 units of a box higher than a step are impassable,
  their clear neighbours near wall (ai.md §5).
````

- [ ] **Step 7: Commit**

```bash
git add src/OniNextgen.Simulation/Challenges/ChallengeLevel.cs src/OniNextgen.Simulation/Challenges/ChallengeParser.cs \
  tests/OniNextgen.Formats.Tests/Challenges/ChallengeParserTests.cs docs/formats/challenge-levels.md
git commit -m "Challenge levels: our own room and wave file format, parsed with line-numbered errors" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

## Task 2: Room builder: geometry, collision, lighting

**Files:**
- Create: `src/OniNextgen.Simulation/Challenges/ChallengeRoomBuilder.cs`
- Test: `tests/OniNextgen.Formats.Tests/Challenges/ChallengeRoomTests.cs`

**Interfaces:**
- Consumes:
  - `EnvironmentData(Vector3[] Points, Vector2[] TexCoords, GunkQuad[] Quads, ushort[] QuadTextures)`.
  - `GunkQuad(P0..P3, T0..T3, C0..C3, GunkFlags Flags, int ObjectId)`.
  - `LevelGeometryBuilder.Build(EnvironmentData, string context, Action<string>? onSkippedQuad, LevelPieces? = null)`.
  - `LevelCollisionBuilder.Build(EnvironmentData, …)`, `.BuildShots(EnvironmentData, IReadOnlyList<string?> textureNames, …)`, `.BuildSight(EnvironmentData, …)`.
  - `Formats.Domain.Level` (init-only), `Texture` record, `BoxCollisionWorld.Add(min, max, texture)`.
- Produces:
  - `ChallengeRoomBuilder.Build(ChallengeLevel level, IReadOnlyDictionary<string, Texture> textures, Action<string> log) → Level`; `textures` is keyed by full TXMP name, case ignored.
  - `ChallengeRoomBuilder.Environment(ChallengeLevel, IReadOnlyList<string> textureOrder) → EnvironmentData`.
  - `ChallengeRoomBuilder.TextureOrder(ChallengeLevel) → IReadOnlyList<string>`.
  - `ChallengeRoomBuilder.Light(ChallengeLevel, Vector3 at, Vector3 normal) → uint` (0x00RRGGBB).
  - `ChallengeRoomBuilder.Faces(Vector3 min, Vector3 max)`.
  - `ChallengeRoomBuilder.BoxWorld(ChallengeLevel) → BoxCollisionWorld`.
  - `ChallengeRoomBuilder.Neutral` (Texture), `ChallengeRoomBuilder.TileUnits = 40`.

- [ ] **Step 1: Write the failing test**

`tests/OniNextgen.Formats.Tests/Challenges/ChallengeRoomTests.cs`:

```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Textures;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Challenges;

/// <summary>The room builder (challenge spec §1): boxes become the story's quads, collision, shot and sight geometry and baked light.</summary>
public class ChallengeRoomTests
{
    // An 8 × 8 m floor (top at 0), a wall along its north edge, a 1 m crate.
    private const string Room = """
        name room
        number 90
        floor at=0,-1,0 size=8,1,8 tex=FLOOR uv=0.5
        wall at=0,-1,-4.5 size=8,4,1 tex=WALL
        box at=2,0,2 size=1,1,1 tex=CRATE
        light ambient color=0.5,0.5,0.5
        spawn north at=0,0,-3
        player_start at=0,0,3 facing=180
        wave 1
          spawn a class=konoko_generic at=north
        """;

    private static ChallengeLevel Level(string text = Room) => ChallengeParser.Parse(text, "room.level");

    private static Texture Plain(string name) => new(name, 4, 4, new byte[64], TextureFlags.None, false);

    private static Dictionary<string, Texture> All(params string[] names) =>
        names.ToDictionary(n => "TXMP" + n, Plain, StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void Each_face_turns_away_from_its_box_and_none_faces_down()
    {
        var min = new Vector3(-10, 0, -20);
        var max = new Vector3(10, 30, 20);
        var centre = (min + max) / 2;
        var faces = ChallengeRoomBuilder.Faces(min, max).ToList();
        Assert.Equal(5, faces.Count);
        foreach (var (origin, a, b, normal) in faces)
        {
            Assert.Equal(1f, Vector3.Dot(Vector3.Normalize(Vector3.Cross(a, b)), normal), 4);   // corners O, O+A, O+A+B, O+B wind counter-clockwise from outside
            Assert.True(Vector3.Dot(normal, origin + (a + b) / 2 - centre) > 0);
            Assert.NotEqual(-1f, normal.Y);
        }
    }

    [Fact]
    public void Faces_are_cut_into_tiles_of_at_most_4_m_with_planar_uvs()
    {
        var level = Level();
        var env = ChallengeRoomBuilder.Environment(level, ChallengeRoomBuilder.TextureOrder(level));
        // Floor: top 2 × 2, four sides 2 × 1 each = 12; wall: top 2, its ends 1 + 1, its long sides 2 + 2 = 8; crate: 5.
        Assert.Equal(25, env.Quads.Length);
        Assert.Equal(env.Quads.Length, env.QuadTextures.Length);
        var first = env.Quads[0];   // the floor's top, its corner at (-40, 0, -40) units
        Assert.Equal(new Vector3(-40, 0, -40), env.Points[first.P0]);
        Assert.True(Vector2.Distance(new Vector2(-2, -2), env.TexCoords[first.T0]) < 1e-4f);   // -4 m × 0.5 repeats per metre
        Assert.Equal(Formats.Templates.GunkFlags.Horizontal, first.Flags);
        Assert.Equal(new[] { "FLOOR", "WALL", "CRATE" }, ChallengeRoomBuilder.TextureOrder(level));
    }

    [Fact]
    public void The_level_collides_shoots_and_blocks_sight_where_it_is_drawn()
    {
        var log = new List<string>();
        var level = ChallengeRoomBuilder.Build(Level(), All("FLOOR", "WALL", "CRATE"), log.Add);
        Assert.Empty(log);
        Assert.Equal(50, level.Geometry.TriangleCount);
        Assert.Equal(3, level.Geometry.Groups.Count);
        Assert.Equal(50, level.Collision.TriangleCount);
        Assert.Equal(50, level.ShotCollision.TriangleCount);
        Assert.Equal(50, level.SightCollision.TriangleCount);
        Assert.Equal(new[] { "CRATE", "FLOOR", "WALL" }, level.ShotCollision.FaceTextures.OfType<string>().Distinct().Order());
        Assert.Equal(new[] { "TXMPFLOOR", "TXMPWALL", "TXMPCRATE" }, level.TextureNames);
        Assert.Equal((new Vector3(-40, -10, -50), new Vector3(40, 30, 40)), (level.BoundsMin, level.BoundsMax));
        Assert.NotNull(level.Environment);
        // Engine metres for the collision, as the loader builds it: the floor's top is at y 0.
        Assert.Contains(level.Collision.Faces, p => Vector3.Distance(p, new Vector3(-4, 0, -4)) < 1e-4f);
    }

    [Fact]
    public void The_box_world_has_the_same_floors()
    {
        var world = ChallengeRoomBuilder.BoxWorld(Level());
        Assert.Equal(0f, world.FindFloor(new Vector3(0, 5, 0), 10, 50));
        Assert.Equal(10f, world.FindFloor(new Vector3(20, 15, 20), 10, 50));   // the crate's top, 1 m
    }

    [Fact]
    public void A_texture_the_data_lacks_is_neutral_grey_with_a_log_line()
    {
        var log = new List<string>();
        var level = ChallengeRoomBuilder.Build(Level(), All("FLOOR", "WALL"), log.Add);
        Assert.Same(ChallengeRoomBuilder.Neutral, level.Textures[2]);
        Assert.NotNull(level.Textures[0]);
        Assert.Equal(128, ChallengeRoomBuilder.Neutral.Rgba[0]);
        Assert.Contains(log, l => l.Contains("CRATE") && l.Contains("neutral"));
    }

    [Theory]
    [InlineData("light ambient color=0.5,0.5,0.5", 0f, 1f, 0x808080u)]
    [InlineData("light point at=0,5,0 color=1,1,1 range=10", 0f, 1f, 0x404040u)]   // 50 units of 100: (1 - 0.5)² = 0.25
    [InlineData("light point at=0,5,0 color=1,1,1 range=10", 1f, 0f, 0x000000u)]   // a wall facing +X: the light is straight above
    [InlineData("light sun dir=0,-1,0 color=1,0.5,0", 0f, 1f, 0xFF8000u)]
    [InlineData("light sun dir=0,-1,0 color=1,1,1", 1f, 0f, 0x000000u)]
    public void Vertex_light_is_ambient_plus_facing_point_and_sun_light(string light, float nx, float ny, uint expected)
    {
        var level = Level(Room.Replace("light ambient color=0.5,0.5,0.5", light));
        Assert.Equal(expected, ChallengeRoomBuilder.Light(level, Vector3.Zero, new Vector3(nx, ny, 0)));
    }
}
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `unit --filter "FullyQualifiedName~ChallengeRoomTests"`
Expected: build FAIL, `CS0103: The name 'ChallengeRoomBuilder' does not exist in the current context`.

- [ ] **Step 3: Write the builder**

`src/OniNextgen.Simulation/Challenges/ChallengeRoomBuilder.cs`:

```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Textures;

namespace OniNextgen.Simulation;

/// <summary>
/// Builds a challenge room (challenge spec §1) through the paths the story levels take. Every box face but the bottom
/// becomes level quads (<see cref="GunkQuad"/>): tiles of at most <see cref="TileUnits"/>, wound as Oni's (counter-
/// clockwise seen from outside), with planar UVs and the level's lights baked into their vertex colours. The story's
/// <see cref="LevelGeometryBuilder"/> and <see cref="LevelCollisionBuilder"/> then make the drawn groups and the
/// character, shot and sight collision, and <see cref="ChallengeNavBuilder"/> makes the navigation. Nothing is invisible
/// or passable: every quad collides, stops shots and blocks sight.
/// </summary>
public static class ChallengeRoomBuilder
{
    /// <summary>The largest tile, in Oni units (4 m): the vertex light is sampled at least this often.</summary>
    public const float TileUnits = 40;

    /// <summary>What a texture the data lacks becomes (spec §1: "a neutral fallback"): 8 × 8 mid grey, not the viewer's magenta checkerboard.</summary>
    public static readonly Texture Neutral = new("challenge_neutral", 8, 8,
        Enumerable.Repeat(new byte[] { 128, 128, 128, 255 }, 64).SelectMany(b => b).ToArray(), TextureFlags.None, false);

    /// <summary>The level: geometry, collision, navigation, bounds and the textures in <see cref="TextureOrder"/>'s slots.</summary>
    /// <param name="textures">Decoded textures keyed by full TXMP name (<c>TXMPCRATE_A1</c>), case ignored.</param>
    /// <param name="log">One line per texture the data lacks, and per quad the geometry builder skipped.</param>
    public static Level Build(ChallengeLevel level, IReadOnlyDictionary<string, Texture> textures, Action<string> log)
    {
        var order = TextureOrder(level);
        var env = Environment(level, order);
        var names = order.Select(n => (string?)("TXMP" + n)).ToArray();
        var slots = new Texture?[order.Count];
        for (int i = 0; i < order.Count; i++)
        {
            if (textures.TryGetValue("TXMP" + order[i], out var texture)) slots[i] = texture;
            else
            {
                slots[i] = Neutral;
                log($"challenge {level.Name}: texture {order[i]} is not in the data; a neutral grey stands in");
            }
        }
        var issues = new List<LoadIssue>();
        var min = new Vector3(level.Shapes.Min(s => s.Min.X), level.Shapes.Min(s => s.Min.Y), level.Shapes.Min(s => s.Min.Z));
        var max = new Vector3(level.Shapes.Max(s => s.Max.X), level.Shapes.Max(s => s.Max.Y), level.Shapes.Max(s => s.Max.Z));
        return new Level
        {
            Number = level.Number,
            Name = level.Name,
            Geometry = LevelGeometryBuilder.Build(env, $"challenge {level.Name}", m =>
            {
                issues.Add(new LoadIssue(m));
                log(m);
            }),
            Textures = slots,
            TextureNames = names,
            Issues = issues,
            UnresolvedPlaceholders = Array.Empty<string>(),
            Collision = LevelCollisionBuilder.Build(env),
            ShotCollision = LevelCollisionBuilder.BuildShots(env, names),
            SightCollision = LevelCollisionBuilder.BuildSight(env),
            Navigation = LevelNavigation.Empty,   // Task 3: ChallengeNavBuilder.Build(level)
            Environment = env,
            BoundsMin = min,
            BoundsMax = max,
        };
    }

    /// <summary>The distinct texture names in order of first use (case ignored): the level's texture slots.</summary>
    public static IReadOnlyList<string> TextureOrder(ChallengeLevel level) =>
        level.Shapes.Select(s => s.Texture).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The room's quads (Oni units): each shape's faces, tiled, in shape order.</summary>
    public static EnvironmentData Environment(ChallengeLevel level, IReadOnlyList<string> textureOrder)
    {
        var points = new List<Vector3>();
        var uvs = new List<Vector2>();
        var quads = new List<GunkQuad>();
        var slots = new List<ushort>();
        foreach (var shape in level.Shapes)
        {
            ushort slot = (ushort)textureOrder.ToList().FindIndex(n => string.Equals(n, shape.Texture, StringComparison.OrdinalIgnoreCase));
            foreach (var (origin, a, b, normal) in Faces(shape.Min, shape.Max))
            {
                int na = Tiles(a.Length()), nb = Tiles(b.Length());
                var flags = MathF.Abs(normal.Y) > 0.5f ? GunkFlags.Horizontal : GunkFlags.Vertical;
                for (int i = 0; i < na; i++)
                for (int j = 0; j < nb; j++)
                {
                    var o = origin + a * i / na + b * j / nb;
                    var corners = new[] { o, o + a / na, o + a / na + b / nb, o + b / nb };
                    int first = points.Count;
                    var light = new uint[4];
                    for (int c = 0; c < 4; c++)
                    {
                        points.Add(corners[c]);
                        uvs.Add(Uv(corners[c], normal, shape.UvScale));
                        light[c] = Light(level, corners[c], normal);
                    }
                    quads.Add(new GunkQuad(first, first + 1, first + 2, first + 3, first, first + 1, first + 2, first + 3,
                        light[0], light[1], light[2], light[3], flags, 0));
                    slots.Add(slot);
                }
            }
        }
        return new EnvironmentData(points.ToArray(), uvs.ToArray(), quads.ToArray(), slots.ToArray());
    }

    /// <summary>
    /// A box's faces but the bottom one (nothing is ever seen from below in a challenge room): origin O and edges A, B
    /// with A × B along the outward normal, so the corners O, O+A, O+A+B, O+B wind counter-clockwise from outside (Oni's
    /// front faces).
    /// </summary>
    public static IEnumerable<(Vector3 Origin, Vector3 A, Vector3 B, Vector3 Normal)> Faces(Vector3 min, Vector3 max)
    {
        var d = max - min;
        yield return (new Vector3(min.X, max.Y, min.Z), new Vector3(0, 0, d.Z), new Vector3(d.X, 0, 0), Vector3.UnitY);
        yield return (new Vector3(max.X, min.Y, min.Z), new Vector3(0, d.Y, 0), new Vector3(0, 0, d.Z), Vector3.UnitX);
        yield return (min, new Vector3(0, 0, d.Z), new Vector3(0, d.Y, 0), -Vector3.UnitX);
        yield return (new Vector3(min.X, min.Y, max.Z), new Vector3(d.X, 0, 0), new Vector3(0, d.Y, 0), Vector3.UnitZ);
        yield return (min, new Vector3(0, d.Y, 0), new Vector3(d.X, 0, 0), -Vector3.UnitZ);
    }

    private static int Tiles(float length) => Math.Max(1, (int)MathF.Ceiling(length / TileUnits - 1e-4f));

    /// <summary>Planar UVs in metres × repeats per metre: X–Z on floors and tops, the wall's run and −height on sides (V grows downward, as Oni's).</summary>
    private static Vector2 Uv(Vector3 p, Vector3 normal, float perMetre)
    {
        var m = p * OniSpace.Scale;
        var uv = MathF.Abs(normal.Y) > 0.5f ? new Vector2(m.X, m.Z)
            : MathF.Abs(normal.X) > 0.5f ? new Vector2(m.Z, -m.Y)
            : new Vector2(m.X, -m.Y);
        return uv * perMetre;
    }

    /// <summary>
    /// The baked light at <paramref name="at"/> on a face turned to <paramref name="normal"/> (0x00RRGGBB): the ambient
    /// colours, plus each point light × max(0, n·l) × (1 − d / range)², plus each sun × max(0, −n·dir), clamped to 1. A
    /// level without lights is lit at full.
    /// </summary>
    public static uint Light(ChallengeLevel level, Vector3 at, Vector3 normal)
    {
        var sum = level.Lights.Count == 0 ? Vector3.One : Vector3.Zero;
        foreach (var light in level.Lights)
        {
            switch (light.Kind)
            {
                case ChallengeLightKind.Ambient:
                    sum += light.Color;
                    break;
                case ChallengeLightKind.Sun:
                    sum += light.Color * MathF.Max(0, -Vector3.Dot(normal, light.Direction));
                    break;
                default:
                {
                    var to = light.At - at;
                    float d = to.Length();
                    if (d >= light.Range) break;
                    float facing = d < 1e-3f ? 1 : MathF.Max(0, Vector3.Dot(normal, to / d));
                    float falloff = 1 - d / light.Range;
                    sum += light.Color * facing * falloff * falloff;
                    break;
                }
            }
        }
        static uint Channel(float v) => (uint)Math.Clamp((int)MathF.Round(v * 255), 0, 255);
        return Channel(sum.X) << 16 | Channel(sum.Y) << 8 | Channel(sum.Z);
    }

    /// <summary>The room as boxes (Oni units), for the tests and the real-data checks (no Godot): every shape, its texture on its faces.</summary>
    public static BoxCollisionWorld BoxWorld(ChallengeLevel level)
    {
        var world = new BoxCollisionWorld();
        foreach (var s in level.Shapes) world.Add(s.Min, s.Max, s.Texture);
        return world;
    }
}
```

- [ ] **Step 4: Run the test to verify it passes**

Run: `unit --filter "FullyQualifiedName~ChallengeRoomTests"`
Expected: PASS (10 tests). If `The_level_collides_shoots_and_blocks_sight_where_it_is_drawn` fails on the counts, print `level.Collision.TriangleCount`. A wrong count means a quad carries a flag in `LevelCollisionBuilder.NoCharacterCollision` (only `Horizontal` and `Vertical` may be set). Do not change the expected 50.

- [ ] **Step 5: Commit**

```bash
git add src/OniNextgen.Simulation/Challenges/ChallengeRoomBuilder.cs tests/OniNextgen.Formats.Tests/Challenges/ChallengeRoomTests.cs
git commit -m "Challenge levels: boxes become the story's quads, collision and baked light, with a neutral grey for missing textures" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

## Task 3: Room builder: navigation

**Files:**
- Create: `src/OniNextgen.Simulation/Challenges/ChallengeNavBuilder.cs`
- Modify: `src/OniNextgen.Simulation/Challenges/ChallengeRoomBuilder.cs` (`Navigation = ChallengeNavBuilder.Build(level)`)
- Test: `tests/OniNextgen.Formats.Tests/Challenges/ChallengeNavTests.cs`

**Interfaces:**
- Consumes:
  - `NavGrid(int width, int depth, float cellSize, Vector2 origin, NavCellType[] cells)`; its `Origin` is the centre of cell (0, 0), in Oni (x, z).
  - `NavRoom(int Index, BnvFlags Flags, Vector3 Min, Vector3 Max, NavGrid? Grid, Vector4 StairPlane, float StairHeight, int[] Connections)`.
  - `LevelNavigation(rooms, connections)`.
  - `NavGraph.Build(LevelNavigation, IReadOnlyList<DoorState>)`, `NavLocator.RoomAt(Vector3, int)`, `NavPlanner(NavGraph, NavLocator, INavOverlay).Plan(from, to, who)`.
  - `RoomGridSearch(int maxCells).Find(grid, from, to, blocked, allowImpassable, waypoints)`.
- Produces:
  - `ChallengeNavBuilder.Build(ChallengeLevel) → LevelNavigation` (one `BnvFlags.Room` room, no connections).
  - Constants `ChallengeNavBuilder.CellSize = 4`, `OriginCells = 2`, `Inflate = 2`, `StepUp = 4`, `RoomHeight = 300`.

- [ ] **Step 1: Write the failing test**

`tests/OniNextgen.Formats.Tests/Challenges/ChallengeNavTests.cs`:

```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Challenges;

/// <summary>A challenge room's navigation (challenge spec §1): one room with a grid the story's search and planner run on unchanged.</summary>
public class ChallengeNavTests
{
    // A 20 × 20 m floor; a 1 m high wall of low cover from x -10 to 2 m across the middle (a gap from x 2 to 10 m); a crate.
    private const string Room = """
        name nav
        number 90
        floor at=0,-1,0 size=20,1,20 tex=F
        low_cover at=-4,0,0 size=12,1,1 tex=C
        box at=5,0,-6 size=1,1,1 tex=C
        spawn north at=0,0,-8
        player_start at=0,0,8
        wave 1
          spawn a class=konoko_generic at=north
        """;

    private static (ChallengeLevel Level, NavGrid Grid) Build()
    {
        var level = ChallengeParser.Parse(Room, "nav.level");
        var nav = ChallengeNavBuilder.Build(level);
        var room = Assert.Single(nav.Rooms);
        Assert.Equal(Formats.Templates.BnvFlags.Room, room.Flags);
        Assert.Empty(nav.Connections);
        return (level, room.Grid!);
    }

    private static NavCellType At(NavGrid grid, float x, float z)
    {
        Assert.True(grid.TryCellAt(new Vector2(x, z), out int cx, out int cz));
        return grid[cx, cz];
    }

    [Fact]
    public void The_grid_covers_the_floor_with_the_datas_origin_and_cell_size()
    {
        var (_, grid) = Build();
        Assert.Equal((55, 55, 4f), (grid.Width, grid.Depth, grid.CellSize));   // 200 / 4 + 1 + 2 × 2
        Assert.Equal(new Vector2(-108, -108), grid.Origin);                    // the floor's corner, two cells out
        Assert.Equal(NavCellType.Danger, grid[0, 0]);                          // off the floor
        Assert.Equal(NavCellType.Border4, At(grid, -100, 60));                 // the floor's edge: the first ring
        Assert.Equal(NavCellType.Border1, At(grid, -88, 60));                  // the fourth ring
        Assert.Equal(NavCellType.Clear, At(grid, 0, 60));
    }

    [Fact]
    public void Boxes_are_impassable_with_a_near_wall_ring()
    {
        var (_, grid) = Build();
        Assert.Equal(NavCellType.Impassable, At(grid, 50, -60));   // the crate
        Assert.Equal(NavCellType.Impassable, At(grid, -40, 0));    // the low cover blocks walking
        Assert.Equal(NavCellType.NearWall, At(grid, 50, -68));     // the cell next to the crate's
        Assert.Equal(NavCellType.Clear, At(grid, 60, 0));          // the gap
    }

    [Fact]
    public void A_route_goes_round_low_cover_through_its_gap()
    {
        var (_, grid) = Build();
        var search = new RoomGridSearch(grid.Cells.Length);
        var waypoints = new List<Vector2>();
        var status = search.Find(grid, new Vector2(0, 80), new Vector2(0, -80), null, false, waypoints);
        Assert.Equal(NavSearchStatus.Found, status);
        Assert.Contains(waypoints, w => w.X > 20);   // through the gap, x 20..100
        Assert.All(waypoints, w => Assert.NotEqual(NavCellType.Impassable, At(grid, w.X, w.Y)));
    }

    [Fact]
    public void The_planner_locates_her_and_routes_to_a_spawn_point()
    {
        var (level, _) = Build();
        var graph = NavGraph.Build(ChallengeNavBuilder.Build(level), Array.Empty<DoorState>());
        Assert.False(graph.IsEmpty);
        var locator = new NavLocator(graph);
        Assert.Equal(0, locator.RoomAt(level.PlayerStart.At));
        var planner = new NavPlanner(graph, locator, new StaticNavOverlay(graph));
        var plan = planner.Plan(level.PlayerStart.At, level.SpawnPoint("north").At, null);
        Assert.Equal(NavFailure.None, plan.Failure);
        Assert.NotNull(plan.Route);
    }

    [Fact]
    public void The_built_level_carries_the_navigation()
    {
        var level = ChallengeParser.Parse(Room, "nav.level");
        Assert.Equal(55 * 55, ChallengeRoomBuilder.Build(level, new Dictionary<string, Texture>(), _ => { }).Navigation.CellCount);
    }
}
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `unit --filter "FullyQualifiedName~ChallengeNavTests"`
Expected: build FAIL, `CS0103: The name 'ChallengeNavBuilder' does not exist in the current context`.

- [ ] **Step 3: Write the navigation builder**

`src/OniNextgen.Simulation/Challenges/ChallengeNavBuilder.cs`:

```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// A challenge room's navigation (challenge spec §1): one room (a node of the path graph) over the floors' box with a grid
/// made the way ai.md §5 says the data's grids were. The grid has 4-unit cells, its origin two cells outside the box, and
/// one cell per corner rounded. Cells off every floor are danger and their clear neighbours four border rings inward;
/// cells within <see cref="Inflate"/> of a box higher than a step are impassable and their clear neighbours near wall. The
/// story's <see cref="RoomGridSearch"/>, <see cref="NavPlanner"/> and <see cref="NavSystem"/> run on it unchanged.
/// </summary>
public static class ChallengeNavBuilder
{
    public const float CellSize = 4;
    public const int OriginCells = 2;

    /// <summary>A box's footprint grows by half a cell (Oni units): the data's grids round corners to the nearest cell centre.</summary>
    public const float Inflate = 2;

    /// <summary>What a character steps onto without a jump (Oni units; <see cref="ControllerSettings.StepUp"/>'s default).</summary>
    public const float StepUp = 4;

    /// <summary>The room's height above the floor (Oni units): high enough for a jump off a platform.</summary>
    public const float RoomHeight = 300;

    public static LevelNavigation Build(ChallengeLevel level)
    {
        var floors = level.Shapes.Where(s => s.Kind == ChallengeShapeKind.Floor).ToList();
        if (floors.Count == 0) return LevelNavigation.Empty;
        float floorY = level.FloorTop;
        var min = new Vector3(floors.Min(f => f.Min.X), floorY, floors.Min(f => f.Min.Z));
        var max = new Vector3(floors.Max(f => f.Max.X), floorY + RoomHeight, floors.Max(f => f.Max.Z));
        int width = (int)MathF.Floor((max.X - min.X) / CellSize) + 1 + 2 * OriginCells;
        int depth = (int)MathF.Floor((max.Z - min.Z) / CellSize) + 1 + 2 * OriginCells;
        var origin = new Vector2(min.X - OriginCells * CellSize, min.Z - OriginCells * CellSize);
        var obstacles = level.Shapes.Where(s => s.Obstacle && s.Max.Y > floorY + StepUp).ToList();
        var cells = new NavCellType[width * depth];
        for (int z = 0; z < depth; z++)
        for (int x = 0; x < width; x++)
        {
            var c = origin + new Vector2(x * CellSize, z * CellSize);
            cells[z * width + x] = !floors.Any(f => Inside(f, c, 0)) ? NavCellType.Danger
                : obstacles.Any(o => Inside(o, c, Inflate)) ? NavCellType.Impassable
                : NavCellType.Clear;
        }
        Rings(cells, width, depth);
        var grid = new NavGrid(width, depth, CellSize, origin, cells);
        var room = new NavRoom(0, BnvFlags.Room, min, max, grid, Vector4.Zero, 0, Array.Empty<int>());
        return new LevelNavigation(new[] { room }, Array.Empty<NavConnection>());
    }

    private static bool Inside(ChallengeShape s, Vector2 c, float pad) =>
        c.X >= s.Min.X - pad && c.X <= s.Max.X + pad && c.Y >= s.Min.Z - pad && c.Y <= s.Max.Z + pad;

    /// <summary>Clear cells next to danger become border 4 → 1 (four rings, ai.md §5); then clear cells next to impassable ones become near wall.</summary>
    private static void Rings(NavCellType[] cells, int width, int depth)
    {
        var from = NavCellType.Danger;
        foreach (var ring in new[] { NavCellType.Border4, NavCellType.Border3, NavCellType.Border2, NavCellType.Border1 })
        {
            var marked = Enumerable.Range(0, cells.Length)
                .Where(i => cells[i] == NavCellType.Clear && Neighbours(i, width, depth).Any(n => cells[n] == from)).ToList();
            foreach (int i in marked) cells[i] = ring;
            from = ring;
        }
        var near = Enumerable.Range(0, cells.Length)
            .Where(i => cells[i] == NavCellType.Clear && Neighbours(i, width, depth).Any(n => cells[n] == NavCellType.Impassable)).ToList();
        foreach (int i in near) cells[i] = NavCellType.NearWall;
    }

    private static IEnumerable<int> Neighbours(int i, int width, int depth)
    {
        int x = i % width, z = i / width;
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
            if ((dx != 0 || dz != 0) && x + dx >= 0 && x + dx < width && z + dz >= 0 && z + dz < depth)
                yield return (z + dz) * width + x + dx;
    }
}
```

In `ChallengeRoomBuilder.Build`, replace the line `Navigation = LevelNavigation.Empty,   // Task 3: ChallengeNavBuilder.Build(level)` with `Navigation = ChallengeNavBuilder.Build(level),`.

- [ ] **Step 4: Run the tests to verify they pass**

Run: `unit --filter "FullyQualifiedName~ChallengeNavTests|FullyQualifiedName~ChallengeRoomTests"`
Expected: PASS (15 tests). The ring cells assume that `-100` lies in the floor's first cell column. If `Border4` reads `Clear`, print `grid.TryCellAt` for x −100. The origin must be −108 (cell 0's centre), which puts cell 2's centre at −100 on the floor's edge. Fix the origin, not the test.

- [ ] **Step 5: Commit**

```bash
git add src/OniNextgen.Simulation/Challenges/ChallengeNavBuilder.cs src/OniNextgen.Simulation/Challenges/ChallengeRoomBuilder.cs \
  tests/OniNextgen.Formats.Tests/Challenges/ChallengeNavTests.cs
git commit -m "Challenge levels: one navigation room with a grid made as the data's, so the story's search and planner route in it" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

## Task 4: Challenge data: classes from any file, textures, profiles → `LevelData`

**Files:**
- Create: `src/OniNextgen.Simulation/Challenges/ChallengeData.cs`
- Modify: `src/OniNextgen.Simulation/Level/LevelData.cs` (`LevelData.Challenge`; `LevelDataLoader.LoadAiSettings` `private` → `internal`)
- Test: `tests/OniNextgen.Formats.Tests/Challenges/ChallengeDataTests.cs`, `tests/OniNextgen.Formats.Tests/RealDataTests/ChallengeRealDataTests.cs`

**Interfaces:**
- Consumes:
  - `CharacterCatalog.List(GameData) → IReadOnlyList<CharacterClassEntry(Name, Level)>` (level0 first, then levels in order).
  - `GameData.OpenFiles(int)`, `CharacterLoader.Find(LevelFiles, string)`.
  - `CombatClassLoader.Load(LevelFiles, InstanceRef, LoadOptions?, IDictionary<InstanceRef, Animation>?, CharacterLoadCache?)`.
  - `FighterSetup.From(CombatClass)`, `NamedTextures.Load(LevelFiles, IEnumerable<string>)`, `InterfaceLoader.Load(LevelFiles, LoadOptions?)`.
  - `GameSoundSourcesLoader.Load(GameData, LevelFiles, IEnumerable<string>)`, `SoundLibraryLoader.Load(GameData, int, LoadOptions?)`, `GameTextLoader.Load(GameData, int, string?, LoadOptions?)`.
  - `ParticleLibrary.Load(records, roots, impacts, extraNames)`, as `LevelDataLoader.Load` calls it.
  - `LevelDataLoader.LoadAiSettings(InstanceFile, LoadOptions)`.
- Produces:
  - `LevelData.Challenge : ChallengeLevel?`.
  - `ChallengeAssets` (record of what a challenge's `LevelData` carries besides the room).
  - `ChallengeData.Create(ChallengeLevel, Level, ChallengeAssets) → LevelData`, `ChallengeData.PlayerPlacement(ChallengeLevel)`, `ChallengeData.Weapons(...)`, `ChallengeData.PowerUps(...)`, `ChallengeData.Kind(ChallengeItemKind) → PowerUpKind`.
  - `ChallengeClasses.Substitute(string, IEnumerable<string>) → string?`, `ChallengeClasses.Resolve(ChallengeLevel, IReadOnlyCollection<string>, Action<string>) → ChallengeLevel`.
  - `ChallengeDataLoader.Load(GameData data, ChallengeLevel level, Armory armory, Action<string> log, string? textEncoding = null, LoadOptions? load = null) → LevelData`.

- [ ] **Step 1: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Challenges/ChallengeDataTests.cs`:

```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Challenges;

/// <summary>What a challenge's LevelData holds (challenge spec §1, §2) and how a class missing in the data is stood in for.</summary>
public class ChallengeDataTests
{
    private const string Room = """
        name data
        number 91
        floor at=0,-1,0 size=10,1,10 tex=F
        spawn north at=0,0,-4
        player_start at=1,0,4 facing=180
        item weapon pistol at=0,0.5,3 facing=90
        item cell at=1,0.5,3
        item hypo at=2,0.5,3
        wave 1
          spawn a class=striker_med_9 at=north
          spawn b class=konoko_generic at=north
        """;

    [Fact]
    public void Substitute_picks_the_same_kind_first_then_the_family()
    {
        var available = new[] { "striker_easy_1", "striker_med_2", "striker_med_1", "TCTF_lite_1", "konoko_generic" };
        Assert.Equal("striker_med_1", ChallengeClasses.Substitute("striker_med_9", available));
        Assert.Equal("striker_easy_1", ChallengeClasses.Substitute("striker_super_1", available));
        Assert.Equal("TCTF_lite_1", ChallengeClasses.Substitute("TCTF_lite_blackops_1", available));
        Assert.Null(ChallengeClasses.Substitute("muro_generic", available));
    }

    [Fact]
    public void A_missing_class_is_stood_in_for_with_a_log_line()
    {
        var log = new List<string>();
        var level = ChallengeClasses.Resolve(ChallengeParser.Parse(Room, "data.level"), new[] { "striker_med_1", "konoko_generic" }, log.Add);
        Assert.Equal("striker_med_1", level.Waves[0].Enemies[0].ClassName);
        Assert.Contains(log, l => l.Contains("striker_med_9") && l.Contains("striker_med_1") && l.Contains("line 10"));
    }

    [Fact]
    public void A_class_with_no_stand_in_fails_naming_its_line()
    {
        var e = Assert.Throws<ChallengeFormatException>(() =>
            ChallengeClasses.Resolve(ChallengeParser.Parse(Room, "data.level"), new[] { "konoko_generic" }, _ => { }));
        Assert.Equal(10, e.Line);
        Assert.Contains("striker_med_9", e.Message);
    }

    [Fact]
    public void The_level_data_places_her_and_the_items_and_carries_the_challenge()
    {
        var level = ChallengeParser.Parse(Room, "data.level");
        var geometry = ChallengeRoomBuilder.Build(level, new Dictionary<string, Texture>(), _ => { });
        var data = ChallengeData.Create(level, geometry, new ChallengeAssets
        {
            Setups = new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = CombatDriver.Konoko },
        });
        Assert.Equal((91, "data"), (data.Number, data.Name));
        Assert.Same(level, data.Challenge);
        Assert.Same(geometry, data.Level);
        Assert.Null(data.Scripts);
        var player = Assert.Single(data.Placements);
        Assert.True(player.IsPlayer);
        Assert.Equal((ChallengeLevel.PlayerClass, new Vector3(10, 0, 40), 180f, CharacterTeam.Konoko),
            (player.ClassName, player.Position, player.FacingDegrees, player.Team));
        var weapon = Assert.Single(data.Weapons);
        Assert.Equal(("pistol", new Vector3(0, 5, 30), 90f), (weapon.WeaponClass, weapon.Position, weapon.Rotation.Y));
        Assert.Equal(new[] { PowerUpKind.EnergyCell, PowerUpKind.Hypo }, data.PowerUps.Select(p => p.Kind));
        Assert.Null(data.Player);   // no CombatClass for her in a unit test; the world spawns her from Setups
    }
}
```

`tests/OniNextgen.Formats.Tests/RealDataTests/ChallengeRealDataTests.cs`:

```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>Challenge levels on the player's own data (challenge spec §5): both data sets.</summary>
public class ChallengeRealDataTests
{
    // Vanilla keeps these classes in levels 1, 2, 12 and 6; AE all in level0.
    internal const string Spread = """
        name spread
        number 90
        host 1
        floor at=0,-1,0 size=20,1,20 tex=WH_CONCRETE_256 uv=0.25
        box at=4,0,4 size=1.5,1.5,1.5 tex=CRATE_A1
        spawn north at=0,0,-8
        player_start at=0,0,8 facing=180
        wave 1
          spawn a class=thug_wh_1 at=north
          spawn b class=muro_generic at=north
          spawn c class=ninja_med_1 at=north
          spawn d class=sniper_generic at=north weapon=w8_mbo
        """;

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_challenge_loads_classes_from_every_file_that_holds_them()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var level = ChallengeParser.Parse(Spread, "spread.level");
            var log = new List<string>();
            using var levelData = ChallengeDataLoader.Load(data, level, Armory.Load(data), log.Add);
            foreach (string name in new[] { "konoko_generic", "thug_wh_1", "muro_generic", "ninja_med_1", "sniper_generic" })
                Assert.True(levelData.Classes.ContainsKey(name) && levelData.Setups.ContainsKey(name), $"{set}: {name}");
            Assert.NotNull(levelData.Player);
            Assert.DoesNotContain(levelData.Level.Textures, t => t is null || ReferenceEquals(t, ChallengeRoomBuilder.Neutral));
            Assert.NotEmpty(levelData.MeleeProfiles);
            Assert.NotEmpty(levelData.CombatProfiles);
            Assert.NotNull(levelData.Particles);
            Assert.Single(levelData.Level.Navigation.Rooms);
            Assert.Contains("thug_wh_1", levelData.GameSounds.Classes.Keys);
            Assert.DoesNotContain(log, l => l.Contains("stands in"));
            int files = CharacterCatalog.List(data).Where(e => levelData.Classes.ContainsKey(e.Name)).Select(e => e.Level).Distinct().Count();
            Assert.True(set == "ae" ? files == 1 : files >= 4, $"{set}: classes from {files} files");
        }
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unit --filter "FullyQualifiedName~ChallengeDataTests"`
Expected: build FAIL, `CS0103: The name 'ChallengeClasses' does not exist in the current context`.

- [ ] **Step 3: Implement**

In `src/OniNextgen.Simulation/Level/LevelData.cs`, add to `LevelData` after `Edition`:

```csharp
    /// <summary>
    /// The challenge this level is (challenge spec): its room, spawn points and waves, run by the
    /// <see cref="ChallengeDirector"/> that <see cref="LevelWorld"/> adds for it; null for a story level.
    /// </summary>
    public ChallengeLevel? Challenge { get; init; }
```

In `LevelDataLoader`, change only the access of `LoadAiSettings` from `private static` to `internal static`. The method itself does not change.

`src/OniNextgen.Simulation/Challenges/ChallengeData.cs`:

```csharp
using System.Numerics;
using System.Text.RegularExpressions;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// What a challenge's <see cref="LevelData"/> carries besides its room: the classes (loaded from wherever the data keeps
/// them), their setups (null: made from <see cref="Classes"/>; the unit tests give them directly), the armory and
/// particles, the host level's text, sounds and HUD, and level0's profiles and difficulty columns.
/// </summary>
public sealed record ChallengeAssets
{
    public IReadOnlyDictionary<string, CombatClass> Classes { get; init; } = new Dictionary<string, CombatClass>();
    public IReadOnlyDictionary<string, FighterSetup>? Setups { get; init; }
    public Armory Armory { get; init; } = Armory.Empty;
    public ParticleLibrary? Particles { get; init; }
    public GameText Text { get; init; } = GameText.Empty;
    public SoundLibrary Sounds { get; init; } = SoundLibrary.Empty;
    public GameSoundSources GameSounds { get; init; } = GameSoundSources.Empty;
    public InterfaceData Interface { get; init; } = InterfaceData.Empty;
    public IReadOnlyDictionary<int, CombatProfile> CombatProfiles { get; init; } = new Dictionary<int, CombatProfile>();
    public IReadOnlyDictionary<int, MeleeProfile> MeleeProfiles { get; init; } = new Dictionary<int, MeleeProfile>();
    public IReadOnlyDictionary<Difficulty, DifficultyFactors> DifficultyColumns { get; init; } =
        new Dictionary<Difficulty, DifficultyFactors> { [Difficulty.Normal] = DifficultyFactors.Normal };
    public string GameDataFolder { get; init; } = "";
    public DataEdition Edition { get; init; }
}

/// <summary>A challenge as a level (challenge spec §1, §2): her placement at the start, the file's items as placed weapons and power-ups, no scripts.</summary>
public static class ChallengeData
{
    public static LevelData Create(ChallengeLevel level, Level geometry, ChallengeAssets assets)
    {
        var start = PlayerPlacement(level);
        var weapons = Weapons(level);
        var powerUps = PowerUps(level);
        return new LevelData
        {
            Number = level.Number,
            Name = level.Name,
            Level = geometry,
            Placements = new[] { start },
            Classes = assets.Classes,
            Setups = assets.Setups ?? assets.Classes.ToDictionary(c => c.Key, c => FighterSetup.From(c.Value), StringComparer.Ordinal),
            Weapons = weapons,
            PowerUps = powerUps,
            Armory = assets.Armory,
            Particles = assets.Particles,
            Player = assets.Classes.TryGetValue(ChallengeLevel.PlayerClass, out var konoko)
                ? new PlayerSetup { Placement = start, Class = konoko, Weapons = weapons, PowerUps = powerUps }
                : null,
            Text = assets.Text,
            Sounds = assets.Sounds,
            GameSounds = assets.GameSounds,
            Interface = assets.Interface,
            GameDataFolder = assets.GameDataFolder,
            Edition = assets.Edition,
            CombatProfiles = assets.CombatProfiles,
            MeleeProfiles = assets.MeleeProfiles,
            Difficulty = assets.DifficultyColumns.GetValueOrDefault(Difficulty.Normal, DifficultyFactors.Normal),
            DifficultyColumns = assets.DifficultyColumns,
            Challenge = level,
        };
    }

    /// <summary>Konoko at the file's start: unarmed, on her own team (LevelWorld.SpawnPlayer spawns her from it).</summary>
    public static CharacterPlacement PlayerPlacement(ChallengeLevel level) =>
        new(1, ChallengeLevel.PlayerClass, "konoko", "", level.PlayerStart.At, level.PlayerStart.FacingDegrees, CharacterFlags.IsPlayer, CharacterTeam.Konoko);

    public static IReadOnlyList<WeaponPlacement> Weapons(ChallengeLevel level) => level.Items.Where(i => i.Kind == ChallengeItemKind.Weapon)
        .Select((i, n) => new WeaponPlacement((uint)(n + 1), i.Weapon!, i.At, new Vector3(0, i.FacingDegrees, 0), 0)).ToList();

    public static IReadOnlyList<PowerUpPlacement> PowerUps(ChallengeLevel level) => level.Items.Where(i => i.Kind != ChallengeItemKind.Weapon)
        .Select((i, n) => new PowerUpPlacement((uint)(n + 1), Kind(i.Kind), i.At, new Vector3(0, i.FacingDegrees, 0))).ToList();

    public static PowerUpKind Kind(ChallengeItemKind kind) => kind switch
    {
        ChallengeItemKind.Ammo => PowerUpKind.Ammo,
        ChallengeItemKind.Cell => PowerUpKind.EnergyCell,
        ChallengeItemKind.Hypo => PowerUpKind.Hypo,
        ChallengeItemKind.Shield => PowerUpKind.Shield,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "a weapon is not a power-up"),
    };
}

/// <summary>A challenge's classes (challenge spec §2): found in the data's catalogue, stood in for when missing, loaded from their own files.</summary>
public static partial class ChallengeClasses
{
    [GeneratedRegex("_[0-9]+$", RegexOptions.CultureInvariant)]
    private static partial Regex Number();

    /// <summary>
    /// The nearest class of the same kind as <paramref name="wanted"/> (spec §2): one with the same name but its last number
    /// (<c>striker_med_9</c> → <c>striker_med_1</c>), else one of the same family, the first word, case ignored
    /// (<c>striker_super_1</c> → <c>striker_easy_1</c>); ordinal order decides. Null: none.
    /// </summary>
    public static string? Substitute(string wanted, IEnumerable<string> available)
    {
        var sorted = available.Where(n => n != wanted).Order(StringComparer.Ordinal).ToList();
        string stem = Number().Replace(wanted, "");
        string family = wanted.Split('_')[0];
        return sorted.FirstOrDefault(n => Number().Replace(n, "") == stem)
            ?? sorted.FirstOrDefault(n => string.Equals(n.Split('_')[0], family, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The level with every enemy class the data lacks replaced by its <see cref="Substitute"/> (one log line each); none: the file's line fails.</summary>
    public static ChallengeLevel Resolve(ChallengeLevel level, IReadOnlyCollection<string> available, Action<string> log)
    {
        if (!available.Contains(ChallengeLevel.PlayerClass)) throw new InvalidOperationException($"the data has no {ChallengeLevel.PlayerClass}");
        var waves = level.Waves.Select(w => w with
        {
            Enemies = w.Enemies.Select(e =>
            {
                if (available.Contains(e.ClassName)) return e;
                string sub = Substitute(e.ClassName, available)
                             ?? throw new ChallengeFormatException(level.Name + ".level", e.Line, $"class {e.ClassName} is not in the data and has no stand-in of its kind");
                log($"challenge {level.Name}: class {e.ClassName} is not in the data; {sub} stands in (line {e.Line})");
                return e with { ClassName = sub };
            }).ToList(),
        }).ToList();
        return level with { Waves = waves };
    }

    /// <summary>The classes by name, each from the file that has it (<paramref name="levelOf"/>: level0 = 0), every file opened once.</summary>
    public static IReadOnlyDictionary<string, CombatClass> Load(GameData data, IReadOnlyDictionary<string, int> levelOf, IEnumerable<string> names, LoadOptions load)
    {
        var result = new Dictionary<string, CombatClass>(StringComparer.Ordinal);
        foreach (var group in names.Distinct(StringComparer.Ordinal).GroupBy(n => levelOf[n]).OrderBy(g => g.Key))
        {
            using var files = data.OpenFiles(group.Key);
            var animations = new Dictionary<InstanceRef, Animation>();
            var bodies = new CharacterLoadCache();
            foreach (string name in group.Order(StringComparer.Ordinal))
                result[name] = CombatClassLoader.Load(files, CharacterLoader.Find(files, name)!.Value, load, animations, bodies);
        }
        return result;
    }

    /// <summary>
    /// The game sounds a challenge needs. Level0's tables and events come through the host's files; each class's pain
    /// sounds come from the file that holds the class (vanilla spreads them). Nothing is placed: the host level's sound
    /// volumes stand in its own rooms, not ours.
    /// </summary>
    public static GameSoundSources Sounds(GameData data, LevelFiles host, IReadOnlyDictionary<string, int> levelOf, IEnumerable<string> names)
    {
        var shared = GameSoundSourcesLoader.Load(data, host, Array.Empty<string>());
        var classes = new Dictionary<string, OnccSounds>(StringComparer.Ordinal);
        foreach (var group in names.Distinct(StringComparer.Ordinal).GroupBy(n => levelOf[n]).OrderBy(g => g.Key))
        {
            using var files = data.OpenFiles(group.Key);
            foreach (var (name, sounds) in GameSoundSourcesLoader.Load(data, files, group).Classes) classes[name] = sounds;
        }
        return new GameSoundSources
        {
            Placed = Array.Empty<PlacedSound>(),
            Variants = shared.Variants,
            VariantParents = shared.VariantParents,
            Classes = classes,
            Events = shared.Events,
            Ambients = shared.Events.Conditions.Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            Impulses = shared.Impulses.Concat(classes.Values.SelectMany(c => new[] { c.HurtLight, c.HurtMedium, c.HurtHeavy, c.Death }))
                .Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            Issues = shared.Issues,
        };
    }
}

/// <summary>Loads a challenge for Play (challenge spec §1, §2): its classes, textures, sounds, HUD and profiles from the player's data, and its room.</summary>
public static class ChallengeDataLoader
{
    public static LevelData Load(GameData data, ChallengeLevel level, Armory armory, Action<string> log, string? textEncoding = null, LoadOptions? load = null)
    {
        load ??= new LoadOptions();
        var catalogue = CharacterCatalog.List(data);
        var levelOf = catalogue.ToDictionary(e => e.Name, e => e.Level, StringComparer.Ordinal);
        var resolved = ChallengeClasses.Resolve(level, levelOf.Keys, log);
        var names = resolved.Waves.SelectMany(w => w.Enemies).Select(e => e.ClassName).Append(ChallengeLevel.PlayerClass).Distinct(StringComparer.Ordinal).ToList();
        load.Progress?.Invoke(0.1f);
        var classes = ChallengeClasses.Load(data, levelOf, names, load);
        load.Progress?.Invoke(0.6f);
        IReadOnlyDictionary<string, Texture> textures;
        InterfaceData ui;
        GameSoundSources gameSounds;
        using (var host = data.OpenFiles(resolved.HostLevel))
        {
            textures = NamedTextures.Load(host, ChallengeRoomBuilder.TextureOrder(resolved).Select(n => "TXMP" + n));
            ui = InterfaceLoader.Load(host, load);
            gameSounds = ChallengeClasses.Sounds(data, host, levelOf, names);
        }
        var (combat, melee, difficulty) = LevelDataLoader.LoadAiSettings(data.Globals, load);
        var particles = ParticleLibrary.Load(armory.Particles.Records, armory.Particles.Roots, armory.Impacts,
            classes.Values.SelectMany(c => c.Effects.ClassNames(armory.Impacts))
                .Concat(classes.Values.Select(c => c.Death.Particle).Where(n => n.Length > 0)));
        load.Progress?.Invoke(0.8f);
        var assets = new ChallengeAssets
        {
            Classes = classes, Armory = armory, Particles = particles,
            Text = GameTextLoader.Load(data, resolved.HostLevel, textEncoding, load),
            Sounds = SoundLibraryLoader.Load(data, resolved.HostLevel, load),
            GameSounds = gameSounds, Interface = ui, CombatProfiles = combat, MeleeProfiles = melee, DifficultyColumns = difficulty,
            GameDataFolder = data.Folder, Edition = data.Edition,
        };
        var built = ChallengeData.Create(resolved, ChallengeRoomBuilder.Build(resolved, textures, log), assets);
        load.Progress?.Invoke(1f);
        return built;
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `unit --filter "FullyQualifiedName~ChallengeDataTests"`, then `real --filter "FullyQualifiedName~ChallengeRealDataTests"`
Expected: PASS (4 unit tests; 1 real-data test over both sets). If `CombatClassLoader.Load` throws `ObjectDisposedException` later in the real-data test, a class reads its file lazily after the `using` closed. Report it. Do not keep files open; `LevelDataLoader.Load` closes them the same way.

- [ ] **Step 5: Commit**

```bash
git add src/OniNextgen.Simulation/Challenges/ChallengeData.cs src/OniNextgen.Simulation/Level/LevelData.cs \
  tests/OniNextgen.Formats.Tests/Challenges/ChallengeDataTests.cs tests/OniNextgen.Formats.Tests/RealDataTests/ChallengeRealDataTests.cs
git commit -m "Challenge levels: the level data from the player's own data, classes from whichever file holds them, a stand-in of the same kind when one is missing" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
dotnet build game/OniNextgen.Game.csproj
```

---

## Task 5: A challenge world without BSL (player start, items, run-time placements, the director's seat)

**Files:**
- Create: `src/OniNextgen.Simulation/Challenges/ChallengeDirector.cs` (skeleton; Task 6 replaces its body)
- Modify: `src/OniNextgen.Simulation/Level/LevelWorld.cs`, `src/OniNextgen.Simulation/Level/ScriptCharacters.cs`, `tests/OniNextgen.Formats.Tests/Saves/State/StateManifest.Lists.cs`
- Create (tests): `tests/OniNextgen.Formats.Tests/Support/ChallengeWorlds.cs`, `tests/OniNextgen.Formats.Tests/Challenges/ChallengeWorldTests.cs`

**Interfaces:**
- Consumes:
  - `LevelWorld(LevelData, ICollisionWorld, ILevelPieces, LevelWorldOptions)` and `LevelWorld.Add(ILevelSystem)`.
  - `ScriptCharacters.Create(CharacterPlacement)` (private; R-SpawnState).
  - `LevelWorlds.PlayerClass`, `CombatDriver.Konoko`, `WeaponClasses.Armory()`, `SpawnTests.Placement`.
- Produces:
  - `LevelWorld.Challenge : ChallengeDirector?`.
  - `ScriptCharacters.SpawnPlacement(CharacterPlacement) → ScriptCharacter?`.
  - `ChallengeDirector(LevelWorld world, ChallengeLevel level) : ILevelSystem`, with `Level`.
  - The test helpers `ChallengeWorlds.Room`, `ChallengeWorlds.Close`, `ChallengeWorlds.Parse`, `ChallengeWorlds.Data`, `ChallengeWorlds.World`.

- [ ] **Step 1: Write the failing test**

`tests/OniNextgen.Formats.Tests/Support/ChallengeWorlds.cs`:

```csharp
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Challenge rooms and worlds for the unit tests: stick-bodied fighters (<see cref="CombatDriver.Konoko"/> as every class) on the room's own boxes.</summary>
public static class ChallengeWorlds
{
    /// <summary>A 30 × 30 m walled room, three spawn points 12 m out, her start 12 m south facing north; two waves; restock spots near her.</summary>
    public const string Room = """
        name test
        number 90
        floor at=0,-1,0 size=30,1,30 tex=FLOOR
        wall at=0,-1,-15.5 size=32,6,1 tex=WALL
        wall at=0,-1,15.5 size=32,6,1 tex=WALL
        wall at=-15.5,-1,0 size=1,6,30 tex=WALL
        wall at=15.5,-1,0 size=1,6,30 tex=WALL
        light ambient color=0.5,0.5,0.5
        spawn north at=0,0,-12
        spawn east at=12,0,0 facing=270
        spawn west at=-12,0,0 facing=90
        player_start at=0,0,12 facing=180
        restock ammo at=-2,0.3,10
        restock cell at=2,0.3,10
        wave 1
          spawn a class=konoko_generic at=north hypo=yes
          spawn b class=konoko_generic at=east
          pause 2
        wave 2
          spawn c class=konoko_generic at=west weapon=pistol
        """;

    /// <summary>One spawn point 3 m in front of her: an enemy there has reached her at once.</summary>
    public const string Close = """
        name close
        number 90
        floor at=0,-1,0 size=20,1,20 tex=FLOOR
        spawn near at=0,0,2
        player_start at=0,0,5 facing=180
        wave 1
          spawn a class=konoko_generic at=near
          spawn b class=konoko_generic at=near
        wave 2
          spawn c class=konoko_generic at=near
        """;

    public static ChallengeLevel Parse(string text) => ChallengeParser.Parse(text, "test.level");

    public static LevelData Data(ChallengeLevel level, Armory? armory = null) =>
        ChallengeData.Create(level, ChallengeRoomBuilder.Build(level, new Dictionary<string, Texture>(), _ => { }), new ChallengeAssets
        {
            Setups = new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = CombatDriver.Konoko },
            Armory = armory ?? Armory.Empty,
        });

    /// <summary>A started world over <paramref name="data"/> on the room's boxes, scripts off, as Play runs a challenge.</summary>
    public static LevelWorld World(LevelData data, Difficulty difficulty = Difficulty.Normal)
    {
        var box = ChallengeRoomBuilder.BoxWorld(data.Challenge!);
        var world = new LevelWorld(data, box, box, new LevelWorldOptions { Scripts = false, Difficulty = difficulty });
        world.Start();
        return world;
    }

    public static LevelWorld World(ChallengeLevel level, Armory? armory = null) => World(Data(level, armory));
}
```

`tests/OniNextgen.Formats.Tests/Challenges/ChallengeWorldTests.cs`:

```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Simulation;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Challenges;

/// <summary>A challenge world (challenge spec §1, §2): a level world without BSL, Konoko at the file's start, its items lying, the director in it.</summary>
public class ChallengeWorldTests
{
    [Fact]
    public void A_challenge_world_starts_her_at_the_player_start_without_scripts()
    {
        var level = ChallengeWorlds.Parse(ChallengeWorlds.Room);
        var world = ChallengeWorlds.World(level);
        var her = world.Player!;
        Assert.True(Vector3.Distance(new Vector3(0, 0, 120), her.Position) < 0.01f);
        Assert.Equal(MathF.PI, her.Facing, 3);
        Assert.Equal(Teams.Konoko, her.Team);
        Assert.Empty(world.Scripts.Tasks);
        Assert.Same(level, world.Challenge!.Level);
        Assert.Contains(world.Systems, s => ReferenceEquals(s, world.Challenge));
        Assert.True(world.Nav.Available);
    }

    [Fact]
    public void The_files_items_lie_where_it_puts_them()
    {
        var level = ChallengeWorlds.Parse(ChallengeWorlds.Room.Replace("restock ammo at=-2,0.3,10", "item weapon pistol at=0,0.3,8\nitem hypo at=1,0.3,8"));
        var world = ChallengeWorlds.World(level, WeaponClasses.Armory());
        Assert.Contains(world.Combat.Items, i => i.Weapon?.Class.Name == "pistol" && MathF.Abs(i.Position.Z - 80) < 1);
        Assert.Contains(world.Combat.Items, i => i.PowerUp == PowerUpKind.Hypo);
    }

    [Fact]
    public void A_story_level_has_no_director()
    {
        var world = LevelWorlds.Box();
        Assert.Null(world.Challenge);
        Assert.DoesNotContain(world.Systems, s => s is ChallengeDirector);
    }

    [Fact]
    public void A_run_time_placement_spawns_as_ai2_spawn_would()
    {
        var world = ChallengeWorlds.World(ChallengeWorlds.Parse(ChallengeWorlds.Room), WeaponClasses.Armory());
        var placement = SpawnTests.Placement(500, "guest") with { Weapon = "pistol", AmmoPercentage = 100, Scripts = CharacterScripts.None };
        var c = world.Characters.SpawnPlacement(placement)!;
        Assert.Equal("guest", c.Name);
        Assert.Equal(Teams.Syndicate, c.Fighter.Team);
        Assert.Equal("pistol", c.Fighter.Weapon?.Class.Name);
        Assert.IsType<ScriptedBrain>(c.Brain);
        Assert.Same(c, world.Characters.Find(Scripting.BslValue.Of("guest")));
    }
}
```

`SpawnTests.Placement` is `internal static` in `tests/.../Simulation/SpawnTests.cs`, so it is reachable from the same test assembly.

- [ ] **Step 2: Run the test to verify it fails**

Run: `unit --filter "FullyQualifiedName~ChallengeWorldTests"`
Expected: build FAIL, `CS1061: 'LevelWorld' does not contain a definition for 'Challenge'`.

- [ ] **Step 3: Implement**

`src/OniNextgen.Simulation/Challenges/ChallengeDirector.cs` (skeleton; Task 6 writes the whole file again):

```csharp
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>The wave director of a challenge level (challenge spec §2): our own code where a story level runs BSL. Task 6 gives it its rules.</summary>
public sealed class ChallengeDirector(LevelWorld world, ChallengeLevel level) : ILevelSystem
{
    public LevelWorld World { get; } = world;
    public ChallengeLevel Level { get; } = level;

    public void Register(CommandRegistry commands)
    {
    }

    public void Step(LevelPhase phase)
    {
    }

    public void Hash(StateHasher hasher) => hasher.Add(Level.Number);
}
```

In `LevelWorld`, add the field next to `_started`:

```csharp
    private readonly ChallengeDirector? _challenge;
```

In the constructor, add these lines **before** `Add(new FightWatch(this));`:

```csharp
        // A challenge level (challenge spec §2): its wave director instead of the scripts, after every story system.
        if (data.Challenge is { } challenge) Add(_challenge = new ChallengeDirector(this, challenge));
```

Add this property after `Overrides`:

```csharp
    /// <summary>The wave director of a challenge level (challenge spec §2); null in every story level.</summary>
    public ChallengeDirector? Challenge => _challenge;
```

In `ScriptCharacters`, after `Spawn(string name, bool force)`:

```csharp
    /// <summary>
    /// A placement made at run time (the challenge director's enemies, challenge spec §2): created as <see cref="Spawn"/>
    /// creates a placed one (R-SpawnState: class, extra health, weapon and inventory, team, flags, brain), without a spawn
    /// script. Null when its class is missing (a missing object).
    /// </summary>
    public ScriptCharacter? SpawnPlacement(CharacterPlacement placement) => Create(placement);
```

In `tests/OniNextgen.Formats.Tests/Saves/State/StateManifest.Lists.cs`, inside `Core()` after the `Static[t] = "level data: …"` loop:

```csharp
        Static[typeof(ChallengeDirector)] = "never in a story world: only a challenge level (LevelData.Challenge) adds it, and a challenge has no saves (challenge spec §4); its state is in StateHash through Hash";
        Ignore("null in every story world: the challenge director, which no save holds (challenge spec §4)", "LevelWorld._challenge");
```

- [ ] **Step 4: Run the tests to verify they pass, and that the story's save format did not move**

Run: `unit --filter "FullyQualifiedName~ChallengeWorldTests|FullyQualifiedName~StateFormatTests|FullyQualifiedName~FieldGuardTests|FullyQualifiedName~LevelWorldTests|FullyQualifiedName~SpawnTests"`
Expected: PASS. `StateFormatTests.Expected` stays at main's value (see Global Constraints); **do not edit it**. If it fails, a challenge field reached the walk: list it in `StateManifest` with its reason.

Then the whole suite: `unit`
Expected: PASS, with the same count as `main` plus this plan's tests so far.

- [ ] **Step 5: Commit**

```bash
git add src/OniNextgen.Simulation/Challenges/ChallengeDirector.cs src/OniNextgen.Simulation/Level/LevelWorld.cs \
  src/OniNextgen.Simulation/Level/ScriptCharacters.cs tests/OniNextgen.Formats.Tests/Saves/State/StateManifest.Lists.cs \
  tests/OniNextgen.Formats.Tests/Support/ChallengeWorlds.cs tests/OniNextgen.Formats.Tests/Challenges/ChallengeWorldTests.cs
git commit -m "Challenge levels: a level world with no BSL starts her at the file's start, adds the wave director, spawns run-time placements" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
dotnet build game/OniNextgen.Game.csproj
```

---

## Task 6: The wave director's core rules

**Files:**
- Modify: `src/OniNextgen.Simulation/Challenges/ChallengeDirector.cs` (whole file below)
- Test: `tests/OniNextgen.Formats.Tests/Challenges/ChallengeDirectorTests.cs`

**Interfaces:**
- Consumes:
  - `ScriptCharacters.SpawnPlacement`, `ScriptedBrain.Ai.Force(Fighter)`, `LevelFlow.Win()/Lose()`.
  - `CombatWorld.AddItem(PowerUpKind, Vector3)`, `CombatWorld.Items`, `Fighter.SetHealth`.
  - `CharacterDrops(int Clips, int Cells, int Hypos, int Shields, int Cloaks)`, `SparringRoster.ClearRadius`.
- Produces:
  - `ChallengeDirector.Phase`, `Wave` (1-based; 0 before the first), `Waves`, `WavesCleared`, `Kills`, `Respawns`, `Alive`, `Enemies : IReadOnlyList<WaveEnemy>`, `Banner : ChallengeBanner?`, `Summary : ChallengeSummary`.
  - `ChallengeDirector.Placement(ChallengeEnemy, ChallengePoint, FighterSetup, uint) → CharacterPlacement`.
  - Constants `StartTicks = 120`, `BannerTicks = 180`, `DefeatDelayTicks = 90`, `VictoryDelayTicks = 180`, `SpareMagazines = 3`, `BoundsMargin = 20`, `FallMargin = 50`, `RestockClear = 10`.
  - `enum ChallengePhase { Starting, Fighting, Pause, Won, Lost }`, `enum ChallengeEnd { Playing, Victory, Died, OutOfBounds }`, `enum ChallengeBannerKind { Wave, Cleared, Victory }`.
  - `record struct ChallengeBanner(Kind, Wave, Waves)`, `record ChallengeSummary(End, WavesCleared, Waves, Ticks, Kills, Respawns)`.
  - `class WaveEnemy(Definition, Id)` with `Character`, `Pending`, `Dead`, `Quiet`, `Respawns`.

- [ ] **Step 1: Write the failing test**

`tests/OniNextgen.Formats.Tests/Challenges/ChallengeDirectorTests.cs`:

```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Challenges;

/// <summary>
/// The wave director's rules (challenge spec §2, §4): wave order, the hypo carrier, the end of a wave, the pause in ticks,
/// victory, defeat by death and out of the play area, the restock. The enemies stand still (ai2_allpassive), so only the
/// director moves anything.
/// </summary>
public class ChallengeDirectorTests
{
    private static (LevelWorld World, ChallengeDirector Director) Start(string text = ChallengeWorlds.Room)
    {
        var world = ChallengeWorlds.World(ChallengeWorlds.Parse(text), WeaponClasses.Armory());
        world.AllPassive = true;
        return (world, world.Challenge!);
    }

    /// <summary>Steps until <paramref name="tick"/> is the next tick to run.</summary>
    private static void Advance(LevelWorld world, int tick)
    {
        while (world.Tick < tick) world.Step();
    }

    private static void KillWave(ChallengeDirector d)
    {
        foreach (var e in d.Enemies) e.Character?.Fighter.SetHealth(0);
    }

    [Fact]
    public void Wave_one_begins_after_the_start_delay_at_its_spawn_points()
    {
        var (world, d) = Start();
        Advance(world, ChallengeDirector.StartTicks);
        Assert.Equal((ChallengePhase.Starting, 0, 2), (d.Phase, d.Wave, d.Waves));
        Assert.Null(d.Banner);
        world.Step();
        Assert.Equal((ChallengePhase.Fighting, 1), (d.Phase, d.Wave));
        Assert.Equal(new[] { "a", "b" }, d.Enemies.Select(e => e.Character!.Name));
        Assert.True(Vector3.Distance(new Vector3(0, 0, -120), d.Enemies[0].Character!.Fighter.Position) < 0.01f);
        Assert.True(Vector3.Distance(new Vector3(120, 0, 0), d.Enemies[1].Character!.Fighter.Position) < 0.01f);
        Assert.Equal(2, d.Alive);
        Assert.Equal(new ChallengeBanner(ChallengeBannerKind.Wave, 1, 2), d.Banner);
        Advance(world, ChallengeDirector.StartTicks + ChallengeDirector.BannerTicks);
        Assert.Null(d.Banner);
    }

    [Fact]
    public void The_marked_enemy_drops_the_waves_hypo_and_the_other_none()
    {
        var (world, d) = Start();
        Advance(world, ChallengeDirector.StartTicks + 1);
        KillWave(d);
        world.Step();   // the deaths' events come in this tick: R-Death drops the death candy
        Assert.Equal(1, world.Combat.Items.Count(i => i.PowerUp == PowerUpKind.Hypo));
        var hypo = world.Combat.Items.Single(i => i.PowerUp == PowerUpKind.Hypo);
        Assert.True(Vector2.Distance(new Vector2(hypo.Position.X, hypo.Position.Z), new Vector2(0, -120)) < 10);
    }

    [Fact]
    public void A_wave_ends_when_its_last_enemy_dies_and_the_next_begins_after_its_pause_in_ticks()
    {
        var (world, d) = Start();
        Advance(world, ChallengeDirector.StartTicks + 1);
        d.Enemies[0].Character!.Fighter.SetHealth(0);
        world.Step();
        Assert.Equal((ChallengePhase.Fighting, 1, 1), (d.Phase, d.Kills, d.Alive));
        d.Enemies[1].Character!.Fighter.SetHealth(0);
        world.Step();
        int cleared = world.Tick - 1;
        Assert.Equal((ChallengePhase.Pause, 1, 2), (d.Phase, d.WavesCleared, d.Kills));
        Assert.Equal(new ChallengeBanner(ChallengeBannerKind.Cleared, 1, 2), d.Banner);
        // Pause is frames without ticks: nothing moves on until the world steps again.
        Assert.Equal(ChallengePhase.Pause, d.Phase);
        Advance(world, cleared + 120);   // the file's pause 2 = 120 ticks
        Assert.Equal(ChallengePhase.Pause, d.Phase);
        world.Step();
        Assert.Equal((ChallengePhase.Fighting, 2), (d.Phase, d.Wave));
        Assert.Equal("c", Assert.Single(d.Enemies).Character!.Name);
        Assert.Equal("pistol", d.Enemies[0].Character!.Fighter.Weapon?.Class.Name);
    }

    [Fact]
    public void Clearing_the_last_wave_wins_after_the_victory_delay()
    {
        var (world, d) = Start();
        Advance(world, ChallengeDirector.StartTicks + 1);
        KillWave(d);
        world.Step();
        Advance(world, world.Tick + 121);
        KillWave(d);
        world.Step();
        int won = world.Tick - 1;
        Assert.Equal((ChallengePhase.Won, ChallengeEnd.Victory), (d.Phase, d.Summary.End));
        Assert.Equal(new ChallengeBanner(ChallengeBannerKind.Victory, 2, 2), d.Banner);
        Advance(world, won + ChallengeDirector.VictoryDelayTicks);
        Assert.Equal(LevelOutcome.Playing, world.Outcome);
        world.Step();
        Assert.Equal(LevelOutcome.Won, world.Outcome);
        Assert.Equal(new ChallengeSummary(ChallengeEnd.Victory, 2, 2, won, 3, 0), d.Summary);
    }

    [Fact]
    public void Her_death_loses_after_the_defeat_delay()
    {
        var (world, d) = Start();
        Advance(world, ChallengeDirector.StartTicks + 10);
        world.Player!.SetHealth(0);
        world.Step();
        int died = world.Tick - 1;
        Assert.Equal((ChallengePhase.Lost, ChallengeEnd.Died), (d.Phase, d.Summary.End));
        Advance(world, died + ChallengeDirector.DefeatDelayTicks);
        Assert.Equal(LevelOutcome.Playing, world.Outcome);
        world.Step();
        Assert.Equal(LevelOutcome.Lost, world.Outcome);
        Assert.Equal((0, died), (d.Summary.WavesCleared, d.Summary.Ticks));
    }

    [Theory]
    [InlineData(0, -80, 0)]     // under the floor
    [InlineData(400, 0, 0)]     // beyond the east wall
    public void Leaving_the_play_area_loses_at_once(float x, float y, float z)
    {
        var (world, d) = Start();
        Advance(world, ChallengeDirector.StartTicks + 10);
        world.Player!.Controller.Teleport(new Vector3(x, y, z));
        world.Player.Moved();
        world.Step();
        Assert.Equal((ChallengePhase.Lost, ChallengeEnd.OutOfBounds, LevelOutcome.Lost), (d.Phase, d.Summary.End, world.Outcome));
    }

    [Fact]
    public void After_a_wave_but_not_the_last_the_restock_spots_get_their_power_ups()
    {
        var (world, d) = Start();
        Advance(world, ChallengeDirector.StartTicks + 1);
        int ammo = world.Combat.Items.Count(i => i.PowerUp == PowerUpKind.Ammo);
        KillWave(d);
        world.Step();
        Assert.Equal(ammo + 1, world.Combat.Items.Count(i => i.PowerUp == PowerUpKind.Ammo));
        Assert.Equal(1, world.Combat.Items.Count(i => i.PowerUp == PowerUpKind.EnergyCell));
        Advance(world, world.Tick + 121);
        KillWave(d);
        world.Step();   // the last wave: victory, no restock
        Assert.Equal(ammo + 1, world.Combat.Items.Count(i => i.PowerUp == PowerUpKind.Ammo));
    }

    [Fact]
    public void A_wave_enemy_is_a_hostile_hunter_with_its_class_defaults_and_drops()
    {
        var setup = CombatDriver.Konoko;
        var enemy = new ChallengeEnemy("a", "konoko_generic", "north", "pistol", true, null, 7, 20, 3);
        var point = new ChallengePoint("north", new Vector3(1, 2, 3), 90, 2);
        var p = ChallengeDirector.Placement(enemy, point, setup, 1001);
        Assert.Equal((1001u, "a", "konoko_generic", "pistol", new Vector3(1, 2, 3), 90f, CharacterTeam.Syndicate),
            (p.Id, p.Name, p.ClassName, p.Weapon, p.Position, p.FacingDegrees, p.Team));
        Assert.Equal((setup.Ai.DefaultCombatId, 7, 20, 100u), (p.CombatId, p.MeleeId, p.AdditionalHealth, p.AmmoPercentage));
        Assert.Equal((ChallengeDirector.SpareMagazines, ChallengeDirector.SpareMagazines), (p.SpareClips, p.SpareCells));
        Assert.Equal(new CharacterDrops(0, 0, 1, 0, 0), p.Drops);
        Assert.True(p.Omniscient);
        Assert.All(p.Pursuit, m => Assert.Equal(CharacterPursuit.Hunt, m));
    }
}
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `unit --filter "FullyQualifiedName~ChallengeDirectorTests"`
Expected: build FAIL, `CS0117: 'ChallengeDirector' does not contain a definition for 'StartTicks'`.

- [ ] **Step 3: Write the director**

`src/OniNextgen.Simulation/Challenges/ChallengeDirector.cs` (replace the skeleton):

```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

public enum ChallengePhase { Starting, Fighting, Pause, Won, Lost }

public enum ChallengeEnd { Playing, Victory, Died, OutOfBounds }

public enum ChallengeBannerKind { Wave, Cleared, Victory }

/// <summary>What the HUD shows over the level for <see cref="ChallengeDirector.BannerTicks"/> ticks: "Wave 3 of 10", "Wave cleared", "All waves cleared".</summary>
public readonly record struct ChallengeBanner(ChallengeBannerKind Kind, int Wave, int Waves);

/// <summary>The results screen's numbers (challenge spec §4): how it ended, waves cleared of all, the ticks it took, enemies killed, re-spawns.</summary>
public sealed record ChallengeSummary(ChallengeEnd End, int WavesCleared, int Waves, int Ticks, int Kills, int Respawns);

/// <summary>One enemy of the wave being fought: its file line, its placement id, the character it is now (re-spawns make new ones) and its state.</summary>
public sealed class WaveEnemy(ChallengeEnemy definition, uint id)
{
    public ChallengeEnemy Definition { get; } = definition;
    public uint Id { get; } = id;
    public ScriptCharacter? Character { get; internal set; }

    /// <summary>Not spawned yet: its point is taken (someone stands within <see cref="SparringRoster.ClearRadius"/>); tried every tick.</summary>
    public bool Pending { get; internal set; } = true;

    public bool Dead { get; internal set; }

    /// <summary>Ticks since it was last near her or hurt her (Task 7's stuck rule).</summary>
    public int Quiet { get; internal set; }

    public int Respawns { get; internal set; }
}

/// <summary>
/// The wave director of a challenge level (challenge spec §2): our own code where a story level runs BSL, a level system
/// stepped in the world's tick and hashed in <see cref="LevelWorld.StateHash"/>, never saved (a challenge has no saves).
/// <list type="bullet">
/// <item>Starting: <see cref="StartTicks"/> after the start, wave 1 begins.</item>
/// <item>A wave (Scripts phase, where <c>ai2_spawn</c> spawns): its banner, then each enemy as a run-time placement at its
/// spawn point (<see cref="Placement"/>: Syndicate, omniscient, hunting, its class's CMBT and MELE ids unless the file
/// gives them, its weapon with spare magazines, the hypo as death candy), forced onto her as <c>ai2_attack</c> does. An
/// enemy whose point is taken waits a tick.</item>
/// <item>The CharacterEvents phase: her being outside the play area loses at once, her death after
/// <see cref="DefeatDelayTicks"/>; dead enemies are counted; when all of a wave are dead it is cleared: the restock spots
/// get their power-ups (all but the last wave), then its pause, in ticks, then the next wave; after the last,
/// <c>win</c> after <see cref="VictoryDelayTicks"/>.</item>
/// </list>
/// Health does not regenerate: only hypos heal, as in the story (nothing here heals).
/// </summary>
public sealed class ChallengeDirector : ILevelSystem
{
    public const int StartTicks = 120, BannerTicks = 180, DefeatDelayTicks = 90, VictoryDelayTicks = 180;

    /// <summary>Spare clips and cells an armed enemy carries (R-AIWeapon reloads with them).</summary>
    public const int SpareMagazines = 3;

    /// <summary>The play area: the room's box plus this sideways, down to this under its floor (Oni units).</summary>
    public const float BoundsMargin = 20, FallMargin = 50;

    /// <summary>A restock spot gets nothing while a power-up of its kind lies within this (Oni units).</summary>
    public const float RestockClear = 10;

    private readonly LevelWorld _world;
    private readonly List<WaveEnemy> _enemies = new();
    private ChallengePhase _phase = ChallengePhase.Starting;
    private ChallengeEnd _end;
    private ChallengeBannerKind _bannerKind;
    private int _wave = -1, _phaseTick, _kills, _respawns, _cleared, _endTick = -1, _bannerTick = -1;
    private bool _ended;

    public ChallengeDirector(LevelWorld world, ChallengeLevel level)
    {
        _world = world;
        Level = level;
        if (level.Fog is { } fog) world.Fog = world.Fog with { Color = fog };
    }

    public ChallengeLevel Level { get; }
    public ChallengePhase Phase => _phase;

    /// <summary>The wave being fought, or the last one fought (1-based; 0 before the first).</summary>
    public int Wave => _wave + 1;

    public int Waves => Level.Waves.Count;
    public int WavesCleared => _cleared;
    public int Kills => _kills;
    public int Respawns => _respawns;
    public IReadOnlyList<WaveEnemy> Enemies => _enemies;

    /// <summary>Enemies of the wave still to beat: alive or not spawned yet.</summary>
    public int Alive
    {
        get
        {
            int n = 0;
            foreach (var e in _enemies) if (!e.Dead) n++;
            return n;
        }
    }

    public ChallengeBanner? Banner => _bannerTick >= 0 && _world.Tick - _bannerTick < BannerTicks ? new ChallengeBanner(_bannerKind, Wave, Waves) : null;

    public ChallengeSummary Summary => new(_end, _cleared, Waves, _endTick < 0 ? _world.Tick : _endTick, _kills, _respawns);

    public void Register(CommandRegistry commands)
    {
    }

    public void Step(LevelPhase phase)
    {
        if (phase == LevelPhase.Scripts) Direct();
        else if (phase == LevelPhase.CharacterEvents) Watch();
    }

    private void Direct()
    {
        if (_world.Player is not { } player) return;
        int t = _world.Tick;
        switch (_phase)
        {
            case ChallengePhase.Starting when t - _phaseTick >= StartTicks:
            case ChallengePhase.Pause when t - _phaseTick >= Level.Waves[_wave].PauseTicks:
                BeginWave(_wave + 1);
                break;
            case ChallengePhase.Won when !_ended && t - _endTick >= VictoryDelayTicks:
                _ended = true;
                _world.Flow.Win();
                break;
            case ChallengePhase.Lost when !_ended && t - _endTick >= DefeatDelayTicks:
                _ended = true;
                _world.Flow.Lose();
                break;
        }
        if (_phase == ChallengePhase.Fighting) SpawnPending(player);
    }

    private void BeginWave(int index)
    {
        _wave = index;
        _phase = ChallengePhase.Fighting;
        _phaseTick = _world.Tick;
        _enemies.Clear();
        var wave = Level.Waves[index];
        for (int i = 0; i < wave.Enemies.Count; i++) _enemies.Add(new WaveEnemy(wave.Enemies[i], (uint)(1000 + index * 100 + i)));
        ShowBanner(ChallengeBannerKind.Wave);
    }

    private void SpawnPending(Fighter player)
    {
        foreach (var e in _enemies)
            if (e.Pending && ChooseSpawn(e.Definition.SpawnPoint, player) is { } point) Spawn(e, point, player, health: null);
    }

    private void Spawn(WaveEnemy e, ChallengePoint point, Fighter player, int? health)
    {
        e.Pending = false;
        e.Quiet = 0;
        if (!_world.Data.Setups.TryGetValue(e.Definition.ClassName, out var setup)
            || _world.Characters.SpawnPlacement(Placement(e.Definition, point, setup, e.Id)) is not { } c)
        {
            // A class the loader could not stand in for never reaches here (ChallengeClasses.Resolve); a missing setup counts as beaten, so the wave never hangs.
            _world.Log.Missing("character class", e.Definition.ClassName, new SourcePos("challenge", e.Definition.Line));
            e.Dead = true;
            return;
        }
        e.Character = c;
        if (health is { } h) c.Fighter.SetHealth(h);
        if (c.Brain is ScriptedBrain brain) brain.Ai.Force(player);   // ai2_attack: hostile and hunting her at once
    }

    /// <summary>Task 6: the named point when it is free; Task 7 prefers one she cannot see.</summary>
    private ChallengePoint? ChooseSpawn(string wanted, Fighter player)
    {
        var named = Level.SpawnPoint(wanted);
        return Free(named) ? named : null;
    }

    private bool Free(ChallengePoint p)
    {
        foreach (var f in _world.Combat.Fighters)
            if (f.Alive && Vector2.Distance(f.Ground, new Vector2(p.At.X, p.At.Z)) < SparringRoster.ClearRadius) return false;
        return true;
    }

    private void Watch()
    {
        if (_phase is ChallengePhase.Won or ChallengePhase.Lost || _world.Player is not { } player) return;
        if (OutOfBounds(player.Position))
        {
            End(ChallengeEnd.OutOfBounds);
            _ended = true;
            _world.Flow.Lose();
            return;
        }
        if (!player.Alive)
        {
            End(ChallengeEnd.Died);
            return;
        }
        if (_phase != ChallengePhase.Fighting) return;
        foreach (var e in _enemies)
        {
            if (e.Dead || e.Character is not { } c) continue;
            if (!c.Fighter.Alive)
            {
                e.Dead = true;
                _kills++;
            }
        }
        foreach (var e in _enemies) if (!e.Dead) return;
        WaveCleared();
    }

    private void WaveCleared()
    {
        _cleared++;
        if (_wave == Level.Waves.Count - 1)
        {
            End(ChallengeEnd.Victory);
            ShowBanner(ChallengeBannerKind.Victory);
            return;
        }
        Restock();
        _phase = ChallengePhase.Pause;
        _phaseTick = _world.Tick;
        ShowBanner(ChallengeBannerKind.Cleared);
    }

    private void Restock()
    {
        foreach (var spot in Level.Restock)
        {
            var kind = ChallengeData.Kind(spot.Kind);
            bool lying = _world.Combat.Items.Any(i => !i.Gone && i.PowerUp == kind && Vector3.Distance(i.Position, spot.At) < RestockClear);
            if (!lying) _world.Combat.AddItem(kind, spot.At);
        }
    }

    private void End(ChallengeEnd end)
    {
        _end = end;
        _endTick = _world.Tick;
        _phase = end == ChallengeEnd.Victory ? ChallengePhase.Won : ChallengePhase.Lost;
    }

    private void ShowBanner(ChallengeBannerKind kind)
    {
        _bannerKind = kind;
        _bannerTick = _world.Tick;
    }

    private bool OutOfBounds(Vector3 p)
    {
        var min = _world.Data.Level.BoundsMin;
        var max = _world.Data.Level.BoundsMax;
        return p.X < min.X - BoundsMargin || p.X > max.X + BoundsMargin || p.Z < min.Z - BoundsMargin || p.Z > max.Z + BoundsMargin
               || p.Y < Level.FloorTop - FallMargin;
    }

    /// <summary>The run-time placement of a wave enemy (spec §2): hostile, omniscient (its contacts never decay), hunting her on every contact, with the class's CMBT and MELE ids unless the file names others, its weapon full with spares, and the wave's hypo as death candy.</summary>
    public static CharacterPlacement Placement(ChallengeEnemy e, ChallengePoint at, FighterSetup setup, uint id) =>
        new(id, e.ClassName, e.Name, e.Weapon ?? "", at.At, at.FacingDegrees, CharacterFlags.NotInitiallyPresent | CharacterFlags.Omniscient,
            CharacterTeam.Syndicate)
        {
            AdditionalHealth = e.ExtraHealth,
            AmmoPercentage = 100,
            SpareClips = e.Weapon is null ? 0 : SpareMagazines,
            SpareCells = e.Weapon is null ? 0 : SpareMagazines,
            Drops = new CharacterDrops(0, 0, e.Hypo ? 1 : 0, 0, 0),
            CombatId = e.CombatId ?? setup.Ai.DefaultCombatId,
            MeleeId = e.MeleeId ?? setup.Ai.DefaultMeleeId,
            Alert = new[] { CharacterAlert.High, CharacterAlert.High, CharacterAlert.High, CharacterAlert.High },
            Pursuit = new[] { CharacterPursuit.Hunt, CharacterPursuit.Hunt, CharacterPursuit.Hunt, CharacterPursuit.Hunt },
            LostContact = CharacterLostBehavior.KeepLooking,
            Job = CharacterJob.Idle,
        };

    public void Hash(StateHasher h)
    {
        h.Add((int)_phase);
        h.Add(_wave);
        h.Add(_phaseTick);
        h.Add(_kills);
        h.Add(_respawns);
        h.Add(_cleared);
        h.Add(_endTick);
        h.Add((int)_end);
        h.Add(_ended ? 1 : 0);
        h.Add(_bannerTick);
        h.Add((int)_bannerKind);
        foreach (var e in _enemies)
        {
            h.Add((int)e.Id);
            h.Add(e.Character?.Fighter.Id ?? -1);
            h.Add(e.Pending ? 1 : 0);
            h.Add(e.Dead ? 1 : 0);
            h.Add(e.Quiet);
            h.Add(e.Respawns);
        }
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `unit --filter "FullyQualifiedName~ChallengeDirectorTests|FullyQualifiedName~ChallengeWorldTests"`
Expected: PASS (13 tests).

- [ ] **Step 5: Commit**

```bash
git add src/OniNextgen.Simulation/Challenges/ChallengeDirector.cs tests/OniNextgen.Formats.Tests/Challenges/ChallengeDirectorTests.cs
git commit -m "Challenge levels: the wave director: waves in order, a hypo per wave, the pause in ticks, restock, victory, defeat by death or out of the room" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
dotnet build game/OniNextgen.Game.csproj
```

---

## Task 7: Hunting, stuck enemies, spawning out of sight, fingerprint and restart

**Files:**
- Modify: `src/OniNextgen.Simulation/Challenges/ChallengeDirector.cs`
- Test: `tests/OniNextgen.Formats.Tests/Challenges/ChallengeHuntTests.cs`; add a test to `tests/OniNextgen.Formats.Tests/RealDataTests/ChallengeRealDataTests.cs`

**Interfaces:**
- Consumes:
  - `ICollisionWorld.CastSight(from, to)` (via `CombatWorld.Level`), `CombatWorld.CharacterEvents` (`CharacterEvent(Fighter, Kind, Cause)`), `CombatWorld.Shots` (`ShotEvent.Owner`, `.Victim`).
  - `ScriptCharacters.Delete(ScriptCharacter)`, `AiBrain.Forced`.
- Produces:
  - `ChallengeDirector.Engaged(Fighter enemy, Fighter player) → bool`.
  - Constants `StuckTicks = 1800`, `ReachDistance = 40`, `SightRange = 300`, `EyeHeight = 15`.

- [ ] **Step 1: Write the failing test**

`tests/OniNextgen.Formats.Tests/Challenges/ChallengeHuntTests.cs`:

```csharp
using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Challenges;

/// <summary>Challenge spec §2: enemies hunt her, a stuck one is re-spawned so a wave never hangs, spawns avoid her sight, the state is fingerprinted and a restart starts afresh.</summary>
public class ChallengeHuntTests
{
    private static void Advance(LevelWorld world, int tick)
    {
        while (world.Tick < tick) world.Step();
    }

    private static Vector2 Flat(Fighter f) => f.Ground;

    [Fact]
    public void Each_enemy_is_hostile_and_forced_onto_her()
    {
        var world = ChallengeWorlds.World(ChallengeWorlds.Parse(ChallengeWorlds.Room));
        Advance(world, ChallengeDirector.StartTicks + 1);
        foreach (var e in world.Challenge!.Enemies)
        {
            var brain = Assert.IsType<ScriptedBrain>(e.Character!.Brain);
            Assert.Same(world.Player, brain.Ai.Forced);
            Assert.True(Teams.Hostile(e.Character.Fighter.Team, world.Player!.Team));
        }
    }

    [Fact]
    public void An_enemy_that_never_comes_near_her_is_moved_to_the_nearest_free_point_after_30_seconds()
    {
        var world = ChallengeWorlds.World(ChallengeWorlds.Parse(ChallengeWorlds.Room));
        world.AllPassive = true;   // they stand where they spawned, 12 m from her
        var d = world.Challenge!;
        Advance(world, ChallengeDirector.StartTicks + 1);
        int health = d.Enemies[0].Character!.Fighter.Health;
        Advance(world, ChallengeDirector.StartTicks + ChallengeDirector.StuckTicks - 1);
        Assert.Equal(0, d.Respawns);
        world.Step();
        Assert.Equal(2, d.Respawns);
        // a (north) goes to the nearest free point to her: east is b's, so west; then b (east) to north, free now.
        Assert.True(Vector2.Distance(new Vector2(-120, 0), Flat(d.Enemies[0].Character!.Fighter)) < 0.01f);
        Assert.True(Vector2.Distance(new Vector2(0, -120), Flat(d.Enemies[1].Character!.Fighter)) < 0.01f);
        Assert.Equal((1, 1), (d.Enemies[0].Respawns, d.Enemies[1].Respawns));
        Assert.Equal(health, d.Enemies[0].Character!.Fighter.Health);
        Assert.Equal("a", d.Enemies[0].Character!.Name);
        Assert.Equal(2, d.Alive);
    }

    [Fact]
    public void An_enemy_near_her_is_never_moved()
    {
        var world = ChallengeWorlds.World(ChallengeWorlds.Parse(ChallengeWorlds.Close));
        world.AllPassive = true;
        Advance(world, ChallengeDirector.StartTicks + 2 * ChallengeDirector.StuckTicks);
        Assert.Equal(0, world.Challenge!.Respawns);
    }

    [Fact]
    public void A_fallen_enemy_is_moved_back_at_once()
    {
        var world = ChallengeWorlds.World(ChallengeWorlds.Parse(ChallengeWorlds.Room));
        world.AllPassive = true;
        var d = world.Challenge!;
        Advance(world, ChallengeDirector.StartTicks + 1);
        var a = d.Enemies[0].Character!.Fighter;
        a.Controller.Teleport(new Vector3(0, -80, -120));
        a.Moved();
        world.Step();
        Assert.Equal(1, d.Respawns);
        Assert.True(Vector2.Distance(new Vector2(-120, 0), Flat(d.Enemies[0].Character!.Fighter)) < 0.01f);   // east is b's
    }

    [Fact]
    public void A_point_she_can_see_gives_way_to_the_nearest_one_she_cannot()
    {
        // A wall east of her hides the east point (12, 0); north stays in plain sight.
        string text = ChallengeWorlds.Room.Replace("light ambient", "wall at=8,0,1 size=1,5,10 tex=WALL\nlight ambient")
            .Replace("spawn b class=konoko_generic at=east", "spawn b class=konoko_generic at=west");
        var world = ChallengeWorlds.World(ChallengeWorlds.Parse(text));
        Advance(world, ChallengeDirector.StartTicks + 1);
        var d = world.Challenge!;
        Assert.True(Vector2.Distance(new Vector2(120, 0), Flat(d.Enemies[0].Character!.Fighter)) < 0.01f);    // a: north → east
        Assert.True(Vector2.Distance(new Vector2(-120, 0), Flat(d.Enemies[1].Character!.Fighter)) < 0.01f);  // b: every hidden point taken → its own
    }

    [Fact]
    public void Two_runs_agree_tick_by_tick_and_the_director_is_in_the_fingerprint()
    {
        var data = ChallengeWorlds.Data(ChallengeWorlds.Parse(ChallengeWorlds.Room));
        var a = ChallengeWorlds.World(data);
        var b = ChallengeWorlds.World(data);
        var before = new StateHasher();
        a.Challenge!.Hash(before);
        for (int i = 0; i < 600; i++)
        {
            a.Step();
            b.Step();
            Assert.Equal(a.StateHash(), b.StateHash());
        }
        var after = new StateHasher();
        a.Challenge.Hash(after);
        Assert.NotEqual(before.Value, after.Value);
        Assert.Contains(a.Systems, s => ReferenceEquals(s, a.Challenge));   // StateHash adds every system's Hash
    }

    [Fact]
    public void A_restart_mid_wave_starts_again_at_wave_one_with_the_first_runs_fingerprints()
    {
        var data = ChallengeWorlds.Data(ChallengeWorlds.Parse(ChallengeWorlds.Room));
        var first = ChallengeWorlds.World(data);
        var hashes = new List<ulong>();
        for (int i = 0; i < 400; i++)
        {
            first.Step();
            hashes.Add(first.StateHash());
        }
        Assert.Equal(ChallengePhase.Fighting, first.Challenge!.Phase);
        var again = ChallengeWorlds.World(data);   // the pause menu's Restart: a new world over the same level data
        Assert.Equal((ChallengePhase.Starting, 0, 0), (again.Challenge!.Phase, again.Challenge.Wave, again.Challenge.Kills));
        for (int i = 0; i < 400; i++)
        {
            again.Step();
            Assert.Equal(hashes[i], again.StateHash());
        }
    }
}
```

Add to `ChallengeRealDataTests` (the same file as Task 4):

```csharp
    private const string SmallArena = """
        name small
        number 90
        floor at=0,-1,0 size=20,1,20 tex=WH_CONCRETE_256 uv=0.25
        box at=-3,0,0 size=1.5,1.5,1.5 tex=CRATE_A1
        light ambient color=0.5,0.5,0.5
        spawn north at=0,0,-8
        player_start at=0,0,6 facing=180
        wave 1
          spawn worker class=thug_wh_1 at=north
        """;

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Wave_one_of_a_small_arena_comes_to_her_in_both_sets()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var level = ChallengeParser.Parse(SmallArena, "small.level");
            using var levelData = ChallengeDataLoader.Load(data, level, Armory.Load(data), _ => { });
            var box = ChallengeRoomBuilder.BoxWorld(levelData.Challenge!);
            var world = new LevelWorld(levelData, box, box, new LevelWorldOptions { Scripts = false });
            world.Start();
            world.Player!.Invincible = true;
            var d = world.Challenge!;
            bool engaged = false;
            while (world.Tick < ChallengeDirector.StartTicks + 1200 && !engaged)
            {
                world.Step();
                engaged = d.Enemies.Any(e => e.Character is { Fighter: { Alive: true } f } && d.Engaged(f, world.Player!));
            }
            Assert.True(engaged, $"{set}: the worker never came within {ChallengeDirector.ReachDistance} units of her by tick {world.Tick}");
            Assert.Equal(0, d.Respawns);
        }
    }
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `unit --filter "FullyQualifiedName~ChallengeHuntTests"`
Expected: build FAIL, `CS0117: 'ChallengeDirector' does not contain a definition for 'StuckTicks'`.

- [ ] **Step 3: Implement**

In `ChallengeDirector`, add the constants after `RestockClear`:

```csharp
    /// <summary>A living enemy neither within <see cref="ReachDistance"/> of her nor hurting her for this long (30 s) is re-spawned (spec §2).</summary>
    public const int StuckTicks = 1800;

    /// <summary>Near enough to fight her (Oni units, flat): 4 m.</summary>
    public const float ReachDistance = 40;

    /// <summary>A spawn point within this of her eyes with a clear sight line is in her sight (Oni units, 30 m).</summary>
    public const float SightRange = 300, EyeHeight = 15;
```

In `Watch()`, replace the loop over `_enemies` with:

```csharp
        foreach (var e in _enemies.ToList())
        {
            if (e.Dead || e.Character is not { } c) continue;
            if (!c.Fighter.Alive)
            {
                e.Dead = true;
                _kills++;
                continue;
            }
            e.Quiet = Engaged(c.Fighter, player) ? 0 : e.Quiet + 1;
            if (e.Quiet >= StuckTicks || OutOfBounds(c.Fighter.Position)) Respawn(e, player);
        }
```

Replace `ChooseSpawn` and add the new members:

```csharp
    /// <summary>
    /// Spec §2, "out of the player's sight where the layout allows": the named point when it is free and she cannot see
    /// it; else the free point she cannot see nearest the named one (the file's order breaks ties); else the named one
    /// when free; else null (try again next tick).
    /// </summary>
    private ChallengePoint? ChooseSpawn(string wanted, Fighter player)
    {
        var named = Level.SpawnPoint(wanted);
        if (Free(named) && !SeenBy(player, named)) return named;
        ChallengePoint? best = null;
        foreach (var p in Level.SpawnPoints)
            if (Free(p) && !SeenBy(player, p) && (best is null || Vector3.DistanceSquared(p.At, named.At) < Vector3.DistanceSquared(best.At, named.At)))
                best = p;
        return best ?? (Free(named) ? named : null);
    }

    /// <summary>
    /// Spec §2, "the nearest free spawn point": of the free points farther than <see cref="ReachDistance"/> from where it
    /// got stuck, the one nearest her that she cannot see, else the nearest; the file's order breaks ties.
    /// </summary>
    private ChallengePoint? ChooseRespawn(Fighter player, Vector3 stuckAt)
    {
        ChallengePoint? hidden = null, any = null;
        foreach (var p in Level.SpawnPoints)
        {
            if (!Free(p) || Vector3.Distance(p.At, stuckAt) < ReachDistance) continue;
            float d = Vector3.DistanceSquared(p.At, player.Position);
            if (any is null || d < Vector3.DistanceSquared(any.At, player.Position)) any = p;
            if (!SeenBy(player, p) && (hidden is null || d < Vector3.DistanceSquared(hidden.At, player.Position))) hidden = p;
        }
        return hidden ?? any;
    }

    /// <summary>The stuck rule (spec §2): the character leaves (R-Delete: no drops) and the same placement comes back at the chosen point with its health; nowhere free: next tick.</summary>
    private void Respawn(WaveEnemy e, Fighter player)
    {
        var c = e.Character!;
        if (ChooseRespawn(player, c.Fighter.Position) is not { } point) return;
        int health = c.Fighter.Health;
        _world.Characters.Delete(c);
        e.Respawns++;
        _respawns++;
        Spawn(e, point, player, health);
    }

    private bool SeenBy(Fighter player, ChallengePoint p)
    {
        var eye = player.Position + new Vector3(0, EyeHeight, 0);
        var at = p.At + new Vector3(0, EyeHeight, 0);
        return Vector3.Distance(eye, at) <= SightRange && _world.Combat.Level.CastSight(eye, at) is null;
    }

    /// <summary>Fighting her now: within <see cref="ReachDistance"/> (flat), or this tick it hurt her or hit her with a shot (an invincible player's hits count too).</summary>
    public bool Engaged(Fighter enemy, Fighter player)
    {
        if (Vector2.Distance(enemy.Ground, player.Ground) <= ReachDistance) return true;
        foreach (var ev in _world.Combat.CharacterEvents)
            if (ev.Kind == CharacterEventKind.Hurt && ev.Fighter == player && ev.Cause == enemy) return true;
        foreach (var shot in _world.Combat.Shots)
            if (shot.Owner == enemy && shot.Victim == player) return true;
        return false;
    }
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `unit --filter "FullyQualifiedName~ChallengeHuntTests|FullyQualifiedName~ChallengeDirectorTests"`, then `real --filter "FullyQualifiedName~ChallengeRealDataTests"`
Expected: PASS (unit 16; real 2). In `A_point_she_can_see_gives_way_to_the_nearest_one_she_cannot`, the extra wall spans x 7.5–8.5 m, z −4–6 m, height 5 m. The sight line from her eyes (0, 1.5, 12 m) to east (12, 1.5, 0 m) crosses x = 8 m at z = 4 m, inside it. If the test fails there, print `CastSight` for that segment on the `BoxWorld`. Do not move the points.

- [ ] **Step 5: Commit**

```bash
git add src/OniNextgen.Simulation/Challenges/ChallengeDirector.cs tests/OniNextgen.Formats.Tests/Challenges/ChallengeHuntTests.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/ChallengeRealDataTests.cs
git commit -m "Challenge levels: enemies hunt her, a stuck or fallen one comes back at the nearest free point, spawns avoid her sight; the director is fingerprinted" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
dotnet build game/OniNextgen.Game.csproj
```

---

## Task 8: The two levels (Arena, Shooting Range) with real classes, textures and weapons

**Files:**
- Create: `game/challenges/arena.level`, `game/challenges/range.level`
- Modify: `game/export_presets.cfg` (both `include_filter` lines become `"text/*.tsv, fonts/*.ttf, fonts/*.txt, build_stamp.txt, challenges/*.level"`)
- Test: `tests/OniNextgen.Formats.Tests/Challenges/ChallengeFilesTests.cs`; add tests to `tests/OniNextgen.Formats.Tests/RealDataTests/ChallengeRealDataTests.cs`

**Interfaces:**
- Consumes: Tasks 1–7.
- Produces: the files' contents (spec §3); `ChallengeFilesTests.Read(string name) → ChallengeLevel` (internal, also used by the real-data tests).

- [ ] **Step 1: Write the failing test**

`tests/OniNextgen.Formats.Tests/Challenges/ChallengeFilesTests.cs`:

```csharp
using System.Numerics;
using System.Runtime.CompilerServices;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Challenges;

/// <summary>The shipped levels against the spec's table (challenge spec §3).</summary>
public class ChallengeFilesTests
{
    internal static ChallengeLevel Read(string name) =>
        ChallengeParser.Parse(File.ReadAllText(RepoPath("game", "challenges", name + ".level")), name + ".level");

    private static string RepoPath(params string[] parts) =>
        Path.GetFullPath(Path.Combine(new[] { Here(), "..", "..", ".." }.Concat(parts).ToArray()));

    private static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;

    private static float Size(ChallengeLevel level, Func<Vector3, float> axis) =>
        level.Shapes.Where(s => s.Kind == ChallengeShapeKind.Floor).Max(s => axis(s.Max)) - level.Shapes.Where(s => s.Kind == ChallengeShapeKind.Floor).Min(s => axis(s.Min));

    [Fact]
    public void The_arena_is_40_m_square_with_ten_waves_up_to_Muro_and_starts_her_unarmed()
    {
        var arena = Read("arena");
        Assert.Equal(("arena", 90, 1), (arena.Name, arena.Number, arena.HostLevel));
        Assert.Equal((400f, 400f), (Size(arena, v => v.X), Size(arena, v => v.Z)));
        Assert.Equal(new[] { 1, 2, 2, 3, 3, 2, 2, 3, 3, 1 }, arena.Waves.Select(w => w.Enemies.Count));
        Assert.Equal("muro_generic", Assert.Single(arena.Waves[9].Enemies).ClassName);
        Assert.Empty(arena.Items);
        Assert.Empty(arena.Restock);
        Assert.Contains(arena.Shapes, s => s.Kind == ChallengeShapeKind.Pillar);
        Assert.Contains(arena.Shapes, s => s.Kind == ChallengeShapeKind.Box);
        Assert.InRange(arena.Waves.SelectMany(w => w.Enemies).Count(e => e.Weapon is not null), 1, 3);   // guns are rare
    }

    [Fact]
    public void The_range_is_a_20_by_80_m_hall_with_weapons_laid_out_and_enemies_30_to_60_m_away()
    {
        var range = Read("range");
        Assert.Equal(("range", 91), (range.Name, range.Number));
        Assert.Equal((200f, 800f), (Size(range, v => v.X), Size(range, v => v.Z)));
        Assert.Equal(new[] { 2, 3, 2, 3, 3, 2, 3, 4 }, range.Waves.Select(w => w.Enemies.Count));
        Assert.InRange(range.Items.Where(i => i.Kind == ChallengeItemKind.Weapon).Select(i => i.Weapon).Distinct().Count(), 4, 6);
        Assert.Contains(range.Items, i => i.Kind == ChallengeItemKind.Ammo);
        Assert.Contains(range.Items, i => i.Kind == ChallengeItemKind.Cell);
        Assert.Contains(range.Restock, r => r.Kind == ChallengeItemKind.Ammo);
        Assert.Contains(range.Restock, r => r.Kind == ChallengeItemKind.Cell);
        Assert.All(range.Waves.SelectMany(w => w.Enemies), e => Assert.NotNull(e.Weapon));
        Assert.Equal(new[] { "comguy_1", "comguy_2" }, range.Waves[0].Enemies.Select(e => e.ClassName));
        Assert.Equal(2, range.Waves[7].Enemies.Count(e => e.ClassName == "sniper_generic"));
        Assert.Equal(2, range.Waves[7].Enemies.Count(e => e.ClassName.StartsWith("tanker_", StringComparison.Ordinal)));
        foreach (var e in range.Waves.SelectMany(w => w.Enemies))
            Assert.InRange(Vector3.Distance(range.SpawnPoint(e.SpawnPoint).At, range.PlayerStart.At), 300f, 600f);
    }

    [Theory]
    [InlineData("arena")]
    [InlineData("range")]
    public void Every_wave_has_one_hypo_carrier_and_spawn_points_stand_clear_of_the_boxes(string name)
    {
        var level = Read(name);
        Assert.All(level.Waves, w => Assert.Single(w.Enemies, e => e.Hypo));
        foreach (var p in level.SpawnPoints.Append(level.PlayerStart))
            Assert.DoesNotContain(level.Shapes, s => s.Obstacle && p.At.X > s.Min.X - 8 && p.At.X < s.Max.X + 8 && p.At.Z > s.Min.Z - 8 && p.At.Z < s.Max.Z + 8);
    }
}
```

Add to `ChallengeRealDataTests`:

```csharp
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_class_texture_and_weapon_of_both_challenges_is_in_both_data_sets()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var classes = CharacterCatalog.List(data).Select(e => e.Name).ToHashSet(StringComparer.Ordinal);
            var armory = Armory.Load(data);
            foreach (string name in new[] { "arena", "range" })
            {
                var level = Challenges.ChallengeFilesTests.Read(name);
                Assert.Contains(ChallengeLevel.PlayerClass, classes);
                foreach (var e in level.Waves.SelectMany(w => w.Enemies))
                    Assert.True(classes.Contains(e.ClassName), $"{set} {name}: class {e.ClassName} (line {e.Line})");
                using var host = data.OpenFiles(level.HostLevel);
                var textures = NamedTextures.Load(host, ChallengeRoomBuilder.TextureOrder(level).Select(n => "TXMP" + n));
                foreach (string t in ChallengeRoomBuilder.TextureOrder(level)) Assert.True(textures.ContainsKey("TXMP" + t), $"{set} {name}: texture {t}");
                var weapons = level.Items.Select(i => i.Weapon).Concat(level.Waves.SelectMany(w => w.Enemies).Select(e => e.Weapon)).OfType<string>();
                foreach (string w in weapons.Distinct()) Assert.True(armory.Find(w) is not null, $"{set} {name}: weapon {w}");
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Both_challenges_play_their_first_wave_in_both_data_sets()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            foreach (string name in new[] { "arena", "range" })
            {
                var log = new List<string>();
                using var levelData = ChallengeDataLoader.Load(data, Challenges.ChallengeFilesTests.Read(name), armory, log.Add);
                Assert.DoesNotContain(log, l => l.Contains("stands in") || l.Contains("neutral"));
                var box = ChallengeRoomBuilder.BoxWorld(levelData.Challenge!);
                var world = new LevelWorld(levelData, box, box, new LevelWorldOptions { Scripts = false });
                world.Start();
                world.Player!.Invincible = true;
                var d = world.Challenge!;
                var engaged = new HashSet<WaveEnemy>();
                while (world.Tick < ChallengeDirector.StartTicks + 1800)
                {
                    world.Step();
                    foreach (var e in d.Enemies)
                        if (e.Character is { Fighter: { Alive: true } f } && d.Engaged(f, world.Player!)) engaged.Add(e);
                }
                Assert.Equal(1, d.Wave);
                Assert.All(d.Enemies, e => Assert.NotNull(e.Character));
                Assert.True(engaged.Count == d.Enemies.Count, $"{set} {name}: {engaged.Count} of {d.Enemies.Count} engaged her in 30 s");
                Assert.Equal(0, d.Respawns);
            }
        }
    }
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `unit --filter "FullyQualifiedName~ChallengeFilesTests"`
Expected: FAIL, `System.IO.FileNotFoundException: Could not find file '…/game/challenges/arena.level'`.

- [ ] **Step 3: Write the levels**

`game/challenges/arena.level`:

```
# Arena (challenge spec §3): our own room for the challenge levels (docs/formats/challenge-levels.md). Textures,
# characters and weapons are named here and found in the player's data at run time; both data sets have every one.
name arena
number 90
host 1
sky 0.04,0.05,0.07
fog 0.04,0.05,0.07

# The room: 40 x 40 m, walls 8 m high (their bottom under the floor's top).
floor     at=0,-1,0        size=40,1,40      tex=WH_CONCRETE_256   uv=0.25
wall      at=0,-1,-20.5    size=42,9,1       tex=WH_METWALL_BOTTOM uv=0.25
wall      at=0,-1,20.5     size=42,9,1       tex=WH_METWALL_BOTTOM uv=0.25
wall      at=-20.5,-1,0    size=1,9,40       tex=WH_INTWALL        uv=0.25
wall      at=20.5,-1,0     size=1,9,40       tex=WH_INTWALL        uv=0.25
# Pillars at the corners of the middle square.
pillar    at=-8,0,-8       size=1.6,7,1.6    tex=CONCRETE_11       uv=0.5
pillar    at=8,0,-8        size=1.6,7,1.6    tex=CONCRETE_11       uv=0.5
pillar    at=-8,0,8        size=1.6,7,1.6    tex=CONCRETE_11       uv=0.5
pillar    at=8,0,8         size=1.6,7,1.6    tex=CONCRETE_11       uv=0.5
# Crates to fight round, never a closed pen.
box       at=-3,0,-11      size=1.5,1.5,1.5  tex=CRATE_A1          uv=0.6667
box       at=-1.5,0,-11    size=1.5,1.5,1.5  tex=CRATE_A1          uv=0.6667
box       at=-2.25,1.5,-11 size=1.5,1.5,1.5  tex=CRATE_A1          uv=0.6667
box       at=12,0,5        size=2,2,2        tex=CRATE_A1          uv=0.5
box       at=-12,0,-4      size=2,2,2        tex=CRATE_A1          uv=0.5
low_cover at=-5,0,1        size=3,1,0.8      tex=COVCRATE_1        uv=0.5
low_cover at=5,0,-2        size=3,1,0.8      tex=COVCRATE_1        uv=0.5
# Two raised corners behind her (0.6 m: a jump up).
platform  at=-15,0,15      size=6,0.6,6      tex=WH_PLATFORM       uv=0.5
platform  at=15,0,15       size=6,0.6,6      tex=WH_PLATFORM       uv=0.5

light ambient color=0.38,0.38,0.42
light sun     dir=-0.3,-1,-0.4 color=0.22,0.21,0.2
light point   at=0,6,0      color=0.55,0.5,0.42 range=16
light point   at=-12,6,-12  color=0.4,0.42,0.5  range=12
light point   at=12,6,-12   color=0.4,0.42,0.5  range=12
light point   at=-12,6,12   color=0.4,0.42,0.5  range=12
light point   at=12,6,12    color=0.4,0.42,0.5  range=12

spawn north      at=0,0,-17   facing=0
spawn north_east at=16,0,-16  facing=315
spawn north_west at=-16,0,-16 facing=45
spawn east       at=17,0,0    facing=270
spawn west       at=-17,0,0   facing=90
player_start     at=0,0,14    facing=180

wave 1
  spawn worker_a   class=thug_wh_1            at=north      hypo=yes
wave 2
  spawn worker_a   class=thug_wh_1            at=north_east hypo=yes
  spawn worker_b   class=thug_wh_2            at=north_west
wave 3
  spawn guard_a    class=comguy_1             at=east       hypo=yes
  spawn guard_b    class=comguy_2             at=west
wave 4
  spawn striker_a  class=striker_easy_1       at=north      hypo=yes
  spawn striker_b  class=striker_easy_2       at=east
  spawn striker_c  class=striker_easy_3       at=west
wave 5
  spawn striker_a  class=striker_med_1        at=north_east hypo=yes
  spawn striker_b  class=striker_med_2        at=north_west
  spawn blackops   class=TCTF_lite_blackops_1 at=north      weapon=w1_tap
wave 6
  spawn blackops_a class=TCTF_lite_blackops_1 at=east       hypo=yes
  spawn blackops_b class=TCTF_swat_blackops_1 at=west
wave 7
  spawn ninja_a    class=ninja_med_1          at=north_east hypo=yes
  spawn ninja_b    class=ninja_med_2          at=north_west
wave 8
  spawn elite      class=elite_med_1          at=north      hypo=yes
  spawn blackops_a class=TCTF_lite_blackops_1 at=east       weapon=w2_sap
  spawn blackops_b class=TCTF_swat_blackops_1 at=west
wave 9
  spawn ninja      class=ninja_hard_1         at=north_east hypo=yes
  spawn elite      class=elite_med_2          at=north_west
  spawn striker    class=striker_hard_1       at=north
wave 10
  spawn muro       class=muro_generic         at=north      hypo=yes
```

`game/challenges/range.level`:

```
# Shooting Range (challenge spec §3): our own long hall (docs/formats/challenge-levels.md). Weapons and ammo lie at her
# end; armed enemies spawn 30–60 m away; ammo is restocked behind the first cover row after every wave.
name range
number 91
host 1
sky 0.03,0.04,0.05
fog 0.03,0.04,0.05

# The hall: 20 x 80 m, walls 8 m high.
floor     at=0,-1,0       size=20,1,80     tex=WH_CONCRETE_256   uv=0.25
wall      at=0,-1,-40.5   size=22,9,1      tex=WH_METWALL_BOTTOM uv=0.25
wall      at=0,-1,40.5    size=22,9,1      tex=WH_METWALL_BOTTOM uv=0.25
wall      at=-10.5,-1,0   size=1,9,80      tex=WH_INTWALL        uv=0.25
wall      at=10.5,-1,0    size=1,9,80      tex=WH_INTWALL        uv=0.25
# Row A (z -26): low cover in front of her.
low_cover at=-6,0,-26     size=3,1,0.8     tex=COVCRATE_1        uv=0.5
low_cover at=0,0,-26      size=3,1,0.8     tex=COVCRATE_1        uv=0.5
low_cover at=6,0,-26      size=3,1,0.8     tex=COVCRATE_1        uv=0.5
# Row B (z -16): high crates and a pillar.
box       at=-4,0,-16     size=2,2,2       tex=CRATE_A1          uv=0.5
box       at=4,0,-16      size=2,2,2       tex=CRATE_A1          uv=0.5
pillar    at=0,0,-13      size=1.2,7,1.2   tex=CONCRETE_11       uv=0.5
# Row C (z -6): low cover.
low_cover at=-7,0,-6      size=4,1,0.8     tex=COVCRATE_1        uv=0.5
low_cover at=0,0,-6       size=2.5,1,0.8   tex=COVCRATE_1        uv=0.5
low_cover at=7,0,-6       size=4,1,0.8     tex=COVCRATE_1        uv=0.5
# Row D (z 4): high crates.
box       at=-5,0,4       size=2,2.5,2     tex=CRATE_A1          uv=0.5
box       at=0,0,6        size=2,2.5,2     tex=CRATE_A1          uv=0.5
box       at=5,0,4        size=2,2.5,2     tex=CRATE_A1          uv=0.5
# Row E (z 14): low cover.
low_cover at=-4,0,14      size=4,1,0.8     tex=COVCRATE_1        uv=0.5
low_cover at=4,0,15       size=4,1,0.8     tex=COVCRATE_1        uv=0.5
# Row F (z 26): pillars and a crate at the far end.
pillar    at=-6,0,26      size=1.2,7,1.2   tex=CONCRETE_11       uv=0.5
pillar    at=6,0,26       size=1.2,7,1.2   tex=CONCRETE_11       uv=0.5
box       at=0,0,30       size=3,2,2       tex=CRATE_A1          uv=0.5

light ambient color=0.34,0.35,0.38
light sun     dir=0.2,-1,0.3 color=0.18,0.18,0.17
light point   at=0,6,-34 color=0.55,0.52,0.45 range=14
light point   at=0,6,-20 color=0.45,0.45,0.5  range=14
light point   at=0,6,-6  color=0.45,0.45,0.5  range=14
light point   at=0,6,8   color=0.45,0.45,0.5  range=14
light point   at=0,6,22  color=0.45,0.45,0.5  range=14
light point   at=0,6,35  color=0.5,0.42,0.4   range=14

spawn far_left   at=-7,0,22 facing=180
spawn far_right  at=7,0,22  facing=180
spawn far_mid    at=0,0,19  facing=180
spawn mid_left   at=-8,0,10 facing=180
spawn mid_right  at=8,0,10  facing=180
spawn near_left  at=-8,0,-1 facing=180
spawn near_right at=8,0,-1  facing=180
player_start     at=0,0,-36 facing=0

# Her end: six weapons in a row and their ammo (clips: w1, w2, w5, w7, w8; cells: w3).
item weapon w1_tap at=-6,0.3,-32
item weapon w2_sap at=-3.6,0.3,-32
item weapon w3_phr at=-1.2,0.3,-32
item weapon w5_sbg at=1.2,0.3,-32
item weapon w7_scc at=3.6,0.3,-32
item weapon w8_mbo at=6,0.3,-32
item ammo at=-5,0.3,-30.5
item ammo at=-3,0.3,-30.5
item ammo at=-1,0.3,-30.5
item cell at=1,0.3,-30.5
item cell at=3,0.3,-30.5
item ammo at=5,0.3,-30.5
restock ammo at=-3,0.3,-29
restock ammo at=-1,0.3,-29
restock cell at=1,0.3,-29
restock cell at=3,0.3,-29

wave 1
  spawn guard_a    class=comguy_1             at=far_left   weapon=w1_tap combat=2 hypo=yes
  spawn guard_b    class=comguy_2             at=far_right  weapon=w1_tap combat=2
wave 2
  spawn guard_a    class=comguy_1             at=mid_left   weapon=w1_tap combat=2 hypo=yes
  spawn guard_b    class=comguy_2             at=far_mid    weapon=w2_sap combat=2
  spawn guard_c    class=comguy_3             at=mid_right  weapon=w1_tap combat=2
wave 3
  spawn blackops_a class=TCTF_lite_blackops_1 at=far_left   weapon=w2_sap combat=2 hypo=yes
  spawn blackops_b class=TCTF_lite_blackops_1 at=far_right  weapon=w2_sap combat=2
wave 4
  spawn striker_a  class=striker_med_1        at=near_left  weapon=w3_phr combat=2 hypo=yes
  spawn striker_b  class=striker_med_2        at=near_right weapon=w2_sap combat=2
  spawn guard      class=comguy_2             at=far_mid    weapon=w1_tap combat=2
wave 5
  spawn blackops_a class=TCTF_swat_blackops_1 at=mid_left   weapon=w3_phr combat=2 hypo=yes
  spawn blackops_b class=TCTF_lite_blackops_1 at=mid_right  weapon=w2_sap combat=2
  spawn blackops_c class=TCTF_lite_blackops_1 at=far_mid    weapon=w7_scc combat=2
wave 6
  spawn elite_a    class=elite_med_1          at=far_left   weapon=w6_vdg combat=2 hypo=yes
  spawn elite_b    class=elite_med_2          at=far_right  weapon=w3_phr combat=2
wave 7
  spawn elite      class=elite_med_3          at=far_mid    weapon=w5_sbg combat=2 hypo=yes
  spawn blackops_a class=TCTF_swat_blackops_1 at=mid_left   weapon=w7_scc combat=2
  spawn blackops_b class=TCTF_lite_blackops_1 at=mid_right  weapon=w9_scr combat=2
wave 8
  spawn sniper_a   class=sniper_generic       at=far_left   weapon=w8_mbo combat=0 hypo=yes
  spawn sniper_b   class=sniper_generic       at=far_right  weapon=w8_mbo combat=0
  spawn heavy_a    class=tanker_med_1         at=mid_left   weapon=w9_scr combat=2
  spawn heavy_b    class=tanker_med_1         at=mid_right  weapon=w7_scc combat=2
```

CMBT ids 0 (`Stand_and_Fire`) and 2 (`Shoot_and_Fight`) are the ones `scripts/range-check.sh` already runs in both sets.

- [ ] **Step 4: Run the tests to verify they pass**

Run: `unit --filter "FullyQualifiedName~ChallengeFilesTests"`, then `real --filter "FullyQualifiedName~ChallengeRealDataTests"`
Expected: PASS (4 unit; 4 real). If a spawn point fails the clearance test, move the **point**, not the cover.

If an enemy of `Both_challenges_play_their_first_wave_in_both_data_sets` never engages:
- in the range, a gunman 58 m away keeps to its CMBT range. Print its `brain.Ai.State` and distance every 300 ticks.
- if it is in Combat and never fires, change its `combat=` to 0 in the file and note why in the commit body.
- never widen `ReachDistance`.

- [ ] **Step 5: Balance pass (recorded, no code)**

Run each level with the check driver after Task 9, or read its line in Task 11. Write into the commit body of Task 11 the wave timings: the ticks from each wave's start to its last death under the check. Real balance (health, weapons) is the user's call at the gate. The plan ships the table above unchanged.

- [ ] **Step 6: Commit**

```bash
git add game/challenges/arena.level game/challenges/range.level game/export_presets.cfg \
  tests/OniNextgen.Formats.Tests/Challenges/ChallengeFilesTests.cs tests/OniNextgen.Formats.Tests/RealDataTests/ChallengeRealDataTests.cs
git commit -m "Challenge levels: the Arena (ten waves, one worker up to Muro) and the Shooting Range (eight armed waves at 30-60 m), real classes, textures and weapons of both data sets" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

## Task 9: Play a challenge in Godot (load, meshes, sky, HUD, no saves) and the check driver

**Files:**
- Create: `src/OniNextgen.Simulation/Challenges/ChallengeCheck.cs`, `game/src/Main.Challenges.cs`, `game/src/ChallengeHud.cs`
- Modify:
  - `game/src/Saves/PlaySession.cs` (`PlayModeKind.Challenge`)
  - `game/src/ViewerArgs.cs`
  - `game/src/Main.cs` (`OpenData`'s `Continue`, `StartPlay`, `_Process`)
  - `game/src/PlayMode.cs`
- Test: `tests/OniNextgen.Formats.Tests/Challenges/ChallengeCheckTests.cs`; extend `tests/OniNextgen.Formats.Tests/Saves/PlaySessionTests.cs` and `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs`

**Interfaces:**
- Consumes:
  - `LevelBuilder.Build(Level)` via `Main.ShowLevel`, `Main.StartPlay(LevelData, int, Snapshot?)`, `WeaponAssets.DecodeParticleArt(GameData, ParticleLibrary, int, known)`.
  - `Main.LoadArmory(GameData)`, `PlayMode.AfterTicks`, `UiSkin.DrawText`, `Strings.Format/Get`.
- Produces:
  - `PlayModeKind.Challenge`.
  - `ViewerArgs.Challenge : string?`, `ViewerArgs.ChallengeCheck : int?`.
  - `ChallengeCheck(string challenge, string set, int waves, int waveLimit = ChallengeCheck.WaveLimitTicks)`, with `AfterTick(LevelWorld)`, `Done`, `Passed`, `Line`, `Failure`.
  - `PlayMode.ChallengeCheck`.
  - `Main.StartChallenge(string)`, `Main.LoadChallengeAsync(string)`, `Main.RestartChallenge()`.
  - The output lines `challenge NAME: … triangles …` (load) and `challenge NAME SET: waves=W/W spawned=S reached=R killed=K respawned=X ticks=T hash=H[ FAILED reason]`.
  - Exit codes: 0 when the check passed, 11 when it failed.

- [ ] **Step 1: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Challenges/ChallengeCheckTests.cs`:

```csharp
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Challenges;

/// <summary>The headless check's driver (challenge spec §5): an invincible player; every enemy must spawn, reach her and die.</summary>
public class ChallengeCheckTests
{
    private static ChallengeCheck Run(string text, int waves, int waveLimit = ChallengeCheck.WaveLimitTicks, int maxTicks = 12000)
    {
        var world = ChallengeWorlds.World(ChallengeWorlds.Parse(text));
        world.AllPassive = true;   // they stand where they spawn
        var check = new ChallengeCheck("test", "unit", waves, waveLimit);
        while (!check.Done && world.Tick < maxTicks)
        {
            world.Step();
            check.AfterTick(world);
        }
        Assert.True(world.Player!.Invincible);
        return check;
    }

    [Fact]
    public void The_check_passes_when_each_enemy_reaches_her_and_dies()
    {
        var check = Run(ChallengeWorlds.Close, waves: 2);
        Assert.True(check.Passed, check.Line);
        Assert.Matches("^challenge test unit: waves=2/2 spawned=3 reached=3 killed=3 respawned=0 ticks=[0-9]+ hash=[0-9a-f]{16}$", check.Line);
    }

    [Fact]
    public void The_check_fails_naming_the_enemy_that_never_reached_her()
    {
        // One point 12 m away and nowhere else to go: the stuck rule cannot move it (spec issue 8), so the wave runs out.
        string far = ChallengeWorlds.Close.Replace("spawn near at=0,0,2", "spawn near at=0,0,-7").Replace("spawn b class=konoko_generic at=near\n", "");
        var check = Run(far, waves: 1, waveLimit: 2400);
        Assert.False(check.Passed);
        Assert.Contains("FAILED wave 1 took more than 2400 ticks: a never reached her", check.Line);
    }
}
```

In `PlaySessionTests.Only_story_sessions_with_a_slot_write`, add:

```csharp
        Assert.False(new PlaySession(PlayModeKind.Challenge, null, Difficulty.Hard).WritesSlot);
        Assert.False(new PlaySession(PlayModeKind.Challenge, 1, Difficulty.Hard).WritesSlot);   // even handed a slot number, a challenge writes none
```

In `ViewerArgsTests`, add:

```csharp
    [Fact]
    public void Challenge_flags_start_a_challenge_unattended()
    {
        var args = ViewerArgs.Parse(new[] { "--challenge=arena", "--challenge-check=3" });
        Assert.Equal(("arena", (int?)3), (args.Challenge, args.ChallengeCheck));
        Assert.True(args.Batch);
        Assert.False(args.ShowsMenu);
        var plain = ViewerArgs.Parse(new[] { "--challenge=range" });
        Assert.Equal(("range", (int?)null), (plain.Challenge, plain.ChallengeCheck));
        Assert.False(plain.ShowsMenu);
        Assert.Null(ViewerArgs.Parse(new[] { "--challenge-check=0" }).ChallengeCheck);
    }
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unit --filter "FullyQualifiedName~ChallengeCheckTests|FullyQualifiedName~PlaySessionTests|FullyQualifiedName~ViewerArgsTests"`
Expected: build FAIL, `CS0117: 'PlayModeKind' does not contain a definition for 'Challenge'` (and `ChallengeCheck` not found).

- [ ] **Step 3: Implement the simulation side and the arguments**

`src/OniNextgen.Simulation/Challenges/ChallengeCheck.cs`:

```csharp
namespace OniNextgen.Simulation;

/// <summary>
/// The headless challenge check's driver (challenge spec §5; <c>--challenge-check=WAVES</c>, scripts/challenges-check.sh).
/// The player stands invincible at her start. Each wave enemy must spawn, reach her (<see cref="ChallengeDirector.Engaged"/>)
/// and die: the check kills it <see cref="FightTicks"/> after it reached her. Done when <c>WAVES</c> waves are cleared
/// (passed if every enemy spawned and reached her), when the challenge is lost, or when a wave runs longer than its limit
/// (failed, naming the enemies that never reached her).
/// </summary>
public sealed class ChallengeCheck(string challenge, string set, int waves, int waveLimit = ChallengeCheck.WaveLimitTicks)
{
    /// <summary>Two minutes of game time a wave.</summary>
    public const int WaveLimitTicks = 7200;

    /// <summary>How long an enemy fights her before the check kills it.</summary>
    public const int FightTicks = 30;

    private readonly HashSet<WaveEnemy> _spawned = new();
    private readonly Dictionary<WaveEnemy, int> _reachedAt = new();
    private int _killed, _wave, _waveStart = -1;

    public bool Done { get; private set; }
    public bool Passed { get; private set; }
    public string Line { get; private set; } = "";
    public string? Failure { get; private set; }

    public void AfterTick(LevelWorld world)
    {
        if (Done || world.Challenge is not { } director || world.Player is not { } player) return;
        player.Invincible = true;
        if (director.Phase == ChallengePhase.Fighting && director.Wave != _wave)
        {
            _wave = director.Wave;
            _waveStart = world.Tick;
        }
        foreach (var e in director.Enemies)
        {
            if (e.Character is not { } c) continue;
            _spawned.Add(e);
            if (!c.Fighter.Alive) continue;
            if (!_reachedAt.ContainsKey(e) && director.Engaged(c.Fighter, player)) _reachedAt[e] = world.Tick;
            if (_reachedAt.TryGetValue(e, out int at) && world.Tick - at >= FightTicks)
            {
                c.Fighter.SetHealth(0);
                _killed++;
            }
        }
        if (director.WavesCleared >= waves) Finish(world, director, null);
        else if (director.Phase == ChallengePhase.Lost) Finish(world, director, $"the challenge was lost ({director.Summary.End})");
        else if (_waveStart >= 0 && director.Phase == ChallengePhase.Fighting && world.Tick - _waveStart > waveLimit)
            Finish(world, director, $"wave {director.Wave} took more than {waveLimit} ticks: " + string.Join(", ",
                director.Enemies.Where(e => !_reachedAt.ContainsKey(e)).Select(e => $"{e.Definition.Name} never reached her")));
    }

    private void Finish(LevelWorld world, ChallengeDirector director, string? failure)
    {
        Done = true;
        Failure = failure ?? (_reachedAt.Count == _spawned.Count ? null : $"{_spawned.Count - _reachedAt.Count} enemies died before they reached her");
        Passed = Failure is null;
        Line = $"challenge {challenge} {set}: waves={Math.Min(director.WavesCleared, waves)}/{waves} spawned={_spawned.Count} reached={_reachedAt.Count} " +
               $"killed={_killed} respawned={director.Respawns} ticks={world.Tick} hash={world.StateHash():x16}" + (Failure is null ? "" : $" FAILED {Failure}");
    }
}
```

`game/src/Saves/PlaySession.cs`: change the enum to `public enum PlayModeKind { Story, Training, Movie, Developer, Challenge }`. Also extend its summary: "…a developer run (`--level`, `--dev`), or a challenge (no slot, nothing written: challenge spec §4)."

`game/src/ViewerArgs.cs`:
- Append `string? Challenge = null, int? ChallengeCheck = null` to the record's parameter list, after `int? CostumeSeed = null`.
- `Batch`: add `|| ChallengeCheck is not null`.
- `ShowsMenu`: `(!Dev && Level is null && Challenge is null && Character is null && !PrintLevels && !Batch)`.
- In `Parse`, declare `string? challenge = null; int? challengeCheck = null;` and add these branches before the loop's last `else if`:

```csharp
            else if (arg.StartsWith("--challenge=", StringComparison.Ordinal) && arg.Length > "--challenge=".Length)
                challenge = arg["--challenge=".Length..];
            else if (arg.StartsWith("--challenge-check=", StringComparison.Ordinal) && int.TryParse(arg["--challenge-check=".Length..], NumberStyles.None,
                         CultureInfo.InvariantCulture, out int challengeWaves) && challengeWaves > 0)
                challengeCheck = challengeWaves;
```

- Append `, challenge, challengeCheck` to the final `new ViewerArgs(…)` call.
- Add to the doc comment: `--challenge=NAME` plays `game/challenges/NAME.level` (a challenge, no slot); `--challenge-check=WAVES` runs the check driver (`ChallengeCheck`), prints its line and quits (exit 0 or 11).

- [ ] **Step 4: Run the tests to verify they pass**

Run: `unit --filter "FullyQualifiedName~ChallengeCheckTests|FullyQualifiedName~PlaySessionTests|FullyQualifiedName~ViewerArgsTests"`
Expected: PASS.

- [ ] **Step 5: Implement the Godot side**

`game/src/ChallengeHud.cs`:

```csharp
using Godot;
using OniNextgen.Game.Localization;
using OniNextgen.Game.Menus;
using OniNextgen.Simulation;

namespace OniNextgen.Game;

/// <summary>
/// A challenge's own HUD lines (challenge spec §2), in our own words (strings.tsv): the banner ("Wave 3 of 10", "Wave
/// cleared", "All waves cleared") a little above the middle, and the enemies left at the top right while a wave runs.
/// </summary>
public sealed partial class ChallengeHud : Control
{
    public ChallengeDirector? Director { get; set; }

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Process(double delta)
    {
        Visible = Director is not null;
        if (Visible) QueueRedraw();
    }

    public override void _Draw()
    {
        if (Director is not { } d) return;
        float s = UiSkin.ScaleFor(Size);
        if (d.Banner is { } banner)
        {
            string text = banner.Kind switch
            {
                ChallengeBannerKind.Wave => Strings.Format("challenge.wave", banner.Wave, banner.Waves),
                ChallengeBannerKind.Cleared => Strings.Get("challenge.cleared"),
                _ => Strings.Get("challenge.victory"),
            };
            UiSkin.DrawText(this, new Vector2(Size.X / 2, Size.Y * 0.28f), text, UiSkin.FontSize(40, s), UiSkin.Text, HorizontalAlignment.Center, bold: true);
        }
        if (d.Phase == ChallengePhase.Fighting)
            UiSkin.DrawText(this, new Vector2(Size.X - 32 * s, 28 * s), Strings.Format("challenge.enemies", d.Alive), UiSkin.FontSize(20, s), UiSkin.Accent,
                HorizontalAlignment.Right);
    }
}
```

The strings `challenge.wave`, `challenge.cleared`, `challenge.victory` and `challenge.enemies` are added in Task 10. Until then, `StringTableTests.Every_key_used_in_game_code_exists` fails. **So add these four rows to `game/text/strings.tsv` in this task** (Task 10 adds the rest):

```
# Challenges (challenge spec §2, §4): the HUD.
challenge.wave	Wave {0} of {1}	Волна {0} из {1}
challenge.cleared	Wave cleared	Волна отбита
challenge.victory	All waves cleared	Все волны отбиты
challenge.enemies	Enemies: {0}	Врагов: {0}
loading.challenge	Loading {0}…	Загрузка: {0}…
challenge.arena	Arena	Арена
challenge.range	Shooting Range	Тир
```

`game/src/PlayMode.cs`:
- Fields: add `private ChallengeHud _challengeHud = null!;` and `public ChallengeCheck? ChallengeCheck { get; set; }`. Document the latter: "`--challenge-check`: the check driver, called after every stepped tick (challenge spec §5)."
- In `_Ready`, after `AddChild(_hudLayer);`:
  ```csharp
          _hudLayer.AddChild(_challengeHud = new ChallengeHud { Name = GodotNames.Of("ChallengeHud") });
  ```
- In `_Process`, first line: `_challengeHud.Director = _levelWorld?.Challenge;`.
- In `AfterTicks`:
  - after `if (Kind == PlayModeKind.Movie) return;` add `ChallengeCheck?.AfterTick(world);`;
  - change `if (Kind == PlayModeKind.Story) _deathFading = true;` to `if (Kind is PlayModeKind.Story or PlayModeKind.Challenge) _deathFading = true;   // a challenge's results come after the fade (challenge spec §4)`.

`game/src/Main.cs`:
- `OpenData`'s local `Continue()`: before `else if (_args.Level is int number)`, insert:
  ```csharp
              else if (_args.Challenge is { } challenge)
              {
                  _session = new PlaySession(PlayModeKind.Challenge, null, _args.Difficulty ?? ChallengeDifficultyOrNormal);
                  SetSlot(null);
                  DropFiles();
                  _ = LoadChallengeAsync(challenge);
              }
  ```
  `ChallengeDifficultyOrNormal` is a stop-gap expression body in `Main.Challenges.cs` that returns `Difficulty.Normal` until Task 10 adds the setting. Task 10 replaces it with `_settings.ChallengeDifficulty`.
- `StartPlay`:
  - `Scripts = !_args.NoScripts && kind is not (PlayModeKind.Training or PlayModeKind.Challenge)`;
  - replace `_play.WarmCapture();   // behind the loading screen (spec §8.8)` with `if (kind != PlayModeKind.Challenge) _play.WarmCapture();   // behind the loading screen (spec §8.8); a challenge never captures (challenge spec §4)`;
  - change `if (!_args.NoScripts || kind == PlayModeKind.Training) _levelCharacters?.SetEnabled(false);` to `… || kind is PlayModeKind.Training or PlayModeKind.Challenge) …`;
  - in the `play:` print, extend `kind is PlayModeKind.Training or PlayModeKind.Movie` to also name `PlayModeKind.Challenge`.
- `_Process`:
  - after `StepRestoreBench();`:
    ```csharp
            if (_play.ChallengeCheck is { Done: true } challengeCheck && !_challengeReported)
            {
                _challengeReported = true;
                GD.Print(challengeCheck.Line);
                GetTree().Quit(challengeCheck.Passed ? 0 : 11);
                return;
            }
    ```
  - in the timeout sum, add `+ (_args.ChallengeCheck is null ? 0 : PlaythroughTimeoutSeconds)`.

`game/src/Main.Challenges.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Game.Localization;
using OniNextgen.Game.Saves;
using OniNextgen.Simulation;

namespace OniNextgen.Game;

/// <summary>
/// The challenge levels in the game (challenge spec §4): a challenge is loaded from <c>res://challenges/NAME.level</c>
/// over the player's data and played with no slot. There are no autosaves, no Continue and no suspend save, and the slot
/// system is never touched. The difficulty is Settings' challenge difficulty.
/// </summary>
public partial class Main
{
    private string? _challengeName;
    private bool _challengeReported;

    /// <summary>Task 10 replaces every use with <c>_settings.ChallengeDifficulty</c>.</summary>
    private Difficulty ChallengeDifficultyOrNormal => Difficulty.Normal;

    private static string ChallengePath(string name) => $"res://challenges/{name}.level";

    /// <summary>A challenge from the menus: a session with no slot (a fresh memory store), Play from the menus (its pause menu, its results).</summary>
    private void StartChallenge(string name)
    {
        _session = new PlaySession(PlayModeKind.Challenge, null, ChallengeDifficultyOrNormal);
        SetSlot(null);
        DropFiles();
        _memoryCheckpoints = new MemoryCheckpointStore();
        _menuGame = true;
        _overlay.SetHelpVisible(false);
        ApplyDeveloperTools();
        _menu.CloseAll();
        _ = LoadChallengeAsync(name);
    }

    private async Task LoadChallengeAsync(string name)
    {
        if (_data is not { } data || _loading.Visible) return;
        _picker.Hide();
        StopPlay();
        _levelLoads++;
        _challengeName = name;
        _challengeReported = false;
        _loading.Begin(Strings.Format("loading.challenge", Strings.Get(name == "range" ? "challenge.range" : "challenge.arena")));
        var clock = Stopwatch.StartNew();
        LevelData? levelData = null;
        var cancel = new System.Threading.CancellationTokenSource();
        _loadCancel = cancel;
        try
        {
            string path = ChallengePath(name);
            string text = Godot.FileAccess.GetFileAsString(path);
            if (Godot.FileAccess.GetOpenError() != Error.Ok) throw new System.IO.IOException($"{path}: {Godot.FileAccess.GetOpenError()}");
            var challenge = ChallengeParser.Parse(text, name + ".level");
            var armory = _weapons?.Armory;
            var armoryArt = _weapons?.ParticleArt;
            var work = Task.Run(() =>
            {
                (Armory Armory, IReadOnlyDictionary<string, ParticleArt> Art)? fresh = armory is null ? LoadArmory(data) : null;
                var load = new LoadOptions
                {
                    Progress = p =>
                    {
                        cancel.Token.ThrowIfCancellationRequested();   // the game is quitting (_ExitTree): stop decoding
                        _loading.Report(0.9f * p);
                    },
                };
                var loaded = ChallengeDataLoader.Load(data, challenge, fresh?.Armory ?? armory!, line => GD.Print(line), _settings.TextEncoding, load);
                try
                {
                    var art = new Dictionary<string, ParticleArt>(
                        WeaponAssets.DecodeParticleArt(data, loaded.Particles!, challenge.HostLevel, fresh?.Art ?? armoryArt), StringComparer.Ordinal);
                    cancel.Token.ThrowIfCancellationRequested();
                    return (loaded, fresh, art);
                }
                catch
                {
                    loaded.Dispose();   // cancelled or failed: nobody gets the level data
                    throw;
                }
            }, cancel.Token);
            _loadWork = work;
            var (built, freshArmory, levelArt) = await work;
            levelData = built;
            if (freshArmory is { } f && ReferenceEquals(data, _data)) _weapons = new WeaponAssets(f.Armory, f.Art);
            _weapons?.SetLevelParticleArt(levelArt);
            ShowLevel(levelData.Level, NoCharacters());
            _environment.BackgroundMode = Godot.Environment.BGMode.Color;
            _environment.BackgroundColor = new Color(challenge.Sky.X, challenge.Sky.Y, challenge.Sky.Z);
            _levelData = levelData;
            levelData = null;
            StartPlay(_levelData, 0);
            if (_args.ChallengeCheck is { } waves && _args.Challenge == name)
                _play.ChallengeCheck = new ChallengeCheck(name, data.Edition == DataEdition.AnniversaryEdition ? "ae" : "vanilla", waves);
            UiFonts.SetBitmapFamily(_levelData.Interface.Font, _levelData.Text.Encoding);
            var level = _levelData.Level;
            GD.Print($"challenge {name}: {clock.ElapsedMilliseconds} ms, {level.Geometry.TriangleCount} triangles, {level.Textures.Count} textures " +
                     $"({level.Textures.Count(t => ReferenceEquals(t, ChallengeRoomBuilder.Neutral))} neutral), {level.Collision.TriangleCount} collision triangles, " +
                     $"{level.Navigation.CellCount} nav cells, {_levelData.Classes.Count} classes");
            _overlay.SetLevel(level, clock.ElapsedMilliseconds);
            if (_args.ExitAfterLoad) GetTree().Quit(0);
        }
        catch (OperationCanceledException)
        {
            // The game quits: nothing to show.
        }
        catch (Exception ex)
        {
            levelData?.Dispose();
            GD.PushError(ex.ToString());
            Fail($"Could not load the challenge '{name}':\n\n{ex.Message}", () => QuitToMainMenu());
        }
        finally
        {
            _loadCancel = null;
            cancel.Dispose();
            _loading.End();
        }
    }

    /// <summary>The pause menu's Restart and the results' Again: a new world over the loaded level (Stop, then Start, as --restore-bench does).</summary>
    private void RestartChallenge()
    {
        if (_levelData?.Challenge is null) return;
        _menu.CloseAll();
        GD.Print($"challenge {_challengeName}: restart");
        StartPlay(_levelData, 0);
        UpdatePlayFocus();
    }

    private static LevelCharacters NoCharacters() => new()
    {
        Placements = Array.Empty<CharacterPlacement>(),
        Classes = new Dictionary<string, Character>(),
        Unresolved = Array.Empty<CharacterPlacement>(),
        Issues = Array.Empty<LoadIssue>(),
        UnresolvedPlaceholders = Array.Empty<string>(),
    };
}
```

- [ ] **Step 6: Build and run headless**

```bash
dotnet build game/OniNextgen.Game.csproj
for set in AE VANILLA; do var="ONI_DATA_$set"; for name in arena range; do
  log="$(mktemp -d "$SCRATCH/godot.XXXXXX")"
  ONI_DATA="${!var}" "$GODOT" --headless --fixed-fps 60 --log-file "$log/godot.log" --path game -- --challenge="$name" --exit-after-load \
    --settings="$SCRATCH/settings.cfg" --save-root="$SCRATCH/saves" 2>&1 | grep -E '^challenge |^(ERROR|USER ERROR)|Exception'; echo "exit=$?"
  ONI_DATA="${!var}" "$GODOT" --headless --fixed-fps 60 --log-file "$log/godot.log" --path game -- --challenge="$name" --challenge-check=1 \
    --settings="$SCRATCH/settings.cfg" --save-root="$SCRATCH/saves" 2>&1 | grep -E '^challenge [a-z]+ (ae|vanilla): |^(ERROR|USER ERROR)|Exception'
  rm -rf "$log"
done; done
find "$SCRATCH/saves" -type f 2>/dev/null | wc -l
```

Expected for each set and level:
- a `challenge NAME: … triangles, N textures (0 neutral), … nav cells, … classes` line;
- a `challenge NAME ae|vanilla: waves=1/1 … ` line without `FAILED`;
- no ERROR or Exception;
- `0` files under the save root.

The windowed look (meshes, textures, light, sky, HUD banner) is **unverified** by the worker. Give the user the command to run when away from the machine:

```
ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- --challenge=arena --screenshot="$TMPDIR/arena.png" --settle=300 --settings="$TMPDIR/s.cfg" --save-root="$TMPDIR/saves"
```

- [ ] **Step 7: Run the unit suite and commit**

Run: `unit`
Expected: PASS (`StringTableTests.Every_key_used_in_game_code_exists` included).

```bash
git add src/OniNextgen.Simulation/Challenges/ChallengeCheck.cs game/src/Main.Challenges.cs game/src/ChallengeHud.cs game/src/Saves/PlaySession.cs \
  game/src/ViewerArgs.cs game/src/Main.cs game/src/PlayMode.cs game/text/strings.tsv \
  tests/OniNextgen.Formats.Tests/Challenges/ChallengeCheckTests.cs tests/OniNextgen.Formats.Tests/Saves/PlaySessionTests.cs \
  tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs
git commit -m "Challenge levels in the game: --challenge loads a room over the player's data and plays it with no slot, the wave banner, the headless check driver" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

## Task 10: Menus: Challenges entry, pause Restart and Quit, results, difficulty, English and Russian

**Files:**
- Create: `game/src/Menus/ChallengesScreen.cs`, `game/src/Menus/ChallengeResultsScreen.cs`, `game/src/Menus/Model/ChallengeCatalog.cs`, `scripts/menu-runs/challenge-no-slot.txt`
- Modify:
  - `game/src/Menus/MainMenu.cs`, `game/src/Menus/PauseMenu.cs`, `game/src/Menus/Model/MenuScreenIds.cs`
  - `game/src/Settings.cs`, `game/src/Menus/SettingsScreen.cs`
  - `game/src/Main.cs`, `game/src/Main.Challenges.cs`
  - `game/text/strings.tsv`
- Test: `tests/OniNextgen.Formats.Tests/Menus/ChallengeCatalogTests.cs`; extend `tests/OniNextgen.Formats.Tests/Menus/MenuScreenIdTests.cs`

**Interfaces:**
- Consumes:
  - `MenuScreen`, `MenuList("entry", row, visibleRows)` (ids `entry0`, `entry1`…), `MenuButton(id, labelKey, row[, column])`, `Confirm.Ask(titleKey, bodyKey, Action)` (ids `yes`, `no`).
  - `Main.PauseTabs`, `Main.SettingsPage`.
- Produces:
  - `ChallengeEntry(Id, TitleKey, DetailKey)`, `ChallengeCatalog.All`, `ChallengeCatalog.Time(int ticks)`, `ChallengeCatalog.ResultKey(ChallengeEnd)`, `ChallengeCatalog.ParseDifficulty(string?)`, `ChallengeCatalog.DifficultyName(Difficulty)`.
  - `MenuScreenId.Challenges` / `ChallengeResults` ("challenges", "challenge-results").
  - `PauseMenu(IReadOnlyList<string>? ids = null)`, `PauseMenu.ChallengeIds`, event `RestartChallenge`.
  - `Settings.ChallengeDifficulty` (`[play] challenge_difficulty`).
  - Events `ChallengesScreen.Chosen(string)`, `ChallengeResultsScreen.Again` / `ToMenu`, `MainMenu.ChallengesChosen`.

- [ ] **Step 1: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Menus/ChallengeCatalogTests.cs`:

```csharp
using System.Runtime.CompilerServices;
using OniNextgen.Formats.Templates;
using OniNextgen.Game.Localization;
using OniNextgen.Game.Menus;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Menus;

/// <summary>The Challenges list, the results' wording and the challenge difficulty setting (challenge spec §4).</summary>
public class ChallengeCatalogTests
{
    [Fact]
    public void The_list_is_the_arena_then_the_range_and_each_has_its_level_file()
    {
        Assert.Equal(new[] { "arena", "range" }, ChallengeCatalog.All.Select(e => e.Id));
        foreach (var e in ChallengeCatalog.All) Assert.True(File.Exists(RepoPath("game", "challenges", e.Id + ".level")), e.Id);
    }

    [Fact]
    public void Every_key_has_english_and_russian_words()
    {
        var table = StringTable.Parse(File.ReadAllText(RepoPath("game", "text", "strings.tsv")));
        var keys = ChallengeCatalog.All.SelectMany(e => new[] { e.TitleKey, e.DetailKey })
            .Concat(Enum.GetValues<ChallengeEnd>().Where(e => e != ChallengeEnd.Playing).Select(ChallengeCatalog.ResultKey));
        foreach (string key in keys)
        {
            Assert.True(table.Has(key), key);
            Assert.False(string.IsNullOrWhiteSpace(table.Get(key, Language.Ru)), key);
        }
        Assert.Equal("Испытания", table.Get("menu.main.challenges", Language.Ru));
        Assert.Equal("Арена", table.Get("challenge.arena", Language.Ru));
        Assert.Equal("Тир", table.Get("challenge.range", Language.Ru));
        Assert.Equal("Shooting Range", table.Get("challenge.range", Language.En));
    }

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(59, "0:00")]
    [InlineData(60 * 67, "1:07")]
    [InlineData(60 * 3600, "60:00")]
    [InlineData(-5, "0:00")]
    public void Time_is_minutes_and_seconds_of_ticks(int ticks, string expected) => Assert.Equal(expected, ChallengeCatalog.Time(ticks));

    [Theory]
    [InlineData("easy", Difficulty.Easy)]
    [InlineData(" Hard ", Difficulty.Hard)]
    [InlineData("normal", Difficulty.Normal)]
    [InlineData("", Difficulty.Normal)]
    [InlineData(null, Difficulty.Normal)]
    [InlineData("insane", Difficulty.Normal)]
    public void The_difficulty_setting_reads_back_with_normal_as_the_default(string? text, Difficulty expected)
    {
        Assert.Equal(expected, ChallengeCatalog.ParseDifficulty(text));
        Assert.Equal(expected, ChallengeCatalog.ParseDifficulty(ChallengeCatalog.DifficultyName(expected)));
    }

    private static string RepoPath(params string[] parts) =>
        Path.GetFullPath(Path.Combine(new[] { Here(), "..", "..", ".." }.Concat(parts).ToArray()));

    private static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
}
```

In `MenuScreenIdTests.Every_screen_name_round_trips`, add:

```csharp
        Assert.Equal("challenges", MenuScreenIds.Name(MenuScreenId.Challenges));
        Assert.Equal("challenge-results", MenuScreenIds.Name(MenuScreenId.ChallengeResults));
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `unit --filter "FullyQualifiedName~ChallengeCatalogTests|FullyQualifiedName~MenuScreenIdTests"`
Expected: build FAIL, `CS0103: The name 'ChallengeCatalog' does not exist`.

- [ ] **Step 3: Implement the model, the ids and the strings**

`game/src/Menus/Model/ChallengeCatalog.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;

namespace OniNextgen.Game.Menus;

/// <summary>A challenge the menu lists: its level file's name (<c>game/challenges/ID.level</c>) and its title and line of detail.</summary>
public sealed record ChallengeEntry(string Id, string TitleKey, string DetailKey);

/// <summary>The challenge levels (challenge spec §4) as the menus show them, the results' words, and the challenge difficulty setting's names. Pure C# (no Godot types).</summary>
public static class ChallengeCatalog
{
    public static readonly IReadOnlyList<ChallengeEntry> All = new[]
    {
        new ChallengeEntry("arena", "challenge.arena", "challenge.arena_detail"),
        new ChallengeEntry("range", "challenge.range", "challenge.range_detail"),
    };

    public static string TitleKey(string id) => All.FirstOrDefault(e => e.Id == id)?.TitleKey ?? All[0].TitleKey;

    /// <summary>The results' time: minutes and seconds of 60 Hz ticks ("3:07").</summary>
    public static string Time(int ticks)
    {
        int seconds = Math.Max(0, ticks) / 60;
        return $"{seconds / 60}:{seconds % 60:00}";
    }

    /// <summary>The results' heading for how the challenge ended.</summary>
    public static string ResultKey(ChallengeEnd end) => end switch
    {
        ChallengeEnd.Victory => "challenge.results_victory",
        ChallengeEnd.OutOfBounds => "challenge.results_out",
        _ => "challenge.results_died",
    };

    /// <summary><c>[play] challenge_difficulty</c>: easy, normal or hard, case and spaces ignored; anything else is Normal.</summary>
    public static Difficulty ParseDifficulty(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        "easy" => Difficulty.Easy,
        "hard" => Difficulty.Hard,
        _ => Difficulty.Normal,
    };

    public static string DifficultyName(Difficulty difficulty) => difficulty switch
    {
        Difficulty.Easy => "easy",
        Difficulty.Hard => "hard",
        _ => "normal",
    };
}
```

`game/src/Menus/Model/MenuScreenIds.cs`:
- Append `Challenges, ChallengeResults` to `MenuScreenId`.
- In `TryParse`, add `"challenges" => (true, MenuScreenId.Challenges),` and `"challenge-results" => (true, MenuScreenId.ChallengeResults),`.
- In `Name`, add `MenuScreenId.Challenges => "challenges",` and `MenuScreenId.ChallengeResults => "challenge-results",`.
- Add both to the doc comment.

`game/text/strings.tsv`, appended to the Task 9 rows:

```
menu.main.challenges	Challenges	Испытания
challenges.title	Challenges	Испытания
challenges.note	Bonus rooms outside the story · nothing is saved · the difficulty is in Settings	Бонусные комнаты вне сюжета · ничего не сохраняется · сложность — в Настройках
challenge.arena_detail	Ten waves, from one worker up to Muro	Десять волн: от одного рабочего до Муро
challenge.range_detail	Eight waves of armed enemies at range	Восемь волн вооружённых врагов на дистанции
challenge.results_victory	Victory	Победа
challenge.results_died	Defeat	Поражение
challenge.results_out	Defeat: she left the room	Поражение: она покинула комнату
challenge.results_waves	Waves cleared: {0} of {1}	Отбито волн: {0} из {1}
challenge.results_time	Time: {0}	Время: {0}
challenge.results_kills	Enemies defeated: {0}	Повержено врагов: {0}
challenge.again	Again	Ещё раз
challenge.menu	Menu	В меню
challenge.quit_title	Quit the challenge?	Выйти из испытания?
challenge.quit_body	Nothing is saved in a challenge.	В испытаниях ничего не сохраняется.
pause.restart_challenge	Restart	Начать заново
settings.gameplay.challenge_difficulty	Difficulty of challenges	Сложность испытаний
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `unit --filter "FullyQualifiedName~ChallengeCatalogTests|FullyQualifiedName~MenuScreenIdTests|FullyQualifiedName~StringTableTests"`
Expected: PASS.

- [ ] **Step 5: Implement the screens, the pause menu, the setting and Main's wiring**

`game/src/Menus/ChallengesScreen.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// Challenges (challenge spec §4): the bonus levels (<see cref="ChallengeCatalog"/>) by our own titles. Choosing one raises
/// <see cref="Chosen"/>, and it plays with no slot. Quitting it from the pause menu returns here. Back returns to the main
/// menu. Modelled on <see cref="TrainingScreen"/>.
/// </summary>
public sealed partial class ChallengesScreen : MenuScreen
{
    private static readonly Rect2 PanelRect = new(140, 90, 1000, 540);
    private const int VisibleRows = 4;

    private readonly IReadOnlyList<ChallengeEntry> _entries;
    private readonly MenuList _list;
    private readonly string? _focus;

    /// <param name="focus">The challenge to focus (the one just left), or null for the first.</param>
    public ChallengesScreen(IReadOnlyList<ChallengeEntry> entries, string? focus = null)
    {
        _entries = entries;
        _list = Add(new MenuList("entry", 0, VisibleRows),
            new Rect2(PanelRect.Position.X + 60, PanelRect.Position.Y + 110, PanelRect.Size.X - 120, VisibleRows * 58));
        _list.Chosen += index => Chosen?.Invoke(_entries[index].Id);
        Fill();
        int at = entries.ToList().FindIndex(e => e.Id == focus);
        _focus = at >= 0 ? _list.IdOf(at) : null;
        Add(new MenuButton("back", "menu.back", 1000), new Rect2(PanelRect.Position.X + (PanelRect.Size.X - 300) / 2, PanelRect.End.Y - 76, 300, 46))
            .Pressed += () => Canvas?.Pop();
    }

    public event Action<string>? Chosen;

    public override string? InitialFocus => _focus;

    public override MenuPage BuildPage() => Page("challenges");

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
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 26) * s, Strings.Get("challenges.title"), UiSkin.FontSize(30, s), UiSkin.Text,
            HorizontalAlignment.Center, bold: true);
        string note = Strings.Get("challenges.note");
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 72) * s, note,
            UiSkin.FitSize(note, UiSkin.FontSize(16, s), (PanelRect.Size.X - 80) * s), UiSkin.Accent, HorizontalAlignment.Center);
    }

    private void Fill() => _list.Rows = _entries.Select(e => (Strings.Get(e.TitleKey), (string?)Strings.Get(e.DetailKey), true)).ToList();
}
```

`game/src/Menus/ChallengeResultsScreen.cs`:

```csharp
using System;
using Godot;
using OniNextgen.Game.Localization;
using OniNextgen.Simulation;

namespace OniNextgen.Game.Menus;

/// <summary>
/// A challenge's results (challenge spec §4), over the frozen world: victory or defeat, waves cleared, time and enemies
/// defeated; Again starts it afresh and Menu returns to the Challenges list. Back does nothing (a choice is needed).
/// </summary>
public sealed partial class ChallengeResultsScreen : MenuScreen
{
    private static readonly Rect2 PanelRect = new(340, 150, 600, 420);
    private readonly ChallengeSummary _summary;

    public ChallengeResultsScreen(ChallengeSummary summary)
    {
        _summary = summary;
        Add(new MenuButton("again", "challenge.again", 0, 0), new Rect2(PanelRect.Position.X + 40, PanelRect.End.Y - 80, 250, 46)).Pressed += () => Again?.Invoke();
        Add(new MenuButton("menu", "challenge.menu", 0, 1), new Rect2(PanelRect.End.X - 290, PanelRect.End.Y - 80, 250, 46)).Pressed += () => ToMenu?.Invoke();
    }

    public event Action? Again, ToMenu;

    public override bool ShowsBackground => false;

    public override MenuPage BuildPage() => Page("challenge_results", backCloses: false);

    public override void _Draw()
    {
        float s = UiScale;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0.01f, 0.03f, 0.66f));
        var panel = ToWindow(PanelRect);
        UiSkin.DrawPanel(this, panel, s);
        var centre = panel.Position + new Vector2(PanelRect.Size.X / 2, 0) * s;
        UiSkin.DrawText(this, centre + new Vector2(0, 30) * s, Strings.Get(ChallengeCatalog.ResultKey(_summary.End)), UiSkin.FontSize(36, s),
            _summary.End == ChallengeEnd.Victory ? UiSkin.Text : UiSkin.Danger, HorizontalAlignment.Center, bold: true);
        UiSkin.DrawText(this, centre + new Vector2(0, 120) * s, Strings.Format("challenge.results_waves", _summary.WavesCleared, _summary.Waves),
            UiSkin.FontSize(22, s), UiSkin.Accent, HorizontalAlignment.Center);
        UiSkin.DrawText(this, centre + new Vector2(0, 165) * s, Strings.Format("challenge.results_time", ChallengeCatalog.Time(_summary.Ticks)),
            UiSkin.FontSize(22, s), UiSkin.Accent, HorizontalAlignment.Center);
        UiSkin.DrawText(this, centre + new Vector2(0, 210) * s, Strings.Format("challenge.results_kills", _summary.Kills),
            UiSkin.FontSize(22, s), UiSkin.Accent, HorizontalAlignment.Center);
    }
}
```

`game/src/Menus/MainMenu.cs`:
- `ButtonStep` from 58 to 54 (eight rows fit the 470-high panel: the last ends at 196 + 7 × 54 + 46 = 620 < 638).
- Rows: `training` 4, then `Button("challenges", "menu.main.challenges", 5, () => ChallengesChosen?.Invoke());`, `settings` 6, `quit` 7.
- Add `ChallengesChosen` to the event list.
- Add "Challenges" to the class summary after "Training Room".

`game/src/Menus/PauseMenu.cs`:
- Replace the static `Ids` with:
  ```csharp
      private static readonly string[] StoryIds = { "resume", "restart", "earlier", "objectives", "items", "weapons", "diary", "moves", "help", "settings", "quit" };

      /// <summary>A challenge's pause menu (challenge spec §4): no saves to go back to, so Restart starts the challenge again; no objectives, items or diary.</summary>
      public static readonly string[] ChallengeIds = { "resume", "restart_challenge", "moves", "help", "settings", "quit" };

      private readonly string[] _ids;
  ```
- The constructor becomes `public PauseMenu(IReadOnlyList<string>? ids = null)`. Its first statement is `_ids = (ids ?? StoryIds).ToArray();`, and the loop runs over `_ids`.
- `PanelHeight` and `PanelTop` become instance properties (`private float PanelHeight => Top + _ids.Length * Step + 30;`, `private float PanelTop => …`).
- Add `RestartChallenge` to the events, and `"restart_challenge" => RestartChallenge,` to `Chosen`'s switch.
- Add `using System.Collections.Generic; using System.Linq;`.

`game/src/Settings.cs`:
- Add `using OniNextgen.Formats.Templates;`.
- Add the property:
  ```csharp
      /// <summary>The challenges' difficulty (<c>[play] challenge_difficulty</c>; challenge spec §4 "the one in Settings"): Normal by default.</summary>
      public Difficulty ChallengeDifficulty { get; set; } = Difficulty.Normal;
  ```
- In `Load`, after `UnlockAllLevels`: `settings.ChallengeDifficulty = ChallengeCatalog.ParseDifficulty(config.GetValue("play", "challenge_difficulty", "normal").AsString());`.
- In `Save`, after `unlock_all_levels`: `config.SetValue("play", "challenge_difficulty", ChallengeCatalog.DifficultyName(ChallengeDifficulty));`.

`game/src/Menus/SettingsScreen.cs`: replace the read-only difficulty `Place(2, new Choice("difficulty", …)).SetEnabled("difficulty", false);` with:

```csharp
        if (difficulty is null)
            // Outside a story game the row is the challenges' difficulty (challenge spec §4), changed here and saved at once.
            Place(2, new Choice("difficulty", "settings.gameplay.challenge_difficulty", 1, new[] { "difficulty.easy", "difficulty.normal", "difficulty.hard" },
                (int)s.ChallengeDifficulty), new Rect2(RowX, RowTop + RowStep, halfRow, RowHeight)).Changed += i => Save(() => s.ChallengeDifficulty = (Difficulty)i);
        else
            Place(2, new Choice("difficulty", "settings.gameplay.difficulty", 1, new[] { difficultyKey }, 0), new Rect2(RowX, RowTop + RowStep, halfRow, RowHeight))
                .SetEnabled("difficulty", false);
```

`game/src/Main.Challenges.cs`:
- Delete `ChallengeDifficultyOrNormal`; use `_settings.ChallengeDifficulty` in `StartChallenge` and in `Main.cs`'s `--challenge` branch.
- Replace the `Strings.Get(name == "range" ? …)` in the loading line with `Strings.Get(ChallengeCatalog.TitleKey(name))`.
- Add `using OniNextgen.Game.Menus;` and:

```csharp
    private ChallengesScreen ChallengesPage()
    {
        var screen = new ChallengesScreen(ChallengeCatalog.All, _challengeName);
        screen.Chosen += StartChallenge;
        return screen;
    }

    /// <summary>Esc or Start in a challenge (challenge spec §4): Resume, Restart, Moves, Help, Settings, Quit to menu (no save options).</summary>
    private void ShowChallengePauseMenu()
    {
        var pause = new PauseMenu(PauseMenu.ChallengeIds);
        pause.Resume += () => _menu.CloseAll();
        pause.RestartChallenge += RestartChallenge;
        pause.Moves += () => _menu.Push(PauseTabs(PauseTabsScreen.MovesTab));
        pause.Help += () => _menu.Push(PauseTabs(PauseTabsScreen.HelpTab));
        pause.SetItemEnabled("settings", true);
        pause.Settings += () => _menu.Push(SettingsPage(0, overPlay: true));
        pause.QuitToMenu += () => _menu.Push(Confirm.Ask("challenge.quit_title", "challenge.quit_body", () => QuitToMainMenu()));
        _menu.Show(pause);
        UpdatePlayFocus();
    }

    /// <summary>Victory (after its delay) or defeat (after the death fade): the results over the frozen world.</summary>
    private void ShowChallengeResults()
    {
        if (_play.Level?.Challenge is not { } director) return;
        var summary = director.Summary;
        GD.Print($"challenge {_challengeName}: {summary.End}, waves {summary.WavesCleared}/{summary.Waves}, {summary.Ticks} ticks, {summary.Kills} kills, {summary.Respawns} respawns");
        var screen = new ChallengeResultsScreen(summary);
        screen.Again += RestartChallenge;
        screen.ToMenu += () => QuitToMainMenu();
        _menu.Show(screen);
        UpdatePlayFocus();
    }
```

`game/src/Main.cs`:
- `ShowMainMenu`: after the `training` lines, add `main.ChallengesChosen += () => _menu.Push(ChallengesPage());`.
- `ShowPauseMenu`: first lines:
  ```csharp
          if (_session?.Kind == PlayModeKind.Challenge)
          {
              ShowChallengePauseMenu();
              return;
          }
  ```
- `OnLevelWon` and `OnDeathFaded`: after their `if (!_play.Active …) return;` line, insert:
  ```csharp
          if (_session?.Kind == PlayModeKind.Challenge)
          {
              ShowChallengeResults();
              return;
          }
  ```
- `QuitToMainMenu`: add `else if (from == PlayModeKind.Challenge) _menu.Push(ChallengesPage());` after the Training branch.
- `OpenMenuFromArgs`'s switch:
  ```csharp
              case MenuScreenId.Challenges:
                  _menu.Push(ChallengesPage());
                  break;
              case MenuScreenId.ChallengeResults:
                  GD.PushWarning($"--menu={_args.Menu} needs a challenge played to its end");
                  break;
  ```
- `ScreenOf`, before `_ =>`:
  ```csharp
          ChallengesScreen => (MenuScreenId.Challenges, 0),
          ChallengeResultsScreen => (MenuScreenId.ChallengeResults, 0),
  ```

`scripts/menu-runs/challenge-no-slot.txt`:

```
# A challenge from the main menu (challenge spec §4) touches no slot: no autosave, no suspend save, no Continue; its pause
# menu has Restart and Quit and no autosave items; Quit returns to the Challenges list. Our own step file for scripts/menu-check.sh.
expect screen main
expect disabled continue
choose challenges
expect screen challenges
choose entry0
wait 300
expect playing
pause
expect screen pause
expect enabled restart_challenge
expect absent earlier
expect absent objectives
choose restart_challenge
wait 120
expect playing
pause
choose quit
choose yes
expect screen challenges
press back
expect screen main
expect disabled continue
expect slot 1 empty
expect slot 2 empty
expect slot 3 empty
expect saves 1 0
```

- [ ] **Step 6: Build, unit tests, and the menu run headless**

```bash
dotnet build game/OniNextgen.Game.csproj
unit
for set in AE VANILLA; do var="ONI_DATA_$set"; saves="$(mktemp -d "$SCRATCH/menu.XXXXXX")"
  ONI_DATA="${!var}" "$GODOT" --headless --fixed-fps 60 --log-file "$saves/godot.log" --path game -- \
    --menu-input="$PWD/scripts/menu-runs/challenge-no-slot.txt" --save-root="$saves" --settings="$saves/settings.cfg" 2>&1 \
    | grep -E '^menu [a-z0-9-]+ (ae|vanilla): |^menu run failed|^(ERROR|USER ERROR)|Exception'; echo "exit=${PIPESTATUS[0]}"
  find "$saves" -type f ! -name godot.log ! -name settings.cfg | wc -l; rm -rf "$saves"; done
```

Expected:
- a build with 0 errors and unit tests that pass;
- per set, a `menu challenge-no-slot ae|vanilla: steps 26/26 …` line and exit 0;
- `0` files beside the log and settings (no slot or snapshot file was written).

- [ ] **Step 7: Commit**

```bash
git add game/src/Menus/ChallengesScreen.cs game/src/Menus/ChallengeResultsScreen.cs game/src/Menus/Model/ChallengeCatalog.cs game/src/Menus/Model/MenuScreenIds.cs \
  game/src/Menus/MainMenu.cs game/src/Menus/PauseMenu.cs game/src/Settings.cs game/src/Menus/SettingsScreen.cs game/src/Main.cs game/src/Main.Challenges.cs \
  game/text/strings.tsv scripts/menu-runs/challenge-no-slot.txt tests/OniNextgen.Formats.Tests/Menus/ChallengeCatalogTests.cs \
  tests/OniNextgen.Formats.Tests/Menus/MenuScreenIdTests.cs
git commit -m "Challenges menu: Arena and Shooting Range from the main menu, a pause menu with Restart and Quit, a results screen, the difficulty in Settings, English and Russian" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

## Task 11: `challenges-check.sh`, all-checks, docs, and the story checks unchanged

**Files:**
- Create: `scripts/challenges-check.sh`
- Modify: `scripts/all-checks.sh`, `docs/formats/challenge-levels.md`, `README.md`

**Interfaces:**
- Consumes: `--challenge=NAME --challenge-check=WAVES` (Task 9), `--frame-stats=SECONDS --settle=N` (the `frame-stats … fps=N …` line, `FrameStats.Summary`).
- Produces:
  - the check's line per run, `[SET] challenge NAME set: waves=…`, and its exit code (0 when every run passed);
  - with `CHALLENGES_FPS=1`, a line `[SET] challenge NAME fps=N` per run, which fails below 60.

- [ ] **Step 1: Write the check script**

`scripts/challenges-check.sh`:

```bash
#!/usr/bin/env bash
# Challenge levels check (challenge spec §5). For each challenge (arena, range) of both data sets, Play loads it from
# game/challenges/ and the wave director runs its first CHALLENGES_WAVES (default 3) waves while the check driver keeps
# Konoko invincible at her start (--challenge-check). Every enemy must spawn, reach her (within 4 m, or hit her with a
# shot) and die; the driver kills it 30 ticks after it reached her. One line per run:
# "challenge NAME SET: waves=W/W spawned=S reached=R killed=K respawned=X ticks=T hash=H".
# Pass: exit 0, the line without FAILED, no exception or ERROR line, and no file under the run's save root (a challenge
# writes no slot, autosave or suspend save). Always headless, at a fixed 60 ticks per frame.
# CHALLENGES_FPS=1 (only when nobody is at the machine: it opens a window) also measures each challenge's frame rate with
# --frame-stats=10 after --settle=300 frames: at least 60 fps. A run that Godot aborts (exit 134) after printing its line
# is retried once. Works with macOS's bash 3.2.
set -euo pipefail
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
: "${ONI_DATA_AE:?set ONI_DATA_AE}"
: "${ONI_DATA_VANILLA:?set ONI_DATA_VANILLA}"
root="$(cd "$(dirname "$0")/.." && pwd)"
waves="${CHALLENGES_WAVES:-3}"
status=0

# attempt FOLDER NAME: one headless check run with a fresh save root and settings file; sets out, code, line and written.
attempt() {
  local tmp
  tmp="$(mktemp -d "${TMPDIR:-/tmp}/oni-challenge.XXXXXX")"
  code=0
  out="$(ONI_DATA="$1" "$GODOT" --headless --fixed-fps 60 --log-file "$tmp/godot.log" --path "$root/game" -- --challenge="$2" \
    --challenge-check="$waves" --settings="$tmp/settings.cfg" --save-root="$tmp/saves" 2>&1)" || code=$?
  written="$(find "$tmp/saves" -type f 2>/dev/null | wc -l | tr -d ' ')"
  rm -rf "$tmp"
  line="$(echo "$out" | grep -E '^challenge [a-z]+ (ae|vanilla): ' | tail -1 || true)"
}

for set in AE VANILLA; do
  var="ONI_DATA_$set"
  folder="${!var}"
  for name in arena range; do
    note=""
    attempt "$folder" "$name"
    if [ "$code" -eq 134 ] && [ -n "$line" ]; then
      echo "[$set] Godot aborted (exit 134) after the challenge line, retrying once"
      note=" (after a retry)"
      attempt "$folder" "$name"
    fi
    errors="$(echo "$out" | grep -E '^(ERROR|SCRIPT ERROR|USER ERROR)|Exception' | grep -vF 'Condition "ret != noErr" is true. Returning: ""' | head -5 || true)"
    if [ "$code" -eq 0 ] && [ -n "$line" ] && ! echo "$line" | grep -q ' FAILED ' && [ -z "$errors" ] && [ "$written" = "0" ]; then
      echo "[$set] $line$note"
    else
      echo "[$set] challenge $name FAILED (exit $code, $written files written)$note $line"
      [ -n "$errors" ] && echo "$errors"
      [ -z "$line" ] && echo "$out" | tail -20
      status=1
    fi
    if [ "${CHALLENGES_FPS:-0}" = "1" ]; then
      tmp="$(mktemp -d "${TMPDIR:-/tmp}/oni-challenge-fps.XXXXXX")"
      fps_out="$(ONI_DATA="$folder" "$GODOT" --log-file "$tmp/godot.log" --path "$root/game" -- --challenge="$name" --frame-stats=10 --settle=300 \
        --settings="$tmp/settings.cfg" --save-root="$tmp/saves" 2>&1 || true)"
      rm -rf "$tmp"
      fps="$(echo "$fps_out" | grep -E '^frame-stats ' | tail -1 | sed -nE 's/.* fps=([0-9.]+) .*/\1/p')"
      if [ -n "$fps" ] && awk -v f="$fps" 'BEGIN { exit !(f >= 60) }'; then
        echo "[$set] challenge $name fps=$fps"
      else
        echo "[$set] challenge $name FAILED: fps=${fps:-none} (at least 60 after --settle=300)"
        status=1
      fi
    fi
  done
done
exit $status
```

Run `chmod +x scripts/challenges-check.sh`.

- [ ] **Step 2: Run it and verify**

Run: `bash -n scripts/challenges-check.sh && bash scripts/challenges-check.sh`
Expected: four lines, `[AE] challenge arena ae: waves=3/3 …`, `[AE] challenge range ae: …`, `[VANILLA] …` ×2, none `FAILED`, exit 0. Copy the lines into the commit body (the Task 8 balance record).

If a range run fails with an enemy that "never reached her": print that wave's enemies' AI state, as in Task 8 Step 4. The likely cause is a gunman holding its CMBT range behind cover without a line of fire. The fix belongs in `range.level` (`combat=`, or move the spawn point). Changing the check's rules is not a fix.

Do **not** run `CHALLENGES_FPS=1`. Report FPS as unverified, with this command for the user to run when away from the machine:
`CHALLENGES_FPS=1 bash scripts/challenges-check.sh`

- [ ] **Step 3: Add it to all-checks and document it**

`scripts/all-checks.sh`: in the loop `for c in walk duel range script playthrough ai menu levels fights saves walk-levels; do` append `challenges` after `walk-levels`. Update the header comment: "…then every check script (challenges last)…".

Append to `docs/formats/challenge-levels.md`:

````markdown
## The wave director

`ChallengeDirector` (a level system of the world that `LevelData.Challenge` makes) stands where a story level's BSL would.
It starts wave 1 after 2 s. Each enemy is a run-time placement created as `ai2_spawn` creates a placed one, with these
properties:
- team Syndicate, omniscient, hunting her on every contact;
- its class's CMBT and MELE ids unless `combat=`/`melee=` say otherwise;
- its weapon full with 3 spare clips and cells;
- the wave's hypo as death candy.

It is forced onto her as `ai2_attack` does.

A spawn point she can see (a clear line within 30 m) gives way to the nearest free point she cannot see. A point with
someone within 0.8 m waits a tick.

A wave ends when all its enemies are dead. The restock spots then get their power-ups (all waves but the last), the
wave's pause runs in ticks (so the pause menu freezes it), and the next wave begins.

A living enemy that has not been within 4 m of her nor hurt her for 30 s, or has fallen out of the room, is deleted and
created again from the same placement with its health. It comes back at the free point nearest her that she cannot see
(else the nearest free one), never within 4 m of where it got stuck.

The level ends in three ways:
- her death loses after 1.5 s;
- leaving the room (2 m beyond its box, or 5 m under its floor) loses at once;
- the last wave cleared wins after 3 s.

The director is in `LevelWorld.StateHash`. It is never saved: a challenge has no saves, and the save format's field guard
lists it as never in a story world.

## The check

`scripts/challenges-check.sh` loads both levels on both data sets headless (`--challenge=NAME
--challenge-check=WAVES`). `ChallengeCheck` keeps her invincible, kills each enemy 30 ticks after it reached her, and
prints `challenge NAME SET: waves=W/W spawned=S reached=R killed=K respawned=X ticks=T hash=H`. It fails if a wave takes
more than two minutes, naming the enemies that never reached her, and if the run wrote any file under its save root.
`CHALLENGES_FPS=1` adds a windowed frame-rate run (`--frame-stats=10 --settle=300`, at least 60 fps).
````

`README.md`: in the game's menu list, after the **Training room** item, add:

```markdown
- **Challenges**: bonus rooms outside the story, built from our own files (`game/challenges/`): the Arena (ten waves,
  one worker up to Muro) and the Shooting Range (eight armed waves at range). No slot, no saves; the difficulty is
  Settings → Gameplay's. Pause offers Restart and Quit; the end shows waves cleared, time and enemies defeated.
```

- [ ] **Step 4: Verify the story checks are unchanged**

Run the whole round once (about 3 hours):

```bash
bash scripts/all-checks.sh "$SCRATCH/all" ; echo "all-checks exit=$?"
grep 'levels check:' "$SCRATCH/all/levels.log" | tail -1; grep 'walk levels check:' "$SCRATCH/all/walk-levels.log" | tail -1
```

Expected:
- `build exit=0`, `tests exit=0`;
- every check `exit=0`, `challenges` included;
- `levels check: 54/56 runs reached their end and the next level`;
- `walk levels check: 28/30 runs reached their end …`, with the same gaps and starts lines as on `main`.

If any story number moved, the challenge change leaked into a story path. Find which file by bisecting this branch's commits. Do not edit an expected file.

- [ ] **Step 5: Commit**

```bash
git add scripts/challenges-check.sh scripts/all-checks.sh docs/formats/challenge-levels.md README.md
git commit -m "Challenges check: both levels on both data sets headless with an invincible player, no file written, FPS when asked; in all-checks" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

## Self-review against the spec

| Spec section | Covered by |
|---|---|
| Goal: Arena, Shooting Range, from the main menu, no slot / autosaves / saves | Tasks 8 (levels), 10 (menu), 9 + 10 (no slot: `PlayModeKind.Challenge`, `WarmCapture` skipped, menu run, save-root check in Task 11) |
| Constraints: no Bungie data; AE and vanilla | Task 1 (our own text format), Task 4 (classes from any file), Task 8 (real-data: every name in both sets), Task 11 (check on both sets) |
| Constraints: story behaviour unchanged | Task 5 (`StateFormatTests` unchanged, `LevelWorld` adds nothing without `Challenge`, `A_story_level_has_no_director`), Task 11 Step 4 (all-checks 54/56, 28/30) |
| Constraints: deterministic per tick | Task 7 (`Two_runs_agree_tick_by_tick…`, restart fingerprints); no `Random` and no wall clock in the director or the builders |
| Constraints: FPS ≥ 60 after --settle=300 | Task 11 (`CHALLENGES_FPS=1`, windowed: unverified by workers, Spec issue 2) |
| §1 level as a list of shapes; `floor`…`platform`, texture, UV scale | Task 1 (parser), Task 2 (builder) |
| §1 `light`, `spawn`, `player_start`, `item`, `sky`/fog | Task 1; Task 2 (lights baked); Task 6 (fog colour); Task 9 (sky colour); Task 5 (items lie) |
| §1 visible geometry with the data's textures; missing → neutral + log | Task 2 (`Neutral`, log line), Task 9 (`LevelBuilder.Build` unchanged), Task 8 (all textures present in both sets) |
| §1 collision, the same character/particle collision | Task 2 (`LevelCollisionBuilder.Build/BuildShots/BuildSight` → `GodotCollisionWorld` in Task 9) |
| §1 navigation, one room with a grid, blocked cells, low cover blocked; story search unchanged | Task 3 |
| §1 simple lighting | Task 2 (`Light`: ambient, point, sun → vertex colours of the unshaded level materials) |
| §1 out of the play area = defeat | Task 6 (`Leaving_the_play_area_loses_at_once`) |
| §2 waves from the same file; `spawn … class= at= weapon= hypo=`; `pause` | Task 1 (syntax), Task 6 (order, pause) |
| §2 "Wave N of M" message | Task 6 (`Banner`), Task 9 (`ChallengeHud`), Task 10 / Task 9 (strings) |
| §2 out of the player's sight where possible | Task 7 (`A_point_she_can_see_gives_way…`, Spec issue 9) |
| §2 hostile and hunting her, story AI, no scripts | Task 6 (`Placement`, `Force`), Task 7 (`Each_enemy_is_hostile…`, real-data reach test) |
| §2 one hypo per wave, first if none marked; weapons drop on death | Task 1 (carrier rule), Task 6 (`The_marked_enemy_drops…`, weapon via `Armory.Equip`, R-Drop unchanged) |
| §2 wave ends when all dead; pause (5 s default); next wave | Task 6 |
| §2 stuck enemy re-spawned after 30 s | Task 7 (Spec issue 8) |
| §2 health does not regenerate | Task 6 (nothing heals; only hypo items do, as in the story) |
| §2 Range restock after each wave | Task 6 (`After_a_wave_but_not_the_last…`), Task 8 (`restock` lines in `range.level`) |
| §2 director state in the simulation, fingerprinted | Task 6 (`Hash`), Task 7 (fingerprint test), Task 5 (`StateManifest` Static) |
| §2 classes picked from the data; missing → nearest of the same kind with a log line | Task 4 (`Substitute`, `Resolve`), Task 8 (names table, both sets) |
| §3 Arena: 40 × 40 m, pillars, crates, unarmed start, the ten waves | Task 8 (`arena.level`, `The_arena_is_40_m_square…`) |
| §3 Arena: weapons rare, a hypo per wave | Task 8 (1–3 armed enemies in all; one carrier per wave test) |
| §3 Range: 20 × 80 m, low/high cover rows, 4–6 weapons and ammo at her end, enemies 30–60 m | Task 8 (`range.level`, its test) |
| §3 Range: 8 waves rising to elite/Black Ops with heavy weapons; snipers and 2 heavy gunners last; hypo; restock | Task 8 |
| §4 main menu "Challenges"/«Испытания» → "Arena"/«Арена», "Shooting Range"/«Тир» | Task 10 (strings, `ChallengeCatalogTests` checks the Russian words) |
| §4 no slot, no autosaves, no Continue, no suspend; slot system untouched | Task 9 (`PlaySession`), Task 10 (menu run: slots empty, `saves 1 0`, Continue disabled), Task 11 (save root empty) |
| §4 difficulty from Settings | Task 10 (`Settings.ChallengeDifficulty`; Spec issue 1) |
| §4 pause with Restart and Quit to menu, no save options | Task 10 (`PauseMenu.ChallengeIds`, menu run) |
| §4 victory and defeat results: waves, time, kills; Again, Menu | Task 6 (`Summary`), Task 10 (`ChallengeResultsScreen`, `Time`) |
| §5 unit tests: parser, room builder geometry/collision/grid, director rules, fingerprint | Tasks 1, 2, 3, 6, 7 |
| §5 real-data: every class in AE and vanilla | Task 8 (`Every_class_texture_and_weapon…`), Task 4 |
| §5 `scripts/challenges-check.sh` in all-checks: both levels, both sets, invulnerable driven player, spawn/reach/die, FPS with --settle=300 | Task 9 (driver), Task 11 (script, all-checks, FPS opt-in) |
| Out of scope: endless mode, high scores, own models/sounds, editor, more levels | Not planned |

Gaps found while reviewing, and fixed in place:
- the strings the HUD needs were moved into Task 9, so `Every_key_used_in_game_code_exists` never fails between tasks;
- Task 9 has a stop-gap `ChallengeDifficultyOrNormal`, which Task 10 removes;
- "pause during a wave pause" is pinned by the tick-exact pause test in Task 6;
- the save root is checked both by the menu run and by the check script.
