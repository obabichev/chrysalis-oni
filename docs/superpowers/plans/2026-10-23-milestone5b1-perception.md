# Milestone 5b-1: Perception, Awareness and Stealth Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

> **Status: skeleton.** Every task below has its Files, Interfaces and "Scope and tests"; task writers build each task in
> a scratch copy of the repository (branch `plan-m5b1-scratch`, one commit per task, all checks green after each) and
> expand it into full TDD steps. A writer who has to change an interface or a ruling edits this skeleton in place and
> records it in the rulings as "Amended in Task N" / "Measured in Task N".

**Goal:** Enemies of levels 1–2 perceive Konoko the way the original's did, from the original data: a vision cone with a definite central sight and a peripheral glimpse, line of sight through glass (and, as in the original, through level 1's invisible force-field barriers) but not through walls or closed doors, and a separate AI-noise channel (footsteps by floor material, rolls and slides, taunts, landings, melee hits, throws, gunfire, bullet impacts, the "I'm shot" shout) with the class's hearing acuity and the closed-door rule (only gunfire, at double length). Each AI keeps contacts that decay on its class's timers and an alert level that rises by what it perceived and decays slowly; it glances, startles, calls out, investigates the last known position with the 5a mover, looks around and gives up (back to its job, keeps looking, or runs for an alarm), panics if it is a non-combatant, and fights with the existing sparring brain only after a definite contact or being hit. Alarm consoles, `ai2_tripalarm`, `ai2_setalert`, `ai2_attack`, `ai2_lookatchar` and the CHAR combat/alarm scripts work. A subtle "?"/"!" indicator shows enemy awareness (setting `AwarenessIndicator`, on by default); an AI debug overlay (F11, `--ai-debug`) draws cones, noise rings, alert and contacts. A new `scripts/ai-check.sh` runs stealth, hearing, pursuit and alarm scenarios on levels 1–2 of both data sets, and every existing check stays green at 60+ FPS.

**Architecture:** `OniNextgen.Formats` gains the class AI block (`OnccAi`: vision cone, memory and alert timers, hearing acuity, combat timers, vocalisations), the CHAR AI fields on `CharacterPlacement`, the combat profiles (CMBT subset: bands, pursuit distance, panic timers, alarm settings), the ONGS difficulty factors, the AI-sound fields of the impact-effect table and the door classes, and a sight-collision triangle set (shot geometry minus transparent quads). `OniNextgen.Simulation` gains an `Ai/` folder (flat namespace `OniNextgen.Simulation`): the AI-noise channel (`AiNoiseChannel`, an `ILevelSystem` and `IAiNoiseSink` fed by the game sounds, the particles, the tick's hits, shots and firing), pure perception rules (`AiVision`, `AiHearing`), knowledge and alert (`AiKnowledge`, `AiAlert`), the per-character state machine `AiBrain` (job · glance · pursuit · combat · alarm · panic) resolved from an `AiProfile`, and `AiSystem`, the level system that runs perception in a new `LevelPhase.Perception` (after input, before the brains think), owns the alarm groups and the AI commands, and fires the CHAR combat/alarm scripts. `ScriptedBrain` stays the body: it runs the job and errands with the 5a `PathFollower`, turns for glances and looks, and drives the unchanged `SparringBrain` against the one combat target `AiBrain` names (the 300-unit nearest-hostile trigger is gone). Godot only presents: the sight layer for `CastSight`, the awareness marks next to the enemy bars, the debug overlay, callout voices with subtitles through the existing sound and text path.

**Tech Stack:** C# 12 / .NET 8 (net8.0, any SDK ≥ 8), xUnit 2.9, Godot 4.7.2 .NET (`godot-mono`), bash 3.2+ (macOS's `/bin/bash`), macOS dev machine (Apple M1 Max, 120 Hz display).

**Spec:** `docs/superpowers/specs/2026-10-23-milestone5b-enemy-ai-design.md` — 5b-1 is the first item of §6; §1 (user decisions and rulings D1–D11), §3 (architecture) and §4 (testing) are binding. The facts, rules (ai.md §7: R-Profiles, R-Vision, R-Hearing, R-Knowledge/R-Alert, R-Investigate, R-Startle, R-Alarm, R-Panic, R-Difficulty) and test oracles (ai.md §8) are in `docs/formats/ai.md`; it extends `scripted-characters.md` (CHAR fields, R-Path, R-Move, R-StandIn), and draws on `characters.md` (ONCC/CHAR layouts), `bsl.md` (commands and variables), `level-objects.md` (consoles, doors, events), `sound.md` (§7 game sounds, ONCC vocalisations), `weapons.md` (ONWC AI firing modes), `collision.md` (quad flags) and `particles.md` (impact effects). Milestones 3–5a (specs, plans, code: `CharacterController`, `CombatWorld`, `Fighter`, `SparringBrain`, `LevelWorld` with its systems, `ScriptedBrain`, `PathFollower`, `GameSounds`, `SoundState`, the HUD, the walk, duel, range, script and playthrough checks) are the base; their principles, layering and error policy apply unchanged.

## Global Constraints

- Work happens on branch `m5b1-perception`, which the controller creates before Task 1 (no task creates or switches branches).
- Every commit message ends with a blank line and `Co-Authored-By: <the model that writes the commit> <noreply@anthropic.com>`. The shell setup below puts that model's name in `COMMIT_MODEL`; commits use `git commit -m "<subject>" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"`. Stage files with the explicit paths each task lists; never `git add -A` or `git add .`.
- Shell setup for every task. **Run every snippet in this plan with `bash`** (macOS's bash 3.2 is enough):
  ```bash
  cd ~/dev/oni-nextgen
  export PATH="$HOME/.dotnet:$PATH" DOTNET_ROOT="$HOME/.dotnet"
  export ONI_DATA_AE="$HOME/dev/oni-legal-data/Oni/AE/GameDataFolder"
  export ONI_DATA_VANILLA="$HOME/dev/oni-legal-data/Oni/GameDataFolder"
  export ONI_REFERENCE="$HOME/dev/oni-legal-data/reference"
  export ONISPLIT="$HOME/dev/oni-legal-data/Oni/AE/Tools/OniSplit.exe"
  export COMMIT_MODEL="Claude Sonnet 5"   # your own model name: the model that writes the commit
  SHOTS="$HOME/dev/oni-legal-data/screenshots/m5b1"; mkdir -p "$SHOTS"
  ```
  Godot hangs without `DOTNET_ROOT`; always export it. Unit-test runs that must not touch real data use `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`.
- The project must keep building after every task: `dotnet build game/OniNextgen.Game.csproj` (0 errors) and `dotnet test` (all pass; real-data tests skip without the env vars). No regression in movement, melee, firearms or scripts: tasks that touch the controller, the combat world, the brains, particles, sounds or Play run `WALK_HEADLESS=1 bash scripts/walk-check.sh` (30 `ok` lines), `DUEL_HEADLESS=1 bash scripts/duel-check.sh` (12 duel lines) and `RANGE_HEADLESS=1 bash scripts/range-check.sh` (22 range lines); tasks that touch brains, scripts, `LevelWorld` or Play also run `SCRIPT_HEADLESS=1 bash scripts/script-check.sh` (every level, `errors=0`, only allow-listed stubs) and `PLAYTHROUGH_HEADLESS=1 bash scripts/playthrough-check.sh` (both sets green); from Task 13 on `AI_HEADLESS=1 bash scripts/ai-check.sh` must pass too. All exit 0. After every task that touches `game/`, rebuild it (`dotnet build game/OniNextgen.Game.csproj`) so the user only has to run `godot-mono`.
- Layering: `OniNextgen.Formats` references nothing of ours; `OniNextgen.Scripting` references nothing; `OniNextgen.Simulation` references Formats and Scripting, never Godot; `game/` references all three. New Simulation files live in `src/OniNextgen.Simulation/Ai/` but keep the flat namespace `OniNextgen.Simulation` (as 5a's `Level/` and `Sound/`); pure presentation models go to `src/OniNextgen.Simulation/Presentation/` (namespace `OniNextgen.Simulation.Presentation`, as the HUD merge's).
- **Deterministic 60 Hz world.** Simulation works in raw Oni units and 60 Hz ticks (1 unit = 0.1 m, 1 tick = 1/60 s); facing is radians about +Y with forward = (sin f, 0, cos f). Every AI timer counts **ticks the AI thinks** (ruling "Passivity"); Simulation never reads a wall clock (`DateTime`, `Stopwatch`, `Time`) and never uses an unseeded `Random`. Each AI owns one `System.Random` seeded from the level number and its placement id (ruling "Determinism"); vision has no randomness; noises are processed in emission order and contacts in a stable order. `LevelWorld.StateHash()` covers the AI state and stays the determinism oracle; audio (callout voices) never perturbs it.
- **Never commit** Bungie data (`*.dat`, `*.raw`, `*.sep`, `*.bik`, `*.oni`), OniSplit output, screenshots, decoded audio, **BSL script text or subtitle text** (tests pin counts, names, ids, positions and hashes; synthetic BSL in unit tests is written by us; scenario files name only identifiers). Screenshots go to `$SHOTS` outside the repository.
- The leaked Oni engine source may be **read** to understand behaviour (cite it as [L] in docs, describe it in our own words); it is never copied, quoted, paraphrased line by line, linked from the repo or stored in it, and no identifier lists or structures are transcribed from it. File/line citations appear only in agents' messages, never in the repository. The OniSplit and wiki rules of earlier milestones apply.
- The user's game data is **read-only**: nothing is ever written into either `GameDataFolder`.
- Tests: decoder unit tests in `tests/OniNextgen.Formats.Tests/Templates/` or `Domain/`; Simulation tests in `tests/OniNextgen.Formats.Tests/Simulation/`; real-data tests use `[RealDataFact(RealData.AeVar, RealData.VanillaVar)]` in `tests/OniNextgen.Formats.Tests/RealDataTests/` and run on **both** data sets; viewer-argument tests in `Viewer/`. Unit tests use synthetic data only (`DatFileBuilder`, `PayloadWriter`, `PlacementPayloads`, `BoxCollisionWorld`, `LevelWorlds`, `MoveAnimations`, `CombatAnimations`, `StickHitShape`, and this milestone's `AiWorlds` and `AiPayloads`).
- Godot project: `ImplicitUsings` is off in `game/` (explicit `using`s), `TreatWarningsAsErrors` is off there and on everywhere else; `game/src/ViewerArgs.cs` stays free of Godot types. The Godot installation is never modified. Windowed screenshots need a display and use only the game's own `--screenshot` flag (never desktop capture). **FPS below 60 is a failure**, read after `--settle=300` frames (levels 1–4, scripts and AI running). **Automated runs never capture the mouse** (`ViewerArgs.Batch` includes `--playthrough`, so the ai-check is batch too).
- Error policy (spec §3): an unknown combat profile id falls back to the built-in defaults of ai.md §1 with one warning per id; a class without an AI block uses `OnccAi.Default` with a `LoadIssue`; data that fails to decode is a `LoadIssue`, never an exception in Play; the AI commands keep the 5a policy (missing character → R-MissingIds warning; the player and characters without a scripted brain are left alone).
- Leave other processes alone (a foreign `godot … measure_fx_cost.tscn` may be running; ignore it).

## Review Focus

Five input classes the spec implies but no rule-by-rule test covers, most likely first. Each is pinned by a test in the owning task.

1. **An AI hurt while it is busy perceiving** (hit or shot during a glance, a startle animation, the 600-tick look-around, an investigation walk, or while knocked down mid-glance). Expected: the hit posts a definite (melee) or strong (gun) contact on the attacker and the AI enters combat with that attacker at once (after the startle animation ends if one plays; a knocked-down AI gets up the sparring brain's way and then fights); the glance or look is dropped, not resumed; no second startle. Task 9, `A_hit_during_a_glance_or_a_look_around_enters_combat_with_the_attacker_at_once`; Task 10, `A_hit_during_the_startle_animation_fights_after_it_without_a_second_startle`.
2. **A script forces a target on an AI that cannot or would not fight it** (`ai2_attack` on an unaware guard facing away, on one locked into an IgnorePlayer path point, on a passive one, on a non-combatant, on a target behind a wall or on its own team; `ai2_attack` again with a new target; the target dying or being deleted). Expected: a Forced definite contact, no startle, combat at once (passive: on release; a non-combatant only takes note, as in the original: measured in Task 11), the forced target preferred over every other contact until it dies or leaves the world, then the AI falls back to its knowledge (or its job). Task 11, `Ai2_attack_on_an_unaware_locked_in_or_passive_guard_fights_without_startle_and_falls_back_after`.
3. **A noise storm** (the level 2 hall: 15 characters running and fighting, gunfire, impacts and shouts in one tick; one character making six unimportant noises in a tick; a noise whose cause leaves the world before it is heard). Expected: each AI hears each noise at most once, contacts are posted in emission order with the cause's position (not the noise's), the 6-in-240 promotion counts per hearer and cause, the run is tick-for-tick reproducible (state hash), and perception stays within its frame budget. Task 5, `Noises_are_kept_in_emission_order_and_a_departed_cause_is_kept_by_position`; Task 8, `A_storm_of_forty_noises_is_heard_once_per_hearer_in_a_stable_order`; Task 14 measures the frame time.
4. **The pursued character, or the pursuer, leaves the world mid-investigation, or the world restarts** (`chr_delete` or death of the contact while an AI walks to it or looks around; the pursuer deleted, killed or revived; a retry or restart from a save point while AIs are alerted and pursuing). Expected: a deleted contact is dropped and its pursuer returns to its job; a dead contact becomes "dead": the AI walks to the body, looks InvestigateBodyDelay (240) ticks, returns to its job; a revived AI starts with fresh knowledge at its initial alert; a retry is tick-for-tick identical (state hash) to a fresh load at that save point with every AI at its placement's initial state. Task 9, `A_contact_that_is_deleted_or_dies_mid_pursuit_ends_the_pursuit_the_original_way`; Task 14, `Retry_while_ais_pursue_equals_a_fresh_load_at_that_save_point`.
5. **Passivity starts while an AI is alerted or pursuing** (`ai2_passive`, `ai2_allpassive`, a cutscene's AI passivity, `ai2_takecontrol` on the player; the indicator during a cutscene). Expected: a passive AI neither sees nor hears, its timers and state freeze (no decay jumps afterwards), it stands; on release it continues where it was; the indicator is hidden while the cutscene runs and returns afterwards for the AIs still aware. Task 11, `Passivity_during_a_pursuit_freezes_it_and_it_continues_after_release`; Task 12, `Awareness_marks_are_hidden_in_cutscenes_for_the_dead_and_for_friends`.

## Rulings made while planning (deviations from the spec and its rules, with reasons)

These are decided here so the tasks agree; each implementing agent confirms them in its scratch build and records any measured deviation in this section before changing an interface.

- **Task boundaries (spec §6, 5b-1).** Decoders: Tasks 1 (ONCC AI block, CHAR AI fields), 2 (CMBT subset, ONGS factors), 3 (AI-noise tables of impact effects, ONWC, DOOR). Sight geometry: Task 4. AiNoise channel and emitters: Task 5. Vision: Task 6. Knowledge, contacts, decay, priorities, alert: Task 7. Hearing (interim rule, closed doors, 6-in-240): Task 8. Glance, investigate (pursuit GoTo with the 5a mover), lost → job / keep looking / find alarm, combat entry and exit, replacing the 300-unit trigger: Task 9. Startle, panic, callouts, the combat script: Task 10. Forced target, `ai2_setalert`, `ai2_tripalarm`, ActivateAlarm, `ai2_lookatchar`, the alarm script, passivity: Task 11. Indicator and debug overlay: Task 12. `ai-check.sh` and the playthrough: Task 13. Frame time, docs and the final verification: Task 14. Why: decoders and pure rules first, each testable against ai.md §8 without a world; behaviour changes start only in Task 9, so Tasks 1–8 cannot break a check. Cost if wrong: re-sequencing only.
- **Where the AI state lives.** Per character: `AiBrain` (Task 9; knowledge, alert, state, focus contact, clock, RNG), owned by its `ScriptedBrain` (`ScriptedBrain.Ai`). `ScriptedBrain` keeps its 5a role and name (job, errands, alarm run, the 5a commands, labels, unstick log) and becomes the body that executes `AiBrain`'s `AiDecision`. Level-wide: `AiSystem` (Task 9; `LevelWorld.Ai`), which runs perception for every AI in the Perception phase, owns alarm groups and the AI commands, and fires the CHAR combat/alarm scripts; `AiNoiseChannel` (Task 5; `LevelWorld.Noise`). Why: the 5a commands, labels and tests keep working; the state machine is testable without a body. Cost if wrong: moving members between two classes.
- **Perception phase (new, makes R-LevelOrder concrete for 5b).** `LevelPhase.Perception` runs after the input filter and before `Combat.Think()`: the noise channel moves the noises made since the last Perception phase into `Heard`, then `AiSystem` decays knowledge and alert, posts the previous tick's hits and shots (`Combat.Hits`, `Combat.Shots`), hearing and vision for every non-passive AI. So a noise or hit of tick T is perceived on tick T+1 before the brains think. Why: brains see the world as it was after the previous tick (spec §3.1 of M4); one clean place. Cost if wrong: one-tick reaction offsets.
- **Combat body (spec §3 "keeps SparringBrain as the combat body").** The `SparringBrain` is unchanged; `ScriptedBrain` sets its `Forced` to `AiDecision.Fight` and its `Candidate` to `f => false`, so it never picks a target by itself (its `SightRange` no longer matters for scripted AIs). `AiBrain` enters combat only on a **definite** contact (central sight, a melee/gunshot noise within 40 units, a melee hit, `ai2_attack`) or on **being hit** (a gun hit's strong contact also enters combat, spec §6 "or being hit"). Combat ends when the target's contact is no longer definite (180 ticks unseen) — then pursuit starts at the target's **actual current position** (D9; 5b-4 adds LostContactDelay and the gun rules) — or when the target dies (dead contact: investigate the body). `ScriptedBrain.ResumeTicks` and the R-ClearLine `Candidate` go. In combat the AI checks its target every 5 ticks (ai.md §4.1's re-evaluation interval) with the vision rule's already-definite cone (475 units, 115°). Why: the spec's staged replacement; duel and range checks use `SparringBrain` directly and stay untouched. Cost if wrong: one decision point in `AiBrain`.
- **Interim hearing (spec §3 "Hearing before 5b-2", R-HearingInterim, new).** A noise is heard when the straight distance from the noise to the hearer's feet is ≤ radius × acuity, walls do not block; if the straight segment from the noise to the hearer's eye crosses a door that is not open (`DoorState.Closed`: phase Closed, or Opening/Closing while blocking), the noise passes only if the door class lets its type through (`DoorClass.Passes`) and then counts its distance × `DoorClass.AiSoundDistanceFactor` = 1 / (1 − muffle) [L] (every door class of levels 1–4: gunfire only, muffle 0.5 → double length; amended in Task 3, the original's formula); several closed doors multiply. Heard noises post a strong contact (definite for melee/gunshot noises within 40 units of the eye) at the **cause's** position when the noise names a cause, else at the noise, and (amended in Task 8, as the original [L]) a strong contact on the noise's second character (the victim) at its position. 5b-2 swaps in room-graph path distance. Why: spec §3. Cost if wrong: enemies overhear a little through walls during 5b-1 only.
- **Sight geometry (R-Vision's LOS, R-SightGeometry, new).** `ICollisionWorld.CastSight(from, to)` tests a separate sight set: every quad except Ghost, StairsUp, StairsDown, **Transparent** and **Invisible** ones (amended in Task 4: the original's sight ray skips exactly invisible, transparent and broken-glass quads [L], and the portal panels are not in its octree; so drawn NoCollision quads block sight although shots pass them), so AIs see through glass (D1) and broken glass (its pane is hidden anyway); closed door pieces block; glass pieces never; characters never block. **There is no force-field flag** (measured in Task 4): bit 0x20 is the camera's runtime see-through mark [L] and no quad of the data has it; level 1's force fields (quads 3511, 241) are Invisible, so AIs see through them as in the original (spec D1's "force fields block sight" does not hold for the data). Godot casts against a new physics layer (`LevelBuilder.SightLayer` = 8) whose piece shapes switch with the others; `BoxCollisionWorld` gains see-through boxes; the default interface implementation is `Cast`. Why: one ray per target point, no per-hit filtering. Cost if wrong: one more static body per level (measured in Task 4: level 1 51,150 + 3,320 piece triangles, level 2 34,865 + 660; level 1 still 145 FPS).
- **Eye, view axis and target points (R-Vision made concrete).** No posing in perception: the eye is the feet + (`Shape.Top` − 2) units; the target points are the feet + 2, the pelvis (`LineOfSight.Pelvis`) and the feet + (`Shape.Top` − 2), so crouching lowers them (the controller's shape shrinks). The view axis is the aim direction while the character aims (`Fighter.Aim`), else its facing, horizontal. Glances, looks and `ai2_lookatchar` turn the **body** (ai.md §9 open question: the controller has no separate head aim; recorded in ai.md). Why: deterministic and cheap. Cost if wrong: a few units of eye height; Task 6 measures the head bone of striker_easy_1 against the estimate and records it.
- **What an AI perceives.** Every character that is not itself and is hostile either way (R-Teams); the player unless `ai2_makeignoreplayer`, the BSL variable `ai2_ignore_player`, or an IgnorePlayer lock-in point. Friendly and neutral contacts (the original's lazy glance) and the "becomes hostile when hurt" rules are out of scope for 5b-1 (no level 1–2 behaviour depends on them). Cloaks have no effect yet (5a: counted only). Cost if wrong: a later rule, no rework.
- **Characters without a CHAR placement** (AISA `chr_create`, `ai2_spawn` of a placement-less name) use the original's defaults [L] (amended in Task 9; the skeleton had Low/Low/Low/Medium and Look/Forget/Look/Look): alert Lull/Lull/Low/Medium, pursuit Move/Forget/Hunt/Look (`AiProfile.DefaultAlert`, `DefaultPursuit`), lost ReturnToJob, no alarm groups, not omniscient, the built-in profile of ai.md §1 (`CombatProfile.BuiltIn`; AISA setups name no combat id). Unknown combat ids warn once and use `CombatProfile.BuiltIn` (R-Profiles).
- **Determinism (spec §3).** `AiBrain`'s RNG is `new Random(unchecked(level.Number * 1_000_003 + (int)placementId))` (AISA characters: their script id; others: their character index) and is used for every chance and timer range (callout probabilities, line delays 60–90 / 720–900 / 1500–2000, Look durations 100–200). All AI timers count the AI's own **clock** (ticks it thought while not passive). Contacts sort by priority, strength, hurt-us, then the character's `Fighter.Id`, then age. Cost if wrong: none for determinism.
- **Passivity (R-AiPassive, new; makes ai.md §3 "Passive AIs neither see nor hear" concrete).** `ai2_passive`, `ai2_allpassive` and the cutscene's AI passivity freeze an AI: no perception, its clock (and with it every contact, alert and state timer) stops, it stands; on release it continues its state. Why: the original skips passive characters' AI update entirely [L]; freezing avoids a decay jump after long cutscenes. Cost if wrong: one rule in `AiSystem`.
- **Startle and glances (R-Startle, R-Investigate).** The startle animation type is chosen by the contact's bearing from the facing: within ±45° `StartleFw`, 45–135° left `StartleLt` / right `StartleRt`, beyond `StartleBk`; a class without it (or with the NoStartleAnim flag) does not startle and, as in the original [L], says the startle line only when the rise goes to combat, else the alert line later (amended in Task 10). Any rise *to* high or combat can startle [L], within the conditions of R-Startle; no second startle within 180 ticks (`AiBrain.StartledTicks`; the original could startle again mid-startle: fixed in Task 10). Glance durations by what caused it: unimportant 30, interesting 60, danger 90, melee and gunshot 120, glimpse 180, alarm 300, hit 600 ticks; no new sight checks until the body has turned (within 0.1 rad) or the glance time runs out.
- **Pursuit modes (D5, R-Investigate).** GoTo = an errand path to the last known position (`PathFollower` with one MoveToPoint, run or walk by the alert level's movement), arriving within 12 units, then a 600-tick look-around (scans ±70°); Look = stand and scan ±45° for 100–200 ticks; Glance = face it with ±45° sweeps; Forget = drop the contact and return to the job; Wait, Move, Hunt = stand still (original). The pursuit distance is straight-line in 5b-1 (5b-2: path distance); CMBT pursuit distance 0 means "always". Errand skips are logged by the unstick rule as `unstick <character> pursuit #<point>`. Lost = FindAlarm runs the 5a `DoAlarm` stand-in to the nearest ready alarm console if the AI ever had a definite contact on the enemy (5b-4 replaces it with the alarm state). Cost if wrong: rule constants in `AiBrain`.
- **Panic (R-Panic).** A NonCombatant AI never enters combat or pursuit and never raises its alert [L]: a hurt, or a gunshot or melee noise or a central sight of a hostile within its neutral enemy range (its NEUT's, else 100: `AiProfile.EnemyRange`, amended in Task 10), starts or extends `AiState.Panic` for the CMBT panic timer of that cause (hurt / gunfire / melee / sight) plus a random 0–50 % more [L]; it plays the class's Panic varient (`CharacterController.PanicVarient`; the Panic varient is loaded since Task 10; a class without panic animations crouches), turns away from the enemy, never blocks, whimpers (Cower line) 45 ticks in and then every 1500–2000 ticks, stops 180 ticks after its cause is forgotten or gone [L], and returns to its job when the timer ends.
- **Callouts (D11, R-Callouts, new).** The class's ten vocalisation lines and chances (ONCC 0x2B0/0x2BC) are said with the AI's RNG through a new non-blocking `SoundState.Callout(line, at, speaker)`: a `SoundCueKind.Callout` cue (positional, on the dialogue bus, its own voice in Godot) whose subtitle `TextState` shows like a dialogue line when no dialogue subtitle shows and no cutscene runs. A callout never occupies the dialogue slot, so it never drops or delays a script's `sound_dialog_play`. 5b-1 says Startle, Alert (60–90 ticks after a rise without startle, unless fully alerted first), Pursue (120 ticks into a pursuit, then every 720–900), CheckBody (reaching a dead contact) and Cower; Taunt and the Super lines belong to 5b-3/5b-4. Why: script dialogue must win. Cost if wrong: one cue kind.
- **Event scripts (ai.md §1.1).** The CHAR Combat script runs once per character when it first enters combat; the Alarm script once when it first receives an alarm contact; both through `LevelWorld.RunEvent` in the Scripts phase (after the scheduler), queued by `AiSystem` during perception and thinking. Out-of-ammo and no-path stay hooks (5b-4, 5b-2). Levels 1–4 set none of them, so unit tests use synthetic scripts.
- **Alarms (R-Alarm, 5b-1 part).** `AiSystem.TripAlarm(group, cause)` gives every non-passive AI whose `AlarmGroups` has bit `group` a strong Alarm contact on the cause (default the player; alert High, then pursuit by the usual rules) and queues its Alarm script. Sources: `ai2_tripalarm group [character]` (registered, no longer a stub), a console's ActivateAlarm N event (`LevelWorld.OnObjectEvent`, cause = the console's user), and the 5a `ai2_doalarm` run, which ends in such a console use. The alarm run itself stays the 5a stand-in until 5b-4.
- **Difficulty (R-Difficulty).** `DifficultyFactors` are decoded and kept on `LevelData.Difficulty` with the Normal column (all ×1); nothing in 5b-1 multiplies by them (perception, hearing and timers do not depend on difficulty, ai.md §4.5).
- **Measured in Task 1.** The ONCC AI block layout (characters.md "Fields") matches OniSplit for all 690 classes. Levels 1–4 place 51 classes; the 250-unit, 55°/75° central cone belongs to TCTF_lite_1 and all 11 `generic_male_*` / `generic_female_*` civilians (ai.md §1.2 said generic_male_2 only).
- **Amended in Task 2 (CMBT panic slots, built-in profile).** The four panic timers are stored melee, gunfire, sight, hurt [L]; OniSplit labels them Hurt, GunFire, Melee, Sight. So CMBT 0 (and the built-in profile) panic for hurt 1200, gunfire 900, melee 600, sight 600 ticks, not 600/900/600/1200; the built-in profile's melee switch is ShortRange [L], not IfPunched. Range bands are stored long, medium, short, medium retreat, long retreat. ai.md and Task 10's panic test follow.
- **Amended in Task 3 (door AI fields).** DOOR 0x18 is an enum (all / shouting = danger, melee, gunshot / gunshot / none) [L], not a type mask: `DoorSoundAllow` replaces `AiSoundTypes`. A passing noise's distance is multiplied by 1 / (1 − muffle), and a muffle above 0.99 stops it [L] (`DoorClass.AiSoundDistanceFactor`; 0.5 → ×2 as before). `DoorClass.SoundMuffle` is renamed `AiSoundAttenuation`. All 23 AI-hearable impact entries make no audible sound.
- **Amended in Task 4 (sight set).** `NoSightCollision = Ghost | StairsUp | StairsDown | Transparent | Invisible` (0x208E), not `NoShotCollision | Transparent`; `BlocksSight` has no force-field clause and `Agqg.cs` is unchanged; the sight set is not a subset of the shot set. `BuiltLevel.PieceShapes` gains a third (Sight) shape; `BuiltLevel.SightShapes` names the hit piece.
- **Amended in Task 5 (noise emitters).** The half-way unimportant 60 noise belongs to the crouch-forward/back/left/right animations (rolls, Konoko's run slide) and Slide [L], not the crouch walk; a door class's AI noise is made when the door starts opening and when it starts closing [L]; melee hits and blocks weigh 1 / 1.5 / 2 by the part's damage (< 10 / ≥ 10 / ≥ 15) [L]; the gun-hit shout comes only from non-passive AIs (not the player) [L]; `WeaponTick` gains `int Mode = -1`; `LevelPhase.Perception` sits between Timer and Scripts, run after the input filters (`InputLock`, `TakeControl`) and before `Combat.Think()`; `AiNoiseChannel` is added right after `Doors`.
- **Measured in Task 6 (vision).** The vertical limit is ±50°, not ±40°: the original compares the stored cos 40° with the *sine* of the elevation [L] (test `Beyond_50_degrees_vertically_is_unseen`; ai.md §1.2, §2.1). Each of the three target points is classified and the best one with a clear sight ray counts (the original classifies one point and then rays to pelvis, head, feet). Looks are staggered by index × 13 (`AiVision.StaggerFactor`) [L]. Eye estimate: striker_easy_1 idle top 20.66 → eye 18.66, head bone 17.74. The Godot sight layer was checked in a real run (level 1: 18/18 glass panes stop `Cast`, pass `CastSight`).
- **Amended in Task 7 (knowledge and alert).** One anonymous contact for every sound without a cause [L]; `AiKnowledge.Hurt(attacker, melee, clock)` added; decays are checked every tick (the original every 60 ticks [L]). The alert decays **only on ticks on the job** (idle/patrol, not locked in) [L]: `AiAlert.Step(int clock, bool onJob)` replaces `Step(clock, fighting)`, and `AiAlert.LeaveCombat(int clock)` makes Combat High when a fight ends; `AiAlert.Set` (`ai2_setalert`) may set any level, even below the minimum [L]; `AiAlert.DecayTicks` added; `FirstAlertedAt` = first rise to ≥ medium since last below medium. Tasks 9–11 call `Step(clock, onJob: State == Job && !lockedIn)` and `LeaveCombat` when combat ends.
- **Amended in Task 8 (hearing).** `AiHearing.Hear` returns `IReadOnlyList<HeardNoise>`: up to two contacts, the cause's (definite/strong) then the victim's (strong) [L]; none on the hearer itself or on a dead character. `AiHearing.Reach(AiNoise, Fighter hearer, doors)` takes the hearer (range to the feet, doors on the line to the eye). `UnimportantCounter` promotes the 6th of a run of unimportant noises each within 240 ticks of the previous (the original counts gaps, i.e. the 7th, and other contacts restart it [L]). **For Task 9:** the original does *not* ignore unimportant noises: each heard one posts a strong UnimportantSound contact (alert Lull) and an AI at Low alert glances 30 ticks at a hostile's footstep [L]; the skeleton's "ignored unless promoted" is our choice (ai.md §2.2 note) — Task 9 decides and records it (decided: ruling "Unimportant noises", Task 9). `DoorState.CrossMargin` (1) added; `DoorTests.World` is internal, `DoorTests.Door` has `z`.
- **Unimportant noises (controller ruling, Task 9; the user chose "original behaviour, fixing obvious flaws").** As in the original [L], every heard unimportant noise about a hostile posts a strong `UnimportantSound` contact (alert lull): at lull alert nothing more happens, at low alert or above the AI glances 30 ticks (lazy below medium: no looks until its body has turned) and then, below its investigate level, returns to its job. The 6-in-240 promotion still applies (interesting: low alert, a 60-tick glance). Measured on box worlds with level 1's real classes (both sets): walking up to 30 units behind a guard is never heard (walk radius 25); walking to 20 units behind it, a lull guard hears 4 footsteps and does nothing, a low guard glances at the first and fights 18 ticks later.
- **Measured in Task 9 (the brain).** After a glance the original checks the pursuit distance again from where the AI stands [L], so a gunshot beyond the CMBT pursuit distance draws a 120-tick glance and a return to the job (test renamed `A_gunshot_beyond_the_pursuit_distance_glances_120_and_returns_to_the_job`); after the look-around and for a new target it measures from where the AI left its job [L] (straight lines in 5b-1). The decay of the contact an AI goes to pauses on the way [L]. In combat the target's last known position follows the target [L]; the combat check looks every 5 ticks at every hostile. A dead contact: walk to the body (`check body`), look InvestigateBodyDelay, return (the original walked back to the body again and again [L]: fixed). A friend's hit is no knowledge [L]; only hits that did damage count. An alarm run (5a stand-in) only raises the alert unless the AI is hit (then it fights back). Arrival uses a `MoveThroughPoint` errand with distance 12 (path `pursuit`). The playthrough needed no cheat (both sets green, level 2 opening at tick 38801 as before); the script-check's levels 1–2 are unchanged but for their hashes (AE level 12's `missing=` went from 1 to 2). `AiScenarioTests` needs the real classes, so it lives in `RealDataTests/` with the support file `AiWorlds` (level 1's real setups, particles, game sounds and combat profiles on box worlds).
- **Measured in Task 10 (startle, panic, callouts).** The startle and alert lines are said once per life [L] (cleared on revive). `MovementSet.Loaded` now includes the Panic varient (civilians, thugs, comguys, cops and Konoko have 14–16 panic animations; strikers none). `AiBrain.Body` gives the rules the character's live position and facing (a startle on the first tick needs it). A shot behind a low striker plays its back startle for 42 ticks before it moves (both sets); every class of levels 1–2 has the four startle animations; level 1's 18 classes have 29 distinct lines, all in its sound library. The forced-target startle exclusion is coded (`ContactPriority.Forced`) and tested with `ai2_attack` in Task 11. The playthrough needed no cheat (level 2 opening at tick 38801).
- **Measured in Task 11 (script hooks).** The three commands take the original's signatures (dump_docs [L]): `ai2_lookatchar` needs both characters, so "without one stops" does not exist — `AiBrain.LookAt` lasts while the AI stands on its job and ends when it leaves the job, gets a path (`ai2_dopath`) or the target dies or leaves. Registering `ai2_tripalarm` makes level 2's `ai2_tripalarm konoko 1` an argument-mismatch error as in the original (no check reaches it). `ai2_attack` [L]: a non-combatant only takes note (no fight); the forced target is perceived whatever its team and even while the AI ignores the player; a second order demotes the first (`AiKnowledge.Prioritize`, added); ours (not the original's): a forced target is pursued whatever the pursuit distance and a lost forced target is not swapped for another definite contact. `ScriptedBrain.ForcedTarget` is a read-only view of `AiBrain.Forced`; `Fighting` = combat. A console's ActivateAlarm used by an AI named that AI as the cause in the original, so its friends ignored it [L]: fixed, the cause is the AI's most important living hostile contact, else the player. The AI system's Scripts phase empties its queue before running it. Level 1's console 6 alerts `Alarm_Bay4_Striker_1/2`; level 2's groups 1 and 2 hold one placement each (`hall_striker_2`, `backup_thug_2`). The playthrough is unchanged (tick 38801, no cheat).
- **Amended in Task 12 (indicator and overlay).** `AwarenessMarks` gains `Outgoing(key, tick)` (the cross-fade's old glyph) and `GlyphOf`; `Awareness.Of(world, fighter)` (same file) samples awareness and `shown` (alive, hostile to the player, not the player, `HudVisibility.TrackEngagement`: no cutscene of any kind, no skip). The marks are fed every frame (they fade out in cutscenes and return afterwards) and drawn above the enemy bar's place with the bars' off-screen and occlusion tests (`HudMarks.OnScreen`/`Occluded`, shared), 16 pt bold UI font × (height / 480 × 0.75) in the marker colour. The debug overlay's AI line sits under the feet (clear of the L labels): `CharacterLabel.Ai(ai) · clock`; the L labels show `ai: …` only for living AIs. Setting key `[hud] awareness_indicator`. Measured: level 1 with `--ai-debug` at 120 FPS (display rate), state hash unchanged.
- **Measured in Task 13 (the ai-check).** `wait aware`/`hold` as planned, with three amendments: `suspicious` means any mark ("?" or "!": a sprint's glance turns into a fight within ~30 ticks, before a wait after the sprint can see the "?"); `hold` is a watch that runs *beside* the steps after it (the run fails on the first tick it breaks and finishes only when every hold has run out), so a hold can cover an input; `goto point X Y Z [FACING]` gained an optional facing (degrees). Guards are kept standing with `ai2_setmovementmode c stop` (`ai2_idle` is a stub outside the allow-list). Level 1 runs from save point 4 (`--from-save=4`: past the training, nobody spawned); the check prints the runner's line rewritten as `ai level N SET: stages S/S finished at tick T errors=E stubs=… missing=…`. Two scenarios changed to the closest faithful ones: (5) console 6's events run the level's `alarm_trig` first, which makes both group-4 strikers ignore the player and plays the alarm cutscene, so the alarm contact changes nothing for them (the scripted original); the stage checks the cutscene's end (`Alarm_Bay4_Striker_2` ordered to attack: combat; `Alarm_Bay4_Striker_1` high from its placement) and the alarm contact itself stays pinned by `AiRealDataTests` (scripts off); (7) group 1's only member `hall_striker_2` waits in an IgnorePlayer lock-in on its ambush path, so `ai2_tripalarm 1` changes nothing (`hold … unaware`), and group 2 is tripped by the level's own `backup_2` (`backup_thug_2` high, then pursuit). Level 2 deletes the intro's three ambush strikers and makes the partner cops passive (else they join the fights and their gunfire passes doors). Controls (not committed): with the door open, the level 1 guard leaves `unaware` at the first punch, the level 2 one too. Both sets: level 1 6/6 stages at tick 6968, level 2 4/4 at 5711 (AE) / 5709 (vanilla); windowed 117–119 FPS; the investigation behind the locked door ends about 4,700 ticks after the shot. The playthrough needed no cheat (tick 38801, unchanged).
- **Measured in Task 14 (frame time, determinism).** Level 2's 38 AIs on a flat box world around a running, shooting Konoko: the Perception phase (timed by a test system from the end of the Timer phase to the end of the Perception phase) has a median of 0.2 ms per tick, worst ≈ 1.4 ms (M1 Max). Levels 1 (save point 5) and 2 with scripts and every placement spawned hash alike over 3,000 ticks in two runs; the retry test passes on the first run (it pins Tasks 7–11). Windowed `--settle=300` with scripts and AI: levels 1–4 at 118–120 FPS in both sets. Windowed checks all passed but one range run (AE level 9 w4_psm, `15 FPS for 120 frames during heavy fire`) under foreign CPU load (8–11 headless Godot processes of another project); its re-run passed and the pre-5b-1 commit shows the same heavy-fire lows under that load.
- **Scenario tests (spec §4).** Simulation scenario tests run on `BoxCollisionWorld`s built to measure (rooms, a door piece, glass boxes) with the **real** class AI blocks, combat profiles, impact AI sounds and placements read from both data sets; the real level geometry is exercised by `scripts/ai-check.sh` in Godot. Why: Simulation has no triangle collision world, and a pure-C# one is 5b-2 nav work. Cost if wrong: a geometry-specific defect found only by the ai-check.
- **The playthrough stays green (spec §5 "Playthrough cheats").** The level 1 route already kills every fight with `chr_set_health` and moves the player with `goto`; with perception, enemies notice her later than the 5a stand-in did, so no new cheat is expected. If a leg fails after Task 9, 10 or 11, the fixes allowed, in this order, are `console ai2_passive <name> 1` for enemies on legs that test something else, then `console chr_invincible <player> 1` around a leg; each is commented in `scripts/playthroughs/level1.txt` and listed here as "Measured in Task N". Cost if wrong: route maintenance. Measured in Tasks 9, 10, 11 and 13: none needed (both sets, same tick 38801).
- **The awareness indicator (user decision, spec §3).** `ScriptedBrain.Awareness` (`AiAwareness`: Unaware, Suspicious, Alerted) is the data path into `game/`: Suspicious from the first glance or investigation until it is back on its job, Alerted from combat until its combat contact is lost (panic counts as Alerted). `AwarenessMarks<TKey>` (pure, `Presentation/`) fades each mark in/out over 12 ticks (≈ 0.2 s). `HudMarks` draws "?" or "!" above the head of every living character hostile to the player with the enemy bars' off-screen and occlusion tests, hidden during cutscenes and modal screens (the caller already hides the marks there) and when the setting `AwarenessIndicator` (settings file, default true) is off. Glyphs use the HUD font in the marker colour. Cost if wrong: presentation only.
- **The AI debug overlay (spec §3/§4).** F11 (free in Play and the viewer) toggles `AiDebugOverlay`; `--ai-debug` starts it on. It draws each AI's vision cones (central and peripheral, at the eye, along the view axis), the noise rings of `AiNoiseChannel.Recent` (the last 60 ticks, colour by type), and a label line per AI (`alert · state · top contact strength · clock`); the L labels gain the same AI line. Presentation only (not hashed). Cost if wrong: debug drawing.
- **The ai-check (spec §4).** `scripts/ai-check.sh` reuses the playthrough runner: per level and set it runs `--level=N --playthrough=scripts/ai-scenarios/levelN.txt` headless (`AI_HEADLESS=1`) or windowed, with new steps (`wait aware …`, `hold …`, Task 13) and prints `ai level N SET: stages S/S errors=E …`. Scenario files name only identifiers and use console lines as setup (`ai2_spawn`, `chr_teleport`, `door_lock`, `ai2_dopath`). Why: one runner, one step language. Cost if wrong: a second runner.

## Spec coverage

| Requirement (spec §6 5b-1, §3, §4) | Tasks |
|---|---|
| Decode ONCC AI block, CHAR AI fields | 1 |
| Decode CMBT (ranges, pursuit, panic, alarm), ONGS difficulty factors (Normal = 1) | 2 |
| AI-noise tables (impact effects, ONWC, DOOR) | 3 |
| AiNoise channel and emitters (footsteps by material, crouch/slide/taunt mid-animation, landing, melee hit × weight, throw, gunfire, impacts, gun-hit shout, `ai2_debug_makesound`) | 3, 5 |
| Vision: cone, staggered cycle, LOS through glass and invisible barriers (D1, D3, D4; force fields measured in Task 4) | 4, 6, 9 |
| Hearing: interim straight line + closed-door rule (D10), 6-in-240 promotion | 3, 8, 9 |
| Contacts, decay, priorities, alert and its decay | 7, 9 |
| Startle, glance, investigate (pursuit GoTo with the 5a mover), lost → job / keep looking / find alarm (D5, D9) | 9, 10 |
| Panic for non-combatants | 10 |
| Combat only on a definite contact or a hit, with the sparring brain | 9 |
| Forced target, `ai2_setalert`, `ai2_tripalarm`, ActivateAlarm, `ai2_lookatchar`, CHAR event scripts | 10, 11 |
| Callouts with subtitles (D11) | 10 |
| Awareness indicator (user decision), AI debug overlay (key + flag) | 12 |
| `ai-check.sh` stealth/hearing/pursuit/alarm scenarios on levels 1–2, both sets | 13 |
| Walk, duel, range, script and playthrough checks green; FPS ≥ 60 after `--settle=300` in levels 1–4 | every task; 13, 14 |
| Determinism (seeded per-AI RNG, no wall clock, D6 full simulation) | 7–11, 14 |

## File Structure

```
src/OniNextgen.Formats/
  Templates/Oncc.cs                           + OnccAiFlags, OnccVision, AiVocalisation, OnccVocalisations, OnccAi, Oncc.ReadAi
  Templates/CombatProfiles.cs                 (new) CMBT subset: CombatBehavior, MeleeOverride, NoGunBehavior, CombatProfile, CombatProfiles.Read
  Templates/DifficultySettings.cs             (new) ONGS difficulty factors: DifficultyFactors, DifficultySettings.Read
  Templates/AiSounds.cs                       (new) AiSoundType, AiSoundSpec (type + radius), shared by impact effects, doors, noises
  Templates/Impacts.cs                        + ImpactEffect.AiSound (EINO sound record AI fields)
  Templates/ObjectClasses.cs                  + DoorClass AI sound fields (type, radius, allowed types, attenuation)
  Domain/ImpactData.cs                        + AiSounds(impact, material, modifier)
  Domain/Placements.cs                        + CharacterPlacement AI fields (alert ×4, alarm groups, pursuit ×4, lost, NonCombatant, Omniscient)
  Domain/LevelCollision.cs, Level.cs, LevelLoader.cs   + SightCollision, LevelCollisionBuilder.BuildSight, Level.SightCollision
src/OniNextgen.Simulation/
  CollisionWorld.cs, BoxCollisionWorld.cs     ICollisionWorld.CastSight (default: Cast); Box.SeeThrough
  CombatClass.cs, Fighter.cs                  CombatClass.Ai, FighterSetup.Ai (OnccAi)
  CombatWorld.cs, ParticleWorld.cs, ParticleActions.cs   IAiNoiseSink Noise: impact-effect AI sounds of particles
  CharacterController.cs, MovementSet.cs      PanicVarient; the Panic varient is loaded (Task 10)
  Ai/AiNoise.cs                               AiNoise, AiNoiseSource, IAiNoiseSink, AiNoiseChannel (ILevelSystem), the emitters
  Ai/AiVision.cs                              Sighting, AiVision (cone function, look schedule, eye/axis/target points, LOS)
  Ai/AiKnowledge.cs                           ContactStrength, ContactKind, ContactPriority, AiContact, AiTimers, AiKnowledge
  Ai/AiAlert.cs                               AiAlert (raise, set, decay, the kind → level table)
  Ai/AiHearing.cs                             HeardNoise, AiHearing (interim rule, doors), UnimportantCounter (6 in 240)
  Ai/AiProfile.cs                             AiProfile (class AI + CHAR fields + CMBT, defaults)
  Ai/AiBrain.cs                               AiState, AiAwareness, AiDecision, AiBrain (the state machine)
  Ai/AiCallouts.cs                            AiCallouts (vocalisation lines, chances, timing)
  Ai/AiSystem.cs                              AiSystem (Perception phase, alarm groups, AI commands, event scripts)
  Level/ScriptedBrain.cs                      the body: executes AiDecision; Ai, Awareness; stand-in trigger removed
  Level/LevelWorld.cs                         LevelPhase.Perception; Noise and Ai systems
  Level/LevelData.cs                          CombatProfiles, Difficulty
  Level/Doors.cs                              DoorState.Closed, DoorState.Crosses
  Level/CharacterLabel.cs                     the AI line
  Level/Playthrough.cs                        steps `wait aware`, `hold`
  Level/ScriptCheck.cs                        stub allow-list unchanged (ai2_tripalarm now registered)
  Sound/GameSounds.cs                         footstep and landing AI noise
  Sound/SoundCue.cs, Sound/SoundState.cs      SoundCueKind.Callout, SoundState.Callout
  Level/TextState.cs                          callout subtitles
  Presentation/AwarenessMarks.cs              AwarenessMark, AwarenessMarks<TKey> (fade model)
tests/OniNextgen.Formats.Tests/
  Support/AiPayloads.cs                       synthetic ONCC AI blocks, CMBT, ONGS, EINO AI fields
  Support/AiWorlds.cs                         box worlds with rooms, a door and glass; guards of level 1's real classes (AiClasses)
  Support/PlacementPayloads.cs                CharSpec AI fields
  Templates/OnccAiTests.cs, CombatProfileTests.cs, DifficultySettingsTests.cs, ImpactTableTests.cs (extended), ObjectClassTests…
  Domain/PlacementTests.cs (extended), LevelCollisionTests.cs (extended)
  Simulation/SightCastTests.cs, AiNoiseTests.cs, AiVisionTests.cs, AiKnowledgeTests.cs, AiAlertTests.cs, AiHearingTests.cs,
             AiBrainTests.cs, AiStartleTests.cs, AiPanicTests.cs, AiCalloutTests.cs, AiCommandTests.cs, MovementSetTests.cs,
             AlarmTests.cs, AwarenessMarksTests.cs, ScriptedBrainTests.cs (stand-in tests rewritten), PlaythroughTests.cs (extended),
             CharacterLabelTests.cs (extended), DialogueTests.cs (extended), CheckpointTests.cs (extended)
  RealDataTests/AiDataRealDataTests.cs, AiNoiseRealDataTests.cs, LevelCollisionRealDataTests.cs (extended), AiRealDataTests.cs,
             AiScenarioTests.cs (moved here in Task 9: it needs the real classes)
  Viewer/ViewerArgsTests.cs                   --ai-debug
game/
  src/LevelBuilder.cs, GodotCollisionWorld.cs sight layer and CastSight
  src/HudMarks.cs, HudLayer.cs, Settings.cs   awareness marks; AwarenessIndicator setting
  src/AiDebugOverlay.cs                       (new) cones, noise rings, AI labels
  src/Main.cs, PlayMode.cs, ViewerArgs.cs, DebugOverlay.cs   F11, --ai-debug, help line
  src/SoundPlayer.cs                          callout voices
scripts/ai-check.sh                           (new) stealth, hearing, pursuit, alarm scenarios, levels 1–2, both sets
scripts/ai-scenarios/level1.txt, level2.txt   (new) scenario routes (identifiers only)
scripts/playthroughs/level1.txt               only if the ruling "The playthrough stays green" needs a cheat
docs/formats/ai.md, characters.md, sound.md   measured offsets, as-built notes (eye height, head vs body, sight set)
docs/viewer-checklist.md                      + milestone 5b-1 section
README.md                                     indicator setting, F11, --ai-debug, ai-check
```

---

### Task 1: Class and placement AI data (ONCC AI block, CHAR AI fields)

Decode the rest of the ONCC AI block (0x128–0x433; characters.md lists only the parts 4b used): the AI flags, rotation
speed, dodge timing, the combat timers and chances, the class's default CMBT and MELE ids, the ten vocalisations (0x2B0
chances, 0x2BC names), the vision cone, the memory (HostileThreat) and alert-decay (FriendlyThreat) timers and the
hearing acuity, with offsets measured against OniSplit's XML and written into characters.md. Carry them into the
simulation as `CombatClass.Ai` / `FighterSetup.Ai`, and put the CHAR AI fields `CharObject` already reads onto
`CharacterPlacement`.

Measured while building this task (characters.md "Fields", ai.md §1.2):
- Layout (instance offsets, header included): 0x128 uint32 flags (0x1 NoStartleAnim, 0x2 EnableMeleeFireDodge, 0x4
  ShootDodge, 0x8 RunAwayDodge, 0x10 NotUsed: the bit values follow from the 11 distinct flag words of the 124 AE
  classes against OniSplit's names), 0x12C float rotation speed, 0x134 int32 dodge react frames, 0x138 / 0x13C float
  dodge time / weight scale, 0x294–0x2A8 six int32 (DeadMakeSureDelay, InvestigateBodyDelay, LostContactDelay,
  DeadTauntChance, GoForGunChance, RunPickupChance), 0x2AC / 0x2AE int16 default CMBT / MELE ids, 0x2B0 ten uint8
  chances (+2 bytes padding), 0x2BC ten char[32] ambient names, 0x3FC seven vision floats, 0x418 three contact
  (HostileThreat) timers, 0x424 three alert (FriendlyThreat) timers, 0x430 float hearing acuity; the block ends at
  0x433. All 124 AE and 566 vanilla classes match OniSplit field by field.
- OniSplit calls the sixth vocalisation "Cover"; we call it `Cower` (the panic whimper, ai.md §3).
- Levels 1–4 place **51** classes (not only the 22 ai.md §1.2 compared). All share striker_easy_1's vision distances,
  cones and timers, except TCTF_lite_1 and all 11 civilians (`generic_male_*`, `generic_female_*`), which see 250
  centrally with a 55°/75° central cone. ai.md §1.2 is corrected accordingly; the real-data test checks all 51.
- `CharacterPlacement` keeps its defaults public as `DefaultAlert` and `DefaultPursuit` (the placement-less defaults
  Task 9 uses). `SyntheticCharacters.Write` gains `guardAi` so a synthetic class can carry an AI block.

**Files:**
- Modify: `src/OniNextgen.Formats/Templates/Oncc.cs`, `src/OniNextgen.Formats/Domain/Placements.cs`, `src/OniNextgen.Simulation/CombatClass.cs`, `src/OniNextgen.Simulation/Fighter.cs` (FighterSetup), `docs/formats/characters.md`, `docs/formats/ai.md` (§1.2: the civilians' cone)
- Test (create): `tests/OniNextgen.Formats.Tests/Templates/OnccAiTests.cs`, `tests/OniNextgen.Formats.Tests/Support/AiPayloads.cs`, `tests/OniNextgen.Formats.Tests/RealDataTests/AiDataRealDataTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Support/PlacementPayloads.cs`, `tests/OniNextgen.Formats.Tests/Support/SyntheticCharacters.cs`, `tests/OniNextgen.Formats.Tests/Domain/PlacementTests.cs`, `tests/OniNextgen.Formats.Tests/RealDataTests/OniSplitCharacterTests.cs`, `tests/OniNextgen.Formats.Tests/Simulation/CombatDataTests.cs`

**Interfaces:**
- Consumes: `InstanceReader`, `InstanceRef`, `Oncc.MinSize`, `CharObject` (its `Alert`, `AlarmGroups`, `Pursuit`, `LostContact`, `Flags`), `CharacterAlert`, `CharacterPursuit`, `CharacterLostBehavior`, `CharacterFlags`, `CombatClassLoader.Load`, `FighterSetup.From`, `OniSplitXml`, `RealData`, `DatFileBuilder`, `SyntheticCharacters`, `SoundLibraryLoader`.
- Produces (namespace `OniNextgen.Formats.Templates` unless noted):
  - `[Flags] enum OnccAiFlags : uint { None = 0, NoStartleAnim = 0x1, EnableMeleeFireDodge = 0x2, ShootDodge = 0x4, RunAwayDodge = 0x8, NotUsed = 0x10 }`.
  - `sealed record OnccVision(float CentralDistance, float PeripheralDistance, float VerticalRange, float CentralRange, float CentralMax, float PeripheralRange, float PeripheralMax)` (the five range fields are the stored cosines).
  - `enum AiVocalisation { Taunt, Alert, Startle, CheckBody, Pursue, Cower, SuperPunch, SuperKick, Super3, Super4 }`; `sealed record OnccVocalisations(IReadOnlyList<int> Chances, IReadOnlyList<string> Lines)` (10 each, `AiVocalisation` order; chance in percent; "" = none) with `static readonly OnccVocalisations None`, `string Line(AiVocalisation v)` and `int Chance(AiVocalisation v)`.
  - `sealed record OnccAi(OnccAiFlags Flags, float RotationSpeed, int DodgeReactFrames, float DodgeTimeScale, float DodgeWeightScale, int DeadMakeSureDelay, int InvestigateBodyDelay, int LostContactDelay, int DeadTauntChance, int GoForGunChance, int RunPickupChance, int DefaultCombatId, int DefaultMeleeId, OnccVocalisations Vocalisations, OnccVision Vision, int ContactDefiniteTicks, int ContactStrongTicks, int ContactWeakTicks, int AlertHighTicks, int AlertMediumTicks, int AlertLowTicks, float EarshotRadius)` — `Contact*Ticks` = OniSplit's HostileThreat Definite/Strong/Weak timers, `Alert*Ticks` = its FriendlyThreat timers (ai.md §1.2: the names are misleading); `static readonly OnccAi Default` (striker_easy_1's values, `OnccVocalisations.None`).
  - `const int Oncc.VocalisationCount = 10, Oncc.VocalisationNameLength = 32`; `static OnccAi Oncc.ReadAi(InstanceRef instance)`.
  - `CombatClass.Ai` (`OnccAi`, init, default `OnccAi.Default`; `CombatClassLoader.Load` fills it), `FighterSetup.Ai` (same; `FighterSetup.From` copies it) — namespace `OniNextgen.Simulation`.
  - `CharacterPlacement` (namespace `OniNextgen.Formats.Domain`) gains `IReadOnlyList<CharacterAlert> Alert` (initial, minimum, job start, investigate; default Low, Low, Low, Medium), `CharacterAlert InitialAlert`, `MinimumAlert`, `JobStartAlert`, `InvestigateAlert` (views), `uint AlarmGroups`, `IReadOnlyList<CharacterPursuit> Pursuit` (strong-unseen, weak-unseen, strong-seen, weak-seen; default Look, Forget, Look, Look), `CharacterLostBehavior LostContact` (default ReturnToJob), `bool NonCombatant`, `bool Omniscient` (flags 0x8, 0x100), `bool InAlarmGroup(int group)` (bit `1 << group`, groups 0–31), `static readonly IReadOnlyList<CharacterAlert> DefaultAlert`, `static readonly IReadOnlyList<CharacterPursuit> DefaultPursuit`; `CharacterPlacement.From` copies them.
  - Test support: `AiPayloads.OnccAi(OnccAi ai, byte[]? into = null)` writes the block into a synthetic ONCC payload (a zeroed 0xCA0-byte class by default) at the measured offsets and returns it; `CharSpec` gains optional `CharacterAlert[]? Alert`, `uint? AlarmGroups`, `CharacterPursuit[]? Pursuit`, `CharacterLostBehavior? LostContact` (null keeps the old bytes: Lull/Low/Lull/Lull, 0x5, Look/None/None/None, KeepLooking); `SyntheticCharacters.Write(…, OnccAi? guardAi = null)`.

- [ ] **Step 1: Test support: the ONCC AI block writer and the CHAR AI fields**

Create `tests/OniNextgen.Formats.Tests/Support/AiPayloads.cs`:
```csharp
using System.Buffers.Binary;
using System.Text;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Synthetic AI data: the ONCC AI block (characters.md, "AI block").</summary>
public static class AiPayloads
{
    /// <summary>
    /// Writes <paramref name="ai"/> into an ONCC payload at the measured offsets (instance offsets − 8) and returns it;
    /// without <paramref name="into"/> a zeroed 0xCA0-byte class is made.
    /// </summary>
    public static byte[] OnccAi(OnccAi ai, byte[]? into = null)
    {
        var d = into ?? new byte[0xCA0 - 8];
        void U32(int at, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(at - 8), v);
        void I32(int at, int v) => BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(at - 8), v);
        void I16(int at, int v) => BinaryPrimitives.WriteInt16LittleEndian(d.AsSpan(at - 8), (short)v);
        void F32(int at, float v) => BinaryPrimitives.WriteSingleLittleEndian(d.AsSpan(at - 8), v);

        U32(0x128, (uint)ai.Flags);
        F32(0x12C, ai.RotationSpeed);
        I32(0x134, ai.DodgeReactFrames);
        F32(0x138, ai.DodgeTimeScale);
        F32(0x13C, ai.DodgeWeightScale);
        I32(0x294, ai.DeadMakeSureDelay);
        I32(0x298, ai.InvestigateBodyDelay);
        I32(0x29C, ai.LostContactDelay);
        I32(0x2A0, ai.DeadTauntChance);
        I32(0x2A4, ai.GoForGunChance);
        I32(0x2A8, ai.RunPickupChance);
        I16(0x2AC, ai.DefaultCombatId);
        I16(0x2AE, ai.DefaultMeleeId);
        for (int i = 0; i < Oncc.VocalisationCount; i++)
        {
            d[0x2B0 - 8 + i] = (byte)ai.Vocalisations.Chances[i];
            int at = 0x2BC - 8 + i * Oncc.VocalisationNameLength;
            Array.Clear(d, at, Oncc.VocalisationNameLength);
            Encoding.Latin1.GetBytes(ai.Vocalisations.Lines[i]).CopyTo(d, at);
        }
        var v = ai.Vision;
        F32(0x3FC, v.CentralDistance);
        F32(0x400, v.PeripheralDistance);
        F32(0x404, v.VerticalRange);
        F32(0x408, v.CentralRange);
        F32(0x40C, v.CentralMax);
        F32(0x410, v.PeripheralRange);
        F32(0x414, v.PeripheralMax);
        I32(0x418, ai.ContactDefiniteTicks);
        I32(0x41C, ai.ContactStrongTicks);
        I32(0x420, ai.ContactWeakTicks);
        I32(0x424, ai.AlertHighTicks);
        I32(0x428, ai.AlertMediumTicks);
        I32(0x42C, ai.AlertLowTicks);
        F32(0x430, ai.EarshotRadius);
        return d;
    }
}
```

In `tests/OniNextgen.Formats.Tests/Support/PlacementPayloads.cs`, replace:
```csharp
namespace OniNextgen.Formats.Tests.Support;

/// <summary>One synthetic CHAR object.</summary>
public sealed record CharSpec(uint Id, string ClassName, string Name, Vector3 Position, float FacingDegrees,
    CharacterFlags Flags = CharacterFlags.None, CharacterTeam Team = CharacterTeam.Syndicate, string Weapon = "w1_tap",
    ushort SpareClips = 3, ushort SpareCells = 0, uint AmmoPercentage = 100);

public static class PlacementPayloads
{
```
with:
```csharp
namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// One synthetic CHAR object. Without <see cref="Alert"/>, <see cref="AlarmGroups"/>, <see cref="Pursuit"/> and
/// <see cref="LostContact"/> the AI fields get recognisable values (alert Lull/Low/Lull/Lull, groups 0x5, pursuit
/// Look/None/None/None, KeepLooking).
/// </summary>
public sealed record CharSpec(uint Id, string ClassName, string Name, Vector3 Position, float FacingDegrees,
    CharacterFlags Flags = CharacterFlags.None, CharacterTeam Team = CharacterTeam.Syndicate, string Weapon = "w1_tap",
    ushort SpareClips = 3, ushort SpareCells = 0, uint AmmoPercentage = 100, CharacterAlert[]? Alert = null,
    uint? AlarmGroups = null, CharacterPursuit[]? Pursuit = null, CharacterLostBehavior? LostContact = null);

public static class PlacementPayloads
{
```

In `tests/OniNextgen.Formats.Tests/Support/PlacementPayloads.cs`, replace:
```csharp
        BinaryPrimitives.WriteUInt16LittleEndian(s[0x1DC..], c.SpareCells);    // energy cell use
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x1F0..], (uint)c.Team);
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x1F4..], c.AmmoPercentage);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x1FC..], (int)CharacterAlert.Low);
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x208..], 0x5);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x20C..], (int)CharacterPursuit.Look);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x21C..], (int)CharacterLostBehavior.KeepLooking);
        return d;
    }
```
with:
```csharp
        BinaryPrimitives.WriteUInt16LittleEndian(s[0x1DC..], c.SpareCells);    // energy cell use
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x1F0..], (uint)c.Team);
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x1F4..], c.AmmoPercentage);
        var alert = c.Alert ?? new[] { CharacterAlert.Lull, CharacterAlert.Low, CharacterAlert.Lull, CharacterAlert.Lull };
        for (int i = 0; i < 4; i++) BinaryPrimitives.WriteInt32LittleEndian(s[(0x1F8 + 4 * i)..], (int)alert[i]);
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x208..], c.AlarmGroups ?? 0x5);
        var pursuit = c.Pursuit ?? new[] { CharacterPursuit.Look, CharacterPursuit.None, CharacterPursuit.None, CharacterPursuit.None };
        for (int i = 0; i < 4; i++) BinaryPrimitives.WriteInt32LittleEndian(s[(0x20C + 4 * i)..], (int)pursuit[i]);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x21C..], (int)(c.LostContact ?? CharacterLostBehavior.KeepLooking));
        return d;
    }
```

In `tests/OniNextgen.Formats.Tests/Support/SyntheticCharacters.cs`, replace:
```csharp
///   and ONCCsniper (TRAC placeholder TRACTanker_animations, which exists nowhere), plus a minimal ONLV/AKEV level.
/// With <paramref name="level1CopyOfKonoko"/> level1 also holds a distinguishable ONCCkonoko_generic (TRBSguard_body, scale 2).
/// <paramref name="level1Extras"/> may add instances to level1 (e.g. placements) before it is written.
/// </summary>
public static class SyntheticCharacters
{
    public static void Write(string folder, uint headFormat = 1, Action<DatFileBuilder, RawBlob>? level1Extras = null,
        bool level1CopyOfKonoko = false)
    {
        var raw0 = new RawBlob();
        var g = new DatFileBuilder();
```
with:
```csharp
///   and ONCCsniper (TRAC placeholder TRACTanker_animations, which exists nowhere), plus a minimal ONLV/AKEV level.
/// With <paramref name="level1CopyOfKonoko"/> level1 also holds a distinguishable ONCCkonoko_generic (TRBSguard_body, scale 2).
/// <paramref name="level1Extras"/> may add instances to level1 (e.g. placements) before it is written.
/// <paramref name="guardAi"/> writes an ONCC AI block into ONCCguard (characters.md "AI block").
/// </summary>
public static class SyntheticCharacters
{
    public static void Write(string folder, uint headFormat = 1, Action<DatFileBuilder, RawBlob>? level1Extras = null,
        bool level1CopyOfKonoko = false, OnccAi? guardAi = null)
    {
        var raw0 = new RawBlob();
        var g = new DatFileBuilder();
```

In `tests/OniNextgen.Formats.Tests/Support/SyntheticCharacters.cs`, replace:
```csharp
        int trma1 = AddTextures(l, "TRMAguard", guardSkin, guardSkin);
        int coreHere = l.AddPlaceholder("TRAC", "TRACkonoko_core");
        int tanker = l.AddPlaceholder("TRAC", "TRACTanker_animations");
        AddClass(l, "ONCCguard", body1, trma1, coreHere, 1.7f, 1.8f);
        AddClass(l, "ONCCsniper", body1, trma1, tanker, 1, 1);
        // A second copy of konoko_generic in a level file: its own body (guard's) and body size 1.9..2.1 (scale 2).
        if (level1CopyOfKonoko) AddClass(l, "ONCCkonoko_generic", body1, trma1, coreHere, 1.9f, 2.1f);
```
with:
```csharp
        int trma1 = AddTextures(l, "TRMAguard", guardSkin, guardSkin);
        int coreHere = l.AddPlaceholder("TRAC", "TRACkonoko_core");
        int tanker = l.AddPlaceholder("TRAC", "TRACTanker_animations");
        var guard = ClassPayload(body1, trma1, coreHere, 1.7f, 1.8f);
        l.Add("ONCC", "ONCCguard", guardAi is null ? guard : AiPayloads.OnccAi(guardAi, guard));
        AddClass(l, "ONCCsniper", body1, trma1, tanker, 1, 1);
        // A second copy of konoko_generic in a level file: its own body (guard's) and body size 1.9..2.1 (scale 2).
        if (level1CopyOfKonoko) AddClass(l, "ONCCkonoko_generic", body1, trma1, coreHere, 1.9f, 2.1f);
```

- [ ] **Step 2: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Templates/OnccAiTests.cs`:
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class OnccAiTests
{
    private static readonly OnccAi Sample = new(OnccAiFlags.NoStartleAnim | OnccAiFlags.ShootDodge | OnccAiFlags.NotUsed,
        1.5f, 15, 0.75f, 0.85f, 91, 241, 181, 41, 31, 42, 14, -1,
        new OnccVocalisations(new[] { 100, 90, 80, 70, 60, 0, 50, 40, 30, 20 },
            new[] { "taunt_a", "alert_b", "startle_c", "check_d", "pursue_e", "", "punch_f", "kick_g", "s3", "s4_with_31_characters_padded_xx" }),
        new OnccVision(250, 150, 0.766044438f, 0.57357645f, 0.258819f, 0.1736482f, -0.42261824f),
        181, 901, 3601, 3602, 18001, 36001, 1.25f);

    private static InstanceRef Instance(byte[] payload)
    {
        var b = new DatFileBuilder();
        b.Add("ONCC", "ONCCguard", payload);
        return new InstanceRef(InstanceFile.Parse("t.dat", b.Build()), 0);
    }

    [Fact]
    public void Reads_every_ai_field_at_its_offset()
    {
        var ai = Oncc.ReadAi(Instance(AiPayloads.OnccAi(Sample)));

        Assert.Equal((Sample.Flags, 1.5f, 15, 0.75f, 0.85f), (ai.Flags, ai.RotationSpeed, ai.DodgeReactFrames, ai.DodgeTimeScale, ai.DodgeWeightScale));
        Assert.Equal((91, 241, 181, 41, 31, 42), (ai.DeadMakeSureDelay, ai.InvestigateBodyDelay, ai.LostContactDelay,
            ai.DeadTauntChance, ai.GoForGunChance, ai.RunPickupChance));
        Assert.Equal((14, -1), (ai.DefaultCombatId, ai.DefaultMeleeId));
        Assert.Equal(Sample.Vision, ai.Vision);
        Assert.Equal((181, 901, 3601), (ai.ContactDefiniteTicks, ai.ContactStrongTicks, ai.ContactWeakTicks));
        Assert.Equal((3602, 18001, 36001), (ai.AlertHighTicks, ai.AlertMediumTicks, ai.AlertLowTicks));
        Assert.Equal(1.25f, ai.EarshotRadius);
        Assert.Equal(Sample.Vocalisations.Chances, ai.Vocalisations.Chances);
        Assert.Equal(Sample.Vocalisations.Lines, ai.Vocalisations.Lines);
    }

    [Fact]
    public void Vocalisations_keep_their_order_and_empty_lines()
    {
        var v = Oncc.ReadAi(Instance(AiPayloads.OnccAi(Sample))).Vocalisations;

        Assert.Equal(10, v.Lines.Count);
        Assert.Equal(("startle_c", 80), (v.Line(AiVocalisation.Startle), v.Chance(AiVocalisation.Startle)));
        Assert.Equal(("pursue_e", 60), (v.Line(AiVocalisation.Pursue), v.Chance(AiVocalisation.Pursue)));
        Assert.Equal(("", 0), (v.Line(AiVocalisation.Cower), v.Chance(AiVocalisation.Cower)));
        Assert.Equal(("s4_with_31_characters_padded_xx", 20), (v.Line(AiVocalisation.Super4), v.Chance(AiVocalisation.Super4)));
        Assert.All(OnccVocalisations.None.Lines, l => Assert.Equal("", l));
        Assert.All(OnccVocalisations.None.Chances, c => Assert.Equal(0, c));
    }

    [Fact]
    public void Short_instance_is_a_format_error()
    {
        var ex = Assert.Throws<OniFormatException>(() => Oncc.ReadAi(Instance(new byte[0x430])));

        Assert.Contains("expected at least 0xC98", ex.Message);
    }

    [Fact]
    public void Default_is_striker_easy_1_without_vocalisations()
    {
        var d = OnccAi.Default;

        Assert.Equal(new OnccVision(475, 150, 0.766044438f, 0.819152057f, 0.57357645f, 0.1736482f, -0.42261824f), d.Vision);
        Assert.Equal((180, 900, 3600, 3600, 18000, 36000, 1f), (d.ContactDefiniteTicks, d.ContactStrongTicks,
            d.ContactWeakTicks, d.AlertHighTicks, d.AlertMediumTicks, d.AlertLowTicks, d.EarshotRadius));
        Assert.Equal((0, 2, 240), (d.DefaultCombatId, d.DefaultMeleeId, d.InvestigateBodyDelay));
        Assert.Same(OnccVocalisations.None, d.Vocalisations);
    }
}
```

In `tests/OniNextgen.Formats.Tests/Domain/PlacementTests.cs`, replace:
```csharp
        Assert.Equal((-1, -1, -1, false), (p.CombatId, p.MeleeId, p.NeutralId, p.HasLsi));
    }

    /// <summary>
    /// A level file with an ONLV linking an AISA (two setups) and a CRSA (3 slots, 1 pre-placed), a PATR list (two paths
    /// sharing a patrol id, one unreadable) and a NEUT list.
```
with:
```csharp
        Assert.Equal((-1, -1, -1, false), (p.CombatId, p.MeleeId, p.NeutralId, p.HasLsi));
    }

    [Fact]
    public void Placement_carries_alert_pursuit_alarm_groups_and_lost_contact()
    {
        var spec = Guard with
        {
            Flags = CharacterFlags.NonCombatant | CharacterFlags.Omniscient,
            Alert = new[] { CharacterAlert.Lull, CharacterAlert.Low, CharacterAlert.Medium, CharacterAlert.High },
            AlarmGroups = 0x6002,
            Pursuit = new[] { CharacterPursuit.Hunt, CharacterPursuit.Look, CharacterPursuit.GoTo, CharacterPursuit.Glance },
            LostContact = CharacterLostBehavior.FindAlarm,
        };

        var p = CharacterPlacement.From(CharObjects.Read(
            Objc.Parse(PlacementPayloads.ObjectList(PlacementPayloads.CharObject(spec)), "t").Objects[0], "t"));

        Assert.Equal(spec.Alert, p.Alert);
        Assert.Equal((CharacterAlert.Lull, CharacterAlert.Low, CharacterAlert.Medium, CharacterAlert.High),
            (p.InitialAlert, p.MinimumAlert, p.JobStartAlert, p.InvestigateAlert));
        Assert.Equal(0x6002u, p.AlarmGroups);
        Assert.Equal(spec.Pursuit, p.Pursuit);
        Assert.Equal(CharacterLostBehavior.FindAlarm, p.LostContact);
        Assert.Equal((true, true), (p.NonCombatant, p.Omniscient));
    }

    [Fact]
    public void Placement_defaults_are_the_original_defaults()
    {
        var p = new CharacterPlacement(1, "c", "n", "", Vector3.Zero, 0, CharacterFlags.None, CharacterTeam.Syndicate);

        Assert.Equal(new[] { CharacterAlert.Low, CharacterAlert.Low, CharacterAlert.Low, CharacterAlert.Medium }, p.Alert);
        Assert.Equal(new[] { CharacterPursuit.Look, CharacterPursuit.Forget, CharacterPursuit.Look, CharacterPursuit.Look }, p.Pursuit);
        Assert.Equal((0u, CharacterLostBehavior.ReturnToJob), (p.AlarmGroups, p.LostContact));
        Assert.Equal((false, false), (p.NonCombatant, p.Omniscient));
    }

    [Fact]
    public void Alarm_group_bit_is_one_shifted_by_the_group()
    {
        var p = new CharacterPlacement(1, "c", "n", "", Vector3.Zero, 0, CharacterFlags.None, CharacterTeam.Syndicate)
        {
            AlarmGroups = 16 | 0x8000_0000,
        };

        Assert.True(p.InAlarmGroup(4));
        Assert.True(p.InAlarmGroup(31));
        Assert.Equal(new[] { 4, 31 }, Enumerable.Range(-2, 40).Where(p.InAlarmGroup));
    }

    /// <summary>
    /// A level file with an ONLV linking an AISA (two setups) and a CRSA (3 slots, 1 pre-placed), a PATR list (two paths
    /// sharing a patrol id, one unreadable) and a NEUT list.
```

In `tests/OniNextgen.Formats.Tests/Simulation/CombatDataTests.cs`, replace:
```csharp
        Assert.Equal(50, player.Placement.AdditionalHealth);                    // PlacementPayloads writes 50 at 0x1C8
        Assert.Equal(50, player.Health);
    }
}
```
with:
```csharp
        Assert.Equal(50, player.Placement.AdditionalHealth);                    // PlacementPayloads writes 50 at 0x1C8
        Assert.Equal(50, player.Health);
    }

    [Fact]
    public void Class_ai_block_reaches_the_fighter_setup()
    {
        var ai = OnccAi.Default with
        {
            Flags = OnccAiFlags.NoStartleAnim,
            Vision = OnccAi.Default.Vision with { CentralDistance = 250 },
            ContactDefiniteTicks = 120,
            EarshotRadius = 1.5f,
        };
        using var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path, guardAi: ai, level1Extras: (b, raw) => PlacementPayloads.AddCharacters(b, raw,
            new CharSpec(1, "guard", "char_1", new Vector3(5, 0, 5), 0),
            new CharSpec(2, "konoko_generic", "char_0", new Vector3(10, 2, -3), 90, CharacterFlags.IsPlayer)));
        using var data = GameData.Open(dir.Path);

        var classes = CombatClassLoader.LoadPlaced(data, 1);
        var setup = FighterSetup.From(classes[0]);

        Assert.Equal((OnccAiFlags.NoStartleAnim, 250f, 120, 1.5f),
            (setup.Ai.Flags, setup.Ai.Vision.CentralDistance, setup.Ai.ContactDefiniteTicks, setup.Ai.EarshotRadius));
        Assert.Same(classes[0].Ai, setup.Ai);
        Assert.Equal(0f, classes[1].Ai.Vision.CentralDistance);                  // konoko_generic has a zeroed block
        Assert.Same(OnccAi.Default, new FighterSetup { Name = "x", Moves = classes[0].Moves, Shape = setup.Shape }.Ai);
    }
}
```

In `tests/OniNextgen.Formats.Tests/RealDataTests/OniSplitCharacterTests.cs`, replace:
```csharp
        Assert.Equal(124 + 566, compared);
    }

    /// <summary>Tokens that parse as numbers become float32 round-trip text (OniSplit prints more digits).</summary>
    private static string Numbers(string text) => string.Join(" ", text.Split(' ').Select(t =>
        float.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? OniSplitXml.Text(f) : t));
```
with:
```csharp
        Assert.Equal(124 + 566, compared);
    }

    /// <summary>
    /// The AI block of every class (AE level0, vanilla level files) against OniSplit's ONCC XML (AIConstants without the
    /// dazed frames, aim prediction and weapon skills, which the tests above cover): flags, rotation speed, dodge timing,
    /// combat delays and chances, default CMBT and MELE ids, the vocalisations, the vision cone, the six timers and the
    /// hearing acuity.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Ai_block_matches_OniSplit_xml()
    {
        var failures = new List<string>();
        int compared = 0;
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int n in set == "ae" ? new[] { 0 } : data.LevelNumbers.ToArray())
            {
                using var files = data.OpenFiles(n);
                string xml = Path.Combine(RealData.Reference!, set, $"level{n}_Final", n == 0 ? "xml" : "xml-chars");
                foreach (var d in files.Level.Instances.Where(d => d.Tag == Oncc.Id && !d.IsPlaceholder))
                {
                    var ai = Oncc.ReadAi(new InstanceRef(files.Level, d.Index));
                    var a = OniSplitXml.Root(OniSplitXml.FileFor(xml, d.Name!)).Element("AIConstants")!;
                    string F(float v) => OniSplitXml.Text(v);
                    var v = ai.Vision;
                    var ours = string.Join(" | ", string.Join(" ", OniSplitXml.Names(ai.Flags).Split(' ', StringSplitOptions.RemoveEmptyEntries)),
                        $"{F(ai.RotationSpeed)} {I(ai.DodgeReactFrames)} {F(ai.DodgeTimeScale)} {F(ai.DodgeWeightScale)}",
                        $"{I(ai.DeadMakeSureDelay)} {I(ai.InvestigateBodyDelay)} {I(ai.LostContactDelay)} {I(ai.DeadTauntChance)} {I(ai.GoForGunChance)} {I(ai.RunPickupChance)} {I(ai.DefaultCombatId)} {I(ai.DefaultMeleeId)}",
                        string.Join(" ", ai.Vocalisations.Chances.Select(I)), string.Join(" ", ai.Vocalisations.Lines.Select(l => $"[{l}]")),
                        $"{F(v.CentralDistance)} {F(v.PeripheralDistance)} {F(v.VerticalRange)} {F(v.CentralRange)} {F(v.CentralMax)} {F(v.PeripheralRange)} {F(v.PeripheralMax)}",
                        $"{I(ai.ContactDefiniteTicks)} {I(ai.ContactStrongTicks)} {I(ai.ContactWeakTicks)} {I(ai.AlertHighTicks)} {I(ai.AlertMediumTicks)} {I(ai.AlertLowTicks)} {F(ai.EarshotRadius)}");
                    string X(string name) => a.Element(name)!.Value.Trim();
                    var sounds = a.Element("SoundConstants")!.Elements().Select(e => e.Value.Trim()).ToList();
                    var theirs = string.Join(" | ", X("Flags"),
                        $"{X("RotationSpeed")} {X("DodgeReactFrames")} {X("DodgeTimeScale")} {X("DodgeWeightScale")}",
                        string.Join(" ", new[] { "DeadMakeSureDelay", "InvestigateBodyDelay", "LostContactDelay", "DeadTauntChance",
                            "GoForGunChance", "RunPickupChance", "CombatId", "MeleeId" }.Select(X)),
                        string.Join(" ", sounds.Take(10)), string.Join(" ", sounds.Skip(10).Select(l => $"[{l}]")),
                        string.Join(" ", a.Element("VisionConstants")!.Elements().Select(e => e.Value.Trim())),
                        string.Join(" ", new[] { "HostileThreatDefiniteTimer", "HostileThreatStrongTimer", "HostileThreatWeakTimer",
                            "FriendlyThreatDefiniteTimer", "FriendlyThreatStrongTimer", "FriendlyThreatWeakTimer", "EarshotRadius" }.Select(X)));
                    if (Numbers(ours) != Numbers(theirs)) failures.Add($"{set} {files.Level.FileName} {d.Name}:\n  ours     {ours}\n  OniSplit {theirs}");
                    compared++;
                }
            }
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(10))}");
        Assert.Equal(124 + 566, compared);
    }

    /// <summary>Tokens that parse as numbers become float32 round-trip text (OniSplit prints more digits).</summary>
    private static string Numbers(string text) => string.Join(" ", text.Split(' ').Select(t =>
        float.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? OniSplitXml.Text(f) : t));
```

Create `tests/OniNextgen.Formats.Tests/RealDataTests/AiDataRealDataTests.cs` (Task 2 adds the CMBT and ONGS tests to it):
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The class and placement AI data of levels 1–4 against the survey (ai.md §1.1, §1.2, §8), both data sets.</summary>
public class AiDataRealDataTests
{
    private static OnccAi ClassAi(GameData data, int level, string name)
    {
        using var files = data.OpenLevel(level);
        return Oncc.ReadAi(CharacterLoader.Find(files, name)!.Value);
    }

    private static float Degrees(float cosine) => MathF.Round(MathF.Acos(cosine) * 180 / MathF.PI, 1);

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Striker_easy_1_ai_values()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var ai = ClassAi(data, 1, "striker_easy_1");

            Assert.Equal(new OnccVision(475, 150, 0.766044438f, 0.819152057f, 0.57357645f, 0.1736482f, -0.42261824f), ai.Vision);
            Assert.Equal((180, 900, 3600), (ai.ContactDefiniteTicks, ai.ContactStrongTicks, ai.ContactWeakTicks));
            Assert.Equal((3600, 18000, 36000), (ai.AlertHighTicks, ai.AlertMediumTicks, ai.AlertLowTicks));
            Assert.Equal(1f, ai.EarshotRadius);
            Assert.Equal((20, 30, 40), (ai.DodgeReactFrames, ai.GoForGunChance, ai.RunPickupChance));
            Assert.Equal((0, 2), (ai.DefaultCombatId, ai.DefaultMeleeId));
            Assert.Equal((90, 240, 180, 40), (ai.DeadMakeSureDelay, ai.InvestigateBodyDelay, ai.LostContactDelay, ai.DeadTauntChance));
            Assert.Equal(OnccAiFlags.EnableMeleeFireDodge | OnccAiFlags.RunAwayDodge, ai.Flags);
            Assert.Equal((1f, 1f, 0.85f), (ai.RotationSpeed, ai.DodgeTimeScale, ai.DodgeWeightScale));
            Assert.Equal(OnccAi.Default with { Vocalisations = ai.Vocalisations }, ai);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void TCTF_lite_1_sees_250_with_a_55_75_central_cone()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var v = ClassAi(data, 1, "TCTF_lite_1").Vision;

            Assert.Equal((250f, 150f), (v.CentralDistance, v.PeripheralDistance));
            Assert.Equal((40f, 55f, 75f, 80f, 115f), (Degrees(v.VerticalRange), Degrees(v.CentralRange), Degrees(v.CentralMax),
                Degrees(v.PeripheralRange), Degrees(v.PeripheralMax)));
        }
    }

    /// <summary>
    /// The 22 classes ai.md §1.2 compared; levels 1–4 place 51 classes in all (the civilians, bd_*, the story
    /// characters), each read from the first of levels 1–4 that places it.
    /// </summary>
    private static readonly string[] Level1To4Classes =
    {
        "thug_wh_1", "thug_wh_2", "thug_wh_3", "thug_wh_4", "thug_wh_5", "thug_mfg_1", "thug_air_1", "striker_easy_1",
        "striker_easy_2", "striker_easy_3", "striker_med_1", "striker_hard_1", "comguy_1", "comguy_2", "comguy_3",
        "TCTF_lite_1", "ninjabot", "CopfemA1", "mad_bomber", "barabus", "generic_male_2", "konoko_generic",
    };

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_to_4_classes_share_vision_and_timers()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var found = new Dictionary<string, OnccAi>(StringComparer.Ordinal);
            foreach (int level in new[] { 1, 2, 3, 4 })
            {
                using var files = data.OpenLevel(level);
                foreach (string name in PlacementLoader.Read(files.Level).Select(p => p.ClassName).Distinct())
                    if (!found.ContainsKey(name) && CharacterLoader.Find(files, name) is { } oncc) found[name] = Oncc.ReadAi(oncc);
            }

            Assert.Superset(new SortedSet<string>(Level1To4Classes), new SortedSet<string>(found.Keys));
            Assert.Equal(51, found.Count);
            Assert.Equal(12, found.Values.Count(ai => ai.Vision.CentralDistance == 250));
            foreach (var (name, ai) in found)
            {
                // TCTF_lite_1 and the civilians (generic_male_*, generic_female_*) see 250 with a 55°/75° central cone.
                bool narrow = name == "TCTF_lite_1" || name.StartsWith("generic_", StringComparison.Ordinal);
                var expected = narrow
                    ? OnccAi.Default.Vision with { CentralDistance = 250, CentralRange = ai.Vision.CentralRange, CentralMax = ai.Vision.CentralMax }
                    : OnccAi.Default.Vision;
                Assert.True(expected == ai.Vision, $"{set} {name}: {ai.Vision}");
                Assert.True((180, 900, 3600, 3600, 18000, 36000, 1f) == (ai.ContactDefiniteTicks, ai.ContactStrongTicks,
                    ai.ContactWeakTicks, ai.AlertHighTicks, ai.AlertMediumTicks, ai.AlertLowTicks, ai.EarshotRadius), $"{set} {name} timers");
                if (narrow) Assert.Equal((55f, 75f), (Degrees(ai.Vision.CentralRange), Degrees(ai.Vision.CentralMax)));
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Striker_vocalisations_are_ambient_lines_at_chance_100()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var v = ClassAi(data, 1, "striker_easy_1").Vocalisations;
            using var library = SoundLibraryLoader.Load(data, 1);

            foreach (var line in new[] { AiVocalisation.Startle, AiVocalisation.Alert, AiVocalisation.Pursue })
            {
                Assert.NotEqual("", v.Line(line));
                Assert.Equal(100, v.Chance(line));
                Assert.NotNull(library.Ambient(v.Line(line)));
            }
            Assert.Equal(("", 0), (v.Line(AiVocalisation.Cower), v.Chance(AiVocalisation.Cower)));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Placement_ai_fields_match_the_survey()
    {
        static string Alert(CharacterPlacement p) => string.Join("/", p.Alert);
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var levels = new[] { 1, 2, 3, 4 }.ToDictionary(n => n, n =>
            {
                using var file = InstanceFile.Open(data.FilePath(n));
                return PlacementLoader.Read(file).Where(p => !p.IsPlayer).ToList();
            });

            Assert.Equal(new[] { 57, 38, 64, 49 }, levels.Values.Select(l => l.Count));
            Assert.Equal(new[] { 3, 4, 12, 12 }, levels.Values.Select(l => l.Count(p => p.NonCombatant)));
            Assert.All(levels.Values.SelectMany(l => l), p => Assert.False(p.Omniscient));

            var alerts = levels[1].GroupBy(Alert).ToDictionary(g => g.Key, g => g.Count());
            Assert.Equal(30, alerts["Low/Low/Low/Medium"]);
            Assert.Equal(13, alerts["Lull/Lull/Low/Medium"]);
            Assert.Equal(10, alerts["Low/Lull/Low/Medium"]);
            Assert.Equal(23, levels[2].Count(p => Alert(p) == "Low/Low/Low/Medium"));
            Assert.All(levels[1], p => Assert.Equal("Look/Forget/Look/Look ReturnToJob", $"{string.Join("/", p.Pursuit)} {p.LostContact}"));

            Assert.Equal(new[] { 16u, 16u }, levels[1].Where(p => p.AlarmGroups != 0).Select(p => p.AlarmGroups));
            Assert.Equal(new[] { 2u, 4u, 8192u, 16384u }, levels[2].Where(p => p.AlarmGroups != 0).Select(p => p.AlarmGroups).Order());
            Assert.Equal(2, levels[1].Count(p => p.InAlarmGroup(4)));
            Assert.DoesNotContain(levels[3].Concat(levels[4]), p => p.AlarmGroups != 0);
        }
    }
}
```

- [ ] **Step 3: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~OnccAiTests"`
Expected: FAIL: the build stops with `error CS0246: The type or namespace name 'OnccAi' could not be found`.

- [ ] **Step 4: Decode the ONCC AI block**

In `src/OniNextgen.Formats/Templates/Oncc.cs`, replace:
```csharp
public sealed record OnccSounds(string HurtLight, string HurtMedium, string HurtHeavy, string Death, float MinHurtVolume,
    IReadOnlyList<string> AnimationImpacts, string ImpactModifier = "", string Variant = "");

public static class Oncc
{
    public static readonly Tag Id = Tag.Parse("ONCC");
```
with:
```csharp
public sealed record OnccSounds(string HurtLight, string HurtMedium, string HurtHeavy, string Death, float MinHurtVolume,
    IReadOnlyList<string> AnimationImpacts, string ImpactModifier = "", string Variant = "");

/// <summary>The ONCC AI flags (0x128; OniSplit's names, bit values measured against its XML of every class).</summary>
[Flags]
public enum OnccAiFlags : uint
{
    None = 0,
    NoStartleAnim = 0x1, EnableMeleeFireDodge = 0x2, ShootDodge = 0x4, RunAwayDodge = 0x8, NotUsed = 0x10,
}

/// <summary>
/// The ONCC vision cone (0x3FC–0x417; ai.md §1.2, R-Vision): full central and peripheral distances in units, and five
/// stored cosines: the vertical limit, the central range (full central distance within it) and maximum (0 beyond), the
/// peripheral range and maximum.
/// </summary>
public sealed record OnccVision(float CentralDistance, float PeripheralDistance, float VerticalRange, float CentralRange,
    float CentralMax, float PeripheralRange, float PeripheralMax);

/// <summary>The ten class vocalisations, in stored order (OniSplit calls <see cref="Cower"/> "Cover").</summary>
public enum AiVocalisation
{
    Taunt, Alert, Startle, CheckBody, Pursue, Cower, SuperPunch, SuperKick, Super3, Super4,
}

/// <summary>
/// The class's vocalisations (0x2B0 ten chance bytes in percent, 0x2BC ten char[32] ambient sound names; sound.md §7),
/// in <see cref="AiVocalisation"/> order; "" = no line.
/// </summary>
public sealed record OnccVocalisations(IReadOnlyList<int> Chances, IReadOnlyList<string> Lines)
{
    public static readonly OnccVocalisations None = new(new int[Oncc.VocalisationCount],
        Enumerable.Repeat("", Oncc.VocalisationCount).ToArray());

    public string Line(AiVocalisation v) => Lines[(int)v];
    public int Chance(AiVocalisation v) => Chances[(int)v];
}

/// <summary>
/// The ONCC AI block beyond aim prediction and weapon skills (docs/formats/characters.md "AI block", ai.md §1.2): flags,
/// rotation speed, dodge timing, the combat delays and chances, the class's default CMBT and MELE ids, the
/// vocalisations, the vision cone, the contact memory timers (OniSplit's HostileThreat Definite/Strong/Weak timers), the
/// alert decay timers (its FriendlyThreat timers: the names are misleading) and the hearing acuity (EarshotRadius).
/// Timers in ticks.
/// </summary>
public sealed record OnccAi(OnccAiFlags Flags, float RotationSpeed, int DodgeReactFrames, float DodgeTimeScale,
    float DodgeWeightScale, int DeadMakeSureDelay, int InvestigateBodyDelay, int LostContactDelay, int DeadTauntChance,
    int GoForGunChance, int RunPickupChance, int DefaultCombatId, int DefaultMeleeId, OnccVocalisations Vocalisations,
    OnccVision Vision, int ContactDefiniteTicks, int ContactStrongTicks, int ContactWeakTicks, int AlertHighTicks,
    int AlertMediumTicks, int AlertLowTicks, float EarshotRadius)
{
    /// <summary>striker_easy_1's values (shared by every class of levels 1–4 but the noted cones) without vocalisations.</summary>
    public static readonly OnccAi Default = new(OnccAiFlags.EnableMeleeFireDodge | OnccAiFlags.RunAwayDodge, 1, 20, 1,
        0.85f, 90, 240, 180, 40, 30, 40, 0, 2, OnccVocalisations.None,
        new OnccVision(475, 150, 0.766044438f, 0.819152057f, 0.57357645f, 0.1736482f, -0.42261824f),
        180, 900, 3600, 3600, 18000, 36000, 1);
}

public static class Oncc
{
    public static readonly Tag Id = Tag.Parse("ONCC");
```

In `src/OniNextgen.Formats/Templates/Oncc.cs`, replace:
```csharp
            variant is { Length: > 4 } ? variant[4..] : "");
    }

    public static OnccCombat ReadCombat(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
```
with:
```csharp
            variant is { Length: > 4 } ? variant[4..] : "");
    }

    /// <summary>Vocalisations per class: 10 chance bytes at 0x2B0 (2 bytes padding) and 10 names of 32 bytes at 0x2BC.</summary>
    public const int VocalisationCount = 10, VocalisationNameLength = 32;

    public static OnccAi ReadAi(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        if (r.Size < MinSize) throw r.Error(0, $"instance is {r.Size} bytes, expected at least 0x{MinSize:X}");
        var chances = new int[VocalisationCount];
        var lines = new string[VocalisationCount];
        for (int i = 0; i < VocalisationCount; i++)
        {
            chances[i] = r.ReadByte(0x2B0 + i);
            lines[i] = r.ReadFixedString(0x2BC + i * VocalisationNameLength, VocalisationNameLength);
        }
        var vision = new OnccVision(r.ReadSingle(0x3FC), r.ReadSingle(0x400), r.ReadSingle(0x404), r.ReadSingle(0x408),
            r.ReadSingle(0x40C), r.ReadSingle(0x410), r.ReadSingle(0x414));
        return new OnccAi((OnccAiFlags)r.ReadUInt32(0x128), r.ReadSingle(0x12C), r.ReadInt32(0x134), r.ReadSingle(0x138),
            r.ReadSingle(0x13C), r.ReadInt32(0x294), r.ReadInt32(0x298), r.ReadInt32(0x29C), r.ReadInt32(0x2A0),
            r.ReadInt32(0x2A4), r.ReadInt32(0x2A8), (short)r.ReadUInt16(0x2AC), (short)r.ReadUInt16(0x2AE),
            new OnccVocalisations(chances, lines), vision, r.ReadInt32(0x418), r.ReadInt32(0x41C), r.ReadInt32(0x420),
            r.ReadInt32(0x424), r.ReadInt32(0x428), r.ReadInt32(0x42C), r.ReadSingle(0x430));
    }

    public static OnccCombat ReadCombat(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
```

- [ ] **Step 5: The placement's AI fields and the class's AI block in the simulation**

In `src/OniNextgen.Formats/Domain/Placements.cs`, replace:
```csharp
    public int MeleeId { get; init; } = -1;
    public int NeutralId { get; init; } = -1;

    /// <summary>The character carries the LSI (CHAR flag 0x200).</summary>
    public bool HasLsi => (Flags & CharacterFlags.HasLSI) != 0;
```
with:
```csharp
    public int MeleeId { get; init; } = -1;
    public int NeutralId { get; init; } = -1;

    /// <summary>
    /// The four alert levels (CHAR 0x1F8; ai.md §1.1): initial, minimum, job start, investigate. The default is the
    /// original's for a placement-less character: Low, Low, Low, Medium.
    /// </summary>
    public IReadOnlyList<CharacterAlert> Alert { get; init; } = DefaultAlert;

    public CharacterAlert InitialAlert => Alert[0];
    public CharacterAlert MinimumAlert => Alert[1];
    public CharacterAlert JobStartAlert => Alert[2];
    public CharacterAlert InvestigateAlert => Alert[3];

    /// <summary>The alarm groups the character answers (CHAR 0x208): bit <c>1 &lt;&lt; group</c> per group 0–31.</summary>
    public uint AlarmGroups { get; init; }

    /// <summary>
    /// The pursuit modes (CHAR 0x20C) for a strong unseen, weak unseen, strong seen and weak seen contact. Default Look,
    /// Forget, Look, Look.
    /// </summary>
    public IReadOnlyList<CharacterPursuit> Pursuit { get; init; } = DefaultPursuit;

    /// <summary>What the AI does when its contact is forgotten (CHAR 0x21C).</summary>
    public CharacterLostBehavior LostContact { get; init; }

    /// <summary>Never fights; panics instead (CHAR flag 0x8, R-Panic).</summary>
    public bool NonCombatant => (Flags & CharacterFlags.NonCombatant) != 0;

    /// <summary>Its contacts never decay (CHAR flag 0x100).</summary>
    public bool Omniscient => (Flags & CharacterFlags.Omniscient) != 0;

    /// <summary>Whether the character answers alarm group <paramref name="group"/> (0–31; others never).</summary>
    public bool InAlarmGroup(int group) => group is >= 0 and < 32 && (AlarmGroups & (1u << group)) != 0;

    public static readonly IReadOnlyList<CharacterAlert> DefaultAlert =
        new[] { CharacterAlert.Low, CharacterAlert.Low, CharacterAlert.Low, CharacterAlert.Medium };

    public static readonly IReadOnlyList<CharacterPursuit> DefaultPursuit =
        new[] { CharacterPursuit.Look, CharacterPursuit.Forget, CharacterPursuit.Look, CharacterPursuit.Look };

    /// <summary>The character carries the LSI (CHAR flag 0x200).</summary>
    public bool HasLsi => (Flags & CharacterFlags.HasLSI) != 0;
```

In `src/OniNextgen.Formats/Domain/Placements.cs`, replace:
```csharp
            SpareCells = c.Inventory[2], SpareHypos = c.Inventory[4], Shield = c.Inventory[6], Cloak = c.Inventory[8],
            Drops = new CharacterDrops(c.Inventory[1], c.Inventory[3], c.Inventory[5], c.Inventory[7], c.Inventory[9]),
            Scripts = CharacterScripts.From(c.Scripts), Job = c.Job, PatrolId = c.PatrolPath, CombatId = c.CombatId,
            MeleeId = c.MeleeId, NeutralId = c.NeutralId,
        };
}
```
with:
```csharp
            SpareCells = c.Inventory[2], SpareHypos = c.Inventory[4], Shield = c.Inventory[6], Cloak = c.Inventory[8],
            Drops = new CharacterDrops(c.Inventory[1], c.Inventory[3], c.Inventory[5], c.Inventory[7], c.Inventory[9]),
            Scripts = CharacterScripts.From(c.Scripts), Job = c.Job, PatrolId = c.PatrolPath, CombatId = c.CombatId,
            MeleeId = c.MeleeId, NeutralId = c.NeutralId, Alert = c.Alert, AlarmGroups = c.AlarmGroups,
            Pursuit = c.Pursuit, LostContact = c.LostContact,
        };
}
```

In `src/OniNextgen.Simulation/CombatClass.cs`, replace:
```csharp
    /// <summary>The class's aiming screens (TRSC, weapons.md §3.2).</summary>
    public AimingScreens Screens { get; init; } = AimingScreens.None;

    /// <summary>The class name without the ONCC prefix.</summary>
    public string Name => Character.ClassName;
```
with:
```csharp
    /// <summary>The class's aiming screens (TRSC, weapons.md §3.2).</summary>
    public AimingScreens Screens { get; init; } = AimingScreens.None;

    /// <summary>The class's AI block: vision cone, memory and alert timers, hearing, vocalisations (ai.md §1.2).</summary>
    public OnccAi Ai { get; init; } = OnccAi.Default;

    /// <summary>The class name without the ONCC prefix.</summary>
    public string Name => Character.ClassName;
```

In `src/OniNextgen.Simulation/CombatClass.cs`, replace:
```csharp
            Stats = CombatStats.From(Oncc.ReadCombat(oncc)),
            Shooter = LoadShooter(files, oncc),
            Screens = new AimingScreens(AimingScreenLoader.Load(files, oncc)),
        };
    }
```
with:
```csharp
            Stats = CombatStats.From(Oncc.ReadCombat(oncc)),
            Shooter = LoadShooter(files, oncc),
            Screens = new AimingScreens(AimingScreenLoader.Load(files, oncc)),
            Ai = Oncc.ReadAi(oncc),
        };
    }
```

In `src/OniNextgen.Simulation/Fighter.cs`, replace:
```csharp
    /// <summary>The aiming screens that bend the pose toward the aim (weapons.md §3.2).</summary>
    public AimingScreens Screens { get; init; } = AimingScreens.None;

    /// <summary>The bone spheres the hit test uses (R-HitTest).</summary>
    public required IHitShape Shape { get; init; }

    public static FighterSetup From(CombatClass c) => new()
    {
        Name = c.Name, Moves = c.Moves, Stats = c.Stats, Settings = c.Settings, Shooter = c.Shooter, Screens = c.Screens,
        Shape = new PosedHitShape(c.Character.Body, c.Character.BodyScale),
    };
}
```
with:
```csharp
    /// <summary>The aiming screens that bend the pose toward the aim (weapons.md §3.2).</summary>
    public AimingScreens Screens { get; init; } = AimingScreens.None;

    /// <summary>The class's AI block (ai.md §1.2): what its AI sees, hears and remembers.</summary>
    public OnccAi Ai { get; init; } = OnccAi.Default;

    /// <summary>The bone spheres the hit test uses (R-HitTest).</summary>
    public required IHitShape Shape { get; init; }

    public static FighterSetup From(CombatClass c) => new()
    {
        Name = c.Name, Moves = c.Moves, Stats = c.Stats, Settings = c.Settings, Shooter = c.Shooter, Screens = c.Screens,
        Ai = c.Ai, Shape = new PosedHitShape(c.Character.Body, c.Character.BodyScale),
    };
}
```

- [ ] **Step 6: Record the layout**

In `docs/formats/characters.md`, replace:
```markdown
### Fields
| Offset | Type | Meaning | |
|---|---|---|---|
| 0x128 | uint32 | AI flags (NoStartleAnim, EnableMeleeFireDodge, ShootDodge, …) | raw |
| 0x12C | float | AI rotation speed | raw |
| 0x130 / 0x132 | uint16 ×2 | dazed min / max frames (AI wait before getting up) | M4 |
| 0x134 / 0x138 / 0x13C | int32, float ×2 | dodge react frames, dodge time scale, dodge weight scale | raw |
| 0x140 | float ×3, int32 ×4 | AI targeting (OniSplit `AITargeting`): StartleMissAngle 0x140, StartleMissDistance 0x144, PredictAmount 0x148, PredictPositionDelayFrames 0x14C (0 in every class), PredictDelayFrames 0x150, PredictVelocityFrames 0x154, PredictTrendFrames 0x158 (Konoko 0.5, 25, 1, 0, 5, 15, 60) | **4b** |
| 0x15C | 13 × 24 B | `AIWeaponSkill` blocks indexed by an ONWC firing mode's SkillIndex (0 unused, 1 = w1 … 12 = w12): float RecoilCompensation, BestAimingAngle, ShotGroupError, ShotGroupDecay, ShootingInaccuracyMultiplier, uint16 MinShotDelay, MaxShotDelay | **4b** |
| 0x434 | link | ONCV variant (always set; vanilla: placeholder → level0) | raw |
| 0x438 | link | ONCP particles (unnamed, local) | raw |
| 0x43C | link | ONIA impacts (unnamed; null in 36 AE / 211 vanilla classes) | raw |
```
with:
```markdown
### Fields
| Offset | Type | Meaning | |
|---|---|---|---|
| 0x128 | uint32 | AI flags: 0x1 NoStartleAnim, 0x2 EnableMeleeFireDodge, 0x4 ShootDodge, 0x8 RunAwayDodge, 0x10 NotUsed (OniSplit's names; AE level0: 0xA ×51, 0x0 ×15, 0x2 ×15, 0x16 ×14, 0x17 ×10, 0x1B ×9, 0x1A ×6, 0x7, 0x10, 0xB, 0x6 ×1) | **5b** |
| 0x12C | float | AI rotation speed | **5b** |
| 0x130 / 0x132 | uint16 ×2 | dazed min / max frames (AI wait before getting up) | M4 |
| 0x134 / 0x138 / 0x13C | int32, float ×2 | dodge react frames, dodge time scale, dodge weight scale | **5b** |
| 0x140 | float ×3, int32 ×4 | AI targeting (OniSplit `AITargeting`): StartleMissAngle 0x140, StartleMissDistance 0x144, PredictAmount 0x148, PredictPositionDelayFrames 0x14C (0 in every class), PredictDelayFrames 0x150, PredictVelocityFrames 0x154, PredictTrendFrames 0x158 (Konoko 0.5, 25, 1, 0, 5, 15, 60) | **4b** |
| 0x15C | 13 × 24 B | `AIWeaponSkill` blocks indexed by an ONWC firing mode's SkillIndex (0 unused, 1 = w1 … 12 = w12): float RecoilCompensation, BestAimingAngle, ShotGroupError, ShotGroupDecay, ShootingInaccuracyMultiplier, uint16 MinShotDelay, MaxShotDelay | **4b** |
| 0x294 | int32 ×6 | DeadMakeSureDelay, InvestigateBodyDelay, LostContactDelay (ticks), DeadTauntChance, GoForGunChance, RunPickupChance (percent); striker_easy_1 90, 240, 180, 40, 30, 40 | **5b** |
| 0x2AC / 0x2AE | int16 ×2 | the class's default CMBT and MELE ids (what the editor fills into a new placement; ai.md §1) | **5b** |
| 0x2B0 | uint8 ×10, 2 B pad | vocalisation chances in percent: Taunt, Alert, Startle, CheckBody, Pursue, Cower (OniSplit "Cover"), SuperPunch, SuperKick, Super3, Super4 | **5b** |
| 0x2BC | char[32] ×10 | vocalisation ambient sound names in the same order ("" = none; sound.md §7) | **5b** |
| 0x3FC | float ×7 | vision: CentralDistance, PeripheralDistance, then the cosines VerticalRange, CentralRange, CentralMax, PeripheralRange, PeripheralMax (ai.md §1.2) | **5b** |
| 0x418 | int32 ×3 | contact memory: definite → strong → weak → forgotten after 180 / 900 / 3600 ticks (OniSplit HostileThreat…Timer) | **5b** |
| 0x424 | int32 ×3 | alert decay: high → medium → low → lull after 3600 / 18000 / 36000 ticks (OniSplit FriendlyThreat…Timer, misleadingly named) | **5b** |
| 0x430 | float | hearing acuity (OniSplit EarshotRadius): multiplies every AI noise's radius; 1 in every class | **5b** |
| 0x434 | link | ONCV variant (always set; vanilla: placeholder → level0) | raw |
| 0x438 | link | ONCP particles (unnamed, local) | raw |
| 0x43C | link | ONIA impacts (unnamed; null in 36 AE / 211 vanilla classes) | raw |
```

In `docs/formats/characters.md`, replace:
```markdown
| 0xC96 | uint8 | has supershield | raw |
| 0xC97 | uint8 | can't-touch-this (knockdown resistance) | raw |

Body size factors (AE): 109 classes 0.95–1.05, 12 exactly 1 (Konoko outfits, Griffin, Muro, Shinatama), and three
outliers that must be honoured to look right: `mutantmuro` 1.75/1.74, `SH_dream_lab` 7.0, `striker_dream_lab` 0.5.
```
with:
```markdown
| 0xC96 | uint8 | has supershield | raw |
| 0xC97 | uint8 | can't-touch-this (knockdown resistance) | raw |

The AI block (0x128–0x433) was verified field by field against OniSplit's `AIConstants` of all 124 AE and 566
vanilla classes (2026-10-23, `OniSplitCharacterTests.Ai_block_matches_OniSplit_xml`). Levels 1–4 place 51 classes;
all share the vision distances, cones and timers of striker_easy_1 except TCTF_lite_1 and the 11 civilians
(`generic_male_*`, `generic_female_*`), which see 250 units centrally with a 55°/75° central cone (AE = vanilla).

Body size factors (AE): 109 classes 0.95–1.05, 12 exactly 1 (Konoko outfits, Griffin, Muro, Shinatama), and three
outliers that must be honoured to look right: `mutantmuro` 1.75/1.74, `SH_dream_lab` 7.0, `striker_dream_lab` 0.5.
```

In `docs/formats/ai.md`, replace:
```markdown
| Field (OniSplit name) | Value | Meaning [L] |
|---|---|---|
| CentralDistance | 475 (TCTF_lite_1, generic_male_2: 250) | full sight range straight ahead |
| PeripheralDistance | 150 | full peripheral range |
| VerticalRange (cos) | 0.766 → ±40° | beyond 20 units, a target more than 40° above/below the view axis is unseen |
| CentralRange / CentralMax (cos) | 35° / 55° (TCTF, civ: 55° / 75°) | central range is full within 35° of the view axis and shrinks to 0 at 55° (linear in the cosine) |
```
with:
```markdown
| Field (OniSplit name) | Value | Meaning [L] |
|---|---|---|
| CentralDistance | 475 (TCTF_lite_1 and every `generic_male_*` / `generic_female_*` civilian: 250) | full sight range straight ahead |
| PeripheralDistance | 150 | full peripheral range |
| VerticalRange (cos) | 0.766 → ±40° | beyond 20 units, a target more than 40° above/below the view axis is unseen |
| CentralRange / CentralMax (cos) | 35° / 55° (TCTF, civ: 55° / 75°) | central range is full within 35° of the view axis and shrinks to 0 at 55° (linear in the cosine) |
```

- [ ] **Step 7: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~OnccAiTests|FullyQualifiedName~PlacementTests|FullyQualifiedName~CombatDataTests"`
Expected: PASS: 30 passed (OnccAiTests 4, the three new PlacementTests, `Class_ai_block_reaches_the_fighter_setup`, and the classes' existing tests).

Run: `dotnet test --filter "FullyQualifiedName~AiDataRealDataTests|FullyQualifiedName~OniSplitCharacterTests"` (with the data and `ONI_REFERENCE`)
Expected: PASS: 5 + 6 passed. Both sets: striker_easy_1 equals `OnccAi.Default` but for its vocalisations; the 51
placed classes of levels 1–4 share the vision and timers (12 see 250); striker_easy_1's startle, alert and pursue lines
are level 1 ambient sounds at chance 100 and its Cower line is empty; the placement counts 57 / 38 / 64 / 49,
NonCombatant 3 / 4 / 12 / 12, no Omniscient, level 1 alert patterns 30 / 13 / 10, level 2 23, level 1 pursuit
Look/Forget/Look/Look ReturnToJob for all 57, alarm masks 16 ×2 (L1) and 2, 4, 8192, 16384 (L2); 690 classes match
OniSplit's AIConstants.

- [ ] **Step 8: Run the whole suite, the movement and duel checks, and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 1214 passed and 174 skipped without the data; 1388 passed and none skipped with it; the game builds with 0
errors and 0 warnings.

Run: `WALK_HEADLESS=1 bash scripts/walk-check.sh` and `DUEL_HEADLESS=1 bash scripts/duel-check.sh`
Expected: 30 `ok` walk lines and 12 duel lines, both exit 0, numbers unchanged (nothing reads the new fields yet).

- [ ] **Step 9: Commit**

```bash
git add src/OniNextgen.Formats/Templates/Oncc.cs \
  src/OniNextgen.Formats/Domain/Placements.cs \
  src/OniNextgen.Simulation/CombatClass.cs \
  src/OniNextgen.Simulation/Fighter.cs \
  docs/formats/characters.md \
  docs/formats/ai.md \
  tests/OniNextgen.Formats.Tests/Templates/OnccAiTests.cs \
  tests/OniNextgen.Formats.Tests/Support/AiPayloads.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/AiDataRealDataTests.cs \
  tests/OniNextgen.Formats.Tests/Support/PlacementPayloads.cs \
  tests/OniNextgen.Formats.Tests/Support/SyntheticCharacters.cs \
  tests/OniNextgen.Formats.Tests/Domain/PlacementTests.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/OniSplitCharacterTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/CombatDataTests.cs
git commit -m "Class and placement AI data: the ONCC AI block and the CHAR AI fields" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

### Task 2: Combat profiles (CMBT) and difficulty factors (ONGS)

Decode the 19 CMBT profiles of level0 (`BINACJBOCombat`) — the five range-band behaviours, short and medium range,
melee override, no-gun behaviour, pursuit distance, the four panic timers and the five alarm settings (5b-4 adds
nothing to the decode; it adds the behaviour) — and the ONGS difficulty factors (ai.md §4.5). Keep them on `LevelData`.

Measured and ruled while building this task (ai.md §1, §4.1 "CMBT layout", §4.5 "ONGS layout"):
- CMBT object (0xB4 bytes from its type tag): 0x24 char[64] name, 0x64 uint16 id, 0x66 uint16 flags (0), 0x68
  uint32[5] behaviours, 0x7C float medium range, 0x80 melee override, 0x84 no-gun behaviour, 0x88 float short range,
  0x8C float pursuit distance, 0x90 uint32[4] panic, 0xA0/0xA4/0xA8 float alarm search / ignore-enemy / attack-enemy
  distances, 0xAC damage threshold, 0xB0 fight timer.
- Behaviour order is long, medium, short, medium retreat, long retreat (the engine's range ids 1–5 [L]; OniSplit's
  XML uses the same order), not the skeleton's guess; `CombatRange` names the bands and `CombatProfile.Behavior(range)`
  reads one. Stored values: behaviours 0–13 in OniSplit's order (11 RunForAlarm is unused by the data), melee override
  0–5 and no-gun 0–2 as listed in the interfaces.
- **The panic slots are stored melee, gunfire, sight, hurt [L]; OniSplit labels them Hurt, GunFire, Melee, Sight.** So
  CMBT 0's real timers are hurt 1200, gunfire 900, melee 600, sight 600 (the survey's "600/900/600/1200 for
  hurt/gunfire/melee/sight" read OniSplit's labels). `CombatPanic` keeps its named fields and reads them from the right
  slots; ai.md is corrected; Task 10's panic test changes accordingly (ruling "Panic").
- The built-in profile for an id that names none [L]: melee override **ShortRange** (not IfPunched), panic hurt 1200,
  gunfire 900, melee 600, sight 600; the rest as ai.md §1.
- ONGS: six float[3] columns (easy, normal, hard) from 0xAB8.
- `LevelData` has no issue list: a CMBT list or ONGS block that fails to decode leaves no profiles (every id then gets
  the built-in profile, with the unknown-id warning) or the Normal factors, unless strict.
- Test support takes a `DatFileBuilder`: `AiPayloads.CombatObject(CombatProfile, uint objectId = 0)` and
  `AiPayloads.AddCombatBina(DatFileBuilder, RawBlob, params CombatProfile[])` (the skeleton's `CombatBina`);
  `LevelWorlds.Data` gains `combatProfiles`.

**Files:**
- Create: `src/OniNextgen.Formats/Templates/CombatProfiles.cs`, `src/OniNextgen.Formats/Templates/DifficultySettings.cs`
- Modify: `src/OniNextgen.Simulation/Level/LevelData.cs` (load both from level0), `docs/formats/ai.md` (CMBT and ONGS byte layouts as measured; the panic slots and built-in profile corrected)
- Test (create): `tests/OniNextgen.Formats.Tests/Templates/CombatProfileTests.cs`, `tests/OniNextgen.Formats.Tests/Templates/DifficultySettingsTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Support/AiPayloads.cs`, `tests/OniNextgen.Formats.Tests/Support/LevelWorlds.cs`, `tests/OniNextgen.Formats.Tests/RealDataTests/AiDataRealDataTests.cs`

**Interfaces:**
- Consumes: `Bina.ReadData`, `Objc.Parse`, `ObjcObject`, `InstanceFile`, `InstanceRef`, `InstanceReader`, `GameData` (`Globals` = level0), `GameSettingsSounds.InstanceName/Id` (the ONGS lookup pattern of `GameSettingsHealth.Read`), `LevelDataLoader.Load`, `PlacementPayloads.AddObjects/ObjectList`, `LevelWorlds.Data`, `OniSplitXml`.
- Produces (namespace `OniNextgen.Formats.Templates`):
  - `enum CombatBehavior { None, Stare, HoldAndFire, FiringCharge, Melee, BarabasShoot, BarabasAdvance, BarabasMelee, SuperNinjaFireball, SuperNinjaAdvance, SuperNinjaMelee, RunForAlarm, MutantMuroMelee, MuroThunderbolt }` (stored values 0–13); `enum CombatRange { LongRange, MediumRange, ShortRange, MediumRetreat, LongRetreat }` (stored order); `enum MeleeOverride { None, IfPunched, IfAttackOpportunity, ShortRange, MediumRange, AlwaysMelee }`; `enum NoGunBehavior { Melee, Retreat, RunForAlarm }`.
  - `sealed record CombatPanic(int Hurt, int GunFire, int Melee, int Sight)` (read from the stored slots melee 0x90, gunfire 0x94, sight 0x98, hurt 0x9C); `sealed record CombatAlarm(float SearchDistance, float EnemyIgnoreDistance, float EnemyAttackDistance, int DamageThreshold, int FightTimer)`.
  - `sealed record CombatProfile(int Id, string Name, IReadOnlyList<CombatBehavior> Behaviors, float MediumRange, MeleeOverride MeleeOverride, NoGunBehavior NoGun, float ShortRange, float PursuitDistance, CombatPanic Panic, CombatAlarm Alarm)` (`Behaviors` in `CombatRange` order) with `CombatBehavior Behavior(CombatRange range)` and `static readonly CombatProfile BuiltIn` (id −1: HoldAndFire ×5, short 40, medium 200, melee ShortRange, no gun Melee, pursuit 200, panic hurt 1200 / gunfire 900 / melee 600 / sight 600, alarm 300/80/0/30/360).
  - `static class CombatProfiles { const string BinaryName = "BINACJBOCombat"; static readonly Tag Id; const int Size = 0xB4; IReadOnlyDictionary<int, CombatProfile> Read(InstanceFile level0); CombatProfile ReadObject(ObjcObject o, string context) }` (no list → empty; a short object or a duplicate id → `OniFormatException`).
  - `sealed record DifficultyFactors(float MeleeNotice, float BlockChance, float DodgeChance, float WeaponInaccuracy, float EnemyHealth, float PlayerHealth)` with `static readonly DifficultyFactors Normal` (all 1); `enum Difficulty { Easy, Normal, Hard }`; `static class DifficultySettings { const int FactorsOffset = 0xAB8; IReadOnlyDictionary<Difficulty, DifficultyFactors> Read(InstanceFile level0) }`.
  - `LevelData.CombatProfiles` (`IReadOnlyDictionary<int, CombatProfile>`, default empty) and `LevelData.Difficulty` (`DifficultyFactors`, default `Normal`; the loader puts the Normal column); `CombatProfile LevelData.CombatProfile(int id, Action<string>? warn = null)` (unknown id → `BuiltIn` and one warning per id, `combat profile <id> does not exist; using the built-in settings`; −1 → `BuiltIn` silently) — namespace `OniNextgen.Simulation`.
  - Test support: `AiPayloads.CombatObject(CombatProfile p, uint objectId = 0)`, `AiPayloads.AddCombatBina(DatFileBuilder b, RawBlob raw, params CombatProfile[] profiles)`, `AiPayloads.GameSettings(DifficultyFactors easy, DifficultyFactors normal, DifficultyFactors hard)` (an `ONGSgame_settings` payload); `LevelWorlds.Data(…, IReadOnlyDictionary<int, CombatProfile>? combatProfiles = null)`.

- [ ] **Step 1: Test support: CMBT objects, the ONGS payload, profiles in test levels**

In `tests/OniNextgen.Formats.Tests/Support/AiPayloads.cs`, replace:
```csharp
namespace OniNextgen.Formats.Tests.Support;

/// <summary>Synthetic AI data: the ONCC AI block (characters.md, "AI block").</summary>
public static class AiPayloads
{
    /// <summary>
```
with:
```csharp
namespace OniNextgen.Formats.Tests.Support;

/// <summary>Synthetic AI data: the ONCC AI block (characters.md, "AI block"), CMBT profiles and the ONGS difficulty factors (ai.md).</summary>
public static class AiPayloads
{
    /// <summary>
```

In `tests/OniNextgen.Formats.Tests/Support/AiPayloads.cs`, replace:
```csharp
        F32(0x430, ai.EarshotRadius);
        return d;
    }
}
```
with:
```csharp
        F32(0x430, ai.EarshotRadius);
        return d;
    }

    /// <summary>A CMBT object (0xB4 bytes from its type tag) at the measured offsets; panic stored melee, gunfire, sight, hurt.</summary>
    public static byte[] CombatObject(CombatProfile p, uint objectId = 0)
    {
        var d = new byte[CombatProfiles.Size];
        void U32(int at, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(at), v);
        void F32(int at, float v) => BinaryPrimitives.WriteSingleLittleEndian(d.AsSpan(at), v);
        U32(0x00, CombatProfiles.Id.Value);
        U32(0x04, objectId);
        Encoding.Latin1.GetBytes(p.Name).CopyTo(d, 0x24);
        BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(0x64), (ushort)p.Id);
        for (int i = 0; i < 5; i++) U32(0x68 + 4 * i, (uint)p.Behaviors[i]);
        F32(0x7C, p.MediumRange);
        U32(0x80, (uint)p.MeleeOverride);
        U32(0x84, (uint)p.NoGun);
        F32(0x88, p.ShortRange);
        F32(0x8C, p.PursuitDistance);
        U32(0x90, (uint)p.Panic.Melee);
        U32(0x94, (uint)p.Panic.GunFire);
        U32(0x98, (uint)p.Panic.Sight);
        U32(0x9C, (uint)p.Panic.Hurt);
        F32(0xA0, p.Alarm.SearchDistance);
        F32(0xA4, p.Alarm.EnemyIgnoreDistance);
        F32(0xA8, p.Alarm.EnemyAttackDistance);
        U32(0xAC, (uint)p.Alarm.DamageThreshold);
        U32(0xB0, (uint)p.Alarm.FightTimer);
        return d;
    }

    /// <summary>Adds <c>BINACJBOCombat</c> holding the given profiles (data in <paramref name="raw"/>).</summary>
    public static int AddCombatBina(DatFileBuilder b, RawBlob raw, params CombatProfile[] profiles) =>
        PlacementPayloads.AddObjects(b, raw, CombatProfiles.BinaryName,
            profiles.Select((p, i) => CombatObject(p, (uint)(100 + i))).ToArray());

    /// <summary>An <c>ONGSgame_settings</c> payload (0xF60 bytes) holding only the difficulty factors.</summary>
    public static byte[] GameSettings(DifficultyFactors easy, DifficultyFactors normal, DifficultyFactors hard)
    {
        var w = new PayloadWriter().At(DifficultySettings.FactorsOffset);
        foreach (var column in new Func<DifficultyFactors, float>[]
                 {
                     f => f.MeleeNotice, f => f.BlockChance, f => f.DodgeChance, f => f.WeaponInaccuracy, f => f.EnemyHealth,
                     f => f.PlayerHealth,
                 })
            w.Single(column(easy)).Single(column(normal)).Single(column(hard));
        return w.At(0xF60).ToArray();
    }
}
```

In `tests/OniNextgen.Formats.Tests/Support/LevelWorlds.cs`, replace:
```csharp
    /// engine metres: what the doors measure their doorways by); <paramref name="armory"/> the weapons scripts can make;
    /// <paramref name="sounds"/> and <paramref name="gameSounds"/> the level's sound records and game-sound sources;
    /// <paramref name="text"/> its messages, subtitles, text consoles and objectives; <paramref name="setups"/> replaces the
    /// fighter setups by class (default: <see cref="CombatDriver.Konoko"/> as <see cref="PlayerClass"/>).
    /// </summary>
    public static LevelData Data(string[]? scripts = null, IReadOnlyList<CharacterPlacement>? placements = null,
        LevelObjects? objects = null, LevelPieces? pieces = null, int number = 1, LevelCharacterData? characters = null,
        ShotCollision? shots = null, ParticleLibrary? particles = null, LevelCollision? collision = null, Armory? armory = null,
        SoundLibrary? sounds = null, GameSoundSources? gameSounds = null, GameText? text = null,
        IReadOnlyDictionary<string, FighterSetup>? setups = null)
    {
        ScriptLoad? load = null;
        if (scripts is not null)
```
with:
```csharp
    /// engine metres: what the doors measure their doorways by); <paramref name="armory"/> the weapons scripts can make;
    /// <paramref name="sounds"/> and <paramref name="gameSounds"/> the level's sound records and game-sound sources;
    /// <paramref name="text"/> its messages, subtitles, text consoles and objectives; <paramref name="setups"/> replaces the
    /// fighter setups by class (default: <see cref="CombatDriver.Konoko"/> as <see cref="PlayerClass"/>);
    /// <paramref name="combatProfiles"/> the CMBT profiles by id (default none).
    /// </summary>
    public static LevelData Data(string[]? scripts = null, IReadOnlyList<CharacterPlacement>? placements = null,
        LevelObjects? objects = null, LevelPieces? pieces = null, int number = 1, LevelCharacterData? characters = null,
        ShotCollision? shots = null, ParticleLibrary? particles = null, LevelCollision? collision = null, Armory? armory = null,
        SoundLibrary? sounds = null, GameSoundSources? gameSounds = null, GameText? text = null,
        IReadOnlyDictionary<string, FighterSetup>? setups = null, IReadOnlyDictionary<int, CombatProfile>? combatProfiles = null)
    {
        ScriptLoad? load = null;
        if (scripts is not null)
```

In `tests/OniNextgen.Formats.Tests/Support/LevelWorlds.cs`, replace:
```csharp
            Sounds = sounds ?? SoundLibrary.Empty,
            GameSounds = gameSounds ?? GameSoundSources.Empty,
            Text = text ?? GameText.Empty,
        };
    }
```
with:
```csharp
            Sounds = sounds ?? SoundLibrary.Empty,
            GameSounds = gameSounds ?? GameSoundSources.Empty,
            Text = text ?? GameText.Empty,
            CombatProfiles = combatProfiles ?? new Dictionary<int, CombatProfile>(),
        };
    }
```

- [ ] **Step 2: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Templates/CombatProfileTests.cs`:
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class CombatProfileTests
{
    private static readonly CombatProfile Guard = new(14, "Alarm Guard",
        new[] { CombatBehavior.FiringCharge, CombatBehavior.HoldAndFire, CombatBehavior.Melee, CombatBehavior.Stare, CombatBehavior.RunForAlarm },
        180, MeleeOverride.MediumRange, NoGunBehavior.Retreat, 35, 1000, new CombatPanic(Hurt: 1200, GunFire: 900, Melee: 500, Sight: 400),
        new CombatAlarm(310, 85, 5, 31, 361));

    private static InstanceFile Level0(params CombatProfile[] profiles)
    {
        var raw = new RawBlob();
        var b = new DatFileBuilder();
        AiPayloads.AddCombatBina(b, raw, profiles);
        return InstanceFile.Parse("level0_Final.dat", b.Build(), raw.ToRawFile("level0_Final.raw"));
    }

    [Fact]
    public void Reads_a_profile_field_by_field()
    {
        var read = CombatProfiles.Read(Level0(Guard, Guard with { Id = 207, Name = "Sniper" }));

        Assert.Equal(new[] { 14, 207 }, read.Keys.Order());
        var p = read[14];
        Assert.Equal((14, "Alarm Guard"), (p.Id, p.Name));
        Assert.Equal(Guard.Behaviors, p.Behaviors);
        Assert.Equal((180f, 35f, 1000f), (p.MediumRange, p.ShortRange, p.PursuitDistance));
        Assert.Equal((MeleeOverride.MediumRange, NoGunBehavior.Retreat), (p.MeleeOverride, p.NoGun));
        Assert.Equal(Guard.Panic, p.Panic);
        Assert.Equal(Guard.Alarm, p.Alarm);
        Assert.Equal(CombatBehavior.Melee, p.Behavior(CombatRange.ShortRange));
        Assert.Equal(CombatBehavior.RunForAlarm, p.Behavior(CombatRange.LongRetreat));
        Assert.Equal("Sniper", read[207].Name);
    }

    [Fact]
    public void Enums_decode_by_their_stored_values()
    {
        var o = AiPayloads.CombatObject(Guard);
        BitConverter.GetBytes(13u).CopyTo(o, 0x68);    // long range: MuroThunderbolt
        BitConverter.GetBytes(12u).CopyTo(o, 0x6C);    // medium: MutantMuroMelee
        BitConverter.GetBytes(5u).CopyTo(o, 0x80);     // AlwaysMelee
        BitConverter.GetBytes(2u).CopyTo(o, 0x84);     // RunForAlarm
        BitConverter.GetBytes(600).CopyTo(o, 0x90);    // stored order: melee, gunfire, sight, hurt
        BitConverter.GetBytes(700).CopyTo(o, 0x94);
        BitConverter.GetBytes(800).CopyTo(o, 0x98);
        BitConverter.GetBytes(900).CopyTo(o, 0x9C);

        var p = CombatProfiles.ReadObject(Objc.Parse(PlacementPayloads.ObjectList(o), "t").Objects[0], "t");

        Assert.Equal((CombatBehavior.MuroThunderbolt, CombatBehavior.MutantMuroMelee), (p.Behaviors[0], p.Behaviors[1]));
        Assert.Equal((MeleeOverride.AlwaysMelee, NoGunBehavior.RunForAlarm), (p.MeleeOverride, p.NoGun));
        Assert.Equal(new CombatPanic(Hurt: 900, GunFire: 700, Melee: 600, Sight: 800), p.Panic);
        Assert.Equal((2, 3, 4, 11), ((int)CombatBehavior.HoldAndFire, (int)CombatBehavior.FiringCharge, (int)CombatBehavior.Melee,
            (int)CombatBehavior.RunForAlarm));
        Assert.Equal((1, 3), ((int)MeleeOverride.IfPunched, (int)MeleeOverride.ShortRange));
    }

    [Fact]
    public void A_short_object_or_a_level0_without_profiles()
    {
        var o = AiPayloads.CombatObject(Guard)[..0xB0];
        var parsed = Objc.Parse(PlacementPayloads.ObjectList(o), "t").Objects[0];

        Assert.Contains("expected 180", Assert.Throws<OniFormatException>(() => CombatProfiles.ReadObject(parsed, "t")).Message);
        Assert.Empty(CombatProfiles.Read(InstanceFile.Parse("level0_Final.dat", new DatFileBuilder().Build())));
        Assert.Contains("appears twice", Assert.Throws<OniFormatException>(() => CombatProfiles.Read(Level0(Guard, Guard))).Message);
    }

    [Fact]
    public void Unknown_id_falls_back_to_the_built_in_profile_with_one_warning()
    {
        var data = LevelWorlds.Data(combatProfiles: new Dictionary<int, CombatProfile> { [14] = Guard });
        var warnings = new List<string>();

        Assert.Same(Guard, data.CombatProfile(14, warnings.Add));
        Assert.Same(CombatProfile.BuiltIn, data.CombatProfile(-1, warnings.Add));
        Assert.Same(CombatProfile.BuiltIn, data.CombatProfile(99, warnings.Add));
        Assert.Same(CombatProfile.BuiltIn, data.CombatProfile(99, warnings.Add));
        Assert.Same(CombatProfile.BuiltIn, data.CombatProfile(98));

        Assert.Equal(new[] { "combat profile 99 does not exist; using the built-in settings" }, warnings);
        var b = CombatProfile.BuiltIn;
        Assert.All(b.Behaviors, x => Assert.Equal(CombatBehavior.HoldAndFire, x));
        Assert.Equal((40f, 200f, 200f, MeleeOverride.ShortRange, NoGunBehavior.Melee),
            (b.ShortRange, b.MediumRange, b.PursuitDistance, b.MeleeOverride, b.NoGun));
        Assert.Equal(new CombatPanic(Hurt: 1200, GunFire: 900, Melee: 600, Sight: 600), b.Panic);
        Assert.Equal(new CombatAlarm(300, 80, 0, 30, 360), b.Alarm);
    }
}
```

Create `tests/OniNextgen.Formats.Tests/Templates/DifficultySettingsTests.cs`:
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class DifficultySettingsTests
{
    [Fact]
    public void Reads_the_three_columns()
    {
        var easy = new DifficultyFactors(0.7f, 0.6f, 0.8f, 1.2f, 1, 1.3f);
        var hard = new DifficultyFactors(1.4f, 1.3f, 1.5f, 0.6f, 1.25f, 1);
        var b = new DatFileBuilder();
        b.Add("ONGS", GameSettingsSounds.InstanceName, AiPayloads.GameSettings(easy, DifficultyFactors.Normal, hard));

        var read = DifficultySettings.Read(InstanceFile.Parse("level0_Final.dat", b.Build()));

        Assert.Equal(easy, read[Difficulty.Easy]);
        Assert.Equal(DifficultyFactors.Normal, read[Difficulty.Normal]);
        Assert.Equal(hard, read[Difficulty.Hard]);
        Assert.Equal(new DifficultyFactors(1, 1, 1, 1, 1, 1), DifficultyFactors.Normal);
    }

    [Fact]
    public void A_level0_without_game_settings_is_a_format_error()
    {
        var ex = Assert.Throws<OniFormatException>(() => DifficultySettings.Read(InstanceFile.Parse("level0_Final.dat", new DatFileBuilder().Build())));

        Assert.Contains("ONGSgame_settings is missing", ex.Message);
    }
}
```

In `tests/OniNextgen.Formats.Tests/RealDataTests/AiDataRealDataTests.cs`, replace:
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The class and placement AI data of levels 1–4 against the survey (ai.md §1.1, §1.2, §8), both data sets.</summary>
public class AiDataRealDataTests
{
    private static OnccAi ClassAi(GameData data, int level, string name)
```
with:
```csharp
using System.Globalization;
using System.Xml.Linq;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// The class and placement AI data of levels 1–4, the combat profiles and the difficulty factors against the survey
/// (ai.md §1.1, §1.2, §4.5, §8), both data sets.
/// </summary>
public class AiDataRealDataTests
{
    private static OnccAi ClassAi(GameData data, int level, string name)
```

In `tests/OniNextgen.Formats.Tests/RealDataTests/AiDataRealDataTests.cs`, replace:
```csharp
            Assert.DoesNotContain(levels[3].Concat(levels[4]), p => p.AlarmGroups != 0);
        }
    }
}
```
with:
```csharp
            Assert.DoesNotContain(levels[3].Concat(levels[4]), p => p.AlarmGroups != 0);
        }
    }

    private static IReadOnlyDictionary<int, CombatProfile> Profiles(GameData data) => CombatProfiles.Read(data.Globals);

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Cmbt_has_19_profiles_with_ids_0_to_16_207_208()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);

            Assert.Equal(Enumerable.Range(0, 17).Concat(new[] { 207, 208 }), Profiles(data).Keys.Order());
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Cmbt_0_Stand_and_Fire()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var p = Profiles(data)[0];

            Assert.Equal("Stand_and_Fire", p.Name);
            Assert.All(p.Behaviors, b => Assert.Equal(CombatBehavior.HoldAndFire, b));
            Assert.Equal((120f, 40f, 200f), (p.MediumRange, p.ShortRange, p.PursuitDistance));
            Assert.Equal((MeleeOverride.IfPunched, NoGunBehavior.Melee), (p.MeleeOverride, p.NoGun));
            Assert.Equal(new CombatPanic(Hurt: 1200, GunFire: 900, Melee: 600, Sight: 600), p.Panic);
            Assert.Equal(new CombatAlarm(300, 80, 0, 30, 360), p.Alarm);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Cmbt_14_Alarm_Guard()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var p = Profiles(data)[14];

            Assert.Equal("Alarm Guard", p.Name);
            Assert.Equal(new[] { CombatBehavior.FiringCharge, CombatBehavior.HoldAndFire, CombatBehavior.Melee,
                CombatBehavior.HoldAndFire, CombatBehavior.FiringCharge }, p.Behaviors);
            Assert.Equal(CombatBehavior.Melee, p.Behavior(CombatRange.ShortRange));
            Assert.Equal(1000f, p.PursuitDistance);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Cmbt_6_Pursuit_has_pursuit_distance_0()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var p = Profiles(data)[6];

            Assert.Equal(("Pursuit", 0f), (p.Name, p.PursuitDistance));
            Assert.Equal(CombatBehavior.HoldAndFire, p.Behavior(CombatRange.ShortRange));
            Assert.Equal(CombatBehavior.FiringCharge, p.Behavior(CombatRange.LongRange));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Cmbt_2_searches_1000_and_pursues_400()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var p = Profiles(data)[2];

            Assert.Equal(("Shoot_and_Fight", 1000f, 400f), (p.Name, p.Alarm.SearchDistance, p.PursuitDistance));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Cmbt_15_Non_Combatant_panics_600_four_times()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var p = Profiles(data)[15];

            Assert.Equal("Non-Combatant", p.Name);
            Assert.Equal(new CombatPanic(600, 600, 600, 600), p.Panic);
            Assert.All(p.Behaviors, b => Assert.Equal(CombatBehavior.None, b));
        }
    }

    /// <summary>
    /// Every profile against OniSplit's BINACJBOCombat.xml (AE level0; vanilla level0 is byte-identical [D]). OniSplit
    /// labels the four panic slots Hurt, GunFire, Melee, Sight; they are stored melee, gunfire, sight, hurt [L], so its
    /// "Hurt" is our Melee, its "Melee" our Sight and its "Sight" our Hurt.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Profiles_match_OniSplit_xml()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var ours = Profiles(data);
            var xml = XDocument.Load(Path.Combine(RealData.Reference!, "ae", "level0_Final", "xml", "BINACJBOCombat.xml"))
                .Descendants("CMBT").Select(c => c.Element("OSD")!).ToList();

            Assert.Equal(19, xml.Count);
            foreach (var x in xml)
            {
                string V(string path) => path.Split('/').Aggregate(x, (e, name) => e.Element(name)!).Value.Trim();
                float F(string path) => float.Parse(V(path), CultureInfo.InvariantCulture);
                int I(string path) => int.Parse(V(path), CultureInfo.InvariantCulture);
                var p = ours[I("CombatId")];
                Assert.Equal(V("Name"), p.Name);
                Assert.Equal(x.Element("Behaviors")!.Elements().Select(e => e.Value.Trim()), p.Behaviors.Select(b => b.ToString()));
                Assert.Equal(new[] { "LongRange", "MediumRange", "ShortRange", "MediumRetreat", "LongRetreat" },
                    x.Element("Behaviors")!.Elements().Select(e => e.Name.LocalName));
                Assert.Equal((F("Combat/MediumRange"), V("Combat/MeleeOverride"), V("Combat/NoGunBehavior"), F("Combat/ShortRange"),
                    F("Combat/PursuitDistance")), (p.MediumRange, p.MeleeOverride.ToString(), p.NoGun.ToString(), p.ShortRange, p.PursuitDistance));
                Assert.Equal(new CombatPanic(Hurt: I("Panic/Sight"), GunFire: I("Panic/GunFire"), Melee: I("Panic/Hurt"), Sight: I("Panic/Melee")), p.Panic);
                Assert.Equal(new CombatAlarm(F("Alarm/SearchDistance"), F("Alarm/EnemyIgnoreDistance"), F("Alarm/EnemyAttackDistance"),
                    I("Alarm/DamageThreshold"), I("Alarm/FightTimer")), p.Alarm);
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Difficulty_factors()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var f = DifficultySettings.Read(data.Globals);

            Assert.Equal(new DifficultyFactors(0.7f, 0.6f, 0.8f, 1.2f, 1, 1.3f), f[Difficulty.Easy]);
            Assert.Equal(DifficultyFactors.Normal, f[Difficulty.Normal]);
            Assert.Equal(new DifficultyFactors(1.4f, 1.3f, 1.5f, 0.6f, 1.25f, 1), f[Difficulty.Hard]);
        }
    }

    /// <summary>Every CHAR combat id of levels 1–4 names a profile or is −1 (ai.md §1.1); the loader keeps them and Normal.</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_level_1_to_4_combat_id_resolves()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var profiles = Profiles(data);
            var ids = new SortedSet<int>();
            foreach (int n in new[] { 1, 2, 3, 4 })
            {
                using var file = InstanceFile.Open(data.FilePath(n));
                ids.UnionWith(PlacementLoader.Read(file).Where(p => !p.IsPlayer).Select(p => p.CombatId));
            }

            Assert.Equal(new[] { -1, 0, 2, 3, 4, 5, 6, 9, 14 }, ids);
            Assert.All(ids.Where(id => id != -1), id => Assert.True(profiles.ContainsKey(id), $"CMBT {id}"));

            using var level = LevelDataLoader.Load(data, 2, Armory.Load(data), new LevelDataOptions(Scripts: false));
            var warnings = new List<string>();
            Assert.Equal(19, level.CombatProfiles.Count);
            Assert.Equal(DifficultyFactors.Normal, level.Difficulty);
            Assert.All(level.Placements, p => level.CombatProfile(p.CombatId, warnings.Add));
            Assert.Empty(warnings);
            Assert.Same(CombatProfile.BuiltIn, level.CombatProfile(-1));
        }
    }
}
```

- [ ] **Step 3: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~CombatProfileTests"`
Expected: FAIL: the build stops with `error CS0246: The type or namespace name 'CombatProfile' could not be found` (and
`'DifficultyFactors'`).

- [ ] **Step 4: Decode the CMBT profiles**

Create `src/OniNextgen.Formats/Templates/CombatProfiles.cs`:
```csharp
using System.Buffers.Binary;
using System.Text;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>What an AI does in a range band (CMBT behaviours; OniSplit's names, stored values measured).</summary>
public enum CombatBehavior
{
    None, Stare, HoldAndFire, FiringCharge, Melee, BarabasShoot, BarabasAdvance, BarabasMelee, SuperNinjaFireball,
    SuperNinjaAdvance, SuperNinjaMelee, RunForAlarm, MutantMuroMelee, MuroThunderbolt,
}

/// <summary>The five range bands of a profile, in stored order (ai.md §4.1).</summary>
public enum CombatRange
{
    LongRange, MediumRange, ShortRange, MediumRetreat, LongRetreat,
}

/// <summary>When an armed AI switches to hand-to-hand combat (CMBT melee override, stored values).</summary>
public enum MeleeOverride
{
    None, IfPunched, IfAttackOpportunity, ShortRange, MediumRange, AlwaysMelee,
}

/// <summary>What an AI without a usable gun does (CMBT, stored values).</summary>
public enum NoGunBehavior
{
    Melee, Retreat, RunForAlarm,
}

/// <summary>
/// How long a non-combatant panics, in ticks, by what caused it (R-Panic). Stored melee, gunfire, sight, hurt [L]
/// (OniSplit labels the four slots Hurt, GunFire, Melee, Sight: its labels are wrong).
/// </summary>
public sealed record CombatPanic(int Hurt, int GunFire, int Melee, int Sight);

/// <summary>The alarm-run settings of a profile (R-Alarm; behaviour in 5b-4): distances in units, the fight timer in ticks.</summary>
public sealed record CombatAlarm(float SearchDistance, float EnemyIgnoreDistance, float EnemyAttackDistance,
    int DamageThreshold, int FightTimer);

/// <summary>
/// One CMBT combat profile (docs/formats/ai.md §1, "CMBT layout"): the behaviour of each range band in
/// <see cref="CombatRange"/> order, the band limits, when to melee, what to do without a gun, the pursuit distance (0 =
/// always pursue), the panic timers and the alarm settings.
/// </summary>
public sealed record CombatProfile(int Id, string Name, IReadOnlyList<CombatBehavior> Behaviors, float MediumRange,
    MeleeOverride MeleeOverride, NoGunBehavior NoGun, float ShortRange, float PursuitDistance, CombatPanic Panic,
    CombatAlarm Alarm)
{
    /// <summary>
    /// The engine's built-in settings for a combat id that names no profile [L]: hold and fire in every band, short 40,
    /// medium 200, melee at short range, melee without a gun, pursuit 200, panic hurt 1200 / gunfire 900 / melee 600 /
    /// sight 600, alarm 300 / 80 / 0 / 30 / 360.
    /// </summary>
    public static readonly CombatProfile BuiltIn = new(-1, "(built-in)", Enumerable.Repeat(CombatBehavior.HoldAndFire, 5).ToArray(),
        200, MeleeOverride.ShortRange, NoGunBehavior.Melee, 40, 200, new CombatPanic(1200, 900, 600, 600),
        new CombatAlarm(300, 80, 0, 30, 360));

    public CombatBehavior Behavior(CombatRange range) => Behaviors[(int)range];
}

/// <summary>
/// The CMBT objects of level0's <c>BINACJBOCombat</c> (OBJC list). Each object, from its type tag: 0x24 char[64] name,
/// 0x64 uint16 id, 0x66 uint16 flags (zero), 0x68 uint32[5] behaviours, 0x7C float medium range, 0x80 uint32 melee
/// override, 0x84 uint32 no-gun behaviour, 0x88 float short range, 0x8C float pursuit distance, 0x90 uint32[4] panic
/// melee, gunfire, sight, hurt, 0xA0 float alarm search, ignore-enemy and attack-enemy distances, 0xAC uint32 damage
/// threshold, 0xB0 uint32 fight timer (0xB4 bytes).
/// </summary>
public static class CombatProfiles
{
    public const string BinaryName = "BINACJBOCombat";
    public static readonly Tag Id = Tag.Parse("CMBT");
    public const int Size = 0xB4;

    /// <summary>The profiles by id; empty when level0 has no combat list. Bad data is a format error.</summary>
    public static IReadOnlyDictionary<int, CombatProfile> Read(InstanceFile level0)
    {
        var result = new Dictionary<int, CombatProfile>();
        if (!level0.TryFind(BinaryName, out int index)) return result;
        var bina = new InstanceRef(level0, index);
        string context = $"{level0.FileName} #{index} {bina.Tag}";
        foreach (var o in Objc.Parse(Bina.ReadData(bina), context).Objects.Where(o => o.Type == Id))
        {
            var p = ReadObject(o, context);
            if (!result.TryAdd(p.Id, p)) throw new OniFormatException(context, $"CMBT id {p.Id} appears twice");
        }
        return result;
    }

    public static CombatProfile ReadObject(ObjcObject o, string context)
    {
        if (o.Data.Length < Size)
            throw new OniFormatException(context, $"CMBT object {o.Id} has {o.Data.Length} bytes, expected {Size}");
        var d = o.Data;
        uint U32(int at) => BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(at));
        int I32(int at) => BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(at));
        float F32(int at) => BinaryPrimitives.ReadSingleLittleEndian(d.AsSpan(at));
        string name = Encoding.Latin1.GetString(d, 0x24, 64).Split('\0')[0];
        var behaviors = new CombatBehavior[5];
        for (int i = 0; i < 5; i++) behaviors[i] = (CombatBehavior)U32(0x68 + 4 * i);
        return new CombatProfile(BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(0x64)), name, behaviors, F32(0x7C),
            (MeleeOverride)U32(0x80), (NoGunBehavior)U32(0x84), F32(0x88), F32(0x8C),
            new CombatPanic(Hurt: I32(0x9C), GunFire: I32(0x94), Melee: I32(0x90), Sight: I32(0x98)),
            new CombatAlarm(F32(0xA0), F32(0xA4), F32(0xA8), I32(0xAC), I32(0xB0)));
    }
}
```

- [ ] **Step 5: Decode the difficulty factors**

Create `src/OniNextgen.Formats/Templates/DifficultySettings.cs`:
```csharp
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

public enum Difficulty
{
    Easy, Normal, Hard,
}

/// <summary>
/// One difficulty's factors (ai.md §4.5, R-Difficulty): melee notice chance, block chance, dodge chance, weapon
/// inaccuracy (OniSplit "WeaponAccuracyFactors"; higher = worse aim), enemy health and player health multipliers.
/// </summary>
public sealed record DifficultyFactors(float MeleeNotice, float BlockChance, float DodgeChance, float WeaponInaccuracy,
    float EnemyHealth, float PlayerHealth)
{
    public static readonly DifficultyFactors Normal = new(1, 1, 1, 1, 1, 1);
}

/// <summary>
/// The difficulty part of <c>ONGSgame_settings</c>: six float[3] columns (easy, normal, hard) from 0xAB8: notice 0xAB8,
/// block 0xAC4, dodge 0xAD0, weapon inaccuracy 0xADC, enemy health 0xAE8, player health 0xAF4.
/// </summary>
public static class DifficultySettings
{
    public const int FactorsOffset = 0xAB8;

    public static IReadOnlyDictionary<Difficulty, DifficultyFactors> Read(InstanceFile level0)
    {
        if (!level0.TryFind(GameSettingsSounds.InstanceName, out int index))
            throw new OniFormatException(level0.FileName, $"{GameSettingsSounds.InstanceName} is missing");
        var r = new InstanceReader(new InstanceRef(level0, index), GameSettingsSounds.Id);
        var f = new float[6, 3];
        for (int factor = 0; factor < 6; factor++)
            for (int d = 0; d < 3; d++) f[factor, d] = r.ReadSingle(FactorsOffset + 12 * factor + 4 * d);
        return Enum.GetValues<Difficulty>().ToDictionary(d => d, d =>
            new DifficultyFactors(f[0, (int)d], f[1, (int)d], f[2, (int)d], f[3, (int)d], f[4, (int)d], f[5, (int)d]));
    }
}
```

- [ ] **Step 6: Keep them on the level data**

In `src/OniNextgen.Simulation/Level/LevelData.cs`, replace:
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
```
with:
```csharp
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
```

In `src/OniNextgen.Simulation/Level/LevelData.cs`, replace:
```csharp
    public string GameDataFolder { get; init; } = "";
    public DataEdition Edition { get; init; }

    public void Dispose() => Sounds.Dispose();
}
```
with:
```csharp
    public string GameDataFolder { get; init; } = "";
    public DataEdition Edition { get; init; }

    /// <summary>The CMBT combat profiles of level0 by id (ai.md §1); empty without data.</summary>
    public IReadOnlyDictionary<int, CombatProfile> CombatProfiles { get; init; } = new Dictionary<int, CombatProfile>();

    /// <summary>The difficulty factors in force: the ONGS Normal column (all 1) until a menu exists (R-Difficulty).</summary>
    public DifficultyFactors Difficulty { get; init; } = DifficultyFactors.Normal;

    private readonly HashSet<int> _unknownCombatIds = new();

    /// <summary>
    /// The profile a CHAR combat id names (R-Profiles): −1 and ids that name no profile get
    /// <see cref="Formats.Templates.CombatProfile.BuiltIn"/>, an unknown id with one warning per id.
    /// </summary>
    public CombatProfile CombatProfile(int id, Action<string>? warn = null)
    {
        if (CombatProfiles.TryGetValue(id, out var profile)) return profile;
        if (id != -1 && _unknownCombatIds.Add(id)) warn?.Invoke($"combat profile {id} does not exist; using the built-in settings");
        return Formats.Templates.CombatProfile.BuiltIn;
    }

    public void Dispose() => Sounds.Dispose();
}
```

In `src/OniNextgen.Simulation/Level/LevelData.cs`, replace:
```csharp
        Dictionary<string, MoveAnimation> scriptAnimations;
        IReadOnlyDictionary<string, Texture> namedTextures;
        InterfaceData ui;
        using (var files = data.OpenLevel(level))
        {
            objects = LevelObjectsLoader.Load(files, load);
```
with:
```csharp
        Dictionary<string, MoveAnimation> scriptAnimations;
        IReadOnlyDictionary<string, Texture> namedTextures;
        InterfaceData ui;
        IReadOnlyDictionary<int, CombatProfile> combatProfiles;
        DifficultyFactors difficulty;
        using (var files = data.OpenLevel(level))
        {
            objects = LevelObjectsLoader.Load(files, load);
```

In `src/OniNextgen.Simulation/Level/LevelData.cs`, replace:
```csharp
            namedTextures = Formats.Domain.NamedTextures.Load(files,
                Consoles.ScreenNames(objects).Concat(PresentationTextures(scripts, text)));
            ui = InterfaceLoader.Load(files, load);
        }

        var sounds = SoundLibraryLoader.Load(data, level, load);
```
with:
```csharp
            namedTextures = Formats.Domain.NamedTextures.Load(files,
                Consoles.ScreenNames(objects).Concat(PresentationTextures(scripts, text)));
            ui = InterfaceLoader.Load(files, load);
            (combatProfiles, difficulty) = LoadAiSettings(files.Globals, load);
        }

        var sounds = SoundLibraryLoader.Load(data, level, load);
```

In `src/OniNextgen.Simulation/Level/LevelData.cs`, replace:
```csharp
            Interface = ui,
            GameDataFolder = data.Folder,
            Edition = data.Edition,
        };
    }
    /// <summary>
    /// The TRAMs the scripts' <c>chr_animate</c>/<c>chr_animate_block</c> calls name (a literal second argument): a
    /// loaded class's, else found by name in the level file, then level0 (exact name first, then ignoring case); names
```
with:
```csharp
            Interface = ui,
            GameDataFolder = data.Folder,
            Edition = data.Edition,
            CombatProfiles = combatProfiles,
            Difficulty = difficulty,
        };
    }

    /// <summary>
    /// The CMBT profiles and the Normal difficulty factors of level0. Lenient unless strict: a list or settings block
    /// that fails to decode leaves no profiles (every id then gets the built-in settings) or the Normal factors of 1.
    /// </summary>
    private static (IReadOnlyDictionary<int, CombatProfile>, DifficultyFactors) LoadAiSettings(InstanceFile level0, LoadOptions load)
    {
        IReadOnlyDictionary<int, CombatProfile> profiles;
        try
        {
            profiles = Formats.Templates.CombatProfiles.Read(level0);
        }
        catch (OniFormatException) when (!load.Strict)
        {
            profiles = new Dictionary<int, CombatProfile>();
        }
        var difficulty = DifficultyFactors.Normal;
        if (level0.TryFind(GameSettingsSounds.InstanceName, out _))
        {
            try
            {
                difficulty = DifficultySettings.Read(level0)[Formats.Templates.Difficulty.Normal];
            }
            catch (OniFormatException) when (!load.Strict)
            {
            }
        }
        return (profiles, difficulty);
    }
    /// <summary>
    /// The TRAMs the scripts' <c>chr_animate</c>/<c>chr_animate_block</c> calls name (a literal second argument): a
    /// loaded class's, else found by name in the level file, then level0 (exact name first, then ignoring case); names
```

- [ ] **Step 7: Record the layouts and the corrections**

In `docs/formats/ai.md`, replace:
```markdown
How a placement gets its profiles [L]: the CHAR's combat id and melee id are looked up by id among the level0
profiles. **Id 0 is a real profile**, not "default": CMBT 0 is `Stand_and_Fire`, MELE 0 `Security_Guard`. Melee
id −1 = no melee profile (the AI cannot block or fight hand to hand with techniques). A missing combat id falls
back to built-in defaults (short 40, medium 200, hold-and-fire everywhere, melee only if punched, no gun → melee,
pursuit 200). The ONCC's own default ids are only what the editor fills into a new placement, plus: when the
placement's melee id equals its class's default and the class is swapped (RandomCostume / UpgradeDifficulty), the
new class's default melee profile is used.
```
with:
```markdown
How a placement gets its profiles [L]: the CHAR's combat id and melee id are looked up by id among the level0
profiles. **Id 0 is a real profile**, not "default": CMBT 0 is `Stand_and_Fire`, MELE 0 `Security_Guard`. Melee
id −1 = no melee profile (the AI cannot block or fight hand to hand with techniques). A missing combat id falls
back to built-in defaults (short 40, medium 200, hold-and-fire everywhere, melee at short range, no gun → melee,
pursuit 200, panic hurt 1200 / gunfire 900 / melee 600 / sight 600, alarm 300 / 80 / 0 / 30 / 360) [L; corrected in
5b-1: the melee switch is "at short range", not "if punched"]. The ONCC's own default ids are only what the editor fills into a new placement, plus: when the
placement's melee id equals its class's default and the class is swapped (RandomCostume / UpgradeDifficulty), the
new class's default melee profile is used.
```

In `docs/formats/ai.md`, replace:
```markdown
own. When combat/pursuit/alarm/panic end the AI **returns to its job** (path resumes, ReturnToNearest as in 5a) and
its alert starts decaying from where it is.

- **Panic** (non-combatants, CMBT panic timers 600/900/600/1200 ticks for hurt/gunfire/melee/sight; 600 each for
  the Non-Combatant profile): the panic stance (kneel and cower, whimper lines every 1500–2000 ticks), turns away
  from the enemy, no blocking; ends after the timer and returns to the job. There is **no surrender** in Oni.
- **Neutral** (NEUT talk): 5a's R-Neutral; an enemy within the enemy range aborts it.
```
with:
```markdown
own. When combat/pursuit/alarm/panic end the AI **returns to its job** (path resumes, ReturnToNearest as in 5a) and
its alert starts decaying from where it is.

- **Panic** (non-combatants, CMBT panic timers 1200/900/600/600 ticks for hurt/gunfire/melee/sight; 600 each for
  the Non-Combatant profile): the panic stance (kneel and cower, whimper lines every 1500–2000 ticks), turns away
  from the enemy, no blocking; ends after the timer and returns to the job. There is **no surrender** in Oni.
- **Neutral** (NEUT talk): 5a's R-Neutral; an enemy within the enemy range aborts it.
```

In `docs/formats/ai.md`, replace:
```markdown
**9 Barabbas**. All have alarm settings search 300 (1000 for 2), ignore-enemy 80, damage threshold 30, fight timer
360.

Melee switch ("melee when"): never / if punched (hit in melee by the target in the last 240 ticks) / if an attack
opportunity / at short range / at medium range / always. Without a usable gun (none, or out of ammo and no
reload) the AI first rolls GoForGunChance once per combat: on success it looks for a weapon 30–200 units away
```
with:
```markdown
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
```

In `docs/formats/ai.md`, replace:
```markdown
Nothing else (vision, hearing, timers, token count) depends on difficulty.

## 5. Navigation [L, D]

**Data.** Each level's BNVs (AKVA, 0x74 bytes; `collision.md` §3) carry a **pathfinding grid** in the `.raw`:
```
with:
```markdown
Nothing else (vision, hearing, timers, token count) depends on difficulty.

**ONGS layout (measured 5b-1).** In `ONGSgame_settings` (0xF60 bytes, AE = vanilla) the six factors are float[3]
columns (easy, normal, hard) from 0xAB8: notice 0xAB8, block 0xAC4, dodge 0xAD0, weapon inaccuracy 0xADC (OniSplit
"WeaponAccuracyFactors"), enemy health 0xAE8, player health 0xAF4. Play keeps the Normal column (`LevelData.Difficulty`).

## 5. Navigation [L, D]

**Data.** Each level's BNVs (AKVA, 0x74 bytes; `collision.md` §3) carry a **pathfinding grid** in the `.raw`:
```

In `docs/formats/ai.md`, replace:
```markdown
## 8. Test oracles [D]

- CMBT: 19 profiles (ids 0–16, 207, 208); CMBT 0 `Stand_and_Fire`: HoldAndFire ×5, medium 120, short 40, melee
  IfPunched, no gun Melee, pursuit 200, panic 600/900/600/1200, alarm 300/80/0/30/360. CMBT 14 `Alarm Guard`:
  FiringCharge, HoldAndFire, Melee, HoldAndFire, FiringCharge, pursuit 1000.
- MELE: 45 profiles; MELE 39 `THUG_Wh` (class thug_wh_1): notice 100, dodge 10 + 25, block 25 / 10, dazed 60–100,
  10 attacks, 1 evade, 5 maneuvers; MELE 2 `STRIKER_Easy`: 80, 30 + 30, 50 / 10, 14 / 5 / 4; MELE 9 `NINJA_Easy`
```
with:
```markdown
## 8. Test oracles [D]

- CMBT: 19 profiles (ids 0–16, 207, 208); CMBT 0 `Stand_and_Fire`: HoldAndFire ×5, medium 120, short 40, melee
  IfPunched, no gun Melee, pursuit 200, panic hurt/gunfire/melee/sight 1200/900/600/600, alarm 300/80/0/30/360. CMBT 14 `Alarm Guard`:
  FiringCharge, HoldAndFire, Melee, HoldAndFire, FiringCharge, pursuit 1000.
- MELE: 45 profiles; MELE 39 `THUG_Wh` (class thug_wh_1): notice 100, dodge 10 + 25, block 25 / 10, dazed 60–100,
  10 attacks, 1 evade, 5 maneuvers; MELE 2 `STRIKER_Easy`: 80, 30 + 30, 50 / 10, 14 / 5 / 4; MELE 9 `NINJA_Easy`
```

- [ ] **Step 8: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~CombatProfileTests|FullyQualifiedName~DifficultySettingsTests"`
Expected: PASS: 6 passed.

Run: `dotnet test --filter "FullyQualifiedName~AiDataRealDataTests"` (with the data and `ONI_REFERENCE`)
Expected: PASS: 14 passed (Task 1's 5 and 9 new). Both sets: 19 profiles with ids 0–16, 207, 208; CMBT 0, 2, 6, 14,
15 as ai.md §8 with the corrected panic slots; every profile equals OniSplit's XML field by field (panic slots
remapped); the ONGS columns; the combat ids of levels 1–4 are −1, 0, 2, 3, 4, 5, 6, 9, 14 and all resolve; level 2
loaded through `LevelDataLoader` keeps 19 profiles and the Normal factors and warns about none of its placements.

- [ ] **Step 9: Run the whole suite, the checks, and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 1220 passed and 183 skipped without the data; 1403 passed and none skipped with it; the game builds with 0
errors and 0 warnings.

Run: `WALK_HEADLESS=1 bash scripts/walk-check.sh`, `DUEL_HEADLESS=1 bash scripts/duel-check.sh` and (the level loader changed) `SCRIPT_HEADLESS=1 bash scripts/script-check.sh`
Expected: 30 `ok` walk lines, 12 duel lines, 28 script lines (14 levels × 2 sets) all `errors=0` with only the
allow-listed stubs; all exit 0; numbers and hashes unchanged (nothing reads the profiles yet).

- [ ] **Step 10: Commit**

```bash
git add src/OniNextgen.Formats/Templates/CombatProfiles.cs \
  src/OniNextgen.Formats/Templates/DifficultySettings.cs \
  src/OniNextgen.Simulation/Level/LevelData.cs \
  docs/formats/ai.md \
  tests/OniNextgen.Formats.Tests/Templates/CombatProfileTests.cs \
  tests/OniNextgen.Formats.Tests/Templates/DifficultySettingsTests.cs \
  tests/OniNextgen.Formats.Tests/Support/AiPayloads.cs \
  tests/OniNextgen.Formats.Tests/Support/LevelWorlds.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/AiDataRealDataTests.cs
git commit -m "Combat profiles (CMBT) and difficulty factors (ONGS) on the level data" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

### Task 3: AI-noise data (impact effects, weapons, doors)

Decode the AI-sound fields the AI-noise channel needs: each impact-effect sound record's "AI can hear" flag, AI sound
type and radius (EINO), the door class's AI sound type and radius, which noises pass a closed door and its muffling
(DOOR), and check ONWC's existing `AISoundRadius` against the oracles.

Measured and ruled while building this task (particles.md §1.6, level-objects.md §2.2):
- EINO sound record (48 bytes): char[32] name, 8 run-time bytes, uint16 flags at 0x28 (0x1 = AI can hear), uint16 AI
  sound type at 0x2A, float radius at 0x2C. 23 effects are AI noises and **none of them is audible** (their records
  name no sound: `ImpactEffect.Sound` is "" for them, as for any record without a name). Types: 0 unimportant,
  1 interesting, 2 danger, 3 melee, 4 gunshot.
- `ImpactData.AiSounds` uses exactly the entry `Sounds` picks per component (exact modifier, else Any, along the
  material then impact chains), so a sound-less exact entry still ends the walk; results come in component order
  (Impact, Damage, Projectile).
- **The door's "sound allow" is an enum, not a mask [L]:** 0 all, 1 "shouting" (danger, melee, gunshot), 2 gunshot
  only, 3 none; every class has 2. So `DoorClass.AiSoundAllow` is a `DoorSoundAllow` and the skeleton's
  `AiSoundTypes` flags type is not needed. `Passes(type)` answers it.
- **Muffling [L]:** a noise passing a closed door has its path length multiplied by 1 / (1 − muffle) (0.5 → ×2, as the
  survey said), and a muffle above 0.99 stops it. `DoorClass.AiSoundDistanceFactor` gives that factor (null: stops);
  Task 8 multiplies by it instead of dividing by the attenuation (same result for 0.5).
- The existing `DoorClass.SoundMuffle` is the same field: renamed `AiSoundAttenuation` (OniSplit's name); the one
  real-data test that read it follows.
- Levels 1–4 use 21 door classes (both sets), all gunshot-only at 0.5; of every DOOR class in level0 and the level
  files only `sbdoor04swing` makes a noise (interesting, 100). ONWC radii match the oracles as decoded since 4b.

**Files:**
- Create: `src/OniNextgen.Formats/Templates/AiSounds.cs`
- Modify: `src/OniNextgen.Formats/Templates/Impacts.cs` (Onie sound records), `src/OniNextgen.Formats/Domain/ImpactData.cs`, `src/OniNextgen.Formats/Templates/ObjectClasses.cs` (DoorClass), `docs/formats/particles.md` (§1.6: the EINO AI fields), `docs/formats/level-objects.md` (§2.2: DOOR AI fields)
- Test (create): `tests/OniNextgen.Formats.Tests/RealDataTests/AiNoiseRealDataTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Templates/ImpactTableTests.cs`, `tests/OniNextgen.Formats.Tests/Templates/LevelObjectRecordTests.cs` (DOOR class), `tests/OniNextgen.Formats.Tests/RealDataTests/LevelObjectsRealDataTests.cs` (the rename)

**Interfaces:**
- Consumes: `Onie`, `ImpactEffectTable`, `ImpactEffect`, `ImpactData` (`MaterialOf`, the impact/material parent chains of `Sounds`), `ImpactDataLoader.Load`, `ImpactModifier`, `ImpactComponent`, `ObjectClasses.Door` (DoorClass loading), `LevelObjectsLoader.Load` (`Doors`, `LevelDoor.Class`), `Onwc.Read`, `OnwcFiringMode.AISoundRadius`, `LevelFiles`, `PayloadWriter`.
- Produces (namespace `OniNextgen.Formats.Templates`):
  - `enum AiSoundType { Unimportant, Interesting, Danger, Melee, Gunshot }` (stored values 0–4; OniSplit calls the last one `Gunfire`); `readonly record struct AiSoundSpec(AiSoundType Type, float Radius)`; `enum DoorSoundAllow { All, Shouting, Gunfire, None }` (stored values 0–3).
  - `ImpactEffect` gains the last positional parameter `AiSoundSpec? AiSound = null` (set when the record's AI-can-hear flag is set; an entry may have an AI sound and no audio sound); `const ushort Onie.AiCanHear = 0x1`.
  - `IReadOnlyList<AiSoundSpec> ImpactData.AiSounds(string impact, string material, ImpactModifier modifier)` (namespace `OniNextgen.Formats.Domain`; the entries `Sounds` picks, in component order).
  - `DoorClass(string Name, ObjectAnimation? Animation, string OpenSound, string CloseSound, float AiSoundAttenuation, AiSoundType? AiSoundType = null, float AiSoundRadius = 0, DoorSoundAllow AiSoundAllow = DoorSoundAllow.Gunfire)` (`SoundMuffle` renamed; 0x14 muffle, 0x18 allow, 0x1C type with 0xFFFFFFFF = none, 0x20 radius) with `bool Passes(AiSoundType type)` and `float? AiSoundDistanceFactor` (1 / (1 − muffle); 1 without muffle; null above 0.99).

- [ ] **Step 1: Write the failing tests**

In `tests/OniNextgen.Formats.Tests/Templates/ImpactTableTests.cs`, replace:
```csharp
public class ImpactTableTests
{
    /// <summary>An EINO block (particles.md §1.6) holding <paramref name="effects"/>; sounds are numbered in order of use.</summary>
    private static byte[] Eino(string[] impacts, string[] materials, params ImpactEffect[] effects)
    {
        var particles = effects.SelectMany(e => e.Particles).ToList();
        var sounds = effects.Where(e => e.Sound is not null).Select(e => e.Sound!).ToList();
        var w = new PayloadWriter().At(8).FixedString("EINO", 4).Int32(0).Int32(2)
            .Int32(impacts.Length).Int32(materials.Length).Int32(particles.Count).Int32(sounds.Count).Int32(effects.Length).Int32(0);
        foreach (var name in impacts.Concat(materials)) w.FixedString(name, 128).Int32(0);
```
with:
```csharp
public class ImpactTableTests
{
    /// <summary>
    /// An EINO block (particles.md §1.6) holding <paramref name="effects"/>; an effect with a sound or an AI sound gets a
    /// sound record (named by its sound, "" without one), numbered in order of use.
    /// </summary>
    private static byte[] Eino(string[] impacts, string[] materials, params ImpactEffect[] effects)
    {
        var particles = effects.SelectMany(e => e.Particles).ToList();
        var sounds = effects.Where(HasRecord).ToList();
        var w = new PayloadWriter().At(8).FixedString("EINO", 4).Int32(0).Int32(2)
            .Int32(impacts.Length).Int32(materials.Length).Int32(particles.Count).Int32(sounds.Count).Int32(effects.Length).Int32(0);
        foreach (var name in impacts.Concat(materials)) w.FixedString(name, 128).Int32(0);
```

In `tests/OniNextgen.Formats.Tests/Templates/ImpactTableTests.cs`, replace:
```csharp
            else if (p.Location == 4) w.Byte(p.Decal1 ? (byte)1 : (byte)0).Byte(p.Decal2 ? (byte)1 : (byte)0).Int16(0).Int32(0);
            else w.Int32(0).Int32(0);
        }
        foreach (var s in sounds) w.FixedString(s, 32).Int32(0).Int32(0).Int16(1).Int16(2).Single(100);
        int first = 0, sound = 0;
        foreach (var e in effects)
        {
            w.Int16((short)e.Impact).Int16((short)e.Material).Int16((short)e.Component).Int16((short)e.Modifier)
                .Int16((short)e.Particles.Count).Int16(0).Int32(e.Sound is null ? -1 : sound++).Int32(first);
            first += e.Particles.Count;
        }
        return w.ToArray();
    }

    private static ImpactEffectParticle P(string name, int location = 0) =>
        new(name, 3, location, location == 1 ? 0.5f : 0, location == 4, false);
```
with:
```csharp
            else if (p.Location == 4) w.Byte(p.Decal1 ? (byte)1 : (byte)0).Byte(p.Decal2 ? (byte)1 : (byte)0).Int16(0).Int32(0);
            else w.Int32(0).Int32(0);
        }
        foreach (var e in sounds)
        {
            // Run-time words as the data has them (0xCDCDCDCD, a pointer); flags 0x1 = AI can hear.
            w.FixedString(e.Sound ?? "", 32).UInt32(0xCDCDCDCD).Int32(0x0124_5678)
                .UInt16((ushort)(e.AiSound is null ? 0 : 1)).UInt16((ushort)(e.AiSound?.Type ?? AiSoundType.Danger))
                .Single(e.AiSound?.Radius ?? 100);
        }
        int first = 0, sound = 0;
        foreach (var e in effects)
        {
            w.Int16((short)e.Impact).Int16((short)e.Material).Int16((short)e.Component).Int16((short)e.Modifier)
                .Int16((short)e.Particles.Count).Int16(0).Int32(HasRecord(e) ? sound++ : -1).Int32(first);
            first += e.Particles.Count;
        }
        return w.ToArray();
    }

    private static bool HasRecord(ImpactEffect e) => e.Sound is not null || e.AiSound is not null;

    private static ImpactEffectParticle P(string name, int location = 0) =>
        new(name, 3, location, location == 1 ? 0.5f : 0, location == 4, false);
```

In `tests/OniNextgen.Formats.Tests/Templates/ImpactTableTests.cs`, replace:
```csharp
        Assert.Throws<OniFormatException>(() => Onie.Read(wrongTag, "t.raw"));
    }

    [Fact]
    public void Material_chain_is_walked_before_the_impact_chain()
    {
```
with:
```csharp
        Assert.Throws<OniFormatException>(() => Onie.Read(wrongTag, "t.raw"));
    }

    [Fact]
    public void Sound_record_ai_fields_decode()
    {
        var effects = new[]
        {
            new ImpactEffect(0, 0, ImpactComponent.Damage, ImpactModifier.Any, "punch_hit", Array.Empty<ImpactEffectParticle>(),
                new AiSoundSpec(AiSoundType.Melee, 150)),
            new ImpactEffect(1, 0, ImpactComponent.Projectile, ImpactModifier.Any, "ricochet", Array.Empty<ImpactEffectParticle>()),
            new ImpactEffect(1, 1, ImpactComponent.Impact, ImpactModifier.Heavy, "boom", Array.Empty<ImpactEffectParticle>(),
                new AiSoundSpec(AiSoundType.Gunshot, 150)),
        };

        var table = Onie.Read(Eino(new[] { "Melee", "w3_phr" }, new[] { "Character", "Default" }, effects), "t.raw");

        Assert.Equal(new AiSoundSpec(AiSoundType.Melee, 150), table.Effects[0].AiSound);
        Assert.Null(table.Effects[1].AiSound);                       // a record whose AI-can-hear flag is clear
        Assert.Equal(new AiSoundSpec(AiSoundType.Gunshot, 150), table.Effects[2].AiSound);
        Assert.Equal((0, 1, 2, 3, 4), ((int)AiSoundType.Unimportant, (int)AiSoundType.Interesting, (int)AiSoundType.Danger,
            (int)AiSoundType.Melee, (int)AiSoundType.Gunshot));
    }

    [Fact]
    public void Ai_sound_without_audio_is_kept()
    {
        // Footstep_Run → Footstep; Carpet → Soft → Default. Run has an AI-only record on Default and a quieter one on Carpet.
        var data = Data(new[] { "Footstep_Run", "Footstep" }, new[] { "Carpet", "Soft", "Default" },
            new[]
            {
                new ImpactEffect(0, 2, ImpactComponent.Damage, ImpactModifier.Any, null, Array.Empty<ImpactEffectParticle>(),
                    new AiSoundSpec(AiSoundType.Unimportant, 80)),
                new ImpactEffect(0, 0, ImpactComponent.Damage, ImpactModifier.Any, null, Array.Empty<ImpactEffectParticle>(),
                    new AiSoundSpec(AiSoundType.Unimportant, 40)),
                new ImpactEffect(1, 2, ImpactComponent.Impact, ImpactModifier.Any, "step", Array.Empty<ImpactEffectParticle>()),
                new ImpactEffect(1, 2, ImpactComponent.Impact, ImpactModifier.Heavy, "", Array.Empty<ImpactEffectParticle>(),
                    new AiSoundSpec(AiSoundType.Interesting, 150)),
            },
            new Dictionary<string, string?> { ["Footstep_Run"] = "Footstep", ["Footstep"] = null },
            new Dictionary<string, string?> { ["Carpet"] = "Soft", ["Soft"] = "Default", ["Default"] = null });

        Assert.Equal("", data.Table.Effects[0].Sound);
        Assert.Equal(new AiSoundSpec(AiSoundType.Unimportant, 80), data.Table.Effects[0].AiSound);
        Assert.Equal(new[] { new AiSoundSpec(AiSoundType.Unimportant, 80) }, data.AiSounds("Footstep_Run", "Soft", ImpactModifier.Any));
        Assert.Equal(new[] { new AiSoundSpec(AiSoundType.Unimportant, 40) }, data.AiSounds("Footstep_Run", "Carpet", ImpactModifier.Light));
        Assert.Equal(new[] { "step" }, data.Sounds("Footstep_Run", "Carpet", ImpactModifier.Light));
        // Heavy: the exact Impact entry wins over Any, so its AI noise counts and its empty name plays nothing;
        // components come in enum order (Impact, then Damage).
        Assert.Equal(new[] { new AiSoundSpec(AiSoundType.Interesting, 150), new AiSoundSpec(AiSoundType.Unimportant, 40) },
            data.AiSounds("Footstep_Run", "Carpet", ImpactModifier.Heavy));
        Assert.Empty(data.Sounds("Footstep_Run", "Carpet", ImpactModifier.Heavy));
        Assert.Empty(data.AiSounds("unknown", "Carpet", ImpactModifier.Any));
    }

    [Fact]
    public void Material_chain_is_walked_before_the_impact_chain()
    {
```

In `tests/OniNextgen.Formats.Tests/Templates/LevelObjectRecordTests.cs`, replace:
```csharp
        Assert.Empty(records.Issues);
        Assert.Empty(LevelObjectRecords.Empty.Doors);
    }
}
```
with:
```csharp
        Assert.Empty(records.Issues);
        Assert.Empty(LevelObjectRecords.Empty.Doors);
    }

    /// <summary>A DOOR class (128 bytes, level-objects.md §2.2) with the given AI-noise fields and no animation.</summary>
    private static byte[] DoorClassPayload(float muffle, uint allow, uint aiType, float aiRadius) =>
        new PayloadWriter().At(0x14).Single(muffle).UInt32(allow).UInt32(aiType).Single(aiRadius)
            .FixedString("door2_shrt", 32).FixedString("door3_shrt", 32).At(0x80).ToArray();

    [Fact]
    public void Door_class_ai_sound_fields_decode()
    {
        var b = new DatFileBuilder();
        b.Add("DOOR", "DOORswing", DoorClassPayload(0.5f, 2, 1, 100));
        b.Add("DOOR", "DOORplain", DoorClassPayload(0.5f, 2, uint.MaxValue, 100));
        b.Add("DOOR", "DOORshout", DoorClassPayload(0, 1, uint.MaxValue, 0));
        b.Add("DOOR", "DOORsealed", DoorClassPayload(1, 3, uint.MaxValue, 0));
        var file = InstanceFile.Parse("level0_Final.dat", b.Build());
        var files = new LevelFiles(file, file);

        var swing = ObjectClasses.Door(files, "swing")!;
        var plain = ObjectClasses.Door(files, "plain")!;
        var shout = ObjectClasses.Door(files, "shout")!;
        var sealedDoor = ObjectClasses.Door(files, "sealed")!;

        Assert.Equal((AiSoundType.Interesting, 100f, DoorSoundAllow.Gunfire, 0.5f),
            ((AiSoundType)swing.AiSoundType!, swing.AiSoundRadius, swing.AiSoundAllow, swing.AiSoundAttenuation));
        Assert.Equal(("door2_shrt", "door3_shrt"), (swing.OpenSound, swing.CloseSound));
        Assert.Null(plain.AiSoundType);
        Assert.Equal(new[] { AiSoundType.Gunshot }, Enum.GetValues<AiSoundType>().Where(swing.Passes));
        Assert.Equal(new[] { AiSoundType.Danger, AiSoundType.Melee, AiSoundType.Gunshot }, Enum.GetValues<AiSoundType>().Where(shout.Passes));
        Assert.DoesNotContain(Enum.GetValues<AiSoundType>(), sealedDoor.Passes);
        Assert.True(Enum.GetValues<AiSoundType>().All((swing with { AiSoundAllow = DoorSoundAllow.All }).Passes));
        Assert.Equal((2f, 1f), (swing.AiSoundDistanceFactor!.Value, shout.AiSoundDistanceFactor!.Value));
        Assert.Null(sealedDoor.AiSoundDistanceFactor);
    }
}
```

In `tests/OniNextgen.Formats.Tests/RealDataTests/LevelObjectsRealDataTests.cs`, replace:
```csharp
                    var key = a.Data.Keys.Single(k => k.Frame == 50).Translation;
                    Assert.Equal(distance, axis == 0 ? key.X : key.Y, 3);
                    string sound = door.Object.ClassName == "no_2" ? "door3_shrt" : "door2_shrt";   // no_2: level-objects.md §2.2 said door2
                    Assert.Equal((sound, sound, 0.5f), (door.Class.OpenSound, door.Class.CloseSound, door.Class.SoundMuffle));
                }
        foreach (var (_, objects) in Load(1))
        {
```
with:
```csharp
                    var key = a.Data.Keys.Single(k => k.Frame == 50).Translation;
                    Assert.Equal(distance, axis == 0 ? key.X : key.Y, 3);
                    string sound = door.Object.ClassName == "no_2" ? "door3_shrt" : "door2_shrt";   // no_2: level-objects.md §2.2 said door2
                    Assert.Equal((sound, sound, 0.5f), (door.Class.OpenSound, door.Class.CloseSound, door.Class.AiSoundAttenuation));
                }
        foreach (var (_, objects) in Load(1))
        {
```

Create `tests/OniNextgen.Formats.Tests/RealDataTests/AiNoiseRealDataTests.cs` (Task 5 adds `Konoko_running_on_level_1_floor_makes_80`):
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The AI-noise data of the impact effects, the weapons and the door classes (ai.md §2.2, §8), both data sets.</summary>
public class AiNoiseRealDataTests
{
    private static IEnumerable<(string Set, GameData Data, ImpactData Impacts)> Sets()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            yield return (set, data, ImpactDataLoader.Load(data.Globals));
        }
    }

    private static AiSoundSpec Spec(AiSoundType type, float radius) => new(type, radius);

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Twenty_three_impact_entries_are_ai_hearable()
    {
        var lists = new List<string>();
        foreach (var (_, _, impacts) in Sets())
        {
            var t = impacts.Table;
            var hearable = t.Effects.Where(e => e.AiSound is not null)
                .Select(e => $"{t.Impacts[e.Impact]}/{t.Materials[e.Material]}/{e.Component}/{e.Modifier}: {e.AiSound}").ToList();
            Assert.Equal(23, hearable.Count);
            Assert.All(t.Effects.Where(e => e.AiSound is not null), e => Assert.Equal("", e.Sound));   // none is audible
            lists.Add(string.Join("\n", hearable));
        }
        Assert.Single(lists.Distinct());                                                     // AE = vanilla
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Footstep_radii_by_material()
    {
        foreach (var (_, _, impacts) in Sets())
        {
            foreach (var (impact, type, radii) in new[]
                     {
                         ("Footstep_Walk", AiSoundType.Unimportant, new[] { 25f, 20, 20 }),
                         ("Footstep_Shuffle", AiSoundType.Unimportant, new[] { 20f, 15, 15 }),
                         ("Footstep_Run", AiSoundType.Unimportant, new[] { 80f, 40, 60 }),
                         ("Footstep_RunSprint", AiSoundType.Interesting, new[] { 100f, 50, 70 }),
                     })
            {
                var materials = new[] { "Default", "Carpet", "Loose_Ground" };
                for (int i = 0; i < 3; i++)
                    Assert.Equal(new[] { Spec(type, radii[i]) }, impacts.AiSounds(impact, materials[i], ImpactModifier.Any));
            }
            // A material without an entry of its own falls back along its parents to Default.
            Assert.Equal(new[] { Spec(AiSoundType.Unimportant, 80) }, impacts.AiSounds("Footstep_Run", "Metal", ImpactModifier.Any));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Fall_is_interesting_150()
    {
        foreach (var (_, _, impacts) in Sets())
            Assert.Equal(new[] { Spec(AiSoundType.Interesting, 150) }, impacts.AiSounds("Fall", "Default", ImpactModifier.Any));
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Melee_on_character_is_melee_150()
    {
        foreach (var (_, _, impacts) in Sets())
            foreach (var modifier in Enum.GetValues<ImpactModifier>())
                Assert.Equal(new[] { Spec(AiSoundType.Melee, 150) }, impacts.AiSounds("Melee", "Character", modifier));
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Projectile_impacts_are_danger()
    {
        foreach (var (_, _, impacts) in Sets())
        {
            Assert.Equal(new[] { Spec(AiSoundType.Danger, 60) }, impacts.AiSounds("Bullet", "Default", ImpactModifier.Any));
            Assert.Equal(new[] { Spec(AiSoundType.Danger, 80) }, impacts.AiSounds("Energy", "Default", ImpactModifier.Any));
            Assert.Equal(new[] { Spec(AiSoundType.Danger, 150) }, impacts.AiSounds("Grenade", "Default", ImpactModifier.Any));
            // A pistol bullet on a wall: w1_tap → Bullet, the Projectile component's entry on Default.
            Assert.Contains(Spec(AiSoundType.Danger, 60), impacts.AiSounds("w1_tap", "Default", ImpactModifier.Light));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void W3_phr_impacts_are_gunshot_150()
    {
        foreach (var (_, _, impacts) in Sets())
        {
            Assert.Contains(Spec(AiSoundType.Gunshot, 150), impacts.AiSounds("w3_phr", "Default", ImpactModifier.Heavy));
            Assert.Contains(Spec(AiSoundType.Gunshot, 150), impacts.AiSounds("w3_phr", "Character", ImpactModifier.Any));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Weapon_ai_radii()
    {
        foreach (var (_, data, _) in Sets())
        {
            foreach (var (weapon, primary, secondary) in new[]
                     {
                         ("w1_tap", 300f, 0f), ("w2_sap", 300, 0), ("w3_phr", 300, 0), ("w4_psm", 150, 0), ("w5_sbg", 300, 0),
                         ("w6_vdg", 150, 0), ("w7_scc", 300, 0), ("w8_mbo", 60, 0), ("w9_scr", 200, 0), ("w10_sni", 800, 0),
                         ("w11_ba1", 400, 800), ("w12_ba2", 400, 0),
                     })
            {
                Assert.True(data.Globals.TryFind("ONWC" + weapon, out int index), weapon);
                var modes = Onwc.Read(new InstanceRef(data.Globals, index)).FiringModes;
                Assert.Equal(primary, modes[0].AISoundRadius);
                if (modes.Count > 1) Assert.Equal(secondary, modes[1].AISoundRadius);
                else Assert.Equal(0f, secondary);
            }
        }
    }

    /// <summary>The door classes the level's doors use (level file first, then level0), by name.</summary>
    private static Dictionary<string, DoorClass> DoorClasses(GameData data, int level)
    {
        using var files = data.OpenLevel(level);
        return LevelObjectsLoader.Load(files, new OniNextgen.Formats.Domain.LoadOptions { Strict = true }).Doors
            .Select(d => d.Class).OfType<DoorClass>().DistinctBy(c => c.Name).ToDictionary(c => c.Name);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_level_1_to_4_door_class_passes_only_gunshot_at_attenuation_0_5()
    {
        foreach (var (_, data, _) in Sets())
        {
            var classes = new[] { 1, 2, 3, 4 }.SelectMany(n => DoorClasses(data, n).Values).DistinctBy(c => c.Name).ToList();
            Assert.Equal(21, classes.Count);
            Assert.All(classes, c =>
            {
                Assert.Equal((DoorSoundAllow.Gunfire, 0.5f, 2f), (c.AiSoundAllow, c.AiSoundAttenuation, c.AiSoundDistanceFactor!.Value));
                Assert.Equal(new[] { AiSoundType.Gunshot }, Enum.GetValues<AiSoundType>().Where(c.Passes));
            });
        }
    }

    /// <summary>Every DOOR class of level0 and of the level files: only <c>sbdoor04swing</c> makes an AI noise (interesting, 100).</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Sbdoor04swing_makes_an_interesting_100_noise_and_no_other_door_class_makes_one()
    {
        foreach (var (_, data, _) in Sets())
        {
            var noisy = new SortedSet<string>(StringComparer.Ordinal);
            int classes = 0;
            foreach (int n in new[] { 0 }.Concat(data.LevelNumbers))
            {
                using var files = data.OpenFiles(n);
                foreach (var d in files.Level.Instances.Where(d => d.Tag == ObjectClasses.DoorTag && !d.IsPlaceholder))
                {
                    var c = ObjectClasses.Door(files, d.Name![4..])!;
                    classes++;
                    if (c.AiSoundType is not null) noisy.Add($"{c.Name} {c.AiSoundType} {c.AiSoundRadius}");
                }
            }
            Assert.True(classes >= 48, $"{classes} door classes");
            Assert.Equal(new[] { "sbdoor04swing Interesting 100" }, noisy);
        }
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~ImpactTableTests"`
Expected: FAIL: the build stops with `error CS0246: The type or namespace name 'AiSoundType' could not be found` (and
`'AiSoundSpec'`).

- [ ] **Step 3: The AI-sound types**

Create `src/OniNextgen.Formats/Templates/AiSounds.cs`:
```csharp
namespace OniNextgen.Formats.Templates;

/// <summary>
/// What an AI noise means to the AI that hears it (ai.md §2.2), in stored order: impact-effect sound records and door
/// classes keep these values. OniSplit calls the last one <c>Gunfire</c>.
/// </summary>
public enum AiSoundType
{
    Unimportant, Interesting, Danger, Melee, Gunshot,
}

/// <summary>An AI noise as the data defines it: its type and its radius in units (the distance acuity 1 hears it at).</summary>
public readonly record struct AiSoundSpec(AiSoundType Type, float Radius);

/// <summary>
/// Which AI noises pass a door class while the door is not open (DOOR 0x18, stored values; level-objects.md §2.2):
/// all, "shouting" (danger, melee and gunshot noises), gunshots only, or none [L].
/// </summary>
public enum DoorSoundAllow
{
    All, Shouting, Gunfire, None,
}
```

- [ ] **Step 4: The impact effects' AI noises**

In `src/OniNextgen.Formats/Templates/Impacts.cs`, replace:
```csharp
/// </summary>
public sealed record ImpactEffectParticle(string ClassName, int Orientation, int Location, float Offset, bool Decal1, bool Decal2);

/// <summary>An effect of the table: indices into <see cref="ImpactEffectTable.Impacts"/> and <see cref="ImpactEffectTable.Materials"/>; Sound null when there is none.</summary>
public sealed record ImpactEffect(int Impact, int Material, ImpactComponent Component, ImpactModifier Modifier,
    string? Sound, IReadOnlyList<ImpactEffectParticle> Particles);

public sealed record ImpactEffectTable(IReadOnlyList<string> Impacts, IReadOnlyList<string> Materials,
    IReadOnlyList<ImpactEffect> Effects);
```
with:
```csharp
/// </summary>
public sealed record ImpactEffectParticle(string ClassName, int Orientation, int Location, float Offset, bool Decal1, bool Decal2);

/// <summary>
/// An effect of the table: indices into <see cref="ImpactEffectTable.Impacts"/> and <see cref="ImpactEffectTable.Materials"/>;
/// Sound null when the entry has no sound record ("" when its record names no sound); <see cref="AiSound"/> the
/// record's AI noise when its AI-can-hear flag is set (an entry may make an AI noise and no audible sound: most
/// footsteps).
/// </summary>
public sealed record ImpactEffect(int Impact, int Material, ImpactComponent Component, ImpactModifier Modifier,
    string? Sound, IReadOnlyList<ImpactEffectParticle> Particles, AiSoundSpec? AiSound = null);

public sealed record ImpactEffectTable(IReadOnlyList<string> Impacts, IReadOnlyList<string> Materials,
    IReadOnlyList<ImpactEffect> Effects);
```

In `src/OniNextgen.Formats/Templates/Impacts.cs`, replace:
```csharp
    private const int HeaderSize = 0x24, NameSize = 132, LookupSize = 8, ParticleSize = 84, SoundSize = 48,
        EffectSize = 20, NodeSize = 8;

    /// <summary>
    /// Header: tag, size, version, then counts of impacts, materials, particles, sounds, effects and material nodes;
    /// then the tables in that order (the impact lookup and material nodes are indexes we do not need).
```
with:
```csharp
    private const int HeaderSize = 0x24, NameSize = 132, LookupSize = 8, ParticleSize = 84, SoundSize = 48,
        EffectSize = 20, NodeSize = 8;

    /// <summary>The sound-record flag that makes the entry an AI noise.</summary>
    public const ushort AiCanHear = 0x1;

    /// <summary>
    /// Header: tag, size, version, then counts of impacts, materials, particles, sounds, effects and material nodes;
    /// then the tables in that order (the impact lookup and material nodes are indexes we do not need).
```

In `src/OniNextgen.Formats/Templates/Impacts.cs`, replace:
```csharp
                location == 1 ? BinaryPrimitives.ReadSingleLittleEndian(d[(at + 0x4C)..]) : 0,
                location == 4 && d[at + 0x4C] != 0, location == 4 && d[at + 0x4D] != 0);
        }
        var soundNames = new string[sounds];
        for (int i = 0; i < sounds; i++, at += SoundSize) soundNames[i] = Text(d, at, 32);
        var effectList = new ImpactEffect[effects];
        for (int i = 0; i < effects; i++, at += EffectSize)
        {
```
with:
```csharp
                location == 1 ? BinaryPrimitives.ReadSingleLittleEndian(d[(at + 0x4C)..]) : 0,
                location == 4 && d[at + 0x4C] != 0, location == 4 && d[at + 0x4D] != 0);
        }
        // A sound record: char[32] name, 8 bytes of run-time data, uint16 flags (0x1 AI can hear), uint16 AI sound type,
        // float AI sound radius.
        var soundNames = new string[sounds];
        var aiSounds = new AiSoundSpec?[sounds];
        for (int i = 0; i < sounds; i++, at += SoundSize)
        {
            soundNames[i] = Text(d, at, 32);
            if ((BinaryPrimitives.ReadUInt16LittleEndian(d[(at + 0x28)..]) & AiCanHear) != 0)
                aiSounds[i] = new AiSoundSpec((AiSoundType)BinaryPrimitives.ReadUInt16LittleEndian(d[(at + 0x2A)..]),
                    BinaryPrimitives.ReadSingleLittleEndian(d[(at + 0x2C)..]));
        }
        var effectList = new ImpactEffect[effects];
        for (int i = 0; i < effects; i++, at += EffectSize)
        {
```

In `src/OniNextgen.Formats/Templates/Impacts.cs`, replace:
```csharp
            effectList[i] = new ImpactEffect(impact, material,
                (ImpactComponent)BinaryPrimitives.ReadInt16LittleEndian(d[(at + 4)..]),
                (ImpactModifier)BinaryPrimitives.ReadInt16LittleEndian(d[(at + 6)..]),
                sound < 0 ? null : soundNames[sound], count == 0 ? Array.Empty<ImpactEffectParticle>() : particleList[first..(first + count)]);
        }
        return new ImpactEffectTable(impactNames, materialNames, effectList);
    }
```
with:
```csharp
            effectList[i] = new ImpactEffect(impact, material,
                (ImpactComponent)BinaryPrimitives.ReadInt16LittleEndian(d[(at + 4)..]),
                (ImpactModifier)BinaryPrimitives.ReadInt16LittleEndian(d[(at + 6)..]),
                sound < 0 ? null : soundNames[sound], count == 0 ? Array.Empty<ImpactEffectParticle>() : particleList[first..(first + count)],
                sound < 0 ? null : aiSounds[sound]);
        }
        return new ImpactEffectTable(impactNames, materialNames, effectList);
    }
```

In `src/OniNextgen.Formats/Domain/ImpactData.cs`, replace:
```csharp
    /// gives the sound of its entry with exactly <paramref name="modifier"/>, else of its Any entry (none when that
    /// entry has no sound). Components come in enum order.
    /// </summary>
    public IReadOnlyList<string> Sounds(string impact, string material, ImpactModifier modifier)
    {
        var impacts = Chain(impact, ImpactParents);
        var materials = Chain(material, MaterialParents);
        var result = new List<string>();
        foreach (var component in Enum.GetValues<ImpactComponent>())
        {
            ImpactEffect? exact = null, any = null;
```
with:
```csharp
    /// gives the sound of its entry with exactly <paramref name="modifier"/>, else of its Any entry (none when that
    /// entry has no sound). Components come in enum order.
    /// </summary>
    public IReadOnlyList<string> Sounds(string impact, string material, ImpactModifier modifier) =>
        SoundEntries(impact, material, modifier).Select(e => e.Sound).OfType<string>().Where(s => s.Length > 0).ToList();

    /// <summary>
    /// The AI noises an impact makes (ai.md §2.2: footsteps, landings, melee hits, projectile impacts): the entries
    /// <see cref="Sounds"/> picks, those whose sound record the AI can hear, in component order.
    /// </summary>
    public IReadOnlyList<AiSoundSpec> AiSounds(string impact, string material, ImpactModifier modifier) =>
        SoundEntries(impact, material, modifier).Select(e => e.AiSound).OfType<AiSoundSpec>().ToList();

    /// <summary>Per component, the entry of the first (impact, material) pair: exactly <paramref name="modifier"/>, else Any.</summary>
    private IEnumerable<ImpactEffect> SoundEntries(string impact, string material, ImpactModifier modifier)
    {
        var impacts = Chain(impact, ImpactParents);
        var materials = Chain(material, MaterialParents);
        foreach (var component in Enum.GetValues<ImpactComponent>())
        {
            ImpactEffect? exact = null, any = null;
```

In `src/OniNextgen.Formats/Domain/ImpactData.cs`, replace:
```csharp
                }
                if (exact is not null || any is not null) break;
            }
            if ((exact ?? any)?.Sound is { Length: > 0 } sound) result.Add(sound);
        }
        return result;
    }

    private static List<string> Chain(string start, IReadOnlyDictionary<string, string?> parents)
```
with:
```csharp
                }
                if (exact is not null || any is not null) break;
            }
            if ((exact ?? any) is { } entry) yield return entry;
        }
    }

    private static List<string> Chain(string start, IReadOnlyDictionary<string, string?> parents)
```

- [ ] **Step 5: The door class's AI-noise fields**

In `src/OniNextgen.Formats/Templates/ObjectClasses.cs`, replace:
```csharp
namespace OniNextgen.Formats.Templates;

/// <summary>A DOOR class (level0, docs/formats/level-objects.md §2.2): the panels' OBAN and the impulse sounds.</summary>
public sealed record DoorClass(string Name, ObjectAnimation? Animation, string OpenSound, string CloseSound, float SoundMuffle);

/// <summary>
/// A CONS class (level-objects.md §3.3): the action position and vector in console space, the alarm prompt flag, the
```
with:
```csharp
namespace OniNextgen.Formats.Templates;

/// <summary>
/// A DOOR class (level0, docs/formats/level-objects.md §2.2): the panels' OBAN, the impulse sounds and the AI-noise
/// fields: the noise the door makes when it opens (<see cref="AiSoundType"/> null: none), which noises pass it while it
/// is not open, and how much it muffles them (<see cref="AiSoundAttenuation"/>, the muffle fraction 0–1).
/// </summary>
public sealed record DoorClass(string Name, ObjectAnimation? Animation, string OpenSound, string CloseSound,
    float AiSoundAttenuation, AiSoundType? AiSoundType = null, float AiSoundRadius = 0, DoorSoundAllow AiSoundAllow = DoorSoundAllow.Gunfire)
{
    /// <summary>Whether a noise of type <paramref name="type"/> passes the door while it is not open [L].</summary>
    public bool Passes(AiSoundType type) => AiSoundAllow switch
    {
        DoorSoundAllow.All => true,
        DoorSoundAllow.Shouting => type is Templates.AiSoundType.Danger or Templates.AiSoundType.Melee or Templates.AiSoundType.Gunshot,
        DoorSoundAllow.Gunfire => type == Templates.AiSoundType.Gunshot,
        _ => false,
    };

    /// <summary>
    /// What a passing noise's distance is multiplied by beyond the closed door [L]: 1 / (1 − muffle), so 0.5 doubles it;
    /// 1 with no muffle; null when the muffle (above 0.99) stops every noise.
    /// </summary>
    public float? AiSoundDistanceFactor => AiSoundAttenuation > 0.99f ? null
        : AiSoundAttenuation > 0 ? 1 / (1 - AiSoundAttenuation) : 1;
}

/// <summary>
/// A CONS class (level-objects.md §3.3): the action position and vector in console space, the alarm prompt flag, the
```

In `src/OniNextgen.Formats/Templates/ObjectClasses.cs`, replace:
```csharp
    {
        if (Find(files, DoorTag, name) is not { } instance) return null;
        int animation;
        float muffle;
        string open, close;
        {
            var r = new InstanceReader(instance, DoorTag);
            animation = r.ReadInt32(0x10);
            muffle = r.ReadSingle(0x14);
            open = r.ReadFixedString(0x24, 32);
            close = r.ReadFixedString(0x44, 32);
        }
        return new DoorClass(name, Animation(files, instance, animation), open, close, muffle);
    }

    /// <summary>The CONS class <c>CONS&lt;name&gt;</c>; null when it does not exist.</summary>
```
with:
```csharp
    {
        if (Find(files, DoorTag, name) is not { } instance) return null;
        int animation;
        float muffle, aiRadius;
        uint allow, aiType;
        string open, close;
        {
            var r = new InstanceReader(instance, DoorTag);
            animation = r.ReadInt32(0x10);
            muffle = r.ReadSingle(0x14);
            allow = r.ReadUInt32(0x18);
            aiType = r.ReadUInt32(0x1C);
            aiRadius = r.ReadSingle(0x20);
            open = r.ReadFixedString(0x24, 32);
            close = r.ReadFixedString(0x44, 32);
        }
        // AI sound type 0xFFFFFFFF: the door makes no AI noise.
        return new DoorClass(name, Animation(files, instance, animation), open, close, muffle,
            aiType == uint.MaxValue ? null : (AiSoundType)aiType, aiRadius, (DoorSoundAllow)allow);
    }

    /// <summary>The CONS class <c>CONS&lt;name&gt;</c>; null when it does not exist.</summary>
```

- [ ] **Step 6: Record the fields**

In `docs/formats/particles.md`, replace:
```markdown
  84, sounds 288, effects 361, material nodes 223, same in both sets), then tables: impact names (132 B: char[128]
  without `Impt`), material names (132 B), impact lookup (8 B: int16 impact, int16 node count, int32 first node),
  particles (84 B: char[64] class, 4 runtime, int32 Orientation @0x44, int32 Location @0x48, 8 B data: Location 1
  float Offset, Location 4 two bool bytes Decal1/Decal2), sounds (48 B: char[32], 8 runtime, int16 AICanHear,
  int16 AISoundType, float radius), effects (20 B: int16 impact, int16 material, int16 Component, int16 Modifier,
  int16 particle count, 2 pad, int32 sound index (−1 none), int32 first particle), material nodes (8 B: int16
  material, int16 effect count, int32 first effect).
- **`DBMT`** (TMBD) raw: tag, size, int32 1, int32 count (1637), entries of char[32] material + char[32] texture.
```
with:
```markdown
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
```

In `docs/formats/level-objects.md`, replace:
```markdown
|---|---|---|
| 0x08 | link[2] | OFGA geometry (panel 1, panel 2; the second is always empty: double doors reuse panel 1 rotated) |
| 0x10 | link | OBAN open/close animation |
| 0x14 | float | Sound muffle fraction (0.5) |
| 0x18 | uint32 | Sound allow (2 = gunfire) |
| 0x1C | uint32 | AI sound type (−1 = none for all door classes) |
| 0x20 | float | AI sound radius (100) |
| 0x24 / 0x44 | char[32] ×2 | Open / close impulse sound (`door2_shrt` for all L1/L2 classes; `door3_shrt` for some others) |

### 2.3 OBAN object animation [O, D; layout verified on `OBANsmall_anim`, `OBANmed_anim`]
```
with:
```markdown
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
```

- [ ] **Step 7: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~ImpactTableTests|FullyQualifiedName~LevelObjectRecordTests|FullyQualifiedName~DoorTests"`
Expected: PASS: 32 passed (the 3 new tests and the existing ones: the EINO writer now writes the AI fields and the
existing effects, without AI sounds, still read back equal).

Run: `dotnet test --filter "FullyQualifiedName~AiNoiseRealDataTests|FullyQualifiedName~OniSplitImpactTests|FullyQualifiedName~LevelObjectsRealDataTests"` (with the data and `ONI_REFERENCE`)
Expected: PASS: 23 passed. Both sets: 23 AI-hearable entries, identical in AE and vanilla, none audible; footsteps
Walk 25/20/20, Shuffle 20/15/15, Run 80/40/60 unimportant, RunSprint 100/50/70 interesting (Default / Carpet /
Loose_Ground; Metal falls back to Default's 80); Fall interesting 150; Melee on Character melee 150 for every modifier;
Bullet / Energy / Grenade danger 60 / 80 / 150 (w1_tap on Default includes the 60); w3_phr gunshot 150; the ONWC radii;
21 door classes in levels 1–4, gunshot-only at muffle 0.5 (factor 2); only `sbdoor04swing` makes a noise; the
OniSplit impact-table comparison and the door-class test unchanged.

- [ ] **Step 8: Run the whole suite, the checks, and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 1223 passed and 192 skipped without the data; 1415 passed and none skipped with it; the game builds with 0
errors and 0 warnings.

Run: `WALK_HEADLESS=1 bash scripts/walk-check.sh`, `DUEL_HEADLESS=1 bash scripts/duel-check.sh` and `RANGE_HEADLESS=1 bash scripts/range-check.sh`
Expected: 30 `ok` walk lines, 12 duel lines and 22 range lines, all exit 0, numbers unchanged (the impact table and
the door classes only gained fields nobody reads yet).

- [ ] **Step 9: Commit**

```bash
git add src/OniNextgen.Formats/Templates/AiSounds.cs \
  src/OniNextgen.Formats/Templates/Impacts.cs \
  src/OniNextgen.Formats/Domain/ImpactData.cs \
  src/OniNextgen.Formats/Templates/ObjectClasses.cs \
  docs/formats/particles.md \
  docs/formats/level-objects.md \
  tests/OniNextgen.Formats.Tests/RealDataTests/AiNoiseRealDataTests.cs \
  tests/OniNextgen.Formats.Tests/Templates/ImpactTableTests.cs \
  tests/OniNextgen.Formats.Tests/Templates/LevelObjectRecordTests.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/LevelObjectsRealDataTests.cs
git commit -m "AI-noise data: impact-effect AI sounds, door-class AI fields" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```


### Task 4: Sight geometry (CastSight)

The sight set (ruling "Sight geometry", amended in Task 4): every quad the original's sight ray can meet except the
see-through and invisible ones, door pieces always blocking, glass pieces never; built in Formats, cast in Godot on its
own physics layer and in `BoxCollisionWorld` with see-through boxes.

Measured while building this task (collision.md §4.3, ai.md §2.1):
- **There is no force-field flag.** Level 1's force fields, quads 3511 (`Invisible | Vertical | ProjectionBit0 |
  ProjectionBit1`, group 2011) and 241 (`Invisible | Vertical | ProjectionBit0`, group 2012), are invisible barriers;
  no quad of any level of either data set carries bit 0x20. In the original [L] 0x20 is the camera's runtime
  "see-through" mark (set on the quads between the camera and the player), and the AI sight ray skips exactly
  invisible, transparent and broken-glass quads, so **AIs see through level 1's force fields** (they stop Konoko,
  not shots and not sight). `Agqg.cs` is unchanged; ai.md §2.1's "force fields block AI sight" is corrected.
- The original's sight ray does not skip `NoCollision`: the drawn `NoCollision` quads (level 1: 113 `BLACKNESS` fills
  and 64 cable/sign quads; level 2: 199 `BLACKNESS`) block sight although shots pass them. Ghost/StairsUp/StairsDown
  portal panels are not in the original's octree (collision.md §3), so no ray meets them. Hence
  `NoSightCollision = Ghost | StairsUp | StairsDown | Transparent | Invisible` (0x208E), not "the shot set minus
  Transparent", and the sight set is **not** a subset of the shot set: level 1 has 51,150 static sight triangles
  (shots 50,893) plus 3,320 in 113 pieces; level 2 34,865 + 660 in 29 pieces (AE = vanilla).
- Every glass piece of every level is `Transparent` (level 1: 18), but `BuildSight` leaves glass pieces out by kind,
  whatever their flags.
- The new Godot body costs nothing measurable: level 1 windowed `--script-check=10 --settle=300` shows 145 FPS.

**Files:**
- Modify: `src/OniNextgen.Formats/Domain/LevelCollision.cs` (SightCollision, NoSightCollision, BlocksSight, BuildSight), `src/OniNextgen.Formats/Domain/Level.cs`, `src/OniNextgen.Formats/Domain/LevelLoader.cs`, `src/OniNextgen.Simulation/CollisionWorld.cs`, `src/OniNextgen.Simulation/BoxCollisionWorld.cs`, `game/src/LevelBuilder.cs`, `game/src/GodotCollisionWorld.cs`, `docs/formats/collision.md` (the 0x20 row; §4.3 sight geometry, force fields measured), `docs/formats/ai.md` (§2.1: force fields do not block sight)
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/SightCastTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Domain/LevelCollisionTests.cs`, `tests/OniNextgen.Formats.Tests/RealDataTests/LevelCollisionRealDataTests.cs`

**Interfaces:**
- Consumes: `LevelCollisionBuilder` (`NoShotCollision`, `StopsShots`, `BuildShots`, the private `FaceList`, `Valid`, `Target`, `Finish`), `PieceFaces`, `EnvironmentData`, `GunkFlags`, `LevelPieces`, `LevelPiece`, `PieceKind`, `PieceKey`, `LevelPiecesBuilder`, `ICollisionWorld.Cast`, `SurfaceHit`, `Box`, `BoxCollisionWorld` (`Add`, `AddPiece`, `SetPiece`, `Active`), `BuiltLevel` (`SetSolid`, `PieceShapes`, `ShotShapes`), `LevelBuilder.TriangleBody`/`AddShape`, `GodotCollisionWorld.Cast`, `LevelPiecesTests` (`Env`, `Build`, `Quad`, `Groups`, `TextureNames`, `Impacts`).
- Produces:
  - `sealed record SightCollision(Vector3[] Faces)` with `static readonly Empty`, `IReadOnlyDictionary<PieceKey, PieceFaces> Pieces { get; init; }` (textures all null), `int TriangleCount` (namespace `OniNextgen.Formats.Domain`).
  - `const GunkFlags LevelCollisionBuilder.NoSightCollision = Ghost | StairsUp | StairsDown | Transparent | Invisible` (0x208E), `static bool BlocksSight(GunkFlags flags)`, `static SightCollision BuildSight(EnvironmentData env, LevelPieces? pieces = null)` (door pieces always block, glass pieces never, other pieces by `BlocksSight`). No force-field bit (amended in Task 4).
  - `Level.SightCollision` (`SightCollision`, init, default `Empty`), filled by `LevelLoader`.
  - `SurfaceHit? ICollisionWorld.CastSight(Vector3 from, Vector3 to) => Cast(from, to)` (default interface method; namespace `OniNextgen.Simulation`).
  - `Box` gains `bool SeeThrough = false` (last positional parameter); `BoxCollisionWorld.Add(Vector3 min, Vector3 max, string? texture = null, bool seeThrough = false)`; `BoxCollisionWorld.CastSight` skips see-through boxes (static and piece boxes); `Cast` is unchanged (glass still stops shots).
  - Godot: `const uint LevelBuilder.SightLayer = 8`; `BuiltLevel.SightCollision` (`StaticBody3D`), `BuiltLevel.SightSource` (`SightCollision`), `BuiltLevel.SightShapes` (`IReadOnlyDictionary<CollisionShape3D, PieceKey>`), `BuiltLevel.PieceShapes` becomes `(CollisionShape3D? Character, CollisionShape3D? Shot, CollisionShape3D? Sight)` and `SetSolid` switches all three; `GodotCollisionWorld.CastSight` (a ray on `SightLayer`; the hit names its piece, no texture).

- [ ] **Step 1: Write the failing tests**

In `tests/OniNextgen.Formats.Tests/Domain/LevelCollisionTests.cs`, insert before the class's closing brace (after the end of `Piece_quads_collide_in_their_own_faces_and_doors_ignore_NoCollision`, whose last lines are `Assert.Equal(6, LevelCollisionBuilder.Build(env).QuadCount);` and `Assert.Empty(LevelCollisionBuilder.Build(env).Pieces);` and its closing `}`):
```csharp

    [Theory]
    [InlineData(GunkFlags.None, true)]
    [InlineData(GunkFlags.NoCharacterCollision, true)]                       // stair treads, console detail
    [InlineData(GunkFlags.NoCollision, true)]                                // drawn pass-through quads: black fills, cables
    [InlineData(GunkFlags.Impassable | GunkFlags.Furniture, true)]
    [InlineData(GunkFlags.TwoSided, true)]
    [InlineData(GunkFlags.Transparent | GunkFlags.TwoSided, false)]          // glass, chain-link
    [InlineData(GunkFlags.Transparent, false)]
    [InlineData(GunkFlags.Invisible, false)]                                 // blocker boxes, force fields
    [InlineData(GunkFlags.Ghost, false)]                                     // undrawn portal panels
    [InlineData(GunkFlags.StairsUp, false)]
    [InlineData(GunkFlags.StairsDown, false)]
    [InlineData(GunkFlags.DoorFrame | GunkFlags.Ghost, false)]
    public void Sight_set_drops_transparent_quads_and_keeps_walls(GunkFlags flags, bool blocks)
    {
        Assert.Equal(0x208Eu, (uint)LevelCollisionBuilder.NoSightCollision);
        Assert.Equal(blocks, LevelCollisionBuilder.BlocksSight(flags));
        var sight = LevelCollisionBuilder.BuildSight(new EnvironmentData(Points, Uvs, new[] { Quad(flags) }, new ushort[1]));
        Assert.Equal(blocks ? 2 : 0, sight.TriangleCount);
        Assert.Equal(blocks ? 6 : 0, sight.Faces.Length);
        Assert.Equal(0, SightCollision.Empty.TriangleCount);
    }

    [Fact]
    public void Force_fields_and_other_invisible_quads_never_block_sight()
    {
        // The original's sight test skips invisible, transparent and broken-glass quads only [L]. Level 1's force
        // fields (quads 3511 and 241) are invisible barriers; bit 0x20 is the camera's runtime see-through mark, set on
        // no quad of the data, so it is neither named nor special here.
        Assert.False(Enum.IsDefined(typeof(GunkFlags), 0x20u));
        Assert.True(LevelCollisionBuilder.BlocksSight((GunkFlags)0x20));
        var forceField = GunkFlags.Invisible | GunkFlags.Vertical | GunkFlags.ProjectionBit0;
        Assert.False(LevelCollisionBuilder.BlocksSight(forceField));

        var env = new EnvironmentData(Points, Uvs, new[] { Quad(GunkFlags.None), Quad(forceField) }, new ushort[2]);
        var pieces = new LevelPieces(new[] { new LevelPiece(new PieceKey(PieceKind.Group, 2011), new[] { 1 }, 2011, false) });
        var sight = LevelCollisionBuilder.BuildSight(env, pieces);
        Assert.Equal(2, sight.TriangleCount);
        Assert.Empty(sight.Pieces);
    }

    [Fact]
    public void Door_pieces_block_sight_and_glass_pieces_never_do()
    {
        var env = LevelPiecesTests.Env();
        var sight = LevelCollisionBuilder.BuildSight(env, LevelPiecesTests.Build());
        var door = new PieceKey(PieceKind.Door, 7233);

        // Static: the wall (quad 0); the unbreakable glass 6 and the door-frame marker 7 are see-through.
        Assert.Equal(2, sight.TriangleCount);
        // Both door quads block although they carry NoCollision; the group's wall blocks, its invisible blocker
        // (group 2010) and every glass pane do not.
        Assert.Equal(new[] { door, new PieceKey(PieceKind.Group, 101) }, sight.Pieces.Keys);
        Assert.Equal(4, sight.Pieces[door].TriangleCount);
        Assert.Equal(2, sight.Pieces[new PieceKey(PieceKind.Group, 101)].TriangleCount);
        Assert.All(sight.Pieces.Values, p => Assert.All(p.Textures, Assert.Null));

        // A breakable pane stays out even without the Transparent flag (R-Glass decides by its material).
        var quads = env.Quads.ToArray();
        quads[5] = LevelPiecesTests.Quad();
        var opaque = env with { Quads = quads };
        var pieces = LevelPiecesBuilder.Build(opaque, LevelPiecesTests.Groups, LevelPiecesTests.TextureNames, LevelPiecesTests.Impacts);
        Assert.Equal(new PieceKey(PieceKind.Glass, 5), pieces.Of(5));
        Assert.Equal(2, LevelCollisionBuilder.BuildSight(opaque, pieces).TriangleCount);
        Assert.False(LevelCollisionBuilder.BuildSight(opaque, pieces).Pieces.ContainsKey(new PieceKey(PieceKind.Glass, 5)));

        // Without pieces the door quads block like walls (they are not transparent), so do the group's wall and quad 0.
        Assert.Equal(2 + 4 + 2, LevelCollisionBuilder.BuildSight(env).TriangleCount);
    }
```

Create `tests/OniNextgen.Formats.Tests/Simulation/SightCastTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-SightGeometry: AI sight passes glass, stops at walls and closed doors; shots still stop at glass.</summary>
public class SightCastTests
{
    private static readonly Vector3 Eye = new(0, 15, 0);
    private static readonly Vector3 Target = new(0, 15, 100);

    /// <summary>A floor, a glass pane at z 50 and a wall at z 80.</summary>
    private static BoxCollisionWorld GlassThenWall() => BoxCollisionWorld.Flat()
        .Add(new Vector3(-20, 0, 49.9f), new Vector3(20, 30, 50.1f), "GLASS", seeThrough: true)
        .Add(new Vector3(-20, 0, 80), new Vector3(20, 30, 82), "WALL");

    [Fact]
    public void Cast_sight_passes_see_through_boxes()
    {
        var hit = GlassThenWall().CastSight(Eye, Target);
        Assert.NotNull(hit);
        Assert.Equal(80, hit.Value.Point.Z, 3);
        Assert.Equal("WALL", hit.Value.Texture);
        Assert.Null(GlassThenWall().CastSight(Eye, new Vector3(0, 15, 70)));   // only glass in between
    }

    [Fact]
    public void Cast_still_stops_at_see_through_boxes()
    {
        var hit = GlassThenWall().Cast(Eye, Target);
        Assert.NotNull(hit);
        Assert.Equal(49.9f, hit.Value.Point.Z, 3);
        Assert.Equal("GLASS", hit.Value.Texture);
        Assert.False(new Box(Vector3.Zero, Vector3.One).SeeThrough);   // boxes block sight by default
    }

    [Fact]
    public void A_closed_door_piece_blocks_sight_until_it_is_not_solid()
    {
        var door = new PieceKey(PieceKind.Door, 7);
        var pane = new PieceKey(PieceKind.Glass, 3);
        var world = BoxCollisionWorld.Flat()
            .AddPiece(door, new Box(new Vector3(-20, 0, 39.5f), new Vector3(20, 30, 40.5f), "DOOR"))
            .AddPiece(pane, new Box(new Vector3(-20, 0, 59.9f), new Vector3(20, 30, 60.1f), "GLASS", SeeThrough: true));

        var hit = world.CastSight(Eye, Target);
        Assert.Equal(door, hit?.Piece);
        Assert.Equal(39.5f, hit!.Value.Point.Z, 3);

        world.SetPiece(door, visible: true, solid: false);      // the door opened
        Assert.Null(world.CastSight(Eye, Target));              // the pane is see-through
        Assert.Equal(pane, world.Cast(Eye, Target)?.Piece);     // but stops shots
    }

    [Fact]
    public void Default_cast_sight_is_the_shot_cast()
    {
        ICollisionWorld world = new ShotsOnly(GlassThenWall());
        Assert.Equal(world.Cast(Eye, Target), world.CastSight(Eye, Target));
        Assert.Equal(49.9f, world.CastSight(Eye, Target)!.Value.Point.Z, 3);
    }

    /// <summary>A collision world that implements only the shot cast (as the 5a ones did).</summary>
    private sealed class ShotsOnly(BoxCollisionWorld inner) : ICollisionWorld
    {
        public CollisionMove Move(Vector3 feet, Vector3 delta, CharacterShape shape) => inner.Move(feet, delta, shape);
        public float? FindFloor(Vector3 feet, float above, float below) => inner.FindFloor(feet, above, below);
        public bool Fits(Vector3 feet, CharacterShape shape) => inner.Fits(feet, shape);
        public SurfaceHit? Cast(Vector3 from, Vector3 to) => inner.Cast(from, to);
    }
}
```

In `tests/OniNextgen.Formats.Tests/RealDataTests/LevelCollisionRealDataTests.cs`, replace:
```csharp
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;
```
with:
```csharp
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
```

In the same file, insert before the class's closing brace (after the private `FloorGap` helper, which ends with `return best;` and `}`):
```csharp

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Sight_collision_builds_for_every_level()
    {
        var counts = new List<(int Level, int Static, int Pieces)>();
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int n in data.LevelNumbers)
            {
                var level = LevelLoader.Load(data, n);
                var sight = level.SightCollision;
                int pieces = sight.Pieces.Values.Sum(p => p.TriangleCount);
                output.WriteLine($"{set} level {n}: {sight.TriangleCount} sight triangles + {pieces} in {sight.Pieces.Count} pieces " +
                                 $"(shots {level.ShotCollision.TriangleCount} + {level.ShotCollision.Pieces.Values.Sum(p => p.TriangleCount)})");
                Assert.True(sight.TriangleCount > 0);
                // Every door piece blocks sight as it stops shots; no glass pane does.
                Assert.Equal(level.ShotCollision.Pieces.Keys.Where(k => k.Kind == PieceKind.Door),
                    sight.Pieces.Keys.Where(k => k.Kind == PieceKind.Door));
                Assert.DoesNotContain(sight.Pieces.Keys, k => k.Kind == PieceKind.Glass);
                // No quad of the data carries bit 0x20 (the camera's runtime see-through mark [L]).
                using var files = data.OpenLevel(n);
                Assert.DoesNotContain(LevelLoader.ReadEnvironment(files).Data.Quads, q => ((uint)q.Flags & 0x20) != 0);
                counts.Add((n, sight.TriangleCount, pieces));
            }
        }
        // AE = vanilla. Levels 1 and 2 (measured): the static sight set has the shot set's triangles (50,893 / 34,581)
        // minus the shot-stopping transparent quads, plus the drawn NoCollision quads (black fills, cables) shots pass.
        Assert.Equal(28, counts.Count);
        Assert.Equal(counts.Take(14), counts.Skip(14));
        Assert.Equal((1, 51_150, 3_320), counts[0]);
        Assert.Equal((2, 34_865, 660), counts[1]);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_glass_is_not_in_the_sight_set()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var level = LevelLoader.Load(data, 1);
            Assert.Equal(18, level.Pieces.Glass.Count);   // GLASS_TARGET_BREAK panes
            Assert.All(level.Pieces.Glass, g =>
            {
                Assert.True(level.ShotCollision.Pieces.ContainsKey(g));
                Assert.False(level.SightCollision.Pieces.ContainsKey(g));
            });
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_force_fields_are_not_in_the_sight_set()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var files = data.OpenLevel(1);
            var quads = LevelLoader.ReadEnvironment(files).Data.Quads;
            // forcefield1 / forcefield2 (collision.md §4.1): invisible barriers, without bit 0x20.
            Assert.Equal(GunkFlags.Invisible | GunkFlags.Vertical | GunkFlags.ProjectionBit0 | GunkFlags.ProjectionBit1, quads[3511].Flags);
            Assert.Equal(GunkFlags.Invisible | GunkFlags.Vertical | GunkFlags.ProjectionBit0, quads[241].Flags);

            var level = LevelLoader.Load(data, 1);
            foreach (int group in new[] { 2011, 2012 })
            {
                var key = new PieceKey(PieceKind.Group, group);
                Assert.True(level.Collision.Pieces.ContainsKey(key));         // they stop her
                Assert.False(level.ShotCollision.Pieces.ContainsKey(key));    // not shots
                Assert.False(level.SightCollision.Pieces.ContainsKey(key));   // nor AI sight [L]
            }
        }
    }
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~LevelCollisionTests|FullyQualifiedName~SightCastTests"`
Expected: FAIL: the test project does not compile (`'LevelCollisionBuilder' does not contain a definition for
'NoSightCollision'`, `… 'BlocksSight'`, `… 'BuildSight'`, `The name 'SightCollision' does not exist`, `'Level' does not
contain a definition for 'SightCollision'`, `The best overload for 'Add' does not have a parameter named
'seeThrough'`, `'BoxCollisionWorld' does not contain a definition for 'CastSight'`, `'Box' does not contain a
definition for 'SeeThrough'`).

- [ ] **Step 3: The sight set**

In `src/OniNextgen.Formats/Domain/LevelCollision.cs`, insert before the line `/// <summary>One piece's collision triangles (engine space, three corners each) and each triangle's texture name.</summary>`:
```csharp
/// <summary>
/// The level triangles AI sight stops at (R-SightGeometry), in engine space like <see cref="LevelCollision"/>, three
/// corners per triangle: every drawn, non-transparent quad, so AIs see through glass and invisible barriers but not
/// through walls or closed doors. No texture names (a sight hit needs none).
/// </summary>
public sealed record SightCollision(Vector3[] Faces)
{
    public static readonly SightCollision Empty = new(Array.Empty<Vector3>());

    /// <summary>The sight triangles of each switchable piece (left out of <see cref="Faces"/>): every door quad, no glass pane, script groups by the usual mask.</summary>
    public IReadOnlyDictionary<PieceKey, PieceFaces> Pieces { get; init; } = new Dictionary<PieceKey, PieceFaces>();

    public int TriangleCount => Faces.Length / 3;
}

```

In the same file, insert before the line `    /// <summary>The texture name as the texture → material table lists it: without the TXMP prefix.</summary>`:
```csharp
    /// <summary>
    /// R-SightGeometry: AI sight passes quads with one of these flags: see-through (Transparent: glass, chain-link,
    /// the transparent stair panels), not drawn (Invisible: character blockers, ramps, level 1's force fields) and the
    /// portal panels (Ghost, StairsUp/Down), which are not in the original's octree. The original's sight ray skips
    /// invisible, transparent and broken-glass quads only [L], so drawn NoCollision quads (black fills, cables) stop
    /// sight although shots pass them.
    /// </summary>
    public const GunkFlags NoSightCollision = GunkFlags.Ghost | GunkFlags.StairsUp | GunkFlags.StairsDown
        | GunkFlags.Transparent | GunkFlags.Invisible;

    public static bool BlocksSight(GunkFlags flags) => (flags & NoSightCollision) == 0;

    /// <summary>
    /// The sight geometry: the quads that block sight, triangulated like <see cref="Build"/>. Quads with out-of-range
    /// point indices are left out.
    /// </summary>
    /// <param name="pieces">When given, the quads of each piece go to <see cref="SightCollision.Pieces"/>: a door's quads
    /// always block (a closed door hides what is behind it; the piece switch opens it), a breakable glass pane never
    /// does (broken or not, R-Glass), other pieces' quads by <see cref="BlocksSight"/>.</param>
    public static SightCollision BuildSight(EnvironmentData env, LevelPieces? pieces = null)
    {
        var main = new FaceList();
        var byPiece = new Dictionary<PieceKey, FaceList>();
        for (int index = 0; index < env.Quads.Length; index++)
        {
            var quad = env.Quads[index];
            var piece = pieces?.Of(index);
            bool blocks = piece?.Kind switch
            {
                PieceKind.Door => true,
                PieceKind.Glass => false,
                _ => BlocksSight(quad.Flags),
            };
            if (!blocks || !Valid(env, quad)) continue;
            Target(main, byPiece, piece).Add(env, quad, null);
        }
        return new SightCollision(main.Faces.ToArray()) { Pieces = Finish(byPiece) };
    }

```

In `src/OniNextgen.Formats/Domain/Level.cs`, replace:
```csharp
    /// <summary>The env_show state the level starts with (<see cref="LevelStartScript"/>); None when no main script was found.</summary>
    public LevelStartScript StartScript { get; init; } = LevelStartScript.None;

    /// <summary>The switchable pieces (doors, script groups, breakable glass) whose quads the geometry and both collision meshes keep apart.</summary>
    public LevelPieces Pieces { get; init; } = LevelPieces.Empty;
```
with:
```csharp
    /// <summary>What AI sight is stopped by (milestone 5b-1, R-SightGeometry); empty unless the loader built it.</summary>
    public SightCollision SightCollision { get; init; } = SightCollision.Empty;

    /// <summary>The env_show state the level starts with (<see cref="LevelStartScript"/>); None when no main script was found.</summary>
    public LevelStartScript StartScript { get; init; } = LevelStartScript.None;

    /// <summary>The switchable pieces (doors, script groups, breakable glass) whose quads the geometry and collision meshes keep apart.</summary>
    public LevelPieces Pieces { get; init; } = LevelPieces.Empty;
```

In `src/OniNextgen.Formats/Domain/LevelLoader.cs`, replace:
```csharp
        var shots = LevelCollisionBuilder.BuildShots(env.Data, names, pieces);
        options.Progress?.Invoke(1f);
```
with:
```csharp
        var shots = LevelCollisionBuilder.BuildShots(env.Data, names, pieces);
        var sight = LevelCollisionBuilder.BuildSight(env.Data, pieces);
        options.Progress?.Invoke(1f);
```

In `src/OniNextgen.Formats/Domain/LevelLoader.cs`, replace:
```csharp
            ShotCollision = shots,
            StartScript = startScript,
```
with:
```csharp
            ShotCollision = shots,
            SightCollision = sight,
            StartScript = startScript,
```

- [ ] **Step 4: The sight cast in the simulation**

In `src/OniNextgen.Simulation/CollisionWorld.cs`, replace:
```csharp
    SurfaceHit? Cast(Vector3 from, Vector3 to);
}
```
with:
```csharp
    SurfaceHit? Cast(Vector3 from, Vector3 to);

    /// <summary>
    /// The first hit of the segment against the sight geometry (R-SightGeometry: what AI sight stops at; glass and
    /// invisible barriers let it pass, walls and closed doors do not), null when it hits nothing. Characters are never
    /// hit. Worlds without a separate sight set fall back to <see cref="Cast"/>.
    /// </summary>
    SurfaceHit? CastSight(Vector3 from, Vector3 to) => Cast(from, to);
}
```

In `src/OniNextgen.Simulation/BoxCollisionWorld.cs`, replace:
```csharp
/// <summary>An axis-aligned box of level geometry; its top is a floor. <see cref="Texture"/> is what <see cref="BoxCollisionWorld.Cast"/> reports.</summary>
public readonly record struct Box(Vector3 Min, Vector3 Max, string? Texture = null);

/// <summary>
/// A collision world made of axis-aligned boxes, for unit tests (spec §3.1 "a fake implementation backs the unit tests").
/// The character is approximated by the box around its capsule; moves are swept one axis at a time (x, z, then y), which
/// slides along walls. Every box top is a walkable floor, and every box stops shots (<see cref="Cast"/>). Boxes added
/// with <see cref="AddPiece"/> belong to a switchable piece: they collide only while the piece is solid, and a cast
/// that hits one reports the piece.
```
with:
```csharp
/// <summary>
/// An axis-aligned box of level geometry; its top is a floor. <see cref="Texture"/> is what <see cref="BoxCollisionWorld.Cast"/>
/// reports. A <see cref="SeeThrough"/> box (glass) stops characters and shots but not AI sight.
/// </summary>
public readonly record struct Box(Vector3 Min, Vector3 Max, string? Texture = null, bool SeeThrough = false);

/// <summary>
/// A collision world made of axis-aligned boxes, for unit tests (spec §3.1 "a fake implementation backs the unit tests").
/// The character is approximated by the box around its capsule; moves are swept one axis at a time (x, z, then y), which
/// slides along walls. Every box top is a walkable floor, every box stops shots (<see cref="Cast"/>) and every box but
/// the see-through ones stops AI sight (<see cref="CastSight"/>). Boxes added
/// with <see cref="AddPiece"/> belong to a switchable piece: they collide only while the piece is solid, and a cast
/// that hits one reports the piece.
```

In `src/OniNextgen.Simulation/BoxCollisionWorld.cs`, replace:
```csharp
    public BoxCollisionWorld Add(Vector3 min, Vector3 max, string? texture = null)
    {
        Boxes.Add(new Box(min, max, texture));
```
with:
```csharp
    public BoxCollisionWorld Add(Vector3 min, Vector3 max, string? texture = null, bool seeThrough = false)
    {
        Boxes.Add(new Box(min, max, texture, seeThrough));
```

In `src/OniNextgen.Simulation/BoxCollisionWorld.cs`, replace:
```csharp
    public SurfaceHit? Cast(Vector3 from, Vector3 to)
    {
        var d = to - from;
        if (d.LengthSquared() < 1e-12f) return null;
        SurfaceHit? best = null;
        foreach (var (b, piece) in Active())
        {
```
with:
```csharp
    public SurfaceHit? Cast(Vector3 from, Vector3 to) => Cast(from, to, sight: false);

    /// <summary>As <see cref="Cast"/>, passing see-through boxes.</summary>
    public SurfaceHit? CastSight(Vector3 from, Vector3 to) => Cast(from, to, sight: true);

    private SurfaceHit? Cast(Vector3 from, Vector3 to, bool sight)
    {
        var d = to - from;
        if (d.LengthSquared() < 1e-12f) return null;
        SurfaceHit? best = null;
        foreach (var (b, piece) in Active())
        {
            if (sight && b.SeeThrough) continue;
```

- [ ] **Step 5: The sight layer in Godot**

In `game/src/LevelBuilder.cs`, replace:
```csharp
/// A built level. Its switchable pieces (doors, script groups, glass panes) are separate meshes and separate collision
/// shapes on the character and shot bodies; <see cref="SetPiece"/> shows, hides, enables and disables them, and
```
with:
```csharp
/// A built level. Its switchable pieces (doors, script groups, glass panes) are separate meshes and separate collision
/// shapes on the character, shot and sight bodies; <see cref="SetPiece"/> shows, hides, enables and disables them, and
```

In `game/src/LevelBuilder.cs`, replace:
```csharp
    public required ShotCollision ShotSource { get; init; }

    /// <summary>Each drawn piece's mesh (pieces whose quads are all undrawn have none).</summary>
    public required IReadOnlyDictionary<PieceKey, MeshInstance3D> PieceMeshes { get; init; }

    /// <summary>Each piece's shape on the character body and on the shot body (either may be missing).</summary>
    public required IReadOnlyDictionary<PieceKey, (CollisionShape3D? Character, CollisionShape3D? Shot)> PieceShapes { get; init; }

    /// <summary>The shot body's shapes: the static one (no piece) and each piece's, with their triangles' textures.</summary>
    public required IReadOnlyDictionary<CollisionShape3D, (PieceKey? Piece, string?[] Textures)> ShotShapes { get; init; }
```
with:
```csharp
    public required ShotCollision ShotSource { get; init; }

    /// <summary>The static body AI sight collides with (<see cref="LevelBuilder.SightLayer"/>, R-SightGeometry).</summary>
    public required StaticBody3D SightCollision { get; init; }
    public required SightCollision SightSource { get; init; }

    /// <summary>Each drawn piece's mesh (pieces whose quads are all undrawn have none).</summary>
    public required IReadOnlyDictionary<PieceKey, MeshInstance3D> PieceMeshes { get; init; }

    /// <summary>Each piece's shape on the character, shot and sight bodies (any may be missing).</summary>
    public required IReadOnlyDictionary<PieceKey, (CollisionShape3D? Character, CollisionShape3D? Shot, CollisionShape3D? Sight)> PieceShapes { get; init; }

    /// <summary>The shot body's shapes: the static one (no piece) and each piece's, with their triangles' textures.</summary>
    public required IReadOnlyDictionary<CollisionShape3D, (PieceKey? Piece, string?[] Textures)> ShotShapes { get; init; }

    /// <summary>The sight body's piece shapes (its static shape names no piece).</summary>
    public required IReadOnlyDictionary<CollisionShape3D, PieceKey> SightShapes { get; init; }
```

In `game/src/LevelBuilder.cs`, replace:
```csharp
        if (shapes.Shot is { } shot) shot.Disabled = !solid;
    }
```
with:
```csharp
        if (shapes.Shot is { } shot) shot.Disabled = !solid;
        if (shapes.Sight is { } sight) sight.Disabled = !solid;
    }
```

In `game/src/LevelBuilder.cs`, replace:
```csharp
        var pieceShapes = new Dictionary<PieceKey, (CollisionShape3D? Character, CollisionShape3D? Shot)>();
        foreach (var piece in level.Pieces.All)
        {
            var character = level.Collision.Pieces.TryGetValue(piece.Key, out var c) ? AddShape(collision, $"Piece {piece.Key}", c.Faces) : null;
            CollisionShape3D? shot = null;
            if (level.ShotCollision.Pieces.TryGetValue(piece.Key, out var sp) && AddShape(shots, $"Piece {piece.Key}", sp.Faces) is { } added)
            {
                shot = added;
                shotShapes[added] = (piece.Key, sp.Textures);
            }
            if (character is not null || shot is not null) pieceShapes[piece.Key] = (character, shot);
        }

        var built = new BuiltLevel
        {
            Root = root, Bounds = bounds ?? new Aabb(), Slots = slots, Collision = collision, CollisionSource = level.Collision,
            ShotCollision = shots, ShotSource = level.ShotCollision, PieceMeshes = pieceMeshes, PieceShapes = pieceShapes,
            ShotShapes = shotShapes,
        };
```
with:
```csharp
        var sight = TriangleBody("SightCollision", SightLayer, level.SightCollision.Faces);
        root.AddChild(sight);
        var sightShapes = new Dictionary<CollisionShape3D, PieceKey>();
        var pieceShapes = new Dictionary<PieceKey, (CollisionShape3D? Character, CollisionShape3D? Shot, CollisionShape3D? Sight)>();
        foreach (var piece in level.Pieces.All)
        {
            var character = level.Collision.Pieces.TryGetValue(piece.Key, out var c) ? AddShape(collision, $"Piece {piece.Key}", c.Faces) : null;
            CollisionShape3D? shot = null;
            if (level.ShotCollision.Pieces.TryGetValue(piece.Key, out var sp) && AddShape(shots, $"Piece {piece.Key}", sp.Faces) is { } added)
            {
                shot = added;
                shotShapes[added] = (piece.Key, sp.Textures);
            }
            var seen = level.SightCollision.Pieces.TryGetValue(piece.Key, out var sg) ? AddShape(sight, $"Piece {piece.Key}", sg.Faces) : null;
            if (seen is not null) sightShapes[seen] = piece.Key;
            if (character is not null || shot is not null || seen is not null) pieceShapes[piece.Key] = (character, shot, seen);
        }

        var built = new BuiltLevel
        {
            Root = root, Bounds = bounds ?? new Aabb(), Slots = slots, Collision = collision, CollisionSource = level.Collision,
            ShotCollision = shots, ShotSource = level.ShotCollision, SightCollision = sight, SightSource = level.SightCollision,
            PieceMeshes = pieceMeshes, PieceShapes = pieceShapes, ShotShapes = shotShapes, SightShapes = sightShapes,
        };
```

In `game/src/LevelBuilder.cs`, replace:
```csharp
    public const uint ShotLayer = 4;
```
with:
```csharp
    public const uint ShotLayer = 4;

    /// <summary>
    /// Physics layer of the sight geometry (R-SightGeometry): only <see cref="GodotCollisionWorld.CastSight"/> queries it,
    /// so it never blocks characters, shots or the camera.
    /// </summary>
    public const uint SightLayer = 8;
```

In `game/src/GodotCollisionWorld.cs`, replace:
```csharp
/// piece and the hit face index the texture (<see cref="BuiltLevel.ShotShapes"/>). Pieces are switched by enabling and
/// disabling their shapes on both bodies (<see cref="SetPiece"/>). The controller works in Oni units; this class
```
with:
```csharp
/// piece and the hit face index the texture (<see cref="BuiltLevel.ShotShapes"/>); AI sight casts rays against the sight
/// body only (<see cref="LevelBuilder.SightLayer"/>, <see cref="BuiltLevel.SightShapes"/>). Pieces are switched by
/// enabling and disabling their shapes on all three bodies (<see cref="SetPiece"/>). The controller works in Oni units; this class
```

In `game/src/GodotCollisionWorld.cs`, replace:
```csharp
    public SurfaceHit? Cast(OniVector3 from, OniVector3 to)
    {
        var start = ToEngine(from);
        var end = ToEngine(to);
        if (start.DistanceSquaredTo(end) < 1e-12f) return null;
        var query = PhysicsRayQueryParameters3D.Create(start, end, LevelBuilder.ShotLayer);
        query.HitBackFaces = true;
        var hit = _body.GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count == 0) return null;
        var position = (Vector3)hit["position"];
        var normal = (Vector3)hit["normal"];
        var direction = end - start;
        if (normal.Dot(direction) > 0) normal = -normal;   // face the segment's start
        int face = hit.TryGetValue("face_index", out var index) ? (int)index : -1;
        var (piece, textures) = ShotShape(hit);
        string? texture = (uint)face < (uint)textures.Length ? textures[face] : null;
        float fraction = Mathf.Clamp(start.DistanceTo(position) / direction.Length(), 0, 1);
        return new SurfaceHit(new OniVector3(position.X, position.Y, position.Z) / OniSpace.Scale,
            new OniVector3(normal.X, normal.Y, normal.Z), fraction, texture, piece);
    }

    /// <summary>The piece and triangle textures of the shot shape a ray hit (the "collider" body and its "shape" index).</summary>
    private (PieceKey? Piece, string?[] Textures) ShotShape(Godot.Collections.Dictionary hit)
    {
        if (Level is null || !hit.TryGetValue("collider", out var collider) || !hit.TryGetValue("shape", out var shape))
            return (null, System.Array.Empty<string?>());
        if (collider.AsGodotObject() is not CollisionObject3D body) return (null, System.Array.Empty<string?>());
        uint owner = body.ShapeFindOwner((int)shape);
        return body.ShapeOwnerGetOwner(owner) is CollisionShape3D node && Level.ShotShapes.TryGetValue(node, out var found)
            ? found
            : (null, System.Array.Empty<string?>());
    }
```
with:
```csharp
    public SurfaceHit? Cast(OniVector3 from, OniVector3 to) => Ray(from, to, LevelBuilder.ShotLayer);

    /// <summary>As <see cref="Cast"/> on the sight body; the hit names its piece but no texture.</summary>
    public SurfaceHit? CastSight(OniVector3 from, OniVector3 to) => Ray(from, to, LevelBuilder.SightLayer);

    private SurfaceHit? Ray(OniVector3 from, OniVector3 to, uint layer)
    {
        var start = ToEngine(from);
        var end = ToEngine(to);
        if (start.DistanceSquaredTo(end) < 1e-12f) return null;
        var query = PhysicsRayQueryParameters3D.Create(start, end, layer);
        query.HitBackFaces = true;
        var hit = _body.GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count == 0) return null;
        var position = (Vector3)hit["position"];
        var normal = (Vector3)hit["normal"];
        var direction = end - start;
        if (normal.Dot(direction) > 0) normal = -normal;   // face the segment's start
        int face = hit.TryGetValue("face_index", out var index) ? (int)index : -1;
        PieceKey? piece;
        string? texture = null;
        if (layer == LevelBuilder.ShotLayer)
        {
            (piece, var textures) = Shape(hit) is { } node && Level!.ShotShapes.TryGetValue(node, out var found)
                ? found
                : (null, System.Array.Empty<string?>());
            texture = (uint)face < (uint)textures.Length ? textures[face] : null;
        }
        else
        {
            piece = Shape(hit) is { } node && Level!.SightShapes.TryGetValue(node, out var key) ? key : null;
        }
        float fraction = Mathf.Clamp(start.DistanceTo(position) / direction.Length(), 0, 1);
        return new SurfaceHit(new OniVector3(position.X, position.Y, position.Z) / OniSpace.Scale,
            new OniVector3(normal.X, normal.Y, normal.Z), fraction, texture, piece);
    }

    /// <summary>The level shape a ray hit (the "collider" body and its "shape" index); null without a level.</summary>
    private CollisionShape3D? Shape(Godot.Collections.Dictionary hit)
    {
        if (Level is null || !hit.TryGetValue("collider", out var collider) || !hit.TryGetValue("shape", out var shape))
            return null;
        if (collider.AsGodotObject() is not CollisionObject3D body) return null;
        uint owner = body.ShapeFindOwner((int)shape);
        return body.ShapeOwnerGetOwner(owner) as CollisionShape3D;
    }
```

- [ ] **Step 6: Record the sight set**

In `docs/formats/collision.md`, replace:
```markdown
| 0x20 | (Jelloed) | 0 | 0 | Runtime only (wiki). |
```
with:
```markdown
| 0x20 | (Jelloed) | 0 | 0 | Runtime only: the camera marks the quads between it and the player see-through [L]. No quad of either data set carries it (measured 5b-1); it is not a force-field flag. |
```

In `docs/formats/collision.md`, insert before the line `## 5. Character physics constants (ONCC)`:
```markdown
### 4.3 Sight geometry (milestone 5b-1, R-SightGeometry)

AI sight uses a third mesh. The original's sight ray skips invisible, transparent and broken-glass quads [L] and, like
every octree ray, never meets the portal panels (§3); so the sight set is every quad except `Ghost`, `StairsUp`,
`StairsDown`, `Transparent` and `Invisible` (mask 0x208E, `LevelCollisionBuilder.NoSightCollision`). Unlike shots,
drawn `NoCollision` quads (the `BLACKNESS` fills and the cables) stop sight. Pieces: a door's quads always block (the
piece switch opens it), a breakable glass pane never does (all of them are `Transparent` anyway), script groups by the
mask; hidden pieces stop nothing, as for shots. No triangle keeps a texture name.

**Force fields.** Level 1's forcefield1/forcefield2 barriers, quads 3511 (`Invisible | Vertical | ProjectionBit0 |
ProjectionBit1`) and 241 (`Invisible | Vertical | ProjectionBit0`), are invisible: they stop Konoko (§4.1) but neither
shots nor AI sight, in the original as here. Bit 0x20 (§1) is not a force-field flag and no quad has it.

**Measured** (AE = vanilla, `LevelCollisionRealDataTests`): level 1 has 51,150 static sight triangles and 3,320 in 113
pieces (shots: 50,893 + 3,356), level 2 34,865 + 660 in 29 pieces (shots: 34,581 + 744); every level's door pieces are
in the sight set and none of its glass panes (level 1's 18 `GLASS_TARGET_BREAK` panes). In Godot the mesh is a third
two-sided concave body on its own physics layer (`LevelBuilder.SightLayer` = 8), queried only by
`GodotCollisionWorld.CastSight`; its piece shapes switch with the character and shot shapes.

```

In `docs/formats/ai.md`, replace:
```markdown
  glass** (and, because the test excludes characters, through other characters). Force fields (jello quads) block
  AI sight. Shooting LOS is a separate test that treats breakable glass as shoot-through.
```
with:
```markdown
  glass** (and, because the test excludes characters, through other characters). Level 1's force fields are
  invisible quads, so AIs see through them too (measured in 5b-1, collision.md §4.3; the "jello" bit 0x20 is the
  camera's runtime see-through mark, on no quad of the data). Shooting LOS is a separate test that treats breakable
  glass as shoot-through.
```

- [ ] **Step 7: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~LevelCollisionTests|FullyQualifiedName~SightCastTests"`
Expected: PASS: 51 passed (12 sight-mask cases, the force-field and door/glass tests, the 4 cast tests and the
existing collision tests).

Run: `dotnet test --filter "FullyQualifiedName~LevelCollisionRealDataTests"` (with the data)
Expected: PASS: 7 passed. Both sets: every level's sight set builds, door pieces equal the shot set's, no glass piece;
no quad has bit 0x20; level 1 51,150 + 3,320, level 2 34,865 + 660 (AE = vanilla); level 1's 18 glass panes stop
shots but not sight; quads 3511 and 241 have exactly the flags above and groups 2011/2012 are in the character set
only.

- [ ] **Step 8: Run the whole suite, the checks, and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 1241 passed and 195 skipped without the data; 1436 passed and none skipped with it; the game builds with 0
errors and 0 warnings.

Run: `WALK_HEADLESS=1 bash scripts/walk-check.sh`, `DUEL_HEADLESS=1 bash scripts/duel-check.sh` and `RANGE_HEADLESS=1 bash scripts/range-check.sh`
Expected: 30 `ok` walk lines, 12 duel lines and 22 range lines, all exit 0, every line identical to Task 3's (the
sight body is on its own layer: no movement or shot changes).

Run: `ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- --play --level=1 --script-check=10 --settle=300 2>&1 | grep '^script level'`
Expected: `script level 1 ae: ticks=600 … errors=0 … fps=N` with N ≥ 60 (measured 145 on the M1 Max).

- [ ] **Step 9: Commit**

```bash
git add src/OniNextgen.Formats/Domain/LevelCollision.cs \
  src/OniNextgen.Formats/Domain/Level.cs \
  src/OniNextgen.Formats/Domain/LevelLoader.cs \
  src/OniNextgen.Simulation/CollisionWorld.cs \
  src/OniNextgen.Simulation/BoxCollisionWorld.cs \
  game/src/LevelBuilder.cs \
  game/src/GodotCollisionWorld.cs \
  docs/formats/collision.md \
  docs/formats/ai.md \
  tests/OniNextgen.Formats.Tests/Simulation/SightCastTests.cs \
  tests/OniNextgen.Formats.Tests/Domain/LevelCollisionTests.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/LevelCollisionRealDataTests.cs
git commit -m "Sight geometry: the AI sight set, CastSight, the Godot sight layer" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

### Task 5: The AI-noise channel and its emitters

`AiNoiseChannel`, a level system that collects every AI noise of a tick from the emitters and hands them to perception
in the next tick's Perception phase (ruling "Perception phase"); `LevelPhase.Perception`; and the emitters of
R-Hearing: footsteps and landings by floor material (the game sounds' footstep path and `ImpactData.AiSounds`), the
crouch moves and slides (60, unimportant) and taunts (150, interesting) half-way through each animation, melee hits
and blocks (150 × 1 / 1.5 / 2 by the part's damage, melee), throws (150, melee), weapon fire (the firing mode's
`AISoundRadius`, gunshot), particle impacts (their impact entry's AI sound), the gun-hit shout (120, gunshot, from an
AI victim, naming the shooter), a door class's AI sound and `ai2_debug_makesound [type] [volume]` (at the player).

Measured while building this task ([L] read for behaviour; ai.md §2.2 amended):
- The "crouch" noise is made by the crouch-forward/back/left/right animation types (rolls; Konoko's run slide is
  `KONOKOrun_slide`, type CrouchForward) and Slide, not by the crouch walk: test renamed
  `Crouch_moves_and_slides_make_60_half_way_through`. Each animation instance (the controller's transition count)
  makes it once, on the tick its frame reaches `FrameCount / 2`.
- A door class's AI sound is made when the door starts opening **and** when it starts closing [L] (no cause in our
  `Doors.PhaseChanged`); only `sbdoor04swing` has one (Task 3).
- Melee hit noise [L] comes from the melee impact effect with an AI-volume factor by the hit's impact modifier: part
  damage ≥ 15 heavy (×2), ≥ 10 medium (×1.5), else ×1 (`AiNoiseChannel.HitWeight`, constants `MediumHitDamage = 10`,
  `HeavyHitDamage = 15`); blocked blows make it too, throw self-damage (`HitOutcome.Thrown`) does not (the throw's own
  noise is made when the throw starts, at the thrower, naming the victim). Every Melee/Character impact entry is 150, so
  the channel uses the constant (no per-material lookup).
- The gun-hit shout comes only from AIs [L]: not from the player, not from a passive AI (`ScriptedBrain.Passive`,
  `LevelWorld.AiPassive`); without a shot owner the victim is the cause.
- Gunfire needs the mode that shot: `WeaponTick` gains `int Mode = -1` (amended in Task 5). The noise sits at the
  shooter's feet + `Shape.Top` (the original raises it by the character's height); `ai2_debug_makesound` likewise.
- Level 1's floor under Konoko's start is `TR_FLR_03`, material Hard (→ Solid → Default): her run is an unimportant 80.
- The channel's pending and heard noises and its two per-fighter memories are hashed; `Recent` is not. Every check's
  numbers are unchanged (walk, duel, range lines identical to Task 4; script-check identical apart from the hashes;
  the playthrough reaches level 2 at tick 38801 in both sets as before).

**Files:**
- Create: `src/OniNextgen.Simulation/Ai/AiNoise.cs`
- Modify: `src/OniNextgen.Simulation/Level/LevelWorld.cs` (`LevelPhase.Perception`, run after the input filters and before `Combat.Think()`; `Add(Noise = …)` right after `Doors`), `src/OniNextgen.Simulation/CombatWorld.cs` (`Noise`), `src/OniNextgen.Simulation/ParticleWorld.cs` (`Noise`), `src/OniNextgen.Simulation/ParticleCollision.cs` (impact AI sounds), `src/OniNextgen.Simulation/Weapon.cs` (`WeaponTick.Mode`), `src/OniNextgen.Simulation/Sound/GameSounds.cs` (footsteps and landings), `docs/formats/ai.md` (§2.2: the crouch and door rows, as built)
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/AiNoiseTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Simulation/LevelWorldTests.cs` (phase order), `tests/OniNextgen.Formats.Tests/RealDataTests/AiNoiseRealDataTests.cs`

(`Doors.cs` and `BasicCommands.cs` are not touched: the door noise subscribes to `Doors.PhaseChanged`, and
`ai2_debug_makesound` had no stub — the data never calls it.)

**Interfaces:**
- Consumes: Task 3 `AiSoundType`, `AiSoundSpec`, `ImpactData.AiSounds`, `ImpactEffect.AiSound`, `DoorClass.AiSoundType/AiSoundRadius`; `LevelWorld` (`Add`, `Tick`, `Player`, `Combat`, `Doors`, `AiPassive`, `TakeControl`, `InputLock`), `ILevelSystem`, `LevelPhase`, `StateHasher`, `CommandRegistry`, `CommandContext` (`Has`, `Str`, `Float`, `Error`), `CombatWorld` (`Hits`, `Shots`, `Fighters`, `Particles`), `HitEvent` (`Part.Damage`, `Outcome`), `ShotEvent` (`Owner`, `Victim`), `Fighter` (`LastFire`, `Weapon`, `ThrownBy`, `Controller.Animation`, `Controller.Frame`, `Controller.Transitions`, `Controller.Shape`, `Position`, `Brain`), `ScriptedBrain.Passive`, `OnwcFiringMode.AISoundRadius`, `GameSounds` footstep path, `ParticleCollision.ImpactEffect`, `Doors.PhaseChanged`; tests: `GameSoundTests.Sources()`, `DoorTests.Door`, `WeaponClasses`, `ParticleClasses`, `CombatAnimations.Part`, `LevelWorlds`, `RecordingSystem`.
- Produces (namespace `OniNextgen.Simulation`):
  - `enum AiNoiseSource { Footstep, Landing, CrouchOrSlide, Taunt, MeleeHit, Throw, Gunfire, Impact, Shout, Door, Script }`.
  - `readonly record struct AiNoise(AiSoundType Type, Vector3 Position, float Radius, Fighter? Cause, Fighter? Victim, int Tick, AiNoiseSource Source)` (emitters pass `Tick` 0; the channel stamps it).
  - `interface IAiNoiseSink { void Noise(AiNoise noise); }`; `CombatWorld.Noise` (`IAiNoiseSink?`, forwards to `ParticleWorld.Noise`).
  - `sealed class AiNoiseChannel : ILevelSystem, IAiNoiseSink` with `const float CrouchOrSlideRadius = 60, TauntRadius = 150, MeleeHitRadius = 150, ThrowRadius = 150, ShoutRadius = 120, MediumHitWeight = 1.5f, HeavyHitWeight = 2f; const int RecentTicks = 60, MediumHitDamage = 10, HeavyHitDamage = 15`; `AiNoiseChannel(LevelWorld world)` (sets `world.Combat.Noise`, subscribes to `Doors.PhaseChanged`); `IReadOnlyList<AiNoise> Heard` (made since the previous Perception phase, in emission order; a cause or victim that left the world is replaced by null); `IReadOnlyList<AiNoise> Recent` (noises of the last 60 ticks, not hashed); `void Noise(AiNoise noise)`; `static float HitWeight(HitEvent hit)`; registers `ai2_debug_makesound [sound_type:string | ] [volume:float | ]` (`ignore`, `interest…`, `danger`, `melee`, `gunshot`; default interesting, volume 1; an unknown type is a script error).
  - `LevelPhase.Perception` (between Timer and Scripts); `LevelWorld.Noise` (`AiNoiseChannel`).
  - `WeaponTick` gains `int Mode = -1` (the firing mode that shot this tick).

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/AiNoiseTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ParticleClasses;
using A = OniNextgen.Formats.Templates.ParticleActionType;
using E = OniNextgen.Formats.Templates.ParticleEvent;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The AI-noise channel and its emitters (R-Hearing, ai.md §2.2; ruling "Perception phase").</summary>
public class AiNoiseTests
{
    private static ImpactEffect Ai(int impact, int material, AiSoundType type, float radius) =>
        new(impact, material, ImpactComponent.Impact, ImpactModifier.Any, "", Array.Empty<ImpactEffectParticle>(), new AiSoundSpec(type, radius));

    /// <summary>
    /// The real table's footstep, fall and bullet AI entries (ai.md §2.2) on Default and Carpet (texture CARPET); every
    /// footstep impact falls back to Footstep, Fall_Land to Fall.
    /// </summary>
    private static ImpactData ImpactTable() => new(
        new ImpactEffectTable(
            new[] { "Footstep", "Footstep_Walk", "Footstep_RunMain", "Footstep_RunSprint", "Fall", "Fall_Land", "Bullet" },
            new[] { "Default", "Carpet" }, new[]
            {
                Ai(1, 0, AiSoundType.Unimportant, 25), Ai(1, 1, AiSoundType.Unimportant, 20),
                Ai(2, 0, AiSoundType.Unimportant, 80), Ai(2, 1, AiSoundType.Unimportant, 40),
                Ai(3, 0, AiSoundType.Interesting, 100), Ai(3, 1, AiSoundType.Interesting, 50),
                Ai(4, 0, AiSoundType.Interesting, 150),
                Ai(6, 0, AiSoundType.Danger, 60),
            }),
        new Dictionary<string, string?>
        {
            ["Footstep"] = null, ["Footstep_Walk"] = "Footstep", ["Footstep_RunMain"] = "Footstep", ["Footstep_RunSprint"] = "Footstep",
            ["Fall"] = null, ["Fall_Land"] = "Fall", ["Bullet"] = null,
        },
        new Dictionary<string, string?> { ["Default"] = null, ["Carpet"] = "Default" },
        new Dictionary<string, string> { ["CARPET"] = "Carpet" });

    private const ParticleFlags1 Hurts = ParticleFlags1.CollideWithWalls | ParticleFlags1.CollideWithChars | ParticleFlags1.HasDamageOwner;

    /// <summary>A bullet that makes the Bullet impact on the wall it hits.</summary>
    private static readonly ParticleClassRecord Slug = New("slug").Life(10).Flags(Hurts)
        .On(E.Update, A.MoveLine)
        .On(E.HitWall, A.ImpactEffect, N("Bullet"), I(0))
        .On(E.HitWall, A.Chop)
        .Build();

    /// <summary>A bolt that deals 5 damage to the character it hits.</summary>
    private static readonly ParticleClassRecord Bolt = New("bolt5").Life(10).Flags(Hurts)
        .On(E.Update, A.MoveLine)
        .On(E.HitWall, A.Chop)
        .On(E.HitCharacter, A.DamageChar, F(5), F(0), F(0), I((int)ParticleDamageType.Normal), I(1))
        .On(E.HitCharacter, A.Chop)
        .Build();

    /// <summary>A guard of team Syndicate at (0, 0, 60) facing the player (a scripted brain).</summary>
    private static readonly CharacterPlacement Guard =
        new(2, LevelWorlds.PlayerClass, "guard", "", new Vector3(0, 0, 60), 180, CharacterFlags.None, CharacterTeam.Syndicate);

    /// <summary>
    /// The player (armed set; <c>konoko</c>'s game sounds of <see cref="GameSoundTests"/>) on a floor of
    /// <paramref name="texture"/>, the synthetic weapons' particles, the slug and the bolt, with the impact table above. Started.
    /// </summary>
    private static LevelWorld World(string main = "", string? texture = null, BoxCollisionWorld? level = null,
        IReadOnlyList<CharacterPlacement>? placements = null, params LevelDoor[] doors)
    {
        level ??= new BoxCollisionWorld().Add(new Vector3(-1000, -10, -1000), new Vector3(1000, 0, 1000), texture);
        var data = LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{main}\n}}" },
            placements: placements ?? new[] { LevelWorlds.Player() }, objects: LevelWorlds.Objects(doors: doors),
            particles: Library(ImpactTable(), WeaponClasses.Particles().Append(Slug).Append(Bolt).ToArray()),
            gameSounds: GameSoundTests.Sources(),
            setups: new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = CombatDriver.KonokoArmed });
        var world = LevelWorlds.World(data, collision: level);
        world.Start();
        return world;
    }

    /// <summary>The noises perception gets over <paramref name="ticks"/> steps (each step hands over the previous tick's).</summary>
    private static List<AiNoise> Heard(LevelWorld world, int ticks, Action? before = null)
    {
        var heard = new List<AiNoise>();
        for (int i = 0; i < ticks; i++)
        {
            before?.Invoke();
            world.Step();
            heard.AddRange(world.Noise.Heard);
        }
        return heard;
    }

    /// <summary>A 30-frame animation of <paramref name="type"/> with a footstep on frame 3.</summary>
    private static MoveAnimation Steps(string name, T type, AnimationVarient varient = AnimationVarient.None) => new()
    {
        Name = "TRAM" + name, Type = type, FromState = S.Standing, ToState = S.Standing, FrameCount = 30, Varient = varient,
        Velocities = new Vector2[30], Heights = new float[30], Footsteps = new[] { new TramFootstep(3, FootstepType.Left) },
    };

    /// <summary>A 40-frame animation of <paramref name="type"/> without sounds.</summary>
    private static MoveAnimation Plain(string name, T type) => new()
    {
        Name = "TRAM" + name, Type = type, FromState = S.Standing, ToState = S.Standing, FrameCount = 40,
        Velocities = new Vector2[40], Heights = new float[40],
    };

    private static IEnumerable<(AiSoundType, float)> Kinds(IEnumerable<AiNoise> noises) => noises.Select(n => (n.Type, n.Radius));

    [Fact]
    public void Walking_running_and_sprinting_footsteps_make_25_80_100_on_default_floor()
    {
        foreach (var (anim, type, radius) in new[]
        {
            (Steps("walk_test", T.Walk), AiSoundType.Unimportant, 25f),
            (Steps("run_test", T.Run), AiSoundType.Unimportant, 80f),
            (Steps("sprint_test", T.Run, AnimationVarient.Sprint), AiSoundType.Interesting, 100f),
        })
        {
            var world = World();
            var konoko = world.Player!;
            konoko.Controller.PlayScripted(anim, 30, 0);
            var noise = Assert.Single(Heard(world, 10));
            Assert.Equal((type, radius, AiNoiseSource.Footstep), (noise.Type, noise.Radius, noise.Source));
            Assert.Same(konoko, noise.Cause);
            Assert.Null(noise.Victim);
            Assert.Equal(konoko.Position, noise.Position);
        }
    }

    [Fact]
    public void Carpet_footsteps_are_quieter()
    {
        var expected = new[] { (AiSoundType.Unimportant, 20f), (AiSoundType.Unimportant, 40f), (AiSoundType.Interesting, 50f) };
        var anims = new[] { Steps("walk_test", T.Walk), Steps("run_test", T.Run), Steps("sprint_test", T.Run, AnimationVarient.Sprint) };
        for (int i = 0; i < anims.Length; i++)
        {
            var world = World(texture: "CARPET");
            world.Player!.Controller.PlayScripted(anims[i], 30, 0);
            Assert.Equal(new[] { expected[i] }, Kinds(Heard(world, 10)));
        }
    }

    [Fact]
    public void A_landing_makes_its_fall_impacts_noise()
    {
        var world = World();
        world.Player!.Controller.PlayScripted(Steps("land_test", T.Land), 30, 0);
        var noise = Assert.Single(Heard(world, 10));
        Assert.Equal((AiSoundType.Interesting, 150f, AiNoiseSource.Landing), (noise.Type, noise.Radius, noise.Source));
    }

    [Fact]
    public void Crouch_moves_and_slides_make_60_half_way_through()
    {
        foreach (var type in new[] { T.CrouchForward, T.CrouchBack, T.CrouchLeft, T.CrouchRight, T.Slide })
        {
            var world = World();
            var konoko = world.Player!;
            konoko.Controller.PlayScripted(Plain("roll_test", type), -1, 0);
            int? halfway = null;
            var heard = new List<AiNoise>();
            for (int i = 0; i < 45; i++)
            {
                world.Step();
                heard.AddRange(world.Noise.Heard);
                if (halfway is null && konoko.Controller.Frame >= 20) halfway = world.Tick - 1;
            }
            var noise = Assert.Single(heard);
            Assert.Equal((AiSoundType.Unimportant, 60f, AiNoiseSource.CrouchOrSlide), (noise.Type, noise.Radius, noise.Source));
            Assert.Equal(halfway, noise.Tick);   // once, on the tick the animation reaches frame 20 of 40
            Assert.Same(konoko, noise.Cause);
        }
    }

    [Fact]
    public void Taunt_makes_150_interesting_half_way_through()
    {
        var world = World();
        world.Player!.Controller.PlayScripted(Plain("taunt_test", T.Taunt), -1, 0);
        var noise = Assert.Single(Heard(world, 45));
        Assert.Equal((AiSoundType.Interesting, 150f, AiNoiseSource.Taunt), (noise.Type, noise.Radius, noise.Source));
    }

    [Fact]
    public void A_heavy_melee_hit_makes_300_naming_attacker_and_victim()
    {
        HitEvent Hit(int damage) => new(0, null!, null!, Plain("blow", T.Punch), CombatAnimations.Part(1, 2, damage, T.HitHead), 1,
            HitOutcome.Hit, damage, null);
        Assert.Equal(new[] { 1f, 1f, 1.5f, 1.5f, 2f, 2f },
            new[] { 4, 9, 10, 14, 15, 20 }.Select(d => AiNoiseChannel.HitWeight(Hit(d))));

        // KONCOMcomb_p_p_k: one part of 20 damage, a heavy hit.
        var world = World("chr_animate 0 KONCOMcomb_p_p_k");
        var konoko = world.Player!;
        var victim = world.Combat.Spawn(CombatDriver.Konoko, new Vector3(0, 0, 12), MathF.PI,
            new DelegateBrain((_, _) => CombatIntent.None), team: Teams.Syndicate);
        var noise = Assert.Single(Heard(world, 40), n => n.Source == AiNoiseSource.MeleeHit);
        Assert.Equal((AiSoundType.Melee, 300f), (noise.Type, noise.Radius));
        Assert.Same(konoko, noise.Cause);
        Assert.Same(victim, noise.Victim);
    }

    [Fact]
    public void A_throw_makes_150_melee()
    {
        var world = World();
        var konoko = world.Player!;
        var victim = world.Combat.Spawn(CombatDriver.Konoko, new Vector3(0, 0, 10), MathF.PI,
            new DelegateBrain((_, _) => CombatIntent.None), team: Teams.Syndicate);
        Heard(world, 2);
        world.PlayerBrain.Input = new PlayerInput(1, 0, 0, Punch: true);   // forward + punch next to her: the forward throw
        var heard = Heard(world, 1);
        world.PlayerBrain.Input = new PlayerInput(0, 0, 0);
        heard.AddRange(Heard(world, 60));
        var noise = Assert.Single(heard, n => n.Source == AiNoiseSource.Throw);
        Assert.Equal((AiSoundType.Melee, 150f), (noise.Type, noise.Radius));
        Assert.Same(konoko, noise.Cause);
        Assert.Same(victim, noise.Victim);
        Assert.DoesNotContain(heard, n => n.Source == AiNoiseSource.MeleeHit);   // the throw's damage makes no second noise
    }

    [Fact]
    public void Firing_w1_makes_one_300_gunshot_per_tick_with_shots()
    {
        var world = World();
        var konoko = world.Player!;
        var pistol = new Weapon(WeaponClasses.Pistol(), 10);
        konoko.Arm(pistol);
        var heard = Heard(world, 40, () => world.PlayerBrain.Input = new PlayerInput(0, 0, 0, Fire: true));
        var shots = heard.Where(n => n.Source == AiNoiseSource.Gunfire).ToList();
        Assert.True(pistol.ShotsFired >= 3, $"{pistol.ShotsFired} shots");
        Assert.Equal(pistol.ShotsFired, shots.Count);
        Assert.Equal(shots.Count, shots.Select(n => n.Tick).Distinct().Count());
        Assert.All(shots, n =>
        {
            Assert.Equal((AiSoundType.Gunshot, 300f), (n.Type, n.Radius));
            Assert.Same(konoko, n.Cause);
            Assert.Equal(konoko.Position.Y + konoko.Controller.Shape.Top, n.Position.Y, 3);
        });
    }

    [Fact]
    public void A_bullet_impact_makes_its_entry_noise()
    {
        var level = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 50), new Vector3(50, 40, 52));
        var world = World(level: level);
        var konoko = world.Player!;
        world.Combat.Spawn("slug", new Vector3(0, 10, 30), velocity: new Vector3(0, 0, 8), owner: konoko);
        var noise = Assert.Single(Heard(world, 10));
        Assert.Equal((AiSoundType.Danger, 60f, AiNoiseSource.Impact), (noise.Type, noise.Radius, noise.Source));
        Assert.Same(konoko, noise.Cause);
        Assert.Equal(50, noise.Position.Z, 1);
    }

    [Fact]
    public void A_shot_victim_shouts_120_naming_the_shooter()
    {
        var world = World(placements: new[] { LevelWorlds.Player(), Guard });
        var konoko = world.Player!;
        var guard = world.Combat.Fighters.Single(f => world.NameOf(f) == "guard");
        world.Combat.Spawn("bolt5", guard.Position + new Vector3(0, 10, -15), velocity: new Vector3(0, 0, 10), owner: konoko);
        var shout = Assert.Single(Heard(world, 6), n => n.Source == AiNoiseSource.Shout);
        Assert.Equal((AiSoundType.Gunshot, 120f), (shout.Type, shout.Radius));
        Assert.Same(konoko, shout.Cause);
        Assert.Same(guard, shout.Victim);
        Assert.True(guard.Health < guard.Setup.Stats.Health);

        // The player does not shout.
        world.Combat.Spawn("bolt5", konoko.Position + new Vector3(0, 10, 15), velocity: new Vector3(0, 0, -10), owner: guard);
        int health = konoko.Health;
        Assert.DoesNotContain(Heard(world, 6), n => n.Source == AiNoiseSource.Shout);
        Assert.True(konoko.Health < health);
    }

    [Fact]
    public void A_door_class_with_an_ai_sound_makes_it_when_it_opens_and_closes()
    {
        var door = DoorTests.Door(1);
        door = door with { Class = door.Class! with { AiSoundType = AiSoundType.Interesting, AiSoundRadius = 100 } };
        var world = World("door_open 1", doors: door);
        var heard = Heard(world, 300);
        Assert.Equal(new[] { 0, 229 }, heard.Select(n => n.Tick));   // opened in main; closed when the hold is over
        Assert.All(heard, n =>
        {
            Assert.Equal((AiSoundType.Interesting, 100f, AiNoiseSource.Door), (n.Type, n.Radius, n.Source));
            Assert.Equal(door.Object.Position, n.Position);
            Assert.Null(n.Cause);
        });
        Assert.Empty(Heard(World("door_open 1", doors: DoorTests.Door(1)), 300));   // the usual classes make none
    }

    [Fact]
    public void Ai2_debug_makesound_makes_a_noise_at_the_player()
    {
        var world = World("ai2_debug_makesound gunshot 300\nai2_debug_makesound\nai2_debug_makesound ignore 50\nai2_debug_makesound loud");
        var konoko = world.Player!;
        var heard = Heard(world, 1);
        Assert.Equal(new[] { (AiSoundType.Gunshot, 300f), (AiSoundType.Interesting, 1f), (AiSoundType.Unimportant, 50f) }, Kinds(heard));
        Assert.All(heard, n =>
        {
            Assert.Equal(AiNoiseSource.Script, n.Source);
            Assert.Same(konoko, n.Cause);
            Assert.Equal(konoko.Position + new Vector3(0, konoko.Controller.Shape.Top, 0), n.Position);
        });
        Assert.Equal(1, world.Log.Errors);   // unknown sound type 'loud'
    }

    [Fact]
    public void Noises_of_tick_T_are_heard_in_the_perception_phase_of_T_plus_1()
    {
        var world = World("sleep 5\nai2_debug_makesound gunshot 300");
        var log = new List<(int Tick, int Count)>();
        world.Add(new PhaseProbe(phase =>
        {
            if (phase == LevelPhase.Perception && world.Noise.Heard.Count > 0) log.Add((world.Tick, world.Noise.Heard.Count));
        }));
        Heard(world, 10);
        Assert.Equal(new[] { (6, 1) }, log);
        world = World("sleep 5\nai2_debug_makesound gunshot 300");
        Assert.Equal(5, Assert.Single(Heard(world, 10)).Tick);
    }

    [Fact]
    public void Noises_are_kept_in_emission_order_and_a_departed_cause_is_kept_by_position()
    {
        var world = World();
        var idle = new DelegateBrain((_, _) => CombatIntent.None);
        var a = world.Combat.Spawn(CombatDriver.Konoko, new Vector3(50, 0, 0), 0, idle, team: Teams.Syndicate);
        var b = world.Combat.Spawn(CombatDriver.Konoko, new Vector3(-50, 0, 0), 0, idle, team: Teams.Syndicate);
        var noises = new[]
        {
            new AiNoise(AiSoundType.Melee, new Vector3(1, 2, 3), 150, a, b, 0, AiNoiseSource.MeleeHit),
            new AiNoise(AiSoundType.Gunshot, new Vector3(4, 5, 6), 300, b, null, 0, AiNoiseSource.Gunfire),
            new AiNoise(AiSoundType.Unimportant, new Vector3(7, 8, 9), 25, a, null, 0, AiNoiseSource.Footstep),
        };
        world.Step();
        foreach (var n in noises) world.Noise.Noise(n);
        world.Combat.Remove(a);   // a leaves the world before the noises are heard
        world.Step();
        Assert.Equal(new[]
        {
            noises[0] with { Cause = null, Tick = 1 }, noises[1] with { Tick = 1 }, noises[2] with { Cause = null, Tick = 1 },
        }, world.Noise.Heard);
        world.Step();
        Assert.Empty(world.Noise.Heard);
    }

    [Fact]
    public void Recent_keeps_60_ticks_and_is_not_hashed()
    {
        var quiet = World();
        var noisy = World();
        noisy.Noise.Noise(new AiNoise(AiSoundType.Danger, Vector3.Zero, 80, null, null, 0, AiNoiseSource.Impact));
        Assert.Single(noisy.Noise.Recent);
        for (int i = 0; i < 60; i++)
        {
            quiet.Step();
            noisy.Step();
        }
        Assert.Single(noisy.Noise.Recent);
        Assert.Empty(noisy.Noise.Heard);
        Assert.Equal(quiet.StateHash(), noisy.StateHash());   // only Recent differs
        noisy.Step();
        Assert.Empty(noisy.Noise.Recent);
    }

    [Fact]
    public void Channel_state_is_in_the_hash()
    {
        var quiet = World();
        var noisy = World();
        Assert.Equal(quiet.StateHash(), noisy.StateHash());
        noisy.Noise.Noise(new AiNoise(AiSoundType.Danger, Vector3.Zero, 80, null, null, 0, AiNoiseSource.Impact));
        Assert.NotEqual(quiet.StateHash(), noisy.StateHash());   // pending
        quiet.Step();
        noisy.Step();
        Assert.NotEqual(quiet.StateHash(), noisy.StateHash());   // heard
        quiet.Step();
        noisy.Step();
        Assert.Equal(quiet.StateHash(), noisy.StateHash());
    }

    /// <summary>A level system that calls back in every phase.</summary>
    private sealed class PhaseProbe(Action<LevelPhase> step) : ILevelSystem
    {
        public void Register(CommandRegistry commands) { }
        public void Step(LevelPhase phase) => step(phase);
        public void Hash(StateHasher hasher) { }
    }
}
```

In `tests/OniNextgen.Formats.Tests/Simulation/LevelWorldTests.cs`, replace:
```csharp
        { "Timer", "Scripts", "Doors", "Volumes", "CharacterEvents", "Objects", "Camera", "Presentation" };
```
with:
```csharp
        { "Timer", "Perception", "Scripts", "Doors", "Volumes", "CharacterEvents", "Objects", "Camera", "Presentation" };
```

In `tests/OniNextgen.Formats.Tests/Simulation/LevelWorldTests.cs`, replace:
```csharp
        var expected = new List<string> { "note main", "Timer", "think" };
        expected.AddRange(Phases.Skip(1));
        expected.AddRange(new[] { "Timer", "think", "note woke" });
        expected.AddRange(Phases.Skip(1));
        // Two fighters think each tick (the player and the logger); only the logger writes.
```
with:
```csharp
        var expected = new List<string> { "note main", "Timer", "Perception", "think" };
        expected.AddRange(Phases.Skip(2));
        expected.AddRange(new[] { "Timer", "Perception", "think", "note woke" });
        expected.AddRange(Phases.Skip(2));
        // Two fighters think each tick (the player and the logger); only the logger writes.
```

In `tests/OniNextgen.Formats.Tests/Simulation/LevelWorldTests.cs`, insert before the `[Fact]` attribute of `Main_runs_before_tick_0_at_game_time_0_and_the_player_stands_at_the_start`:
```csharp
    [Fact]
    public void Perception_runs_after_input_and_before_the_brains_think()
    {
        var log = new List<string>();
        var world = LevelWorlds.Box();
        world.Add(new RecordingSystem(log));
        world.Add(new PerceptionProbe(world, log));
        world.Start();
        world.Combat.Spawn(CombatDriver.Konoko, new Vector3(100, 0, 0), 0,
            new DelegateBrain((_, _) => { log.Add("think"); return CombatIntent.None; }));
        // ai2_takecontrol, the last input filter, has dropped her input when the AIs perceive; a noise made between
        // ticks is handed over to them first.
        world.TakeControl = true;
        world.PlayerBrain.Input = new PlayerInput(1, 0, 0.5f);
        world.Noise.Noise(new AiNoise(AiSoundType.Gunshot, Vector3.Zero, 300, null, null, 0, AiNoiseSource.Script));
        world.Step();
        Assert.Equal(new[] { "Timer", "Perception", "input 0 heard 1", "think" }, log.Take(4));
        Assert.Equal(Phases.Skip(2), log.Skip(4));
    }

```

In `tests/OniNextgen.Formats.Tests/Simulation/LevelWorldTests.cs`, replace:
```csharp
        var expected = Phases.Take(4).Concat(new[] { "note hurt", "note dummy", "note died", "note dummy" }).Concat(Phases.Skip(4));
```
with:
```csharp
        var expected = Phases.Take(5).Concat(new[] { "note hurt", "note dummy", "note died", "note dummy" }).Concat(Phases.Skip(5));
```

In `tests/OniNextgen.Formats.Tests/Simulation/LevelWorldTests.cs`, replace:
```csharp
        Assert.Equal(new[] { "note a", "note b" }.Concat(Phases).Concat(new[] { "Timer", "note c" }).Concat(Phases.Skip(1)), log);
```
with:
```csharp
        Assert.Equal(new[] { "note a", "note b" }.Concat(Phases).Concat(new[] { "Timer", "Perception", "note c" }).Concat(Phases.Skip(2)), log);
```

In the same file, insert before the line `    private sealed class OtherSystem : ILevelSystem`:
```csharp
    /// <summary>Logs the player's input and the noises handed over, in the Perception phase.</summary>
    private sealed class PerceptionProbe(LevelWorld world, List<string> log) : ILevelSystem
    {
        public void Register(CommandRegistry commands) { }

        public void Step(LevelPhase phase)
        {
            if (phase == LevelPhase.Perception) log.Add($"input {world.PlayerBrain.Input.Forward} heard {world.Noise.Heard.Count}");
        }

        public void Hash(StateHasher hasher) { }
    }

```

In `tests/OniNextgen.Formats.Tests/RealDataTests/AiNoiseRealDataTests.cs`, replace:
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
```
with:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
```

In the same file, insert before the class's closing brace (after `Sbdoor04swing_makes_an_interesting_100_noise_and_no_other_door_class_makes_one`):
```csharp

    /// <summary>
    /// Konoko runs (KONOKOrun_lt's footsteps) on the level 1 floor texture under her start (TR_FLR_03, material Hard):
    /// her class's run impact on it, through the real table's material chain, is an unimportant 80 (ai.md §2.2), heard as hers.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Konoko_running_on_level_1_floor_makes_80()
    {
        foreach (var (set, data, impacts) in Sets())
        {
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data), new LevelDataOptions(Scripts: false));
            var start = level.Placements.Single(p => p.IsPlayer);
            string texture = FloorTexture(level.Level.ShotCollision, OniSpace.ToEngine(start.Position))!;
            Assert.Equal(("TR_FLR_03", "Hard"), (texture, impacts.MaterialOf(texture)));   // Hard → Solid → Default
            var floor = new BoxCollisionWorld().Add(new Vector3(-500, -10, -500), new Vector3(500, 0, 500), texture);
            var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { Scripts = false, PlayerStart = (Vector3.Zero, 0) });
            world.Start();
            var konoko = world.Player!;
            var run = konoko.Moves.Find("KONOKOrun_lt")!;
            Assert.NotEmpty(run.Footsteps);
            konoko.Controller.PlayScripted(run, run.FrameCount, 0);
            var heard = new List<AiNoise>();
            for (int i = 0; i < run.FrameCount + 2; i++)
            {
                world.Step();
                heard.AddRange(world.Noise.Heard);
            }
            Assert.Equal(run.Footsteps.Count, heard.Count);
            Assert.All(heard, n =>
            {
                Assert.Equal((AiSoundType.Unimportant, 80f, AiNoiseSource.Footstep), (n.Type, n.Radius, n.Source));
                Assert.Same(konoko, n.Cause);
            });
        }
    }

    /// <summary>The texture of the highest shot triangle under <paramref name="feet"/> (engine metres), searching from 0.5 m above.</summary>
    private static string? FloorTexture(ShotCollision shots, Vector3 feet)
    {
        (float Y, string? Texture)? best = null;
        for (int i = 0; i < shots.Faces.Length; i += 3)
        {
            var (a, b, c) = (shots.Faces[i], shots.Faces[i + 1], shots.Faces[i + 2]);
            float d = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
            if (MathF.Abs(d) < 1e-9f) continue;
            float u = ((b.Z - c.Z) * (feet.X - c.X) + (c.X - b.X) * (feet.Z - c.Z)) / d;
            float v = ((c.Z - a.Z) * (feet.X - c.X) + (a.X - c.X) * (feet.Z - c.Z)) / d;
            if (u < 0 || v < 0 || u + v > 1) continue;
            float y = u * a.Y + v * b.Y + (1 - u - v) * c.Y;
            if (y > feet.Y + 0.5f || best is { } top && top.Y >= y) continue;
            best = (y, shots.FaceTextures[i / 3]);
        }
        return best?.Texture;
    }
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~AiNoiseTests|FullyQualifiedName~LevelWorldTests"`
Expected: FAIL: the test project does not compile (`The type or namespace name 'AiNoise' could not be found`,
`'AiNoiseChannel'`, `'AiNoiseSource'`, `'LevelWorld' does not contain a definition for 'Noise'`, `'LevelPhase' does not
contain a definition for 'Perception'`).

- [ ] **Step 3: The channel**

Create `src/OniNextgen.Simulation/Ai/AiNoise.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Simulation;

/// <summary>What made an AI noise (R-Hearing, ai.md §2.2).</summary>
public enum AiNoiseSource { Footstep, Landing, CrouchOrSlide, Taunt, MeleeHit, Throw, Gunfire, Impact, Shout, Door, Script }

/// <summary>
/// A noise the AIs may hear (R-Hearing): its type, where it was made, its radius (the distance at which a hearer of
/// acuity 1 hears it; ai.md §2.2), the character that caused it and a second character it concerns (the victim of a
/// hit, a throw or a shot; null: none), the tick it was made in and what made it. Hearing places the contact at the
/// cause when there is one (ruling "Interim hearing").
/// </summary>
public readonly record struct AiNoise(AiSoundType Type, Vector3 Position, float Radius, Fighter? Cause, Fighter? Victim, int Tick,
    AiNoiseSource Source);

/// <summary>Where AI noises go (the level's <see cref="AiNoiseChannel"/>); the sink stamps the tick.</summary>
public interface IAiNoiseSink
{
    void Noise(AiNoise noise);
}

/// <summary>
/// The AI-noise channel (R-Hearing; ruling "Perception phase"): a level system, separate from audio, that collects every
/// AI noise of a tick in the order it was made and hands them to perception in the next tick's Perception phase
/// (<see cref="Heard"/>). Emitters [L]:
/// <list type="bullet">
/// <item>footsteps and landings: the impact-effect AI entries of the footstep's impact on the floor's material
/// (<see cref="GameSounds"/>, <c>ImpactData.AiSounds</c>);</item>
/// <item>particle impacts: their impact entry's AI sound, the particle's damage owner as the cause (<see cref="ParticleWorld.Noise"/>);</item>
/// <item>a door class with an AI sound (only <c>sbdoor04swing</c>: interesting 100) when the door starts opening or closing;</item>
/// <item><c>ai2_debug_makesound [type] [volume]</c> at the player's head height (default interesting, 1);</item>
/// <item>in the CharacterEvents phase, per fighter in fighter order: its gunfire (once per tick with a shot: the
/// firing mode's AI sound radius, gunshot, from its head height), a throw of it (melee 150 at the thrower, the thrower as
/// cause), and its roll, slide or taunt half-way through the animation (unimportant 60 / interesting 150, once per
/// animation); then the tick's melee hits and blocks (melee, 150 × <see cref="HitWeight"/>, at the victim, attacker as
/// cause); then for every shot that hurt a non-passive AI its shout (gunshot 120 at the victim, the shooter as cause
/// and the victim as the second character; the victim itself as cause when the shot has no owner).</item>
/// </list>
/// A noise whose cause or victim has left the world before the Perception phase keeps its position and loses the
/// character. <see cref="Recent"/> keeps the last <see cref="RecentTicks"/> ticks of noises for the debug overlay
/// (presentation only, not hashed).
/// </summary>
public sealed class AiNoiseChannel : ILevelSystem, IAiNoiseSink
{
    public const float CrouchOrSlideRadius = 60, TauntRadius = 150, MeleeHitRadius = 150, ThrowRadius = 150, ShoutRadius = 120,
        MediumHitWeight = 1.5f, HeavyHitWeight = 2f;

    /// <summary>How long <see cref="Recent"/> keeps a noise, in ticks.</summary>
    public const int RecentTicks = 60;

    /// <summary>A part's damage from which a melee hit is medium, and heavy (the impact modifier's split [L]).</summary>
    public const int MediumHitDamage = 10, HeavyHitDamage = 15;

    private readonly LevelWorld _world;
    private readonly List<AiNoise> _pending = new(), _heard = new(), _recent = new();
    // The animation (by the controller's transition count) whose half-way noise was made, and who threw each victim.
    private readonly Dictionary<Fighter, int> _halfway = new();
    private readonly Dictionary<Fighter, Fighter> _thrown = new();

    public AiNoiseChannel(LevelWorld world)
    {
        _world = world;
        world.Combat.Noise = this;
        world.Doors.PhaseChanged += (door, phase) =>
        {
            if (phase is not (DoorPhase.Opening or DoorPhase.Closing) || door.Door.Class is not { AiSoundType: { } type } c) return;
            Noise(new AiNoise(type, door.Door.Object.Position, c.AiSoundRadius, null, null, 0, AiNoiseSource.Door));
        };
    }

    /// <summary>The noises made since the previous Perception phase, in the order they were made (perception reads them).</summary>
    public IReadOnlyList<AiNoise> Heard => _heard;

    /// <summary>The noises of the last <see cref="RecentTicks"/> ticks (the debug overlay's rings; not hashed).</summary>
    public IReadOnlyList<AiNoise> Recent => _recent;

    /// <summary>Takes a noise for the next Perception phase, stamped with the current tick.</summary>
    public void Noise(AiNoise noise)
    {
        noise = noise with { Tick = _world.Tick };
        _pending.Add(noise);
        _recent.Add(noise);
    }

    /// <summary>A melee hit's loudness [L]: 1, or 1.5 from <see cref="MediumHitDamage"/>, or 2 from <see cref="HeavyHitDamage"/> (the part's damage).</summary>
    public static float HitWeight(HitEvent hit) =>
        hit.Part.Damage >= HeavyHitDamage ? HeavyHitWeight : hit.Part.Damage >= MediumHitDamage ? MediumHitWeight : 1;

    public void Register(CommandRegistry commands)
    {
        commands.Register("ai2_debug_makesound", "[sound_type:string | ] [volume:float | ]", MakeSound);
    }

    public void Step(LevelPhase phase)
    {
        if (phase == LevelPhase.Perception) Deliver();
        else if (phase == LevelPhase.CharacterEvents) Emit();
    }

    public void Hash(StateHasher hasher)
    {
        hasher.Add(_pending.Count);
        foreach (var n in _pending) Hash(hasher, n);
        hasher.Add(_heard.Count);
        foreach (var n in _heard) Hash(hasher, n);
        foreach (var (f, transitions) in _halfway.OrderBy(p => p.Key.Id))
        {
            hasher.Add(f.Id);
            hasher.Add(transitions);
        }
        foreach (var (victim, thrower) in _thrown.OrderBy(p => p.Key.Id))
        {
            hasher.Add(victim.Id);
            hasher.Add(thrower.Id);
        }
    }

    private static void Hash(StateHasher hasher, AiNoise n)
    {
        hasher.Add((int)n.Type);
        hasher.Add(n.Position);
        hasher.Add(n.Radius);
        hasher.Add(n.Cause?.Id ?? 0);
        hasher.Add(n.Victim?.Id ?? 0);
        hasher.Add(n.Tick);
        hasher.Add((int)n.Source);
    }

    /// <summary>The Perception phase: the noises made since the last one become <see cref="Heard"/>; departed characters are dropped.</summary>
    private void Deliver()
    {
        var fighters = _world.Combat.Fighters;
        _heard.Clear();
        foreach (var n in _pending)
            _heard.Add(n with
            {
                Cause = n.Cause is { } c && fighters.Contains(c) ? c : null,
                Victim = n.Victim is { } v && fighters.Contains(v) ? v : null,
            });
        _pending.Clear();
        int now = _world.Tick;
        _recent.RemoveAll(n => now - n.Tick >= RecentTicks);
    }

    /// <summary>The CharacterEvents phase: the tick's gunfire, throws, half-way noises, melee hits and gun-hit shouts.</summary>
    private void Emit()
    {
        var combat = _world.Combat;
        foreach (var f in combat.Fighters)
        {
            Gunfire(f);
            Throw(f);
            Halfway(f);
        }
        foreach (var gone in _halfway.Keys.Where(f => !combat.Fighters.Contains(f)).ToList()) _halfway.Remove(gone);
        foreach (var gone in _thrown.Keys.Where(f => !combat.Fighters.Contains(f)).ToList()) _thrown.Remove(gone);
        foreach (var hit in combat.Hits)
        {
            if (hit.Outcome == HitOutcome.Thrown) continue;   // a throw's damage: the throw already made its noise
            Noise(new AiNoise(AiSoundType.Melee, hit.Victim.Position, MeleeHitRadius * HitWeight(hit), hit.Attacker, hit.Victim, 0,
                AiNoiseSource.MeleeHit));
        }
        foreach (var shot in combat.Shots)
        {
            // [L]: an AI hurt by gunfire warns its friends; the player and passive AIs do not shout.
            if (shot.Victim == _world.Player || shot.Victim.Brain is not ScriptedBrain { Passive: false } || _world.AiPassive) continue;
            Noise(new AiNoise(AiSoundType.Gunshot, shot.Victim.Position, ShoutRadius, shot.Owner ?? shot.Victim,
                shot.Owner is null ? null : shot.Victim, 0, AiNoiseSource.Shout));
        }
    }

    /// <summary>A shot this tick: the firing mode's AI sound radius, from the shooter's head height [L].</summary>
    private void Gunfire(Fighter f)
    {
        if (f.LastFire.Shots <= 0 || f.Weapon is not { } weapon) return;
        var modes = weapon.Class.Data.FiringModes;
        int mode = f.LastFire.Mode;
        if ((uint)mode >= (uint)modes.Count || modes[mode].AISoundRadius <= 0) return;
        Noise(new AiNoise(AiSoundType.Gunshot, Head(f), modes[mode].AISoundRadius, f, null, 0, AiNoiseSource.Gunfire));
    }

    /// <summary>A throw starts: a melee noise at the thrower [L].</summary>
    private void Throw(Fighter victim)
    {
        if (victim.ThrownBy is not { } thrower)
        {
            _thrown.Remove(victim);
            return;
        }
        if (_thrown.TryGetValue(victim, out var known) && known == thrower) return;
        _thrown[victim] = thrower;
        Noise(new AiNoise(AiSoundType.Melee, thrower.Position, ThrowRadius, thrower, victim, 0, AiNoiseSource.Throw));
    }

    /// <summary>A roll, slide or taunt reaching half its frames makes its noise once [L].</summary>
    private void Halfway(Fighter f)
    {
        var c = f.Controller;
        if (!f.Alive || HalfwayNoise(c.Animation.Type) is not var (type, radius, source)) return;
        if (c.Frame < c.Animation.FrameCount / 2 || _halfway.TryGetValue(f, out int done) && done == c.Transitions) return;
        _halfway[f] = c.Transitions;
        Noise(new AiNoise(type, f.Position, radius, f, null, 0, source));
    }

    /// <summary>The animation types that make a noise half-way through [L]: the crouch moves (rolls, Konoko's run slide) and slides, and taunts.</summary>
    private static (AiSoundType Type, float Radius, AiNoiseSource Source)? HalfwayNoise(T type) => type switch
    {
        T.CrouchForward or T.CrouchBack or T.CrouchLeft or T.CrouchRight or T.Slide =>
            (AiSoundType.Unimportant, CrouchOrSlideRadius, AiNoiseSource.CrouchOrSlide),
        T.Taunt => (AiSoundType.Interesting, TauntRadius, AiNoiseSource.Taunt),
        _ => null,
    };

    /// <summary>The character's head height: the feet raised by the collision shape's top.</summary>
    private static Vector3 Head(Fighter f) => f.Position + new Vector3(0, f.Controller.Shape.Top, 0);

    /// <summary>
    /// <c>ai2_debug_makesound [type] [volume]</c> [L]: the player makes a noise at her head height; the type is
    /// <c>ignore</c> (unimportant), <c>interest…</c>, <c>danger</c>, <c>melee</c> or <c>gunshot</c> (default interesting),
    /// the volume its radius (default 1).
    /// </summary>
    private CommandResult MakeSound(CommandContext c)
    {
        var type = AiSoundType.Interesting;
        if (c.Has(0))
        {
            string name = c.Str(0);
            AiSoundType? parsed = name == "ignore" ? AiSoundType.Unimportant
                : name.StartsWith("interest", StringComparison.Ordinal) ? AiSoundType.Interesting
                : name == "danger" ? AiSoundType.Danger
                : name == "melee" ? AiSoundType.Melee
                : name == "gunshot" ? AiSoundType.Gunshot
                : null;
            if (parsed is not { } t)
            {
                c.Error($"unknown sound type '{name}'");
                return CommandResult.Done();
            }
            type = t;
        }
        float volume = c.Has(1) ? c.Float(1) : 1;
        if (_world.Player is { } player)
            Noise(new AiNoise(type, Head(player), volume, player, null, 0, AiNoiseSource.Script));
        return CommandResult.Done();
    }
}
```

- [ ] **Step 4: The Perception phase and the emitters' hooks**

In `src/OniNextgen.Simulation/Level/LevelWorld.cs`, replace:
```csharp
public enum LevelPhase { Timer, Scripts, Doors, Volumes, CharacterEvents, Objects, Camera, Presentation }
```
with:
```csharp
public enum LevelPhase { Timer, Perception, Scripts, Doors, Volumes, CharacterEvents, Objects, Camera, Presentation }
```

In `src/OniNextgen.Simulation/Level/LevelWorld.cs`, replace:
```csharp
/// 60 Hz tick: nothing while a modal screen is open → Timer → input (the host sets <see cref="PlayerBrain"/>'s input
/// before the step) → the brains think → the script scheduler at game time <see cref="Tick"/>, then the Scripts phase
```
with:
```csharp
/// 60 Hz tick: nothing while a modal screen is open → Timer → input (the host sets <see cref="PlayerBrain"/>'s input
/// before the step) → Perception (the AIs perceive the world as the last tick left it; ruling "Perception phase") → the
/// brains think → the script scheduler at game time <see cref="Tick"/>, then the Scripts phase
```

In `src/OniNextgen.Simulation/Level/LevelWorld.cs`, replace:
```csharp
        Add(Doors = new Doors(this, unlockAll: !options.Scripts || data.Scripts is null));
```
with:
```csharp
        Add(Doors = new Doors(this, unlockAll: !options.Scripts || data.Scripts is null));
        // R-Hearing: before the AI systems, so the Perception phase hands them this tick's noises first.
        Add(Noise = new AiNoiseChannel(this));
```

In `src/OniNextgen.Simulation/Level/LevelWorld.cs`, replace:
```csharp
    /// <summary>The doors (R-DoorTiming; ruling "--no-scripts": without scripts every door starts unlocked).</summary>
    public Doors Doors { get; }
```
with:
```csharp
    /// <summary>The doors (R-DoorTiming; ruling "--no-scripts": without scripts every door starts unlocked).</summary>
    public Doors Doors { get; }

    /// <summary>The AI noises (R-Hearing): made during a tick, heard in the next tick's Perception phase.</summary>
    public AiNoiseChannel Noise { get; }
```

In `src/OniNextgen.Simulation/Level/LevelWorld.cs`, replace:
```csharp
        if (TakeControl) PlayerBrain.Input = new PlayerInput(0, 0, PlayerBrain.Input.CameraYaw);
        Combat.Think();
```
with:
```csharp
        if (TakeControl) PlayerBrain.Input = new PlayerInput(0, 0, PlayerBrain.Input.CameraYaw);
        Run(LevelPhase.Perception);
        Combat.Think();
```

In `src/OniNextgen.Simulation/CombatWorld.cs`, replace:
```csharp
    public ISoundSink? Sounds
    {
        get => Particles.Sounds;
        set => Particles.Sounds = value;
    }
```
with:
```csharp
    public ISoundSink? Sounds
    {
        get => Particles.Sounds;
        set => Particles.Sounds = value;
    }

    /// <summary>Where the fight's AI noises go (the particles' impact AI sounds; R-Hearing); null: the AIs hear nothing of it.</summary>
    public IAiNoiseSink? Noise
    {
        get => Particles.Noise;
        set => Particles.Noise = value;
    }
```

In `src/OniNextgen.Simulation/ParticleWorld.cs`, replace:
```csharp
    public ISoundSink? Sounds { get; set; }
```
with:
```csharp
    public ISoundSink? Sounds { get; set; }

    /// <summary>Where the impact effects' AI noises go (the level's AI-noise channel, R-Hearing); null: none are made.</summary>
    public IAiNoiseSink? Noise { get; set; }
```

In `src/OniNextgen.Simulation/ParticleCollision.cs`, replace:
```csharp
        if (w.Sounds is { } sink)
            foreach (var sound in w.Library.Impacts.Sounds(impact, material, modifier)) sink.Cue(SoundCue.Impulse(sound, point));
```
with:
```csharp
        if (w.Sounds is { } sink)
            foreach (var sound in w.Library.Impacts.Sounds(impact, material, modifier)) sink.Cue(SoundCue.Impulse(sound, point));
        // R-Hearing [L]: the entry's AI noise at the impact, the particle's damage owner as its cause.
        if (w.Noise is { } ears)
            foreach (var noise in w.Library.Impacts.AiSounds(impact, material, modifier))
                ears.Noise(new AiNoise(noise.Type, point, noise.Radius, p.Owner, null, 0, AiNoiseSource.Impact));
```

In `src/OniNextgen.Simulation/Weapon.cs`, replace:
```csharp
/// What a weapon did in one tick: shots (Pulses of a shot slot; a DrainAmmo weapon's shot ticks), ammo spent, whether
/// firing started or stopped (Start/Stop sent), and a dry pull (a trigger pressed without the ammo for a shot).
/// </summary>
public readonly record struct WeaponTick(int Shots, int AmmoUsed, bool StartedFiring, bool StoppedFiring, bool Dry);
```
with:
```csharp
/// What a weapon did in one tick: shots (Pulses of a shot slot; a DrainAmmo weapon's shot ticks), ammo spent, whether
/// firing started or stopped (Start/Stop sent), a dry pull (a trigger pressed without the ammo for a shot) and the
/// firing mode that shot (0 primary, 1 secondary; −1 when nothing was shot).
/// </summary>
public readonly record struct WeaponTick(int Shots, int AmmoUsed, bool StartedFiring, bool StoppedFiring, bool Dry, int Mode = -1);
```

In `src/OniNextgen.Simulation/Weapon.cs`, replace:
```csharp
        int shots = 0, used = 0;
```
with:
```csharp
        int shots = 0, used = 0, shotMode = -1;
```

In `src/OniNextgen.Simulation/Weapon.cs`, replace:
```csharp
                    used = Shoot(_mode);
                    shots = 1;
```
with:
```csharp
                    used = Shoot(_mode);
                    shots = 1;
                    shotMode = _mode;
```

In `src/OniNextgen.Simulation/Weapon.cs`, replace:
```csharp
        return new WeaponTick(shots, used, started, stopped, dry);
```
with:
```csharp
        return new WeaponTick(shots, used, started, stopped, dry, shotMode);
```

In `src/OniNextgen.Simulation/Sound/GameSounds.cs`, replace:
```csharp
/// texture under the feet) with the class's impact modifier, through the impact table (<see cref="ImpactData.Sounds"/>),
/// at the character's feet.</item>
```
with:
```csharp
/// texture under the feet) with the class's impact modifier, through the impact table (<see cref="ImpactData.Sounds"/>),
/// at the character's feet; its AI noises (<see cref="ImpactData.AiSounds"/>, R-Hearing) go to the level's
/// <see cref="AiNoiseChannel"/> with the character as cause (landings, the land animations' impacts, as such).</item>
```

In `src/OniNextgen.Simulation/Sound/GameSounds.cs`, replace:
```csharp
        var modifier = Enum.TryParse<ImpactModifier>(sounds.ImpactModifier, true, out var m) ? m : ImpactModifier.Any;
        foreach (var sound in impacts.Sounds(sounds.AnimationImpacts[kind], impacts.MaterialOf(texture), modifier))
            Sound.Impulse(sound, f.Position);
    }
```
with:
```csharp
        var modifier = Enum.TryParse<ImpactModifier>(sounds.ImpactModifier, true, out var m) ? m : ImpactModifier.Any;
        string impact = sounds.AnimationImpacts[kind], material = impacts.MaterialOf(texture);
        foreach (var sound in impacts.Sounds(impact, material, modifier))
            Sound.Impulse(sound, f.Position);
        var source = kind is 4 or 5 or 6 ? AiNoiseSource.Landing : AiNoiseSource.Footstep;
        foreach (var noise in impacts.AiSounds(impact, material, modifier))
            _world.Noise.Noise(new AiNoise(noise.Type, f.Position, noise.Radius, f, null, 0, source));
    }
```

- [ ] **Step 5: Record the emitters**

In `docs/formats/ai.md`, replace:
```markdown
| Crouch-walk and slide animations (half-way through each) | unimportant | 60 |
```
with:
```markdown
| Crouch moves (the crouch-forward/back/left/right animations: rolls and Konoko's run slide) and slides (half-way through each; not the crouch walk) | unimportant | 60 |
```

In `docs/formats/ai.md`, replace:
```markdown
| Doors | none (only door class `sbdoor04swing` is interesting 100) | |
```
with:
```markdown
| Doors (when one starts opening and when it starts closing) | none (only door class `sbdoor04swing` is interesting 100) | |
```

In `docs/formats/ai.md`, replace:
```markdown
audio at all, and audible sounds like doors make no AI noise).
```
with:
```markdown
audio at all, and audible sounds like doors make no AI noise).

As built (5b-1): `AiNoiseChannel` (`LevelWorld.Noise`) collects the noises of a tick in the order they are made and
hands them to perception in the next tick's Perception phase (after input, before the brains think). Footsteps and
landings come from the footstep path's impact-effect AI entries (`ImpactData.AiSounds`), particle impacts from their
impact entry (cause: the damage owner), doors from the class's AI sound; gunfire (the firing mode's radius, from head
height), throws, the half-way noises, melee hits and blocks (150 × 1 / 1.5 / 2 by the part's damage: < 10, ≥ 10,
≥ 15) and the shout of an AI hurt by gunfire (not the player, not a passive AI) are made in the CharacterEvents phase.
```

In `docs/formats/ai.md`, replace:
```markdown
  material at each footstep marker; crouch/slide 60 and taunt 150 at mid-animation; melee hit 150 × weight; throw
```
with:
```markdown
  material at each footstep marker; crouch move/slide 60 and taunt 150 at mid-animation; melee hit 150 × weight; throw
```

- [ ] **Step 6: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~AiNoiseTests|FullyQualifiedName~LevelWorldTests"`
Expected: PASS: 31 passed (16 `AiNoiseTests`, 15 `LevelWorldTests` with the new phase test).

Run: `dotnet test --filter "FullyQualifiedName~AiNoiseRealDataTests"` (with the data)
Expected: PASS: 10 passed (Task 3's nine and `Konoko_running_on_level_1_floor_makes_80`: TR_FLR_03 / Hard in both sets,
one unimportant 80 per footstep of KONOKOrun_lt).

- [ ] **Step 7: Run the whole suite, the checks, and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 1258 passed and 196 skipped without the data; 1454 passed and none skipped with it; the game builds with 0
errors and 0 warnings.

Run: `WALK_HEADLESS=1 bash scripts/walk-check.sh`, `DUEL_HEADLESS=1 bash scripts/duel-check.sh`, `RANGE_HEADLESS=1 bash scripts/range-check.sh`, `SCRIPT_HEADLESS=1 bash scripts/script-check.sh` and `PLAYTHROUGH_HEADLESS=1 bash scripts/playthrough-check.sh`
Expected: all exit 0: 30 `ok` walk lines, 12 duel lines and 22 range lines identical to Task 4's; 28 script lines with
`errors=0` and the same stubs and missing counts as before (only the `hash=` values change: the channel is hashed);
both playthroughs `stages 16/16 level 2 opening reached at tick 38801 errors=0` (nobody listens yet).

- [ ] **Step 8: Commit**

```bash
git add src/OniNextgen.Simulation/Ai/AiNoise.cs \
  src/OniNextgen.Simulation/CombatWorld.cs \
  src/OniNextgen.Simulation/Level/LevelWorld.cs \
  src/OniNextgen.Simulation/ParticleCollision.cs \
  src/OniNextgen.Simulation/ParticleWorld.cs \
  src/OniNextgen.Simulation/Sound/GameSounds.cs \
  src/OniNextgen.Simulation/Weapon.cs \
  docs/formats/ai.md \
  tests/OniNextgen.Formats.Tests/Simulation/AiNoiseTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/LevelWorldTests.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/AiNoiseRealDataTests.cs
git commit -m "AI-noise channel: the Perception phase and the noise emitters" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

### Task 6: Vision

R-Vision as pure rules: the cone function with ranges interpolated linearly in the cosine, the vertical limit skipped
within 20 units, already-definite targets kept within 475 units and 115°, the staggered look schedule (59 ticks by
index; 4 while startled and not fighting, 15 while pursuing or glancing), the eye, view axis and target points
(ruling "Eye, view axis and target points"), and the three-point LOS on `CastSight`. Nothing calls it yet (Task 9 does).

Measured while building this task ([L] read for behaviour; ai.md §1.2 and §2.1 amended):
- **The vertical limit is ±50°, not ±40°.** The original compares the stored `VerticalRange` (0.766 = cos 40°) with the
  absolute *sine* of the target's elevation over the view axis's horizontal plane [L], so a target is cut off only above
  50° (sin 50° = 0.766). The test is `Beyond_50_degrees_vertically_is_unseen` (renamed from the skeleton's 40°).
- Distance and angle are measured from the eye to each target point; a target beyond the central distance (475) is
  unseen even when already definite; the cut-offs are strict (`distance < limit`) as in the original [L].
- The original classifies one point (the target's feet raised by its height) and then tries the ray to the pelvis, head
  and feet [L]; ours classifies each of the three target points and keeps the best one whose sight ray is clear (a ray
  is cast only for a point that would improve the result, at most three per look).
- Looks are spread by `index × 13` over the period (13 is prime to 59, 4 and 15): AI *i* looks when
  `(13 i) mod period = clock mod period` [L] (`AiVision.StaggerFactor`, an addition to the interface).
- Eye estimate: striker_easy_1 standing idle (`STRIKEidle2`) has a capsule top of 20.66, so the eye is at 18.66; its
  head bone is at 17.74 (0.92 lower, both sets).
- The Godot sight layer (Task 4) was exercised in a real run with a temporary probe (Step 6, not committed): level 1's
  18 glass panes all stop `Cast` on their own piece and all let `CastSight` through; level 2's AIs see each other
  through the sight layer (30 pairs, 14 clear sight lines at tick 2400, identical to the shot set there).

**Files:**
- Create: `src/OniNextgen.Simulation/Ai/AiVision.cs`
- Modify: `docs/formats/ai.md` (§1.2 VerticalRange row, §2.1 cone test, as built: eye height vs the head bone, measured)
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/AiVisionTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/RealDataTests/AiDataRealDataTests.cs`

**Interfaces:**
- Consumes: Task 1 `OnccVision`, `OnccAi.Default`, `FighterSetup.Ai`; Task 4 `ICollisionWorld.CastSight`, `Box.SeeThrough`, `BoxCollisionWorld.Add(…, seeThrough)`; `Fighter` (`Position`, `Facing`, `Aim`, `Controller.Shape`, `Grip`), `AimAngles`, `LineOfSight.Pelvis`, `CombatDriver`, `WeaponClasses`, `Vector3Comparer`, `CombatClassLoader.LoadPlaced`, `CharacterPoser.Frame`, `IHitShape.BoneTransform`, `Bone.Head`.
- Produces (namespace `OniNextgen.Simulation`):
  - `enum Sighting { None, Glimpse, Sight }`.
  - `static class AiVision` with `const int LookPeriod = 59, StartledPeriod = 4, PursuitPeriod = 15, GlancePeriod = 15, StaggerFactor = 13; const float VerticalSkipDistance = 20, EyeBelowTop = 2, FeetPointHeight = 2`;
    `float CentralLimit(OnccVision cone, float cosAngle)`, `float PeripheralLimit(OnccVision cone, float cosAngle)`;
    `Sighting Classify(OnccVision cone, Vector3 eye, Vector3 axis, Vector3 target, bool alreadyDefinite)` (the vertical test compares the sine of the elevation with `VerticalRange`: ±50°, measured in Task 6);
    `bool LooksThisTick(int clock, int index, int period)` (`(index × 13) mod period == clock mod period`);
    `Vector3 Eye(Fighter f)`, `Vector3 Axis(Fighter f)` (unit; the aim's yaw and pitch while `Fighter.Aim` is set, else the facing), `IReadOnlyList<Vector3> TargetPoints(Fighter f)` (feet + 2, pelvis, eye height);
    `Sighting Look(ICollisionWorld level, Fighter looker, OnccVision cone, Fighter target, bool alreadyDefinite)`.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/AiVisionTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Vision (ai.md §2.1, oracles §8): the cone function, the look schedule, the eye, axis and target points, LOS.</summary>
public class AiVisionTests
{
    /// <summary>striker_easy_1's cone (ai.md §8): 475 / 150, vertical 40°, central 35°–55°, peripheral 80°–115°.</summary>
    private static readonly OnccVision Cone = new(475, 150, 0.766044438f, 0.819152057f, 0.57357645f, 0.1736482f, -0.42261824f);

    /// <summary>A point <paramref name="distance"/> from the origin, <paramref name="degrees"/> off +Z in the horizontal plane.</summary>
    private static Vector3 At(float degrees, float distance)
    {
        float r = degrees * MathF.PI / 180;
        return new Vector3(MathF.Sin(r) * distance, 0, MathF.Cos(r) * distance);
    }

    /// <summary>A point <paramref name="distance"/> from the origin straight ahead (+Z), <paramref name="degrees"/> up.</summary>
    private static Vector3 Up(float degrees, float distance)
    {
        float r = degrees * MathF.PI / 180;
        return new Vector3(0, MathF.Sin(r) * distance, MathF.Cos(r) * distance);
    }

    private static float Cos(float degrees) => MathF.Cos(degrees * MathF.PI / 180);

    private static Sighting See(Vector3 target, bool definite = false) =>
        AiVision.Classify(Cone, Vector3.Zero, Vector3.UnitZ, target, definite);

    [Fact]
    public void Thirty_degrees_off_at_400_is_a_sight()
    {
        Assert.Equal(Sighting.Sight, See(At(30, 400)));
        Assert.Equal(Sighting.Sight, See(At(0, 474)));
        Assert.Equal(Sighting.None, See(At(0, 476)));     // beyond the central distance
        Assert.Equal(475f, AiVision.CentralLimit(Cone, Cos(30)));
    }

    [Fact]
    public void Forty_five_degrees_off_limits_central_sight_to_258_3()
    {
        Assert.Equal(258.3f, AiVision.CentralLimit(Cone, Cos(45)), 0.1f);
        Assert.Equal(150f, AiVision.PeripheralLimit(Cone, Cos(45)));
        Assert.Equal(Sighting.Sight, See(At(45, 200)));
        Assert.Equal(Sighting.None, See(At(45, 300)));    // beyond the 150 glimpse range too
        Assert.Equal(0f, AiVision.CentralLimit(Cone, Cos(56)));
    }

    [Fact]
    public void Seventy_degrees_off_at_100_is_a_glimpse()
    {
        Assert.Equal(Sighting.Glimpse, See(At(70, 100)));
        Assert.Equal(Sighting.Glimpse, See(At(-70, 100)));
        Assert.Equal(Sighting.None, See(At(70, 151)));
        Assert.Equal(0f, AiVision.CentralLimit(Cone, Cos(70)));
    }

    [Fact]
    public void A_hundred_degrees_off_limits_the_glimpse_to_62_6()
    {
        Assert.Equal(62.6f, AiVision.PeripheralLimit(Cone, Cos(100)), 0.1f);
        Assert.Equal(Sighting.None, See(At(100, 100)));
        Assert.Equal(Sighting.Glimpse, See(At(100, 60)));
    }

    [Fact]
    public void Straight_overhead_within_20_units_skips_the_vertical_limit()
    {
        // 90° off the view axis: the peripheral limit is 106.3, so a target 10 units overhead is glimpsed.
        Assert.Equal(106.3f, AiVision.PeripheralLimit(Cone, 0), 0.1f);
        Assert.Equal(Sighting.Glimpse, See(new Vector3(0, 10, 0)));
        Assert.Equal(Sighting.Glimpse, See(new Vector3(0, -20, 0)));
        Assert.Equal(Sighting.None, See(new Vector3(0, 21, 0)));   // beyond 20 units the vertical limit applies
    }

    [Fact]
    public void Beyond_50_degrees_vertically_is_unseen()
    {
        // The stored 0.766 (cos 40°) is compared with the sine of the elevation [L], so the limit is ±50° (ai.md §2.1).
        Assert.Equal(Sighting.Sight, See(Up(41, 100)));
        Assert.Equal(Sighting.Sight, See(Up(49, 100)));
        Assert.Equal(Sighting.None, See(Up(51, 100)));
        Assert.Equal(Sighting.None, See(Up(-51, 100)));
        Assert.Equal(Sighting.None, See(Up(51, 100), definite: true));   // also for a known target
    }

    [Fact]
    public void Beyond_115_degrees_is_unseen()
    {
        Assert.Equal(Sighting.None, See(At(116, 3)));
        Assert.Equal(Sighting.None, See(At(180, 3)));
        Assert.Equal(Sighting.None, See(At(116, 100), definite: true));
        Assert.Equal(0f, AiVision.PeripheralLimit(Cone, Cos(116)));
    }

    [Fact]
    public void An_already_definite_target_stays_seen_to_115_degrees_and_475()
    {
        Assert.Equal(Sighting.None, See(At(110, 400)));
        Assert.Equal(Sighting.Sight, See(At(110, 400), definite: true));
        Assert.Equal(Sighting.Sight, See(At(-114, 474), definite: true));
        Assert.Equal(Sighting.None, See(At(0, 476), definite: true));
        Assert.Equal(Sighting.Sight, See(At(70, 100), definite: true));   // a glimpse for a new contact
    }

    [Fact]
    public void View_axis_is_the_aim_while_aiming_else_the_facing()
    {
        var d = new CombatDriver(null, null, WeaponClasses.Library());
        var k = d.Add(Vector3.Zero, 0, setup: CombatDriver.KonokoArmed);
        var turned = d.Add(new Vector3(50, 0, 0), MathF.PI / 2);
        k.Arm(new Weapon(WeaponClasses.Pistol(), 10));
        d.Run(1);
        Assert.Null(k.Aim);
        Assert.Equal(Vector3.UnitZ, AiVision.Axis(k), new Vector3Comparer(1e-5f));
        Assert.Equal(Vector3.UnitX, AiVision.Axis(turned), new Vector3Comparer(1e-5f));

        // Aiming at a point far to her left (+X) and level with her weapon hand: the axis follows the aim.
        var hand = k.Grip().Translation;
        d.Hold(k, new CombatIntent(MovementIntent.None, AimPoint: hand + new Vector3(1000, 0, 0)));
        d.Run(1);
        Assert.NotNull(k.Aim);
        Assert.Equal(Vector3.UnitX, AiVision.Axis(k), new Vector3Comparer(0.01f));
        Assert.Equal(0f, k.Facing);

        // Aiming up 45° ahead: the axis rises with the aim.
        d.Hold(k, new CombatIntent(MovementIntent.None, AimPoint: hand + new Vector3(0, 500, 500)));
        d.Run(1);
        var up = AiVision.Axis(k);
        Assert.Equal(1f, up.Length(), 1e-5f);
        Assert.Equal(MathF.Sqrt(0.5f), up.Y, 0.01f);
        Assert.Equal(MathF.Sqrt(0.5f), up.Z, 0.01f);
    }

    [Fact]
    public void Crouching_lowers_the_target_points()
    {
        var d = new CombatDriver();
        var k = d.Add(Vector3.Zero, 0);
        d.Run(1);
        float top = k.Controller.Shape.Top;
        Assert.Equal(1.85f * 9.32f, top, 0.01f);    // the stick Konoko's capsule: R-Capsule at pelvis 9.32
        Assert.Equal(new Vector3(0, top - 2, 0), AiVision.Eye(k));
        var standing = AiVision.TargetPoints(k);
        Assert.Equal(new[] { new Vector3(0, 2, 0), LineOfSight.Pelvis(k), new Vector3(0, top - 2, 0) }, standing);
        Assert.Equal(9.32f, standing[1].Y, 0.01f);

        d.Hold(k, new CombatIntent(new MovementIntent(Vector2.Zero, Crouch: true)));
        d.Run(30);
        var crouching = AiVision.TargetPoints(k);
        Assert.Equal(11f, k.Controller.Shape.Top, 0.01f);   // floor of the capsule: the step-up 4 + its 7 diameter
        Assert.Equal(2f, crouching[0].Y);
        Assert.True(crouching[1].Y < standing[1].Y - 3);
        Assert.Equal(9f, crouching[2].Y, 0.01f);
        Assert.Equal(crouching[2], AiVision.Eye(k));
    }

    /// <summary>A guard at the origin facing +Z and a target 100 units ahead facing it, in <paramref name="level"/>.</summary>
    private static (Fighter Guard, Fighter Target) Pair(ICollisionWorld level, float distance = 100)
    {
        var d = new CombatDriver(level);
        var guard = d.Add(Vector3.Zero, 0);
        var target = d.Add(new Vector3(0, 0, distance), MathF.PI, team: Teams.Syndicate);
        d.Run(1);
        return (guard, target);
    }

    [Fact]
    public void A_wall_hides_all_three_points_but_glass_does_not()
    {
        var open = BoxCollisionWorld.Flat();
        var (g0, t0) = Pair(open);
        Assert.Equal(Sighting.Sight, AiVision.Look(open, g0, Cone, t0, false));

        var wall = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 50), new Vector3(50, 40, 51));
        var (g1, t1) = Pair(wall);
        Assert.Equal(Sighting.None, AiVision.Look(wall, g1, Cone, t1, false));
        Assert.Equal(Sighting.None, AiVision.Look(wall, g1, Cone, t1, true));

        var glass = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 50), new Vector3(50, 40, 51), "glass", seeThrough: true);
        var (g2, t2) = Pair(glass);
        Assert.Equal(Sighting.Sight, AiVision.Look(glass, g2, Cone, t2, false));
        Assert.NotNull(glass.Cast(AiVision.Eye(g2), AiVision.Eye(t2)));   // the glass still stops shots
    }

    [Fact]
    public void One_visible_point_is_enough()
    {
        // The eye is 15.24 up. Half-way to a target 100 ahead, the ray to its feet point passes 8.6 up, to its pelvis
        // 12.3, to its eye height 15.2.
        var low = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 50), new Vector3(50, 14, 51));       // hides feet and pelvis
        var (g1, t1) = Pair(low);
        Assert.Equal(Sighting.Sight, AiVision.Look(low, g1, Cone, t1, false));

        var bar = BoxCollisionWorld.Flat().Add(new Vector3(-50, 10, 50), new Vector3(50, 40, 51));      // hides pelvis and head
        var (g2, t2) = Pair(bar);
        Assert.Equal(Sighting.Sight, AiVision.Look(bar, g2, Cone, t2, false));

        var high = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 50), new Vector3(50, 16, 51));      // hides all three
        var (g3, t3) = Pair(high);
        Assert.Equal(Sighting.None, AiVision.Look(high, g3, Cone, t3, false));

        // Glimpsed at 70° the best point is still only a glimpse.
        var side = BoxCollisionWorld.Flat();
        var d = new CombatDriver(side);
        var g4 = d.Add(Vector3.Zero, 0);
        var t4 = d.Add(At(70, 100), 0, team: Teams.Syndicate);
        d.Run(1);
        Assert.Equal(Sighting.Glimpse, AiVision.Look(side, g4, Cone, t4, false));
        Assert.Equal(Sighting.Sight, AiVision.Look(side, g4, Cone, t4, true));
    }

    [Fact]
    public void Looks_are_staggered_by_index_every_59_ticks_and_faster_when_startled_pursuing_or_glancing()
    {
        Assert.Equal((59, 4, 15, 15), (AiVision.LookPeriod, AiVision.StartledPeriod, AiVision.PursuitPeriod, AiVision.GlancePeriod));

        // Every AI looks once in any 59 consecutive ticks, and 59 AIs look on 59 different ticks.
        var first = new HashSet<int>();
        for (int index = 0; index < 59; index++)
        {
            var ticks = Enumerable.Range(1000, 59).Where(c => AiVision.LooksThisTick(c, index, AiVision.LookPeriod)).ToList();
            Assert.Single(ticks);
            Assert.True(AiVision.LooksThisTick(ticks[0] + 59, index, AiVision.LookPeriod));
            Assert.False(AiVision.LooksThisTick(ticks[0] + 1, index, AiVision.LookPeriod));
            first.Add(ticks[0] % 59);
        }
        Assert.Equal(59, first.Count);
        Assert.True(AiVision.LooksThisTick(0, 0, AiVision.LookPeriod));
        Assert.True(AiVision.LooksThisTick(13, 1, AiVision.LookPeriod));   // spread by 13 ticks per index

        foreach (int period in new[] { AiVision.StartledPeriod, AiVision.PursuitPeriod, AiVision.GlancePeriod })
            for (int index = 0; index < 5; index++)
                Assert.Equal(60 / period, Enumerable.Range(0, 60).Count(c => AiVision.LooksThisTick(c, index, period)));
    }

    [Fact]
    public void Vision_is_deterministic()
    {
        // Two identical worlds give the same sightings while the target circles the guard behind a pillar; the same world
        // asked twice gives the same answer (vision draws no random numbers and changes nothing).
        List<Sighting> Run()
        {
            var level = BoxCollisionWorld.Flat().Add(new Vector3(30, 0, 30), new Vector3(40, 40, 40));
            var d = new CombatDriver(level);
            var guard = d.Add(Vector3.Zero, 0);
            var target = d.Add(new Vector3(0, 0, 120), 0, team: Teams.Syndicate);
            var seen = new List<Sighting>();
            for (int step = 0; step < 72; step++)
            {
                target.Controller.Teleport(At(step * 5, 60 + step));
                d.Run(1);
                var a = AiVision.Look(level, guard, Cone, target, false);
                Assert.Equal(a, AiVision.Look(level, guard, Cone, target, false));
                seen.Add(a);
            }
            return seen;
        }
        var first = Run();
        Assert.Equal(first, Run());
        Assert.Contains(Sighting.Sight, first);
        Assert.Contains(Sighting.Glimpse, first);
        Assert.Contains(Sighting.None, first);
    }
}
```

In `tests/OniNextgen.Formats.Tests/RealDataTests/AiDataRealDataTests.cs`, add `using System.Numerics;` between
`using System.Globalization;` and `using System.Xml.Linq;`, and insert before the class's closing brace (after the end of
`Every_level_1_to_4_combat_id_resolves`, whose last lines are `Assert.Same(CombatProfile.BuiltIn, level.CombatProfile(-1));`,
`        }` and `    }`):
```csharp

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Striker_eye_estimate_is_within_3_units_of_its_head_bone()
    {
        // Ruling "Eye, view axis and target points": vision estimates the eye from the capsule (2 under its top) instead
        // of posing the head bone as the original does [L]. striker_easy_1 standing idle (STRIKEidle2), both sets: capsule
        // top 20.66, eye 18.66, head bone 17.74 (measured).
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var striker = CombatClassLoader.LoadPlaced(data, 1).First(c => c.Name == "striker_easy_1");
            var world = new CombatWorld(BoxCollisionWorld.Flat());
            var f = world.Spawn(FighterSetup.From(striker), Vector3.Zero, 0, IdleBrain.Instance, team: Teams.Syndicate);
            for (int i = 0; i < 30; i++) world.Step();
            var head = f.Shape.BoneTransform(f.Controller, CharacterPoser.Frame(f.Controller), (int)Bone.Head).Translation;
            var eye = AiVision.Eye(f);
            Assert.True(MathF.Abs(eye.Y - head.Y) <= 3, $"{set}: eye {eye.Y:0.00}, head bone {head.Y:0.00}");
            Assert.True(new Vector2(head.X, head.Z).Length() <= 3, $"{set}: head bone {head} off the feet axis");
        }
    }
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~AiVisionTests"`
Expected: FAIL: the build stops with `error CS0246: The type or namespace name 'Sighting' could not be found` (and
`AiVision` does not exist).

- [ ] **Step 3: The vision rules**

Create `src/OniNextgen.Simulation/Ai/AiVision.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>What an AI's look found of a character (R-Vision): nothing, a peripheral glimpse (weak) or a central sight (definite).</summary>
public enum Sighting { None, Glimpse, Sight }

/// <summary>
/// R-Vision (ai.md §2.1) as pure rules. A target point is classified against the class's vision cone around the view
/// axis: a point whose elevation over the axis's horizontal plane has a sine above <see cref="OnccVision.VerticalRange"/>
/// (the stored cos 40° compared with a sine [L]: ±50°; only checked beyond <see cref="VerticalSkipDistance"/>) or that is
/// farther than the central distance is unseen; within the central range angle a sight reaches the central
/// distance, out to the central max angle that distance shrinks to 0 linearly in the cosine; the peripheral distance
/// holds out to the peripheral range angle and shrinks to 0 at the peripheral max angle (115°) the same way. Closer
/// than the central limit is a <see cref="Sighting.Sight"/>, else closer than the peripheral limit a
/// <see cref="Sighting.Glimpse"/>. A target the AI already holds as definite stays a sight anywhere within the
/// peripheral max angle and the central distance [L]. A character is seen when one of its three target points is so
/// classified and the sight ray from the eye to it is clear (<see cref="ICollisionWorld.CastSight"/>: walls and closed
/// doors stop it, glass and invisible barriers do not; characters never); the best such point counts. Vision uses no
/// randomness. AIs look on a staggered schedule (<see cref="LooksThisTick"/>).
/// <para>The eye and the target points are estimated from the controller's capsule (ruling "Eye, view axis and target
/// points"): no posing in perception. The eye is <see cref="EyeBelowTop"/> under the capsule top (striker_easy_1 idle:
/// within 3 units of its head bone, ai.md §2.1); the view axis is the aim direction while the character aims a drawn
/// weapon, else its facing, horizontal.</para>
/// </summary>
public static class AiVision
{
    /// <summary>Ticks between two looks of an AI on its job (about once a second) [L].</summary>
    public const int LookPeriod = 59;

    /// <summary>Ticks between looks while startled and not fighting, while pursuing, and while glancing [L].</summary>
    public const int StartledPeriod = 4, PursuitPeriod = 15, GlancePeriod = 15;

    /// <summary>The AIs' looks are spread over the period by their index times this (prime to every period) [L].</summary>
    public const int StaggerFactor = 13;

    /// <summary>Within this distance of the eye the vertical limit is skipped (a target right overhead or underfoot) [L].</summary>
    public const float VerticalSkipDistance = 20;

    /// <summary>The eye is this far below the capsule top; the lowest target point this far above the feet.</summary>
    public const float EyeBelowTop = 2, FeetPointHeight = 2;

    /// <summary>How far a central sight reaches at an angle whose cosine to the view axis is <paramref name="cosAngle"/>.</summary>
    public static float CentralLimit(OnccVision cone, float cosAngle) =>
        cosAngle >= cone.CentralRange ? cone.CentralDistance
        : cosAngle >= cone.CentralMax ? cone.CentralDistance * (cosAngle - cone.CentralMax) / (cone.CentralRange - cone.CentralMax)
        : 0;

    /// <summary>How far a peripheral glimpse reaches at an angle whose cosine to the view axis is <paramref name="cosAngle"/>.</summary>
    public static float PeripheralLimit(OnccVision cone, float cosAngle) =>
        cosAngle >= cone.PeripheralRange ? cone.PeripheralDistance
        : cosAngle >= cone.PeripheralMax
            ? cone.PeripheralDistance * (cosAngle - cone.PeripheralMax) / (cone.PeripheralRange - cone.PeripheralMax)
            : 0;

    /// <summary>
    /// The cone test of one target point seen from <paramref name="eye"/> along the unit <paramref name="axis"/>; no line
    /// of sight. <paramref name="alreadyDefinite"/>: the looker holds a definite contact on the target.
    /// </summary>
    public static Sighting Classify(OnccVision cone, Vector3 eye, Vector3 axis, Vector3 target, bool alreadyDefinite)
    {
        var to = target - eye;
        float distance = to.Length();
        if (distance > cone.CentralDistance) return Sighting.None;
        if (distance < 1e-4f) return Sighting.Sight;
        if (distance > VerticalSkipDistance && MathF.Abs(Vector3.Dot(to, Up(axis))) / distance > cone.VerticalRange)
            return Sighting.None;
        float cos = Vector3.Dot(to, axis) / distance;
        if (cos < cone.PeripheralMax) return Sighting.None;
        if (alreadyDefinite) return Sighting.Sight;
        if (distance < CentralLimit(cone, cos)) return Sighting.Sight;
        return distance < PeripheralLimit(cone, cos) ? Sighting.Glimpse : Sighting.None;
    }

    /// <summary>
    /// Whether the AI with this <paramref name="index"/> looks on this tick of its <paramref name="clock"/> when it looks
    /// every <paramref name="period"/> ticks: once per period, AIs spread over it by index.
    /// </summary>
    public static bool LooksThisTick(int clock, int index, int period) =>
        Mod((long)index * StaggerFactor, period) == Mod(clock, period);

    /// <summary>The eye: the feet raised to <see cref="EyeBelowTop"/> under the capsule top.</summary>
    public static Vector3 Eye(Fighter f) => f.Position + new Vector3(0, f.Controller.Shape.Top - EyeBelowTop, 0);

    /// <summary>The unit view axis: the aim direction while aiming (yaw from the facing, pitch), else the facing.</summary>
    public static Vector3 Axis(Fighter f)
    {
        if (f.Aim is not { } aim) return new Vector3(MathF.Sin(f.Facing), 0, MathF.Cos(f.Facing));
        float heading = f.Facing + aim.Yaw, cosPitch = MathF.Cos(aim.Pitch);
        return new Vector3(MathF.Sin(heading) * cosPitch, MathF.Sin(aim.Pitch), MathF.Cos(heading) * cosPitch);
    }

    /// <summary>The points a looker tries to see: the feet raised by <see cref="FeetPointHeight"/>, the pelvis, the eye height.</summary>
    public static IReadOnlyList<Vector3> TargetPoints(Fighter f) => new[]
    {
        f.Position + new Vector3(0, FeetPointHeight, 0), LineOfSight.Pelvis(f), Eye(f),
    };

    /// <summary>
    /// What <paramref name="looker"/> sees of <paramref name="target"/> now: the best classification among the target
    /// points whose sight ray from the eye is clear (a ray is cast only for a point that would improve the result).
    /// </summary>
    public static Sighting Look(ICollisionWorld level, Fighter looker, OnccVision cone, Fighter target, bool alreadyDefinite)
    {
        var eye = Eye(looker);
        var axis = Axis(looker);
        var best = Sighting.None;
        foreach (var point in TargetPoints(target))
        {
            var seen = Classify(cone, eye, axis, point, alreadyDefinite);
            if (seen > best && level.CastSight(eye, point) is null) best = seen;
            if (best == Sighting.Sight) break;
        }
        return best;
    }

    /// <summary>The axis's up: perpendicular to it in the vertical plane through it (world up for a horizontal axis).</summary>
    private static Vector3 Up(Vector3 axis)
    {
        var right = new Vector3(-axis.Z, 0, axis.X);
        if (right.LengthSquared() < 1e-12f) return Vector3.UnitZ;
        return Vector3.Normalize(Vector3.Cross(right, axis));
    }

    private static int Mod(long value, int period) => (int)(((value % period) + period) % period);
}
```

- [ ] **Step 4: Record the vision rules in ai.md**

In `docs/formats/ai.md` §1.2, replace the table row
```markdown
| VerticalRange (cos) | 0.766 → ±40° | beyond 20 units, a target more than 40° above/below the view axis is unseen |
```
with
```markdown
| VerticalRange (cos) | 0.766 (cos 40°) | beyond 20 units, a target whose elevation over the view axis has a sine above it is unseen: the stored cosine is compared with a sine [L], so the limit is ±50° (measured in 5b-1) |
```
In §2.1, replace the line
```markdown
- Cone test (new contact): beyond the 40° vertical limit → unseen. Otherwise with angle θ from the view axis:
```
with
```markdown
- Cone test (new contact): farther than the central distance, or (beyond 20 units) more than 50° above or below the
  view axis's horizontal plane → unseen (the original compares the sine of the elevation with the stored cos 40°, so
  the effective limit is 50°; measured in 5b-1). Otherwise with angle θ from the view axis:
```
and insert after the bullet that ends `distance-based detection meters. Stealth in Oni is cone geometry + hearing.`
(before `### 2.2 Hearing [L, D]`):
```markdown

As built (5b-1, `AiVision`): the eye and the target points are estimated from the controller's capsule instead of
posed bones (no posing in perception): the eye is 2 units under the capsule top (striker_easy_1 standing idle: capsule
top 20.66, eye 18.66, its head bone 17.74, both sets), the target points are the feet + 2, the pelvis (capsule top /
1.85) and the eye height, so crouching lowers all three. Each point is classified by the cone and the best one with a
clear sight ray counts (the original classifies one point at the target's height and then tries pelvis, head and feet
for the ray). The view axis is the aim direction (yaw and pitch from the weapon hand) while a drawn weapon aims, else
the facing. Looks are staggered by index × 13 over the period (59, or 4 / 15 / 15) [L].
```

- [ ] **Step 5: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~AiVisionTests"`
Expected: PASS: 14 passed.

Run: `dotnet test --filter "FullyQualifiedName~Striker_eye_estimate_is_within_3_units_of_its_head_bone"` (with the data)
Expected: PASS: 1 passed (both sets: eye 18.66, head bone 17.74).

- [ ] **Step 6: Exercise the Godot sight layer in a real run (temporary probe, not committed)**

Task 4 built the sight layer; nothing in the game casts on it before Task 9, so check it once by hand. In
`game/src/PlayMode.cs`, temporarily insert after the line `        ScriptCheck?.Record();` (in the step method, after
`_levelWorld.Step();` and `AfterTicks();`):
```csharp
        if (_levelWorld.Tick % 600 == 0)
        {
            int glass = 0, glassShot = 0, glassSight = 0;
            foreach (var (key, faces) in _levelWorld.Data.Level.ShotCollision.Pieces)
            {
                if (key.Kind != OniNextgen.Formats.Domain.PieceKind.Glass || faces.Faces.Length < 3) continue;
                var p0 = faces.Faces[0] / 0.1f; var p1 = faces.Faces[1] / 0.1f; var p2 = faces.Faces[2] / 0.1f;
                var c = (p0 + p1 + p2) / 3;
                var n = System.Numerics.Vector3.Normalize(System.Numerics.Vector3.Cross(p1 - p0, p2 - p0));
                glass++;
                if (_collision.Cast(c + n * 5, c - n * 5) is { Piece: var hp } && hp == key) glassShot++;
                if (_collision.CastSight(c + n * 5, c - n * 5) is null) glassSight++;
            }
            GD.Print($"glassprobe level {_levelWorld.Data.Number}: glass={glass} shotHitsGlass={glassShot} sightClear={glassSight}");
        }
```
Run: `dotnet build game/OniNextgen.Game.csproj && ONI_DATA="$ONI_DATA_AE" godot-mono --headless --fixed-fps 60 --path game -- --play --level=1 --script-check=11 2>&1 | grep -E 'glassprobe|^script level'`
Expected: `glassprobe level 1: glass=18 shotHitsGlass=18 sightClear=18` and the usual `script level 1 ae: ticks=660 … errors=0` line.
Then remove the probe: `git checkout game/src/PlayMode.cs` and rebuild (`dotnet build game/OniNextgen.Game.csproj`, 0 errors).

- [ ] **Step 7: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 1272 passed and 197 skipped without the data; 1469 passed and none skipped with it; the game builds with 0
errors and 0 warnings. (No behaviour changes: nothing calls `AiVision` yet, so the walk, duel, range, script and
playthrough checks are not affected.)

- [ ] **Step 8: Commit**

```bash
git add src/OniNextgen.Simulation/Ai/AiVision.cs \
  docs/formats/ai.md \
  tests/OniNextgen.Formats.Tests/Simulation/AiVisionTests.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/AiDataRealDataTests.cs
git commit -m "AI vision: the cone, the look schedule, eye and target points, three-point sight" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

### Task 7: Knowledge and alert

R-Knowledge / R-Alert as pure state: contacts (one per character plus one anonymous contact for sounds without a cause)
with strength, priority, last known position, highest strength ever, kind, who hurt us; decay definite → strong → weak →
forgotten on the class's timers (none when Omniscient); dead contacts; the alert level raised by contact kind and
decaying one step after 3600 / 18000 / 36000 ticks on the job, never below the CHAR minimum; every timer on the AI's
clock. Nothing calls it yet (Task 9 does).

Measured while building this task ([L] read for behaviour; ai.md §2.3 gains an as-built paragraph):
- **One anonymous contact.** The original finds a contact by its character, so every sound without a cause updates the
  same character-less contact [L]; `Post(…, character: null, …)` does the same.
- A post never lowers the strength; an **equal or stronger** post refreshes the decay timer; every post moves the last
  known position and the kind, raises the priority if higher, and records the highest strength [L]. A hit (HitMelee,
  HitGun) marks HurtUs and makes the contact at least a HostileThreat [L]. `AiKnowledge.Hurt(attacker, melee, clock)`
  (an addition) posts the hit: definite for melee, strong for guns, at the attacker.
- Decay steps one strength at a time on the timer of the current strength, as the skeleton says, but the original only
  checks every 60 ticks of game time (its decays land up to 59 ticks late) [L]; ours checks every tick of the AI's
  clock, so a definite contact posted at clock 10 is strong at 190, weak at 1090, forgotten at 4690. Forgotten and dead
  contacts stay in the list (the AI has met them: startle's "seen before" and the dead-body rule need them).
- **The alert decays only on the job.** The original decays it only in its idle and patrol states, and not while the
  patrol is locked in [L]: no decay in pursuit, combat, alarm or panic, and the decay timer counts only ticks on the job.
  So the skeleton's `Step(int clock, bool fighting)` becomes `Step(int clock, bool onJob)`, and "combat drops to high
  when fighting ends" is an explicit `LeaveCombat(int clock)` [L]. A raise to the same level restarts the decay [L];
  every change restarts it.
- **`ai2_setalert` may lower below the minimum** [L] (the original's downgrade does not look at the minimum; decay then
  stops there): the skeleton's "never below the minimum" for `Set` is dropped; the test is
  `Set_alert_sets_any_level_and_decay_stops_at_the_minimum`.
- `FirstAlertedAt` is the clock when the alert first rose to medium or more since it was last below medium (−1 while
  below medium or before any rise) [L]: the startle window of Task 10 counts from it.

**Files:**
- Create: `src/OniNextgen.Simulation/Ai/AiKnowledge.cs`, `src/OniNextgen.Simulation/Ai/AiAlert.cs`
- Modify: `docs/formats/ai.md` (§2.3: as built)
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/AiKnowledgeTests.cs`, `tests/OniNextgen.Formats.Tests/Simulation/AiAlertTests.cs`

**Interfaces:**
- Consumes: Task 1 `OnccAi` (`Default`, the contact and alert timers), `CharacterAlert`; `Fighter` (`Id`, `Alive`, `Position`, `SetHealth`), `StateHasher`, `CombatDriver`.
- Produces (namespace `OniNextgen.Simulation`):
  - `enum ContactStrength { Dead, Forgotten, Weak, Strong, Definite }`; `enum ContactKind { UnimportantSound, InterestingSound, DangerSound, MeleeSound, GunshotSound, Glimpse, Sight, HitMelee, HitGun, Alarm, Forced }`; `enum ContactPriority { Friendly, Hostile, HostileThreat, Forced }`.
  - `sealed class AiContact` — `Fighter? Character`, `Vector3 LastKnown`, `ContactStrength Strength` (a new contact starts Forgotten), `ContactStrength Highest`, `ContactKind Kind` (last), `ContactPriority Priority`, `int ChangedAt`, `int FirstPostedAt`, `bool EverDefinite`, `bool HurtUs`, `int HurtAt` (−1: never) (getters public, setters internal; constructor internal).
  - `sealed record AiTimers(int ContactDefinite, int ContactStrong, int ContactWeak, int AlertHigh, int AlertMedium, int AlertLow)` with `static AiTimers From(OnccAi ai)`.
  - `sealed class AiKnowledge` — `const float DefiniteSoundDistance = 40`; `AiKnowledge(AiTimers timers, bool omniscient)`; `IReadOnlyList<AiContact> Contacts` (sorted: priority, strength, hurt-us descending, then `Fighter.Id` with the anonymous contact last, then age); `AiContact? Top`; `AiContact? Find(Fighter? character)` (null: the anonymous contact); `AiContact Post(ContactKind kind, ContactStrength strength, Vector3 at, Fighter? character, ContactPriority priority, int clock)`; `AiContact Hurt(Fighter attacker, bool melee, int clock)` (added in Task 7); `void Step(int clock)`; `void Remove(Fighter character)`; `void Clear()`; `void Hash(StateHasher hasher)`.
  - `sealed class AiAlert` — `AiAlert(CharacterAlert initial, CharacterAlert minimum, AiTimers timers)`; `CharacterAlert Level`; `int ChangedAt`; `int FirstAlertedAt`; `int DecayTicks`; `bool Raise(CharacterAlert to, int clock)` (true when it rose; an equal level restarts the decay); `void Set(CharacterAlert to, int clock)` (any level, even below the minimum [L]); `void LeaveCombat(int clock)` (Combat → High); `void Step(int clock, bool onJob)` (decays only while on the job: amended in Task 7); `static CharacterAlert For(ContactKind kind)`; `void Hash(StateHasher hasher)`.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/AiKnowledgeTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Knowledge (ai.md §2.3): contacts, their strength, decay, priority and order.</summary>
public class AiKnowledgeTests
{
    /// <summary>striker_easy_1's memory and alert timers (ai.md §8).</summary>
    private static readonly AiTimers Timers = AiTimers.From(OnccAi.Default);

    /// <summary>Three Konoko-like fighters on a flat floor (ids 0, 1, 2).</summary>
    private static (CombatDriver D, Fighter A, Fighter B, Fighter C) Three()
    {
        var d = new CombatDriver();
        return (d, d.Add(new Vector3(0, 0, 100), 0, team: Teams.Syndicate), d.Add(new Vector3(50, 0, 0), 0, team: Teams.Syndicate),
            d.Add(new Vector3(-50, 0, 0), 0, team: Teams.Syndicate));
    }

    [Fact]
    public void A_contact_decays_definite_to_strong_to_weak_to_forgotten_after_180_900_3600()
    {
        Assert.Equal(new AiTimers(180, 900, 3600, 3600, 18000, 36000), Timers);
        var (_, a, _, _) = Three();
        var k = new AiKnowledge(Timers, omniscient: false);
        var c = k.Post(ContactKind.Sight, ContactStrength.Definite, a.Position, a, ContactPriority.HostileThreat, clock: 10);

        var steps = new List<(int Clock, ContactStrength Strength)>();
        var last = c.Strength;
        for (int clock = 11; clock <= 10 + 180 + 900 + 3600 + 5; clock++)
        {
            k.Step(clock);
            if (c.Strength != last) steps.Add((clock, last = c.Strength));
        }
        Assert.Equal(new[]
        {
            (190, ContactStrength.Strong), (1090, ContactStrength.Weak), (4690, ContactStrength.Forgotten),
        }, steps);
        Assert.Equal(ContactStrength.Definite, c.Highest);
        Assert.True(c.EverDefinite);
        Assert.Same(c, k.Find(a));          // a forgotten contact is kept (it was seen before)
        Assert.Equal(4690, c.ChangedAt);
    }

    [Fact]
    public void A_refresh_restarts_the_decay_and_never_lowers_the_strength()
    {
        var (_, a, _, _) = Three();
        var k = new AiKnowledge(Timers, omniscient: false);
        var c = k.Post(ContactKind.Sight, ContactStrength.Definite, a.Position, a, ContactPriority.HostileThreat, 0);
        for (int clock = 1; clock <= 170; clock++) k.Step(clock);

        // A weaker post moves the last known position and the kind, but neither lowers the strength nor refreshes the timer.
        var c2 = k.Post(ContactKind.InterestingSound, ContactStrength.Strong, new Vector3(5, 0, 5), a, ContactPriority.HostileThreat, 170);
        Assert.Same(c, c2);
        Assert.Equal((ContactStrength.Definite, ContactKind.InterestingSound, new Vector3(5, 0, 5), 0),
            (c.Strength, c.Kind, c.LastKnown, c.ChangedAt));
        for (int clock = 171; clock <= 180; clock++) k.Step(clock);
        Assert.Equal(ContactStrength.Strong, c.Strength);    // decayed on time

        // An equal or stronger post refreshes the timer.
        k.Post(ContactKind.Sight, ContactStrength.Definite, a.Position, a, ContactPriority.HostileThreat, 200);
        for (int clock = 201; clock <= 379; clock++) k.Step(clock);
        Assert.Equal(ContactStrength.Definite, c.Strength);
        k.Step(380);
        Assert.Equal(ContactStrength.Strong, c.Strength);
        Assert.Equal(0, c.FirstPostedAt);
    }

    [Fact]
    public void Omniscient_contacts_never_decay()
    {
        var (_, a, _, _) = Three();
        var k = new AiKnowledge(Timers, omniscient: true);
        var c = k.Post(ContactKind.Glimpse, ContactStrength.Weak, a.Position, a, ContactPriority.HostileThreat, 0);
        for (int clock = 1; clock <= 10000; clock++) k.Step(clock);
        Assert.Equal(ContactStrength.Weak, c.Strength);
        a.SetHealth(0);
        k.Step(10001);
        Assert.Equal(ContactStrength.Dead, c.Strength);   // death still counts
    }

    [Fact]
    public void A_dead_characters_contact_becomes_dead()
    {
        var (_, a, b, _) = Three();
        var k = new AiKnowledge(Timers, omniscient: false);
        var ca = k.Post(ContactKind.Sight, ContactStrength.Definite, a.Position, a, ContactPriority.HostileThreat, 0);
        var cb = k.Post(ContactKind.Sight, ContactStrength.Definite, b.Position, b, ContactPriority.HostileThreat, 0);
        Assert.Same(ca, k.Top);
        a.SetHealth(0);
        Assert.False(a.Alive);
        k.Step(1);
        Assert.Equal((ContactStrength.Dead, 1), (ca.Strength, ca.ChangedAt));
        Assert.Same(cb, k.Top);           // the dead sort last
        for (int clock = 2; clock <= 5000; clock++) k.Step(clock);
        Assert.Equal(ContactStrength.Dead, ca.Strength);   // dead stays dead
        Assert.Equal(ContactStrength.Forgotten, cb.Strength);
    }

    [Fact]
    public void Contacts_sort_by_priority_strength_hurt_then_id()
    {
        var d = new CombatDriver();
        var f = Enumerable.Range(0, 6).Select(i => d.Add(new Vector3(20 * i, 0, 0), 0, team: Teams.Syndicate)).ToArray();
        var k = new AiKnowledge(Timers, omniscient: false);
        k.Post(ContactKind.Sight, ContactStrength.Definite, f[0].Position, f[0], ContactPriority.Friendly, 0);
        k.Post(ContactKind.Glimpse, ContactStrength.Weak, f[1].Position, f[1], ContactPriority.Hostile, 0);
        k.Post(ContactKind.Glimpse, ContactStrength.Weak, f[2].Position, f[2], ContactPriority.HostileThreat, 0);
        k.Post(ContactKind.GunshotSound, ContactStrength.Strong, f[3].Position, f[3], ContactPriority.HostileThreat, 0);
        k.Post(ContactKind.GunshotSound, ContactStrength.Strong, f[4].Position, f[4], ContactPriority.HostileThreat, 0);
        k.Hurt(f[5], melee: false, clock: 0);                                          // strong, hurt us
        k.Post(ContactKind.Forced, ContactStrength.Weak, f[1].Position, f[1], ContactPriority.Forced, 1);
        k.Post(ContactKind.InterestingSound, ContactStrength.Strong, new Vector3(9, 0, 9), null, ContactPriority.Hostile, 1);

        // forced > hostile threat > hostile > friendly; then definite > strong > weak; then hurt us; then id; then age.
        Assert.Equal(new Fighter?[] { f[1], f[5], f[3], f[4], f[2], null, f[0] }, k.Contacts.Select(c => c.Character).ToArray());
        Assert.Same(f[1], k.Top!.Character);
        Assert.Equal(ContactPriority.Forced, k.Top.Priority);
    }

    [Fact]
    public void An_anonymous_sound_contact_has_no_character()
    {
        var k = new AiKnowledge(Timers, omniscient: false);
        var c = k.Post(ContactKind.DangerSound, ContactStrength.Strong, new Vector3(1, 2, 3), null, ContactPriority.Hostile, 5);
        Assert.Null(c.Character);
        Assert.Equal(new Vector3(1, 2, 3), c.LastKnown);

        // The original keeps one anonymous contact: a second sound without a cause updates it [L].
        var again = k.Post(ContactKind.InterestingSound, ContactStrength.Weak, new Vector3(4, 5, 6), null, ContactPriority.Hostile, 6);
        Assert.Same(c, again);
        Assert.Single(k.Contacts);
        Assert.Equal((ContactStrength.Strong, new Vector3(4, 5, 6), ContactKind.InterestingSound), (c.Strength, c.LastKnown, c.Kind));
        for (int clock = 7; clock <= 5 + 900 + 3600; clock++) k.Step(clock);
        Assert.Equal(ContactStrength.Forgotten, c.Strength);
    }

    [Fact]
    public void Removing_a_character_drops_its_contact()
    {
        var (_, a, b, _) = Three();
        var k = new AiKnowledge(Timers, omniscient: false);
        k.Post(ContactKind.Sight, ContactStrength.Definite, a.Position, a, ContactPriority.HostileThreat, 0);
        k.Post(ContactKind.Glimpse, ContactStrength.Weak, b.Position, b, ContactPriority.HostileThreat, 0);
        k.Remove(a);
        Assert.Null(k.Find(a));
        Assert.Same(b, k.Top!.Character);
        k.Remove(a);                       // nothing left to remove
        k.Clear();
        Assert.Empty(k.Contacts);
        Assert.Null(k.Top);
    }

    [Fact]
    public void Being_hit_posts_definite_for_melee_and_strong_for_guns()
    {
        var (_, a, b, _) = Three();
        var k = new AiKnowledge(Timers, omniscient: false);
        var melee = k.Hurt(a, melee: true, clock: 3);
        var gun = k.Hurt(b, melee: false, clock: 4);
        Assert.Equal((ContactKind.HitMelee, ContactStrength.Definite, true, 3, a.Position, ContactPriority.HostileThreat),
            (melee.Kind, melee.Strength, melee.HurtUs, melee.HurtAt, melee.LastKnown, melee.Priority));
        Assert.Equal((ContactKind.HitGun, ContactStrength.Strong, true, 4, b.Position, ContactPriority.HostileThreat),
            (gun.Kind, gun.Strength, gun.HurtUs, gun.HurtAt, gun.LastKnown, gun.Priority));

        // A hit raises a known contact's priority to a threat and marks it; it never lowers the strength.
        var (_, x, _, _) = Three();
        var c = k.Post(ContactKind.Sight, ContactStrength.Definite, x.Position, x, ContactPriority.Hostile, 5);
        Assert.False(c.HurtUs);
        k.Hurt(x, melee: false, clock: 6);
        Assert.Equal((ContactStrength.Definite, ContactPriority.HostileThreat, true, 6), (c.Strength, c.Priority, c.HurtUs, c.HurtAt));
    }

    [Fact]
    public void Knowledge_hash_changes_with_any_contact_field()
    {
        var (_, a, _, _) = Three();
        ulong Hash(Action<AiKnowledge> change)
        {
            var k = new AiKnowledge(Timers, omniscient: false);
            k.Post(ContactKind.Glimpse, ContactStrength.Weak, a.Position, a, ContactPriority.Hostile, 0);
            change(k);
            var h = new StateHasher();
            k.Hash(h);
            return h.Value;
        }
        var hashes = new[]
        {
            Hash(_ => { }),
            Hash(k => k.Post(ContactKind.Glimpse, ContactStrength.Weak, a.Position + Vector3.UnitX, a, ContactPriority.Hostile, 0)),
            Hash(k => k.Post(ContactKind.Sight, ContactStrength.Weak, a.Position, a, ContactPriority.Hostile, 0)),
            Hash(k => k.Post(ContactKind.Glimpse, ContactStrength.Strong, a.Position, a, ContactPriority.Hostile, 0)),
            Hash(k => k.Post(ContactKind.Glimpse, ContactStrength.Weak, a.Position, a, ContactPriority.HostileThreat, 0)),
            Hash(k => k.Post(ContactKind.Glimpse, ContactStrength.Weak, a.Position, a, ContactPriority.Hostile, 1)),
            Hash(k => k.Hurt(a, melee: false, clock: 0)),
            Hash(k => k.Post(ContactKind.Glimpse, ContactStrength.Weak, a.Position, null, ContactPriority.Hostile, 0)),
            Hash(k => k.Clear()),
        };
        Assert.Equal(hashes.Length, hashes.Distinct().Count());
        Assert.Equal(Hash(_ => { }), Hash(_ => { }));
    }
}
```

Create `tests/OniNextgen.Formats.Tests/Simulation/AiAlertTests.cs`:
```csharp
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using A = OniNextgen.Formats.Templates.CharacterAlert;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Alert (ai.md §2.3): the alert level, raised by contact kinds and decaying slowly on the job.</summary>
public class AiAlertTests
{
    private static readonly AiTimers Timers = AiTimers.From(OnccAi.Default);

    [Fact]
    public void Kinds_raise_the_alert_to_their_level()
    {
        var expected = new Dictionary<ContactKind, A>
        {
            [ContactKind.UnimportantSound] = A.Lull, [ContactKind.InterestingSound] = A.Low, [ContactKind.DangerSound] = A.Medium,
            [ContactKind.MeleeSound] = A.Medium, [ContactKind.GunshotSound] = A.High, [ContactKind.Glimpse] = A.Low,
            [ContactKind.Sight] = A.Combat, [ContactKind.HitMelee] = A.Combat, [ContactKind.HitGun] = A.Combat,
            [ContactKind.Alarm] = A.High, [ContactKind.Forced] = A.Combat,
        };
        Assert.Equal(Enum.GetValues<ContactKind>().Length, expected.Count);
        foreach (var (kind, level) in expected)
        {
            Assert.Equal(level, AiAlert.For(kind));
            var alert = new AiAlert(A.Lull, A.Lull, Timers);
            Assert.Equal(level > A.Lull, alert.Raise(AiAlert.For(kind), 7));
            Assert.Equal(level, alert.Level);
        }
    }

    [Fact]
    public void Alert_never_rises_by_a_lower_kind()
    {
        var alert = new AiAlert(A.Low, A.Low, Timers);
        Assert.Equal((A.Low, 0, -1), (alert.Level, alert.ChangedAt, alert.FirstAlertedAt));
        Assert.True(alert.Raise(A.High, 10));
        Assert.Equal((A.High, 10, 10), (alert.Level, alert.ChangedAt, alert.FirstAlertedAt));
        Assert.False(alert.Raise(A.Low, 20));
        Assert.False(alert.Raise(A.High, 30));      // the same level: no rise (but the decay restarts)
        Assert.Equal((A.High, 10, 10), (alert.Level, alert.ChangedAt, alert.FirstAlertedAt));
        Assert.True(alert.Raise(A.Combat, 40));
        Assert.Equal((A.Combat, 40, 10), (alert.Level, alert.ChangedAt, alert.FirstAlertedAt));   // first alerted stays
    }

    /// <summary>Steps <paramref name="alert"/> on its job from <paramref name="from"/> until its level changes; the clock then.</summary>
    private static int StepUntilChange(AiAlert alert, int from, bool onJob = true, int limit = 100000)
    {
        var level = alert.Level;
        for (int clock = from; clock < from + limit; clock++)
        {
            alert.Step(clock, onJob);
            if (alert.Level != level) return clock;
        }
        return -1;
    }

    [Fact]
    public void Alert_decays_high_to_medium_after_3600_medium_to_low_after_18000_low_to_lull_after_36000()
    {
        var alert = new AiAlert(A.Lull, A.Lull, Timers);
        alert.Raise(A.High, 0);
        Assert.Equal(3600, StepUntilChange(alert, 1));
        Assert.Equal((A.Medium, 3600, 0), (alert.Level, alert.ChangedAt, alert.FirstAlertedAt));
        Assert.Equal(3600 + 18000, StepUntilChange(alert, 3601));
        Assert.Equal((A.Low, -1), (alert.Level, alert.FirstAlertedAt));   // below medium: startles again later
        Assert.Equal(3600 + 18000 + 36000, StepUntilChange(alert, 3601 + 18000));
        Assert.Equal(A.Lull, alert.Level);
        Assert.Equal(-1, StepUntilChange(alert, 60000, limit: 50000));   // nothing below lull
    }

    [Fact]
    public void Alert_never_decays_below_the_minimum()
    {
        var alert = new AiAlert(A.Low, A.Medium, Timers);
        Assert.Equal(A.Low, alert.Level);   // an initial level below the minimum is kept
        alert.Raise(A.High, 0);
        Assert.Equal(3600, StepUntilChange(alert, 1));
        Assert.Equal(A.Medium, alert.Level);
        Assert.Equal(-1, StepUntilChange(alert, 3601, limit: 60000));
    }

    [Fact]
    public void Alert_decays_only_on_the_job_and_combat_becomes_high_after_the_fight()
    {
        var alert = new AiAlert(A.Low, A.Low, Timers);
        alert.Raise(A.Combat, 0);
        Assert.Equal(-1, StepUntilChange(alert, 1, onJob: false, limit: 50000));   // fighting, pursuing: no decay [L]
        alert.LeaveCombat(50001);
        Assert.Equal((A.High, 50001), (alert.Level, alert.ChangedAt));
        alert.LeaveCombat(50002);                                                    // only from combat
        Assert.Equal((A.High, 50001), (alert.Level, alert.ChangedAt));

        // The decay counts only ticks on the job: 3000 on it, 1000 away, 600 more on it.
        for (int clock = 50002; clock < 53002; clock++) alert.Step(clock, onJob: true);
        for (int clock = 53002; clock < 54002; clock++) alert.Step(clock, onJob: false);
        Assert.Equal(A.High, alert.Level);
        Assert.Equal(54601, StepUntilChange(alert, 54002));
        Assert.Equal(A.Medium, alert.Level);

        // A combat level met on the job (a script set it) decays on the high timer.
        var set = new AiAlert(A.Lull, A.Lull, Timers);
        set.Set(A.Combat, 0);
        Assert.Equal(3600, StepUntilChange(set, 1));
        Assert.Equal(A.High, set.Level);
    }

    [Fact]
    public void Set_alert_sets_any_level_and_decay_stops_at_the_minimum()
    {
        // ai2_setalert raises or lowers to the named level, even below the minimum [L]; the alert never decays below
        // the minimum, and does not rise back to it by itself.
        var alert = new AiAlert(A.Medium, A.Medium, Timers);
        alert.Set(A.High, 5);
        Assert.Equal((A.High, 5, 5), (alert.Level, alert.ChangedAt, alert.FirstAlertedAt));
        alert.Set(A.Lull, 9);
        Assert.Equal((A.Lull, 9, -1), (alert.Level, alert.ChangedAt, alert.FirstAlertedAt));
        Assert.Equal(-1, StepUntilChange(alert, 10, limit: 40000));
        alert.Set(A.Lull, 11);
        Assert.Equal(9, alert.ChangedAt);    // no change
        alert.Set(A.High, 20);
        Assert.Equal(20 + 3600, StepUntilChange(alert, 21));
        Assert.Equal(A.Medium, alert.Level);
        Assert.Equal(-1, StepUntilChange(alert, 3621, limit: 40000));
    }

    [Fact]
    public void Alert_hash_changes_with_level_and_timers()
    {
        ulong Hash(Action<AiAlert> change)
        {
            var a = new AiAlert(A.Low, A.Low, Timers);
            change(a);
            var h = new StateHasher();
            a.Hash(h);
            return h.Value;
        }
        var hashes = new[]
        {
            Hash(_ => { }), Hash(a => a.Raise(A.Medium, 0)), Hash(a => a.Raise(A.Medium, 1)), Hash(a => a.Raise(A.High, 1)),
            Hash(a => { a.Raise(A.High, 1); a.Step(2, true); }),
        };
        Assert.Equal(hashes.Length, hashes.Distinct().Count());
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~AiKnowledgeTests|FullyQualifiedName~AiAlertTests"`
Expected: FAIL: the build stops with `error CS0246: The type or namespace name 'AiTimers' could not be found` (and
`AiAlert`, `AiKnowledge`, the enums).

- [ ] **Step 3: Knowledge**

Create `src/OniNextgen.Simulation/Ai/AiKnowledge.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>How sure an AI is about a contact (R-Knowledge): dead (its character died) &lt; forgotten &lt; weak &lt; strong &lt; definite.</summary>
public enum ContactStrength { Dead, Forgotten, Weak, Strong, Definite }

/// <summary>What told an AI about a contact (R-Knowledge; the noise types, the two sightings, the hits, an alarm, a script's order).</summary>
public enum ContactKind
{
    UnimportantSound, InterestingSound, DangerSound, MeleeSound, GunshotSound, Glimpse, Sight, HitMelee, HitGun, Alarm, Forced,
}

/// <summary>How much a contact matters (R-Knowledge): friendly &lt; hostile &lt; hostile that threatens us &lt; a forced target.</summary>
public enum ContactPriority { Friendly, Hostile, HostileThreat, Forced }

/// <summary>
/// What an AI knows about one character, or (<see cref="Character"/> null) about the source of sounds without a cause
/// (R-Knowledge, ai.md §2.3). Times are on the AI's clock.
/// </summary>
public sealed class AiContact
{
    internal AiContact(Fighter? character, int clock)
    {
        Character = character;
        FirstPostedAt = clock;
    }

    /// <summary>The character, null for the anonymous sound contact.</summary>
    public Fighter? Character { get; }

    /// <summary>Where it was last perceived (the cause's position for a heard noise).</summary>
    public Vector3 LastKnown { get; internal set; }

    public ContactStrength Strength { get; internal set; } = ContactStrength.Forgotten;

    /// <summary>The highest strength it ever had.</summary>
    public ContactStrength Highest { get; internal set; } = ContactStrength.Forgotten;

    /// <summary>What told the AI about it last.</summary>
    public ContactKind Kind { get; internal set; }

    public ContactPriority Priority { get; internal set; }

    /// <summary>When the strength was last set or refreshed (its decay counts from here).</summary>
    public int ChangedAt { get; internal set; }

    public int FirstPostedAt { get; }

    /// <summary>It was ever a definite contact (sight, a hit in melee, a close fight, a forced target).</summary>
    public bool EverDefinite { get; internal set; }

    /// <summary>It hurt the AI (a hit was posted), and when last.</summary>
    public bool HurtUs { get; internal set; }

    public int HurtAt { get; internal set; } = -1;
}

/// <summary>The class's memory and alert-decay timers in ticks (ONCC; ai.md §1.2: OniSplit's HostileThreat and FriendlyThreat timers).</summary>
public sealed record AiTimers(int ContactDefinite, int ContactStrong, int ContactWeak, int AlertHigh, int AlertMedium, int AlertLow)
{
    public static AiTimers From(OnccAi ai) => new(ai.ContactDefiniteTicks, ai.ContactStrongTicks, ai.ContactWeakTicks,
        ai.AlertHighTicks, ai.AlertMediumTicks, ai.AlertLowTicks);
}

/// <summary>
/// R-Knowledge (ai.md §2.3): an AI's contacts, one per character plus one anonymous contact for sounds without a cause
/// (the original keeps a single one [L]). A post never lowers a contact's strength; an equal or stronger post refreshes
/// its decay timer; every post moves its last known position and kind and can only raise its priority; a hit marks it as
/// having hurt us and makes it a threat. Unless the AI is omniscient, a contact decays one step after the class timer of
/// its strength without a refresh (definite → strong after 180, strong → weak after 900, weak → forgotten after 3600 for
/// every class of levels 1–4), checked every tick (the original checks every 60 ticks of game time, so its decays land
/// up to 59 ticks later [L]). A dead character's contact becomes <see cref="ContactStrength.Dead"/>, omniscient or not.
/// Forgotten and dead contacts are kept (the AI has met them). <see cref="Contacts"/> is sorted by priority, strength,
/// hurt-us (all descending), then the character's <see cref="Fighter.Id"/> (the anonymous contact last), then age.
/// </summary>
public sealed class AiKnowledge
{
    /// <summary>A melee or gunshot noise this close to the hearer's eye is a definite contact [L].</summary>
    public const float DefiniteSoundDistance = 40;

    private readonly AiTimers _timers;
    private readonly bool _omniscient;
    private readonly List<AiContact> _contacts = new();

    public AiKnowledge(AiTimers timers, bool omniscient)
    {
        _timers = timers;
        _omniscient = omniscient;
    }

    public IReadOnlyList<AiContact> Contacts => _contacts;

    /// <summary>The most important contact, null when it knows nobody.</summary>
    public AiContact? Top => _contacts.Count > 0 ? _contacts[0] : null;

    /// <summary>The contact on <paramref name="character"/> (null: the anonymous one), null when there is none.</summary>
    public AiContact? Find(Fighter? character)
    {
        foreach (var c in _contacts)
            if (c.Character == character) return c;
        return null;
    }

    /// <summary>New knowledge about <paramref name="character"/> (null: a sound without a cause) at <paramref name="at"/>.</summary>
    public AiContact Post(ContactKind kind, ContactStrength strength, Vector3 at, Fighter? character, ContactPriority priority, int clock)
    {
        var c = Find(character);
        if (c is null)
        {
            c = new AiContact(character, clock) { Priority = priority };
            _contacts.Add(c);
        }
        if (priority > c.Priority) c.Priority = priority;
        c.Kind = kind;
        c.LastKnown = at;
        if (strength > c.Highest) c.Highest = strength;
        if (strength >= c.Strength)
        {
            c.Strength = strength;
            c.ChangedAt = clock;
        }
        if (strength == ContactStrength.Definite) c.EverDefinite = true;
        if (kind is ContactKind.HitMelee or ContactKind.HitGun)
        {
            c.HurtUs = true;
            c.HurtAt = clock;
            if (c.Priority < ContactPriority.HostileThreat) c.Priority = ContactPriority.HostileThreat;
        }
        Sort();
        return c;
    }

    /// <summary>Being hit by <paramref name="attacker"/>: a definite (melee) or strong (gun) contact at its position [L].</summary>
    public AiContact Hurt(Fighter attacker, bool melee, int clock) =>
        Post(melee ? ContactKind.HitMelee : ContactKind.HitGun, melee ? ContactStrength.Definite : ContactStrength.Strong,
            attacker.Position, attacker, ContactPriority.HostileThreat, clock);

    /// <summary>Decay to <paramref name="clock"/>: dead characters' contacts die, others weaken on their timers.</summary>
    public void Step(int clock)
    {
        bool changed = false;
        foreach (var c in _contacts)
        {
            if (c.Strength <= ContactStrength.Forgotten) continue;
            if (c.Character is { Alive: false })
            {
                c.Strength = ContactStrength.Dead;
                c.ChangedAt = clock;
                changed = true;
            }
            else if (!_omniscient && clock - c.ChangedAt >= Timer(c.Strength))
            {
                c.Strength--;
                c.ChangedAt = clock;
                changed = true;
            }
        }
        if (changed) Sort();
    }

    /// <summary>The character left the world: its contact is dropped.</summary>
    public void Remove(Fighter character)
    {
        int i = _contacts.FindIndex(c => c.Character == character);
        if (i >= 0) _contacts.RemoveAt(i);
    }

    public void Clear() => _contacts.Clear();

    public void Hash(StateHasher hasher)
    {
        hasher.Add(_contacts.Count);
        foreach (var c in _contacts)
        {
            hasher.Add(c.Character?.Id ?? -1);
            hasher.Add(c.LastKnown);
            hasher.Add((int)c.Strength);
            hasher.Add((int)c.Highest);
            hasher.Add((int)c.Kind);
            hasher.Add((int)c.Priority);
            hasher.Add(c.ChangedAt);
            hasher.Add(c.FirstPostedAt);
            hasher.Add(c.EverDefinite ? 1 : 0);
            hasher.Add(c.HurtUs ? 1 : 0);
            hasher.Add(c.HurtAt);
        }
    }

    private int Timer(ContactStrength strength) => strength switch
    {
        ContactStrength.Definite => _timers.ContactDefinite,
        ContactStrength.Strong => _timers.ContactStrong,
        _ => _timers.ContactWeak,
    };

    private void Sort() => _contacts.Sort(static (a, b) =>
    {
        int r = b.Priority.CompareTo(a.Priority);
        if (r == 0) r = b.Strength.CompareTo(a.Strength);
        if (r == 0) r = b.HurtUs.CompareTo(a.HurtUs);
        if (r == 0) r = (a.Character?.Id ?? int.MaxValue).CompareTo(b.Character?.Id ?? int.MaxValue);
        if (r == 0) r = a.FirstPostedAt.CompareTo(b.FirstPostedAt);
        return r;
    });
}
```

- [ ] **Step 4: Alert**

Create `src/OniNextgen.Simulation/Ai/AiAlert.cs`:
```csharp
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// R-Alert (ai.md §2.3): an AI's alert level (lull &lt; low &lt; medium &lt; high &lt; combat). New knowledge raises it to its
/// kind's level (<see cref="For"/>); a raise to the same level restarts the decay. It decays one step after the class's
/// timer (high → medium 3600, medium → low 18000, low → lull 36000; combat decays on the high timer) counted only on
/// ticks the AI spends on its job (idle or patrolling, not locked in): the original decays it only in those states [L].
/// It never decays below the CHAR minimum; a script may set any level, even below it (<see cref="Set"/>) [L]. Combat
/// becomes high when the fight ends (<see cref="LeaveCombat"/>) [L]. <see cref="FirstAlertedAt"/> is when it first rose
/// to medium or more since it was last below medium (the startle window counts from it [L]; −1 while below medium or
/// before any rise). Every change restarts the decay. Times are on the AI's clock.
/// </summary>
public sealed class AiAlert
{
    private readonly CharacterAlert _minimum;
    private readonly AiTimers _timers;

    public AiAlert(CharacterAlert initial, CharacterAlert minimum, AiTimers timers)
    {
        Level = initial;
        _minimum = minimum;
        _timers = timers;
    }

    public CharacterAlert Level { get; private set; }

    /// <summary>When the level last changed.</summary>
    public int ChangedAt { get; private set; }

    /// <summary>When it first rose to medium or more since it was last below medium; −1 while below medium or before any rise.</summary>
    public int FirstAlertedAt { get; private set; } = -1;

    /// <summary>Ticks on the job counted towards the next decay step.</summary>
    public int DecayTicks { get; private set; }

    /// <summary>The level a kind of knowledge raises the alert to [L].</summary>
    public static CharacterAlert For(ContactKind kind) => kind switch
    {
        ContactKind.UnimportantSound => CharacterAlert.Lull,
        ContactKind.InterestingSound or ContactKind.Glimpse => CharacterAlert.Low,
        ContactKind.DangerSound or ContactKind.MeleeSound => CharacterAlert.Medium,
        ContactKind.GunshotSound or ContactKind.Alarm => CharacterAlert.High,
        _ => CharacterAlert.Combat,
    };

    /// <summary>Raises the level to <paramref name="to"/> unless it is higher; true when it rose.</summary>
    public bool Raise(CharacterAlert to, int clock)
    {
        if (to < Level) return false;
        DecayTicks = 0;
        if (to == Level) return false;
        Change(to, clock);
        return true;
    }

    /// <summary><c>ai2_setalert</c>: the level becomes <paramref name="to"/>, up or down.</summary>
    public void Set(CharacterAlert to, int clock)
    {
        DecayTicks = 0;
        if (to != Level) Change(to, clock);
    }

    /// <summary>The fight ended: a combat level becomes high.</summary>
    public void LeaveCombat(int clock)
    {
        if (Level != CharacterAlert.Combat) return;
        DecayTicks = 0;
        Change(CharacterAlert.High, clock);
    }

    /// <summary>One tick of the AI's clock; the level decays only while <paramref name="onJob"/>.</summary>
    public void Step(int clock, bool onJob)
    {
        if (!onJob || Level <= _minimum) return;
        int timer = Level switch
        {
            CharacterAlert.Medium => _timers.AlertMedium,
            CharacterAlert.Low => _timers.AlertLow,
            _ => _timers.AlertHigh,
        };
        if (timer <= 0) return;
        if (++DecayTicks < timer) return;
        DecayTicks = 0;
        Change(Level - 1, clock);
    }

    public void Hash(StateHasher hasher)
    {
        hasher.Add((int)Level);
        hasher.Add(ChangedAt);
        hasher.Add(FirstAlertedAt);
        hasher.Add(DecayTicks);
    }

    private void Change(CharacterAlert to, int clock)
    {
        if (to < CharacterAlert.Medium) FirstAlertedAt = -1;
        else if (to > Level && FirstAlertedAt < 0) FirstAlertedAt = clock;
        Level = to;
        ChangedAt = clock;
    }
}
```

- [ ] **Step 5: Record the as-built rules in ai.md**

In `docs/formats/ai.md` §2.3, insert before the paragraph that starts `A friendly or neutral contact only draws a lazy glance.`:
```markdown
As built (5b-1, `AiKnowledge`, `AiAlert`): contacts decay on the AI's clock and are checked every tick (the original
checks every 60 ticks of game time, so its decays land up to 59 ticks later [L]); there is one anonymous contact for
sounds without a cause, as in the original [L]; forgotten and dead contacts stay in the list. The alert decays only on
ticks the AI spends on its job (idle or patrolling, not locked in a path), as the original's decay runs only in those
states [L]; a raise to the same level restarts it; combat becomes high when the fight ends; `ai2_setalert` may set any
level, even below the CHAR minimum [L] (the decay then stays where it is).

```

- [ ] **Step 6: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~AiKnowledgeTests|FullyQualifiedName~AiAlertTests"`
Expected: PASS: 16 passed (9 `AiKnowledgeTests`, 7 `AiAlertTests`).

- [ ] **Step 7: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 1288 passed and 197 skipped without the data; 1485 passed and none skipped with it; the game builds with 0
errors and 0 warnings (no behaviour change: nothing uses the new classes yet).

- [ ] **Step 8: Commit**

```bash
git add src/OniNextgen.Simulation/Ai/AiKnowledge.cs \
  src/OniNextgen.Simulation/Ai/AiAlert.cs \
  docs/formats/ai.md \
  tests/OniNextgen.Formats.Tests/Simulation/AiKnowledgeTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/AiAlertTests.cs
git commit -m "AI knowledge and alert: contacts, decay, priorities, the alert level" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

### Task 8: Hearing

R-Hearing with the interim rule (ruling "Interim hearing"): range = radius × the class's earshot acuity measured from
the noise to the hearer's feet; closed doors crossed by the segment to the eye pass only their allowed types and
lengthen the distance by their factor; the contacts a heard noise posts (on the cause: definite for melee/gunshot
within 40 units of the eye, else strong, at the cause's position, anonymous at the noise without a cause; on the
victim: strong, at the victim); and the per-hearer counter that promotes a run of 6 unimportant noises from one cause
to an interesting one (BSL variables `ai2_stopignoring_count` / `ai2_stopignoring_time`, registered by Task 9's
`AiSystem`). Nothing calls it yet (Task 9 does).

Measured while building this task ([L] read for behaviour; ai.md §2.2 gains an as-built paragraph):
- **A heard noise posts up to two contacts** [L]: on its cause (as the skeleton says) and a strong one on its second
  character (the victim of a hit, a throw, a shot; the shouting victim) at the victim's position. Without the second
  one a guard hearing its friend punch Konoko would only learn about its friend, and "a fight draws everyone within
  earshot" would not hold. So `Hear` returns `IReadOnlyList<HeardNoise>` (cause first, then victim; empty when unheard)
  instead of `HeardNoise?`. The hearer never gets a contact on itself; nobody gets one on a dead character [L]; a
  victim that is also the cause (a shout without a shooter) is posted once.
- The definite distance (40) is measured from the noise to the hearer's **eye**; the range from the noise to its
  **feet** [L]. `Reach` therefore takes the hearer (`Reach(AiNoise noise, Fighter hearer, IReadOnlyList<DoorState> doors)`),
  not only its eye: the effective distance is noise → feet times the factor of every closed door crossed by noise → eye.
  A closed door without a class stops every noise.
- **The 6-in-240 rule** in the original counts, per hearer and cause, consecutive unimportant noises whose gaps are
  under 240 ticks; the count is of gaps, so its promotion comes on the seventh noise, and any other contact on that
  character restarts the run [L]. Ours (`UnimportantCounter`) promotes the sixth noise of a run whose noises are each
  within `ticks` of the previous one, then restarts the run; other contacts do not restart it.
- **Unimportant noises in the original are not ignored** [L]: each one heard posts a *strong* contact of kind
  UnimportantSound (alert Lull), and an idle AI at Low alert then enters pursuit with a 30-tick glance at a hostile's
  footstep. `Hear` reports unimportant noises like the others (kind `UnimportantSound`); whether 5b-1 keeps the skeleton's
  "ignored unless promoted" or the original's glance is Task 9's decision (its tests `An_unimportant_noise_alone_does_nothing`
  and `A_guard_facing_away_does_not_notice_Konoko_walking_up_to_30_units_behind` follow the skeleton).
- `DoorTests.World` becomes `internal` and `DoorTests.Door` gains `float z = 40` so hearing tests build doors in a row.

**Files:**
- Create: `src/OniNextgen.Simulation/Ai/AiHearing.cs`
- Modify: `src/OniNextgen.Simulation/Level/Doors.cs` (`DoorState.Closed`, `DoorState.Crosses`, `DoorState.CrossMargin`), `docs/formats/ai.md` (§2.2: hearing as built)
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/AiHearingTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Simulation/DoorTests.cs` (`Door(…, z)`, `World` internal, two tests)

**Interfaces:**
- Consumes: Task 3 `AiSoundType`, `DoorClass.Passes`, `DoorClass.AiSoundDistanceFactor` (multiply the distance; null = the door stops the noise); Task 5 `AiNoise`, `AiNoiseSource`; Task 6 `AiVision.Eye`; Task 7 `ContactKind`, `ContactStrength`, `AiKnowledge.DefiniteSoundDistance`; `DoorState` (`Phase`, `Blocking`, `BoundsMin/Max`, `Door.Class`), `StateHasher`, `DoorTests.Door`/`World`, `CombatDriver`.
- Produces (namespace `OniNextgen.Simulation`):
  - `bool DoorState.Closed` (phase Closed, or Opening/Closing while `Blocking`), `bool DoorState.Crosses(Vector3 from, Vector3 to)` (segment against the box of the door's quads inflated by `DoorState.CrossMargin` = 1; false without quads).
  - `readonly record struct HeardNoise(AiNoise Noise, ContactKind Kind, ContactStrength Strength, Vector3 Where, Fighter? About)`.
  - `static class AiHearing` — `ContactKind KindOf(AiSoundType type)`; `float? Reach(AiNoise noise, Fighter hearer, IReadOnlyList<DoorState> doors)` (amended in Task 8: takes the hearer); `IReadOnlyList<HeardNoise> Hear(AiNoise noise, Fighter hearer, float acuity, IReadOnlyList<DoorState> doors)` (amended in Task 8: up to two contacts, cause then victim).
  - `sealed class UnimportantCounter` — `const int DefaultCount = 6, DefaultTicks = 240`; `bool Count(Fighter? cause, int clock, int count, int ticks)` (true on the noise that makes a run of `count`, each within `ticks` of the previous; then the run restarts); `void Hash(StateHasher hasher)`.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/AiHearingTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// R-Hearing with the interim rule (ruling "Interim hearing", ai.md §2.2): range × acuity from the noise to the feet,
/// closed doors on the way to the eye, contact strength and place, the 6-in-240 promotion of unimportant noises.
/// </summary>
public class AiHearingTests
{
    private static readonly IBrain Idle = new DelegateBrain((_, _) => CombatIntent.None);

    private static AiNoise Noise(AiSoundType type, Vector3 at, float radius, Fighter? cause = null, Fighter? victim = null,
        AiNoiseSource source = AiNoiseSource.Script) => new(type, at, radius, cause, victim, 0, source);

    /// <summary>Konoko at the origin and a guard <paramref name="distance"/> ahead (+Z) on a flat floor, no doors.</summary>
    private static (CombatDriver D, Fighter Konoko, Fighter Guard) Pair(float distance, ICollisionWorld? level = null)
    {
        var d = new CombatDriver(level);
        var k = d.Add(Vector3.Zero, 0);
        var g = d.Add(new Vector3(0, 0, distance), MathF.PI, team: Teams.Syndicate);
        d.Run(1);
        return (d, k, g);
    }

    private static readonly IReadOnlyList<DoorState> NoDoors = Array.Empty<DoorState>();

    [Fact]
    public void A_walk_at_30_is_not_heard_and_at_20_is()
    {
        var (_, k, far) = Pair(30);
        Assert.Empty(AiHearing.Hear(Noise(AiSoundType.Unimportant, k.Position, 25, k, source: AiNoiseSource.Footstep), far, 1, NoDoors));
        Assert.Equal(30f, AiHearing.Reach(Noise(AiSoundType.Unimportant, k.Position, 25, k), far, NoDoors));

        var (_, k2, near) = Pair(20);
        var heard = Assert.Single(AiHearing.Hear(Noise(AiSoundType.Unimportant, k2.Position, 25, k2), near, 1, NoDoors));
        Assert.Equal((ContactKind.UnimportantSound, ContactStrength.Strong, k2), (heard.Kind, heard.Strength, heard.About));
    }

    [Fact]
    public void Acuity_multiplies_the_radius()
    {
        var (_, k, g) = Pair(30);
        var walk = Noise(AiSoundType.Unimportant, k.Position, 25, k);
        Assert.Single(AiHearing.Hear(walk, g, 2, NoDoors));      // 50
        Assert.Single(AiHearing.Hear(walk, g, 1.2f, NoDoors));   // 30
        Assert.Empty(AiHearing.Hear(walk, g, 1, NoDoors));
        var (_, k2, g2) = Pair(20);
        Assert.Empty(AiHearing.Hear(Noise(AiSoundType.Unimportant, k2.Position, 25, k2), g2, 0.5f, NoDoors));   // 12.5
    }

    [Fact]
    public void Walls_do_not_block_in_5b_1()
    {
        var wall = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 9), new Vector3(50, 60, 11));
        var (_, k, g) = Pair(20, wall);
        Assert.NotNull(wall.Cast(AiVision.Eye(k), AiVision.Eye(g)));
        Assert.Single(AiHearing.Hear(Noise(AiSoundType.Unimportant, k.Position, 25, k), g, 1, NoDoors));
    }

    /// <summary>
    /// The door world of <see cref="DoorTests"/> (Konoko at the origin, the doors' 20 × 30 quads across x −10..10), a
    /// guard at (0, 0, <paramref name="guardZ"/>) facing −Z.
    /// </summary>
    private static (LevelWorld World, Fighter Konoko, Fighter Guard) DoorWorld(float guardZ, params LevelDoor[] doors)
    {
        var world = DoorTests.World(null, doors);
        var guard = world.Combat.Spawn(CombatDriver.Konoko, new Vector3(0, 0, guardZ), MathF.PI, Idle, Teams.Syndicate);
        world.Step();
        return (world, world.Player!, guard);
    }

    [Fact]
    public void A_closed_door_stops_footsteps_and_melee()
    {
        var (world, k, g) = DoorWorld(80, DoorTests.Door(1));
        var doors = world.Doors.All;
        Assert.True(doors[0].Closed);
        var at = new Vector3(0, 0, 60);
        foreach (var type in new[] { AiSoundType.Unimportant, AiSoundType.Interesting, AiSoundType.Danger, AiSoundType.Melee })
        {
            Assert.Null(AiHearing.Reach(Noise(type, k.Position, 1000, k), g, doors));
            Assert.Empty(AiHearing.Hear(Noise(type, k.Position, 1000, k), g, 1, doors));
            Assert.Single(AiHearing.Hear(Noise(type, at, 1000), g, 1, doors));          // on the guard's side
        }
        Assert.Equal(80f * 2, AiHearing.Reach(Noise(AiSoundType.Gunshot, k.Position, 1000, k), g, doors));
    }

    [Fact]
    public void A_closed_door_passes_a_300_gunshot_within_150()
    {
        var (world, _, g) = DoorWorld(80, DoorTests.Door(1));
        var doors = world.Doors.All;
        Assert.Equal(2f, doors[0].Door.Class!.AiSoundDistanceFactor);   // attenuation 0.5
        Assert.Single(AiHearing.Hear(Noise(AiSoundType.Gunshot, new Vector3(0, 0, 80 - 149), 300), g, 1, doors));
        Assert.Empty(AiHearing.Hear(Noise(AiSoundType.Gunshot, new Vector3(0, 0, 80 - 151), 300), g, 1, doors));
    }

    [Fact]
    public void Two_closed_doors_quarter_the_reach()
    {
        var (world, _, g) = DoorWorld(100, DoorTests.Door(1), DoorTests.Door(2, z: 60));
        var doors = world.Doors.All;
        Assert.All(doors, d => Assert.True(d.Closed));
        Assert.Equal(74f * 4, AiHearing.Reach(Noise(AiSoundType.Gunshot, new Vector3(0, 0, 26), 300), g, doors));
        Assert.Single(AiHearing.Hear(Noise(AiSoundType.Gunshot, new Vector3(0, 0, 26), 300), g, 1, doors));
        Assert.Empty(AiHearing.Hear(Noise(AiSoundType.Gunshot, new Vector3(0, 0, 24), 300), g, 1, doors));
        Assert.Equal(50f * 2, AiHearing.Reach(Noise(AiSoundType.Gunshot, new Vector3(0, 0, 50), 300), g, doors));   // one door
    }

    [Fact]
    public void An_open_or_opening_unblocking_door_passes_everything()
    {
        var (world, k, g) = DoorWorld(80, DoorTests.Door(1));
        var doors = world.Doors.All;
        var step = Noise(AiSoundType.Unimportant, k.Position, 100, k);
        Assert.Empty(AiHearing.Hear(step, g, 1, doors));
        world.Scripts.Execute("door_open 1");
        for (int i = 0; i < 10; i++) world.Step();
        Assert.Equal((DoorPhase.Opening, true), (doors[0].Phase, doors[0].Closed));   // still blocking
        Assert.Empty(AiHearing.Hear(step, g, 1, doors));
        for (int i = 0; i < 15; i++) world.Step();
        Assert.Equal((DoorPhase.Opening, false), (doors[0].Phase, doors[0].Closed));
        Assert.Equal(80f, AiHearing.Reach(step, g, doors));
        for (int i = 0; i < 30; i++) world.Step();
        Assert.Equal(DoorPhase.Open, doors[0].Phase);
        Assert.Single(AiHearing.Hear(step, g, 1, doors));
    }

    [Fact]
    public void Melee_or_gunshot_within_40_is_definite_and_otherwise_strong()
    {
        var (_, k, g) = Pair(100);
        var eye = AiVision.Eye(g);
        ContactStrength Strength(AiSoundType type, float fromEye) =>
            Assert.Single(AiHearing.Hear(Noise(type, eye - new Vector3(0, 0, fromEye), 150, k), g, 1, NoDoors)).Strength;
        Assert.Equal(ContactStrength.Definite, Strength(AiSoundType.Melee, 39));
        Assert.Equal(ContactStrength.Definite, Strength(AiSoundType.Gunshot, 39));
        Assert.Equal(ContactStrength.Strong, Strength(AiSoundType.Melee, 41));
        Assert.Equal(ContactStrength.Strong, Strength(AiSoundType.Gunshot, 41));
        Assert.Equal(ContactStrength.Strong, Strength(AiSoundType.Danger, 10));
        Assert.Equal(ContactStrength.Strong, Strength(AiSoundType.Interesting, 10));
        Assert.Equal(40f, AiKnowledge.DefiniteSoundDistance);
    }

    [Fact]
    public void A_noise_with_a_cause_is_placed_at_the_cause()
    {
        var (_, k, g) = Pair(100);
        var heard = Assert.Single(AiHearing.Hear(Noise(AiSoundType.Danger, new Vector3(0, 0, 60), 80, k, source: AiNoiseSource.Impact), g, 1, NoDoors));
        Assert.Equal((k, k.Position, ContactKind.DangerSound), (heard.About, heard.Where, heard.Kind));
        Assert.Equal(new Vector3(0, 0, 60), heard.Noise.Position);

        // Without a cause (or with one that has left the world) the contact is anonymous, at the noise.
        var anonymous = Assert.Single(AiHearing.Hear(Noise(AiSoundType.Danger, new Vector3(0, 0, 60), 80), g, 1, NoDoors));
        Assert.Equal((null, new Vector3(0, 0, 60)), (anonymous.About, anonymous.Where));

        // A dead cause is not heard [L]; the hearer never hears itself.
        Assert.Empty(AiHearing.Hear(Noise(AiSoundType.Danger, g.Position, 80, g), g, 1, NoDoors));
        k.SetHealth(0);
        Assert.Empty(AiHearing.Hear(Noise(AiSoundType.Danger, new Vector3(0, 0, 60), 80, k), g, 1, NoDoors));
    }

    [Fact]
    public void A_shout_names_the_shooter_not_the_victim()
    {
        // The shot victim's shout (gunshot 120 at the victim, the shooter as cause): a friend of the victim hears a strong
        // contact on the shooter at the shooter's place, and a strong one on the victim [L].
        var d = new CombatDriver();
        var konoko = d.Add(Vector3.Zero, 0);
        var victim = d.Add(new Vector3(0, 0, 200), MathF.PI, team: Teams.Syndicate);
        var friend = d.Add(new Vector3(30, 0, 260), MathF.PI, team: Teams.Syndicate);
        d.Run(1);
        var shout = Noise(AiSoundType.Gunshot, victim.Position, 120, konoko, victim, AiNoiseSource.Shout);
        var heard = AiHearing.Hear(shout, friend, 1, NoDoors);
        Assert.Equal(new Fighter?[] { konoko, victim }, heard.Select(h => h.About));
        Assert.Equal((konoko.Position, ContactStrength.Strong, ContactKind.GunshotSound), (heard[0].Where, heard[0].Strength, heard[0].Kind));
        Assert.Equal((victim.Position, ContactStrength.Strong), (heard[1].Where, heard[1].Strength));

        // The victim itself does not hear its own name, only the cause.
        Assert.Equal(new Fighter?[] { konoko }, AiHearing.Hear(shout, victim, 1, NoDoors).Select(h => h.About));

        // A melee hit close to the hearer: definite on the attacker, strong on the victim.
        var hit = Noise(AiSoundType.Melee, AiVision.Eye(friend) + new Vector3(0, 0, -20), 150, konoko, victim, AiNoiseSource.MeleeHit);
        Assert.Equal(new[] { ContactStrength.Definite, ContactStrength.Strong }, AiHearing.Hear(hit, friend, 1, NoDoors).Select(h => h.Strength));
    }

    [Fact]
    public void Unimportant_noises_are_ignored_until_six_from_one_cause_within_240()
    {
        Assert.Equal((6, 240), (UnimportantCounter.DefaultCount, UnimportantCounter.DefaultTicks));
        var (_, k, _) = Pair(10);
        var counter = new UnimportantCounter();
        // Six noises, each within 240 ticks of the one before: the sixth is promoted, then the count restarts.
        Assert.Equal(new[] { false, false, false, false, false, true, false },
            new[] { 0, 239, 478, 700, 900, 1139, 1200 }.Select(c => counter.Count(k, c, 6, 240)).ToArray());

        // A gap of 240 restarts the count.
        var gap = new UnimportantCounter();
        Assert.Equal(new[] { false, false, false, false, false, false, false, false, false, false, true },
            new[] { 0, 10, 20, 30, 40, 280, 290, 300, 310, 320, 330 }.Select(c => gap.Count(k, c, 6, 240)).ToArray());

        // The BSL variables set other numbers.
        var three = new UnimportantCounter();
        Assert.Equal(new[] { false, false, true }, new[] { 0, 50, 99 }.Select(c => three.Count(k, c, 3, 100)).ToArray());
    }

    [Fact]
    public void The_count_is_per_cause()
    {
        var d = new CombatDriver();
        var a = d.Add(Vector3.Zero, 0);
        var b = d.Add(new Vector3(20, 0, 0), 0);
        var counter = new UnimportantCounter();
        var promoted = new List<string>();
        for (int i = 0; i < 6; i++)
        {
            if (counter.Count(a, i * 10, 6, 240)) promoted.Add($"a{i}");
            if (counter.Count(b, i * 10 + 5, 6, 240)) promoted.Add($"b{i}");
            if (i < 5 && counter.Count(null, i * 10 + 7, 6, 240)) promoted.Add($"anonymous{i}");
        }
        Assert.Equal(new[] { "a5", "b5" }, promoted);

        var h1 = new StateHasher();
        counter.Hash(h1);
        var h2 = new StateHasher();
        new UnimportantCounter().Hash(h2);
        Assert.NotEqual(h1.Value, h2.Value);
    }

    [Fact]
    public void Kinds_follow_the_ai_sound_types()
    {
        Assert.Equal(new[] { ContactKind.UnimportantSound, ContactKind.InterestingSound, ContactKind.DangerSound, ContactKind.MeleeSound, ContactKind.GunshotSound },
            Enum.GetValues<AiSoundType>().Select(AiHearing.KindOf).ToArray());
    }

    [Fact]
    public void A_storm_of_forty_noises_is_heard_once_per_hearer_in_a_stable_order()
    {
        // Review Focus 3: forty noises of one tick from three causes (footsteps, hits naming victims, shots, shouts,
        // anonymous impacts) and three hearers. Each hearer gets, per noise it hears, at most one contact per character,
        // in emission order; the same storm gives the same answer again.
        var d = new CombatDriver();
        var causes = Enumerable.Range(0, 3).Select(i => d.Add(new Vector3(40 * i, 0, 0), 0)).ToArray();
        var hearers = Enumerable.Range(0, 3).Select(i => d.Add(new Vector3(40 * i, 0, 120), MathF.PI, team: Teams.Syndicate)).ToArray();
        d.Run(1);
        var types = Enum.GetValues<AiSoundType>();
        var storm = Enumerable.Range(0, 40).Select(i =>
        {
            var cause = i % 7 == 6 ? null : causes[i % 3];
            var victim = i % 4 == 1 ? hearers[(i / 4) % 3] : null;
            return new AiNoise(types[i % types.Length], new Vector3(10 * (i % 9), 0, 3 * i), 60 + 10 * (i % 15), cause, victim, 7,
                (AiNoiseSource)(i % 11));
        }).ToArray();

        List<(int Noise, Fighter? About)> Run(Fighter hearer)
        {
            var result = new List<(int, Fighter?)>();
            for (int i = 0; i < storm.Length; i++)
            {
                var heard = AiHearing.Hear(storm[i], hearer, 1, NoDoors);
                Assert.Equal(heard.Count, heard.Select(h => h.About).Distinct().Count());
                Assert.All(heard, h => Assert.Equal(storm[i], h.Noise));
                Assert.DoesNotContain(hearer, heard.Select(h => h.About));
                result.AddRange(heard.Select(h => (i, h.About)));
            }
            return result;
        }
        int total = 0;
        foreach (var hearer in hearers)
        {
            var first = Run(hearer);
            Assert.Equal(first, Run(hearer));
            Assert.Equal(first.OrderBy(x => x.Noise).ToList(), first);
            total += first.Count;
        }
        Assert.InRange(total, 20, 120);
    }
}
```

In `tests/OniNextgen.Formats.Tests/Simulation/DoorTests.cs`, replace the `Door` helper (its doc comment and body) with:
```csharp
    /// <summary>
    /// Door <paramref name="id"/> (object 7000 + id) at (x, 0, z) facing +Z, radius 30, its panel at (x, 15, z); its
    /// quads are a 20 × 30 wall across the doorway in the plane z (default 40).
    /// </summary>
    internal static LevelDoor Door(int id, DoorFlags flags = DoorFlags.InDoorFrame, float x = 0, bool animated = true, float z = 40)
    {
        var obj = new DoorObject((uint)(7000 + id), new Vector3(x, 0, z), Vector3.Zero, "test_door", id, 0, flags,
            new Vector3(x, 16.5f, z), 900, "", "", Array.Empty<ObjectEvent>());
        var panel = new SceneryObject(id, $"object_door_{id}", SceneryFlags.InUse, 0, id, 0, 65535,
            Matrix4x4.CreateTranslation(x, 15, z), Array.Empty<SceneryMesh>(), null, Array.Empty<EnvParticle>());
        return new LevelDoor(obj, new DoorClass("test_door", animated ? Slide : null, "door2_shrt", "door2_shrt", 0.5f), panel, null);
    }
```
and in `World`, make it `internal` and let the door's box and quads follow its z:
```csharp
    internal static LevelWorld World(LevelWorldOptions? options = null, params LevelDoor[] doors)
    {
        var box = BoxCollisionWorld.Flat();
        var faces = new Dictionary<PieceKey, PieceFaces>();
        foreach (var d in doors)
        {
            float x = d.Object.Position.X, z = d.Object.Position.Z;
            box.AddPiece(Key(d), new Box(new Vector3(x - 10, 0, z - 0.5f), new Vector3(x + 10, 30, z + 0.5f)));
            var corners = new[] { new Vector3(x - 10, 0, z), new Vector3(x + 10, 0, z), new Vector3(x + 10, 30, z), new Vector3(x - 10, 30, z) };
```
(The rest of `World` is unchanged.) Then insert before the class's closing brace (after
`The_door_state_is_part_of_the_state_hash`, whose last lines are `Assert.NotEqual(a.StateHash(), b.StateHash());` and `    }`):
```csharp

    [Fact]
    public void Closed_means_shut_or_blocking()
    {
        // R-HearingInterim: a door counts as closed for noises while shut, or opening or closing while its panels still
        // fill the doorway (R-DoorBlock: frames below 25 and above 75 of the test slide).
        var world = World(null, Door(1));
        var state = world.Doors.All.Single();
        Assert.True(state.Closed);
        world.Scripts.Execute("door_open 1");
        Assert.Equal((DoorPhase.Opening, 0, true), (state.Phase, state.Frame, state.Closed));
        Steps(world, 24);
        Assert.Equal((24, true), (state.Frame, state.Closed));
        world.Step();
        Assert.Equal((25, false), (state.Frame, state.Closed));
        Steps(world, 25);
        Assert.Equal((DoorPhase.Open, false), (state.Phase, state.Closed));
        world.Scripts.Execute("door_close 1");
        Assert.Equal((DoorPhase.Closing, 50, false), (state.Phase, state.Frame, state.Closed));
        Steps(world, 26);
        Assert.Equal((76, true), (state.Frame, state.Closed));
        for (int i = 0; i < 30 && state.Phase != DoorPhase.Closed; i++)
        {
            world.Step();
            Assert.True(state.Closed);
        }
        Assert.Equal((DoorPhase.Closed, true), (state.Phase, state.Closed));
    }

    [Fact]
    public void Crosses_tests_the_inflated_bounds()
    {
        // The door's quads span x −10..10, y 0..30 in the plane z = 40; Crosses inflates that box by 1 unit.
        var state = World(null, Door(1)).Doors.All.Single();
        Assert.True(state.Crosses(new Vector3(0, 10, 0), new Vector3(0, 10, 80)));
        Assert.True(state.Crosses(new Vector3(0, 10, 80), new Vector3(0, 10, 0)));
        Assert.True(state.Crosses(new Vector3(10.5f, 30.5f, 0), new Vector3(10.5f, 30.5f, 80)));
        Assert.False(state.Crosses(new Vector3(11.5f, 10, 0), new Vector3(11.5f, 10, 80)));
        Assert.False(state.Crosses(new Vector3(0, 31.5f, 0), new Vector3(0, 31.5f, 80)));
        Assert.False(state.Crosses(new Vector3(0, 10, 0), new Vector3(0, 10, 38.5f)));
        Assert.True(state.Crosses(new Vector3(0, 10, 0), new Vector3(0, 10, 39.5f)));
        Assert.True(state.Crosses(new Vector3(-30, 10, 0), new Vector3(30, 10, 80)));   // diagonally through the middle
        Assert.False(state.Crosses(new Vector3(-30, 10, 0), new Vector3(-30, 10, 80)));  // beside the door: walls do not count
    }
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~AiHearingTests|FullyQualifiedName~DoorTests"`
Expected: FAIL: the build stops with `error CS0103: The name 'AiHearing' does not exist in the current context`,
`'UnimportantCounter' could not be found` and `'DoorState' does not contain a definition for 'Closed'` / `'Crosses'`.

- [ ] **Step 3: Closed doors and their crossing test**

In `src/OniNextgen.Simulation/Level/Doors.cs`, insert in `DoorState` before
`    /// <summary>Whether the panels at a frame of the class animation still fill the doorway (R-DoorBlock).</summary>`
(right after the `Blocking` property):
```csharp
    /// <summary>
    /// R-HearingInterim: the door is shut, or opening or closing while its panels still fill the doorway
    /// (<see cref="Blocking"/>); a noise crossing it passes only by the class's AI sound rules.
    /// </summary>
    public bool Closed => Phase == DoorPhase.Closed || Blocking;

    /// <summary>
    /// R-HearingInterim: whether the segment from <paramref name="from"/> to <paramref name="to"/> passes through the box
    /// of the door's quads inflated by <see cref="CrossMargin"/> on every side (false for a door without quads).
    /// </summary>
    public bool Crosses(Vector3 from, Vector3 to)
    {
        if (BoundsMin is not { } min || BoundsMax is not { } max) return false;
        min -= new Vector3(CrossMargin);
        max += new Vector3(CrossMargin);
        var d = to - from;
        float near = 0, far = 1;
        for (int axis = 0; axis < 3; axis++)
        {
            float o = axis switch { 0 => from.X, 1 => from.Y, _ => from.Z };
            float v = axis switch { 0 => d.X, 1 => d.Y, _ => d.Z };
            float lo = axis switch { 0 => min.X, 1 => min.Y, _ => min.Z };
            float hi = axis switch { 0 => max.X, 1 => max.Y, _ => max.Z };
            if (MathF.Abs(v) < 1e-12f)
            {
                if (o < lo || o > hi) return false;
                continue;
            }
            float t1 = (lo - o) / v, t2 = (hi - o) / v;
            if (t1 > t2) (t1, t2) = (t2, t1);
            near = MathF.Max(near, t1);
            far = MathF.Min(far, t2);
            if (near > far) return false;
        }
        return true;
    }

    /// <summary>How far <see cref="Crosses"/> inflates the box of the door's quads (Oni units).</summary>
    public const float CrossMargin = 1;
```

- [ ] **Step 4: Hearing**

Create `src/OniNextgen.Simulation/Ai/AiHearing.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// What a hearer made of a noise (R-Hearing): the contact it posts, of <see cref="Kind"/> and <see cref="Strength"/>, at
/// <see cref="Where"/>, about <see cref="About"/> (null: the anonymous sound contact).
/// </summary>
public readonly record struct HeardNoise(AiNoise Noise, ContactKind Kind, ContactStrength Strength, Vector3 Where, Fighter? About);

/// <summary>
/// R-Hearing with the interim rule (ruling "Interim hearing", ai.md §2.2; 5b-2 swaps in the room-graph path distance).
/// A noise reaches a hearer when the straight distance from the noise to its feet, multiplied by the distance factor of
/// every closed door (<see cref="DoorState.Closed"/>) the segment from the noise to its eye crosses, is at most the
/// noise's radius × the hearer's acuity; walls do not block. A closed door whose class does not let the noise's type
/// through (every door class of levels 1–4: gunshots only, at double length) stops it. A heard noise posts up to two
/// contacts [L]: on its cause at the cause's place (definite for a melee or gunshot noise within
/// <see cref="AiKnowledge.DefiniteSoundDistance"/> of the hearer's eye, else strong; anonymous at the noise when it has no
/// cause or the cause left the world), and a strong one on its second character (the victim) at the victim's place. The
/// hearer never posts a contact on itself, and nobody on a dead character [L]. Which of these contacts the AI then
/// cares about (hostility, ignore-player, the 6-in-240 promotion of unimportant noises, <see cref="UnimportantCounter"/>)
/// is the AI system's business.
/// </summary>
public static class AiHearing
{
    /// <summary>The contact kind of a noise type.</summary>
    public static ContactKind KindOf(AiSoundType type) => type switch
    {
        AiSoundType.Unimportant => ContactKind.UnimportantSound,
        AiSoundType.Interesting => ContactKind.InterestingSound,
        AiSoundType.Danger => ContactKind.DangerSound,
        AiSoundType.Melee => ContactKind.MeleeSound,
        _ => ContactKind.GunshotSound,
    };

    /// <summary>
    /// The noise's effective distance to <paramref name="hearer"/>: from the noise to its feet, times the distance factor
    /// of each closed door between the noise and its eye; null when such a door stops the noise.
    /// </summary>
    public static float? Reach(AiNoise noise, Fighter hearer, IReadOnlyList<DoorState> doors)
    {
        float distance = Vector3.Distance(noise.Position, hearer.Position);
        var eye = AiVision.Eye(hearer);
        foreach (var door in doors)
        {
            if (!door.Closed || !door.Crosses(noise.Position, eye)) continue;
            if (door.Door.Class is not { } doorClass || !doorClass.Passes(noise.Type)) return null;
            if (doorClass.AiSoundDistanceFactor is not { } factor) return null;
            distance *= factor;
        }
        return distance;
    }

    /// <summary>The contacts <paramref name="hearer"/> (of acuity <paramref name="acuity"/>) gets from the noise, cause first; empty when unheard.</summary>
    public static IReadOnlyList<HeardNoise> Hear(AiNoise noise, Fighter hearer, float acuity, IReadOnlyList<DoorState> doors)
    {
        bool cause = noise.Cause != hearer && noise.Cause is not { Alive: false };
        bool victim = noise.Victim is { Alive: true } v && v != hearer && v != noise.Cause;
        if (!cause && !victim) return Array.Empty<HeardNoise>();
        if (Reach(noise, hearer, doors) is not { } reach || reach > noise.Radius * acuity) return Array.Empty<HeardNoise>();

        var kind = KindOf(noise.Type);
        var heard = new HeardNoise[(cause ? 1 : 0) + (victim ? 1 : 0)];
        int n = 0;
        if (cause)
        {
            bool close = noise.Type is AiSoundType.Melee or AiSoundType.Gunshot
                         && Vector3.Distance(noise.Position, AiVision.Eye(hearer)) < AiKnowledge.DefiniteSoundDistance;
            heard[n++] = new HeardNoise(noise, kind, close ? ContactStrength.Definite : ContactStrength.Strong,
                noise.Cause?.Position ?? noise.Position, noise.Cause);
        }
        if (victim) heard[n] = new HeardNoise(noise, kind, ContactStrength.Strong, noise.Victim!.Position, noise.Victim);
        return heard;
    }
}

/// <summary>
/// R-Hearing's promotion of unimportant noises, per hearer: a run of unimportant noises from one cause (null: noises
/// without a cause), each made within <c>ticks</c> of the one before, becomes one interesting noise on the noise that
/// makes the run <c>count</c> long; then the run starts again. The BSL variables <c>ai2_stopignoring_count</c> (6) and
/// <c>ai2_stopignoring_time</c> (240) give the numbers [L]. (The original counts the gaps, so its promotion comes one
/// noise later, and any other contact on the cause restarts its run [L].)
/// </summary>
public sealed class UnimportantCounter
{
    public const int DefaultCount = 6, DefaultTicks = 240;

    private readonly Dictionary<int, (int Last, int Run)> _runs = new();

    /// <summary>Counts an unimportant noise of <paramref name="cause"/> at <paramref name="clock"/>; true when it is promoted.</summary>
    public bool Count(Fighter? cause, int clock, int count, int ticks)
    {
        int key = cause?.Id ?? -1;
        int run = _runs.TryGetValue(key, out var r) && clock - r.Last < ticks ? r.Run + 1 : 1;
        bool promoted = run >= count;
        _runs[key] = (clock, promoted ? 0 : run);
        return promoted;
    }

    public void Hash(StateHasher hasher)
    {
        hasher.Add(_runs.Count);
        foreach (var (key, (last, run)) in _runs.OrderBy(e => e.Key))
        {
            hasher.Add(key);
            hasher.Add(last);
            hasher.Add(run);
        }
    }
}
```

- [ ] **Step 5: Record hearing as built in ai.md**

In `docs/formats/ai.md` §2.2, insert after the paragraph that ends `≥ 15) and the shout of an AI hurt by gunfire (not the
player, not a passive AI) are made in the CharacterEvents phase.` (before `### 2.3 Knowledge and awareness [L]`):
```markdown

Hearing as built (5b-1, `AiHearing`, interim until 5b-2's path distance): a noise reaches an AI when the straight
distance from the noise to its feet, times the distance factor (1 / (1 − muffle), 2 for every door class of levels 1–4)
of every closed door (shut, or moving while it still blocks) that the segment from the noise to the AI's eye crosses,
is at most radius × acuity; a crossed closed door that does not let the type through stops it; walls do not block. As
in the original [L], a heard noise posts up to two contacts: on the cause at the cause's place (definite for a melee or
gunshot noise within 40 units of the eye, else strong; anonymous at the noise without a cause) and a strong one on the
second character (the victim of a hit, a throw or a shot, the shouting victim) at its place; never on the hearer
itself or on a dead character. The 6-in-240 promotion counts, per hearer and cause, a run of unimportant noises each
within 240 ticks of the previous; the sixth is interesting (the original counts the gaps, one noise later, and any
other contact on the cause restarts the run [L]). Note [L]: the original posts an unimportant noise as a strong
contact too, so a hostile's footstep heard at low alert draws a 30-tick glance; whether 5b-1 keeps that is decided
with the brain (Task 9).
```

- [ ] **Step 6: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~AiHearingTests|FullyQualifiedName~DoorTests"`
Expected: PASS: 31 passed (14 `AiHearingTests`, 17 `DoorTests` with the two new ones).

- [ ] **Step 7: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 1304 passed and 197 skipped without the data; 1501 passed and none skipped with it; the game builds with 0
errors and 0 warnings. (`DoorState` only gains read-only members; nothing listens yet, so no check's output changes.)

- [ ] **Step 8: Commit**

```bash
git add src/OniNextgen.Simulation/Ai/AiHearing.cs \
  src/OniNextgen.Simulation/Level/Doors.cs \
  docs/formats/ai.md \
  tests/OniNextgen.Formats.Tests/Simulation/AiHearingTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/DoorTests.cs
git commit -m "AI hearing: the interim rule, closed doors, the unimportant-noise counter" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

### Task 9: The AI brain: perception, glance, investigation, combat

Wire perception into every scripted AI and replace the 5a stand-in trigger: `AiProfile` resolves each character's
data; `AiSystem` runs the Perception phase (decay, the previous tick's hits and shots, hearing of
`AiNoiseChannel.Heard`, vision on the look schedule, every 5 ticks in combat); `AiBrain` is the state machine of
ai.md §2.3 for hostile contacts, the original's rules [L] in our structure: IgnorePlayer lock-in does nothing; only
knowledge about the most important contact counts; raise the alert; a rise to combat with a character (a central
sight, a hit) is combat; at lull alert nothing else happens; otherwise pursuit: at once (GoTo) if alert ≥ medium and
the contact is within the CMBT pursuit distance, else a glance for the cause's duration (lazy below medium alert: no
looks until the body has turned), then GoTo only if alert ≥ the CHAR's investigate level and the contact is still
within the pursuit distance, else forget and return to the job; arrival within 12 units → 600-tick look-around; then the
CHAR pursuit modes by strength and alert; a forgotten contact → the lost behaviour (ReturnToJob, KeepLooking,
FindAlarm via the 5a alarm run); a dead contact → walk to the body, look 240, return; combat with the sparring body
until the target is no longer definite (then GoTo at its actual position, alert high) or dead. `ScriptedBrain` becomes
the body that executes `AiDecision`s. Startle, panic, callouts and the scripts' commands follow in Tasks 10–11.

Measured and decided while building this task ([L] read for behaviour only; the rulings section records them):
- **Unimportant noises follow the original** (the user chose "original behaviour, fixing obvious flaws"): every heard
  unimportant noise about a hostile posts a strong `UnimportantSound` contact; its alert level is lull, so a guard at
  lull alert does nothing more, and one at low alert or above glances at it for 30 ticks (a lazy glance: it looks again
  once its body has turned) [L]. The 6-in-240 promotion still applies (the sixth of a run is interesting: alert low, a
  60-tick glance). Measured on box worlds with level 1's real striker_easy_1 and Konoko (both sets): walking up to
  30 units behind a guard is never heard (the walk's radius is 25), whatever its alert; walking to 20 units behind it,
  a lull guard hears 4 footsteps and stays on its job, a low guard glances at the first and fights 18 ticks later
  (it turns, sees her centrally and the sight is definite). So the skeleton's `An_unimportant_noise_alone_does_nothing`
  becomes `An_unimportant_noise_does_nothing_at_lull_and_draws_a_30_tick_glance_at_low`, and the scenarios gain
  `Walking_up_to_20_units_behind_is_safe_at_a_lull_guard_and_draws_a_glance_then_combat_at_a_low_guard`.
- **After a glance the original checks the distance again** from where the AI stands to the contact [L]; a gunshot
  beyond the pursuit distance therefore draws a 120-tick glance and the AI returns to its job (it does not "then go at
  high alert"): `A_gunshot_beyond_it_glances_120_then_goes_at_high_alert` becomes
  `A_gunshot_beyond_the_pursuit_distance_glances_120_and_returns_to_the_job`. After the look-around (and for a new
  target) the distance is measured from where the AI left its job [L]. Both are straight lines in 5b-1.
- **The original never stops walking back to a dead target's body** (its pursuit picks GoTo again for a dead contact
  after every look) [L]: fixed as the skeleton says: walk to the body (activity `check body`), look for the class's
  InvestigateBodyDelay (240), return to the job.
- **The decay of the contact an AI goes to pauses** while it goes there [L] (`AiContact.ChangedAt` advances with the
  clock during GoTo), so a shot 150 units away is reached after 207 ticks and forgotten 900 + 3,600 ticks after the
  arrival (measured, both sets).
- **In combat the target's last known position follows the target** [L]; when the contact stops being definite (180
  ticks unseen) the AI switches to another definite contact or pursues the target from where it actually is (D9),
  with the alert dropping to high (`AiAlert.LeaveCombat`). The combat check looks every 5 ticks at every hostile (the
  target with the wider already-definite cone).
- **Characters without a CHAR placement** get the original's defaults [L], not the skeleton's: alert lull / lull / low /
  medium, pursuit Move / Forget / Hunt / Look, ReturnToJob, no alarm groups, the built-in combat profile (AISA setups
  name no combat id). Levels 1–4 create none of them in the playthrough.
- **A friend's hit is no knowledge** [L]; hits count only when they did damage. Hits are posted before the noises of the
  same tick, so a hit's contact shows the later melee-noise kind (`HurtUs` stays set).
- **Alarm runs** (5a stand-in until 5b-4): an AI running for an alarm (`ai2_doalarm`, or the lost behaviour FindAlarm
  through `AiBrain.StartAlarm`) only raises its alert, except that a hit makes it fight back. Its awareness is Alerted.
- **The level 1 playthrough stays green without a new cheat** on both sets, at the same tick as before (level 2
  opening reached at tick 38801): its route already kills every fight with `chr_set_health`.
- The scenario tests need the real classes, so `AiScenarioTests` lives in `RealDataTests/` (the skeleton put it in
  `Simulation/`); `AiWorlds` builds levels with level 1's real setups, particles, game sounds and combat profiles.

**Files:**
- Create: `src/OniNextgen.Simulation/Ai/AiProfile.cs`, `src/OniNextgen.Simulation/Ai/AiBrain.cs`, `src/OniNextgen.Simulation/Ai/AiSystem.cs`
- Modify: `src/OniNextgen.Simulation/Level/ScriptedBrain.cs` (the body; `ResumeTicks` and the R-ClearLine candidate removed; hash), `src/OniNextgen.Simulation/Level/LevelWorld.cs` (`Add(Ai = new AiSystem(this))` after `Brains`), `docs/formats/ai.md` (§2.2 unimportant noises decided, §2.3 as built, §6), `docs/formats/scripted-characters.md` (R-StandIn superseded)
- Test (create): `tests/OniNextgen.Formats.Tests/Support/AiWorlds.cs`, `tests/OniNextgen.Formats.Tests/Simulation/AiBrainTests.cs`, `tests/OniNextgen.Formats.Tests/RealDataTests/AiScenarioTests.cs`, `tests/OniNextgen.Formats.Tests/RealDataTests/AiRealDataTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Simulation/ScriptedBrainTests.cs` (the three stand-in tests rewritten to perception, two flags added)

**Interfaces:**
- Consumes: Tasks 1–8 (`OnccAi` (`Vision`, `EarshotRadius`, `InvestigateBodyDelay`), `CharacterPlacement` AI fields, `CombatProfile` (`PursuitDistance`, `BuiltIn`), `LevelData.CombatProfile(id, warn)`, `AiNoiseChannel.Heard`, `AiVision` (`Look`, `LooksThisTick`, the periods), `AiKnowledge` (`Post`, `Hurt`, `Step`, `Find`, `Remove`, `Top`, `Contacts`), `AiAlert` (`Raise`, `Step(clock, onJob)`, `LeaveCombat`, `For`), `AiTimers`, `AiHearing.Hear` (cause's and victim's contacts), `UnimportantCounter`, `DoorState`), `ScriptedBrain` (5a members), `PathFollower` (`LockedIn`, `RunInstant`, `Resume`, `Unstuck`, `Finished`), `PatrolPath`, `PathPoint` (`MoveThroughPoint` with `Distance`), `PathMovementMode`, `SparringBrain` (`Forced`, `Candidate`, `Think`, `Activity`), `MovementIntent` (`Face`), `Teams.Hostile`/`Friendly`, `ScriptCharacters` (`All`, `Removed`, `Revived`), `LevelWorld` (`Noise`, `Doors`, `Combat`, `Variables`, `AiPassive`, `Data.Number`, `Log`, `Consoles`), `EngineVariables.Define`, `Consoles` (nearest ready alarm console), `CombatWorld.Hits`/`Shots`.
- Produces (namespace `OniNextgen.Simulation`):
  - `sealed record AiProfile(OnccAi Class, CombatProfile Combat, CharacterAlert InitialAlert, CharacterAlert MinimumAlert, CharacterAlert JobStartAlert, CharacterAlert InvestigateAlert, IReadOnlyList<CharacterPursuit> Pursuit, CharacterLostBehavior Lost, uint AlarmGroups, bool NonCombatant, bool Omniscient, int Seed)` with `static AiProfile For(ScriptCharacter character, LevelWorld world)`, `CharacterPursuit PursuitFor(ContactStrength strength, bool seen)`, `static readonly DefaultAlert` (lull, lull, low, medium) and `DefaultPursuit` (Move, Forget, Hunt, Look) for characters without a placement (measured in Task 9: the original's).
  - `enum AiState { Job, Glance, Pursuit, Combat, Alarm, Panic }`; `enum AiAwareness { Unaware, Suspicious, Alerted }`.
  - `readonly record struct AiDecision(AiState State, Vector3? MoveTo, bool Run, Vector2? Face, Fighter? Fight, AnimationType? Play, string Activity)`.
  - `sealed class AiBrain` — `const int LookAroundTicks = 600, CombatCheckPeriod = 5, LookMinTicks = 100, LookMaxTicks = 200; const float ArriveDistance = 12, LookAroundAngle = 70, ScanAngle = 45, TurnedTolerance = 0.1f`; `static int GlanceTicks(ContactKind kind)` (30 / 60 / 90 / 120 / 120 / 180 / 180 / 600 / 600 / 300 / 0); `AiBrain(AiProfile profile)`; `Profile`, `Knowledge`, `Alert`, `State`, `Focus`, `CombatTarget`, `Clock`, `Random`, `Awareness`, `Activity`; added in Task 9: `CharacterPursuit Mode` (Glance in the first glance, then the pursuit mode), `int Delay` (ticks left of the first glance or the look-around), `int VisionDelay`, `UnimportantCounter Unimportant`, `bool LockedIn { get; set; }`, `bool AlarmRunning { get; set; }`, `Func<bool>? StartAlarm { get; set; }`;
    `void Tick()`; `void See(Fighter target, Sighting sighting, bool hostile)`; `void Hear(HeardNoise heard, bool hostile)`; `void Hurt(Fighter attacker, bool melee)`; `bool WantsLook(int index)` (called once per Perception phase); `AiDecision Think(Fighter self, bool lockedIn, bool arrived)`; `void Forget(Fighter character)`; `void Reset()`; `void Hash(StateHasher hasher)`.
  - `sealed class AiSystem : ILevelSystem` — `const string StopIgnoringCount = "ai2_stopignoring_count", StopIgnoringTime = "ai2_stopignoring_time"` (defined as 6 and 240); `AiSystem(LevelWorld world)`; `IEnumerable<(ScriptCharacter Character, ScriptedBrain Brain)> Ais`; `bool Perceives(ScriptedBrain brain, Fighter self, Fighter other)`; the Perception phase; forgets removed characters, resets revived ones; `Hash`.
  - `ScriptedBrain.Ai` (`AiBrain`), `ScriptedBrain.State`, `ScriptedBrain.Awareness`, `ScriptedBrain.Errand` (the pursuit's `PathFollower`, path `ScriptedBrain.PursuitPath` = `"pursuit"`); `ScriptedBrain.ResumeTicks` removed; `ScriptedBrain.Fighting` = a live forced target or `State == AiState.Combat`; `Activity` shows the AI's (`glance 30`, `pursuit GoTo`, `look around 312`, `pursuit Look`, `check body`, `fight <name>`), the path's on the job.
  - `LevelWorld.Ai` (`AiSystem`).
  - Test support (amended in Task 9): `AiClasses` (level 1's real setups, particles, game sounds, combat profiles, player class, floor texture) and `AiWorlds.Classes(GameData)`, `AiWorlds.Room(texture)`, `AiWorlds.TwoRoomsWithDoor(LevelDoor door, float z)`, `AiWorlds.Guard(id, name, className, at, facingDegrees, alert)`, `AiWorlds.World(classes, collision, guards, main, doors, pieces, faces)`, `AiWorlds.Brain(world, name)`, `AiWorlds.Move(toward, walk, sprint)`, `AiWorlds.StepToward(world, to, walk, sprint)`.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Support/AiWorlds.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// The real classes of level 1 of a data set (Konoko's and the guards' setups with their animations, footsteps and
/// class AI blocks), its combat profiles, particles (the impact-effect table with its AI sounds), game sounds (the
/// classes' footstep impacts) and Konoko's floor texture, for AI scenarios on box worlds (spec §4).
/// </summary>
public sealed record AiClasses(IReadOnlyDictionary<string, FighterSetup> Setups, ParticleLibrary? Particles, GameSoundSources GameSounds,
    IReadOnlyDictionary<int, CombatProfile> CombatProfiles, string PlayerClass, string Floor);

/// <summary>
/// Box worlds for the AI scenarios (spec §4): a floor of level 1's floor texture (the footsteps' Default material) with
/// walls, glass and a door piece; Konoko at the origin facing +Z; guards placed by name (spawned by <c>main</c>).
/// </summary>
public static class AiWorlds
{
    /// <summary>The floor of level 1's training room: Hard, whose footsteps are the Default material's (walk 25, run 80, sprint 100).</summary>
    public const string FloorTexture = "TR_FLR_03";

    /// <summary>The real classes of level 1 (scripts not loaded).</summary>
    public static AiClasses Classes(GameData data)
    {
        using var level = LevelDataLoader.Load(data, 1, Armory.Load(data), new LevelDataOptions(Scripts: false));
        return new AiClasses(level.Setups, level.Particles, level.GameSounds, level.CombatProfiles,
            level.Placements.Single(p => p.IsPlayer).ClassName, FloorTexture);
    }

    /// <summary>A floor (y 0) of <paramref name="texture"/> 1000 units each way.</summary>
    public static BoxCollisionWorld Room(string? texture = FloorTexture) =>
        new BoxCollisionWorld().Add(new Vector3(-1000, -10, -1000), new Vector3(1000, 0, 1000), texture);

    /// <summary>
    /// <see cref="Room"/> split by a wall across z <paramref name="z"/> (60 high) with a doorway x −10..10 that
    /// <paramref name="door"/> (a door at x 0 and that z, e.g. DoorTests.Door) fills: its piece as a box and as
    /// collision triangles, so hearing finds its panel (<see cref="DoorState.Crosses"/>).
    /// </summary>
    public static (BoxCollisionWorld Collision, LevelPieces Pieces, LevelCollision Faces) TwoRoomsWithDoor(LevelDoor door, float z)
    {
        var key = new PieceKey(PieceKind.Door, (int)door.Object.ObjectId);
        var collision = Room()
            .Add(new Vector3(-1000, 0, z - 1), new Vector3(-10, 60, z + 1))
            .Add(new Vector3(10, 0, z - 1), new Vector3(1000, 60, z + 1))
            .Add(new Vector3(-10, 30, z - 1), new Vector3(10, 60, z + 1))
            .AddPiece(key, new Box(new Vector3(-10, 0, z - 0.5f), new Vector3(10, 30, z + 0.5f)));
        var corners = new[] { new Vector3(-10, 0, z), new Vector3(10, 0, z), new Vector3(10, 30, z), new Vector3(-10, 30, z) };
        var faces = new LevelCollision(Array.Empty<Vector3>(), 0)
        {
            Pieces = new Dictionary<PieceKey, PieceFaces>
            {
                [key] = new(new[] { corners[0], corners[1], corners[2], corners[0], corners[2], corners[3] }
                    .Select(c => c * OniSpace.Scale).ToArray(), new string?[2]),
            },
        };
        return (collision, new LevelPieces(new[] { new LevelPiece(key, new[] { 0 }, null, true) }), faces);
    }

    /// <summary>
    /// A guard placement of <paramref name="className"/> (team Syndicate, CMBT 0, idle job) at <paramref name="at"/> facing
    /// <paramref name="facingDegrees"/> (0: +Z), with <paramref name="alert"/> as its initial and minimum alert (job start
    /// low, investigate medium), not present until <c>main</c> spawns it.
    /// </summary>
    public static CharacterPlacement Guard(uint id, string name, string className, Vector3 at, float facingDegrees,
        CharacterAlert alert = CharacterAlert.Low) =>
        new(id, className, name, "", at, facingDegrees, CharacterFlags.NotInitiallyPresent, CharacterTeam.Syndicate)
        {
            CombatId = 0,
            Alert = new[] { alert, alert, CharacterAlert.Low, CharacterAlert.Medium },
        };

    /// <summary>A started level world on <paramref name="collision"/>: Konoko (her real class) at the origin facing +Z, the guards spawned.</summary>
    public static LevelWorld World(AiClasses classes, BoxCollisionWorld collision, IReadOnlyList<CharacterPlacement> guards,
        string main = "", IReadOnlyList<LevelDoor>? doors = null, LevelPieces? pieces = null, LevelCollision? faces = null)
    {
        var player = new CharacterPlacement(1, classes.PlayerClass, "konoko", "", Vector3.Zero, 0, CharacterFlags.IsPlayer, CharacterTeam.Konoko);
        string spawns = string.Concat(guards.Select(g => $"ai2_spawn {g.Name}\n"));
        var data = LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{spawns}{main}\n}}" },
            placements: new[] { player }.Concat(guards).ToList(), objects: LevelWorlds.Objects(doors: doors), pieces: pieces,
            collision: faces, particles: classes.Particles, gameSounds: classes.GameSounds, setups: classes.Setups,
            combatProfiles: classes.CombatProfiles);
        var world = LevelWorlds.World(data, collision: collision);
        world.Start();
        return world;
    }

    /// <summary>The scripted brain of <paramref name="name"/>.</summary>
    public static ScriptedBrain Brain(LevelWorld world, string name) => (ScriptedBrain)world.Characters.Find(BslValue.Of(name))!.Brain;

    /// <summary>The player's controls for moving along the world direction <paramref name="toward"/> (x, z); zero stands.</summary>
    public static PlayerInput Move(Vector2 toward, bool walk = false, bool sprint = false)
    {
        if (toward == Vector2.Zero) return new PlayerInput(0, 0, 0);
        float yaw = MathF.Atan2(-toward.X, -toward.Y);   // the camera looks along the move: forward is "into the screen"
        return new PlayerInput(1, 0, yaw, Walk: walk, Sprint: sprint);
    }

    /// <summary>One tick with the player moving towards <paramref name="to"/> (walking, running or sprinting) until within 1 unit, then standing.</summary>
    public static void StepToward(LevelWorld world, Vector3 to, bool walk = false, bool sprint = false)
    {
        var at = world.Player!.Position;
        var d = new Vector2(to.X - at.X, to.Z - at.Z);
        world.PlayerBrain.Input = d.Length() > 1 ? Move(Vector2.Normalize(d), walk, sprint) : Move(Vector2.Zero);
        world.Step();
    }
}
```

Create `tests/OniNextgen.Formats.Tests/Simulation/AiBrainTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.PathFollowerTests;
using P = OniNextgen.Formats.Templates.PathPointType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// The AI's state machine (ai.md §2.3, §3; R-Knowledge, R-Alert, R-Investigate; rulings "Combat body", "Pursuit modes",
/// "Unimportant noises"): fed knowledge directly, with striker_easy_1's class AI (<see cref="OnccAi.Default"/>) and the
/// built-in combat profile (pursuit distance 200). A guard at the origin faces +Z; Konoko starts 100 units behind it.
/// </summary>
public class AiBrainTests
{
    private static AiProfile Profile(CharacterAlert alert = CharacterAlert.Low, CharacterAlert investigate = CharacterAlert.Medium,
        IReadOnlyList<CharacterPursuit>? pursuit = null, CharacterLostBehavior lost = CharacterLostBehavior.ReturnToJob,
        float pursuitDistance = 200, bool nonCombatant = false) =>
        new(OnccAi.Default, CombatProfile.BuiltIn with { PursuitDistance = pursuitDistance }, alert, alert, CharacterAlert.Low,
            investigate, pursuit ?? CharacterPlacement.DefaultPursuit, lost, 0, nonCombatant, false, 7);

    private static (AiBrain Brain, Fighter Guard, Fighter Konoko, CombatDriver D) Setup(AiProfile? profile = null)
    {
        var d = new CombatDriver();
        var guard = d.Add(Vector3.Zero, 0, team: Teams.Syndicate);
        var konoko = d.Add(new Vector3(0, 0, -100), 0, team: Teams.Konoko);
        return (new AiBrain(profile ?? Profile()), guard, konoko, d);
    }

    private static HeardNoise Heard(AiSoundType type, Fighter cause, ContactStrength strength = ContactStrength.Strong) =>
        new(new AiNoise(type, cause.Position, 300, cause, null, 0, AiNoiseSource.Script), AiHearing.KindOf(type), strength,
            cause.Position, cause);

    /// <summary><paramref name="ticks"/> Perception phases, each followed by the brain's think; the last decision.</summary>
    private static AiDecision Run(AiBrain brain, Fighter self, int ticks, bool lockedIn = false)
    {
        var decision = default(AiDecision);
        for (int i = 0; i < ticks; i++)
        {
            brain.Tick();
            decision = brain.Think(self, lockedIn, arrived: false);
        }
        return decision;
    }

    private static AiDecision Arrive(AiBrain brain, Fighter self)
    {
        brain.Tick();
        return brain.Think(self, false, arrived: true);
    }

    [Fact]
    public void An_unimportant_noise_does_nothing_at_lull_and_draws_a_30_tick_glance_at_low()
    {
        // The original [L]: every heard unimportant noise is a strong contact; at lull alert nothing else happens.
        var (lull, guard, konoko, _) = Setup(Profile(CharacterAlert.Lull));
        lull.Hear(Heard(AiSoundType.Unimportant, konoko), true);
        Assert.Equal(ContactStrength.Strong, lull.Knowledge.Find(konoko)!.Strength);
        Assert.Equal((AiState.Job, CharacterAlert.Lull), (lull.State, lull.Alert.Level));
        Assert.Equal(AiState.Job, Run(lull, guard, 1).State);

        // At low alert it glances at it for 30 ticks without looking until it has turned, then (investigate: medium) forgets.
        var (low, guard2, konoko2, _) = Setup();
        low.Hear(Heard(AiSoundType.Unimportant, konoko2), true);
        Assert.Equal((AiState.Glance, CharacterPursuit.Glance, 30, 30), (low.State, low.Mode, low.Delay, low.VisionDelay));
        var glance = low.Think(guard2, false, false);
        Assert.Equal(0, glance.Face!.Value.X, 1e-5f);   // straight at the noise's cause, behind it
        Assert.Equal(-1, glance.Face.Value.Y, 1e-5f);
        Assert.Equal("glance 30", glance.Activity);
        Run(low, guard2, 29);
        Assert.Equal(AiState.Glance, low.State);
        Run(low, guard2, 1);
        Assert.Equal((AiState.Job, CharacterAlert.Low), (low.State, low.Alert.Level));
    }

    [Fact]
    public void Lull_alert_does_not_investigate()
    {
        // Unimportant noises leave a lull guard on its job however many come (the AI system promotes a run of them).
        var (brain, guard, konoko, _) = Setup(Profile(CharacterAlert.Lull));
        for (int i = 0; i < 10; i++)
        {
            brain.Hear(Heard(AiSoundType.Unimportant, konoko), true);
            Run(brain, guard, 10);
        }
        Assert.Equal((AiState.Job, CharacterAlert.Lull), (brain.State, brain.Alert.Level));
        brain.Hear(Heard(AiSoundType.Interesting, konoko), true);   // a promoted one
        Assert.Equal((AiState.Glance, CharacterAlert.Low), (brain.State, brain.Alert.Level));
    }

    [Fact]
    public void An_interesting_noise_glances_60_ticks_and_returns_to_the_job_at_low_alert()
    {
        var (brain, guard, konoko, _) = Setup(Profile(CharacterAlert.Lull));
        brain.Hear(Heard(AiSoundType.Interesting, konoko), true);
        Assert.Equal((AiState.Glance, 60, CharacterAlert.Low), (brain.State, brain.Delay, brain.Alert.Level));
        Run(brain, guard, 59);
        Assert.Equal(AiState.Glance, brain.State);
        Run(brain, guard, 1);
        Assert.Equal((AiState.Job, CharacterAlert.Low), (brain.State, brain.Alert.Level));
    }

    [Fact]
    public void A_gunshot_within_the_pursuit_distance_goes_there_at_once()
    {
        var (brain, guard, konoko, _) = Setup();
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo, CharacterAlert.High), (brain.State, brain.Mode, brain.Alert.Level));
        var d = brain.Think(guard, false, false);
        Assert.Equal((konoko.Position, true, "pursuit GoTo"), (d.MoveTo!.Value, d.Run, d.Activity));
        Assert.Equal(AiAwareness.Suspicious, brain.Awareness);
    }

    [Fact]
    public void A_gunshot_beyond_the_pursuit_distance_glances_120_and_returns_to_the_job()
    {
        // [L]: after the glance the distance is checked again from where it stands; still beyond 200, it forgets.
        var (brain, guard, konoko, _) = Setup();
        konoko.Controller.Teleport(new Vector3(0, 0, -250));
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Assert.Equal((AiState.Glance, 120, 0), (brain.State, brain.Delay, brain.VisionDelay));   // high alert: no lazy glance
        Run(brain, guard, 120);
        Assert.Equal((AiState.Job, CharacterAlert.High), (brain.State, brain.Alert.Level));
    }

    [Fact]
    public void A_glimpse_glances_180_then_forgets_below_the_investigate_level()
    {
        var (brain, guard, konoko, _) = Setup();
        brain.See(konoko, Sighting.Glimpse, true);
        Assert.Equal((ContactStrength.Weak, CharacterAlert.Low), (brain.Knowledge.Find(konoko)!.Strength, brain.Alert.Level));
        Assert.Equal((AiState.Glance, 180, 180), (brain.State, brain.Delay, brain.VisionDelay));
        Run(brain, guard, 180);
        Assert.Equal(AiState.Job, brain.State);
    }

    [Fact]
    public void A_sight_goes_straight_to_combat()
    {
        var (brain, guard, konoko, _) = Setup(Profile(CharacterAlert.Lull));
        brain.See(konoko, Sighting.Sight, true);
        Assert.Equal((AiState.Combat, CharacterAlert.Combat), (brain.State, brain.Alert.Level));
        Assert.Same(konoko, brain.CombatTarget);
        var d = brain.Think(guard, false, false);
        Assert.Same(konoko, d.Fight);
        Assert.Equal(AiAwareness.Alerted, brain.Awareness);
        brain.See(konoko, Sighting.Sight, false);   // a friend is no knowledge in 5b-1
        Assert.Single(brain.Knowledge.Contacts);
    }

    [Fact]
    public void A_melee_hit_enters_combat_with_the_attacker()
    {
        var (brain, guard, konoko, _) = Setup(Profile(CharacterAlert.Lull));
        brain.Hurt(konoko, melee: true);
        Assert.Equal((AiState.Combat, ContactStrength.Definite), (brain.State, brain.Knowledge.Find(konoko)!.Strength));
        Assert.Same(konoko, brain.Think(guard, false, false).Fight);
    }

    [Fact]
    public void A_gun_hit_enters_combat_with_the_shooter()
    {
        var (brain, guard, konoko, _) = Setup(Profile(CharacterAlert.Lull));
        brain.Hurt(konoko, melee: false);
        Assert.Equal((AiState.Combat, ContactStrength.Strong), (brain.State, brain.Knowledge.Find(konoko)!.Strength));
        Assert.True(brain.Knowledge.Find(konoko)!.HurtUs);
        Assert.Same(konoko, brain.Think(guard, false, false).Fight);
    }

    [Fact]
    public void A_hit_during_a_glance_or_a_look_around_enters_combat_with_the_attacker_at_once()
    {
        // Review Focus 1: the glance or the look is dropped, not resumed.
        var (brain, guard, konoko, d) = Setup();
        brain.Hear(Heard(AiSoundType.Interesting, konoko), true);
        Run(brain, guard, 10);
        Assert.Equal(AiState.Glance, brain.State);
        var thug = d.Add(new Vector3(30, 0, 0), 0, team: Teams.Konoko);
        brain.Hurt(thug, melee: true);
        Assert.Equal((AiState.Combat, 0, 0, CharacterPursuit.None), (brain.State, brain.Delay, brain.VisionDelay, brain.Mode));
        Assert.Same(thug, brain.Think(guard, false, false).Fight);

        var (looker, guard2, konoko2, _) = Setup();
        looker.Hear(Heard(AiSoundType.Gunshot, konoko2), true);
        Arrive(looker, guard2);
        Assert.Equal("look around 600", looker.Think(guard2, false, false).Activity);
        looker.Hurt(konoko2, melee: false);
        Assert.Equal(AiState.Combat, looker.State);
        Run(looker, guard2, AiBrain.LookAroundTicks);
        Assert.Equal(AiState.Combat, looker.State);   // still fighting: the strong gun hit lasts 900 ticks
    }

    [Fact]
    public void An_ignore_player_lock_in_point_ignores_the_player()
    {
        var (brain, guard, konoko, _) = Setup();
        Run(brain, guard, 1, lockedIn: true);
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        brain.See(konoko, Sighting.Sight, true);
        Assert.Equal((AiState.Job, CharacterAlert.Low), (brain.State, brain.Alert.Level));
        Assert.Equal(ContactStrength.Definite, brain.Knowledge.Find(konoko)!.Strength);   // it knows, it does not react [L]
    }

    [Fact]
    public void Arrival_within_12_looks_around_600_ticks()
    {
        var (brain, guard, konoko, _) = Setup();
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        var look = Arrive(brain, guard);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.Look, 600), (brain.State, brain.Mode, brain.Delay));
        Assert.Equal("look around 600", look.Activity);
        var directions = new List<float>();
        for (int i = 0; i < 599; i++)
        {
            var d = Run(brain, guard, 1);
            directions.Add(MathF.Atan2(d.Face!.Value.X, d.Face.Value.Y));
            Assert.Null(d.MoveTo);
        }
        // Scans within ±70° of the direction it came for (straight back, −Z), changing every 100–200 ticks.
        Assert.All(directions, a => Assert.InRange(MathF.Abs(MathF.Abs(a) - MathF.PI), 0, AiBrain.LookAroundAngle * MathF.PI / 180 + 1e-4f));
        Assert.InRange(directions.Distinct().Count(), 3, 7);
        Run(brain, guard, 1);
        // Then the CHAR's mode for a strong contact at high alert (strong-seen: Look) takes over.
        Assert.Equal((AiState.Pursuit, CharacterPursuit.Look, 0), (brain.State, brain.Mode, brain.Delay));
        Assert.Equal("pursuit Look", brain.Think(guard, false, false).Activity);
    }

    [Fact]
    public void Pursuit_modes_follow_strength_and_alert()
    {
        // Strong-unseen Glance, weak-unseen Forget, strong-seen Hunt, weak-seen Look.
        var modes = new[] { CharacterPursuit.Glance, CharacterPursuit.Forget, CharacterPursuit.Hunt, CharacterPursuit.Look };

        // Seen (high alert): strong → Hunt (stands still); weak → Look (scans ±45°, 100–200 ticks a direction); forgotten → job.
        var (seen, guard, konoko, _) = Setup(Profile(pursuit: modes));
        seen.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Arrive(seen, guard);
        var hunt = Run(seen, guard, AiBrain.LookAroundTicks);
        Assert.Equal((CharacterPursuit.Hunt, (Vector3?)null, (Vector2?)null, "pursuit Hunt"), (seen.Mode, hunt.MoveTo, hunt.Face, hunt.Activity));
        int weakAt = seen.Knowledge.Find(konoko)!.ChangedAt + 900;
        Run(seen, guard, weakAt - seen.Clock);
        Assert.Equal((ContactStrength.Weak, CharacterPursuit.Look), (seen.Knowledge.Find(konoko)!.Strength, seen.Mode));
        var faces = new List<Vector2>();
        for (int i = 0; i < 400; i++) faces.Add(Run(seen, guard, 1).Face!.Value);
        Assert.All(faces, f => Assert.InRange(MathF.Abs(MathF.Abs(MathF.Atan2(f.X, f.Y)) - MathF.PI), 0, AiBrain.ScanAngle * MathF.PI / 180 + 1e-4f));
        Assert.InRange(faces.Distinct().Count(), 2, 5);
        Run(seen, guard, seen.Knowledge.Find(konoko)!.ChangedAt + 3600 - seen.Clock);
        Assert.Equal((AiState.Job, ContactStrength.Forgotten), (seen.State, seen.Knowledge.Find(konoko)!.Strength));

        // Unseen (investigate low, low alert): the glance, the walk there, the look-around, then strong → Glance (sweeps ±45°); weak → Forget.
        var (unseen, guard2, konoko2, _) = Setup(Profile(investigate: CharacterAlert.Low, pursuit: modes));
        unseen.Hear(Heard(AiSoundType.Interesting, konoko2), true);
        var walk = Run(unseen, guard2, 60);
        Assert.Equal((CharacterPursuit.GoTo, false), (unseen.Mode, walk.Run));   // below medium alert it walks
        Arrive(unseen, guard2);
        var glance = Run(unseen, guard2, AiBrain.LookAroundTicks);
        Assert.Equal((CharacterPursuit.Glance, "pursuit Glance"), (unseen.Mode, glance.Activity));
        Assert.NotNull(glance.Face);
        Run(unseen, guard2, unseen.Knowledge.Find(konoko2)!.ChangedAt + 900 - unseen.Clock);
        Assert.Equal(AiState.Job, unseen.State);

        // Wait and Move stand still too (the original never implemented Move and Hunt) [L].
        var (wait, guard3, konoko3, _) = Setup(Profile(pursuit: new[]
            { CharacterPursuit.Move, CharacterPursuit.Forget, CharacterPursuit.Wait, CharacterPursuit.Look }));
        wait.Hear(Heard(AiSoundType.Gunshot, konoko3), true);
        Arrive(wait, guard3);
        Assert.Equal("pursuit Wait", Run(wait, guard3, AiBrain.LookAroundTicks).Activity);
    }

    [Fact]
    public void A_forgotten_contact_returns_to_the_job_from_the_nearest_point()
    {
        // A Syndicate guard patrols (ReturnToNearest) from (0, 50) towards flag 6 at z 300, then flag 7 at z −300. A
        // gunshot at z −120 behind it draws it there; it looks around and keeps looking until the contact is forgotten
        // (900 + 3600 ticks), then goes on from flag 7, the movement point nearest to where it stands.
        var flags = new[] { Flag(1, 0, 50, facing: 90), Flag(3, 0, 2000), Flag(6, 0, 300), Flag(7, 0, -300), Flag(8, 0, -120) };
        var job = Path("job", 5, true, new PathPoint(P.MoveToFlag, Flag: 6), new PathPoint(P.MoveToFlag, Flag: 7), new PathPoint(P.Loop));
        var (world, walker, _) = World(flags, new[] { job }, job: CharacterJob.Patrol, patrolId: 5, team: CharacterTeam.Syndicate);
        var brain = (ScriptedBrain)walker.Brain;
        for (int i = 0; i < 20; i++) world.Step();
        Assert.Equal(0, brain.Current!.Index);
        world.Scripts.Execute("chr_teleport 0 8");
        world.Scripts.Execute("ai2_debug_makesound gunshot 300");
        world.Step();   // heard: the contact is where she is
        world.Scripts.Execute("chr_teleport 0 3");   // she leaves: 2000 units away, out of sight
        world.Step();
        Assert.Equal((AiState.Pursuit, "pursuit GoTo"), (brain.State, brain.Activity));
        for (int i = 0; i < 6000 && brain.State != AiState.Job; i++) world.Step();
        Assert.Equal(AiState.Job, brain.State);
        Assert.Equal(ContactStrength.Forgotten, brain.Ai.Knowledge.Find(world.Player)!.Strength);
        Assert.InRange(Vector2.Distance(walker.Fighter.Ground, new Vector2(0, -120)), 0, AiBrain.ArriveDistance + 2);
        Assert.Equal(1, brain.Current!.Index);
        world.Step();
        Assert.Equal("path job #1", brain.Activity);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Keep_looking_keeps_looking()
    {
        var (brain, guard, konoko, _) = Setup(Profile(lost: CharacterLostBehavior.KeepLooking));
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Arrive(brain, guard);
        Run(brain, guard, 900 + 3600 + AiBrain.LookAroundTicks);
        Assert.Equal(ContactStrength.Forgotten, brain.Knowledge.Find(konoko)!.Strength);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.Look), (brain.State, brain.Mode));
        Run(brain, guard, 1000);
        Assert.Equal(AiState.Pursuit, brain.State);
    }

    [Fact]
    public void Find_alarm_runs_to_the_nearest_ready_alarm_console_after_a_definite_contact_only()
    {
        // Only heard (never definite): back to the job when forgotten.
        int runs = 0;
        var (heard, guard, konoko, _) = Setup(Profile(lost: CharacterLostBehavior.FindAlarm));
        heard.StartAlarm = () => ++runs > 0;
        heard.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Arrive(heard, guard);
        Run(heard, guard, 900 + 3600 + AiBrain.LookAroundTicks);
        Assert.Equal((AiState.Job, 0), (heard.State, runs));

        // Seen: the fight is lost after 180 ticks unseen, the pursuit forgets her, and it runs for the alarm.
        var (seen, guard2, konoko2, _) = Setup(Profile(lost: CharacterLostBehavior.FindAlarm));
        seen.StartAlarm = () => ++runs > 0;
        seen.See(konoko2, Sighting.Sight, true);
        Run(seen, guard2, 181);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo), (seen.State, seen.Mode));
        Arrive(seen, guard2);
        Run(seen, guard2, 900 + 3600 + AiBrain.LookAroundTicks);
        Assert.Equal((AiState.Alarm, 1, true), (seen.State, runs, seen.AlarmRunning));
        Assert.Equal(AiAwareness.Alerted, seen.Awareness);

        // The body: the scripted brain runs to the nearest ready alarm console, as ai2_doalarm 0 (ConsoleTests' world).
        var runner = SpawnTests.Placement(2, "runner", team: CharacterTeam.Konoko) with { Position = new Vector3(0, 0, -5), FacingDegrees = 0 };
        var (world, _) = ConsoleTests.World("ai2_spawn runner", consoles: new[]
        {
            ConsoleTests.Facing(7000, 4, 0, 40, ConsoleFlags.InitialActive | ConsoleFlags.IsAlarm, true),
            ConsoleTests.Facing(7001, 5, 0, 20, ConsoleFlags.IsAlarm, true),   // nearer, inactive
            ConsoleTests.Facing(7002, 6, 0, 10, ConsoleFlags.InitialActive),   // nearest, not an alarm console
        }, placements: new[] { runner });
        var body = (ScriptedBrain)world.Characters.Find(BslValue.Of("runner"))!.Brain;
        Assert.True(body.Ai.StartAlarm!());
        Assert.Equal((4, true), (body.Alarm!.Id, body.Ai.AlarmRunning));
        world.Step();
        Assert.Equal((AiState.Alarm, "path alarm 4 #1"), (body.State, body.Activity));
    }

    [Fact]
    public void Combat_ends_180_ticks_unseen_and_pursues_the_targets_actual_position()
    {
        // D9 [L]: in combat the target's position is tracked; 180 ticks unseen the contact is no longer definite, the
        // alert drops to high and the pursuit goes to where she actually is.
        var (brain, guard, konoko, _) = Setup();
        brain.See(konoko, Sighting.Sight, true);
        Run(brain, guard, 100);
        var hiding = new Vector3(80, 0, -40);
        konoko.Controller.Teleport(hiding);
        Run(brain, guard, 79);
        Assert.Equal(AiState.Combat, brain.State);
        var d = Run(brain, guard, 1);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo, CharacterAlert.High), (brain.State, brain.Mode, brain.Alert.Level));
        Assert.Equal(hiding, d.MoveTo);
        Assert.Equal(ContactStrength.Strong, brain.Knowledge.Find(konoko)!.Strength);
    }

    [Fact]
    public void A_contact_that_is_deleted_or_dies_mid_pursuit_ends_the_pursuit_the_original_way()
    {
        // Review Focus 4. Deleted: its contact goes and the AI returns to its job.
        var (brain, guard, konoko, _) = Setup();
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Run(brain, guard, 10);
        brain.Forget(konoko);
        Assert.Equal((AiState.Job, (AiContact?)null), (brain.State, brain.Knowledge.Find(konoko)));

        // Dead: it walks to the body, looks for the class's InvestigateBodyDelay (240) and returns to its job.
        var (seer, guard2, konoko2, _) = Setup();
        seer.See(konoko2, Sighting.Sight, true);
        Run(seer, guard2, 10);
        konoko2.SetHealth(0);
        var walk = Run(seer, guard2, 1);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo, "check body"), (seer.State, seer.Mode, walk.Activity));
        Assert.Equal(konoko2.Position, walk.MoveTo);
        Assert.Equal(CharacterAlert.High, seer.Alert.Level);
        Arrive(seer, guard2);
        Assert.Equal((CharacterPursuit.Look, OnccAi.Default.InvestigateBodyDelay), (seer.Mode, seer.Delay));
        Run(seer, guard2, OnccAi.Default.InvestigateBodyDelay - 1);
        Assert.Equal(AiState.Pursuit, seer.State);
        Run(seer, guard2, 1);
        Assert.Equal(AiState.Job, seer.State);
        Run(seer, guard2, 2000);
        Assert.Equal(AiState.Job, seer.State);   // it does not go back to the body
    }

    [Fact]
    public void A_revived_ai_starts_fresh()
    {
        var (brain, guard, konoko, _) = Setup();
        brain.See(konoko, Sighting.Sight, true);
        Run(brain, guard, 10);
        brain.Reset();
        Assert.Equal((AiState.Job, CharacterAlert.Low, 0), (brain.State, brain.Alert.Level, brain.Knowledge.Contacts.Count));
        Assert.Null(brain.CombatTarget);

        // In a level: chr_set_health on the dead guard (death lock) resets it through the AI system.
        var guardPlacement = SpawnTests.Placement(2, "guard", x: 0) with { FacingDegrees = 180 };
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void)\n{\nai2_spawn guard\n}" },
            placements: new[] { LevelWorlds.Player(), guardPlacement }));
        world.Start();
        world.Scripts.Execute("chr_invincible 0 1");
        var body = (ScriptedBrain)world.Characters.Find(BslValue.Of("guard"))!.Brain;
        for (int i = 0; i < 120 && !body.Fighting; i++) world.Step();
        Assert.True(body.Fighting);
        world.Scripts.Execute("chr_death_lock guard 1");
        world.Scripts.Execute("chr_set_health guard 0");
        world.Scripts.Execute("chr_set_health guard 50");
        Assert.Equal((AiState.Job, 0), (body.State, body.Ai.Knowledge.Contacts.Count));
    }

    [Fact]
    public void Awareness_is_suspicious_from_the_first_glance_until_back_on_the_job_and_alerted_in_combat()
    {
        var (brain, guard, konoko, _) = Setup();
        Assert.Equal(AiAwareness.Unaware, brain.Awareness);
        brain.Hear(Heard(AiSoundType.Interesting, konoko), true);
        Assert.Equal(AiAwareness.Suspicious, brain.Awareness);
        Run(brain, guard, 60);
        Assert.Equal(AiAwareness.Unaware, brain.Awareness);
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Assert.Equal(AiAwareness.Suspicious, brain.Awareness);
        brain.See(konoko, Sighting.Sight, true);
        Assert.Equal(AiAwareness.Alerted, brain.Awareness);
        Run(brain, guard, 180);
        Assert.Equal((AiState.Pursuit, AiAwareness.Suspicious), (brain.State, brain.Awareness));
    }

    [Fact]
    public void Brain_state_is_in_the_hash()
    {
        static ulong Hash(AiBrain b)
        {
            var h = new StateHasher();
            b.Hash(h);
            return h.Value;
        }

        var (brain, guard, konoko, _) = Setup();
        var (twin, guard2, konoko2, _) = Setup();
        Assert.Equal(Hash(brain), Hash(twin));
        brain.Tick();
        Assert.NotEqual(Hash(brain), Hash(twin));
        twin.Tick();
        Assert.Equal(Hash(brain), Hash(twin));
        brain.Hear(Heard(AiSoundType.Interesting, konoko), true);
        ulong glancing = Hash(brain);
        Assert.NotEqual(Hash(twin), glancing);
        twin.Hear(Heard(AiSoundType.Interesting, konoko2), true);
        Assert.Equal(glancing, Hash(twin));
        brain.Think(guard, false, false);
        twin.Think(guard2, true, false);   // locked in
        Assert.NotEqual(Hash(brain), Hash(twin));
    }
}
```

In `tests/OniNextgen.Formats.Tests/Simulation/ScriptedBrainTests.cs`, replace the class summary line
`/// <summary>R-Path's states, R-StandIn, the path commands (scripted-characters.md §6.1, §16; spec §7.3, §7.15).</summary>` with
```csharp
/// <summary>R-Path's states, the body of the AI (perception decides whom it fights), the path commands (scripted-characters.md §6.1, §16; spec §7.3, §7.15).</summary>
```
replace the line `    private static readonly FlagObject[] Flags = { Flag(1, 0, 50, facing: 90), Flag(2, 0, 120), Flag(3, 0, 2000) };` with
```csharp
    /// <summary>Flags 4 and 5 are 100 units behind and in front of a walker standing on flag 1 (which faces +X).</summary>
    private static readonly FlagObject[] Flags =
        { Flag(1, 0, 50, facing: 90), Flag(2, 0, 120), Flag(3, 0, 2000), Flag(4, -100, 50), Flag(5, 100, 50) };
```
replace the two tests `It_fights_the_nearest_hostile_with_the_path_suspended_and_resumes_180_ticks_after_losing_it` and
`It_does_not_notice_a_hostile_behind_a_shut_door_until_the_door_opens` (everything from the `[Fact]` above the first
to the line before the `[Fact]` of `Ai2_makeignoreplayer_and_a_lock_in_point_keep_it_from_fighting_the_player`) with
```csharp
    [Fact]
    public void It_does_not_fight_a_hostile_it_has_not_perceived()
    {
        // A Syndicate guard facing +X; Konoko stands still 100 units behind it: unseen, unheard. In front of it she is seen.
        var (world, _, brain) = Patroller(CharacterTeam.Syndicate);
        world.Scripts.Execute("chr_invincible 0 1");
        world.Scripts.Execute("chr_teleport 0 4");
        Run(world, 600);
        Assert.False(brain.Fighting);
        Assert.Equal(AiState.Job, brain.State);
        Assert.Equal(AiAwareness.Unaware, brain.Awareness);
        Assert.Null(brain.Ai.Knowledge.Top);
        Assert.Equal("path job #0", brain.Activity);

        world.Scripts.Execute("chr_teleport 0 5");
        RunUntil(world, () => brain.Fighting, AiVision.LookPeriod + 2);
        Assert.Equal("fight konoko", brain.Activity);
        Assert.Equal(AiAwareness.Alerted, brain.Awareness);
        Assert.Equal(ContactKind.Sight, brain.Ai.Knowledge.Top!.Kind);
    }

    [Fact]
    public void It_does_not_see_a_hostile_behind_a_shut_door_until_the_door_opens()
    {
        // The same guard and Konoko 100 units in front of it, a shut door (a solid piece) across the line between them.
        var door = new PieceKey(PieceKind.Door, 7001);
        var collision = BoxCollisionWorld.Flat().AddPiece(door, new Box(new Vector3(60, 0, -100), new Vector3(62, 60, 200)));
        var (world, _, brain) = Patroller(CharacterTeam.Syndicate, collision);
        world.Scripts.Execute("chr_invincible 0 1");
        world.Scripts.Execute("chr_teleport 0 5");
        Run(world, 300);
        Assert.False(brain.Fighting);
        Assert.Equal("path job #0", brain.Activity);

        collision.SetPiece(door, false, false);   // the door opens
        RunUntil(world, () => brain.Fighting, AiVision.LookPeriod + 2);
        Assert.Equal("fight konoko", brain.Activity);
    }

```
and replace the test `Two_ais_of_hostile_teams_fight_each_other_by_themselves` (from its `[Fact]` to the line before
the `[Fact]` of `A_revived_character_starts_its_job_again`) with
```csharp
    [Fact]
    public void Two_ais_of_hostile_teams_fight_once_they_see_each_other()
    {
        // TCTF against Syndicate far from Konoko, both facing +X: the cop sees the thug 40 units ahead and attacks; the
        // thug, its back to the cop, fights back once hit (the training's demo fight).
        var cop = SpawnTests.Placement(2, "cop", x: 1000, team: CharacterTeam.TCTF);
        var thug = SpawnTests.Placement(3, "thug", x: 1040, team: CharacterTeam.Syndicate);
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void)\n{\nai2_spawn cop\nai2_spawn thug\n}" },
            placements: new[] { LevelWorlds.Player(), cop, thug }));
        world.Start();
        var copBrain = (ScriptedBrain)world.Characters.Find(BslValue.Of("cop"))!.Brain;
        var thugBrain = (ScriptedBrain)world.Characters.Find(BslValue.Of("thug"))!.Brain;
        RunUntil(world, () => copBrain.Fighting, AiVision.LookPeriod + 2);
        Assert.Equal("fight thug", copBrain.Activity);
        Assert.False(thugBrain.Fighting);
        RunUntil(world, () => thugBrain.Fighting, 600);
        Assert.True(thugBrain.Ai.Knowledge.Find(world.Characters.Find(BslValue.Of("cop"))!.Fighter)!.HurtUs);
        int health = world.Characters.All.Where(c => c.Index > 0).Sum(c => c.Fighter.Health);
        Run(world, 900);
        Assert.True(world.Characters.All.Where(c => c.Index > 0).Sum(c => c.Fighter.Health) < health);   // more blows landed
    }

```

Create `tests/OniNextgen.Formats.Tests/RealDataTests/AiScenarioTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Simulation;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// Stealth, hearing and pursuit scenarios (spec §4) on box worlds with level 1's real classes (Konoko, striker_easy_1),
/// CMBT 0 and the real impact-effect AI sounds, both sets. Konoko starts at the origin facing +Z.
/// </summary>
public class AiScenarioTests(ITestOutputHelper output)
{
    private const string Striker = "striker_easy_1";

    private static IEnumerable<(string Set, AiClasses Classes)> Sets()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            yield return (set, AiWorlds.Classes(data));
        }
    }

    private static string Trace(ScriptedBrain b) =>
        $"{b.State} {b.Awareness} alert {b.Ai.Alert.Level} top {b.Ai.Knowledge.Top?.Kind}/{b.Ai.Knowledge.Top?.Strength} '{b.Activity}'";

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_guard_facing_away_does_not_notice_Konoko_walking_up_to_30_units_behind()
    {
        foreach (var (set, classes) in Sets())
        {
            var world = AiWorlds.World(classes, AiWorlds.Room(), new[] { AiWorlds.Guard(2, "guard", Striker, new Vector3(0, 0, 200), 0) });
            var guard = AiWorlds.Brain(world, "guard");
            int reached = -1;
            for (int i = 0; reached < 0 || world.Tick < reached + 600; i++)
            {
                AiWorlds.StepToward(world, new Vector3(0, 0, 170), walk: true);
                if (reached < 0 && world.Player!.Position.Z >= 169) reached = world.Tick;
                Assert.True(i < 2000, "she never got there");
                Assert.True(guard.Ai.Knowledge.Find(world.Player)?.Strength is null or <= ContactStrength.Weak, $"{set} {i}: {Trace(guard)}");
            }
            output.WriteLine($"{set}: konoko at {world.Player!.Position.Z:F1} from tick {reached}; {Trace(guard)}");
            Assert.InRange(world.Player!.Position.Z, 169, 171);
            Assert.Equal((AiState.Job, AiAwareness.Unaware, CharacterAlert.Low), (guard.State, guard.Awareness, guard.Ai.Alert.Level));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Walking_up_to_20_units_behind_is_safe_at_a_lull_guard_and_draws_a_glance_then_combat_at_a_low_guard()
    {
        // The original [L]: each footstep heard is a strong unimportant contact; at lull alert nothing happens (a run of
        // six would be interesting: she stops before), at low alert the guard glances, turns and sees her.
        foreach (var (set, classes) in Sets())
        foreach (var alert in new[] { CharacterAlert.Lull, CharacterAlert.Low })
        {
            var world = AiWorlds.World(classes, AiWorlds.Room(),
                new[] { AiWorlds.Guard(2, "guard", Striker, new Vector3(0, 0, 200), 0, alert) });
            world.Scripts.Execute("chr_invincible 0 1");
            var guard = AiWorlds.Brain(world, "guard");
            int glanced = -1, fought = -1, heard = 0;
            for (int i = 0; i < 900; i++)
            {
                AiWorlds.StepToward(world, new Vector3(0, 0, 180), walk: true);
                heard += world.Noise.Heard.Count(n => n.Source == AiNoiseSource.Footstep && Vector3.Distance(n.Position, guard.Character.Fighter.Position) <= 25);
                if (glanced < 0 && guard.State == AiState.Glance) glanced = world.Tick;
                if (fought < 0 && guard.State == AiState.Combat) fought = world.Tick;
            }
            output.WriteLine($"{set} {alert}: heard {heard} footsteps, glance at {glanced}, combat at {fought}; {Trace(guard)}");
            if (alert == CharacterAlert.Lull)
            {
                Assert.InRange(heard, 1, UnimportantCounter.DefaultCount - 1);
                Assert.Equal((-1, -1), (glanced, fought));
                Assert.Equal((AiState.Job, CharacterAlert.Lull), (guard.State, guard.Ai.Alert.Level));
                Assert.Equal((ContactKind.UnimportantSound, ContactStrength.Strong),
                    (guard.Ai.Knowledge.Find(world.Player)!.Kind, guard.Ai.Knowledge.Find(world.Player)!.Strength));
            }
            else
            {
                Assert.True(glanced > 0 && fought > glanced, $"{set}: glance {glanced} combat {fought}");
                Assert.Equal(AiState.Combat, guard.State);
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Sprinting_up_behind_a_guard_draws_a_glance_and_then_combat()
    {
        foreach (var (set, classes) in Sets())
        {
            var world = AiWorlds.World(classes, AiWorlds.Room(), new[] { AiWorlds.Guard(2, "guard", Striker, new Vector3(0, 0, 200), 0) });
            world.Scripts.Execute("chr_invincible 0 1");
            var guard = AiWorlds.Brain(world, "guard");
            int glanced = -1, fought = -1;
            for (int i = 0; i < 600 && fought < 0; i++)
            {
                AiWorlds.StepToward(world, new Vector3(0, 0, 140), sprint: true);
                if (glanced < 0 && guard.State == AiState.Glance)
                {
                    glanced = world.Tick;
                    Assert.Equal((ContactKind.InterestingSound, AiAwareness.Suspicious), (guard.Ai.Knowledge.Top!.Kind, guard.Awareness));
                }
                if (guard.State == AiState.Combat) fought = world.Tick;
            }
            output.WriteLine($"{set}: glance at {glanced}, combat at {fought}, konoko at {world.Player!.Position.Z:F1}; {Trace(guard)}");
            Assert.True(glanced > 0 && fought > glanced && fought - glanced <= 120, $"{set}: glance {glanced} combat {fought}");
            Assert.Equal(AiAwareness.Alerted, guard.Awareness);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_shot_in_the_next_room_draws_it_through_the_closed_door_but_running_and_fighting_do_not()
    {
        // A locked door in a wall at z 100; the guard 30 units behind it, its back to the door; Konoko runs back and forth
        // between z 50 and 90 (footsteps 80: within reach but for the door) and makes melee and danger noises; then a shot.
        foreach (var (set, classes) in Sets())
        foreach (bool open in new[] { false, true })
        {
            var door = DoorTests.Door(1, z: 100);
            var (collision, pieces, faces) = AiWorlds.TwoRoomsWithDoor(door, 100);
            var world = AiWorlds.World(classes, collision, new[] { AiWorlds.Guard(2, "guard", Striker, new Vector3(0, 0, 130), 0) },
                open ? "" : "door_lock 1", new[] { door }, pieces, faces);
            if (open)
            {
                world.Scripts.Execute("door_open 1");
                for (int i = 0; i < 120; i++) world.Step();
            }
            Assert.Equal(!open, world.Doors.All[0].Closed);
            var guard = AiWorlds.Brain(world, "guard");
            int heardAt = -1;
            for (int i = 0; i < 600 && heardAt < 0; i++)
            {
                AiWorlds.StepToward(world, new Vector3(0, 0, i / 60 % 2 == 0 ? 90 : 50));
                if (i % 100 == 50) world.Scripts.Execute("ai2_debug_makesound melee 150");
                if (i % 100 == 75) world.Scripts.Execute("ai2_debug_makesound danger 150");
                if (guard.Ai.Knowledge.Top is not null) heardAt = world.Tick;
            }
            output.WriteLine($"{set} door {(open ? "open" : "closed")}: heard at {heardAt}; {Trace(guard)}");
            if (open)
            {
                Assert.True(heardAt > 0);
                continue;
            }
            Assert.Equal(-1, heardAt);
            Assert.Equal((AiState.Job, AiAwareness.Unaware), (guard.State, guard.Awareness));

            world.PlayerBrain.Input = AiWorlds.Move(Vector2.Zero);
            world.Scripts.Execute("ai2_debug_makesound gunshot 300");
            world.Step();
            Assert.Equal((AiState.Pursuit, CharacterAlert.High, "pursuit GoTo"), (guard.State, guard.Ai.Alert.Level, guard.Activity));
            Assert.Equal(ContactKind.GunshotSound, guard.Ai.Knowledge.Top!.Kind);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void It_investigates_a_shot_looks_around_600_ticks_and_returns_to_its_job_when_the_contact_is_forgotten()
    {
        foreach (var (set, classes) in Sets())
        {
            var world = AiWorlds.World(classes, AiWorlds.Room(), new[] { AiWorlds.Guard(2, "guard", Striker, new Vector3(0, 0, 150), 0) });
            var guard = AiWorlds.Brain(world, "guard");
            world.Scripts.Execute("ai2_debug_makesound gunshot 300");
            world.Step();
            world.Player!.Controller.Teleport(new Vector3(0, 0, -3000));   // she is gone
            Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo), (guard.State, guard.Ai.Mode));
            int arrived = -1, back = -1;
            for (int i = 0; i < 6000 && back < 0; i++)
            {
                world.Step();
                if (arrived < 0 && guard.Activity.StartsWith("look around", StringComparison.Ordinal)) arrived = world.Tick;
                if (guard.State == AiState.Job) back = world.Tick;
            }
            var forgotten = guard.Ai.Knowledge.Find(world.Player);
            output.WriteLine($"{set}: arrived at {arrived}, back on the job at {back}, guard at {guard.Character.Fighter.Position}; {Trace(guard)}");
            Assert.InRange(arrived, 100, 400);
            Assert.InRange(Vector2.Distance(guard.Character.Fighter.Ground, Vector2.Zero), 0, AiBrain.ArriveDistance + 2);
            Assert.Equal(arrived + 900 + 3600, back);   // strong 900, weak 3600; the decay paused on the way there
            Assert.Equal((ContactStrength.Forgotten, CharacterAlert.High), (forgotten!.Strength, guard.Ai.Alert.Level));
            Assert.Empty(world.Brains.Unsticks);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_guard_sees_Konoko_through_glass()
    {
        // Two guards facing Konoko 150 units away: a glass pane between her and the first, a wall between her and the second.
        foreach (var (set, classes) in Sets())
        {
            var collision = AiWorlds.Room()
                .Add(new Vector3(-60, 0, 74), new Vector3(-20, 60, 76), seeThrough: true)
                .Add(new Vector3(20, 0, 74), new Vector3(60, 60, 76));
            var world = AiWorlds.World(classes, collision, new[]
            {
                AiWorlds.Guard(2, "glass", Striker, new Vector3(-40, 0, 150), 180),
                AiWorlds.Guard(3, "wall", Striker, new Vector3(40, 0, 150), 180),
            });
            world.Player!.Controller.Teleport(new Vector3(0, 0, 0));
            var glass = AiWorlds.Brain(world, "glass");
            var wall = AiWorlds.Brain(world, "wall");
            for (int i = 0; i < AiVision.LookPeriod + 2; i++) world.Step();
            output.WriteLine($"{set}: glass {Trace(glass)}; wall {Trace(wall)}");
            Assert.Equal(AiState.Combat, glass.State);
            Assert.Equal((AiState.Job, (AiContact?)null), (wall.State, wall.Ai.Knowledge.Top));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Scenarios_are_tick_for_tick_reproducible()
    {
        foreach (var (set, classes) in Sets())
        {
            var runs = new List<ulong>[2];
            for (int r = 0; r < 2; r++)
            {
                var world = AiWorlds.World(classes, AiWorlds.Room(), new[]
                {
                    AiWorlds.Guard(2, "guard", Striker, new Vector3(0, 0, 200), 0),
                    AiWorlds.Guard(3, "other", Striker, new Vector3(60, 0, 260), 270, CharacterAlert.Lull),
                });
                runs[r] = new List<ulong>();
                for (int i = 0; i < 900; i++)
                {
                    AiWorlds.StepToward(world, new Vector3(0, 0, 140), sprint: true);
                    runs[r].Add(world.StateHash());
                }
                Assert.Equal(AiState.Combat, AiWorlds.Brain(world, "guard").State);
            }
            Assert.Equal(runs[0], runs[1]);
            output.WriteLine($"{set}: {runs[0].Count} hashes equal, last {runs[0][^1]:x16}");
        }
    }
}
```

Create `tests/OniNextgen.Formats.Tests/RealDataTests/AiRealDataTests.cs`:
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The AIs of levels 1 and 2 with their real data on a flat floor (both sets).</summary>
public class AiRealDataTests(ITestOutputHelper output)
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_and_2_ais_get_profiles_without_warnings()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            foreach (int number in new[] { 1, 2 })
            {
                using var level = LevelDataLoader.Load(data, number, armory);
                var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
                var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { Scripts = false });
                world.Start();
                foreach (var p in level.Placements.Where(p => !p.IsPlayer)) world.Characters.Spawn(p.Name, force: true);
                var ais = world.Ai.Ais.ToList();
                Assert.Equal(number == 1 ? 57 : 38, ais.Count);
                foreach (var (c, brain) in ais)
                {
                    var profile = brain.Ai.Profile;
                    var p = c.Placement!;
                    Assert.Equal(p.CombatId, profile.Combat.Id == -1 ? -1 : profile.Combat.Id);
                    Assert.Equal((p.InitialAlert, p.MinimumAlert, p.InvestigateAlert, p.LostContact),
                        (profile.InitialAlert, profile.MinimumAlert, profile.InvestigateAlert, profile.Lost));
                    Assert.Same(c.Fighter.Setup.Ai, profile.Class);
                    Assert.Equal(unchecked(number * 1_000_003 + (int)p.Id), profile.Seed);
                    Assert.Equal((AiState.Job, profile.InitialAlert), (brain.State, brain.Ai.Alert.Level));
                }
                Assert.DoesNotContain(world.Log.Diagnostics, d => d.Message.Contains("combat profile"));
                output.WriteLine($"{set} level {number}: {ais.Count} AIs; combat ids " +
                                 string.Join(", ", ais.GroupBy(a => a.Brain.Ai.Profile.Combat.Id).OrderBy(g => g.Key).Select(g => $"{g.Key}×{g.Count()}")));
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_runs_600_ticks_of_scripts_with_ais_and_no_errors()
    {
        // From the save points whose first 600 ticks have AIs (the training's start has none): 2, 1, 2 and 4 of them; at
        // save point 2 the office thug A_t48 sees Konoko and fights her.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data));
            var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
            foreach (var (savePoint, count) in new[] { (1, 2), (2, 1), (3, 2), (5, 4) })
            {
                var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { AutoDismissModals = true, SavePoint = savePoint });
                world.Start();
                for (int i = 0; i < 600; i++) world.Step();
                var ais = world.Ai.Ais.ToList();
                output.WriteLine($"{set} save point {savePoint}: " +
                                 string.Join("; ", ais.Select(a => $"{a.Character.Name} {a.Brain.State} {a.Brain.Ai.Alert.Level} clock {a.Brain.Ai.Clock} '{a.Brain.Activity}'")));
                Assert.Equal(0, world.Log.Errors);
                Assert.Equal(count, ais.Count);
                // Kerr and Griffin stand passive at save point 1: their clocks are frozen (ruling "Passivity").
                Assert.All(ais, a => Assert.Equal(a.Brain.Activity == "passive" ? 0 : 600, a.Brain.Ai.Clock));
            }
        }
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~AiBrainTests|FullyQualifiedName~ScriptedBrainTests"`
Expected: FAIL: the build stops with errors such as `error CS0246: The type or namespace name 'AiProfile' could not be
found`, `'AiBrain' could not be found`, `The name 'AiState' does not exist in the current context` and
`'ScriptedBrain' does not contain a definition for 'Ai'`.

- [ ] **Step 3: The profile**

Create `src/OniNextgen.Simulation/Ai/AiProfile.cs`:
```csharp
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// Everything an AI's perception and state machine read about one character (R-Profiles, ai.md §1): its class's AI
/// block, its combat profile (CMBT), the CHAR placement's alert levels (initial, minimum, job start, investigate),
/// pursuit modes (strong-unseen, weak-unseen, strong-seen, weak-seen), lost behaviour, alarm groups and flags, and the
/// seed of its random numbers (ruling "Determinism").
/// </summary>
public sealed record AiProfile(OnccAi Class, CombatProfile Combat, CharacterAlert InitialAlert, CharacterAlert MinimumAlert,
    CharacterAlert JobStartAlert, CharacterAlert InvestigateAlert, IReadOnlyList<CharacterPursuit> Pursuit, CharacterLostBehavior Lost,
    uint AlarmGroups, bool NonCombatant, bool Omniscient, int Seed)
{
    /// <summary>The alert levels of a character without a CHAR placement [L]: lull, lull, low, medium.</summary>
    public static readonly IReadOnlyList<CharacterAlert> DefaultAlert =
        new[] { CharacterAlert.Lull, CharacterAlert.Lull, CharacterAlert.Low, CharacterAlert.Medium };

    /// <summary>The pursuit modes of a character without a CHAR placement [L]: Move, Forget, Hunt, Look.</summary>
    public static readonly IReadOnlyList<CharacterPursuit> DefaultPursuit =
        new[] { CharacterPursuit.Move, CharacterPursuit.Forget, CharacterPursuit.Hunt, CharacterPursuit.Look };

    /// <summary>
    /// The profile of <paramref name="character"/>: its class's AI block (<see cref="FighterSetup.Ai"/>) and, from its
    /// CHAR placement, the combat profile (an unknown id warns once and uses <see cref="CombatProfile.BuiltIn"/>), alert,
    /// pursuit, lost behaviour, alarm groups and flags. Characters without a placement (<c>chr_create</c>'s AISA
    /// setups) get the original's defaults [L]: <see cref="DefaultAlert"/>, <see cref="DefaultPursuit"/>, ReturnToJob,
    /// no alarm groups and the built-in combat profile (AISA setups name none). The seed is
    /// <c>level × 1 000 003 + id</c>: the placement id, else the script id, else the creation index.
    /// </summary>
    public static AiProfile For(ScriptCharacter character, LevelWorld world)
    {
        var ai = character.Fighter.Setup.Ai;
        int id = character.Placement is { } p ? (int)p.Id : character.ScriptId ?? character.Index;
        int seed = unchecked(world.Data.Number * 1_000_003 + id);
        if (character.Placement is not { } placement)
            return new AiProfile(ai, CombatProfile.BuiltIn, DefaultAlert[0], DefaultAlert[1], DefaultAlert[2], DefaultAlert[3],
                DefaultPursuit, CharacterLostBehavior.ReturnToJob, 0, false, false, seed);
        var combat = world.Data.CombatProfile(placement.CombatId,
            m => world.Log.Report(new BslDiagnostic(BslSeverity.Warning, new SourcePos(character.Name, 0), m)));
        return new AiProfile(ai, combat, placement.InitialAlert, placement.MinimumAlert, placement.JobStartAlert,
            placement.InvestigateAlert, placement.Pursuit, placement.LostContact, placement.AlarmGroups, placement.NonCombatant,
            placement.Omniscient, seed);
    }

    /// <summary>The pursuit mode for a contact of <paramref name="strength"/>; <paramref name="seen"/>: the AI is at least medium alert [L].</summary>
    public CharacterPursuit PursuitFor(ContactStrength strength, bool seen) =>
        Pursuit[(strength >= ContactStrength.Strong ? 0 : 1) + (seen ? 2 : 0)];
}
```

- [ ] **Step 4: The state machine**

Create `src/OniNextgen.Simulation/Ai/AiBrain.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// What an AI is doing (ai.md §3): its job, the first glance at a new contact, a pursuit (going to the contact, looking
/// around, the CHAR's pursuit modes), combat, an alarm run, or panic (Task 10).
/// </summary>
public enum AiState { Job, Glance, Pursuit, Combat, Alarm, Panic }

/// <summary>What the awareness indicator shows (the user's decision, spec §3): nothing, "?" or "!".</summary>
public enum AiAwareness { Unaware, Suspicious, Alerted }

/// <summary>
/// What the AI wants its body (<see cref="ScriptedBrain"/>) to do this tick: <see cref="MoveTo"/> an errand to that
/// point (running when <see cref="Run"/>), <see cref="Face"/> turn to that world direction (x, z), <see cref="Fight"/>
/// the sparring target, <see cref="Play"/> a one-off animation (Task 10); none of them in the job state, where the body
/// runs its job. <see cref="Activity"/> is the label's text ("" in the job: the path's).
/// </summary>
public readonly record struct AiDecision(AiState State, Vector3? MoveTo, bool Run, Vector2? Face, Fighter? Fight, AnimationType? Play,
    string Activity);

/// <summary>
/// One AI's knowledge, alert and state machine (ai.md §2.3, §3; R-Knowledge, R-Alert, R-Investigate; rulings "Combat
/// body", "Pursuit modes", "Unimportant noises"), the original's rules [L] in our structure. All its timers count its own
/// <see cref="Clock"/>, which advances once per Perception phase in which it is not passive.
/// <para>New knowledge about a hostile (<see cref="See"/>, <see cref="Hear"/>, <see cref="Hurt"/>) reaches the state
/// machine only when it concerns the most important contact. On the job (unless locked into an IgnorePlayer path point)
/// it raises the alert to the kind's level; a rise to combat with a character (a central sight, a hit) starts
/// <see cref="AiState.Combat"/>; at lull alert nothing else happens; otherwise it starts a pursuit: at once to the
/// contact (<see cref="CharacterPursuit.GoTo"/>) when the alert is at least medium and the contact is within the combat
/// profile's pursuit distance, else a <see cref="AiState.Glance"/> towards it for <see cref="GlanceTicks"/> (a lazy one
/// below medium alert: it does not look again until its body has turned or the glance is over), after which it goes
/// there if its alert is at least the CHAR's investigate level and the contact within the pursuit distance, else it
/// forgets. Reaching the contact (within <see cref="ArriveDistance"/>) starts a <see cref="LookAroundTicks"/> look-around;
/// then, if it would still pursue (alert and distance from where it left its job), the CHAR's pursuit mode for the
/// contact's strength and alert takes over; a forgotten contact runs the lost behaviour (return to the job, keep
/// looking, or run for an alarm if it was ever certain of the enemy). A contact's decay pauses while the AI goes to it
/// [L]. In combat the target's last known position follows the target; when its contact is no longer definite the AI
/// switches to another definite contact or pursues the target from where it actually is (D9), and its alert drops to
/// high; a target that dies gives way to another strong contact, else the AI walks to the body, looks for the class's
/// InvestigateBodyDelay and returns to its job (the original kept walking back to the body [L]: fixed). Non-combatants
/// never fight or pursue (Task 10 adds their panic).</para>
/// </summary>
public sealed class AiBrain
{
    /// <summary>The look-around on reaching a contact; the combat target check period; a Look mode's scan direction lasts this long [L].</summary>
    public const int LookAroundTicks = 600, CombatCheckPeriod = 5, LookMinTicks = 100, LookMaxTicks = 200;

    /// <summary>A pursuit arrives this close to the contact [L]; the look-around and the Look and Glance modes scan this far each way (degrees).</summary>
    public const float ArriveDistance = 12, LookAroundAngle = 70, ScanAngle = 45;

    /// <summary>A glance's body has turned once its facing is this close to the glance direction (radians).</summary>
    public const float TurnedTolerance = 0.1f;

    private enum Check { Initial, PostGlance, PostArrival, ChangeTarget }

    private readonly AiTimers _timers;
    private bool _pursueDanger, _certain, _body, _lookAround, _turned = true;
    private int _scanUntil;
    private float _scanBase, _scanOffset;
    private Vector3 _position;
    private Vector3? _jobLocation;

    public AiBrain(AiProfile profile)
    {
        Profile = profile;
        _timers = AiTimers.From(profile.Class);
        Knowledge = new AiKnowledge(_timers, profile.Omniscient);
        Alert = new AiAlert(profile.InitialAlert, profile.MinimumAlert, _timers);
        Random = new Random(profile.Seed);
    }

    public AiProfile Profile { get; }
    public AiKnowledge Knowledge { get; private set; }
    public AiAlert Alert { get; private set; }
    public AiState State { get; private set; }

    /// <summary>The contact it glances at, pursues or fights (null on the job).</summary>
    public AiContact? Focus { get; private set; }

    /// <summary>Whom it fights (in <see cref="AiState.Combat"/>).</summary>
    public Fighter? CombatTarget { get; private set; }

    /// <summary>Ticks it has perceived (Perception phases while not passive).</summary>
    public int Clock { get; private set; }

    /// <summary>Its own random numbers (ruling "Determinism"; seeded by <see cref="AiProfile.Seed"/>).</summary>
    public Random Random { get; }

    /// <summary>The pursuit mode in <see cref="AiState.Glance"/> (Glance) and <see cref="AiState.Pursuit"/>; None otherwise.</summary>
    public CharacterPursuit Mode { get; private set; }

    /// <summary>Ticks left of the timed mode: the first glance, the look-around (0: none).</summary>
    public int Delay { get; private set; }

    /// <summary>Ticks left in which it does not look (a lazy glance until the body has turned; 0: none).</summary>
    public int VisionDelay { get; private set; }

    /// <summary>R-Hearing's 6-in-240 count of its unimportant noises per cause.</summary>
    public UnimportantCounter Unimportant { get; private set; } = new();

    /// <summary>The body is locked into an IgnorePlayer path point: new knowledge changes nothing on the job [L].</summary>
    public bool LockedIn { get; set; }

    /// <summary>The body runs to an alarm console (<c>ai2_doalarm</c>, or <see cref="StartAlarm"/>).</summary>
    public bool AlarmRunning { get; set; }

    /// <summary>The lost behaviour FindAlarm: the body starts a run to the nearest ready alarm console (false: none).</summary>
    public Func<bool>? StartAlarm { get; set; }

    public AiAwareness Awareness => State switch
    {
        AiState.Job => AiAwareness.Unaware,
        AiState.Glance or AiState.Pursuit => AiAwareness.Suspicious,
        _ => AiAwareness.Alerted,
    };

    /// <summary>The label text of the last decision.</summary>
    public string Activity { get; private set; } = "";

    /// <summary>How long a first glance at a contact of <paramref name="kind"/> lasts [L] (a forced target gets none).</summary>
    public static int GlanceTicks(ContactKind kind) => kind switch
    {
        ContactKind.UnimportantSound => 30,
        ContactKind.InterestingSound => 60,
        ContactKind.DangerSound => 90,
        ContactKind.MeleeSound or ContactKind.GunshotSound => 120,
        ContactKind.Glimpse or ContactKind.Sight => 180,
        ContactKind.HitMelee or ContactKind.HitGun => 600,
        ContactKind.Alarm => 300,
        _ => 0,
    };

    /// <summary>One Perception phase: the clock, the decay of contacts (paused for the contact it goes to) and alert, the timed modes.</summary>
    public void Tick()
    {
        Clock++;
        var focus = Focus;
        if (State == AiState.Pursuit && Mode == CharacterPursuit.GoTo && focus is { Strength: > ContactStrength.Forgotten })
            focus.ChangedAt++;   // [L]: no decay while it goes there
        var before = focus?.Strength;
        Knowledge.Step(Clock);
        Alert.Step(Clock, State == AiState.Job && !LockedIn);
        if (State == AiState.Combat && CombatTarget is { Alive: true } target && focus is { Strength: ContactStrength.Definite })
            focus.LastKnown = target.Position;   // [L]: in combat it knows where the target is until it loses contact
        if (focus is not null && focus == Focus && focus.Strength < before) Degraded(focus);
        if (Delay > 0 && State is AiState.Glance or AiState.Pursuit && --Delay == 0) NextMode();
    }

    /// <summary>A look found <paramref name="target"/> (5b-1 perceives only characters hostile either way).</summary>
    public void See(Fighter target, Sighting sighting, bool hostile)
    {
        if (!hostile || sighting == Sighting.None) return;
        var c = sighting == Sighting.Sight
            ? Knowledge.Post(ContactKind.Sight, ContactStrength.Definite, target.Position, target, ContactPriority.Hostile, Clock)
            : Knowledge.Post(ContactKind.Glimpse, ContactStrength.Weak, target.Position, target, ContactPriority.Hostile, Clock);
        Notify(c);
    }

    /// <summary>A heard noise's contact (the AI system has already promoted a run of unimportant ones).</summary>
    public void Hear(HeardNoise heard, bool hostile)
    {
        if (!hostile) return;
        Notify(Knowledge.Post(heard.Kind, heard.Strength, heard.Where, heard.About, ContactPriority.Hostile, Clock));
    }

    /// <summary>It was hurt by <paramref name="attacker"/>: a definite (melee) or strong (gun) threat [L].</summary>
    public void Hurt(Fighter attacker, bool melee) => Notify(Knowledge.Hurt(attacker, melee, Clock));

    /// <summary>
    /// Whether it looks this Perception phase: not while a lazy glance turns its body (until turned or the delay runs
    /// out: then at once); else on its staggered schedule, every 59 ticks on the job, 15 glancing or pursuing, 5 in combat.
    /// Called once per Perception phase.
    /// </summary>
    public bool WantsLook(int index)
    {
        if (VisionDelay > 0)
        {
            if (_turned) VisionDelay = 0;
            else VisionDelay--;
            return VisionDelay == 0;
        }
        int period = State switch
        {
            AiState.Combat => CombatCheckPeriod,
            AiState.Pursuit => AiVision.PursuitPeriod,
            AiState.Glance => AiVision.GlancePeriod,
            _ => AiVision.LookPeriod,
        };
        return AiVision.LooksThisTick(Clock, index, period);
    }

    /// <summary>
    /// The decision for this tick. <paramref name="lockedIn"/>: the body stands on an IgnorePlayer path point;
    /// <paramref name="arrived"/>: the errand to <see cref="AiDecision.MoveTo"/> finished (or was skipped as stuck).
    /// </summary>
    public AiDecision Think(Fighter self, bool lockedIn, bool arrived)
    {
        _position = self.Position;
        LockedIn = lockedIn;
        if (AlarmRunning && State is AiState.Job or AiState.Glance or AiState.Pursuit)
        {
            if (State == AiState.Job) _jobLocation = _position;
            State = AiState.Alarm;
            Mode = CharacterPursuit.None;
            Delay = VisionDelay = 0;
        }
        else if (!AlarmRunning && State == AiState.Alarm) ReturnToJob();
        if (arrived && State == AiState.Pursuit && Mode == CharacterPursuit.GoTo) Arrive();

        var decision = State switch
        {
            AiState.Job => new AiDecision(AiState.Job, null, false, null, null, null, ""),
            AiState.Alarm => new AiDecision(AiState.Alarm, null, false, null, null, null, ""),
            AiState.Combat => new AiDecision(AiState.Combat, null, false, null, CombatTarget, null, "fight"),
            _ => Pursue(),
        };
        _turned = decision.Face is not { } face || MathF.Abs(Wrap(MathF.Atan2(face.X, face.Y) - self.Facing)) < TurnedTolerance;
        Activity = decision.Activity;
        return decision;
    }

    /// <summary>
    /// <paramref name="character"/> left the world: its contact goes; if it was the focus, the AI goes to its next
    /// hostile contact when it would pursue it, else back to its job [L].
    /// </summary>
    public void Forget(Fighter character)
    {
        bool focused = Focus?.Character == character || CombatTarget == character;
        Knowledge.Remove(character);
        if (!focused) return;
        if (State == AiState.Combat) Alert.LeaveCombat(Clock);
        Focus = null;
        CombatTarget = null;
        if (State != AiState.Alarm
            && Knowledge.Contacts.FirstOrDefault(c => c.Strength > ContactStrength.Forgotten && c.Priority >= ContactPriority.Hostile) is { } next)
        {
            Focus = next;
            if (DesirePursuit(Check.ChangeTarget))
            {
                _body = _lookAround = false;
                Delay = 0;
                Mode = CharacterPursuit.GoTo;
                BeginMode();
                return;
            }
        }
        if (State != AiState.Alarm) ReturnToJob();
    }

    /// <summary>A revived character: fresh knowledge, its initial alert, its job.</summary>
    public void Reset()
    {
        Knowledge = new AiKnowledge(_timers, Profile.Omniscient);
        Alert = new AiAlert(Profile.InitialAlert, Profile.MinimumAlert, _timers);
        Unimportant = new UnimportantCounter();
        LockedIn = AlarmRunning = false;
        ReturnToJob();
    }

    public void Hash(StateHasher hasher)
    {
        hasher.Add(Clock);
        hasher.Add((int)State | (int)Mode << 4 | (_pursueDanger ? 1 << 8 : 0) | (_certain ? 1 << 9 : 0) | (_body ? 1 << 10 : 0)
                   | (_lookAround ? 1 << 11 : 0) | (_turned ? 1 << 12 : 0) | (LockedIn ? 1 << 13 : 0) | (AlarmRunning ? 1 << 14 : 0));
        hasher.Add(Delay);
        hasher.Add(VisionDelay);
        hasher.Add(Focus is null ? -2 : Focus.Character?.Id ?? -1);
        hasher.Add(CombatTarget?.Id ?? -1);
        hasher.Add(_scanUntil);
        hasher.Add(_scanBase);
        hasher.Add(_scanOffset);
        hasher.Add(_jobLocation ?? new Vector3(float.NaN));
        Knowledge.Hash(hasher);
        Alert.Hash(hasher);
        Unimportant.Hash(hasher);
    }

    /// <summary>R-Knowledge: new knowledge in each state.</summary>
    private void Notify(AiContact contact)
    {
        switch (State)
        {
            case AiState.Job:
                NotifyCasual(contact);
                break;
            case AiState.Glance or AiState.Pursuit:
                NotifyPursuit(contact);
                break;
            case AiState.Alarm when contact.Kind is ContactKind.HitMelee or ContactKind.HitGun && contact == Knowledge.Top:
                // 5b-1 stand-in for the alarm state's rules (5b-4): it fights back when hurt, else runs on.
                Alert.Raise(CharacterAlert.Combat, Clock);
                EnterCombat(contact);
                break;
            case AiState.Alarm:
                if (contact == Knowledge.Top) Alert.Raise(AiAlert.For(contact.Kind), Clock);
                break;
        }
    }

    /// <summary>R-Alert in the casual states [L]: the alert, combat, and (on the job) the start of a pursuit.</summary>
    private void NotifyCasual(AiContact contact)
    {
        if (State == AiState.Job && LockedIn) return;
        if (contact != Knowledge.Top || contact.Strength <= ContactStrength.Forgotten) return;
        var to = AiAlert.For(contact.Kind);
        if (to >= Alert.Level)
        {
            Alert.Raise(to, Clock);
            if (to == CharacterAlert.Combat && contact.Character is { Alive: true } && !Profile.NonCombatant)
            {
                EnterCombat(contact);
                return;
            }
        }
        if (Alert.Level == CharacterAlert.Lull || Profile.NonCombatant) return;
        if (State == AiState.Job) EnterPursuit(contact);
    }

    /// <summary>R-Investigate: new knowledge while glancing or pursuing [L].</summary>
    private void NotifyPursuit(AiContact contact)
    {
        NotifyCasual(contact);
        if (State is not (AiState.Glance or AiState.Pursuit)) return;
        _pursueDanger = Alert.Level >= CharacterAlert.Medium;
        var best = Knowledge.Top;
        if (best != Focus)
        {
            if (best is not { Priority: >= ContactPriority.Hostile, Strength: > ContactStrength.Forgotten }) return;
            Focus = best;   // a new, more important threat
        }
        if (!DesirePursuit(Check.ChangeTarget)) return;
        _body = _lookAround = false;
        Delay = 0;
        Mode = CharacterPursuit.GoTo;
        BeginMode();
    }

    private void EnterCombat(AiContact contact)
    {
        if (Profile.NonCombatant) return;
        if (State == AiState.Job) _jobLocation = _position;
        State = AiState.Combat;
        Focus = contact;
        CombatTarget = contact.Character;
        Mode = CharacterPursuit.None;
        Delay = VisionDelay = 0;
        _body = _lookAround = false;
    }

    /// <summary>The start of a pursuit [L]: at once to a danger within reach, else a glance first.</summary>
    private void EnterPursuit(AiContact contact)
    {
        if (State == AiState.Job) _jobLocation = _position;
        Focus = contact;
        CombatTarget = null;
        _body = _lookAround = false;
        _certain = contact.Highest >= ContactStrength.Definite;
        _pursueDanger = Alert.Level >= CharacterAlert.Medium;
        Delay = 0;
        if (_pursueDanger && DesirePursuit(Check.Initial))
        {
            State = AiState.Pursuit;
            Mode = CharacterPursuit.GoTo;
        }
        else
        {
            State = AiState.Glance;
            Mode = CharacterPursuit.Glance;
            Delay = GlanceTicks(contact.Kind);
            if (!_pursueDanger) VisionDelay = Delay;   // a lazy glance: no looks until the body has turned
        }
        ChangeMode();
        BeginMode();
    }

    /// <summary>Starts <see cref="Mode"/>.</summary>
    private void BeginMode()
    {
        switch (Mode)
        {
            case CharacterPursuit.Forget:
                Lost();
                return;
            case CharacterPursuit.Look or CharacterPursuit.Glance:
                if (State != AiState.Glance) State = AiState.Pursuit;
                _scanBase = Focus is { } f ? MathF.Atan2(f.LastKnown.X - _position.X, f.LastKnown.Z - _position.Z) : 0;
                _scanOffset = 0;
                _scanUntil = State == AiState.Glance ? int.MaxValue : Clock;   // a first glance looks straight at it
                return;
            default:
                State = AiState.Pursuit;   // GoTo, and Wait, Move, Hunt: stand still [L]
                return;
        }
    }

    /// <summary>A timed mode ran out [L].</summary>
    private void NextMode()
    {
        if (State == AiState.Glance)
        {
            State = AiState.Pursuit;
            Mode = DesirePursuit(Check.PostGlance) ? CharacterPursuit.GoTo : CharacterPursuit.Forget;
            BeginMode();
        }
        else if (_lookAround)
        {
            _lookAround = false;
            if (_body || !DesirePursuit(Check.PostArrival))
            {
                Mode = CharacterPursuit.Forget;
                BeginMode();
            }
            else if (ChangeMode()) BeginMode();
        }
    }

    /// <summary>Reached the contact (or the body): the look-around, or the look at the body.</summary>
    private void Arrive()
    {
        Mode = CharacterPursuit.Look;
        _lookAround = true;
        Delay = _body ? Math.Max(1, Profile.Class.InvestigateBodyDelay) : LookAroundTicks;
        BeginMode();
    }

    /// <summary>The focus contact weakened [L].</summary>
    private void Degraded(AiContact contact)
    {
        if (State == AiState.Combat)
        {
            if (contact.Strength == ContactStrength.Dead) TargetDied();
            else if (contact.Strength < ContactStrength.Definite) LostContact();
        }
        else if (State is AiState.Glance or AiState.Pursuit && ChangeMode()) BeginMode();
    }

    /// <summary>The target died: another strong contact, else the body [L].</summary>
    private void TargetDied()
    {
        var dead = Focus!;
        var next = Best(ContactStrength.Strong, dead);
        if (next is { Strength: ContactStrength.Definite })
        {
            EnterCombat(next);
            return;
        }
        Alert.LeaveCombat(Clock);
        if (next is not null)
        {
            State = AiState.Pursuit;
            EnterPursuit(next);
            return;
        }
        State = AiState.Pursuit;
        Focus = dead;
        CombatTarget = null;
        _body = true;
        _lookAround = false;
        Delay = 0;
        Mode = CharacterPursuit.GoTo;
        BeginMode();
    }

    /// <summary>The target is no longer definite: another definite contact, else pursue it from where it is (D9) [L].</summary>
    private void LostContact()
    {
        var target = Focus!;
        if (Best(ContactStrength.Definite, target) is { } next)
        {
            EnterCombat(next);
            return;
        }
        Alert.LeaveCombat(Clock);
        State = AiState.Pursuit;
        EnterPursuit(target);
    }

    /// <summary>The most important other living hostile contact at least <paramref name="strength"/>.</summary>
    private AiContact? Best(ContactStrength strength, AiContact except) =>
        Knowledge.Contacts.FirstOrDefault(c => c != except && c.Character is { Alive: true } && c.Strength >= strength
                                               && c.Priority >= ContactPriority.Hostile);

    /// <summary>The pursuit mode for the focus's strength and the alert [L]; true when it changed.</summary>
    private bool ChangeMode()
    {
        if (Delay > 0 || Focus is not { } focus) return false;
        CharacterPursuit next;
        bool forced = false;
        if (Mode == CharacterPursuit.Forget)
        {
            next = Mode;
            forced = true;
        }
        else
        {
            bool seen = Alert.Level >= CharacterAlert.Medium;
            switch (focus.Strength)
            {
                case ContactStrength.Definite or ContactStrength.Strong or ContactStrength.Weak:
                    if (focus.Strength == ContactStrength.Definite) _certain = true;
                    next = Profile.PursuitFor(focus.Strength, seen);
                    break;
                case ContactStrength.Forgotten:
                    if (Profile.Lost == CharacterLostBehavior.KeepLooking) return false;
                    next = CharacterPursuit.Forget;
                    forced = true;
                    break;
                default:
                    // Dead: walk to the body, look, return (the original went back to the body for ever [L]).
                    _body = true;
                    _lookAround = false;
                    Mode = CharacterPursuit.GoTo;
                    return true;
            }
        }
        if (next == CharacterPursuit.None) return false;
        if (next != CharacterPursuit.Forget && next == Mode) return false;
        if (Mode == CharacterPursuit.GoTo && !forced) return false;   // a GoTo is not interrupted
        Mode = next;
        return true;
    }

    /// <summary>Whether it would pursue its focus [L]: alert at least the investigate level and within the pursuit distance.</summary>
    private bool DesirePursuit(Check check)
    {
        if (Alert.Level < Profile.InvestigateAlert) return false;
        float limit = Profile.Combat.PursuitDistance;
        if (limit <= 0) return true;   // pursuit distance 0: always
        // 5b-1: straight-line distances (5b-2: path distances). After arriving, or for a new target, measured from where
        // it left its job; before, from where it stands to the contact.
        if (check is Check.PostArrival or Check.ChangeTarget) return _jobLocation is not { } job || Vector3.Distance(_position, job) < limit;
        return Focus is { } f && Vector3.Distance(_position, f.LastKnown) < limit;
    }

    /// <summary>The lost behaviour [L]: an alarm run if it was certain of the enemy and finds a console, else the job.</summary>
    private void Lost()
    {
        if (!_body && Profile.Lost == CharacterLostBehavior.FindAlarm && _certain && StartAlarm?.Invoke() == true)
        {
            State = AiState.Alarm;
            Mode = CharacterPursuit.None;
            Delay = VisionDelay = 0;
            AlarmRunning = true;
            return;
        }
        ReturnToJob();
    }

    private void ReturnToJob()
    {
        State = AiState.Job;
        Focus = null;
        CombatTarget = null;
        Mode = CharacterPursuit.None;
        Delay = VisionDelay = 0;
        _body = _lookAround = false;
        _jobLocation = null;
    }

    /// <summary>The decision while glancing or pursuing.</summary>
    private AiDecision Pursue()
    {
        var focus = Focus!;
        switch (Mode)
        {
            case CharacterPursuit.GoTo:
                return new AiDecision(State, focus.LastKnown, _pursueDanger, null, null, null, _body ? "check body" : "pursuit GoTo");
            case CharacterPursuit.Look or CharacterPursuit.Glance:
                if (Clock >= _scanUntil)
                {
                    float range = (_lookAround && !_body ? LookAroundAngle : ScanAngle) * MathF.PI / 180;
                    _scanOffset = (float)(Random.NextDouble() * 2 - 1) * range;
                    _scanUntil = Clock + Random.Next(LookMinTicks, LookMaxTicks + 1);
                }
                float angle = _scanBase + _scanOffset;
                string text = State == AiState.Glance ? $"glance {Delay}" : _lookAround ? $"look around {Delay}" : $"pursuit {Mode}";
                return new AiDecision(State, null, false, new Vector2(MathF.Sin(angle), MathF.Cos(angle)), null, null, text);
            default:
                return new AiDecision(State, null, false, null, null, null, $"pursuit {Mode}");
        }
    }

    private static float Wrap(float a)
    {
        while (a > MathF.PI) a -= 2 * MathF.PI;
        while (a <= -MathF.PI) a += 2 * MathF.PI;
        return a;
    }
}
```

- [ ] **Step 5: The Perception phase**

Create `src/OniNextgen.Simulation/Ai/AiSystem.cs`:
```csharp
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// The AIs' perception (ruling "Perception phase"; R-Vision, R-Hearing, R-Knowledge): in every Perception phase, for
/// each living scripted AI that is not passive (its own or the level's switch, or a cutscene's), in creation order: its
/// clock and decay (<see cref="AiBrain.Tick"/>); the previous tick's hits and shots that hurt it (melee hits as definite,
/// shots as strong threats on the attacker, unless a friend hurt it [L]); every noise of the previous tick it hears
/// (<see cref="AiHearing.Hear"/> with its class's acuity and the level's doors), in emission order, about characters
/// hostile to it or it to them (the player not while it ignores her; noises without a cause only when they are danger,
/// melee or gunshot noises [L]), where a run of unimportant noises from one cause is promoted to an interesting one
/// (<see cref="UnimportantCounter"/>, the BSL variables <c>ai2_stopignoring_count</c> and <c>ai2_stopignoring_time</c>
/// [L]); and, when its look schedule says so (<see cref="AiBrain.WantsLook"/>), a look at every such character
/// (<see cref="AiVision.Look"/>; a contact already definite stays seen in the wider cone). A character that leaves the
/// world is forgotten by every AI; a revived one starts afresh.
/// </summary>
public sealed class AiSystem : ILevelSystem
{
    /// <summary>The BSL variables of the unimportant-noise promotion [L].</summary>
    public const string StopIgnoringCount = "ai2_stopignoring_count", StopIgnoringTime = "ai2_stopignoring_time";

    private readonly LevelWorld _world;

    public AiSystem(LevelWorld world)
    {
        _world = world;
        world.Variables.Define(StopIgnoringCount, BslValue.Of(UnimportantCounter.DefaultCount));
        world.Variables.Define(StopIgnoringTime, BslValue.Of(UnimportantCounter.DefaultTicks));
        world.Characters.Removed += gone =>
        {
            foreach (var (_, brain) in Ais) brain.Ai.Forget(gone.Fighter);
        };
        world.Characters.Revived += c => (c.Brain as ScriptedBrain)?.Ai.Reset();
    }

    /// <summary>Every character with a scripted brain, in creation order.</summary>
    public IEnumerable<(ScriptCharacter Character, ScriptedBrain Brain)> Ais =>
        _world.Characters.All.Where(c => c.Brain is ScriptedBrain).Select(c => (c, (ScriptedBrain)c.Brain));

    public void Register(CommandRegistry commands)
    {
    }

    public void Step(LevelPhase phase)
    {
        if (phase != LevelPhase.Perception || _world.AiPassive) return;
        int count = _world.Variables[StopIgnoringCount].Int, ticks = _world.Variables[StopIgnoringTime].Int;
        foreach (var (character, brain) in Ais.ToList())
        {
            var self = character.Fighter;
            if (!self.Alive || brain.Passive) continue;
            var ai = brain.Ai;
            ai.Tick();
            foreach (var hit in _world.Combat.Hits)
                if (hit.Victim == self && hit.Damage > 0 && Hurts(self, hit.Attacker)) ai.Hurt(hit.Attacker, melee: true);
            foreach (var shot in _world.Combat.Shots)
                if (shot.Victim == self && shot.Damage > 0 && shot.Owner is { } owner && Hurts(self, owner)) ai.Hurt(owner, melee: false);
            Hear(brain, self, count, ticks);
            if (ai.WantsLook(character.Index)) Look(brain, self);
        }
    }

    public void Hash(StateHasher hasher)
    {
        foreach (var (character, brain) in Ais)
        {
            hasher.Add(character.Index);
            brain.Ai.Hash(hasher);
        }
    }

    /// <summary>Whether <paramref name="self"/> perceives <paramref name="other"/> (ruling "What an AI perceives").</summary>
    public bool Perceives(ScriptedBrain brain, Fighter self, Fighter other) =>
        other != self && other.Alive && (Teams.Hostile(self.Team, other.Team) || Teams.Hostile(other.Team, self.Team))
        && !(other == _world.Player && brain.IgnorePlayer);

    /// <summary>A hurt from <paramref name="attacker"/> is knowledge unless a friend did it [L].</summary>
    private static bool Hurts(Fighter self, Fighter attacker) => attacker != self && !Teams.Friendly(self.Team, attacker.Team);

    private void Hear(ScriptedBrain brain, Fighter self, int count, int ticks)
    {
        var ai = brain.Ai;
        float acuity = ai.Profile.Class.EarshotRadius;
        foreach (var noise in _world.Noise.Heard)
        foreach (var heard in AiHearing.Hear(noise, self, acuity, _world.Doors.All))
        {
            bool hostile = heard.About is { } about
                ? Perceives(brain, self, about)
                : heard.Kind is ContactKind.DangerSound or ContactKind.MeleeSound or ContactKind.GunshotSound;
            if (!hostile) continue;
            var h = heard;
            if (h.Kind == ContactKind.UnimportantSound && ai.Unimportant.Count(h.About, ai.Clock, count, ticks))
                h = h with { Kind = ContactKind.InterestingSound };
            ai.Hear(h, true);
        }
    }

    private void Look(ScriptedBrain brain, Fighter self)
    {
        var ai = brain.Ai;
        var cone = ai.Profile.Class.Vision;
        foreach (var other in _world.Combat.Fighters)
        {
            if (!Perceives(brain, self, other)) continue;
            bool definite = ai.Knowledge.Find(other)?.Strength == ContactStrength.Definite;
            var seen = AiVision.Look(_world.Combat.Level, self, cone, other, definite);
            if (seen != Sighting.None) ai.See(other, seen, true);
        }
    }
}
```

In `src/OniNextgen.Simulation/Level/LevelWorld.cs`, replace
```csharp
        // R-StandIn: every created AI gets the scripted brain (also those created inside Start, before main runs).
        Add(Brains = new ScriptedBrains(this));
        Characters.BrainFactory = c => new ScriptedBrain(this, c, new SparringSettings { Seed = c.Index });
```
with
```csharp
        // Every created AI gets the scripted brain (also those created inside Start, before main runs).
        Add(Brains = new ScriptedBrains(this));
        Characters.BrainFactory = c => new ScriptedBrain(this, c, new SparringSettings { Seed = c.Index });
        // Ruling "Perception phase": after the noise channel, so the AIs hear the noises it has just handed over.
        Add(Ai = new AiSystem(this));
```
and replace
```csharp
    /// <summary>The scripted brains' commands and their unstick log (R-Path, R-StandIn).</summary>
    public ScriptedBrains Brains { get; }
```
with
```csharp
    /// <summary>The scripted brains' commands and their unstick log (R-Path, R-Alarm).</summary>
    public ScriptedBrains Brains { get; }

    /// <summary>The AIs' perception: hits, noises and looks become knowledge in the Perception phase (R-Vision, R-Hearing).</summary>
    public AiSystem Ai { get; }
```

- [ ] **Step 6: The body**

In `src/OniNextgen.Simulation/Level/ScriptedBrain.cs`, replace the whole `ScriptedBrain` class with its doc comment
(from `/// <summary>` / `/// The brain of a script-created AI in 5a …` down to the closing `}` of the class, the line
before `/// <summary>` / `/// The scripted brains' commands and bookkeeping …`) with:
```csharp
/// <summary>
/// The body of a script-created AI (scripted-characters.md §6.1; R-Path; spec §7.3, §7.15; 5b-1 ruling "Where the AI
/// state lives"): a job (its CHAR patrol path, or idle) and a current state (the job, or a path an <c>ai2_dopath</c>
/// started), driven by its <see cref="AiBrain"/> (<see cref="Ai"/>). A finished path that is not the job returns to the
/// job; a finished job leaves the character idle where it stands. Each tick it asks the AI for its decision and carries
/// it out: on the job it walks its path (ReturnToNearest: from the nearest movement point when it comes back); a
/// pursuit's <see cref="AiDecision.MoveTo"/> is an errand (path <c>pursuit</c>, run or walk, arriving within
/// <see cref="AiBrain.ArriveDistance"/>; skipped points are logged as unsticks), a <see cref="AiDecision.Face"/> turns
/// the body, combat drives the unchanged sparring brain against the AI's one target (it never picks one itself; the
/// 5a nearest-hostile trigger is gone). <c>ai2_attack</c> forces a target until it dies, whatever the AI thinks (5a;
/// Task 11 makes it a contact). Knocked down, it gets up the sparring brain's way. A revived character starts its job
/// again. R-Alarm (5a stand-in): <c>ai2_doalarm</c>, or the AI's FindAlarm, sends it running straight to a console's
/// marker (an errand like <c>ai2_dopath</c>); on arrival it uses the console (<see cref="Consoles.Use"/>) and goes back
/// to its job; after <see cref="AlarmGiveUpTicks"/> ticks it gives up. Path finding is milestone 5b-2.
/// </summary>
public sealed class ScriptedBrain : IBrain
{
    /// <summary>R-Alarm: an alarm run that has not reached its console after this many ticks is given up.</summary>
    public const int AlarmGiveUpTicks = 1200;

    /// <summary>The name of a pursuit's errand path (the unstick log names it).</summary>
    public const string PursuitPath = "pursuit";

    private readonly LevelWorld _world;
    private readonly SparringBrain _fight;
    private bool _currentIsJob, _restart, _arrived;
    private int _alarmUntil;
    private PathMovementMode _mode;
    private PathFollower? _errand;
    private Vector3? _errandTo;
    private AiState _last;

    public ScriptedBrain(LevelWorld world, ScriptCharacter character, SparringSettings fight)
    {
        _world = world;
        Character = character;
        // Ruling "Combat body": the sparring brain fights only the target the AI names.
        _fight = new SparringBrain(fight) { Candidate = _ => false };
        Ai = new AiBrain(AiProfile.For(character, world)) { StartAlarm = StartAlarm };
        if (character.Placement is { Job: CharacterJob.Patrol } placement)
        {
            if (world.Data.Characters.PathsById.TryGetValue(placement.PatrolId, out var path)) Job = path;
            else world.Log.Missing("path", placement.PatrolId.ToString(CultureInfo.InvariantCulture), new SourcePos(character.Name, 0));
        }
        StartJob();
    }

    public ScriptCharacter Character { get; }

    /// <summary>The AI: knowledge, alert and state machine (5b-1).</summary>
    public AiBrain Ai { get; }

    /// <summary>What the AI is doing.</summary>
    public AiState State => Ai.State;

    /// <summary>What the awareness indicator shows for it.</summary>
    public AiAwareness Awareness => Ai.Awareness;

    /// <summary>The job's path (null: the job is idle).</summary>
    public PatrolPath? Job { get; private set; }

    /// <summary>The path being followed (null: idle).</summary>
    public PathFollower? Current { get; private set; }

    /// <summary>Whether <see cref="Current"/> is the job.</summary>
    public bool OnJob => Current is not null && _currentIsJob;

    /// <summary><c>ai2_passive</c>: it does not think (stands; refuses <c>ai2_dopath</c>). Scripts still move it.</summary>
    public bool Passive { get; set; }

    /// <summary><c>ai2_makeignoreplayer</c>: the player is never its opponent.</summary>
    public bool IgnorePlayer { get; set; }

    /// <summary><c>ai2_attack</c>: the character it fights until that one dies, whatever its team, distance or lock-in.</summary>
    public Fighter? ForcedTarget { get; set; }

    /// <summary>Whether it fights (the AI is in combat, or a script forced a target).</summary>
    public bool Fighting => ForcedTarget is { Alive: true } || Ai.State == AiState.Combat;

    /// <summary>How it moves on its paths (path type 7, <c>ai2_setmovementmode</c>; a new path starts with it).</summary>
    public PathMovementMode Mode
    {
        get => Current?.Mode ?? _mode;
        set
        {
            _mode = value;
            if (Current is not null) Current.Mode = value;
        }
    }

    /// <summary>The console of the alarm run in progress (<c>ai2_doalarm</c>), or null.</summary>
    public ConsoleState? Alarm { get; private set; }

    /// <summary>The errand of a pursuit in progress (path <see cref="PursuitPath"/>), or null.</summary>
    public PathFollower? Errand => _errand;

    /// <summary>For the labels: <c>path patrol_56 #3</c>, <c>glance 42</c>, <c>pursuit GoTo</c>, <c>look around 312</c>, <c>fight konoko</c>, <c>passive</c>, <c>idle</c>.</summary>
    public string Activity { get; private set; } = "idle";

    /// <summary>R-Path: <c>ai2_dopath</c> replaces the current state with <paramref name="path"/> from its first point (not the job).</summary>
    public void DoPath(PatrolPath path)
    {
        Alarm = null;
        Follow(path);
        _currentIsJob = false;
    }

    /// <summary>
    /// R-Alarm: replaces the current state with a run (path <c>alarm &lt;id&gt;</c>: run mode, then the console's marker),
    /// which ends with the console's use; given up after <see cref="AlarmGiveUpTicks"/> ticks.
    /// </summary>
    public void DoAlarm(ConsoleState console)
    {
        var path = new PatrolPath(0, $"alarm {console.Id}", -1, false, new[]
        {
            new PathPoint(PathPointType.MovementMode, Value: (int)PathMovementMode.Run),
            new PathPoint(PathPointType.MoveToPoint, Point: console.Console.Marker),
        });
        Follow(path);
        _currentIsJob = false;
        Alarm = console;
        Ai.AlarmRunning = true;
        _alarmUntil = _world.Tick + AlarmGiveUpTicks;
    }

    /// <summary>R-Path: <c>ai2_setjobstate</c> makes the current state the job, keeping its progress.</summary>
    public void SetJobState()
    {
        if (Current is null) return;
        Job = Current.Path;
        _currentIsJob = true;
    }

    /// <summary>R-Death's revive: the next think starts the job again (the AI system resets the AI).</summary>
    internal void Restart() => _restart = true;

    /// <summary>
    /// R-FILM-PLAY [L]: the path being walked ends as if finished (its film is missing or refused): an errand returns
    /// to the job from its first point, the job leaves the character idle.
    /// </summary>
    public void EndPath()
    {
        EndAlarm();
        if (Current is null) return;
        if (!_currentIsJob && Job is not null) StartJob();
        else Current = null;
    }

    /// <summary>R-FILM-PLAY [L]: knocked down during a path's film: back to the job from its first point (idle without one).</summary>
    public void ReturnToJob()
    {
        EndAlarm();
        StartJob();
    }

    public CombatIntent Think(CombatWorld world, Fighter self)
    {
        if (_restart)
        {
            _restart = false;
            ForcedTarget = null;
            EndAlarm();
            DropErrand();
            StartJob();
        }
        if (Alarm is not null && _world.Tick >= _alarmUntil)
        {
            EndAlarm();   // R-Alarm: too long, back to the job
            StartJob();
        }
        if (ForcedTarget is { Alive: false }) ForcedTarget = null;
        if (Passive || _world.AiPassive)
        {
            Activity = "passive";
            return CombatIntent.None;
        }
        Current?.RunInstant(_world, self);
        bool lockedIn = Current?.LockedIn == true && ForcedTarget is null;
        var decision = Ai.Think(self, lockedIn, _arrived);
        _arrived = false;
        if (decision.State == AiState.Job && _last != AiState.Job) Current?.Resume(self.Ground);   // back from a pursuit or fight
        _last = decision.State;
        if (decision.MoveTo is null) DropErrand();

        var target = ForcedTarget ?? decision.Fight;
        bool fallen = Reactions.StanceOf(self.Controller) == Stance.Fallen;
        if (target is not null || fallen)
        {
            _fight.Forced = target;
            var intent = _fight.Think(world, self);
            Activity = target is null ? _fight.Activity : $"fight {_world.NameOf(target)}";
            return intent;
        }
        if (decision.MoveTo is { } to)
        {
            Activity = decision.Activity;
            return new CombatIntent(GoTo(self, to, decision.Run));
        }
        if (decision.Face is { } face)
        {
            Activity = decision.Activity;
            return new CombatIntent(new MovementIntent(Vector2.Zero, Face: face));
        }
        if (decision.State is not (AiState.Job or AiState.Alarm))
        {
            Activity = decision.Activity;   // a pursuit mode that stands still
            return CombatIntent.None;
        }
        return Follow(self);
    }

    /// <summary>The job or the alarm run: one tick of <see cref="Current"/>.</summary>
    private CombatIntent Follow(Fighter self)
    {
        if (Current is null)
        {
            Activity = "idle";
            return CombatIntent.None;
        }
        var move = Current.Step(_world, self);
        if (Current.Finished && Alarm is { } alarm)
        {
            // R-Alarm: arrived (or the point was skipped as stuck): use the console, then the job.
            EndAlarm();
            StartJob();
            _world.Consoles.Use(self, alarm);
            Activity = $"alarm {alarm.Id}";
            return CombatIntent.None;
        }
        if (Current.Finished)
        {
            // R-Path: a finished path returns to the job; a finished job leaves it idle.
            if (!_currentIsJob && Job is not null)
            {
                StartJob();
                move = Current!.Step(_world, self);
            }
            else Current = null;
        }
        Activity = Current?.Activity ?? "idle";
        return new CombatIntent(move);
    }

    /// <summary>A pursuit's errand to <paramref name="to"/> (a new one when the point moves); its end is the AI's arrival.</summary>
    private MovementIntent GoTo(Fighter self, Vector3 to, bool run)
    {
        if (_errand is null || _errandTo != to)
        {
            var path = new PatrolPath(0, PursuitPath, -1, false, new[]
            {
                new PathPoint(PathPointType.MovementMode, Value: (int)(run ? PathMovementMode.Run : PathMovementMode.Walk)),
                new PathPoint(PathPointType.MoveThroughPoint, Distance: AiBrain.ArriveDistance, Point: to),
            });
            _errand = new PathFollower(path, _world.Data.Objects.Flags);
            _errand.Unstuck += (p, index) => _world.Brains.ReportUnstuck(Character, p, index);
            _errandTo = to;
        }
        var move = _errand.Step(_world, self);
        if (_errand.Finished)
        {
            _arrived = true;
            DropErrand();
        }
        return move;
    }

    private void DropErrand()
    {
        _errand = null;
        _errandTo = null;
    }

    /// <summary>FindAlarm: a run to the nearest ready alarm console, as <c>ai2_doalarm</c> without one (false: none).</summary>
    private bool StartAlarm()
    {
        var at = Character.Fighter.Position;
        if (_world.Consoles.All.Where(k => k.IsAlarm && k.Ready).MinBy(k => Vector3.DistanceSquared(k.Console.Marker, at)) is not { } console)
            return false;
        DoAlarm(console);
        return true;
    }

    private void EndAlarm()
    {
        Alarm = null;
        Ai.AlarmRunning = false;
    }

    private void StartJob()
    {
        Current = null;
        if (Job is not null) Follow(Job);
        _currentIsJob = true;
    }

    private void Follow(PatrolPath path)
    {
        Current = new PathFollower(path, _world.Data.Objects.Flags) { Mode = _mode };
        Current.Unstuck += (p, index) => _world.Brains.ReportUnstuck(Character, p, index);
    }
}
```
(The usings are unchanged.) In the `ScriptedBrains` summary below it replace `(R-Path, R-StandIn, R-Alarm)` with
`(R-Path, R-Alarm)`, and in `ScriptedBrains.Hash` add the errand after the alarm line:
```csharp
            hasher.Add(brain.ForcedTarget?.Id ?? -1);
            hasher.Add(brain.Alarm?.Id ?? -1);
            hasher.Add(brain.Errand?.Index ?? -1);
```

- [ ] **Step 7: Record the brain in the docs**

In `docs/formats/ai.md` §2.2, replace the last sentence of the "Hearing as built" paragraph
(`Note [L]: the original posts an unimportant noise as a strong` … `with the brain (Task 9).`) with:
```
As in the original [L] (the user's choice: original
behaviour), every heard unimportant noise about a hostile is a strong contact: at lull alert it changes nothing, at
low alert or above it draws a 30-tick glance (the brain, §2.3).
```
In §2.3, insert before the paragraph that starts `A friendly or neutral contact only draws a lazy glance.`:
```
As built (5b-1, `AiBrain`, `AiSystem`): the Perception phase runs each living, non-passive AI in creation order: its
clock and decays, the previous tick's hits and shots that hurt it (not by a friend), the previous tick's noises it
hears (about characters hostile either way, the player unless ignored; noises without a cause only when danger, melee
or gunshot; a run of six unimportant ones from one cause each within 240 ticks becomes interesting), and its look on
the schedule of §2.1 (every 5 ticks in combat). Only knowledge about its most important contact moves the state
machine. Glances and looks turn the body (no separate head, §9). The pursuit's checks use straight-line distances:
before the glance and after it from where the AI stands to the contact, after the look-around and for a new target
from where it left its job (5b-2: path distances). Wait, Move and Hunt stand still. A dead contact is walked to and
looked at for InvestigateBodyDelay, then the AI returns to its job (the original went back to the body again and again
[L]: fixed). Characters without a CHAR placement get the original's defaults [L]: alert lull / lull / low / medium,
pursuit Move / Forget / Hunt / Look, ReturnToJob, the built-in combat profile. Non-combatants neither fight nor pursue
(their panic: §3). Measured on box worlds with level 1's real classes (both sets): Konoko walking up to 30 units
behind a guard is never heard (the walk's 25); walking to 20 units behind it, a lull guard hears 4 footsteps and does
nothing, a low guard glances at the first and fights 18 ticks later; sprinting up behind a low guard draws a glance
(sprint footsteps: interesting, 100) and combat 9 ticks later; a shot investigated 150 units away is reached after 207
ticks and forgotten 4,500 ticks later (strong 900 + weak 3,600; the decay pauses on the way).
```
Replace the heading `## 6. What our code has today (5a, `src/OniNextgen.Simulation`)` and its first bullet
(`- `Level/ScriptedBrain.cs`: job + current path, …` through `… profiles, alarm groups.`) with:
```
## 6. What our code has today (5b-1, `src/OniNextgen.Simulation`)

- `Ai/`: the AI-noise channel and its emitters (`AiNoise.cs`), vision (`AiVision.cs`), knowledge and alert
  (`AiKnowledge.cs`, `AiAlert.cs`), hearing (`AiHearing.cs`), the per-character profile (`AiProfile.cs`: class AI block,
  CMBT profile, CHAR alert, pursuit, lost behaviour, alarm groups, flags, seed), the state machine (`AiBrain.cs`: job,
  glance, pursuit, combat, alarm) and the Perception phase (`AiSystem.cs`).
- `Level/ScriptedBrain.cs`: the body: job + current path, passive, ignore-player, forced target (`ai2_attack`, 5a),
  alarm run (5a stand-in); it carries out its `AiBrain`'s decisions (pursuit errands, turns, the sparring brain against
  the AI's one target). The 5a nearest-hostile trigger (300 units, R-ClearLine) is gone.
```
and in the same section replace the bullet `- Read but unused: CHAR alert/alarm/pursuit/profile fields …` (three lines,
ending `ONWC AI sound radius, ONGS difficulty factors other than health.`) with:
```
- Not read: MELE, AKVA grids/AKAA. Read but unused: the CMBT range bands and behaviours, the ONGS difficulty
  factors (5b-3, 5b-4).
```
In `docs/formats/scripted-characters.md`, replace the bullet `- **R-StandIn:** an AI with no lock-in path point active, …`
(eight lines, ending `its candidates.`) with:
```
- **R-StandIn (5a; superseded in 5b-1 by perception, ai.md §2–§3, `AiBrain`):** an AI with no lock-in path point
  active, not passive, not ignoring the player (or the target is not the player), used the sparring brain against the
  nearest **hostile** (§11) living character within the brain's range and in sight (R-ClearLine) and resumed its path
  180 ticks after losing it. Since 5b-1 an AI fights only after a definite contact (a central sight, a melee or
  gunshot noise within 40 units) or being hit, against the one target its `AiBrain` names; a pursuit or a fight
  suspends the path, which resumes from the nearest movement point (ReturnToNearest) when the AI is back on its job.
  `ai2_attack c t` still forces t as its target until t dies (Task 11 makes it a forced contact).
  `ai2_makeignoreplayer c 1` hides the player from its perception.
```

- [ ] **Step 8: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~AiBrainTests|FullyQualifiedName~ScriptedBrainTests"`
Expected: PASS: 33 passed (21 `AiBrainTests`, 12 `ScriptedBrainTests`).

Run: `dotnet test --filter "FullyQualifiedName~AiScenarioTests|FullyQualifiedName~AiRealDataTests" --logger "console;verbosity=detailed"`
Expected: PASS: 9 passed, both sets printing the same lines, among them
```
 ae: konoko at 170.1 from tick 761; Job Unaware alert Low top / 'idle'
 ae Lull: heard 4 footsteps, glance at -1, combat at -1; Job Unaware alert Lull top UnimportantSound/Strong 'idle'
 ae Low: heard 3 footsteps, glance at 805, combat at 823; Combat Alerted alert Combat top Sight/Definite 'fight konoko'
 ae: glance at 109, combat at 118, konoko at 122.0; Combat Alerted alert Combat top Sight/Definite 'fight konoko'
 ae door closed: heard at -1; Job Unaware alert Low top / 'idle'
 ae door open: heard at 172; Pursuit Suspicious alert Medium top MeleeSound/Strong 'pursuit GoTo'
 ae: arrived at 207, back on the job at 4707, guard at <-3.315519, 0, 1.6058147>; Job Unaware alert High top GunshotSound/Forgotten 'idle'
 ae: glass Combat Alerted alert Combat top Sight/Definite 'fight konoko'; wall Job Unaware alert Low top / 'idle'
 ae level 1: 57 AIs; combat ids 0×50, 3×2, 6×4, 14×1
 ae level 2: 38 AIs; combat ids -1×3, 0×25, 2×1, 5×2, 6×6, 14×1
 ae save point 2: A_t48 Combat Combat clock 600 'fight char_0'
```

- [ ] **Step 9: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 1325 passed and 206 skipped without the data; 1531 passed and none skipped with it; the game builds with 0
errors and 0 warnings.

- [ ] **Step 10: The checks (the first task that changes behaviour)**

Run, one after the other: `WALK_HEADLESS=1 bash scripts/walk-check.sh`, `DUEL_HEADLESS=1 bash scripts/duel-check.sh`,
`RANGE_HEADLESS=1 bash scripts/range-check.sh`, `SCRIPT_HEADLESS=1 bash scripts/script-check.sh`,
`PLAYTHROUGH_HEADLESS=1 bash scripts/playthrough-check.sh`.
Expected: all exit 0: walk 30 `ok` lines; duel 12 lines and range 22 lines exactly as before (they use the sparring
brain directly); script-check every level `errors=0` with only the allow-listed stubs; the playthrough
prints (both sets the same, `[VANILLA]` like `[AE]`)
```
[AE] playthrough level 1 ae: stages 16/16 level 2 opening reached at tick 38801 errors=0 stubs=cm_jello missing=character demo3,character dum_train_shoot,character dum_train_shoot2,character dum_train_throw
[AE]   playthrough skip line 150: 3213 ticks, stopped by letterbox 0
[AE]   playthrough skip line 185: 514 ticks, stopped by end_cutscene
[AE]   playthrough skip line 227: 541 ticks, stopped by letterbox 0
[AE]   playthrough skip line 260: 4450 ticks, stopped by win
[AE]   unstick Alarm_Bay4_Striker_1 Alarm_Bay4_Striker_1 #3
[AE]   unstick Alarm_Bay4_Striker_2 Alarm_Bay4_Striker_2 #1
[AE]   unstick Alarm_Bay4_Striker_2 Alarm_Bay4_Striker_2 #3
```
The script-check's levels 1 and 2 print `stubs=-` and `errors=0` as before; its `hash=` values change (the AI state and
the two new variables are hashed) and so does AE level 12's `missing=` (2, was 1: its AIs now act on what they
perceive). No cheat was needed (the ruling "The playthrough stays green" records it). If a playthrough leg
fails on your machine, apply the ruling's fallbacks in order (`console ai2_passive <name> 1` for an enemy on a leg
that tests something else, then `console chr_invincible <player> 1` around the leg), each commented in
`scripts/playthroughs/level1.txt`, and record it in the rulings as "Measured in Task 9".

- [ ] **Step 11: Commit**

```bash
git add src/OniNextgen.Simulation/Ai/AiProfile.cs \
  src/OniNextgen.Simulation/Ai/AiBrain.cs \
  src/OniNextgen.Simulation/Ai/AiSystem.cs \
  src/OniNextgen.Simulation/Level/ScriptedBrain.cs \
  src/OniNextgen.Simulation/Level/LevelWorld.cs \
  docs/formats/ai.md \
  docs/formats/scripted-characters.md \
  tests/OniNextgen.Formats.Tests/Support/AiWorlds.cs \
  tests/OniNextgen.Formats.Tests/Simulation/AiBrainTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/ScriptedBrainTests.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/AiScenarioTests.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/AiRealDataTests.cs
git commit -m "The AI brain: perception, glance, investigation and combat replace the stand-in trigger" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

### Task 10: Startle, panic, callouts and the combat script

R-Startle: a rise of the alert to high or combat plays the startle animation chosen by the contact's bearing (ruling) —
not for NoStartleAnim classes, a class lacking that animation, a forced target, a character seen for certain before,
more than 60 ticks after the first alert, or within 180 ticks of a startle — and plays it out before the body does
anything else; the first rise of a life says the startle line at once (startled or fully alerted) or the alert line
60–89 ticks later; for 180 ticks after a startle, unless fighting, the AI looks every 4 ticks. R-Panic for
non-combatants (ruling "Panic"). Callouts through `SoundState.Callout` (ruling "Callouts"): startle, alert, pursue,
check-body and cower lines. The CHAR combat script once per life on first entering combat.

Measured and decided while building this task ([L] read for behaviour only):
- **Startle conditions follow the original** [L]: any rise *to* high or combat can startle (the skeleton's "from Lull or
  Low" is covered by the 60-tick window: a medium alert set more than 60 ticks earlier stops it); a class that cannot
  play the animation (none, or the NoStartleAnim flag) does not startle, and then says the startle line only when the
  rise goes to combat, else the alert line later. So the skeleton's
  `A_class_without_the_animation_still_says_the_startle_line` becomes
  `A_class_without_the_animation_says_the_startle_line_only_when_it_goes_to_combat`. The original could startle again
  in the middle of a startle (a hit during it, within the window): fixed, no startle within 180 ticks of the last.
  The forced-target exclusion is coded (`ContactPriority.Forced`); its test comes with `ai2_attack` in Task 11, so
  `No_startle_for_no_startle_classes_forced_attacks_known_characters_or_after_60_ticks` becomes
  `No_startle_for_no_startle_classes_known_characters_or_after_60_ticks`.
- **The startle line and the alert line are said once per life** (the original sets its "said" flag and never clears
  it) [L]; `AiBrain.Reset` (revive) clears it.
- **Panic as the original** [L]: a non-combatant does not raise its alert at all; it panics on a hurt (any distance), or
  a melee or gunshot noise or a central sight of a hostile within its neutral enemy range (its NEUT's `EnemyRange`,
  else 100: `AiProfile.EnemyRange`, added); the time is the profile's timer for the cause plus a random 0–50 % more, so
  `A_non_combatant_panics_on_sight_for_600_ticks_…` becomes `…_for_600_to_900_ticks_…`; it ends 180 ticks after its
  cause is forgotten or leaves the world. Kneeling within 20 units and the louder scream when hurt are not modelled.
- **Panic animations were not loaded**: `MovementSet.Loaded` left the Panic varient out. Civilians, thugs, comguys,
  cops and Konoko have 14–16 panic animations (idles, turns, crouch idles; the strikers none), so Panic joins
  `Loaded` (a Panic animation is only chosen while the varient is active, R-Varient); `MovementSetTests` follows.
- **The startle needs the AI's real position before its first think**: `AiBrain.Body` (added) gives the rules the
  character's live position and facing (a shot on the first tick startled every guard "forward").
- **Measured (both sets, real striker_easy_1):** a shot behind a low guard plays its back startle for 42 ticks, then it
  fights Konoko in front of it, no second startle; every class of levels 1–2 has the four startle animations; level 1's
  18 classes have 29 distinct lines, all in its sound library. The startle delays Task 9's measured investigation:
  arrival at 237 instead of 207 (back on the job at 4737).
- The callout tests use `TextStateTests`' line and subtitle; `DialogueTests` and `TextStateTests` are not changed.

**Files:**
- Create: `src/OniNextgen.Simulation/Ai/AiCallouts.cs`
- Modify: `src/OniNextgen.Simulation/Ai/AiBrain.cs`, `src/OniNextgen.Simulation/Ai/AiProfile.cs` (`EnemyRange`), `src/OniNextgen.Simulation/Ai/AiSystem.cs` (script queue, Scripts phase), `src/OniNextgen.Simulation/Level/ScriptedBrain.cs` (plays `AiDecision.Play`, panic varient, callouts), `src/OniNextgen.Simulation/CharacterController.cs` (`PanicVarient`), `src/OniNextgen.Simulation/MovementSet.cs` (Panic loaded), `src/OniNextgen.Simulation/Sound/SoundCue.cs`, `src/OniNextgen.Simulation/Sound/SoundState.cs`, `src/OniNextgen.Simulation/Level/TextState.cs`, `game/src/SoundPlayer.cs` (callout voices), `docs/formats/ai.md` (§3 panic, §9 vocalisation timing and startle as built)
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/AiStartleTests.cs`, `tests/OniNextgen.Formats.Tests/Simulation/AiPanicTests.cs`, `tests/OniNextgen.Formats.Tests/Simulation/AiCalloutTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Simulation/AiBrainTests.cs` (helpers internal, the combat script test), `tests/OniNextgen.Formats.Tests/Simulation/MovementSetTests.cs`, `tests/OniNextgen.Formats.Tests/RealDataTests/AiRealDataTests.cs`, `tests/OniNextgen.Formats.Tests/RealDataTests/AiScenarioTests.cs`

**Interfaces:**
- Consumes: Task 1 `OnccAiFlags.NoStartleAnim`, `OnccVocalisations` (`Line`, `Chance`), `AiVocalisation`; Task 2 `CombatPanic`; Task 9 `AiBrain`, `AiDecision`, `AiSystem`, `AiProfile`, `ScriptedBrain`; `AnimationType` (`StartleFw`, `StartleLt`, `StartleBk`, `StartleRt`, `Stand`), `AnimationVarient.Panic`, `CharacterController` (`TryStart`, `State`, `Varient`, `Animation`), `MovementSet.Candidates`, `SoundState` (`Cue`, `DialoguePlaying`), `SoundCue`, `SoundLibrary` (`Ambient`, `DialogueTicks`), `TextState` (`Subtitle`, `Shown`), `Cutscene.InCutscene`, `LevelWorld` (`RunEvent`, `ScriptsOf`, `Letterbox`), `CharacterScripts.Combat`, `NeutralBehavior.EnemyRange`.
- Produces (namespace `OniNextgen.Simulation`):
  - `AiBrain`: `const int StartleWindowTicks = 60, StartledTicks = 180, AlertLineMin = 60, AlertLineMax = 90, PursueLineFirst = 120, PursueLineMin = 720, PursueLineMax = 900, CowerLineFirst = 45, CowerLineMin = 1500, CowerLineMax = 2000, PanicStopTicks = 180` (the `…Max` bounds are exclusive); `static AnimationType StartleFor(float bearingRadians)`; `bool Startled`; `int PanicUntil` (panic is `AiState.Panic`); `bool CombatScriptDue { get; set; }` (once per life; the AI system clears it); `AiCallouts Callouts`; `Action<string>? Speak { get; set; }`; `Func<AnimationType, bool>? CanPlay { get; set; }`; `Fighter? Body { get; set; }` (added in Task 10).
  - `AiProfile.EnemyRange` (`float`, init, default `AiProfile.DefaultEnemyRange` = 100; `For` takes the placement's NEUT `EnemyRange`).
  - `sealed class AiCallouts` — `AiCallouts(OnccVocalisations table)`; `string? Pick(AiVocalisation v, Random random)` (always rolls 0–99; the line if the roll is below the chance and the line exists).
  - `CharacterController.PanicVarient` (`bool`; OR-ed into `Varient` like `WeaponVarient`); `MovementSet.Loaded` includes `AnimationVarient.Panic`.
  - `SoundCueKind.Callout`; `bool SoundState.Callout(string line, Vector3 at, Fighter speaker)` (false while a dialogue line plays or for a line the library lacks; the cue's `Slot` is the speaker's `Fighter.Id`; never occupies the dialogue slot); `TextState` shows a callout's subtitle (subtitle area, the line's length + 60 ticks) when no dialogue subtitle shows and no cutscene runs.
  - `void AiSystem.QueueScript(ScriptCharacter c, string function, string origin)`; the queue runs in the Scripts phase through `LevelWorld.RunEvent`; the combat script's origin is `combat`.
  - Game: `SoundPlayer` plays `Callout` cues on the dialogue bus, one voice per speaker.

- [ ] **Step 1: Write the failing tests**

In `tests/OniNextgen.Formats.Tests/Simulation/AiBrainTests.cs`, make the five helpers `Profile`, `Setup`, `Heard`, `Run`
and `Arrive` `internal static` instead of `private static`, and give `Profile` an AI block parameter:
```csharp
    internal static AiProfile Profile(CharacterAlert alert = CharacterAlert.Low, CharacterAlert investigate = CharacterAlert.Medium,
        IReadOnlyList<CharacterPursuit>? pursuit = null, CharacterLostBehavior lost = CharacterLostBehavior.ReturnToJob,
        float pursuitDistance = 200, bool nonCombatant = false, OnccAi? ai = null) =>
        new(ai ?? OnccAi.Default, CombatProfile.BuiltIn with { PursuitDistance = pursuitDistance }, alert, alert, CharacterAlert.Low,
            investigate, pursuit ?? CharacterPlacement.DefaultPursuit, lost, 0, nonCombatant, false, 7);
```
and insert before `    [Fact]` / `    public void Brain_state_is_in_the_hash()`:
```csharp
    [Fact]
    public void The_combat_script_runs_once_when_it_first_enters_combat()
    {
        // ai.md §1.1: the CHAR combat script, with the AI's name, in the Scripts phase of the tick it first fights; not
        // when it fights again in the same life.
        var guard = SpawnTests.Placement(2, "guard") with { FacingDegrees = 180, Scripts = CharacterScripts.None with { Combat = "fight_on" } };
        var world = LevelWorlds.World(LevelWorlds.Data(new[]
        {
            "func void main(void)\n{\nai2_spawn guard\nchr_invincible 0 1\n}\nfunc void fight_on(string ai_name)\n{\ndprint(ai_name)\n}",
        }, placements: new[] { LevelWorlds.Player(), guard }));
        var log = new List<string>();
        world.DebugPrinted += line => log.Add($"{line} {world.Tick}");
        world.Start();
        var brain = (ScriptedBrain)world.Characters.Find(BslValue.Of("guard"))!.Brain;
        int fought = -1;
        for (int i = 0; i < 120 && fought < 0; i++)
        {
            world.Step();
            if (brain.Fighting) fought = world.Tick - 1;
        }
        Assert.Equal(new[] { $"guard {fought}" }, log);
        // It forgets her (as when a contact leaves the world) and goes back to its job; it sees her again and fights again.
        brain.Ai.Forget(world.Player!);
        Assert.Equal(AiState.Job, brain.State);
        for (int i = 0; i < 120 && !brain.Fighting; i++) world.Step();
        Assert.True(brain.Fighting);
        Assert.Single(log);
    }

```

Create `tests/OniNextgen.Formats.Tests/Simulation/AiStartleTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.AiBrainTests;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// R-Startle and the alert lines (ai.md §2.3, ruling "Startle and glances"): the startle animation by bearing, when an
/// AI does not startle, the startle and alert lines, the quick looks while startled. The guard faces +Z at the origin.
/// </summary>
public class AiStartleTests
{
    /// <summary>striker_easy_1's AI with every line at chance 100 (lines named after their vocalisation).</summary>
    internal static readonly OnccAi Talker = OnccAi.Default with
    {
        Vocalisations = new OnccVocalisations(Enumerable.Repeat(100, 10).ToArray(),
            Enum.GetValues<AiVocalisation>().Select(v => v.ToString().ToLowerInvariant()).ToArray()),
    };

    /// <summary>A brain of <paramref name="ai"/> whose said lines (with its clock) go to the returned list.</summary>
    internal static (AiBrain Brain, Fighter Guard, Fighter Konoko, List<string> Said) Speaker(OnccAi? ai = null,
        CharacterAlert alert = CharacterAlert.Low, bool nonCombatant = false, CombatProfile? combat = null)
    {
        var profile = Profile(alert, nonCombatant: nonCombatant, ai: ai ?? Talker);
        if (combat is not null) profile = profile with { Combat = combat };
        var (brain, guard, konoko, _) = Setup(profile);
        var said = new List<string>();
        brain.Speak = line => said.Add($"{line} {brain.Clock}");
        return (brain, guard, konoko, said);
    }

    [Fact]
    public void A_rise_from_low_to_combat_startles_toward_the_contact()
    {
        // [L]: the contact's bearing from the facing plus 45°, in quarters: forward, left (+X here), back, right.
        foreach (var (at, expected) in new[]
        {
            (new Vector3(0, 0, 100), T.StartleFw), (new Vector3(100, 0, 0), T.StartleLt),
            (new Vector3(0, 0, -100), T.StartleBk), (new Vector3(-100, 0, 0), T.StartleRt),
        })
        {
            var (brain, guard, konoko, said) = Speaker();
            konoko.Controller.Teleport(at);
            brain.Think(guard, false, false);
            brain.See(konoko, Sighting.Sight, true);
            var d = brain.Think(guard, false, false);
            Assert.Equal((AiState.Combat, (T?)expected), (d.State, d.Play));
            Assert.Null(brain.Think(guard, false, false).Play);   // once
            Assert.Equal(new[] { "startle 0" }, said);
        }
        Assert.Equal(T.StartleFw, AiBrain.StartleFor(MathF.PI / 4 - 0.01f));
        Assert.Equal(T.StartleLt, AiBrain.StartleFor(MathF.PI / 4 + 0.01f));
        Assert.Equal(T.StartleBk, AiBrain.StartleFor(-MathF.PI + 0.1f));
        Assert.Equal(T.StartleRt, AiBrain.StartleFor(-MathF.PI / 4 - 0.01f));
    }

    [Fact]
    public void No_startle_for_no_startle_classes_known_characters_or_after_60_ticks()
    {
        // A class that never startles: no animation, but the startle line on the rise to combat [L].
        var (never, guard, konoko, said) = Speaker(Talker with { Flags = OnccAiFlags.NoStartleAnim });
        never.See(konoko, Sighting.Sight, true);
        Assert.Null(never.Think(guard, false, false).Play);
        Assert.Equal(new[] { "startle 0" }, said);

        // A character it had seen for certain before: no second startle.
        var (known, guard2, konoko2, _) = Speaker();
        known.See(konoko2, Sighting.Sight, true);
        Assert.NotNull(known.Think(guard2, false, false).Play);
        Run(known, guard2, AiBrain.StartledTicks + 1);
        known.Alert.Set(CharacterAlert.Low, known.Clock);   // back below medium: the 60-tick window opens again
        known.See(konoko2, Sighting.Sight, true);
        Assert.Equal((AiState.Combat, (T?)null), (known.State, known.Think(guard2, false, false).Play));

        // First alerted (a danger noise: medium) 61 ticks before the sight: too late to startle; 30 ticks: in time.
        foreach (var (gap, startles) in new[] { (61, false), (30, true) })
        {
            var (late, guard3, konoko3, _) = Speaker();
            late.Hear(Heard(AiSoundType.Danger, konoko3), true);
            Assert.Null(late.Think(guard3, false, false).Play);   // medium alert: no startle
            Run(late, guard3, gap);
            late.See(konoko3, Sighting.Sight, true);
            Assert.Equal(startles, late.Think(guard3, false, false).Play is not null);
        }
    }

    [Fact]
    public void A_class_without_the_animation_says_the_startle_line_only_when_it_goes_to_combat()
    {
        // [L]: an animation it cannot play is no startle; the startle line then comes only with combat, else the alert line.
        var (high, guard, konoko, said) = Speaker();
        high.CanPlay = _ => false;
        high.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Assert.Null(high.Think(guard, false, false).Play);
        Assert.False(high.Startled);
        Run(high, guard, AiBrain.AlertLineMax);
        Assert.Single(said);
        Assert.StartsWith("alert ", said[0]);

        var (combat, guard2, konoko2, said2) = Speaker();
        combat.CanPlay = _ => false;
        combat.See(konoko2, Sighting.Sight, true);
        Assert.Null(combat.Think(guard2, false, false).Play);
        Assert.Equal(new[] { "startle 0" }, said2);
    }

    [Fact]
    public void A_rise_without_startle_says_the_alert_line_60_to_90_ticks_later_unless_fully_alerted()
    {
        var delays = new List<int>();
        foreach (int seed in Enumerable.Range(0, 8))
        {
            var (brain, guard, konoko, _) = Setup(Profile(CharacterAlert.Lull, ai: Talker) with { Seed = seed });
            var said = new List<string>();
            brain.Speak = line => said.Add($"{line} {brain.Clock}");
            brain.Hear(Heard(AiSoundType.Interesting, konoko), true);   // lull → low: no startle
            Run(brain, guard, AiBrain.AlertLineMax);
            delays.Add(int.Parse(Assert.Single(said)["alert ".Length..]));
            Run(brain, guard, 300);
            brain.See(konoko, Sighting.Sight, true);   // low → combat later: once per life, no second line
            Assert.Single(said);
        }
        Assert.All(delays, d => Assert.InRange(d, AiBrain.AlertLineMin, AiBrain.AlertLineMax - 1));
        Assert.True(delays.Distinct().Count() > 1);

        // Fully alerted before the alert line is due: the startle line instead, and no alert line afterwards.
        var (rushed, guard2, konoko2, said2) = Speaker(alert: CharacterAlert.Lull);
        rushed.Hear(Heard(AiSoundType.Interesting, konoko2), true);
        Run(rushed, guard2, 10);
        rushed.See(konoko2, Sighting.Sight, true);
        Run(rushed, guard2, 200);
        Assert.Equal(new[] { "startle 10" }, said2);
    }

    [Fact]
    public void Startled_ais_look_every_4_ticks_until_fighting()
    {
        // A gunshot from behind startles a low guard (high alert) and it runs there; startled, it looks every 4 ticks.
        var (brain, guard, konoko, _) = Speaker();
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Assert.Equal((T?)T.StartleBk, brain.Think(guard, false, false).Play);
        Assert.True(brain.Startled);
        var looks = new List<int>();
        for (int i = 0; i < 60; i++)
        {
            brain.Tick();
            if (brain.WantsLook(index: 3)) looks.Add(brain.Clock);
            brain.Think(guard, false, false);
        }
        Assert.Equal(15, looks.Count);
        Assert.All(looks.Zip(looks.Skip(1)), p => Assert.Equal(AiVision.StartledPeriod, p.Second - p.First));
        brain.See(konoko, Sighting.Sight, true);   // fighting: no longer startled
        Assert.False(brain.Startled);
        looks.Clear();
        for (int i = 0; i < 20; i++)
        {
            brain.Tick();
            if (brain.WantsLook(index: 3)) looks.Add(brain.Clock);
        }
        Assert.Equal(4, looks.Count);   // the combat check: every 5 ticks
        Run(brain, guard, AiBrain.StartledTicks);
        Assert.False(brain.Startled);
    }

    [Fact]
    public void A_hit_during_the_startle_animation_fights_after_it_without_a_second_startle()
    {
        // Review Focus 1: a gunshot startles it; a melee hit 10 ticks later (still within the 60-tick window) makes it
        // fight the attacker without a second startle (the original could startle again: fixed) and says no second line.
        var (brain, guard, konoko, said) = Speaker();
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Assert.NotNull(brain.Think(guard, false, false).Play);
        Run(brain, guard, 10);
        brain.Hurt(konoko, melee: true);
        var d = brain.Think(guard, false, false);
        Assert.Equal((AiState.Combat, (T?)null), (d.State, d.Play));
        Assert.Same(konoko, d.Fight);
        Assert.Equal(new[] { "startle 0" }, said);
    }
}
```

Create `tests/OniNextgen.Formats.Tests/Simulation/AiPanicTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.AiBrainTests;
using static OniNextgen.Formats.Tests.Simulation.AiStartleTests;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Panic (ruling "Panic"; ai.md §3): non-combatants cower instead of fighting or pursuing.</summary>
public class AiPanicTests
{
    private static readonly CombatProfile Civilian = CombatProfile.BuiltIn with { Panic = new CombatPanic(600, 600, 600, 600) };

    [Fact]
    public void A_non_combatant_panics_on_sight_for_600_to_900_ticks_and_returns_to_its_job()
    {
        // The built-in profile (as CMBT 0 [L]): sight 600, plus up to half of it again [L]; its alert does not change.
        var (brain, guard, konoko, _) = Speaker(nonCombatant: true);
        konoko.Controller.Teleport(new Vector3(0, 0, 50));
        brain.Think(guard, false, false);
        brain.See(konoko, Sighting.Sight, true);
        Assert.Equal((AiState.Panic, CharacterAlert.Low, AiAwareness.Alerted), (brain.State, brain.Alert.Level, brain.Awareness));
        Assert.InRange(brain.PanicUntil, 600, 900);
        var d = brain.Think(guard, false, false);
        Assert.Null(d.Fight);
        Assert.StartsWith("panic ", d.Activity);
        Run(brain, guard, brain.PanicUntil);
        Assert.Equal(AiState.Panic, brain.State);
        Run(brain, guard, 1);
        Assert.Equal(AiState.Job, brain.State);

        // Beyond its enemy range (100 without a NEUT) a sight does not frighten it; neither does a glimpse.
        var (far, guard2, konoko2, _) = Speaker(nonCombatant: true);
        konoko2.Controller.Teleport(new Vector3(0, 0, 150));
        far.Think(guard2, false, false);
        far.See(konoko2, Sighting.Sight, true);
        konoko2.Controller.Teleport(new Vector3(0, 0, 50));
        far.Think(guard2, false, false);
        far.See(konoko2, Sighting.Glimpse, true);
        Assert.Equal((AiState.Job, CharacterAlert.Low), (far.State, far.Alert.Level));

        // Its cause leaving the world ends the panic 180 ticks later [L].
        var (gone, guard3, konoko3, _) = Speaker(nonCombatant: true);
        gone.Hurt(konoko3, melee: true);
        Run(gone, guard3, 10);
        gone.Forget(konoko3);
        Assert.Equal(gone.Clock + AiBrain.PanicStopTicks, gone.PanicUntil);
        Run(gone, guard3, AiBrain.PanicStopTicks + 1);
        Assert.Equal(AiState.Job, gone.State);
    }

    [Fact]
    public void A_non_combatant_profile_panics_600_for_every_cause()
    {
        foreach (var cause in new Action<AiBrain, Fighter>[]
        {
            (b, k) => b.See(k, Sighting.Sight, true),
            (b, k) => b.Hear(Heard(AiSoundType.Gunshot, k), true),
            (b, k) => b.Hear(Heard(AiSoundType.Melee, k), true),
            (b, k) => b.Hurt(k, melee: true),
            (b, k) => b.Hurt(k, melee: false),
        })
        {
            var (brain, guard, konoko, _) = Speaker(nonCombatant: true, combat: Civilian);
            konoko.Controller.Teleport(new Vector3(0, 0, 50));
            brain.Think(guard, false, false);
            cause(brain, konoko);
            Assert.Equal(AiState.Panic, brain.State);
            Assert.InRange(brain.PanicUntil, 600, 900);
        }
        foreach (var calm in new[] { AiSoundType.Unimportant, AiSoundType.Interesting, AiSoundType.Danger })
        {
            var (brain, guard, konoko, _) = Speaker(nonCombatant: true, combat: Civilian);
            konoko.Controller.Teleport(new Vector3(0, 0, 50));
            brain.Think(guard, false, false);
            brain.Hear(Heard(calm, konoko), true);
            Assert.Equal((AiState.Job, CharacterAlert.Low), (brain.State, brain.Alert.Level));
        }
    }

    [Fact]
    public void Panic_turns_away_plays_the_panic_varient_and_never_blocks()
    {
        // Two non-combatant Syndicate civilians 40 units in front of Konoko, facing her: "civilian" has the panic idle,
        // "calm" none (it crouches instead). Konoko is invincible and stands still.
        var plain = CombatDriver.Konoko;
        var calm = plain with
        {
            Name = "calm",
            Moves = new MovementSet(plain.Moves.Animations.Where(a => (a.Varient & AnimationVarient.Panic) == 0).Concat(plain.Moves.Overlays)),
        };
        CharacterPlacement Civilian(uint id, string name, string cls, float x) =>
            new(id, cls, name, "", new Vector3(x, 0, 40), 180, CharacterFlags.NotInitiallyPresent | CharacterFlags.NonCombatant,
                CharacterTeam.Syndicate);
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void)\n{\nai2_spawn civilian\nai2_spawn calm\nchr_invincible 0 1\n}" },
            placements: new[] { LevelWorlds.Player(), Civilian(2, "civilian", LevelWorlds.PlayerClass, -15),
                Civilian(3, "calm", "calm", 15) },
            setups: new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = plain, ["calm"] = calm }));
        world.Start();
        var civilian = world.Characters.Find(BslValue.Of("civilian"))!;
        var still = world.Characters.Find(BslValue.Of("calm"))!;
        var brain = (ScriptedBrain)civilian.Brain;
        for (int i = 0; i < 300; i++)
        {
            world.Step();
            Assert.False(brain.Fighting);
            Assert.NotEqual(AnimationType.Block, civilian.Fighter.Controller.Animation.Type);
        }
        Assert.Equal(AiState.Panic, brain.State);
        Assert.True(civilian.Fighter.Controller.PanicVarient);
        Assert.Equal("TRAMKONPANidle1", civilian.Fighter.Controller.Animation.Name);
        float away = MathF.Atan2(civilian.Fighter.Position.X - world.Player!.Position.X, civilian.Fighter.Position.Z - world.Player.Position.Z);
        Assert.InRange(MathF.Abs(MathF.IEEERemainder(civilian.Fighter.Facing - away, 2 * MathF.PI)), 0, 0.2f);
        Assert.Equal(AiState.Panic, ((ScriptedBrain)still.Brain).State);
        Assert.False(still.Fighter.Controller.PanicVarient);
        Assert.Equal(AnimationState.Crouch, still.Fighter.Controller.State);
    }

    [Fact]
    public void Panic_whimpers_every_1500_to_2000_ticks()
    {
        // Hurt again every 600 ticks, it panics on: the cower line 45 ticks in, then every 1500–2000 [L].
        var (brain, guard, konoko, said) = Speaker(nonCombatant: true);
        for (int i = 0; i < 8; i++)
        {
            brain.Hurt(konoko, melee: true);
            Run(brain, guard, 600);
        }
        Assert.Equal(AiState.Panic, brain.State);
        var ticks = said.Select(s => int.Parse(s["cower ".Length..])).ToList();
        Assert.All(said, s => Assert.StartsWith("cower ", s));
        Assert.Equal(AiBrain.CowerLineFirst, ticks[0]);
        Assert.InRange(ticks.Count, 3, 4);
        Assert.All(ticks.Zip(ticks.Skip(1)), p => Assert.InRange(p.Second - p.First, AiBrain.CowerLineMin, AiBrain.CowerLineMax - 1));
    }
}
```

Create `tests/OniNextgen.Formats.Tests/Simulation/AiCalloutTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.AiBrainTests;
using static OniNextgen.Formats.Tests.Simulation.AiStartleTests;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Callouts (D11; ruling "Callouts"): the AIs' vocalisations, their chances, timing, sound and subtitles.</summary>
public class AiCalloutTests
{
    /// <summary>TextStateTests' line with a subtitle (100 ticks) and the one without (40).</summary>
    private const string Line = "c00_01_10griffin", NoSub = "nosub";

    [Fact]
    public void Callout_chance_rolls_on_the_ais_seeded_random()
    {
        var chances = new int[10];
        var lines = new string[10];
        Array.Fill(lines, "");
        chances[(int)AiVocalisation.Alert] = 50;
        lines[(int)AiVocalisation.Alert] = "alert";
        chances[(int)AiVocalisation.Startle] = 100;   // no line: never said, but rolled
        var callouts = new AiCallouts(new OnccVocalisations(chances, lines));
        var random = new Random(7);
        var reference = new Random(7);
        for (int i = 0; i < 40; i++)
        {
            Assert.Equal(reference.Next(100) < 50 ? "alert" : null, callouts.Pick(AiVocalisation.Alert, random));
            Assert.Null(callouts.Pick(AiVocalisation.Startle, random));
            reference.Next(100);
        }
        Assert.Equal(reference.Next(), random.Next());
    }

    [Fact]
    public void A_callout_never_drops_a_script_dialogue_line()
    {
        var (world, _) = TextStateTests.World("");
        world.Start();
        var konoko = world.Player!;
        Assert.True(world.Sound.Callout(Line, konoko.Position, konoko));
        Assert.False(world.Sound.DialoguePlaying);   // a callout never takes the dialogue slot
        world.Scripts.Execute($"sound_dialog_play {NoSub}");
        Assert.Equal(NoSub, world.Sound.DialogueLine);
        Assert.Equal(new[] { SoundCueKind.Callout, SoundCueKind.DialogueStart }, world.Sound.Cues.Select(c => c.Kind));
        var callout = world.Sound.Cues[0];
        Assert.Equal((Line, SoundBus.Dialogue, konoko.Id, (Vector3?)konoko.Position), (callout.Name, callout.Bus, callout.Slot, callout.Position));
    }

    [Fact]
    public void A_callout_is_skipped_while_dialogue_plays()
    {
        var (world, _) = TextStateTests.World($"sound_dialog_play {NoSub}");
        world.Start();
        var konoko = world.Player!;
        Assert.False(world.Sound.Callout(Line, konoko.Position, konoko));
        Assert.DoesNotContain(world.Sound.Cues, c => c.Kind == SoundCueKind.Callout);
        for (int i = 0; i < 40; i++) world.Step();
        Assert.False(world.Sound.Callout("no_such_line", konoko.Position, konoko));   // the library lacks it
        Assert.True(world.Sound.Callout(Line, konoko.Position, konoko));
    }

    [Fact]
    public void A_callout_shows_its_subtitle_outside_cutscenes_only()
    {
        var (world, _) = TextStateTests.World("");
        world.Start();
        var konoko = world.Player!;
        world.Sound.Callout(Line, konoko.Position, konoko);
        world.Step();
        var s = world.Text.Subtitle!;
        Assert.Equal(("00_01_10", "Griffin: check the readings", TextArea.Subtitle, 0, 160), (s.Key, s.Text, s.Area, s.StartTick, s.EndTick));
        for (int i = 0; i < 160; i++) world.Step();
        Assert.Null(world.Text.Subtitle);

        // A dialogue subtitle stays until its end even when a callout comes after its line has ended.
        world.Scripts.Execute($"sound_dialog_play {Line}");
        world.Step();
        var dialogue = world.Text.Subtitle!;
        for (int i = 0; i < 101; i++) world.Step();
        Assert.True(world.Sound.Callout(Line, konoko.Position, konoko));
        world.Step();
        Assert.Same(dialogue, world.Text.Subtitle);

        // In a cutscene a callout shows no subtitle.
        for (int i = 0; i < 100; i++) world.Step();
        Assert.Null(world.Text.Subtitle);
        world.Scripts.Execute("begin_cutscene");
        world.Sound.Callout(Line, konoko.Position, konoko);
        world.Step();
        Assert.Null(world.Text.Subtitle);
    }

    [Fact]
    public void The_pursue_line_comes_120_ticks_in_then_every_720_to_900()
    {
        // A gunshot: the startle line at once; 30 ticks running there (no pursue line while going), then the
        // look-around and the Look mode: the pursue line 120 ticks after the pursuit began counting, then every 720–900 [L].
        var (brain, guard, konoko, said) = Speaker();
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Run(brain, guard, 30);
        Arrive(brain, guard);
        Run(brain, guard, 2600);
        Assert.Equal("startle 0", said[0]);
        var pursue = said.Skip(1).Select(s => int.Parse(s["pursue ".Length..])).ToList();
        Assert.All(said.Skip(1), s => Assert.StartsWith("pursue ", s));
        Assert.Equal(31 + AiBrain.PursueLineFirst, pursue[0]);
        Assert.InRange(pursue.Count, 3, 4);
        Assert.All(pursue.Zip(pursue.Skip(1)), p => Assert.InRange(p.Second - p.First, AiBrain.PursueLineMin, AiBrain.PursueLineMax - 1));
    }

    [Fact]
    public void Callouts_do_not_change_the_state_hash_with_sound_off()
    {
        // A guard whose every line is TextStateTests' line sees Konoko (startle line) and fights; with the line in the
        // sound library and without any sound library the world runs tick for tick the same.
        var talker = CombatDriver.Konoko with
        {
            Name = "talker",
            Ai = Talker with { Vocalisations = new OnccVocalisations(Enumerable.Repeat(100, 10).ToArray(), Enumerable.Repeat(Line, 10).ToArray()) },
        };
        var hashes = new List<ulong>[2];
        int callouts = 0;
        for (int run = 0; run < 2; run++)
        {
            var guard = new CharacterPlacement(2, "talker", "guard", "", new Vector3(0, 0, 60), 180, CharacterFlags.NotInitiallyPresent,
                CharacterTeam.Syndicate);
            var data = LevelWorlds.Data(new[] { "func void main(void)\n{\nai2_spawn guard\nchr_invincible 0 1\n}" },
                placements: new[] { LevelWorlds.Player(), guard }, sounds: run == 0 ? TextStateTests.Sounds() : null,
                text: TextStateTests.Text(), setups: new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = CombatDriver.Konoko, ["talker"] = talker });
            var world = LevelWorlds.World(data);
            world.Start();
            hashes[run] = new List<ulong>();
            for (int i = 0; i < 300; i++)
            {
                world.Step();
                hashes[run].Add(world.StateHash());
                if (run == 0) callouts += world.Sound.Cues.Count(c => c.Kind == SoundCueKind.Callout);
            }
        }
        Assert.True(callouts > 0);
        Assert.Equal(hashes[0], hashes[1]);
    }
}
```

In `tests/OniNextgen.Formats.Tests/Simulation/MovementSetTests.cs` (`Load_keeps_weapon_varients_and_puts_overlays_apart`), replace
```csharp
        Assert.Equal(new[] { "run", "idle", "punch", "pistol_idle", "sprint" }, set.Animations.Select(a => a.ShortName));   // no overlay or panic
```
with
```csharp
        // No overlay; the panic idle since 5b-1 (R-Panic).
        Assert.Equal(new[] { "run", "idle", "punch", "panic_idle", "pistol_idle", "sprint" }, set.Animations.Select(a => a.ShortName));
```

In `tests/OniNextgen.Formats.Tests/RealDataTests/AiRealDataTests.cs`, add at the end of the class:
```csharp

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Striker_startle_animations_exist_for_every_direction()
    {
        // R-Startle: the four startle types from standing, for the level 1 guards; and (R-Panic) the panic idles a
        // non-combatant plays, now that the panic varient is loaded (the civilians, thugs and Konoko have them; the
        // strikers have none).
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data), new LevelDataOptions(Scripts: false));
            foreach (string name in new[] { "striker_easy_1", "thug_wh_1" })
            {
                var moves = level.Setups[name].Moves;
                foreach (var type in new[] { AnimationType.StartleFw, AnimationType.StartleLt, AnimationType.StartleBk, AnimationType.StartleRt })
                    Assert.NotEmpty(moves.Candidates(AnimationState.Standing, type, AnimationVarient.None));
            }
            foreach (string name in new[] { "generic_male_2", "thug_wh_1", "konoko_generic" })
            {
                var idles = level.Setups[name].Moves.Candidates(AnimationState.Standing, AnimationType.Stand, AnimationVarient.Panic);
                Assert.NotEmpty(idles);
                Assert.All(idles, c => Assert.True((c.Animation.Varient & AnimationVarient.Panic) != 0, $"{set} {name} {c.Animation.Name}"));
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_callout_lines_resolve_in_the_sound_library()
    {
        // R-Callouts: every vocalisation line of every class level 1 loads is a dialogue-capable ambient of its library.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data), new LevelDataOptions(Scripts: false));
            var lines = level.Setups.Values.SelectMany(s => Enum.GetValues<AiVocalisation>().Select(v => s.Ai.Vocalisations.Line(v)))
                .Where(l => l.Length > 0).Distinct(StringComparer.Ordinal).ToList();
            output.WriteLine($"{set}: {level.Setups.Count} classes, {lines.Count} distinct lines");
            Assert.Equal(18, level.Setups.Count);
            Assert.InRange(lines.Count, 10, 60);
            Assert.All(lines, l => Assert.NotNull(level.Sounds.Ambient(l)));
        }
    }
```

In `tests/OniNextgen.Formats.Tests/RealDataTests/AiScenarioTests.cs`, in
`A_shot_in_the_next_room_draws_it_through_the_closed_door_but_running_and_fighting_do_not` replace
```csharp
            Assert.Equal((AiState.Pursuit, CharacterAlert.High, "pursuit GoTo"), (guard.State, guard.Ai.Alert.Level, guard.Activity));
```
with
```csharp
            // Startled (Task 10): the animation plays before it runs to the door.
            Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo, CharacterAlert.High, "startle"),
                (guard.State, guard.Ai.Mode, guard.Ai.Alert.Level, guard.Activity));
```
and add at the end of the class:
```csharp

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_startle_animation_plays_out_before_the_fight()
    {
        // R-Startle: a shot behind a low guard startles it (STARTLE back, high alert); Konoko then stands in front of it.
        // The animation plays out ("startle"), then the guard fights her, without a second startle.
        foreach (var (set, classes) in Sets())
        {
            var world = AiWorlds.World(classes, AiWorlds.Room(), new[] { AiWorlds.Guard(2, "guard", Striker, new Vector3(0, 0, 100), 0) });
            world.Scripts.Execute("chr_invincible 0 1");
            var guard = AiWorlds.Brain(world, "guard");
            var body = guard.Character.Fighter;
            world.Scripts.Execute("ai2_debug_makesound gunshot 300");
            world.Step();
            world.Step();
            Assert.Equal((AnimationType.StartleBk, "startle", CharacterAlert.High), (body.Controller.Animation.Type, guard.Activity, guard.Ai.Alert.Level));
            world.Player!.Controller.Teleport(new Vector3(0, 0, 150));
            int startles = 1, startleTicks = 1, fought = -1;
            var last = body.Controller.Animation;
            for (int i = 0; i < 300 && fought < 0; i++)
            {
                world.Step();
                var a = body.Controller.Animation;
                if (a != last && a.Type is AnimationType.StartleFw or AnimationType.StartleLt or AnimationType.StartleBk or AnimationType.StartleRt)
                    startles++;
                last = a;
                if (guard.Activity == "startle") startleTicks++;
                else if (guard.Activity.StartsWith("fight", StringComparison.Ordinal)) fought = world.Tick;
            }
            output.WriteLine($"{set}: startle for {startleTicks} ticks ({last.Name}), then '{guard.Activity}' from tick {fought}");
            Assert.Equal(1, startles);
            Assert.True(fought > 0 && startleTicks > 10);
            Assert.Equal(AiState.Combat, guard.State);
        }
    }
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~AiStartleTests|FullyQualifiedName~AiPanicTests|FullyQualifiedName~AiCalloutTests|FullyQualifiedName~AiBrainTests|FullyQualifiedName~MovementSetTests"`
Expected: FAIL: the build stops with errors such as `'AiBrain' does not contain a definition for 'Speak'`,
`'StartleFor'`, `'Startled'`, `'PanicUntil'`, `'CanPlay'`, `The type or namespace name 'AiCallouts' could not be found`,
`'SoundState' does not contain a definition for 'Callout'`, `'SoundCueKind' does not contain a definition for 'Callout'`
and `'CharacterController' does not contain a definition for 'PanicVarient'`.

- [ ] **Step 3: Callouts, the panic varient, the callout cue and its subtitle**

Create `src/OniNextgen.Simulation/Ai/AiCallouts.cs`:
```csharp
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// R-Callouts (D11): a class's ten vocalisation lines and their chances (ONCC 0x2B0/0x2BC). A line is said when a roll of
/// 0–99 on the AI's own random numbers is below its chance and the class has a line [L]; the roll is made either way,
/// so the AI's random numbers (and the world's state hash) do not depend on the sounds.
/// </summary>
public sealed class AiCallouts
{
    private readonly OnccVocalisations _table;

    public AiCallouts(OnccVocalisations table) => _table = table;

    /// <summary>The line of <paramref name="v"/> to say now, or null (the roll failed or the class has none).</summary>
    public string? Pick(AiVocalisation v, Random random)
    {
        int roll = random.Next(100);
        string line = _table.Line(v);
        return roll < _table.Chance(v) && line.Length > 0 ? line : null;
    }
}
```

In `src/OniNextgen.Simulation/CharacterController.cs`, insert after
`    public AnimationVarient WeaponVarient { get; set; }` (before `    public CharacterShape Shape { get; private set; }`):
```csharp

    /// <summary>
    /// R-Panic: the character panics (a non-combatant AI): <see cref="AnimationVarient.Panic"/> is OR-ed into
    /// <see cref="Varient"/> on every tick like <see cref="WeaponVarient"/>, so its panic idles and moves are chosen.
    /// </summary>
    public bool PanicVarient { get; set; }

```
and replace
```csharp
                  | (InCombat ? AnimationVarient.Combat : AnimationVarient.None) | WeaponVarient;
```
with
```csharp
                  | (InCombat ? AnimationVarient.Combat : AnimationVarient.None) | WeaponVarient
                  | (PanicVarient ? AnimationVarient.Panic : AnimationVarient.None);
```

In `src/OniNextgen.Simulation/MovementSet.cs`, replace
```csharp
    /// <summary>Varient bits an animation may carry to be loaded: Sprint, Combat and the four weapon bits (not Panic or Shoulder).</summary>
    public const AnimationVarient Loaded = AnimationVarient.Sprint | AnimationVarient.Combat | WeaponVarients.Mask;
```
with
```csharp
    /// <summary>
    /// Varient bits an animation may carry to be loaded: Sprint, Combat, the four weapon bits and (since 5b-1, R-Panic) Panic;
    /// not Shoulder.
    /// </summary>
    public const AnimationVarient Loaded = AnimationVarient.Sprint | AnimationVarient.Combat | WeaponVarients.Mask | AnimationVarient.Panic;
```
and in the `Load` summary replace `(panic, shoulder) are left out` with `(shoulder) are left out`.

In `src/OniNextgen.Simulation/Sound/SoundCue.cs`, replace
```csharp
/// <summary>What a <see cref="SoundCue"/> asks the sound player to do.</summary>
public enum SoundCueKind { Impulse, AmbientStart, AmbientStop, AmbientVolume, DialogueStart, DialogueStop }
```
with
```csharp
/// <summary>
/// What a <see cref="SoundCue"/> asks the sound player to do. <see cref="Callout"/>: an AI's vocalisation line (R-Callouts),
/// on the dialogue bus in a voice of its own per speaker (<see cref="SoundCue.Slot"/>: the speaker's fighter id).
/// </summary>
public enum SoundCueKind { Impulse, AmbientStart, AmbientStop, AmbientVolume, DialogueStart, DialogueStop, Callout }
```

In `src/OniNextgen.Simulation/Sound/SoundState.cs`, in the class summary's list insert after the item that ends
`one-shots; every positioned start is also a <see cref="SoundEvent"/> for 5b's hearing.</item>`:
```csharp
/// <item>The AIs' callouts (<see cref="Callout"/>, R-Callouts) are cues only: no state, never in the dialogue slot.</item>
```
and insert after the `Say` method (before `    public void Register(CommandRegistry commands)`):
```csharp
    /// <summary>
    /// R-Callouts (D11): an AI's vocalisation <paramref name="line"/> at <paramref name="at"/>, said by
    /// <paramref name="speaker"/> (a <see cref="SoundCueKind.Callout"/> cue). It never occupies the dialogue slot, so a
    /// script's line is never dropped or delayed by it; while a dialogue line plays it is skipped (false), as is a line
    /// the sound library lacks. Its subtitle shows through the text state.
    /// </summary>
    public bool Callout(string line, Vector3 at, Fighter speaker)
    {
        if (DialoguePlaying || Library.Ambient(line) is null) return false;
        Cue(new SoundCue(SoundCueKind.Callout, line, at, 1, 0, SoundBus.Dialogue, speaker.Id, 0, false));
        return true;
    }

```

In `src/OniNextgen.Simulation/Level/TextState.cs`, replace the summary line
`/// subtitle area. A new line replaces the shown subtitle. Subtitles are presentation only (not in the state hash).</item>` with
```csharp
/// subtitle area. A new line replaces the shown subtitle. An AI's callout (a <see cref="SoundCueKind.Callout"/> cue,
/// R-Callouts) shows its subtitle the same way in the subtitle area, for its line's length +
/// <see cref="SubtitleStayTicks"/>, only outside cutscenes and when no dialogue subtitle shows (a newer callout replaces
/// an older one). Subtitles are presentation only (not in the state hash).</item>
```
add the field after `    private ScriptTask? _modalTask;`:
```csharp
    private bool _calloutShown;
```
and in `Step` replace the cue loop
```csharp
        foreach (var cue in _world.Sound.Cues)
        {
            if (cue.Kind != SoundCueKind.DialogueStart || cue.Tick != _world.Tick || cue.Silent) continue;
            if (Text.Subtitle(cue.Name) is not { } text) continue;
            int end = _world.Sound.DialogueEndsAt + SubtitleStayTicks;
            Subtitle = Shown(Text.SubtitleKey(cue.Name) ?? cue.Name, text, end, _world.Letterbox ? TextArea.Console : TextArea.Subtitle);
        }
```
with
```csharp
        foreach (var cue in _world.Sound.Cues)
        {
            if (cue.Kind is not (SoundCueKind.DialogueStart or SoundCueKind.Callout) || cue.Tick != _world.Tick || cue.Silent) continue;
            if (Text.Subtitle(cue.Name) is not { } text) continue;
            if (cue.Kind == SoundCueKind.Callout)
            {
                // R-Callouts: shown only outside cutscenes and when no dialogue subtitle shows.
                if (_world.Cutscene.InCutscene || _world.Letterbox || Subtitle is not null && !_calloutShown) continue;
                Subtitle = Shown(Text.SubtitleKey(cue.Name) ?? cue.Name, text,
                    _world.Tick + _world.Data.Sounds.DialogueTicks(cue.Name) + SubtitleStayTicks, TextArea.Subtitle);
                _calloutShown = true;
                continue;
            }
            int end = _world.Sound.DialogueEndsAt + SubtitleStayTicks;
            Subtitle = Shown(Text.SubtitleKey(cue.Name) ?? cue.Name, text, end, _world.Letterbox ? TextArea.Console : TextArea.Subtitle);
            _calloutShown = false;
        }
```

In `game/src/SoundPlayer.cs`, add the field after `    private readonly Dictionary<int, Ambient> _slots = new();`:
```csharp
    private readonly Dictionary<int, Ambient> _callouts = new();
```
in `Detach` add `        _callouts.Clear();` after `        _slots.Clear();`; in `AfterTick`, inside `if (skipping && !_skipping)`
after `            foreach (var sound in _oneShots.ToList()) sound.Stop();` add
```csharp
            foreach (var callout in _callouts.Values) callout.Stop(hard: true);
            _callouts.Clear();
```
and after the `case SoundCueKind.DialogueStop:` block (its `break;`) add
```csharp
                case SoundCueKind.Callout:
                    // R-Callouts: an AI's line in its own voice per speaker, beside the dialogue line (never replacing it).
                    if (_callouts.Remove(cue.Slot, out var said)) said.Stop(hard: true);
                    if (StartAmbient(cue.Name, cue.Position, SoundBus.Dialogue, SoundPriority.High, cue.Volume) is { } callout)
                    {
                        _callouts[cue.Slot] = callout;
                        _lines++;
                    }
                    break;
```

- [ ] **Step 4: Startle, panic and the lines in the brain**

In `src/OniNextgen.Simulation/Ai/AiProfile.cs`, insert after the `DefaultPursuit` field:
```csharp

    /// <summary>R-Panic: the neutral enemy range of a character without a NEUT behaviour [L].</summary>
    public const float DefaultEnemyRange = 100;

    /// <summary>R-Panic: how near a hostile must be to frighten a non-combatant: its NEUT's enemy range, else <see cref="DefaultEnemyRange"/> [L].</summary>
    public float EnemyRange { get; init; } = DefaultEnemyRange;
```
in the summary of `For` replace the two lines
```csharp
    /// no alarm groups and the built-in combat profile (AISA setups name none). The seed is
    /// <c>level × 1 000 003 + id</c>: the placement id, else the script id, else the creation index.
```
with
```csharp
    /// no alarm groups and the built-in combat profile (AISA setups name none). The enemy range is the placement's NEUT
    /// behaviour's, else <see cref="DefaultEnemyRange"/>. The seed is <c>level × 1 000 003 + id</c>: the placement id,
    /// else the script id, else the creation index.
```
and replace its last statement (`        return new AiProfile(ai, combat, placement.InitialAlert, …, seed);`, three lines) with
```csharp
        float range = world.Data.Characters.Neutrals.TryGetValue(placement.NeutralId, out var neutral) ? neutral.EnemyRange : DefaultEnemyRange;
        return new AiProfile(ai, combat, placement.InitialAlert, placement.MinimumAlert, placement.JobStartAlert,
            placement.InvestigateAlert, placement.Pursuit, placement.LostContact, placement.AlarmGroups, placement.NonCombatant,
            placement.Omniscient, seed) { EnemyRange = range };
```

Replace `src/OniNextgen.Simulation/Ai/AiBrain.cs` with:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// What an AI is doing (ai.md §3): its job, the first glance at a new contact, a pursuit (going to the contact, looking
/// around, the CHAR's pursuit modes), combat, an alarm run, or panic (Task 10).
/// </summary>
public enum AiState { Job, Glance, Pursuit, Combat, Alarm, Panic }

/// <summary>What the awareness indicator shows (the user's decision, spec §3): nothing, "?" or "!".</summary>
public enum AiAwareness { Unaware, Suspicious, Alerted }

/// <summary>
/// What the AI wants its body (<see cref="ScriptedBrain"/>) to do this tick: <see cref="MoveTo"/> an errand to that
/// point (running when <see cref="Run"/>), <see cref="Face"/> turn to that world direction (x, z), <see cref="Fight"/>
/// the sparring target, <see cref="Play"/> a one-off animation (Task 10); none of them in the job state, where the body
/// runs its job. <see cref="Activity"/> is the label's text ("" in the job: the path's).
/// </summary>
public readonly record struct AiDecision(AiState State, Vector3? MoveTo, bool Run, Vector2? Face, Fighter? Fight, AnimationType? Play,
    string Activity);

/// <summary>
/// One AI's knowledge, alert and state machine (ai.md §2.3, §3; R-Knowledge, R-Alert, R-Investigate; rulings "Combat
/// body", "Pursuit modes", "Unimportant noises"), the original's rules [L] in our structure. All its timers count its own
/// <see cref="Clock"/>, which advances once per Perception phase in which it is not passive.
/// <para>New knowledge about a hostile (<see cref="See"/>, <see cref="Hear"/>, <see cref="Hurt"/>) reaches the state
/// machine only when it concerns the most important contact. On the job (unless locked into an IgnorePlayer path point)
/// it raises the alert to the kind's level; a rise to combat with a character (a central sight, a hit) starts
/// <see cref="AiState.Combat"/>; at lull alert nothing else happens; otherwise it starts a pursuit: at once to the
/// contact (<see cref="CharacterPursuit.GoTo"/>) when the alert is at least medium and the contact is within the combat
/// profile's pursuit distance, else a <see cref="AiState.Glance"/> towards it for <see cref="GlanceTicks"/> (a lazy one
/// below medium alert: it does not look again until its body has turned or the glance is over), after which it goes
/// there if its alert is at least the CHAR's investigate level and the contact within the pursuit distance, else it
/// forgets. Reaching the contact (within <see cref="ArriveDistance"/>) starts a <see cref="LookAroundTicks"/> look-around;
/// then, if it would still pursue (alert and distance from where it left its job), the CHAR's pursuit mode for the
/// contact's strength and alert takes over; a forgotten contact runs the lost behaviour (return to the job, keep
/// looking, or run for an alarm if it was ever certain of the enemy). A contact's decay pauses while the AI goes to it
/// [L]. In combat the target's last known position follows the target; when its contact is no longer definite the AI
/// switches to another definite contact or pursues the target from where it actually is (D9), and its alert drops to
/// high; a target that dies gives way to another strong contact, else the AI walks to the body, looks for the class's
/// InvestigateBodyDelay and returns to its job (the original kept walking back to the body [L]: fixed).</para>
/// <para>R-Startle (Task 10): a rise of the alert to high or combat startles the AI (<see cref="AiDecision.Play"/>: the
/// startle animation by the contact's bearing, <see cref="StartleFor"/>) unless its class never startles or lacks that
/// animation, the contact is a forced target, it had already seen that character for certain, it was first alerted
/// more than <see cref="StartleWindowTicks"/> earlier, or it startled less than <see cref="StartledTicks"/> ago (the
/// original could startle again mid-startle: fixed) [L]; for <see cref="StartledTicks"/> after a startle, unless it
/// fights, it looks every 4 ticks. Its first rise of the alert says the startle line at once if it startled or went to
/// combat, else the alert line 60–90 ticks later unless a rise to combat comes first; once per life [L]. In the Look,
/// Wait, Move and Hunt pursuit modes it says the pursue line 120 ticks into the pursuit, then every 720–900 [L]; half
/// way through looking at a body, the check-body line [L]. R-Panic: a non-combatant does not raise its alert, fight or
/// pursue; a hurt, a gunshot or melee noise or a central sight of a hostile within its neutral enemy range (100 without
/// a NEUT) makes it panic for the combat profile's timer of that cause plus up to half of it again [L], cowering away
/// from the cause (Cower line 45 ticks in, then every 1500–2000 [L]); it stops 180 ticks after its cause is forgotten
/// or gone [L] and returns to its job when the time is up. The CHAR combat script is due when it first fights in a life
/// (<see cref="CombatScriptDue"/>). Lines are picked with its own random numbers (<see cref="AiCallouts"/>) and said
/// through <see cref="Speak"/>.</para>
/// </summary>
public sealed class AiBrain
{
    /// <summary>The look-around on reaching a contact; the combat target check period; a Look mode's scan direction lasts this long [L].</summary>
    public const int LookAroundTicks = 600, CombatCheckPeriod = 5, LookMinTicks = 100, LookMaxTicks = 200;

    /// <summary>A pursuit arrives this close to the contact [L]; the look-around and the Look and Glance modes scan this far each way (degrees).</summary>
    public const float ArriveDistance = 12, LookAroundAngle = 70, ScanAngle = 45;

    /// <summary>A glance's body has turned once its facing is this close to the glance direction (radians).</summary>
    public const float TurnedTolerance = 0.1f;

    /// <summary>R-Startle: no startle when first alerted longer ago; how long a startle makes it look every 4 ticks [L].</summary>
    public const int StartleWindowTicks = 60, StartledTicks = 180;

    /// <summary>R-Callouts [L]: the alert line's delay, the pursue line's first and following delays, the cower line's.</summary>
    public const int AlertLineMin = 60, AlertLineMax = 90, PursueLineFirst = 120, PursueLineMin = 720, PursueLineMax = 900,
        CowerLineFirst = 45, CowerLineMin = 1500, CowerLineMax = 2000;

    /// <summary>R-Panic [L]: how long a panic goes on once its cause is forgotten or gone.</summary>
    public const int PanicStopTicks = 180;

    private enum Check { Initial, PostGlance, PostArrival, ChangeTarget }

    private readonly AiTimers _timers;
    private bool _pursueDanger, _certain, _body, _lookAround, _turned = true, _saidAlert, _fought, _checkedBody;
    private int _scanUntil, _alertLineAt = -1, _startledAt = -1, _pursueSay, _cowerSay;
    private float _scanBase, _scanOffset, _facing;
    private AnimationType? _play;
    private ContactStrength _known;
    private Vector3 _position;
    private Vector3? _jobLocation;

    public AiBrain(AiProfile profile)
    {
        Profile = profile;
        _timers = AiTimers.From(profile.Class);
        Knowledge = new AiKnowledge(_timers, profile.Omniscient);
        Alert = new AiAlert(profile.InitialAlert, profile.MinimumAlert, _timers);
        Random = new Random(profile.Seed);
        Callouts = new AiCallouts(profile.Class.Vocalisations);
    }

    public AiProfile Profile { get; }
    public AiKnowledge Knowledge { get; private set; }
    public AiAlert Alert { get; private set; }
    public AiState State { get; private set; }

    /// <summary>The contact it glances at, pursues or fights (null on the job).</summary>
    public AiContact? Focus { get; private set; }

    /// <summary>Whom it fights (in <see cref="AiState.Combat"/>).</summary>
    public Fighter? CombatTarget { get; private set; }

    /// <summary>Ticks it has perceived (Perception phases while not passive).</summary>
    public int Clock { get; private set; }

    /// <summary>Its own random numbers (ruling "Determinism"; seeded by <see cref="AiProfile.Seed"/>).</summary>
    public Random Random { get; }

    /// <summary>The pursuit mode in <see cref="AiState.Glance"/> (Glance) and <see cref="AiState.Pursuit"/>; None otherwise.</summary>
    public CharacterPursuit Mode { get; private set; }

    /// <summary>Ticks left of the timed mode: the first glance, the look-around (0: none).</summary>
    public int Delay { get; private set; }

    /// <summary>Ticks left in which it does not look (a lazy glance until the body has turned; 0: none).</summary>
    public int VisionDelay { get; private set; }

    /// <summary>R-Hearing's 6-in-240 count of its unimportant noises per cause.</summary>
    public UnimportantCounter Unimportant { get; private set; } = new();

    /// <summary>The body is locked into an IgnorePlayer path point: new knowledge changes nothing on the job [L].</summary>
    public bool LockedIn { get; set; }

    /// <summary>The body runs to an alarm console (<c>ai2_doalarm</c>, or <see cref="StartAlarm"/>).</summary>
    public bool AlarmRunning { get; set; }

    /// <summary>The lost behaviour FindAlarm: the body starts a run to the nearest ready alarm console (false: none).</summary>
    public Func<bool>? StartAlarm { get; set; }

    /// <summary>Its class's vocalisations (R-Callouts).</summary>
    public AiCallouts Callouts { get; }

    /// <summary>Says a picked line (the body: <see cref="SoundState.Callout"/>); null: silent.</summary>
    public Action<string>? Speak { get; set; }

    /// <summary>The character it thinks for (its position and facing for the rules); null: those of its last <see cref="Think"/>.</summary>
    public Fighter? Body { get; set; }

    /// <summary>Whether the body can play an animation of that type now (null: yes); a startle it cannot play does not happen [L].</summary>
    public Func<AnimationType, bool>? CanPlay { get; set; }

    /// <summary>R-Startle: it startled less than <see cref="StartledTicks"/> ago and does not fight: it looks every 4 ticks.</summary>
    public bool Startled => _startledAt >= 0 && Clock - _startledAt < StartledTicks && State != AiState.Combat;

    /// <summary>R-Panic: the clock at which its panic ends.</summary>
    public int PanicUntil { get; private set; }

    /// <summary>It has just fought for the first time in this life: the CHAR combat script is due (the AI system runs it, then clears this).</summary>
    public bool CombatScriptDue { get; set; }

    public AiAwareness Awareness => State switch
    {
        AiState.Job => AiAwareness.Unaware,
        AiState.Glance or AiState.Pursuit => AiAwareness.Suspicious,
        _ => AiAwareness.Alerted,
    };

    /// <summary>The label text of the last decision.</summary>
    public string Activity { get; private set; } = "";

    /// <summary>
    /// R-Startle [L]: the startle animation for a contact at <paramref name="bearingRadians"/> from the facing (positive:
    /// towards the left): within ±45° forward, 45–135° left, beyond 135° back, −135 to −45° right.
    /// </summary>
    public static AnimationType StartleFor(float bearingRadians)
    {
        float a = Wrap(bearingRadians + MathF.PI / 4);
        if (a < 0) a += 2 * MathF.PI;
        return a < MathF.PI / 2 ? AnimationType.StartleFw
            : a < MathF.PI ? AnimationType.StartleLt
            : a < 1.5f * MathF.PI ? AnimationType.StartleBk
            : AnimationType.StartleRt;
    }

    /// <summary>How long a first glance at a contact of <paramref name="kind"/> lasts [L] (a forced target gets none).</summary>
    public static int GlanceTicks(ContactKind kind) => kind switch
    {
        ContactKind.UnimportantSound => 30,
        ContactKind.InterestingSound => 60,
        ContactKind.DangerSound => 90,
        ContactKind.MeleeSound or ContactKind.GunshotSound => 120,
        ContactKind.Glimpse or ContactKind.Sight => 180,
        ContactKind.HitMelee or ContactKind.HitGun => 600,
        ContactKind.Alarm => 300,
        _ => 0,
    };

    /// <summary>One Perception phase: the clock, the decay of contacts (paused for the contact it goes to) and alert, the timed modes.</summary>
    public void Tick()
    {
        Clock++;
        var focus = Focus;
        if (State == AiState.Pursuit && Mode == CharacterPursuit.GoTo && focus is { Strength: > ContactStrength.Forgotten })
            focus.ChangedAt++;   // [L]: no decay while it goes there
        var before = focus?.Strength;
        Knowledge.Step(Clock);
        Alert.Step(Clock, State == AiState.Job && !LockedIn);
        if (State == AiState.Combat && CombatTarget is { Alive: true } target && focus is { Strength: ContactStrength.Definite })
            focus.LastKnown = target.Position;   // [L]: in combat it knows where the target is until it loses contact
        if (focus is not null && focus == Focus && focus.Strength < before) Degraded(focus);
        if (Delay > 0 && State is AiState.Glance or AiState.Pursuit && --Delay == 0) NextMode();
        Lines();
        if (State == AiState.Panic && Clock > PanicUntil) ReturnToJob();
    }

    /// <summary>A look found <paramref name="target"/> (5b-1 perceives only characters hostile either way).</summary>
    public void See(Fighter target, Sighting sighting, bool hostile)
    {
        if (!hostile || sighting == Sighting.None) return;
        Before(target);
        var c = sighting == Sighting.Sight
            ? Knowledge.Post(ContactKind.Sight, ContactStrength.Definite, target.Position, target, ContactPriority.Hostile, Clock)
            : Knowledge.Post(ContactKind.Glimpse, ContactStrength.Weak, target.Position, target, ContactPriority.Hostile, Clock);
        Notify(c);
    }

    /// <summary>A heard noise's contact (the AI system has already promoted a run of unimportant ones).</summary>
    public void Hear(HeardNoise heard, bool hostile)
    {
        if (!hostile) return;
        Before(heard.About);
        Notify(Knowledge.Post(heard.Kind, heard.Strength, heard.Where, heard.About, ContactPriority.Hostile, Clock));
    }

    /// <summary>It was hurt by <paramref name="attacker"/>: a definite (melee) or strong (gun) threat [L].</summary>
    public void Hurt(Fighter attacker, bool melee)
    {
        Before(attacker);
        Notify(Knowledge.Hurt(attacker, melee, Clock));
    }

    /// <summary>
    /// Whether it looks this Perception phase: not while a lazy glance turns its body (until turned or the delay runs
    /// out: then at once); else on its staggered schedule, every 59 ticks on the job, 15 glancing or pursuing, 5 in combat.
    /// Called once per Perception phase.
    /// </summary>
    public bool WantsLook(int index)
    {
        if (VisionDelay > 0)
        {
            if (_turned) VisionDelay = 0;
            else VisionDelay--;
            return VisionDelay == 0;
        }
        if (Startled) return AiVision.LooksThisTick(Clock, index, AiVision.StartledPeriod);
        int period = State switch
        {
            AiState.Combat => CombatCheckPeriod,
            AiState.Pursuit => AiVision.PursuitPeriod,
            AiState.Glance => AiVision.GlancePeriod,
            _ => AiVision.LookPeriod,
        };
        return AiVision.LooksThisTick(Clock, index, period);
    }

    /// <summary>
    /// The decision for this tick. <paramref name="lockedIn"/>: the body stands on an IgnorePlayer path point;
    /// <paramref name="arrived"/>: the errand to <see cref="AiDecision.MoveTo"/> finished (or was skipped as stuck).
    /// </summary>
    public AiDecision Think(Fighter self, bool lockedIn, bool arrived)
    {
        _position = self.Position;
        _facing = self.Facing;
        LockedIn = lockedIn;
        if (AlarmRunning && State is AiState.Job or AiState.Glance or AiState.Pursuit)
        {
            if (State == AiState.Job) _jobLocation = Here;
            State = AiState.Alarm;
            Mode = CharacterPursuit.None;
            Delay = VisionDelay = 0;
        }
        else if (!AlarmRunning && State == AiState.Alarm) ReturnToJob();
        if (arrived && State == AiState.Pursuit && Mode == CharacterPursuit.GoTo) Arrive();

        var decision = State switch
        {
            AiState.Job => new AiDecision(AiState.Job, null, false, null, null, null, ""),
            AiState.Alarm => new AiDecision(AiState.Alarm, null, false, null, null, null, ""),
            AiState.Combat => new AiDecision(AiState.Combat, null, false, null, CombatTarget, null, "fight"),
            AiState.Panic => Cower(),
            _ => Pursue(),
        };
        if (_play is { } play)
        {
            decision = decision with { Play = play };
            _play = null;
        }
        _turned = decision.Face is not { } face || MathF.Abs(Wrap(MathF.Atan2(face.X, face.Y) - self.Facing)) < TurnedTolerance;
        Activity = decision.Activity;
        return decision;
    }

    /// <summary>
    /// <paramref name="character"/> left the world: its contact goes; if it was the focus, the AI goes to its next
    /// hostile contact when it would pursue it, else back to its job [L].
    /// </summary>
    public void Forget(Fighter character)
    {
        bool focused = Focus?.Character == character || CombatTarget == character;
        Knowledge.Remove(character);
        if (!focused) return;
        if (State == AiState.Panic)
        {
            Focus = null;
            PanicUntil = Math.Min(PanicUntil, Clock + PanicStopTicks);   // [L]: its cause is gone
            return;
        }
        if (State == AiState.Combat) Alert.LeaveCombat(Clock);
        Focus = null;
        CombatTarget = null;
        if (State != AiState.Alarm
            && Knowledge.Contacts.FirstOrDefault(c => c.Strength > ContactStrength.Forgotten && c.Priority >= ContactPriority.Hostile) is { } next)
        {
            Focus = next;
            if (DesirePursuit(Check.ChangeTarget))
            {
                _body = _lookAround = false;
                Delay = 0;
                Mode = CharacterPursuit.GoTo;
                BeginMode();
                return;
            }
        }
        if (State != AiState.Alarm) ReturnToJob();
    }

    private Vector3 Here => Body?.Position ?? _position;

    private float Facing => Body?.Facing ?? _facing;

    /// <summary>A revived character: fresh knowledge, its initial alert, its job.</summary>
    public void Reset()
    {
        Knowledge = new AiKnowledge(_timers, Profile.Omniscient);
        Alert = new AiAlert(Profile.InitialAlert, Profile.MinimumAlert, _timers);
        Unimportant = new UnimportantCounter();
        LockedIn = AlarmRunning = false;
        _saidAlert = _fought = CombatScriptDue = false;
        _alertLineAt = _startledAt = -1;
        _play = null;
        ReturnToJob();
    }

    public void Hash(StateHasher hasher)
    {
        hasher.Add(Clock);
        hasher.Add((int)State | (int)Mode << 4 | (_pursueDanger ? 1 << 8 : 0) | (_certain ? 1 << 9 : 0) | (_body ? 1 << 10 : 0)
                   | (_lookAround ? 1 << 11 : 0) | (_turned ? 1 << 12 : 0) | (LockedIn ? 1 << 13 : 0) | (AlarmRunning ? 1 << 14 : 0));
        hasher.Add(Delay);
        hasher.Add(VisionDelay);
        hasher.Add(Focus is null ? -2 : Focus.Character?.Id ?? -1);
        hasher.Add(CombatTarget?.Id ?? -1);
        hasher.Add(_scanUntil);
        hasher.Add(_scanBase);
        hasher.Add(_scanOffset);
        hasher.Add(_jobLocation ?? new Vector3(float.NaN));
        hasher.Add((_saidAlert ? 1 : 0) | (_fought ? 2 : 0) | (_checkedBody ? 4 : 0) | (CombatScriptDue ? 8 : 0));
        hasher.Add(_alertLineAt);
        hasher.Add(_startledAt);
        hasher.Add(_pursueSay);
        hasher.Add(_cowerSay);
        hasher.Add(PanicUntil);
        hasher.Add((int?)_play ?? -1);
        Knowledge.Hash(hasher);
        Alert.Hash(hasher);
        Unimportant.Hash(hasher);
    }

    /// <summary>R-Knowledge: new knowledge in each state.</summary>
    private void Notify(AiContact contact)
    {
        if (Profile.NonCombatant)
        {
            NotifyNonCombatant(contact);
            return;
        }
        switch (State)
        {
            case AiState.Job:
                NotifyCasual(contact);
                break;
            case AiState.Glance or AiState.Pursuit:
                NotifyPursuit(contact);
                break;
            case AiState.Alarm when contact.Kind is ContactKind.HitMelee or ContactKind.HitGun && contact == Knowledge.Top:
                // 5b-1 stand-in for the alarm state's rules (5b-4): it fights back when hurt, else runs on.
                Alert.Raise(CharacterAlert.Combat, Clock);
                EnterCombat(contact);
                break;
            case AiState.Alarm:
                if (contact == Knowledge.Top) Alert.Raise(AiAlert.For(contact.Kind), Clock);
                break;
        }
    }

    /// <summary>R-Alert in the casual states [L]: the alert, combat, and (on the job) the start of a pursuit.</summary>
    private void NotifyCasual(AiContact contact)
    {
        if (State == AiState.Job && LockedIn) return;
        if (contact != Knowledge.Top || contact.Strength <= ContactStrength.Forgotten) return;
        var to = AiAlert.For(contact.Kind);
        if (to >= Alert.Level)
        {
            bool rose = Alert.Raise(to, Clock);
            bool startled = rose && Alert.Level >= CharacterAlert.High && Startle(contact);
            if (rose && !_saidAlert)
            {
                // R-Callouts [L]: the startle line at once when startled or fully alerted, else the alert line soon.
                if (startled || Alert.Level == CharacterAlert.Combat)
                {
                    Say(AiVocalisation.Startle);
                    _saidAlert = true;
                    _alertLineAt = -1;
                }
                else if (_alertLineAt < 0) _alertLineAt = Clock + Random.Next(AlertLineMin, AlertLineMax);
            }
            if (to == CharacterAlert.Combat && contact.Character is { Alive: true })
            {
                EnterCombat(contact);
                return;
            }
        }
        if (Alert.Level == CharacterAlert.Lull) return;
        if (State == AiState.Job) EnterPursuit(contact);
    }

    /// <summary>R-Investigate: new knowledge while glancing or pursuing [L].</summary>
    private void NotifyPursuit(AiContact contact)
    {
        NotifyCasual(contact);
        if (State is not (AiState.Glance or AiState.Pursuit)) return;
        _pursueDanger = Alert.Level >= CharacterAlert.Medium;
        var best = Knowledge.Top;
        if (best != Focus)
        {
            if (best is not { Priority: >= ContactPriority.Hostile, Strength: > ContactStrength.Forgotten }) return;
            Focus = best;   // a new, more important threat
        }
        if (!DesirePursuit(Check.ChangeTarget)) return;
        _body = _lookAround = false;
        Delay = 0;
        Mode = CharacterPursuit.GoTo;
        BeginMode();
    }

    private void EnterCombat(AiContact contact)
    {
        if (Profile.NonCombatant) return;
        if (State == AiState.Job) _jobLocation = Here;
        if (!_fought)
        {
            _fought = true;
            CombatScriptDue = true;   // the CHAR combat script, once per life
        }
        State = AiState.Combat;
        Focus = contact;
        CombatTarget = contact.Character;
        Mode = CharacterPursuit.None;
        Delay = VisionDelay = 0;
        _body = _lookAround = false;
    }

    /// <summary>The start of a pursuit [L]: at once to a danger within reach, else a glance first.</summary>
    private void EnterPursuit(AiContact contact)
    {
        if (State == AiState.Job) _jobLocation = Here;
        Focus = contact;
        CombatTarget = null;
        _body = _lookAround = false;
        _certain = contact.Highest >= ContactStrength.Definite;
        _pursueDanger = Alert.Level >= CharacterAlert.Medium;
        _pursueSay = PursueLineFirst;
        Delay = 0;
        if (_pursueDanger && DesirePursuit(Check.Initial))
        {
            State = AiState.Pursuit;
            Mode = CharacterPursuit.GoTo;
        }
        else
        {
            State = AiState.Glance;
            Mode = CharacterPursuit.Glance;
            Delay = GlanceTicks(contact.Kind);
            if (!_pursueDanger) VisionDelay = Delay;   // a lazy glance: no looks until the body has turned
        }
        ChangeMode();
        BeginMode();
    }

    /// <summary>Starts <see cref="Mode"/>.</summary>
    private void BeginMode()
    {
        switch (Mode)
        {
            case CharacterPursuit.Forget:
                Lost();
                return;
            case CharacterPursuit.Look or CharacterPursuit.Glance:
                if (State != AiState.Glance) State = AiState.Pursuit;
                _scanBase = Focus is { } f ? MathF.Atan2(f.LastKnown.X - Here.X, f.LastKnown.Z - Here.Z) : 0;
                _scanOffset = 0;
                _scanUntil = State == AiState.Glance ? int.MaxValue : Clock;   // a first glance looks straight at it
                return;
            default:
                State = AiState.Pursuit;   // GoTo, and Wait, Move, Hunt: stand still [L]
                return;
        }
    }

    /// <summary>A timed mode ran out [L].</summary>
    private void NextMode()
    {
        if (State == AiState.Glance)
        {
            State = AiState.Pursuit;
            Mode = DesirePursuit(Check.PostGlance) ? CharacterPursuit.GoTo : CharacterPursuit.Forget;
            BeginMode();
        }
        else if (_lookAround)
        {
            _lookAround = false;
            if (_body || !DesirePursuit(Check.PostArrival))
            {
                Mode = CharacterPursuit.Forget;
                BeginMode();
            }
            else if (ChangeMode()) BeginMode();
        }
    }

    /// <summary>Reached the contact (or the body): the look-around, or the look at the body.</summary>
    private void Arrive()
    {
        Mode = CharacterPursuit.Look;
        _lookAround = true;
        _checkedBody = false;
        Delay = _body ? Math.Max(1, Profile.Class.InvestigateBodyDelay) : LookAroundTicks;
        BeginMode();
    }

    /// <summary>The focus contact weakened [L].</summary>
    private void Degraded(AiContact contact)
    {
        if (State == AiState.Panic)
        {
            if (contact.Strength <= ContactStrength.Forgotten) PanicUntil = Math.Min(PanicUntil, Clock + PanicStopTicks);
        }
        else if (State == AiState.Combat)
        {
            if (contact.Strength == ContactStrength.Dead) TargetDied();
            else if (contact.Strength < ContactStrength.Definite) LostContact();
        }
        else if (State is AiState.Glance or AiState.Pursuit && ChangeMode()) BeginMode();
    }

    /// <summary>The target died: another strong contact, else the body [L].</summary>
    private void TargetDied()
    {
        var dead = Focus!;
        var next = Best(ContactStrength.Strong, dead);
        if (next is { Strength: ContactStrength.Definite })
        {
            EnterCombat(next);
            return;
        }
        Alert.LeaveCombat(Clock);
        if (next is not null)
        {
            State = AiState.Pursuit;
            EnterPursuit(next);
            return;
        }
        State = AiState.Pursuit;
        Focus = dead;
        CombatTarget = null;
        _body = true;
        _lookAround = false;
        Delay = 0;
        Mode = CharacterPursuit.GoTo;
        BeginMode();
    }

    /// <summary>The target is no longer definite: another definite contact, else pursue it from where it is (D9) [L].</summary>
    private void LostContact()
    {
        var target = Focus!;
        if (Best(ContactStrength.Definite, target) is { } next)
        {
            EnterCombat(next);
            return;
        }
        Alert.LeaveCombat(Clock);
        State = AiState.Pursuit;
        EnterPursuit(target);
    }

    /// <summary>The most important other living hostile contact at least <paramref name="strength"/>.</summary>
    private AiContact? Best(ContactStrength strength, AiContact except) =>
        Knowledge.Contacts.FirstOrDefault(c => c != except && c.Character is { Alive: true } && c.Strength >= strength
                                               && c.Priority >= ContactPriority.Hostile);

    /// <summary>The pursuit mode for the focus's strength and the alert [L]; true when it changed.</summary>
    private bool ChangeMode()
    {
        if (Delay > 0 || Focus is not { } focus) return false;
        CharacterPursuit next;
        bool forced = false;
        if (Mode == CharacterPursuit.Forget)
        {
            next = Mode;
            forced = true;
        }
        else
        {
            bool seen = Alert.Level >= CharacterAlert.Medium;
            switch (focus.Strength)
            {
                case ContactStrength.Definite or ContactStrength.Strong or ContactStrength.Weak:
                    if (focus.Strength == ContactStrength.Definite) _certain = true;
                    next = Profile.PursuitFor(focus.Strength, seen);
                    break;
                case ContactStrength.Forgotten:
                    if (Profile.Lost == CharacterLostBehavior.KeepLooking) return false;
                    next = CharacterPursuit.Forget;
                    forced = true;
                    break;
                default:
                    // Dead: walk to the body, look, return (the original went back to the body for ever [L]).
                    _body = true;
                    _lookAround = false;
                    Mode = CharacterPursuit.GoTo;
                    return true;
            }
        }
        if (next == CharacterPursuit.None) return false;
        if (next != CharacterPursuit.Forget && next == Mode) return false;
        if (Mode == CharacterPursuit.GoTo && !forced) return false;   // a GoTo is not interrupted
        Mode = next;
        return true;
    }

    /// <summary>Whether it would pursue its focus [L]: alert at least the investigate level and within the pursuit distance.</summary>
    private bool DesirePursuit(Check check)
    {
        if (Alert.Level < Profile.InvestigateAlert) return false;
        float limit = Profile.Combat.PursuitDistance;
        if (limit <= 0) return true;   // pursuit distance 0: always
        // 5b-1: straight-line distances (5b-2: path distances). After arriving, or for a new target, measured from where
        // it left its job; before, from where it stands to the contact.
        if (check is Check.PostArrival or Check.ChangeTarget) return _jobLocation is not { } job || Vector3.Distance(Here, job) < limit;
        return Focus is { } f && Vector3.Distance(Here, f.LastKnown) < limit;
    }

    /// <summary>The lost behaviour [L]: an alarm run if it was certain of the enemy and finds a console, else the job.</summary>
    private void Lost()
    {
        if (!_body && Profile.Lost == CharacterLostBehavior.FindAlarm && _certain && StartAlarm?.Invoke() == true)
        {
            State = AiState.Alarm;
            Mode = CharacterPursuit.None;
            Delay = VisionDelay = 0;
            AlarmRunning = true;
            return;
        }
        ReturnToJob();
    }

    private void ReturnToJob()
    {
        State = AiState.Job;
        Focus = null;
        CombatTarget = null;
        Mode = CharacterPursuit.None;
        Delay = VisionDelay = 0;
        _body = _lookAround = false;
        _jobLocation = null;
    }

    /// <summary>Remembers the highest strength known of <paramref name="character"/> before a post (a startle needs a first sighting).</summary>
    private void Before(Fighter? character) => _known = Knowledge.Find(character)?.Highest ?? ContactStrength.Forgotten;

    /// <summary>R-Startle [L]: the animation to play, if this rise startles it.</summary>
    private bool Startle(AiContact contact)
    {
        if ((Profile.Class.Flags & OnccAiFlags.NoStartleAnim) != 0 || contact.Priority == ContactPriority.Forced) return false;
        if (contact.Highest <= _known && contact.Highest >= ContactStrength.Definite) return false;   // seen before
        if (Alert.FirstAlertedAt >= 0 && Clock > Alert.FirstAlertedAt + StartleWindowTicks) return false;
        if (_startledAt >= 0 && Clock - _startledAt < StartledTicks) return false;
        var type = StartleFor(MathF.Atan2(contact.LastKnown.X - Here.X, contact.LastKnown.Z - Here.Z) - Facing);
        if (CanPlay is { } can && !can(type)) return false;
        _play = type;
        _startledAt = Clock;
        return true;
    }

    /// <summary>R-Panic [L]: a non-combatant's new knowledge.</summary>
    private void NotifyNonCombatant(AiContact contact)
    {
        if (contact.Strength <= ContactStrength.Forgotten || contact.Character is null) return;
        int ticks = contact.Kind switch
        {
            ContactKind.MeleeSound => Profile.Combat.Panic.Melee,
            ContactKind.GunshotSound => Profile.Combat.Panic.GunFire,
            ContactKind.Sight => Profile.Combat.Panic.Sight,
            ContactKind.HitMelee or ContactKind.HitGun => Profile.Combat.Panic.Hurt,
            _ => -1,
        };
        if (ticks < 0) return;
        bool hurt = contact.Kind is ContactKind.HitMelee or ContactKind.HitGun;
        if (!hurt && Vector3.Distance(Here, contact.LastKnown) > Profile.EnemyRange) return;   // too far to worry
        if (State != AiState.Panic)
        {
            if (State == AiState.Job) _jobLocation = Here;
            State = AiState.Panic;
            Mode = CharacterPursuit.None;
            Delay = VisionDelay = 0;
            _cowerSay = CowerLineFirst;
            Focus = null;
        }
        PanicUntil = Math.Max(PanicUntil, Clock + Random.Next(ticks, ticks + ticks / 2 + 1));
        if (Focus is null || contact.Strength > Focus.Strength) Focus = contact;   // the most disturbing cause
    }

    /// <summary>The timed lines [L]: the alert line, the pursue line, the check-body line, the cower line.</summary>
    private void Lines()
    {
        if (_alertLineAt >= 0 && Clock >= _alertLineAt)
        {
            _alertLineAt = -1;
            _saidAlert = true;
            Say(AiVocalisation.Alert);
        }
        if (State == AiState.Pursuit && !_body && Mode is CharacterPursuit.Look or CharacterPursuit.Wait or CharacterPursuit.Move
                or CharacterPursuit.Hunt && _pursueSay > 0 && --_pursueSay == 0)
        {
            Say(AiVocalisation.Pursue);
            _pursueSay = Random.Next(PursueLineMin, PursueLineMax);
        }
        if (State == AiState.Pursuit && _body && _lookAround && !_checkedBody && Delay < Profile.Class.InvestigateBodyDelay / 2)
        {
            _checkedBody = true;
            Say(AiVocalisation.CheckBody);
        }
        if (State == AiState.Panic && _cowerSay > 0 && --_cowerSay == 0)
        {
            Say(AiVocalisation.Cower);
            _cowerSay = Random.Next(CowerLineMin, CowerLineMax);
        }
    }

    /// <summary>A line with its chance, on its own random numbers; said through <see cref="Speak"/>.</summary>
    private void Say(AiVocalisation v)
    {
        if (Callouts.Pick(v, Random) is { } line) Speak?.Invoke(line);
    }

    /// <summary>The decision while panicking: face away from its cause (stand where it is).</summary>
    private AiDecision Cower()
    {
        Vector2? away = null;
        if (Focus is { } cause)
        {
            var d = new Vector2(Here.X - cause.LastKnown.X, Here.Z - cause.LastKnown.Z);
            if (d.LengthSquared() > 1e-6f) away = Vector2.Normalize(d);
        }
        return new AiDecision(AiState.Panic, null, false, away, null, null, $"panic {Math.Max(0, PanicUntil - Clock)}");
    }

    /// <summary>The decision while glancing or pursuing.</summary>
    private AiDecision Pursue()
    {
        var focus = Focus!;
        switch (Mode)
        {
            case CharacterPursuit.GoTo:
                return new AiDecision(State, focus.LastKnown, _pursueDanger, null, null, null, _body ? "check body" : "pursuit GoTo");
            case CharacterPursuit.Look or CharacterPursuit.Glance:
                if (Clock >= _scanUntil)
                {
                    float range = (_lookAround && !_body ? LookAroundAngle : ScanAngle) * MathF.PI / 180;
                    _scanOffset = (float)(Random.NextDouble() * 2 - 1) * range;
                    _scanUntil = Clock + Random.Next(LookMinTicks, LookMaxTicks + 1);
                }
                float angle = _scanBase + _scanOffset;
                string text = State == AiState.Glance ? $"glance {Delay}" : _lookAround ? $"look around {Delay}" : $"pursuit {Mode}";
                return new AiDecision(State, null, false, new Vector2(MathF.Sin(angle), MathF.Cos(angle)), null, null, text);
            default:
                return new AiDecision(State, null, false, null, null, null, $"pursuit {Mode}");
        }
    }

    private static float Wrap(float a)
    {
        while (a > MathF.PI) a -= 2 * MathF.PI;
        while (a <= -MathF.PI) a += 2 * MathF.PI;
        return a;
    }
}
```

- [ ] **Step 5: The body and the combat script**

Replace `src/OniNextgen.Simulation/Ai/AiSystem.cs` with:
```csharp
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// The AIs' perception (ruling "Perception phase"; R-Vision, R-Hearing, R-Knowledge): in every Perception phase, for
/// each living scripted AI that is not passive (its own or the level's switch, or a cutscene's), in creation order: its
/// clock and decay (<see cref="AiBrain.Tick"/>); the previous tick's hits and shots that hurt it (melee hits as definite,
/// shots as strong threats on the attacker, unless a friend hurt it [L]); every noise of the previous tick it hears
/// (<see cref="AiHearing.Hear"/> with its class's acuity and the level's doors), in emission order, about characters
/// hostile to it or it to them (the player not while it ignores her; noises without a cause only when they are danger,
/// melee or gunshot noises [L]), where a run of unimportant noises from one cause is promoted to an interesting one
/// (<see cref="UnimportantCounter"/>, the BSL variables <c>ai2_stopignoring_count</c> and <c>ai2_stopignoring_time</c>
/// [L]); and, when its look schedule says so (<see cref="AiBrain.WantsLook"/>), a look at every such character
/// (<see cref="AiVision.Look"/>; a contact already definite stays seen in the wider cone). A character that leaves the
/// world is forgotten by every AI; a revived one starts afresh. The CHAR event scripts the AIs make due (the combat
/// script when one first fights in a life) are queued and run in the Scripts phase, after the scheduler, in order
/// (<see cref="LevelWorld.RunEvent"/>; ai.md §1.1).
/// </summary>
public sealed class AiSystem : ILevelSystem
{
    /// <summary>The BSL variables of the unimportant-noise promotion [L].</summary>
    public const string StopIgnoringCount = "ai2_stopignoring_count", StopIgnoringTime = "ai2_stopignoring_time";

    private readonly LevelWorld _world;
    private readonly List<(ScriptCharacter Character, string Function, string Origin)> _scripts = new();

    public AiSystem(LevelWorld world)
    {
        _world = world;
        world.Variables.Define(StopIgnoringCount, BslValue.Of(UnimportantCounter.DefaultCount));
        world.Variables.Define(StopIgnoringTime, BslValue.Of(UnimportantCounter.DefaultTicks));
        world.Characters.Removed += gone =>
        {
            foreach (var (_, brain) in Ais) brain.Ai.Forget(gone.Fighter);
        };
        world.Characters.Revived += c => (c.Brain as ScriptedBrain)?.Ai.Reset();
    }

    /// <summary>Every character with a scripted brain, in creation order.</summary>
    public IEnumerable<(ScriptCharacter Character, ScriptedBrain Brain)> Ais =>
        _world.Characters.All.Where(c => c.Brain is ScriptedBrain).Select(c => (c, (ScriptedBrain)c.Brain));

    public void Register(CommandRegistry commands)
    {
    }

    /// <summary>Queues a character's event script (<paramref name="function"/>; empty: none) for the next Scripts phase.</summary>
    public void QueueScript(ScriptCharacter c, string function, string origin)
    {
        if (function.Length > 0) _scripts.Add((c, function, origin));
    }

    public void Step(LevelPhase phase)
    {
        if (phase == LevelPhase.Scripts)
        {
            foreach (var (c, function, origin) in _scripts.ToList()) _world.RunEvent(function, c.Fighter, origin);
            _scripts.Clear();
            return;
        }
        if (phase != LevelPhase.Perception || _world.AiPassive) return;
        int count = _world.Variables[StopIgnoringCount].Int, ticks = _world.Variables[StopIgnoringTime].Int;
        foreach (var (character, brain) in Ais.ToList())
        {
            var self = character.Fighter;
            if (!self.Alive || brain.Passive) continue;
            var ai = brain.Ai;
            ai.Tick();
            foreach (var hit in _world.Combat.Hits)
                if (hit.Victim == self && hit.Damage > 0 && Hurts(self, hit.Attacker)) ai.Hurt(hit.Attacker, melee: true);
            foreach (var shot in _world.Combat.Shots)
                if (shot.Victim == self && shot.Damage > 0 && shot.Owner is { } owner && Hurts(self, owner)) ai.Hurt(owner, melee: false);
            Hear(brain, self, count, ticks);
            if (ai.WantsLook(character.Index)) Look(brain, self);
            if (ai.CombatScriptDue)
            {
                ai.CombatScriptDue = false;
                QueueScript(character, _world.ScriptsOf(self).Combat, "combat");
            }
        }
    }

    public void Hash(StateHasher hasher)
    {
        hasher.Add(_scripts.Count);
        foreach (var (c, function, _) in _scripts)
        {
            hasher.Add(c.Index);
            hasher.Add(function);
        }
        foreach (var (character, brain) in Ais)
        {
            hasher.Add(character.Index);
            brain.Ai.Hash(hasher);
        }
    }

    /// <summary>Whether <paramref name="self"/> perceives <paramref name="other"/> (ruling "What an AI perceives").</summary>
    public bool Perceives(ScriptedBrain brain, Fighter self, Fighter other) =>
        other != self && other.Alive && (Teams.Hostile(self.Team, other.Team) || Teams.Hostile(other.Team, self.Team))
        && !(other == _world.Player && brain.IgnorePlayer);

    /// <summary>A hurt from <paramref name="attacker"/> is knowledge unless a friend did it [L].</summary>
    private static bool Hurts(Fighter self, Fighter attacker) => attacker != self && !Teams.Friendly(self.Team, attacker.Team);

    private void Hear(ScriptedBrain brain, Fighter self, int count, int ticks)
    {
        var ai = brain.Ai;
        float acuity = ai.Profile.Class.EarshotRadius;
        foreach (var noise in _world.Noise.Heard)
        foreach (var heard in AiHearing.Hear(noise, self, acuity, _world.Doors.All))
        {
            bool hostile = heard.About is { } about
                ? Perceives(brain, self, about)
                : heard.Kind is ContactKind.DangerSound or ContactKind.MeleeSound or ContactKind.GunshotSound;
            if (!hostile) continue;
            var h = heard;
            if (h.Kind == ContactKind.UnimportantSound && ai.Unimportant.Count(h.About, ai.Clock, count, ticks))
                h = h with { Kind = ContactKind.InterestingSound };
            ai.Hear(h, true);
        }
    }

    private void Look(ScriptedBrain brain, Fighter self)
    {
        var ai = brain.Ai;
        var cone = ai.Profile.Class.Vision;
        foreach (var other in _world.Combat.Fighters)
        {
            if (!Perceives(brain, self, other)) continue;
            bool definite = ai.Knowledge.Find(other)?.Strength == ContactStrength.Definite;
            var seen = AiVision.Look(_world.Combat.Level, self, cone, other, definite);
            if (seen != Sighting.None) ai.See(other, seen, true);
        }
    }
}
```

In `src/OniNextgen.Simulation/Level/ScriptedBrain.cs`, replace the `ScriptedBrain` class summary with:
```csharp
/// <summary>
/// The body of a script-created AI (scripted-characters.md §6.1; R-Path; spec §7.3, §7.15; 5b-1 ruling "Where the AI
/// state lives"): a job (its CHAR patrol path, or idle) and a current state (the job, or a path an <c>ai2_dopath</c>
/// started), driven by its <see cref="AiBrain"/> (<see cref="Ai"/>). A finished path that is not the job returns to the
/// job; a finished job leaves the character idle where it stands. Each tick it asks the AI for its decision and carries
/// it out: on the job it walks its path (ReturnToNearest: from the nearest movement point when it comes back); a
/// pursuit's <see cref="AiDecision.MoveTo"/> is an errand (path <c>pursuit</c>, run or walk, arriving within
/// <see cref="AiBrain.ArriveDistance"/>; skipped points are logged as unsticks), a <see cref="AiDecision.Face"/> turns the
/// body, combat drives the unchanged sparring brain against the AI's one target (it never picks one itself; the 5a
/// nearest-hostile trigger is gone). A <see cref="AiDecision.Play"/> (a startle) is started and played out before
/// anything else; while the AI panics the body has the panic varient (crouching instead when its class has no panic
/// animations) and turns away; the AI's callouts are said through <see cref="SoundState.Callout"/>. <c>ai2_attack</c>
/// forces a target until it dies, whatever the AI thinks (5a; Task 11 makes it a contact). Knocked down, it gets up the
/// sparring brain's way. A revived character starts its job again. R-Alarm (5a stand-in): <c>ai2_doalarm</c>, or the
/// AI's FindAlarm, sends it running straight to a console's marker (an errand like <c>ai2_dopath</c>); on arrival it
/// uses the console (<see cref="Consoles.Use"/>) and goes back to its job; after <see cref="AlarmGiveUpTicks"/> ticks
/// it gives up. Path finding is milestone 5b-2.
/// </summary>
```
add the field after `    private readonly SparringBrain _fight;`:
```csharp
    private readonly bool _panicAnimations;
```
in the constructor replace `        Ai = new AiBrain(AiProfile.For(character, world)) { StartAlarm = StartAlarm };` with
```csharp
        Ai = new AiBrain(AiProfile.For(character, world))
        {
            Body = character.Fighter, StartAlarm = StartAlarm, Speak = Say, CanPlay = CanPlay,
        };
        var moves = character.Fighter.Moves;
        _panicAnimations = moves.Candidates(AnimationState.Standing, AnimationType.Stand, AnimationVarient.Panic)
            .Any(c => (c.Animation.Varient & AnimationVarient.Panic) != 0);
```
in `Think` insert after `        _arrived = false;`:
```csharp
        self.Controller.PanicVarient = decision.State == AiState.Panic && _panicAnimations;
        if (decision.Play is { } play) self.Controller.TryStart(play);
        if (IsStartle(self.Controller.Animation.Type))
        {
            Activity = "startle";   // R-Startle [L]: the animation plays out before anything else
            return CombatIntent.None;
        }
```
replace
```csharp
        if (decision.Face is { } face)
        {
            Activity = decision.Activity;
            return new CombatIntent(new MovementIntent(Vector2.Zero, Face: face));
        }
```
with
```csharp
        if (decision.Face is not null || decision.State == AiState.Panic)
        {
            // R-Panic: a class without panic animations crouches where it stands.
            Activity = decision.Activity;
            bool crouch = decision.State == AiState.Panic && !_panicAnimations;
            return new CombatIntent(new MovementIntent(Vector2.Zero, Crouch: crouch, Face: decision.Face));
        }
```
and insert before `    private void DropErrand()`:
```csharp
    private static bool IsStartle(AnimationType type) =>
        type is AnimationType.StartleFw or AnimationType.StartleLt or AnimationType.StartleBk or AnimationType.StartleRt;

    /// <summary>R-Callouts: the AI's line at its feet.</summary>
    private void Say(string line) => _world.Sound.Callout(line, Character.Fighter.Position, Character.Fighter);

    /// <summary>R-Startle [L]: the class has an animation of <paramref name="type"/> from where it stands.</summary>
    private bool CanPlay(AnimationType type)
    {
        var c = Character.Fighter.Controller;
        return Character.Fighter.Moves.Candidates(c.State, type, c.Varient).Count > 0;
    }

```

- [ ] **Step 6: Record startle, panic and the lines in ai.md**

In `docs/formats/ai.md` §3, after the Panic bullet's line
`  from the enemy, no blocking; ends after the timer and returns to the job. There is **no surrender** in Oni.` add:
```
  As built (5b-1, `AiBrain`): a non-combatant does not raise its alert; a hurt, or a melee or gunshot noise or a central
  sight of a hostile within its NEUT enemy range (100 without one), starts or extends the panic by the profile's timer
  for that cause plus up to half of it again [L]; it ends 180 ticks after its cause is forgotten or leaves the world [L].
  The body turns away from the cause with the panic varient (its panic idles: civilians, thugs and Konoko have them,
  strikers do not, and then it crouches); the cower line comes 45 ticks in, then every 1500–2000 [L]. Kneeling within
  20 units of the cause and the faster scream when hurt are not modelled.
```
and in §9 replace the bullet `- Vocalisation timing details and the class sound-probability fields (all 100 for the strikers' main lines).` with:
```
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
```

- [ ] **Step 7: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~AiStartleTests|FullyQualifiedName~AiPanicTests|FullyQualifiedName~AiCalloutTests|FullyQualifiedName~AiBrainTests|FullyQualifiedName~ScriptedBrainTests|FullyQualifiedName~MovementSetTests"`
Expected: PASS: 65 passed (22 `AiBrainTests`, 6 `AiStartleTests`, 4 `AiPanicTests`, 6 `AiCalloutTests`, 12 `ScriptedBrainTests`, 15 `MovementSetTests`).

Run: `dotnet test --filter "FullyQualifiedName~AiRealDataTests|FullyQualifiedName~AiScenarioTests" --logger "console;verbosity=detailed"`
Expected: PASS: 12 passed; among the lines, both sets alike:
```
 ae: startle for 42 ticks (TRAMSTRCOMrun1stepa), then 'fight konoko' from tick 44
 ae: arrived at 237, back on the job at 4737, guard at <-7.080882, 0, 4.5782733>; Job Unaware alert High top GunshotSound/Forgotten 'idle'
 ae: glance at 109, combat at 118, konoko at 122.0; Combat Alerted alert Combat top Sight/Definite 'startle'
 ae Low: heard 4 footsteps, glance at 805, combat at 823; Combat Alerted alert Combat top Sight/Definite 'fight konoko'
 ae: 18 classes, 29 distinct lines
```

- [ ] **Step 8: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 1342 passed and 209 skipped without the data; 1551 passed and none skipped with it; the game builds with 0
errors and 0 warnings.

- [ ] **Step 9: The checks**

Run, one after the other: `PLAYTHROUGH_HEADLESS=1 bash scripts/playthrough-check.sh`, `WALK_HEADLESS=1 bash scripts/walk-check.sh`,
`DUEL_HEADLESS=1 bash scripts/duel-check.sh`, `RANGE_HEADLESS=1 bash scripts/range-check.sh`, `SCRIPT_HEADLESS=1 bash scripts/script-check.sh`.
Expected: all exit 0: the playthrough prints exactly Task 9's lines (both sets green, level 2 opening at tick 38801, the same skips and
unsticks: no cheat needed); walk 30 `ok` lines, duel 12 and range 22 lines as before; script-check every level
`errors=0` with only the allow-listed stubs (levels 1 and 2 `stubs=-`; AE level 12's `missing=` is 1 again).
If a playthrough leg fails on your machine, apply the ruling "The playthrough stays green"'s fallbacks in order, each
commented in `scripts/playthroughs/level1.txt`, and record them in the rulings as "Measured in Task 10".

- [ ] **Step 10: Commit**

```bash
git add src/OniNextgen.Simulation/Ai/AiCallouts.cs \
  src/OniNextgen.Simulation/Ai/AiBrain.cs \
  src/OniNextgen.Simulation/Ai/AiProfile.cs \
  src/OniNextgen.Simulation/Ai/AiSystem.cs \
  src/OniNextgen.Simulation/Level/ScriptedBrain.cs \
  src/OniNextgen.Simulation/CharacterController.cs \
  src/OniNextgen.Simulation/MovementSet.cs \
  src/OniNextgen.Simulation/Sound/SoundCue.cs \
  src/OniNextgen.Simulation/Sound/SoundState.cs \
  src/OniNextgen.Simulation/Level/TextState.cs \
  game/src/SoundPlayer.cs \
  docs/formats/ai.md \
  tests/OniNextgen.Formats.Tests/Simulation/AiStartleTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/AiPanicTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/AiCalloutTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/AiBrainTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/MovementSetTests.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/AiRealDataTests.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/AiScenarioTests.cs
git commit -m "AI startle, panic, callouts and the combat script" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

### Task 11: Script hooks and alarms

`ai2_attack` becomes a forced definite contact (no startle, combat at once, preferred until the target dies, leaves or
is forgotten); `ai2_setalert c level` (names `lull`, `low`, `medium`, `high`, `combat`); `ai2_tripalarm group
[character]` and a console's ActivateAlarm N (ruling "Alarms"), with the CHAR Alarm script once per life;
`ai2_lookatchar c t` (the body faces t while it stands on its job); the BSL variable `ai2_ignore_player`; passivity
freezes (ruling "Passivity", already true since Task 9: pinned here by a test).

Measured and decided while building this task ([L] read for behaviour only):
- **The commands' signatures are the original's** (its command table, as bsl.md's dump_docs):
  `ai2_tripalarm alarm_id:int [ai_name:string | script_id:int | ]`, `ai2_setalert [ai_name:string | script_id:int]
  alert:string`, `ai2_lookatchar [ai_name:string | script_id:int] [ai_name:string | script_id:int]`. So
  `ai2_lookatchar` **needs both characters** (the skeleton's optional target and "without one stops" do not exist):
  `LookAt` lasts while the AI stands on its job and ends when it leaves the job, when a script gives it a path
  (`ai2_dopath`) or when the target dies or leaves; the test is `Ai2_lookatchar_turns_it_to_the_target_until_it_leaves_its_job`.
  Registering `ai2_tripalarm` makes level 2's `ai2_tripalarm konoko 1` an argument-mismatch **error**, as in the
  original (bsl.md); neither the script-check's 10 800 ticks nor the playthrough reach it (both `errors=0`).
  `CommandStubTests.A_stub_takes_any_arguments_warns_once_and_returns_its_default` and
  `ScriptCheckTests.Stubs_outside_the_allow_list_fail_levels_1_and_2_only_when_strict` used `ai2_tripalarm` as their
  example stub: they now use `ai2_forget`.
- **`ai2_attack` [L]:** a definite contact of priority Forced (kind `Forced`) and combat at once whatever the state,
  IgnorePlayer lock-in or team, without a startle (the startle line is still said when the alert first rises to
  combat, as for any rise). A non-combatant only takes note, as the original's non-combatant ignores it (Review
  Focus 2's "non-combatant" case: no fight). A passive AI is put into combat at once and fights when released. The
  forced target is perceived whatever its team and even while the AI ignores the player (the original perceives it
  as a threat). A second order demotes the first target to an ordinary contact; when the target dies, leaves or is
  forgotten its contact is demoted (`AiKnowledge.Prioritize`, added) and the AI goes on by its knowledge: another
  definite contact → combat, else the body (`check body`), then its job. Two choices of ours (the original applied
  the pursuit distance and the usual target switch): a forced target is pursued whatever the pursuit distance, and a
  lost forced target is pursued rather than swapped for another definite contact. The 5a `ScriptedBrain.ForcedTarget`
  override is gone: `ForcedTarget` is now a read-only view of `AiBrain.Forced`, `Fighting` is `State == Combat`, and
  the forced target is cleared by `AiBrain.Forget`/`Reset` (the `Removed` handler in `ScriptedBrains` is deleted).
- **Alarms [L]:** the cause of `ai2_tripalarm` is the named AI, else the player (also for `0`, the player's id, and an
  unknown name). A console's ActivateAlarm names its user; when the user is an AI (an alarm run), the original named
  that AI, whom its friends ignore, so the alarm alerted nobody — **fixed**: the cause is the AI's most important
  living hostile contact, else the player. Frozen AIs (passive, all passive, a cutscene's passivity) and AIs that do
  not perceive the cause ignore alarms. The alarm contact is new knowledge like any other (alert high, a startle is
  possible, a pursuit by the usual rules: GoTo within the pursuit distance, else a 300-tick glance). The alarm script
  runs once per life, queued for the Scripts phase; the Scripts phase now empties its queue before running it, so a
  script that trips an alarm queues the next scripts for the next tick instead of losing them.
- **`ai2_setalert` [L]** sets the level up or down (even below the minimum) with no contact, so it never startles; an
  unknown name is an error `could not find alert status '<name>'`.
- **`ai2_ignore_player`** (an engine flag since 5a) is read by `AiSystem.Perceives`: it hides the player from every
  AI's sight and hearing; hits still count.
- **Measured (both sets):** level 1's console 6 (events Script `alarm_trig`, ActivateAlarm 4) alerts
  `Alarm_Bay4_Striker_1` and `Alarm_Bay4_Striker_2` (mask 16) to high (both go to Pursuit); level 2's `ai2_tripalarm
  1` and `2` alert `hall_striker_2` (mask 2) and `backup_thug_2` (mask 4), one placement each. The playthrough prints
  exactly Task 10's lines (both sets green, level 2 opening at tick 38801; no cheat needed); the script-check's levels
  1–4 are unchanged but for their hashes; AE level 14's stubs lose `ai2_lookatchar`.

**Files:**
- Modify: `src/OniNextgen.Simulation/Ai/AiBrain.cs`, `src/OniNextgen.Simulation/Ai/AiKnowledge.cs` (`Prioritize`), `src/OniNextgen.Simulation/Ai/AiSystem.cs`, `src/OniNextgen.Simulation/Level/ScriptedBrain.cs` (`ai2_attack` rewired; commands keep their 5a signatures), `docs/formats/ai.md` (§3.1 "Ours today" column and as built, §6), `docs/formats/scripted-characters.md` (command table, R-Path/R-Alarm notes)
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/AiCommandTests.cs`, `tests/OniNextgen.Formats.Tests/Simulation/AlarmTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Simulation/ScriptedBrainTests.cs` (`Ai2_attack_forces_a_target_until_it_dies`), `tests/OniNextgen.Formats.Tests/Simulation/CommandStubTests.cs`, `tests/OniNextgen.Formats.Tests/Simulation/ScriptCheckTests.cs` (the example stub), `tests/OniNextgen.Formats.Tests/RealDataTests/AiRealDataTests.cs`
- Not changed (measured): `BasicCommands.cs`/`CommandStubs` (registered names override their stubs), `ScriptCheck.cs` (allow-list unchanged).

**Interfaces:**
- Consumes: Tasks 7–10 (`AiKnowledge.Post`, `ContactKind.Forced`, `ContactPriority.Forced`, `AiAlert.Set`, `AiBrain` with its startle rule that already skips forced contacts, `AiSystem.QueueScript`, `AiSystem.Perceives`); `CommandRegistry`, `CommandContext` (`Arg`, `Str`, `Int`, `Has`, `Missing`, `Error`), `ScriptCharacters.Find`, `LevelWorld.OnObjectEvent`, `ObjectEventType.ActivateAlarm`, `ObjectEvent.TargetId`, `Consoles.Activate` (its user), `EngineVariables`, `LevelWorld.AiPassive` (`AllPassive` or `Cutscene.AiPassive`), `CharacterScripts.Alarm`, `CharacterPlacement.AlarmGroups`/`InAlarmGroup`.
- Produces (namespace `OniNextgen.Simulation`):
  - `AiBrain`: `void Force(Fighter target)`; `void SetAlert(CharacterAlert level)`; `void Alarm(Fighter cause)` (strong Alarm contact, new knowledge as any other; `AlarmScriptDue` once per life); `Fighter? Forced { get; }`; `Fighter? LookAt { get; set; }` (`ai2_lookatchar`; cleared when the AI leaves its job); `bool AlarmScriptDue { get; set; }`.
  - `AiKnowledge.Prioritize(AiContact contact, ContactPriority priority)` (added: a forced target that is no longer one).
  - `AiSystem`: `void TripAlarm(int group, Fighter? cause)` (cause null → the player); `static IReadOnlyList<string> AlertNames` (`lull`, `low`, `medium`, `high`, `combat`); `const string IgnorePlayerVariable = "ai2_ignore_player"`; `bool Frozen(ScriptedBrain brain)` (passive, all passive or cutscene passivity); `Perceives` also true for the AI's forced target and false for the player under `ai2_ignore_player`.
  - Registered (by `AiSystem.Register`): `ai2_setalert [ai_name:string | script_id:int] alert:string`, `ai2_tripalarm alarm_id:int [ai_name:string | script_id:int | ]`, `ai2_lookatchar [ai_name:string | script_id:int] [ai_name:string | script_id:int]` (measured: the original's signatures; amended in Task 11); `ai2_attack` keeps its 5a signature (registered by `ScriptedBrains`, now `brain.Ai.Force`).
  - `ScriptedBrain.ForcedTarget` becomes get-only (`Ai.Forced` while alive); `ScriptedBrain.Fighting` = `Ai.State == AiState.Combat`; `ScriptedBrain.DoPath` clears `Ai.LookAt`.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/AiCommandTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.AiBrainTests;
using static OniNextgen.Formats.Tests.Simulation.AiStartleTests;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// The scripts' AI hooks (ai.md §3.1; ruling "Passivity"; Review Focus 2 and 5): <c>ai2_attack</c> as a forced
/// contact, <c>ai2_setalert</c>, <c>ai2_lookatchar</c>, the variable <c>ai2_ignore_player</c>, and passivity freezing an
/// AI. Brain-level parts use <see cref="AiBrainTests"/>' guard at the origin facing +Z with Konoko 100 units behind it;
/// level parts a Syndicate guard at (0, 0, 50) facing +X and Konoko at the origin.
/// </summary>
public class AiCommandTests
{
    /// <summary>A started level with Konoko and a Syndicate guard (script id 2) at (0, 0, 50) facing +X, plus <paramref name="extra"/>.</summary>
    private static (LevelWorld World, ScriptedBrain Guard) Level(params CharacterPlacement[] extra)
    {
        var guard = SpawnTests.Placement(2, "guard") with { Scripts = CharacterScripts.None };
        var spawns = string.Concat(new[] { guard }.Concat(extra).Select(p => $"ai2_spawn {p.Name}\n"));
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{spawns}}}" },
            placements: new[] { LevelWorlds.Player(), guard }.Concat(extra).ToList()));
        world.Start();
        world.Scripts.Execute("chr_invincible 0 1");
        return (world, (ScriptedBrain)world.Characters.Find(BslValue.Of("guard"))!.Brain);
    }

    private static void Step(LevelWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Step();
    }

    [Fact]
    public void Ai2_attack_on_an_unaware_locked_in_or_passive_guard_fights_without_startle_and_falls_back_after()
    {
        // Unaware and facing away: a forced definite contact, combat at once, no startle (only the startle line, as any
        // rise to combat says it), the target the most important contact.
        var (brain, guard, konoko, said) = Speaker();
        brain.Force(konoko);
        var d = brain.Think(guard, false, false);
        Assert.Equal((AiState.Combat, (AnimationType?)null), (d.State, d.Play));
        Assert.Same(konoko, d.Fight);
        Assert.Same(konoko, brain.Forced);
        Assert.Equal((ContactKind.Forced, ContactStrength.Definite, ContactPriority.Forced),
            (brain.Knowledge.Top!.Kind, brain.Knowledge.Top.Strength, brain.Knowledge.Top.Priority));
        Assert.Equal(CharacterAlert.Combat, brain.Alert.Level);
        Assert.Equal(new[] { "startle 0" }, said);

        // Locked into an IgnorePlayer point: a sight changes nothing, the order does.
        var (locked, guard2, konoko2, _) = Setup();
        konoko2.Controller.Teleport(new Vector3(0, 0, 50));
        locked.Think(guard2, true, false);
        locked.See(konoko2, Sighting.Sight, true);
        Assert.Equal(AiState.Job, Run(locked, guard2, 1, lockedIn: true).State);
        locked.Force(konoko2);
        Assert.Same(konoko2, Run(locked, guard2, 1, lockedIn: true).Fight);

        // Its own team, then a second order: the new target takes over, the old one becomes an ordinary contact.
        var (loyal, guard3, konoko3, d3) = Setup();
        var pal = d3.Add(new Vector3(30, 0, 0), 0, team: Teams.Syndicate);
        loyal.Force(konoko3);
        loyal.Force(pal);
        Assert.Equal((AiState.Combat, pal), (loyal.State, loyal.CombatTarget));
        Assert.Equal((pal, ContactPriority.Forced), (loyal.Knowledge.Top!.Character, loyal.Knowledge.Top.Priority));
        Assert.Equal(ContactPriority.Hostile, loyal.Knowledge.Find(konoko3)!.Priority);

        // The forced target dies: back to its knowledge (Konoko, still definite) ...
        pal.SetHealth(0);
        Run(loyal, guard3, 1);
        Assert.Null(loyal.Forced);
        Assert.Equal((AiState.Combat, konoko3), (loyal.State, loyal.CombatTarget));
        Assert.Equal(ContactPriority.Hostile, loyal.Knowledge.Find(pal)!.Priority);

        // ... or, knowing nobody else, to its job by way of the body (look InvestigateBodyDelay).
        var (lone, guard4, konoko4, _) = Setup();
        lone.Force(konoko4);
        konoko4.SetHealth(0);
        Assert.Equal("check body", Run(lone, guard4, 1).Activity);
        Arrive(lone, guard4);
        Run(lone, guard4, OnccAi.Default.InvestigateBodyDelay);
        Assert.Equal(AiState.Job, lone.State);

        // A non-combatant only takes note [L].
        var (civilian, guard5, konoko5, _) = Setup(Profile(nonCombatant: true));
        civilian.Force(konoko5);
        Assert.Equal((AiState.Job, (Fighter?)null), (civilian.State, civilian.Forced));
        Assert.Equal(ContactStrength.Definite, civilian.Knowledge.Find(konoko5)!.Strength);

        // In a level: a passive guard that ignores the player takes the order, stands while passive (frozen) and fights
        // once released; Konoko stays perceived though it ignores her.
        var (world, body) = Level();
        world.Scripts.Execute("ai2_makeignoreplayer guard 1");
        world.Scripts.Execute("ai2_passive guard 1");
        world.Scripts.Execute("ai2_attack guard 0");
        Assert.Equal((AiState.Combat, world.Player), (body.State, body.ForcedTarget));
        var at = body.Character.Fighter.Position;
        Step(world, 60);
        Assert.Equal((at, "passive", 0), (body.Character.Fighter.Position, body.Activity, body.Ai.Clock));
        world.Scripts.Execute("ai2_passive guard 0");
        Step(world, 300);
        Assert.Equal("fight konoko", body.Activity);
        Assert.Equal(ContactStrength.Definite, body.Ai.Knowledge.Find(world.Player!)!.Strength);
        world.Scripts.Execute("ai2_attack guard nobody");
        Assert.Equal(1, world.Log.MissingObjects["character nobody"]);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Ai2_setalert_sets_and_an_unknown_level_is_an_error()
    {
        var (world, guard) = Level();
        world.Scripts.Execute("ai2_setalert guard high");
        Assert.Equal(CharacterAlert.High, guard.Ai.Alert.Level);
        world.Scripts.Execute("ai2_setalert guard lull");   // below the minimum is allowed [L]
        Assert.Equal(CharacterAlert.Lull, guard.Ai.Alert.Level);
        world.Scripts.Execute("ai2_setalert guard combat");
        Assert.Equal((CharacterAlert.Combat, AiState.Job), (guard.Ai.Alert.Level, guard.State));   // no contact: no fight
        Assert.Equal(0, world.Log.Errors);

        world.Scripts.Execute("ai2_setalert guard alarmed");
        Assert.Equal(1, world.Log.Errors);
        Assert.Contains(world.Log.Diagnostics, d => d.Message.Contains("could not find alert status 'alarmed'"));
        Assert.Equal(CharacterAlert.Combat, guard.Ai.Alert.Level);
        world.Scripts.Execute("ai2_setalert nobody high");
        Assert.Equal(1, world.Log.MissingObjects["character nobody"]);
        Assert.Equal(new[] { "lull", "low", "medium", "high", "combat" }, AiSystem.AlertNames);
    }

    [Fact]
    public void Ai2_setalert_high_makes_a_later_interesting_noise_draw_it_at_once()
    {
        // At low alert an interesting noise draws a 60-tick glance; set to high, the AI goes there at once, and the set
        // itself startles nobody.
        var (low, _, konoko, _) = Setup();
        low.Hear(Heard(AiSoundType.Interesting, konoko), true);
        Assert.Equal(AiState.Glance, low.State);

        var (high, guard, konoko2, said) = Speaker();
        high.SetAlert(CharacterAlert.High);
        Assert.Equal((AiState.Job, (AnimationType?)null), (high.State, high.Think(guard, false, false).Play));
        high.Hear(Heard(AiSoundType.Interesting, konoko2), true);
        var d = high.Think(guard, false, false);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo, (AnimationType?)null), (high.State, high.Mode, d.Play));
        Assert.Equal(konoko2.Position, d.MoveTo);
        Assert.Empty(said);
    }

    [Fact]
    public void Ai2_lookatchar_turns_it_to_the_target_until_it_leaves_its_job()
    {
        // A friend 100 units behind the guard (-X; Konoko ignored): it turns to it and stands; the command needs both
        // characters [L].
        var pal = SpawnTests.Placement(3, "pal", x: -100) with { Scripts = CharacterScripts.None };
        var (world, guard) = Level(pal);
        world.Scripts.Execute("ai2_ignore_player = 1");
        world.Scripts.Execute("ai2_lookatchar guard pal");
        Step(world, 60);
        Assert.Equal("look at", guard.Activity);
        Assert.Equal(-MathF.PI / 2, guard.Character.Fighter.Facing, 0.1f);
        world.Scripts.Execute("ai2_lookatchar guard nobody");
        Assert.Equal(1, world.Log.MissingObjects["character nobody"]);
        Assert.Equal(0, world.Log.Errors);

        // Leaving the job (a gunshot) ends it: back on the job it no longer turns to it.
        var (brain, self, konoko, d) = Setup(Profile(alert: CharacterAlert.High));
        var friend = d.Add(new Vector3(100, 0, 0), 0, team: Teams.Syndicate);
        brain.LookAt = friend;
        var look = brain.Think(self, false, false);
        Assert.Equal((AiState.Job, "look at"), (look.State, look.Activity));
        Assert.Equal(new Vector2(1, 0), look.Face);
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        brain.Think(self, false, false);
        Assert.Null(brain.LookAt);
        brain.Forget(konoko);
        Assert.Equal((AiState.Job, (Vector2?)null), (brain.State, brain.Think(self, false, false).Face));
    }

    [Fact]
    public void Ai2_ignore_player_variable_hides_the_player_from_every_ai()
    {
        // Konoko 100 units in front of the guard: unseen while the variable is set, seen at once when it is cleared.
        var (world, guard) = Level();
        world.Player!.Controller.Teleport(new Vector3(100, 0, 50));
        world.Scripts.Execute("ai2_ignore_player = 1");
        Step(world, 300);
        Assert.Equal((AiState.Job, (AiContact?)null), (guard.State, guard.Ai.Knowledge.Top));
        world.Scripts.Execute("ai2_ignore_player = 0");
        Step(world, AiVision.LookPeriod + 2);
        Assert.True(guard.Fighting);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Passivity_during_a_pursuit_freezes_it_and_it_continues_after_release()
    {
        // Review Focus 5: a gunshot 150 units behind the guard sends it there; each kind of passivity (ai2_passive,
        // ai2_allpassive, a cutscene) freezes it where it is (no perception, clock, decay or movement) for 300 ticks; after
        // release it goes on with the same pursuit, its timers where they were.
        foreach (var (on, off) in new[]
                 {
                     ("ai2_passive guard 1", "ai2_passive guard 0"), ("ai2_allpassive 1", "ai2_allpassive 0"),
                     ("begin_cutscene", "end_cutscene"),
                 })
        {
            var (world, guard) = Level();
            world.Scripts.Execute("ai2_makeignoreplayer guard 1");   // it does not see her on its way
            var konoko = world.Player!;
            konoko.Controller.Teleport(new Vector3(-150, 0, 50));
            guard.Ai.Hear(Heard(AiSoundType.Gunshot, konoko), true);
            Step(world, 30);
            Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo), (guard.State, guard.Ai.Mode));
            var contact = guard.Ai.Knowledge.Find(konoko)!;
            var before = (guard.Ai.Clock, contact.Strength, contact.ChangedAt, guard.Ai.Alert.Level, guard.Ai.Alert.DecayTicks);

            world.Scripts.Execute(on);
            Step(world, 30);   // the run comes to a stop
            var at = guard.Character.Fighter.Position;
            Step(world, 270);
            Assert.Equal(before, (guard.Ai.Clock, contact.Strength, contact.ChangedAt, guard.Ai.Alert.Level, guard.Ai.Alert.DecayTicks));
            Assert.Equal((at, "passive", AiState.Pursuit), (guard.Character.Fighter.Position, guard.Activity, guard.State));

            world.Scripts.Execute(off);
            Step(world, 10);
            Assert.Equal((before.Clock + 10, AiState.Pursuit, CharacterPursuit.GoTo), (guard.Ai.Clock, guard.State, guard.Ai.Mode));
            Assert.Equal("pursuit GoTo", guard.Activity);
            Assert.True(guard.Character.Fighter.Position.X < at.X - 1, on);
            Assert.Equal(0, world.Log.Errors);
        }
    }
}
```

Create `tests/OniNextgen.Formats.Tests/Simulation/AlarmTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// R-Alarm's 5b-1 part (ai.md §4.4; ruling "Alarms"): a tripped alarm group gives its AIs a strong alarm contact on the
/// cause and runs their alarm scripts once; sources are <c>ai2_tripalarm</c> and a console's ActivateAlarm event.
/// Konoko stands at the origin; the guards are Syndicate AIs at (x, 0, 50) facing +X with the given alarm groups.
/// </summary>
public class AlarmTests
{
    private static CharacterPlacement Guard(uint id, string name, uint groups, float x = 0, CharacterTeam team = CharacterTeam.Syndicate) =>
        SpawnTests.Placement(id, name, x: x, team: team) with
        {
            AlarmGroups = groups, Scripts = CharacterScripts.None with { Alarm = "alarmed" },
        };

    /// <summary>A started level with Konoko and <paramref name="guards"/>; the alarm script logs <c>name tick</c>.</summary>
    private static (LevelWorld World, List<string> Log) Level(params CharacterPlacement[] guards)
    {
        var spawns = string.Concat(guards.Select(p => $"ai2_spawn {p.Name}\n"));
        var world = LevelWorlds.World(LevelWorlds.Data(new[]
        {
            $"func void main(void)\n{{\n{spawns}}}\nfunc void alarmed(string ai_name)\n{{\ndprint(ai_name)\n}}",
        }, placements: new[] { LevelWorlds.Player() }.Concat(guards).ToList()));
        var log = new List<string>();
        world.DebugPrinted += line => log.Add($"{line} {world.Tick}");
        world.Start();
        world.Scripts.Execute("chr_invincible 0 1");
        return (world, log);
    }

    private static ScriptedBrain Brain(LevelWorld world, string name) => (ScriptedBrain)world.Characters.Find(BslValue.Of(name))!.Brain;

    [Fact]
    public void Tripping_group_4_alerts_only_mask_16_ais_with_a_strong_contact_on_the_player()
    {
        var (world, _) = Level(Guard(2, "a", 16), Guard(3, "b", 16 | 2, x: 20), Guard(4, "c", 2, x: 40));
        world.Scripts.Execute("ai2_tripalarm 4");
        foreach (var name in new[] { "a", "b" })
        {
            var ai = Brain(world, name).Ai;
            var contact = ai.Knowledge.Top!;
            Assert.Equal((world.Player, ContactKind.Alarm, ContactStrength.Strong), (contact.Character, contact.Kind, contact.Strength));
            Assert.Equal(CharacterAlert.High, ai.Alert.Level);
            Assert.NotEqual(AiState.Job, ai.State);
        }
        var c = Brain(world, "c").Ai;
        Assert.Equal((AiState.Job, (AiContact?)null, CharacterAlert.Low), (c.State, c.Knowledge.Top, c.Alert.Level));
        world.Scripts.Execute("ai2_tripalarm 1 0");   // [L]: script id 0 is the player, the cause by default anyway
        Assert.Equal(world.Player, c.Knowledge.Top!.Character);
        world.Scripts.Execute("ai2_tripalarm 40");   // no such group: nothing
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Tripalarm_with_a_character_names_the_cause()
    {
        // A TCTF intruder (hostile to the Syndicate guard) 300 units away is the named cause.
        var (world, _) = Level(Guard(2, "a", 16), Guard(3, "intruder", 0, x: 300, team: CharacterTeam.TCTF));
        var intruder = world.Characters.Find(BslValue.Of("intruder"))!.Fighter;
        world.Scripts.Execute("ai2_tripalarm 4 intruder");
        var contact = Brain(world, "a").Ai.Knowledge.Top!;
        Assert.Equal((intruder, ContactKind.Alarm, intruder.Position), (contact.Character, contact.Kind, contact.LastKnown));
        world.Scripts.Execute("ai2_tripalarm konoko 1");   // [D] level 2's mismatch: not executed (bsl.md)
        Assert.Equal(1, world.Log.Errors);
    }

    [Fact]
    public void A_console_activate_alarm_event_alerts_its_group_with_the_user_as_cause()
    {
        var events = new[] { new ObjectEvent(ObjectEventType.ActivateAlarm, null, 4) };
        var (world, _) = Level(Guard(2, "a", 16), Guard(3, "b", 16, x: 20), Guard(4, "intruder", 0, x: 300, team: CharacterTeam.TCTF));
        world.RunEvents(events, world.Player, "console 6");
        Assert.Equal(world.Player, Brain(world, "a").Ai.Knowledge.Top!.Character);

        // An AI uses the console (its alarm run): the cause is the enemy it knows of, not itself.
        var (world2, _) = Level(Guard(2, "a", 16), Guard(3, "b", 16, x: 20), Guard(4, "intruder", 0, x: 300, team: CharacterTeam.TCTF));
        var a = world2.Characters.Find(BslValue.Of("a"))!.Fighter;
        var intruder = world2.Characters.Find(BslValue.Of("intruder"))!.Fighter;
        Brain(world2, "a").Ai.Hurt(intruder, melee: false);
        world2.RunEvents(events, a, "console 9");
        Assert.Equal(intruder, Brain(world2, "b").Ai.Knowledge.Top!.Character);
        Assert.Equal(ContactKind.Alarm, Brain(world2, "b").Ai.Knowledge.Top!.Kind);
    }

    [Fact]
    public void The_alarm_script_runs_once_per_character()
    {
        // ai.md §1.1: queued when the alarm contact comes, run in the Scripts phase with the AI's name; once per life.
        var (world, log) = Level(Guard(2, "a", 16), Guard(3, "b", 16, x: 20));
        world.Step();
        world.Scripts.Execute("ai2_tripalarm 4");
        Assert.Empty(log);
        int tick = world.Tick;
        world.Step();
        Assert.Equal(new[] { $"a {tick}", $"b {tick}" }, log);
        world.Scripts.Execute("ai2_tripalarm 4");
        world.Step();
        Assert.Equal(2, log.Count);
    }

    [Fact]
    public void Passive_ais_ignore_alarms()
    {
        var (world, log) = Level(Guard(2, "a", 16), Guard(3, "b", 16, x: 20));
        world.Scripts.Execute("ai2_passive a 1");
        world.Scripts.Execute("ai2_tripalarm 4");
        Assert.Null(Brain(world, "a").Ai.Knowledge.Top);
        Assert.NotNull(Brain(world, "b").Ai.Knowledge.Top);

        var (world2, log2) = Level(Guard(2, "a", 16));
        world2.Scripts.Execute("ai2_allpassive 1");
        world2.Scripts.Execute("ai2_tripalarm 4");
        world2.Step();
        Assert.Null(Brain(world2, "a").Ai.Knowledge.Top);
        Assert.Empty(log2);
        world.Step();   // b's alarm script ran, a's did not
        Assert.Equal(new[] { $"b {world.Tick - 1}" }, log);
    }

    [Fact]
    public void An_alerted_ai_pursues_the_alarm_cause_by_the_usual_rules()
    {
        // The built-in combat profile pursues within 200 units: the near guard runs to Konoko 50 units away at once; the
        // far one, 600 units away, glances 300 ticks towards her and returns to its job at high alert.
        var (world, _) = Level(Guard(2, "near", 16), Guard(3, "far", 16, x: 600));
        world.Scripts.Execute("ai2_tripalarm 4");
        var near = Brain(world, "near");
        var far = Brain(world, "far");
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo), (near.State, near.Ai.Mode));
        Assert.Equal((AiState.Glance, AiBrain.GlanceTicks(ContactKind.Alarm)), (far.State, far.Ai.Delay));
        world.Step();
        Assert.Equal("pursuit GoTo", near.Activity);
        for (int i = 0; i < 300; i++) world.Step();
        Assert.Equal((AiState.Job, CharacterAlert.High), (far.State, far.Ai.Alert.Level));
        Assert.True(Vector3.Distance(near.Character.Fighter.Position, world.Player!.Position) < 40);
    }
}
```

In `tests/OniNextgen.Formats.Tests/Simulation/CommandStubTests.cs`, in `Every_command_name_the_data_uses_is_registered`
replace the first two lines of the implemented list
```csharp
                "ai2_allpassive", "ai2_attack", "ai2_doalarm", "ai2_dopath", "ai2_makeignoreplayer", "ai2_passive",
                "ai2_setjobstate", "ai2_setmovementmode", "ai2_spawn", "ai2_takecontrol", "begin_cutscene",
```
with
```csharp
                "ai2_allpassive", "ai2_attack", "ai2_doalarm", "ai2_dopath", "ai2_lookatchar", "ai2_makeignoreplayer",
                "ai2_passive", "ai2_setalert", "ai2_setjobstate", "ai2_setmovementmode", "ai2_spawn", "ai2_takecontrol",
                "ai2_tripalarm", "begin_cutscene",
```
and replace the test `A_stub_takes_any_arguments_warns_once_and_returns_its_default` (its body's script line and its
last two asserts name `ai2_tripalarm`) with these two tests:
```csharp
    [Fact]
    public void A_stub_takes_any_arguments_warns_once_and_returns_its_default()
    {
        var world = LevelWorlds.Box(
            "var int n = 5;\nvar bool lsi = 1;\n" +
            "func void main(void) { n = trigvolume_count(36); lsi = chr_has_lsi(0); ai2_forget konoko 1\nai2_forget(1);\n}");
        world.Start();
        Assert.True(world.Scripts.TryGetGlobal("n", out var n));
        Assert.True(world.Scripts.TryGetGlobal("lsi", out var lsi));
        Assert.Equal((0, 0), (n.Int, lsi.Int));
        Assert.Equal(0, world.Log.Errors);
        Assert.Equal(2, world.Log.StubsUsed["ai2_forget"]);
        Assert.Single(world.Log.Diagnostics, d => d.Message.Contains("'ai2_forget'"));
    }

    [Fact]
    public void Ai2_tripalarm_setalert_lookatchar_are_no_longer_stubs()
    {
        // Task 11 registers them with the data's signatures (dump_docs [L]); level 2's `ai2_tripalarm konoko 1` is then
        // an argument mismatch, as in the original (bsl.md).
        var world = LevelWorlds.Box("func void main(void) { ai2_tripalarm 1\nai2_setalert 0 high\nai2_lookatchar 0 0\n}");
        world.Start();
        Assert.Equal((0, 0), (world.Log.Errors, world.Log.StubsUsed.Count));
        foreach (var (name, signature) in new[]
                 {
                     ("ai2_tripalarm", "alarm_id:int [ai_name:string | script_id:int | ]"),
                     ("ai2_setalert", "[ai_name:string | script_id:int] alert:string"),
                     ("ai2_lookatchar", "[ai_name:string | script_id:int] [ai_name:string | script_id:int]"),
                 })
        {
            var command = world.Commands.Find(name)!;
            Assert.Equal((CommandKind.Implemented, signature), (command.Kind, command.Signature.ToString()));
        }
        world.Scripts.Execute("ai2_tripalarm konoko 1");
        Assert.Equal(1, world.Log.Errors);
    }
```

In `tests/OniNextgen.Formats.Tests/Simulation/ScriptCheckTests.cs`, in
`Stubs_outside_the_allow_list_fail_levels_1_and_2_only_when_strict`, replace every `ai2_tripalarm` by `ai2_forget`
and the script `"func void main(void) { cm_jello 1\nai2_tripalarm 1 konoko\n}"` by
`"func void main(void) { cm_jello 1\nai2_forget konoko\n}"`, so the test reads:
```csharp
    [Fact]
    public void Stubs_outside_the_allow_list_fail_levels_1_and_2_only_when_strict()
    {
        const string script = "func void main(void) { cm_jello 1\nai2_forget konoko\n}";
        var allowed = new HashSet<string> { "cm_jello" };
        var strict = Run(script, 1, allowed: allowed, strict: true).Check;
        Assert.Equal(new[] { "stubs outside the allow-list: ai2_forget" }, strict.Failures);
        Assert.Contains("stubs=ai2_forget,cm_jello", strict.Line);
        Assert.True(Run(script, 1, allowed: allowed).Check.Passed);
        Assert.True(Run(script, 4, allowed: allowed, strict: true).Check.Passed);
        Assert.True(Run(script, 2, allowed: new HashSet<string> { "cm_jello", "ai2_forget" }, strict: true).Check.Passed);
    }
```

In `tests/OniNextgen.Formats.Tests/Simulation/ScriptedBrainTests.cs`, `Ai2_attack_forces_a_target_until_it_dies`:
replace its first comment line with
```csharp
        // The TCTF walker and a friendly Konoko-team "pal" 1000 units away: no fight, until ai2_attack forces one (a
        // forced contact: whatever the team and distance).
```
and replace `        Assert.NotEqual("fight pal", brain.Activity);` with
```csharp
        Assert.Equal("check body", brain.Activity);   // Task 11: a forced contact; a dead one is looked at, then the job
```

In `tests/OniNextgen.Formats.Tests/RealDataTests/AiRealDataTests.cs`, add at the end of the class (before its closing
brace):
```csharp
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_console_6_alerts_its_two_group_4_placements()
    {
        // ai.md §8: console 6's events are the script alarm_trig and ActivateAlarm 4; its user (Konoko) is the cause, and
        // the two placements with alarm mask 16 (group 4) get a strong alarm contact on her and reach high alert.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data));
            var (world, group) = Alarmed(level, 4);
            Assert.Equal(2, group.Count);
            var console = world.Consoles.WithId(6).Single();
            Assert.Equal(new[] { ObjectEventType.Script, ObjectEventType.ActivateAlarm },
                console.Console.Object.Events.Select(e => e.Type));
            world.Scripts.Execute("console_activate 6");
            world.Consoles.Activate(console, world.Player);
            Report(set, 1, 4, group);
            Assert.All(group, a => Assert.Equal((world.Player, ContactKind.Alarm, CharacterAlert.High),
                (a.Brain.Ai.Knowledge.Top?.Character, a.Brain.Ai.Knowledge.Top?.Kind, a.Brain.Ai.Alert.Level)));
            Assert.All(world.Ai.Ais.Except(group), a => Assert.Null(a.Brain.Ai.Knowledge.Top));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_2_tripalarm_1_and_2_alert_the_mask_2_and_4_placements()
    {
        // ai.md §3.1: level 2's `ai2_tripalarm 1 0` and `2 0` trip groups 1 and 2 (masks 2 and 4: one placement each),
        // the player the cause.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 2, Armory.Load(data));
            foreach (int group in new[] { 1, 2 })
            {
                var (world, alarmed) = Alarmed(level, group);
                Assert.Single(alarmed);   // hall_striker_2 (mask 2), backup_thug_2 (mask 4)
                world.Scripts.Execute($"ai2_tripalarm {group} 0");
                Report(set, 2, group, alarmed);
                Assert.All(alarmed, a => Assert.Equal((world.Player, ContactKind.Alarm, CharacterAlert.High),
                    (a.Brain.Ai.Knowledge.Top?.Character, a.Brain.Ai.Knowledge.Top?.Kind, a.Brain.Ai.Alert.Level)));
                Assert.All(world.Ai.Ais.Except(alarmed), a => Assert.Null(a.Brain.Ai.Knowledge.Top));
                Assert.Equal(0, world.Log.Errors);
            }
        }
    }

    /// <summary>The level's every placement spawned on a flat floor without scripts; the AIs whose alarm groups have <paramref name="group"/>.</summary>
    private static (LevelWorld World, List<(ScriptCharacter Character, ScriptedBrain Brain)> Group) Alarmed(LevelData level, int group)
    {
        var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
        var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { Scripts = false });
        world.Start();
        foreach (var p in level.Placements.Where(p => !p.IsPlayer)) world.Characters.Spawn(p.Name, force: true);
        return (world, world.Ai.Ais.Where(a => a.Character.Placement!.InAlarmGroup(group)).ToList());
    }

    private void Report(string set, int level, int group, IEnumerable<(ScriptCharacter Character, ScriptedBrain Brain)> ais) =>
        output.WriteLine($"{set} level {level} group {group}: " +
                         string.Join(", ", ais.Select(a => $"{a.Character.Name} {a.Brain.Ai.Alert.Level} {a.Brain.State}")));
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~AiCommandTests|FullyQualifiedName~AlarmTests|FullyQualifiedName~CommandStubTests"`
Expected: FAIL: the build stops with `'AiBrain' does not contain a definition for 'Force'`, `'Forced'`, `'SetAlert'`,
`'LookAt'` and `'AiSystem' does not contain a definition for 'AlertNames'`.

- [ ] **Step 3: The brain's hooks**

In `src/OniNextgen.Simulation/Ai/AiKnowledge.cs`, insert before `    /// <summary>The character left the world: its contact is dropped.</summary>`:
```csharp
    /// <summary>Sets <paramref name="contact"/>'s priority, up or down (a forced target that is no longer one).</summary>
    public void Prioritize(AiContact contact, ContactPriority priority)
    {
        contact.Priority = priority;
        Sort();
    }

```

In `src/OniNextgen.Simulation/Ai/AiBrain.cs`:

1. In the class summary, after the line `/// through <see cref="Speak"/>.</para>` add:
```csharp
/// <para>Script hooks (Task 11): <see cref="Force"/> (<c>ai2_attack</c>) posts a definite contact of the forced priority
/// and fights the target at once, whatever the state, lock-in or team, without a startle [L]; the target stays the most
/// important contact while it lives, is perceived whatever its team, and is pursued whatever the distance; once it
/// dies, leaves or is forgotten (or a second order names another), its contact becomes an ordinary one and the AI
/// carries on by its knowledge [L]. A non-combatant only takes note [L]. <see cref="SetAlert"/>
/// (<c>ai2_setalert</c>) sets the alert level up or down, without a contact and so without a startle [L].
/// <see cref="Alarm"/> (a tripped alarm group) posts a strong alarm contact on the cause, handled like any other new
/// knowledge (alert high, then a pursuit by the usual rules), and makes the CHAR alarm script due once per life [L].
/// <see cref="LookAt"/> (<c>ai2_lookatchar</c>) turns it to a character while it stands on its job; leaving the job
/// ends it.</para>
```
2. Add `, _alarmed` to the end of the private `bool` field list (after `_checkedBody`).
3. After the `CombatScriptDue` property add:
```csharp

    /// <summary>It received its first alarm contact of this life: the CHAR alarm script is due (the AI system runs it, then clears this).</summary>
    public bool AlarmScriptDue { get; set; }

    /// <summary><c>ai2_attack</c>: the target a script ordered it to fight, while that one lives (null: none).</summary>
    public Fighter? Forced { get; private set; }

    /// <summary><c>ai2_lookatchar</c>: the character it turns to while it stands on its job (null: none; leaving the job ends it).</summary>
    public Fighter? LookAt { get; set; }
```
4. In `Tick`, after `        Knowledge.Step(Clock);` add:
```csharp
        if (Forced is { } forced && (!forced.Alive || Knowledge.Find(forced) is not { Strength: > ContactStrength.Forgotten })) Unforce();
```
5. After the method `Hurt` add:
```csharp

    /// <summary>
    /// <c>ai2_attack</c> [L]: a definite contact of the forced priority on <paramref name="target"/> (a previous forced
    /// target becomes an ordinary contact) and combat with it at once, without a startle, whatever its state, lock-in
    /// or team; a non-combatant only takes note. A passive AI fights once released.
    /// </summary>
    public void Force(Fighter target)
    {
        if (Forced is not null && Forced != target) Unforce();
        var contact = Knowledge.Post(ContactKind.Forced, ContactStrength.Definite, target.Position, target, ContactPriority.Forced, Clock);
        if (Profile.NonCombatant) return;
        Forced = target;
        Rise(contact, CharacterAlert.Combat);
        EnterCombat(contact);
    }

    /// <summary><c>ai2_setalert</c> [L]: the alert becomes <paramref name="level"/>, up or down (even below the minimum); no contact, no startle.</summary>
    public void SetAlert(CharacterAlert level) => Alert.Set(level, Clock);

    /// <summary>A tripped alarm group [L]: a strong alarm contact on <paramref name="cause"/>, new knowledge as any other; the alarm script once per life.</summary>
    public void Alarm(Fighter cause)
    {
        Before(cause);
        var contact = Knowledge.Post(ContactKind.Alarm, ContactStrength.Strong, cause.Position, cause, ContactPriority.Hostile, Clock);
        if (!_alarmed)
        {
            _alarmed = true;
            AlarmScriptDue = true;
        }
        Notify(contact);
    }
```
6. In `Think`, after `        if (arrived && State == AiState.Pursuit && Mode == CharacterPursuit.GoTo) Arrive();` add
```csharp
        if (State != AiState.Job || LookAt is { Alive: false }) LookAt = null;
```
and make the decision switch's first arm
```csharp
            AiState.Job when LookAt is { } look => new AiDecision(AiState.Job, null, false, Toward(look.Position), null, null, "look at"),
```
(before the existing `AiState.Job => …` arm).
7. In `Forget`, after `        bool focused = Focus?.Character == character || CombatTarget == character;` add
```csharp
        if (Forced == character) Forced = null;
        if (LookAt == character) LookAt = null;
```
8. In `Reset`, replace `        _saidAlert = _fought = CombatScriptDue = false;` with
```csharp
        _saidAlert = _fought = CombatScriptDue = _alarmed = AlarmScriptDue = false;
        Forced = LookAt = null;
```
9. In `Hash`, replace `        hasher.Add((_saidAlert ? 1 : 0) | (_fought ? 2 : 0) | (_checkedBody ? 4 : 0) | (CombatScriptDue ? 8 : 0));` with
```csharp
        hasher.Add((_saidAlert ? 1 : 0) | (_fought ? 2 : 0) | (_checkedBody ? 4 : 0) | (CombatScriptDue ? 8 : 0) | (_alarmed ? 16 : 0)
                   | (AlarmScriptDue ? 32 : 0));
        hasher.Add(Forced?.Id ?? -1);
        hasher.Add(LookAt?.Id ?? -1);
```
10. In `NotifyCasual`, replace the block from `            bool rose = Alert.Raise(to, Clock);` through the closing
brace of `if (rose && !_saidAlert) { … }` (14 lines) with the single line
```csharp
            Rise(contact, to);
```
and insert before `    /// <summary>R-Investigate: new knowledge while glancing or pursuing [L].</summary>`:
```csharp
    /// <summary>R-Alert, R-Startle, R-Callouts [L]: the alert rises to <paramref name="to"/> because of <paramref name="contact"/>.</summary>
    private void Rise(AiContact contact, CharacterAlert to)
    {
        bool rose = Alert.Raise(to, Clock);
        bool startled = rose && Alert.Level >= CharacterAlert.High && Startle(contact);
        if (!rose || _saidAlert) return;
        // R-Callouts [L]: the startle line at once when startled or fully alerted, else the alert line soon.
        if (startled || Alert.Level == CharacterAlert.Combat)
        {
            Say(AiVocalisation.Startle);
            _saidAlert = true;
            _alertLineAt = -1;
        }
        else if (_alertLineAt < 0) _alertLineAt = Clock + Random.Next(AlertLineMin, AlertLineMax);
    }

    /// <summary>The forced target died, left, was forgotten or replaced: its contact becomes an ordinary one.</summary>
    private void Unforce()
    {
        if (Forced is { } old && Knowledge.Find(old) is { } contact)
            Knowledge.Prioritize(contact, contact.HurtUs ? ContactPriority.HostileThreat : ContactPriority.Hostile);
        Forced = null;
    }

```
11. In `LostContact`, replace `        if (Best(ContactStrength.Definite, target) is { } next)` with
```csharp
        if (target.Priority != ContactPriority.Forced && Best(ContactStrength.Definite, target) is { } next)
```
12. In `DesirePursuit`, insert as its first statement
```csharp
        if (Focus is { Priority: ContactPriority.Forced }) return true;   // the script's order stands
```
13. Insert before `    private static float Wrap(float a)`:
```csharp
    /// <summary>The horizontal direction (x, z) from where it stands to <paramref name="at"/> (null when there).</summary>
    private Vector2? Toward(Vector3 at)
    {
        var d = new Vector2(at.X - Here.X, at.Z - Here.Z);
        return d.LengthSquared() > 1e-6f ? Vector2.Normalize(d) : null;
    }

```

- [ ] **Step 4: The commands, alarms and perception**

In `src/OniNextgen.Simulation/Ai/AiSystem.cs`:

1. In the class summary replace the last two lines
```csharp
/// script when one first fights in a life) are queued and run in the Scripts phase, after the scheduler, in order
/// (<see cref="LevelWorld.RunEvent"/>; ai.md §1.1).
```
with
```csharp
/// script when one first fights in a life, the alarm script when one first receives an alarm contact) are queued and
/// run in the Scripts phase, after the scheduler, in order (<see cref="LevelWorld.RunEvent"/>; ai.md §1.1).
/// <para>The script hooks (Task 11; ai.md §3.1): <c>ai2_attack</c> (registered by <see cref="ScriptedBrains"/>) forces a
/// target (<see cref="AiBrain.Force"/>); <c>ai2_setalert</c> sets an AI's alert by name (<see cref="AlertNames"/>);
/// <c>ai2_lookatchar</c> turns it to a character while it stands on its job; <c>ai2_tripalarm</c> and a console's
/// ActivateAlarm event trip an alarm group (<see cref="TripAlarm"/>, R-Alarm); the BSL variable <c>ai2_ignore_player</c>
/// hides the player from every AI [L]. A frozen AI (<see cref="Frozen"/>: passive, or every AI passive, or a cutscene's
/// passivity) perceives nothing and ignores alarms (ruling "Passivity").</para>
```
2. After the `StopIgnoringCount`/`StopIgnoringTime` constant add:
```csharp

    /// <summary>The BSL variable that makes every AI ignore the player [L] (an engine flag, <see cref="BasicCommands.Flags"/>).</summary>
    public const string IgnorePlayerVariable = "ai2_ignore_player";

    /// <summary>The <c>ai2_setalert</c> names, in <see cref="CharacterAlert"/> order [L].</summary>
    public static readonly IReadOnlyList<string> AlertNames = new[] { "lull", "low", "medium", "high", "combat" };
```
3. At the end of the constructor (after the `Revived` handler) add:
```csharp
        // R-Alarm: a console's ActivateAlarm N trips group N, caused by the console's user (an AI: its enemy).
        world.OnObjectEvent(ObjectEventType.ActivateAlarm, (e, user) => TripAlarm(e.TargetId, CauseOf(user)));
```
4. Replace the empty `Register` with:
```csharp
    public void Register(CommandRegistry commands)
    {
        const string Who = "[ai_name:string | script_id:int]";
        commands.Register("ai2_setalert", $"{Who} alert:string", c => With(c, brain =>
        {
            int level = AlertNames.ToList().IndexOf(c.Str(1));
            if (level < 0) c.Error($"could not find alert status '{c.Str(1)}'");
            else brain.Ai.SetAlert((CharacterAlert)level);
        }));
        commands.Register("ai2_lookatchar", $"{Who} {Who}", c => With(c, brain =>
        {
            if (_world.Characters.Find(c.Arg(1)) is { } target) brain.Ai.LookAt = target.Fighter;
            else c.Missing("character", c.Str(1));
        }));
        commands.Register("ai2_tripalarm", "alarm_id:int [ai_name:string | script_id:int | ]", c =>
        {
            // [L]: the cause is the named AI; nobody, the player or an unknown name: the player.
            var cause = c.Has(1) && _world.Characters.Find(c.Arg(1)) is { Brain: ScriptedBrain } named ? named.Fighter : null;
            TripAlarm(c.Int(0), cause);
            return CommandResult.Done();
        });
    }

    /// <summary>The AI is frozen (ruling "Passivity"): passive itself, every AI passive, or a cutscene's passivity.</summary>
    public bool Frozen(ScriptedBrain brain) => brain.Passive || _world.AiPassive;

    /// <summary>
    /// R-Alarm [L]: every living AI that is not frozen, has <paramref name="group"/> (0–31) in its alarm groups and
    /// perceives the cause gets a strong alarm contact on it (<see cref="AiBrain.Alarm"/>); its alarm script is queued
    /// the first time. <paramref name="cause"/> null: the player.
    /// </summary>
    public void TripAlarm(int group, Fighter? cause)
    {
        cause ??= _world.Player;
        if (cause is null || group is < 0 or >= 32) return;
        foreach (var (character, brain) in Ais.ToList())
        {
            var self = character.Fighter;
            if (!self.Alive || Frozen(brain) || (brain.Ai.Profile.AlarmGroups & (1u << group)) == 0 || !Perceives(brain, self, cause)) continue;
            brain.Ai.Alarm(cause);
            if (!brain.Ai.AlarmScriptDue) continue;
            brain.Ai.AlarmScriptDue = false;
            QueueScript(character, _world.ScriptsOf(self).Alarm, "alarm");
        }
    }
```
5. In `Step`, replace
```csharp
            foreach (var (c, function, origin) in _scripts.ToList()) _world.RunEvent(function, c.Fighter, origin);
            _scripts.Clear();
```
with
```csharp
            var due = _scripts.ToList();
            _scripts.Clear();   // a script these start may queue more (an alarm it trips): they run next tick
            foreach (var (c, function, origin) in due) _world.RunEvent(function, c.Fighter, origin);
```
6. Replace `Perceives` (its summary line and the three-line expression) with:
```csharp
    /// <summary>
    /// Whether <paramref name="self"/> perceives <paramref name="other"/> (ruling "What an AI perceives"): its forced
    /// target always; else a character hostile either way, the player unless it ignores her or every AI does
    /// (<see cref="IgnorePlayerVariable"/>).
    /// </summary>
    public bool Perceives(ScriptedBrain brain, Fighter self, Fighter other) =>
        other != self && other.Alive
        && (other == brain.Ai.Forced
            || (Teams.Hostile(self.Team, other.Team) || Teams.Hostile(other.Team, self.Team))
            && !(other == _world.Player && (brain.IgnorePlayer || _world.Variables[IgnorePlayerVariable].AsBool)));

    /// <summary>The cause of an alarm a console's user trips: the player for her (or nobody); for an AI its most important living hostile contact, else the player.</summary>
    private Fighter? CauseOf(Fighter? user)
    {
        if (user is null || _world.Characters.All.FirstOrDefault(c => c.Fighter == user)?.Brain is not ScriptedBrain brain) return user;
        return brain.Ai.Knowledge.Contacts.FirstOrDefault(c => c.Character is { Alive: true } && c.Priority >= ContactPriority.Hostile
                                                               && c.Strength > ContactStrength.Forgotten)?.Character;
    }

    /// <summary>The command's AI (argument 0) with its scripted brain; a missing one is reported, the player and others without one are left alone.</summary>
    private CommandResult With(CommandContext call, Action<ScriptedBrain> action)
    {
        if (_world.Characters.Find(call.Arg(0)) is not { } c) call.Missing("character", call.Str(0));
        else if (c.Brain is ScriptedBrain brain) action(brain);
        return CommandResult.Done();
    }
```

In `src/OniNextgen.Simulation/Level/ScriptedBrain.cs`:

1. In the `ScriptedBrain` summary replace the six lines from
`/// animations) and turns away; the AI's callouts are said through <see cref="SoundState.Callout"/>. <c>ai2_attack</c>`
through `/// it gives up. Path finding is milestone 5b-2.` with
```csharp
/// animations) and turns away; the AI's callouts are said through <see cref="SoundState.Callout"/>. <c>ai2_attack</c>
/// is the AI's forced target (<see cref="AiBrain.Force"/>): it fights it even on an IgnorePlayer point. Knocked down,
/// it gets up the sparring brain's way. A revived character starts its job again. R-Alarm (5a stand-in):
/// <c>ai2_doalarm</c>, or the AI's FindAlarm, sends it running straight to a console's marker (an errand like
/// <c>ai2_dopath</c>); on arrival it uses the console (<see cref="Consoles.Use"/>) and goes back to its job; after
/// <see cref="AlarmGiveUpTicks"/> ticks it gives up. Path finding is milestone 5b-2.
```
2. Replace the `ForcedTarget` and `Fighting` properties (with their summaries) with:
```csharp
    /// <summary><c>ai2_attack</c>: the AI's living forced target (<see cref="AiBrain.Forced"/>), or null.</summary>
    public Fighter? ForcedTarget => Ai.Forced is { Alive: true } forced ? forced : null;

    /// <summary>Whether it fights (the AI is in combat).</summary>
    public bool Fighting => Ai.State == AiState.Combat;
```
3. In `DoPath`, after `        Alarm = null;` add `        Ai.LookAt = null;`.
4. In `Think`, delete the line `            ForcedTarget = null;` (in the `_restart` block) and the line
`        if (ForcedTarget is { Alive: false }) ForcedTarget = null;`, and replace `        var target = ForcedTarget ?? decision.Fight;`
with `        var target = decision.Fight;`.
5. In the `ScriptedBrains` summary replace the lines
```csharp
/// <c>chr_neutral</c>, <c>chr_freeze</c>), <c>ai2_allpassive</c> and <c>ai2_attack</c>. Commands on a character without
/// a scripted brain (the player) do nothing, as most <c>ai2_*</c> commands ignore her [L]. A revived character's brain
/// restarts its job; every skipped path point is logged as <c>unstick &lt;character&gt; &lt;path&gt; #&lt;point&gt;</c>
/// (the ruling "Routes": 5b's first path-finding test set).
```
with
```csharp
/// <c>chr_neutral</c>, <c>chr_freeze</c>), <c>ai2_allpassive</c> and <c>ai2_attack</c> (<see cref="AiBrain.Force"/>).
/// Commands on a character without a scripted brain (the player) do nothing, as most <c>ai2_*</c> commands ignore her
/// [L]. A revived character's brain restarts its job; every skipped path point is logged as
/// <c>unstick &lt;character&gt; &lt;path&gt; #&lt;point&gt;</c> (the ruling "Routes": 5b's first path-finding test set).
```
6. In the `ScriptedBrains` constructor delete the `Removed` handler (the comment `// Review Focus 4: a character that
leaves the world is nobody's forced target any more.` and the five lines after it): `AiSystem`'s `Removed` handler
calls `AiBrain.Forget`, which clears the forced target.
7. In the `ai2_attack` handler replace `brain.ForcedTarget = target.Fighter;` with `brain.Ai.Force(target.Fighter);`.

- [ ] **Step 5: Record the hooks in the docs**

In `docs/formats/ai.md` §3.1, set the table's "Ours today" cells: `ai2_attack` → `done (5b-1: \`AiBrain.Force\`)`;
`ai2_tripalarm` → `done (5b-1: \`AiSystem.TripAlarm\`)`; `ai2_setalert` → `done (5b-1)`; `ai2_lookatchar` →
`done (5b-1: the body turns while on its job)`; the `ai2_ignore_player` / `ai2_boss_battle` row → `ignore read each
perception (5b-1); boss flag kept, unread`. After the paragraph ending ``ai2_lookatme`, `ai2_neutralbehavior` are used
only in later levels.`` add:
```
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
```
In §6, replace `forced target (\`ai2_attack\`, 5a),` with `forced target (\`ai2_attack\`: the AI's),` and the line
`  attack, takecontrol, active/inactive. Stubs: tripalarm, setalert, movetoflag, lookatchar and the rest.` with
`  attack, takecontrol, active/inactive, tripalarm, setalert, lookatchar (5b-1). Stubs: movetoflag and the rest.`

In `docs/formats/scripted-characters.md`: the command table's `ai2_attack` row ends `| yes (5b-1, ai.md §3.1) |`
(was `| stand-in |`), the `ai2_tripalarm` row ends `| yes (5b-1, ai.md §3.1) |` (was `| 5b (no-op) |`); in the R-Path
note replace `` `ai2_attack c t` still forces t as its target until t dies (Task 11 makes it a forced contact).`` with
`` `ai2_attack c t` gives c a forced definite contact on t (ai.md §3.1): it fights t at once until t dies or leaves.``,
and in the R-Alarm note replace `` after 1,200 ticks. `ai2_tripalarm` is a no-op with a warning (5b).`` with
`` after 1,200 ticks. `ai2_tripalarm` and a console's ActivateAlarm event alert the group (5b-1, ai.md §3.1).``

- [ ] **Step 6: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~AiCommandTests|FullyQualifiedName~AlarmTests|FullyQualifiedName~CommandStubTests|FullyQualifiedName~ScriptedBrainTests|FullyQualifiedName~ScriptCheckTests|FullyQualifiedName~ScriptedReferenceTests"`
Expected: PASS: 41 passed (6 `AiCommandTests`, 6 `AlarmTests`, 9 `CommandStubTests`, 12 `ScriptedBrainTests`, 7 `ScriptCheckTests`, 1 `ScriptedReferenceTests`).

Run: `dotnet test --filter "FullyQualifiedName~AiRealDataTests" --logger "console;verbosity=detailed"`
Expected: PASS: 6 passed; among the lines, both sets alike:
```
 ae level 1 group 4: Alarm_Bay4_Striker_1 High Pursuit, Alarm_Bay4_Striker_2 High Pursuit
 ae level 2 group 1: hall_striker_2 High Pursuit
 ae level 2 group 2: backup_thug_2 High Pursuit
```

- [ ] **Step 7: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 1355 passed and 211 skipped without the data; 1566 passed and none skipped with it; the game builds with 0
errors and 0 warnings.

- [ ] **Step 8: The checks**

Run, one after the other: `PLAYTHROUGH_HEADLESS=1 bash scripts/playthrough-check.sh`, `WALK_HEADLESS=1 bash scripts/walk-check.sh`,
`DUEL_HEADLESS=1 bash scripts/duel-check.sh`, `RANGE_HEADLESS=1 bash scripts/range-check.sh`, `SCRIPT_HEADLESS=1 bash scripts/script-check.sh`.
Expected: all exit 0: the playthrough prints exactly Task 10's lines (both sets `stages 16/16 level 2 opening reached
at tick 38801 errors=0 stubs=cm_jello`, the same four skips and three unsticks: no cheat needed); walk 30 `ok` lines,
duel 12 and range 22 lines as before; script-check every level `errors=0` with only the allow-listed stubs (levels 1
and 2 `stubs=-`; the lines are Task 10's but for the hashes of levels 2–4 and AE level 14's stubs, now
`ai2_makeaware,obj_shade`). If a playthrough leg fails on your machine, apply the ruling "The playthrough stays
green"'s fallbacks in order, each commented in `scripts/playthroughs/level1.txt`, and record them in the rulings as
"Measured in Task 11".

- [ ] **Step 9: Commit**

```bash
git add src/OniNextgen.Simulation/Ai/AiBrain.cs \
  src/OniNextgen.Simulation/Ai/AiKnowledge.cs \
  src/OniNextgen.Simulation/Ai/AiSystem.cs \
  src/OniNextgen.Simulation/Level/ScriptedBrain.cs \
  docs/formats/ai.md \
  docs/formats/scripted-characters.md \
  tests/OniNextgen.Formats.Tests/Simulation/AiCommandTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/AlarmTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/CommandStubTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/ScriptCheckTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/ScriptedBrainTests.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/AiRealDataTests.cs
git commit -m "AI script hooks: forced targets, setalert, lookatchar, alarms" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

### Task 12: The awareness indicator and the AI debug overlay

The "?"/"!" marks (ruling "The awareness indicator", the user's decision: "?" while an enemy AI is suspicious —
glancing or investigating —, "!" while it is alerted — fighting or panicking —, nothing while it is unaware; hostile
AIs only; hidden during any cutscene, letterboxed or not, as the enemy bars, when occluded or off screen, and over the
dead; setting `AwarenessIndicator`, on by default), the AI debug overlay (ruling "The AI debug overlay": F11,
`--ai-debug`), and the AI line in the L labels.

Measured and decided while building this task:
- **The cross-fade needs two glyphs at once**: `AwarenessMarks` gains `Outgoing(key, tick)` (the old glyph while it
  fades out) beside `Mark(key, tick)` (the new one fading in); both start from the alpha they had, so a guard that
  flips between suspicious and unaware never pops. The marks are fed every frame, also during cutscenes (where
  `shown` is false, so they fade out and come back afterwards for the AIs still aware), and drawn only when the HUD's
  marks are (`HudVisibility.Marks`: no cutscene, skip or modal screen). `Awareness.Of(world, fighter)` (added, in the
  same file) is the sample: the AI's `ScriptedBrain.Awareness` and `shown` = alive, hostile to the player
  (`Teams.Hostile(fighter.Team, player.Team)`, as the enemy bars), not the player, and
  `HudVisibility.TrackEngagement` (no cutscene, no skip).
- **Placement and look**: the glyph sits above the enemy bar's place (the head bone + 0.25 m, lifted by the bar's
  height + 8 px at 1080p), in the HUD's bold UI font at 16 pt × (height / 480 × 0.75) (≈ 27 px at 1080p) in the
  marker colour with a dark drop shadow; the bars' off-screen and occlusion tests are factored out
  (`HudMarks.OnScreen`, `HudMarks.Occluded`) and shared.
- **The debug overlay's AI line goes under the feet** (the L labels sit above the head; both at once overlapped):
  `alert · state · top contact strength · clock` (`AiDebugOverlay.Line` = `CharacterLabel.Ai(ai) + " · " + clock`).
  The cones are drawn flat in the view axis's horizontal plane out to the reach `AiVision.CentralLimit` /
  `PeripheralLimit` gives at each angle (capped at the central distance), central green, peripheral blue; the noise
  rings are `AiNoiseChannel.Recent`'s radii at 1 unit above the noise, coloured by type (unimportant grey,
  interesting cyan, danger yellow, melee orange, gunshot red), fading over their 60 ticks. All lines draw through
  walls (no depth test); the mesh is rebuilt once per world tick.
- **The L label's AI line is shown only for living AIs** (`ai: low · job · -`); the four existing label tests gain it.
- **Measured (windowed, AE, `--ai-debug`):** level 1 from save point 2, Konoko teleported behind the office thug
  `A_t48` (flag 7026) and a danger noise of radius 150 at tick 40 (`ai2_debug_makesound danger 150`): a "?" over the
  thug at ticks 48 and 60 (he turns and walks to her), a "!" at 80 and 120 (he sees and fights her); with
  `awareness_indicator=false` in `settings.cfg` no mark; with `begin_cutscene` at tick 70 no mark; with `--ai-debug`
  his cones, the noise rings and `combat · combat · definite · 79` under him. Level 1 from save point 5,
  `--script-check=10 --settle=300`, with and without `--ai-debug`: 120 FPS (the display's rate), the same state hash.

**Files:**
- Create: `src/OniNextgen.Simulation/Presentation/AwarenessMarks.cs`, `game/src/AiDebugOverlay.cs`
- Modify: `game/src/HudMarks.cs` (`UpdateAwareness`, `DrawAwareness`, the shared screen tests), `game/src/HudLayer.cs` (feeds and draws the marks, honours the setting), `game/src/Settings.cs` (`AwarenessIndicator`, default true, `[hud] awareness_indicator`), `game/src/Main.cs` (F11, `--ai-debug`), `game/src/PlayMode.cs` (owns the overlay), `game/src/ViewerArgs.cs` (`AiDebug`), `game/src/DebugOverlay.cs` (help line), `src/OniNextgen.Simulation/Level/CharacterLabel.cs` (AI line), `README.md` (setting, F11, flag)
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/AwarenessMarksTests.cs`
- Test (modify): `tests/OniNextgen.Formats.Tests/Simulation/CharacterLabelTests.cs`, `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs`

**Interfaces:**
- Consumes: Task 9 `ScriptedBrain.Awareness`, `AiBrain` (`Alert`, `State`, `Knowledge.Top`, `Clock`), `AiVision` (`Eye`, `Axis`, `CentralLimit`, `PeripheralLimit`), `OnccVision`, `FighterSetup.Ai`; Task 5 `AiNoiseChannel.Recent`, `AiNoiseChannel.RecentTicks`; Task 11 `AiSystem.AlertNames`, `AiBrain.Force` (tests); `HudMarks` (`HeadOf`, `BarAbove`, `BarHeight`, `MarkerColour`), `HudFrame`, `HudLayer`, `HudVisibility` (`Marks`, `TrackEngagement`), `EngagementTracker` (pattern), `Teams.Hostile`, `Cutscene`, `CharacterLabel.Text`, `CharacterLabels.Height` (pattern), `UiFonts`, `ViewerArgs`, `Settings` (ConfigFile load/save).
- Produces:
  - Namespace `OniNextgen.Simulation.Presentation`: `enum AwarenessGlyph { None, Question, Exclamation }`; `readonly record struct AwarenessMark(AwarenessGlyph Glyph, float Alpha)`; `sealed class AwarenessMarks<TKey> where TKey : notnull` with `const int FadeTicks = 12`, `static AwarenessGlyph GlyphOf(AiAwareness awareness)`, `void Observe(int tick, TKey key, AiAwareness awareness, bool shown)`, `void Retain(IReadOnlyList<TKey> present)`, `void Clear()`, `AwarenessMark? Mark(TKey key, int tick)` (the glyph fading in or shown), `AwarenessMark? Outgoing(TKey key, int tick)` (the previous glyph while it fades out; added in Task 12); `static class Awareness` with `static (AiAwareness Awareness, bool Shown) Of(LevelWorld world, Fighter fighter)` (added in Task 12).
  - Game: `Settings.AwarenessIndicator` (`bool`, default true; `[hud] awareness_indicator`); `HudMarks.UpdateAwareness(LevelWorld world)`, `HudMarks.DrawAwareness(CanvasItem c, HudFrame f)`, `HudMarks.AwarenessSize = 16`; `ViewerArgs.AiDebug` (`--ai-debug`, not a batch flag); `sealed partial class AiDebugOverlay : Node3D` with `void Sync(LevelWorld? world, float alpha)` and `static string Line(AiBrain ai)`; `PlayMode.AiDebugVisible` (F11 in Play toggles it).
  - `CharacterLabel.Text` adds `ai: <alert> · <state> · <top contact strength>` for living scripted AIs; `static string CharacterLabel.Ai(AiBrain ai)` (`high · pursuit · strong`, `-` without a contact).

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/AwarenessMarksTests.cs`:
```csharp
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using OniNextgen.Simulation.Presentation;
using G = OniNextgen.Simulation.Presentation.AwarenessGlyph;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The awareness indicator's model (the user's decision; ruling "The awareness indicator"): glyphs and their fades.</summary>
public class AwarenessMarksTests
{
    private const int Fade = AwarenessMarks<string>.FadeTicks;

    [Fact]
    public void Unaware_shows_nothing()
    {
        var marks = new AwarenessMarks<string>();
        for (int t = 0; t < 30; t++) marks.Observe(t, "guard", AiAwareness.Unaware, shown: true);
        Assert.Null(marks.Mark("guard", 30));
        Assert.Null(marks.Outgoing("guard", 30));
        Assert.Null(marks.Mark("nobody", 30));
    }

    [Fact]
    public void Suspicious_fades_a_question_mark_in_over_12_ticks()
    {
        var marks = new AwarenessMarks<string>();
        marks.Observe(100, "guard", AiAwareness.Unaware, true);
        marks.Observe(101, "guard", AiAwareness.Suspicious, true);
        Assert.Null(marks.Mark("guard", 101));   // alpha 0 on the tick it starts
        Assert.Equal(new AwarenessMark(G.Question, 0.5f), marks.Mark("guard", 101 + Fade / 2));
        Assert.Equal(new AwarenessMark(G.Question, 1f), marks.Mark("guard", 101 + Fade));
        marks.Observe(200, "guard", AiAwareness.Suspicious, true);   // unchanged: stays
        Assert.Equal(new AwarenessMark(G.Question, 1f), marks.Mark("guard", 200));
    }

    [Fact]
    public void Alerted_cross_fades_to_an_exclamation_mark()
    {
        var marks = new AwarenessMarks<string>();
        marks.Observe(0, "guard", AiAwareness.Suspicious, true);
        marks.Observe(50, "guard", AiAwareness.Alerted, true);
        Assert.Equal(new AwarenessMark(G.Exclamation, 0.25f), marks.Mark("guard", 53));
        Assert.Equal(new AwarenessMark(G.Question, 0.75f), marks.Outgoing("guard", 53));
        Assert.Equal(new AwarenessMark(G.Exclamation, 1f), marks.Mark("guard", 50 + Fade));
        Assert.Null(marks.Outgoing("guard", 50 + Fade));

        // Straight from unaware to alerted (a sight): "!" fades in, nothing fades out.
        marks.Observe(0, "other", AiAwareness.Alerted, true);
        Assert.Equal(new AwarenessMark(G.Exclamation, 0.5f), marks.Mark("other", Fade / 2));
        Assert.Null(marks.Outgoing("other", Fade / 2));
    }

    [Fact]
    public void Returning_to_the_job_fades_the_mark_out()
    {
        var marks = new AwarenessMarks<string>();
        marks.Observe(0, "guard", AiAwareness.Suspicious, true);
        marks.Observe(6, "guard", AiAwareness.Unaware, true);   // half faded in, then back to its job
        Assert.Null(marks.Mark("guard", 6));
        Assert.Equal(new AwarenessMark(G.Question, 0.5f), marks.Outgoing("guard", 6));
        Assert.Equal(new AwarenessMark(G.Question, 0.25f), marks.Outgoing("guard", 9));
        Assert.Null(marks.Outgoing("guard", 12));
        marks.Observe(9, "guard", AiAwareness.Suspicious, true);   // suspicious again while fading: from where it was
        Assert.Equal(new AwarenessMark(G.Question, 0.25f), marks.Mark("guard", 9));
        Assert.Null(marks.Outgoing("guard", 9));
    }

    [Fact]
    public void Awareness_marks_are_hidden_in_cutscenes_for_the_dead_and_for_friends()
    {
        // Review Focus 5: a Syndicate guard and a TCTF cop that both fight Konoko's enemies; the guard is alerted.
        var guard = SpawnTests.Placement(2, "guard") with { Scripts = CharacterScripts.None };
        var cop = SpawnTests.Placement(3, "cop", x: 300, team: CharacterTeam.TCTF) with { Scripts = CharacterScripts.None };
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void)\n{\nai2_spawn guard\nai2_spawn cop\n}" },
            placements: new[] { LevelWorlds.Player(), guard, cop }));
        world.Start();
        world.Scripts.Execute("chr_invincible 0 1");
        var g = world.Characters.Find(BslValue.Of("guard"))!;
        var c = world.Characters.Find(BslValue.Of("cop"))!;
        ((ScriptedBrain)g.Brain).Ai.Force(world.Player!);
        ((ScriptedBrain)c.Brain).Ai.Force(g.Fighter);
        Assert.Equal((AiAwareness.Alerted, true), Awareness.Of(world, g.Fighter));
        Assert.Equal((AiAwareness.Alerted, false), Awareness.Of(world, c.Fighter));   // a friend: never
        Assert.False(Awareness.Of(world, world.Player!).Shown);

        var marks = new AwarenessMarks<Fighter>();
        void Observe()
        {
            foreach (var f in world.Combat.Fighters)
            {
                var (awareness, shown) = Awareness.Of(world, f);
                marks.Observe(world.Tick, f, awareness, shown);
            }
        }

        Observe();
        world.Step();
        for (int i = 0; i < Fade; i++, world.Step()) Observe();
        Assert.Equal(G.Exclamation, marks.Mark(g.Fighter, world.Tick)?.Glyph);
        Assert.Null(marks.Mark(c.Fighter, world.Tick));

        world.Scripts.Execute("begin_cutscene");   // any cutscene, letterboxed or not: the mark fades out
        Assert.False(Awareness.Of(world, g.Fighter).Shown);
        for (int i = 0; i < Fade; i++, world.Step()) Observe();
        Assert.Null(marks.Mark(g.Fighter, world.Tick));
        Assert.Null(marks.Outgoing(g.Fighter, world.Tick));
        world.Scripts.Execute("end_cutscene");   // still alerted: it returns
        for (int i = 0; i < Fade; i++, world.Step()) Observe();
        Assert.Equal(new AwarenessMark(G.Exclamation, 1f), marks.Mark(g.Fighter, world.Tick));

        world.Scripts.Execute("chr_set_health guard 0");
        Assert.False(Awareness.Of(world, g.Fighter).Shown);
        for (int i = 0; i < Fade; i++, world.Step()) Observe();
        Assert.Null(marks.Mark(g.Fighter, world.Tick));
    }

    [Fact]
    public void Departed_characters_are_dropped()
    {
        var marks = new AwarenessMarks<string>();
        marks.Observe(0, "a", AiAwareness.Alerted, true);
        marks.Observe(0, "b", AiAwareness.Suspicious, true);
        marks.Retain(new[] { "b" });
        Assert.Null(marks.Mark("a", Fade));
        Assert.NotNull(marks.Mark("b", Fade));
        marks.Clear();
        Assert.Null(marks.Mark("b", Fade));
    }
}
```

In `tests/OniNextgen.Formats.Tests/Simulation/CharacterLabelTests.cs`, the four expected walker labels gain the AI line:
`"walker · TCTF\npath walk #0"` → `"walker · TCTF\npath walk #0\nai: low · job · -"`;
`"walker · TCTF\nfilm walk 10/120"` → `"walker · TCTF\nfilm walk 10/120\nai: low · job · -"`;
`"walker · Syndicate\nfight konoko"` → `"walker · Syndicate\nfight konoko\nai: combat · combat · definite"`;
`"walker · TCTF\nidle\nwaits: watch (chr_wait_health walker)"` →
`"walker · TCTF\nidle\nai: low · job · -\nwaits: watch (chr_wait_health walker)"` (the dead walker's
`"walker · Syndicate · dead\ndead"` and the player's labels are unchanged). Insert before
`    [Fact]\n    public void A_task_stalled_on_the_character_is_listed_…`:
```csharp
    [Fact]
    public void Ai_line_shows_alert_state_and_top_contact()
    {
        // 5b-1: a scripted AI's alert, state and top contact strength; the debug overlay adds its clock.
        var (world, walker, _) = World(Flags, Array.Empty<PatrolPath>(), team: CharacterTeam.Syndicate);
        var brain = Assert.IsType<ScriptedBrain>(walker.Brain);
        world.Scripts.Execute("ai2_makeignoreplayer walker 1");
        world.Step();
        Assert.Equal("walker · Syndicate\nidle\nai: low · job · -", CharacterLabel.Text(world, walker.Fighter));
        brain.Ai.Hear(AiBrainTests.Heard(AiSoundType.Gunshot, world.Player!), true);
        world.Step();
        Assert.Equal("walker · Syndicate\npursuit GoTo\nai: high · pursuit · strong", CharacterLabel.Text(world, walker.Fighter));
        Assert.Equal("high · pursuit · strong", CharacterLabel.Ai(brain.Ai));
        Assert.Equal("konoko · Konoko\nplayer", CharacterLabel.Text(world, world.Player!));   // the player has none
    }
```

In `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs`, insert before `    [Fact]\n    public void A_playthrough_plays_unattended()`:
```csharp
    [Fact]
    public void Ai_debug_flag_parses()
    {
        // Milestone 5b-1: --ai-debug starts Play with the AI debug overlay shown (F11 toggles it); not a batch flag.
        var args = ViewerArgs.Parse(new[] { "--level=1", "--play", "--ai-debug" });
        Assert.Equal((true, false), (args.AiDebug, args.Batch));
        Assert.False(ViewerArgs.Parse(new[] { "--level=1", "--play" }).AiDebug);
    }
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~AwarenessMarksTests|FullyQualifiedName~CharacterLabelTests|FullyQualifiedName~ViewerArgsTests"`
Expected: FAIL: the build stops with `The type or namespace name 'AwarenessGlyph' does not exist in the namespace
'OniNextgen.Simulation.Presentation'` and `The name 'AwarenessMarks' does not exist in the current context` (the
missing `CharacterLabel.Ai` and `ViewerArgs.AiDebug` are reported once these exist).

- [ ] **Step 3: The marks' model, the label line and the flag**

Create `src/OniNextgen.Simulation/Presentation/AwarenessMarks.cs`:
```csharp
namespace OniNextgen.Simulation.Presentation;

/// <summary>The awareness indicator's glyph: nothing, "?" (suspicious) or "!" (alerted).</summary>
public enum AwarenessGlyph { None, Question, Exclamation }

/// <summary>One glyph to draw and its alpha (0–1).</summary>
public readonly record struct AwarenessMark(AwarenessGlyph Glyph, float Alpha);

/// <summary>
/// The awareness indicator (the user's decision, spec §3; ruling "The awareness indicator") as the presentation tracks
/// it (no simulation state): over each enemy AI, "?" while it is suspicious (glancing, investigating), "!" while it is
/// alerted (fighting, panicking), nothing while unaware or not <c>shown</c> (dead, not hostile to the player, or a
/// cutscene runs). A glyph fades in over <see cref="FadeTicks"/> world ticks (≈ 0.2 s) and out over the same; a change
/// of glyph cross-fades: the new one fades in (<see cref="Mark"/>) while the old one fades out (<see cref="Outgoing"/>),
/// each from the alpha it had.
/// </summary>
public sealed class AwarenessMarks<TKey> where TKey : notnull
{
    public const int FadeTicks = 12;

    private sealed class Entry
    {
        public AwarenessGlyph Glyph, Old;
        public float From, OldFrom;
        public int ChangedAt;

        public float In(int tick) => Glyph == AwarenessGlyph.None ? 0 : Math.Min(1, From + Age(tick) / (float)FadeTicks);

        public float Out(int tick) => Old == AwarenessGlyph.None ? 0 : Math.Max(0, OldFrom - Age(tick) / (float)FadeTicks);

        private int Age(int tick) => Math.Max(0, tick - ChangedAt);
    }

    private readonly Dictionary<TKey, Entry> _entries = new();
    private readonly HashSet<TKey> _keep = new();
    private readonly List<TKey> _gone = new();

    /// <summary>The glyph for <paramref name="awareness"/> when shown.</summary>
    public static AwarenessGlyph GlyphOf(AiAwareness awareness) => awareness switch
    {
        AiAwareness.Suspicious => AwarenessGlyph.Question,
        AiAwareness.Alerted => AwarenessGlyph.Exclamation,
        _ => AwarenessGlyph.None,
    };

    /// <summary>
    /// Takes <paramref name="key"/>'s awareness at world tick <paramref name="tick"/> (call every frame or tick for every
    /// character); <paramref name="shown"/>: it is alive, hostile to the player, and no cutscene runs.
    /// </summary>
    public void Observe(int tick, TKey key, AiAwareness awareness, bool shown)
    {
        var glyph = shown ? GlyphOf(awareness) : AwarenessGlyph.None;
        if (!_entries.TryGetValue(key, out var e))
        {
            if (glyph != AwarenessGlyph.None) _entries[key] = new Entry { Glyph = glyph, ChangedAt = tick };
            return;
        }
        if (glyph == e.Glyph) return;
        float current = e.In(tick), old = e.Out(tick);
        var (outGlyph, outAlpha) = e.Glyph != AwarenessGlyph.None ? (e.Glyph, current) : (e.Old, old);
        float from = glyph != AwarenessGlyph.None && glyph == e.Old ? old : 0;   // back to the glyph still fading out
        if (outGlyph == glyph) (outGlyph, outAlpha) = (AwarenessGlyph.None, 0);
        e.Glyph = glyph;
        e.From = from;
        e.Old = outGlyph;
        e.OldFrom = outAlpha;
        e.ChangedAt = tick;
    }

    /// <summary>Forgets characters no longer in the world (no allocation once warmed up).</summary>
    public void Retain(IReadOnlyList<TKey> present)
    {
        _keep.Clear();
        for (int i = 0; i < present.Count; i++) _keep.Add(present[i]);
        _gone.Clear();
        foreach (var key in _entries.Keys)
            if (!_keep.Contains(key)) _gone.Add(key);
        foreach (var key in _gone) _entries.Remove(key);
    }

    public void Clear() => _entries.Clear();

    /// <summary>The glyph <paramref name="key"/> shows at <paramref name="tick"/> (fading in); null when none.</summary>
    public AwarenessMark? Mark(TKey key, int tick) =>
        _entries.TryGetValue(key, out var e) && e.In(tick) is var a and > 0 ? new AwarenessMark(e.Glyph, a) : null;

    /// <summary>The glyph <paramref name="key"/> showed before its last change, while it fades out; null when none.</summary>
    public AwarenessMark? Outgoing(TKey key, int tick) =>
        _entries.TryGetValue(key, out var e) && e.Out(tick) is var a and > 0 ? new AwarenessMark(e.Old, a) : null;
}

/// <summary>What the indicator reads of a character: its AI's awareness and whether a mark may show over it.</summary>
public static class Awareness
{
    /// <summary>
    /// <paramref name="fighter"/>'s awareness (unaware without a scripted brain) and whether it may show: alive, hostile
    /// to the player (hostile AIs only), not the player, no cutscene running or being skipped (any cutscene, letterboxed
    /// or not, as the enemy bars).
    /// </summary>
    public static (AiAwareness Awareness, bool Shown) Of(LevelWorld world, Fighter fighter)
    {
        var awareness = world.Characters.Of(fighter)?.Brain is ScriptedBrain brain ? brain.Awareness : AiAwareness.Unaware;
        bool shown = world.Player is { } player && fighter != player && fighter.Alive && Teams.Hostile(fighter.Team, player.Team)
                     && HudVisibility.TrackEngagement(world.Cutscene);
        return (awareness, shown);
    }
}
```

In `src/OniNextgen.Simulation/Level/CharacterLabel.cs`, replace the class summary's two lines
```csharp
/// The debug label above a character (spec §3.3 Debug; the ruling "Labels"): its script name and team (and
/// <c>dead</c>), what drives it now, and every script task stalled on it. Reading a label changes nothing in the world.
```
with
```csharp
/// The debug label above a character (spec §3.3 Debug; the ruling "Labels"): its script name and team (and
/// <c>dead</c>), what drives it now, a scripted AI's alert, state and top contact (5b-1), and every script task stalled
/// on it. Reading a label changes nothing in the world.
```
and replace `Text` (with its summary) by:
```csharp
    /// <summary>
    /// Four kinds of line: <c>name · Team[ · dead]</c>; the activity (<see cref="Activity"/>); for a living scripted AI
    /// <c>ai: </c><see cref="Ai"/>; one <c>waits: function (command name)</c> per stalled task whose command's first
    /// argument names the character (by name or script id, R-Name), the function being the task's innermost.
    /// </summary>
    public static string Text(LevelWorld world, Fighter fighter)
    {
        var lines = new List<string>
        {
            $"{world.NameOf(fighter)} · {Teams.Name(fighter.Team)}{(fighter.Alive ? "" : " · dead")}",
            Activity(world, fighter),
        };
        if (world.Characters.Of(fighter) is { } character)
        {
            if (fighter.Alive && character.Brain is ScriptedBrain brain) lines.Add($"ai: {Ai(brain.Ai)}");
            foreach (var task in world.Scripts.Tasks)
                if (task.State == ScriptTaskState.Stalled && task.StalledOn is { } on && on.Split(' ', 2) is [_, var who]
                    && world.Characters.Find(BslValue.Of(who), includeDead: true) == character)
                    lines.Add($"waits: {task.CallStack[^1]} ({on})");
        }
        return string.Join('\n', lines);
    }

    /// <summary>An AI's alert, state and top contact's strength: <c>high · pursuit · strong</c> (<c>-</c>: no contact).</summary>
    public static string Ai(AiBrain ai) =>
        $"{AiSystem.AlertNames[(int)ai.Alert.Level]} · {ai.State.ToString().ToLowerInvariant()} · " +
        (ai.Knowledge.Top?.Strength.ToString().ToLowerInvariant() ?? "-");
```

The test project compiles `game/src/ViewerArgs.cs` itself (`Viewer/ViewerArgs.cs`), so the flag comes with the model.
In `game/src/ViewerArgs.cs`:
1. In the class summary replace `/// Play tools (milestone 5a): --labels starts with the character labels shown (L toggles them). HUD screenshots:` with
```csharp
/// Play tools (milestone 5a): --labels starts with the character labels shown (L toggles them); --ai-debug (milestone
/// 5b-1) starts with the AI debug overlay shown (F11 toggles it: vision cones, noise rings, AI lines). HUD screenshots:
```
2. The record's last parameter line becomes
```csharp
    bool HudHelp = false, bool KeepConsolesOnly = false, bool ClassicFont = false, bool HudMirror = false, bool AiDebug = false)
```
3. In `Parse`, the `bool noIntro = false, …, hudMirror = false;` declaration ends `hudMirror = false,` followed by a new
line `            aiDebug = false;`; after `            else if (arg == "--labels")\n                labels = true;` add
```csharp
            else if (arg == "--ai-debug")
                aiDebug = true;
```
and the constructor call's last line becomes
```csharp
            exec.Count == 0 ? null : exec, mute, noIntro, keepModals, labels, playthrough, noOverlay, hudHelp, consolesOnly, classicFont, hudMirror,
            aiDebug);
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~AwarenessMarksTests|FullyQualifiedName~CharacterLabelTests|FullyQualifiedName~ViewerArgsTests"`
Expected: PASS: 40 passed (6 `AwarenessMarksTests`, 5 `CharacterLabelTests`, 29 `ViewerArgsTests`).

- [ ] **Step 5: The setting, the marks in the HUD and the overlay**

In `game/src/Settings.cs`:
1. In the class summary replace
```csharp
/// the height / 480), the dials' sides swapped (R-HudSides), the enemy health bars (R-EnemyBar) and the classic bitmap
/// font (R-OniFont); play: the original's automatic reload on a press on an empty magazine (R-ManualReload).
```
with
```csharp
/// the height / 480), the dials' sides swapped (R-HudSides), the enemy health bars (R-EnemyBar), the enemies' awareness
/// marks (5b-1) and the classic bitmap font (R-OniFont); play: the original's automatic reload on a press on an empty
/// magazine (R-ManualReload).
```
2. After `    public bool EnemyBars { get; set; } = true;` add
```csharp

    /// <summary>The awareness indicator (5b-1, the user's decision): "?" over a suspicious enemy, "!" over an alerted one.</summary>
    public bool AwarenessIndicator { get; set; } = true;
```
3. In `Load`, after the `settings.EnemyBars = …` line add
`            settings.AwarenessIndicator = config.GetValue("hud", "awareness_indicator", true).AsBool();`; in `Save`, after
`        config.SetValue("hud", "enemy_bars", EnemyBars);` add `        config.SetValue("hud", "awareness_indicator", AwarenessIndicator);`.

In `game/src/HudMarks.cs`:
1. In the class summary replace `/// hidden when the head is off screen or behind a wall). The caller hides both during cutscenes and modal screens.` with
```csharp
/// hidden when the head is off screen or behind a wall) and the awareness marks (5b-1, the user's decision: "?" over an
/// enemy AI that is suspicious, "!" over one that is alerted, nothing while it is unaware; enemies only, not over the
/// dead, faded out during any cutscene, hidden off screen or behind a wall like the bars; <see cref="AwarenessMarks{TKey}"/>).
/// The caller hides all of them during cutscenes and modal screens.
```
2. Replace the lines from `    private readonly EngagementTracker<Fighter> _engagement = new();` through the end of `Update` with:
```csharp
    /// <summary>The awareness glyph's original point size (scaled like the marker's distance by the height / 480 × 0.75).</summary>
    public const int AwarenessSize = 16;

    private readonly EngagementTracker<Fighter> _engagement = new();
    private readonly AwarenessMarks<Fighter> _awareness = new();
    private readonly Vector2[] _diamond = new Vector2[4], _inner = new Vector2[4], _arrow = new Vector2[3], _arrowEdge = new Vector2[4];

    /// <summary>The head position of a fighter's view (engine space), null without a view.</summary>
    public Func<Fighter, Vector3?> HeadOf { get; set; } = _ => null;

    public void Reset()
    {
        _engagement.Clear();
        _awareness.Clear();
    }

    /// <summary>Feeds the engagement tracker every frame (also while the bars are not drawn, so no exchange is missed).</summary>
    public void Update(LevelWorld world)
    {
        if (world.Player is not { } player) return;
        var fighters = world.Combat.Fighters;
        foreach (var fighter in fighters) _engagement.Observe(world.Tick, fighter, Engagement.Sample(fighter, player));
        _engagement.Retain(fighters);
    }

    /// <summary>Feeds the awareness marks every frame (also in cutscenes, where they fade out, and while they are not drawn).</summary>
    public void UpdateAwareness(LevelWorld world)
    {
        var fighters = world.Combat.Fighters;
        foreach (var fighter in fighters)
        {
            var (awareness, shown) = Awareness.Of(world, fighter);
            _awareness.Observe(world.Tick, fighter, awareness, shown);
        }
        _awareness.Retain(fighters);
    }

    /// <summary>Draws the awareness marks: the glyph above the enemy bar's place, the outgoing one fading under it.</summary>
    public void DrawAwareness(CanvasItem c, HudFrame f)
    {
        if (f.Camera is not { } camera || f.Player is not { } player) return;
        var space = camera.GetWorld3D()?.DirectSpaceState;
        var font = UiFonts.At(AwarenessSize, true, f.Size.Y / 480 * 0.75f);
        float s = f.Size.Y / 1080f, lift = Mathf.Max(3, BarHeight * f.Size.Y) + 8 * s;
        foreach (var fighter in f.World.Combat.Fighters)
        {
            if (fighter == player) continue;
            var mark = _awareness.Mark(fighter, f.World.Tick);
            var outgoing = _awareness.Outgoing(fighter, f.World.Tick);
            if (mark is null && outgoing is null || HeadOf(fighter) is not { } head) continue;
            var point = head + new Vector3(0, BarAbove, 0);
            if (!OnScreen(camera, f, point, out var screen) || Occluded(space, camera, point)) continue;
            if (outgoing is { } o) DrawGlyph(c, font, screen - new Vector2(0, lift), o, s);
            if (mark is { } m) DrawGlyph(c, font, screen - new Vector2(0, lift), m, s);
        }
    }

    private static void DrawGlyph(CanvasItem c, UiFont font, Vector2 bottom, AwarenessMark mark, float s)
    {
        string text = mark.Glyph == AwarenessGlyph.Question ? "?" : "!";
        var at = new Vector2(bottom.X - font.Width(text) / 2, bottom.Y);
        c.DrawString(font.Font, at + new Vector2(1.5f, 1.5f) * s, text, HorizontalAlignment.Left, -1, font.Size, new Color(0, 0, 0, 0.8f * mark.Alpha));
        c.DrawString(font.Font, at, text, HorizontalAlignment.Left, -1, font.Size, MarkerColour with { A = mark.Alpha });
    }

    /// <summary>The point's place on screen, false when it is behind the camera or off screen.</summary>
    private static bool OnScreen(Camera3D camera, HudFrame f, Vector3 point, out Vector2 screen)
    {
        screen = default;
        if (camera.IsPositionBehind(point)) return false;
        screen = camera.UnprojectPosition(point);
        return screen.X >= 0 && screen.Y >= 0 && screen.X <= f.Size.X && screen.Y <= f.Size.Y;
    }

    /// <summary>A wall (any collision body) lies between the camera and the point.</summary>
    private static bool Occluded(PhysicsDirectSpaceState3D? space, Camera3D camera, Vector3 point)
    {
        if (space is null) return false;
        var from = camera.GlobalPosition;
        var toward = point - from;
        float length = toward.Length();
        if (length <= 0.5f) return false;
        var query = PhysicsRayQueryParameters3D.Create(from, from + toward * ((length - 0.4f) / length));
        return space.IntersectRay(query).Count > 0;
    }
```
(this keeps the `_diamond …` field, `HeadOf` and `Update` as they were, makes `Reset` clear both trackers, and adds
`UpdateAwareness`, `DrawAwareness`, `DrawGlyph`, `OnScreen` and `Occluded`).
3. In `DrawBars`, replace the fourteen lines from `            if (camera.IsPositionBehind(point)) continue;` through the
closing brace of `if (space is not null) { … }` with
```csharp
            if (!OnScreen(camera, f, point, out var screen) || Occluded(space, camera, point)) continue;
```

In `game/src/HudLayer.cs`:
1. In the class summary replace
```csharp
/// <item>the enemy health bars and the objective marker (<see cref="HudMarks"/>; hidden in cutscenes and modal screens,
/// switchable);</item>
```
with
```csharp
/// <item>the enemy health bars, the enemies' awareness marks and the objective marker (<see cref="HudMarks"/>; hidden in
/// cutscenes and modal screens, switchable);</item>
```
and the `Settings` property's summary with `    /// <summary>Subtitles, the target marker, the enemy bars, the awareness marks and the dials' size and sides.</summary>`.
2. In `Sync`, after `            if (Simulation.Presentation.HudVisibility.TrackEngagement(world!.Cutscene)) _markView.Update(world);` add
`            _markView.UpdateAwareness(world);`.
3. In `DrawMarks`, after `        if (Settings.EnemyBars) _markView.DrawBars(c, f);` add
`        if (Settings.AwarenessIndicator) _markView.DrawAwareness(c, f);`.

Create `game/src/AiDebugOverlay.cs`:
```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using NVector3 = System.Numerics.Vector3;

namespace OniNextgen.Game;

/// <summary>
/// F11 in Play, <c>--ai-debug</c> (ruling "The AI debug overlay"; spec §3, §4): for every living scripted AI its vision
/// cones at the eye along the view axis (R-Vision: the central sight's reach in green, the peripheral glimpse's in
/// grey-blue, both drawn flat in the axis's horizontal plane out to the central distance), the noise rings of the last
/// <see cref="AiNoiseChannel.RecentTicks"/> ticks (<see cref="AiNoiseChannel.Recent"/>: the noise's radius at its
/// position, coloured by type, fading with age) and a label under the feet: <c>alert · state · top contact strength ·
/// clock</c>. Drawn through walls; presentation only (never hashed). The drawing is rebuilt once per world tick.
/// </summary>
public sealed partial class AiDebugOverlay : Node3D
{
    /// <summary>Angular steps of a cone's outline and segments of a noise ring.</summary>
    private const int ConeSteps = 24, RingSegments = 32;

    private static readonly Color Central = new(0.3f, 1f, 0.35f, 0.9f), Peripheral = new(0.45f, 0.6f, 1f, 0.55f);

    private static readonly Color[] NoiseColours =
    {
        new(0.7f, 0.7f, 0.7f), new(0.4f, 0.9f, 1f), new(1f, 0.85f, 0.2f), new(1f, 0.5f, 0.15f), new(1f, 0.2f, 0.2f),
    };

    private readonly Dictionary<Fighter, Label3D> _labels = new();
    private ImmediateMesh _mesh = null!;
    private int _tick = -1;
    private LevelWorld? _world;

    public override void _Ready()
    {
        _mesh = new ImmediateMesh();
        AddChild(new MeshInstance3D
        {
            Name = "AI debug lines", Mesh = _mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, NoDepthTest = true,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            },
        });
    }

    /// <summary>Draws <paramref name="world"/>'s AIs (null or hidden: nothing); the labels follow the interpolated positions.</summary>
    public void Sync(LevelWorld? world, float alpha)
    {
        if (world is null || !Visible)
        {
            if (_world is not null) Forget();
            return;
        }
        if (!ReferenceEquals(world, _world)) Forget();
        _world = world;
        var ais = world.Ai.Ais.Where(a => a.Character.Fighter.Alive).ToList();
        foreach (var gone in _labels.Keys.Where(f => ais.All(a => a.Character.Fighter != f)).ToList())
        {
            _labels[gone].QueueFree();
            _labels.Remove(gone);
        }
        bool newTick = world.Tick != _tick;
        _tick = world.Tick;
        foreach (var (character, brain) in ais)
        {
            var fighter = character.Fighter;
            if (!_labels.TryGetValue(fighter, out var label))
            {
                _labels[fighter] = label = new Label3D
                {
                    Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true, FixedSize = true, FontSize = 24,
                    PixelSize = 0.0012f, Font = UiFonts.Default, OutlineSize = 8, OutlineModulate = new Color(0, 0, 0, 0.8f),
                    VerticalAlignment = VerticalAlignment.Top, Modulate = Central,
                };
                AddChild(label);
                newTick = true;
            }
            if (newTick) label.Text = Line(brain.Ai);
            var feet = OniSpace.ToEngine(fighter.Controller.InterpolatedPosition(alpha));
            label.Position = new Vector3(feet.X, feet.Y - 0.05f, feet.Z);   // under the feet, clear of the L labels
        }
        if (newTick) Draw(world, ais.Select(a => a.Character.Fighter));
    }

    /// <summary>The label line: <c>high · pursuit · strong · 1234</c> (<see cref="CharacterLabel.Ai"/> and the AI's clock).</summary>
    public static string Line(AiBrain ai) => $"{CharacterLabel.Ai(ai)} · {ai.Clock}";

    private void Forget()
    {
        foreach (var label in _labels.Values) label.QueueFree();
        _labels.Clear();
        _mesh.ClearSurfaces();
        _world = null;
        _tick = -1;
    }

    private void Draw(LevelWorld world, IEnumerable<Fighter> ais)
    {
        _mesh.ClearSurfaces();
        _mesh.SurfaceBegin(Mesh.PrimitiveType.Lines);
        int vertices = 0;
        foreach (var fighter in ais)
        {
            var cone = fighter.Setup.Ai.Vision;
            var eye = AiVision.Eye(fighter);
            var axis = AiVision.Axis(fighter);
            float heading = MathF.Atan2(axis.X, axis.Z);
            vertices += Cone(eye, heading, cone, peripheral: true);
            vertices += Cone(eye, heading, cone, peripheral: false);
        }
        foreach (var noise in world.Noise.Recent)
        {
            float age = Math.Clamp((world.Tick - noise.Tick) / (float)AiNoiseChannel.RecentTicks, 0, 1);
            var colour = NoiseColours[Math.Clamp((int)noise.Type, 0, NoiseColours.Length - 1)] with { A = 1 - age };
            vertices += Ring(noise.Position + new NVector3(0, 1, 0), noise.Radius, colour);
        }
        if (vertices == 0) Line(NVector3.Zero, NVector3.Zero, Colors.Transparent);   // a surface needs a vertex
        _mesh.SurfaceEnd();
    }

    /// <summary>A cone's outline in the horizontal plane: from the eye out along the reach at each angle and back.</summary>
    private int Cone(NVector3 eye, float heading, OnccVision cone, bool peripheral)
    {
        float max = MathF.Acos(Math.Clamp(peripheral ? cone.PeripheralMax : cone.CentralMax, -1, 1));
        var colour = peripheral ? Peripheral : Central;
        var previous = eye;
        int count = 0;
        for (int i = 0; i <= ConeSteps; i++)
        {
            float angle = -max + 2 * max * i / ConeSteps, cos = MathF.Cos(angle);
            float reach = Math.Min(cone.CentralDistance,
                peripheral ? AiVision.PeripheralLimit(cone, cos) : AiVision.CentralLimit(cone, cos));
            var point = eye + new NVector3(MathF.Sin(heading + angle), 0, MathF.Cos(heading + angle)) * reach;
            Line(previous, point, colour);
            previous = point;
            count += 2;
        }
        Line(previous, eye, colour);
        return count + 2;
    }

    private int Ring(NVector3 at, float radius, Color colour)
    {
        for (int i = 0; i < RingSegments; i++)
        {
            float a = MathF.Tau * i / RingSegments, b = MathF.Tau * (i + 1) / RingSegments;
            Line(at + new NVector3(MathF.Sin(a), 0, MathF.Cos(a)) * radius, at + new NVector3(MathF.Sin(b), 0, MathF.Cos(b)) * radius, colour);
        }
        return RingSegments * 2;
    }

    private void Line(NVector3 from, NVector3 to, Color colour)
    {
        _mesh.SurfaceSetColor(colour);
        _mesh.SurfaceAddVertex(Engine(from));
        _mesh.SurfaceSetColor(colour);
        _mesh.SurfaceAddVertex(Engine(to));
    }

    private static Vector3 Engine(NVector3 oni)
    {
        var e = OniSpace.ToEngine(oni);
        return new Vector3(e.X, e.Y, e.Z);
    }
}
```

In `game/src/PlayMode.cs`:
1. After the field `    private CharacterLabels _labels = null!;` add `    private AiDebugOverlay _aiDebug = null!;`.
2. In `_Ready`, after `        AddChild(_labels = new CharacterLabels { Name = "Labels", Visible = false });` add
`        AddChild(_aiDebug = new AiDebugOverlay { Name = "AiDebug", Visible = false });`.
3. After the `LabelsVisible` property add
```csharp

    /// <summary>F11, <c>--ai-debug</c>: the AI debug overlay (vision cones, noise rings, AI lines; <see cref="AiDebugOverlay"/>) is shown.</summary>
    public bool AiDebugVisible
    {
        get => _aiDebug.Visible;
        set => _aiDebug.Visible = value;
    }
```
4. Where the level is torn down, after `        _labels.Sync(null, 1);` add `        _aiDebug.Sync(null, 1);`; in `Render`, after
`        _labels.Sync(_camera.Current ? world : null, alpha);` add `        _aiDebug.Sync(world, alpha);` (it also draws for
the F8 free camera).

In `game/src/Main.cs`:
1. In `_UnhandledInput`, before `            case Key.F12:` add
```csharp
            case Key.F11 when _play.Active && !_picker.Visible:
                _play.AiDebugVisible = !_play.AiDebugVisible;   // the AI debug overlay (milestone 5b-1)
                break;
```
2. After `        if (fromArgs && _args.Labels) _play.LabelsVisible = true;` add
`        if (fromArgs && _args.AiDebug) _play.AiDebugVisible = true;`.

In `game/src/DebugOverlay.cs`, in `HelpText` after the line ending `· L character labels\n" +` add
```csharp
        "F11 AI debug (vision cones, noise rings, alert · state · contact · clock)\n" +
```

In `README.md`:
1. In the HUD bullet replace `    bar for 4 s after the last exchange. Text consoles and the objective use the original's frames and Tahoma font.` with
```
    bar for 4 s after the last exchange. A small "?" over an enemy means it is suspicious (it heard or glimpsed
    something and looks or goes to check), a "!" that it is alerted (it fights or panics); nothing while it is unaware
    (never over friends, the dead or during cutscenes; the setting `awareness_indicator` turns it off). Text consoles
    and the objective use the original's frames and Tahoma font.
```
2. Replace `    its path point, fight, film or animation, and the script waiting on it).` with
```
    its path point, fight, film or animation, and the script waiting on it; for an AI also `ai: alert · state · top
    contact`). F11: the AI debug overlay (each AI's vision cones, central green and peripheral blue; the rings of the
    noises AIs could hear in the last second, coloured by type; under each AI its alert, state, top contact and clock).
```
3. Replace ``    `target_marker` (true/false), `enemy_bars` (true/false), `scale` (the dials' size, 0.3–1.5, default 0.6) and`` with
```
    `target_marker` (true/false), `enemy_bars` (true/false), `awareness_indicator` (true/false, default true), `scale`
    (the dials' size, 0.3–1.5, default 0.6) and
```
4. Replace ``8), `--labels` starts with the character labels on, `--playthrough=FILE` plays the level with a step file (below;`` with
```
8), `--labels` starts with the character labels on, `--ai-debug` with the AI debug overlay (F11) on,
`--playthrough=FILE` plays the level with a step file (below;
```

- [ ] **Step 6: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 1363 passed and 211 skipped without the data; 1574 passed and none skipped with it; the game builds with 0 errors and 0 warnings.

- [ ] **Step 7: Look at it (windowed; screenshots to `$SHOTS`, never committed)**

```bash
shot() { local name="$1"; shift
  ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- --level=1 "$@" --screenshot="$SHOTS/$name.png" > "$SHOTS/$name.log" 2>&1 || echo "FAILED: $name"; }
scene=(--play --from-save=2 --no-overlay "--exec=1:chr_teleport 0 7026" "--exec=40:ai2_debug_makesound danger 150" --orbit=90,10,6 --settle=1)
for t in 48 60 80 120; do shot mark$t "${scene[@]}" "--input=wait:${t}t"; done
shot cutscene "${scene[@]}" "--exec=70:begin_cutscene" "--input=wait:80t"
shot debug "${scene[@]}" --ai-debug "--input=wait:80t"
D="$HOME/Library/Application Support/Godot/app_userdata/oni-nextgen"
if [ ! -e "$D/settings.cfg" ]; then
  printf '[hud]\nawareness_indicator=false\n' > "$D/settings.cfg"; shot off "${scene[@]}" "--input=wait:80t"; rm "$D/settings.cfg"
fi   # (with a settings file of your own, set awareness_indicator=false in it by hand for this shot and restore it)
for a in "" --ai-debug; do
  ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- --level=1 --from-save=5 --script-check=10 --settle=300 $a 2>&1 | grep "script level"
done
```
Expected (open the PNGs): `mark48` and `mark60` a small yellow "?" above the thug in the room ahead (he turns and walks
toward Konoko), `mark80` and `mark120` a "!" (he fights her); `cutscene` and `off`: no mark; `debug`: the thug's two
cones (green central, blue peripheral), the noise rings and `combat · combat · definite · 79` under his feet. Both
script-check lines `errors=0` with the same hash and `fps=` at least 60 (measured: 120, the display's rate).

- [ ] **Step 8: The checks**

Run, one after the other: `PLAYTHROUGH_HEADLESS=1 bash scripts/playthrough-check.sh`, `WALK_HEADLESS=1 bash scripts/walk-check.sh`,
`DUEL_HEADLESS=1 bash scripts/duel-check.sh`, `RANGE_HEADLESS=1 bash scripts/range-check.sh`, `SCRIPT_HEADLESS=1 bash scripts/script-check.sh`.
Expected: all exit 0 and print exactly Task 11's lines (presentation only: the playthrough at tick 38801 both sets, walk
30 `ok`, duel 12, range 22, script-check the same hashes).

- [ ] **Step 9: Commit**

```bash
git add src/OniNextgen.Simulation/Presentation/AwarenessMarks.cs \
  src/OniNextgen.Simulation/Level/CharacterLabel.cs \
  game/src/AiDebugOverlay.cs \
  game/src/HudMarks.cs \
  game/src/HudLayer.cs \
  game/src/Settings.cs \
  game/src/Main.cs \
  game/src/PlayMode.cs \
  game/src/ViewerArgs.cs \
  game/src/DebugOverlay.cs \
  README.md \
  tests/OniNextgen.Formats.Tests/Simulation/AwarenessMarksTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/CharacterLabelTests.cs \
  tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs
git commit -m "Awareness indicator and the AI debug overlay" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

### Task 13: The ai-check and the playthrough

`scripts/ai-check.sh` (ruling "The ai-check") with scenario files for levels 1 and 2, the playthrough runner's new
steps `wait aware` and `hold`, and the level 1 playthrough confirmed green with perception (ruling "The playthrough
stays green": no cheat needed).

Measured and decided while building this task:
- **`suspicious` means any mark** ("?" or "!"). Sprinting up behind a guard draws a glance that becomes a fight about
  30 ticks later, usually before a `wait` placed after the sprint can see the "?". `unaware` is no mark, `alerted` is
  "!". Alert levels mean "at least", states "is".
- **`hold` is a watch beside the following steps**, not a step that blocks: it starts, the next steps (an input, a
  console line) run while it watches, the run fails on the first tick it breaks (naming the hold's line and stage and
  what the AI is now), and the run finishes only after every hold has run out. Otherwise a hold could never cover the
  punches it is about.
- **`goto point X Y Z [FACING]`** gained an optional facing (degrees, the CHAR convention), so a scenario can stand
  Konoko behind a guard facing its back.
- Guards stand still on their job with **`ai2_setmovementmode c stop`**: perception, turns and pursuit errands still
  run (an errand has its own movement mode). `ai2_idle` is a stub outside the allow-list (it fails the run).
- **Level 1 runs from save point 4** (`--from-save=4`: past the training, nobody spawned yet; Konoko stays at the
  training start until a `goto` moves her). Level 2 runs from its start and skips the intro.
- **The check's line** is the runner's line rewritten by `sed` (`playthrough level` → `ai level`, `level N opening
  reached at tick` → `finished at tick`); `Main.cs` and `PlayMode.cs` are unchanged.
- **Scenario (5), console 6:** its events run the level's `alarm_trig` before ActivateAlarm 4; the script spawns the
  two group-4 strikers ignoring the player and plays the alarm cutscene, so the alarm contact on her changes nothing
  for them (the scripted original). The stage checks what the level then does: at the cutscene's end
  `Alarm_Bay4_Striker_2` is ordered to attack her (combat) and `Alarm_Bay4_Striker_1` is high (from its placement). The
  alarm contact itself stays pinned by `AiRealDataTests.Level_1_console_6_alerts_its_two_group_4_placements` (scripts
  off). The console needs `console_activate 6`; she holsters the pistol and lands first (`goto console` puts her
  at the marker's height, 12 units above the floor): a `use` while she lands or aims is not taken.
- **Scenario (7), alarm groups:** group 1's only member `hall_striker_2` waits on its ambush path `hall_ambush_1` in an
  IgnorePlayer lock-in, so `ai2_tripalarm 1` posts the alarm contact and nothing happens (`hold … unaware`); group 2 is
  tripped by the level's own `backup_2` (it spawns `backup_thug_2` and runs `ai2_tripalarm 2 0`): high, then pursuit.
- **Level 2's opening:** the intro's three ambush strikers would fight her and the partner cops would join (their
  gunfire passes doors), so the scenario deletes the strikers and makes the cops passive. Her pistol is holstered by
  the level (`chr_forceholster 0 1`): `chr_forceholster 0 0 1` draws it.
- **Controls (not committed):** with the door unlocked and opened instead, level 1's guard leaves `unaware` at tick 53
  of the punches (suspicious, pursuit, alert medium), level 2's at its first punch: the closed door is what keeps them
  unaware.
- **Measured (both sets):** level 1 6/6 stages at tick 6968; level 2 4/4 at tick 5711 (AE) / 5709 (vanilla); windowed
  117–119 FPS; the investigation behind the locked door ends about 4,700 ticks after the shot (it cannot pass the door:
  `unstick Bay1_Thug_1 pursuit #1`). The playthrough prints exactly Task 12's lines (tick 38801, no cheat).

**Files:**
- Create: `scripts/ai-check.sh`, `scripts/ai-scenarios/level1.txt`, `scripts/ai-scenarios/level2.txt`
- Modify: `src/OniNextgen.Simulation/Level/Playthrough.cs` (steps `wait aware`, `hold`; `goto point` facing), `README.md` (the check)
- Test (modify): `tests/OniNextgen.Formats.Tests/Simulation/PlaythroughTests.cs`
- Not changed (measured): `game/src/Main.cs`, `game/src/PlayMode.cs` (the line is rewritten by the script), `scripts/playthroughs/level1.txt` (no cheat needed).

**Interfaces:**
- Consumes: Task 9 `ScriptedBrain.Awareness`, `ScriptedBrain.State`, `ScriptedBrain.Ai` (`Alert.Level`); `Playthrough` (parser, `Kind`, wait steps, `goto`, `input`, `console`), `ScriptCharacters.Find`, the playthrough-check's Godot invocation and pass rules, `--from-save`.
- Produces:
  - `Playthrough`: `public static readonly IReadOnlyList<string> AwareKeywords` (`unaware`, `suspicious`, `alerted`, `lull`, `low`, `medium`, `high`, `combat`, `job`, `glance`, `pursuit`, `panic`); steps `wait aware CHARACTER KEYWORD [within TICKS]` and `hold CHARACTER KEYWORD for TICKS`; `goto point X Y Z [FACING]`.
  - `scripts/ai-check.sh`: levels 1 (from save point 4) and 2 × AE and VANILLA; `AI_HEADLESS=1` headless; prints `[SET] ai level N SET: stages S/S finished at tick T errors=E stubs=… missing=…` (`fps=N` windowed) and the unstick lines; exit 0 only if every run passed.

- [ ] **Step 1: Write the failing tests**

In `tests/OniNextgen.Formats.Tests/Simulation/PlaythroughTests.cs`, in
`Lesson_waits_need_a_new_stall_turns_turn_her_under_locked_keys_and_gotos_reach_characters_and_points`, replace
`goto point 30 5 -20\nwait ticks 1");` with `goto point 30 5 -20 90\nwait ticks 1");` and append after its last line
`        Assert.Equal(-20, konoko.Position.Z, 3);`:
```csharp
        Assert.Equal(MathF.PI / 2, konoko.Facing, 3);   // the point's facing, in degrees
```

Then insert before `    [Fact]` / `    public void A_skip_step_waits_for_its_span_and_runs_it_unseen()`:
```csharp
    /// <summary>A started level with Konoko (invincible) at the origin and a Syndicate guard at (0, 0, 50) facing +X.</summary>
    private static LevelWorld GuardWorld()
    {
        var guard = SpawnTests.Placement(2, "guard") with { Scripts = CharacterScripts.None };
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void)\n{\nai2_spawn guard\n}" },
            placements: new[] { LevelWorlds.Player(), guard }));
        world.Start();
        world.Scripts.Execute("chr_invincible 0 1");
        return world;
    }

    [Fact]
    public void Wait_aware_parses_and_waits_for_awareness_alert_or_state()
    {
        // Alert levels are "at least", states "is"; suspicious is any mark ("?" or "!"); ai2_attack makes the guard fight
        // at once.
        var run = Playthrough.Parse(
            "stage calm\nwait aware guard unaware within 5\nwait aware guard job within 5\nwait aware guard lull within 5\n" +
            "stage told\nconsole ai2_setalert guard medium\nwait aware guard low within 5\nwait aware guard medium within 5\n" +
            "stage attacked\nconsole ai2_attack guard konoko\nwait aware guard alerted within 10\nwait aware guard combat within 10\n" +
            "wait aware guard suspicious within 1\nwait aware guard high within 10");
        var world = GuardWorld();
        var guard = (ScriptedBrain)world.Characters.Find(BslValue.Of("guard"))!.Brain;
        Assert.Equal((AiAwareness.Unaware, AiState.Job, CharacterAlert.Low), (guard.Awareness, guard.State, guard.Ai.Alert.Level));
        Drive(run, world);
        Assert.True(run.Finished, run.Status);
        Assert.Equal((3, 3), (run.StagesDone, run.Stages));
        Assert.Equal((AiAwareness.Alerted, AiState.Combat), (guard.Awareness, guard.State));

        // A state it is not in times out (a panic is for non-combatants), and so does a missing character.
        var never = Playthrough.Parse("wait aware guard panic within 20");
        Drive(never, GuardWorld());
        Assert.Equal("line 1 (start): wait aware guard panic: timed out after 20 ticks at level 1 tick 20", never.Status);
        var nobody = Playthrough.Parse("wait aware nobody job within 20");
        Drive(nobody, GuardWorld());
        Assert.True(nobody.Failed);
    }

    [Fact]
    public void Hold_fails_the_stage_when_the_condition_breaks()
    {
        // A hold watches while the steps after it run; the run ends only after it has held its ticks. Konoko is in the
        // guard's peripheral view (it glances at her 13 ticks in), so it ignores her here.
        var quiet = Playthrough.Parse("console ai2_makeignoreplayer guard 1\nhold guard unaware for 120\nwait ticks 10");
        int ticks = Drive(quiet, GuardWorld());
        Assert.True(quiet.Finished, quiet.Status);
        Assert.Equal(120, ticks);

        // ai2_attack alerts the guard 20 ticks in: the hold fails at once, naming its line and stage.
        var broken = Playthrough.Parse("stage sneak\nconsole ai2_makeignoreplayer guard 1\nhold guard unaware for 600\nwait ticks 20\n" +
                                       "console ai2_attack guard konoko\nwait ticks 100");
        var world = GuardWorld();
        ticks = Drive(broken, world);
        Assert.True(broken.Failed);
        Assert.Equal(0, broken.StagesDone);
        Assert.Equal("line 3 (sneak): hold guard unaware for 600: broke at level 1 tick 21 (alerted, combat, alert combat)", broken.Status);
        Assert.Equal(21, ticks);
    }

    [Theory]
    [InlineData("wait aware guard sleepy", "playthrough line 1: unknown awareness keyword 'sleepy' (known: unaware, suspicious, alerted, lull, low, medium, high, combat, job, glance, pursuit, panic)")]
    [InlineData("wait aware guard", "playthrough line 1: wait aware needs a character and a keyword")]
    [InlineData("hold guard dozing for 60", "playthrough line 1: unknown awareness keyword 'dozing' (known: unaware, suspicious, alerted, lull, low, medium, high, combat, job, glance, pursuit, panic)")]
    [InlineData("hold guard job", "playthrough line 1: unknown step 'hold guard job'")]
    [InlineData("hold guard job for x", "playthrough line 1: unknown step 'hold guard job for x'")]
    [InlineData("wait aware guard job within", "playthrough line 1: unexpected 'within' (only 'within TICKS' may follow)")]
    public void Unknown_keyword_is_a_parse_error(string text, string message)
    {
        var ex = Assert.Throws<FormatException>(() => Playthrough.Parse(text));
        Assert.Equal(message, ex.Message);
    }
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~PlaythroughTests"`
Expected: FAIL: 7 failed, 15 passed: `Wait_aware_parses_and_waits_for_awareness_alert_or_state` and
`Hold_fails_the_stage_when_the_condition_breaks` (the parser rejects `wait aware` and `hold`), four of the six
`Unknown_keyword_is_a_parse_error` cases (`wait aware guard sleepy`, `wait aware guard`, `hold guard dozing for 60`,
`wait aware guard job within`: other messages; the two `hold guard job …` cases already pass), and
`Lesson_waits_…` (`unknown step 'goto point 30 5 -20 90'`).

- [ ] **Step 3: The steps in the runner**

In `src/OniNextgen.Simulation/Level/Playthrough.cs`:

Add `using OniNextgen.Formats.Templates;` after `using System.Numerics;`.

In the class summary, replace
```csharp
/// active and not used).</item>
```
with
```csharp
/// active and not used), <c>aware CHARACTER KEYWORD</c> (the scripted AI's awareness, alert or state: see
/// <see cref="AwareKeywords"/>; false while the character is gone, dead or not a scripted AI).</item>
/// <item><c>hold CHARACTER KEYWORD for TICKS</c>: a watch that starts now and lasts TICKS ticks while the steps after it
/// run: the run fails, naming the hold's line, on the first tick the condition (as <c>wait aware</c>) does not hold, and
/// it finishes only when every hold has run out.</item>
```
and replace
```csharp
/// <c>goto point X Y Z</c>: the player is moved there (a cheat): onto the flag facing its way, to the middle of the
/// volume's floor, in front of the console's marker facing it, <see cref="CharacterDistance"/> units in front of the
/// living character facing it, or to the point (Oni units, e.g. where an item lies); the camera turns behind her and
```
with
```csharp
/// <c>goto point X Y Z [FACING]</c>: the player is moved there (a cheat): onto the flag facing its way, to the middle of
/// the volume's floor, in front of the console's marker facing it, <see cref="CharacterDistance"/> units in front of the
/// living character facing it, or to the point (Oni units, e.g. where an item lies; facing FACING degrees, the CHAR
/// convention, when given); the camera turns behind her and
```

Replace `    private enum Kind { Wait, Input, Console, Goto, Use, Skip, Dismiss, Turn, Shoot }` with:
```csharp
    /// <summary>
    /// The keywords of <c>wait aware</c> and <c>hold</c> (ai-check, milestone 5b-1): the awareness mark (<c>unaware</c>:
    /// none, <c>suspicious</c>: "?" or "!", <c>alerted</c>: "!"; a glance that turns into a fight within a tick or two
    /// still meets a wait for suspicious), the alert level (<c>lull</c> … <c>high</c>: at least), the state
    /// (<c>combat</c>, <c>job</c>, <c>glance</c>, <c>pursuit</c>, <c>panic</c>: is).
    /// </summary>
    public static readonly IReadOnlyList<string> AwareKeywords = new[]
    {
        "unaware", "suspicious", "alerted", "lull", "low", "medium", "high", "combat", "job", "glance", "pursuit", "panic",
    };

    private enum Kind { Wait, Input, Console, Goto, Use, Skip, Dismiss, Turn, Shoot, Hold }
```

In `Conditions`, replace `        "enabled", "active",` with `        "enabled", "active", "aware",`.

After `    private readonly List<string> _skips = new();` add:
```csharp
    // The running holds: the step and the run tick (Ticks) until which it must hold.
    private readonly List<(Step Step, int Until)> _holds = new();
```

In `Parse`, replace the `goto point` case guard
`case "goto" when words.Length == 5 && words[1] == "point" && …` with
`case "goto" when words.Length is 5 or 6 && words[1] == "point" && …` (the rest of the line unchanged), and insert
before `                    case "dismiss" when words.Length == 1:`:
```csharp
                    case "hold" when words.Length == 5 && words[3] == "for" && Int(words[4]) > 0:
                        steps.Add(new Step(n, stage, Kind.Hold, new[] { words[1], Keyword(words[2]) }, Int(words[4])));
                        break;
```

In `Wait`, replace
```csharp
        int argc = words[1] is "modal" or "nomodal" or "input" or "skippable" ? 0 : 1;
        if (words.Length < 2 + argc) throw new FormatException($"wait {words[1]} needs a value");
```
with
```csharp
        int argc = words[1] switch { "modal" or "nomodal" or "input" or "skippable" => 0, "aware" => 2, _ => 1 };
        if (words[1] == "aware" && words.Length < 4) throw new FormatException("wait aware needs a character and a keyword");
        if (words.Length < 2 + argc) throw new FormatException($"wait {words[1]} needs a value");
        if (words[1] == "aware") Keyword(words[3]);
```

Insert before `    private static int Int(string text) =>`:
```csharp
    private static string Keyword(string word) => AwareKeywords.Contains(word)
        ? word
        : throw new FormatException($"unknown awareness keyword '{word}' (known: {string.Join(", ", AwareKeywords)})");

```

In `Next`, after `        if (Finished || Failed) return null;` insert:
```csharp
        foreach (var (step, until) in _holds.ToList())
        {
            if (_ticks >= until) _holds.Remove((step, until));
            else if (!Aware(world, step.Args[0], step.Args[1]))
                return Fail(step, $"broke at level {world.Data.Number} tick {world.Tick} ({Awareness(world, step.Args[0])})");
        }
```
add a case after the `case Kind.Turn:` block (inside the `switch`):
```csharp
                case Kind.Hold:
                    if (!Aware(world, step.Args[0], step.Args[1]))
                        return Fail(step, $"broke at level {world.Data.Number} tick {world.Tick} ({Awareness(world, step.Args[0])})");
                    _holds.Add((step, _ticks + step.Timeout));
                    Advance();
                    break;
```
and insert before `        if (_index >= _steps.Count)` / `        {` / `            Finished = true;`:
```csharp
        if (_index >= _steps.Count && _holds.Count > 0)
        {
            Status = $"{_holds[0].Step}: {Describe(_holds[0].Step)}";
            return new PlayerInput(0, 0, _yaw);
        }
```

In `Describe`, after the `Kind.Shoot => …` arm add:
```csharp
        Kind.Hold => $"hold {step.Args[0]} {step.Args[1]} for {step.Timeout}",
```

In `Met`, insert before `            case "stalled":`:
```csharp
            case "aware":
                return Aware(world, value, step.Args[2]);
```

Insert before the summary of `Shoot` (`    /// <summary>` / `    /// <c>shoot glass</c>: aims …`):
```csharp
    /// <summary>The character's scripted AI, if it is alive and has one.</summary>
    private static ScriptedBrain? Brain(LevelWorld world, string name) =>
        world.Characters.Find(BslValue.Of(name)) is { Fighter.Alive: true, Brain: ScriptedBrain brain } ? brain : null;

    /// <summary>Whether the character's AI meets the keyword (<see cref="AwareKeywords"/>).</summary>
    private static bool Aware(LevelWorld world, string name, string keyword)
    {
        if (Brain(world, name) is not { } brain) return false;
        return keyword switch
        {
            "unaware" => brain.Awareness == AiAwareness.Unaware,
            "suspicious" => brain.Awareness >= AiAwareness.Suspicious,
            "alerted" => brain.Awareness == AiAwareness.Alerted,
            "lull" or "low" or "medium" or "high" => brain.Ai.Alert.Level >= Enum.Parse<CharacterAlert>(keyword, ignoreCase: true),
            _ => brain.State == Enum.Parse<AiState>(keyword, ignoreCase: true),
        };
    }

    /// <summary>What a broken hold reports: awareness, state and alert, or that the character is gone.</summary>
    private static string Awareness(LevelWorld world, string name) => Brain(world, name) is { } brain
        ? $"{brain.Awareness.ToString().ToLowerInvariant()}, {brain.State.ToString().ToLowerInvariant()}, alert {brain.Ai.Alert.Level.ToString().ToLowerInvariant()}"
        : "gone, dead or not a scripted AI";
```

In `Goto`, in the `case "point":` branch, replace
`(at, facing) = (new Vector3(xyz[0], xyz[1], xyz[2]), player.Facing);` with:
```csharp
                (at, facing) = (new Vector3(xyz[0], xyz[1], xyz[2]), xyz.Length == 4 ? xyz[3] * MathF.PI / 180 : player.Facing);
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~PlaythroughTests"`
Expected: PASS: 22 passed.

- [ ] **Step 5: The scenario files and the check**

Create `scripts/ai-scenarios/level1.txt` (identifiers, flag ids and points only):
```text
# Level 1 (EnvWarehouse) AI scenarios for scripts/ai-check.sh (milestone 5b-1, Task 13), run from save point 4 (past the
# training; nobody is spawned yet). Our own step file in the playthrough language (OniNextgen.Simulation.Playthrough): it
# names only the level's identifiers (characters, flags, doors, consoles, functions) and points in Oni units. Console
# lines set each scenario up: a guard is spawned at its placement (or moved to a flag) and kept standing on its job
# with the movement mode "stop" (it still perceives, turns and pursues: its errands run); Konoko is invincible.

stage sneak: walking up behind a standing guard
console chr_invincible 0 1
console ai2_spawn WH_Thug_A
console ai2_setmovementmode WH_Thug_A stop
goto point 48 0 146 180                  # 80 units behind it (it faces -Z), facing its back
wait ticks 30
hold WH_Thug_A unaware for 600           # a walk is an unimportant noise of radius 25: never heard from 30 units
input walk+forward:180t                  # about 48 units: she stops about 32 units behind it
wait ticks 420
console chr_delete WH_Thug_A

stage sprint: sprinting up behind a guard
console ai2_spawn Final_Thug_3
console ai2_setmovementmode Final_Thug_3 stop
goto point -59 0 -54 0                   # 120 units behind it (it faces +Z)
wait ticks 30
input sprint+forward:70t                 # sprint footsteps are interesting noises (radius 100): it glances, sees her
wait aware Final_Thug_3 suspicious within 120
wait aware Final_Thug_3 alerted within 300
console chr_delete Final_Thug_3

stage door: fighting behind a closed door
console door_lock 16
# the guard: west of door 16, facing it
console ai2_spawn Bay1_Thug_1
console chr_teleport Bay1_Thug_1 46
console ai2_setmovementmode Bay1_Thug_1 stop
# the dummy: east of the door, passive and invincible
console ai2_spawn Bay2_Thug_1
console chr_teleport Bay2_Thug_1 47
console ai2_setmovementmode Bay2_Thug_1 stop
console ai2_passive Bay2_Thug_1 1
console chr_invincible Bay2_Thug_1 1
goto character Bay2_Thug_1               # the hits are 128 units from the guard, the line crosses door 16
wait ticks 30
hold Bay1_Thug_1 unaware for 600         # melee noises (radius 150) do not pass a closed door
input forward:20t,punch:3t,wait:30t,punch:3t,wait:30t,kick:3t,wait:60t,punch:3t,wait:30t,kick:3t,wait:60t
wait ticks 400

stage gunshot behind the door
# gunfire (radius 300) passes the door at double length: heard from 150
console chr_giveweapon 0 w1_tap
input wait:30t,fire:3t,wait:10t
wait aware Bay1_Thug_1 pursuit within 300

stage the investigation ends
wait aware Bay1_Thug_1 job within 6000   # it cannot reach her through the locked door; the contact is forgotten
console chr_delete Bay1_Thug_1
console chr_delete Bay2_Thug_1

stage alarm console
# Console 6's events are the level's alarm_trig and ActivateAlarm 4. The level's script spawns the two group-4 strikers
# ignoring the player, runs the alarm cutscene and at its end orders Alarm_Bay4_Striker_2 to attack her; the alarm
# contact itself is pinned by AiRealDataTests (scripts off). Alarm_Bay4_Striker_1 is at high from its placement.
console ai2_spawn Bay4_Comguy_1
console console_activate 6
wait active 6 within 5
input swap:3t,wait:60t                   # holster the pistol
goto console 6
wait ticks 30                            # she lands from the marker's height
use
wait function alarm_trig within 300
wait aware Alarm_Bay4_Striker_2 combat within 3000
wait aware Alarm_Bay4_Striker_1 high within 600
```

Create `scripts/ai-scenarios/level2.txt`:
```text
# Level 2 (manplant) AI scenarios for scripts/ai-check.sh (milestone 5b-1, Task 13), run from the level's start. Our own
# step file in the playthrough language (OniNextgen.Simulation.Playthrough): it names only the level's identifiers
# (characters, flags, doors) and uses console lines as setup, as level1.txt does.

stage opening
skip within 900
wait input within 1200
console chr_invincible 0 1
# the intro's three ambush strikers would fight her: gone; the partner cops would join her fights (and their gunfire
# passes doors): they stand by
console chr_delete ambush_striker_1
console chr_delete ambush_striker_2
console chr_delete ambush_striker_3
console ai2_passive partner_cop_1 1
console ai2_passive partner_cop_2 1

stage door: fighting behind a closed door in the opening rooms
console door_lock 2
# the guard: east of door 2, its back to the door
console ai2_spawn nookleft_thug_1
console ai2_setmovementmode nookleft_thug_1 stop
# the dummy: west of the door at flag 22, passive and invincible
console ai2_spawn tech_thug_1
console chr_teleport tech_thug_1 22
console ai2_setmovementmode tech_thug_1 stop
console ai2_passive tech_thug_1 1
console chr_invincible tech_thug_1 1
# the hits are about 103 units from the guard, the line crosses door 2
goto character tech_thug_1
wait ticks 30
hold nookleft_thug_1 unaware for 600
input forward:5t,punch:3t,wait:30t,punch:3t,wait:30t,kick:3t,wait:60t,punch:3t,wait:30t,kick:3t,wait:60t
wait ticks 400

stage gunshot behind the door
# she draws her pistol (holstered at the start); gunfire passes the door at double length
console chr_forceholster 0 0 1
input wait:60t,fire:3t,wait:10t
wait aware nookleft_thug_1 pursuit within 300
console chr_delete nookleft_thug_1
console chr_delete tech_thug_1

stage alarm groups 1 and 2
# Group 1 (alarm mask 2) is hall_striker_2 alone. Spawned, it waits on its ambush path in an IgnorePlayer lock-in: the
# alarm's contact on her changes nothing, as in the original (the level itself never reaches it: its only trip of group
# 1 is the script error `ai2_tripalarm konoko 1`).
console ai2_spawn hall_striker_2
wait ticks 10
hold hall_striker_2 unaware for 300
console ai2_tripalarm 1
wait ticks 300
# Group 2 (mask 4) through the level's own backup_2: it spawns backup_thug_2 and trips group 2; she is the cause.
console backup_2 konoko
wait aware backup_thug_2 high within 120
wait aware backup_thug_2 pursuit within 300
```

Create `scripts/ai-check.sh` (then `chmod +x scripts/ai-check.sh`):
```bash
#!/usr/bin/env bash
# AI check (milestone 5b-1 spec §4, Task 13). In each data set, Play runs the stealth, hearing, pursuit and alarm
# scenarios of levels 1 and 2 (scripts/ai-scenarios/levelN.txt: our own step files in the playthrough language, naming
# only the levels' identifiers; console lines set each scenario up, `wait aware` and `hold` check what the AIs perceive)
# with the levels' scripts and every AI running. Level 1 starts at save point 4 (past the training, nobody spawned
# yet), level 2 at its start. One line per level and set: "ai level N SET: stages S/S finished at tick T errors=E
# stubs=… missing=…" (with a window also "fps=N"), then every path point a scripted character skipped as stuck,
# de-duplicated ("[SET]   unstick <character> <path> #<point>"). Pass: exit 0 (every stage of every run done, no script
# error, only allow-listed stubs, 60+ FPS with a window) and no exception or ERROR line. AI_HEADLESS=1 runs headless;
# otherwise windowed, both at a fixed 60 ticks per frame. A run that Godot aborts (exit 134) after printing its line is
# retried once (as playthrough-check.sh does). Works with macOS's bash 3.2.
set -euo pipefail
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
: "${ONI_DATA_AE:?set ONI_DATA_AE}"
: "${ONI_DATA_VANILLA:?set ONI_DATA_VANILLA}"
root="$(cd "$(dirname "$0")/.." && pwd)"
status=0
display=()
[ "${AI_HEADLESS:-0}" = "1" ] && display=(--headless)

# attempt FOLDER LEVEL SAVE: one Godot run; sets out, code and line (the run's line, if any).
attempt() {
  code=0
  out="$(ONI_DATA="$1" "$GODOT" ${display[@]+"${display[@]}"} --fixed-fps 60 --path "$root/game" -- --level="$2" \
    --from-save="$3" --playthrough="$root/scripts/ai-scenarios/level$2.txt" --settle=300 2>&1)" || code=$?
  line="$(echo "$out" | grep -E '^playthrough level ' | tail -1 || true)"
}

for level in 1 2; do
  save=0
  [ "$level" = "1" ] && save=4
  for set in AE VANILLA; do
    var="ONI_DATA_$set"
    folder="${!var}"
    note=""
    attempt "$folder" "$level" "$save"
    if [ "$code" -eq 134 ] && [ -n "$line" ]; then
      echo "[$set] Godot aborted (exit 134) after the ai line, retrying once"
      note=" (after a retry)"
      attempt "$folder" "$level" "$save"
    fi
    # The runner's line, in the check's words: "ai level N SET: stages S/S finished at tick T errors=…".
    shown="$(echo "$line" | sed -E 's/^playthrough level/ai level/; s/ level [0-9]+ opening reached at tick / finished at tick /')"
    errors="$(echo "$out" | grep -E '^(ERROR|SCRIPT ERROR|USER ERROR)|Exception|^playthrough check failed' | head -5 || true)"
    if [ "$code" -eq 0 ] && [ -n "$line" ] && [ -z "$errors" ]; then
      echo "[$set] $shown$note"
      echo "$out" | grep -E '^unstick ' | sort -u | sed "s/^/[$set]   /" || true
    else
      echo "[$set] ai level $level FAILED (exit $code)$note $shown"
      [ -n "$errors" ] && echo "$errors"
      [ -z "$line" ] && echo "$out" | tail -20
      status=1
    fi
  done
done
exit $status
```

In `README.md`, insert after the line
`` `PLAYTHROUGH_HEADLESS=1` runs headless (about 70 s per set); windowed takes about 4½ min per set.``:
```markdown
- `scripts/ai-check.sh`: in levels 1 (from save point 4) and 2 of both data sets, our own scenario files
  (`scripts/ai-scenarios/level1.txt`, `level2.txt`, identifiers only, in the playthrough's step language plus
  `wait aware CHARACTER KEYWORD` and `hold CHARACTER KEYWORD for TICKS`) check what the enemies perceive with the levels'
  scripts running: walking up behind a guard goes unnoticed, sprinting draws a glance and a fight, fighting behind a
  closed door is not heard but a shot is (the guard investigates, then gives up), console 6's alarm in level 1 and the
  alarm groups of level 2. One line per level and set (4: `ai level N SET: stages S/S finished at tick T …`); it fails on
  a stage that does not complete, any script error, a stub outside the allow-list and, windowed, under 60 FPS.
  `AI_HEADLESS=1` runs headless (about 35 s); windowed takes about 2 min per run.
```

- [ ] **Step 6: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 1371 passed and 211 skipped without the data; 1582 passed and none skipped with it; the game builds with 0
errors and 0 warnings.

- [ ] **Step 7: The checks**

Run: `AI_HEADLESS=1 bash scripts/ai-check.sh` (about 35 s)
Expected: exit 0 and, both sets alike but for level 2's tick:
```text
[AE] ai level 1 ae: stages 6/6 finished at tick 6968 errors=0 stubs=- missing=-
[AE]   unstick Alarm_Bay4_Striker_1 Alarm_Bay4_Striker_1 #3
[AE]   unstick Alarm_Bay4_Striker_2 Alarm_Bay4_Striker_2 #1
[AE]   unstick Alarm_Bay4_Striker_2 Alarm_Bay4_Striker_2 #3
[AE]   unstick Bay1_Thug_1 pursuit #1
[VANILLA] ai level 1 vanilla: stages 6/6 finished at tick 6968 errors=0 stubs=- missing=-
…
[AE] ai level 2 ae: stages 4/4 finished at tick 5711 errors=0 stubs=- missing=character 1003
[AE]   unstick hall_striker_2 hall_ambush_1 #1
[VANILLA] ai level 2 vanilla: stages 4/4 finished at tick 5709 errors=0 stubs=- missing=character 1003
[VANILLA]   unstick hall_striker_2 hall_ambush_1 #1
```
(`missing=character 1003` is level 2's own script.) Then windowed: `bash scripts/ai-check.sh` (about 9 min): exit 0,
the same lines with `fps=` 117–119. If a stage fails on your machine, its line names the step and what the AI was
doing; check the scenario's assumptions against the run's `playthrough:` status lines before touching AI code.

Run, one after the other: `PLAYTHROUGH_HEADLESS=1 bash scripts/playthrough-check.sh`, `WALK_HEADLESS=1 bash scripts/walk-check.sh`,
`DUEL_HEADLESS=1 bash scripts/duel-check.sh`, `RANGE_HEADLESS=1 bash scripts/range-check.sh`, `SCRIPT_HEADLESS=1 bash scripts/script-check.sh`.
Expected: all exit 0 with exactly Task 12's lines: the playthrough both sets `stages 16/16 level 2 opening reached at
tick 38801 errors=0 stubs=cm_jello` (no cheat needed); walk 30 `ok`, duel 12 and range 22 lines; script-check every
level `errors=0`, levels 1 and 2 `stubs=-`, the same hashes as after Task 12.

- [ ] **Step 8: Commit**

```bash
git add src/OniNextgen.Simulation/Level/Playthrough.cs \
  tests/OniNextgen.Formats.Tests/Simulation/PlaythroughTests.cs \
  scripts/ai-check.sh \
  scripts/ai-scenarios/level1.txt \
  scripts/ai-scenarios/level2.txt \
  README.md
git commit -m "AI check: stealth, hearing, pursuit and alarm scenarios on levels 1-2" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

### Task 14: Frame time, documentation and the final verification

Measure the perception cost, prove retry/restart determinism with AIs alerted, update the documentation, and run every
check headless and windowed.

Measured while building this task:
- **The three tests pass on their first run**: they pin what Tasks 5–12 built (the hash covers the AI state; a retry
  builds a fresh world; perception is cheap). A failure later is a regression in the owning task, not something to
  "fix" in the test.
- **The retry scene** (synthetic, both test runs alike): four Syndicate guards 50 units ahead of Konoko with their
  backs to her; 5 ticks after the save, `ai2_attack guard1 0`, `ai2_tripalarm 1` (guard3 is in group 1) and an
  interesting noise of radius 300 at her. At tick 40 the states are exactly Glance, Combat, Glance, Pursuit (by tick
  54 all four fight); that is the moment of the retry.
- **Cost** (`Perception_of_level_2_costs_under_1_ms_per_tick_on_a_box_world`, M1 Max): level 2's 38 AIs around a
  running, shooting Konoko (25 end up fighting, 3 civilians panic): median 0.20 ms per tick (AE 0.205–0.207, vanilla
  0.196–0.198), worst 1.07–1.37 ms. The Perception phase is timed by a test-only `ILevelSystem` added last: it runs at
  the end of the Timer phase and at the end of the Perception phase, so the interval is the input filters plus every
  system's Perception step. The test may use `Stopwatch`; Simulation never does.
- **Determinism** (`Level_1_and_2_state_hash_is_reproducible_with_ais_over_3000_ticks`): level 1 from save point 5 and
  level 2 from its start, scripts running, every placement force-spawned on a flat floor, Konoko invincible running a
  square: equal hashes every tick of 3,000; level 1 ends with 61 AIs (Job 28, Pursuit 1, Combat 30, Panic 2), level 2
  with 39 (Job 34, Combat 5), both sets alike (about 50 s for the test).
- **Frame rate**, windowed `--play --level=N --from-save=K --script-check=10 --settle=300` (scripts and AI running;
  level 1 from save point 5, the warehouse with four enemies; levels 2–4 from 0): AE 119 / 120 / 119 / 120 FPS,
  vanilla 120 / 118 / 120 / 120 (120 Hz display). FPS under 60 caused only by another process's CPU load (a foreign
  `godot … measure_fx_cost.tscn`, or other projects' headless Godot runs) is noted, re-run once and reported; never
  kill such a process (Step 5 records one such case in the range check).
- The docs already carried most as-built notes from Tasks 4–12; this task adds ai.md §2.4 (the whole of 5b-1 in one
  place, with the measurements), the §5/§6 updates, sound.md §10.4 (callouts), a scripted-characters.md note (the
  playthrough and the ai-check's step language), the viewer-checklist section with the user's decision table, and a
  README layout line.

**Files:**
- Modify: `docs/formats/ai.md` (§2.4 as built, §5 unstick set, §6), `docs/formats/scripted-characters.md` (the 5b-1 note after the playthrough's), `docs/formats/sound.md` (§10.4 callouts), `docs/viewer-checklist.md` (+ milestone 5b-1 section), `README.md` (layout)
- Test (modify): `tests/OniNextgen.Formats.Tests/Simulation/CheckpointTests.cs`, `tests/OniNextgen.Formats.Tests/RealDataTests/AiRealDataTests.cs`

**Interfaces:**
- Consumes: everything above; `LevelWorld.StateHash`, `LevelWorld.Add` (a test system), `LevelPhase`, `ILevelSystem`, `JsonCheckpointStore`, `LevelWorldOptions.SavePoint`/`Checkpoints`, `AiSystem.Ais`, `ScriptedBrain.ForcedTarget`, the checks.
- Produces: no new types (the test-only `PerceptionClock` is private to `AiRealDataTests`).

- [ ] **Step 1: Write the tests**

In `tests/OniNextgen.Formats.Tests/Simulation/CheckpointTests.cs`, insert before `    [Fact]` /
`    public void Health_is_scaled_when_the_maximum_differs()`:
```csharp
    /// <summary>
    /// A level with Konoko and four Syndicate guards 50 units ahead, their backs to her (x −60, −20, 20, 60, facing +Z; the
    /// last in alarm group 1), whose
    /// main saves point 1 at tick 30 (from point 0) or restores it, then, 5 ticks on, orders the second guard to attack
    /// her, trips group 1 and makes an interesting noise at her.
    /// </summary>
    private static LevelData AiRetryLevel()
    {
        var guards = new[] { -60f, -20f, 20f, 60f }.Select((x, i) =>
            SpawnTests.Placement((uint)(2 + i), $"guard{i}", x: x) with
            {
                FacingDegrees = 0, Scripts = CharacterScripts.None, AlarmGroups = i == 3 ? 2u : 0u,
            }).ToList();
        string spawns = string.Concat(guards.Select(g => $"ai2_spawn {g.Name}\n"));
        string bsl = "func void main(void)\n{\n" + spawns +
                     "if (save_point eq 1)\n{\nrestore_game\n}\nif (save_point eq 0)\n{\nsleep 30\nsave_game 1 autosave\n}\n" +
                     "sleep 5\nai2_attack guard1 0\nai2_tripalarm 1\nai2_debug_makesound interesting 300\n}";
        return LevelWorlds.Data(new[] { bsl }, placements: new[] { LevelWorlds.Player() }.Concat(guards).ToList(),
            armory: Pistols, sounds: Sounds(), gameSounds: GameSounds(), text: Text());
    }

    [Fact]
    public void Retry_while_ais_pursue_equals_a_fresh_load_at_that_save_point()
    {
        // Review Focus 4: the level saves, then its AIs fight, pursue and glance; a retry from that save point and a fresh
        // load from a copy of the store start every AI at its placement's alert on its job knowing nothing, and stay
        // hash-equal tick for tick.
        var store = new JsonCheckpointStore();
        var first = LevelWorlds.World(AiRetryLevel(), new LevelWorldOptions { Checkpoints = store });
        first.Start();
        first.Scripts.Execute("chr_invincible 0 1");
        for (int i = 0; i < 40; i++) first.Step();   // tick 40: two glance at the noise, one fights, one pursues the alarm
        var states = first.Ai.Ais.Select(a => a.Brain.State).ToList();
        Assert.Equal(new[] { AiState.Glance, AiState.Combat, AiState.Glance, AiState.Pursuit }, states);
        Assert.All(first.Ai.Ais, a => Assert.NotNull(a.Brain.Ai.Knowledge.Top));

        Assert.Equal(1, store.Latest(1));
        var retry = LevelWorlds.World(AiRetryLevel(), new LevelWorldOptions { SavePoint = 1, Checkpoints = store });
        var fresh = LevelWorlds.World(AiRetryLevel(), new LevelWorldOptions { SavePoint = 1, Checkpoints = JsonCheckpointStore.Parse(store.ToJson()) });
        retry.Start();
        fresh.Start();
        retry.Step();
        fresh.Step();
        Assert.Equal(4, retry.Ai.Ais.Count());
        Assert.All(retry.Ai.Ais, a =>
        {
            Assert.Equal((AiState.Job, a.Character.Placement!.InitialAlert, 0), (a.Brain.State, a.Brain.Ai.Alert.Level, a.Brain.Ai.Knowledge.Contacts.Count));
            Assert.Null(a.Brain.ForcedTarget);
        });
        Assert.Equal(fresh.StateHash(), retry.StateHash());
        for (int i = 0; i < 600; i++)
        {
            first.Step();   // the old world goes on beside the retry: nothing of it reaches the new one
            retry.Step();
            fresh.Step();
            Assert.Equal(fresh.StateHash(), retry.StateHash());
        }
        Assert.Contains(AiState.Combat, retry.Ai.Ais.Select(a => a.Brain.State));   // the retry's main alerted them again
        Assert.Equal(0, retry.Log.Errors);
    }
```

In `tests/OniNextgen.Formats.Tests/RealDataTests/AiRealDataTests.cs`, insert before
`    /// <summary>The level's every placement spawned on a flat floor without scripts; the AIs whose alarm groups have <paramref name="group"/>.</summary>`:
```csharp
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_and_2_state_hash_is_reproducible_with_ais_over_3000_ticks()
    {
        // Determinism (spec §3): level 1 from save point 5 and level 2 from its start, scripts running, every placement
        // spawned on a flat floor, Konoko (invincible) running a square through them: two runs hash alike every tick.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            foreach (var (number, savePoint) in new[] { (1, 5), (2, 0) })
            {
                using var level = LevelDataLoader.Load(data, number, armory);
                var (a, b) = (Busy(level, savePoint), Busy(level, savePoint));
                for (int tick = 0; tick < 3000; tick++)
                {
                    foreach (var world in new[] { a, b })
                    {
                        world.PlayerBrain.Input = new PlayerInput(1, 0, tick / 300 * MathF.PI / 2);
                        world.Step();
                    }
                    Assert.Equal(a.StateHash(), b.StateHash());
                }
                var states = a.Ai.Ais.GroupBy(x => x.Brain.State).OrderBy(g => g.Key).Select(g => $"{g.Key}×{g.Count()}");
                output.WriteLine($"{set} level {number}: {a.Ai.Ais.Count()} AIs after 3000 ticks: {string.Join(", ", states)}; hash {a.StateHash():x16}");
                Assert.Equal(0, a.Log.Errors);
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Perception_of_level_2_costs_under_1_ms_per_tick_on_a_box_world()
    {
        // Review Focus 3: all 38 AIs of level 2 on a flat floor around Konoko, who runs a square and fights whoever
        // engages her; the Perception phase (the noise channel's delivery, decay, hits, hearing, vision) is timed from the
        // end of the Timer phase to the end of the Perception phase by a system added last. Median over 600 ticks.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 2, Armory.Load(data));
            var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
            var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { Scripts = false });
            var clock = new PerceptionClock();
            world.Add(clock);
            world.Start();
            world.Player!.Invincible = true;
            foreach (var p in level.Placements.Where(p => !p.IsPlayer)) world.Characters.Spawn(p.Name, force: true);
            for (int tick = 0; tick < 660; tick++)
            {
                world.PlayerBrain.Input = new PlayerInput(1, 0, tick / 120 * MathF.PI / 2, Fire: tick % 90 == 0);
                world.Step();
            }
            var times = clock.Ticks.Skip(60).Order().ToList();   // the first second warms the JIT up
            double median = times[times.Count / 2], worst = times[^1];
            output.WriteLine($"{set}: {world.Ai.Ais.Count()} AIs, perception median {median:0.000} ms, worst {worst:0.000} ms per tick; " +
                             string.Join(", ", world.Ai.Ais.GroupBy(x => x.Brain.State).OrderBy(g => g.Key).Select(g => $"{g.Key}×{g.Count()}")));
            Assert.Equal(38, world.Ai.Ais.Count());
            Assert.True(median < 1, $"{set}: perception median {median:0.000} ms per tick");
        }
    }

    /// <summary>Level <paramref name="level"/> from <paramref name="savePoint"/> with scripts, every placement spawned on a flat floor, Konoko invincible.</summary>
    private static LevelWorld Busy(LevelData level, int savePoint)
    {
        var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
        var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { AutoDismissModals = true, SavePoint = savePoint });
        world.Start();
        world.Player!.Invincible = true;
        foreach (var p in level.Placements.Where(p => !p.IsPlayer)) world.Characters.Spawn(p.Name, force: true);
        return world;
    }

    /// <summary>Times the Perception phase: added last, it runs at the end of the Timer phase and of the Perception phase.</summary>
    private sealed class PerceptionClock : ILevelSystem
    {
        private readonly System.Diagnostics.Stopwatch _watch = new();

        /// <summary>Each tick's Perception phase in milliseconds.</summary>
        public List<double> Ticks { get; } = new();

        public void Register(CommandRegistry commands) { }

        public void Step(LevelPhase phase)
        {
            if (phase == LevelPhase.Timer) _watch.Restart();
            else if (phase == LevelPhase.Perception) Ticks.Add(_watch.Elapsed.TotalMilliseconds);
        }

        public void Hash(StateHasher hasher) { }
    }
```

- [ ] **Step 2: Run the tests**

Run: `dotnet test --filter "FullyQualifiedName~Retry_while_ais_pursue|FullyQualifiedName~reproducible_with_ais|FullyQualifiedName~Perception_of_level_2" --logger "console;verbosity=detailed"`
Expected: PASS: 3 passed (they pin Tasks 5–12; see above), about a minute; among the lines:
```text
 ae level 1: 61 AIs after 3000 ticks: Job×28, Pursuit×1, Combat×30, Panic×2; hash 8d9c2e067b7c6076
 ae level 2: 39 AIs after 3000 ticks: Job×34, Combat×5; hash fbcc0590790262ff
 vanilla level 1: 61 AIs after 3000 ticks: Job×28, Pursuit×1, Combat×30, Panic×2; hash 8d9c2e067b7c6076
 vanilla level 2: 39 AIs after 3000 ticks: Job×34, Combat×5; hash d2c66f5fecc891c2
 ae: 38 AIs, perception median 0.205 ms, worst 1.107 ms per tick; Job×10, Combat×25, Panic×3
 vanilla: 38 AIs, perception median 0.198 ms, worst 1.366 ms per tick; Job×10, Combat×25, Panic×3
```
(the milliseconds vary with the machine; the median must stay under 1).

- [ ] **Step 3: The documentation**

In `docs/formats/ai.md`, insert before `## 3. Jobs and states [L]`:
```markdown
### 2.4 As built: the whole of 5b-1 [L, D]

- **Order.** `LevelPhase.Perception` runs after the input filters (`InputLock`, `ai2_takecontrol`) and before the
  brains think: the noise channel hands over the noises made since the previous Perception phase, then `AiSystem` runs
  each AI as §2.3 says. A noise, hit or shot of tick T is perceived on tick T+1.
- **Sight.** Sight rays use their own triangle set (`ICollisionWorld.CastSight`, Godot physics layer 8): every quad but
  Ghost, StairsUp, StairsDown, Transparent and Invisible ones (collision.md), so glass, broken glass and level 1's
  invisible force-field barriers never block sight, closed door pieces do, characters never do. The eye is the feet +
  the capsule's top − 2 (striker_easy_1 idle: 18.66; its head bone 17.74); the target points are the feet + 2, the
  pelvis and the top − 2, so crouching lowers them. The view axis is the aim while aiming, else the facing.
- **Hearing** (5b-1 only): straight distance to the feet, closed doors on the segment to the eye per their class
  (§2.2); 5b-2 swaps in path distance.
- **Glances and looks turn the body** (no head aim, §9); `ai2_lookatchar` too.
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
  path; the level's own `backup_2` alerts `backup_thug_2`.
```

In `docs/formats/ai.md` §5, replace
```markdown
character avoidance, no path distance for hearing or pursuit limits. The playthrough's unstick set (level 1
`Alarm_Bay4_Striker_1/2`; level 2 `partner_cop_1/2`) is the first test set.
```
with
```markdown
character avoidance, no path distance for hearing or pursuit limits. The playthrough's unstick set (level 1
`Alarm_Bay4_Striker_1/2`; level 2 `partner_cop_1/2`) is the first test set; the ai-check adds level 1
`Bay1_Thug_1 pursuit #1` (a pursuit stopped by a locked door) and level 2 `hall_striker_2 hall_ambush_1 #1`.
```
and in §6 replace the line
`` - `Sound/SoundState.cs`: records audio-radius `SoundEvent`s for "5b hearing" — the wrong source (§2.2).`` with:
```markdown
- `Sound/SoundState.cs`: `Callout` cues for the AIs' lines (§9); the audio-radius `SoundEvent`s are not what AIs hear
  (they use `AiNoiseChannel`, §2.2).
- `Presentation/AwarenessMarks.cs` and the game's `HudMarks`/`AiDebugOverlay`: the "?"/"!" marks over enemies (setting
  `awareness_indicator`) and the F11 / `--ai-debug` overlay (cones, noise rings, alert · state · contact · clock).
- `Level/Playthrough.cs`: the steps `wait aware` and `hold` of the ai-check (§2.4).
```

In `docs/formats/sound.md`, insert before `## 11. What levels 1–2 need [D]`:
```markdown
### 10.4 As built (milestone 5b-1, callouts)

- An AI's vocalisation line (ONCC 0x2B0, chances 0x2BC; ai.md §9) is a `SoundCueKind.Callout` cue from
  `SoundState.Callout(line, at, speaker)`: positional at the speaker, on the dialogue bus, in one voice per speaker in
  the Godot player. It never takes the dialogue slot: a callout due while a script's `sound_dialog_play` line plays is
  skipped, and a script line is never dropped or delayed by a callout.
- Its subtitle is shown like a dialogue line's (for the line's length + 60 ticks) when no dialogue subtitle shows and
  no cutscene runs.
- Level 1's 18 classes name 29 distinct lines, all in its sound library (both sets). Lines said in 5b-1: startle,
  alert, pursue, check body, cower.
```

In `docs/formats/scripted-characters.md`, after the bullet ending
`function) runs its die script on the next tick (Task 30; it was lost before).` (just before `## Spec amendments
(proposed)`), add:
```markdown
- As built (milestone 5b-1): the playthrough is unchanged by perception (both sets reach level 2's opening at tick
  38,801 with the same skips and unsticks, no cheat). The ai-check (ai.md §2.4) uses the same step language with
  `wait aware CHARACTER KEYWORD` and `hold CHARACTER KEYWORD for TICKS`; it keeps guards standing on their job with
  `ai2_setmovementmode c stop` (perception, turns and pursuit errands still run; `ai2_idle` is a stub).
```

Append to `docs/viewer-checklist.md` (after a blank line):
```markdown
# Viewer checklist: milestone 5b-1 (perception, awareness and stealth)

Judgments made by Claude from windowed `--screenshot` runs and the checks, pending user review. Screenshots stay
outside the repository. Rules: docs/formats/ai.md §2–§4 (as built: §2.4).

## Moments
- Awareness marks (Task 12, level 1 with `--ai-debug`): a "?" fades in over a guard that glances at Konoko's sprint,
  then cross-fades to "!" when it fights; none over friends, the dead or during cutscenes; none with
  `awareness_indicator` off.
- AI debug overlay (F11, `--ai-debug`): each AI's central (green) and peripheral (blue) cones at its eye, the noise
  rings of the last second coloured by type, and under the feet `alert · state · top contact strength · clock`; the L
  labels gain the same `ai:` line.
- The ai-check's scenarios (`scripts/ai-check.sh`, ai.md §2.4) pass in both sets, headless and windowed.
- Frame rate after `--settle=300` with scripts and AI running (AE, M1 Max, 120 Hz display): see "Findings".

## Pending the user (needs a person at the keyboard)
- The feel test of level 1 (spec §1 Done-when 5): sneak up behind the warehouse guards walking, then sprint; fight
  next to a closed door with someone behind it, then fire a shot there; let a guard investigate and give up; use the
  bay 4 alarm console; watch the "?"/"!" marks and listen to the callouts. Then level 2's opening rooms.
- Decide whether the marks are too subtle or too loud (`[hud] awareness_indicator`; size and fade are Task 12's).

What you see → where to look:

| Seen in play | Owning task · file · test |
|---|---|
| Noticed through a wall or a closed door by fists, footsteps or a taunt | Task 8 · `Ai/AiHearing.cs` (R-HearingInterim; walls do not block until 5b-2) · `AiHearingTests`, ai-check stage "door" |
| Seen through a wall or a closed door | Task 4/6 · `Domain/LevelCollision.cs` (sight set), `Ai/AiVision.cs` · `SightCastTests`, `AiVisionTests` |
| Not noticed when sprinting right behind a guard | Task 5/9 · `Sound/GameSounds.cs` (footstep AI noise), `Ai/AiBrain.cs` · `AiScenarioTests`, ai-check stage "sprint" |
| Noticed when walking behind a guard | Task 8/9 · `Ai/AiHearing.cs` (6-in-240), ruling "Unimportant noises" · `AiHearingTests`, ai-check stage "sneak" |
| An investigation that walks into a wall forever, or never ends | Task 9 · `Ai/AiBrain.cs`, `Level/ScriptedBrain.cs` (unstick, 600-tick look, decay) · `AiBrainTests`, ai-check stage "the investigation ends" |
| A mark over a friend, a corpse, or during a cutscene | Task 12 · `Presentation/AwarenessMarks.cs`, `game/src/HudMarks.cs` · `AwarenessMarksTests` |
| A callout over a script's dialogue line, or a missing subtitle | Task 10 · `Sound/SoundState.cs` (`Callout`), `Level/TextState.cs` · `AiCalloutTests`, `DialogueTests` |
| A guard startles twice, or turns into a fight without a startle | Task 10 · `Ai/AiBrain.cs` (R-Startle) · `AiStartleTests` |
| An alarm that alerts nobody, or the wrong guards | Task 11 · `Ai/AiSystem.cs` (`TripAlarm`) · `AlarmTests`, `AiRealDataTests` |
| A retry that plays differently from the first try | Task 14 · `LevelWorld.StateHash` · `CheckpointTests.Retry_while_ais_pursue_equals_a_fresh_load_at_that_save_point` |
| FPS < 60 | Task 14 · perception cost · `AiRealDataTests.Perception_of_level_2_costs_under_1_ms_per_tick_on_a_box_world` |

## Findings
- Frame rate, windowed `--play --from-save=K --script-check=10 --settle=300` (scripts and AI running): level 1 (save
  point 5, the warehouse with four enemies) 119/120, level 2 120/118, level 3 119/120, level 4 120/120 FPS (AE/vanilla);
  the ai-check windowed 117–120 FPS. The Perception phase of level 2's 38 AIs takes a median 0.2 ms per tick.
- The ai-check needs level 1's bay 4 alarm to go through the level's own `alarm_trig` cutscene: its strikers ignore
  the player until the cutscene ends (the level's script), so the console's alarm contact on her changes nothing for
  them; level 2's group-1 ambusher likewise ignores the alarm while locked into its ambush path (original).
- Windowed checks (2026-10-24): walk 30 `ok` at 118–121 FPS, duel 12 at 117–120, playthrough 119 (AE) / 115
  (vanilla), script-check level 1 at 120. The range check's ends were 115–120 FPS, but every run's lowest reading
  while 200+ particles lived was 12–25 FPS and one run (AE level 9 w4_psm) stayed under 60 for 120 frames and failed,
  while eight to eleven foreign headless Godot processes of another project each used a full core; re-run, it passed,
  and the pre-5b-1 commit shows the same 12–19 FPS minima under the same load (not a 5b-1 regression). Re-run the range
  check on an idle machine.
```
(The numbers are the ones measured in Step 5; write yours if they differ.)

In `README.md`, in "Layout", replace
`  (shots, impacts, explosions, homing), items, the player and sparring brains (no Godot dependency)` with:
```markdown
  (shots, impacts, explosions, homing), items, the player and sparring brains, the level world that runs the scripts,
  and the enemy AI's perception (vision, the AI-noise channel, knowledge, alert, investigation, alarms; no Godot dependency)
```

- [ ] **Step 4: Run the whole suite and build the game**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then `dotnet build game/OniNextgen.Game.csproj`
Expected: 1372 passed and 213 skipped without the data; 1585 passed and none skipped with it; the game builds with 0
errors and 0 warnings.

- [ ] **Step 5: The final verification (headless and windowed)**

Headless, one after the other, all exit 0:
- `AI_HEADLESS=1 bash scripts/ai-check.sh`: Task 13's lines (level 1 `stages 6/6 finished at tick 6968`, level 2 `4/4`
  at 5711 AE / 5709 vanilla).
- `PLAYTHROUGH_HEADLESS=1 bash scripts/playthrough-check.sh`: both sets `stages 16/16 level 2 opening reached at tick
  38801 errors=0 stubs=cm_jello`.
- `WALK_HEADLESS=1 bash scripts/walk-check.sh` (30 `ok`), `DUEL_HEADLESS=1 bash scripts/duel-check.sh` (12 duel lines),
  `RANGE_HEADLESS=1 bash scripts/range-check.sh` (22 range lines).
- `SCRIPT_HEADLESS=1 bash scripts/script-check.sh`: 28 lines, every level `errors=0`, levels 1 and 2 `stubs=-`, the
  same lines as after Task 13.

Windowed (a display; no mouse capture), all exit 0 with `fps=` 60 or more on every line:
`bash scripts/ai-check.sh` (117–120), `bash scripts/playthrough-check.sh`, `bash scripts/walk-check.sh`,
`bash scripts/duel-check.sh`, `bash scripts/range-check.sh`, `SCRIPT_LEVELS="1 2" bash scripts/script-check.sh`.
Measured: ai-check 117–120, playthrough 119 / 115, walk 30 `ok` at 118–121, duel 12 at 117–120, script-check
level 1 at 120. The range check ended its 22 runs at 115–120 FPS, but under foreign CPU load (eight to eleven headless
Godot processes of another project, each a full core) every run's heavy-fire low was 12–25 FPS and AE level 9 w4_psm
failed once (`15 FPS for 120 frames during heavy fire`); its re-run passed, and the pre-5b-1 commit `46f586b` shows the
same lows under the same load. Run the range check on an idle machine; if it fails only under load, record it as here.

Frame rate of levels 1–4 with scripts and AI (both sets; `ONI_DATA` set to each):
```bash
for spec in "1 5" "2 0" "3 0" "4 0"; do
  set -- $spec
  godot-mono --path game -- --play --level=$1 --from-save=$2 --script-check=10 --settle=300 2>&1 | grep -E '^script level|ERROR'
done
```
Expected: four `script level N SET: … errors=0 … fps=N` lines with N ≥ 60 (measured: AE 119 / 120 / 119 / 120,
vanilla 120 / 118 / 120 / 120). Run it with `bash` (zsh does not split `$spec`). Record the numbers in the viewer
checklist's Findings. FPS < 60 is a failure unless another process's load caused it: then note the process, re-run
once after it ends and report both runs.

- [ ] **Step 6: Commit**

```bash
git add docs/formats/ai.md \
  docs/formats/scripted-characters.md \
  docs/formats/sound.md \
  docs/viewer-checklist.md \
  README.md \
  tests/OniNextgen.Formats.Tests/Simulation/CheckpointTests.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/AiRealDataTests.cs
git commit -m "Milestone 5b-1: perception cost, retry determinism, docs and final verification" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

The user's feel test of level 1 (spec §1 Done-when 5) stays pending: the viewer checklist's milestone 5b-1 section
lists what to try and maps what is seen to the owning task's file and test.

## Done when (spec §6, 5b-1)

*Done when:* stealth scenarios pass on levels 1–2; the enemy in the next room no longer reacts through a closed door to anything but gunfire; checks green; user feel test.
