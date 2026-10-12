# Milestone 2: Characters & Animations — Design

- **Date:** 2026-10-12
- **Status:** Approved 2026-10-12; §8 added after the format survey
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

## 8. Amendments after the format survey (2026-10-12)

The survey decoded every relevant instance in AE `level0` and vanilla `level0`/`level1` and matched them against OniSplit's XML, DAE and per-frame Collada exports. Detailed layouts are in `docs/formats/bodies.md`, `animations.md` and `characters.md`. These findings take precedence over earlier sections where they differ.

1. **Where characters live** (corrects §2). Only AE keeps characters in `level0_Final` (124 classes). Vanilla `level0` has no `ONCC`; each vanilla level file carries its own classes, collections and animations (566 class copies in total), with placeholders into `level0`. Loading resolves level file first, then `level0` (the milestone 1 rule). Done-when 1 covers both layouts.
2. **Expected-missing data in vanilla.** Vanilla level 18 has two placements of class `striker_easy_1` (exists nowhere; AE renamed them) and `ONCCsniper_generic` links to `TRACTanker_animations` (exists nowhere). These are counted as unresolved, never fatal; real-data tests list them as expected misses. *Amended while planning (verified in Task 10):* in addition, nine `TRAM` names listed in character collections exist in neither data set, AE included (`KONPISrecoil_stand`, `KONCOMpunch_low_thw_tgt`, `KONCOMcrouch_block1`, `KONCOMthrow_rev`, `KONRIFturn_right`, `KONOKOlev18_ZomStand`, `KONOKOcorner_hide`, `KONPIScorner_hide`, `NINRIFturn_right`; OniSplit reports the same). They are counted as unresolved too, and the real-data tests accept exactly these.
3. **Body assembly.** The highest detail level is `TRBS` slot 4 (of 5). `TRGA`, `TRTA` and `TRIA` are taken from the same `TRCM`. Parents come from `TRIA` first-child/next-sibling links, not its parent byte. The rest pose has **no rotations** (each part is only offset by `TRTA`), so it is an overlapping, unreadable figure: `export-char` and visual checks default to **idle frame 0**, while the rest pose remains the geometry differential test (OniSplit's DAE uses it too).
4. **Mesh winding.** `IDXA` strips start a new strip at bit 31 and alternate winding, but about a third of triangles (whole parts, e.g. 7 of Konoko's 19) are stored reversed. A triangle is flipped when its geometric normal opposes its stored face normal. This reproduces OniSplit exactly.
5. **Rotations** (refines §3.2). Euler keys (6 bytes, int16 × 360/65535 degrees) compose as q = qx·qy·qz, local to the parent. Quaternion keys (16 bytes, only in 118 overlay animations) are stored conjugated: read as (w, −x, −y, −z). Blending uses **normalized linear interpolation** with hemisphere correction, not spherical: it matches OniSplit to 7.6e-6, spherical misses by up to 2.6e-3.
6. **Timeline.** Always 60 fps and 19 bones. An animation of N frames lasts N ticks; keys cover frames 0..N−1 and the last tick blends into frame 0 when looping. Root motion is per-frame x/z steps in the character's frame (+Z forward, +X left); the root height is the absolute pelvis height per frame. There is no per-frame root rotation.
7. **Overlays.** 82 AE collection entries are overlay animations (recoils, hit reactions) that drive only some bones. The viewer marks them and plays them on top of the class's idle.
8. **Idle animation.** `ONCC` has no idle field. The idle is the first entry of the merged collection with type Stand, from-state and to-state Standing, and no variant. This finds one for all 124 AE classes.
9. **Body size.** `ONCC` has a body size range (most classes ≈ 1.0, but e.g. `mutantmuro` 1.75, `SH_dream_lab` 7.0, `striker_dream_lab` 0.5). The midpoint of the range is applied as a uniform scale.
10. **Placements.** About 974 `CHAR` objects per data set. Position is the floor point under the feet; only the Y rotation is meaningful (X/Z are editor noise and ignored); forward is (sin Y, 0, cos Y) in Oni axes, to be confirmed by eye. The player start is the single placement with the player flag. 952 of 974 are "not initially present"; the viewer shows those dimmed and offers a "start only" filter.
11. **Scale settled** (Done-when 6). Konoko's idle mesh spans about 17.1 units from sole to crown (the animation's precomputed toe-to-head value is 18.3); doors are about 33 units. The 0.1 m per unit scale gives a 1.71 m Konoko and 3.3 m doors, which is consistent, so `OniSpace.Scale` stays 0.1.
12. **Texture wrap.** `TXMP` flags 0x4 and 0x8 disable wrapping (clamp) on U and V. No character texture sets them; they are applied to level materials.
13. **Not needed now:** `TRAS` (aiming screens), `ONCV`, `ONCP`, and all `ONCC` fields except body, textures, collection and body size.
14. **Reference exports** are extended (commands in the format notes, added to `scripts/make-reference.sh`): AE `level0` XML and DAE, vanilla `level0` XML, per-frame Collada samples of five Konoko animations in both sets, and level `CHAR` object XML.
