# Milestone 2: Characters & Animations — Design

- **Date:** 2026-10-12
- **Status:** Draft, awaiting review
- **Project:** oni-nextgen (working name)
- **Builds on:** [Milestone 1 spec](2026-10-12-milestone1-formats-level-viewer-design.md). Its principles (§1), reference data (§3), layering (§5.1) and error policy apply unchanged unless stated here.

## 1. Goal and scope

**Goal:** every character in Oni is assembled, textured and animated correctly, so that milestones 3 (movement) and 4 (combat) can build on a trusted foundation. The viewer shows any character playing any animation, and shows the characters that levels place, standing at their spots.

| In scope | Out of scope |
|---|---|
| Character classes (`ONCC`) and everything they reference for looks and motion | Player control, camera follow (milestone 3) |
| Bodies: 19 rigid parts, their meshes and hierarchy (`TRBS`, `TRCM`, `TRGA`, `TRTA`, `TRIA`, `M3GM` and its arrays) | Choosing animations from game events (animation state machine; milestone 3) |
| Character textures (`TRMA`) | Weapons, particles, sounds attached to animations (milestones 4, 7) |
| Animations (`TRAM`) **fully decoded**, including gameplay data (attacks, shortcuts, extents, throw data) that later milestones use | Script-driven spawning (`IGMD` BSL; milestone 5) |
| Animation collections (`TRAC`), including inheritance from parent collections | Dynamic lighting of characters (milestone 7) |
| Character placements in levels (`BINA` → `CHAR` objects) | Cutscenes (`FILM`) |
| Pose sampler: pose at any time, smoothly blended between keyframes, with root motion | |
| Viewer character mode, characters in levels, `onitool` commands | |

### Done when

1. Every character class in **both** data sets resolves its body, textures and animation collection, and builds a domain `Character` without errors. Unresolved placeholders follow milestone 1's rule (§8.1 there): counted, never fatal.
2. Every `TRAM` in both data sets decodes without errors, and every sampled pose is finite (no NaN, no zero-length quaternions).
3. Differential tests against OniSplit pass: Konoko's assembled body matches OniSplit's export, and sampled animation keyframes match OniSplit's export within a small tolerance (§5).
4. In the viewer, any character can play any of its animations with play, pause, frame step, speed and loop controls. The motion looks right (the user signs this off by eye).
5. Every level shows its placed characters, at the right spot and facing, in their idle pose, at 60+ FPS on the reference Mac.
6. The world scale is settled: Konoko's height in Oni units next to a door gives a defensible meters-per-unit factor, recorded in `docs/formats/` and `OniSpace`.

## 2. Key facts that shape the design

- **Characters are not skinned.** A body is 19 rigid parts (pelvis, legs, spine, neck, head, arms, hands). Each part is its own mesh attached to one bone. Posing a character means setting 19 transforms; there are no vertex weights.
- **Animations are per-bone rotations per frame, plus root motion.** Oni plays animations at 60 frames per second. The body's translation through space is stored separately from the bone rotations.
- **Animations carry gameplay data.** A `TRAM` also says which animation can follow it (shortcuts), when attacks are active and how far they reach, throw pairing, footsteps and more. This is why animation lives in our C# library rather than in Godot's animation system: the game logic of milestones 3 and 4 reads this data directly.
- **Characters live in `level0_Final`.** Level files reference classes by placeholder name, which resolves into `level0` (milestone 1 rule).

## 3. Architecture

Same three layers as milestone 1, all in `OniNextgen.Formats`, with no Godot types.

### 3.1 Templates (layer 2)

New parsers, one per tag: `ONCC`, `TRBS`, `TRCM`, `TRGA`, `TRTA`, `TRIA`, `TRMA`, `TRAM`, `TRAC`, `M3GM` and the array templates it references (points, vectors, texture coordinates, triangle strips/indices, as found by the survey), and `BINA` (only the `OBJC` object list, only the `CHAR` objects decoded in detail). `ONCC` is large; only the fields needed for looks, motion and placement are decoded now, and the rest are kept as raw bytes with their offsets documented.

The exact field layouts are confirmed by a **format survey before planning** (as in milestone 1), against the oni.bungie.org wiki, OniSplit's XML/DAE exports and hex dumps. Findings are recorded in `docs/formats/` and added to this spec as amendments (§8).

### 3.2 Domain (layer 3)

- **`Body`**: 19 `BodyPart`s, each with a mesh (positions, normals, UVs, triangles), a parent index and a rest-pose offset from its parent. Classes have several detail levels; milestone 2 uses the highest.
- **`Character`**: class name, `Body`, one texture per part, and its `AnimationSet`.
- **`Animation`**: name, frame count, frame rate, per-bone keyframes, root motion (per-frame translation), and the decoded gameplay data as plain records (not used for anything yet besides `onitool info`).
- **`AnimationSet`**: the class's animations, merged through the `TRAC` parent chain (a child collection overrides its parent's entries).
- **`PoseSampler`**: `Sample(animation, time) → Pose`. A `Pose` is 19 local rotations plus the root translation, and can produce world transforms for the parts. Rotations are blended between keyframes with spherical interpolation, so motion is smooth at any frame rate, not just Oni's 60.
- **`CharacterPlacement`**: from a level's `CHAR` objects: class name, position, facing, the object's own name and flags. Flags like "not initially present" are kept but not acted on (scripting is milestone 5).

### 3.3 `onitool`

- `chars [--data …]`: the character classes, with body, texture and animation counts.
- `anims <class>`: the class's animation set (name, frames, type/state if decoded).
- `info` gains readable output for the new templates.
- `export-char <class> <outDir> [--anim NAME --frame N]`: the character posed at a frame (rest pose by default), as OBJ + MTL + PNG.

### 3.4 Viewer (`game/`)

- **Mode switch** on the start screen: *Levels* or *Characters*.
- **Character mode:** a simple stage (neutral floor grid, plain lighting) with an orbit camera.
  - Lists: character classes; animations of the chosen class, with a text filter.
  - Controls: play/pause, step one frame forward/back, speed (0.1× to 2×), loop on/off, root motion on (character travels) or off (animates in place).
  - Overlay: class, animation, current frame / frame count, and the decoded animation flags.
- **Characters in levels:** placed characters appear in their idle pose, with a toggle to show or hide them and an optional label with their class name. A placement whose class doesn't resolve is skipped and counted in the overlay, never fatal.
- **`CharacterBuilder`** (plain C# producing Godot nodes): one `Node3D` per part in the hierarchy, each with a `MeshInstance3D`. Per frame, the pose's transforms are written to the 19 nodes. The same `OniSpace` conversion as levels is used.
- **Shading:** unshaded texture by default (shows the textures as authored, like levels), with a toggle for simple directional lighting to judge the shape. Proper character lighting belongs to milestone 7.
- **Automation:** the existing `--screenshot`/`--camera` arguments are extended with `--character <class> --anim <name> --frame <n>` so poses can be screenshotted headlessly.

## 4. Milestone 1 carry-overs folded in

- **Scale** (Done-when 6): settled with Konoko as the measuring stick.
- **Texture wrap flags** (`TXMP` wrap flags were ignored in milestone 1): honored for characters, and for levels too.

## 5. Testing and verification

The same three-tier approach as milestone 1.

- **Unit tests with synthetic data:** each new template parser, using the existing in-memory `.dat` builder; the pose sampler on handmade animations (interpolation midpoint, looping wrap, root motion accumulation, hierarchy composition); `AnimationSet` parent-chain override; corrupt input produces contextual format errors, never crashes.
- **Real-data tests (when the data env vars are set):**
  - smoke: every `ONCC`, `TRAM`, `TRAC`, `TRBS` and every level's `CHAR` placements in both data sets;
  - differential against OniSplit: the reference script is extended to export `level0_Final` characters and animations (XML, and DAE for bodies). Konoko's assembled body must match OniSplit's DAE (vertex positions within 1e-4, same triangles); keyframe rotations of a sample of animations (idle, run, a punch, a throw, one per major class) must match OniSplit's XML within 1e-3 per quaternion component;
  - the data snapshot gains counts of the new templates and of placements per level.
- **Visual check:** a character checklist in `docs/viewer-checklist.md` (assembled correctly, textures on the right parts, idle/run/punch look natural, root motion moves the right way, placed characters stand on floors facing sensibly), plus headless screenshots of a fixed set of character poses, kept outside the repo.

## 6. Risks and open questions

| Risk | Mitigation |
|---|---|
| `TRAM` is the most complex format in Oni (several keyframe compressions, many optional sections) | Survey first; differential test per compression type; gameplay sections decoded but only checked by size and smoke tests until milestone 3 uses them. |
| Bone hierarchy or rotation-order mistakes produce twisted limbs | Compare against OniSplit's DAE and keyframes before judging visuals; a rest-pose test before any animation work. |
| AE changes characters relative to vanilla | Both data sets are covered by smoke and differential tests. |
| Placements depend on scripts (many characters spawn later or never) | Milestone 2 shows every `CHAR` object; the "not initially present" flag is shown in the label so the view isn't mistaken for game start. |
| The leaked source is tempting for `TRAM` details | Policy unchanged: community docs and OniSplit first; the leak only as an outside behavior reference, described in our own words. |

## 7. Order of work (for the plan)

1. Format survey → `docs/formats/` notes and §8 amendments.
2. Body: templates, domain `Body`, rest-pose export and differential test.
3. Animations: `TRAM`/`TRAC`, pose sampler, keyframe differential tests.
4. Characters and placements: `ONCC`, `TRMA`, `BINA`/`CHAR`, `onitool` commands.
5. Viewer: character mode, characters in levels, screenshots, checklist; scale decision.

## 8. Amendments after the format survey

(To be filled in by the survey, before planning.)
