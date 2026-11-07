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

**User sign-off (2026-10-12): movement feels smooth; no problems noticed.** Open question from the user: a possible double jump in the original — to be checked in the milestone 4 survey (air-to-air moves such as flips).

# Viewer checklist: milestone 3 (movement)

Visual judgments made by Claude from screenshots on 2026-10-12; judged by the model from screenshots; user sign-off
pending (the feel of the controls and the camera needs a person at the keyboard).

Date: 2026-10-12 · Machine: Apple M1 Max · Godot 4.7.2 · Commit: fb16871 (code under test; the docs commit follows it)

Screenshots: `oni-legal-data/screenshots/m3/` (not committed). Numbers from `scripts/walk-check.sh` (windowed) and the
real-data tests (336 tests, none skipped): all 28 player classes have every requested move or a documented fallback;
every player start stands on a colliding floor; 28 walk checks and 2 stair climbs pass.

## Player starts (Play, camera behind her)
Every start: `--play --input=wait:30t --settle=10`. The overlay reads `play: Standing · KONOKOidle1 … · on floor ·
0.0 m/s` in all 28. The 18–35 FPS in these shots are the first frames (shader compilation), not steady readings.

| Set | Level | Stands on the floor | Faces into the screen | Notes |
|---|---|---|---|---|
| AE | 1 | yes (feet y −340.0) | yes | ae-level1-spawn.png; start hall |
| AE | 2 | yes (feet y −1.0) | yes | ae-level2-spawn.png; behind the reception counter, feet visible |
| AE | 3 | yes (feet y −27.0) | yes | ae-level3-spawn.png; next to the motorbike; arm 1.6 m (wall behind) |
| AE | 4 | yes (feet y 180.0) | yes | ae-level4-spawn.png; roof, night |
| AE | 6 | yes (feet y 60.0) | yes | ae-level6-spawn.png; arm 3.0 m |
| AE | 8 | yes (feet y −1.5) | yes | ae-level8-spawn.png; car park, class k4_A |
| AE | 9 | yes (feet y 1140.0) | yes | ae-level9-spawn.png |
| AE | 10 | yes (feet y 171.0) | yes | ae-level10-spawn.png; catwalk grating |
| AE | 11 | yes (feet y 0.0) | yes | ae-level11-spawn.png; class k4_F, stairs ahead to the right |
| AE | 12 | yes (feet y −12.4) | yes | ae-level12-spawn.png |
| AE | 13 | yes (feet y 90.9) | yes | ae-level13-spawn.png; class k4_G; arm 2.1 m |
| AE | 14 | yes (feet y 72.0) | yes | ae-level14-spawn.png; class k4_A; arm 1.9 m |
| AE | 18 | yes (feet y 756.0) | yes | ae-level18-spawn.png; class k4_L |
| AE | 19 | yes (feet y 45.0) | yes | ae-level19-spawn.png; class k4_K, between barrels and crates |
| Vanilla | 1 | yes | yes | vanilla-level1-spawn.png; same frame as AE |
| Vanilla | 2 | yes | yes | vanilla-level2-spawn.png |
| Vanilla | 3 | yes | yes | vanilla-level3-spawn.png |
| Vanilla | 4 | yes | yes | vanilla-level4-spawn.png |
| Vanilla | 6 | yes | yes | vanilla-level6-spawn.png |
| Vanilla | 8 | yes | yes | vanilla-level8-spawn.png |
| Vanilla | 9 | yes | yes | vanilla-level9-spawn.png |
| Vanilla | 10 | yes | yes | vanilla-level10-spawn.png |
| Vanilla | 11 | yes | yes | vanilla-level11-spawn.png |
| Vanilla | 12 | yes | yes | vanilla-level12-spawn.png |
| Vanilla | 13 | yes | yes | vanilla-level13-spawn.png |
| Vanilla | 14 | yes | yes | vanilla-level14-spawn.png |
| Vanilla | 18 | yes | yes | vanilla-level18-spawn.png; level line shows 2 unresolved placements (milestone 2, known) |
| Vanilla | 19 | yes | yes | vanilla-level19-spawn.png |

Vanilla feet positions equal AE's in every level.

## Moves (AE level 1)
| Move | Animation on the overlay | Looks right | Screenshot |
|---|---|---|---|
| Run | `Moving · KONOKOrun_rt 12/19 · 5.3 m/s` | yes: running into the screen, feet on the floor, past z −194 (quad 927 is hidden at start) | ae1-run.png |
| Walk (Alt) | `Moving · KONOKOwalk_lt 27/30 · 1.3 m/s` | yes: walking stride, into the screen | ae1-walk.png |
| Turn in place (> 100°) | `Standing · KONOKOturn_right 5/30` | yes: she is in profile mid-turn | ae1-turn-in-place.png |
| Jump apex | `Airborne · KONOKOjump_fw_idle 26/110 · −0.01 u/tick · feet y −323.5` (16.5 above the floor) | yes: tucked legs, arms out | ae1-jump-apex.png |
| Landing | 36 ticks: `Airborne · KONOKOjump_fw_idle 50/110 · on floor` (the touchdown tick); 37–44 ticks: `Moving · KONOKOjump_fw_land_fw 2/17 … 4/17` | yes: feet on the floor, then the running landing | ae1-landing.png, ae1-landing-37t.png, ae1-landing-39t.png, ae1-landing-44t.png |
| Roll (run + crouch press) | `Sliding · KONCOMcrouch_fw 13/46 · 6.4 m/s` | yes: forward roll, upside down mid-roll | ae1-roll.png |
| Slide (sprint + crouch press) | `Sliding · KONOKOrun_slide 14/41 · 5.6 m/s · Sprint` | yes: low feet-first slide | ae1-slide.png |
| Crouch-run | `Crouching · KONOKOcrouch_run_rt 24/26 · 2.1 m/s` | yes: bent knees, low body | ae1-crouch-run.png |
| Stairs (32° ramp) | `Moving · KONOKOrun_lt 4/19 · feet −521 3.5 −538` | yes: running up, feet on the second tread (within one riser of the ramp) | ae1-stairs.png |
| Camera against a wall | `Moving · KONOKOrun_lt · 0.0 m/s · feet −1126 −340.0 −57 · arm 0.1/3.5 m` | yes: no wall interior; Konoko is hidden (arm < 0.6 m), the view looks over her into the hall | ae1-wall.png |
| Collision view (F9) | — | yes: green edges on walls, floor and the console box; the hall ahead open | ae1-collision.png |
| Nav grid view (Shift+F9, `--nav-grid`) | — | yes (5b groundwork): red impassable bands hug crate bases and walls, doorways open (cyan door-frame line), stair bands on the stair plane, a line across the start hall marked impassable with no visible wall | l1-wide.png, l1-start.png, l1-stairs-a.png, l2-lobby.png, l3-spot.png, l4-spot.png |

FPS in Play (overlay after 300 frames): AE level 8 120 (1,029 draw calls, 260k primitives), vanilla level 18 120,
AE level 1 sprinting 120 (`KONSPRrun_rt`, ae1-sprint-fps.png); windowed walk checks 119–120 (30 lines, exit 0). 120 is the
display's vsync cap; nothing is below 60.

## Pending the user (needs a person at the keyboard)
- The feel of the controls and the camera (spec Done-when 2): WASD relative to the camera, mouse look, wheel zoom,
  Caps Lock sprint (and the double tap), Alt walk, Space jump (tap and hold), Shift/Ctrl/C crouch, roll and slide timing.
- F8 (free camera and back), Esc (picker; Play pauses and the mouse is released; Esc again resumes), the Play button.
- AE level 1: compare the start hall with the original. Quad 927 (group 2010) is hidden at start by `env_show 2010 0`
  in `main()`, so she runs through the hall; the forcefield barriers 3511 (group 2011) and 241 (group 2012) collide
  until the training script drops them.

## Open questions (later milestones)
- **Forcefields and lasers need scripting (milestone 5).** Level 1's forcefield quads 3511/241 stay solid because
  only `main()`'s literal `env_show` statements before the first `sleep` are applied, and only to invisible quads; the
  moving lasers are TRIG objects switched on by `trig_activate`. Both need the script runtime. Until then the
  forcefields are invisible walls in the start area (their particles are not drawn either): tell the user.
- **Groups hidden at start keep their visible quads solid (final-review fix).** `main()`'s `env_show … 0` now removes
  only invisible quads from collision (level 1 quad 927, level 19 group 915's 5 quads). Visible quads of those groups
  are drawn and collide, because intro cutscenes show them again before the player gets control (level 8 doors
  321–325, level 9 groups 100–104, level 18 groups 171–174; collision.md §4.1). The level 18/19 vehicles stay where
  they are drawn and move only with `env_anim` (script runtime).
- **Shinatama hovers, faithfully.** `SH_generic` plays Konoko's animations, whose height track was made for Konoko's
  legs; the original places her by the same heights, so she floats about 23 cm (movement.md §8). Kept faithful; an
  optional cosmetic correction can come later.

## Findings
- **No code changes.** Nothing in the decision table applied: she stands on the floor and faces into the screen at
  every start, runs into the screen at 5.3 m/s without visible foot sliding, the camera never showed a wall's inside,
  the stairs keep her within one riser of the treads, and every FPS reading is 120.
- **Landing frame.** At exactly 36 ticks after the jump key the overlay still names `jump_fw_idle` with `on floor`:
  that is the touchdown tick, and the forced landing request starts `jump_fw_land_fw` on the next tick
  (ae1-landing-37t.png). Not a pop: the pose at touchdown is the air pose with the feet at the floor.
- **Level 11 (both data sets): the 28.6-unit fall is a legitimate drop, not a fall through a floor.** The walk runs
  her from the start (y 0) up the right edge of the lower stair flight (x 91, y 7.3 at 3 s; ae11-run-3s.png); the jump
  takes off from the steps (y about 8–10) and the carried momentum takes her over the flight's low outer side panel
  (ae11-jump-20t.png: y 20.6 at x 102; ae11-fall-10t-collision.png: she is outside the panel, between the stairs and the
  glass façade, with the panel's collision edges visible). The apex is y 28.4–28.6 (ae11-fall-10t.png, x 119); she
  falls into the gap beside the stairs and lands on the ground-floor strip at y 0.0 (ae11-end.png: x 149, standing
  between the stairs' underside and the glass). Apex 28.6 − floor 0 = the recorded fall; the run ends at the start
  height (climbed 0.0), with 0 inside and 0 unsupported ticks. 28.6 is below the 45-unit hard-landing height, so the
  normal running landing plays. (Side views with `--orbit=90,…` cannot be used here: the orbit turns the camera, and W
  follows the camera, so she runs elsewhere; ae11-apex.png and ae11-falling.png show that other path.)
- **Camera spring arm at some starts.** In levels 3, 6, 13 and 14 the arm is shorter than 3.5 m at the start (1.6–3.0
  m) because a wall or object is behind her; she stays visible (above the 0.6 m hide distance).
- **The camera arm is cast every rendered frame (final-review fix).** Godot's `SpringArm3D` resolved its cast at the
  60 Hz physics rate while the orbit point and mouse look change every rendered frame (120 Hz here), so a fast turn
  next to a wall could leave the camera behind the wall for a frame. `PlayCamera` now sweeps its own 0.25 m sphere
  (`CastMotion`, 0.05 m margin) after every follow step and rotation. Check: AE level 1, spawned at the wall
  (`--spawn=-1126,-340,-60,180 --input=wait:4s --orbit=0,-10,3.5 --look=30,0`, windowed), with a temporary per-frame
  test of the segment from the orbit point to the camera against the level: old arm 16 of 480–510 frames behind
  geometry per run, new arm 0 in three runs (and 0 vs 2 with a pitching spin). fix-wall-spin-level-41/60/83.png: no
  wall interior; at arm 0.4 m she is hidden and the view looks along the hall; at 3.5 m she is seen from the front
  with the wall behind her. The overlay in Play now shows the play camera's position and no free-camera speed.

# Viewer checklist: milestone 4 (hand-to-hand combat)

Visual judgments made by Claude from screenshots on 2026-10-18; pending user review of the feel.

Date: 2026-10-18 · Machine: Apple M1 Max · Godot 4.7.2 · Commit: a60e946 (code under test; the docs commit follows it)

Screenshots: `oni-legal-data/screenshots/m4/` (not committed). Numbers from the real-data tests (every placed class has
every reaction, get-up and death lookup; every placed class spars with Konoko; seven classes have no attacks), the duel
check (12 duels) and the walk check (30 runs, movement unchanged).

## Moments (AE level 1, a striker_easy_1 partner)
| Moment | Overlay | Looks right | Screenshot |
|---|---|---|---|
| Combo | `KONCOMcomb_p_p_p 2/42`, `attack KONCOMcomb_p_p_p`, `lock striker_easy_1 7 u, 40/40`, last hit `KONCOMcomb_p_p … blocked, 0 dmg, Block`; 120 FPS | Yes: the two close (7 units, cylinders touching), Konoko mid-punch into his guard; the (non-passive) striker blocked the second punch, so his bar stays full | combo.png |
| Throw mid-way (running Lariat) | `KONCOMrun_throw_fw 33/100`, last hit `KONCOMrun_throw_fw_tgt konoko_generic → striker_easy_1: thrown, 20 dmg`, `lock … 6 u, 20/40`; 97 FPS | Yes: Konoko is up on his shoulders in the leap of her running throw, the two bodies in contact at her hands and legs; his bar at half | throw.png |
| Knockdown | `KONCOMidle1 7/60`, last hit `KONCOMpunch_lowa konoko_generic → striker_easy_1: hit, 11 dmg, KnockdownFoot`, `29/40`; 119 FPS | Yes: the striker flat on his back on the floor, his feet at hers (a lying body keeps its standing cylinder at the feet point: note only); his bar at about three quarters | knockdown.png |
| Get-up | `KONCOMidle2`, `29/40`, last hit still the low punch; 120 FPS | Yes: lying at 205 and 215 ticks, rising (crouched, mid-get-up) at 225 and 235, standing at 250 (an extra shot; 235 is not yet standing, so the brief's "standing in the last" holds one shot later) | getup-205.png, getup-215.png, getup-225.png, getup-235.png, getup-250.png |
| Block (blue flash) | `KONCOMcomb_p 2/16`, `attack KONCOMcomb_p`, `lock striker_easy_1 11 u, 40/40`, last hit `-` (the overlay lags up to 15 ticks; the duel line and the flash show the block); 98 FPS | Yes: the striker in his block pose, tinted blue all over, Konoko's jab on his guard; bar full | block.png |
| Soft lock: backing away facing him | `Moving · KONOKOrun_bk_rt 4/19 · 4.0 m/s · Combat`, `lock striker_easy_1 37 u`; 99 FPS | Yes: Konoko runs backwards away from him with her face and chest toward him; the lock holds at 37 units | lock-back.png |
| Jump flip | `Airborne · KONOKOjump_fw_crouch 14/112 · in air`, `attack KONOKOjump_fw_crouch`; 99 FPS | Yes: upside down mid-flip, legs tucked, health bar above her | flip.png |

Duels (`scripts/duel-check.sh`, windowed): 12 of 12 `ok` (AE and vanilla alike: levels 1, 3, 8, 11, 13, 19 against
striker, comguy, tanker, ninja, red, elite; 0 inside, 0 overlapping, the partner killed in levels 1, 3, 11, 13 and
brought to half or less in 8 and 19); FPS 118–121. Duel FPS screenshot (AE level 8, tanker_easy_1, after
`--settle=300`): 120 FPS, 262,871 primitives, 1,035 draw calls (duel-fps.png). Walk checks: 119–121 FPS (30 of 30 `ok`).

## Pending the user (needs a person at the keyboard)
- The feel of the fight (Done-when 7): left/right click punch and kick, combos (P,P,P; P,P,K; K,K,K; K,K,forward+K),
  direction attacks, crouch attacks, Rising Fury (crouch, release, punch), the Willow and Twister kicks, running and
  jumping attacks, the flip (`--flip-lift` to try the optional lift), throws (forward + punch/kick next to an opponent),
  get-ups (a direction or a button while lying), R respawn.
- The combat stance (replaced the soft lock on 2026-10-18, spec §8): after a punch or kick she faces where the camera
  looks for about 5 s after the last exchange; W/S/A/D are her forward, back run and sidesteps. A lying opponent takes
  one hit, then hits glance off until he is up (R-FallenOnce).
- Sparring: G spawn, [ ] class, P passive, −/= aggression, X clear, F10 panel; how often partners guard and how hard
  they hit.
- Knockback distance and duration (0.4 × damage over 8 ticks), the block angle (20°), Konoko's invulnerable knockdowns.

## Findings
- No code change: no screenshot matched a row of the decision table that calls for one. Every FPS reading was 97 or more.
- Get-up timing: the striker is still rising at 235 ticks after the low punch and standing at 250 (getup-250.png, an
  extra shot), so the brief's four waits catch lying, lying, rising, rising. Within what a dazed time of 96–138 ticks
  plus the get-up's length allows; not a defect.
- Getting up next to her (getup-225.png, getup-235.png): the striker rises with his feet at hers and his crouched body
  overlaps her shins in the picture. His cylinder is at the feet point at 7+ units (touching, not inside; the duel check
  counts 0 overlapping), so this is the lying-body note of the decision table plus the get-up pose reaching over the
  feet point; note only, for the feel review.
- The overlay lags the picture by up to 15 ticks (block.png shows `last hit -` while the flash is already on).
- The duel lines report 1388–1390 ticks windowed against 1539 headless for the same script, with identical health,
  hit and block counts (cause not investigated; both runs pass). Note for a later look at the duel-check line.

# Viewer checklist: milestone 4b (firearms)

Visual judgments made by Claude from screenshots on 2026-10-19; pending user review of the feel.

Date: 2026-10-19 · Machine: Apple M1 Max · Godot 4.7.2 · Commit: 25e4ff6 (code under test, on top of 105d5fb; the docs commit follows it)

Screenshots: `oni-legal-data/screenshots/m4b/` (not committed), AE data. Taken with scripted ranges
(`--range=CLASS --weapon=NAME --passive`: the partner never shoots back, so the moment is Konoko's) and
`--freeze-orbit=80,-8,5` (or `-80,-8,5`) for a side view of the frozen moment; the overlay text lags the picture by up
to 15 ticks and its FPS is Godot's one-second average, which still includes the level load in runs shorter than about
two seconds (pickup.png 83, reload.png 80: not a frame-rate reading). Numbers from the real-data tests (every weapon
and the 160 reachable particle classes load in both sets; every placed armed class fires, reloads and is hit), the range
check (22 runs), the duel check (12) and the walk check (30).

## Weapons firing (Konoko, AE)
| Weapon | Level, partner | Overlay | Looks right | Screenshot |
|---|---|---|---|---|
| w1_tap Defender | 1, striker_easy_1 | `w1_tap 9/10 +2 clips`, `KONPISidle1`, `RightPistol`; 120 FPS | Yes: muzzle flash at her pistol, the bolt on its way, the red laser from the gun to the striker (it ends on his thighs: the laser follows the barrel, the shots the crosshair point) | fire-w1_tap.png |
| w2_sap SMG | 3, comguy_1 | `w2_sap 29/30 +2 clips` (the meter already reads `27/30`: the overlay lags the picture); 120 FPS | Yes: muzzle flash, yellow tracers reaching the comguy, impact sparks at his feet | fire-w2_sap.png |
| w3_phr phase rifle | 8, tanker_easy_1 | `w3_phr 9/10 +2 cells`, `RightRifle`; 120 FPS | Yes: blue beam from the muzzle to the tanker with energy rings along it and the yellow bolt; a thin white streak below the muzzle (a short-lived particle drawn as a long beam; placeholder look, milestone 7) | fire-w3_phr.png |
| w4_psm phase stream | 9, red_easy_1 | `w4_psm 292/300 +2 cells`, last shot `w4_psm_p01a konoko_generic → red_easy_1: 4 dmg`; 120 FPS | Yes: cyan glow at the muzzle, the stream's pale panels drifting to the red | fire-w4_psm.png |
| w5_sbg superball gun | 11, ninja_easy_1 | `w5_sbg 3/4 +2 clips`; 120 FPS | Yes: the ball in flight with its smoke trail and spin stripes, low toward the ninja (gravity) | fire-w5_sbg.png |
| w6_vdg Van de Graaff | 19, elite_med_1 | `w6_vdg 4/5 +2 cells`; 120 FPS | Yes: blue-white arcs crossing to the elite and crackling on his gun arm | fire-w6_vdg.png |
| w7_scc scram cannon | 1, striker_easy_1 | `w7_scc 4/5 +2 clips`; 120 FPS | Yes: the ring of ten darts halfway to the striker | fire-w7_scc.png |
| w8_mbo mercury bow | 3, comguy_1 | `w8_mbo 1/2 +2 clips`, last shot `w8_mbo_p01 … comguy_1: 63 dmg, KnockdownHead`; 120 FPS | Yes: the bolt's white-blue impact flash at the comguy, who is going down; his own rifle hangs in the air beside him (dropped at the knockdown's start, R-Drop) | fire-w8_mbo.png |
| w9_scr screamer | 8, tanker_easy_1 | `w9_scr 5/6 +2 cells`; 120 FPS | Yes: the warhead's smoke trail and its flash at the tanker | fire-w9_scr.png |
| w11_ba1 Wave Motion Cannon | 9, red_easy_1 | `w11_ba1 17/20 +3 cells`; 72 FPS (a 1.5 s run: the load is still in Godot's average, not a frame-rate reading) | Yes: after the 75-tick warm-up the grenade's fireball at the red with orange sparks spraying out | fire-w11_ba1.png |

## Moments (AE)
| Moment | Overlay | Looks right | Screenshot |
|---|---|---|---|
| Explosion (w5_sbg, level 11) | `w5_sbg 3/4 +2 clips`; 120 FPS | Yes: the ball's yellow-orange blast at the ninja's feet; his superball gun flies off (blown up, R-Drop) | explosion-w5_sbg.png |
| Explosion (w11_ba1, level 9) | `w11_ba1 20/20 +3 cells` (the meter `17/20`); 74 FPS (short run, load included) | Yes: fireball and sparks at the red, five ticks after fire-w11_ba1.png | explosion-w11_ba1.png |
| Homing (w6_vdg, level 19) | `w6_vdg 5/5 +2 cells` (the meter `4/5`); 120 FPS | Yes: the arcs leave her gun as separate blue bolts heading for the elite's chest | homing-w6_vdg.png |
| Homing (w9_scr, level 8) | `w9_scr 5/6 +2 cells`; 120 FPS | Yes: the warhead in flight on its smoke trail, short of the tanker | homing-w9_scr.png |
| Disarm mid-way (level 1, her pistol holstered) | `KONPISthrow_fw_p 47/150`, `w1_tap 9/10 +3 clips holstered`, meter `9/10  +3  holstered`; 120 FPS | Yes: Konoko has his gun arm, the striker bent toward her | disarm.png |
| Disarm done | `KONPISthrow_fw_p 140/150`, `w1_tap 10/10 +3 clips` (his full pistol), last hit `KONPISthrow_fw_p_tgt … thrown, 20 dmg`; 120 FPS | Yes: Konoko aims his pistol (laser on), the striker on his back; her own holstered pistol lies at her feet | disarm-after.png |
| Knockdown drops the gun (level 1) | `KONCOMpunch_lowa 24/30`, last hit `… KnockdownFoot`; 120 FPS | Yes: the sweep takes the striker off his feet (red hit flash) and his pistol falls behind him | knockdown-drop.png |
| Pickup (level 1, E then Q) | `weapon: unarmed` (the overlay lags); 80 FPS (short run, load included); the pickup pose | Yes: Konoko crouched over her dropped pistol on the floor, hand at it | pickup.png |
| Reload (level 1) | `w1_tap 9/10 +3 clips reloading`; the meter reads `9/10  +3  reloading`, ending at its right edge; 80 FPS (short run, load included) | Yes: the reload overlay raises the gun to her face (the laser points up with the barrel) | reload.png |
| HUD (level 1, camera behind her) | `w1_tap 8/10 +2 clips`, `aim striker_easy_1#2`, last shot `… 9 dmg, overlay`; 120 FPS | Yes: the green crosshair at the screen centre (the locked one: the ray is on the striker), the meter bottom right `7/10  +2` with its ring; but the crosshair sits on the back of her head and the striker stands behind her (see Findings) | hud.png |
| Heavy fire (level 19, her w4_psm vs three w2_sap) | `particles 200 (dropped 0) · drawn 170 in 6 draw calls`, last shot `w4_psm_p01a k4_K → elite_med_1: 4 dmg, Stagger`, health 49/200; 120 FPS | Yes: an elite firing at her from close by, the stream's glow at her gun and tracer sparks around them; 120 FPS with 200 live particles | heavy-fire.png |

Final windowed checks (2026-10-19, on 25e4ff6 plus docs): `dotnet test` 692 passed, 0 skipped (689 in the plan, +2 from the Task 14 fix and +1 from the Task 24 fix). Range checks (`scripts/range-check.sh`): 22 of 22 `ok`, exit 0 (the ten real weapons in levels 1, 3, 8, 9, 11, 19 of both sets plus the heavy-fire run; 0 tunnelled, 0 dropped; peaks 45–1079 live particles). FPS at the end (the average over the settle frames): 119–120 in 20 runs, 103 (vanilla heavy fire), 113 (vanilla w9_scr) and 68 (AE w5_sbg), all above 60; the lowest reading while 200+ particles lived: 115–120 in 8 runs and 78 in one (vanilla w9_scr), never 120 consecutive frames below 60, so no run failed the gate. The three low end readings and the 78 are not explained here (the first and last runs of a series, a shared machine, Godot's one-second average); each stayed above 60 on average and below it for fewer than 120 consecutive frames. Duels: 12 of 12 `ok`, 117–120 FPS. Walk checks: 30 of 30 `ok`, 120–145 FPS. Baseline (headless, before the screenshots): the same 22 + 12 + 30 `ok` lines and `scripts/viewer-smoke.sh` 30 lines, exit 0.

## Pending the user (needs a person at the keyboard)
- The feel of every weapon (Done-when 7): rates, recoil (w1 pitches up about 0.2 rad over a 10-shot burst), the phase
  stream's stun, the superball's bounce and fuse (tap to explode on impact, hold to bounce), the scram cannon's spread,
  the mercury bow's knockdown, the screamer's and the Van de Graaff's homing, blast falloff, knockback, the wave motion
  cannon's warm-up.
- The controls: left click fire (punch unarmed), F punch, right click kick, middle click fire2, R reload, Q pick up or
  holster/draw, E drop, F5 respawn, G spawn; auto-reload when firing on empty (also with the trigger held, except the player's semi-automatic `w1_tap`, R-SemiAuto:
  it reloads on the next click on the empty magazine).
- Aiming without assist: the crosshair is the screen centre, so with the default camera (behind her, pitch −0.25 rad)
  it sat on the back of her head and the target was hidden behind her at 4 m (hud.png). Done after the feel test:
  R-ShoulderCam (below).
- The pickup reach (6 units around, 8 since playtest 4; Mid from 6 to 14 above the feet), the hit overlays, whether holstered weapons
  should show (they are hidden), self-damage from the SBG's fragments (blast radius 40: a ball exploding 4 m away blows
  the shooter up and she drops her gun).
- Sparring with guns: the F10 panel's partner weapon, how often they shoot, their accuracy and reloads.

## Findings
- Fix (Task 25): the ammo line above the meter ran off the screen's right edge when it said `holstered` or `reloading`
  (`9/10 +3 holster`, `9/10 +3 reloadi`; before: disarm-before.png and reload-before.png, taken at 105d5fb). It is now right-aligned
  to the meter's right edge, 320 px wide (`WeaponHud.RoundsWidth`); after: reload.png (`9/10  +3  reloading`), disarm.png (`9/10  +3  holstered`), both ending at the meter's right edge. Godot-only (no unit
  test reaches the HUD layout).
- Fix (Task 24): with the trigger held through a burst's last shot, the pistol stayed at `0/10 +1 clips`; holding the
  trigger on an empty magazine now reloads (R-Reload's auto-reload, weapons.md §10).
- The laser sight follows the barrel, which in the stand pose points a little below and beside the crosshair point
  (fire-w1_tap.png: the laser ends on the striker's thighs, the bolts go to the crosshair point). Note for the feel
  review.
- fire-w3_phr.png: a thin white streak below the phase rifle's muzzle, a short-lived particle drawn as a long beam by
  the placeholder look (R-BeamLength); left for milestone 7's particle look.
- `--orbit` cannot give a side view of an armed Konoko (the combat stance turns her to the camera); `--freeze-orbit`
  (Task 24) moves the camera when the scripted run freezes. The scripts must run under bash: zsh does not split an
  unquoted `$side`, and the first take silently ignored `--passive --freeze-orbit` (the plan's snippets use arrays).
- The range check's partners hold their fire until Konoko has reloaded and fired (Task 24, weapons.md §10); a fair
  fight with the disabling weapons (w4 stun, w8 knockdown, w5 self-blast) keeps her from the reload and fire cycle,
  which is Oni's behaviour, not a defect.
- The frame-rate gate of the windowed range check is sustained (Task 24 fix, weapons.md §10): 120 consecutive frames
  below 60 while 200+ particles live fail a run, and the average over the settle frames must be 60 or more. Every
  particle batch is created when Play starts (`ParticleView.Prewarm`, particles.md §12). Overlay FPS in runs under about
  two seconds (fire-w11_ba1 72, explosion-w11_ba1 74, pickup 80, reload 80) still includes the load; they are not
  readings of the frame rate.
- A shot gives no Hit overlay to a fallen or airborne victim (Task 14 fix, weapons.md §10): the hit flash and knockback
  of the knockdowns (knockdown-drop.png) are the reaction, not the overlay.

## M4b feel-test follow-ups (branch `m4b-feel`, pending the user)
- Dropped weapons stay (R-Drop, remaster): drop a gun (E) or knock an armed partner down and wait well over 90 s: the
  gun still lies there. With `--weapon-fade` it lies 80 s, then fades out over 10 s and is gone (placed guns never fade).
- R-SemiAuto: with `w1_tap` (level 2's start, or from the B rack) each left click fires one shot, holding fires one shot only, and a click
  during the shot delay fires as soon as it ends; a click while she cannot fire (drawing, picking up, stunned, punching,
  reloading) waits at most 8 ticks for the trigger to connect, then is dropped; `w2_sap` still fires while held, and
  partners with `w1_tap` still fire short bursts.
- Weapon rack: B (or `--armory`) lays w1…w9 and w11 in a row 3 m in front of Konoko, 1.75 m apart, w1 on her left, each
  with two clips (red boxes) or cells (green) just beyond it; all fall to the floor; Q picks each up, full; B again
  replaces the row (what she picked up stays hers). In a narrow room some land beyond walls or on a floor below.
- R-ShoulderCam: draw a weapon (Q) and the camera glides (about a quarter second) over her right shoulder, 2 m
  behind: Konoko left of the centre, the crosshair clear of her body, the laser (w1, w3) ending at the crosshair on a
  standing partner; holster, drop or die and it glides back behind her; a closer zoom (wheel) is kept. Turn with a wall
  at her right: the camera slides in toward her (over about 0.05 s, not in one frame) instead of entering the wall, and
  slides back out when it ends (the status line's `side` shows the offset). Seen by Claude (2026-10-19, AE level 1,
  `--range=striker_easy_1 --weapon=w1_tap --passive`): Konoko left of centre, the locked crosshair on the striker, the
  laser ending at its ring; arm 2.1 m. A wall behind her (arm 0.9 m) keeps the camera outside it. The wall-on-the-right
  case is still not screenshot-checked: no scripted set-up put a wall within 0.85 m of her right side (fix round 1).

# Viewer checklist: milestone 5a (level scripts, objects, sound, cutscenes)

Visual judgments made by Claude from `--screenshot` runs (never desktop captures), pending user review. Screenshots
stay outside the repository.

## Play integration (Task 30)
- Ctrl uses: at console 11 of level 1 (`--spawn=-1100.3,-340,-100.3,0`) the bottom prompt names CTRL and the console
  (the data's own message); `use` in an input script uses it (the screen turns to static). Shift and C crouch, Ctrl
  does not.
- Cutscene camera: from save point 1 the swing cutscene's `KonokoCam01`/`KonokoCam02` move frames Konoko on the beam
  from above with the 45° vertical field of view, the bars, Griffin's portrait and the subtitle in the lower bar. The
  original's camera has a vertical field of view with a fixed 4:3 aspect [L], so a wider window shows more at the sides
  and the same height.
- Skip: `--from-save=1 --input=wait:100t,skip,…` fades to black, runs the swing cutscene's remaining 3,158 ticks unseen
  and stops at its `letterbox 0` (tick 3,258) in about 1.4 s including the 20-tick fade; play resumes in the office
  with the health tutorial and the autosave of save point 2 already made, 0 script errors.
- Labels (L or `--labels`): yellow for Konoko (`char_0 · Konoko`, `player`, the training task waiting on her animation
  type), white for the others, a constant size on screen, through walls.
- Level end: `--from-save=1 "--exec=60:win"` loads level 2 at save point 0 (Konoko with level 2's `w1_tap` and one clip:
  nothing carried over) and its `intro` cutscene runs with the bars and the director's camera.
- Death: Konoko's death runs the level's own die script (its fade), then the death screen; Retry loads the level's
  latest save point (`play: level 1 at save point 2 (latest stored: 2)`, her saved weapon back), Restart point 0.

## Level 1 to level 2 (Task 32, AE, 120 FPS in every picture taken after the level settled)
Pictures from windowed runs (`--screenshot`; a route cut short with `--playthrough` for the moments deep in the level):
- `32-training-start`: the training hall at tick 1,300, the orange training message at the top, Shinatama's portrait
  at the top left, steam in the hall.
- `32-console`: Konoko at training console 10 in its use animation, the console's static screen, the next
  instruction at the top.
- `32-door-opening`: past training door 98 after `train_door` unlocked it, the door instruction at the top.
- `32-dummy-fight`: Konoko punching the red hit-flash dummy in the combat stance.
- `32-glass`: the firing range after the first magazine: the pistol's muzzle flash, broken target frames, the two
  droids standing by, shards on the floor, the last round of the magazine going.
- `32-swing-cutscene` (save point 1, tick 400): the bars, Griffin's portrait at the top left, Kerr and Griffin in
  the control room, Kerr's subtitle in the lower bar.
- `32-alarm-cutscene` (save point 4 and the route's alarm stage): the bars and the alarm striker at the console.
- `32-countdown` (save point 5): the countdown `02:58` at the top right, the compass arrow, Shinatama's subtitle.
- `32-warehouse-fight` (save point 5, Konoko placed in the warehouse): a thug's running kick has knocked her down, a
  striker shooting from behind, health 186, the countdown at `02:56`.
- `32-outro` (save point 5 and the route's end stage): the bars, the forklift raised by the outro's scenery
  animations and the truck.
- `32-level2-intro` (level 2, tick 393): the bars and the intro's first shot of the office.

Findings:
- With `--from-save=K` in an unattended run there is no stored continue, so Konoko stays at the level's player start
  while the level runs from point K (unattended runs never read the player's saves); pictures place her with
  `--spawn` or a route's `goto`.
- The sparring milestone's green health bars float over every character, Konoko and the cutscene actors included. Oni
  had none (original); a modern game might keep them for enemies only and hide them in cutscenes (recommended).
- The debug overlay (F1 hides its help) is on in every picture.

## Pending the user (needs a person at the keyboard)
- Play level 1 from the start to its end with Ctrl, Tab, O, Esc/Enter and the console, die once and retry, and watch
  level 2's opening (spec Done-when 5). The training teaches Oni's controls: while a lesson waits for a move she faces
  where the camera looks (R-LessonControls), and the first lesson's turn is made with the mouse (R-MouseTurn).
- Listen to the dialogue, music, ambience and game sounds in level 1 (Task 28's mix), and judge the skip's feel
  (20-tick fades, about 1.4 s for the swing cutscene).

# Viewer checklist: original-style HUD (branch `hud-original`)

Visual judgments made by Claude from windowed `--screenshot` pictures on 2026-10-23 (AE, `--no-overlay`), pending
user review. Pictures are kept outside the repo (scratchpad `hud/shots/`). Rules: docs/formats/hud.md.

## Moments
- `l2_1080` (1920×1080, level 2 after the intro skip): the weapon dial bottom left (w1_tap's own ring of ten rounds,
  one spare clip at 9 o'clock, the compass arc toward the objective, the up/down arrow circle at 3 o'clock), the
  ammo number "10 /10" dimmed (holstered) with "+1" below; the health dial bottom right full green with one hypo mark;
  the objective marker clamped to the right edge with its arrow and "41 m".
- `marker_b` (1920×1080, same moment, camera turned toward the target): the marker over the target, no arrow.
- `bar` (1920×1080, level 1 range vs striker_easy_1, w1_tap; the enemy bars are gone since playtest 6): 7/10 rounds as the ring's arc, the weapon icon while drawn, the health dial
  yellow-green after his shots with the hit quadrant lit at the top (he is ahead).
- `console` (1920×1080, level 1 `level_1a`): the text console in the skin's frame, the stretched picture, the heading
  and body in Tahoma 7 bold orange (Cyrillic correct), the data's own «Закрыть» button.
- `objective` (1920×1080, level 2, O): the objective page and its hint in the pause screen's two frames.
- `msg720` (1280×720, level 1 training, H): the dials hidden by the training (`ui_show_element`), the help pictures
  and labels, the training message in the original's area between the dials with its cyan span.
- `help720` (1280×720, level 1 range, w3_phr, H): help labels beside visible dials, energy cells, the ammo number
  hidden while the help shows.
- `classic43` (1024×768, `--classic-font --hud-mirror --hud-help`): the decoded bitmap Tahoma (sharp, Cyrillic),
  health on the left, the weapon on the right, the help mirrored.

## Pending the user (needs a person at the keyboard)
- Judge the dials' size (`[hud] scale`, default 0.6) and the ammo number's readability at your resolution; try
  `mirror`.
- Fight a few enemies: the marker's fade near a target and its pulse on a new one.
- Read a few text consoles (scrolling with the wheel when a page is long) and compare with your memory of the original.

## Findings
- The original's compass and hit quadrants read her facing; ours read the camera heading (the player steers by it).
- Shields and cloaks have no runtime amounts in the simulation yet: their arcs stay empty.
- The LSI is shown as the text "LSI" at the health dial's centre (its icon is missing in both sets).

# Viewer checklist: milestone 5b-1 (perception, awareness and stealth)

Judgments made by Claude from windowed `--screenshot` runs and the checks, pending user review. Screenshots stay
outside the repository. Rules: docs/formats/ai.md §2–§4 (as built: §2.4).

## Moments
- Awareness marks (Task 12, level 1 with `--ai-debug`): a "?" fades in over a guard that glances at Konoko's sprint,
  then cross-fades to "!" when it fights; none over friends, the dead or during cutscenes; none with
  `awareness_indicator` off. Playtest 3 (the user: "!" should not stay through the whole battle): "!" now shows for
  2 s per alert, then fades out and stays hidden while the fight goes on; it returns only after the guard loses her
  (turns "?" or back to its job) and re-notices her (hud.md R-AwarenessMark). Windowed screenshots of level 1's first
  fight: "!" over the guard about 1 s in, gone about 4 s in.
- AI debug overlay (F11, `--ai-debug`): each AI's central (green) and peripheral (blue) cones at its eye, the noise
  rings of the last second coloured by type, and under the feet `alert · state · top contact strength · clock`; the L
  labels gain the same `ai:` line.
- The ai-check's scenarios (`scripts/ai-check.sh`, ai.md §2.4) pass in both sets, headless and windowed.
- Frame rate after `--settle=300` with scripts and AI running (AE, M1 Max, 120 Hz display): see "Findings".

## Pending the user (needs a person at the keyboard)
- The feel test of level 1 (spec §1 Done-when 5): sneak up behind the warehouse guards walking, then sprint; fight
  next to a closed door with someone behind it, then fire a shot there; let a guard investigate and give up; use the
  bay 4 alarm console; watch the "?"/"!" marks and listen to the callouts. Then level 2's opening rooms.
- Decide whether the marks are too subtle or too loud (`[hud] awareness_indicator`; size and fade are Task 12's).

What you see → where to look:

| Seen in play | Owning task · file · test |
|---|---|
| Noticed through a wall or a closed door by fists, footsteps or a taunt | Task 8 · `Ai/AiHearing.cs` (R-HearingInterim; walls do not block until 5b-2) · `AiHearingTests`, ai-check stage "door" |
| Seen through a wall or a closed door | Task 4/6 · `Domain/LevelCollision.cs` (sight set), `Ai/AiVision.cs` · `SightCastTests`, `AiVisionTests` |
| Not noticed when sprinting right behind a guard | Task 5/9 · `Sound/GameSounds.cs` (footstep AI noise), `Ai/AiBrain.cs` · `AiScenarioTests`, ai-check stage "sprint" |
| Noticed when walking behind a guard | Task 8/9 · `Ai/AiHearing.cs` (6-in-240), ruling "Unimportant noises" · `AiHearingTests`, ai-check stage "sneak" |
| An investigation that walks into a wall forever, or never ends | Task 9 · `Ai/AiBrain.cs`, `Level/ScriptedBrain.cs` (unstick, 600-tick look, decay) · `AiBrainTests`, ai-check stage "the investigation ends" |
| A mark over a friend, a corpse, or during a cutscene; "!" that stays up through a fight | Task 12 · `Presentation/AwarenessMarks.cs`, `game/src/HudMarks.cs` · `AwarenessMarksTests` |
| A callout over a script's dialogue line, or a missing subtitle | Task 10 · `Sound/SoundState.cs` (`Callout`), `Level/TextState.cs` · `AiCalloutTests`, `DialogueTests` |
| A guard startles twice, or turns into a fight without a startle | Task 10 · `Ai/AiBrain.cs` (R-Startle) · `AiStartleTests` |
| An alarm that alerts nobody, or the wrong guards | Task 11 · `Ai/AiSystem.cs` (`TripAlarm`) · `AlarmTests`, `AiRealDataTests` |
| A retry that plays differently from the first try | Task 14 · `LevelWorld.StateHash` · `CheckpointTests.Retry_while_ais_pursue_equals_a_fresh_load_at_that_save_point` |
| FPS < 60 | Task 14 · perception cost · `AiRealDataTests.Perception_of_level_2_costs_under_1_ms_per_tick_on_a_box_world` |

## Findings
- Frame rate, windowed `--play --from-save=K --script-check=10 --settle=300` (scripts and AI running): level 1 (save
  point 5, the warehouse with four enemies) 119/120, level 2 120/118, level 3 119/120, level 4 120/120 FPS (AE/vanilla);
  the ai-check windowed 117–120 FPS. The Perception phase of level 2's 38 AIs takes a median 0.2 ms per tick.
- The ai-check needs level 1's bay 4 alarm to go through the level's own `alarm_trig` cutscene: its strikers ignore
  the player until the cutscene ends (the level's script), so the console's alarm contact on her changes nothing for
  them; level 2's group-1 ambusher likewise ignores the alarm while locked into its ambush path (original).
- Windowed checks (2026-10-24): walk 30 `ok` at 118–121 FPS, duel 12 at 117–120, playthrough 119 (AE) / 115
  (vanilla), script-check level 1 at 120. The range check's ends were 115–120 FPS, but every run's lowest reading
  while 200+ particles lived was 12–25 FPS and one run (AE level 9 w4_psm) stayed under 60 for 120 frames and failed,
  while eight to eleven foreign headless Godot processes of another project each used a full core; re-run, it passed,
  and the pre-5b-1 commit shows the same 12–19 FPS minima under the same load (not a 5b-1 regression). Re-run the range
  check on an idle machine.

# Viewer checklist: milestone 5b-2 (navigation)

Judgments made by Claude from windowed `--screenshot` runs and the checks, pending user review. Screenshots stay
outside the repository. Rules: docs/formats/ai.md §5 (as built in 5b-2), §7 R-Nav.

## Moments
- Debug views (Task 9, level 1 from save point 4 with `--ai-debug --nav-grid --labels`; `Bay1_Thug_1` at flag 46
  ignoring the player, sent by `ai2_movetoflag` to flag 47 beyond door 16): with the door unlocked, at tick 30 it
  stands at the door's wait point, its route yellow, `wait door 16` under its feet and on its label; by tick 50 the
  door slides open and the route turns cyan, `route 1/2`; at tick 100 it is through, `route 2/2`. With the door locked
  (as the level has it there) the guard stands with `nopath NoRoute` (its red cross marks flag 47 behind the wall);
  the Shift+F9 view shows door 16's connection post red beside the doorway and the characters' stamped cells as
  magenta crosses round their feet.
- Frame rate with both overlays on (level 1, save point 5, `--script-check=10 --settle=300`): 120 FPS, the same state
  hash as without them (presentation only).
- The ai-check's navigation stages (Task 11; ai.md §5 "the checks"): a guard round level 1's crate stack (flags 51 →
  52), one up a staircase (flags 68 → 70), an alarm run to console 9 that uses it, level 2's partner cops walking
  their path legs; both sets, headless and windowed, with no `unstick`, `nopath` or `wallrun` line but the one
  allow-listed alarm-cutscene line of level 1.

## Pending the user (needs a person at the keyboard)
- The feel test of level 1 (spec §1 Done-when 5): watch the warehouse patrols walk round the crates and up the stairs
  (F11 shows their routes), fire a shot behind a closed door and see the guard come through it, lock a door and see it
  stop and give up, run past several enemies so they chase you through rooms, trip the bay 4 alarm. Then level 2's
  opening rooms with the partner cops.

What you see → where to look:

| Seen in play | Owning task · file · test |
|---|---|
| A patrol stuck at a crate or a pillar | Task 2/5 · `Nav/RoomGridSearch.cs`, `Nav/NavMover.cs` · `NavMoverTests.A_patrol_walks_around_a_crate_to_its_point_without_unstick`, ai-check stage "around the crates" |
| An enemy running at a wall (`wallrun` in the log) | Task 5 · `Nav/NavMover.cs` (re-plans, wall runs) · `NavMoverTests.Sixty_ticks_of_moving_into_a_wall_log_one_wallrun` |
| An enemy pushing a closed door, or hesitating long at one | Task 6 · `Nav/NavMover.cs` (`AtDoor`, `WaitPoint`) · `NavDoorTests` |
| An enemy that does not follow through an open (or closed, unlocked) door | Task 6/7 · `Nav/NavMover.cs`, `Ai/AiBrain.cs` (pursuit by path) · `AiScenarioTests`, ai-check stage "chase through the closed unlocked door" |
| An enemy that walks through a locked door, or chases forever behind one | Task 3/7 · `Nav/NavPlanner.cs` (`DoorLets`), `Ai/AiBrain.cs` · `NavPlannerTests.A_locked_door_is_no_edge_and_a_closed_unlocked_one_is`, ai-check stage "the glance ends" |
| A crowd jammed in a doorway | Task 6 · `Nav/NavMover.cs` (avoidance) · `NavAvoidanceTests.Two_ais_meeting_head_on_in_a_doorway_pass_within_60_ticks` |
| An enemy that never climbs a staircase | Task 2/5 · stair bands, `NavLocator` · `NavRealDataTests.Every_stair_room_of_levels_1_to_4_has_a_path_between_its_outlets`, ai-check stage "up the stairs" |
| A stutter when many enemies start chasing | Task 4/10 · `Nav/NavSystem.cs` (budget) · `NavOverlayTests.Thirty_requests_in_one_tick_are_served_in_order_within_the_budget`, `NavBudgetTests.Navigation_of_level_2_with_all_ais_routing_costs_under_1_ms_median_per_tick` |
| Heard through a solid wall, or not heard round a corner | Task 7 · `Ai/AiHearing.cs` · `AiHearingTests` |
| A retry that plays differently | Task 10 · `LevelWorld.StateHash` · `CheckpointTests.Retry_while_ais_walk_routes_equals_a_fresh_load_at_that_save_point` |
| FPS < 60 | Task 10 · `Nav/NavSystem.cs` (`ExpansionsPerTick`) · windowed `--settle=300` runs (Findings) |

## Findings
- Frame rate, windowed `--play --level=N --from-save=K --script-check=10 --settle=300` (scripts and AI running; level 1
  from save point 5): AE 120 / 120 / 120 / 120 FPS, vanilla 120 / 119 / 120 / 120 (levels 1–4; 120 Hz display), while
  seven or eight foreign headless Godot processes each used a core.
- Under that load the brains' worst tick when all 38 AIs of level 2 are sent across the level at once is 2.9–5.5 ms
  (the 38 graph plans 0.5–0.8 ms of it); the median is 0.34–0.37 ms.
- Windowed checks (Task 11, the same load): walk 30 `ok` at 118–120 FPS; playthrough 117 (AE) / 88 (vanilla); ai-check
  119 / 96 (level 1) and 119 / 115 (level 2); script-check level 1 at 120. The duel check failed one duel per run, twice
  (level 11 against ninja_easy_1, "k4_F lost no health", once AE, once vanilla; alone it passed 3 of 3): a windowed duel
  runs in real time, so its outcome varies; the duel runs without scripts or navigation and Tasks 9–11 change no
  simulation. The range check's heavy-fire runs fell to 10–21 FPS for 120+ frames (18 and then 21 of 22 passed), the
  5b-1 finding under foreign load; re-run both on an idle machine.

# Viewer checklist: milestone 6 (menus, save slots and settings)

Judgments made by Claude from windowed `--screenshot` runs (`scripts/menu-shots.sh`: every screen at 1280×720,
1920×1080, 1024×768 and 2560×1080 in English and Russian) and the checks on 2026-10-24, pending user review. Pictures
stay outside the repository. Rules: docs/formats/hud.md R-MenuSkin and R-HudSkinSeam; the plan's rulings
(docs/superpowers/plans/2026-10-23-milestone6-menus-saves.md).

## Moments
- Main menu (vanilla, slot 1 a game at level 4 on Hard): "ONI NEXTGEN" and our subtitle, seven buttons with Continue
  focused (the orange arrow, the lit frame, three slashes at the cut), "Slot 1: Airfield, Level start · Hard · 1 h 23
  min" under the panel, "Game data: original release" at the bottom right; the grid background fills the 21:9 sides
  and the 4:3 top and bottom.
- Slot list: slot 1 with its summary and date, slot 2 "damaged" (greyed, "The file cannot be read"), slot 3 "empty",
  a Delete button per slot (greyed for the empty one); the delete question over it with No focused.
- New game: Easy / Normal (focused) / Hard, a line about the focused one, "The difficulty stays with the slot".
- Load: four levels by our own titles (Warehouse, Assembly line, Research wing, Airfield) with their save-point counts.
  (Load went in mid-level saves Task 13; Chapter Select lists the levels.)
- Movies: Prologue (video) and four "…: the opening" rows ("Level N · on the game engine"); Training room: four
  levels and the two lines of sandbox keys.
- Settings: Controls (seven of the 26 actions at a time with a scroll bar, three columns of cells, the sensitivity
  rows and Reset all), Audio, Gameplay, Video; the tab under the cursor underlined.
- The pause menu over the dimmed level; the controls help built from the current bindings (two columns); the death
  screen; the loading panel.
- Russian at 1024×768 (the smallest scale): every label inside its button, row or cell. Fixed while checking: the
  Controls tab's «Скорость камеры с геймпада» ran into its slider (now «Камера с геймпада»; a setting's label now
  shrinks rather than overlap its value). The help page's Russian D-pad names («Крестовина вправо») are drawn a little
  smaller to fit their column.
- The HUD through the new font seam (`UiSkin.Hud`): pictures before and after identical to the pixel.

## Pending the user (needs a person at the keyboard)
Start with `godot-mono --path game` (your own settings and saves) or, to keep them untouched, add
`-- --settings=/tmp/m6.cfg --save-root=/tmp/m6-saves`.
1. **Start and Continue (Done-when 1).** A fresh start plays the intro once (vanilla), then the main menu. New game →
   slot 1 → Hard → level 1. Play past the first autosave (the training's end), Esc → Quit to main menu (it asks),
   quit the game, start it again: Continue names slot 1, the level and Hard, and starts at that save point.
   (Since mid-level saves Task 13: Continue names the level only and brings her back where the quit saved.)
2. **Load (Done-when 2).** Load → slot 1 → level 1 lists "Level start" and every save point reached; each starts
   there. With `-- --unlock-all` every level's start is listed. (Gone in mid-level saves Task 13: see its section.)
3. **Slots (Done-when 3).** Games in two slots stay independent; Delete asks and empties only that slot; your 5a
   continue file (`checkpoints-ae.json` / `checkpoints-vanilla.json`, if you had one) appears as slot 1 at the first
   start and is still in the user folder afterwards. (Since mid-level saves Task 13 the 5a file is no longer read.)
4. **Controls (Done-when 4).** Settings → Controls: rebind jump to a free key, then to the key of another action (the
   two swap and the notice names it); a gamepad cell takes a button, a stick or a trigger; Reset all; quit and start
   again: your bindings are kept. Play level 1 with the new keys.
5. **Settings (Done-when 5).** Each volume and the subtitles change at once in Play (pause → Settings → Audio); the
   subtitle size; the HUD toggles and size; window mode, size, vsync, frame-rate limit and field of view; quit and
   start again: all kept.
6. **Movies and Training (Done-when 6).** Movies plays the prologue (vanilla) and the Warehouse's opening, which
   returns to the list when Konoko can move (Esc returns at once). Training room → Warehouse: an empty level with the
   key line at the bottom of the window naming G, X, [ ], P, − =, B, F5 and F10 (in your language); each of those keys
   works there; in a story game they do nothing. Esc → Quit returns to the Training list.
7. **Shapes and FPS (Done-when 7).** Resize the window to a tall, a wide and a small shape with a menu open: it
   re-fits at once and stays readable; mouse, keyboard and pad work in each. The FPS in Play (the overlay's first line, top left) stays ≥ 60.
8. **The pause menu and the death screen.** Esc during level 1's opening (no skip offered) and the pad's Start open
   the pause menu with the world frozen; Resume takes the mouse back; Restart from last save point; Objectives;
   die and use Quit to main menu. (Since mid-level saves: Restart from last autosave; a story game's death brings her
   back, the death screen is a developer run's.)
9. **With a real gamepad** (no pad was connected while the milestone was built; note the pad's model and your OS):
   - The menus: D-pad and left stick move the focus one step per push, A accepts, B goes back, LB / RB change the
     settings tab.
   - Level 1 with the pad: left stick moves (gently: walking pace), right stick turns the camera (no drift when let
     go), A jump, B crouch, X punch, Y kick, RT fire, LT alternate fire, RB use (a console), LB pick up, D-pad up hypo,
     down reload, left drop, right objective, L3 sprint, R3 walk; text pages turn with A and close with B; Back skips
     the opening when a skip is offered; Start opens the pause menu (also during the opening).
   - Controls tab: a pad cell, A, then a button (jump → RB) swaps with Use and names it; a stick or trigger pushed
     half way is taken; Esc or Start cancel; a keyboard cell refuses a pad button with the notice; the new button works
     at once and after a restart; Reset all puts everything back.
   - Unplug the pad in Play while using it: the pause menu opens; plug it back: nothing happens until a button;
     unplug it while the keyboard was last used: nothing happens; unplug it during a pad capture: the capture ends with
     the notice and the keyboard keeps the same focus.
   - "Gamepad camera speed" and "Invert vertical look" change the stick's turn after Resume; "Mouse sensitivity" the
     mouse's.
10. **Sign-off (Done-when 9).** When 1–9 are fine, say so; the milestone is then done.

What you see → where to look:

| Seen | Owning task · file · test |
|---|---|
| A label clipped or overlapping, a screen off-centre at some window shape | Task 12 / 2 · the screen in `game/src/Menus/`, `Widgets.cs`, `Model/MenuLayout.cs` · `MenuLayoutTests`, `scripts/menu-shots.sh` |
| A word missing (`⟦key⟧`) or in the wrong language | Task 1 · `game/text/strings.tsv`, `Localization/StringTable.cs` · `StringTableTests` (`Every_key_used_in_game_code_exists`) |
| A key or button that does not rebind, or a swap that loses a binding | Task 8 / 9 · `Controls/Model/InputBindings.cs`, `Controls/InputMapAdapter.cs`, `Menus/ControlsTab.cs` · `InputBindingsTests` |
| A binding forgotten after a restart | Task 8 / 9 · `Settings.cs` (`[controls] bind.*`), `InputBindings.Load` · `InputBindingCodecTests` |
| A slot that does not continue, or continues at the wrong point or difficulty | Task 4 / 6 · `Saves/SaveSlots.cs`, `Saves/SlotCheckpointStore.cs`, `Main.cs` · `SaveSlotTests`, `scripts/menu-runs/new-game-continue.txt` |
| A slot shown as damaged that should not be, or a damaged one overwritten | Task 4 · `Saves/SlotJson.cs`, `Saves/SaveSlotFiles.cs` · `SaveSlotFilesTests` |
| The old continue file not appearing as slot 1 | Task 4 / 6 · `Saves/SlotMigration.cs` · `SlotMigrationTests` |
| Quit to the menu that leaves sound or a film running, or writes the slot | Task 3 / 6 · `Main.cs` (`QuitToMainMenu`), `PlayMode.cs` · `PauseGateTests`, `scripts/menu-runs/quit-in-cutscene.txt` |
| Esc or Start that does not pause, or pauses during a skip or a text page | Task 3 / 9 · `Menus/Model/PauseGate.cs`, `PlayMode._UnhandledInput` · `PauseGateTests` |
| A pad that does not navigate a menu | Task 2 / 9 · `Menus/MenuInput.cs`, `Menus/Model/MenuNavigator.cs` · `MenuNavigatorTests` |
| The right stick turning too fast, too slow, or drifting | Task 9 · `Controls/Model/PadLookMath.cs`, `PlayCamera.cs` · `PadLookMathTests` |
| A setting that does not apply at once or is not kept | Task 7 · `Menus/SettingsScreen.cs`, `VideoApplier.cs`, `Settings.cs` · `VideoOptionsTests` |
| Easy or Hard feeling no different | Task 5 · `LevelWorld.cs` (health factors; AI factors are 5b's) · `DifficultyTests`, `DifficultyRealDataTests` |
| A level opening in Movies that stops too early or never ends | Task 10 · `Menus/Model/MovieCatalog.cs` (`OpeningWatch`) · `MovieCatalogTests`, `MovieRealDataTests` |
| Sandbox keys working in a story game, or not in Training | Task 10 · `PlayMode.cs` (`SandboxKeys`) · Task 10's driven check |
| The HUD looking different from milestone 5b-1 | Task 12 · `Menus/UiSkin.cs` (`UiSkin.Hud`) · `HudSeamTests`, Task 12's HUD pixel diff |
| FPS < 60 in Play from the menus | Task 12 · `Menus/MenuCanvas.cs` (hidden, not processing in Play) · Task 12's `expect fps 60` run |

## Findings
- FPS, windowed, Play started from the menus (scripted: New Game, then the pause menu and two settings tabs opened and
  closed, then level 2 by Load; `wait 300` frames each): AE 120 / 119 / 119, vanilla 119 / 120 / 120 (M1 Max, 120 Hz).
- No window clamp at 2560×1080 on the M1 Max's display; the 2240×960 fallback of `menu-shots.sh` was not needed.
- Batch runs (`--level`, `--play`, every check) still start without the menu and write neither settings nor slots.
- Final verification (2026-10-24): every check passes headless; windowed, walk (114–120 FPS), duel (119–121),
  script (level 1 at 120), playthrough (118/119), ai (117–119) and menu pass. The windowed range check's FPS rule
  failed 2 of 22 runs twice in a row (a different pair each time, 11–37 FPS for 120 frames of heavy fire while
  another project's Godot processes loaded the machine, load average 6–16); under the same conditions the commit
  before milestone 6 (e75f50e) failed 6 of 22 and milestone 6 3 of 22, and the failing cases pass alone on both. The
  same environmental dips as in 5b-1's findings, not a milestone 6 regression; re-run on an idle machine.

# Viewer checklist: milestone 5b-3 (melee AI)

Judgments made by Claude from the checks and windowed runs, pending user review. Screenshots stay outside the
repository. Rules: docs/formats/ai.md §4.2 (as built in 5b-3), §4.5, §7 R-MeleeAI, R-Difficulty.

## Moments
- Debug views (Task 9): the L labels and the F11 overlay add a melee line while an AI fights hand to hand —
  `melee: Punch_Cmbo #2 · token · none` (its technique and move, its attack token, its last reaction), `block · no
  token · blocked` while it guards against a noticed attack; none while it closes in by route, shoots or stands
  passive (`CharacterLabelTests.The_melee_line_names_technique_move_token_and_reaction`).
- The gang fight (Task 11, level 1 from save point 4, `--ai-debug --labels`, three thugs set on Konoko at flag 53):
  at 5 s two thugs hold her tokens (`melee recover · token · none` after a combo, `melee Kick_Cmbo #2 · token · none`)
  and the third, which she had thrown, lies (`melee down · no token · none`); at 9 s she lies after a throw of theirs
  and all three stand round her with `melee no technique · no token · none` — nobody attacks a lying target (they walk
  in to 8 units and wait; in play she gets up at a key). 120 FPS in both.

## Pending the user (needs a person at the keyboard)
- The feel test of level 1 (spec §1 Done-when 5): fight the warehouse thugs and strikers hand to hand. They should
  close in and use their profiles' combos (thugs: punch-punch-punch, kick-kick, the two-fisted smash; strikers also
  low kicks, back kicks, a jump kick and the low kick into a forward throw), block about a quarter (thugs) or half
  (strikers) of the blows their guard could take and dodge some (strikers roll away; thugs never dodge), lie dazed a
  couple of seconds when knocked down (strikers get up with a kick), circle and wait while two others attack, and wait
  for you to get up rather than punching you on the floor (only their low kicks and punches may still come at you
  lying, as in the original; the first lands, later ones glance off). F11 shows each one's melee line.

What you see → where to look:

| Seen in play | Owning task · file · test |
|---|---|
| An enemy that never attacks, or attacks from too far and whiffs | Task 3/4 · `MeleeChooser.Connects`, `MeleeAi.Position` · `MeleeScenarioTests.The_connect_test_agrees_with_landed_hits` |
| Always the same move, or moves its class cannot do | Task 2/3 · `MeleeKit`, `MeleeChooser.Weight` · `MeleeScenarioTests.Technique_choice_follows_the_mele_weights` |
| Blocks everything, or nothing; dodges too often | Task 5 · `MeleeAi.Defend`, `BlockRoll` · `MeleeScenarioTests.Notice_dodge_and_block_rates_match_the_profile` |
| More than two enemies hitting at once | Task 7 · `MeleeTokens` · `MeleeScenarioTests.Group_fights_keep_at_most_two_attackers`, ai-check stage "gang" |
| An enemy lying too long or too short, or kicked again and again on the floor | Task 6 · `MeleeAi.Down` · `MeleeScenarioTests.Dazed_and_get_up_follow_the_profile` |
| Never thrown by a striker | Task 4 · `MeleeAi.Press` · `MeleeScenarioTests.An_enemy_throws_when_in_range`, ai-check stage "throw" |
| Circling into walls or off ledges | Task 4 · `MeleeGround` · `MeleeAiTests.Circling_and_retreats_never_walk_into_walls_ledges_or_danger_cells` |
| A gunman that punches, or a thug that never punches | Task 8 · `MeleeSwitch`, `ScriptedBrain.Fight` · `MeleeSwitchTests` |
| A retry that plays differently | Task 9 · `LevelWorld.StateHash` · `CheckpointTests.Retry_while_ais_fight_hand_to_hand_resets_techniques_tokens_and_dazes` |
| FPS < 60 in a fight | Task 9/11 · `MeleeAi`, `MeleeGround` · `AiRealDataTests.Melee_costs_little_per_tick`, windowed `--settle=300` runs |

## Findings
- Frame rate, windowed `--play --level=N --script-check=10 --settle=300` (Task 9; scripts and AI running; level 1 from
  save point 5): AE 120 / 118 / 145 / 145, vanilla 145 / 145 / 118 / 120 FPS (levels 1–4), load average 11–15 with
  foreign Godot processes running.
- Frame rate after Task 11, windowed `--script-check=10 --settle=300` (levels 1–4, level 1 from save point 5): AE
  120 / 118 / 120 / 120, vanilla 120 / 120 / 120 / 120 FPS, load average 7–9 with the script check running headless.
- The connect test (spec §5 risk) agrees with what lands in 83–84 % of the duel situations, not the spec's 90 %
  (ai.md §4.2 "Measured (5b-3 Task 11)"): a known gap for the feel test to judge.
- After the final review's press fix (I1: an attack is pressed only when its state and facing launch it; only
  intended launches counted): thug 84.9 % (90 of 106), striker 89.2 % (116 of 130), both sets; 100 seeds 85.7 % /
  89.4 %. Before the fix, counted the same way: 80.0 % / 86.7 %. With the lying-target rule narrowed (low-first
  techniques may start against her on the floor, as in the original): 82.6 % / 88.1 %. Still short of 90 %; the floor
  stays 80 %. In play:
  no more low punches from a thug that meant a standing one after blocking low, and strikers turn their back before a
  back punch or kick (`MeleeScenarioTests.Every_attack_press_launches_the_intended_move`).

# Viewer checklist: milestone 5b-4 (gun combat, dodging and alarms)

Judgments made by Claude from the checks and windowed runs, pending user review. Screenshots stay outside the
repository. Rules: docs/formats/ai.md §4.1, §4.3, §4.4, §4.5, §7, docs/formats/weapons.md §7.

## Moments
- Debug views (Task 8): the L labels and the F11 overlay add a gun line while an AI shoots or runs for a gun, `gun: pistol
  7/10 · Shoot · aim · pulls 3 · dodges 0` (`· blocked` while its line of fire held the last pull; `none · NoGun · get gun
  pistol#12` on a run), none while it fights hand to hand (`CharacterLabelTests`). Not yet looked at in a window.

- A charging striker (Task 12, level 2, AE, `--ai-debug --labels`, `ambush_striker_1` set on her during the intro): at 4 s its overlay reads
  `gun w2_sap 12/30 · Charge · … · pulls 2 · dodges 0` at about 200 units; at 8 s the intro's camera is elsewhere. Screenshots outside the
  repository (`screenshots/m5b4/t12-charge-*`). The labels sit over the help text as in earlier milestones.

## Findings
- Headless, both sets: 8 `range-ai` lines ok, in 820 ticks with her firing back: striker level 1 CMBT 0: 47 pulls, 2 dodges, 158 shot damage on her; striker level 2 CMBT 6: 44 pulls, 1 dodge, 169; striker
  level 3 CMBT 2: 46 pulls, 2 dodges, 177; comguy level 2 CMBT 0: 44 pulls, 2 dodges, 189.
- ai-check: `WH_Striker_D` 10 shots, 16 hits; `Alarm_Bay4_Striker_1` 3 shots, a reload, a charge, its level alarm run; `ambush_striker_1` 15 shots, 2-3 hits in a 230-unit charge; level 3 `Floor1_Striker_10`
  60 shots, 47 hits, 2 dodges, no friendlyfire.
- Standing still at Normal in level 3: 8.8 s under one w2_sap gunman from 33 units, 4.9 s under two. Her 200 health against the feel test: the first thing to judge.
- FPS: deferred (machine load above 10; `--settle=300` runs on levels 1-4 are still to do). The screenshot runs read 120, no verdict at that load.

## Pending the user (needs a person at the keyboard)
- The feel test of level 1 and level 2's opening (spec §6 5b-4, Done-when 5): armed strikers hold and shoot from range,
  Pursuit strikers (level 1's alarm bay, level 2's ambushers) run in firing and stop 20–80 units away, none shoots
  through a friend, a startled first shot goes wide, they roll out of your held bursts (strikers, thugs; a dodge is rarer against a tapped pistol, and there is none during a reload) or
  turn and fire back (comguys), sustained w2 fire knocks you down and takes your gun (judge that too), a striker whose gun runs dry sometimes runs for a gun lying near, else fights hand to hand, and when
  you break line of sight they wait about three seconds and then come to where you are now. Alarm runners keep running
  unless you hurt them (30 damage), then fight back for six seconds and run on. F11 shows each gunman's gun line.

What you see → where to look:

| Seen in play | Owning task · file · test |
|---|---|
| A gunman that never shoots, or shoots through walls | Task 2/3 · `GunAi`, `GunSafety` · `GunSafetyTests`, `ScriptedBrainTests.An_armed_guard_shoots…` |
| Shots through a friend | Task 2 · `GunSafety.FriendInLine` · `GunScenarioTests.A_gunman_never_shoots_through_its_friend` |
| A charger that runs into you or never stops | Task 3 · `GunAi.BeginCharge`, `ScriptedBrain.Charge` · `ScriptedBrainTests.A_charging_guard…` |
| Too accurate / not accurate enough (by difficulty) | Task 2 · `GunAi.AimPoint` · `GunScenarioTests.The_difficulty_scales_the_aim…` |
| A gunman punched at contact that keeps shooting, or punched from farther that drops its gun | Task 3 · `CombatChoice` · ruling "tooClose uses contact distance" (`GunAi.ContactMargin`) |
| Enemies that lose you at once, or never | Task 4 · `AiBrain.LosingTarget` · `TargetSwitchTests.Losing_sight…` |
| Enemies running for guns all the time, or never | Task 5 · `GunSearch` · `GunScenarioTests.The_class_gun_chances_are_the_data_s` |
| Rolling into walls, or never dodging | Task 6 · `FireDodge` · `FireDodgeTests`, `GunScenarioTests.Real_classes_dodge…` |
| An alarm runner that ignores a beating, or stops for good | Task 7 · `AiBrain.TookDamage` · `AlarmStateTests` |
| A retry that plays differently | Task 8 · `ScriptedBrains.Hash` · `CheckpointTests.Retry_mid_firefight…` |
| FPS < 60 in a firefight | Task 11/12 · windowed `--settle=300` runs |

# Viewer checklist: demo D1 (shareable build)

`scripts/export-demo.sh` writes `~/dev/oni-builds/<version>/oni-nextgen-<version>-<commit>-{macos,windows}` and their
zips (each with docs/TESTERS.md as README.txt and TESTERS.ru.md as README-ru.txt).

## Checked by the agent
- The exported app (no ONI_DATA, no DOTNET_ROOT, PATH without ffmpeg) reaches the main menu on the original release's
  data with our strings and PT Sans, the version label bottom left; a fresh settings file opens the folder picker
  (log line "data: no folder chosen yet"); a scripted New Game starts level 1.
- The Windows zip holds OniNextgen.exe, OniNextgen.pck and data_OniNextgen.Game_windows_x86_64 (the .NET runtime).

## Pending the user (needs a person, or a clean machine)
1. Unzip the macOS zip, double-click the app from Finder: Gatekeeper blocks it; Privacy & Security → Open Anyway works.
2. Choose the Oni folder in the picker; the main menu shows "v0.1.0 (commit)"; Settings → Gameplay → Open log folder
   opens the folder holding godot.log, whose first game line names the same version.
3. Unlock all levels on: Load lists every level's start (in a slot with a save). (Since mid-level saves Task 13:
   Chapter Select lists every level, also from an empty slot.)
4. The Windows build on a Windows PC: SmartScreen → More info → Run anyway; the picker, the menu, level 1.

# Viewer checklist: mid-level saves, the original saves removed (Task 13) and the checkpoint message

## Checked by the agent (headless)
- `scripts/menu-check.sh`: 16 step files × 2 data sets, every step passed; `unlock-all.txt` now runs on Chapter Select,
  `load-and-delete.txt` is gone, `play … until saved 1` counts the level's `save_game` calls.
- A story run's log: "autosave: checkpoint message shown (Rolling, level 1)" after each autosave, none after
  "suspend: level 1 tick … written".
- Not seen (no window): the checkpoint message's look and the pause menu's age. Layout in `docs/formats/hud.md` §9.

## Pending the user (needs a person at the keyboard)
1. **The main menu:** Continue, New game, Chapter Select, Movies, Training room, Settings, Quit; no Load. The panel ends
   under Quit with no gap.
2. **Continue from an old slot file:** a slot written before this change (version 1) still shows its level and
   difficulty; Continue goes to that level (its autosaves if any, else its start). Autosaves made before this change are
   of the previous format version: she starts the level again with what she carried, and the game says so.
3. **The Griffin choice, level 18 to 19:** finish level 18 either way, then check level 19's final enemy matches; quit and
   Continue in level 19: still the same.
4. **The checkpoint message:** play level 1 past the training's end: "Checkpoint saved" appears at the top right with an
   orange ring that sweeps round, then a tick; it fades after about 3 s and covers nothing important. Quit from the pause
   menu: no message. In Russian: «Контрольная точка сохранена» fits its plate.
5. **The age in the pause menu:** Esc soon after an autosave: "Restart from last autosave" ends with "just now"; play two
   more minutes without a save: "2 min ago". Pause for a while: the age does not grow. Earlier autosave lists ages too.
6. **Screenshots** (needs a display): `SCREENS="main earlier pause" bash scripts/menu-shots.sh`.
