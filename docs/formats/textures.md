# Textures (TXMP)

Offsets count from the instance start including the 8-byte header. A TXMP instance is 192 bytes.

| Offset | Type | Meaning |
|---|---|---|
| 0x08 | 128 B | unused here (zero in the data we have) |
| 0x88 | uint32 | flags |
| 0x8C | uint16 | width |
| 0x8E | uint16 | height |
| 0x90 | uint32 | pixel format |
| 0x94 | link | TXAN animation (frames), 0 = none (see Animation) |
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
every texture (meaning unknown). `0x40, 0x80, 0x100, 0x4000` drive the animation (see Animation). Other bits seen:
`0x10, 0x200, 0x8000, 0x10000, 0x20000` (effects, not needed in milestone 1). AdditiveBlend chooses the blend of level quads,
decals and particles; without it a texture is drawn with normal alpha (particles: `particles.md` R-Blend).

**Wrap (milestone 2).** A set `DisableUWrap`/`DisableVWrap` bit means clamp to edge along that axis (`Texture.RepeatU`,
`RepeatV`). Godot's `StandardMaterial3D` has one repeat switch for both axes, so the viewer clamps only when both bits
are set (2,745 vanilla / 900 AE textures); the 91 vanilla / 28 AE textures with a single bit keep repeating until
milestone 7 adds custom shaders. No texture linked from a `TRMA` sets either bit.

**Alpha of environment-mapped textures.** When a TXMP links an environment map (0x98), its alpha channel is the
reflection mask, not transparency: Konoko's face (`TXMPIteration001/KS_face`, BGRA4444) has alpha below 128 on 92% of
its pixels and disappears if alpha is treated as opacity. All 167 AE / 668 vanilla `TRMA` texture links with alpha have
an environment map (they also set flag `0x200`), none has alpha without one, and no level texture has an environment
map. Such textures render opaque (`Texture.AlphaIsOpacity` is false); reflections come with milestone 7.

## Animation (TXAN)

A TXMP linking a TXAN at 0x94 is frame 0; the TXAN lists the rest. Layout, offsets including the 8-byte header:

| Offset | Type | Meaning |
|---|---|---|
| 0x08 | 12 B | padding |
| 0x14 | uint16 | ticks a frame (the wiki's "loop speed") |
| 0x16 | uint16 | the same value again, unused [wiki; holds in all the data] |
| 0x18 | uint16 | 0 |
| 0x1C | uint32 | frame count, frame 0 included |
| 0x20 | link[] | the frames; element 0 is empty (it would be the linking TXMP) |

Measured in both sets (all TXMP with a TXAN, 259 instances across the level files, 53 names, 47 of them in AE level0): element 0 always
empty; every frame the size and format of frame 0 and not itself animated; 2–26 frames; ticks a frame 1–10, then 20, 30, 60, 100
and `glass_shard`'s 6600. Ticks a frame is inferred from the name and timings: `fireball` 24 frames × 4 ticks, a lifetime of 6 s.

**Flags [W: OBD:TXMP].** `0x40` ping pong, forward then back. `0x80` random order. `0x100` random start: each user starts at
a random frame, so textures sharing a TXMP do not play in unison. `0x4000` don't animate; with `0x100`, one random frame held for
good. **OniSplit's names are misleading:** it calls these AnimBackToBack, AnimRandom, AnimUseLocalTime and AnimIgnoreGlobalTime. The
data agrees with the wiki and not with those names: the `0x100 | 0x4000` textures are sets of variants, not sequences
(`glass_shard` four shard outlines at 6600 ticks a frame, `scan` ten unrelated rings, `readout` five screens, `h2h_dust`, `hit`,
`env_steam`, `w1_flash1`, `wind01`), and sequences such as `fire7`, `fireball`, `smoke3` do not set `0x4000`.

**`TextureAnimation.Frame(clock, seed)`** picks the frame from a clock in ticks and a number fixed per user, statelessly; no random
draws. `step = clock / ticks`. `0x4000`: `seed mod n` with `0x100`, else frame 0. `0x80`: a hash of (step, seed), the seed only with
`0x100`. Otherwise position `step + (seed mod period, with 0x100)` in a loop of n, or with `0x40` of 2n − 2, showing 0 1 2 3 2 1 0 1
(**R-PingPongEnds, inferred**: the wiki does not say whether the ends show twice). `toxic_sludge`, `debris` and `steam1` look like
sequences yet set `0x4000`: they are held as the flags say.

**Who uses them.** Particles: particles.md R-TextureFrame. Level quads (TXMA): `GOO` 3, `PROP` 6, `ENV_GAS06` 10, `NEWSGUY02` 12 (the
video wall; random start), `GOO2` 13. `ROTORBLADES` 8 and 19 are in TXMA but no quad of ours draws them; they, `PROP` and particles
`elec_geo`, `elec2_geo` (`elec_tex`) reach the screen as M3GM skins. Console screens: the `_CON_*` textures (blink). **Characters
and weapons: none**, no TRMA in either set links an animated texture. Decals: none of level0's decal classes draws one.

**Drawing.** A material's users share one frame, so `MaterialFrames` (level quads, scenery, geometry particles) swaps the
albedo of the few materials concerned when the frame changes; `ConsoleView` does it per screen. The clock is
`ParticleWorld.Ticks`, not in the state hash and advanced with the world, so frames stop in a pause. The free viewer (no world) shows frame 0.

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
