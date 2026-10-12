# Level collision (quad flags, AGQC, BNV/BSP, octree) and character physics constants

Offsets count from the instance start, including the 8-byte instance header. Verified against AE and vanilla
`level1_Final.dat` (and the other 13 shipped levels for the flag statistics), OniSplit's XML export
(`reference/{ae,vanilla}/level1_Final/xml/AKEVEnvWarehouse.xml`, `ONCCkonoko_generic.xml`) and hex dumps (2026-10-12).
Sources: the community wiki pages OBD:AGQG, OBD:AKEV, OBD:AGQC, OBD:AKVA, OBD:AKOT, OBD:OTLF, OBD:ONCC, "Physics" and
"Creating a level", summarised in our own words; all numbers below are our own measurements. AE and vanilla carry
**identical** quad flags and point indices in every level (all 14 levels compared), so every count holds for both.

## 1. Quad flags and collision (AGQG +0x30)

Bit names follow OniSplit (see `environment.md`); "wiki" is the community description, "data" is what we measured.
Counts: AE level 1 (32,089 quads) and the sum over all 14 levels (450,921 quads).

| Bit | Name | L1 | All | Collision meaning |
|---|---|---|---|---|
| 0x1 | DoorFrame | 230 | 1,944 | Always combined with Ghost, StairsUp/Down or NoCollision (data). Never collides. |
| 0x2 | Ghost | 182 | 2,587 | Pathfinding portal between BNVs (AKAA). **Not in the octree** (data, §3) → never collides, never drawn. |
| 0x4 | StairsUp | 41 | 356 | Portal panel at the top/bottom of a staircase. Not in the octree → never collides. |
| 0x8 | StairsDown | 41 | 356 | As StairsUp. |
| 0x10 | Stairs | 448 | 7,427 | Marks stair geometry: the walkable **ramp** and usually also the visible treads. Not a collision switch by itself. |
| 0x20 | (Jelloed) | 0 | 0 | Runtime only (wiki). |
| 0x40 | Triangle | 6,779 | 123,886 | Geometry only. |
| 0x80 | Transparent | 410 | 7,072 | Rendering only. |
| 0x100 | (DrawFlash) | 0 | 0 | Unused. |
| 0x200 | TwoSided | 1,230 | 9,798 | Rendering (no culling); collision blockers are usually two-sided. |
| 0x400 | (Trigger) | 0 | 0 | Unused. |
| 0x800 | NoCollision | 1,166 | 13,741 | Nothing collides (characters, objects, particles). Doors' baked slabs, cables, `BLACKNESS` backdrops, danger zones. |
| 0x1000 | (FlashState) | 0 | 0 | Unused. |
| 0x2000 | Invisible | 1,169 | 19,882 | Never drawn, **but collides** when it also has NoObjectCollision, Stairs or Impassable (and not NoCollision): `COLLISION` blocker boxes, stair ramps. A *bare* Invisible quad (none of those three) does not block characters (§4.1). |
| 0x4000 | NoObjectCollision | 1,058 | 16,978 | Physics objects pass; characters still collide (blocker boxes, ramps). |
| 0x8000 | NoCharacterCollision | 7,575 | 115,035 | Characters pass; drawn. Visible stair treads/risers, console and bin detail, cover crates' detail. |
| 0x10000 | NoOcclusion | 14,206 | 245,680 | Octree ray tests skip it (visibility, wiki). Not character collision. |
| 0x20000 | Danger | 0 | 100 | Pathfinding danger zone; always with NoCollision+Invisible. |
| 0x80000 | Horizontal | 11,490 | 160,979 | Precomputed: plane within **60°** of horizontal (`|normal.y| ≥ 0.5`), floors and ceilings. |
| 0x100000 | Vertical | 20,599 | 289,942 | Precomputed: steeper than 60° (walls). Exactly one of the two is set on every quad. |
| 0x400000 | GridIgnore | 0 | 1,772 | Pathfinding only (level 9). |
| 0x800000 | NoDecals | 786 | 4,642 | Rendering only. |
| 0x1000000 | Furniture | 10,468 | 171,182 | Belongs to a furniture object. Not a collision switch: about half of furniture quads collide (L1: 5,771). |
| 0x2000000/0x4000000 | Projection plane | — | — | 1 = XY, 2 = XZ, 3 = YZ: 2-D plane for point-in-quad tests (dominant normal axis). |
| 0x8000000 | SoundTransparent | 602 | 21,671 | Sound only. |
| 0x10000000 | Impassable | 1,396 | 12,923 | Pathfinding/particles. Visible crates and `COLLISION` boxes; collides like any quad. |

The Horizontal/Vertical split was measured: in levels 1, 4 and 9 the steepest Horizontal quad is 59.9–60.0° and the
flattest Vertical quad 60.0° (normal from corners 0,1,2). The wiki's AGQG table gives 70° and swaps the two names;
the data supports OniSplit's names and 60°. The level-building guide separately says ramps steeper than 70° make
characters fall; no character-collidable Stairs ramp in the shipped data is steeper than 59°.

AE level 1 flag combinations (bits that do not affect collision omitted):

| Count | Flags | Textures | Collides with Konoko |
|---|---|---|---|
| 21,319 | none | walls, floors, ceilings | yes |
| 6,420 | NoCharacterCollision | `_CONSOLE_A_01`, `330BINSIDE01`… | no |
| 898 | NoCollision | `_DOOR _WH_1SIDE`, `_DOOR _WH_1DBL`, cables | no |
| 791 | Invisible, NoObjectCollision, Impassable | `COLLISION` | **yes (invisible)** |
| 755 | TwoSided, NoCharacterCollision | `COVCRATE_*` | no |
| 605 | Impassable | `CRATE_*` | yes |
| 400 | Stairs, NoCharacterCollision | `WH_CARGO_PLANK` (treads) | no |
| 267 | Invisible, NoObjectCollision | `COLLISION`, `DARKGENERIC` | **yes (invisible)** |
| 129 / 53 | (DoorFrame,) Ghost, Transparent, TwoSided | `BLUEGRID02` | no |
| 102 | NoCollision, Invisible | `NONE` | no |
| 101 | DoorFrame, Transparent, TwoSided, NoCollision | `_DOOR_FRAME` | no |
| 65 | TwoSided, NoCollision | `BLACKNESS` | no |
| 48 | Stairs | `WH_CARGO_PLANK` (32° ramps), `WH_ASPHALT` | yes |
| 45 | Transparent, TwoSided | glass, chain-link | yes |
| 41 / 41 | StairsUp / StairsDown, Transparent, TwoSided | `BLUEGRID02` | no |
| 9 | Invisible | `NONE` | **no** (bare Invisible, §4.1) |

## 2. Stairs

Oni does not walk characters up the visible steps. Each flight has a sloped ramp quad flagged `Stairs` (collidable,
upward-facing) running from the bottom of the first riser through the inner corners of the steps to the landing; the
visible treads and risers carry `NoCharacterCollision`. The level-building guide describes the same scheme for new
levels (ramp marker = Stairs + Invisible + NoObjectCollision; intersecting step geometry gets NoCharacterCollision).

Example, AE level 1 quad 2897 (`WH_CARGO_PLANK`, flags Stairs|Horizontal|Proj0): corners (-502, 0, -542),
(-541, 0, -542), (-541, 25, -502), (-502, 25, -502), normal (0, 0.85, -0.53): 25 units rise over 40 run, 32°. The ten
treads above it (quads 6643–6656, 9204, 9205) are at y = 2.5, 5.0 … 25.0, each 4 units deep, all NoCharacterCollision;
the risers (6647…, `WH_METFILL_BLACK`) too. Standing on the ramp puts the feet up to one riser (0.25 m) below a tread.

| Level | Collidable Stairs ramps (5–60°) | of which Invisible | Ramp angles (most common) | Riser height near ramps |
|---|---|---|---|---|
| 1 | 42 | 0 (ramps are textured, hidden under the treads) | 32° | 2.5 |
| 2 | 53 | 13 | 40° | 2.0 |
| 3 | 54 | 24 | 27–40° | 3.0 / 2.0 / 2.5 |
| 4 | 40 | 2 | 24°, 45° | 4.0 |
| 6 | 63 | 14 | 18–24°, 40° | 2.5 / 2.0 |
| 8, 18 | 103, 94 | 23, 23 | 23–25° | 2.0 |
| 14 | 29 | 10 | 39° | 3.0 / 2.0 |
| 19 | 158 | 25 | 8° (114), 36° | 2.0 |

Exceptions: in level 19 (90 quads), 6 (6), 14 (2) and 9 (1) visible treads lie 0.5–2 units above a ramp and are
still character-collidable (the wiki also flags level 19). With a step-up of ≥ 4 units these behave like the ramp.
Level 11 sets `Stairs` on many furniture quads (846 sloped), so the flag alone is not a ramp detector.

Numbers to tune against: riser 2–4 units (0.2–0.4 m), stair ramps 18–46° (level 1: 32°), every collidable upward
slope in the data is ≤ 60° or a wall. Konoko's jump (§5) is ~10–18 units, far above a step.

## 3. Collision-related structures in AKEV

| AKEV offset | Tag | Element (bytes) | L1 count | What it is |
|---|---|---|---|---|
| 0x0C | PLEA | 16: float a, b, c, d (`ax+by+cz+d=0`) | 10,811 | Shared planes. |
| 0x1C | AGQC | 28, below | 32,089 (= quads) | Per-quad collision plane + bounding box. |
| 0x28 | AKVA | 116 | 240 | BNVs (navigation volumes) for AI pathfinding; flags 0x1 sloped floor/stairs, 0x2 spiral, 0x4 room. |
| 0x2C | AKBA | 28: plane, first/last adjacency | 1,440 | BNV sides (planes) and their portal adjacencies. |
| 0x38 | AKBP | 12: plane, back, front | 1,440 (uint16 at 0x1E) | BSP nodes: point-in-BNV test. |
| 0x3C | ABNA | 16: quad, plane, front, back | 465 | BSP over the transparent quads (all 465 are Transparent): draw-order sorting. |
| 0x40 | AKOT | links (below) | — | Octree for ray and collision queries. |
| 0x44 | AKAA | 12: BNV, quad, … | 528 | Ghost-quad → BNV adjacency (pathfinding). |
| 0x48 | AKDA | 52 | vanilla 101, AE 0 | Door frames. Empty in AE level 1. |

### AGQC element (28 bytes, array data at 0x20, count at 0x1C)
| +Offset | Type | Meaning |
|---|---|---|
| 0x00 | uint32 | PLEA index; bit 31 set = plane is reversed (negate a, b, c, d). OniSplit prints it as a negative int. |
| 0x04 | float[3] | quad bounding box min |
| 0x10 | float[3] | quad bounding box max |
Checked for all 32,089 level 1 quads (AE and vanilla): the (possibly reversed) plane normal equals the quad normal from
corners 0,1,2, and the box equals the corners' min/max exactly; 16,418 planes are reversed. First element: index 9201,
box (-2148, 0, -738)–(-1998, 180, -738). Everything in AGQC can be recomputed from PNTA + AGQG.

### AKOT octree (5 links at 0x08–0x18)
OTIT interior nodes (32 bytes: 8 children), OTLF leaves (36 bytes: packed quad list = 12-bit count + 20-bit start into
the quad IDXA, 6 face neighbours, packed position/size, packed BNV list), QTNA (16 bytes: 4 children, quadtree of
smaller neighbours on a face), IDXA quad indices, IDXA BNV indices. AE level 1: 2,684 / 18,789 / 7,754 nodes, 112,494
quad references. **Membership test (data):** every quad is referenced by some leaf except the 365 Ghost, StairsUp,
StairsDown and DoorFrame quads (182 + 41 + 41 + 101); NoCollision, NoCharacterCollision and Invisible quads are all in
it (same in vanilla level 1 and AE level 19). The octree is the engine's spatial index; per-quad filtering is by flag.

### What the original engine does (wiki, Physics page)
Character-vs-wall collision is a tree of spheres against quads; the spheres stay upright even when the character is
knocked down. Floor contact is a separate test of a small 3×3-unit square at the feet against floor quads (so a
character stays on a ledge while that square touches it and drops as soon as it does not). `chr_debug_sphere = 1`
shows the spheres in-game. The sphere sizes are **not** in the data files we read (ONCC, TRBS, TRAM): they are
engine-side.

## 4. Recommended collision mesh for milestone 3

A quad goes into the character collision mesh when **none** of these bits is set:
`DoorFrame | Ghost | StairsUp | StairsDown | NoCollision | NoCharacterCollision` (mask `0x880F`), **and** it is not a
bare Invisible quad (Invisible without any of `NoObjectCollision | Stairs | Impassable`, §4.1).
Do **not** exclude `Stairs`, `Furniture`, `Impassable`, `NoObjectCollision`, `Transparent` or `TwoSided`.
This differs from `LevelGeometryBuilder.NotRendered`: Invisible blockers collide but are not drawn; NoCharacterCollision
quads are drawn but do not collide. AE level 1: 23,075 of 32,089 quads collide (level 19: 23,939 of 31,956); the mask
alone gives 23,084 and 23,944.

- Triangulate exactly as for rendering (Triangle flag → corners 0,1,2; quad → (0,1,2), (0,2,3)), same `OniSpace`.
- Enable back-face collision: blockers are two-sided boxes and one-sided shells must not be passable from behind.
- Stairs need nothing special: the ramp is the floor. Floor max angle 60° (the data's own Horizontal/Vertical split);
  step-up of about 4 units (0.4 m) covers the level 19-style collidable treads and kerbs.
- Doors: the baked door slabs and frame fillers are NoCollision, and door openings carry only Ghost quads, so with
  doors out of scope openings are **open**. Check: DoorFrame+Ghost panels with a character-collidable wall-like quad centred inside
  the opening (1.5-unit margin): level 1 23/129, 3 6/102, 4 9/22, 9 0/34, 14 5/83, 19 1/62. Not inspected yet whether
  these are jambs caught by the margin, non-door ghosts, or real blockers; the walk checks will tell. Typical openings
  30×33 and 24×30 units (W×H), so a capsule up to ~10 units wide passes.
- AGQC, the BNV/BSP data and the octree are not needed: Godot builds its own acceleration structure.

### 4.1 Bare Invisible quads do not block characters (ruling, 2026-10-12)

Milestone 3's plan kept level 1's quad 927 as a collider; she slid along it about 7 m ahead of the start. The evidence
below shows the original does not let it block characters, so bare Invisible quads are left out (`LevelCollisionBuilder.IsBareInvisible`).
Sources: our quad readers, OniSplit's XML of `level1_Final` (`BINACJBO*.xml`, `ONLVEnvWarehouse.xml`) and the shipped
level scripts `IGMD/EnvWarehouse/warehouse_training_scripts.bsl` (AE and vanilla quads identical).

- **Quad 927** (AE = vanilla): flags `Invisible | Vertical` only, texture `NONE`, ObjectId −1 (no object, so no script
  can toggle it). A one-sided 146 × 69-unit plane at z = −194.3, x −1173.7…−1027.7, y −340.0…−271.2, normal +z (from
  corners 0,1,2). The hall's walls are at x −1173 and −1029, its floor at −340 and its wall trim at −270: the quad seals
  the training hall wall to wall, floor to ceiling. The player start is at (−1101.0, −340, −126.3) facing 172°, so the
  quad is 68 units (6.8 m) straight ahead.
- **The training needs the player beyond it.** `train_movement` makes her walk to console 10 (`CONS` 9131 at
  (−1063.6, −340, −299.5), z beyond the quad) and then run the lit track t1…t17 around the hall: trigger volume centres tv1…tv5
  lie at x ≈ −1050 from z −206 to −89 and tv9…tv14 at x ≈ −1173 from z −118 to −265, so the track crosses z = −194 in
  both directions; tv15…tv17, `tv_train_door` and `tv_end` are all past it. A collider there (one-sided either way)
  would make level 1 unbeatable.
- **The other two bare Invisible planes in the training area are the forcefields.** Quad 3511 (x = −1023.5,
  z −397.5…−314.1, y −321.8…−282.9) coincides with the three `forcefield_e01` particles tagged `forcefield1`
  (x = −1023.8, z −389…−320, y −319.8); quad 241 (x ≈ −1025, z −548…−463, y −300…−259) with the `forcefield2` particles
  (x = −1024.6, z −544…−467, y −295). The script stops them (`particle forcefield1 do stop` in `train_jump`,
  `particle forcefield2 do stop` in `train_crouch`) and then sends her through: `tv_train_crouch`
  (centre (−1057.7, −321, −396.4)) lies past quad 3511 and `tv_train_fighting` (centre (−1022.2, −297.8, −545.0)) sits on quad 241's plane. Gunk cannot be switched
  off, so these planes never block characters; whatever stops her before the forcefields go down is not this gunk.
- **Not the lasers.** Level 1's moving lasers are three `TRIG` objects (`trigger_long`, ids 8775/8778/8779, PingPong,
  speed 0.5) at (−1031.8, −310/−305/−300, −445.0), switched on by `trig_activate 1…3` in the slide lesson ("try sliding
  beneath these moving laser sensors"), 25 m past quad 927. AGQG's ObjectId reads as `type << 24 | BINA object id`: level 1's 21
  type-13 quads carry exactly the three TRIG ids (7 each), so type 13 = `TRIG` (types 3, 5 and 15 match DOOR, FURN and
  CONS ids; not checked further). Their gunk is the emitter boxes (`EYE`, 7 quads each, visible, colliding like
  any wall fixture); the beams are runtime, not gunk.
- **Criterion.** The only flag difference between quad 927 and the designers' blocker boxes
  (`Invisible | NoObjectCollision [| Impassable | Furniture]`) is NoObjectCollision; collision depends on the flags, so
  every quad with 927's flags must be passable. Over all 14 levels (AE = vanilla) 219 quads are Invisible without
  NoObjectCollision, Stairs or Impassable, and **all 219 carry exactly the flag set `Invisible`** (plus the derived
  Horizontal/Vertical/Triangle/projection bits): level 1: 9 (the three above and a 9 × 16 × 525-unit box around the
  `FORK2_4` overhead rail at x 3…12, y 50…66), 4: 2 (planes across a road at x = −1114 and 1354), 8: 6 (a box), 12: 45 (5
  planes + 40 `RT_GREY_FILLER` box sides), 14: 11, 18: 141 (140 `COLLISION` plates 0.55 units thick that belong to
  `TRIG` objects, 1 plane), 19: 5. Kept on purpose: Invisible + Stairs without NoObjectCollision (hidden ramps, levels 8
  and 18; visible collidable steps lie under them) and Invisible + Impassable (level 3: 1, level 9: 42 floor patches,
  coplanar with visible collidable floor), which the evidence does not cover.
- Open: `env_show 2010/2011/2012` in the training script hides something with those ids; no OBOA ScriptId, BINA tag or
  gunk ObjectId in level 1 carries them, so what (if anything) physically blocks the forcefields stays unknown.

## 5. Character physics constants (ONCC)

ONCC has no collision radius, height, step height or slope limit. Its "air" block and a few related fields:

| Offset | Type | OniSplit name | konoko_generic (AE = vanilla) | Meaning (wiki / our reading) |
|---|---|---|---|---|
| 0x08 | float | FallGravity | 0.55 | Wiki: only used to predict mid-air hits; not the real gravity. |
| 0x0C | float | JumpGravity | 0.06 | Real gravity, units/tick² (0.06 × 60² × 0.1 m = 21.6 m/s²). |
| 0x10 | float | JumpStartVelocity | 1.1 | Initial upward speed of a jump, units/tick (6.6 m/s). |
| 0x14 | float | MaxVelocity | -4.0 | Terminal fall speed, units/tick (24 m/s). |
| 0x18 | float | JetpackAcceleration | 0.03 | Extra upward acceleration while jump is held. |
| 0x1C | uint16 | FramesFallGravity | 7 | Mostly unused (wiki). |
| 0x1E | uint16 | JetpackTimer | 20 | Ticks the jump button can be held for extra height. |
| 0x20 | float | MaxNoDamageFallingHeight | 45 | Falls below this do no damage (4.5 m). |
| 0x24 | float | MaxDamageFallingHeight | 135 | Falls above this kill; linear damage in between. |
| 0x28 | link | Shadow texture | `TXMPshadow1` | then 0x2C–0x3C floats 12, 8, 6, 4.5, 3; 0x40/0x42 uint16 48, 48 |
| 0x44 | float | JumpDistance | 25 | AI jump planning. |
| 0x48 | uint8 | JumpHeight | 22 | AI jump planning (units). |
| 0x49 | uint8 | JumpDistanceSquares | 6 | AI jump planning. |
| 0xC58 | uint32 | Health | 200 | Base health (fall damage scale). |
| 0xC5C | uint32 | FeetBones | 0x48 | Bits 3 and 6: LeftFoot, RightFoot (OniSplit). |
| 0xC60 / 0xC64 | float | Min/MaxBodySizeFactor | 1.0 / 1.0 | Random body scale. |

Hex at 0x08 (identical in AE level0 and vanilla levels 1, 3, 9):
`cd cc 0c 3f 8f c2 75 3d cd cc 8c 3f 00 00 80 c0 8f c2 f5 3c 07 00 14 00 00 00 34 42 00 00 07 43`.

Derived: a tapped jump rises 1.1² / (2 × 0.06) ≈ 10 units (1 m) in ≈ 18 ticks; holding jump for the full 20 ticks
(net gravity 0.03) rises ≈ 16 units by tick 20 and ≈ 18 units at the apex. Terminal speed is reached ≈ 67 ticks after falling from rest.

## Reproduce
Flag counts, stair and door measurements and the AGQC/octree checks were made with throwaway Python readers over
`Oni/AE/GameDataFolder` and `Oni/GameDataFolder` (`levelN_Final.dat`, `level0_Final.dat`) following
`dat-container.md`; no new OniSplit exports were needed (the existing level 1 XML was used for cross-checks).
