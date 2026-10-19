# Final whole-branch review: milestone 4b firearms (`m4b-firearms`, 4f0f18f..423384e)

Reviewer: final whole-branch reviewer (read-only). Scope: 29 commits, 125 files, +14,045/−235.

Method: I reviewed in passes. I did not read the full 1 MB package top to bottom. Instead I read the plan header,
Global Constraints and Rulings, and spec §7, then the integration surfaces in full:

- `CombatWorld.cs`, `Fighter.cs`, `Weapon.cs`, `ParticleWorld.cs`, `ParticleCollision.cs` and `Items.cs`;
- `Inventory.cs`, `PlayerBrain.cs`, `Brains.cs` and `Armory.cs`;
- the diffs of `SparringBrain.cs`, `Throws.cs`, `CharacterPoser.cs`, `HitShapes.cs`, `PlayerLoader.cs` and `SparringRoster.cs`;
- `PlayMode.cs`, `ParticleView.cs`, `WeaponView.cs`, `ItemView.cs`, `FighterView.cs` and `RangeCheck.cs`;
- the diffs of `GodotCollisionWorld.cs`, `LevelBuilder.cs`, `PlayCamera.cs`, `PlayInput.cs`, `Main.cs`, `SparringPanel.cs` and `DebugOverlay.cs`.

For the rest (the decoders, the ParticleActions and ParticleEmitters internals, and the tests) I spot-checked only. The
per-task reviews covered those, and I did not re-review them. I did not re-run the suite; the latest evidence is 692
tests passing with data, plus walk 30/30, duel 12/12 and range 22/22, headless and windowed.

## Strengths

- **Tick order matches R-WorldOrder exactly** (`CombatWorld.cs:169-195`):
  1. think;
  2. prepare;
  3. move;
  4. separate;
  5. `Moved()` invalidates the sphere cache;
  6. shoot;
  7. `_shots.Clear()`;
  8. particles step;
  9. melee hits;
  10. throw self-damage;
  11. items step and removal.

  The shooting phase runs after separation, so the muzzle uses this tick's hand. Clearing `Shots` just before the
  particle step is correct, because only `TakeShot` (inside the step) records shots.
- **Removal during iteration is safe everywhere I checked.**
  - A shot that kills or knocks down mid-step (`Die`/`React` → `DropOnStart`/`DropOnDeath` → `Drop` → `Weapon.Detach` →
    `ParticleWorld.Kill`) only marks the slot particles dead while `_stepping` (`ParticleWorld.cs:145`). They are
    compacted after the step.
  - `AddItem` during the particle step is not concurrent with an `_items` enumeration.
  - `RemoveItem` happens in the shoot phase, not inside the items loop.
- **Ownership on removal is complete.**
  - `CombatWorld.Remove` releases the weapon (slots chopped) and then `ForgetOwner` clears `Owner`, `Shooter`,
    `Attractor` and `EmittedTowards` (`ParticleWorld.cs:162-171`).
  - Attractor homing also re-checks `Alive`.
  - `Steal` checks `World.Fighters.Contains(victim)`.
  - F5 gives exactly one set of slot particles: the old fighter's slots are killed, and `Equip` attaches a new set.
- **Weapon state across hands is coherent.** Every path that arms a fighter that already holds a weapon goes through
  `ReleaseWeapon`/`Drop` first (`Arm`, `Take`, `Steal`), which cancels the reload, clears `_holsterAnimation` and
  `Aim`, and detaches. `Detach` stops firing (Stop sent) and ends the reload pause before chopping. The magazine is kept.
  The two-pickups-one-tick case is resolved by `item.Gone` and id-ordered serving.
- **Determinism (R-Draw) holds inside the simulation.**
  - There is one `Random` per `ParticleWorld`. The brain and controller have their own seeded generators.
  - Render-side reads use `Peek` and never draw from it (`ParticleWorld.Look`).
  - No unordered collection decides simulation order. The one `Dictionary` keyed by `Fighter` is `HitTest._done`,
    which predates this branch and is lookup-only.
- **The Godot side is cleanly split.**
  - Fighter, item and particle views interpolate on `PreviousPosition`/`Position`.
  - Items get a view on first sight and are freed when `Gone`.
  - The weapon mesh is parented to the fist part, so it is freed with the character.
  - `ParticleView.Free` queues its root, and `Stop()` frees everything.
  - Particle drawing is one `MultiMesh` per texture, with a growable float buffer and a single
    `MultimeshSetBuffer`; this is a sound design for 60 FPS. `Prewarm` sensibly removes first-shot hitches.
- Error policy, the particle cap, R-MuzzleSweep and the rulings on the shooter versus the damage owner are implemented
  as written. The tests target the plan's five Review Focus inputs by name.

## Issues

### Critical

None found.

### Important

1. **A stunned, staggered or mid-punch fighter can still fire.** The location is `src/OniNextgen.Simulation/Fighter.cs:329-330`.
   - `able` excludes only Thrown and Fallen stances, pickups and holster animations. A MinorStun or MajorStun victim
     keeps firing through the stun, and so does a MinorKnockdown stagger. The sparring brain keeps pulling the trigger
     while stunned, because `Decide` only diverts on `Fallen`.
   - So the stun weapons' purpose is defeated: w4 and w6 are StunSwitcher weapons, whose shooter walks in to melee a
     victim that should be helpless. A reasonable player expects a stunned enemy not to shoot back.
   - A player can also fire during her own melee animations (F punch with the left button held).
   - Fix: also require "no reaction or stun hold". For example, add `Controller.HoldTicks == 0 ||
     Reactions.IsBlock(...)`, or exclude animation types Stun/Stagger*/Hit* and attacks. Then pin it with a test: a
     w6-stunned armed partner fires nothing until the stun ends.

2. **The Heavy flag (w11_ba1: "no run or jump", spec §7.1) is not implemented.**
   - No code reads `WeaponFlags.Heavy`; the only flags read are AutoRelease, Automatic, BarabbasWeapon, DrainAmmo,
     HasLaserSight, HasReleaseDelay, KnockdownSwitcher, NoFade, NoHolster, ScaleCrosshair, SecondaryFire and
     StunSwitcher.
   - The spec coverage table claims §7.1 "(no reload, Heavy, two modes, 75-tick warm-up)" for Tasks 1, 16, 17 and 23.
     The plan's Not-done list does not mention it. Konoko can sprint and jump with the Wave Motion Cannon.
   - Fix: in `Fighter.Prepare` (`Fighter.cs:225`), when `Armed && Weapon.Class.Data.Flags has Heavy`, clear Sprint and
     Jump in `_move` (and creep if modelled). Add one test, or record it as a ruling in the plan's Not-done list.

3. **`--flip-lift` silently drops the player's armed data.** The location is `game/src/PlayMode.cs:347-352`.
   - The `FighterSetup` copy names only Name, Moves, Stats, Shape and Settings. `Shooter` therefore falls back to
     `ShooterStats.Default` (weapon hand, damage factors, body materials, AI skills), and `Screens` falls back to
     `AimingScreens.None`, so the aiming screens never bend the pose.
   - These properties were added by Tasks 4 and 7; Task 23 did not update the copy.
   - Fix: copy `Shooter` and `Screens` too, or give `FighterSetup` a copy helper.

4. **Being shot never flashes the victim.** The location is `game/src/FighterView.cs:52-59`.
   - The plan's ruling ("Being shot is not a melee hit event … The hit flash and the overlay read both") wants the
     flash on `LastShot` too. `AfterTick` reads only `LastHit`, and `LastShot` is read only by the overlay text
     (`PlayMode.cs:554`).
   - Shot feedback is then the health bar and, for Normal shots, the hit overlay. A w4 stream or a Blownup shows no
     flash, which matters for the pending feel sign-off.
   - Fix: also track `Fighter.LastShot` with `Victim == Fighter`, using `HitFlash`.

### Minor (new in this review; none blocks merge)

1. **Shot death of a thrown victim skips `Die`.** The location is `Fighter.cs:667-672`.
   - With `stance == Thrown`, a lethal shot sets neither `Controller.Hold(int.MaxValue)` nor `LandAs`. The drop is
     deferred to the next `Shoot`.
   - `ApplySelfDamage` does call Hold for throw damage. Melee `TakeHit` has the same pre-existing gap, but shots during
     throws are now much likelier.
   - Add the deferred Task 14 test (a "Thrown-victim lethal shot") and call the Hold path.
2. **The sphere cache can hold a pre-reaction pose.**
   - `HitSpheres()` is posed lazily after `Moved()`. If a particle sweeps before a reaction starts (in the hit phase or
     in `TakeShot`), the spheres keep the pre-reaction pose until the next tick's `Moved()`. The next tick's
     `Think`/`Aim` uses them.
   - This is deterministic and harmless, but it is undocumented. A one-line note on `HitSpheres` would do.
3. **The shot ray allocates per particle per tick.** The location is `game/src/GodotCollisionWorld.cs:114`.
   - `Cast` allocates a `PhysicsRayQueryParameters3D` (a RefCounted) and a result Dictionary for every wall-colliding
     particle every tick.
   - It is fine at the measured 290 particles, but it is the hottest Godot-side allocation. Reuse one query object
     (set `From`/`To`).
   - The floor rays (`:89`) have the same pre-existing pattern.
4. **Sub-tick taps of Q, E and R can be lost.** The location is `game/src/PlayInput.cs` `Read` and `PlayMode.cs:449-465`.
   - Swap, Drop and Reload are polled with `IsActionPressed`, but not latched like Fire, Punch and Kick.
   - A tap shorter than a physics tick (possible at 120 FPS) is lost.
5. **Weapon cooldown survives `Detach`.** The location is `Weapon.cs:118-130`.
   - `_cooldown` and `_delay` survive `Detach`. A gun dropped mid-cooldown resumes it on pickup and sends `DelayStop`
     to fresh slots that never got `DelayStart`.
   - It is harmless with the current data. Reset both in `Detach`.
6. **A failed swap leaves her unarmed.** The location is `Fighter.cs:466-468`.
   - A swap drops the held weapon before `TryStart`. Candidates were checked with the armed varient, but `TryStart`
     runs with the unarmed one.
   - If it fails, she has dropped her gun and picked nothing up. Check candidates with `AnimationVarient.None`, or
     drop after a successful start.
7. **Scripted aim depends on the frame rate.**
   - The aim ray (`PlayMode.cs:414`) comes from a camera whose `Follow` is delta-smoothed per render frame
     (`PlayCamera.cs:96`). Headless and windowed runs of one script are therefore not bit-identical in where shots go.
   - The simulation itself is deterministic given its inputs. Note this in the range-check docs, or snap the camera in
     scripted runs.
8. **Per-tick posing is heavy for an armed fighter.**
   - It poses 2–4 full frames per tick, each with allocations: `Grip()` and `AnglesTo()`, and for AI also `Predicted`
     and `AimPoint`, each of which calls `Grip()` again. On top of that, `CharacterPoser.Frame` allocates a slot array
     and cloned rotation arrays.
   - It is fine for a handful of fighters, which matches the deferred Task 6 item. Cache `Grip()` per tick when
     scaling to many armed AI.

## Triage of the deferred minors (progress.md)

**Fix before merge (documentation that contradicts the code or itself; cheap, and the docs are the reference for later
milestones):**

- **Task 3:** `docs/formats/particles.md:441` and `:536` say R-Impact walks the "material chain first, then the
  impact chain". The code (`ImpactData.Particles`, `ImpactData.cs:54-56`) and the plan both walk the impact chain
  outside and the material chain inside.
- **Task 7:** `docs/formats/weapons.md:207` ("The screen is chosen by the TRAM's from state") contradicts `:215` and
  the code, which key the screens by aiming type.
- **Task 16:** `docs/formats/weapons.md:399` ("the warm-up runs to its shot once pulled") is true only for AutoRelease
  weapons. Today that is only w11, so the behaviour is fine, but state the condition.

**Leave deferred:** everything else. In particular:

- Weapon per-tick LINQ (Task 16), and the HashSet/LINQ/Cast in RangeCheck (Task 24): the FPS gates pass.
- The EmitParticles bound (Task 11): the cap already bounds live particles, and the loop count comes from trusted data.
- ItemView, RenderItems and HUD per-frame allocations (Tasks 21 and 23).
- `DecodeParticleArt`'s narrow catch (Task 22): known-good data.
- Feel items (Tasks 19 and 20).
- Test-coverage gaps (Tasks 9–15, 17 and 19).

The Task 14 "no Thrown-victim / lethal Blownup shot test" gap overlaps new Minor 1 above. It is worth doing alongside
Important 1. Neither ruling (cherry-picking, Task 14's fallen and airborne Normal shots, Task 24's sustained-FPS gate
and prewarm) needs reversing; both are reasoned and documented.

## Declined to judge

- **`HitTest._done` keeps removed fighters as keys** (a slow leak across G/X/F5). It predates this branch (M4), and
  this branch does not touch `HitTest`.
- **Sounds, decals, lens flares, contrails' final look, damage to level objects, hypos/shields/cloaks/LSI, auto-aim
  and AI gun-seeking:** these are explicitly Not-done in the plan.
- **Visual fidelity of placeholder particles and the R-OverlayPose layering:** judged by eye in Task 25 and pending the
  user's feel sign-off.
- **Decoder byte offsets and particle action semantics against the data:** covered by the per-task reviews and the
  OniSplit real-data oracles. I did not re-derive them.
- **A weapon is discarded, not dropped, when a living fighter is removed (X, F5).** The plan's Ownership ruling says
  "detaches" and does not ask for a drop. This is reasonable for a debugging action.

## Assessment

**Ready to merge: With fixes.**

**Reasoning:** The cross-task integration is solid: tick order, removal during iteration, ownership, weapon hand-offs,
determinism and the view lifecycle all hold up. There are four Important gaps; each is a small, local fix:

- stunned or staggered fighters can still fire;
- w11's Heavy restriction is missing;
- `--flip-lift` loses Shooter and Screens;
- shots never flash the victim.

Fix them, with tests where they apply, plus the three doc contradictions, before merging into main.
