# Enemy AI (perception, awareness, jobs, combat, navigation)

Survey for milestone 5b (real enemy AI). It extends `scripted-characters.md` (CHAR fields, PATR/FLAG/NEUT/AISA, the
5a path follower and stand-in brain) and does not repeat it. Byte layouts of CHAR/ONCC are in `characters.md`, the
gun-aiming model of the 4b sparring brain in `weapons.md` §6.2 / R-AIWeapon, blocking and hit reactions in
`combat.md`, BNV/AKVA basics in `collision.md` §3, consoles and their event lists in `level-objects.md` §3.

Evidence tags: **[W]** oni2.net wiki (OBD:AKVA, XML:ONCC), **[D]** measured on the data (OniSplit XML of level0 and
of the CHAR objects of levels 1–4 of both sets; OniSplit ONCC exports of vanilla levels 2–4; our own Python decoding
of AKEV/AKVA and the pathfinding grids in the `.raw` of levels 1–4 of both sets; the BSL text), **[B]** BSL usage,
**[L]** behaviour read from the original engine (described in our own words), **[R-…]** a rule we define. Units: 1
unit ≈ 10 cm, 1 tick = 1/60 s, angles in degrees unless stated.

**AE = vanilla for everything on this page [D]:** all 19 CMBT and 45 MELE profiles (level0 XML byte-identical), the
AI blocks of every ONCC used in levels 1–4 (22 classes compared), the CHAR objects of levels 1–4 (identical
distributions), the impact-effect, weapon and door AI-sound fields, the difficulty table (ONGS), and the AKVA arrays
and every pathfinding grid of levels 1–4.

## 1. Where the AI's parameters live

| Data | Where | What the AI takes from it |
|---|---|---|
| ONCC AI block (0x128–0x433) | per class | behaviour flags, turn speed, dodge timing, aim prediction, 13 shooting skills, body/contact timers, gun pickup chances, default CMBT and MELE ids, 10 vocalisations, **vision cone**, **memory timers**, **hearing acuity** |
| CHAR (OBJC) | per placement | job and patrol path, CMBT/MELE/NEUT ids, alert levels (initial, minimum, job start, investigate), alarm-group bitmask, pursuit modes, lost-contact behaviour, flags NonCombatant / Omniscient / Boss / UpgradeDifficulty, 8 event scripts |
| CMBT (`BINACJBOCombat`, level0) | by CHAR combat id | 5 range bands → behaviour, short/medium range, when to switch to melee, what to do without a gun, pursuit distance, 4 panic timers, alarm settings |
| MELE (`BINACJBOMelee Profile`, level0) | by CHAR melee id | notice / dodge / block chances, technique weight modifiers, dazed time, technique lists (attacks, evades, maneuvers) |
| ONWC AI firing modes | per weapon | gun AI sound radius, shooting distance band, fire spread, prediction speed (weapons.md §1) |
| Impact effects (`BINAEINOimpact_effects`, level0) | per impact × material | per-entry "AI can hear" flag, AI sound type and radius |
| DOOR class | per door class | AI sound type/radius, which sounds pass a **closed** door, muffling |
| ONGS | level0 | difficulty factors for notice, block, dodge, weapon accuracy, enemy and player health |
| AKEV: AKVA (BNVs), AKBA (sides), AKAA (ghost-quad adjacency), raw grids | per level | navigation graph and per-room grids |

How a placement gets its profiles [L]: the CHAR's combat id and melee id are looked up by id among the level0
profiles. **Id 0 is a real profile**, not "default": CMBT 0 is `Stand_and_Fire`, MELE 0 `Security_Guard`. Melee
id −1 = no melee profile (the AI cannot block or fight hand to hand with techniques). A missing combat id falls
back to built-in defaults (short 40, medium 200, hold-and-fire everywhere, melee at short range, no gun → melee,
pursuit 200, panic hurt 1200 / gunfire 900 / melee 600 / sight 600, alarm 300 / 80 / 0 / 30 / 360) [L; corrected in
5b-1: the melee switch is "at short range", not "if punched"]. The ONCC's own default ids are only what the editor fills into a new placement, plus: when the
placement's melee id equals its class's default and the class is swapped (RandomCostume / UpgradeDifficulty), the
new class's default melee profile is used.

### 1.1 Who is placed in levels 1–4 [D] (non-player placements; AE = vanilla)

| | L1 (57) | L2 (38) | L3 (64) | L4 (49) |
|---|---|---|---|---|
| Syndicate armed / unarmed | 5 / 30 | 14 / 18 | 16 / 28 | 17 / 15 |
| other teams | Konoko 8, Switzerland 6, Neutral 5, TCTF 3 | Neutral 3, Konoko 2, SynAccessory 1 | Neutral 12, Switzerland 5, TCTF 3 | Neutral 15, Konoko 1, Switzerland 1 |
| main classes | thug_wh_1–5 (21), striker_easy_1–3 (14), ninjabot 7, TCTF_lite_1 6 | striker_easy_1–3 (16), thug_mfg_1–5 (12) | striker_easy (30), striker_med (6), comguy (6), TCTF_lite 6, mad_bomber 3, barabus | striker_easy (13), striker_med (9), striker_hard 3, thug_air 5, comguy 5, mad_bomber 2 |
| CMBT ids | 0 ×50, 6 ×4, 3 ×2, 14 ×1 | 0 ×25, 6 ×6, 5 ×2, 2, 14, −1 ×3 | 0 ×51, 6 ×8, 2 ×4, 9 | 0 ×26, 2 ×15, 6 ×4, 4, 14, −1 ×2 |
| MELE ids | 39 ×18, 2 ×14, 1 ×6, 35 ×5, 0 ×4, 18 ×3, 4, 22, −1 ×5 | 2 ×16, 3 ×11, 4 ×3, 1 ×2, 36, 0, −1 ×4 | 2 ×30, 0 ×9, 1, 4, 5 ×6 each, 17 ×3, 39 ×3, 23 | 2 ×13, 0 ×10, 5 ×9, 4, 3 ×5 each, 6, 17, … |
| alert (initial, min, job, investigate) most common | Low/Low/Low/Medium ×30, Lull/Lull/Low/Medium ×13, Low/Lull/Low/Medium ×10 | Low/Low/Low/Medium ×23 | Low/Low/Low/Medium ×44 | Low/Low/Low/Medium ×34 |
| pursuit (strong-unseen, weak-unseen, strong-seen, weak-seen, lost) | Look/Forget/Look/Look/Return ×57 | same ×21, Hunt/Look/Hunt/Look/Return ×12, … | same ×64 | same ×26, Move/Forget/Hunt/Look/Return ×11, … |
| alarm groups ≠ 0 | 2 (group 4) | 4 (groups 1, 2, 13, 14) | 0 | 0 |
| CHAR combat / alarm / out-of-ammo / no-path scripts | none | none | none | none |
| NonCombatant / Omniscient | 3 / 0 | 4 / 0 | 12 / 0 | 12 / 0 |

Most enemies of levels 1–4 are **unarmed thugs and strikers on CMBT 0** (`Stand_and_Fire`: hold and fire at every
range, melee only if punched, no gun → melee): an unarmed one therefore fights hand to hand with its MELE profile,
an armed one stands and shoots. The CHAR event scripts for combat/alarm/out-of-ammo/no-path are never set in levels
1–4, so they can stay unimplemented hooks.

### 1.2 Class AI values (levels 1–4 classes) [D]

Every class compared (thug_wh_1–5, thug_mfg_1, thug_air_1, striker_easy_1–3, striker_med_1, striker_hard_1,
comguy_1–3, TCTF_lite_1, ninjabot, CopfemA1, mad_bomber, barabus, generic_male_2, konoko_generic) has the **same**
vision distances and memory/alert timers except where noted, and hearing acuity 1:

| Field (OniSplit name) | Value | Meaning [L] |
|---|---|---|
| CentralDistance | 475 (TCTF_lite_1 and every `generic_male_*` / `generic_female_*` civilian: 250) | full sight range straight ahead |
| PeripheralDistance | 150 | full peripheral range |
| VerticalRange (cos) | 0.766 (cos 40°) | beyond 20 units, a target whose elevation over the view axis has a sine above it is unseen: the stored cosine is compared with a sine [L], so the limit is ±50° (measured in 5b-1) |
| CentralRange / CentralMax (cos) | 35° / 55° (TCTF, civ: 55° / 75°) | central range is full within 35° of the view axis and shrinks to 0 at 55° (linear in the cosine) |
| PeripheralRange / PeripheralMax (cos) | 80° / 115° | peripheral range is full within 80° and shrinks to 0 at 115° (it reaches **behind the shoulder**) |
| HostileThreatDefinite/Strong/WeakTimer | 180 / 900 / 3600 | a contact decays definite → strong → weak → forgotten after these ticks without refresh |
| FriendlyThreatDefinite/Strong/WeakTimer | 3600 / 18000 / 36000 | (OniSplit's names are misleading) alert decays high → medium → low → lull after these ticks |
| EarshotRadius | 1 | hearing acuity: multiplies every sound's radius |
| DeadMakeSureDelay / InvestigateBodyDelay / LostContactDelay | 90 / 240 / 180 | combat timers (§5) |
| GoForGunChance / RunPickupChance | 30/40 thugs & easy strikers; 40/40 med; 50/35 hard & comguy; 45/40 TCTF | chance (rolled once per combat) to go for a gun when unarmed/empty; to grab a gun while running past |
| DazedMin/Max (class) | 96/138 strikers, 132/168 thugs, 84/108 comguys and TCTF… | how long a knocked-down AI lies dazed; the MELE profile's dazed frames (60–100 mostly) are read but never used — the original's daze timer reads the class's (measured 5b-3 Task 6 [L]; the class header's comment says the profile overrides them, the code does not) |
| Flags | thugs/strikers EnableMeleeFireDodge + RunAwayDodge; comguys, mad_bomber ShootDodge | how it dodges fire (§5.3) |

The view axis is the aim direction when the character is aiming, else its body facing [L]. Head/eye position is
the looker's eye; the target counts as seen if a ray from the eye reaches its **pelvis, head or feet** [L].

### 1.3 Class swaps: random costumes and Hard's upgrades [D, L, ours where marked]

Two CHAR flags let a placement be created as another class than the one it names (characters.md "ONCV"):

- **Variants [D].** Every ONCC links a variant (0x434); classes of one variant are its *costumes*. Each ONCV names
  itself (0x0C, OniSplit `CharacterClass`) and, for 12 variants, an *upgrade* variant (0x2C, OniSplit
  `CharacterClassHard`; matched by that name, case ignored): striker/ninja/red/elite/tanker easy → med → hard,
  TCTF_Lite → TCTF_Swat, BlackOps_Lite → BlackOps_Swat. One step only (easy → med on Hard, never easy → hard).
- **UpgradeDifficulty (0x800) [L, D].** On **Hard only**, the placement's class is replaced by a class of its
  variant's upgrade. Every doc that names it agrees on Hard only (characters.md "variant name used on Hard", §4.5's
  table); OniSplit's field name says the same. A variant without an upgrade, or whose upgrade has no class in the
  level (below), keeps the placed class.
- **RandomCostume (0x2) [L; the difficulty and Easy/Normal's form are ours].** The placement's class is replaced by a
  random class of its own variant (the upgraded one on Hard when both flags are set). Whether this happens on every
  difficulty or only on Hard is not settled: §7's old R-Profiles line read "(hard only)" for both flags,
  characters.md and scripted-characters.md say nothing of difficulty, and the data cannot tell (a costume flag is
  meaningful on any difficulty). **Ours:** on **Hard** the drawn class is used whole, as the original most likely did.
  On **Easy and Normal** a costume is **looks only**: the character takes the drawn class's body, animations, aiming
  screens, impacts and particles (and the hit spheres that come with its meshes, unavoidable), and keeps the placed
  class's health, combat numbers, movement, weapon skills and body materials, AI block and death rules. Why: the
  costumes of a variant are not all equal (below: striker_hard_1 has 45 health against 70; AE's Cop_generic 75 against
  45; hit spheres differ by up to a unit), so whole classes on Normal would rebalance the fights testers are meant to
  play, and nobody approved that; looks alone keep Normal as placed (coordinator's ruling, 2026-11-08).
- **Which classes [D; inferred].** We draw among the classes loaded with the level: the level file's and level0's.
  This is **inferred**, not read: those two files are all the engine has loaded while a level runs (the data's own
  packing of costume and upgrade classes into vanilla's level files points the same way), and no source says the
  original looked further. So the data set matters: **vanilla's level files carry only the classes their designers
  packed** (vanilla level 1 has striker_easy_1–3 but no striker_med, so its six UpgradeDifficulty strikers stay easy on
  Hard, and vanilla level 1 on Hard differs from Normal only by the ×1.25 enemy health; level 10 has no red_hard), while
  **AE keeps every class in level0**, so every upgrade and every costume is available everywhere. AE's level0 also makes
  `Cop_generic` (variant tctf_lite) a costume of TCTF_lite_1 in levels 11 and 14, which vanilla never could. If the
  original resolved upgrades from all the game's classes instead, vanilla Hard here is weaker than the original's in
  level 1, the first level testers play.
- **The draw.** One class, evenly, among the variant's classes (ours: in file order, level file first, from the
  world's own seeded stream for class draws, saved with the world). The stream's seed mixes the level number with the
  **game's costume seed** (the user's ruling, 2026-11-12: costumes vary with each new game). New Game draws a nonzero seed
  and keeps it in the save slot (saves.md §3.1, `costumeSeed`), so within one game every start of a level draws alike
  (Chapter Select, a level started again), and a restore reads the stream itself from the snapshot, so it keeps the costumes
  drawn and the draws to come. Development runs and checks (`--level`, levels, fights, saves and walk checks, and the New Game
  of an unattended run, such as the menu and play-through checks) use the fixed seed 0, which draws exactly as before the game
  seed existed; `--costume-seed=N` gives another for a run (`LevelWorldOptions.CostumeSeed`). A `--level` run with
  `--slot=K` is that slot's story game and uses its seed. The same stream draws **Hard's upgrades**, so on Hard which
  upgraded class a placement becomes also varies per game, within the classes listed above (by design; the Hard sweep
  ran on seed 0 only). A placement created again (CanSpawnMultiple, `force`) draws again
  (inferred: the class is chosen when the character is made). An upgrade without RandomCostume still draws among the
  upgrade's classes (the data links variants, not classes, so there is no single "upgraded class"; inferred).
- **Melee profile [L].** When the placement's melee id is its placed class's default (ONCC default MELE id), the new
  class's default is used instead (§1); otherwise the placement's id stays. Combat ids never change. (An Easy/Normal
  costume keeps the placed class's AI block, so its melee id never changes.)

Counts [D] (each set, all levels; the same in both): 187 RandomCostume and 114 UpgradeDifficulty placements, 32 with both; no player
placement has either. Costume classes differ in looks, impacts, particles and **hit spheres** (bone-sphere radii per
mesh: striker_easy_2 part 8 r 2.3 against 3.0, striker_med_3 part 11 r 1.4 against 2.7, comguy/copmale/generic_* by
0.1–0.3), and in health in two variants: `striker_hard_1` 45 against 70 for striker_hard_2/3 (RandomCostume
striker_hard placements in vanilla L6, L8 ×11, L10, L12), and AE's `Cop_generic` above. An upgrade changes health
(striker easy 40 → med 55 → hard 45/70; elite 80 → 100), the class's default melee profile (striker 2 → 5 → 6, elite 14 →
20), dazed frames, dodge weight, inaccuracy multipliers and gun chances.

Placements an upgrade changes on Hard [D] (AE; vanilla where it differs): L1 6 (vanilla 0), L2 5, L3 6, L4 6, L6 20
(strikers easy/med, tankers easy/med), L8 12, L9 13, L10 18 (vanilla 14: no red_hard in its file), L11 3 (TCTF_lite →
TCTF_swat; a flagged security guard has no upgrade), L12 11, L13 3, L19 7 (strikers, elites med → hard); none in 14 and 18.

Hard before/after (fight sweep, save point 0 unless said; health and hits on her within noise, nothing unfinishable):
levels 3, 6, 9, 11, 14, 18, 19 all save points (2026-11-08, hard-report); levels 1, 2, 4, 8, 10, 12, 13 save point 0
(the review's runs: AE 8 ran about 50 s longer with 34 more hits on her, the largest shift; the other save points of
these levels are unchecked).

## 2. Perception

### 2.1 Vision [L]

- Who looks: every living, non-passive, non-blind AI. Each looks about **once a second** (a 59-tick cycle, AIs
  staggered by index); faster while startled and not yet fighting (every 4 ticks), pursuing (15), or glancing (15).
  After turning its head towards a sound it does not look again until the head has turned (or the glance time
  runs out). Characters that have gone inactive (off screen 90 ticks, in a casual state) only check the player.
- Who is seen: every character that is not ignored. The player is always considered (unless `ai2_makeignoreplayer`
  / the global ignore flag); other characters only if hostility is possible either way. An ignored player is not felt either:
  her hits and shots post no contact (playtest 4: the level 1 hit-flash dummy fought back). A cloaked character is
  unseen once it has been invisible for 90 ticks (built, R-Cloak in hud.md §8: `Fighter.Unseen`, `AiSystem.Look`).
- Cone test (new contact): farther than the central distance, or (beyond 20 units) more than 50° above or below the
  view axis's horizontal plane → unseen (the original compares the sine of the elevation with the stored cos 40°, so
  the effective limit is 50°; measured in 5b-1). Otherwise with angle θ from the view axis:
  θ ≤ 35°: centrally seen out to 475; 35–55°: central distance shrinks to 0 (linearly in cos θ), peripheral 150 still applies;
  55–80°: peripheral only, out to 150; 80–115°: peripheral distance shrinks to 0 (linearly in cos θ); > 115°: unseen. Central
  → **definite** contact ("sight"); peripheral → **weak** contact ("glimpse").
- Already-definite target: kept as definite anywhere within 115° and 475 units, so once spotted you stay spotted
  in the side view until you break line of sight.
- Line of sight ignores glass and other transparent quads, invisible quads and broken glass: **AIs see through
  glass** (and, because the test excludes characters, through other characters). Level 1's force fields are
  invisible quads, so AIs see through them too (measured in 5b-1, collision.md §4.3; the "jello" bit 0x20 is the
  camera's runtime see-through mark, on no quad of the data). Shooting LOS is a separate test that treats breakable
  glass as shoot-through.
- Not modelled by the original: lighting/darkness, the player's crouch or stance (crouching only lowers the target
  points), movement speed for sight, distance-based detection meters. Stealth in Oni is cone geometry + hearing.

As built (5b-1, `AiVision`): the eye and the target points are estimated from the controller's capsule instead of
posed bones (no posing in perception): the eye is 2 units under the capsule top (striker_easy_1 standing idle: capsule
top 20.66, eye 18.66, its head bone 17.74, both sets), the target points are the feet + 2, the pelvis (capsule top /
1.85) and the eye height, so crouching lowers all three. Each point is classified by the cone and the best one with a
clear sight ray counts (the original classifies one point at the target's height and then tries pelvis, head and feet
for the ray). The view axis is the aim direction (yaw and pitch from the weapon hand) while a drawn weapon aims, else
the facing. Looks are staggered by index × 13 over the period (59, or 4 / 15 / 15) [L].

### 2.2 Hearing [L, D]

A sound event has a type, a position, a radius ("volume": the distance at which acuity 1 hears it) and up to two
characters (the cause and the victim). A non-passive, non-deaf AI hears it if within radius × acuity **and** either
there is a clear line from the sound to its eye or a **path through the room graph** from the sound to it no longer
than that radius. The clear line is the sight test (the quads that stop AI vision: glass and invisible quads let it
pass) plus the bounding spheres of physics objects; the path runs from the sound to the hearer's eye, starting from the
hearer's current room, and may be at most radius × acuity long [L]. Through a **closed** door the path is allowed only for the sound types the door class allows and
is lengthened by its muffling: every door class of levels 1–4 lets **only gunfire** through, at double path length
(attenuation 0.5) [D]. A melee/gunshot sound within 40 units of the hearer makes the contact definite (you can be
"heard" while cloaked if you fight next to someone), else strong.

| Source | Type | Radius [D] |
|---|---|---|
| Footsteps (impact effects, by floor material Default / Carpet / Loose ground) | walk: unimportant 25/20/20; shuffle 20/15/15; run: unimportant 80/40/60; **sprint: interesting** 100/50/70 | |
| Crouch moves (the crouch-forward/back/left/right animations: rolls and Konoko's run slide) and slides (half-way through each; not the crouch walk) | unimportant | 60 |
| Taunt animation | interesting | 150 |
| Landing from a fall (Fall impact) | interesting | 150 |
| Melee hit on a character (Melee impact) | melee | 150 (× 1, 1.5, 2 for light/medium/heavy hits) |
| Throw | melee | 150 |
| Gunfire (ONWC AI sound radius, primary) | gunshot | w1, w2, w3, w5, w7 300; w4, w6 150; w8 60; w9 200; w10 800; w11, w12 400 (w11 secondary 800) |
| Bullet / energy / grenade impacts | danger | 60 / 80 / 150; w3 impacts gunfire 150 |
| Hit by a gun | gunshot "shout" from the victim | 120 (warns its friends) |
| Doors (when one starts opening and when it starts closing) | none (only door class `sbdoor04swing` is interesting 100) | |
| Script `ai2_debug_makesound` | any | given |

Unimportant sounds are mostly ignored, but **6 within 240 ticks** from the same character become one interesting
sound (both numbers are BSL variables). So walking near an enemy is safe, running behind one draws a glance,
sprinting or fighting nearby draws an investigation, gunfire draws the room. **Our R-SoundEvents records the audio
radius of played sounds; the AI must instead use this separate AI-noise channel** (most footstep AI entries have no
audio at all, and audible sounds like doors make no AI noise).

As built (5b-1): `AiNoiseChannel` (`LevelWorld.Noise`) collects the noises of a tick in the order they are made and
hands them to perception in the next tick's Perception phase (after input, before the brains think). Footsteps and
landings come from the footstep path's impact-effect AI entries (`ImpactData.AiSounds`), particle impacts from their
impact entry (cause: the damage owner), doors from the class's AI sound; gunfire (the firing mode's radius, from head
height), throws, the half-way noises, melee hits and blocks (150 × 1 / 1.5 / 2 by the part's damage: < 10, ≥ 10,
≥ 15) and the shout of an AI hurt by gunfire (not the player, not a passive AI) are made in the CharacterEvents phase.

Hearing as built (5b-2, `AiHearing`, `AiSystem`, `NavSoundField`) [L]: a noise reaches an AI when the straight
distance from the noise to its feet is at most radius × acuity and either the sight line from the noise (2 units above
it, ours: most noises lie on the floor) to its eye is clear (`CastSight`: walls and closed door pieces stop it, glass
does not) or the room-graph path from the noise to its eye, from the AI's located room, is at most that long. A closed
door on a connection passes only the types its class lets through and multiplies the path beyond its connection's
midpoint by its distance factor (2 for every class of levels 1–4, gunshots only); open doors, frames without a door
and doors on no connection change nothing; walls block (a fight behind a solid wall is heard only around it within the
radius). One bounded search per noise (limit: its radius × the largest acuity of the level's AIs), made when the first
AI within its straight reach asks, answers every hearer of that tick. With a clear line the reach is the straight
distance to the feet, else the path length (the original's two branches [L]).

Hearing as built in 5b-1 (`AiHearing`'s interim rule, kept for levels without navigation): a noise reaches an AI when the straight
distance from the noise to its feet, times the distance factor (1 / (1 − muffle), 2 for every door class of levels 1–4)
of every closed door (shut, or moving while it still blocks) that the segment from the noise to the AI's eye crosses,
is at most radius × acuity; a crossed closed door that does not let the type through stops it; walls do not block. As
in the original [L], a heard noise posts up to two contacts: on the cause at the cause's place (definite for a melee or
gunshot noise within 40 units of the eye, else strong; anonymous at the noise without a cause) and a strong one on the
second character (the victim of a hit, a throw or a shot, the shouting victim) at its place; never on the hearer
itself or on a dead character. The 6-in-240 promotion counts, per hearer and cause, a run of unimportant noises each
within 240 ticks of the previous; the sixth is interesting (the original counts the gaps, one noise later, and any
other contact on the cause restarts the run [L]). As in the original [L] (the user's choice: original
behaviour), every heard unimportant noise about a hostile is a strong contact: at lull alert it changes nothing, at
low alert or above it draws a 30-tick glance (the brain, §2.3).

### 2.3 Knowledge and awareness [L]

Each AI keeps a list of **contacts** (one per character, plus anonymous sound positions), sorted by priority:
forced target > hostile that threatens us > hostile that does not > friendly; then by strength (definite >
strong > weak), then by who hurt us. Strength decays on the class memory timers (180 / 900 / 3600 ticks) unless the
AI is Omniscient; a dead character's contact becomes "dead". Being hit adds a definite (melee) or strong (gun)
contact on the attacker.

**Alert level** (lull < low < medium < high < combat) is raised by the contact type: unimportant sound → lull,
interesting → low, danger or melee sound → medium, gunshot → high, glimpse → low, sight → combat, being hit →
combat, alarm → high. It decays one step after 3600 / 18000 / 36000 ticks (high→medium, medium→low, low→lull),
never below the CHAR's minimum. Movement follows it when the movement mode is "by alert level": lull and low walk
without aiming, medium runs without aiming, high and combat run.

What an idle/patrolling AI does with a new contact about a **hostile** character:
1. If it is on a path point with IgnorePlayer lock-in: nothing. (As built: also idle after a path that ended with the
   flag set; **assumed** from the data, `scripted-characters.md` §6.1 "Lock-in after the path".)
2. Raise alert as above; going to high or combat from a low state may play a **startle** animation (forward / left
   / back / right by where the contact is; not for classes with the no-startle flag, not on a forced attack, not
   if it has seen this character before, not if first alerted more than 60 ticks earlier) and the startle line.
   Rising alert without startle says the alert line 60–90 ticks later unless it got fully alerted first.
3. At lull it does not investigate. A definite sight goes straight to **combat**.
4. Otherwise it enters **pursuit**: if alert ≥ medium and the contact is within the CMBT pursuit distance by path,
   it goes to the contact's last known position at once; else it first **glances** towards it (30 ticks for an
   unimportant sound, 60 interesting, 90 danger, 120 melee/gunshot, 180 glimpse, 300 alarm, 600 hit; below medium
   alert a "lazy" glance, meant to make no new sight checks until the head has turned, though its code still looked on
   the usual schedule meanwhile [L]), and then goes there only if alert ≥ the CHAR's investigate level
   (Medium for almost everyone), else **forgets and returns to its job**.

As built (5b-1, `AiKnowledge`, `AiAlert`): contacts decay on the AI's clock and are checked every tick (the original
checks every 60 ticks of game time, so its decays land up to 59 ticks later [L]); there is one anonymous contact for
sounds without a cause, as in the original [L]; forgotten and dead contacts stay in the list. The alert decays only on
ticks the AI spends on its job (idle or patrolling, not locked in a path), as the original's decay runs only in those
states [L]; a raise to the same level restarts it; combat becomes high when the fight ends; `ai2_setalert` may set any
level, even below the CHAR minimum [L] (the decay then stays where it is).

As built (5b-1, `AiBrain`, `AiSystem`): the Perception phase runs each living, non-passive AI in creation order: its
clock and decays, the previous tick's hits and shots that hurt it (not by a friend), the previous tick's noises it
hears (about characters hostile either way, the player unless ignored; noises without a cause only when danger, melee
or gunshot; a run of six unimportant ones from one cause each within 240 ticks becomes interesting), and its look on
the schedule of §2.1 (every 5 ticks in combat). Only knowledge about its most important contact moves the state
machine. Glances and looks turn the body (no separate head, §9). The pursuit's checks (5b-2, `AiBrain.PathDistance`,
route lengths over the room graph with the AI's own door rules [L]; straight lines on a level without navigation):
before the glance and after it from where the AI stands to the contact, pursuing only if a route shorter than the
pursuit distance exists (no route, e.g. behind a locked door: a glance and back to the job); after the look-around and
for new knowledge during a glance or pursuit from where it stands back to where it left its job, pursuing if that route
is shorter **or there is no route back** [L]. A pursuit distance of 0 and a forced target still always pursue; such a
pursuit with no route ends where the AI stands (a path error, ruling "Path errors"), as does a second noise about the
glanced-at contact (new knowledge: measured from the job, so it pursues) when the contact cannot be reached. New knowledge while glancing or pursuing
follows the original [L]: the AI looks at its most important contact; if that is still the one it pursues, or a
different hostile that now becomes its target, it goes to the contact's last known position at once, also in the
middle of its first glance, provided its alert is at least its investigate level and it stands within the pursuit
distance of where it left its job (a pursuit distance of 0: always). So a guard on its job that glances at a shot from
beyond the pursuit distance goes there on the next shot, while a guard that has already followed the trail beyond the
pursuit distance from its job stays where it is. One deviation, our fix of an obvious flaw: the original ran this on
any new knowledge, so a sound from a minor contact sent the AI again after its target; here only knowledge about the
most important contact counts. The lazy glance does not look until the body has turned to the glance direction
(measured when the glance starts): that is the original's stated intent, while its code still looked on the usual
schedule [L]; fixed. Wait, Move and Hunt stand still. A dead contact is walked to and
looked at for InvestigateBodyDelay, then the AI returns to its job (the original went back to the body again and again
[L]: fixed). Characters without a CHAR placement get the original's defaults [L]: alert lull / lull / low / medium,
pursuit Move / Forget / Hunt / Look, ReturnToJob, the built-in combat profile. Non-combatants neither fight nor pursue
(their panic: §3). Measured on box worlds with level 1's real classes (both sets): Konoko walking up to 30 units
behind a guard is never heard (the walk's 25); walking to 20 units behind it, a lull guard hears 4 footsteps and does
nothing, a low guard glances at the first and fights 18 ticks later; sprinting up behind a low guard draws a glance
(sprint footsteps: interesting, 100) and combat 9 ticks later; a shot investigated 150 units away is reached after 207
ticks and forgotten 4,500 ticks later (strong 900 + weak 3,600; the decay pauses on the way). With navigation (5b-2,
two rooms and a door): a shot behind the locked door draws a 120-tick glance and the job; with the door closed but
unlocked the guard 40 units behind it runs to it, the door opens 103 ticks after the shot and the guard comes through
and fights her 17 ticks later.

A friendly or neutral contact only draws a lazy glance. Non-hostile characters become hostile if they hurt the AI
by more than half its health, or hurt it while no threat is near (hostility wears off after 900 ticks), or if the
AI sees them attack a friend who considers it hostile.

**Pursuit** (after reaching the spot or by mode): the CHAR's four pursuit modes pick the behaviour by contact strength
(strong / weak) and whether the AI is at least medium alert ("seen" columns): Forget (return to job), GoTo (path to
the last known position, stop within 12 units, scanning ±70° on arrival), **Look** (stand and scan directions for
100–200 ticks, ±45°), Glance (look towards it, ±45° sweeps), and **Wait, Move, Hunt: stand still** (unimplemented
in the shipped engine). On arriving it looks around for 600 ticks. When the contact is forgotten: Lost =
ReturnToJob (all of levels 1, 3, most of 2 and 4), KeepLooking (1 in level 2), or FindAlarm (run to an alarm console
if it ever saw the enemy for certain). The pursue line is said 120 ticks in and every 720–900 ticks. A dead contact:
walk to the body, look for InvestigateBodyDelay (240), return to the job.

**Knowledge sharing** [L]: there is no direct radio/telepathy. Information spreads only through sounds (fights,
gunfire, the 120-unit "I'm shot" shout, which names the shooter), alarms (§4.4), and the hostility-towards-a-friend
rule. An AI that hears a combat sound about a character it cannot see gets a strong contact at that character's
position, so a fight draws everyone within earshot.

### 2.4 As built: the whole of 5b-1 [L, D]

(5b-4: the ai-check gains gun stages: level 1 `gunman`, `charger`, level 2 `charge`, level 3 from save point 2 `crossfire`, `dodge`, with the playthrough's `wait gun CHARACTER
KEYWORD` and `hold CHARACTER friendlyfire none for TICKS`, and `alarm` as an awareness keyword; each gunman leaving the world
prints `gunstat <name> pulls P shots S hits H damage D dodges D alarms A mode M`, and any AI shot that hurts a friend
`friendlyfire <shooter> <victim>`.)

- **Order.** `LevelPhase.Perception` runs after the input filters (`InputLock`, `ai2_takecontrol`) and before the
  brains think: the noise channel hands over the noises made since the previous Perception phase, then `AiSystem` runs
  each AI as §2.3 says. A noise, hit or shot of tick T is perceived on tick T+1.
- **Sight.** Sight rays use their own triangle set (`ICollisionWorld.CastSight`, Godot physics layer 8): every quad but
  Ghost, StairsUp, StairsDown, Transparent and Invisible ones (collision.md), so glass, broken glass and level 1's
  invisible force-field barriers never block sight, closed door pieces do, characters never do. The eye is the feet +
  the capsule's top − 2 (striker_easy_1 idle: 18.66; its head bone 17.74); the target points are the feet + 2, the
  pelvis and the top − 2, so crouching lowers them. The view axis is the aim while aiming, else the facing.
- **Hearing** (5b-1; since 5b-2 only on levels without navigation): straight distance to the feet, closed doors on
  the segment to the eye per their class (§2.2); 5b-2 hears by a clear line or the room-graph path (§2.2).
- **Glances and looks turn the body** (no head aim, §9); `ai2_lookatchar` (and `ai2_lookatme`) too, but only where its job
  path stands still: the original sets only the aiming mode [L], so a walking path goes on (level 10's `p1` spawns its
  pair behind doors 1 and 2 with `ai2_lookatme` and locks those doors 120 ticks later; standing to look kept them in).
- **Passivity freezes** (`ai2_passive`, `ai2_allpassive`, a cutscene's AI passivity): no perception, the AI's clock and
  every timer counting on it stop, it stands; on release it goes on where it was.
- **Callouts:** §9 and sound.md §10.4.
- **Determinism.** Each AI's random numbers come from its own seeded generator (level number and placement id); every
  timer counts ticks of the AI's clock; `LevelWorld.StateHash()` covers the AI state. Measured (both sets): levels 1
  (save point 5) and 2 with scripts and every placement spawned, 3,000 ticks twice: equal hashes every tick; a retry
  while AIs fight, pursue and glance equals a fresh load at that save point for 600 ticks, every AI back at its
  placement's alert on its job knowing nothing.
- **Cost.** Level 2's 38 AIs on a flat box world around a running, shooting Konoko: the Perception phase takes a
  median 0.2 ms per tick (worst about 1.4 ms) on an M1 Max; levels 1–4 in Play stay at the display's 120 FPS.
- **The ai-check** (`scripts/ai-check.sh`, both sets): in level 1, walking up to 32 units behind a standing guard is
  never noticed; sprinting up behind one draws a glance and a fight; fists 128 units away behind locked door 16 are not
  heard (with the door open the guard comes at the first punch), a pistol shot there is, the guard pursues, cannot
  pass the door and is back on its job about 4,700 ticks later; console 6 runs the level's alarm cutscene. In level 2,
  fists behind closed door 2 are not heard and a shot is; group 1's ambusher ignores the alarm while locked into its
  path; the level's own `backup_2` alerts `backup_thug_2`. Amended in 5b-2 (Task 7): the shot behind locked door 16
  (level 1) or 2 (level 2) draws a glance and the guard is back on its job 120 ticks later (no route through the door);
  unlocked but still closed, a second shot sends it to the door, the door opens as it comes and it fights Konoko. In
  level 2 the guard is now `tech_thug_1` west of door 2 (CMBT 0, pursuit distance 200) and `nookleft_thug_1` the dummy:
  its CMBT 6 has pursuit distance 0, so it always pursues and behind the locked door ends in a path error.

## 3. Jobs and states [L]

States: idle, guard (unimplemented in the shipped engine), patrol, team battle (unimplemented), combat, pursuit,
alarm, neutral, panic. The CHAR job is idle or patrol (levels 1–4 use only those) — `scripted-characters.md` §6.
Casual states (idle, patrol, neutral) use the knowledge rules of §2.3; combat, pursuit, alarm and panic have their
own. When combat/pursuit/alarm/panic end the AI **returns to its job** (path resumes, ReturnToNearest as in 5a) and
its alert starts decaying from where it is.

- **Panic** (non-combatants, CMBT panic timers 1200/900/600/600 ticks for hurt/gunfire/melee/sight; 600 each for
  the Non-Combatant profile): the panic stance (kneel and cower, whimper lines every 1500–2000 ticks), turns away
  from the enemy, no blocking; ends after the timer and returns to the job. There is **no surrender** in Oni.
  As built (5b-1, `AiBrain`): a non-combatant does not raise its alert; a hurt, or a melee or gunshot noise or a central
  sight of a hostile within its NEUT enemy range (100 without one), starts or extends the panic by the profile's timer
  for that cause plus up to half of it again [L]; it ends 180 ticks after its cause is forgotten or leaves the world [L].
  The body turns away from the cause with the panic varient (its panic idles: civilians, thugs and Konoko have them,
  strikers do not, and then it crouches); the cower line comes 45 ticks in, then every 1500–2000 [L]. Kneeling within
  20 units of the cause and the faster scream when hurt are not modelled.
- **Neutral** (NEUT talk): 5a's R-Neutral; an enemy within the enemy range aborts it.
- **Alarm** (§4.4).
- Passive AIs (`ai2_passive`, `ai2_allpassive`) neither see nor hear nor block.

### 3.1 Script hooks levels 1–4 use [B, D]

| Command | L1 | L2 | L3 | L4 | Original behaviour [L] | Ours today |
|---|---|---|---|---|---|---|
| `ai2_spawn`, `ai2_dopath`, `ai2_setjobstate`, `ai2_passive`, `ai2_allpassive`, `ai2_setmovementmode`, `ai2_makeignoreplayer`, `ai2_takecontrol` | ✓ | ✓ | ✓ | ✓ | `scripted-characters.md` | done (5a) |
| `ai2_attack c t` | 4 | 4 | 8 | 1 | definite "forced target" contact on t: no startle, combat at once, t preferred over everyone | done (5b-1: `AiBrain.Force`) |
| `ai2_doalarm c [id]` | 6 | 2 | 1 | 0 | alarm state (§4.4) | done (5b-4, §4.4): a routed run, the console by path, the alarm state |
| `ai2_tripalarm group [c]` | 0 | 3 (2 valid) | 0 | 0 | every AI in that alarm group gets an alarm contact on c (default the player) | done (5b-1: `AiSystem.TripAlarm`) |
| `ai2_setalert c level` | 0 | 0 | 3 | 0 | set alert (`high` in L3) | done (5b-1) |
| `ai2_movetoflag c flag [setfacing]` | 0 | 0 | 2 | 1 | path to the flag (used on the player under `ai2_takecontrol`) | done (5b-2: a routed one-point errand; the player under the takeover) |
| `ai2_lookatchar c t` | 0 | 0 | 1 | 0 | turn head/aim to t | done (5b-1: the body turns while on its job) |
| BSL variable `ai2_ignore_player` / `ai2_boss_battle` | — | — | — | — | global ignore; bosses prefer bosses | ignore read each perception (5b-1); boss flag kept, unread |

Level 2's `ai2_tripalarm 1 0` and `2 0` trip alarm groups 1 and 2 (placements with masks 2 and 4); its
`ai2_tripalarm konoko 1` is not executed (argument mismatch, `bsl.md`). Level 1's console 6 has the event
ActivateAlarm 4, which alerts its two placements with mask 16 [D]. `ai2_forget`, `ai2_makeaware`, `ai2_kill`,
`ai2_makeblind/deaf`, `ai2_followme`, `ai2_idle`, `ai2_lookatme`, `ai2_neutralbehavior` are used only in later levels
(§3.2).

### 3.2 Script hooks of later levels (demo D3) [B, D; behaviour assumed where marked]

The docs record no original behaviour for these; each is built from its name, its dump_docs signature and how the
level scripts use it (**assumed** = inferred, to be checked against the original in play).

| Command | Levels (vanilla) | Use in the data [B] | Ours |
|---|---|---|---|
| `ai2_kill [c]` | 8, 14, 18 | level 8 spawns TCTF bodies and kills them at once (`l4_f1–3`, `l4_c66`), and calls it with no argument before the kidnap, the elevator and the helicopter outro; 14 and 18 kill one cutscene character (`ScanKerr01`, `ZomShin`) | one AI by name or script id, or every AI with no argument; it dies as by `chr_set_health c 0` (die function, drops, death animation) whatever its flags; never the player (**assumed**) |
| `ai2_followme c` | 8 | after the lobby fight (`z_40`) eight TCTF officers follow Konoko | the AI follows the player instead of a path (`ScriptedBrain.Leader`): farther than 50 units it goes to her by a route (running beyond 80), stopping within 25; a fight or pursuit returns to it; `ai2_dopath`, `ai2_movetoflag`, `ai2_doalarm`, `ai2_idle`, a revive or the leader's death end it; `ai2_setjobstate` makes it the job (**assumed**, distances ours) |
| `ai2_lookatme c` | 8, 10, 13, 18 | paired with `ai2_followme`, and on guards before a talk | `ai2_lookatchar c 0` (§3.1) |
| `ai2_makeblind c 0/1`, `ai2_makedeaf c 0/1` | 10 | Shinatama in the opening cutscene | the AI system skips its looks / its hearing; hurts still reach it |
| `ai2_makeaware c t` | 6, 19 (AE 14) | a striker made aware of a friend of hers; Griffin's elites of Konoko (`char_0`, level 19's player name) when they are not ordered to attack | a definite sighting of t when t is hostile to it either way (`AiBrain.MakeAware`), with the usual reaction; nothing for a friend (**assumed**) |
| `ai2_forget c [t]` | 12, 14 | one argument only: AIs told to forget after a fight or a teleport | forgets everything (`AiBrain.ForgetAll`: contacts and forced target go, back to the job, alert falls as usual); with t only t (**assumed**) |
| `ai2_idle c` | AE 14 only (a mod) | a fix for fallen guards, before a `ai2_movetoflag` | the current state becomes standing idle (no path, no following); the job is kept (**assumed**) |
| `ai2_neutralbehavior c name` | 9, 11 | always `none`, before sending the neutral on a run | `scripted-characters.md` §8.3 |
| `ai2_barabbas_retrievegun` | 8 | Barabas picks up his gun | done (D5, §4.6; **inferred**): his cannon, wherever it lies, comes to his hands; nothing when he holds it or someone carries it. Called by the jet functions of level 8's volumes |

`ai2_dopath` and fights (5b-3 final review I2) [L]: the original's `ai2_dopath` leaves the AI's current state —
combat, a pursuit, an alarm run — for the path, keeping its knowledge (`ai2_makeignoreplayer` only filters new events
about the player). Ours does the same (`ScriptedBrain.DoPath`, `AiBrain.LeaveForPath`): the AI goes to the job state on
the path, its melee body leaves the fight and returns its token, a pursuit errand is dropped; only new knowledge brings
it back into a fight. So the training's blocking dummy, ordered to ignore the player and walk its path when the lesson
ends, disengages and walks back; level 1's playthrough no longer makes it passive (it still presses forward once, as
she may lie there when the lesson ends; level 2 opening still at tick 38,894, both sets). `ai2_movetoflag` uses the
same path (below).

`ai2_movetoflag` as built (5b-2) [L]: dump_docs gives `[ai_name:string | script_id:int] flag_id:int
[setfacing:string{"setfacing"} | ]`; the original sets the character's path destination to the flag (stopping there,
turning to the flag's facing with `setfacing`). For an AI ours replaces its current state with a one-point errand
(`movetoflag <id>`: MoveToFlag, or MoveAndFaceFlag with `setfacing`) routed like `ai2_dopath`, after which it returns
to its job (an idle AI stays at the flag, as in the original). For the player it needs `ai2_takecontrol 1` (else the
original's console line and nothing): a route of her own drives her (`LevelWorld.PlayerErrand`, through
`Fighter.Driver`) until she arrives; `ai2_takecontrol 0` or a new order ends it. A missing flag is a missing object
(the original reports a script error). Levels 3 and 4 use it on the player in cutscenes (`ai2_movetoflag 0 <flag>`)
and level 3 once on an AI.

As built (5b-1, `AiBrain`, `AiSystem`) from [L]: `ai2_attack` posts a definite contact of the forced priority and fights
at once whatever the state, IgnorePlayer lock-in or team, without a startle; the target is perceived whatever its
team (and even while the AI ignores the player); a second order demotes the first target to an ordinary contact; when
the target dies, leaves or is forgotten its contact becomes ordinary and the AI goes on by its knowledge (another
contact, else the body, then its job). A non-combatant only takes note (the original's non-combatant ignores it).
Two choices of ours: the forced target is pursued whatever the pursuit distance (the script's order stands), and in
combat a lost forced target is pursued rather than swapped for another definite contact. `ai2_setalert` sets the
level up or down by name (`lull`, `low`, `medium`, `high`, `combat`; unknown: an error), without a contact and so
without a startle. `ai2_lookatchar c t` needs both characters (dump_docs; the player only under `ai2_takecontrol`,
which 5b-1 leaves alone): the body turns to t while it stands on its job; leaving the job or a new path ends it.
`ai2_tripalarm group [c]`: the cause is the named AI, else the player (also for `0`); level 2's `ai2_tripalarm
konoko 1` is an argument mismatch error, as in the original. A console's ActivateAlarm N trips group N with the
console's user as the cause; when the user is an AI (an alarm run), the original named the AI itself, whom its friends
ignore, so its alarm alerted nobody [L]: ours names the AI's most important living hostile contact, else the player.
Tripped alarms skip frozen AIs (passive, all passive, a cutscene's passivity) and AIs that do not perceive the cause;
the alarm script runs once per life, queued for the Scripts phase. `ai2_ignore_player` hides the player from every
AI's sight and hearing; hits still count. Measured (both sets): level 1's console 6 alerts `Alarm_Bay4_Striker_1/2`
(mask 16) to high; level 2's `ai2_tripalarm 1` and `2` alert `hall_striker_2` (mask 2) and `backup_thug_2` (mask 4).

## 4. Combat [L]

### 4.1 Gun and range behaviour (CMBT)

Combat re-evaluates every 5 ticks. Distance to the target selects a band: **short** (< short range), **medium**
(< medium range), else **long**; moving outwards from a nearer band gives the "retreat" variants. Each band maps
to one behaviour:

| Behaviour | Moves | Shoots |
|---|---|---|
| HoldAndFire | stands its ground (dodges fire) | yes |
| FiringCharge | advances to 20–80 units (sometimes holds) | yes |
| Stare | looks at the target | no |
| Melee | goes hand to hand | no |
| boss behaviours (Barabbas, super ninja, mutant Muro) | §4.6 | §4.6 |
| RunForAlarm | special | — |

Profiles levels 1–4 use [D]: **0 Stand_and_Fire** (hold everywhere; medium 120, short 40; melee if punched; no gun →
melee; pursuit 200), **6 Pursuit** (charge, charge, hold, charge, charge; pursuit 0 = always), **2 Shoot_and_Fight**
(charge at long range and long retreat; pursuit 400; alarm search 1000), **14 Alarm Guard** (charge / hold / **melee
at short range**; pursuit 1000), **5 Civilian** (stare; no gun → retreat), **3** (stare everywhere), **4 Assault**,
**9 Barabbas**. All have alarm settings search 300 (1000 for 2), ignore-enemy 80, damage threshold 30, fight timer
360.

**CMBT layout (measured 5b-1).** `BINACJBOCombat` in level0 is an OBJC list of 19 CMBT objects (version 39; AE =
vanilla). From each object's type tag: 0x24 char[64] name, 0x64 uint16 id, 0x66 uint16 flags (0 everywhere),
0x68 uint32[5] behaviours for the bands long, medium, short, medium retreat, long retreat (range ids 1–5 [L]; OniSplit
uses the same order), 0x7C float medium range, 0x80 uint32 melee switch (0 never, 1 if punched, 2 if an attack
opportunity, 3 short range, 4 medium range, 5 always), 0x84 uint32 no-gun behaviour (0 melee, 1 retreat, 2 run for an
alarm), 0x88 float short range, 0x8C float pursuit distance, 0x90 uint32[4] **panic timers stored melee, gunfire, sight,
hurt** [L] (OniSplit labels the slots Hurt, GunFire, Melee, Sight; its labels are wrong, so its "600/900/600/1200"
for CMBT 0 is melee 600, gunfire 900, sight 600, hurt 1200), 0xA0 float alarm search distance, 0xA4 float ignore-enemy
distance, 0xA8 float attack-enemy distance, 0xAC uint32 damage threshold, 0xB0 uint32 fight timer; 0xB4 bytes in all.
Behaviour values: 0 None, 1 Stare, 2 HoldAndFire, 3 FiringCharge, 4 Melee, 5–7 Barabbas shoot/advance/melee, 8–10 super
ninja fireball/advance/melee, 11 RunForAlarm (unused by the data), 12 mutant Muro melee, 13 Muro thunderbolt.

Melee switch ("melee when"): never / if punched (hit in melee by the target in the last 240 ticks) / if an attack
opportunity / at short range / at medium range / always. Without a usable gun (none, or out of ammo and no
reload) the AI first rolls GoForGunChance once per combat: on success it looks for a weapon 30–200 units away
and goes for it; otherwise its no-gun behaviour: melee (weight 0.8), retreat 100–1000 units, or run for an alarm.
So an **unarmed thug** goes hand to hand, and might detour for a dropped gun.

**As built (5b-4, `GunSearch`, `ScriptedBrain.NoGun`; rulings "The no-gun chain", "Retreat", "Scripts").** The roll is
made once per combat on the AI's gun generator. A success takes the nearest usable weapon lying in the world: landed,
not gone, not claimed by another AI, not a BarabbasWeapon, not empty unless it has a spare of the kind, within 200 units
**by route** (straight without navigation; weapons nearer than the 30 above count too, a gun at its feet left unused
being an obvious flaw). It claims the gun, runs to it (errand `getgun`, to within 6 units) and presses pickup in
reach; an empty gun in hand is swapped (R-Pickup). The run ends when the gun is gone or no longer usable, on a path
error (logged `nopath <character> getgun #1`) or after 600 ticks (ours), and the claim is released then, and whenever
the AI leaves combat, dies, turns passive or leaves the world; losing sight of its target does not end the run, and the roll
stays made while it is still that combat. It takes the gun it ran to, not whatever lies nearer. A knocked-down runner gets up by the melee body and runs on. Otherwise
its no-gun behaviour: Melee; Retreat: legs of 100 units straight away from the target (else ±45°, else ±90°, walkable
by `MeleeGround`; errand `retreat`) while the target is within the medium range, facing it beyond, at most 1000 units in
all, and hand to hand at the end or when cornered [our reading]; RunForAlarm: an alarm run (§4.4), hand to hand when no
console is ready. RunPickupChance: without a usable gun, running by an errand past a usable unclaimed weapon in reach,
once per weapon item, it presses pickup (never in a NoAIPickup animation). The CHAR out-of-ammo script runs once per
life the first time its drawn gun is empty without a spare to reload it.

Gun handling beyond 4b's R-AIWeapon: before shooting it wants clear environment LOS and no friend in the line of
fire (4-unit radius, 8 high); a startled first shot misses wide (StartleMissAngle/Distance); difficulty multiplies
inaccuracy (easy 1.2, normal 1, hard 0.6) [D]. As built (5b-4, `GunSafety`, `GunAi`): the line to the predicted chest and the line to the pull's drawn aim point must both be clear; a blocked held burst ends its pull with the class's wait. Beyond its weapon's range it closes in by a route without firing, facing the way the route goes (R-CloseInFacing, ours, play-through 5: facing her, a move within 67.5° of ahead was the forward run along the facing and the route's side part was lost; level 14's second ambusher ran into the wall beside door 36). Reload when empty; the out-of-ammo script fires once. Target
switching: a nearer, more threatening contact (closer than 0.8 × current, or the current one not hit for 150
ticks) takes over; a gunman that is attacking it in melee is preferred for 90 ticks.

**A target that turns friendly (as built 5b-4, `ScriptedBrain.DropFriendlyTarget`; ours).** A `chr_changeteam` that leaves
its target no longer hostile either way drops it the same tick (the contact is forgotten, the trigger released), unless
the target is forced or hurt the AI and is not friendly (a neutral it fights back).

**Too close to shoot.** The original's rule [L]: inside the weapon's minimum distance (MinShootingDistance/2). Ours
(`GunAi.TooClose`, ruling "tooClose uses contact distance"): inside that, or within body contact + 1 unit
(`GunAi.ContactMargin`; contact is the two capsule radii, 7 units). Our 3.5-unit radius is not from the data and keeps
bodies 7 apart, outside the 6-unit minimum of w1, w2 and w8, so the literal rule would never let an AI with one of those
be punched into melee. Measured on the synthetic set: a jab from up to 8 units leaves them at most 7.7 apart at the next
check; a jab from 9 to 11 leaves 8.6 to 10.6, and that AI keeps shooting.

**At a ledge (as built 5b-4; ours).** R-AIWeapon's close-in walked straight ahead (4b: sparring on flat floors only). A scripted AI
beyond its weapon's maximum comes by a route, and without one stands and aims; keeping its distance (shooting back and making sure too),
and the range partner's steps, stop where `MeleeGround` refuses the next 10 units. A straight charge (within 40 units) has no such check: only a profile charging in
its short band reaches it, and none in the data does.

**A friend beside the line (as built 5b-4; ours).** Measured (Task 11, `GunScenarioTests`): w2's shots leave in a cone of 4° + 1° ×
the class's inaccuracy (3 for striker_easy_1), so a shot aimed outside the 4 units [L] still hit a friend walking back and forth at
half the distance (3 hits in 143 pulls). A pull also keeps the cone's width at the friend's distance clear, up to 4 units more
(`GunSafety.ConeMarginMax`): none in 128 pulls, held for 520 of 1800 ticks. Beyond the cap a far friend beside the target can still
take a stray; a friend that walks into a shot in flight too (level 2's Recep, measured).

**A friend in the line for 2 s (the user's decision, modern; ours).** The original records no movement. A hold-and-fire gunman whose line to its aim point has passed a friend for 120 ticks steps across the line, still aiming, away from the friend, until the line clears or 60 ticks pass, then waits again (`ScriptedBrain.SidestepFriend`). It is a real sidestep, facing the target throughout, in every class placed with a gun: Konoko's set and the others start theirs differently (R-SideStart, throws-and-inputs.md §10). It asks the ground 20 units ahead, as a sidestep carries on up to 17.8 after its release; it tries the other side at a ledge, stopping first, and stays with no ground on either. Only friends count: a wall never starts it. Barabas walks round instead, as before.

**Measured (5b-4 Task 11, AE = vanilla).** Level 3's real classes on a flat floor: striker_easy_1's w2_sap aim miss at 150 units 4.23
(easy) / 3.55 (normal) / 2.20 (hard) units; hits on her over 20 runs of 900 ticks 509 / 585 / 595. From 300 units a CMBT 6 Pursuit
striker ends 63 units away, a CMBT 2 Shoot_and_Fight one 194. In level 3 itself a Konoko standing still at Normal dies in 8.8 s under
one w2_sap gunman from 33 units, in 4.9 s under two.

**Target switching (as built 5b-4, `AiBrain.SwitchTarget`).** Every 5 ticks of its clock in combat, unless its target
is forced, dead or being lost: an AI holding a usable gun turns to the character that hit it in melee within the last
90 ticks, if it knows that one for certain (our reading of the sentence above: a gunman prefers its melee attacker);
else a living definite hostile contact of at least its target's priority takes over when it is nearer than 0.8 × the
target's distance, or merely nearer once this AI has not hurt its target for 150 ticks (our reading of "not hit": hit
by this AI; hits and shots with damage > 0 count, from when it took this target); the nearest such, then the lower id.
A switch is no new combat: no startle, no combat script.

**The combat body (as built 5b-4, `ScriptedBrain`, `CombatBands`, `CombatChoice`, `GunAi`; rulings "Bands",
"Behaviours of the bands", "The melee switch as the original asks it").** Every 5 ticks (and at once for a new target,
which restarts the bands and the shot group) the AI takes the distance's band — short below the profile's short range,
medium below its medium range, else long; moving outwards from a nearer band gives the retreat variant (short →
medium: MediumRetreat; short, medium or MediumRetreat → long: LongRetreat), which lasts while the band does not change
and ends when the target comes nearer — and the band's behaviour picks the mode. Melee fights hand to hand. With a
usable gun (drawn, loaded or reloadable): HoldAndFire shoots by R-AIWeapon (`GunAi.Hold`, 4b's aim model moved
unchanged, with the line of fire, the wild first shot and the difficulty's aim factor); FiringCharge runs at the target
firing (`GunAi.Fire`, by the pursuit errand's route beyond 40 units, without a clear line or with no ground ahead (fight sweep, D8), else straight) until a
stop drawn uniformly from 20–80 units per charge (at least half the weapon's MinShootingDistance), where it holds and
fires; Stare and None face the target with the weapon aimed and never pull; RunForAlarm holds and fires until the alarm
state is built; the boss behaviours (5–10, 12, 13) are §4.6. The melee switch — always; if punched: its combat target landed a melee hit on it (damage > 0) within
the last 240 ticks of its clock; at short range: in the short band; at medium range: in the short or medium band (their
retreat variants included); never for "never" and the unused "if an attack opportunity" (its name in the original is
"---") [L] — is asked as the original asks it [L]: of an armed AI only when it stands too close to shoot, of one without a usable gun before anything else. Without a usable gun and no switch, the no-gun chain follows (below). Where the
gun body would fight hand to hand (inside the minimum distance within an attack's reach, empty without a spare, a
switcher weapon's fight timer; disarmed or knocked down since the check) the melee body takes the tick. Its gun draws
come from a generator of its own (`AiProfile.Seed ^ 0x5B4C`), so the AI's own sequence is untouched. Hand to hand, beyond 40 units or without a clear line (R-ClearLine) it closes in by a route
(the pursuit errand, running, its target ignored by the avoidance; a route that ends without bringing it near — no
route: a path error, logged — is tried again after 60 ticks, while it fights from where it is), else `MeleeAi` fights
(§4.2) with the attack tokens of the target's fight; it leaves that fight (token returned) whenever it is not fighting hand to hand. The melee body's
block roll is the fighter's block filter; it never blocks by roll while panicking, a non-combatant or passive.
Passive (`ai2_passive`, `ai2_allpassive`, a cutscene's passivity) it drops its technique and guard, leaves the fight
and stands. A new target aborts the technique in progress (shunned 60 ticks) and joins the new target's fight.

**The dead target (as built 5b-4) [L].** An AI whose target dies and that knows no other definite enemy first makes
sure — only if it holds a loaded gun and does not fight hand to hand: for the class's DeadMakeSureDelay (90 ticks) it
keeps shooting the body as the original did (`GunAi.Hold`, one shot group with its delays, the line of fire applied;
it faces the body where the gun body has nothing to do), then walks to the body
(§2.3). An AI that killed its target while fighting hand to hand taunts at the body, when it says its check-body line
half way through InvestigateBodyDelay: the class's taunt animation with DeadTauntChance % (40), if it stands and its
class has one; the roll is made either way. The MELE Taunt maneuver says the class's Taunt line by its chance when it
starts (§9; the taunt animation's AI noise is 5b-1's).

Losing the target: a definite target not seen again degrades after 180 ticks; the AI then waits LostContactDelay
(180) and enters pursuit **at the target's actual current position** (the engine updates the contact to where the
target is at that moment, so it does not lose you around a corner). **As built (5b-4, `AiBrain.LostSince`):** during
the delay it stays in combat facing the last known position (activity `lost contact`, the trigger released); seen again
it fights on, another definite contact is fought at once. A cloaked target is lost at once (built: `AiBrain.Tick`); ours: the pursuit that follows goes to where it last saw her, not to her true position, or a cloak
would not shake it (ai.md's D9 has no cloak exception; what the original does here is not verified). When the
target dies: keep aiming DeadMakeSureDelay (90), taunt with DeadTauntChance (40%), then investigate/return.

### 4.2 Melee (MELE)

A MELE profile has techniques in three lists: **actions** (attacks, throws, positioning moves), **reactions**
(evades), **spacing** maneuvers. Each technique is a short sequence of moves (position, attack, throw, maneuver,
evade) with a base weight, an importance, a repeat delay and flags (interruptible, generous direction, fearless).
Levels 1–4 profiles: THUG_Wh/Mfg/Air 10 attacks, 1 evade, 5 maneuvers; STRIKER_Easy 14/5/4; STRIKER_Medium 22/5/5;
COMGUY 14/7/5; TCTF_Lite 17/2/5; NINJABOT_Train1 3 attacks [D].

Choice (each time it is free to act): every technique whose moves its class can actually perform (they are
compiled against the class's animations at load) gets weight = base weight × one multiplier for the target's
guard: not blocking (NotBlocked 2), would have to change stance (0.7), blocking but unblockable (1.5), blocking
but stagger (1.2), blocking but blockstun (0.7), blocking (0.5) — the profile's values for NINJA_Easy in brackets —
× a direction factor (throws from front/behind fade to 0 over 30° off-angle), × whether the move would connect
given the target's position and velocity (an animation intersection test), × local-environment safety, with a
penalty for repeating (0.4) and for recently aborted techniques; techniques inside their repeat delay are skipped.
Pick by weighted random. Disarm throws only when the target holds a gun and the AI is unarmed.

Defence: when the opponent starts an attack the AI notices it with the profile's Notice % (× difficulty 0.7 / 1 /
1.4), then dodges with Dodge Base % plus Extra % scaled by the attack's damage up to the threshold (× 0.8 / 1 / 1.5);
otherwise its block decision is BlockSkill Single % — moving towards Group % as up to 4 attackers gang up on it —
(× 0.6 / 1 / 1.3). Levels 1–4: thugs notice 100, dodge 10+25, block 25/10; easy strikers notice 80, dodge 30+30,
block 50/10; comguys 80, 45+15, 50/10; TCTF 100, 30+30, 60/10 [D]. After a knockdown it lies for its class's dazed
min–max (§1.2; the profile's own dazed frames are never used [L]).

**Group fights:** attackers on one target share **2 attack tokens** (BSL `ai2_spacing_cookies`): only a token
holder may start a damaging technique; a token lasts 180 ticks, extended by 10 ticks per point of damage dealt and
shortened by 6 per point taken, then passes on. The others run spacing maneuvers (circle at a distance, look for an
opening). So **at most two enemies hit you at once**; gunmen are not limited (but avoid shooting through friends).

**MELE layout (measured 5b-3 against the OniSplit export, `MeleeProfiles`).** Level0's `BINACJBOMelee Profile` is an
OBJC list of 45 MELE objects (ids 0–41, 55–57; AE = vanilla). Each object, from its type tag: 0x24 int32 id, 0x28
char[64] name, 0x68 char[64] class name (the class it was made for), 0xA8 int32 notice %, dodge base %, dodge extra %,
dodge damage threshold, block single %, block group %, 0xC0 float[7] guard multipliers NotBlocked, MustChangeStance,
BlockedButUnblockable, BlockedButHasStagger, BlockedButHasBlockstun, Blocked, ThrowDanger, 0xDC uint16 dazed min and
max (ticks), 0xE0 uint32 counts of actions (OniSplit's Attacks), reactions (Evades) and spacing techniques
(Maneuvers), 0xEC uint32 move count, 0xF0 the techniques of the three lists in that order, 0x58 bytes each: char[64]
name, uint32 flags (1 Interruptible, 2 GenerousDirection; 4 Fearless is never set), int32 weight, importance, repeat
delay (ticks), uint32 move count and first move index; then the moves, 0x10 bytes each: uint32 kind << 28 | type and
float[3] parameters. Kinds: 0 attack, 1 position, 2 maneuver, 3 evade, 4 throw. A move's parameters by its type:
positions Close*/Run*/RunJump* min run-in distance, max run-in distance, tolerance; Advance duration (seconds), min
range, threshold; Retreat duration, max range, threshold; CircleLeft/Right duration, min angle, max angle (degrees);
Pause, Crouch, Taunt, GetUp* duration; RandomStop chance (%); BarabasWave max range. Unused slots keep leftovers (a
Pause may hold 10, 4 after its duration). The 1,199 techniques use 2,667 of the 2,791 stored moves. Type names are
OniSplit's (attacks P, PP, PPP, PPPP, PF, PL, PR, PB, PD, K … KD, PPK, PPKK, PPKKK, PPKKKKK, CS_P, CS_K, C_P2, C_PF,
C_K1, C_K2, C_KF, GETUP_KF, GETUP_KB, R_P, R_K, RB_*, RL_*, RR_*, R_SLIDE, J_P, J_K, JF_P, JF_K, JB_K, JL_K, JR_K;
positions RunForward/Left/Right/Back, JumpUp, JumpForward, StartToCrouch, Crouch, Stand, CloseForward/Left/Right/Back,
RunJumpForward/Left/Right/Back; maneuvers Advance, Retreat, CircleLeft, CircleRight, Pause, Crouch, Taunt,
RandomStop, GetUpForward/Backward/RollLeft/RollRight, BarabasWave; evades JumpForward/Back/Left/Right,
RunJumpForward, RollForward/Backward/Left/Right, SlideForward/Back/Left/Right; throws P_Front, K_Front, P_Behind,
K_Behind, RP_/RK_Front/Behind, P_FrontDisarm, P_BehindDisarm, P_FrontRifDisarm); a type the data does not use names
itself `?<n>`. The level 1–4 placements use MELE ids −1, 0–6, 17, 18, 22, 23, 35, 36, 39, all present.

**Move table (as built 5b-3, `MeleeMoveTable`; ruling "Moves in our inputs").** A move is carried out through our own
input path, never by starting animations: attacks are punch/kick presses that `AttackInput` turns into the type, from
a lookup state — standing P/K (Punch, Kick), PP/PPP/PPPP and KK/KKK/KKKF and PPK/PPKK/PPKKK/PPKKKKK as combo presses
inside the combo window (Punch2–4, Kick2–3, Kick3Fw, PPK, PPKK, PPKKK, PPKKKK), PF/PL/PR/PB and KF/KL/KR/KB with the
direction held, PD/KD with crouch held (PunchLow, KickLow); CS_P/CS_K rising from the crouch start (Punch, Kick from
CrouchStart); C_P2, C_K1, C_K2 crouched (PunchLow, KickLow from Crouch: our crouched input makes only the low attacks),
C_PF/C_KF crouched with forward; GETUP_KF (Kick) and GETUP_KB (GetupKickBack, back held) lying on the back (FallenFront
when the class has none from FallenBack); R_P/R_K running (RunPunch, RunKick), RB_* running back, RL_*/RR_* sidestepping
(the sidestep attacks), R_SLIDE crouch while running (CrouchForward: Konoko's slide, movement.md §6.3); J_P/J_K from
Falling, JF_* from FallingForward, JB_K (KickBack) from FallingBack, JL_K/JR_K from FallingLeft/Right (the attack
shortcuts start from the falling states). Throws are forward + punch/kick standing (running: the button while running);
the type is the thrower's animation for the named side (ThrowForward*/ThrowBackward*, RunThrow*), disarms the plain
throws of their side. Evades: rolls are crouch + direction standing (CrouchForward/Back/Left/Right), jumps jump +
direction standing (Jump), RunJumpForward the jump while running, SlideForward crouch while running. The controller has
the side and back slides (crouch from the strafe or back run with a facing, movement.md §6.3), but the melee table does
not map them yet, so SlideBack/Left/Right still have no input (open). Positions are movement intents (Close*
walk or run in, Run* and RunJump* run, Crouch and StartToCrouch crouch, JumpUp/JumpForward jump, Stand stands);
maneuvers too (Advance, Retreat, circles, Pause, RandomStop), the Taunt plays the class's taunt, the GetUp* maneuvers
are the plain get-ups from lying on the back (Run, RunBackwards, the standing turns).

**Compiling a profile (as built 5b-3, `MeleeKit`, `MeleeKits`).** A profile is compiled against the AI's own class (the
profile's class name is only what it was made for). For each move the class must be able to play what its input asks:
the attack, throw or evade type from its lookup state (the first candidate of the class's lookup with the Combat
varient), the crouch for crouching positions and the Crouch maneuver, the jump (from standing, or running for RunJump*)
for jumping positions, the taunt, a get-up maneuver's get-up. A technique with a move the class lacks, a move type the
table does not know, a SlideBack/Left/Right is dropped (a technique with no moves too: MURO_Final and MURO_Dream each have one, "Untitled Technique", which crashed the melee body before D5); one warning per (profile,
class) names every dropped technique with its first such move. Each kept technique gets its traits from its first
damaging move (the first attack move with damage, or the first throw): damaging, throw (front/behind by the name),
disarm, unblockable, staggers (stagger length > 0), block stun (stun ≥ 15), hits high/low (the parts' High/Low flags);
dodge (an evade move), from fallen (its first move starts lying down), jumps; tokens are needed by damaging techniques
and throws. Its figures: reach = the attack ring's largest sector within ±10° of the attack's direction (forward 0°,
left 90°, back 180°, right 270°; the max reach when those sectors are empty; throws: the throw's distance), ideal range
= reach + 3 (the target radius), first active frame, lead distance = the forward root motion up to that frame (already
inside the ring's reach, which is measured from where the animation starts, combat.md §2), max damage = the largest
part of its attacks or the throw's damage to the target. Kits are shared per (profile, class animation set). Levels 1–4
(both sets, 49 (class, MELE id) pairs): thug_wh_* + 39 and thug_mfg_*/thug_air_* + 3 → 10 / 1 / 5, striker_easy_* + 2 →
14 / 5 / 4, TCTF_lite_1 + 1 → 17 / 2 / 5, striker_med_* + 5 → 22 / 5 / 5, striker_hard_* + 6 → 26 / 5 / 5, ninjabot + 35
→ 8 / 1 / 5, thug_wh_3/5 + 18 (NINJABOT_Train1) → 3 / 0 / 0, all usable; comguys + 4 drop their three slides (14 / 6 /
3), mad_bomber + 17 its slide, the civilian classes SH_generic and
bdfem_3/4 with Security_Guard (0) 7 of 10 strikes; every pair keeps at least 3 actions. An AI's profile: its placement's
melee id (−1 none; an id naming no profile warns once and is none), else (no placement) its class's default melee id.

**Choosing a technique (as built 5b-3, `MeleeChooser`, `MeleeMemory`; ruling "Weights").** weight = base weight ×
guard × direction × connect × (1 − repeat penalty), × 2 for the current technique while it is interruptible; 0 inside
its repeat delay (counted from its start) or for 60 ticks after it was aborted, without an attack token for techniques
that need one, for disarm throws unless the target holds a drawn gun and the AI none, for throws while the target
cannot be thrown (not on the floor, invulnerable, in a throw), and for techniques that do not start from where the AI
is (lying down only get-up techniques count, standing never). Each start of an action adds 0.4 to its penalty (at most
0.8; reactions and spacing techniques carry none [L]); every pick multiplies all penalties by 0.6. The pick is one
draw of the AI's RNG over the weights laid out in list order (equal weights go by order); nothing viable: no pick, no
draw.
- **Guard** (the profile's multipliers): the target's guard against this AI is *open* (no block stance — no BlockHigh
  / BlockLow animation nor the combat crouch idle — or not free to block: held, staggered, in its attack's active frames,
  not standing or crouching), *must change stance* (a block stance, but this AI outside its 20° block angle) or
  *guarding*. Open → NotBlocked; must change → MustChangeStance; guarding → MustChangeStance when the technique's first
  damaging move hits only Low and the target stands, or only High and it crouches, else BlockedButUnblockable
  (unblockable parts, throws), BlockedButHasStagger, BlockedButHasBlockstun or Blocked, in that order. Techniques that
  neither hit nor throw: 1. ThrowDanger is read but not applied (no danger volumes in levels 1–4).
- **Direction**: a front throw needs this AI within 60° of the target's facing (fading to 0 at 90°), a throw from
  behind beyond 120° (to 0 at 90°). An attack is judged by the target's angle off the attack's own line (forward /
  left / back / right of the facing): attacked at once, 1 within 45° fading to 0 at 60° (GenerousDirection 70°–110°);
  after a Close/Run positioning move, during which the AI turns, 1 up to a 90° turn falling to 0.5 for an about-turn
  (our reading of the ruling's turn factor).
- **Connect (ours; spec §5 risk)**: the target's distance when the first damaging move becomes active (now − its
  closing speed × the first active frame) less the move's coverage (ideal range: ring reach + 3; throws the throw
  distance) is the run-in still needed (0 when already in reach). A Close/Run/RunJump move before it allows a run-in
  within its min–max band: 1 inside, linear to 0 over its tolerance outside, 0 beyond; without one the run-in must be
  0 (tolerance 2). The root motion up to the active frame is not subtracted again (the ring includes it), and the
  High/Low flags do not change reach (combat.md §1: they concern blocking only), so the ruling's height band lives in
  the guard multiplier. A target lying on the floor is connected by no throw and no technique whose first damaging
  move has no Low part (0; measured in 5b-3 Task 11: the AIs kept punching and kicking at a knocked-down Konoko — the
  standing blows pass over her and R-FallenOnce lets at most one land — so they wait, space or taunt until she is up).
  Low-first techniques (the low kicks and punches) are judged as against a standing target, as in the original, whose
  volume test rejects only attacks wholly above a lying body's height and lets low ones reach it [L] (narrowed by the
  final review; R-FallenOnce decides what such a blow does).
  Measured: thug_wh_1 with MELE 39 against an open Konoko 10 units ahead, token held: Punch_Cmbo
  160, Kick_Cmbo 120, Two Fisted Smash 60, Uppercut Punch 20, Low Kick 2, Circle Left/Right and Taunt 1, Running Punch
  and Kick_Stagger 0 (no room for their run-ins of 10–25 and 6–15).
- **Maneuvers** (actions only; added in 5b-3 Task 4 [L]): the factor of the technique's maneuver moves up to a
  RandomStop. Advance (min range, threshold) 0 unless the target is farther than min range + threshold, fading in over
  the threshold beyond; Retreat (max range, threshold) 0 unless nearer than max range + threshold, fading in over the
  threshold below; a circle (two angles, either order) 0 unless the AI's angle round the target — degrees from the
  target's facing, −180..180, + on the target's right (`MeleeSituation.Around`, the original's sign) — lies between
  them, fading in over 10° from either edge. So MELE 39's circles (0–270°, 0–90°) weigh 0 straight in front of her.

**Carrying out a technique (as built 5b-3, `MeleeAi`, `MeleeGround`; ruling "Movement in a fight").** When it is free —
no attack or throw of its own playing or waiting in the input buffer, on the floor — the AI picks an action among those
whose local moves have ground (below), records the start (`MeleeMemory.Decay`, then `Used`) and runs its moves in order,
each through the inputs a player has; a finished move hands on to the next in the same tick. The target lies on each
move's side: the AI faces it, or turns away by the move's direction (left 90°, back 180°, right 270°) while the
move's direction, held relative to that facing, points at it (R-StanceInput, R-FaceSnap).
- *Positions*: Crouch/StartToCrouch hold crouch until crouched (and keep holding it until a Stand or the technique's
  end), Stand releases it; JumpUp/JumpForward press jump until airborne; Close* walk towards the target — running while
  more than 20 units of run-in are left — and Run* run until the next damaging move's run-in (the connect test's
  predicted distance less its ideal range) is ≤ 0 (Run*: and it is running; RunJump* then jump). Given up after 120
  ticks (the original's limit [L]).
- *Attacks and throws*: one press of the button with the move's direction, crouch, run or jump; a standing attack
  stops a run first (pressed running it would be the running attack), a throw stops walking (R-Throw throws standing or
  from the first run step) and needs the AI on the named side of the target (front: within 90° of its facing); a jump
  attack is pressed in the air after a jump press, once the jump attack can start from where the jump has got to, and
  is given up unswung when the AI is back on the floor first [L]; a running one while running. A standing or crouched
  attack (not a combo step, not while an attack of its own plays) is pressed only when the press launches the move
  (final review I1, `MeleeAi.Ready`), as the original waits for the move's state and facing [L]: the AI stands or
  walks for a standing attack (a crouched AI lets go of crouch and waits until it stands, so the press makes neither
  the low punch nor the rising one), stands fully crouched for a crouched attack, lies for a get-up attack, faces
  within 15° of the move's facing for a side or back attack (the original's 15° [L]), and R-AttackInput gives the
  move's type from its state. Until then it stands and turns, up to the 90-tick press limit. A combo step is pressed as soon as the
  step before started (inside the combo window; the input buffer serves it at the link), a button still held from the
  last press is let go for a tick first. The move is done when its animation type starts (a throw: a throw animation
  of the named side's type).
- *Evades*: the direction with crouch (rolls) or jump, running for the running ones, until the evade starts.
- *Maneuvers*: RandomStop aborts the technique by its chance; the others last their duration (seconds × 60 ticks),
  counted from when no attack of its own plays and it stands on the floor [L]. Pause stands; Taunt presses the taunt
  (`CombatIntent.Taunt`: the class's Taunt from its state); Crouch and Jump hold their key; Advance runs in until nearer
  than max(min range − threshold, 8); Retreat runs back until farther than min(max range + threshold, 75) — the original
  never stopped before 75 (it took the larger of the two [L]), an obvious flaw fixed; circles sidestep round the target
  until the duration ends or (actions only) its angle leaves the band. Get-up maneuvers come with the daze (§4.2 below).
- *Giving up*: a press that starts something else or is dropped, a move that waits 90 ticks (positions 120), the wrong
  side for a throw, ground that will not take a moving maneuver or closing step: the technique is aborted (shunned for
  60 ticks); `Abort()` does the same from outside (a new target too). An attack already playing always finishes.
- *Nothing viable*: it walks (running beyond 28 units) towards the target while farther than 8 units and the ground
  allows, as the original did [L]; else it stands facing it. Without a profile it only faces its target.
- *Ground* (`MeleeGround`, ours; the original looks 50 units around with its local path finder [L]): a local move is
  the straight segment of its next 15 units (closing in: the run-in left, at least 1; circles: 15 units of arc as 3
  straight steps; evades: their root motion) extended by the body's radius. It is walkable when a ray 6 units above
  the feet hits no solid geometry (walls, closed doors, crates), a floor lies within a step (4) all along (no ledge),
  and — where the level has navigation and the AI stands in a room — every point (2 units apart) lies in a room on a
  cell that is neither impassable nor danger. Techniques with a local move that is not walkable weigh 0; while running,
  a step that stops being walkable aborts it. The Fearless flag (the original lets such techniques ignore danger) is
  read but not applied: our danger cells are drops.

**Defence (as built 5b-3, `MeleeAi`, `Fighter.BlockFilter`; ruling "Blocking is two layers").** Two layers, as in the
original [L]:
- *The reaction.* Each time its opponent starts an attack animation (not a throw), the AI rolls once — at the first tick
  it can react: none of its own attacks or throws playing, on the floor, between moves or in a move that allows it (an
  attack not yet pressed, a position, a maneuver; never an evade or a throw) [L]. Notice: Notice % × the difficulty's
  notice factor; if noticed, dodge: (Dodge Base % + Extra % × min(damage / ExtraDamageThreshold, 1)) × the dodge factor,
  damage being the attack's largest part (chances capped at 100). A noticed attack that would reach — a part still to
  come and the AI within the attack ring's reach towards it (max reach for an empty ring) + 3 — draws one reaction.
  Dodging: the reaction technique picked by its usual weight × how little its evade takes the AI nearer [L] (the
  evade's root motion, the AI facing the target, split along the target's facing and across it: 1 + 2 × along /
  |across|, clamped to 0–1, so straight towards the target is 0) × its ground (§ "Carrying out" above); none: it
  blocks. Blocking: the technique in progress is dropped (not shunned) and the guard is held until the attack's last
  active frame has played — crouched (the crouch, then the guard once crouched) when the attack has a Low part and no
  High one, or when it already crouches and the attack is not High; standing otherwise [L]. Unnoticed attacks leave
  only the block roll. An evade is carried out like any technique: from standing (it stops first) or running, one press
  of crouch (rolls, slide) or jump with the direction relative to the target.
- *The block roll* (`MeleeAi.BlockRoll`, the fighter's `BlockFilter`, combat.md §5): every landing part that R-Block
  would block is rolled again: BlockSkill Single % alone, moving linearly to Group % at 4 attackers and beyond, × the
  block factor. Passive, non-combatant, panicking (`NeverBlock`, set by the AI's owner) and profile-less AIs never
  block by roll [L], whatever their stance. So an AI standing in its combat idle (a BlockHigh stance) no longer blocks
  every frontal hit: a thug blocks a quarter of them.
- Measured (synthetic, Konoko's set): thug chances notice 100, dodge 10 at damage 0 → 22.5 at 15 → 35 from 30, block
  25 alone → 20 → 15 → 10 from 4 attackers; Easy (× 0.7 / 0.8 / 0.6) 70, 28, 15; Hard (× 1.4 / 1.5 / 1.3) 100 (capped),
  52.5, 32.5. The attackers counted are those of the fight the AI itself is in (its own target's hand-to-hand
  attackers, itself included; 1 outside a fight) [L]: four thugs on Konoko each block her blows by Group %.

**Down and up (as built 5b-3, `MeleeAi`; ruling "Daze and get-up").** A knockdown or a throw drops the technique in
progress (not shunned) and any block stance. Once the AI lies still (the fallen idle), it is dazed for a time drawn
uniformly from its class's [DazedMin, DazedMax) ticks (the original's draw; min alone when max ≤ min) [L] — the MELE
profile's dazed frames are read but never used: the original's timer reads the class's fields only (striker_easy_1:
class 96–138, MELE 2 60–100; measured in Task 6). Any hit or shot landing on it while dazed ends the daze at once [L],
so it is not beaten again and again on the floor. Then it gets up with the best weighted action that starts lying
down (its get-up kicks GETUP_KF/KB and the GetUp* maneuvers, which press their direction relative to its own facing;
the usual weights, so a get-up kick needs the target in reach on its side), else forwards (the original's fallback
[L]). Without a profile, or while passive, it gets up the R-Getup way (combat.md §4.2). striker_easy_1 with MELE 2
uses both of its get-up kicks over 40 knockdowns with Konoko in front or behind (both sets).

**Tokens and spacing (as built 5b-3, `MeleeTokens`, `CombatWorld.MeleeTokens`, `MeleeChooser.SpacingWeight`; ruling
"Tokens").** Every melee AI that fights a target hand to hand joins that target's fight (one per target; another
target moves it to that fight). Each fight has `ai2_spacing_cookies` tokens (2). Whenever the AI is about to choose a
technique it asks for one [L]: a free token is taken and lasts 180 ticks; a holder keeps its token until it runs out
and then gives it up if anyone in the fight waits (else it is renewed for 180); while it holds one, every point of
melee damage it deals adds 10 ticks and every point it takes removes 6 (hits and throws, not shots) [L]. With a token
it chooses among its actions; an action that needs none (circles, pauses, get-ups) gives the token up to anyone
waiting, and so do finding nothing to do (it walks in), being knocked down or thrown, and standing passive [L].
Without one it chooses among its spacing techniques; getting up it presses forwards. Leaving the fight — another
target, out of melee, death, removal — returns the token at once; a dead or removed target ends its fight. Reactions
ask for no token [L] (a damaging reaction, none in levels 1–4, needs one already held). `ai2_spacing_enable` 0 lets
everyone attack; gunmen and the player never join. Spacing weights (`ai2_spacing_weights` 1) [L]: techniques with
an attack, position or throw weigh 0; in the spacing list Advance and Retreat read (duration, target range,
tolerance): Advance weighs (distance − range) / max(tolerance, 5) beyond the range, Retreat (range − distance) / the
same within it — so a waiting thug (MELE 39: retreat to 30, advance to 25) drifts back to its band; a circle reads
(duration, closeness angle) and weighs 1 + the pull of the fight's other attackers within the closeness angle round
the target: one ahead in its direction takes 1 away within 30° (fading to 0 at the closeness angle), one behind adds
the same; others at a distance more than 10 units different are ignored within 20° (nearly in line), and those more
than 10 units farther that hold a token are ignored; ≤ 0 → 0. Carried out, spacing moves run as actions do (Advance
stops nearer than max(range − tolerance, 8), Retreat farther than min(range + tolerance, 75), a circle lasts its
duration). Measured (synthetic, Konoko's set): four thugs round a standing Konoko for 3,000 ticks never have more
than two attacks playing (each attacked and held a token); with no token a lone thug spaces at 25–45 units on average
and never attacks.

**Measured (5b-3 Task 11, `MeleeScenarioTests`: level 1's real classes and profiles on a flat floor, both sets
alike).** *Choice:* the first technique of 400 seeds 10 units in front of a standing Konoko follows the weights —
thug_wh_1 Punch_Cmbo 177 (predicted 44.1 %), Kick_Cmbo 132 (33.1 %), Two Fisted Smash 65 (16.5 %), Uppercut 22 (5.5 %),
Low Kick 3, Taunt 1; striker_easy_1 Close_Punch_Cmbo 186 (46.6 %), Punch Back 59 and Kick_Back 58 (14.6 % each), four
techniques at 5.8 %, Jump Kick 3, Taunt 1 — all within 4 σ. *Defence:* 500 punches of hers (damage 4): thug noticed 500
of 500, dodge rolls 63 (13.3 % predicted), blocked by roll 105 of 500 (25 %), and it never dodges — its one evade rolls
towards her; striker noticed 375 of 461 (80 %), dodge rolls 132 of 375 (34 %), all taken, blocked 160 of 312 (50 %). Easy
and Hard (ONGS columns) scale the three rates within 4 σ; the blows' damage (4) and the techniques picked by the same
seeds are the same at every difficulty; health: Konoko 260 / 200 / 200, a thug 25 / 25 / 31. *Throws:* a striker 12
units in front of a standing Konoko throws her (Low_Kick/Throw, `ThrowForwardPunch`) in 28 of 60 seeds within 1,200
ticks, never from farther than 11.7 units (throw distance 20). *Down and up:* 40 knockdowns per class lie 132–167 ticks
(thug, class 132–168) and 96–137 (striker, class 96–138); strikers get up with Getup Kick Fwd ×20 / Back ×20, thugs
forwards. *Groups:* four thugs round a Konoko who gets up when knocked down, 3,000 ticks: at most two attacking at any
tick, all four attack, the waiting ones 40.8 units away on average. *The connect test (spec §5 risk):* in the duel
check's situation (Konoko coming in with the duel script, 20 seeds × 1,800 ticks), of the techniques whose first
damaging move the AI started and played out, 83.4 % (thug, 136 of 163) and 84.1 % (striker, 122 of 145) landed or were
blocked; the spec's 90 % is not reached. *After the final review (I1):* only attacks that launched the move the connect
test judged are counted (attacks of another type are listed apart; the AI being thrown counts as cut short), and the AI
presses only when the press launches the move. Measured 84.9 % (thug, 90 of 106) and 89.2 % (striker, 116 of 130), both
sets; over 100 seeds 85.7 % (457 of 533) and 89.4 % (600 of 671). Counted the new way before the fix: 80.0 % (92 of 115)
and 86.7 % (117 of 135); the striker's eight crouched forward kicks pressed in the crouch start (KickLow), its back
attacks pressed crouched or turning, and the thug's seven punches and kicks pressed crouched after a low block are gone.
The thug's Two Fisted Smash opens with a forward punch that R-Throw turns into a throw when she is in throw range (40 of
its 20-seed starts; the original's keys go through the same input [L]); the throw lands but is not the predicted move, so
it is listed apart. With the lying-target rule narrowed to non-Low first blows (final review (a)): 82.6 % (thug, 90 of
109) and 88.1 % (striker, 119 of 135), both sets — the low techniques now also start against her on the floor, where
some miss. The floor stays 80 %: neither class reaches 90 %. The rest are prediction misses (thug Punch_Cmbo
against her running in and stopping). The misses are mostly a punch started against her as she ran in and then
stopped (the prediction uses her speed of the moment), blows traded at close range, and a few jump and back kicks. Before
the lying-target rule the striker reached 65.4 % (most misses were blows at her on the floor). Tried and not kept: the
coverage without the target radius (ring reach alone, with the lying-target rule) — the thug 79.5 %, the striker 92.0 %,
but six earlier tests and behaviours shift (close-in distances, the four-thug fight). *Retry:* level 1 from save point 4
with three thugs on Konoko, saved mid-fight: a retry and a fresh load stay hash-equal for 600 ticks.

**The ai-check's melee stages (5b-3 Task 11).** Level 1 gains *gang* (Mid_Thug_1, Mid_Thug_2 and Top_Thug_5, MELE 39,
teleported to flags 51, 52 and 54 and set on Konoko standing at flag 53: `hold 0 attackers at most 2 for 1200` — the
new playthrough step counting the scripted AIs whose melee body fights her with an attack or throw playing — holds)
and *throw* (Ambush_Striker_1 teleported to flag 52, Konoko in front of it: `wait thrown 0 within 1200`, a new wait
condition). Konoko presses forward once a second through the gang stage, so she gets up when knocked down (since the
final review low-first techniques also reach a lying target); while `wait thrown` waits she faces the AI fighting her
and presses forward for 3 ticks once a second when she lies (`Playthrough.GetUpTicks`), as a player would — the
striker's low kicks otherwise keep her down, and its throw (P_Front) needs her facing it. After the final review: level
1 `stages 12/12 finished at tick 7320`, both sets (level 2 unchanged). Both sets: level 1 `stages 12/12 finished at tick 7132` (was 10/10 at 5,318; the gang held
for its 1,200 ticks, the striker threw her 519 ticks into its stage), level 2 unchanged (6/6 at 10,826); the level's
script, running longer, now also names two characters that are not present (`missing=character Bay6_Neutral_2,
character WH_Thug_A`), which is not an error.

### 4.3 Dodging fire

Live projectiles and firing spreads (a weapon's spread cone while it fires) are tracked; an AI in a spread's or a
projectile's path dodges after its DodgeReactFrames (20 strikers, 30 thugs, 15 comguys), scaled by the class's
dodge time/weight: RunAwayDodge classes step/roll out of the line, ShootDodge classes face the shooter and keep
firing. A projectile's alert radius also raises nearby AIs' alert.

**As built (5b-4, `FireDodge`; ruling "Dodging fire").** Recomputed every tick for a living, non-passive scripted AI that
is not panicking. Threats: a live particle of a class with AIDodgeRadius > 0, owned by a character it perceives as
hostile (never its own, never a friend's), whose straight path over the next 30 ticks passes within AIDodgeRadius + 3
units of its pelvis; or a hostile weapon firing (`Firing`, `Warmup`) with the AI along the barrel within SpreadLength and
across it within SpreadWidth/2 + along × SpreadSkew + 3 [our reading]. Ours (ruling "Cooldown counts as firing for
dodging"): the Cooldown after a shot counts as firing, and a shooter's shots at most 30 ticks apart are one threat
(`FireDodge.SpreadMemoryTicks`), so a tapped pistol draws a dodge from its second shot; the literal rule (Firing and Warmup,
without a gap) reaches the react frames only with a held automatic, and our player's w1 is semi-automatic (R-SemiAuto).
A particle's threat comes from its shooter (w11's shots have no damage owner); one at rest is none. After DodgeReactFrames × DodgeTimeScale ticks of
one threat (striker 20, thug 30, comguy 15) it reacts once to it (a threat that ended and began again is a new one): RunAwayDodge rolls sideways (crouch + side, if the
class has the side roll from its state) or runs sideways for 30 ticks, to the side away from the line whose ground
`MeleeGround` allows, else the other, else not at all, probed as far as it would go: a roll only with 30 units of ground (measured: 29–30 on real classes), else the sideways run, probed 15 units or its speed × the run's 30 ticks; ShootDodge with a usable gun shoots at the shooter for 90 ticks
(`shoot back <name>`; only in combat, without a forced target, at one still in the world that it perceives), without one as RunAwayDodge. Hand to hand it dodges only with EnableMeleeFireDodge. Never lying,
attacking, reloading, startled, passive or locked into an IgnorePlayer path point. DodgeWeightScale is read but not applied (no evidence how). A projectile
within its AIAlertRadius of an AI that perceives its owner and is not deaf is a danger noise contact, once per particle.
**Measured radii (dodge/alert, AE = vanilla) [D]:** w1 and w2 shots have none, so against the enemies' usual guns only
the firing spread is a threat; w3 20/50, w4 20/50, w5 35/20, w6 0/40, w7 20/60, w8 0/50, w9 60/100 and 40/90, w10 40/60,
w11 25/70.

### 4.4 Alarms

An **alarm console** is a console with the IsAlarm flag (level 1: console 9 only; level 2: 15 of 17) [D]. The alarm
state: path (run) to the console's action marker, use it (its event list runs: ActivateAlarm N alerts alarm group
N, scripts run); give up after 3 failed re-paths; on the way it ignores enemies farther than the ignore distance
(80), fights back if one closer than the attack distance (0 in all profiles) or if it took ≥ the damage threshold
(30) — for the fight timer (360) — then resumes; knocked down → resumes after getting up. Who runs for alarms:
`ai2_doalarm`, the "no gun → alarm" behaviour (CMBT 10 COMGUY, unused in levels 1–4), and Lost = FindAlarm. A
tripped alarm gives every non-passive AI of that group a strong alarm contact on the cause (alert high → pursuit
towards the cause) and runs its alarm script.

As built (5b-2, `ScriptedBrains.NearestAlarm`, `ScriptedBrain.DoAlarm`) [L]: the console of `ai2_doalarm` without an id
(every level's script gives one) and of the lost behaviour FindAlarm is the ready alarm console nearest by route length
within the CMBT's alarm search distance (300; 1000 in CMBT 2); consoles without a route or beyond it are
skipped, equal lengths go to the nearer by line. The run (run mode, then the console's marker) is routed like any
errand; the 1,200-tick give-up stays (5b-4 below for path errors).

As built (5b-4, `AiBrain.TookDamage`, `ScriptedBrain`; ruling "The alarm state"): during a run new knowledge changes only
the alert, whatever the distance (the original turns its head within the ignore distance: no head in ours); nearer than
the attack distance (0 in every profile: never), or once the damage taken on this run reaches the threshold (30; hits
and shots from anyone not friendly and not ignored, added up), it fights that attacker for the fight timer (360 ticks of
its clock). `Alarm`, the path and `AlarmRunning` survive the fight; when the time is up, or its target dies or is lost,
it resumes from where it stands and the damage count restarts. The 1,200-tick give-up does not count the fight. Knocked
down it gets up and runs on. A path error re-plans from where it stands, up to 3 times; the fourth gives up (`nopath
<character> alarm <id> #<point>`), its re-plans 60 ticks apart (ours: a door shut for a moment does not end it). The
give-up clock counts neither a fight-back nor passivity. A console that stops being ready (used, deactivated) ends the run. No-gun and band
RunForAlarm do not start a run again while it fights back.

### 4.5 Difficulty [D: ONGS; L]

| | Easy | Normal | Hard |
|---|---|---|---|
| melee notice × | 0.7 | 1 | 1.4 |
| block chance × | 0.6 | 1 | 1.3 |
| dodge chance × | 0.8 | 1 | 1.5 |
| AI weapon inaccuracy × (the aim cone only; barely felt, below) | 1.2 | 1 | 0.6 |
| enemy health × | 1 | 1 | 1.25 |
| player health × | 1.3 | 1 | 1 |
| UpgradeDifficulty placements | — | — | class swapped to a class of its variant's upgrade (e.g. easy → medium striker); 6 / 5 / 6 / 6 placements in L1–4 (vanilla L1: 0); §1.3 |
| RandomCostume placements | random costume, looks only | random costume, looks only | random class of the variant (ours, §1.3) |

Nothing else (vision, hearing, timers, token count) depends on difficulty.

**Measured (5b-4, final review; striker_easy_1, w2_sap, a standing target, 20 seeds × 900 ticks, flat floor): the accuracy factor hardly changes the damage she
takes.** Damage per second, Easy / Normal / Hard: at 33 units 21.2 / 21.2 / 20.6, at 60 15.2 / 15.7 / 15.8, at 100 10.2 / 10.1 / 10.4, at 150 6.0 / 6.9 / 7.0, at
300 1.6 / 1.6 / 1.5. The factor is applied (`GunAi.AimPoint`; pinned at 150 units): it scales the miss of BestAimingAngle + the group error, under 1.5° for this
class, while w2's emitter cone is 4° + 1° × the class's 3 = 7° on every shot, and that cone sets the hits. Scaling the class's inaccuracy too was tried by the
review (Hard +1–3 %, Easy −5 % at 33 units): not worth it, and no evidence the original did. Nobody should expect Hard to shoot straighter. What separates the
difficulties in a gunfight: Easy's 1.3 × her health (12.3 s against 9.4 s at 33 units), Hard's 1.25 × enemy health and its class upgrades (not measured).

**ONGS layout (measured 5b-1).** In `ONGSgame_settings` (0xF60 bytes, AE = vanilla) the six factors are float[3]
columns (easy, normal, hard) from 0xAB8: notice 0xAB8, block 0xAC4, dodge 0xAD0, weapon inaccuracy 0xADC (OniSplit
"WeaponAccuracyFactors"), enemy health 0xAE8, player health 0xAF4. Play keeps the Normal column (`LevelData.Difficulty`).

**As built (5b-3 Task 9, on milestone 6's `LevelWorld.Difficulty`).** The world plays at one column (milestone 6: the
save slot's, or `--difficulty`; Normal by default). Every melee body takes it when its AI is created
(`MeleeSettings`): the notice chance × melee notice, the dodge chance × dodge, the block roll × block, each capped at
100 (§4.2 "Defence"). The health factors are milestone 6's: the player × player health when she is created, a
character hostile to her × enemy health when it is created, rounded half away from zero [L]. Nothing else in melee
reads the difficulty — not damage, not the weights, not the tokens — so "harder" in the original means enemies that
notice, dodge and block more and last longer, not ones that hit harder or attack more often. Measured (MELE 39, thug):
notice / dodge at damage 30 / block alone Easy 70 / 28 / 15, Normal 100 / 35 / 25, Hard 100 / 52.5 / 32.5; a guard of
200 health has 250 on Hard. The weapon inaccuracy factor scales the scripted AIs' aim cone (5b-4, `GunAi`: BestAimingAngle + the group error; not the emitters' cones or the spread width).


### 4.6 Boss fights (demo D5)

Tags: [D] data, [S] the level scripts, **inferred** from names and uses, **ours** with nothing behind it. Nothing here was compared with the running original. Code: `CombatChoice`, `BossMoves`, `GunAi.Secondary`, `MeleeKit`/`MeleeAi` (BarabasWave).

**Who has them [D].** CMBT 9 Barabbas_TCTF: Barabas in levels 3 and 8. CMBT 11 SuperNinja: `OutroNinja` in level 12 only; the level's other super ninjas are CMBT 0 with whatever gun the script gives. CMBT 13 Mutant_Muro: `MutantMuro` in level 19. Muro himself is CMBT 0 unarmed with MELE 30: plain melee, no special attack exists for his class (`muro_generic` has no thunderbolt animation or particle).

| Behaviour | Band | Built | Source |
|---|---|---|---|
| BarabasShoot | medium, 30–170 | stands and fires w11: beam (fire1; from half its 20 minimum) and from 70 out beam and shell in turn. With no clear line he walks round | modes, minimums, skills [D]; taking turns **ours** |
| BarabasAdvance | long, over 170 | walks in by a route (w11 is Heavy [W]) lobbing shells (fire2) | **inferred** from the name |
| BarabasMelee | short, under 30 | hand to hand, MELE 23 (level 3) or 25 (level 8), cannon in hand; Sonic Stomp | [D] |
| MuroThunderbolt | long, over 120 | stands and plays `MUTCOMthunderbolt_start`, 30 ticks of `_idle`, `_stop`, then 240 ticks' rest in which he closes in | animations, particle, damage [D]; the 30 and 240 **ours** |
| MutantMuroMelee | under 120 | hand to hand, MELE 31 | [D] |
| SuperNinjaFireball | long, over 90 | `NINCOMfireball`, one per 180 ticks, closing in between | [D]; the 180 **ours** |
| SuperNinjaAdvance | medium, 40–90 | teleport: `NINCOMteleport_in` 31 ticks, moved, `_out` 31 ticks, as level 12's cutscenes play them [S], one per 300 ticks, landing 25 units from her, behind her if it can, on a floor in her sight | that it teleports **inferred**; landing and 300 **ours** |
| SuperNinjaMelee | short, under 40 | hand to hand, MELE 28 | [D] |

**The attacks' numbers [D].** Beam `w12_ba2_p01`: 2–8 a particle, 25 particles a second for 0.71 s (18 particles: the first at the Start, R-EmitFirst; weapons.md §7), cost 3 cells. Shell `w11_ba1_p01`: blast 12–30, radius 20. Sonic Stomp (`BARABkick_heavy`, the BarabasWave maneuver, within its MaxRange): blow 20 and `barwave_e01`'s blast 15–20, radius 70. Thunderbolt: one homing bolt `w13_muro_p01` per idle loop, 15 damage, stun 20, knockback −4.5: it pulls her in (sound `muro_tractor`). Fireball `w10_sni_p01`: homing, 40–60 blast, radius 15, lives 15–45 s. Mutant's Butt Slam (BarabasWave on `MUTCOMkick_heavy`): `murowave_e01`. A damaging particle attached by an animation emits on its next tick (particles.md R-EmitFirst, the original's rule since play-through 3; before it our own R-AnimEmit did this for these particles alone); `w13_muro_e01` is attached for 7 frames in 10 at a 7.5-tick interval and could never fire otherwise.

**BarabasWave.** The maneuver is the class's heavy kick from the crouch start (its P0, MaxRange, is the range it is used within; beyond it the technique ends): both techniques that use it (Sonic Stomp, Butt Slam) crouch first and both animations carry the wave [D].

**Scripts [S].** Level 3: Barabus is Unkillable with Defeated `rocket` (no boss shield): at 1 health the jet scene runs (`BARABstunned`, `BARABrocket`, `BARABlev3_rocket`) and he is deleted, opening the floor volumes. Level 8: `chr_boss_shield`, Die `final`, which wins. Level 12: OutroNinja boss shield, Unkillable, Defeated `outro`. Level 19: Muro 500 health, boss shield, Die `check_death2` → `Outro`; or Mutant Muro, boss shield, Die `Outro`.

**His jet return [D, S].** Level 8 has five trigger volumes (`BarabasNorth`, `BarabasSouth`, `BarabasEast`, `BarabasWest`, `BarabasSouth_copy`) in a ring about 115 units under the roof, team mask FFFFFF04, Y 623–654: the height at which a fall from the roof (756) has hurt but not killed (lethal from 135, R-FallDamage). Entering one runs its function: `playback` to its film, `ai2_barabbas_retrievegun`, `chr_envanim` and `BARABnorth` (or the side's: the jet, Invulnerable, in the rifle varient). So he comes back from going over the edge, cannon in hand; `boss8jet.txt` runs it. `ai2_barabbas_retrievegun` is called nowhere else. **Inferred**: the command brings his own cannon from wherever it lies (his dropped w11 never fades, NoFade); held already or carried off by someone: nothing. Level 3 has no such volumes: there his jet is the `rocket` scene only.

**R-BarabasHeal (playtest 4).** The user remembers him healing when left alone. What the data has [D]: `BARABpowerup_start` (40 frames, Standing to Powerup) and `BARABpowerup` (the 124-frame loop, state Powerup), type Powerup, in no other class; the loop attaches ONCP `powerup` (`powerup_e01`, ambient sound `barab_recharge`) over frames 1 to 468; his class has HypoRegenerationRate 6. What it lacks: no script, placement, MELE move or CMBT field sets the animations off, no ONCC or CHAR field regenerates, level 3's and 8's BSL never set his health. The sound's name says recharge, which could as well mean his gun, but he has InfiniteAmmo. **That it heals, and when, is ours**: inferred from the user's memory and the unused animation. Built (`BossMoves.Powerup`, `Fight`): in a fight, hurt, not defeated, on the floor, standing and not mid-attack or mid-shot, when no blow, block or shot has reached him for `HealQuietTicks` 600 (10 s, ours) and `HealRestTicks` 600 (10 s, ours) after the last power-up: he stands, faces her and plays it for at most 468 ticks (the particle's range [D]), 1 point per `Fighter.HypoTicks` 6 [D] (78 points a power-up), never over his maximum. Any blow, block or shot ends it and starts the quiet again; an ordinary reaction takes over and he can be hit as usual (no invulnerable frames [D]). Never once `Defeated` has fired (level 3's `rocket` at 1 health) and never out of a fight. It cannot stop a fight: a blow every 2 s means he never starts, and at worst he gains 78 points per 18 s while left alone. The numbers are for a feel test.

**What the data has and nothing uses.**
- `MUTCOMcrouch_bk` with `w14_muro_e01` (body lightning, no damage in its particles): no MELE move asks for it. `NinjaInvisible`: no animation. `CantTouchThis` (ONCC, `mutantmuro` alone): the name is all there is; read nowhere.
- `ai2_boss_battle` stays unread (§3.2): the script's own comment says it sets target selection for the group battle, and no file says how.

A class's forward throw that ends in state LieBack (`STRCOMthrow_fw`, used by the striker classes and Barabas) is a fallen state with get-ups (`Group`): without that, he lay there for the rest of the fight.

## 5. Navigation [L, D]

**Data.** Each level's BNVs (AKVA, 0x74 bytes; `collision.md` §3) carry a **pathfinding grid** in the `.raw`:
X × Z cells of 4 units, a grid origin offset (−2, −2 cells) on the BNV's bounding box, compressed one byte per run
(low 4 bits = cell type, high 4 bits = run length 1–15, or 0 = the next byte is the length). Cell types and their
path cost: clear 1, near wall 2, border 1–4 (2.5, 3, 5, 10), semi-passable 3.5, stairs 20, danger 400, impassable
1000. Ghost quads (AKAA) connect BNVs; doors sit on connections.

**Layouts [D, L; decoder `Formats/Templates/Akva.cs`, `Formats/Domain/LevelNavigation.cs`].** AKVA node (offsets in
the 0x74-byte element): 0x00 BSP root (AKBP), 0x04 own index, 0x08/0x0C first/end side (AKBA, end exclusive),
0x10/0x14 child/next BNV (−1 in level 1; a few in levels 2–4), 0x18 runtime (−1), 0x1C/0x20 grid X/Z cells,
0x24 grid offset in the level `.raw`, 0x28 compressed size (0 = no grid), 0x2C cell size (4.0), 0x30/0x3C box
min/max, 0x48/0x4A int16 grid origin offset X/Z (−2/−2 everywhere), 0x4C parent (= own index), 0x50–0x58 debug
fields (0), 0x5C flags, 0x60 stair plane (a, b, c, d; zero unless stairs), 0x70 stair height. Flags: 0x1 stairs
(straight stair or ramp), 0x2 spiral stairs, 0x4 room (a node of the path graph; every BNV of levels 1–4), 0x8 no
AI, 0x10 simple pathfinding (no grid; level 4's one 0x14 BNV). Grid size = floor(box extent / 4) + 1 + 2 × 2 on X
and on Z (every grid of levels 1–4). Cell types in the data's numbering: 0 clear, 1 near wall, 2 border1,
3 border2, 4 semi-passable, 5 border3, 6 border4, 7 stairs, 8 danger, 9 impassable (costs in that order 1, 2,
2.5, 3, 3.5, 5, 10, 20, 400, 1000); cell (x, z) is byte z × X + x after expansion; a run byte's length byte allows
runs up to 255. AKBA side (28 bytes): PLEA plane (bit 31 = reversed), first/end adjacency (AKAA, end exclusive),
four more ints (zero in AE; vanilla fills them, not needed). AKAA (12 bytes): the BNV on the other side, the ghost
quad, flags (0 everywhere). Every AKAA entry belongs to exactly one side; the room graph is: room → its sides →
their adjacencies → (other room, quad).

**How the grids were made [L].** A grid starts as danger (no floor), floor quads of the volume (normal y ≥ 0.5,
within the box's height) are drawn clear, AI-danger / AI-impassable quads over them, then every colliding wall
quad whose base is less than 20 units above the volume's floor is drawn along its base edge as an impassable line
with semi-passable anti-aliasing (curbs under 4 units are skipped), stair outlets (StairsUp/Down quads) as stairs,
and finally clear cells next to danger become border 4 → 1 (four rings) and clear cells next to semi-passable
become near wall. A stair volume is not rasterised: it gets one clear band between its two outlets, stretched
about four cells past each, the rest danger with border rings. Corners are rounded to the nearest cell centre.

**Measured [D] (levels 1–4, AE = vanilla).** Connections by quad: L1 528 = 106 plain ghost, 258 door frame (Ghost
+ DoorFrame), 164 stair outlet; L2 138 = 28 / 74 / 36; L3 691 = 358 / 204 / 129; L4 440 = 340 / 44 / 56. They come
in pairs (A → B and B → A through the same quad) except one in level 3. Door-frame connections are door*ways*: L1
has 129 door-frame quads but 97 DOOR objects; 87 doors sit within 20 units of a door-frame connection (the other 10
are on no connection at all: dummy doors on walls); 87 of the 129 frames have a door (L2 25/27 doors, L3 53/56, L4
14/14). Stair rooms: L1 41 (40.6% of their cells clear), L2 9 (5.1%; 6 of the 9 have no clear cell at all: a
narrow band is all border cells), L3 32 (39.5%; 14 without a clear cell), L4 14 (19.2%); their grids hold no wall cells; every clear stair
cell lies over a walkable triangle (L4 92.4%) and under the stair plane within the room's height.

### Alignment [D] (`onitool nav-align <level> [--scan]`)

Probes per cell of every non-stair room, against our own collision data: a wall box (the cell's 4 × 4 footprint,
4–20 units above the room floor) against the colliding non-walkable triangles, and a vertical floor probe at the
cell centre against walkable triangles. Scanning offsets of −4…4 units on X and Z, **the best offset is the same on
every level: cell (x, z) is centred on origin + (x, z) × 4**, origin = box min − 8 (i.e. the origin is the centre of
cell 0, matching the generator's rounding). The original's runtime world↔grid conversion puts cell centres half a
cell further along +X/+Z [L], which scores clearly worse (table: ours / the runtime's):

| | impassable cells blocked | impassable with a wall within one cell | clear cells free and on floor | danger cells without floor | near-wall cells blocked |
|---|---|---|---|---|---|
| L1 | 84.1% / 65.5% (of 45,013) | 93.1% | 100% / 100% (228,810) | 97.5% / 89.0% (21,513) | 0.0% / 0.7% |
| L2 | 85.9% / 69.7% (15,240) | 96.8% | 100% / 99.9% (48,544) | 86.9% / 86.8% (6,287) | 0.0% / 0.8% |
| L3 | 92.1% / 69.2% (48,612) | 95.8% | 100% / 99.9% (336,398) | 91.3% / 90.7% (27,466) | 0.0% / 0.6% |
| L4 | 96.2% / 64.9% (24,390) | 99.1% | 100% / 99.5% (381,014) | 97.1% / 95.4% (12,187) | 0.1% / 0.6% |

Clear cells are never in a wall and always over a floor at either offset (the wall lines are drawn with a ring of
semi-passable and near-wall cells), so the offset shows in the impassable and danger columns. The 1–7% of impassable
cells with no wall within a cell (L1 3,099, L2 492, L3 2,034, L4 219) are mostly designer no-go marks: quads with the
AI-impassable flag 0x10000000 (L1 1,396 such quads, L2 773, L3 637, L4 763; AI-danger 0x20000 only 5 in L4) cover
97.6% / 80.7% / 40.6% / 57.1% of them; the rest are sloped quads and walls outside the probe's height band. Level 1's
start hall shows such a line across its floor in the view (no visible wall there). **Rule (R-NavGrid):** use
`NavGrid.CellCentre`/`TryCellAt` (nearest centre); grids are static, so 5b-2 must overlay doors and script-group
state (hidden/shown quads) dynamically. Stair rooms map by their stair plane (height = −(a x + c z + d) / b);
their band starts and ends at the outlets, which the neighbouring rooms mark as stairs cells (2,299 cells in level 1).
Screenshots: viewer `--nav-grid` / Shift+F9 (README).

| | BNVs | flags (room 0x4 / +sloped 0x1) | grids decoded | cells | largest grid | AKAA | clear / impassable / danger % |
|---|---|---|---|---|---|---|---|
| L1 | 240 | 199 / 41 | 240 (all exact) | 385,714 | 16,940 | 528 | 60.9 / 11.7 / 6.2 |
| L2 | 70 | 61 / 9 | 70 | 97,792 | 3,400 | 138 | 49.7 / 15.6 / 7.0 |
| L3 | 286 | 254 / 32 | 286 | 529,808 | 26,562 | 691 | 64.4 / 9.2 / 5.7 |
| L4 | 167 | 152 / 14, one 0x14 (grid-less) | 166 | 481,231 | 16,377 | 440 | 79.5 / 5.1 / 2.9 |

**Algorithm.** Two levels: (1) a graph search over BNVs connected through ghost quads (straight-line cost into
the first connection, precomputed costs through each room), refusing doors the character cannot open (locked, unless it is opening or open: R-OpenDoorLets, ours, play-through 5 — level 14's `closethedoor` locks door 36 while it is open behind the first ambusher out, and the second, refused a route, stayed behind it for good, so `ambush_counter` never reached 0 and the door stayed locked); such an open door also stays open while an AI fights her through it, R-LockedDoorKeepsFight, level-objects.md §2);
(2) within each room on the way, A* over the room's grid with the cell costs above, plus a **dynamic overlay** of
characters, objects and doors refreshed three times a second; then local steering with short grid ray checks that
avoids other characters (a character may be walked through only by friends who are idle). Stairs are sloped BNVs.
There are **no jumps, ladders or drops** in AI pathfinding (the class jump fields are unused); AIs reach other
heights only by stairs/ramps. Doors on the route are opened by walking into them. A point that cannot be reached
counts a path error; (patrol) four errors skip the point. The CHAR no-path script is never run (5b-4: decided, original): the engine has a
runner for it (once per life, like the alarm and combat scripts) but nothing ever asks for it [L]; no character of
levels 1–4 has one (level 9's `sniper1` names `hurt_sniper1`), and ours does not run it either. The same
graph measures sound paths (§2.2) and pursuit distances.

**Volumes [D, L] (decoder `Akbp`/`Plea`, `NavVolumes`).** AKEV 0x38 links AKBP, the BSP nodes of the BNVs (a
uint16 count at 0x1E; 12-byte nodes at 0x20: a PLEA plane index with bit 31 = reversed, then the inner and the outer
child, 0xFFFFFFFF = none); AKEV 0x0C links PLEA (count at 0x1C; a, b, c, d floats from 0x20). A BNV's AKVA field 0x00 is
its root. A point lies in the BNV when walking from the root ends on an inner side: at each node the point's plane value
(a x + b y + c z + d, negated for a reversed index) at most 0 goes to the inner child, above 0 to the outer child; no
inner child means inside, no outer child outside, rejected by that plane [L]. Every room of levels 1–4, 6, 8–14, 18 and
19 has a root (BSP nodes: L1 1,440, L2 465, L3 1,732, L4 1,005). Level 1's first rooms are axis boxes written as a
chain of six planes. Stair-room planes grow upwards (b > 0): 0 on the stair floor, the stair height at the top of the
band; the walkable stair floor is the plane (levels 1–4: within 4.4 units).

**Doors on connections [L, D] (`NavGraph`).** The original links each connection to the first door, in object order,
whose position lies within half the connection's floor-edge width (measured flat) of the edge's midpoint (measured in
3-D) and that still has room for it: a door keeps one connection per direction, two in all; a further connection
replaces a kept one only when it is clearly (10 %) nearer, or about as near (within 10 %) and narrower, or about as near
and as wide and the reverse of the door's other one, and a replaced connection keeps its door link. Any connection
kind qualifies, so a door standing within half the width of a wide open ghost quad also guards it, one way only.
Routing asks only "which door is on this connection": a door frame without a door is open, a door on no connection is
ignored. Measured (both sets): L1 87 of 97 doors on connections (10 on none), 178 connections with a door (174 in door
frames, 4 wide ghost quads, one way each: 140→209, 147→209, 154→208, 161→208), 87 of the 129 door-frame quads with
a door; L2 25 of 27 doors, 53 connections (3 wide ghosts: 3→4 door 3, 4→5 and 5→4 door 2), 25 of 37 frames; L3 52 of
56 doors, 107 connections (11→13 and 13→11 door 48), 53 of 102 frames (one frame one way, 170→174 door 5); L4 14 of
14 doors, 30 connections (62→75 door 12, 65→72 door 13), 14 of 22 frames.

**Room location [L, D] (`NavLocator`).** The original finds a character's room from its pathfinding location (the feet
0.5 units up) [L]: among the BNVs near the point, one the point lies in (by its BSP) counts, and so does one it lies
less than 5 units outside of through a wall-like plane (normal less than 0.5 vertical), never one it lies outside of
through a floor or ceiling, never one whose box floor is more than 5 units above it, and a straight-stair BNV only
while the point's stair-plane value lies between 0 and the stair height. An inside BNV beats an outside one, a stair
BNV beats another, then the smaller sum of the outside distance and the height above the box floor; equal sums go to
the smaller box. Ours on top: a point no BNV holds (grids draw some floor just outside their non-box volumes) goes to a
room whose box (1-unit slack) holds it, whose floor is at most 8 above and 40 below it and whose grid cell there is
neither danger nor impassable. Measured on every clear cell centre inside its room's box, at that room's floor (both
sets): L1 99.33% locate to their own room, 100% to a room whose grid walks there (overlapping rooms: both grids draw
that floor), none unlocated; L2 97.21% / 99.998% (1 cell); L3 99.37% / 99.97% (86 cells of room 16 fall into the stair
band of room 283); L4 98.62% / 99.99%. Levels 1–2: every move point of the job and `ai2_dopath` paths (104 and 80),
every console marker (21 and 17) and every placement locate, except level 1's griffin, shinatama and kerr, placed in
no room 260 units below the level.

**Manual doors and AIs [L].** An AI following a route opens the door on the connection it is about to cross by
walking up to it: once within the door's activation radius it opens the door if it may (locks, jams and the OneWay
side as for anyone), whether or not the door is Manual; no use key, no facing test. For routing, the graph refuses
only doors the AI may not open. Only casual local movement (combat manoeuvring outside a route) treats a closed
Manual door as an obstacle.

**Other levels [D].** Levels 6, 8–14, 18 and 19 decode completely on both sets (318, 261, 314, 177, 151, 268, 28,
149, 258 and 237 rooms; every room with a grid and a BSP; connections paired except 2 in level 12), so the 5a
fallback for "no navigation" is needed only for levels whose data fails to load.

**Dynamic overlay [L, D] (`NavSystem`, `LevelWorld.Nav`, stepped right after the doors).** The original refreshes its
overlay three times a second [L]; ours every 20 ticks and at once on events. Doors: whether a route may cross a
connection is read live (`NavPlanner.DoorLets`); a change of it (a lock or unlock event at once, a jam, which raises no
event, at the next refresh) bumps the overlay version once and marks the rooms on both sides of the door's
connections; a door opening or closing changes no route (a closed door an AI may open is crossed by walking up to it).
Sound reads `NavPlanner.SoundThrough` live. Characters: at each refresh every living, colliding character stamps the
cells of its located room within its radius + 2 of its feet; a grid search skips the cells stamped by others, except
the asker's combat or pursuit target and friends that were walking; stamps do not bump the version (walkers would
re-plan every refresh; a character in the way is met by avoidance). Pieces: a script group or glass pane gets a
footprint on a room's grid where its character-colliding triangles stand on that room's floor (their lowest point
within 4 units of it, their highest more than 4 above it), the cells closer than half a cell to them; while the piece
is solid the baked cells stand (the generator drew the piece: 102 of level 1's 103 footprint cells are impassable in
the data); hidden (`env_show g 0`) or broken, its cells take the cheapest type of their other neighbours in the grid
the planner searches (`GridFor`), polled every tick. Measured (both sets): level 1 4 of 19 groups (201, 2010, 2011,
2012), no pane, 103 cells (102 impassable in the data); level 2 none (its 30 panes are windows over sills); level 3 1
of 5 groups (778) and 6 of 102 panes, 10 piece-room pairs, 105 cells (105); level 4 no group, 2 of 50 panes, 6 pairs,
41 cells (41). **R-SealedConnection** (play-through 6, ours; the original's rule is not known: our copy of the source has
none of the pathfinder): a connection whose floor edge (but 3 units at each end; points every unit) is covered all along,
within 1.5 units flat, by standing triangles of pieces that have a footprint in one of its two rooms is closed to routes
(`NavSystem.MayCross`, read live like a door) while every point has a solid one; the pieces' footprints bump those rooms
when they switch. The baked grid already blocks the cells on both sides of such a piece, but the room graph crossed the
connection, so the walker ran into it (a wall run, then `nopath`). Measured (both sets, every level): two places, level
13's group 1010 (the wall `bring_the_wall` raises behind her) and level 18's group 1010, the invisible force field
across the doorway of Griffin's booth in the zombie fight, which the `Zom` cutscene drops (`env_show 1010 0`); there
ZomGrif (ignoring the player, but hearing the turrets' ownerless gunshots, R-TurretNoise) pursued into the field. With the
rule his pursuit has no route: he stays in the booth and looks toward the noise. Test:
`NavRealDataTests.Level_18s_force_field_seals_griffins_booth_until_the_script_drops_it`. Budget: 6,000 grid-cell expansions per tick for all characters; a search that would start with the
budget spent, or while older requests wait, is queued and served from the next tick in (request tick, id) order, one
search past the budget at most; a request not asked again for a tick is dropped, and so are a deleted or revived
character's. Building it takes 1–12 ms and 0.2–1.9 MB per level (levels 1–4). A level without navigation is not
available: characters walk straight, with one warning per level.

**Doors and other characters on the move (5b-2, `NavMover`) [L].** Doors: approaching a crossing whose door is closed
(its wait point within 20 units, or within the door's activation radius), the walker goes to the door's wait point
(on its side, in line with the connection's midpoint, half the door quads' thickness + its radius + 3 from the door
plane, capped at the activation radius − 1), walking the last 10 units, and stands facing the door until it is no
longer closed (proximity opens it; a Manual door it opens itself within the radius); a door it may no longer open (a
lock or jam meanwhile) or a wait over 240 ticks is one path error (`DoorShut`) and the walker re-plans without that
door (`NavSystem.Shun`, until its next path point). A lock seen by the overlay re-plans first (the version), so a
locked door with another way round costs no error; without one the plan fails (`NoRoute`). Avoidance: §9 "local
steering" as built; a yielding walker re-plans with the blocker stamped at once (`NavSystem.Stamp`); its combat or
pursuit target (`NavMover.Ignore`, set by the pursuit errand) is neither avoided nor stamped for it.

**As built (5b-2): cost and determinism [D] (`NavRealDataTests`, `NavOverlayTests`, `CheckpointTests`,
`AiRealDataTests`).** The budget stays 6,000 grid cells per tick. Thirty walkers asking in one tick for searches of
about 1,275 cells each are served in id order over five ticks (6, 7, 7, 6, 4 a tick; 6,325–6,874 cells spent in a full
tick: one search past the budget at most). Level 2's 38 AIs on a flat floor with the real navigation, all sent across
the level at once (after a warm-up: the JIT's first burst costs about 11 ms once): their 38 graph plans take 0.5–0.8 ms
together, the brains' phase a median of 0.34–0.37 ms per tick and at worst 2.9–5.5 ms on the burst tick (run alone,
under heavy foreign CPU load; inside the parallel test suite the worst exceeds 100 ms, so the test asserts the median,
under 1 ms, and the cells, not the worst);
at most 4 requests queue and the budget is overrun by at most 64 cells. Level 3 (64 AIs, grids up to 26,562 cells),
each sent to the placement farthest from it: at most 6,440 cells in a tick, 2 ticks over the budget, at most 6
queued, brains' phase median 0.63–0.64 ms. Levels 1 (save point 5) and 2 with scripts and every placement spawned on a
flat floor hash alike over 3,000 ticks in two runs while 36 and 23 AIs walk routes. A retry while one AI waits at a
closed door, others walk routes and the rest are queued equals a fresh load at that save point for 600 ticks.
Windowed `--script-check=10 --settle=300` with scripts and AI: levels 1–4 at 120 / 120 / 120 / 120 FPS (AE) and 120 /
119 / 120 / 120 (vanilla).

**As built (5b-2): the checks [D] (`scripts/ai-check.sh`, `scripts/playthrough-check.sh`).** The ai-check's scenario
files gain navigation stages, checked with the step `wait route CHARACTER done|nopath` (done: the AI walks no order any
more and no `nopath` line named it since the wait began). Level 1: *around the crates* (`Final_Thug_1` from flag 51 to
flag 52, one room, 139 units apart with a crate stack between: about 180 units walked), *up the stairs*
(`Final_Thug_2` from flag 68 through stair rooms to flag 70, 50 units higher), *alarm run* (`Bay6_Striker_1b` runs from
its placement through 13 rooms and doors 110 and 88 to alarm console 9, activated first, and uses it: `open_warehouse`
runs about 830 ticks later); the 5b-1/Task 7 stages already chase through door 16 unlocked and stop at it locked.
Level 2: the alarm stage now unlocks door 11 before spawning `hall_striker_2`, as the level does (its ambush path leads
through the door; behind it locked, the first point had no route); *the partner cops' paths* walks the legs 5a skipped
as stuck (`partner_1` #1 to flag 22 and #2 to flag 113, `partner_2` #1 to flag 21 and #2 to flag 26, at a walk: the
route to flag 113 crosses six rooms) after unlocking door 3 as the level's `door_1` would (locked, it closes the
one-way ghost from room 3 to room 4 and the cops' job leg back to flag 22 has no route). Both checks fail on any
`unstick`, `nopath` or `wallrun` line outside an allow-list kept in the script with its reason; each holds one line,
`nopath Alarm_Bay4_Striker_2 Alarm_Bay4_Striker_2 #1`: the alarm cutscene (`alarm_trig`) spawns that striker while door
73 is still locked (the level unlocks it in `unlock5` / `unlock_alarm`), its job's first point lies beyond the door,
so the point is skipped after four path errors before the level sends it at Konoko, as the original would. The
script-check only prints its lines: levels 1–2 print none but vanilla level 2's `nopath partner_cop_1 partner_1 #1`
(the same door 3: the unattended run never reaches `door_1`).

**What 5a lacks.** Straight lines with wall sliding and a 120-tick unstick skip (37% of level 1's and 52% of
level 2's path legs cross geometry, `scripted-characters.md` §14); no rooms, no grid, no doors in routing, no
character avoidance, no path distance for hearing or pursuit limits. The playthrough's unstick set (level 1
`Alarm_Bay4_Striker_1/2`; level 2 `partner_cop_1/2`) is the first test set; the ai-check adds level 1
`Bay1_Thug_1 pursuit #1` (a pursuit stopped by a locked door) and level 2 `hall_striker_2 hall_ambush_1 #1`.

## 6. What our code has today (5b-2, `src/OniNextgen.Simulation`)

- `Ai/`: the AI-noise channel and its emitters (`AiNoise.cs`), vision (`AiVision.cs`), knowledge and alert
  (`AiKnowledge.cs`, `AiAlert.cs`), hearing (`AiHearing.cs`), the per-character profile (`AiProfile.cs`: class AI block,
  CMBT profile, CHAR alert, pursuit, lost behaviour, alarm groups, flags, seed), the state machine (`AiBrain.cs`: job,
  glance, pursuit, combat, alarm) and the Perception phase (`AiSystem.cs`).
- `Level/ScriptedBrain.cs`: the body: job + current path, passive, ignore-player, forced target (`ai2_attack`: the AI's),
  alarm run (5a stand-in); it carries out its `AiBrain`'s decisions (pursuit errands, turns, combat against the AI's
  one target). The 5a nearest-hostile trigger (300 units, R-ClearLine) is gone. Since 5b-3 its combat is the melee
  switch (`Ai/Combat/MeleeSwitch.cs`), then the sparring brain's armed part or the melee body `Ai/Combat/MeleeAi.cs`
  with the MELE profile, the attack tokens (`MeleeTokens`, `CombatWorld.MeleeTokens`) and the block roll (§4.1 "The
  combat body").
- `SparringBrain.cs`: melee picks single moves/combos of its class by reach, blocks by an aggression setting;
  armed: R-AIWeapon (prediction, skill error, bursts, reload, pickup when standing next to a gun). No MELE/CMBT
  data, no tokens, no difficulty factors. The sandbox partners and the duel and range checks use all of it; scripted
  AIs only its armed part (`ThinkArmed`, until 5b-4).
- `Level/PathFollower.cs`: PATR semantics; since 5b-2 every move steps a `NavMover`; the straight 5a mover with its
  unstick rule only where there is no navigation (or the start lies outside every room).
- `Nav/` (5b-2, §5): `NavGraph` (rooms, connections, door links), `NavLocator` (BSP room location), `RoomGridSearch`
  (A* over one grid, smoothing), `NavPlanner` (routes, path distances, sound fields), `NavSystem` (`LevelWorld.Nav`:
  overlay, budget, queue) and `NavMover` (following, doors, avoidance, path errors); hearing and pursuit use path
  distances; `ai2_movetoflag`, alarm runs and FindAlarm route; the F11 overlay and Shift+F9 view draw routes and the
  live overlay.
- `Sound/SoundState.cs`: `Callout` cues for the AIs' lines (§9); the audio-radius `SoundEvent`s are not what AIs hear
  (they use `AiNoiseChannel`, §2.2).
- `Presentation/AwarenessMarks.cs` and the game's `HudMarks`/`AiDebugOverlay`: the "?"/"!" marks over enemies (setting
  `awareness_indicator`) and the F11 / `--ai-debug` overlay (cones, noise rings, alert · state · contact · clock).
- `Level/Playthrough.cs`: the steps `wait aware` and `hold` of the ai-check (§2.4).
- MELE decoded into `LevelData.MeleeProfiles`, resolved per AI (`AiProfile.Melee`), compiled per class (`MeleeKit`)
  and fought with by every scripted AI's melee body (`Ai/Combat/`, 5b-3, §4.2); the melee bodies and the attack tokens
  are in the state hash; the L labels and the F11 overlay show a melee line (`melee: Punch_Cmbo #2 · token · blocked`:
  technique and move, token, last reaction) while an AI fights hand to hand. The ONGS difficulty factors are applied
  (§4.5: melee chances, health, the AI's aim).
- 5b-4: the gunman's body (`GunAi`: R-AIWeapon, FiringCharge, Stare, the line of fire `GunSafety`, the wild shot, the
  difficulty's aim; `CombatBands`, `CombatChoice`), target switching and the lost-contact delay (`AiBrain`), the no-gun
  chain (`GunSearch`, `ScriptedBrain.NoGun`, the retreat, the out-of-ammo script), dodging (`FireDodge`) and the alarm
  state (`AiBrain.TookDamage`, `ScriptedBrain`); all in the state hash; the labels and the overlay show a gun line. Read
  but unused: DodgeWeightScale, ThrowDanger.
- Registered `ai2_*`: spawn, dopath, setjobstate, setmovementmode, makeignoreplayer, passive/allpassive, doalarm,
  attack, takecontrol, active/inactive, tripalarm, setalert, lookatchar (5b-1), movetoflag (5b-2); kill, followme,
  lookatme, makeblind, makedeaf, makeaware, forget, idle, neutralbehavior (D3, §3.2), barabbas_retrievegun (D5, §4.6).

## 7. Rules for implementation (proposed)

- **R-Profiles:** read CMBT and MELE from level0 by id (0 is a profile; −1 none); unknown combat id → the built-in
  defaults of §1. Class swaps follow §1.3: UpgradeDifficulty on Hard only, RandomCostume on every difficulty (ours: looks only on
  Easy and Normal, the whole class on Hard), and the default-melee rule.
- **R-Vision:** §2.1 exactly: eye position, view axis = aim direction or facing, cone numbers from the class,
  three-point LOS against level geometry skipping transparent/invisible/broken-glass quads and characters,
  checked on the staggered cycle (59 ticks; 4 / 15 / 15 when startled / pursuing / glancing). Deterministic (no
  randomness in vision).
- **R-Hearing:** an AI-noise channel separate from audio: footsteps from the impact-effect AI entries by floor
  material at each footstep marker; crouch move/slide 60 and taunt 150 at mid-animation; melee hit 150 × weight; throw
  150; weapon fire by ONWC AI radius; projectile impacts by their impact entry; the 120 gun-hit shout. Heard if in
  radius × acuity and (clear line or a room-graph path ≤ radius; closed doors pass gunfire only, ×2 length).
  6 unimportant noises in 240 ticks → interesting.
- **R-Knowledge / R-Alert:** contacts, strengths, priorities, decay and alert transitions of §2.3, with the class
  timers; Omniscient never decays; `ai2_attack` = forced target; `ai2_setalert` sets the level.
- **R-Investigate:** glance durations, investigate threshold, pursuit modes with Wait/Move/Hunt = stand still
  (original) — see decision D5; GoTo stop 12 units, look 600 ticks, lost → job / keep looking / alarm.
- **R-Startle:** the four startle animations, conditions of §2.3, startle and alert vocalisations from the class
  table (probabilities in the class sound constants).
- **R-Combat:** bands, behaviours, melee switch, no-gun chain (gun search 30–200 with GoForGunChance rolled once per
  combat; then melee / retreat / alarm), friend-safe LOS, target switching, lost-contact timing with the "current
  position" pursuit start, dead-target timers and taunt. As built (5b-4): §4.1.
- **R-MeleeAI:** MELE techniques compiled against the class's TRAC (as built: §4.2 "Compiling a profile"); weight =
  base × guard multiplier × direction × connect × (1 − repeat penalty), skipping repeat delays, aborted techniques
  (60 ticks) and token-less damaging ones (as built: §4.2 "Choosing a technique"); carried out move by move through
  the player's inputs, local moves only on walkable ground (§4.2 "Carrying out a technique"); reactions by notice →
  dodge → block chances × difficulty, once per opponent attack, plus a block roll on every blockable hit (§4.2
  "Defence"); dazed time from the class (the profile's is never used [L]), then a get-up technique or forwards (§4.2
  "Down and up"). 2 attack tokens per target (180 ticks, ±10/−6 per damage point, passed on when they run out and
  someone waits); the others choose spacing techniques weighed by distance and by the other attackers' angles (§4.2
  "Tokens and spacing").
- **R-Dodge:** projectile and firing-spread dodging after DodgeReactFrames by the class's dodge flags. As built (5b-4): §4.3.
- **R-Alarm:** IsAlarm consoles, alarm state with ignore / attack / damage-threshold / fight-timer rules, 3 re-path
  attempts; ActivateAlarm events and `ai2_tripalarm group [chr]` alert the group's AIs (strong alarm contact on the
  cause, alert high). As built (5b-4): §4.4.
- **R-Panic:** non-combatants panic on the CMBT timers; no blocking while panicking.
- **R-Nav (as built in 5b-2, §5):** two-level path finding: a route over the room graph (rooms located by their BSP;
  doors the character may not open refused, the OneWay side judged from the source room) refined lazily room by room
  by A* over the room's grid with the cell costs (impassable cells only on a retry), smoothed by grid rays; a dynamic
  overlay of doors (live), characters (stamps every 20 ticks) and switched pieces; a budget of 6,000 grid cells per
  tick served in (request tick, id) order; following with waypoints, door waits, local avoidance and re-plans by the
  four triggers; four path errors skip a point (`nopath`), a pursuit ends at its first, an alarm run re-plans three times (5b-4). Path distances
  serve hearing and pursuit limits and the alarm console choice. No jumps. The straight 5a mover with its unstick rule
  only without navigation or from outside every room, logged.
- **R-Difficulty:** ONGS factors of §4.5; normal = ×1. As built (milestone 6 + 5b-3): the world's column scales every
  melee AI's notice, dodge and block chances (capped at 100) and, at creation, the player's and her enemies' health;
  nothing else (damage, weights, tokens) depends on it. As built (5b-4, §4.5): the weapon inaccuracy factor scales the scripted AIs' aim cone.

## 8. Test oracles [D]

- 5b-4: CMBT 2 and 6 medium range 200; GoForGunChance / RunPickupChance 30/40 thugs and easy strikers, 50/35 comguys; ONGS weapon
  inaccuracy 1.2 / 1 / 0.6; striker_easy_1 w2_sap aim miss at 150 units 4.23 / 3.55 / 2.20; dodge react ticks striker 20, thug 30,
  comguy 15, one dodge each per burst series at 60 units (`GunScenarioTests`).
- Shot particles' AI radii, dodge/alert: w1, w2 none; w3 20/50, w4 20/50, w5 35/20, w6 0/40, w7 20/60, w8 0/50,
  w9 60/100 and 40/90, w10 40/60, w11 25/70 (§4.3).
- CMBT: 19 profiles (ids 0–16, 207, 208); CMBT 0 `Stand_and_Fire`: HoldAndFire ×5, medium 120, short 40, melee
  IfPunched, no gun Melee, pursuit 200, panic hurt/gunfire/melee/sight 1200/900/600/600, alarm 300/80/0/30/360. CMBT 14 `Alarm Guard`:
  FiringCharge, HoldAndFire, Melee, HoldAndFire, FiringCharge, pursuit 1000.
- MELE: 45 profiles; MELE 39 `THUG_Wh` (class thug_wh_1): notice 100, dodge 10 + 25, block 25 / 10, dazed 60–100,
  10 attacks, 1 evade, 5 maneuvers; MELE 2 `STRIKER_Easy`: 80, 30 + 30, 50 / 10, 14 / 5 / 4; MELE 9 `NINJA_Easy`
  technique 1 `Spinning Suplex`: weight 80, importance 10, repeat 600, moves Position CloseForward (run-in 0–10,
  tolerance 4.5), Throw P_Behind.
  MELE 39 `Punch_Cmbo` (Interruptible): weight 80, repeat 0, moves Position CloseForward (0, 15, 5), Attack P, PP,
  PPP, Maneuver Pause 0.7; weights 2 / 0.5 / 1.5 / 1.2 / 0.7 / 0.5 / 2. MELE 2 `Low_Kick/Throw` ends in Throw
  P_Front; `Running_Punch` has GenerousDirection (RunForward 14–20, tolerance 3). All 45: 1,199 techniques, 2,667
  moves, every field equal to the OniSplit export (5b-3 Task 1, `MeleeRealDataTests`).
- ONCC striker_easy_1: vision 475 / 150, cos 0.766044438 / 0.819152057 / 0.57357645 / 0.1736482 / −0.42261824,
  memory 180 / 900 / 3600, alert decay 3600 / 18000 / 36000, earshot 1, dodge react 20, gun chances 30 / 40,
  default CMBT 0, MELE 2. TCTF_lite_1: central 250, central range/max cos for 55° / 75°.
- Vision function (striker_easy_1, flat floor, eye-to-pelvis; ranges interpolate linearly in the **cosine**): target
  at 400 units, 30° off → definite; 45° off → central limit 258.3, so 200 → definite, 300 → unseen (beyond the 150
  glimpse range too); 100 units 70° off → glimpse; 100° off → peripheral limit 62.6, so 100 units → unseen, 60 →
  glimpse; 10 units straight overhead → the vertical limit is skipped within 20 units, the cone gives 90° →
  peripheral limit 106.3 → glimpse.
- AI noise: footstep Run on Default 80, RunSprint Default 100 interesting, Walk Default 25; w1_tap 300, w10_sni 800,
  w11_ba1 400 / 800; every door class of levels 1–4 lets gunfire only, attenuation 0.5.
- Navigation in play (5b-2 Task 1, `NavRealDataTests`): door links and room location as in §5 "Doors on
  connections" and "Room location"; BSP nodes 1,440 / 465 / 1,732 / 1,005.
- AKVA: BNV counts 240 / 70 / 286 / 167 (L1–4, both sets); every grid decodes to exactly X × Z cells; totals
  385,714 / 97,792 / 529,808 / 481,231; level 4 BNV with flags 0x14 has no grid; every grid's tile size is 4.
  Connections (AKAA) 528 / 138 / 691 / 440, all from ghost or stair quads, paired except one in level 3; level 1
  BNV 0: 59 × 61 cells, box min (−502, 0, −675), grid origin (−510, −683) (`NavigationRealDataTests`).
- Melee on level 1's real classes (5b-3 Task 11, `MeleeScenarioTests`, §4.2 "Measured"): first picks of 400 seeds at 10
  units within 4 σ of the weights' shares (thug Punch_Cmbo 44.1 %, Kick_Cmbo 33.1 %, Two Fisted Smash 16.5 %; striker
  Close_Punch_Cmbo 46.6 %); against her punch (damage 4) the dodge roll 13.3 % (thug) / 34 % (striker) of noticed
  attacks, the block roll 25 % / 50 %; dazed 132–167 / 96–137 ticks; at most 2 of 4 thugs attacking; a striker throws a
  standing Konoko from at most 11.7 units; the connect test agrees with what lands 83.4 % / 84.1 % (counting only the
  intended launches after the final review's press fix: 84.9 % / 89.2 %).
- ONGS difficulty factors as §4.5. Melee chances of MELE 39 (thug) × the factors (5b-3 Task 9, `DifficultyTests`):
  notice / dodge at damage 30 / block alone Easy 70 / 28 / 15, Normal 100 / 35 / 25, Hard 100 / 52.5 / 32.5.
- CHAR (levels 1–4, both sets): counts and distributions of §1.1; level 1 console 6 events = Script `alarm_trig` +
  ActivateAlarm 4, two level 1 placements with alarm mask 16.

## 9. Open questions

- The exact local steering and the grid-to-path smoothing (only the cost model and two-level structure are pinned).
  As built (5b-2, `NavMover`, ours where [L] is silent): steering straight at the next smoothed waypoint, reached within
  2 units or once passed; a character standing or coming the other way within 20 units ahead whose cylinder (both radii
  + 1) the segment crosses is passed beside it, on the right if that point (at most 8 units off the walker's line) and
  the way to it are on passable, unoccupied cells, else on the left; with neither, the higher id (or anyone facing a
  standing character) yields: it backs away from a coming one (stands before a standing one) for up to 60 ticks, then
  re-plans with the blocker stamped; the lower id walks on. Characters going the same way are followed, not avoided.
  "Walked through only by friends who are idle" [L] is read as: idle friends may be pushed aside by `CombatWorld`'s
  separation; routes do not go through them (they are stamped).
- How the original turns the head vs the body for glances and scans (the turn rates are class rotation speed ×
  internal aiming speeds; pursuit uses half speed).
- Vocalisation timing details and the class sound-probability fields (all 100 for the strikers' main lines). As built
  (5b-1, `AiBrain`, `AiCallouts`, `SoundState.Callout`) from [L]: each line rolls its chance on the AI's own random
  numbers; the first rise of the alert in a life says the startle line at once when the AI startles or goes to combat,
  else the alert line 60–89 ticks later unless a rise to combat comes first; the pursue line 120 ticks into the Look,
  Wait, Move and Hunt modes of a pursuit (not while going or glancing), then every 720–899; the check-body line half
  way through looking at a body; the cower line 45 ticks into a panic, then every 1500–1999. A callout is a positional
  cue on the dialogue bus in its own voice per speaker; it is skipped while a script's dialogue line plays and never
  takes the dialogue slot; its subtitle shows (outside cutscenes, unless a dialogue subtitle shows) for the line's
  length + 60 ticks. Taunt and the super lines belong to 5b-3/5b-4. Startle as built: a rise to high or combat startles
  (animation by the contact's bearing: within ±45° forward, then left, back, right) unless the class never startles or
  lacks the animation, the contact is a forced target, the character was seen for certain before, the AI was first
  alerted more than 60 ticks earlier, or it startled less than 180 ticks ago (the original could startle again mid
  startle: fixed); the animation plays out before the body does anything else; for 180 ticks after a startle, unless
  fighting, the AI looks every 4 ticks. Measured (both sets, striker_easy_1): a shot behind a low guard plays
  its back startle for 42 ticks before it moves; every class of levels 1–2 has the four startle animations.
- Inactive AIs: the original runs off-screen casual AIs on a cheap movement stub; 5a simulates everyone fully
  (R-Active). Keeping full simulation is simpler and deterministic.
