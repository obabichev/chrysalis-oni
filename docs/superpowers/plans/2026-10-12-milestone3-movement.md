# Milestone 3: Movement Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The player picks a level and controls Konoko from its player start with a modern third-person camera: she stands, walks, runs, turns, stops, jumps, falls, lands, crouches, rolls and slides with Oni's own animations and root motion, never passes through walls or floors, and every level of both data sets passes automated walk checks at 60+ FPS.

**Architecture:** A new pure C# library `src/OniNextgen.Simulation` (net8.0, references only `OniNextgen.Formats`, no Godot) holds the movement rules: `MovementSet` (Oni's state/type/varient lookup with shortcuts), `CharacterController` (one 60 Hz `Step` per tick: input → animation choice → turning → root motion or air physics → collision), `ICollisionWorld` with a box-based fake for the tests, `CharacterPoser` (transition blending and render interpolation), `PlayerLoader`, `InputScript` and `WalkCheck`. `OniNextgen.Formats` gains the level collision mesh (spec §8.1) and the ONCC air block. The Godot viewer gains a static collision body per level, `GodotCollisionWorld` (capsule sweeps and floor rays on Godot physics), a spring-arm orbit camera, the input map, and Play (button, `--play --input=…` automation, F8 free camera, overlay line), all converting Oni units with `OniSpace` at the boundary.

**Tech Stack:** C# 12 / .NET 8 (net8.0, any SDK ≥ 8), xUnit 2.9, Godot 4.7.2 .NET (`godot-mono`, its default 3D physics), bash 3.2+ (macOS's `/bin/bash`), macOS dev machine (Apple M1 Max, 120 Hz display).

**Spec:** `docs/superpowers/specs/2026-10-12-milestone3-movement-design.md`. Read §8 "Amendments after the format survey" first: it overrides earlier sections. The rules named R-… are in `docs/formats/movement.md` (lookup, input, blending, air, crouch, turning; §9 test oracles) and the collision facts in `docs/formats/collision.md` (§4 the collision mesh, §5 ONCC constants). Milestones 1 and 2 (specs, plans) still apply: layering, error policy, `OniSpace`, `PoseSampler`, `AnimationSet`.

## Global Constraints

- Work happens on branch `m3-movement`, which the controller creates before Task 1 (no task creates or switches branches).
- Every commit message ends with a blank line and `Co-Authored-By: <the model that writes the commit> <noreply@anthropic.com>`. The shell setup below puts that model's name in `COMMIT_MODEL`; commits use `git commit -m "<subject>" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"`.
- Shell setup for every task. **Run every snippet in this plan with `bash`** (on macOS that is bash 3.2; `scripts/walk-check.sh` and the snippets work with it):
  ```bash
  cd ~/dev/oni-nextgen
  export PATH="$HOME/.dotnet:$PATH" DOTNET_ROOT="$HOME/.dotnet"
  export ONI_DATA_AE="$HOME/dev/oni-legal-data/Oni/AE/GameDataFolder"
  export ONI_DATA_VANILLA="$HOME/dev/oni-legal-data/Oni/GameDataFolder"
  export ONI_REFERENCE="$HOME/dev/oni-legal-data/reference"
  export ONISPLIT="$HOME/dev/oni-legal-data/Oni/AE/Tools/OniSplit.exe"
  export COMMIT_MODEL="Claude Sonnet 5"   # your own model name: the model that writes the commit
  SHOTS="$HOME/dev/oni-legal-data/screenshots/m3"; mkdir -p "$SHOTS"
  ```
  Unit-test runs that must not touch real data use `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`.
- The project must keep building after every task: `dotnet build game/OniNextgen.Game.csproj` (0 errors) and `dotnet test` (all pass; real-data tests skip without the env vars).
- `OniNextgen.Simulation` targets net8.0, references `OniNextgen.Formats` only and never Godot. It works in **raw Oni units and 60 Hz ticks** (1 unit = 0.1 m, 1 tick = 1/60 s); only `game/` converts, always through `OniSpace`.
- Oni and engine axes coincide (`OniSpace.MirrorZ` is false), so facing in Oni space is Godot's rotation about +Y: forward = (sin f, 0, cos f).
- **Never commit** Bungie data (`*.dat`, `*.raw`, `*.sep`, `*.bik`, `*.oni`), OniSplit output, screenshots or anything from the leaked Oni source. The leak is not consulted. Screenshots go to `$SHOTS` (`~/dev/oni-legal-data/screenshots/m3/`), outside the repository. Unit tests use synthetic data only (`MoveAnimations`, `BoxCollisionWorld`, `DatFileBuilder`/`TramWriter`).
- Simulation tests live in the existing test project (`tests/OniNextgen.Formats.Tests/Simulation/`), which references the new library; real-data tests use `[RealDataFact(...)]` as before.
- Godot project: `ImplicitUsings` is off in `game/` (write explicit `using`s), `TreatWarningsAsErrors` is off there and on everywhere else. `game/src/ViewerArgs.cs` stays free of Godot types (the test project compiles it).
- Godot is `godot-mono` 4.7.2 .NET (`GODOT="${GODOT:-$(command -v godot-mono)}"`). Windowed screenshots need a display (not `--headless`). **FPS below 60 is a failure**, read after `--settle=300` frames (the display's vsync cap is 120).
- Physics constants (spec §8.2, §8.5): capsule radius 3.5 units, step-up 4 units, step-down 4 units, maximum walkable slope 60° (`|normal.y| ≥ 0.5`), collision mask `0x880F` (§8.1).

## Review Focus

Five input classes the spec implies but does not spell out, most likely first. Each is pinned by a test in the owning task.

1. **The floor disappears in the middle of an atomic animation** (a walk step, roll or landing that carries her over a ledge). Expected: she falls at once with the Fly animation; nothing waits for the atomic range to end, nothing hovers. Task 4, `Losing_the_floor_during_an_atomic_walk_step_falls_at_once`.
2. **A player start a hair below the floor, or with no floor under it at all.** Expected: a placement up to the step height below or above the floor is put on it; with no floor she spawns falling instead of standing in the air. Task 2, `Placing_on_the_floor_snaps_the_feet_down_and_without_a_floor_she_is_airborne` (including the 0.06-unit "sunk" case); the Godot side waits up to 10 ticks for the level's static body before deciding (Task 9).
3. **Conflicting or diagonal keys** (W+S, A+D, W+D). Expected: opposite keys cancel to "no move" (she stops, she does not jitter), a diagonal is no faster than a straight run. Task 2, `Intent_from_the_camera_makes_forward_point_into_the_screen`; Task 9, `Opposite_directions_cancel_and_diagonals_are_not_faster`.
4. **Pressing jump while crouched, and crouch while airborne.** Expected: no crouch jump exists in Konoko's data, so the press is ignored and she stays crouched; crouch in the air does nothing (the flip is out of scope) and, still held at landing, crouches her. Task 5, `Jump_is_ignored_while_crouched_and_crouch_does_nothing_in_the_air`.
5. **Falling with nothing below** (a gap in the level geometry, or walking off the map edge). Expected: the fall speed caps at the ONCC terminal −4 units/tick, she flails, positions stay finite, and the walk check reports "ended in the air" instead of hanging. Task 4, `Falling_with_no_floor_reaches_terminal_speed_flails_and_stays_finite`; Task 11 (the walk check's failure list).

## Rulings made while planning (deviations from the spec and its rules, with evidence)

All were built and run in a scratch copy of the repository while writing this plan: every task's tests pass at its own commit, and the walk checks pass in all 28 levels (numbers below).

- **R-Passive (new rule).** By the letter of R-Interrupt a run stop (to state Standing) is replaced one tick later by the idle, because "nothing pressed" asks for Stand from Standing and the stop is not atomic. So requests that only mean "nothing to do" (Stand while standing, the crouch idle, Fly in the air, Stand after a slide) are **passive**: they choose what follows an animation that has ended and never interrupt. Active requests (stops, crouch release, runs, jumps) interrupt as R-Interrupt says. Pinned in Task 2 (`Releasing_while_running_stops_at_once_through_the_stop_shortcut`).
- **R-Anything (new rule).** `jump_idle`'s `Anything` shortcut would compete with `jump_fw_idle` for (FlyingForward, Fly) at equal weights, so half of all running jumps would land with the standing-jump family. A key naming the state itself wins; `Anything` answers only when nothing else does (Task 1).
- **R-Turn refined.** R-Turn freezes facing "during atomic moves", yet also says to finish a turn during the (atomic) first run step. Steering is therefore decided by animation **type**: locomotion and idle types steer (Stand, turns, RunStart, Run, stops, Walk*, Crouch, CrouchRun, CrouchWalk, crouch turns); jumps, landings, Fly, the flail, rolls and slides do not, and neither do a slide's follow-ups (from state RunSlide). Facing changes only on the ground (Task 3).
- **R-Ledge and R-Land (forced requests).** Losing the floor forces Fly and touching it forces the landing, through any atomic range (Task 4). LandHard falls back to Land when the state is Flying* (Konoko's data has no LandHard from Flying, §3.4).
- **Walk → run oracle.** movement.md §9 says `walk_lt` is replaced by `run_lt`. Under R-ToState (which the doc prefers and this plan implements) `walk_lt` ends in WalkingRightDown, so it is replaced by `run_rt` through `run_rt`'s replace-atomic shortcut; the doc notes that the walk→run data fits either reading. Tests pin the R-ToState result (Task 3, Task 7).
- **R-Capsule made concrete.** The capsule floats: its bottom is at the step-up height (4 units) above the feet and its top is `max(4 + 2 × radius, 1.85 × pelvis height)`, so ledges up to 4 units pass under it and the floor probe steps onto them, and walkable slopes (≤ 60°) never touch it. The top grows back (standing up) only where it fits, so a crouch-run under a low slab cannot push her into the ceiling (Task 5).
- **Floor test.** Five downward rays over Oni's 3×3-unit foot square (collision.md §3) find the highest floor with `|normal.y| ≥ 0.5`. Landing tests the whole segment the feet travelled in the tick, so no fall speed can tunnel (the terminal speed equals the step-up height, 4 units).
- **Intent in world axes.** Spec §3.1 says the intent is "in the camera's frame". `MovementIntent.Direction` carries the world direction; the camera conversion is the pure, tested `MovementIntent.FromCamera` (W = into the screen), used by both the input map and scripts.
- **Input map registered in code.** The actions (`move_forward` …, `sprint`, `walk`, `jump`, `crouch`, `camera_zoom_in/out`) are added to Godot's `InputMap` at startup (physical keys) instead of hand-writing serialized events into `project.godot`. Mouse look stays raw mouse motion (an action cannot carry a delta); a gamepad can later bind to the same action names.
- **One test project.** The simulation tests sit in `tests/OniNextgen.Formats.Tests/Simulation/`; a separate project would duplicate the synthetic-data and real-data support.
- **Batch watchdog in real time.** Headless walk checks run with `--fixed-fps 60` (28 levels in about 30 s instead of 5 min). With a fixed frame rate, game time runs much faster than real time while a level loads, and milestone 2's 180 s game-time timer fired during level 8's load. The watchdog becomes a real-time stopwatch (Task 11).
- **Walk-check pass criteria (spec §5) made measurable.** "Never inside level geometry": a capsule 0.1 unit smaller than hers never overlaps level triangles. "Never below the floor": every tick on the ground has a floor within 0.05 units of the feet, and the run ends on a floor. FPS (windowed runs only) at least 60 after 300 settle frames. Stairs and slopes (Done-when 3) get their own run per data set: from the foot of AE/vanilla level 1's warehouse stairs (32° ramp, 25 units rise) she must climb at least 24 units (`--spawn`, Task 9/11).
- **Hiding Konoko when the camera is inside her.** With a wall right behind her, the spring arm collapses to her chest; she is hidden while the arm is shorter than 0.6 m (Task 9). Found with the "camera against a wall" screenshot.
- **Level 1 finding (no change).** Quad 927 of level 1 (`Invisible | Vertical`, texture `NONE`, 146 × 69 units at z = −194) blocks the warehouse hall about 7 m ahead of the player start; she slides along it. Spec §8.1 keeps invisible quads in (collision.md lists 9 such quads in level 1), so it stays; the user compares it with the original at the sign-off (Task 12).
- **Task boundaries.** Spec §7 items 2–9 become Tasks 1–12: the lookup (1), controller core with run/stop (2), the rest of ground movement (3), air (4), crouch and slide (5), blending/interpolation (6, pure C#), real data (7), level collision (8), automated Play (9), interactive Play (10), walk checks (11), visual verification and docs (12). The camera (§7 item 7) is part of Task 9 (spring arm, orbit) and Task 10 (mouse, zoom), because it cannot be checked without Play.

Measured in the scratch build: 326 tests pass (real-data tests included); `scripts/viewer-smoke.sh` 30 lines, exit 0; `scripts/walk-check.sh` 30 lines (28 walks + 2 stair climbs), exit 0, windowed FPS 118–120 everywhere; headless (`WALK_HEADLESS=1`) in 30 s.

## Spec coverage

| Requirement | Tasks |
|---|---|
| Done-when 1: spawn at the player start, on the floor, facing the placement | 7 (`PlayerLoader`, facing), 8 (every player start stands on a colliding floor), 9 (spawn), 11 (walk checks), 12 (screenshots) |
| Done-when 2: every move by keyboard and mouse with Oni's animation | 1–5 (rules), 7 (real collections, §9 oracles), 10 (input map), 12 (screenshots; feel sign-off stays with the user) |
| Done-when 3: walls, floors, stairs, slopes, ledges | 2 (walls, step-up), 4 (ledges), 8 (mesh), 9 (Godot world), 11 (walk checks, stairs climb) |
| Done-when 4: camera never inside a wall, W into the screen | 2 (`FromCamera`), 9 (spring arm, hide when too close), 10 (mouse), 12 (wall screenshot) |
| Done-when 5: walk checks in every level, 60+ FPS | 11, 12 |
| Done-when 6: rules unit-tested without Godot | 1–7 |
| §8.1 mask 0x880F, back faces collide | 8 |
| §8.2 stairs via ramps, step-up 4, 60° | 2, 9, 11 |
| §8.3 doors open, door-opening quads checked by walks | 8, 11 |
| §8.5 capsule radius, R-Capsule | 2, 5 |
| §8.6 lookup by to state, shortcuts, R-Blend | 1, 2, 6 |
| §8.7 R-Turn | 3 |
| §8.8 ONCC air physics, R-Momentum, R-Takeoff | 4, 7 |
| §8.9 landing, R-Hard | 4 |
| §8.10 sprint (Shift, double tap), Alt walk, Ctrl/C crouch, R-Varient | 1, 3, 5, 10 |
| §8.11 holes, R-Buffer, seeded weighted choice | 1, 4, 5, 7 |
| §8.12 grounding stays faithful | no change (heights from the animation, floor from collision; Task 2) |
| §4 parked minors: failed level build cleanup, key capture with popups | 10 |

## File Structure

```
src/OniNextgen.Simulation/                 (new library: no Godot)
  OniNextgen.Simulation.csproj             net8.0, references OniNextgen.Formats
  MoveAnimation.cs                         what the rules need of one animation (key, timing, atomic range, shortcuts, root motion)
  MovementSet.cs                           the (state, type, varient) lookup: shortcuts, Anything, R-Varient, weights, R-Hole-Type, Load
  MovementIntent.cs                        one tick of input; FromCamera (W = into the screen)
  CollisionWorld.cs                        ICollisionWorld, CharacterShape, CollisionMove
  BoxCollisionWorld.cs                     axis-aligned box world for the tests
  ControllerSettings.cs                    constants (radius, steps, turn rates, buffers, body scale, seed, air)
  AirPhysics.cs                            ONCC air constants (Konoko defaults, From(OnccAir))
  CharacterController.cs                   the 60 Hz Step: input, R-Input, R-Interrupt, R-Turn, root motion, air, landing, R-Capsule
  CharacterPoser.cs                        R-Blend pose capture, render interpolation
  PlayerLoader.cs                          PlayerSetup (placement, class, moves, air) from a level's player start
  InputScript.cs                           scripted input ("wait:1s,forward:3s,jump")
  WalkCheck.cs                             walk-check bookkeeping and verdict
src/OniNextgen.Formats/
  Templates/Oncc.cs                        + OnccAir, Oncc.ReadAir (0x08–0x27)
  Domain/LevelCollision.cs                 LevelCollision, LevelCollisionBuilder (mask 0x880F)
  Domain/Level.cs, Domain/LevelLoader.cs   + Level.Collision, built with the render geometry
tests/OniNextgen.Formats.Tests/
  OniNextgen.Formats.Tests.csproj          + reference to OniNextgen.Simulation
  Support/MoveAnimations.cs                handmade animations; a Konoko-like movement set
  Support/ControllerDriver.cs              runs a controller tick by tick and records the animations
  Simulation/MovementSetTests.cs, ControllerCoreTests.cs, GroundMovementTests.cs, AirMovementTests.cs,
             CrouchAndSlideTests.cs, CharacterPoserTests.cs, PlayerLoaderTests.cs, InputScriptTests.cs
  Domain/LevelCollisionTests.cs
  RealDataTests/MovementRealDataTests.cs, LevelCollisionRealDataTests.cs
  Viewer/ViewerArgsTests.cs                + --collision, --play, --input, --spawn
game/
  OniNextgen.Game.csproj                   + reference to OniNextgen.Simulation
  src/LevelBuilder.cs                      + static collision body, F9 collision view
  src/GodotCollisionWorld.cs               ICollisionWorld on Godot physics (capsule sweeps, floor rays, overlap test)
  src/PlayCamera.cs                        orbit camera with a spring arm, smooth follow
  src/PlayInput.cs                         input map actions, intent from the actions
  src/PlayMode.cs                          Play: controller per physics tick, interpolated rendering, scripts, walk check
  src/Main.cs                              Play from the picker and from --play; F8, Esc, F9; walk-check report; real-time watchdog
  src/LevelPicker.cs                       + Play button
  src/LevelCharacterLayer.cs               + hide the player start while playing; free a half-built layer
  src/DebugOverlay.cs                      + Play line and keys
  src/ViewerArgs.cs                        + --collision, --play, --input, --spawn
  src/CharacterMode.cs                     keys stay with an open popup
scripts/walk-check.sh                      walk checks in every level of both data sets, plus the stairs climb
docs/formats/movement.md, collision.md     rulings and findings of this milestone
docs/viewer-checklist.md                   + milestone 3 section
README.md                                  Play, keys, scripts
```

---

### Task 1: The `OniNextgen.Simulation` library and the movement lookup

Oni chooses the next animation by looking up (state, type, varient) in the class's merged collection, where each
animation's shortcuts add extra keys (movement.md §1, §3.1–3.4, spec §8.6, §8.10–8.11). This task creates the pure C#
library and its lookup: primary keys, shortcut keys (weight 100, their own blend length and replace-atomic flag,
`Anything` as a wildcard that only answers when no key names the state, R-Anything), R-Varient filtering and preference,
a weighted choice that is deterministic with a seeded `Random` (R-Random), R-Hole-Type, the blend-length rule (R-Blend)
and loading a class's movement animations from its merged `AnimationSet`.

**Files:**
- Create: `src/OniNextgen.Simulation/OniNextgen.Simulation.csproj`, `src/OniNextgen.Simulation/MoveAnimation.cs`, `src/OniNextgen.Simulation/MovementSet.cs`
- Create: `tests/OniNextgen.Formats.Tests/Support/MoveAnimations.cs`
- Test: `tests/OniNextgen.Formats.Tests/Simulation/MovementSetTests.cs`
- Modify: `OniNextgen.sln` (through `dotnet sln add`), `tests/OniNextgen.Formats.Tests/OniNextgen.Formats.Tests.csproj`, `game/OniNextgen.Game.csproj` (one project reference each)

**Interfaces:**
- Consumes (milestone 2): `Animation` (`Name`, `Header`, `FrameCount`, `Velocities`, `Heights`, `Gameplay.Shortcuts`), `TramHeader` (`Type`, `FromState`, `ToState`, `Varient`, `AtomicStart`, `AtomicEnd`, `EndInterpolation`, `Flags`), `TramShortcut(AnimationState FromState, ushort Length, bool ReplaceAtomic)`, `AnimationSet.Entries` / `AnimationSetEntry` (`Name`, `Instance`, `Weight`, `Type`, `Varient`, `IsOverlay`), `AnimationLoader.Load(InstanceRef)`, the enums `AnimationType`, `AnimationState`, `AnimationVarient`, `AnimationFlags`; test support `DatFileBuilder`, `RawBlob`, `TramWriter`, `AnimationPayloads`, `PayloadWriter`.
- Produces:
  - `sealed class MoveAnimation` with init properties `string Name`, `AnimationType Type`, `AnimationState FromState`, `AnimationState ToState`, `AnimationVarient Varient`, `int Weight` (100), `int FrameCount`, `int AtomicStart` (1), `int AtomicEnd` (0), `int EndInterpolation`, `IReadOnlyList<TramShortcut> Shortcuts`, `Vector2[] Velocities`, `float[] Heights`, `AnimationFlags Flags`, `Animation? Source`; `string ShortName`; `bool IsAtomicAt(int frame)`; `static MoveAnimation FromAnimation(Animation animation, int weight)`.
  - `sealed record MoveChoice(MoveAnimation Animation, int? ShortcutLength, bool ReplaceAtomic)`.
  - `sealed class MovementSet(IEnumerable<MoveAnimation> animations)`: `const int DefaultBlend = 8`; `static IReadOnlySet<AnimationType> MovementTypes`; `const AnimationVarient Borrowable`; `IReadOnlyList<MoveAnimation> Animations`; `IReadOnlyList<MoveChoice> Candidates(AnimationState state, AnimationType type, AnimationVarient active)`; `MoveChoice? Choose(AnimationState state, AnimationType type, AnimationVarient active, Random random)`; `MoveChoice? ChooseIgnoringState(AnimationType type, AnimationVarient active, Random random)`; `static int BlendLength(MoveChoice choice, MoveAnimation? outgoing)`; `static MovementSet Load(AnimationSet set)` (the set's files must be open).
  - Test support: `MoveAnimations.Move(string name, AnimationType type, AnimationState from, AnimationState to, int frames, float speed = 0, float height = 9.32f, bool atomic = false, AnimationVarient varient = None, int weight = 100, int endInterpolation = 0, params TramShortcut[] shortcuts)`, `MoveAnimations.Sc(AnimationState from, int length, bool replaceAtomic = false)`, `MoveAnimations.KonokoAnimations()`, `MoveAnimations.Konoko()`.

- [ ] **Step 1: Create the project and reference it**

`src/OniNextgen.Simulation/OniNextgen.Simulation.csproj`:
```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <RootNamespace>OniNextgen.Simulation</RootNamespace>
  </PropertyGroup>
  <ItemGroup>
    <InternalsVisibleTo Include="OniNextgen.Formats.Tests" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include="..\OniNextgen.Formats\OniNextgen.Formats.csproj" />
  </ItemGroup>
</Project>
```
Then add it to the solution and reference it from the tests and the game:
```bash
dotnet sln add --solution-folder src src/OniNextgen.Simulation/OniNextgen.Simulation.csproj
```
In `tests/OniNextgen.Formats.Tests/OniNextgen.Formats.Tests.csproj`, after the line
`<ProjectReference Include="..\..\src\OniNextgen.Tools\OniNextgen.Tools.csproj" />` add:
```xml
    <ProjectReference Include="..\..\src\OniNextgen.Simulation\OniNextgen.Simulation.csproj" />
```
In `game/OniNextgen.Game.csproj`, after the line `<ProjectReference Include="..\src\OniNextgen.Formats\OniNextgen.Formats.csproj" />` add:
```xml
    <ProjectReference Include="..\src\OniNextgen.Simulation\OniNextgen.Simulation.csproj" />
```

- [ ] **Step 2: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Support/MoveAnimations.cs` (a handmade Konoko-like movement set used by Tasks 1–7; the
frame counts, atomic ranges, shortcuts and end interpolations are her real ones from movement.md §2, the speeds are
distance / frames):
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// Handmade movement animations for the controller tests. <see cref="Konoko"/> mirrors Konoko's movement set
/// (docs/formats/movement.md §2): same types, states, frame counts, atomic ranges, shortcuts and end interpolations, with
/// constant forward speeds (distance / frames) and constant heights instead of the real curves.
/// </summary>
public static class MoveAnimations
{
    public static MoveAnimation Move(string name, T type, S from, S to, int frames, float speed = 0, float height = 9.32f,
        bool atomic = false, AnimationVarient varient = AnimationVarient.None, int weight = 100, int endInterpolation = 0,
        params TramShortcut[] shortcuts) => new()
    {
        Name = "TRAM" + name,
        Type = type,
        FromState = from,
        ToState = to,
        Varient = varient,
        Weight = weight,
        FrameCount = frames,
        AtomicStart = atomic ? 0 : 1,
        AtomicEnd = atomic ? 0xFFFF : 0,
        EndInterpolation = endInterpolation,
        Shortcuts = shortcuts,
        Velocities = Enumerable.Repeat(new Vector2(0, speed), frames).ToArray(),
        Heights = Enumerable.Repeat(height, frames).ToArray(),
    };

    public static TramShortcut Sc(S from, int length, bool replaceAtomic = false) => new(from, (ushort)length, replaceAtomic);

    private const AnimationVarient Sprint = AnimationVarient.Sprint;
    private const AnimationVarient Combat = AnimationVarient.Combat;

    /// <summary>Konoko's movement animations, simplified (see the class summary). Names are her TRAM names.</summary>
    public static List<MoveAnimation> KonokoAnimations() => new()
    {
        Move("KONOKOidle1", T.Stand, S.Standing, S.Standing, 70),
        Move("KONOKOidle2", T.Stand, S.Standing, S.Standing, 60),
        Move("KONCOMidle1", T.Stand, S.Standing, S.Standing, 60, varient: Combat),
        Move("KONPANidle1", T.Stand, S.Standing, S.Standing, 60, varient: AnimationVarient.Panic),
        Move("KONOKOturn_left", T.StandingTurnLeft, S.Standing, S.Standing, 30),
        Move("KONOKOturn_right", T.StandingTurnRight, S.Standing, S.Standing, 30),

        Move("KONOKOrun1stepa", T.RunStart, S.Standing, S.RunStart, 13, 2.3f / 13, atomic: true),
        Move("KONOKOrunstart", T.Run, S.RunStart, S.RunningRightDown, 17, 11.2f / 17, shortcuts: new[] { Sc(S.CrouchRunLeft, 8), Sc(S.CrouchRunRight, 8) }),
        Move("KONOKOrun_lt", T.Run, S.RunningLeftDown, S.RunningRightDown, 19, 16.8f / 19, shortcuts: new[] { Sc(S.WalkingLeftDown, 15, true) }),
        Move("KONOKOrun_rt", T.Run, S.RunningRightDown, S.RunningLeftDown, 19, 16.8f / 19, shortcuts: new[] { Sc(S.WalkingRightDown, 15, true) }),
        Move("KONSPRrun_lt", T.Run, S.RunningLeftDown, S.RunningRightDown, 16, 20.9f / 16, varient: Sprint),
        Move("KONSPRrun_rt", T.Run, S.RunningRightDown, S.RunningLeftDown, 16, 20.9f / 16, varient: Sprint),
        Move("KONOKOrunstop", T.RunStop, S.None, S.Standing, 20, 7.0f / 20, shortcuts: new[] { Sc(S.RunningLeftDown, 10), Sc(S.RunningRightDown, 10) }),
        Move("KONOKOrun1stepb", T.OneStepStop, S.RunStart, S.Standing, 17, 5.7f / 17),

        Move("KONOKOwalk_start_lt", T.WalkStart, S.Standing, S.WalkingLeftDown, 25, 4.3f / 25, atomic: true),
        Move("KONOKOwalk_start_rt", T.WalkStart, S.Standing, S.WalkingRightDown, 25, 4.3f / 25, atomic: true),
        Move("KONOKOwalk_lt", T.Walk, S.WalkingLeftDown, S.WalkingRightDown, 30, 6.7f / 30, atomic: true, shortcuts: new[] { Sc(S.RunningLeftDown, 15) }),
        Move("KONOKOwalk_rt", T.Walk, S.WalkingRightDown, S.WalkingLeftDown, 30, 6.8f / 30, atomic: true, shortcuts: new[] { Sc(S.RunningRightDown, 15) }),
        Move("KONOKOwalk_stop_lt", T.WalkStop, S.WalkingLeftDown, S.Standing, 20, 3.0f / 20, atomic: true),
        Move("KONOKOwalk_stop_rt", T.WalkStop, S.WalkingRightDown, S.Standing, 18, 4.2f / 18, atomic: true),

        Move("KONOKOjump_start", T.Jump, S.Standing, S.Flying, 7, 0.12f, atomic: true),
        Move("KONOKOjump_fw_start", T.Jump, S.None, S.FlyingForward, 7, 0.12f, atomic: true,
            shortcuts: new[] { Sc(S.RunningLeftDown, 6), Sc(S.RunningRightDown, 6), Sc(S.RunStart, 6, true) }),
        Move("KONOKOjump_idle", T.Fly, S.Flying, S.Falling, 110, height: 10.14f, shortcuts: new[] { Sc(S.Anything, 6) }),
        Move("KONOKOjump_fw_idle", T.Fly, S.FlyingForward, S.FallingForward, 110, height: 9.62f),
        Move("KONOKOjump_flail", T.FallingFlail, S.None, S.Falling, 70, height: 10.21f,
            shortcuts: new[] { Sc(S.Falling, 6), Sc(S.FallingForward, 6), Sc(S.Flying, 6), Sc(S.FlyingForward, 6) }),
        Move("KONOKOjump_land", T.Land, S.None, S.Standing, 20, atomic: true, shortcuts: new[] { Sc(S.Falling, 6), Sc(S.Flying, 6) }),
        Move("KONOKOjump_fw_land", T.Land, S.None, S.Standing, 20, 5.7f / 20, atomic: true, shortcuts: new[] { Sc(S.FallingForward, 6), Sc(S.FlyingForward, 6) }),
        Move("KONOKOjump_land_fw", T.LandForward, S.None, S.RunningLeftDown, 17, 8.4f / 17, atomic: true, shortcuts: new[] { Sc(S.Falling, 6), Sc(S.Flying, 6) }),
        Move("KONOKOjump_fw_land_fw", T.LandForward, S.None, S.RunningLeftDown, 17, 11.9f / 17, atomic: true,
            shortcuts: new[] { Sc(S.FallingForward, 6), Sc(S.FlyingForward, 6) }),
        Move("KONCOMjump_land_hd", T.LandHard, S.None, S.Standing, 27, atomic: true, endInterpolation: 6,
            shortcuts: new[] { Sc(S.Falling, 8), Sc(S.FallingForward, 6), Sc(S.FallingLeft, 6), Sc(S.FallingRight, 6) }),

        Move("KONOKOidle2croucha", T.Crouch, S.Standing, S.CrouchStart, 6, height: 7.54f),
        Move("KONOKOidle2crouchb", T.Crouch, S.CrouchStart, S.Crouch, 6, height: 5.4f),
        Move("KONOKOcrouch_idle", T.Crouch, S.Crouch, S.Crouch, 49, height: 5.04f, shortcuts: new[] { Sc(S.CrouchRunLeft, 12), Sc(S.CrouchRunRight, 12) }),
        Move("KONOKOcrouch2idleb", T.Stand, S.Crouch, S.CrouchStart, 6, height: 5.4f),
        Move("KONOKOcrouch2idlea", T.Stand, S.CrouchStart, S.Standing, 6, height: 7.54f),
        Move("KONOKOcrouch_walk", T.CrouchWalk, S.CrouchWalk, S.CrouchWalk, 42, 9.8f / 42, height: 5.5f,
            shortcuts: new[] { Sc(S.CrouchRunLeft, 8), Sc(S.CrouchRunRight, 8), Sc(S.Crouch, 8) }),
        Move("KONOKOcrouch_run_lt", T.CrouchRun, S.CrouchRunLeft, S.CrouchRunRight, 26, 9.9f / 26, height: 6f,
            shortcuts: new[] { Sc(S.Crouch, 8), Sc(S.RunningLeftDown, 15), Sc(S.CrouchWalk, 12) }),
        Move("KONOKOcrouch_run_rt", T.CrouchRun, S.CrouchRunRight, S.CrouchRunLeft, 26, 9.9f / 26, height: 6f,
            shortcuts: new[] { Sc(S.RunningRightDown, 15), Sc(S.CrouchWalk, 12) }),
        Move("KONOKOcrouch_turn_lt", T.CrouchTurnLeft, S.Crouch, S.Crouch, 30, height: 5.04f),
        Move("KONOKOcrouch_turn_rt", T.CrouchTurnRight, S.Crouch, S.Crouch, 30, height: 5.04f),

        Move("KONOKOrun_slide", T.CrouchForward, S.None, S.RunSlide, 41, 38.3f / 41, height: 2f, atomic: true, varient: Sprint | Combat,
            shortcuts: new[] { Sc(S.RunningLeftDown, 6), Sc(S.RunningRightDown, 6) }),
        Move("KONOKOrun_slide_getup", T.Stand, S.RunSlide, S.Standing, 30, 6.0f / 30, atomic: true),
        Move("KONOKOrun_slide_crouch", T.Crouch, S.RunSlide, S.Crouch, 24, height: 5.04f, atomic: true),
        Move("KONOKOrun_slide_run", T.Run, S.RunSlide, S.RunningLeftDown, 29, 19.7f / 29, atomic: true, varient: Combat),
        Move("KONCOMcrouch_fw", T.CrouchForward, S.Standing, S.Standing, 46, 30.8f / 46, height: 4f, atomic: true, varient: Combat,
            endInterpolation: 6, shortcuts: new[] { Sc(S.RunningLeftDown, 6), Sc(S.RunningRightDown, 6), Sc(S.RunStart, 6, true) }),
    };

    public static MovementSet Konoko() => new(KonokoAnimations());
}
```

`tests/OniNextgen.Formats.Tests/Simulation/MovementSetTests.cs`:
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

public class MovementSetTests
{
    private static readonly MovementSet Set = MoveAnimations.Konoko();
    private const AnimationVarient Plain = AnimationVarient.None;

    private static string? Pick(AnimationState state, AnimationType type, AnimationVarient active = Plain) =>
        Set.Choose(state, type, active, new Random(1))?.Animation.ShortName;

    [Fact]
    public void A_primary_key_is_the_animations_from_state()
    {
        var choice = Set.Choose(S.Standing, T.RunStart, Plain, new Random(1))!;
        Assert.Equal("KONOKOrun1stepa", choice.Animation.ShortName);
        Assert.Null(choice.ShortcutLength);
        Assert.False(choice.ReplaceAtomic);
        Assert.Equal("KONOKOrunstart", Pick(S.RunStart, T.Run));
        Assert.Equal("KONOKOrun_lt", Pick(S.RunningLeftDown, T.Run));
        Assert.Equal("KONOKOrun_rt", Pick(S.RunningRightDown, T.Run));
    }

    [Fact]
    public void A_shortcut_adds_a_key_with_its_own_length_and_replace_atomic_flag()
    {
        var stop = Set.Choose(S.RunningRightDown, T.RunStop, Plain, new Random(1))!;
        Assert.Equal("KONOKOrunstop", stop.Animation.ShortName);
        Assert.Equal(10, stop.ShortcutLength);
        Assert.False(stop.ReplaceAtomic);

        var walkToRun = Set.Choose(S.WalkingRightDown, T.Run, Plain, new Random(1))!;
        Assert.Equal("KONOKOrun_rt", walkToRun.Animation.ShortName);
        Assert.Equal(15, walkToRun.ShortcutLength);
        Assert.True(walkToRun.ReplaceAtomic);
    }

    [Fact]
    public void A_None_from_state_is_reachable_only_through_shortcuts()
    {
        Assert.Empty(Set.Candidates(S.None, T.RunStop, Plain));
        Assert.Empty(Set.Candidates(S.Standing, T.RunStop, Plain));
        Assert.Equal(new[] { "KONOKOjump_fw_start" },
            Set.Candidates(S.RunStart, T.Jump, Plain).Select(c => c.Animation.ShortName));
    }

    [Fact]
    public void An_Anything_shortcut_matches_every_state()
    {
        foreach (var state in new[] { S.Standing, S.RunningLeftDown, S.WalkingRightDown, S.Crouch, S.CrouchWalk, S.Falling })
        {
            var fly = Set.Choose(state, T.Fly, Plain, new Random(1))!;
            Assert.Equal("KONOKOjump_idle", fly.Animation.ShortName);
            Assert.Equal(6, fly.ShortcutLength);
        }
        // R-Anything: a key naming the state itself wins over the wildcard.
        Assert.Equal(new[] { "KONOKOjump_fw_idle" },
            Set.Candidates(S.FlyingForward, T.Fly, Plain).Select(c => c.Animation.ShortName));
    }

    [Fact]
    public void A_shortcut_from_the_primary_state_adds_no_second_key()
    {
        var set = new MovementSet(new[]
        {
            MoveAnimations.Move("a", T.Run, S.RunStart, S.RunningLeftDown, 5, shortcuts: MoveAnimations.Sc(S.RunStart, 4)),
        });
        var only = Assert.Single(set.Candidates(S.RunStart, T.Run, Plain));
        Assert.Null(only.ShortcutLength);
    }

    [Fact]
    public void R_Varient_prefers_plain_borrows_Combat_and_never_Panic()
    {
        for (int seed = 0; seed < 50; seed++)
            Assert.Contains(Set.Choose(S.Standing, T.Stand, Plain, new Random(seed))!.Animation.ShortName,
                new[] { "KONOKOidle1", "KONOKOidle2" });
        Assert.Equal("KONCOMidle1", Pick(S.Standing, T.Stand, AnimationVarient.Combat));
        Assert.Equal("KONCOMcrouch_fw", Pick(S.RunningLeftDown, T.CrouchForward));
        Assert.Equal("KONOKOrun_slide", Pick(S.RunningLeftDown, T.CrouchForward, AnimationVarient.Sprint));
        Assert.Equal("KONSPRrun_lt", Pick(S.RunningLeftDown, T.Run, AnimationVarient.Sprint));
        Assert.Equal("KONOKOrun1stepa", Pick(S.Standing, T.RunStart, AnimationVarient.Sprint));
        Assert.DoesNotContain(Set.Candidates(S.Standing, T.Stand, AnimationVarient.Combat), c => c.Animation.Varient == AnimationVarient.Panic);
    }

    [Fact]
    public void Weighted_choice_follows_the_weights_and_repeats_with_the_same_seed()
    {
        var set = new MovementSet(new[]
        {
            MoveAnimations.Move("heavy", T.Stand, S.Standing, S.Standing, 10, weight: 300),
            MoveAnimations.Move("light", T.Stand, S.Standing, S.Standing, 10, weight: 100),
        });
        var random = new Random(42);
        var picks = Enumerable.Range(0, 4000).Select(_ => set.Choose(S.Standing, T.Stand, Plain, random)!.Animation.ShortName).ToList();
        Assert.InRange(picks.Count(p => p == "heavy"), 2800, 3200);

        var again = new Random(42);
        Assert.Equal(picks, Enumerable.Range(0, 4000).Select(_ => set.Choose(S.Standing, T.Stand, Plain, again)!.Animation.ShortName));
    }

    [Fact]
    public void A_single_candidate_draws_no_random_number()
    {
        var used = new Random(7);
        var fresh = new Random(7);
        Assert.NotNull(Set.Choose(S.Standing, T.RunStart, Plain, used));
        Assert.Equal(fresh.Next(), used.Next());
    }

    [Fact]
    public void A_hole_has_no_candidate_and_R_Hole_Type_prefers_the_types_own_loop()
    {
        Assert.Null(Set.Choose(S.CrouchWalk, T.Crouch, Plain, new Random(1)));
        Assert.Null(Set.Choose(S.Crouch, T.Jump, Plain, new Random(1)));
        Assert.Equal("KONOKOcrouch_idle", Set.ChooseIgnoringState(T.Crouch, Plain, new Random(1))!.Animation.ShortName);
        Assert.Contains(Set.ChooseIgnoringState(T.Stand, Plain, new Random(1))!.Animation.ShortName, new[] { "KONOKOidle1", "KONOKOidle2" });
        Assert.Null(Set.ChooseIgnoringState(T.Slide, Plain, new Random(1)));
    }

    [Fact]
    public void Blend_length_is_the_shortcuts_else_the_outgoing_end_interpolation_else_8()
    {
        var roll = Set.Animations.Single(a => a.ShortName == "KONCOMcrouch_fw");
        var idle = Set.Animations.Single(a => a.ShortName == "KONOKOidle1");
        var viaShortcut = Set.Choose(S.RunningLeftDown, T.RunStop, Plain, new Random(1))!;
        var primary = Set.Choose(S.Standing, T.Stand, Plain, new Random(1))!;
        Assert.Equal(10, MovementSet.BlendLength(viaShortcut, roll));
        Assert.Equal(6, MovementSet.BlendLength(primary, roll));
        Assert.Equal(8, MovementSet.BlendLength(primary, idle));
        Assert.Equal(8, MovementSet.BlendLength(primary, null));
    }

    [Fact]
    public void Load_decodes_the_movement_entries_of_a_merged_collection()
    {
        var raw = new RawBlob();
        var b = new DatFileBuilder();
        var run = new TramWriter(4) { Type = T.Run, FromState = S.RunningLeftDown, ToState = S.RunningRightDown };
        run.Velocities = Enumerable.Repeat(new System.Numerics.Vector2(0, 0.5f), 4).ToArray();
        run.Part(0x20, new PayloadWriter().UInt16((ushort)S.WalkingLeftDown).UInt16(15).UInt32(1).ToArray()).Byte(0x185, 1);
        run.U16(0x174, 0).U16(0x176, 0xFFFF).U16(0x178, 6);
        int runIndex = b.Add("TRAM", "TRAMrun", run.Build(raw));
        int idle = AnimationPayloads.AddTram(b, raw, "TRAMidle", T.Stand);
        int punch = AnimationPayloads.AddTram(b, raw, "TRAMpunch", T.Punch);
        int overlay = AnimationPayloads.AddTram(b, raw, "TRAMrecoil", T.Stand, flags: AnimationFlags.Overlay);
        int panic = AnimationPayloads.AddTram(b, raw, "TRAMpanic_idle", T.Stand, varient: AnimationVarient.Panic);
        int pistol = AnimationPayloads.AddTram(b, raw, "TRAMpistol_idle", T.Stand, varient: AnimationVarient.RightPistol);
        int sprint = AnimationPayloads.AddTram(b, raw, "TRAMsprint", T.Run, S.RunningLeftDown, S.RunningRightDown, varient: AnimationVarient.Sprint);
        int trac = AnimationPayloads.AddTrac(b, "TRACk", -1, (100, runIndex), (300, idle), (100, punch), (100, overlay),
            (100, panic), (100, pistol), (100, sprint));
        var file = InstanceFile.Parse("level0_Final.dat", b.Build(), raw.ToRawFile("level0_Final.raw"));
        var files = new LevelFiles(file, file);

        var set = MovementSet.Load(AnimationSetLoader.Load(files, new InstanceRef(file, trac)));

        Assert.Equal(new[] { "run", "idle", "sprint" }, set.Animations.Select(a => a.ShortName));
        var loadedRun = set.Animations[0];
        Assert.Equal(4, loadedRun.FrameCount);
        Assert.Equal(0.5f, loadedRun.Velocities[3].Y);
        Assert.Equal(9f, loadedRun.Heights[0]);
        Assert.True(loadedRun.IsAtomicAt(0) && loadedRun.IsAtomicAt(3));
        Assert.Equal(6, loadedRun.EndInterpolation);
        Assert.Equal(new TramShortcut(S.WalkingLeftDown, 15, true), Assert.Single(loadedRun.Shortcuts));
        Assert.NotNull(loadedRun.Source);
        Assert.Equal(300, set.Animations[1].Weight);
    }
}
```

- [ ] **Step 3: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~MovementSetTests"`
Expected: the build FAILS with `error CS0234: The type or namespace name 'Simulation' does not exist in the namespace 'OniNextgen'` (and CS0246 for `MoveAnimation`, `MovementSet`).

- [ ] **Step 4: Write the implementation**

`src/OniNextgen.Simulation/MoveAnimation.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// What the movement rules need of one animation (docs/formats/movement.md §1–2): its lookup key, timing, atomic range,
/// shortcuts and root motion. <see cref="Source"/> is the decoded animation used for posing; unit tests leave it null.
/// </summary>
public sealed class MoveAnimation
{
    /// <summary>The TRAM name, e.g. TRAMKONOKOrun_lt.</summary>
    public required string Name { get; init; }
    public required AnimationType Type { get; init; }
    public required AnimationState FromState { get; init; }
    public required AnimationState ToState { get; init; }
    public AnimationVarient Varient { get; init; }

    /// <summary>The collection weight of the primary key (shortcut keys always weigh 100).</summary>
    public int Weight { get; init; } = 100;
    public required int FrameCount { get; init; }

    /// <summary>Frames in [AtomicStart, AtomicEnd] cannot be interrupted; "none" is stored as 1..0, "all" as 0..65535.</summary>
    public int AtomicStart { get; init; } = 1;
    public int AtomicEnd { get; init; }

    /// <summary>Blend length (frames) into whatever follows through a primary key; 0 = the default.</summary>
    public int EndInterpolation { get; init; }
    public IReadOnlyList<TramShortcut> Shortcuts { get; init; } = Array.Empty<TramShortcut>();

    /// <summary>Horizontal root move from frame f to f + 1 in the character frame (+Z forward, +X left), one per frame.</summary>
    public required Vector2[] Velocities { get; init; }

    /// <summary>Pelvis height above the floor point, one per frame.</summary>
    public required float[] Heights { get; init; }
    public AnimationFlags Flags { get; init; }
    public Animation? Source { get; init; }

    public string ShortName => Name.StartsWith("TRAM", StringComparison.Ordinal) ? Name[4..] : Name;

    public bool IsAtomicAt(int frame) => frame >= AtomicStart && frame <= AtomicEnd;

    public static MoveAnimation FromAnimation(Animation animation, int weight)
    {
        var h = animation.Header;
        return new MoveAnimation
        {
            Name = animation.Name,
            Type = h.Type,
            FromState = h.FromState,
            ToState = h.ToState,
            Varient = h.Varient,
            Weight = weight,
            FrameCount = animation.FrameCount,
            AtomicStart = h.AtomicStart,
            AtomicEnd = h.AtomicEnd,
            EndInterpolation = h.EndInterpolation,
            Shortcuts = animation.Gameplay.Shortcuts,
            Velocities = animation.Velocities,
            Heights = animation.Heights ?? new float[animation.FrameCount],
            Flags = h.Flags,
            Source = animation,
        };
    }

    public override string ToString() => ShortName;
}
```

`src/OniNextgen.Simulation/MovementSet.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// A lookup result. <see cref="ShortcutLength"/> is the shortcut's blend length when the key came from a shortcut, null
/// for the animation's primary from state.
/// </summary>
public sealed record MoveChoice(MoveAnimation Animation, int? ShortcutLength, bool ReplaceAtomic);

/// <summary>
/// A class's movement animations with Oni's (state, type, varient) lookup (docs/formats/movement.md §3): primary keys,
/// shortcut keys (weight 100, "Anything" matches every state), R-Varient filtering and preference, weighted random
/// choice with the caller's seeded RNG, and R-Hole-Type for the settle types.
/// </summary>
public sealed class MovementSet
{
    /// <summary>Blend length of a primary-key transition when the outgoing animation sets none [W: "about 8 frames"].</summary>
    public const int DefaultBlend = 8;

    /// <summary>Types the milestone 3 controller asks for (movement.md §1.2).</summary>
    public static readonly IReadOnlySet<AnimationType> MovementTypes = new HashSet<AnimationType>
    {
        AnimationType.Stand, AnimationType.StandingTurnLeft, AnimationType.StandingTurnRight,
        AnimationType.RunStart, AnimationType.Run, AnimationType.RunStop, AnimationType.OneStepStop,
        AnimationType.WalkStart, AnimationType.Walk, AnimationType.WalkStop,
        AnimationType.Jump, AnimationType.Fly, AnimationType.FallingFlail,
        AnimationType.Land, AnimationType.LandForward, AnimationType.LandHard,
        AnimationType.Crouch, AnimationType.CrouchRun, AnimationType.CrouchWalk,
        AnimationType.CrouchTurnLeft, AnimationType.CrouchTurnRight, AnimationType.CrouchForward,
    };

    /// <summary>Varient bits a candidate may carry beyond the active ones (R-Varient: Combat is always available).</summary>
    public const AnimationVarient Borrowable = AnimationVarient.Combat;

    private readonly List<Key> _keys = new();

    public MovementSet(IEnumerable<MoveAnimation> animations)
    {
        Animations = animations.ToList();
        foreach (var a in Animations)
        {
            if (a.FromState != AnimationState.None) _keys.Add(new Key(a.FromState, a, a.Weight, null, false));
            foreach (var s in a.Shortcuts)
                if (s.FromState != a.FromState) _keys.Add(new Key(s.FromState, a, 100, s.Length, s.ReplaceAtomic));
        }
    }

    public IReadOnlyList<MoveAnimation> Animations { get; }

    /// <summary>
    /// The candidates for (state, type) under the active varient, already narrowed by R-Varient: a candidate's varient must
    /// be a subset of active ∪ Combat; the most bits shared with active win, then the fewest bits outside active.
    /// </summary>
    public IReadOnlyList<MoveChoice> Candidates(AnimationState state, AnimationType type, AnimationVarient active) =>
        Best(Matching(state, type, active), active).Select(k => k.Choice).ToList();

    /// <summary>One candidate for (state, type), picked with probability weight / Σ weights; null when there is none (a hole).</summary>
    public MoveChoice? Choose(AnimationState state, AnimationType type, AnimationVarient active, Random random) =>
        Pick(Best(Matching(state, type, active), active), random)?.Choice;

    /// <summary>
    /// R-Hole-Type: an animation of <paramref name="type"/> ignoring the from state, preferring the type's own loop
    /// (from state = to state). It blends in over <see cref="DefaultBlend"/> frames like a primary key.
    /// </summary>
    public MoveChoice? ChooseIgnoringState(AnimationType type, AnimationVarient active, Random random)
    {
        var all = Animations.Where(a => a.Type == type && Allowed(a.Varient, active))
            .Select(a => new Key(a.FromState, a, a.Weight, null, false)).ToList();
        var loops = all.Where(k => k.Animation.FromState == k.Animation.ToState).ToList();
        return Pick(Best(loops.Count > 0 ? loops : all, active), random)?.Choice;
    }

    /// <summary>Blend length of a transition: the shortcut's own length, else the outgoing animation's end interpolation, else 8.</summary>
    public static int BlendLength(MoveChoice choice, MoveAnimation? outgoing) =>
        choice.ShortcutLength ?? (outgoing is { EndInterpolation: > 0 } o ? o.EndInterpolation : DefaultBlend);

    /// <summary>
    /// The class's movement animations from its merged collection (decodes each TRAM, so the collection's files must
    /// still be open). Overlays and varients with bits other than Sprint and Combat are left out.
    /// </summary>
    public static MovementSet Load(AnimationSet set)
    {
        var loaded = new Dictionary<string, Animation>(StringComparer.Ordinal);
        var moves = new List<MoveAnimation>();
        foreach (var entry in set.Entries)
        {
            if (!MovementTypes.Contains(entry.Type) || entry.IsOverlay) continue;
            if ((entry.Varient & ~(AnimationVarient.Sprint | AnimationVarient.Combat)) != 0) continue;
            if (!loaded.TryGetValue(entry.Name, out var animation))
                loaded[entry.Name] = animation = AnimationLoader.Load(entry.Instance);
            moves.Add(MoveAnimation.FromAnimation(animation, entry.Weight));
        }
        return new MovementSet(moves);
    }

    /// <summary>
    /// Keys for (state, type) whose varient is allowed. An "Anything" shortcut answers only when no key names the state
    /// itself (R-Anything): FlyingForward gets jump_fw_idle, not the generic jump_idle.
    /// </summary>
    private List<Key> Matching(AnimationState state, AnimationType type, AnimationVarient active)
    {
        var exact = _keys.Where(k => k.Animation.Type == type && k.State == state && Allowed(k.Animation.Varient, active)).ToList();
        return exact.Count > 0
            ? exact
            : _keys.Where(k => k.Animation.Type == type && k.State == AnimationState.Anything && Allowed(k.Animation.Varient, active)).ToList();
    }

    private static bool Allowed(AnimationVarient candidate, AnimationVarient active) =>
        (candidate & ~(active | Borrowable)) == 0;

    private static List<Key> Best(List<Key> keys, AnimationVarient active)
    {
        if (keys.Count <= 1) return keys;
        int Shared(Key k) => BitOperations.PopCount((uint)(k.Animation.Varient & active));
        int Extra(Key k) => BitOperations.PopCount((uint)(k.Animation.Varient & ~active));
        int bestShared = keys.Max(Shared);
        var tier = keys.Where(k => Shared(k) == bestShared).ToList();
        int fewestExtra = tier.Min(Extra);
        return tier.Where(k => Extra(k) == fewestExtra).ToList();
    }

    /// <summary>A single candidate always plays (even with weight 0) and draws no random number.</summary>
    private static Key? Pick(List<Key> keys, Random random)
    {
        if (keys.Count == 0) return null;
        if (keys.Count == 1) return keys[0];
        int total = keys.Sum(k => k.Weight);
        if (total <= 0) return keys[0];
        int roll = random.Next(total);
        foreach (var k in keys)
        {
            if (roll < k.Weight) return k;
            roll -= k.Weight;
        }
        return keys[^1];
    }

    private sealed record Key(AnimationState State, MoveAnimation Animation, int Weight, int? ShortcutLength, bool ReplaceAtomic)
    {
        public MoveChoice Choice => new(Animation, ShortcutLength, ReplaceAtomic);
    }
}
```

- [ ] **Step 5: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~MovementSetTests"`
Expected: PASS, 11 tests.
Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test` and `dotnet build game/OniNextgen.Game.csproj`
Expected: all tests pass; `0 Error(s)`.

- [ ] **Step 6: Commit**

```bash
git add OniNextgen.sln src/OniNextgen.Simulation tests/OniNextgen.Formats.Tests game/OniNextgen.Game.csproj
git commit -m "Add the Simulation library with Oni's movement lookup (shortcuts, R-Varient, weighted choice)" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 2: Controller core: intent, 60 Hz step, collision world, run and stop

The heart of the milestone (spec §3.1): `CharacterController.Step` advances one tick. This task builds the machinery
every later rule plugs into: the per-tick request (`WantedType`, here only stand/run/stop), R-Interrupt (look up at an
animation's end, interrupt mid-animation only outside the atomic range or through a replace-atomic shortcut), R-Passive
(see Rulings), root motion along the facing with the R-Blend velocity blend, `ICollisionWorld` with a box-based fake,
floor following with step-up and step-down (spec §8.2), the floating capsule (R-Capsule's shape, without the "grow only
where it fits" check, which comes with crouching in Task 5) and determinism. `MovementIntent.FromCamera` makes W "into
the screen" for any camera yaw (Done-when 4).

**Files:**
- Create: `src/OniNextgen.Simulation/MovementIntent.cs`, `src/OniNextgen.Simulation/CollisionWorld.cs`, `src/OniNextgen.Simulation/BoxCollisionWorld.cs`, `src/OniNextgen.Simulation/ControllerSettings.cs`, `src/OniNextgen.Simulation/CharacterController.cs`
- Create: `tests/OniNextgen.Formats.Tests/Support/ControllerDriver.cs`
- Test: `tests/OniNextgen.Formats.Tests/Simulation/ControllerCoreTests.cs`

**Interfaces:**
- Consumes: Task 1's `MovementSet` (`Choose`, `ChooseIgnoringState`, `BlendLength`), `MoveAnimation`, `MoveChoice`; `MoveAnimations.Konoko()` in the tests.
- Produces:
  - `readonly record struct MovementIntent(Vector2 Direction, bool Walk = false, bool Sprint = false, bool Jump = false, bool Crouch = false)` with `static MovementIntent None`, `bool Moving`, `static Vector2 FromCamera(float forward, float right, float cameraYaw)`.
  - `readonly record struct CharacterShape(float Radius, float Bottom, float Top)`; `readonly record struct CollisionMove(Vector3 Position, bool HitWall, bool HitCeiling, bool HitFloor)`; `interface ICollisionWorld { CollisionMove Move(Vector3 feet, Vector3 delta, CharacterShape shape); float? FindFloor(Vector3 feet, float above, float below); bool Fits(Vector3 feet, CharacterShape shape); }`.
  - `readonly record struct Box(Vector3 Min, Vector3 Max)`; `sealed class BoxCollisionWorld : ICollisionWorld` with `const float FootHalfSize = 1.5f`, `List<Box> Boxes`, `BoxCollisionWorld Add(Vector3 min, Vector3 max)`, `static BoxCollisionWorld Flat(float y = 0, float halfSize = 10000)`.
  - `sealed record ControllerSettings` with init properties `Radius` (3.5), `StepUp` (4), `StepDown` (4), `HeightPerPelvis` (1.85), `BodyScale` (1), `Seed` (1). Tasks 3 and 4 add properties.
  - `enum MovementMode { Standing, Moving, Airborne, Crouching, Sliding }`.
  - `sealed class CharacterController(MovementSet moves, Vector3 position, float facing, ControllerSettings? settings = null)` with `MovementSet Moves`, `ControllerSettings Settings`, `Vector3 Position`, `float Facing`, `Vector3 PreviousPosition`, `float PreviousFacing`, `MoveAnimation Animation`, `int Frame`, `int PoseFrame`, `bool OnFloor`, `int Tick`, `int Transitions`, `int BlendLength`, `AnimationVarient Varient`, `CharacterShape Shape`, `Vector2 Velocity`, `AnimationState State`, `Vector3 Forward`, `MovementMode Mode`, `bool PlaceOnFloor(ICollisionWorld world, float below)`, `void Step(MovementIntent intent, ICollisionWorld world)`.
  - Test support: `ControllerDriver(MovementSet moves, ICollisionWorld? world = null, Vector3 position = default, float facing = 0, ControllerSettings? settings = null)` with `Controller`, `World`, `Played`, `Run(MovementIntent, int ticks)`, `Idle(int ticks)`, `RunUntil(MovementIntent, Func<CharacterController, bool>, int limit = 2000)`, `Sequence()`, `static Move(Vector2 direction, bool walk = false, bool sprint = false, bool jump = false, bool crouch = false)`, and the directions `North` (+Z), `West` (+X, 90° to the left), `South`, `East`.

- [ ] **Step 1: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Support/ControllerDriver.cs`:
```csharp
using System.Numerics;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Runs a controller tick by tick and records which animation played on each tick.</summary>
public sealed class ControllerDriver
{
    public ControllerDriver(MovementSet moves, ICollisionWorld? world = null, Vector3 position = default, float facing = 0,
        ControllerSettings? settings = null)
    {
        World = world ?? BoxCollisionWorld.Flat();
        Controller = new CharacterController(moves, position, facing, settings);
    }

    public CharacterController Controller { get; }
    public ICollisionWorld World { get; }

    /// <summary>Short animation names, one per tick run so far.</summary>
    public List<string> Played { get; } = new();

    /// <summary>Forward along +Z (facing 0), +X (90° left) and so on.</summary>
    public static readonly Vector2 North = new(0, 1), West = new(1, 0), South = new(0, -1), East = new(-1, 0);

    public ControllerDriver Run(MovementIntent intent, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            Controller.Step(intent, World);
            Played.Add(Controller.Animation.ShortName);
        }
        return this;
    }

    public ControllerDriver Idle(int ticks) => Run(MovementIntent.None, ticks);

    /// <summary>Runs until <paramref name="done"/> holds (at most <paramref name="limit"/> ticks); returns the ticks it took.</summary>
    public int RunUntil(MovementIntent intent, Func<CharacterController, bool> done, int limit = 2000)
    {
        for (int i = 1; i <= limit; i++)
        {
            Run(intent, 1);
            if (done(Controller)) return i;
        }
        throw new Xunit.Sdk.XunitException($"condition not reached in {limit} ticks; last animation {Controller.Animation.ShortName}");
    }

    /// <summary>The distinct animations in the order they started (consecutive repeats collapsed).</summary>
    public List<string> Sequence()
    {
        var result = new List<string>();
        foreach (var name in Played)
            if (result.Count == 0 || result[^1] != name) result.Add(name);
        return result;
    }

    public static MovementIntent Move(Vector2 direction, bool walk = false, bool sprint = false, bool jump = false,
        bool crouch = false) => new(direction, walk, sprint, jump, crouch);
}
```

`tests/OniNextgen.Formats.Tests/Simulation/ControllerCoreTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;

namespace OniNextgen.Formats.Tests.Simulation;

public class ControllerCoreTests
{
    [Fact]
    public void Intent_from_the_camera_makes_forward_point_into_the_screen()
    {
        AssertClose(new Vector2(0, -1), MovementIntent.FromCamera(1, 0, 0));        // camera looking along −Z
        AssertClose(new Vector2(1, 0), MovementIntent.FromCamera(0, 1, 0));         // right is +X
        AssertClose(new Vector2(-1, 0), MovementIntent.FromCamera(1, 0, MathF.PI / 2));
        AssertClose(new Vector2(0, 1), MovementIntent.FromCamera(1, 0, MathF.PI));
        Assert.Equal(1, MovementIntent.FromCamera(1, 1, 0.3f).Length(), 4);         // diagonals are not faster
        Assert.False(new MovementIntent(Vector2.Zero).Moving);
    }

    [Fact]
    public void Box_world_slides_along_walls_and_finds_the_highest_floor_under_the_feet()
    {
        var world = BoxCollisionWorld.Flat().Add(new Vector3(10, 0, -50), new Vector3(20, 30, 50));
        var shape = new CharacterShape(3.5f, 4, 17);
        var move = world.Move(new Vector3(0, 0, 0), new Vector3(10, 0, 5), shape);
        Assert.True(move.HitWall);
        AssertClose(new Vector3(6.5f, 0, 5), move.Position);

        world.Add(new Vector3(-5, 0, 10), new Vector3(5, 3, 20));
        Assert.Equal(3f, world.FindFloor(new Vector3(0, 0, 9), 4, 4));            // the square at the feet overlaps the step
        Assert.Equal(0f, world.FindFloor(new Vector3(0, 0, 8), 4, 4));
        Assert.Null(world.FindFloor(new Vector3(0, 10, 0), 4, 4));                 // nothing within 4 below
        Assert.False(world.Fits(new Vector3(12, 0, 0), shape));
        Assert.True(world.Fits(new Vector3(0, 0, 0), shape));
    }

    [Fact]
    public void It_starts_in_the_standing_idle_on_the_floor()
    {
        var c = new ControllerDriver(MoveAnimations.Konoko()).Controller;
        Assert.Contains(c.Animation.ShortName, new[] { "KONOKOidle1", "KONOKOidle2" });
        Assert.True(c.OnFloor);
        Assert.Equal(MovementMode.Standing, c.Mode);
        Assert.Equal(new CharacterShape(3.5f, 4, 1.85f * 9.32f), c.Shape);
    }

    [Fact]
    public void Placing_on_the_floor_snaps_the_feet_down_and_without_a_floor_she_is_airborne()
    {
        var world = BoxCollisionWorld.Flat(y: -2);
        var c = new CharacterController(MoveAnimations.Konoko(), new Vector3(0, 5, 0), 0);
        Assert.True(c.PlaceOnFloor(world, below: 20));
        Assert.Equal(-2f, c.Position.Y);

        var sunk = new CharacterController(MoveAnimations.Konoko(), new Vector3(0, -2.06f, 0), 0);   // placement a hair below the floor
        Assert.True(sunk.PlaceOnFloor(world, below: 20));
        Assert.Equal(-2f, sunk.Position.Y);

        var high = new CharacterController(MoveAnimations.Konoko(), new Vector3(0, 100, 0), 0);
        Assert.False(high.PlaceOnFloor(world, below: 20));
        Assert.Equal(MovementMode.Airborne, high.Mode);
    }

    [Fact]
    public void Idles_loop_through_the_lookup_and_the_choice_repeats_with_the_same_seed()
    {
        var a = new ControllerDriver(MoveAnimations.Konoko()).Idle(1000);
        var b = new ControllerDriver(MoveAnimations.Konoko()).Idle(1000);
        Assert.Equal(a.Played, b.Played);
        Assert.All(a.Played, name => Assert.Contains(name, new[] { "KONOKOidle1", "KONOKOidle2" }));
        Assert.True(a.Controller.Transitions >= 1000 / 70);
        Assert.Equal(Vector3.Zero, a.Controller.Position);
    }

    [Fact]
    public void Root_motion_moves_her_along_her_facing()
    {
        // Facing 90°: forward is +X. After the 30 start ticks she runs at 16.8 units per 19-tick cycle.
        var d = new ControllerDriver(MoveAnimations.Konoko(), facing: MathF.PI / 2).Run(Move(West), 60);
        var before = d.Controller.Position;
        d.Run(Move(West), 38);
        var travelled = d.Controller.Position - before;
        Assert.Equal(2 * 16.8f, travelled.X, 2);
        Assert.Equal(0, travelled.Z, 3);
        Assert.Equal(0, d.Controller.Position.Y);
        Assert.Equal(MovementMode.Moving, d.Controller.Mode);
        AssertClose(new Vector2(16.8f / 19, 0), d.Controller.Velocity);
    }

    [Fact]
    public void A_wall_blocks_and_she_slides_along_it()
    {
        // Running north-west into a wall at x = 10 ends up sliding north along it.
        var world = BoxCollisionWorld.Flat().Add(new Vector3(10, 0, -500), new Vector3(30, 40, 500));
        var d = new ControllerDriver(MoveAnimations.Konoko(), world, facing: MathF.PI / 4)
            .Run(Move(Vector2.Normalize(new Vector2(1, 1))), 200);
        Assert.Equal(10 - 3.5f, d.Controller.Position.X, 3);
        Assert.True(d.Controller.Position.Z > 40);
        Assert.True(d.Controller.OnFloor);
    }

    [Fact]
    public void She_steps_onto_ledges_up_to_the_step_height_and_not_higher()
    {
        var kerb = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 20), new Vector3(50, 3.5f, 500));
        var up = new ControllerDriver(MoveAnimations.Konoko(), kerb).Run(Move(North), 120);
        Assert.Equal(3.5f, up.Controller.Position.Y);
        Assert.True(up.Controller.Position.Z > 30);

        var box = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 20), new Vector3(50, 4.5f, 500));
        var blocked = new ControllerDriver(MoveAnimations.Konoko(), box).Run(Move(North), 120);
        Assert.Equal(0f, blocked.Controller.Position.Y);
        Assert.Equal(20 - 3.5f, blocked.Controller.Position.Z, 3);
    }

    [Fact]
    public void The_same_inputs_give_the_same_result()
    {
        var script = Enumerable.Range(0, 600).Select(i => i % 200 < 120
            ? Move(new Vector2(MathF.Sin(i * 0.05f), MathF.Cos(i * 0.05f)), sprint: i % 300 > 150, jump: i % 97 == 0)
            : MovementIntent.None).ToList();
        CharacterController Play()
        {
            var d = new ControllerDriver(MoveAnimations.Konoko(), BoxCollisionWorld.Flat().Add(new Vector3(30, 0, -100), new Vector3(40, 50, 100)));
            foreach (var intent in script) d.Run(intent, 1);
            return d.Controller;
        }
        var a = Play();
        var b = Play();
        Assert.Equal(a.Position, b.Position);
        Assert.Equal(a.Facing, b.Facing);
        Assert.Equal(a.Animation.Name, b.Animation.Name);
        Assert.Equal(a.Frame, b.Frame);
        Assert.Equal(a.Transitions, b.Transitions);
    }

    [Fact]
    public void Holding_a_direction_starts_running_through_the_start_steps()
    {
        var d = new ControllerDriver(MoveAnimations.Konoko()).Run(Move(North), 100);
        Assert.Equal(new[] { "KONOKOrun1stepa", "KONOKOrunstart", "KONOKOrun_rt", "KONOKOrun_lt", "KONOKOrun_rt", "KONOKOrun_lt" },
            d.Sequence().Take(6));
        Assert.Equal(Enumerable.Repeat("KONOKOrun1stepa", 13), d.Played.Take(13));   // 13 atomic frames
        Assert.Equal("KONOKOrunstart", d.Played[13]);
    }

    [Fact]
    public void Releasing_in_the_atomic_first_step_waits_for_it_then_takes_one_step_to_stop()
    {
        var d = new ControllerDriver(MoveAnimations.Konoko()).Run(Move(North), 3).Idle(40);
        Assert.Equal(Enumerable.Repeat("KONOKOrun1stepa", 13), d.Played.Take(13));
        Assert.Equal("KONOKOrun1stepb", d.Played[13]);
        Assert.Contains(d.Played[^1], new[] { "KONOKOidle1", "KONOKOidle2" });
    }

    [Fact]
    public void Releasing_while_running_stops_at_once_through_the_stop_shortcut()
    {
        var d = new ControllerDriver(MoveAnimations.Konoko()).Run(Move(North), 40).Idle(1);
        var c = d.Controller;
        Assert.Equal("KONOKOrunstop", c.Animation.ShortName);
        Assert.Equal(10, c.BlendLength);
        Assert.Equal(1, c.Frame);
        d.Idle(19);
        Assert.Equal("KONOKOrunstop", c.Animation.ShortName);   // nothing pressed: the stop is not interrupted (R-Passive)
        Assert.Equal(AnimationState.Standing, c.State);
        d.Idle(1);
        Assert.Contains(c.Animation.ShortName, new[] { "KONOKOidle1", "KONOKOidle2" });
    }

    [Fact]
    public void Root_velocity_blends_from_the_outgoing_animation_over_the_blend_length()
    {
        var d = new ControllerDriver(MoveAnimations.Konoko()).Run(Move(North), 40);
        float running = 16.8f / 19, stopping = 7.0f / 20;
        d.Idle(1);
        Assert.Equal(running + (stopping - running) * 1 / 10f, d.Controller.Velocity.Y, 4);
        d.Idle(9);
        Assert.Equal(stopping, d.Controller.Velocity.Y, 4);
    }

    internal static void AssertClose(Vector2 expected, Vector2 actual, float tolerance = 1e-3f) =>
        Assert.True(Vector2.Distance(expected, actual) < tolerance, $"expected {expected}, got {actual}");

    internal static void AssertClose(Vector3 expected, Vector3 actual, float tolerance = 1e-3f) =>
        Assert.True(Vector3.Distance(expected, actual) < tolerance, $"expected {expected}, got {actual}");
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~ControllerCoreTests"`
Expected: the build FAILS with `error CS0246` for `CharacterController`, `MovementIntent`, `BoxCollisionWorld`, `ControllerSettings`, `CharacterShape`.

- [ ] **Step 3: Write the intent, the collision world interface and the box world**

`src/OniNextgen.Simulation/MovementIntent.cs`:
```csharp
using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>
/// One tick of player input (spec §3.1). <see cref="Direction"/> is where the player wants to go on the ground, in Oni
/// world axes (x, z), length 0 to 1; zero means no move. The buttons are held states; the controller finds presses itself.
/// </summary>
public readonly record struct MovementIntent(Vector2 Direction, bool Walk = false, bool Sprint = false, bool Jump = false,
    bool Crouch = false)
{
    public static readonly MovementIntent None = default;

    public bool Moving => Direction.LengthSquared() > 1e-4f;

    /// <summary>
    /// Turns forward/right input (−1..1 each, e.g. W/S and D/A) into a world direction relative to a camera whose yaw
    /// follows Godot's convention: the camera looks along (−sin yaw, 0, −cos yaw). Oni and engine axes coincide
    /// (<c>OniSpace.MirrorZ</c> is false), so W is always "into the screen".
    /// </summary>
    public static Vector2 FromCamera(float forward, float right, float cameraYaw)
    {
        var ahead = new Vector2(-MathF.Sin(cameraYaw), -MathF.Cos(cameraYaw));
        var side = new Vector2(MathF.Cos(cameraYaw), -MathF.Sin(cameraYaw));
        var direction = ahead * forward + side * right;
        float length = direction.Length();
        return length > 1 ? direction / length : direction;
    }
}
```

`src/OniNextgen.Simulation/CollisionWorld.cs`:
```csharp
using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>
/// The character's collision volume relative to its feet (the floor point), in Oni units: a vertical capsule of
/// <see cref="Radius"/> from <see cref="Bottom"/> to <see cref="Top"/> above the feet. The bottom floats at the step-up
/// height, so ledges lower than that pass under it and the floor probe steps onto them (R-Step).
/// </summary>
public readonly record struct CharacterShape(float Radius, float Bottom, float Top);

/// <summary>Where a move ended, and what stopped it.</summary>
public readonly record struct CollisionMove(Vector3 Position, bool HitWall, bool HitCeiling, bool HitFloor);

/// <summary>
/// All the controller knows about level geometry (spec §3.1). Positions are feet positions in Oni units. Implementations:
/// <see cref="BoxCollisionWorld"/> for the tests, the viewer's Godot physics world for the game.
/// </summary>
public interface ICollisionWorld
{
    /// <summary>Moves the shape by <paramref name="delta"/>, sliding along whatever it touches.</summary>
    CollisionMove Move(Vector3 feet, Vector3 delta, CharacterShape shape);

    /// <summary>
    /// The highest walkable floor (at most 60° steep) under the 3×3-unit square at the feet whose height lies in
    /// [feet.Y − <paramref name="below"/>, feet.Y + <paramref name="above"/>]; null when there is none.
    /// </summary>
    float? FindFloor(Vector3 feet, float above, float below);

    /// <summary>True when the shape at <paramref name="feet"/> overlaps no geometry.</summary>
    bool Fits(Vector3 feet, CharacterShape shape);
}
```

`src/OniNextgen.Simulation/BoxCollisionWorld.cs`:
```csharp
using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>An axis-aligned box of level geometry; its top is a floor.</summary>
public readonly record struct Box(Vector3 Min, Vector3 Max);

/// <summary>
/// A collision world made of axis-aligned boxes, for unit tests (spec §3.1 "a fake implementation backs the unit tests").
/// The character is approximated by the box around its capsule; moves are swept one axis at a time (x, z, then y), which
/// slides along walls. Every box top is a walkable floor.
/// </summary>
public sealed class BoxCollisionWorld : ICollisionWorld
{
    /// <summary>Half the side of the square at the feet that must touch a floor (Oni's 3×3-unit floor test).</summary>
    public const float FootHalfSize = 1.5f;

    private const float Epsilon = 1e-4f;

    public List<Box> Boxes { get; } = new();

    public BoxCollisionWorld Add(Vector3 min, Vector3 max)
    {
        Boxes.Add(new Box(min, max));
        return this;
    }

    /// <summary>A world with one large floor slab whose top is at <paramref name="y"/>.</summary>
    public static BoxCollisionWorld Flat(float y = 0, float halfSize = 10000) =>
        new BoxCollisionWorld().Add(new Vector3(-halfSize, y - 10, -halfSize), new Vector3(halfSize, y, halfSize));

    public CollisionMove Move(Vector3 feet, Vector3 delta, CharacterShape shape)
    {
        var lo = new Vector3(feet.X - shape.Radius, feet.Y + shape.Bottom, feet.Z - shape.Radius);
        var hi = new Vector3(feet.X + shape.Radius, feet.Y + shape.Top, feet.Z + shape.Radius);
        float dx = Sweep(0, delta.X, lo, hi);
        lo.X += dx;
        hi.X += dx;
        float dz = Sweep(2, delta.Z, lo, hi);
        lo.Z += dz;
        hi.Z += dz;
        float dy = Sweep(1, delta.Y, lo, hi);
        bool blockedY = MathF.Abs(dy - delta.Y) > Epsilon;
        return new CollisionMove(feet + new Vector3(dx, dy, dz),
            HitWall: MathF.Abs(dx - delta.X) > Epsilon || MathF.Abs(dz - delta.Z) > Epsilon,
            HitCeiling: blockedY && delta.Y > 0,
            HitFloor: blockedY && delta.Y < 0);
    }

    public float? FindFloor(Vector3 feet, float above, float below)
    {
        float? best = null;
        foreach (var b in Boxes)
        {
            if (b.Max.X <= feet.X - FootHalfSize || b.Min.X >= feet.X + FootHalfSize) continue;
            if (b.Max.Z <= feet.Z - FootHalfSize || b.Min.Z >= feet.Z + FootHalfSize) continue;
            if (b.Max.Y < feet.Y - below - Epsilon || b.Max.Y > feet.Y + above + Epsilon) continue;
            if (best is null || b.Max.Y > best) best = b.Max.Y;
        }
        return best;
    }

    public bool Fits(Vector3 feet, CharacterShape shape)
    {
        var lo = new Vector3(feet.X - shape.Radius, feet.Y + shape.Bottom, feet.Z - shape.Radius);
        var hi = new Vector3(feet.X + shape.Radius, feet.Y + shape.Top, feet.Z + shape.Radius);
        return !Boxes.Any(b => Overlaps(b, lo, hi, -1));
    }

    /// <summary>How far the box [lo, hi] can move along <paramref name="axis"/> (0 x, 1 y, 2 z) before touching a box.</summary>
    private float Sweep(int axis, float d, Vector3 lo, Vector3 hi)
    {
        if (d == 0) return 0;
        foreach (var b in Boxes)
        {
            if (!Overlaps(b, lo, hi, axis)) continue;
            float bMin = Get(b.Min, axis), bMax = Get(b.Max, axis);
            if (d > 0 && bMin >= Get(hi, axis) - Epsilon) d = MathF.Min(d, MathF.Max(0, bMin - Get(hi, axis)));
            else if (d < 0 && bMax <= Get(lo, axis) + Epsilon) d = MathF.Max(d, MathF.Min(0, bMax - Get(lo, axis)));
        }
        return d;
    }

    /// <summary>Strict overlap on every axis except <paramref name="skip"/> (−1: all three).</summary>
    private static bool Overlaps(Box b, Vector3 lo, Vector3 hi, int skip)
    {
        for (int axis = 0; axis < 3; axis++)
        {
            if (axis == skip) continue;
            if (Get(b.Max, axis) <= Get(lo, axis) + Epsilon || Get(b.Min, axis) >= Get(hi, axis) - Epsilon) return false;
        }
        return true;
    }

    private static float Get(Vector3 v, int axis) => axis switch { 0 => v.X, 1 => v.Y, _ => v.Z };
}
```

- [ ] **Step 4: Write the settings and the controller**

`src/OniNextgen.Simulation/ControllerSettings.cs`:
```csharp
namespace OniNextgen.Simulation;

/// <summary>Tunable constants of the controller, in Oni units and ticks (60 per second). Rule names refer to docs/formats/movement.md.</summary>
public sealed record ControllerSettings
{
    /// <summary>Capsule radius (spec §8.5: about 3–4 units, tuned by feel).</summary>
    public float Radius { get; init; } = 3.5f;

    /// <summary>Floors up to this far above the feet are stepped onto; the capsule floats this high (spec §8.2: about 4).</summary>
    public float StepUp { get; init; } = 4f;

    /// <summary>Floors up to this far below the feet keep the character on the ground; farther down she falls.</summary>
    public float StepDown { get; init; } = 4f;

    /// <summary>R-Capsule: capsule top = this × the current pelvis height (Konoko: 17.1 tall at pelvis 9.32).</summary>
    public float HeightPerPelvis { get; init; } = 1.85f;

    /// <summary>The class's body size (midpoint of its ONCC range); scales root motion and pelvis heights.</summary>
    public float BodyScale { get; init; } = 1f;

    /// <summary>R-Random: seed of the per-character random choice among equal candidates.</summary>
    public int Seed { get; init; } = 1;
}
```

`src/OniNextgen.Simulation/CharacterController.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Simulation;

/// <summary>What the character is doing, for the overlay and the camera (spec §3.1).</summary>
public enum MovementMode { Standing, Moving, Airborne, Crouching, Sliding }

/// <summary>
/// One character's movement (spec §3.1, docs/formats/movement.md). <see cref="Step"/> advances exactly one 60 Hz tick:
/// choose the next animation (state/type lookup, R-Interrupt), move by root motion through the collision world and keep
/// the feet on the floor. Positions are the feet (floor point) in Oni units; facing is radians about +Y with
/// forward = (sin, 0, cos).
/// </summary>
public sealed class CharacterController
{
    private readonly Random _random;
    private Vector2 _lastVelocity;
    private Vector2 _blendFromVelocity;

    public CharacterController(MovementSet moves, Vector3 position, float facing, ControllerSettings? settings = null)
    {
        Moves = moves;
        Settings = settings ?? new ControllerSettings();
        _random = new Random(Settings.Seed);
        var idle = moves.Choose(S.Standing, T.Stand, AnimationVarient.None, _random)
                   ?? throw new ArgumentException("the movement set has no standing idle (Standing, Stand)", nameof(moves));
        Animation = idle.Animation;
        Position = PreviousPosition = position;
        Facing = PreviousFacing = facing;
        Shape = ShapeFor(Animation.Heights[0]);
    }

    public MovementSet Moves { get; }
    public ControllerSettings Settings { get; }

    public Vector3 Position { get; private set; }
    public float Facing { get; private set; }

    /// <summary>Position and facing before the last tick, for render interpolation.</summary>
    public Vector3 PreviousPosition { get; private set; }
    public float PreviousFacing { get; private set; }

    public MoveAnimation Animation { get; private set; }

    /// <summary>Ticks played of the current animation (0 right after it starts; equals FrameCount when it has ended).</summary>
    public int Frame { get; private set; }

    /// <summary>The animation frame shown after the last tick.</summary>
    public int PoseFrame => Math.Min(Frame, Animation.FrameCount - 1);

    public bool OnFloor { get; private set; } = true;

    public int Tick { get; private set; }

    /// <summary>Counts animation starts; a change tells the renderer to capture the pose for blending (R-Blend).</summary>
    public int Transitions { get; private set; }

    /// <summary>Blend length of the current animation's start, in ticks (R-Blend).</summary>
    public int BlendLength { get; private set; }

    public AnimationVarient Varient { get; private set; }
    public CharacterShape Shape { get; private set; }

    /// <summary>The last tick's horizontal move (world x, z per tick).</summary>
    public Vector2 Velocity { get; private set; }

    /// <summary>The lookup state: the current animation's to state, also mid-animation (R-ToState).</summary>
    public AnimationState State => Animation.ToState;

    public Vector3 Forward => new(MathF.Sin(Facing), 0, MathF.Cos(Facing));

    public MovementMode Mode
    {
        get
        {
            if (!OnFloor) return MovementMode.Airborne;
            if (Animation.Type == T.CrouchForward || State == S.RunSlide || Animation.FromState == S.RunSlide)
                return MovementMode.Sliding;
            return Group(State) switch
            {
                StateGroup.Crouched or StateGroup.CrouchMoving => MovementMode.Crouching,
                StateGroup.RunStart or StateGroup.Running or StateGroup.Walking => MovementMode.Moving,
                StateGroup.Air => MovementMode.Airborne,
                _ => MovementMode.Standing,
            };
        }
    }

    /// <summary>Puts the feet on the floor within <paramref name="below"/> (or the step-up height above); false when there is none.</summary>
    public bool PlaceOnFloor(ICollisionWorld world, float below)
    {
        if (world.FindFloor(Position, Settings.StepUp, below) is { } y)
        {
            Position = PreviousPosition = Position with { Y = y };
            OnFloor = true;
            return true;
        }
        OnFloor = false;
        return false;
    }

    /// <summary>Advances one 60 Hz tick. Deterministic: the same intents and world give the same result.</summary>
    public void Step(MovementIntent intent, ICollisionWorld world)
    {
        Tick++;
        PreviousPosition = Position;
        PreviousFacing = Facing;
        ChooseAnimation(WantedType(intent));
        if (OnFloor) MoveOnGround(world);
        Shape = ShapeFor(Animation.Heights[PoseFrame]);
        Velocity = new Vector2(Position.X - PreviousPosition.X, Position.Z - PreviousPosition.Z);
        Frame++;
    }

    /// <summary>
    /// A wanted type. Passive requests (nothing pressed: Stand, the crouch idle, Fly) only choose what follows an animation
    /// that has ended; active ones may interrupt (R-Passive).
    /// </summary>
    private readonly record struct Request(AnimationType Type, bool Passive = false)
    {
        public static implicit operator Request(AnimationType type) => new(type);
    }

    /// <summary>R-Input (movement.md §3.5): the type the input asks for in the current state.</summary>
    private Request WantedType(MovementIntent intent)
    {
        bool move = intent.Moving;
        switch (Group(State))
        {
            case StateGroup.Standing:
                return move ? T.RunStart : new Request(T.Stand, Passive: true);
            case StateGroup.RunStart:
                return move ? T.Run : T.OneStepStop;
            case StateGroup.Running:
                return move ? T.Run : T.RunStop;
            default:
                return new Request(T.Stand, Passive: true);
        }
    }

    /// <summary>R-Interrupt (movement.md §3.2).</summary>
    private void ChooseAnimation(Request wanted)
    {
        if (Frame >= Animation.FrameCount)
        {
            var settle = SettleType(State);
            var next = Moves.Choose(State, wanted.Type, Varient, _random) ?? IgnoringState(wanted.Type)
                       ?? Moves.Choose(State, settle, Varient, _random) ?? IgnoringState(settle);
            Start(next ?? new MoveChoice(Animation, null, false));
            return;
        }

        if (wanted.Passive || wanted.Type == Animation.Type) return;
        var candidate = Moves.Choose(State, wanted.Type, Varient, _random);
        if (candidate is not null && (!Animation.IsAtomicAt(Frame) || candidate.ReplaceAtomic)) Start(candidate);
    }

    /// <summary>R-Hole-Type: only the settle types fall back to an entry of the type from another state.</summary>
    private MoveChoice? IgnoringState(AnimationType type) =>
        type is T.Stand or T.Crouch ? Moves.ChooseIgnoringState(type, Varient, _random) : null;

    private void Start(MoveChoice choice)
    {
        BlendLength = MovementSet.BlendLength(choice, Animation);
        _blendFromVelocity = _lastVelocity;
        Animation = choice.Animation;
        Frame = 0;
        Transitions++;
    }

    private void MoveOnGround(ICollisionWorld world)
    {
        var v = Animation.Velocities[PoseFrame];
        if (Frame < BlendLength) v = Vector2.Lerp(_blendFromVelocity, v, (Frame + 1) / (float)BlendLength);   // R-Blend
        _lastVelocity = v;
        var step = Rotate(v * Settings.BodyScale);
        var moved = world.Move(Position, new Vector3(step.X, 0, step.Y), Shape);
        if (world.FindFloor(moved.Position, Settings.StepUp, Settings.StepDown) is { } floorY)
        {
            Position = moved.Position with { Y = floorY };
            return;
        }
        Position = moved.Position;
        OnFloor = false;   // walked off a ledge: falling comes with the air rules
    }

    private CharacterShape ShapeFor(float pelvisHeight)
    {
        float bottom = Settings.StepUp, radius = Settings.Radius;
        float top = MathF.Max(bottom + 2 * radius, Settings.HeightPerPelvis * pelvisHeight * Settings.BodyScale);
        return new CharacterShape(radius, bottom, top);
    }

    /// <summary>A character-frame vector (x left, y forward) in world x, z.</summary>
    private Vector2 Rotate(Vector2 local)
    {
        float sin = MathF.Sin(Facing), cos = MathF.Cos(Facing);
        return new Vector2(local.X * cos + local.Y * sin, -local.X * sin + local.Y * cos);
    }

    private static AnimationType SettleType(AnimationState state) => Group(state) switch
    {
        StateGroup.Crouched or StateGroup.CrouchMoving => T.Crouch,
        StateGroup.Air => T.Fly,
        _ => T.Stand,
    };

    private enum StateGroup { Other, Standing, RunStart, Running, Walking, Crouched, CrouchMoving, RunSlide, Air }

    private static StateGroup Group(AnimationState state) => state switch
    {
        S.Standing => StateGroup.Standing,
        S.RunStart => StateGroup.RunStart,
        S.RunningLeftDown or S.RunningRightDown => StateGroup.Running,
        S.WalkingLeftDown or S.WalkingRightDown => StateGroup.Walking,
        S.Crouch or S.CrouchStart => StateGroup.Crouched,
        S.CrouchWalk or S.CrouchRunLeft or S.CrouchRunRight => StateGroup.CrouchMoving,
        S.RunSlide => StateGroup.RunSlide,
        >= S.Flying and <= S.FallingRight => StateGroup.Air,
        _ => StateGroup.Other,
    };
}
```

- [ ] **Step 5: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~ControllerCoreTests"`
Expected: PASS, 13 tests.
Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test` and `dotnet build game/OniNextgen.Game.csproj`
Expected: all tests pass; `0 Error(s)`.

- [ ] **Step 6: Commit**

```bash
git add src/OniNextgen.Simulation tests/OniNextgen.Formats.Tests
git commit -m "Add the character controller core: 60 Hz step, R-Interrupt, root motion, box collision world" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 3: Ground movement: walk, turn, sprint

The rest of the ground rules (movement.md §3.5, §7; spec §8.7, §8.10): the walk modifier (WalkStart/Walk/WalkStop, run
replacing an atomic walk step through its replace-atomic shortcut), R-Turn (turn toward the input at 720°/s while moving
and 540°/s in place; a turn of more than 100° from standing plays the turn-in-place animation until within 30°; steering
by animation type, see Rulings), and R-Sprint (the Sprint varient while Shift is held, or after a direction is released
and pressed again within 15 ticks; R-Varient then picks the sprint cycle at the next cycle).

**Files:**
- Modify (replace): `src/OniNextgen.Simulation/CharacterController.cs`, `src/OniNextgen.Simulation/ControllerSettings.cs`
- Test: `tests/OniNextgen.Formats.Tests/Simulation/GroundMovementTests.cs`

**Interfaces:**
- Consumes: Task 2's controller, `ControllerDriver`, `MoveAnimations.Konoko()`.
- Produces: `ControllerSettings` gains `TurnRateMoving` (12°/tick), `TurnRateStanding` (9°/tick), `TurnInPlaceAngle` (100°), `StartAngle` (30°), `SprintTapTicks` (15). `CharacterController.Facing` follows the intent; `CharacterController.Varient` is `AnimationVarient.Sprint` while sprinting. No new public members.

- [ ] **Step 1: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Simulation/GroundMovementTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;

namespace OniNextgen.Formats.Tests.Simulation;

public class GroundMovementTests
{
    private static ControllerDriver Konoko(float facing = 0, ICollisionWorld? world = null) =>
        new(MoveAnimations.Konoko(), world, facing: facing);

    [Fact]
    public void Walking_with_the_walk_modifier_waits_for_atomic_steps_and_running_interrupts_them()
    {
        var walk = Move(North, walk: true);
        var d = Konoko().Run(walk, 40);
        Assert.StartsWith("KONOKOwalk_start_", d.Played[0]);
        Assert.Equal(25, d.Played.TakeWhile(p => p.StartsWith("KONOKOwalk_start_")).Count());
        string step = d.Controller.Animation.ShortName;
        Assert.Contains(step, new[] { "KONOKOwalk_lt", "KONOKOwalk_rt" });

        // Dropping the modifier mid-step: Run replaces the atomic walk step at once (replace-atomic shortcut, by to state).
        d.Run(Move(North), 1);
        Assert.Equal(step == "KONOKOwalk_lt" ? "KONOKOrun_rt" : "KONOKOrun_lt", d.Controller.Animation.ShortName);
        Assert.Equal(15, d.Controller.BlendLength);
    }

    [Fact]
    public void Releasing_mid_walk_step_finishes_the_step_then_stops_by_the_steps_to_state()
    {
        var d = Konoko().Run(Move(North, walk: true), 30);
        var step = d.Controller.Animation;
        int left = step.FrameCount - d.Controller.Frame;
        d.Idle(left);
        Assert.Equal(step.ShortName, d.Controller.Animation.ShortName);
        d.Idle(1);
        Assert.Equal(step.ToState == AnimationState.WalkingLeftDown ? "KONOKOwalk_stop_lt" : "KONOKOwalk_stop_rt",
            d.Controller.Animation.ShortName);
    }

    [Fact]
    public void A_small_turn_sets_off_at_once_and_finishes_turning_while_starting()
    {
        var d = Konoko().Run(Move(West), 1);   // 90° to the left
        Assert.Equal("KONOKOrun1stepa", d.Controller.Animation.ShortName);
        Assert.Equal(12 * MathF.PI / 180, d.Controller.Facing, 4);
        d.Run(Move(West), 7);
        Assert.Equal(MathF.PI / 2, d.Controller.Facing, 4);
    }

    [Fact]
    public void A_big_turn_from_standing_plays_the_turn_in_place_then_sets_off()
    {
        var d = Konoko().Run(Move(South + new Vector2(0.2f, 0)), 1);   // about 169° to the left
        Assert.Equal("KONOKOturn_left", d.Controller.Animation.ShortName);
        Assert.Equal(9 * MathF.PI / 180, d.Controller.Facing, 4);
        d.RunUntil(Move(South + new Vector2(0.2f, 0)), c => c.Animation.Type == AnimationType.RunStart);
        float target = MathF.Atan2(0.2f, -1);
        float remaining = MathF.Abs(target - d.Controller.Facing) * 180 / MathF.PI;
        Assert.InRange(remaining, 0, 30 + 12);
        Assert.True(d.Controller.Position.Length() < 0.05f);   // the turn in place has no root motion

        var right = Konoko().Run(Move(South - new Vector2(0.2f, 0)), 1);
        Assert.Equal("KONOKOturn_right", right.Controller.Animation.ShortName);
    }

    [Fact]
    public void Running_turns_at_the_moving_rate_and_the_velocity_turns_with_the_facing()
    {
        var d = Konoko().Run(Move(North), 60).Run(Move(West), 1);
        Assert.Equal(12 * MathF.PI / 180, d.Controller.Facing, 4);
        d.Run(Move(West), 10);
        Assert.Equal(MathF.PI / 2, d.Controller.Facing, 4);
        Assert.Equal("Run", d.Controller.Animation.Type.ToString());
        Assert.True(d.Controller.Velocity.X > 0.8f);
    }

    [Fact]
    public void Holding_sprint_switches_to_the_sprint_cycle_at_the_next_cycle()
    {
        var d = Konoko().Run(Move(North), 40).Run(Move(North, sprint: true), 60);
        Assert.Equal(AnimationVarient.Sprint, d.Controller.Varient);
        Assert.StartsWith("KONSPRrun_", d.Controller.Animation.ShortName);
        d.Run(Move(North), 40);
        Assert.StartsWith("KONOKOrun_", d.Controller.Animation.ShortName);
    }

    [Fact]
    public void Double_tapping_a_direction_within_15_ticks_sprints_until_she_stops()
    {
        var d = Konoko().Run(Move(North), 30).Idle(10).Run(Move(North), 60);
        Assert.Equal(AnimationVarient.Sprint, d.Controller.Varient);
        Assert.StartsWith("KONSPRrun_", d.Controller.Animation.ShortName);
        d.Idle(40).Run(Move(North), 80);
        Assert.Equal(AnimationVarient.None, d.Controller.Varient);

        var slow = Konoko().Run(Move(North), 30).Idle(16).Run(Move(North), 60);
        Assert.Equal(AnimationVarient.None, slow.Controller.Varient);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~GroundMovementTests"`
Expected: FAIL, 7 of 7 (Task 2's controller neither walks, turns nor sprints).

- [ ] **Step 3: Add the settings**

Replace `src/OniNextgen.Simulation/ControllerSettings.cs` with:
```csharp
namespace OniNextgen.Simulation;

/// <summary>Tunable constants of the controller, in Oni units and ticks (60 per second). Rule names refer to docs/formats/movement.md.</summary>
public sealed record ControllerSettings
{
    /// <summary>Capsule radius (spec §8.5: about 3–4 units, tuned by feel).</summary>
    public float Radius { get; init; } = 3.5f;

    /// <summary>Floors up to this far above the feet are stepped onto; the capsule floats this high (spec §8.2: about 4).</summary>
    public float StepUp { get; init; } = 4f;

    /// <summary>Floors up to this far below the feet keep the character on the ground; farther down she falls.</summary>
    public float StepDown { get; init; } = 4f;

    /// <summary>R-Capsule: capsule top = this × the current pelvis height (Konoko: 17.1 tall at pelvis 9.32).</summary>
    public float HeightPerPelvis { get; init; } = 1.85f;

    /// <summary>R-Turn: degrees per tick while moving (720°/s) and while turning in place (540°/s).</summary>
    public float TurnRateMoving { get; init; } = 12f;
    public float TurnRateStanding { get; init; } = 9f;

    /// <summary>R-Turn: from standing, a turn of more than this plays the turn-in-place animation first…</summary>
    public float TurnInPlaceAngle { get; init; } = 100f;

    /// <summary>…until the facing is within this of the wanted direction.</summary>
    public float StartAngle { get; init; } = 30f;

    /// <summary>R-Sprint: releasing and pressing a direction again within this many ticks starts a sprint.</summary>
    public int SprintTapTicks { get; init; } = 15;

    /// <summary>The class's body size (midpoint of its ONCC range); scales root motion and pelvis heights.</summary>
    public float BodyScale { get; init; } = 1f;

    /// <summary>R-Random: seed of the per-character random choice among equal candidates.</summary>
    public int Seed { get; init; } = 1;
}
```

- [ ] **Step 4: Add walking, turning and sprinting to the controller**

Replace `src/OniNextgen.Simulation/CharacterController.cs` with (new: `ReadInput`, the Walking group and turn-in-place in
`WantedType`, `TurnInPlace`, `Turn`, `SteeringTypes`, `Steers`, `AngleTo`, `Wrap`, `Radians`, `Degrees`; `Step` calls
`ReadInput` and `Turn`):
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Simulation;

/// <summary>What the character is doing, for the overlay and the camera (spec §3.1).</summary>
public enum MovementMode { Standing, Moving, Airborne, Crouching, Sliding }

/// <summary>
/// One character's movement (spec §3.1, docs/formats/movement.md). <see cref="Step"/> advances exactly one 60 Hz tick:
/// read the input, choose the next animation (state/type lookup, R-Interrupt), turn toward the input (R-Turn), move by
/// root motion through the collision world and keep the feet on the floor. Positions are the feet (floor point) in Oni
/// units; facing is radians about +Y with forward = (sin, 0, cos).
/// </summary>
public sealed class CharacterController
{
    private readonly Random _random;
    private Vector2 _lastVelocity;
    private Vector2 _blendFromVelocity;
    private bool _wasMoving;
    private int _moveReleasedTick = int.MinValue / 2;
    private bool _sprintLatched;

    public CharacterController(MovementSet moves, Vector3 position, float facing, ControllerSettings? settings = null)
    {
        Moves = moves;
        Settings = settings ?? new ControllerSettings();
        _random = new Random(Settings.Seed);
        var idle = moves.Choose(S.Standing, T.Stand, AnimationVarient.None, _random)
                   ?? throw new ArgumentException("the movement set has no standing idle (Standing, Stand)", nameof(moves));
        Animation = idle.Animation;
        Position = PreviousPosition = position;
        Facing = PreviousFacing = facing;
        Shape = ShapeFor(Animation.Heights[0]);
    }

    public MovementSet Moves { get; }
    public ControllerSettings Settings { get; }

    public Vector3 Position { get; private set; }
    public float Facing { get; private set; }

    /// <summary>Position and facing before the last tick, for render interpolation.</summary>
    public Vector3 PreviousPosition { get; private set; }
    public float PreviousFacing { get; private set; }

    public MoveAnimation Animation { get; private set; }

    /// <summary>Ticks played of the current animation (0 right after it starts; equals FrameCount when it has ended).</summary>
    public int Frame { get; private set; }

    /// <summary>The animation frame shown after the last tick.</summary>
    public int PoseFrame => Math.Min(Frame, Animation.FrameCount - 1);

    public bool OnFloor { get; private set; } = true;

    public int Tick { get; private set; }

    /// <summary>Counts animation starts; a change tells the renderer to capture the pose for blending (R-Blend).</summary>
    public int Transitions { get; private set; }

    /// <summary>Blend length of the current animation's start, in ticks (R-Blend).</summary>
    public int BlendLength { get; private set; }

    public AnimationVarient Varient { get; private set; }
    public CharacterShape Shape { get; private set; }

    /// <summary>The last tick's horizontal move (world x, z per tick).</summary>
    public Vector2 Velocity { get; private set; }

    /// <summary>The lookup state: the current animation's to state, also mid-animation (R-ToState).</summary>
    public AnimationState State => Animation.ToState;

    public Vector3 Forward => new(MathF.Sin(Facing), 0, MathF.Cos(Facing));

    public MovementMode Mode
    {
        get
        {
            if (!OnFloor) return MovementMode.Airborne;
            if (Animation.Type == T.CrouchForward || State == S.RunSlide || Animation.FromState == S.RunSlide)
                return MovementMode.Sliding;
            return Group(State) switch
            {
                StateGroup.Crouched or StateGroup.CrouchMoving => MovementMode.Crouching,
                StateGroup.RunStart or StateGroup.Running or StateGroup.Walking => MovementMode.Moving,
                StateGroup.Air => MovementMode.Airborne,
                _ => MovementMode.Standing,
            };
        }
    }

    /// <summary>Puts the feet on the floor within <paramref name="below"/> (or the step-up height above); false when there is none.</summary>
    public bool PlaceOnFloor(ICollisionWorld world, float below)
    {
        if (world.FindFloor(Position, Settings.StepUp, below) is { } y)
        {
            Position = PreviousPosition = Position with { Y = y };
            OnFloor = true;
            return true;
        }
        OnFloor = false;
        return false;
    }

    /// <summary>Advances one 60 Hz tick. Deterministic: the same intents and world give the same result.</summary>
    public void Step(MovementIntent intent, ICollisionWorld world)
    {
        Tick++;
        PreviousPosition = Position;
        PreviousFacing = Facing;
        ReadInput(intent);
        ChooseAnimation(WantedType(intent));
        Turn(intent);
        if (OnFloor) MoveOnGround(world);
        Shape = ShapeFor(Animation.Heights[PoseFrame]);
        Velocity = new Vector2(Position.X - PreviousPosition.X, Position.Z - PreviousPosition.Z);
        Frame++;
    }

    private void ReadInput(MovementIntent intent)
    {
        bool moving = intent.Moving;
        // R-Sprint: a direction released and pressed again quickly while standing or running starts a dash.
        var group = Group(State);
        if (moving && !_wasMoving && Tick - _moveReleasedTick <= Settings.SprintTapTicks
            && group is StateGroup.Standing or StateGroup.RunStart or StateGroup.Running)
            _sprintLatched = true;
        if (!moving && _wasMoving)
        {
            _moveReleasedTick = Tick;
            _sprintLatched = false;
        }
        if (intent.Walk) _sprintLatched = false;
        _wasMoving = moving;
        Varient = (intent.Sprint || _sprintLatched) && moving && !intent.Walk ? AnimationVarient.Sprint : AnimationVarient.None;
    }

    /// <summary>
    /// A wanted type. Passive requests (nothing pressed: Stand, the crouch idle, Fly) only choose what follows an animation
    /// that has ended; active ones may interrupt (R-Passive).
    /// </summary>
    private readonly record struct Request(AnimationType Type, bool Passive = false)
    {
        public static implicit operator Request(AnimationType type) => new(type);
    }

    /// <summary>R-Input (movement.md §3.5): the type the input asks for in the current state.</summary>
    private Request WantedType(MovementIntent intent)
    {
        bool move = intent.Moving;
        switch (Group(State))
        {
            case StateGroup.Standing:
                if (!move) return new Request(T.Stand, Passive: true);
                return TurnInPlace(intent, T.StandingTurnLeft, T.StandingTurnRight) ?? (intent.Walk ? T.WalkStart : T.RunStart);
            case StateGroup.RunStart:
                return move ? T.Run : T.OneStepStop;
            case StateGroup.Running:
                if (!move) return T.RunStop;
                return intent.Walk ? T.Walk : T.Run;
            case StateGroup.Walking:
                if (!move) return T.WalkStop;
                return intent.Walk ? T.Walk : T.Run;
            default:
                return new Request(T.Stand, Passive: true);
        }
    }

    /// <summary>R-Turn: the turn-in-place type while the wanted direction is far off, null once she can set off.</summary>
    private AnimationType? TurnInPlace(MovementIntent intent, AnimationType left, AnimationType right)
    {
        float diff = Degrees(AngleTo(intent.Direction));
        bool turning = Animation.Type == left || Animation.Type == right;
        if (MathF.Abs(diff) > Settings.TurnInPlaceAngle || (turning && MathF.Abs(diff) > Settings.StartAngle))
            return diff > 0 ? left : right;
        return null;
    }

    /// <summary>R-Interrupt (movement.md §3.2).</summary>
    private void ChooseAnimation(Request wanted)
    {
        if (Frame >= Animation.FrameCount)
        {
            var settle = SettleType(State);
            var next = Moves.Choose(State, wanted.Type, Varient, _random) ?? IgnoringState(wanted.Type)
                       ?? Moves.Choose(State, settle, Varient, _random) ?? IgnoringState(settle);
            Start(next ?? new MoveChoice(Animation, null, false));
            return;
        }

        if (wanted.Passive || wanted.Type == Animation.Type) return;
        var candidate = Moves.Choose(State, wanted.Type, Varient, _random);
        if (candidate is not null && (!Animation.IsAtomicAt(Frame) || candidate.ReplaceAtomic)) Start(candidate);
    }

    /// <summary>R-Hole-Type: only the settle types fall back to an entry of the type from another state.</summary>
    private MoveChoice? IgnoringState(AnimationType type) =>
        type is T.Stand or T.Crouch ? Moves.ChooseIgnoringState(type, Varient, _random) : null;

    private void Start(MoveChoice choice)
    {
        BlendLength = MovementSet.BlendLength(choice, Animation);
        _blendFromVelocity = _lastVelocity;
        Animation = choice.Animation;
        Frame = 0;
        Transitions++;
    }

    /// <summary>
    /// R-Turn: facing follows the input during locomotion and idles (not during jumps, landings, rolls, slides or a
    /// slide's follow-ups, and not in the air), at the standing rate while turning in place.
    /// </summary>
    private void Turn(MovementIntent intent)
    {
        if (!OnFloor || !intent.Moving || !Steers(Animation)) return;
        bool inPlace = Animation.Type is T.Stand or T.StandingTurnLeft or T.StandingTurnRight or T.Crouch
            or T.CrouchTurnLeft or T.CrouchTurnRight;
        float rate = Radians(inPlace ? Settings.TurnRateStanding : Settings.TurnRateMoving);
        Facing = Wrap(Facing + Math.Clamp(AngleTo(intent.Direction), -rate, rate));
    }

    private static readonly HashSet<AnimationType> SteeringTypes = new()
    {
        T.Stand, T.StandingTurnLeft, T.StandingTurnRight, T.RunStart, T.Run, T.RunStop, T.OneStepStop,
        T.WalkStart, T.Walk, T.WalkStop, T.Crouch, T.CrouchRun, T.CrouchWalk, T.CrouchTurnLeft, T.CrouchTurnRight,
    };

    private static bool Steers(MoveAnimation a) => SteeringTypes.Contains(a.Type) && a.FromState != S.RunSlide;

    private void MoveOnGround(ICollisionWorld world)
    {
        var v = Animation.Velocities[PoseFrame];
        if (Frame < BlendLength) v = Vector2.Lerp(_blendFromVelocity, v, (Frame + 1) / (float)BlendLength);   // R-Blend
        _lastVelocity = v;
        var step = Rotate(v * Settings.BodyScale);
        var moved = world.Move(Position, new Vector3(step.X, 0, step.Y), Shape);
        if (world.FindFloor(moved.Position, Settings.StepUp, Settings.StepDown) is { } floorY)
        {
            Position = moved.Position with { Y = floorY };
            return;
        }
        Position = moved.Position;
        OnFloor = false;   // walked off a ledge: falling comes with the air rules
    }

    private CharacterShape ShapeFor(float pelvisHeight)
    {
        float bottom = Settings.StepUp, radius = Settings.Radius;
        float top = MathF.Max(bottom + 2 * radius, Settings.HeightPerPelvis * pelvisHeight * Settings.BodyScale);
        return new CharacterShape(radius, bottom, top);
    }

    /// <summary>A character-frame vector (x left, y forward) in world x, z.</summary>
    private Vector2 Rotate(Vector2 local)
    {
        float sin = MathF.Sin(Facing), cos = MathF.Cos(Facing);
        return new Vector2(local.X * cos + local.Y * sin, -local.X * sin + local.Y * cos);
    }

    /// <summary>Signed angle from the facing to a world direction, radians in (−π, π]; positive turns left.</summary>
    private float AngleTo(Vector2 direction) => Wrap(MathF.Atan2(direction.X, direction.Y) - Facing);

    private static float Wrap(float radians)
    {
        while (radians > MathF.PI) radians -= 2 * MathF.PI;
        while (radians <= -MathF.PI) radians += 2 * MathF.PI;
        return radians;
    }

    private static float Radians(float degrees) => degrees * MathF.PI / 180f;
    private static float Degrees(float radians) => radians * 180f / MathF.PI;

    private static AnimationType SettleType(AnimationState state) => Group(state) switch
    {
        StateGroup.Crouched or StateGroup.CrouchMoving => T.Crouch,
        StateGroup.Air => T.Fly,
        _ => T.Stand,
    };

    private enum StateGroup { Other, Standing, RunStart, Running, Walking, Crouched, CrouchMoving, RunSlide, Air }

    private static StateGroup Group(AnimationState state) => state switch
    {
        S.Standing => StateGroup.Standing,
        S.RunStart => StateGroup.RunStart,
        S.RunningLeftDown or S.RunningRightDown => StateGroup.Running,
        S.WalkingLeftDown or S.WalkingRightDown => StateGroup.Walking,
        S.Crouch or S.CrouchStart => StateGroup.Crouched,
        S.CrouchWalk or S.CrouchRunLeft or S.CrouchRunRight => StateGroup.CrouchMoving,
        S.RunSlide => StateGroup.RunSlide,
        >= S.Flying and <= S.FallingRight => StateGroup.Air,
        _ => StateGroup.Other,
    };
}
```

- [ ] **Step 5: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~Simulation"`
Expected: PASS (MovementSetTests 11, ControllerCoreTests 13, GroundMovementTests 7).
Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test` and `dotnet build game/OniNextgen.Game.csproj`
Expected: all tests pass; `0 Error(s)`.

- [ ] **Step 6: Commit**

```bash
git add src/OniNextgen.Simulation tests/OniNextgen.Formats.Tests
git commit -m "Walk, turn toward the input (R-Turn) and sprint (R-Sprint)" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 4: Air: jump, fall, land, and the ONCC air constants

Jumping, falling and landing (movement.md §5, spec §8.8–8.9): the ONCC air block is read from 0x08–0x27 (`OnccAir`,
`AirPhysics`); a jump start plays on the ground and takes off at its end (R-Takeoff) with the jump velocity; the
vertical motion follows R-Air (`y += vy`, then gravity, the jetpack while jump is held for the first 20 air ticks, the
terminal speed); horizontal motion is momentum from the ground (R-Momentum: a running jump keeps the running speed and
ignores the start animation's own root motion; a standing jump takes the start's last velocity), plus the Fly
animation's drift, with no air control and frozen facing. Walking off a ledge falls (R-Ledge, forced through atomic
ranges); landing chooses Land, LandForward (a direction held) or LandHard after a drop of more than 45 units, and a fall
that long flails first (R-Hard). Jump presses are buffered for 8 ticks (R-Buffer); a jump from a walk step is not served
(R-Hole-Ignore).

**Files:**
- Create: `src/OniNextgen.Simulation/AirPhysics.cs`
- Modify (replace): `src/OniNextgen.Formats/Templates/Oncc.cs` (adds `OnccAir` and `Oncc.ReadAir`), `src/OniNextgen.Simulation/ControllerSettings.cs`, `src/OniNextgen.Simulation/CharacterController.cs`
- Test: `tests/OniNextgen.Formats.Tests/Simulation/AirMovementTests.cs`

**Interfaces:**
- Consumes: Task 3's controller; `SyntheticCharacters.ClassPayload(int bodySet, int textures, int collection, float minSize, float maxSize)` and `PayloadWriter` (milestone 2 test support).
- Produces:
  - `sealed record OnccAir(float FallGravity, float JumpGravity, float JumpStartVelocity, float MaxVelocity, float JetpackAcceleration, ushort FramesFallGravity, ushort JetpackTimer, float MaxNoDamageFallingHeight, float MaxDamageFallingHeight)`; `static OnccAir Oncc.ReadAir(InstanceRef instance)`.
  - `sealed record AirPhysics(float Gravity, float JumpVelocity, float MaxFallSpeed, float JetpackAcceleration, int JetpackTicks, float SafeFallHeight, float LethalFallHeight)` with `static AirPhysics Konoko` (0.06, 1.1, −4, 0.03, 20, 45, 135) and `static AirPhysics From(OnccAir air)`.
  - `ControllerSettings` gains `InputBufferTicks` (8) and `AirPhysics Air` (`AirPhysics.Konoko`).
  - `CharacterController` gains `float VerticalVelocity`, `Vector2 Momentum`, `float ApexY`, `float LastFallHeight`. `PlaceOnFloor` without a floor now leaves her falling.

- [ ] **Step 1: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Simulation/AirMovementTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;

namespace OniNextgen.Formats.Tests.Simulation;

public class AirMovementTests
{
    private static ControllerDriver Konoko(ICollisionWorld? world = null, Vector3 position = default) =>
        new(MoveAnimations.Konoko(), world, position);

    private static readonly MovementIntent Jump = new(Vector2.Zero, Jump: true);

    [Fact]
    public void Oncc_air_block_is_read_from_0x08()
    {
        var payload = SyntheticCharacters.ClassPayload(1, 2, 3, 1, 1);
        var air = new PayloadWriter().At(0x08).Single(0.55f).Single(0.06f).Single(1.1f).Single(-4f).Single(0.03f)
            .UInt16(7).UInt16(20).Single(45f).Single(135f).ToArray();
        air.CopyTo(payload, 0);
        var b = new DatFileBuilder();
        b.Add("ONCC", "ONCCx", payload);
        var read = Oncc.ReadAir(new InstanceRef(InstanceFile.Parse("t.dat", b.Build()), 0));
        Assert.Equal(new OnccAir(0.55f, 0.06f, 1.1f, -4f, 0.03f, 7, 20, 45f, 135f), read);
        Assert.Equal(AirPhysics.Konoko, AirPhysics.From(read));
    }

    [Fact]
    public void A_standing_jump_takes_off_when_the_jump_start_ends()
    {
        var d = Konoko().Run(Jump, 1);
        Assert.Equal("KONOKOjump_start", d.Controller.Animation.ShortName);
        d.Idle(6);
        Assert.True(d.Controller.OnFloor);            // 7 frames of crouch-and-push on the ground
        d.Idle(1);
        Assert.False(d.Controller.OnFloor);
        Assert.Equal("KONOKOjump_idle", d.Controller.Animation.ShortName);
        Assert.Equal(8, d.Controller.BlendLength);    // Flying is jump_idle's own from state: the default blend
        Assert.Equal(MovementMode.Airborne, d.Controller.Mode);
    }

    [Fact]
    public void A_tapped_jump_rises_10_64_units_and_lasts_38_ticks()
    {
        var d = Konoko().Run(Jump, 1).Idle(6);
        float peak = 0;
        int air = d.RunUntil(MovementIntent.None, c =>
        {
            peak = MathF.Max(peak, c.Position.Y);
            return c.OnFloor;
        });
        Assert.Equal(10.64f, peak, 2);
        Assert.Equal(38, air);
    }

    [Fact]
    public void Holding_jump_adds_the_jetpack_for_20_ticks_and_rises_18_64_units()
    {
        var d = Konoko().Run(Jump, 7);
        float peak = 0;
        int air = d.RunUntil(Jump, c =>
        {
            peak = MathF.Max(peak, c.Position.Y);
            return c.OnFloor;
        });
        Assert.Equal(18.64f, peak, 2);
        Assert.Equal(54, air);
    }

    [Fact]
    public void Landing_without_input_plays_the_land_and_stands()
    {
        var d = Konoko().Run(Jump, 1).Idle(6);
        d.RunUntil(MovementIntent.None, c => c.OnFloor);
        d.Idle(1);
        Assert.Equal("KONOKOjump_land", d.Controller.Animation.ShortName);
        Assert.Equal(0, d.Controller.Position.Y);
        Assert.Equal(10.64f, d.Controller.LastFallHeight, 2);
        d.Idle(20);
        Assert.Equal(AnimationState.Standing, d.Controller.State);
    }

    [Fact]
    public void A_running_jump_keeps_the_running_speed_through_the_start_and_the_flight_and_lands_running()
    {
        var d = Konoko().Run(Move(North), 60);
        float speed = d.Controller.Velocity.Y;
        Assert.Equal(16.8f / 19, speed, 3);
        d.Run(Move(North, jump: true), 1);
        Assert.Equal("KONOKOjump_fw_start", d.Controller.Animation.ShortName);
        Assert.Equal(6, d.Controller.BlendLength);
        Assert.Equal(speed, d.Controller.Velocity.Y, 3);   // the start animation's own root motion is ignored
        float start = d.Controller.Position.Z;
        d.RunUntil(Move(North), c => c.OnFloor && c.Animation.Type != AnimationType.Jump);
        Assert.Equal(speed * (6 + 38), d.Controller.Position.Z - start, 2);   // 6 more start ticks, 38 in the air
        d.Run(Move(North), 1);
        Assert.Equal("KONOKOjump_fw_land_fw", d.Controller.Animation.ShortName);
        d.Run(Move(North), 17);
        Assert.StartsWith("KONOKOrun_", d.Controller.Animation.ShortName);
    }

    [Fact]
    public void A_jump_from_the_atomic_first_step_interrupts_it_through_the_replace_atomic_shortcut()
    {
        var d = Konoko().Run(Move(North), 3).Run(Move(North, jump: true), 1);
        Assert.Equal("KONOKOjump_fw_start", d.Controller.Animation.ShortName);
    }

    [Fact]
    public void A_jump_press_is_kept_for_8_ticks_but_not_longer()
    {
        // Pressed during the 20-tick atomic landing: 8 ticks before it ends the jump still comes, 9 ticks before it does not.
        ControllerDriver LandThenPress(int ticksBeforeEnd)
        {
            var d = Konoko().Run(Jump, 1).Idle(6);
            d.RunUntil(MovementIntent.None, c => c.OnFloor);
            d.Idle(1).Idle(20 - ticksBeforeEnd - 1).Run(Jump, 1).Idle(ticksBeforeEnd + 1);
            return d;
        }
        Assert.Contains("KONOKOjump_start", LandThenPress(7).Played.Skip(60));
        Assert.DoesNotContain("KONOKOjump_start", LandThenPress(9).Played.Skip(60));
        // A press while walking (no jump from a walk step, R-Hole-Ignore) is dropped.
        var walk = Konoko().Run(Move(North, walk: true), 30).Run(Move(North, walk: true, jump: true), 1).Run(Move(North, walk: true), 20);
        Assert.DoesNotContain(walk.Played, p => p.Contains("jump"));
    }

    [Fact]
    public void Walking_off_a_ledge_falls_with_the_running_speed_and_no_jetpack()
    {
        var ledge = new BoxCollisionWorld().Add(new Vector3(-50, -10, -50), new Vector3(50, 0, 30))
            .Add(new Vector3(-500, -40, -500), new Vector3(500, -30, 500));
        var d = Konoko(ledge).Run(Move(North, jump: false), 30);
        d.RunUntil(Move(North), c => !c.OnFloor);
        Assert.True(d.Controller.Position.Z > 30 - 1.5f);
        d.Run(Move(North), 1);
        Assert.Equal("KONOKOjump_idle", d.Controller.Animation.ShortName);
        Assert.Equal(0.884f, d.Controller.Momentum.Length(), 2);
        d.RunUntil(Move(North, jump: true), c => c.OnFloor);
        Assert.Equal(-30f, d.Controller.Position.Y);
        Assert.Equal(30, d.Controller.LastFallHeight, 2);   // holding jump after walking off adds nothing
    }

    [Fact]
    public void Losing_the_floor_during_an_atomic_walk_step_falls_at_once()
    {
        var ledge = new BoxCollisionWorld().Add(new Vector3(-50, -10, -50), new Vector3(50, 0, 6))
            .Add(new Vector3(-500, -40, -500), new Vector3(500, -30, 500));
        var d = Konoko(ledge).Run(Move(North, walk: true), 1);
        d.RunUntil(Move(North, walk: true), c => !c.OnFloor);
        Assert.True(d.Controller.Animation.IsAtomicAt(d.Controller.Frame - 1));   // still in an atomic walk animation
        d.Run(Move(North, walk: true), 1);
        Assert.Equal("KONOKOjump_idle", d.Controller.Animation.ShortName);           // forced through the atomic range
        Assert.False(d.Controller.OnFloor);
    }

    [Fact]
    public void Falling_with_no_floor_reaches_terminal_speed_flails_and_stays_finite()
    {
        var d = Konoko(new BoxCollisionWorld(), new Vector3(0, 0, 0));
        d.Idle(600);
        var c = d.Controller;
        Assert.False(c.OnFloor);
        Assert.Equal(-4f, c.VerticalVelocity);
        Assert.Equal("KONOKOjump_flail", c.Animation.ShortName);
        Assert.True(float.IsFinite(c.Position.Y) && c.Position.Y < -2000);
        Assert.Equal(MovementMode.Airborne, c.Mode);
    }

    [Fact]
    public void A_fall_of_more_than_45_units_flails_and_lands_hard()
    {
        var tower = new BoxCollisionWorld().Add(new Vector3(-20, -10, -20), new Vector3(20, 100, 20))
            .Add(new Vector3(-500, -10, -500), new Vector3(500, 0, 500));
        var d = Konoko(tower, new Vector3(0, 100, 0)).Run(Move(North), 30);
        d.RunUntil(Move(North), c => !c.OnFloor);
        d.RunUntil(MovementIntent.None, c => c.Animation.Type == AnimationType.FallingFlail);
        Assert.InRange(d.Controller.ApexY - d.Controller.Position.Y, 45, 50);
        d.RunUntil(MovementIntent.None, c => c.OnFloor);
        d.Idle(1);
        Assert.Equal("KONCOMjump_land_hd", d.Controller.Animation.ShortName);
        Assert.Equal(100, d.Controller.LastFallHeight, 1);
        d.Idle(27).Idle(1);
        Assert.Equal(6, d.Controller.BlendLength);            // the hard landing's end interpolation
    }

    [Fact]
    public void A_short_fall_lands_softly_and_moving_lands_into_the_run()
    {
        var step = new BoxCollisionWorld().Add(new Vector3(-50, -10, -50), new Vector3(50, 20, 30))
            .Add(new Vector3(-500, -10, -500), new Vector3(500, 0, 500));
        var d = Konoko(step, new Vector3(0, 20, 0)).Run(Move(North), 30);
        d.RunUntil(Move(North), c => !c.OnFloor);
        d.RunUntil(Move(North), c => c.OnFloor);
        d.Run(Move(North), 1);
        Assert.Equal("KONOKOjump_land_fw", d.Controller.Animation.ShortName);
    }

    [Fact]
    public void A_ceiling_stops_the_rise()
    {
        var low = BoxCollisionWorld.Flat().Add(new Vector3(-50, 22, -50), new Vector3(50, 30, 50));
        var d = Konoko(low).Run(Jump, 7);
        float peak = 0;
        d.RunUntil(Jump, c =>
        {
            peak = MathF.Max(peak, c.Position.Y);
            return c.OnFloor;
        });
        Assert.Equal(22 - 1.85f * 10.14f, peak, 2);   // the capsule top (1.85 × the Fly pelvis height) touches the ceiling
    }

    [Fact]
    public void Facing_is_frozen_in_the_air()
    {
        var d = Konoko().Run(Jump, 8);
        float facing = d.Controller.Facing;
        d.Run(Move(West, jump: true), 20);
        Assert.False(d.Controller.OnFloor);
        Assert.Equal(facing, d.Controller.Facing);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~AirMovementTests"`
Expected: the build FAILS with `error CS0117: 'Oncc' does not contain a definition for 'ReadAir'`, `CS0246` for
`OnccAir`, `CS0103` for `AirPhysics`, and `CS1061` for `VerticalVelocity`, `LastFallHeight`, `ApexY`, `Momentum`.

- [ ] **Step 3: Read the ONCC air block**

Replace `src/OniNextgen.Formats/Templates/Oncc.cs` with:
```csharp
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>
/// Character class: only the fields milestone 2 needs (docs/formats/characters.md, "Fields"). Link fields hold raw
/// links. <see cref="Raw"/> keeps the whole instance (8-byte header included) for the fields not decoded yet.
/// </summary>
public sealed record OnccRecord(int BodySet, int BodyTextures, float MinBodySize, float MaxBodySize, int Animations,
    int AimingScreens, byte[] Raw);

/// <summary>
/// The ONCC air block at 0x08–0x27 (docs/formats/movement.md §5.1): gravity and jump in units per tick (squared), fall
/// heights in units. FallGravity and FramesFallGravity are read for completeness; the engine barely uses them.
/// </summary>
public sealed record OnccAir(float FallGravity, float JumpGravity, float JumpStartVelocity, float MaxVelocity,
    float JetpackAcceleration, ushort FramesFallGravity, ushort JetpackTimer, float MaxNoDamageFallingHeight,
    float MaxDamageFallingHeight);

public static class Oncc
{
    public static readonly Tag Id = Tag.Parse("ONCC");

    /// <summary>The last real field ends here; most instances are 0xCA0 bytes with padding.</summary>
    public const int MinSize = 0xC98;

    public static OnccRecord Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        if (r.Size < MinSize) throw r.Error(0, $"instance is {r.Size} bytes, expected at least 0x{MinSize:X}");
        return new OnccRecord(
            BodySet: r.ReadInt32(0xC3C),
            BodyTextures: r.ReadInt32(0xC40),
            MinBodySize: r.ReadSingle(0xC60),
            MaxBodySize: r.ReadSingle(0xC64),
            Animations: r.ReadInt32(0xC88),
            AimingScreens: r.ReadInt32(0xC8C),
            Raw: instance.Data.ToArray());
    }

    public static OnccAir ReadAir(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        if (r.Size < MinSize) throw r.Error(0, $"instance is {r.Size} bytes, expected at least 0x{MinSize:X}");
        return new OnccAir(r.ReadSingle(0x08), r.ReadSingle(0x0C), r.ReadSingle(0x10), r.ReadSingle(0x14),
            r.ReadSingle(0x18), r.ReadUInt16(0x1C), r.ReadUInt16(0x1E), r.ReadSingle(0x20), r.ReadSingle(0x24));
    }
}
```

`src/OniNextgen.Simulation/AirPhysics.cs`:
```csharp
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// A class's air constants from its ONCC (docs/formats/movement.md §5.1), in Oni units and ticks. Defaults are
/// Konoko's (AE = vanilla).
/// </summary>
public sealed record AirPhysics(float Gravity, float JumpVelocity, float MaxFallSpeed, float JetpackAcceleration,
    int JetpackTicks, float SafeFallHeight, float LethalFallHeight)
{
    public static readonly AirPhysics Konoko = new(0.06f, 1.1f, -4f, 0.03f, 20, 45f, 135f);

    public static AirPhysics From(OnccAir air) => new(air.JumpGravity, air.JumpStartVelocity, air.MaxVelocity,
        air.JetpackAcceleration, air.JetpackTimer, air.MaxNoDamageFallingHeight, air.MaxDamageFallingHeight);
}
```

- [ ] **Step 4: Add the air rules to the controller**

Replace `src/OniNextgen.Simulation/ControllerSettings.cs` with:
```csharp
namespace OniNextgen.Simulation;

/// <summary>Tunable constants of the controller, in Oni units and ticks (60 per second). Rule names refer to docs/formats/movement.md.</summary>
public sealed record ControllerSettings
{
    /// <summary>Capsule radius (spec §8.5: about 3–4 units, tuned by feel).</summary>
    public float Radius { get; init; } = 3.5f;

    /// <summary>Floors up to this far above the feet are stepped onto; the capsule floats this high (spec §8.2: about 4).</summary>
    public float StepUp { get; init; } = 4f;

    /// <summary>Floors up to this far below the feet keep the character on the ground; farther down she falls.</summary>
    public float StepDown { get; init; } = 4f;

    /// <summary>R-Capsule: capsule top = this × the current pelvis height (Konoko: 17.1 tall at pelvis 9.32).</summary>
    public float HeightPerPelvis { get; init; } = 1.85f;

    /// <summary>R-Turn: degrees per tick while moving (720°/s) and while turning in place (540°/s).</summary>
    public float TurnRateMoving { get; init; } = 12f;
    public float TurnRateStanding { get; init; } = 9f;

    /// <summary>R-Turn: from standing, a turn of more than this plays the turn-in-place animation first…</summary>
    public float TurnInPlaceAngle { get; init; } = 100f;

    /// <summary>…until the facing is within this of the wanted direction.</summary>
    public float StartAngle { get; init; } = 30f;

    /// <summary>R-Buffer: a jump or crouch press stays wanted for this many ticks.</summary>
    public int InputBufferTicks { get; init; } = 8;

    /// <summary>R-Sprint: releasing and pressing a direction again within this many ticks starts a sprint.</summary>
    public int SprintTapTicks { get; init; } = 15;

    /// <summary>The class's body size (midpoint of its ONCC range); scales root motion and pelvis heights.</summary>
    public float BodyScale { get; init; } = 1f;

    /// <summary>R-Random: seed of the per-character random choice among equal candidates.</summary>
    public int Seed { get; init; } = 1;

    public AirPhysics Air { get; init; } = AirPhysics.Konoko;
}
```

Replace `src/OniNextgen.Simulation/CharacterController.cs` with (new: the jump buffer in `ReadInput`, jumps and the air
group in `WantedType`, forced requests in `ChooseAnimation`, R-Momentum in `Start`, `TakeOffIfReady`, `LeaveGround`,
the ledge in `MoveOnGround`, `MoveInAir`, `Land`, and the air properties):
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Simulation;

/// <summary>What the character is doing, for the overlay and the camera (spec §3.1).</summary>
public enum MovementMode { Standing, Moving, Airborne, Crouching, Sliding }

/// <summary>
/// One character's movement (spec §3.1, docs/formats/movement.md). <see cref="Step"/> advances exactly one 60 Hz tick:
/// read the input, choose the next animation (state/type lookup, R-Interrupt), turn toward the input (R-Turn), and move
/// by root motion or air physics through the collision world, keeping the feet on the floor. Positions are the feet
/// (floor point) in Oni units; facing is radians about +Y with forward = (sin, 0, cos).
/// </summary>
public sealed class CharacterController
{
    private readonly Random _random;
    private AnimationType? _forced;
    private Vector2 _lastVelocity;
    private Vector2 _blendFromVelocity;
    private int _jumpBuffer;
    private bool _jumpWasHeld, _wasMoving;
    private int _moveReleasedTick = int.MinValue / 2;
    private bool _sprintLatched;
    private bool _carryMomentum;
    private bool _jetpack;
    private int _airTicks;

    public CharacterController(MovementSet moves, Vector3 position, float facing, ControllerSettings? settings = null)
    {
        Moves = moves;
        Settings = settings ?? new ControllerSettings();
        _random = new Random(Settings.Seed);
        var idle = moves.Choose(S.Standing, T.Stand, AnimationVarient.None, _random)
                   ?? throw new ArgumentException("the movement set has no standing idle (Standing, Stand)", nameof(moves));
        Animation = idle.Animation;
        Position = PreviousPosition = position;
        Facing = PreviousFacing = facing;
        Shape = ShapeFor(Animation.Heights[0]);
    }

    public MovementSet Moves { get; }
    public ControllerSettings Settings { get; }

    public Vector3 Position { get; private set; }
    public float Facing { get; private set; }

    /// <summary>Position and facing before the last tick, for render interpolation.</summary>
    public Vector3 PreviousPosition { get; private set; }
    public float PreviousFacing { get; private set; }

    public MoveAnimation Animation { get; private set; }

    /// <summary>Ticks played of the current animation (0 right after it starts; equals FrameCount when it has ended).</summary>
    public int Frame { get; private set; }

    /// <summary>The animation frame shown after the last tick.</summary>
    public int PoseFrame => Math.Min(Frame, Animation.FrameCount - 1);

    public bool OnFloor { get; private set; } = true;
    public float VerticalVelocity { get; private set; }

    /// <summary>Horizontal velocity carried through the air (world x, z per tick; R-Momentum).</summary>
    public Vector2 Momentum { get; private set; }

    /// <summary>The highest feet height since leaving the ground (R-Hard).</summary>
    public float ApexY { get; private set; }

    /// <summary>Height of the last fall, apex to floor (for the hard-landing check and the walk checks).</summary>
    public float LastFallHeight { get; private set; }

    public int Tick { get; private set; }

    /// <summary>Counts animation starts; a change tells the renderer to capture the pose for blending (R-Blend).</summary>
    public int Transitions { get; private set; }

    /// <summary>Blend length of the current animation's start, in ticks (R-Blend).</summary>
    public int BlendLength { get; private set; }

    public AnimationVarient Varient { get; private set; }
    public CharacterShape Shape { get; private set; }

    /// <summary>The last tick's horizontal move (world x, z per tick).</summary>
    public Vector2 Velocity { get; private set; }

    /// <summary>The lookup state: the current animation's to state, also mid-animation (R-ToState).</summary>
    public AnimationState State => Animation.ToState;

    public Vector3 Forward => new(MathF.Sin(Facing), 0, MathF.Cos(Facing));

    public MovementMode Mode
    {
        get
        {
            if (!OnFloor) return MovementMode.Airborne;
            if (Animation.Type == T.CrouchForward || State == S.RunSlide || Animation.FromState == S.RunSlide)
                return MovementMode.Sliding;
            return Group(State) switch
            {
                StateGroup.Crouched or StateGroup.CrouchMoving => MovementMode.Crouching,
                StateGroup.RunStart or StateGroup.Running or StateGroup.Walking => MovementMode.Moving,
                StateGroup.Air => MovementMode.Airborne,
                _ => MovementMode.Standing,
            };
        }
    }

    /// <summary>Puts the feet on the floor within <paramref name="below"/> (or the step-up height above); false leaves her airborne.</summary>
    public bool PlaceOnFloor(ICollisionWorld world, float below)
    {
        if (world.FindFloor(Position, Settings.StepUp, below) is { } y)
        {
            Position = PreviousPosition = Position with { Y = y };
            OnFloor = true;
            return true;
        }
        LeaveGround();
        _forced = T.Fly;
        return false;
    }

    /// <summary>Advances one 60 Hz tick. Deterministic: the same intents and world give the same result.</summary>
    public void Step(MovementIntent intent, ICollisionWorld world)
    {
        Tick++;
        PreviousPosition = Position;
        PreviousFacing = Facing;
        ReadInput(intent);
        TakeOffIfReady();
        ChooseAnimation(WantedType(intent));
        Turn(intent);
        if (OnFloor) MoveOnGround(world);
        else MoveInAir(world, intent);
        Shape = ShapeFor(Animation.Heights[PoseFrame]);
        Velocity = new Vector2(Position.X - PreviousPosition.X, Position.Z - PreviousPosition.Z);
        Frame++;
    }

    private void ReadInput(MovementIntent intent)
    {
        bool moving = intent.Moving;
        bool jumpPressed = intent.Jump && !_jumpWasHeld;
        _jumpWasHeld = intent.Jump;
        _jumpBuffer = jumpPressed ? Settings.InputBufferTicks : Math.Max(0, _jumpBuffer - 1);

        // R-Sprint: a direction released and pressed again quickly while standing or running starts a dash.
        var group = Group(State);
        if (moving && !_wasMoving && Tick - _moveReleasedTick <= Settings.SprintTapTicks
            && group is StateGroup.Standing or StateGroup.RunStart or StateGroup.Running)
            _sprintLatched = true;
        if (!moving && _wasMoving)
        {
            _moveReleasedTick = Tick;
            _sprintLatched = false;
        }
        if (intent.Walk) _sprintLatched = false;
        _wasMoving = moving;
        Varient = (intent.Sprint || _sprintLatched) && moving && !intent.Walk ? AnimationVarient.Sprint : AnimationVarient.None;
    }

    /// <summary>
    /// A wanted type. Passive requests (nothing pressed: Stand, the crouch idle, Fly) only choose what follows an animation
    /// that has ended; active ones may interrupt (R-Passive).
    /// </summary>
    private readonly record struct Request(AnimationType Type, bool Passive = false)
    {
        public static implicit operator Request(AnimationType type) => new(type);
    }

    /// <summary>R-Input (movement.md §3.5): the type the input asks for in the current state.</summary>
    private Request WantedType(MovementIntent intent)
    {
        bool move = intent.Moving;
        bool jump = _jumpBuffer > 0;
        if (!OnFloor)
            return VerticalVelocity < 0 && ApexY - Position.Y > Settings.Air.SafeFallHeight
                ? T.FallingFlail
                : new Request(T.Fly, Passive: true);
        switch (Group(State))
        {
            case StateGroup.Standing:
                if (jump) return T.Jump;
                if (!move) return new Request(T.Stand, Passive: true);
                return TurnInPlace(intent, T.StandingTurnLeft, T.StandingTurnRight) ?? (intent.Walk ? T.WalkStart : T.RunStart);
            case StateGroup.RunStart:
                if (jump) return T.Jump;
                return move ? T.Run : T.OneStepStop;
            case StateGroup.Running:
                if (jump) return T.Jump;
                if (!move) return T.RunStop;
                return intent.Walk ? T.Walk : T.Run;
            case StateGroup.Walking:
                if (!move) return T.WalkStop;   // jump is not served from a walk step (R-Hole-Ignore)
                return intent.Walk ? T.Walk : T.Run;
            case StateGroup.Air:
                return new Request(Animation.Type, Passive: true);   // a jump start on the ground: take-off follows at its end
            default:
                return new Request(T.Stand, Passive: true);
        }
    }

    /// <summary>R-Turn: the turn-in-place type while the wanted direction is far off, null once she can set off.</summary>
    private AnimationType? TurnInPlace(MovementIntent intent, AnimationType left, AnimationType right)
    {
        float diff = Degrees(AngleTo(intent.Direction));
        bool turning = Animation.Type == left || Animation.Type == right;
        if (MathF.Abs(diff) > Settings.TurnInPlaceAngle || (turning && MathF.Abs(diff) > Settings.StartAngle))
            return diff > 0 ? left : right;
        return null;
    }

    /// <summary>R-Interrupt (movement.md §3.2).</summary>
    private void ChooseAnimation(Request wanted)
    {
        if (_forced is { } forced)
        {
            _forced = null;
            var choice = Moves.Choose(State, forced, Varient, _random)
                         ?? (forced is T.LandHard or T.LandForward ? Moves.Choose(State, T.Land, Varient, _random) : null);
            if (choice is not null)
            {
                Start(choice);
                return;
            }
        }

        if (Frame >= Animation.FrameCount)
        {
            var settle = SettleType(State);
            var next = Moves.Choose(State, wanted.Type, Varient, _random) ?? IgnoringState(wanted.Type)
                       ?? Moves.Choose(State, settle, Varient, _random) ?? IgnoringState(settle);
            Start(next ?? new MoveChoice(Animation, null, false));
            return;
        }

        if (wanted.Passive || wanted.Type == Animation.Type) return;
        var candidate = Moves.Choose(State, wanted.Type, Varient, _random);
        if (candidate is not null && (!Animation.IsAtomicAt(Frame) || candidate.ReplaceAtomic)) Start(candidate);
    }

    /// <summary>R-Hole-Type: only the settle types fall back to an entry of the type from another state.</summary>
    private MoveChoice? IgnoringState(AnimationType type) =>
        type is T.Stand or T.Crouch ? Moves.ChooseIgnoringState(type, Varient, _random) : null;

    private void Start(MoveChoice choice)
    {
        var type = choice.Animation.Type;
        if (type == T.Jump)
        {
            _jumpBuffer = 0;
            // R-Momentum: from a moving state the running speed carries through the jump; from standing the start plays.
            _carryMomentum = Group(State) != StateGroup.Standing;
            Momentum = _carryMomentum ? Rotate(_lastVelocity) : Vector2.Zero;
        }
        BlendLength = MovementSet.BlendLength(choice, Animation);
        _blendFromVelocity = _lastVelocity;
        Animation = choice.Animation;
        Frame = 0;
        Transitions++;
    }

    /// <summary>R-Takeoff: when a jump start ends on the ground, she leaves it with the jump velocity.</summary>
    private void TakeOffIfReady()
    {
        if (!OnFloor || Frame < Animation.FrameCount || Group(State) != StateGroup.Air) return;
        if (!_carryMomentum) Momentum = Rotate(Animation.Velocities[^1] * Settings.BodyScale);
        LeaveGround();
        VerticalVelocity = Settings.Air.JumpVelocity;
        _jetpack = true;
    }

    private void LeaveGround()
    {
        OnFloor = false;
        ApexY = Position.Y;
        VerticalVelocity = 0;
        _airTicks = 0;
        _jetpack = false;
    }

    /// <summary>
    /// R-Turn: facing follows the input during locomotion and idles (not during jumps, landings, rolls, slides or a
    /// slide's follow-ups, and not in the air), at the standing rate while turning in place.
    /// </summary>
    private void Turn(MovementIntent intent)
    {
        if (!OnFloor || !intent.Moving || !Steers(Animation)) return;
        bool inPlace = Animation.Type is T.Stand or T.StandingTurnLeft or T.StandingTurnRight or T.Crouch
            or T.CrouchTurnLeft or T.CrouchTurnRight;
        float rate = Radians(inPlace ? Settings.TurnRateStanding : Settings.TurnRateMoving);
        Facing = Wrap(Facing + Math.Clamp(AngleTo(intent.Direction), -rate, rate));
    }

    private static readonly HashSet<AnimationType> SteeringTypes = new()
    {
        T.Stand, T.StandingTurnLeft, T.StandingTurnRight, T.RunStart, T.Run, T.RunStop, T.OneStepStop,
        T.WalkStart, T.Walk, T.WalkStop, T.Crouch, T.CrouchRun, T.CrouchWalk, T.CrouchTurnLeft, T.CrouchTurnRight,
    };

    private static bool Steers(MoveAnimation a) => SteeringTypes.Contains(a.Type) && a.FromState != S.RunSlide;

    private void MoveOnGround(ICollisionWorld world)
    {
        var v = Animation.Velocities[PoseFrame];
        if (Frame < BlendLength) v = Vector2.Lerp(_blendFromVelocity, v, (Frame + 1) / (float)BlendLength);   // R-Blend
        _lastVelocity = v;
        var step = _carryMomentum && Animation.Type == T.Jump ? Momentum : Rotate(v * Settings.BodyScale);
        var moved = world.Move(Position, new Vector3(step.X, 0, step.Y), Shape);
        if (world.FindFloor(moved.Position, Settings.StepUp, Settings.StepDown) is { } floorY)
        {
            Position = moved.Position with { Y = floorY };
            return;
        }
        // Walked off a ledge (movement.md §5.2.5): fall with the current speed; the Fly request interrupts anything.
        Position = moved.Position;
        Momentum = step;
        _carryMomentum = false;
        LeaveGround();
        _forced = T.Fly;
    }

    private void MoveInAir(ICollisionWorld world, MovementIntent intent)
    {
        // R-Air: y += vy, then vy += −gravity (+ jetpack while jump is held early in a jump), clamped to the fall speed.
        var air = Settings.Air;
        var drift = Rotate(Animation.Velocities[PoseFrame] * Settings.BodyScale);
        var step = Momentum + drift;
        float vy = VerticalVelocity, startY = Position.Y;
        var moved = world.Move(Position, new Vector3(step.X, vy, step.Y), Shape);
        Position = moved.Position;
        _lastVelocity = Vector2.Zero;
        if (moved.HitCeiling && vy > 0) vy = 0;
        ApexY = MathF.Max(ApexY, Position.Y);
        bool jetpack = _jetpack && intent.Jump && _airTicks < air.JetpackTicks;
        VerticalVelocity = MathF.Max(vy - air.Gravity + (jetpack ? air.JetpackAcceleration : 0), air.MaxFallSpeed);
        _airTicks++;
        if (vy > 0) return;
        // Landing: a floor between where the feet were and where they are now.
        if (world.FindFloor(Position, startY - Position.Y, 0) is { } floorY) Land(floorY, intent);
    }

    /// <summary>R-Land and R-Hard (movement.md §5.3–5.4).</summary>
    private void Land(float floorY, MovementIntent intent)
    {
        LastFallHeight = ApexY - floorY;
        Position = Position with { Y = floorY };
        OnFloor = true;
        VerticalVelocity = 0;
        Momentum = Vector2.Zero;
        _carryMomentum = false;
        _sprintLatched = false;
        _forced = LastFallHeight > Settings.Air.SafeFallHeight ? T.LandHard : intent.Moving ? T.LandForward : T.Land;
    }

    private CharacterShape ShapeFor(float pelvisHeight)
    {
        float bottom = Settings.StepUp, radius = Settings.Radius;
        float top = MathF.Max(bottom + 2 * radius, Settings.HeightPerPelvis * pelvisHeight * Settings.BodyScale);
        return new CharacterShape(radius, bottom, top);
    }

    /// <summary>A character-frame vector (x left, y forward) in world x, z.</summary>
    private Vector2 Rotate(Vector2 local)
    {
        float sin = MathF.Sin(Facing), cos = MathF.Cos(Facing);
        return new Vector2(local.X * cos + local.Y * sin, -local.X * sin + local.Y * cos);
    }

    /// <summary>Signed angle from the facing to a world direction, radians in (−π, π]; positive turns left.</summary>
    private float AngleTo(Vector2 direction) => Wrap(MathF.Atan2(direction.X, direction.Y) - Facing);

    private static float Wrap(float radians)
    {
        while (radians > MathF.PI) radians -= 2 * MathF.PI;
        while (radians <= -MathF.PI) radians += 2 * MathF.PI;
        return radians;
    }

    private static float Radians(float degrees) => degrees * MathF.PI / 180f;
    private static float Degrees(float radians) => radians * 180f / MathF.PI;

    private static AnimationType SettleType(AnimationState state) => Group(state) switch
    {
        StateGroup.Crouched or StateGroup.CrouchMoving => T.Crouch,
        StateGroup.Air => T.Fly,
        _ => T.Stand,
    };

    private enum StateGroup { Other, Standing, RunStart, Running, Walking, Crouched, CrouchMoving, RunSlide, Air }

    private static StateGroup Group(AnimationState state) => state switch
    {
        S.Standing => StateGroup.Standing,
        S.RunStart => StateGroup.RunStart,
        S.RunningLeftDown or S.RunningRightDown => StateGroup.Running,
        S.WalkingLeftDown or S.WalkingRightDown => StateGroup.Walking,
        S.Crouch or S.CrouchStart => StateGroup.Crouched,
        S.CrouchWalk or S.CrouchRunLeft or S.CrouchRunRight => StateGroup.CrouchMoving,
        S.RunSlide => StateGroup.RunSlide,
        >= S.Flying and <= S.FallingRight => StateGroup.Air,
        _ => StateGroup.Other,
    };
}
```

- [ ] **Step 5: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~Simulation"`
Expected: PASS (AirMovementTests 15, and the 31 tests of Tasks 1–3).
Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test` and `dotnet build game/OniNextgen.Game.csproj`
Expected: all tests pass; `0 Error(s)`.

- [ ] **Step 6: Commit**

```bash
git add src/OniNextgen.Formats/Templates/Oncc.cs src/OniNextgen.Simulation tests/OniNextgen.Formats.Tests
git commit -m "Jump, fall and land with the ONCC air constants (R-Takeoff, R-Air, R-Momentum, R-Hard)" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 5: Crouch, crouch-run, roll and slide; the capsule follows the pelvis

Crouching and the moves built on it (movement.md §6, spec §8.10–8.11): holding crouch goes down in two steps and loops
the crouch idle; releasing turns straight back up; crouch + move crouch-runs (with the walk modifier: crouch-walks,
R-Crouch); stopping a crouch-walk is the documented hole filled by R-Hole-Type; crouch **pressed** while running rolls
(Combat borrowed by R-Varient) and while sprinting slides, and the slide's follow-up is picked by the input (crouch,
move, nothing). The capsule's top follows the pelvis height and grows back only where it fits (R-Capsule, see Rulings).

**Files:**
- Modify (replace): `src/OniNextgen.Simulation/CharacterController.cs`
- Test: `tests/OniNextgen.Formats.Tests/Simulation/CrouchAndSlideTests.cs`

**Interfaces:**
- Consumes: Task 4's controller; `ICollisionWorld.Fits`.
- Produces: no new public members. `CharacterController.Mode` reports `Crouching` and `Sliding`; `Shape.Top` shrinks with the pelvis.

- [ ] **Step 1: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Simulation/CrouchAndSlideTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;

namespace OniNextgen.Formats.Tests.Simulation;

public class CrouchAndSlideTests
{
    private static ControllerDriver Konoko(ICollisionWorld? world = null) => new(MoveAnimations.Konoko(), world);

    private static readonly MovementIntent Crouch = new(Vector2.Zero, Crouch: true);

    [Fact]
    public void Holding_crouch_goes_down_in_two_steps_and_loops_the_crouch_idle()
    {
        var d = Konoko().Run(Crouch, 70);
        Assert.Equal(new[] { "KONOKOidle2croucha", "KONOKOidle2crouchb", "KONOKOcrouch_idle" }, d.Sequence().Take(3));
        Assert.Equal(6, d.Played.Count(p => p == "KONOKOidle2croucha"));
        Assert.Equal(MovementMode.Crouching, d.Controller.Mode);
        d.Run(Crouch, 49);
        Assert.Equal("KONOKOcrouch_idle", d.Controller.Animation.ShortName);
    }

    [Fact]
    public void Releasing_crouch_stands_up_and_releasing_half_way_down_turns_straight_back()
    {
        var down = Konoko().Run(Crouch, 30).Idle(13);
        Assert.Equal(new[] { "KONOKOcrouch2idleb", "KONOKOcrouch2idlea" }, down.Sequence().Skip(3).Take(2));
        Assert.Equal(AnimationState.Standing, down.Controller.State);

        var halfway = Konoko().Run(Crouch, 3).Idle(1);
        Assert.Equal("KONOKOcrouch2idlea", halfway.Controller.Animation.ShortName);   // from CrouchStart, not atomic
    }

    [Fact]
    public void Crouch_and_move_crouch_runs_and_the_walk_modifier_crouch_walks()
    {
        var run = Konoko().Run(Crouch, 20).Run(Move(North, crouch: true), 60);
        Assert.StartsWith("KONOKOcrouch_run_", run.Controller.Animation.ShortName);
        Assert.Equal(MovementMode.Crouching, run.Controller.Mode);
        Assert.True(run.Controller.Position.Z > 15);

        var walk = Konoko().Run(Crouch, 20).Run(Move(North, walk: true, crouch: true), 60);
        Assert.Equal("KONOKOcrouch_walk", walk.Controller.Animation.ShortName);
    }

    [Fact]
    public void Stopping_a_crouch_run_settles_into_the_crouch_idle_through_its_shortcut()
    {
        var d = Konoko().Run(Crouch, 20).Run(Move(North, crouch: true), 40).Run(Crouch, 1);
        Assert.Equal("KONOKOcrouch_idle", d.Controller.Animation.ShortName);
        Assert.Equal(12, d.Controller.BlendLength);
    }

    [Fact]
    public void Stopping_a_crouch_walk_is_a_hole_filled_by_the_crouch_idle_when_the_step_ends()
    {
        var d = Konoko().Run(Crouch, 20).Run(Move(North, walk: true, crouch: true), 30).Run(Crouch, 1);
        Assert.Equal("KONOKOcrouch_walk", d.Controller.Animation.ShortName);   // no (CrouchWalk, Crouch) entry: keep walking
        d.RunUntil(Crouch, c => c.Animation.ShortName != "KONOKOcrouch_walk");
        Assert.Equal("KONOKOcrouch_idle", d.Controller.Animation.ShortName);   // R-Hole-Type
        Assert.Equal(MovementSet.DefaultBlend, d.Controller.BlendLength);
    }

    [Fact]
    public void Releasing_crouch_while_crouch_running_runs_on()
    {
        var d = Konoko().Run(Crouch, 20).Run(Move(North, crouch: true), 40).Run(Move(North), 1);
        Assert.Equal("KONOKOrunstart", d.Controller.Animation.ShortName);
        Assert.Equal(8, d.Controller.BlendLength);
    }

    [Fact]
    public void Pressing_crouch_while_running_rolls_and_the_roll_keeps_its_line()
    {
        var d = Konoko().Run(Move(North), 60).Run(Move(North, crouch: true), 1);
        Assert.Equal("KONCOMcrouch_fw", d.Controller.Animation.ShortName);   // Combat borrowed (R-Varient)
        Assert.Equal(MovementMode.Sliding, d.Controller.Mode);
        float facing = d.Controller.Facing;
        d.Run(Move(West), 45);
        Assert.Equal(facing, d.Controller.Facing);                         // no steering during the roll
        d.Run(Move(West), 1);
        Assert.NotEqual("KONCOMcrouch_fw", d.Controller.Animation.ShortName);
    }

    [Fact]
    public void Holding_crouch_after_the_roll_crouch_runs()
    {
        var d = Konoko().Run(Move(North), 60).Run(Move(North, crouch: true), 80);
        Assert.Equal(new[] { "KONCOMcrouch_fw" }, d.Sequence().Where(n => n.Contains("crouch_fw")));
        Assert.StartsWith("KONOKOcrouch_run_", d.Controller.Animation.ShortName);
    }

    [Fact]
    public void Pressing_crouch_while_sprinting_slides_and_the_input_picks_the_follow_up()
    {
        static ControllerDriver Slide() =>
            Konoko().Run(Move(North, sprint: true), 80).Run(Move(North, sprint: true, crouch: true), 1);
        var d = Slide();
        Assert.Equal("KONOKOrun_slide", d.Controller.Animation.ShortName);
        float z = d.Controller.Position.Z;
        d.Idle(40);
        // 40 more slide ticks; ticks 2–5 still blend from the sprint speed (shortcut blend 6).
        float sprint = 20.9f / 16, slide = 38.3f / 41;
        Assert.Equal(40 * slide + (sprint - slide) * (4 + 3 + 2 + 1) / 6f, d.Controller.Position.Z - z, 2);

        Assert.Equal("KONOKOrun_slide_getup", Slide().Idle(41).Controller.Animation.ShortName);
        Assert.Equal("KONOKOrun_slide_crouch", Slide().Run(Crouch, 41).Controller.Animation.ShortName);
        Assert.Equal("KONOKOrun_slide_run", Slide().Run(Move(North), 41).Controller.Animation.ShortName);
    }

    [Fact]
    public void Jump_is_ignored_while_crouched_and_crouch_does_nothing_in_the_air()
    {
        var crouched = Konoko().Run(Crouch, 30).Run(new MovementIntent(Vector2.Zero, Jump: true, Crouch: true), 30);
        Assert.DoesNotContain(crouched.Played, p => p.Contains("jump"));
        Assert.Equal("KONOKOcrouch_idle", crouched.Controller.Animation.ShortName);

        var air = Konoko().Run(new MovementIntent(Vector2.Zero, Jump: true), 8).Run(new MovementIntent(Vector2.Zero, Crouch: true), 10);
        Assert.False(air.Controller.OnFloor);
        Assert.Equal("KONOKOjump_idle", air.Controller.Animation.ShortName);
        air.RunUntil(new MovementIntent(Vector2.Zero, Crouch: true), c => c.OnFloor);
        air.Run(new MovementIntent(Vector2.Zero, Crouch: true), 40);
        Assert.Equal(MovementMode.Crouching, air.Controller.Mode);   // after the landing, held crouch crouches
    }

    [Fact]
    public void The_capsule_shrinks_with_the_pelvis_and_grows_back_only_where_it_fits()
    {
        var d = Konoko().Run(Crouch, 20);
        Assert.Equal(4 + 2 * 3.5f, d.Controller.Shape.Top, 3);   // 1.85 × 5.04 is below the minimum capsule
        d.Idle(20);
        Assert.Equal(1.85f * 9.32f, d.Controller.Shape.Top, 3);

        // Crouch-run under a slab 12 units up, then let go of crouch: she stands, but the capsule stays low under the slab.
        var low = BoxCollisionWorld.Flat().Add(new Vector3(-50, 12, 30), new Vector3(50, 20, 200));
        var under = Konoko(low).Run(Crouch, 20).Run(Move(North, crouch: true), 200).Idle(30);
        Assert.True(under.Controller.Position.Z > 40);
        Assert.Equal(11, under.Controller.Shape.Top, 3);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~CrouchAndSlideTests"`
Expected: FAIL, 11 of 11.

- [ ] **Step 3: Add crouching, rolling and sliding to the controller**

Replace `src/OniNextgen.Simulation/CharacterController.cs` with (new: the crouch buffer in `ReadInput`; crouch, roll,
crouch-run and slide follow-ups in `WantedType`; buffer and sprint bookkeeping in `Start`; `UpdateShape` with the fit
check):
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Simulation;

/// <summary>What the character is doing, for the overlay and the camera (spec §3.1).</summary>
public enum MovementMode { Standing, Moving, Airborne, Crouching, Sliding }

/// <summary>
/// One character's movement (spec §3.1, docs/formats/movement.md). <see cref="Step"/> advances exactly one 60 Hz tick:
/// read the input, choose the next animation (state/type lookup, R-Interrupt), turn toward the input (R-Turn), move by
/// root motion or air physics through the collision world, and update the capsule (R-Capsule). Positions are the feet
/// (floor point) in Oni units; facing is radians about +Y with forward = (sin, 0, cos).
/// </summary>
public sealed class CharacterController
{
    private readonly Random _random;
    private AnimationType? _forced;
    private Vector2 _lastVelocity;
    private Vector2 _blendFromVelocity;
    private int _jumpBuffer, _crouchBuffer;
    private bool _jumpWasHeld, _crouchWasHeld, _wasMoving;
    private int _moveReleasedTick = int.MinValue / 2;
    private bool _sprintLatched;
    private bool _carryMomentum;
    private bool _jetpack;
    private int _airTicks;

    public CharacterController(MovementSet moves, Vector3 position, float facing, ControllerSettings? settings = null)
    {
        Moves = moves;
        Settings = settings ?? new ControllerSettings();
        _random = new Random(Settings.Seed);
        var idle = moves.Choose(S.Standing, T.Stand, AnimationVarient.None, _random)
                   ?? throw new ArgumentException("the movement set has no standing idle (Standing, Stand)", nameof(moves));
        Animation = idle.Animation;
        Position = PreviousPosition = position;
        Facing = PreviousFacing = facing;
        Shape = ShapeFor(Animation.Heights[0]);
    }

    public MovementSet Moves { get; }
    public ControllerSettings Settings { get; }

    public Vector3 Position { get; private set; }
    public float Facing { get; private set; }

    /// <summary>Position and facing before the last tick, for render interpolation.</summary>
    public Vector3 PreviousPosition { get; private set; }
    public float PreviousFacing { get; private set; }

    public MoveAnimation Animation { get; private set; }

    /// <summary>Ticks played of the current animation (0 right after it starts; equals FrameCount when it has ended).</summary>
    public int Frame { get; private set; }

    /// <summary>The animation frame shown after the last tick.</summary>
    public int PoseFrame => Math.Min(Frame, Animation.FrameCount - 1);

    public bool OnFloor { get; private set; } = true;
    public float VerticalVelocity { get; private set; }

    /// <summary>Horizontal velocity carried through the air (world x, z per tick; R-Momentum).</summary>
    public Vector2 Momentum { get; private set; }

    /// <summary>The highest feet height since leaving the ground (R-Hard).</summary>
    public float ApexY { get; private set; }

    /// <summary>Height of the last fall, apex to floor (for the hard-landing check and the walk checks).</summary>
    public float LastFallHeight { get; private set; }

    public int Tick { get; private set; }

    /// <summary>Counts animation starts; a change tells the renderer to capture the pose for blending (R-Blend).</summary>
    public int Transitions { get; private set; }

    /// <summary>Blend length of the current animation's start, in ticks (R-Blend).</summary>
    public int BlendLength { get; private set; }

    public AnimationVarient Varient { get; private set; }
    public CharacterShape Shape { get; private set; }

    /// <summary>The last tick's horizontal move (world x, z per tick).</summary>
    public Vector2 Velocity { get; private set; }

    /// <summary>The lookup state: the current animation's to state, also mid-animation (R-ToState).</summary>
    public AnimationState State => Animation.ToState;

    public Vector3 Forward => new(MathF.Sin(Facing), 0, MathF.Cos(Facing));

    public MovementMode Mode
    {
        get
        {
            if (!OnFloor) return MovementMode.Airborne;
            if (Animation.Type == T.CrouchForward || State == S.RunSlide || Animation.FromState == S.RunSlide)
                return MovementMode.Sliding;
            return Group(State) switch
            {
                StateGroup.Crouched or StateGroup.CrouchMoving => MovementMode.Crouching,
                StateGroup.RunStart or StateGroup.Running or StateGroup.Walking => MovementMode.Moving,
                StateGroup.Air => MovementMode.Airborne,
                _ => MovementMode.Standing,
            };
        }
    }

    /// <summary>Puts the feet on the floor within <paramref name="below"/> (or the step-up height above); false leaves her airborne.</summary>
    public bool PlaceOnFloor(ICollisionWorld world, float below)
    {
        if (world.FindFloor(Position, Settings.StepUp, below) is { } y)
        {
            Position = PreviousPosition = Position with { Y = y };
            OnFloor = true;
            return true;
        }
        LeaveGround();
        _forced = T.Fly;
        return false;
    }

    /// <summary>Advances one 60 Hz tick. Deterministic: the same intents and world give the same result.</summary>
    public void Step(MovementIntent intent, ICollisionWorld world)
    {
        Tick++;
        PreviousPosition = Position;
        PreviousFacing = Facing;
        ReadInput(intent);
        TakeOffIfReady();
        ChooseAnimation(WantedType(intent));
        Turn(intent);
        if (OnFloor) MoveOnGround(world);
        else MoveInAir(world, intent);
        UpdateShape(world);
        Velocity = new Vector2(Position.X - PreviousPosition.X, Position.Z - PreviousPosition.Z);
        Frame++;
    }

    private void ReadInput(MovementIntent intent)
    {
        bool moving = intent.Moving;
        bool jumpPressed = intent.Jump && !_jumpWasHeld;
        bool crouchPressed = intent.Crouch && !_crouchWasHeld;
        _jumpWasHeld = intent.Jump;
        _crouchWasHeld = intent.Crouch;
        _jumpBuffer = jumpPressed ? Settings.InputBufferTicks : Math.Max(0, _jumpBuffer - 1);
        _crouchBuffer = crouchPressed ? Settings.InputBufferTicks : Math.Max(0, _crouchBuffer - 1);

        // R-Sprint: a direction released and pressed again quickly while standing or running starts a dash.
        var group = Group(State);
        if (moving && !_wasMoving && Tick - _moveReleasedTick <= Settings.SprintTapTicks
            && group is StateGroup.Standing or StateGroup.RunStart or StateGroup.Running)
            _sprintLatched = true;
        if (!moving && _wasMoving)
        {
            _moveReleasedTick = Tick;
            _sprintLatched = false;
        }
        if (intent.Walk) _sprintLatched = false;
        _wasMoving = moving;
        Varient = (intent.Sprint || _sprintLatched) && moving && !intent.Walk ? AnimationVarient.Sprint : AnimationVarient.None;
    }

    /// <summary>
    /// A wanted type. Passive requests (nothing pressed: Stand, the crouch idle, Fly) only choose what follows an animation
    /// that has ended; active ones may interrupt (R-Passive).
    /// </summary>
    private readonly record struct Request(AnimationType Type, bool Passive = false)
    {
        public static implicit operator Request(AnimationType type) => new(type);
    }

    /// <summary>R-Input (movement.md §3.5): the type the input asks for in the current state.</summary>
    private Request WantedType(MovementIntent intent)
    {
        bool move = intent.Moving;
        bool jump = _jumpBuffer > 0;
        bool crouchPressed = _crouchBuffer > 0;
        if (!OnFloor)
            return VerticalVelocity < 0 && ApexY - Position.Y > Settings.Air.SafeFallHeight
                ? T.FallingFlail
                : new Request(T.Fly, Passive: true);
        switch (Group(State))
        {
            case StateGroup.Standing:
                if (jump) return T.Jump;
                if (crouchPressed && move) return T.CrouchForward;
                if (intent.Crouch) return T.Crouch;
                if (!move) return new Request(T.Stand, Passive: true);
                return TurnInPlace(intent, T.StandingTurnLeft, T.StandingTurnRight) ?? (intent.Walk ? T.WalkStart : T.RunStart);
            case StateGroup.RunStart:
                if (jump) return T.Jump;
                if (crouchPressed) return T.CrouchForward;
                return move ? T.Run : T.OneStepStop;
            case StateGroup.Running:
                if (jump) return T.Jump;
                if (crouchPressed) return T.CrouchForward;
                if (!move) return T.RunStop;
                if (intent.Crouch) return T.CrouchRun;
                return intent.Walk ? T.Walk : T.Run;
            case StateGroup.Walking:
                if (intent.Crouch || !move) return T.WalkStop;   // R-Hole: no crouch from a walk step; stop first
                return intent.Walk ? T.Walk : T.Run;
            case StateGroup.Crouched:
                if (!intent.Crouch) return T.Stand;
                if (!move) return new Request(T.Crouch, Passive: true);
                return TurnInPlace(intent, T.CrouchTurnLeft, T.CrouchTurnRight) ?? (intent.Walk ? T.CrouchWalk : T.CrouchRun);
            case StateGroup.CrouchMoving:
                if (!intent.Crouch) return move ? T.Run : T.Crouch;   // R-Hole: settle into the crouch, then stand
                if (!move) return T.Crouch;
                return intent.Walk ? T.CrouchWalk : T.CrouchRun;
            case StateGroup.RunSlide:
                if (intent.Crouch) return T.Crouch;
                return move ? T.Run : new Request(T.Stand, Passive: true);
            case StateGroup.Air:
                return new Request(Animation.Type, Passive: true);   // a jump start on the ground: take-off follows at its end
            default:
                return new Request(T.Stand, Passive: true);
        }
    }

    /// <summary>R-Turn: the turn-in-place type while the wanted direction is far off, null once she can set off.</summary>
    private AnimationType? TurnInPlace(MovementIntent intent, AnimationType left, AnimationType right)
    {
        float diff = Degrees(AngleTo(intent.Direction));
        bool turning = Animation.Type == left || Animation.Type == right;
        if (MathF.Abs(diff) > Settings.TurnInPlaceAngle || (turning && MathF.Abs(diff) > Settings.StartAngle))
            return diff > 0 ? left : right;
        return null;
    }

    /// <summary>R-Interrupt (movement.md §3.2).</summary>
    private void ChooseAnimation(Request wanted)
    {
        if (_forced is { } forced)
        {
            _forced = null;
            var choice = Moves.Choose(State, forced, Varient, _random)
                         ?? (forced is T.LandHard or T.LandForward ? Moves.Choose(State, T.Land, Varient, _random) : null);
            if (choice is not null)
            {
                Start(choice);
                return;
            }
        }

        if (Frame >= Animation.FrameCount)
        {
            var settle = SettleType(State);
            var next = Moves.Choose(State, wanted.Type, Varient, _random) ?? IgnoringState(wanted.Type)
                       ?? Moves.Choose(State, settle, Varient, _random) ?? IgnoringState(settle);
            Start(next ?? new MoveChoice(Animation, null, false));
            return;
        }

        if (wanted.Passive || wanted.Type == Animation.Type) return;
        var candidate = Moves.Choose(State, wanted.Type, Varient, _random);
        if (candidate is not null && (!Animation.IsAtomicAt(Frame) || candidate.ReplaceAtomic)) Start(candidate);
    }

    /// <summary>R-Hole-Type: only the settle types fall back to an entry of the type from another state.</summary>
    private MoveChoice? IgnoringState(AnimationType type) =>
        type is T.Stand or T.Crouch ? Moves.ChooseIgnoringState(type, Varient, _random) : null;

    private void Start(MoveChoice choice)
    {
        var type = choice.Animation.Type;
        if (type == T.Jump)
        {
            _jumpBuffer = 0;
            // R-Momentum: from a moving state the running speed carries through the jump; from standing the start plays.
            _carryMomentum = Group(State) != StateGroup.Standing;
            Momentum = _carryMomentum ? Rotate(_lastVelocity) : Vector2.Zero;
        }
        if (type == T.CrouchForward) _crouchBuffer = 0;
        if (type is T.Crouch or T.CrouchRun or T.CrouchWalk) _sprintLatched = false;
        BlendLength = MovementSet.BlendLength(choice, Animation);
        _blendFromVelocity = _lastVelocity;
        Animation = choice.Animation;
        Frame = 0;
        Transitions++;
    }

    /// <summary>R-Takeoff: when a jump start ends on the ground, she leaves it with the jump velocity.</summary>
    private void TakeOffIfReady()
    {
        if (!OnFloor || Frame < Animation.FrameCount || Group(State) != StateGroup.Air) return;
        if (!_carryMomentum) Momentum = Rotate(Animation.Velocities[^1] * Settings.BodyScale);
        LeaveGround();
        VerticalVelocity = Settings.Air.JumpVelocity;
        _jetpack = true;
    }

    private void LeaveGround()
    {
        OnFloor = false;
        ApexY = Position.Y;
        VerticalVelocity = 0;
        _airTicks = 0;
        _jetpack = false;
    }

    /// <summary>
    /// R-Turn: facing follows the input during locomotion and idles (not during jumps, landings, rolls, slides or a
    /// slide's follow-ups, and not in the air), at the standing rate while turning in place.
    /// </summary>
    private void Turn(MovementIntent intent)
    {
        if (!OnFloor || !intent.Moving || !Steers(Animation)) return;
        bool inPlace = Animation.Type is T.Stand or T.StandingTurnLeft or T.StandingTurnRight or T.Crouch
            or T.CrouchTurnLeft or T.CrouchTurnRight;
        float rate = Radians(inPlace ? Settings.TurnRateStanding : Settings.TurnRateMoving);
        Facing = Wrap(Facing + Math.Clamp(AngleTo(intent.Direction), -rate, rate));
    }

    private static readonly HashSet<AnimationType> SteeringTypes = new()
    {
        T.Stand, T.StandingTurnLeft, T.StandingTurnRight, T.RunStart, T.Run, T.RunStop, T.OneStepStop,
        T.WalkStart, T.Walk, T.WalkStop, T.Crouch, T.CrouchRun, T.CrouchWalk, T.CrouchTurnLeft, T.CrouchTurnRight,
    };

    private static bool Steers(MoveAnimation a) => SteeringTypes.Contains(a.Type) && a.FromState != S.RunSlide;

    private void MoveOnGround(ICollisionWorld world)
    {
        var v = Animation.Velocities[PoseFrame];
        if (Frame < BlendLength) v = Vector2.Lerp(_blendFromVelocity, v, (Frame + 1) / (float)BlendLength);   // R-Blend
        _lastVelocity = v;
        var step = _carryMomentum && Animation.Type == T.Jump ? Momentum : Rotate(v * Settings.BodyScale);
        var moved = world.Move(Position, new Vector3(step.X, 0, step.Y), Shape);
        if (world.FindFloor(moved.Position, Settings.StepUp, Settings.StepDown) is { } floorY)
        {
            Position = moved.Position with { Y = floorY };
            return;
        }
        // Walked off a ledge (movement.md §5.2.5): fall with the current speed; the Fly request interrupts anything.
        Position = moved.Position;
        Momentum = step;
        _carryMomentum = false;
        LeaveGround();
        _forced = T.Fly;
    }

    private void MoveInAir(ICollisionWorld world, MovementIntent intent)
    {
        // R-Air: y += vy, then vy += −gravity (+ jetpack while jump is held early in a jump), clamped to the fall speed.
        var air = Settings.Air;
        var drift = Rotate(Animation.Velocities[PoseFrame] * Settings.BodyScale);
        var step = Momentum + drift;
        float vy = VerticalVelocity, startY = Position.Y;
        var moved = world.Move(Position, new Vector3(step.X, vy, step.Y), Shape);
        Position = moved.Position;
        _lastVelocity = Vector2.Zero;
        if (moved.HitCeiling && vy > 0) vy = 0;
        ApexY = MathF.Max(ApexY, Position.Y);
        bool jetpack = _jetpack && intent.Jump && _airTicks < air.JetpackTicks;
        VerticalVelocity = MathF.Max(vy - air.Gravity + (jetpack ? air.JetpackAcceleration : 0), air.MaxFallSpeed);
        _airTicks++;
        if (vy > 0) return;
        // Landing: a floor between where the feet were and where they are now.
        if (world.FindFloor(Position, startY - Position.Y, 0) is { } floorY) Land(floorY, intent);
    }

    /// <summary>R-Land and R-Hard (movement.md §5.3–5.4).</summary>
    private void Land(float floorY, MovementIntent intent)
    {
        LastFallHeight = ApexY - floorY;
        Position = Position with { Y = floorY };
        OnFloor = true;
        VerticalVelocity = 0;
        Momentum = Vector2.Zero;
        _carryMomentum = false;
        _sprintLatched = false;
        _forced = LastFallHeight > Settings.Air.SafeFallHeight ? T.LandHard : intent.Moving ? T.LandForward : T.Land;
    }

    /// <summary>R-Capsule: the capsule's top follows the pelvis height, and grows back only where it fits.</summary>
    private void UpdateShape(ICollisionWorld world)
    {
        var wanted = ShapeFor(Animation.Heights[PoseFrame]);
        if (wanted.Top <= Shape.Top || world.Fits(Position, wanted)) Shape = wanted;
    }

    private CharacterShape ShapeFor(float pelvisHeight)
    {
        float bottom = Settings.StepUp, radius = Settings.Radius;
        float top = MathF.Max(bottom + 2 * radius, Settings.HeightPerPelvis * pelvisHeight * Settings.BodyScale);
        return new CharacterShape(radius, bottom, top);
    }

    /// <summary>A character-frame vector (x left, y forward) in world x, z.</summary>
    private Vector2 Rotate(Vector2 local)
    {
        float sin = MathF.Sin(Facing), cos = MathF.Cos(Facing);
        return new Vector2(local.X * cos + local.Y * sin, -local.X * sin + local.Y * cos);
    }

    /// <summary>Signed angle from the facing to a world direction, radians in (−π, π]; positive turns left.</summary>
    private float AngleTo(Vector2 direction) => Wrap(MathF.Atan2(direction.X, direction.Y) - Facing);

    private static float Wrap(float radians)
    {
        while (radians > MathF.PI) radians -= 2 * MathF.PI;
        while (radians <= -MathF.PI) radians += 2 * MathF.PI;
        return radians;
    }

    private static float Radians(float degrees) => degrees * MathF.PI / 180f;
    private static float Degrees(float radians) => radians * 180f / MathF.PI;

    private static AnimationType SettleType(AnimationState state) => Group(state) switch
    {
        StateGroup.Crouched or StateGroup.CrouchMoving => T.Crouch,
        StateGroup.Air => T.Fly,
        _ => T.Stand,
    };

    private enum StateGroup { Other, Standing, RunStart, Running, Walking, Crouched, CrouchMoving, RunSlide, Air }

    private static StateGroup Group(AnimationState state) => state switch
    {
        S.Standing => StateGroup.Standing,
        S.RunStart => StateGroup.RunStart,
        S.RunningLeftDown or S.RunningRightDown => StateGroup.Running,
        S.WalkingLeftDown or S.WalkingRightDown => StateGroup.Walking,
        S.Crouch or S.CrouchStart => StateGroup.Crouched,
        S.CrouchWalk or S.CrouchRunLeft or S.CrouchRunRight => StateGroup.CrouchMoving,
        S.RunSlide => StateGroup.RunSlide,
        >= S.Flying and <= S.FallingRight => StateGroup.Air,
        _ => StateGroup.Other,
    };
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~Simulation"`
Expected: PASS (CrouchAndSlideTests 11, and the 46 tests of Tasks 1–4).
Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test` and `dotnet build game/OniNextgen.Game.csproj`
Expected: all tests pass; `0 Error(s)`.

- [ ] **Step 5: Commit**

```bash
git add src/OniNextgen.Simulation tests/OniNextgen.Formats.Tests
git commit -m "Crouch, crouch-run, roll and slide; capsule follows the pelvis (R-Capsule)" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 6: Pose blending and render interpolation

What the renderer shows (movement.md §4, R-Blend; spec §3.1 last bullet): when a transition starts, the pose shown on
the previous tick is captured and blended into the new animation over the transition's blend length (nlerp per bone,
linear pelvis height; a transition during a blend starts from the blended pose). For rendering at any frame rate the
poser keeps the last two tick poses and interpolates between them; the controller interpolates feet position and
facing (the short way round across ±180°). Pure C#, tested with real decoded animations built by `TramWriter`.

**Files:**
- Create: `src/OniNextgen.Simulation/CharacterPoser.cs`
- Modify: `src/OniNextgen.Simulation/CharacterController.cs` (two methods)
- Test: `tests/OniNextgen.Formats.Tests/Simulation/CharacterPoserTests.cs`

**Interfaces:**
- Consumes: Task 5's controller (`Animation`, `PoseFrame`, `Frame`, `Transitions`, `BlendLength`, `PreviousPosition`, `PreviousFacing`); milestone 2's `Pose(Quaternion[] rotations, Vector3 root)`, `PoseSampler.SampleFrame(Animation, double frame, bool loop, bool rootMotion)`, `PoseSampler.Nlerp`, `AnimationLoader.FromEuler`, `Bones.Count`.
- Produces:
  - `sealed class CharacterPoser(CharacterController controller)` with `Pose Current`, `Pose Previous`, `void Update(CharacterController controller)` (call after every `Step`), `Pose Interpolated(float alpha)`, `static Pose Sample(MoveAnimation animation, int frame)`, `static Pose Blend(Pose from, Pose to, float t)`.
  - `CharacterController.InterpolatedPosition(float alpha) → Vector3` and `CharacterController.InterpolatedFacing(float alpha) → float`.

- [ ] **Step 1: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Simulation/CharacterPoserTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

public class CharacterPoserTests
{
    /// <summary>A decoded, non-atomic 10-frame animation with a constant pelvis height and pelvis rotation about X (raw int16 angle).</summary>
    private static MoveAnimation Decoded(string name, T type, S from, S to, float height, short pelvisX)
    {
        var raw = new RawBlob();
        var b = new DatFileBuilder();
        var w = new TramWriter(10) { Type = type, FromState = from, ToState = to, Heights = Enumerable.Repeat(height, 10).ToArray() };
        w.EulerKeys(Bone.Pelvis, (0, pelvisX, 0, 0), (9, pelvisX, 0, 0)).U16(0x174, 1).U16(0x176, 0);   // not atomic
        b.Add("TRAM", "TRAM" + name, w.Build(raw));
        var file = InstanceFile.Parse("t.dat", b.Build(), raw.ToRawFile("t.raw"));
        return MoveAnimation.FromAnimation(AnimationLoader.Load(new InstanceRef(file, 0)), 100);
    }

    private static readonly Quaternion Bow = AnimationLoader.FromEuler(16384 * 360f / 65535f, 0, 0);

    private static (CharacterController Controller, CharacterPoser Poser) Setup()
    {
        var set = new MovementSet(new[]
        {
            Decoded("stand", T.Stand, S.Standing, S.Standing, 9, 0),
            Decoded("bow", T.Crouch, S.Standing, S.Crouch, 5, 16384),
            Decoded("bowing", T.Crouch, S.Crouch, S.Crouch, 5, 16384),
            Decoded("rise", T.Stand, S.Crouch, S.Standing, 9, 0),
        });
        var controller = new CharacterController(set, Vector3.Zero, 0);
        return (controller, new CharacterPoser(controller));
    }

    private static void Step(CharacterController c, CharacterPoser p, MovementIntent intent, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            c.Step(intent, BoxCollisionWorld.Flat());
            p.Update(c);
        }
    }

    private static void AssertRotation(Quaternion expected, Quaternion actual) =>
        Assert.True(MathF.Abs(Quaternion.Dot(expected, actual)) > 0.99999f, $"expected {expected}, got {actual}");

    [Fact]
    public void A_new_animation_blends_in_from_the_captured_pose_over_the_blend_length()
    {
        var (c, p) = Setup();
        Assert.Equal(9f, p.Current.Root.Y);
        Step(c, p, new MovementIntent(Vector2.Zero, Crouch: true), 1);
        Assert.Equal("bow", c.Animation.ShortName);
        Assert.Equal(8, c.BlendLength);
        Assert.Equal(9 + (5 - 9) / 8f, p.Current.Root.Y, 4);
        AssertRotation(PoseSampler.Nlerp(Quaternion.Identity, Bow, 1 / 8f), p.Current.Rotations[(int)Bone.Pelvis]);

        Step(c, p, new MovementIntent(Vector2.Zero, Crouch: true), 6);
        Assert.Equal(9 + (5 - 9) * 7 / 8f, p.Current.Root.Y, 4);
        Step(c, p, new MovementIntent(Vector2.Zero, Crouch: true), 1);
        Assert.Equal(5f, p.Current.Root.Y, 4);
        AssertRotation(Bow, p.Current.Rotations[(int)Bone.Pelvis]);
    }

    [Fact]
    public void A_transition_during_a_blend_starts_from_the_blended_pose()
    {
        var (c, p) = Setup();
        Step(c, p, new MovementIntent(Vector2.Zero, Crouch: true), 4);
        float halfway = p.Current.Root.Y;   // 9 − 4 × 4/8 = 7
        Assert.Equal(7f, halfway, 4);
        // Back to standing before the bow is over: "stand" has no (Crouch, Stand)… "rise" does, from the bow's to state.
        Step(c, p, MovementIntent.None, 1);
        Assert.Equal("rise", c.Animation.ShortName);
        Assert.Equal(halfway + (9 - halfway) / 8f, p.Current.Root.Y, 4);
    }

    [Fact]
    public void Rendering_interpolates_between_the_last_two_ticks()
    {
        var (c, p) = Setup();
        Step(c, p, new MovementIntent(Vector2.Zero, Crouch: true), 2);
        Assert.Equal((p.Previous.Root.Y + p.Current.Root.Y) / 2, p.Interpolated(0.5f).Root.Y, 4);
        Assert.Equal(p.Previous.Root.Y, p.Interpolated(-1).Root.Y, 4);

        var d = new ControllerDriver(MoveAnimations.Konoko()).Run(Move(North), 60);
        var mid = d.Controller.InterpolatedPosition(0.5f);
        Assert.Equal((d.Controller.PreviousPosition.Z + d.Controller.Position.Z) / 2, mid.Z, 4);
        d.Run(Move(West), 1);
        Assert.Equal(6 * MathF.PI / 180, d.Controller.InterpolatedFacing(0.5f), 4);
    }

    [Fact]
    public void Facing_interpolates_the_short_way_across_the_half_turn()
    {
        var d = new ControllerDriver(MoveAnimations.Konoko(), facing: MathF.PI - 0.05f).Run(Move(new Vector2(-0.2f, -1)), 1);
        float a = d.Controller.PreviousFacing, b = d.Controller.Facing;
        Assert.True(MathF.Abs(b - a) > MathF.PI);                      // wrapped across ±π
        float mid = d.Controller.InterpolatedFacing(0.5f);
        Assert.True(MathF.Abs(MathF.Sin(mid) - MathF.Sin(a)) < 0.2f);  // stays near the half turn, not through 0
    }

    [Fact]
    public void Without_a_source_the_pose_is_the_rest_pose_at_the_animations_height()
    {
        var pose = CharacterPoser.Sample(MoveAnimations.Move("x", T.Stand, S.Standing, S.Standing, 3, height: 7), 2);
        Assert.Equal(new Vector3(0, 7, 0), pose.Root);
        Assert.All(pose.Rotations, q => Assert.Equal(Quaternion.Identity, q));
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~CharacterPoserTests"`
Expected: the build FAILS with `error CS0246: The type or namespace name 'CharacterPoser' could not be found`.

- [ ] **Step 3: Write the poser and the interpolation**

`src/OniNextgen.Simulation/CharacterPoser.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// The pose a controller shows (docs/formats/movement.md §4, R-Blend). After each tick, <see cref="Update"/> samples the
/// current animation at the controller's frame; when an animation has just started, the pose shown on the previous tick
/// is captured and blended into the new animation over the transition's blend length. <see cref="Interpolated"/> gives
/// the pose between the last two ticks for rendering at any frame rate. Poses carry rotations and the pelvis height;
/// the controller's position places the character (root motion is never sampled here).
/// </summary>
public sealed class CharacterPoser
{
    private Pose? _captured;
    private int _transitions;

    public CharacterPoser(CharacterController controller)
    {
        Current = Previous = Sample(controller.Animation, controller.PoseFrame);
        _transitions = controller.Transitions;
    }

    /// <summary>The pose after the last tick.</summary>
    public Pose Current { get; private set; }

    /// <summary>The pose after the tick before.</summary>
    public Pose Previous { get; private set; }

    /// <summary>Call once after every <see cref="CharacterController.Step"/>.</summary>
    public void Update(CharacterController controller)
    {
        Previous = Current;
        if (controller.Transitions != _transitions)
        {
            _captured = Current;
            _transitions = controller.Transitions;
        }
        var target = Sample(controller.Animation, controller.PoseFrame);
        int ticks = controller.Frame;   // ticks since the animation started
        if (_captured is not null && ticks < controller.BlendLength)
        {
            Current = Blend(_captured, target, ticks / (float)controller.BlendLength);
            return;
        }
        _captured = null;
        Current = target;
    }

    /// <summary>The pose between the previous tick (<paramref name="alpha"/> 0) and the last one (1).</summary>
    public Pose Interpolated(float alpha) => Blend(Previous, Current, Math.Clamp(alpha, 0, 1));

    /// <summary>An animation's pose at a frame, without root motion; the rest pose at the frame's height when it has no source.</summary>
    public static Pose Sample(MoveAnimation animation, int frame)
    {
        if (animation.Source is { } source) return PoseSampler.SampleFrame(source, frame, loop: false, rootMotion: false);
        return new Pose(Enumerable.Repeat(Quaternion.Identity, Bones.Count).ToArray(),
            new Vector3(0, animation.Heights[Math.Clamp(frame, 0, animation.FrameCount - 1)], 0));
    }

    /// <summary>Per-bone nlerp and a linear root between two poses.</summary>
    public static Pose Blend(Pose from, Pose to, float t)
    {
        var rotations = new Quaternion[Bones.Count];
        for (int b = 0; b < Bones.Count; b++) rotations[b] = PoseSampler.Nlerp(from.Rotations[b], to.Rotations[b], t);
        return new Pose(rotations, Vector3.Lerp(from.Root, to.Root, t));
    }
}
```

In `src/OniNextgen.Simulation/CharacterController.cs`, insert before the line
`    /// <summary>Puts the feet on the floor within <paramref name="below"/> (or the step-up height above); false leaves her airborne.</summary>`:
```csharp
    /// <summary>The feet position between the previous tick (<paramref name="alpha"/> 0) and the last one (1), for rendering.</summary>
    public Vector3 InterpolatedPosition(float alpha) => Vector3.Lerp(PreviousPosition, Position, Math.Clamp(alpha, 0, 1));

    /// <summary>The facing between the previous tick and the last one, along the shorter way round.</summary>
    public float InterpolatedFacing(float alpha) => PreviousFacing + Wrap(Facing - PreviousFacing) * Math.Clamp(alpha, 0, 1);

```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~Simulation"`
Expected: PASS (CharacterPoserTests 5, and the 57 tests of Tasks 1–5).
Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test` and `dotnet build game/OniNextgen.Game.csproj`
Expected: all tests pass; `0 Error(s)`.

- [ ] **Step 5: Commit**

```bash
git add src/OniNextgen.Simulation tests/OniNextgen.Formats.Tests
git commit -m "Blend poses into new animations (R-Blend) and interpolate between ticks for rendering" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 7: The player start from real data, and the rules against the real collections

`PlayerLoader` gives Play everything about a level's player start (the single `IsPlayer` placement, M2 §8.10): its
class, the movement animations of its merged collection (decoded while the level's files are open) and its ONCC air
constants. Real-data tests then run the rules against the real collections (spec §5 "Real-data tests"): for every
player class of every level of both data sets, every request the controller can make either has a candidate or is one
of eight documented holes, each covered by a rule (R-Hole-Type, the settle chain, Land for LandHard from Flying); the
movement.md §9 lookup and distance oracles hold for Konoko; and Konoko runs, jumps, lands and stops on a flat floor.
(Measured while planning: all 28 player classes have 112 movement animations, Konoko's air constants, and exactly the
same holes for the plain and Sprint varients.)

**Files:**
- Create: `src/OniNextgen.Simulation/PlayerLoader.cs`
- Test: `tests/OniNextgen.Formats.Tests/Simulation/PlayerLoaderTests.cs`, `tests/OniNextgen.Formats.Tests/RealDataTests/MovementRealDataTests.cs`

**Interfaces:**
- Consumes: Tasks 1–6; milestone 2's `GameData.OpenLevel(int)`, `PlacementLoader.Read(InstanceFile)`, `CharacterPlacement` (`IsPlayer`, `ClassName`, `Position`, `FacingDegrees`), `CharacterLoader.Find(LevelFiles, string)` / `CharacterLoader.Load(LevelFiles, InstanceRef, LoadOptions?)`, `Character` (`ClassName`, `Animations`, `BodyScale`), `LoadOptions`; test support `TempDir`, `SyntheticCharacters.Write(folder, level1Extras: …)`, `PlacementPayloads.AddCharacters`, `CharSpec`, `RealData`, `RealDataFactAttribute`.
- Produces: `sealed class PlayerSetup` with `CharacterPlacement Placement`, `Character Character`, `MovementSet Moves`, `AirPhysics Air`, `float Facing` (radians), `ControllerSettings Settings`, `CharacterController CreateController(System.Numerics.Vector3? position = null, float? facing = null)`; `static PlayerSetup? PlayerLoader.Load(GameData data, int level, LoadOptions? options = null)`.

- [ ] **Step 1: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Simulation/PlayerLoaderTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

public class PlayerLoaderTests
{
    [Fact]
    public void Loads_the_player_start_with_its_class_and_moves()
    {
        using var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path, level1Extras: (b, raw) => PlacementPayloads.AddCharacters(b, raw,
            new CharSpec(1, "guard", "char_1", new Vector3(5, 0, 5), 0, CharacterFlags.NotInitiallyPresent),
            new CharSpec(2, "konoko_generic", "char_0", new Vector3(10, 2, -3), 90, CharacterFlags.IsPlayer)));
        using var data = GameData.Open(dir.Path);

        var player = PlayerLoader.Load(data, 1)!;

        Assert.Equal("konoko_generic", player.Character.ClassName);
        Assert.Equal(new Vector3(10, 2, -3), player.Placement.Position);
        Assert.Equal(MathF.PI / 2, player.Facing, 5);
        Assert.Equal(new[] { "KONOKOidle1", "KONOKOrun" }, player.Moves.Animations.Select(a => a.ShortName));   // the overlay is left out
        Assert.Equal(new AirPhysics(0, 0, 0, 0, 0, 0, 0), player.Air);   // the synthetic class has a zero air block
        var controller = player.CreateController();
        Assert.Equal(player.Placement.Position, controller.Position);
        Assert.Equal("KONOKOidle1", controller.Animation.ShortName);
        Assert.Equal(1f, player.Settings.BodyScale, 5);
    }

    [Fact]
    public void A_level_without_a_player_start_has_no_player()
    {
        using var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path);
        using var data = GameData.Open(dir.Path);
        Assert.Null(PlayerLoader.Load(data, 1));
    }
}
```

`tests/OniNextgen.Formats.Tests/RealDataTests/MovementRealDataTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The movement rules against the real collections (docs/formats/movement.md §9 oracles).</summary>
public class MovementRealDataTests
{
    /// <summary>Every (state, type) the controller asks for, by state group (CharacterController.WantedType, plus Fly from the ground).</summary>
    private static readonly (S[] States, T[] Types)[] Requests =
    {
        (new[] { S.Standing }, new[] { T.Jump, T.CrouchForward, T.Crouch, T.Stand, T.StandingTurnLeft, T.StandingTurnRight, T.WalkStart, T.RunStart, T.Fly }),
        (new[] { S.RunStart }, new[] { T.Jump, T.CrouchForward, T.Run, T.OneStepStop, T.Fly }),
        (new[] { S.RunningLeftDown, S.RunningRightDown }, new[] { T.Jump, T.CrouchForward, T.RunStop, T.CrouchRun, T.Walk, T.Run, T.Fly }),
        (new[] { S.WalkingLeftDown, S.WalkingRightDown }, new[] { T.WalkStop, T.Walk, T.Run, T.Fly }),
        (new[] { S.Crouch, S.CrouchStart }, new[] { T.Stand, T.Crouch, T.CrouchTurnLeft, T.CrouchTurnRight, T.CrouchWalk, T.CrouchRun, T.Fly }),
        (new[] { S.CrouchWalk, S.CrouchRunLeft, S.CrouchRunRight }, new[] { T.Run, T.Crouch, T.CrouchWalk, T.CrouchRun, T.Fly }),
        (new[] { S.RunSlide }, new[] { T.Crouch, T.Run, T.Stand, T.Fly }),
        (new[] { S.Flying, S.FlyingForward, S.Falling, S.FallingForward }, new[] { T.Fly, T.FallingFlail, T.Land, T.LandForward, T.LandHard }),
    };

    /// <summary>
    /// The holes, identical for every player class of both data sets and both varients, each with the rule that covers it:
    /// CrouchStart → the crouch continues to Crouch first (settle type at the animation's end); CrouchWalk + Run → settle
    /// into the crouch, stand, then run; CrouchWalk + Crouch → R-Hole-Type (crouch_idle); Flying* + LandHard → Land.
    /// </summary>
    private static readonly string[] DocumentedHoles =
    {
        "CrouchStart/CrouchTurnLeft", "CrouchStart/CrouchTurnRight", "CrouchStart/CrouchWalk", "CrouchStart/CrouchRun",
        "CrouchWalk/Run", "CrouchWalk/Crouch", "Flying/LandHard", "FlyingForward/LandHard",
    };

    private static PlayerSetup Konoko(string folder)
    {
        using var data = GameData.Open(folder);
        return PlayerLoader.Load(data, 1)!;
    }

    private static string? Pick(MovementSet set, S state, T type, AnimationVarient varient = AnimationVarient.None) =>
        set.Choose(state, type, varient, new Random(1))?.Animation.ShortName;

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_player_class_has_every_requested_move_or_a_documented_fallback()
    {
        int classes = 0;
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int level in data.LevelNumbers)
            {
                var player = PlayerLoader.Load(data, level);
                Assert.True(player is not null, $"{set} level {level}: no player start");
                Assert.Equal(AirPhysics.Konoko, player!.Air);
                foreach (var varient in new[] { AnimationVarient.None, AnimationVarient.Sprint })
                {
                    var holes = Requests.SelectMany(r => r.States.SelectMany(s => r.Types.Select(t => (s, t))))
                        .Where(p => player.Moves.Choose(p.s, p.t, varient, new Random(1)) is null)
                        .Select(p => $"{p.s}/{p.t}").ToList();
                    Assert.True(DocumentedHoles.SequenceEqual(holes),
                        $"{set} level {level} {player.Character.ClassName} {varient}: holes {string.Join(", ", holes)}");
                }
                Assert.Equal("KONOKOcrouch_idle", player.Moves.ChooseIgnoringState(T.Crouch, AnimationVarient.None, new Random(1))!.Animation.ShortName);
                classes++;
            }
        }
        Assert.Equal(28, classes);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Konoko_lookups_match_the_survey_oracles()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            var moves = Konoko(folder).Moves;
            Assert.Equal("KONOKOrun1stepa", Pick(moves, S.Standing, T.RunStart));
            Assert.Equal("KONOKOrunstart", Pick(moves, S.RunStart, T.Run));
            Assert.Equal("KONOKOrun_rt", Pick(moves, S.RunningRightDown, T.Run));
            Assert.Equal("KONOKOrun_lt", Pick(moves, S.RunningLeftDown, T.Run));
            Assert.Equal("KONOKOrun1stepb", Pick(moves, S.RunStart, T.OneStepStop));
            var stop = moves.Choose(S.RunningLeftDown, T.RunStop, AnimationVarient.None, new Random(1))!;
            Assert.Equal(("KONOKOrunstop", (int?)10, false), (stop.Animation.ShortName, stop.ShortcutLength, stop.ReplaceAtomic));
            var walkToRun = moves.Choose(S.WalkingRightDown, T.Run, AnimationVarient.None, new Random(1))!;
            Assert.Equal(("KONOKOrun_rt", (int?)15, true), (walkToRun.Animation.ShortName, walkToRun.ShortcutLength, walkToRun.ReplaceAtomic));
            Assert.Equal("KONOKOwalk_stop_lt", Pick(moves, S.WalkingLeftDown, T.WalkStop));
            Assert.Equal("KONOKOwalk_stop_rt", Pick(moves, S.WalkingRightDown, T.WalkStop));
            var jump = moves.Choose(S.RunStart, T.Jump, AnimationVarient.None, new Random(1))!;
            Assert.Equal(("KONOKOjump_fw_start", true), (jump.Animation.ShortName, jump.ReplaceAtomic));
            foreach (var state in new[] { S.Standing, S.RunningLeftDown, S.WalkingRightDown, S.Crouch, S.CrouchRunLeft })
                Assert.Equal("KONOKOjump_idle", Pick(moves, state, T.Fly));
            Assert.Equal("KONOKOjump_fw_idle", Pick(moves, S.FlyingForward, T.Fly));
            Assert.Equal("KONOKOjump_fw_land_fw", Pick(moves, S.FlyingForward, T.LandForward));
            Assert.Equal(S.RunningLeftDown, moves.Animations.First(a => a.ShortName == "KONOKOjump_fw_land_fw").ToState);
            Assert.Null(Pick(moves, S.Flying, T.LandHard));
            Assert.Equal("KONCOMjump_land_hd", Pick(moves, S.Falling, T.LandHard));
            Assert.Equal("KONCOMcrouch_fw", Pick(moves, S.RunningLeftDown, T.CrouchForward));
            Assert.Equal("KONOKOrun_slide", Pick(moves, S.RunningLeftDown, T.CrouchForward, AnimationVarient.Sprint));
            Assert.Equal(new[] { "KONOKOidle1", "KONOKOidle2" },
                moves.Candidates(S.Standing, T.Stand, AnimationVarient.None).Select(c => c.Animation.ShortName).OrderBy(n => n));
            Assert.Null(Pick(moves, S.CrouchWalk, T.Crouch));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Konoko_distances_match_the_survey()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            var moves = Konoko(folder).Moves;
            float Distance(string name) => moves.Animations.First(a => a.ShortName == name).Velocities.Sum(v => v.Y);   // forward
            int Frames(string name) => moves.Animations.First(a => a.ShortName == name).FrameCount;
            Assert.Equal(16.8f, Distance("KONOKOrun_lt"), 1);
            Assert.Equal(19, Frames("KONOKOrun_lt"));
            Assert.Equal(38.3f, Distance("KONOKOrun_slide"), 1);
            Assert.Equal(30.8f, Distance("KONCOMcrouch_fw"), 1);
            Assert.Equal(13.5f, Distance("KONOKOrun1stepa") + Distance("KONOKOrunstart"), 1);
            Assert.Equal(30, Frames("KONOKOrun1stepa") + Frames("KONOKOrunstart"));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Konoko_runs_jumps_lands_and_stops_on_a_flat_floor()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            var player = Konoko(folder);
            var d = new ControllerDriver(player.Moves, BoxCollisionWorld.Flat(), settings: player.Settings);
            d.Idle(60).Run(Move(North), 180);
            Assert.Equal(new[] { "KONOKOrun1stepa", "KONOKOrunstart", "KONOKOrun_rt", "KONOKOrun_lt" },
                d.Sequence().SkipWhile(n => n.StartsWith("KONOKOidle")).Take(4));
            Assert.InRange(d.Controller.Velocity.Length(), 0.8f, 1.0f);
            d.Run(Move(North, jump: true), 1);
            Assert.Equal("KONOKOjump_fw_start", d.Controller.Animation.ShortName);
            d.RunUntil(Move(North), c => c.OnFloor && c.Animation.Type == T.LandForward);
            Assert.Equal("KONOKOjump_fw_land_fw", d.Controller.Animation.ShortName);
            d.Idle(120);
            Assert.True(d.Controller.OnFloor, set);
            Assert.Equal(0f, d.Controller.Position.Y);
            Assert.Equal(S.Standing, d.Controller.State);
            Assert.Equal(MovementMode.Standing, d.Controller.Mode);
        }
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~PlayerLoaderTests"`
Expected: the build FAILS with `error CS0103: The name 'PlayerLoader' does not exist in the current context`.

- [ ] **Step 3: Write the loader**

`src/OniNextgen.Simulation/PlayerLoader.cs`:
```csharp
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>Everything Play needs about a level's player start: where, which class, its moves and air constants.</summary>
public sealed class PlayerSetup
{
    public required CharacterPlacement Placement { get; init; }
    public required Character Character { get; init; }
    public required MovementSet Moves { get; init; }
    public required AirPhysics Air { get; init; }

    /// <summary>The placement's facing in radians (forward = (sin, 0, cos), like <see cref="CharacterPlacement.Forward"/>).</summary>
    public float Facing => Placement.FacingDegrees * MathF.PI / 180f;

    public ControllerSettings Settings => new() { Air = Air, BodyScale = Character.BodyScale };

    /// <summary>
    /// A controller at the player start, or at <paramref name="position"/> facing <paramref name="facing"/> (radians) when given;
    /// the caller puts it on the floor (<see cref="CharacterController.PlaceOnFloor"/>).
    /// </summary>
    public CharacterController CreateController(System.Numerics.Vector3? position = null, float? facing = null) =>
        new(Moves, position ?? Placement.Position, facing ?? Facing, Settings);
}

public static class PlayerLoader
{
    /// <summary>
    /// The level's player start (the CHAR placement with the IsPlayer flag) with its class, movement animations and air
    /// constants, loaded while the level's files are open. Null when the level has no player start or its class resolves
    /// nowhere. Format errors propagate (the caller decides whether Play is possible).
    /// </summary>
    public static PlayerSetup? Load(GameData data, int level, LoadOptions? options = null)
    {
        using var files = data.OpenLevel(level);
        var placement = PlacementLoader.Read(files.Level).FirstOrDefault(p => p.IsPlayer);
        if (placement is null) return null;
        if (CharacterLoader.Find(files, placement.ClassName) is not { } oncc) return null;
        var character = CharacterLoader.Load(files, oncc, options);
        return new PlayerSetup
        {
            Placement = placement,
            Character = character,
            Moves = MovementSet.Load(character.Animations),
            Air = AirPhysics.From(Oncc.ReadAir(oncc)),
        };
    }
}
```

- [ ] **Step 4: Run the unit and real-data tests**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~PlayerLoaderTests"`
Expected: PASS, 2 tests.
Run (real data; the env vars from the shell setup): `dotnet test --filter "FullyQualifiedName~MovementRealDataTests"`
Expected: PASS, 4 tests (about 1 s). If `Every_player_class_has_every_requested_move_or_a_documented_fallback` fails,
its message lists the level, class, varient and the actual holes: compare them with movement.md §3.4 before changing
`DocumentedHoles`, and record any change as a finding in Task 12.
Run: `dotnet test` (all, real data included) and `dotnet build game/OniNextgen.Game.csproj`
Expected: all tests pass; `0 Error(s)`.

- [ ] **Step 5: Commit**

```bash
git add src/OniNextgen.Simulation tests/OniNextgen.Formats.Tests
git commit -m "Load the player start's class and moves; check the rules against every player class in both data sets" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 8: The level collision mesh and its static body

Spec §8.1 and collision.md §4: a quad collides with characters unless it has one of DoorFrame, Ghost, StairsUp,
StairsDown, NoCollision, NoCharacterCollision (mask 0x880F); invisible blockers and stair ramps stay in, visible
NoCharacterCollision treads stay out. The triangles are built on the loading thread together with the render geometry
(same triangulation and `OniSpace`), and the viewer turns them into one static body with a concave shape whose back
faces collide (spec §3.2). F9 (and `--collision`) shows the triangles' edges, which makes Oni's invisible blockers
visible. Real-data checks: 23,084 colliding quads in level 1 and 23,944 in level 19 (both data sets), and every player
start stands on a colliding floor.

**Files:**
- Create: `src/OniNextgen.Formats/Domain/LevelCollision.cs`
- Modify: `src/OniNextgen.Formats/Domain/Level.cs` (replace), `src/OniNextgen.Formats/Domain/LevelLoader.cs` (two lines)
- Modify: `game/src/LevelBuilder.cs` (replace), `game/src/ViewerArgs.cs` (replace), `game/src/Main.cs` (three edits), `game/src/DebugOverlay.cs` (help text)
- Test: `tests/OniNextgen.Formats.Tests/Domain/LevelCollisionTests.cs`, `tests/OniNextgen.Formats.Tests/RealDataTests/LevelCollisionRealDataTests.cs`, `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs` (one test)

**Interfaces:**
- Consumes: milestone 1's `EnvironmentData(Vector3[] Points, Vector2[] TexCoords, GunkQuad[] Quads, ushort[] QuadTextures)`, `GunkQuad.Point(int)`, `GunkFlags`, `OniSpace.ToEngine`, `OniSpace.ReverseWinding`, `LevelLoader.Load`, `BuiltLevel`; milestone 2's `PlacementLoader.Read`.
- Produces:
  - `sealed record LevelCollision(Vector3[] Faces, int QuadCount)` with `static LevelCollision Empty`, `int TriangleCount`; `static class LevelCollisionBuilder` with `const GunkFlags NoCharacterCollision` (0x880F), `static bool Collides(GunkFlags flags)`, `static LevelCollision Build(EnvironmentData env)`.
  - `Level.Collision` (`LevelCollision`, default `Empty`), set by `LevelLoader.Load`.
  - `BuiltLevel.Collision` (`StaticBody3D`), `BuiltLevel.CollisionSource`, `BuiltLevel.CollisionVisible`, `BuiltLevel.SetCollisionVisible(bool)`; `LevelBuilder.LevelLayer` (= 1), `LevelBuilder.CollisionBody(LevelCollision) → StaticBody3D`, `LevelBuilder.CollisionView(LevelCollision) → MeshInstance3D`.
  - `ViewerArgs.ShowCollision` (`--collision`); F9 toggles the view; the level log line gains `N collision triangles`.

- [ ] **Step 1: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Domain/LevelCollisionTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Domain;

public class LevelCollisionTests
{
    private static readonly Vector3[] Points = { new(0, 0, 0), new(10, 0, 0), new(10, 0, 10), new(0, 0, 10) };
    private static readonly Vector2[] Uvs = { Vector2.Zero };

    private static GunkQuad Quad(GunkFlags flags, int last = 3) => new(0, 1, 2, last, 0, 0, 0, 0, 0, 0, 0, 0, flags, -1);

    private static LevelCollision Build(params GunkQuad[] quads) =>
        LevelCollisionBuilder.Build(new EnvironmentData(Points, Uvs, quads, new ushort[quads.Length]));

    [Theory]
    [InlineData(GunkFlags.None, true)]
    [InlineData(GunkFlags.Invisible, true)]                                  // blocker boxes, hidden stair ramps
    [InlineData(GunkFlags.Stairs, true)]                                     // the walkable ramp
    [InlineData(GunkFlags.Invisible | GunkFlags.NoObjectCollision | GunkFlags.Impassable, true)]
    [InlineData(GunkFlags.Transparent | GunkFlags.TwoSided, true)]           // glass
    [InlineData(GunkFlags.Furniture, true)]
    [InlineData(GunkFlags.DoorFrame, false)]
    [InlineData(GunkFlags.Ghost, false)]
    [InlineData(GunkFlags.StairsUp, false)]
    [InlineData(GunkFlags.StairsDown, false)]
    [InlineData(GunkFlags.NoCollision, false)]
    [InlineData(GunkFlags.NoCharacterCollision, false)]                      // visible stair treads
    [InlineData(GunkFlags.Stairs | GunkFlags.NoCharacterCollision, false)]
    public void Only_the_0x880F_flags_keep_a_quad_out(GunkFlags flags, bool collides)
    {
        Assert.Equal(0x880Fu, (uint)LevelCollisionBuilder.NoCharacterCollision);
        Assert.Equal(collides, LevelCollisionBuilder.Collides(flags));
        Assert.Equal(collides ? 1 : 0, Build(Quad(flags)).QuadCount);
    }

    [Fact]
    public void Quads_and_triangles_are_triangulated_like_the_render_geometry_in_engine_space()
    {
        var collision = Build(Quad(GunkFlags.None), Quad(GunkFlags.Triangle, last: 2));
        Assert.Equal(2, collision.QuadCount);
        Assert.Equal(3, collision.TriangleCount);
        var p = Points.Select(OniSpace.ToEngine).ToArray();
        var expected = OniSpace.ReverseWinding
            ? new[] { p[0], p[2], p[1], p[0], p[3], p[2], p[0], p[2], p[1] }
            : new[] { p[0], p[1], p[2], p[0], p[2], p[3], p[0], p[1], p[2] };
        Assert.Equal(expected, collision.Faces);
    }

    [Fact]
    public void A_quad_with_an_out_of_range_point_is_left_out()
    {
        var collision = Build(new GunkQuad(0, 1, 2, 99, 0, 0, 0, 0, 0, 0, 0, 0, GunkFlags.None, -1), Quad(GunkFlags.None));
        Assert.Equal(1, collision.QuadCount);
    }
}
```

`tests/OniNextgen.Formats.Tests/RealDataTests/LevelCollisionRealDataTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

public class LevelCollisionRealDataTests
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Collision_quad_counts_match_the_survey()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            Assert.Equal(23_084, LevelLoader.Load(data, 1).Collision.QuadCount);
            Assert.Equal(23_944, LevelLoader.Load(data, 19).Collision.QuadCount);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_player_start_stands_on_a_colliding_floor()
    {
        var failures = new List<string>();
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int n in data.LevelNumbers)
            {
                var collision = LevelLoader.Load(data, n).Collision;
                using var files = data.OpenLevel(n);
                var start = PlacementLoader.Read(files.Level).Single(p => p.IsPlayer);
                var feet = OniSpace.ToEngine(start.Position);
                float? gap = FloorGap(collision, feet);
                if (gap is not { } g || g > 0.1f) failures.Add($"{set} level {n}: floor gap {gap?.ToString("0.000") ?? "none"} m below {feet}");
            }
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    /// <summary>Metres from the feet down to the highest colliding triangle under them (searching from 0.5 m above).</summary>
    private static float? FloorGap(LevelCollision collision, Vector3 feet)
    {
        float? best = null;
        for (int i = 0; i < collision.Faces.Length; i += 3)
        {
            var (a, b, c) = (collision.Faces[i], collision.Faces[i + 1], collision.Faces[i + 2]);
            var n = Vector3.Cross(b - a, c - a);
            if (MathF.Abs(n.Y) < 1e-6f) continue;
            // Barycentric test in the XZ plane, then the plane's height at the feet.
            float d = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
            float u = ((b.Z - c.Z) * (feet.X - c.X) + (c.X - b.X) * (feet.Z - c.Z)) / d;
            float v = ((c.Z - a.Z) * (feet.X - c.X) + (a.X - c.X) * (feet.Z - c.Z)) / d;
            if (u < 0 || v < 0 || u + v > 1) continue;
            float y = u * a.Y + v * b.Y + (1 - u - v) * c.Y;
            float gap = feet.Y - y;
            if (gap < -0.5f) continue;
            if (best is null || gap < best) best = gap;
        }
        return best;
    }
}
```

In `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs`, insert before the `[Fact]` line of `Character_all_is_the_smoke_run`:
```csharp
    [Fact]
    public void Collision_shows_the_collision_view()
    {
        Assert.True(ViewerArgs.Parse(new[] { "--level=1", "--collision" }).ShowCollision);
        Assert.False(ViewerArgs.Parse(new[] { "--level=1" }).ShowCollision);
    }

```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~LevelCollision"`
Expected: the build FAILS with `error CS0246: The type or namespace name 'LevelCollision' could not be found` (and
`CS1061` for `ViewerArgs.ShowCollision`).

- [ ] **Step 3: Build the collision mesh with the level**

`src/OniNextgen.Formats/Domain/LevelCollision.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// The level triangles characters collide with, in engine space (<see cref="OniSpace"/>), three corners per triangle.
/// <see cref="QuadCount"/> counts the quads that went in.
/// </summary>
public sealed record LevelCollision(Vector3[] Faces, int QuadCount)
{
    public static readonly LevelCollision Empty = new(Array.Empty<Vector3>(), 0);

    public int TriangleCount => Faces.Length / 3;
}

/// <summary>Builds a level's character collision mesh from its quads (docs/formats/collision.md §4, spec M3 §8.1).</summary>
public static class LevelCollisionBuilder
{
    /// <summary>
    /// A quad collides with characters unless it has one of these flags (mask 0x880F). Invisible quads stay in (blocker boxes,
    /// stair ramps); visible NoCharacterCollision quads (stair treads, console detail) stay out.
    /// </summary>
    public const GunkFlags NoCharacterCollision = GunkFlags.DoorFrame | GunkFlags.Ghost | GunkFlags.StairsUp
        | GunkFlags.StairsDown | GunkFlags.NoCollision | GunkFlags.NoCharacterCollision;

    public static bool Collides(GunkFlags flags) => (flags & NoCharacterCollision) == 0;

    /// <summary>
    /// Triangulates the colliding quads exactly like the render geometry (Triangle flag → corners 0, 1, 2; otherwise
    /// (0, 1, 2) and (0, 2, 3), same winding). Quads with out-of-range point indices are left out; the render geometry
    /// reports them.
    /// </summary>
    public static LevelCollision Build(EnvironmentData env)
    {
        var faces = new List<Vector3>();
        int quads = 0;
        foreach (var quad in env.Quads)
        {
            if (!Collides(quad.Flags)) continue;
            int corners = (quad.Flags & GunkFlags.Triangle) != 0 ? 3 : 4;
            bool valid = true;
            for (int c = 0; c < corners; c++) valid &= (uint)quad.Point(c) < (uint)env.Points.Length;
            if (!valid) continue;
            quads++;
            AddTriangle(faces, env, quad, 0, 1, 2);
            if (corners == 4) AddTriangle(faces, env, quad, 0, 2, 3);
        }
        return new LevelCollision(faces.ToArray(), quads);
    }

    private static void AddTriangle(List<Vector3> faces, EnvironmentData env, GunkQuad quad, int a, int b, int c)
    {
        if (OniSpace.ReverseWinding) (b, c) = (c, b);
        faces.Add(OniSpace.ToEngine(env.Points[quad.Point(a)]));
        faces.Add(OniSpace.ToEngine(env.Points[quad.Point(b)]));
        faces.Add(OniSpace.ToEngine(env.Points[quad.Point(c)]));
    }
}
```

Replace `src/OniNextgen.Formats/Domain/Level.cs` with:
```csharp
namespace OniNextgen.Formats.Domain;

public sealed class LoadOptions
{
    /// <summary>Throw on any format problem instead of recording it as an issue. Unresolved placeholders never throw.</summary>
    public bool Strict { get; init; }

    /// <summary>Called with 0..1 from the loading thread.</summary>
    public Action<float>? Progress { get; init; }
}

public sealed record LoadIssue(string Message);

/// <summary>A level ready for rendering and collision. Texture slots match the level's TXMA; null = missing or undecodable.</summary>
public sealed class Level
{
    public required int Number { get; init; }
    public required string Name { get; init; }
    public required LevelGeometry Geometry { get; init; }
    public required IReadOnlyList<Texture?> Textures { get; init; }
    public required IReadOnlyList<string?> TextureNames { get; init; }
    public required IReadOnlyList<LoadIssue> Issues { get; init; }
    public required IReadOnlyList<string> UnresolvedPlaceholders { get; init; }

    /// <summary>What characters collide with (milestone 3); empty unless the loader built it.</summary>
    public LevelCollision Collision { get; init; } = LevelCollision.Empty;

    public Texture? TextureFor(int index) => (uint)index < (uint)Textures.Count ? Textures[index] : null;
}
```

In `src/OniNextgen.Formats/Domain/LevelLoader.cs`, `Load`: after
```csharp
        var geometry = LevelGeometryBuilder.Build(env.Data, files.Level.FileName,
            options.Strict ? null : message => issues.Add(new LoadIssue(message)));
```
add
```csharp
        var collision = LevelCollisionBuilder.Build(env.Data);
```
and in the `return new Level { … }` initializer, after `UnresolvedPlaceholders = unresolved.Distinct().ToList(),` add
```csharp
            Collision = collision,
```

- [ ] **Step 4: The static body, the F9 view and `--collision` in the viewer**

Replace `game/src/LevelBuilder.cs` with (new: `BuiltLevel.Collision`, `CollisionSource`, `SetCollisionVisible`;
`LevelBuilder.LevelLayer`, `CollisionBody`, `CollisionView`; `Build` adds the body):
```csharp
using System.Collections.Generic;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Textures;
using OniTexture = OniNextgen.Formats.Domain.Texture;

namespace OniNextgen.Game;

/// <summary>One material per surface group. Texture is what Normal mode shows (a checkerboard when Missing).</summary>
public sealed record MaterialSlot(StandardMaterial3D Material, Texture2D Texture, bool Missing);

public sealed class BuiltLevel
{
    public required Node3D Root { get; init; }
    public required Aabb Bounds { get; init; }
    public required IReadOnlyList<MaterialSlot> Slots { get; init; }

    /// <summary>The static body characters collide with (spec M3 §3.2); its shape holds the level's collision triangles.</summary>
    public required StaticBody3D Collision { get; init; }
    public required LevelCollision CollisionSource { get; init; }

    private MeshInstance3D? _collisionView;

    public bool CollisionVisible => _collisionView?.Visible == true;

    /// <summary>The F9 view: every colliding triangle's edges in green, built on first use.</summary>
    public void SetCollisionVisible(bool visible)
    {
        if (visible && _collisionView is null)
        {
            _collisionView = LevelBuilder.CollisionView(CollisionSource);
            Root.AddChild(_collisionView);
        }
        if (_collisionView is not null) _collisionView.Visible = visible;
    }
}

/// <summary>Turns a decoded level into Godot meshes and unshaded materials showing texture × baked vertex light.</summary>
public static class LevelBuilder
{
    /// <summary>Multiplier for Oni's baked vertex light. 1: the light values already span the full range (see docs/formats/environment.md).</summary>
    public const float VertexLightScale = 1f;

    private const int SurfacesPerMesh = 200; // Godot allows at most 256 surfaces per mesh

    public static BuiltLevel Build(Level level)
    {
        var root = new Node3D { Name = $"Level{level.Number}" };
        var textures = new Dictionary<int, ImageTexture>();
        var checker = Checkerboard();
        var slots = new List<MaterialSlot>();
        Aabb? bounds = null;
        ArrayMesh? mesh = null;

        foreach (var group in level.Geometry.Groups)
        {
            if (mesh is null || mesh.GetSurfaceCount() >= SurfacesPerMesh)
            {
                mesh = new ArrayMesh();
                root.AddChild(new MeshInstance3D { Mesh = mesh, Name = $"Environment{root.GetChildCount()}" });
            }

            var vertices = new Vector3[group.Positions.Length];
            var uvs = new Vector2[group.Positions.Length];
            var colors = new Color[group.Positions.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                var p = group.Positions[i];
                vertices[i] = new Vector3(p.X, p.Y, p.Z);
                uvs[i] = new Vector2(group.Uvs[i].X, group.Uvs[i].Y);
                colors[i] = Color.Color8(group.Colors[i * 4], group.Colors[i * 4 + 1], group.Colors[i * 4 + 2], group.Colors[i * 4 + 3]);
                bounds = bounds is { } b ? b.Expand(vertices[i]) : new Aabb(vertices[i], Vector3.Zero);
            }

            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = vertices;
            arrays[(int)Mesh.ArrayType.TexUV] = uvs;
            arrays[(int)Mesh.ArrayType.Color] = colors;
            arrays[(int)Mesh.ArrayType.Index] = group.Indices;
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);

            var source = level.TextureFor(group.Material.TextureIndex);
            Texture2D albedo = source is null ? checker : GetTexture(textures, group.Material.TextureIndex, source);
            var material = CreateMaterial(group.Material, source, albedo);
            mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
            slots.Add(new MaterialSlot(material, albedo, source is null));
        }

        var collision = CollisionBody(level.Collision);
        root.AddChild(collision);
        return new BuiltLevel
        {
            Root = root, Bounds = bounds ?? new Aabb(), Slots = slots, Collision = collision, CollisionSource = level.Collision,
        };
    }

    /// <summary>Physics layer of level geometry; characters collide with it.</summary>
    public const uint LevelLayer = 1;

    /// <summary>
    /// One static body with one concave shape of all colliding triangles. Back faces collide: blocker boxes are two-sided
    /// and one-sided shells must not be passable from behind (docs/formats/collision.md §4).
    /// </summary>
    public static StaticBody3D CollisionBody(LevelCollision collision)
    {
        var body = new StaticBody3D { Name = "Collision", CollisionLayer = LevelLayer, CollisionMask = 0 };
        if (collision.TriangleCount == 0) return body;
        var faces = new Vector3[collision.Faces.Length];
        for (int i = 0; i < faces.Length; i++) faces[i] = new Vector3(collision.Faces[i].X, collision.Faces[i].Y, collision.Faces[i].Z);
        var shape = new ConcavePolygonShape3D { BackfaceCollision = true };
        shape.SetFaces(faces);
        body.AddChild(new CollisionShape3D { Shape = shape, Name = "Triangles" });
        return body;
    }

    /// <summary>The collision triangles' edges as green lines (unshaded; invisible blockers show as outlines).</summary>
    public static MeshInstance3D CollisionView(LevelCollision collision)
    {
        var lines = new Vector3[collision.Faces.Length * 2];
        for (int t = 0; t < collision.Faces.Length; t += 3)
        for (int e = 0; e < 3; e++)
        {
            var a = collision.Faces[t + e];
            var b = collision.Faces[t + (e + 1) % 3];
            lines[(t + e) * 2] = new Vector3(a.X, a.Y, a.Z);
            lines[(t + e) * 2 + 1] = new Vector3(b.X, b.Y, b.Z);
        }
        var mesh = new ArrayMesh();
        if (lines.Length > 0)
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = lines;
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Lines, arrays);
            mesh.SurfaceSetMaterial(0, new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(0.2f, 1f, 0.3f),
            });
        }
        return new MeshInstance3D { Mesh = mesh, Name = "CollisionView", Visible = false };
    }

    private static ImageTexture GetTexture(Dictionary<int, ImageTexture> cache, int index, OniTexture source)
    {
        if (cache.TryGetValue(index, out var existing)) return existing;
        var image = Image.CreateFromData(source.Width, source.Height, false, Image.Format.Rgba8, source.Rgba);
        image.GenerateMipmaps();
        return cache[index] = ImageTexture.CreateFromImage(image);
    }

    private static StandardMaterial3D CreateMaterial(MaterialKey key, OniTexture? source, Texture2D albedo)
    {
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            VertexColorIsSrgb = true,
            AlbedoTexture = albedo,
            AlbedoColor = new Color(VertexLightScale, VertexLightScale, VertexLightScale),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            CullMode = key.TwoSided ? BaseMaterial3D.CullModeEnum.Disabled : BaseMaterial3D.CullModeEnum.Back,
            TextureRepeat = Repeats(source),
        };

        bool additive = source is not null && (source.Flags & TextureFlags.AdditiveBlend) != 0;
        if (additive)
        {
            material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
            material.BlendMode = BaseMaterial3D.BlendModeEnum.Add;
        }
        else if (key.Transparent)
        {
            material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        }
        else if (source?.AlphaIsOpacity == true)
        {
            material.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
            material.AlphaScissorThreshold = 0.5f;
        }
        return material;
    }

    /// <summary>
    /// TXMP wrap flags (docs/formats/textures.md). StandardMaterial3D can only repeat or clamp both axes together, so a
    /// texture clamps only when both DisableUWrap and DisableVWrap are set. Single-axis clamping (under 100 textures,
    /// all in level geometry) keeps repeating; exact per-axis wrap needs a custom shader (milestone 7).
    /// </summary>
    public static bool Repeats(OniTexture? source) => source is null || source.RepeatU || source.RepeatV;

    public static ImageTexture Checkerboard()
    {
        var image = Image.CreateEmpty(64, 64, false, Image.Format.Rgba8);
        for (int y = 0; y < 64; y++)
        for (int x = 0; x < 64; x++)
            image.SetPixel(x, y, (x / 8 + y / 8) % 2 == 0 ? new Color(1, 0, 1) : new Color(0, 0, 0));
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }
}
```

Replace `game/src/ViewerArgs.cs` with:
```csharp
using System;
using System.Globalization;

namespace OniNextgen.Game;

/// <summary>
/// User arguments after "--": --level=N loads that level at start; --exit-after-load quits after loading
/// (exit code 0 = no issues, 3 = issues, 2 = failure); --print-levels prints the level list and quits;
/// --camera=x,y,z,yaw,pitch sets the free camera pose after the level is framed (metres, radians);
/// --screenshot=PATH saves a PNG of the view to PATH and quits (needs a window, not --headless); --settle=N waits N frames
/// before taking it (default 30; use a few hundred to read a steady FPS in the overlay).
/// Characters: --character=CLASS opens the Characters mode on that class (--character=all with --exit-after-load builds
/// every class and quits); --anim=NAME picks an animation (default: the idle) and plays it; --frame=N shows that frame,
/// paused; --orbit=yaw,pitch,distance sets the orbit camera (degrees, degrees, metres; yaw 0 looks at the character's front).
/// --collision shows the level's collision triangles (F9).
/// Pure C# (no Godot types) so the tests can compile it.
/// </summary>
public sealed record ViewerArgs(int? Level, bool ExitAfterLoad, bool PrintLevels, float[]? Camera = null, string? Screenshot = null,
    string? Character = null, string? Animation = null, int? Frame = null, float[]? Orbit = null, int SettleFrames = 30,
    bool ShowCollision = false)
{
    /// <summary>Running unattended: never open dialogs, quit with an exit code instead.</summary>
    public bool Batch => ExitAfterLoad || PrintLevels || Screenshot is not null;

    /// <summary>--character=all: build every character class (with --exit-after-load, a smoke run).</summary>
    public bool AllCharacters => Character == "all";

    public static ViewerArgs Parse(string[] args)
    {
        int? level = null, frame = null;
        int settle = 30;
        bool exitAfterLoad = false, printLevels = false, collision = false;
        float[]? camera = null, orbit = null;
        string? screenshot = null, character = null, animation = null;
        foreach (var arg in args)
        {
            if (arg.StartsWith("--level=", StringComparison.Ordinal) && int.TryParse(arg["--level=".Length..], out int n))
                level = n;
            else if (arg == "--exit-after-load")
                exitAfterLoad = true;
            else if (arg == "--print-levels")
                printLevels = true;
            else if (arg.StartsWith("--camera=", StringComparison.Ordinal) && ParseFloats(arg["--camera=".Length..], 5) is { } pose)
                camera = pose;
            else if (arg.StartsWith("--screenshot=", StringComparison.Ordinal) && arg.Length > "--screenshot=".Length)
                screenshot = arg["--screenshot=".Length..];
            else if (arg.StartsWith("--character=", StringComparison.Ordinal) && arg.Length > "--character=".Length)
                character = arg["--character=".Length..];
            else if (arg.StartsWith("--anim=", StringComparison.Ordinal) && arg.Length > "--anim=".Length)
                animation = arg["--anim=".Length..];
            else if (arg.StartsWith("--frame=", StringComparison.Ordinal) && int.TryParse(arg["--frame=".Length..], out int f) && f >= 0)
                frame = f;
            else if (arg.StartsWith("--orbit=", StringComparison.Ordinal) && ParseFloats(arg["--orbit=".Length..], 3) is { } o)
                orbit = o;
            else if (arg.StartsWith("--settle=", StringComparison.Ordinal) && int.TryParse(arg["--settle=".Length..], out int s) && s > 0)
                settle = s;
            else if (arg == "--collision")
                collision = true;
        }
        return new ViewerArgs(level, exitAfterLoad, printLevels, camera, screenshot, character, animation, frame, orbit, settle,
            collision);
    }

    private static float[]? ParseFloats(string text, int count)
    {
        var parts = text.Split(',');
        if (parts.Length != count) return null;
        var values = new float[count];
        for (int i = 0; i < count; i++)
            if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i])) return null;
        return values;
    }
}
```

In `game/src/Main.cs`:
- in `_UnhandledInput`, before `            case Key.F12:` add
```csharp
            case Key.F9 when _level is not null:
                _level.SetCollisionVisible(!_level.CollisionVisible);
                break;
```
- in `LoadLevelAsync`, in the `GD.Print($"level {number} …")` expression, after the line
  `$"{level.Textures.Count} textures ({level.Textures.Count(t => t is null)} missing), " +` add
```csharp
                     $"{level.Collision.TriangleCount} collision triangles, " +
```
- at the end of `ShowLevel`, after the `if (_args.Camera is [var x, …]) _camera.SetPose(…);` line, add
```csharp
        if (_args.ShowCollision) _level.SetCollisionVisible(true);
```

In `game/src/DebugOverlay.cs`, replace the help line `"F4 characters on/off · F5 labels · F6 start only · F7 character lighting";` with
```csharp
        "F4 characters on/off · F5 labels · F6 start only · F7 character lighting · F9 collision";
```

- [ ] **Step 5: Run the tests and the real-data checks**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`
Expected: all pass (LevelCollisionTests 15, ViewerArgsTests 11).
Run: `dotnet test --filter "FullyQualifiedName~LevelCollisionRealDataTests"`
Expected: PASS, 2 tests (about 3 s).
Run: `dotnet build game/OniNextgen.Game.csproj`
Expected: `0 Error(s)`.

- [ ] **Step 6: Check the viewer**

```bash
bash scripts/viewer-smoke.sh
ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- --level=1 --camera=-109.69,-32.8,-15.61,3.0078,-0.15 --collision \
  --screenshot="$SHOTS/t8-ae1-collision.png"
```
Expected: 30 smoke lines, exit 0; every level line now contains `collision triangles` (AE level 1: `41839 collision
triangles`, level 8: 56802; each level still loads in well under a second). The screenshot shows Konoko at the level 1
player start with green triangle edges on the floor and walls; open it and check that the green lines lie on the
floor and walls (no offset, no mirroring).

- [ ] **Step 7: Commit**

```bash
git add src/OniNextgen.Formats tests/OniNextgen.Formats.Tests game/src
git commit -m "Build each level's character collision mesh (mask 0x880F) and its static body; F9 shows it" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 9: Automated Play: Godot collision world, spring-arm camera, `--play --input`

Konoko under the controller in a real level, driven by a script (spec §3.2–3.4): `GodotCollisionWorld` implements
`ICollisionWorld` on Godot physics (a floating capsule swept with `MoveAndCollide` and slid along what it hits; five
downward rays over the 3×3-unit foot square accepting `|normal.y| ≥ 0.5`; an overlap query for `Fits`), `PlayCamera`
orbits a point 1.45 m above her feet with a `SpringArm3D` sphere cast that shortens the arm when level geometry is
behind it (Done-when 4) and follows her smoothly, and `PlayMode` steps the controller once per physics tick (Godot's
default 60 Hz), feeds `CharacterPoser`, and renders interpolated between the last two ticks. The spawn waits up to 10
ticks for the level's static body to join the physics space. `--play --input=SCRIPT` makes an unattended run: at the
script's end it freezes for `--screenshot`, or reports where she ended up; `--orbit` sets the play camera relative to
her facing and `--spawn` starts her elsewhere (used for the stairs climb in Task 11). The placed player-start
character is hidden while she is played. Interactive input comes in Task 10; here a run without `--input` just stands.

**Files:**
- Create: `src/OniNextgen.Simulation/InputScript.cs`, `game/src/GodotCollisionWorld.cs`, `game/src/PlayCamera.cs`, `game/src/PlayMode.cs`
- Modify: `game/src/ViewerArgs.cs` (replace), `game/src/Main.cs` (edits), `game/src/DebugOverlay.cs` (edits), `game/src/LevelCharacterLayer.cs` (edits)
- Test: `tests/OniNextgen.Formats.Tests/Simulation/InputScriptTests.cs`, `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs` (edits)

**Interfaces:**
- Consumes: `PlayerLoader.Load`, `PlayerSetup.CreateController(position, facing)`, `CharacterController` (`Step`, `PlaceOnFloor`, `InterpolatedPosition`, `InterpolatedFacing`, `Mode`, `Animation`, `PoseFrame`, `OnFloor`, `VerticalVelocity`, `Velocity`, `Varient`, `Position`, `Facing`), `CharacterPoser`, `MovementIntent.FromCamera`, `BoxCollisionWorld.FootHalfSize` (Tasks 2–7); `LevelBuilder.LevelLayer` (Task 8); milestone 2's `CharacterBuilder.Prepare/Instantiate`, `BuiltCharacter` (`Root`, `Apply(Pose)`, `Assets.SetLit`), `LevelCharacterLayer`, `DebugOverlay`, `Main` (`_characterTextures`, `_charactersLit`, `Fail`, `_screenshotCountdown`).
- Produces:
  - `sealed class InputScript` with `const int TicksPerSecond = 60`, `static IReadOnlyList<string> Actions`, `string Text`, `int TotalTicks`, `int StepCount`, `static InputScript Parse(string text)` (throws `FormatException` naming the step), `MovementIntent At(int tick, float cameraYaw)`.
  - `sealed class GodotCollisionWorld : ICollisionWorld` with `GodotCollisionWorld(Node parent)`, `const uint CharacterLayer = 2`, `const float FloorNormalY = 0.5f`, `CharacterBody3D Body`, `void Free()`.
  - `partial class PlayCamera : Node3D` with `float Yaw`, `float Pitch`, `float Distance`, `bool Current`, `Camera3D View`, `float ArmLength`, `void Reset(Vector3 target, float facing)`, `void Orbit(float yaw, float pitch, float distance)`, `void Look(Vector2 mouseDelta)`, `void Zoom(int steps)`, `void Follow(Vector3 target, double delta)`, `void IgnoreBody(CollisionObject3D body)`.
  - `partial class PlayMode : Node3D` with `event Action? ScriptFinished`, `bool Active`, `bool Paused`, `CharacterController? Controller`, `PlayerSetup? Setup`, `PlayCamera Camera`, `InputScript? Script`, `string Status`, `void Start(PlayerSetup setup, Dictionary<OniTexture, ImageTexture> textures, InputScript? script, float[]? orbit = null, float[]? spawn = null)`, `void Stop()`, `void SetLit(bool lit)`.
  - `ViewerArgs`: `bool Play` (`--play`), `string? Input` (`--input=`), `float[]? Spawn` (`--spawn=x,y,z,facing`), `bool ScriptedPlay`; `Batch` includes scripted Play.
  - `DebugOverlay.PlayStatus` (`Func<string?>?`); `LevelCharacterLayer.SetPlayerHidden(bool)`.
  - Log lines: `play: <class> at <x, y, z> facing <deg>°, 112 movement animations, script of N ticks` and, without a screenshot, `play: <Status> · script finished`.

- [ ] **Step 1: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Simulation/InputScriptTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

public class InputScriptTests
{
    [Fact]
    public void Steps_last_their_duration_and_combine_actions()
    {
        var script = InputScript.Parse("wait:1s, forward:0.5s,forward+jump:3t,jump,right+sprint:250ms");
        Assert.Equal(5, script.StepCount);
        Assert.Equal(60 + 30 + 3 + 1 + 15, script.TotalTicks);
        Assert.Equal(MovementIntent.None, script.At(59, 0));
        Assert.Equal(new MovementIntent(new Vector2(0, -1)), script.At(60, 0));
        Assert.Equal(new MovementIntent(new Vector2(0, -1), Jump: true), script.At(90, 0));
        Assert.Equal(new MovementIntent(Vector2.Zero, Jump: true), script.At(93, 0));
        var dash = script.At(94, 0);
        Assert.Equal(new Vector2(1, 0), dash.Direction);
        Assert.True(dash.Sprint);
        Assert.Equal(MovementIntent.None, script.At(109, 0));
    }

    [Fact]
    public void Directions_follow_the_camera_yaw()
    {
        var script = InputScript.Parse("forward:1t,back+left:1t");
        ControllerCoreTests.AssertClose(new Vector2(-1, 0), script.At(0, MathF.PI / 2).Direction);
        ControllerCoreTests.AssertClose(Vector2.Normalize(new Vector2(-1, 1)), script.At(1, 0).Direction);
    }

    [Fact]
    public void Opposite_directions_cancel_and_diagonals_are_not_faster()
    {
        var script = InputScript.Parse("forward+back:1t,left+right:1t,forward+right:1t");
        Assert.False(script.At(0, 0).Moving);
        Assert.False(script.At(1, 0).Moving);
        Assert.Equal(1, script.At(2, 0.7f).Direction.Length(), 4);
    }

    [Theory]
    [InlineData("fly:1s", "unknown action 'fly' in step 'fly:1s' (known: wait, forward, back, left, right, walk, sprint, jump, crouch)")]
    [InlineData("forward:3", "duration '3' in step 'forward:3' needs a unit: s, ms or t")]
    [InlineData("forward:xs", "bad duration 'xs' in step 'forward:xs'")]
    [InlineData("forward:1ms", "duration '1ms' in step 'forward:1ms' is shorter than one tick")]
    [InlineData("forward,,jump", "empty step in input script 'forward,,jump'")]
    public void Bad_scripts_name_the_step(string text, string message)
    {
        var ex = Assert.Throws<FormatException>(() => InputScript.Parse(text));
        Assert.Equal(message, ex.Message);
    }
}
```

In `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs`:
- add two cases to `Malformed_values_are_ignored`, after `    [InlineData("--settle=0")]`:
```csharp
    [InlineData("--spawn=1,2,3")]
    [InlineData("--input=")]
```
- insert before the `[Fact]` line of `Character_all_is_the_smoke_run`:
```csharp
    [Fact]
    public void Play_with_an_input_script_is_an_unattended_run()
    {
        var args = ViewerArgs.Parse(new[] { "--level=1", "--play", "--input=wait:1s,forward:3s", "--settle=300", "--spawn=-521,0,-570,0" });
        Assert.True(args.Play);
        Assert.Equal("wait:1s,forward:3s", args.Input);
        Assert.True(args.ScriptedPlay);
        Assert.True(args.Batch);
        Assert.Equal(new[] { -521f, 0f, -570f, 0f }, args.Spawn);
        var interactive = ViewerArgs.Parse(new[] { "--level=1", "--play" });
        Assert.False(interactive.ScriptedPlay);
        Assert.False(interactive.Batch);
    }

```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~InputScriptTests|FullyQualifiedName~ViewerArgsTests"`
Expected: the build FAILS with `error CS0103: The name 'InputScript' does not exist in the current context` and
`CS1061` for `ViewerArgs.Play`, `Input`, `ScriptedPlay`, `Spawn`.

- [ ] **Step 3: Write the input script and the arguments**

`src/OniNextgen.Simulation/InputScript.cs`:
```csharp
using System.Globalization;

namespace OniNextgen.Simulation;

/// <summary>
/// Scripted input for automated play (spec §3.4 "--input=forward:3s,jump"). A script is a comma-separated list of steps
/// <c>action[+action…][:duration]</c>. Actions: <c>wait</c>, <c>forward</c>, <c>back</c>, <c>left</c>, <c>right</c>
/// (relative to the camera, like W/S/A/D), <c>walk</c>, <c>sprint</c>, <c>jump</c>, <c>crouch</c> (held during the step).
/// Durations: <c>3s</c>, <c>0.5s</c>, <c>250ms</c> or <c>20t</c> (ticks); the default is one tick, so <c>jump</c> alone
/// is a tap.
/// </summary>
public sealed class InputScript
{
    public const int TicksPerSecond = 60;

    /// <summary>The action names, in the order error messages list them.</summary>
    public static readonly IReadOnlyList<string> Actions = new[]
    {
        "wait", "forward", "back", "left", "right", "walk", "sprint", "jump", "crouch",
    };

    private readonly List<(HashSet<string> Actions, int Ticks)> _steps;

    private InputScript(List<(HashSet<string>, int)> steps, string text)
    {
        _steps = steps;
        Text = text;
        TotalTicks = steps.Sum(s => s.Item2);
    }

    public string Text { get; }
    public int TotalTicks { get; }
    public int StepCount => _steps.Count;

    /// <exception cref="FormatException">An unknown action, a bad duration or an empty step; the message names the step.</exception>
    public static InputScript Parse(string text)
    {
        var steps = new List<(HashSet<string>, int)>();
        foreach (var raw in text.Split(','))
        {
            string step = raw.Trim();
            if (step.Length == 0) throw new FormatException($"empty step in input script '{text}'");
            int colon = step.IndexOf(':');
            string names = colon < 0 ? step : step[..colon];
            int ticks = colon < 0 ? 1 : ParseDuration(step[(colon + 1)..], step);
            var actions = new HashSet<string>(names.Split('+').Select(n => n.Trim()), StringComparer.Ordinal);
            foreach (var a in actions)
                if (!Actions.Contains(a))
                    throw new FormatException($"unknown action '{a}' in step '{step}' (known: {string.Join(", ", Actions)})");
            steps.Add((actions, ticks));
        }
        return new InputScript(steps, text);
    }

    /// <summary>
    /// The intent at <paramref name="tick"/> (0-based) with directions relative to <paramref name="cameraYaw"/>; no input
    /// after the end.
    /// </summary>
    public MovementIntent At(int tick, float cameraYaw)
    {
        foreach (var (actions, ticks) in _steps)
        {
            if (tick < ticks)
            {
                float forward = (actions.Contains("forward") ? 1 : 0) - (actions.Contains("back") ? 1 : 0);
                float right = (actions.Contains("right") ? 1 : 0) - (actions.Contains("left") ? 1 : 0);
                return new MovementIntent(MovementIntent.FromCamera(forward, right, cameraYaw),
                    Walk: actions.Contains("walk"), Sprint: actions.Contains("sprint"),
                    Jump: actions.Contains("jump"), Crouch: actions.Contains("crouch"));
            }
            tick -= ticks;
        }
        return MovementIntent.None;
    }

    private static int ParseDuration(string text, string step)
    {
        double value;
        double scale;
        if (text.EndsWith("ms", StringComparison.Ordinal)) (value, scale) = (Number(text[..^2]), TicksPerSecond / 1000.0);
        else if (text.EndsWith('s')) (value, scale) = (Number(text[..^1]), TicksPerSecond);
        else if (text.EndsWith('t')) (value, scale) = (Number(text[..^1]), 1);
        else throw new FormatException($"duration '{text}' in step '{step}' needs a unit: s, ms or t");
        int ticks = (int)Math.Round(value * scale);
        if (ticks < 1) throw new FormatException($"duration '{text}' in step '{step}' is shorter than one tick");
        return ticks;

        double Number(string n) => double.TryParse(n, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0
            ? v
            : throw new FormatException($"bad duration '{text}' in step '{step}'");
    }
}
```

Replace `game/src/ViewerArgs.cs` with:
```csharp
using System;
using System.Globalization;

namespace OniNextgen.Game;

/// <summary>
/// User arguments after "--": --level=N loads that level at start; --exit-after-load quits after loading
/// (exit code 0 = no issues, 3 = issues, 2 = failure); --print-levels prints the level list and quits;
/// --camera=x,y,z,yaw,pitch sets the free camera pose after the level is framed (metres, radians);
/// --screenshot=PATH saves a PNG of the view to PATH and quits (needs a window, not --headless); --settle=N waits N frames
/// before taking it (default 30; use a few hundred to read a steady FPS in the overlay).
/// Characters: --character=CLASS opens the Characters mode on that class (--character=all with --exit-after-load builds
/// every class and quits); --anim=NAME picks an animation (default: the idle) and plays it; --frame=N shows that frame,
/// paused; --orbit=yaw,pitch,distance sets the orbit camera (degrees, degrees, metres; yaw 0 looks at the character's front).
/// Play (milestone 3): --play with --level=N plays that level from its player start; --input=SCRIPT drives Konoko with a
/// scripted input (see InputScript) and makes the run unattended: when the script ends it either takes the --screenshot
/// (the character freezes first) or reports the run, both after --settle frames. In Play, --orbit sets the play camera
/// relative to Konoko's facing (yaw 0 = behind her); --spawn=x,y,z,facing starts her elsewhere (Oni units, degrees),
/// e.g. at the foot of a staircase. --collision shows the level's collision triangles (F9).
/// Pure C# (no Godot types) so the tests can compile it.
/// </summary>
public sealed record ViewerArgs(int? Level, bool ExitAfterLoad, bool PrintLevels, float[]? Camera = null, string? Screenshot = null,
    string? Character = null, string? Animation = null, int? Frame = null, float[]? Orbit = null, int SettleFrames = 30,
    bool ShowCollision = false, bool Play = false, string? Input = null, float[]? Spawn = null)
{
    /// <summary>Running unattended: never open dialogs, quit with an exit code instead.</summary>
    public bool Batch => ExitAfterLoad || PrintLevels || Screenshot is not null || ScriptedPlay;

    /// <summary>--play with --input: an automated Play run.</summary>
    public bool ScriptedPlay => Play && Input is not null;

    /// <summary>--character=all: build every character class (with --exit-after-load, a smoke run).</summary>
    public bool AllCharacters => Character == "all";

    public static ViewerArgs Parse(string[] args)
    {
        int? level = null, frame = null;
        int settle = 30;
        bool exitAfterLoad = false, printLevels = false, collision = false, play = false;
        float[]? camera = null, orbit = null, spawn = null;
        string? screenshot = null, character = null, animation = null, input = null;
        foreach (var arg in args)
        {
            if (arg.StartsWith("--level=", StringComparison.Ordinal) && int.TryParse(arg["--level=".Length..], out int n))
                level = n;
            else if (arg == "--exit-after-load")
                exitAfterLoad = true;
            else if (arg == "--print-levels")
                printLevels = true;
            else if (arg.StartsWith("--camera=", StringComparison.Ordinal) && ParseFloats(arg["--camera=".Length..], 5) is { } pose)
                camera = pose;
            else if (arg.StartsWith("--screenshot=", StringComparison.Ordinal) && arg.Length > "--screenshot=".Length)
                screenshot = arg["--screenshot=".Length..];
            else if (arg.StartsWith("--character=", StringComparison.Ordinal) && arg.Length > "--character=".Length)
                character = arg["--character=".Length..];
            else if (arg.StartsWith("--anim=", StringComparison.Ordinal) && arg.Length > "--anim=".Length)
                animation = arg["--anim=".Length..];
            else if (arg.StartsWith("--frame=", StringComparison.Ordinal) && int.TryParse(arg["--frame=".Length..], out int f) && f >= 0)
                frame = f;
            else if (arg.StartsWith("--orbit=", StringComparison.Ordinal) && ParseFloats(arg["--orbit=".Length..], 3) is { } o)
                orbit = o;
            else if (arg.StartsWith("--settle=", StringComparison.Ordinal) && int.TryParse(arg["--settle=".Length..], out int s) && s > 0)
                settle = s;
            else if (arg == "--collision")
                collision = true;
            else if (arg == "--play")
                play = true;
            else if (arg.StartsWith("--input=", StringComparison.Ordinal) && arg.Length > "--input=".Length)
                input = arg["--input=".Length..];
            else if (arg.StartsWith("--spawn=", StringComparison.Ordinal) && ParseFloats(arg["--spawn=".Length..], 4) is { } at)
                spawn = at;
        }
        return new ViewerArgs(level, exitAfterLoad, printLevels, camera, screenshot, character, animation, frame, orbit, settle,
            collision, play, input, spawn);
    }

    private static float[]? ParseFloats(string text, int count)
    {
        var parts = text.Split(',');
        if (parts.Length != count) return null;
        var values = new float[count];
        for (int i = 0; i < count; i++)
            if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i])) return null;
        return values;
    }
}
```

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~InputScriptTests|FullyQualifiedName~ViewerArgsTests"`
Expected: PASS (InputScriptTests 8, ViewerArgsTests 14).

- [ ] **Step 4: The Godot collision world and the camera**

`game/src/GodotCollisionWorld.cs`:
```csharp
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Simulation;
using OniVector3 = System.Numerics.Vector3;

namespace OniNextgen.Game;

/// <summary>
/// The controller's collision world on Godot physics (spec §3.2). Moves sweep a capsule body against the level's static
/// body and slide along what they hit; the floor is found with five downward rays over the 3×3-unit square at the feet
/// (Oni's floor test), accepting surfaces up to 60° steep (|normal.y| ≥ 0.5, the data's floor/wall split). The controller
/// works in Oni units; this class converts with <see cref="OniSpace.Scale"/> at the boundary.
/// </summary>
public sealed class GodotCollisionWorld : ICollisionWorld
{
    /// <summary>Physics layer of characters; level geometry is <see cref="LevelBuilder.LevelLayer"/>.</summary>
    public const uint CharacterLayer = 2;

    /// <summary>Normals with |y| at least this are floors (60° from horizontal).</summary>
    public const float FloorNormalY = 0.5f;

    private const int MaxSlides = 4;

    private readonly CharacterBody3D _body;
    private readonly CapsuleShape3D _capsule = new();
    private readonly CapsuleShape3D _probe = new();
    private CharacterShape _shape;

    /// <summary>Adds the character's collision body under <paramref name="parent"/>.</summary>
    public GodotCollisionWorld(Node parent)
    {
        _body = new CharacterBody3D
        {
            Name = "PlayerCollision",
            CollisionLayer = CharacterLayer,
            CollisionMask = LevelBuilder.LevelLayer,
            MotionMode = CharacterBody3D.MotionModeEnum.Floating,
        };
        _body.AddChild(new CollisionShape3D { Shape = _capsule, Name = "Capsule" });
        parent.AddChild(_body);
    }

    public CharacterBody3D Body => _body;

    public void Free() => _body.QueueFree();

    public CollisionMove Move(OniVector3 feet, OniVector3 delta, CharacterShape shape)
    {
        Configure(_capsule, shape);
        _shape = shape;
        _body.GlobalPosition = Center(feet, shape);
        var motion = ToEngine(delta);
        bool wall = false, ceiling = false, floor = false;
        for (int i = 0; i < MaxSlides && motion.LengthSquared() > 1e-12f; i++)
        {
            var hit = _body.MoveAndCollide(motion);
            if (hit is null) break;
            var normal = hit.GetNormal();
            if (normal.Y <= -FloorNormalY) ceiling = true;
            else if (normal.Y >= FloorNormalY) floor = true;
            else wall = true;
            motion = hit.GetRemainder().Slide(normal);
        }
        return new CollisionMove(Feet(_body.GlobalPosition, shape), wall, ceiling, floor);
    }

    public float? FindFloor(OniVector3 feet, float above, float below)
    {
        var space = _body.GetWorld3D().DirectSpaceState;
        float half = BoxCollisionWorld.FootHalfSize;
        float? best = null;
        foreach (var (dx, dz) in new[] { (0f, 0f), (-half, -half), (half, -half), (-half, half), (half, half) })
        {
            var from = ToEngine(new OniVector3(feet.X + dx, feet.Y + above, feet.Z + dz));
            var to = ToEngine(new OniVector3(feet.X + dx, feet.Y - below, feet.Z + dz));
            var query = PhysicsRayQueryParameters3D.Create(from, to, LevelBuilder.LevelLayer);
            query.HitBackFaces = true;
            var hit = space.IntersectRay(query);
            if (hit.Count == 0) continue;
            var normal = (Vector3)hit["normal"];
            if (Mathf.Abs(normal.Y) < FloorNormalY) continue;
            float y = ((Vector3)hit["position"]).Y / OniSpace.Scale;
            if (best is null || y > best) best = y;
        }
        return best;
    }

    public bool Fits(OniVector3 feet, CharacterShape shape)
    {
        Configure(_probe, shape);
        var query = new PhysicsShapeQueryParameters3D
        {
            Shape = _probe,
            Transform = new Transform3D(Basis.Identity, Center(feet, shape)),
            CollisionMask = LevelBuilder.LevelLayer,
        };
        return _body.GetWorld3D().DirectSpaceState.IntersectShape(query, 1).Count == 0;
    }

    private static void Configure(CapsuleShape3D capsule, CharacterShape shape)
    {
        float radius = shape.Radius * OniSpace.Scale, height = (shape.Top - shape.Bottom) * OniSpace.Scale;
        if (capsule.Radius != radius) capsule.Radius = radius;
        if (capsule.Height != height) capsule.Height = height;
    }

    private static Vector3 Center(OniVector3 feet, CharacterShape shape) =>
        ToEngine(feet) + new Vector3(0, (shape.Bottom + shape.Top) / 2 * OniSpace.Scale, 0);

    private static OniVector3 Feet(Vector3 center, CharacterShape shape)
    {
        var p = center - new Vector3(0, (shape.Bottom + shape.Top) / 2 * OniSpace.Scale, 0);
        return new OniVector3(p.X, p.Y, p.Z) / OniSpace.Scale;
    }

    private static Vector3 ToEngine(OniVector3 v)
    {
        var e = OniSpace.ToEngine(v);
        return new Vector3(e.X, e.Y, e.Z);
    }
}
```

`game/src/PlayCamera.cs`:
```csharp
using Godot;

namespace OniNextgen.Game;

/// <summary>
/// The third-person camera of Play (spec §3.3): it orbits a point above Konoko, a spring arm (a sphere cast from the
/// target toward the camera) shortens when level geometry is behind it, and the target follows her smoothly. Mouse look
/// is applied directly (no smoothing). Yaw follows Godot's convention: the camera looks along (−sin yaw, 0, −cos yaw).
/// </summary>
public partial class PlayCamera : Node3D
{
    public const float MinPitch = -1.3f, MaxPitch = 0.7f;
    public const float MinDistance = 1f, MaxDistance = 8f;
    public const float MouseSensitivity = 0.003f;

    /// <summary>How fast the orbit point catches up with the target, per second (horizontal, vertical).</summary>
    public const float FollowRate = 18f, FollowRateVertical = 10f;

    private readonly SpringArm3D _arm = new()
    {
        Name = "SpringArm",
        Shape = new SphereShape3D { Radius = 0.25f },
        CollisionMask = LevelBuilder.LevelLayer,
        Margin = 0.05f,
    };
    private readonly Camera3D _camera = new() { Name = "Camera", Near = 0.05f, Far = 2000f, Fov = 70f };
    private bool _placed;

    public float Yaw { get; private set; }
    public float Pitch { get; private set; } = -0.25f;
    public float Distance { get; private set; } = 3.5f;

    public bool Current
    {
        get => _camera.Current;
        set => _camera.Current = value;
    }

    /// <summary>The camera itself (for its global pose).</summary>
    public Camera3D View => _camera;

    /// <summary>How far the spring arm is extended now (shorter than <see cref="Distance"/> when a wall is behind).</summary>
    public float ArmLength => _arm.GetHitLength();

    public override void _Ready()
    {
        AddChild(_arm);
        _arm.AddChild(_camera);
        Apply();
    }

    /// <summary>Puts the camera behind a character facing <paramref name="facing"/> (Oni yaw: forward = (sin, 0, cos)).</summary>
    public void Reset(Vector3 target, float facing)
    {
        // The camera looks along (−sin yaw, −cos yaw); looking along her forward (sin f, cos f) means yaw = f + π.
        Orbit(facing + Mathf.Pi, -0.25f, 3.5f);
        Position = target;
        _placed = true;
    }

    public void Orbit(float yaw, float pitch, float distance)
    {
        Yaw = Mathf.Wrap(yaw, -Mathf.Pi, Mathf.Pi);
        Pitch = Mathf.Clamp(pitch, MinPitch, MaxPitch);
        Distance = Mathf.Clamp(distance, MinDistance, MaxDistance);
        Apply();
    }

    public void Look(Vector2 mouseDelta) =>
        Orbit(Yaw - mouseDelta.X * MouseSensitivity, Pitch - mouseDelta.Y * MouseSensitivity, Distance);

    public void Zoom(int steps) => Orbit(Yaw, Pitch, Distance * Mathf.Pow(1.15f, steps));

    /// <summary>Moves the orbit point toward <paramref name="target"/> (exponential smoothing; the first call snaps).</summary>
    public void Follow(Vector3 target, double delta)
    {
        if (!_placed)
        {
            Position = target;
            _placed = true;
            return;
        }
        float h = 1 - Mathf.Exp(-FollowRate * (float)delta), v = 1 - Mathf.Exp(-FollowRateVertical * (float)delta);
        Position = new Vector3(Mathf.Lerp(Position.X, target.X, h), Mathf.Lerp(Position.Y, target.Y, v), Mathf.Lerp(Position.Z, target.Z, h));
    }

    /// <summary>Excludes the character's own body from the spring arm's cast.</summary>
    public void IgnoreBody(CollisionObject3D body) => _arm.AddExcludedObject(body.GetRid());

    private void Apply()
    {
        Rotation = new Vector3(Pitch, Yaw, 0);
        _arm.SpringLength = Distance;
    }
}
```

- [ ] **Step 5: Play**

`game/src/PlayMode.cs`:
```csharp
using System;
using System.Collections.Generic;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Simulation;
using OniTexture = OniNextgen.Formats.Domain.Texture;

namespace OniNextgen.Game;

/// <summary>
/// Play (spec §3.4): Konoko under the movement controller in a loaded level. The controller steps once per physics tick
/// (60 Hz) with input from an <see cref="InputScript"/>; rendering interpolates between the last two ticks.
/// </summary>
public partial class PlayMode : Node3D
{
    /// <summary>The orbit point, in metres above the feet (above the pelvis), times the body scale.</summary>
    public const float CameraTargetHeight = 1.45f;

    /// <summary>When the spring arm is shorter than this (metres), the camera is inside Konoko and she is hidden.</summary>
    public const float HideWithin = 0.6f;

    /// <summary>How far below the placement the spawn looks for a floor, in units.</summary>
    public const float SpawnSearch = 50f;

    /// <summary>Physics ticks to wait for the level's static body before giving up on the floor (she then falls).</summary>
    private const int SpawnTicks = 10;

    private PlayCamera _camera = null!;
    private PlayerSetup? _setup;
    private CharacterController? _controller;
    private CharacterPoser? _poser;
    private GodotCollisionWorld? _world;
    private BuiltCharacter? _built;
    private InputScript? _script;
    private int _scriptTick;
    private int _spawnTicks;
    private bool _placed;

    /// <summary>Raised once, on the tick the input script ends.</summary>
    public event Action? ScriptFinished;

    public bool Active => _controller is not null;

    /// <summary>The character freezes (F8 free camera, the level picker, a scripted screenshot).</summary>
    public bool Paused { get; set; }

    public CharacterController? Controller => _controller;
    public PlayerSetup? Setup => _setup;
    public PlayCamera Camera => _camera;
    public InputScript? Script => _script;

    public override void _Ready()
    {
        _camera = new PlayCamera { Name = "PlayCamera" };
        AddChild(_camera);
    }

    /// <summary>
    /// Spawns the player at the level's player start, or at <paramref name="spawn"/> (x, y, z in Oni units, facing in degrees).
    /// <paramref name="orbit"/>: yaw relative to her facing, pitch (degrees), distance (m).
    /// </summary>
    public void Start(PlayerSetup setup, Dictionary<OniTexture, ImageTexture> textures, InputScript? script, float[]? orbit = null,
        float[]? spawn = null)
    {
        Stop();
        _setup = setup;
        _controller = spawn is [var x, var y, var z, var facing]
            ? setup.CreateController(new System.Numerics.Vector3(x, y, z), Mathf.DegToRad(facing))
            : setup.CreateController();
        _world = new GodotCollisionWorld(this);
        _camera.IgnoreBody(_world.Body);
        _poser = new CharacterPoser(_controller);
        _built = CharacterBuilder.Instantiate(CharacterBuilder.Prepare(setup.Character, textures));
        _built.Root.Name = "Player";
        AddChild(_built.Root);
        _script = script;
        _scriptTick = 0;
        _spawnTicks = 0;
        _placed = false;
        Paused = false;
        _camera.Reset(Target(_controller.Position), _controller.Facing);
        if (orbit is [var yaw, var pitch, var distance])
            _camera.Orbit(_camera.Yaw + Mathf.DegToRad(yaw), Mathf.DegToRad(pitch), distance);
        _camera.Current = true;
        Render(1, 0);
    }

    public void Stop()
    {
        _built?.Root.QueueFree();
        _world?.Free();
        _built = null;
        _world = null;
        _controller = null;
        _poser = null;
        _setup = null;
        _script = null;
        _camera.Current = false;
    }

    public void SetLit(bool lit) => _built?.Assets.SetLit(lit);

    public override void _PhysicsProcess(double delta)
    {
        if (_controller is null || _world is null || _poser is null || Paused) return;
        if (!_placed)
        {
            // The level's static body joins the physics space with the scene; give it a few ticks before deciding she falls.
            _placed = _controller.PlaceOnFloor(_world, SpawnSearch) || ++_spawnTicks >= SpawnTicks;
            if (!_placed) return;
        }
        var intent = _script?.At(_scriptTick, _camera.Yaw) ?? MovementIntent.None;
        _controller.Step(intent, _world);
        _poser.Update(_controller);
        if (_script is not null && ++_scriptTick == _script.TotalTicks) ScriptFinished?.Invoke();
    }

    public override void _Process(double delta)
    {
        if (_controller is null) return;
        Render(Paused ? 1 : (float)Engine.GetPhysicsInterpolationFraction(), delta);
    }

    /// <summary>The overlay line: movement state, animation and frame, floor contact, speed.</summary>
    public string Status
    {
        get
        {
            if (_controller is not { } c) return "";
            float speed = c.Velocity.Length() * OniSpace.Scale * InputScript.TicksPerSecond;
            return $"play: {c.Mode} · {c.Animation.ShortName} {c.PoseFrame + 1}/{c.Animation.FrameCount} · " +
                   $"{(c.OnFloor ? "on floor" : $"in air, {c.VerticalVelocity:0.00} u/tick")} · {speed:0.0} m/s" +
                   (c.Varient != Formats.Templates.AnimationVarient.None ? $" · {c.Varient}" : "") +
                   $" · feet {c.Position.X:0} {c.Position.Y:0.0} {c.Position.Z:0}" +
                   $" · arm {_camera.ArmLength:0.0}/{_camera.Distance:0.0} m{(Paused ? " · paused" : "")}";
        }
    }

    private void Render(float alpha, double delta)
    {
        var c = _controller!;
        var feet = OniSpace.ToEngine(c.InterpolatedPosition(alpha));
        _built!.Root.Position = new Vector3(feet.X, feet.Y, feet.Z);
        _built.Root.Quaternion = new Quaternion(Vector3.Up, c.InterpolatedFacing(alpha));
        _built.Apply(_poser!.Interpolated(alpha));
        _camera.Follow(Target(c.InterpolatedPosition(alpha)), delta);
        // A wall right behind her pulls the camera into her body: hide her rather than show her insides.
        _built.Root.Visible = _camera.ArmLength >= HideWithin;
    }

    private Vector3 Target(System.Numerics.Vector3 feet)
    {
        var e = OniSpace.ToEngine(feet);
        return new Vector3(e.X, e.Y + CameraTargetHeight * (_setup?.Character.BodyScale ?? 1), e.Z);
    }
}
```

In `game/src/LevelCharacterLayer.cs`:
- after the field `    private bool _startOnly;` add
```csharp
    private bool _playerHidden;
```
- replace the body line of `SetStartOnly`, `        foreach (var (placement, built) in _placed) built.Root.Visible = !on || placement.InitiallyPresent;`, and the method's closing brace with
```csharp
        foreach (var (placement, built) in _placed)
            built.Root.Visible = (!on || placement.InitiallyPresent) && !(_playerHidden && placement.IsPlayer);
    }

    /// <summary>Hides the player-start character while Play shows the controlled one in its place.</summary>
    public void SetPlayerHidden(bool hidden)
    {
        _playerHidden = hidden;
        SetStartOnly(_startOnly);
    }
```

In `game/src/DebugOverlay.cs`:
- add `using System;` as the first line (before `using System.Linq;`);
- after `    public FreeCamera? Camera { get; set; }` add
```csharp

    /// <summary>The Play line (movement state, animation, floor, speed), or null when not playing.</summary>
    public Func<string?>? PlayStatus { get; set; }
```
- in `_Process`, replace the last line of the `_stats.Text` expression, `            (_characters.Length > 0 ? _characters + "\n" : "") + _data;`, with
```csharp
            (_characters.Length > 0 ? _characters + "\n" : "") +
            (PlayStatus?.Invoke() is { Length: > 0 } play ? play + "\n" : "") + _data;
```

- [ ] **Step 6: Start Play from `Main`**

In `game/src/Main.cs`:
- add `using OniNextgen.Simulation;` after `using OniNextgen.Formats.Domain;`;
- in the class summary, replace `/// tools and placed characters, or the Characters mode.` with
```csharp
/// tools and placed characters, Play (Konoko under the movement controller), or the Characters mode.
```
- after the field `    private CharacterMode _characters = null!;` add
```csharp
    private PlayMode _play = null!;
    private int _finishCountdown = -1;
```
- in `_Ready`, after `        _characters.ExitRequested += ShowStartScreen;` add
```csharp
        _play = new PlayMode { Name = "Play" };
        AddChild(_play);
        _play.ScriptFinished += OnScriptFinished;
```
- in `_Ready`, replace `        _overlay = new DebugOverlay { Camera = _camera };` with
```csharp
        _overlay = new DebugOverlay { Camera = _camera, PlayStatus = () => _play.Active ? _play.Status : null };
```
- in `_Ready`, replace `        _picker.LevelChosen += number => _ = LoadLevelAsync(number);` with
```csharp
        _picker.LevelChosen += number => _ = LoadLevelAsync(number, play: false);
```
- in `_UnhandledInput`, in `case Key.F7`, after `                _levelCharacters.SetLit(_charactersLit);` add
```csharp
                _play.SetLit(_charactersLit);
```
- in `OpenData`, replace `        else if (_args.Level is int number) _ = LoadLevelAsync(number);` with
```csharp
        else if (_args.Level is int number) _ = LoadLevelAsync(number, _args.Play);
```
- in `LoadLevelAsync`, replace everything from the signature down to and including `            long totalMs = clock.ElapsedMilliseconds;` with
```csharp
    private async Task LoadLevelAsync(int number, bool play)
    {
        if (_data is not { } data || _loading.Visible) return;
        _picker.Hide();
        StopPlay();
        _loading.Begin($"Loading level {number}…");
        var clock = Stopwatch.StartNew();
        try
        {
            var (level, characters, player) = await Task.Run(() =>
            {
                var loaded = LevelLoader.Load(data, number, new LoadOptions { Progress = p => _loading.Report(0.8f * p) });
                // Play loads the player start's class once more, with its movement animations, while the files are open.
                var setup = play ? PlayerLoader.Load(data, number) : null;
                return (loaded, LoadLevelCharacters(data, number), setup);
            });
            long decodeMs = clock.ElapsedMilliseconds;
            ShowLevel(level, characters);
            if (play && player is null) throw new InvalidOperationException($"level {number} has no usable player start");
            if (player is not null) StartPlay(player);
            long totalMs = clock.ElapsedMilliseconds;
```
- in `LoadLevelAsync`, replace
```csharp
            if (_args.ExitAfterLoad) GetTree().Quit(issues == 0 ? 0 : 3);
            else if (_args.Screenshot is not null) _screenshotCountdown = _args.SettleFrames; // let rendering settle first
```
  with
```csharp
            if (_args.ExitAfterLoad) GetTree().Quit(issues == 0 ? 0 : 3);
            else if (_args.ScriptedPlay) { }   // the screenshot or the report follows when the script ends
            else if (_args.Screenshot is not null) _screenshotCountdown = _args.SettleFrames; // let rendering settle first
```
- after the end of `ShowLevel` (after its line `        if (_args.ShowCollision) _level.SetCollisionVisible(true);` and the closing brace) add
```csharp

    /// <summary>Spawns Konoko at the player start; scripted runs take their input from --input.</summary>
    private void StartPlay(PlayerSetup player)
    {
        InputScript? script = null;
        if (_args.ScriptedPlay)
        {
            try
            {
                script = InputScript.Parse(_args.Input!);
            }
            catch (FormatException ex)
            {
                Fail($"Bad --input: {ex.Message}");
                return;
            }
        }
        _play.Start(player, _characterTextures, script, _args.Play ? _args.Orbit : null, _args.Spawn);
        _play.SetLit(_charactersLit);
        _levelCharacters?.SetPlayerHidden(true);
        _camera.Current = false;
        var start = _play.Controller!;
        GD.Print($"play: {player.Character.ClassName} at {start.Position} facing {Mathf.RadToDeg(start.Facing):0.#}°, " +
                 $"{player.Moves.Animations.Count} movement animations{(script is null ? "" : $", script of {script.TotalTicks} ticks")}");
    }

    private void StopPlay()
    {
        if (!_play.Active) return;
        _play.Stop();
        _levelCharacters?.SetPlayerHidden(false);
        _camera.Current = true;
    }

    /// <summary>The input script ended: freeze for the screenshot, or let her settle and report where she ended up.</summary>
    private void OnScriptFinished()
    {
        if (_args.Screenshot is not null)
        {
            _play.Paused = true;
            _screenshotCountdown = _args.SettleFrames;
        }
        else
        {
            _finishCountdown = _args.SettleFrames;
        }
    }
```
- in `EnterCharactersAsync`, after `        if (_data is not { } data) return;` add
```csharp
        StopPlay();
```
- at the start of `_Process`, before `        if (_screenshotCountdown < 0 || --_screenshotCountdown > 0) return;`, add
```csharp
        if (_finishCountdown >= 0 && --_finishCountdown == 0)
        {
            _finishCountdown = -1;
            GD.Print($"{_play.Status} · script finished");
            GetTree().Quit(0);
            return;
        }
```

- [ ] **Step 7: Build and run the tests**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test` and `dotnet build game/OniNextgen.Game.csproj`
Expected: all tests pass; `0 Error(s)`.

- [ ] **Step 8: Run Play headless and look at it**

```bash
ONI_DATA="$ONI_DATA_AE" godot-mono --headless --fixed-fps 60 --path game -- --level=1 --play \
  --input=wait:1s,forward:3s,forward+jump:20t,forward:40t,wait:3s --settle=60 2>&1 | grep -E '^play|ERROR'
ONI_DATA="$ONI_DATA_AE" godot-mono --headless --path game -- --level=1 --play --input=fly:1s 2>&1 | grep -E 'Bad --input'; echo "exit ${PIPESTATUS[0]}"
while IFS='|' read -r name input; do
  ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- --level=1 --play --input="$input" --settle=10 \
    --screenshot="$SHOTS/t9-ae1-$name.png" > /dev/null 2>&1 || echo "FAILED: $name"
done <<'EOF'
spawn|wait:1s
run|wait:1s,forward:2s
jump-apex|wait:1s,forward:2s,forward+jump:20t,forward:12t
wall|wait:1s,back:5s
EOF
```
Expected:
- `play: konoko_generic at <-1100.9513, -340, -126.318726> facing 172.3°, 112 movement animations, script of 480 ticks`,
  then `play: Standing · KONOKOidle… · on floor · 0.0 m/s · feet -1072 -340.0 -191 · arm 3.5/3.5 m · script finished`
  (she ran into the invisible quad 927 about 7 m ahead and slid along it; see Rulings).
- `ERROR: Bad --input: unknown action 'fly' in step 'fly:1s' (known: …)` and `exit 2`.
- Four PNGs, no `FAILED` line. Open them: *spawn* shows Konoko from behind standing on the warehouse floor and the overlay
  line `play: Standing · KONOKOidle… · on floor`; *run* shows a run cycle (`play: Moving · KONOKOrun_…`, about 5.3 m/s);
  *jump-apex* shows her in the air (`play: Airborne · KONOKOjump_fw_idle`, feet about 16 units above −340); *wall* shows
  the hall from where she stands with her hidden (`arm 0.1/3.5 m`): the camera is against the wall behind her, not
  inside it.

- [ ] **Step 9: Commit**

```bash
git add src/OniNextgen.Simulation tests/OniNextgen.Formats.Tests game/src
git commit -m "Play a level from its player start under scripted input: Godot collision world, spring-arm camera" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 10: Interactive Play: input map, Play button, mouse, F8, Esc

The player's side of Play (spec §3.3–3.4, §8.10): the named input actions (`move_forward`/`back`/`left`/`right` on
WASD and the arrows, `sprint` Shift, `walk` Alt, `jump` Space, `crouch` Ctrl or C, `camera_zoom_in`/`out` on the
wheel) are registered at startup; directions are read relative to the play camera's yaw (W = into the screen); the
mouse orbits the camera while captured, the wheel zooms, a click recaptures a mouse lost to focus. The picker gets a
**Play** button. **F8** switches to the free camera at the play camera's pose and freezes Konoko, and back. **Esc**
shows the picker, pauses Play and releases the mouse; Esc again resumes. Two parked milestone 2 minors in code this
milestone touches are fixed (spec §4): a failed `LevelCharacterLayer.Build` no longer leaks its half-built nodes, and
the Characters mode leaves Space and the arrows to an open popup.

**Files:**
- Create: `game/src/PlayInput.cs`
- Modify: `game/src/PlayMode.cs`, `game/src/Main.cs`, `game/src/LevelPicker.cs`, `game/src/DebugOverlay.cs`, `game/src/CharacterMode.cs` (edits), `game/src/LevelCharacterLayer.cs` (replace)

**Interfaces:**
- Consumes: Task 9's `PlayMode`, `PlayCamera` (`Look`, `Zoom`, `View`, `Yaw`, `Current`), `Main.StartPlay`/`StopPlay`; `MovementIntent.FromCamera`.
- Produces:
  - `static class PlayInput` with the action names (`Forward = "move_forward"`, `Back = "move_back"`, `Left = "move_left"`, `Right = "move_right"`, `Sprint = "sprint"`, `Walk = "walk"`, `Jump = "jump"`, `Crouch = "crouch"`, `ZoomIn = "camera_zoom_in"`, `ZoomOut = "camera_zoom_out"`), `static void Register()`, `static MovementIntent Read(float cameraYaw)`.
  - `LevelPicker.PlayChosen` (`event Action<int>?`).
  - Keys: F8 free camera ↔ Play; Esc picker (pauses Play, releases the mouse).

- [ ] **Step 1: The input map**

`game/src/PlayInput.cs`:
```csharp
using Godot;
using OniNextgen.Simulation;

namespace OniNextgen.Game;

/// <summary>
/// The Play input actions (spec §3.4, §8.10), registered in the project's input map at startup so a gamepad can be bound
/// to the same names later. Keys are physical (WASD stays put on other layouts). Mouse look is raw mouse motion
/// (an action cannot carry a delta); zoom is an action on the wheel.
/// </summary>
public static class PlayInput
{
    public const string Forward = "move_forward", Back = "move_back", Left = "move_left", Right = "move_right";
    public const string Sprint = "sprint", Walk = "walk", Jump = "jump", Crouch = "crouch";
    public const string ZoomIn = "camera_zoom_in", ZoomOut = "camera_zoom_out";

    public static void Register()
    {
        Add(Forward, Key.W, Key.Up);
        Add(Back, Key.S, Key.Down);
        Add(Left, Key.A, Key.Left);
        Add(Right, Key.D, Key.Right);
        Add(Sprint, Key.Shift);
        Add(Walk, Key.Alt);
        Add(Jump, Key.Space);
        Add(Crouch, Key.Ctrl, Key.C);
        AddButton(ZoomIn, MouseButton.WheelUp);
        AddButton(ZoomOut, MouseButton.WheelDown);
    }

    /// <summary>The intent from the held actions, with directions relative to the camera yaw (W = into the screen).</summary>
    public static MovementIntent Read(float cameraYaw)
    {
        float forward = Input.GetActionStrength(Forward) - Input.GetActionStrength(Back);
        float right = Input.GetActionStrength(Right) - Input.GetActionStrength(Left);
        return new MovementIntent(MovementIntent.FromCamera(forward, right, cameraYaw),
            Walk: Input.IsActionPressed(Walk), Sprint: Input.IsActionPressed(Sprint),
            Jump: Input.IsActionPressed(Jump), Crouch: Input.IsActionPressed(Crouch));
    }

    private static void Add(string action, params Key[] keys)
    {
        if (InputMap.HasAction(action)) return;
        InputMap.AddAction(action);
        foreach (var key in keys) InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
    }

    private static void AddButton(string action, MouseButton button)
    {
        if (InputMap.HasAction(action)) return;
        InputMap.AddAction(action);
        InputMap.ActionAddEvent(action, new InputEventMouseButton { ButtonIndex = button });
    }
}
```

- [ ] **Step 2: Read the input in Play**

In `game/src/PlayMode.cs`:
- in the class summary, replace `/// (60 Hz) with input from an <see cref="InputScript"/>; rendering interpolates between the last two ticks.` with
```csharp
/// (60 Hz) with input from the input map (<see cref="PlayInput"/>) or from an <see cref="InputScript"/>; rendering
/// interpolates between the last two ticks.
```
- in `_PhysicsProcess`, replace `        var intent = _script?.At(_scriptTick, _camera.Yaw) ?? MovementIntent.None;` with
```csharp
        var intent = _script?.At(_scriptTick, _camera.Yaw) ?? PlayInput.Read(_camera.Yaw);
```
- before `    /// <summary>The overlay line: movement state, animation and frame, floor contact, speed.</summary>` add
```csharp
    /// <summary>Mouse look and zoom while playing interactively; a click takes back a mouse released by focus loss.</summary>
    public override void _UnhandledInput(InputEvent e)
    {
        if (_controller is null || Paused || _script is not null || !_camera.Current) return;
        if (e is InputEventMouseMotion motion && Input.MouseMode == Input.MouseModeEnum.Captured) _camera.Look(motion.Relative);
        else if (e.IsActionPressed(PlayInput.ZoomIn)) _camera.Zoom(-1);
        else if (e.IsActionPressed(PlayInput.ZoomOut)) _camera.Zoom(1);
        else if (e is InputEventMouseButton { Pressed: true } && Input.MouseMode != Input.MouseModeEnum.Captured)
            Input.MouseMode = Input.MouseModeEnum.Captured;
        else return;
        GetViewport().SetInputAsHandled();
    }

```

- [ ] **Step 3: The Play button, F8 and Esc**

In `game/src/LevelPicker.cs`:
- after `    public event Action<int>? LevelChosen;` add
```csharp

    /// <summary>Play: load the level and control Konoko from its player start (milestone 3).</summary>
    public event Action<int>? PlayChosen;
```
- in `_Ready`, after `        buttons.AddChild(open);` add
```csharp
        var play = new Button { Text = "Play" };
        play.Pressed += () =>
        {
            var selected = _list.GetSelectedItems();
            if (selected.Length > 0) PlayChosen?.Invoke(_list.GetItemMetadata(selected[0]).AsInt32());
        };
        buttons.AddChild(play);
```
- in `SetLevels`, replace `        _title.Text = $"Choose a level ({edition}): Enter or double-click opens it";` with
```csharp
        _title.Text = $"Choose a level ({edition}): Enter or double-click flies through it, Play controls Konoko";
```

In `game/src/DebugOverlay.cs`, replace the help line `"F4 characters on/off · F5 labels · F6 start only · F7 character lighting · F9 collision";` with
```csharp
        "F4 characters on/off · F5 labels · F6 start only · F7 character lighting · F9 collision\n" +
        "Play: WASD move (camera-relative) · mouse look · wheel zoom · Shift sprint · Alt walk · Space jump · Ctrl/C crouch · F8 free camera";
```

In `game/src/Main.cs`:
- after the field `    private PlayMode _play = null!;` add
```csharp
    private bool _flying;
```
- in `_Ready`, before `        _play = new PlayMode { Name = "Play" };` add
```csharp
        PlayInput.Register();
```
- in `_Ready`, after `        _picker.LevelChosen += number => _ = LoadLevelAsync(number, play: false);` add
```csharp
        _picker.PlayChosen += number => _ = LoadLevelAsync(number, play: true);
```
- in `_UnhandledInput`, replace
```csharp
            case Key.Escape:
                if (_data is not null && !_loading.Visible) _picker.Visible = !_picker.Visible;
                break;
```
  with
```csharp
            case Key.Escape:
                if (_data is not null && !_loading.Visible)
                {
                    _picker.Visible = !_picker.Visible;
                    UpdatePlayFocus();
                }
                break;
            case Key.F8 when _play.Active && !_picker.Visible:
                SetFlying(!_flying);
                break;
```
- in `StartPlay`, replace
```csharp
        _levelCharacters?.SetPlayerHidden(true);
        _camera.Current = false;
        var start = _play.Controller!;
```
  with
```csharp
        _levelCharacters?.SetPlayerHidden(true);
        _flying = false;
        _camera.Current = false;
        UpdatePlayFocus();
        var start = _play.Controller!;
```
- replace the whole `StopPlay` method with
```csharp
    private void StopPlay()
    {
        if (!_play.Active) return;
        _play.Stop();
        _levelCharacters?.SetPlayerHidden(false);
        _flying = false;
        _camera.Current = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    /// <summary>F8: the free camera takes over at the play camera's pose and the character freezes; F8 again resumes Play.</summary>
    private void SetFlying(bool flying)
    {
        _flying = flying;
        if (flying)
        {
            var view = _play.Camera.View.GlobalTransform;
            var euler = view.Basis.GetEuler();
            _camera.SetPose(view.Origin, euler.Y, euler.X);
        }
        _camera.Current = flying;
        _play.Camera.Current = !flying;
        UpdatePlayFocus();
    }

    /// <summary>Play runs and owns the mouse only while neither the picker nor the free camera is up.</summary>
    private void UpdatePlayFocus()
    {
        if (!_play.Active) return;
        bool playing = !_picker.Visible && !_flying;
        _play.Paused = !playing;
        if (!_args.ScriptedPlay) Input.MouseMode = playing ? Input.MouseModeEnum.Captured : Input.MouseModeEnum.Visible;
    }
```

- [ ] **Step 4: The two parked minors**

Replace `game/src/LevelCharacterLayer.cs` with (`Build` now frees the half-built layer when populating it throws):
```csharp
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Formats.Domain;
using OniTexture = OniNextgen.Formats.Domain.Texture;

namespace OniNextgen.Game;

/// <summary>
/// The characters a level places (spec §3.4), standing in their idle pose at their spot and facing. Characters that are
/// not present at level start are dimmed. Toggles: visibility, class-name labels, "start only", lighting.
/// </summary>
public sealed class LevelCharacterLayer
{
    private readonly List<(CharacterPlacement Placement, BuiltCharacter Built)> _placed = new();
    private readonly List<CharacterAssets> _assets = new();
    private readonly List<string> _failedClasses = new();
    private bool _startOnly;
    private bool _playerHidden;

    private LevelCharacterLayer(LevelCharacters source) => Source = source;

    public Node3D Root { get; } = new() { Name = "Characters" };
    public LevelCharacters Source { get; }

    public static LevelCharacterLayer Build(LevelCharacters characters, Dictionary<OniTexture, ImageTexture> textures)
    {
        var layer = new LevelCharacterLayer(characters);
        try
        {
            layer.Populate(textures);
        }
        catch
        {
            layer.Root.Free();   // not in the tree yet: free the half-built layer instead of leaking it
            throw;
        }
        return layer;
    }

    private void Populate(Dictionary<OniTexture, ImageTexture> textures)
    {
        // The level has no lights of its own; this one only matters while the lighting toggle (F7) is on, and it lives
        // under Root so it follows the layer's visibility (hidden in the Characters mode, which has its own light).
        Root.AddChild(new DirectionalLight3D { Name = "Light", RotationDegrees = new Vector3(-50, 30, 0), LightEnergy = 1.1f });
        var assets = new Dictionary<string, CharacterAssets>();
        foreach (var (name, character) in Source.Classes)
        {
            try
            {
                assets[name] = CharacterBuilder.Prepare(character, textures);
            }
            catch (System.Exception ex)
            {
                // One class that cannot be prepared loses its placements, not the whole layer.
                _failedClasses.Add(name);
                GD.PushWarning($"character class {name} could not be prepared: {ex.Message}");
            }
        }
        _assets.AddRange(assets.Values);
        foreach (var placement in Source.Placements)
        {
            if (!assets.TryGetValue(placement.ClassName, out var classAssets)) continue;   // unresolved: counted, not shown
            var built = CharacterBuilder.Instantiate(classAssets, dimmed: !placement.InitiallyPresent);
            built.Root.Name = $"{placement.Id}_{placement.ClassName}";
            built.Root.Position = BuiltCharacter.ToGodot(OniSpace.ToEngine(placement.Position));
            built.Root.Quaternion = BuiltCharacter.ToGodot(OniSpace.ToEngine(placement.Facing));
            built.Label = new Label3D
            {
                Text = placement.ClassName + (placement.IsPlayer ? " (player)" : placement.InitiallyPresent ? "" : " (not present at start)"),
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                NoDepthTest = true,
                FontSize = 48,
                PixelSize = 0.004f,
                Position = new Vector3(0, 2.0f * classAssets.Character.BodyScale, 0),
                Modulate = placement.IsPlayer ? new Color(1, 0.85f, 0.2f) : placement.InitiallyPresent ? Colors.White : new Color(0.6f, 0.6f, 0.6f),
                Visible = false,
            };
            built.Root.AddChild(built.Label);
            Root.AddChild(built.Root);
            _placed.Add((placement, built));
        }
    }

    /// <summary>Hides the player-start character while Play shows the controlled one in its place.</summary>
    public void SetPlayerHidden(bool hidden)
    {
        _playerHidden = hidden;
        SetStartOnly(_startOnly);
    }

    /// <summary>The F4 toggle; the root is also hidden while the Characters mode is shown.</summary>
    public bool Enabled { get; private set; } = true;

    public void SetEnabled(bool on)
    {
        Enabled = on;
        Root.Visible = on;
    }

    public bool Labels { get; private set; }

    public void SetLabels(bool on)
    {
        Labels = on;
        foreach (var (_, built) in _placed) built.Label!.Visible = on;
    }

    /// <summary>Shows only the characters present at level start (the player and a few others).</summary>
    public void SetStartOnly(bool on)
    {
        _startOnly = on;
        foreach (var (placement, built) in _placed)
            built.Root.Visible = (!on || placement.InitiallyPresent) && !(_playerHidden && placement.IsPlayer);
    }

    public void SetLit(bool lit)
    {
        foreach (var assets in _assets) assets.SetLit(lit);
    }

    public string Summary
    {
        get
        {
            int notPresent = _placed.Count(p => !p.Placement.InitiallyPresent);
            int shown = _startOnly ? _placed.Count - notPresent : _placed.Count;
            return $"characters {(Enabled ? "on" : "off")}: {shown} shown of {Source.Placements.Count} placed " +
                   $"({notPresent} not present at start{(_startOnly ? ", hidden" : ", dimmed")}) · {Source.Unresolved.Count} unresolved" +
                   $" · {Source.Classes.Count} classes" +
                   (_failedClasses.Count > 0 ? $" ({_failedClasses.Count} failed to build)" : "");
        }
    }
}
```

In `game/src/CharacterMode.cs`, replace the summary and the first two lines of `_Input`:
```csharp
    /// <summary>
    /// Playback keys are handled here, before the GUI sees them, so that a focused list or button cannot swallow Space
    /// (ui_accept/ui_select) or Left/Right. The filter field keeps them while it has focus, so typing still works.
    /// </summary>
    public override void _Input(InputEvent e)
    {
        if (!Visible || e is not InputEventKey { Pressed: true } key) return;
        if (GetViewport().GuiGetFocusOwner() is LineEdit) return;
```
with
```csharp
    /// <summary>
    /// Playback keys are handled here, before the GUI sees them, so that a focused list or button cannot swallow Space
    /// (ui_accept/ui_select) or Left/Right. The filter field keeps them while it has focus, so typing still works, and an
    /// open popup (an error dialog) keeps them too.
    /// </summary>
    public override void _Input(InputEvent e)
    {
        if (!Visible || e is not InputEventKey { Pressed: true } key) return;
        if (GetViewport().GuiGetFocusOwner() is LineEdit || GetViewport().GetEmbeddedSubwindows().Count > 0) return;
```

- [ ] **Step 5: Build, test and check**

```bash
env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test
dotnet build game/OniNextgen.Game.csproj
ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- --level=6 --play --settle=300 --screenshot="$SHOTS/t10-ae6-interactive-fps.png" 2>&1 | grep -E '^play|screenshot|ERROR'
ONI_DATA="$ONI_DATA_AE" godot-mono --headless --fixed-fps 60 --path game -- --level=1 --play --input=wait:1s,forward:1s --settle=10 2>&1 | grep -E 'script finished'
```
Expected: all tests pass; `0 Error(s)`; `play: konoko_generic at <-304.60617, 60, -2655.6816> facing 90°, 112 movement
animations` and a screenshot of Konoko standing from behind in the level 6 hangar, overlay `120 FPS` (at least 60) and
`play: Standing · KONOKOidle…`, help text with the Play line; the scripted run still ends with `script finished`.
The keys (WASD relative to the camera, mouse look, wheel, Shift, Alt, Space, Ctrl/C, F8, Esc) need a person at the
keyboard: they are listed for the user's sign-off in Task 12.

- [ ] **Step 6: Commit**

```bash
git add game/src
git commit -m "Interactive Play: input map, Play button, mouse orbit and zoom, F8 free camera, Esc; two parked minors" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 11: Walk checks in every level of both data sets

Spec §5 and Done-when 3 and 5: in every level of both data sets Play spawns Konoko, stands 1 s, runs forward 3 s,
jumps (jump held 20 ticks), lands and stops; then she stands 300 frames before the verdict. `WalkCheck` records every
tick (capsule overlap with a 0.1-unit tolerance, floor under the feet on every grounded tick, air ticks, longest fall,
travel, climb) and decides: pass when never inside level geometry, never unsupported on the ground, ended on a floor,
and (windowed) at least 60 FPS. Per data set she also climbs the level 1 warehouse stairs from their foot (at least 24
of their 25 units). `scripts/walk-check.sh` prints one line per run, like the smoke script, and fails on any failure.
The batch watchdog becomes real-time (see Rulings), so `WALK_HEADLESS=1` can run all 30 checks at a fixed 60 ticks per
frame in about 30 s.

**Files:**
- Create: `src/OniNextgen.Simulation/WalkCheck.cs`, `scripts/walk-check.sh`
- Modify: `game/src/PlayMode.cs`, `game/src/Main.cs` (edits)
- Test: `tests/OniNextgen.Formats.Tests/Simulation/InputScriptTests.cs` (one test)

**Interfaces:**
- Consumes: Task 9's `PlayMode`, `Main.OnScriptFinished`; `CharacterController` (`Position`, `PreviousPosition`, `Shape`, `OnFloor`, `LastFallHeight`), `ICollisionWorld.Fits/FindFloor`.
- Produces:
  - `sealed class WalkCheck` with `const float MinimumFps = 60`, `const float ContactTolerance = 0.1f`, `int Ticks`, `int InsideTicks`, `int UnsupportedTicks`, `int AirTicks`, `float LongestFall`, `float Travel`, `float Climb`, `void Record(CharacterController c, ICollisionWorld world)`, `IReadOnlyList<string> Failures(bool endedOnFloor, double? fps)`, `string Summary(bool endedOnFloor, double? fps)`.
  - `PlayMode.Check` (`WalkCheck?`, set for scripted runs).
  - Scripted runs without `--screenshot` print `walk level N '<class>': ok · … · fps 120` (or `FAILED (…)`) and exit 0 (pass) or 5 (fail). Batch runs quit with exit code 4 after 180 s of real time.

- [ ] **Step 1: Write the failing test**

In `tests/OniNextgen.Formats.Tests/Simulation/InputScriptTests.cs`, add `using OniNextgen.Formats.Tests.Support;` after
`using System.Numerics;`, and add this test at the end of the class:
```csharp
    [Fact]
    public void A_walk_check_passes_on_open_ground_and_counts_overlaps_and_endings()
    {
        var d = new ControllerDriver(MoveAnimations.Konoko());
        var check = new WalkCheck();
        var script = InputScript.Parse("wait:1s,forward:3s,forward+jump:20t,forward:40t,wait:3s");
        for (int t = 0; t < script.TotalTicks; t++)
        {
            d.Run(script.At(t, MathF.PI), 1);   // camera yaw π looks along +Z, her facing
            check.Record(d.Controller, d.World);
        }
        Assert.Empty(check.Failures(d.Controller.OnFloor, 120));
        Assert.Equal(script.TotalTicks, check.Ticks);
        Assert.True(check.AirTicks > 40);
        Assert.True(check.Travel > 150);
        Assert.Equal(0f, check.Climb);
        Assert.StartsWith("ok · ", check.Summary(true, null));
        Assert.Contains("fps n/a", check.Summary(true, null));

        Assert.Equal(new[] { "did not end on a floor", "59 FPS" }, check.Failures(false, 59));

        var kerb = new ControllerDriver(MoveAnimations.Konoko(), BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 20), new Vector3(50, 3.5f, 500)));
        var up = new WalkCheck();
        for (int t = 0; t < 120; t++)
        {
            kerb.Run(new MovementIntent(new Vector2(0, 1)), 1);
            up.Record(kerb.Controller, kerb.World);
        }
        Assert.Equal(3.5f, up.Climb);
        Assert.Contains("climbed 3.5", up.Summary(true, null));

        var inside = new WalkCheck();
        var wall = BoxCollisionWorld.Flat().Add(new Vector3(-2, 0, -2), new Vector3(2, 30, 2));   // a pillar right where she stands
        inside.Record(d.Controller, wall);
        var c = new CharacterController(MoveAnimations.Konoko(), Vector3.Zero, 0);
        inside.Record(c, wall);
        Assert.Equal(1, inside.InsideTicks);
    }
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~InputScriptTests"`
Expected: the build FAILS with `error CS0246: The type or namespace name 'WalkCheck' could not be found`.

- [ ] **Step 3: Write the walk check**

`src/OniNextgen.Simulation/WalkCheck.cs`:
```csharp
using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>
/// The automated walk check of a scripted Play run (spec §5): records every tick and decides whether the run passed.
/// Pass: the capsule never overlaps level geometry, every tick on the ground has a floor at the feet, the run ends on a
/// floor, and (when measured) the frame rate is at least 60.
/// </summary>
public sealed class WalkCheck
{
    public const float MinimumFps = 60;

    /// <summary>The overlap test uses a capsule this much smaller on every side, so resting contact does not count.</summary>
    public const float ContactTolerance = 0.1f;

    private Vector3? _start;

    public int Ticks { get; private set; }

    /// <summary>Ticks whose capsule overlapped level geometry.</summary>
    public int InsideTicks { get; private set; }

    /// <summary>Ticks on the ground with no floor within 0.05 units of the feet.</summary>
    public int UnsupportedTicks { get; private set; }

    public int AirTicks { get; private set; }

    /// <summary>The longest fall (apex to landing), in units.</summary>
    public float LongestFall { get; private set; }

    /// <summary>Horizontal distance from the first recorded position to the last, in units.</summary>
    public float Travel { get; private set; }

    /// <summary>Height gained from the first recorded position to the last (negative: lower), in units.</summary>
    public float Climb { get; private set; }

    /// <summary>Call after every tick.</summary>
    public void Record(CharacterController c, ICollisionWorld world)
    {
        _start ??= c.PreviousPosition;
        Ticks++;
        var shape = c.Shape;
        var inner = new CharacterShape(shape.Radius - ContactTolerance, shape.Bottom + ContactTolerance, shape.Top - ContactTolerance);
        if (!world.Fits(c.Position, inner)) InsideTicks++;
        if (!c.OnFloor) AirTicks++;
        else if (world.FindFloor(c.Position, 0.05f, 0.05f) is null) UnsupportedTicks++;
        if (c.OnFloor && c.LastFallHeight > LongestFall) LongestFall = c.LastFallHeight;
        var d = c.Position - _start.Value;
        Travel = new Vector2(d.X, d.Z).Length();
        Climb = d.Y;
    }

    /// <summary>Why the run failed; empty when it passed. <paramref name="fps"/> null means not measured (headless).</summary>
    public IReadOnlyList<string> Failures(bool endedOnFloor, double? fps)
    {
        var failures = new List<string>();
        if (Ticks == 0) failures.Add("no ticks ran");
        if (InsideTicks > 0) failures.Add($"inside level geometry for {InsideTicks} ticks");
        if (UnsupportedTicks > 0) failures.Add($"no floor under the feet for {UnsupportedTicks} ticks on the ground");
        if (!endedOnFloor) failures.Add("did not end on a floor");
        if (fps is { } f && f < MinimumFps) failures.Add($"{f:0} FPS");
        return failures;
    }

    public string Summary(bool endedOnFloor, double? fps)
    {
        var failures = Failures(endedOnFloor, fps);
        string verdict = failures.Count == 0 ? "ok" : "FAILED (" + string.Join("; ", failures) + ")";
        return $"{verdict} · {Ticks} ticks · travelled {Travel:0.0} units · climbed {Climb:0.0} · {AirTicks} ticks in the air · longest fall {LongestFall:0.0} · " +
               $"{InsideTicks} inside · {UnsupportedTicks} unsupported · {(endedOnFloor ? "ended on a floor" : "ended in the air")} · " +
               $"fps {(fps is { } v ? v.ToString("0") : "n/a")}";
    }
}
```

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~InputScriptTests"`
Expected: PASS, 9 tests.

- [ ] **Step 4: Record and report it in the viewer; real-time watchdog**

In `game/src/PlayMode.cs`:
- in the class summary, replace `/// interpolates between the last two ticks.` with
```csharp
/// interpolates between the last two ticks. A scripted run also records a <see cref="WalkCheck"/>.
```
- after `    public PlayCamera Camera => _camera;` add
```csharp
    public WalkCheck? Check { get; private set; }
```
- in `Start`, replace `        _placed = false;` with
```csharp
        _placed = false;
        Check = script is null ? null : new WalkCheck();
```
- in `Stop`, after `        _script = null;` add
```csharp
        Check = null;
```
- in `_PhysicsProcess`, after `        _poser.Update(_controller);` add
```csharp
        Check?.Record(_controller, _world);
```

In `game/src/Main.cs`:
- replace the field `    private int _finishCountdown = -1;` with
```csharp
    private int _walkCountdown = -1;
    private readonly Stopwatch _batchClock = Stopwatch.StartNew();
```
- in `_Ready`, delete the game-time watchdog:
```csharp
        if (_args.Batch)
            GetTree().CreateTimer(BatchTimeoutSeconds).Timeout += () =>
            {
                GD.PushError($"batch run did not finish within {BatchTimeoutSeconds} s");
                GetTree().Quit(4);
            };
```
- in `LoadLevelAsync`, replace `            else if (_args.ScriptedPlay) { }   // the screenshot or the report follows when the script ends` with
```csharp
            else if (_args.ScriptedPlay) { }   // the screenshot or the walk check follows when the script ends
```
- replace the whole `OnScriptFinished` method (with its summary) with
```csharp
    /// <summary>The input script ended: freeze for the screenshot, or let her settle and report the walk check.</summary>
    private void OnScriptFinished()
    {
        if (_args.Screenshot is not null)
        {
            _play.Paused = true;
            _screenshotCountdown = _args.SettleFrames;
        }
        else
        {
            _walkCountdown = _args.SettleFrames;
        }
    }

    /// <summary>Prints the walk-check line and quits: 0 passed, 5 failed (FPS is judged only with a window).</summary>
    private void ReportWalkCheck()
    {
        var check = _play.Check!;
        double? fps = DisplayServer.GetName() == "headless" ? null : Engine.GetFramesPerSecond();
        bool onFloor = _play.Controller!.OnFloor;
        GD.Print($"walk level {_levelNumber} '{_play.Setup?.Character.ClassName}': {check.Summary(onFloor, fps)}");
        GetTree().Quit(check.Failures(onFloor, fps).Count == 0 ? 0 : 5);
    }
```
- at the start of `_Process`, replace
```csharp
        if (_finishCountdown >= 0 && --_finishCountdown == 0)
        {
            _finishCountdown = -1;
            GD.Print($"{_play.Status} · script finished");
            GetTree().Quit(0);
            return;
        }
```
  with
```csharp
        // Real time, not game time: with --fixed-fps a slow load would otherwise use up the budget in a few seconds.
        if (_args.Batch && _batchClock.Elapsed.TotalSeconds > BatchTimeoutSeconds)
        {
            GD.PushError($"batch run did not finish within {BatchTimeoutSeconds} s");
            GetTree().Quit(4);
            return;
        }
        if (_walkCountdown >= 0 && --_walkCountdown == 0)
        {
            _walkCountdown = -1;
            ReportWalkCheck();
            return;
        }
```

- [ ] **Step 5: The walk-check script**

`scripts/walk-check.sh` (make it executable with `chmod +x scripts/walk-check.sh`):
```bash
#!/usr/bin/env bash
# Automated walk checks (milestone 3 spec §5). In every level of both data sets, Play spawns Konoko at the player start,
# stands 1 s, runs forward 3 s, jumps (jump held 20 ticks), lands running and stops, then stands 300 frames before the
# result is taken. Then, per data set, she runs up the level 1 warehouse stairs (32° ramp, 25 units high) from their
# foot. One line per run. Pass: never inside level geometry, a floor under the feet on every grounded tick, ends on a
# floor, no exception, 60+ FPS, and the stairs climb at least 24 units. Windowed by default (FPS is measured);
# WALK_HEADLESS=1 runs headless at a fixed 60 ticks per frame (fast, no FPS judgement). Works with macOS's bash 3.2.
set -euo pipefail
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
: "${ONI_DATA_AE:?set ONI_DATA_AE}"
: "${ONI_DATA_VANILLA:?set ONI_DATA_VANILLA}"
root="$(cd "$(dirname "$0")/.." && pwd)"
walk="${WALK_INPUT:-wait:1s,forward:3s,forward+jump:20t,forward:40t,wait:3s}"
mode=()
[ "${WALK_HEADLESS:-0}" = "1" ] && mode=(--headless --fixed-fps 60)
status=0

# run SET FOLDER PREFIX LABEL ARGS…: one Play run; prints its walk line and returns non-zero when it failed.
run() {
  local set="$1" folder="$2" prefix="$3" label="$4"
  shift 4
  local out code=0 line
  out="$(ONI_DATA="$folder" "$GODOT" ${mode[@]+"${mode[@]}"} --path "$root/game" -- --play "$@" 2>&1)" || code=$?
  line="$(echo "$out" | grep -E '^walk level ' | tail -1 || true)"
  if [ "$code" -eq 0 ] && [ -n "$line" ]; then
    echo "[$set] $prefix$line"
    LAST_LINE="$line"
    return 0
  fi
  echo "[$set] $label FAILED (exit $code) $line"
  [ -z "$line" ] && echo "$out" | tail -20
  return 1
}

for set in AE VANILLA; do
  var="ONI_DATA_$set"
  folder="${!var}"
  for dat in "$folder"/level*_Final.dat; do
    n="$(basename "$dat" | sed -E 's/^level([0-9]+)_Final\.dat$/\1/')"
    [ "$n" = "0" ] && continue
    run "$set" "$folder" "" "level $n" --level="$n" --input="$walk" --settle=300 || status=1
  done
  LAST_LINE=""
  if run "$set" "$folder" "stairs: " "stairs level 1" --level=1 --spawn=-521,0,-570,0 --input=wait:20t,forward:3s --settle=60; then
    climb="$(echo "$LAST_LINE" | sed -E 's/.*climbed (-?[0-9.]+).*/\1/')"
    if ! awk -v c="$climb" 'BEGIN { exit !(c >= 24) }'; then
      echo "[$set] stairs level 1 FAILED: climbed only $climb units (expected about 25)"
      status=1
    fi
  else
    status=1
  fi
done
exit $status
```

- [ ] **Step 6: Run everything**

```bash
env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test
dotnet build game/OniNextgen.Game.csproj
WALK_HEADLESS=1 bash scripts/walk-check.sh
bash scripts/walk-check.sh
```
Expected: all tests pass; `0 Error(s)`. Both walk-check runs print 30 lines and exit 0: per data set 14 like
`[AE] walk level 1 'konoko_generic': ok · 779 ticks · travelled 70.8 units · climbed 0.0 · 48 ticks in the air · longest fall 16.5 · 0 inside · 0 unsupported · ended on a floor · fps n/a`
(headless; windowed about 630 ticks and `fps 120`, at least 60) and one
`[AE] stairs: walk level 1 'konoko_generic': ok · … · climbed 25.0 · 0 ticks in the air · …`.
The headless run takes about 30 s, the windowed one about 6 min (a window opens per level).
If a level fails: rerun it alone with `--collision --screenshot="$SHOTS/walk-levelN.png"` and the same `--input`
(the screenshot freezes her where the script ends), look at the green collision edges around her, and record the
cause; a gap in the data or a misplaced player start is a finding for Task 12, a wrong rule is a bug to fix with a
unit test first.

- [ ] **Step 7: Commit**

```bash
git add src/OniNextgen.Simulation tests/OniNextgen.Formats.Tests game/src scripts/walk-check.sh
git commit -m "Walk checks in every level of both data sets, with a stairs climb; real-time batch watchdog" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 12: Visual verification and documentation

**Executed by an agent judging screenshots; the user's sign-off on the feel stays pending**, as in milestones 1 and 2.
Done-when 1 (spawn in every level), 2 (each move with Oni's animation), 4 (camera) and 5 (60+ FPS) are judged here
from screenshots; the rules and findings of this milestone are written into the format notes, the checklist and the
README.

**Files:**
- Modify: `docs/viewer-checklist.md` (append a milestone 3 section), `docs/formats/movement.md` (append §10), `docs/formats/collision.md` (append §6), `README.md` (replace)
- Modify only if the decision table in Step 4 requires it, with a unit test first: the file the table names

**Interfaces:**
- Consumes: everything above. Produces no new APIs.

- [ ] **Step 1: Baseline**

```bash
dotnet test
bash scripts/viewer-smoke.sh
WALK_HEADLESS=1 bash scripts/walk-check.sh
```
Expected: all 326 tests pass (real-data tests included, none skipped); 30 smoke lines, exit 0; 30 walk-check lines, exit 0.

- [ ] **Step 2: Screenshot every player start**

```bash
for set in AE VANILLA; do
  var="ONI_DATA_$set"; folder="${!var}"; lower="$(echo "$set" | tr 'A-Z' 'a-z')"
  for n in 1 2 3 4 6 8 9 10 11 12 13 14 18 19; do
    ONI_DATA="$folder" godot-mono --path game -- --level="$n" --play --input=wait:30t --settle=10 \
      --screenshot="$SHOTS/$lower-level$n-spawn.png" > /dev/null 2>&1 || echo "FAILED: $set $n"
  done
done
```
Expected: 28 PNGs, no `FAILED` line. Each shows Konoko from behind (the play camera starts behind her facing, so she
faces into the screen, which is the placement's facing), and the overlay line `play: Standing · KONOKOidle… · on floor`.

- [ ] **Step 3: Screenshot the key moments and measure FPS**

```bash
while IFS='|' read -r name args; do
  ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- --level=1 --play $args --settle=10 \
    --screenshot="$SHOTS/ae1-$name.png" > /dev/null 2>&1 || echo "FAILED: $name"
done <<'EOF'
run|--input=wait:1s,forward:2s
walk|--input=wait:20t,forward+walk:2s
turn-in-place|--input=wait:20t,back:8t
jump-apex|--input=wait:1s,forward:2s,forward+jump:20t,forward:12t
landing|--input=wait:1s,forward:2s,forward+jump:20t,forward:36t
roll|--input=wait:1s,forward:1s,forward+crouch:20t
slide|--input=wait:1s,forward:1s,forward+sprint:1s,forward+sprint+crouch:20t
crouch-run|--input=wait:20t,crouch:20t,forward+crouch:1s
stairs|--spawn=-521,0,-570,0 --input=wait:20t,forward:62t --orbit=0,-20,3
wall|--input=wait:1s,back:5s
collision|--collision --input=wait:1s,forward:3s
EOF
ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- --level=8 --play --settle=300 --screenshot="$SHOTS/ae-level8-play-fps.png"
ONI_DATA="$ONI_DATA_VANILLA" godot-mono --path game -- --level=18 --play --settle=300 --screenshot="$SHOTS/vanilla-level18-play-fps.png"
ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- --level=1 --play --input=wait:1s,forward:2s,forward+sprint:2s --settle=300 \
  --screenshot="$SHOTS/ae1-sprint-fps.png"
```
Expected: 14 PNGs, no `FAILED` line. The overlay `play:` line names the state and animation of each moment:
`Moving · KONOKOrun_…` (run), `Moving · KONOKOwalk_…` (walk), `Standing · KONOKOturn_left|right` (turn in place),
`Airborne · KONOKOjump_fw_idle` (jump apex, feet about 16 units above −340), `… KONOKOjump_fw_land_fw` or `run_…`
(landing), `Sliding · KONCOMcrouch_fw` (roll), `Sliding · KONOKOrun_slide` with `Sprint` (slide), `Crouching ·
KONOKOcrouch_run_…` (crouch-run), `Moving · … · feet -521 4.0 -537` or higher (stairs: feet y above 0 on the ramp),
`arm 0.1/3.5 m` (wall), green edges (collision). The three FPS screenshots show at least 60 FPS (120 is the vsync cap).

- [ ] **Step 4: Judge the screenshots**

Open every PNG. For each, decide OK or not and apply this table. Change **only** what you observe, write a unit test
that pins the change first, rerun `dotnet test` and the affected screenshots, and record the before/after file names.

| What you see | Cause to check | Change |
|---|---|---|
| At spawn she floats above or sinks into the floor by more than a hand's width | `PlayMode.Render` places the root at the feet; the pose root carries only the pelvis height | compare the `play:` line's feet y with the placement's y (`onitool info N BINACJBOCharacter`); fix `PlayMode.Render`, not the controller |
| At spawn she faces the camera | `PlayCamera.Reset` yaw (`facing + π`) | fix `Reset`; `Intent_from_the_camera_makes_forward_point_into_the_screen` pins the convention |
| `run` shows her running sideways or backwards relative to the screen | `MovementIntent.FromCamera` against `PlayCamera.Yaw` | fix the conversion with a `ControllerCoreTests` case |
| Feet slide visibly against the floor while running | root motion scale | the overlay should read about 5.3 m/s for the run; check `Rotate(v * BodyScale)` and `OniSpace.Scale` in `PlayMode` |
| A visible pop between two animations (e.g. stop, landing) | R-Blend capture | `CharacterPoser.Update`; `CharacterPoserTests` |
| `wall` shows the inside of a wall | spring arm mask or radius | `PlayCamera` (`CollisionMask = LevelBuilder.LevelLayer`, sphere 0.25 m); this is a Done-when 4 failure |
| `wall` shows the inside of Konoko | `PlayMode.HideWithin` | raise it |
| `stairs` shows her feet in the treads or hovering above the steps by more than one riser (2.5 units) | the ramp under the treads (collision.md §2: up to one riser is expected) | note only, unless more than a riser |
| An FPS reading below 60 | a failure (spec Done-when 5) | record the draw calls and primitives from the overlay and stop: report it, do not lower the bar |

- [ ] **Step 5: Record the results in the checklist**

Append to `docs/viewer-checklist.md` (fill every `<…>` with what you saw; leave no placeholder):
```markdown

# Viewer checklist: milestone 3 (movement)

Visual judgments made by Claude from screenshots on <date>; pending user review of the feel.

Date: <date> · Machine: Apple M1 Max · Godot 4.7.2 · Commit: <sha>

Screenshots: `oni-legal-data/screenshots/m3/` (not committed). Numbers from `scripts/walk-check.sh` (windowed) and the
real-data tests: all 28 player classes have every requested move or a documented fallback; every player start stands
on a colliding floor; 28 walk checks and 2 stair climbs pass.

## Player starts (Play, camera behind her)
| Set | Level | Stands on the floor | Faces into the screen | Notes |
|---|---|---|---|---|
| AE | 1 | <…> | <…> | ae-level1-spawn.png |
| AE | 2 | <…> | <…> | |
| AE | 3 | <…> | <…> | |
| AE | 4 | <…> | <…> | |
| AE | 6 | <…> | <…> | |
| AE | 8 | <…> | <…> | |
| AE | 9 | <…> | <…> | |
| AE | 10 | <…> | <…> | |
| AE | 11 | <…> | <…> | |
| AE | 12 | <…> | <…> | |
| AE | 13 | <…> | <…> | |
| AE | 14 | <…> | <…> | |
| AE | 18 | <…> | <…> | |
| AE | 19 | <…> | <…> | |
| Vanilla | 1 | <…> | <…> | |
| Vanilla | 2 | <…> | <…> | |
| Vanilla | 3 | <…> | <…> | |
| Vanilla | 4 | <…> | <…> | |
| Vanilla | 6 | <…> | <…> | |
| Vanilla | 8 | <…> | <…> | |
| Vanilla | 9 | <…> | <…> | |
| Vanilla | 10 | <…> | <…> | |
| Vanilla | 11 | <…> | <…> | |
| Vanilla | 12 | <…> | <…> | |
| Vanilla | 13 | <…> | <…> | |
| Vanilla | 14 | <…> | <…> | |
| Vanilla | 18 | <…> | <…> | |
| Vanilla | 19 | <…> | <…> | |

## Moves (AE level 1)
| Move | Animation on the overlay | Looks right | Screenshot |
|---|---|---|---|
| Run | <…> | <…> | ae1-run.png |
| Walk (Alt) | <…> | <…> | ae1-walk.png |
| Turn in place (> 100°) | <…> | <…> | ae1-turn-in-place.png |
| Jump apex | <…> | <…> | ae1-jump-apex.png |
| Landing | <…> | <…> | ae1-landing.png |
| Roll (run + crouch press) | <…> | <…> | ae1-roll.png |
| Slide (sprint + crouch press) | <…> | <…> | ae1-slide.png |
| Crouch-run | <…> | <…> | ae1-crouch-run.png |
| Stairs (32° ramp) | <…> | <…> | ae1-stairs.png |
| Camera against a wall | <…> | <…> | ae1-wall.png |
| Collision view (F9) | — | <…> | ae1-collision.png |

FPS in Play (overlay after 300 frames): AE level 8 <…>, vanilla level 18 <…>, AE level 1 sprinting <…>; windowed walk
checks <min>–<max>.

## Pending the user (needs a person at the keyboard)
- The feel of the controls and the camera (spec Done-when 2): WASD relative to the camera, mouse look, wheel zoom,
  Shift sprint (and the double tap), Alt walk, Space jump (tap and hold), Ctrl/C crouch, roll and slide timing.
- F8 (free camera and back), Esc (picker; Play pauses and the mouse is released; Esc again resumes), the Play button.
- AE level 1: the invisible quad 927 (`Invisible | Vertical`, texture `NONE`) about 7 m ahead of the player start blocks
  the hall. Compare with the original game: if Oni lets Konoko through, the collision rule needs a refinement for
  Invisible-only `NONE` quads (collision.md §6).

## Findings
- <every deviation, fix (with before/after screenshot names) or note for a later milestone>
```

- [ ] **Step 6: Write the rules and findings into the format notes**

Append to `docs/formats/movement.md`:
```markdown

## 10. Rules added while implementing (milestone 3)

The controller (`src/OniNextgen.Simulation/CharacterController.cs`) follows §3–§8. Running the rules against Konoko's
data showed where they needed to be more precise; these are our rules, tagged **[R]** like the others.

- **R-Passive.** A request that only means "nothing to do" (Stand while standing, the crouch idle while crouched, Fly
  in the air, Stand after a slide) is passive: it chooses what follows an animation that has ended and never
  interrupts one. Without it the run stop (to state Standing, not atomic) is replaced by the idle one tick after it
  starts, because R-Interrupt looks up whenever the wanted type differs from the current one.
- **R-Anything.** A key that names the current state wins over a shortcut from `Anything`; `Anything` answers only when
  no key names the state. Otherwise (FlyingForward, Fly) chooses between `jump_fw_idle` and `jump_idle` at equal
  weights, and half of all running jumps land with the standing-jump family.
- **R-Turn (refined).** Steering depends on the current animation's type, not on its atomic range (run starts and walk
  steps are atomic, yet §7 finishes turns during them): Stand, the standing and crouching turns, RunStart, Run,
  RunStop, OneStepStop, WalkStart, Walk, WalkStop, Crouch, CrouchRun and CrouchWalk steer; everything else (jumps, Fly,
  the flail, landings, rolls, slides) and the slide's follow-ups (from state RunSlide) keep the facing. Only on the
  ground.
- **R-Ledge / R-Land.** Losing the floor forces Fly and touching it forces the landing, through any atomic range; a
  LandHard request in a Flying* state falls back to Land.
- **R-Capsule (made concrete).** The capsule floats with its bottom at the step-up height (4 units) and its top at
  max(4 + 2 × radius, 1.85 × pelvis height) (radius 3.5). Its top grows back (standing up) only where the bigger
  capsule fits.
- **Walk → run (§9).** By R-ToState, `walk_lt` (to WalkingRightDown) is replaced by `run_rt`, through `run_rt`'s
  replace-atomic shortcut from WalkingRightDown; §9's "`walk_lt` → `run_lt`" is the other reading of the same data.
- **Holes, measured.** For all 28 player starts (14 levels in each data set; 7 distinct classes) and both the plain
  and Sprint varients, the controller's requests without a candidate are exactly: CrouchStart × CrouchTurnLeft,
  CrouchTurnRight, CrouchWalk, CrouchRun (the crouch goes on to Crouch first); CrouchWalk × Run (settle into the crouch,
  stand, run) and CrouchWalk × Crouch (R-Hole-Type); Flying × LandHard and FlyingForward × LandHard (Land). Pinned by
  `MovementRealDataTests`.
```

Append to `docs/formats/collision.md`:
```markdown

## 6. Milestone 3 implementation and findings

- **Mesh.** §4's rule (mask 0x880F) is `LevelCollisionBuilder`; one static body per level with one concave shape whose
  back faces collide. Collision triangles per level (AE = vanilla): 1: 41,839 · 2: 23,816 · 3: 39,340 · 4: 26,827 ·
  6: 43,859 · 8: 56,802 · 9: 55,340 · 10: 46,184 · 11: 37,529 · 12: 47,094 · 13: 8,564 · 14: 40,601 · 18: 57,439 ·
  19: 41,505.
- **Character.** A capsule of radius 3.5 whose bottom floats 4 units (the step-up height) above the feet, swept with
  Godot's `MoveAndCollide` and slid along what it hits. Floor: five downward rays over the 3×3-unit foot square (§3),
  the highest hit with `|normal.y| ≥ 0.5` (60°) within 4 units above or below the feet. Landing tests the whole
  segment the feet travelled in the tick, so no fall speed can pass through a floor (the terminal speed, 4 units per
  tick, equals the step-up height).
- **Stairs.** From the foot of AE/vanilla level 1's warehouse stairs (32° ramp, quad 2897) she climbs the full 25 units
  without leaving the ground (`scripts/walk-check.sh`, "stairs" line).
- **Finding: level 1 quad 927.** `Invisible | Vertical`, texture `NONE`, 146 × 69 units in the plane z = −194, x from
  −1174 to −1028: an invisible wall across the warehouse hall about 7 m ahead of the player start (she slides along it).
  It is one of the 9 Invisible-only `NONE` quads of level 1 (§1 table) and collides under §4's rule. Whether the
  original game stops Konoko there is to be compared at the user's sign-off.
```

- [ ] **Step 7: Update the README**

Replace `README.md` with:
````markdown
# oni-nextgen

A non-commercial, cross-platform engine remaster for Bungie's *Oni* (2001), built with Godot 4 and C#.
**No game data is included.** You need your own copy of Oni; the engine reads its `GameDataFolder`.

## Layout
- `src/OniNextgen.Formats`: reads Oni's `.dat`/`.raw` files: levels, collision, textures, characters, animations (no Godot dependency)
- `src/OniNextgen.Simulation`: movement rules: the animation lookup, the 60 Hz character controller, pose blending (no Godot dependency)
- `src/OniNextgen.Tools`: `onitool`, a CLI for inspecting game data
- `tests/OniNextgen.Formats.Tests`: unit tests (formats and movement), plus real-data tests that run when the env vars below are set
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
saved folder, for example `ONI_DATA="$ONI_DATA_AE" godot-mono --path game`. Press F1 in the viewer for the controls.
A Godot launched from the macOS GUI does not see your shell's `ONI_DATA`, so the folder picker is used instead.

The start screen lists the levels (with *Open level* and *Play*) and switches to the Characters mode:
- **Levels**: *Open level* (or Enter, double-click) flies through a level (WASD, Q/E, right mouse to look). Placed
  characters stand at their spots in their idle pose; characters that are not present at level start are dimmed. F4
  characters on/off, F5 class labels, F6 only the characters present at start, F7 character lighting, F9 the collision
  triangles (green edges; invisible blockers show up).
- **Play** (button): control Konoko from the level's player start. WASD or the arrows move relative to the camera (W is
  always into the screen), the mouse orbits the camera, the wheel zooms, Shift sprints (or tap a direction twice), Alt
  walks, Space jumps (hold for higher), Ctrl or C crouches (press while running: roll; while sprinting: slide). F8
  switches to the free camera and back (Konoko waits), Esc shows the level list (Play pauses, the mouse is released;
  Esc again resumes). A click takes the mouse back after it was released.
- **Characters**: pick a class and an animation (type in the filter box). Space play/pause, Left/Right step a frame,
  the slider sets the speed (0.1×–2×), Loop and Root motion check boxes, L lighting, right mouse drag orbits, the wheel
  zooms, Esc goes back. Overlay animations (recoils, hits) play on top of the idle.

Scripted runs (arguments after `--`): `--level=N`, `--exit-after-load`, `--print-levels`, `--camera=x,y,z,yaw,pitch`,
`--screenshot=PATH` (needs a window), `--settle=N` (frames before the screenshot; use about 300 for a steady FPS
reading, since the first frames include shader compilation), `--collision`, `--character=CLASS` (or `all` with
`--exit-after-load`), `--anim=NAME`, `--frame=N`, `--orbit=yaw,pitch,distance`. Play: `--play` (with `--level=N`),
`--input=SCRIPT` (for example `wait:1s,forward:3s,forward+jump:20t,wait:2s`; actions `wait forward back left right walk
sprint jump crouch`, joined with `+`, durations `s`, `ms` or `t` ticks; the run then either freezes for `--screenshot`
or prints a walk-check line and exits 0 or 5), `--spawn=x,y,z,facing` (Oni units, degrees), `--orbit` relative to
Konoko's facing. Unattended runs give up after 180 s.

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
- `scripts/walk-check.sh`: in every level of both data sets, Play runs Konoko from the player start (stand, run, jump,
  stop) and checks that she never enters level geometry, always has a floor under her and ends on a floor, at 60+ FPS;
  plus a climb of the level 1 stairs. One line per run (30). Windowed by default (about 6 min); `WALK_HEADLESS=1` runs
  headless in about 30 s without the FPS check.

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
````

- [ ] **Step 8: Run everything and commit**

```bash
dotnet test
bash scripts/viewer-smoke.sh
bash scripts/walk-check.sh
git status --short    # only docs, README and any table-driven fixes; no PNG, no game data
git add -A
git commit -m "Verify movement visually; record the rules, findings and Play in the docs" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```
Expected: all tests pass; 30 smoke lines and 30 walk-check lines, both exit 0. Milestone 3's Done-when list (spec §1)
can be checked against `docs/viewer-checklist.md`: items 1, 3, 4, 5 and 6 are met by evidence; item 2's feel and the
interactive keys stay "pending user review".
