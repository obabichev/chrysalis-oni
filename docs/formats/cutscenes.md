# Cutscenes and camera (FILM, camera OBAN, cutscene commands, skip, videos)

Survey for milestone 5a (spec `docs/superpowers/specs/2026-10-20-milestone5a-scripting-design.md`, §3.4). BSL grammar,
`sleep` and task scheduling are the BSL survey's subject; dialogue sounds and subtitles the sound survey's; scenery
objects (OBOA, `env_show`, `obj_create`) the level objects survey's; `chr_animate` and character spawning the
characters survey's. This page covers what makes a cutscene: films, camera animations and spots, the cutscene state
(letterbox, input lock, HUD, AI passive), fades, portrait inserts, the skip, and the intro/outro videos.

Evidence tags: **[W]** oni2.net wiki (BSL:Functions, OBD:FILM/OBAN, XML:FILM/OBAN), **[D]** measured on the data
(our Python decoding of the `.dat` of levels 1 and 2 of both sets, compared field by field with OniSplit's XML export
of level 1 of both sets; counts over all levels), **[B]** a BSL file of the data, **[L]** behaviour read from the
original engine (described in our own words), **[R-…]** a rule we define. Units: 1 tick = 1/60 s, 1 unit ≈ 10 cm,
angles in radians unless stated. Instance offsets include the 8-byte instance header (as in the other format pages).

**Key results.**
- A film (`FILM`) is **recorded player input**, not an animation: a start pose plus sparse key records (buttons held,
  mouse deltas). Playing one feeds that input into the ordinary character controller, for the player or any AI.
- Every camera spot and camera move is an `OBAN` instance; `cm_interpolate` uses only its frame 0, `cm_anim` plays it
  one frame per tick. The camera view axis is the OBAN rotation's −Z, up is +Y, with the quaternion **conjugated**
  (same convention as TRAM quaternions in `animations.md`). There is no FOV in the data (fixed 45°).
- `cinematic_start`/`stop` are **talking-head portrait inserts**, not the letterbox. Letterbox, input lock, HUD hiding
  and AI passivity come from `begin_cutscene`/`end_cutscene` (or `letterbox`/`input` alone).
- Every `_block` camera command (and `sound_dialog_play_block`) **waits for the previous move to finish, then starts
  its own and returns**; it does not wait for its own move. `cm_wait` waits for the current one.
- `cutscene_sync` is a real-time catch-up switch (keep game ticks in step with the wall clock so dialogue audio stays
  in sync), not a marker inside films. In a fixed 60 Hz loop it is a no-op.
- `cm_reset` is an **instant cut** back to the follow camera, not a blend.
- The engine has a complete skip machinery (fade to black, fast-forward without drawing or sound, fade back in at
  `end_cutscene`), but no key is wired to it in the engine version we read. All cutscene state runs on game ticks;
  the only real-time waits are `splash_screen` and `text_console` (modal screens that freeze the game) and the
  "dialogue without a known duration" fallback.
- AE = vanilla for all 77 + 95 OBAN and 16 + 25 FILM of levels 1–2 (byte-identical OBAN; FILM differ only in junk
  padding). The level 1 BSL files are identical; level 2's `manplant_cutscene.bsl` differs in AE (§9).
- ffmpeg 7.1 on this machine decodes both `intro.bik` and `outro.bik` completely and can encode Theora (§10).

## 1. FILM: recorded input

### 1.1 Layout

| Offset | Type | OniSplit XML | Meaning |
|---|---|---|---|
| 0x08 | float[3] | `Position` | Start location (feet, world space) |
| 0x14 | float | `Facing` | Start facing |
| 0x18 | float | `DesiredFacing` | Start desired facing |
| 0x1C | float | `HeadFacing` | Start aiming left/right (the character's aim yaw offset) [L] |
| 0x20 | float | `HeadPitch` | Start aiming up/down [L] |
| 0x24 | uint32 | `FrameCount` | **Length in ticks** (playback stops when the frame counter reaches it) |
| 0x28 | link[2] | `Animations` | TRAMs for the two "special" keys `Cutscene1` / `Cutscene2` (see below) |
| 0x30 | 12 B | — | padding (junk in vanilla) |
| 0x3C | uint32 | — | Key record count |
| 0x40 | 24 B × n | `Frames/Frame` | Key records |

**Key record (24 bytes):** +0x00 float `MouseDelta[0]` = **turn up/down** (aim pitch input); +0x04 float
`MouseDelta[1]` = **turn left/right** (yaw input) [L; D: max |[1]| = 22.5, max |[0]| = 7.5]; +0x08 uint64 `Keys`
(buttons held, bit n = game button n); +0x10 uint32 `Frame` (tick of this record); +0x14 4 B padding (junk in
vanilla — the only AE/vanilla difference in any film).

**Button bits** (`Keys`, OniSplit enum = engine order [L]): 0 Escape, 1 Console, 2 Pause, 3 Cutscene1, 4 Cutscene2,
5–9 F4–F8, 10–12 Start/Stop/PlayRecord, 13 F12, 15 LookMode, 16 Screenshot, 21 Forward, 22 Backward, 23 TurnLeft,
24 TurnRight, 25 StepLeft, 26 StepRight, 27 Jump, 28 Crouch, 29 Punch, 30 Kick, 31 Block, 32 Walk, 33 Action, 34 Hypo,
35 Reload, 36 Swap, 37 Drop, 38 Fire1, 39 Fire2, 40 Fire3.

**Records are sparse** [L]: while recording, a record is written on the first tick and on every tick where a mouse
delta is non-zero or the held buttons change. On playback at tick `t` the active record is the last one with
`Frame ≤ t`:
- if `Frame == t`: buttons = its `Keys`, "went down/up" = difference to the previous record, mouse deltas = its values;
- otherwise: buttons held = its `Keys`, no went-down/up, **mouse deltas 0** (a delta applies on its own tick only).

Verified [D]: all records sorted by `Frame`, every film's first record is at frame 0, the last record is ≤ `FrameCount`.

**Data [D]** (levels 1–2, both sets): buttons used are Forward, Backward, StepLeft/Right, Walk, Jump, Crouch, plus in
level 2 Action (1), Swap (4), Hypo (43 records), Pause (1). No film uses Cutscene1/2, Punch, Kick or Fire. Only
`IntroStriker01` (level 2) links a special animation (`TRAMSTRIKEstartle_rt`); every other link is empty.
Counts: level 1 = 16 films, level 2 = 25; 326 non-empty FILM instances in each set over all levels.

"Set" films (`KonokoSet`, `KerrSet`, `GriffinSet`, `SwingKonokoSet`, `OutroLoseKonoko`, `IntroMuroSet`,
`OutroKonokoSet`) have one empty record: they **teleport and face** the character and then idle for `FrameCount`
ticks (26–69).

### 1.2 Playing a film [L]

`playback <character> <film> [fromhere | interp [N]]` (alias of `chr_playback`):
1. Cancels a running `chr_envanim` on the character; makes it active if needed.
2. Film missing → script error message, nothing else (an AI on a patrol falls off it). The command never stalls.
3. Clears sprint state; sets **facing, desired facing, aim LR, aim UD** from the header (in every mode).
4. Mode none: **teleport** to `Position` (if airborne, landed and forced to stand). `fromhere`: stays where it is.
   `interp N` (default 30, min 1): moves the character by `(Position − current)/N` per tick for N ticks **ignoring
   collision**; refused (no playback) if the distance is over 80 units.
5. From the next character update on, each tick the character's **input state is replaced** by the film's record
   (§1.1) and the frame counter advances; buttons and mouse deltas then go through the normal input handling, so
   the character moves with its normal animations, collision and physics. Cutscene1/2 "went down" plays the
   film's special TRAM (interpolation 6).
6. Mouse deltas [L]: yaw change = `−turnLR / 64` rad, aim pitch change = `+turnUD / 64` rad, each multiplied by
   `aimingSpeed × 0.5` of the held weapon if armed; with LookMode held, yaw input goes to aim LR instead.
7. While a film plays: the AI brain does no movement or path work (its input is the film's), the player's own input is
   ignored (a film overrides even locked input), and the character may attack.
8. **End:** when the counter reaches `FrameCount` the film stops silently; the character keeps its state, input goes
   back to its owner (player keys — still locked if inside a cutscene — or the AI). A new `playback` on the same
   character replaces the running film.
9. A knock-down during a film on a patrolling AI stops the film and returns it to its job.

`playback_block` does the same and then **sleeps `FrameCount` ticks** (a fixed time, not "until the film ends").

As built (milestone 5a Task 20): the film's input goes through a private player brain of the character
(`Fighter.Driver`; the player's own brain and an AI's scripted brain are left suspended, so a film overrides
`input 0`, `lock_keys` and `ai2_takecontrol`). Frames are given from the first think after `playback` (main's films
from tick 0); the film ends after the Objects phase of its last frame, so its owner thinks again on tick start +
`FrameCount` + 1 (a 26-tick set film started before tick 0 is over after 26 ticks). The input carries the film's
desired facing (turned by the deltas) as the camera yaw with "face the camera" set, so Forward/Backward/steps are the
character's own directions and she turns at the combat stance's 15°/tick; Block guards; Action is the use key.
A plain (snap) start that finds the character in the air, or alive in a fallen state (knocked down, lying; R-CutsceneStand, ours: AE level 9's `Elev1KonokoSet` kept her lying in the lift), lands it and cuts to a standing idle at once (a knockdown waiting for a landing and the knockback are dropped) (step 4; d8: level 1's `SwingKonokoSet` starts as her swing animation ends in the air, and the fall loop used to keep playing on the floor until the health lesson's watch animation). Facings snap even when an `interp` start is refused [L]; the glide moves (start − position)/N per tick from the first
frame's tick on, ignoring collision. A refused or missing film makes a scripted AI's current path end as if
finished [L]; a knock-down during a path's film stops it and sends the AI back to its job [L]; death stops any film.
`chr_delete` stops it with the rest (Review Focus 4). Measured on a box floor (both sets): every film of levels 1–2
plays to its end; the 25 films (10 + 15) that hold a movement key for 60 ticks or more move Konoko 21–464 units
(`OutroKonokoWalk` 21.0, `IntroKonoko01` 149.9); the missing patrol films (L1 `alarm2`, `pod2alarm1/2`; L2 also
`alarm1`) warn (`film <name>`) and return at once.

`chr_envanim <character> <OBAN> [norotation]` drives a character's position (and with rotation, its whole base
transform converted from the Max frame) from an object animation, starting at frame 2, one frame per tick; it ends by
itself on the last frame; `chr_envanim_stop` and `playback` cancel it. With `norotation` the base is the matrix's
translation alone, so the body faces the identity direction (facing 0), **not** the character's own facing; the
animation never changes the character's facing, which is back when it ends [L]. (Playtest 1: we kept her facing, so
Konoko entered level 1's crane booth (`OutroKonokoBox01 norotation`) turned 158° the wrong way, swung in the swing
cutscene (`KonBipedBox02`) backwards (−177°), and level 2's receptionist (`IntroSecBox01`) sat backwards in her chair
(246°); all three now match the authored scene.) Level 1 pairs it with `chr_animate` for
Konoko's swing (`KonBipedBox02` + `KONOKOlev1_intro`) and the outro (`OutroKonokoBox01/02`); level 2 holds the
receptionist on her chair with `IntroSecBox01` (re-issued 9–11 times).

**Hits under a box (play-through 5).** A box holds only the pelvis: if a hit reaction or knockdown replaces the paired
animation, that pose hangs at the box's point. Level 14's intro (`IntroKonBox01`–`04` with `KONOKOlev14_IntroJump`,
`IntroHide`, `IntroRun`, `IntroDive`) had the start room's turrets knock her down under `IntroKonBox04` (and on the ledge
before the jump), so her head and body went through the panel and the floor ("her head sticks through the wall"); turrets
now see nobody during a cutscene (level-objects.md R-TurretCutscene). Between a box and its animation the data leaves
gaps that the original shows too: `IntroJump` (60 frames) ends 40 frames before `IntroKonBox01` (101), and
`IntroKonBox02` (391) repeats `IntroKonBox01` before the hide (the waiting `chr_envanim_block` restarts the jump off
screen, under `IntroCamHide`'s still first 100 frames); she stands idle with the box holding her pelvis there.

**R-EnvAnimHold (ours; folded into R-NoCollision, play-through 3).** A character the scripts made non-colliding
(`chr_nocollision c 1`) stays where an environment animation left it, without falling, until its collision is back
(`chr_nocollision c 0`). Level 9's `Muro` (both sets) rides Konoko down the elevator shaft on `Elev1KonBox01` (401 frames,
ending some 630 units over the shaft's bottom) inside `chr_nocollision 0 1`, then shows Muro and Shinatama for some 1300
ticks before `Elev1KonBox02` takes her on; the elevator (object 801) has no collision there, so she used to fall down
the empty shaft and die in the cutscene (play-through, AE: the game went back to the level's start). The first fix kept
the character driven by the finished animation. The original's mechanism is now known [L]: a non-colliding character
has no gravity (R-NoCollision below), and the animation lets it go at its last frame as any other. So the hold was
removed: let go, the character stands where the animation put it (on no floor, at that height), its facing from before
the animation back, its own again (input, AI), and falls only once its collision is back. Every use fits: level 9's
intro and elevators, level 3's elevator (`ElevBox01` until `chr_nocollision 0 0`), and Barabas's rocket in level 3
(`RocketBox01` into the sky, where he stays rather than falling back). Tests: `EnvAnimTests`, `ElevatorRideRealDataTests`.

**R-NoCollision [L].** `chr_nocollision c 1` takes away more than collision with other characters: the level's
collision and gravity no longer act on the character either (the original turns both off together). Ours
(`CharacterController.PassThrough`, copied from `Fighter.NoCollision` each step): she moves by her animation's travel
(in the air also by her momentum and the upward part of her vertical speed, which still loses gravity each tick: the
original drops only the downward part of the move [L], so a jump rises to its peak and hangs there) straight through
walls and floors, keeps her height,
and neither follows the floor, falls nor lands; `chr_nocollision c 0` gives both back. Why it shows: level 11's outro
plays `KONOKOlev11_jump` (115 frames, 53 units forward, the pelvis rising some 33 units to the wall's top by frame
100) inside `chr_nocollision 0 1`; with the wall still solid she was stopped at its face after 8 units and rose
against it, and `JumpKonokoDown` then snapped her 34 units on (play-through 2026-11-23: "the jump onto the wall looks
crooked"). Now she carries through as authored; the film's snap at frame 110 remains (some 28 units, under the
camera cut `cm_interpolate OutroCamSet 0` of the same tick, as in the original). The hold above is unchanged.
Level 13's no-grav fly-by (`shinatama_nograv`, both sets: `chr_nocollision shinatama_nograv 1`, then the film
`shinatama_nograv`, a short run and a jump held 9 ticks, then 640 ticks of looking around) shows it: she jumps toward
Konoko, rises some 11 units and floats there, drifting on toward the locked corridor until the script deletes her. With the
vertical speed kept unchanged she rose 1 unit a tick for the whole film, some 650 units up through the ceiling, so the
player never saw her (play-through 5, 2026-11-28). Test: `NoCollisionTests`.

## 2. OBAN: camera spots and camera animations

### 2.1 Layout (shared with scenery object animations)

| Offset | Type | OniSplit XML | Meaning |
|---|---|---|---|
| 0x08 | 12 B | — | padding |
| 0x14 | uint32 | `Flags` | 0x1 loop, 0x2 ping-pong, 0x4 random start, 0x8 autostart, 0x10 "local" (convert from the Max frame) |
| 0x18 | float[12] | `InitialTransform` | 3×3 rotation (+scale) and translation of frame 0 (equals key 0; OniSplit writes it transposed); unused by the camera |
| 0x48 | float[12] | `BaseTransform` | Scale matrix applied after rotation; identity (±0) for every camera OBAN |
| 0x78 | uint16 | `FrameLength` | 1 or 80; **ignored**: animations advance one frame per tick [L] |
| 0x7A | uint16 | `FrameCount` | Frames |
| 0x7C | uint16 | `HalfStopFrame` | Door half-open frame (0 for cameras) |
| 0x7E | uint16 | — | Key count |
| 0x80 | 32 B × n | `KeyFrames` | quaternion x,y,z,w (16), translation (12), int32 frame (4) |

Verified [D]: all 93 FILM+OBAN of level 1 match OniSplit's XML of both sets field by field (floats to 1e-4).
Camera OBANs have flags 0, keys every 4–8 frames (exported samples), first key at 0, last key at `FrameCount − 1`.
Level 1: 77 OBAN (32 named `…Cam…`), level 2: 95 (38). 1,105 (vanilla) / 1,109 (AE) non-empty OBAN over all levels.

### 2.2 Pose at a frame [L]

Find the key with `frame == f` (use it) or the pair around `f`; translation lerp, quaternion **normalized lerp**
(flip the second if the dot product is negative). Matrix = translate · rotate · BaseTransform; "local" animations are
then converted from the Max frame (scenery only).

**Camera from a matrix [L, D]:** location = translation; **view = R·(0,0,−1)**, up = R·(0,1,0), with
`R = rotation of q = (w, −x, −y, −z)` (stored quaternion **conjugated**, as for TRAM). Checked [D]: with the
conjugate the view axis of `KonokoCam01/02`, `GriffinCam`, `KerrCam` and frame 0 of `Cam4` points at the character
the shot frames (cosines 0.998, 0.999, 0.97, 0.94, 0.84); without it 0.98, 0.98, 0.50, 0.54, 0.72.
Interpolated and follow cameras rebuild "up" without roll (from the view vector and world Y); `cm_anim` keeps the
animation's roll.

**FOV:** not in the data. The game uses one fixed 45° field of view (`gs_fov_set` changes it; no level script
calls it) [L]. It is the **vertical** angle, with a fixed 4:3 aspect [L] (confirmed in milestone 5a Task 30): Play
shows the director's shots with a 45° vertical field of view, so a wider window shows more at the sides and frames
the same height (`KonokoCam01`, level 1's swing cutscene, frames Konoko on the beam from above as authored).

### 2.3 Name lookup

Scripts name the OBAN without its tag: `cm_interpolate KonCamFoot01` → instance `OBANKonCamFoot01`. The camera OBANs
are free-standing (no object links to them). Every camera, film and `chr_envanim`/`env_setanim` name used by levels
1–2 exists in the same level, in both sets [D], **except** the films of the patrol scripts in
`warehouse_anim_scripts.bsl` / `manplant_anim_scripts.bsl` (`alarm1`, `alarm2`, `pod2alarm1`, `pod2alarm2`), which
exist in neither level of either set.

## 3. Camera commands [L]

The camera has one mode at a time: follow (behind the star character), interpolate, animate, orbit, manual. It is
updated once per tick, **after** the tick's scripts, characters and objects. "Busy" is a flag the `_block` commands
and `cm_wait` look at.

| Command | Effect | Busy |
|---|---|---|
| `cm_interpolate <OBAN> <n>` | Notes a camera cut; target = the OBAN's **frame 0** pose; blends from the current view over `max(n,1)` ticks. Missing name → error message, no change. | until the blend ends |
| `cm_interpolate_block <OBAN> <n>` | If the camera is busy, **stall** (retry next tick); then as `cm_interpolate`, returning at once. | as above |
| `cm_anim <move\|look\|both> <OBAN>` | Plays the OBAN from frame 0, one frame per tick; the first update already shows frame 1. The first argument is **ignored**. Missing name → error ending the call. | until frame `FrameCount−1` |
| `cm_anim_block …` | Stall while busy, then as `cm_anim`. | |
| `cm_wait` | Stall while busy. | — |
| `cm_reset [a] [b]` | Notes a camera cut; **follow mode, placed at its goal immediately** (no blend; arguments ignored). | not busy |
| `cm_orbit <deg/tick> [stop°]` | Orbit around the star at `cm_distance` (33), height `cm_height` (15): angle += speed each tick, from the star's facing (+ aim LR); stops at `stop` if given and crossed. | not busy |
| `cm_orbit_block …` | Stall while busy, then as `cm_orbit`. | |
| `cm_detach` | Freeze the camera where it is (a 1-tick interpolation to its own view). | 1 tick |
| `cm_jello 0/1` | Camera see-through of walls near the camera (cosmetic) on/off. | — |

**Interpolation curve:** `s = (sin(π·k/n − π/2) + 1)/2`, `k` = ticks since start (ease in/out); location and view
vector lerped by `s`, view renormalised, up rebuilt. After the last tick the camera stays at the target until another
command. `cm_interpolate X 0` is therefore a **cut** visible from the same tick on.

Because a script statement and the next one run in the same tick, `cm_interpolate A 0` followed by
`cm_interpolate_block B 300` cuts to A, then (A's 1-tick blend makes the camera busy) starts B on the **next** tick
from A. Scripts use exactly this pair to set a start shot and a slow move.

As built (milestone 5a Task 24, `CameraDirector`): exactly this, stepped in the Camera phase after the tick's
scripts; a blend out of follow mode starts from the pose the host's gameplay camera last reported; the orbit sits at
the star's feet − (rotY(angle + facing)·(0, 0, `cm_distance`) − (0, 8, 0)) + (0, `cm_height`, 0), looking along that
vector (the aim-LR term is left out: our characters have no separate aim angle); the up vector of blends and orbits
is view × (view.z, 0, −view.x), normalised; a missing OBAN is the missing object `object animation <name>`. Measured
(both sets): `cm_anim both Cam4` keeps the camera busy for 344 ticks and shows frame k after k ticks (1e-3); every
camera OBAN levels 1–2 name exists (vanilla 38 + 37, AE 38 + 36 names).

**Follow camera** (for reference, our milestone 3 camera replaces it): distance 33, height 15, canter 8 unarmed /
7 armed, never below the feet + 0.5; non-rigid follow eases position and focus towards the goal each tick.

## 4. Cutscene state [L]

### 4.1 `begin_cutscene [flags…]`

Flags (case-insensitive): `weapon`, `jello`, `ai`, `invis`, `nosync`, `keepparticles`, `animation`, `nojump`; an
unknown flag prints a warning. Levels 1–2 use none, `weapon` (OutroLose) and `jello` (level 2, 6×). Effects:
1. Letterbox starts (§4.3).
2. The player leaves fight mode; unless `animation`, is forced to stand with zero velocity (knocked down and alive: she gets up, R-CutsceneGetUp); with `nojump`, horizontal
   air velocity is zeroed.
3. Unless `weapon`: the player's weapon is holstered for the cutscene ("cinematic holster").
4. Unless `invis`: invisibility ends. Unless `ai`: **all AI become passive**: the same switch as `ai2_allpassive 1`
   [B: power's intro comments that begin_cutscene "does a silent ai2_allpassive 1", and turns it off with
   `ai2_allpassive 0` to let AIs walk during the cutscene; compound's intro sets `ai2_allpassive 1` just before its
   `end_cutscene` and its AIs act afterwards]. Unless `jello`: jello off.
   Unless `keepparticles`: dangerous projectiles are removed.
5. **Player input disabled** (same switch as `input 0`); "in cutscene" set; sync on unless `nosync`; sound on.

### 4.2 `end_cutscene`

Input enabled, jello on, AI no longer passive (the `ai2_allpassive` switch off, whoever set it; until D3 we kept two
switches, which left level 19's AIs passive for good after its intro, blocker B3), **all portrait inserts deleted**, letterbox stops (and subtitles are
cleared), "in cutscene" cleared, a running skip fades back in (§6), sound on, sync off; if the player's hand is empty
the cinematic holster gives the weapon back.

`swing_cutscene` (level 1) never calls `end_cutscene` (it is commented out; it ends with `letterbox 0`); the
`end_cutscene` comes later in `yhealth` after the save and the health tutorial [B]. So "in cutscene" stays set during
`s1`/`yhealth`, while `input 1` inside `yhealth` gives control back first.

### 4.3 Letterbox, input, HUD

- `letterbox 1/0` starts/stops the bars without the rest of the cutscene state (level 1 uses it with `input 0` in the
  alarm sequences, and `letterbox 0` to end `swing_cutscene`).
- Bars: black, top and bottom, **75 px of a 480-px-high screen** (scaled to the real height), moving 1.25 px per tick:
  **60 ticks** to slide fully in or out. Stopping clears the subtitles.
- `input 0/1`: the player's keys and mouse are ignored/used (films still drive her).
- **HUD** is hidden whenever the letterbox is active (from its first tick, not when the bars are in). Script text
  messages are hidden while the letterbox or a fade is active.

### 4.4 Portrait inserts: `cinematic_start` / `cinematic_stop`

`cinematic_start (TXMP, w, h, start, end, speed, mirror)` shows a texture (from level 0: `GRIFnametag`,
`SHINnametagM`, `KONnametag`, `KERRtalking`, `RECEPtalking`, …; every one levels 1–2 use exists [D]) as a framed
picture (border part spec `cinematic_border`): size `w×h` in 640×480 units (−1 = texture size), drawn on a
1024×728 virtual area (768 minus 40 px kept free for subtitles), moving from position code `start` to `end` at
`speed` virtual px per tick, mirrored if `mirror`. Position codes 1–9 = on-screen corners/edges/centre (1 top-left,
3 top-right, 7 bottom-left, 9 bottom-right, …; margin 20 px horizontal, 65 px vertical), 10–25 = the same places
pushed off-screen (fly-in starts). `cinematic_stop (TXMP, end, speed)` moves the insert to `end` and deletes it there.
Levels 1–2 use starts 15/16/19/20 (off-screen) → ends 1/3/7/9, speed 10–20, sizes 180×180. Inserts are not drawn
while skipping and are all deleted by `end_cutscene`. Our HUD layer draws them; they are pure presentation.

As built (milestone 5a Task 25) [L]: the size is taken as virtual pixels (the original scaled by 1024/640 and 768/480
in integer arithmetic, i.e. by 1); a code's corner is x = ±20 (or 0) plus 1024 when the code adds the screen width,
y = ±65 (or 0) plus 728 when it adds the height, then the insert's own width/height is subtracted for right/bottom
codes and centre codes are centred. Codes 10–25 (all off-screen): 10 bottom-right at (−20, −65), 11 bottom-left at
(20, −65), 12 bottom-centre at y −65, 13 bottom-right at (1004, −65), 14 bottom-left at (1044, −65), 15 top-right at
(−20, 65), 16 top-left at (1044, 65), 17 centre-right at x −20, 18 centre-left at x 1044, 19 bottom-right at
(−20, 663), 20 bottom-left at (1044, 663), 21 top-right at (−20, 793), 22 top-left at (20, 793), 23 top-centre at
y 793, 24 top-right at (1004, 793), 25 top-left at (1044, 793). A move takes ⌊distance / speed⌋ whole steps, then
snaps onto the end on the next tick (a stopped insert is deleted on that tick). Codes above 25, a moving insert
with speed ≤ 0 or sizes below −1 show nothing; `cinematic_stop` acts on the first insert with that texture. The
inserts are world state (hashed), so a skip leaves them where play would have.

### 4.5 Fades

`fade_out [r g b] ticks`: colour components 0–1 (ints allowed, clamped), alpha 0 → 1 over `ticks` **game ticks**;
`ticks = 0` → instant. `fade_in ticks`: only if a fade is active: alpha from its current end value to 0 over `ticks`,
same colour. Blend weight `t^1.9` (`t` = elapsed/length) in both directions; when alpha reaches 0 the fade ends. The
fade is drawn over the letterbox and HUD, under the portraits. Missing integer arguments default to 0 [L]: level 1's
bare `fade_in` (alarm sequences) is an instant fade-in, `cm_interpolate KonCamFinish01` (no frames) a cut.
As built (Task 25) [L]: the fade's elapsed time is game time after the tick that issued it, so `fade_out 0 0 0 30`
in `main` is at 0.5^1.9 = 0.268 after 15 ticks; a fade-in that has come back to 0 ends the fade (a later `fade_in`
does nothing); a fade-in issued before a fade-out has finished starts from full opacity.

### 4.6 `cutscene_sync on|off|mark`

All three reset the "frames behind" counter; `on`/`off` set the switch (`begin_cutscene` turns it on, `end_cutscene`
off). While on, if the renderer fell behind real time, the engine runs the missed ticks next frame (up to 5 s, then it
gives up); while off, a slow frame rate stretches game time. It never touches films or cameras. [W] calls it
"generally obsolete".

### 4.7 `splash_screen <TXMB>`

Not part of the tick world: the next drawn frame becomes a **modal real-time screen** (game frozen): fade in, wait
up to 10 s or a key, fade out over 2 s (a key after 0.5 s cuts it short), music stopped. Level 1 calls it 7 times
(`training_splash_screen`, `warehouse_splash_screen`, both TXMB in level 1).

## 5. Level 1 and 2 cutscenes [B, D]

Fixed ticks = sum of the `sleep`s only; blocking dialogue lines (`sound_dialog_play_block`) add their sound lengths
(sound survey). All in `warehouse_cutscene.bsl` / `manplant_cutscene.bsl` unless noted.

| Script | Wrapped by | Fixed ticks | Dialogue blocks | Camera | Films / object anims |
|---|---|---|---|---|---|
| `Kon` (L1, forked by `train_movement_internal`) | `input 0` only, no cutscene | 975 | 0 | 8 interpolations: 4 cuts + 4 moves of 300/180/210/200 ticks; `fade_out 15`, `cm_reset`, `fade_in 15` | — |
| `swing` → `swing_cutscene` (L1, save point 1) | `fade_out 30`, splash, `begin_cutscene` … `letterbox 0` | 30 + 769 | 11 | GriffinCam, OfficeCam01↔02 (900), KonokoCam01→02 (360), KerrCam, `cm_anim Cam4` (345 frames), `cm_reset` | KerrSet, GriffinSet, KonokoSet, SwingKonokoSet; `chr_envanim KonBipedBox02` (335) + `KONOKOlev1_intro`; `env_anim 20 20` |
| `Chung` (L1, LSI found) | `begin_cutscene` … `end_cutscene` | 254 | 6 | `cm_jello 1`, `cm_reset` | watch animations |
| `outro` (L1, level end) | `begin_cutscene` … `win` | 745 | 8 | `cm_anim` OutroCam01–06 (261, 141, 231, 170, 120, 241), `cm_interpolate` OutroCam07→08 (240), 09, `cm_reset`, `cm_orbit .1`, GriffinCam→GriffinCam01 (500); `fade_out 120` | OutroKonokoWalk ×2, OutroKonokoJump, OutroTCTF01–03, GriffinSet; envanim OutroKonokoBox01/02; forklift `env_setanim` TwoForkLift01–09, `obj_create`/`env_anim` 101–109, 201–207 |
| `OutroLose` (L1, timer) | `begin_cutscene weapon` … `lose` | 570 | 0 | OutroLoseCam01→011 (120), `cm_anim` LoseCam02 (161), LoseCam03 (251) | OutroLoseKonoko, LoseTCTF01–03, Roll/Die/Dodge; truck `env_setanim` Losetruck* (381) |
| `unlock1/2/4/5`, `alarm_trig` (L1 level scripts) | `input 0` (+ `letterbox 1` for alarms) | 210 per unlock; alarm ≈ 700 | 0 | cut to `lock1/2/4/5`, `alarm1–5`; `cm_reset` | — |
| `intro` (L2, save point 0) | `begin_cutscene` … `end_cutscene` | 1294 | 15 | `cm_anim` Camin02 (240), IntroCamAlarm (296); 13 interpolations (moves 240/500/500/90) | 17 `playback`s (IntroKonoko01 767 ticks, IntroCop01/02, …); receptionist envanim; `chr_animate_block`; doors |
| `Chase`, `Griffin_1` (L2) | `begin_cutscene jello` … `end_cutscene` | 164, 104 | 7, 2 | `cm_reset` | watch animations |
| `outro` (L2) | `begin_cutscene` … `win` (in forked `soundplay`) | 1020 + 160 | 0 + 7 | interpolations OutroCam00–07 (180 each move) | OutroKonokoRun, 01, 02; `gl_fog_start_changeto` |
| `door_1`, `hidden_1`, `brain_round_1–4` (L2 level logic) | `begin_cutscene [jello]` … `end_cutscene` | — | — | lock / brain camera spots, moves 800–1200 | — |

Command counts (both sets identical except AE level 2): level 1 — `cm_interpolate` 32, `_block` 10, `cm_anim` 9,
`cm_anim_block` 4, `cm_wait` 5, `cm_reset` 11, `cm_orbit` 1, `cm_jello` 1, `playback` 20, `playback_block` 3,
`cutscene_sync` 9, `begin_cutscene` 4, `end_cutscene` 3, `cinematic_start`/`stop` 14/14, `fade_out`/`in` 18/11,
`letterbox` 6, `input` 21, `chr_envanim` 3, `env_setanim` 16, `env_anim` 3, `splash_screen` 7. Level 2 — 35/13
interpolations, `cm_anim` 2, `cm_wait` 1, `cm_reset` 14, `playback` 18, `playback_block` 4, `begin_cutscene` 10,
`end_cutscene` 8, `cinematic` 20/20, `chr_envanim` 10, `env_anim` 16, `letterbox` 2, `input` 20.

## 6. Skip

**Original [L].** The engine contains a full skip: a request (allowed only 10/60 s after the cutscene started or
after a modal screen returned, and only inside `begin_cutscene`) fades the screen to black over 20 ticks, then runs
the game at 32 ticks per drawn frame with the world, sky, particles, letterbox, portraits and HUD not drawn and the
sound volume at 0, until `end_cutscene`, which fades back in over 20 ticks. Scripts, films, cameras, dialogue
timers and fades keep running on ticks, so the end state is the played one. In the engine version we read, **no key
triggers it** (the space-bar hook is commented out) and Escape is disabled during cutscenes; we could not confirm
whether the shipped game let players skip (open question).

**Real-time dependencies found** (everything else — `sleep`, fades, letterbox, portraits, camera, films, object and
character animations — counts game ticks):
1. `splash_screen` — modal, real time, game frozen (§4.7).
2. `text_console` — modal dialog, game frozen until dismissed (level 1: `checkLSI`, `yhealth`, …).
3. `sound_dialog_play[_block]` — the line's end is a game tick (`now + sound length`, 120 ticks if the sound is
   missing); only when the length cannot be read does it wait for the audio to stop. Sound survey must give lengths.
4. `cutscene_sync` — wall-clock catch-up (§4.6).
5. Music/ambient volume ramps (`sound_music_volume x v t`) are timed by the mixer in seconds; they do not gate
   scripts.
6. `timer_start` (OutroLose's countdown), `gl_fog_start_changeto` — both count game ticks (answered in milestone
   5a: `timer_start s f` is round(s × 60) ticks, Task 26 [L]; `gl_fog_start_changeto v n` moves the fog start
   linearly over n ticks, Task 11).

**As built (milestone 5a Task 25).** `Cutscene.RequestSkip` (offered by R-SKIP-SCOPE after the span's first 30 ticks)
marks the sound cues silent and drops the subtitle; `LevelWorld.RunSkip(budget)` then steps whole ticks while the
host's budget lasts, and the cutscene system stops the skip after the tick in which `end_cutscene` or `letterbox 0`
ran, a modal screen opened, the level ended, the player died, or (outside a cutscene) input came back or the camera
returned to follow mode. Nothing the world does reads the skip, so the state hash after a skip equals the played one:
measured on a box world (both sets), level 2's `intro` skipped from 40 ticks in stops at its `end_cutscene` on tick
4,667 (AE; 4,665 vanilla) after 4,612 skipped ticks, and level 1's `swing_cutscene` stops at its `letterbox 0` on
tick 3,258 after 3,202 skipped ticks, each with the played state hash; about 7,000–8,000 ticks a second on this
machine (M1 Max), so the level 2 intro skips in ≈ 0.6 s of 12 ms budgets. The fades to and from black are the host's
(Task 30).

**As built (milestone 5a Task 30, the feel).** Esc or Enter while a skip is offered: the cues go silent at once, the
picture fades to black over 20 physics ticks (the world waits), then each physics tick runs up to 12 ms of whole
ticks unseen, then the picture fades back in over 20 ticks while play goes on (a text page met by the skip shows
under the fade-in). Outside a skippable span Esc opens the level list as before. In the real level the swing
cutscene's 3,158 remaining ticks take 1.4 s from the key including the fade-out (about 2,900 ticks a second with the
level's characters, particles and sounds, against 7,000–8,000 on a box world); the level 1 playthrough skips the
swing, Chung, alarm and outro scenes (3,213, 514, 541 and 4,450 ticks), each ending where the played scene ends.

**As built (play-through 5, the long skip).** Level 14's scan scene (about 13,000–15,000 ticks of dialogue) took 30 s of
black in the user's window. Why it was slow: the game ran unoptimised .NET code (the Debug build the godot-mono
editor binary plays; about half speed); the level's 37 laser emitters cast a Godot ray each every tick (a third of the
ticks' cost); idle characters asked the same five floor rays every tick; and the window kept drawing the whole level
behind the black, so 12 ms of ticks per physics tick were a fraction of each frame. Now: the JIT optimises every build
(Directory.Build.props); while a skip runs a beam that cannot touch her casts no ray (`LaserTriggers.SkipMargin`);
`GodotCollisionWorld.RememberFloors` answers a repeated floor test from memory until a piece switches; and while the
ticks run unseen the viewport's 3D is off, Render draws only the black, and each rendered frame runs up to 30 ms of
ticks (R-SKIP-BUDGET, ours). After 0.4 s of unseen ticks a small "Skipping…" note with a turning arc fades in at the
bottom right (ours; `SkipNotice`, `hud.skipping`). The world after the skip is unchanged: the laser test pins the trips
and the state hash, and level 14's state hash 175 ticks after the scan scene is the same skipped as played (headless).
Headless, the scan scene's 14,966 ticks went from 14.1 s to 3.0 s with the fade-out (about 5,500 ticks a second).
The original also simulates the skipped span (32 ticks per frame with drawing cut down [L]), so the outcome model
stays: it is the played scene.

**As built (play-through 6, the long skip in the window).** The user's window still took 10 s for the scan scene's
14,774 ticks (about 1,480 a second). The 3.0 s headless figure above was measured from save point 2 with the scene
started by hand, where few characters are about; by the scan scene of a played level 14 about 34 fighters are in the
world (guards, the scan room's scientists, a dozen bodies), and a tick costs about 0.5 ms headless instead of 0.18:
the driver's level 14 run (`--drive=first`) skips its scan scene at 0.50 ms a tick, three quarters of it in the
fighters' moves through Godot's physics (`MoveAndCollide` 3–8 µs a call, about 25 calls a tick, the dead bodies'
tiny-motion moves among them; the floor test's rays at about 3 µs each, of which 0.4 µs is the C# call, for every
fighter whose feet moved, so the floor memory cannot answer). So most of the user's 10 s was ticks, not drawing.
What the window adds: with vsync on, a frame of 30 ms of ticks also waited for the display. Now, while the ticks run
unseen, the window's vsync and frame limit are off (back as they were afterwards), and the budget follows the rest
of the frame (`SkipTiming`: at least 30 ms, raised so the ticks keep 90 % of the wall time, at most 100 ms). The
skip's log line says where the time went (frames, ticks a frame, ms in ticks and a tick's cost, after them, between
frames), so the next windowed log separates the ticks from the window. Not changed: the world's ticks (no
skip-only shortcut that would make the skipped scene differ from the played one). A possible gain, original
behaviour, not built: the original stops a body's physics once it has lain still on the ground for 120 ticks
(scripted-characters.md R-Death stages); our bodies move every tick (a quarter of the scan scene's tick in the driver's run).

## 7. Rules for implementation

- **[R-FILM-FMT]** Read FILM as §1.1 (key records 24 bytes from 0x40; first float = turn UD, second = turn LR).
  Expose: start pose, length, special TRAM links, records.
- **[R-FILM-INPUT]** A film is an input source of the same type the player and the scripted-input checks use:
  per-tick button bitfield (at least Forward, Backward, StepLeft/Right, Walk, Jump, Crouch, Action, Swap, Hypo,
  Punch, Kick, Block, Fire1–3, Reload, Drop, LookMode), went-down/went-up derived as in §1.1, and mouse deltas
  converted with §1.2 step 6. The character controller (milestones 3/4/4b) must accept this input for **any**
  character, AI included. Unsupported bits (Pause, Hypo while no hypo) are ignored.
- **[R-FILM-PLAY]** `playback` follows §1.2 exactly: snap facings/aims, teleport (none), stay (`fromhere`), or
  collision-free glide (`interp N`, refuse > 80 units); start next tick; stop silently at `FrameCount`; a running
  film suspends the brain's movement and the player's own input; knock-down of a patrolling AI aborts the film.
  `playback_block` sleeps `FrameCount` ticks. Missing film: warn once, return immediately (not a task error).
- **[R-OBAN]** One OBAN reader for cameras, characters (`chr_envanim`) and scenery (`env_setanim`): keys as §2.1,
  pose as §2.2 (normalized lerp, conjugated quaternion, translate·rotate·scale, Max conversion only with flag 0x10).
  Advance one frame per tick regardless of `FrameLength`.
- **[R-CAM-DIRECTOR]** The cutscene camera (modes follow / interpolate / animate / orbit / detached, busy flag) is
  simulation state in the deterministic tick (no Godot), updated after scripts and characters each tick; Godot only
  copies its pose (location, view, up) to the 3D camera. Follow mode hands over to the existing gameplay camera.
- **[R-CAM-CMDS]** `cm_*` as §3, including "`_block` = wait for the current move, then start" and the ease curve.
  `cm_reset`: instant cut back to follow (a short optional blend may be added later as a modern option, but it must
  not change "busy" timing: busy is false immediately).
- **[R-CAM-FOV]** Keep the gameplay FOV in cutscenes (the original had one fixed 45° FOV; our gameplay FOV setting
  applies). Letterbox bars cover, they do not change the FOV. **Superseded** (spec §7.20, the plan's ruling
  "Camera"): outside follow mode the view uses the original's fixed 45°, vertical (§2.2).
- **[R-CUTSCENE]** `begin_cutscene`/`end_cutscene`/`letterbox`/`input` as §4.1–4.3: flags parsed; the "AI passive"
  switch makes every brain idle (the stand-in sparring brain too); holster/unholster via the 4b inventory; HUD hidden
  while the letterbox is active; bars 75/480 of the screen height, 60 ticks in/out.
- **[R-CutsceneGetUp]** (play-through 1, level 4's end: "as the door opens and the cutscene starts, she fell over".)
  Found: §4.1's forced stand looked up Stand from her state, and a knocked-down character's lying loop
  (`KONCOMfallen_back`/`_front`) is typed Stand from the fallen state, so a knockdown, blow-up or throw still playing
  when `begin_cutscene` came snapped at once into the lying pose; with the input off she lay there to the end of the
  cutscene (level 4: `outro`, its fade and `win`). Reproduced in level 4 by a knockdown that slides her backwards into
  `trigger_volume_09`. Now (`Fighter.StandForCutscene`): alive and on the floor in a fallen state (falling to it, thrown
  onto it or lying there), she gets up the first way she can (R-Getup's order: the forward get-up first) and her
  knockback stops; dead, the cutscene leaves her as she is (it used to snap a dying fall into the lying loop too). In the
  air (R-CutsceneStand) a knockdown waiting for her landing (R-AirKD) is dropped, so she lands on her feet and
  stands; held by a script animation, unchanged. Getting up when the cutscene begins, she stands at once. Original vs modern: what the original does with a knocked-down player at
  `begin_cutscene` is unknown here [L not consulted]; getting her up is ours, since lying through the cutscene is a
  flaw either way. Each `begin_cutscene`, and each `chr_animate` / `playback` of the player, writes a `cutscene:` line
  to the game log (her animation before and after, state, health) so a player's log shows what a cutscene did to her.
- **[R-CutsceneStand]** (play-through 2, AE level 9's first elevator: "Konoko lies in the lift instead of standing, and a
  bit in the air"; her log: `begin_cutscene … player KONOKOrun_lt -> KONCOMfallen_back`, alive, health 153.) Found: she was
  not knocked down but running in fight mode. No Stand leads out of a run, so the forced stand fell back to R-Hole-Type (a
  Stand loop from any state), and the varient she still had (Combat) made the lying loops `KONCOMfallen_back`/`_front`
  (typed Stand, from = to = a fallen state) as likely as the combat idles (Konoko: 152 of 200 draws); the `Snap` films
  after it start her where she is on the floor, so she lay through the ride. Now R-Hole-Type takes the type's own loop:
  Stand's from Standing to Standing, Crouch's from Crouch to Crouch (movement.md §3.4), whatever the varient. Also: a
  knockdown waiting for her landing is dropped at `begin_cutscene` (she lands on her feet), and a snap `playback` stands a
  fallen living character up in the film's pose (§1.2). Original vs modern: the original's handling of a lying player at
  these two moments is not known here [L not consulted]; ours, since lying through a cutscene is a flaw either way.
- **[R-INSERTS]** Portrait inserts as §4.4 on the HUD layer, virtual 1024×728 area scaled to the window.
- **[R-INSERTS-FIT]** (playtest 1, "portraits sometimes partly off-screen"). Root cause: a mirrored insert was drawn
  with a negative rectangle width, which Godot draws flipped but one width further right, so every mirrored portrait
  resting at the top-right code 3 (`SHINnametagM`, `KERRnametagM`, `GRIFnametagM`, … in level 1) hung half out of the
  window; it is now drawn in a horizontally flipped frame. Also (modern choice): the original scales the virtual
  screen by width/1024 and height/768 separately [L], stretching portraits on wide windows; we keep their aspect with
  the smaller scale and place their centre the original way, so an insert inside the virtual screen stays inside the
  window at any size (checked at 1280×720, 1920×1080, 1024×768). An insert resting on codes 1–9 is clamped into the
  window, which covers −1 (texture-sized) inserts the codes place as if sizeless. Fly-ins and fly-outs are unchanged.
- **[R-InsertFrame]** (playtest 4, the user's decision: "these faces should be surrounded by something … with other UI
  style". Modern, ours: the original draws the bare picture.) Each portrait sits on the menus' dark panel fill in a thin
  frame of their blue tube, cut corners and tab (`UiSkin.DrawInsertBacking`, `DrawInsertFrame`: 5 virtual pixels round
  the picture, at the HUD's window scale, at least 5 window pixels); it moves with the picture and a resting insert keeps
  the frame on screen (`InsertLayout.Place`'s margin). All 45 portraits the scripts name (`cinematic_start`) are opaque
  128×128 pictures shown at 180×180 [D]; the backing is there for any later art with transparency. Checked at 800×600,
  1024×768, 1280×720, 1920×1080 and 2560×1080.
- **[R-FADE]** Fades as §4.5 in game ticks with the `t^1.9` weight; a missing int argument is 0.
- **[R-SYNC]** `cutscene_sync` (any argument) and the `nosync` flag are accepted and do nothing: our loop runs every
  tick of game time; if a frame takes too long the loop catches up as it already does.
- **[R-SKIP-SCOPE]** Skip is offered while "in cutscene" (from `begin_cutscene`) **or** while player input is
  disabled and the camera is not in follow mode (covers level 1's `Kon` intro shots, door-unlock and alarm shots that
  use `input 0` without `begin_cutscene`), not in the first 30 ticks.
- **[R-SKIP-RUN]** Skip = run whole ticks with rendering, particles drawing and all sound output off until the first
  of: "in cutscene" cleared, letterbox stopped (`swing_cutscene`'s `letterbox 0`), input re-enabled while not in a
  cutscene, camera back in follow mode for an `input 0` sequence, level end (`win`/`lose`), a modal screen
  (`splash_screen`, `text_console`, death screen) — the skip stops and the modal is shown normally. Then fade in over
  20 ticks.
- **[R-SKIP-SOUND]** During a skip, dialogue still runs its tick timers but produces no audio and no subtitles;
  impulse sounds are dropped; music and ambient loop start/stop/volume commands update the sound state silently so
  that after the skip the right loops play (from their start is acceptable). Portraits are not drawn but are created
  and deleted as scripted.
- **[R-SKIP-BUDGET]** Run as many ticks per frame as fit in ~12 ms of wall time (the original used 32; as built since
  play-through 5: 30 ms per rendered frame, the 3D view off while the ticks run unseen; since play-through 6 the
  vsync and frame limit off too, and the budget raised up to 100 ms when the rest of the frame is slow, so the ticks
  keep 90 % of the wall time); a level 2 intro (≈1,300 ticks plus dialogue, ≈ 2,500 ticks) must finish within about 1 s.
- **[R-MODAL]** `splash_screen` and `text_console` are modal screens outside the tick: the world does not advance
  while they show (the script engine must not count them as sleep).
- **[R-VIDEO]** Intro/outro: convert once with `ffmpeg -i intro.bik -c:v libtheora -q:v 7 -c:a libvorbis
  intro.ogv` into the user cache (never the repo), play with Godot's `VideoStreamPlayer`; skip on any key; absent
  ffmpeg or file → skip silently. `intro.bik` plays at start-up (vanilla only; AE has no `intro.bik`); `outro.bik`
  only after winning level 19 (out of 5a scope).

## 8. Test oracles

- **FILM** [D, both sets]: `FILMKonokoSet` (level 1): position (−541.822, 159, −683.133), facing 3.20018649,
  desired 3.16893649, aim LR 0, aim UD 0.1953125, length 26, 1 record (frame 0, no keys, no delta).
  `FILMOutroKonokoWalk`: length 223, 42 records, last record frame 179; record 3 = frame 83, mouse (0, 0.25),
  keys Forward+Walk (0x100200000). `FILMIntroKonoko01` (level 2): length 767, 209 records, start (282.5, −1.0, −49.6),
  facing 4.706. `FILMIntroStriker01` special anim 0 = `TRAMSTRIKEstartle_rt`.
- **Counts** [D]: level 1 = 16 FILM / 77 OBAN, level 2 = 25 / 95, both sets; all sets: 326 FILM; OBAN 1,105
  vanilla / 1,109 AE.
- **OBAN** [D]: `OBANCam4`: 345 frames, 70 keys, last key frame 344; frame 0 location (−548.857, 104.287, −653.832),
  view (0.5519, 0.5592, −0.6187), up (−0.372, 0.829, 0.417); last frame location (−552.214, 102.919, −650.444), view
  (0.6917, 0.2588, −0.6742). `OBANGriffinCam`: 29 frames, 6 keys, location (645.739, −245.029, 482.302), view
  (0.4743, 0.0052, −0.8804). `OBANKonCamFoot01`: 18 frames, 4 keys, location (−1123.922, −338.122, −122.252), view
  (0.2205, 0.229, −0.9481). `OBANOutroCam01`: 261 frames, 53 keys. Level 2 `OBANIntroCamAlarm`: 296 frames, 60 keys.
  Tolerance 1e-3.
- **Camera timing** [L]: `cm_anim both Cam4` → busy for 344 ticks; `cm_interpolate A 0` + `cm_interpolate_block B n`
  issued on tick T → camera at A's frame-0 pose at the end of tick T, B starts on tick T+1 (its first camera update
  is k = 1 in that same tick), reaches B and clears busy at the end of tick T+n; at k = n/2 the blend weight is 0.5.
- **Letterbox**: 60 ticks to full 75/480 height; fade `fade_out 0 0 0 30` at tick 15 → alpha 0.5^1.9 = 0.268.
- **Interp films**: `playback X film interp 20` with the character 100 units from the film start → refused, no film
  plays.
- **Videos** (on this machine): `intro.bik` 512×384, 15 fps, 91.47 s, Bink audio 44.1 kHz stereo; `outro.bik`
  512×384, 15 fps, 236.67 s, 22.05 kHz stereo (identical file in both sets); ffmpeg 7.1 decodes both to the end
  without errors.

## 9. AE vs vanilla

- FILM: identical except the 4-byte padding of each record (vanilla junk) in `SwingKonokoSet`, `OutroKonokoWalk`,
  `OutroTCTF01` (level 1), `OutroKonoko01/02` (level 2). OBAN: byte-identical in levels 1–2.
- BSL: level 1 identical. Level 2 `manplant_cutscene.bsl` (AE): the intro opens with an orbit shot instead of the
  `Camout01` cut — spawns the receptionist earlier, `ai2_takecontrol 1`, `chr_focus 3` (camera star = the
  receptionist), `cm_distance = 300`, `cm_orbit 0.07 720`, and restores `chr_focus 0`, `ai2_takecontrol 0`,
  `cm_distance = 33` after the intro. Note: a stop angle of 720° is never crossed (the angle wraps at 360°), so the
  orbit runs until the next camera command. `manplant_level_logic.bsl` (AE) adds `env_show 560 0` on save point 1.
  These commands (`chr_focus`, `ai2_takecontrol`, `cm_distance` as a variable) are AE-only extras for the allow-list.
  Corrected in milestone 5a Task 24 [L]: the hold test also compares the stop angle ± 360° and runs before the wrap,
  so 720° holds when the angle wraps after one full turn (back at the start angle). At 0.07°/tick a turn takes 5,143
  ticks, longer than the intro, so in the data the orbit still runs until the next camera command.
- `intro.bik` exists only in vanilla; `outro.bik` in both (identical).

## 10. Videos

`intro.bik`/`outro.bik` are Bink 1 (`BIKi`). `ffprobe` (ffmpeg 7.1, `/opt/homebrew/bin`) reads `binkvideo` +
`binkaudio_rdft`; a full decode of `intro.bik` to null finishes with no error; frames look right (checked at 60 s).
Godot 4 plays only Ogg Theora natively; this ffmpeg has `libtheora` and `libvorbis` encoders, so the one-time
conversion of R-VIDEO works here. The original played the intro once before level 0 loads and the outro after the
level 19 win splash.

As built (milestone 5a Task 29): Play converts `intro.bik` once with `ffmpeg -i intro.bik -c:v libtheora -q:v 7
-c:a libvorbis -q:a 5` into `user://video/intro.ogv` (vanilla: 7 MB, 91 s, 512 × 384 at 15 fps, a few seconds on the
M1 Max) and plays it at every interactive start (not in batch runs, not with `--no-intro`), 4:3 in any window; any key
or click skips it, also while it is still being converted (the conversion then finishes in the background).
*Superseded by milestone 6 (below): the intro plays once, not at every start; the conversion and the skip are unchanged.*
The splash screens are `TXMB` mosaics (`training_splash_screen`: 640 × 480 from six tiles, 256 + 256 + 128 wide in two
rows of 256, cut to 480), drawn over black keeping their aspect. Portraits are drawn at their virtual position scaled
by width/1024 and height/768 (mirrored by a negative width); level 1 names 8 portrait textures, level 2 11, all found.

As built (milestone 6): the intro plays **once** (`[play] intro_seen`, set after it played or was skipped, only when
the data has `intro.bik`), then the main menu. **Movies** replays the data's videos and the levels' openings: the
intro (vanilla only: AE has no `intro.bik`), the opening of every level reached in any save slot of the data set (in
level order), and the outro (`outro.bik`, both sets) once level 19 has been reached. Each video is converted once
into its own `user://video/<name>.ogv`. A level opening is the level played from save point 0 with its scripts,
Normal difficulty and nobody at the controls (the player's input ignored, the modal screens dismissed, no death
screen or win), until "the opening is over" (`OpeningWatch`): it begins when the scripts take her control (a
cutscene, the letterbox, or her input off) and ends on the first tick after that with her input back, no cutscene,
no letterbox and the camera following her; or when the level ends, after 10,800 ticks (3 min), or after 1,800 ticks
(30 s) when nothing has begun. Measured at save point 0 (both sets unless noted): level 1's opening has no
`begin_cutscene` (input off from tick 1, the camera follows again at 1055, input back at 1309); level 2's cutscene
runs from tick 15 to `end_cutscene` at 4667 (AE) / 4665 (vanilla); level 13 ends at 10117; AE level 14's cutscene
ends at 3074 with the camera moving until 3394; AE level 12 and vanilla level 14 never take her control (no
opening). Because `swing_cutscene` never calls `end_cutscene`, the letterbox and her input count, not the cutscene
flag alone. Mid-level cutscenes are not listed: they depend on the state the level built on the way there.

## 11. Open questions

1. Did the shipped game (retail 2001 / AE) let players skip cutscenes? Our engine source has the machinery but no
   key. Irrelevant for us (we add a skip) except as a reference for its feel. As built: Esc or Enter (§6, Task 30).
2. `chr_envanim` + `chr_animate` alignment: how the TRAM's root motion combines with the envanim position (characters
   survey). `KONOKOlev1_Outro2 770` third argument (characters survey).
   As built (milestone 5a Task 19) [L]: the environment animation replaces the root motion: the body's base is the
   OBAN matrix (after a +90° turn about X from the Max frame; with `norotation` its translation alone, i.e. facing 0,
   playtest 1), the feet are its point less the pelvis height; the character's own facing returns when it ends; frame 2 is applied in the first tick's Objects phase, one frame a tick, and the last frame is never
   applied (the animation ends when it is reached). The controller keeps the yaw; the drawn body takes the whole turn (play-through 5: level 14's scan, `ScanKonBox01`/`02` without `norotation`, lays her back 60° on the chair; with the yaw alone she stood). A
   driven character neither moves by itself, falls nor collides. The third `chr_animate` argument is a lock in ticks.
3. Dialogue line lengths in ticks (sound survey) decide every cutscene's real length; the "pause" dialogue name used
   after each line must exist as a sound (or default to 120 ticks). Answered (milestone 5a Task 21): a line lasts its
   sample's stored `Duration` (120 ticks when unknown); `sound_dialog_play_block pause` waits for the current line.
4. `gl_fog_start_changeto 0.92 60` (level 2 outro): ticks or frames; `timer_start` seconds or ticks. Answered: ticks
   for the fog change (Task 11), seconds × 60 ticks for the countdown (Task 26 [L]); §6 item 6.
5. Hypo bit in level 2 films (43 records): which films and whether the character has hypos (then playback would use
   one).
6. The patrol-script films `alarm1/2`, `pod2alarm1/2` are missing: are those scripts ever called by a patrol path
   (path survey)? If so, the original printed an error and the AI fell off its patrol.
   As built (Task 20): a missing film is the allow-listed `film <name>` warning and ends the AI's current path [L].

## Spec amendments (proposed)

1. §3.4 "`cinematic_start`/`stop`: letterbox bars slide in/out, input locked, HUD hides" → the letterbox, input lock,
   HUD hiding, AI passivity and cinematic holster belong to `begin_cutscene`/`end_cutscene` (and `letterbox`,
   `input` alone); `cinematic_start`/`stop` are sliding portrait inserts (§4.4). Both are in scope.
2. §3.4 "`cm_reset` (back behind Konoko with a short blend)" → instant cut to the follow camera (busy false at once);
   any blend is an optional modern touch that must not change script timing.
3. §3.4 "`_block` waits" → every `_block` camera command (and `sound_dialog_play_block`) waits for the **previous**
   move to finish, then starts its own and returns; `cm_wait` waits for the current one. Interpolation targets are
   frame 0 of named OBAN instances; `cm_anim` plays an OBAN one frame per tick.
4. §3.4 "Films … synchronised with the camera by `cutscene_sync`" → films and camera stay in sync because both run on
   the same ticks; `cutscene_sync` is a wall-clock catch-up switch and is a no-op for us. Films are recorded
   **input** played through the normal character controller (any character) — the controller must accept the full
   film input (R-FILM-INPUT); this is new work for milestone 5a's character task, not just for cutscenes.
5. §3.4 Skip: define the scope and end (R-SKIP-SCOPE/RUN): many level 1 "cutscenes" use `input 0` without
   `begin_cutscene`, and `swing_cutscene` ends with `letterbox 0`, not `end_cutscene`. A skip must stop at modal
   screens (`splash_screen`, `text_console`) and level end. Sound commands must update state silently during the skip.
6. §5 risk "anything that waits on real time": found and listed in §6 — only `splash_screen`, `text_console`
   (modal, outside ticks), dialogue without a known length, `cutscene_sync`, mixer volume ramps. The script engine
   must treat the modal ones as pauses of the whole world, and the sound survey must give every dialogue line a
   length in ticks.
7. §3.4 "Intro/outro videos": only `intro.bik` matters for 5a (outro follows level 19); AE has no `intro.bik`; ffmpeg
   with Theora/Vorbis encoders is present here, so the optional item is cheap.
8. §3.4 add: `chr_envanim` (character driven by an OBAN), `env_setanim`/`env_anim` on scenery, portrait inserts,
   `cm_orbit`, `cm_detach`, `cm_jello`, `splash_screen` are used by levels 1–2 and need handlers (or allow-listed
   stubs: `cm_jello`).
9. §2 "Most-used commands … `cm_interpolate` (33+11 blocking)" → measured 32 + 10 in level 1 (35 + 13 in level 2
   vanilla, 34 + 13 AE).
