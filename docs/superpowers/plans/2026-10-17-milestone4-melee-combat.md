# Milestone 4: Hand-to-Hand Combat Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** In Play, Konoko fights sparring partners of any class the level places with Oni's real hand-to-hand moves (combos, direction moves, running, crouching and jumping attacks, the jump flip, throws, passive blocking, hit reactions, knockdowns and get-ups, health and death), driven by the original animations and their combat data, and automated duels pass in six levels of both data sets at 60+ FPS.

**Architecture:** `OniNextgen.Simulation` grows a deterministic 60 Hz `CombatWorld` that steps every `Fighter` in a fixed order: brains think on the previous tick's world (`PlayerBrain` with the soft lock, `SparringBrain`), fighters prepare (`AttackControl` turns punch/kick presses into attack types, combos and throws, and starts their animations), the milestone 3 `CharacterController` moves them (now with combat hooks and the soft lock's back runs and sidesteps), overlapping characters are pushed apart (vertical cylinders), and attacks land: bone spheres touch during active frames (R-HitTest) and are blocked (R-Block) or answered with reactions, knockback, throw damage and death. The Godot side hosts the world in Play: one `FighterView` per fighter (pose, health bar, hit flash), left/right mouse for punch/kick, sparring keys and a settings panel, and `--duel` automation with `scripts/duel-check.sh`.

**Tech Stack:** C# 12 / .NET 8 (net8.0, any SDK ≥ 8), xUnit 2.9, Godot 4.7.2 .NET (`godot-mono`), bash 3.2+ (macOS's `/bin/bash`), macOS dev machine (Apple M1 Max, 120 Hz display).

**Spec:** `docs/superpowers/specs/2026-10-12-milestone4-melee-combat-design.md`. Read §7 "Amendments after the format survey" first: it overrides earlier sections. The rules named R-… are in `docs/formats/combat.md` (attack parts, hit test, reactions, blocking, health and death; §9 oracles) and `docs/formats/throws-and-inputs.md` (input → attack type, combos, throws, air moves; §9 oracles); the movement rules it builds on are in `docs/formats/movement.md`. The milestone 3 spec, plan and code (`CharacterController`, `MovementSet`, `PlayMode`, the walk check) are the base: their principles, layering and error policy apply unchanged.

## Global Constraints

- Work happens on branch `m4-melee`, which the controller creates before Task 1 (no task creates or switches branches).
- Every commit message ends with a blank line and `Co-Authored-By: <the model that writes the commit> <noreply@anthropic.com>`. The shell setup below puts that model's name in `COMMIT_MODEL`; commits use `git commit -m "<subject>" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"`. Stage files with the explicit paths each task lists; never `git add -A` or `git add .`.
- Shell setup for every task. **Run every snippet in this plan with `bash`** (macOS's bash 3.2 is enough):
  ```bash
  cd ~/dev/oni-nextgen
  export PATH="$HOME/.dotnet:$PATH" DOTNET_ROOT="$HOME/.dotnet"
  export ONI_DATA_AE="$HOME/dev/oni-legal-data/Oni/AE/GameDataFolder"
  export ONI_DATA_VANILLA="$HOME/dev/oni-legal-data/Oni/GameDataFolder"
  export ONI_REFERENCE="$HOME/dev/oni-legal-data/reference"
  export ONISPLIT="$HOME/dev/oni-legal-data/Oni/AE/Tools/OniSplit.exe"
  export COMMIT_MODEL="Claude Sonnet 5"   # your own model name: the model that writes the commit
  SHOTS="$HOME/dev/oni-legal-data/screenshots/m4"; mkdir -p "$SHOTS"
  ```
  Unit-test runs that must not touch real data use `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`.
- The project must keep building after every task: `dotnet build game/OniNextgen.Game.csproj` (0 errors) and `dotnet test` (all pass; real-data tests skip without the env vars). Movement must not regress: tasks that touch the controller or Play run `WALK_HEADLESS=1 bash scripts/walk-check.sh` (30 `ok` lines, exit 0).
- `OniNextgen.Simulation` targets net8.0, references `OniNextgen.Formats` only and never Godot. It works in **raw Oni units and 60 Hz ticks** (1 unit = 0.1 m, 1 tick = 1/60 s); only `game/` converts, always through `OniSpace`. Facing is radians about +Y with forward = (sin f, 0, cos f); a character's +X is her left.
- **Never commit** Bungie data (`*.dat`, `*.raw`, `*.sep`, `*.bik`, `*.oni`), OniSplit output, screenshots or anything from the leaked Oni source. The leak is not consulted. Screenshots go to `$SHOTS` (`~/dev/oni-legal-data/screenshots/m4/`), outside the repository. Unit tests use synthetic data only (`MoveAnimations`, `CombatAnimations`, `StickHitShape`, `BoxCollisionWorld`, `TramWriter`).
- Simulation tests live in `tests/OniNextgen.Formats.Tests/Simulation/`; real-data tests use `[RealDataFact(...)]` in `tests/OniNextgen.Formats.Tests/RealDataTests/`.
- Godot project: `ImplicitUsings` is off in `game/` (write explicit `using`s), `TreatWarningsAsErrors` is off there and on everywhere else. `game/src/ViewerArgs.cs` stays free of Godot types (the test project compiles it). Godot is `godot-mono` 4.7.2 .NET (`GODOT="${GODOT:-$(command -v godot-mono)}"`). Windowed screenshots need a display (not `--headless`). **FPS below 60 is a failure**, read after `--settle=300` frames (the display's vsync cap is 120). **Automated runs never capture the mouse** (`ViewerArgs.Batch` covers `--input`, `--screenshot`, `--exit-after-load`).
- Combat constants (all named settings, tuned at the user's feel sign-off): block angle 20° as a half-angle (R-BlockAngle); knockback = the part's value (0.4 × damage) in units over 8 ticks (R-Knockback); a light hit longer than 20 ticks staggers for max(30, length) (R-Stagger); input buffer 8 ticks (R-Buffer); combo link blend 2 frames (R-ComboLink); R-DirFirst blend 6; crouch timing 4 ticks (R-CrouchTiming); throw cone ±45°, front/back split ±90° (R-ThrowCone, R-ThrowSide); soft lock range 40 units, cone ±60°, kept to 1.25 × range and for 30 ticks, turning 15°/tick (R-LockTurn); character cylinders use the capsule radius 3.5.
- All moves are enabled (spec §7 item 8): no first-level filter.

## Review Focus

Five input classes the spec implies but no rule-by-rule test covered, most likely first. Each is pinned by a test in the owning task.

1. **Clearing partners (X) or respawning while the soft lock holds one of them.** Expected: the lock drops a fighter that left the world at once; Konoko does not keep facing an empty spot. Task 11, `A_target_removed_from_the_world_is_dropped_at_once` (this test found a bug while planning).
2. **Several partners crowding Konoko.** Expected: every pair of living fighters stays apart (cylinders of radius 3.5 never overlap), not just a duel's two. Task 4, `Three_fighters_crowding_one_spot_end_up_apart`.
3. **Two attackers landing lethal hits on the same tick.** Expected: one death, one death reaction, no second hit on a corpse and no negative health. Task 7, `Two_lethal_hits_on_the_same_tick_kill_once`.
4. **A throw whose damage kills the victim.** Expected: the throw plays to its end, the victim lies down for good and no input gets it up. Task 9, `A_victim_killed_by_the_throw_damage_finishes_the_throw_and_stays_down`.
5. **A sparring partner whose opponent dies or is replaced (respawn).** Expected: it stops fighting a corpse and takes on the next living opponent. Task 12, `When_its_opponent_dies_it_stops_and_it_takes_on_the_next_one`.

## Rulings made while planning (deviations from the spec and its rules, with evidence)

All were built and run in a scratch copy of the repository while writing this plan: every task's tests fail before its implementation and pass after it, every task commit builds and passes `dotnet test`, and the walk checks and duels pass at the end (numbers below).

- **Task boundaries (spec §6).** Item 2 (world skeleton) is Task 4; item 3 is Tasks 5 (attack input, combos) and 6 (hit detection); item 4 is Task 7; item 5 Task 8; item 6 Task 9; item 7 Task 12; item 8 is Tasks 11 (player brain, soft lock), 14 (Play hosts the world), 15 (sparring partners); item 9 is Tasks 13 (real-data coverage) and 16 (duels); item 10 is Task 17. Added: Task 1 (combat data in the simulation), Tasks 2 and 3 (controller: the soft lock's locomotion, then combat hooks, split because each has its own test cycle and reviewer gate), Task 10 (the jump flip, spec §7 item 7).
- **The soft lock moves with Oni's back runs and sidesteps (R-LockMove, new).** Spec §1 makes W/A/S/D relative to the opponent "so Oni's direction + attack moves work as designed": the back attacks, the Willow and Twister kicks, back-run blocking and the sidestep attacks all start from the back-run and sidestep states, which milestone 3 never entered. With a target she keeps facing it (R-LockTurn: 15°/tick, 900°/s, also standing still) and the move direction relative to her facing picks forward runs, back runs or sidesteps, with Oni's own starts and stops. The walk modifier walks forward only. Out of a lock she finishes a back run or sidestep with its stop and then moves as in milestone 3.
- **When the lock engages.** The player brain locks the nearest living opponent within 40 units and ±60° of her facing on every tick, not only while attacking or moving: passive blocking needs her to face the opponent in her combat stance. The lock is kept out of the cone, and out of range for 30 ticks (up to 1.25 × range), and dropped at once when the target dies or leaves the world. An attack starts facing the target (R-LockSnap), except NoTurn side attacks and throws.
- **Combat mode** (combat.md §4.2) also holds while a fighter has a target, so a locked-on fighter stands in its combat idle, whose BlockHigh flag blocks; entering or leaving combat mode swaps an idle at once (R-VarientSwitch, new) instead of waiting up to 70 ticks for the plain idle to end.
- **R-HitTest details.** The geometry is the animation frame shown after the tick (`PoseFrame`, no transition blend); one sphere per bone, the victim's arms included (combat.md §10 open question; the oracle's "hit at 12, miss at 23" holds either way). Measured with our sphere test: the jab reaches a striker in his plain idle up to 15 units, the forward kick up to 20. Attacks hit only other teams; a thrown body hits anyone (R-Team, from combat.md §8).
- **Blocks end on time.** The block is held for the stun length, then its exit (`block1_end`) interrupts the loop at once (an active request), so "held for the stun length" is exact.
- **Throws.** A victim in a block animation (Blocking states) cannot be thrown: no target animation lists those states (data). The thrower's candidate must be able to interrupt (the standing throws replace the first run step through RunStart(A)). R-ThrowSpace checks the victim's capsule at its start spot. The victim slides to its spot over the target's blend length.
- **AI guard (new).** `CombatIntent.Guard` (sparring brain only) raises the block animation while held; a partner decides once per opponent attack whether to guard (chance 0.25 + 0.5 × (1 − aggression)), so it "blocks sometimes" (spec §1) and is not a wall. Between attacks it keeps stepping (circling, in and out).
- **Get-ups.** Lying down, a direction relative to her facing gets up that way (forward = Run, back = RunBackwards, sides = the turns; with crouch held, crouched get-ups); punch, kick and back + kick are the attack get-ups. The sparring brain waits the class's dazed time, then gets up the R-Getup way.
- **Final rotation.** An animation that runs to its end turns the facing by its final rotation (the back get-up kick, the jump back attacks), and the poser turns the captured pose back so the body does not spin during the blend.
- **Jump flip (R-FlipPhysics).** In the air the capsule's bottom follows the feet (`max(4, toe offset)`, the flip tucks them 8.7 up); when the capsule comes to rest on something, the landing test reaches up to its bottom (this also fixes a possible hover at a ledge edge). Measured: a tap jump clears a 14-unit ledge, a flip 19 (about 0.5 m more, as the survey said). The optional lift (`ControllerSettings.FlipLift`, `--flip-lift`) restarts the jump-hold lift once per jump; off by default.
- **Seven placed classes have no standing punch or kick** (`SH_dream_lab`, `SH_generic`, `Shinzom_generic`, `bdfem_1`–`4`, AE = vanilla): as sparring partners they move and block only (documented fallback, pinned by a real-data test). Every placed class has every reaction, get-up and death lookup the rules ask for.
- **Duels.** `--duel=CLASS` spawns a partner in front of the player start once she stands; `scripts/duel-check.sh` runs AE and vanilla levels 1, 3, 8, 11, 13 and 19 against a class each level places (striker, comguy, tanker, ninja, red, elite) with a fixed 21-second script. Pass: no ERROR or exception line, no fighter inside level geometry, no two fighters inside each other, both lost health, 60+ FPS. `--passive` and `--aggression` exist for screenshots and tuning.
- **Exit-time shape leak.** One windowed walk run printed `ERROR: 1 RID allocations of type 'P12GodotShape3D' were leaked at exit` (not reproducible in 4 reruns): a per-call shape query kept the probe capsule alive past quit. Task 14 reuses one query, disposes the query shapes when Play stops, and stops Play when the tree exits, because the scripts fail on any ERROR line.
- **Milestone 3 parked minors in code this milestone changes, fixed:** `--look` turned the camera while paused; the free-camera help line showed in Play.
- **Not done:** first-level move unlocks (spec §7 item 8 enables all moves), disarms and weapons (4b), super moves, hit-stop (combat.md §6: none in the data).

Measured in the scratch build: 449 tests pass with real data (none skipped); `scripts/viewer-smoke.sh` 30 lines, exit 0; `scripts/walk-check.sh` 30 lines, exit 0, windowed 118–120 FPS; `scripts/duel-check.sh` 12 duels, exit 0, windowed 120–145 FPS, headless in 25 s (AE and vanilla give identical duels: the world is deterministic).

## Spec coverage

| Requirement | Tasks |
|---|---|
| §1 controls: left mouse punch, right mouse kick | 14 |
| §1 soft lock (nearest in range and cone, W/A/S/D relative to it, camera free) | 2, 11, 14 |
| Done-when 1: every hand-to-hand move with Oni's animation (combos, direction moves, specials, throws) | 5, 9, 10, 13 (Konoko's real combos), 17 (screenshots) |
| Done-when 2: hits on active frames and reach, damage, stun, knockback; the block rule | 6, 7, 8 |
| Done-when 3: throws place both fighters by the data, end knocked down; get-ups | 7, 9, 12 |
| Done-when 4: health and death for every class, respawn, no overlap with characters or level | 1, 4, 7, 13, 14 (R respawn), 16 |
| Done-when 5: a partner of any placed class, fights back, blocks sometimes, recovers | 12, 13, 15 |
| Done-when 6: automated duels in several levels of both sets at 60+ FPS; rules unit-tested without Godot | 1–13, 16 |
| Done-when 7: the user signs off the feel | 17 (pending the user) |
| §3.1 CombatWorld order, brains, attacks, reactions, blocking, throws, collision, health | 4–12 |
| §3.2 Play hosts the world, spawn/cycle/clear keys, passive and aggression panel, health bars, hit flash, overlay (attack, last hit, lock target), `--duel` | 14, 15, 16 |
| §4 real-data tests (every class's lookups; sane attack parts) | 1, 6, 8, 9, 13 |
| §7.1 R-HitTest; ring and reach feed the AI and the lock | 6, 12 |
| §7.2 R-Block, R-BlockAngle, R-Half, R-BlockPush | 8 |
| §7.3 R-React, R-Behind, R-Stagger, R-Knockback | 7 |
| §7.4 health from ONCC plus placement delta, R-Death, invulnerable knockdowns by data | 1, 7 |
| §7.5 R-ComboGrammar, R-ComboWindow, R-ComboLink, R-Pause | 5 |
| §7.6 R-Throw, R-ThrowPlace, R-ThrowSpace, throw damage in the victim's animation | 9 |
| §7.7 jump flip, R-FlipPhysics, optional lift | 10, 14 |
| §7.8 all moves enabled | Global Constraints |

## File Structure

```
src/OniNextgen.Formats/
  Templates/Oncc.cs                        + OnccCombat, Oncc.ReadCombat (health 0xC58, fight timer 0xC4C, dazed 0x130/0x132, 0xC97)
  Domain/Placements.cs                     + CharacterPlacement.AdditionalHealth (CHAR 0x1C8)
src/OniNextgen.Simulation/
  MoveAnimation.cs                         + combat data: attack parts, self-damage, throw, invulnerability, pauses, links, final rotation, reach, toe heights
  MovementSet.cs                           Load: every non-overlay animation (movement and combat), decode cache, direct-link names
  CombatClass.cs                           CombatStats, CombatClass, CombatClassLoader (one class; every placed class of a level)
  PlayerLoader.cs                          PlayerSetup holds a CombatClass; Health = class + placement
  MovementIntent.cs                        + Face (soft lock), FromHeading; MoveDirection, MoveDirections
  ControllerSettings.cs                    + LockTurnRate, FlipLift
  CharacterController.cs                   + soft-lock locomotion, combat hooks (TryStart, Play, Hold, ReleaseAtomicAt, Push, LandAs, InCombat,
                                             final rotation), get-up input, block exits, the flip, public StateGroup
  CharacterPoser.cs                        + Turned: the captured pose follows a final rotation
  Brains.cs                                CombatIntent, IBrain, IdleBrain, DelegateBrain
  Fighter.cs                               FighterSetup, Fighter: health, team, target, combat mode, knockback, reactions, blocks, throws, death
  CombatWorld.cs                           CombatSettings, CombatWorld: the ordered 60 Hz step, character collision, hit application
  AttackInput.cs                           AttackPress, AttackInput (R-AttackInput, R-ComboGrammar), AttackControl (presses, combos, pauses)
  HitShapes.cs                             Sphere, IHitShape, PosedHitShape (R-HitTest bone spheres)
  HitTest.cs                               HitOutcome, HitEvent, HitTest (active frames, one hit per target)
  Reactions.cs                             Stance, Reactions (R-React, R-Behind, R-KDResist, R-Death, R-Block)
  Throws.cs                                Throws (R-Throw, R-ThrowPlace, R-ThrowSpace)
  PlayerBrain.cs                           PlayerInput, LockSettings, PlayerBrain (soft lock)
  SparringBrain.cs                         SparringSettings, SparringBrain
  SparringRoster.cs                        partner class list, settings, spawn spot
  DuelCheck.cs                             the duel check
  InputScript.cs                           + punch, kick; Controls (axes and buttons for the player brain)
tests/OniNextgen.Formats.Tests/
  Support/CombatAnimations.cs              Konoko's combat animations, handmade from the survey tables
  Support/CombatDriver.cs                  a combat world on a flat floor, run tick by tick with scripted fighters
  Support/StickHitShape.cs                 bone spheres for synthetic fighters
  Support/MoveAnimations.cs                + back runs, sidesteps, back jump, cartwheel; side speeds; flags
  Support/TramWriter.cs                    + position track
  Simulation/CombatDataTests.cs, SoftLockMovementTests.cs, ControllerCombatHooksTests.cs, CombatWorldTests.cs, AttackTests.cs,
             HitTests.cs, ReactionTests.cs, BlockTests.cs, ThrowTests.cs, FlipTests.cs, PlayerBrainTests.cs,
             SparringBrainTests.cs, SparringRosterTests.cs, DuelCheckTests.cs
  RealDataTests/CombatRealDataTests.cs     class loading, jab reach, block rule, throws, every class's lookups, every class spars
game/src/
  PlayMode.cs                              Play hosts a CombatWorld: fighters and views, player brain, respawn, sparring, duels
  FighterView.cs                           a fighter's character, health bar and hit flash
  PlayInput.cs                             + punch (LMB), kick (RMB), respawn (R), sparring keys
  SparringPanel.cs                         the F10 settings panel (class, passive, aggression, spawn, clear)
  Main.cs                                  loads the placed classes for Play, sparring panel, --duel, duel report
  GodotCollisionWorld.cs, PlayCamera.cs    query shapes released when Play stops (exit-time leak)
  DebugOverlay.cs                          help lines for combat and sparring; no free-camera line in Play
  ViewerArgs.cs                            + --flip-lift, --duel, --aggression, --passive
scripts/duel-check.sh                      automated duels in six levels of both data sets
docs/formats/combat.md, throws-and-inputs.md   rules added while implementing
docs/viewer-checklist.md                   + milestone 4 section
README.md                                  combat controls, sparring, duel check
```

---
### Task 1: Combat data in the simulation

Milestone 2 decodes every combat field of a TRAM and milestone 3's `MovementSet.Load` keeps only movement types.
This task carries the combat data (attack parts, self-damage, throw, invulnerability, pauses, direct links, final
rotation, reach and ring, the position track's toe heights) into `MoveAnimation`, loads every non-overlay animation of a
class (combat types included, with a decode cache shared by the classes of one load), reads the ONCC combat numbers
(health 0xC58, fight-mode timer 0xC4C, dazed wait 0x130/0x132, knockdown resistance 0xC97; combat.md §4.2, §7) and the
placement's extra health (CHAR 0x1C8), and bundles a class as a `CombatClass`. A real-data test checks every placed
class's health against the survey and every attack part's sanity (start inside the animation, damage > 0, knockback
= 0.4 × damage: R-Knockback holds for every part).

**Files:**
- Create: `src/OniNextgen.Simulation/CombatClass.cs`
- Modify: `src/OniNextgen.Formats/Domain/Placements.cs`, `src/OniNextgen.Formats/Templates/Oncc.cs`, `src/OniNextgen.Simulation/MoveAnimation.cs`, `src/OniNextgen.Simulation/MovementSet.cs`, `src/OniNextgen.Simulation/PlayerLoader.cs`
- Test (create): `tests/OniNextgen.Formats.Tests/RealDataTests/CombatRealDataTests.cs`, `tests/OniNextgen.Formats.Tests/Simulation/CombatDataTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Support/TramWriter.cs`, `tests/OniNextgen.Formats.Tests/Simulation/MovementSetTests.cs`

**Interfaces:**
- Consumes: Milestone 2/3: `Animation` (`Gameplay.Attacks/SelfDamage/Throw/Positions`, `Header`), `TramHeader` (`InvulnerableStart/End`,
  `HardPause`, `SoftPause`, `DirectAnimations` (raw links), `FirstLevel`, `FinalRotation`, `AttackMaxReach`, `AttackRing`),
  `TramAttack`, `TramSelfDamage`, `TramThrow`, `TramPosition`, `AnimationSet`/`AnimationSetEntry`, `CharacterLoader`,
  `CharacterLoadCache`, `PlacementLoader`, `CharObject.AdditionalHealth`, `InstanceReader`, `AirPhysics`, `PlayerLoader`;
  test support `TramWriter`, `PayloadWriter`, `AnimationPayloads`, `SyntheticCharacters`, `PlacementPayloads`, `TempDir`.
- Produces:
  - `MoveAnimation` init properties `IReadOnlyList<TramAttack> Attacks`, `IReadOnlyList<TramSelfDamage> SelfDamage`, `TramThrow? Throw`,
    `int InvulnerableStart`, `int InvulnerableEnd`, `int HardPause`, `int SoftPause`, `IReadOnlyList<string> DirectLinks` (short names),
    `int FirstLevel`, `float FinalRotation`, `float MaxReach`, `IReadOnlyList<float> AttackRing`, `IReadOnlyList<float> ToeHeights`;
    methods `bool Has(AnimationFlags flag)`, `bool IsAttack`, `bool IsInvulnerableAt(int frame)`, `float ToeHeightAt(int frame)`;
    `static MoveAnimation FromAnimation(Animation animation, int weight, IReadOnlyList<string>? directLinks = null)`.
  - `static MovementSet MovementSet.Load(AnimationSet set, IDictionary<InstanceRef, Animation>? cache = null)` (every type;
    `MovementSet.MovementTypes` is removed).
  - `sealed record OnccCombat(int Health, int FightModeTicks, ushort DazedMin, ushort DazedMax, bool KnockdownResistant)`;
    `static OnccCombat Oncc.ReadCombat(InstanceRef instance)`.
  - `int CharacterPlacement.AdditionalHealth { get; init; }`.
  - `sealed record CombatStats(int Health, int FightModeTicks, int DazedMin, int DazedMax, bool KnockdownResistant)` with
    `static readonly CombatStats Konoko` (200, 300, 6, 24, false) and `static CombatStats From(OnccCombat c)`.
  - `sealed class CombatClass` (`required Character Character`, `required MovementSet Moves`, `required AirPhysics Air`,
    `required CombatStats Stats`, `string Name`, `ControllerSettings Settings`).
  - `static class CombatClassLoader`: `CombatClass Load(LevelFiles files, InstanceRef oncc, LoadOptions? options = null,
    IDictionary<InstanceRef, Animation>? animationCache = null, CharacterLoadCache? characterCache = null)`;
    `IReadOnlyList<CombatClass> LoadPlaced(GameData data, int level, LoadOptions? options = null)`.
  - `PlayerSetup`: `required CombatClass Class` replaces the `Character`/`Moves`/`Air` init properties (they stay as read-only
    forwards); `int Health` (class health + placement extra).
  - Test support: `TramWriter.Positions` (`TramPosition[]?`, the position track).

- [ ] **Step 1: Write the failing tests**

In `tests/OniNextgen.Formats.Tests/Support/TramWriter.cs`, replace:
```csharp
    public Vector2[] Velocities { get; set; }
```
with:
```csharp
    public Vector2[] Velocities { get; set; }

    /// <summary>The position track (x, z, toe-to-head height, floor-to-toe offset per frame, in units); null writes zeros.</summary>
    public TramPosition[]? Positions { get; set; }
```

In `tests/OniNextgen.Formats.Tests/Support/TramWriter.cs`, replace:
```csharp
        U32(0x30, raw.Add(new byte[8 * Frames]));
```
with:
```csharp
        U32(0x30, raw.Add(Positions is null ? new byte[8 * Frames] : PositionTrack(Positions)));
```

In `tests/OniNextgen.Formats.Tests/Support/TramWriter.cs`, replace:
```csharp
    }

    private static byte[] Floats(float[] values) => values.SelectMany(BitConverter.GetBytes).ToArray();
```
with:
```csharp
    }

    private static byte[] PositionTrack(TramPosition[] positions)
    {
        var w = new PayloadWriter();
        foreach (var p in positions)
            w.Int16((short)MathF.Round(p.X * 100)).Int16((short)MathF.Round(p.Z * 100))
                .UInt16((ushort)MathF.Round(p.Height * 100)).Int16((short)MathF.Round(p.YOffset * 100));
        return w.ToArray();
    }

    private static byte[] Floats(float[] values) => values.SelectMany(BitConverter.GetBytes).ToArray();
```

Create `tests/OniNextgen.Formats.Tests/RealDataTests/CombatRealDataTests.cs`:
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The combat rules against the real data (docs/formats/combat.md §9, throws-and-inputs.md §9).</summary>
public class CombatRealDataTests
{
    /// <summary>Health of a few classes from the survey (combat.md §7), AE = vanilla.</summary>
    private static readonly Dictionary<string, int> SurveyHealth = new()
    {
        ["konoko_generic"] = 200, ["striker_easy_1"] = 40, ["striker_med_1"] = 55, ["comguy_1"] = 35, ["thug_wh_1"] = 25,
        ["muro_generic"] = 250, ["mutantmuro"] = 325, ["super_ninja_1"] = 400, ["elite_hard_1"] = 120,
    };

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_placed_class_loads_with_its_health_and_sane_attack_parts()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var seen = new HashSet<string>();
            foreach (int level in data.LevelNumbers)
            {
                foreach (var c in CombatClassLoader.LoadPlaced(data, level))
                {
                    Assert.True(c.Stats.Health > 0, $"{set} level {level} {c.Name}: health {c.Stats.Health}");
                    if (SurveyHealth.TryGetValue(c.Name, out int health)) Assert.Equal(health, c.Stats.Health);
                    if (!seen.Add(c.Name)) continue;
                    foreach (var a in c.Moves.Animations)
                    foreach (var part in a.Attacks)
                    {
                        string where = $"{set} {c.Name} {a.ShortName} part {part.Start}-{part.End}";
                        Assert.True(part.Start <= part.End && part.Start < a.FrameCount, where);
                        Assert.True(part.Damage > 0, where);
                        Assert.True(MathF.Abs(part.Knockback - 0.4f * part.Damage) < 1e-3f, $"{where}: knockback {part.Knockback}"); // R-Knockback
                    }
                }
            }
            Assert.True(seen.Count > 100, $"{set}: only {seen.Count} classes placed");
        }
    }
}
```

Create `tests/OniNextgen.Formats.Tests/Simulation/CombatDataTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

public class CombatDataTests
{
    [Fact]
    public void Load_carries_each_animations_combat_data()
    {
        var raw = new RawBlob();
        var b = new DatFileBuilder();
        int follow = AnimationPayloads.AddTram(b, raw, "TRAMjab2", T.Punch2);
        var jab = new TramWriter(16) { Type = T.Punch, Flags = AnimationFlags.BlockHigh };
        jab.Part(0x14, new PayloadWriter()
                .UInt32((uint)(BoneMask.RightWrist | BoneMask.RightFist)).Single(1.6f).UInt32((uint)AttackFlags.High)
                .UInt16(4).UInt16(8).UInt16(11).UInt16((ushort)T.HitHead).UInt16(2).UInt16(8).UInt16(0).UInt16(0).UInt16(0).UInt16(0)
                .ToArray()).Byte(0x182, 1)
            .Part(0x18, new PayloadWriter().UInt16(20).UInt16(12).ToArray()).Byte(0x183, 1)
            .Part(0x24, new PayloadWriter().Vector3(-0.67f, 1.41f, 9.76f).Single(MathF.PI).Single(12).UInt16((ushort)T.Thrown1).UInt16(0).ToArray())
            .U32(0x40, (uint)Link.Encode(follow)).F32(0x50, MathF.PI).F32(0x58, 13.8f).F32(0x64, 13.8f)
            .U16(0x150, 1).U16(0x152, 12).U16(0x17E, 9).Byte(0x180, 1).Byte(0x181, 5);
        jab.Positions = Enumerable.Range(0, 16).Select(f => new TramPosition(0, 0, 18f, f == 3 ? 8.5f : -0.6f)).ToArray();
        int jabIndex = b.Add("TRAM", "TRAMjab", jab.Build(raw));
        int trac = AnimationPayloads.AddTrac(b, "TRACk", -1, (100, jabIndex), (100, follow));
        var file = InstanceFile.Parse("level0_Final.dat", b.Build(), raw.ToRawFile("level0_Final.raw"));

        var set = MovementSet.Load(AnimationSetLoader.Load(new LevelFiles(file, file), new InstanceRef(file, trac)));

        var a = set.Animations[0];
        var part = Assert.Single(a.Attacks);
        Assert.Equal((BoneMask.RightWrist | BoneMask.RightFist, 1.6f, AttackFlags.High, (ushort)4, (ushort)8, (ushort)11, T.HitHead, (ushort)2, (ushort)8),
            (part.Bones, part.Knockback, part.Flags, part.Damage, part.Start, part.End, part.HitType, part.HitLength, part.StunLength));
        Assert.True(a.IsAttack);
        Assert.False(set.Animations[1].IsAttack);
        Assert.Equal(new TramSelfDamage(20, 12), Assert.Single(a.SelfDamage));
        Assert.Equal(T.Thrown1, a.Throw!.TargetType);
        Assert.Equal(12f, a.Throw.Distance);
        Assert.Equal(new[] { "jab2" }, a.DirectLinks);
        Assert.Empty(set.Animations[1].DirectLinks);
        Assert.Equal((1, 12, 9), (a.HardPause, a.SoftPause, a.FirstLevel));
        Assert.Equal(MathF.PI, a.FinalRotation);
        Assert.Equal(13.8f, a.MaxReach);
        Assert.Equal(13.8f, a.AttackRing[0]);
        Assert.True(a.Has(AnimationFlags.BlockHigh));
        Assert.Equal(8.5f, a.ToeHeightAt(3), 2);
        Assert.Equal(-0.6f, a.ToeHeightAt(99), 2);   // clamped to the last frame
        Assert.False(a.IsInvulnerableAt(0));
        Assert.True(a.IsInvulnerableAt(1) && a.IsInvulnerableAt(5));
        Assert.False(a.IsInvulnerableAt(6));
    }

    [Fact]
    public void Invulnerability_comes_from_the_flag_or_a_non_empty_frame_range()
    {
        static MoveAnimation With(AnimationFlags flags, int start, int end) => new()
        {
            Name = "x", Type = T.Stand, FromState = S.Standing, ToState = S.Standing, FrameCount = 10,
            Velocities = new Vector2[10], Heights = new float[10], Flags = flags, InvulnerableStart = start, InvulnerableEnd = end,
        };
        Assert.True(With(AnimationFlags.Invulnerable, 0, 0).IsInvulnerableAt(9));
        Assert.False(With(AnimationFlags.None, 0, 0).IsInvulnerableAt(0));      // (0, 0) means none (R-Inv)
        Assert.True(With(AnimationFlags.None, 0, 3).IsInvulnerableAt(0));       // e.g. throw_fw_p_tgt 0–103
        Assert.False(With(AnimationFlags.None, 0, 3).IsInvulnerableAt(4));
    }

    [Fact]
    public void Oncc_combat_fields_are_read_from_their_offsets()
    {
        var payload = SyntheticCharacters.ClassPayload(1, 2, 3, 1, 1);
        BitConverter.GetBytes(300u).CopyTo(payload, 0xC4C - 8);
        BitConverter.GetBytes(40u).CopyTo(payload, 0xC58 - 8);
        BitConverter.GetBytes((ushort)96).CopyTo(payload, 0x130 - 8);
        BitConverter.GetBytes((ushort)138).CopyTo(payload, 0x132 - 8);
        payload[0xC97 - 8] = 1;
        var b = new DatFileBuilder();
        b.Add("ONCC", "ONCCx", payload);

        var read = Oncc.ReadCombat(new InstanceRef(InstanceFile.Parse("t.dat", b.Build()), 0));

        Assert.Equal(new OnccCombat(40, 300, 96, 138, true), read);
        Assert.Equal(new CombatStats(40, 300, 96, 138, true), CombatStats.From(read));
    }

    [Fact]
    public void LoadPlaced_loads_every_placed_class_once_in_placement_order_and_skips_unresolved_ones()
    {
        using var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path, level1Extras: (b, raw) => PlacementPayloads.AddCharacters(b, raw,
            new CharSpec(1, "guard", "char_1", new Vector3(5, 0, 5), 0),
            new CharSpec(2, "konoko_generic", "char_0", new Vector3(10, 2, -3), 90, CharacterFlags.IsPlayer),
            new CharSpec(3, "nobody", "char_2", Vector3.Zero, 0),
            new CharSpec(4, "guard", "char_3", Vector3.Zero, 0)));
        using var data = GameData.Open(dir.Path);

        var classes = CombatClassLoader.LoadPlaced(data, 1);

        Assert.Equal(new[] { "guard", "konoko_generic" }, classes.Select(c => c.Name));
        Assert.Equal(new[] { "KONOKOidle1", "KONOKOrun" }, classes[0].Moves.Animations.Select(a => a.ShortName));
        Assert.Equal(1.75f, classes[0].Settings.BodyScale, 5);

        var player = PlayerLoader.Load(data, 1)!;
        Assert.Equal(new CombatStats(0, 0, 0, 0, false), player.Class.Stats);   // the synthetic classes have no combat block
        Assert.Equal(50, player.Placement.AdditionalHealth);                    // PlacementPayloads writes 50 at 0x1C8
        Assert.Equal(50, player.Health);
    }
}
```

In `tests/OniNextgen.Formats.Tests/Simulation/MovementSetTests.cs`, replace:
```csharp
    public void Load_decodes_the_movement_entries_of_a_merged_collection()
```
with:
```csharp
    public void Load_decodes_every_non_overlay_entry_of_a_merged_collection()
```

In `tests/OniNextgen.Formats.Tests/Simulation/MovementSetTests.cs`, replace:
```csharp
        Assert.Equal(new[] { "run", "idle", "sprint" }, set.Animations.Select(a => a.ShortName));
```
with:
```csharp
        Assert.Equal(new[] { "run", "idle", "punch", "sprint" }, set.Animations.Select(a => a.ShortName));   // no overlay, panic or weapon
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~CombatDataTests|FullyQualifiedName~CombatRealDataTests|FullyQualifiedName~MovementSetTests"`
Expected: the build FAILS with errors such as `error CS1061: 'MoveAnimation' does not contain a definition for
'IsInvulnerableAt'`, `… 'ToeHeightAt'`, `… 'Throw'`, `… 'DirectLinks'` and `error CS0246: The type or namespace name
'CombatStats' could not be found`.

- [ ] **Step 3: Change `src/OniNextgen.Formats/Domain/Placements.cs`**

In `src/OniNextgen.Formats/Domain/Placements.cs`, replace:
```csharp
{
    public bool IsPlayer => (Flags & CharacterFlags.IsPlayer) != 0;
```
with:
```csharp
{
    /// <summary>Health added to the class's base health (CHAR 0x1C8; docs/formats/combat.md §7).</summary>
    public int AdditionalHealth { get; init; }

    public bool IsPlayer => (Flags & CharacterFlags.IsPlayer) != 0;
```

In `src/OniNextgen.Formats/Domain/Placements.cs`, replace:
```csharp
        new(c.Id, c.ClassName, c.Name, c.Weapon, c.Position, c.Rotation.Y, c.Flags, c.Team);
```
with:
```csharp
        new(c.Id, c.ClassName, c.Name, c.Weapon, c.Position, c.Rotation.Y, c.Flags, c.Team) { AdditionalHealth = c.AdditionalHealth };
```

- [ ] **Step 4: Change `src/OniNextgen.Formats/Templates/Oncc.cs`**

In `src/OniNextgen.Formats/Templates/Oncc.cs`, replace:
```csharp
    float MaxDamageFallingHeight);
```
with:
```csharp
    float MaxDamageFallingHeight);

/// <summary>
/// The ONCC fields hand-to-hand combat uses (docs/formats/combat.md §4.2, §7): base health (0xC58), the fight-mode
/// timer (0xC4C), the AI's random wait before getting up (0x130/0x132) and knockdown resistance ("can't touch this", 0xC97).
/// </summary>
public sealed record OnccCombat(int Health, int FightModeTicks, ushort DazedMin, ushort DazedMax, bool KnockdownResistant);
```

In `src/OniNextgen.Formats/Templates/Oncc.cs`, replace:
```csharp
            r.ReadSingle(0x18), r.ReadUInt16(0x1C), r.ReadUInt16(0x1E), r.ReadSingle(0x20), r.ReadSingle(0x24));
    }
}
```
with:
```csharp
            r.ReadSingle(0x18), r.ReadUInt16(0x1C), r.ReadUInt16(0x1E), r.ReadSingle(0x20), r.ReadSingle(0x24));
    }

    public static OnccCombat ReadCombat(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        if (r.Size < MinSize) throw r.Error(0, $"instance is {r.Size} bytes, expected at least 0x{MinSize:X}");
        return new OnccCombat((int)Math.Min(r.ReadUInt32(0xC58), int.MaxValue), (int)Math.Min(r.ReadUInt32(0xC4C), int.MaxValue),
            r.ReadUInt16(0x130), r.ReadUInt16(0x132), r.ReadByte(0xC97) != 0);
    }
}
```

- [ ] **Step 5: Create `src/OniNextgen.Simulation/CombatClass.cs`**

Create `src/OniNextgen.Simulation/CombatClass.cs`:
```csharp
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// A class's combat numbers from its ONCC (docs/formats/combat.md §4.2, §7), in hit points and ticks: base health, the
/// fight-mode timer, the AI's random wait before getting up and knockdown resistance. Defaults are Konoko's.
/// </summary>
public sealed record CombatStats(int Health, int FightModeTicks, int DazedMin, int DazedMax, bool KnockdownResistant)
{
    public static readonly CombatStats Konoko = new(200, 300, 6, 24, false);

    public static CombatStats From(OnccCombat c) => new(c.Health, c.FightModeTicks, c.DazedMin, c.DazedMax, c.KnockdownResistant);
}

/// <summary>Everything the combat world needs about a character class: body and textures, animations, air and combat numbers.</summary>
public sealed class CombatClass
{
    public required Character Character { get; init; }
    public required MovementSet Moves { get; init; }
    public required AirPhysics Air { get; init; }
    public required CombatStats Stats { get; init; }

    /// <summary>The class name without the ONCC prefix.</summary>
    public string Name => Character.ClassName;

    public ControllerSettings Settings => new() { Air = Air, BodyScale = Character.BodyScale };

    public override string ToString() => Name;
}

public static class CombatClassLoader
{
    /// <summary>
    /// Loads one class while the level's files are open. <paramref name="cache"/> shares decoded animations between the
    /// classes of one load (most classes share their parent collections).
    /// </summary>
    public static CombatClass Load(LevelFiles files, InstanceRef oncc, LoadOptions? options = null,
        IDictionary<InstanceRef, Animation>? animationCache = null, CharacterLoadCache? characterCache = null)
    {
        var character = CharacterLoader.Load(files, oncc, options, characterCache);
        return new CombatClass
        {
            Character = character,
            Moves = MovementSet.Load(character.Animations, animationCache),
            Air = AirPhysics.From(Oncc.ReadAir(oncc)),
            Stats = CombatStats.From(Oncc.ReadCombat(oncc)),
        };
    }

    /// <summary>
    /// Every class the level places, once each, in placement order (spec §3.2 "a class list"). Classes that resolve
    /// nowhere (vanilla level 18's two striker_easy_1) are skipped; format errors propagate.
    /// </summary>
    public static IReadOnlyList<CombatClass> LoadPlaced(GameData data, int level, LoadOptions? options = null)
    {
        using var files = data.OpenLevel(level);
        var animations = new Dictionary<InstanceRef, Animation>();
        var characters = new CharacterLoadCache();
        var result = new List<CombatClass>();
        foreach (string name in PlacementLoader.Read(files.Level).Select(p => p.ClassName).Distinct(StringComparer.Ordinal))
        {
            if (CharacterLoader.Find(files, name) is not { } oncc) continue;
            result.Add(Load(files, oncc, options, animations, characters));
        }
        return result;
    }
}
```

- [ ] **Step 6: Change `src/OniNextgen.Simulation/MoveAnimation.cs`**

In `src/OniNextgen.Simulation/MoveAnimation.cs`, replace:
```csharp
/// What the movement rules need of one animation (docs/formats/movement.md §1–2): its lookup key, timing, atomic range,
/// shortcuts and root motion. <see cref="Source"/> is the decoded animation used for posing; unit tests leave it null.
```
with:
```csharp
/// What the movement and combat rules need of one animation (docs/formats/movement.md §1–2, combat.md,
/// throws-and-inputs.md): its lookup key, timing, atomic range, shortcuts, root motion and combat data (attack parts,
/// throw, self-damage, invulnerability, pauses, direct links). <see cref="Source"/> is the decoded animation used for
/// posing; unit tests leave it null.
```

In `src/OniNextgen.Simulation/MoveAnimation.cs`, replace:
```csharp
    public Animation? Source { get; init; }

    public string ShortName => Name.StartsWith("TRAM", StringComparison.Ordinal) ? Name[4..] : Name;
```
with:
```csharp
    public Animation? Source { get; init; }

    /// <summary>Attack parts: active frames [Start, End], damage, hit type and lengths (combat.md §1).</summary>
    public IReadOnlyList<TramAttack> Attacks { get; init; } = Array.Empty<TramAttack>();

    /// <summary>Damage the character takes at given frames of its own animation (throw targets, combat.md §8).</summary>
    public IReadOnlyList<TramSelfDamage> SelfDamage { get; init; } = Array.Empty<TramSelfDamage>();

    /// <summary>Throw pairing of a thrower's animation: victim offset and turn, range, the victim's animation type.</summary>
    public TramThrow? Throw { get; init; }

    /// <summary>Frames [InvulnerableStart, InvulnerableEnd] are invulnerable; (0, 0) means none (R-Inv).</summary>
    public int InvulnerableStart { get; init; }
    public int InvulnerableEnd { get; init; }

    /// <summary>Ticks after the animation without input (hard) or without a new attack (soft), unless a direct link follows (R-Pause).</summary>
    public int HardPause { get; init; }
    public int SoftPause { get; init; }

    /// <summary>Short names of the animations that may follow without a pause (combo links, R-ComboLink).</summary>
    public IReadOnlyList<string> DirectLinks { get; init; } = Array.Empty<string>();

    /// <summary>The first level where the move is available (vanilla's chapter unlocks; R-FirstLevel).</summary>
    public int FirstLevel { get; init; }

    /// <summary>Facing change (radians, + turns left) applied when the animation ends (e.g. the back get-up kick).</summary>
    public float FinalRotation { get; init; }

    /// <summary>The attack's farthest horizontal reach and its per-10° ring (combat.md §2; for the AI and the soft lock).</summary>
    public float MaxReach { get; init; }
    public IReadOnlyList<float> AttackRing { get; init; } = Array.Empty<float>();

    /// <summary>Floor-to-toe offset of the body per frame (position track; the flip tucks the feet up, R-FlipPhysics).</summary>
    public IReadOnlyList<float> ToeHeights { get; init; } = Array.Empty<float>();

    public string ShortName => Name.StartsWith("TRAM", StringComparison.Ordinal) ? Name[4..] : Name;
```

In `src/OniNextgen.Simulation/MoveAnimation.cs`, replace:
```csharp
    public static MoveAnimation FromAnimation(Animation animation, int weight)
```
with:
```csharp
    public bool Has(AnimationFlags flag) => (Flags & flag) != 0;

    public bool IsAttack => Attacks.Count > 0;

    /// <summary>Invulnerable by flag (whole animation) or inside the invulnerable frame range (combat.md §3 item 5).</summary>
    public bool IsInvulnerableAt(int frame) =>
        Has(AnimationFlags.Invulnerable)
        || (!(InvulnerableStart == 0 && InvulnerableEnd == 0) && frame >= InvulnerableStart && frame <= InvulnerableEnd);

    /// <summary>The floor-to-toe offset at a frame, 0 when the animation has no position track.</summary>
    public float ToeHeightAt(int frame) => ToeHeights.Count == 0 ? 0 : ToeHeights[Math.Clamp(frame, 0, ToeHeights.Count - 1)];

    /// <param name="directLinks">Short names of the animation's direct links (the header stores raw links).</param>
    public static MoveAnimation FromAnimation(Animation animation, int weight, IReadOnlyList<string>? directLinks = null)
```

In `src/OniNextgen.Simulation/MoveAnimation.cs`, replace:
```csharp
            Source = animation,
```
with:
```csharp
            Source = animation,
            Attacks = animation.Gameplay.Attacks,
            SelfDamage = animation.Gameplay.SelfDamage,
            Throw = animation.Gameplay.Throw,
            InvulnerableStart = h.InvulnerableStart,
            InvulnerableEnd = h.InvulnerableEnd,
            HardPause = h.HardPause,
            SoftPause = h.SoftPause,
            DirectLinks = directLinks ?? Array.Empty<string>(),
            FirstLevel = h.FirstLevel,
            FinalRotation = h.FinalRotation,
            MaxReach = h.AttackMaxReach,
            AttackRing = h.AttackRing,
            ToeHeights = animation.Gameplay.Positions.Select(p => p.YOffset).ToArray(),
```

- [ ] **Step 7: Change `src/OniNextgen.Simulation/MovementSet.cs`**

In `src/OniNextgen.Simulation/MovementSet.cs`, replace:
```csharp
using System.Numerics;
```
with:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;
```

In `src/OniNextgen.Simulation/MovementSet.cs`, replace:
```csharp
/// A class's movement animations with Oni's (state, type, varient) lookup (docs/formats/movement.md §3): primary keys,
```
with:
```csharp
/// A class's animations (movement and combat) with Oni's (state, type, varient) lookup (docs/formats/movement.md §3): primary keys,
```

In `src/OniNextgen.Simulation/MovementSet.cs`, replace:
```csharp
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
```
with:
```csharp
    public const int DefaultBlend = 8;
```

In `src/OniNextgen.Simulation/MovementSet.cs`, replace:
```csharp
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
```
with:
```csharp
    /// The class's animations from its merged collection (decodes each TRAM, so the collection's files must still be
    /// open): every type, movement and combat alike. Overlays and varients with bits other than Sprint and Combat
    /// (weapons, panic) are left out. <paramref name="cache"/> shares decoded animations between the classes of one load.
    /// </summary>
    public static MovementSet Load(AnimationSet set, IDictionary<InstanceRef, Animation>? cache = null)
    {
        cache ??= new Dictionary<InstanceRef, Animation>();
        var moves = new List<MoveAnimation>();
        foreach (var entry in set.Entries)
        {
            if (entry.IsOverlay) continue;
            if ((entry.Varient & ~(AnimationVarient.Sprint | AnimationVarient.Combat)) != 0) continue;
            if (!cache.TryGetValue(entry.Instance, out var animation))
                cache[entry.Instance] = animation = AnimationLoader.Load(entry.Instance);
            moves.Add(MoveAnimation.FromAnimation(animation, entry.Weight, LinkNames(entry.Instance, entry.Header.DirectAnimations)));
        }
        return new MovementSet(moves);
    }

    /// <summary>The short names a TRAM's raw direct links point at (placeholders keep their names).</summary>
    private static IReadOnlyList<string> LinkNames(InstanceRef tram, int[] links)
    {
        var names = new List<string>();
        foreach (int link in links)
        {
            if (link == 0 || (link & 0xFF) != 1) continue;
            int index = (int)((uint)link >> 8);
            if (index >= tram.File.Instances.Count || tram.File.Instances[index].Name is not { } name) continue;
            names.Add(name.StartsWith("TRAM", StringComparison.Ordinal) ? name[4..] : name);
        }
        return names;
```

- [ ] **Step 8: Change `src/OniNextgen.Simulation/PlayerLoader.cs`**

In `src/OniNextgen.Simulation/PlayerLoader.cs`, replace:
```csharp
/// <summary>Everything Play needs about a level's player start: where, which class, its moves and air constants.</summary>
public sealed class PlayerSetup
{
    public required CharacterPlacement Placement { get; init; }
    public required Character Character { get; init; }
    public required MovementSet Moves { get; init; }
    public required AirPhysics Air { get; init; }
```
with:
```csharp
/// <summary>Everything Play needs about a level's player start: where, which class, its moves, air and combat numbers.</summary>
public sealed class PlayerSetup
{
    public required CharacterPlacement Placement { get; init; }
    public required CombatClass Class { get; init; }

    public Character Character => Class.Character;
    public MovementSet Moves => Class.Moves;
    public AirPhysics Air => Class.Air;
```

In `src/OniNextgen.Simulation/PlayerLoader.cs`, replace:
```csharp
    public ControllerSettings Settings => new() { Air = Air, BodyScale = Character.BodyScale };
```
with:
```csharp
    public ControllerSettings Settings => Class.Settings;

    /// <summary>The player's starting health: the class's base health plus the placement's extra health.</summary>
    public int Health => Class.Stats.Health + Placement.AdditionalHealth;
```

In `src/OniNextgen.Simulation/PlayerLoader.cs`, replace:
```csharp
    /// The level's player start (the CHAR placement with the IsPlayer flag) with its class, movement animations and air
    /// constants, loaded while the level's files are open. Null when the level has no player start or its class resolves
```
with:
```csharp
    /// The level's player start (the CHAR placement with the IsPlayer flag) with its class, animations, air constants and
    /// combat numbers, loaded while the level's files are open. Null when the level has no player start or its class resolves
```

In `src/OniNextgen.Simulation/PlayerLoader.cs`, replace:
```csharp
        var character = CharacterLoader.Load(files, oncc, options);
        return new PlayerSetup
        {
            Placement = placement,
            Character = character,
            Moves = MovementSet.Load(character.Animations),
            Air = AirPhysics.From(Oncc.ReadAir(oncc)),
        };
```
with:
```csharp
        return new PlayerSetup { Placement = placement, Class = CombatClassLoader.Load(files, oncc, options) };
```

- [ ] **Step 9: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~CombatDataTests|FullyQualifiedName~CombatRealDataTests|FullyQualifiedName~MovementSetTests"`
Expected: PASS: 15 passed, 1 skipped (the real-data test is skipped here).

- [ ] **Step 10: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 323 passed and 23 skipped without the data; 346 passed and none skipped with it; the game builds with 0 errors.

- [ ] **Step 11: Run the real-data test**

Run: `dotnet test --filter "FullyQualifiedName~CombatRealDataTests"`
Expected: PASS, 1 test (about 5 s): every class placed in any level of both data sets loads with a positive health
(Konoko 200, `striker_easy_1` 40, `comguy_1` 35, `thug_wh_1` 25, Mutant Muro 325, …) and more than 100 classes per set
have sane attack parts.

- [ ] **Step 12: Commit**

```bash
git add src/OniNextgen.Formats/Domain/Placements.cs \
  src/OniNextgen.Formats/Templates/Oncc.cs \
  src/OniNextgen.Simulation/CombatClass.cs \
  src/OniNextgen.Simulation/MoveAnimation.cs \
  src/OniNextgen.Simulation/MovementSet.cs \
  src/OniNextgen.Simulation/PlayerLoader.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/CombatRealDataTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/CombatDataTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/MovementSetTests.cs \
  tests/OniNextgen.Formats.Tests/Support/TramWriter.cs
git commit -m "Carry combat data into the simulation: attack parts, throws, ONCC combat numbers" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```


### Task 2: Soft-lock locomotion: facing a target, back runs and sidesteps

Spec §1: in combat range Konoko turns toward her opponent and W/A/S/D become relative to it, "so Oni's direction +
attack moves work as designed". Those moves start from the back-run and sidestep states (back attacks, the Willow and
Twister kicks, back-run blocking, sidestep attacks), which milestone 3 never entered. `MovementIntent.Face` carries the
direction to keep facing; with it the controller turns toward it at the lock rate (R-LockTurn, 900°/s, standing still
too) and picks Oni's own families from the move direction relative to her facing (R-LockMove): forward runs, back runs,
sidesteps, their first steps, stops and transitions (`run_ss`, `run_bk_ss`, `ss_lt_run`), the back jump and the crouch
escapes (roll, back cartwheel, side rolls). Without a face she finishes a back run or sidestep with its stop and moves as
in milestone 3. `MoveDirections.Of` classifies a direction relative to a facing (diagonals count as forward/back, R-AttackInput).

**Files:**
- Modify: `src/OniNextgen.Simulation/CharacterController.cs`, `src/OniNextgen.Simulation/ControllerSettings.cs`, `src/OniNextgen.Simulation/MovementIntent.cs`
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/SoftLockMovementTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Support/MoveAnimations.cs`

**Interfaces:**
- Consumes: Milestone 3: `CharacterController` (`WantedType`, `Turn`, `Start`, `Group`, `StateGroup`, `SteeringTypes`), `MovementIntent`,
  `ControllerSettings`, test support `MoveAnimations.Move`/`Sc`/`KonokoAnimations`, `ControllerDriver` (`North/South/East/West`, `Move`).
- Produces:
  - `MovementIntent(Vector2 Direction, bool Walk = false, bool Sprint = false, bool Jump = false, bool Crouch = false,
    Vector2? Face = null)`; `static Vector2 MovementIntent.FromHeading(float forward, float right, Vector2 heading)`.
  - `enum MoveDirection { None, Forward, Back, Left, Right }`; `static MoveDirection MoveDirections.Of(Vector2 direction, float facing)`.
  - `float ControllerSettings.LockTurnRate` (15, degrees per tick).
  - Test support: `MoveAnimations.Move(…, float side = 0, AnimationFlags flags = None, params TramShortcut[] shortcuts)` and Konoko's
    back runs, sidesteps, back jump and back cartwheel in `KonokoAnimations()`.

- [ ] **Step 1: Write the failing tests**

In `tests/OniNextgen.Formats.Tests/Support/MoveAnimations.cs`, replace:
```csharp
    public static MoveAnimation Move(string name, T type, S from, S to, int frames, float speed = 0, float height = 9.32f,
        bool atomic = false, AnimationVarient varient = AnimationVarient.None, int weight = 100, int endInterpolation = 0,
        params TramShortcut[] shortcuts) => new()
```
with:
```csharp
    /// <param name="speed">Forward root motion per frame (+Z, negative = backward).</param>
    /// <param name="side">Sideways root motion per frame (+X = to the character's left).</param>
    public static MoveAnimation Move(string name, T type, S from, S to, int frames, float speed = 0, float height = 9.32f,
        bool atomic = false, AnimationVarient varient = AnimationVarient.None, int weight = 100, int endInterpolation = 0,
        float side = 0, params TramShortcut[] shortcuts) => new()
```

In `tests/OniNextgen.Formats.Tests/Support/MoveAnimations.cs`, replace:
```csharp
        Velocities = Enumerable.Repeat(new Vector2(0, speed), frames).ToArray(),
```
with:
```csharp
        Velocities = Enumerable.Repeat(new Vector2(side, speed), frames).ToArray(),
```

In `tests/OniNextgen.Formats.Tests/Support/MoveAnimations.cs`, replace:
```csharp
        Move("KONOKOrun1stepa", T.RunStart, S.Standing, S.RunStart, 13, 2.3f / 13, atomic: true),
```
with:
```csharp
        Move("KONOKOrun1stepa", T.RunStart, S.Standing, S.RunStart, 13, 2.3f / 13, atomic: true,
            shortcuts: new[] { Sc(S.RunningBackLeftDown, 10), Sc(S.RunningBackRightDown, 10) }),
```

In `tests/OniNextgen.Formats.Tests/Support/MoveAnimations.cs`, replace:
```csharp
            endInterpolation: 6, shortcuts: new[] { Sc(S.RunningLeftDown, 6), Sc(S.RunningRightDown, 6), Sc(S.RunStart, 6, true) }),
```
with:
```csharp
            endInterpolation: 6, shortcuts: new[] { Sc(S.RunningLeftDown, 6), Sc(S.RunningRightDown, 6), Sc(S.RunStart, 6, true) }),

        // Backward runs and sidesteps (the soft lock's S, A and D; movement.md §1.1, real frames and distances).
        Move("KONOKOrun_bk_1stepa", T.RunBackwardsStart, S.Standing, S.RunBackStart, 14, -2.9f / 14, atomic: true,
            shortcuts: new[] { Sc(S.RunningLeftDown, 12), Sc(S.RunningRightDown, 12) }),
        Move("KONOKOrun_bk_start", T.RunBackwards, S.RunBackStart, S.RunningBackRightDown, 14, -7.3f / 14),
        Move("KONOKOrun_bk_rt", T.RunBackwards, S.RunningBackRightDown, S.RunningBackLeftDown, 19, -15.4f / 19),
        Move("KONOKOrun_bk_lt", T.RunBackwards, S.RunningBackLeftDown, S.RunningBackRightDown, 19, -15.2f / 19),
        Move("KONOKOrun_bk_1stepb", T.OneStepStop, S.RunBackStart, S.Standing, 14, -5.6f / 14),
        Move("KONOKOrun_bk_stop", T.RunStop, S.None, S.Standing, 20, -3.7f / 20,
            shortcuts: new[] { Sc(S.RunningBackLeftDown, 8), Sc(S.RunningBackRightDown, 8) }),
        Move("KONOKOss_lt_1stepa", T.RunSidestepLeftStart, S.Standing, S.SidestepLeftStart, 10, side: 2.9f / 10, atomic: true,
            shortcuts: new[] { Sc(S.SidestepRightLeftDown, 10), Sc(S.SidestepRightRightDown, 10), Sc(S.SidestepRightStart, 8) }),
        Move("KONOKOss_lt_start", T.RunSidestepLeft, S.SidestepLeftStart, S.SidestepLeftLeftDown, 10, side: 5.3f / 10),
        Move("KONOKOss_lt_lt", T.RunSidestepLeft, S.SidestepLeftLeftDown, S.SidestepLeftRightDown, 19, side: 16.4f / 19),
        Move("KONOKOss_lt_rt", T.RunSidestepLeft, S.SidestepLeftRightDown, S.SidestepLeftLeftDown, 19, side: 15.5f / 19),
        Move("KONOKOss_lt_1stepb", T.OneStepStop, S.SidestepLeftStart, S.Standing, 17, side: 3.0f / 17, atomic: true),
        Move("KONOKOss_lt_stop", T.RunStop, S.None, S.Standing, 26, side: 10.2f / 26,
            shortcuts: new[] { Sc(S.SidestepLeftLeftDown, 10), Sc(S.SidestepLeftRightDown, 10) }),
        Move("KONOKOss_rt_1stepa", T.RunSidestepRightStart, S.Standing, S.SidestepRightStart, 10, side: -3.0f / 10, atomic: true,
            shortcuts: new[] { Sc(S.SidestepLeftLeftDown, 10), Sc(S.SidestepLeftRightDown, 10), Sc(S.SidestepLeftStart, 8) }),
        Move("KONOKOss_rt_start", T.RunSidestepRight, S.SidestepRightStart, S.SidestepRightRightDown, 10, side: -5.1f / 10),
        Move("KONOKOss_rt_lt", T.RunSidestepRight, S.SidestepRightLeftDown, S.SidestepRightRightDown, 19, side: -15.5f / 19),
        Move("KONOKOss_rt_rt", T.RunSidestepRight, S.SidestepRightRightDown, S.SidestepRightLeftDown, 19, side: -16.4f / 19),
        Move("KONOKOss_rt_1stepb", T.OneStepStop, S.SidestepRightStart, S.Standing, 17, side: -3.1f / 17, atomic: true),
        Move("KONOKOss_rt_stop", T.RunStop, S.None, S.Standing, 26, side: -9.4f / 26,
            shortcuts: new[] { Sc(S.SidestepRightLeftDown, 10), Sc(S.SidestepRightRightDown, 10) }),
        Move("KONOKOrun_ss_lt", T.RunSidestepLeft, S.None, S.SidestepLeftLeftDown, 22, 8.1f / 22, side: 9.0f / 22, atomic: true,
            shortcuts: new[] { Sc(S.RunningLeftDown, 8), Sc(S.RunningRightDown, 8) }),
        Move("KONOKOrun_bk_ss_lt", T.RunSidestepLeft, S.None, S.SidestepLeftLeftDown, 22, -6.0f / 22, side: 7.8f / 22, atomic: true,
            shortcuts: new[] { Sc(S.RunningBackLeftDown, 8), Sc(S.RunningBackRightDown, 8) }),
        Move("KONOKOss_lt_run", T.Run, S.None, S.RunningRightDown, 17, 8.7f / 17, side: 3.9f / 17,
            shortcuts: new[] { Sc(S.SidestepLeftLeftDown, 12), Sc(S.SidestepLeftRightDown, 12) }),
        Move("KONOKOjump_bk_start", T.JumpBackward, S.None, S.FlyingBack, 8, -5.5f / 8, atomic: true,
            shortcuts: new[] { Sc(S.RunningBackLeftDown, 6), Sc(S.RunningBackRightDown, 6), Sc(S.RunBackStart, 6, true) }),
        Move("KONOKOjump_bk_idle", T.Fly, S.FlyingBack, S.FallingBack, 101, height: 7.22f),
        Move("KONOKOjump_bk_land", T.Land, S.None, S.Standing, 20, atomic: true, shortcuts: new[] { Sc(S.FallingBack, 6), Sc(S.FlyingBack, 6) }),
        Move("KONCOMcrouch_bk", T.CrouchBack, S.Standing, S.Standing, 49, -33.7f / 49, height: 4f, atomic: true, varient: Combat,
            endInterpolation: 6, shortcuts: new[] { Sc(S.RunBackStart, 6, true) }),
```

Create `tests/OniNextgen.Formats.Tests/Simulation/SoftLockMovementTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The soft lock's movement (milestone 4 spec §1): she faces her target and uses Oni's back runs and sidesteps.</summary>
public class SoftLockMovementTests
{
    private static ControllerDriver Konoko() => new(MoveAnimations.Konoko());

    /// <summary>Move toward <paramref name="direction"/> while facing north (the target is ahead, +Z).</summary>
    private static MovementIntent Locked(Vector2 direction, bool jump = false, bool crouch = false) =>
        new(direction, Jump: jump, Crouch: crouch, Face: North);

    [Fact]
    public void FromHeading_puts_forward_along_the_heading_and_right_clockwise()
    {
        AssertClose(new Vector2(0, 1), MovementIntent.FromHeading(1, 0, new Vector2(0, 5)));
        AssertClose(new Vector2(-1, 0), MovementIntent.FromHeading(0, 1, new Vector2(0, 1)));    // facing +Z, right is −X
        AssertClose(new Vector2(0, -1), MovementIntent.FromHeading(-1, 0, new Vector2(0, 1)));
        Assert.Equal(1, MovementIntent.FromHeading(1, 1, new Vector2(3, 4)).Length(), 4);
        Assert.Equal(Vector2.Zero, MovementIntent.FromHeading(1, 0, Vector2.Zero));
    }

    [Fact]
    public void Directions_relative_to_the_facing_count_diagonals_as_forward_or_back()
    {
        Assert.Equal(MoveDirection.Forward, MoveDirections.Of(North, 0));
        Assert.Equal(MoveDirection.Back, MoveDirections.Of(South, 0));
        Assert.Equal(MoveDirection.Left, MoveDirections.Of(West, 0));        // +X is her left when she faces +Z
        Assert.Equal(MoveDirection.Right, MoveDirections.Of(East, 0));
        Assert.Equal(MoveDirection.Forward, MoveDirections.Of(new Vector2(1, 1), 0));
        Assert.Equal(MoveDirection.Back, MoveDirections.Of(new Vector2(-1, -1), 0));
        Assert.Equal(MoveDirection.Forward, MoveDirections.Of(West, MathF.PI / 2));   // facing +X
        Assert.Equal(MoveDirection.None, MoveDirections.Of(Vector2.Zero, 0));
    }

    [Fact]
    public void Locked_S_backs_away_with_the_back_run_while_she_keeps_facing_the_target()
    {
        var d = Konoko().Idle(2).Run(Locked(South), 80);
        Assert.Equal(new[] { "KONOKOrun_bk_1stepa", "KONOKOrun_bk_start", "KONOKOrun_bk_rt", "KONOKOrun_bk_lt" },
            d.Sequence().SkipWhile(n => n.StartsWith("KONOKOidle")).Take(4));
        Assert.Equal(0f, d.Controller.Facing);
        Assert.True(d.Controller.Position.Z < -40, $"z {d.Controller.Position.Z}");
        Assert.Equal(MovementMode.Moving, d.Controller.Mode);

        d.Run(Locked(Vector2.Zero), 1);
        Assert.Equal("KONOKOrun_bk_stop", d.Controller.Animation.ShortName);   // the back-run stop (it can block, BlockHigh)
    }

    [Fact]
    public void Locked_A_and_D_sidestep_and_a_single_tap_ends_with_the_one_step_stop()
    {
        var left = Konoko().Run(Locked(West), 60);
        Assert.Equal(new[] { "KONOKOss_lt_1stepa", "KONOKOss_lt_start", "KONOKOss_lt_lt", "KONOKOss_lt_rt" },
            left.Sequence().SkipWhile(n => n.StartsWith("KONOKOidle")).Take(4));
        Assert.True(left.Controller.Position.X > 25, $"x {left.Controller.Position.X}");   // +X is her left
        Assert.Equal(0f, left.Controller.Facing);

        var tap = Konoko().Run(Locked(East), 3).Run(Locked(Vector2.Zero), 40);
        Assert.Equal(new[] { "KONOKOss_rt_1stepa", "KONOKOss_rt_1stepb" },
            tap.Sequence().SkipWhile(n => n.StartsWith("KONOKOidle")).Take(2));
        Assert.True(tap.Controller.Position.X < -4, $"x {tap.Controller.Position.X}");
    }

    [Fact]
    public void Locked_forward_runs_as_before_and_turning_to_the_side_while_running_sidesteps()
    {
        var d = Konoko().Run(Locked(North), 60);
        Assert.Equal(new[] { "KONOKOrun1stepa", "KONOKOrunstart", "KONOKOrun_rt" },
            d.Sequence().SkipWhile(n => n.StartsWith("KONOKOidle")).Take(3));
        d.Run(Locked(West), 1);
        Assert.Equal("KONOKOrun_ss_lt", d.Controller.Animation.ShortName);
        Assert.Equal(0f, d.Controller.Facing);
    }

    [Fact]
    public void The_lock_turns_her_toward_the_target_at_the_lock_rate_even_without_moving()
    {
        var d = Konoko();
        d.Run(new MovementIntent(Vector2.Zero, Face: East), 1);
        Assert.Equal(-15f * MathF.PI / 180f, d.Controller.Facing, 4);
        d.Run(new MovementIntent(Vector2.Zero, Face: East), 5);
        Assert.Equal(-MathF.PI / 2, d.Controller.Facing, 4);
        Assert.Contains(d.Controller.Animation.ShortName, new[] { "KONOKOidle1", "KONOKOidle2" });   // no turn shuffle
    }

    [Fact]
    public void Losing_the_lock_in_a_back_run_stops_first_then_runs_toward_the_move()
    {
        var d = Konoko().Run(Locked(South), 40);
        Assert.Equal("KONOKOrun_bk_rt", d.Controller.Animation.ShortName);
        d.Run(Move(South), 1);
        Assert.Equal("KONOKOrun_bk_stop", d.Controller.Animation.ShortName);
        d.Run(Move(South), 120);
        Assert.Contains("KONOKOrun1stepa", d.Sequence());
        Assert.Equal(MathF.PI, MathF.Abs(d.Controller.Facing), 3);   // turned around toward the move (milestone 3)
    }

    [Fact]
    public void Jump_while_backing_away_is_the_backward_jump_and_crouch_is_the_back_cartwheel()
    {
        var jump = Konoko().Run(Locked(South), 30).Run(Locked(South, jump: true), 1);
        Assert.Equal("KONOKOjump_bk_start", jump.Controller.Animation.ShortName);
        jump.RunUntil(Locked(South), c => !c.OnFloor);
        Assert.True(jump.Controller.Momentum.Y < -0.5f, $"momentum {jump.Controller.Momentum}");   // carried backward

        var cartwheel = Konoko().Run(Locked(South), 3).Run(Locked(South, crouch: true), 1);
        Assert.Equal("KONCOMcrouch_bk", cartwheel.Controller.Animation.ShortName);   // replace-atomic out of the first back step
        Assert.Equal(MovementMode.Sliding, cartwheel.Controller.Mode);
    }

    private static void AssertClose(Vector2 expected, Vector2 actual) =>
        Assert.True(Vector2.Distance(expected, actual) < 1e-4f, $"expected {expected}, got {actual}");
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~SoftLockMovementTests"`
Expected: the build FAILS with `error CS0103: The name 'MoveDirections' does not exist in the current context`,
`… 'MoveDirection' …`, `error CS0117: 'MovementIntent' does not contain a definition for 'FromHeading'` and
`error CS1739: The best overload for 'MovementIntent' does not have a parameter named 'Face'`.

- [ ] **Step 3: Change `src/OniNextgen.Simulation/CharacterController.cs`**

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
            if (Animation.Type == T.CrouchForward || State == S.RunSlide || Animation.FromState == S.RunSlide)
```
with:
```csharp
            if (Animation.Type is T.CrouchForward or T.CrouchBack or T.CrouchLeft or T.CrouchRight || State == S.RunSlide
                || Animation.FromState == S.RunSlide)
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
                StateGroup.RunStart or StateGroup.Running or StateGroup.Walking => MovementMode.Moving,
```
with:
```csharp
                StateGroup.RunStart or StateGroup.Running or StateGroup.Walking or StateGroup.BackStart or StateGroup.RunningBack
                    or StateGroup.SideStart or StateGroup.Sidestepping => MovementMode.Moving,
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
                : new Request(T.Fly, Passive: true);
```
with:
```csharp
                : new Request(T.Fly, Passive: true);
        if (intent.Face is not null && LockedType(intent, jump, crouchPressed) is { } locked) return locked;
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
                return move ? T.Run : new Request(T.Stand, Passive: true);
```
with:
```csharp
                return move ? T.Run : new Request(T.Stand, Passive: true);
            case StateGroup.BackStart or StateGroup.SideStart:
                return T.OneStepStop;   // the lock is gone: finish the step, then move as in milestone 3
            case StateGroup.RunningBack or StateGroup.Sidestepping:
                return T.RunStop;
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
        }
    }

    /// <summary>R-Turn: the turn-in-place type while the wanted direction is far off, null once she can set off.</summary>
```
with:
```csharp
        }
    }

    /// <summary>
    /// R-LockMove (soft lock, spec §1): she keeps facing her target, so the move direction relative to her facing picks
    /// Oni's own families: forward runs, backward runs, sidesteps, and their starts and stops. Null: no rule for this
    /// state, use the milestone 3 one. Walking backward or sideways is not offered (the walk modifier only walks forward).
    /// </summary>
    private Request? LockedType(MovementIntent intent, bool jump, bool crouchPressed)
    {
        var dir = MoveDirections.Of(intent.Direction, Facing);
        switch (Group(State))
        {
            case StateGroup.Standing:
                if (jump) return T.Jump;
                if (crouchPressed && dir != MoveDirection.None) return Escape(dir);
                if (intent.Crouch) return T.Crouch;
                return dir switch
                {
                    MoveDirection.Forward => intent.Walk ? T.WalkStart : T.RunStart,
                    MoveDirection.Back => T.RunBackwardsStart,
                    MoveDirection.Left => T.RunSidestepLeftStart,
                    MoveDirection.Right => T.RunSidestepRightStart,
                    _ => new Request(T.Stand, Passive: true),
                };
            case StateGroup.RunStart:
                if (jump) return T.Jump;
                if (crouchPressed) return T.CrouchForward;
                return dir == MoveDirection.Forward ? T.Run : T.OneStepStop;
            case StateGroup.Running:
                if (jump) return T.Jump;
                if (crouchPressed) return T.CrouchForward;
                return dir switch
                {
                    MoveDirection.Forward => intent.Crouch ? T.CrouchRun : intent.Walk ? T.Walk : T.Run,
                    MoveDirection.Back => T.RunBackwardsStart,
                    MoveDirection.Left => T.RunSidestepLeft,
                    MoveDirection.Right => T.RunSidestepRight,
                    _ => T.RunStop,
                };
            case StateGroup.BackStart:
                if (jump) return T.JumpBackward;
                if (crouchPressed) return T.CrouchBack;
                return dir == MoveDirection.Back ? T.RunBackwards : T.OneStepStop;
            case StateGroup.RunningBack:
                if (jump) return T.JumpBackward;
                return dir switch
                {
                    MoveDirection.Back => T.RunBackwards,
                    MoveDirection.Left => T.RunSidestepLeft,
                    MoveDirection.Right => T.RunSidestepRight,
                    MoveDirection.Forward => T.RunStart,
                    _ => T.RunStop,
                };
            case StateGroup.SideStart:
            {
                bool left = State == S.SidestepLeftStart;
                if (jump) return T.Jump;
                var same = left ? MoveDirection.Left : MoveDirection.Right;
                var other = left ? MoveDirection.Right : MoveDirection.Left;
                if (dir == same) return left ? T.RunSidestepLeft : T.RunSidestepRight;
                if (dir == other) return left ? T.RunSidestepRightStart : T.RunSidestepLeftStart;
                return T.OneStepStop;
            }
            case StateGroup.Sidestepping:
            {
                bool left = State is S.SidestepLeftLeftDown or S.SidestepLeftRightDown;
                if (jump) return T.Jump;
                return dir switch
                {
                    MoveDirection.Left => left ? T.RunSidestepLeft : T.RunSidestepLeftStart,
                    MoveDirection.Right => left ? T.RunSidestepRightStart : T.RunSidestepRight,
                    MoveDirection.Forward => T.Run,
                    _ => T.RunStop,   // back, or released: stop first
                };
            }
            case StateGroup.Crouched:
                if (!intent.Crouch) return T.Stand;
                return dir switch
                {
                    MoveDirection.Forward => intent.Walk ? T.CrouchWalk : T.CrouchRun,
                    MoveDirection.Back => T.CrouchRunBackwards,
                    _ => new Request(T.Crouch, Passive: true),
                };
            case StateGroup.CrouchMoving:
                if (!intent.Crouch) return dir == MoveDirection.Forward ? T.Run : T.Crouch;
                return dir switch
                {
                    MoveDirection.Forward => intent.Walk ? T.CrouchWalk : T.CrouchRun,
                    MoveDirection.Back => T.CrouchRunBackwards,
                    _ => T.Crouch,
                };
            default:
                return null;
        }
    }

    /// <summary>Crouch pressed with a direction: the roll, back cartwheel or side escapes (movement.md §6).</summary>
    private static AnimationType Escape(MoveDirection dir) => dir switch
    {
        MoveDirection.Back => T.CrouchBack,
        MoveDirection.Left => T.CrouchLeft,
        MoveDirection.Right => T.CrouchRight,
        _ => T.CrouchForward,
    };

    /// <summary>R-Turn: the turn-in-place type while the wanted direction is far off, null once she can set off.</summary>
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
        if (type == T.Jump)
```
with:
```csharp
        if (type is T.Jump or T.JumpBackward)
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
        if (type is T.CrouchForward or T.Crouch) _crouchBuffer = 0;   // a plain crouch uses up the press (no late roll)
```
with:
```csharp
        if (type is T.CrouchForward or T.CrouchBack or T.CrouchLeft or T.CrouchRight or T.Crouch) _crouchBuffer = 0;   // a plain crouch uses up the press (no late roll)
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
    {
        if (!OnFloor || !intent.Moving || !Steers(Animation)) return;
```
with:
```csharp
    {
        if (intent.Face is { } face)
        {
            // R-LockTurn: with a target she turns toward it in every idle, locomotion or block animation, moving or not.
            if (!OnFloor || !LockSteers(Animation)) return;
            float lockRate = Radians(Settings.LockTurnRate);
            Facing = Wrap(Facing + Math.Clamp(AngleTo(face), -lockRate, lockRate));
            return;
        }
        if (!OnFloor || !intent.Moving || !Steers(Animation)) return;
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
    private static bool Steers(MoveAnimation a) => SteeringTypes.Contains(a.Type) && a.FromState != S.RunSlide;

    private void MoveOnGround(ICollisionWorld world)
```
with:
```csharp
    private static bool Steers(MoveAnimation a) => SteeringTypes.Contains(a.Type) && a.FromState != S.RunSlide;

    private static readonly HashSet<AnimationType> LockSteeringTypes = new(SteeringTypes)
    {
        T.RunBackwardsStart, T.RunBackwards, T.RunSidestepLeftStart, T.RunSidestepRightStart, T.RunSidestepLeft,
        T.RunSidestepRight, T.CrouchRunBackwards, T.Block, T.Taunt,
    };

    private static bool LockSteers(MoveAnimation a) =>
        LockSteeringTypes.Contains(a.Type) && a.FromState != S.RunSlide && !a.Has(AnimationFlags.NoTurn);

    private void MoveOnGround(ICollisionWorld world)
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
        var step = _carryMomentum && Animation.Type == T.Jump ? Momentum : Rotate(v * Settings.BodyScale);
```
with:
```csharp
        var step = _carryMomentum && Animation.Type is T.Jump or T.JumpBackward ? Momentum : Rotate(v * Settings.BodyScale);
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
    private enum StateGroup { Other, Standing, RunStart, Running, Walking, Crouched, CrouchMoving, RunSlide, Air }
```
with:
```csharp
    private enum StateGroup
    {
        Other, Standing, RunStart, Running, Walking, Crouched, CrouchMoving, RunSlide, Air, BackStart, RunningBack,
        SideStart, Sidestepping,
    }
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
        S.CrouchWalk or S.CrouchRunLeft or S.CrouchRunRight => StateGroup.CrouchMoving,
```
with:
```csharp
        S.CrouchWalk or S.CrouchRunLeft or S.CrouchRunRight or S.CrouchRunBackLeft or S.CrouchRunBackRight => StateGroup.CrouchMoving,
        S.RunBackStart => StateGroup.BackStart,
        S.RunningBackLeftDown or S.RunningBackRightDown => StateGroup.RunningBack,
        S.SidestepLeftStart or S.SidestepRightStart => StateGroup.SideStart,
        S.SidestepLeftLeftDown or S.SidestepLeftRightDown or S.SidestepRightLeftDown or S.SidestepRightRightDown => StateGroup.Sidestepping,
```

- [ ] **Step 4: Change `src/OniNextgen.Simulation/ControllerSettings.cs`**

In `src/OniNextgen.Simulation/ControllerSettings.cs`, replace:
```csharp
    public float TurnRateStanding { get; init; } = 9f;
```
with:
```csharp
    public float TurnRateStanding { get; init; } = 9f;

    /// <summary>R-LockTurn: degrees per tick she turns toward her soft-lock target (900°/s; Oni turns with the mouse).</summary>
    public float LockTurnRate { get; init; } = 15f;
```

- [ ] **Step 5: Change `src/OniNextgen.Simulation/MovementIntent.cs`**

In `src/OniNextgen.Simulation/MovementIntent.cs`, replace:
```csharp
/// </summary>
public readonly record struct MovementIntent(Vector2 Direction, bool Walk = false, bool Sprint = false, bool Jump = false,
    bool Crouch = false)
```
with:
```csharp
/// <see cref="Face"/> is the soft lock (milestone 4 spec §1): a world direction she keeps facing (toward her target);
/// she then backs away and sidesteps with Oni's own back-run and sidestep animations instead of turning toward the
/// move. Null: she turns toward where she moves (milestone 3).
/// </summary>
public readonly record struct MovementIntent(Vector2 Direction, bool Walk = false, bool Sprint = false, bool Jump = false,
    bool Crouch = false, Vector2? Face = null)
```

In `src/OniNextgen.Simulation/MovementIntent.cs`, replace:
```csharp
        return length > 1 ? direction / length : direction;
    }
}
```
with:
```csharp
        return length > 1 ? direction / length : direction;
    }

    /// <summary>
    /// Forward/right input relative to a world heading (x, z) instead of the camera: with the soft lock W goes toward the
    /// target, S away from it, and A/D circle it (spec §1). Right is the heading turned clockwise seen from above.
    /// </summary>
    public static Vector2 FromHeading(float forward, float right, Vector2 heading)
    {
        if (heading.LengthSquared() < 1e-8f) return Vector2.Zero;
        var ahead = Vector2.Normalize(heading);
        var direction = ahead * forward + new Vector2(-ahead.Y, ahead.X) * right;
        float length = direction.Length();
        return length > 1 ? direction / length : direction;
    }
}

/// <summary>A move or attack direction relative to the character's facing (throws-and-inputs.md §3).</summary>
public enum MoveDirection { None, Forward, Back, Left, Right }

public static class MoveDirections
{
    /// <summary>
    /// The facing-relative direction of a world direction (x, z): within 67.5° of the facing is Forward, within 67.5° of
    /// behind is Back, otherwise Left (positive angle, +X when facing +Z) or Right. Diagonals therefore count as their
    /// forward/back component (R-AttackInput); a zero vector is None.
    /// </summary>
    public static MoveDirection Of(Vector2 direction, float facing)
    {
        if (direction.LengthSquared() <= 1e-4f) return MoveDirection.None;
        float angle = MathF.Atan2(direction.X, direction.Y) - facing;
        while (angle > MathF.PI) angle -= 2 * MathF.PI;
        while (angle <= -MathF.PI) angle += 2 * MathF.PI;
        float a = MathF.Abs(angle);
        const float side = 67.5f * MathF.PI / 180f;
        if (a <= side) return MoveDirection.Forward;
        if (a >= MathF.PI - side) return MoveDirection.Back;
        return angle > 0 ? MoveDirection.Left : MoveDirection.Right;
    }
}
```

- [ ] **Step 6: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~SoftLockMovementTests"`
Expected: PASS: 8 passed.

- [ ] **Step 7: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 331 passed and 23 skipped without the data; 354 passed and none skipped with it; the game builds with 0 errors.

- [ ] **Step 8: Check that movement has not regressed**

Run: `WALK_HEADLESS=1 bash scripts/walk-check.sh`
Expected: 30 lines (28 walks and 2 stair climbs), each `… ok · …` with `0 inside · 0 unsupported`, exit code 0: movement has
not regressed (the numbers equal milestone 3's, e.g. AE level 1 `travelled 175.6 units`, level 11 `longest fall 28.6`).

- [ ] **Step 9: Commit**

```bash
git add src/OniNextgen.Simulation/CharacterController.cs \
  src/OniNextgen.Simulation/ControllerSettings.cs \
  src/OniNextgen.Simulation/MovementIntent.cs \
  tests/OniNextgen.Formats.Tests/Simulation/SoftLockMovementTests.cs \
  tests/OniNextgen.Formats.Tests/Support/MoveAnimations.cs
git commit -m "Add the soft lock's locomotion: face a target, back runs and sidesteps" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```


### Task 3: Controller combat hooks

What the combat rules ask of a controller, with no combat logic inside it: `TryStart` (R-Interrupt for a requested
type, optionally from another lookup state, forced through atomic ranges, with a blend override), `Play` (an animation
from any collection: a throw victim plays the thrower's), `Hold` (R-Hold: only a passive loop type plays, no movement
and no steering, for pauses, blocks, staggers, lying and death), `ReleaseAtomicAt` (R-HitStun), `Push` (knockback,
character separation, throw slides, through the level), `LandAs` (the next landing becomes a knockdown or the dead
landing), `InCombat` (the Combat varient), `Invulnerable`, `CanInterrupt`, and the final rotation an animation applies
when it ends, with `CharacterPoser` turning the captured pose so the body does not spin. `CombatAnimations` is Konoko's
combat set, handmade from the survey tables (combat.md §1–5, throws-and-inputs.md §2 and §5.4); later tasks use it.

**Files:**
- Modify: `src/OniNextgen.Simulation/CharacterController.cs`, `src/OniNextgen.Simulation/CharacterPoser.cs`
- Test (create): `tests/OniNextgen.Formats.Tests/Support/CombatAnimations.cs`, `tests/OniNextgen.Formats.Tests/Simulation/ControllerCombatHooksTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Support/MoveAnimations.cs`

**Interfaces:**
- Consumes: Task 2 (`MovementIntent.Face`); milestone 3 `CharacterController` (`ChooseAnimation`, `_forced`, `Land`, `ReadInput`),
  `CharacterPoser.Update`, `MovementSet.Choose/BlendLength`, `MoveChoice`.
- Produces:
  - `CharacterController`: `bool InCombat { get; set; }`, `int HoldTicks`, `AnimationType HoldType`,
    `(AnimationType Type, AnimationState? From)? LandAs { get; set; }`, `float TransitionTurn`, `bool Invulnerable`, `bool CanInterrupt`,
    `MoveChoice? TryStart(AnimationType type, AnimationState? from = null, bool force = false, int? blend = null)`,
    `void Play(MoveAnimation animation, int blend)`, `void Hold(int ticks, AnimationType loop = AnimationType.Stand)`,
    `void ReleaseAtomicAt(int frame)`, `void SetFacing(float radians)`, `void Push(Vector2 delta, ICollisionWorld world)`.
  - `static Pose CharacterPoser.Turned(Pose pose, float radians)`.
  - Test support: `CombatAnimations.Part(int start, int end, int damage, AnimationType hitType, int hitLength = 5, int stun = 8,
    int stagger = 0, AttackFlags flags = None, BoneMask bones = Fists)`, `CombatAnimations.Anim(…)`, `KonokoCombat()`,
    `CombatAnimations.Konoko()` (movement + combat set), masks `Fists`, `Legs`, `Body`; `KONCOMidle1` gets BlockHigh.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Support/CombatAnimations.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using F = OniNextgen.Formats.Templates.AnimationFlags;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// Handmade combat animations for the combat tests: Konoko's attacks, combos, reactions, get-ups, blocks and throws with
/// their real types, states, frame counts, atomic ranges, shortcuts, flags, pauses, attack parts, throw data and
/// self-damage (docs/formats/combat.md, throws-and-inputs.md §2 and §5.4), constant root motion (total travel / frames)
/// and constant heights. <see cref="Konoko"/> adds them to <see cref="MoveAnimations.KonokoAnimations"/>.
/// </summary>
public static class CombatAnimations
{
    public const BoneMask Fists = BoneMask.LeftWrist | BoneMask.LeftFist | BoneMask.RightWrist | BoneMask.RightFist;
    public const BoneMask Legs = BoneMask.LeftThigh | BoneMask.LeftCalf | BoneMask.LeftFoot | BoneMask.RightThigh
                                 | BoneMask.RightCalf | BoneMask.RightFoot;
    public const BoneMask Body = BoneMask.Pelvis | BoneMask.LeftThigh | BoneMask.RightThigh | BoneMask.Mid | BoneMask.Chest
                                 | BoneMask.LeftArm | BoneMask.RightArm;

    /// <summary>One attack part (knockback is always 0.4 × damage, R-Knockback).</summary>
    public static TramAttack Part(int start, int end, int damage, T hitType, int hitLength = 5, int stun = 8, int stagger = 0,
        AttackFlags flags = AttackFlags.None, BoneMask bones = Fists) =>
        new(bones, 0.4f * damage, flags, (ushort)damage, (ushort)start, (ushort)end, hitType, (ushort)hitLength, (ushort)stun,
            (ushort)stagger, 0, 0);

    /// <summary>A combat animation; <paramref name="travel"/> is the total root motion (x left, z forward) spread evenly.</summary>
    public static MoveAnimation Anim(string name, T type, S from, S to, int frames, Vector2 travel = default, float height = 8f,
        bool atomic = true, AnimationVarient varient = AnimationVarient.Combat, F flags = F.None, int endInterpolation = 0,
        TramAttack[]? attacks = null, int softPause = 0, string[]? links = null, int invulnerableStart = 0,
        int invulnerableEnd = 0, TramThrow? throwInfo = null, TramSelfDamage[]? selfDamage = null, float finalRotation = 0,
        float reach = 0, float[]? toeHeights = null, params TramShortcut[] shortcuts) => new()
    {
        Name = "TRAM" + name,
        Type = type,
        FromState = from,
        ToState = to,
        Varient = varient,
        FrameCount = frames,
        AtomicStart = atomic ? 0 : 1,
        AtomicEnd = atomic ? 0xFFFF : 0,
        EndInterpolation = endInterpolation,
        Shortcuts = shortcuts,
        Velocities = Enumerable.Repeat(travel / frames, frames).ToArray(),
        Heights = Enumerable.Repeat(height, frames).ToArray(),
        Flags = flags,
        Attacks = attacks ?? Array.Empty<TramAttack>(),
        SoftPause = softPause,
        DirectLinks = links ?? Array.Empty<string>(),
        InvulnerableStart = invulnerableStart,
        InvulnerableEnd = invulnerableEnd,
        Throw = throwInfo,
        SelfDamage = selfDamage ?? Array.Empty<TramSelfDamage>(),
        FinalRotation = finalRotation,
        MaxReach = reach,
        AttackRing = Enumerable.Repeat(reach, 36).ToArray(),
        ToeHeights = toeHeights ?? Array.Empty<float>(),
    };

    private static TramShortcut Sc(S from, int length, bool replaceAtomic = false) => new(from, (ushort)length, replaceAtomic);
    private static Vector2 Fw(float z) => new(0, z);
    private const AnimationVarient Plain = AnimationVarient.None;

    public static List<MoveAnimation> KonokoCombat() => new()
    {
        // Combos and direction attacks (throws-and-inputs.md §2.1).
        Anim("KONCOMcomb_p", T.Punch, S.Standing, S.Standing, 16, Fw(3.5f), endInterpolation: 8, reach: 13.8f,
            attacks: new[] { Part(8, 11, 4, T.HitHead, hitLength: 2) }, links: new[] { "KONCOMcomb_p_p" }),
        Anim("KONCOMcomb_p_p", T.Punch2, S.Standing, S.Standing, 21, endInterpolation: 14, softPause: 12, reach: 12.9f,
            attacks: new[] { Part(7, 10, 6, T.HitHead, hitLength: 3) }, links: new[] { "KONCOMcomb_p_p_p", "KONCOMcomb_p_p_k" }),
        Anim("KONCOMcomb_p_p_p", T.Punch3, S.Standing, S.Standing, 42, softPause: 3, reach: 13.5f,
            attacks: new[] { Part(8, 13, 10, T.KnockdownHead, hitLength: 20, stun: 35) }),
        Anim("KONCOMcomb_p_p_k", T.PPK, S.Standing, S.Standing, 57, softPause: 4, reach: 22.2f,
            attacks: new[] { Part(20, 28, 20, T.KnockdownHead, hitLength: 10, stun: 10, bones: Legs) }),
        Anim("KONCOMcomb_k", T.Kick, S.Standing, S.Standing, 30, endInterpolation: 10, reach: 15.5f,
            attacks: new[] { Part(11, 13, 5, T.HitHead, hitLength: 2, bones: Legs) }, links: new[] { "KONCOMcomb_k_k" }),
        Anim("KONCOMcomb_k_k", T.Kick2, S.Standing, S.Standing, 33, endInterpolation: 10, softPause: 1, reach: 17.2f,
            attacks: new[] { Part(14, 16, 7, T.HitHead, hitLength: 3, bones: Legs) }, links: new[] { "KONCOMcomb_k_k_k" }),
        Anim("KONCOMcomb_k_k_k", T.Kick3, S.Standing, S.Standing, 48, softPause: 1, reach: 18f,
            attacks: new[] { Part(15, 20, 15, T.KnockdownHead, hitLength: 45, stun: 25, bones: Legs) }),
        Anim("KONCOMcomb_k_k_kfw", T.Kick3Fw, S.Standing, S.Standing, 52, invulnerableStart: 1, invulnerableEnd: 16, reach: 25.4f,
            attacks: new[] { Part(11, 16, 10, T.KnockdownHead, flags: AttackFlags.Unblockable, bones: Legs) }),
        Anim("KONCOMpunch_fw", T.PunchForward, S.Standing, S.Standing, 37, endInterpolation: 8, reach: 17.5f,
            attacks: new[] { Part(15, 20, 10, T.KnockdownHead, hitLength: 15, stun: 15) }, shortcuts: Sc(S.RunStart, 6, true)),
        Anim("KONCOMkick_fw", T.KickForward, S.Standing, S.Standing, 38, endInterpolation: 8, reach: 18.6f,
            attacks: new[] { Part(13, 20, 8, T.HitHead, hitLength: 61, stun: 4, bones: Legs) }, shortcuts: Sc(S.RunStart, 6, true)),
        Anim("KONCOMpunch_bk", T.PunchBack, S.Standing, S.Standing, 35, endInterpolation: 6, reach: 10.6f,
            attacks: new[] { Part(9, 15, 10, T.KnockdownHead) }, shortcuts: Sc(S.RunBackStart, 6, true)),
        Anim("KONCOMkick_bk", T.KickBack, S.Standing, S.Standing, 36, endInterpolation: 8, reach: 14f,
            attacks: new[] { Part(10, 16, 10, T.KnockdownHead, bones: Legs) }, shortcuts: Sc(S.RunBackStart, 6, true)),
        Anim("KONCOMpunch_lt", T.PunchLeft, S.Standing, S.Standing, 27, flags: F.NoTurn, endInterpolation: 8, reach: 11f,
            attacks: new[] { Part(11, 15, 10, T.KnockdownHead) }),
        Anim("KONCOMpunch_rt", T.PunchRight, S.Standing, S.Standing, 29, flags: F.NoTurn, endInterpolation: 6, reach: 11.8f,
            attacks: new[] { Part(11, 15, 10, T.KnockdownHead) }),
        Anim("KONCOMkick_lt", T.KickLeft, S.Standing, S.Standing, 38, flags: F.NoTurn, endInterpolation: 8, reach: 10.9f,
            attacks: new[] { Part(13, 15, 10, T.KnockdownHead, bones: Legs) }),
        Anim("KONCOMkick_rt", T.KickRight, S.Standing, S.Standing, 38, flags: F.NoTurn, endInterpolation: 12, reach: 11.4f,
            attacks: new[] { Part(13, 15, 10, T.KnockdownHead, bones: Legs) }),
        Anim("KONCOMkick_low1", T.KickLow, S.Standing, S.Standing, 47, reach: 13.7f,
            attacks: new[] { Part(22, 30, 5, T.HitFoot, hitLength: 21, flags: AttackFlags.Low, bones: Legs) }),
        Anim("KONCOMpunch_lowa", T.PunchLow, S.Standing, S.PunchLow, 30, softPause: 13, reach: 22.6f,
            attacks: new[] { Part(21, 25, 11, T.KnockdownFoot, flags: AttackFlags.Low) }, shortcuts: Sc(S.CrouchStart, 6, true)),
        Anim("KONCOMpunch_lowb", T.Stand, S.PunchLow, S.Standing, 20),
        Anim("KONCOMpunch_heavy", T.Punch, S.None, S.Standing, 80, softPause: 18, invulnerableStart: 1, invulnerableEnd: 28, reach: 25.9f,
            attacks: new[]
            {
                Part(5, 15, 20, T.KnockdownBody, hitLength: 10, stun: 10, flags: AttackFlags.HalfDamage),
                Part(36, 48, 20, T.KnockdownBody, hitLength: 10, stun: 10, flags: AttackFlags.HalfDamage),
            }, shortcuts: Sc(S.CrouchStart, 6)),
        Anim("KONCOMkick_heavy", T.Kick, S.None, S.Standing, 80, flags: F.Invulnerable, softPause: 3, reach: 16.3f,
            attacks: new[]
            {
                Part(13, 27, 10, T.KnockdownHead, flags: AttackFlags.Unblockable, bones: Legs),
                Part(28, 40, 10, T.KnockdownBody, bones: Legs),
            }, shortcuts: Sc(S.CrouchStart, 6)),
        Anim("KONCOMbk_fw_kick", T.KickForward, S.RunBackStart, S.Standing, 62, reach: 18.8f,
            attacks: new[] { Part(30, 36, 10, T.HitJewels, bones: Legs) }),
        Anim("KONCOMlt_fw_kick", T.KickForward, S.SidestepLeftStart, S.Standing, 83, invulnerableStart: 0, invulnerableEnd: 19, reach: 21.1f,
            attacks: new[] { Part(27, 37, 20, T.KnockdownHead, hitLength: 10, stun: 10, bones: Legs) }),

        // Crouched, moving and air attacks (§2.2–2.4).
        Anim("KONCOMcrouch_punch1", T.PunchLow, S.Crouch, S.Crouch, 25, height: 5f, softPause: 3, reach: 13f,
            attacks: new[] { Part(5, 7, 6, T.HitBody, hitLength: 3, flags: AttackFlags.Low) }),
        Anim("KONCOMcrouch_kick1", T.KickLow, S.Crouch, S.Crouch, 46, height: 5f, softPause: 1, reach: 18.7f,
            attacks: new[] { Part(14, 20, 8, T.KnockdownFoot, hitLength: 4, flags: AttackFlags.Low, bones: Legs) }),
        Anim("KONCOMcrouch_punch_fw", T.PunchForward, S.Crouch, S.Crouch, 39, height: 5f, reach: 22.2f,
            attacks: new[] { Part(10, 16, 10, T.KnockdownFoot, flags: AttackFlags.Low) },
            shortcuts: new[] { Sc(S.CrouchWalk, 6), Sc(S.CrouchRunLeft, 6), Sc(S.CrouchRunRight, 6) }),
        Anim("KONOKOrun_punch", T.RunPunch, S.None, S.RunningLeftDown, 48, Fw(30f), reach: 30f,
            attacks: new[] { Part(19, 26, 10, T.KnockdownBody) },
            shortcuts: new[] { Sc(S.RunningLeftDown, 6), Sc(S.RunningRightDown, 6), Sc(S.RunStart, 6) }),
        Anim("KONOKOrun_kick", T.RunKick, S.None, S.RunningLeftDown, 56, Fw(30f), varient: Plain, reach: 32.5f,
            attacks: new[] { Part(20, 28, 10, T.KnockdownHead, stagger: 21, bones: Legs) },
            shortcuts: new[] { Sc(S.RunningLeftDown, 5), Sc(S.RunningRightDown, 5) }),
        Anim("KONOKOrun_bk_punch", T.RunBackPunch, S.None, S.RunningBackRightDown, 48, Fw(-26.2f), reach: 21.3f,
            attacks: new[] { Part(9, 25, 10, T.HitBody) },
            shortcuts: new[] { Sc(S.RunningBackLeftDown, 5), Sc(S.RunningBackRightDown, 5) }),
        Anim("KONOKOss_lt_punch", T.SidestepLeftPunch, S.None, S.SidestepLeftLeftDown, 46, new Vector2(38.1f, 0), varient: Plain, reach: 30.5f,
            attacks: new[] { Part(9, 25, 10, T.HitBody) },
            shortcuts: new[] { Sc(S.SidestepLeftLeftDown, 6), Sc(S.SidestepLeftRightDown, 6) }),
        Anim("KONOKOjump_fw_punch", T.Punch, S.None, S.FlyingForward, 55, varient: Plain, endInterpolation: 6, reach: 10.7f,
            attacks: new[] { Part(14, 24, 10, T.KnockdownHead, flags: AttackFlags.High) },
            shortcuts: new[] { Sc(S.FallingForward, 6), Sc(S.FallingBack, 6) }),
        Anim("KONOKOjump_fw_kick", T.Kick, S.None, S.FlyingForward, 100, varient: Plain, endInterpolation: 6, reach: 10.4f,
            attacks: new[] { Part(15, 40, 10, T.KnockdownHead, flags: AttackFlags.High, bones: Legs) },
            shortcuts: new[] { Sc(S.FallingForward, 6), Sc(S.FallingBack, 6) }),
        Anim("KONOKOjump_bk_punch", T.PunchBack, S.None, S.FlyingForward, 55, varient: Plain, endInterpolation: 6, reach: 8.6f,
            finalRotation: MathF.PI, attacks: new[] { Part(14, 24, 10, T.KnockdownHead, flags: AttackFlags.High) },
            shortcuts: new[] { Sc(S.FallingBack, 6), Sc(S.FallingForward, 6) }),
        Anim("KONOKOjump_fw_crouch", T.Flip, S.None, S.FlyingForward, 112, height: 9.62f, varient: Plain, endInterpolation: 6, reach: 9f,
            toeHeights: Enumerable.Range(0, 112).Select(f => f is >= 8 and <= 30 ? 8.7f : 0.5f).ToArray(),
            attacks: new[] { Part(27, 112, 10, T.KnockdownHead, flags: AttackFlags.High, bones: Legs) },
            shortcuts: Sc(S.FallingForward, 6)),

        // Reactions (combat.md §4.1): hits are atomic for their whole length, Konoko's knockdowns are invulnerable.
        Anim("KONCOMhit_head1", T.HitHead, S.Standing, S.Standing, 20, Fw(-3.4f), varient: Plain),
        Anim("KONCOMhit_body1", T.HitBody, S.Standing, S.Standing, 25, Fw(-3.4f)),
        Anim("KONCOMhit_foot1", T.HitFoot, S.Standing, S.Standing, 30, Fw(-3.4f), varient: Plain),
        Anim("KONCOMhit_head_bk1", T.HitHeadBehind, S.Standing, S.Standing, 20, Fw(2.6f), varient: Plain),
        Anim("KONCOMhit_body_bk1", T.HitBodyBehind, S.Standing, S.Standing, 20, Fw(2.6f), varient: Plain),
        Anim("KONCOMhit_foot_bk1", T.HitFootBehind, S.Standing, S.Standing, 30, Fw(4.3f), varient: Plain),
        Anim("KONCOMhit_jewels", T.HitJewels, S.Standing, S.Standing, 71, varient: Plain, endInterpolation: 9),
        Anim("KONCOMhit_crouch1", T.HitCrouch, S.Crouch, S.Crouch, 30, Fw(-3f), height: 4.86f, varient: Plain),
        Anim("KONCOMhit_fallen1", T.HitFallen, S.FallenBack, S.FallenBack, 40, Fw(-5.1f), height: 1.16f),
        Anim("KONCOMhit_fallenfront1", T.HitFallen, S.FallenFront, S.FallenFront, 40, Fw(6.6f), height: 1.22f),
        Anim("KONCOMstagger1", T.Stagger, S.Standing, S.Standing, 60, Fw(-7.8f), atomic: false, flags: F.NoTurn, endInterpolation: 8),
        Anim("KONCOMstagger_bk1", T.StaggerBehind, S.Standing, S.Standing, 55, Fw(17.8f), atomic: false, flags: F.NoTurn, endInterpolation: 8),
        Anim("KONOKOknockdown1", T.KnockdownHead, S.Standing, S.FallenBack, 43, Fw(-13.5f), varient: Plain, flags: F.Invulnerable),
        Anim("KONOKOknockdown2", T.KnockdownBody, S.Standing, S.FallenBack, 43, Fw(-19.4f), varient: Plain, flags: F.Invulnerable),
        Anim("KONOKOknockdown_foot1", T.KnockdownFoot, S.Standing, S.FallenBack, 50, Fw(-3.6f), varient: Plain, flags: F.Invulnerable),
        Anim("KONOKOknockdown_bk1", T.KnockdownHeadBehind, S.Standing, S.FallenFront, 65, Fw(26.6f), flags: F.Invulnerable),
        Anim("KONOKOknockdown_bk2", T.KnockdownBodyBehind, S.Standing, S.FallenFront, 65, Fw(26.6f), flags: F.Invulnerable),
        Anim("KONOKOknockdown_foot_bk", T.KnockdownFootBehind, S.Standing, S.FallenBack, 50, Fw(-3.6f), varient: Plain, flags: F.Invulnerable),
        Anim("KONCOMfallen_back", T.Stand, S.FallenBack, S.FallenBack, 6, height: 1.16f, atomic: false),
        Anim("KONCOMfallen_front", T.Stand, S.FallenFront, S.FallenFront, 10, height: 1.22f, atomic: false),
        Anim("KONCOMland_dead", T.LandDead, S.None, S.FallenFront, 49, Fw(8.7f), endInterpolation: 6,
            shortcuts: new[] { Sc(S.Falling, 4), Sc(S.Flying, 4), Sc(S.FallingForward, 4), Sc(S.FlyingForward, 4) }),

        // Get-ups (§2.5): plain ones reuse movement types; all are invulnerable.
        Anim("KONCOMgetup_fw", T.Run, S.FallenBack, S.Standing, 42, Fw(5.8f), height: 1.11f, flags: F.Invulnerable),
        Anim("KONCOMgetup_bk", T.RunBackwards, S.FallenBack, S.Standing, 42, Fw(-16.1f), height: 1.11f, flags: F.Invulnerable),
        Anim("KONCOMgetup_lt", T.StandingTurnLeft, S.FallenBack, S.Standing, 34, new Vector2(10.7f, 2.9f), height: 1.11f, flags: F.Invulnerable),
        Anim("KONCOMgetup_rt", T.StandingTurnRight, S.FallenBack, S.Standing, 34, new Vector2(-9.3f, 2.9f), height: 1.11f, flags: F.Invulnerable),
        Anim("KONCOMgetup_kick_fw", T.Kick, S.FallenBack, S.Standing, 50, Fw(9.8f), height: 1.16f, flags: F.Invulnerable,
            endInterpolation: 6, reach: 16.7f, attacks: new[] { Part(23, 25, 10, T.KnockdownHead, bones: Legs) }),
        Anim("KONCOMgetup_kick_fw2", T.Punch, S.FallenBack, S.Standing, 50, Fw(10.4f), height: 1.11f, flags: F.Invulnerable,
            endInterpolation: 6, reach: 15.8f, attacks: new[] { Part(24, 26, 10, T.KnockdownHead, bones: Legs) }),
        Anim("KONCOMgetup_kick_bk", T.GetupKickBack, S.FallenBack, S.Standing, 47, Fw(-6.2f), height: 1.16f, flags: F.Invulnerable,
            endInterpolation: 6, finalRotation: MathF.PI, reach: 13.5f, attacks: new[] { Part(24, 30, 10, T.KnockdownHead, bones: Legs) }),
        Anim("KONCOMgetupfront_fw", T.Run, S.FallenFront, S.Standing, 40, Fw(13.8f), height: 1.22f, flags: F.Invulnerable),
        Anim("KONCOMgetupfront_k_fw", T.Kick, S.FallenFront, S.Standing, 54, Fw(19.4f), height: 1.22f, flags: F.Invulnerable,
            reach: 27.5f, attacks: new[] { Part(41, 45, 10, T.KnockdownHead, bones: Legs) }),

        // Blocks and block-stance animations (§5): the plain idles have no block flag, the combat idles do.
        Anim("KONCOMblock1", T.Block, S.Standing, S.Blocking1, 6, varient: Plain, flags: F.BlockHigh,
            shortcuts: new[] { Sc(S.RunBackStart, 4, true), Sc(S.RunningBackLeftDown, 4), Sc(S.RunningBackRightDown, 4), Sc(S.CrouchStart, 6) }),
        Anim("KONCOMblock1_id", T.Block, S.Blocking1, S.Blocking1, 6, atomic: false, varient: Plain, flags: F.BlockHigh),
        Anim("KONCOMblock1_end", T.Stand, S.Blocking1, S.Standing, 2, atomic: false, varient: Plain, flags: F.BlockHigh, endInterpolation: 8),
        Anim("KONCOMcr_block1", T.Block, S.Crouch, S.CrouchBlocking1, 6, height: 4.86f, atomic: false, flags: F.BlockLow,
            shortcuts: Sc(S.CrouchStart, 6)),
        Anim("KONCOMcr_block1_id", T.Block, S.CrouchBlocking1, S.CrouchBlocking1, 6, height: 5.35f, atomic: false, flags: F.BlockLow),
        Anim("KONCOMcr_block1_end", T.Crouch, S.CrouchBlocking1, S.Crouch, 2, height: 5.35f, atomic: false, flags: F.BlockLow, endInterpolation: 8),
        Anim("KONCOMtaunt1", T.Taunt, S.Standing, S.Standing, 80, atomic: false, flags: F.BlockHigh),

        // Throws and their targets (§5.4).
        Anim("KONCOMthrow_fw_p", T.ThrowForwardPunch, S.Standing, S.Standing, 98, Fw(13f), flags: F.Invulnerable | F.ThrowSource,
            endInterpolation: 6, throwInfo: new TramThrow(new Vector3(-0.67f, 1.41f, 9.76f), MathF.PI, 12, T.Thrown1),
            shortcuts: Sc(S.RunStart, 6, true)),
        Anim("KONCOMthrow_fw_p_tgt", T.Thrown1, S.Standing, S.FallenFront, 140, Fw(-41.5f), flags: F.ThrowTarget,
            invulnerableStart: 0, invulnerableEnd: 103, selfDamage: new[] { new TramSelfDamage(20, 42) },
            attacks: new[] { Part(60, 96, 10, T.KnockdownHead, flags: AttackFlags.Unblockable, bones: Body) },
            shortcuts: new[] { Sc(S.Crouch, 10, true), Sc(S.Stunned, 6, true) }),
        Anim("KONCOMthrow_fw_k", T.ThrowForwardKick, S.Standing, S.Standing, 87, Fw(-15f), flags: F.Invulnerable | F.ThrowSource,
            endInterpolation: 6, throwInfo: new TramThrow(new Vector3(-1.01f, 1.45f, 9.68f), MathF.PI, 15, T.Thrown2),
            shortcuts: Sc(S.RunStart, 6, true)),
        Anim("KONCOMthrow_fw_k_tgt", T.Thrown2, S.Standing, S.FallenBack, 115, Fw(52.4f), flags: F.Invulnerable | F.ThrowTarget,
            selfDamage: new[] { new TramSelfDamage(20, 41) }, shortcuts: new[] { Sc(S.Crouch, 10, true), Sc(S.Stunned, 6, true) }),
        Anim("KONCOMthrow_bk", T.ThrowBackwardPunch, S.Standing, S.Standing, 160, Fw(5f), flags: F.Invulnerable | F.ThrowSource,
            endInterpolation: 6, throwInfo: new TramThrow(new Vector3(-0.12f, 1.41f, 8.98f), 0, 10, T.Thrown3),
            shortcuts: Sc(S.RunStart, 6, true)),
        Anim("KONCOMthrow_bk_tgt", T.Thrown3, S.Standing, S.FallenFront, 160, Fw(-23.6f), flags: F.Invulnerable | F.ThrowTarget,
            selfDamage: new[] { new TramSelfDamage(30, 70) },
            shortcuts: new[] { Sc(S.Crouch, 10, true), Sc(S.WalkingLeftDown, 6, true), Sc(S.WalkingRightDown, 6, true), Sc(S.Stunned, 6, true) }),
        Anim("KONCOMrun_thw_fw_k", T.RunThrowForwardKick, S.None, S.RunningLeftDown, 104, Fw(47.6f), flags: F.Invulnerable | F.ThrowSource,
            throwInfo: new TramThrow(new Vector3(-0.67f, 1.45f, 15.9f), MathF.PI, 15, T.Thrown6),
            shortcuts: new[] { Sc(S.RunningLeftDown, 6), Sc(S.RunningRightDown, 6) }),
        Anim("KONCOMrun_thw_fw_k_tgt", T.Thrown6, S.Standing, S.FallenFront, 150, Fw(-59.5f), flags: F.ThrowTarget, endInterpolation: 5,
            selfDamage: new[] { new TramSelfDamage(10, 27) },
            shortcuts: new[] { Sc(S.RunningLeftDown, 6), Sc(S.RunningRightDown, 6), Sc(S.WalkingLeftDown, 6, true), Sc(S.WalkingRightDown, 6, true) }),
        Anim("KONCOMrun_tkl_bk_p", T.RunThrowBackwardPunch, S.None, S.Standing, 80, Fw(20.5f), flags: F.Invulnerable | F.ThrowSource,
            endInterpolation: 6, throwInfo: new TramThrow(new Vector3(-0.13f, 1.01f, 11.86f), 0, 20, T.Thrown10),
            shortcuts: new[] { Sc(S.RunningLeftDown, 6), Sc(S.RunningRightDown, 6) }),
        Anim("KONCOMrun_tkl_bk_p_tgt", T.Thrown10, S.None, S.FallenFront, 80, Fw(29.3f), flags: F.Invulnerable | F.ThrowTarget,
            selfDamage: new[] { new TramSelfDamage(10, 34) }, shortcuts: new[] { Sc(S.RunningLeftDown, 9), Sc(S.RunningRightDown, 9) }),
    };

    /// <summary>Konoko's movement set (<see cref="MoveAnimations"/>) plus her combat set.</summary>
    public static MovementSet Konoko() => new(MoveAnimations.KonokoAnimations().Concat(KonokoCombat()));
}
```

In `tests/OniNextgen.Formats.Tests/Support/MoveAnimations.cs`, replace:
```csharp
        float side = 0, params TramShortcut[] shortcuts) => new()
```
with:
```csharp
        float side = 0, AnimationFlags flags = AnimationFlags.None, params TramShortcut[] shortcuts) => new()
```

In `tests/OniNextgen.Formats.Tests/Support/MoveAnimations.cs`, replace:
```csharp
        Heights = Enumerable.Repeat(height, frames).ToArray(),
```
with:
```csharp
        Heights = Enumerable.Repeat(height, frames).ToArray(),
        Flags = flags,
```

In `tests/OniNextgen.Formats.Tests/Support/MoveAnimations.cs`, replace:
```csharp
        Move("KONCOMidle1", T.Stand, S.Standing, S.Standing, 60, varient: Combat),
```
with:
```csharp
        Move("KONCOMidle1", T.Stand, S.Standing, S.Standing, 60, varient: Combat, flags: AnimationFlags.BlockHigh),
```

Create `tests/OniNextgen.Formats.Tests/Simulation/ControllerCombatHooksTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>What the combat rules ask of the controller: starts with interrupt rules, forced reactions, holds, pushes.</summary>
public class ControllerCombatHooksTests
{
    private static ControllerDriver Konoko(ICollisionWorld? world = null) => new(CombatAnimations.Konoko(), world);

    [Fact]
    public void TryStart_interrupts_only_after_the_end_outside_the_atomic_range_or_through_a_replace_atomic_shortcut()
    {
        var d = Konoko().Idle(3);
        Assert.Equal("KONCOMcomb_p", d.Controller.TryStart(T.Punch)!.Animation.ShortName);   // the idle is not atomic
        d.Idle(5);
        Assert.Null(d.Controller.TryStart(T.Kick));                                           // the jab is atomic
        Assert.Equal("KONCOMcomb_p", d.Controller.Animation.ShortName);
        d.Idle(11);
        Assert.Equal(16, d.Controller.Frame);                                                  // it has ended
        Assert.Equal("KONCOMcomb_p_p", d.Controller.TryStart(T.Punch2, blend: 2)!.Animation.ShortName);
        Assert.Equal(2, d.Controller.BlendLength);

        var step = Konoko().Run(Move(North), 3);
        Assert.Equal("KONOKOrun1stepa", step.Controller.Animation.ShortName);                  // atomic first step
        Assert.Equal("KONCOMpunch_fw", step.Controller.TryStart(T.PunchForward)!.Animation.ShortName);   // RunStart(A)
    }

    [Fact]
    public void A_forced_start_goes_through_atomic_ranges_and_may_look_up_from_another_state()
    {
        var d = Konoko().Idle(2);
        d.Controller.TryStart(T.Punch);
        d.Idle(4);
        Assert.Equal("KONCOMhit_head1", d.Controller.TryStart(T.HitHead, S.Standing, force: true)!.Animation.ShortName);

        var crouched = Konoko().Run(new MovementIntent(Vector2.Zero, Crouch: true), 30);
        Assert.Equal(S.Crouch, crouched.Controller.State);
        Assert.Null(crouched.Controller.TryStart(T.KnockdownHead, force: true));              // no knockdown from Crouch
        Assert.Equal("KONOKOknockdown1", crouched.Controller.TryStart(T.KnockdownHead, S.Standing, force: true)!.Animation.ShortName);
    }

    [Fact]
    public void Releasing_the_atomic_range_ends_the_hit_stun_so_a_move_interrupts_the_hit()
    {
        var d = Konoko().Idle(2);
        d.Controller.TryStart(T.HitHead, force: true);
        d.Controller.ReleaseAtomicAt(2);
        d.Run(Move(North), 3);
        Assert.Equal(new[] { "KONCOMhit_head1", "KONCOMhit_head1" }, d.Played.Skip(2).Take(2)); // frames 0 and 1: stunned
        Assert.Equal("KONOKOrun1stepa", d.Played[^1]);                                          // at frame 2 she is free

        var full = Konoko().Idle(2);
        full.Controller.TryStart(T.HitHead, force: true);
        full.Run(Move(North), 19);
        Assert.All(full.Played.Skip(2), name => Assert.Equal("KONCOMhit_head1", name));         // atomic for its 20 frames
    }

    [Fact]
    public void A_hold_plays_only_its_loop_with_no_movement_or_steering_and_ends_on_time()
    {
        var d = Konoko().Idle(2);
        d.Controller.TryStart(T.Block, force: true);
        d.Controller.Hold(20, T.Block);
        d.Run(Move(East), 20);
        Assert.Equal(new[] { "KONCOMblock1", "KONCOMblock1_id" }, d.Sequence().Skip(1));
        Assert.Equal(0f, d.Controller.Facing);
        Assert.True(MathF.Abs(d.Controller.Position.X) < 1, $"x {d.Controller.Position.X}");
        Assert.Equal(0, d.Controller.HoldTicks);
        d.Idle(8);
        Assert.Contains("KONCOMblock1_end", d.Played);                                          // the block ends by its own exit
    }

    [Fact]
    public void In_combat_mode_the_combat_idles_play()
    {
        var d = Konoko();
        d.Controller.InCombat = true;
        d.Idle(80);
        Assert.Equal("KONCOMidle1", d.Controller.Animation.ShortName);
        Assert.Equal(Formats.Templates.AnimationVarient.Combat, d.Controller.Varient);
    }

    [Fact]
    public void A_final_rotation_turns_her_when_the_animation_ends_and_the_poser_keeps_the_body_in_place()
    {
        var d = Konoko().Idle(2);
        var poser = new CharacterPoser(d.Controller);
        d.Controller.TryStart(T.KnockdownHead, S.Standing, force: true);
        for (int i = 0; i < 60; i++) Tick(d, poser);
        Assert.Equal(S.FallenBack, d.Controller.State);
        Assert.Equal("KONCOMgetup_kick_bk", d.Controller.TryStart(T.GetupKickBack)!.Animation.ShortName);
        for (int i = 0; i < 47; i++) Tick(d, poser);                                             // all 47 frames played
        Assert.Equal(0f, d.Controller.Facing);
        Tick(d, poser);                                                                           // the next animation starts: turned by π
        Assert.Equal(MathF.PI, MathF.Abs(d.Controller.Facing), 4);
        Assert.Equal(MathF.PI, MathF.Abs(d.Controller.TransitionTurn), 4);
        Assert.Equal(d.Controller.Facing, d.Controller.PreviousFacing);                          // no spin between ticks
        var expected = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -d.Controller.TransitionTurn);
        Assert.True(MathF.Abs(Quaternion.Dot(expected, poser.Previous.Rotations[0])) > 0.999f,
            "the pose before the turn, seen in the turned frame, is turned back by the final rotation");
        Assert.True(MathF.Abs(Quaternion.Dot(expected, poser.Current.Rotations[0])) > 0.95f,
            "the blend into the next animation starts from that turned pose");

        static void Tick(ControllerDriver d, CharacterPoser p)
        {
            d.Idle(1);
            p.Update(d.Controller);
        }
    }

    [Fact]
    public void LandAs_replaces_the_next_landing()
    {
        var d = Konoko().Run(new MovementIntent(Vector2.Zero, Jump: true), 1);
        d.RunUntil(MovementIntent.None, c => !c.OnFloor);
        d.Controller.LandAs = (T.KnockdownHead, S.Standing);
        d.RunUntil(MovementIntent.None, c => c.OnFloor);
        d.Idle(1);
        Assert.Equal("KONOKOknockdown1", d.Controller.Animation.ShortName);
        Assert.Null(d.Controller.LandAs);
    }

    [Fact]
    public void A_push_slides_her_along_the_level_and_off_a_ledge_she_falls()
    {
        var world = BoxCollisionWorld.Flat().Add(new Vector3(10, 0, -50), new Vector3(20, 30, 50));
        var d = Konoko(world).Idle(1);
        d.Controller.Push(new Vector2(20, 0), world);
        Assert.Equal(6.5f, d.Controller.Position.X, 3);                                           // stopped by the wall
        Assert.True(d.Controller.OnFloor);

        var ledge = new BoxCollisionWorld().Add(new Vector3(-10, -10, -10), new Vector3(10, 0, 10));
        var e = Konoko(ledge).Idle(1);
        e.Controller.Push(new Vector2(0, 15), ledge);
        Assert.False(e.Controller.OnFloor);
        e.Idle(1);
        Assert.Equal("KONOKOjump_idle", e.Controller.Animation.ShortName);
    }

    [Fact]
    public void Invulnerability_follows_the_current_frame()
    {
        var d = Konoko().Idle(2);
        Assert.False(d.Controller.Invulnerable);
        d.Controller.TryStart(T.Kick3Fw, force: true);                                           // invulnerable 1–16
        d.Idle(1);
        Assert.True(d.Controller.Invulnerable);
        d.Idle(16);
        Assert.False(d.Controller.Invulnerable);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~ControllerCombatHooksTests"`
Expected: the build FAILS with `error CS1061: 'CharacterController' does not contain a definition for 'TryStart'`
(and `'Invulnerable'`, `'TransitionTurn'`, `'Push'`, `'LandAs'`, `'ReleaseAtomicAt'`).

- [ ] **Step 3: Change `src/OniNextgen.Simulation/CharacterController.cs`**

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
    private AnimationType? _forced;
```
with:
```csharp
    private AnimationType? _forced;
    private AnimationState? _forcedFrom;
    private int _atomicRelease = int.MaxValue;
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
    public AnimationState State => Animation.ToState;

    public Vector3 Forward => new(MathF.Sin(Facing), 0, MathF.Cos(Facing));
```
with:
```csharp
    public AnimationState State => Animation.ToState;

    /// <summary>Combat mode (combat.md §4.2): lookups use the Combat varient, e.g. the combat idles that can block.</summary>
    public bool InCombat { get; set; }

    /// <summary>
    /// R-Hold: ticks left in which only <see cref="HoldType"/> plays as a passive request: no movement, no steering
    /// (pauses, blocks, staggers, lying down, death). <see cref="int.MaxValue"/> holds for ever.
    /// </summary>
    public int HoldTicks { get; private set; }
    public AnimationType HoldType { get; private set; } = T.Stand;

    /// <summary>The landing to play instead of the normal one at the next touchdown, looked up from From (or the air state).</summary>
    public (AnimationType Type, AnimationState? From)? LandAs { get; set; }

    /// <summary>The facing change (radians) applied by the last transition: the ended animation's final rotation, else 0.</summary>
    public float TransitionTurn { get; private set; }

    /// <summary>The current frame is invulnerable (flag or frame range, combat.md §3).</summary>
    public bool Invulnerable => Animation.IsInvulnerableAt(PoseFrame);

    /// <summary>A new animation may replace the current one now: it has ended, or the frame is outside its atomic range.</summary>
    public bool CanInterrupt => Frame >= Animation.FrameCount || !AtomicNow;

    private bool AtomicNow => Animation.IsAtomicAt(Frame) && Frame < _atomicRelease;

    public Vector3 Forward => new(MathF.Sin(Facing), 0, MathF.Cos(Facing));
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
        Frame++;
    }
```
with:
```csharp
        Frame++;
        if (HoldTicks is > 0 and < int.MaxValue) HoldTicks--;
    }

    /// <summary>
    /// Starts an animation of <paramref name="type"/> looked up from <paramref name="from"/> (default: the lookup state)
    /// when the current one may be replaced: it has ended, the frame is outside its atomic range, or the candidate comes
    /// through a replace-atomic shortcut (R-Interrupt). <paramref name="force"/> goes through any atomic range and a
    /// pending landing (reactions, R-ForceReaction). <paramref name="blend"/> overrides the blend length. Null: no
    /// candidate, or not allowed now.
    /// </summary>
    public MoveChoice? TryStart(AnimationType type, AnimationState? from = null, bool force = false, int? blend = null)
    {
        if (!force && _forced is not null) return null;
        var choice = Moves.Choose(from ?? State, type, Varient, _random);
        if (choice is null || (!force && !CanInterrupt && !choice.ReplaceAtomic)) return null;
        _forced = null;
        _forcedFrom = null;
        Start(choice, blend);
        return choice;
    }

    /// <summary>Plays <paramref name="animation"/> at once, from any collection (a throw victim plays the thrower's).</summary>
    public void Play(MoveAnimation animation, int blend)
    {
        _forced = null;
        _forcedFrom = null;
        Start(new MoveChoice(animation, blend, true), blend);
    }

    /// <summary>R-Hold: for <paramref name="ticks"/> ticks only <paramref name="loop"/> plays, passively; 0 releases.</summary>
    public void Hold(int ticks, AnimationType loop = T.Stand)
    {
        HoldTicks = Math.Max(0, ticks);
        HoldType = loop;
    }

    /// <summary>R-HitStun: the current animation's atomic range stops holding at <paramref name="frame"/>.</summary>
    public void ReleaseAtomicAt(int frame) => _atomicRelease = frame;

    public void SetFacing(float radians) => Facing = Wrap(radians);

    /// <summary>
    /// Moves the feet sideways by <paramref name="delta"/> (world x, z) through the level, keeping her on the floor
    /// (knockback, characters pushing each other, a throw victim sliding into place). Off a ledge she falls.
    /// </summary>
    public void Push(Vector2 delta, ICollisionWorld world)
    {
        if (delta.LengthSquared() < 1e-10f) return;
        var moved = world.Move(Position, new Vector3(delta.X, 0, delta.Y), Shape);
        if (!OnFloor)
        {
            Position = moved.Position;
            return;
        }
        if (world.FindFloor(moved.Position, Settings.StepUp, Settings.StepDown) is { } floorY)
        {
            Position = moved.Position with { Y = floorY };
            return;
        }
        Position = moved.Position;
        Momentum = Vector2.Zero;
        _carryMomentum = false;
        LeaveGround();
        _forced = T.Fly;
    }
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
        Varient = (intent.Sprint || _sprintLatched) && moving && !intent.Walk ? AnimationVarient.Sprint : AnimationVarient.None;
```
with:
```csharp
        Varient = ((intent.Sprint || _sprintLatched) && moving && !intent.Walk ? AnimationVarient.Sprint : AnimationVarient.None)
                  | (InCombat ? AnimationVarient.Combat : AnimationVarient.None);
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
                : new Request(T.Fly, Passive: true);
```
with:
```csharp
                : new Request(T.Fly, Passive: true);
        if (HoldTicks > 0) return new Request(HoldType, Passive: true);
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
            _forced = null;
            var choice = Moves.Choose(State, forced, Varient, _random)
```
with:
```csharp
            var from = _forcedFrom ?? State;
            _forced = null;
            _forcedFrom = null;
            var choice = Moves.Choose(from, forced, Varient, _random)
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
        if (candidate is not null && (!Animation.IsAtomicAt(Frame) || candidate.ReplaceAtomic)) Start(candidate);
```
with:
```csharp
        if (candidate is not null && (!AtomicNow || candidate.ReplaceAtomic)) Start(candidate);
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
    private void Start(MoveChoice choice)
    {
```
with:
```csharp
    private void Start(MoveChoice choice, int? blend = null)
    {
        // An animation that ran to its end leaves the facing turned by its final rotation (e.g. the back get-up kick).
        TransitionTurn = Frame >= Animation.FrameCount ? Animation.FinalRotation : 0;
        if (TransitionTurn != 0)
        {
            Facing = Wrap(Facing + TransitionTurn);
            PreviousFacing = Wrap(PreviousFacing + TransitionTurn);
        }
        _atomicRelease = int.MaxValue;
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
        BlendLength = MovementSet.BlendLength(choice, Animation);
```
with:
```csharp
        BlendLength = blend ?? MovementSet.BlendLength(choice, Animation);
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
    {
        if (intent.Face is { } face)
```
with:
```csharp
    {
        if (HoldTicks > 0) return;
        if (intent.Face is { } face)
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
        _forced = LastFallHeight > Settings.Air.SafeFallHeight ? T.LandHard : intent.Moving ? T.LandForward : T.Land;
```
with:
```csharp
        _forced = LastFallHeight > Settings.Air.SafeFallHeight ? T.LandHard : intent.Moving ? T.LandForward : T.Land;
        if (LandAs is { } instead)
        {
            (_forced, _forcedFrom) = instead;
            LandAs = null;
        }
```

- [ ] **Step 4: Change `src/OniNextgen.Simulation/CharacterPoser.cs`**

In `src/OniNextgen.Simulation/CharacterPoser.cs`, replace:
```csharp
            _captured = Current;
```
with:
```csharp
            // A final rotation turned the character frame: keep the captured body where it was in the world.
            _captured = controller.TransitionTurn == 0 ? Current : Turned(Current, -controller.TransitionTurn);
            Previous = controller.TransitionTurn == 0 ? Previous : Turned(Previous, -controller.TransitionTurn);
```

In `src/OniNextgen.Simulation/CharacterPoser.cs`, replace:
```csharp
    }

    /// <summary>Per-bone nlerp and a linear root between two poses.</summary>
```
with:
```csharp
    }

    /// <summary>The pose turned about +Y by <paramref name="radians"/> (the pelvis carries the turn, the rest is relative).</summary>
    public static Pose Turned(Pose pose, float radians)
    {
        var rotations = (Quaternion[])pose.Rotations.Clone();
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, radians);
        rotations[0] = Quaternion.Normalize(turn * rotations[0]);
        return new Pose(rotations, Vector3.Transform(pose.Root, turn));
    }

    /// <summary>Per-bone nlerp and a linear root between two poses.</summary>
```

- [ ] **Step 5: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~ControllerCombatHooksTests"`
Expected: PASS: 9 passed.

- [ ] **Step 6: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 340 passed and 23 skipped without the data; 363 passed and none skipped with it; the game builds with 0 errors.

- [ ] **Step 7: Check that movement has not regressed**

Run: `WALK_HEADLESS=1 bash scripts/walk-check.sh`
Expected: 30 lines (28 walks and 2 stair climbs), each `… ok · …` with `0 inside · 0 unsupported`, exit code 0: movement has
not regressed (the numbers equal milestone 3's, e.g. AE level 1 `travelled 175.6 units`, level 11 `longest fall 28.6`).

- [ ] **Step 8: Commit**

```bash
git add src/OniNextgen.Simulation/CharacterController.cs \
  src/OniNextgen.Simulation/CharacterPoser.cs \
  tests/OniNextgen.Formats.Tests/Simulation/ControllerCombatHooksTests.cs \
  tests/OniNextgen.Formats.Tests/Support/CombatAnimations.cs \
  tests/OniNextgen.Formats.Tests/Support/MoveAnimations.cs
git commit -m "Add combat hooks to the controller: starts, holds, pushes, final rotation" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```


### Task 4: Combat world skeleton: fighters, brains, deterministic step, character collision

Spec §3.1: `CombatWorld` steps every character together at 60 Hz in a fixed order: every brain thinks first (on
the previous tick's world), then every fighter moves, then overlapping characters are pushed apart. Character collision
uses vertical cylinders (the capsule radius, from the feet to the capsule top): an overlapping pair is pushed apart half
each along the line between them, through the level, and what a wall stops one from taking the other takes. A target in
the intent becomes the controller's face (Task 2). `CombatDriver` (test support) builds worlds of Konoko-like fighters
with scripted brains.

**Files:**
- Create: `src/OniNextgen.Simulation/Brains.cs`, `src/OniNextgen.Simulation/CombatWorld.cs`, `src/OniNextgen.Simulation/Fighter.cs`
- Test (create): `tests/OniNextgen.Formats.Tests/Support/CombatDriver.cs`, `tests/OniNextgen.Formats.Tests/Simulation/CombatWorldTests.cs`

**Interfaces:**
- Consumes: Tasks 1–3: `CombatStats`, `CombatClass`, `MovementIntent.Face`, `CharacterController.Push/Shape/PlaceOnFloor`,
  `ControllerSettings` (`Seed`), `CombatAnimations.Konoko()`, `BoxCollisionWorld`.
- Produces:
  - `readonly record struct CombatIntent(MovementIntent Move, bool Punch = false, bool Kick = false, Fighter? Target = null)`
    with `static readonly CombatIntent None`.
  - `interface IBrain { CombatIntent Think(CombatWorld world, Fighter self); }`; `IdleBrain.Instance`;
    `DelegateBrain(Func<CombatWorld, Fighter, CombatIntent> think)`.
  - `sealed class FighterSetup` (`required string Name`, `required MovementSet Moves`, `CombatStats Stats` = Konoko's,
    `ControllerSettings Settings`), `static FighterSetup From(CombatClass c)`.
  - `sealed class Fighter`: `CombatWorld World`, `int Id`, `FighterSetup Setup`, `string Name`, `CombatStats Stats`,
    `CharacterController Controller`, `MovementSet Moves`, `IBrain Brain { get; set; }`, `int Team`, `int Health`,
    `int MaxHealth`, `bool Alive`, `CombatIntent Intent`, `Fighter? Target`, `Vector3 Position`, `float Facing`,
    `Vector2 Ground`, `Vector2 Forward`, `bool Collides`, `Vector2 Toward(Fighter other)`, `float BearingTo(Fighter other)`
    (radians, 0..π).
  - `sealed record CombatSettings` (`int SeparationPasses` = 3).
  - `sealed class CombatWorld(ICollisionWorld level, CombatSettings? settings = null)`: `ICollisionWorld Level`,
    `CombatSettings Settings`, `IReadOnlyList<Fighter> Fighters`, `int Tick`, `Fighter Spawn(FighterSetup setup, Vector3 position,
    float facing, IBrain brain, int team = 0, int? health = null, float floorSearch = 50)`, `void Remove(Fighter fighter)`,
    `void Step()`, `static float? Overlap(Fighter a, Fighter b)`.
  - Test support: `CombatDriver` (`Konoko` setup, `World`, `Scripts`, `Add`, `Duel(distance, level, b, bFacing)`, `Run`,
    `Hold`, `Press`).

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Support/CombatDriver.cs`:
```csharp
using System.Numerics;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// A combat world for the tests: Konoko-like fighters (<see cref="CombatAnimations.Konoko"/>) on a flat floor, run tick
/// by tick. <see cref="Duel"/> puts two of them face to face along the Z axis.
/// </summary>
public sealed class CombatDriver
{
    public static readonly FighterSetup Konoko = new() { Name = "konoko", Moves = CombatAnimations.Konoko() };

    public CombatDriver(ICollisionWorld? level = null, CombatSettings? settings = null) =>
        World = new CombatWorld(level ?? BoxCollisionWorld.Flat(), settings);

    public CombatWorld World { get; }

    /// <summary>The script of each fighter, by id: a function of the tick (1 = the first tick run).</summary>
    public Dictionary<int, Func<int, CombatIntent>> Scripts { get; } = new();

    public Fighter Add(Vector3 position, float facing, int team = 0, FighterSetup? setup = null, int? health = null)
    {
        Fighter? self = null;
        self = World.Spawn(setup ?? Konoko, position, facing,
            new DelegateBrain((w, f) => Scripts.TryGetValue(f.Id, out var s) ? s(w.Tick) : CombatIntent.None), team, health);
        return self;
    }

    /// <summary>Konoko at the origin facing +Z and a second fighter <paramref name="distance"/> ahead facing her.</summary>
    public static (CombatDriver Driver, Fighter A, Fighter B) Duel(float distance, ICollisionWorld? level = null,
        FighterSetup? b = null, float bFacing = MathF.PI)
    {
        var d = new CombatDriver(level);
        var first = d.Add(Vector3.Zero, 0, team: 0);
        var second = d.Add(new Vector3(0, 0, distance), bFacing, team: 1, setup: b);
        return (d, first, second);
    }

    public CombatDriver Run(int ticks, Action<CombatWorld>? afterEach = null)
    {
        for (int i = 0; i < ticks; i++)
        {
            World.Step();
            afterEach?.Invoke(World);
        }
        return this;
    }

    /// <summary>Gives <paramref name="fighter"/> this intent from now on.</summary>
    public CombatDriver Hold(Fighter fighter, CombatIntent intent)
    {
        Scripts[fighter.Id] = _ => intent;
        return this;
    }

    /// <summary>Gives <paramref name="fighter"/> one press of a button this tick, then nothing.</summary>
    public CombatDriver Press(Fighter fighter, bool punch = false, bool kick = false, Vector2 direction = default,
        bool crouch = false, Fighter? target = null)
    {
        int at = World.Tick + 1;
        Scripts[fighter.Id] = tick => tick == at
            ? new CombatIntent(new MovementIntent(direction, Crouch: crouch), punch, kick, target)
            : new CombatIntent(new MovementIntent(Vector2.Zero, Crouch: crouch), Target: target);
        return this;
    }
}
```

Create `tests/OniNextgen.Formats.Tests/Simulation/CombatWorldTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;

namespace OniNextgen.Formats.Tests.Simulation;

public class CombatWorldTests
{
    [Fact]
    public void Fighters_spawn_on_the_floor_with_their_class_health_and_unique_ids()
    {
        var d = new CombatDriver(BoxCollisionWorld.Flat(y: -3));
        var a = d.Add(new Vector3(0, 10, 0), 0);
        var b = d.Add(new Vector3(20, -3.04f, 0), 0, health: 55);
        Assert.Equal(-3f, a.Position.Y);
        Assert.Equal(-3f, b.Position.Y);
        Assert.Equal((200, 200, true), (a.Health, a.MaxHealth, a.Alive));
        Assert.Equal(55, b.Health);
        Assert.NotEqual(a.Id, b.Id);
    }

    [Fact]
    public void Fighters_running_into_each_other_never_overlap()
    {
        var (d, a, b) = CombatDriver.Duel(40);
        d.Hold(a, new CombatIntent(Move(North))).Hold(b, new CombatIntent(Move(South)));
        float closest = float.MaxValue;
        d.Run(180, _ => closest = MathF.Min(closest, Vector2.Distance(a.Ground, b.Ground)));
        Assert.InRange(closest, 7f - 0.01f, 7.2f);   // two capsules of radius 3.5 touch, and they did meet
    }

    [Fact]
    public void Three_fighters_crowding_one_spot_end_up_apart()
    {
        var d = new CombatDriver();
        var fighters = new[]
        {
            d.Add(new Vector3(0, 0, -30), 0), d.Add(new Vector3(26, 0, 15), -2.1f, team: 1), d.Add(new Vector3(-26, 0, 15), 2.1f, team: 2),
        };
        foreach (var f in fighters)
            d.Hold(f, new CombatIntent(new MovementIntent(-Vector2.Normalize(f.Ground))));   // all run at the origin
        float closest = float.MaxValue;
        d.Run(240, _ =>
        {
            for (int i = 0; i < 3; i++)
            for (int j = i + 1; j < 3; j++)
                closest = MathF.Min(closest, Vector2.Distance(fighters[i].Ground, fighters[j].Ground));
        });
        Assert.InRange(closest, 7f - 0.05f, 7.5f);
    }

    [Fact]
    public void A_fighter_pushed_against_a_wall_stays_out_of_it_and_the_pusher_stops()
    {
        var level = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 20), new Vector3(50, 30, 30));   // a wall at z 20
        var d = new CombatDriver(level);
        var a = d.Add(new Vector3(0, 0, 0), 0);
        var b = d.Add(new Vector3(0, 0, 15), MathF.PI);
        d.Hold(a, new CombatIntent(Move(North)));
        d.Run(120, w => Assert.True(level.Fits(b.Position, b.Controller.Shape), $"tick {w.Tick}: b inside the wall"));
        Assert.True(b.Position.Z <= 20 - 3.5f + 0.01f);
        Assert.True(Vector2.Distance(a.Ground, b.Ground) >= 7f - 0.01f);
    }

    [Fact]
    public void Brains_think_on_the_previous_ticks_world_before_anyone_moves()
    {
        var (d, a, b) = CombatDriver.Duel(30);
        Vector3? seen = null;
        a.Brain = new DelegateBrain((w, self) =>
        {
            seen = b.Position;
            return CombatIntent.None;
        });
        d.Hold(b, new CombatIntent(Move(South)));
        d.Run(20);
        Assert.Equal(b.Controller.PreviousPosition, seen);
        Assert.NotEqual(b.Position, seen);
    }

    [Fact]
    public void A_target_in_the_intent_turns_the_fighter_toward_it()
    {
        var (d, a, b) = CombatDriver.Duel(30);
        b.Controller.SetFacing(0);   // b faces away from a
        d.Hold(b, new CombatIntent(MovementIntent.None, Target: a));
        d.Run(1);
        Assert.Equal(15f * MathF.PI / 180f, MathF.Abs(b.Facing), 4);
        d.Run(12);
        Assert.Equal(MathF.PI, MathF.Abs(b.Facing), 4);
        Assert.Same(a, b.Target);
    }

    [Fact]
    public void The_world_step_is_deterministic()
    {
        static List<(Vector3, float, string)> Fight()
        {
            var (d, a, b) = CombatDriver.Duel(25);
            d.Scripts[a.Id] = t => new CombatIntent(t % 90 < 45 ? Move(North) : Move(East), Target: t % 60 < 30 ? b : null);
            d.Scripts[b.Id] = t => new CombatIntent(t % 70 < 50 ? Move(South) : MovementIntent.None, Target: a);
            var trace = new List<(Vector3, float, string)>();
            d.Run(400, w => trace.AddRange(w.Fighters.Select(f => (f.Position, f.Facing, f.Controller.Animation.Name))));
            return trace;
        }
        Assert.Equal(Fight(), Fight());
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~CombatWorldTests"`
Expected: the build FAILS with `error CS0246: The type or namespace name 'Fighter' could not be found` (and
`'FighterSetup'`, `'CombatWorld'`, `'CombatIntent'`, `'CombatSettings'`).

- [ ] **Step 3: Create `src/OniNextgen.Simulation/Brains.cs`**

Create `src/OniNextgen.Simulation/Brains.cs`:
```csharp
namespace OniNextgen.Simulation;

/// <summary>
/// One tick of a fighter's input (spec §3.1): movement (directions in world axes), the punch and kick buttons (held
/// states; the fighter finds presses itself) and the soft-lock target, which the fighter keeps facing.
/// </summary>
public readonly record struct CombatIntent(MovementIntent Move, bool Punch = false, bool Kick = false, Fighter? Target = null)
{
    public static readonly CombatIntent None = default;
}

/// <summary>Decides a fighter's input each tick (spec §3.1). Brains see the world as it was after the previous tick.</summary>
public interface IBrain
{
    CombatIntent Think(CombatWorld world, Fighter self);
}

/// <summary>A brain that does nothing: the fighter stands (and blocks only when its stance allows, combat.md §5).</summary>
public sealed class IdleBrain : IBrain
{
    public static readonly IdleBrain Instance = new();

    public CombatIntent Think(CombatWorld world, Fighter self) => CombatIntent.None;
}

/// <summary>A brain made of a function, for scripted fighters and tests.</summary>
public sealed class DelegateBrain(Func<CombatWorld, Fighter, CombatIntent> think) : IBrain
{
    public CombatIntent Think(CombatWorld world, Fighter self) => think(world, self);
}
```

- [ ] **Step 4: Create `src/OniNextgen.Simulation/CombatWorld.cs`**

Create `src/OniNextgen.Simulation/CombatWorld.cs`:
```csharp
using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>Tunable constants of the combat rules, in Oni units and ticks. Rule names refer to docs/formats/combat.md and throws-and-inputs.md.</summary>
public sealed record CombatSettings
{
    /// <summary>Separation passes per tick for character collision (each pair is resolved in turn).</summary>
    public int SeparationPasses { get; init; } = 3;
}

/// <summary>
/// Every character of a fight, stepped together at 60 Hz in a fixed order so the result is deterministic (spec §3.1):
/// brains think (all of them, on the previous tick's world), fighters act (their controllers move them through the
/// level), then characters are pushed apart (vertical cylinders).
/// </summary>
public sealed class CombatWorld
{
    private readonly List<Fighter> _fighters = new();
    private int _nextId = 1;

    public CombatWorld(ICollisionWorld level, CombatSettings? settings = null)
    {
        Level = level;
        Settings = settings ?? new CombatSettings();
    }

    public ICollisionWorld Level { get; }
    public CombatSettings Settings { get; }
    public IReadOnlyList<Fighter> Fighters => _fighters;
    public int Tick { get; private set; }

    /// <summary>
    /// Adds a fighter at <paramref name="position"/> facing <paramref name="facing"/> (radians), put on the floor below
    /// (within <paramref name="floorSearch"/> units) when there is one. Health defaults to the class's.
    /// </summary>
    public Fighter Spawn(FighterSetup setup, Vector3 position, float facing, IBrain brain, int team = 0, int? health = null,
        float floorSearch = 50)
    {
        var settings = setup.Settings with { Seed = setup.Settings.Seed + _nextId * 7919 };
        var controller = new CharacterController(setup.Moves, position, facing, settings);
        controller.PlaceOnFloor(Level, floorSearch);
        var fighter = new Fighter(this, _nextId++, setup, controller, brain, team, health ?? setup.Stats.Health);
        _fighters.Add(fighter);
        return fighter;
    }

    public void Remove(Fighter fighter) => _fighters.Remove(fighter);

    /// <summary>Advances every fighter by one 60 Hz tick.</summary>
    public void Step()
    {
        Tick++;
        var intents = new CombatIntent[_fighters.Count];
        for (int i = 0; i < _fighters.Count; i++) intents[i] = _fighters[i].Brain.Think(this, _fighters[i]);
        for (int i = 0; i < _fighters.Count; i++) _fighters[i].Act(intents[i]);
        Separate();
    }

    /// <summary>
    /// Character collision: overlapping cylinders (radius = capsule radius, from the feet to the capsule top) are pushed
    /// apart along the line between them, half each, through the level; what a wall stops one of them from taking, the
    /// other takes.
    /// </summary>
    private void Separate()
    {
        for (int pass = 0; pass < Settings.SeparationPasses; pass++)
        {
            bool moved = false;
            for (int i = 0; i < _fighters.Count; i++)
            for (int j = i + 1; j < _fighters.Count; j++)
            {
                var a = _fighters[i];
                var b = _fighters[j];
                if (!a.Collides || !b.Collides || Overlap(a, b) is not { } overlap) continue;
                var away = Away(a, b);
                a.Controller.Push(-away * overlap / 2, Level);
                b.Controller.Push(away * overlap / 2, Level);
                if (Overlap(a, b) is { } left) b.Controller.Push(away * left, Level);
                if (Overlap(a, b) is { } still) a.Controller.Push(-away * still, Level);
                moved = true;
            }
            if (!moved) break;
        }
    }

    /// <summary>How far two fighters' cylinders overlap horizontally (null: apart, or no vertical overlap).</summary>
    public static float? Overlap(Fighter a, Fighter b)
    {
        float aBottom = a.Position.Y, aTop = aBottom + a.Controller.Shape.Top;
        float bBottom = b.Position.Y, bTop = bBottom + b.Controller.Shape.Top;
        if (aBottom >= bTop || bBottom >= aTop) return null;
        float overlap = a.Controller.Shape.Radius + b.Controller.Shape.Radius - Vector2.Distance(a.Ground, b.Ground);
        return overlap > 1e-3f ? overlap + 1e-3f : null;
    }

    /// <summary>The unit direction from a to b; when they stand on the same spot, a's facing decides (deterministic).</summary>
    private static Vector2 Away(Fighter a, Fighter b)
    {
        var d = a.Toward(b);
        return d.LengthSquared() > 1e-8f ? Vector2.Normalize(d) : a.Forward;
    }
}
```

- [ ] **Step 5: Create `src/OniNextgen.Simulation/Fighter.cs`**

Create `src/OniNextgen.Simulation/Fighter.cs`:
```csharp
using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>What a fighter is made of: its animations, combat numbers and controller settings.</summary>
public sealed class FighterSetup
{
    public required string Name { get; init; }
    public required MovementSet Moves { get; init; }
    public CombatStats Stats { get; init; } = CombatStats.Konoko;
    public ControllerSettings Settings { get; init; } = new();

    public static FighterSetup From(CombatClass c) => new() { Name = c.Name, Moves = c.Moves, Stats = c.Stats, Settings = c.Settings };
}

/// <summary>
/// One character in a <see cref="CombatWorld"/> (spec §3.1): a movement controller plus health, team, brain and the
/// combat state the world's rules keep. Positions are feet positions in Oni units.
/// </summary>
public sealed class Fighter
{
    internal Fighter(CombatWorld world, int id, FighterSetup setup, CharacterController controller, IBrain brain, int team, int health)
    {
        World = world;
        Id = id;
        Setup = setup;
        Controller = controller;
        Brain = brain;
        Team = team;
        Health = MaxHealth = health;
    }

    public CombatWorld World { get; }

    /// <summary>Unique within its world, in spawn order.</summary>
    public int Id { get; }
    public FighterSetup Setup { get; }
    public string Name => Setup.Name;
    public CombatStats Stats => Setup.Stats;
    public CharacterController Controller { get; }
    public MovementSet Moves => Controller.Moves;
    public IBrain Brain { get; set; }

    /// <summary>Fighters of the same team never attack each other on purpose (brains use it; hits ignore it).</summary>
    public int Team { get; }

    public int Health { get; internal set; }
    public int MaxHealth { get; }
    public bool Alive => Health > 0;

    /// <summary>The intent of the last tick, and the soft-lock target it named (living, not itself).</summary>
    public CombatIntent Intent { get; private set; }
    public Fighter? Target { get; private set; }

    public Vector3 Position => Controller.Position;
    public float Facing => Controller.Facing;
    public Vector2 Ground => new(Position.X, Position.Z);
    public Vector2 Forward => new(MathF.Sin(Facing), MathF.Cos(Facing));

    /// <summary>Character collision (vertical cylinders): living fighters collide; the dead do not (R-Death).</summary>
    public bool Collides => Alive;

    /// <summary>The horizontal direction from this fighter to <paramref name="other"/> (not normalised).</summary>
    public Vector2 Toward(Fighter other) => other.Ground - Ground;

    /// <summary>Angle (radians, 0..π) between this fighter's facing and the direction to <paramref name="other"/>.</summary>
    public float BearingTo(Fighter other)
    {
        var to = Toward(other);
        if (to.LengthSquared() < 1e-8f) return 0;
        return MathF.Acos(Math.Clamp(Vector2.Dot(Vector2.Normalize(to), Forward), -1, 1));
    }

    /// <summary>The fighter's move this tick: its intent, facing its target when it has one.</summary>
    internal void Act(CombatIntent intent)
    {
        Intent = intent;
        Target = intent.Target is { } t && t != this && t.Alive ? t : null;
        var move = intent.Move;
        if (Target is { } target && move.Face is null) move = move with { Face = Toward(target) };
        Controller.Step(move, World.Level);
    }

    public override string ToString() => $"{Name}#{Id}";
}
```

- [ ] **Step 6: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~CombatWorldTests"`
Expected: PASS: 7 passed.

- [ ] **Step 7: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 347 passed and 23 skipped without the data; 370 passed and none skipped with it; the game builds with 0 errors.

- [ ] **Step 8: Commit**

```bash
git add src/OniNextgen.Simulation/Brains.cs \
  src/OniNextgen.Simulation/CombatWorld.cs \
  src/OniNextgen.Simulation/Fighter.cs \
  tests/OniNextgen.Formats.Tests/Simulation/CombatWorldTests.cs \
  tests/OniNextgen.Formats.Tests/Support/CombatDriver.cs
git commit -m "Add the combat world: fighters, brains, an ordered 60 Hz step, character collision" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```


### Task 5: Attacks and combos

throws-and-inputs.md §3–4: a punch or kick press asks for an attack type by the lookup state, the direction
relative to the facing and crouch (R-AttackInput); a press during a combo animation (or up to 8 ticks before it
started) follows the combo tree (R-ComboGrammar, R-ComboWindow) and starts exactly at its end, through a 2-frame blend
when it is a direct link (R-ComboLink); otherwise the attack's pause holds her first (R-Pause). A press waits while she
is busy in an atomic animation and for 8 free ticks (R-Buffer); a press that asks for a missing move is dropped
(R-AttackHole); a first step or walk step with no candidate is replaced from Standing (R-DirFirst); a press right after a
crouch press from standing is served as standing with crouch held (R-CrouchTiming). The world now prepares every fighter
(attack input starts animations) before any controller moves, so new animations start together. An attack starts
facing the soft-lock target (R-LockSnap).

**Files:**
- Create: `src/OniNextgen.Simulation/AttackInput.cs`
- Modify: `src/OniNextgen.Simulation/CharacterController.cs`, `src/OniNextgen.Simulation/CombatWorld.cs`, `src/OniNextgen.Simulation/Fighter.cs`
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/AttackTests.cs`

**Interfaces:**
- Consumes: Tasks 1–4: `MoveAnimation.IsAttack/DirectLinks/HardPause/SoftPause/FrameCount`, `CharacterController.TryStart/Hold/
  CanInterrupt/SetFacing/State/Varient`, `MovementSet.Candidates`, `MoveDirections.Of`, `Fighter.Target/Toward`, `CombatWorld.Tick`.
- Produces:
  - `readonly record struct AttackPress(bool Kick, MoveDirection Direction, bool Crouch, int Tick)`.
  - `static class AttackInput`: `AnimationType? Basic(AnimationState state, AttackPress p)`, `AnimationType? ComboStep(AnimationType last, AttackPress p)`.
  - `sealed class AttackControl`: `AttackPress? Pending`, `AnimationType? LastAttack`, `bool Paused`, `void Break()`;
    `Fighter.Attacks` (`AttackControl`).
  - `CombatSettings`: `int InputBufferTicks` (8), `int CrouchTimingTicks` (4), `int LinkBlend` (2), `int DirFirstBlend` (6).
  - `CharacterController.StateGroup` and `static StateGroup CharacterController.Group(AnimationState state)` become public.
  - `Fighter` phases: `internal void Prepare(CombatIntent intent)` and `internal void Move()` replace `Act`.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/AttackTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Attack input, combos and pauses (throws-and-inputs.md §3–4 and its §9 oracles), on Konoko's synthetic set.</summary>
public class AttackTests
{
    /// <summary>One fighter alone; <paramref name="script"/> gives its intent per tick (1 = first tick).</summary>
    private static (CombatDriver Driver, Fighter Konoko, List<string> Played) Solo(Func<int, CombatIntent> script)
    {
        var d = new CombatDriver();
        var k = d.Add(Vector3.Zero, 0);
        d.Scripts[k.Id] = script;
        var played = new List<string>();
        return (d, k, played);
    }

    private static List<string> Run(CombatDriver d, Fighter f, List<string> played, int ticks)
    {
        d.Run(ticks, _ => played.Add(f.Controller.Animation.ShortName));
        return played;
    }

    /// <summary>The tick (1-based) on which <paramref name="name"/> started.</summary>
    private static int StartOf(List<string> played, string name) => played.IndexOf(name) + 1;

    private static CombatIntent P(Vector2 dir = default, bool crouch = false) => new(new MovementIntent(dir, Crouch: crouch), Punch: true);
    private static CombatIntent K(Vector2 dir = default, bool crouch = false) => new(new MovementIntent(dir, Crouch: crouch), Kick: true);
    private static CombatIntent Hold(Vector2 dir = default, bool crouch = false) => new(new MovementIntent(dir, Crouch: crouch));

    [Fact]
    public void A_second_punch_during_the_jab_follows_exactly_at_its_end_through_the_direct_link()
    {
        var (d, k, played) = Solo(t => t is 1 or 6 ? P() : CombatIntent.None);
        Run(d, k, played, 40);
        Assert.Equal(1, StartOf(played, "KONCOMcomb_p"));
        Assert.Equal(17, StartOf(played, "KONCOMcomb_p_p"));   // the jab's 16 frames, then at once
        Assert.Equal(T.Punch2, k.Attacks.LastAttack);
    }

    [Fact]
    public void The_combo_tree_follows_PPP_PPK_KKK_and_KK_forward_K()
    {
        static List<string> Chain(Func<int, CombatIntent> script, int ticks)
        {
            var (d, k, played) = Solo(script);
            return Run(d, k, played, ticks).Distinct().Where(n => n.StartsWith("KONCOMcomb")).ToList();
        }
        Assert.Equal(new[] { "KONCOMcomb_p", "KONCOMcomb_p_p", "KONCOMcomb_p_p_p" }, Chain(t => t is 1 or 10 or 25 ? P() : CombatIntent.None, 100));
        Assert.Equal(new[] { "KONCOMcomb_p", "KONCOMcomb_p_p", "KONCOMcomb_p_p_k" }, Chain(t => t is 1 or 10 ? P() : t == 25 ? K() : CombatIntent.None, 120));
        Assert.Equal(new[] { "KONCOMcomb_k", "KONCOMcomb_k_k", "KONCOMcomb_k_k_k" }, Chain(t => t is 1 or 20 or 45 ? K() : CombatIntent.None, 140));
        Assert.Equal(new[] { "KONCOMcomb_k", "KONCOMcomb_k_k", "KONCOMcomb_k_k_kfw" }, Chain(t => t is 1 or 20 ? K() : t == 45 ? K(North) : CombatIntent.None, 160));
    }

    [Fact]
    public void Kick3Fw_is_not_linked_so_it_waits_for_the_one_tick_pause_and_blends_over_8()
    {
        var (d, k, played) = Solo(t => t is 1 or 20 ? K() : t == 45 ? K(North) : CombatIntent.None);
        int kfw = 0;
        d.Run(120, w =>
        {
            played.Add(k.Controller.Animation.ShortName);
            if (kfw == 0 && k.Controller.Animation.ShortName == "KONCOMcomb_k_k_kfw") kfw = w.Tick;
        });
        int kk = StartOf(played, "KONCOMcomb_k_k");
        Assert.Equal(kk + 33 + 1, kfw);                       // comb_k_k's 33 frames, its 1-tick soft pause, then Kick3Fw
        Assert.Equal(8, k.Controller.BlendLength);            // from the pause's idle: the default blend, not the link's 2
    }

    [Fact]
    public void A_punch_then_a_kick_is_two_separate_attacks_because_there_is_no_PK_combo()
    {
        var (d, k, played) = Solo(t => t == 1 ? P() : t == 6 ? K() : CombatIntent.None);
        Run(d, k, played, 60);
        Assert.Equal(17, StartOf(played, "KONCOMcomb_k"));
        Assert.DoesNotContain(played, n => n.StartsWith("KONCOMcomb_k_k") || n == "KONCOMcomb_p_p");
    }

    [Fact]
    public void After_P_P_with_no_third_press_no_attack_starts_for_the_12_tick_soft_pause_and_a_late_press_starts_a_new_chain()
    {
        var (d, k, played) = Solo(t => t is 1 or 6 ? P() : t == 40 ? P() : CombatIntent.None);
        Run(d, k, played, 80);
        int pp = StartOf(played, "KONCOMcomb_p_p");           // tick 17; it ends after tick 37
        Assert.Equal(17, pp);
        Assert.Equal(pp + 21 + 12, played.IndexOf("KONCOMcomb_p", pp) + 1);   // pause 38..49, the press of tick 40 waits
        Assert.DoesNotContain("KONCOMcomb_p_p_p", played);    // pressed after the end: a new chain
        Assert.All(played.Skip(pp + 21 - 1).Take(12), n => Assert.StartsWith("KONOKOidle", n));   // she stands meanwhile
    }

    [Fact]
    public void Movement_does_not_start_during_the_pause()
    {
        var (d, k, played) = Solo(t => t is 1 or 6 ? P() : t > 20 ? Hold(North) : CombatIntent.None);
        Run(d, k, played, 60);
        int end = StartOf(played, "KONCOMcomb_p_p") + 21;
        Assert.Equal(end + 12, StartOf(played, "KONOKOrun1stepa"));
    }

    [Fact]
    public void Direction_attacks_and_R_DirFirst()
    {
        var (fd, fk, fp) = Solo(t => t == 1 ? P(North) : Hold(North));
        Run(fd, fk, fp, 3);
        Assert.Equal("KONCOMpunch_fw", fp[0]);

        // Forward held for a few ticks first: the forward punch replaces the first run step (RunStart(A)).
        var (sd, sk, sp) = Solo(t => t == 4 ? P(North) : Hold(North));
        Run(sd, sk, sp, 6);
        Assert.Equal(new[] { "KONOKOrun1stepa", "KONOKOrun1stepa", "KONOKOrun1stepa", "KONCOMpunch_fw" }, sp.Take(4));

        // Left held one tick before the press (locked on, so left is a sidestep): no PunchLeft from the sidestep start,
        // so it is served from Standing at once with a 6-frame blend.
        var target = new Vector2(0, 1);
        var (ld, lk, lp) = Solo(t => t == 2
            ? new CombatIntent(new MovementIntent(West, Face: target), Punch: true)
            : new CombatIntent(new MovementIntent(West, Face: target)));
        Run(ld, lk, lp, 3);
        Assert.Equal(new[] { "KONOKOss_lt_1stepa", "KONCOMpunch_lt" }, lp.Take(2));
        Assert.Equal(6, lk.Controller.BlendLength);

        var (bd, bk, bp) = Solo(t => t == 1 ? K(South) : CombatIntent.None);
        Run(bd, bk, bp, 2);
        Assert.Equal("KONCOMkick_bk", bp[0]);
    }

    [Fact]
    public void Crouch_moves_low_attacks_and_the_rising_attacks()
    {
        // Crouch held + punch while going down (CrouchStart): the low punch, then its recovery.
        var (ld, lk, lp) = Solo(t => t == 6 ? P(crouch: true) : Hold(crouch: true));
        Run(ld, lk, lp, 70);
        Assert.Contains("KONCOMpunch_lowa", lp);
        Assert.True(lp.IndexOf("KONCOMpunch_lowb") > lp.IndexOf("KONCOMpunch_lowa"));

        // Crouch pressed and kick 2 ticks later (R-CrouchTiming): the standing sweep, not a crouched kick.
        var (sd, sk, sp) = Solo(t => t == 3 ? K(crouch: true) : t >= 1 ? Hold(crouch: true) : CombatIntent.None);
        Run(sd, sk, sp, 5);
        Assert.Contains("KONCOMkick_low1", sp);

        // Fully crouched: the crouched low punch.
        var (cd, ck, cp) = Solo(t => t == 30 ? P(crouch: true) : Hold(crouch: true));
        Run(cd, ck, cp, 32);
        Assert.Equal("KONCOMcrouch_punch1", cp[^1]);

        // Crouch, release, punch while standing up: Rising Fury from CrouchStart.
        var (rd, rk, rp) = Solo(t => t <= 30 ? Hold(crouch: true) : t == 32 ? P() : CombatIntent.None);
        Run(rd, rk, rp, 34);
        Assert.Equal("KONCOMpunch_heavy", rp[^1]);
    }

    [Fact]
    public void Back_step_or_sidestep_then_forward_kick_is_the_Willow_or_Twister_kick()
    {
        var face = new Vector2(0, 1);
        var (d, k, played) = Solo(t => t <= 3
            ? new CombatIntent(new MovementIntent(South, Face: face))
            : t == 4 ? new CombatIntent(new MovementIntent(North, Face: face), Kick: true) : new CombatIntent(new MovementIntent(Vector2.Zero, Face: face)));
        Run(d, k, played, 20);
        Assert.Equal(new[] { "KONOKOrun_bk_1stepa", "KONCOMbk_fw_kick" }, played.Distinct().SkipWhile(n => n.StartsWith("KONOKOidle")).Take(2));
        Assert.Equal(15, StartOf(played, "KONCOMbk_fw_kick"));   // the press waits for the atomic first back step (14 frames)

        // Sidestep left, then forward + kick: the Twister kick from the first sidestep's to state.
        var (td, tk, tp) = Solo(t => t <= 3
            ? new CombatIntent(new MovementIntent(West, Face: face))
            : t == 4 ? new CombatIntent(new MovementIntent(North, Face: face), Kick: true) : new CombatIntent(new MovementIntent(Vector2.Zero, Face: face)));
        Run(td, tk, tp, 20);
        Assert.Equal(new[] { "KONOKOss_lt_1stepa", "KONCOMlt_fw_kick" }, tp.Distinct().SkipWhile(n => n.StartsWith("KONOKOidle")).Take(2));
    }

    [Fact]
    public void Running_and_air_attacks()
    {
        var (rd, rk, rp) = Solo(t => t == 60 ? P(North) : Hold(North));
        Run(rd, rk, rp, 61);
        Assert.Equal("KONOKOrun_punch", rp[^1]);

        var jump = new CombatIntent(new MovementIntent(North, Jump: true));
        var (ad, ak, ap) = Solo(t => t < 40 ? Hold(North) : t == 40 ? jump : t == 50 ? P() : Hold());
        Run(ad, ak, ap, 52);
        Assert.Equal("KONOKOjump_fw_punch", ap[^1]);
        Assert.False(ak.Controller.OnFloor);

        var (bd, bk, bp) = Solo(t => t < 40 ? Hold(North) : t == 40 ? jump : t == 50 ? P(South) : Hold());
        Run(bd, bk, bp, 52);
        Assert.Equal("KONOKOjump_bk_punch", bp[^1]);
    }

    [Fact]
    public void A_press_during_a_busy_animation_waits_for_it_and_a_press_with_no_attack_is_dropped()
    {
        // Pressed while the atomic run step plays out of a jump landing: served when it may be.
        var (d, k, played) = Solo(t => t == 1 ? K() : t == 3 ? P() : CombatIntent.None);
        Run(d, k, played, 40);
        Assert.Equal(31, StartOf(played, "KONCOMcomb_p"));   // the kick's 30 frames, then the jab (P after K: no combo)

        // Sidestepping right and punching has no animation in this set (no ss_rt_punch): dropped, nothing happens later.
        var face = new Vector2(0, 1);
        var (hd, hk, hp) = Solo(t => new CombatIntent(new MovementIntent(t < 60 ? East : Vector2.Zero, Face: face), Punch: t == 30));
        Run(hd, hk, hp, 90);
        Assert.Equal("KONOKOss_rt_rt", hp[29]);
        Assert.DoesNotContain(hp, n => n.Contains("punch"));
        Assert.Null(hk.Attacks.Pending);
    }

    [Fact]
    public void An_attack_starts_facing_the_soft_lock_target()
    {
        var d = new CombatDriver();
        var k = d.Add(Vector3.Zero, 0);
        var other = d.Add(new Vector3(20, 0, 0), 0, team: 1);   // to her left (+X), 90° off her facing
        d.Scripts[k.Id] = t => new CombatIntent(MovementIntent.None, Punch: t == 1, Target: other);
        d.Run(1);
        Assert.Equal("KONCOMcomb_p", k.Controller.Animation.ShortName);
        Assert.Equal(MathF.PI / 2, k.Facing, 4);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~AttackTests"`
Expected: the build FAILS with `error CS1061: 'Fighter' does not contain a definition for 'Attacks'`.

- [ ] **Step 3: Create `src/OniNextgen.Simulation/AttackInput.cs`**

Create `src/OniNextgen.Simulation/AttackInput.cs`:
```csharp
using OniNextgen.Formats.Templates;
using G = OniNextgen.Simulation.CharacterController.StateGroup;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Simulation;

/// <summary>A punch or kick press with the direction (relative to the facing) and crouch held when it was made.</summary>
public readonly record struct AttackPress(bool Kick, MoveDirection Direction, bool Crouch, int Tick);

/// <summary>Which attack type a press asks for (docs/formats/throws-and-inputs.md §3 and §4).</summary>
public static class AttackInput
{
    /// <summary>
    /// R-AttackInput: the type a press asks for in a lookup state, without combos or throws; null when no rule applies
    /// (the press is dropped, R-AttackHole). Start steps and walking ask like standing (R-DirFirst looks them up there).
    /// </summary>
    public static AnimationType? Basic(AnimationState state, AttackPress p)
    {
        T Pick(T punch, T kick) => p.Kick ? kick : punch;
        switch (CharacterController.Group(state))
        {
            case G.Standing or G.RunStart or G.BackStart or G.SideStart or G.Walking:
                if (p.Crouch) return Pick(T.PunchLow, T.KickLow);
                // Willow and Twister kicks: forward + kick out of the first back step or sidestep (§2.1).
                if (p.Kick && p.Direction == MoveDirection.Forward && state is S.RunBackStart or S.SidestepLeftStart or S.SidestepRightStart)
                    return T.KickForward;
                return p.Direction switch
                {
                    MoveDirection.Forward => Pick(T.PunchForward, T.KickForward),
                    MoveDirection.Back => Pick(T.PunchBack, T.KickBack),
                    MoveDirection.Left => Pick(T.PunchLeft, T.KickLeft),
                    MoveDirection.Right => Pick(T.PunchRight, T.KickRight),
                    _ => Pick(T.Punch, T.Kick),
                };
            case G.Crouched when state == S.CrouchStart:
                // Crouch held: the low attacks; crouch released while standing up: the heavy rising attacks.
                return p.Crouch ? Pick(T.PunchLow, T.KickLow) : Pick(T.Punch, T.Kick);
            case G.Crouched or G.CrouchMoving:
                return p.Direction == MoveDirection.Forward ? Pick(T.PunchForward, T.KickForward) : Pick(T.PunchLow, T.KickLow);
            case G.Running:
                return Pick(T.RunPunch, T.RunKick);
            case G.RunningBack:
                return Pick(T.RunBackPunch, T.RunBackKick);
            case G.Sidestepping:
                return state is S.SidestepLeftLeftDown or S.SidestepLeftRightDown
                    ? Pick(T.SidestepLeftPunch, T.SidestepLeftKick)
                    : Pick(T.SidestepRightPunch, T.SidestepRightKick);
            case G.Air:
                return p.Direction == MoveDirection.Back ? Pick(T.PunchBack, T.KickBack) : Pick(T.Punch, T.Kick);
            default:
                return null;
        }
    }

    /// <summary>
    /// R-ComboGrammar: the next combo type after <paramref name="last"/> for a press without a direction (Kick3Fw: with
    /// forward), or null when the press starts a new chain. Only standing combos exist.
    /// </summary>
    public static AnimationType? ComboStep(AnimationType last, AttackPress p) => (last, p.Kick, p.Direction) switch
    {
        (T.Punch, false, MoveDirection.None) => T.Punch2,
        (T.Punch2, false, MoveDirection.None) => T.Punch3,
        (T.Punch2, true, MoveDirection.None) => T.PPK,
        (T.Punch3, false, MoveDirection.None) => T.Punch4,
        (T.PPK, true, MoveDirection.None) => T.PPKK,
        (T.PPKK, true, MoveDirection.None) => T.PPKKK,
        (T.PPKKK, true, MoveDirection.None) => T.PPKKKK,
        (T.Kick, true, MoveDirection.None) => T.Kick2,
        (T.Kick2, true, MoveDirection.None) => T.Kick3,
        (T.Kick2, true, MoveDirection.Forward) => T.Kick3Fw,
        _ => null,
    };
}

/// <summary>
/// A fighter's attack input over time (throws-and-inputs.md §3–4): finds punch and kick presses, keeps them buffered,
/// follows the combo tree, applies the pauses after attacks, and starts the attack animations on the controller.
/// </summary>
public sealed class AttackControl
{
    private readonly Fighter _fighter;
    private bool _punchHeld, _kickHeld, _crouchHeld;
    private int _crouchPressTick = int.MinValue / 2;
    private int _waited;
    private MoveAnimation? _attack;
    private int _attackTransitions = -1, _attackStart;
    private int _pauseUntil;

    internal AttackControl(Fighter fighter) => _fighter = fighter;

    /// <summary>The press waiting to be served (R-Buffer), if any.</summary>
    public AttackPress? Pending { get; private set; }

    /// <summary>The attack type of the current chain while its animation plays or its pause lasts, else null.</summary>
    public AnimationType? LastAttack => InChain ? _attack!.Type : null;

    /// <summary>R-Pause: no new attack or movement until this tick (blocking still works).</summary>
    public bool Paused => _fighter.World.Tick < _pauseUntil;

    private CharacterController C => _fighter.Controller;
    private CombatSettings Settings => _fighter.World.Settings;
    private int Tick => _fighter.World.Tick;

    /// <summary>The chain's attack still plays, or its pause lasts (up to and including the tick it ends).</summary>
    private bool InChain => _attack is not null
                            && ((ReferenceEquals(C.Animation, _attack) && C.Transitions == _attackTransitions) || Tick <= _pauseUntil);

    /// <summary>Forgets the chain and any buffered press (the fighter was hit, thrown or died).</summary>
    public void Break()
    {
        Pending = null;
        _attack = null;
        _pauseUntil = 0;
    }

    /// <summary>Called once per tick before the controller moves: reads presses, ends attacks, serves the buffered press.</summary>
    internal void Update(CombatIntent intent, MovementIntent move)
    {
        ReadPresses(intent, move);
        EndAttack();
        Serve();
    }

    private void ReadPresses(CombatIntent intent, MovementIntent move)
    {
        bool punch = intent.Punch && !_punchHeld, kick = intent.Kick && !_kickHeld;
        bool crouchPress = move.Crouch && !_crouchHeld;
        _punchHeld = intent.Punch;
        _kickHeld = intent.Kick;
        _crouchHeld = move.Crouch;
        if (crouchPress && CharacterController.Group(C.State) == CharacterController.StateGroup.Standing) _crouchPressTick = Tick;
        if (!punch && !kick) return;
        Pending = new AttackPress(Kick: kick && !punch, MoveDirections.Of(move.Direction, C.Facing), move.Crouch, Tick);
        _waited = 0;
    }

    /// <summary>
    /// The attack just ended: a buffered combo press that is a direct link follows at once (R-ComboLink); otherwise the
    /// pause applies first (R-Pause).
    /// </summary>
    private void EndAttack()
    {
        if (_attack is null || !ReferenceEquals(C.Animation, _attack) || C.Transitions != _attackTransitions) return;
        if (C.Frame < C.Animation.FrameCount || Paused) return;
        if (Pending is { } p && Next(p) is { } next && IsLink(next)) return;   // served below without a pause
        int pause = _attack.HardPause + _attack.SoftPause;
        if (pause <= 0) return;
        _pauseUntil = Tick + pause;
        C.Hold(pause);
    }

    private void Serve()
    {
        if (Pending is not { } p || C.HoldTicks > 0 || !_fighter.Alive) return;   // held (pause, block, stagger): it waits
        if (Next(p) is not { } type)
        {
            Pending = null;   // R-AttackHole
            return;
        }
        var (from, blend) = (default(AnimationState?), default(int?));
        if (IsLink(type)) blend = Settings.LinkBlend;
        bool crouchTiming = p.Tick - _crouchPressTick <= Settings.CrouchTimingTicks && type is AnimationType.PunchLow or AnimationType.KickLow;
        if (crouchTiming) from = AnimationState.Standing;   // R-CrouchTiming: served as standing with crouch held
        var started = C.TryStart(type, from, blend: blend);
        if (started is null && from is null && UsesDirFirst(C.State) && C.Moves.Candidates(C.State, type, C.Varient).Count == 0
            && C.Moves.Candidates(AnimationState.Standing, type, C.Varient).Count > 0)
            started = C.TryStart(type, AnimationState.Standing, force: true, blend: Settings.DirFirstBlend);   // R-DirFirst
        if (started is null)
        {
            if (!C.CanInterrupt) return;   // busy in an atomic animation: the press waits for its end (R-ComboWindow)
            bool hole = C.Moves.Candidates(from ?? C.State, type, C.Varient).Count == 0;
            if (hole || ++_waited > Settings.InputBufferTicks) Pending = null;   // R-AttackHole, R-Buffer
            return;
        }
        Pending = null;
        _attack = started.Animation;
        _attackTransitions = C.Transitions;
        _attackStart = Tick;
        _pauseUntil = 0;
        // R-LockSnap: an attack starts facing the soft-lock target (not the side attacks or throws, which cannot turn).
        if (_fighter.Target is { } target && !started.Animation.Has(AnimationFlags.NoTurn) && !started.Animation.Has(AnimationFlags.ThrowSource))
        {
            var to = _fighter.Toward(target);
            if (to.LengthSquared() > 1e-6f) C.SetFacing(MathF.Atan2(to.X, to.Y));
        }
    }

    /// <summary>The type a press asks for now: the combo step when the press belongs to the chain (R-ComboWindow), else R-AttackInput.</summary>
    private AnimationType? Next(AttackPress p)
    {
        if (LastAttack is { } last && C.State == AnimationState.Standing && InWindow(p)
            && AttackInput.ComboStep(last, p) is { } step && C.Moves.Candidates(AnimationState.Standing, step, C.Varient).Count > 0)
            return step;
        return AttackInput.Basic(C.State, p);
    }

    /// <summary>R-ComboWindow: pressed from 8 ticks before the chain's attack started until its last frame.</summary>
    private bool InWindow(AttackPress p) =>
        p.Tick >= _attackStart - Settings.InputBufferTicks && p.Tick <= _attackStart + _attack!.FrameCount - 1;

    private bool IsLink(AnimationType type) =>
        LastAttack is not null && C.Moves.Candidates(C.State, type, C.Varient).Any(c => _attack!.DirectLinks.Contains(c.Animation.ShortName));

    private static bool UsesDirFirst(AnimationState state) =>
        CharacterController.Group(state) is CharacterController.StateGroup.RunStart or CharacterController.StateGroup.BackStart
            or CharacterController.StateGroup.SideStart or CharacterController.StateGroup.Walking;
}
```

- [ ] **Step 4: Change `src/OniNextgen.Simulation/CharacterController.cs`**

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
    private enum StateGroup
```
with:
```csharp
    /// <summary>What a lookup state means for the rules (movement and combat).</summary>
    public enum StateGroup
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
    private static StateGroup Group(AnimationState state) => state switch
```
with:
```csharp
    public static StateGroup Group(AnimationState state) => state switch
```

- [ ] **Step 5: Change `src/OniNextgen.Simulation/CombatWorld.cs`**

In `src/OniNextgen.Simulation/CombatWorld.cs`, replace:
```csharp
    public int SeparationPasses { get; init; } = 3;
```
with:
```csharp
    public int SeparationPasses { get; init; } = 3;

    /// <summary>R-Buffer: a punch or kick press waits this many free ticks to be served (busy ticks do not count).</summary>
    public int InputBufferTicks { get; init; } = 8;

    /// <summary>R-CrouchTiming: a press this soon after a crouch press from standing is served as standing with crouch held.</summary>
    public int CrouchTimingTicks { get; init; } = 4;

    /// <summary>R-ComboLink: blend length into a directly linked combo step.</summary>
    public int LinkBlend { get; init; } = 2;

    /// <summary>R-DirFirst: blend length when an attack replaces a first step or a walk step.</summary>
    public int DirFirstBlend { get; init; } = 6;
```

In `src/OniNextgen.Simulation/CombatWorld.cs`, replace:
```csharp
/// brains think (all of them, on the previous tick's world), fighters act (their controllers move them through the
/// level), then characters are pushed apart (vertical cylinders).
```
with:
```csharp
/// brains think (all of them, on the previous tick's world), fighters prepare (attack input starts attacks, so every
/// fighter's new animation starts before anyone moves), controllers move them through the level, then characters are
/// pushed apart (vertical cylinders).
```

In `src/OniNextgen.Simulation/CombatWorld.cs`, replace:
```csharp
        for (int i = 0; i < _fighters.Count; i++) _fighters[i].Act(intents[i]);
```
with:
```csharp
        for (int i = 0; i < _fighters.Count; i++) _fighters[i].Prepare(intents[i]);
        foreach (var f in _fighters) f.Move();
```

- [ ] **Step 6: Change `src/OniNextgen.Simulation/Fighter.cs`**

In `src/OniNextgen.Simulation/Fighter.cs`, replace:
```csharp
        Health = MaxHealth = health;
```
with:
```csharp
        Health = MaxHealth = health;
        Attacks = new AttackControl(this);
```

In `src/OniNextgen.Simulation/Fighter.cs`, replace:
```csharp
    public bool Alive => Health > 0;
```
with:
```csharp
    public bool Alive => Health > 0;

    /// <summary>Punch and kick presses, combos and pauses.</summary>
    public AttackControl Attacks { get; }
```

In `src/OniNextgen.Simulation/Fighter.cs`, replace:
```csharp
    /// <summary>The fighter's move this tick: its intent, facing its target when it has one.</summary>
    internal void Act(CombatIntent intent)
    {
        Intent = intent;
        Target = intent.Target is { } t && t != this && t.Alive ? t : null;
        var move = intent.Move;
        if (Target is { } target && move.Face is null) move = move with { Face = Toward(target) };
        Controller.Step(move, World.Level);
    }
```
with:
```csharp
    private MovementIntent _move;

    /// <summary>First phase of a tick: take the intent (facing the target when it has one) and serve attack input.</summary>
    internal void Prepare(CombatIntent intent)
    {
        Intent = intent;
        Target = intent.Target is { } t && t != this && t.Alive ? t : null;
        _move = intent.Move;
        if (Target is { } target && _move.Face is null) _move = _move with { Face = Toward(target) };
        Attacks.Update(intent, _move);
    }

    /// <summary>Second phase: the controller moves the fighter through the level.</summary>
    internal void Move() => Controller.Step(_move, World.Level);
```

- [ ] **Step 7: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~AttackTests"`
Expected: PASS: 12 passed.

- [ ] **Step 8: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 359 passed and 23 skipped without the data; 382 passed and none skipped with it; the game builds with 0 errors.

- [ ] **Step 9: Commit**

```bash
git add src/OniNextgen.Simulation/AttackInput.cs \
  src/OniNextgen.Simulation/CharacterController.cs \
  src/OniNextgen.Simulation/CombatWorld.cs \
  src/OniNextgen.Simulation/Fighter.cs \
  tests/OniNextgen.Formats.Tests/Simulation/AttackTests.cs
git commit -m "Add attack input and combos: direction moves, combo tree, pauses, buffer" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```


### Task 6: Hit detection (R-HitTest)

combat.md §3 (spec §7 item 1): during an attack part's active frames, the bounding spheres of the bones in its
mask touching any bone sphere of another living, vulnerable fighter is a hit. A sphere is the bone mesh's bounding-box
centre with the farthest vertex as radius, posed at the frame shown after the tick, scaled by the body size and placed
with the facing (`PosedHitShape`). One hit per target per animation, except that parts whose frames overlap hit once
each; invulnerable frames are skipped; simultaneous hits all apply (R-Trade). Hits deal damage (reactions come in Task
7). `StickHitShape` (test support) gives synthetic fighters a column of spheres and lines their attacking bones up to
the attack's reach on every frame, so only the active-frame rule decides when they hit. A real-data test checks the
survey's oracle: Konoko's jab hits a striker facing her at 12 units on a frame in 8–11 and misses at 23 or behind her.

**Files:**
- Create: `src/OniNextgen.Simulation/HitShapes.cs`, `src/OniNextgen.Simulation/HitTest.cs`
- Modify: `src/OniNextgen.Simulation/CombatWorld.cs`, `src/OniNextgen.Simulation/Fighter.cs`
- Test (create): `tests/OniNextgen.Formats.Tests/Support/StickHitShape.cs`, `tests/OniNextgen.Formats.Tests/Simulation/HitTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Support/CombatDriver.cs`, `tests/OniNextgen.Formats.Tests/RealDataTests/CombatRealDataTests.cs`

**Interfaces:**
- Consumes: Tasks 1–5: `MoveAnimation.Attacks/IsInvulnerableAt/Has`, `CharacterController.PoseFrame/Invulnerable/Transitions`,
  `CharacterPoser.Sample`, `Pose.World(Body)`, `Body.Parts[i].Mesh.Positions`, `CombatClass.Character.Body/BodyScale`, `Fighter.Team`.
- Produces:
  - `readonly record struct Sphere(Vector3 Center, float Radius)` with `bool Touches(Sphere other)`.
  - `interface IHitShape { void Spheres(CharacterController controller, Span<Sphere> world); }`;
    `sealed class PosedHitShape(Body body, float scale) : IHitShape` with `IReadOnlyList<Sphere> Local`.
  - `enum HitOutcome { Hit, Blocked }` (Task 9 adds `Thrown`); `sealed record HitEvent(int Tick, Fighter Attacker, Fighter Victim,
    MoveAnimation Attack, TramAttack Part, int Frame, HitOutcome Outcome, int Damage, AnimationType? Reaction)`.
  - `sealed class HitTest` with `Find(IReadOnlyList<Fighter> fighters)`.
  - `FighterSetup.Shape` (`required IHitShape`); `FighterSetup.From` uses `PosedHitShape`; `Fighter.Shape`, `Fighter.LastHit`;
    `CombatWorld.Hits` (the last tick's `HitEvent`s).
  - Test support: `StickHitShape.Instance`; `CombatDriver.Konoko` uses it.

- [ ] **Step 1: Write the failing tests**

In `tests/OniNextgen.Formats.Tests/Support/CombatDriver.cs`, replace:
```csharp
    public static readonly FighterSetup Konoko = new() { Name = "konoko", Moves = CombatAnimations.Konoko() };
```
with:
```csharp
    public static readonly FighterSetup Konoko = new() { Name = "konoko", Moves = CombatAnimations.Konoko(), Shape = StickHitShape.Instance };
```

Create `tests/OniNextgen.Formats.Tests/Support/StickHitShape.cs`:
```csharp
using System.Numerics;

using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// Bone spheres for synthetic fighters, whose animations have no bone tracks: a column of 19 spheres of radius 1.5 from
/// the feet up to the capsule's top. While an animation with attack parts plays, the bones of its parts stand in a line
/// from 2 units ahead to <see cref="MoveAnimation.MaxReach"/> ahead (at height 9, or 3 for Low parts) on every frame, so
/// only the active-frame rule decides when they hit, and anything up to reach + 3 units ahead is touched.
/// </summary>
public sealed class StickHitShape : IHitShape
{
    public const float Radius = 1.5f;
    public static readonly StickHitShape Instance = new();

    public void Spheres(CharacterController c, Span<Sphere> world)
    {
        var a = c.Animation;
        var attacking = BoneMask.None;
        bool low = false;
        foreach (var part in a.Attacks)
        {
            attacking |= part.Bones;
            low |= (part.Flags & AttackFlags.Low) != 0;
        }
        float top = MathF.Max(c.Shape.Top - Radius, Radius);
        var forward = new Vector3(MathF.Sin(c.Facing), 0, MathF.Cos(c.Facing));
        int count = BitOperations.PopCount((uint)attacking), k = 0;
        for (int i = 0; i < Bones.Count; i++)
        {
            if (attacking.Contains(i))
            {
                float along = count == 1 ? a.MaxReach : 2 + (a.MaxReach - 2) * k++ / (count - 1);
                world[i] = new Sphere(c.Position + forward * along + new Vector3(0, low ? 3 : 9, 0), Radius);
            }
            else
            {
                world[i] = new Sphere(c.Position + new Vector3(0, Radius + (top - Radius) * i / (Bones.Count - 1), 0), Radius);
            }
        }
    }
}
```

In `tests/OniNextgen.Formats.Tests/RealDataTests/CombatRealDataTests.cs`, replace:
```csharp
using OniNextgen.Formats.Container;
```
with:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;
```

In `tests/OniNextgen.Formats.Tests/RealDataTests/CombatRealDataTests.cs`, replace:
```csharp
            Assert.True(seen.Count > 100, $"{set}: only {seen.Count} classes placed");
        }
    }
}
```
with:
```csharp
            Assert.True(seen.Count > 100, $"{set}: only {seen.Count} classes placed");
        }
    }

    /// <summary>Konoko and a striker from AE level 1, loaded once for the duel oracles.</summary>
    private static readonly Lazy<(CombatClass Konoko, CombatClass Striker)> Level1 = new(() =>
    {
        using var data = GameData.Open(RealData.DataSets().First().Folder);
        var classes = CombatClassLoader.LoadPlaced(data, 1);
        return (classes.First(c => c.Name == "konoko_generic"), classes.First(c => c.Name == "striker_easy_1"));
    });

    /// <summary>Konoko at the origin facing +Z, a striker <paramref name="distance"/> ahead (negative: behind) facing her.</summary>
    private static (CombatWorld World, Fighter Konoko, Fighter Striker) Duel(float distance, float strikerFacing = MathF.PI)
    {
        var world = new CombatWorld(BoxCollisionWorld.Flat());
        var konoko = world.Spawn(FighterSetup.From(Level1.Value.Konoko), Vector3.Zero, 0, IdleBrain.Instance, team: 0);
        var striker = world.Spawn(FighterSetup.From(Level1.Value.Striker), new Vector3(0, 0, distance), strikerFacing, IdleBrain.Instance, team: 1);
        return (world, konoko, striker);
    }

    private static List<HitEvent> Jab(CombatWorld world, Fighter konoko, int ticks = 30)
    {
        konoko.Brain = new DelegateBrain((w, _) => new CombatIntent(MovementIntent.None, Punch: w.Tick == 1));
        var hits = new List<HitEvent>();
        for (int i = 0; i < ticks; i++)
        {
            world.Step();
            hits.AddRange(world.Hits);
        }
        return hits;
    }

    [RealDataFact(RealData.AeVar)]
    public void Konokos_jab_reaches_a_striker_where_the_survey_says()
    {
        var (near, konoko, striker) = Duel(12);
        var hit = Assert.Single(Jab(near, konoko));
        Assert.Equal("KONCOMcomb_p", hit.Attack.ShortName);
        Assert.InRange(hit.Frame, 8, 11);
        Assert.Equal(4, hit.Damage);
        Assert.Equal(36, striker.Health);

        var (far, k2, s2) = Duel(23);
        Assert.Empty(Jab(far, k2));
        var (behind, k3, s3) = Duel(-12, strikerFacing: 0);
        Assert.Empty(Jab(behind, k3));
        Assert.Equal((40, 40), (s2.Health, s3.Health));
    }
}
```

Create `tests/OniNextgen.Formats.Tests/Simulation/HitTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-HitTest (combat.md §3) with the stick bodies of <see cref="StickHitShape"/>.</summary>
public class HitTests
{
    private static List<HitEvent> Collect(CombatDriver d, int ticks)
    {
        var hits = new List<HitEvent>();
        d.Run(ticks, w => hits.AddRange(w.Hits));
        return hits;
    }

    [Fact]
    public void A_jab_hits_once_on_its_first_active_frame_within_reach_for_its_damage()
    {
        var (d, a, b) = CombatDriver.Duel(12);
        d.Press(a, punch: true);
        var hit = Assert.Single(Collect(d, 40));
        Assert.Equal((a, b, 8, 4, HitOutcome.Hit), (hit.Attacker, hit.Victim, hit.Frame, hit.Damage, hit.Outcome));
        Assert.Equal(8, hit.Tick);                      // started on tick 1, frame 8 is shown after tick 8
        Assert.Equal("KONCOMcomb_p", hit.Attack.ShortName);
        Assert.Equal(196, b.Health);
        Assert.Same(hit, a.LastHit);
        Assert.Same(hit, b.LastHit);
    }

    [Fact]
    public void Out_of_reach_or_behind_nothing_is_hit()
    {
        var (far, a, b) = CombatDriver.Duel(23);
        far.Press(a, punch: true);
        Assert.Empty(Collect(far, 40));

        var (behind, c, e) = CombatDriver.Duel(-12);
        behind.Press(c, punch: true);
        Assert.Empty(Collect(behind, 40));
        Assert.Equal(200, e.Health);
    }

    [Fact]
    public void Two_parts_hit_twice_only_when_their_frames_overlap()
    {
        var twin = CombatAnimations.Anim("twin", T.Special1, S.Standing, S.Standing, 30, reach: 13,
            attacks: new[] { CombatAnimations.Part(5, 10, 3, T.HitBody), CombatAnimations.Part(8, 12, 3, T.HitBody) });
        var setup = new FighterSetup
        {
            Name = "twin", Moves = new MovementSet(MoveAnimations.KonokoAnimations().Concat(CombatAnimations.KonokoCombat()).Append(twin)),
            Shape = StickHitShape.Instance,
        };
        var d = new CombatDriver();
        var a = d.Add(Vector3.Zero, 0, setup: setup);
        var b = d.Add(new Vector3(0, 0, 12), MathF.PI, team: 1);
        a.Controller.TryStart(T.Special1, force: true);
        Assert.Equal(2, Collect(d, 30).Count);
        Assert.Equal(194, b.Health);

        // Rising Fury's two parts (5–15, 36–48) do not overlap: one hit per animation.
        var (h, k, v) = CombatDriver.Duel(24);
        k.Controller.TryStart(T.Punch, S.CrouchStart, force: true);
        var hit = Assert.Single(Collect(h, 80));
        Assert.Equal(5, hit.Part.Start);
    }

    [Fact]
    public void Invulnerable_victims_and_teammates_are_not_hit()
    {
        var (d, a, b) = CombatDriver.Duel(12);
        b.Controller.TryStart(T.KnockdownHead, force: true);   // Konoko's knockdowns are invulnerable
        d.Press(a, punch: true);
        Assert.Empty(Collect(d, 20));

        var mates = new CombatDriver();
        var x = mates.Add(Vector3.Zero, 0, team: 2);
        var y = mates.Add(new Vector3(0, 0, 12), MathF.PI, team: 2);
        mates.Press(x, punch: true);
        Assert.Empty(Collect(mates, 30));
        Assert.Equal(200, y.Health);
    }

    [Fact]
    public void Simultaneous_hits_all_apply()
    {
        var (d, a, b) = CombatDriver.Duel(12);
        d.Press(a, punch: true).Press(b, punch: true);
        var hits = Collect(d, 30);
        Assert.Equal(2, hits.Count);
        Assert.All(hits, h => Assert.Equal(8, h.Tick));
        Assert.Equal((196, 196), (a.Health, b.Health));
    }

    [Fact]
    public void Posed_spheres_are_bone_bounds_moved_by_the_pose_the_body_size_and_the_facing()
    {
        var mesh = new PartMesh(new[] { new Vector3(0, -0.5f, -0.5f), new Vector3(1, 0.5f, 0.5f) },
            new Vector3[2], new Vector2[2], Array.Empty<int>());
        var body = new Body("stick", Enumerable.Range(0, 19)
            .Select(i => new BodyPart(i, $"part{i}", CharacterPayloads.StandardParents[i], CharacterPayloads.StandardOffsets[i], mesh)).ToList());
        var shape = new PosedHitShape(body, 2);
        Assert.Equal(new Vector3(0.5f, 0, 0), shape.Local[0].Center);
        Assert.Equal(MathF.Sqrt(0.75f), shape.Local[0].Radius, 5);

        var c = new CharacterController(MoveAnimations.Konoko(), new Vector3(10, 0, 0), MathF.PI / 2);   // rest pose, pelvis 9.32 high
        var spheres = new Sphere[19];
        shape.Spheres(c, spheres);
        // The pelvis sphere: centre (0.5, 9.32, 0) in the character frame, doubled, turned 90° left: +X goes to −Z.
        Assert.True(Vector3.Distance(new Vector3(10, 18.64f, -1), spheres[0].Center) < 1e-3f, $"{spheres[0].Center}");
        Assert.Equal(2 * MathF.Sqrt(0.75f), spheres[0].Radius, 4);
        // The mid part hangs 2 units along the pelvis's +X: centre (2.5, 9.32, 0) → (10, 18.64, −5).
        Assert.True(Vector3.Distance(new Vector3(10, 18.64f, -5), spheres[7].Center) < 1e-3f, $"{spheres[7].Center}");
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~CombatRealDataTests|FullyQualifiedName~HitTests"`
Expected: the build FAILS with `error CS0246: The type or namespace name 'HitEvent' could not be found` (and
`'Sphere'`, `'IHitShape'`).

- [ ] **Step 3: Change `src/OniNextgen.Simulation/CombatWorld.cs`**

In `src/OniNextgen.Simulation/CombatWorld.cs`, replace:
```csharp
using System.Numerics;
```
with:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
```

In `src/OniNextgen.Simulation/CombatWorld.cs`, replace:
```csharp
/// pushed apart (vertical cylinders).
```
with:
```csharp
/// pushed apart (vertical cylinders), and attacks land (R-HitTest).
```

In `src/OniNextgen.Simulation/CombatWorld.cs`, replace:
```csharp
    private readonly List<Fighter> _fighters = new();
```
with:
```csharp
    private readonly List<Fighter> _fighters = new();
    private readonly HitTest _hitTest = new();
    private readonly List<HitEvent> _hits = new();
```

In `src/OniNextgen.Simulation/CombatWorld.cs`, replace:
```csharp
    public int Tick { get; private set; }
```
with:
```csharp
    public int Tick { get; private set; }

    /// <summary>The hits of the last tick.</summary>
    public IReadOnlyList<HitEvent> Hits => _hits;
```

In `src/OniNextgen.Simulation/CombatWorld.cs`, replace:
```csharp
        Separate();
    }
```
with:
```csharp
        Separate();
        _hits.Clear();
        foreach (var (attacker, victim, attack, part, frame) in _hitTest.Find(_fighters)) Apply(attacker, victim, attack, part, frame);
    }

    /// <summary>A landed part: damage (simultaneous hits all apply, R-Trade).</summary>
    private void Apply(Fighter attacker, Fighter victim, MoveAnimation attack, TramAttack part, int frame)
    {
        int damage = Math.Min(part.Damage, victim.Health);
        victim.Health -= damage;
        var hit = new HitEvent(Tick, attacker, victim, attack, part, frame, HitOutcome.Hit, damage, null);
        attacker.LastHit = victim.LastHit = hit;
        _hits.Add(hit);
    }
```

- [ ] **Step 4: Change `src/OniNextgen.Simulation/Fighter.cs`**

In `src/OniNextgen.Simulation/Fighter.cs`, replace:
```csharp
    public static FighterSetup From(CombatClass c) => new() { Name = c.Name, Moves = c.Moves, Stats = c.Stats, Settings = c.Settings };
```
with:
```csharp
    /// <summary>The bone spheres the hit test uses (R-HitTest).</summary>
    public required IHitShape Shape { get; init; }

    public static FighterSetup From(CombatClass c) => new()
    {
        Name = c.Name, Moves = c.Moves, Stats = c.Stats, Settings = c.Settings,
        Shape = new PosedHitShape(c.Character.Body, c.Character.BodyScale),
    };
```

In `src/OniNextgen.Simulation/Fighter.cs`, replace:
```csharp
    public MovementSet Moves => Controller.Moves;
```
with:
```csharp
    public MovementSet Moves => Controller.Moves;
    public IHitShape Shape => Setup.Shape;
```

In `src/OniNextgen.Simulation/Fighter.cs`, replace:
```csharp
    public AttackControl Attacks { get; }
```
with:
```csharp
    public AttackControl Attacks { get; }

    /// <summary>The last hit this fighter dealt or took, for the overlay and the hit flash.</summary>
    public HitEvent? LastHit { get; internal set; }
```

- [ ] **Step 5: Create `src/OniNextgen.Simulation/HitShapes.cs`**

Create `src/OniNextgen.Simulation/HitShapes.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

public readonly record struct Sphere(Vector3 Center, float Radius)
{
    public bool Touches(Sphere other) => Vector3.DistanceSquared(Center, other.Center) <= (Radius + other.Radius) * (Radius + other.Radius);
}

/// <summary>Where a fighter's 19 bones are, as spheres in the world, for the hit test (combat.md §3, R-HitTest).</summary>
public interface IHitShape
{
    /// <summary>Fills <paramref name="world"/> (19 entries, bone order) for the controller's current animation frame and place.</summary>
    void Spheres(CharacterController controller, Span<Sphere> world);
}

/// <summary>
/// R-HitTest: one sphere per bone, centred on the bone mesh's bounding box with the farthest vertex as radius, posed at
/// the current animation frame (no transition blend: the hit test sees the animation's own frame), scaled by the body
/// size and placed at the feet with the facing.
/// </summary>
public sealed class PosedHitShape : IHitShape
{
    private readonly Body _body;
    private readonly Sphere[] _local;
    private readonly float _scale;

    public PosedHitShape(Body body, float scale)
    {
        _body = body;
        _scale = scale;
        _local = body.Parts.Select(p => Bound(p.Mesh.Positions)).ToArray();
    }

    /// <summary>The bone spheres in each part's own frame (unscaled).</summary>
    public IReadOnlyList<Sphere> Local => _local;

    public void Spheres(CharacterController controller, Span<Sphere> world)
    {
        var pose = CharacterPoser.Sample(controller.Animation, controller.PoseFrame);
        var bones = pose.World(_body);
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, controller.Facing);
        for (int i = 0; i < Bones.Count; i++)
        {
            var centre = bones[i].Apply(_local[i].Center) * _scale;
            world[i] = new Sphere(controller.Position + Vector3.Transform(centre, turn), _local[i].Radius * _scale);
        }
    }

    private static Sphere Bound(Vector3[] points)
    {
        if (points.Length == 0) return new Sphere(Vector3.Zero, 0);
        var min = points.Aggregate(Vector3.Min);
        var max = points.Aggregate(Vector3.Max);
        var centre = (min + max) / 2;
        return new Sphere(centre, points.Max(p => Vector3.Distance(p, centre)));
    }
}
```

- [ ] **Step 6: Create `src/OniNextgen.Simulation/HitTest.cs`**

Create `src/OniNextgen.Simulation/HitTest.cs`:
```csharp
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>What happened to a hit (combat.md §4–5).</summary>
public enum HitOutcome { Hit, Blocked }

/// <summary>One landed attack part: who, with what, on which frame, and what it did.</summary>
public sealed record HitEvent(int Tick, Fighter Attacker, Fighter Victim, MoveAnimation Attack, TramAttack Part, int Frame,
    HitOutcome Outcome, int Damage, AnimationType? Reaction);

/// <summary>
/// R-HitTest (combat.md §3): during an attack part's active frames, the spheres of the bones in its mask touching any
/// bone sphere of another living, vulnerable fighter is a hit. One hit per target per animation, except that parts whose
/// frame ranges overlap may each hit once. Normal attacks hit only other teams; a thrown body hits anyone (§8).
/// </summary>
public sealed class HitTest
{
    private readonly Dictionary<Fighter, (int Transitions, HashSet<(int Victim, int Part)> Done)> _done = new();
    private readonly Sphere[] _attacker = new Sphere[Bones.Count];
    private readonly Sphere[] _victim = new Sphere[Bones.Count];

    /// <summary>The hits of this tick, in fighter order (attacker, then victim, then part).</summary>
    public List<(Fighter Attacker, Fighter Victim, MoveAnimation Attack, TramAttack Part, int Frame)> Find(IReadOnlyList<Fighter> fighters)
    {
        var hits = new List<(Fighter, Fighter, MoveAnimation, TramAttack, int)>();
        foreach (var attacker in fighters)
        {
            var c = attacker.Controller;
            var animation = c.Animation;
            if (!attacker.Alive || !animation.IsAttack) continue;
            int frame = c.PoseFrame;
            if (!_done.TryGetValue(attacker, out var record) || record.Transitions != c.Transitions)
                _done[attacker] = record = (c.Transitions, new HashSet<(int, int)>());
            bool computed = false;
            for (int p = 0; p < animation.Attacks.Count; p++)
            {
                var part = animation.Attacks[p];
                if (frame < part.Start || frame > part.End) continue;
                int key = OverlapsAnother(animation, p) ? p : -1;
                bool thrown = animation.Has(AnimationFlags.ThrowTarget);
                foreach (var victim in fighters)
                {
                    if (victim == attacker || !victim.Alive || victim.Controller.Invulnerable) continue;
                    if (!thrown && victim.Team == attacker.Team) continue;
                    if (record.Done.Contains((victim.Id, key))) continue;
                    if (!computed)
                    {
                        attacker.Shape.Spheres(c, _attacker);
                        computed = true;
                    }
                    victim.Shape.Spheres(victim.Controller, _victim);
                    if (!Touches(part.Bones)) continue;
                    record.Done.Add((victim.Id, key));
                    hits.Add((attacker, victim, animation, part, frame));
                }
            }
        }
        return hits;
    }

    private bool Touches(BoneMask bones)
    {
        for (int a = 0; a < Bones.Count; a++)
        {
            if (!bones.Contains(a)) continue;
            for (int v = 0; v < Bones.Count; v++)
                if (_attacker[a].Touches(_victim[v])) return true;
        }
        return false;
    }

    /// <summary>Whether part <paramref name="p"/>'s frame range overlaps another part's (then each part hits on its own).</summary>
    private static bool OverlapsAnother(MoveAnimation animation, int p)
    {
        var a = animation.Attacks[p];
        for (int q = 0; q < animation.Attacks.Count; q++)
            if (q != p && animation.Attacks[q].Start <= a.End && a.Start <= animation.Attacks[q].End) return true;
        return false;
    }
}
```

- [ ] **Step 7: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~CombatRealDataTests|FullyQualifiedName~HitTests"`
Expected: PASS: 6 passed, 2 skipped (the 2 real-data tests are skipped here).

- [ ] **Step 8: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 365 passed and 24 skipped without the data; 389 passed and none skipped with it; the game builds with 0 errors.

- [ ] **Step 9: Run the real-data tests**

Run: `dotnet test --filter "FullyQualifiedName~CombatRealDataTests"`
Expected: PASS, 2 tests: the jab oracle (`KONCOMcomb_p`, frame 8–11, 4 damage, the striker at 36 of 40; nothing at 23
units or from behind).

- [ ] **Step 10: Commit**

```bash
git add src/OniNextgen.Simulation/CombatWorld.cs \
  src/OniNextgen.Simulation/Fighter.cs \
  src/OniNextgen.Simulation/HitShapes.cs \
  src/OniNextgen.Simulation/HitTest.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/CombatRealDataTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/HitTests.cs \
  tests/OniNextgen.Formats.Tests/Support/CombatDriver.cs \
  tests/OniNextgen.Formats.Tests/Support/StickHitShape.cs
git commit -m "Add the hit test: posed bone spheres during active frames" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```


### Task 7: Reactions, knockback, get-ups, health and death

combat.md §4 and §7 (spec §7 items 3–4): an unblocked hit removes health, pushes the victim 0.4 × damage units
away over 8 ticks (R-Knockback), puts both fighters in combat mode for the class's fight-mode time, and forces the
reaction for the stance it found her in (R-React, R-ForceReaction): the Hit type (its Behind variant when the attacker
stands more than 90° off her facing, R-Behind) with hit stun for the hit length (R-HitStun), a stagger for
max(30, length) when the length exceeds 20 (R-Stagger), the knockdown (Behind variant), the crouch hit, the fallen hit;
in the air only damage, and a knockdown turns the landing into one (R-AirHit, R-AirKD); knockdown-resistant classes
take the light hit (R-KDResist). At zero health she dies (R-Death): the knockdown of the hit's zone (or the fallen hit,
or the dead landing), then she stays down and loses character collision. Lying down, a direction gets up that way and
a press gets up attacking (throws-and-inputs.md §2.5).

**Files:**
- Create: `src/OniNextgen.Simulation/Reactions.cs`
- Modify: `src/OniNextgen.Simulation/AttackInput.cs`, `src/OniNextgen.Simulation/CharacterController.cs`, `src/OniNextgen.Simulation/CombatWorld.cs`, `src/OniNextgen.Simulation/Fighter.cs`
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/ReactionTests.cs`

**Interfaces:**
- Consumes: Tasks 1–6: `CharacterController.TryStart/Hold/ReleaseAtomicAt/LandAs/Push/InCombat`, `CombatStats.FightModeTicks/
  KnockdownResistant`, `HitTest`, `HitEvent`, `AttackControl.Break`, `CombatAnimations` reactions and get-ups.
- Produces:
  - `enum Stance { Standing, Crouching, Fallen, Airborne, Thrown }`.
  - `static class Reactions`: `const float BehindAngle = 90`, `const int StaggerHitLength = 20`, `const int MinimumStagger = 30`,
    `Stance StanceOf(CharacterController c)`, `bool FromBehind(Fighter victim, Fighter attacker)`, `bool IsKnockdown(AnimationType)`,
    `AnimationType Light(AnimationType)`, `AnimationType Heavy(AnimationType)`, `AnimationType Behind(AnimationType)`,
    `IEnumerable<AnimationType> Candidates(AnimationType type, bool behind)`.
  - `Fighter`: `bool InCombat`, `internal (int Damage, AnimationType? Reaction) TakeHit(Fighter attacker, TramAttack part)`,
    `internal void EnterCombat()`, `internal void Knock(Fighter from, float distance)`.
  - `CharacterController.StateGroup.Fallen`; lying down, movement input gets up (`GetUp`); `AttackInput.Basic` maps presses
    in the fallen states to Punch, Kick and GetupKickBack.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/ReactionTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Reactions, knockback, get-ups, health and death (combat.md §4, §7 and the §9 oracles).</summary>
public class ReactionTests
{
    /// <summary>Konoko attacks with <paramref name="type"/> (forced from <paramref name="from"/>) and returns the first hit.</summary>
    private static HitEvent Attack(CombatDriver d, Fighter attacker, T type, S from = S.Standing, int ticks = 80)
    {
        attacker.Controller.TryStart(type, from, force: true);
        return FirstHit(d, ticks) ?? throw new Xunit.Sdk.XunitException($"{type} did not hit");
    }

    private static HitEvent? FirstHit(CombatDriver d, int ticks)
    {
        HitEvent? first = null;
        d.Run(ticks, w => first ??= w.Hits.FirstOrDefault());
        return first;
    }

    /// <summary>A jab that reaches 80 units (type Special1, every bone in a line), so a retreating victim stays in reach.</summary>
    private static readonly FighterSetup LongArm = new()
    {
        Name = "long arm", Shape = StickHitShape.Instance,
        Moves = new MovementSet(CombatAnimations.Konoko().Animations.Append(CombatAnimations.Anim("long_jab", T.Special1, S.Standing,
            S.Standing, 16, reach: 80, attacks: new[] { CombatAnimations.Part(8, 11, 4, T.HitHead, hitLength: 2, bones: Formats.Templates.BoneMask.All) }))),
    };

    [Fact]
    public void A_jab_gives_the_head_hit_with_two_ticks_of_hit_stun()
    {
        var (d, a, b) = CombatDriver.Duel(12);
        a.Controller.TryStart(T.Punch, force: true);
        d.Run(8);
        var hit = Assert.Single(d.World.Hits);
        Assert.Equal(T.HitHead, hit.Reaction);
        Assert.Equal("KONCOMhit_head1", b.Controller.Animation.ShortName);
        d.Hold(b, new CombatIntent(Move(South)));
        d.Run(2);
        Assert.Equal("KONCOMhit_head1", b.Controller.Animation.ShortName);   // stunned for the hit length (2)
        d.Run(1);
        Assert.Equal("KONOKOrun1stepa", b.Controller.Animation.ShortName);   // then a move may interrupt the hit
        Assert.True(b.InCombat && a.InCombat);
    }

    [Fact]
    public void A_knockdown_lays_her_down_on_her_back_and_she_lies_until_she_gets_up()
    {
        var (d, a, b) = CombatDriver.Duel(12);
        var hit = Attack(d, a, T.Punch3, ticks: 120);
        Assert.Equal(T.KnockdownHead, hit.Reaction);
        Assert.Equal(S.FallenBack, b.Controller.State);
        Assert.Equal("KONCOMfallen_back", b.Controller.Animation.ShortName);
        Assert.Equal(Stance.Fallen, Reactions.StanceOf(b.Controller));

        d.Hold(b, new CombatIntent(Move(new Vector2(0, -1))));   // b faces −Z: forward
        d.Run(1);
        Assert.Equal("KONCOMgetup_fw", b.Controller.Animation.ShortName);
        Assert.True(b.Controller.Invulnerable);
        d.Hold(b, CombatIntent.None);
        d.Run(60);
        Assert.Equal(S.Standing, b.Controller.State);
    }

    [Fact]
    public void From_behind_the_behind_reactions_play_and_knockdowns_end_on_the_front()
    {
        var (d, a, b) = CombatDriver.Duel(12, bFacing: 0);   // b faces away from a
        Assert.Equal(T.KnockdownHeadBehind, Attack(d, a, T.Punch3, ticks: 140).Reaction);
        Assert.Equal(S.FallenFront, b.Controller.State);

        var (e, x, y) = CombatDriver.Duel(12, bFacing: 0);
        Assert.Equal(T.HitHeadBehind, Attack(e, x, T.Punch).Reaction);
    }

    [Fact]
    public void A_long_light_hit_staggers_for_its_hit_length_and_a_short_one_is_cut_at_30()
    {
        var (d, a, b) = CombatDriver.Duel(12);
        var hit = Attack(d, a, T.KickForward, ticks: 30);   // kick_fw: HitHead, hit length 61
        Assert.Equal(T.Stagger, hit.Reaction);
        int start = hit.Tick;
        d.Hold(b, new CombatIntent(Move(South)));
        d.Run(start + 60 - d.World.Tick);
        Assert.Equal("KONCOMstagger1", b.Controller.Animation.ShortName);   // locked for 61 ticks
        d.Run(2);
        Assert.Equal("KONOKOrun1stepa", b.Controller.Animation.ShortName);

        var (e, x, y) = CombatDriver.Duel(12);
        var low = Attack(e, x, T.KickLow, ticks: 40);       // kick_low1: HitFoot, 21 → 30 ticks
        Assert.Equal(T.Stagger, low.Reaction);
        e.Run(low.Tick + 29 - e.World.Tick);
        Assert.Equal("KONCOMstagger1", y.Controller.Animation.ShortName);
        e.Run(1);
        Assert.NotEqual("KONCOMstagger1", y.Controller.Animation.ShortName);   // cut at 30, the animation lasts 60
        Assert.Equal(S.Standing, y.Controller.State);
    }

    [Fact]
    public void Crouching_victims_get_the_crouch_hit_and_lying_victims_the_fallen_hit()
    {
        var (d, a, b) = CombatDriver.Duel(12);
        d.Hold(b, new CombatIntent(new MovementIntent(Vector2.Zero, Crouch: true)));
        d.Run(20);
        Assert.Equal(T.HitCrouch, Attack(d, a, T.Punch).Reaction);

        var (e, x, y) = CombatDriver.Duel(12);
        y.Controller.TryStart(T.KnockdownFoot, force: true);   // slides back only 3.6 units, so the jab still reaches
        e.Run(55);
        Assert.Equal("KONCOMfallen_back", y.Controller.Animation.ShortName);
        Assert.Equal(T.HitFallen, Attack(e, x, T.Punch).Reaction);
        Assert.Equal(S.FallenBack, y.Controller.State);
    }

    [Fact]
    public void Knockback_pushes_the_victim_0_4_times_the_damage_over_8_ticks()
    {
        // A victim with no reaction animations, so nothing but the knockback moves her.
        var plain = new FighterSetup { Name = "plain", Moves = MoveAnimations.Konoko(), Shape = StickHitShape.Instance };
        var (d, a, b) = CombatDriver.Duel(12, b: plain);
        a.Controller.TryStart(T.Punch3, force: true);
        var before = b.Position;
        var positions = new List<float>();
        HitEvent? hit = null;
        d.Run(30, w =>
        {
            hit ??= w.Hits.FirstOrDefault();
            positions.Add(b.Position.Z);
        });
        Assert.NotNull(hit);
        Assert.Null(hit.Reaction);
        Assert.Equal(before.Z + 0.4f * 10, b.Position.Z, 3);                 // comb_p_p_p: 10 damage → 4 units
        int first = positions.FindIndex(z => z > before.Z + 1e-4f);
        Assert.Equal(before.Z + 4, positions[first + 7], 3);                  // all of it in 8 ticks
        Assert.True(positions[first] - before.Z > positions[first + 7] - positions[first + 6], "it slows down");
    }

    [Fact]
    public void Ten_four_point_hits_kill_a_forty_point_fighter_and_the_dead_stay_down()
    {
        var d = new CombatDriver();
        var a = d.Add(Vector3.Zero, 0, setup: LongArm);
        var striker = d.Add(new Vector3(0, 0, 12), MathF.PI, team: 1, health: 40);
        for (int i = 1; i <= 10; i++)
        {
            Assert.True(striker.Alive, $"dead before jab {i}");
            Attack(d, a, T.Special1, ticks: 40);
            Assert.Equal(40 - 4 * i, striker.Health);
        }
        Assert.False(striker.Alive);
        Assert.Equal(T.KnockdownHead, striker.LastHit!.Reaction);   // R-Death: the head hit's knockdown
        d.Hold(striker, new CombatIntent(Move(North), Punch: true));
        d.Run(600);
        Assert.Contains(striker.Controller.State, new[] { S.FallenBack, S.FallenFront });
        Assert.Equal("KONCOMfallen_back", striker.Controller.Animation.ShortName);

        // The dead ignore hits and do not block the living.
        a.Controller.TryStart(T.Special1, force: true);
        Assert.Null(FirstHit(d, 30));
        Assert.False(striker.Collides);
    }

    [Fact]
    public void Two_lethal_hits_on_the_same_tick_kill_once()
    {
        var d = new CombatDriver();
        var a = d.Add(new Vector3(0, 0, -12), 0, setup: LongArm);
        var b = d.Add(new Vector3(0, 0, 12), MathF.PI, team: 0, setup: LongArm);   // a's teammate: they do not hit each other
        var victim = d.Add(Vector3.Zero, 0, team: 1, health: 3);
        a.Controller.TryStart(T.Special1, force: true);
        b.Controller.TryStart(T.Special1, force: true);
        var hits = new List<HitEvent>();
        d.Run(30, w => hits.AddRange(w.Hits));
        var lethal = Assert.Single(hits);                                       // the second finds her dead and is dropped
        Assert.Equal(3, lethal.Damage);
        Assert.False(victim.Alive);
        Assert.Equal(0, victim.Health);
    }

    [Fact]
    public void Lying_down_a_press_gets_up_with_an_attack_and_back_plus_kick_turns_round()
    {
        var (d, a, b) = CombatDriver.Duel(30);
        b.Controller.TryStart(T.KnockdownHead, force: true);
        d.Run(50);
        d.Press(b, punch: true);
        d.Run(1);
        Assert.Equal("KONCOMgetup_kick_fw2", b.Controller.Animation.ShortName);

        var (e, x, y) = CombatDriver.Duel(30);
        y.Controller.TryStart(T.KnockdownHead, force: true);
        e.Run(50);
        e.Press(y, kick: true, direction: North);   // y faces −Z: north is behind her
        e.Run(1);
        Assert.Equal("KONCOMgetup_kick_bk", y.Controller.Animation.ShortName);
        e.Run(50);
        Assert.Equal(0f, y.Facing, 3);   // turned round by the kick's final rotation
    }

    [Fact]
    public void In_the_air_a_hit_only_hurts_and_a_knockdown_waits_for_the_landing()
    {
        var (d, a, b) = CombatDriver.Duel(12);
        d.Hold(b, new CombatIntent(new MovementIntent(Vector2.Zero, Jump: true)));
        d.Run(10);
        Assert.False(b.Controller.OnFloor);
        d.Hold(b, CombatIntent.None);
        var hit = Attack(d, a, T.Punch3, ticks: 20);
        Assert.Null(hit.Reaction);
        Assert.Equal(190, b.Health);
        var played = new List<string>();
        d.Run(120, _ => played.Add(b.Controller.Animation.ShortName));
        Assert.Contains("KONOKOknockdown1", played);                          // landed into the knockdown
        Assert.DoesNotContain(played, n => n.Contains("land"));
        Assert.Equal(S.FallenBack, b.Controller.State);
    }

    [Fact]
    public void Knockdown_resistant_classes_take_light_hits_instead()
    {
        var tough = new FighterSetup
        {
            Name = "tough", Moves = CombatAnimations.Konoko(), Shape = StickHitShape.Instance,
            Stats = CombatStats.Konoko with { KnockdownResistant = true },
        };
        var (d, a, b) = CombatDriver.Duel(12, b: tough);
        Assert.Equal(T.HitHead, Attack(d, a, T.Punch3).Reaction);
    }

    [Fact]
    public void Combat_mode_lasts_the_fight_mode_time_after_the_last_hit()
    {
        var (d, a, b) = CombatDriver.Duel(12);
        var hit = Attack(d, a, T.Punch);
        Assert.True(b.InCombat);
        d.Run(hit.Tick + 300 - d.World.Tick);
        Assert.False(b.InCombat);
        Assert.Equal(Formats.Templates.AnimationVarient.None, b.Controller.Varient & Formats.Templates.AnimationVarient.Combat);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~ReactionTests"`
Expected: the build FAILS with `error CS1061: 'Fighter' does not contain a definition for 'InCombat'` and
`error CS0103: The name 'Stance' does not exist in the current context` (and `'Reactions'`).

- [ ] **Step 3: Change `src/OniNextgen.Simulation/AttackInput.cs`**

In `src/OniNextgen.Simulation/AttackInput.cs`, replace:
```csharp
                return p.Direction == MoveDirection.Back ? Pick(T.PunchBack, T.KickBack) : Pick(T.Punch, T.Kick);
```
with:
```csharp
                return p.Direction == MoveDirection.Back ? Pick(T.PunchBack, T.KickBack) : Pick(T.Punch, T.Kick);
            case G.Fallen:
                // Getting up with an attack (§2.5): back + kick turns round, otherwise the punch or kick get-up.
                return p.Kick && p.Direction == MoveDirection.Back ? T.GetupKickBack : Pick(T.Punch, T.Kick);
```

- [ ] **Step 4: Change `src/OniNextgen.Simulation/CharacterController.cs`**

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
                return move ? T.Run : new Request(T.Stand, Passive: true);
```
with:
```csharp
                return move ? T.Run : new Request(T.Stand, Passive: true);
            case StateGroup.Fallen:
                return GetUp(intent);
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
        }
    }

    /// <summary>Crouch pressed with a direction: the roll, back cartwheel or side escapes (movement.md §6).</summary>
```
with:
```csharp
        }
    }

    /// <summary>
    /// Lying down (throws-and-inputs.md §2.5): a direction relative to the facing gets up that way (forward = Run, back
    /// = RunBackwards, sides = the standing turns; with crouch held, forward and back get up crouched); nothing: lie still.
    /// </summary>
    private Request GetUp(MovementIntent intent) => MoveDirections.Of(intent.Direction, Facing) switch
    {
        MoveDirection.Forward => intent.Crouch ? T.CrouchWalk : T.Run,
        MoveDirection.Back => intent.Crouch ? T.CrouchWalkBackwards : T.RunBackwards,
        MoveDirection.Left => T.StandingTurnLeft,
        MoveDirection.Right => T.StandingTurnRight,
        _ => new Request(T.Stand, Passive: true),
    };

    /// <summary>Crouch pressed with a direction: the roll, back cartwheel or side escapes (movement.md §6).</summary>
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
    private static bool Steers(MoveAnimation a) => SteeringTypes.Contains(a.Type) && a.FromState != S.RunSlide;
```
with:
```csharp
    private static bool Steers(MoveAnimation a) => SteeringTypes.Contains(a.Type) && !FixedFrom(a.FromState);

    /// <summary>Animations from these states keep the facing (a slide's follow-ups, get-ups).</summary>
    private static bool FixedFrom(AnimationState from) => from is S.RunSlide or S.FallenBack or S.FallenFront;
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
        LockSteeringTypes.Contains(a.Type) && a.FromState != S.RunSlide && !a.Has(AnimationFlags.NoTurn);
```
with:
```csharp
        LockSteeringTypes.Contains(a.Type) && !FixedFrom(a.FromState) && !a.Has(AnimationFlags.NoTurn);
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
        SideStart, Sidestepping,
```
with:
```csharp
        SideStart, Sidestepping, Fallen,
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
        S.RunSlide => StateGroup.RunSlide,
```
with:
```csharp
        S.RunSlide => StateGroup.RunSlide,
        S.FallenBack or S.FallenFront => StateGroup.Fallen,
```

- [ ] **Step 5: Change `src/OniNextgen.Simulation/CombatWorld.cs`**

In `src/OniNextgen.Simulation/CombatWorld.cs`, replace:
```csharp
        for (int i = 0; i < _fighters.Count; i++) intents[i] = _fighters[i].Brain.Think(this, _fighters[i]);
```
with:
```csharp
        for (int i = 0; i < _fighters.Count; i++)
            intents[i] = _fighters[i].Alive ? _fighters[i].Brain.Think(this, _fighters[i]) : CombatIntent.None;
```

In `src/OniNextgen.Simulation/CombatWorld.cs`, replace:
```csharp
    /// <summary>A landed part: damage (simultaneous hits all apply, R-Trade).</summary>
    private void Apply(Fighter attacker, Fighter victim, MoveAnimation attack, TramAttack part, int frame)
    {
        int damage = Math.Min(part.Damage, victim.Health);
        victim.Health -= damage;
        var hit = new HitEvent(Tick, attacker, victim, attack, part, frame, HitOutcome.Hit, damage, null);
```
with:
```csharp
    /// <summary>A landed part: damage, knockback and the reaction (simultaneous hits all apply, R-Trade).</summary>
    private void Apply(Fighter attacker, Fighter victim, MoveAnimation attack, TramAttack part, int frame)
    {
        if (!victim.Alive) return;   // a second hit on the same tick finds her dead
        var (damage, reaction) = victim.TakeHit(attacker, part);
        var hit = new HitEvent(Tick, attacker, victim, attack, part, frame, HitOutcome.Hit, damage, reaction);
```

- [ ] **Step 6: Change `src/OniNextgen.Simulation/Fighter.cs`**

In `src/OniNextgen.Simulation/Fighter.cs`, replace:
```csharp
using System.Numerics;
```
with:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using T = OniNextgen.Formats.Templates.AnimationType;
using S = OniNextgen.Formats.Templates.AnimationState;
```

In `src/OniNextgen.Simulation/Fighter.cs`, replace:
```csharp
    public Vector2 Forward => new(MathF.Sin(Facing), MathF.Cos(Facing));

    /// <summary>Character collision (vertical cylinders): living fighters collide; the dead do not (R-Death).</summary>
```
with:
```csharp
    public Vector2 Forward => new(MathF.Sin(Facing), MathF.Cos(Facing));

    /// <summary>Combat mode lasts until this tick (fight-mode timer, combat.md §4.2); a target keeps it on.</summary>
    public bool InCombat => World.Tick < _combatUntil || Target is not null;

    /// <summary>Character collision (vertical cylinders): living fighters collide; the dead do not (R-Death).</summary>
```

In `src/OniNextgen.Simulation/Fighter.cs`, replace:
```csharp
    private MovementIntent _move;
```
with:
```csharp
    private MovementIntent _move;
    private int _combatUntil;
    private int _staggerUntil = -1;
    private readonly List<(Vector2 Direction, float Distance, int Tick)> _knocks = new();
```

In `src/OniNextgen.Simulation/Fighter.cs`, replace:
```csharp
    {
        Intent = intent;
```
with:
```csharp
    {
        if (!Alive) intent = CombatIntent.None;
        // R-Stagger: when the stagger time is up she returns to standing, cutting a longer stagger animation.
        if (World.Tick == _staggerUntil && Controller.Animation.Type is T.Stagger or T.StaggerBehind)
            Controller.TryStart(T.Stand, S.Standing, force: true);
        Intent = intent;
```

In `src/OniNextgen.Simulation/Fighter.cs`, replace:
```csharp
        if (Target is { } target && _move.Face is null) _move = _move with { Face = Toward(target) };
```
with:
```csharp
        if (Target is { } target && _move.Face is null) _move = _move with { Face = Toward(target) };
        Controller.InCombat = InCombat;
```

In `src/OniNextgen.Simulation/Fighter.cs`, replace:
```csharp
    internal void Move() => Controller.Step(_move, World.Level);
```
with:
```csharp
    internal void Move()
    {
        Controller.Step(_move, World.Level);
        // R-Knockback: K units along the push, over 8 ticks with linearly falling speed (K·(15 − 2i)/64 on tick i).
        for (int i = _knocks.Count - 1; i >= 0; i--)
        {
            var (direction, distance, start) = _knocks[i];
            int k = World.Tick - start;
            Controller.Push(direction * (distance * (15 - 2 * k) / 64f), World.Level);
            if (k >= 7) _knocks.RemoveAt(i);
        }
    }

    /// <summary>Takes or deals damage: combat mode for the class's fight-mode time.</summary>
    internal void EnterCombat() => _combatUntil = World.Tick + Stats.FightModeTicks;

    /// <summary>Starts a knockback of <paramref name="distance"/> units away from <paramref name="from"/> on the next 8 ticks.</summary>
    internal void Knock(Fighter from, float distance)
    {
        var away = from.Toward(this);
        if (distance <= 0 || away.LengthSquared() < 1e-8f) return;
        _knocks.Add((Vector2.Normalize(away), distance, World.Tick + 1));
    }

    /// <summary>
    /// An unblocked hit (combat.md §4.2, R-React): damage and knockback, then the reaction for the stance it found her in;
    /// at zero health she dies (R-Death). Returns the damage dealt and the reaction animation's type, if one started.
    /// </summary>
    internal (int Damage, T? Reaction) TakeHit(Fighter attacker, TramAttack part)
    {
        var stance = Reactions.StanceOf(Controller);
        bool behind = Reactions.FromBehind(this, attacker);
        int damage = Math.Min(part.Damage, Health);
        Health -= damage;
        EnterCombat();
        attacker.EnterCombat();
        if (stance == Stance.Thrown) return (damage, null);   // R-ThrowHit: the throw goes on
        Knock(attacker, part.Knockback);
        Attacks.Break();
        var type = Stats.KnockdownResistant ? Reactions.Light(part.HitType) : part.HitType;
        if (!Alive) return (damage, Die(type, behind, stance));
        bool knockdown = Reactions.IsKnockdown(type);
        switch (stance)
        {
            case Stance.Airborne:
                // R-AirHit / R-AirKD: no reaction in the air; a knockdown turns the landing into one.
                if (knockdown) Controller.LandAs = (behind ? Reactions.Behind(type) : type, S.Standing);
                return (damage, null);
            case Stance.Fallen:
                return (damage, React(T.HitFallen, false, FallenState(), part.HitLength));
            case Stance.Crouching when !knockdown:
                return (damage, React(T.HitCrouch, false, S.Crouch, part.HitLength));
        }
        if (knockdown) return (damage, React(type, behind, S.Standing, null));
        if (part.HitLength > Reactions.StaggerHitLength) return (damage, Stagger(behind, Math.Max(Reactions.MinimumStagger, (int)part.HitLength)));
        return (damage, React(type, behind, S.Standing, part.HitLength));
    }

    /// <summary>R-ForceReaction: the reaction replaces the current animation through any atomic range; hit stun ends after <paramref name="stun"/> ticks.</summary>
    private T? React(T type, bool behind, S from, int? stun)
    {
        foreach (var candidate in Reactions.Candidates(type, behind))
        {
            if (Controller.TryStart(candidate, from, force: true) is not { } started) continue;
            Controller.Hold(0);
            _staggerUntil = -1;
            if (stun is { } ticks) Controller.ReleaseAtomicAt(ticks);
            return started.Animation.Type;
        }
        return null;
    }

    /// <summary>R-Stagger: the stagger animation, with no input for <paramref name="ticks"/> ticks.</summary>
    private T? Stagger(bool behind, int ticks)
    {
        var started = React(T.Stagger, behind, S.Standing, null);
        if (started is null) return null;
        Controller.Hold(ticks);
        _staggerUntil = World.Tick + ticks;
        return started;
    }

    /// <summary>
    /// R-Death: no melee death animation exists. Standing or crouching, the knockdown of the hit's zone plays; lying
    /// down, the fallen hit; in the air, the dead landing. She then stays down for good.
    /// </summary>
    private T? Die(T type, bool behind, Stance stance)
    {
        Attacks.Break();
        T? reaction = stance switch
        {
            Stance.Airborne => null,
            Stance.Fallen => React(T.HitFallen, false, FallenState(), null),
            Stance.Thrown => null,
            _ => React(Reactions.Heavy(type), behind, S.Standing, null),
        };
        if (stance == Stance.Airborne) Controller.LandAs = (T.LandDead, null);
        Controller.Hold(int.MaxValue);
        _knocks.Clear();
        return reaction;
    }

    /// <summary>The fallen state she lies in (or is getting up from).</summary>
    private S FallenState() =>
        Controller.Animation.FromState is S.FallenBack or S.FallenFront ? Controller.Animation.FromState : Controller.State;
```

- [ ] **Step 7: Create `src/OniNextgen.Simulation/Reactions.cs`**

Create `src/OniNextgen.Simulation/Reactions.cs`:
```csharp
using OniNextgen.Formats.Templates;
using G = OniNextgen.Simulation.CharacterController.StateGroup;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Simulation;

/// <summary>How a fighter stands when a hit lands; it decides the reaction (combat.md §4.2).</summary>
public enum Stance { Standing, Crouching, Fallen, Airborne, Thrown }

/// <summary>The reaction rules of combat.md §4 (R-React, R-Behind, R-KDResist, R-Death) as pure functions.</summary>
public static class Reactions
{
    /// <summary>R-Behind: the attacker is more than this far (degrees) from the victim's facing.</summary>
    public const float BehindAngle = 90f;

    /// <summary>R-Stagger: a light hit longer than this staggers instead.</summary>
    public const int StaggerHitLength = 20;

    /// <summary>R-Stagger: a stagger lasts at least this long.</summary>
    public const int MinimumStagger = 30;

    public static Stance StanceOf(CharacterController c)
    {
        var a = c.Animation;
        if (a.Has(AnimationFlags.ThrowSource) || a.Has(AnimationFlags.ThrowTarget)) return Stance.Thrown;
        if (!c.OnFloor || CharacterController.Group(c.State) == G.Air) return Stance.Airborne;
        if (a.FromState is S.FallenBack or S.FallenFront || CharacterController.Group(c.State) == G.Fallen) return Stance.Fallen;
        if (CharacterController.Group(c.State) is G.Crouched or G.CrouchMoving || c.State == S.CrouchBlocking1) return Stance.Crouching;
        return Stance.Standing;
    }

    public static bool FromBehind(Fighter victim, Fighter attacker) => victim.BearingTo(attacker) * 180f / MathF.PI > BehindAngle;

    public static bool IsKnockdown(T type) => type is T.KnockdownHead or T.KnockdownBody or T.KnockdownFoot;

    /// <summary>R-KDResist: a knockdown becomes the light hit of its zone.</summary>
    public static T Light(T type) => type switch
    {
        T.KnockdownHead => T.HitHead,
        T.KnockdownBody => T.HitBody,
        T.KnockdownFoot => T.HitFoot,
        _ => type,
    };

    /// <summary>R-Death: the knockdown of a hit's zone (jewels count as body, the foot-ouch as foot).</summary>
    public static T Heavy(T type) => type switch
    {
        T.HitHead => T.KnockdownHead,
        T.HitBody or T.HitJewels => T.KnockdownBody,
        T.HitFoot or T.HitFootOuch => T.KnockdownFoot,
        _ => type,
    };

    /// <summary>The Behind variant of a hit, knockdown or stagger (the special hits use their zone's).</summary>
    public static T Behind(T type) => type switch
    {
        T.HitHead => T.HitHeadBehind,
        T.HitBody or T.HitJewels => T.HitBodyBehind,
        T.HitFoot or T.HitFootOuch => T.HitFootBehind,
        T.KnockdownHead => T.KnockdownHeadBehind,
        T.KnockdownBody => T.KnockdownBodyBehind,
        T.KnockdownFoot => T.KnockdownFootBehind,
        T.Stagger => T.StaggerBehind,
        _ => type,
    };

    /// <summary>
    /// The types to try, in order, for a reaction: the wanted one, then (from behind) the front one, then for the
    /// special hits their zone's plain hit (R-HitFallback).
    /// </summary>
    public static IEnumerable<T> Candidates(T type, bool behind)
    {
        if (behind) yield return Behind(type);
        yield return type;
        if (type == T.HitJewels) yield return T.HitBody;
        if (type == T.HitFootOuch) yield return T.HitFoot;
    }
}
```

- [ ] **Step 8: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~ReactionTests"`
Expected: PASS: 12 passed.

- [ ] **Step 9: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 377 passed and 24 skipped without the data; 401 passed and none skipped with it; the game builds with 0 errors.

- [ ] **Step 10: Check that movement has not regressed**

Run: `WALK_HEADLESS=1 bash scripts/walk-check.sh`
Expected: 30 lines (28 walks and 2 stair climbs), each `… ok · …` with `0 inside · 0 unsupported`, exit code 0: movement has
not regressed (the numbers equal milestone 3's, e.g. AE level 1 `travelled 175.6 units`, level 11 `longest fall 28.6`).

- [ ] **Step 11: Commit**

```bash
git add src/OniNextgen.Simulation/AttackInput.cs \
  src/OniNextgen.Simulation/CharacterController.cs \
  src/OniNextgen.Simulation/CombatWorld.cs \
  src/OniNextgen.Simulation/Fighter.cs \
  src/OniNextgen.Simulation/Reactions.cs \
  tests/OniNextgen.Formats.Tests/Simulation/ReactionTests.cs
git commit -m "Add hit reactions, knockback, get-ups, health and death" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```


### Task 8: Blocking (R-Block)

combat.md §5 (spec §7 item 2): a hit is blocked when the part is not unblockable; the victim stands or crouches,
is not hit-stunned or staggered, and is not in its own attack's active frames; its animation gives it a block stance
(BlockHigh or BlockLow: the combat idles, taunts, back-run stops and blocks; or the crouch idle in combat mode,
R-CrouchStance) matching the part's height (High parts get through a low stance, Low parts a high one); and the attacker
stands within 20° of its facing (R-BlockAngle). A block deals no damage unless the part deals half damage when blocked
(R-Half, rounded down), pushes half as far (R-BlockPush), and plays the block from the current state, held for the
part's stun length and left through the block's own exit at once; a part with a stagger length staggers the blocker
instead. A fighter entering combat mode swaps its idle for the combat idle at once (R-VarientSwitch), so a fighter
locked on its opponent blocks from the start.

**Files:**
- Modify: `src/OniNextgen.Simulation/CharacterController.cs`, `src/OniNextgen.Simulation/CombatWorld.cs`, `src/OniNextgen.Simulation/Fighter.cs`, `src/OniNextgen.Simulation/Reactions.cs`
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/BlockTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/RealDataTests/CombatRealDataTests.cs`, `tests/OniNextgen.Formats.Tests/Simulation/ReactionTests.cs`

**Interfaces:**
- Consumes: Tasks 1–7: `Fighter.TakeHit/Knock/EnterCombat/InCombat`, `CharacterController.Hold/TryStart/CanInterrupt/PoseFrame`,
  `MoveAnimation.Has(BlockHigh/BlockLow)`, `AttackFlags` (Unblockable, High, Low, HalfDamage), `TramAttack.StunLength/StaggerLength`.
- Produces:
  - `static bool Reactions.Blocks(Fighter victim, Fighter attacker, TramAttack part, float blockAngleDegrees)`.
  - `internal (int Damage, AnimationType? Reaction) Fighter.BlockHit(Fighter attacker, TramAttack part)`.
  - `float CombatSettings.BlockAngle` (20); `HitEvent.Outcome` is `Blocked` for blocks.
  - `CharacterController.StateGroup.Blocking` (Blocking1–3, CrouchBlocking1): a block leaves through its exit when the hold ends.

- [ ] **Step 1: Write the failing tests**

In `tests/OniNextgen.Formats.Tests/RealDataTests/CombatRealDataTests.cs`, replace:
```csharp
        Assert.Equal((40, 40), (s2.Health, s3.Health));
    }
}
```
with:
```csharp
        Assert.Equal((40, 40), (s2.Health, s3.Health));
    }

    /// <summary>Konoko attacks with <paramref name="type"/> (from <paramref name="from"/>); the striker guards (locked on her) or not.</summary>
    private static HitEvent? Strike(Formats.Templates.AnimationType type, bool guard, Formats.Templates.AnimationState from = Formats.Templates.AnimationState.Standing,
        float strikerTurn = 0, float distance = 12)
    {
        var (world, konoko, striker) = Duel(distance);
        if (guard) striker.Brain = new DelegateBrain((_, _) => new CombatIntent(MovementIntent.None, Target: konoko));
        for (int i = 0; i < 40; i++) world.Step();
        if (strikerTurn != 0)
        {
            striker.Brain = IdleBrain.Instance;
            striker.Controller.SetFacing(MathF.PI + strikerTurn * MathF.PI / 180);
        }
        konoko.Controller.TryStart(type, from, force: true);
        for (int i = 0; i < 80; i++)
        {
            world.Step();
            if (world.Hits.Count > 0) return world.Hits[0];
        }
        return null;
    }

    [RealDataFact(RealData.AeVar)]
    public void A_striker_follows_the_block_rule()
    {
        var blocked = Strike(Formats.Templates.AnimationType.Punch, guard: true)!;
        Assert.Equal((HitOutcome.Blocked, 0), (blocked.Outcome, blocked.Damage));
        Assert.StartsWith("STRCOMblock", blocked.Victim.Controller.Animation.ShortName);
        Assert.Equal(8, blocked.Part.StunLength);
        Assert.Equal(HitOutcome.Hit, Strike(Formats.Templates.AnimationType.Punch, guard: false)!.Outcome);        // plain idle
        Assert.Equal(HitOutcome.Hit, Strike(Formats.Templates.AnimationType.Punch, guard: true, strikerTurn: 30)!.Outcome);
        Assert.Equal(HitOutcome.Hit, Strike(Formats.Templates.AnimationType.Kick3Fw, guard: true)!.Outcome);       // Unblockable
        var low = Strike(Formats.Templates.AnimationType.KickLow, guard: true, Formats.Templates.AnimationState.Crouch)!;
        Assert.Equal(("KONCOMcrouch_kick1", HitOutcome.Hit), (low.Attack.ShortName, low.Outcome));              // Low
        var heavy = Strike(Formats.Templates.AnimationType.Punch, guard: true, Formats.Templates.AnimationState.CrouchStart, distance: 20)!;
        Assert.Equal("KONCOMpunch_heavy", heavy.Attack.ShortName);
        Assert.Equal((HitOutcome.Blocked, 10), (heavy.Outcome, heavy.Damage));                                   // HalfDamage
    }
}
```

Create `tests/OniNextgen.Formats.Tests/Simulation/BlockTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Passive blocking (combat.md §5, R-Block and the §9 oracles).</summary>
public class BlockTests
{
    /// <summary>A standing High attack (type Special2) for the crouch-block oracle (the real one is a jump kick).</summary>
    private static readonly FighterSetup HighKicker = new()
    {
        Name = "high kicker", Shape = StickHitShape.Instance,
        Moves = new MovementSet(CombatAnimations.Konoko().Animations.Append(CombatAnimations.Anim("high_kick", T.Special2,
            S.Standing, S.Standing, 40, reach: 15, attacks: new[] { CombatAnimations.Part(15, 20, 10, T.KnockdownHead, flags: AttackFlags.High) }))),
    };

    /// <summary>b locked on a (so in combat mode and facing her), standing in its combat idle for a second.</summary>
    private static (CombatDriver D, Fighter A, Fighter B) Guarded(float distance = 12, FighterSetup? attacker = null, bool crouch = false)
    {
        var d = new CombatDriver();
        var a = d.Add(Vector3.Zero, 0, setup: attacker);
        var b = d.Add(new Vector3(0, 0, distance), MathF.PI, team: 1);
        d.Hold(b, new CombatIntent(new MovementIntent(Vector2.Zero, Crouch: crouch), Target: a));
        d.Run(60);
        Assert.True(b.InCombat);
        return (d, a, b);
    }

    private static HitEvent? Attack(CombatDriver d, Fighter attacker, T type, S from = S.Standing, int ticks = 60)
    {
        attacker.Controller.TryStart(type, from, force: true);
        HitEvent? first = null;
        d.Run(ticks, w => first ??= w.Hits.FirstOrDefault());
        return first;
    }

    [Fact]
    public void A_fighter_in_its_combat_idle_blocks_a_jab_with_no_damage_and_is_held_for_the_stun_length()
    {
        var (d, a, b) = Guarded();
        Assert.Equal("KONCOMidle1", b.Controller.Animation.ShortName);   // BlockHigh
        a.Controller.TryStart(T.Punch, force: true);
        var played = new List<string>();
        HitEvent? hit = null;
        d.Run(40, w =>
        {
            hit ??= w.Hits.FirstOrDefault();
            if (hit is not null) played.Add(b.Controller.Animation.ShortName);
        });
        Assert.Equal((HitOutcome.Blocked, 0, T.Block), (hit!.Outcome, hit.Damage, hit.Reaction));
        Assert.Equal(200, b.Health);
        Assert.Equal(new[] { "KONCOMblock1", "KONCOMblock1_id", "KONCOMblock1_end" }, played.Distinct().Take(3));
        // The block starts on the hit tick, then is held for comb_p's stun length (8 ticks) before its exit.
        Assert.Equal(1 + 8, played.TakeWhile(n => n != "KONCOMblock1_end").Count());
    }

    [Fact]
    public void Low_and_unblockable_attacks_get_through_a_standing_block()
    {
        var (d, a, b) = Guarded();
        Assert.Equal(HitOutcome.Hit, Attack(d, a, T.KickLow)!.Outcome);          // kick_low1 is Low

        var (e, x, y) = Guarded();
        Assert.Equal(HitOutcome.Hit, Attack(e, x, T.Kick3Fw)!.Outcome);          // comb_k_k_kfw is Unblockable
    }

    [Fact]
    public void Plain_idles_do_not_block_and_neither_does_a_fighter_turned_30_degrees_away()
    {
        var (d, a, b) = CombatDriver.Duel(12);                                    // no target: plain idle, out of combat
        Assert.Equal(HitOutcome.Hit, Attack(d, a, T.Punch)!.Outcome);
        Assert.True(b.InCombat);                                                  // the first hit puts her in combat mode

        var (e, x, y) = Guarded();
        e.Hold(y, CombatIntent.None);
        y.Controller.SetFacing(MathF.PI + 30 * MathF.PI / 180);                   // 30° off: outside the 20° block angle
        e.Run(1);
        Assert.Equal(HitOutcome.Hit, Attack(e, x, T.Punch)!.Outcome);
    }

    [Fact]
    public void Crouched_in_combat_she_blocks_low_attacks_but_not_high_ones()
    {
        var (d, a, b) = Guarded(crouch: true);
        Assert.Equal(S.Crouch, b.Controller.State);
        a.Controller.TryStart(T.KickLow, force: true);
        var played = new List<string>();
        HitEvent? low = null;
        d.Run(80, w =>
        {
            low ??= w.Hits.FirstOrDefault();
            played.Add(b.Controller.Animation.ShortName);
        });
        Assert.Equal((HitOutcome.Blocked, T.Block), (low!.Outcome, low.Reaction));
        Assert.Equal(new[] { "KONCOMcr_block1", "KONCOMcr_block1_id", "KONCOMcr_block1_end" },
            played.Distinct().Where(n => n.Contains("block")));
        Assert.Equal(S.Crouch, b.Controller.State);                                // left the block crouched

        var (e, x, y) = Guarded(attacker: HighKicker, crouch: true);
        Assert.Equal(HitOutcome.Hit, Attack(e, x, T.Special2)!.Outcome);
    }

    [Fact]
    public void A_half_damage_attack_still_deals_half_when_blocked_and_pushes_half_as_far()
    {
        var (d, a, b) = Guarded(distance: 24);
        var before = b.Position.Z;
        var hit = Attack(d, a, T.Punch, S.CrouchStart, ticks: 30);               // Rising Fury: 20 damage, HalfDamage
        Assert.Equal((HitOutcome.Blocked, 10), (hit!.Outcome, hit.Damage));
        Assert.Equal(190, b.Health);
        Assert.Equal(before + 4f, b.Position.Z, 2);                               // knockback 8, halved; the block barely moves
    }

    [Fact]
    public void A_blocked_attack_with_a_stagger_length_staggers_the_blocker()
    {
        var (d, a, b) = Guarded(distance: 30);
        d.Hold(a, new CombatIntent(Move(North)));
        d.Run(20);
        Assert.Equal(S.RunningRightDown, a.Controller.State is S.RunningLeftDown ? S.RunningRightDown : a.Controller.State);
        d.Hold(a, CombatIntent.None);
        var hit = Attack(d, a, T.RunKick, a.Controller.State, ticks: 40);          // run_kick: stagger 21 when blocked
        Assert.Equal((HitOutcome.Blocked, T.Stagger), (hit!.Outcome, hit.Reaction));
        Assert.Equal(21, b.Controller.HoldTicks + (d.World.Tick - hit.Tick));
    }
}
```

In `tests/OniNextgen.Formats.Tests/Simulation/ReactionTests.cs`, replace:
```csharp
    /// <summary>A jab that reaches 80 units (type Special1, every bone in a line), so a retreating victim stays in reach.</summary>
```
with:
```csharp
    /// <summary>
    /// An unblockable jab that reaches 80 units (type Special1, every bone in a line), so a retreating victim stays in
    /// reach and her combat idle (which can block) does not stop it.
    /// </summary>
```

In `tests/OniNextgen.Formats.Tests/Simulation/ReactionTests.cs`, replace:
```csharp
            S.Standing, 16, reach: 80, attacks: new[] { CombatAnimations.Part(8, 11, 4, T.HitHead, hitLength: 2, bones: Formats.Templates.BoneMask.All) }))),
```
with:
```csharp
            S.Standing, 16, reach: 80, attacks: new[] { CombatAnimations.Part(8, 11, 4, T.HitHead, hitLength: 2,
                flags: Formats.Templates.AttackFlags.Unblockable, bones: Formats.Templates.BoneMask.All) }))),
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~BlockTests|FullyQualifiedName~CombatRealDataTests|FullyQualifiedName~ReactionTests"`
Expected: the build succeeds and 4 tests FAIL (`A_fighter_in_its_combat_idle_blocks_a_jab_…`,
`Crouched_in_combat_she_blocks_low_attacks_…`, `A_half_damage_attack_still_deals_half_when_blocked_…`,
`A_blocked_attack_with_a_stagger_length_staggers_the_blocker`): every hit lands.

- [ ] **Step 3: Change `src/OniNextgen.Simulation/CharacterController.cs`**

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
    private int _atomicRelease = int.MaxValue;
```
with:
```csharp
    private int _atomicRelease = int.MaxValue;
    private AnimationVarient _previousVarient;
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
                StateGroup.Air => MovementMode.Airborne,
```
with:
```csharp
                StateGroup.Air => MovementMode.Airborne,
                StateGroup.Blocking when State == S.CrouchBlocking1 => MovementMode.Crouching,
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
        _wasMoving = moving;
```
with:
```csharp
        _wasMoving = moving;
        _previousVarient = Varient;
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
                return GetUp(intent);
```
with:
```csharp
                return GetUp(intent);
            case StateGroup.Blocking:
                return State == S.CrouchBlocking1 ? T.Crouch : T.Stand;   // the hold is over: the block's own exit, at once
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
        }

        if (wanted.Passive || wanted.Type == Animation.Type) return;
```
with:
```csharp
        }

        // R-VarientSwitch: entering or leaving combat mode swaps an idle for the other varient's at once (the combat
        // idles can block), instead of waiting for the old idle to end.
        if (wanted.Passive && wanted.Type == Animation.Type && Varient != _previousVarient && !AtomicNow
            && Moves.Candidates(State, wanted.Type, Varient) is { Count: > 0 } better && better.All(c => c.Animation != Animation))
        {
            Start(Moves.Choose(State, wanted.Type, Varient, _random)!);
            return;
        }
        if (wanted.Passive || wanted.Type == Animation.Type) return;
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
    {
        StateGroup.Crouched or StateGroup.CrouchMoving => T.Crouch,
```
with:
```csharp
    {
        StateGroup.Blocking => state == S.CrouchBlocking1 ? T.Crouch : T.Stand,
        StateGroup.Crouched or StateGroup.CrouchMoving => T.Crouch,
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
        SideStart, Sidestepping, Fallen,
```
with:
```csharp
        SideStart, Sidestepping, Fallen, Blocking,
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
        S.FallenBack or S.FallenFront => StateGroup.Fallen,
```
with:
```csharp
        S.FallenBack or S.FallenFront => StateGroup.Fallen,
        S.Blocking1 or S.Blocking2 or S.Blocking3 or S.CrouchBlocking1 => StateGroup.Blocking,
```

- [ ] **Step 4: Change `src/OniNextgen.Simulation/CombatWorld.cs`**

In `src/OniNextgen.Simulation/CombatWorld.cs`, replace:
```csharp
    public int SeparationPasses { get; init; } = 3;
```
with:
```csharp
    public int SeparationPasses { get; init; } = 3;

    /// <summary>R-BlockAngle: a block holds against attackers within this many degrees of the facing (chr_block_angle as a half-angle).</summary>
    public float BlockAngle { get; init; } = 20f;
```

In `src/OniNextgen.Simulation/CombatWorld.cs`, replace:
```csharp
    /// <summary>A landed part: damage, knockback and the reaction (simultaneous hits all apply, R-Trade).</summary>
    private void Apply(Fighter attacker, Fighter victim, MoveAnimation attack, TramAttack part, int frame)
    {
        if (!victim.Alive) return;   // a second hit on the same tick finds her dead
        var (damage, reaction) = victim.TakeHit(attacker, part);
        var hit = new HitEvent(Tick, attacker, victim, attack, part, frame, HitOutcome.Hit, damage, reaction);
```
with:
```csharp
    /// <summary>A landed part: blocked (R-Block) or a hit with its damage, knockback and reaction (all apply, R-Trade).</summary>
    private void Apply(Fighter attacker, Fighter victim, MoveAnimation attack, TramAttack part, int frame)
    {
        if (!victim.Alive) return;   // a second hit on the same tick finds her dead
        bool blocked = Reactions.Blocks(victim, attacker, part, Settings.BlockAngle);
        var (damage, reaction) = blocked ? victim.BlockHit(attacker, part) : victim.TakeHit(attacker, part);
        var hit = new HitEvent(Tick, attacker, victim, attack, part, frame, blocked ? HitOutcome.Blocked : HitOutcome.Hit, damage, reaction);
```

- [ ] **Step 5: Change `src/OniNextgen.Simulation/Fighter.cs`**

In `src/OniNextgen.Simulation/Fighter.cs`, replace:
```csharp
    }

    /// <summary>R-ForceReaction: the reaction replaces the current animation through any atomic range; hit stun ends after <paramref name="stun"/> ticks.</summary>
```
with:
```csharp
    }

    /// <summary>
    /// A blocked hit (R-Block, R-Half, R-BlockPush): no damage unless the part deals half damage when blocked, half the
    /// knockback, then the block from the current state held for the part's stun length, or a stagger for its stagger
    /// length when it has one. Half damage can still kill (then she dies as from a hit).
    /// </summary>
    internal (int Damage, T? Reaction) BlockHit(Fighter attacker, TramAttack part)
    {
        int damage = (part.Flags & AttackFlags.HalfDamage) != 0 ? Math.Min(part.Damage / 2, Health) : 0;
        Health -= damage;
        EnterCombat();
        attacker.EnterCombat();
        Knock(attacker, part.Knockback / 2);
        Attacks.Break();
        if (!Alive) return (damage, Die(part.HitType, false, Reactions.StanceOf(Controller)));
        if (part.StaggerLength > 0) return (damage, Stagger(false, part.StaggerLength));
        var block = React(T.Block, false, Controller.State, null);
        if (block is not null) Controller.Hold(Math.Max(1, (int)part.StunLength), T.Block);
        return (damage, block);
    }

    /// <summary>R-ForceReaction: the reaction replaces the current animation through any atomic range; hit stun ends after <paramref name="stun"/> ticks.</summary>
```

- [ ] **Step 6: Change `src/OniNextgen.Simulation/Reactions.cs`**

In `src/OniNextgen.Simulation/Reactions.cs`, replace:
```csharp
        return Stance.Standing;
    }

    public static bool FromBehind(Fighter victim, Fighter attacker) => victim.BearingTo(attacker) * 180f / MathF.PI > BehindAngle;
```
with:
```csharp
        return Stance.Standing;
    }

    /// <summary>
    /// R-Block (combat.md §5): the hit is blocked when the part is not unblockable; the victim stands or crouches, is not
    /// hit-stunned, staggered or in its own attack's active frames; its animation gives it a block stance (BlockHigh /
    /// BlockLow, or the crouch idle in combat mode, R-CrouchStance) that matches the part's height (High parts get
    /// through to a low stance, Low parts to a high one); and the attacker stands within the block angle of its facing.
    /// </summary>
    public static bool Blocks(Fighter victim, Fighter attacker, TramAttack part, float blockAngleDegrees)
    {
        if ((part.Flags & AttackFlags.Unblockable) != 0) return false;
        var c = victim.Controller;
        var stance = StanceOf(c);
        if (stance is not (Stance.Standing or Stance.Crouching) || c.HoldTicks > 0 && !IsBlock(c.Animation)) return false;
        if (c.Animation.Type is T.Stagger or T.StaggerBehind || IsReaction(c.Animation.Type) && !c.CanInterrupt) return false;
        if (c.Animation.Attacks.Any(a => c.PoseFrame >= a.Start && c.PoseFrame <= a.End)) return false;
        bool high = c.Animation.Has(AnimationFlags.BlockHigh);
        bool low = c.Animation.Has(AnimationFlags.BlockLow)
                   || (victim.InCombat && c.State == S.Crouch && c.Animation.Type == T.Crouch);
        bool stanceMatches = (high && (part.Flags & AttackFlags.Low) == 0) || (low && (part.Flags & AttackFlags.High) == 0);
        return stanceMatches && victim.BearingTo(attacker) * 180f / MathF.PI <= blockAngleDegrees;
    }

    private static bool IsBlock(MoveAnimation a) => a.Type == T.Block || CharacterController.Group(a.ToState) == G.Blocking;

    private static bool IsReaction(T type) => type is T.HitHead or T.HitBody or T.HitFoot or T.HitHeadBehind or T.HitBodyBehind
        or T.HitFootBehind or T.HitJewels or T.HitFootOuch or T.HitCrouch or T.HitFallen;

    public static bool FromBehind(Fighter victim, Fighter attacker) => victim.BearingTo(attacker) * 180f / MathF.PI > BehindAngle;
```

- [ ] **Step 7: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~BlockTests|FullyQualifiedName~CombatRealDataTests|FullyQualifiedName~ReactionTests"`
Expected: PASS: 18 passed, 3 skipped (the 3 real-data tests are skipped here).

- [ ] **Step 8: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 383 passed and 25 skipped without the data; 408 passed and none skipped with it; the game builds with 0 errors.

- [ ] **Step 9: Run the real-data tests**

Run: `dotnet test --filter "FullyQualifiedName~CombatRealDataTests"`
Expected: PASS, 3 tests: a striker locked on Konoko blocks her jab (no damage, `STRCOMblock…`, stun 8) but not from 30°
off, not in his plain idle, not `comb_k_k_kfw` (Unblockable) and not `crouch_kick1` (Low); Rising Fury blocked deals 10
(HalfDamage).

- [ ] **Step 10: Check that movement has not regressed**

Run: `WALK_HEADLESS=1 bash scripts/walk-check.sh`
Expected: 30 lines (28 walks and 2 stair climbs), each `… ok · …` with `0 inside · 0 unsupported`, exit code 0: movement has
not regressed (the numbers equal milestone 3's, e.g. AE level 1 `travelled 175.6 units`, level 11 `longest fall 28.6`).

- [ ] **Step 11: Commit**

```bash
git add src/OniNextgen.Simulation/CharacterController.cs \
  src/OniNextgen.Simulation/CombatWorld.cs \
  src/OniNextgen.Simulation/Fighter.cs \
  src/OniNextgen.Simulation/Reactions.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/CombatRealDataTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/BlockTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/ReactionTests.cs
git commit -m "Add passive blocking: block stances, angle, half damage, block stun" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```


### Task 9: Throws (R-Throw, R-ThrowPlace, R-ThrowSpace)

throws-and-inputs.md §5 (spec §7 item 6): forward + punch/kick standing (or in the first run step) and punch/kick
while running try a throw before the direction or running attack. The nearest opponent qualifies when it is within the
candidate throw's range and ±45° of the thrower's facing, on the same floor, not invulnerable or already in a throw, its
lookup state has the throw's target animation **in the thrower's collection**, and its start spot is free in the level.
Front or back comes from the victim's facing (±90°). Both animations start together; the victim faces the thrower's
facing plus the throw's angle and slides to its spot (the throw's x/z offset in the thrower's frame) over the target's
blend; it has no character collision while thrown; hits on it deal damage only (R-ThrowHit). Throw damage is the
victim's own animation's self-damage, dealt on its frames (combat.md §8), and the victim ends knocked down.

**Files:**
- Create: `src/OniNextgen.Simulation/Throws.cs`
- Modify: `src/OniNextgen.Simulation/AttackInput.cs`, `src/OniNextgen.Simulation/CombatWorld.cs`, `src/OniNextgen.Simulation/Fighter.cs`, `src/OniNextgen.Simulation/HitTest.cs`
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/ThrowTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Support/CombatDriver.cs`, `tests/OniNextgen.Formats.Tests/RealDataTests/CombatRealDataTests.cs`

**Interfaces:**
- Consumes: Tasks 1–8: `MoveAnimation.Throw/SelfDamage`, `TramThrow` (`Position`, `Angle`, `Distance`, `TargetType`),
  `CharacterController.Play/Hold/SetFacing/Push/CanInterrupt`, `MovementSet.Candidates/BlendLength`, `AttackControl.Serve`,
  `Fighter.BearingTo/EnterCombat`, `ICollisionWorld.Fits`.
- Produces:
  - `static class Throws`: `const float ConeDegrees = 45`, `const float FrontDegrees = 90`, `const float MaxFloorDifference = 4`,
    `AnimationType Kind(bool running, bool front, bool kick)`, `bool TryThrow(Fighter thrower, bool kick, bool running)`,
    `Vector3 Spot(Fighter thrower, TramThrow info)`.
  - `Fighter`: `Fighter? ThrownBy`, `bool Collides` (false while thrown), `internal void BeThrown(Fighter thrower, MoveChoice target,
    float facing, Vector3 spot)`, `internal int ApplySelfDamage()`.
  - `HitOutcome.Thrown` (a throw's damage in `CombatWorld.Hits`, with the thrower as attacker).
  - Test support: `CombatDriver.RunUntil(Func<bool> done, int limit = 2000)`.

- [ ] **Step 1: Write the failing tests**

In `tests/OniNextgen.Formats.Tests/Support/CombatDriver.cs`, replace:
```csharp
    }

    /// <summary>Gives <paramref name="fighter"/> this intent from now on.</summary>
```
with:
```csharp
    }

    /// <summary>Runs until <paramref name="done"/> holds (at most <paramref name="limit"/> ticks).</summary>
    public CombatDriver RunUntil(Func<bool> done, int limit = 2000)
    {
        for (int i = 0; i < limit; i++)
        {
            if (done()) return this;
            World.Step();
        }
        throw new Xunit.Sdk.XunitException($"condition not reached in {limit} ticks");
    }

    /// <summary>Gives <paramref name="fighter"/> this intent from now on.</summary>
```

In `tests/OniNextgen.Formats.Tests/RealDataTests/CombatRealDataTests.cs`, replace:
```csharp
        Assert.Equal((HitOutcome.Blocked, 10), (heavy.Outcome, heavy.Damage));                                   // HalfDamage
    }
}
```
with:
```csharp
        Assert.Equal((HitOutcome.Blocked, 10), (heavy.Outcome, heavy.Damage));                                   // HalfDamage
    }

    [RealDataFact(RealData.AeVar)]
    public void Konoko_throws_a_striker_with_her_own_target_animation_and_the_data_placement()
    {
        var (world, konoko, striker) = Duel(10);
        konoko.Brain = new DelegateBrain((w, _) => new CombatIntent(new MovementIntent(new Vector2(0, 1)), Punch: w.Tick == 2));
        var thrown = new List<HitEvent>();
        for (int i = 0; i < 2; i++) world.Step();
        Assert.Equal("KONCOMthrow_fw_p", konoko.Controller.Animation.ShortName);
        Assert.Equal("KONCOMthrow_fw_p_tgt", striker.Controller.Animation.ShortName);
        var spot = Throws.Spot(konoko, konoko.Controller.Animation.Throw!) - konoko.Position;
        Assert.True(Vector3.Distance(new Vector3(-0.67f, 0, 9.76f), spot) < 0.01f, $"spot {spot}");
        konoko.Brain = IdleBrain.Instance;
        for (int i = 0; i < 200; i++)
        {
            world.Step();
            thrown.AddRange(world.Hits.Where(h => h.Outcome == HitOutcome.Thrown));
        }
        var hit = Assert.Single(thrown);
        Assert.Equal((20, 42), (hit.Damage, hit.Frame));
        Assert.Equal(20, striker.Health);
        Assert.Equal(Formats.Templates.AnimationState.FallenFront, striker.Controller.State);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_throw_pair_puts_both_fighters_on_one_floor_and_turns_the_victim_by_0_or_180_degrees()
    {
        int pairs = 0;
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var seen = new HashSet<string>();
            foreach (int level in data.LevelNumbers)
            foreach (var c in CombatClassLoader.LoadPlaced(data, level))
            foreach (var thrower in c.Moves.Animations.Where(a => a.Throw is not null))
            {
                if (!seen.Add(thrower.Name)) continue;
                var info = thrower.Throw!;
                Assert.True(MathF.Abs(info.Angle) < 1e-4f || MathF.Abs(info.Angle - MathF.PI) < 1e-4f, $"{set} {thrower.ShortName}: angle {info.Angle}");
                var target = c.Moves.Animations.FirstOrDefault(a => a.Type == info.TargetType && a.Varient == thrower.Varient);
                if (target is null) continue;   // e.g. a disarm whose target needs the victim's weapon varient (milestone 4b)
                Assert.True(MathF.Abs(info.Position.Y - (target.Heights[0] - thrower.Heights[0])) < 1e-3f,
                    $"{set} {thrower.ShortName}: y {info.Position.Y}, heights {target.Heights[0]} − {thrower.Heights[0]}");
                pairs++;
            }
        }
        Assert.True(pairs > 40, $"only {pairs} throw pairs checked");
    }
}
```

Create `tests/OniNextgen.Formats.Tests/Simulation/ThrowTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Throws (throws-and-inputs.md §5 and its §9 oracles) on Konoko's synthetic set.</summary>
public class ThrowTests
{
    /// <summary>Konoko presses forward + punch (or kick) once; the victim stands <paramref name="distance"/> ahead.</summary>
    private static (CombatDriver D, Fighter K, Fighter V) Grab(float distance, bool kick = false, float victimFacing = MathF.PI,
        ICollisionWorld? level = null)
    {
        var (d, k, v) = CombatDriver.Duel(distance, level, bFacing: victimFacing);
        d.Run(2);
        d.Press(k, punch: !kick, kick: kick, direction: North);
        d.Run(1);
        return (d, k, v);
    }

    [Fact]
    public void Forward_punch_next_to_a_victim_facing_her_is_the_forward_throw_and_places_the_victim_by_the_data()
    {
        var (d, k, v) = Grab(10);
        Assert.Equal("KONCOMthrow_fw_p", k.Controller.Animation.ShortName);
        Assert.Equal("KONCOMthrow_fw_p_tgt", v.Controller.Animation.ShortName);   // from the thrower's collection
        Assert.Same(k, v.ThrownBy);
        Assert.Equal(MathF.PI, MathF.Abs(v.Facing), 4);                         // thrower's facing + π: face to face
        Assert.False(v.Collides);
        var spot = Throws.Spot(k, k.Controller.Animation.Throw!);
        Assert.True(Vector3.Distance(new Vector3(-0.67f, 0, 9.76f), spot - k.Position) < 1e-4f);   // x left, z forward
        d.Run(7);
        // After the 8-tick slide she stands at the spot, moved only by her animation's own root motion since.
        Assert.True(Vector3.Distance(spot, v.Position) < 2.5f, $"victim at {v.Position}, spot {spot}");
    }

    [Fact]
    public void The_victim_takes_the_throw_damage_at_its_frame_and_ends_knocked_down()
    {
        var (d, k, v) = Grab(10);
        var damage = new List<HitEvent>();
        d.Run(200, w => damage.AddRange(w.Hits.Where(h => h.Outcome == HitOutcome.Thrown)));
        var hit = Assert.Single(damage);
        Assert.Equal((20, 42, k), (hit.Damage, hit.Frame, hit.Attacker));
        Assert.Equal(180, v.Health);
        Assert.Equal(S.FallenFront, v.Controller.State);
        Assert.True(v.Collides);
        Assert.Equal(200, k.Health);
    }

    [Fact]
    public void A_victim_killed_by_the_throw_damage_finishes_the_throw_and_stays_down()
    {
        var d = new CombatDriver();
        var k = d.Add(Vector3.Zero, 0);
        var frail = d.Add(new Vector3(0, 0, 10), MathF.PI, team: 1, health: 15);   // the throw deals 20
        d.Run(2);
        d.Press(k, punch: true, direction: North);
        d.Run(1);
        Assert.Equal("KONCOMthrow_fw_p_tgt", frail.Controller.Animation.ShortName);
        d.Hold(frail, new CombatIntent(Move(new Vector2(0, -1))));             // she would get up and run if she could
        d.Run(400);
        Assert.False(frail.Alive);
        Assert.Equal(S.FallenFront, frail.Controller.State);                   // the throw ran to its end, then she stayed down
        Assert.Equal("KONCOMfallen_front", frail.Controller.Animation.ShortName);
    }

    [Fact]
    public void From_behind_it_is_the_backward_throw()
    {
        var (d, k, v) = Grab(10, victimFacing: 0);
        Assert.Equal("KONCOMthrow_bk", k.Controller.Animation.ShortName);
        Assert.Equal("KONCOMthrow_bk_tgt", v.Controller.Animation.ShortName);
        Assert.Equal(0f, v.Facing, 4);                                          // angle 0: both face the same way
        d.Run(100);
        Assert.Equal(170, v.Health);                                            // −30 at frame 70
    }

    [Fact]
    public void Out_of_a_throws_range_the_press_is_the_direction_attack()
    {
        var (_, k, v) = Grab(12.5f);
        Assert.Equal("KONCOMpunch_fw", k.Controller.Animation.ShortName);       // throw_fw_p reaches 12
        var (_, k2, v2) = Grab(12.5f, kick: true);
        Assert.Equal("KONCOMthrow_fw_k", k2.Controller.Animation.ShortName);    // throw_fw_k reaches 15
        Assert.Equal("KONCOMthrow_fw_k_tgt", v2.Controller.Animation.ShortName);
    }

    [Fact]
    public void Airborne_lying_or_invulnerable_victims_are_not_thrown()
    {
        var (d, k, v) = CombatDriver.Duel(10);
        v.Controller.TryStart(T.KnockdownHead, force: true);   // invulnerable, then lying down
        d.Run(60);
        Assert.Equal(S.FallenBack, v.Controller.State);
        d.Press(k, punch: true, direction: North);
        d.Run(1);
        Assert.Equal("KONCOMpunch_fw", k.Controller.Animation.ShortName);

        var (e, x, y) = CombatDriver.Duel(10);
        e.Hold(y, new CombatIntent(new MovementIntent(Vector2.Zero, Jump: true)));
        e.Run(10);
        Assert.False(y.Controller.OnFloor);
        e.Press(x, punch: true, direction: North);
        e.Run(1);
        Assert.Equal("KONCOMpunch_fw", x.Controller.Animation.ShortName);
    }

    [Fact]
    public void A_victim_whose_spot_is_inside_a_wall_is_not_thrown()
    {
        var level = BoxCollisionWorld.Flat().Add(new Vector3(-30, 0, 5), new Vector3(-1.5f, 30, 15));   // the spot's left half
        var (_, k, v) = Grab(10, level: level);
        Assert.Equal("KONCOMpunch_fw", k.Controller.Animation.ShortName);
    }

    [Fact]
    public void Running_throws_take_running_victims_and_the_tackle_takes_one_running_away()
    {
        var d = new CombatDriver();
        var k = d.Add(Vector3.Zero, 0);
        var v = d.Add(new Vector3(0, 0, 70), MathF.PI, team: 1);
        d.Hold(k, new CombatIntent(Move(North))).Hold(v, new CombatIntent(Move(South)));
        d.RunUntil(() => Vector2.Distance(k.Ground, v.Ground) < 15);
        d.Scripts[k.Id] = t => new CombatIntent(Move(North), Kick: true);
        d.Run(1);
        Assert.Equal("KONCOMrun_thw_fw_k", k.Controller.Animation.ShortName);
        Assert.Equal("KONCOMrun_thw_fw_k_tgt", v.Controller.Animation.ShortName);
        d.Hold(k, new CombatIntent(Move(North)));
        d.Run(110);
        Assert.Equal(S.RunningLeftDown, k.Controller.State is S.RunningLeftDown or S.RunningRightDown ? S.RunningLeftDown : k.Controller.State);

        var e = new CombatDriver();
        var x = e.Add(Vector3.Zero, 0);
        var y = e.Add(new Vector3(0, 0, 25), 0, team: 1);                       // running away from her
        e.Hold(x, new CombatIntent(Move(North, sprint: true))).Hold(y, new CombatIntent(Move(North)));
        e.RunUntil(() => e.World.Tick > 40 && Vector2.Distance(x.Ground, y.Ground) < 18);
        e.Scripts[x.Id] = t => new CombatIntent(Move(North), Punch: true);
        e.Run(1);
        Assert.InRange(Vector2.Distance(x.Ground, y.Ground), 7, 20);
        Assert.Equal("KONCOMrun_tkl_bk_p", x.Controller.Animation.ShortName);
        Assert.Equal("KONCOMrun_tkl_bk_p_tgt", y.Controller.Animation.ShortName);
    }

    [Fact]
    public void A_thrown_victim_hit_by_someone_else_takes_the_damage_and_the_throw_goes_on()
    {
        var (d, k, v) = Grab(10);
        d.Run(103);                                                             // throw_fw_p_tgt is invulnerable for frames 0–103
        Assert.False(v.Controller.Invulnerable);
        var other = d.Add(v.Position + new Vector3(12, 0, 0), -MathF.PI / 2, team: 2);   // to the victim's side, facing it
        other.Controller.TryStart(T.Punch, force: true);
        HitEvent? hit = null;
        d.Run(20, w => hit ??= w.Hits.FirstOrDefault(h => h.Attacker == other));
        Assert.NotNull(hit);
        Assert.Null(hit.Reaction);
        Assert.Equal("KONCOMthrow_fw_p_tgt", v.Controller.Animation.ShortName);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~CombatRealDataTests|FullyQualifiedName~ThrowTests"`
Expected: the build FAILS with `error CS0117: 'HitOutcome' does not contain a definition for 'Thrown'`,
`error CS0103: The name 'Throws' does not exist in the current context` and `error CS1061: 'Fighter' does not contain a
definition for 'ThrownBy'`.

- [ ] **Step 3: Change `src/OniNextgen.Simulation/AttackInput.cs`**

In `src/OniNextgen.Simulation/AttackInput.cs`, replace:
```csharp
        if (IsLink(type)) blend = Settings.LinkBlend;
```
with:
```csharp
        if (IsLink(type)) blend = Settings.LinkBlend;
        // R-Throw: forward + punch/kick standing (or in the first run step), or punch/kick while running, throws when it can.
        bool standingThrow = type is AnimationType.PunchForward or AnimationType.KickForward
                             && C.State is AnimationState.Standing or AnimationState.RunStart;
        bool runningThrow = type is AnimationType.RunPunch or AnimationType.RunKick;
        if ((standingThrow || runningThrow) && Throws.TryThrow(_fighter, p.Kick, runningThrow))
        {
            Pending = null;
            return;
        }
```

- [ ] **Step 4: Change `src/OniNextgen.Simulation/CombatWorld.cs`**

In `src/OniNextgen.Simulation/CombatWorld.cs`, replace:
```csharp
        foreach (var (attacker, victim, attack, part, frame) in _hitTest.Find(_fighters)) Apply(attacker, victim, attack, part, frame);
```
with:
```csharp
        foreach (var (attacker, victim, attack, part, frame) in _hitTest.Find(_fighters)) Apply(attacker, victim, attack, part, frame);
        foreach (var f in _fighters)
        {
            if (f.ThrownBy is not { } thrower || f.ApplySelfDamage() is not (> 0 and var damage)) continue;
            var part = new TramAttack(BoneMask.None, 0, AttackFlags.Unblockable, (ushort)damage, (ushort)f.Controller.PoseFrame,
                (ushort)f.Controller.PoseFrame, f.Controller.Animation.Type, 0, 0, 0, 0, 0);
            var hit = new HitEvent(Tick, thrower, f, f.Controller.Animation, part, f.Controller.PoseFrame, HitOutcome.Thrown, damage, null);
            thrower.LastHit = f.LastHit = hit;
            _hits.Add(hit);
        }
```

- [ ] **Step 5: Change `src/OniNextgen.Simulation/Fighter.cs`**

In `src/OniNextgen.Simulation/Fighter.cs`, replace:
```csharp
    /// <summary>Character collision (vertical cylinders): living fighters collide; the dead do not (R-Death).</summary>
    public bool Collides => Alive;
```
with:
```csharp
    /// <summary>
    /// Character collision (vertical cylinders): living fighters collide; the dead do not (R-Death), nor does a thrown
    /// victim until its animation ends (spec §3.1).
    /// </summary>
    public bool Collides => Alive && !Controller.Animation.Has(AnimationFlags.ThrowTarget);

    /// <summary>Who threw this fighter, while its thrown animation plays.</summary>
    public Fighter? ThrownBy => Controller.Animation.Has(AnimationFlags.ThrowTarget) ? _thrownBy : null;
```

In `src/OniNextgen.Simulation/Fighter.cs`, replace:
```csharp
    private readonly List<(Vector2 Direction, float Distance, int Tick)> _knocks = new();
```
with:
```csharp
    private readonly List<(Vector2 Direction, float Distance, int Tick)> _knocks = new();
    private Fighter? _thrownBy;
    private Vector2 _slide;
    private int _slideTicks, _selfDamageTransitions = -1, _selfDamageFrame = -1;
```

In `src/OniNextgen.Simulation/Fighter.cs`, replace:
```csharp
        Controller.Step(_move, World.Level);
```
with:
```csharp
        Controller.Step(_move, World.Level);
        if (_slideTicks > 0)
        {
            _slideTicks--;
            Controller.Push(_slide, World.Level);   // R-ThrowPlace: the victim slides to its spot over the blend
        }
```

In `src/OniNextgen.Simulation/Fighter.cs`, replace:
```csharp
            if (k >= 7) _knocks.RemoveAt(i);
        }
    }
```
with:
```csharp
            if (k >= 7) _knocks.RemoveAt(i);
        }
    }

    /// <summary>
    /// Thrown (R-ThrowPlace): the target animation (from the thrower's collection) starts at once, facing the thrower's
    /// facing plus the throw's angle, and the victim slides to its start spot over the blend.
    /// </summary>
    internal void BeThrown(Fighter thrower, MoveChoice target, float facing, Vector3 spot)
    {
        Attacks.Break();
        Controller.Hold(0);
        Controller.LandAs = null;
        _knocks.Clear();
        _staggerUntil = -1;
        int blend = MovementSet.BlendLength(target, Controller.Animation);
        Controller.Play(target.Animation, blend);
        Controller.SetFacing(facing);
        _thrownBy = thrower;
        _slideTicks = Math.Max(1, blend);
        _slide = new Vector2(spot.X - Position.X, spot.Z - Position.Z) / _slideTicks;
        EnterCombat();
    }

    /// <summary>
    /// Throw damage is in the victim's own animation (combat.md §8): each self-damage entry hurts once, on its frame.
    /// Returns the damage dealt this tick (0 when none).
    /// </summary>
    internal int ApplySelfDamage()
    {
        var a = Controller.Animation;
        int frame = Controller.PoseFrame;
        if (a.SelfDamage.Count == 0 || !Alive) return 0;
        if (Controller.Transitions == _selfDamageTransitions && frame == _selfDamageFrame) return 0;
        _selfDamageTransitions = Controller.Transitions;
        _selfDamageFrame = frame;
        int total = 0;
        foreach (var entry in a.SelfDamage)
            if (entry.Frame == frame) total += entry.Damage;
        total = Math.Min(total, Health);
        if (total == 0) return 0;
        Health -= total;
        EnterCombat();
        if (!Alive)
        {
            Attacks.Break();
            Controller.Hold(int.MaxValue);   // R-Death: the throw goes on and she stays down
        }
        return total;
    }
```

- [ ] **Step 6: Change `src/OniNextgen.Simulation/HitTest.cs`**

In `src/OniNextgen.Simulation/HitTest.cs`, replace:
```csharp
/// <summary>What happened to a hit (combat.md §4–5).</summary>
public enum HitOutcome { Hit, Blocked }
```
with:
```csharp
/// <summary>What happened to a hit (combat.md §4–5); Thrown is a throw's damage from the victim's own animation (§8).</summary>
public enum HitOutcome { Hit, Blocked, Thrown }
```

- [ ] **Step 7: Create `src/OniNextgen.Simulation/Throws.cs`**

Create `src/OniNextgen.Simulation/Throws.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Simulation;

/// <summary>Throw selection and placement (docs/formats/throws-and-inputs.md §5, R-Throw, R-ThrowPlace, R-ThrowSpace).</summary>
public static class Throws
{
    /// <summary>R-ThrowCone: the victim must be within this many degrees of the thrower's facing.</summary>
    public const float ConeDegrees = 45f;

    /// <summary>R-ThrowSide: the thrower within this many degrees of the victim's facing throws it from the front.</summary>
    public const float FrontDegrees = 90f;

    /// <summary>Both fighters stand on floors at most this far apart in height (the step height).</summary>
    public const float MaxFloorDifference = 4f;

    /// <summary>The standing or running throw type for a side and button.</summary>
    public static T Kind(bool running, bool front, bool kick) => (running, front, kick) switch
    {
        (false, true, false) => T.ThrowForwardPunch,
        (false, true, true) => T.ThrowForwardKick,
        (false, false, false) => T.ThrowBackwardPunch,
        (false, false, true) => T.ThrowBackwardKick,
        (true, true, false) => T.RunThrowForwardPunch,
        (true, true, true) => T.RunThrowForwardKick,
        (true, false, false) => T.RunThrowBackwardPunch,
        _ => T.RunThrowBackwardKick,
    };

    /// <summary>
    /// R-Throw: tries to throw the nearest opponent that the data allows (range, front/back, cone, floor, the victim's
    /// state having a target animation in the thrower's collection, not invulnerable, room for the victim at its start
    /// spot). Starts both animations when it can; false otherwise (the press becomes the direction or running attack).
    /// </summary>
    public static bool TryThrow(Fighter thrower, bool kick, bool running)
    {
        var c = thrower.Controller;
        var world = thrower.World;
        if (!c.OnFloor) return false;
        (Fighter Victim, MoveChoice Throw, MoveChoice Target, Vector3 Spot, float Distance)? best = null;
        foreach (var victim in world.Fighters)
        {
            if (victim == thrower || victim.Team == thrower.Team || !Throwable(victim)) continue;
            float distance = Vector2.Distance(thrower.Ground, victim.Ground);
            if (best is { } b && distance >= b.Distance) continue;
            if (thrower.BearingTo(victim) * 180f / MathF.PI > ConeDegrees) continue;
            if (MathF.Abs(victim.Position.Y - thrower.Position.Y) > MaxFloorDifference) continue;
            bool front = victim.BearingTo(thrower) * 180f / MathF.PI <= FrontDegrees;
            foreach (var choice in c.Moves.Candidates(c.State, Kind(running, front, kick), c.Varient))
            {
                if (choice.Animation.Throw is not { } info || distance > info.Distance) continue;
                if (!c.CanInterrupt && !choice.ReplaceAtomic) continue;
                var targets = c.Moves.Candidates(victim.Controller.State, info.TargetType, victim.Controller.Varient);
                if (targets.Count == 0) continue;
                var spot = Spot(thrower, info);
                if (!world.Level.Fits(spot, victim.Controller.Shape)) continue;   // R-ThrowSpace
                best = (victim, choice, targets[0], spot, distance);
                break;
            }
        }
        if (best is not { } t) return false;
        thrower.Controller.Play(t.Throw.Animation, MovementSet.BlendLength(t.Throw, c.Animation));
        t.Victim.BeThrown(thrower, t.Target, thrower.Facing + t.Throw.Animation.Throw!.Angle, t.Spot);
        thrower.EnterCombat();
        thrower.Attacks.Break();
        return true;
    }

    /// <summary>The victim's floor position at the start (R-ThrowPlace): the throw's x/z offset in the thrower's frame.</summary>
    public static Vector3 Spot(Fighter thrower, TramThrow info)
    {
        float sin = MathF.Sin(thrower.Facing), cos = MathF.Cos(thrower.Facing);
        var offset = new Vector2(info.Position.X * cos + info.Position.Z * sin, -info.Position.X * sin + info.Position.Z * cos)
                     * thrower.Controller.Settings.BodyScale;
        return thrower.Position + new Vector3(offset.X, 0, offset.Y);
    }

    private static bool Throwable(Fighter f)
    {
        var a = f.Controller.Animation;
        return f.Alive && f.Controller.OnFloor && !f.Controller.Invulnerable
               && !a.Has(AnimationFlags.ThrowSource) && !a.Has(AnimationFlags.ThrowTarget);
    }
}
```

- [ ] **Step 8: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~CombatRealDataTests|FullyQualifiedName~ThrowTests"`
Expected: PASS: 9 passed, 5 skipped (the 5 real-data tests are skipped here).

- [ ] **Step 9: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 392 passed and 27 skipped without the data; 419 passed and none skipped with it; the game builds with 0 errors.

- [ ] **Step 10: Run the real-data tests**

Run: `dotnet test --filter "FullyQualifiedName~CombatRealDataTests"`
Expected: PASS, 5 tests: Konoko throws a striker 10 units ahead with `KONCOMthrow_fw_p` and her own `KONCOMthrow_fw_p_tgt`,
the striker's start spot is (−0.67, 9.76) in her frame within 0.01, it takes 20 at frame 42 and ends FallenFront; every
throw pair of every placed class (more than 40) has an angle of 0 or π and y = target height − thrower height within 0.001.

- [ ] **Step 11: Commit**

```bash
git add src/OniNextgen.Simulation/AttackInput.cs \
  src/OniNextgen.Simulation/CombatWorld.cs \
  src/OniNextgen.Simulation/Fighter.cs \
  src/OniNextgen.Simulation/HitTest.cs \
  src/OniNextgen.Simulation/Throws.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/CombatRealDataTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/ThrowTests.cs \
  tests/OniNextgen.Formats.Tests/Support/CombatDriver.cs
git commit -m "Add throws: selection by the data, placement, throw damage" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```


### Task 10: The jump flip (R-FlipPhysics)

throws-and-inputs.md §6 (spec §7 item 7): there is no double jump; crouch pressed in the air is the jump flip,
reachable once the Fly animation has started (the Falling* states). By default it changes only the pose and the
collision shape: in the air the capsule's bottom follows the feet (`max(step height, toe offset)`; the flip tucks them
8.7 units up) and grows back only where it fits, and a capsule that comes to rest on something lands on it when the
floor is within its bottom. That clears ledges about 5 units higher than a plain jump (measured: 14 → 19). The option
`ControllerSettings.FlipLift` (off) restarts the jump-hold lift once per jump, for the feel sign-off.

**Files:**
- Modify: `src/OniNextgen.Simulation/CharacterController.cs`, `src/OniNextgen.Simulation/ControllerSettings.cs`
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/FlipTests.cs`

**Interfaces:**
- Consumes: Tasks 1–3: `MoveAnimation.ToeHeightAt`, `CharacterController` (`WantedType` air branch, `Start`, `LeaveGround`,
  `MoveInAir`, `UpdateShape`, `ShapeFor`), `CombatAnimations` (`KONOKOjump_fw_crouch` with toe heights).
- Produces:
  - `bool ControllerSettings.FlipLift { get; init; }` (false).
  - Crouch pressed in the air asks for `Flip`; the capsule bottom follows the toe heights in the air; landing reaches up to
    the capsule bottom when the capsule came to rest.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/FlipTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;
using S = OniNextgen.Formats.Templates.AnimationState;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The jump flip (throws-and-inputs.md §6, R-FlipPhysics).</summary>
public class FlipTests
{
    /// <summary>Runs 40 ticks, jumps (tap), and presses crouch <paramref name="crouchAfter"/> ticks later (null: no flip).</summary>
    private static ControllerDriver RunningJump(ICollisionWorld? world = null, int? crouchAfter = 8, ControllerSettings? settings = null,
        bool holdJump = false)
    {
        var d = new ControllerDriver(CombatAnimations.Konoko(), world, settings: settings);
        d.Run(Move(North), 40);
        d.Run(Move(North, jump: true), 1);
        for (int i = 1; i <= 120; i++)
            d.Run(Move(North, jump: holdJump && i <= 20, crouch: crouchAfter == i), 1);
        return d;
    }

    [Fact]
    public void Crouch_in_the_air_is_the_flip_once_the_fly_animation_has_started()
    {
        var d = RunningJump(crouchAfter: 3);   // pressed during the jump start (Flying*): buffered until the Fly starts
        var sequence = d.Sequence();
        Assert.Equal(new[] { "KONOKOjump_fw_start", "KONOKOjump_fw_idle", "KONOKOjump_fw_crouch" },
            sequence.SkipWhile(n => n != "KONOKOjump_fw_start").Take(3));
        Assert.Equal(S.FallingForward, CombatAnimations.Konoko().Animations.First(a => a.ShortName == "KONOKOjump_fw_idle").ToState);

        var late = RunningJump(crouchAfter: null);
        Assert.DoesNotContain("KONOKOjump_fw_crouch", late.Sequence());
    }

    [Fact]
    public void The_flip_tucks_the_feet_and_raises_the_capsule_bottom_while_airborne()
    {
        var d = new ControllerDriver(CombatAnimations.Konoko());
        d.Run(Move(North), 40).Run(Move(North, jump: true), 1).Run(Move(North), 8).Run(Move(North, crouch: true), 1);
        Assert.Equal("KONOKOjump_fw_crouch", d.Controller.Animation.ShortName);
        d.Run(Move(North), 10);                                      // flip frames 8–30 tuck the feet 8.7 up
        Assert.Equal(8.7f, d.Controller.Shape.Bottom, 3);
        Assert.True(d.Controller.Shape.Top >= 8.7f + 7f);
        d.RunUntil(Move(North), c => c.OnFloor);
        d.Idle(1);
        Assert.Equal(4f, d.Controller.Shape.Bottom);                // on the ground the capsule floats at the step height again
    }

    [Fact]
    public void A_flip_clears_a_ledge_about_five_units_higher_than_a_plain_jump()
    {
        static BoxCollisionWorld Ledge(float height) =>
            BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 44), new Vector3(50, height, 1000));
        Assert.Equal(14f, RunningJump(Ledge(14), crouchAfter: null).Controller.Position.Y);   // a tap jump clears 14
        Assert.Equal(0f, RunningJump(Ledge(17), crouchAfter: null).Controller.Position.Y);    // but not 17
        var flip = RunningJump(Ledge(17));
        Assert.Equal(17f, flip.Controller.Position.Y);                                       // the flip lands on top
        Assert.True(flip.Controller.OnFloor);
    }

    [Fact]
    public void FlipLift_is_off_by_default_and_restarts_the_jump_hold_once_when_on()
    {
        float Apex(ControllerSettings? settings)
        {
            var d = new ControllerDriver(CombatAnimations.Konoko(), settings: settings);
            d.Run(Move(North), 40).Run(Move(North, jump: true), 1);
            float apex = 0;
            for (int i = 1; i <= 120; i++)
            {
                d.Run(Move(North, jump: i <= 45, crouch: i == 26), 1);   // jump held throughout; the flip after the hold's 20 ticks
                apex = MathF.Max(apex, d.Controller.Position.Y);
            }
            return apex;
        }
        float plain = Apex(null), lifted = Apex(new ControllerSettings { FlipLift = true });
        Assert.False(new ControllerSettings().FlipLift);
        Assert.Equal(18.64f, plain, 1);                                   // the held jump's peak (movement.md §5.2)
        Assert.True(lifted > plain + 1.5f, $"apex {plain:0.0} without, {lifted:0.0} with the lift");
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~FlipTests"`
Expected: the build FAILS with `error CS0117: 'ControllerSettings' does not contain a definition for 'FlipLift'`.

- [ ] **Step 3: Change `src/OniNextgen.Simulation/CharacterController.cs`**

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
    private int _airTicks;
```
with:
```csharp
    private int _airTicks;
    private bool _flipLifted;
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
            return VerticalVelocity < 0 && ApexY - Position.Y > Settings.Air.SafeFallHeight
                ? T.FallingFlail
                : new Request(T.Fly, Passive: true);
```
with:
```csharp
        {
            if (crouchPressed) return T.Flip;   // the jump flip (movement.md §1.2, throws-and-inputs.md §6): only from Falling*
            return VerticalVelocity < 0 && ApexY - Position.Y > Settings.Air.SafeFallHeight
                ? T.FallingFlail
                : new Request(T.Fly, Passive: true);
        }
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
        if (type is T.CrouchForward or T.CrouchBack or T.CrouchLeft or T.CrouchRight or T.Crouch) _crouchBuffer = 0;   // a plain crouch uses up the press (no late roll)
```
with:
```csharp
        if (type is T.CrouchForward or T.CrouchBack or T.CrouchLeft or T.CrouchRight or T.Crouch or T.Flip) _crouchBuffer = 0;
        if (type == T.Flip && Settings.FlipLift && !_flipLifted)
        {
            // R-FlipPhysics option: the flip restarts the jump-hold lift once per jump (off by default).
            _flipLifted = true;
            _airTicks = 0;
            _jetpack = true;
        }   // a plain crouch uses up the press (no late roll)
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
        OnFloor = false;
```
with:
```csharp
        OnFloor = false;
        _flipLifted = false;
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
        // Landing: a floor between where the feet were and where they are now.
        if (world.FindFloor(Position, startY - Position.Y, 0) is { } floorY) Land(floorY, intent);
```
with:
```csharp
        // Landing: a floor between where the feet were and where they are now; when the capsule came to rest on
        // something (a ledge cleared with the feet tucked up, R-FlipPhysics), a floor up to its bottom.
        float above = moved.HitFloor ? MathF.Max(startY - Position.Y, Shape.Bottom) : startY - Position.Y;
        if (world.FindFloor(Position, above, 0) is { } floorY) Land(floorY, intent);
```

In `src/OniNextgen.Simulation/CharacterController.cs`, replace:
```csharp
    /// <summary>R-Capsule: the capsule's top follows the pelvis height, and grows back only where it fits.</summary>
    private void UpdateShape(ICollisionWorld world)
    {
        var wanted = ShapeFor(Animation.Heights[PoseFrame]);
        if (wanted.Top <= Shape.Top || world.Fits(Position, wanted)) Shape = wanted;
    }

    private CharacterShape ShapeFor(float pelvisHeight)
    {
        float bottom = Settings.StepUp, radius = Settings.Radius;
```
with:
```csharp
    /// <summary>
    /// R-Capsule: the capsule's top follows the pelvis height; in the air its bottom follows the feet (R-FlipPhysics: the
    /// flip tucks them up). It grows back (top up, bottom down) only where it fits.
    /// </summary>
    private void UpdateShape(ICollisionWorld world)
    {
        var wanted = ShapeFor(Animation.Heights[PoseFrame], OnFloor ? 0 : Animation.ToeHeightAt(PoseFrame));
        if ((wanted.Top <= Shape.Top && wanted.Bottom >= Shape.Bottom) || world.Fits(Position, wanted)) Shape = wanted;
    }

    private CharacterShape ShapeFor(float pelvisHeight, float toeHeight = 0)
    {
        float bottom = MathF.Max(Settings.StepUp, toeHeight * Settings.BodyScale), radius = Settings.Radius;
```

- [ ] **Step 4: Change `src/OniNextgen.Simulation/ControllerSettings.cs`**

In `src/OniNextgen.Simulation/ControllerSettings.cs`, replace:
```csharp
    public AirPhysics Air { get; init; } = AirPhysics.Konoko;
```
with:
```csharp
    public AirPhysics Air { get; init; } = AirPhysics.Konoko;

    /// <summary>
    /// R-FlipPhysics option: a flip restarts the jump-hold lift once per jump ("higher and farther", tutorial). Off: the
    /// flip only tucks the body and the capsule (the faithful default, spec §7 item 7).
    /// </summary>
    public bool FlipLift { get; init; }
```

- [ ] **Step 5: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~FlipTests"`
Expected: PASS: 4 passed.

- [ ] **Step 6: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 396 passed and 27 skipped without the data; 423 passed and none skipped with it; the game builds with 0 errors.

- [ ] **Step 7: Check that movement has not regressed**

Run: `WALK_HEADLESS=1 bash scripts/walk-check.sh`
Expected: 30 lines (28 walks and 2 stair climbs), each `… ok · …` with `0 inside · 0 unsupported`, exit code 0: movement has
not regressed (the numbers equal milestone 3's, e.g. AE level 1 `travelled 175.6 units`, level 11 `longest fall 28.6`).

- [ ] **Step 8: Commit**

```bash
git add src/OniNextgen.Simulation/CharacterController.cs \
  src/OniNextgen.Simulation/ControllerSettings.cs \
  tests/OniNextgen.Formats.Tests/Simulation/FlipTests.cs
git commit -m "Add the jump flip: crouch in the air tucks the body and the capsule" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```


### Task 11: The player brain and the soft lock

Spec §1 and §3.2: the player's controls (forward/right axes, camera yaw, buttons) become a combat intent. The
soft lock takes the nearest living opponent within 40 units and ±60° of Konoko's facing; it is kept out of the cone, and
for 30 ticks after it leaves the range (up to 1.25 × range), and dropped at once when the target dies or leaves the
world. Locked, W goes toward the target, S away from it and A/D around it (`MovementIntent.FromHeading`) and the intent
names the target, so she faces it (Task 2) and her attacks start toward it (Task 5). Without a target the controls are
camera-relative as in milestone 3.

**Files:**
- Create: `src/OniNextgen.Simulation/PlayerBrain.cs`
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/PlayerBrainTests.cs`

**Interfaces:**
- Consumes: Tasks 2, 4: `MovementIntent.FromCamera/FromHeading`, `CombatIntent`, `IBrain`, `Fighter.Toward/BearingTo/Alive/Team`,
  `CombatWorld.Fighters`.
- Produces:
  - `readonly record struct PlayerInput(float Forward, float Right, float CameraYaw, bool Walk = false, bool Sprint = false,
    bool Jump = false, bool Crouch = false, bool Punch = false, bool Kick = false)`.
  - `sealed record LockSettings` (`bool Enabled` = true, `float Range` = 40, `float ConeDegrees` = 60, `float KeepRangeFactor` = 1.25,
    `int KeepTicks` = 30, `float MaxHeightDifference` = 20).
  - `sealed class PlayerBrain(LockSettings? settings = null) : IBrain`: `LockSettings Settings { get; set; }`,
    `PlayerInput Input { get; set; }`, `Fighter? LockTarget`.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/PlayerBrainTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The player's brain and the soft lock (spec §1, §3.2).</summary>
public class PlayerBrainTests
{
    private static (CombatDriver D, Fighter Konoko, PlayerBrain Brain) Player()
    {
        var d = new CombatDriver();
        var k = d.Add(Vector3.Zero, 0);
        var brain = new PlayerBrain();
        k.Brain = brain;
        return (d, k, brain);
    }

    private static void AssertClose(Vector2 expected, Vector2 actual) =>
        Assert.True(Vector2.Distance(expected, actual) < 1e-3f, $"expected {expected}, got {actual}");

    [Fact]
    public void Without_an_opponent_in_range_the_controls_are_camera_relative()
    {
        var (d, k, brain) = Player();
        d.Add(new Vector3(0, 0, 60), MathF.PI, team: 1);                    // out of range
        brain.Input = new PlayerInput(Forward: 1, Right: 0, CameraYaw: MathF.PI / 2, Punch: true);
        var intent = brain.Think(d.World, k);
        Assert.Null(intent.Target);
        AssertClose(MovementIntent.FromCamera(1, 0, MathF.PI / 2), intent.Move.Direction);
        Assert.True(intent.Punch);
    }

    [Fact]
    public void An_opponent_in_front_and_in_range_is_locked_and_WASD_become_relative_to_it()
    {
        var (d, k, brain) = Player();
        var foe = d.Add(new Vector3(20, 0, 20), 0, team: 1);                // 45° to her left, 28 away
        brain.Input = new PlayerInput(1, 0, CameraYaw: 1.3f);              // the camera does not matter now
        var toward = brain.Think(d.World, k);
        Assert.Same(foe, toward.Target);
        AssertClose(Vector2.Normalize(new Vector2(1, 1)), toward.Move.Direction);
        brain.Input = new PlayerInput(-1, 0, 1.3f);
        AssertClose(-Vector2.Normalize(new Vector2(1, 1)), brain.Think(d.World, k).Move.Direction);
        brain.Input = new PlayerInput(0, 1, 1.3f);                          // D circles clockwise seen from above
        AssertClose(Vector2.Normalize(new Vector2(-1, 1)), brain.Think(d.World, k).Move.Direction);
    }

    [Fact]
    public void Opponents_behind_her_far_away_dead_or_on_her_team_are_not_locked_and_the_nearest_wins()
    {
        var (d, k, brain) = Player();
        d.Add(new Vector3(0, 0, -15), 0, team: 1);                          // behind
        d.Add(new Vector3(0, 0, 45), MathF.PI, team: 1);                    // beyond 40
        d.Add(new Vector3(5, 0, 15), MathF.PI, team: 0);                    // a teammate
        var dead = d.Add(new Vector3(0, 0, 10), MathF.PI, team: 1, health: 0);
        Assert.False(dead.Alive);
        Assert.Null(brain.Think(d.World, k).Target);

        var far = d.Add(new Vector3(-10, 0, 30), MathF.PI, team: 1);
        var near = d.Add(new Vector3(8, 0, 20), MathF.PI, team: 1);
        Assert.Same(near, brain.Think(d.World, k).Target);
        Assert.NotSame(far, brain.LockTarget);
    }

    [Fact]
    public void A_lock_is_kept_out_of_the_cone_and_for_a_moment_out_of_range_then_dropped()
    {
        var (d, k, brain) = Player();
        var foe = d.Add(new Vector3(0, 0, 30), MathF.PI, team: 1);
        Assert.Same(foe, brain.Think(d.World, k).Target);
        k.Controller.SetFacing(MathF.PI);                                   // turned away: still locked
        Assert.Same(foe, brain.Think(d.World, k).Target);

        d.Hold(foe, new CombatIntent(new MovementIntent(new Vector2(0, 1))));   // it runs away
        k.Brain = IdleBrain.Instance;
        int ticks = 0;
        while (Vector2.Distance(k.Ground, foe.Ground) <= 40) { d.Run(1); ticks++; }
        Assert.Same(foe, brain.Think(d.World, k).Target);                   // just out of range: kept
        bool dropped = false;
        for (int i = 0; i < 40 && !dropped; i++)
        {
            d.Run(1);
            dropped = brain.Think(d.World, k).Target is null;
        }
        Assert.True(dropped, "the lock should drop once the target is gone for a while");
    }

    [Fact]
    public void Locked_on_she_faces_the_target_and_S_backs_away_from_it()
    {
        var (d, k, brain) = Player();
        var foe = d.Add(new Vector3(20, 0, 20), MathF.PI, team: 1);
        brain.Input = new PlayerInput(-1, 0, 0);
        d.Run(30);
        Assert.Same(foe, brain.LockTarget);
        Assert.InRange(k.Facing, MathF.PI / 4 - 0.03f, MathF.PI / 4 + 0.03f);   // facing the foe at about 45° (the back run drifts a little)
        Assert.StartsWith("KONOKOrun_bk", k.Controller.Animation.ShortName);
        Assert.True(Vector2.Distance(k.Ground, foe.Ground) > 33);            // from 28, straight away from it
    }

    [Fact]
    public void A_target_removed_from_the_world_is_dropped_at_once()
    {
        var (d, k, brain) = Player();
        var foe = d.Add(new Vector3(0, 0, 20), MathF.PI, team: 1);
        Assert.Same(foe, brain.Think(d.World, k).Target);
        d.World.Remove(foe);                                                // cleared (X) while locked on
        Assert.Null(brain.Think(d.World, k).Target);
        Assert.Null(brain.LockTarget);
    }

    [Fact]
    public void The_lock_can_be_switched_off()
    {
        var (d, k, brain) = Player();
        d.Add(new Vector3(0, 0, 20), MathF.PI, team: 1);
        brain.Settings = new LockSettings { Enabled = false };
        Assert.Null(brain.Think(d.World, k).Target);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~PlayerBrainTests"`
Expected: the build FAILS with `error CS0246: The type or namespace name 'PlayerBrain' could not be found`.

- [ ] **Step 3: Create `src/OniNextgen.Simulation/PlayerBrain.cs`**

Create `src/OniNextgen.Simulation/PlayerBrain.cs`:
```csharp
using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>
/// One tick of the player's controls: forward/right (−1..1, W/S and D/A), the camera yaw (Godot's convention, see
/// <see cref="MovementIntent.FromCamera"/>) and the held buttons (left mouse = punch, right mouse = kick).
/// </summary>
public readonly record struct PlayerInput(float Forward, float Right, float CameraYaw, bool Walk = false, bool Sprint = false,
    bool Jump = false, bool Crouch = false, bool Punch = false, bool Kick = false);

/// <summary>Soft-lock tuning (spec §1, §3.2), in Oni units, degrees and ticks.</summary>
public sealed record LockSettings
{
    public bool Enabled { get; init; } = true;

    /// <summary>Combat range: an opponent this close (horizontally) can be locked (the farthest running attacks reach about 35).</summary>
    public float Range { get; init; } = 40f;

    /// <summary>A new target must be within this many degrees of her facing ("in front of her").</summary>
    public float ConeDegrees { get; init; } = 60f;

    /// <summary>A locked target is kept up to this multiple of the range…</summary>
    public float KeepRangeFactor { get; init; } = 1.25f;

    /// <summary>…and for this many ticks after it left it (the lock is kept for a short time once chosen).</summary>
    public int KeepTicks { get; init; } = 30;

    /// <summary>Targets more than this far above or below her feet are ignored (another floor).</summary>
    public float MaxHeightDifference { get; init; } = 20f;
}

/// <summary>
/// The player's brain (spec §3.2): turns the controls into a combat intent. Without a target, directions are relative to
/// the camera (milestone 3). With the soft lock, the nearest living opponent in combat range and in front of her becomes
/// the target: she faces it, and W/A/S/D go toward it, around it and away from it, so Oni's direction attacks and throws
/// work as designed.
/// </summary>
public sealed class PlayerBrain(LockSettings? settings = null) : IBrain
{
    private int _outOfRangeTicks;

    public LockSettings Settings { get; set; } = settings ?? new LockSettings();

    /// <summary>The controls of the next tick (the host sets them before each world step).</summary>
    public PlayerInput Input { get; set; }

    /// <summary>The current soft-lock target, if any.</summary>
    public Fighter? LockTarget { get; private set; }

    public CombatIntent Think(CombatWorld world, Fighter self)
    {
        LockTarget = Settings.Enabled ? ChooseTarget(world, self) : null;
        var i = Input;
        var direction = LockTarget is { } target
            ? MovementIntent.FromHeading(i.Forward, i.Right, self.Toward(target))
            : MovementIntent.FromCamera(i.Forward, i.Right, i.CameraYaw);
        return new CombatIntent(new MovementIntent(direction, i.Walk, i.Sprint, i.Jump, i.Crouch), i.Punch, i.Kick, LockTarget);
    }

    private Fighter? ChooseTarget(CombatWorld world, Fighter self)
    {
        if (LockTarget is { } kept && Lockable(world, self, kept))
        {
            float distance = Vector2.Distance(self.Ground, kept.Ground);
            _outOfRangeTicks = distance <= Settings.Range ? 0 : _outOfRangeTicks + 1;
            if (distance <= Settings.Range * Settings.KeepRangeFactor && _outOfRangeTicks <= Settings.KeepTicks) return kept;
        }
        _outOfRangeTicks = 0;
        Fighter? best = null;
        float bestDistance = float.MaxValue;
        foreach (var other in world.Fighters)
        {
            if (!Lockable(world, self, other)) continue;
            float distance = Vector2.Distance(self.Ground, other.Ground);
            if (distance > Settings.Range || distance >= bestDistance) continue;
            if (self.BearingTo(other) * 180f / MathF.PI > Settings.ConeDegrees) continue;
            best = other;
            bestDistance = distance;
        }
        return best;
    }

    /// <summary>A living opponent still in the world (a cleared partner drops out at once), on about the same floor.</summary>
    private bool Lockable(CombatWorld world, Fighter self, Fighter other) =>
        other != self && other.Alive && other.Team != self.Team && world.Fighters.Contains(other)
        && MathF.Abs(other.Position.Y - self.Position.Y) <= Settings.MaxHeightDifference;
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~PlayerBrainTests"`
Expected: PASS: 7 passed.

- [ ] **Step 5: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 403 passed and 27 skipped without the data; 430 passed and none skipped with it; the game builds with 0 errors.

- [ ] **Step 6: Commit**

```bash
git add src/OniNextgen.Simulation/PlayerBrain.cs \
  tests/OniNextgen.Formats.Tests/Simulation/PlayerBrainTests.cs
git commit -m "Add the player brain with the soft lock" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```


### Task 12: The sparring brain

Spec §3.1 and Done-when 5: a simple, readable, deterministic fighter. It locks on the nearest opponent of another
team, approaches until one of its own attacks reaches (the data's reach, plus a body), then attacks with a single move
or a combo of its class (punch, kick, the punch and kick combos, forward attacks, the sweep; presses timed into each
combo animation), sometimes attacks while running, keeps stepping between attacks (circling, in and out), and for each
of its opponent's attacks decides once whether to guard (chance 0.25 + 0.5 × (1 − aggression)): the guard intent raises
the block animation (`CombatIntent.Guard`). Knocked down, it lies for the class's dazed time, then gets up the first way
its class can (R-Getup: Run, the turns, RunBackwards, Kick, GetupKickBack, Punch; comguys always kick). Passive: it faces
its opponent in its combat stance (which blocks) and never attacks or moves.

**Files:**
- Create: `src/OniNextgen.Simulation/SparringBrain.cs`
- Modify: `src/OniNextgen.Simulation/Brains.cs`, `src/OniNextgen.Simulation/Fighter.cs`
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/SparringBrainTests.cs`

**Interfaces:**
- Consumes: Tasks 4–11: `IBrain`, `CombatIntent`, `Fighter` (`Target`, `Toward`, `Stats.DazedMin/Max`, `Moves`, `Controller`),
  `Reactions.StanceOf`, `MovementSet.Candidates`, `MoveAnimation.MaxReach/IsAttack/Attacks`, `CharacterController.TryStart/Hold/Group`.
- Produces:
  - `CombatIntent` gains `bool Guard = false` (last parameter); `Fighter.Prepare` raises and holds the block while it is set.
  - `sealed record SparringSettings` (`bool Passive`, `float Aggression` = 0.5, `float SightRange` = 300, `int Seed` = 1).
  - `sealed class SparringBrain(SparringSettings? settings = null) : IBrain`: `const float TargetRadius = 3`,
    `static readonly IReadOnlyList<AnimationType> GetupOrder`, `SparringSettings Settings { get; set; }`, `string Activity`.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/SparringBrainTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The sparring partner (spec §3.1, Done-when 5) on Konoko's synthetic set.</summary>
public class SparringBrainTests
{
    private static (CombatDriver D, Fighter Konoko, Fighter Partner, SparringBrain Brain) Spar(float distance, SparringSettings settings,
        FighterSetup? partner = null)
    {
        var d = new CombatDriver();
        var k = d.Add(Vector3.Zero, 0);
        var p = d.Add(new Vector3(0, 0, distance), MathF.PI, team: 1, setup: partner);
        var brain = new SparringBrain(settings);
        p.Brain = brain;
        return (d, k, p, brain);
    }

    [Fact]
    public void It_walks_up_and_fights_back_with_its_own_moves()
    {
        var (d, k, p, brain) = Spar(60, new SparringSettings { Aggression = 1 });
        var attacks = new HashSet<string>();
        bool approached = false;
        d.Run(900, _ =>
        {
            if (p.Controller.Animation.IsAttack) attacks.Add(p.Controller.Animation.ShortName);
            approached |= brain.Activity == "approaching";
        });
        Assert.True(approached);
        Assert.True(k.Health < 200, "Konoko should have been hurt");
        Assert.True(attacks.Count >= 3, $"attacks used: {string.Join(", ", attacks)}");
        Assert.Same(k, p.Target);
    }

    [Fact]
    public void A_passive_partner_never_attacks_or_moves_but_faces_her_and_blocks()
    {
        var (d, k, p, brain) = Spar(12, new SparringSettings { Passive = true });
        d.Run(120);
        Assert.Equal(new Vector3(0, 0, 12), p.Position);
        d.Scripts[k.Id] = t => new CombatIntent(MovementIntent.None, Punch: t % 40 == 0, Target: p);
        var outcomes = new List<HitOutcome>();
        d.Run(400, w => outcomes.AddRange(w.Hits.Where(h => h.Attacker == k).Select(h => h.Outcome)));
        Assert.Equal(200, k.Health);
        Assert.NotEmpty(outcomes);
        Assert.All(outcomes, o => Assert.Equal(HitOutcome.Blocked, o));
        Assert.Equal("guarding (passive)", brain.Activity);
    }

    [Fact]
    public void Knocked_down_it_lies_dazed_for_its_class_time_then_gets_up_the_first_way_it_can()
    {
        var dazed = CombatDriver.Konoko;
        var setup = new FighterSetup
        {
            Name = "dazed", Moves = dazed.Moves, Shape = dazed.Shape, Stats = CombatStats.Konoko with { DazedMin = 40, DazedMax = 40 },
        };
        var (d, k, p, brain) = Spar(30, new SparringSettings { Passive = true }, setup);
        p.Controller.TryStart(T.KnockdownHead, force: true);
        int lying = 0, up = 0;
        d.Run(150, w =>
        {
            if (lying == 0 && p.Controller.Animation.ShortName == "KONCOMfallen_back") lying = w.Tick;
            if (up == 0 && p.Controller.Animation.ShortName == "KONCOMgetup_fw") up = w.Tick;
        });
        // It sees itself lying from the next tick on, waits its 40 dazed ticks, then gets up the R-Getup way (Run first).
        Assert.Equal(lying + 1 + 40, up);

        // A class without the movement get-ups (like the comguys) gets up kicking.
        var kicker = new FighterSetup
        {
            Name = "kicker", Shape = dazed.Shape, Stats = setup.Stats,
            Moves = new MovementSet(dazed.Moves.Animations.Where(a => !(a.FromState == S.FallenBack && !a.IsAttack && a.Type != T.HitFallen && a.Type != T.Stand))),
        };
        var (e, x, y, _) = Spar(30, new SparringSettings { Passive = true }, kicker);
        y.Controller.TryStart(T.KnockdownHead, force: true);
        var played = new List<string>();
        e.Run(150, _ => played.Add(y.Controller.Animation.ShortName));
        Assert.Contains("KONCOMgetup_kick_fw", played);
    }

    [Fact]
    public void A_cautious_partner_blocks_some_of_her_attacks()
    {
        var (d, k, p, _) = Spar(12, new SparringSettings { Aggression = 0, Seed = 3 });
        d.Scripts[k.Id] = t => new CombatIntent(MovementIntent.None, Punch: t % 45 == 0, Target: p);
        var outcomes = new List<HitOutcome>();
        d.Run(900, w => outcomes.AddRange(w.Hits.Where(h => h.Attacker == k).Select(h => h.Outcome)));
        Assert.Contains(HitOutcome.Blocked, outcomes);
    }

    [Fact]
    public void A_guard_intent_raises_the_block_and_lowers_it_when_released()
    {
        var (d, k, p, _) = Spar(30, new SparringSettings { Passive = true });
        p.Brain = new DelegateBrain((w, self) => new CombatIntent(MovementIntent.None, Target: k, Guard: w.Tick <= 40));
        var played = new List<string>();
        d.Run(60, _ => played.Add(p.Controller.Animation.ShortName));
        Assert.Equal("KONCOMblock1", played[0]);
        Assert.All(played.Skip(6).Take(34), n => Assert.Equal("KONCOMblock1_id", n));   // held while guarding
        Assert.Contains("KONCOMblock1_end", played.Skip(40));
    }

    [Fact]
    public void When_its_opponent_dies_it_stops_and_it_takes_on_the_next_one()
    {
        var (d, k, p, brain) = Spar(20, new SparringSettings { Aggression = 1 });
        d.Run(30);
        d.World.Remove(k);
        var corpse = d.Add(new Vector3(0, 0, 0), 0, health: 0);                 // a dead body where she stood
        d.Run(60);
        Assert.Equal("idle", brain.Activity);
        Assert.Null(p.Target);
        var next = d.Add(new Vector3(40, 0, 20), -MathF.PI / 2);
        d.Run(5);
        Assert.Same(next, p.Target);
        Assert.False(corpse.Alive);
    }

    [Fact]
    public void The_same_seed_fights_the_same_fight()
    {
        static List<(Vector3, string, int)> Fight()
        {
            var (d, k, p, _) = Spar(40, new SparringSettings { Aggression = 0.7f, Seed = 9 });
            k.Brain = new SparringBrain(new SparringSettings { Aggression = 0.4f, Seed = 4 });
            var trace = new List<(Vector3, string, int)>();
            d.Run(900, w => trace.AddRange(w.Fighters.Select(f => (f.Position, f.Controller.Animation.Name, f.Health))));
            return trace;
        }
        var first = Fight();
        Assert.Equal(first, Fight());
        Assert.Contains(first, e => e.Item3 < 200);                         // and they did fight
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~SparringBrainTests"`
Expected: the build FAILS with `error CS0246: The type or namespace name 'SparringSettings' could not be found`
(and `'SparringBrain'`).

- [ ] **Step 3: Change `src/OniNextgen.Simulation/Brains.cs`**

In `src/OniNextgen.Simulation/Brains.cs`, replace:
```csharp
/// states; the fighter finds presses itself) and the soft-lock target, which the fighter keeps facing.
/// </summary>
public readonly record struct CombatIntent(MovementIntent Move, bool Punch = false, bool Kick = false, Fighter? Target = null)
```
with:
```csharp
/// states; the fighter finds presses itself) and the soft-lock target, which the fighter keeps facing. Guard (for AI
/// brains) raises the block animation while held, so its block flag stops attacks from the front.
/// </summary>
public readonly record struct CombatIntent(MovementIntent Move, bool Punch = false, bool Kick = false, Fighter? Target = null,
    bool Guard = false)
```

- [ ] **Step 4: Change `src/OniNextgen.Simulation/Fighter.cs`**

In `src/OniNextgen.Simulation/Fighter.cs`, replace:
```csharp
        Attacks.Update(intent, _move);
```
with:
```csharp
        Attacks.Update(intent, _move);
        if (intent.Guard && Alive && !Controller.Animation.IsAttack)
        {
            // Hold the block up: start it where the state has one, then keep its loop going for another tick.
            if (CharacterController.Group(Controller.State) != CharacterController.StateGroup.Blocking) Controller.TryStart(T.Block);
            if (CharacterController.Group(Controller.State) == CharacterController.StateGroup.Blocking && Controller.HoldTicks <= 1)
                Controller.Hold(1, T.Block);
        }
```

- [ ] **Step 5: Create `src/OniNextgen.Simulation/SparringBrain.cs`**

Create `src/OniNextgen.Simulation/SparringBrain.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Simulation;

/// <summary>Sparring-partner tuning (spec §3.2: passive mode and aggression).</summary>
public sealed record SparringSettings
{
    /// <summary>Passive: faces its opponent in its combat stance (so it blocks) and never attacks or moves.</summary>
    public bool Passive { get; init; }

    /// <summary>0 = cautious (long pauses between attacks, blocks often), 1 = relentless.</summary>
    public float Aggression { get; init; } = 0.5f;

    /// <summary>Opponents farther than this (units) are ignored.</summary>
    public float SightRange { get; init; } = 300f;

    public int Seed { get; init; } = 1;
}

/// <summary>
/// A simple, readable rule-based fighter (spec §3.1 "SparringBrain", §7 item 1): it locks on to the nearest opponent,
/// walks up until one of its attacks reaches (the attack ring and maximum reach of the data), attacks with a single move
/// or a combo of its class, sometimes stands its ground in its combat stance when the opponent attacks (so the passive
/// block works), and after a knockdown lies dazed for the class's random time before getting up the first way it can
/// (R-Getup). Deterministic: its choices come from a seeded random generator.
/// </summary>
public sealed class SparringBrain : IBrain
{
    /// <summary>A body this wide is added to an attack's reach when judging whether it can hit (units).</summary>
    public const float TargetRadius = 3f;

    /// <summary>R-Getup's order (combat.md §4.2): comguys, who lack the first ones, always get up kicking.</summary>
    public static readonly IReadOnlyList<T> GetupOrder =
        new[] { T.Run, T.StandingTurnLeft, T.StandingTurnRight, T.RunBackwards, T.Kick, T.GetupKickBack, T.Punch };

    private readonly Random _random;
    private readonly Queue<(int Tick, bool Kick, MoveDirection Direction, bool Crouch)> _presses = new();
    private int _nextAttack, _guardUntil, _getUpAt = -1, _stepUntil, _judged = -1;
    private MoveDirection _step;

    public SparringBrain(SparringSettings? settings = null)
    {
        Settings = settings ?? new SparringSettings();
        _random = new Random(Settings.Seed);
    }

    public SparringSettings Settings { get; set; }

    /// <summary>What it is doing, for the overlay.</summary>
    public string Activity { get; private set; } = "idle";

    public CombatIntent Think(CombatWorld world, Fighter self)
    {
        int tick = world.Tick;
        var target = Nearest(world, self);
        if (Reactions.StanceOf(self.Controller) == Stance.Fallen) return GetUp(world, self, target);
        _getUpAt = -1;
        if (target is null)
        {
            Activity = "idle";
            return CombatIntent.None;
        }
        float distance = Vector2.Distance(self.Ground, target.Ground);
        if (Settings.Passive)
        {
            Activity = "guarding (passive)";
            return Stand(target);
        }
        if (_presses.Count > 0)
        {
            if (tick < _presses.Peek().Tick) return Stand(target);
            var (_, kick, direction, crouch) = _presses.Dequeue();
            return new CombatIntent(new MovementIntent(Toward(self, direction), Crouch: crouch), !kick, kick, target);
        }
        if (tick < _guardUntil) return Guard(target);
        // Each of the opponent's attacks gets one decision: guard against it, or carry on.
        if (Threatened(self, target, distance) && _judged != target.Controller.Transitions)
        {
            _judged = target.Controller.Transitions;
            if (_random.NextDouble() < BlockChance)
            {
                Activity = "guarding";
                _guardUntil = tick + target.Controller.Animation.FrameCount - target.Controller.Frame;
                return Guard(target);
            }
        }
        bool running = CharacterController.Group(self.Controller.State) == CharacterController.StateGroup.Running;
        if (running && tick >= _nextAttack && Reach(self, T.RunPunch, self.Controller.State) is { } runReach && distance <= runReach
            && _random.NextDouble() < RunningAttackChance)
        {
            Activity = "running attack";
            _nextAttack = tick + Cooldown();
            bool kick = _random.Next(2) == 0;
            return new CombatIntent(new MovementIntent(Toward(self, MoveDirection.Forward)), Punch: !kick, Kick: kick, Target: target);
        }
        if (tick >= _nextAttack && Choose(self, distance) is { } plan)
        {
            Activity = plan.Name;
            int at = tick;
            foreach (var press in plan.Presses) _presses.Enqueue((at + press.Delay, press.Kick, press.Direction, press.Crouch));
            _nextAttack = tick + plan.Length + Cooldown();
            return Think(world, self);
        }
        float close = Options(self).Where(o => o.Reach > 0).Select(o => o.Reach).DefaultIfEmpty(0).Min();
        if (distance > Math.Max(close, 9))
        {
            Activity = "approaching";
            return new CombatIntent(new MovementIntent(Toward(self, MoveDirection.Forward), Sprint: distance > 60), Target: target);
        }
        // Between attacks it keeps moving (circling, stepping in and out), so it blocks only when it chooses to guard.
        if (tick >= _stepUntil)
        {
            _step = (MoveDirection)_random.Next(5);   // None, Forward, Back, Left, Right
            if (_step == MoveDirection.Forward && distance < 12) _step = MoveDirection.Back;
            _stepUntil = tick + 10 + _random.Next(20);
        }
        Activity = _step == MoveDirection.None ? "waiting" : $"stepping {_step.ToString().ToLowerInvariant()}";
        return new CombatIntent(new MovementIntent(Toward(self, _step)), Target: target);
    }

    private float BlockChance => 0.25f + 0.5f * (1 - Math.Clamp(Settings.Aggression, 0, 1));

    /// <summary>Per tick, while running in reach: the chance of a running attack instead of stopping to fight.</summary>
    private const double RunningAttackChance = 0.05;

    private int Cooldown()
    {
        float a = Math.Clamp(Settings.Aggression, 0, 1);
        int min = (int)(15 + 60 * (1 - a)), spread = (int)(15 + 45 * (1 - a));
        return min + _random.Next(spread);
    }

    private Fighter? Nearest(CombatWorld world, Fighter self) => world.Fighters
        .Where(f => f != self && f.Alive && f.Team != self.Team && Vector2.Distance(self.Ground, f.Ground) <= Settings.SightRange)
        .OrderBy(f => Vector2.Distance(self.Ground, f.Ground)).ThenBy(f => f.Id).FirstOrDefault();

    private static CombatIntent Stand(Fighter target) => new(MovementIntent.None, Target: target);

    private static CombatIntent Guard(Fighter target) => new(MovementIntent.None, Target: target, Guard: true);

    /// <summary>The opponent's attack is playing, could reach, and its last active frame is still to come.</summary>
    private static bool Threatened(Fighter self, Fighter target, float distance)
    {
        var a = target.Controller.Animation;
        return a.IsAttack && distance <= a.MaxReach + TargetRadius + 2 && a.Attacks.Any(p => target.Controller.PoseFrame < p.End);
    }

    /// <summary>A world direction for a facing-relative one.</summary>
    private static Vector2 Toward(Fighter self, MoveDirection direction)
    {
        float angle = self.Facing + direction switch
        {
            MoveDirection.Left => MathF.PI / 2,
            MoveDirection.Right => -MathF.PI / 2,
            MoveDirection.Back => MathF.PI,
            _ => 0,
        };
        return direction == MoveDirection.None ? Vector2.Zero : new Vector2(MathF.Sin(angle), MathF.Cos(angle));
    }

    /// <summary>R-Getup: lie dazed for the class's random time, then get up the first way the class can.</summary>
    private CombatIntent GetUp(CombatWorld world, Fighter self, Fighter? target)
    {
        var c = self.Controller;
        bool lying = CharacterController.Group(c.State) == CharacterController.StateGroup.Fallen && c.Animation.FromState == c.State
                     && c.Animation.Type is T.Stand;
        if (!lying || !self.Alive)
        {
            Activity = "down";
            return CombatIntent.None;
        }
        if (_getUpAt < 0) _getUpAt = world.Tick + self.Stats.DazedMin + _random.Next(Math.Max(1, self.Stats.DazedMax - self.Stats.DazedMin + 1));
        Activity = "dazed";
        if (world.Tick < _getUpAt) return CombatIntent.None;
        Activity = "getting up";
        foreach (var type in GetupOrder)
        {
            if (c.Moves.Candidates(c.State, type, c.Varient).Count == 0) continue;
            return type switch
            {
                T.Run => new CombatIntent(new MovementIntent(Toward(self, MoveDirection.Forward))),
                T.StandingTurnLeft => new CombatIntent(new MovementIntent(Toward(self, MoveDirection.Left))),
                T.StandingTurnRight => new CombatIntent(new MovementIntent(Toward(self, MoveDirection.Right))),
                T.RunBackwards => new CombatIntent(new MovementIntent(Toward(self, MoveDirection.Back))),
                T.Kick => new CombatIntent(MovementIntent.None, Kick: true),
                T.GetupKickBack => new CombatIntent(new MovementIntent(Toward(self, MoveDirection.Back)), Kick: true),
                _ => new CombatIntent(MovementIntent.None, Punch: true),
            };
        }
        return CombatIntent.None;
    }

    /// <summary>A planned attack: presses (delay from the start, button, direction, crouch), its reach and length.</summary>
    private sealed record Plan(string Name, (int Delay, bool Kick, MoveDirection Direction, bool Crouch)[] Presses, float Reach, int Length);

    private readonly Dictionary<MovementSet, List<Plan>> _options = new();

    /// <summary>The attacks and combos this class has from standing, with their reach and length.</summary>
    private List<Plan> Options(Fighter self)
    {
        if (_options.TryGetValue(self.Moves, out var known)) return known;
        var plans = new List<Plan>();
        void Chain(string name, (T Type, bool Kick, MoveDirection Direction, bool Crouch)[] steps)
        {
            var presses = new List<(int, bool, MoveDirection, bool)>();
            int at = 0;
            float reach = 0;
            for (int i = 0; i < steps.Length; i++)
            {
                var candidates = self.Moves.Candidates(S.Standing, steps[i].Type, AnimationVarient.Combat);
                if (candidates.Count == 0) return;
                var a = candidates[0].Animation;
                if (i == 0) reach = a.MaxReach + TargetRadius;
                presses.Add((Math.Max(0, at + (i == 0 ? 0 : -6)), steps[i].Kick, steps[i].Direction, steps[i].Crouch));
                at += a.FrameCount;
            }
            plans.Add(new Plan(name, presses.ToArray(), reach, at));
        }
        var none = MoveDirection.None;
        Chain("punch", new[] { (T.Punch, false, none, false) });
        Chain("kick", new[] { (T.Kick, true, none, false) });
        Chain("punch combo", new[] { (T.Punch, false, none, false), (T.Punch2, false, none, false), (T.Punch3, false, none, false) });
        Chain("punch-punch-kick", new[] { (T.Punch, false, none, false), (T.Punch2, false, none, false), (T.PPK, true, none, false) });
        Chain("kick combo", new[] { (T.Kick, true, none, false), (T.Kick2, true, none, false), (T.Kick3, true, none, false) });
        Chain("forward punch", new[] { (T.PunchForward, false, MoveDirection.Forward, false) });
        Chain("forward kick", new[] { (T.KickForward, true, MoveDirection.Forward, false) });
        Chain("sweep", new[] { (T.KickLow, true, none, true) });
        return _options[self.Moves] = plans;
    }

    private Plan? Choose(Fighter self, float distance)
    {
        var reachable = Options(self).Where(p => p.Reach > 0 && distance <= p.Reach).ToList();
        return reachable.Count == 0 ? null : reachable[_random.Next(reachable.Count)];
    }

    private static float? Reach(Fighter self, T type, AnimationState state)
    {
        var candidates = self.Moves.Candidates(state, type, self.Controller.Varient);
        return candidates.Count == 0 ? null : candidates[0].Animation.MaxReach + TargetRadius;
    }
}
```

- [ ] **Step 6: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~SparringBrainTests"`
Expected: PASS: 7 passed.

- [ ] **Step 7: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 410 passed and 27 skipped without the data; 437 passed and none skipped with it; the game builds with 0 errors.

- [ ] **Step 8: Commit**

```bash
git add src/OniNextgen.Simulation/Brains.cs \
  src/OniNextgen.Simulation/Fighter.cs \
  src/OniNextgen.Simulation/SparringBrain.cs \
  tests/OniNextgen.Formats.Tests/Simulation/SparringBrainTests.cs
git commit -m "Add the sparring brain: approach, attack, guard sometimes, get up" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```


### Task 13: Real-data coverage: every class's lookups, sparring, Konoko's combos

Spec §4: every placed class's collection has every reaction, block, get-up and death lookup the rules ask for
(or a documented fallback); every placed class spars with Konoko on a flat floor, both get hurt and they never overlap;
Konoko's real collection plays the survey's combo and special-move oracles through the attack input. The survey found
seven classes with no standing punch or kick (`SH_dream_lab`, `SH_generic`, `Shinzom_generic`, `bdfem_1`–`4`): they spar
by moving and blocking only, and the test pins that list. This task only adds tests; they pass at once (the rules exist),
so Step 3 proves they are not vacuous.

**Files:**
- Test (modify): `tests/OniNextgen.Formats.Tests/RealDataTests/CombatRealDataTests.cs`

**Interfaces:**
- Consumes: Tasks 1–12: `CombatClassLoader.LoadPlaced`, `FighterSetup.From`, `CombatWorld`, `SparringBrain`, `SparringBrain.GetupOrder`,
  `DelegateBrain`, `MovementSet.Candidates`.
- Produces:
  - No production code.

- [ ] **Step 1: Write the tests**

In `tests/OniNextgen.Formats.Tests/RealDataTests/CombatRealDataTests.cs`, replace:
```csharp
using OniNextgen.Simulation;
```
with:
```csharp
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;
```

In `tests/OniNextgen.Formats.Tests/RealDataTests/CombatRealDataTests.cs`, replace:
```csharp
    private static HitEvent? Strike(Formats.Templates.AnimationType type, bool guard, Formats.Templates.AnimationState from = Formats.Templates.AnimationState.Standing,
```
with:
```csharp
    private static HitEvent? Strike(Formats.Templates.AnimationType type, bool guard, Formats.Templates.AnimationState from = S.Standing,
```

In `tests/OniNextgen.Formats.Tests/RealDataTests/CombatRealDataTests.cs`, replace:
```csharp
        var blocked = Strike(Formats.Templates.AnimationType.Punch, guard: true)!;
        Assert.Equal((HitOutcome.Blocked, 0), (blocked.Outcome, blocked.Damage));
        Assert.StartsWith("STRCOMblock", blocked.Victim.Controller.Animation.ShortName);
        Assert.Equal(8, blocked.Part.StunLength);
        Assert.Equal(HitOutcome.Hit, Strike(Formats.Templates.AnimationType.Punch, guard: false)!.Outcome);        // plain idle
        Assert.Equal(HitOutcome.Hit, Strike(Formats.Templates.AnimationType.Punch, guard: true, strikerTurn: 30)!.Outcome);
        Assert.Equal(HitOutcome.Hit, Strike(Formats.Templates.AnimationType.Kick3Fw, guard: true)!.Outcome);       // Unblockable
        var low = Strike(Formats.Templates.AnimationType.KickLow, guard: true, Formats.Templates.AnimationState.Crouch)!;
        Assert.Equal(("KONCOMcrouch_kick1", HitOutcome.Hit), (low.Attack.ShortName, low.Outcome));              // Low
        var heavy = Strike(Formats.Templates.AnimationType.Punch, guard: true, Formats.Templates.AnimationState.CrouchStart, distance: 20)!;
```
with:
```csharp
        var blocked = Strike(T.Punch, guard: true)!;
        Assert.Equal((HitOutcome.Blocked, 0), (blocked.Outcome, blocked.Damage));
        Assert.StartsWith("STRCOMblock", blocked.Victim.Controller.Animation.ShortName);
        Assert.Equal(8, blocked.Part.StunLength);
        Assert.Equal(HitOutcome.Hit, Strike(T.Punch, guard: false)!.Outcome);        // plain idle
        Assert.Equal(HitOutcome.Hit, Strike(T.Punch, guard: true, strikerTurn: 30)!.Outcome);
        Assert.Equal(HitOutcome.Hit, Strike(T.Kick3Fw, guard: true)!.Outcome);       // Unblockable
        var low = Strike(T.KickLow, guard: true, S.Crouch)!;
        Assert.Equal(("KONCOMcrouch_kick1", HitOutcome.Hit), (low.Attack.ShortName, low.Outcome));              // Low
        var heavy = Strike(T.Punch, guard: true, S.CrouchStart, distance: 20)!;
```

In `tests/OniNextgen.Formats.Tests/RealDataTests/CombatRealDataTests.cs`, replace:
```csharp
        Assert.Equal(Formats.Templates.AnimationState.FallenFront, striker.Controller.State);
```
with:
```csharp
        Assert.Equal(S.FallenFront, striker.Controller.State);
```

In `tests/OniNextgen.Formats.Tests/RealDataTests/CombatRealDataTests.cs`, replace:
```csharp
        Assert.True(pairs > 40, $"only {pairs} throw pairs checked");
    }
}
```
with:
```csharp
        Assert.True(pairs > 40, $"only {pairs} throw pairs checked");
    }

    /// <summary>
    /// Placed classes with no standing punch or kick (civilian women, Shinatama, the zombie Shinzom): they spar by moving
    /// and blocking only (a documented fallback; the same in AE and vanilla).
    /// </summary>
    private static readonly string[] NoAttackClasses =
        { "SH_dream_lab", "SH_generic", "Shinzom_generic", "bdfem_1", "bdfem_2", "bdfem_3", "bdfem_4" };

    /// <summary>Every (state, type) the reaction, block and death rules can ask for (combat.md §4–5, §7).</summary>
    private static readonly (S State, T Type)[] Reactions =
    {
        (S.Standing, T.HitHead), (S.Standing, T.HitBody), (S.Standing, T.HitFoot), (S.Standing, T.HitHeadBehind),
        (S.Standing, T.HitBodyBehind), (S.Standing, T.HitFootBehind), (S.Standing, T.KnockdownHead), (S.Standing, T.KnockdownBody),
        (S.Standing, T.KnockdownFoot), (S.Standing, T.KnockdownHeadBehind), (S.Standing, T.KnockdownBodyBehind),
        (S.Standing, T.KnockdownFootBehind), (S.Standing, T.Stagger), (S.Standing, T.StaggerBehind), (S.Standing, T.Block),
        (S.Crouch, T.HitCrouch), (S.Crouch, T.Block), (S.FallenBack, T.HitFallen), (S.FallenFront, T.HitFallen),
        (S.FallenBack, T.Stand), (S.FallenFront, T.Stand), (S.Falling, T.LandDead),
    };

    private static IEnumerable<(string Set, CombatClass Class)> EveryPlacedClass()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var seen = new HashSet<string>();
            foreach (int level in data.LevelNumbers)
            foreach (var c in CombatClassLoader.LoadPlaced(data, level))
                if (seen.Add(c.Name)) yield return (set, c);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_placed_class_has_every_reaction_get_up_and_death_the_rules_ask_for()
    {
        var noAttacks = new SortedSet<string>(StringComparer.Ordinal);
        int classes = 0;
        foreach (var (set, c) in EveryPlacedClass())
        {
            classes++;
            var missing = Reactions.Where(r => c.Moves.Candidates(r.State, r.Type, AnimationVarient.Combat).Count == 0)
                .Select(r => $"{r.State}/{r.Type}").ToList();
            foreach (var fallen in new[] { S.FallenBack, S.FallenFront })
                if (!SparringBrain.GetupOrder.Any(t => c.Moves.Candidates(fallen, t, AnimationVarient.Combat).Count > 0))
                    missing.Add($"{fallen}/get-up");
            Assert.True(missing.Count == 0, $"{set} {c.Name}: no {string.Join(", ", missing)}");
            if (c.Moves.Candidates(S.Standing, T.Punch, AnimationVarient.Combat).Count == 0
                && c.Moves.Candidates(S.Standing, T.Kick, AnimationVarient.Combat).Count == 0)
                noAttacks.Add(c.Name);
        }
        Assert.Equal(NoAttackClasses, noAttacks);
        Assert.True(classes >= 200, $"{classes} classes in both sets");
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_placed_class_spars_with_Konoko_both_get_hurt_and_they_never_overlap()
    {
        var konoko = new Dictionary<string, CombatClass>();
        foreach (var (set, c) in EveryPlacedClass().ToList())
        {
            if (!konoko.ContainsKey(set))
            {
                using var data = GameData.Open(RealData.DataSets().First(s => s.Set == set).Folder);
                konoko[set] = CombatClassLoader.LoadPlaced(data, 1).First(k => k.Name == "konoko_generic");
            }
            var world = new CombatWorld(BoxCollisionWorld.Flat());
            var k = world.Spawn(FighterSetup.From(konoko[set]), Vector3.Zero, 0, IdleBrain.Instance, team: 0);
            var p = world.Spawn(FighterSetup.From(c), new Vector3(0, 0, 40), MathF.PI,
                new SparringBrain(new SparringSettings { Aggression = 1, Seed = 2 }), team: 1, health: 1000);
            // Konoko keeps attacking (jab, jab, jab, then a sweep), so she is not always in her blocking stance.
            k.Brain = new DelegateBrain((w, _) =>
            {
                int t = w.Tick % 90;
                return new CombatIntent(new MovementIntent(Vector2.Zero, Crouch: t == 60), Punch: t is 0 or 10 or 30, Kick: t == 60, Target: p);
            });
            float closest = float.MaxValue;
            for (int i = 0; i < 1200; i++)
            {
                world.Step();
                if (k.Collides && p.Collides) closest = MathF.Min(closest, Vector2.Distance(k.Ground, p.Ground));
            }
            string where = $"{set} {c.Name}: Konoko {k.Health}, partner {p.Health}/1000, closest {closest:0.00}";
            Assert.True(p.Health < 1000, where);
            Assert.True(k.Health < 200 || NoAttackClasses.Contains(c.Name), where);
            Assert.True(closest >= 7f - 0.01f, where);
        }
    }

    [RealDataFact(RealData.AeVar)]
    public void Konokos_real_combos_and_special_moves_follow_the_survey_oracles()
    {
        List<string> Play(Func<int, CombatIntent> script, int ticks)
        {
            var world = new CombatWorld(BoxCollisionWorld.Flat());
            var k = world.Spawn(FighterSetup.From(Level1.Value.Konoko), Vector3.Zero, 0, new DelegateBrain((w, _) => script(w.Tick)));
            var played = new List<string>();
            for (int i = 0; i < ticks; i++)
            {
                world.Step();
                played.Add(k.Controller.Animation.ShortName);
            }
            return played;
        }
        static CombatIntent Press(bool kick = false, Vector2 direction = default, bool crouch = false, bool jump = false) =>
            new(new MovementIntent(direction, Crouch: crouch, Jump: jump), Punch: !kick, Kick: kick);
        static CombatIntent Hold(Vector2 direction = default, bool crouch = false) => new(new MovementIntent(direction, Crouch: crouch));
        static List<string> Chain(List<string> played) => played.Distinct().Where(n => n.StartsWith("KONCOM")).ToList();
        var north = new Vector2(0, 1);

        var pp = Play(t => t is 1 or 6 ? Press() : CombatIntent.None, 40);
        Assert.Equal(17, pp.IndexOf("KONCOMcomb_p_p") + 1);                                   // at the jab's end, linked
        Assert.Equal(new[] { "KONCOMcomb_p", "KONCOMcomb_p_p", "KONCOMcomb_p_p_p" },
            Chain(Play(t => t is 1 or 10 or 25 ? Press() : CombatIntent.None, 100)).Take(3));
        Assert.Contains("KONCOMcomb_p_p_k", Play(t => t is 1 or 10 ? Press() : t == 25 ? Press(kick: true) : CombatIntent.None, 120));
        Assert.Equal(new[] { "KONCOMcomb_k", "KONCOMcomb_k_k", "KONCOMcomb_k_k_k" },
            Chain(Play(t => t is 1 or 20 or 45 ? Press(kick: true) : CombatIntent.None, 140)).Take(3));
        Assert.Contains("KONCOMcomb_k_k_kfw", Play(t => t is 1 or 20 ? Press(kick: true) : t == 45 ? Press(kick: true, north) : CombatIntent.None, 160));
        Assert.Equal("KONCOMpunch_fw", Play(t => t == 1 ? Press(direction: north) : Hold(north), 2)[0]);
        Assert.Contains("KONCOMpunch_heavy", Play(t => t <= 30 ? Hold(crouch: true) : t == 32 ? Press() : CombatIntent.None, 40));
        Assert.Contains("KONCOMkick_low1", Play(t => t == 3 ? Press(kick: true, crouch: true) : Hold(crouch: true), 6));
        Assert.Contains("KONOKOjump_fw_crouch",
            Play(t => t < 40 ? Hold(north) : t == 40 ? Press(kick: false, north, jump: true) with { Punch = false }
                : t == 50 ? new CombatIntent(new MovementIntent(north, Crouch: true)) : Hold(north), 60));
    }
}
```

- [ ] **Step 2: Run the tests without the data**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~CombatRealDataTests"`
Expected: PASS: 0 passed, 8 skipped (all 8 real-data tests are skipped without the data).

- [ ] **Step 3: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 410 passed and 30 skipped without the data; 440 passed and none skipped with it; the game builds with 0 errors.

- [ ] **Step 4: Run the real-data tests**

Run: `dotnet test --filter "FullyQualifiedName~CombatRealDataTests"`
Expected: PASS, 8 tests (about 15 s): 230 class loads in both sets with every lookup; 230 sparring rounds (1,200 ticks
each, the partner at 1,000 health) where the partner is hurt, Konoko is hurt except against the seven listed classes, and
the closest approach is at least 6.99 units; Konoko's real combos (`comb_p_p` at tick 17; P,P,P; P,P,K; K,K,K; K,K,fwd+K),
`punch_fw`, `punch_heavy`, `kick_low1` and `jump_fw_crouch`.

- [ ] **Step 5: Check that the new tests are not vacuous**

Temporarily remove `"bdfem_1"` from `NoAttackClasses` and run the same filter: the reaction test FAILS (`Assert.Equal() Failure`
listing `bdfem_1`) and the sparring test FAILS (`ae bdfem_1: Konoko 200, …`). Put it back and run again: PASS.

- [ ] **Step 6: Commit**

```bash
git add tests/OniNextgen.Formats.Tests/RealDataTests/CombatRealDataTests.cs
git commit -m "Check every placed class against the combat rules with real data" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```


### Task 14: Play hosts the combat world

Spec §3.2: Play becomes a `CombatWorld` in the level, with Konoko under a `PlayerBrain` fed by the keyboard and
mouse (left button punch, right button kick, latched so a click shorter than a tick counts) or by an input script, which
gains `punch` and `kick` and gives the brain the player's axes (`InputScript.Controls`). Each fighter has a `FighterView`:
its character posed between ticks, a health bar above it facing the camera, and a short flash when it is hit (red),
blocks (blue) or takes throw damage (white). The overlay's play line gains a fight line (health, current attack, lock
target, last hit). R respawns Konoko at the player start with full health. The walk check still records her. Also:
`--flip-lift` (Task 10's option), the free-camera help line hidden in Play and `--look` still while paused (parked
milestone 3 minors), and the query shapes released when Play stops or the viewer quits (an exit-time leak report seen
once in a windowed walk check, which the scripts count as a failure).

**Files:**
- Create: `game/src/FighterView.cs`
- Modify: `src/OniNextgen.Simulation/CombatWorld.cs`, `src/OniNextgen.Simulation/InputScript.cs`, `game/src/DebugOverlay.cs`, `game/src/GodotCollisionWorld.cs`, `game/src/Main.cs`, `game/src/PlayCamera.cs`, `game/src/PlayInput.cs`, `game/src/PlayMode.cs`, `game/src/ViewerArgs.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Simulation/InputScriptTests.cs`, `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs`

**Interfaces:**
- Consumes: Tasks 1–11: `CombatWorld` (`Spawn(…, floorSearch: null)`), `FighterSetup.From`, `PlayerBrain`, `PlayerInput`, `Fighter`
  (`LastHit`, `Health`, `MaxHealth`, `Alive`), `HitEvent`, `HitOutcome`, `CharacterPoser`, `CombatClass`, `PlayerSetup.Health`;
  milestone 3 `PlayCamera`, `GodotCollisionWorld`, `CharacterBuilder` (`Prepare`, `Instantiate`, `CharacterAssets`, `BuiltCharacter`),
  `WalkCheck`, `ViewerArgs`.
- Produces:
  - `CombatWorld.Spawn(…, float? floorSearch = 50)`: null leaves placing to the caller.
  - `InputScript`: actions `punch`, `kick`; `PlayerInput Controls(int tick, float cameraYaw)`.
  - `PlayInput`: `Punch` (LMB), `Kick` (RMB), `Respawn` (R); `static PlayerInput Read(float cameraYaw, bool punchClicked = false,
    bool kickClicked = false)`.
  - `FighterView(Fighter fighter, CharacterAssets assets, Node parent)`: `Fighter`, `Built`, `Poser`, `void AfterTick()`,
    `void Render(float alpha, double delta, Camera3D? camera, bool visible = true)`, `void Free()`.
  - `PlayMode`: `CombatWorld? World`, `Fighter? Player`, `PlayerBrain Brain`, `CharacterController? Controller`, `bool FlipLift`,
    `IReadOnlyList<FighterView> Views`, `Fighter AddFighter(CombatClass combatClass, System.Numerics.Vector3 position, float facing,
    IBrain brain, int team)`, `void RemoveFighter(Fighter fighter)`, `void RespawnPlayer()`; `Status` has a `fight:` line.
  - `ViewerArgs.FlipLift` (`--flip-lift`).

- [ ] **Step 1: Write the failing tests**

In `tests/OniNextgen.Formats.Tests/Simulation/InputScriptTests.cs`, replace:
```csharp
    [Fact]
    public void Directions_follow_the_camera_yaw()
```
with:
```csharp
    [Fact]
    public void Controls_give_the_axes_and_buttons_of_each_step_for_the_player_brain()
    {
        var script = InputScript.Parse("wait:2t,forward+punch:1t,back+left+kick:1t,crouch+jump+sprint+walk:1t");
        Assert.Equal(new PlayerInput(0, 0, 0.5f), script.Controls(1, 0.5f));
        Assert.Equal(new PlayerInput(1, 0, 0.5f, Punch: true), script.Controls(2, 0.5f));
        Assert.Equal(new PlayerInput(-1, -1, 0.5f, Kick: true), script.Controls(3, 0.5f));
        Assert.Equal(new PlayerInput(0, 0, 0.5f, Walk: true, Sprint: true, Jump: true, Crouch: true), script.Controls(4, 0.5f));
        Assert.Equal(new PlayerInput(0, 0, 0.5f), script.Controls(5, 0.5f));
    }

    [Fact]
    public void Directions_follow_the_camera_yaw()
```

In `tests/OniNextgen.Formats.Tests/Simulation/InputScriptTests.cs`, replace:
```csharp
    [InlineData("fly:1s", "unknown action 'fly' in step 'fly:1s' (known: wait, forward, back, left, right, walk, sprint, jump, crouch)")]
```
with:
```csharp
    [InlineData("fly:1s", "unknown action 'fly' in step 'fly:1s' (known: wait, forward, back, left, right, walk, sprint, jump, crouch, punch, kick)")]
```

In `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs`, replace:
```csharp
    [Fact]
    public void Character_all_is_the_smoke_run()
```
with:
```csharp
    [Fact]
    public void Flip_lift_is_off_unless_asked_for()
    {
        Assert.True(ViewerArgs.Parse(new[] { "--level=1", "--play", "--flip-lift" }).FlipLift);
        Assert.False(ViewerArgs.Parse(new[] { "--level=1", "--play" }).FlipLift);
    }

    [Fact]
    public void Character_all_is_the_smoke_run()
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~InputScriptTests|FullyQualifiedName~ViewerArgsTests"`
Expected: the build FAILS with `error CS1061: 'InputScript' does not contain a definition for 'Controls'` and
`error CS1061: 'ViewerArgs' does not contain a definition for 'FlipLift'`.

- [ ] **Step 3: Change `src/OniNextgen.Simulation/CombatWorld.cs`**

In `src/OniNextgen.Simulation/CombatWorld.cs`, replace:
```csharp
    /// (within <paramref name="floorSearch"/> units) when there is one. Health defaults to the class's.
    /// </summary>
    public Fighter Spawn(FighterSetup setup, Vector3 position, float facing, IBrain brain, int team = 0, int? health = null,
        float floorSearch = 50)
    {
        var settings = setup.Settings with { Seed = setup.Settings.Seed + _nextId * 7919 };
        var controller = new CharacterController(setup.Moves, position, facing, settings);
        controller.PlaceOnFloor(Level, floorSearch);
```
with:
```csharp
    /// (within <paramref name="floorSearch"/> units) when there is one; null leaves placing to the caller (a level whose
    /// collision is not ready yet). Health defaults to the class's.
    /// </summary>
    public Fighter Spawn(FighterSetup setup, Vector3 position, float facing, IBrain brain, int team = 0, int? health = null,
        float? floorSearch = 50)
    {
        var settings = setup.Settings with { Seed = setup.Settings.Seed + _nextId * 7919 };
        var controller = new CharacterController(setup.Moves, position, facing, settings);
        if (floorSearch is { } below) controller.PlaceOnFloor(Level, below);
```

- [ ] **Step 4: Change `src/OniNextgen.Simulation/InputScript.cs`**

In `src/OniNextgen.Simulation/InputScript.cs`, replace:
```csharp
/// (relative to the camera, like W/S/A/D), <c>walk</c>, <c>sprint</c>, <c>jump</c>, <c>crouch</c> (held during the step).
```
with:
```csharp
/// (relative to the camera, like W/S/A/D, or to the soft-lock target), <c>walk</c>, <c>sprint</c>, <c>jump</c>,
/// <c>crouch</c>, <c>punch</c>, <c>kick</c> (held during the step; a one-tick step is a press).
```

In `src/OniNextgen.Simulation/InputScript.cs`, replace:
```csharp
        "wait", "forward", "back", "left", "right", "walk", "sprint", "jump", "crouch",
```
with:
```csharp
        "wait", "forward", "back", "left", "right", "walk", "sprint", "jump", "crouch", "punch", "kick",
```

In `src/OniNextgen.Simulation/InputScript.cs`, replace:
```csharp
    }

    private static int ParseDuration(string text, string step)
```
with:
```csharp
    }

    /// <summary>The player's controls at <paramref name="tick"/> (0-based), as the keyboard and mouse would give them; none after the end.</summary>
    public PlayerInput Controls(int tick, float cameraYaw)
    {
        foreach (var (actions, ticks) in _steps)
        {
            if (tick < ticks)
            {
                float forward = (actions.Contains("forward") ? 1 : 0) - (actions.Contains("back") ? 1 : 0);
                float right = (actions.Contains("right") ? 1 : 0) - (actions.Contains("left") ? 1 : 0);
                return new PlayerInput(forward, right, cameraYaw, actions.Contains("walk"), actions.Contains("sprint"),
                    actions.Contains("jump"), actions.Contains("crouch"), actions.Contains("punch"), actions.Contains("kick"));
            }
            tick -= ticks;
        }
        return new PlayerInput(0, 0, cameraYaw);
    }

    private static int ParseDuration(string text, string step)
```

- [ ] **Step 5: Change `game/src/DebugOverlay.cs`**

In `game/src/DebugOverlay.cs`, replace:
```csharp
    private const string HelpText =
        "hold RMB look · WASD move · Q/E down/up · Shift fast · wheel speed\n" +
        "Esc levels · F1 help · F2 wireframe · F3 material mode · F12 screenshot · 1-4 bookmark · Shift+1-4 save bookmark\n" +
        "F4 characters on/off · F5 labels · F6 start only · F7 character lighting · F9 collision\n" +
        "Play: WASD move (camera-relative) · mouse look · wheel zoom · Shift sprint · Alt walk · Space jump · Ctrl/C crouch · F8 free camera";

    private readonly Label _stats = new();
    private readonly Label _help = new() { Text = HelpText };
```
with:
```csharp
    /// <summary>The free camera's keys, left out while the play camera is the view.</summary>
    private const string FreeCameraHelp = "hold RMB look · WASD move · Q/E down/up · Shift fast · wheel speed\n";

    private const string HelpText =
        "Esc levels · F1 help · F2 wireframe · F3 material mode · F12 screenshot · 1-4 bookmark · Shift+1-4 save bookmark\n" +
        "F4 characters on/off · F5 labels · F6 start only · F7 character lighting · F9 collision\n" +
        "Play: WASD move (camera-relative; with a target in front: toward/around/away from it) · left click punch · right click kick\n" +
        "mouse look · wheel zoom · Shift sprint · Alt walk · Space jump · Ctrl/C crouch (in the air: flip) · R respawn · F8 free camera";

    private readonly Label _stats = new();
    private readonly Label _help = new() { Text = FreeCameraHelp + HelpText };
```

In `game/src/DebugOverlay.cs`, replace:
```csharp
        string speed = playView ? "" : $"speed {Camera?.Speed ?? 0:0.0} m/s · ";
```
with:
```csharp
        string speed = playView ? "" : $"speed {Camera?.Speed ?? 0:0.0} m/s · ";
        _help.Text = (playView ? "" : FreeCameraHelp) + HelpText;
```

- [ ] **Step 6: Create `game/src/FighterView.cs`**

Create `game/src/FighterView.cs`:
```csharp
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Simulation;

namespace OniNextgen.Game;

/// <summary>
/// What a fighter looks like in Play (milestone 4 spec §3.2): its character, posed between the last two ticks; a health
/// bar above its head; a short flash when it is hit (red), blocks (blue) or takes throw damage (white).
/// </summary>
public sealed class FighterView
{
    /// <summary>The health bar's width and height (metres) and how far above the feet it floats, times the body size.</summary>
    public const float BarWidth = 0.8f, BarHeight = 0.07f, BarAbove = 2.05f;

    /// <summary>How long a hit flash lasts (seconds).</summary>
    public const double FlashSeconds = 0.15;

    private static readonly StandardMaterial3D HitFlash = Flash(new Color(1, 0.15f, 0.1f, 0.55f));
    private static readonly StandardMaterial3D BlockFlash = Flash(new Color(0.3f, 0.5f, 1, 0.5f));
    private static readonly StandardMaterial3D ThrowFlash = Flash(new Color(1, 1, 1, 0.45f));

    private readonly Node3D _bar = new() { Name = "HealthBar" };
    private readonly MeshInstance3D _fill;
    private readonly StandardMaterial3D _fillMaterial;
    private HitEvent? _seen;
    private double _flash;

    public FighterView(Fighter fighter, CharacterAssets assets, Node parent)
    {
        Fighter = fighter;
        Built = CharacterBuilder.Instantiate(assets);
        Built.Root.Name = $"{fighter.Name}_{fighter.Id}";
        Poser = new CharacterPoser(fighter.Controller);
        parent.AddChild(Built.Root);
        _bar.AddChild(Quad(BarWidth + 0.04f, BarHeight + 0.04f, Bar(new Color(0, 0, 0, 1), 0), "Back"));
        _fillMaterial = Bar(Colors.Green, 1);
        _fill = Quad(BarWidth, BarHeight, _fillMaterial, "Fill");
        _bar.AddChild(_fill);
        parent.AddChild(_bar);
    }

    public Fighter Fighter { get; }
    public BuiltCharacter Built { get; }
    public CharacterPoser Poser { get; }

    /// <summary>Call after every world step: the pose of the new tick, and a flash when a new hit landed on this fighter.</summary>
    public void AfterTick()
    {
        Poser.Update(Fighter.Controller);
        if (Fighter.LastHit is { } hit && !ReferenceEquals(hit, _seen) && hit.Victim == Fighter)
        {
            _seen = hit;
            _flash = FlashSeconds;
            var flash = hit.Outcome switch { HitOutcome.Blocked => BlockFlash, HitOutcome.Thrown => ThrowFlash, _ => HitFlash };
            foreach (var mesh in Built.Instances) mesh.MaterialOverlay = flash;
        }
    }

    /// <summary>Places, poses and decorates the character between the previous tick (0) and the last one (1).</summary>
    public void Render(float alpha, double delta, Camera3D? camera, bool visible = true)
    {
        var c = Fighter.Controller;
        var feet = OniSpace.ToEngine(c.InterpolatedPosition(alpha));
        Built.Root.Position = new Vector3(feet.X, feet.Y, feet.Z);
        Built.Root.Quaternion = new Quaternion(Vector3.Up, c.InterpolatedFacing(alpha));
        Built.Apply(Poser.Interpolated(alpha));
        Built.Root.Visible = visible;
        if (_flash > 0 && (_flash -= delta) <= 0)
            foreach (var mesh in Built.Instances) mesh.MaterialOverlay = null;

        float fraction = Fighter.MaxHealth > 0 ? Mathf.Clamp(Fighter.Health / (float)Fighter.MaxHealth, 0, 1) : 0;
        _bar.Visible = visible && Fighter.Alive && camera is not null;
        if (camera is null) return;
        // The bar faces the camera: its quads lie in the camera's plane, the fill shrinks toward the left end.
        _bar.GlobalTransform = new Transform3D(camera.GlobalBasis,
            Built.Root.Position + new Vector3(0, BarAbove * Fighter.Controller.Settings.BodyScale, 0));
        _fill.Scale = new Vector3(Mathf.Max(fraction, 0.001f), 1, 1);
        _fill.Position = new Vector3(-(1 - fraction) * BarWidth / 2, 0, 0.001f);
        _fillMaterial.AlbedoColor = new Color(1 - fraction, 0.2f + 0.6f * fraction, 0.15f);
    }

    public void Free()
    {
        Built.Root.QueueFree();
        _bar.QueueFree();
    }

    private static MeshInstance3D Quad(float width, float height, Material material, string name) => new()
    {
        Name = name,
        Mesh = new QuadMesh { Size = new Vector2(width, height) },
        MaterialOverride = material,
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
    };

    private static StandardMaterial3D Bar(Color color, int priority) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        AlbedoColor = color,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,   // so the render priority puts the fill over the back
        NoDepthTest = true,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        RenderPriority = priority,
    };

    private static StandardMaterial3D Flash(Color color) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        AlbedoColor = color,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        BlendMode = BaseMaterial3D.BlendModeEnum.Add,
    };
}
```

- [ ] **Step 7: Change `game/src/GodotCollisionWorld.cs`**

In `game/src/GodotCollisionWorld.cs`, replace:
```csharp
    private readonly CapsuleShape3D _probe = new();
```
with:
```csharp
    private readonly CapsuleShape3D _probe = new();
    private readonly PhysicsShapeQueryParameters3D _fits = new() { CollisionMask = LevelBuilder.LevelLayer };
```

In `game/src/GodotCollisionWorld.cs`, replace:
```csharp
    public void Free() => _body.QueueFree();
```
with:
```csharp
    /// <summary>
    /// Frees the body and releases the query shapes now: a query object left for the garbage collector can still hold its
    /// shape when Godot quits, which it reports as a leaked shape (an ERROR line that fails the automated checks).
    /// </summary>
    public void Free()
    {
        _body.QueueFree();
        _fits.Dispose();
        _probe.Dispose();
    }
```

In `game/src/GodotCollisionWorld.cs`, replace:
```csharp
        var query = new PhysicsShapeQueryParameters3D
        {
            Shape = _probe,
            Transform = new Transform3D(Basis.Identity, Center(feet, shape)),
            CollisionMask = LevelBuilder.LevelLayer,
        };
        return _body.GetWorld3D().DirectSpaceState.IntersectShape(query, 1).Count == 0;
```
with:
```csharp
        _fits.Shape = _probe;
        _fits.Transform = new Transform3D(Basis.Identity, Center(feet, shape));
        return _body.GetWorld3D().DirectSpaceState.IntersectShape(_fits, 1).Count == 0;
```

- [ ] **Step 8: Change `game/src/Main.cs`**

In `game/src/Main.cs`, replace:
```csharp
        }
        _play.Start(player, _characterTextures, script, _args.Play ? _args.Orbit : null, _args.Spawn);
```
with:
```csharp
        }
        _play.FlipLift = _args.FlipLift;
        _play.Start(player, _characterTextures, script, _args.Play ? _args.Orbit : null, _args.Spawn);
```

- [ ] **Step 9: Change `game/src/PlayCamera.cs`**

In `game/src/PlayCamera.cs`, replace:
```csharp
        AddChild(_camera);
        Apply();
    }
```
with:
```csharp
        AddChild(_camera);
        Apply();
    }

    /// <summary>Releases the arm's query and sphere when the viewer quits (see <see cref="GodotCollisionWorld.Free"/>).</summary>
    public override void _ExitTree()
    {
        _query.Shape?.Dispose();
        _query.Dispose();
    }
```

- [ ] **Step 10: Change `game/src/PlayInput.cs`**

In `game/src/PlayInput.cs`, replace:
```csharp
/// The Play input actions (spec §3.4, §8.10), registered in the project's input map at startup so a gamepad can be bound
/// to the same names later. Keys are physical (WASD stays put on other layouts). Mouse look is raw mouse motion
/// (an action cannot carry a delta); zoom is an action on the wheel.
```
with:
```csharp
/// The Play input actions (spec §3.4, §8.10; milestone 4 spec §1), registered in the project's input map at startup so a
/// gamepad can be bound to the same names later. Keys are physical (WASD stays put on other layouts). Mouse look is raw
/// mouse motion (an action cannot carry a delta); zoom, punch (left button) and kick (right button) are mouse actions.
```

In `game/src/PlayInput.cs`, replace:
```csharp
    public const string Sprint = "sprint", Walk = "walk", Jump = "jump", Crouch = "crouch";
```
with:
```csharp
    public const string Sprint = "sprint", Walk = "walk", Jump = "jump", Crouch = "crouch";
    public const string Punch = "punch", Kick = "kick", Respawn = "respawn";
```

In `game/src/PlayInput.cs`, replace:
```csharp
        Add(Crouch, Key.Ctrl, Key.C);
```
with:
```csharp
        Add(Crouch, Key.Ctrl, Key.C);
        Add(Respawn, Key.R);
        AddButton(Punch, MouseButton.Left);
        AddButton(Kick, MouseButton.Right);
```

In `game/src/PlayInput.cs`, replace:
```csharp
    /// <summary>The intent from the held actions, with directions relative to the camera yaw (W = into the screen).</summary>
    public static MovementIntent Read(float cameraYaw)
    {
        float forward = Input.GetActionStrength(Forward) - Input.GetActionStrength(Back);
        float right = Input.GetActionStrength(Right) - Input.GetActionStrength(Left);
        return new MovementIntent(MovementIntent.FromCamera(forward, right, cameraYaw),
            Walk: Input.IsActionPressed(Walk), Sprint: Input.IsActionPressed(Sprint),
            Jump: Input.IsActionPressed(Jump), Crouch: Input.IsActionPressed(Crouch));
    }
```
with:
```csharp
    /// <summary>
    /// The held controls, with directions relative to the camera yaw (the player brain turns them toward a soft-lock
    /// target). <paramref name="punchClicked"/>/<paramref name="kickClicked"/> count a click shorter than a tick.
    /// </summary>
    public static PlayerInput Read(float cameraYaw, bool punchClicked = false, bool kickClicked = false) => new(
        Input.GetActionStrength(Forward) - Input.GetActionStrength(Back),
        Input.GetActionStrength(Right) - Input.GetActionStrength(Left),
        cameraYaw, Input.IsActionPressed(Walk), Input.IsActionPressed(Sprint), Input.IsActionPressed(Jump),
        Input.IsActionPressed(Crouch), Input.IsActionPressed(Punch) || punchClicked, Input.IsActionPressed(Kick) || kickClicked);
```

- [ ] **Step 11: Rewrite `game/src/PlayMode.cs`**

Replace the whole of `game/src/PlayMode.cs` with:
```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Simulation;
using OniTexture = OniNextgen.Formats.Domain.Texture;

namespace OniNextgen.Game;

/// <summary>
/// Play (milestone 3 spec §3.4, milestone 4 spec §3.2): a <see cref="CombatWorld"/> in a loaded level, with Konoko under
/// the player's brain (keyboard and mouse, or an <see cref="InputScript"/>) and any sparring partners. The world steps
/// once per physics tick (60 Hz); rendering interpolates between the last two ticks. A scripted run also records a
/// <see cref="WalkCheck"/> of the player.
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

    private readonly PlayerBrain _brain = new();
    private readonly List<FighterView> _views = new();
    private readonly Dictionary<Character, CharacterAssets> _assets = new();
    private PlayCamera _camera = null!;
    private PlayerSetup? _setup;
    private CombatWorld? _world;
    private GodotCollisionWorld? _level;
    private Fighter? _player;
    private Dictionary<OniTexture, ImageTexture> _textures = new();
    private float[]? _spawn;
    private InputScript? _script;
    private int _scriptTick;
    private int _spawnTicks;
    private bool _placed, _lit;
    private bool _punchClicked, _kickClicked;

    /// <summary>Raised once, on the tick the input script ends.</summary>
    public event Action? ScriptFinished;

    public bool Active => _player is not null;

    /// <summary>The world freezes (F8 free camera, the level picker, a scripted screenshot).</summary>
    public bool Paused { get; set; }

    public CombatWorld? World => _world;
    public Fighter? Player => _player;
    public PlayerBrain Brain => _brain;
    public CharacterController? Controller => _player?.Controller;
    public PlayerSetup? Setup => _setup;
    public PlayCamera Camera => _camera;
    public WalkCheck? Check { get; private set; }
    public InputScript? Script => _script;

    /// <summary>R-FlipPhysics option for the player (<c>--flip-lift</c>): a flip restarts the jump-hold lift once per jump.</summary>
    public bool FlipLift { get; set; }

    /// <summary>Scripted mouse look: this much mouse motion (pixels) every rendered frame (<c>--look</c>), or null.</summary>
    public Vector2? ScriptedLook { get; set; }

    public override void _Ready()
    {
        _camera = new PlayCamera { Name = "PlayCamera" };
        AddChild(_camera);
    }

    /// <summary>Quitting during Play frees the fighters and the collision world's shapes before Godot checks for leaks.</summary>
    public override void _ExitTree() => Stop();

    /// <summary>
    /// Spawns the player at the level's player start, or at <paramref name="spawn"/> (x, y, z in Oni units, facing in degrees).
    /// <paramref name="orbit"/>: yaw relative to her facing, pitch (degrees), distance (m).
    /// </summary>
    public void Start(PlayerSetup setup, Dictionary<OniTexture, ImageTexture> textures, InputScript? script, float[]? orbit = null,
        float[]? spawn = null)
    {
        Stop();
        _setup = setup;
        _textures = textures;
        _spawn = spawn;
        _level = new GodotCollisionWorld(this);
        _camera.IgnoreBody(_level.Body);
        _world = new CombatWorld(_level);
        SpawnPlayer();
        _script = script;
        _scriptTick = 0;
        Check = script is null ? null : new WalkCheck(expectJump: script.Text.Contains("jump", StringComparison.Ordinal));
        Paused = false;
        _camera.Reset(Target(_player!.Position), _player.Facing);
        if (orbit is [var yaw, var pitch, var distance])
            _camera.Orbit(_camera.Yaw + Mathf.DegToRad(yaw), Mathf.DegToRad(pitch), distance);
        _camera.Current = true;
        Render(1, 0);
    }

    public void Stop()
    {
        foreach (var view in _views) view.Free();
        _views.Clear();
        _assets.Clear();
        _level?.Free();
        _level = null;
        _world = null;
        _player = null;
        _setup = null;
        _script = null;
        Check = null;
        _camera.Current = false;
    }

    /// <summary>R: Konoko again at the player start (or the --spawn spot) with full health; the fight goes on.</summary>
    public void RespawnPlayer()
    {
        if (_world is null || _player is null) return;
        RemoveFighter(_player);
        SpawnPlayer();
        _camera.Reset(Target(_player.Position), _player.Facing);
    }

    public void SetLit(bool lit)
    {
        _lit = lit;
        foreach (var assets in _assets.Values) assets.SetLit(lit);
    }

    /// <summary>The player and every other fighter, with their character views.</summary>
    public IReadOnlyList<FighterView> Views => _views;

    /// <summary>Adds a fighter of <paramref name="combatClass"/> to the world with a view (sparring partners, duels).</summary>
    public Fighter AddFighter(CombatClass combatClass, System.Numerics.Vector3 position, float facing, IBrain brain, int team)
    {
        var fighter = _world!.Spawn(FighterSetup.From(combatClass), position, facing, brain, team, floorSearch: SpawnSearch);
        AddView(fighter, combatClass.Character);
        return fighter;
    }

    public void RemoveFighter(Fighter fighter)
    {
        _world?.Remove(fighter);
        var view = _views.FirstOrDefault(v => v.Fighter == fighter);
        if (view is null) return;
        view.Free();
        _views.Remove(view);
    }

    private void SpawnPlayer()
    {
        var setup = _setup!;
        var (position, facing) = _spawn is [var x, var y, var z, var degrees]
            ? (new System.Numerics.Vector3(x, y, z), Mathf.DegToRad(degrees))
            : (setup.Placement.Position, setup.Facing);
        // Placed on the floor by the first physics ticks: the level's static body joins the space with the scene.
        var fighter = FighterSetup.From(setup.Class);
        if (FlipLift)
            fighter = new FighterSetup
            {
                Name = fighter.Name, Moves = fighter.Moves, Stats = fighter.Stats, Shape = fighter.Shape,
                Settings = fighter.Settings with { FlipLift = true },
            };
        _player = _world!.Spawn(fighter, position, facing, _brain, team: 0, health: setup.Health, floorSearch: null);
        AddView(_player, setup.Character);
        _spawnTicks = 0;
        _placed = false;
    }

    private void AddView(Fighter fighter, Character character)
    {
        if (!_assets.TryGetValue(character, out var assets))
        {
            _assets[character] = assets = CharacterBuilder.Prepare(character, _textures);
            assets.SetLit(_lit);
        }
        _views.Add(new FighterView(fighter, assets, this));
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_world is null || _player is null || _level is null || Paused) return;
        if (!_placed)
        {
            _placed = _player.Controller.PlaceOnFloor(_level, SpawnSearch) || ++_spawnTicks >= SpawnTicks;
            if (!_placed) return;
        }
        _brain.Input = _script?.Controls(_scriptTick, _camera.Yaw) ?? PlayInput.Read(_camera.Yaw, _punchClicked, _kickClicked);
        _punchClicked = _kickClicked = false;
        _world.Step();
        foreach (var view in _views) view.AfterTick();
        Check?.Record(_player.Controller, _level);
        if (_script is not null && ++_scriptTick == _script.TotalTicks) ScriptFinished?.Invoke();
    }

    public override void _Process(double delta)
    {
        if (_player is null) return;
        if (ScriptedLook is { } look && !Paused) _camera.Look(look);
        Render(Paused ? 1 : (float)Engine.GetPhysicsInterpolationFraction(), delta);
    }

    /// <summary>
    /// Mouse look and zoom while playing interactively; a click takes back a mouse released by focus loss, otherwise
    /// left and right clicks are punches and kicks (latched, so a click shorter than a tick still counts).
    /// </summary>
    public override void _UnhandledInput(InputEvent e)
    {
        if (_player is null || Paused || _script is not null || !_camera.Current) return;
        bool captured = Input.MouseMode == Input.MouseModeEnum.Captured;
        if (e is InputEventMouseMotion motion && captured) _camera.Look(motion.Relative);
        else if (e.IsActionPressed(PlayInput.ZoomIn)) _camera.Zoom(-1);
        else if (e.IsActionPressed(PlayInput.ZoomOut)) _camera.Zoom(1);
        else if (e is InputEventMouseButton { Pressed: true } && !captured) Input.MouseMode = Input.MouseModeEnum.Captured;
        else if (e.IsActionPressed(PlayInput.Punch)) _punchClicked = true;
        else if (e.IsActionPressed(PlayInput.Kick)) _kickClicked = true;
        else if (e.IsActionPressed(PlayInput.Respawn)) RespawnPlayer();
        else return;
        GetViewport().SetInputAsHandled();
    }

    /// <summary>The overlay lines: movement, then combat (health, current attack, lock target, last hit).</summary>
    public string Status
    {
        get
        {
            if (_player is not { } p) return "";
            var c = p.Controller;
            float speed = c.Velocity.Length() * OniSpace.Scale * InputScript.TicksPerSecond;
            string move = $"play: {c.Mode} · {c.Animation.ShortName} {c.PoseFrame + 1}/{c.Animation.FrameCount} · " +
                          $"{(c.OnFloor ? "on floor" : $"in air, {c.VerticalVelocity:0.00} u/tick")} · {speed:0.0} m/s" +
                          (c.Varient != Formats.Templates.AnimationVarient.None ? $" · {c.Varient}" : "") +
                          $" · feet {c.Position.X:0} {c.Position.Y:0.0} {c.Position.Z:0}" +
                          $" · arm {_camera.ArmLength:0.0}/{_camera.Distance:0.0} m{(Paused ? " · paused" : "")}";
            string attack = c.Animation.IsAttack ? c.Animation.ShortName : "-";
            string target = _brain.LockTarget is { } t
                ? $"{t.Name} {System.Numerics.Vector2.Distance(p.Ground, t.Ground):0} u, {t.Health}/{t.MaxHealth}"
                : "none";
            string last = p.LastHit is { } h
                ? $"{h.Attack.ShortName} {h.Attacker.Name} → {h.Victim.Name}: {h.Outcome.ToString().ToLowerInvariant()}, {h.Damage} dmg" +
                  (h.Reaction is { } r ? $", {r}" : "")
                : "-";
            return $"{move}\nfight: health {p.Health}/{p.MaxHealth}{(p.Alive ? "" : " (dead: R respawns)")} · attack {attack} · " +
                   $"lock {target} · last hit {last} · {_world!.Fighters.Count - 1} others";
        }
    }

    private void Render(float alpha, double delta)
    {
        var p = _player!;
        var camera = _camera.Current ? _camera.View : GetViewport().GetCamera3D();
        foreach (var view in _views)
            // A wall right behind her pulls the camera into her body: hide her rather than show her insides.
            view.Render(alpha, delta, camera, view.Fighter != p || _camera.ArmLength >= HideWithin);
        _camera.Follow(Target(p.Controller.InterpolatedPosition(alpha)), delta);
    }

    private Vector3 Target(System.Numerics.Vector3 feet)
    {
        var e = OniSpace.ToEngine(feet);
        return new Vector3(e.X, e.Y + CameraTargetHeight * (_setup?.Character.BodyScale ?? 1), e.Z);
    }
}
```

- [ ] **Step 12: Change `game/src/ViewerArgs.cs`**

In `game/src/ViewerArgs.cs`, replace:
```csharp
/// --collision shows the level's collision triangles (F9).
```
with:
```csharp
/// --collision shows the level's collision triangles (F9). --flip-lift gives Konoko's jump flip extra lift (R-FlipPhysics
/// option, off by default).
```

In `game/src/ViewerArgs.cs`, replace:
```csharp
    bool ShowCollision = false, bool Play = false, string? Input = null, float[]? Spawn = null, float[]? Look = null)
```
with:
```csharp
    bool ShowCollision = false, bool Play = false, string? Input = null, float[]? Spawn = null, float[]? Look = null,
    bool FlipLift = false)
```

In `game/src/ViewerArgs.cs`, replace:
```csharp
        bool exitAfterLoad = false, printLevels = false, collision = false, play = false;
```
with:
```csharp
        bool exitAfterLoad = false, printLevels = false, collision = false, play = false, flipLift = false;
```

In `game/src/ViewerArgs.cs`, replace:
```csharp
                play = true;
```
with:
```csharp
                play = true;
            else if (arg == "--flip-lift")
                flipLift = true;
```

In `game/src/ViewerArgs.cs`, replace:
```csharp
            collision, play, input, spawn, look);
```
with:
```csharp
            collision, play, input, spawn, look, flipLift);
```

- [ ] **Step 13: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~InputScriptTests|FullyQualifiedName~ViewerArgsTests"`
Expected: PASS: 28 passed.

- [ ] **Step 14: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 412 passed and 30 skipped without the data; 442 passed and none skipped with it; the game builds with 0 errors.

- [ ] **Step 15: Check that movement has not regressed**

Run: `WALK_HEADLESS=1 bash scripts/walk-check.sh`
Expected: 30 lines (28 walks and 2 stair climbs), each `… ok · …` with `0 inside · 0 unsupported`, exit code 0: movement has
not regressed (the numbers equal milestone 3's, e.g. AE level 1 `travelled 175.6 units`, level 11 `longest fall 28.6`).

- [ ] **Step 16: Look at a scripted jab**

Run:
```bash
ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- --level=1 --play --input=wait:30t,punch:1t,wait:8t --orbit=150,-10,3 \
  --screenshot="$SHOTS/t14-jab.png" --settle=5
```
Expected: `screenshot: …/t14-jab.png`; the image shows Konoko from the front-left with her right arm out (the jab), a green
health bar above her, the overlay lines `play: Standing · KONCOMcomb_p …` and `fight: health 200/200 · attack KONCOMcomb_p ·
lock none · last hit -`, and no free-camera help line (`hold RMB look …`).

- [ ] **Step 17: Commit**

```bash
git add game/src/DebugOverlay.cs \
  game/src/FighterView.cs \
  game/src/GodotCollisionWorld.cs \
  game/src/Main.cs \
  game/src/PlayCamera.cs \
  game/src/PlayInput.cs \
  game/src/PlayMode.cs \
  game/src/ViewerArgs.cs \
  src/OniNextgen.Simulation/CombatWorld.cs \
  src/OniNextgen.Simulation/InputScript.cs \
  tests/OniNextgen.Formats.Tests/Simulation/InputScriptTests.cs \
  tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs
git commit -m "Host the combat world in Play: fighter views, health bars, punch and kick, respawn" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```


### Task 15: Sparring partners in Play

Spec §3.2: when Play starts, every class the level places is loaded (about 100 ms with the shared decode
cache). A roster holds the partner class (starting at the first class other than the player's) and the settings: G
spawns a partner of that class 25 units in front of Konoko (else to her left, right, back, or closer: it needs a floor,
room and nobody within 8 units), facing her, on the other team, with a sparring brain of its own seed; [ and ] cycle the
class, P toggles passive mode, − and = change the aggression by 0.25 (applied to every partner), X clears them. F10 opens
a settings panel (class, passive, aggression, spawn, clear) while the fight goes on; the mouse is free while it is open.
The play status gains a sparring line.

**Files:**
- Create: `src/OniNextgen.Simulation/SparringRoster.cs`, `game/src/SparringPanel.cs`
- Modify: `game/src/DebugOverlay.cs`, `game/src/Main.cs`, `game/src/PlayInput.cs`, `game/src/PlayMode.cs`
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/SparringRosterTests.cs`

**Interfaces:**
- Consumes: Tasks 12, 14: `SparringBrain`, `SparringSettings`, `CombatClassLoader.LoadPlaced`, `PlayMode.AddFighter/RemoveFighter`,
  `PlayInput`, `Main.LoadLevelAsync/StartPlay/UpdatePlayFocus`.
- Produces:
  - `sealed class SparringRoster(IReadOnlyList<string> classNames, string? playerClass = null)`: `const float SpawnDistance = 25`,
    `const float ClearRadius = 8`, `ClassNames`, `Index`, `string? Selected`, `SparringSettings Settings`, `void Next(int step)`,
    `bool Select(string name)`, `void SetPassive(bool passive)`, `void SetAggression(float aggression)`,
    `SparringSettings NextSettings()`, `static Vector3? SpawnPoint(CombatWorld world, Fighter player, float distance = SpawnDistance)`.
  - `PlayMode`: `SparringRoster Roster`, `event Action? RosterChanged`, `void SetClasses(IReadOnlyList<CombatClass> classes)`,
    `Fighter? SpawnPartner(string? className = null)`, `void ClearPartners()`, `void UpdatePartners()`, `bool HandleSparringKey(InputEvent e)`.
  - `PlayInput` actions `spar_spawn` (G), `spar_clear` (X), `spar_previous` ([), `spar_next` (]), `spar_passive` (P),
    `spar_calmer` (−), `spar_fiercer` (=).
  - `SparringPanel` (`void Bind(PlayMode play)`, `void Sync()`), toggled by F10 in `Main`.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/SparringRosterTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

public class SparringRosterTests
{
    [Fact]
    public void The_class_list_starts_after_the_players_class_and_wraps_both_ways()
    {
        var roster = new SparringRoster(new[] { "konoko_generic", "striker_easy_1", "comguy_1" }, playerClass: "konoko_generic");
        Assert.Equal("striker_easy_1", roster.Selected);
        roster.Next(1);
        Assert.Equal("comguy_1", roster.Selected);
        roster.Next(1);
        Assert.Equal("konoko_generic", roster.Selected);   // the player's class can be a partner too
        roster.Next(-2);
        Assert.Equal("striker_easy_1", roster.Selected);
        Assert.True(roster.Select("comguy_1"));
        Assert.False(roster.Select("nobody"));
        Assert.Null(new SparringRoster(Array.Empty<string>()).Selected);
    }

    [Fact]
    public void Settings_clamp_the_aggression_and_each_partner_gets_its_own_seed()
    {
        var roster = new SparringRoster(new[] { "a" });
        roster.SetAggression(1.4f);
        Assert.Equal(1f, roster.Settings.Aggression);
        roster.SetAggression(-0.2f);
        Assert.Equal(0f, roster.Settings.Aggression);
        roster.SetPassive(true);
        var first = roster.NextSettings();
        var second = roster.NextSettings();
        Assert.True(first.Passive && second.Passive);
        Assert.NotEqual(first.Seed, second.Seed);
    }

    [Fact]
    public void A_partner_spawns_in_front_of_the_player_or_where_there_is_room()
    {
        var d = new CombatDriver();
        var k = d.Add(Vector3.Zero, 0);
        AssertNear(new Vector3(0, 0, 25), SparringRoster.SpawnPoint(d.World, k));

        var walled = new CombatDriver(BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 10), new Vector3(50, 40, 40)));
        var w = walled.Add(Vector3.Zero, 0);
        AssertNear(new Vector3(25, 0, 0), SparringRoster.SpawnPoint(walled.World, w));     // her left (+X)

        d.Add(new Vector3(0, 0, 25), 0);                                                     // someone already stands there
        AssertNear(new Vector3(25, 0, 0), SparringRoster.SpawnPoint(d.World, k));

        var boxed = new CombatDriver(new BoxCollisionWorld().Add(new Vector3(-5, -10, -5), new Vector3(5, 0, 5)));
        var b = boxed.Add(Vector3.Zero, 0);
        Assert.Null(SparringRoster.SpawnPoint(boxed.World, b));                              // no floor anywhere near
    }

    private static void AssertNear(Vector3 expected, Vector3? actual) =>
        Assert.True(actual is { } a && Vector3.Distance(expected, a) < 1e-3f, $"expected {expected}, got {actual}");
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~SparringRosterTests"`
Expected: the build FAILS with `error CS0103: The name 'SparringRoster' does not exist in the current context`.

- [ ] **Step 3: Create `src/OniNextgen.Simulation/SparringRoster.cs`**

Create `src/OniNextgen.Simulation/SparringRoster.cs`:
```csharp
using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>
/// The sparring partners' class list and settings (spec §3.2): which class the next partner is (cycled with keys), its
/// passive mode and aggression, and where in front of the player it can stand.
/// </summary>
public sealed class SparringRoster
{
    /// <summary>A partner appears this far in front of the player (units), or as far as there is room.</summary>
    public const float SpawnDistance = 25f;

    /// <summary>Nobody may stand within this distance of the spawn spot (units).</summary>
    public const float ClearRadius = 8f;

    private int _spawned;

    /// <param name="classNames">The level's placed classes, in placement order.</param>
    /// <param name="playerClass">The player's class: the list starts at the first other class.</param>
    public SparringRoster(IReadOnlyList<string> classNames, string? playerClass = null)
    {
        ClassNames = classNames;
        int first = classNames.ToList().FindIndex(n => n != playerClass);
        Index = first < 0 ? 0 : first;
    }

    public IReadOnlyList<string> ClassNames { get; }
    public int Index { get; private set; }
    public string? Selected => ClassNames.Count == 0 ? null : ClassNames[Index];
    public SparringSettings Settings { get; private set; } = new();

    /// <summary>Steps through the class list, wrapping at both ends.</summary>
    public void Next(int step)
    {
        if (ClassNames.Count == 0) return;
        Index = ((Index + step) % ClassNames.Count + ClassNames.Count) % ClassNames.Count;
    }

    public bool Select(string name)
    {
        int i = ClassNames.ToList().IndexOf(name);
        if (i < 0) return false;
        Index = i;
        return true;
    }

    public void SetPassive(bool passive) => Settings = Settings with { Passive = passive };

    public void SetAggression(float aggression) => Settings = Settings with { Aggression = MathF.Round(Math.Clamp(aggression, 0, 1), 2) };

    /// <summary>The settings of the next partner: the current ones with a fresh seed (deterministic, one per spawn).</summary>
    public SparringSettings NextSettings() => Settings with { Seed = Settings.Seed + ++_spawned };

    /// <summary>
    /// A floor spot for a new partner: <see cref="SpawnDistance"/> in front of <paramref name="player"/>, else to her
    /// left, right or back, else at 60% of the distance; it must have a floor (within 50 units below), room for a
    /// standing character, and nobody within <see cref="ClearRadius"/>. Null when there is no such spot.
    /// </summary>
    public static Vector3? SpawnPoint(CombatWorld world, Fighter player, float distance = SpawnDistance)
    {
        var shape = player.Controller.Shape with { Top = MathF.Max(player.Controller.Shape.Top, 17.5f) };
        foreach (float scale in new[] { 1f, 0.6f })
        foreach (float turn in new[] { 0f, MathF.PI / 2, -MathF.PI / 2, MathF.PI })
        {
            float angle = player.Facing + turn;
            var flat = player.Ground + new Vector2(MathF.Sin(angle), MathF.Cos(angle)) * distance * scale;
            var above = new Vector3(flat.X, player.Position.Y, flat.Y);
            if (world.Level.FindFloor(above, player.Controller.Settings.StepUp, 50) is not { } floor) continue;
            var spot = above with { Y = floor };
            if (!world.Level.Fits(spot, shape)) continue;
            if (world.Fighters.Any(f => Vector2.Distance(f.Ground, flat) < ClearRadius)) continue;
            return spot;
        }
        return null;
    }
}
```

- [ ] **Step 4: Change `game/src/DebugOverlay.cs`**

In `game/src/DebugOverlay.cs`, replace:
```csharp
        "mouse look · wheel zoom · Shift sprint · Alt walk · Space jump · Ctrl/C crouch (in the air: flip) · R respawn · F8 free camera";
```
with:
```csharp
        "mouse look · wheel zoom · Shift sprint · Alt walk · Space jump · Ctrl/C crouch (in the air: flip) · R respawn · F8 free camera\n" +
        "Sparring: G spawn a partner · [ ] partner class · P passive · −/= aggression · X clear · F10 settings panel";
```

- [ ] **Step 5: Change `game/src/Main.cs`**

In `game/src/Main.cs`, replace:
```csharp
    private PlayMode _play = null!;
```
with:
```csharp
    private PlayMode _play = null!;
    private SparringPanel _sparring = null!;
```

In `game/src/Main.cs`, replace:
```csharp
        ui.AddChild(_overlay);
```
with:
```csharp
        ui.AddChild(_overlay);
        _sparring = new SparringPanel { Name = "Sparring" };
        ui.AddChild(_sparring);
        _sparring.Bind(_play);
```

In `game/src/Main.cs`, replace:
```csharp
                SetFlying(!_flying);
```
with:
```csharp
                SetFlying(!_flying);
                break;
            case Key.F10 when _play.Active && !_picker.Visible:
                _sparring.Visible = !_sparring.Visible;
                _sparring.Sync();
                UpdatePlayFocus();
```

In `game/src/Main.cs`, replace:
```csharp
            var (level, characters, player) = await Task.Run(() =>
            {
                var loaded = LevelLoader.Load(data, number, new LoadOptions { Progress = p => _loading.Report(0.8f * p) });
                // Play loads the player start's class once more, with its movement animations, while the files are open.
                var setup = play ? PlayerLoader.Load(data, number) : null;
                return (loaded, LoadLevelCharacters(data, number), setup);
```
with:
```csharp
            var (level, characters, player, classes) = await Task.Run(() =>
            {
                var loaded = LevelLoader.Load(data, number, new LoadOptions { Progress = p => _loading.Report(0.8f * p) });
                // Play loads the player start's class once more, with its animations, and every placed class for the
                // sparring partners (milestone 4 spec §3.2), while the files are open.
                var setup = play ? PlayerLoader.Load(data, number) : null;
                var placed = play ? CombatClassLoader.LoadPlaced(data, number) : null;
                return (loaded, LoadLevelCharacters(data, number), setup, placed);
```

In `game/src/Main.cs`, replace:
```csharp
            if (player is not null) StartPlay(player);
```
with:
```csharp
            if (player is not null) StartPlay(player, classes ?? Array.Empty<CombatClass>());
```

In `game/src/Main.cs`, replace:
```csharp
    private void StartPlay(PlayerSetup player)
```
with:
```csharp
    private void StartPlay(PlayerSetup player, IReadOnlyList<CombatClass> classes)
```

In `game/src/Main.cs`, replace:
```csharp
        _play.Start(player, _characterTextures, script, _args.Play ? _args.Orbit : null, _args.Spawn);
```
with:
```csharp
        _play.Start(player, _characterTextures, script, _args.Play ? _args.Orbit : null, _args.Spawn);
        _play.SetClasses(classes);
```

In `game/src/Main.cs`, replace:
```csharp
        _play.Stop();
```
with:
```csharp
        _play.Stop();
        _sparring.Visible = false;
```

In `game/src/Main.cs`, replace:
```csharp
        if (!_args.Batch) Input.MouseMode = playing ? Input.MouseModeEnum.Captured : Input.MouseModeEnum.Visible;
```
with:
```csharp
        // The sparring panel keeps the fight going but needs the mouse.
        if (!_args.Batch) Input.MouseMode = playing && !_sparring.Visible ? Input.MouseModeEnum.Captured : Input.MouseModeEnum.Visible;
```

- [ ] **Step 6: Change `game/src/PlayInput.cs`**

In `game/src/PlayInput.cs`, replace:
```csharp
    public const string Punch = "punch", Kick = "kick", Respawn = "respawn";
```
with:
```csharp
    public const string Punch = "punch", Kick = "kick", Respawn = "respawn";
    public const string SparSpawn = "spar_spawn", SparClear = "spar_clear", SparPrevious = "spar_previous", SparNext = "spar_next";
    public const string SparPassive = "spar_passive", SparCalmer = "spar_calmer", SparFiercer = "spar_fiercer";
```

In `game/src/PlayInput.cs`, replace:
```csharp
        Add(Respawn, Key.R);
```
with:
```csharp
        Add(Respawn, Key.R);
        Add(SparSpawn, Key.G);
        Add(SparClear, Key.X);
        Add(SparPrevious, Key.Bracketleft);
        Add(SparNext, Key.Bracketright);
        Add(SparPassive, Key.P);
        Add(SparCalmer, Key.Minus);
        Add(SparFiercer, Key.Equal);
```

- [ ] **Step 7: Change `game/src/PlayMode.cs`**

In `game/src/PlayMode.cs`, replace:
```csharp
    private readonly Dictionary<Character, CharacterAssets> _assets = new();
```
with:
```csharp
    private readonly Dictionary<Character, CharacterAssets> _assets = new();
    private readonly Dictionary<string, CombatClass> _classes = new(StringComparer.Ordinal);
```

In `game/src/PlayMode.cs`, replace:
```csharp
    public bool Active => _player is not null;
```
with:
```csharp
    public bool Active => _player is not null;

    /// <summary>The sparring partners' class list and settings (the level's placed classes).</summary>
    public SparringRoster Roster { get; private set; } = new(Array.Empty<string>());

    /// <summary>Raised when the roster's selection or settings change (the sparring panel follows it).</summary>
    public event Action? RosterChanged;
```

In `game/src/PlayMode.cs`, replace:
```csharp
        Render(1, 0);
```
with:
```csharp
        Render(1, 0);
    }

    /// <summary>The classes a sparring partner can be (the level's placed classes, loaded with their animations).</summary>
    public void SetClasses(IReadOnlyList<CombatClass> classes)
    {
        _classes.Clear();
        foreach (var c in classes) _classes[c.Name] = c;
        Roster = new SparringRoster(classes.Select(c => c.Name).ToList(), _setup?.Character.ClassName);
        RosterChanged?.Invoke();
    }

    /// <summary>
    /// G: a sparring partner of the roster's class in front of Konoko (or where there is room), facing her, on the other
    /// team. Null when there is no class or no room.
    /// </summary>
    public Fighter? SpawnPartner(string? className = null)
    {
        if (_world is null || _player is null) return null;
        if ((className ?? Roster.Selected) is not { } name || !_classes.TryGetValue(name, out var combatClass)) return null;
        if (SparringRoster.SpawnPoint(_world, _player) is not { } spot) return null;
        var to = _player.Ground - new System.Numerics.Vector2(spot.X, spot.Z);
        return AddFighter(combatClass, spot, MathF.Atan2(to.X, to.Y), new SparringBrain(Roster.NextSettings()), team: 1);
    }

    /// <summary>X: removes every sparring partner (and the bodies of the dead).</summary>
    public void ClearPartners()
    {
        if (_world is null) return;
        foreach (var f in _world.Fighters.Where(f => f != _player).ToList()) RemoveFighter(f);
    }

    /// <summary>Applies the roster's passive mode and aggression to every partner (each keeps its own seed).</summary>
    public void UpdatePartners()
    {
        if (_world is not null)
            foreach (var f in _world.Fighters)
                if (f.Brain is SparringBrain brain) brain.Settings = Roster.Settings with { Seed = brain.Settings.Seed };
        RosterChanged?.Invoke();
```

In `game/src/PlayMode.cs`, replace:
```csharp
        else return;
        GetViewport().SetInputAsHandled();
    }

    /// <summary>The overlay lines: movement, then combat (health, current attack, lock target, last hit).</summary>
```
with:
```csharp
        else if (!HandleSparringKey(e)) return;
        GetViewport().SetInputAsHandled();
    }

    /// <summary>The sparring keys (G spawn, X clear, [ ] class, P passive, − = aggression); true when one was pressed.</summary>
    public bool HandleSparringKey(InputEvent e)
    {
        if (e.IsActionPressed(PlayInput.SparSpawn)) SpawnPartner();
        else if (e.IsActionPressed(PlayInput.SparClear)) ClearPartners();
        else if (e.IsActionPressed(PlayInput.SparPrevious)) Roster.Next(-1);
        else if (e.IsActionPressed(PlayInput.SparNext)) Roster.Next(1);
        else if (e.IsActionPressed(PlayInput.SparPassive)) Roster.SetPassive(!Roster.Settings.Passive);
        else if (e.IsActionPressed(PlayInput.SparCalmer)) Roster.SetAggression(Roster.Settings.Aggression - 0.25f);
        else if (e.IsActionPressed(PlayInput.SparFiercer)) Roster.SetAggression(Roster.Settings.Aggression + 0.25f);
        else return false;
        UpdatePartners();
        return true;
    }

    /// <summary>The overlay lines: movement, then combat (health, current attack, lock target, last hit), then sparring.</summary>
```

In `game/src/PlayMode.cs`, replace:
```csharp
            return $"{move}\nfight: health {p.Health}/{p.MaxHealth}{(p.Alive ? "" : " (dead: R respawns)")} · attack {attack} · " +
                   $"lock {target} · last hit {last} · {_world!.Fighters.Count - 1} others";
```
with:
```csharp
            var partners = _world!.Fighters.Where(f => f != p).ToList();
            string sparring = $"sparring: {partners.Count(f => f.Alive)} up, {partners.Count(f => !f.Alive)} down · next {Roster.Selected ?? "-"} " +
                              $"({(Roster.Settings.Passive ? "passive" : $"aggression {Roster.Settings.Aggression:0.##}")}) · " +
                              "G spawn · [ ] class · P passive · −/= aggression · X clear · F10 panel";
            return $"{move}\nfight: health {p.Health}/{p.MaxHealth}{(p.Alive ? "" : " (dead: R respawns)")} · attack {attack} · " +
                   $"lock {target} · last hit {last}\n{sparring}";
```

- [ ] **Step 8: Create `game/src/SparringPanel.cs`**

Create `game/src/SparringPanel.cs`:
```csharp
using System;
using Godot;

namespace OniNextgen.Game;

/// <summary>
/// The sparring settings panel (spec §3.2, F10 in Play): the partner class, passive mode, aggression, spawn and clear.
/// It edits <see cref="PlayMode.Roster"/> and follows it when the keys change it.
/// </summary>
public partial class SparringPanel : PanelContainer
{
    private readonly OptionButton _classes = new() { CustomMinimumSize = new Vector2(260, 0) };
    private readonly CheckBox _passive = new() { Text = "Passive (stands and blocks, never attacks)" };
    private readonly HSlider _aggression = new() { MinValue = 0, MaxValue = 1, Step = 0.05, CustomMinimumSize = new Vector2(200, 0) };
    private readonly Label _aggressionValue = new();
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
        var box = new VBoxContainer();
        AddChild(box);
        box.AddChild(new Label { Text = "Sparring partners" });
        box.AddChild(_classes);
        box.AddChild(_passive);
        var row = new HBoxContainer();
        row.AddChild(new Label { Text = "Aggression" });
        row.AddChild(_aggression);
        row.AddChild(_aggressionValue);
        box.AddChild(row);
        var buttons = new HBoxContainer();
        var spawn = new Button { Text = "Spawn (G)" };
        var clear = new Button { Text = "Clear (X)" };
        buttons.AddChild(spawn);
        buttons.AddChild(clear);
        box.AddChild(buttons);
        box.AddChild(new Label { Text = "F10 closes" });

        _classes.ItemSelected += index =>
        {
            if (_syncing || _play is null) return;
            _play.Roster.Select(_classes.GetItemText((int)index));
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
        spawn.Pressed += () => _play?.SpawnPartner();
        clear.Pressed += () => _play?.ClearPartners();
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
        _passive.ButtonPressed = roster.Settings.Passive;
        _aggression.Value = roster.Settings.Aggression;
        _aggressionValue.Text = $"{roster.Settings.Aggression:0.00}";
        _syncing = false;
    }
}
```

- [ ] **Step 9: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~SparringRosterTests"`
Expected: PASS: 3 passed.

- [ ] **Step 10: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 415 passed and 30 skipped without the data; 445 passed and none skipped with it; the game builds with 0 errors.

- [ ] **Step 11: Check that movement has not regressed**

Run: `WALK_HEADLESS=1 bash scripts/walk-check.sh`
Expected: 30 lines (28 walks and 2 stair climbs), each `… ok · …` with `0 inside · 0 unsupported`, exit code 0: movement has
not regressed (the numbers equal milestone 3's, e.g. AE level 1 `travelled 175.6 units`, level 11 `longest fall 28.6`).

- [ ] **Step 12: Commit**

```bash
git add game/src/DebugOverlay.cs \
  game/src/Main.cs \
  game/src/PlayInput.cs \
  game/src/PlayMode.cs \
  game/src/SparringPanel.cs \
  src/OniNextgen.Simulation/SparringRoster.cs \
  tests/OniNextgen.Formats.Tests/Simulation/SparringRosterTests.cs
git commit -m "Add sparring partners to Play: class list, spawn, clear, passive and aggression" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```


### Task 16: Automated duels

Spec §3.2 and §4: `--duel=CLASS` spawns a partner of a placed class in front of Konoko once she stands on the
floor; with `--input` the run records a `DuelCheck` and, after `--settle` frames, prints one `duel level N …` line and
quits with 0 (passed) or 6 (failed). Pass: no fighter's capsule inside level geometry, no two colliding fighters inside
each other, both lost health, and 60+ FPS when windowed. `--aggression=0..1` and `--passive` set the partners (also for
screenshots). `scripts/duel-check.sh` runs AE and vanilla levels 1, 3, 8, 11, 13 and 19 against a striker, comguy,
tanker, ninja, red and elite with a fixed 21-second script (approach, punch combo, sweep, kicks, forward + punch, which
throws when she is close enough), failing on any ERROR or exception line.

**Files:**
- Create: `src/OniNextgen.Simulation/DuelCheck.cs`, `scripts/duel-check.sh`
- Modify: `game/src/Main.cs`, `game/src/PlayMode.cs`, `game/src/ViewerArgs.cs`
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/DuelCheckTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Support/CombatDriver.cs`, `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs`

**Interfaces:**
- Consumes: Tasks 4–15: `CombatWorld.Fighters/Hits/Level`, `CombatWorld.Overlap`, `Fighter.Collides/Health/Name`, `HitOutcome`,
  `ICollisionWorld.Fits`, `PlayMode.SpawnPartner`, `Main.ReportWalkCheck/OnScriptFinished/StartPlay`, `ViewerArgs`.
- Produces:
  - `sealed class DuelCheck(Fighter player, Fighter partner)`: `const float MinimumFps = 60`, `const float ContactTolerance = 0.1f`,
    `int Ticks`, `int InsideTicks`, `int OverlapTicks`, `int Hits`, `int Blocked`, `int Thrown`,
    `void Record(CombatWorld world, ICollisionWorld level)`, `IReadOnlyList<string> Failures(double? fps)`, `string Summary(double? fps)`.
  - `ViewerArgs`: `string? Duel` (`--duel=`), `float? Aggression` (`--aggression=`, 0..1), `bool Passive` (`--passive`).
  - `PlayMode`: `void StartDuel(string className)`, `DuelCheck? Duel`, `event Action<string>? DuelFailed`.
  - `scripts/duel-check.sh` (`DUEL_HEADLESS=1`, `DUEL_PAIRS`, `DUEL_INPUT`).
  - Test support: `CombatDriver.Add(…, float? floorSearch = 50)`.

- [ ] **Step 1: Write the failing tests**

In `tests/OniNextgen.Formats.Tests/Support/CombatDriver.cs`, replace:
```csharp
    public Fighter Add(Vector3 position, float facing, int team = 0, FighterSetup? setup = null, int? health = null)
    {
        Fighter? self = null;
        self = World.Spawn(setup ?? Konoko, position, facing,
            new DelegateBrain((w, f) => Scripts.TryGetValue(f.Id, out var s) ? s(w.Tick) : CombatIntent.None), team, health);
        return self;
    }
```
with:
```csharp
    public Fighter Add(Vector3 position, float facing, int team = 0, FighterSetup? setup = null, int? health = null,
        float? floorSearch = 50) =>
        World.Spawn(setup ?? Konoko, position, facing,
            new DelegateBrain((w, f) => Scripts.TryGetValue(f.Id, out var s) ? s(w.Tick) : CombatIntent.None), team, health, floorSearch);
```

Create `tests/OniNextgen.Formats.Tests/Simulation/DuelCheckTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

public class DuelCheckTests
{
    [Fact]
    public void A_fight_on_open_ground_where_both_get_hurt_passes()
    {
        var (d, k, p) = CombatDriver.Duel(30);
        p.Brain = new SparringBrain(new SparringSettings { Aggression = 1, Seed = 5 });
        d.Scripts[k.Id] = t => new CombatIntent(new MovementIntent(Vector2.Zero, Crouch: t % 90 == 60), Punch: t % 90 is 0 or 10 or 30,
            Kick: t % 90 == 60, Target: p);
        var check = new DuelCheck(k, p);
        d.Run(1200, w => check.Record(w, w.Level));
        Assert.Empty(check.Failures(fps: 120));
        Assert.True(check.Hits > 0);
        Assert.StartsWith("ok · 1200 ticks", check.Summary(120));
    }

    [Fact]
    public void A_duel_where_one_side_is_never_hurt_or_the_frame_rate_is_low_fails()
    {
        var (d, k, p) = CombatDriver.Duel(60);
        var check = new DuelCheck(k, p);
        d.Run(60, w => check.Record(w, w.Level));
        Assert.Equal(new[] { "konoko lost no health", "konoko lost no health", "40 FPS" }, check.Failures(fps: 40));
        Assert.StartsWith("FAILED (", check.Summary(40));
    }

    [Fact]
    public void Fighters_inside_the_level_or_inside_each_other_are_counted()
    {
        var level = BoxCollisionWorld.Flat().Add(new Vector3(-5, 0, 18), new Vector3(5, 30, 22));   // a pillar around b
        var d = new CombatDriver(level);
        var a = d.Add(Vector3.Zero, 0);
        var b = d.Add(new Vector3(0, 0, 20), MathF.PI, team: 1, floorSearch: null);
        var check = new DuelCheck(a, b);
        check.Record(d.World, level);
        Assert.Equal(1, check.InsideTicks);
        Assert.Equal(0, check.OverlapTicks);
        var c = d.Add(new Vector3(1, 0, 0), 0, team: 1, floorSearch: null);                          // standing inside a
        check.Record(d.World, level);
        Assert.Equal(1, check.OverlapTicks);
        Assert.Equal(2, check.Ticks);
    }
}
```

In `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs`, replace:
```csharp
    [Fact]
    public void Character_all_is_the_smoke_run()
```
with:
```csharp
    [Fact]
    public void Duel_names_the_partner_class_and_aggression_is_a_fraction()
    {
        var args = ViewerArgs.Parse(new[] { "--level=1", "--play", "--duel=striker_easy_1", "--aggression=0.8", "--input=wait:1s" });
        Assert.Equal("striker_easy_1", args.Duel);
        Assert.Equal(0.8f, args.Aggression);
        Assert.True(args.ScriptedPlay);
        Assert.False(args.Passive);
        Assert.True(ViewerArgs.Parse(new[] { "--duel=comguy_1", "--passive" }).Passive);
        Assert.Null(ViewerArgs.Parse(new[] { "--aggression=1.5" }).Aggression);
        Assert.Null(ViewerArgs.Parse(new[] { "--duel=" }).Duel);
    }

    [Fact]
    public void Character_all_is_the_smoke_run()
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~DuelCheckTests|FullyQualifiedName~ViewerArgsTests"`
Expected: the build FAILS with `error CS0246: The type or namespace name 'DuelCheck' could not be found` and
`error CS1061: 'ViewerArgs' does not contain a definition for 'Duel'` (and `'Aggression'`, `'Passive'`).

- [ ] **Step 3: Create `src/OniNextgen.Simulation/DuelCheck.cs`**

Create `src/OniNextgen.Simulation/DuelCheck.cs`:
```csharp
using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>
/// The automated duel check of a scripted Play run (milestone 4 spec §4): records every tick and decides whether the
/// duel passed. Pass: no fighter's capsule overlaps level geometry, no two colliding fighters overlap, both sides lost
/// health, and (when measured) the frame rate is at least 60.
/// </summary>
public sealed class DuelCheck
{
    public const float MinimumFps = 60;

    /// <summary>The overlap tests shrink capsules and cylinders this much, so resting contact does not count (units).</summary>
    public const float ContactTolerance = 0.1f;

    private readonly Fighter _player, _partner;
    private readonly int _playerStart, _partnerStart;

    public DuelCheck(Fighter player, Fighter partner)
    {
        _player = player;
        _partner = partner;
        _playerStart = player.Health;
        _partnerStart = partner.Health;
    }

    public int Ticks { get; private set; }

    /// <summary>Ticks in which some fighter's capsule overlapped level geometry.</summary>
    public int InsideTicks { get; private set; }

    /// <summary>Ticks in which two colliding fighters overlapped.</summary>
    public int OverlapTicks { get; private set; }

    public int Hits { get; private set; }
    public int Blocked { get; private set; }
    public int Thrown { get; private set; }

    /// <summary>Call after every world step.</summary>
    public void Record(CombatWorld world, ICollisionWorld level)
    {
        Ticks++;
        bool inside = false, overlap = false;
        var fighters = world.Fighters;
        for (int i = 0; i < fighters.Count; i++)
        {
            var c = fighters[i].Controller;
            var inner = new CharacterShape(c.Shape.Radius - ContactTolerance, c.Shape.Bottom + ContactTolerance, c.Shape.Top - ContactTolerance);
            inside |= !level.Fits(c.Position, inner);
            for (int j = i + 1; j < fighters.Count; j++)
                if (fighters[i].Collides && fighters[j].Collides && CombatWorld.Overlap(fighters[i], fighters[j]) is > ContactTolerance)
                    overlap = true;
        }
        if (inside) InsideTicks++;
        if (overlap) OverlapTicks++;
        foreach (var hit in world.Hits)
        {
            if (hit.Outcome == HitOutcome.Blocked) Blocked++;
            else if (hit.Outcome == HitOutcome.Thrown) Thrown++;
            else Hits++;
        }
    }

    /// <summary>Why the duel failed; empty when it passed. <paramref name="fps"/> null means not measured (headless).</summary>
    public IReadOnlyList<string> Failures(double? fps)
    {
        var failures = new List<string>();
        if (Ticks == 0) failures.Add("no ticks ran");
        if (InsideTicks > 0) failures.Add($"inside level geometry for {InsideTicks} ticks");
        if (OverlapTicks > 0) failures.Add($"fighters overlapped for {OverlapTicks} ticks");
        if (_player.Health >= _playerStart) failures.Add($"{_player.Name} lost no health");
        if (_partner.Health >= _partnerStart) failures.Add($"{_partner.Name} lost no health");
        if (fps is { } f && f < MinimumFps) failures.Add($"{f:0} FPS");
        return failures;
    }

    public string Summary(double? fps)
    {
        var failures = Failures(fps);
        string verdict = failures.Count == 0 ? "ok" : "FAILED (" + string.Join("; ", failures) + ")";
        return $"{verdict} · {Ticks} ticks · {_player.Name} {_playerStart}→{_player.Health} · {_partner.Name} {_partnerStart}→{_partner.Health} · " +
               $"{Hits} hits, {Blocked} blocked, {Thrown} throw damage · {InsideTicks} inside · {OverlapTicks} overlapping · " +
               $"fps {(fps is { } v ? v.ToString("0") : "n/a")}";
    }
}
```

- [ ] **Step 4: Change `game/src/Main.cs`**

In `game/src/Main.cs`, replace:
```csharp
        _play.ScriptFinished += OnScriptFinished;
```
with:
```csharp
        _play.ScriptFinished += OnScriptFinished;
        _play.DuelFailed += message => Fail($"Duel: {message}");
```

In `game/src/Main.cs`, replace:
```csharp
        _play.SetClasses(classes);
```
with:
```csharp
        _play.SetClasses(classes);
        if (_args.Aggression is { } aggression) _play.Roster.SetAggression(aggression);
        if (_args.Passive) _play.Roster.SetPassive(true);
        if (_args.Duel is { } duel) _play.StartDuel(duel);
```

In `game/src/Main.cs`, replace:
```csharp
    /// <summary>Prints the walk-check line and quits: 0 passed, 5 failed (FPS is judged only with a window).</summary>
    private void ReportWalkCheck()
    {
        var check = _play.Check!;
        double? fps = DisplayServer.GetName() == "headless" ? null : Engine.GetFramesPerSecond();
```
with:
```csharp
    /// <summary>
    /// Prints the walk-check line and quits: 0 passed, 5 failed; a duel prints its duel-check line instead and quits with
    /// 0 or 6 (FPS is judged only with a window).
    /// </summary>
    private void ReportWalkCheck()
    {
        double? fps = DisplayServer.GetName() == "headless" ? null : Engine.GetFramesPerSecond();
        if (_play.Duel is { } duel)
        {
            var partner = _play.World!.Fighters.FirstOrDefault(f => f != _play.Player)?.Name ?? "?";
            GD.Print($"duel level {_levelNumber} '{_play.Setup?.Character.ClassName}' vs '{partner}': {duel.Summary(fps)}");
            GetTree().Quit(duel.Failures(fps).Count == 0 ? 0 : 6);
            return;
        }
        if (_args.Duel is not null)
        {
            Fail("Duel: the partner never appeared");
            return;
        }
        var check = _play.Check!;
```

- [ ] **Step 5: Change `game/src/PlayMode.cs`**

In `game/src/PlayMode.cs`, replace:
```csharp
    private bool _punchClicked, _kickClicked;

    /// <summary>Raised once, on the tick the input script ends.</summary>
    public event Action? ScriptFinished;
```
with:
```csharp
    private bool _punchClicked, _kickClicked;
    private string? _pendingDuel;

    /// <summary>Raised once, on the tick the input script ends.</summary>
    public event Action? ScriptFinished;

    /// <summary>Raised when the duel's partner cannot be spawned (unknown class, no room in front of Konoko).</summary>
    public event Action<string>? DuelFailed;

    /// <summary>The duel check of a scripted duel (<c>--duel</c> with <c>--input</c>), once its partner stands.</summary>
    public DuelCheck? Duel { get; private set; }
```

In `game/src/PlayMode.cs`, replace:
```csharp
    public void Stop()
    {
```
with:
```csharp
    /// <summary>
    /// <c>--duel</c>: a partner of <paramref name="className"/> is spawned in front of Konoko once she stands on the floor;
    /// a scripted run then records a <see cref="DuelCheck"/>.
    /// </summary>
    public void StartDuel(string className) => _pendingDuel = className;

    public void Stop()
    {
        _pendingDuel = null;
        Duel = null;
```

In `game/src/PlayMode.cs`, replace:
```csharp
        }
        _brain.Input = _script?.Controls(_scriptTick, _camera.Yaw) ?? PlayInput.Read(_camera.Yaw, _punchClicked, _kickClicked);
```
with:
```csharp
        }
        if (_pendingDuel is { } duel)
        {
            _pendingDuel = null;
            if (SpawnPartner(duel) is { } partner)
            {
                if (_script is not null) Duel = new DuelCheck(_player, partner);
            }
            else
            {
                DuelFailed?.Invoke(_classes.ContainsKey(duel)
                    ? $"no room for a '{duel}' partner in front of the player start"
                    : $"'{duel}' is not placed in this level (classes: {string.Join(", ", _classes.Keys)})");
            }
        }
        _brain.Input = _script?.Controls(_scriptTick, _camera.Yaw) ?? PlayInput.Read(_camera.Yaw, _punchClicked, _kickClicked);
```

In `game/src/PlayMode.cs`, replace:
```csharp
        Check?.Record(_player.Controller, _level);
```
with:
```csharp
        Check?.Record(_player.Controller, _level);
        Duel?.Record(_world, _level);
```

- [ ] **Step 6: Change `game/src/ViewerArgs.cs`**

In `game/src/ViewerArgs.cs`, replace:
```csharp
/// option, off by default).
```
with:
```csharp
/// option, off by default).
/// Duels (milestone 4): --duel=CLASS with --play spawns a sparring partner of that placed class in front of Konoko at
/// the start; with --input the run reports a duel check (like the walk check) instead; --aggression=0..1 sets the
/// partners' aggression (default 0.5); --passive makes them passive (they face her and block, for screenshots).
```

In `game/src/ViewerArgs.cs`, replace:
```csharp
    bool FlipLift = false)
```
with:
```csharp
    bool FlipLift = false, string? Duel = null, float? Aggression = null, bool Passive = false)
```

In `game/src/ViewerArgs.cs`, replace:
```csharp
        bool exitAfterLoad = false, printLevels = false, collision = false, play = false, flipLift = false;
        float[]? camera = null, orbit = null, spawn = null, look = null;
        string? screenshot = null, character = null, animation = null, input = null;
```
with:
```csharp
        bool exitAfterLoad = false, printLevels = false, collision = false, play = false, flipLift = false, passive = false;
        float[]? camera = null, orbit = null, spawn = null, look = null;
        string? screenshot = null, character = null, animation = null, input = null, duel = null;
        float? aggression = null;
```

In `game/src/ViewerArgs.cs`, replace:
```csharp
        }
        return new ViewerArgs(level, exitAfterLoad, printLevels, camera, screenshot, character, animation, frame, orbit, settle,
            collision, play, input, spawn, look, flipLift);
```
with:
```csharp
            else if (arg == "--passive")
                passive = true;
            else if (arg.StartsWith("--duel=", StringComparison.Ordinal) && arg.Length > "--duel=".Length)
                duel = arg["--duel=".Length..];
            else if (arg.StartsWith("--aggression=", StringComparison.Ordinal) && ParseFloats(arg["--aggression=".Length..], 1) is [var a] && a is >= 0 and <= 1)
                aggression = a;
        }
        return new ViewerArgs(level, exitAfterLoad, printLevels, camera, screenshot, character, animation, frame, orbit, settle,
            collision, play, input, spawn, look, flipLift, duel, aggression, passive);
```

- [ ] **Step 7: Create `scripts/duel-check.sh`**

Create `scripts/duel-check.sh`:
```bash
#!/usr/bin/env bash
# Automated duels (milestone 4 spec §4). In six levels of both data sets, Play spawns Konoko at the player start and a
# sparring partner of a class the level places in front of her; Konoko follows a fixed script (approach, punch combo,
# sweep, kicks, forward + punch, which throws when she is close enough) for about 21 s while the partner fights back with
# its own moves. One line per duel. Pass: no exception or ERROR line, no fighter inside level geometry, no two
# fighters inside each other, both lost health, and 60+ FPS after --settle=300 frames. Windowed by default (FPS is
# measured); DUEL_HEADLESS=1 runs headless at a fixed 60 ticks per frame (fast, no FPS judgement). A run that Godot
# aborts (exit 134) after printing its line is retried once. Works with macOS's bash 3.2.
set -euo pipefail
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
: "${ONI_DATA_AE:?set ONI_DATA_AE}"
: "${ONI_DATA_VANILLA:?set ONI_DATA_VANILLA}"
root="$(cd "$(dirname "$0")/.." && pwd)"
cycle="forward:40t,punch:1t,wait:8t,punch:1t,wait:20t,punch:1t,wait:40t,crouch+kick:1t,wait:50t,kick:1t,wait:10t,kick:1t,wait:60t,forward+punch:1t,wait:60t"
duel="${DUEL_INPUT:-wait:1s,$cycle,$cycle,$cycle,$cycle}"
# level:class pairs; every class is placed in that level in both data sets.
pairs="${DUEL_PAIRS:-1:striker_easy_1 3:comguy_1 8:tanker_easy_1 11:ninja_easy_1 13:red_med_1 19:elite_med_1}"
mode=()
[ "${DUEL_HEADLESS:-0}" = "1" ] && mode=(--headless --fixed-fps 60)
status=0

# attempt FOLDER ARGS…: one Godot run; sets OUT, CODE and LINE (the duel line, if any).
attempt() {
  local folder="$1"
  shift
  CODE=0
  OUT="$(ONI_DATA="$folder" "$GODOT" ${mode[@]+"${mode[@]}"} --path "$root/game" -- --play "$@" 2>&1)" || CODE=$?
  LINE="$(echo "$OUT" | grep -E '^duel level ' | tail -1 || true)"
}

for set in AE VANILLA; do
  var="ONI_DATA_$set"
  folder="${!var}"
  for pair in $pairs; do
    n="${pair%%:*}"
    class="${pair#*:}"
    note=""
    attempt "$folder" --level="$n" --duel="$class" --input="$duel" --settle=300
    if [ "$CODE" -eq 134 ] && [ -n "$LINE" ]; then
      echo "[$set] level $n: Godot aborted (exit 134) after the duel line, retrying once"
      note=" (after a retry)"
      attempt "$folder" --level="$n" --duel="$class" --input="$duel" --settle=300
    fi
    errors="$(echo "$OUT" | grep -E '^(ERROR|SCRIPT ERROR|USER ERROR)|Exception' | head -3 || true)"
    if [ "$CODE" -eq 0 ] && [ -n "$LINE" ] && [ -z "$errors" ]; then
      echo "[$set] $LINE$note"
    else
      echo "[$set] level $n vs $class FAILED (exit $CODE)$note $LINE"
      [ -n "$errors" ] && echo "$errors"
      [ -z "$LINE" ] && echo "$OUT" | tail -20
      status=1
    fi
  done
done
exit $status
```
Make it executable:
```bash
chmod +x scripts/duel-check.sh
```

- [ ] **Step 8: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~DuelCheckTests|FullyQualifiedName~ViewerArgsTests"`
Expected: PASS: 21 passed.

- [ ] **Step 9: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 419 passed and 30 skipped without the data; 449 passed and none skipped with it; the game builds with 0 errors.

- [ ] **Step 10: Run the duels headless**

Run: `DUEL_HEADLESS=1 bash scripts/duel-check.sh`
Expected (about 25 s): 12 lines, exit 0, e.g.
`[AE] duel level 1 'konoko_generic' vs 'striker_easy_1': ok · 1539 ticks · konoko_generic 200→191 · striker_easy_1 40→0 · 3 hits, 3 blocked, 2 throw damage · 0 inside · 0 overlapping · fps n/a`
and the VANILLA lines identical to the AE ones (the world is deterministic). A rare Godot abort at exit (134) is
retried once and reported.

- [ ] **Step 11: Run the duels windowed (FPS)**

Run: `bash scripts/duel-check.sh`
Expected (about 5 min): the same 12 lines with `fps` 60 or more (118–145 on the reference Mac), exit 0. FPS below 60 is a
failure: report it with the overlay's draw calls and primitives, do not lower the bar.

- [ ] **Step 12: Check that movement has not regressed**

Run: `WALK_HEADLESS=1 bash scripts/walk-check.sh`
Expected: 30 lines (28 walks and 2 stair climbs), each `… ok · …` with `0 inside · 0 unsupported`, exit code 0: movement has
not regressed (the numbers equal milestone 3's, e.g. AE level 1 `travelled 175.6 units`, level 11 `longest fall 28.6`).

- [ ] **Step 13: Commit**

```bash
git add game/src/Main.cs \
  game/src/PlayMode.cs \
  game/src/ViewerArgs.cs \
  scripts/duel-check.sh \
  src/OniNextgen.Simulation/DuelCheck.cs \
  tests/OniNextgen.Formats.Tests/Simulation/DuelCheckTests.cs \
  tests/OniNextgen.Formats.Tests/Support/CombatDriver.cs \
  tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs
git commit -m "Add automated duels: --duel, the duel check and duel-check.sh" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```


### Task 17: Visual verification and documentation

**Executed by an agent judging screenshots; the user's sign-off on the feel stays pending** (spec Done-when 7), as in
milestones 1–3. The screenshots the spec asks for (§4: a combo, a throw mid-way, a knockdown and get-up, a block) and a
few more (the soft lock backing away, the flip, a duel's FPS) are taken, judged against a decision table and recorded in
the checklist; the rules this milestone added are written into the format notes and the README gets the new controls.

**Files:**
- Modify: `docs/viewer-checklist.md` (append a milestone 4 section), `docs/formats/combat.md` (append §11),
  `docs/formats/throws-and-inputs.md` (append §10), `README.md`
- Modify only if the decision table in Step 4 requires it, with a unit test first: the file the table names

**Interfaces:**
- Consumes: everything above. Produces no new APIs.

- [ ] **Step 1: Baseline**

```bash
dotnet test
bash scripts/viewer-smoke.sh
WALK_HEADLESS=1 bash scripts/walk-check.sh
DUEL_HEADLESS=1 bash scripts/duel-check.sh
```
Expected: 449 tests pass (real-data tests included, none skipped); 30 smoke lines, exit 0; 30 walk-check lines, exit 0;
12 duel lines, exit 0.

- [ ] **Step 2: Take the screenshots**

```bash
shot() {   # shot NAME LEVEL ARGS…: one scripted Play run that freezes and saves $SHOTS/NAME.png
  local name="$1" level="$2"; shift 2
  ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- --level="$level" --play "$@" --screenshot="$SHOTS/$name.png" \
    > /dev/null 2>&1 || echo "FAILED: $name"
}
duel="--duel=striker_easy_1"
shot combo 1 $duel --input=wait:100t,punch:1t,wait:8t,punch:1t,wait:20t,punch:1t,wait:12t --orbit=70,-12,4 --settle=3
shot throw 1 $duel --passive --input=wait:30t,forward:30t,forward+punch:1t,wait:40t --orbit=80,-12,4.5 --settle=3
shot knockdown 1 $duel --passive --input=wait:30t,forward:20t,wait:40t,crouch+punch:1t,wait:60t --orbit=80,-12,4.5 --settle=3
for wait in 205 215 225 235; do
  shot "getup-$wait" 1 $duel --passive --input=wait:30t,forward:20t,wait:40t,crouch+punch:1t,wait:${wait}t --orbit=80,-12,4.5 --settle=3
done
shot block 1 $duel --passive --input=wait:30t,forward:20t,wait:40t,punch:1t,wait:10t --orbit=80,-12,4.5 --settle=3
shot lock-back 1 $duel --passive --input=wait:30t,back:40t --orbit=60,-15,4 --settle=3
shot flip 1 --input=wait:30t,forward:40t,forward+jump:1t,forward:8t,forward+crouch:1t,forward:14t --orbit=90,-5,4 --settle=3
shot duel-fps 8 --duel=tanker_easy_1 --input=wait:1s,forward:40t,punch:1t,wait:8t,punch:1t,wait:20t,punch:1t,wait:100t --settle=300
```
Expected: 11 PNGs, no `FAILED` line. The overlay updates every 0.25 s, so its text can be up to 15 ticks older than the
picture. What each should show (AE level 1 unless named):
- `combo`: Konoko and the striker close, Konoko mid-punch; overlay `attack KONCOMcomb_p_p` (or `_p_p_p`), `lock striker_easy_1`.
- `throw`: the running Lariat: `play: … KONCOMrun_throw_fw …`, the striker in Konoko's arm, `last hit KONCOMrun_throw_fw_tgt
  konoko_generic → striker_easy_1: thrown, 20 dmg`, the striker's bar at half (20/40).
- `knockdown`: the striker on the floor; `last hit KONCOMpunch_lowa … hit, 11 dmg, KnockdownFoot`.
- `getup-*`: the striker lying in the first, standing in the last; one of them mid-get-up (he waits his dazed time, 96–138
  ticks, after the knockdown ends).
- `block`: the striker in a block pose with a blue flash; `last hit KONCOMcomb_p … blocked, 0 dmg, Block`.
- `lock-back`: Konoko backing away (`KONOKOrun_bk_…`) while still facing the striker.
- `flip`: `Airborne · KONOKOjump_fw_crouch …`, legs tucked.
- `duel-fps` (AE level 8): at least 60 FPS on the first overlay line (120 is the vsync cap).

- [ ] **Step 3: Judge the screenshots**

Open every PNG. For each, decide OK or not and apply this table. Change **only** what you observe, write a unit test
that pins the change first, rerun `dotnet test` and the affected screenshots, and record the before/after file names.

| What you see | Cause to check | Change |
|---|---|---|
| A fighter visibly inside another standing fighter (bodies interpenetrating, not just touching) | character cylinders (radius 3.5) | `CombatWorld.Separate`; `CombatWorldTests` |
| A lying body overlapping a standing one | expected: a lying body keeps its standing cylinder at the feet point | note only |
| The throw victim far from the thrower's hands at the start of the throw | R-ThrowPlace offset frame (+X left) or the slide | `Throws.Spot`; `ThrowTests.Forward_punch_…` |
| A fighter floating or sunk after a reaction or throw | the reaction's heights, or the push lost the floor | `CharacterController.Push`; `ControllerCombatHooksTests` |
| A health bar not above its fighter, or not facing the camera | `FighterView.Render` (`BarAbove`, the camera basis) | `FighterView` |
| A flash that does not go away | `FighterView.Render` clears `MaterialOverlay` after `FlashSeconds` | `FighterView` |
| The back run turns her away from the striker | R-LockTurn while backing (`LockSteeringTypes`) | `CharacterController`; `SoftLockMovementTests` |
| An FPS reading below 60 | a failure (spec Done-when 6) | record the draw calls and primitives from the overlay and stop: report it, do not lower the bar |

- [ ] **Step 4: Record the results in the checklist**

Append to `docs/viewer-checklist.md` (fill every `<…>` with what you saw; leave no placeholder):
```markdown

# Viewer checklist: milestone 4 (hand-to-hand combat)

Visual judgments made by Claude from screenshots on <date>; pending user review of the feel.

Date: <date> · Machine: Apple M1 Max · Godot 4.7.2 · Commit: <sha>

Screenshots: `oni-legal-data/screenshots/m4/` (not committed). Numbers from the real-data tests (every placed class has
every reaction, get-up and death lookup; every placed class spars with Konoko; seven classes have no attacks), the duel
check (12 duels) and the walk check (30 runs, movement unchanged).

## Moments (AE level 1, a striker_easy_1 partner)
| Moment | Overlay | Looks right | Screenshot |
|---|---|---|---|
| Combo | <…> | <…> | combo.png |
| Throw mid-way (running Lariat) | <…> | <…> | throw.png |
| Knockdown | <…> | <…> | knockdown.png |
| Get-up | <…> | <…> | getup-<…>.png |
| Block (blue flash) | <…> | <…> | block.png |
| Soft lock: backing away facing him | <…> | <…> | lock-back.png |
| Jump flip | <…> | <…> | flip.png |

Duels (`scripts/duel-check.sh`, windowed): <12 lines' verdicts>; FPS <min>–<max>. Walk checks: <min>–<max> FPS.

## Pending the user (needs a person at the keyboard)
- The feel of the fight (Done-when 7): left/right click punch and kick, combos (P,P,P; P,P,K; K,K,K; K,K,forward+K),
  direction attacks, crouch attacks, Rising Fury (crouch, release, punch), the Willow and Twister kicks, running and
  jumping attacks, the flip (`--flip-lift` to try the optional lift), throws (forward + punch/kick next to an opponent),
  get-ups (a direction or a button while lying), R respawn.
- The soft lock: range 40 units, cone ±60°, S backs away and A/D circle while facing the target; the lock holds while he
  is in range and drops 30 ticks after he leaves it.
- Sparring: G spawn, [ ] class, P passive, −/= aggression, X clear, F10 panel; how often partners guard and how hard
  they hit.
- Knockback distance and duration (0.4 × damage over 8 ticks), the block angle (20°), Konoko's invulnerable knockdowns.

## Findings
- <every deviation, fix (with before/after screenshot names) or note for a later milestone>
```

- [ ] **Step 5: Write the rules into the format notes**

Append to `docs/formats/combat.md`:
```markdown

## 11. Rules added while implementing (milestone 4)

The combat world (`src/OniNextgen.Simulation/CombatWorld.cs`, `Fighter.cs`, `HitTest.cs`, `Reactions.cs`) follows §3–§7.
Running the rules against the data made these choices necessary; they are our rules, tagged **[R]** like the others.

- **R-HitTest (made concrete).** The geometry is the animation frame shown after the tick, without the transition
  blend; one sphere per bone, the victim's arms included. Measured: Konoko's jab reaches a striker in his plain idle up
  to 15 units (frame 8), her forward kick up to 20.
- **R-Team.** Attacks hit only fighters of other teams; a thrown body (§8) hits anyone but the thrower, who is invulnerable.
- **Order of a tick.** Brains think on the previous tick's world; every fighter's new animation starts before any
  controller moves; characters are pushed apart; then hits land, all of them (R-Trade), a second hit on the same tick
  finding a dead victim being dropped.
- **R-VarientSwitch.** Entering or leaving combat mode replaces an idle at once with the other varient's idle (the
  combat idles carry BlockHigh), instead of waiting for the old idle to end.
- **Combat mode** also holds while a fighter has a target (the player's soft lock, a partner's opponent).
- **Block exit.** The block is held for the stun length, then its exit animation interrupts the loop at once.
- **Death** holds the fallen idle for good; the dead have no character collision and ignore hits.
- **Classes without attacks.** `SH_dream_lab`, `SH_generic`, `Shinzom_generic`, `bdfem_1`–`4` (AE = vanilla) have no
  standing punch or kick; as sparring partners they move and block only. Every placed class has every reaction, get-up
  and death lookup of §4.
- **AI guard.** A sparring partner raises the block animation while it guards (`CombatIntent.Guard`), deciding once per
  opponent attack; the player blocks passively only.
```

Append to `docs/formats/throws-and-inputs.md`:
```markdown

## 10. Rules added while implementing (milestone 4)

- **R-LockMove.** With a soft-lock target the move direction relative to the facing picks Oni's families: forward runs,
  back runs, sidesteps, their first steps and stops, `run_ss`, `run_bk_ss` and `ss_lt/rt_run` transitions, the back jump
  and the crouch escapes. The walk modifier walks forward only. Without a target she finishes a back run or sidestep
  with its stop, then moves as in milestone 3.
- **R-LockTurn.** With a target she turns toward it at 15° per tick (900°/s) in idles, locomotion, blocks and taunts,
  standing still too; attacks, throws and NoTurn animations keep their facing.
- **R-LockSnap.** An attack starts facing the soft-lock target, except the NoTurn side attacks and the throws.
- **Lock target.** The nearest living opponent within 40 units and ±60° of her facing; kept out of the cone, and for
  30 ticks out of range (up to 1.25 × range); dropped at once when it dies or leaves the world.
- **Getting up by input.** Lying down, a direction relative to the facing gets up that way (§2.5's types); with crouch
  held, forward and back get up crouched; punch, kick and back + kick are the attack get-ups.
- **Final rotation.** An animation that runs to its end turns the facing by its final rotation (`getup_kick_bk`,
  `jump_bk_punch/kick`); the pose captured for the next blend is turned back so the body does not spin.
- **Throws.** A victim in a block animation cannot be thrown (no target lists the Blocking states); the thrower's
  candidate must be able to interrupt its current animation; the victim slides to its spot over the target's blend.
- **R-FlipPhysics (made concrete).** In the air the capsule's bottom is max(4, toe offset): the flip lifts it to 8.7. A
  capsule that comes to rest on something lands when a floor lies within its bottom. Measured with a running tap jump: a
  plain jump clears a 14-unit ledge, a flip 19. `FlipLift` (off; `--flip-lift`) restarts the jump-hold lift once per jump.
```

- [ ] **Step 6: Update the README**

In `README.md`, replace:
```markdown
- `src/OniNextgen.Simulation`: movement rules: the animation lookup, the 60 Hz character controller, pose blending (no Godot dependency)
```
with:
```markdown
- `src/OniNextgen.Simulation`: movement and combat rules: the animation lookup, the 60 Hz character controller, the
  combat world (attacks, combos, hits, blocks, throws, reactions, health), the player and sparring brains (no Godot dependency)
```

In `README.md`, replace:
```markdown
- `tests/OniNextgen.Formats.Tests`: unit tests (formats and movement), plus real-data tests that run when the env vars below are set
```
with:
```markdown
- `tests/OniNextgen.Formats.Tests`: unit tests (formats, movement, combat), plus real-data tests that run when the env vars below are set
```

In `README.md`, replace:
```markdown
  - Esc: level list (Play pauses and the mouse is released; Esc again resumes). A click takes the mouse back.
```
with:
```markdown
  - Esc: level list (Play pauses and the mouse is released; Esc again resumes). A click takes the mouse back.
  - Left click: punch. Right click: kick. With a direction: forward, back and side attacks; crouched: low attacks;
    running: running attacks; in the air: jump attacks, and crouch is the jump flip. Press again during an attack for
    the combos (punch, punch, punch; punch, punch, kick; kick, kick, kick; kick, kick, forward + kick). Crouch, release,
    punch (or kick) is Rising Fury (Devil Spin). Forward + punch or kick next to an opponent throws him.
  - Soft lock: an opponent within about 4 m in front of her becomes her target. She keeps facing him; W goes toward him,
    S backs away (Oni's back run), A and D circle him (sidesteps). Standing in her combat stance she blocks attacks from
    the front.
  - Lying down: a direction gets up that way; punch or kick gets up attacking. R: respawn at the player start.
  - Sparring partners: G spawns one in front of her (the class shown on the overlay's sparring line), [ and ] change the
    class, P makes them passive (they block and never attack), − and = change their aggression, X clears them, F10
    opens the settings panel (the fight goes on; the mouse is free while it is open).
```

In `README.md`, replace:
```markdown
Konoko's facing, `--look=dx,dy` (turns the play camera by that much mouse motion, in pixels, every frame). Unattended runs give up after 180 s.
```
with:
```markdown
Konoko's facing, `--look=dx,dy` (turns the play camera by that much mouse motion, in pixels, every frame),
`--flip-lift` (the jump flip's optional extra lift). Duels: `--duel=CLASS` spawns a sparring partner of a class the level
places in front of her; with `--input` (which also knows `punch` and `kick`) the run prints a duel-check line and exits
0 or 6; `--aggression=0..1` and `--passive` set the partners. Unattended runs give up after 180 s.
```

In `README.md`, replace:
```markdown
  `WALK_HEADLESS=1 bash scripts/walk-check.sh` runs headless at a fixed 60 ticks per frame in about 30 s without the
  FPS check.
```
with:
```markdown
  `WALK_HEADLESS=1 bash scripts/walk-check.sh` runs headless at a fixed 60 ticks per frame in about 30 s without the
  FPS check.
- `scripts/duel-check.sh`: in levels 1, 3, 8, 11, 13 and 19 of both data sets, Konoko duels a sparring partner of a class
  the level places (striker, comguy, tanker, ninja, red, elite) with a fixed 21-second script and checks that nobody
  enters level geometry or another fighter, both lose health, no error is printed, at 60+ FPS. One line per duel (12).
  Windowed by default (about 5 min); `DUEL_HEADLESS=1 bash scripts/duel-check.sh` runs headless in about 25 s.
```

- [ ] **Step 7: Final checks**

```bash
dotnet test
bash scripts/walk-check.sh
bash scripts/duel-check.sh
```
Expected: 449 tests pass with none skipped; 30 walk lines and 12 duel lines, both exit 0, every FPS reading 60 or more.

- [ ] **Step 8: Commit**

```bash
git add docs/viewer-checklist.md docs/formats/combat.md docs/formats/throws-and-inputs.md README.md
git commit -m "Record milestone 4's visual checks and rules; document the combat controls" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```
If Step 3 changed code, commit that change first, on its own, with its test and the explicit paths of the files it touched.
