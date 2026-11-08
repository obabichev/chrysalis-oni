# Level environment (ONLV, AKEV and its arrays)

Offsets count from the instance start, including the 8-byte instance header. Verified against AE and
vanilla `level1_Final.dat` and OniSplit's XML export (2026-10-12).

## ONLV: level descriptor (one per level file; none in level0)
| Offset | Type | Meaning |
|---|---|---|
| 0x08 | char[64] | level name, e.g. `EnvWarehouse` |
| 0x48 | link | AKEV |
| 0x5C | link | ONSK sky box (0 = none; below) |

## ONSK: sky box (256 bytes; demo D6)
[D] against OniSplit's XML of the four level0 skies. Offsets include the 8-byte header.

| Offset | Type | Meaning |
|---|---|---|
| 0x08 | link[6] | TXMP faces: top, left, right, front, back, bottom (bottom empty in all data) |
| 0x20 | link[8] | TXMP planets (sun, moon) |
| 0x40 | link | TXMP sun flare (empty in all data) |
| 0x44 | link[5] | TXMP stars (`lensflare02` in slot 0 everywhere, but every star count is 0) |
| 0x58 | int32 | planet count (only sunset: 1, its `sunset_sun`) |
| 0x5C | int32 | no sun flare (−1 everywhere) |
| 0x60 / 0x80 / 0xA0 / 0xC0 | float[8] | planet widths, heights, elevations, azimuths (unused slots: 0xDEADDEAD fill) |
| 0xE0 / 0xE4 | float | sun flare size (4) and intensity (1) |
| 0xE8 / 0xEC / 0xF0 | int32 | star count (0), random seed (69), unknown (1) |

Skies per level (ONLV 0x5C, both sets unless noted): 1 `afternoon`; 2, 3 `sunset`; 4 `night` (vanilla; AE links
`ONSKsky13`, a placeholder found in no file: no sky); 6, 8, 9, 11, 12, 14, 18 `night`; 19 `crapsky`; 10 and 13 none.
All faces are 256 × 256; the side faces carry the sky in their upper half and a dark band below, the horizon on the
middle row. The engine has the toggles `gs_show_sky`, `sky_show_sky`, `sky_show_skybox`, `sky_show_planet`,
`sky_show_stars`, `sky_show_clouds` and a `sky_height` variable (its effect and default are unknown, not modelled).

Drawn (game/src/SkyView.cs) as the world environment's background, so it is infinitely far and follows the camera in
the viewer and Play:
- **R-SkyFaces [R].** front +Z, right −X, back −Z, left +X, top +Y with its lower edge toward the front. The faces'
  edges then join (left → front → right → back, and the top's edges continue all four) and the horizon sits at eye
  level. Which world axis "front" is cannot be read from the data; this choice is the only one checked by eye (a 180°
  turn would look equally right). Below the horizon the bottom face (empty) takes the mean colour of the front face's
  bottom row.
- **R-SkyPlanet [R].** A planet is an additive quad centred at its azimuth (0 = the back face, the side where
  `sunset_back` paints its glow) and elevation (radians), half-size `0.06 ×` width (height) in tangent units: sunset's
  1 × 1 sun spans ~7°, the size of that painted glow (the data's unit is unknown).
- The sky is never fogged (the original draws it with fog off; "Fog and draw distance" below). Stars and the sun
  flare are not drawn (no level has any).

## Fog and draw distance (demo roadmap, 2026-11-07)
Sources: **[L]** the leaked engine read for behaviour (OpenGL draw engine, software geometry engine, game state; in our
own words, no code), **[B]** the level scripts of both sets, **[D]** our loaders and script engine running every level's
`main` (`FogRealDataTests`). No level data outside the scripts holds fog or a far plane: ONLV, AKEV and ONSK have no
such field [D, L].

**The state [L].** Five script variables, `gl_fog_red/green/blue` (0–1), `gl_fog_start`, `gl_fog_end`, and the far clip
plane. A level load resets the fog to grey 0.25, start 0.975, end 1 (the engine's constants); the far plane is set
only by `gs_farclipplane_set plane:float` (10000 when the game starts) and is **not** reset by a level load, but every
level's `main` sets it before anything is seen (below), so the carry-over never shows. `gl_fog_start_changeto
start [frames]` moves the start in equal steps of (target − start) / frames per game tick, then snaps to the target (no
frames or 0: at once). The engine also has `gl_fog_end_changeto` (no level calls it; its ramp uses the start's step, an
engine bug) and `gs_fov_set` (no level calls it); neither is registered here. The near plane is fixed at 2 units, the
field of view at 45° (vertical).

**How it is drawn [L].** The engine transforms every vertex itself and gives the card screen coordinates plus the
perspective depth z = (f + n)/(f − n) − 2fn / ((f − n) d) for a view depth d (n = 2, f = the far plane; −1 at the near
plane, 1 at the far plane). The card's fixed-function fog is linear in that depth: amount = clamp((z − start)/(end −
start)), mixed toward the fog colour in display (gamma) space. Linear in z is hyperbolic in distance: the fog begins
at d = 2fn / ((f + n) − start (f − n)), is half at the depth halfway between start and end, then thickens ever more
slowly to full at the end (end 1 = the far plane). Everything 3D is fogged (level, characters, objects, particles,
additive ones toward the fog colour too); the sky, the lens flares and the 2D interface are drawn with fog off. The
screen is cleared to black, so where nothing is drawn and there is no sky the background is black. Draw distance: the
environment's visibility casts rays through the octree from the near plane to the far plane, so nothing past it is
even considered; characters and objects are clipped by the far plane like the level.

**Per level [B, D]** (vanilla and AE alike; `main`'s values at save point 0; half and full are view depths in units,
1 unit = 0.1 m):

| # | Level | Colour (RGB) | Start | End | Far plane | Fog begins | Half | Full | Sky | Changes during the level |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | EnvWarehouse | .15 .15 .15 | .99 | 1 | 5000 | 371 | 690 | 5000 | afternoon | — |
| 2 | manplant | .15 grey | .98 | 1 | 5000 | 192 | 371 | 5000 | sunset | outro: black, end .999, `gl_fog_start_changeto 0.92 60` (fog begins 50, full 2223), then end 1 start .975 |
| 3 | lab | .30 .17 .15 (red-brown) | .99 | 1 | 5000 | 371 | 690 | 5000 | sunset | — |
| 4 | Airport | black | .995 | 1 | 4000 | 667 | 1143 | 4000 | night | — |
| 6 | Airport_III | black | .99 | 1 | 5000 | 371 | 690 | 5000 | night | — |
| 8 | tctf | black | .995 | 1 | 5000 | 690 | 1212 | 5000 | night | — |
| 9 | power | black | .99 | 1 | 3000 | 353 | 632 | 3000 | night | (a commented-out `gl_fog_start=.98` / far 2000 in a cutscene) |
| 10 | power_II | .15 grey | .99 | 1 | 2500 | 345 | 606 | 2500 | none | — |
| 11 | state | black | .99 | 1 | 3000 | 353 | 632 | 3000 | night | — |
| 12 | roof | black | .975 | 1 | 900 | 136 | 236 | 900 | night | vanilla: far 500 at the outro fight (`roof.bsl` save-point branch, `roof_cutscene.bsl`); AE's own roof keeps 900 |
| 13 | dream_lab | black | .995 | 1 | 2000 | 572 | 889 | 2000 | none | cutscenes (`dream_lab_cutscene.bsl`): the intro sets start .975, end 1; a later one far 2000 and start → .995 over 30 ticks; `fadefog` start → .8 over 45 (fog begins 20 units out); `murofog` → .95 over 12, then far **75**; `laser_cutscene_fog` (`dream_lab_logic.bsl`) far 2000, start → .995 over 45 |
| 14 | neuro | .15 grey | .985 | 1 | 4000 | 250 | 471 | 4000 | night | — |
| 18 | tctf_II | black | .995 | 1 | 5000 | 690 | 1212 | 5000 | night | — |
| 19 | compound | black | .985 | 1 | 1000 | 211 | 348 | 1000 | crapsky | `main` at save point 0 plays `intro` first, which sets far 10000 (after a black fade); far 1000 after it; the dish cutscene 5000 then 3000; `compound.bsl` 3000 at the dish battle |

The far planes are design values, not hardware limits: they differ per level (900 on the roof, 5000 indoors), move
in cutscenes and are used for effects (dream_lab's 75). Fog colour, start and far plane were tuned together in the
hyperbolic curve.

**Ours (game/src/FogModel.cs, FogView.cs).** The fog is world state, set by the scripts exactly as above
(`LevelWorld.Fog`: the five variables, the far plane, the start's ramp; already saved by the mid-level saves'
`StateCodecs.Fog`). Play draws it each frame as Godot's depth fog on the world environment and sets the play camera's
far plane to the script's far plane (× 0.1 m); nothing is recomputed while it stays the same.
- **R-FogCurve [R].** Godot's depth fog is `pow(smoothstep(begin, end, distance), curve) × density`, mixed in linear
  light (read from Godot 4.7.2's shader by the review); it cannot be hyperbolic. The begin is the original's start
  distance. Normalised to its range (start to end, or to the far plane), the original's curve depends only on the
  ratio r = that end distance / the start distance, so the end (as a fraction of the range) and the exponent come from
  a table over r (1.05–500, 41 entries; every value in the data lies between 2 and 101), fitted once (about 0.06 s,
  warmed on a worker thread at start) and interpolated. Each entry minimises the 8-norm of the on-screen differences
  toward a dark fog colour, (1 − Godot's amount)^(1/2.2) against 1 − the original's amount. The norm is close to the
  largest difference but smooth, and each entry's search starts from the previous one's answer, so the fit follows
  its inputs continuously and a scripted ramp never pops. A penalty keeps the fog from setting in faster than
  1.5 × the original's + 0.004, from 10⁻⁶ of the range up to a tenth of it. Exponents far below 0.5 jump in within
  centimetres of the start, a line that moves with the camera (fix round 1 of the review).
  Result over every level's values: exponents 0.27–0.36. The largest difference is 0.10–0.21 of a pixel's
  brightness, at the knee where Godot's curve reaches full fog while the original is still at 80–90 %
  (`DepthFogTests` prints the table). Godot measures distance from the eye, the original along the view axis: toward
  the screen's corners ours is slightly thicker. An exact match would need a post-process pass on the depth buffer
  (not done; `[video] fog = modern` is the plain Godot curve).
- **R-DrawDistance [R].** The far plane is the script's (`[video] draw_distance` = 1); 2–4 moves the far plane and
  every fog distance out by that factor (more drawn, same look farther away). The camera's far plane was 2000 m
  before. Every level's `main` now sets 90–500 m (compound's intro 1000 m); cutscenes go lower, to 50 m on the roof
  and 7.5 m in dream_lab. With `fog = off` nothing hides the far plane, so it is always 4 × the level's.
- **R-FogBackground [R].** In Play the background where there is no sky is black, the original's clear colour (the
  viewer keeps its blue-grey). Levels 10 and 13 have no sky.
- Unfogged, as in the original: the sky, lens flares (the camera-facing flares that ignore walls), the 2D interface;
  ours also leaves the debug views (collision, nav grid, AI lines, trigger volumes) and the debug labels (drawn on a
  canvas layer) unfogged.
- The fog is drawn from the first frame after the level's `main` has run (the original runs `main` before it draws);
  `--no-scripts` runs draw no fog (no script sets one) with the far plane at 4 × the engine's 10000.
- Settings: `[video] fog = original | modern | off`, `[video] draw_distance = 1–4` (no menu entry yet); in Play with
  the developer tools, Page Up cycles the fog mode and Page Down the draw distance ×1/×2/×4 for the run (no Play action
  uses either key by default; a change of another setting keeps them). The debug overlay's particles line shows the
  script values and the fitted begin, end and curve. The script check fails a level whose environment or camera does
  not show what the world's fog says.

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
