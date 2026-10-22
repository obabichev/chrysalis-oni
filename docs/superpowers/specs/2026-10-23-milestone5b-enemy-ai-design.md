# Milestone 5b: Enemy AI — Design

- **Date:** 2026-10-23
- **Status:** Draft, waiting for the user's review
- **Project:** oni-nextgen (working name)
- **Builds on:** milestones [4](2026-10-12-milestone4-melee-combat-design.md), [4b](2026-10-18-milestone4b-firearms-design.md)
  and [5a](2026-10-20-milestone5a-scripting-design.md). Their principles, layering (Formats → Simulation → Godot
  presentation), determinism and error policy apply unchanged unless stated here.
- **Survey:** [docs/formats/ai.md](../../formats/ai.md) — the facts, data values, rules and test oracles this spec
  argues from. Section numbers "ai.md §n" refer to it.

## 1. Goal and scope

**Goal:** enemies behave like the original Oni's, driven by the original data: they see and hear Konoko, can be
sneaked past, investigate and give up, raise alarms, find their way around levels, and fight hand to hand and with
guns the way their class and profiles say. Obvious flaws of the original (getting stuck, walking into walls) are
fixed; its character is not changed.

**User decisions (2026-10-23):**

| Topic | Decision |
|---|---|
| Overall | Original behaviour from the data, fixing obvious flaws (not "quirks included", not modernised) |
| Showing awareness | A subtle indicator over enemies: "?" while suspicious/investigating, "!" when alerted/in combat; nothing while unaware. On by default, can be switched off. (Original: none.) |
| Difficulty | Normal only for now; the factors are read and wired, the choice comes with the milestone 6 menus |

**Rulings on the survey's remaining decision points** (original, per the user's overall choice; each can be
revisited after a playtest at the cost of one rule):

| # | Topic | Ruling |
|---|---|---|
| D1 | AI sight through glass | Original: AIs see through glass; force fields block sight |
| D3 | Darkness and crouch | Original: no effect on sight; crouch-walking is a 60-unit noise (louder than walking, 25). Watch in playtest |
| D4 | Peripheral vision to 115° | Original |
| D5 | Unimplemented pursuit modes Hunt/Move/Wait | Original (stand and look) in 5b; an area search is a later modern option |
| D6 | Off-screen AIs | Full simulation (as 5a); no inactive stub |
| D8 | Attackers at once | Original: 2 melee attack tokens per target |
| D9 | Knowing where you went | Original: on losing you, pursuit starts at your actual position |
| D10 | Hearing through closed doors | Original: only gunfire, at half range |
| D11 | Callouts | Original voice lines by the class tables, subtitled like other dialogue |

**Split.** 5b is four sub-milestones, built and merged in this order, each with its own plan, execution, review
and the user's feel test:

| | Sub-milestone | The player notices |
|---|---|---|
| **5b-1** | Perception, awareness and stealth | Enemies no longer notice Konoko through walls and doors; she can sneak up behind a guard; running, fighting and shooting draw them; they turn their heads, startle, call out, investigate and give up; alarms alert their group |
| **5b-2** | Navigation | Patrols walk around crates and up stairs, enemies chase through rooms and doors, alarm runners reach consoles, no more stuck characters |
| **5b-3** | Melee combat AI | Thugs and strikers fight with their profiles' combos and throws, block and dodge by their chances, circle; only two attack at once |
| **5b-4** | Gun combat, dodging and alarms | Gunmen hold or charge by range, dodge shots, don't shoot through friends, go for dropped guns, run for alarm consoles, chase when they lose sight |

| In scope (5b overall) | Out of scope |
|---|---|
| ONCC AI block, CHAR AI fields, CMBT, MELE, impact-effect/weapon/door AI noise, AKVA grids and graph, ONGS difficulty factors | Turrets and bosses' special behaviours (later levels; registered as warnings) |
| Vision, hearing, contacts, alert, startle, glance, investigate, pursuit, lost-contact, panic, alarms | Easy/Hard choice in a menu (M6); the factors are wired with Normal = 1 |
| Path finding over BNV graph + per-room grids, doors, local avoidance | Jumps, ladders, drops (the original AI has none) |
| MELE technique choice, reactions, attack tokens; CMBT bands, behaviours, no-gun chain, dodging | Team battle and guard jobs (unimplemented in the original) |
| The `ai2_*` commands levels 1–4 use (ai.md §3.1) | Later levels' AI commands beyond warn-once stubs (they must keep running without script errors) |
| The awareness indicator, debug overlays for AI state | Modern additions (flanking, cover selection, area search) |

### Done when (5b overall; each sub-milestone has its own subset in §6)

1. Levels 1–2 play start to finish with real AI on both data sets; the automated playthrough stays green (with its
   cheats adapted where fights now need skill or stealth).
2. Every rule of ai.md §7 that the sub-milestone owns has tests against the oracles of ai.md §8.
3. Walk, duel, range, script and playthrough checks stay green; FPS ≥ 60 after `--settle=300` in levels 1–4.
4. Zero unstick skips on the level 1–2 path legs after 5b-2 (the 5a unstick set is the first test set).
5. The user has played level 1 (and level 2 after 5b-4) and signed off the feel of each sub-milestone.

## 2. Key facts that shape the design (from ai.md)

- Stealth in Oni is **cone geometry plus a separate AI-noise channel**: a 35°/475-unit central cone that gives a
  definite sighting (combat at once), a peripheral cone to 115° and 150 units that gives a glimpse, a check about once
  a second; no lighting or stance effect (ai.md §2.1).
- AI hearing does **not** use the audio. Footsteps, hits, gunfire and impacts carry their own AI-noise type and radius
  in the data (walk 25, run 80, sprint 100, melee hit 150, most guns 300). 5a's `SoundEvent`s record audio radii and
  are the wrong input (ai.md §2.2).
- Awareness is a list of **contacts** with strengths that decay on class timers, and an **alert level**
  lull < low < medium < high < combat that decays slowly; an AI only walks over to investigate at the CHAR's
  investigate level (medium for almost everyone) (ai.md §2.3).
- Information spreads only by sounds and alarm groups; no radio (ai.md §2.3).
- Most level 1–4 enemies are **unarmed** (combat profile 0 with "no gun → melee"), so melee AI matters more than
  gun AI for these levels (ai.md §4.1).
- The original navigates with a room graph plus per-room 4-unit cost grids that the level data carries; all grids
  of levels 1–4 decode exactly (ai.md §5).
- AE and vanilla are identical in every AI value of levels 1–4.

## 3. Architecture

All AI logic lives in `OniNextgen.Simulation` and runs inside `LevelWorld`'s deterministic 60 Hz tick; Godot only
presents (indicator, debug overlays, voice lines through the existing sound system). Data decoding lives in
`OniNextgen.Formats`.

```
Formats:     OnccAi (full AI block) · CharAiFields · CombatProfile (CMBT) · MeleeProfile (MELE)
             AiNoiseTable (impact effects, ONWC, DOOR) · DifficultyFactors (ONGS) · NavGrids (AKVA grids, AKAA)
Simulation:  Ai/
               Perception      vision checks (staggered), noise events → hearing
               Knowledge       contacts, strengths, decay, priorities
               Alert           alert level, decay, startle/alert/pursue vocal triggers
               AiBrain         the state machine: job (idle/patrol) · glance · pursuit · combat · alarm · panic
               Combat/         MeleeAi (5b-3), GunAi (5b-4; the 4b R-AIWeapon aim model moves here unchanged)
               Nav/            NavGraph, RoomGrid A*, dynamic overlay, steering (5b-2)
             AiNoise           the AI-noise channel: emitted by footstep markers, hits, throws, firing, impacts
Godot:       AwarenessIndicator (?/!), AiDebugOverlay (cones, noise rings, contacts, paths, grid), callout subtitles
```

- **AiBrain replaces ScriptedBrain's stand-in fighting** in stages: 5b-1 replaces the 300-unit "nearest hostile"
  trigger with perception and keeps `SparringBrain` as the combat body until 5b-3/5b-4 replace it. PathFollower
  keeps the job (patrol) role; from 5b-2 its legs are routed by Nav.
- **Determinism:** no wall-clock, no unseeded randomness; each AI owns a seeded RNG (level seed × placement id) for
  weighted choices, chances and timer ranges. Vision runs on the original staggered cycle, so results are
  reproducible tick for tick.
- **Scripts:** `ai2_attack` = forced definite contact; `ai2_setalert`, `ai2_tripalarm`, ActivateAlarm console
  events, `ai2_lookatchar`, `ai2_movetoflag` become real (ai.md §3.1). CHAR event scripts (on-alarm, on-seen, etc.)
  run when their condition fires.
- **Hearing before 5b-2:** sound reach uses straight-line distance, with the closed-door rule applied when the segment
  crosses a closed door (gunfire only, ×2 length); walls don't block. 5b-2 swaps in room-graph path distance. Cost if
  wrong: enemies overhear a little through walls during 5b-1 only.
- **Indicator (user choice):** over hostile AIs only, never in cutscenes; "?" from the first glance/investigation
  until it returns to its job, "!" from combat until contact is lost; fades in/out over ~0.2 s; hidden when the
  character is occluded or dead. Setting `AwarenessIndicator` (on by default).
- **Difficulty:** `DifficultyFactors` is read from ONGS and applied where ai.md §4.5 says, with the Normal column
  (all ×1) until M6 offers the choice.
- **Error policy:** unknown profile ids fall back to the built-in defaults of ai.md §1 with a warning; a path that
  cannot be found counts a path error per the original and falls back to 5a's straight mover + unstick, logged.

## 4. Testing and verification

- Unit tests per rule against ai.md §8 oracles: vision function values, noise radii, alert transitions and decay,
  contact priorities, CMBT/MELE decode values, grid decode counts, A* on real grids, technique weights, token flow.
- Scenario tests in Simulation (no Godot) on real level data: a guard facing away does not notice Konoko walking up;
  sprinting behind it does; a shot in the next room draws it through the door; it investigates, looks 600 ticks and
  returns to its path; the level 1 alarm console alerts group 4.
- Headless checks: a new `ai-check.sh` (stealth/hearing/pursuit/alarm scenarios on levels 1–2), plus the existing
  walk/duel/range/script/playthrough checks.
- Debug overlays (a key and a launch flag) for vision cones, noise rings, alert/state labels, contacts, paths and
  grids; used in windowed screenshot checks.
- The user's feel test after each sub-milestone.

## 5. Risks and open questions

- **Nav alignment** (5b-2): the AKVA grids must line up with our collision (origin −2 cells, 4-unit tiles). First 5b-2
  task: draw them in the viewer and check against walls.
- **Melee intersection test** (5b-3): technique weights depend on whether a move would connect; our M4 attack extents
  must match closely enough. Mitigation: test against recorded duel situations.
- **Original stealth may feel harsh or odd to a modern player** (crouch-walk louder than walking; seeing through
  glass). Rulings are single-rule switches; decide after the 5b-1 playtest.
- **Playthrough cheats:** with real AI the automated playthrough may need stealth-agnostic cheats (e.g. passive
  enemies on legs that test something else). Acceptable, documented in the playthrough file.
- Open: head vs body turning during glances (ai.md §9) — choose what looks right, document.

## 6. Order of work and per-sub-milestone Done-when

**5b-1 Perception, awareness and stealth.** Decode ONCC AI block, CHAR AI fields, CMBT (ranges, pursuit, panic,
alarm), AI-noise tables, ONGS factors. AiNoise channel and emitters. Vision + hearing, contacts, alert, startle,
glance, investigate (pursuit GoTo with the 5a mover), lost → job, panic for non-combatants, forced target,
`ai2_setalert`, `ai2_tripalarm`, ActivateAlarm, `ai2_lookatchar`, CHAR event scripts, callouts, indicator, debug
overlay, `ai-check.sh`. Combat still the sparring brain, entered only on a definite contact or being hit.
*Done when:* stealth scenarios pass on levels 1–2; the enemy in the next room no longer reacts through a closed door
to anything but gunfire; checks green; user feel test.

**5b-2 Navigation.** Grid/graph decode and viewer overlay, two-level A* with door rules, dynamic overlay, steering and
character avoidance, path distance for hearing and pursuit, `ai2_movetoflag`, PathFollower/alarm/pursuit on Nav.
*Done when:* zero unsticks on level 1–2 path legs; chase through doors works; checks green; user feel test.

**5b-3 Melee combat AI.** MELE decode and per-class technique compilation, weighted choice with intersection test,
notice/dodge/block reactions, dazed time, attack tokens and spacing, melee-switch rules, taunts.
*Done when:* duel-check variants against thugs/strikers pass with profile-driven choices; group fights keep ≤ 2
attackers; user feel test.

**5b-4 Gun combat, dodging and alarms.** CMBT bands and behaviours, friend-safe LOS, startle miss, target switching,
lost-contact pursuit at current position, no-gun chain (go for gun / melee / retreat / alarm), fire and projectile
dodging, alarm state with fight-back rules, out-of-ammo/no-path scripts, R-AIWeapon moved into GunAi unchanged.
*Done when:* range-check stays green, new gun AI scenarios pass, levels 1–2 playable to the end; user plays level 1
and 2's opening.
