# Weapons (ONWC, armed animations, disarms, placements)

Survey for milestone 4b (spec `docs/superpowers/specs/2026-10-18-milestone4b-firearms-design.md`). Particle classes
(`BINA 3RAP`) are a separate survey; this page only names the classes the weapons reference. Byte layouts of TRAM/TRAC
are in `animations.md`, ONCC/CHAR/OBJC in `characters.md`, hit reactions and throws in `combat.md` and
`throws-and-inputs.md`.

Evidence tags: **[W]** oni2.net wiki (OBD:ONWC, XML:ONWC, OBD:BINA/OBJC/WEAP, …/PWRU, …/CHAR, OBD:TRAM, OBD:TRAS,
XML:ONCC, BSL:Variables, BSL:Functions, BSL:Inventory management, Gameplay, Seven, Cheats, Quotes/Manual), **[D]**
measured on the data (OniSplit XML of AE level0/level1, our own Python decoding of the `.dat`/`.raw` of every level
of both sets, our pose sampler), **[K]** the game's own `key_config.txt` (AE), **[B]** a BSL variable's documented
default, **[L]** behaviour read from the original engine (described in our own words), **[R-…]** a rule we define
because the data cannot decide it. Units: 1 unit ≈ 10 cm, 1 tick = 1/60 s, angles in radians unless stated.

**AE = vanilla for weapons [D].** All 12 `ONWC` are byte-identical in both sets except link values, the 4 padding
bytes at 0x71C, and the off-hand IK block 0x9C–0xBF, which AE zeroes and vanilla fills for the rifles (§2.3). The
OniSplit XML of all 12 is identical. Weapon/power-up/character placements are identical too (§5). The armed TRAMs both
sets share differ only in disarm-target shortcuts (AE adds `Stunned/6` to every pistol/rifle `_tgt`).

## 1. ONWC: weapon class (0x720 = 1,824 bytes, all in level0)

All 12 live in `level0_Final`; levels 3, 8, 13, 14, 18, 19 carry size-0 placeholders for the ones they place [D].
Offsets include the 8-byte instance header. Verified against OniSplit's XML for all 12 weapons in both sets [D].

| Offset | Type | OniSplit XML | Meaning |
|---|---|---|---|
| 0x008 | float[3] | `LaserSight/Origin` | Laser origin, weapon space [W] |
| 0x014 | float[3] | `Stiffness`, `AdditionalAzimuth`, `AdditionalElevation` | **Laser direction vector** (unit length). OniSplit's names are misleading: the three floats are firing mode 0's `Direction` to within 1° (w4_psm, w5_sbg, w7_scc 1°, the others < 0.01°); zero on w10_sni and w12_ba2 [D] |
| 0x020 | float | `LaserMaxLength` | 5000 (w7_scc: 50) |
| 0x024 | 4 B | `LaserColor` | B, G, R, A (red `00 00 FF FF`; w3_phr blue, w8_mbo green) |
| 0x028 / 0x02C / 0x030 | link, RGBA, float | `Normal*` | Crosshair TXMP, tint, scale |
| 0x034 / 0x038 / 0x03C | link, RGBA, float | `Locked*` | Crosshair while the aim ray is on a character [W] |
| 0x040 / 0x044 / 0x048 | link, RGBA, float | `Tunnel*` | "Tunnel" crosshair series |
| 0x04C / 0x050 | uint32, float | `TunnelCount`, `TunnelSpacing` | 15 and 10 in all |
| 0x054 / 0x058 / 0x05C | link ×3 | `AmmoMeter` Icon / Empty / Fill | HUD ammo meter textures |
| 0x060 | link | `Geometry` | M3GM of the weapon |
| 0x064 | char[32] | `Name` | `w1_tap` … |
| 0x084 | float | `MouseSensitivity` | Aim speed multiplier while held (also AI) [W] |
| 0x088–0x098 | float ×5 | `Recoil` Base, Max, Factor, ReturnSpeed, FiringReturnSpeed | §6.1 |
| 0x09C | float[9] | — (not exported) | Off-hand IK: second-hand vector, up vector, position; "disabled" [W]; zero in AE, set in vanilla rifles (§2.3) |
| 0x0C0 | uint16 | — | freeTime, always 0 |
| 0x0C2 / 0x0C4 | uint16 | `RecoilAnimationType`, `ReloadAnimationType` | TRAMType 149–156 / 164–171 |
| 0x0C6 | uint16 | `PauseAfterReload` | ticks |
| 0x0C8 | uint16 | `MaxShots` | magazine, in ammo units |
| 0x0CA / 0x0CC | uint16 | `ParticleCount`, `FiringModeCount` | slots used (of 16 / 2) |
| 0x0CE | uint16 | `PauseBeforeReload` | ticks |
| 0x0D0 | uint16 | `ReleaseDelay` | ticks the weapon keeps firing after release [W] |
| 0x0D4 | uint32 | `Flags` | table below |
| 0x0D8, 0x158 | 2 × 0x80 | `FiringModes/AIFiringMode` | AI firing modes, below |
| 0x1D8 | 16 × 0x50 | `Particles/ONWCParticle` | emitter slots, below |
| 0x6D8 | char[32] | `EmptyWeaponSound` | `weapon_empty` (w1, w2 only) |
| 0x6F8 | uint32 | — | runtime |
| 0x6FC / 0x700 | link ×2 | `Glow`, `GlowAmmo` | Floor glow under a dropped weapon (empty / loaded) [W] |
| 0x704 | float[2] | `GlowTextureScale` | 1×1 pistols, 0.6×0.6 rifles |
| 0x70C | float[3] | `PickupHandleOffset` | Pickup point offset, **applied on world axes** [W] |
| 0x718 | float | `HoveringHeight` | Height a dropped weapon floats at (−1.5 … 0.8) |
| 0x71C | 4 B | — | padding (junk in vanilla) |

**Flags (0x0D4)** [W names = OniSplit names, D counts]:

| Bit | Name | Weapons | Meaning |
|---|---|---|---|
| 0x2 | NoHolster | w11 | cannot be holstered |
| 0x4 | UsesCells | w3 w4 w6 w9 w10 w11 w12 | reloads with energy cells (else ballistic clips) |
| 0x8 | TwoHanded | w3 w5 w7 w8 w9 w11 | **rifle**: RightRifle/LeftRifle varient; others are pistols |
| 0x10 | RecoilAffectsAiming | w1 w2 | aim stays raised after firing [W] |
| 0x20 | Automatic | all but w4 w5 w11 | hold to keep firing at the shot delay |
| 0x80 / 0x100 | StunSwitcher / KnockdownSwitcher | w6 / w4 | AI goes to melee on a stunned / knocked-down target for the fight timer [W] |
| 0x200 | Explosive | w5 w11 | |
| 0x400 | SecondaryFire | w11 | fire2 enabled |
| 0x800 | BarabbasWeapon | w11 | no reload; `ai2_barabbas_retrievegun` [W]; AI search skips it (ai.md §4.6) |
| 0x1000 | Heavy | w11 | no run, jump or creep [W] |
| 0x2000 | AutoRelease | w11 | |
| 0x4000 | HasReleaseDelay | w1 w2 | use 0x0D0 |
| 0x8000 | HasLaserSight | w1 w3 | draw the laser line |
| 0x20000 | ScaleCrosshair | w1 w2 w3 w8 | crosshair scales with distance |
| 0x80000 | NoFade | w11 | a dropped weapon never fades |
| 0x100000 | DrainAmmo | w4 | drains ammo continuously |

**AI firing mode (0x80 bytes)** [W, XML:ONWC]: +0x00 flags (`0x1` NoWildShots: no deliberately wide first shot;
w5, w9), +0x04 inverse targeting matrix (4×3, unused), +0x34 `Direction` (barrel direction, weapon space), +0x40
`Origin` (a point of the barrel line at x = 0 [D]: its y, z equal the shot emitter's), +0x4C `PredictionSpeed`,
+0x50 `MaxInaccuracyAngle` (degrees in practice: w1/w2 = 10), +0x54 `AimRadius` (always 2.5), +0x58 `AISoundRadius`,
+0x5C `MinShootingDistance` (a **diameter**: the AI keeps half of it [W]), +0x60 `MaxShootingDistance` (0 = no limit),
+0x64 uint16 `MaxStartleMisses` (unused), +0x66 uint16 `SkillIndex`, +0x68 uint32 `FightTimer`, +0x6C
`ProjectileSpeed` and +0x70 `ProjectileGravity` (AI lead for slow shots; 0 = instant), +0x74/0x78/0x7C fire spread
length, width, skew. **SkillIndex is an index** into the ONCC's 13 `AIWeaponSkill` blocks (1 = w1 … 12 = w12), not
the bitmask the wiki describes [D]. Only w11 uses mode 1 (fire2).

**Particle slot (0x50 bytes)** [W, D]: +0x00 3×3 matrix and +0x24 position (OniSplit `Transform`: rows = images
of the particle's X, Y, Z axes, then the translation, all in weapon space), +0x30 char[16] particle class, +0x40
runtime, +0x44 uint16 `UsedAmmo`, +0x46 `ShotDelay` (ticks), +0x48 `RoughJusticeShotDelay` (ticks, used only under
the `roughjustice` cheat, "guns fire X times faster" [W: Cheats]), +0x4A `ActiveFrames` (minimum firing duration,
w4/w11), +0x4C int16 `TriggeredBy` (0 fire1, 1 fire2, −1 both; on the 12 weapons −1 marks every **non-ammo** slot:
flashes, shells, smoke), +0x4E `DelayBeforeFiring` (w11 warm-up 75). A slot with `UsedAmmo` > 0 is a **shot**
emitter; the others fire alongside it (muzzle flash, shell casings at the ejection port, smoke).

### 1.1 The twelve weapons (AE = vanilla)

Names from the manual [W: Quotes/Manual]. "Delay" = shot delay of the ammo slot, ticks; the rate checks the manual's
figure. Reload = PauseBefore / reload overlay (Konoko) frames, action frame / PauseAfter.

| Class | Name | Kind | Ammo | MaxShots | Delay (rate) | Release | Reload | Recoil base/max | Flags of note | Shot class (+ others) | AI min/max dist |
|---|---|---|---|---|---|---|---|---|---|---|---|
| w1_tap | Campbell Equalizer | pistol | clip | 10 | 12 (5/s ✓) | 4 | 10 / 70, 50 / 25 | 0.0419 / 0.2618 | Auto, laser, RecoilAffectsAiming | `w1_tap_e01` (+e02 flash, 2×e03 shells, e04, e05) | 12 / 900 |
| w2_sap | Hughes Black Adder SMG | pistol | clip | 30 | 5 (12/s ✓) | 2 | 13 / 70, 50 / 25 | 0.0105 / 0.0349 | Auto, RecoilAffectsAiming | `w2_sap_e01` (+6×e02, e03, e04) | 12 / 450 |
| w3_phr | SML3 Plasma Rifle | rifle | cell | 10 | 55 (1.09/s ✓) | 0 | 13 / 100, 75 / 30 | 0 | Auto, laser | `w3_phr_e01` (+e03–e06) | 16 / – |
| w4_psm | Phase Stream Projector | pistol | cell | 300 | 3, active 30 | 0 | 10 / 70, 50 / 25 | 0 | DrainAmmo, KnockdownSwitcher | `w4_psm_e01` (+e02, e04, e03) | 20 / 180 |
| w5_sbg | Superball Gun | rifle | clip | 4 | 120 (1 per 2 s ✓) | 0 | 25 / 96, 70 / 35 | 0 | Explosive, not Auto | `w5_sbg_e01` | 70 / – |
| w6_vdg | Van de Graaff pistol | pistol | cell | 5 | 200 (3.3 s; manual 3.1) | 0 | 13 / 70, 45 / 30 | 0 | Auto, StunSwitcher | `w6_vdg_e01` (+e02) | 16 / 50 |
| w7_scc | Scram Cannon | rifle | clip | 5 | 150 (2.5 s ✓) | 0 | 25 / 100, 80 / 35 | 0 | Auto | `w7_scc_e01` (+e02, 6×e03, e05) | 18 / 200 |
| w8_mbo | Mercury Bow | rifle | clip | 2 | 300 (5 s ✓) | 0 | 15 / 100, 75 / 33 | 0 | Auto | `w8_mbo_e01` (+e02–e06) | 12 / – |
| w9_scr | Screaming Cannon | rifle | cell | 6 | 600 (10 s ✓) | 0 | 25 / 110, 85 / 30 | 0 | Auto | `w9_scr_e01` | 80 / 350 |
| w10_sni | (unused) | pistol | cell | 9999 | 15 | 0 | 25 / – / 30 | 0 | Auto; no laser, glow or meter | `w10_sni_e01` | – |
| w11_ba1 | Wave Motion Cannon | rifle | cell | 20 | fire1 150 (3 ammo, warm-up 75, active 120); fire2 60 (1 ammo) | 0 | – (BarabbasWeapon) | 0 | NoHolster, Heavy, SecondaryFire, NoFade | fire1 `w12_ba2_e02` (+`w12_ba2_e03`); fire2 `w11_ba1_e01` | 20 / – ; fire2 70 / – |
| w12_ba2 | (WMC beam, internal) | pistol | cell | 9999 | 400 | 0 | – | 0 | Auto | `w12_ba2_e01` | – |

Other per-weapon values: `MouseSensitivity` w1/w2 1, w3/w9 0.7, w4/w6 0.9, w5/w7/w8 0.55, w11 0.25. Recoil Factor 5
(w1), 2.5 (w2), 1.05 elsewhere; ReturnSpeed / FiringReturnSpeed 0.00384 / 0.00175 (w1), 0.0183 / 0.0183 (w2), 0.01745
elsewhere (w3: 0). AI `PredictionSpeed` 60 (w9) … 10,000 (w8); `FightTimer` 240 (w4), 200 (w6); w5 projectile speed
150, gravity 0.5; w11 fire2 160 / 0.3. Recoil animation types: AutopistolRecoil (w1, w2), PhaseRifle, PhaseStream,
Superball, Vandegraf, ScramCannon, MercuryBow, Screamer (w9, w10, w11, w12); reload types likewise (ReloadPistol for
w1/w2).

**Only 10 weapons are real** [D]: w10_sni is never placed or carried and has no glow, laser or meter; w12_ba2 is
never placed or carried either: its `w12_ba2_e02/e03` classes are the WMC's fire1 emitters. Ballistic clips feed
w1 w2 w5 w7 w8; energy cells feed w3 w4 w6 w9 (and w11).

## 2. Where the weapon sits

### 2.1 In the hand [D]

- The weapon is held by the **fist bone of the class's weapon hand**: ONCC `WeaponHand` (0xC94) 0 = right
  (`right_handfist`, bone 18), 1 = left (`left_handfist`, 14). Only ninjas (`ninja_*`, `super_ninja`, `ninjabot`) are
  left-handed [W, D]. Their armed TRAMs use the `LeftPistol`/`LeftRifle` varients (one quirk: `NINRIFrun_fire_arc`
  is RightRifle).
- **The grip transform is the identity.** Weapon space is X forward (barrel), Y left, Z up, origin at the grip [W].
  Sampling Konoko's `KONPISidle1` and `KONRIFidle1` (frame 0, our pose sampler), `right_handfist`'s local X axis maps
  to (0.00, 0.01, 1.00) = the character's forward (+Z) and its Z axis to (0.20, 0.98, 0.00) / (0, 1, 0) = up, its Y
  axis to the character's left. So the weapon mesh drops into the fist bone's frame without any extra rotation or
  offset. Mesh bounds agree: w1_tap spans x 0.31…3.37 (grip just ahead of the pivot, muzzle at 3.37 = the shot
  emitter's x), w3_phr −2.29…6.86 (stock behind the hand).
- **Muzzle:** world transform of a shot = `World(fist) · ParticleTransform` (§1 slot, weapon space). On every
  weapon the shot slot's matrix row 2 (the particle's **local Y axis**) equals the firing-mode `Direction` (dot
  product ≥ 0.9999) and the laser direction to within 1° [D]: the barrel axis is the particle's +Y, slightly off weapon X on
  the two pistols (w1: 3° to the right, w2: 2.5° right and 0.5° down), matching the hand's pose. The
  particle survey decides which local axis a particle moves along; this page only fixes the frame.
- Muzzle positions (weapon space, x forward): w1 3.37, w2 2.57, w3 7.43, w4 3.27, w5 6.22, w6 4.58, w7 5.37,
  w8 9.01, w9 6.54, w11 fire1 15.72 / fire2 8.17.

### 2.2 Holstered, dropped, picked up

- **Holster position: not in the data, and the community docs are silent [D, W].** The `Holster`/`Draw*` animations
  are upper-body overlays; at their action frames (`KONPISholster` 13, `KONRIFholster` 15, `KONOKOdraw_pis` 10,
  `draw_rif` 8) Konoko's right fist is in front of her waist (≈ (−0.2, 11.1, 2.2) for the pistol, (−1.4, 10.0, 1.3)
  for the rifle, character frame), not at a hip or the back. Where the original draws a holstered weapon (if at all)
  must come from the user's memory: [R-HolsterView] below.
- **Dropped weapon:** floats at `HoveringHeight` above the floor with the `Glow`/`GlowAmmo` texture on the floor
  under its bounding box [W]. It lies 4800 ticks (80 s), then its alpha fades out over 600 ticks (10 s) and it is
  removed; a player's and a killed enemy's alike; picking it up starts the timers again on the next drop [L]. The class
  flag NoFade or `wp_disable_fade` (0 [B]) keeps it forever [L]. `wp_fadetime` (360, "free time for powerups" [B]) is
  registered but nothing reads it [L], which is why the wiki finds it has no visible effect. (Earlier versions of this
  page took the 360 as the fade time.)
- **Pickup point:** weapon position + `PickupHandleOffset` on **world** axes (a documented original bug that makes the
  WMC hard to pick up [W]); the tolerance is hard-coded and unknown [W].

### 2.3 Off-hand (vanilla only)

Vanilla stores an off-hand frame at 0x9C for the rifles (w3, w5, w7, w8, w9, w11), e.g. w3_phr second-hand vector
(0.893, 0.430, −0.135), up (0.423, −0.694, 0.583), position (2.53, 0.44, −0.14); AE zeroes it, and the wiki calls the
feature disabled. The rifle animations already place the left hand; ignore it (useful only for a later IK polish).

## 3. Armed animations

### 3.1 What exists (Konoko, merged `konoko > konokolev1 > konokocore`; AE = vanilla) [D]

Weapon TRAMs are `KONPIS*` (pistol, RightPistol) and `KONRIF*` (rifle, RightRifle), almost all in `konokocore`.

| Group | Pistol | Rifle | Notes |
|---|---|---|---|
| Stand / turn / crouch idle | `KONPISidle1/2`, `turn_left/right`, `crouch_idle`, crouch↔idle | `KONRIFidle1`, `turn_lt/rt`, `crouch_idle`, … | `DoAim` |
| Walk, run, run back, sidestep, stops, starts | full set (also walk sidesteps, crouch walk) | full set except walk sidesteps, crouch walk | Run speed: pistol = unarmed (0.882 u/tick), **rifle 0.804** (−9%); walk equal (0.225) |
| Crouch run (fw/back), jumps, flies, lands, flips, slides | yes | yes | `run_slide` is a Low attack (5 dmg) with CanPickup |
| Watch, startles | yes | yes | |
| Recoil overlay (type = ONWC 0x0C2) | `recoil_autopistol` 12 f (right arm only), `recoil_p_stream` 12, `recoil_vandegraf` 35 | `recoil_phase_rif` 16, `recoil_superball` 35, `recoil_scram` 16, `recoil_mercury` 30, `recoil_screamer` 35 | from **Anything**; Overlay; upper-body used bones |
| Reload overlay (type = ONWC 0x0C4) | `reload_autopis_o` 70 f (action 50), `reload_stream_o` 70 (50), `reload_vdgf_o` 70 (45) | `reload_rifle_o` 100 (75), `reload_super_o` 96 (70), `reload_scram_o` 100 (80), `reload_merc_o` 100 (75), `reload_scream_o` 110 (85) | from **Standing** (scram: Anything), to Anything; replaces arms, head, Mid |
| Holster (varient = weapon) | `KONPISholster` 21 f, action 13 | `KONRIFholster` 22, action 15 | Atomic overlay |
| Draw (varient plain or Combat) | `KONOKO/KONCOMdraw_pis` 25, action 10 | `draw_rif` 25, action 8 | |
| Pick up a weapon (unarmed) | `PickupPistol`: `KONPISpickup_pis_stand` 39 (action 15, Standing→Crouch), `_cr` 30 (9); `PickupPistolMid` `KONPISpickup_mid` 35 (15) | `PickupRifle` `pickup_rif_stand`/`_cr`, `PickupRifleMid` | Atomic |
| Pick up an item (power-up) | `PickupObject` + RightPistol: `KONPISpickup_stand` 45 (19), `_cr` 30 (15) | RightRifle: `KONRIFpickup_stand`, `_cr` | unarmed: `KONOKOpickup_stand` (20), `_cr`, `_mid` |
| Aiming screens (TRSC → TRAS) | `KONPISstand/crouch/run/ss_lt/ss_rt_fire_arc` | `KONRIFstand/crouch/run_fire_arc` (+ STR crouch_r) | §3.2 |
| Being shot | `KONOKObullet_chest1–3` (HitOverlay, 27 f, from Anything), `KONOKOshot_small` (10 f) | same | §3.4 |

**Armed melee** [D + W]: the data has almost no armed attacks. Konoko's set holds `KONRIFcomb_p` (type **PunchRifle**,
Standing, RightRifle, 15 dmg KnockdownHead, frames 18–24: a rifle-butt strike), `KONRIFkick_heavy` (Kick, rifle, only
via the CrouchStart shortcut) and `KONPISss_rt_punch` (sidestep-right punch, pistol). Everything else comes from the
Combat set: with R-Varient (`movement.md` §3.3) an active RightPistol varient admits plain and Combat candidates, so
an armed Konoko keeps every KONCOM punch, kick, combo and throw. The original has separate keys: `mousebutton1 → fire1`,
`mousebutton2 → fire2`, `mousebutton3 → fire3`, `f → punch`, `c → kick` [K], and "you can also use the punch and kick
keys … to perform melee with a loaded weapon in hand"; "wielding a rifle-type weapon will change some of your moves"
[W: Gameplay]. So **punch is not replaced by fire**: fire and punch are different inputs that share the left mouse
button only while unarmed. Unused armed attack TRAMs exist outside any TRAC (`KONPISrun_kick_lt/rt`,
`KONPISrun_jump_kick`).

### 3.2 Aiming screens [W + D]

A TRAS is a pose grid in a TRAM (type AimingOverlay, flags Overlay DoAim): frames ordered high-left, high,
high-right, left, centre, right, low-left, low, low-right (centre = frame 4), the last frame duplicated [W: OBD:TRAS].
Pistol and unarmed screens: 3×3, yaw step π/2 (±90°), pitch step π/3 (±60°), 10 frames. Rifle screens: 5×3, yaw
step π/4 ×2 each side, 16 frames; crouched rifles pitch ±30°. The screen is chosen by the base animation's aiming
type (Anything = stand, Crouch, Run, RunSidestep*, CrouchRun, Prone, RunBackwards; measured below) and varient, from the class's TRSC
(`konoko_screens` has 13 links, incl. unarmed `KONOKO/KONCOMstand_fire_arc`). It applies while the base animation has
`DoAim` and not `DontAim` (aiming type None also disables it) [W]. Used bones: whole body for stand screens, upper body
for run/sidestep ones.

**Measured in milestone 4b [D, OniSplit's TRAS layout].** TRAS: TRAM link 0x08, left step 0x0C, right step 0x10 (radians
per column), left frames 0x14, right frames 0x16 (uint16), down step 0x18, up step 0x1C, down frames 0x20, up frames
0x22; TRSC: uint16 count at 0x1E, TRAS links from 0x20. The screen TRAM's **type** field (not its from state, which is
None) is the key: Anything (stand), Crouch, Run, RunSidestepRight (both sidestep screens say Right), CrouchRun; it
answers base animations whose **aiming type** (TRAM 0x164; equal to the type in Konoko's set) is that type, else the
Anything screen, under R-Varient with the weapon bit counted twice (`KONPISidle1`, aiming type Stand → the
`KONPISstand_fire_arc` screen). The grid frames are full poses in their own pelvis frame, so the screen is applied
relative to its centre frame: pose · centre⁻¹ · aimed on every used or replaced bone, aimed = bilinear blend of the four
grid frames around the aim. Frames run high-left → low-right with + yaw = the character's left: bending `KONPISidle1`
frame 0 turns the right fist's X axis (the barrel) to yaw 54° / 110° / −106° for aims of 45° / 90° / −90° and to pitch
±60° for ±60°; `KONRIFidle1` 44° / 84° / −91°; `KONPISrun_lt` 44° / 89° / −89°. Every armed placement's stand (both
sets) has DoAim and a screen with its own weapon bit.

### 3.3 Coverage: every placed class (AE, 124 classes, 974 placements) [D]

With each class's TRAC chain merged (all entries), every armed placement (348) has, for its own hand and weapon
kind: a Standing stand, a run, the weapon's recoil overlay and its reload overlay; and every placed class has holster,
draw, pickup, HitOverlay, Blownup and Stun animations. Measured again on our decoder (milestone 4b, both sets, every
level's own TRACs; `ArmedAnimationRealDataTests`): all 348 armed placements per set pass, with the weapon bit counted
twice in R-Varient (R-WeaponVarient: RightPistol | Combat picks `KONPISidle1`, not `KONCOMidle1`). Two corrections:
**the striker family's holster and draw are full-body animations** (`STRPISholster`, `STRRIFholster`,
`STRIKE/STRCOMdraw_pis/_rif`: no Overlay flag; 22 placed classes per set have no holster overlay at all: striker_*,
elite_*, TCTF_swat*, barabus), so holstering and drawing must play them as base animations when the class has no
overlay of the type; and **`ninjabot`** is left-handed but its (comguy) collection has only Right* stances (never
placed armed; armed, it needs the mirrored varient). Families: konoko-based (Konoko outfits, CopfemA, gen_f, Shinatama, Shinzom, red* via konokocore)
have 4 HitOverlays and 3 Blownups; strikercore-based (striker, comguy, thug, elite, TCTF, tanker, ninja, muro,
doctors, security, griffin, barabus) 2 and 2. Vanilla keeps its TRACs per level; our XML exports cover only level0/1
there, so the same check must run on our own decoder for vanilla (§8).

### 3.4 Being shot [D; mapping R]

There is no "shot" reaction type distinct from melee except **HitOverlay** (type 57): short upper-body flinches from
state Anything (`KONOKObullet_chest1–3` 27 f, `KONOKOshot_small` 10 f; `STRIKEbullet_chest1–2` 15 f) layered over
whatever the victim is doing. `HitOverlayAI` (232) has no TRAM. Heavier gunfire effects reuse melee/explosion types:
**Blownup / BlownupBehind** (Standing → Fallen*, DropWeapon, 76–85 f), **Stun** (Stunned loop, `KONCOMstun2/3`
120/60 f, `STRCOMstun1–3`), and the Knockdown types. The particle's `DamageChar`/`DamageBlast` action carries a damage
type (0–6 occur in the weapon particles; e.g. `w1_tap_p01` type 0, `w5_sbg` blast type 5); mapping the types to these
reactions is part of the particle survey.

**DropWeapon flag** (the victim drops its weapon): every Blownup/BlownupBehind, every standing knockdown
(`KONOKOknockdown*`, `STRIKEknockdown*`: all 23 collections reach only these, so every class drops its gun when
knocked down), and the plain throw targets Thrown1–6 [D]. The
disarm targets (Thrown11–16) do **not** carry it: the thrower takes the weapon instead (§4).

## 4. Disarm throws

**Data [D].** Disarms are ordinary throws whose target type is Thrown11–16; the **thrower** animation has the
**Combat** varient and the same key as the plain throw; the **target** carries the victim's weapon varient.

| Class | Thrower TRAM | Type (input) | Range | Victim start (x, z), angle | Target (type, frames, self-dmg @frame, end) | Action frame |
|---|---|---|---|---|---|---|
| Konoko | `KONPISthrow_fw_p` | ThrowForwardPunch | 15 | (−1.00, 11.66), π | `KONPISthrow_fw_p_tgt` Thrown11, 175 f, 20 @80, FallenBack | 97 |
| Konoko | `KONPISthrow_fw_k` | ThrowForwardKick | 15 | (−0.67, 11.74), π | Thrown12, 98 f, 20 @41, FallenBack | 28 |
| Konoko | `KONPISthrow_bk` | ThrowBackwardPunch | 15 | (−0.12, 8.86), 0 | Thrown13, 210 f, 20 @66, FallenFront | 120 |
| Konoko | `KONRIFthrow_fw_p` | ThrowForwardPunch | 15 | (−0.87, 11.70), π | Thrown15 (RightRifle), 99 f, 20 @45, FallenBack | 42 |
| Konoko | `KONRIFthrow_bk_p` | ThrowBackwardPunch | 20 | (−0.31, 9.49), 0 | Thrown16, 89 f, 10 @66, **Standing** | 36 |
| Striker family | `STRPISthrow_fw` / `_bk` | Fw/Bk Punch | 15 | (−1.28, 14.65) / (−0.09, 9.58) | Thrown11 85 f 15 @28 / Thrown13 120 f 20 @45 | 27 / 61 |
| Comguy family | `COMPISthrow_fw` | ThrowForwardPunch | 15 | (−1.11, 13.14) | Thrown11, 116 f, 15 @78 | 58 |
| Elite, Ninja, Red, Tanker | `ELIPIS*`, `NINPIS*`, `REDPIS*`, `TANPIS*` fw + bk | Fw/Bk Punch | 15–16 | | Thrown11 / Thrown13 | 29–82 |

Pistol disarms exist for every fighting family; **rifle disarms only for Konoko's family** (Konoko, CopfemA, gen_f,
Shinatama, red). Thrown14 and Thrown17 are unused. No backward-kick or running disarm exists. Targets start from
Standing, Crouch(/10) and Stunned(/6) (backward ones also Walking*), are Invulnerable and atomic.

**What happens to the weapon** [W + R]: the thrower's **action frame** is "when weapon theft occurs in a disarm anim"
[W: OBD:TRAM]. Rule R-Disarm below moves the weapon from the victim's hand to the thrower's at that frame.

**The merge-rule problem, measured [D].** Our loader's rule (`animations.md`: a nearer collection's group hides an
ancestor's whole `(state, type, varient)` group) **drops all five of Konoko's disarms**: `konoko_animations` holds
`KONCOMthrow_fw_p`, `throw_fw_k`, `throw_bk`, `throw_bk_k` (Standing, Combat) and `konokolev1` another
`throw_fw_k`, which hide konokocore's `KONPIS/KONRIF*` throwers of the same keys. The same happens to `red_*`
(red_animations hides konokocore's) and `TCTF_swat*` (TCTFswat_animations hides striker's `STRPISthrow_fw/_bk`).
Striker, comguy, ninja, elite and tanker keep theirs because their plain and disarm throwers sit in the **same**
collection (where both are kept and chosen by weight). Fix: R-ThrowMerge.

**Left-handed victims.** All disarm targets use **Right**Pistol/RightRifle, including the ninjas'
(`NINPISthrow_fw_p_tgt` is RightPistol). A ninja holds LeftPistol, so a strict varient match never lets anyone
disarm a ninja: R-DisarmHand.

## 5. Placements

### 5.1 Layouts (OBJC objects; header as in `characters.md`) [W + D]

- **WEAP** (68 bytes from the type tag): header (tag, id, flags, position, rotation in degrees) + 0x24 char[32] weapon
  class name. **No ammo field**: a placed weapon's magazine state is not in the data (R-PlacedAmmo). All 16 placed
  weapons have rotation (0, 0, 0) and flags 0, except one w5_sbg in level 10 (flags 1 = locked, editor-only).
- **PWRU** (40 bytes): header + 0x24 four ASCII bytes in reading order (unlike the reversed object tags):
  `AMMB` ballistic clip (OniSplit `Ammo`, red), `AMME` energy cell (`EnergyCell`, green), `HYPO`, `SHLD` force shield,
  `INVI` phase cloak (both act when taken, hud.md §8), `ALSI` LSI [W].
- **Power-up look** (playtest 1) [D, L]: the PWRU names no geometry; the game settings `ONGSgame_settings` (level0)
  hold, per kind in the order above plus one unused slot, the model (0xA0, 7 × char[128]: `powerup_ammo`, `_cell`,
  `_hypo`, `_shield`, `_invis`, `_lsi`; level0 has all but `M3GMpowerup_lsi`, which is in level 1's file; the original looks the names up among all loaded instances), a glow texture (0x420, 7 × char[128]:
  `glowtex_ammo` …) and the glow size (0x7A0, 7 × 2 floats: 5 × 5 units, the LSI 6 × 6). The original draws the model
  at the item's position turned by its Y rotation, lifted so the model's lowest point is at the placement (position
  − bounding-box min Y), with the glow lying flat 0.1 units above that bottom at a third of full alpha (no Z write).
  **No spin and no bob**: the item stands still.
- **CHAR** (`characters.md`): 0x088 weapon name (`""`/`none` = unarmed), 0x1D8 five use/drop uint16 pairs (ballistic
  clips, cells, hypos, shields, cloak), 0x1F4 ammo percentage ("fullness of current ammo clip" [W]), flags
  InfiniteAmmo 0x80, NoAutoDrop 0x1000 (keeps used shield, cloak and LSI on death), HasLSI 0x200; out-of-ammo script
  (0xC8 + 6×32) "called when the character runs out of ammo by reloading with the last available clip" [W]. "Use" =
  stock the character can consume (spare clips/cells), "drop" = what it leaves on death [W].

### 5.2 Counts (AE = vanilla, byte-identical) [D]

| Level | WEAP | PWRU (AMMB/AMME/HYPO/SHLD/INVI/ALSI) | Armed CHAR / all | Starting weapons |
|---|---|---|---|---|
| 1 | – | 4/2/1/–/–/1 | 12/58 | tap 1, sap 4, phr 7 |
| 2 | – | 1/1/–/–/–/– | 15/39 | tap 1, sap 9, phr 4, scc 1 |
| 3 | phr | 2/4/5/–/1/– | 23/65 | tap 4, sap 11, phr 5, scc 2, ba1 1 |
| 4 | – | 2/3/2/1/–/– | 20/50 | tap 2, sap 6, phr 7, vdg 1, scc 4 |
| 6 | – | 1/5/–/3/2/1 | 47/96 | tap 2, sap 13, phr 15, sbg 4, vdg 6, scc 7 |
| 8 | phr, mbo ×2 | 2/–/–/1/5/– | 44/138 | tap 8, sap 20, phr 9, scc 4, mbo 2, ba1 1 |
| 9 | sbg, mbo ×2 | 2/1/4/1/3/– | 27/76 | sap 10, phr 8, psm 2, scc 6, mbo 1 |
| 10 | sbg | 1/1/5/1/–/– | 17/63 | sap 5, phr 3, psm 2, vdg 4, scc 2, mbo 1 |
| 11 | sbg | 1/1/3/–/–/– | 23/55 | tap 10, phr 5, psm 1, vdg 1, mbo 6 |
| 12 | sbg | 1/2/11/3/3/– | 21/54 | sap 4, phr 7, psm 2, vdg 1, scc 2, mbo 4, scr 1 |
| 13 | – | –/1/2/–/1/– | 4/31 | sap 1, sbg 1, vdg 1, scr 1 |
| 14 | – | 1/–/1/–/2/– | 33/68 | tap 12, phr 10, psm 2, sbg 2, vdg 4, mbo 2, scr 1 |
| 18 | sap, vdg, scr ×2 | 3/1/6/3/1/– | 28/91 | tap 9, sap 2, phr 10, psm 1, sbg 1, mbo 4, scr 1 |
| 19 | psm, sbg | 5/5/9/1/7/– | 34/90 | tap 1, sap 5, phr 10, psm 1, vdg 6, scc 4, mbo 5, scr 2 |
| **Total** | **16** | **26/27/49/14/25/2 = 143** | **348/974** | w4 11, w5 8, w11 2 (Barabas), w10/w12 0 |

The **player** starts with `w1_tap` in levels 2, 3, 4 and 18 (levels 2: 1 spare clip, 1 hypo; 3, 4: 1 clip), unarmed
elsewhere. Character inventories: spare clips 1–100 (64 characters with 1), cells 1–100, hypo drops on 190; ammo
percentage of armed characters 100 (285), 50 (37), 25 (13), 0 (7), others 5–75; InfiniteAmmo on 6 armed characters
(levels 3, 8, 12, 19); one out-of-ammo script in the whole game.

### 5.3 Pickup and inventory rules (documented) [W, K]

- One weapon at a time, holstered or not; picking up a weapon while holding one **exchanges** them [W: Gameplay].
- Keys (original): `q` swap = pick up weapon/item **and** holster/draw, `e` drop, `r` reload, `tab` hypo, `ctrl`
  action (doors, consoles) [K, W: manual]. Items are picked up with the key, also during any animation flagged
  CanPickup (slides, rolls: 40 TRAMs) [W: OBD:TRAM]; `NoAIPickup` blocks AIs (Striker's dive).
- Carry limit: "7 hypos, 7 ammo clips, and 7 energy cells (if you count the ones in use)" [W: Seven].
- Ballistic clips reload any ballistic weapon, cells any cell weapon [W: manual]; reloading early **wastes** the rest
  of the magazine [W: Gameplay]; a reload can be interrupted (disarm, hit) "which can cause you to lose a clip".
- `weapon_reset` "resets all unheld weapons to their starting state"; `chr_givepowerup` amounts: ammo/cell/hypo counts,
  shield in percent, invis in frames [W: BSL].
- AI: `GoForGunChance` (ONCC; Konoko 55, strikers 30–50) to run for a weapon, `RunPickupChance` (60) for a running
  pickup [W: XML:ONCC]; Barabas's teammates refill a weapon they pick up (the "reload by handing it over" trick [W]).

## 6. Aim, recoil, inaccuracy

### 6.1 Player

- **Crosshair:** the ONWC crosshair texture, `Locked` variant when the aim ray is on a character; with ScaleCrosshair
  it scales with distance (`wp_pow_adjustment` 0.3, `wp_scale_adjustment` 1 [B]). The laser (w1, w3) is drawn from
  the laser origin along the laser direction up to `LaserMaxLength`, `fx_laser_width` 0.2 [B]. The original draws the
  crosshair **where the laser/barrel ray hits** (hence "scales with distance"), not at the screen centre.
- **Aim** comes from the mouse (`aim_LR`, `aim_UD` [K]); the body turns to it and the aiming screen bends the upper body
  by up to ±90° yaw and ±60° pitch (§3.2). Camera canter while aiming `cm_canter_weapon` 7° [B]; `chr_aim_width` 70°.
- **Auto-aim exists and is on by default:** `chr_weapon_auto_aim` 1, `chr_auto_aim_arc` 90°, `chr_auto_aim_dist`
  40 units [B]. What it does exactly is undocumented.
- **Recoil** [W]: "Recoil makes the aim travel upwards as the trigger is held down"; RecoilAffectsAiming (w1, w2) keeps
  the aim raised after firing; without the flag there is still recoil. Values are radians (w1 max 0.2618 = 15°, base
  0.0419 = 2.4°), return speeds radians per tick. Only w1 and w2 have non-zero base/max. Factor's exact use is
  undocumented (`recoil_edit` lets testers tune base, factor, max, return speed [B]). Rule R-Recoil.
- The **player has no random spread** in ONWC; any spread is in the particle classes' emitters.

### 6.2 AI

Per weapon (ONWC firing mode) and per class (ONCC 13 `AIWeaponSkill` blocks, indexed by SkillIndex) [W: XML:ONCC]:
`RecoilCompensation` (0–1; 1 = no recoil for this AI), `BestAimingAngle` (radian floor of inaccuracy),
`ShotGroupError` (error fraction applied to the final aim), `ShotGroupDecay` (0–1: how fast the starting error
shrinks), `ShootingInaccuracyMultiplier`, `MinShotDelay`/`MaxShotDelay` (ticks between trigger pulls). Examples
(w1 / w3): striker_easy_1 comp 0.3, error 0.4 decay 0.4, inaccuracy 3, delay 30–45 / angle 0.0105, error 0.05,
inaccuracy 1.5, delay 15–45; elite_easy_1 inaccuracy 1.3 / 3.5; tanker_easy_1 4 / 3. ONCC targeting:
`StartleMissAngle` 0.5 × distance (max `StartleMissDistance` 25) for the wild first shot (skipped with NoWildShots),
`PredictDelayFrames` 5, `PredictVelocityFrames` 15, `PredictTrendFrames` 60, `PredictAmount` 1. The weapon side:
`MaxInaccuracyAngle` (re-aim threshold), fire spread (length/width/skew: w1 180/3/0.105, w2 150/3/0.209, w4 120/10/0),
`PredictionSpeed`, shooting distance band. `AIRateOfFire` (ONCC) is unused [W]. AI flags `EnableMeleeFireDodge`,
`ShootDodge` ("face the shooter and shoot back while dodging").

## 7. Rules we must define

- **R-Grip.** The weapon's transform = the weapon-hand fist bone's world transform (identity grip, §2.1); body scale
  applies. A shot's start = that × the slot transform.
- **R-AimPoint (spec §3.3; playtest 4, the user's ruling = original Oni).** Konoko's facing follows the camera (combat
  stance); the aiming-screen yaw/pitch is the direction from the weapon hand to the mouse's aim ray's first hit (or
  5000 units along it), clamped to the screen's range (pistol ±90°/±60°, rifle ±90°/±60°, crouched rifle ±30° pitch).
  The player's shot leaves the muzzle **along the barrel as her pose holds it** (`Weapon.Barrel`: the barrel slot's
  world position and +Y in the simulated grip, recoil included; the barrel slot = the first shot slot fire1 triggers),
  never turned toward the aim point, at any time the trigger works (R-FireGate: also mid-punch or mid-kick, wherever
  the move swings the gun). The laser (R-LaserSight) and the crosshair (R-Crosshair) use the same ray, so all three
  agree. Everything comes from the simulated pose (aim angles + animation + overlays), never from the camera, so it
  is deterministic; the view only draws it. The player is the fighter a `PlayerBrain` drives
  (`Fighter.ShootsAlongBarrel`). Auto-aim off (spec decision; the original's is on, §6.1).
- **R-AiAimTurn [R].** An AI holder's shot slot still turns to its brain's aim point when that lies ahead of the muzzle
  within 45° of the barrel (`Weapon.MaxAimTurn`; else along the barrel), then the recoil pitches it up: the AI's skill
  numbers (§6.2: BestAimingAngle, ShotGroupError, the lead) model its accuracy, and its aiming screens are off by 3.5–11°
  (below), which would add a miss the data never meant. This is what the shots of every fighter did before playtest 4.
- **R-Fire.** On fire1 down (or held, if Automatic): if not reloading, not in a pause and the slot's cooldown is 0
  and magazine ≥ UsedAmmo → spawn every slot with TriggeredBy 0 or −1 (fire1), subtract UsedAmmo of the ammo slots,
  start the cooldown = ShotDelay, play the recoil overlay (restart it each shot). Non-Automatic: one shot per press.
  HasReleaseDelay: after release keep firing for ReleaseDelay ticks (w1 4, w2 2: a tap fires at least one shot and a
  short burst ends cleanly). ActiveFrames: once started, fire for at least that many ticks (w4 30). DelayBeforeFiring:
  wait that long after the press before the first shot (w11 75). DrainAmmo (w4): spend 1 per shot tick while held.
  Implemented (milestone 4b): DrainAmmo weapons repeat like Automatic ones (w4: a shot tick every 3 ticks, 300 rounds
  = 15 s of stream; a tap streams for its 30 active frames); AutoRelease stops firing exactly ActiveFrames ticks
  after the first shot even while held (w11 fire1: shot at 75, Stop at 195), a new pull is needed; for AutoRelease
  weapons (today only w11) the warm-up runs to its shot once pulled, even if the trigger is let go (for any other weapon
  the shot after a warm-up needs the trigger still held, or its ActiveFrames); both firing modes share one cooldown; fire2 needs SecondaryFire and a second firing mode. A
  pull on an empty magazine is a dry pull (no Start). The particle events: particles.md §2.4.
- **The wave motion cannon and a held trigger (playtest 4) [D].** One pull: 75 ticks' charge (`w12_ba2_e03`), then the beam `w12_ba2_e02` for 0.71 s (42.6 ticks: its Start sets that lifetime and its Lifetime list stops it, whatever the trigger does), 3 cells. Held or tapped gives the same: w11 is not Automatic or DrainAmmo, and it has AutoRelease, so holding never lengthens or repeats a beam; a new pull fires 150 ticks after the last shot. The data has no sustained beam. As built the slot's firing state runs 120 ticks from the first shot (Stop at 195). 120 = 75 + 45 suggests the original counts ActiveFrames from the pull, right after the beam stops itself at 117.6; nothing visible depends on it, so it stays. The player's complaint was the drawing as well: particles.md §5.3 R-ContrailEmitter. Only w11 has AutoRelease; w4 (DrainAmmo) streams while held. Automatic and DrainAmmo are unchanged, and the stream projector gets the same muzzle ribbon.
- **R-HeldBeam (ours; the user's ruling, from their memory of the original: "making laser on hold click").** A second reading of the data confirms the one above: nothing in w11_ba1 or its classes sustains a beam, so this is an invention on the data's numbers, not a recovery. `SustainedBeam.Enabled` switches it; it applies to the player's hands only (`Fighter.Shoot` sets `Weapon.HoldSustains`), and AI holders run the code above unchanged.
  - **Data:** the press's charge (75 ticks, `w12_ba2_e03`, `benrgy_fire` on the pull, spirals and a flare from it), the beam's emitters (25 particles a second, 2–8 each, MinorKnockdown), its sound (`benrgy_fly`, started once), 3 cells at the shot, a tap = the same single 0.71 s beam.
  - **Ours, derived:** held when the 0.71 s runs out, the beam stays on, its Lifetime timer kept from running out (`SustainedBeam.KeepAliveTicks`), no event sent, so no restart. A cell per 0.71 s / 3 = 14.2 ticks after the first 42.6 ticks, down to 0 (20 cells: 284 ticks, 4.73 s); a pull still needs 3. Released or empty it stops at once (Stop; what already flew is the tail). The gap before the next pull is the tap's: ShotDelay − beam length = 107 ticks from the beam's end. A trigger held through a wait pulls when the gun is ready.
  - **Ours, rules:** any hit on her stops the beam (`hurt && BeamOn`), a bullet's flinch too, which R-FireGate lets through for other guns; the charge is cut only by what R-FireGate names. Her beam plays no Screamer recoil overlay (below). Holster and drop stop it through the existing paths.
  - **Oddities found in the second reading (playtest 4).** The overlay lifted her barrel 12.7° at its peak for 35 of the beam's 42.6 ticks, and the player's shots leave along the barrel (R-AimPoint): the beam and the crosshair climbed off the target. The data's Recoil Base and Max are 0. Fixed for her; the AI aims at a point, and keeps the overlay. A pull with 3–5 cells left stopped firing on the shot's own tick (`!HasAmmo`): 3 cells, no beam, no damage. Fixed for her; **the AI still has this**, as it must stay byte-for-byte, so an AI's sixth beam of 20 cells never shows. A press during the 150 ticks' wait was dropped silently, and so was a hold; a hold now pulls, a tap in the wait is still dropped. Close up the ribbon flickered: particles.md R-BeamHold. `MouseSensitivity` (w11: 0.25) is not applied by anything, for any gun. BarabbasWeapon forbids reloading [W], so 20 cells are all she gets, and with under 3 left fire1 is silent (no EmptyWeaponSound).
- **R-SemiAuto [R] (remaster, after the M4b feel test).** Original: w1_tap is Automatic (held, it fires every 12
  ticks = 5 shots/s). Remaster: the player's w1 fires one shot per press, as a modern semi-automatic pistol (and as
  the user remembers it). A press is one tick of trigger, so the release delay still runs; a press while the last
  shot is under way (firing or its cooldown, `Weapon.TriggerBusy`) is buffered and fires on the first tick the weapon
  can fire again (a press 5 ticks after a shot fires 12 ticks after it), however long that takes. A press while the
  trigger cannot reach the weapon (`Fighter.CanPullTrigger` false: a draw, holster or pickup playing, R-FireGate's stun,
  hit or throw, or a reload phase including the pauses before and after it) stays buffered for at most
  the controller's input buffer (`ControllerSettings.InputBufferTicks`, 8 ticks, counted while it is blocked): a press
  5 ticks before the trigger connects again fires on that tick, one 20 ticks before is dropped. A press emitted on a
  tick whose own world step then closes the gate (a hit landing that tick) is still lost. Holding the trigger through
  the last round does not auto-reload a semi-automatic weapon; a press on the empty magazine does (dry pull) only
  with the AutoReload setting (R-ManualReload: by default only R reloads the player's weapon). Only the
  player's brain applies it (`PlayerBrain`, classes in `SemiAutomatic.Classes`: `w1_tap`); AI holders and every other
  weapon (w2 automatic pistol included) keep the data's behaviour.
- **R-FireGate [R].** She fires and starts a reload only when alive and able to act: not thrown or lying down, not
  stunned or staggered (no controller hold except a block's), not in a knockdown, blow-up or dead landing, not in a hit
  reaction before its hit stun ends; a pickup, holster or draw also blocks it (R-Holster). Her own melee attack
  (punch, kick, throw) does **not** stop the trigger (playtest 4, the user's ruling: "in the original it was possible
  to shoot at any time, even in the moment of fighting"; the shot follows the swung barrel, R-AimPoint), but a reload
  does not start during one. The Normal shot's hit overlay does not (it changes no state). When she becomes
  unable, firing under way stops at once (Stop to the started slots: no release-delay tail, active-frame minimum or
  warm-up is left to run); the cooldown runs on. Why: the stun weapons (w4, w6, StunSwitcher/KnockdownSwitcher) make
  the victim helpless for melee; a stunned enemy shooting back defeats them. Firing in the air stays allowed.
- **R-Heavy [R].** With a Heavy weapon drawn (w11_ba1) she walks: the movement intent loses run (Walk forced on),
  sprint and jump. Crouching stays possible (crouch movement is the crouch walk).
- **R-Magazine.** A new weapon from a CHAR starts at ⌊MaxShots × AmmoPercentage / 100⌋ (rounded down to a multiple of
  UsedAmmo); InfiniteAmmo never decrements. **R-PlacedAmmo:** a placed or spawned weapon starts full; a dropped
  weapon keeps its count.
- **R-Reload.** Requires a spare of the weapon's kind (clip or cell; BarabbasWeapon: never). On R (or fire with an
  empty magazine and a spare: auto-reload, for AIs and with the AutoReload setting, R-ManualReload): wait PauseBeforeReload, play the reload overlay; at its **action frame**
  consume one spare and set the magazine to MaxShots (the rest is wasted); firing is allowed again
  PauseAfterReload ticks after the action frame. Measured: action + pause-after lands 5–9 ticks after the overlay's
  end for every Konoko reload (pistol 50 + 25 vs 70, rifle 75 + 30 vs 100, screamer 85 + 30 vs 110), so it reads as
  "until the overlay ends". A hit reaction, throw or knockdown before the action frame cancels it, clip kept
  [R-ReloadCancel]. Overlays from Standing apply while standing/walking; running reload: allowed with the same overlay
  [R-ReloadMove]. Implemented (milestone 4b): R or an empty pull (with a spare) starts the pause on the floor while the
  weapon is drawn; the overlay starts in the shooting phase of the tick the pause ends, so with the key on tick 1 the
  w1 magazine is full on tick 60 and fires again on tick 85; one spare is spent at the action frame (none left: the
  reload is cancelled); a class without the overlay reloads at once. Cancelled before the action frame by any melee
  hit, a throw, a shot that plays a reaction (not a flinch), death, leaving the floor, or the overlay being replaced.
- **R-Recoil (playtest 4).** Recoil angle r (pitch up, radians) per weapon: each shot r ← min(Max, r + Base × s);
  each tick r ← max(0, r − (firing ? FiringReturnSpeed : ReturnSpeed)); s = 1 for the player, 1 − RecoilCompensation
  for an AI (its class's skill for the weapon; `Weapon.RecoilScale`). Without RecoilAffectsAiming r pitches the barrel
  itself (`Weapon.SlotWorld`, so `Weapon.Barrel`: the shots, the laser and the crosshair rise together and come back by
  themselves). With RecoilAffectsAiming in the player's hands each shot's climb (the increase of r, so at most Max
  above where r has returned to) goes into her aim for good instead (`Weapon.RecoilKick` → `Fighter.AimKick`; Play
  turns the camera up by it after the tick, as if the mouse had moved, and the mouse must pull it down); the barrel is
  then not pitched (no double count). An AI's turned shot (R-AiAimTurn) is pitched by r. Factor unused (no evidence).
  Before playtest 4 r only pitched the shot, invisibly, and the AI lowered its aim point by r × RecoilCompensation.
  By the numbers: see "Recoil by weapon" (§10).
- **R-Inventory.** Spares per kind (clips, cells, hypos) capped at 7 [W]; a pickup beyond the cap is refused and the
  item stays. Power-ups are picked up with the pickup key within the pickup radius (R-PickupRadius: 8 units around
  the item, or the weapon's handle point, horizontally; 4 vertically), also during CanPickup animations.
- **R-Pickup.** Unarmed: PickupPistol/PickupRifle (Standing, Crouch; Mid when the item is 6–14 units above the feet);
  the weapon attaches at the action frame. Armed + item: PickupObject with the weapon varient. Armed + weapon (swap):
  drop the held one at the hand, then PickupPistol/Rifle; the new weapon attaches at the action frame.
  Implemented (milestone 4b): reach = the handle point within 8 units horizontally and from 4 below to 14 above the
  feet (Mid from 6 up), only once the item has landed; the item is taken when the animation's frame count reaches the
  action frame (`KONPISpickup_pis_stand` 15: the 15th tick of the animation), fighters served in id order (a later
  one finds nothing); during a CanPickup animation it is taken at once; a power-up over the carry limit starts nothing.
  **Reach 8, not 6 (playtest 4).** The original's radius is unknown (§9); the first value, 6, left level 1's training
  rifle out of reach from the floor. `weapon_spawn w3_phr 7045` puts it on a counter 9 units high and 6.4 deep (flag at
  y −289.02, floor −298, both sets); w3_phr's handle point (offset 2.29, 0, 0.46 on world axes, HoveringHeight −0.7)
  lies 3.0 and 3.4 units from the counter's two long edges, and her 3.5-unit capsule keeps her feet 6.5–6.9 units
  from it, so only climbing on the counter (a jump) reached it, while the script waits for `Pickup_Rifle` or
  `Pickup_Rifle_Mid` from her. The pistol on the other arm (7042) is 5.5 units away from one side, 7.9 from the other.
  8 = capsule radius + 4.5 covers both from either side; 8.3 above the feet, the rifle takes the Mid pickup. The other
  scripted spots in levels 1–4 (7043, 7044: power-ups on the same counter; levels 2–4 spawn nothing) lie within 5 of
  a side; the placed items on crates (level 1's ammo 39.8 up, level 4's 33 up) stay out of reach from the floor.
- **R-Holster.** Holster (Q): `Holster` overlay with the weapon varient; at its action frame the weapon leaves the hand.
  Draw: `DrawPistol`/`DrawRifle` (plain or Combat); attaches at the action frame. NoHolster weapons cannot be holstered.
  Holstered = unarmed varient and unarmed melee; speed: rifle armed runs 9% slower by its animations, nothing else.
  Implemented (milestone 4b): the overlay when the class has one, else the full-body animation of the type (the
  striker family) when the current animation may be replaced, else (no such animation at all) at once; holstering
  cancels a reload before its action frame; no firing while a holster, draw or pickup plays.
- **R-HolsterView.** Pistol at the right hip, rifle on the back, offsets chosen by eye (the data has none: neither ONWC
  nor ONCC has a holster offset, re-checked in demo D6). Hidden by default (the user's milestone 4b choice); the
  setting `[video] show_holstered_weapons` (no menu entry yet) draws them.
- **R-Drop.** Drop key or a DropWeapon animation start (knockdowns, blown-ups, plain throw targets) or death: the
  weapon leaves the hand at its current transform, falls to the floor, then hovers at HoveringHeight; original: it lies
  4800 ticks, fades out over 600 and is gone, unless NoFade or `wp_disable_fade` [L] (§2.2).
  **Remaster: dropped weapons stay** (the user's choice, the modern convention): `CombatSettings.DisableFade` is on by
  default; `--weapon-fade` (Play) turns the original fade back on.
  Implemented (milestone 4b, fade corrected after the feel test): the item starts at the grip point and falls at
  0.06 u/tick² (R-PartGravity) to the floor below plus HoveringHeight; with fading on, the 4800 + 600 ticks count from
  the drop (`Pickups.FreeTicks`, `Pickups.FadeTicks`) and the view's alpha falls linearly over the last 600
  (`WorldItem.Opacity`); placed weapons and power-ups never fade.
  The DropWeapon flag is read per animation, not per type: of the plain throw targets Konoko's `KONCOMthrow_fw_p_tgt`
  (Thrown1) and most running ones (Konoko's Thrown7 and Thrown10, the striker and ninja families' Thrown5–7 and
  Thrown10) lack it, so their victims keep the gun.
  A DropWeapon animation drops a **drawn** weapon at the tick it starts (a holstered one stays); death drops whatever
  she carries, drawn or holstered, except while a disarm of her plays (the thrower takes it at the action frame; if
  the throw is cut, it drops then).
- **R-ArmedMelee.** Armed: fire1 (left mouse) fires, punch key (F in Oni) punches, kick key kicks. Punch with a rifle
  asks for PunchRifle first, then Punch; everything else uses R-Varient with the weapon bit (Combat moves are
  admitted). Spec's controls give armed punches no key: see the amendments.
- **R-OverlayPose (milestone 4b).** Each controller has two overlay tracks, Weapon (recoil, reload, holster, draw) and
  Hit (HitOverlay). An overlay's replaced bones take its rotation; its used (not replaced) bones add its rotation
  relative to its first frame (base · first⁻¹ · frame, in the bone's frame); the pelvis position never changes. The
  weapon overlay is layered first, then the hit overlay. A recoil restarts on each shot and never replaces another
  weapon overlay; any other weapon overlay replaces a recoil. Overlays are looked up from the lookup state, else (on the
  floor) from Standing; Anything keys answer both. Judged by eye at the feel sign-off.
- **R-ThrowMerge.** When merging a TRAC chain, a throw entry (ThrowSource with a throw record) is keyed by
  `(state, type, varient, target type)`; a nearer collection hides an ancestor's throw only when the target type is
  the same. Restores Konoko's 5 disarms, red's and TCTF's. Implemented in milestone 4b (`AnimationSetEntry.ThrowTarget`):
  `konoko_generic`'s (Standing, ThrowForwardPunch, Combat) candidates are `KONCOMthrow_fw_p` (Thrown1),
  `KONPISthrow_fw_p` (Thrown11) and `KONRIFthrow_fw_p` (Thrown15), in that order.
- **R-WeaponVarient (milestone 4b).** In R-Varient's preference a shared weapon bit counts twice, so an armed fighter in
  combat mode takes the weapon's animation over the Combat one when both exist, and Combat moves where no armed one
  does (punches, kicks, throws).
- **R-DisarmHand.** For the victim lookup, Left/Right pistol and rifle bits are equivalent (a ninja's LeftPistol
  matches a RightPistol target). R-Throw's step 4 (most specific victim varient wins) then prefers the disarm.
  Implemented (milestone 4b): the target is looked up with the victim's varient and with its weapon bits mirrored;
  of one victim's throw candidates the one whose target shares the most weapon bits wins (ties: the first), so
  `KONPISthrow_fw_p` (reach 15) beats `KONCOMthrow_fw_p` (reach 12) on an armed victim.
- **R-Disarm.** A disarm throw needs an armed victim whose weapon is drawn and an unarmed (or holstered) thrower; at
  the thrower's action frame the weapon moves to the thrower's hand, keeping its magazine. A holstered weapon cannot be
  stolen ("holster before close combat to avoid being disarmed" [W]).
  Implemented (milestone 4b): a disarm is a throw whose target has a weapon varient bit; it is skipped for an armed
  thrower or a victim without a drawn weapon (the plain throw then plays). At the action frame (counted like the
  pickups': `KONPISthrow_fw_p` 97 = its 97th tick) the weapon goes to the thrower drawn; a weapon the thrower carried
  holstered drops at her hand. Measured: 31 placed classes per set have rifle disarms, all with Konoko's
  `KONRIFthrow_fw_p`/`KONRIFthrow_bk_p`; every placed class has pistol disarms.
- **R-ShotReaction.** A particle hit with a light damage type plays the class's HitOverlay (random, weight) on top of
  the current animation, with no hit stun; heavier types map to Stun, Knockdown or Blownup via `combat.md` §4.2 (exact
  mapping from the particle survey).
- **R-AIWeapon.** Moved into `GunAi` in 5b-4, unchanged; scripted AIs add the line of fire, the wild shot and the difficulty factor (ai.md §4.1). The armed sparring brain keeps distance in [MinShootingDistance/2, MaxShootingDistance or ∞], aims
  with prediction (PredictionSpeed / ProjectileSpeed) plus error from the class's AIWeaponSkill and the weapon's
  fire spread, waits Min–MaxShotDelay between trigger pulls, reloads when empty, and switches to melee inside the min
  distance or (Stun/KnockdownSwitcher) for FightTimer ticks on a stunned/knocked-down target.
  Implemented (milestone 4b, `SparringBrain`, firing mode 0 and the class's skill block for it; judged at the feel
  sign-off): beyond the maximum it closes in (sprinting 60 units further out); inside the minimum it fights hand to
  hand when one of its standing attacks reaches, else backs away; in the band it stands, faces the opponent and aims
  at its chest where it will be after the flight time (ProjectileSpeed, else PredictionSpeed, u/s; × PredictAmount),
  raised by ½ · 0.06 · ProjectileGravity · t² for falling shots; RecoilCompensation scales its recoil instead (R-Recoil).
  Each pull misses by a uniform point of a cone of BestAimingAngle + the group error across the line of fire, plus
  ±SpreadWidth/2 units sideways; the group error starts at ShotGroupError × MaxInaccuracyAngle (degrees → radians;
  so only w1 and w2 have one) and is multiplied by 1 − ShotGroupDecay after each pull; a new group starts with a new
  opponent or after any other activity. A pull starts when the weapon is Ready, she faces within 45° and the wait
  is over; automatic weapons with a shot delay ≤ 15 (w1, w2) hold the trigger for 1–3 shots, the others press it for
  one tick; then it waits MinShotDelay…MaxShotDelay ticks (at least 1). ShootingInaccuracyMultiplier scales the
  shots' Inaccurate emitter cones (`Fighter.Inaccuracy`). Empty with a spare it reloads, without one it fights hand
  to hand with the gun drawn. Switchers fight hand to hand for FightTimer ticks from the moment the opponent is
  stunned (w6) or lying down (w4). Unarmed, it picks up a weapon that is the nearest item in reach (never during a
  NoAIPickup animation: the striker and elite run slides); it does not walk to guns (GoForGunChance is not done).
  Measured: 56 classes per set are placed armed; each fires, reloads (w11_ba1: never) and is hit at 45 units.

## 8. Test oracles

- ONWC decoder vs OniSplit XML, all 12 × 2 sets: e.g. w1_tap MaxShots 10, ParticleCount 6, ReleaseDelay 4,
  PauseBefore/After 10/25, flags `0x0002C030`, recoil 0.0418879 / 0.2617994 / 5 / 0.00383972 / 0.00174533, slot 0
  `w1_tap_e01` ammo 1 delay 12 rough-justice 4, triggered-by 0, others −1; w11_ba1 flags `0x00083E0E`, 2 firing modes,
  slot 0 ammo 3 delay 150 active 120 delay-before 75, slot 2 TriggeredBy 1; w4_psm `0x00100104`, active 30.
- Laser direction within 1° of firing-mode Direction (the 10 real weapons; zero on w10, w12); shot slot matrix row 2 ·
  Direction ≥ 0.9999 (all 13 shot slots of the 12 weapons).
- Shot cadence at 60 Hz with the trigger held: w1 fires at ticks 0, 12, 24 … (10 shots in 109 ticks, then empty);
  w2 30 shots every 5 ticks; w3 every 55; w5 one shot per press; w8 2 shots per magazine.
- w1 tap released after 1 tick still fires exactly 1 shot; held for 13 ticks and released fires 2 (release delay 4).
- Reload w1 with one spare clip: magazine full at 10 + 50 = tick 60 after the key, fire possible from tick 85; spare
  count 1 → 0; reloading at 3 rounds left leaves 10, not 13.
- Grip: `KONPISidle1` frame 0 (no root motion), `right_handfist` at (−2.07, 13.16, 4.54), X axis → (0.00, 0.01,
  1.00), Y → (0.98, −0.20, 0.00), Z → (0.20, 0.98, −0.01); so the w1 muzzle (3.37, −0.02, 0.67) lies at about
  (−1.96, 13.85, 7.90) in the character frame (within 0.1).
- Placements: 16 WEAP, 143 PWRU, 348 armed CHAR in each set (per-level table §5.2); every weapon name resolves.
- Animation coverage: every armed placement's class has Stand (its hand, Standing), recoil and reload of its weapon;
  ninjabot has no armed stand. With R-ThrowMerge, `konoko_generic`'s ThrowForwardPunch/Combat from Standing has 2+
  candidates incl. `KONPISthrow_fw_p` (target Thrown11) and `KONRIFthrow_fw_p` (Thrown15); with the old rule only
  `KONCOMthrow_fw_p`.
- Disarm: Konoko vs a striker holding w1_tap, facing, 12 units: `KONPISthrow_fw_p` + `KONPISthrow_fw_p_tgt`; the
  weapon changes hands at Konoko's frame 97; victim takes 20 at its frame 80 and ends FallenBack.
- DropWeapon: `STRIKEblownup1`, `KONOKOknockdown1` have it, `KONPISthrow_fw_p_tgt` does not.

## 9. Open questions

- Where the original shows a holstered weapon (hip/back/hidden); what auto-aim does; what Recoil Factor does.
- Exact pickup radius and Mid-height threshold (hard-coded in the engine [W]).
- Whether a reload overlay may play while running (only scram's starts from Anything).
- How fire2/fire3 behave on single-mode weapons (kick? nothing?) and whether the unarmed left/right mouse are
  fire1/fire2 mapped to punch/kick (the key config binds the mouse only to fire1–3).
- Damage-type → reaction mapping (particle survey).

Scripts (outside the repo, scratchpad of the survey session): ONWC binary and XML dumps, TRAM/TRAC caches, OBJC
decoding of every level, class coverage, and a C# pose probe over a copy of `OniNextgen.Formats`.

## 10. Rules added while implementing (milestone 4b)

The weapon rules as built (`src/OniNextgen.Simulation/Weapon.cs`, `Fighter.cs`, `Items.cs`, `Throws.cs`,
`SparringBrain.cs`, `RangeCheck.cs`; `game/src/PlayInput.cs`, `WeaponHud.cs`). §7 holds the rules the data needs; these
are the choices running them made necessary, tagged **[R]** like the others. The particle side is particles.md §12.

- **Controls [R].** Left mouse fires while a weapon is drawn and punches otherwise; right mouse kicks; F punches (armed
  or not; with a rifle PunchRifle first, R-ArmedMelee); **middle mouse fires the secondary mode** (only `w11_ba1` has
  one; Oni binds fire2 to a mouse button, the spec gave it no key); R reloads; Q picks up the item in reach, else
  holsters or draws; E drops; F5 respawns in Play (in the free viewer it still toggles labels); G spawns a partner.
- **Weapon rack [R] (testing aid, after the M4b feel test).** B in Play (`--armory` once at the start) lays every real
  weapon (`Armory.RealWeapons`: w1–w9 and w11; not w10_sni or w12_ba2) in a row across Konoko's facing, 30 units ahead,
  17.5 apart, w1 on her left, each full, with two spare clips or cells (by `UsesCells`) 6 units beyond it; everything
  starts 8 units above her feet and falls to the floor below it, and never fades. B again first takes away what is left
  of the previous row (`WeaponRack`).
- **Auto-reload (R-Reload, made concrete; milestone 4b, superseded for the player by R-ManualReload).** In the
  shooting phase a dry pull (a press on an empty magazine) **or the trigger held while the magazine is empty** starts a
  reload when she has a spare, under the same conditions as R (drawn, on the floor, not holstering, picking up, thrown
  or lying). Without it a held burst ended at `0/10 +1 clips` until the trigger was pressed again — which, as the
  playtest-2 survey below found, is what the original did for the player. AI holders keep this rule (`ReloadRule.Ai`).
- **What the original did with an empty magazine [L] (playtest 2 survey).** The shot that spends the last round does
  nothing special. On the next trigger tick that finds the magazine empty the trigger is released and:
  - **AI characters** (not playing a film) always try to reload, held trigger or not; with no spare left the empty
    sound plays and the AI's "ran out of ammo" script flag is raised.
  - **The player**, on a **new press** (a single trigger pull), tries to reload: with a spare the reload starts (no
    click); without one the weapon clicks. With the trigger **held** (an automatic weapon's autofire or a held
    single-shot weapon) it never reloads ("you can't reload by holding the trigger down"); it only clicks — for
    automatic weapons the click is re-armed by the primary shot's chamber time, so it repeats at the fire rate.
  - R reloads at any time the magazine is not full, a spare is carried and she is not in an attack or hit reaction,
    a reload, or a shot's chamber time (the rest of the magazine is wasted, R-Reload).
  - The click is ONWC `EmptyWeaponSound`: `weapon_empty` on `w1_tap` and `w2_sap` only (both sets); every other weapon
    is silent when empty.
  So **the original auto-reloaded the player only on a fresh trigger press on an empty magazine**, never at the moment
  the magazine ran dry and never on a held trigger; AIs reloaded whenever they tried to fire empty.
- **R-ManualReload [R] (remaster, playtest 2).** Original: a press on an empty magazine reloads when a spare is
  carried (above). Remaster: **the player reloads with R only**, so a spare clip is never spent behind her back; a
  press on the empty magazine, or the held trigger reaching it, clicks (`EmptyWeaponSound`, once per press and once
  when a held trigger runs dry; silent for weapons without one). The setting `AutoReload` (`settings.cfg` `[play]`
  `auto_reload`, default false) restores the original for the player (`ReloadRule.Original`: a press reloads, else
  clicks; holding only clicks once). AI holders keep `ReloadRule.Ai` (press or held trigger reloads, no click). The
  HUD's ammo number pulses red with an "R" after the spares while the magazine is empty and a spare could reload it
  (R-AmmoNumber). Code: `ReloadRule`/`Reloads` (src/OniNextgen.Simulation/ReloadRule.cs), `Fighter.ReloadRule` (set
  for the level's player by `LevelWorldOptions.AutoReload`). Cost if wrong: one setting flip.
- **R-WeaponVarient.** In R-Varient's preference a shared weapon bit counts twice: RightPistol | Combat takes
  `KONPISidle1` over `KONCOMidle1`, and Combat animations play only where no armed one exists. Aiming screens use the
  same preference.
- **Aiming screens by aiming type.** A TRAS answers base animations whose aiming type (TRAM 0x164) equals its type,
  else the Anything screen; it is applied relative to its centre frame (pose · centre⁻¹ · aimed, bilinear between grid
  frames). Measured barrels follow the aim: pistol stand 54°/110° for 45°/90°, rifle 44°/84°, pitch ±60°.
- **R-AimPoint as built.** The mouse's aim ray (the orbit camera's centre ray, without R-BarrelFraming's turn) meets
  the level or a fighter's bone spheres (else 5000 units out); the fighter faces the camera (combat stance) and the
  aiming screen bends her toward the point; the player's shots leave along the barrel (`Weapon.Barrel`). Measured
  barrel-to-aim-point angles (w1, level 1): steady stand 4.5–5°, crouch 3.5°, moving 6–11°, recoil overlay ~14°, kicks
  and punches 20–45° (a punch with w2: 40–90°); konoko_generic standing, aim 40 units ahead: barrel off by 4–8° yaw (to
  her right) and 1.4–6° low by weapon. A scripted range run (range-check) aims like a player watching the crosshair: each
  tick it also turns the camera by 0.3 of the barrel's yaw/pitch error to the partner's chest (pulling R-Recoil's kick
  down too); the playthrough's `shoot glass` does the same and pulls the trigger only once the barrel is within 2° of
  the pane (before, its first shot left while she was still turning and the level-1 range ran out of rounds).
  Checked per weapon (one shot at a standing konoko 40 units ahead, aim brought onto his chest by the barrel's error):
  the barrel shot hurts him as much as the old turned shot with all ten weapons (w9_scr 81 vs 70, the others equal).
  In range-check w9's partner damage fell from 384 to 14 for another reason: both sides fire w9 at once and the two
  slow screaming-cannon balls meet mid-way (both fighters are hit from tick 215 in both builds); where the burst
  lands depends on the exact paths, so it is not an aim measure. Before playtest 4 every shot turned to the aim point within 45° of the
  barrel, so a kick swung the gun while the shots and the laser stayed on the screen-centre crosshair.
- **R-LaserSight [R] (playtest 4).** The laser is the barrel ray, every frame: from the barrel slot's position (the
  muzzle) along its +Y, recoil included (`Weapon.Barrel` on the drawn gun's rendered grip, i.e. the simulated grip
  interpolated between ticks; on a tick it is the ray that tick's shot leaves on), to the first hit, at most
  `LaserMaxLength`. No bend toward the aim point (an earlier 8°/16° bend is gone). The data's laser origin and
  direction (within 1° of the barrel, §1) are not used: the laser must be exactly the shots' line.
- **R-Crosshair [R] (playtest 4, as in the original §6.1).** While a weapon is drawn the crosshair is drawn where the
  barrel ray first meets the level or a character, projected with the view (hidden when that point is behind the
  camera); Locked while that is a character; ScaleCrosshair by the camera's distance to it. No weapon: no crosshair.
- **R-OurSight [R, ours] (playtest 4, the user's decision: "SBG has no weapon sight").** The data names no crosshair
  texture for five of the ten carried weapons, in both sets: `w4_psm`, `w5_sbg`, `w6_vdg`, `w9_scr`, `w11_ba1`
  (`Normal` and `Locked` link 0; the other five name `target_*`) [D], so as far as the data goes the original shows
  none for them. They draw our own reticle at the R-Crosshair point (`WeaponHud.OurSight`: a ring, four ticks and a dot
  made at run time, no data art; the menus' accent colour, Danger while on a character, scaled with the distance as
  ScaleCrosshair). Only `w5_sbg` has a ProjectileGravity in firing mode 0: its ball drops 24 units in 100 (measured),
  so its sight marks where the ball first lands (`CombatWorld.AimArc`: the speed and gravity the AI's lead uses, 5-tick
  chords), not the barrel ray. It bounces on from there, and R-BarrelFraming still frames the straight ray.
- **R-BarrelFraming [R] (playtest 4).** The view turns a little so the barrel's hit point tends to the screen centre:
  the wanted turn is the yaw/pitch from the mouse's aim direction to that point, taken fully within 10°, let go
  linearly to 0 at 15° (`BarrelFraming.FullWithin`, `ReleaseAt`). The applied turn follows it through two exponential
  stages at 3/s each (playtest 5: one stage at 6/s darted about): it starts gently a moment late, peaks near 1.1 × the
  step per second and settles in ~2 s, and a run's ±5° barrel sway moves the view under a degree. A melee move, a reload
  or a barrel past 15° holds the wanted turn for 1 s (`HoldSeconds`), so a kick leaves the camera still; after that, and
  at death or with no gun drawn, it goes back to 0 at the same pace; a reset, respawn or cutscene camera clears it. Only the rendered view turns: the orbit's yaw/pitch and the
  mouse's aim ray (her aim) never include it, so the barrel cannot chase its own framing (no feedback; the turn is
  bounded by 15°). Steady aiming (4–5° off) thus shows the crosshair at the centre; a kick moves the crosshair, not
  the camera. R-Recoil's aim kick moves the orbit pitch, i.e. the aim, and the framing simply follows the barrel.
  Setting `[controls] barrel_camera` (on by default, no menu entry yet); off, the view stays on the mouse's aim and
  only the crosshair moves. Code: `BarrelFraming` (game/src/Controls/Model), `PlayCamera.Steer`.
- **Recoil by weapon (R-Recoil, playtest 4).** Only w1 and w2 recoil, both with RecoilAffectsAiming (both data
  sets; every other weapon has Base = Max = 0). w1_tap: +2.4° per shot (Base 0.0419), r ≤ 15° (Max 0.2618), returning
  0.22°/tick (0.10°/tick while firing): a shot's own r is gone in ~11 ticks (24 while firing), so in the player's
  hands each press raises the aim 2.4° for good, ~24° over a 10-round magazine unless the mouse pulls down; the 15° cap
  only binds when r has not come back. w2_sap: +0.6° per shot (Base 0.0105), r ≤ 2° (Max 0.0349), returning
  1.05°/tick (firing or not), so r is back to 0 before the next shot (5 ticks): each shot raises the aim 0.6° for good,
  7.2°/s held, ~18° over a 30-round magazine. Factor (w1 5, w2 2.5, others 1.05) is unused. AIs: Base × (1 −
  RecoilCompensation), pitching only their shots.
- **R-ShoulderCam [R] (after the M4b feel test).** With the camera straight behind her the centre ray (the crosshair)
  ran through her head and hid the target. While she has a weapon drawn (not holstered, not unarmed, alive) the play
  camera blends, eased over 0.25 s and independent of the frame rate, to an over-the-shoulder framing (like Genshin
  Impact's aiming mode): 0.6 m to the camera's right of the pivot and 2.0 m behind that point (or the user's zoom when
  closer); the pivot stays at 1.45 m × body scale above her feet, already her shoulder height (Konoko is 1.71 m), so
  she stands left of the screen centre and the crosshair is clear of her body. It blends back on holster, drop,
  death; a respawn or a reset starts from the plain orbit. Collision: the sphere is swept sideways from the pivot to
  the shoulder point first, then backward from the free shoulder point. A wall on the right limits the offset (`Margin`
  short of where the sphere touches it); the applied offset moves in toward that limit at 0.6 m per 0.05 s
  (`SideShrinkSeconds`) rather than in one frame, but never lags more than `SideSlack` (0.15 m, less than the sphere's
  radius less the margin) beyond it, so the camera never enters the wall: only a wall appearing that close within one
  frame clamps it at once. When the wall ends it grows back no faster than the aim blend (status line: `side`).
  Mouse look stays direct. A scripted range or duel turns the camera so the centre ray, not the pivot's line, crosses
  its partner (`PlayCamera.YawToward`: asin(offset / distance) to the left). Seen (w1 at a standing partner, level 1):
  the laser now ends at the crosshair ring on him (before: on his thighs). `game/src/PlayCamera.cs`.
- **Grip pose.** The weapon sits in the weapon-hand fist of the pose without the transition blend (animation frame,
  weapon and hit overlays, aiming screen), so muzzles and drawn guns agree except during blends (≤ 8 ticks).
- **R-OverlayPose.** Replaced bones take the overlay's rotation; used-but-not-replaced bones add the overlay's rotation
  relative to its first frame. Two tracks: Weapon (recoil, reload, holster, draw) and Hit; a recoil restarts each shot
  and never replaces a reload. A Normal (or Pickup) shot starts the Hit overlay only on a victim who is neither fallen nor
  airborne: such a victim takes the damage and knockback without it (`Fighter.ShotReaction`).
- **Holster and draw.** Played as an overlay when the class has one, else as a full-body animation when the current one
  may be replaced (the striker family: `STRPISholster`, `STRRIFholster`, `STR*draw_*` have no Overlay flag), else at
  once; the weapon moves at the action frame. **Holstered weapons are not drawn** by default (the user's choice);
  `[video] show_holstered_weapons = true` draws them as R-HolsterView says (demo D6, `WeaponView`): the pistol on the
  pelvis at the right hip, barrel down, the rifle on the chest diagonally across the back; offsets by eye on Konoko.
- **Pickups.** Handle point within 8 units horizontally and from 4 below to 14 above the feet (Mid from 6); landed items
  only; fighters served in id order, so two reaching one weapon on one tick: the lower id gets it.
- **R-Drop as built.** DropWeapon is per animation (Konoko's `KONCOMthrow_fw_p_tgt` and most running-throw targets lack
  it); a DropWeapon animation drops only a drawn weapon, on the tick it starts; death drops drawn or holstered, except
  while a disarm of her plays. Seen in Play: a running punch (`KnockdownBody`) or a sweep (`KnockdownFoot`) knocks an
  armed striker down and his pistol falls beside him; a thrower carrying a holstered weapon drops it at her feet when she
  takes the victim's (`KONPISthrow_fw_p`, the weapon changes hands with its magazine).
- **Range checks [R].** `scripts/range-check.sh`: Konoko starts one shot short of full (a weapon that cannot reload
  starts full), the partners (500 health) hold their fire until she has reloaded and fired, then fight with the same
  weapon. Why: with partners firing from their first tick the disabling weapons kept her from the fire–reload cycle (a
  w8_mbo knockdown before her first shot, three w4_psm streams stunning her, reaction hits cancelling reloads, R-ReloadCancel),
  and her own w5_sbg ball exploding at a partner 40 units away blew her up (fragments' blast radius 40, not
  self-immune) so she dropped the gun. Those are correct rules, so the check orders the script instead. Since
  R-ManualReload (playtest 2) the scripted pulls after her magazine runs dry are dry pulls: the explicit `reload:1t` at
  the start is her only reload, so w1_tap and w2_sap count 1 reload instead of 2 and w2_sap 30 shots instead of 45;
  the pass rule (at least one reload) never relied on the automatic one. The windowed frame-rate gate is sustained, not instantaneous: Godot's frame
  rate is a one-second average, so a single stall reads low for dozens of frames. A run fails when the reading stays
  below 60 for `RangeCheck.SustainedFrames` = 120 consecutive frames while 200+ particles live (the lowest reading is
  still reported), or when the average over the `--settle` frames at the end is below 60.
