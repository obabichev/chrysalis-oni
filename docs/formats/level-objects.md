# Level objects (doors, consoles, trigger volumes, scenery, particles, glass)

Survey for milestone 5a (spec `docs/superpowers/specs/2026-10-20-milestone5a-scripting-design.md`, §3.2). It covers
the level objects scripts drive: `DOOR`, `CONS`, `TRGV` (and briefly `TRIG`, `TURR`), `FLAG`, `FURN`, `PART`, the
animated scenery of the level's `OBOA` array, the environment-particle array `ENVP`, the object→quad map `ONOA`,
the script quad groups of `AKEV` and breakable glass. The OBJC list container and the 0x24-byte object header are
in `characters.md` (§ OBJC); quad flags, the quad groups and the start-script rule in `collision.md` (§1, §3, §4.1);
particle classes and events in `particles.md`; character placements in `characters.md`.

Evidence tags: **[W]** oni2.net wiki, **[O]** OniSplit (its XML export and its object/instance readers), **[D]**
measured on the data (our Python decoding of `levelN_Final.dat/.raw` of both sets, OniSplit XML of AE/vanilla level 1
and AE level 2), **[B]** the level scripts (`IGMD/EnvWarehouse`, `IGMD/manplant`), **[L]** behaviour read from the
original engine (described in our own words), **[R-…]** a rule we define. Units: 1 unit ≈ 10 cm, 1 tick = 1/60 s.
Offsets of OBJC objects count from the object's type tag (as in `characters.md`); offsets of instances include the
8-byte instance header.

**AE = vanilla for every object here [D].** All DOOR, CONS, TRGV, FLAG, FURN, PART, TRIG and TURR records of all 14
levels are byte-identical between the sets (only some CHAR records differ, levels 8 and 18); OBOA, ENVP, ONOA and the
AKEV quad groups of levels 1 and 2 are identical too. The only difference found: vanilla's AKEV door-frame array
(AKDA, 0x48) has one entry per `_DOOR_FRAME` quad (L1 101, L2 26), AE's is empty (§2.5). The level scripts of level 1
are identical; level 2 differs only in `manplant_cutscene.bsl` (cutscene lines, not object commands).

**Packing.** OBJC object data is packed with no alignment: strings are fixed `char[63]`/`char[32]`, so the fields
after a class name sit at odd offsets (0x63, 0x65 …). Each record is then padded to a multiple of 4.

## 0. Counts

| Level | DOOR | CONS | TRGV | FLAG | FURN | PART | TRIG | TURR | OBOA used (doors / animated) | ENVP | AKEV groups (quads) |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 `EnvWarehouse` | 97 | 21 | 80 | 146 | 393 | 456 | 3 | 0 | 148 (131 / 17) of 180 | 58 + 2 | 37 (987) |
| 2 `manplant` | 27 | 17 | 28 | 104 | 196 | 152 | 21 | 7 | 37 (29 / 8) of 69 | 33 | 4 (140) |

All levels [D] (AE = vanilla): DOOR 97/27/56/14/44/52/30/44/67/6/12/59/51/43, CONS 21/17/11/7/17/14/14/10/11/0/0/15/21/12,
TRGV 80/28/37/44/51/103/42/69/30/87/20/80/70/46, TRIG 3/21/–/–/23/47/–/–/56/–/7/29/93/12, TURR –/7/–/–/–/13/–/–/12/–/3/10/17/2
for levels 1, 2, 3, 4, 6, 8, 9, 10, 11, 12, 13, 14, 18, 19. Record sizes: DOOR 252, CONS 328–480 (event list), TRGV 352,
FLAG 172, FURN 116, PART 160, TRIG 124–160, TURR 144 bytes.

## 1. What our code reads today

- `src/OniNextgen.Formats/Templates/Objc.cs` parses any OBJC list (type, id, editor flags, position, rotation, raw
  bytes); `PlacedObjects.cs` decodes WEAP and PWRU, `CharObject.cs` CHAR. No DOOR/CONS/TRGV/FLAG/FURN/PART reader.
- `Templates/Akev.cs` + `Domain/LevelLoader.cs` read the two quad-group IDXA (AKEV 0x30/0x34) into quad → group.
- `Domain/LevelStartScript.cs` applies the literal `env_show` statements of `main()` before its first `sleep`;
  `LevelCollisionBuilder.Build` then drops only the **Invisible** quads of hidden groups (level 1: quad 927).
- `LevelGeometryBuilder.NotRendered` skips Invisible, Ghost, StairsUp, StairsDown; `LevelCollisionBuilder` excludes
  `NoCollision` quads from both the character mesh and the shot mesh. Consequences today: every door is drawn
  closed (its baked slab) but is walk- and shoot-through; the 101 (L1) / 26 (L2) `_DOOR_FRAME` marker quads are drawn;
  console screens are not drawn (they are not in the environment); no OBOA, ENVP or ONOA is read.
- `game/src/LevelBuilder.cs` builds one mesh per material from the whole AKEV; nothing is per-object.

## 2. Doors

### 2.1 DOOR object (252 bytes) [O, D: all fields of all 97 L1 doors match OniSplit's XML in both sets]

| Offset | Type | OniSplit | Meaning |
|---|---|---|---|
| 0x0C | float[3] | Header/Position | Door position: floor point at the middle of the doorway; **the proximity test measures to this point** [L] |
| 0x18 | float[3] | Header/Rotation | Degrees; doors use Y = 0, 90 or 180 only (L1: 58 × 0°, 39 × 90°) |
| 0x24 | char[63] | Class | DOOR class name (level0 `DOOR<name>`) |
| 0x63 | uint16 | DoorId | Script id (`door_lock 15`); L1 1–110, L2 1–27, unique per level |
| 0x65 | uint16 | KeyId | 0, except L2 doors 3 (2), 11 (1), 20 (1) and one L13 door; keys are never given in the shipped game (only the unused data-console system grants them) [L] → **ignore** |
| 0x67 | uint16 | Flags | 0x1 InitialLocked, 0x4 InDoorFrame, 0x10 Manual, 0x80 DoubleDoor, 0x100 Mirror, 0x200 OneWay, 0x400 Reverse, 0x800 Jammed, 0x1000 InitialOpen (unimplemented in the engine [L]); 0x2 Locked, 0x20 Busy, 0x40 TestMode, 0x2000 GiveUp are runtime |
| 0x69 | float[3] | Center | Doorway centre = position + (0, 16.5 or 22.5, 0); used only to find the door frame |
| 0x75 | float | SquaredActivationRadius | 900 (= 30 units) for all but one L1 door (id 101, 225 = 15 u); other levels up to 5625 |
| 0x79 | char[63] | Texture1 | Optional panel texture override (`_door _wh_con5`, the console-numbered doors); editor drawing only — in game the panels use their baked textures |
| 0xB8 | char[63] | Texture2 | Second panel's override |
| 0xF7 | uint16 + events | Events | Event list (§3.2); **empty on every door of every level** [D] |

Flag combinations: L1 0x4 ×24, 0x85 ×18, 0x84 ×16, 0x104 ×12, 0x5 ×10, 0x15 ×10, 0x115 ×6, 0x105 ×1 (45 initially
locked, 16 manual — all manual ones also initially locked, 34 double); L2 0x4 ×10, 0x14 ×7, 0x15 ×7, 0x84, 0x10, 0x95.
Header editor flags: every door has 0x8 Gunk (its closed geometry is baked into the environment) [D, L].
Classes: L1 `wh_door1side` 49, `wh_door1dbl` 18, `wh_door2dbl` 16, `wh_door2up` 6, `no_2` 5, `wh_door4` 3;
L2 `MP_sgl03` 23, `MP_sgl02` 2, `MP_sgl01` 2.

### 2.2 DOOR class (level0, 128 bytes) [O, D]

| Offset | Type | Meaning |
|---|---|---|
| 0x08 | link[2] | OFGA geometry (panel 1, panel 2; the second is always empty: double doors reuse panel 1 rotated) |
| 0x10 | link | OBAN open/close animation |
| 0x14 | float | AI sound muffle fraction (OniSplit `AISoundAttenuation`; 0.5 everywhere): a noise that passes the door while it is not open has its path length × 1 / (1 − muffle), so 0.5 doubles it; above 0.99 nothing passes [L] |
| 0x18 | uint32 | AI sounds allowed through while not open: 0 all, 1 "shouting" (danger, melee, gunshot), 2 gunshot only, 3 none [L] (2 in every class) |
| 0x1C | uint32 | AI sound type the door makes when it opens (0xFFFFFFFF = none; only `sbdoor04swing`: 1 interesting) |
| 0x20 | float | AI sound radius (100) |

Measured in 5b-1 (`AiNoiseRealDataTests`, both sets): levels 1–4 use 21 door classes, all gunshot-only at muffle 0.5;
of every DOOR class in level0 and the level files only `sbdoor04swing` makes an AI noise (interesting, 100).
| 0x24 / 0x44 | char[32] ×2 | Open / close impulse sound (`door2_shrt` for all L1/L2 classes; `door3_shrt` for some others) |

### 2.3 OBAN object animation [O, D; layout verified on `OBANsmall_anim`, `OBANmed_anim`]

0x14 uint32 flags (0x1 loop, 0x2 ping-pong, 0x4 random start, 0x8 autostart, 0x10 *localized* — OniSplit calls it
`ZAxisUp`), 0x18 float[12] initial transform, 0x48 float[12] base transform, 0x78 int16 FrameLength (unused by the
playback [L]), 0x7A int16 frame count, 0x7C int16 **half-stop frame** (the door's open frame), 0x7E int16 key count,
0x80 keys of 32 bytes: quaternion (x, y, z, w), translation float[3], int32 frame. Every door animation of level0
has 101 frames, half-stop 50, 21 keys every 5 frames, a constant rotation and a linear translation out and back [D]:

| OBAN (door classes) | Panel travel at frame 50 (units, animation space) |
|---|---|
| `small_anim` (wh_door1side, wh_door3dbl) | 29.483 along x |
| `HA_small2_anim` (wh_door1dbl) | 14.480 along x |
| `med01_anim` (wh_door2dbl) | 21.752 along x |
| `med_anim` (wh_door2up) | 42.0 along y |
| `4_anim` (wh_door4) | 48.0 along y |
| `no_2_anim` (no_2) | 32.267 along y |
| `MP_sgl03_anim` (MP_sgl03, CM_1/2, no_1) | 26.525 along y |

Playback [L]: one frame per tick (the "frame length" field has no effect); between keys translation and rotation are
interpolated linearly; the frame's matrix is translate·rotate; for localized animations it is converted from the
modelling tool's Z-up frame and then applied after the object's own transform (OBOA `Transform`).

### 2.4 Door panels: OBOA (ONLV 0x4C) [O, D]

The moving panels are not OBJC data: they are entries of the level's object array `OBOA` (ONLV link at 0x4C). Header
0x1E uint16 count, elements of 240 bytes from 0x20:

| +Off | Type | Meaning |
|---|---|---|
| 0x00 | link | M3GA geometry array |
| 0x04 | link | OBAN animation (empty for door panels) |
| 0x08 | link | ENVP particles attached to the object (L1 `object_truckcab`: two `headlight01`) |
| 0x0C | uint32 | Flags: 0x200 in use, 0x400 no collision, 0x800 no gravity, 0x1000 face collision |
| 0x10 | int32 | Door-frame quad (`DoorGunkId`): AKEV index of the door's `_DOOR_FRAME` quad, 0 for the second panel |
| 0x14 | int32 | Door id; second panel of a double door = id + 4096 (`object_door_4097`) |
| 0x18 | uint32 | Physics: 0 none (doors; also L14's scanner, ids 51–59, and L4's bridges, 991–992), 3 animated (scenery). Every in-use slot but a door panel (script id 65535) is scenery `obj_create` makes (play-through 5: we made physics-3 slots only, so level 14's scanner never moved) |
| 0x1C | int32 | Script id (65535 for door panels) |
| 0x20 / 0x2C / 0x3C | float[3], quat, float | Position, rotation, scale |
| 0x40 | float[12] | Transform (4×3, row-major; includes the +90° X turn from Z-up modelling space) |
| 0x70 | char[64] | Name (`object_door_1`, `object_ForkLift01`) |
| 0xB0 | 64 B | Runtime |

L1: 180 slots = 131 door panels (flags 0x1200: 97 doors + 34 second panels), 17 animated scenery (0x200), 32 unused
(flags 0). L2: 69 = 29 panels, 8 animated (`blender01–08`, 6 of them 0x600 no collision), 32 unused. Example
(L1 door 1, double): panels at (−644.5, 16.51, −753) and (−659.5, 16.51, −753), frame quad 31976.

### 2.5 Closed doors are environment quads [D, L]

Each door owns AKEV quads whose AGQG object id (+0x34) is `3 << 24 | object id` (also listed by ONOA, §5.3): L1 786
quads (6 per single panel, 12 per double door, textures `_DOOR _WH_1SIDE`…), L2 218. **In the data they are flagged
`NoCollision | NoDecals`** (L2: 8 also NoCharacterCollision, 4 glass panels Transparent). The engine [L]:

- At level start (and on reset) every door is closed: its quads lose `Invisible` and `NoCollision` → drawn **and solid
  for characters, objects and shots** (quads that also have NoCharacterCollision stay passable for characters).
- When it opens, its quads get `Invisible | NoCollision` and the two panel objects (OBOA by door id / id + 4096) are
  created and animated; when it has fully closed again the panels are deleted and the quads restored.
- The double door's second panel follows the first panel's animation turned 180° (Y and Z); `Mirror` swaps which panel
  is turned.
- Door frames: the `_DOOR_FRAME` quads (flags DoorFrame | Transparent | TwoSided | NoCollision; L1 101, L2 26) are
  editor markers. Vanilla's AKDA (52 bytes: +0 quad index, +4 box min, +0x10 box max, +0x1C centre = the DOOR's
  `Center`, +0x28 facing rad, +0x2C width 30, +0x30 height 33) lists exactly these quads; AE's AKDA is empty. The
  engine never draws any quad with the DoorFrame, Ghost, StairsUp or StairsDown bit [L].

### 2.6 Behaviour [L]

- **Proximity (every tick, per door).** Skipped while the door is closed and Manual, or Jammed, or Locked (unless
  OneWay or it has a key id). Otherwise every living character is tested: 3-D distance from the character's location
  (floor point) to the door position < √(SquaredActivationRadius); the first that may open it (not locked, or OneWay
  from the allowed side — the side is the door plane through its position, facing its rotation, flipped by Reverse)
  opens it. If nobody qualifies and the door is open and not busy, it closes.
- **Timing.** Opening plays frames 0 → 50 (50 ticks); once frame 50 is reached the door stays open at least 180 ticks
  (3 s, fixed); after that it closes as soon as nobody qualifies; closing plays 50 → 100 (50 ticks) and then the
  quads become solid. Opening a closing door (or closing an opening one) continues from the mirrored frame.
- **Blocked panels.** If a panel is held up by something for 90 ticks the door reverses (and ignores proximity for
  180 ticks); after 420 ticks blocked while opening it stops colliding until fully open. Dropped weapons and power-ups
  never block panels.
- **Manual doors** open only through the action key: among closed doors within radius whose position is within 80° of
  the character's facing (from the pelvis), prefer one she can open, then the most frontal; success plays the
  `door_success` event sound, a locked one `door_fail`. Automatic doors she can open ignore the key.
- **AIs on a route (5b-2, `NavMover`) [L].** An AI walking a route whose next crossing has a door that is closed
  walks to the door's wait point (on its side, in line with the doorway, half the door's thickness + its radius + 3
  units from the door plane, inside the activation radius; the last 10 units at a walk so its stop does not slide into
  the panel), faces the door and stands until the door is no longer closed; proximity opens an automatic door, and the
  AI opens a Manual door itself once within the radius (no use key, no facing test; locks, jams and the OneWay side
  still apply). A door that becomes one it may not open, or a wait over 240 ticks, counts a path error and the AI
  re-plans without that door until its next path point. R-DoorClear keeps the door open while the AI is in the doorway.
- **Lock/unlock** set or clear the Locked flag (and play `door_lock`/`door_unlock` once); they do not close an open door
  by themselves.
- **R-LockedDoorKeepsFight** (ours, play-through 5): a locked door that stands open does not shut while a living AI
  that fights or pursues her (combat or pursuit, with her as its focus) stands in a room the door joins, on the other
  side of the door's plane from her; once none does, it shuts as before. The original shuts it at the hold's end
  whoever stands near. Level 14: `closethedoor` locks door 36 behind the first ambusher out, the second fired at her
  through the doorway from inside and was shut in; only both deaths unlock the door, so the level was blocked.
  Id 65535 (−1) addresses all doors. Jammed doors skip the whole proximity step: they neither open nor close by
  themselves, so `door_open 21; door_jam 21` (L2 cutscene) keeps a door open and `door_close 27; door_jam 27` shut.
  A door that is open and locked (not jammed) closes on the first tick it is no longer busy, even with someone in the
  doorway (the proximity test no longer runs).
- **Sounds.** Open/close impulse from the class at the door position; the AI sound type is "none" for every class.
- **No lock indicator.** Nothing in the door code shows the lock state. The red/green lights are environment particles
  that the **scripts** switch (`particle lock1_locklight01 do start` right after `door_unlock 15/16` in L1's
  `unlock1`) — §5.2.
  They are lens flares, so they also need their sight test to show (particles.md R-Flare). Level 3's top door (door 4,
  `lock4a/b/c`, three lights a side, one per floor's console; `unlock_roof` opens it when `door_counter` reaches 0) and
  its passage door (door 48, `lock69a/b/c`) are the many-lights doors of that level; levels 6, 11 and 14 have the same pattern (`lock5a/b/c`).

### 2.7 Script commands [L, B]

| Command | Args | L1 uses | L2 uses |
|---|---|---|---|
| `door_lock` / `door_unlock` | door id | 14 / 29 | 22 / 21 |
| `door_open` / `door_close` | door id (open "may not stay open": it closes again when nobody is near) | 0 / 1 (`door_close 101`) | 5 / 1 |
| `door_jam` / `door_unjam` | door id | 0 (1 commented out) | 5 / 2 |

L1 scripts address doors 6, 11, 15, 16, 24, 26, 37, 48, 65, 73, 74, 81, 82, 84–86, 98–102, 108; L2 1, 3, 4, 6, 10–14,
19, 21–23, 25–27 — all exist [D]. `door_printall`/`door_printnearby` are debug.

## 3. Consoles

### 3.1 CONS object [O, D: all 21 L1 consoles match the XML]

| Offset | Type | Meaning |
|---|---|---|
| 0x24 | char[63] | Class (`console0`, `console_alarm`, `console_data`) |
| 0x63 | uint16 | Console id (`console_reset 4`) |
| 0x65 | uint16 | Flags: 0x8 InitialActive, 0x20 Punch (use the punch animation), 0x40 IsAlarm (AI alarm console, 5b); 0x1/0x2/0x4/0x10 runtime |
| 0x67 / 0xA6 / 0xE5 | char[63] ×3 | Screen texture when inactive / active / used ("triggered"); empty → the class default |
| 0x124 | uint16 + events | Event list (§3.2) |

**Duplicate id:** L1 consoles 7800 and 10704 both have id 7 (both run `unlock5`); console commands act on every
console with the id [L]. Flags in L1: 0x8 ×19, 0x0 ×1 (id 10), 0x40 ×1 (id 9, `open_warehouse`, starts inactive);
L2: 0x8 ×14, 0x0 ×2 (ids 4, 5), 0x48 ×1.

### 3.2 Event lists (DOOR, CONS, TRIG) [O, D]

uint16 count, then per event uint16 type and, for type 1, `char[32]` function name, for types 2–11 uint16 target id.
Types: 1 Script, 2/3 turret on/off, 4/5 console on/off, 6/7 alarm on/off, 8/9 trigger on/off, 10/11 lock/unlock door.
Used: L1 CONS: 20 × Script, console 6 Script + ActivateAlarm 4; L2 CONS: Script (console 4 two scripts), console 6
Script + ActivateConsole 5; L2 TRIG: ActivateTurret. A Script event calls the function with **the activating
character's name** as its one argument, deferred to the end of the current update [L]. All named functions exist [B];
they are declared `string ai_name` (L1 85), `string player_name`, `string chr_index` or `void` (L1 11, L2 5).

### 3.3 CONS class (level0, 160 bytes) [O, D]

0x08 uint32 flags (1 = alarm prompt), 0x0C float[3] **action position** and 0x18 float[3] **action vector**, both in
console space, 0x24 OFGA (body, baked into the environment), 0x28 M3GM **screen geometry**, 0x2C screen gunk flags,
0x30/0x50/0x70 `char[32]` default screen textures (all `NONE`). `console0`, `console_data`: action position
(0.0545, 11.7259, 3.2277), vector (0, 0, 1); `console_alarm`: (0.0084, 11.7259, 3.2277), flag 1.

The body is environment geometry (object id type 15: L1 1,172 quads — 1,046 visible NoCharacterCollision detail
`_CONSOLE_A_01`, 126 invisible `COLLISION` boxes; L2 958). **The screen is not**: the engine draws the class's screen
mesh at the console's transform with the texture of the current state (active & used → used, active → active,
inactive → inactive) [L].

### 3.4 Behaviour [L]

- **Action marker** (per console, at level start): world position = console transform × action position; facing angle
  = atan2(−v.x, −v.z) of the rotated action vector, i.e. the character faces the console.
- **Can use** (action key pressed, and every tick for the prompt): the marker nearest to her pelvis; she is upright
  and not sprinting (standing, turning, walking, running, landing, starting/stopping), not reloading, not holding an
  unstorable weapon; |pelvis.y − marker.y| ≤ 8; distance in front of the marker along its facing between −2 and 10;
  sideways ≤ 8; her facing within 70° of the marker's; if farther than 3 units, nothing (wall or character) between her
  and a point 3 units in front of the marker.
- **Use:** player input is blocked; weapon holstered; once she stands still she walks (`Console_Walk` animation) to the
  marker (≤ 0.25 units/tick, give up after 180 ticks); within 2 units she is snapped onto it, turned, and plays
  `Console` (`Console_Punch` if the console has Punch). At that animation's action frame the console is activated
  and input returns.
- **Activation:** inactive → sound `console_locked`, nothing else; already used → `console_already_used`; otherwise
  `console_activate`, the console becomes used (screen switches) and its event list runs. So the walk and animation
  happen even for an inactive console; only a usable one prompts.
- **Prompt priority** (HUD): console (`useconsole`, or `usealarm` for alarm-prompt classes) > door (`usedoor`) >
  neutral interaction > power-up > weapon. **Action priority:** console > manual door > neutral interaction > door
  failure sound > taunt.
- **Commands:** `console_activate` / `console_deactivate` set/clear Active; `console_reset` clears Used and restores
  Active from InitialActive. Id 65535 = all. L1: activate 5, deactivate 5, reset 10 (ids 4, 7, 9–20); L2: activate 1,
  deactivate 6, reset 17 (ids 1, 2, 4, 9–15, 21–24; **9 and 10 do not exist** → no-op).

As built (milestone 5a Task 23, `Consoles` and `UseAction`): the acceptance test is §3.4's with the pelvis at the
feet + the animation's pelvis height and the obstruction test as a level cast plus living characters within their
radius of the segment; a use suspends the user's brain, slides her onto the marker and turns her (0.5 units a tick,
at most 20 ticks, momentum cleared), then plays `Console`/`Console_Punch` without a blend; the console is activated at
the animation's action frame (Konoko's `KONOKOconsole`: 150 frames, action 100; `KONOKOconsole_punch` 35, action 7;
the civilians' `COMGUYconsole` 150/100; no class without a console animation in levels 1–2, else activation is
immediate). The weapon is not holstered. ActivateConsole/DeactivateConsole events set the target id's Active; the
alarm events (level 1 console 6) wait for 5b's alarm system. The use key (Ctrl, ruling "Use key"): console (any state:
an inactive one only answers with `console_locked`) > neutral > the door `ManualDoorFor` picks; the prompt names the
SUBTmessages autoprompt keys `autoprompt_useconsole`/`autoprompt_usealarm` (ready consoles only), `autoprompt_nci`,
`autoprompt_usedoor` (doors she can open), shown in every level (the original's ONGS autoprompt table limits them by
level; it is not read). Level 1: 21 consoles, 9 and 10 start inactive, 9 is the only IsAlarm console, console 9's
inactive screen is `_con_WH7`; level 2: 17 consoles (4, 5 inactive; 15 IsAlarm).

## 4. Trigger volumes (TRGV, 352 bytes) [O, D: all 80 L1 volumes match the XML]

| Offset | Type | Meaning |
|---|---|---|
| 0x0C / 0x18 | float[3] ×2 | Box corner (not centre) and rotation (degrees); L1 has 2 rotated (X 1°, Y 15°), L2 1 (Z 90°) |
| 0x24 | char[63] | Name — the key of `trigvolume_enable/reset/setscript/trigger` (case-sensitive) |
| 0x63 / 0x83 / 0xA3 | char[32] ×3 | Entry / inside / exit function |
| 0xC3 | uint32 | Team mask: bit *t* = CHAR team *t* (0 Konoko, 1 TCTF, 2 Syndicate, 3 Neutral …). Stored with the upper 24 bits set (L1: 0xFFFFFFFF ×61, 0xFFFFFF01 ×14, …08 ×2, …04 ×2, …05 ×1; L2 …01 ×27); OniSplit shows the low byte |
| 0xC7 | float[3] | Size: the box spans corner + [0, size] along the rotated axes |
| 0xD3 | int32 | Trigger volume id (`trigvolume_count 80`); unique |
| 0xD7 | int32 | Parent id (0; L2 one volume has parent 24) |
| 0xDB | char[128] | Notes (empty) |
| 0x15B | uint32 | Flags: 0x1/0x2/0x4 entry/inside/exit fire once, 0x8/0x10/0x20 entry/inside/exit disabled, 0x40 disabled, 0x80 player only |

L1 flags: 0x81 ×56, 0x80 ×17, 0x0 ×6, 0x84 ×1; scripts: entry 68, inside 4 (`checkLSI`, `t70`, `need_ammo`,
`targets_gone`), exit 7. L2: 0x81 ×14, 0x85 ×4, 0xC1 ×4 (start disabled), 0x83 ×3, 0x3, 0x84, 0x1; entry 26, inside 5,
exit 3. Example: L1 object 7383 `intro_enemies_tv`, id 4, box (−194.27, 0, −668.19)–(−173.27, 86, −637.19), entry
`intro_enemies`, flags 0x81, mask 0xFFFFFF01.

**Behaviour [L].**
- Tested **once per tick, before characters update**, for every enabled volume and every active character not excluded
  by Disabled / PlayerOnly (player-controlled character only) / the team mask (a child volume uses its parent's mask).
- A character is inside when the vertical segment at its location from its feet to the top of its bounding box crosses
  the box or its foot point is inside the box (box = rotated cuboid; a sphere pre-test only speeds it up).
- Each character remembers up to 4 volumes it is in. Entering (not yet remembered): remember it and run the entry
  function; then, every tick it is inside, the inside function; leaving: forget it and run the exit function. A child
  also fires its parent's functions. "Once" flags disable that function after it fires.
- Functions run with the character's name as argument, collected and run right after each volume's pass.
- `trigvolume_enable name 0|1 [all|entry|inside|exit]` sets/clears the disabled bits (disabling also makes every
  character forget the volume, so re-enabling while inside fires entry again); unknown name → script error message,
  script continues. `trigvolume_reset name` restores the authored flags and functions (characters' memory is kept).
  `trigvolume_setscript name func type`, `trigvolume_trigger name type [chr]` fire/replace functions.
  `trigvolume_count id` (expression) counts living active characters inside that match the team mask (ignores
  Disabled and PlayerOnly). `trigvolume_corpse id` / `trigvolume_kill id` delete corpses / non-player characters inside.
- L1 scripts: `trigvolume_enable` 83, `trigvolume_reset` 20, `trigvolume_count` 7 (ids 2, 63, 66, 70, 71, 76, 80) — all
  43 names and 7 ids exist. L2: enable 21, reset 5 — **`feb_tober2` (the volume is `febtober2`) and `low_thug_1` do not
  exist** (the original reports an error and goes on).

## 5. Scenery, particles, flags, furniture

### 5.1 Two kinds of scripted scenery

| | Quad groups (`env_show`) | Animated objects (`obj_create`, `env_anim`, `env_setanim`) |
|---|---|---|
| Data | AKEV 0x30/0x34 (collision.md §3): quad → group id | OBOA entries with physics 3 and a script id |
| L1 | 37 groups: 101–109 (static forklift parts), 201–207 (truck), 2010–2012 (invisible barriers), 3001–3018 (glass targets, 1 quad each) | 17: `object_window` (20), forklifts 101–109, truck 201–207, each with its own OBAN |
| L2 | 555, 556 (12 glass quads each), 560, 561 (58 chair quads each) | 8: `blender01–08` (1201–1208) |

- **`env_show g 0|1`** [L]: hiding sets a runtime "broken glass" bit on every quad of group *g*: such a quad is
  **not drawn and collides with nothing** (characters, objects, particles, line of sight, sound) whatever its other
  flags. Showing clears the bit — which also **repairs** broken glass. So the current start rule (drop only invisible
  quads of hidden groups) is a subset: L2's `main()` hides group 555 (12 visible breakable panes) — the engine hides
  them, we draw them.
- The static copy and the animated copy of a scenery object share the number: L1's outro runs `obj_create 101 109`,
  `env_show 101 0` … `109 0`, `env_anim 101 109`, then `env_setanim 101 TwoForkLift01` …
- **`obj_create a [b]`** [L]: instantiates every in-use OBOA entry with script id in [min, max] (objects do not exist
  before; L1 `main()` creates the window 20; L2 `main()` creates 1201–1208). `obj_kill`, `obj_hide`, `obj_show`,
  `obj_shade`, `obj_force_draw` act on created objects by range.
- **`env_anim a [b]`** starts the animation of created objects with id in [min(a,b), max(a,b)] (L2's
  `env_anim 1101 1` therefore means the range 1…1101: it starts every created object with an id ≤ 1101 — none exist,
  1101–1111 are not in L2's OBOA). `env_setanim id OBANname` swaps in another OBAN (the name without prefix) and starts
  it; `_block` variants wait until the running animation ends. Animations advance one frame per tick and stop at the
  end unless the OBAN loops / ping-pongs / autostarts.
- `env_texswap` is obsolete in the engine (unused by L1/L2).
- **R-Shade (demo D6).** `env_shade gq_ref gq_ref r g b` ("sets the shade of a block of objects", the engine's own help
  text) gives every quad of the groups a…b (inclusive, either order) the flat shade r g b in place of its baked vertex
  light, i.e. texture × (r, g, b); `obj_shade obj_id obj_id r g b` gives the created OBOA objects a…b that shade
  (texture × shade). Both act at once: the signatures have no time and no call is followed by a fade. Not saved: the
  scripts that set them run again on a restore. Calls (both sets): level 8 `env_shade 321 325 .3 .3 .3` after the
  intro and on a restore (the five closed doors of the garage, whose baked light is black: without it they are black
  slabs); level 10 `777` (.4, main) and `778` (.3, cutscene); level 12 `1500 1501 .9 .8 .9` (vanilla roof main, AE
  spasm); level 19 `912 913 .4` (main); level 14 `271 272 .4 .4 .2` (vanilla neuro cutscene; AE's neuro uses
  `obj_shade` on the same ids). Level 11 shades 271–272 and level 18 321–325, copies of those lines: level 11 has
  neither group and level 18 only 321–322 (nothing to shade, no error). `obj_shade`: level 9 (801, 821), 12 vanilla
  (31, 41), 18 (171–174), 19 (201–209), AE 14 (271–272). Code: `Scenery.ShadeGroups`, `SceneryInstance.Shade`,
  `BuiltLevel.SetPieceShade`, `LevelObjectsView.Shade`.

### 5.2 Environment particles: PART objects and ENVP (ONLV 0x78) [O, D, L]

`particle <tag> <command>` (167 lines in L1, 70 in L2) sends to **every environment particle with that tag**:
`create`, `kill`, `reset`, `do <event>` or just `<event>` (`start`, `stop`, `pulse` … — the particle event names of
`particles.md`). Environment particles come from three places:

1. **PART objects** (160 bytes): 0x24 `char[64]` class, 0x64 `char[48]` tag, 0x94 uint16 flags, 0x96 float[2] decal
   scale (the rectangle of a Decal class: particles.md R-Decal). Only flag **0x2 = not created at level start** is persistent; the others (0x1, 0x4, 0x8) are runtime bits
   saved by the editor (values 12, 13, 4, 15 → created; 7 → not created) [L]. L1: 456 (86 tagged, 47 not initially
   created: the objective markers `obj_*`, the shooting-lesson lights `t1`–`t17`); L2 152 (19 tagged, 2 not created).
   L1's forcefields: `forcefield1` and `forcefield2`, 3 × `forcefield_e01` each, created at start; the training
   sends `do start` at its beginning and `do stop` together with `env_show 2011 0` / `2012 0`.
2. **ENVP of the level** (ONLV 0x78; 0x1E uint16 count, 208-byte elements: `char[64]` class, `char[48]` tag,
   float[12] transform, float[2] decal scale, uint16 flags, 38 bytes runtime): the particles of furniture, doors and
   consoles baked into the environment, tagged `<furniture tag>_<particle tag>`. L1: 58 — the **lock lights**
   (`locklight` class: `lock1_locklight01` …, `door1_locklight02` …, `bigdoor_locklight02`) and 17 `emlight01`; L2 33.
   They belong to `DOORLIGHT`/`doorlight2` furniture (FURN particle tags `lock1`, `door1` …).
3. **Particles of OBOA objects** (OBOA +0x08, created with the object): L1 truck cab headlights.

Tags the scripts name but the data lacks (no-ops): L1 `bug6`, `bug7`, `rat7`, `lock99_locklight01`; L2 `vent03`,
`lock99_locklight01`.

### 5.3 ONOA object → quads (ONLV 0x74) [O, D]

0x1C int32 count, 8-byte elements: int32 object tag (`type << 24 | object id`, type 3 door, 5 furniture, 13 trigger,
14 turret, 15 console) and an IDXA link listing its quads. L1 486 entries (364 furniture, 97 doors, 21 consoles,
3 triggers), L2 242. It agrees with the AGQG object ids; either can drive door hiding.

### 5.4 FLAG (172 bytes) and FURN (116 bytes) [O, D]

- FLAG: 0x24 colour (B, G, R, A), 0x28 `char[2]` prefix (stored reversed; editor only), 0x2A int16 **flag id**,
  0x2C `char[128]` notes. Named points with a facing (header rotation Y) for `chr_teleport`, `chr_facetoflag`,
  `ai2_movetoflag`, `weapon_spawn type flag`, `powerup_spawn type flag`, `target_set flag dist`. L1 146 (ids unique;
  scripts use 21: 1, 31, 33, 44, 62, 66, 72, 81, 84, 92, 93, 95, 96, 7023, 7033, 7042–7045, 7053, 7054), L2 104 (11 used).
- FURN: 0x24 `char[32]` class (level0 `FURN`), 0x44 `char[48]` particle tag prefix. Furniture is static
  environment geometry (object type 5, Furniture quad flag); no script command addresses it. L1 393 (39 with a tag).

## 6. Breakable glass [L, D]

- A quad is breakable when its texture's material (texture → material table `BINA TMBD`, `particles.md` §7) is
  `Glass` or a descendant (`Clear_Glass`, `Small_Glass`, `Tinted_Glass`), but not `Unbreak_Glass`. Names match
  exactly: `glass02` is Glass but `GLASS02` is Unbreak_Glass.
- L1: **18** breakable quads, all `GLASS_TARGET_BREAK` (Clear_Glass, Transparent | TwoSided), one per group
  3001–3018 — the shooting-lesson targets. L2: **30**: 18 `MPC_BLUE_BREAK` (no group) and 12 `MPC_GREEN_BREAK_`
  (group 555; group 556 is the same panes as `MPC_GREEN_NONBREAK_`, swapped by the cutscene with `env_show 555 1`,
  `env_show 556 0`). Same in both sets. No other object breaks: "breakable furniture" exists only as a debug cheat.
- **What breaks it:** only particles — the `DamageEnvironment` action on the hit quad (bullets), a blast with
  environment damage or a scripted charge's blast (every breakable quad touching the blast sphere, R-ChargeGlass), and `GlassCharge`. Any damage breaks the whole
  quad at once (no hit points); melee never does, a body only when scripted motion carries it through (R-PassGlass). `StopIfBreakable` lets a shot fly on through glass.
- **R-ChargeGlass (scripted charges) [D, B; the engine rule inferred].** `charge_small` (radius 5), `charge_medium` (25) and
  `charge_big` (50) are the classes the scripts explode to break glass: an Explode list with one DamageBlast (Damage 30, FallOff,
  SelfImmune) whose DamageEnvironment input is empty, so by the flag alone they break nothing, in both sets. The data says otherwise.
  Their placements are level 3's `BomberCharge01` and `BomberCharge02` (in `bomber`, right after that function swaps group 778's solid
  tower window for group 777's breakable one, with comments there saying glass breaks), level 11's `WindowCharge` (same comment, 5.4 units from a pane centre with radius 5)
  and level 8/18's `LobbyWall` (between the curtain wall's unbroken and broken groups); each sits within its radius of a pane. **Rule:** a DamageBlast on the
  Explode list of a particle the level placed (PART, ENVP, object particle) breaks glass in its radius. Measured in both sets, that is
  exactly those classes: other placed blasts run on Create (`mad_x01`) or Start (`barwave_e01`), and the unowned weapon blasts on Explode
  (`w11_ba1_p01`, `phase_shot`) are not placed. Reading an empty input as "on" for every blast was rejected: `h2h_powerup_e01a` has radius 1000.
  What the original's engine really tests is not known. The 12 `c_charge_*` classes (levels 2, 6, 11) use GlassCharge and always worked.
  Level 3's ending: the tower pane breaks at the first charge, the two triangles of one atrium roof square at the second, the body falls through it, `BomberExplosion` (a placed `mad_x01`) goes off below. Traced in both sets on the level's own function (simulation only, ticks from its start plus 11): the pane `Glass 21000` breaks on 2857 with 75 shards, its chest crosses it on 2862, the solid group 778 goes the same tick; the roof breaks on 2994, when his origin is 4 units under it and his chest crosses on 2996. He crosses no intact pane. Whether the burst reads well through the cutscene's camera has not been looked at since.
  **Thrown bodies** break nothing in play: collision keeps every body off glass (the scripts place charges where a cutscene throws one, inferred from the data, not seen in the original).
- **R-PassGlass (play-through 6, ours; the original's mechanism is not known) [D].** A character whose chest (feet + 9) moves
  through an intact pane in one tick (at most 30 units: a longer jump is a teleport) breaks it, shards pushed away from the
  side it came from; tested after the Objects phase, which places the bodies environment animations and films carry. Since
  collision stops walking characters at glass, this is scripted motion. Level 18's intro needs it: `chr_envanim 0
  IntroKonBox01` with `KONOKOlev18_IntroFall01` drops Konoko through the skylight pane above Griffin's desk (quad 26965,
  `HQ_DOUBLED_GLASS`, y 817) with no charge, particle or script command to break it (the animation has no particles, the
  objects 401–407 none, no ENVP near it), yet the original shows it shattering ("the glass doesn't break", play-through 6).
  Traced in both sets: she crosses it on tick 1958 of the level, it breaks that tick with 40 shards, and no other pane of
  the level breaks before. Test: `PassGlassRealDataTests`.
- **What happens:** the quad gets the broken bit (not drawn, no collision, as `env_show 0`) and emits `glass_shard`
  particles over its area (cells of 15 units, about 5 shards per cell at full detail, pushed away from the blast
  side). `env_show g 1` restores it.
- **`env_broken(a, b)`** (expression) = (b − a + 1) − number of groups in [a, b] that still have an intact breakable
  quad. L1 `targets_gone` (inside function of `tv75`) compares `env_broken(3001, 3018)` with 18.

## 7. Laser triggers (TRIG) and turrets (TURR) — brief

- TRIG (124–160 bytes) [O]: 0x24 `char[63]` class, 0x63 uint16 id, 0x65 uint16 flags (0x8 initially active,
  0x10 reverse, 0x20 ping-pong; 0x40 hidden at runtime), 0x67 laser colour, 0x6B float start position, 0x6F float
  speed, 0x73 uint16 emitter count, 0x75/0x77 uint16 time on/off, 0x79 events. **L1 needs them:** the slide lesson
  runs `trig_activate 3`, `2`, `1` (`trigger_long`, ids 1–3, ping-pong, speed 0.5, red, no events) and
  `trig_deactivate 1–3` later; the beams must be visible and move. L2: 21 (`trigger_evilbrain`, `trigger_long`,
  `trigger_short`, all with ActivateTurret events), `trig_hide` 25, `trig_show` 11, `trig_speed` 23, activate/
  deactivate 1 each; id 402 does not exist.
- Behaviour [L]: each active emitter casts a beam up to 500 units; only the **player** breaking it triggers (once until
  the beam is clear again), running the event list. In the original this test runs in the drawing code.
- TURR: §7.2.

### 7.2 Turrets (TURR object and class; demo D5)

**Object (144 bytes) [W, O, D]:** 0x24 `char[63]` class, 0x63 uint16 id, 0x65 uint16 flags (0x2 InitialActive), 0x67
ignored, 0x8B uint32 team mask (bit = team number: 1 Konoko, 0x20 RogueKonoko, …). Ids repeat: a command or event acts
on every turret with the id. None in L1; L2 7 (ids 1, 2, 3, 20 ×4; `turret_deactivate 20` ×4, all L2 lasers
ActivateTurret); also L8, L11 (12), L13 (3), L14 (10), L18 (18; `turret_deactivate` 330, 333, 336), L19 (2). They are set off
by lasers or start InitialActive; no script uses `turret_activate`.

**Class (level0 `TURR<name>`, 24: {mbo, phr, psm, sap, sbg, scc, scr, vdg} × {ciel, floor, wall}, header 0x648) [W, D].**
Offsets include the 8-byte header: 0x56 int16 particle count; 0x60 base mesh (**baked into the level**, ONOA type 14:
not drawn again), 0x6C arm mesh, 0x74 barrel mesh; 0x7C arm position in the turret, 0x88 barrel position in the arm; 0x94
16 slots of 0x4C: `char[16]` class, runtime, int16 shot delay (0xDEAD unused), int16 firing-mode owner (0 shot, −1 flash,
shell, smoke), 12 floats matrix in barrel space (rows = X, Y, Z axes, position; +Y is the shot, as ONWC), pad. 0x554 ONWC
firing mode (0x80; flags 0x1 NoWildShots, none set; used: PredictionSpeed 1200, AimRadius 2.5, AISoundRadius 800), 0x5D4
ONCC targeting block (StartleMissAngle 0.5, StartleMissDistance 120, PredictAmount 1, delay 5, velocity 15, trend 60),
0x5F0 one AIWeaponSkill (BestAimingAngle 0.0087), 0x608 int32 Timeout (ticks: 900; scr, sbg 120; mbo 180), 0x60C/0x610
min/max elevation, 0x614/0x618 min/max azimuth (wall −45°…20°, ±70°; floor −20°…90°, ±190°; ciel 0…90°, ±190°),
0x61C/0x620 vertical/horizontal speed (radians per tick, 0.0145–0.026), 0x624 `char[32]` active sound (`turret_active`).

**No hit points [D].** Neither record has any damage field, so **nothing damages a turret**: shots stop at the base as at
any wall, and pass the arm and barrel (they have no collision). The only "destruction" in the data is a commented-out
line in `tctf_ii_cutscene.bsl`. Option: destructible turrets would be a modern addition with invented hit points.

**Commands [strings of the game's own command list, B]:** `turret_activate`, `turret_deactivate`, `turret_reset`
(`turret_id:int`); events ActivateTurret, DeactivateTurret (§3.2).

The behaviour below is **assumed from the fields' meanings** ([R]): the wiki documents the fields, not the logic, the
leaked source is not available and the game's licence forbids disassembling it. To be compared with the running original.

- **R-TurretPose.** Arm = RotY(azimuth) × T(arm) × object; barrel = RotX(−elevation) × T(barrel) × arm. Rest is 0, 0.
- **R-TurretTarget.** Every 5 ticks without a target (ours): the nearest living character of a masked team, inside the
  azimuth and elevation limits, with no solid level surface from the barrel to its pelvis. No range limit (the class's
  shooting distances are 0, "no limit" in ONWC). Kept until it fails that test. No vision cone, hearing or alert states.
- **R-TurretTurn.** Each angle moves at most its speed per tick toward the aim, within the limits. Off: back to rest.
- **R-TurretPredict.** Aim = the pelvis PredictDelayFrames ago + its velocity over PredictVelocityFrames × (delay +
  distance / (PredictionSpeed / 60)) × PredictAmount.
- **R-TurretFire.** While the barrel's line passes within AimRadius of the aim (2× once firing, ours, so a stream does not
  flicker): slots get Start, then Pulse every shot delay, DelayStart/Stop around it, Stop on leaving; BackgroundFxStart
  when it goes live, as a weapon's slots (R-WeaponParticles). The first shot at a new target misses to the side by
  StartleMissAngle × distance, at most StartleMissDistance, unless NoWildShots; every shot within BestAimingAngle. No
  ammo, no recoil (the class has neither). The shots have no owner: they hit everyone, friends of the mask too.
- **R-TurretTimeout.** Timeout ticks without a target switch it off, until set off again. The count starts when it is
  activated, InitialActive counting as an activation at the level's start, and again whenever it loses a target, so an
  InitialActive turret that sees nobody is off after its timeout (play-through 5; until then ours waited on until it
  had seen someone). Every InitialActive turret of the data is also set off by lasers (ActivateTurret): level 2's ids 3
  and 20 (the brain room, whose script also runs `turret_deactivate 20` before each of its phases), level 14's ids 1
  and 4 (TRIG 1 and 4 in the rooms they guard); so the lasers, not the start, are what makes them shoot.
- **R-TurretCutscene (inferred).** While a cutscene runs a turret sees nobody: it lets go of its target and its timeout
  runs. The original's `begin_cutscene` makes every AI passive and removes the dangerous projectiles [L]; its turret
  code is not in our copy of the source. Level 14 needs it: its intro (some 2650 ticks) keeps Konoko at her start, in
  sight of turret 1, for its first 1100 ticks and ends with her at the door it guards (play-through 5: "the guns start
  shooting me immediately at level start"; they also knocked her down in the cutscene, with her body held by the
  intro's environment animations).
- **R-TurretNoise.** Each shot: an AI gunshot noise of AISoundRadius at the barrel, with no cause (hearers learn the place).
- **R-TurretHum.** `turret_active` plays at the turret while it is on. `turret_reset`: off or InitialActive per the flag, at rest.

## Rules for implementation

- **R-ObjRead:** add OBJC readers for DOOR, CONS, TRGV, FLAG, FURN, PART, TRIG (and TURR id/flags) with the offsets
  above, plus instance readers for the DOOR and CONS classes, OBAN, OBOA, ENVP and ONOA. Unknown/oversized records:
  lenient issue, object skipped.
- **R-DoorQuads:** door quads (AGQG object type 3) start solid and visible: in the character mesh unless they also carry
  NoCharacterCollision, in the shot mesh always. While a door is open or moving they are hidden and non-colliding.
  Build them as a separate mesh/collider per door so they can be toggled.
- **R-DoorPanels:** while open or moving, draw the OBOA panel(s) of the door (id, id + 4096) posed by the class OBAN
  at the door's frame: transform = OBOA `Transform` × localized(translate × rotate) of the interpolated key; second
  panel and `Mirror` as §2.5. Panels do not collide in 5a (a character can stand in a closing doorway; the door
  waits with its quads hidden until the doorway is clear — R-DoorClear: before restoring the quads, if a character's
  capsule overlaps them, keep the door at frame 50 and re-run proximity; this replaces the original's blocked-panel
  physics).
- **R-DoorBlock** (playtest 1, after "Konoko runs through a door that is still visibly shut"): the original hides the
  quads the moment a door starts opening, but its panels collide [L], so nobody passes before the panels have moved
  out of the way. Our panels do not collide, so a moving door keeps its (hidden) quads solid for characters and shots
  while its panels have travelled less than half of their way to the open frame: travel = the largest displacement of
  a corner of the door's quad box under the first panel's motion from frame 0, compared with that at the open frame
  (a slide moves all corners alike, a swing its free edge most). Every L1/L2 door becomes passable at frame 25 or 26
  of 50 (0.42 s) while opening, and solid again from the mirrored frame (75/76) while closing; R-DoorClear still holds
  a closing door before that point while someone stands in the doorway.
- **R-DoorTiming:** per tick: proximity as §2.6 (3-D distance from the character's floor point to the door position,
  radius √r²; first qualifying living character), open frames 0→50, hold ≥ 180 ticks, close 50→100, one frame per
  tick, reversal from the mirrored frame. Keys: treat KeyId as "no key" (locked stays locked).
- **R-Action:** one action key, priority console > manual door > (later) neutral interaction; prompt priority console >
  door > pickups. Oni binds the action to Ctrl, which our build uses as a crouch alternative; the plan picks the key.
- **R-Console:** marker and acceptance test as §3.4 with the constants given (8, −2…10, 8, 70°, 3, 2, 0.25, 180).
  The approach may be simplified to "turn, slide to the marker over ≤ 20 ticks, play `Console`/`Console_Punch`"; the
  script runs at the animation's action frame. Draw the class screen mesh with the state texture; inactive/used
  consoles show no prompt and run nothing.
- **R-TrigVol:** test every tick before character movement, segment from feet to bounding-box top against the rotated
  box; entry/inside/exit and once/disabled bits as §4; call the function with the character name (a `void` function
  is called without it). F9 draws the boxes (enabled green, disabled grey).
- **R-EnvShow:** `env_show` toggles a per-quad hidden bit that removes the quad from drawing, character collision and
  shot collision regardless of its flags, and clears breakage when showing. Apply `main()`'s statements through the
  script runtime instead of `LevelStartScript` once it exists (L2 group 555 then disappears at start).
- **R-Glass:** breakable = material in the Glass family by exact texture name; any particle damage on the quad
  (DamageEnvironment) or blast overlap breaks it: hide + no collision + emit `glass_shard` particles; `env_broken` as §6.
  This also gives `StopIfBreakable` (particles.md §3.4, action 78) its real answer.
- **R-Scenery:** OBOA script objects exist only after `obj_create`; `env_anim` uses the inclusive [min, max] range of
  its two arguments; animated scenery has no collision in 5a.
- **R-Particles:** register every PART (flag 0x2 → not created) and ENVP particle (ONLV and OBOA) by tag;
  `particle tag cmd` reaches all of them; unknown tags are silent no-ops (they occur in the shipped scripts).
- **R-MissingIds:** commands on ids/names absent from the level do nothing; trigger-volume names log one warning per
  name (the original reports them too). These are data bugs, not interpreter errors, for the "zero script errors" check.
- **R-NoDoorFrames:** never draw quads with the DoorFrame bit (fixes the drawn `_DOOR_FRAME` markers).

## Test oracles (AE = vanilla unless stated)

- Counts of §0; L1 DOOR flags histogram {0x4: 24, 0x85: 18, 0x84: 16, 0x104: 12, 0x5: 10, 0x15: 10, 0x115: 6, 0x105: 1}.
- L1 DOOR 7233: id 1, `wh_door1dbl`, flags 0x85, pos (−652, 0, −753), centre (−652, 16.5, −753), r² 900, 12 door quads,
  OBOA `object_door_1` (frame quad 31976) and `object_door_4097`; vanilla AKDA[0] quad 31976, width 30, height 33.
- L1 DOOR 7238: id 6, `wh_door1side`, flags 0x115, Texture1 `_DOOR _WH_CON5` (OniSplit upper-cases). L1 door id 101
  (object 9095, `no_2`): r² 225.
- Door quads: L1 786 (6 per door, 12 per double door), L2 218; console quads L1 1,172, L2 958.
- OBAN `small_anim`: 101 frames, half-stop 50, 21 keys, translation x at frame 25 = 14.741, at 50 = 29.483; `med_anim`
  y at 50 = 42.0.
- L1 CONS 7380: id 2, `console0`, flags 0x8, `_con_INACTIVE` / `_con_WH1` / `_con_USED`, Script `unlock1`, pos
  (−464.946, 50, −459.373), rotY 182.776° → action marker (−465.157, 61.726, −462.594), facing 0.0485 rad (with the
  CHAR facing convention, rotation about +Y).
- L1 CONS 7796: id 6, `console_alarm`, events [Script `alarm_trig`, ActivateAlarm 4] (record 332 bytes).
- L1 TRGV 7383 `intro_enemies_tv` as §4; L1 `tv75`: inside `targets_gone`, flags 0x80, size (400, 31, 270).
- AKEV groups: L1 37 groups / 987 quads; 3001–3018 one `GLASS_TARGET_BREAK` quad each; L2 555/556 12 quads,
  560/561 58. Breakable quads: L1 18, L2 30. `env_broken(3001, 3018)` = 0 at start, 18 after all targets break.
- OBOA: L1 180 slots (131 panels, 17 animated, 32 empty); L2 69 (29, 8, 32). ENVP: L1 58, L2 33; first L1 entry
  `locklight` / `lock1_locklight01`. ONOA: L1 486, L2 242.
- PART L1: 456, 86 tagged, 47 with flag 0x2; `forcefield1` and `forcefield2` 3 particles each.
- FLAG L1: 146; colour bytes `00 FF 00 FF` = green.
- Script cross-check (L1/L2): every door id, console id (except L2 9, 10), trigger-volume name (except L2 `feb_tober2`,
  `low_thug_1`), volume id, flag id, quad group and OBOA id used literally by the scripts exists, except the listed ones.

## Open questions

- OBAN axis composition (localized "from Max" conversion × OBOA transform): **measured** (milestone 5a Tasks 2 and
  16, both sets): with each panel posed in its own OBOA transform, the panels of `wh_door2up`, `wh_door4`, `no_2`,
  `MP_sgl03` and `MP_sgl01` rise straight up and all others slide horizontally by the class's travel; a double
  door's second panel transform already carries the 180° turn, so the panels part with no extra mirror rule.
  Checked by eye in Play (milestone 5a Task 27: level 1 door 1's two panels part halfway in its doorway; Task 32: the
  training door 98 opens after `train_door` unlocks it).
- The forcefield particles: whether `forcefield_e01` is visible before `do start` (created at start but possibly
  waiting for the event) — check with the particle runtime. **Answered** (milestone 5a Task 27, by eye in Play): the
  emitters are created at start but emit nothing until `do start` (the training's `train_movement_internal`, run when
  Konoko enters `tv_train_movement`); after it the doorway shows the field's particles.
- As drawn (milestone 5a Task 27): door panels (both panels of `wh_door1dbl` part as expected), console screens with the
  state textures (`_con_WH1` inactive, `_con_INFO` active, `_con_USED` used; the data's names are found ignoring case,
  e.g. `_con_WH7` is `TXMP_CON_WH7`), animated scenery, laser emitters and beams (level 1's slide-lesson lasers sweep
  their red beams across the corridor) and the F9 trigger-volume boxes. Panels and scenery are unshaded without the
  environment's baked light, so they look brighter than the walls around them.
- Vanilla vs AE door-frame data (AKDA) does not change gameplay; confirm that nothing else reads it.
- Moving door panels and characters: the original pauses a panel against a body and reverses; R-DoorClear is our
  approximation — check the feel in level 1's double doors. As built (milestone 5a Task 16): a closing door does not
  advance a frame while a living character's capsule (plus one unit) overlaps the box of the door's character
  quads, so it waits at its current frame (at the open frame when it was held open) with its quads hidden and
  closes once the doorway is clear; this applies to locked, jammed and script-closed doors alike. Like the original,
  a closing door runs no proximity test, so an unlocked door finishes closing and then opens again for someone
  near. Bodies do not hold a door.
- `trigvolume_count` and corpses: dead characters are excluded by the count; confirm the training script that waits on
  `trigvolume_count (80) eq 1` behaves with our spawned characters. Answered as far as completion goes (milestone 5a
  Task 31): the level 1 playthrough runs `train_fathealth` (`Bay2_Thug_1`'s die script) and `outro_start`'s counts of
  volumes 70 and 76 with 0 script errors and reaches the outro.

## Spec amendments (proposed)

1. **Locked light (§3.2 Doors):** the door code has no lock indicator; the lights are `locklight` environment particles
   switched by the scripts (`particle lockN_locklight01 do start|stop`). Replace "a locked door shows its locked light"
   with "doors show whatever lights the scripts switch; the environment-particle array (ONLV ENVP) must be loaded".
2. **Doors are environment quads + animated panels:** closed = the door's AKEV quads made solid (data flags them
   NoCollision; the engine clears it), open/moving = OBOA panels driven by the class OBAN (50 ticks open, ≥ 180 ticks
   held, 50 ticks close, radius 30 u from the door position, any living character). State this and that shots must
   hit closed doors (the 4b shot mesh currently excludes them).
3. **Manual doors and the action key:** 16 doors in each of L1 and L2 open only with the action key; add the action
   key (Oni: Ctrl) to §3.3/§3.6 with priority console > door; consoles may be used even when inactive (they then do
   nothing but play a sound) — the prompt shows only for active, unused consoles.
4. **`env_show` semantics:** hiding removes drawing *and all collision* for every quad of the group; showing also
   repairs broken glass. Level 2's `main()` hides its breakable green panes (group 555), which the current start rule
   leaves drawn.
5. **Scripted scenery is two systems:** quad groups (`env_show`) and OBOA animated objects (`obj_create`, `env_anim`,
   `env_setanim`; L1 window, forklifts, truck; L2 blenders). Add OBOA + OBAN playback to §3.2.
6. **Breakable "objects":** the data has only breakable glass quads (L1 18 targets, L2 30 panes); drop "and objects"
   or define it as "objects = glass panes". Only particles break glass; any damage breaks a pane.
7. **Laser triggers (TRIG) in scope for level 1:** the slide lesson activates three moving laser beams (no events);
   they need drawing, movement and `trig_activate/deactivate`. Level 2's TRIG→turret events reach the turrets (§7.2, demo D5)
   (`trig_hide/show/speed` must still be accepted).
8. **Script-error budget:** the shipped level 2 scripts name two missing trigger volumes, two missing consoles, one
   missing trigger and missing particle tags (L1 too). The original reports/ignores them; "zero script errors" must
   treat missing-object references as allow-listed warnings.
9. **Trigger callbacks get the character name:** volume and console functions are called with one string argument
   (the character), and some are declared `void`; the interpreter must accept both (§3.1 "Events … call script
   functions by name").
10. **Render fix carried by this milestone:** quads with the DoorFrame bit must not be drawn (the engine never draws
    them; we draw L1's 101 `_DOOR_FRAME` markers today).
