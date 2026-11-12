# HUD, fonts and text screens (dials, TSFF/TSFT, WMDD, IGHH, PSpc)

The original's two round HUD dials, its bitmap font, the text console / objective / help layouts, and the modern
additions on top of them (a large ammo number, a Genshin-style objective marker, awareness marks). Text pages
(TxtC, OPge, IGPA/IGPG/IGSA/IGSt) are decoded as in `sound.md` §5.5 (`TextRecords.cs`); weapon HUD links are in
`weapons.md` §1 (0x054–0x05C).

Evidence tags: **[W]** oni2.net wiki (OBD:TSFT, OBD:IGHH), **[D]** measured on the data with a C# probe over
`OniNextgen.Formats` (both sets, level0 + every level; textures rendered to PNG and inspected), **[L]** behaviour read
from the original engine, described in our own words, **[R-…]** a rule we define. Screen angles below are in the
original's convention: 0° = right, **90° = down** (screen y grows down), so increasing angles run **clockwise** on
screen. Pixel sizes are on the original's 640 × 480 reference unless stated.

**Both data sets are the Russian localisation [D].** HUD labels, dialog titles, console text are Windows-1251
Cyrillic in vanilla *and* AE (e.g. IGHH label 0 = «БАЛЛИСТИЧЕСКИЙ БОЕПРИПАС», English "BALLISTIC AMMO" [W]).
HUD textures, fonts and layouts are identical between the sets; AE adds a few UI pages.

The **weapon dial is bottom-left** and the **health dial is bottom-right** in the original [L, D: the weapon icon,
ammo and compass are drawn around the left centre, health/hypos/shield around the right centre; the help labels
confirm it]. We keep the original sides (R-HudSides); the `[hud] mirror` setting swaps them.

## 1. Where the HUD art lives (all in `level0_Final`) [D]

| Instance | Size | Format / flags | What it is |
|---|---|---|---|
| `TXMPleft` | 128×128 | BGR555, additive (0x1400) | Weapon dial background: blue (#8070D0) outlines of the ammo/cell slots, compass ring, in-gun ring, the small circle at 3 o'clock for the up/down arrow |
| `TXMPright` | 128×128 | BGR555, additive | Health dial background: blue outlines, dark red health track |
| `TXMPleftRing` | 128×128 | BGRA4444, mipmaps | Fill art sampled by the weapon-dial arcs: red ammo marks (r 54–61, upper-left), green cell marks (r 53–61, lower-left), yellow compass ring (r 46–51, full circle) |
| `TXMPrightRing` | 128×128 | BGRA4444, mipmaps | Fill art of the health-dial arcs: white segmented health ring (r 40–48, widened to 40–54 in the super-health quadrant), magenta shield (r 52–61, lower-right), cyan invisibility (upper-right), orange hypo marks (lower-left), orange-yellow hit quadrants (r 30–36) |
| `TXMPupdn_arrow` | 32×32 | BGRA4444 | Yellow up arrow (flipped vertically for "down") |
| `TXMPleft_help`, `TXMPright_help` | 128×128 | BGRA4444, additive | Help overlays with leader lines (`ui_show_help`) |
| `IGHHhud_help_info` | 960 B | — | Help label layout (§1.2) |
| `TXMPlsi_icon` | **missing in both sets** | — | The engine then uses `TXMPnotfoundtex` (64×64) [L, D] |
| ONWC `AmmoIcon/Empty/Fill` | 64×64 / 128×128 / 128×128 | icon BGRA4444, empty BGR555 additive (psm: BGRA4444), fill BGRA4444 | Per weapon (table below) |
| `TXMPhypo` | 128×64 | BGRA4444 | Hypo item picture (pause-screen Items page, not the dial) |
| `KeyIkeyicons` | 10 links | — | `TXMPPunch, Kick, Forward, Backward, Left, Right, Crouch, Jump, Hold, Plus`, each 32×32 (diary move pages) |
| `PSUIpsui_oniUI` | 192 B | — | UI skin: part specs (nine-slices) of `TXMPnavi`, `TXMPbuttons`, `TXMPg206_controls_128x64` (§3.3); vanilla's has filler slots (`0xDEADDEAD`) |

Weapon HUD textures [D] (`MaxShots` = magazine):

| Weapon | MaxShots | Cells | Icon | Empty / Fill |
|---|---|---|---|---|
| w1_tap | 10 | no | tap_icon | tap_empty / tap_fill |
| w2_sap | 30 | no | sap_icon | sap_* |
| w3_phr | 10 | yes | pulse_icon | phr_* |
| w4_psm | 300 | yes | stream_icon | psm_* |
| w5_sbg | 4 | no | superball_icon | sbg_* |
| w6_vdg | 5 | yes | vdg_icon | vdg_* |
| w7_scc | 5 | no | scram_icon | scc_* |
| w8_mbo | 2 | no | merc_icon | mbo_* |
| w9_scr | 6 | yes | scream_icon | scr_* |
| w10_sni, w12_ba2 | 9999 | yes | merc_icon / barab_icon | none |
| w11_ba1 | 20 | yes | barab_icon | none |

The fill textures carry the per-round marks themselves (e.g. `tap_fill` at r 31–42: ten orange-to-red blocks with
gaps); the arc only reveals a fraction of them.

**Decoding:** `InterfaceLoader` (`Domain/InterfaceData.cs`) loads the HUD set by **exact** name. Pitfall:
`TXMPleft`/`TXMPLeft` and `TXMPright`/`TXMPRight` (key icons) differ only in case — any export to a case-insensitive
file system (macOS) overwrites one with the other, and `NamedTextures` (which matches ignoring case and takes the
first) must not be used for these four. `InstanceFile.TryFind` is case-sensitive, which is correct here.

### 1.1 Health colour ramp (`ONGSgame_settings`) [D, L]

0x08 boosted_health 2.0, 0x0C hypo_amount 0.25, 0x10 hypo_boost 1.0, 0x14/0x18 overhypo damage 1.5/2.3,
0x1C point count (4), 0x20 float[16] values, 0x60 uint32[16] ARGB colours:
**0.00 → #FF0000, 0.66 → #FFFF00, 0.98 → #13A12B, 1.00 → #00FF00** (identical in both sets; the stored fractions are
the floats nearest below 0.66 and 0.98). The colour is linear between the bracketing points of health / max (clamped
at the ends) [L]. The same ramp tints hit particles [L] (R-HealthFlash, combat.md §11). Reader: `Templates/GameSettingsHealth.cs`.

### 1.2 Help labels (`IGHH`) [W, D]

0x24 left texture link, 0x28 right, 0x2C/0x30 int16 x,y offsets (left 55,0; right −43,0 in this data, −42 in the
English data [W]), 0x34 left count 6, 0x38 right count 7, 0x3C total 13, 0x40 items of 68 B (char[64] text, int16 x,
y). Left labels (weapon dial): ballistic ammo (77,8), compass (85,26), rounds in gun (88,44), target height (91,64),
current weapon (87,92), energy cell (77,120). Right labels (health dial): invisibility (25,8), overpower (19,26),
damage indicator (17,44), item (15,64), hypo (17,85), health (23,103), shield (31,120). Left labels are left-aligned
at x, right labels right-aligned at x, vertically centred on y, green with a 1-px grey drop shadow, plain size-7 font
[L]. **Every label is wrapped in a 0x81 byte** (start and end) in both sets [D]: a formatting code of the original's
text drawing, dropped when decoding (`HudHelpLabel.TextOf`). Reader: `Templates/Ighh.cs`.

## 2. How the original dials behave [L unless tagged]

Placement: each dial is its 128×128 background at **fixed pixel size** (no resolution scaling), 10 px from the side
edge, flush with the bottom: left centre (10+64, H−64), right centre (W−10−64, H−64). `ui_show_element left/right`
hides a whole dial. Arcs are triangle strips between two radii, textured from the ring texture with
`uv = 0.5 + 0.5·(cos θ, sin θ)·r/64` (one texel per pixel), so the dial texture "shows through" where an arc is drawn.

### 2.1 Weapon dial (bottom-left)

| Element | Radii | Angles | Rule |
|---|---|---|---|
| Ballistic clips | 51.5–64 | 180° → 270° (left → top), 6 segments | one mark per spare clip, at most **6** (`min(6, clips)`) |
| Energy cells | 51.5–64 | 180° → 90° (left → bottom), 6 segments | one mark per spare cell, at most 6 |
| In-gun rounds | 30–44 | 15° → 345°, 24 segments | weapon's Empty texture drawn as a full 128 sprite under; the arc from 15° to 15° + 330°·(rounds/MaxShots), textured with the weapon's Fill texture: fills **clockwise from just below 3 o'clock**, the gap at 3 o'clock holds the up/down arrow. No Empty texture → nothing (w10–w12). With no weapon in hand the last holstered one is shown |
| Weapon icon | 54 px square | centre | the drawn weapon's 64×64 icon scaled to 54 px; nothing when holstered/unarmed |
| Compass | 46–50, yellow | arc centred on the target bearing | bearing = facing − atan2(dx, dz); "ahead" is the top. Half-width 20° far away, growing as π/2·(1 − d²/d₀²) as she nears (d₀ = distance when `target_set` ran), full circle within the `target_set` distance (data: 30 units in 136 of 175 calls, 15 in 13, 60 in 1, 0 = off) |
| Up/down arrow | 12 px at centre + (36.5, 0) | — | target more than 10 units above (up) / below (down, flipped) |

### 2.2 Health dial (bottom-right)

| Element | Radii | Angles | Rule |
|---|---|---|---|
| Health | 40–50 | 180° → −90° (left, down, right, top: **counter-clockwise**, 270°) | fraction = health/max ≤ 1; tinted by §1.1 ramp |
| Over-health | 40–55 | −90° → −170° (top → left) | (min(health/max, 2) − 1) of the arc |
| Hypo fore-shadow | same arcs | from health to health + pending hypo | alpha 80/255 while a hypo is still healing |
| Damage after-shadow | same arcs | from health to the shadow value | alpha 127/255, the shadow drains by max/180 per tick (a full bar in 3 s); colour follows the shadow value |
| Low-health pulse | — | — | below 30 % health the main arc dims rhythmically: period 40–140 ticks, pulse 40–75 ticks, depth 0.5–0.3, all lerped by (health/max)/0.3 |
| Hypos | 51–63 | six 11° segments 92°–179° (lower-left) | one per hypo carried, at most **6** |
| Shield | 51–63 | 2° → 89° (lower-right) | shield/100, after-shadow like health |
| Invisibility | 51–63 | −2° → −89° (upper-right) | remaining / 1800 ticks |
| Hit quadrants | 30–37 | −45…45, 45…135, 135…225, 225…315 | the quadrant of an incoming hit (relative to her facing) set to alpha 255, fading 3 per tick (85 ticks) |
| LSI icon | 54 px at centre | — | while she carries the LSI; alpha 1/3 while a timer runs |
| Timer | text at centre | — | white bold size-7: `m:ss`, `m:ss.t` under 10 s (we show `0:10` until the tenths read below 10.0); blinks every 15 ticks under 20 s, 8 under 10 s, 4 under 5 s; `0:00.0` blinking on failure |

Flashing (`ui_flash_element`, and the compass while a new objective is unread): alpha = 255·e^(−0.03·(t mod 60))
(a 1-s sawtooth). `ui_fill_element` draws an element full (training).

Message area [L]: centred text between the dials (x from 148 to W−148), bottom at H−2, 10 lines, Tahoma size 12;
in-game subtitles share the rectangle, left-aligned, size 7.

## 3. Fonts and text layouts

### 3.1 Font family (`TSFFTahoma` → 15 `TSFT` → `TSGA`) [W, D]

`TSFF` 0x18 link to `TSFLRoman` (line-breaking rules), 0x1C count 15, 0x20 TSFT links (unnamed instances).
`TSFT`: 0x0E uint16 size, 0x10 uint32 style (0 plain, 1 bold, 2 italic), 0x14 int16 ascent, 0x16 descent, 0x18
leading height, 0x1A leading width, 0x1C 256 TSGA links (only page 0 used), 0x41C uint32 longs count, 0x420 pixel
bytes. `TSGA`: 256 glyphs × 20 B from 0x08 (indexed by code): uint16 code, uint16 advance ("kerning"), int16 width,
height, origin x, origin y, uint32 offset in uint32 units into the pixel bytes. Pixels: width × height bytes,
row-major, **inverted** (0x00 = ink, 0xFF = clear) [W, L, D].

| Size | Ascent / descent / leading | Glyphs (bold, plain, italic) | Line height |
|---|---|---|---|
| 7 | 9 / 2 / 2 | 224, 224, 192 | 13 |
| 9 | 12 / 3 / 2 | 224, 224, 192 | 17 |
| 10 | 13 / 3 / 2 | 224, 224, 192 | 18 |
| 12 | 16 / 4 / 3 | 224, 224, 192 | 23 |
| 14 | 19 / 4 / 3 | **96 (ASCII only)**, 224, 192 | 26 |

224 = codes 0x20–0xFF in **Windows-1251** (full Cyrillic, rendered and checked); italics stop at 0xF8 (no
ш–я). "Size 7" is the default UI font [L]. The font is a hinted bitmap Tahoma. Tahoma itself ships with Windows and
macOS (`/System/Library/Fonts/Supplemental/Tahoma.ttf`, `Tahoma Bold.ttf`); it does not ship with Linux.
Reader: `Templates/Tsft.cs` → `Domain/OniFont.cs` (glyph coverage already inverted to alpha).

### 3.2 Dialogs (`WMDD`) [D, L]

`WMDD`: 0x08 char[256] title, 0x108 uint16 id, 0x10C flags, 0x110 style, 0x114 int16 x, y, w, h, 0x11C uint32 item
count, items of 0x124 B from 0x120: char[256] title, 0x100 uint16 window type (3 box, 4 button, 20 text), 0x102 id,
0x104 flags, 0x108 style, 0x10C int16 x, y, w, h, 0x114 font info (family link, uint32 style, uint32 ARGB shade,
2 pad, 0x122 uint16 size). 16 dialogs in AE, 14 in vanilla. Reader: `Templates/Wmdd.cs`.

**Text console `WMDDdialog_text_console`** (id 71): 460×410, centred on 640×480. Items: text area id 110 at (20, 30)
420×315, Tahoma **7 bold #FF7F00**; Next id 102 and Close id 2 both at (310, 355) 130×40, Tahoma 10 bold orange —
only one is visible (Close on the last page); outline box (0, 0) 460×410. The button titles are the data's own
(«Вперед», «Закрыть»).

**Pause screen `WMDDpause_screen`** (id 70, 640×480; objective, items, weapons, diary, help): tab buttons at x 25,
y 15/75/135/195/255, 130×40; Close (505, 15); main text area id 110 (175, 30) 310×260 with outline (165, 10) 330×300;
hint area id 111 (175, 335) 310×60 with outline (165, 315) 330×100; Previous/Next (165/365, 420) and (165/365, 315)
for help; all Tahoma bold orange, buttons size 10, text size 7.

Page painting [L]: the area's font (item font) is the base; a page's IGPG font info, then each IGSt's, override
only the fields its flags name (1 family, 2 style, 4 shade, 8 size). Main area: a TXMP picture is centred at the top
at its own size (a PSpc picture is stretched over the area's width as a top-row nine-slice), 10 px gap, then the
paragraphs left-aligned top-down, word-wrapped, each advancing by its own height. The hint area holds the hint
paragraphs. A text console page without a picture keeps the previous page's. IGPG: 0x08 family link, 0x0C style,
0x10 shade, 0x14 int16 size, 0x16 uint16 flags (then 0x18 picture, 0x1C text, 0x20 hint); IGSt the same fields at the
same offsets (`TextPage.Font`, `TextParagraph.Font`).

Font infos in the data (all levels, AE) [D]: 1,117 IGSt inherit everything (flags 0); headings are flags 14 (style
+ shade + size) **size 7 bold** in orange #FF7F00, blue #74D0FF, green #00FF00, grey #BFBFBF, red, yellow (a few
size 10); IGPG pages set size 7 bold in a page colour, the weapon pages size 10/12 bold orange. **Headings are not
bigger than body text** — only coloured. (Our earlier console read "size ≥ 7" as a heading and drew it at 30 px.)

### 3.3 UI skin (`PSUIpsui_oniUI`, `PSpc`) [D]

PSUI = links to part specs (vanilla's has filler slots that are no link). PSpc = 9 top-left and 9 bottom-right int16
points ([column][row]) at 0x08/0x2C, texture link 0x50. `ps_oniUI_background` and `ps_oniUI_outline` use `TXMPnavi`
(the blue chamfered frame), `ps_oniUI_button_off/on` use `TXMPbuttons` (blue tab, 127×31 per state). The cells'
bottom-right corners are **exclusive**: the outline's cells are (1,1)–(46,52) | (46,52)–(46,52) | (47,53)–(89,93),
so the borders are 45 / 51 / 42 / 40 texels (left, top, right, bottom) and the centre is the single texel column 46
and row 52, stretched [D: read inclusively, column 89 adds stray decoration texels outside the frame]. Reader:
`Templates/Pspc.cs` (`PartSpec.Slice()`).

## 4. Our implementation

| Concern | Where | What |
|---|---|---|
| Formats | `Templates/Tsft.cs`, `Wmdd.cs`, `Ighh.cs`, `Pspc.cs`, `GameSettingsHealth.cs`; `Domain/OniFont.cs`, `InterfaceData.cs` | Decoders above; `LevelData.Interface` carries the level0 set (HUD art by exact name, font family, the two dialogs, help, skin parts, health ramp) |
| Presentation models (no Godot) | `src/OniNextgen.Simulation/Presentation/` | `HudDial` (arc spans, compass, flashes, hit quadrants, low-health pulse, timer), `HealthMeter` (shadows), `MarkerModel` (R-Marker), `EngagementTracker` (R-EnemyBar), `AwarenessMarks` (R-AwarenessMark) |
| Dials + ammo number | `game/src/HudDials.cs` | Vector redraw (R-HudScale), weapon Empty/Fill as UV-mapped sectors on an additive pass, help pictures and labels (H) |
| Marker, awareness marks | `game/src/HudMarks.cs` | R-Marker, R-AwarenessMark (occlusion by a physics ray from the camera) |
| Layer | `game/src/HudLayer.cs` | Passes: marks, dials, additive art, then prompt / objective / messages / letterbox / subtitles / fade / inserts / the checkpoint message |
| Checkpoint message (ours) | `HudLayer.DrawCheckpoint`; timing `CheckpointNotice` in `game/src/Saves/SaveNotice.cs` | §9 |
| Fonts | `game/src/UiFonts.cs`, the seam `UiSkin.Hud` in `game/src/Menus/UiSkin.cs` | R-OniFont, R-HudSkinSeam |
| Text screens | `game/src/OniTextLayout.cs`, `TextConsoleScreen.cs` | R-TextConsoleLayout, R-ObjectiveLayout |
| Crosshair, laser | `game/src/WeaponHud.cs` | Unchanged; the old ammo meter is gone |
| Menus (milestone 6) | `game/src/Menus/`, `DeathScreen.cs`, `LoadingScreen.cs` | Our own art, font and words, not the original's (R-MenuSkin) |

## 5. Rules

- **R-HudSkinSeam [R] (milestone 6).** Every font the HUD draws with — the messages, subtitles and help labels
  (`HudLayer`), the dials' numbers and labels (`HudDials`), the awareness marks and the marker's distance
  (`HudMarks`), the text consoles and objective pages (`TextConsoleScreen`, `OniTextLayout`) — comes from
  `UiSkin.Hud` (`IHudFonts.Get(size, bold, scale)`, original point size at screen pixels per original pixel). Its
  default `OriginalHudFonts` forwards to `UiFonts.At` (R-OniFont), so the HUD looks exactly as before (HUD
  screenshots before and after the seam are pixel-identical); the asset milestone swaps in our own fonts there.
  `HudSeamTests` keeps every other caller away from `UiFonts.At`. The HUD's art (dial textures, consoles' frames)
  still comes from the data until then. The debug tools (labels, the AI overlay, the script console) are not HUD and
  keep `UiFonts.Default`.
- **R-MenuSkin [R] (milestone 6).** The menus, the pause menu, the death and loading screens and every list and
  setting are ours, not the original's: `UiSkin` draws cut-corner panels and buttons in the original's palette
  (sampled from the text console as drawn here: frame tube #6699EE around #14478C, text #FF7F00, headings
  #74D0FF), the font is PT Sans (SIL OFL 1.1, `game/fonts/`), the words are our own (`game/text/strings.tsv`,
  English and Russian), the background is drawn by code. Nothing in a menu reads a texture, font, sound or text from
  the data. Menus are laid out in a 1280 × 720 area scaled by min(w/1280, h/720) and centred (4:3 and 21:9 add
  margins), with fonts rasterised at the scaled size; the HUD keeps its own scaling (R-HudScale).

- **R-HudSides.** Weapon dial bottom-left, health dial bottom-right (original). `[hud] mirror` swaps them (the help
  pictures and labels are mirrored with them). `ui_show_element left` hides the weapon dial, `right` the health dial.
- **R-WeaponDial (ours, playtest d8).** The weapon dial a script hid comes back, for good, on the first tick the player
  carries a weapon (`TextState.Step`). Only level 1 hides it (the training's start; its pistol lesson shows it again at
  the pickup), so this changes nothing when the lesson runs as written; when the lesson stalls (a pickup made before
  the script waits for it, R-WaitPickup in scripted-characters.md), the dial no longer stays hidden for the rest of the
  level. The health dial stays the script's own (the training shows it after the lessons).
- **R-HudScale [R].** Dials are drawn as vector geometry (annular sectors) at `s = H/480 × HudScale` (`[hud] scale`,
  default 0.6, 0.3–1.5: 128 px dial → 173 px at 1080p, 230 px at 1440p); margins 10·s. Background lines, ring art and
  colours follow §1/§2 (sampled colours: outlines #8070D0, ammo #F00000, cells #50E000, compass #F0F000, hypos
  #F05020, shield #F080F0, invisibility #00B0E0, hits #F0A000, health × ramp), over a faint dark backing disc for
  contrast (modern). Per-weapon Empty/Fill art is drawn as a textured sector (linear filter, the original's uv mapping,
  additive) because its marks are weapon-specific; the icon too.
- **R-AmmoNumber [R, modern].** Beside the weapon dial (towards the screen centre), the magazine count in a large
  bold numeral (Tahoma at ≈ 0.28·dial height) with "/MaxShots" small after it and the spare clips or cells below
  ("+n" with a mark in the clip/cell colour); red when empty (pulsing, with an "R" after the spares, while a carried
  spare could reload it: the player reloads with R only, R-ManualReload), a spinner replaces the spares while reloading, dimmed
  while holstered. Hidden with no weapon carried and while the help labels show. Infinite magazines (9999, or the
  CHAR's InfiniteAmmo) show a drawn ∞.
- **R-HealthDial.** As §2.2 including fore/after-shadow, the ramp, the low-health pulse, 6 hypo marks (a 7th hypo
  carried shows as "+1" text), hit quadrants from the attacker's position (`LastHit.Attacker`/`LastShot.Owner`).
  Deviations: the quadrant is the attacker's side **relative to the camera heading with ahead at the top** (the
  original reads the blow's direction against her facing); the LSI shows as the text "LSI" (its icon is missing and
  the original's not-found texture is a placeholder). The shield arc is shield / 100 with an after-shadow like health's
  and the invisibility arc remaining / 1800 (§2.2; §8), on the outer ring.
- **R-Compass.** As §2.1 on the weapon dial, kept alongside the marker (R-Marker); the bearing is relative to the
  camera's heading (what the player steers by; the original used her facing, which the camera follows). d₀ is her
  distance when the target changed, recorded by the presentation.
- **R-OniFont [R].** UI text uses Tahoma: the system font where installed (macOS, Windows; the lookup's file must be a
  Tahoma file, since fontconfig answers with a substitute on Linux), at the original point
  sizes × 96/72 × a scale (dialogs: the virtual canvas scale; HUD text: 0.75 × H/480); otherwise, or with
  `[text] classic_bitmap_font`, the user's TSFT bitmaps built at run time into Godot bitmap fonts (the nearest size,
  each glyph enlarged by an integer factor into the atlas so it draws 1:1 and sharp). Both fall back to the
  Cyrillic-capable system families and Godot's default font for missing characters (the bold 14 has no Cyrillic, the
  italics no ш–я). Nothing Bungie-derived is stored in the repo.
- **R-TextConsoleLayout.** The text console is the 460×410 dialog on a 640×480 virtual canvas scaled uniformly by
  min(W/640, H/480) and centred, dark backdrop, `ps_oniUI_outline` nine-slice frame, text at (20, 30) 420×315,
  Tahoma 7 bold #FF7F00 base with IGPG/IGSt overrides by flags (§3.2), picture centred at the top + 10 px, one
  button Next/Close at (310, 355) 130×40 with `ps_oniUI_button_*` (on while hovered) and the dialog's own title.
  A page longer than the area scrolls (wheel, Up/Down; the original clipped). A small page count (modern).
- **R-ObjectiveLayout.** The O key shows the objective page, until closed (R-ObjectiveClose), in the pause screen's main area and its hint in
  the hint area, each in the outline frame, on the same virtual canvas (no tabs: modern).
- **R-ObjectiveClose [R] (playtest 4, "can't close it").** The page is not a modal screen: the world and the mouse's
  capture go on under it, and it used to end only by its 6 s. O only restarted them, and Esc opened the pause menu over
  a page whose timer the pause froze, so after Resume it was still there. (Switching windows "closed" it because the
  world keeps running without focus and the 6 s ran out: inferred from the code, the user's run is not recorded.) Now O
  toggles it and Esc or the pad's Start close it first without pausing, with the mouse and the world untouched; with no
  page up, or a page the cutscene's hidden HUD hides, they do what they did. The user then chose no timeout: it stays until closed (a cutscene only hides it for its length).
  The other screens opened by keys have a way out, none changes the mouse by itself: H (the HUD help) toggles on H;
  the backquote console closes on backquote or Esc; a text console on Esc, Enter, Space or its button; a splash on any
  key or click; the pause menu and its pages (Items, Weapons, Diary, Help) go back on Esc, and leaving the pause menu or
  a modal screen runs `UpdatePlayFocus`, which restores the pause state and the mouse. The death screen has no Esc on
  purpose: it needs a choice, and it frees the mouse for its buttons.
- **R-Messages.** Messages: the original rectangle (between the dials, bottom-anchored, at most 10 lines, Tahoma 12
  at 0.75 × H/480, centred, colour spans per R-TextMarkup). Subtitles stay **bottom-centre (modern, the user's
  choice)**, stacked above the messages when both show. `[text] subtitle_size` (0.75–1.5, default 1; Settings →
  Audio → Subtitle size, milestone 6) scales the subtitles' font only, not the messages or the text consoles.
- **R-Marker [R, modern].** While a compass target is set, no cutscene runs (letterboxed or not), and no skip or modal
  screen is on: an icon over
  the target (flag position + 10 units) and its distance in metres (units / 10, rounded; "12 m"). On screen (inside
  the inset ellipse): at the projected point. Otherwise or behind the camera: clamped to an inset ellipse (margins
  8 % W, 10 % H) along the screen direction to the target (behind: direction mirrored), kept above the dials, with an
  arrow pointing outward. Alpha 1 beyond 2·D, fading linearly to 0 at D, where D = the `target_set` distance
  (default 30 units). A projection that is not finite (a target in the camera plane) counts as straight behind.
  A new target or objective pulses the icon (scale 1→1.3→1 over 0.5 s, ×3). `[hud]
  target_marker` switches it.
- **R-AwarenessMark [R, modern] (5b-1; playtest 3).** Over an enemy AI (hostile to her, alive, no cutscene): "?"
  while it is suspicious (glancing, investigating), for as long as it stays so. "!" announces an alert only: it shows
  when the AI turns alerted (fighting, alarm, panic) for **120 ticks (2 s)** from the tick it is first shown, then
  fades out and stays hidden while the fight goes on; a cutscene or being off screen does not renew it (an alert that
  begins in a cutscene starts its 2 s when the cutscene ends). It shows again only after a new alert: the AI left the
  alerted state (lost her and turned suspicious, or went back to its job) and is alerted again. Every glyph fades in
  and out over 12 ticks; a change of glyph cross-fades. Drawn above the head, hidden off screen or behind
  a wall. `[hud] awareness_indicator` switches it. Tracked in the presentation (`AwarenessMarks`, no
  simulation state). The original has no such indicator.

## 6. Test oracles (exact data values)

- Textures [D, both sets]: `TXMPleft`/`TXMPright` 128×128 BGR555 flags 0x1400; `TXMPleftRing`/`TXMPrightRing`
  128×128 BGRA4444 flags 0x1001; `TXMPupdn_arrow` 32×32 BGRA4444; `TXMPleft_help`/`right_help` 128×128 0x1401;
  `TXMPlsi_icon` absent; `TXMPnotfoundtex` 64×64; `TXMPkeys` present only in AE (64×64). Pixel probes on
  `TXMPleftRing`: at r = 48 every angle opaque yellow; at r = 57, θ = −130° red, θ = 140° green, θ = 0° clear.
  `TXMPrightRing`: r = 44 opaque at every whole degree except 178°…191° (−182°…−169°), the gap between the
  health start (180°) and the over-health end (−170°).
- ONWC HUD links: w1_tap → `TXMPtap_icon` 64×64, `TXMPtap_empty` 128×128 BGR555, `TXMPtap_fill` 128×128 BGRA4444;
  w4_psm empty is BGRA4444; w10_sni/w11_ba1/w12_ba2 have no empty/fill.
- ONGS: 4 ramp points (0, 0.66, 0.98, 1.0) → 0xFFFF0000, 0xFFFFFF00, 0xFF13A12B, 0xFF00FF00; boosted 2.0. Ramp at
  0.33 = #FF7F00 (±1), at 0.5 ≈ #FFC100.
- Fonts: `TSFFTahoma` → `TSFLRoman`, 15 fonts; size 7 bold: ascent 9, descent 2, leading 2/2, 4,514 longs, 224
  glyphs 0x20–0xFF, 'A' advance 8 width 8 height 11 origin (0, 9), ' ' advance 3; size 14 bold: 96 glyphs
  0x20–0x7F, 'M' advance 17 width 17 height 23; size 12 plain 'A' advance 10; size 7 italic 192 glyphs ending 0xF8.
  Glyph pixel 0xFF = transparent.
- WMDD: `dialog_text_console` 460×410, 4 items as §3.2 (text id 110, rect (20,30,420,315), Tahoma, style 1,
  shade 0xFFFF7F00, size 7); `pause_screen` 14 items, main_area (175,30,310,260), sub_area (175,335,310,60).
  `dialog_mainmenu` 6 items vanilla, 7 AE. Item stride 0x124.
- IGHH: left `TXMPleft_help`, right `TXMPright_help`, offsets (55,0)/(−43,0), 6 + 7 = 13 items, item 0 at (77,8),
  item 12 at (31,120), 960 bytes; label text wrapped in 0x81.
- PSpc: `ps_oniUI_outline` on `TXMPnavi`, nine-slice (1, 1, 88 × 92; borders 45, 51, 42, 40);
  `ps_oniUI_button_on` (1, 33, 126 × 30; 54, 16, 71, 13).
- Text data: level 1 has 13 TxtC; `level_1a` page 1 picture `level_1_part`, first paragraph flags 14 size 7 style 1
  colour 0xFFFF7F00, the next flags 0. AE: 1,117 IGSt with flags 0.
- Dial geometry (unit tests on pure functions): in-gun arc end angle for 7/10 rounds = 15° + 231° = 246°; health
  arc end for 60/100 = 180° − 162° = 18°; super arc for 150/100 = −90° − 40° = −130°; compass half-width at
  d = d₀/2 is π/2·(1 − 1/4) = 67.5°, at d > d₀ 20°, at d < D 180°; flash alpha at t mod 60 = 30 → 255·e^−0.9 ≈ 104;
  hit fade 255 → 0 in 85 ticks.
- Marker: target 120 units away → "12 m"; alpha 1 at 60+, 0.5 at 45, 0 at ≤ 30 (D = 30).

## 3.4 Pause screen pages (demo D7)

Records in level0 [D] (offsets with the header), each page an IGPG (§3.2): **IPge** `ammo_ballistic`, `ammo_energy`,
`hypo`, `invisibility`, `shield`: 0x08 int32 page number, 0x0C page; the LSI has none. **WPge** (w1…w9, w11): 0x08 ONWC
link, 0x0C page. **DPge** (32 in both sets): 0x08 int16 level, 0x0A int16 page, 0x0C byte learned move, 0x40 page. AE files
18 pages under level 1, vanilla 9; its levels run 1, 2, 3, 4, 6, 7 (`lev_14`), 8, 9, 10, 11, 12, 19. **HPge**: 0x0C page
(fixed key list of the original's defaults: not used, our Help shows the player's own bindings).

Ours (R-MenuSkin; `PauseTabsScreen`, read at runtime by `PauseBook`, nothing kept): five tabs, Moves being §3.5 (the pause menu's buttons
open each; a click, Tab, Shift+Tab, LB, RB switch) with a row list at the left and the row's page at the right: picture
at twice its texels (held to 170 of the 1280 × 720 safe area), text and hint in the page's fonts at the scale of the
original's canvas, a longer page scrolled by Left/Right or the wheel. Items: what she carries with counts, our names
(the LSI with our own text, as it has no page). Weapons: her gun, its name from its page, magazine and spares. Diary:
the current objective page, then the data's pages. **R-DiaryReach [R]:** a level's pages and the earlier levels', the
current first; no `diary_page_unlock` in the scripts is relied on, and later story stays hidden. Help: `HelpScreen`'s table.

## 3.5 Info screen: F1 and the list of moves (demo D8)

**What the original's F1 was [D].** The shipped `key_config.txt` binds `fkey1 to pausescreen`, and the help page in the data
(`HPgehelp_pg_01`) lists F1 as help and pause: F1 opened the `WMDDpause_screen` of §3.2 (objective, items, weapons,
diary, help). What page it opened on is not in the data.

**What the data holds for moves [D].** No table of moves and no key per move. The list is 18 DPge pages, each with its own
picture and a text naming actions in words, not keys: `Lev01Escape`, `Lev01Flip`, `Lev01Slide`, `Lev01Throw`,
`Lev01RunThrow`, `Lev01PPK`, `Lev01Block`, `Lev01Disarm`, `Level02move`, `03`, `04`, `06`, `08`, `09`, `10`, `11`, `12`, `19`. Both sets have
all 18; AE files them all under level 1, vanilla nine of them under the level that teaches them. The AE copy's
text is part Russian, part English. HPge's one page is a fixed key list of the original's defaults.
The ONCC/TRAM data has inputs only as types and states, which `throws-and-inputs.md` §2 and §3 turn into inputs.

**Ours.**

- **R-InfoKey.** The rebindable action `info` (default F1, keyboard and mouse; no pad default, every pad button being in use;
  pad players reach the page from the pause menu). F1 left the reserved keys; an F1 taken by another action swaps as any key does.
  The developer overlay's key help moved from F1 to Shift+F2, so nothing else listens to F1.
- **R-InfoOpen.** It opens the pause screen's pages alone over Play, on the new Moves tab, world frozen and mouse freed as
  by the pause menu (`Main.UpdatePlayFocus`). The action, Esc (the pad's B) or the Back button close it, and the same function restores
  Play and the mouse capture. `PauseGate.CanOpenInfo`: as the pause, and not in a cutscene, a film, under `input 0`, with a skip on offer. Nor
  with the pause menu, the level picker, Characters or the free camera up. Over the pause menu the action does nothing; the
  pause menu has a Moves button and the tab too.
- **R-MoveList.** `MoveList` is our own list of 50 rows in ten groups, our names and notes in `strings.tsv`, its inputs
  written with action names and shown in the player's current bindings (`MoveList.Keys`: the first slot, else the second; the pad's when the last
  input came from a pad; mouse buttons abbreviated). The rows name no data text. A row that a data page teaches shows that page beside it, read at runtime by
  picture (`PauseBook.MovePage`): picture, title, text. So every move shows at every level: `R-DiaryReach` and `FirstLevel` do not apply
  here (nothing in the simulation applies `FirstLevel`; `R-FirstLevel` of `throws-and-inputs.md` is not implemented).
- **Only what works.** `MoveListRealDataTests` plays every row, each form of it, through `PlayerBrain`'s inputs in both sets with the fight
  movement on and names the animation that must come out (blocks: the hit's outcome). A new row without a play fails the test.
- **Fight movement (`movement.md` §11).** No listed input stopped working. Three differ in how they are reached: the back and side running attacks
  (S or A/D held while running that way; she now runs facing there), the Willow and Twister kicks (the direction is remembered only for the length of Oni's first step, so the
  second press must be quick), and the slide (now any direction she sprints). The notes say so.
- The data's pages keep their own words: the Escape page and others speak of picking things up, and its Lariat of kicking others meanwhile. Those lines are not checked here.

## 7. Implemented

All of the above is implemented and tested (`InterfaceRealDataTests`, `InterfaceRecordTests`,
`HudPresentationTests`). Not done: `ui_fill_element`, and the original's own subtitle
placement inside the message rectangle (subtitles stay bottom-centre by the user's choice).

**Hypo feedback (demo D6a) [D].** The data has no hypo particle or glow: no ONCP entry, no particle class and no
animation names one (the only `Powerup` type TRAMs are Barabas's `BARABpowerup`, `BARABpowerup_start`), so going by the data (not compared with the running original) the original shows a used hypo only on the health dial — one
hypo mark goes out, the fore-shadow (alpha 80) marks the health still to come and the health arc grows into it,
one point per 6 ticks below the maximum (R-Hypo). With the `use_hypo` sound (sound.md §10.5) that is the whole
effect. Over the maximum the over-health arc fills and the `health_over` condition ambient loops; the Daodan glow
is §8.

## 8. Power states (demo D5, D7)

Tags: [P] the game's own item pages (`IPgehypo`, `IPgeshield`, `IPgeinvisibility`, read from the data), [D] data, [L]
older notes from the source, **assumed** ours. None of this was compared with the running original. Code:
`Fighter` (`Shielded`, `StepCloak`, `SuperAmount`), `Inventory`, `DaodanParticles`, `game/src/PowerEffects.cs`.

| Rule | What | Source |
|---|---|---|
| **R-Shield**: taking | A force shield acts from the moment it is picked up; nothing is carried for later, no key uses it. Full = 100; a new one replaces what is left | [P] "a new shield ends the previous one", [D] arc shield/100 |
| R-Shield: absorbing | Shots (every particle's damage goes through `TakeShot`: weapons, turrets, boss fire, also the environment's gas and fire particles, which an older note here wrongly said pass) go to the shield first, point for point; what is left passes to health. Blows and throws, also a blocked blow's half damage, go straight to health and leave the shield as it was. One value flips it back: `Fighter.ForceShieldStopsMelee` | **The user's ruling** (playtest, from playing the original). The item page is the Russian translation in both sets: its title says protection from bullets, its text says it absorbs all "удары", a word that can mean blows or any hits; the earlier rule read that as blows too. Not compared with the running original. Point for point **assumed** |
| R-Shield: what passes it | Falls and script damage reach health directly; knockback and reactions are not reduced | **assumed** |
| R-Shield: flashes | A shot on a shield meets the material `Shield` (parent Character), so the impact table gives `hitshi_e01`; a super shield `Super_Shield`: `hitsupshi_e01`. A blow or throw on a force shield meets the body part's own material, with no shield flash and no shield sound; on a boss shield it meets the shield's (`ap_hit_shld`, `h2h_supshi_e01` when blocked) | [D] (the table); when each applies **assumed** |
| **R-Cloak**: taking | Acts from pick-up for 1800 ticks; a new one restarts it | [P] "30 seconds counted from the moment you take it", [D] arc remaining/1800 |
| R-Cloak: touch | A blow given or taken, a shot, a thrown hit or a bump with a character shows her: the unseen count restarts | [P] "becomes visible for a moment on contact with unphased bodies"; which contacts count **assumed** |
| R-Cloak: AI | Unseen once invisible for 90 ticks; a definite contact on her drops at once and the AI goes to pursuit; noise and blows still post contacts; a forced target stays known | ai.md §2.1, §4.1 [L] |
| R-Cloak: cutscene | `begin_cutscene` without `invis` ends it | cutscenes.md §4 |
| **R-Hypo limit** | With health + pending above the maximum a hypo is refused (not used, nothing happens); at exactly the maximum it adds another 100 %; health never passes 2 × maximum. So the limit does no harm; no overdose death | [L], [D] (R-Hypo, scripted-characters.md) |
| **R-Daodan**: amount | `SuperAmount` = `chr_super`'s amount, or for a class with Daodan powers (ONCC 0xC95: Konoko's, `muro_generic`) health / maximum − 1, 0 to 1. Over-health falls 1 point per 11 ticks as before | [P] "Daodan super strength mode: increased health and super strength"; [D]; `chr_super` as a forced amount **assumed** |
| R-Daodan: strength | Melee damage (blows, throws) × 1.5 → 2.3 by the amount (ONGS 0x14, 0x18). Shots are not raised | numbers [D]; meaning from [P]; melee only **assumed** |
| R-Daodan: look | ONCP entries with a bone are attached while it lasts: `super_glow`, `super_l_hand`, `super_r_hand`; a super shield class (Mutant Muro: `super_glow`, `super_attractor`) while its boss shield is on (**assumed**). `SuperParticle` sets its variable to clamp(base + delta × amount) (**R-SuperParticle**; formula **assumed** from the parameter names) | [D] |
| **R-BossShield** | `chr_boss_shield c`: every blow and shot × (1 − ONCC 0xC84), at least 1; off during an animation flagged DisableShield | flag and numbers [D]; meaning **assumed**, see below |
| Conditions | The player's `shield` and `invis` ambients loop while she has one | [D] slots |

**Why 1 − protect, not × protect (ruling, D5).** No file states the formula, so this is **inferred** from how the data and scripts use the amount. An earlier note said the amount multiplies damage, without a source. The evidence for protection:
- The amounts rise with the story: every class 0.5 (Barabas, super ninja), `muro_generic` 0.75, `mutantmuro` 0.85. As a multiplier the final boss would be the *least* protected.
- `DisableShield` is on `MURCOMpunch_heavy` and four `MUTCOM` attacks (`punch_heavy`, `kick_heavy`, `run_punch`, `comb_p_p_p_p`), nothing else in the data, and those are the attacks MURO_Mutant weighs most (230 of 381). As a multiplier those windows would add only 15 % to the damage he takes; as a protection they are the fight's shape, his damage × 6.7 while he commits.
- `chr_set_health Muro 500` is 2 × his class health, the over-health cap, and it wears off by itself at 1 point per 11 ticks (250 points in 46 s; he has Daodan, ONCC HasDaodanPowers). Level 19's `wait_to_help` (`chr_wait_health Muro 200`) then calls his backup, so the script expects a long fight through several stages. As a multiplier he would die about when the over-health ends.
- Against: reading × protect gives shorter fights, which the user may prefer; it is a one-line change in `Fighter.Shielded`. The reading does not change Barabas or the super ninja (0.5 either way).

| Boss (level) | Health | Protection | Takes of a blow of 15: A (ours) / B | Blows of 15: A / B | Measured, A / B: a Konoko who only punches and kicks, unhurt |
|---|---|---|---|---|---|
| Barabas (3) | 300, no shield, unkillable: `rocket` at 1 | – | 15 | 20 | 99 s, 27 blows |
| Barabas (8) | 300 | 0.5 | 8 | 38 | 175 s, 72 blows |
| Super ninja (12, `OutroNinja`) | 400, unkillable: `outro` at 1 | 0.5 | 8 | 50 | 216 s, 80 blows |
| Muro (19) | 500 (script), 2 × class | 0.75 | 4 / 11 | 125 / 46 | 351 s, 134 blows / 110 s, 39 blows |
| Mutant Muro (19) | 325 | 0.85 | 2 / 13; 15 open | 163 / 25; 22 open | 258 s, 194 blows / 37 s, 27 blows |

Barabas also heals when left alone for 10 s (ai.md §4.6 R-BarabasHeal, ours); steady blows never let him start, so the column stands. The measured column (`BossFightRealDataTests.Fight_length_under_both_readings`, flat floor, no helpers) is a floor on a skilled player's speed in blows but not an estimate of her time: that Konoko never throws, uses no Daodan moves or guns, and lands no blow in Mutant Muro's windows because his heavy attacks carry him about 70 units. In the levels themselves, from the fight's save point to its end (`scripts/ai-scenarios/boss*.txt`, the same blows, reading A, her health made to last): Barabas level 3 about 65 s, level 8 about 80 s, super ninja 85 s, Muro 130 to 175 s with Griffin's men in it, Mutant Muro about 160 s, 10 of them her running off. Shorter than the flat floor; in a brawl step she also is put back when knocked off a ledge, and the walls keep him near her. She has Daodan at 400 at the fight's save point (× 1.5 to 2.3, fading), Griffin's men shoot Muro, and guns count.

**Look (R-ShieldLook, R-CloakLook, R-DaodanLook).** `TXMPSHIELD`, `TXMPINVIS` and `TXMPDAODAN_SHIELD` carry the texture flags
ShieldEffect, InvisibilityEffect and DaodanEffect, but all three are plain white 32 × 32 squares [D]: the look is the
engine's. **Assumed**: a second additive skin grown along the normals, brightest at the silhouette, shimmering. A force shield
shows always, fading as it wears off ([P] "as it weakens its glow fades") and brightening on a blow; a boss shield only
flashes on a blow. Colours from the data's particles: shield `hitshi` blue, super shield `hitsupshi` red, Konoko's Daodan
`super_e01` purple, Muro's `murosuper_e01` orange. The cloak fades the body and the weapon out over the 90 ticks, keeping a faint cyan shimmer so the player can see her.

**AIs.** No script gives an AI a shield or cloak (no `chr_givepowerup` with one), but the placements do, and the rules hold for any character. CHAR shield count 1 (a full shield [L]): 21 AIs in levels 8, 9, 10, 14 and 19, among them `end03` (level 9) and `a_t06` (level 8), whose deaths count toward the level's end: they take 100 more damage and show the skin. CHAR cloak count 9999 ticks (166 s from their spawn, **assumed** not endless): level 13's `ghost_1`, `ghost_2`, `ambush_tanker_1a`, `ambush_tanker_1b`: they fade with the same shimmer the player's cloak has, so they can be seen if looked for. `secret2` in level 1 drops one of each. AIs do not choose to use power-ups; only the items' pick-up by a player. The boss behaviours are ai.md §4.6.

**LSI.** Nothing beyond the pickup, `chr_has_lsi`, `give_powerup lsi`, talks, drops on death and the HUD text (R-HealthDial) is in the data or scripts.

## 9. The checkpoint message (ours; mid-level saves, 2026-11-07)

The original has no such mark: its `autosave` message is the level's own text in the message area. Ours tells the
player that a retry point was saved, so it is clear where a death goes back to (the user's request; the modern
convention). It replaces the small "Saving" word of the first autosaves.

- **When:** each rolling autosave the game writes in a story game (a level's start, a script's `save_game`, a fight
  won; `CheckpointNotice.ShowsFor`), once its files are on disk (the writing task's callback, deferred to the main
  thread; a write that fails, e.g. a full disk, shows nothing and leaves its warning in the log). On a script's
  `save_game K autosave` the level's own `autosave` sound and message still come at the call, as in the original, and
  ours follows at the safe tick the save is taken: two notices, possibly seconds apart (kept: the first is the level's). Never the suspend save on quit (Continue spends it; a death never goes back to it),
  never in a developer run or the Training Room (no autosaves there). It is timed on the wall clock (it outlives the
  new world after a level start) and is not drawn during a skip (the canvas draws nothing), a cutscene, the letterbox or
  while her input is off: its time runs on unseen.
- **Where:** the top-right corner, 3 % of the height from the top and right edges: free of the dials (bottom corners),
  the messages and subtitles (bottom centre), the portraits (top left) and the objective page (centre). The developer
  overlay is top left.
- **What:** a dark plate (the menus' backing, 55 % opaque) with a thin orange edge on its left; in it a ring the size of
  the text in the skin's orange (`UiSkin.Text`) and the words "Checkpoint saved" / «Контрольная точка сохранена»
  (`hud.checkpoint`) in the HUD's bold font at 16 of the original's points (a third larger than the messages' 12),
  white with the messages' dark outline.
- **How it moves** (`CheckpointNotice`): it fades in over 0.2 s; the ring's orange arc sweeps from nothing to a full
  circle over 0.7 s while it spins one and a half turns over a dim ring; then a white tick appears inside and the ring
  pulses once (to 1.25 and back over 0.3 s); the whole message stays until 3 s and fades out over its last 0.6 s.

**The pause menu** also says how far back she would go: "Restart from last autosave" carries, at its right end in a
smaller face in the menus' light blue, how long ago the autosave it restores was taken ("just now", "2 min ago",
"1 h ago", "3 d ago"; Russian «только что», «2 мин назад», «1 ч назад», «3 дн. назад»; `save.age_*`). Each row of
Earlier autosave shows the same instead of a date; a save of another format version says "From another version" there
and on Restart. The age is **play time on her timeline**: for a save of the level she is in, the world's ticks since the
save's tick (a death's restore puts the tick back, so the save she was just brought back to reads "just now"); for
another level's save, the slot's play seconds now (with the session's not yet written) less those in its carry record.
A pause, a quit or a night away does not age a save. A save whose carry record does not read shows the file's real age
(`SaveAge`).
