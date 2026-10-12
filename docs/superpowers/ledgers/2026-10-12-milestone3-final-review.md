# Milestone 3 (movement): final whole-branch review

Range: `6f7ad30..c8a1360` (15 commits, branch `m3-movement`). Reviewer: Claude Opus 5.5, 2026-10-12. Read-only; no files
changed except this review. I reviewed the whole range myself in several passes (Simulation, Godot side, Formats and
start script, scripts and docs, ledger triage). I did not dispatch any subagents.

Verification run at head: `dotnet build game/OniNextgen.Game.csproj` gave 0 errors. `dotnet test` with real data
passed 336 of 336 with none skipped. I also ran a throwaway analysis program in the session scratchpad, outside the
repository, against AE data with `LevelLoader.ReadEnvironment` and `LevelStartScript.Find`. It measures the colliding
quads that the start script hides: whether they are drawn, whether they are floors and how far they are from the player
start. I read the BSL sources that matter (`tctf_main.bsl`, `tctf_cutscene.bsl`, `power_main.bsl`,
`power_cutscene.bsl`, `tctf_ii_*.bsl`, `compound_main.bsl`). I did not re-run the walk checks; the Task 11 and 12
reports and the screenshots cover them.

## Strengths

- **Clean Simulation/Godot split.** `OniNextgen.Simulation` has no Godot dependency. The controller works in Oni units
  and 60 Hz ticks, and `ICollisionWorld` is small (Move / FindFloor / Fits). `BoxCollisionWorld` and
  `GodotCollisionWorld` agree on the parts the controller relies on: a floating capsule bottom, the highest walkable
  floor in a window, and a 3×3 foot square.
- **Deterministic step.** It uses a seeded `Random` and no wall clock, and `The_same_inputs_give_the_same_result`
  pins it. Rendering only reads `Previous*` and `Current` state (`InterpolatedPosition/Facing`,
  `CharacterPoser.Interpolated`), so render rate never feeds back into the simulation.
- **Landing cannot tunnel.** Landing uses a segment probe from `startY` to `Y`
  (`CharacterController.cs:370`), and the capsule bottom floats at step-up height. A fall can therefore never pass
  through a floor, whatever the terminal speed of the class.
- **Resource lifetimes are handled carefully.** `StopPlay` runs before every level load and before entering Characters
  mode. Character textures are disposed only after the old player was queue-freed and frames have passed. The level's
  static body lives under the level root and goes with it. `LevelCharacterLayer.Build` now frees a half-built layer.
- **Threading is safe.** Decoding, the start-script scan and `PlayerLoader` run on the worker thread. All Godot objects,
  including the `ConcavePolygonShape3D` and the `StaticBody3D`, are created on the main thread in `ShowLevel`, so the
  physics server is never touched from the loader thread.
- **Batch hygiene.** `Batch` includes `ScriptedPlay`, so scripted runs never capture the mouse. The batch watchdog runs
  in real time. `walk-check.sh` fails on ERROR or Exception lines, retries a run once when Godot aborts with exit 134,
  and logs the retry. Walk checks have "ran" and "jumped" thresholds, so a run that ignored input cannot pass.
- **Thorough evidence for Done-when 1, 5 and 6.** There are 28 spawn screenshots with an overlay line for each, and
  336 tests. The walk checks give 30 lines at 119–120 FPS windowed. The level 11 fall was investigated down to a
  ledge drop.

## Issues

### Critical (must fix)

**C1. The level-start `env_show` rule takes collision away from visible geometry that the original shows during
gameplay. In six levels the player can walk through visible walls and doors, and stand over visible floors that have
no collision. This breaks Done-when 3.**

- **Files:**
  - `src/OniNextgen.Formats/Domain/LevelLoader.cs:63-65`: every quad of a hidden group leaves the collision mesh.
  - `src/OniNextgen.Formats/Domain/LevelStartScript.cs:9-14`: the rule reads `main()` up to the first `sleep`.
  - `game/src/LevelBuilder.cs`: the renderer still draws every quad.
- **What is wrong:** 3,036 colliding quads are hidden at start, AE = vanilla. 3,016 of them are *visible*, and 1,237
  of those are floor-like (|n.y| ≥ 0.5). They are drawn but have no collision. Per level: L2 12, L3 1, L8 64, L9 268,
  L10 3, L12 4, L18 614, L19 2,064.
- **Why "main() before the first sleep" is the wrong state.** In several levels, `main()` hides a group and the intro
  cutscene, started from `main()` and therefore not followed by the parser, shows it again before the player gets
  control:
  - **Level 8.** `tctf_main.bsl` runs `env_show 321..325 0` and then calls `Cut01`. The end of `Cut01` (in
    `tctf_cutscene.bsl`, ~l.140–157, comment `#show door gunk`) runs `env_show 321..325 1` and
    `env_shade 321 325 .3 .3 .3`. These are closed doors that are solid in gameplay. Groups 323–325 are a 237 × 50-unit
    visible wall at z 218, **16 m from the player start**, and she can now walk through it.
  - **Level 9.** `power_main.bsl` hides groups 100–104. The `intro` it forks shows them again
    (`power_cutscene.bsl:140-144`).
  - **Level 18.** Groups 171–174 are shown again in `tctf_ii_cutscene.bsl:183-186` and `tctf2.bsl:254-257`.
- **Why the checks missed it:** the walk checks never crossed these places. The docs (collision.md §4.1/§6,
  viewer-checklist "renderer still draws them") already admit the render/collision mismatch but call it harmless.
- **Fix (one condition, keeps the level 1 ruling):** apply the start-script hiding only to quads that are not drawn
  (`Invisible`). Visible quads keep the plain mask rule, so what you see is what you collide with.
  - Of today's hidden set this keeps only L1 quad 927 (group 2010) and L19 group 915 (5 invisible quads), i.e. exactly
    the case the ruling was evidenced on.
  - Implementation: `LevelLoader` builds `hidden` only from quads with `GunkFlags.Invisible`, or
    `LevelCollisionBuilder.Build` checks the flag.
  - Then update:
    - `LevelCollisionRealDataTests.Collision_quad_counts_match_the_survey`: 2,069 → 5 for L19.
    - collision.md §4.1 "Hidden at start per level" and §6 triangle counts, re-taken from `viewer-smoke.sh`.
    - The viewer-checklist "Open questions" entry about the L18/L19 vehicles.
  - Re-run `walk-check.sh` headless. The mask-only collision passed all 28 runs before Task 8's fix round, so it is
    expected to pass again.
- **Rejected alternative:** hiding the same quads in the renderer as well would be wrong. It would remove the L8 doors
  and the L9 props that the player does see in the original.

### Important (should fix)

**I1. The play camera's spring arm is resolved at 60 Hz, while its pivot and rotation change every rendered frame
(120 Hz on the reference Mac).**

- **Files:** `game/src/PlayCamera.cs:19-25, 69-94` and `game/src/PlayMode.cs:126, 133`.
- **What is wrong:** Godot's `SpringArm3D` runs its cast in `NOTIFICATION_INTERNAL_PHYSICS_PROCESS`. `Look()` comes
  from `_UnhandledInput` and `Follow()` runs in `_Process`. Both move or rotate the arm between physics ticks, and the
  camera child keeps the previous tick's hit length until the next tick. A fast mouse flick with a wall at the side
  can therefore put the camera into or behind the wall for a frame, and the arm length visibly steps. The same stale
  length drives the "hide Konoko under 0.6 m" decision.
- **Why it matters:** Done-when 4 ("the camera never shows the inside of a wall") is judged from still screenshots
  (ae1-wall.png). Those cannot show this flicker, but the user will feel it.
- **Fix:** do the cast yourself every frame, at the end of `Follow()` and after `Look()`. Use
  `PhysicsDirectSpaceState3D.CastMotion` with the 0.25 m sphere from the pivot along +Z of the rotated basis, excluding
  the player body. Place the camera at `distance × safe fraction − margin`, and drop `SpringArm3D`. Alternatively,
  keep `SpringArm3D` but update the pivot only in `_PhysicsProcess` and enable physics interpolation for the camera.
  The first option is simpler and has no lag.

**I2. Crouch-buffer behaviour is inconsistent with the jump buffer and with its own documentation (Task 5's deferred
minors).**

- **Files:**
  - `src/OniNextgen.Simulation/CharacterController.cs:155-156`: jump gets `InputBufferTicks + 1`, crouch gets
    `InputBufferTicks`.
  - `CharacterController.cs:284`: the crouch buffer is cleared only on `CrouchForward`.
  - `ControllerSettings.cs:28`: the comment says "press tick plus this many ticks" for both.
- **Effect for the user:**
  - Crouch presses are served one tick less than jump presses.
  - The bigger effect: a crouch tap from standing leaves the buffer live for up to 8 ticks. If a direction is pressed
    once she is back in Standing within that window, `WantedType` (`:196`) asks for `CrouchForward`, which gives an
    unintended roll.
- **Fix:** use `Settings.InputBufferTicks + 1` for crouch, and also clear `_crouchBuffer` when a `T.Crouch` start is
  chosen. Add one test that taps crouch and then moves, and assert that she does not roll.

### Minor

1. **Ceilings can be accepted as floors.** `GodotCollisionWorld.cs:79` accepts `|normal.y| ≥ 0.5`, so a downward ray
   that hits an underside counts as a floor. The capsule bottom floats at +4, so in practice this only affects
   surfaces less than 4 units above the feet. That is the step-up zone anyway (for example, a stair ramp approached
   from beneath gives the same result as stepping onto it), so it is benign today. When back-face winding is settled,
   prefer `normal.Y ≥ 0.5 || hit was a back face`.
2. **Step-up does not check headroom.** `CharacterController.cs:340-342` can snap the feet up 4 units into a low
   ceiling (Task 2 deferred). `MoveAndCollide` depenetrates on the next tick, so this is rarely visible.
3. **The camera pivot is fixed.** `PlayMode.CameraTargetHeight` is 1.45 m × body scale during crouch, roll and slide.
   Under a slab lower than about 1.5 m the pivot sits inside the slab, so the spring arm starts inside geometry and the
   view sees through it. It could follow `Shape.Top`.
4. **Spring-arm exclusions accumulate.** `PlayCamera.IgnoreBody` adds an excluded RID on every `Start` and never
   clears them. Call `ClearExcludedObjects()` in `Reset`.
5. **The overlay shows free-camera data during Play.** `DebugOverlay.cs:63-65` still prints the free camera's
   "speed 10.0 m/s" and "camera …" lines (visible in ae1-stairs.png). That reads as a second, wrong speed during the
   user's session. Show the play camera instead, or hide these lines while `PlayStatus` is not null (Task 10
   deferred).
6. **macOS system shortcuts on Ctrl.** Ctrl is crouch, but macOS binds Ctrl+Space to "previous input source" (the
   default when a second keyboard layout is installed) and Ctrl+←/→ to switching Spaces. Crouch plus jump, or crouch
   plus arrow keys, can trigger them. Recommend C in the README, or note it.
7. **Free camera uses logical keys.** `FreeCamera` reads `Input.IsKeyPressed(Key.W)`, which follows the keyboard
   layout. On a non-Latin layout, the F8 free camera will not move while Play itself (physical keys) works. This
   predates milestone 3, but F8 now exposes it.
8. **Short taps can be missed.** Input is polled once per physics tick (`PlayInput.Read`), so a Space tap shorter than
   one tick is lost. Using `Input.IsActionJustPressed` or an event latch would serve it. This is rare at human tap
   lengths.
9. **Misleading comment in `Main.LoadLevelAsync`.** The comment "while the files are open" is wrong: `PlayerLoader`
   opens the level again.

## Triage of the ledger's deferred minors

**Fix before merge:**
- **Task 8 "start-state doesn't follow calls from main".** This is the root of C1. Fix it with the Invisible-only
  restriction rather than by following calls.
- **Task 5, both items: crouch buffer lacks +1, and is not cleared on a plain Crouch.** This is I2: user-visible
  unintended rolls, and a one-line fix each.
- **Task 4 "InputBufferTicks doc comment off by one".** It becomes correct with the I2 fix; check the wording in the
  same commit.
- **Task 10 "overlay camera line stale in Play".** Minor 5: the user will read the overlay during sign-off and see two
  contradictory speeds.
- **Task 12 README items: the stray collision-view sentence in the roll/slide paragraph (README.md:66-68), and
  crouch "hold" vs "press" wording (README.md:60).** The user follows the README keys in the next session. Make roll
  and slide say "press crouch while running/sprinting", and move the collision note to the F9 bullet.
- **C-7/C-8 "dead code deferred to final review": the unused `InternalsVisibleTo` in `OniNextgen.Simulation.csproj`.**
  The project has no `internal` members. This is trivial and was explicitly parked for this review. (`_shape` was
  already removed in Task 10.)

**Can wait (not user-facing, or benign, or test-only):**
- **Task 1:** duplicate shortcut from-states double the weight (no effect seen in real data; add a guard with the M4
  lookup work); `Candidates` allocates on every call (FPS 120).
- **Task 2:**
  - step-up without a headroom Fits check (Minor 2);
  - the RNG is drawn on rejected interrupts (still deterministic);
  - no same-animation restart guard;
  - step-down is untested;
  - the idle-chaining test is loose;
  - `BoxCollisionWorld` lets an already-penetrating box pass through (test fake only).
- **Task 3:** missing tests for the walk modifier cancelling sprint, and for a double-tap outside the sprint states.
- **Task 4:** a stale walk-step jump press may fire late, within the 9-tick buffer window only; the FallGravity fields
  are unused (documented as read for completeness).
- **Task 6:** thin report, the poser capture-contract doc, a garbled test comment, a combined interpolation test.
- **Task 7:** the hardcoded 28 needs a comment; `RealDataFact` may run one data set only; `Settings` allocates per
  call (called once per Play); no RED.
- **Task 8:** `ReadQuadGroups` overwrites duplicate memberships. It becomes moot after C1 for visible quads; revisit
  with the M5 script runtime.
- **Task 9:**
  - `abs(normal.Y)` (Minor 1, benign today);
  - the overlay "58 shown" count and the dead `_shape` (both already fixed in Task 10);
  - the stale z −191 expectation in the brief (brief only).
- **Task 10:** the `built.Root` leak if something after `Instantiate` throws; the embedded-subwindow popup check is
  broad; `StopPlay` sets the mouse to Visible unconditionally; the picker is off-centre (all pre-existing or cosmetic).
- **Task 11:**
  - settle is counted in frames, not ticks (benign; explains the 779 vs 629 tick counts);
  - level 11's 28.6-unit fall (resolved in Task 12);
  - no `UnsupportedTicks > 0` unit test;
  - the watchdog cannot fire during the blocking main-thread build.
- **Task 12:** parsing of movement.md §10.

## Done-when evidence

| # | Criterion | Evidence | Status |
|---|---|---|---|
| 1 | Spawn at the player start, on the floor, facing the placement's direction | 28 spawn shots with overlay; real-data test `Every_player_start_stands_on_a_colliding_floor` | Met |
| 2 | Every move works and uses Oni's animation | Moves table in the checklist; real-data hole list in `MovementRealDataTests` | Met, pending the user's feel sign-off |
| 3 | No walking through walls or falling through floors; climbs stairs, falls off ledges | Walk checks, stairs climb of 25 units, level 11 ledge | **Not met until C1 is fixed** (L8 doors 16 m from spawn, L2/3/9/10/12/18/19 visible geometry without collision) |
| 4 | Camera never shows a wall's inside; W is into the screen | ae1-wall.png; `FromCamera` test | Met for still frames; I1 is a likely motion flicker |
| 5 | Walk checks in every level; 60+ FPS | 30 lines, 119–120 FPS | Met |
| 6 | Movement rules unit-tested without Godot | 336 tests including Simulation/* with `BoxCollisionWorld` | Met |

## Notes for the interactive session (expected, not bugs)

- **Level 1:** the forcefield quads 3511 and 241 are invisible walls in the start area until M5. The particles are
  not drawn either, so she bumps into nothing visible. This is documented in the checklist; tell the user.
- **No air control:** steering in the air does nothing (R-Momentum, faithful).
- **Slide vs roll:** the slide needs Shift held or a double tap before the crouch press. Running plus crouch rolls.

## Declined to judge

- **Whether Jolt `IntersectShape` reports touching contacts at the 0.001 m safe margin.** That would block the capsule
  from growing back next to walls. I could not verify this without running Godot. The walk checks show 0 "inside"
  ticks with a 0.1-unit tolerance, so no evidence of harm.
- **Whether `Fits` misses a capsule entirely inside a closed blocker volume.** The concave shape tests only triangles.
  Reaching that state requires crossing a face, which `MoveAndCollide` blocks, so it is out of scope for M3.
- **Whether the shown/hidden state of L19 group 915 and the L9 elevator gunk (802/822) matches the original at the
  moment the player gets control.** It needs the script runtime (M5), and under the C1 fix these quads behave as
  drawn.
- **Faithfulness of the turn rates and the feel.** These are spec §8.7 values, and the user signs off on them.
- **Performance of building the concave shape on the main thread** (up to 56k triangles). The measured load totals
  and FPS are fine. Moving it to a worker would need thread-safe physics server settings, which are not worth it now.

## Assessment

**Ready to merge: With fixes.** The architecture, determinism, lifetimes and tests are solid. Before the user plays
and before merge, C1 must be fixed (a one-condition change in the collision rule, plus updated counts, docs and a
walk-check re-run), together with the small must-fix items in the triage. I1 and I2 should be fixed in the same pass
because the user is about to judge camera and controls feel.
