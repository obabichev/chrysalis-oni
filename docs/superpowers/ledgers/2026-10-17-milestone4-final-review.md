# Final review: milestone 4 (hand-to-hand combat), m4-melee 62e6c73..bf266f3

Reviewer: Claude Opus 5.5 (final whole-branch review), 2026-10-18. Read-only on the checkout; I did the whole review myself, in passes:
the simulation core (CombatWorld, Fighter, AttackInput, HitTest, Reactions, Throws, PlayerBrain, SparringBrain,
SparringRoster, DuelCheck, the CharacterController diff), then the Godot side (PlayMode, PlayInput, SparringPanel,
FighterView, Main, GodotCollisionWorld, PlayCamera, DebugOverlay), then the docs (README, viewer checklist) against the
plan's Global Constraints, Review Focus and Rulings and the ledger's deferred minors.

Verification I ran (on a `git archive bf266f3` copy in the session scratchpad, not the checkout):
- `dotnet test` with ONI_DATA_AE / ONI_DATA_VANILLA / ONI_REFERENCE set: **450 passed, 0 skipped, 0 failed** (27 s).
- `dotnet build game/OniNextgen.Game.csproj`: 0 warnings, 0 errors.
- Scratch probe tests (deleted afterwards): (a) a thrown victim killed by a third fighter's punch after the throw's
  invulnerable frames finishes the throw and stays down (`FallenFront`, not colliding), even though `TakeHit` returns
  before `Die` for `Stance.Thrown`; (b) a thrower can't be hit mid-throw: in the synthetic set and in **every**
  ThrowSource TRAM of the AE and vanilla reference dumps the throw animation is flagged `Invulnerable`, so the "thrower
  killed mid-throw" path (which would leave a dead thrower standing) can't happen with Oni's data.
- Reference dumps: all 23 `RunBackwardsStart` TRAMs (AE level0) have `RunningLeftDown`/`RunningRightDown` shortcuts, so
  the controller's Running + Back request always has a match for these classes.
- I did no Godot runs (I was told not to do long ones). Duel/walk numbers come from the ledger and the checklist.

## Strengths

- **The ordered, deterministic step** (`CombatWorld.Step`, CombatWorld.cs:72-92): intents are gathered first, then
  Prepare, Move, Separate and the hit test, so brains really do see the previous tick. Per-fighter seeds
  (`Seed + id*7919`) keep the world deterministic, and the identical AE/vanilla duel results back this up.
- **Lethal hits on the same tick** are handled at the right place (`Apply` re-checks `victim.Alive`, CombatWorld.cs:97),
  and trading blows (R-Trade) still works because the attacker isn't re-checked. Health is clamped with `Math.Min`
  everywhere, so it never goes negative.
- **Soft lock lifetime**: `PlayerBrain.Lockable` checks `world.Fighters.Contains`, so clearing (X) and respawning drop
  the lock at once (Review Focus 1). `SparringBrain.Nearest` re-reads the world every tick, so after a respawn partners
  take on the new Konoko and ignore the removed one (Review Focus 5).
- **Data, not invention**: block stances come from BlockHigh/BlockLow flags, throws from the TRAM throw info and target
  lookups, throw damage from the victim's self-damage entries, invulnerability per frame, and final rotation from the
  data. The rules sit in small pure functions (`AttackInput.Basic/ComboStep`, `Reactions.*`, `Throws.Kind/Spot`) that
  are easy to check against throws-and-inputs.md and combat.md.
- **Controller changes are additive**: the lock is a separate `LockedType` path with an explicit `null` fallback to the
  milestone 3 rules. The walk check is unchanged (30 ok, same numbers).
- **The exit-time leak fix** (one reused query, shapes disposed in `Free`/`_ExitTree`, Play stopped on tree exit) and the
  `MouseFree` gate on punch/kick polling (PlayMode.cs:274) are careful fixes for real automation and UX failures.
- **Tests**: 14 new synthetic suites pin every Review Focus case by name, and the real-data coverage tests show they
  actually exercise data (non-vacuity was shown in Task 13).

## Issues

### Critical (Must Fix)

None.

### Important (Should Fix)

1. **The F10 panel keeps keyboard focus, so Play keys also drive the panel** (game/src/SparringPanel.cs:12-14, 39-40;
   ledger Task 15 minor).
   - What happens: Godot controls default to `FocusMode.All`, and a mouse click on the OptionButton, CheckBox, HSlider,
     Spawn or Clear button gives that control focus. From then on, while the panel is open:
     - Space (jump) fires `ui_accept` on the focused control. Spawn spawns a partner on every jump, Clear removes them
       all, the checkbox toggles passive, and the OptionButton opens its popup, which then takes the arrow keys.
     - The arrow keys, which are bound to movement (PlayInput.cs:22-25), are `ui_left/right/up/down`. They change the
       aggression slider or move focus while she runs.
   - Why this happens: the GUI consumes these events, but `PlayInput.Read` polls `Input.IsActionPressed`, so she still
     jumps and moves while the panel acts too.
   - Why it matters: the panel is documented as "the fight goes on" while it is open, so a person fighting with it open
     will hit this on the first jump after clicking Spawn.
   - Fix: set `FocusMode = Control.FocusModeEnum.None` on the five interactive controls (the mouse keeps working).
     Alternatively, `ReleaseFocus()` after each change.

2. **A partner can spawn through a wall or on a floor up to 5 m below** (src/OniNextgen.Simulation/SparringRoster.cs:60-75;
   ledger Task 15 minor "FindFloor accepts 50-unit drop without reachability").
   - What happens: `SpawnPoint` puts the spot 25 units (2.5 m) along her facing and accepts it if it has any floor within
     50 units below, room for a standing capsule and nobody within 8 units.
     - Nothing checks that the spot can be reached from Konoko. Facing a thin wall, the partner appears in the next room.
     - Standing at a railing or ledge, the partner appears on the floor below.
     - The partner then can't reach her, and she sees "1 up" with nobody there.
   - Why it matters: Oni's interiors are thin-walled corridors and balconies, so this is a likely first experience of
     G for the person signing off the feel.
   - Fix: before accepting a spot, sweep from her position with `world.Level.Move(player.Position, toward the spot,
     shape)` and reject spots it doesn't reach (within about 0.5 units). Limit the floor search to the controller's step
     down (or a small drop) rather than 50.

### Minor (Nice to Have)

1. game/src/PlayMode.cs:303 with PlayInput.cs:52: the click that takes back a mouse released by focus loss also punches
   or kicks. `_UnhandledInput` handles the event, but the brain polls `IsActionPressed(Punch)` while the button is held.
   Fix: latch a "recapture click" and suppress attacks until the button is released.
2. src/OniNextgen.Simulation/HitTest.cs:19: `_done` is keyed by `Fighter` and never pruned, so every cleared partner and
   every respawned Konoko stays reachable (with its controller and history) for the rest of the Play session. Fix:
   prune entries whose fighter left the world, or clear them in `CombatWorld.Remove`.
3. src/OniNextgen.Simulation/SparringBrain.cs:59, 72-76: queued combo presses survive a knockdown (`GetUp` returns before
   the queue is touched). After the get-up, the stale presses fire on consecutive ticks, so the partner gets up into an
   instant flurry. Fix: clear `_presses` when it finds itself fallen (or when hit).
4. src/OniNextgen.Simulation/Fighter.cs:220: a lethal hit on a thrown victim returns before `Die`. I verified this is
   harmless today (she lies still because the dead get `CombatIntent.None`), and the thrower path can't happen because
   every ThrowSource animation is invulnerable. A comment, or calling `Die`'s Hold, would make it robust against data
   that differs.
5. game/src/PlayMode.cs:340: while Konoko is dead, `PlayerBrain.Think` isn't called, so the overlay keeps showing the
   last lock target.
6. Ledger Task 17 note "windowed 1389 vs headless 1539 duel ticks": this is explained by the settle period, not by
   nondeterminism. `--settle=300` frames is about 150 ticks at 120 FPS windowed and 300 ticks headless at 60, a
   difference of 150. Worth one sentence in the checklist instead of "cause not investigated".

## Deferred minors from the ledger: triage

Must fix before merge into main:
- **Task 15: SparringPanel focus / Space** → Important 1 above. It is a one-line-per-control fix that a player hits at
  once.
- **Task 15: FindFloor 50-unit drop without reachability** → Important 2 above. It is small, and the user's feel sign-off
  will run straight into it.

Closed by evidence, no action:
- **Task 2: Running + Back with no matching animation**: every RunBackwardsStart (23 TRAMs, AE level0) has
  Running*Down shortcuts. Even without one, `ChooseAnimation` falls back at the end of the cycle to the settle idle and
  then the back start, so nothing gets stuck.
- **Task 7: lethal hit while Thrown**: probed, she stays down, and the thrower can't be hit (Minor 4).
- **Task 4: Step breaks if a brain spawns or removes**: not reachable. No brain mutates the world, and Play spawns and
  removes only from input handlers between physics steps (same thread).
- **Task 4: Remove doesn't clear targets**: handled by `Lockable` and `Nearest`, which re-read the world.
- **Task 14: respawn freezes the world up to 10 ticks**: at the player start the floor is found on the first tick, so
  it is 1 tick in practice; only a midair `--spawn` waits 10.
- **Task 14: PlayerBrain state kept across respawn**: harmless; the lock is re-validated every tick.

Fine to leave deferred: everything else in the ledger. This covers the Task 1 data-loading nits, Task 3 SetFacing
interpolation (a one-tick turn), the Task 5/6/8/9/10/11/12/13 test and comment nits, the Task 8 varient-swap window,
the Task 12 unused parameters and seed, the Task 14 FlipLift setup copy and bar materials, the Task 15 magic 17.5,
corpses in the clear radius and untested fallbacks, and the Task 16 DuelCheck counting and partner name.

## Recommendations

- Fix Important 1 and 2 in one small commit. Add a SparringRoster unit test with a `BoxCollisionWorld` wall 15 units in
  front: the partner must not spawn behind it. Then re-run `DUEL_HEADLESS=1 bash scripts/duel-check.sh`, since duel
  spawning uses `SpawnPoint`.
- Before the feel sign-off, mention in the checklist's "Pending the user" list that the panel can stay open while
  fighting. That is the configuration these issues affect.

## Declined to judge

- The combat feel constants (block angle 20°, knockback 0.4×damage over 8 ticks, lock 40 units, ±60°, 30 ticks, 15°/tick,
  AI guard chance and cooldowns): explicitly the user's feel sign-off (Done-when 7).
- Whether the lock should use the attack ring rather than a fixed 40 units: covered by a controller ruling (the ring is
  for milestone 5's AI).
- Hit-test fidelity versus the original (one sphere per bone, victim arms included): spec and plan ruling, combat.md §10
  open question.
- The get-up pose visually overlapping Konoko's shins (Task 17 note): an art/feel matter, and the cylinders don't
  overlap.
- The overlay lagging the picture by up to 15 ticks: a display refresh-rate choice of the milestone 3 overlay, not this
  branch's logic.
- Gamepad bindings, disarms, weapons, super moves and hit-stop: out of scope per the plan's "Not done".
- Interactive Godot behaviour beyond reading code (I did no Godot runs). The focus finding rests on Godot's documented
  default `FocusMode.All` and `ui_accept`/`ui_*` handling, not on an observed run.

## Assessment

**Ready to merge?** With fixes.

**Reasoning:** The simulation is solid, deterministic and well tested: 450 tests pass with real data, every Review
Focus case is pinned, and the cross-task paths I probed (respawn vs. lock vs. partner targets, death during throws,
spawning and removing between steps) behave. Two small Godot/roster issues would be the first things a person playing
with partners hits: the F10 panel taking Space and the arrow keys, and partners spawning behind walls or on the floor
below. Both are cheap to fix and should land before the merge into main.
