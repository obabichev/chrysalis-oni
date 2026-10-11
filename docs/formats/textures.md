# Textures (TXMP)

Offsets count from the instance start including the 8-byte header. A TXMP instance is 192 bytes.

| Offset | Type | Meaning |
|---|---|---|
| 0x08 | 128 B | unused here (zero in the data we have) |
| 0x88 | uint32 | flags |
| 0x8C | uint16 | width |
| 0x8E | uint16 | height |
| 0x90 | uint32 | pixel format |
| 0x94 | link | TXAN animation (frames), 0 = none |
| 0x98 | link | environment map TXMP, 0 = none |
| 0x9C | uint32 | offset of the pixels in the `.raw` file |
| 0xA0 | uint32 | offset in `.sep` (0 in all PC data; Mac only) |

Pixels: the top mip level comes first, followed by smaller levels when `HasMipMaps` is set. We decode only the
top level and let the engine generate mipmaps.

## Pixel formats (counts across both data sets)
| Value | Name | Bytes/pixel | Decoding |
|---|---|---|---|
| 0 | BGRA4444 | 2 | b = bits 0–3, g = 4–7, r = 8–11, a = 12–15 |
| 1 | BGR555 | 2 | b = 0–4, g = 5–9, r = 10–14, opaque (bit 15 ignored) |
| 2 | BGRA5551 | 2 | like BGR555, bit 15 = alpha (0 or 255) |
| 8 | BGRX8888 | 4 | bytes B, G, R, X; X ignored, opaque |
| 9 | DXT1 | 0.5 | standard BC1, including 3-colour + transparent-black blocks |
Most common: BGR555 (~10,600), then BGRA4444 (~1,800). DXT1 and 32-bit are rare (sky boxes and a few others).

## Channel expansion
We use bit replication (`v5 << 3 | v5 >> 2`, `v4 << 4 | v4`), so full intensity is 255. OniSplit shifts only
(`v5 << 3`), giving 248 at most. The differential test therefore compares 16-bit formats at source
precision, 32-bit exactly, and DXT1 within ±8.

## Flags
`0x1` HasMipMaps · `0x4` DisableUWrap · `0x8` DisableVWrap · `0x400` AdditiveBlend. `0x1000` is set on almost
every texture (meaning unknown). Other bits seen: `0x10, 0x40, 0x100, 0x200, 0x4000, 0x8000, 0x10000, 0x20000`
(animation and effects, not needed in milestone 1).
