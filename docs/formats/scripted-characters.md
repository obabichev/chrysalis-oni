# Scripted characters (CHAR use, FLAG, PATR, NEUT, AISA, character commands)

Survey for milestone 5a (spec `docs/superpowers/specs/2026-10-20-milestone5a-scripting-design.md`, §3.3). The CHAR
byte layout and placement statistics are in `characters.md`; health, hits and death animations in `combat.md`;
weapons, drops and inventory in `weapons.md`. This page covers what scripts do with characters: the objects that
script control reads (flags, patrol paths, neutral behaviours, legacy setups), every character command levels 1–2
use, spawning, death, player control, the level 1 training dummies, and how far a straight-line path follower gets.

Evidence tags: **[W]** oni2.net wiki, **[D]** measured on the data (OniSplit XML of levels 1–2 of both sets, our own
Python decoding of the `.dat`/`.raw` of every level of both sets, the BSL text), **[B]** a BSL variable's default,
**[L]** behaviour read from the original engine (described in our own words), **[R-…]** a rule we define. Units: 1
unit ≈ 10 cm, 1 tick = 1/60 s, angles in degrees in the data unless stated.

**AE = vanilla for everything on this page [D]**, except the level 2 intro script (§9.4). The OniSplit XML of the
CHAR, FLAG, PATR, NEUT, Console and Trigger Volume objects of levels 1 and 2 is byte-identical between the sets; all
994 PATR and 493 NEUT objects of all levels decode identically in both.

## 1. Where things live

| Object | Container | Level 1 | Level 2 | Used for |
|---|---|---|---|---|
| CHAR | `BINACJBOCharacter` (OBJC) | 58 | 39 | characters a script can spawn (`characters.md`) |
| FLAG | `BINACJBOFlag` | 146 | 104 | named points: teleport targets, path points, spawn points of legacy setups |
| PATR | `BINACJBOPatrol Path` | 63 | 40 | paths for `ai2_dopath` and CHAR patrol jobs |
| NEUT | `BINACJBONeutral` | 32 | 32 | neutral (friendly-talk) behaviours, by id from CHAR 0x1D6 |
| AISA | instance `AISAlevelN_scripts` (linked from ONLV) | 1 entry | 10 entries | legacy setups created by `chr_create <script id>` |
| CMBT / MELE | level0 `BINACJBOCombat` / `…Melee Profile` | — | — | combat and melee AI profiles by id (5b) |

All OBJC objects share the header in `characters.md` (type tag, id, editor flags, position, rotation). Offsets below
count from the type tag, like `characters.md`. Objects are padded with zeros to a multiple of 4 bytes [D].

## 2. CHAR fields as script control uses them

Layout: `characters.md` "CHAR object". What each field means at run time [L], and whether 5a needs it:

| Field | Run-time meaning | 5a |
|---|---|---|
| flags 0x1 IsPlayer | the player character; always created at level start, first, as character index 0 and script id 0 | yes |
| 0x4 NotInitiallyPresent | not created at level start; only `ai2_spawn <name>` creates it | yes |
| 0x10 CanSpawnMultiple | `ai2_spawn` may create it again while a previous copy exists or after it died | yes |
| 0x20 Spawned | **run-time bookkeeping**, cleared for every placement when the level starts and set when the placement is created. The stored bit (112 placements) is stale editor state: ignore it | ignore |
| 0x2 RandomCostume / 0x800 UpgradeDifficulty | pick a random class of the same variant (every difficulty, looks only on Easy/Normal: ours) / on Hard, of the variant's upgrade (ai.md §1.3) | R-Class |
| 0x40 Unkillable | damage that would kill leaves 1 health and fires the defeated script once (ours: not if nothing could end the fight, §10.4) | yes |
| 0x8 NonCombatant, 0x100 Omniscient | AI flags | 5b |
| 0x80 InfiniteAmmo, 0x200 HasLSI, 0x1000 NoAutoDrop | weapons.md | yes (4b) |
| 0x400 Boss | boss handling | 5b |
| class, name, weapon, ammo % | class (ONCC), script name, starting weapon (`none`/empty = unarmed), magazine fill | yes |
| scripts ×8 | §7.2 | spawn, die, hurt, defeated: yes; combat, alarm, out-of-ammo, no-path: 5b events |
| extra health (0x1C8) | added to the class's health; the sum is clamped to ≥ 1 | yes |
| job (0x1CC) + patrol id (0x1D0) | the AI's job when it has nothing else to do: 1 idle, 3 patrol (path by **PatrolId**, not object id) | yes (§6) |
| CMBT / MELE / NEUT ids (0x1D2–0x1D6) | combat profile, melee profile, neutral behaviour; −1 none | NEUT: yes (§8); CMBT/MELE: 5b |
| inventory use/drop | spare clips/cells/hypos used; "drop" items left at death (§10.3) | yes |
| team (0x1F0) | §11 | yes |
| alert, alarm groups, pursuit, lost contact | AI perception | 5b |

On creation [L]: position = placement point, facing = placement Y rotation; weapon by name with the stored
magazine fill; health = class health + extra (then the difficulty factor below); team; inventory; the AI starts in
its job (patrol from the first point, or idle). A shield "use" count of exactly 1 means a full shield [L].

Difficulty [D: ONGS `EnemyHealthFactors` 1 / 1 / 1.25, `PlayerHealthFactors` 1.3 / 1 / 1 for easy / normal / hard;
L: applied at creation]: the player's health is scaled by the player factor; an AI's by the enemy factor only if its
team is hostile to the player's team at that moment. Normal = ×1.

## 3. FLAG (172 bytes)

| Offset | Type | OniSplit | Meaning |
|---|---|---|---|
| 0x0C | float[3] | `Position` | the point (floor point for most: 129 of 146 level 1 flags lie on a floor within 1 unit [D]) |
| 0x18 | float[3] | `Rotation` | only Y is used: the facing for `chr_facetoflag`, face-flag path points and legacy setups [L] |
| 0x24 | 4 B | `Color` | editor colour (`00 FF 00 FF` most) |
| 0x28 | int16 | `Prefix` | editor prefix, two ASCII bytes (19,800 / 17,228 in level 1); unused |
| 0x2A | int16 | `FlagId` | the id scripts and paths use (level 1: 0 … 7056) |
| 0x2C | char[128] | `Notes` | editor notes (5 non-empty in level 1) |

Scripts and paths address flags by **FlagId**, never by object id [L]. A missing flag is an error for that one
command or path point (§6.3). Level 1 data bug: paths `Top_Thug_A` and `WH_Thug_A` reference flag 19, which does
not exist [D].

## 4. PATR: patrol path (variable size, 76–316 bytes)

| Offset | Type | OniSplit | Meaning |
|---|---|---|---|
| 0x24 | char[32] | `Name` | the name `ai2_dopath` uses (unique per level [D]) |
| 0x44 | int32 | — | number of points, **including** loop points |
| 0x48 | int16 | `PatrolId` | the id CHAR 0x1D0 refers to (unique per level [D]) |
| 0x4A | int16 | `ReturnToNearest` | 1: when the path resumes after an interruption, restart at the nearest reachable movement point (831 paths) [L]; 0 (163) |
| 0x4C | … | `Points` | each point: int32 type, then its payload (sizes below), unaligned; the object is zero-padded to 4 bytes |

Point types. "Blocks" = the path waits at this point until the condition holds; instant points run and fall through
in the same tick [L]. Counts are over all levels of either set [D]; level 1 / 2 columns count points in those levels.

| Type | OniSplit name | Payload (bytes) | Engine meaning [L] | Blocks until | All | L1 | L2 |
|---|---|---|---|---|---|---|---|
| 0 | MoveToFlag | flag int16 (2) | walk to the flag and stop there | arrived | 350 | 1 | 3 |
| 1 | Stop | — | end the path now | — | 0 | | |
| 2 | Pause | frames int32 (4) | stand still | frames elapsed | 173 | | 1 |
| 3 | LookAtFlag | flag int16 (2) | keep looking at the flag while moving on | instant | 97 | | |
| 4 | LookAtPoint | xyz float (12) | same, at a point | instant | 0 | | |
| 5 | MoveAndFaceFlag | flag int16 (2) | walk to the flag, end facing the flag's rotation | arrived and turned | 315 | 9 | 2 |
| 6 | Loop | — | jump back to point 0 | instant | 129 | 8 | 4 |
| 7 | MovementMode | mode int32 (4) | set the movement mode (below) | instant | 724 | 27 | 34 |
| 8 | MoveToPoint | xyz float (12) | walk to a point | arrived | 0 | | |
| 9 | LockFacing | dir int32 (4) | keep facing a body-relative direction (forward, backward, left, right, stopped) | instant | 0 | | |
| 10 | MoveThroughFlag | flag int16, distance float (6) | walk towards the flag **without stopping**; done within `distance` (0: arrival) | within distance | 525 | 6 | 15 |
| 11 | MoveThroughPoint | xyz, distance (16) | same, at a point | within distance | 0 | | |
| 12 | StopLooking | — | stop a look/aim | instant | 38 | | |
| 13 | FreeFacing | — | release LockFacing | instant | 1 | | |
| 14 | GlanceAtFlagFor | flag int16, frames int32 (6) | turn the head/aim to the flag for N frames; a stationary character waits for it to end, a moving one glances on the way | glance started (moving) / ended (stopped) | 204 | | 17 |
| 15 | MoveNearFlag | flag int16, distance float (6) | walk to the flag, stop once within `distance` | within distance | 149 | 9 | 13 |
| 16 | LoopFrom | index int32 (4) | jump back to point `index` (pinned to the path; if it is this point, the next one) | instant | 312 | 25 | 21 |
| 17 | Scan | frames int16, angle float (6) | look left and right ±angle while moving on, for N frames | as Glance | 148 | | 4 |
| 18 | StopScanning | — | end a Scan | instant | 12 | | |
| 19 | MoveToFlagLookAndWait | frames int16, flag int16, angle float (8) | **guard**: walk to the flag, face its rotation, then look around within ±angle (pinned 0–180) for N frames; **frames 0 = guard forever** (the path never moves on) | guard ended | 978 | 93 | 52 |
| 20 | CallScript | script number int16 (2) | **start** BSL function `patrolscriptNNNN` (4 digits, zero-padded) with the character's name, and move on | instant | 9 | | 2 |
| 21 | ForkScript | script number int16 (2) | run `patrolscriptNNNN` and **wait** until it ends. OniSplit's names for 20/21 are swapped relative to behaviour | function returned | 50 | 4 | |
| 22 | IgnorePlayer | bool byte (1) | **lock into the path**: while set, the AI does not react to anything it perceives (no startle, investigate, combat, alert change); not the same as `ai2_makeignoreplayer` | instant | 293 | 25 | 8 |
| 23 | FaceToFlagAndFire | flag int16, frames int16, spread float (8) | aim at the flag and fire for N frames | frames elapsed | 34 | | |

**R-FireFlag (playtest 4) [D for the standing, inferred for the rest].** A type 23 point does not walk: of its 34 uses, the ones with a movement point before them stand up to 480 units from the flag, on other floors and across halls (level 4 `Repair_Comguy_1`, level 8's roof patrols, level 19's `patrol_43`), and no walk leads there. She stays where she is, turns to the flag's place (not its rotation) and, with a drawn weapon, fires at it at pelvis height for the frames. The third number (0 to 90) is read as degrees to either side, a new angle per pull; automatic weapons hold the trigger, others press when ready; she reloads as a gunman does and checks for no friend in the line. Without a weapon she only faces it. Until now this point walked to the flag and turned to its rotation, with no shot: `mad_bomber_1`'s flag 1097 lies across a gap, so on the real level he walked off a ledge (35 to 15 health), and went on walking his route for ever, with the path's last point, the one that deletes him, never reached.

Payload byte order [D]: `MoveToFlagLookAndWait` is frames first, then flag (`58 02 28 00 00 00 70 42` = 600 frames,
flag 40, 60°); `GlanceAtFlagFor` and `FaceToFlagAndFire` are flag first. Movement modes (type 7) [L]: 0 by alert
level, 1 stop, 2 crouch, 3 creep, 4 walk (no aim), 5 walk, 6 run (no aim), 7 run; the same names (`by_alert_level`,
`stop`, `crouch`, `creep`, `walk_noaim`, `walk`, `run_noaim`, `run`) are `ai2_setmovementmode`'s argument. Levels
1–2 use 0 by-alert-level (15), 3 creep (5), 4 walk_noaim (4), 5 walk (8), 6 run_noaim (8), 7 run (21).

Loop placement [D]: a Loop/LoopFrom is the last point in 438 of 441 paths (two LoopFrom and one Loop sit mid-path,
none in levels 1–2). OniSplit's XML wraps "the points from the loop target to the end" in `<Loop>`; that is a view,
not the binary.

Data oddities in levels 1–2 [D]: `Bay1_Thug_1` guards with angle 700 (pinned to 180 [L]); `patrolscript7000`
(ForkScript in three training paths, one of them used: `patrol_train_throw`, sent to `dum_train_throw` when the
shooting lesson starts) does not exist, and a waiting script point whose function cannot start counts as finished
at once [L]; level 1's fourth ForkScript (`Run_To_Alarm`) calls `patrolscript0001`, and level 2's CallScripts call
`patrolscript0300`, both of which exist.

## 5. FLAG/PATR/CHAR cross-references in levels 1–2 [D]

| | Level 1 | Level 2 |
|---|---|---|
| CHAR with job patrol / idle / none | 40 / 1 / 17 | 31 / 0 / 8 |
| `ai2_dopath` calls (distinct character–path pairs) | 42 (23) | 7 (5) |
| paths used by neither a job nor `ai2_dopath` | 8 (`Bay2_Thug_1`, `Ambush_Thug_1`, `Final_Thug_4`, `Bay4_Comguy_1_Final`, `Bay6_Neutral_3`, `patrol_train_block`, `patrol_train_hit_flash`, `patrol_51`) | 6 |
| path names in scripts that do not exist | 0 | 0 |
| `chr_teleport` targets | flags 95, 7033 (×3), 7023 (cheat function) — all exist | none |

## 6. Path following [L]

### 6.1 States

An AI has a **job** (from CHAR: idle, or patrol with a path) and a **current state**. On spawn it enters its job.
- `ai2_dopath X P` replaces X's current state with "patrol P from its first point" and starts it at once; X's job
  is unchanged. When P ends (runs past its last point, or hits Stop), X **returns to its job**.
- `ai2_setjobstate X` makes X's current state its job (keeping the progress). When a path that **is** the job
  ends, X becomes idle where it stands. Level 1 follows 35 of its 42 `ai2_dopath` calls with `ai2_setjobstate`.
- A path interrupted (combat, a script state, passive) remembers where X left it; on resuming X first returns to
  roughly that spot (within 40 units), then continues the current point, or, with ReturnToNearest, the nearest
  movement point it can reach.
- `ai2_dopath` on a **passive** AI (`ai2_passive X 1`) is refused with a console message: nothing happens. A
  nonexistent path name is refused the same way.
- A waypoint the path finder fails to reach 4 times in a row is skipped. A path that loops back to the point it
  started from within one tick (only instant points) is aborted as endless.

**Lock-in after the path (playtest 5; our ruling).** What the original does with the IgnorePlayer flag when a path ends
is **not recorded** (the sources of this document cover only "on a path point with lock-in: nothing", ai.md §2.3, and
"a job path that ends leaves it idle"). **Assumed**, from the data: **a path that ends with the flag set and has no job
to return to leaves the AI idle and still locked in**, until it gets another path (`ai2_dopath`, `ai2_movetoflag`, an
alarm run, a restarted job), `ai2_followme`, `ai2_idle` or a revive; a forced target (`ai2_attack`) overrides it as it
does on a path. An errand that ends locked in returns to its job as before, and the job's own points decide.

Evidence [D] (both sets, the 14 playable levels, the same lists in each; 30 paths end with the flag set, no loop and
no guard for ever):
- 43 other paths **release it themselves** as their last act, with only instant points after: `IgnorePlayer(1) …
  MoveAndFaceFlag IgnorePlayer(0)` (level 6 `hostage_panic_1–3`, level 14 `Pod1_Alarm_A/B`, level 12 `patrol_39/40`,
  level 4 `Intro_2`, …). Were the flag gone with the path, that point would do nothing.
- Same shape, with and without: level 6's panicking hostages release it, level 4's `civ_victim_2/3` do not.
- 4 paths consist of nothing else: `IgnorePlayer(1) MovementMode` (level 2 `backup_striker_1/2`, level 10 `shin_crouch`)
  and `IgnorePlayer(1) Scan` (level 18 `patrol_15`). They end in the tick they start; a flag dropped at the end would
  make their lock-in pointless.
- Level 1's training reads wrongly otherwise: see §12, `dum_hit_flash`.

Who it changes: only an AI whose **job** ends so (of the 30 paths 12 are jobs, 2 become jobs by `ai2_setjobstate`, 10
are errands and 6 are unused; `patrol_48` is used in vanilla only, AE's level 12 has the mod's scripts):

| Level | AI (job path) | Team | What happens to it next | Change |
|---|---|---|---|---|
| 1 | `dum_hit_flash` (`patrol_dum_hit_flash`) | Syndicate | `ai2_makeignoreplayer 1` seconds later | the fix: no fight before the order |
| 1 | `dum_train_throw` (`patrol_train_throw`, shooting lesson) | Syndicate | ignores the player since its spawn | none |
| 2 | `extra_thug_1` (`backup_striker_2`) | Syndicate | no script spawns it | none |
| 4 | `civ_victim_2/3` (`civ_victim_2/3`), `civ_victim_10/11` (`civ10s_flee1/2`) | Konoko / Neutral, non-combatant | Intro_Striker_3 is ordered at `civ_victim_2` | stand at their flag rather than panic once there |
| 4 | `mad_bomber_1` (`bomber_fuse`) | Switzerland | `mad_bomber_bait` sends it on `bomber_flee` (R-FireFlag: fires 2 s towards her, runs, `patrolscript0200` deletes it) | stays at the fuse, not reacting, until the bait |
| 6 | `Start_Friend_2` (`start_friend2`) | Neutral | deleted by `room1_cleanup` | no reactions at its last guard point |
| 10 | `ShinShin` (`shin_crouch`) | Switzerland | passive, blind and deaf from the intro | none from the level's start; from save point 3, where the intro does not run, no reactions |
| 12 | vanilla `A_Sr9` (`patrol_48`, by `t57`) | Syndicate | `t58` sends it on `patrol_49`, which releases (its commented-out `ai2_makeignoreplayer` lines show the same idea) | **the one enemy**: until `t58` it does not join in |
| 13 | `shinatama_2`, `shinatama_3` (their flee paths) | Rogue Konoko | their last point's script deletes them | none |
| 13 | `shin_striker_1–4` (`shinatama_3`) | Syndicate | deleted 400 ticks after `shinatama_3` arrives (`patrolscript0102`) | no fight in those 400 ticks |
| 18 | `n5` (`patrol_15`) | Neutral, non-combatant | `outta_sight` sends it on `patrol_99` | no reactions until then |

Measured with `levels-check.sh` before and after, with the state hash left without the new bit (repeat runs identical):
all 56 runs end as before, same ticks and kills; the hash differs only in level 4 (last save point), 10 (last), 18 (start in
both sets, last in AE). Levels 2, 6, 12 and 13 do not diverge on the harness's route, which does not prove the table's
rows for them in normal play.

Not chosen: dropping the flag at a path's end (the former rule) makes the first dummy fight; a rule for `dum_hit_flash`
alone would leave the 43 + 4 paths' reading unexplained. If it proves wrong for an AI above, the table says where to look.

### 6.2 Moving

Movement points use the engine's path finder over the level's room graph (AKEV BNV nodes, sides and adjacency) and
avoid characters [L]. "Arrived" means the path system reports the destination reached; for points without a final
facing, "within the point's distance" also counts. A knocked-down character on a path gets up first.

### 6.3 Errors

A path point whose flag does not exist reports an error and does not move the character [L]; for a guard point
the wait never starts (the character stays on that point). Level 1's flag 19 (§3) hits this.

## 7. Characters in scripts

### 7.1 Naming a character [L]

Commands take `[ai_name:string | script_id:int]`:
- An int, or a string that parses as an unsigned 16-bit number, is a **script id**: 0 is the player (the IsPlayer
  placement); ids from AISA setups (1001 …) name legacy characters (§9.3). CHAR-placed AIs have no script id.
- Any other string is a character **name** (CHAR 0x068), compared exactly (case-sensitive).
- Most commands search **living** characters only; `chr_set_health`, `chr_full_health`, `chr_wait_health`,
  `chr_wait_animation`/`animtype`/`animstate` and `chr_envanim_stop` also find dead ones. A character not found logs a
  warning and the command does nothing (no script error). Most `ai2_*` commands also ignore the player (`ai2_setmovementmode` accepts her after `ai2_takecontrol 1`).
- BSL passes the bare word `char_0` as the string "char_0" (the level 1 player's name): `chr_wait_animtype char_0 …`
  and `chr_wait_animtype 0 …` both mean the player.

### 7.2 Character scripts: when they fire [L]

Every character script is called with one argument, the character's name.

| Script | Fires | Notes |
|---|---|---|
| spawn | when the character is created: on tick 1 for those created at level start, immediately inside `ai2_spawn` otherwise | none in levels 1–2 |
| die | when health reaches 0, after the weapon drop, once per death | 14 placements in level 1, 10 in level 2 (incl. `you_lose` on the player placements) |
| hurt | the first time the character takes damage while not invincible; **once per character** (a flag, never reset) | 4 placements in level 1 (`hurt_dummy1` ×2, `lockthrow`, `hurt1`), none in level 2 |
| defeated | an Unkillable character takes lethal damage (health kept at 1), or a dead one is hit again; once | none in levels 1–2 |
| combat, alarm, out-of-ammo, no-path | AI events | 5b; none set in levels 1–2 |

Die, hurt and defeated scripts are deferred to the end of the damage step and then run in order [L].

### 7.3 Character commands used by levels 1–2

Counts are call sites (comments excluded) in level 1 (vanilla = AE) and level 2 vanilla / AE [D]. Not used in
levels 1–2: `ai2_followme`, `ai2_movetoflag`, `chr_givepowerup`, `chr_wait_health`, `chr_facetoflag`,
`chr_unkillable`, `ai2_idle`, `ai2_makeaware`.

| Command | L1 | L2 v/AE | Behaviour [L] | 5a |
|---|---|---|---|---|
| `ai2_spawn name [force]` | 79 | 45/45 | create the CHAR placement with that name at its stored spot. Refused silently when it was already created this level and is not CanSpawnMultiple (dead or alive), unless `force`. A name with no placement does nothing (level 2: `backup_thug_1`) | yes |
| `chr_delete c` | 10 | 7/7 | remove a living character at once (no death, no script, no drops, no corpse) | yes |
| `chr_teleport c flag` | 5 | 0 | move to the flag's position (facing unchanged) | yes |
| `chr_set_health c hp` | 3 | 0 | set health; ≤ 0 kills (death script runs); > 0 on a dead character **revives** it (back to the living, physics on) | yes |
| `chr_full_health c` | 1 | 0 | health = maximum (as set_health) | yes |
| `chr_giveweapon c w` | 1 | 0 | replace the character's weapon with a new one of class w | yes |
| `give_powerup type [n] [script id]` | 3 | 0 | give a power-up (`ammo`, `cell`, `hypo`, `shield`, `invis`, `lsi`) to the player or the given script id | yes |
| `chr_inv_reset c` | 2 | 0 | empty the inventory: spares, hypos, LSI, shield, cloak, and the weapons | yes |
| `chr_forceholster c 1` / `c 0 [draw]` | 4 | 1/1 | cinematic holster / end it (optionally draw again); the player's own draw key ends it too (R-PlayerDraw) | yes |
| `chr_changeteam c Team` | 7 | 0 | team by name: `Konoko`, `TCTF`, `Syndicate`, `Neutral`, `SecurityGuard`, `RogueKonoko`, `Switzerland`, `SyndicateAccessory` | yes |
| `chr_invincible c 0/1` | 6 | 0 | invincible: takes no damage and no hurt script (knockback still applies) | yes |
| `chr_nocollision c 0/1` | 6 | 0 | no collision with environment and characters | yes |
| `chr_death_lock c 0/1` | 2 | 0 | the character dies (scripts, drops, death animation) but never leaves the world (§10.2) | yes |
| `chr_lock_active c` | 2 | 3/3 | keep the character in the "active" (fully simulated) set | no-op (R-Active) |
| `chr_animate c anim [frames] [interp]` | 22 | 16/17 | play a TRAM by name (`chr_animate_block`: wait until the previous scripted animation's lock has run out first). With `frames` > 0 the animation is locked for `frames` ticks and **repeats** until then, then the character goes to Stand; without, it plays once and normal transitions follow. `interp` = blend frames | yes |
| `chr_animate_block` | 0 | 3/3 | as above | yes |
| `chr_envanim c OBAN [norotation]` | 3 | 10/12 | drive the character's body along an object animation (OBAN) | cutscenes.md |
| `chr_wait_animtype c t…` | 23 | 0 | **wait** (§7.4) until the character's current animation type, or an active overlay's type, is one of up to 16 names (case-insensitive) | yes |
| `chr_wait_animation c a…` | 3 | 0 | wait until one of the named TRAMs plays | yes |
| `chr_wait_animstate c s…` | 1 | 0 | wait until the next animation state is one of the names | yes |
| `chr_has_lsi c` / `chr_has_empty_weapon c` | 1/1 | 0 | bool: has the LSI / has a weapon that is empty with no reload and not reloading | yes |
| `chr_talk c sound pre post [prio]` | 0 | 1/1 | the character says a dialogue line | sound |
| `chr_create id start` | 0 | 1/1 | create AISA setup `id` at its flag (§9.3) | yes (level 2) |
| `chr_neutral` (= `ai2_passive`, alias `chr_freeze`) | 0 | 1/1 | as `ai2_passive` | yes |
| `ai2_dopath c path` | 42 | 7/7 | §6.1 (a third argument is ignored) | yes |
| `ai2_setjobstate c` | 35 | 0 | §6.1 | yes |
| `ai2_makeignoreplayer c 0/1` | 21 | 0 | the AI no longer perceives the player at all | yes |
| `ai2_passive c 0/1` | 8 | 0 | passive: the AI stops thinking and halts; 0 resumes its state. Scripts still animate, teleport and play films on it | yes |
| `ai2_allpassive 0/1` | 0 | 7/7 | all AIs passive; the same switch `begin_cutscene` sets and `end_cutscene` clears (cutscenes.md §4.1) | yes |
| `ai2_setmovementmode c mode` | 6 | 0 | §4 movement modes; on the player only after `ai2_takecontrol 1` | yes |
| `ai2_attack c target` | 3 | 4/4 | make c aware of target as an enemy and attack it (skips the startle) | yes (5b-1, ai.md §3.1) |
| `ai2_doalarm c [console]` | 6 | 2/2 | run to the given alarm console (0: nearest) and use it | stand-in (R-Alarm) |
| `ai2_tripalarm group [c]` | 0 | 3/3 | trip an alarm group, caused by c (default the player) | yes (5b-1, ai.md §3.1) |
| `ai2_takecontrol 0/1` | 0 | 0/2 | the AI movement system drives the player; player input is ignored meanwhile | yes |
| `chr_focus n` | 0 | 0/2 | AE only. Debug command in the original: control and camera switch to character index n (creation order, player = 0) | yes (camera) |
| `lock_keys [group]`, `input 0/1` | 14 / 21 | 0 / 20 | §9 | yes |
| `playback c film …` | 20 | 18/18 | films (`cutscenes.md`); a character playing a film ignores its brain | cutscenes |

### 7.4 Waits [L]

A waiting command (`chr_wait_*`, `chr_animate_block`, `chr_wait_health`) checks its condition when called and, if
not met, pauses only its own script task and **calls itself again every tick** until met. It is a level check, not an
edge: `chr_wait_animtype 0 punch` returns at once if the player is already punching. If the character is not
found or not active the wait ends immediately. Unknown type names are skipped with a warning; if none remains the
wait ends.

Name tables: BSL animation-type names are the engine's names (`Punch2`, `PPK`, `Standing_Turn_Left`,
`Throw_Forward_Punch`, `Pickup_Pistol_Mid`, `Autopistol_Recoil`, `Reload_Rifle` …). They match our
`AnimationEnums` names case-insensitively with underscores ignored, **except** `Reload_Rifle` (ours:
`ReloadPhaseRifle`, 165) — and, outside levels 1–2, the other reload names (`Reload_Stream` 166 …). Animation
states (`Run_Slide`) likewise. `Autopistol_Recoil` and the reload types are overlay animations: the wait must see
overlay types.

## 8. NEUT: neutral behaviour (level 1 needs it)

### 8.1 Layout (variable size: 0x100 + 40 × lines; verified on all 493 objects [D])

| Offset | Type | OniSplit | Meaning |
|---|---|---|---|
| 0x24 | char[32] | `Name` | |
| 0x44 | int16 | `NeutralId` | the id CHAR 0x1D6 refers to |
| 0x46 | int16 | — | number of dialogue lines |
| 0x48 | uint32 | `Flags` | 1 NoResume, 2 NoResumeAfterGive, 4 Uninterruptible |
| 0x4C | float[4] | `Ranges` | trigger, talk, follow, enemy (units) |
| 0x5C / 0x7C / 0x9C | char[32] ×3 | `Speech` | trigger, abort, enemy sounds |
| 0xBC | char[32] | `Script/AfterTalk` | BSL function run when the talk ends |
| 0xDC | char[32] | `Rewards/WeaponClass` | `none` or a weapon |
| 0xFC / 0xFD / 0xFE / 0xFF | byte ×4 | `Ammo`, `EnergyCell`, `Hypo`, `Other` | reward counts; Other bits 1 shield, 2 cloak, 4 LSI |
| 0x100 + 40·i | | `DialogLines` | uint16 flags (1 player speaks, 2 give items, 4 anim once, 8 other anim once), 2 pad, int16 anim type (202 = ActTalk), int16 other's anim type, char[32] speech |

### 8.2 Why 5a needs it

Level 1 cannot be finished without one neutral interaction [D]: console 9 (`open_warehouse`, which unlocks the
warehouse doors 84–86) starts **inactive** and is activated only by `gotoconsole`, the AfterTalk script of NEUT 18
`Talk_About_Truck` (flags Uninterruptible; ranges 100 / 40 / 200 / 70; one line `c07_02_06civmale`, anim ActTalk),
used by `Bay6_Neutral_2` (generic_male_2, team Konoko, Unkillable). `gotoconsole` then makes the neutral run to
console 9 (`ai2_doalarm Bay6_Neutral_2 9`) and, 180 ticks later, enables trigger volume 06 whose script repeats the
`ai2_doalarm`. The player can use the activated console herself. Level 1's other placed neutral, `Bay6_Neutral_1`
(NEUT 19 `Go_Upstairs`, no AfterTalk), is optional. Level 2's three (`victim_femsci_1` gives 1 clip,
`hidden_sci_1` 1 hypo, `victim_mansci_1` 2 hypos then AfterTalk `flee`) are optional.

### 8.3 Behaviour [L]

The interaction starts automatically when the player is within the trigger range, the neutral sees her, it is not
hostile to her, no enemy is within the enemy range (otherwise it retries 300 ticks later), and it can reach her
(straight line or path within the trigger range); checks run every 30 ticks. The player can also start it with the
action key within 35 units and 60° of her facing. The neutral comes to talk range, both face each other, the lines
play in order (speech, animations; a give-items line hands over the rewards), then the AfterTalk script runs.
NoResume/NoResumeAfterGive stop it from starting again; an enemy coming close aborts a non-Uninterruptible talk.

As built (milestone 5a Task 23, `NeutralTalk`): the automatic trigger (every 30 ticks, trigger range, a clear line
between the pelvises, no enemy of the neutral within its enemy range, else retried 300 ticks later) only makes the
neutral say its trigger line and run to the player (stopping at 25 units or inside its talk range) — the conversation
itself starts once the player **accepts it with the use key** (within 35 units and 60° of her facing), as in the
original [L]. Then both stand facing each other (her own input is suspended), the lines play through the dialogue
system in order (a line waits while another line plays; speaker animation = the line's type, the other character's =
its other type), a give-items line hands the rewards over at once (no walk-up and give animations), and at the end
the neutral returns to its job and its AfterTalk runs with its name; a completed talk never runs again [L]. An enemy
within the enemy range (checked every 10 ticks) aborts with the enemy line; the follow range and 1.5 × the trigger
range end an approach; an aborted talk blocks the automatic trigger for 180 ticks and resumes at the first unfinished
line. Not reproduced: the hail animation and timer, the player's keys aborting a talk (so Uninterruptible changes
nothing). Level 1 (both sets, flat floor): Konoko 20 units in front of `Bay6_Neutral_2` presses the use key on tick 5,
the talk starts on tick 7, `c07_02_06civmale` plays, `gotoconsole` activates console 9 on tick 485, `ai2_doalarm`
starts the run on tick 492, the neutral uses console 9 on tick 707 (standing on its marker) and `open_warehouse`
unlocks doors 84–86 and sets objective 3.

Later levels (demo D3) [D, B]: every level from 2 on has placed neutrals with talks (level 8's `LSI` hands over the LSI,
NEUT 1 `conv_laser_torch`; level 9's `D1_neut02` runs `power_deactivate` after its talk; most of the rest give
items), all served by the same `NeutralTalk`. `ai2_neutralbehavior c name` (levels 9 and 11, always with `none`)
replaces the character's behaviour: the level's NEUT of that name (case-insensitive; an unknown name is a missing
object) or none, so it no longer talks; an interaction it is in ends at once without its AfterTalk, and a new
behaviour may talk again (**assumed**: the data never sets a name). `chr_neutral c 0/1` is `ai2_passive` (above;
levels 2, 8, 11, 12, 18, 19 freeze cutscene actors with it), not a talk.

## 9. Player control by scripts

### 9.1 Keys and input [L]

- `lock_keys` with no argument allows only screenshot, console and escape; `lock_keys <group>` **adds** that group
  back (a mask, OR-ed). Groups: `keys_movement` (forward, back, step left/right), `keys_jump`, `keys_crouch` (crouch
  and its fire alias), `keys_attack` (punch, kick, fire, alt fire), `keys_pause`, `keys_action`, `keys_inventory`
  (swap, drop), `keys_walk`, `keys_hypo`, `keys_reload`, `keys_all`. The mask is applied to button presses only:
  **mouse look stays live**, which level 1's first lesson needs (`chr_wait_animtype 0 standing_turn_left
  standing_turn_right` with movement keys locked). The mask resets to all keys when a level loads.
- `input 0` zeroes all player input (buttons and look); `input 1` restores it. Cutscene start/stop do the same
  (`cutscenes.md`). Player input is also zeroed while `ai2_takecontrol 1` is on.
- Level 1 sequence: `lock_keys` + `lock_keys keys_pause` at the start, then `keys_movement`, `keys_action`,
  `keys_jump`, `keys_inventory`, `keys_crouch`, `keys_attack`, `keys_reload` as lessons unlock, `keys_all` at the end
  (`cheater` debug function and `lastreview`).

### 9.2 Animating the player

`chr_animate 0 KONOKOwatch_start 60 12`, `…watch_idle 15`/`3000`, `…watch_stop` (the wrist-compass moments,
always inside `input 0 … input 1` or a cutscene), `KONOKOlev1_intro`, `KONOKOlev1_Outro1/2`. With the frame count,
the animation loops until the count runs out or the next `chr_animate` replaces it [L].

### 9.3 Legacy setups: AISA and `chr_create` [D, L]

AISA (OniSplit layout): 22-byte header then int16 count, then 352-byte entries: name char[32], script id int16, flag
id int16, flags uint16, team uint16, ONCC link, 36 pad, 8 script names char[32], ONWC link, ammo int16, 10 pad.
`chr_create id start` creates the setup with that script id at its flag (position and facing), with the class's
health, no extra health, and makes it an AI; the script id then names it. Level 2 uses it once: `chr_create 1050`
(Muro, flag 0) for the intro; level 2 also calls `chr_envanim 1003 …`, a setup that is never created (a no-op
warning). Level 1's AISA has only the player entry.

### 9.4 AE level 2 intro differences [D]

AE's `manplant_cutscene.bsl` moves `ai2_spawn Recep` later, adds `ai2_takecontrol 1`, three `chr_envanim Recep
IntroSecBox01 norotation`, `chr_animate Recep SECRETsit_prehello 300`, `chr_focus 3` with `cm_distance = 300` and
`cm_orbit 0.07 720`, and restores `chr_focus 0`, `ai2_takecontrol 0`, `cm_distance=33`; it comments out
`cm_interpolate Camout01 0`. AE's level logic adds `env_show 560 0`. `chr_focus 3` targets the fourth character
created: konoko, partner_cop_1, partner_cop_2, **Recep**.

## 10. Death

### 10.1 Sequence [L]

At health 0: the defeated script (if any, once), AI notified, AI state deleted, removed from the living (scripts
can no longer find it by name except the "also dead" commands), the **drawn weapon dropped**, speech stopped, the
death candy dropped (non-player: the CHAR "drop" counts of clips, cells and hypos one by one, a full shield, a full
cloak; unless NoAutoDrop also the remaining shield, cloak and the LSI), the class death particle, then the **die
script** runs at once, then the death animation. Stages after that: the body moves (falls, slides) until it has been
on the ground and still for 120 ticks (or 15 s, or it fell too long: no corpse); then it drops its remaining
(holstered) weapons and its physics stop; then, as soon as it is not drawn (off screen or lowest detail), it is
turned into a static corpse and the character is deleted. A class death delete delay > 0 (only the Mad Bomber) deletes
it after that many ticks without a corpse.

**R-DeadStaysDown (playtest 4; ours, as the original's own rule is not in the data).** A body must end lying down, whatever it was doing. Each tick of a dead body (`Fighter.StayDown`): off the floor, its next touchdown is the dead landing; on the floor, after any throw it was in has played out (the thrower's ends standing), a body neither lying down nor about to land plays a body knockdown. `chr_envanim` bodies are left to the animation. Dying on the floor in an air state (a jump's start, the tick of a touchdown) is a normal knockdown (R-AirKD), and the dead always use the Combat varient, where the dead landing is, also when a script killed them out of fight mode. The bug this fixes: a killing blow near a ledge or on a step started the right knockdown, the knockback carried the body off the floor, and the plain landing (`None` to Standing) stood it up for good: alive to the eye, not attacking, not colliding and ignoring hits. Measured before the fix: `Roof_Striker_3` in level 3 (both sets); of 3632 deaths in the sweep, 348 stayed up (also a thrower killed mid-throw, a death on the tick of a touchdown, a script kill in the air). Checks: `DeathSweepRealDataTests` (every animation set × 24 states × 8 kinds of damage, both sets), and the fight sweep's `undead` anomaly on the real geometry (level-completion.md §4), which has no budget.

**R-BodyRest (play-through 6; the original's stage above [L]).** A dead body that has lain still on the floor for 120 ticks
(`Fighter.RestTicks`: on the floor, lying, not driven, locked, thrown, knocked or sliding, and neither moved nor turned by its
move) stops its physics: its controller no longer steps (no collision tests, no animation frames). It wakes, counts its
still ticks again and moves as before, when anything disturbs it: a knockback or slide (an explosion's push), a throw, a
script that moves, turns, animates, drives, locks or revives it (its position, facing, animation or frame differ from
where it came to rest), it leaves the floor, or a switchable piece within 30 units of it (`LevelWorld.WakeMargin`, the
piece's box) becomes solid or passable (a door, a broken pane, `env_show`). Our bodies take no hits (melee and shots
pass over the dead), so a hit cannot wake one. Not built: the original's later stages (the holstered weapons dropped, the
static corpse); the body stays a character. Why: the bodies of a played level 14 (20 by the scan scene) each moved through
Godot's physics every tick, by amounts too small to change their position: a quarter of a tick. Measured headless (the
driver's level 14 run, the scan scene skip, alternating runs): 0.49 ms a tick before, 0.37 after. The rest is saved
(format 7: the still ticks and where it came to rest); a format 6 save still restores, its bodies awake (`Snapshot.OldestReadable`).
Checks: `BodyRestTests` (rest after 120 still ticks, a knockback and a vanished floor wake it, a script move wakes it, the skipped
scene equals the played one, a save keeps the rest).

**R-DeathParticle: the Mad Bomber's countdown [D; ONCC `mad_bomber`, 3RAP `mad_*`, both sets].** Only `mad_bomber` has a death
particle (`mad_e01`, ONCC 0xBF4) and a delete delay (190 ticks, 0xC92). Any death of the class runs it (shots, blows, falls, `chr_set_health`;
no script is involved): `mad_e01` → `mad_e02` → `mad_e03`, one second each, each showing a rising digit (`mad_p01`–`p03`: textures `count3`, `count2`, `count1`, the
`mb_countdown` beep on each) → after 180 ticks `mad_x01`: DamageBlast 100–130, stun 120–140, knockback 70–90, radius 75, no falloff, type 5 Blownup, not self-immune and
unowned, so it hurts everyone including other bombers (which chain) and Konoko (200 → 94 in the checked run), sound `sbg_explo`, fire and flying debris. Glass is not broken by it (R-ChargeGlass). Ten ticks
later the body is deleted without a corpse. **Ours (inferred):** the particle appears at the pelvis, upright, and stays there, as its classes have no attachment or owner; the body may slide or fall away from it.
`mad_p04` (invisible, 3.5 s, AI dodge and alert radii) is the blast's warning to AIs, but it has no owner (`mad_e01` passes none on), and our dodging needs one, so AIs do not run from it yet.
A placed `Unkillable` without a defeated function: `Bay6_Neutral_2` (1), `a_v3` (8), `D2_f25` (10), `WindowNinjaRun` (11), `E_`, `D_`, `B_SuperNinja`, `NinjaZip` (12), `shinatama_3` (13), both sets; level 4 places no Unkillable (§10.4 says which of them stay so). Levels: 3 (`Vat_MB_1`, `backdoor_striker_3`; `Tower_MB_1` is Unkillable, so its defeat runs `bomber` and it never counts down: the ending's blast is the placed one) 4 (`mad_bomber_1`, `mad_bomber_2`) and 6 (`mad_bomber1`, `tarmac_tanker_2`, `compound_bomber_1`, `hangar1f_enemy_2`). No level script depends on the blast.

### 10.2 Bodies do not fade [L, D]

`chr_death_fade_start` (7200) and `chr_death_fade_frames` (180) exist as variables but nothing reads them in the
shipped engine. Bodies stay: corpses live in a per-level ring (CRSA in ONLV): level 1 has 20 slots, 1 pre-placed
corpse (`generic_male_1` at (419, 51, −627)), so the 19 newest dead bodies remain; level 2: 20 slots, 2 pre-placed
(`bd_4`, `bd_5`), 18 dynamic. A 20th death recycles the oldest dynamic slot. `combat.md` R-Death said bodies fade
out after 7200 ticks over 180; corrected there in milestone 5a. The pre-placed corpses are drawn: their CRSA poses
decode (19 part matrices in level space per corpse, translations within a body length of the pelvis, rows scaled by
the class's scale, 0.966 for level 1's `generic_male_1`; milestone 5a Task 4). Level 1's corpse is the dead agent
Chang in bay 3 (vanilla's editor name `lvl_1_Bay3_Cop_A_corpse`), the body Konoko finds before `checkLSI`; level 2's
are two dead scientists. Playtest 2 found that milestone 5a decoded them but never drew them (only Chang's drops lay
there): Play now loads each corpse's class (`LevelData.CorpseClasses`; none of them is a placement's class) and draws
every body part at its stored matrix, static, for the whole level, no collision (they hold the ring's fixed slots).

`chr_death_lock c 1`: the character still dies (scripts, drops, death animation, removed from the living) but never
becomes a corpse or is deleted; `chr_set_health c n` (n > 0) brings it back. Level 1's dummies use exactly this.

### 10.3 The player's death

Both levels give the player the die script `you_lose`: `sleep 240`, `fade_out 0 0 0 180`, `sleep 240`, `lose`
[D]. The `lose` command ends the level as failed (level flow survey).

### 10.4 No endless fight (R-NoEndlessFight, ours)

Not the original: the user's rule that a player must not be left with an enemy she cannot beat (2026-11-05). Two conditions, each in one place.

**A placed Unkillable with nothing to end it dies** (`ScriptCharacters.NothingEndsIt`, at creation): no defeated function, hostile to her either way by the team table, and no `chr_delete` of it in the level's scripts. It is then an ordinary mortal: any damage can kill it, its die function runs once. `chr_unkillable` still sets the flag for anyone. Reach, measured by `UnkillableRealDataTests`: vanilla `D2_f25` (10), a TCTF swat with a gun that `cross_fire` spawns against a Syndicate tanker (that tanker can now kill him too, so she may find him dead); No script names him after that fight. (The Mukade Spasm mod in the measured AE install also had its fake Mukades `E_`, `D_`, `B_SuperNinja` freed so; that mod no longer runs, bsl.md §1.)

Those keeping the flag (flag 0x40 with no defeated function otherwise, 9 names per set minus those above): friends and neutrals nobody fights, `Bay6_Neutral_2` (1; the warehouse's door and alarm scripts need him), `a_v3` (8; a bystander, Neutral in vanilla and TCTF in AE), `shinatama_3` (13; her ghost path's end deletes it). And scripted scenes the scripts delete: `WindowNinjaRun` (11), vanilla `B_`, `D_`, `E_SuperNinja`, `NinjaZip` (12). With a defeated function, whose scripts end the fight at 1 health and delete him: `Barabus`, `Tower_MB_1` (3), `IntroMuro`, `griffin` (13); `OutroNinja` (12) wins the level.

**Her blows land on an armed Switzerland character** (`HitTest.HerBlowOnSwitzerland`), unless a script made it invincible or she is playing a film. Melee between friends does not land [L] (§11), and every team is Switzerland's friend, so level 4's `mad_bomber_1` (not Unkillable: a Switzerland gunman by his fuse who then flees, `patrolscript0200` deleting him) took no blow at all: unarmed, she hit him for ever. Shots always hit him. AIs keep the friend rule. The team's unarmed members keep it too, so she cannot kill a story person: `ShinShin` (10, invincible only when the level starts at point 0), `Honey` (10), `ZomShin` (18), `OutroMuro`, `OutroComguy` (3); the armed others (`OutroTCTF0x`, `LoseTCTF0x` in 1, `BombTCTF1`, `BombTCTF2`, `BombComguy` in 3) stand in her cutscenes only and are deleted there. Not the team, but also out of the rule: level 8's `LSI`, team Konoko, invincible by script with no end, hands over the LSI by talk and nobody fights him.

## 11. Teams [L]

Friend-or-foe of (team, target team): same team or either Switzerland → friend. Otherwise: Konoko: TCTF friend,
Syndicate hostile, else neutral. TCTF: Konoko friend, Syndicate and RogueKonoko hostile. Syndicate: Syndicate
Accessory friend, **everyone else hostile**. SyndicateAccessory: Syndicate friend, else neutral. Neutral: neutral to
all. SecurityGuard: Syndicate and RogueKonoko hostile. RogueKonoko: Syndicate and TCTF hostile. The relation is not
symmetric (Syndicate is hostile to Neutral, Neutral is neutral to Syndicate).

Melee hits between **friends** do not land (except throw targets, and her blows on an armed Switzerland, §10.4); projectiles hit everyone. Level 1 relies on
this: the shooting-range targets `dum_train_shoot(2)` are team Konoko (shot, never punched), and after the range
`droid2_gone` switches the player to Syndicate until the swing cutscene sets her back to Konoko.

## 12. Level 1 training partners

All training characters are `ninjabot` placements, not BSL functions: `dum_hit_flash`, `dum_train_throw`,
`dum_train_block`, `dum_train_shoot`, `dum_train_shoot2` (the spec's "`dum_train_*` (40)" counts their names as
arguments) [D].

| Character | Setup [D] | What the scripts make it do [D, L] |
|---|---|---|
| `dum_hit_flash` (8693) | team Syndicate, +10 health, job patrol 45 `patrol_dum_hit_flash` (lock-in, MoveAndFaceFlag 7023), hurt `hurt_dummy1`, die `regen1` | spawned + `chr_lock_active` + `chr_death_lock 1` after the combo lesson; its job ends locked in and it stays so (§6.1), so it does not attack during the seconds until `train_hit_flash` (trigger volume, `sleep 60`, a blocking line) orders `ai2_makeignoreplayer 1`. The first hit runs `hurt_dummy1` once: four rounds of message + `ai2_dopath … patrol_dum_hit_flash` + `ai2_setjobstate` 300 ticks apart (walk back to flag 7023 after being knocked about), then opens the throw room. If killed, `regen1`: 360 ticks later `chr_set_health 50` (revive) and back to its flag |
| `dum_train_throw` (8697) | Syndicate, job patrol 46 `patrol_train_throw2` (loop: guard 300 frames at flag 7024 ±30°, then MoveNearFlag 7024 within 20), hurt `lockthrow`, die `regen2` | spawned + lock_active + death_lock + ignore player. During the throw lesson the script re-issues `ai2_dopath … patrol_train_throw2` + `setjobstate` every 180 ticks (nine times) so it walks back to its spot between throws. First hurt locks the door behind the player. `regen2` revives it with 50 health — and, a script bug, sends **`dum_hit_flash`** down `patrol_train_throw2` |
| `dum_train_block` (8691) | Syndicate, job patrol 56 (`patrol_56`: lock-in, guard forever at flag 7041), die `disable_tv46` | spawned with ignore player 1. `train_block2` sets ignore player **0** and `ai2_dopath … patrol_56b` (guard forever at 7041, no lock-in): it **attacks Konoko** with real melee AI while she practises blocking (she is `chr_invincible` from the end of the throw lesson until the shooting lesson). Trigger volume scripts (`block_path` on exit, `block_path2` on entry) set ignore player 1 and send it back to `patrol_56` (the volume's square is marked on the floor by eight `d_WH_DCTRBND` decals, particles.md R-Decal); `flash_path`/`throw_path` (on exit) return the other two dummies 90 ticks after the player leaves their rooms |
| `dum_train_shoot` / `…shoot2` (8703, 8756) | team **Konoko**, no job, die `droid1_gone` / `droid2_gone` | spawned passive + invincible. After the 18 glass targets break (`env_broken(3001, 3018) eq 18`) the phase rifle appears; then shoot: invincible 0, passive 0, `ai2_dopath patrol_train_shoot` (lock-in, loop MoveThroughFlag 7009 ↔ 7010): a target running back and forth. Its death starts shoot2 on 7007 ↔ 7008; shoot2's death ends the training |
| `demo1`, `demo2` (ninjabot, −5 health), `demo3` (CopfemA1, +57) | team TCTF; die `demo_over`, `demo_over`, `demo3dies` | "Karen fights" demo before the crouch lesson: spawned with no collision on `pdemo1/2` (run to a guard spot) and `pdemo3` (creep loop). At trigger `t71` collision returns and the two ninjabots switch to **Syndicate**: an **AI-versus-AI fight** the player watches or joins. Both ninjabots dead → demo3 walks to `pdemo4`; demo3 dead first → the ninjabots become team Konoko. All three deleted by `train_block2` |

Train_TD_1/2/3 (thug_wh, team Neutral, CanSpawnMultiple, melee profile 18 `NINJABOT_Train1`) are never spawned [D].

## 13. Who is present, who is spawned [D]

| | Level 1 | Level 2 |
|---|---|---|
| CHAR placements | 58 | 39 |
| present at level start | 1: the player `char_0` (konoko_generic, unarmed) | 1: the player `konoko` (k3, w1_tap, 1 clip, 1 hypo) |
| AI present at start | **0** | **0** |
| `ai2_spawn` call sites / distinct names | 79 / 51 | 45 / 37 (36 placements + `backup_thug_1`, absent) |
| NotInitiallyPresent never spawned | 6: `konoko`, `Train_TD_1/2/3`, `shinatama`, `A_t47` | 2: `patrol_striker_4`, `extra_thug_1` |
| names spawned from several call sites | 18 (save-point branches and alternatives; the spawn-once rule makes repeats no-ops) | 8 |
| legacy `chr_create` | 0 | 1 (Muro, script id 1050) |

Spawn order [L]: level load evaluates the scripts' globals, then creates the player (index 0) and the initially
present placements in object order, then runs `main` at game time 0; spawn scripts of characters created at time 0
run on tick 1.

## 14. Straight-line following in levels 1–2 [D, heuristic]

Method: for every character–path pair levels 1–2 use (CHAR jobs plus `ai2_dopath` calls), the sequence placement →
movement flags (→ loop target) was tested with rays between consecutive points at 8, 16 and 24 units above the
lower floor against the level's render geometry (our OBJ export). "Blocked" = all three rays hit geometry. Paths
started by `ai2_dopath` were measured from the placement point (the real start differs).

| | Level 1 | Level 2 |
|---|---|---|
| segments | 125 | 108 |
| blocked at all three heights | **46 (37%)** | **56 (52%)** |
| of those, with a height change ≥ 45 units (stairs) | 7 | 8 |

Blocked segments that matter for finishing level 1 or starting level 2:
- `Bay4_Comguy_1` → `Run_To_Alarm` (placement → flag 88, 50 units up) and `patrol_42`: the alarm cutscene
  (`alarm_trig`) runs only when he reaches console 6, through stairs.
- `Bay6_Neutral_2`'s run to console 9 is not a path (it is `ai2_doalarm`); placement (−376, 100, 475) → console
  (−300, 100, 459) is a 77-unit straight line on one floor (clear at all heights).
- The dummies' own paths are clear, except the `regen2` bug path (`dum_hit_flash` → flag 7024 is in the next room).
- Every patrolling enemy in bays 2–6 and the warehouse has at least one blocked leg (crates, HVAC blocks, pillars);
  with straight lines and wall sliding they would walk into a crate and stay there.
- Level 2's partner cops (`partner_1/2`, `cop_backup_*`, up to 850 units through rooms) cannot follow Konoko by
  straight lines at all.

Since milestone 5b-2 every such leg is routed (R-Move (5b-2), §16; ai.md §5): with every door open each leg of these
paths has a route (level 1 37 legs, 15 across rooms; level 2 46 and 23; `NavRealDataTests`), the 5a unstick set is gone
from the checks, and the straight mover with its unstick rule remains only for levels without navigation and for a
start outside every room.

## 15. What our code has today

- `src/OniNextgen.Formats/Templates/CharObject.cs` reads every CHAR field (flags, names, 8 scripts, health, job,
  patrol id, CMBT/MELE/NEUT ids, inventory, team, ammo, alert, pursuit). `Domain/Placements.cs`
  `CharacterPlacement` keeps class, name, weapon, position, facing, flags, team, extra health, ammo %, spare clips
  and cells; it drops scripts, job, patrol and profile ids and the drop counts.
- No reader for FLAG, PATR, NEUT, AISA or CRSA.
- `game/src/LevelCharacterLayer.cs` draws every placement in its idle pose, dimming NotInitiallyPresent ones; it
  does not simulate them. `PlayMode` spawns only the player (from the IsPlayer placement) and sparring partners on
  key G, all on team 1 with a `SparringBrain` that locks on the nearest opponent of another team.
- `Fighter.Team` is a read-only int; the melee hit test skips victims with **equal** team numbers (not the Oni
  friend table). No death bodies fading, no corpse ring, no revive.

## 16. Rules for implementation

- **R-Spawn:** load creates the IsPlayer placement first, then every placement without NotInitiallyPresent in
  object order (none in levels 1–2), then runs `main`. `ai2_spawn name [force]` creates the first placement whose
  name matches exactly, at its stored position and facing, unless a copy was already created this level and the
  placement lacks CanSpawnMultiple (and `force` is absent): then nothing happens, no warning. A missing name logs a
  warning once. The stored Spawned bit (0x20) is ignored.
- **R-Class (demo, Hard's upgrades):** every creation of a CHAR placement draws its class (ai.md §1.3): on Hard an
  UpgradeDifficulty placement takes a class of its variant's upgrade; a RandomCostume placement takes a class of its
  (possibly upgraded) variant on every difficulty (ours), whole on Hard and as looks only on Easy and Normal (the
  placed class's health, combat and AI numbers kept); one class evenly among the level's classes of that variant
  (level file, then level0; inferred), from the world's own seeded class stream (saved). Otherwise, and for the player and AISA
  setups, the placed class. The melee id follows the default-melee rule of ai.md §1.
- **R-SpawnState:** a spawned character gets health = class + extra (≥ 1) × the difficulty factor (normal: 1), the
  placed weapon with its magazine fill, spare clips/cells/hypos, shield (1 = full), cloak, LSI flag, drop counts,
  team, and the job (patrol path by PatrolId, or idle). Its spawn script starts as a new script task in the same
  tick, before the spawning script continues.
- **R-Name:** commands resolve a character by script id (int or numeric string; 0 = player; AISA ids) or by exact
  name among living characters; the "also dead" commands (§7.1) search the dead too. Not found: warn once per
  command and name, do nothing, return the type default.
- **R-Path:** follow PATR points with the semantics of §4 and §6.1: instant points fall through in the same tick,
  blocking points wait; guard with 0 frames waits forever; Loop/LoopFrom jump; ForkScript (21) waits for
  `patrolscriptNNNN`, CallScript (20) does not; IgnorePlayer (22) is the lock-in flag. `ai2_dopath` replaces the
  current state, `ai2_setjobstate` makes it the job; a finished non-job path returns to the job, a finished job
  path leaves the character idle (still locked in if the flag was set: §6.1, assumed). Passive characters refuse
  `ai2_dopath`.
- **R-Move (5a):** between points the character walks (or runs, by the movement mode; by-alert-level = walk;
  creep = crouch walk; *_noaim = without weapon aim) straight at the target with the normal character controller,
  sliding along walls. **R-CreepStill [L] (play-through 3):** creep also holds crouch while the character stands, passive
  or on its job (the original adds the crouch key to a stopped AI in creep mode); `crouch` and `stop` are not modes the
  original's AI moves by. Its one script use is level 10's `ai2_setmovementmode ShinShin creep` after her set film: she
  waits in `SHINATsit_idle` (her crouch idle) until her cutscene; she used to stand. **Stuck rule:** no progress of 2 units in 120 ticks counts as a path-finding failure; after 4
  failures the point is skipped (the engine's own give-up count). A point whose flag is missing is skipped with a
  warning (level 1 flag 19).
- **R-Move (5b-2, on Nav; `NavMover` under `PathFollower`):** every move between points (job paths, `ai2_dopath`,
  pursuit errands, alarm runs) follows a route (ai.md §5): rooms and their crossings, each room's grid waypoints
  searched when the walker enters it within the tick's search budget (it stands while its request waits), steered
  straight at the next waypoint, which counts as reached within 2 units or once passed. It re-plans from where it
  stands when a room of the rest of the route changed in the overlay (a lock, a jam, a hidden group), when it is more
  than 12 units off its segment, when the goal moved (under 8 units within the goal's room only the route's end moves;
  more at most every 20 ticks, at once when the goal leaves the planned room), and when it came less than 2 units
  closer to its waypoint in 60 ticks of walking. Path errors: a failed plan (goal in no room, no route, no grid path
  even across impassable marks) or a no-progress re-plan; it stands 60 ticks and tries again (a no-progress one at
  once); the fourth on one point skips it (`nopath <character> <path> #<point>`); a pursuit errand ends at its first
  (as if arrived, logged the same way), an alarm run too (given up, back to the job; 5b-2 Task 8). The route's end counts as arrival (a goal in blocked cells ends at the nearest
  free cell). Arrival distances, movement modes, crouch-first and ReturnToNearest keep their 5a meaning. The straight
  5a mover with its unstick rule remains only on a level without navigation (one printed warning) and for a character
  outside every room (it walks straight at the goal and tries to plan again every 20 ticks). Moving into a wall
  (`CharacterController.LastMove.HitWall`) for 60 consecutive ticks with less than 2 units of progress logs
  `wallrun <character> <activity>` once per point. A pursuit whose point moves keeps its errand and moves its goal.
- **R-Arrive:** MoveTo/MoveAndFace/Guard arrive within 4 units (then turn to the flag's facing for face/guard
  points, at the normal turn rate); MoveNear/MoveThrough within their distance (0 → 4). Our choice of 4: the
  engine's default arrival tolerance is not in the data.
- **R-Guard (5a):** a guard point turns the character to the flag's facing and, for its frames, sweeps the head
  (not the body) ±angle/2 slowly; no perception (5b).
- **R-StandIn (5a; superseded in 5b-1 by perception, ai.md §2–§3, `AiBrain`):** an AI with no lock-in path point
  active, not passive, not ignoring the player (or the target is not the player), used the sparring brain against the
  nearest **hostile** (§11) living character within the brain's range and in sight (R-ClearLine) and resumed its path
  180 ticks after losing it. Since 5b-1 an AI fights only after a definite contact (a central sight, a melee or
  gunshot noise within 40 units) or being hit, against the one target its `AiBrain` names; a pursuit or a fight
  suspends the path, which resumes from the nearest movement point (ReturnToNearest) when the AI is back on its job.
  `ai2_attack c t` gives c a forced definite contact on t (ai.md §3.1): it fights t at once until t dies or leaves.
  `ai2_makeignoreplayer c 1` hides the player from its perception. Since 5b-3 the fight is the combat body of ai.md
  §4.1: the CMBT melee switch picks hand to hand (the MELE profile's techniques, attack tokens, closing in by a route
  beyond 40 units or out of sight) or, for an armed AI, the sparring brain's R-AIWeapon; an AI without a MELE profile
  that must fight hand to hand faces its target and keeps its ground; a scripted AI blocks only by its profile's
  block roll.
- **R-Alarm (5a stand-in):** `ai2_doalarm c id` makes c run (straight, R-Move) to console `id`'s position and use
  it (its console script runs as if pressed) on arrival; id 0 or missing: the nearest alarm console. Gives up
  after 1,200 ticks. `ai2_tripalarm` and a console's ActivateAlarm event alert the group (5b-1, ai.md §3.1).
  As built (Task 23): the run is a path `alarm <id>` (run mode, then the marker within 4 units); on arrival (or when
  the unstick rule skips the point) the character uses the console like the player (slide onto the marker, the
  Console animation, activation at its action frame) and returns to its job. A given id must name a ready (active,
  unused) console, else nothing happens [L]; id 0 takes the nearest ready console with the IsAlarm flag; a missing id
  is `console <id>`; passive characters refuse with a warning [L]; `ai2_dopath` replaces the run. A synthetic runner
  covers 77 units and uses the console in 164 ticks.
- **R-Neutral (5a minimum):** a living, non-passive character with a NEUT id whose team is not hostile to the
  player starts its interaction when the player is within the trigger range and in a straight line of sight, no
  hostile is within the enemy range (retry after 300 ticks), checked every 30 ticks; or on the action key within 35
  units and 60°. It walks to talk range, both face each other, lines play in order (speech via the dialogue system,
  ActTalk or the given anim types; "give items" lines hand over the rewards), then AfterTalk runs. NoResume and
  NoResumeAfterGive prevent a second run. Required for `Bay6_Neutral_2`.
- **R-Hurt:** the hurt script fires on the first damage taken while not invincible, once per character; the
  defeated script once per character; the die script once per death (a revived character can die again and fire
  it again — level 1's dummies do).
- **R-Death:** the engine order of §10.1, then the body lies (no fade). A body is removed only when 19 newer bodies
  (level 1; per-level CRSA count minus pre-placed corpses) exist, oldest first. A death-locked character is never
  removed. `chr_set_health c n > 0` on a dead character revives it in place: it gets up from the fallen pose with n
  health and rejoins the living; its AI restarts in its job. Supersedes `combat.md` R-Death's fade.
- **R-Delete:** `chr_delete` removes a living character instantly: no scripts, no drops, no body.
- **R-Teams:** teams use Oni's numbers and the friend-or-foe table of §11; `chr_changeteam` changes it at once.
  Melee between friends does not land (throws excepted); shots and blasts hit everyone.
- **R-Keys:** `lock_keys` keeps a 64-bit button mask: no argument → only escape/console/screenshot; a group adds its
  buttons. Applied to button actions only (mouse look unaffected). `input 0` clears all player input including look.
  Both reset on level load.
- **R-Animate:** `chr_animate c anim [frames] [interp]` plays the TRAM by exact name on any character (player
  included), overriding the brain: with frames > 0 it repeats until `frames` ticks pass, then Stand; without, once.
  An unknown animation name is a script error (task continues, command ignored). `_block` waits first while a
  previous lock of more than 1 tick runs. **R-AnimateCut [L] (play-through 3):** without `interp` (or with 0) the new
  animation starts at once, with no blend; a positive `interp` blends over that many ticks. We used to blend 8 ticks (or
  the outgoing animation's end interpolation): at level 10's outro, where each `chr_envanim … norotation` +
  `chr_animate` pair (Blown01, Grab, OutroHand: RealWorld animations, no heights) moves Konoko to its OBAN's start up to
  26 units away, she morphed from her standing idle into the wall pose over those ticks ("the jump onto the wall looks
  crooked").
- **R-WaitAnim:** `chr_wait_animtype` compares the character's current animation type and all active overlay types
  with the names (case-insensitive, underscores ignored, plus the alias `Reload_Rifle` → ReloadPhaseRifle and the
  other reload names); re-checked every tick; not found / no valid names → returns.
- **R-WaitPickup (ours, playtest d8):** a pistol or rifle pickup type (`Pickup_Pistol`, `Pickup_Rifle` and their `_Mid`
  forms) also counts when the character started that pickup (or took the item in a slide or roll, where the
  pickup would have played) at most `Fighter.PickupWaitGraceTicks` (180) ticks before. Level 1's pistol lesson spawns the
  pistol, then sleeps 60 ticks and starts a dialogue line before it waits for `Pickup_Pistol`: a player who took the
  pistol in that second left the lesson waiting for ever (the weapon dial hidden, the targets never armed, no way to
  finish the training). The original has the same script and, as far as we know, the same race; we close it.
  `Pickup_Object` waits (level 1's ammo, cell and hypo hints, roof's `t28`) get no grace (fix round 1): they name no
  item, so an earlier, other object taken in those 3 s must not answer them.
- **R-PlayerDraw (ours, playtest d8):** `chr_forceholster c 1` binds the **player** only until her own draw key: the
  press draws the weapon and ends the force. Manplant (`func_start`, before she has a weapon), lab, state and power
  force the player's holster and never end it, so a weapon she picked up and put away would never come out again
  (playtest: manplant's weapon could not be drawn after holstering). AIs (tctf's `Lc_43`) stay held until the script
  lets go; the cutscene's own cinematic holster (cutscenes.md) is unchanged, and the keys are off in a cutscene anyway.
- **R-Active:** `chr_lock_active` / `chr_unlock_active` / `ai2_active` / `ai2_inactive` are accepted no-ops: every
  character is simulated every tick in 5a.
- **R-Focus:** `chr_focus n` makes the camera follow character n (creation order; 0 = player) without moving player
  control; `chr_focus 0` returns. AE level 2 only.
- **R-Create:** `chr_create id [start]` creates AISA setup `id` at its flag's position and facing, as an AI with its
  class health, team, scripts, weapon and ammo, named by its script id. Missing setup or flag: warning.

## 17. Test oracles [D]

- Level 1 (both sets): CHAR 58, FLAG 146, PATR 63, NEUT 32; level 2: 39 / 104 / 40 / 32. All levels: PATR 994,
  NEUT 493, lengths 76–316 bytes; each PATR decodes to exactly its point count with 0–3 zero bytes left.
- PATR 7370 `Train_TD_3` (level 1): 124 bytes, 5 points, PatrolId 1, ReturnToNearest 1: IgnorePlayer(1),
  MovementMode(5 walk), Guard(600 frames, flag 40, 60°), Guard(600, 41, 60°), LoopFrom(2).
- PATR 9264 `patrol_train_throw2`: PatrolId 46, points Guard(300, 7024, 30°), MoveNearFlag(7024, 20.0), Loop.
  PATR 9259 `patrol_dum_hit_flash`: PatrolId 45, IgnorePlayer(1), MoveAndFaceFlag(7023).
- FLAG 7023: position (−781.44, −298.0, −500.06), Y rotation 221.01. FLAG 95: (430.80, 0.0, −76.35), 90.0.
- CHAR 8693 `dum_hit_flash`: ninjabot, team 2, flags NotInitiallyPresent only, extra health 10, job 3, patrol 45,
  CMBT 3, MELE 35, NEUT 0, scripts die `regen1`, hurt `hurt_dummy1`, position (−780.49, −298.0, −498.87), facing
  269.52.
- NEUT 18 (level 1) `Talk_About_Truck`: 1 line, flags 4, ranges (100, 40, 200, 70), enemy speech
  `civmale1_enemy`, AfterTalk `gotoconsole`, weapon `none`, rewards 0/0/0/0, line (flags 0, anim 202, other 0,
  `c07_02_06civmale`).
- PATR point-type totals over all levels (either set): MoveToFlagLookAndWait 978, MovementMode 724, MoveThroughFlag
  525, MoveToFlag 350, MoveAndFaceFlag 315, LoopFrom 312, IgnorePlayer 293, GlanceAtFlagFor 204, Pause 173,
  MoveNearFlag 149, Scan 148, Loop 129, LookAtFlag 97, ForkScript 50, StopLooking 38, FaceToFlagAndFire 34,
  StopScanning 12, CallScript 9, FreeFacing 1; types 1, 4, 8, 9, 11 never occur.
- Level 1 scripts: 79 `ai2_spawn` calls naming 51 placements, all of which exist; level 2: 45 calls, 37 names, one
  (`backup_thug_1`) without a placement. No `ai2_dopath` names a missing path in either level.
- Level 1 CRSA: 20 slots, 1 used (`generic_male_1`); level 2: 20 slots, 2 used.
- Interpreter checks (no data): `ai2_spawn X` twice → one character unless CanSpawnMultiple; after X dies,
  `ai2_spawn X` → nothing; `chr_set_health X 50` on a death-locked dead X → X alive with 50; hurt script fires once
  for two hits; `chr_wait_animtype` returns in the same tick when already matching.

## 18. Open questions

- The engine's arrival tolerance for exact flag points and its guard-scan head motion (R-Arrive, R-Guard are ours).
- Whether a revived dummy's AI resumes its job by itself in the original or only because the scripts re-issue
  `ai2_dopath` (they always do in level 1, so the difference is invisible there).
- Whether CHAR placements with `Spawned` stored set had any editor meaning (ignored either way).
- Exact `chr_teleport` facing: the original keeps the facing; scripts follow it with nothing, so it is untested.
- As built (milestone 5a Task 17): `ai2_spawn` of every name level 1 uses creates its placement (51; `kerr`,
  `griffin` and `Bay6_Neutral_2` are CanSpawnMultiple, so a second call creates another copy); level 2's
  `chr_create 1050` puts Muro (`muro_generic`, TCTF, unarmed) at flag 0, (159.60, −1, −39.90) facing 4.720 rad; a
  character created by `chr_create` is named by its script id ("1050"). Hypos (R-Hypo): a hypo gives 25 % of the
  maximum (ONGS NormalHypoStrength 0.25), the part that would pass the maximum rescaled by OverhealthHypoStrength 1,
  never above 2 × the maximum (MaxOverhealthFactor); one point heals, then a pause of the class's 6 ticks (ONCC
  0x064) below the maximum, one point a tick above it, and above the maximum health falls back one point per 11
  ticks [L, D]. As built in Task 26 [L]: damage takes 2.5 × itself (rounded) from the pending hypo and death clears
  it; a dying character other than the player drops its CHAR drop counts (clips, cells and hypos one by one, a shield,
  a cloak) and, unless NoAutoDrop, the shield, cloak and LSI it carries, at its pelvis height spread 1 unit round the
  body (a fixed spiral instead of the original's random deviation), and they fall; a death-locked or revived
  character drops on every death. Level 1 has 12 placements with drops (11 hypos, 3 clips, a shield, a cloak), level
  2 17 (10 hypos, 4 clips, 3 cells) [D].
- `chr_envanim` / `playback` interplay with the brain is in `cutscenes.md`.
- As built (milestone 5a Task 18, the ruling "Routes" replaces R-Move's 4-failure rule): a move point is skipped when
  the character has not come 2 units closer in 120 ticks (`unstick <character> <path> #<point>` in the log); a face or
  guard point stays "arrived" once its flag is within 4 units (the stop's slide does not send it back); creep and
  crouch first crouch in place (a crouch pressed while moving would roll) and move upright when the class has no crouch
  walk or run (strikers); looks, glances and scans are instant (no head aim). A path that runs through its instant
  points back to where it started in one tick ends with a warning. The stand-in fights the nearest hostile within 300
  units (the sparring brain's sight range, through walls), unless locked in or passive; a revived character
  (`chr_set_health`/`chr_full_health` on a dead one) starts its job again. Measured on flat floors (both sets):
  level 1's 23 `ai2_dopath` pairs and 40 job paths, level 2's 5 and 31 all run with no unstick; level 1's `WH_Thug_A`
  guard point at flag 19 is skipped as a missing object.
- As built (milestone 5a Task 19): `chr_animate` finds the TRAM among the character's class animations (with or
  without the `TRAM` tag, case ignored), else, as the engine finds any loaded TRAM, among the other classes' or the
  lone TRAMs of the level and level0 that the scripts name (loaded with the level: levels 3, 8 and 13 play 5, 11 and
  13 such calls, e.g. `KONOKOcycle_ride` in level0); every name levels 1–2 use exists on its character's class. The
  lock is frames + 1 ticks (the command's own tick counts), so `chr_animate 0 X 60` shows X for 60 ticks, repeating
  it, then Stand; −1 locks one play; no frames: no lock. A forced animation (hit reaction, throw) ends the lock; while
  it runs the brain's and the player's input are ignored. The waits see the main animation and both overlay tracks; the name
  table matches our enum names ignoring case and underscores plus `Reload_Rifle`/`Reload_Stream` (a dozen other engine
  names are spelled differently in our enums; none occurs in levels 1–2, whose 28 type names and `run_slide` all
  resolve). Level 1's `chr_wait_animation 0 …` also names `KONOKOcrouch_fw`, which the player's class lacks (that name
  never matches; another name of the call does). `chr_focus` moves only the camera (`LevelWorld.CameraStar`, back to
  the player when the star leaves the world); `ai2_takecontrol 1` zeroes the player's input.
- As built (milestone 5a Task 31, the level 1 playthrough): the training's lessons wait for moves that only Oni's own
  controls make, where the mouse always turned Konoko. Two rules make them playable with the remaster's free camera:
  **R-MouseTurn** — while `lock_keys` keeps the movement keys locked (the first lesson), mouse look turns her where she
  stands with the standing-turn animations (any turn of more than 2° plays one; she turns at the face rate, 15° a
  tick); **R-LessonControls** — while a script waits (`chr_wait_animtype`, `chr_wait_animation`, `chr_wait_animstate`)
  for one of the player's moves, her controls are the combat stance's: she faces the camera heading, so S with crouch
  is the back roll and A/D sidestep, as the lessons expect. Outside those waits and locks the free camera is unchanged.
  The scripted route `scripts/playthroughs/level1.txt` plays every lesson with the keys (turn, run, sprint, the timed
  track, jumps, crouch, crouch-run, roll, back roll, slide, flip, punch, kick, the combos, the hit-flash dummy, a throw,
  the pistol and the 18 glass targets with a reload, the rifle) and reaches level 2 in 38,801 ticks on both sets
  (4 skipped cutscenes). Its unstick set, 5b's first path-finding test set for levels 1–2, once each: level 1
  `Alarm_Bay4_Striker_1 Alarm_Bay4_Striker_1 #3`, `Alarm_Bay4_Striker_2 Alarm_Bay4_Striker_2 #1` and `#3` (the
  alarm run behind the skipped alarm cutscene); Task 18's 3-minute check also saw level 2's `partner_cop_1 partner_1
  #1`, `#2` and `partner_cop_2 partner_2 #2`, which the current 3-minute check no longer reaches (its AIs now fight
  and die first). A death caused between ticks or after the fight (a console line, a die script, the countdown's
  function) runs its die script on the next tick (Task 30; it was lost before).
- As built (milestone 5b-1): the playthrough is unchanged by perception (both sets reach level 2's opening at tick
  38,801 with the same skips and unsticks, no cheat). The ai-check (ai.md §2.4) uses the same step language with
  `wait aware CHARACTER KEYWORD` and `hold CHARACTER KEYWORD for TICKS`; it keeps guards standing on their job with
  `ai2_setmovementmode c stop` (perception, turns and pursuit errands still run; `ai2_idle` is a stub).

## Spec amendments (proposed)

1. **§2 and §3.3 "dum_* behaviour":** `dum_*` are not BSL functions but five `ninjabot` CHAR placements driven by
   ordinary commands (`ai2_dopath`, `ai2_setjobstate`, `ai2_makeignoreplayer`, `chr_death_lock`, `chr_set_health`,
   `ai2_passive`, `chr_invincible`). No dummy-specific code: implement those commands (R-Path, R-Death revive,
   R-StandIn) and the training works. The block dummy fights with the stand-in brain while Konoko is invincible.
2. **§3.3 add a minimal neutral interaction (R-Neutral).** Level 1 cannot be completed without NEUT 18's AfterTalk
   (`gotoconsole` activates console 9 that opens the warehouse). Add NEUT reading (layout §8.1) and the minimal
   behaviour; the rest (follow range, rewards polish) can wait for 5b.
3. **§3.3 add an `ai2_doalarm` stand-in (R-Alarm):** level 1's alarm cutscene and the warehouse opening are reached
   through AIs running to consoles 6 and 9.
4. **§3.3 "straight-line with wall sliding" needs a stuck rule and should consider room-graph path finding:** 37% of
   level 1's and 52% of level 2's path legs cross geometry (§14). Either (a) keep straight lines with R-Move's
   stuck-skip rule and accept enemies stalling at crates (level 1 stays completable: none of the blocked legs gates
   progress except the optional comguy alarm run), or (b) pull a simple A* over the AKEV BNV adjacency (AKVA/AKBA/
   AKAA, already in the level file) into 5a. Recommend (a) for 5a with the stuck rule, and record the measured
   failures as 5b's first test set.
5. **§3.3 stand-in fighting must target any hostile character, not only Konoko (R-StandIn, R-Teams):** level 1's
   demo fight (demo3 vs two ninjabots) and level 2's opening (`ai2_attack partner_cop_1 ambush_striker_1`) are
   AI-versus-AI. Teams must use Oni's numbers and friend-or-foe table, and be mutable (`chr_changeteam`, used 7
   times in level 1, including on the player).
6. **§3.3 "Deaths: bodies fade after a while as in the original" is wrong:** the shipped engine never fades bodies;
   they persist in a per-level corpse ring (19 dynamic slots in level 1). Amend to R-Death, and amend `combat.md`
   R-Death (its 7200/180 fade comes from unused variables). If a fade is wanted as a modern choice, say so
   explicitly.
7. **§3.3 add revive and death lock:** `chr_death_lock` + `chr_set_health` on a dead character is how the level 1
   dummies "regenerate".
8. **§3.3 Konoko's death:** the original does not fail the level directly; the player's die script `you_lose` waits
   480 ticks with a fade and then calls `lose`. The death screen should hang off `lose` so the scripted fade plays.
9. **§3.1 waits:** `chr_wait_*` are level-triggered, re-evaluated every tick, and must see overlay animation types
   (`Autopistol_Recoil`, reloads). BSL anim-type names need a name table with at least the `Reload_Rifle` alias.
10. **§3.3 Konoko control:** `lock_keys` masks buttons only (mouse look stays) and is additive; `input 0` blocks
    everything. Level 1's first lesson depends on look-while-locked.
11. **§3.3 legacy characters:** level 2's intro uses `chr_create 1050` (AISA setup, Muro) and script-id names; AE's
    level 2 intro also uses `chr_focus` and `ai2_takecontrol`. Add AISA reading and R-Create, R-Focus.
12. **`characters.md`:** the Spawned flag (0x20) is run-time state, ignore it; the CHAR patrol field is a PatrolId.
