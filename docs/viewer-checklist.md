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
  architecture. A 2 m door would need Scale 0.06 and make desks 0.54 m, so 0.1 stays. Recheck once characters are
  loaded (a Konoko of ~1.7–1.8 m would confirm it).
- **Brightness is untested against the original.** No reference screenshots from the original game were available. ×1 was
  chosen because the baked light values already use the full 0–255 range (about half the corners are 128 or above).
- **AE level 19, default view:** a large black block sits in the centre of the canyon (camera -2.1 197.5 -88.7,
  `ae-level19-default.png`). It is probably an intentionally black occluder or a dark texture; check it with F3 → Normal / VertexLightOnly.
- **AE level 1:** a thin bright diagonal strip runs from the ceiling of the ground-floor hall (`ae1-ghost-stairwell-after.png`).
  It is probably a light-beam or lamp quad; check it against the original game.
- **Not checked:** animated or environment-mapped textures (deferred to milestone 7 by spec §7), and interactive F3 mode
  cycling and bookmarks on every level.
