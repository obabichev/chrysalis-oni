# Milestone 3: Movement — Design

- **Date:** 2026-10-12
- **Status:** Approved 2026-10-12; §8 added after the format survey
- **Project:** oni-nextgen (working name)
- **Builds on:** [Milestone 1 spec](2026-10-12-milestone1-formats-level-viewer-design.md) and [Milestone 2 spec](2026-10-12-milestone2-characters-animations-design.md). Their principles, layering and error policy apply unchanged unless stated here.

## 1. Goal and scope

**Goal:** the player picks a level and controls Konoko from the player start: she stands, walks, runs, turns, stops, jumps, falls, lands, crouches and slides through the level with a modern third-person camera, never passes through walls or floors, and every move uses her original animations.

**Control scheme (decided):** modern camera with Oni moves. The mouse orbits a free camera; Konoko turns toward the direction she is moved; her motion comes from Oni's own animations and root motion. A "combat facing" mode (Konoko faces where the camera looks) belongs to milestone 4. Keyboard and mouse only; inputs are named actions so a gamepad can be added later without touching the controller.

| In scope | Out of scope |
|---|---|
| Stand, walk, run, turn, stop, with Oni's start/stop/turn transitions | Combat moves, combat facing, weapons (milestone 4) |
| Jump (standing and running), fall off ledges, land (including hard landings) | Enemies, AI, scripts, doors, triggers, pickups (milestone 5) |
| Crouch, crouch-walk, run-into-crouch slide | Gamepad (later; the action map makes it cheap) |
| Level collision built from the level's own geometry, character capsule, steps and slopes | Collision between characters (milestone 4) |
| Third-person orbit camera that never clips through walls | Health, damage, death |
| Play mode in the viewer, spawning at the level's player start | Saving, menus (milestone 6) |

### Done when

1. In every level of both data sets, Play spawns Konoko at the player start, standing on the floor, facing the placement's direction.
2. Every move in scope can be performed with the keyboard and mouse, and each uses the animation Oni uses for it (checked against the collection data; the user signs off the feel).
3. Konoko cannot walk or jump through walls, does not fall through floors, climbs stairs and walkable slopes, and falls off ledges.
4. The camera never shows the inside of a wall during normal play and W always moves "into the screen".
5. Automated walk checks pass in every level (§5), and Play runs at 60+ FPS on the reference Mac.
6. The movement rules are unit-tested without Godot.

## 2. Key facts that shape the design

- **Oni movement is animation-driven.** Distance and timing come from each animation's root motion (milestone 2 §8.6). The original chooses the next animation by looking up the current state and the desired action type in the character's animation collection; animations carry "what can follow me" data (shortcuts) that milestone 2 already decodes.
- **Oni runs at 60 ticks per second.** Root motion is defined per tick.
- **Not every level quad should collide.** Level quads carry flags (milestone 1 already hides "ghost" and stair-marker quads); some are decoration or invisible blockers. The exact rule is confirmed by the survey (§8).

## 3. Architecture

### 3.1 Movement rules: pure C# (new namespace in a new library `OniNextgen.Simulation`, no Godot types)

- **`MovementIntent`** per tick: desired move direction in the camera's frame (normalized, may be zero), walk modifier, jump pressed, crouch held.
- **`CharacterController`**: owns the character's current animation, frame, movement state (Standing, Moving, Airborne, Crouching, Sliding), position, facing and vertical velocity. `Step(intent, collision)` advances exactly one 60 Hz tick:
  1. choose the next animation from the merged collection using Oni's state/type lookup and the current animation's shortcuts;
  2. turn the facing toward the intent direction (using Oni's turn animations where the collection has them, otherwise a bounded turn rate — exact rule from the survey);
  3. apply the animation's root motion (rotated by the facing), and gravity when airborne;
  4. resolve the move against the collision world (§3.2) and update floor contact; landing selects the landing animation by fall height.
- **`ICollisionWorld`**: the only thing the controller knows about geometry — "move this capsule by this vector, sliding along walls, stepping up to a height" and "where is the floor below this point". A fake implementation backs the unit tests; the Godot implementation backs the game.
- Pose for rendering comes from milestone 2's `PoseSampler`, using the controller's animation and frame plus its interpolation fraction between ticks.

### 3.2 Collision (Godot side, `game/`)

- **Level collision**: one static body per level with `ConcavePolygonShape3D`s built from the level quads, excluding quads whose flags say "no collision" (rule from the survey). Built on the loading thread with the render geometry; the same `OniSpace` conversion.
- **`GodotCollisionWorld : ICollisionWorld`**: implements the queries with a capsule shape cast / `CharacterBody3D`-style move-and-slide on Godot's physics server (Jolt in Godot 4.7). Step height and maximum walkable slope are constants, settled against Oni's stairs in testing.
- **Konoko's capsule** is sized from her body (milestone 2 measured 17.1 units tall; radius from the body's width).

### 3.3 Camera (Godot side)

- Orbit around a point above Konoko's pelvis: mouse yaw/pitch (pitch clamped), wheel distance within limits.
- Spring arm: a sphere cast from the target toward the camera shortens the arm when a wall is behind it.
- Smooth follow of the character's interpolated position; no smoothing of the player's own mouse input.
- Movement intents are expressed relative to the camera's yaw, so W is always "into the screen".

### 3.4 Viewer integration

- The level picker gains **Play** next to the current fly-through. Play loads the level (with milestone 2's characters), builds collision, spawns Konoko at the player-start placement (milestone 2 §8.10) and captures the mouse.
- **F8** toggles between playing and the free camera (the character freezes while flying). **Esc** releases the mouse / returns to the picker.
- Overlay adds: movement state, current animation and frame, on-floor flag, speed.
- Input actions (named in the project's input map): move forward/back/left/right, sprint (Shift), walk modifier (Alt), jump (Space), crouch (Ctrl/C), camera look, camera zoom (§8.10).
- Automation: `--play` with a scripted input sequence (e.g. `--input=forward:3s,jump`) and the existing screenshot arguments, for headless or windowed checks.

## 4. Milestone 2 carry-overs

- **Grounding.** Milestone 2 found that some bodies hover when playing another class's idle (Shinatama on Konoko's animations floats ≈ 0.23 m). Under the controller, floor contact comes from collision, not from the animation height alone; the survey settles how Oni combines the two (spec §8).
- **Parked viewer minors** that touch code this milestone changes (failed level build cleanup, key capture with popups) are fixed when that code is touched.

## 5. Testing and verification

- **Unit tests (no Godot):** controller with handmade animations, a handmade collection and a fake collision world: start/stop/turn transitions are chosen as the collection says; root motion moves the character along its facing; a jump rises and lands; walking off a ledge falls; a wall blocks and slides; crouch and slide enter and leave correctly; landing animation depends on fall height; the 60 Hz step is deterministic.
- **Real-data tests:** for Konoko (and every class placed as a player start), every transition the controller can request exists in the merged collection, or the documented fallback applies.
- **Automated walk checks** (viewer, scripted input) in every level of both data sets: spawn, stand 1 s, run forward 3 s, jump, stop. Pass: never below the floor, never inside level geometry, ends on a floor, no exceptions, 60+ FPS. One line per level, like the smoke script.
- **Visual check:** screenshots of key moments (run, jump apex, landing, slide, camera against a wall) and the user's sign-off on the feel.

## 6. Risks and open questions

| Risk | Mitigation |
|---|---|
| Oni's transition rules are only partly documented | Survey first (wiki, OniSplit, our decoded data); documented fallbacks; the leaked source stays an outside behavior reference only, described in our own words. |
| Level collision from render quads may differ from Oni's own collision (invisible blockers, holes) | Survey the quad flags and Oni's collision data; walk checks in every level catch holes. |
| Root motion and physics fight each other (stairs, slopes, wall sliding) | Root motion gives the desired move; collision resolves it; step/slope constants tuned against real stairs. |
| Modern camera with animation-driven turning may feel sluggish | Turn transitions only when the collection has them; a bounded fast turn otherwise; tuned by the user's sign-off. |
| Jolt/Godot physics determinism | Determinism is required only of the C# rules (unit-tested); physics queries are allowed to differ slightly between machines. |

## 7. Order of work (for the plan)

1. Format survey: quad collision flags, Oni's state/type transition lookup and shortcuts, jump/fall/landing data, turning → `docs/formats/` and §8.
2. Simulation library skeleton: intent, fixed tick, controller state, fake collision world.
3. Ground movement: stand/walk/run/turn/stop with transitions.
4. Air: jump, fall, landing.
5. Crouch and slide.
6. Godot collision world and level collision build.
7. Camera.
8. Play mode, input map, overlay, automation, walk checks in every level.
9. Visual verification and docs.

## 8. Amendments after the format survey (2026-10-12)

The survey covered quad flags in all 14 levels of both data sets, Konoko's whole movement collection, the ONCC physics block and Oni's own tutorial text. Details: `docs/formats/collision.md` and `docs/formats/movement.md` (rules named R-… there). These findings take precedence over earlier sections where they differ. AE and vanilla are identical for everything below.

1. **Collision mesh rule.** A quad collides unless it has any of DoorFrame, Ghost, StairsUp, StairsDown, NoCollision, NoCharacterCollision (mask 0x880F). Invisible quads **stay in** (blocker boxes and stair ramps are invisible); visible NoCharacterCollision quads (stair treads, console detail) **stay out**. Level 1: 23,084 of 32,089 quads collide. Back faces collide.
2. **Stairs need no special code.** Characters walk on a sloped ramp quad under the visible steps. Step-up height ≈ 4 units (0.4 m). Maximum walkable slope **60°** (the data's own floor/wall flags split there; no collidable ramp is steeper).
3. **Doors are open.** Door slabs and frames don't collide; openings hold only Ghost quads. A few collidable quads inside door openings (levels 1 and 4) are checked by the walk tests.
4. **Not needed:** AGQC, the navigation/BSP volumes (AKVA/AKBA/AKBP/AKAA/ABNA) and the octree. Godot builds its own structures from the quads.
5. **Character shape is ours.** No file stores Oni's collision spheres. Konoko gets a capsule of radius ≈ 3–4 units, tuned by feel; its height follows the pelvis height while crouching, rolling or sliding (R-Capsule).
6. **Transition lookup** (corrects §2 and §3.1): the next animation is looked up by (state, type, varient), where state is the current animation's **to-state** even mid-animation. Shortcuts list other states an animation can **start** from, with a blend length and a "replace atomic" flag that lets it interrupt an atomic animation. Walk steps are atomic; run cycles are not. Blending captures the current pose and blends over the shortcut length (default 8 ticks) (R-Blend).
7. **Turning has no data** (refines §3.1 step 2): no movement animation rotates the root. Facing turns toward the intent at a bounded rate (720°/s moving, 540°/s standing); standing turn-shuffle animations play only for turns over 100°; no steering during atomic moves or in the air (R-Turn).
8. **Air physics from ONCC** (refines §3.1 step 3): gravity 0.06 units/tick² (0x0C), take-off speed 1.1 (0x10), terminal −4 (0x14), extra lift 0.03 while jump is held for up to 20 ticks (0x18/0x1E), safe and lethal fall heights 45/135 (0x20/0x24). Tap jump peaks ≈ 1.06 m, held ≈ 1.9 m. Horizontal motion in the air is momentum carried from the ground; there is no air control (R-Momentum). Take-off happens when the jump-start animation ends (R-Takeoff).
9. **Landing:** by input (moving keeps running, otherwise stop) and by state; the hard landing and the falling flail happen when the drop since the apex exceeds 45 units (R-Hard). No damage in this milestone.
10. **Sprint added to the controls.** Oni's slide exists only from a sprint; running plus crouch is a **roll**. The remaster maps sprint to holding **Shift** (Oni's double-tap of forward also works, within 15 ticks). The walk modifier moves to **Alt**; crouch is **Ctrl** (or C). Konoko's roll and slide exist only in her combat-varient animations, so the plain controller may borrow combat-varient moves when no plain one exists (R-Varient).
11. **Holes in the data get documented rules**, e.g. crouch-walk has no transition back to crouch (R-Hole-Type / R-Hole-Ignore); an 8-tick input buffer (R-Buffer); weighted choices re-rolled each loop with a seeded RNG.
12. **Grounding** (resolves §4): ONCC has no per-class foot offset, so the original very likely shows Shinatama hovering too. The remaster stays faithful by default; the player (Konoko) is unaffected.
