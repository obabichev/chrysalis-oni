# Viewer checklist: milestone 1

Visual judgments made by Claude from screenshots on 2026-10-12; pending user review.

Date: 2026-10-12 · Machine: Apple M1 Max · Godot 4.7.2 · Commit: 5dc42da

Columns: loads without issues · orientation correct · textures sit right · transparency and two-sided surfaces right ·
no checkerboards (note known-missing placeholders) · FPS ≥ 60 · load time (from scripts/viewer-smoke.sh).

How this was filled:
- **Loads** and **Load ms** come from `scripts/viewer-smoke.sh` (headless; "ms total" = parse, decode and scene build).
  All 28 levels load with 0 issues, 0 missing textures and 0 unresolved placeholders. No level comes near the 5,000 ms
  milestone 7 cache threshold; the slowest is 238 ms.
- **Orientation**, **Textures**, **Transparency** and **Checkerboards** come from one windowed screenshot per level per set,
  taken from the default framed pose with `--screenshot` (files in `oni-legal-data/screenshots/`, not committed).
  A default pose shows only part of a level, so "OK" means "nothing wrong in that view". "n/a in default view" means no
  transparent surface was visible there. Checkerboards were judged from the screenshots and the load line's missing
  count (0 everywhere), not by cycling F3 → HighlightMissing interactively.
- **FPS** is the overlay value after 300 frames at the default pose (`screenshots/fps/*-fps.png`, combined in
  `fps-strip.png`). It is the display's 120 Hz vsync cap on every level, so the real headroom is unknown.

| Set | Level | Name | Loads | Orientation | Textures | Transparency | Checkerboards | FPS | Load ms | Notes |
|---|---|---|---|---|---|---|---|---|---|---|
| AE | 1 | EnvWarehouse | yes, 0 issues | OK | OK | n/a in default view | none (0 missing) | 120 (vsync cap) | 198 | `ae-level1-default.png`. Rooftops and city backdrop. Ghost/stair marker panels no longer drawn (see Findings). Signs read correctly. |
| AE | 2 | manplant | yes, 0 issues | OK | OK | n/a in default view | none (0 missing) | 120 (vsync cap) | 124 | `ae-level2-default.png`. Default pose is outside the plant: tiled orange blocks against the background colour. |
| AE | 3 | lab | yes, 0 issues | OK | OK | OK (walkway glass translucent) | none (0 missing) | 120 (vsync cap) | 238 | `ae-level3-default.png`. Escalators and glass walkways. |
| AE | 4 | Airport | yes, 0 issues | OK | OK | OK (skylight glass) | none (0 missing) | 120 (vsync cap) | 175 | `ae-level4-default.png`. Terminal roofs; dark ground plane. |
| AE | 6 | Airport_III | yes, 0 issues | OK | OK | n/a in default view | none (0 missing) | 120 (vsync cap) | 170 | `ae-level6-default.png`. Lit hangar interior seen through the roof; reaches near-white at ×1 light. |
| AE | 8 | tctf | yes, 0 issues | OK | OK | n/a in default view | none (0 missing) | 120 (vsync cap) | 189 | `ae-level8-default.png`. Default pose beside tall facades. |
| AE | 9 | power | yes, 0 issues | OK | OK | n/a in default view | none (0 missing) | 120 (vsync cap) | 166 | `ae-level9-default.png`. Default pose just above a plaza floor. |
| AE | 10 | power_II | yes, 0 issues | OK | OK | n/a in default view | none (0 missing) | 120 (vsync cap) | 155 | `ae-level10-default.png`. Dark view of turbine rings and pipes. |
| AE | 11 | state | yes, 0 issues | OK | OK | n/a in default view | none (0 missing) | 120 (vsync cap) | 149 | `ae-level11-default.png`. City blocks, street lamps, vehicles. |
| AE | 12 | roof | yes, 0 issues | OK | OK | n/a in default view | none (0 missing) | 120 (vsync cap) | 128 | `ae-level12-default.png`. Default pose faces a skyscraper facade close up. |
| AE | 13 | dream_lab | yes, 0 issues | OK | OK | n/a in default view | none (0 missing) | 120 (vsync cap) | 110 | `ae-level13-default.png`. Abstract dream geometry; dark. |
| AE | 14 | neuro | yes, 0 issues | OK | OK | OK (window glass) | none (0 missing) | 120 (vsync cap) | 176 | `ae-level14-default.png`. Concrete roof with glazed openings. |
| AE | 18 | tctf_II | yes, 0 issues | OK | OK | n/a in default view | none (0 missing) | 120 (vsync cap) | 157 | `ae-level18-default.png`. Same default pose and similar view as level 8. |
| AE | 19 | compound | yes, 0 issues | OK | OK | n/a in default view | none (0 missing) | 120 (vsync cap) | 181 | `ae-level19-default.png`. Canyon walls; a large untextured-looking black block in the middle (see Findings). |
| Vanilla | 1 | EnvWarehouse | yes, 0 issues | OK | OK | n/a in default view | none (0 missing) | 120 (vsync cap) | 181 | `vanilla-level1-default.png`. Looks identical to AE. |
| Vanilla | 2 | manplant | yes, 0 issues | OK | OK | n/a in default view | none (0 missing) | 120 (vsync cap) | 130 | `vanilla-level2-default.png`. Looks identical to AE. |
| Vanilla | 3 | lab | yes, 0 issues | OK | OK | OK (walkway glass translucent) | none (0 missing) | 120 (vsync cap) | 211 | `vanilla-level3-default.png`. Looks identical to AE. |
| Vanilla | 4 | Airport | yes, 0 issues | OK | OK | OK (skylight glass) | none (0 missing) | 120 (vsync cap) | 195 | `vanilla-level4-default.png`. Looks identical to AE. |
| Vanilla | 6 | Airport_III | yes, 0 issues | OK | OK | n/a in default view | none (0 missing) | 120 (vsync cap) | 188 | `vanilla-level6-default.png`. Looks identical to AE. |
| Vanilla | 8 | tctf | yes, 0 issues | OK | OK | n/a in default view | none (0 missing) | 120 (vsync cap) | 205 | `vanilla-level8-default.png`. Looks identical to AE. |
| Vanilla | 9 | power | yes, 0 issues | OK | OK | n/a in default view | none (0 missing) | 120 (vsync cap) | 163 | `vanilla-level9-default.png`. Looks identical to AE. |
| Vanilla | 10 | power_II | yes, 0 issues | OK | OK | n/a in default view | none (0 missing) | 120 (vsync cap) | 175 | `vanilla-level10-default.png`. Looks identical to AE. |
| Vanilla | 11 | state | yes, 0 issues | OK | OK | n/a in default view | none (0 missing) | 120 (vsync cap) | 194 | `vanilla-level11-default.png`. Looks identical to AE. |
| Vanilla | 12 | roof | yes, 0 issues | OK | OK | n/a in default view | none (0 missing) | 120 (vsync cap) | 139 | `vanilla-level12-default.png`. Looks identical to AE. |
| Vanilla | 13 | dream_lab | yes, 0 issues | OK | OK | n/a in default view | none (0 missing) | 120 (vsync cap) | 152 | `vanilla-level13-default.png`. Looks identical to AE. |
| Vanilla | 14 | neuro | yes, 0 issues | OK | OK | OK (window glass) | none (0 missing) | 120 (vsync cap) | 198 | `vanilla-level14-default.png`. Looks identical to AE. |
| Vanilla | 18 | tctf_II | yes, 0 issues | OK | OK | n/a in default view | none (0 missing) | 120 (vsync cap) | 149 | `vanilla-level18-default.png`. Looks identical to AE. |
| Vanilla | 19 | compound | yes, 0 issues | OK | OK | n/a in default view | none (0 missing) | 120 (vsync cap) | 193 | `vanilla-level19-default.png`. Looks identical to AE. |

## Findings
- **Ghost and stair marker quads (fixed).** Quads flagged `Ghost`, `StairsUp` or `StairsDown` were drawn as translucent
  blue-grid walls across corridors and stairwells (AE level 1, camera -20 2.5 63 facing -X: `ae1-ghost-stairwell.png`;
  camera 22 8 47 facing +Z: `ae1-stairs-marker-before.png`; AE level 3 default view, right edge). In every shipped level
  they use only the `BLUEGRID02` or `NONE` textures. They are now skipped like `Invisible` quads (`ae1-ghost-stairwell-after.png`,
  `ae1-stairs-marker-after.png`). The brief's table names only Ghost; the stair markers were added on the same evidence.
- **Coordinate conventions unchanged** (Scale 0.1, MirrorZ false, ReverseWinding true, FlipV false, vertex light ×1).
  The evidence is in `docs/formats/environment.md`, "Coordinates": the signs read correctly (`ae1-caution-front.png`,
  `ae1-signstair-front.png`, `ae1-signstair-back.png`) and the culling is right inside and outside.
- **Scale is a judgment call.** At 0.1 a standard AE level 1 door is 3.3 m × 3.0 m and floor-to-floor height is 5 m,
  while desks (0.9 m), keypads (0.42 m) and signs (0.43 m) are near real size. That is typical oversized game
  architecture. A 2 m door would need Scale 0.06 and make desks 0.54 m, so 0.1 stays. **Confirmed in milestone 2:**
  Konoko's idle mesh is 1.71 m tall at Scale 0.1 (see the milestone 2 section below and the note on `OniSpace.Scale`).
- **Brightness is untested against the original.** No reference screenshots from the original game were available. ×1 was
  chosen because the baked light values already use the full 0–255 range (about half the corners are 128 or above).
- **AE level 19, default view:** a large black block sits in the centre of the canyon (camera -2.1 197.5 -88.7,
  `ae-level19-default.png`). It is probably an intentionally black occluder or a dark texture; check it with F3 → Normal / VertexLightOnly.
- **AE level 1:** a thin bright diagonal strip runs from the ceiling of the ground-floor hall (`ae1-ghost-stairwell-after.png`).
  It is probably a light-beam or lamp quad; check it against the original game.
- **Not checked:** animated or environment-mapped textures (deferred to milestone 7 by spec §7), and interactive F3 mode
  cycling and bookmarks on every level.

# Viewer checklist: milestone 2 (characters)

Visual judgments made by Claude from screenshots on 2026-10-12; judged by the model from screenshots; user sign-off
pending.

Date: 2026-10-12 · Machine: Apple M1 Max · Godot 4.7.2 · Commit: 227dad9 (screenshots taken there; this task changed
no code)

**User sign-off (2026-10-12): animations look identical to the original game.** Viewer playback controls still to be tried by the user.

Screenshots: `oni-legal-data/screenshots/m2/` (not committed). Numbers from `scripts/viewer-smoke.sh` and the real-data
tests: 124 AE and 566 vanilla class copies build (the viewer lists 124 AE and 123 vanilla distinct classes, 0 failed),
974 placements per data set, 2 unresolved (vanilla level 18 `striker_easy_1`), every TRAM decodes and samples
finitely, Konoko's body and five animations match OniSplit per frame.

## Characters mode
| Check | Result | Screenshot | Notes |
|---|---|---|---|
| Konoko assembled correctly (no overlapping or detached parts) | OK | ae-konoko-idle-front.png | Every part joined: head, sided shoulder pads, forearms, fists, thighs, shins, boots. No gaps or interpenetration visible. |
| Textures on the right parts (face, sided shoulders, hands) | OK | ae-konoko-idle-front.png, ae-konoko-idle-side-f35.png | Face with eyes and mouth, purple hair, "TCTF" on the chest reads left to right, orange trims symmetric, fists grey. No holes. |
| Faces +Z (front view shows the face) | OK | ae-konoko-idle-front.png | Yaw 0 shows her face; in the 90° views she faces screen-left, which is +Z for a camera on +X. |
| Idle looks natural | OK | ae-konoko-idle-side-f35.png, ae-konoko-idle-f10-side.png | Upright stance, slight knee bend, arms hanging, feet on the floor grid. |
| Run looks natural, travels forward with root motion | OK | ae-konoko-run-f10.png, ae-konoko-run-f18-rootmotion-above.png | Mid-stride: front knee up, back leg extended, arms pumping, torso leaning forward. From above at frame 18 she has moved towards +Z (the way she faces). |
| Walk | OK | ae-konoko-walk-f15.png | Passing position at frame 15 of 30: legs close together, one knee slightly bent, arms by the sides. Plausible; a single frame cannot show the stride. |
| Punch (KONCOMpunch_heavy) | OK | ae-konoko-punch-heavy-f12.png | Rising uppercut: right fist thrust up above the head (cropped by the frame at distance 3.5), left knee raised, standing leg straight, body lifted off the floor by root height. No broken joints. |
| Throw (KONCOMthrow_fw_p) | OK | ae-konoko-throw-fw-p-f40.png | Both knees tucked, fists raised, body in the air: plausible for a throw without a partner (the target is not drawn). |
| Overlay over the idle (KONOKObullet_chest1) | OK | ae-konoko-overlay-bullet-chest1-f10.png, ae-konoko-overlay-bullet-chest1-f5-side.png, -f10-side.png, -f15-side.png, ae-konoko-idle-f10-side.png | Used bones only (Mid, Chest, Head, LeftShoulder, LeftArm, RightArm), so `base · overlay` throughout. From the side the chest and head are pushed back by a few centimetres against the idle at the same frame, legs unchanged: a natural recoil, no fold. |
| Overlay with replaced bones (plan ruling) | OK | ae-konoko-overlay-draw-rif-f12.png, ae-konoko-overlay-reload-rifle-f50.png, ae-konoko-overlay-shot-small-f5.png | draw_rif and reload_rifle_o replace Mid, Head, both arms and fists (Chest used): the arms take the overlay's pose (hands together at the hip; then raised before the chest as if holding a rifle) while the legs keep the idle. shot_small (replaced Mid and LeftFist) stays close to the idle. Nothing is twisted, so the ruling (replaced bones take the overlay rotation, used bones get base · overlay) stays. |
| Other classes (striker, ninja) | OK | ae-striker-idle.png, ae-ninja-idle.png | Striker: helmet with red goggles, armour, boots on the floor. Ninja: blue and white armour, mask. Both assembled and textured. |
| Body size (mutantmuro 1.75, SH_dream_lab 7, striker_dream_lab 0.5) | OK (scaling); Shinatama floats for another reason | ae-mutantmuro-idle-scale-1.75.png, ae-SH-dream-lab-idle-scale-7.png, ae-SH-dream-lab-side-pitch0.png, ae-striker-dream-lab-idle-scale-0.5.png | Mutant Muro (overlay "scale 1.745") is proportional and stands on the grid. striker_dream_lab at distance 2 appears 0.74× as tall as the striker at distance 3, as expected for half size. SH_dream_lab is uniformly 7× but floats: her feet project above the far edge of the 10 m grid, about 1.6–2 m up. The scaling is not the cause: `SH_generic` floats 0.23 m at scale 1, and 7 × 0.23 = 1.61 m (see Findings). |
| Vanilla Konoko identical to AE | OK | vanilla-konoko-idle-front.png | Pixel-for-pixel the same pose and textures as the AE front view. The class list shows each class's level in vanilla ("barabus (level 2)"). Some vanilla animations are shorter (KONCOMhit_jewels 25 frames vs 71 in AE): different data, not a bug. |
| Lighting toggle (L), play/pause, step, speed, loop, root motion, filter | pending user (needs interaction) | | Playback itself works: ae-characters-mode-fps-1500.png shows "playing" with root motion. |

## Characters in levels (player start, camera 3 m in front)
All 28 player starts were shot with the camera 3 m in front of the player start, 1.2 m above the floor point, looking
back at it. In every one the player is in the centre of the frame, facing the camera, undimmed, with feet on the floor.
The level geometry matches milestone 1's screenshots.

| Set | Level | Player stands on the floor | Faces the camera | Undimmed | Notes |
|---|---|---|---|---|---|
| AE | 1 | yes | yes | yes | ae-level1-player.png: Konoko (TCTF armour) on the warehouse floor plates, a cabinet behind her. |
| AE | 2 | not visible | yes | yes | ae-level2-player.png: `k3` (blue uniform) seen from the waist up behind a counter; a crate occludes the left of the view. Head height is consistent with standing on the floor behind the counter. A dimmed striker far right. |
| AE | 3 | yes | yes | yes | ae-level3-player.png: next to the motorbike, feet on the paving. |
| AE | 4 | yes | yes | yes | ae-level4-player.png: dark green hangar floor. |
| AE | 6 | yes | yes | yes | ae-level6-player.png: blue tiled floor in front of a shutter door. |
| AE | 8 | yes | yes | yes | ae-level8-player.png: `k4_A` (crop top, cargo trousers) in the garage. |
| AE | 9 | yes | yes | yes | ae-level9-player.png: green grid floor. |
| AE | 10 | yes | yes | yes | ae-level10-player.png: a dimmed striker visible through the doorway behind her. |
| AE | 11 | yes | yes | yes | ae-level11-player.png: `k4_F` (sunglasses) by the stairs. |
| AE | 12 | yes | yes | yes | ae-level12-player.png: concrete roof. |
| AE | 13 | yes | yes | yes | ae-level13-player.png: `k4_G` in the dark blue dream room. |
| AE | 14 | yes | yes | yes | ae-level14-player.png: yellow-lit corridor. |
| AE | 18 | yes | yes | yes | ae-level18-player.png: `k4_L` (leather jacket) in front of a vault door. |
| AE | 19 | yes | yes | yes | ae-level19-player.png: `k4_K` (jeans) in the compound yard between crates and barrels. |
| Vanilla | 1 | yes | yes | yes | Same as AE. |
| Vanilla | 2 | not visible | yes | yes | Same as AE (behind the counter). |
| Vanilla | 3 | yes | yes | yes | Same as AE. |
| Vanilla | 4 | yes | yes | yes | Same as AE. |
| Vanilla | 6 | yes | yes | yes | Same as AE. |
| Vanilla | 8 | yes | yes | yes | Same as AE. |
| Vanilla | 9 | yes | yes | yes | Same as AE. |
| Vanilla | 10 | yes | yes | yes | Same as AE. |
| Vanilla | 11 | yes | yes | yes | Same as AE. |
| Vanilla | 12 | yes | yes | yes | Same as AE. |
| Vanilla | 13 | yes | yes | yes | Same as AE. |
| Vanilla | 14 | yes | yes | yes | Same as AE. |
| Vanilla | 18 | yes | yes | yes | overlay: 2 unresolved ("89 shown of 91 placed · 2 unresolved · 19 classes"). Same view as AE. |
| Vanilla | 19 | yes | yes | yes | Same as AE. |

Other placed characters: in ae-level8-crowd2-fps.png the lobby strikers (facing 192°) and the civilian (facing 176°)
show their backs to a camera looking towards -Z, which matches their facings.

FPS with all placed characters (overlay after 300 frames): AE level 8 (138 characters) 120 at the default pose
(ae-level8-fps.png, no character in view) and 120 with six characters in view (ae-level8-crowd2-fps.png: camera
23,14,6 yaw 0, 649 draw calls, 160k primitives; ae-level8-crowd3-fps.png: 667 draw calls, 179k primitives), vanilla
level 18 120 (vanilla-level18-fps.png). AE level 1 at the player start: 120 (ae-level1-player-fps.png). Characters
mode (Konoko running): 120, measured from the wall-clock time of 1,200 extra settle frames because that mode shows no
FPS counter. 120 is the display's vsync cap, so every reading meets the 60 FPS target. The 3–23 FPS shown in the
player-start screenshots are taken after the default 30 frames and include shader compilation; they are not
steady-state readings.

## Findings
- **No code changes.** Nothing in the decision table applied: the facings, the character frame, the limb rotations,
  floor contact, textures and texture sides are right, and the overlay composition looks natural.
- **Shinatama floats (known, not fixed; corrected after the final review).** Shinatama's body (`TRBSSH_body_high`)
  plays Konoko's animations (`KONOKOidle1`), whose height track places the pelvis for Konoko's longer legs. Measured
  with `onitool export-char` (AE, idle frame 0, lowest vertex): `SH_generic` at scale 1 floats 0.230 m, and
  `SH_dream_lab` at scale 7 floats 1.611 m, exactly 7 × 0.230 (ae-SH-dream-lab-side-pitch0.png: about 1.6–2 m). Body-size
  scaling and pose/root composition are correct: every class whose body matches its animations stands within 1.2 cm of
  the floor at scales 0.5, 1 and 1.745. `SH_dream_lab` is placed in no level (it is spawned by script), but
  `SH_generic` is placed 5 times per data set (once in level 10, `ShinShin`, and 4 times in level 13), and those
  placements float 23 cm. Open question for milestone 3 (see `docs/formats/characters.md`): how the engine grounds a
  character whose body differs from its animation set (foot-contact grounding, a per-class height correction, or
  something else).
- **Dimming works but is a weak cue on its own.** Characters not present at start get `DimmedBrightness` 0.35 on
  their albedo. An A/B of the same class at the same camera offset (the player Konoko against the not-present
  `konoko` placement in AE level 1: ae-level1-konoko-present-vs-dimmed-AB.png) measures face 185/149/107 against
  63/50/33 and chest 113/107/104 against 34/32/31, about 0.32×. The Task 12 thug (ae-level1-dimmed-thug.png) is
  dimmed too (belt 108/95/51 undimmed in ae-thug-wh-1-idle-undimmed.png against 33/28/12). But without an undimmed
  character in the same frame, a dimmed character just looks like a darkly dressed one in a dark room. That is why the
  reviewer could not see it. A clearer cue (desaturation, a tint, or translucency) is worth considering; no code was
  changed here.
- **The floor grid did not follow root motion (fixed after the final review).** In the Characters mode the camera
  followed the pelvis, but the 10 m grid stayed at the origin, so a looping run left the grid after about a second
  (ae-characters-mode-fps-1500.png). The grid now follows the pelvis x/z, snapped to its 0.5 m squares, so the lines
  stay fixed in the world and the travel stays visible.
- **Framing.** At distance 3.5 the orbit target (0.9 m × body scale) crops high poses such as the uppercut's raised
  fist (ae-konoko-punch-heavy-f12.png). This is cosmetic; the wheel zooms out.
- **AE level 2 player start** is behind a counter, so her feet are hidden from the 3 m camera. Floor contact was
  judged on the other 13 levels.
- **Not checked:** interactive keys (F4–F7, L, Space, arrows, the speed slider, the check boxes, the filter box). These
  need a user at the keyboard.
