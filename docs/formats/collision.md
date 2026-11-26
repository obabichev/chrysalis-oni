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
| 0x20 | (Jelloed) | 0 | 0 | Runtime only: the camera marks the quads between it and the player see-through [L]. No quad of either data set carries it (measured 5b-1); it is not a force-field flag. |
| 0x40 | Triangle | 6,779 | 123,886 | Geometry only. |
| 0x80 | Transparent | 410 | 7,072 | Rendering only. |
| 0x100 | (DrawFlash) | 0 | 0 | Unused. |
| 0x200 | TwoSided | 1,230 | 9,798 | Rendering (no culling). Invisible blockers are almost all one-sided (§4.4). |
| 0x400 | (Trigger) | 0 | 0 | Unused. |
| 0x800 | NoCollision | 1,166 | 13,741 | Nothing collides (characters, objects, particles). Doors' baked slabs, cables, `BLACKNESS` backdrops, danger zones. |
| 0x1000 | (FlashState) | 0 | 0 | Unused. |
| 0x2000 | Invisible | 1,169 | 19,882 | Never drawn, **but collides** unless NoCollision is also set: `COLLISION` blocker boxes, stair ramps in most levels, `NONE` panels (some of them script-switched barriers, §4.1). |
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
| 9 | Invisible | `NONE` | yes (quad 927 hidden at level start, §4.1) |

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
| 0x28 | AKVA | 116 | 240 | BNVs (navigation volumes) for AI pathfinding; flags 0x1 sloped floor/stairs, 0x2 spiral, 0x4 room, 0x8 no AI, 0x10 gridless. Layout and grids: `ai.md` §5. |
| 0x2C | AKBA | 28: plane, first/last adjacency | 1,440 | BNV sides (planes) and their portal adjacencies. |
| 0x30 | IDXA | 4: int32 quad index | 987 | Quad group list: quads that belong to a script group. |
| 0x34 | IDXA | 4: int32 group id | 987 | Quad group ids, parallel to 0x30: the id `env_show`/`env_anim` take. |
| 0x38 | AKBP | 12: plane, back, front | 1,440 (uint16 at 0x1E) | BSP nodes: point-in-BNV test. |
| 0x3C | ABNA | 16: quad, plane, front, back | 465 | BSP over the transparent quads (all 465 are Transparent): draw-order sorting. |
| 0x40 | AKOT | links (below) | — | Octree for ray and collision queries. |
| 0x44 | AKAA | 12: BNV, quad, flags | 528 | Ghost-quad → BNV adjacency (pathfinding; `ai.md` §5). |
| 0x48 | AKDA | 52 | vanilla 101, AE 0 | Door frames. Empty in AE level 1. |

### Quad script groups (AKEV 0x30 / 0x34)
Two IDXA (count at 0x1C, int32 elements at 0x20) of equal length: element *i* of 0x30 is a quad index, element *i* of
0x34 its script group id. OniSplit names them QuadGroupList and QuadGroupId (`AKEVEnvWarehouse.xml`, IDXA #1508 and
#1515). Verified in all 14 levels of both data sets (link tags and equal counts at these offsets; AE = vanilla):
L1 987, L2 140, L3 401, L4 393, L6 877, L8 1,070, L9 348, L10 64, L11 0, L12 18, L13 71, L14 198, L18 754,
L19 2,926 entries. Level 1 starts 241 → 2012, 927 → 2010, 3058 → 3003. This is separate from AGQG's ObjectId
(+0x34 of a quad, `type << 24 | BINA object id`, e.g. type 13 = TRIG: level 1's 21 type-13 quads carry exactly the
three TRIG ids 8775/8778/8779, 7 each).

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
`DoorFrame | Ghost | StairsUp | StairsDown | NoCollision | NoCharacterCollision` (mask `0x880F`), **and** it is not an
`Invisible` quad whose script group the level's start script hides (§4.1).
Do **not** exclude `Invisible`, `Stairs`, `Furniture`, `Impassable`, `NoObjectCollision`, `Transparent` or `TwoSided`.
This differs from `LevelGeometryBuilder.NotRendered`: Invisible quads collide but are not drawn; NoCharacterCollision
quads are drawn but do not collide. By the mask, AE level 1: 23,084 of 32,089 quads collide (level 19: 23,944 of
31,956); at level start 1 of them (level 19: 5) is hidden.

- Triangulate exactly as for rendering (Triangle flag → corners 0,1,2; quad → (0,1,2), (0,2,3)), same `OniSpace`.
- Enable back-face collision (one-sided shells must not be passable from behind), except for the invisible one-sided
  walls, which are one-way gates (§4.4).
- Stairs need nothing special: the ramp is the floor. Floor max angle 60° (the data's own Horizontal/Vertical split);
  step-up of about 4 units (0.4 m) covers the level 19-style collidable treads and kerbs.
- Doors: the baked door slabs and frame fillers are NoCollision, and door openings carry only Ghost quads, so with
  doors out of scope openings are **open**. Check: DoorFrame+Ghost panels with a character-collidable wall-like quad centred inside
  the opening (1.5-unit margin): level 1 23/129, 3 6/102, 4 9/22, 9 0/34, 14 5/83, 19 1/62. Not inspected yet whether
  these are jambs caught by the margin, non-door ghosts, or real blockers; the walk checks will tell. Typical openings
  30×33 and 24×30 units (W×H), so a capsule up to ~10 units wide passes.
- AGQC, the BNV/BSP data and the octree are not needed: Godot builds its own acceleration structure.

### 4.1 Script groups hidden at level start

Some quads belong to a script group (§3) that the level scripts switch with `env_show <group> <0|1>`; a hidden group
is taken to be neither drawn nor collided with (level 1's training needs the player past quad 927, below). The initial collision mesh
leaves out the **`Invisible`** quads whose group the level's start script hides (`LevelStartScript`,
`LevelCollisionBuilder.Build(env, hiddenAtStart)`). Visible quads of such groups keep colliding (and are drawn), so what
is drawn is what collides: `main()` often hides a group and then starts an intro cutscene, which the rule does not
follow, that shows it again before the player gets control. Level 8: `tctf_main.bsl` runs `env_show 321..325 0`, then
`Cut01` ends with `env_show 321..325 1` (`tctf_cutscene.bsl`, "show door gunk"); groups 323–325 are a closed door wall
16 m from the player start. Level 9: groups 100–104 are shown again by the forked `intro` (`power_cutscene.bsl`).
Level 18: groups 171–174 are shown again in `tctf_ii_cutscene.bsl` and `tctf2.bsl`.

**Locating the start script.** The level's story scripts (bsl.md §1): the folder `IGMD/<level name>` under the
GameDataFolder (ONLV name, compared case-insensitively: `tctf_II` → `tctf_ii`), unless an optional AE installer mod
replaced it (then the installer's core packages), then the first `*.bsl` in file-name order that defines `func [type] main(...)`
(headers may span lines, e.g. `func void` / `main(` / `void)` in compound). Found for all 14 levels in both data sets;
the installed file differs only for level 12 (the measured AE install's Mukade Spasm mod `spasm.bsl`, vanilla
`roof_main.bsl`) and 14 (its Truth of the Uncle mod `main.bsl`, vanilla `neuro_main.bsl`); both resolve to vanilla's. No folder or no `main` → nothing is hidden, and the viewer's level line says `no start script`.

**Rule.** `#` comments are removed; in `main`'s body only statements at brace depth 1 count (anything inside `if`/`else`
or other blocks is ignored), split at newlines and `;`, up to the first top-level `sleep`. Each literal
`env_show <int> <0|1>` among them is applied in order; groups whose last value is 0 are hidden.

**Level 1.** `warehouse_main.bsl` `main()` runs `env_show 2010 0`, hiding quad 927 (`Invisible | Vertical`, `NONE`,
146 × 69 units at z = −194.3, wall to wall across the start hall, 6.8 m ahead of the player start). The training
script re-shows it (`env_show 2010 1`, `warehouse_training_scripts.bsl` line 1105) to fence the later fight, so it is a
real, switched barrier. Quad 3511 (group 2011) and quad 241 (group 2012) are the forcefield1/forcefield2 barriers: they
coincide with the `forcefield_e01` particles of those tags and are dropped with `env_show 2011 0` (lines 789, 840, 867)
and `env_show 2012 0` (line 1056) when the lessons end; at level start they collide. Level 1's moving lasers are a
different thing: three TRIG `trigger_long` objects (8775/8778/8779) at (−1031.8, −310/−305/−300, −445.0), switched on by
`trig_activate 1…3` in the slide lesson; their gunk is the emitter boxes, the beams are runtime.

**Hidden at start per level** (colliding invisible quads left out; AE = vanilla): L1 1 (quad 927, group 2010), L19 5
(group 915), every other level 0. The groups `main()` hides (L2 555, L3 776/777, L4 10–12, L8 321–325/601/602, L9
100–104/802/822, L10 778, L12 31/41, L18 171–174, L19 151–159/251–259/401–409/911/914–916) otherwise hold only visible
or non-colliding quads. Before this restriction 3,036 colliding quads were left out (L2 12, L3 1, L8 64, L9 268, L10 3,
L12 4, L18 614, L19 2,069), 3,016 of them visible.

**Not covered.** Groups hidden or shown later (cutscenes, `if` branches, after a `sleep`, e.g. level 8 group 444 in
`tctf_cutscene.bsl`) are not tracked; that needs the script runtime. The same groups also hide render geometry; the
renderer still draws every quad (a later milestone applies the visibility there too), which for visible quads now
matches collision.

### 4.2 Shot geometry (milestone 4b, R-ShotGeometry)

Shots (particles) use a second mesh: every quad except `Ghost`, `StairsUp`, `StairsDown`, `NoCollision` and
`Invisible` (mask 0x280E; `DoorFrame` quads always carry one of these). So visible `NoCharacterCollision` detail
(stair treads, console and bin detail, cover crates' detail) stops shots, and the invisible `COLLISION` blockers and
ramps let them through: what is drawn and solid stops a shot, nothing invisible does. Quads are triangulated as in §4;
each triangle keeps its quad's texture name without the `TXMP` prefix, in its exact case, for the texture → material
table (`BINA DBMT`, case-sensitive, particles.md §1.6). Measured (AE = vanilla): level 1 has 52,677 shot triangles
(41,837 character triangles), every one named, 52,271 on textures DBMT lists; every level has 85% or more listed and 9
to 16 distinct materials; the rest are Default. In Godot the mesh is a second two-sided concave body on its own physics
layer (`LevelBuilder.ShotLayer`), queried only by `GodotCollisionWorld.Cast`; the ray's `face_index` is the triangle
index (Godot 4.7's default physics reports it).

### 4.3 Sight geometry (milestone 5b-1, R-SightGeometry)

AI sight uses a third mesh. The original's sight ray skips invisible, transparent and broken-glass quads [L] and, like
every octree ray, never meets the portal panels (§3); so the sight set is every quad except `Ghost`, `StairsUp`,
`StairsDown`, `Transparent` and `Invisible` (mask 0x208E, `LevelCollisionBuilder.NoSightCollision`). Unlike shots,
drawn `NoCollision` quads (the `BLACKNESS` fills and the cables) stop sight. Pieces: a door's quads always block (the
piece switch opens it), a breakable glass pane never does (all of them are `Transparent` anyway), script groups by the
mask; hidden pieces stop nothing, as for shots. No triangle keeps a texture name.

**Force fields.** Level 1's forcefield1/forcefield2 barriers, quads 3511 (`Invisible | Vertical | ProjectionBit0 |
ProjectionBit1`) and 241 (`Invisible | Vertical | ProjectionBit0`), are invisible: they stop Konoko (§4.1) but neither
shots nor AI sight, in the original as here. Bit 0x20 (§1) is not a force-field flag and no quad has it.

**Measured** (AE = vanilla, `LevelCollisionRealDataTests`): level 1 has 51,150 static sight triangles and 3,320 in 113
pieces (shots: 50,893 + 3,356), level 2 34,865 + 660 in 29 pieces (shots: 34,581 + 744); every level's door pieces are
in the sight set and none of its glass panes (level 1's 18 `GLASS_TARGET_BREAK` panes). In Godot the mesh is a third
two-sided concave body on its own physics layer (`LevelBuilder.SightLayer` = 8), queried only by
`GodotCollisionWorld.CastSight`; its piece shapes switch with the character and shot shapes.

### 4.4 One-way walls (play-through 4, R-OneWayWall)

Most invisible blockers are **one-sided** in the data (AE level 1: all 1,067 colliding `Invisible` quads lack
`TwoSided`; the blocker boxes are closed boxes facing out). Level 13 (`dream_lab`) shows that the original lets a
character through such a quad from behind: after the intro hides the bedroom wall (groups 200, 201, 227, 999), the way
west to Muro is spanned wall to wall by quad 3704 (`Invisible | NoObjectCollision | Vertical`, `NONE`, x = 934.3,
z 103.7–211.7, y 90.9–163.9) and further on by quad 3679 (same flags, x = 847.6, beside Muro's wall group 1010). Neither
is in a script group (no `env_show` can drop them), both face west, away from the player start, and the story goes
through them: past 3704 the volume `trigger_volume_07` runs `murofog` (walls 201 behind her and 999 ahead go up; the fight
with Muro), `murodeath` drops 999 and 1010, past 3679 the volume `thewall` runs `bring_the_wall` (1010 comes back behind
her). They are one-way gates that keep her from walking back (**inferred** from the data; same in vanilla). With
two-sided collision she stood at x 938 after the intro and the level was locked (play-through 4).

**Rule.** A static quad that collides (§4) and is `Invisible` and `Vertical` but not `TwoSided` goes to
`LevelCollision.OneWayFaces` instead of `Faces` (still counted in `QuadCount`): in Godot a second concave shape of the
level body with `BackfaceCollision = false`, so a character coming at its front is stopped and one coming from behind
passes. **Original vs modern:** the original's character collision is presumably one-sided for every quad; we keep
drawn walls, floors and ramps two-sided (no falling or walking through a shell seen from behind, which no route needs)
and invisible floors two-sided too. Pieces (doors, script groups, glass) stay two-sided: level 1's force fields and
partition are invisible one-sided group quads that must hold either way while shown. Recommendation: keep this split.
Test: `LevelCollisionRealDataTests.Level_13_way_to_Muro_is_barred_only_by_one_way_walls_met_from_behind`.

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

## 6. Milestone 3 implementation and findings

- **Mesh.** §4's rule (mask 0x880F, minus the invisible quads whose script group `main()` hides at start, §4.1) is
  `LevelCollisionBuilder`; one static body per level with one concave shape whose back faces collide. Collision
  triangles per level at start (AE = vanilla, from `scripts/viewer-smoke.sh`): 1: 41,837 · 2: 23,816 · 3: 39,340 ·
  4: 26,827 · 6: 43,859 · 8: 56,802 · 9: 55,340 · 10: 46,184 · 11: 37,529 · 12: 47,094 · 13: 8,564 · 14: 40,601 ·
  18: 57,439 · 19: 41,495.
- **Character.** A capsule of radius 3.5 whose bottom floats 4 units (the step-up height) above the feet, swept with
  Godot's `MoveAndCollide` and slid along what it hits. Floor: five downward rays over the 3×3-unit foot square (§3),
  the highest hit with `|normal.y| ≥ 0.5` (60°) within 4 units above or below the feet. Landing tests the whole
  segment the feet travelled in the tick, so no fall speed can pass through a floor (the terminal speed, 4 units per
  tick, equals the step-up height).
- **Stairs.** From the foot of AE/vanilla level 1's warehouse stairs (32° ramp, quad 2897) she climbs the full 25 units
  without leaving the ground (`scripts/walk-check.sh`, "stairs" line). On the ramp her feet stay within one riser of
  the visible treads (2026-10-12 screenshot: feet y 3.5 at z −538, on the second tread).
- **Walk checks.** In all 14 levels of both data sets she stands, runs 3 s, jumps and stops with 0 ticks inside level
  geometry and 0 grounded ticks without a floor, and ends on a floor. The longest fall is 16.2–17.0 units everywhere
  except level 11 (28.6): there the run goes up the right edge of the lower stair flight and the jump carries her over
  its low outer side panel into the gap between the stairs and the glass façade, onto the ground floor (y 0, the start
  height). Screenshots with `--collision` show her outside the panel; it is a ledge drop, not a fall through a floor.
- **Level 1 start hall.** Quad 927 (`Invisible | Vertical`, `NONE`, group 2010, wall to wall at z = −194) is left out
  at start (§4.1), so she runs through the hall; the forcefield quads 3511 (group 2011) and 241 (group 2012) collide
  until the training script drops them, which needs the script runtime (milestone 5).
- **Not covered.** Groups switched later by scripts (forcefields, the level 18/19 vehicles that move with `env_anim`),
  doors and moving objects. Visible quads of groups hidden at start are drawn and collide; only invisible ones (level 1
  quad 927, level 19 group 915) are left out.

## Reproduce
Flag counts, stair and door measurements and the AGQC/octree checks were made with throwaway Python readers over
`Oni/AE/GameDataFolder` and `Oni/GameDataFolder` (`levelN_Final.dat`, `level0_Final.dat`) following
`dat-container.md`; no new OniSplit exports were needed (the existing level 1 XML was used for cross-checks).
