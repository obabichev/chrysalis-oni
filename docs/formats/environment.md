# Level environment (ONLV, AKEV and its arrays)

Offsets count from the instance start, including the 8-byte instance header. Verified against AE and
vanilla `level1_Final.dat` and OniSplit's XML export (2026-10-12).

## ONLV: level descriptor (one per level file; none in level0)
| Offset | Type | Meaning |
|---|---|---|
| 0x08 | char[64] | level name, e.g. `EnvWarehouse` |
| 0x48 | link | AKEV |

## AKEV: environment (one per level file)
| Offset | Type | Meaning |
|---|---|---|
| 0x08 | link | PNTA points |
| 0x0C | link | PLEA planes |
| 0x10 | link | TXCA texture coordinates |
| 0x14 | link | AGQG quads |
| 0x18 | link | AGQR quad render info |
| 0x1C | link | AGQC quad collision (unused) |
| 0x20 | link | AGDB debug (unused) |
| 0x24 | link | TXMA textures |
| 0x4C | float[3] | bounding box min |
| 0x58 | float[3] | bounding box max |
Later fields (BNV, BSP, octree, door frames) are not needed for rendering.

## Arrays
| Tag | Count at | Data at | Element |
|---|---|---|---|
| PNTA | 0x3C | 0x40 | float[3] position (bounding box and sphere before the count are unused) |
| TXCA | 0x1C | 0x20 | float[2] UV |
| TXMA | 0x1C | 0x20 | link to TXMP (often a placeholder resolved in level0) |
| AGQR | 0x1C | 0x20 | uint16 index into TXMA + uint16 (always 0 so far) |
| AGQG | 0x1C | 0x20 | 56-byte quad, below |

## AGQG quad (56 bytes)
| +Offset | Type | Meaning |
|---|---|---|
| 0x00 | int32[4] | PNTA indices |
| 0x10 | int32[4] | TXCA indices |
| 0x20 | uint32[4] | baked vertex light, `0x00RRGGBB` (OniSplit prints "R G B 0") |
| 0x30 | uint32 | flags (below) |
| 0x34 | int32 | object id (-1 = none) |

Triangles have flag `Triangle` and repeat the third corner in the fourth slot. Render corners 0,1,2 only.
Quads are split into (0,1,2) and (0,2,3).

### Flags (bit → OniSplit name)
`0x1` DoorFrame · `0x2` Ghost · `0x4` StairsUp · `0x8` StairsDown · `0x10` Stairs · `0x40` Triangle ·
`0x80` Transparent · `0x200` TwoSided · `0x800` NoCollision · `0x2000` Invisible · `0x4000` NoObjectCollision ·
`0x8000` NoCharacterCollision · `0x10000` NoOcclusion · `0x80000` Horizontal · `0x100000` Vertical ·
`0x800000` NoDecals · `0x1000000` Furniture · `0x2000000` ProjectionBit0 · `0x4000000` ProjectionBit1 ·
`0x8000000` SoundTransparent · `0x10000000` Impassable.
The viewer skips `Invisible`, `Ghost`, `StairsUp` and `StairsDown` quads (`LevelGeometryBuilder.NotRendered`). In the
shipped levels every Ghost/StairsUp/StairsDown quad is textured `BLUEGRID02` (transparent, two-sided) or `NONE` (opaque):
they are editor/AI marker panels that the game never draws, and rendered they block corridors and stairwells
(AE level 1: 182 Ghost + 82 stair markers; screenshots `ae1-ghost-stairwell.png` → `ae1-ghost-stairwell-after.png`,
`ae1-stairs-marker-before.png` → `ae1-stairs-marker-after.png`). `Transparent` maps to alpha blending and `TwoSided` disables culling.

## Coordinates (verified in the viewer, 2026-10-12)
Judged by Claude from viewer screenshots of AE level 1 (EnvWarehouse); pending user review. Screenshots live in the
user-data folder (`oni-legal-data/screenshots/`), not in the repository.
- Up axis: Y. Handedness: Oni data is right-handed like Godot → `OniSpace.MirrorZ = false`. The Russian caution sign
  "ВНИМАНИЕ" and the "ЛЕСТНИЦЫ" stair sign (both faces) read left to right, not mirrored (`ae1-caution-front.png`,
  `ae1-signstair-front.png`, `ae1-signstair-back.png`).
- Winding: front faces are counter-clockwise in Oni data → `OniSpace.ReverseWinding = true` for Godot (clockwise front).
  Rooms show floors, walls and ceilings from inside, buildings show solid outer walls and roofs from outside, and
  one-sided boxes (the electrical box behind the caution sign) are closed from the front (`ae1-default.png`,
  `ae1-ghost-stairwell-after.png`, `ae1-caution-front.png`).
- Texture V: top origin (v = 0 is the first decoded row) → `OniSpace.FlipV = false`. Sign text is upright.
- Scale: 1 Oni unit ≈ 0.1 m (a standard doorway is 33 units tall and 30 wide) → `OniSpace.Scale = 0.1`. At this scale
  the AE level 1 doors are 3.3 m, desks 0.9 m, door keypads 0.42 m, the caution sign 0.43 m and floor-to-floor 5 m:
  Oni's architecture is oversized by about 1.2–1.6× against real-world sizes, but no single scale fits both doors
  (≈2 m would need 0.06, making desks 0.54 m) and furniture, so the round 0.1 stays.
  **Settled in milestone 2 with Konoko** (spec §8.11): her idle frame 0 mesh spans 17.1 units from sole to crown with
  her feet on the floor point (`Konoko_idle_is_about_17_units_tall`), i.e. 1.71 m, and the TRAM position track's
  precomputed toe-to-head height is 18.31 units (1.83 m). A 1.7–1.8 m woman next to 3.3 m doors confirms 0.1.
- Baked vertex light is applied ×1 (`LevelBuilder.VertexLightScale`). The quad light values already use the full range
  (AE level 1: mean brightest channel 118, max 255, about 48% of corners at 128 or above); ×2 would clip almost half
  the level to white. At ×1 lit interiors already reach near-white (AE level 6 default view).

## OniSplit XML export (reference for the differential test)
In `AKEV*.xml` (`AGQG` quads) OniSplit writes vertex colours as `R G B A`, but omits the alpha component when it is
255 (`207 207 207` means alpha 255). The test reader (`OniSplitEnvironmentXml`) normalises that before comparing.
