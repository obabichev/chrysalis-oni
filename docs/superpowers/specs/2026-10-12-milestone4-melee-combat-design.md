# Milestone 4: Hand-to-Hand Combat — Design

- **Date:** 2026-10-12
- **Status:** Approved 2026-10-12; §7 added after the format survey; §8 after the first feel test (2026-10-18)
- **Project:** oni-nextgen (working name)
- **Builds on:** milestones [1](2026-10-12-milestone1-formats-level-viewer-design.md), [2](2026-10-12-milestone2-characters-animations-design.md) and [3](2026-10-12-milestone3-movement-design.md). Their principles, layering and error policy apply unchanged unless stated here.
- **Roadmap change:** firearms move out of this milestone into **milestone 4b** (weapons, aiming, shooting, pickups), right after this one.

## 1. Goal and scope

**Goal:** the player fights spawned sparring partners with Oni's real hand-to-hand moves — combos, direction moves, specials, throws, blocking, hit reactions, knockdowns and get-ups — with health, death and character collision, all driven by the original animations and their combat data.

**Controls (decided):** left mouse = punch, right mouse = kick (as in Oni). **Soft lock** (superseded by §8: combat stance, no lock): in combat range, Konoko turns toward the nearest opponent in front of her when attacking, blocking or moving, and W/A/S/D become relative to that opponent, so Oni's direction + attack moves work as designed. The camera stays free. Out of combat, movement is as in milestone 3.

| In scope | Out of scope |
|---|---|
| Punch/kick combos, direction moves, specials (running, crouching, jumping attacks) | Firearms, weapon pickups, aiming (milestone 4b) |
| Throws (paired animations, both fighters placed by the throw data) | Real enemy AI, alarms, patrols, scripts (milestone 5) |
| Passive blocking, hit reactions (light, high/low, knockdown, blown back), get-ups | Sounds, particles, impact effects beyond a simple flash (milestones 7+) |
| Health from class data, death, player respawn key | Game over, menus, saves (milestone 6) |
| Character–character collision | Super/overpower modes, daodan effects |
| Sparring partners: spawn key, class list, simple rule-based fighting | Multiplayer |
| Health bars over fighters, hit flash | |

### Done when

1. Konoko can perform every hand-to-hand move in her collection that the keyboard and mouse can express (combos, direction moves, specials, throws), each with Oni's animation.
2. Hits land when and where the attack data says (active frames, reach) and apply the data's damage, stun and knockback; blocked attacks follow the block rule (§7).
3. Throws place both fighters by the throw data and end with the victim knocked down; knocked-down characters get up.
4. Health and death work for every class; the player can respawn; characters never overlap each other or the level.
5. A sparring partner of any placed class can be spawned, fights back with its own moves, blocks sometimes and recovers from hits.
6. Automated duels pass in several levels of both data sets at 60+ FPS, and the combat rules are unit-tested without Godot.
7. The user signs off the feel.

## 2. Key facts that shape the design

- Milestone 2 decodes all combat data in `TRAM` (attack parts with active frames, extents, damage, stun, knockback, flags; throw info; self-damage; shortcuts) but nothing uses it yet.
- Milestone 3's controller already picks animations by (state, type, varient) lookup with shortcuts, blends and atomic ranges; combat moves are more types in the same lookup.
- Oni blocks passively: a character that is not attacking blocks attacks it can see (exact rule from the survey).

## 3. Architecture

### 3.1 Combat world (pure C#, `OniNextgen.Simulation`)

- **`CombatWorld`** steps every character together at 60 Hz: brains produce intents, controllers choose animations and move, then the world resolves character collision, attacks, throws, damage and deaths, in a fixed order so the result is deterministic.
- **Brains:** `IBrain.Think(world, self) → CombatIntent` (movement intent plus punch/kick presses and a lock target). `PlayerBrain` maps keyboard and mouse; `SparringBrain` is the rule-based fighter; milestone 5 adds AI brains.
- **Attacks:** punch/kick with direction and state choose attack types through the existing lookup (combos chain through the collection and shortcuts). During an attack part's active frames, its extents (reach, height range, angle) are tested against each opponent's body cylinder; the first hit per part per target applies the part's damage, stun, knockback and hit-reaction type.
- **Reactions:** chosen from the hit (direction, height, knockdown/blow-back flags) and the victim's state: light hits, high/low hits, knockdown and get-up, blown back, death. Exact mapping from the survey.
- **Blocking:** the survey's rule decides when a hit is blocked; blocks play the block reaction and apply the data's reduced effect.
- **Throws:** an attack input with a direction near an opponent in the right relative position starts a throw: attacker and victim animations from the throw data, the victim placed at the data's offset and facing; the victim ends knocked down.
- **Collision between characters:** vertical cylinders; overlapping characters are pushed apart symmetrically (the thrown victim is exempt during the throw). Level collision stays the milestone 3 `ICollisionWorld`.
- **Health and death:** starting health from `ONCC`; damage subtracts; at zero the character plays its death animation and becomes inert.

### 3.2 Godot side (`game/`)

- Play mode hosts a `CombatWorld` instead of a single controller; the existing Play camera follows the player.
- **Soft lock:** the player brain picks the nearest living opponent within combat range and a forward cone; when locked, movement directions are relative to that opponent.
- **Sparring partners:** a key spawns one in front of the player from a class list (cycling with another key); a settings panel toggles passive mode and aggression; a key clears them.
- **Feedback:** a health bar over each fighter and a brief hit flash; overlay shows the player's current attack, the last hit (damage, reaction) and the lock target.
- **Automation:** scripted duels (`--duel=<class> --input=...`) with checks like milestone 3's walk checks.

## 4. Testing and verification

- **Unit tests (no Godot):** a jab lands on its active frame within reach and misses outside it; combos chain only through allowed shortcuts; blocked hits follow the block rule; knockback moves the victim; throws place both fighters by the data and end in a knockdown; get-up follows knockdown; health reaches zero → death; characters never overlap; the world step is deterministic.
- **Real-data tests:** every placed class's collection has the attacks, reactions, get-ups and death animations the rules can request (or a documented fallback); every attack part's data is sane (active frames inside the animation, non-negative damage).
- **Automated duels:** in several levels of both data sets, Konoko against a sparring partner for a fixed scripted sequence: no errors, nobody inside the level or another character, health decreases on both sides, 60+ FPS.
- **Visual check:** screenshots of a combo, a throw mid-way, a knockdown and get-up, a block; the user signs off the feel.

## 5. Risks and open questions

| Risk | Mitigation |
|---|---|
| Hit detection and reaction rules are only partly documented | Survey first (wiki, OniSplit, our decoded data); documented rules where the data is silent; the leaked source stays an outside behavior reference only, described in our own words. |
| Throw alignment errors (fighters overlapping or drifting) | Throw placement unit-tested from the data; screenshots mid-throw. |
| Soft lock picks the wrong target in crowds | Nearest-in-cone rule, lock kept for a short time once chosen; tuned by the user's sign-off. |
| Sparring partners feel unfair or dull | Aggression and passive settings; simple, readable rules. |
| User recalls a "double jump" | The survey checks for air-to-air moves (e.g. flips) in Konoko's collection; added if the data has them. |

## 6. Order of work (for the plan)

1. Format survey: attack parts and extents, hit reactions, block rule, throws, health/death, air moves (double jump question) → `docs/formats/` and §7.
2. Combat world skeleton: multiple characters, brains, deterministic step, character collision.
3. Attacks and combos; hit detection.
4. Reactions, knockdown, get-up, health, death.
5. Blocking.
6. Throws.
7. Sparring brain.
8. Godot integration: Play with combat world, soft lock, spawn keys, health bars, overlay.
9. Automated duels and real-data checks.
10. Visual verification and docs.

## 7. Amendments after the format survey (2026-10-12)

The survey covered every attack part, throw pair and air move in both data sets, Oni's tutorial text and the community docs. Details: `docs/formats/combat.md` and `docs/formats/throws-and-inputs.md` (rules named R-… there; test oracles in their §9). These findings take precedence over earlier sections. AE and vanilla combat data are identical except one flag on one ninja kick.

1. **Hit test** (corrects §3.1): the per-frame extents and the attack ring are AI data, not the hit test. A hit is the attacking bones' spheres touching the victim's bone spheres during the part's active frames (R-HitTest). The ring and maximum reach feed the sparring brain and the soft lock.
2. **Blocking is data-driven:** a hit is blocked only when the victim's current animation carries a block flag (combat idles, taunts, backward stops, block animations — not plain idles), the attack comes within the block angle (20°), and the attack is not unblockable or of the wrong height. A block applies the attack's block stun, half damage and block push (R-Block, R-BlockAngle, R-Half).
3. **Reactions are derived:** the data names only head/body/foot hits and knockdowns; behind, crouching, fallen and stagger reactions follow documented rules (R-React, R-Behind > 90°, R-Stagger: hit length > 20 staggers for max(30, length)). Knockback is 0.4 × damage over 8 ticks in every attack (R-Knockback). There is no hit-stop in the data.
4. **Health** comes from ONCC 0xC58 (plus the placement's delta): Konoko 200, strikers 40–70, comguys 35, thugs 25. There is no melee death animation: death is a forced knockdown that stays down (R-Death). Konoko's knockdowns and get-ups are invulnerable; strikers' are not.
5. **Combos are tracked by the engine:** every combo step is Standing→Standing, so the controller remembers the last attack type and follows Oni's combo tree (P→P→P or P→P→K; K→K→K or K→K→forward+K), with presses during the current attack plus the 8-tick buffer (R-ComboGrammar, R-ComboWindow, R-ComboLink).
6. **Throws:** a throw shares the forward/back + punch/kick input with direction attacks; it happens only when range, side, cone and the victim's state allow it, otherwise the direction attack plays (R-Throw). The victim's animation comes from the **thrower's** collection; the victim's allowed states come from that animation (e.g. the tackle only works on a running victim). Placement is X/Z plus a facing of 0 or 180°, with a short slide into place; throws into walls are rejected (R-ThrowPlace, R-ThrowSpace). Throw damage is in the victim's animation.
7. **Double jump:** none exists in the data — no move of any class starts a jump in the air, and no air move lifts the character. What the user most likely remembers is the **jump flip** (crouch in mid-air: a somersault that tucks the feet up, clearing ledges about 0.5 m higher), or holding jump. The flip is in scope (Konoko has 5 flips and 10 jump attacks); by default it changes pose and collision shape only, with an optional setting to give it extra lift, to be decided at the feel sign-off (R-FlipPhysics).
8. **Move unlocks:** vanilla unlocks some moves by chapter; AE unlocks all but one. The remaster enables all moves by default (R-FirstLevel).
9. **Out of scope, confirmed:** disarm throws (milestone 4b; they also need the animation-collection merge rule revisited), unused super moves, overpower.

## 8. Amendments after the user's first feel test (2026-10-18)

The user's verdict: the soft lock breaks movement and, without explicit targeting, makes fighting unusable; Oni's
untargeted fighting is essential to its feel. These changes take precedence over §1 and §3.2.

1. **No soft lock.** The player has no target. Instead, a **combat stance**: a punch or kick press, or a hit dealt or
   taken, starts it; it lasts while her combat mode does (the class's fight-mode timer, 300 ticks for Konoko). In the
   stance she faces where the camera looks (turning at 15° per tick, an attack snapping to it), so the camera aims and
   W/S/A/D are her forward, back run and sidesteps, as Oni's mouse-turned controls were. Combos, direction attacks and
   throws are unchanged: they only need directions relative to her facing. Outside the stance movement is as in
   milestone 3. An explicit lock (Dark Souls style) may come back later as an option.
2. **One hit on the ground (R-FallenOnce).** A lying character takes one hit per knockdown; further hits glance off as
   blocked until it is up again. This follows the user's memory of the original.
3. **Automated duels** aim the camera at the partner every tick, as a player aims with the mouse.
