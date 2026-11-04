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
(animation and effects, not needed in milestone 1). AdditiveBlend chooses the blend of level quads, decals and particles;
without it a texture is drawn with normal alpha (particles: `particles.md` R-Blend).

**Wrap (milestone 2).** A set `DisableUWrap`/`DisableVWrap` bit means clamp to edge along that axis (`Texture.RepeatU`,
`RepeatV`). Godot's `StandardMaterial3D` has one repeat switch for both axes, so the viewer clamps only when both bits
are set (2,745 vanilla / 900 AE textures); the 91 vanilla / 28 AE textures with a single bit keep repeating until
milestone 7 adds custom shaders. No texture linked from a `TRMA` sets either bit.

**Alpha of environment-mapped textures.** When a TXMP links an environment map (0x98), its alpha channel is the
reflection mask, not transparency: Konoko's face (`TXMPIteration001/KS_face`, BGRA4444) has alpha below 128 on 92% of
its pixels and disappears if alpha is treated as opacity. All 167 AE / 668 vanilla `TRMA` texture links with alpha have
an environment map (they also set flag `0x200`), none has alpha without one, and no level texture has an environment
map. Such textures render opaque (`Texture.AlphaIsOpacity` is false); reflections come with milestone 7.

## OniSplit reference exports (quirks the differential test compensates for)
`OniSplit -extract:tga` writes one file per texture name, with these deviations from the data itself:
- **Uncompressed TGAs have flipped rows.** OniSplit writes RLE (type 10) TGAs bottom-up as the header says, but its
  few uncompressed (type 2) files (10 of ~9,800: `MC_BLUE_BREAKGLASS`, `WH_CORRUGATEDRD_VERT`, `target11`,
  `target_5C`, `target_9C`, in both data sets) hold the rows top-down while the header still claims bottom-up.
  We verified this against the `.raw` pixels; `TgaReader` therefore treats type 2 as top-down.
- **File names.** `/` becomes `%2F`. Names are not case-sensitive on macOS/Windows, so when a later texture of the
  same file differs from an earlier one only by case (`Left`/`left`, `EYE`/`eye`, `t2`/`T2`...), OniSplit
  percent-encodes the first character after the `TXMP` prefix (`TXMP%4Ceft`). `<` and `>` are not encoded.
- Instance names include the four-letter tag prefix (`TXMPLeft`).
