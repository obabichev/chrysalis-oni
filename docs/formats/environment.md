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
The viewer skips `Invisible` quads. `Transparent` maps to alpha blending and `TwoSided` disables culling.

## Coordinates
Oni is Y-up; level bounds in the AE warehouse are roughly -2148..1053 (X), -400..540 (Y), -1638..1563 (Z).
Handedness, winding and scale are settled in the viewer (Task 10) and recorded here.

## OniSplit XML export (reference for the differential test)
In `AKEV*.xml` (`AGQG` quads) OniSplit writes vertex colours as `R G B A`, but omits the alpha component when it is
255 (`207 207 207` means alpha 255). The test reader (`OniSplitEnvironmentXml`) normalises that before comparing.
