# Hand-to-hand combat data (attacks, reactions, blocking, health)

Survey for milestone 4 (spec `docs/superpowers/specs/2026-10-12-milestone4-melee-combat-design.md`). Byte layouts are in
`animations.md` (TRAM) and `characters.md` (ONCC); this page says what the fields **mean for gameplay** and which rules
we must invent where the data is silent. Throws, air moves and the input → move mapping are in
`throws-and-inputs.md`.

Evidence tags: **[W]** oni2.net wiki (OBD:TRAM and its raw0x14/raw0x13C pages, XML:TRAM, XML:StNA, OBD:ONCC,
OBD:BINA/OBJC/MELE, OBD:BINA/OBJC/CHAR, BSL:Variables, Combat moves, AE:Combat system), **[D]** measured on the data
(OniSplit XML of all 2,606 AE TRAMs and 2,022 distinct vanilla TRAMs, our decoder, our pose sampler), **[B]** a BSL
variable's documented default, **[R-…]** a rule we define because the data cannot decide it. Units: 1 unit ≈ 10 cm
(run speed 0.884 units/tick = 5.3 m/s), 1 tick = 1 frame = 1/60 s.

**AE = vanilla for combat.** Comparing every attack part (frames, bones, flags, damage, hit type, hit/stun/stagger
lengths) plus invulnerability, pauses, flags and direct links of the 2,022 TRAMs both sets share: the only difference
is `NINCOMkick_bk` (AE adds the High flag). The "AE combat system" wiki page describes an old, now obsolete mod; its
changes are **not** in the AE data [D].

## 1. Attack parts (TRAM .raw 0x14, 32 bytes each)

| Field | Meaning | Data (AE, 455 parts in 439 TRAMs) |
|---|---|---|
| bone mask | The bones whose geometry deals the hit [W] | Fists+wrists, thigh+calf+foot, or whole body (throw targets, spins) |
| knockback | Push applied to the victim when the hit lands [W] | **Always exactly 0.4 × damage** (0 exceptions in either set) [D] |
| flags | `1` Unblockable, `2` High, `4` Low, `8` HalfDamage [W] | none 239, High 88, Low 62, Unblockable 39 (+7 U+High, 2 U+Low, 2 U+HalfDamage), HalfDamage 13 (+3 combined) |
| damage | Hit points removed [W] | 4–35; 10 in 331 parts |
| start, end | First and last active frame, inclusive [W] | Extent count = end − start + 1 in 452 of 455 (3 end past the animation) |
| hit type | The animation **type** the victim plays when not blocked [W] | Only 8 values occur: KnockdownHead 278, KnockdownFoot 62, HitHead 51, KnockdownBody 36, HitBody 21, HitFoot 5, HitJewels 1, HitFootOuch 1. Never a Behind, Crouch, Fallen, Stagger or Blownup type: those are chosen by the engine (§4) |
| hit length | Frames the victim stays in the hit state; **> 20 upgrades the hit to a stagger** lasting max(30, hit length) [W] | 5 in 319 parts; 2–10 for jabs; 21–61 in 34 parts |
| stun length (blocked) | Frames the blocker is held in the block pose; ≥ 15 is "block stun" [W] | 8 in 402 parts (the authoring default); 10–40 otherwise |
| stagger length (blocked) | Frames of the stagger animation a blocker plays after blocking this hit [W] | 0 in 445 parts; 21–60 in 10 (running/front kicks: `KONOKOrun_kick` 21, `KONOKOrun_bk_kick` 45) |
| precedence | Meant to break ties between simultaneous hits [W] | 0 in AE, junk in vanilla: **unused** |
| extent index | Debug aid [W] | 0 in AE, junk in vanilla: unused |

Two parts per animation at most [W]; 16 TRAMs have two (e.g. `KONCOMpunch_heavy` 5–15 and 36–48,
`KONCOMkick_heavy` 13–27 and 28–40). The authoring default tuple (damage 10, KnockdownHead, hit 5, stun 8,
stagger 0) appears in 206 AE parts, mostly jump attacks, getup kicks and throw targets.

**High / Low** concern **blocking only** [W]: a High attack can be blocked only by a standing blocker (it gets through
to a crouching one), a Low attack only by a crouching blocker; neither flag = either stance blocks. They do not change
where the attack can physically reach. Every Konoko/Striker jump attack is High; low sweeps, slides and crouch
attacks are Low.

**HalfDamage**: when blocked, the attack still deals half damage, and the hit flash uses the animation's impact
particle (`0x140`, e.g. `konflash1`) instead of the blue block flash [W]. 18 parts have it (e.g. `KONCOMpunch_heavy`,
`STRCOMpunch_heavy`, `STRCOMkick_heavy`).

## 2. Extents, attack ring and max reach: what they encode

All three are AI-facing summaries [W: "used by the AI to figure out if an attack can reach", "visual debugging"].
They are **not** the game's hit test. We measured them against our own posed bodies (Konoko and Striker, every
attack, mesh vertices of the attack-mask bones) [D]:

- **Ring (0x64, 36 floats) and max reach (0x58).** Sector *i* covers the direction `10·i` degrees, measured
  **counter-clockwise seen from above, from the front toward the character's left** (+X): 90° = left, 180° = behind,
  270° = right. (`KONCOMpunch_lt` fills 10°–120°, `punch_rt` 240°–340°, `kick_bk` 90°–280°.) Each entry is the
  farthest horizontal distance reached by the attack bones' geometry during the active frames, measured from the
  character's position **at the start of the animation**, root motion included. Max reach = max of the ring. Our
  recomputation matches within 0.4 units for all 62 Konoko attacks and within 0.8 for Striker's (e.g.
  `KONCOMpunch_heavy` 25.94 vs 25.71, `KONCOMkick_fw` 18.62 vs 18.60). Unused sectors are 0.
- **Min/max Y (0x5C, 0x60)**: lowest and highest point of that geometry over the active frames, above the floor.
- **Per-frame extents (.raw 0x13C)**: one per active frame. Min/max Y = the attack geometry's height range that
  frame (within 0.3). Angle uses the ring's convention. Length is roughly the horizontal reach measured from the
  **current** root position (not the start): mean error 0.15–0.6 units on straight strikes (`comb_p`, `comb_k`,
  `run_punch`, jumps), but up to 10 units on side, back and spinning moves (`lt_fw_kick`, `kick_heavy`,
  `kick_low1`), whose stored extents seem to follow a forward-projection convention we did not pin down.
- **First / farthest extent (0xF4, 0x114)** are derived summaries [W].

**Consequence:** the ring and max reach are reliable "can this attack reach a target at bearing θ and distance d from
where I stand now" tables: perfect for the sparring brain and the soft lock. The hit test itself should use geometry
(§3).

## 3. Hit test [R-HitTest]

The data names the attacking bones but not the test. The engine has character **sphere trees** for collision
(`chr_debug_sphere`, "draws collision spheres for every character", `chr_collision_box`, "bounding box / bounding
sphere collision") [B], and "melee collision info" is a debug channel of its own (`chr_debug_collision`) [B]. Our
rule, faithful to that and to the bone masks:

1. Each tick, for every attack part whose `[start, end]` contains the attacker's current frame:
2. take the **bounding sphere of each bone in the part's mask** (centre = centre of the bone mesh's bounding box,
   radius = farthest vertex; TRCM/M3GM PNTA also stores a sphere) posed for this frame, scaled by body scale;
3. test it against the **bounding spheres of all 19 bones** of every other living character, posed for their current
   frame. Any overlap is a hit.
4. **One hit per target per animation** [W: "normally the target gets only one hit"]; the exception is two parts whose
   frame ranges overlap: then each part may hit the same target once [W]. A thrown victim's attack part (its
   `_tgt` animation, Unblockable, whole-body mask) may hit anyone, including allies; a character never hits itself
   with its own attack part [W].
5. Victims inside an **invulnerable** window are skipped entirely (no damage, no reaction, can't be thrown) [W]: the
   whole animation when its Invulnerable flag (0x3C bit 0x2) is set (226 TRAMs: Konoko's knockdowns and getups,
   throws), or frames `[0x180, 0x181]` when that range is non-empty (12 TRAMs, e.g. `KONCOMpunch_heavy` 1–28,
   `kick_heavy` 1–9, `comb_k_k_kfw` 1–16, `lt_fw_kick`/`rt_fw_kick` 0–19). A stored (0, 0) means none [R-Inv].
6. Simultaneous hits (both fighters hit each other on the same tick) all apply; precedence is unused [R-Trade].

Test the geometry at the tick's integer frame (no sub-frame sweep) [R-HitTest-Frame]: active windows are 3–30
frames long and the fastest fist moves about 1 unit per tick, well under a fist sphere's 1.6-unit diameter.

**Plausibility** (our poser, Konoko attacking a Striker who stands in `STRCOMidle1` facing her, roots `d` units apart
along her facing; victim arm spheres excluded / included) [D]:

| Attack | Active frames | Hits up to d (arms excl. / incl.) | vs crouching Striker (`STRIKEcrouch_idle`) |
|---|---|---|---|
| `KONCOMcomb_p` (jab) | 8–11 | 16.7 / 21.6 | 17.0 |
| `KONCOMcomb_p_p` | 7–10 | 15.5 / 20.2 | 15.6 |
| `KONCOMcomb_k` | 11–13 | 18.6 / 23.5 | 17.9 |
| `KONCOMkick_fw` | 13–20 | 22.0 / 26.3 | 21.0 |
| `KONCOMpunch_heavy`, part 1 | 5–15 | 12.3 / 16.6 | 11.0 |
| `KONCOMpunch_heavy`, part 2 | 36–48 | 32.2 | 31.9 |
| `KONOKOrun_punch` | 19–26 | 34.4 | 33.6 |

Two capsules of radius 3.5 cannot come closer than 7, so a jab connects between about 7 and 17 units (0.7–1.7 m;
the jab itself steps forward ~3.5 units). Active frames start 83–317 ms into the move (frame 5 of `punch_heavy` … frame 19 of `run_punch`). All plausible. A crouching
victim is still reachable by standing punches (the wiki's "High … hits if the enemy is crouching" agrees).

## 4. Hit reactions

### 4.1 What the victim can play (AE; every one of the 124 classes has all of these through its core collection)

| Type | From → to | Konoko (`konoko_generic`) | Striker (`striker_easy_1`) |
|---|---|---|---|
| HitHead / HitBody / HitFoot | Standing → Standing | `KONCOMhit_head1–3` (20–25 f), `hit_body1–3` (25, Combat), `hit_foot1–2` (30) | `STRCOMhit_head1–3`, `body1–3`, `foot1–2` (30 f) |
| Hit…Behind | Standing → Standing | `hit_head_bk1–2` (20), `hit_body_bk1–2` (20), `hit_foot_bk1` (30) | `hit_head_bk1–2`, `body_bk1–2`, `foot_bk1–2` (30) |
| KnockdownHead / Body / Foot | Standing → **FallenBack** | `KONOKOknockdown1` (43), `knockdown2` (43), `knockdown_foot1` (50); **Invulnerable** | `STRIKEknockdown1/3`, `2`, `foot1` (55–65); not invulnerable |
| Knockdown…Behind | Standing → **FallenFront** (Foot: FallenBack) | `knockdown_bk1/bk2` (65), `knockdown_foot_bk` (50); Invulnerable | `knockdown_bk1/bk2`, `bk_foot` (55–66) |
| HitCrouch | Crouch → Crouch | `hit_crouch1–2` (30) | `hit_crouch1–2` (21) |
| HitFallen | FallenBack ↺ / FallenFront ↺ | `hit_fallen1–2`, `hit_fallenfront1–2` (40) | same names (30) |
| Stagger / StaggerBehind | Standing → Standing | `KONCOMstagger1` (60), `stagger_bk1` (55); **no atomic range, NoTurn** | `STRCOMstagger1` (60), `stagger_bk1` (55) |
| HitJewels / HitFootOuch | Standing → Standing | `KONCOMhit_jewels` (71), `hit_foot_ouch` (110) | `STRCOMhit_jewels` (110), `hit_foot_ouch` (110) |
| Blownup / BlownupBehind | Standing → Fallen… | `KONOKOblownup1–3`, `blownup_bk1–2` (76–85) | `STRIKEblownup1–2`, `bk1–2` |
| Fallen idle | FallenBack ↺, FallenFront ↺ | `KONCOMfallen_back` (6), `fallen_front` (10) | `STRIKEfallen_back` (90), `fallen_front` (10) |
| Getups | Fallen… → Standing (or Crouch) | types Run (fw), RunBackwards (bk), StandingTurnLeft/Right, Kick, Punch, GetupKickBack; from FallenFront also CrouchWalk / CrouchWalkBackwards → Crouch. Konoko's are Invulnerable | same set; **comguy-based classes (67 of 124) have only Kick and GetupKickBack from FallenBack** |
| LandDead | None → FallenFront (sc Falling/Flying) | `KONCOMland_dead` | `STRCOMland_dead` |
| Stun | Stunned ↺ (sc Standing, Crouch) | `KONCOMstun2–3` | `STRCOMstun1–3` |

Every hit and knockdown animation except Stagger is **atomic for its whole length**. The data has **no** hit
animation from running, walking, sidestep, blocking or air states, no knockdown from Crouch, and no death animation
other than LandDead (falls). Blownup is used by explosive weapons (4b); Stun by stun weapons; melee never asks for
either [D].

### 4.2 Choosing the reaction [R-React]

Inputs: the part's hit type and hit length, the bearing of the attacker from the victim (behind = more than 90° from
the victim's facing [R-Behind]), and the victim's stance.

| Victim stance | Hit type Hit* (Head/Body/Foot/Jewels/FootOuch) | Hit type Knockdown* |
|---|---|---|
| Standing, walking, running, sidestepping, blocking, attacking, in a hit or stagger | hit length ≤ 20: the Hit type (Behind variant from behind); > 20: Stagger / StaggerBehind for max(30, hit length) ticks [W] | Knockdown type (Behind variant from behind) |
| Crouching (Crouch, CrouchStart, crouch moves, crouch block) | HitCrouch (no behind variant exists) | Knockdown type, as if standing [R-CrouchKD] |
| Fallen (FallenBack / FallenFront, getting up) | HitFallen from the current fallen state | HitFallen |
| Airborne (Flying*, Falling*, jump attacks) | No reaction animation: damage and knockback only [R-AirHit] | Same; she flails at once and the landing becomes a knockdown on touchdown [R-AirKD]. Still on the floor (a jump's start): a knockdown as if standing |
| Being thrown / throwing | Damage only; the throw animation continues [R-ThrowHit] | Same |

- **R-AirKD, the flail (playtest 4; ours).** Nothing in the data says what a knockdown does in the air. The first version showed nothing until the landing: Barabas, who hops in melee, took the blow in the air and collapsed 10 to 37 ticks later, about a quarter of his knockdowns in a long level 3 brawl, and read as falling for no reason. Now the blow shows when it lands: the class's flail plays (FallingFlail, or the None to Falling Fly: `STRIKEjump_flail` is typed Fly [D]; `CharacterController.Flail`). Blows and shots alike. A hit on a jump's start, still on the floor, is an ordinary knockdown. Not compared with the running original.
- **Forced lookup [R-ForceReaction]:** the reaction is looked up from Standing (Crouch, FallenBack or FallenFront per
  the table), not from the victim's real current state, and it replaces the current animation through any atomic
  range. HitJewels/HitFootOuch fall back to HitBody/HitFoot if a class lacks them [R-HitFallback] (none does today).
- **Hit stun [R-HitStun]:** the victim cannot start anything for `hit length` ticks. After that the hit animation's
  atomic range no longer holds: input (or the AI) may interrupt it, otherwise it plays out. This is what lets a victim
  throw or block out of a light combo after the first hit, as players describe for vanilla [W: AE:Combat system],
  and what makes the 2–3-tick hit lengths of jabs meaningful when the hit animations last 20–30 frames.
- **Stagger [W + R-Stagger]:** the stagger animation (60/55 frames, non-atomic, NoTurn) is cut after its duration;
  the victim is locked until then, then returns to Stand. Examples: `KONCOMkick_fw` (HitHead, 61) staggers 61 ticks;
  `KONCOMkick_low1` (HitFoot, 21) 30 ticks; Striker `STRCOMkick_low` (HitFoot, 35) 35 ticks.
- **Knockdown:** the hit length plays no role [R-KDLength]. The knockdown ends in FallenBack/FallenFront; the
  character lies in the fallen idle until a getup is requested: the player by input (direction = Run/RunBackwards/
  turns, punch/kick = getup attacks), an AI after a random wait in ONCC `[DazedMin, DazedMax]` ticks (0x130/0x132;
  Konoko 6–24, strikers 96–138, thugs 132–168) [W]. AI getup choice: first available of Run, StandingTurnLeft/Right,
  RunBackwards, Kick, GetupKickBack, Punch [R-Getup] (comguys therefore always get up kicking). **Since 5b-3** an AI
  with a MELE profile gets up with its profile's get-up techniques by weight, else forwards, and a hit while it lies
  dazed ends the daze at once (ai.md §4.2 "Down and up" [L]); R-Getup stays for AIs without a profile and the sparring
  partners. The daze is the class's range for both (the profile's dazed frames are never used).
- **Knockdown resistance:** ONCC 0xC97 "can't touch this" (only `mutantmuro` = 1) [W]. Rule: Knockdown* hit types
  become the matching Hit* type for such classes [R-KDResist].
- **Combat mode:** taking or dealing damage enters combat mode for the ONCC fight-mode timer (0xC4C, 300 ticks; Mutant
  Muro 60,000) [W]; reaction lookups then use the Combat varient per R-Varient (`movement.md` §3.3).

### 4.3 Knockback [R-Knockback]

The value is "how far the target gets knocked back" [W] and is always 0.4 × damage (1.6 for a jab, 4 for a standard
hit, 8 for `punch_heavy`, 14 at most). Rule: it is a **distance in units**, pushed horizontally along the attacker →
victim direction, spread over 8 ticks with linearly decreasing speed (v₀ = 2K/8), added on top of the reaction's own
root motion and resolved by level and character collision. Applied on hits; on blocks only half [R-BlockPush].

## 5. Blocking [W + R-Block]

What the data says:

- **The stance comes from the victim's current animation**: flags 0x3C `BlockHigh` (0x4) / `BlockLow` (0x8) "can block
  attacks coming from the front" [W]. In Konoko's set BlockHigh is on the **Combat** idles (`KONCOMidle1/2`), taunts,
  the backward-run stops (`run_bk_stop`, `run_bk_1stepb`) and the standing block animations; BlockLow only on the
  crouch blocks (`KONCOMcr_block1`, `_id`, `_end`). The **plain** idles (`KONOKOidle1/2`) have no block flag. Same
  pattern for every class (64 TRAMs with BlockHigh: 28 Stand, 19 Block, 13 Taunt, …; 9 with BlockLow) [D].
- **Arc:** `chr_block_angle` = **20** degrees, "the angle at which the characters can block" [B].
- **Block animations:** type Block, `Standing → Blocking1/2` (`KONCOMblock1/2`, 6 frames, atomic; shortcuts from
  RunBackStart, RunningBack*Down, CrouchStart), the loop `blockN_id` (6 frames) and `blockN_end` (Stand, 2 frames);
  crouched `cr_block1` (Crouch → CrouchBlocking1), `_id`, `_end`.
- **Effects:** no damage unless HalfDamage (half, rounded down [R-Half]); the blocker holds the block pose for the
  part's **stun length** (≥ 15 = "block stun": longer than one 6-frame `_id` cycle [W: MELE]); a non-zero **stagger
  length** makes the blocker play Stagger for that many ticks after the block [W].
- Unblockable parts always hit. Players report that holding **back** blocks during a combo [W: AE:Combat system],
  consistent with the block flags on the backward stops and the Block shortcuts from the backward-run states.

**R-Block** (a hit is blocked when all hold):

1. The part is not Unblockable.
2. The victim is not in hit stun, stagger, knockdown, fallen, thrown or airborne, and not inside its own attack's
   active or hard-pause frames.
3. The victim has a block stance: its current animation has BlockHigh or BlockLow, **or** it is in its crouch idle
   while in combat mode (no crouch idle carries BlockLow, yet `cr_block1` starts from Crouch) [R-CrouchStance].
4. Stance matches: high stance (BlockHigh / standing) blocks parts without Low; low stance (BlockLow / crouch) blocks
   parts without High.
5. The attacker's root lies within ±20° of the victim's facing [R-BlockAngle: we read `chr_block_angle` as a
   half-angle; keep it a setting].

Then the victim plays the Block lookup from its current state (forced through atomic ranges, like reactions), is held
in Blocking for the stun length (looping `_id`), then `_end`; or Stagger for the stagger length when that is non-zero.
Damage: 0 or half; knockback: half [R-BlockPush]. Out-of-combat characters (plain idles) do not block: the first hit
"surprises" them and puts them in combat mode, after which their Combat idles block.

**The AI's block roll (milestone 5b-3, `Fighter.BlockFilter`) [L].** When R-Block would block a landing part, a victim
with a block filter is asked (with the attacker) whether it does: an AI with a MELE profile rolls its block chance
(BlockSkill Single %, moving to Group % as up to 4 attackers share its fight, × the difficulty's block factor; ai.md
§4.2 "Defence"); passive, non-combatant, panicking and profile-less AIs never block by roll. A refused block is an
ordinary hit. The player and the sparring partners have no filter: their stance alone decides, as above. Unblockable
parts, throws and hits from outside the block angle never reach the roll.

## 6. Pauses and timing

- **Hard pause (0x150)**: no input at all, not even blocking, after the animation [W]. **0 in every TRAM** [D]:
  ignore.
- **Soft pause (0x152)**: after the animation, no new attack (blocking allowed) for that many ticks, **unless** the
  next move is one of the animation's direct links (0x40) [W]. 62 TRAMs use it: 1–3 ticks on most combo steps,
  `KONCOMcomb_p_p` 12, `punch_heavy` 18, `STRCOMcomb_p`/`comb_p_p` 24, `STRCOMsuper_punch` 20 [D].
- **Hit pause / hitstop:** no field anywhere [D]; Oni has none. Do not add one by default (a cosmetic option at most).
- **Input buffer:** `chr_buffer_size` = 8 ticks [B]: matches our R-Buffer.

## 7. Health and death

- **Class health:** ONCC 0xC58 (uint32). A placed character adds CHAR 0x1C8 (int32 delta) [W]. AE and vanilla agree.
  Konoko (all outfits) 200 · Muro 250 · Mutant Muro 325 · Barabas 300 · super ninja 400 · Shinatama/Griffin/doctors
  100 · elite 80/100/120 · tanker 60/70/80 · striker easy 40, med 55, hard 45/70 · ninja 45/55/65 · Fury (red)
  40/50/60 · comguy 35 · TCTF lite 45/55, SWAT 70 · cop 75, Cop* 40 · generic civilians 75 · security 30 · sniper 30 ·
  thug 25. (Konoko's jab does 4, a basic combo 4+6+10 = 20: a basic punch combo takes half of an easy striker's 40.)
- **Death [R-Death]:** at health ≤ 0 the character dies. No melee death animation exists, so: if standing or
  crouching, force the knockdown matching the hit (Knockdown*/Behind; a light hit maps Head/Body/Foot to the
  knockdown of the same zone); if already fallen, play HitFallen; if airborne, LandDead on touchdown (its shortcuts
  from Falling/Flying exist). The body then stays in the fallen idle, never gets up, has no collision with other
  characters and ignores hits. How the body gets there whatever it was doing: scripted-characters.md R-DeadStaysDown. **Corrected in milestone 5a:** bodies never fade. `chr_death_fade_start` (default
  7200 ticks = 60 × 60 × 2, two minutes) and `chr_death_fade_frames` (default 180 ticks, three seconds) are engine
  variables [B] whose values nothing reads [L]; a body stays until the level's corpse ring
  (CRSA: level 1 keeps the 19 newest dead bodies) recycles it, and a `chr_death_lock`ed body stays for good
  (scripted-characters.md §10, R-Death there; our sparring "clear" key removes bodies sooner). ONCC death delete delay
  (0xC92) is 0 except the Mad Bomber (190; its countdown and blast: scripted-characters.md R-DeathParticle).
- Unkillable characters stop at health 1 and are "defeated" (their defeated script, once); `chr_death_lock` and the
  revive by `chr_set_health` are milestone 5a (scripted-characters.md R-Hurt, R-Death).

## 8. Self-damage and throw targets

- **Self-damage (.raw 0x18)** exists only on ThrowTarget animations (56 TRAMs, all `_tgt`): the **victim's own
  animation** carries the throw's damage at given frames [D, W]. E.g. `KONCOMthrow_fw_p_tgt` 20 at frame 42,
  `throw_bk_tgt` 30 at 70, `throw_bk_k_tgt` 30 at 41 + 40 at 79, `run_throw_fw_tgt` 20 at 29, `STRCOMthrow_fw_tgt`
  20 at 111. So a throw's damage is dealt by playing the `_tgt` animation, not by the thrower's attack part.
- 26 ThrowTarget animations also have an Unblockable whole-body attack part: the flying victim hits bystanders [W, D].
- There is **no** stun or damage on the attacker in the data (no "self stun" field).

## 9. Test oracles (suggested)

- Knockback = 0.4 × damage for every part in both sets; precedence and hard pause are 0 in AE.
- Ring recomputed from the posed attack geometry (from the animation start, root motion on) matches 0x64 within 0.5
  for every Konoko attack; sector of max reach: `KONCOMpunch_lt` 70°, `punch_rt` 250°, `kick_bk` 160°, `comb_p` 0°.
- `KONCOMcomb_p` against a Striker in `STRCOMidle1` facing her: hits at d = 12 on a frame in 8–11, misses at d = 23,
  never hits on frames < 8 or > 11; with the striker behind her (bearing 180°): no hit.
- Reactions: `comb_p` → HitHead (`KONCOM/STRCOMhit_head*`), stun 2 ticks; `comb_p_p_p` → knockdown to FallenBack;
  from behind → `knockdown_bk*` to FallenFront; `kick_fw` → Stagger 61 ticks; a crouching victim of `comb_p` → HitCrouch;
  a fallen victim → HitFallen; Konoko inside `KONOKOknockdown1` takes no damage (Invulnerable).
- Blocking: Striker in `STRCOMidle1` (BlockHigh) facing the attacker blocks `comb_p` (stun 8, no damage) but not
  `KONCOMcrouch_kick1` (Low) nor `comb_k_k_kfw` (Unblockable); in `STRIKEidle1` (plain) he does not block; at a
  bearing of 30° he does not block; crouched he blocks `crouch_kick1` but not jump kicks (High). `punch_heavy`
  blocked → 10 damage (HalfDamage).
- Health: `striker_easy_1` 40 → dead after 10 jabs (4 each), not before; a dead character never leaves Fallen.
- Every class's merged set has all §4.1 types (checked for all 124 AE classes, [D]); comguy classes have no Run getup
  from FallenBack (R-Getup must not deadlock).

## 10. Open questions

- The engine's exact hit geometry (sphere tree depth, whether arms of the victim count) is unknown; R-HitTest uses
  one sphere per bone and counts all victim bones. Excluding the victim's arms shortens reach by ~5 units.
- Whether `chr_block_angle` 20° is a half-angle or the full cone; whether out-of-combat (plain) idles really never
  block (data says they lack the flag).
- What hit length does for Knockdown types (we ignore it); whether Konoko-only invulnerable knockdowns are a player
  perk by design (strikers' are not invulnerable).
- Knockback units and duration (R-Knockback) need the user's feel check.
- Per-frame extent lengths of side/back moves follow a convention we could not reproduce; harmless as long as only the
  ring/max reach feed the AI.

## 11. Rules added while implementing (milestone 4)

The combat world (`src/OniNextgen.Simulation/CombatWorld.cs`, `Fighter.cs`, `HitTest.cs`, `Reactions.cs`) follows §3–§7.
Running the rules against the data made these choices necessary; they are our rules, tagged **[R]** like the others.

- **R-HitTest (made concrete).** The geometry is the animation frame shown after the tick, without the transition
  blend; one sphere per bone, the victim's arms included. Measured: Konoko's jab reaches a striker in his plain idle up
  to 15 units (frame 8), her forward kick up to 20.
- **R-ClearLine (playtest 1).** In a level, a melee touch (and a throw's victim choice) counts only when the segment
  between the attacker's and the victim's pelvis (feet + shape top / 1.85) meets no solid level surface; shut doors
  are solid (R-DoorBlock), open ones are not. Without it bone spheres reached through thin walls and closed doors.
- **R-Team.** Attacks hit only fighters of other teams; a thrown body (§8) hits anyone but the thrower, who is invulnerable.
- **Order of a tick.** Brains think on the previous tick's world; every fighter's new animation starts before any
  controller moves; characters are pushed apart; then hits land, all of them (R-Trade), a second hit on the same tick
  finding a dead victim being dropped.
- **R-VarientSwitch.** Entering or leaving combat mode replaces an idle at once with the other varient's idle (the
  combat idles carry BlockHigh), instead of waiting for the old idle to end.
- **Combat mode** also holds while a fighter has a target (a partner's opponent).
- **R-FallenOnce.** A lying fighter takes one hit per knockdown (the first one on the ground: HitFallen); later hits
  glance off as blocked, with no damage, reaction or knockback, until it is on its feet again. Source: the user's memory
  of the original game; neither the data nor the community docs describe it.
- **Pushes stop at the level.** Knockback, character separation and the throw slide move a fighter only as far as it
  still fits the level (touching allowed by 0.05 units); Godot's sweep alone could slip it a little into a corner.
- **Block exit.** The block is held for the stun length, then its exit animation interrupts the loop at once.
- **Death** holds the fallen idle for good; the dead have no character collision and ignore hits.
- **Classes without attacks.** `SH_dream_lab`, `SH_generic`, `Shinzom_generic`, `bdfem_1`–`4` (AE = vanilla) have no
  standing punch or kick; as sparring partners they move and block only. Every placed class has every reaction, get-up
  and death lookup of §4.
- **R-HitPoint (D6a).** Of the touching pairs (attack-mask bone, victim bone) the deepest overlap is the contact (bone
  order breaks ties); the contact point lies between the two sphere centres in proportion to their radii.
- **R-MeleeImpact (D6a).** Every landed part (not an R-FallenOnce glance) spawns the impact table's particles at the
  contact point (facing back toward the attacking bone) and cues its sounds there (3D, through the sound player's
  falloff and volumes), looked up as characters.md "Melee effects" describes: the impact type from the **attacker's**
  CBPI by the attacking bone — blocked → `_Blocked`, killing → `_Killed`, else `_Hit`; an attack with an ONIA impact
  name uses that impact (and its modifier) for hits that land and do not kill, and for blocked HalfDamage hits (§1);
  the material from the **victim's** CBPM by the touched bone; the modifier from the part's damage (< 10 Light, ≥ 10
  Medium, ≥ 15 Heavy, the AI noise's split). A throw's killing damage plays `Self_Damage_Killed` at the victim's
  pelvis, any other throw damage `Self_Damage` there (the same health flash, no sound; ours by analogy: the data lists
  the entry, and without the old mesh tint a throw would show nothing). That a killing blow takes the killed impact over the attack's named one is ours: the data cannot say. The
  mesh tint of milestone 4 (ours, not Oni's) is gone since playtest 6: hits show only as these particles.
- **R-HealthFlash (playtest 6; the training's hit-flash lesson, level 1).** A hit's flash tells the target's state: blue
  is a block; every other flash runs from green (healthy) to red (critical); the last one, on a kill, is its own. **From
  the data [D, L]:** `Punch_Hit`, `Kick_Hit`, `Head_Hit`, `Melee` and `Self_Damage` on Character spawn `h2h_flash_e01`, a
  UseSpecialTint class whose Tint is its colour variable `tint`; its emitter of 20 `h2h_flash_p03` shards (RotatedSprite,
  burst at speed 100, 0.25 s) has InheritTint, so they carry the tint; the class's ball, streaks and points keep their
  fixed colours. The tint is the ONGS health ramp (hud.md §1.1) at the victim's health / maximum **after** the hit
  (over-health stays at the ramp's green). `h2h_block_e01` and `h2h_ko_e01` take no tint to their children: blue, and a
  fixed red flash. **Inferred [R], the data being silent:** the gun impacts (`hitfle/hitarm/hitshi_e01`) and the named
  impacts (`h2h_konflash_e01`, four of Konoko's moves) have fixed colours, so a hit through them that took health and did
  not kill also spawns `h2h_flash_e01` at the hit point in the ramp's colour (a blast: at the nearest bone; shots at most
  once per victim per 12 ticks); a shot that kills also spawns `h2h_ko_e01`. A shot that took no health (a shield,
  `chr_weapon_immune`) shows only its own flash. Original-vs-modern: without the inferred part gunshots would keep a
  fixed flash and tell nothing. `HealthFlash` in `MeleeEffects.cs`; pinned by `MeleeEffectsRealDataTests`.
- **R-AnimParticles (D6a).** While the main animation's frame is inside a TRAM particle's range, the class's ONCP
  particle of that name sits on the bone (placed every tick, oriented by the bone without the body scale); it is
  created with its Start event at the range's first frame and sent Stop and removed when the range, the animation
  or the fighter's life ends; what it emitted lives on (contrails fade by themselves). Overlays attach nothing.
- **AI guard.** A sparring partner raises the block animation while it guards (`CombatIntent.Guard`), deciding once per
  opponent attack; the player blocks passively only.
