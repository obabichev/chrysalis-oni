# Throws, air moves and input → move mapping (hand-to-hand)

How Oni (Bungie, 2001) turns punch/kick input into Konoko's attack animations, how combos chain, how throws are
chosen and placed, and which air moves exist. This covers milestone 4's "which animation, when". What the attack data does on
a hit (damage, reactions, blocking, health) is in `combat.md`. Field layouts are in `animations.md`. The lookup model
(state, type, varient, shortcuts, R-ToState, R-Varient, R-Interrupt, R-Buffer) is in `movement.md` and is used
unchanged here.

**Sources.** Community wiki pages Moves (Konoko's in-game diary, with editor notes), Gameplay (melee tips), XML:TRAM
(ThrowSource, DirectAnimations, Pause, combo types), OBD:TRAM and OBD:ONCC (oni2.net, read 2026-10-12). The in-game
training text (`SUBTmessages`, AE `level0_Final`; the local copies are the Russian localisation, quoted here in
translation) and the training scripts `IGMD/EnvWarehouse/warehouse_training_scripts.bsl` and `warehouse_train2.bsl`.
Our decoded data: OniSplit XML of AE and vanilla `level0_Final` (all TRAM and TRAC), parsed by throwaway scripts
that merge Konoko's TRAC chain with our loader's rule, plus `onitool info`. All written in our own words. The leaked
source was not used.

Tags as in `movement.md`: **[D]** data, **[W]** wiki, **[T]** tutorial text/scripts, **[R]** our rule.
Units: 1 unit = 0.1 m, 1 tick = 1/60 s, frames = ticks.

**AE vs vanilla [D].** Konoko's merged lookup table is the same in both sets, except that one hit reaction was renamed
(`KONCOMhit_foot_ouch`: HitFoot in vanilla, HitFootOuch in AE). Every attack and throw field is the same. AE changed
only **first levels** (vanilla unlocks moves per chapter; AE sets them to 0) and added duplicate `Stunned` shortcuts
to throw targets. Two exceptions keep a level gate in AE: `KONCOMrun_throw_bk` and its target (level 9).

## 1. Key facts

1. **Every Konoko attack is a normal lookup** `(current state, type, varient)` in her merged collection. The input layer
   only has to pick the **type**. All ground attacks are fully atomic (0..65535) with the Combat varient, which
   R-Varient always allows [D].
2. **Combo order is not in the lookup.** Every combo step is `Standing → Standing`, so `(Standing, Punch2)` is found only
   if the engine already knows that this press is the second punch. The order of presses that gives Punch2, PPK, Kick3Fw
   and so on is fixed in the engine [W: XML:TRAM "hardcoded"]. Direct links in the data show the intended chains [D].
3. **A throw is the same input as a direction attack:** forward + punch/kick toward an opponent [T, W]. The data gives
   the activation distance, the victim's start offset and facing, and the victim's animation type (`ThrownN`). The
   victim's animation comes from the **thrower's** collection [D].
4. **Throw Y offset = the victim animation's frame-0 pelvis height minus the thrower's** for every throw in the game
   (all 57 throw pairs, max error 7e-7) [D]. Both fighters therefore stand on the same floor; X/Z are the only real placement.
5. **There is no double jump** [D]. No TRAM of any class starts a Jump from an air state. The air moves are the
   **jump flip** (crouch in the air) and **jump punches/kicks**. None of them has root motion or a height change. §6
   explains what the user probably remembers.

## 2. Konoko's hand-to-hand moves

Move names are from the diary (wiki Moves). "Lvl" is the **vanilla** first level (AE: 0). The vanilla gates match the
diary's chapter unlocks if chapters 5 and 7 have no level file of their own (chapter 5 = level 6, 6 = 8, 7 = 9, 8 = 10,
10 = 12). Active frames, damage and hit type are from the attack part (`combat.md` explains them).
`(A)` = replace-atomic shortcut. sp = soft pause (ticks).

### 2.1 Standing (state Standing; the first step of a move counts through shortcuts)

| Move (diary) | Input | TRAM | Type | From → to | Frames | Active, dmg, hit | sp | Lvl |
|---|---|---|---|---|---|---|---|---|
| Jab | P | `KONCOMcomb_p` | Punch | Standing → Standing | 16 | 8–11, 4, HitHead | 0 | 0 |
| (2nd punch) | P, P | `KONCOMcomb_p_p` | Punch2 | Standing → Standing | 21 | 7–10, 6, HitHead | 12 | 0 |
| Triple-Hit Haymaker | P, P, P | `KONCOMcomb_p_p_p` | Punch3 | Standing → Standing | 42 | 8–13, 10, KnockdownHead | 3 | 2 |
| Sledgehammer Heel | P, P, K | `KONCOMcomb_p_p_k` | PPK | Standing → Standing | 57 | 20–28, 20, KnockdownHead | 4 | 0 |
| Kick | K | `KONCOMcomb_k` | Kick | Standing → Standing | 30 | 11–13, 5, HitHead | 0 | 0 |
| (2nd kick) | K, K | `KONCOMcomb_k_k` | Kick2 | Standing → Standing | 33 | 14–16, 7, HitHead | 1 | 0 |
| Spinning Sidekick | K, K, K | `KONCOMcomb_k_k_k` | Kick3 | Standing → Standing | 48 | 15–20, 15, KnockdownHead | 1 | 3 |
| Crescent Moon Kick | K, K, fwd+K | `KONCOMcomb_k_k_kfw` | Kick3Fw | Standing → Standing | 52 | 11–16, 10, KnockdownHead, Unblockable; invulnerable 1–16 | 0 | 6 |
| Forward punch | fwd+P | `KONCOMpunch_fw` | PunchForward | Standing, RunStart(A) → Standing | 37 | 15–20, 10, KnockdownHead | 0 | 0 |
| Forward kick | fwd+K | `KONCOMkick_fw` | KickForward | Standing, RunStart(A) → Standing | 38 | 13–20, 8, HitHead | 0 | 0 |
| Side punch | left/right+P | `KONCOMpunch_lt` / `_rt` | PunchLeft / Right | Standing → Standing | 27 / 29 | 11–15, 10, KnockdownHead | 0 | 0 |
| Side kick | left/right+K | `KONCOMkick_lt` / `_rt` | KickLeft / Right | Standing → Standing | 38 | 13–15, 10, KnockdownHead | 0 | 0 |
| Back punch | back+P | `KONCOMpunch_bk` | PunchBack | Standing, RunBackStart(A) → Standing | 35 | 9–15, 10, KnockdownHead | 0 | 0 |
| Back kick | back+K | `KONCOMkick_bk` | KickBack | Standing, RunBackStart(A) → Standing | 36 | 10–16, 10, KnockdownHead | 0 | 0 |
| Low punch ("crouch+punch") | crouch+P | `KONCOMpunch_lowa` → `punch_lowb` | PunchLow, then Stand | Standing, CrouchStart(A) → PunchLow → Standing | 30 + 20 | 21–25, 11, KnockdownFoot, Low | 13 | 0 |
| Sweep | crouch+K | `KONCOMkick_low1` | KickLow | Standing → Standing | 47 | 22–30, 5, HitFoot, Low | 0 | 0 |
| Rising Fury Punch | crouch, release, P | `KONCOMpunch_heavy` | Punch | CrouchStart → Standing | 80 | 5–15 and 36–48, 20 each, KnockdownBody, HalfDamage; invulnerable 1–28 | 18 | 10 |
| Devil Spin Kick | crouch, release, K | `KONCOMkick_heavy` | Kick | CrouchStart → Standing | 80 | 13–27 (10, Unblockable) and 28–40 (10) | 3 | 8 |
| Willow Kick | back, then fwd+K | `KONCOMbk_fw_kick` | KickForward | RunBackStart → Standing | 62 | 30–36, 10, HitJewels | 0 | 4 |
| Twister Kick | left (right), then fwd+K | `KONCOMlt_fw_kick` / `rt_fw_kick` | KickForward | SidestepLeft/RightStart → Standing | 83 / 75 | 27–37, 20, KnockdownHead; invulnerable 0–19 | 0 | 12 |

Notes [D]: the side attacks carry **NoTurn**. The heavy moves are reached **only** through a CrouchStart shortcut
(primary from state None). CrouchStart is the state between crouched and standing, reached both when crouching and when standing up. The
Willow and Twister kicks need the to state of the first back step or sidestep (`run_bk_1stepa`, `ss_lt/rt_1stepa`,
atomic 14 / 10 frames).

### 2.2 Crouched

| Input | TRAM | Type | From → to | Frames | Active, dmg, hit | sp |
|---|---|---|---|---|---|---|
| crouch held + P | `KONCOMcrouch_punch1` | PunchLow | Crouch → Crouch | 25 | 5–7, 6, HitBody, Low | 3 |
| crouch held + K | `KONCOMcrouch_kick1` | KickLow | Crouch → Crouch | 46 | 14–20, 8, KnockdownFoot, Low | 1 |
| crouch + fwd + P | `KONCOMcrouch_punch_fw` | PunchForward | Crouch, CrouchWalk, CrouchRunLeft/Right → Crouch | 39 | 10–16, 10, KnockdownFoot, Low | 0 |
| crouch + fwd + K | `KONCOMcrouch_kick_fw` | KickForward | Crouch, CrouchWalk, CrouchRunLeft/Right → Crouch | 48 | 18–23, 13, KnockdownHead | 0 |

There is no crouched Punch/Kick without "low", and no crouched back or side attack [D]. The wiki's example chain
"punch → crouching punch → crouch+forward+punch → crouch+kick → side-roll" uses exactly these rows [W: Gameplay].

### 2.3 Moving (running, running backwards, sidestepping)

| Input | TRAM | Type | From → to | Frames | Active, dmg, hit |
|---|---|---|---|---|---|
| running + P | `KONOKOrun_punch` (Combat) | RunPunch | Running*Down, RunStart → RunningLeftDown | 48 | 19–26, 10, KnockdownBody |
| running + K | `KONOKOrun_kick` | RunKick | Running*Down → RunningLeftDown | 56 | 20–28, 10, KnockdownHead, stagger 21 |
| running back + P | `KONOKOrun_bk_punch` (Combat) | RunBackPunch | RunningBack*Down → RunningBackRightDown | 48 | 9–25, 10, HitBody |
| running back + K | `KONOKOrun_bk_kick` | RunBackKick | RunningBack*Down → RunningBackLeftDown | 53 | 17–31, 10, KnockdownHead, stagger 45 |
| sidestep left/right + P | `KONOKOss_lt_punch` / `ss_rt_punch` | SidestepLeft/RightPunch | Sidestep…Down → same side | 46 | 9–25, 10, HitBody (38 units sideways) |
| sidestep left/right + K | `KONOKOss_lt_kick` / `ss_rt_kick` | SidestepLeft/RightKick | Sidestep…Down → same side | 55 | 20–27, 10, KnockdownHead |

Running attacks keep running (to state Running*) [D]. There are **no Sprint-varient attacks**. Sprinting attacks
use the same rows, because sprint shares the Running states [D]. Data quirk [D]: `KONPISss_lt_punch` (a pistol file)
is in the set as type **Punch**, plain varient, from SidestepLeft…Down. It plays only if the engine asks for plain
Punch while sidestepping left. Under R-AttackInput (§3) it never plays.

### 2.4 Air (from the Falling* state the Fly animation leads to)

| Input | TRAM | Type | Reached from | → | Frames | Active, dmg, hit |
|---|---|---|---|---|---|---|
| P | `KONOKOjump_punch` / `jump_fw_punch` / `jump_lt_punch` / `jump_rt_punch` | Punch | Falling / FallingForward **and FallingBack** / FallingLeft / FallingRight | Flying / FlyingForward / FlyingLeft / FlyingRight | 55 | 14–25, 10, KnockdownHead, High |
| back+P | `KONOKOjump_bk_punch` | PunchBack | FallingBack, FallingForward | FlyingForward | 55 | 14–24, same |
| K | `KONOKOjump_kick` / `jump_fw_kick` / `jump_lt_kick` / `jump_rt_kick` | Kick | as for P | as for P | 100 / 100 / 55 / 55 | 15–40 (lt/rt 20–27), 10, KnockdownHead, High |
| back+K | `KONOKOjump_bk_kick` | KickBack | FallingBack, FallingForward | FlyingForward | 60 | 15–40 |
| crouch (Flip) | `KONOKOjump_crouch` / `_fw_` / `_bk_` / `_lt_` / `_rt_crouch` | Flip | the matching Falling* only | the matching Flying* | 112 / 112 / 60 / 70 / 70 | 27–112 (bk 41–76, lt/rt 30–37), 10, KnockdownHead, High |

All plain varient, atomic, end interpolation 6, **constant heights and almost no root motion** [D]. "Retreat" attacks:
the backward jumping punch and kick are meant to be used while jumping forward [W: Gameplay]. The data agrees: they are
reached from FallingForward [D]. The flip is an attack too: "the flip attack works when jumping forward or
backward" [T].

### 2.5 Getting up (from FallenBack / FallenFront)

| Input | TRAM (back / front) | Type | Active, dmg |
|---|---|---|---|
| P | `KONCOMgetup_kick_fw2` / `getupfront_p_fw` | Punch | 24–26 / 41–45, 10, KnockdownHead |
| K | `KONCOMgetup_kick_fw` / `getupfront_k_fw` | Kick | 23–25 / 41–45 |
| back+K | `KONCOMgetup_kick_bk` / `getupfront_k_bk` | GetupKickBack | 24–30 / 27–30; final rotation 180° |

Plain get-ups reuse movement types [D]: forward = Run (`getup_fw`), back = RunBackwards (`getup_bk`), left/right =
StandingTurnLeft/Right (`getup_lt/rt`), crouch + forward/back = CrouchWalk / CrouchWalkBackwards
(`getup_fw_crouch`, …, → Crouch). Every get-up is Invulnerable. The idle while lying down is Stand (`KONCOMfallen_back` / `_front`).
"Enemies getting up with an attack usually attack toward their feet" [W: Gameplay].

### 2.6 Throws (table in §5.4)

| Move (diary) | Input | Type | Lvl |
|---|---|---|---|
| Throw | fwd+P / fwd+K next to an opponent facing you | ThrowForwardPunch / ThrowForwardKick | 0 |
| Backbreaker (and the punch version) | fwd+K / fwd+P standing behind an opponent | ThrowBackwardKick / ThrowBackwardPunch | 0 |
| Running Lariat | running + P near an opponent facing you | RunThrowForwardPunch | 9 (AE 0) |
| Running Throw | running + K toward an opponent | RunThrowForwardKick | 0 |
| (from behind, running) | running + P behind an opponent | RunThrowBackwardPunch (tackle or `run_throw_bk`) | 0 / 9 |
| Disarm, Stepping Disarm | fwd+P / fwd+K next to an **armed** opponent | the same types, KONPIS/KONRIF pairs | out of scope (4b) |

## 3. Input → attack type [R-AttackInput]

Oni's attacks are relative to the character's facing. In the combat stance she faces the camera heading, so W/A/S/D
are her forward/left/back/right (milestone 4 spec §8); a press counts relative to the facing she is turning to
[R-StanceInput]. `dir` = the held move direction relative to facing,
reduced to one of None, Fwd, Back, Left, Right (a diagonal counts as its forward/back component [R]). `crouch` =
crouch held. `P`/`K` = a punch/kick press (buffered for R-Buffer's 8 ticks).

| Current state (lookup state = to state of the current animation, R-ToState) | Press | Type asked |
|---|---|---|
| Standing, RunStart, RunBackStart | P/K, dir None | Punch / Kick, or the combo step (§4) |
| Standing, RunStart | P/K, dir Fwd | **throw check (§5)**, else PunchForward / KickForward (or Kick3Fw after Kick2, §4) |
| Standing, RunBackStart | P/K, dir Back | PunchBack / KickBack |
| Standing | P/K, dir Left/Right | PunchLeft/Right / KickLeft/Right |
| Standing, CrouchStart | P/K with crouch held | PunchLow / KickLow |
| CrouchStart | P/K, crouch released | Punch / Kick → Rising Fury / Devil Spin |
| RunBackStart | K, dir Fwd | KickForward → Willow Kick |
| SidestepLeftStart / RightStart | K, dir Fwd | KickForward → Twister Kick |
| Crouch, CrouchWalk, CrouchRun* | P/K, dir Fwd | PunchForward / KickForward (crouched versions) |
| Crouch | P/K, other dir | PunchLow / KickLow |
| Running*Down (incl. sprint) | P / K | **run-throw check (§5)**, else RunPunch / RunKick |
| RunningBack*Down | P / K | RunBackPunch / RunBackKick |
| Sidestep{Left,Right}*Down | P / K | SidestepLeft/Right Punch / Kick |
| Falling* (in the air) | P / K | Punch / Kick; with dir Back: PunchBack / KickBack |
| Falling* | crouch pressed | Flip (`movement.md` already maps this) |
| FallenBack / FallenFront | P / K / back+K | Punch / Kick / GetupKickBack |

**R-DirFirst.** On a keyboard the direction key usually goes down a tick or two before the button, and the direction
alone already starts a step (`run1stepa`, `run_bk_1stepa`, `ss_*_1stepa`). The data covers forward and back with
replace-atomic shortcuts (PunchForward/KickForward and the four standing throws from RunStart(A); PunchBack/KickBack
from RunBackStart(A)) [D], but not left/right: `(SidestepLeftStart, PunchLeft)` is a hole. Rule: when the requested
attack has no candidate from a *start-step* state (RunStart, RunBackStart, SidestepLeft/RightStart) or from Walking*,
look it up from Standing instead and replace the step at once with a 6-frame blend. KickForward from
RunBackStart/Sidestep*Start is **not** a hole (Willow/Twister) and keeps its own entry.

**R-AttackHole.** Any other attack request with no candidate is dropped (R-Hole-Ignore). Examples: crouch + back + P,
running + back + P, PunchLeft from Running.

**R-CrouchTiming.** "Crouch, release, then punch" [W] is CrouchStart with crouch up. Crouch held + P in CrouchStart is
PunchLow (`punch_lowa` via CrouchStart(A)). KickLow has no CrouchStart entry, so crouch + K pressed together from
Standing must be served from Standing (`kick_low1`) before the crouch-down animation takes the state. Rule: a P/K
press arriving within 4 ticks of a crouch press from Standing is served as Standing + crouch held.

**Varient.** All ground attacks are Combat; R-Varient borrows Combat, so they play from the plain varient too. Air and
moving attacks are plain or Combat. No attack needs Sprint [D].

**First level [R-FirstLevel].** The player's moves are filtered by the TRAM's first level ≤ the current level number
(vanilla unlocks, AE `run_throw_bk`). Default: on, as in the original. A setting can unlock everything (AE-like).

## 4. Combos

### 4.1 What the data says

- Combo types [D, enum]: Punch2, Punch3, Punch4, Kick2, Kick3, Kick3Fw, PPK, PKK, PKP, KPK, KPP, KKP, PK, KP, PPKK,
  PPKKK, PPKKKK and direction repeats (PfPf … KdKdKd). **Konoko has Punch2, Punch3, PPK, Kick2, Kick3, Kick3Fw.**
  In the whole game only these are used, plus Punch4 (Muro) and PPKK–PPKKKK (Ninja). PK, KP, PKP, KPK, KPP, KKP and
  the direction repeats have no animation [D]. The wiki says the unused ones work if an animation is given that type [W].
- **Direct links** (0x40) follow the combo tree exactly [D]: `comb_p → comb_p_p`, `comb_p_p → {comb_p_p_p, comb_p_p_k}`,
  `comb_k → comb_k_k`, `comb_k_k → comb_k_k_k`. `comb_k_k_kfw` (Kick3Fw) is **not** linked. It is reached with a
  normal lookup after Kick2.
- **Pose evidence for the links [D]** (largest bone difference between the end of one animation and the start of the
  next, from the XML keys): `comb_p → comb_p_p` 11.6°, `comb_p_p → p_p_p / p_p_k` 15.6°, `comb_k → comb_k_k` 9.3°,
  `comb_k_k → k_k_k` 24°, `→ k_k_kfw` 11.2°. In contrast, `comb_p → idle` is 108°, and so is `comb_p → comb_k`. A jab ends
  in mid-swing, so it only looks right continued by its linked follow-up or blended out with its end interpolation
  (8 frames).
- **Pauses [D]:** `comb_p_p` soft 12, `p_p_p` 3, `p_p_k` 4, `k_k` 1, `k_k_k` 1, `punch_lowa` 13, `crouch_punch1` 3,
  `crouch_kick1` 1, `punch_heavy` 18, `kick_heavy` 3. Hard pause is 0 everywhere in Konoko's set.
- The wiki on these fields [W: XML:TRAM]: a direct link "widens the player input window", disables the end
  interpolation for the next combo animation, and makes the pauses count. Pauses are ignored when the link is taken. During the soft pause the
  player cannot enter new input but can still block. During the hard pause the player cannot block either.
- The tutorial [T]: "throw two punches one after another… throw the second **before the first has finished**" and
  "start the next action before the previous one ends". The scripts check the result with `chr_wait_animtype 0 punch2`,
  then `ppk`.

### 4.2 Rules

**R-ComboGrammar.** Each character keeps its *last attack type*, which stays valid while that attack plays and during
its pause. The next press maps to a type by this table (used only from Standing). If that type has no candidate for
the class, the press becomes the basic type of the button and direction (§3). That starts a new chain.

| Last attack | Press | Next type |
|---|---|---|
| Punch | P | Punch2 |
| Punch2 | P / K | Punch3 / PPK |
| Punch3 | P | Punch4 (Muro only) |
| PPK, PPKK, PPKKK | K | PPKK, PPKKK, PPKKKK (Ninja only) |
| Kick | K | Kick2 |
| Kick2 | K / fwd+K | Kick3 / Kick3Fw |
| anything else, or a direction other than the ones listed | — | basic type (§3); a direction press is never a combo step except Kick3Fw |

The unused types (PK, KP, PKP, …) are left out on purpose. Every class lacks them, so they would always fall back to
the basic type anyway.

**R-PressWindow** [L]. A punch or kick press made while the character is busy (an atomic animation, a hold) is kept
only if she will be free again within `InputBufferTicks + 1` = 9 ticks: the original looks the press up as usual, queues
it as the one next animation, and takes the queue back at once while the current frame plus the buffer plus one is
still before the animation's end. So only presses on the last 9 frames of an attack (frames 7–15 of the 16-frame jab)
count; an earlier press is dropped, and the latest press in the window replaces an earlier one (one next move at most).
An early press is still looked up at once, though: what it finds starts at once when it may replace the atomic
animation (a shortcut with the replace-atomic flag; the throws keyed from RunStart: forward + punch or kick three ticks
into `run1stepa` throws); only when nothing starts is it dropped (a press already waiting stays). Level 18's ending
needs it: film `ZomKonokoThrow` presses forward + kick on frame 48, the fourth tick of her first run step, for the
pistol disarm that gives her Griffin's gun (play-through 6: dropped, he kept the pistol and she had none; the rule
**assumed** from the film, which the original recorded, and the data's shortcut flag).
During a soft pause, a hit stun or a block stun the original refuses every attack animation, so an attack press then is
dropped too; and an attack waiting at the end of an attack that has a soft pause towards it (any non-link) is refused.
Ours drops attack presses during R-Pause and the non-link press waiting into one; during a stagger or a block hold a
press counts in its last 9 ticks like any busy time (holding block is a 1-tick hold renewed each tick).
The chain's last attack stays the combo's "previous step" for **10 ticks after** its animation ends, so a combo press
just after the end (once any pause is over) still continues the chain. Our melee AI keeps the generous buffer it was
built around (`MeleeBuffer.Ai`: a press waits for the end of the busy animation however early it came).
The player's rule is a setting (`[play] original_melee_buffer`, Settings > Gameplay "Original melee timing"):
`MeleeBuffer.Original` as above, or the remaster's default `MeleeBuffer.Modern` (the user's 2026-11-25 wish: "the next
hits should be read after the previous one ends, or right at its very end"): the same window and late combo, but a press
in the last 9 ticks of a pause counts too and is served when the pause ends, and a non-link press waiting at an attack's
end is kept through its pause rather than refused.

**R-ComboWindow.** A combo press counts if it arrives late in the current combo animation (R-PressWindow) or up to 10
ticks after its end. (The AI's: from 8 ticks before the animation started to its last frame.) Every combo animation is
fully atomic, so a step pressed during it starts **exactly at the end** of the current one. Whether the earlier attack
hit does not matter (nothing in the data ties combos to hits). A press later than that starts a new chain from the
basic type, after any pause.

**R-ComboLink.** When the next step is a direct link of the current animation: no pause, no end interpolation, and a
blend of **2 frames** (the end poses are within 9–24° of the linked starts, see above). Otherwise the current
animation's end interpolation is used, or the default 8 (`movement.md` R-Blend). Kick2 → Kick3Fw is not linked, so it
blends over 8 and after Kick2's 1-tick soft pause.

**R-Pause.** When an attack ends **without** a linked follow-up, the character is in its to state but locked for
`hard + soft` ticks. During the hard pause nothing is accepted (no blocking). During the soft pause no new attack or
movement starts, but passive blocking works (`combat.md`). An attack press during the pause is dropped in the
original; the remaster's keeps one from the pause's last 9 ticks, and the AI's waits, both served when it ends
(R-PressWindow). The stand animation plays meanwhile. Effect: a missed third press after P,P costs 12 ticks of
recovery, and Rising Fury costs 18 [D values].

**Missed input.** If no press arrives in time, the chain ends: the end interpolation blends to the idle, any pause
applies, and the next press starts with the basic type [R-ComboWindow + R-Pause].

### 4.3 Timing (ticks)

| Chain | Steps (frames, hit window) | Total until free |
|---|---|---|
| P, P, P (Haymaker) | 16 (8–11) → 21 (7–10) → 42 (8–13), then soft 3 | 79 + 3 |
| P, P, K (Sledgehammer) | 16 → 21 → 57 (20–28), soft 4 | 94 + 4 |
| K, K, K (Spinning Sidekick) | 30 (11–13) → 33 (14–16) → 48 (15–20), soft 1 | 111 + 1 |
| K, K, fwd+K (Crescent Moon) | 30 → 33 → soft 1 + blend → 52 (11–16) | 116 |
| P, P, stop | 16 → 21, then soft 12 | 37 + 12 |

## 5. Throws

### 5.1 Data [D unless tagged]

Throw part (`.raw` at 0x24, 24 bytes; OniSplit `<ThrowSource>`):

| Field | Meaning |
|---|---|
| `x, y, z` (TargetAdjustment Position) | Victim position at the first frame, in the **thrower's character frame** (+X left, +Z forward). **y = victim animation height[0] − thrower animation height[0]** in all 57 throw pairs of the game (every TRAM with throw data) (max error 7e-7): a pelvis-to-pelvis offset, so it needs no vertical move when both stand on the same floor |
| `angle` (rad) | Victim facing = thrower facing + angle. Only **π** (forward throws: face to face) and **0** (backward throws: the thrower stands behind the victim, both facing the same way) occur [D]. "0 leaves the target facing away from the thrower" [W] |
| `distance` | Activation range: "the throw can be triggered if it is within this range" [W]. Konoko: 10–20. The placement distance √(x²+z²) is 9–16, sometimes larger than the range (`run_thw_fw_k`: range 15, placement 15.9) |
| `target type` | A `ThrownN` type (1–17). The victim's animation is that type **in the thrower's collection** |

Other facts:

- **Targets live with throwers.** Every class that throws carries its `_tgt` TRAMs in the same TRAC as its throws.
  The `ThrownN` numbers are **not** consistent across classes (Konoko's Thrown6 is the running kick throw, the
  Striker's and Ninja's Thrown6 is a running punch throw), so the victim's animation must come from the thrower's set.
  Classes without throws of their own (thug, gen_m, …) inherit their parent's pairs [D].
- **The victim's state is in the data.** A `_tgt`'s from state plus shortcuts lists the states a victim can be thrown
  from. Standing throws (Thrown1–4): Standing, Crouch(A), Stunned(A); the backward ones also Walking*(A). Running
  throws: Thrown5/6 also Running*Down and Walking*; Thrown7 RunningBack*Down and Walking*; **Thrown10 (tackle) only
  Running*Down**. Not throwable at all: air states, Fallen*, CrouchRun, Sidestep*.
- **Two running "from behind" punch throws share one key** (RunThrowBackwardPunch, Combat, from Running*Down):
  `run_throw_bk` (range 15, victim standing/walking/running backward, level 9) and `run_tkl_bk_p` (tackle, range 20,
  victim **running away**). The victim's state separates them.
- **Thrower** animations: ThrowSource flag, **Invulnerable** flag (whole animation), fully atomic, NoTurn by the
  ThrowSource flag [W], end interpolation 6 (except `throw_bk_k` and `run_thw_fw_k`: 0). The standing throws are
  reached from Standing and RunStart(A), the running throws from Running*Down/6. `run_throw_fw` and `run_throw_bk` also
  carry an attack part (29–39, 10, KnockdownHead, High; the forward one Unblockable) that can hit bystanders.
- **Victim** animations: ThrowTarget flag, Combat varient, atomic, mostly Invulnerable (flag or range, e.g.
  `throw_fw_p_tgt` 0–103), several DropWeapon. **Self-damage** entries are applied to the victim at given frames. Most have an
  Unblockable attack part. A thrown body hurts anyone it hits, teammates included [W]. Every unarmed target ends in
  **FallenFront or FallenBack** [D] (then the lying idle `fallen_*` and a get-up, §2.5).
- **Disarms reuse the same keys.** `KONPISthrow_fw_p` / `KONRIFthrow_fw_p` / `KONPISthrow_fw_k` / `…_bk` are type
  ThrowForward/BackwardPunch/Kick with the **Combat** varient (the thrower's), in `konokocore`. Their targets
  (Thrown11–16) carry the **victim's** weapon varient (RightPistol, RightRifle). So the engine must keep candidates
  from the parent collection that share the child's (state, type, varient) key, and choose between them by what
  the victim can play. **Our loader's merge rule (a child group hides the parent's group, `animations.md`) drops the
  disarm throws.** That does not matter for milestone 4 (unarmed victims), but milestone 4b must revisit it.

### 5.2 Selection [R-Throw]

On a request for a throw-capable type (§3: fwd + P/K from Standing/RunStart; P/K while running):

1. **Kind.** Standing → Throw{Forward|Backward}{Punch|Kick}; Running*Down → RunThrow{Forward|Backward}{Punch|Kick}.
2. **Front/back [R-ThrowSide].** For each opponent, take the angle between the victim's facing and the direction from
   the victim to the thrower. Within ±90° → *Forward* (the victim faces the thrower, matching angle π). Otherwise →
   *Backward* (matching angle 0).
3. **Candidates** = the thrower's entries for `(state, kind)` that pass R-Varient and R-FirstLevel, keeping parent
   entries that share the key (see Disarms). For each candidate and opponent check:
   - horizontal distance between the two character positions ≤ the candidate's `distance` [W];
   - the opponent is in front of the thrower: bearing within ±45° of the thrower's facing [R-ThrowCone]. The player
     aims with the camera (the combat stance turns Konoko to it);
   - vertical: both on the ground, floor heights within the step height (4 units) [R];
   - the victim's current lookup state has a candidate for the target type in the **thrower's** collection, under the
     victim's own varient (this filters by stance, running, weapon) [D-backed];
   - the victim is not in an invulnerable frame range or flag, not already in a throw, and alive [W: "cannot be
     thrown between the invulnerable frames"];
   - the victim's start spot (§5.3) is not inside level geometry [R-ThrowSpace].
4. **Pick:** the nearest opponent. Among that opponent's candidates, prefer the one whose target needs the most
   specific victim varient (a disarm beats a plain throw when the victim is armed), then the weights [R].
5. **No candidate:** the press becomes the direction attack (PunchForward / KickForward) or the running attack
   (RunPunch / RunKick). Konoko has **no RunThrowBackwardKick**, so running + K behind someone is always RunKick [D].

### 5.3 Placement and play [R-ThrowPlace]

- On the throw tick both animations start together. The thrower's comes from its normal lookup (blend: shortcut length
  6 or the default 8). The victim's is chosen in the thrower's collection by `(victim state, ThrownN)`, with the
  shortcut's blend (6 or 10).
- Victim floor position = thrower position + R(facing) · (x, 0, z); victim facing = thrower facing + angle. Ignore
  `y` (it is the pelvis offset that the two height tracks already reproduce). Our [R]: the victim **slides** to the spot
  over the victim blend length instead of popping (the gap is up to range − placement ≈ 0–6 units).
- After that, each fighter follows its own root motion in its own frame. There is no further coupling. The victim is
  exempt from character–character collision until its animation ends (spec §3.1). Both keep level collision.
- Self-damage is applied at its frames. The victim's to state is Fallen*. Getting up follows `combat.md`.
- The thrower can't turn (NoTurn via ThrowSource [W]) and is invulnerable for the whole animation.

### 5.4 Konoko's throw pairs (AE = vanilla)

Positions are in the thrower's frame (x left, z forward). "End" = where the victim's root lies when its animation ends
(placement + its own root motion turned by the angle). Thrower travel is its own root motion.

| Type (input) | Thrower TRAM, frames | Range | Victim start (x, y, z), angle | Victim TRAM (type), frames | Victim from | Self-dmg (frame) | Victim end → state | Thrower travel |
|---|---|---|---|---|---|---|---|---|
| ThrowForwardPunch (fwd+P, face to face) | `KONCOMthrow_fw_p`, 98 | 12 | (−0.67, 1.41, 9.76), π | `KONCOMthrow_fw_p_tgt` (Thrown1), 140 | Standing, Crouch, Stunned | 20 (42) | (−0.8, 51.3) → FallenFront | 13.0 forward |
| ThrowForwardKick (fwd+K) | `KONCOMthrow_fw_k`, 87 | 15 | (−1.01, 1.45, 9.68), π | `KONCOMthrow_fw_k_tgt` (Thrown2), 115 | Standing, Crouch, Stunned | 20 (41) | (−0.6, **−42.7**) → FallenBack | 15.0 back |
| ThrowBackwardPunch (fwd+P from behind) | `KONCOMthrow_bk`, 160 | 10 | (−0.12, 1.41, 8.98), 0 | `KONCOMthrow_bk_tgt` (Thrown3), 160 | + Walking* | 30 (70) | (1.2, −14.6) → FallenFront | 5.0 forward |
| ThrowBackwardKick (Backbreaker) | `KONCOMthrow_bk_k`, 121 | 10 | (−0.12, 1.41, 8.98), 0 | `KONCOMthrow_bk_k_tgt` (Thrown4), 130 | + Walking* | 30 (41), 40 (79) | (−0.5, 21.4) → FallenFront | 10.2 forward |
| RunThrowForwardPunch (Lariat) | `KONCOMrun_throw_fw`, 100 | 15 | (−0.67, 1.45, 14.97), π | `KONCOMrun_throw_fw_tgt` (Thrown5), 156 | + Running*, Walking* | 20 (29) | (3.4, 31.0) → FallenFront | (−6.3, 1.1) |
| RunThrowForwardKick (Running Throw) | `KONCOMrun_thw_fw_k`, 104, → RunningLeftDown | 15 | (−0.67, 1.45, 15.90), π | `KONCOMrun_thw_fw_k_tgt` (Thrown6), 150 | + Running*, Walking* | 10 (27) | (−0.3, 75.4) → FallenFront | 47.6 forward, keeps running |
| RunThrowBackwardPunch | `KONCOMrun_throw_bk`, 100 (lvl 9) | 15 | (−0.60, 1.45, 14.19), 0 | `KONCOMrun_throw_bk_tgt` (Thrown7), 160 | Standing, RunningBack*, Walking*, Stunned | 20 (29) | (−1.5, −1.9) → FallenFront | (−6.3, 1.1) |
| RunThrowBackwardPunch (tackle) | `KONCOMrun_tkl_bk_p`, 80 | 20 | (−0.13, 1.01, 11.86), 0 | `KONCOMrun_tkl_bk_p_tgt` (Thrown10), 80 | **Running*Down only** | 10 (34) | (−0.4, 41.1) → FallenFront | 20.5 forward |

Check against the wiki: "the forward+kick throw is great for knocking down people behind you" [W: Gameplay]. The data
puts that victim 42.7 units **behind** Konoko [D]. Since every angle is 0 or π, the data cannot show the sign of
the rotation.

**Verified (2026-10-12):** `KONCOMthrow_fw_p` / `_tgt` decoded by our `onitool info 0` (AE) match OniSplit's XML
exactly: Position (−0.672753, 1.4079914, 9.761051), Angle 3.1415927, Distance 12, TargetType Thrown1. Target:
Standing → FallenFront, 140 frames, invulnerable 0..103, attack 60–96 Unblockable 10 KnockdownHead, shortcuts
Crouch/10A, Stunned/6A ×2 (AE). The y = Δheight identity (9.46 − 8.05 = 1.41) holds for all 57 pairs in AE
`level0_Final`.

## 6. Air moves and the "double jump"

**What exists [D].** In the whole game the only animations that start from an air state are Fly, landings, LandHard/
LandDead, the flail, jump punches/kicks (incl. back), Flip, and weapon recoil/reload overlays. **No class has a Jump
(or JumpForward/…) type from Flying*/Falling*.** Konoko's air moves are the ten jump attacks and five flips of §2.4.
Every one of them has **constant pelvis heights** (7.0–10.1) and under 2 units of root motion. Vertical motion stays
with the ONCC physics (`movement.md` §5). No air move lifts her.

**When they are reachable [D + R-ToState].** All air moves enter only through `Falling*` shortcuts, and the Fly
animations go `Flying* → Falling*`. So an air move is possible from the moment the Fly animation starts, 7 ticks after
the jump press (the jump start is on the ground). They end in `Flying*`, so the next Fly goes back to Falling* and a
second air move would be possible in principle. But a flip lasts 60–112 ticks and a held running jump stays in the air
54 ticks. In practice that means **one air move per jump**, cut off by the landing (R-Land forces it through the
atomic range). Only long falls allow two.

**What the flip does [D].** The flip's position track shows the body **tucked**: from about frame 8 to 30 the feet
are up to **8.7 units** above the root (a plain Fly animation: at most 3.7), and the toe-to-head height drops to 7–8
(Fly: 14–17). So a flip clears obstacles about 5 units (0.5 m) higher than a plain jump at the same root height. The
tutorial says: "Press SHIFT (crouch) during a medium jump (SPACE) to do the flip. A flip while running or dashing
carries you farther and higher" [T], and the next training step asks for a jump-with-flip into the next area. The
diary says: "Jump, then press CROUCH in mid-air for higher, longer jumps. A great attack move!" [W: Moves]. The flip is
also an attack (High, KnockdownHead, 10 damage, active from frame 27 on the forward flip).

**What the user probably remembers.** Not a second jump, but one of these:
1. The **jump flip**: a second button press in mid-air (crouch) that makes Konoko somersault, tuck her legs and clear
   higher ledges. It looks and feels like a double jump. This is the most likely answer.
2. **Hold jump to go higher**: holding jump adds 0.03 units/tick² for 18 ticks (movement.md "Jump height"), nearly doubling the peak (10.6 → 18.1 units)
   [W, T; `movement.md` §5]. The ONCC page adds that jump can be pressed several times within that window [W]. Our
   R-Air (acceleration while held, within the timer) already covers this.

**R-FlipPhysics (proposed).** Faithful default: the flip changes only the pose and the collision shape. The capsule
follows the tucked body (R-Capsule from the feet offset: raise its bottom by the position track's floor-to-toe value
while airborne). Velocity is unchanged. If the user's sign-off finds flips too weak compared with "higher and farther" [T],
add a tunable `FlipJetpackRefresh` (restart the jetpack timer once per jump when a flip starts), off by default. We
cannot confirm from the data that the original did anything like it.

## 7. Special inputs and scope

| Input | Status |
|---|---|
| Double-tap forward → dash (Sprint varient) | Movement (milestone 3). No sprint-only attacks; dash + crouch = slide (a knockdown dodge [W], with an attack part in `run_slide`) |
| Crouch + direction | Escape moves (roll, cartwheel, side rolls; `movement.md`). Invulnerable and unthrowable for part of their length [W] |
| Crouch, release, P / K | Rising Fury / Devil Spin (CrouchStart, §2.1). Our timing: R-CrouchTiming |
| Direction, then fwd + K | Willow (back) and Twister (left/right): the to state of the first step decides (§2.1) |
| Combos | §4 |
| Disarms (fwd + P/K vs an armed foe) | Same keys as the throws, KONPIS/KONRIF pairs: **milestone 4b** |
| `KONCOMsuper_punch`, `super_kick`, `kick_fw_heavy` (KickForwardHeavy) | Present in the files but in **no** TRAC (AE and vanilla): unused, out of scope. The types PunchHeavy/KickHeavy are used only by Ninja and Striker "super" attacks. The ONCC superpunch/superkick chances are for the AI |
| Overpower / Daodan | ONCC flag; out of scope (spec) |
| Taunt, Hail, Act* | Not attacks; Taunt is Combat-only for Konoko (`movement.md`) |
| Block | Passive; `combat.md` |

## 8. Rules introduced here

R-AttackInput, R-DirFirst, R-AttackHole, R-CrouchTiming, R-FirstLevel, R-ComboGrammar, R-ComboWindow, R-PressWindow, R-ComboLink,
R-Pause, R-Throw (with R-ThrowSide, R-ThrowCone, R-ThrowSpace), R-ThrowPlace, R-FlipPhysics. The numbers in them
that the data does not give (8-tick buffer, 4-tick crouch tolerance, ±45° cone, ±90° side split, 2-frame link blend,
the slide-in) are named constants for the feel sign-off.

## 9. Suggested oracles

| Oracle | Expected |
|---|---|
| (Standing, Punch) → P during frames 0–15 | `comb_p` then `comb_p_p` exactly at tick 16, no pause |
| P, P, P | `comb_p` → `comb_p_p` → `comb_p_p_p`; types Punch, Punch2, Punch3 (the tutorial waits for `punch2`, `ppk`) |
| P, P, K | ends with `comb_p_p_k` (PPK); P, P then nothing → 12 ticks with no attack accepted after tick 37 |
| K, K, fwd+K | `comb_k_k_kfw` (Kick3Fw), not linked: blend 8 after 1 tick of soft pause |
| P then K | `comb_p` then `comb_k` (no PK animation) |
| fwd + P, no one in range | `KONCOMpunch_fw`; from `run1stepa` frame 3 it replaces the step (RunStart(A)) |
| left + P one tick after left | R-DirFirst → `KONCOMpunch_lt` (not a hole) |
| crouch, release, P | `KONCOMpunch_heavy` from CrouchStart; crouch held + P → `punch_lowa` → `punch_lowb` |
| back, then fwd + K | `KONCOMbk_fw_kick` from RunBackStart |
| fwd + P, victim standing 9 units ahead facing Konoko | `throw_fw_p` + `throw_fw_p_tgt`; victim snapped to (−0.67, 9.76) in Konoko's frame, facing her; victim −20 HP at its frame 42; ends FallenFront |
| same, victim facing away | `throw_bk` + `throw_bk_tgt` (−30 at 70); with K: `throw_bk_k` (−30 at 41, −40 at 79) |
| fwd + P at 12.5 units | no throw (range 12) → `punch_fw`; fwd + K at 12.5 → `throw_fw_k` (range 15) |
| fwd + K throw | victim ends 42.7 units behind Konoko, FallenBack |
| running + K at a running victim 14 ahead, facing her | `run_thw_fw_k` + Thrown6; Konoko ends in RunningLeftDown |
| running + P behind a victim running away, 18 units | tackle `run_tkl_bk_p` (range 20, Thrown10 needs Running) |
| running + P behind a standing victim, lvl < 9 | no throw (only `run_throw_bk` fits, gated) → `run_punch` |
| running + K behind anyone | `KONOKOrun_kick` (no RunThrowBackwardKick) |
| victim in Flying*/Fallen*/CrouchRun | never thrown |
| every throw pair, all classes | `y == tgt.height[0] − src.height[0]` within 1e-5; angle ∈ {0, π} |
| (FallingForward, Flip) | `jump_fw_crouch`; (Flying, Flip) → none (flip only after the Fly animation starts) |
| jump, back + P while FallingForward | `jump_bk_punch` → FlyingForward |
| any TRAM with an air from state and type Jump* | none (no double jump) |
| air moves | pelvis height constant (max − min < 1e-3), \|root travel\| < 2.2 |

## 10. Rules added while implementing (milestone 4)

- **R-FaceMove.** (For the player unarmed, replaced by the ruling "Fight movement", movement.md §11: same keys, same moves, she runs freely between them.) With a facing to keep (the player's combat stance: the camera heading; an AI: its target) the move
  direction relative to the facing picks Oni's families: forward runs,
  back runs, sidesteps, their first steps and stops, `run_ss`, `run_bk_ss` and `ss_lt/rt_run` transitions, the back jump
  and the crouch escapes (from the strafe and the back run the Slide, from the first sidestep step the escape as from
  standing; movement.md §6.3). The walk modifier walks forward only. Without a facing she finishes a back run or sidestep
  with its stop, then moves as in milestone 3.
- **R-SideStart.** A sidestep from standing is not started alike in all classes [D]. Konoko's set (`konoko_generic`, `red_*`, `k3`, `k4_L`, `CopfemA2`) has a one-step `RunSidestepLeftStart`/`RightStart` from Standing into a start state, then `RunSidestepLeft`/`Right`. Every other class placed with a gun has no start type: its `ss_*_start` is typed `RunSidestepLeft`/`Right` itself, from Standing straight into the sidestep, and it has no direct move to the other side from inside one. A move marked `MovementIntent.AnySideStart` asks for what the class has (`CharacterController.SideFirstStep`) and, to change sides, stops first. Only the friend sidestep marks its moves so far (ai.md §4.1): everything else still asks for the start type, and for these classes that asks for nothing, so they stand.
- **R-FaceTurn.** With a facing she turns toward it at 15° per tick (900°/s) in idles, locomotion, blocks and taunts,
  standing still too; attacks, throws and NoTurn animations keep their facing.
- **R-FaceSnap.** An attack starts facing the facing she is turning to, except the NoTurn side attacks and the throws
  (movement.md §11: in the player's free movement these snap too, a throw after trying her real facing).
- **Combat stance (replaces the soft lock, spec §8).** There is no player target. A punch or kick press starts the
  stance, which lasts while her combat mode does (the class's fight-mode timer, 300 ticks for Konoko, renewed by every
  press and every hit dealt or taken). In it her facing is the camera heading.
- **R-StanceInput.** A press's direction is relative to the facing she is turning to, not to how far she has turned.
- **Getting up by input.** Lying down, a direction relative to the facing gets up that way (§2.5's types); with crouch
  held, forward and back get up crouched; punch, kick and back + kick are the attack get-ups.
- **Final rotation.** An animation that runs to its end turns the facing by its final rotation (`getup_kick_bk`,
  `jump_bk_punch/kick`); the pose captured for the next blend is turned back so the body does not spin.
- **Throws.** A victim in a block animation cannot be thrown (no target lists the Blocking states); the thrower's
  candidate must be able to interrupt its current animation; the victim slides to its spot over the target's blend.
- **R-FlipPhysics (made concrete).** In the air the capsule's bottom is max(4, toe offset): the flip lifts it to 8.7. A
  capsule that comes to rest on something lands when a floor lies within its bottom. Measured with a running tap jump: a
  plain jump clears a 14-unit ledge, a flip 19. `FlipLift` (off; `--flip-lift`) restarts the jump-hold lift once per jump.
- **Input buffer.** R-Buffer's 8 ticks (punch and kick presses as well as jump and crouch) are one setting,
  `ControllerSettings.InputBufferTicks`, not a combat setting.
