# Movement: animation states, types, transitions and air physics

How Oni (Bungie, 2001) chains Konoko's movement animations, and what milestone 3's controller should do. Field
layouts are in `animations.md` (TRAM/TRAC) and `characters.md` (ONCC); this page covers how those fields are used for
movement.

**Sources.** Wiki pages XML:TRAM, OBD:TRAM, OBD:TRAC, OBD:ONCC, XML:StNA and Moves (oni2.net). Our decoded data:
OniSplit XML of AE and vanilla `level0_Final` (TRAM, TRAC, ONCC) and per-level vanilla ONCC, plus hex dumps from
`onitool dump`. The **in-game training text** (`SUBTmessages` in `level0_Final.raw`; both local copies are the Russian
localisation, cp1251) and the warehouse training BSL script (`IGMD/EnvWarehouse/warehouse_training_scripts.bsl`).
All written in our own words. The leaked source was not used.

Every statement is tagged:

- **[D]**: read directly from the data.
- **[W]**: stated by the community wiki.
- **[T]**: stated by the game's tutorial text or scripts.
- **[R]**: our rule. The data does not decide the behaviour, so we chose a rule that fits the data and looks right. These
  rules are named so tests and later milestones can refer to them.

Units: 1 Oni unit = 0.1 m (`OniSpace.Scale`). 1 tick = 1/60 s. Velocities are in units per tick.

**AE vs vanilla.** Every movement TRAM in Konoko's merged set is the same in both data sets: all 360 entries listed by
the script below have identical type, states, varient, weight, frames, flags, atomic range, shortcuts, root motion and
heights. Konoko's ONCC air constants are also the same in both. **Everything on this page holds for both data sets.**

## 1. The model

Each TRAM has a **type**, a **from state**, a **to state**, a **varient** and a list of **shortcuts**
(`animations.md`). Each character has a **current state** and an **active varient**. To change what the character
does, the game asks for a **type**. The animation is then looked up in the class's merged TRAC by (current state, type,
varient) [W: OBD:TRAM "animations are found by type… considers those that have a matching from state and varient"].

- **State** = the pose family the character is in at an animation boundary (Standing, RunningLeftDown, Crouch,
  Flying, …). Gait cycles alternate the foot that is down (`RunningLeftDown → RunningRightDown → …`), so a follow-up
  starts on the right foot.
- **Type** = the action that is asked for (Run, RunStop, Jump, Land, …). The input layer turns input into a type
  (§3.2).
- **Shortcut** `(from state, length, replace-atomic)` = "this animation can **also start** from that state, blending
  in over `length` frames". It is not a list of what can follow. Shortcuts turn into extra lookup entries with weight
  100 and are used only when their state differs from the primary from state [W: XML:TRAM]. A primary from state of
  `None` means "reachable only through shortcuts" (all of Konoko's landings, run stop, run slide and directional jump
  starts) [D]. A shortcut from state `Anything` matches every state (Konoko's `jump_idle`: type Fly from Anything,
  which is how walking off a ledge starts a fall) [D].
- **Varient** = mode bits (Sprint, Combat, Panic, weapon). Movement uses only plain, Sprint and Combat (§3.3).

### 1.1 States used by movement (TRAMState)

| State | Value | Meaning, from how Konoko's TRAMs use it [D] |
|---|---|---|
| Anything | 1 | Wildcard in shortcuts (Fly from Anything) |
| Standing | 7 | Idle stance; the end state of stops, landings, rolls and get-ups |
| RunStart | 8 | After the first run step (`run1stepa`); next is `runstart` or `run1stepb` |
| RunningLeftDown / RunningRightDown | 2 / 3 | Run cycle phase (which foot is down) |
| WalkingLeftDown / WalkingRightDown | 5 / 6 | Walk cycle phase |
| RunSlide | 12 | Lying at the end of the run slide |
| Crouch | 19 | Crouched idle |
| CrouchStart | 47 | Half-way between standing and crouched (stand↔crouch is 2 × 6 frames) |
| CrouchWalk | 35 | Crouch-walk (sneak) cycle |
| CrouchRunLeft / CrouchRunRight | 57 / 58 | Crouch-run cycle phase |
| Flying, FlyingForward/Back/Left/Right | 37, 39, 41, 43, 45 | In the air after a jump start (rising or early fall) |
| Falling, FallingForward/Back/Left/Right | 38, 40, 42, 44, 46 | In the air after the Fly animation ended or after flailing |
| SidestepLeft/RightStart, Sidestep…Down, RunBackStart, RunningBack…Down, WalkingBack…Down, WalkingSidestep… | various | Strafe/backward movement: Oni's keyboard A/D/S. Not needed by the milestone 3 controller (Konoko faces where she moves), kept for milestone 4's combat facing |
| RunAccel, RunJump, RunJumpLand, JumpForward, JumpUp, Sliding | 9, 13, 14, 28, 29, 4 | Not used by any Konoko TRAM (the wiki marks RunAccel "not used") |

### 1.2 Types used by movement (TRAMType)

| Type | Value | Asked for when [R unless noted] |
|---|---|---|
| Stand | 6 | Nothing to do (idle). Also the stand-up from Crouch/CrouchStart/RunSlide |
| StandingTurnLeft / Right | 7 / 8 | Turning in place while standing [T: the tutorial's "use the mouse to turn" step waits for these anim types] |
| WalkStart / Walk / WalkStop | 209 / 2 / 207 | Walk modifier held: from Standing / while walking / released |
| RunStart / Run / RunStop | 208 / 3 / 206 | Moving: from Standing / from RunStart, Running, Walking, CrouchRun / released while running |
| OneStepStop | 216 | Released while in RunStart (a single step) |
| Jump | 5 | Jump pressed (standing → `jump_start`; running → `jump_fw_start`; sidestepping → `jump_lt/rt_start`) [D] |
| JumpBackward | 19 | Jump pressed while running backwards (Konoko has no JumpForward/Left/Right TRAMs) [D] |
| Fly | 25 | Airborne with no other request (after a jump start; walking off a ledge) |
| FallingFlail | 220 | Falling far (§5.4) |
| Flip | 75 | Crouch pressed in the air: "jump flip" [T, W: Moves] (out of scope for milestone 3, cheap to add) |
| Land / LandForward / LandBack / LandLeft / LandRight | 24 / 40 / 43 / 42 / 41 | Touching the floor: no move input / moving forward / … |
| LandHard | 136 | Touching the floor after a long fall (§5.4) |
| LandDead | 141 | Lethal fall (Combat varient only; needs health, milestone 4+) |
| Crouch | 17 | Crouch held while standing; also the crouch idle |
| CrouchWalk / CrouchWalkBackwards | 59 / 61 | Crouch held + move + walk modifier (§6.2) |
| CrouchRun / CrouchRunBackwards | 58 / 60 | Crouch held + move |
| CrouchTurnLeft / Right | 142 / 143 | Turning in place while crouched |
| CrouchForward / Back / Left / Right | 144–147 | Crouch **pressed** together with a move direction: roll / back cartwheel / side escape, or the slide while sprinting (§6) [T] |
| Slide | 4 | Weapon and backward/side slides only; Konoko's unarmed forward slide is CrouchForward (§6.3) [D] |

## 2. Konoko's movement animations (AE = vanilla)

Merged set `TRACkonoko_animations > TRACkonokolev1_animations > TRACkonokocore_animations` (569 entries). "Depth" 0 is
`konoko`, 2 is `konokocore`. Every entry below has weight 100 and first level 0. Atomic `—` means none (stored as
start 1, end 0); `all` is 0..65535. Distance is Σ velocity (units) over the animation; speed is distance / frames.
`sc` lists shortcuts as `state/length` (`A` = replace atomic). Unless shown, varient is plain.

### Stand, turn

| TRAM | Type | From → to | Frames | Atomic | Notes |
|---|---|---|---|---|---|
| KONOKOidle1 | Stand | Standing → Standing | 70 | — | weight 100; sc Acting/6, Stunned/6 |
| KONOKOidle2 | Stand | Standing → Standing | 60 | — | weight 100 (equal chance with idle1) |
| KONOKOturn_left / turn_right | StandingTurnLeft / Right | Standing → Standing | 30 | — | **No root rotation, no root motion, final rotation 0**; the pelvis key is constant: a foot shuffle only |
| KONOKOidle_spec3 | Idle | Standing → Standing | 142 | — | Fidget after the ONCC idle timers (30,000 ticks); not needed |

### Run

| TRAM | Type | From → to | Frames | Atomic | Distance (speed) | sc / notes |
|---|---|---|---|---|---|---|
| KONOKOrun1stepa | RunStart | Standing → RunStart | 13 | all | 2.3 (0.18) | sc RunningBack…Down/10 |
| KONOKOrunstart | Run | RunStart → RunningRightDown | 17 | — | 11.2 (0.66) | sc CrouchRunLeft/8, CrouchRunRight/8 |
| KONOKOrun_lt | Run | RunningLeftDown → RunningRightDown | 19 | — | 16.8 (0.884) | sc WalkingLeftDown/15**A** |
| KONOKOrun_rt | Run | RunningRightDown → RunningLeftDown | 19 | — | 16.8 (0.884) | sc WalkingRightDown/15**A** |
| KONSPRrun_lt / rt (Sprint) | Run | RunningLeft/RightDown → other | 16 | — | 20.9 (1.31) | dash; primary only |
| KONOKOrunstop | RunStop | None → Standing | 20 | — | 7.0 | sc RunningLeftDown/10, RunningRightDown/10 |
| KONOKOrun1stepb | OneStepStop | RunStart → Standing | 17 | — | 5.7 | |

Run speed 0.884 units/tick = **5.3 m/s**, sprint 1.31 = **7.8 m/s**. It takes 30 ticks from standing to the run cycle
(13 + 17).

### Walk

| TRAM | Type | From → to | Frames | Atomic | Distance |
|---|---|---|---|---|---|
| KONOKOwalk_start_lt / _rt | WalkStart | Standing → WalkingLeftDown / WalkingRightDown | 25 | all | 4.3 (two entries, random pick) |
| KONOKOwalk_lt | Walk | WalkingLeftDown → WalkingRightDown | 30 | all | 6.7; sc RunningLeftDown/15 |
| KONOKOwalk_rt | Walk | WalkingRightDown → WalkingLeftDown | 30 | all | 6.8; sc RunningRightDown/15 |
| KONOKOwalk_stop_lt / _rt | WalkStop | WalkingLeft/RightDown → Standing | 20 / 18 | all | 3.0 / 4.2 |

Walk speed 0.224 units/tick = 1.3 m/s. **Walk steps are atomic**: a walk stop waits for the current step to end, but
Run interrupts it at once because `run_lt/rt` reach the walk states through replace-atomic shortcuts.

### Jump, fall, land

| TRAM | Type | From → to | Frames | Atomic | Notes |
|---|---|---|---|---|---|
| KONOKOjump_start | Jump | Standing → Flying | 7 | all | Crouch-and-push: height 9.32 → 7.22 → 8.57; last velocity 0.12 forward |
| KONOKOjump_fw_start | Jump | None → FlyingForward | 7 | all | Same motion as jump_start; sc RunningLeftDown/6, RunningRightDown/6, RunStart/6**A** |
| KONOKOjump_lt_start / rt_start | Jump | None → FlyingLeft / Right | 6 | all | 5.7 sideways; last velocity 1.2 sideways; sc Sidestep…/6 |
| KONOKOjump_bk_start | JumpBackward | None → FlyingBack | 8 | all | 5.5 back; last velocity 0.69 back |
| KONOKOjump_idle | Fly | Flying → Falling | 110 | — | **Height constant 10.14**, drift < 0.1/tick; sc **Anything/6** |
| KONOKOjump_fw_idle / bk / lt / rt _idle | Fly | Flying* → Falling* | 110 / 101 / 118 / 118 | — | Constant heights (9.62, 7.22, 9.37) |
| KONOKOjump_flail | FallingFlail | None → Falling | 70 | — | Constant height 10.21; sc Falling, FallingForward, Flying, FlyingForward/Back/Left/Right (all /6) |
| KONOKOjump_land | Land | None → Standing | 20 | all | sc Falling/6, Flying/6; knee bend 9.49 → 6.46 → 9.09 |
| KONOKOjump_fw_land | Land | None → Standing | 20 | all | sc FallingForward/6, FlyingForward/6; 5.7 forward |
| KONOKOjump_bk_land / lt_land / rt_land | Land | None → Standing | 20 / 22 / 22 | all | from the matching Falling*/Flying* |
| KONOKOjump_land_fw | LandForward | None → RunningLeftDown | 17 | all | sc Falling/6, Flying/6; lands into the run (8.4) |
| KONOKOjump_fw_land_fw | LandForward | None → RunningLeftDown | 17 | all | sc FallingForward/6, FlyingForward/6 (11.9) |
| KONOKOjump_bk_land_bk, lt_land_lt, rt_land_rt | LandBack / Left / Right | None → RunningBack… / Sidestep… | 20 / 25 / 25 | all | Landing into backward / sideways movement |
| KONCOMjump_land_hd (plain varient, in konokocore) | LandHard | None → Standing | 27 | all | sc **Falling/8, FallingForward/6, FallingLeft/6, FallingRight/6, not Flying**; end interpolation 6; deep crouch to 4.5 |
| KONOKOjump_crouch, jump_fw/bk/lt/rt_crouch | Flip | None → Flying* | 112 / 60 / 70 | all | Mid-air flip; sc the matching Falling*/6 |

All air TRAMs carry the InAir flag (unused by the engine [W]) and **constant heights**: vertical motion in the air
comes from ONCC physics, not from the animation (§5).

### Crouch, crouch-walk, crouch-run

| TRAM | Type | From → to | Frames | Atomic | Notes |
|---|---|---|---|---|---|
| KONOKOidle2croucha | Crouch | Standing → CrouchStart | 6 | — | 9.32 → 7.54 |
| KONOKOidle2crouchb | Crouch | CrouchStart → Crouch | 6 | — | → 5.40 |
| KONOKOcrouch_idle | Crouch | Crouch → Crouch | 49 | — | height 5.04; sc CrouchRun*/12 |
| KONOKOcrouch2idleb | Stand | Crouch → CrouchStart | 6 | — | |
| KONOKOcrouch2idlea | Stand | CrouchStart → Standing | 6 | — | listed twice in the TRACs (harmless) |
| KONOKOcrouch_walk | CrouchWalk | CrouchWalk → CrouchWalk | 42 | — | 9.8 (0.233/tick); sc CrouchRunLeft/Right/BackLeft/BackRight/8, Crouch/8 |
| KONOKOcrouch_walk_backwards | CrouchWalkBackwards | CrouchWalk → CrouchWalk | 42 | — | |
| KONOKOcrouch_run_lt / rt | CrouchRun | CrouchRunLeft ↔ CrouchRunRight | 26 | — | 9.9 (0.38/tick); sc Crouch/8 (lt only), RunningLeft/RightDown/15, CrouchWalk/12 |
| KONOKOcrouch_turn_lt / rt | CrouchTurnLeft / Right | Crouch → Crouch | 30 | — | no rotation, like the standing turns |

### Slide and roll

| TRAM | Type | Varient | From → to | Frames | Atomic | Notes |
|---|---|---|---|---|---|---|
| KONOKOrun_slide (depth 0) | **CrouchForward** | **Sprint Combat** | None → RunSlide | 41 | all | 38.3 forward (3.8 m) at about 0.93/tick; pelvis 8.04 → 0.89; sc RunningLeftDown/6, RunningRightDown/6; CanPickup |
| KONOKOrun_slide_getup | Stand | — | RunSlide → Standing | 30 | all | 6.0 forward |
| KONOKOrun_slide_crouch | Crouch | — | RunSlide → Crouch | 24 | all | |
| KONOKOrun_slide_run | Run | Combat | RunSlide → RunningLeftDown | 29 | all | 19.7 forward |
| KONCOMcrouch_fw ("roll") | CrouchForward | Combat | Standing → Standing | 46 | all | 30.8 forward; sc RunningLeftDown/6, RunningRightDown/6, RunStart/6**A**; end interpolation 6 |
| KONCOMcrouch_bk / lt / rt | CrouchBack / Left / Right | Combat | Standing → Standing | 49 / 47 / 47 | all | back cartwheel / side escapes |

To regenerate these tables: the scratch scripts parse the OniSplit XML, merge the TRAC chain with our loader's rule
and expand shortcuts into lookup keys. A C# test can do the same through `AnimationSet` (§9).

## 3. Choosing the next animation

### 3.1 Lookup

1. **Keys.** Each entry in the merged set gives a key `(from state, type, varient)` if its from state is not
   `None`, with its TRAC weight and the default blend (§4). It also gives one key per shortcut whose state differs from
   the primary one, with weight 100 and the shortcut's length and replace-atomic flag [W]. A shortcut state of
   `Anything` matches every current state [D: the only way to reach Fly from Standing, Running, Walking or Crouch].
2. **Candidates** = keys for (current state, requested type), filtered by varient (§3.3).
3. **Pick** one at random with probability weight / Σ weights [W: XML:TRAM, OBD:TRAC]. A single candidate always
   plays, even with weight 0 [W]. For determinism we use a seeded per-character RNG [R-Random]. Konoko's movement
   groups have equal weights (idle1/idle2, walk_start_lt/rt).
4. **Lookup state** is always the **to state of the current animation**, also when it is interrupted half-way
   [R-ToState, strongly suggested by the data]. Every replace-atomic shortcut that leaves an atomic start animation
   names that animation's **to** state (`jump_fw_start` sc RunStart**A** leaves `run1stepa` Standing → RunStart;
   `jump_lt_start` sc SidestepLeftStart**A** leaves `ss_lt_1stepa`; `jump_bk_start` sc RunBackStart**A**;
   `crouch_fw` sc RunStart**A**). These shortcuts only make sense if an interrupted animation is looked up by its to
   state. (Walk→run via WalkingLeftDown**A** fits either reading.)
5. **No candidate** (a "hole", §3.4): the request is not served from that state.

### 3.2 When a new animation starts [R-Interrupt]

Each tick the controller works out the type it wants from the input and the current state (§3.5). Then:

- **At the end of the current animation** (frame = frame count), it always looks up the wanted type from the to
  state. With no input this is Stand / Crouch / Fly, so loops repeat (`run_lt → run_rt → …`, `idle1 ↔ idle2`).
- **During the animation**, it looks up only when the wanted type differs from the current animation's type. A
  candidate can replace the current animation when the current frame is outside the atomic range `[start, end]`, or
  when the candidate came from a replace-atomic shortcut. Otherwise the request waits and is tried again each tick.
  The atomic frames are what count, not the Atomic flag [W]. The atomic range is all-or-nothing in Konoko's movement
  set. Of all 2,606 TRAMs, 1,044 have none, 1,482 cover the whole animation, and only 80 have a partial range (combat
  sidestep starts and startles).
- One-shot requests (jump, crouch-press) are kept for a short window, 8 ticks [R-Buffer], so a press during an atomic
  step is not lost. This matches the wiki's remark that direct links "widen the input window".
- **NoTurn** (0x100) blocks facing changes [W]. No movement TRAM has it. **ThrowSource/ThrowTarget** also block
  turning [W].

Hard/soft pauses and direct animations apply only to combat chains (no movement TRAM uses them [D]).

### 3.3 Varient [W + R-Varient]

The wiki says: when there is no animation for the character's active varient, the plain one is used. Combat mode is
entered on taking damage and ends when the ONCC fight-mode timer (0xC4C, 300 ticks) runs out. Sprint ("dash") is
entered by double-tapping forward [T: "tap W, release, press and hold W"; the training script then waits for
`KONSPRrun_lt/rt`]. Running in sprint makes footsteps loud [T].

The plain-fallback rule alone cannot be the whole story, because the tutorial asks for moves that only exist with
the Combat varient:

- "Start running, then press crouch" → **roll**: the only CrouchForward from Running is `KONCOMcrouch_fw` (Combat) [T + D].
- "Press back and crouch together" → **back cartwheel**: only `KONCOMcrouch_bk` (Combat) [T + D].
- "Dash, then press crouch" → **slide**: only `KONOKOrun_slide` (CrouchForward, Sprint + Combat) [T + D]. The wiki's
  Moves page also says the slide needs a dash, not just running.
- Getting up from a knockdown, running out of a slide (`run_slide_run`), and Taunt are also Combat-only for Konoko.

**R-Varient** (reproduces every tutorial move with no special cases):

1. A candidate is allowed when its varient bits are a subset of `active ∪ {Combat}`. Combat counts as Konoko's
   always-available fighting set. Panic and weapon bits are never borrowed.
2. Among allowed candidates, prefer the most bits shared with `active`, then the fewest bits outside `active`. Only
   then use the weights.

Effect on Konoko: the plain varient gives plain idles and runs (a plain entry has 0 extra bits, so it beats the Combat
ones), and run + crouch gives the roll. Sprint gives `KONSPRrun`, and sprint + crouch gives the slide (1 shared bit
beats 0). Combat (milestone 4) gives the KONCOM idles and stops. Swapping the order of the two tie-breaks gives the
same result for every key of Konoko's whole set under the plain, Sprint, Combat and Sprint + Combat varients (1,756
key/varient pairs) [D, checked by script]. Only plain and Sprint varients exist in milestone 3.

### 3.4 Holes and fallbacks [D + R-Hole]

Lookups the controller needs that have **no candidate**, checked with R-Varient for the plain and Sprint varients [D]:

| State | Missing type(s) | Fallback |
|---|---|---|
| Standing | Run, Walk | Not a hole: from Standing ask for RunStart / WalkStart (§3.5) |
| Walking*Down | Jump, Crouch, CrouchForward, CrouchWalk | Jump: buffer it and ask for RunStop/WalkStop first, or ignore it (R-Hole-Ignore). Crouch: WalkStop, then Crouch |
| RunStart | Crouch, Walk | Wait for RunStart to end (it is non-atomic after `run1stepa`) |
| Running*Down | Crouch (plain) | Crouch pressed while running is CrouchForward (roll/slide); crouch **held** while running is CrouchRun (sc Running/15) |
| Flying* | LandHard | LandHard needs a Falling* state: flail first (§5.4) |
| Crouch | Jump | Ignore (Konoko has no crouch jump) |
| CrouchWalk | **Crouch, Stand**, Jump | **R-Hole-Type**, below |
| CrouchRunLeft/Right | Stand, Jump | Ask for Crouch (sc /12), then Stand |

**R-Hole-Type**: when (state, type) has no candidate and the type is a "settle" type (Stand, Crouch), wait for the
current animation to end, then pick an entry of that type ignoring the from state, preferring the type's own loop
(from state = to state = its home state: Standing for Stand, Crouch for Crouch, e.g. `crouch_idle`), then any loop of the
type (R-CutsceneStand, cutscenes.md: the Combat lying loops `fallen_back`/`_front` are Stand loops too). Blend it in over 8 frames. For CrouchWalk → Crouch this
is seamless: `crouch_walk`'s last frame and `crouch_idle`'s first frame differ by at most 0.2° per bone [D].
Otherwise: **R-Hole-Ignore**, the request is dropped and the current animation goes on.

### 3.5 Input → wanted type [R-Input]

The milestone 3 controller only moves Konoko forward relative to her facing (she turns toward the input, §4), so the
mapping is small. `move` = a direction is held, `walk` = walk modifier, `crouch` = crouch held, `crouchPressed` =
crouch pressed this tick (buffered), `sprint` = Sprint varient active.

| Current state | Input | Wanted type |
|---|---|---|
| Standing | none | Stand |
| Standing | move | RunStart (walk: WalkStart) |
| Standing | crouchPressed + move | CrouchForward (roll) |
| Standing | crouch | Crouch |
| RunStart | move / none | Run / OneStepStop |
| Running* | move (walk) | Run (Walk) |
| Running* | none | RunStop |
| Running* | crouchPressed | CrouchForward (roll; with sprint: slide) |
| Running* | crouch held after that, move | CrouchRun |
| Walking* | move (no walk) | Run (interrupts the step: replace-atomic) |
| Walking* | move + walk / none | Walk / WalkStop |
| Standing, RunStart, Running* | jump pressed | Jump |
| Crouch, CrouchStart | crouch + move | CrouchRun (walk: CrouchWalk) |
| Crouch, CrouchStart | crouch, no move | Crouch |
| Crouch* | crouch released | Stand |
| CrouchRun*, CrouchWalk | move + crouch released | Run (CrouchRun has sc to `runstart`) |
| RunSlide | crouch / move / none | Crouch / Run / Stand (in that priority) |
| any ground state | no floor below | Fly |
| Flying*/Falling* | none | Fly; FallingFlail per §5.4 |
| Flying*/Falling* | touching the floor | LandHard if hard (§5.4), else LandForward if move held, else Land |

**Sprint** [T + R-Sprint]: set when forward is pressed, released and pressed again within 15 ticks while standing or
running. It lasts while moving and ends on a stop, walk, crouch or jump landing. In the modern-camera scheme "forward"
means any move direction. We also offer a Sprint action key (a modern convenience).

## 4. Blending (interpolation)

- **Length** [W + R-Blend]: a lookup through a shortcut blends over the shortcut's length (Konoko movement: 6, 8, 10,
  12 or 15 frames). A lookup through the primary from state blends over 8 frames by default [W: "about 8 frames"].
  When the outgoing animation has a non-zero end interpolation (0x178; `crouch_fw`, `jump_land_hd`, the flips: 6),
  that value is used instead [W: "interpolates the first X frames of the next animation"]. Max interpolation (0x17A) is
  unused [W]. Shortcut lengths over all TRAMs: 6 (1,009), 8 (569), 12 (358), 10 (196), 15 (158), 4 (126), plus a few
  of 2, 5 and 9 [D].
- **What blends** [R-Blend]: capture the pose at the moment of the switch (bone rotations and pelvis height). For
  `t = 1..L`, show `nlerp(captured, newAnim(frame t), t/L)`. The root's horizontal velocity also blends linearly from
  the outgoing animation's last velocity to the new one over L. The wiki takes the DontInterpolateVelocity flag to mean
  the engine interpolates velocities when stitching; no TRAM sets that flag [W].
- **Why the default matters** [D]: in natural chains (to state = next from state) the poses already almost match
  (`run_lt → run_rt` at most 10°, `run1stepa → runstart` 7.5°, `walk_lt → walk_rt` 4.5°, `idle1 → run1stepa` 0.1°).
  Through shortcuts they do not (`run_lt → jump_fw_start` 101°, `run → run_slide` 99°, `run → crouch_run` 75°), and
  those shortcuts carry their own lengths of 6 to 15 frames.
- The milestone 2 sampler's one-tick "last frame → frame 0" blend stays for loops that continue without a lookup.

## 5. Air: jump, fall, land

### 5.1 ONCC air constants (offsets include the 8-byte header; confirmed with `onitool dump`)

| Offset | Type | OniSplit name | Konoko (AE = vanilla, all Konoko classes) | Meaning |
|---|---|---|---|---|
| 0x08 | float | FallGravity | 0.55 | "Mostly unused; only for predicting mid-air attack hits" [W]. 0.55 units/tick² would be about 200 m/s², so it cannot be the real gravity |
| 0x0C | float | JumpGravity | **0.06** | Gravity, units/tick² (21.6 m/s²) [W] |
| 0x10 | float | JumpStartVelocity | **1.1** | Upward speed at take-off, units/tick (6.6 m/s) [W] |
| 0x14 | float | MaxVelocity | **−4** | Fastest fall, units/tick [W]. Reached after 67 ticks / 133 units of free fall, about the lethal height |
| 0x18 | float | JetpackAcceleration | **0.03** | Extra upward acceleration while jump is held [W; T: "hold jump to jump higher"] |
| 0x1C | uint16 | FramesFallGravity | 7 | "Mostly unused" [W]; meaning unknown |
| 0x1E | uint16 | JetpackTimer | **20** | Ticks during which holding jump adds the jetpack acceleration [W] |
| 0x20 | float | MaxNoDamageFallingHeight | **45** | Falls shorter than this do no damage [W] |
| 0x24 | float | MaxDamageFallingHeight | **135** | Falls longer than this kill; in between, damage = (h − 45) / (135 − 45) × base health [W] |
| 0x44/0x48/0x49 | float/u8/u8 | JumpDistance/Height/Squares | 25 / 22 / 6 | AI only / unused [W] |

Other classes [D, all AE and vanilla ONCCs]: most humans 0.05 / 1.0 / 0.01 / 14 (Shinatama included), ninjas
0.07 / 1.3 / 0.06 / 14, elites and Mutant Muro 0.07 / 1.1 / 0.03 / 4, Tanker 0.06 / 1.25 / 0.012 / 16, red 0.06 / 1.1 /
0.025 / 18. FallGravity 0.55, MaxVelocity −4 and the fall heights 45 / 135 are the same everywhere. There is **no
air-control constant**.

### 5.2 Jump sequence

1. **Start** [D]: Jump plays `jump_start` (standing) or `jump_fw_start` (running; replace-atomic out of `run1stepa`).
   Both are 7 atomic frames on the ground with root motion and heights from the animation.
2. **Take-off** [R-Takeoff]: when the start animation ends (its to state is Flying*), set `vy = JumpStartVelocity` and
   ask for Fly (`jump_idle` / `jump_fw_idle`). This is the only point where the heights stop moving the pelvis
   upward (start ends at 8.57, Fly holds 10.14), so the body rises as the character leaves the ground.
3. **Vertical** [W + L + R-Air]: each tick `y += vy`, then `vy += −gravity + (jump held && ticksSinceTakeoff + 2 < JetpackTimer ? JetpackAcceleration : 0)`,
   with `vy` clamped to ≥ MaxVelocity (18 ticks of lift with JetpackTimer 20, "Jump height" below). Tap: peak 10.6 units (1.06 m), 38 ticks in the air. Full hold: peak 18.1 units
   (1.8 m, about Konoko's own height of 17), 53 ticks. The tutorial says holding jump goes "much higher" [T].
4. **Horizontal** [D + R-Momentum]: the Fly animations' velocities are under 0.1/tick, so they cannot carry a running
   jump. Momentum must come from the ground. `jump_fw_start` has the same velocities as the standing `jump_start`
   (−1.0 at frame 1), so using its root motion would stop a running Konoko dead. R-Momentum:
   - From a moving state (running, sprinting), keep the incoming horizontal velocity (the last ground animation's
     velocity, rotated by facing) through the jump-start and the whole flight. Ignore the start animation's own
     velocities (its heights still play).
   - From Standing, the start animation's root motion plays, and its **last-frame velocity** becomes the flight
     velocity (`jump_start` 0.12 forward ≈ straight up; `jump_lt_start` 1.2 sideways; `jump_bk_start` 0.69 back).
   - In the air, add the Fly animation's own small drift. No air control (no ONCC field exists; it can be revisited at
     the feel sign-off).
   Resulting running jump: 34 units (tap) to 48 units (held), 3.4–4.8 m. Sprinting: 50–71 units.
5. **Walking off a ledge** [D + R-Air]: when the floor is gone (more than the step-down height below), ask for Fly
   (`jump_idle` via sc Anything/6) with `vy = 0` and the current horizontal velocity.
6. **Turning** in the air changes facing only; the flight velocity does not turn [R-Air].

### 5.3 Landing selection [D + R-Land]

On touching the floor (the collision move reports floor contact while `vy < 0`), the Land request depends on input:
**LandForward** (`jump_land_fw` / `jump_fw_land_fw` → RunningLeftDown, keeps running) if a direction is held, else
**Land** (→ Standing). The state picks the right file: Flying/Falling → `jump_land*`, FlyingForward/FallingForward →
`jump_fw_land*`. Landing blends over 6 frames (shortcut lengths). Then `vy = 0`, horizontal momentum is dropped, and
the landing animation's root motion takes over.

### 5.4 Hard landing and flail [D + R-Hard]

- LandHard (`KONCOMjump_land_hd`, plain varient despite the name) is reachable **only from Falling\*** states, never
  from Flying\* [D]. A normal jump never leaves Flying, because `jump_idle` lasts 110 ticks and the longest jump lands
  after 54. So a hard landing needs the character to have switched to Falling: either the Fly animation ran out (fell
  for more than 1.8 s), or FallingFlail was played (`jump_flail`, reachable from every Flying*/Falling* state,
  to state Falling).
- **R-Hard**: track the highest y since leaving the ground. Ask for FallingFlail once `vy < 0` and
  `apex − y > MaxNoDamageFallingHeight` (45 units, 4.5 m; reached 39 ticks after the apex). On landing, ask for
  LandHard if `apex − floorY > 45`, else the normal landing. Both use the ONCC's own damage threshold, so "a fall that
  hurts looks like it hurts".
- **R-FallDamage** (demo D3; `Fighter.TakeFall`). On touchdown from `h = apex − floorY`: nothing up to
  MaxNoDamageFallingHeight (45); above MaxDamageFallingHeight (135) all her health; in between
  `round((h − 45) / (135 − 45) × the class's base health)` (ONCC Health, not the difficulty-scaled maximum). Original
  [W]: the two thresholds and the linear damage between them (§5.1). Assumed (not in the data or the docs): the damage
  is ordinary damage (invincible takes none, unkillable keeps 1, the hurt/defeated/die events run with no cause, she
  enters fight mode), it applies to every character, not only the player, and a fall that kills lands with LandDead
  (`KONCOMland_dead`, Combat varient; she stays down). A teleport (`chr_teleport`, a film's start, the harness's and the
  playthrough's moves, a restored save) starts the fall again where she is put, so a move out of the air never counts
  the height she had. The player's death by a fall is the usual death: the death screen and its retry.
- How the original picks the moment to flail is not in the data. The threshold is a named constant to be tuned at the
  feel sign-off.

### 5.5 Falling out of the level [R-VoidFall, ours]

Fall damage is applied on landing, so a character with no floor under her never lands. Found in playtest 4: the player
who left the level by a gap fell on with no death and no way back, and bodies fell until a float position stopped
changing (about −6.7e7). **The original is not in the data or the docs**: its levels put script volumes under their deadly
pits (`chr_set_health … 0`, level-completion.md), and nothing says what it does for a pit without one. **Ours:** the level
file's own bounding box (AKEV 0x4C, `Level.BoundsMin`; every placement of every level lies inside it, every floor too)
gives the void: **100 units under its lowest point or under its lowest trigger volume** if that is lower (`CharacterLifecycle.VoidMargin`, checked before the characters move). AE level 12 puts its death-fall volumes under its box (measured: the first version of this rule, box only, killed the level 12 harness's player on her way into one of them, which then never fired its script); other levels were not checked.
There is no floor to land on below that line, so a long legal fall onto a floor inside the level is untouched (it takes
R-FallDamage as above). Under the line:
- a living character takes all her health as ordinary damage (`Fighter.TakeScriptDamage`; not while a film drives her, or a cutscene or a script holds the player's input: the script finishes its scene first. Measured: level 13's dream lab drops the player from a platform during `laser_cutscene` and the scripts go on, so killing her there lost the level) and dies: the hurt event, then the Died event, the
  die function and the death drop run once, and the player's death flow follows (death screen, retry);
- an unkillable character (play-through 3) is defeated instead: it keeps 1 health, its defeated script runs once, and it is
  held at the line alive. [L] The original has no kill plane but a long-fall rule: a character in the air for more than
  5 seconds takes damage of all her health as a fall (not an "act of god"), which an unkillable one survives, defeated.
  Level 12's OutroNinja (unkillable, defeated script `outro`) knocked off the roof used to die with no defeated script, so
  the outro never fired and the level could not be finished (`VoidFallRealDataTests`);
- an invincible character is not killed (the flag means it cannot be hurt, and the playthrough harness's player has it: it is moved about the levels and sometimes ends over no floor, level 12 and 13) but is held at the line instead, so it does not fall on (inferred; a script that makes the player invincible and drops her would hold her there);
- a body, or a character left dead by the above, is retired as `Delete` retires one (R-Delete: no scripts, no drop; the
  corpse ring, the volumes and the registry forget it) one tick later;
- the player's own body is not retired (the level ends on her death); it is held on the line so it does not fall on;
- items (dropped weapons, power-ups) under the line are removed.
No state is added: the line is derived from the level, the rest is the fighters' own. A level with no bounds (zero box: box
worlds in tests) has no line. Measured with real data (tests `VoidFallRealDataTests`): the player in level 1 with the floor gone, once the opening has given her control, dies at the line (556 ticks later the level is lost through the usual die flow).
**Original vs modern:** the original's tool is the level designer's kill volume; a global kill plane is the modern
convention. We built the plane under the level's own bounds because a missing kill volume strands the player, and kept the
original's volumes untouched (they still fire first, as they sit higher).

## 6. Crouch and slide

### 6.1 Crouch enter / exit [D]

Standing → `idle2croucha` (6) → CrouchStart → `idle2crouchb` (6) → Crouch → `crouch_idle` (49, loops). Exit is the
mirror: `crouch2idleb` (6) → CrouchStart → `crouch2idlea` (6) → Standing. All four are non-atomic, so releasing crouch
half-way turns straight back. Crouched pelvis height 5.04 (standing 9.32). Crouch turns (`crouch_turn_lt/rt`, 30) work
like standing turns.

### 6.2 Crouch-walk and crouch-run [D + T + R]

- From Crouch: CrouchRun → `crouch_run_lt` (26 frames, 0.38/tick, 2.3 m/s, footstep at frame 20). CrouchWalk →
  `crouch_walk` (42 frames, 0.23/tick, 1.4 m/s, footsteps at 20 and 41).
- The tutorial: "press crouch, then move with WASD" is sneaking, and "sneaking steps are silent" [T]. Which of the two
  that is cannot be told from the data. **R-Crouch**: crouch + move = CrouchRun, and crouch + move + walk modifier =
  CrouchWalk (mirrors run/walk). Both ONCC "Footstep_Crouch" impacts are quiet in milestone 5's AI hearing.
- Running with crouch held (after a roll or slide that ends standing with both still held): Running → CrouchRun via
  sc RunningLeft/RightDown/15. CrouchRun → Run (crouch released) via `runstart` sc CrouchRunLeft/Right/8.
- Stopping: CrouchRun → Crouch via `crouch_idle` sc /12. CrouchWalk → Crouch is a hole, handled by R-Hole-Type (§3.4).

### 6.3 Roll and slide [D + T]

- **Roll** (run, then press crouch) [T]: CrouchForward → `KONCOMcrouch_fw` (46 frames, atomic, 30.8 units forward,
  pelvis down to 2.6, CanPickup) → Standing, end interpolation 6. Also from Standing with crouch pressed + move.
- **Slide** (dash, then press crouch) [T]: CrouchForward with Sprint → `KONOKOrun_slide` (41 frames, atomic, 38.3
  units at about 0.93/tick, pelvis 8.04 → 0.89) → RunSlide. Then, by input [R-Input priority]: crouch held →
  `run_slide_crouch` (24, → Crouch); move held → `run_slide_run` (29, 19.7 forward, Combat borrowed, → RunningLeftDown);
  nothing → `run_slide_getup` (30, 6.0 forward, → Standing). From start to standing, a slide covers 44 units (4.4 m)
  in 71 ticks.
- The capsule must shrink during slide, roll and crouch (pelvis height drops to about 1–5). We suggest capsule height
  = f(current pelvis height) [R-Capsule] (collision doc).
- Konoko's unarmed forward slide is type CrouchForward with varient Sprint + Combat, the only such TRAM in the game.
  Every other class's run slide is type Slide with Combat. Konoko's pistol/rifle slides are type Slide [D].
- **Side and back slides with a facing to keep** (R-FaceMove: a drawn weapon, the stance with free fight movement off,
  an AI facing its target; fix "armed side roll", playtest d8) [D + R]. Crouch pressed with a direction:
  - strafing (Sidestep*Down) → type **Slide**: `KONOKOss_lt_slide` / `ss_rt_slide` (plain, DoAim, 50 frames, 40.9 units
    sideways, pelvis down to 4.2; reached only by its shortcuts from the strafe states) back into the strafe;
  - running backwards (RunningBack*Down) → **Slide**: `KONOKOrun_bk_slide` (33 frames, 28.8 back) → RunBackSlide →
    `run_bk_slide_id` / `_run`. Both are original behaviour: these TRAMs exist for nothing else.
  - in the first sidestep step (SidestepLeft/RightStart) → the escape as from standing (`KONCOMcrouch_lt/rt`, W and S:
    the roll and cartwheel). **Ruling (ours, modern):** the original data has no move from that state, so there crouch
    probably did nothing until the strafe proper began, a dead window of about 5–10 ticks. Original: nothing; modern:
    the side escape, as free movement already does in its first step. Recommendation and choice: modern (the user
    expects a roll there).
  - A slide uses up the crouch press, as a roll does. With no direction held, or for a class with no Slide from that
    state, the press is not a slide (she carries on or stops as before). Before this fix the controller never asked for
    Slide, so armed she could not roll or slide at all once she had held A, D or S for a moment.
  - Open, unchanged: running forward + crouch with a gun is still the roll `KONCOMcrouch_fw`; the original may play
    `KONPISrun_slide` / `KONRIFrun_slide` (type Slide from Running, a low kick).

## 7. Turning and facing

- **Oni has no turning root motion** [D]: no movement TRAM has a final rotation (the non-zero ones are only startles,
  back attacks, throws and a few acting/special animations). The standing and crouching turn animations keep the pelvis
  key constant and have no root motion. In the original, facing is set directly by the mouse [T: "move the mouse to
  change your direction"]. The turn animations are cosmetic foot shuffles played while the facing changes in place.
  While running, facing follows the mouse with no special animation, and the root velocity (in the character frame)
  turns with it at once.
- **Modern-camera controller** [R-Turn]: Konoko turns toward the input direction (camera-relative).
  - Moving (run, walk, crouch-run, sprint): rotate facing toward the intent at up to `TurnRateMoving` (start value
    720°/s); velocity follows facing.
  - Starting from Standing with the intent more than 100° away from facing: play StandingTurnLeft/Right while rotating
    at `TurnRateStanding` (start value 540°/s), then ask for RunStart once within 30°. Otherwise start RunStart/WalkStart
    at once and finish the turn during the start step. The same rule with CrouchTurnLeft/Right applies when crouched.
  - Atomic animations (roll, slide, jump start, landing) and the air: no steering (facing frozen), like NoTurn. This
    keeps rolls and slides straight.
  - Milestone 4's combat facing (Konoko faces the camera, strafes with the sidestep/backward sets) reuses the same
    lookup with Oni's original key mapping.

## 8. Grounding

- **Heights are absolute pelvis heights above the character's floor point** [W: OBD:TRAM; D]. Oni has no foot IK.
  Pelvis Y = floorY + height[f] × bodyScale on the ground. In the air, pelvis Y = physics y + height[f] (the Fly
  heights are constant, so the body moves rigidly). The character's position stays the floor point (the capsule
  bottom). Stairs and slopes move the floor point, and the animation heights are not changed [R-Ground].
- **Floor contact comes from collision**: each tick, after the horizontal move, snap the position down to the floor if
  it is within the step-down distance; otherwise the character is airborne (§5.2.5).
- **Shinatama hovering (milestone 2 finding)**: the ONCC has **no** pelvis/foot offset. The only foot-related field,
  0xC5C "feet bits" (OniSplit FeetBones), is `LeftFoot RightFoot` in all 690 ONCCs and is unused [W]. The jump/shadow
  constants are the only height values, and the position track's per-frame floor-to-toe value was computed for the
  animation's own body. So in the original, a body playing another body's animations is placed by the animation's
  heights alone, and we expect `SH_generic` hovers there too (not verified in-game). Milestone 3 controls Konoko only,
  so this does not block it. Our suggestion: stay faithful by default, and later add an optional per-body cosmetic
  correction (lowest foot of the body's own idle frame 0 compared with the floor), off by default.

## 9. Suggested oracles for tests

| Oracle | Expected |
|---|---|
| Lookup (Standing, RunStart, plain) | `KONOKOrun1stepa`; then (RunStart, Run) `KONOKOrunstart`; then `run_rt`, `run_lt` alternating |
| Release in `run1stepa` (atomic) | waits to frame 13, then (RunStart, OneStepStop) `KONOKOrun1stepb` |
| Release in `run_lt` (non-atomic) | `KONOKOrunstop` at once via shortcut, blend 10 |
| Walk → run | `walk_lt` (atomic) replaced at once by `run_lt` via replace-atomic sc WalkingLeftDown/15 |
| Walk release mid-step | waits for the step's end, then `walk_stop_rt` / `_lt` by to state |
| Jump from `run1stepa` frame 3 | `KONOKOjump_fw_start` (replace-atomic sc RunStart) |
| Fly from any ground state | `KONOKOjump_idle` (sc Anything) |
| Landing from FlyingForward with forward held | `KONOKOjump_fw_land_fw` → RunningLeftDown |
| LandHard from Flying | none; from Falling `KONCOMjump_land_hd` |
| (Running, CrouchForward), plain / Sprint | `KONCOMcrouch_fw` / `KONOKOrun_slide` (R-Varient) |
| (Standing, Stand), plain | `KONOKOidle1` or `idle2`, never KONCOM/KONPAN |
| (CrouchWalk, Crouch) | hole → R-Hole-Type → `KONOKOcrouch_idle` |
| Jump physics, Konoko | tap: peak 10.64, 38 ticks; held: peak 18.11, 53 ticks (R-Air order of operations) |
| Free fall | `vy` reaches −4 after 67 ticks; 45 units take 38.7 ticks |
| Distances | run cycle 16.8/19 ticks; `run_slide` 38.3; `crouch_fw` 30.8; `run1stepa + runstart` 13.5 units in 30 ticks |
| AE vs vanilla | the movement lookup tables above are identical |
| ONCC bytes 0x08–0x27, `konoko_generic` | `cdcc0c3f 8fc2753d cdcc8c3f 000080c0 8fc2f53c 0700 1400 00003442 00000743` in both data sets |

## 10. Rules added while implementing (milestone 3)

The controller (`src/OniNextgen.Simulation/CharacterController.cs`) follows §3–§8. Running the rules against Konoko's
data showed where they needed to be more precise; these are our rules, tagged **[R]** like the others.

- **R-Passive.** A request that only means "nothing to do" (Stand while standing, the crouch idle while crouched, Fly
  in the air, Stand after a slide) is passive: it chooses what follows an animation that has ended and never
  interrupts one. Without it the run stop (to state Standing, not atomic) is replaced by the idle one tick after it
  starts, because R-Interrupt looks up whenever the wanted type differs from the current one.
- **R-Anything.** A key that names the current state wins over a shortcut from `Anything`; `Anything` answers only when
  no key names the state. Otherwise (FlyingForward, Fly) chooses between `jump_fw_idle` and `jump_idle` at equal
  weights, and half of all running jumps land with the standing-jump family.
- **R-Turn (refined).** Steering depends on the current animation's type, not on its atomic range (run starts and walk
  steps are atomic, yet §7 finishes turns during them): Stand, the standing and crouching turns, RunStart, Run,
  RunStop, OneStepStop, WalkStart, Walk, WalkStop, Crouch, CrouchRun and CrouchWalk steer; everything else (jumps, Fly,
  the flail, landings, rolls, slides) and the slide's follow-ups (from state RunSlide) keep the facing. Only on the
  ground.
- **R-Ledge / R-Land.** Losing the floor forces Fly and touching it forces the landing, through any atomic range; a
  LandHard request in a Flying* state falls back to Land. The landing starts on the tick after touchdown (on the
  touchdown tick the air animation is still current, with the feet already on the floor).
- **R-LandReach (playtest 3).** Falling, she lands on the highest floor under the foot square from where the feet were
  up to 6 units above them (more after a longer drop in one tick, or up to the capsule bottom with the feet tucked). The
  original bumps a falling character up to 6 units (or half its height) onto a floor its foot square touches [L]. Before,
  only the drop of the tick (at least 4 units when the capsule rested on something) counted: arriving at a crate's edge
  with the feet 4.0–4.3 units below its top, the rounded capsule bottom carried her along the edge in the falling
  animation for a few ticks before she landed ("she slides on the higher ground").
- **Jump height (playtest 3; matched in playtest 6).** In the original the held-jump lift is checked before the tick's move
  and only while the air-frame counter (1 on the take-off tick, 2 after its move) is below JetpackTimer, so it works for
  18 ticks, not 20 [L]: tap peak 10.64, held 18.11, which ours now matches (it had 18.64 until playtest 6). A running jump has
  the same vertical speed (the start's velocity estimate has no vertical part [L]), so the take-off carries only the
  horizontal velocity, as R-Momentum already does; the flip changes no velocity [L].
  What the flip changes is the reach: the original looks for a floor up to half-way between the feet (the lowest body
  part, so the tucked feet) and the pelvis [L], as our R-LandReach with R-FlipPhysics does.
- **The tutorial's ledge (level 1, laser room, playtest 3).** After the flip lesson the script asks for a dash and a
  jump-flip "up to the next level": the floor beyond x = −1026 is 23 units above the room's (−298 over −321). The
  script drops the forcefield along that edge (script group 2012, `env_show 2012 0`) only after the lesson's next
  lines, about 20 s after the flip; until then the edge blocks her at any height (as in the original), and so do
  `--no-scripts` runs. Once it is down, a running jump with jump held gets up, with or without the flip (18.11 + the 6-unit land reach ≥ 23) (from 4 units
  before the room's back wall, or from the target marker); a tap does not. `--flip-lift` is not needed.
- **R-Perch (playtest 3).** The original's body does not stand on floors, only its 3×3 foot square does [L]; our capsule
  can come to rest on a floor edge the foot square misses. When a fall is stopped that way (less than half the tick's
  drop done, a floor or wall contact, no floor under the foot square), she steps onto that floor (the nearest spot
  within the capsule radius, half-unit steps, eight directions, where the foot square finds it and the capsule fits)
  and lands. A wall contact counts too: wedged between a wall and an edge, the rounded capsule can touch the edge so
  steeply (more than 60° from the vertical) that the contact is a wall, and she hung there.
- **R-EdgeGap (playtest 3, revised).** Walking off a floor is refused like a wall when the fall would be caught: the
  fall from there is followed tick by tick as the air rule makes it (the step's speed kept, gravity, the capsule
  sliding off what it touches; at most 60 ticks or 60 units) and is caught when it comes to rest, as R-Perch sees it,
  before any floor under the foot square (R-LandReach). That covers a crate pushed against a wall (level 1 laser room,
  gap 5) and gaps she fits into at the top but not further down (level 1's desks and barrels, whose sloped sides narrow
  the gap to a wall). The first version only asked whether the capsule fitted 0.5 units below the floor somewhere
  within 2.5 units, in any direction: at such gaps she walked off, the fall stopped on the sloped side, R-Perch stepped
  her back onto the very edge, the landing's forward step walked her off again, and so on whatever the keys said (the
  "perch loop", found by the levels 1–4 gap sweep of playtest 3).
- **R-Unwedge (playtest 3).** A fall stopped (as R-Perch sees it) with no floor within R-Perch's reach, for 5 ticks in a
  row, moves her to the nearest spot (half-unit rings out to twice the capsule radius, sixteen directions, at her height
  and up to one radius higher) where the capsule fits and a fall is not caught (R-EdgeGap's test); the fall goes on from
  there. Before, a body wedged deep in a shaft that narrows below it (level 3, the sloped walls under the 54-high rims)
  hung in the air for good.
- **R-Capsule (made concrete).** The capsule floats with its bottom at the step-up height (4 units) and its top at
  max(4 + 2 × radius, 1.85 × pelvis height × body scale) (radius 3.5). Its top grows back (standing up) only where the
  bigger capsule fits.
- **Walk → run (§9).** By R-ToState, `walk_lt` (to WalkingRightDown) is replaced by `run_rt`, through `run_rt`'s
  replace-atomic shortcut from WalkingRightDown; §9's "`walk_lt` → `run_lt`" is the other reading of the same data.
- **Holes, measured.** For all 28 player starts (14 levels in each data set; 7 distinct classes) and both the plain
  and Sprint varients, the controller's requests without a candidate are exactly: CrouchStart × CrouchTurnLeft,
  CrouchTurnRight, CrouchWalk, CrouchRun (the crouch goes on to Crouch first); CrouchWalk × Run (settle into the crouch,
  stand, run) and CrouchWalk × Crouch (R-Hole-Type); Flying × LandHard and FlyingForward × LandHard (Land). Pinned by
  `MovementRealDataTests`.
- **Seen in Play (AE level 1, 2026-10-12).** Run 5.3 m/s (`run_lt`/`run_rt`), walk 1.3 m/s, crouch-run 2.1 m/s, roll
  (`KONCOMcrouch_fw`) 6.4 m/s, slide (`run_slide`, Sprint) 5.6 m/s; a running jump with the key held 20 ticks (about 13
  of them after take-off) peaks 16.5 units above the floor (feet −323.5 over −340). Walk checks: the longest fall is
  16.2–17.0 units in 13 levels; level 11's 28.6 is a jump off its stairs into the gap beside them
  (`docs/viewer-checklist.md`, milestone 3 findings).

## 11. Ruling "Fight movement" (ours: the user's decision, modern, away from the original)

**Original** [T, W]: in a fight the mouse keeps her facing where the camera looks, and W/A/S/D pick forward runs, back
runs and sidesteps relative to it (R-FaceMove, throws-and-inputs.md §10). **Ours**: for the player, in the unarmed fight
stance, moving is the same as out of it: she turns toward where she is told to go and runs, walks or sprints with the
milestone 3 rules, and faces the camera heading again when she stands. Setting: `FightMovement.Enabled`
(`src/OniNextgen.Simulation/FightMovement.cs`); false brings back the original's stance movement in full.

Why, measured (Konoko, flat floor, camera north; first tick at which she has moved 1 unit that way / her motion is within
15° of it / units per tick after 2 s, or "never" when her motion stays 45° off):

| Moving, then pressed | Stance before | Now, and out of a fight |
|---|---|---|
| Sprint, A or D | 9 / 24 / 0.83 (a 22-tick atomic `run_ss`, then the sidestep's speed) | 3 / 7 / 1.25 |
| Sprint, W+A or W+D | 2 / never / 0.88 ahead and 0.88 aside: she runs straight on, facing ahead | 1 / 3 / 1.25 |
| Sprint, S | 26 / 12 / 0.80 (first step and back start) | 15 / 14 / 1.25 |
| Sprint, S+A or S+D | 29 / never / 0.57 + 0.57 | 8 / 11 / 1.25 |
| Run, A or D | 9 / 24 / 0.83 | 3 / 7 / 0.885 |
| Run, S | 23 / 11 / 0.80 | 16 / 14 / 0.885 |
| Walk, A or D | never: she goes on walking forward | 7 / 7 / 0.225 |
| Standing, A or D (sprint) | 9 / 7 / 0.83 | 9 / 7 / 1.26 |
| Standing, S (sprint) | **9 / 6** / 0.80 | **26 / 23** / 1.26: the one case that starts later, the turn-in-place of §7 |

Sprint itself was never cut: the Sprint varient has run cycles only, and every side or back step in the stance dropped
it. In a fight she keeps the Combat varient, so the first run steps, stops and idles are the KONCOM ones (the first step
is up to 2 ticks quicker, the distance the same within 1.5 units); no animation was added, and root motion plays
unchanged, so there is no new foot sliding. `FightMovementRealDataTests` pins all this.

What stays as it was:

- **A drawn weapon.** She aims along the camera, so armed movement remains R-FaceMove, sidesteps and all (crouch from
  the strafe and the back run is Oni's side and back slide, from the first sidestep step the side escape; §6.3). So do films
  (`FaceCamera`), locked keys (`MouseTurn`) and every AI: only `PlayerBrain` sets `MovementIntent.FreeMove`.
- **R-DiagonalRun (ours, playtest d8; fix round 1).** Where she is held to the camera (a drawn weapon, level 1's
  lessons, the stance with free fight movement off), a diagonal key pair turned into its forward or back part: W+A or
  W+D ran her straight ahead, sprint included ("left and right do nothing while sprinting", the table's "never" rows).
  Now her **body** turns toward a move between ahead and a side, or between back and a side, by that angle up to 45°
  (`MoveDirections.DiagonalFacing`, applied in `CharacterController.Turn` when `MovementIntent.Diagonal` is `Run`):
  W+A runs (or sprints) her forward-left with the forward run; S+A runs her back-left with the back run. A or D alone is
  still the sidestep. `MovementIntent.Face` stays the camera heading, so:
  - **attacks, throws and rolls** never use the turned body: a press counts from the camera heading (R-StanceInput) and
    the attack, the throw search and the roll, cartwheel, side escape or slide start facing it (`AttackInput` snaps the
    body to the heading as in free movement; `FacingType` reads a crouch press against the heading and snaps to it);
  - **shots:** while the trigger is held, a press is buffered or the weapon is busy (`Weapon.TriggerBusy`: firing,
    warming up, its cooldown) the mode is `Hold`: out of a diagonal turn her body stands on the camera heading at once
    (a gap wider than 45° + one tick's turn, a fast mouse flick, still turns at the usual rate), and she runs straight on
    as before. Measured (AE, Konoko, flat floor, aim along the camera, mean barrel error from the screen centre;
    `FightMovementRealDataTests`): w1_tap standing 2.9°, running straight 4.1°, W+A with the trigger 3.1°; w2_sap
    2.5 / 3.2 / 3.3°; w3_phr 0.3 / 2.2 / 0.9°; w4_psm 0.5 / 0.4 / 0.4°; w6_vdg 0.0 / 1.3 / 0.1°; w9_scr 0.3 / 3.4 /
    0.4°, her body 0° off the camera at every shot.
  Not in free movement (the default unarmed stance already runs her where she is told), not for films
  (`PlayerBrain.DiagonalRun = false` on the film brain), locked keys or AIs. Original vs modern: the original held her to
  the mouse and, as far as we know, ran her diagonally with the body turned off the aim (no source to check it); the
  45° turn, its exceptions for attacks and shots, and its use with free movement off are our rules.
- **Attacks** still commit her (atomic, R-Pause). A press still counts from the camera heading (R-StanceInput), and when
  she has been moving elsewhere every attack starts facing the heading, side attacks too (`SnapFacing`, which keeps her
  blend speed going the same way in the world). The press is served as if from the stance state its direction would have
  put her in (`FightMovement.StanceState`), so the moves are the same keys: running that way counts as the back run or
  sidestep (S + punch `run_bk_punch`, A + kick `ss_lt_kick`), the first step as the first back step or sidestep (A + punch
  `punch_lt`), a crouch-run not forward as the crouch; in the air, flying sideways or back after a forward jump as the
  side or back jump (`jump_lt_kick`, `jump_rt_crouch`), by where she flies. The Willow and Twister kicks (S or A or D,
  then W + kick) are kept by remembering the direction pressed from standing, for the length of Oni's first step.
- **Throws** try her real facing first (a victim she is running at), then the camera heading.
- **Crouch** pressed with a direction from standing is the escape from the heading as before (W roll, S cartwheel, A/D
  side escapes), now also in the first step for S, A and D. While running or sprinting it is the roll or slide where she
  runs, in any direction, as out of a fight (the stance had none going sideways or back).

What changes as a consequence, by the same ruling: she shows her back when running away (blows land as from behind,
R-Behind, combat.md), the back-run stop's BlockHigh (`KONCOMrun_bk_stop`) is no longer reached, and after a stop the idle turns her to the
camera heading at 15° per tick with no foot shuffle (the turn animations cannot block; the KONCOM idles can). Walking with
A, D or S really walks now, and a walk takes the standing direction attacks (`punch_lt`, `kick_bk`). Her `jump_lt/rt/bk_start`
and landing families are not played unarmed: she jumps forward where she runs, and only the air attacks and flips keep
their side and back forms. After a back or side attack ends in its run or sidestep, a held direction leaves it at once
(`run1stepa` through its RunningBack shortcut, `ss_lt_run`).
