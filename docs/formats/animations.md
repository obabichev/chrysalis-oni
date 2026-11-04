# Animations (TRAM, TRAC, TRAS)

Offsets count from the instance start including the 8-byte instance header. Sources: the oni2.net wiki (OBD:TRAM and
its `raw0x..` subpages, OBD:TRAC, OBD:TRAS, XML:TRAM, XML:TRAC), OniSplit's XML and Collada exports, and our own decoding
of the `.dat`/`.raw` bytes, written in our own words. Verified against **every** TRAM and TRAC of AE `level0_Final` and
vanilla `level0_Final` + `level1_Final` (OniSplit XML, all fields), and against OniSplit's per-frame Collada samples of
KONOKOidle1, KONOKOrun_lt, KONCOMpunch_heavy, KONCOMthrow_fw_p and KONCOMdraw_rif in both data sets (2026-10-12).

## Where the data lives

| | AE | vanilla |
|---|---|---|
| TRAM | 2,606, all in `level0` | 2,605 distinct names spread over all levels (8,604 instances; 1,579 in `level0`) |
| TRAC | 23, all in `level0` | 6 in `level0`, the rest per level (parents and some entries are placeholders resolved in `level0`) |
| TRAS | 44, all in `level0` | 30 in `level0`, more per level |
| ONCC | 124, all in `level0` | **none in `level0`**; every level file carries its own |

Vanilla repeats a TRAM in several level files under the same name. The copies are identical except for junk bytes:
the position track of RealWorld animations (185 copies) and the motion-blur padding byte (5). AE and vanilla agree on
the motion data of all shared TRAMs except `KONCOMhit_jewels`, `COMCOMhit_jewels` and `KONCOMhit_foot_ouch`; AE changed gameplay fields (shortcuts,
attacks, first level) in about 470. AE has one extra TRAM (`BOTCOMhit_jewels`).

## TRAM header (.dat, 392 bytes, 416 with padding)

All variable-length parts are in the `.raw`; the `.dat` holds absolute `.raw` offsets (0 = part absent).

| Offset | Type | Meaning |
|---|---|---|
| 0x08 | uint32 | runtime only (name pointer) |
| 0x0C | uint32 | `.raw`: heights, `float[frames]`. 0 only when RealWorld (104 TRAMs) |
| 0x10 | uint32 | `.raw`: velocities, `float[2][frames]` (always present) |
| 0x14 | uint32 | `.raw`: attacks, count at 0x182 |
| 0x18 | uint32 | `.raw`: self-damage (throw targets), count at 0x183 |
| 0x1C | uint32 | `.raw`: motion blur, count at 0x184 |
| 0x20 | uint32 | `.raw`: shortcuts, count at 0x185 |
| 0x24 | uint32 | `.raw`: throw info (one record) |
| 0x28 | uint32 | `.raw`: footsteps, count at 0x186 |
| 0x2C | uint32 | `.raw`: particles, count at 0x187 |
| 0x30 | uint32 | `.raw`: position track, `[frames]` (always present) |
| 0x34 | uint32 | `.raw`: rotations (always present) |
| 0x38 | uint32 | `.raw`: sounds, count at 0x154 |
| 0x3C | uint32 | flags (table below) |
| 0x40 | link[2] | direct animations: follow-ups that skip the soft/hard pause (TRAM, 0 = none) |
| 0x48 | uint32 | used bones (bone bitmask, aiming overlays) |
| 0x4C | uint32 | replaced bones (bone bitmask, other overlays) |
| 0x50 | float | final rotation, radians: facing change at the end (only 0, ±π/2, π occur; + = turn left) |
| 0x54 | uint16 | direction: 0 None, 1 Forward, 2 Backward, 3 Left, 4 Right |
| 0x56 | uint16 | vocalization slot in ONCC (0 taunt … 9 super4), 0xFFFF = none; super slots are said on frame 0 (sound.md R-Shout) |
| 0x58 | float | attack: max horizontal reach (= max of the ring) |
| 0x5C | float | attack: min Y |
| 0x60 | float | attack: max Y |
| 0x64 | float[36] | attack ring: max reach per 10° sector, sector 0 = front (OniSplit `AttackRing`) |
| 0xF4 | 32 B | first extent: uint16 frame (0xFFFF = no attacks), uint8 attack index, uint8 frame offset, float[7]: pelvis x, z, y, length, minY, maxY, angle (rad) |
| 0x114 | 32 B | farthest extent, same layout |
| 0x134 | uint32 | alternative direction (always 0) |
| 0x138 | uint32 | extent count |
| 0x13C | uint32 | `.raw`: extents |
| 0x140 | char[16] | impact name (hit flash), may be empty: a key into the attacker's ONIA, not a particle class (characters.md "Melee effects") |
| 0x150 | uint16 | hard pause, ticks |
| 0x152 | uint16 | soft pause, ticks |
| 0x154 | uint32 | sound count |
| 0x158 | 6 B | runtime only (sound pointer, sound frame) |
| 0x15E | uint16 | frame rate: always 60 |
| 0x160 | uint16 | key size: 6 (Euler) or 16 (quaternion) |
| 0x162 | uint16 | animation type (TRAMType) |
| 0x164 | uint16 | aiming type (TRAMType; differs from type in 48 TRAMs) |
| 0x166 | uint16 | from state (TRAMState) |
| 0x168 | uint16 | to state (TRAMState) |
| 0x16A | uint16 | bone count: always 19 |
| 0x16C | uint16 | frame count (2..720) |
| 0x16E | uint16 | duration in ticks: always equal to the frame count |
| 0x170 | uint16 | varient bits (below) |
| 0x172 | uint16 | unused (`0xDEAD` vanilla, 0 AE) |
| 0x174 | uint16 | atomic start frame |
| 0x176 | uint16 | atomic end frame (0xFFFF = to the end) |
| 0x178 | uint16 | end interpolation (frames) |
| 0x17A | uint16 | max interpolation (0xFFFF = none) |
| 0x17C | uint16 | action frame (0xFFFF = none) |
| 0x17E | uint16 | first level where the move is available |
| 0x180 | uint8 | invulnerable start frame |
| 0x181 | uint8 | invulnerable end frame |
| 0x182..0x187 | uint8 ×6 | counts: attacks, self-damage, motion blur, shortcuts, footsteps, particles |

**Flags (0x3C):** `0x1` RuntimeLoaded · `0x2` Invulnerable · `0x4` BlockHigh · `0x8` BlockLow · `0x10` Attack · `0x20` DropWeapon ·
`0x40` InAir · `0x80` Atomic · `0x100` NoTurn · `0x200/0x400/0x800/0x1000` AttackForward/Left/Right/Backward · `0x2000` Overlay ·
`0x4000` DontInterpolateVelocity · `0x8000` ThrowSource · `0x10000` ThrowTarget · `0x20000` RealWorld · `0x40000` DoAim ·
`0x80000` DontAim · `0x100000` CanPickup · `0x200000` Aim360 · `0x400000` DisableShield · `0x800000` NoAIPickup.
Per the wiki several are authoring-only (Attack, InAir, Atomic, Attack*, Overlay, RealWorld, Aim360); the engine uses the
atomic frame range, not the Atomic bit.

**Varient (0x170):** `0x100` Sprint · `0x200` Combat · `0x400` Shoulder (unused) · `0x800` RightPistol · `0x1000` LeftPistol ·
`0x2000` RightRifle · `0x4000` LeftRifle · `0x8000` Panic. 0 = plain.

**Bones** (index, mask bit `1 << index`, OniSplit enum name, OniSplit DAE node name):
0 Pelvis · 1 LeftThigh · 2 LeftCalf · 3 LeftFoot · 4 RightThigh · 5 RightCalf · 6 RightFoot · 7 Mid · 8 Chest · 9 Neck ·
10 Head · 11 LeftShoulder · 12 LeftArm (`left_biceps`) · 13 LeftWrist · 14 LeftFist (`left_handfist`) · 15 RightShoulder ·
16 RightArm (`right_biceps`) · 17 RightWrist · 18 RightFist (`right_handfist`).
Hierarchy (from OniSplit's Collada, same as TRIA): Pelvis → {LeftThigh → LeftCalf → LeftFoot, RightThigh → RightCalf →
RightFoot, Mid → Chest → Neck → {Head, LeftShoulder → LeftArm → LeftWrist → LeftFist, RightShoulder → RightArm →
RightWrist → RightFist}}. The shoulders hang off the **neck**, not the chest.

Type (TRAMType, 0..232) and state (TRAMState, 0..69) names: `mono OniSplit.exe -help enums`. Common ones: type 3 Run,
6 Stand, 22 Punch, 106 ThrowForwardPunch, 93 Idle (the rare idle-timer animation; regular idles are Stand);
state 7 Standing, 0 None, 1 Anything.

## Rotations (.raw at 0x34)

```
uint16 trackOffset[19]      // relative to the start of this part; trackOffset[0] = 38
track[b] for each bone, contiguous, in bone order:
    key, interval, key, interval, ..., key     // no interval after the last key
    key      = int16 x, y, z   (key size 6)   or  float x, y, z, w   (key size 16)
    interval = uint8, frames until the next key (1..255, never 0)
```

The sum of a track's intervals is always `frames - 1`: the first key is at frame 0, the last at frame `frames - 1`.
Read keys until the running frame reaches `frames - 1`; the track length is not stored. Every track has at least 2 keys.
A key-size-6 track is `7N + 6` bytes, a key-size-16 track `17N + 16` (N intervals).

**Key size 6** (2,488 TRAMs in AE, 2,487 in vanilla): three Euler angles, `angle = int16 × 360 / 65535` degrees
(OniSplit reads them signed; the raw value −32768 occurs). Convert each key to a quaternion
`q = qx(X) · qy(Y) · qz(Z)` (Hamilton product, rotations about the bone's local axes; as a matrix acting on column
vectors `R = Rx · Ry · Rz`, so Z is applied first). This is the order in OniSplit's Collada (`rotX`, `rotY`, `rotZ`
under one node), and it is the only one of the six orders that reproduces OniSplit's in-between frames (others are off
by 0.4–0.9 per quaternion component).

**Key size 16** (118 TRAMs, all and only the Overlay-flagged ones: aiming screens, recoils, hit overlays, draw/holster):
four floats `x, y, z, w`, unit length. They are stored **conjugated** relative to the Euler convention above:
use `q = (w, −x, −y, −z)`. With the conjugate, OniSplit's Collada frames match to 4e-7; without it they are off by up
to 1.4. Overlays only animate the bones in their used/replaced masks; the other tracks hold identity.

**Space:** every bone's rotation is relative to its parent. The pelvis rotation is relative to the character frame
(Y up, +Z forward, +X to the character's left; right-handed). In the bind frame every bone points along its local +X.
Example (KONOKOidle1 frame 0, offsets from Konoko's TRBS): pelvis +X → (−0.05, 1.00, −0.02) (spine up), thighs point
down, the left hip is at +X, the knees bend toward +Z.

**Between keys** OniSplit blends quaternions with normalized linear interpolation, flipping the second quaternion
when the dot product is negative: `q = normalize(q0 + (s·q1 − q0) · t)`, `s = sign(q0·q1)`, `t = (f − f0)/(f1 − f0)`.
The wiki also describes the game's blend as linear between keys. Spherical interpolation differs from it by up to
2.6e-3 per component on fast motion (KONCOMpunch_heavy).

## Root motion and heights

- **Heights (0x0C):** `float[frames]`, absolute height of the pelvis origin above the character's floor point, one per frame
  (Konoko idle ≈ 9.3, a throw lifts it to 17).
- **Velocities (0x10):** `float x, z` per frame, the pelvis's horizontal move from frame `f` to `f + 1`, in the
  character frame (+Z forward, +X left). Root position at frame `f` is the sum of entries `0..f−1`, so the animation
  has `frames + 1` positions and moves `Σ v` per loop. OniSplit's Collada `pelvis_pos_X/Z` (81 samples for 80 frames)
  equals this running sum to 4e-6.
- Pelvis translation at frame f = `(Σ v.x, height[f], Σ v.z)`. There is no per-frame root rotation; the character's
  facing changes by `final rotation` (0x50) after the animation.
- **Timeline:** frame `f` is at `f/60` s. Heights and keys cover frames `0..frames−1`; the duration is `frames` ticks.
  During the last tick the game blends toward the first frame of the following animation (for a loop, its own frame 0),
  while the root keeps moving with the last velocity.
- **RealWorld** animations (104) have no height track (offset 0) and junk in the position track; they are cutscene
  animations moved by an OBAN instead.

## Position track (.raw at 0x30, 8 bytes × frames)

| +Off | Type | Meaning (÷100 for units) |
|---|---|---|
| 0x0 | int16 | x: root position, = running sum of velocities |
| 0x2 | int16 | z: same |
| 0x4 | uint16 | toe-to-head height of the body this frame (Konoko idle: 18.31) |
| 0x6 | int16 | floor-to-toe offset (Konoko idle: −0.61) |

Precomputed for AI prediction. OniSplit writes only the first x/z (`PositionOffset`) and `Height`/`YOffset` per frame.

## Gameplay parts (.raw)

| Part | Size | Layout |
|---|---|---|
| Attack (0x14) | 32 | uint32 bone mask · float knockback · uint32 flags (`1` Unblockable, `2` High, `4` Low, `8` HalfDamage) · uint16 damage · uint16 start frame · uint16 end frame · uint16 hit type (TRAMType of the victim's animation) · uint16 hit (stun) length · uint16 stun length when blocked · uint16 stagger length · uint16 precedence · uint16 extent index · uint16 padding. The last two are junk in vanilla, 0 in AE |
| Self-damage (0x18) | 4 | uint16 damage · uint16 frame (throw targets) |
| Motion blur (0x1C) | 12 | uint32 bone mask · uint16 start · uint16 end · uint8 lifetime (OniSplit `Lifetime`, ticks: R-MotionBlur) · uint8 alpha · uint8 interval · uint8 padding (junk). **[R-MotionBlur] (inferred; 37 TRAMs, heavy attacks):** while the frame is in [start, end), every interval frames each masked bone leaves a copy of its mesh where it is, its opacity falling from alpha / 255 to nothing over lifetime ticks (`MotionBlurTrail`, game `MotionBlurView`, at most 96 copies a character) |
| Shortcut (0x20) | 8 | uint16 from state · uint16 blend length (frames) · uint32 replace-atomic (0/1) |
| Throw (0x24) | 24 | float x, y, z target offset (character frame) · float angle (rad, target turned by it) · float max distance · uint16 target animation type · 2 B padding |
| Footstep (0x28) | 4 | uint16 frame · uint16 type: 1 Left, 2 Right, 3 both (bit mask; 3 is common, e.g. landings) |
| Particle (0x2C) | 24 | uint16 start · uint16 end · uint16 bone index · uint16 padding · char[16] ONCC particle name (the class's ONCP entry, attached to the bone over the frames: combat.md R-AnimParticles) |
| Sound (0x38) | 34 | char[32] sound name · uint16 frame |
| Extent (0x13C) | 12 | uint16 frame · uint16 angle (× 360/65535 → degrees) · uint16 length/100 · uint16 padding · int16 minY/100 · int16 maxY/100 |

Extents are one per frame of the union of the attack windows, ascending, clipped to the last frame (3 TRAMs have an
attack ending after the animation). OniSplit nests them under their attack. A shortcut lets the animation also start
from another state, using its own blend length; the wiki says the game turns shortcuts into extra collection entries
with weight 100.

## TRAC (animation collection)

| Offset | Type | Meaning |
|---|---|---|
| 0x08 | 16 B | unused (`0xDEAD` pattern vanilla, 0 AE) |
| 0x18 | link | parent TRAC, 0 = root (`konokocore`, `strikercore`) |
| 0x1C | uint16 | runtime only (0) |
| 0x1E | uint16 | entry count |
| 0x20 | 12 B × count | uint16 weight · uint16 runtime · uint32 runtime · link TRAM |

The instance is padded to a 32-byte multiple. Weights seen: 100 (most), 5–900. Within a collection, several entries
often share (from state, type, varient) (606 groups); the game picks one at random with probability
`weight / Σ weights` of the matching entries.

**Inheritance:** a class's set is its TRAC plus all ancestors (AE: `gen_f → konoko → konokolev1 → konokocore`,
`mutantmuro → muro → comguy → strikercore`, ...). According to the community docs a child entry overrides the parent's
entries with the same (from state, type, varient); the exact engine rule (whether a child group hides the whole parent
group, and whether first level counts) is not verified. Vanilla TRAC parents and some entries are placeholders resolved
in `level0`. TRACs list overlays too (recoils, hit overlays: 82 entries in AE, 52 in vanilla), but not the aiming-screen TRAMs.

**Rule used by our loader (`AnimationSetLoader`, milestone 2).** The chain is merged child first. An ancestor's entry is
dropped when a nearer collection already has an entry with the same (from state, type, varient), so a child's group
replaces the parent's whole group; entries sharing a key inside one collection are all kept (the weighted choice).
The TRAM header's first level field (0x17E) is read but plays no part in the merge. A parent loop is a format error; an unresolved parent ends the chain and is counted. With this
rule AE `konoko_generic` has 569 entries from `TRACkonoko_animations > TRACkonokolev1_animations >
TRACkonokocore_animations`. The engine's exact rule is still unverified; milestone 3's state machine may refine it.
**Milestone 4b (R-ThrowMerge, `weapons.md` §4):** a throw entry (ThrowSource with a throw part) is keyed by its
target type too, so a nearer plain throw no longer hides an ancestor's disarm; AE's 124 classes gain 116 entries
(65,135 in all), vanilla's 566 gain 410.

## Sampling (our pose sampler, milestone 2)

`PoseSampler.SampleFrame(animation, frame, loop, rootMotion)` takes a fractional frame (time × 60):
- Rotations: per bone, the keys around the frame are blended with the normalized linear interpolation above. When
  looping, the frame wraps by N; in the last tick (N−1 < f < N) every bone blends from frame N−1 to frame 0. Without
  looping the frame is clamped to 0..N−1.
- Root: `(RootTravel[i] + v[i]·t + loops · RootTravel[N]).x/z` and the height blended between frames (in the last tick
  towards frame 0). RealWorld animations have no heights; their root height is 0. Root motion off keeps the height only.
- World transforms: `World[i] = World[parent] · Translate(TRTA[i]) · Rotate(q[i])`, the pelvis starting from
  `Translate(root)`.
- Overlays (ruling, judged visually in milestone 2's checklist): the overlay is sampled like any animation; bones in
  its replaced mask take its rotation, bones only in its used mask get `base · overlay`, all other bones and the root
  keep the base pose (the viewer's base is the class's idle).
At integer frames this reproduces OniSplit's per-frame Collada samples (see "Measured agreement").

## TRAS (aiming screen)

| Offset | Type | Meaning |
|---|---|---|
| 0x08 | link | TRAM holding the pose grid (a key-size-16 overlay) |
| 0x0C / 0x10 | float | left / right yaw step (rad) |
| 0x14 / 0x16 | int16 | left / right step count |
| 0x18 / 0x1C | float | down / up pitch step (rad) |
| 0x20 / 0x22 | int16 | down / up step count |

The TRAM's frames are not time: they form a yaw × pitch grid of upper-body poses, blended by aim direction while a
weapon is held. Reached from the ONCC through TRSC. Not needed in milestone 2 (weapons and aiming are later).

## Reference exports (for differential tests)

All outside the repository, made with AE's `OniSplit.exe` (`OS=~/dev/oni-legal-data/Oni/AE/Tools/OniSplit.exe`):

```
mono $OS -extract:xml ~/dev/oni-legal-data/reference/ae/level0_Final/xml       <AE>/level0_Final.dat
mono $OS -extract:xml ~/dev/oni-legal-data/reference/vanilla/level0_Final/xml  <vanilla>/level0_Final.dat
# vanilla level1 XML already exists (make-reference.sh)
# per-frame oracle: export .oni files, then a TRAM with a body as Collada
mono $OS -export:<name> <oniDir> <file>.dat        # <name> is a PREFIX: TRAMKONCOMthrow_fw_p also exports ..._tgt
mono $OS -extract:xml <daeDir> -anim-body:<oniDir>/ONCCkonoko_generic.oni <oniDir>/TRAMKONCOMpunch_heavy.oni
```

`scripts/make-reference.sh` uses `-anim-body:TRBSkonoko_body_high.oni` in both sets, exported from AE `level0_Final` and
vanilla `level1_Final` (the vanilla ONCC's body is a placeholder and OniSplit crashes on it; with the AE ONCC, OniSplit
also needs the TRBS/TRMA/TRAC `.oni` files next to it). The AE result is byte-identical to the ONCC-based export.
The Collada files are in
`reference/<set>/level0_Final/animdae/` (KONOKOidle1, KONOKOrun_lt, KONCOMpunch_heavy, KONCOMthrow_fw_p, KONCOMdraw_rif).

**OniSplit XML (`TRAM*.xml`, `<Animation>`):**
- `Rotations/Bone` (19, bone order) holds `EKey` = `interval X Y Z` (degrees, `int16 × 360/65535`) or `QKey` =
  `interval x y z w` (raw floats, **not** conjugated). OniSplit adds a final key with interval 1, so the intervals sum to
  `frames` and the key count equals ours.
- `Heights/Height`, `Velocities/Velocity` ("x z") raw floats; `FinalRotation` in degrees.
- Enum fields use the `-help enums` names; masks are space-separated names; footstep 3 prints `Left Right`.
- Extent `MinY`/`MaxY`: where an extent holds the animation's min/max Y, OniSplit prints the `.dat` float (0x5C/0x60)
  instead of the rounded `.raw` value, e.g. `9.690292` vs `9.69`. Compare those within 0.01.
- Not in the XML: the attack summary at 0x58–0x60 and the first/farthest extents (0xF4–0x133) (the wiki says they can be derived from the other parts). Only the ring (0x64) is exported, as `AttackRing`.

**OniSplit Collada (`-anim-body`):** per bone `<node>` with `translate`, then `rotate` rotX, rotY, rotZ; animations
`<bone>_rotX_ANGLE` … sampled at **every frame** (`t = f/60`), plus `pelvis_pos_X/Y/Z`. Compose a frame as
`qx·qy·qz` from the degrees. Overlays export only the bones in their masks.

**Measured agreement** (all TRAMs of both sets vs XML; the 10 Collada files vs our sampler):

| Quantity | Max difference | Suggested tolerance |
|---|---|---|
| Euler key angles vs `EKey` | 1.5e-5° | 1e-4° (or 1e-5 per quaternion component) |
| Quaternion keys vs `QKey` | 3e-8 | 1e-6 |
| Heights, velocities | 2e-6 | 1e-5 |
| Position track, extents (÷100 values) | 4e-5 | 1e-4 (min/max Y: 0.01) |
| Sampled frames vs Collada, nlerp | 7.6e-6 | 1e-4 per component (sign-insensitive) |
| Sampled frames vs Collada, slerp | 2.6e-3 | fails a 1e-3 tolerance |
| Root position vs Collada | 4e-6 | 1e-4 |

Integer and enum fields (type, states, varient, flags, masks, counts, frames, shortcuts, attacks, particles, footsteps,
sounds, blur, throw, self-damage, direct links, pauses, interpolation, first level) match exactly in every TRAM.
