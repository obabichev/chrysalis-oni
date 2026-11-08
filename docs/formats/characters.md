# Characters: classes (ONCC), textures (TRMA), placements (BINA → OBJC → CHAR)

Offsets count from the instance start, including the 8-byte instance header (for `.raw` data: from the start of the
block, see each section). Sources: the oni2.net wiki (OBD:ONCC, OBD:TRMA, OBD:BINA/OBJC, OBD:BINA/OBJC/CHAR,
XML:BINA/OBJC/CHAR), OniSplit XML exports and our own hex dumps, written in our own words. Verified against AE
`level0_Final` (all 124 ONCC/TRMA), vanilla `level1`–`level19` (all 566 ONCC, 607 TRMA) and every `CHAR` object of
both data sets (1,948) against OniSplit's XML (2026-10-12).

## Where the data lives
| | AE | vanilla |
|---|---|---|
| ONCC, TRMA, TRBS | `level0_Final` only (124 classes); level files hold placeholders | **level files** (each level has its own copy of the classes it needs, 29–54 per level); `level0_Final` has no ONCC/TRMA/TRBS |
| TRAC | `level0` (23) | partly level files, partly `level0` (6: konoko/konokolev1/konokocore/striker/strikercore/comguy) |
| TRSC, ONCV | `level0` | `level0` (via placeholders from the level ONCC) |
| `CHAR` placements | level files (`BINACJBOCharacter`) | same; byte-identical to AE except levels 8 and 18 (below) |

So "every character class" means 124 instances in AE but 566 per-level copies in vanilla.

## ONCC: character class (3,232 bytes)
Size is 0xCA0 everywhere except AE `ninjabot` and `striker_dream_lab` (0xC98, no tail padding). The last real field
ends at 0xC98; 0xC98–0xC9F is padding (`0xDEAD` in vanilla, zero in AE). Decode only the rows marked **now**; keep
the rest as raw bytes.

### Section map (raw for milestone 2)
| Range | Contents |
|---|---|
| 0x008–0x027 | jump / gravity / falling physics |
| 0x028–0x043 | blob shadow: link TXMP texture (vanilla: placeholder → level0), heights, sizes, alphas ("Shadow" below) |
| 0x044–0x063 | unused jump/cover/autofreeze settings |
| 0x064–0x07B | hypo regeneration (int16 at 0x064: the pause in ticks after each point a hypo heals below the maximum; 6 in every class of both sets [D]), LOD distances (squared) |
| 0x07C–0x127 | hurt/death sound settings and names |
| 0x128–0x433 | AI: options, aim prediction, 13 weapon-skill blocks of 24 bytes (0x15C–0x293), behaviour chances, vision, memory/alert timers, hearing |
| 0x434–0x43F | links ONCV, ONCP, ONIA (below) |
| 0x440–0xBF3 | impact modifier name (char[16] at 0x444) and 15 impact entries (128-byte name + 2 bytes runtime) |
| 0xBF4–0xC3B | death particle name (char[64]; `mad_bomber` `mad_e01`, else empty; R-DeathParticle), runtime pointers |
| 0xC3C–0xC97 | body, timers, health, size, damage factors, animation links, flags (table below) |

### Shadow
OniSplit's `ShadowConstants`; the same values in all 124 AE classes and all 595 vanilla copies [M].

| Offset | Type | Field | Value |
|---|---|---|---|
| 0x028 | link | Texture | `TXMPshadow1` (32 × 32 BGRA4444, black, a soft round alpha blob, no wrap) |
| 0x02C / 0x030 | float ×2 | MaxHeight, FadeHeight (units) | 12, 8 |
| 0x034 / 0x038 / 0x03C | float ×3 | SizeMax, SizeFade, SizeMin (units) | 6, 4.5, 3 |
| 0x040 / 0x042 | int16 ×2 | AlphaMax, AlphaFade (0–255) | 48, 48 |

**As built (inferred from the field names; no document or script describes the rule):** a textured blob on the floor under the
feet. From the floor to FadeHeight the size goes SizeMax → SizeFade and the alpha AlphaMax → AlphaFade; from FadeHeight
to MaxHeight the size goes on to SizeMin and the alpha to 0; from MaxHeight up there is none
(`CharacterShadow`). The size is taken as half the quad's side (a 12-unit blob at the feet; a whole side would hide it under
her stance); the alpha is a display-space blend (the floor loses about 18 %, so the shadow is faint on dark floors: the
data's strength). Height is 0 while the character stands on a floor, else a downward ray from the feet.

Drawn as a Godot decal (`FighterShadow`) on the level's meshes and objects only (render layer 2), never on characters
or items, within 3 units above and below the floor point, faded on faces steeper than about 66° (walls, stair risers). The
level's meshes carry flat normals for that alone. It follows the body: gone when the body is hidden (the camera inside
her) or removed, fading with the phase cloak (`PowerEffects.BodySeen`), off by `chr_shadow name 0` (level 18's
`ZomShin`; the view reads the flag, it is not in the state hash).

### Fields
| Offset | Type | Meaning | |
|---|---|---|---|
| 0x128 | uint32 | AI flags: 0x1 NoStartleAnim, 0x2 EnableMeleeFireDodge, 0x4 ShootDodge, 0x8 RunAwayDodge, 0x10 NotUsed (OniSplit's names; AE level0: 0xA ×51, 0x0 ×15, 0x2 ×15, 0x16 ×14, 0x17 ×10, 0x1B ×9, 0x1A ×6, 0x7, 0x10, 0xB, 0x6 ×1) | **5b** |
| 0x12C | float | AI rotation speed | **5b** |
| 0x130 / 0x132 | uint16 ×2 | dazed min / max frames (AI wait before getting up) | M4 |
| 0x134 / 0x138 / 0x13C | int32, float ×2 | dodge react frames, dodge time scale, dodge weight scale | **5b** |
| 0x140 | float ×3, int32 ×4 | AI targeting (OniSplit `AITargeting`): StartleMissAngle 0x140, StartleMissDistance 0x144, PredictAmount 0x148, PredictPositionDelayFrames 0x14C (0 in every class), PredictDelayFrames 0x150, PredictVelocityFrames 0x154, PredictTrendFrames 0x158 (Konoko 0.5, 25, 1, 0, 5, 15, 60) | **4b** |
| 0x15C | 13 × 24 B | `AIWeaponSkill` blocks indexed by an ONWC firing mode's SkillIndex (0 unused, 1 = w1 … 12 = w12): float RecoilCompensation, BestAimingAngle, ShotGroupError, ShotGroupDecay, ShootingInaccuracyMultiplier, uint16 MinShotDelay, MaxShotDelay | **4b** |
| 0x294 | int32 ×6 | DeadMakeSureDelay, InvestigateBodyDelay, LostContactDelay (ticks), DeadTauntChance, GoForGunChance, RunPickupChance (percent); striker_easy_1 90, 240, 180, 40, 30, 40 | **5b** |
| 0x2AC / 0x2AE | int16 ×2 | the class's default CMBT and MELE ids (what the editor fills into a new placement; ai.md §1) | **5b** |
| 0x2B0 | uint8 ×10, 2 B pad | vocalisation chances in percent: Taunt, Alert, Startle, CheckBody, Pursue, Cower (OniSplit "Cover"), SuperPunch, SuperKick, Super3, Super4 | **5b** |
| 0x2BC | char[32] ×10 | vocalisation ambient sound names in the same order ("" = none; sound.md §7) | **5b** |
| 0x3FC | float ×7 | vision: CentralDistance, PeripheralDistance, then the cosines VerticalRange, CentralRange, CentralMax, PeripheralRange, PeripheralMax (ai.md §1.2) | **5b** |
| 0x418 | int32 ×3 | contact memory: definite → strong → weak → forgotten after 180 / 900 / 3600 ticks (OniSplit HostileThreat…Timer) | **5b** |
| 0x424 | int32 ×3 | alert decay: high → medium → low → lull after 3600 / 18000 / 36000 ticks (OniSplit FriendlyThreat…Timer, misleadingly named) | **5b** |
| 0x430 | float | hearing acuity (OniSplit EarshotRadius): multiplies every AI noise's radius; 1 in every class | **5b** |
| 0x434 | link | ONCV variant (always set; vanilla: placeholder → level0) | raw |
| 0x438 | link | ONCP particles (unnamed, local; "Melee effects") | **D6a** |
| 0x43C | link | ONIA named impacts (unnamed; null in 36 AE / 211 vanilla classes; "Melee effects") | **D6a** |
| 0xC3C | link | **TRBS** body set (always local, never null) | **now** |
| 0xC40 | link | **TRMA** body textures (always local, never null) | **now** |
| 0xC44 | link | CBPM body materials (unnamed; below) | **4b** |
| 0xC48 | link | CBPI body-part impacts (unnamed; "Melee effects") | **D6a** |
| 0xC4C | uint32 | fight-mode timer (frames, e.g. 300) | raw |
| 0xC50 | uint32 | idle animation 1 delay (frames, e.g. 30000) | raw |
| 0xC54 | uint32 | idle animation 2 delay | raw |
| 0xC58 | uint32 | base health (Konoko 200) | raw |
| 0xC5C | uint32 | feet bits (OniSplit: `LeftFoot RightFoot`) | raw |
| 0xC60 | float | **min body size factor** | **now** |
| 0xC64 | float | **max body size factor** | **now** |
| 0xC68 | float[7] | damage-type factors: resistance to a particle's stun and knockback by damage type 0–6 (Konoko 0, 0, 0.5, 0.25, 0, 0, 0) | **4b** |
| 0xC84 | float | boss shield protect amount (0.5; `muro_generic` 0.75, `mutantmuro` 0.85; hud.md §8 R-BossShield) | **now** |
| 0xC88 | link | **TRAC** animation collection | **now** |
| 0xC8C | link | TRSC aiming screens (see below) | **now** (link only) |
| 0xC90 | uint16 | AI rate of fire | raw |
| 0xC92 | uint16 | death delete delay (frames; `mad_bomber` 190, else 0; scripted-characters.md R-DeathParticle) | **now** |
| 0xC94 | uint8 | weapon hand: 1 = left (only the `ninja*`, `super_ninja` and `ninjabot` classes), 0 = right | **4b** |
| 0xC95 | uint8 | has Daodan powers (Konoko's classes, `muro_generic`; R-Daodan) | **now** |
| 0xC96 | uint8 | has supershield (`mutantmuro` only; R-BossShield) | **now** |
| 0xC97 | uint8 | can't-touch-this (knockdown resistance) | raw |

The AI block (0x128–0x433) was verified field by field against OniSplit's `AIConstants` of all 124 AE and 566
vanilla classes (2026-10-23, `OniSplitCharacterTests.Ai_block_matches_OniSplit_xml`). Levels 1–4 place 51 classes;
all share the vision distances, cones and timers of striker_easy_1 except TCTF_lite_1 and the 11 civilians
(`generic_male_*`, `generic_female_*`), which see 250 units centrally with a 55°/75° central cone (AE = vanilla).

Body size factors (AE): 109 classes 0.95–1.05, 12 exactly 1 (Konoko outfits, Griffin, Muro, Shinatama), and three
outliers that must be honoured to look right: `mutantmuro` 1.75/1.74, `SH_dream_lab` 7.0, `striker_dream_lab` 0.5.

Link resolution (AE): every ONCC link is local. Vanilla: TRBS/TRMA/ONCP/CBPM/CBPI are local; ONCV, shadow TXMP and
most TRSC are placeholders into level0; TRAC is local (321) or a level0 placeholder (244). **One TRAC placeholder
resolves nowhere:** vanilla level 18 `ONCCsniper_generic` → `TRACTanker_animations` (AE has it in level0).

### Idle animation (not in ONCC)
ONCC has no "idle animation" field; the idle pose comes from the TRAC lookup. In the merged collection (child first,
then parents), take the animation whose lookup has type `Stand`, from-state `Standing`, to-state `Standing` and no
variant (OniSplit `<Varient />`; TRAM field details are in `animations.md`). Several can match (`TRAMKONOKOidle1`
and `idle2`, `TRAMSTRIKEidle1`…`5`): the game picks by weight; we take the first match for determinism. Matches with a
variant (`Combat`, `RightPistol`, `Panic`…) are the armed/alert stands. Type `Idle` (e.g. `KONOKOidle_spec3`) is the
fidget played after the idle timers, not the stand. Result for all 124 AE classes (from OniSplit XML): COMGUYidle1 54,
KONOKOidle1 33, STRIKEidle1 22, NINJAidle1 10, TANKERidle1 4, SHINZOMidle1 1; none without a match.

Our loader (`CharacterLoader`, milestone 2) applies this rule to the merged set (`AnimationSet.FindIdle`). A class whose
collection does not resolve (vanilla level 18 `sniper_generic` → `TRACTanker_animations`) has an empty set and no idle;
it is shown in its rest pose and the name is counted as unresolved. `CharacterCatalog` lists each class name once, from
the first file that has it (level0, then levels in order): 124 classes in AE, 123 distinct names among vanilla's 566
per-level copies. The body size scale is the midpoint of 0xC60..0xC64 and applies uniformly to the whole character,
root motion included.

**Open question for milestone 3: grounding a body that differs from its animation set.** Shinatama's body
(`TRBSSH_body_high`) plays Konoko's animations (`KONOKOidle1`). Their height track places the pelvis for Konoko's longer
legs, so `SH_generic` floats 0.23 m at scale 1 and `SH_dream_lab` 1.61 m at scale 7 (exactly 7×). Body-size scaling and
pose composition are not at fault: classes whose body matches their animations stand within 1.2 cm of the floor at
scales 0.5, 1 and 1.745. Five placements per data set are affected (`SH_generic`: level 10 once, level 13 four times).
How the original engine grounds such characters (foot-contact grounding, a per-class height correction, or neither) is
not known and is left to milestone 3.

**Expected-missing names** (the real-data tests accept exactly these as unresolved, `ExpectedMissing`): vanilla level 18
`TRACTanker_animations` (only `ONCCsniper_generic`) and the two `striker_easy_1` placements (spec §8.2), plus nine TRAM
placeholders that character collections list but no file contains, in both data sets: `TRAMKONPISrecoil_stand`,
`TRAMKONCOMpunch_low_thw_tgt`, `TRAMKONCOMcrouch_block1`, `TRAMKONCOMthrow_rev`, `TRAMKONRIFturn_right`,
`TRAMKONOKOlev18_ZomStand`, `TRAMKONOKOcorner_hide`, `TRAMKONPIScorner_hide`, `TRAMNINRIFturn_right` (OniSplit's DAE
export logs the same "Cannot find instance" names). They are skipped when collections are merged.

### CBPM: body-part materials
19 `Mtrl` links at 0x08, one per bone in `Bone` order (pelvis first). Unnamed and local in both sets; in vanilla
level files the links are placeholders (`MtrlCloth` …) into level0, so the material is the linked name without its
`Mtrl` prefix. Konoko: Cloth on pelvis, thighs, mid, right arm, wrists and fists; Armor on calves, feet, chest,
shoulders and left arm; Flesh on neck and head. Every class has one; a missing link would read as `Default`. Checked against OniSplit's inline `<CBPM>` for
all 124 AE and 566 vanilla classes (`OniSplitCharacterTests.Armed_fields_match_OniSplit_xml`).

### TRSC: aiming-screen collection (96 bytes) and ONCV/ONCP
- **TRSC:** uint16 count at 0x1E, links to TRAS from 0x20 (11–14 entries). TRAS are aiming overlays for weapons:
  not needed until milestone 4. Keep the link only.
- **ONCV** (instance data ends at 0x4C; measured over both sets' level0): 0x08 link parent ONCV, 0x0C char[32] the
  variant's own name (OniSplit `CharacterClass`, e.g. `striker_easy`), 0x2C char[32] the name of its upgrade variant
  (OniSplit `CharacterClassHard`, e.g. `striker_med`; "" none; matched against the other variants' 0x0C names, case
  ignored: `TCTF_Swat` is `ONCVtctf_swat`). Besides the sound-animation chain (sound.md), used for the `CHAR` flags
  `RandomCostume` (a random class of the same variant) and `UpgradeDifficulty` (on Hard, a class of the upgrade
  variant): ai.md §1.3 (R-Class).
- **ONCP** (particles): see "Melee effects" below.

### Melee effects: ONCP particles, ONIA named impacts, CBPI body-part impacts (demo D6a) [D]
Three unnamed local instances linked from the ONCC (0x438 ONCP, 0x43C ONIA, 0xC48 CBPI; null ONIA in 36 AE / 211
vanilla classes). Layouts measured against OniSplit's inline XML; read by `Oncp`, `Onia`, `Cbpi` (`Impacts.cs`).

| Instance | Layout | Konoko (`konoko_generic`) |
|---|---|---|
| **ONCP** | int32 count at 0x1C; entries of 0x58 bytes from 0x20: char[16] name, char[64] particle class, uint16 body part at +0x50 (0xFFFF none, 0x8000 `KillImpact`, else a bone index), 6 bytes run-time | `acid` env_splash_e01a, `dust` h2h_dust_e01, `trail` h2h_trail_e01, `snap` h2h_snap_e01 (KillImpact), `thud` h2h_thud_e01, `contrail` h2h_kontrail_e01, `glow` h2h_konglow_e01, `daodan`/`daodan2` h2h_powerup_e01/e01a, `super_glow` superglow_e01 (Pelvis), `super_l_hand`/`super_r_hand` super_e01 (fists), `death` death_e01 |
| **ONIA** | int32 count at 0x1C; entries of 0xA4 bytes from 0x20: char[16] name, char[128] impact type (no `Impt`), char[16] modifier, int16 run-time (−1), 2 pad | `konflash1` → Kon_Super_Punch Heavy, `konflash2` → Kon_Super_Kick Heavy |
| **CBPI** | 3 × 19 `Impt` links from 0x08 (hit, blocked, killed; bone order), 20 bytes padding (0x100 total) | per bone: pelvis, legs and mid `Kick_*`; chest, arms, wrists and fists `Punch_*`; neck, head and shoulders `Head_*` (×`_Hit`, `_Blocked`, `_Killed`) |

How they are used (R-MeleeImpact, R-AnimParticles; combat.md §11):
- A TRAM's impact name (0x140, e.g. `konflash1`; 49 AE animations name one, case varies: `Eliflash1`) is a key
  into the **attacker's** ONIA, not a particle class. The impact types live in the impact-effect table (particles.md
  §7): `Kon_Super_Punch` (parent `Punch_Hit`) → `h2h_konflash_e01` on Character; `Punch_Hit`/`Kick_Hit`/`Head_Hit` →
  `h2h_flash_e01`; `*_Blocked` → `h2h_block_e01` + sound `blocks` (on `Super_Shield`: `h2h_supshi_e01` + `ap_hit_shld`);
  `*_Killed` and `Self_Damage_Killed` → `h2h_ko_e01` (`Kick_Killed` Heavy: sound `killkick`); `Self_Damage` → `h2h_flash_e01`
  (no sound; a throw's damage that does not kill). `h2h_flash_e01` shows the victim's health by colour (combat.md R-HealthFlash). Sounds come from the parent
  impacts' Projectile entries by the **victim's** body-part material (CBPM): `Punch` on Character `punch_hvy`, on Flesh
  (head, neck) `face_lite/med/hvy` by modifier; `Kick` and `Head` on Character `bdy_lite/med/hvy`. `Melee` on Character
  carries the AI noise (Damage component, 150) and the `h2h_flash_e01` fallback.
- A TRAM's particle list (animations.md) names ONCP entries by name and gives the bone: 177 AE TRAMs; names `dust` 282,
  `contrail` 90, `trail` 83, `glow` 74, `snap` 32, `thud` 11, `rocket` 6, `barabwave` 5, `teleport` 2, and one each of
  `thunderbolt`, `powerup`, `murowave`, `fireball`, `death`, `daodan`, `daodan2`, `blanka`, `acid`. The trail and glow
  emitters switch on with their Start event and off with Stop (`h2h_kontrail_e01`: EmitActivate/EmitDeactivate).
- ONCP entries with a body part (the Daodan glows, `snap` on a killing impact) are attached by the engine itself, not
  by animations: Daodan mode attaches the glows (hud.md §8 R-Daodan); the attacker's `snap` plays at the contact of a killing melee hit (its Start event emits it; where it goes is inferred).
- Classes whose ONCP names a class that exists nowhere (AE: `h2h_comglow_e01`, `h2h_gri*`, `h2h_tcl*`, `h2h_thu*`)
  attach nothing (R-MissingClass).

## TRMA: body textures (128 bytes)
| Offset | Type | Meaning |
|---|---|---|
| 0x08 | 22 B | padding (zero in AE, `0xDEAD` in vanilla) |
| 0x1E | uint16 | count, always 19 |
| 0x20 | link[19] | TXMP per body part, index = body part index |
| 0x6C | 20 B | padding |

All 2,356 AE and 10,754 vanilla entries are local, non-null TXMP links. The index order is the standard 19-part
order (same as TRBS/TRCM, see `bodies.md`): 0 pelvis, 1–3 left thigh/calf/foot, 4–6 right thigh/calf/foot, 7 mid
(stomach), 8 chest, 9 neck, 10 head, 11–14 left shoulder/bicep/wrist/hand, 15–18 right shoulder/bicep/wrist/hand.
Left/right is confirmed by sided texture names: `mutantmuro` has `mutabicL`, `mutawristL`, `mutahook` at 12–14 and
`mutabicR`, `mutawristR` at 16–17; `TCTFswat` `TCshoulderL` at 11, `TCshoulderR` at 15; `sniper` `SN_L_bicep` at 12,
`SN_R_bicep` at 16. Most classes reuse one texture for both sides.

## BINA: binary data wrapper (32 bytes)
| Offset | Type | Meaning |
|---|---|---|
| 0x08 | int32 | data size in `.raw` |
| 0x0C | uint32 | data offset in `.raw` (PC data; Mac would use `.sep`) |
| 0x10 | 16 B | padding (zero in AE, `0xDEAD` in vanilla) |

The data's first 4 bytes are a tag that, read as a little-endian uint32 and printed big-endian like instance tags,
gives the type: `OBJC` (bytes `43 4A 42 4F`), `ONIE`, `PAR3`, `SABD`, `TMBD`. The instance name repeats it reversed
(`BINACJBOCharacter`). Each level file has 11–14 `OBJC` BINAs, one per object type present (`BINACJBOCharacter`, `…Door`,
`…Furniture`, `…Trigger Volume`…); level0 has only `BINACJBOCombat` and `BINACJBOMelee Profile`.

## OBJC object list (in `.raw`, offsets from the block start)
| Offset | Type | Meaning |
|---|---|---|
| 0x00 | uint32 | `OBJC` tag (as above) |
| 0x04 | uint32 | bytes after this field's end, i.e. block size − 8 |
| 0x08 | uint32 | version, 39 in all levels |
| 0x0C | … | objects: uint32 size (excluding itself), then that many bytes; a size of 0 ends the list |

The terminator ends exactly at the block size in every level of both sets.

### Object header (offsets from the object start, after its size field)
| +Offset | Type | Meaning |
|---|---|---|
| 0x00 | uint32 | type tag, same byte order (`CHAR` is stored `52 41 48 43`) |
| 0x04 | uint32 | object id (OniSplit `Id`; unique per level) |
| 0x08 | uint32 | editor flags: 0x1 locked, 0x2 placed by tool, 0x4 delete, 0x8 has gunk (seen: 0, 1); ignored |
| 0x0C | float[3] | position, raw Oni units |
| 0x18 | float[3] | rotation, degrees about X, Y, Z |

## CHAR object (544 bytes from the type tag)
| +Offset | Type | Meaning |
|---|---|---|
| 0x024 | uint32 | character flags (below) |
| 0x028 | char[64] | class name, without the `ONCC` prefix |
| 0x068 | char[32] | character (script) name, e.g. `char_0`, `IntroNinja` |
| 0x088 | char[64] | weapon class name without `ONWC`; `""` or `none` = no weapon |
| 0x0C8 | char[32][8] | script functions: spawn, die, combat, alarm, hurt, defeated, out-of-ammo, no-path |
| 0x1C8 | int32 | extra health over the class base |
| 0x1CC | uint32 | job: 0 none, 1 idle, 2 guard, 3 patrol, 4 team battle (seen: 0, 1, 3) |
| 0x1D0 | int16 | patrol path id (PATR) |
| 0x1D2 | int16[3] | combat (CMBT), melee (MELE), neutral (NEUT) behaviour ids; −1 = none |
| 0x1D8 | uint16[10] | inventory use/drop pairs: ballistic clips (0x1D8 use = spare clips), energy cells (0x1DC use = spare cells), hypos, shields, invisibility |
| 0x1EC | 4 B | unused (zero in all data) |
| 0x1F0 | uint32 | team: 0 Konoko, 1 TCTF, 2 Syndicate, 3 Neutral, 4 SecurityGuard, 5 RogueKonoko, 6 Switzerland, 7 SyndicateAccessory |
| 0x1F4 | uint32 | ammo percentage: fullness of the starting magazine (R-Magazine) |
| 0x1F8 | int32[4] | alert: initial, minimal, job start, investigate (0 lull … 4 combat) |
| 0x208 | uint32 | alarm groups bitset |
| 0x20C | int32[4] | pursuit modes (0 none, 1 forget, 2 go to, 3 wait, 4 look, 5 move, 6 hunt, 7 glance) |
| 0x21C | int32 | lost-contact mode (0 return to job, 1 keep looking, 2 find alarm) |

Flags (OniSplit names; counts over 974 AE placements): `0x1` IsPlayer (14) · `0x2` RandomCostume (187) ·
`0x4` NotInitiallyPresent (952) · `0x8` NonCombatant (105) · `0x10` CanSpawnMultiple (42) · `0x20` Spawned (112:
run-time bookkeeping the engine clears for every placement at level start and sets when it creates one; the stored bit
is stale editor state and ignored, `scripted-characters.md` §2 [L]) · `0x40` Unkillable (14) · `0x80` InfiniteAmmo (6) · `0x100` Omniscient (17) · `0x200` HasLSI (2) ·
`0x400` Boss (4) · `0x800` UpgradeDifficulty (114) · `0x1000` NoAutoDrop (4).

Class names are resolved like placeholders: `ONCC` + name, first in the level file, then level0. AE: all 974 resolve
in level0. Vanilla: all resolve in the level file except **level 18, 2× `striker_easy_1`** (no ONCC anywhere; AE
renamed them `CopfemA1`/`CopfemA2`). Weapon names: all resolve to ONWC except the literal `none` (no weapon).

## Coordinates and facing
- **Position** is the point on the floor under the feet, in raw Oni units, same space as the level geometry (apply
  `OniSpace.ToEngine`). A downward ray from 20 units above hits the floor at gap 0 for 956 of 974 placements (95th
  percentile 0.06 units); one has no floor below.
- **Facing** uses only the Y rotation (the wiki says so too). 884 placements have X = Z = 0 (or 360); the other 90 carry
  editor noise such as (180, θ, 180) or arbitrary tilts (e.g. lobby strikers in level 8). Characters stand upright:
  ignore X and Z.
- **Direction:** forward = (sin Y, 0, cos Y) in Oni coordinates, i.e. Y = 0 faces +Z, Y = 90 faces +X; a
  right-handed rotation of +Z about +Y, which is Godot's `Basis(Vector3.Up, deg2rad(Y))` since OniSpace keeps the axes.
  Evidence (statistical, to be confirmed visually): casting a ray at chest height from every placement, this
  convention gives the most open space ahead (median 145 units to the nearest wall; −Y: 114; +180°: 86; ±90°: ≈70),
  also when only non-axis-aligned facings are counted (135 vs 99 for the next best). This assumes the body's own
  forward is +Z at rest (to be checked against `bodies.md`).
- Y ranges over [0, 360) in all data.

## Placement statistics (AE; vanilla has the same counts)
| Level | ONLV name | CHAR | NotInitiallyPresent | Present at start | Classes | Player (IsPlayer) |
|---|---|---|---|---|---|---|
| 1 | EnvWarehouse | 58 | 57 | 1 | 18 | konoko_generic `char_0` |
| 2 | manplant | 39 | 38 | 1 | 17 | k3 `konoko` |
| 3 | lab | 65 | 64 | 1 | 21 | konoko_generic `konoko` |
| 4 | Airport | 50 | 48 | 2 | 25 | konoko_generic `char_0` |
| 6 | Airport_III | 96 | 95 | 1 | 24 | konoko_generic `konoko` |
| 8 | tctf | 138 | 136 | 2 | 36 | k4_A `char_0` |
| 9 | power | 76 | 74 | 2 | 27 | konoko_generic `char_0` |
| 10 | power_II | 63 | 61 | 2 | 31 | konoko_generic `char_0` |
| 11 | state | 55 | 53 | 2 | 17 | k4_F `konoko` |
| 12 | roof | 54 | 50 | 4 | 25 | k4_F `char_0` |
| 13 | dream_lab | 31 | 30 | 1 | 13 | k4_G `konoko` |
| 14 | neuro | 68 | 67 | 1 | 14 | k4_A `Konoko` |
| 18 | tctf_II | 91 | 90 | 1 | 20 | k4_L `A_player` |
| 19 | compound | 90 | 89 | 1 | 31 | k4_K `char_0` |
Total 974 per data set. Every level has exactly one IsPlayer `CHAR`, and it is the player start (never
NotInitiallyPresent). The player is not necessarily the only Konoko: level 1 also has a script-spawned
`konoko_generic` named `konoko`. Apart from the player, only 0–3 characters per level are present at start; the rest
are spawned by scripts (milestone 5). No level lacks placements; level0 has none.

AE vs vanilla `CHAR` data is byte-identical except level 8 (7 characters: team Neutral → TCTF in AE) and level 18
(2 characters: class `striker_easy_1` → `CopfemA1`/`CopfemA2` in AE).

## Reference exports
Outside the repository. OniSplit is `~/dev/oni-legal-data/Oni/AE/Tools/OniSplit.exe` run with mono.
- Existing: `reference/<ae|vanilla>/level1_Final/xml/` (all of level 1, from `scripts/make-reference.sh`) and
  `reference/ae/level0_Final/xml/` (all of AE level0: ONCC, TRMA, TRAC, TRAM…).
- Added by this survey, `reference/<ae|vanilla>/levelN_Final/xml-chars/` for N = 1…19: `BINACJBOCharacter.xml`, plus
  every `ONCC*.xml` and `TRMA*.xml` of the level (vanilla only; AE levels have none). Per level:
  `mono OniSplit.exe -extract:xml <tmp> <GameDataFolder>/levelN_Final.dat`, then copy those files from `<tmp>`.

OniSplit quirks: positions and rotations are printed with about 7 significant digits (compare with a tolerance of
0.1 units / 0.01°); behaviour ids are printed signed (`-1`); flags as space-separated names; empty strings as empty
elements; the TRAC idle check above used `<Lookup>` of the TRAM XML.
