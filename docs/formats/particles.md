# Particle classes (BINA `3RAP`) as used by weapons

Survey for milestone 4b (spec `docs/superpowers/specs/2026-10-18-milestone4b-firearms-design.md` §3.2, §6 step 1).
It covers the binary layout of a particle class, what every event and action means, emitters, collision, damage,
the impact-effect tables, and the exact subset of the 921 classes that the 12 weapons can reach.

Evidence tags: **[W]** oni2.net wiki (XML:BINA/PAR3, OBD:BINA/PAR3, Particle damage types, XML:BINA/ONIE,
OBD:ONWC, XML:ONCC), **[O]** OniSplit's own reader/writer (enums, record sizes, XML names; decompiled from the
OniSplit.exe shipped with AE, community tool), **[D]** measured on the data (OniSplit XML of all 921 classes in AE
and vanilla `level0_Final`, hand-decoded `.raw` records), **[R-…]** a rule we define because the data is silent.
Units: 1 unit ≈ 10 cm, 1 tick = 1/60 s. **Particle data is in seconds and units per second** (§2.1); convert
at load time.

**Where the classes live.** All 921 classes are in `level0_Final` in both data sets; no other level file has a
`3RAP` [D]. The impact-effect table (`BINA` `EINO` "impact_effects"), the texture→material table (`BINA` `DBMT`
"TextureMaterials"), 94 `Impt` and 30 `Mtrl` instances are in level0 too.

**AE = vanilla for weapons.** Of the 921 classes exactly one differs between the sets (`mad_p04`, a Mad Bomber
class: Decorative, AI radii, property flags), and it is not reachable from a weapon. The impact-effect and
texture-material tables are identical, all `Impt`/`Mtrl` are identical, and the 12 `ONWC` differ only in instance
ids and geometry file names [D]. One decoder, one set of tests.

## 1. Binary layout

Sources: OniSplit's `Oni.Particles` and `Oni.Xml.ParticleXml*` (reader, exporter, `eventActionInfoTable`) [O];
OBD:BINA/PAR3 and OBD:BINA [W]. **Verified [D]:** a Python decoder written from this section reproduces OniSplit's
XML field for field (float32 compare) for all 921 AE and all 921 vanilla classes (`par3.py`, scratchpad).
All little-endian, both sets.

### 1.1 BINA wrapper

The `.dat` BINA instance holds int32 data size at 0x08 and int32 offset into the level's `.raw` at 0x0C
(instance offsets as in `dat-container.md`). The raw block starts with the 4-byte tag, reversed on disk (`3RAP` =
PAR3; likewise `EINO` = ONIE, `DBMT` = TMBD), then int32 size − 8. The class name is the instance name minus
`BINA3RAP`. level0 has 921 `3RAP`, 1 `EINO`, 1 `DBMT` in both sets.

### 1.2 Class header (offsets from the tag)

| Off | Type | Field |
|---|---|---|
| 0x00 | char[4] | `3RAP` |
| 0x04 | int32 | size from 0x08 to the end |
| 0x08 | uint16 | same size again |
| 0x0A | uint16 | version, **18** everywhere |
| 0x0C | uint32 | flags1 (below) |
| 0x10 | uint32 | flags2 (below) |
| 0x14 | uint32 | initial action mask [W, L]: bit *i* set = Update action *i* starts off in every new particle (EnableNow/DisableNow switch it later). Non-zero in 102 classes; OniSplit drops it. The lock lights (`locklight`, mask 0x6) start red through it. Sweep (both sets, level0 + level files): 102 masked classes, mostly editor junk (0xCDCDCDCD …); the original copies the word unchanged and consults it only for Update actions, so only 25 classes have a bit on an Update action, and in 22 of them the class switches that action back on (EnableNow/…AtTime: lock lights, emergency lights, `w4_psm_p01`, `w8_mbo_e03`, …); `env_scan_p04` (action 4), `testcontrail` (0, 6) and `testcontrail_flat` (0) stay off for good, as in the original |
| 0x18 / 0x1A / 0x1C | uint16 ×3 | variable count, **action** count, **emitter** count |
| 0x1E | uint16 | 256 (max particles, unused) |
| 0x20 | 16 × (uint16 first, uint16 end) | action range per event type (§2.3 index), half-open into the action array; first = end ⇒ no event |
| 0x60 | Value | Lifetime |
| 0x7C | Value | CollisionRadius |
| 0x98 / 0x9C | float ×2 | AIDodgeRadius, AIAlertRadius |
| 0xA0 | char[16] | FlyBySoundName |
| 0xB0 | Value ×4 | Scale, YScale, Rotation, Alpha |
| 0x120 | char[32] | TexGeom (TXMP or M3GM name, no prefix) |
| 0x140 | Value ×7 | XOffset, XShorten, Tint, EdgeFadeMin, EdgeFadeMax, MaxContrailDistance, LensFlareDistance |
| 0x204 | int16 ×4 | LensFlareFadeInFrames, LensFlareFadeOutFrames, MaxDecals, DecalFadeFrames |
| 0x20C | Value | DecalWrapAngle |
| 0x228 | int32 | Attractor Target: None 0, Link 1, Class 2, Tag 3, Characters 4, Hostiles 5, EmittedTowards 6, ParentAttractor 7, AllCharacters 8 |
| 0x22C | int32 | Attractor Selector: Distance 0, Angle 1 |
| 0x234 | char[64] | Attractor Class |
| 0x274 | Value ×5 | MaxDistance, MaxAngle, AngleSelectMin, AngleSelectMax, AngleSelectWeight |
| 0x300 | 12 B | runtime pointers |
| 0x30C | records | variables (52 B each), then **actions** (424 B each), then emitters (444 B each); the class ends there (AE `mad_p04` has 4 extra zero bytes) |

**flags1:** `0x1` Decorative · `0x8` UseSeparateYScale · bits 5–7 sprite mode · `0x100` Geometry · `0x200`
CollideWithWalls · `0x400` CollideWithChars · `0x800` ScaleToVelocity · from `0x1000` doubling: HasVelocity,
HasOrientation, HasPositionOffset, HasAttachmentMatrix, HasUnknown, HasDecalState, HasTextureStartTick,
HasTextureTick, HasDamageOwner, HasContrailData, HasLensFlareState, HasAttractor, HasCollisionCache (`0x1000000`).

**flags2:** `0x1` UseSpecialTint (the engine sets the Tint variable; for hit flashes the health ramp, combat.md R-HealthFlash) · `0x2` DontAttractThroughWalls · `0x8` ExpireOnCutscene · `0x10` DieOnCutscene ·
bits 5–6 DisableDetailLevel (Never 0, Medium 1, Low 3) · `0x100000` DrawAsSky · `0x200000` DecalFullBrightness ·
`0x800000` Decal · `0x1000000` InitiallyHidden · `0x2000000` Invisible · `0x4000000` FadeOutOnEdge · `0x8000000`
Vector · `0x10000000` LockPositionToLink · `0x20000000` IsContrailEmitter · `0x40000000` LensFlare · `0x80000000`
OneSidedEdgeFade.

**DisplayType** = Geometry if flags1 `0x100`; else Vector if flags2 Vector (no TexGeom written); else Decal if
flags2 Decal; else sprite mode `(flags1 >> 5) & 7`: Sprite 0, RotatedSprite 1, Beam 2, Arrow 3, Flat 4,
OrientedContrail 5, Contrail 6, Discus 7.

### 1.3 Value (28 bytes)

int32 type, payload, zero padding to 28.

| Type | Payload | XML |
|---|---|---|
| 0 Variable | char[16] name (+ runtime type/offset) | bare name as text; **empty name = no value, element omitted** |
| 1 Int16, 2 Int16Random | uint16 (×2) | dropped by OniSplit; occur only as zero filler after an action's last input (2705 slots, both sets): read as no value |
| 3 Float | float | number |
| 4 FloatRandom | min, max | `<Random Min Max/>` |
| 5 FloatBellCurve | mean, stddev | `<BellCurve Mean StdDev/>` |
| 6 InstanceName | char[16] | text (sounds, impact types, class names) |
| 7 Color | uint32 0xAARRGGBB (bytes B G R A) | `"R G B"` (+ ` A` when A ≠ 255) |
| 8 ColorRandom, 9 ColorBellCurve | 2 colours | `<Random…/>`, `<BellCurve…/>` |
| 10 Int32 | int32 | integer (enums, indices, booleans) |
| 11 TimeCycle | length, scale | `<TimeCycle Length Scale/>` |

**Variable (52 B):** char[16] name, uint32 storage type (2 Float, 8 Color, 0x1000 PingPongState), uint32 runtime
offset (ignore), Value (initial value).

### 1.4 Action (424 B)

int32 type (§3 numbers), 4 runtime bytes, 8 **variable-reference slots** of 24 B at +0x08 (char[16] name + 8
runtime), 8 **Value slots** at +0xC8. Parameters are named positionally: first the non-empty reference slots
(outputs, e.g. AnimateToValue.Target), then the non-null values, in the per-type order of the §3 tables (OniSplit's
`eventActionInfoTable`; "out" counts: Animate* 1, AnimatePingPong/AnimateAccelerated 2, ColorInterpolate 1,
MoveSpiral 1, SetVariable 1, RandomSwirl 1, SuperParticle 1, AvoidWalls 5 but the data stores only 4 refs). An
**input** can also name a variable (Value type 0). Slots never have gaps [D]. Enum-like parameters (Emitter,
Action, DamageType, SelfImmune, Space, Orientation, ImpactModifier, …) are Int32 values; FallOff is a float.

Events are written in type order; each event's actions are the contiguous slice given by the range table. Action
indices in EnableNow/DisableNow/EnableAtTime/DisableAtTime are **indices into the class's action array**; Update is
event 0, so they coincide with positions in the Update list [W: "action X in the Update section"].

### 1.5 Emitter (444 B)

| Off | Type | Field |
|---|---|---|
| 0x00 | char[64] | Class |
| 0x44 | int32 | Flags (§5.1 bits) |
| 0x48 | int16 | TurnOffTreshold |
| 0x4A | uint16 | Probability × 65535 (XML shows /65535) |
| 0x4C | float | Copies |
| 0x50 | int32 | LinkTo: 0 none (empty), 1 `this`, 10 `link`, n ≥ 2 ⇒ emitter n − 2 (XML `0..7`) |
| 0x54–0x68 | int32 ×6 | Rate, Position, Direction, Speed, Orientation, OrientationUp type codes |
| 0x6C | Value ×12 | parameters p0–p11 |

| Kind | Codes (parameters → slots) |
|---|---|
| Rate | 0 Continous (Interval p0) · 1 Random (MinInterval p0, MaxInterval p1) · 2 Instant · 3 Distance (p0) · 4 Attractor (RechargeTime p0, CheckInterval p1) |
| Position | 0 Point · 1 Line (Radius p2) · 2 Circle (Inner p2, Outer p3) · 3 Sphere (Inner p2, Outer p3) · 4 Offset (X,Y,Z p2–p4) · 5 Cylinder (Height p2, Inner p3, Outer p4) · 6 BodySurface (OffsetRadius p2) · 7 BodyBones (OffsetRadius p2) |
| Direction | 0 Straight · 1 Random · 2 Cone (Angle p5, CenterBias p6) · 3 Ring (Angle p5, Offset p6) · 4 Offset (X,Y,Z p5–p7) · 5 Inaccurate (BaseAngle p5, Inaccuracy p6, CenterBias p7) · 6 Attractor |
| Speed | 0 Uniform (Speed p8) · 1 Stratified (Speed1 p8, Speed2 p9) |
| Orientation, OrientationUp | LocalPosX 0, LocalNegX 1, LocalPosY 2, LocalNegY 3, LocalPosZ 4, LocalNegZ 5, WorldPosX 6 … WorldNegZ 11, Velocity 12, ReverseVelocity 13, TowardsEmitter 14, AwayFromEmitter 15 |

OniSplit applies **no unit conversion** on export (angles, rates, speeds are raw floats); its only transforms are
Probability /65535 and the LinkTo mapping [O, D].

### 1.6 Impact tables

- **`Impt` / `Mtrl`** (.dat): +0x10 link to the parent impact / material; identity = name.
- **`EINO`** (ONIE) raw: 36-byte header (tag, size, version 2, six int32 counts: impacts 94, materials 30, particles
  84, sounds 288, effects 361, material nodes 223, same in both sets), then tables: impact names (132 B: char[128]
  without `Impt`), material names (132 B), impact lookup (8 B: int16 impact, int16 node count, int32 first node),
  particles (84 B: char[64] class, 4 runtime, int32 Orientation @0x44, int32 Location @0x48, 8 B data: Location 1
  float Offset, Location 4 two bool bytes Decal1/Decal2), sounds (48 B: char[32], 8 runtime, uint16 flags @0x28 (bit
  0x1 AI can hear), uint16 AI sound type @0x2A (0 unimportant, 1 interesting, 2 danger, 3 melee, 4 gunshot), float AI
  sound radius @0x2C; decoded in 5b-1 as `ImpactEffect.AiSound`: 23 entries are AI noises, none of them audible —
  their records name no sound — in both sets [D]), effects (20 B: int16 impact, int16 material, int16 Component, int16 Modifier,
  int16 particle count, 2 pad, int32 sound index (−1 none), int32 first particle), material nodes (8 B: int16
  material, int16 effect count, int32 first effect).
- **`DBMT`** (TMBD) raw: tag, size, int32 1, int32 count (1637), entries of char[32] material + char[32] texture.
  Unlisted textures are Default. Names are case-sensitive: 258 textures occur twice in different case with different
  materials (`COVCRATE_4` Soft, `covcrate_4` Cloth); level TXMP names match exactly as often as case-insensitively.
- `ONIA` is a per-character attack-name→impact table (melee; characters.md "Melee effects"). The melee impacts and the
  classes' ONCP particles are extra roots of a level's library, loaded leniently like the environment's (an action we
  do not run is skipped with a warning: `super_*` use SuperParticle).

## 2. Semantics

### 2.1 Time and units [W + D]

| Quantity | Unit in the data | Evidence |
|---|---|---|
| Lifetime, FadeOut.TimeToDie, SetLifetime.Time, EnableAtTime/DisableAtTime.Lifetime, FindAttractor.DelayTime, SuperBallTrigger.FuseTime | seconds; Lifetime 0 = lives forever | [W] "seconds, 0 means forever" |
| Emitter Rate intervals (Continous.Interval, Random.Min/MaxInterval, Attractor.RechargeTime/CheckInterval) | seconds between emissions | [W] |
| Emitter Speed, SetVelocity.Speed, StopIfSlow.Speed, MoveResistance.MinimumVelocity | units per second | [W] "units per second"; [D] w1_tap emits at 900 = AI `PredictionSpeed` 900 of its ONWC |
| Animate*.Rate | variable change per second | [D] `w1_tap_p01` shortening 1→0 at −22.5 ⇒ 0.044 s (≈3 ticks): a beam that grows out of the muzzle; per tick it would be meaningless |
| RotateX/Y/Z.Rate, AttractHoming.TurnSpeed, AvoidWalls.TurningSpeed, emitter Cone/Ring/Inaccurate angles, attractor angles | degrees (per second for rates) | [W] attractor angles in degrees; [D] SBG ball spins 360/s |
| Distances (CollisionRadius, DamageBlast.Radius, emitter radii, Rate Distance, KnockBack) | units | [W] |
| Lens-flare and decal fades | frames (ticks) | [W] |
| Emitter Offset position/direction | units in the emitter's local frame | [D] |

So every time quantity in a class is converted at load: `ticks = seconds × 60`, `per tick = per second / 60`.
Fractional intervals are common (0.04 s = 2.4 ticks, 0.047 s, 0.025 s): **[R-EmitAccum]** each emitter accumulates
elapsed time and emits `floor(acc / interval)` particles per tick, keeping the remainder; Interval 0 means one per
tick. **[R-EmitFirst]** A Continuous emitter that is switched on (at its particle's creation when InitiallyOn, or by
EmitActivate, which also restarts its count) emits at its next run and counts its interval from that emission [L: the
original marks a switched-on emitter "emit immediately"; Random and Attractor rates ignore the mark]. Level 10's energy
sprinklers depend on it: `env_arc1_e00` (interval 5.25 s) is started for 2 s by its script, so counted from zero it never
fired (play-through 3: "the semicircular zones never strike"). It replaces R-AnimEmit (ai.md §4.6), which primed only
the animation-attached damaging particles. The Distance rate still waits for its first distance (the original emits its
first child at once there too; not reached by a reported difference).

### 2.2 Values and variables

A parameter is a constant, a random draw, or a variable reference [W, O]. Variables are per-particle, typed Float,
Color or PingPongState, initialised from their own value (constant or random) when the particle is created [W].

- **Random(Min, Max)**: uniform. **BellCurve(Mean, StdDev)**: normal. Both are drawn **each time the action reads
  the parameter** [R-Draw] (a DamageChar Random 8–10 gives a new number per hit); a variable's initial value is
  drawn once at creation. Clamp nothing (BellCurve knockback `w4_psm_p01a` 2±3 can go negative: negative knockback
  pulls [W]; keep it).
- **Variable reference**: the action reads/writes the named variable. In the reachable set variables drive
  appearance (Scale ×56, Alpha ×15, Rotation ×15, YScale ×8, Tint ×6, XShorten ×2), animation targets, SetVelocity
  speed (`w3_phr_p01` speed, `w10_sni_p01` vel), MoveSpiral, AvoidWalls state, RotateY rate, and **emitter
  intervals** (`w12_ba2_e03` rate, `w8_mbo_e03` max_emit) [D]. A variable can stand anywhere a value can.
- Only Float, Color (shade) and PingPong variables are writable [W].

### 2.3 Lifecycle and events

A particle lives until its lifetime runs out, a Die/Chop action, or its owner removes it. Per tick, in order
[R-TickOrder]: (1) run the **Update** action list; (2) move by velocity (only when MoveLine is in Update, see §3);
(3) sweep for collisions (§4) and run HitWall/HitCharacter; (4) count down lifetime and run **Lifetime** when it
reaches 0; (5) run emitters (§5).

| Event (OniSplit index) | Fires when | Reached by weapons |
|---|---|---|
| Update (0) | every tick while alive [W] | 99 classes |
| Pulse (1) | the owning weapon fires a shot [W] | 21 |
| Start (2) / Stop (3) | the weapon starts / stops firing (trigger press/release; the `Stop` action also fires it) [W] | 11 / 10 |
| BackgroundFxStart (4) / BackgroundFxStop (5) | the weapon's ambient effect switches on/off: picked up / drawn, reload with ammo, put away [W] | 12 / 15 |
| HitWall (6) / HitCharacter (7) | collision with level / character; needs CollideWithWalls / CollideWithChars [W]; superseded by Explode when primed (§3, SuperBallTrigger) | 29 / 22 |
| Lifetime (8) | lifetime ran out [W]. If the list does not kill the particle, it lingers [R-LifetimeDie]: we kill it after the list unless the list gave it a new lifetime (FadeOut, SetLifetime) or its class is immortal (Lifetime 0: the weapon slots use SetLifetime as a timer, `w12_ba2_e02` Lifetime → Stop, `w8_mbo_e03` recharge; they become immortal again). A FadeOut that runs out kills without a second Lifetime event | 93 |
| Explode (9) | the `Explode` action, or a primed collision [W] | 6 |
| BrokenLink (10) | the particle's link (§5.3) died [W] | 8 |
| Create (11) | right after creation and attractor setup [W] | 9 |
| Die (12) | the particle is being killed by `Die` (not by `Chop`) [W] | 9 |
| NewAttractor (13) | a new attractor was acquired [W] | 0 (unused by all 921) |
| DelayStart (14) / DelayStop (15) | the owner starts/ends a delay or recharge period [W] (w6_vdg recharge, w8_mbo charge) | 2 / 1 |

Events that a particle does not list are ignored. Events are only sent by the engine (weapon, collision, timers) or by
the four event-raising actions (Die, Explode, Stop, and indirectly Chop which suppresses Die).

### 2.4 How a weapon drives its particles [W + R-WeaponParticles]

Each used `ONWC` particle slot (max 16) names a class and a transform relative to the weapon. Every slot class
in the data has Lifetime 0 (immortal) and is an **emitter shell**: it does nothing until the weapon sends events.
Rule: when the weapon is created we create one persistent particle per used slot, attached to the weapon at that
transform (it follows the posed hand each tick), owned (damage owner) by the carrier. Then:

- each shot: **Pulse** to the slots whose `TriggeredBy` matches the firing mode (0 = primary, 1 = secondary,
  −1 = both) [W: ONWC]; the slot with `UsedAmmo` > 0 is the one whose `ShotDelay` paces fire;
- trigger pressed / released: **Start** / **Stop** (AutoRelease weapons stop after `ActiveFrames`);
- weapon becomes "live" in the hand (drawn, picked up, reload finished with ammo) / goes away (holstered, dropped,
  empty): **BackgroundFxStart** / **BackgroundFxStop**;
- reload or recharge pause begins / ends: **DelayStart** / **DelayStop**.

**Implemented in milestone 4b (measured on the 12 weapons).** Events go to the **slot particles only**; what a slot
emitted runs on its own (R-Orphans). Start/Stop are per slot: when firing begins (a pull the weapon can serve, ready
and loaded) each slot of the firing mode gets **Start after its own `DelayBeforeFiring`** and Stop when firing ends.
This is what the wave motion cannon needs: its fire1 slots are `w12_ba2_e03` (the charge-up, delay 0: spirals and a
flare from the pull) and `w12_ba2_e02` (the beam, delay 75), and the first Pulse at tick 75 stops the charge
(`w12_ba2_e03` Pulse → Stop) while Start switches the 0.71 s beam on. The SBG fires its ball on Start
(`w5_sbg_e01`), so Start comes with the first shot of a pull, never on a pull the weapon cannot serve. DelayStart is
sent with every shot whose ShotDelay is non-zero (the cooldown: `w6_vdg_e01` dims and recharges, `w8_mbo_e03` restarts
its charge) and when a reload begins; DelayStop when the cooldown and any reload pause are both over.
**[R-HolsteredFx] (playtest 4).** While a weapon is not live no DelayStop goes out: a cooldown running out in the holster
switched the Van de Graaff's arcs back on at her fist (`w6_vdg_e01` DelayStop → EmitActivate) and they stayed on until
it was drawn; the same on a drawn empty gun. Putting away a weapon that was not live (empty, or attached holstered) still
sends one BackgroundFxStop, which ends the Mercury Bow's charge timer an empty reload's DelayStart set (`w8_mbo_e03`
Lifetime → EmitActivate) and hides the slots that show from their creation (`w3_phr_e03`–`e06`, `w8_mbo_e05`, `e06`);
it also ends any firing under way (a cinematic holster has no trigger gate). Drawing it sends BackgroundFxStart again.
Dropping chops the slots (Detach). What was already emitted runs out on its own (R-Orphans): at most the Mercury Bow's
steam `w8_mbo_p05`, up to 2 s after the holster. Checked on all ten carried weapons, both sets.
BackgroundFxStart/Stop follow "live" = attached, drawn and loaded for a primary shot. **`w12_ba2` (never placed or
carried) fires nothing that hurts:** its only slot `w12_ba2_e01` emits a hidden `w12_ba2_e03` on Pulse, which gets no
events of its own and whose beam emitter (#1) nothing turns on.

The weapon's slot list also names four classes that exist in **neither** data set (`w2_sap_e04`, `w6_vdg_e02`,
`w7_scc_e05` and, from `w3_phr_e01`'s emitter 4, `w3_phr_p08`) [D]. **[R-MissingClass]**: a missing class makes
that slot/emitter inert; it is a warning, not an error (same policy as missing placeholders).

## 3. Actions

Index = OniSplit's `EventActionType` value [O] (gaps 7, 19, 24, 25, 32, 36, 41–46, 61, 66–69, 76 are unnamed).
"Reached" = occurrences in the 160 reachable classes / all 921 [D].

### 3.1 Movement and orientation

| # | Action | Params | Meaning | Reached |
|---|---|---|---|---|
| 47 | MoveLine | – | Integrate position by velocity this tick. Without it a particle does **not** move, even with a velocity [R-MoveLine; D: every moving class has it] | 72 / 369 |
| 48 | MoveGravity | Fraction | Add `Fraction × g` downward to velocity. Negative = rises (smoke). **[R-PartGravity]** g = 0.06 u/tick² (Oni's character gravity, `movement.md`); fits the SBG's AI `ProjectileGravity` 0.5 = its Fraction 0.5 | 20 / 103 |
| 50 | MoveResistance | Resistance, MinimumVelocity | Drag. **[R-Drag]** `speed -= speed × Resistance × dt`, never below MinimumVelocity (u/s) | 23 / 111 |
| 49 | MoveSpiral | Theta, Radius, RotateSpeed | Offset the drawn/collided position on a circle of Radius around the line of flight, Theta advancing RotateSpeed °/s (Theta is usually a variable) [R-Spiral] | 4 / 17 |
| 52 | SetVelocity | Speed, Space (0 local / 1 world), NoSideways | Set speed along the current direction (`w3_phr_p01`: speed variable ramps 0→10000 at 3000/s: an accelerating bolt) [R] | 3 / 12 |
| 33–35 | RotateX/Y/Z | Space, Rate (°/s), RotateVelocity | Spin the orientation; RotateVelocity 1 also turns the velocity (RotateZ 0 reached, 10 in all; all three built) | 11 / 83 |
| 57 | Bounce | ElasticDirect, ElasticGlancing | On HitWall/HitCharacter: reflect velocity about the hit normal, scaling the normal part by ElasticDirect and the tangential part by ElasticGlancing [R-Bounce] | 13 / 51 |
| 56 | StickToWall | – | Velocity 0, attach to the hit surface (casings, SBG fragments) | 2 / 4 |
| 82 | StopIfSlow | Speed | If speed < Speed: velocity 0 and stop moving [R] (SBG ball comes to rest) | 1 / 1 |
| 37 | FindAttractor | DelayTime | (Re)select an attractor per the class's Attractor block every DelayTime s [W] | 3 / 10 |
| 39 | AttractHoming | TurnSpeed (°/s), PredictPosition, HorizontalOnly | Turn velocity toward the attractor (target's aim point; predicted when 1) at most TurnSpeed | 3 / 9 |
| 40 | AttractSpring | AccelRate, MaxAccel, DesiredDistance | Spring acceleration toward the attractor, capped [R] (w9_scr warhead) | 1 / 5 |
| 79 | AvoidWalls | AxisX/Y/Z, CurrentAngle (state vars), TimeUntilCheck, SenseDistance, TurningSpeed, TurningDecay | Steer away from walls sensed by a ray SenseDistance ahead [R-AvoidWalls: approximate] | 2 / 3 |
| 80 | RandomSwirl | SwirlAngle, SwirlBaseRate, SwirlDeltaRate, SwirlSpeed | Random sideways wobble [R: approximate, visual] | 1 / 2 |
| 51 | MoveDrift | Acceleration, MaxSpeed, SidewaysDecay, DirX/Y/Z, Space (0 local / 1 world) | "Accelerates the particle in the direction … with a max_speed of 0 it keeps accelerating; sideways_decay damps any motion across that direction" [W:Actions]. [R-Drift] the speed along Dir gains Acceleration ÷ 60 u/tick each tick up to MaxSpeed (a faster particle keeps its speed), the rest × (1 − SidewaysDecay ÷ 60) (inferred: steam, 0.6 and 12 u/s in a 1–1.5 s life, only reaches its MaxSpeed read per tick) | 0 / 23 |
| 53 | SpiralTangent | Theta (a variable), Radius, Rotate_speed | "Pushes the particle sideways along a circle of the given radius around its direction of travel, at the point … theta" [W:Actions]. [R-SpiralTangent, approximate] Theta advances Rotate_speed °/s; the position moves Radius u/s along that point of the circle (`env_snow_p01`'s sway). Unlike MoveSpiral, the data stores Theta as an input | 0 / 1 |
| 54 | KillBeyondPoint | Direction (0 +X, 1 −X, 2 +Y, 3 −Y, 4 +Z, 5 −Z), Value | Dies (Die) once its coordinate passes Value that way [W:Actions] | 0 / 1 |
| 38 | AttractGravity | Gravity, MaxG, HorizontalOnly | "Pulls the particle's velocity toward its attractor, more strongly the closer it is; max_g caps it" [W:Actions]. [R-AttractGravity, approximate] velocity += Gravity ÷ distance² per tick toward the attractor's chest, at most |MaxG| when not 0; negative repels (`env_rat_p02`) | 0 / 3 |
| 81 | FloatAbovePlayer | | | **unused** |

### 3.2 Lifetime, events, visibility, variables

| # | Action | Params | Meaning | Reached |
|---|---|---|---|---|
| 8 | FadeOut | TimeToDie | Fade alpha to 0 over TimeToDie s, then die [W] | 86 / 403 |
| 11 | Die | – | Fire Die, then remove [W] | 38 / 114 |
| 59 | Chop | – | Remove **without** Die [W] (w1_tap/w2_sap bullets) | 4 / 5 |
| 28 | Explode | – | Fire Explode [W] | 14 / 21 |
| 31 | Stop | – | Fire Stop on itself [W] | 4 / 6 |
| 12 | SetLifetime | Time | Remaining lifetime := Time s [W]; **0 = immortal**, as a class Lifetime of 0 (measured: `w8_mbo_e03` sets 2.5 s on DelayStart, whose Lifetime list restarts the charge-up emitter, and 0 on BackgroundFxStop to cancel that timer; "Lifetime event now" would restart the emitter on holster) | 3 / 8 |
| 62 / 63 | Show / Hide | – | Hidden particles are not drawn and **do not collide with characters**, but emitters run [W] | 14 / 16 |
| 9 / 10 | EnableAtTime / DisableAtTime | Action, Lifetime | Hold Update action #Action off / on until remaining lifetime ≤ Lifetime s [W] | 2 / 1 |
| 74 / 75 | EnableNow / DisableNow | Action | Switch Update action #Action on/off [W]. Index = position in the **Update** list | 3 / 2 |
| 70 | SetVariable | Target, Value | [W] | 4 / 20 |
| 0 | AnimateLinear | Target, Rate | `v += Rate·dt` | 24 / 175 |
| 5 | AnimateToValue | Target, Rate, Value | Move v toward Value at |Rate|/s, stop there | 62 / 244 |
| 2 | AnimateRandom | Target, Min, Max, Rate | Jump to a random value in [Min,Max] Rate times/s [R] | 1 / 7 |
| 3 | AnimatePingPong | Target, State, Min, Max, Rate | Bounce between Min and Max; State holds direction [W] | 1 / 37 |
| 4 | AnimateLoop | Target, Min, Max, Rate | Sawtooth Min→Max, wrap | 1 / 7 |
| 6 | ColorInterpolate | Target, Color0, Color1, Amount | Target = lerp(Color0, Color1, Amount) [W] | 5 / 44 |
| 71 | RecalculateAll | – | Re-draw all variables' initial values [R] | 1 / 1 |
| 20 / 21 / 23 | AmbientSound / EndAmbientSound / ImpulseSound | Sound | Kept as names, not played (4b out of scope) | 18 / 20 / 27 |
| 64 | SetTextureTick | Tick | "Sets the particle's texture animation as if it had been running for tick game ticks" [W:Actions]. R-TextureFrame (4 classes, on Pulse with Tick 0: flashes no weapon reaches, whose texture does not animate) | 0 / 4 |
| 1, 65, 72, 73, 83–86, 22 | AnimateAccelerated, RandomTextureFrame, EnableAbove/Below, SuperParticle, StopLink, CheckLink, BreakLink, XXSoundVolume | | | **not reached** |

### 3.3 Emitter control

| # | Action | Params | Meaning | Reached |
|---|---|---|---|---|
| 15 | EmitParticles | Emitter, Particles | Emit Particles particles from emitter #Emitter now (× Copies), regardless of its on/off state [W] | 43 / 107 |
| 13 / 14 | EmitActivate / EmitDeactivate | Emitter | Turn a rate-driven emitter on/off [W] | 12 / 20 |
| 17 | KillLastEmitted | Emitter | Kill (Chop) the particle this emitter emitted last [R] (muzzle flash replaced on each shot) | 3 / 3 |
| 77 | SuperBallTrigger | Emitter, FuseTime | On trigger release: if the particle last emitted by #Emitter is younger than FuseTime s, **prime** it: its next HitWall/HitCharacter becomes Explode [W: "explodes only when the SBG is clicked rather than held"; R-Prime] | 1 / 1 |
| 16, 18 | ChangeClass, ExplodeLastEmitted | | | **not reached** |

### 3.4 Collision effects and damage

| # | Action | Params | Meaning | Reached |
|---|---|---|---|---|
| 26 | DamageChar | Damage, StunDamage, KnockBack, DamageType, SelfImmune, CanHitMultiple | Damage the character hit (§6) | 12 / 27 |
| 27 | DamageBlast | Damage, StunDamage, KnockBack, Radius, FallOff, DamageType, SelfImmune, DamageEnvironment | Area damage around the particle (§6) | 7 / 19 |
| 29 | DamageEnvironment | Damage | Damage the hit level object (glass, consoles): **milestone 5**; parse, no effect in 4b | 4 / 4 |
| 30 | GlassCharge | BlastVelocity, Radius | Breaks every breakable surface within Radius; at BlastVelocity 0 they shatter as if shot, otherwise the pieces are blown away from the particle at that speed [W:Actions] | 0 / 12 |
| 78 | StopIfBreakable | – | In HitWall: if the hit surface is breakable (glass), skip the rest of the list and keep flying [W]. 4b: nothing breaks, so always "not breakable" | 1 / 1 |
| 60 | ImpactEffect | ImpactType, ImpactModifier | Spawn the impact table's effects for (type, hit material, modifier) (§7) | 25 / 32 |
| 55 | CollisionEffect | Effect (class), WallOffset, Orientation, Attach | Create class Effect at the hit point, pushed WallOffset off the surface, oriented per Orientation (same codes as §7), attached to the surface/character when Attach = 1 [W + R] | 10 / 68 |
| 58 | XXXCreateDecal | | | unused |

## 4. Collision [W + R-PartCollide]

Options: CollideWithWalls (29 reached classes), CollideWithChars (23), CollisionRadius (0 in all reached
classes except `w9_scr_p02a` = 20), HasCollisionCache (11, a runtime cache) [D]. The data says nothing about the
test itself. Rules:

- **Sweep, never sample.** Fast shots move far per tick (`w8_mbo_p01` 6000 u/s = 100 u/tick, `w1_tap_p01`
  15 u/tick against characters ~2–4 units wide): test the segment from last to new position. Radius 0 ⇒ ray;
  radius r ⇒ sphere sweep of radius r (one new `ICollisionWorld` query: first hit point, normal, material/texture).
- **Characters:** the same segment against the milestone 4 bone spheres of every character except the damage owner
  when SelfImmune applies [R-OwnerSkip: the owner is skipped for the first 3 ticks in any case, so shots leaving the
  muzzle inside its own spheres do not hit it]. The hit bone gives the material for §7 (ONCC `BodyMaterials`, one
  Mtrl per bone; Konoko: Cloth/Armor) [W: XML:ONCC].
- **Order:** the earliest hit along the segment wins; the particle is moved to the hit point before the event runs.
  If the event list neither kills nor bounces it, it continues from there next tick and cannot hit the same
  character again unless CanHitMultiple [R-OncePerChar].
- Hidden particles do not hit characters [W]. A dead character is not hit (combat.md §7).
- `w9_scr_p02a` (r 20, lifetime 0.05 s, no walls) is a proximity damage puff: sphere overlap against characters.

## 5. Emitters [W + O + D]

Up to 8 per class, each: Class, Flags, TurnOffTreshold, Probability, Copies, LinkTo, Rate, Position, Direction,
Speed, Orientation, OrientationUp. Emitters create particles **in the emitting particle's frame** (its position and
orientation, or the weapon slot's transform for a slot particle).

### 5.1 Fields

| Field | Meaning | Reached set |
|---|---|---|
| Flags `0x1` InitiallyOn | Rate-driven emission runs from creation | 71 |
| `0x2` IncreaseParticleCount, `0x4` TurnOffAtTreshold | Count emitted particles; turn off when the count reaches TurnOffTreshold (`thr` 1 + Instant = "emit exactly one") [W] | 46 / 48 |
| `0x10` EmitWithParentVelocity | Add the emitter's velocity to the child's | 3 |
| `0x20` Unknown0020 | unknown; ignore [R] | 4 |
| `0x40` OrientToVelocity | Child orientation follows its velocity | 22 |
| `0x80` InheritTint (implemented: the child's Tint variable takes the parent's tint, R-HealthFlash), `0x100` OnePerAttractor, `0x200` AtLeastOne, `0x400` CycleAttractors | tint from parent; one child per attractor found (at least one even with none) | 0 / 1 / 1 / 0 |
| Probability | chance per emission [W]; 1 everywhere in the reached set | |
| Copies | identical children per emission (0 = none) [W]: `w7_scc_e01` 10 darts, `w5_sbg_e02` 6 fragments | |
| LinkTo | none, `this` (child linked to the emitting particle), or `0..7` (child linked to the particle last emitted by emitter #n of the same parent: how contrails chain) [W] | none 89, this 11, 0 ×9, 1 ×3, 2 ×1 |

### 5.2 Shapes (counts = reached set)

| Kind | Types (params) |
|---|---|
| Rate | Instant 54 (all at once when turned on / EmitParticles), Continous 51 (Interval s), Random 4 (MinInterval, MaxInterval s), Distance 4 (one per Distance units moved); Attractor (RechargeTime, CheckInterval) not reached |
| Position | Point 83, Sphere 13 (Inner/OuterRadius), Circle 12 (Inner/OuterRadius, in the local XZ plane [R]), Offset 3 (X,Y,Z local), Line 2 (Radius: along local Y ±Radius [R]); Cylinder, BodySurface, BodyBones not reached |
| Direction | Straight 49 (local +Y), Cone 28 (Angle°, CenterBias), Random 24 (uniform sphere), Inaccurate 6 (BaseAngle°, Inaccuracy, CenterBias: cone of BaseAngle + Inaccuracy × shooter skill × difficulty multiplier [W]), Ring 4 (Angle°, Offset: evenly spaced around a cone of half-angle Angle), Offset 1 (X,Y,Z), Attractor 1 (toward the attractor) |
| Speed | Uniform 112 (Speed u/s), Stratified 1 (Speed1, Speed2: copies spread evenly between them [R]) |
| Orientation / Up | LocalPosY 91 / Velocity 22; Up LocalPosZ 102, AwayFromEmitter 5, TowardsEmitter 4, LocalPosY 2 |

"Local +Y is forward" [D]: the weapon slot transforms put the barrel along the particle's local Y (all shot emitters
use Straight/Cone/Inaccurate around +Y and `Orientation LocalPosY`).

### 5.3 Links and contrails

A linked child keeps a reference to its link. `LockPositionToLink` (16 reached) makes it follow the link's position;
Contrail/OrientedContrail display draws a ribbon from the particle to its link [W]; when the link dies the child gets
**BrokenLink** (8 reached; usually FadeOut/Die). Children are otherwise independent: killing a parent does not kill
its children [R-Orphans].

**R-BeamHold (ours; drawing only).** A ribbon whose far end has just died (a link, or an emitter's last child, on a hit) still reaches where it died for 3 ticks (`ParticleWorld.RibbonHoldTicks`), one emission of the beam's 2.4 ticks and a bit. Close up, a `w12_ba2_p01` lives 3.4 ticks, and the far end fell back to the muzzle between one's hit and the next's birth: a flicker. It changes the drawing of every holder's ribbon, the AI's cannon and the stream projector too; nothing is simulated differently.

**R-ContrailEmitter (playtest 4; inferred from the data).** All 51 classes flagged `IsContrailEmitter` link their first
emitter's children in a chain (LinkTo 0) [D]; those that display a Contrail or OrientedContrail themselves (`w12_ba2_e02`,
`w4_psm_e01`, `w4_psm_e04`, `w13_muro_p01`, the `env_*` sparks and arcs, ...) have no link of their own, so without a
meaning for the flag their display drew nothing. Reading: such a class draws its ribbon from itself to the particle its
first emitter last emitted, while that emitter is on (its own link, if it has one, comes first). So the chain starts at
the muzzle: `w12_ba2_e02` shows and hides with Start and Stop, which would otherwise do nothing. Before this the wave
motion cannon's beam began up to 28 units ahead of the muzzle and at 40 units from a target (a particle dies 3.4 ticks after
it leaves, a new one every 2.4) was seldom drawn at all; the stream projector had the same gap. `ParticleWorld.Look`. The
flag on a Sprite or Geometry class changes nothing. `MaxContrailDistance` stays unread.

## 6. Damage and hit reactions

### 6.1 DamageChar / DamageBlast fields [W]

- **Damage**: hit points (float; integers in practice). Applied through the combat hit pipeline with the particle's
  **damage owner** as attacker. Ownership passes from the weapon's slot particle to every descendant that has
  `HasDamageOwner` (29 reached classes; the chain must be unbroken) [W].
- **SelfImmune**: 1 = the owner is never hurt. 0 occurs on the SBG blasts and fragments, the scram-cannon darts
  and their blasts (`w5_sbg_*`, `w7_scc_p01`): you can hurt yourself with them [D].
- **CanHitMultiple**: 1 only on `w8_mbo_p01` (absent = 0) [D].
- **KnockBack**: distance in units, "within about 0.1 units of the value" (100 ⇒ 99.9) [W]. Direction:
  DamageChar along the particle's velocity, DamageBlast away from the blast centre (horizontal) [R-KBDir].
  Negative pulls.
- **DamageBlast**: every character within Radius (≤) of the particle [W]; distance to the character's nearest bone
  sphere surface [R-BlastDist]; FallOff 1 scales damage, stun and knockback by `(Radius − d) / Radius` [W]; no
  line-of-sight test (none in the data) [R-BlastLOS: setting, default off]. DamageEnvironment: set only on `w10_sni_p01` (§13; scripted charges, R-ChargeGlass in level-objects.md §6).
- Victim side: ONCC `DamageFactors[DamageType]` (7 floats) is a **resistance** to StunDamage and KnockBack of that
  type, `× (1 − factor)`; 1.0 cancels; Damage itself is never reduced [W]. Konoko: MajorStun 0.5, MinorKnockdown
  0.25. `BossShieldProtectAmount`: the share of incoming damage a boss shield takes away (hud.md §8 R-BossShield, assumed).

### 6.2 DamageType → reaction [W "Particle damage types"; mapping to combat.md §4]

| Type | Reaction in Oni | Our mapping |
|---|---|---|
| 0 Normal | **HitOverlay** animation only; damage + knockback | Play the class's HitOverlay TRAM as an overlay (only Konoko: `KONOKObullet_chest1–3`, `shot_small`; Striker: `STRIKEbullet_chest1–2`), no state change, no hit stun [R-Overlay: classes without one get none]. Death still per combat.md R-Death |
| 1 MinorStun | Stun loop until StunDamage (ticks) runs out; re-hit restarts | Stun type for StunDamage ticks |
| 2 MajorStun | First 30 frames of Stagger/StaggerBehind, then Stun loop until StunDamage expires (< 30 ⇒ stagger only) | as stated |
| 3 MinorKnockdown | Running knockback sum (decays): < 2.2 nothing; 2.2–4.1 first 22 frames of Stagger; ≥ 4.1 Knockdown | as stated, with [R-KDSum] decay: sum × 0.95 per tick (the wiki says "non-linear", no numbers) |
| 4 MajorKnockdown | KnockdownHead / KnockdownHeadBehind | as stated |
| 5 Blownup | Blownup / BlownupBehind | as stated |
| 6 Pickup | Fly → FallingFlail (gravity-gun pickup) | **not reached** (1 class in all 921, not a weapon's) |

Knockback in Oni "stacks and fades exponentially" [W], unlike our melee R-Knockback (linear over 8 ticks); we keep
the melee rule for one feel across both, total distance = KnockBack [R-KnockbackShared]. Blocking does not apply to
particles [R-NoBlock: no block data exists for shots]. "Behind" uses the shot's direction, not the owner's position.

Reached DamageTypes (19 damage actions): 0 Normal ×11 (all small-arms bolts, darts, phase rifle, sniper blast),
1 ×1 (`w9_scr_p02a`), 2 ×1 (`w6_vdg_p01`), 3 ×2 (`w4_psm_p01a`, `w12_ba2_p01`), 4 ×1 (`w8_mbo_p01`), 5 ×3
(`w11_ba1_p01`, `w5_sbg_p01`, `w5_sbg_p04`, all DamageBlast) [D]. **So the answer to "what does a bullet do":** the
pistol, SMG, phase rifle and darts cause no reaction animation at all, only damage, knockback and (Konoko/Striker)
a hit overlay; only the special weapons stun, stagger, knock down or blow up.

## 7. Impact effects (ImpactEffect action)

Tables [W + O + D]:

- **`Impt`** (94): impact types, each with a `ParentImpact` (`w1_tap` → Bullet → Projectile → Damaging).
- **`Mtrl`** (30): materials with `ParentMaterial` (Metal → Hard → Solid → Default; Armor → Character).
- **`BINA EINO`** impact_effects: per impact type, per material, a list of effects: Component (0 Impact, 1 Damage,
  2 Projectile), Modifier (**0 Any, 1 Heavy, 2 Medium, 3 Light** [O]), a sound and up to N particles, each with
  Name (class), Orientation, Location (+ Offset when Location 1, Decal1/2 flags when 4).
- **`BINA DBMT`** TextureMaterials: material → list of level texture names; a wall's material is its texture's.

Particle Orientation [W, both pages marked tentative and they disagree]: OBD:BINA/ONIE says 0 unchanged, 1 reversed,
2 reflected, 3 along the surface normal; XML:BINA/ONIE says 0 projectile orientation, 1 reversed, 2 perpendicular,
3 along velocity. **[R-ImpactOrient]** use the OBD reading (3 = along the normal is what the data needs: all wall
flashes and CollisionEffects use 3). Location: 0 impact point, 1 impact point + normal × Offset, 3 find wall,
4 decal, 5 attached to the character hit. Reached: Orientation 0/1/2/3, Location 0/1/4/5.

**Lookup [W + R-Impact]:** ImpactType selects the impact; the hit material comes from the wall texture (DBMT) or the
character's bone (CBPM). If the material has no entry, walk ParentMaterial up to Default (XML:Mtrl); if the impact
has no content at all, walk ParentImpact (XML:Impt). The wiki itself calls the order and the modifier rule
unconfirmed. Rule: **per component** (Impact, Damage, Projectile), walk the impact chain and, for each impact, the
material chain (impact chain on the outside, material chain inside: the whole material chain is tried for the
hit's impact before its parent impact); the first pair with an entry of that component whose
Modifier is Any or equals the action's spawns every such entry; an entry without particles (a sound) still ends the
walk. Per component because the data needs it: `w1_tap` on Metal has a sound-only Impact entry on Metal, and its
bullet hole and wall flash (`d__BULLETHOLE`, `w1_tap_x01`) only as a Damage entry on Solid [D]. In the reachable set the impact-parent fallback adds **no** class (checked) [D]. Component Damage entries (decals, glass
cracks) are spawned too; a Decal class lies on the hit surface (§13 R-ImpactDecal).

Impact types reached: `w1_tap`(Light), `w2_sap`(Light), `w3_phr`(Any), `w4_psm`(Light), `w5_sbg`(Heavy),
`w6_vdg`(Light), `w7_scc`(Any/Medium/Light), `w8_mbo`(Heavy/Medium), `w10_sni`(Any), `w11_ba1`(Heavy),
`w12_ba2`(Heavy), `Weapon_Bounce`(Any, has no entries). Bullet-type hit flashes on characters come from them:
`hitfle_e01` (flesh/cloth), `hitarm_e01` (armor), `hitshi_e01`, `hitsupshi_e01` (shields) [D].

## 8. Appearance (reached set, 160 classes) and placeholder drawing

| DisplayType | Reached | What it is [W] | 4b placeholder |
|---|---|---|---|
| Sprite | 79 | camera-facing quad, size Scale | billboard quad (MultiMesh), texture if it decodes, Tint × Alpha, blended as its texture says (R-Blend) |
| RotatedSprite | 13 | facing quad rotated by Rotation | same + rotation |
| Flat | 15 | quad fixed in the particle's frame, in its X–Z plane [L] | oriented quad, texture per R-SpriteTexture |
| Beam | 12 | quad stretched along the particle's Y, faces camera around that axis; `ScaleToVelocity` stretches with speed; `XOffset`/`XShorten` shorten from the tail (bullets' growing beam) | camera-aligned stretched quad, length = Scale × (ScaleToVelocity ? speed/60 : 1) × XShorten |
| Arrow | 3 | quad along the velocity | as Beam |
| Discus | 3 | flat disc facing the particle's Y [W]; the original spans it along the particle's Y and X, i.e. facing its Z [L] | oriented quad in the X–Z plane (not yet the original's plane) |
| Contrail | 14 | ribbon from the particle to its link | line/ribbon strip between linked pairs |
| OrientedContrail | 4 | ribbon in the particle's plane (`w8_mbo_p01` beam) | same |
| Geometry | 11 | an `M3GM` model (grenade, darts, SBG balls, warhead, shells) | the M3GM if the existing mesh decoder loads it, else a small box |
| Decal | 6 | projected onto the wall (`d__BULLETHOLE`, `d__GLASSCRACK`, `d__PHASEBURN`…) | projected onto the level: environment decals (§13 R-Decal), the ones impacts leave (§13 R-ImpactDecal) |
| Vector | 0 | | not reached |

**[R-Flare] Lens flares** (LensFlare 25 reached, 122 in all; `Presentation/LensFlares`). "A particle will fade out gradually
when sight of it is lost, then fade in as it's seen again" [W:OBD]. A sight ray (`CastView`: the sight geometry, glass lets it pass, and, as the drawn level culls back faces, a wall turned away from the eye stops nothing) from the eye of the frame being drawn (a cutscene camera's when the director shows one: the particles are drawn after it is placed) toward the particle, stopping LensFlareDistance units short (inferred: the wiki gives no meaning, the data is 0–10 units and
this lets a flare sit inside its lamp). Visibility moves over LensFlareFadeIn/OutFrames, 0 at once; a new flare starts seen or
hidden, without a fade in. Camera-facing flares (101 of 122) are drawn without the depth test, since the ray decides
(inferred; the surfaces around a lamp no longer cut its glow); flares fixed in space (rotating beacon beams) keep it, or they
would show through walls. Cost: one ray per flare every 4 frames, none behind the eye, at most 32 a frame. With more than 128 flares in front of the eye, each waits proportionally longer (flares in front / 32 frames), so the cap starves none. Before this rule the flares early in the list took the whole budget and the rest were never tested and stayed hidden: from level 3's top room, 297 of its 390 flares in front, the lock lights above its door did not show (playtest: "only one green light"). Most levels have over 128 flares, so most could lose lock lights from some views. Level 1 has 234 `env_lensflare11d`. d8 playtest (level 3: "the first console opened its floor's doors but the light on the top door did not come on; when I got there it was on"): the flares were tested from the follow camera's eye, by Konoko, while the console's shots (`cm_interpolate lock1`, `tophint`) showed the doors; and `tophint` stands 3 units behind the top room's outer wall, whose back the picture looks through, but the two-sided sight ray stopped there. Both fixed (the eye of the frame, `CastView`). Play-through 6 (level 18, "three consoles with red circles; their indication on the door works incorrectly"): the consoles' shot of the last door (`lastdoor_cam`, at (255.8, 13.3, 74.3)) stands 0.13 units in front of the closed face of another door; the view's near plane (0.5 units here, 2 in the original [environment.md]) clips that face, so the picture looks through it, but every sight ray met it and none of door 97's lock lights (`lastdoor1/2/3_locklight01`, red, then green one by one as the consoles are used) ever showed. The sight ray now starts at the near plane (near / cos of the angle between the ray and the view direction): what is clipped hides no flare. The original's own flare ray is not checked against the source (inferred from what its picture shows).

Other appearance bits reached: Invisible 37 (emitter shells: never draw), UseSeparateYScale 17, IsContrailEmitter 11 (§5.3), FadeOutOnEdge 7, ScaleToVelocity 6 [D]. All
TexGeom names exist as `TXMP`/`M3GM` except `w4_psm_e02` ("case", missing; it is a shell anyway) and the
`notfoundtex` placeholder texture used by 3 classes [D].

## 9. The reachable set [D]

Roots = `ONWC` slot classes; edges = emitter Class, CollisionEffect Effect, impact-table particles of every
ImpactType (all materials, impact parents included), attractor Class, any action parameter naming a class.
Script: `reach.py` (scratchpad); AE and vanilla give the **same 160 classes** (of 921).

| Weapon | Roots | Reachable | Damaging classes (action) |
|---|---|---|---|
| w1_tap | 5 | 27 | `w1_tap_p01` beam bolt (DamageChar) |
| w2_sap | 4 (+1 missing) | 23 | `w2_sap_p01` (DamageChar) |
| w3_phr | 5 | 18 | `w3_phr_p01` (DamageChar + Explode→DamageBlast) |
| w4_psm | 4 | 10 | `w4_psm_p01a` (DamageChar MinorKnockdown); `p01`/`p02` visual spirals |
| w5_sbg | 1 | 14 | `w5_sbg_p01` ball, 6× `w5_sbg_p04` fragments (DamageBlast Blownup), `w5_sbg_f05` (DamageChar) |
| w6_vdg | 2 (+1 missing) | 20 | `w6_vdg_p01` homing arc (DamageChar MajorStun) |
| w7_scc | 4 (+1 missing) | 24 | 10× `w7_scc_p00` darts (DamageChar), `w7_scc_p01` homing dart (DamageChar/DamageBlast) |
| w8_mbo | 6 | 23 | `w8_mbo_p01` (DamageChar MajorKnockdown) |
| w9_scr | 1 | 18 | `w9_scr_p01` warhead → `w9_scr_f01`, `w9_scr_p02a` (DamageChar) |
| w10_sni | 1 | 12 | `w10_sni_p01` homing, bouncing (DamageBlast) |
| w11_ba1 | 3 | 18 | `w11_ba1_p01` grenade (DamageBlast Blownup) + the w12_ba2 beam on primary fire |
| w12_ba2 | 1 | 8 | `w12_ba2_p01` (DamageChar MinorKnockdown) |

Shared: `hitfle/hitarm/hitshi/hitsupshi_e01/_p01` (8 hit flashes), 6 decals, `w1_tap_f0*/x0*` (w2_sap reuses the
pistol's impacts), `w5_sbg_f01/x01` (w7_scc), `w8_mbo_f01/x01` (w6_vdg), all of `w12_ba2` (w11_ba1).

**Events reached (class occurrences): all 15 that occur in the data** — Update 99, Lifetime 93, HitWall 29,
HitCharacter 22, Pulse 21, BackgroundFxStop 15, BackgroundFxStart 12, Start 11, Stop 10, Create 9, Die 9,
BrokenLink 8, Explode 6, DelayStart 2, DelayStop 1. NewAttractor is used by no class at all.

**Actions reached: 49 types** — FadeOut 86, MoveLine 72, AnimateToValue 62, EmitParticles 43, Die 38,
ImpulseSound 27, ImpactEffect 25, AnimateLinear 24, MoveResistance 23, MoveGravity 20, EndAmbientSound 20,
EmitDeactivate 20, AmbientSound 18, Hide 16, Show 14, Explode 14, Bounce 13, DamageChar 12, EmitActivate 12,
RotateY 10, CollisionEffect 10, DamageBlast 7, ColorInterpolate 5, DamageEnvironment 4, Chop 4, SetVariable 4,
MoveSpiral 4, Stop 4, KillLastEmitted 3, FindAttractor 3, AttractHoming 3, SetVelocity 3, SetLifetime 3,
EnableNow 3, StickToWall 2, DisableNow 2, AvoidWalls 2, EnableAtTime 2, SuperBallTrigger 1, AttractSpring 1,
RotateX 1, AnimatePingPong 1, StopIfBreakable 1, DisableAtTime 1, StopIfSlow 1, AnimateLoop 1, RandomSwirl 1,
AnimateRandom 1, RecalculateAll 1. Only AnimateToValue, FadeOut, ImpactEffect and MoveLine occur in every weapon.

SuperParticle 12 is built (hud.md §8 R-SuperParticle). **Used in the data, not reached by a weapon, built (D6):** RotateZ 10, MoveDrift 23,
SetTextureTick 4 (R-TextureFrame), GlassCharge 12, AttractGravity 3, SpiralTangent 1, KillBeyondPoint 1: no class of either set uses an
action the engine does not run. A lenient class that one day does logs one line per action (`particle action X is not
implemented; skipped in …`, once a run). **Never used by any class:**
AnimateAccelerated, ChangeClass, ExplodeLastEmitted, XXSoundVolume, XXXCreateDecal, RandomTextureFrame,
EnableAbove, EnableBelow, FloatAbovePlayer, StopLink, CheckLink, BreakLink. Not reached emitter kinds: Rate
Attractor; Position Cylinder, BodySurface, BodyBones; display Vector; DamageType 6 Pickup.

## 10. Rules we must define (summary)

| Rule | Proposal |
|---|---|
| R-TickOrder | Update → move → sweep/hit events → lifetime → emitters, particles in creation order, after characters move (spec §3.2) |
| R-EmitAccum | fractional-interval accumulator per emitter |
| R-EmitFirst | a Continuous emitter switched on (creation, EmitActivate) emits at once, then per interval [L] |
| R-Draw | Random/BellCurve drawn per read, from the world's seeded RNG; variable initials drawn at creation |
| R-MoveLine | no movement without MoveLine |
| R-PartGravity | g = 0.06 u/tick² × Fraction |
| R-Drag | `v -= v·Resistance·dt`, floor MinimumVelocity |
| R-Bounce | normal × ElasticDirect, tangent × ElasticGlancing, reflected |
| R-Spiral, R-AvoidWalls, RandomSwirl, AttractSpring | approximations; visual parity judged by eye |
| R-Prime | SuperBallTrigger primes the last ball if younger than FuseTime |
| R-LifetimeDie | particle dies after its Lifetime list unless the list extended it or its class is immortal; SetLifetime 0 = immortal |
| R-PartCollide | segment sweep (ray / sphere by CollisionRadius) vs level and bone spheres; earliest hit wins |
| R-OwnerSkip, R-OncePerChar | the shooter (the character whose weapon the chain comes from, passed to every child and effect whatever its HasDamageOwner: `w11_ba1_p01`, `w12_ba2_p01`, `w5_sbg_f05`, `w9_scr_f01` and `w9_scr_p02a` have none) is skipped for a particle's first 3 ticks and for good when its HitCharacter damage (or the Explode list that raises) is SelfImmune; SelfImmune spares the shooter; one hit per character unless CanHitMultiple |
| R-KBDir, R-KnockbackShared | knockback along shot / away from blast; melee knockback curve |
| R-BlastDist, R-BlastLOS | distance to nearest bone sphere; no LOS check (setting) |
| R-Overlay, R-KDSum | Normal hits = HitOverlay only; MinorKnockdown sum decays 0.95/tick |
| R-NoBlock | particles cannot be blocked |
| R-Impact | per component: impact chain outside, material chain inside; Any or equal modifier |
| R-WeaponParticles | slot particles persistent, attached to the weapon; event mapping §2.4 |
| R-MissingClass | missing classes inert + warning |
| R-Orphans | children outlive parents |
| R-AnimateRandom | AnimateRandom jumps to a new random value with probability Rate per tick (every tick from 60/s up) |
| R-Swirl | RandomSwirl (approximate): a sideways drift at SwirlSpeed whose direction turns by SwirlBaseRate + SwirlDeltaRate (°/s; the angle variable is in radians), decaying ×0.9 per tick; added to the drawn and collided position like MoveSpiral's offset |
| R-Instant | an Instant emitter that is on emits all its emissions at once up to its TurnOffTreshold (threshold 0 = one); without TurnOffAtTreshold one emission per tick while on. Emission count (not copies) counts toward the threshold; EmitActivate restarts the count |
| R-Cone | Cone and Inaccurate directions are uniform over the cap of the half-angle; CenterBias is ignored |
| R-AttractSelect | attractor candidates: living characters named by the Target (Characters: all but the shooter; Hostiles: other teams than the shooter's, everyone without a shooter; AllCharacters; EmittedTowards: the one an Attractor-direction emitter aimed it at; ParentAttractor; Link, Class, Tag not reached: none) whose chest sphere centre is within MaxDistance and MaxAngle of the particle's forward and, with DontAttractThroughWalls, in sight. Distance selector: nearest; Angle selector: smallest angle (below AngleSelectMin counts as equal), then nearest; AngleSelectMax/Weight unused (approximate). Chosen when the particle is made and again by FindAttractor every DelayTime; OnePerAttractor emits Copies per candidate (AtLeastOne: one straight when none) |
| R-Homing | AttractHoming turns the velocity and the frame toward the attractor's chest by at most TurnSpeed per tick, speed kept; PredictPosition leads by the target's last-tick motion × time to reach it; HorizontalOnly turns about world up only |
| R-Spring | AttractSpring (approximate): velocity += AccelRate × (distance − DesiredDistance) per tick toward the chest (away when nearer), capped at MaxAccel; rates per second ÷ 60 |
| R-AvoidWalls | (approximate) every tick a ray SenseDistance ahead along the velocity; on a wall the velocity and frame turn about velocity × normal at TurningSpeed (axis and rate kept in AxisX/Y/Z and CurrentAngle); with nothing ahead the rate falls by TurningDecay (°/s²) per tick, at once without one; TimeUntilCheck unused |
| R-SurfaceGap | a particle that hits a wall is moved to the hit point 0.05 units off the surface, so its next sweep starts in front of it; a CollisionEffect/ImpactEffect without a hit this tick uses the particle's position with world up as the normal and the Default material |

## 11. Test oracles [D]

Values straight from the data (seconds/u·s⁻¹ converted to ticks/u·tick⁻¹):

| Case | Expected |
|---|---|
| `w1_tap` shot | `w1_tap_e01` Pulse → 1× `w1_tap_p01`, speed 900 u/s = **15 u/tick**, Cone 0.1°, lifetime 30 s = **1800 ticks** (max range 27,000 u); HitCharacter: damage ∈ [8, 10], knockback ∈ [0.6, 1.7], type Normal, owner immune, then Chop (no Die event); HitWall: env damage 13, ImpactEffect `w1_tap` Light, Chop. Beam shortening 1 → 0 in 0.044 s (≈ 2.7 ticks) |
| `w2_sap` shot | 850 u/s = 14.17 u/tick, Inaccurate base 4°; damage 3–4, stun 1, knockback 0.65–0.75 |
| `w8_mbo` bolt | 6000 u/s = **100 u/tick**, lifetime 0.75 s = 45 ticks (range 4500 u); damage 60–80, stun 40–60, knockback 30–40, MajorKnockdown, CanHitMultiple; env 50 then StopIfBreakable |
| `w5_sbg` ball | 150 u/s = 2.5 u/tick, MoveGravity 0.5, spin 360°/s, Bounce 0.64/0.713, StopIfSlow 8 u/s, lifetime 30 s; Explode: blast r 10, damage 30–32, stun 30, KB 25, Blownup, **not** self-immune; 6 fragments `w5_sbg_p04` on a 45° ring at 50 u/s, each blast r 40 same damage |
| `w11_ba1` grenade | 160 u/s, Inaccurate 5°, gravity 0.3, lifetime 10 s; explodes on wall, char or lifetime: blast r 20, 12–30, stun 20, KB 20, Blownup |
| `w3_phr` bolt | speed variable 0 → 10000 at 3000 u/s² (after 1 s: 3000 u/s); hit: damage N(10,1), stun 10, KB 3–5, then Explode: blast r 15 damage 10 |
| `w6_vdg` arc | emitted toward attractor at 500 u/s, life 0.15 s = 9 ticks, homing 2000°/s; Explode: damage 1, stun 200 ticks, KB 15, MajorStun |
| `w7_scc` spread | 10 `w7_scc_p00` darts on a 9° ring at 250 u/s, damage 3, KB 1, drag 5 to min 15 u/s |
| `w4_psm` stream | while firing: `w4_psm_p01a` every 0.25 s = 15 ticks at 300 u/s (5 u/tick), damage 4, stun 60–120, MinorKnockdown; visual spirals every 0.05 s = 3 ticks |
| `w12_ba2` beam | `w12_ba2_p01` every 0.04 s = 2.4 ticks at 700 u/s, damage 2–8, KB 0.5, MinorKnockdown; beam on for 0.71 s |
| Emit accumulator | Continous 0.04 s over 60 ticks emits exactly 25 |
| Decoder | 921 classes decode in both sets; field-by-field equal to OniSplit XML; the reachable set has 160 classes, 4 missing references |
| Damage factor | Konoko hit by `w6_vdg_p01`: stun 200 × (1 − 0.5) = 100 ticks |

## 12. Rules added while implementing (milestone 4b)

The particle engine as built (`src/OniNextgen.Simulation/Particle*.cs`, `ShotDamage.cs`; `game/src/ParticleView.cs`).
The rules of §10 are implemented as stated there; these are the ones running the data added, tagged **[R]**.

- **R-Units.** A class converts every parameter once, at load, by the unit class of its field (§2.1): time s → ticks,
  rates per s → per tick, angles degrees → radians (angular rates per tick), speeds u/s → u/tick; distances and
  lens-flare/decal frames unchanged. A variable reference is converted at its read site with the same factor. Lifetime
  0 = immortal.
- **Int16 values are filler.** Value kinds 1/2 occur only as zero filler after an action's last input (2705 slots per
  set; OniSplit drops them) and read as no input (= 0).
- **R-ParticleCap [R].** At most 4096 live particles (`CombatSettings.MaxParticles`); a creation beyond it is dropped and
  counted (overlay, range check); weapon slot particles are never dropped. Measured: real fire peaks at 1079 live
  particles (a w9_scr warhead's smoke and blast), the heavy-fire range run at 290; nothing was ever dropped.
- **R-ShotGeometry [R].** Particles collide with every level quad except NoCollision, Ghost, Invisible and the
  StairsUp/StairsDown portal panels (mask 0x280E): drawn walls, floors, treads, consoles and crates stop shots;
  invisible character blockers and ramps let them through. The character collision mesh is unchanged. The hit returns
  the level texture of the triangle (no TXMP prefix, exact case): the DBMT texture → material table is case-sensitive
  (258 names occur twice in different case with different materials).
- **Wall sweeps are rays.** Every reached wall-colliding class has CollisionRadius 0; CollisionRadius applies only to
  characters (`w9_scr_p02a`, r 20).
- **R-MuzzleSweep [R].** A shot emitted by a weapon slot sweeps its first tick from the grip (the fist bone) to its
  position, so a muzzle poking through a thin wall (w3 7.4, w8 9.0 units ahead of the hand) hits the wall's near side.
- **Weapon events per slot.** Start goes to each slot of the firing mode after its own DelayBeforeFiring (the WMC's
  charge-up at 0, its beam at 75), Stop when firing ends; only shot slots turn toward the aim point. `w12_ba2` fires
  nothing that hurts (never placed or carried).
- **Self-damage is real.** The SBG's blasts and fragments and the scram cannon's darts are not self-immune (§6): a
  w5_sbg ball exploding at a partner 4 m away hurts the shooter with its fragments (blast radius 40) and blows her up,
  which drops her gun (R-Drop). Kept as the data says; noted for the feel review.
- **Placeholder drawing (R-BeamLength) [R].** Every quad-shaped display type (sprites, rotated sprites, flats, discs,
  beams, arrows, contrail segments) is a unit quad in its texture's `MultiMesh`, transforms computed on the CPU,
  blended as the texture says (R-Blend), tint × alpha; geometry is a `MultiMesh` of its M3GM (a small box when it does not load); decals are
  §13's, lens flares §8's R-Flare. A ScaleToVelocity beam is Scale × speed (u/tick) ÷ 10
  long (w1's bolt 30 units, judged by eye), spans [XOffset, XOffset + 1] lengths along its axis, XShorten pulls the tail
  in. Measured: 1290 drawn quads hold 120 FPS; the heavy-fire screenshot draws 220 quads in 8 draw calls.
- **R-Blend [inferred].** PAR3 has no blend field in its flags or appearance, so a quad-shaped particle takes its blend from its
  texture, as decals and level quads do: TXMP `0x400` AdditiveBlend adds, anything else is normal alpha
  (`Presentation/ParticleBlend`). That the original's particles follow the flag is inferred, not seen; the art agrees: the
  additive textures are opaque flames and flashes on black, the others carry their shape in alpha, and smoke's RGB is near black
  (`smoke` 9,9,9), which only alpha can show. Both sets, level0 and every level, 835 quad-shaped classes with a TexGeom: **462
  additive** (fire, flashes, hit sparks, glows), **144 alpha** (smoke, steam, fog, dust, rain, snow, shells, glass, bugs,
  and `point`, the sparks' round dot, 53 classes), 95 name a texture that exists nowhere (kept additive, a white quad as before),
  134 `notfoundtex`, an opaque near-white placeholder, 131 of them Invisible and never drawn (`env_peak_e01`, `env_elec_p05` and
  `w7a_scc_p05` draw it). `goo` (`env_vat_e01`) is the one opaque alpha texture: a solid vat surface. Frames of a TXAN carry
  their first texture's flag in every level file of both sets (a scan of the TXAN links; its only two mismatches, vanilla's
  `readout` and `cumulous`, point at wall textures and look like false hits of the scan, not frames), so an animation keeps one mode.
  **Order.** The batches stay one per texture, so the mode costs no extra draw call. Inside an alpha batch the instances are
  sorted farthest first every frame (a multimesh draws in buffer order). Measured in `--impact-storm=40` on level 1 (Debug build, load average over 100): 115
  alpha quads of 850 drawn, 0.012 ms a frame, 14 draw calls; the bound if all 2900 of the heavy case were alpha is 3.2 ms
  (`ParticleBlendTests`, same conditions). Each alpha batch stands at its quads' mean depth among the others through `sorting_offset`
  (its mesh box is centred on the world origin; sign and priority checked in a small Godot scene). Alpha then additive
  through render priority 1 and 2, both after the level's see-through surfaces and decals (0). Known limits: quads of two alpha
  textures never interleave, the nearer batch covers the farther as a whole; a glow is never dimmed by smoke in front of it;
  smoke behind glass is not tinted by it. Nothing here touches the simulation.
- **R-SpriteTexture [L] (playtest 3).** A sprite drawn in its particle's own frame spans two of the particle's axes,
  the texture's U growing along the first and its V — from the image's top row (v = 0) to its bottom row — along the
  second. Flat: U along the particle's +X, V along its +Z, so the **image top lies toward the particle's −Z**
  (`Presentation/SpriteAxes.cs`; Godot's unit quad has v = 0 at its +Y, so `ParticleView` lays the quad's Y along −V).
  Before the fix the quad's Y ran along +Z: every Flat texture was mirrored top to bottom, and level 1's training
  arrows (`arrow` PARTs `t1`–`t16`, an arrow pointing to the image top) pointed against the dash track. The level
  confirms the rule: with the PART header rotations (`LevelObjects.Transform`), every arrow's image top points at the
  next marker of the run (from `obj_start` beside `t17` down to `t1`, then `obj_end`), cosine ≥ 0.89 in both sets
  (`SpriteAxesTests`). The other Flat textures (lens flares, muzzle flashes, ripples, the objective ring `scan`,
  clouds, glass shards) are radial or random, so the flip does not show on them (screenshots of the objective rings
  and a w3 shot, playtest 3). Discus (span along Y and X [L]) keeps its placeholder plane; Arrow mode (span along Y
  and Z [L]) is still drawn like a beam.
- **R-TextureFrame (inferred from the data, playtest 4).** A sprite's texture may be animated (textures.md, Animation). Its clock:
  **a class with HasTextureStartTick runs from the particle's birth** (`Age`, plus what SetTextureTick last set), so an explosion
  starts on its bright first frame; `fireball`, whose 24 frames run bright to burnt, shows this needs a birth clock. **A class
  without it has nowhere to keep a start and follows the clock all particles share** (`ParticleWorld.Ticks`, inferred): 14 of the classes below, among
  them `env_bug2_p01`, `w3_phr_p06`, `w5_sbg_p02` and `mad_f04`. Random start and the held random frame (`0x100`) use a number from the particle's
  id, whichever clock, so nothing is drawn from the world's generator and the state hash cannot change. Measured, both sets: 82 of the 921 classes draw a sprite with an animated texture (plus `elec_geo`, `elec2_geo` as geometry): 34 play it,
  45 (`0x100 | 0x4000`) hold one random frame, so `h2h_dust`, `hit`, `w1_flash1`, `env_steam` and `glass_shard` vary from particle to particle and do not
  animate, and 3 hold frame 0.
  **Drawing.** An animated texture stays one batch, one material and one draw call. Its frames are the layers of one `Texture2DArray` (same
  size in all the data, own mipmaps, no bleeding between frames), one spatial shader per depth mode is shared by all, and a
  particle's layer travels in the `MultiMesh` instance's custom data: 4 more floats an instance, in animated batches only. Plain
  batches keep their `StandardMaterial3D` and stride; so do textures that hold frame 0 (`debris`, `steam1`). The arrays are
  made by `Prewarm`, with the other batches; every animated texture of AE level0 together would be 16 MB with mipmaps. Cost: `--impact-storm=30` in
  level 1, before and after, about 1180 particles: 11 particle draw calls, 367 in the frame, process and physics times the same within noise (load average 21–45,
  so only indicative). Choosing the frames of 2900 particles takes 0.1 ms (same load). Tests: `TextureFrameTests`.
- **Batches are created when Play starts.** `ParticleView.Prewarm` creates the batch of every class that has art (texture
  upload, material, `MultiMesh`, geometry mesh; decals and vectors have none) before the first tick, with the instance
  hidden until it holds a particle, so no GPU resource is created in the middle of a fight; the first shot of each
  weapon no longer stalls the frame rate. Godot still compiles a material's shader pipeline on its first draw.
- **The tunnel test (range check).** For every live wall-colliding particle that did not hit a wall this tick, the
  segment from where it was drawn last tick to where it is now is cast against the level; any hit is a particle that
  crossed a wall. Slot particles and particles locked to their link are skipped. 0 in all 22 range runs.

## 13. Environment particles and breakable glass (milestone 5a)

The level adds its environment particle classes to the weapons' library (`LevelData.Particles`; the classes of every
PART object, ONLV ENVP element and OBOA object particle, plus `glass_shard`; level-objects.md §5.2, §6).

- **Lenient environment classes [R].** A class only the environment reaches that uses an action the engine does not run
  loads with a warning and that action skipped (a weapon class still fails the load, §9); since D6 no class in the data
  does. Measured warnings, both sets (beyond the weapons' own missing classes): level 1 — `d_WH_DCTRBLUEMON`,
  `d_WH_DCTRFIBGLAS`, `d_WH_DCTRSIGN1` do not exist (PART classes: those particles stay inert). Level 1 reaches 202 classes (weapons 160) and has 514
  environment particles (456 PART, 58 ENVP; 47 PARTs wait for `particle <tag> create`); level 2 182 classes, 185.
- **Environment damage [R-Glass].** DamageEnvironment breaks the wall piece the particle hit (any damage); a DamageBlast
  with its DamageEnvironment input set, the blast of a placed particle's Explode list (the scripts' `charge_*`; level-objects.md §6 R-ChargeGlass) and GlassCharge break every pane their sphere touches; StopIfBreakable on a
  breakable piece (broken or not) skips the rest of the hit list, so the particle flies on through the broken pane
  (`w8_mbo`). A broken pane emits `glass_shard` particles: cells of 15 units, 5 shards each at random points (the
  original at full detail), a random velocity up to 10 u/s, and a blast pushes them off the pane at 12 u/s away from its
  side. Level 1's 18 shooting targets (6 × 6 units) shed 5 shards each.
- **Environment decals [R-Decal] (playtest 4).** A Decal-class environment particle (PART object, ENVP element, object
  particle) is drawn as its texture projected onto the level (`DecalProjector`, `DecalSurfaces`; game `DecalView`), shown
  while its particle lives, so `particle <tag> kill`/`create` hide and show it. The rectangle lies in the particle's X–Z
  plane, 2 × DecalScale (PART 0x96 / ENVP) × the class's Scale units (every placed decal class has Scale 1 except
  `d__PHASEBURN2`, 2..3); it is laid along the particle's −Y onto every drawn quad that is not NoDecals and faces its +Y
  within DecalWrapAngle (60° or 120° in the data), clipped to the rectangle and to one larger half size in front of and
  behind it, lifted 0.25 units off the quad. Texture: U along −X and V (image top → bottom) along −Z, i.e. upright and
  readable seen from +Y with +Z up — the opposite of a Flat sprite; the wall decals checked (levels 1, 2, 10, 19) all have their +Z up, and level
  1's room signs (`d_WH_DCTRCT1`–`7`, "6 БЛОКИ") read correctly only this way (screenshots `block-before`/`block-after`,
  playtest 4). Colour: the texture × the baked vertex light under each corner (white with DecalFullBrightness) × Tint ×
  Alpha; additive when the texture has AdditiveBlend, else alpha-blended. Measured, both sets: 560 decal placements in
  levels 1, 2, 4, 6, 8, 10, 19 (none elsewhere); 26 find no surface (L2 8 light switches, L6 1, L10 4, L19 13): their +Y
  points into the wall they sit on, so they draw nothing (whether the original projects both ways is unknown; one way
  keeps every drawn decal unmirrored). Projection costs 2–12 ms per level after a 1–24 ms surface index.
  **Level 1's training squares:** 24 `d_WH_DCTRBND` bands (13 × 2.5, additive red/yellow lines, three squares of eight)
  mark the lesson zones on the floor; the block lesson's square frames `trigger_volume_46` (`train_block2` on entry,
  `block_path` on exit), the zone where `dum_train_block` fights back (scripted-characters.md). Before this rule no decal
  was drawn, so the squares and the room signs were missing (playtest 4).
- **Impact decals [R-ImpactDecal] (D6).** What the impact table's Damage entries leave: `d__BULLETHOLE` (w1, w2 on Solid), `d__BULLETMBO`
  (w8), `d__PHASEBURN` (w5, w11), `d__PHASEBURN2` (w7), and on Unbreak_Glass `d__GLASSCRACK` and `d__GLASSMBO`; breakable glass has none
  (it breaks), characters neither, and a blast in mid-air finds Default, so no scorch. The decal lies on the hit surface, +Y along the
  normal and upright as R-Decal reads it, whatever the entry's Orientation and Location (all 0 and 4 but one; Decal1/Decal2 are false/true
  everywhere, unexplained). Its rectangle's half side is the class's Scale (0.38–0.45 units for a hole, 8–16 for a scorch), its alpha the
  class's; each random range is fixed per decal from its id, so nothing is drawn from the world's generator. MaxDecals [W: "takes to
  fade after it reaches the maximum"]: past 100 of a class (all six have 100) the oldest fades over DecalFadeFrames (600 a hole, 60
  `d__BULLETMBO`, 6000 a scorch). Ours: a decal with a lifetime (only `d__BULLETMBO`, 0.8 s) fades the same way when it ends; at
  `CombatSettings.MaxImpactDecals` (256, fading ones included) the oldest goes at once, since long fades would pile up under steady
  fire; a decal on a switchable piece (a door) goes when the piece hides. Before this rule every hole was an immortal invisible particle,
  and a long firefight would have filled the 4096-particle cap.
  **Drawing (`Presentation/ImpactDecals`, `DecalView`).** One mesh per texture and brightness: at most 5 extra draw calls however many
  decals. At most 8 projections a frame; the mesh is rebuilt only when a decal arrives or goes or a fade moves one of 64 steps.
  Measured on level 19 (256 decals, 6548 triangles; AE, load average 25): a frame of 8 projections 0.72 ms (median), full rebuild 0.52 ms, a
  frame with no change 0.04 ms (`DecalRealDataTests`). `--impact-storm=N` (N shots a second through the real path) prints particles,
  decals and the worst decal sync each second. Run in level 1's first big room (`--impact-storm=30`, the fighter invincible; 30 shots a
  second, mostly w2, for 25 s): 1173 live particles (234 of them lamps' flares, nothing dropped) with the full 256 decals (819 triangles), worst decal
  sync under 1 ms but for single 8–16 ms frames, 76–120 FPS (windowed, machine load average 14–17, so only indicative). At 40 shots a second with
  a grenade in every five, 2900 particles made the physics tick take 50 ms and the frame rate spiral down; paused, the same scene drew at
  102 FPS, so the limit there is the particle step, not the decals.
  Measured again on the release export (2026-11-04, M1 Max, headless, one tick a frame, load average 12-17 from a game being played, so
  indicative; no GPU cost in these): at 30 shots a second about 1800 live particles, the tick 5-6 ms median, 11-15 ms at its worst each second;
  at 90 a second about 2500-2900, 14-19 ms, up to 53 ms; the particle step is nearly the whole tick. Timed by class at 30 a second:
  `w11_ba1_f03`, the grenade's 75 shrapnel, 3.7-4.4 ms of it, about 50 microseconds each and 40 KB a tick; 420 force field particles
  0.23 ms. Shrapnel collides with walls every tick, so that is most likely the cost of a ray through Godot's physics (`GodotCollisionWorld.Cast`; inferred, the ray was not timed alone); bullets
  mostly hit within a few ticks. Asking the world for its space state once did not change it. The view's frame (sorting and frames included)
  0.7-1 ms. A firefight stays far below this: 476 shots in the busiest fight sweep run, 11 minutes of game time.
