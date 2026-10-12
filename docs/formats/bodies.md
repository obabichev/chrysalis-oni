# Character bodies (TRBS, TRCM, TRGA, TRTA, TRIA, M3GM and its arrays)

Offsets count from the instance start, including the 8-byte instance header. Verified against Konoko's body
(`TRBSkonoko_body_high`) in AE `level0_Final.dat` (#13930) and vanilla `level1_Final.dat` (#1179), against
OniSplit's DAE exports of both, and by whole-file scans of every `TRBS`/`M3GM` in both files (2026-10-12).
Sources: the oni2.net wiki (OBD pages), OniSplit v0.9.95 exports, our own hex dumps. Written in our own words.

## Chain
`ONCC` → `TRBS` (5 detail levels) → `TRCM` (one body at one detail level) → `TRGA` (19 `M3GM` links),
`TRTA` (19 offsets), `TRIA` (hierarchy). Textures do **not** come from here: `ONCC` → `TRMA` (19 `TXMP` links,
same part order). Every body-part `M3GM` has a null texture link (8,170 parts in AE level0, 2,850 in vanilla level1).

Vanilla fills padding and unused fields with `AD DE` (0xDEAD); AE fills them with zeros. Otherwise the Konoko
bytes (TRTA, TRIA order, all M3GM arrays) are identical in both sets.

## TRBS: body set (32 bytes)
| Offset | Type | Meaning |
|---|---|---|
| 0x08 | link[5] | TRCM, lowest detail first: 0 xlow, 1 low, 2 med, 3 high, 4 xhigh |

**Use index 4.** In every TRBS of both sets, index 4 has the most triangles (ties allowed). Links are often shared:
80 of 86 AE bodies (29 of 30 vanilla) repeat a TRCM in several slots, e.g. CopfemA1 = `[a, a, a, b, b]`.
Konoko's vanilla source names (`Kon002_xlow.mme` … `Kon002_xhigh.mme`) confirm the order.

## TRCM: body at one detail level (128 bytes)
| Offset | Type | Meaning |
|---|---|---|
| 0x08 | uint32 | unused (0) |
| 0x0C | uint16 | part count, always 19 |
| 0x0E | uint16 | padding |
| 0x10 | char[64] | source model name, e.g. `Kon002_xhigh.mme` (vanilla only; zeroed in AE) |
| 0x50 | uint32[3] | runtime pointers (garbage in vanilla, 0 in AE), ignore |
| 0x5C | link | TRGA geometries |
| 0x60 | link | TRTA translations |
| 0x64 | link | TRIA hierarchy |

Vanilla also has three empty named TRCMs (`TRCMbip_konoko`, `_comguy`, `_shinatama`: count 0xDEAD, null links)
that no TRBS uses; AE has none. Ignore them.

TRTA and TRIA are shared between detail levels, but not always: Konoko's `high` (index 3) uses its own TRTA while the
other four share one. Always take TRGA, TRTA and TRIA from the **same** TRCM.

## TRGA, TRTA, TRIA, TRMA: per-part arrays
All four have padding at 0x08–0x1D, a uint16 count at **0x1E** (always 19) and elements from **0x20**.

| Tag | Element | Meaning |
|---|---|---|
| TRGA | link (4 B) | M3GM of the part |
| TRTA | float[3] (12 B) | rest offset of the part from its parent, in the parent's frame (Oni units) |
| TRIA | 4 × uint8 | parent, first child, next sibling, unused (`DE` vanilla, `00` AE) |
| TRMA | link (4 B) | TXMP of the part (listed here for the part order; see the TRMA notes) |

## Part order (index: OniSplit DAE node name, wiki name)
| # | Node | Wiki | Parent | | # | Node | Wiki | Parent |
|---|---|---|---|---|---|---|---|---|
| 0 | pelvis | pelvis | root | | 10 | head | head | 9 |
| 1 | left_thigh | left thigh | 0 | | 11 | left_shoulder | left shoulder | 9 |
| 2 | left_calf | left shin | 1 | | 12 | left_biceps | left upper arm | 11 |
| 3 | left_foot | left foot | 2 | | 13 | left_wrist | left forearm | 12 |
| 4 | right_thigh | right thigh | 0 | | 14 | left_handfist | left hand | 13 |
| 5 | right_calf | right shin | 4 | | 15 | right_shoulder | right shoulder | 9 |
| 6 | right_foot | right foot | 5 | | 16 | right_biceps | right upper arm | 15 |
| 7 | mid | abdomen | 0 | | 17 | right_wrist | right forearm | 16 |
| 8 | chest | chest | 7 | | 18 | right_handfist | right hand | 17 |
| 9 | neck | neck | 8 | | | | | |

## Hierarchy (TRIA)
Build parents from the **child/sibling links**: for each part `p`, follow `c = firstChild[p]`, then `c = sibling[c]`,
setting `parent[c] = p`, until the value is 0. Value 0 means "none" in both fields (part 0, the pelvis, is never a
child or sibling). Every index-4 TRIA in both sets gives the parents listed above, and its parent byte agrees
(the pelvis stores 0 as its own parent). Do not trust the parent byte in general: the xlow TRIA of the `bd_1`..`bd_5`
bodies has parent 0 everywhere and cuts the chain at the abdomen (child 0). Those are never index 4, so they
do not matter for us, but the child/sibling rule handles them anyway.

## Rest pose
A body has **no rest rotations**: the rest transform of part `i` relative to its parent is a pure translation by
`TRTA[i]`, and the world rest position is the sum along the chain. Animations (`TRAM`) supply each part's rotation;
the posed transform is `World[i] = World[parent] · Translate(TRTA[i]) · Rotate(q_i)` (rotation convention to be
confirmed by the TRAM survey).

The rest pose is not a standing pose. Each part's mesh lies along its own **+X** axis (bone length), with **+Z** to
the character's left (left thigh at z = +0.774, right at −0.774). With identity rotations legs, spine and arms all
point along +X and overlap: Konoko's feet are at x = 7.79, head at x = 5.75, hands at x = 10.25.
A recognisable figure needs a frame of an animation (e.g. idle frame 0).

Konoko (index 4, both sets) as a sanity value: thigh 3.916 + calf 3.871 to the ankle, abdomen 1.673, chest 1.299,
neck 1.834, head 0.946 (head mesh reaches 2.12 past the neck joint). Standing height is roughly 16–17 units
(feet to pelvis ≈ 8.5, pelvis to crown ≈ 7.9), i.e. about 1.65 m at 0.1 m/unit. Settle it from a posed frame.

## M3GM: geometry (64 bytes, real fields end at 0x2C)
| Offset | Type | Meaning |
|---|---|---|
| 0x08 | uint32 | flags, runtime only (always 0 in the files) |
| 0x0C | link | PNTA vertex positions |
| 0x10 | link | VCRA vertex normals (one per vertex) |
| 0x14 | link | VCRA face normals |
| 0x18 | link | TXCA texture coordinates (one per vertex) |
| 0x1C | link | IDXA triangle strips (indices into PNTA/VCRA/TXCA) |
| 0x20 | link | IDXA face-normal index per triangle (into the face-normal VCRA) |
| 0x24 | link | TXMP; null for every body part (non-character M3GMs such as doors use it) |
| 0x28 | link | unused (never set in either data set) |

PNTA, the vertex-normal VCRA and TXCA always have the same count (checked for all 6,264 M3GMs of AE level0 and all 2,246
of vanilla level1). A vertex is index `k` into all three.

## Arrays used by M3GM
| Tag | Count at | Data at | Element |
|---|---|---|---|
| PNTA | 0x3C (int32) | 0x40 | float[3] position. Before the count: 0x14 bbox min float[3], 0x20 bbox max float[3], 0x2C bounding sphere centre float[3], 0x38 radius float |
| VCRA | 0x1C (int32) | 0x20 | float[3] unit vector (all lengths 1.0 within 1e-4) |
| TXCA | 0x1C (int32) | 0x20 | float[2] UV |
| IDXA | 0x1C (int32) | 0x20 | uint32 |

## Triangle strips (first IDXA)
The list is a sequence of strips. An entry with bit 31 (`0x80000000`) set **starts a new strip**. The vertex index
is `entry & 0x7FFFFFFF` (no other high bits occur). Every strip has at least 3 entries, the very first entry is
always a start, and there are no degenerate triangles.

Inside one strip, with vertices `v0 v1 v2 v3 …` and `k` counting from 0 at the strip start, triangle `k` is
`(v[k], v[k+1], v[k+2])` for even `k` and `(v[k+1], v[k], v[k+2])` for odd `k` (the usual alternating strip).
Triangle count = entries − 2 × strips, and equals the second IDXA's count in every M3GM of both sets
(Konoko pelvis: 388 entries, 54 strips, 280 triangles).

**Front faces are counter-clockwise** (normal `(b − a) × (c − a)`), as for level quads, **but some meshes are stored
with the opposite winding.** The second IDXA gives triangle `t` its face normal `faceNormals[idx2[t]]`. Decoded as
above, all 280 pelvis triangles agree with their face normals, but in 7 of Konoko's 19 parts every triangle
disagrees (left thigh, left calf, left foot, left shoulder, left hand, right upper arm, right forearm; probably
parts mirrored in the modeling tool). Across all M3GMs about a third of triangles disagree, mostly whole meshes,
a few per triangle (58 agree + 2 disagree). Rule that reproduces OniSplit exactly: **after strip decoding, if
`dot((b − a) × (c − a), faceNormal) < 0`, swap two corners.** Face normals are not needed after that.

## OniSplit DAE (differential-test reference)
- Units and axes: `<unit meter="0.1">`, `Y_UP`. Coordinates are the raw Oni values, unconverted.
- One `<geometry>` per part, named `<node>_geometry` (names in the part table), in part order. Positions are
  **deduplicated** (pelvis: 142 positions vs 203 data vertices), normals and texcoords are not (one per data vertex).
  `<triangles>` use three index streams (vertex, normal, texcoord). Compare triangles by corner values, not indices.
- Texcoords are written as `(u, 1 − v)`; the data's `v` is the DAE's `1 − v`.
- Triangle order is the strip order; winding is corrected per face normal as described above. For a triangle flipped
  by that rule OniSplit may start at another corner (it writes b, c, a where we keep a, c, b): same triangle, same
  winding, so compare triangles up to a rotation of their corners.
- Nodes nest by the hierarchy; each has `translate` = TRTA (printed `%.6f`) and three identity `rotate`s.
- The ONCC export (`konoko_generic.dae`) contains the same geometry (index 4) plus materials linking the TRMA
  textures, saved as `images/<prefix>_<texture>.tga` (Konoko's prefix is `Iteration001`; meaning unknown).
- Our decoding matches every corner (position, normal, uv within 0.005, same winding) for Konoko index 4 in both sets.

## Reference exports
```bash
# AE level0: every M3GM and ONCC as Collada (~9 s); Konoko = konoko_body_high.dae (TRBS, index 4) and
# konoko_generic.dae (ONCC: same geometry + TRMA materials). The log lists missing TRAM names; harmless.
mono ~/dev/oni-legal-data/Oni/AE/Tools/OniSplit.exe -extract:dae \
  ~/dev/oni-legal-data/reference/ae/level0_Final/dae ~/dev/oni-legal-data/Oni/AE/GameDataFolder/level0_Final.dat
```
- Vanilla: the existing `-extract:xml` of `level1_Final` (`scripts/make-reference.sh`) already writes each TRBS as
  `TRBS<name>.xml` (5 links) plus one `TRBS<name>_TRCM<index>.dae` per distinct TRCM. Konoko's index 4 is
  `reference/vanilla/level1_Final/xml/TRBSkonoko_body_high_TRCM1605.dae`.
- `-extract:obj` also exists (M3GM and ONCC to OBJ), not used.

## TXMP wrap flags
`0x4` DisableUWrap and `0x8` DisableVWrap (OniSplit's names; its `-create:txmp` has matching `-nouwrap`/`-novwrap`).
A set bit means the texture does not repeat along that axis: clamp to edge. Clear means repeat. Counts over all
TXMPs: vanilla (all levels) 5,890 neither, 2,745 both, 86 V only, 5 U only; AE 2,950 / 900 / 23 / 5. **No texture
linked from any TRMA has either bit** (11,533 vanilla links, 2,356 AE), so for characters the flags change nothing;
they matter for level textures. The full flag list is in `textures.md`.
