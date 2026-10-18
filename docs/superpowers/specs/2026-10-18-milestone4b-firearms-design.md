# Milestone 4b: Firearms — Design

- **Date:** 2026-10-18
- **Status:** Draft for review
- **Project:** oni-nextgen (working name)
- **Builds on:** milestones [3](2026-10-12-milestone3-movement-design.md) and [4](2026-10-12-milestone4-melee-combat-design.md)
  (including its §8 combat stance). Their principles, layering and error policy apply unchanged unless stated here.

## 1. Goal and scope

**Goal:** Konoko picks up, aims, fires and reloads every Oni weapon, and sparring partners can carry and use guns.
Shots are Oni's own particle classes running in a new, data-driven particle engine, so each weapon's projectile
speed, damage, explosions and child effects come from the user's files.

**Controls (decided):**

| Input | Action |
|---|---|
| Left mouse | Fire while armed; punch while unarmed (as in Oni) |
| Right mouse | Kick (armed or not) |
| E | Pick up the weapon or power-up she stands near; with a gun in hand, swap it |
| R | Reload (respawn moves from R to **F5**) |
| Q | Holster / draw |
| G | Drop the weapon (spawning a sparring partner moves from G to **T**) |

**Aiming (decided): Oni + crosshair.** Holding a drawn weapon keeps her in the combat stance (milestone 4 §8): she faces
where the camera looks. A crosshair at the screen centre (Oni's own crosshair textures, and the laser sight for
weapons that have one) shows where shots go. No aim assist, no lock.

| In scope | Out of scope |
|---|---|
| All 12 weapon classes (`ONWC`), their models in the hand | Sounds (the data's sound names are kept, not played) |
| Firing from the data: magazine, shot delay, automatic fire, release delay, recoil, reload pauses | Full-quality effects, decals, lens flares, contrails' final look (milestone 7) |
| A particle engine running the particle classes the weapons reach (movement, collision, damage, child particles, explosions) with placeholder visuals | Particle classes only used by level decoration or scripts (milestone 7 / 5) |
| Weapons and power-ups placed in the levels; characters' starting weapons | Weapon damage to level objects (glass, consoles, doors: milestone 5) |
| Pickup, swap, drop, holster, reload; ammo and energy-cell power-ups | Inventory beyond Oni's (one weapon, ammo counts as in Oni) |
| Being shot: damage, knockback and hit reactions through the melee hit pipeline | Real enemy AI, alarms, cover (milestone 5) |
| Armed animations (stances, firing, reload, armed kicks) | Hypos, shields, invisibility, LSI (milestone 5/6 power-ups) |
| Disarm throws | Multiplayer |
| Armed sparring partners: keep distance, aim with Oni's inaccuracy data, fire in bursts, melee when close | |
| Crosshair, laser sight, ammo meter | |

### Done when

1. Konoko can pick up, draw, holster, drop, fire and reload every weapon class, each with its own firing behaviour
   from the data, with Oni's armed animations.
2. Shots are the weapons' particle classes: they move, collide with the level and with characters, damage, knock back
   and spawn their child particles (impacts, explosions) as the data says; nothing passes through walls.
3. Weapons and power-ups placed in a level appear there and can be picked up; characters with a starting weapon carry it.
4. Disarm throws take the victim's weapon.
5. A sparring partner of any placed class can carry a weapon, shoot at Konoko, reload, and switch to melee up close.
6. Automated range checks pass in several levels of both data sets at 60+ FPS during heavy fire, and the weapon,
   particle and pickup rules are unit-tested without Godot.
7. The user signs off the feel.

## 2. Key facts that shape the design

- Each `ONWC` holds the weapon's model, recoil, magazine size (MaxShots), reload animation and pauses, release delay,
  flags (automatic, laser sight…), crosshair and ammo-meter textures, AI firing modes (inaccuracy, ranges, prediction)
  and a list of particle emitters at transforms relative to the weapon (muzzle shot, muzzle flash, shells…), each with
  its particle class, ammo used and shot delay.
- Projectiles are **particle classes** (`BINA` `3RAP`, 921 classes in AE level 0): options (lifetime, collide with walls
  / characters), appearance (sprite, beam, contrail, geometry), variables, emitters, and events (Create, Update, HitWall,
  HitCharacter, Die, …) each with a list of actions (MoveLine, AnimateToValue, DamageChar with random damage and
  knockback, ImpactEffect, Chop, emitter control, …). Example: the autopistol's bolt `w1_tap_p01` is a beam that moves
  in a line, deals 8–10 damage with 0.6–1.7 knockback to a character and 13 to the environment, and dies on impact.
- Milestone 4 already has the hit pipeline (damage, reactions, knockback, death, hit events), bone spheres for
  character hits, the combat stance and a deterministic 60 Hz world.

## 3. Architecture

### 3.1 Formats (`OniNextgen.Formats`)

Decoders, after the survey (§6 step 1): `ONWC` weapon classes; `BINA 3RAP` particle classes; level placements of
weapons and power-ups; starting weapons in character placements; whatever impact-effect tables the particles reference.
Each decoder is tested against OniSplit's XML for every instance in both data sets, as in earlier milestones.

### 3.2 Particle engine (pure C#, `OniNextgen.Simulation`)

- **`ParticleWorld`** steps every particle at 60 Hz in the combat world's tick, after characters move and before hits
  resolve, in a fixed order (deterministic; seeded randomness for the classes' random values).
- A particle class runs **as data**: its variables, its events and their action lists are interpreted; there is no
  per-weapon code. Only the events and actions the weapons reach are implemented; the survey lists the rest, and an
  unknown action in a reached class is a load-time error naming it, not a silent skip.
- **Collision:** particles sweep through the level with a new ray/sphere query on `ICollisionWorld`, and test
  characters with the milestone 4 bone spheres. Hits trigger the class's HitWall / HitCharacter events.
- **Damage** from particles goes through the combat world's hit pipeline: health, knockback, the hit reaction for the
  victim's stance, death and hit events, with the particle's owner as attacker (self-immunity as the data says).
- Emitters spawn child particles (impact flashes, explosions, shells) by the data's rates and shapes.

### 3.3 Weapons and characters

- **`Weapon`**: a class plus its state (ammo, shot timers, recoil, reloading). Firing creates the class's particles at
  their transforms relative to the weapon, which sits in the posed hand.
- **Aim:** the barrel turns toward the point under the crosshair (the camera ray's first hit, or far along it), so
  shots go where the crosshair is despite the camera/barrel offset; recoil kicks the aim as the data says.
- **Fighters** carry at most one weapon; pickup, swap, drop and holster are actions with Oni's animations where they
  exist. Disarm throws move the weapon to the thrower.
- **Brains:** `CombatIntent` gains Fire, Reload, PickUp, Holster, Drop and an aim direction. The player's brain fills
  them from the controls and the camera; the sparring brain gets an armed mode.

### 3.4 Godot side (`game/`)

- Weapon models in the hand and on the floor; power-up models.
- Placeholder particle drawing by display type (billboard sprites, beams, simple trails, geometry), batched
  (e.g. `MultiMesh`) so heavy fire stays above 60 FPS; textures from the data where they decode simply.
- HUD: crosshair (and laser sight), ammo meter beside the health bar; overlay lines for weapon state and particle count.
- Automation: `--range=CLASS --weapon=NAME --input=...` scripted range checks, like the duel checks.

## 4. Testing and verification

- **Unit tests (no Godot):** the particle interpreter on small synthetic classes (movement, lifetime, variables,
  collision events, damage, child emitters, determinism); shot delay, automatic fire, release delay, magazine and
  reload timing; recoil; damage and reactions from particles; pickup, swap, drop, holster; disarm; the armed brain's
  choices.
- **Real-data tests:** every `ONWC` and particle class in both data sets decodes; every event and action reachable from
  a weapon is implemented or listed as visual-only; every placed weapon or power-up and every starting weapon resolves.
- **Automated range checks:** in several levels of both data sets, Konoko fires each weapon class at an armed partner
  for a fixed script: shots fired, ammo used, reloads done, both sides damaged, no particle inside a wall, no errors,
  60+ FPS during heavy fire.
- **Visual check:** screenshots of each weapon firing, an explosion, a disarm; the user signs off the feel.

## 5. Risks and open questions

| Risk | Mitigation |
|---|---|
| Particle events/actions are only partly documented | Survey first (OniSplit's XML and code, the community wiki); documented rules of our own where the data is silent, tagged as in combat.md; the leaked source stays out. |
| The particle system is large | Implement only what the weapons reach; the survey produces the exact list; the rest waits for milestone 7. |
| Performance with many particles | Batched drawing; particle counts in the overlay; heavy-fire FPS in the range check. |
| Camera/barrel parallax makes shots miss the crosshair | Aim at the crosshair's hit point; unit-tested geometry. |
| Armed animations or reactions missing for some classes | Real-data check of every placed class's armed lookups, with documented fallbacks. |
| Control changes (R, G) surprise the user | Listed in the README and the overlay; respawn moves to F5, spawn to T. |

## 6. Order of work (for the plan)

1. Format survey: `ONWC`, particle classes (events, actions, appearance), weapon/power-up placements, starting weapons,
   armed animations and gunfire reactions, disarm throws → `docs/formats/` and an amendments section here.
2. Decoders and real-data tests.
3. Particle engine core: interpreter, movement, lifetime, variables, level collision.
4. Character hits and damage through the hit pipeline; child emitters and explosions.
5. Weapons: firing, magazine, reload, recoil, aim at the crosshair point.
6. Carrying: pickup, swap, drop, holster, level placements, starting weapons; armed animations.
7. Disarm throws.
8. Armed sparring brain.
9. Godot: weapon and pickup views, particle drawing, HUD, controls.
10. Range checks, real-data checks, visual verification and docs.
