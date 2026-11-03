# Milestone 5b-4: Gun Combat, Dodging and Alarms Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

> **Status: plan.** Every task has its Files, Interfaces, TDD steps with the tests to write first, the code that makes
> them pass (the load-bearing parts in full; mechanical moves described exactly), the checks and the commit. An
> implementer who has to change an interface or a ruling edits this plan in place and records it under the ruling as
> "Amended in Task N" / "Measured in Task N" (as 5b-3 did).

**Goal:** Armed enemies fight with guns the way the original's did, driven by the original data: every 5 ticks the AI's CMBT profile maps the distance band (short / medium / long, with the retreat variants when the target moves away) to a behaviour — HoldAndFire stands and shoots with 4b's R-AIWeapon aim model (moved unchanged into `GunAi`), FiringCharge runs in firing to 20–80 units, Stare only looks, Melee fights hand to hand. It never fires through a friend or a wall, a startled first shot goes wide, the difficulty's weapon-inaccuracy factor scales its aim, it switches to a nearer or more pressing target, and when it loses sight of you it waits LostContactDelay and pursues from where you actually are. Without a usable gun it rolls GoForGunChance once per combat and runs for a gun lying within reach (and grabs one it runs past by RunPickupChance), else follows its no-gun behaviour (melee / retreat / run for an alarm). Classes dodge projectiles and firing spreads after their DodgeReactFrames (RunAwayDodge steps out of the line, ShootDodge faces the shooter and fires back). Alarm runners ignore distant enemies, fight back when hurt past the damage threshold for the fight timer, then resume their run, re-planning up to three times. The out-of-ammo script runs once. Levels 1–2 stay playable to the end; level 3's opening gunfights work.

**Architecture:** `OniNextgen.Simulation/Ai/Combat/` (flat namespace `OniNextgen.Simulation`) gains `GunAi` (one AI's gun body: R-AIWeapon's distance keeping, aim, shot groups, bursts, reloads, switcher timer and next-to pickup, moved out of `SparringBrain` with its random draws in the same order; plus FiringCharge, Stare, the friend-safe line of fire, the wild first shot and the difficulty factor), `CombatBands` (band with retreat variants), `CombatChoice` (band behaviour + melee switch + no-gun chain → one `CombatMode`), `GunSafety` (the line of fire), `GunSearch` (GoForGunChance, the search, claims, RunPickupChance), `FireDodge` (threats from projectiles and firing spreads, the dodge) and `GunBrain` (an `IBrain` around them for the range check's AI variant). `SparringBrain` keeps its melee part and calls `GunAi` for its armed part (so the 22 range lines stay as they are); `ScriptedBrain`'s combat body (5b-3) becomes: `CombatChoice` picks the mode; Shoot/Charge/Stare go to its `GunAi`, Melee to its `MeleeAi`, GetGun/Retreat/RunForAlarm to errands. `AiBrain` gains target switching, the lost-contact delay with the D9 position, the wild-shot flag and the alarm state's fight-back rules; `AiSystem` feeds it the AI's own damage dealt and taken, the projectiles' alert radius and the out-of-ammo script. Godot only presents: the F11 overlay's gun line and `--range-ai`.

**Tech Stack:** C# 12 / .NET 8 (net8.0, any SDK ≥ 8), xUnit 2.9, Godot 4.7.2 .NET (`godot-mono`), bash 3.2+ (macOS's `/bin/bash`), macOS dev machine (Apple M1 Max, 120 Hz display).

**Spec:** `docs/superpowers/specs/2026-10-23-milestone5b-enemy-ai-design.md` — 5b-4 is the fourth item of §6 ("CMBT bands and behaviours, friend-safe LOS, startle miss, target switching, lost-contact pursuit at current position, no-gun chain (go for gun / melee / retreat / alarm), fire and projectile dodging, alarm state with fight-back rules, out-of-ammo/no-path scripts, R-AIWeapon moved into GunAi unchanged"; Done when: range-check stays green, new gun AI scenarios pass, levels 1–2 playable to the end; the user plays level 1 and 2's opening). §1 (the user's overall decision "original behaviour from the data, fixing obvious flaws", ruling D9 "pursuit starts at your actual position", difficulty Normal with the factors wired, overall Done-when 1–5), §3 (architecture: `Combat/GunAi`, the AI's seeded RNG, the error policy) and §4 (testing) are binding. The facts and rules are in `docs/formats/ai.md` (§1.2 class values: GoForGunChance, RunPickupChance, DeadMakeSureDelay, LostContactDelay, DodgeReactFrames, the dodge flags; §2.3; §3.1 `ai2_doalarm`; §4.1 CMBT bands, behaviours, gun handling, target switching, losing the target, the dead target; §4.3 dodging fire; §4.4 alarms; §4.5 difficulty; §5 the no-path script; §7 R-Combat, R-Dodge, R-Alarm, R-Difficulty; §8 CMBT oracles) and `docs/formats/weapons.md` (§1 ONWC AI firing mode, §6.2 the class skills and targeting, §7 R-AIWeapon, R-AiAimTurn, R-AimPoint: barrel-true aiming is the player's; AI shots still turn to their aim point, R-Reload, R-Magazine, §5.3 pickup rules); particle classes' `AIDodgeRadius` / `AIAlertRadius` in `docs/formats/particles.md` §1. Milestones 4–5b-3 (code: `Fighter`, `Weapon`, `CombatWorld`, `SparringBrain`, `RangeCheck`, `ScriptedBrain`, `AiBrain`, `AiSystem`, `MeleeAi`, `MeleeSwitch`, `NavSystem`/`NavMover`, `Playthrough`; the walk, duel, range, script, playthrough, ai, menu and levels checks) are the base; their principles, layering and error policy apply unchanged.

## Global Constraints

- Work happens on branch `m5b4-guns` in the worktree `~/dev/oni-nextgen-m5b4-guns` (created from main at d8e3a53 or later). No task creates or switches branches.
- Every commit message ends with a blank line and `Co-Authored-By: <the model that writes the commit> <noreply@anthropic.com>`. The shell setup below puts that model's name in `COMMIT_MODEL`; commits use `git commit -m "<subject>" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"`. Stage files with the explicit paths each task lists; never `git add -A` or `git add .`.
- Shell setup for every task. **Run every snippet in this plan with `bash`** (macOS's bash 3.2 is enough):
  ```bash
  cd ~/dev/oni-nextgen-m5b4-guns
  export PATH="$HOME/.dotnet:$PATH" DOTNET_ROOT="$HOME/.dotnet"
  export ONI_DATA_AE="$HOME/dev/oni-legal-data/Oni/AE/GameDataFolder"
  export ONI_DATA_VANILLA="$HOME/dev/oni-legal-data/Oni/GameDataFolder"
  export ONI_REFERENCE="$HOME/dev/oni-legal-data/reference"
  export COMMIT_MODEL="Claude Opus 5.5"   # your own model name: the model that writes the commit
  SHOTS="$HOME/dev/oni-legal-data/screenshots/m5b4"; mkdir -p "$SHOTS"
  SCRATCH="${SCRATCH:-$TMPDIR/m5b4}"; mkdir -p "$SCRATCH"   # logs and settings of your own runs
  ```
  Godot hangs without `DOTNET_ROOT`; always export it. Unit-test runs that must not touch real data use `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`. Any non-batch (windowed, non-check) game run passes `--settings="$SCRATCH/settings.cfg" --save-root="$SCRATCH/saves"`; the user's `~/Library/Application Support/Godot/app_userdata/oni-nextgen` is never touched.
- The project must keep building after every task: `dotnet build game/OniNextgen.Game.csproj` (0 errors) and `dotnet test` (all pass; real-data tests skip without the env vars). Tasks that touch the fighter, `CombatWorld`, a brain, `LevelWorld` or Play run, sequentially: `WALK_HEADLESS=1 bash scripts/walk-check.sh` (30 `ok` lines), `DUEL_HEADLESS=1 bash scripts/duel-check.sh` (12 sparring + 8 AI duel lines), `RANGE_HEADLESS=1 bash scripts/range-check.sh` (22 range lines; from Task 9 also the `range-ai` lines), `SCRIPT_HEADLESS=1 bash scripts/script-check.sh` (every level `errors=0`, only allow-listed stubs), `PLAYTHROUGH_HEADLESS=1 bash scripts/playthrough-check.sh` (both sets green), `AI_HEADLESS=1 bash scripts/ai-check.sh` (both sets; from Task 11 levels 1–3) and `MENU_HEADLESS=1 bash scripts/menu-check.sh`. Tasks 1, 3, 5, 7 and 12 also run `LEVELS_HEADLESS=1 LEVELS_LEVELS="1 2" bash scripts/levels-check.sh` (judged against `scripts/levels/expected.txt`; Task 12 runs every level). All exit 0. After every task that touches `game/` or Simulation, rebuild the game (`dotnet build game/OniNextgen.Game.csproj`) so the user only runs `godot-mono`.
- Layering: `OniNextgen.Formats` references nothing of ours; `OniNextgen.Scripting` nothing; `OniNextgen.Simulation` references Formats and Scripting, never Godot; `game/` references all three. New Simulation files live in `src/OniNextgen.Simulation/Ai/Combat/` with the flat namespace `OniNextgen.Simulation`.
- **Deterministic 60 Hz world.** No wall clock, no unseeded `Random`. A scripted AI's gun, gun-search and dodge draws come from one generator of its own seeded with `AiProfile.Seed ^ ScriptedBrain.GunSeedSalt` (no draw from `AiBrain.Random`, so every 5b-1–5b-3 sequence stays as it is); a `SparringBrain` passes its own generator to its `GunAi` (so its draws keep their order); a `GunBrain` uses its seed. Ties break by `Fighter.Id`, `WorldItem.Id`, particle `Id`. `LevelWorld.StateHash()` covers every `GunAi`, `GunSearch`, `FireDodge`, the alarm fight-back state and the gun claims; it stays the determinism oracle.
- **Never commit** Bungie data (`*.dat`, `*.raw`, `*.sep`, `*.bik`, `*.oni`), OniSplit output, screenshots, decoded profiles or audio, **BSL script text or subtitle text**. Scenario files name only the levels' identifiers (characters, flags, consoles, functions) and coordinates. Tests pin numbers read from the data at run time. Screenshots go to `$SHOTS` outside the repository.
- The leaked Oni engine source is **not available** and is never searched for; where docs cite [L], trust the docs. OniSplit and wiki rules of earlier milestones apply.
- The user's game data is **read-only**.
- Tests: Simulation tests in `tests/OniNextgen.Formats.Tests/Simulation/` (new: `GunAiTests.cs`, `CombatChoiceTests.cs`, `GunSafetyTests.cs`, `TargetSwitchTests.cs`, `GunSearchTests.cs`, `FireDodgeTests.cs`, `AlarmStateTests.cs`); real-data tests use `[RealDataFact(RealData.AeVar, RealData.VanillaVar)]` in `tests/OniNextgen.Formats.Tests/RealDataTests/` (new: `GunScenarioTests.cs`) and run on **both** sets; unit tests use synthetic data only (`CombatDriver`, `CombatAnimations`, `WeaponClasses`, `AiWorlds`, `LevelWorlds`, `NavWorlds`, `MeleeSamples`, plus `AiFights` from Task 3). Statistical tests use fixed seeds and fixed trial counts with ≥ 4 σ tolerances.
- Godot project: `ImplicitUsings` off in `game/` (explicit `using`s), `TreatWarningsAsErrors` off there and on everywhere else; `game/src/ViewerArgs.cs` stays free of Godot types. Windowed screenshots only through the game's `--screenshot` flag. **FPS below 60 after `--settle=300` is a failure** (levels 1–4, scripts and AI running). **Automated runs never capture the mouse.**
- Error policy (spec §3): a CMBT behaviour we do not carry out (the boss behaviours 5–10, 12, 13) warns once per AI (`combat-interim <character> <behaviour>`, `ScriptedBrains.CombatInterims`) and is fought as HoldAndFire (armed) or Melee; nothing in the gun AI throws in Play.
- Leave other processes alone (other Godot runs, fly-castles, measure_fx_cost); kill only processes you started.

## Review Focus

Six input classes the spec implies but no rule-by-rule test covers, most likely first. Each is pinned by a test in the owning task.

1. **The fight changes under the gunman** (its target dies mid-burst, leaves the world, is forgotten, turns friendly; `ai2_attack` names another target; `ai2_passive` / a cutscene's passivity starts mid-burst or mid-reload; it is disarmed or knocked down while aiming; its gun runs dry mid-burst; a retry or checkpoint mid-firefight). Expected: the trigger is released the same tick (no shot after passivity or a target change, the burst's shot group ends), a reload in progress follows R-ReloadCancel, a dead target gets the make-sure shots then the body walk, a disarmed AI enters the no-gun chain on its next check, the hash covers it so a retry equals a fresh load. Task 3, `Passivity_or_a_new_target_mid_burst_releases_the_trigger`; Task 8, `Retry_mid_firefight_equals_a_fresh_load_at_that_save_point`.
2. **Friends and walls in the line of fire** (a friend crossing between the gunman and Konoko; a friend standing beside the line at 3 vs 5 units; a friend crouched below / standing on a crate above the line; a breakable window between them; a closed door; the melee friend wrestling the target). Expected: no pull while a living friend's pelvis lies within 4 units across and 8 up or down of the segment from the muzzle to the aim point, nor while level geometry other than breakable glass stops it; the AI keeps aiming and pulls once the line clears; Konoko herself hit by a friend's punch is no reason to hold. Task 2, `A_friend_in_the_line_of_fire_holds_the_trigger_until_the_line_clears`, `Breakable_glass_does_not_block_the_line_but_a_wall_and_a_closed_door_do`.
3. **No gun, half a gun** (unarmed from the start; empty with spares → reload, without → no-gun chain; a w11-style weapon that never reloads; a dropped gun that is empty and of a kind it has no spares for; two unarmed AIs and one gun; the gun picked up by Konoko while the AI runs to it; a gun beyond 200 units, or behind a locked door with no route; GoForGunChance 0 and 100). Expected: the roll is made once per combat on the AI's own generator; only usable guns within 200 route units count; a gun claimed by another AI is not chased; a gun that is gone or whose route fails ends the run (a route failure logged `nopath … getgun #1`) and the no-gun behaviour follows; nothing loops; the out-of-ammo script runs once. Task 5, `A_vanished_gun_ends_the_run_and_a_claimed_gun_is_not_chased`, `An_empty_gun_without_spares_and_an_unreachable_gun_fall_back_to_the_no_gun_behaviour`, `GunSearchTests.Find_takes_the_nearest_usable_gun_within_200_and_skips_claimed_empty_and_far_ones`.
4. **Bands at their edges** (the target oscillating across the short/medium border; a CMBT 6 charger whose stop distance is drawn below the weapon's minimum; FiringCharge with no route; Stare; a profile with Melee only at short range (CMBT 14) for an armed AI; a target above on stairs; the band table's boss behaviours). Expected: the band is recomputed every 5 ticks with retreat variants only when moving outwards; a charge never closes inside the weapon's minimum distance (stop distance clamped to it); without a route it holds and fires; boss behaviours warn once and hold. Task 3, `Retreat_variants_apply_only_moving_outwards_and_bands_are_rechecked_every_5_ticks`, `A_charge_stops_between_20_and_80_units_and_never_inside_the_weapon_minimum`.
5. **Threats that are not aimed at it** (a projectile flying past at 10 units vs 1 unit; its own and friends' shots; a firing spread pointing at its friend beside it; a stream weapon (w4) held for 30 ticks; a threat that ends before DodgeReactFrames; a dodge into a wall or off a ledge; a dodge while lying, mid-attack or mid-reload). Expected: only hostile projectiles whose path passes within their AIDodgeRadius (+ the AI's radius) within the lookahead, and hostile spreads covering it, count; the dodge starts only after DodgeReactFrames × DodgeTimeScale of continuous threat; its direction is the side away from the line whose ground is walkable (else the other, else none); never while lying, attacking or reloading. Task 6, `Only_hostile_threats_through_its_body_start_a_dodge_after_the_react_frames`, `A_dodge_never_goes_into_a_wall_or_off_a_ledge`.
6. **The alarm run under fire** (shot from beyond 80 units; punched repeatedly for 10 damage at a time; knocked down; the attacker dies or runs off during the fight-back; the route fails once, three times, four times; the console is used by someone else first; a cutscene's passivity mid-run). Expected: hits accumulate per run; at ≥ 30 damage it fights the attacker for 360 ticks, then resumes the run from where it stands; knocked down it gets up and runs on; three path errors re-plan, the fourth gives up (`nopath … alarm <id> #1`); an alarm console no longer ready ends the run; the 1200-tick give-up does not count the fight-back. Task 7, `Damage_past_the_threshold_fights_back_for_the_fight_timer_then_resumes_the_run`, `Three_path_errors_re_plan_and_the_fourth_gives_up`.

## Rulings made while planning (deviations from the spec and its rules, with reasons)

These are decided here so the tasks agree; each implementer confirms them in their build and records any measured deviation under the ruling before changing an interface.

- **Task boundaries (spec §6, 5b-4).** R-AIWeapon moved into `GunAi` unchanged: Task 1. The gun-handling rules (friend-safe line of fire, the wild first shot, the difficulty factor): Task 2. Bands, behaviours and the combat body (`CombatBands`, `CombatChoice`, FiringCharge, Stare, the melee switch as the original asks it): Task 3. Target switching, the lost-contact delay at the current position, make-sure shots: Task 4. The no-gun chain (GoForGunChance, the search, RunPickupChance, Retreat, RunForAlarm, the out-of-ammo script): Task 5. Dodging fire and the projectiles' alert radius: Task 6. The alarm state: Task 7. Determinism, overlay and docs: Task 8. The range check's gun-AI lines: Task 9. The ai-check's gun stages (levels 1–2): Task 10. The level 3 gunfight and the real-data scenario tests: Task 11. Final verification: Task 12. Why: the move first (Task 1 cannot change a check's numbers), pure rules next, behaviour in the game changes from Task 3. Cost if wrong: re-sequencing only.
- **"R-AIWeapon moved into GunAi unchanged" (spec §6).** `GunAi.Hold` is `SparringBrain.Shoot` + `Pull` + `EndGroup` + `Switches` + `Predicted` + `AimPoint`, and `GunAi.PickUpInReach` is `SparringBrain.GetGun`, moved verbatim; the reach test "one of its standing attacks reaches" moves as `GunAi.InAttackReach` (the first moves of the sparring plans: Punch, Kick, PunchForward, KickForward and the crouched KickLow, max reach + `SparringBrain.TargetRadius`, cached per `MovementSet`). `SparringBrain` constructs `new GunAi(GunSettings.Normal, _random)` with **its own generator instance**, so every draw happens in the same order and the 22 range lines, `ArmedSparringBrainTests` and the duel lines print exactly what they print before Task 1 (Task 1 diffs the range-check output). `SparringBrain.AimPoint` stays as a forwarding static (tests and Play call it). Cost if wrong: a refactor diff that changes a number, caught by the diff.
- **Seeds.** `ScriptedBrain` stops using a `SparringBrain` for shooting (its `_fight` keeps only the R-Getup get-up it uses while lying out of a fight). Its `GunAi`, `GunSearch` and `FireDodge` share one generator `new Random(Ai.Profile.Seed ^ GunSeedSalt)` (`GunSeedSalt = 0x5B4C`), built without drawing from `Ai.Random`, so 5b-1–5b-3's glance, callout and melee sequences are untouched. Armed scripted AIs' shots change once (a new generator): Task 3 records the new playthrough and ai-check ticks. Cost if wrong: one constructor.
- **Behaviours of the bands (ai.md §4.1).** HoldAndFire = R-AIWeapon exactly (it keeps the weapon's band [MinShootingDistance/2, MaxShootingDistance or ∞]: closes in beyond it, backs away inside it, fights hand to hand inside it within an attack's reach). FiringCharge = runs at the target firing (pulls as in the band, while it runs: R-FireGate allows it) until a stop distance drawn uniformly from [20, 80] units per charge (a new target or a new entry into a charging band draws again), clamped up to the weapon's minimum (MinShootingDistance/2); there it holds (HoldAndFire). ai.md's "(sometimes holds)" is read as that hold, without a further roll [our reading]. The charge moves by the pursuit errand's route (running) beyond 40 units or without a clear line, else straight; a charge without a route holds where it is (no path error spam: `RouteRetryTicks`). Stare = faces the target, weapon aimed at its predicted chest, never pulls. Melee = the melee body. RunForAlarm (11; unused by the data) = the alarm run (Task 5's RunForAlarm). None (0) = Stare. Boss behaviours (5–10, 12, 13) = HoldAndFire armed, Melee unarmed, with `combat-interim` once (bosses are out of scope, spec §1). Cost if wrong: one switch.
  - *Amended in Task 3:* `ScriptedBrain.Mode` is already the path movement mode, so the combat mode is `ScriptedBrain.FightMode`; `HandToHand` is already the switch's answer, so the method is `FightHandToHand`. Charge's route retry is set only when a route was tried (as written, every waiting tick pushed `_routeAt` forward and it never retried). `FightHandToHand` ends the shot group (a burst cut by melee must not carry over, as `SparringBrain.Decide` did). `Stare` while lying goes to the melee body (it gets it up). `Shoot`/`Charge` check `CanShoot` (a knockdown drops the gun between two checks; `Hold` would dereference null). `brain.Gun`, `Band` and `FightMode` are hashed from Task 3, not Task 8.
- **Bands (ai.md §4.1).** Short below the profile's short range, medium below its medium range, else long; moving outwards from a nearer band gives the retreat variant: short → medium = MediumRetreat, short/medium/MediumRetreat → long = LongRetreat; a retreat band persists while the band does not change and ends when the target comes nearer (`CombatBands.Next`). The original re-evaluates every 5 ticks [L] (`AiBrain.CombatCheckPeriod`); a new target restarts with no previous band. 5b-3's `MeleeSwitch` used the plain bands; now it reads the same band. Cost if wrong: one function.
- **The melee switch as the original asks it (ai.md §4.1 "The combat body": "The original asks the switch of an armed AI only when it stands too close to shoot and of an unarmed one before it looks for a gun [L]; until 5b-4 the switch is asked always").** From Task 3: an AI with a usable gun fights hand to hand only when the band's behaviour is Melee, or when it stands inside the weapon's minimum distance (MinShootingDistance/2) **and** the melee switch says so (else R-AIWeapon backs away or, within an attack's reach, fights hand to hand for the tick, unchanged); an AI without a usable gun asks the switch before the gun search (switch says melee → melee, no search). 5b-3's test `An_armed_guard_shoots_and_switches_to_melee_when_punched` changes accordingly (punched from inside 6 units it fights hand to hand; punched at 8+ units with a pistol it keeps shooting). Consequence for play: an armed thug punched by Konoko standing 8 units away keeps shooting her (original). Cost if wrong: one condition; the feel test judges it.
  - *Amended in Task 3:* the synthetic bodies push apart to about 7 units, so a pistol's 6-unit minimum is not reached there; the test uses a gun with minimum 12. Whether real classes ever get inside a pistol's 6 units is not measured: the feel test judges it.
  - *Amended after the review of Tasks 1–4 (I3, the coordinator's ruling "tooClose uses contact distance"):* `tooClose = distance < max(MinShootingDistance/2, radii + GunAi.ContactMargin)`, margin 1 from the measured separation (7 at contact, at most 7.7 at the next check after a jab from up to 8). Consequence: an armed thug punched at contact fights back; punched from 9–11 units it keeps shooting. If wrong, armed AIs punch slightly too eagerly: one constant.
- **The line of fire (ai.md §4.1 "clear environment LOS and no friend in the line of fire (4-unit radius, 8 high)").** Before every pull and every held burst shot, the segment from the weapon hand's grip point to the pull's aim point must (a) meet no level geometry in `ICollisionWorld.Cast` (shot geometry) except breakable glass (`ParticleWorld.Environment.IsBreakable(hit.Piece)`; ai.md §2.1 "Shooting LOS … treats breakable glass as shoot-through"), repeated past the glass from 0.1 unit behind it, and (b) pass no living fighter friendly to the shooter (`Teams.Friendly`, the same team included; not the shooter, not its target) whose pelvis (`LineOfSight.Pelvis`) lies within 4 units horizontally and 8 units vertically of the segment's closest point [our reading of "4-unit radius, 8 high"]. Blocked: it keeps aiming and does not pull (a held burst is released); no sidestep (none documented). Cost if wrong: two constants.
  - *Amended after the review of Tasks 1–4 (I1, M3):* both the error-free line and the drawn line must be clear: the gate asked only about each tick's new draw passed within a few ticks for a real class. A blocked held shot ends its pull with the class's wait.
- **The wild first shot (ai.md §4.1, weapons.md §6.2: StartleMissAngle × distance, at most StartleMissDistance; NoWildShots skips it).** Due when the AI enters combat within `AiBrain.StartledTicks` of a startle (not a forced target, which never startles) and cleared by its first pull of that combat or by leaving combat; that pull's aim point is moved sideways (across the line of fire, left or right by one draw) by min(StartleMissAngle × distance, StartleMissDistance) units, on top of R-AIWeapon's error. MaxStartleMisses is unused [weapons.md §1]. Cost if wrong: one flag.
  - *Amended after the review of Tasks 1–4 (M1):* armed only when combat is entered from outside it (a switch is no new combat); a gun body's pending flag is dropped for a forced target.
  - *Amended in Task 2:* "distance" is the shooter's ground distance to the aim point, not the hand's (the hand is about 4 units nearer; the test's 15 units at 30). The friend-hold test uses a skill without aim error: by this ruling's own rule the gate judges each pull's aim point, so a striker's miss can clear a friend standing mid-line.
- **Difficulty (ai.md §4.5: AI weapon inaccuracy × 1.2 / 1 / 0.6).** `GunSettings.Difficulty.WeaponInaccuracy` multiplies R-AIWeapon's miss cone angle (BestAimingAngle + the group error) of scripted AIs (`GunSettings(world.Difficulty)`); the emitters' Inaccurate cones (ShootingInaccuracyMultiplier, `Fighter.Inaccuracy`) and the spread width are not scaled [our reading: the factor is the AI's aim]. Sparring partners and range partners play `GunSettings.Normal`. Cost if wrong: one multiplication.
- **Target switching (ai.md §4.1).** Every `CombatCheckPeriod` in combat, unless its target is forced: a living hostile contact of at least its target's priority that is definite (seen) takes over when it is nearer than 0.8 × the target's distance, or when this AI has not damaged its target for 150 ticks of its clock (and the other is nearer than the target) [our reading of "the current one not hit for 150 ticks": hit by this AI]; a character that hit this AI in melee within the last 90 ticks is preferred over both while this AI holds a usable gun ("a gunman that is attacking it in melee is preferred for 90 ticks", read as: a gunman prefers its melee attacker). The switch goes through `AiBrain.EnterCombat` (no startle, no new combat script). Cost if wrong: three constants.
  - *Amended after the review of Tasks 1–4 (M2):* a gunman whose target is its melee attacker of the last 90 ticks stays on it (no flapping with a nearer contact of the same priority).
- **Losing the target (ai.md §4.1, ruling D9).** When the target's contact falls below definite (180 ticks unseen) the AI stays in combat for the class's LostContactDelay (180) ticks — facing the last known position, aiming, not pulling (`AiDecision.Activity` "lost contact") — and if it sees the target again it fights on; else its contact's last known position becomes **the target's actual position at that moment** and it pursues (5b-1's `LostContact`). Another definite contact during the delay is fought at once (as today). "A cloaked target is lost at once" is not built: our fighters have no invisibility yet (cloaks are inventory counts only, R-Inventory) and no level 1–4 enemy faces a cloak; ai.md §4.1 records it as waiting for the cloak effect. Cost if wrong: one timer.
- **The dead target (ai.md §4.1).** 5b-3 faced the body for DeadMakeSureDelay without firing "until 5b-4"; now it **fires** at it (`GunAi.Hold` against the body, the pull's friend and wall rules applied), as the original kept shooting [L]. Cost if wrong: one flag.
  - *Amended in Task 4:* the non-fight path of `ScriptedBrain.Think` ends the shot group except while it makes sure (as written, the group restarted every tick and the class's delays between pulls were lost: pinned by `The_make_sure_shots_keep_the_class_delays_between_pulls`); it also clears the switch target, so a body back in combat chooses its mode at once (as written, a null mode fell through to the melee body for up to 5 ticks). `TargetDied` and `Forget` also clear `LostSince`. A knockdown can leave no weapon: the make-sure asks `CanShoot` first.
- **The no-gun chain (ai.md §4.1).** Without a usable gun (none drawn, or empty without a spare it can reload) and the melee switch not saying melee, the AI rolls GoForGunChance (class) **once per combat** (reset when it leaves combat). Success: the nearest usable weapon lying in the world — `WorldItem` with a weapon, landed, not gone, not claimed by another AI, not empty or reloadable with this AI's spares, not a BarabbasWeapon — within 200 units **by route** (straight distance without navigation) is claimed and run to (errand `getgun`, running), and picked up with the pickup press once in reach (R-Pickup); then it draws and fights by its bands. ai.md writes "30–200 units away"; a lower limit of 30 would leave a gun at its feet unused, an obvious flaw: **ruled: weapons nearer than 30 count too** (one rule to revert). The run is given up (claim released) when the item is gone or taken, the route fails (logged `nopath <character> getgun #1`), or 600 ticks pass (`GunSearch.GiveUpTicks`, ours); then the no-gun behaviour. Failure or no gun: Melee → the melee body; Retreat → runs away (next ruling); RunForAlarm → the alarm run to the nearest alarm console within the CMBT alarm search distance (none: melee). RunPickupChance: an AI without a usable gun that runs (an errand in run mode) rolls it once per weapon item that comes into its pickup reach and on success presses pickup. The 5b-3 interim (`melee-interim`) is removed. Cost if wrong: one component.
  - *Amended in Task 5:* the run ends at `ScriptedBrain.GunArrive` = 6 units (`GoTo` gained `arrive`): the pursuit's 12 stops outside the 8-unit reach, which the plan's code read as a path error. At the gun it presses through `GunAi.PressPickUp`, since `PickUpInReach` returns null with an empty gun in hand and the AI would stand there until the give-up. Lying, `NoGun` goes to the melee body (it gets up, then runs on); as written it would route while on the floor. `EndGunRun` does nothing without a run (it runs on every non-fight tick). Retreat's two positions are hashed. Tests lay the gun down first (`Lying`): the one roll comes on the first tick, while an added gun still falls.
- **Retreat (CMBT 5 Civilian's no-gun behaviour; ai.md "retreat 100–1000 units"; no armed-then-empty enemy of levels 1–4 has it).** Our reading: it runs (errand `retreat`) to the walkable point 100 units directly away from the target (trying the away direction, then ±45°, then ±90°; walkable = `MeleeGround.Walkable` over the leg), again while the target is within the profile's medium range, at most 1000 units in all from where it started retreating; beyond the medium range it faces the target; after the 1000 units, or with no walkable point (cornered), it fights hand to hand. Cost if wrong: one function.
- **Scripts (spec "out-of-ammo/no-path scripts").** The CHAR out-of-ammo script runs once per life, queued like the combat script, the first time the AI's drawn gun is empty without a spare to reload it. **The no-path script is not run:** ai.md §5 records [L] that the original has a runner for it but nothing ever asks for it; the user's ruling is original behaviour, so the spec's mention is read as "decided", not "built". No character of levels 1–4 names either. Cost if wrong: one call.
- **Dodging fire (ai.md §4.3, R-Dodge).** Threats, recomputed every tick for each living, non-passive scripted AI that is not panicking: (a) a live particle whose class has `AIDodgeRadius` > 0, owned by a character hostile to the AI either way (never its own, never a friend's), whose straight path over the next 30 ticks (`FireDodge.LookaheadTicks`, velocity × ticks) passes within AIDodgeRadius + 3 units of the AI's pelvis; (b) a hostile fighter whose weapon is firing (`WeaponPhase.Firing` or `Warmup`) with the AI inside its spread: along the barrel ray within SpreadLength, across it within SpreadWidth/2 + along × SpreadSkew + 3 [our reading of the spread's length/width/skew]. After a threat has lasted DodgeReactFrames × DodgeTimeScale ticks (striker 20, thug 30, comguy 15) the AI dodges once for that threat: **RunAwayDodge** classes roll sideways away from the line (crouch + left/right relative to facing the shooter, if the class has the roll from its state; else a sideways run for 30 ticks), to the side whose ground is walkable (`MeleeGround`), the side away from the line first; **ShootDodge** classes with a usable gun face the shooter and fire at it for 90 ticks (it becomes the preferred target as in target switching), else as RunAwayDodge. **EnableMeleeFireDodge**: such classes also dodge while fighting hand to hand; others not. Never while lying, in an attack or throw of its own, reloading, startled or passive. DodgeWeightScale is read but not applied (no evidence how; recorded, as 5b-3's ThrowDanger). A projectile coming within its class's AIAlertRadius of an AI that perceives its owner gives that AI a danger noise contact once per particle (AI-noise type Danger, at the particle, cause its owner). Cost if wrong: one component.
  - *Measured in Task 6:* **w1 and w2 shots have no AIDodgeRadius or AIAlertRadius**: against the enemies' usual guns only the firing spread is a threat and no projectile alert exists; w3 20/50, w4 20/50, w5 35/20, w6 0/40, w7 20/60, w8 0/50, w9 60/100 (and 40/90), w10 40/60, w11 25/70. The test walks the whole emitter tree (the plan's "first emitter" found nothing). *Amended in Task 6:* a dodge and a shoot-back leave the melee body's fight (its token returned); a deaf AI gets no projectile alert. The synthetic set has no side roll, so the unit tests pin the sideways run; the roll path is reached only by real classes.
- **The alarm state (ai.md §4.4, R-Alarm).** An alarm run (`ai2_doalarm`, FindAlarm, no-gun RunForAlarm) is the Alarm state with its console. New knowledge during it: a hostile farther than the CMBT ignore distance (80) changes only the alert; within it, nothing more [the original turns its head: no head in ours]; nearer than the attack distance (0 in every profile: never) or once the damage taken during this run (melee hits and shots by characters not friendly to it) reaches the damage threshold (30), it fights that attacker (or the nearer of the threats) for the fight timer (360 ticks of its clock), then resumes the run from where it stands (the run's give-up clock, 1200 ticks, is paused while it fights); the damage count restarts. Knocked down, it gets up and runs on. A path error re-plans the run from where it stands, up to 3 times (`ScriptedBrain.AlarmRepaths`); the fourth gives up (logged `nopath <character> alarm <id> #<point>`, back to the job). A console that stops being ready (used, deactivated) ends the run. 5b-1's stand-in ("hurt: combat for good") goes. Cost if wrong: one state.
  - *Amended in Task 7:* no-gun and band RunForAlarm do not start a run again while `AlarmFightUntil` runs (as written, a no-gun alarm runner that fights back would run off the same tick). Tests: `Consoles.Use` is a hold that activates later, so "used" is read after the hold; "used by someone else" uses `Consoles.Activate`.
- **The range check's gun-AI variant (spec Done-when "new gun AI scenarios pass").** Keep the 22 sparring range lines (they pin 4b's firearms mechanics for ten weapons and six levels); add `--range-ai=<class>` (a `GunBrain` partner with the CMBT profile most of the class's armed placements in that level name, and its placed weapon) on levels 1 (`striker_easy_1` w2_sap, CMBT 0), 2 (`striker_easy_1` w2_sap, CMBT 6: charges), 3 (`striker_easy_1` w2_sap, CMBT 2) and 2 (`comguy_1` w2_sap, CMBT 0, ShootDodge): 4 runs × 2 sets = 8 lines with the range pass rules plus: the partner pulled at least 3 times, the behaviours its band table gives at the distances it saw, at least one dodge for a class with a dodge flag. Cost: ~8 headless Godot runs.
- **The playthrough stays green.** Its fights end by `chr_set_health` cheats and Konoko is invincible where it matters; if a leg fails because armed enemies now charge, dodge or fight back during alarm runs, the fixes allowed, in this order, are `console ai2_passive <name> 1` for enemies on legs that test something else, then `console chr_invincible 0 1` around a leg, each commented in `scripts/playthroughs/level1.txt` and recorded here ("Measured in Task N"). The level 2 opening tick (38,894 since 5b-3) may move; record it.
  - *Measured in Tasks 5–8 (one full run at the head):* no cheat needed; ai level 1 7320, level 2 10826, playthrough level 2 opening 38921, unchanged. No check logs activities, so whether a stage saw a `get gun` run is not known; Task 10 tests it.
  - *Measured in Task 3:* no cheat needed; ai level 1 7320, level 2 10826, playthrough level 2 opening 38921: all equal to the Task 1 baseline (their legs and stages do not wait on armed fights; gun stages come in Tasks 10–11).
- **The ai-check grows to level 3.** Levels 1–2 gain gun stages (Task 10), level 3 its opening gunfight from save point 2 (Task 11); new playthrough conditions `wait gun CHARACTER KEYWORD` and `hold CHARACTER friendlyfire none for TICKS`, and `alarm` joins the `wait aware` keywords. Every AI shot that hurts a friend of its shooter is logged `friendlyfire <shooter> <victim>` (`ScriptedBrains.FriendlyFire`) and printed by the ai-check.

## Spec coverage

| Requirement (spec §6 5b-4, §3, §4, §1 Done-when) | Tasks |
|---|---|
| R-AIWeapon moved into GunAi unchanged | 1 |
| Friend-safe LOS | 2, 10, 11 |
| Startle miss | 2 |
| Difficulty accuracy factor (ONGS, ai.md §4.5) | 2, 11 |
| CMBT bands and behaviours | 3, 9 |
| Target switching | 4 |
| Lost-contact pursuit at current position (D9) | 4, 10 |
| No-gun chain: go for gun / melee / retreat / alarm; AI going for dropped guns | 5, 10, 11 |
| Fire and projectile dodging | 6, 9, 11 |
| Alarm state with fight-back rules | 7, 10 |
| Out-of-ammo / no-path scripts | 5 (no-path: ruled not run) |
| Range-check stays green | 1 (diff), every task |
| New gun AI scenarios pass (duel-ai/range line set, ai-check levels 1–2 and 3) | 9, 10, 11 |
| Levels 1–2 playable to the end | 12 (playthrough, levels-check) |
| Determinism (seeded generators, hashed state) | 1, 8 |
| Walk, duel, range, script, playthrough, ai, menu checks green; FPS ≥ 60 levels 1–4 | every task; 12 |
| User feel test (level 1, level 2's opening) | 12 (pending the user) |

## File Structure

```
src/OniNextgen.Simulation/
  Ai/Combat/GunAi.cs                (new) GunSettings, GunAi (R-AIWeapon: Hold, Fire, Stare, Charge stop, PickUpInReach,
                                    Predicted, AimPoint, InAttackReach; wild shot, line-of-fire gate, difficulty)
  Ai/Combat/GunSafety.cs            (new) GunSafety.ClearShot (walls with glass shoot-through, friends' pelvises)
  Ai/Combat/CombatBands.cs          (new) CombatBands.Next (bands with retreat variants)
  Ai/Combat/CombatChoice.cs         (new) CombatMode, CombatChoice.Choose (band behaviour, melee switch, no-gun chain)
  Ai/Combat/GunSearch.cs            (new) GunSearch (GoForGunChance, search by route, claims, RunPickupChance)
  Ai/Combat/FireDodge.cs            (new) FireThreat, FireDodge (threats, react frames, RunAway/ShootDodge)
  Ai/Combat/GunBrain.cs             (new) GunBrain (IBrain for the range check's AI partner)
  Ai/Combat/MeleeSwitch.cs          Says(...) / Band(...) replace Melee(...) and its interim
  Ai/AiBrain.cs                     target switching, lost-contact delay (D9), WildShotDue, Damaged/TookDamage, alarm fight-back
  Ai/AiSystem.cs                    own damage dealt/taken, projectiles' alert radius, out-of-ammo script
  Level/ScriptedBrain.cs            combat body by CombatChoice; GunAi/GunSearch/FireDodge; retreat; alarm re-paths & resume
  Level/ScriptedBrains (same file)  GunClaims, CombatInterims, FriendlyFire log; MeleeInterims removed
  Level/CharacterLabel.cs           gun line
  Level/Playthrough.cs              wait gun …, hold … friendlyfire none, aware keyword alarm
  SparringBrain.cs                  armed part delegates to GunAi
  RangeCheck.cs                     AI partner counts (pulls, behaviours, dodges) and pass rules
game/
  src/ViewerArgs.cs, PlayMode.cs, Main.cs   --range-ai=<class>
  src/AiDebugOverlay.cs                     gun line (through CharacterLabel)
tests/OniNextgen.Formats.Tests/
  Support/AiFights.cs               (new) Brawler/Gunman level worlds (moved from ScriptedBrainTests)
  Simulation/GunAiTests.cs, GunSafetyTests.cs, CombatChoiceTests.cs, TargetSwitchTests.cs, GunSearchTests.cs,
             FireDodgeTests.cs, AlarmStateTests.cs (new); ArmedSparringBrainTests.cs, MeleeSwitchTests.cs,
             ScriptedBrainTests.cs, AiBrainTests.cs, AlarmTests.cs, CheckpointTests.cs, CharacterLabelTests.cs,
             PlaythroughTests.cs, RangeCheckTests.cs (extended)
  RealDataTests/GunScenarioTests.cs (new)
scripts/range-check.sh              range-ai lines (Task 9)
scripts/ai-check.sh, scripts/ai-scenarios/level1.txt, level2.txt, level3.txt (new)
scripts/playthroughs/level1.txt     only if the ruling "The playthrough stays green" needs a cheat
docs/formats/ai.md (§1.2, §3.1, §4.1, §4.3, §4.4, §4.5, §6, §7, §8, §9), weapons.md (§7 R-AIWeapon "as moved"),
docs/viewer-checklist.md (milestone 5b-4 section), README.md (checks, --range-ai)
```

---

### Task 1: R-AIWeapon moved into GunAi, unchanged

Move the sparring brain's armed part (weapons.md §7 R-AIWeapon as implemented in 4b) into a component of its own,
`GunAi`, that both `SparringBrain` and (from Task 3) `ScriptedBrain` drive. Nothing a check prints may change.

**Files:**
- Create: `src/OniNextgen.Simulation/Ai/Combat/GunAi.cs`
- Modify: `src/OniNextgen.Simulation/SparringBrain.cs` (armed part delegates; `AimPoint` forwards)
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/GunAiTests.cs`
- Test (unchanged, must pass): `tests/OniNextgen.Formats.Tests/Simulation/ArmedSparringBrainTests.cs`, `RangeCheckTests.cs`, `SparringBrainTests.cs`

**Interfaces:**
- Consumes: `Fighter` (`Weapon`, `Armed`, `Reloading`, `Inventory.Spares(bool)`, `Setup.Shooter.SkillFor`, `Setup.Shooter.Targeting.PredictAmount`, `Grip()`, `HitSpheres()`, `BearingTo`, `LastFire`, `PickingUp`, `Inaccuracy` (internal set), `Controller`, `World.Settings.ParticleGravity`), `Weapon` (`Class.Data`, `Empty`, `CanReload`, `Phase`, `MaxAimTurn`), `Pickups.Nearest`, `Reactions.StanceOf`, `SparringBrain.TargetRadius`.
- Produces (namespace `OniNextgen.Simulation`):
  - `sealed record GunSettings(DifficultyFactors Difficulty)` with `static readonly GunSettings Normal`.
  - `sealed class GunAi` — `const int BurstShotDelay = 15, MaxBurst = 3`; `GunAi(GunSettings settings, Random random)`; `GunSettings Settings`; `string Activity`; `bool Switching(int tick)`; `CombatIntent? Hold(Fighter self, Fighter target, int tick)` (R-AIWeapon; null = fight hand to hand this tick); `CombatIntent? PickUpInReach(CombatWorld world, Fighter self)` (unarmed next to a gun: a press, then a release; null: nothing to pick up); `void EndGroup()`; `void Hash(StateHasher h)`; `static bool InAttackReach(Fighter self, float distance)`; `static Vector3 Predicted(Fighter self, Fighter target, Weapon weapon)`; `static Vector3 AimPoint(Fighter self, Fighter target, Weapon weapon, OnccWeaponSkill skill, float error, Random random)`.
  - `SparringBrain.BurstShotDelay`, `SparringBrain.MaxBurst` stay as `=> GunAi.…` constants (`public const int BurstShotDelay = GunAi.BurstShotDelay;`), `SparringBrain.AimPoint(...)` forwards to `GunAi.AimPoint`.

- [ ] **Step 1: Record the baseline the move must keep**

```bash
RANGE_HEADLESS=1 bash scripts/range-check.sh > "$SCRATCH/range-before.txt"
DUEL_HEADLESS=1 bash scripts/duel-check.sh > "$SCRATCH/duel-before.txt"
AI_HEADLESS=1 bash scripts/ai-check.sh > "$SCRATCH/ai-before.txt"
PLAYTHROUGH_HEADLESS=1 bash scripts/playthrough-check.sh > "$SCRATCH/playthrough-before.txt"
grep -c '' "$SCRATCH/range-before.txt"; grep -E 'ai level|playthrough level' "$SCRATCH"/ai-before.txt "$SCRATCH"/playthrough-before.txt
```
Expected: each exits 0; 22 range lines; the ai and playthrough lines' stages and ticks (write them into this plan's
Task 1 notes as "Baseline": they are the numbers Task 3 re-measures).

> **Baseline (measured in Task 1, main 71298e1, both sets alike):** range 22 lines; duel 12 sparring + 8 AI lines;
> ai level 1 stages 12/12 finished at tick 7320, level 2 stages 6/6 at tick 10826; playthrough level 1 stages 16/16,
> level 2 opening reached at tick 38921 (not 38,894: main moved since 5b-3), errors=0 everywhere.

- [ ] **Step 2: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/GunAiTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using T = OniNextgen.Formats.Templates.AnimationType;
using W = OniNextgen.Formats.Templates.WeaponFlags;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// The gun body (weapons.md §7 R-AIWeapon, moved from the sparring brain in 5b-4 Task 1; ai.md §4.1 gun handling):
/// on Konoko's synthetic armed set.
/// </summary>
public class GunAiTests
{
    /// <summary>striker_easy_1's w1 skill without recoil compensation: error 0.4, decay 0.4, ×3, 30–45 ticks.</summary>
    internal static readonly OnccWeaponSkill Striker = new(0, 0, 0.4f, 0.4f, 3, 30, 45);

    /// <summary>A brain that is nothing but a gun body: the next-to pickup, then <see cref="GunAi.Hold"/> against the nearest hostile.</summary>
    internal sealed class BareGun(GunAi gun) : IBrain
    {
        public GunAi Gun { get; } = gun;

        public CombatIntent Think(CombatWorld world, Fighter self)
        {
            if (Gun.PickUpInReach(world, self) is { } pickUp) return pickUp;
            var target = world.Fighters.Where(f => f != self && f.Alive && Teams.Hostile(self.Team, f.Team))
                .OrderBy(f => Vector2.Distance(self.Ground, f.Ground)).ThenBy(f => f.Id).FirstOrDefault();
            if (target is null) return CombatIntent.None;
            return Gun.Hold(self, target, world.Tick) ?? CombatIntent.None;
        }
    }

    /// <summary>
    /// Konoko (unarmed, standing) at the origin facing +Z and a Syndicate shooter <paramref name="distance"/> ahead facing
    /// her with <paramref name="weapon"/> (infinite ammo), the class skill <paramref name="skill"/> for its skill index,
    /// driven by <paramref name="brain"/>.
    /// </summary>
    internal static (CombatDriver D, Fighter K, Fighter P) Range(WeaponClass weapon, float distance, IBrain brain,
        OnccWeaponSkill? skill = null, bool infinite = true)
    {
        var d = new CombatDriver(null, null, WeaponClasses.Library());
        var k = d.Add(Vector3.Zero, 0, setup: CombatDriver.KonokoArmed);
        var skills = ShooterStats.Default.WeaponSkills.ToArray();
        if (skill is not null) skills[weapon.Data.FiringModes[0].SkillIndex] = skill;
        var setup = new FighterSetup
        {
            Name = "shooter", Moves = CombatAnimations.KonokoArmed(), Shape = StickHitShape.Instance,
            Shooter = ShooterStats.Default with { WeaponSkills = skills },
        };
        var p = d.Add(new Vector3(0, 0, distance), MathF.PI, team: Teams.Syndicate, setup: setup);
        p.Arm(new Weapon(weapon, weapon.Data.MaxShots, infinite));
        p.Brain = brain;
        return (d, k, p);
    }

    [Fact]
    public void The_gun_body_pulls_on_the_same_ticks_with_the_same_aim_points_as_the_sparring_brain()
    {
        // The move is unchanged (ruling "R-AIWeapon moved into GunAi unchanged"): a sparring partner (seed 3) and a bare
        // gun body on a generator seeded 3 do the same thing tick for tick, a w2-like SMG in bursts at 100 units.
        var (d1, _, p1) = Range(WeaponClasses.Smg(), 100, new SparringBrain(new SparringSettings { Aggression = 1, Seed = 3 }), Striker);
        var (d2, _, p2) = Range(WeaponClasses.Smg(), 100, new BareGun(new GunAi(GunSettings.Normal, new Random(3))), Striker);
        int pulls = 0;
        for (int i = 0; i < 900; i++)
        {
            d1.Run(1);
            d2.Run(1);
            Assert.Equal(p1.Intent.Fire, p2.Intent.Fire);
            Assert.Equal(p1.Intent.AimPoint, p2.Intent.AimPoint);
            Assert.Equal(p1.Intent.Move, p2.Intent.Move);
            if (p1.Intent.Fire) pulls++;
        }
        Assert.True(pulls > 20, $"{pulls} firing ticks");
        Assert.Equal(p1.Weapon!.ShotsFired, p2.Weapon!.ShotsFired);
    }

    [Fact]
    public void Hold_is_null_where_the_sparring_brain_fought_hand_to_hand()
    {
        // Inside the minimum distance (pistol: 6) within an attack's reach; empty without a spare; the switcher's timer.
        var gun = new GunAi(GunSettings.Normal, new Random(1));
        var (d, k, p) = Range(WeaponClasses.Pistol(), 5, IdleBrain.Instance);
        d.Run(1);
        Assert.True(GunAi.InAttackReach(p, 5));
        Assert.Null(gun.Hold(p, k, d.World.Tick));
        (d, k, p) = Range(WeaponClasses.Pistol(), 100, IdleBrain.Instance, infinite: false);
        p.Arm(new Weapon(WeaponClasses.Pistol(), 0));
        Assert.Null(gun.Hold(p, k, d.World.Tick));
        p.Inventory.Clips = 1;
        Assert.True(gun.Hold(p, k, d.World.Tick) is { Reload: true });
        Assert.Equal("reload", gun.Activity);
        Assert.False(GunAi.InAttackReach(p, 100));
    }

    [Fact]
    public void Aim_point_forwards_unchanged()
    {
        var (d, k, p) = Range(WeaponClasses.Pistol(), 100, IdleBrain.Instance);
        d.Run(5);
        var skill = new OnccWeaponSkill(0, 0.02f, 0.4f, 0.4f, 1, 10, 20);
        Assert.Equal(SparringBrain.AimPoint(p, k, p.Weapon!, skill, 0.05f, new Random(9)),
            GunAi.AimPoint(p, k, p.Weapon!, skill, 0.05f, new Random(9)));
        Assert.Equal(15, GunAi.BurstShotDelay);
        Assert.Equal(3, GunAi.MaxBurst);
    }
}
```
- [ ] **Step 3: Run them to see them fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter FullyQualifiedName~GunAiTests`
Expected: build error `The type or namespace name 'GunAi' could not be found`.

- [ ] **Step 4: Create `GunAi.cs` by moving the code**

Create `src/OniNextgen.Simulation/Ai/Combat/GunAi.cs`. Its body is `SparringBrain`'s `Shoot` (renamed `Hold`, the
`distance` computed inside: `Vector2.Distance(self.Ground, target.Ground)`), `Pull`, `EndGroup`, `Switches`,
`GetGun` (renamed `PickUpInReach`), `Predicted` and `AimPoint`, **verbatim**, with their fields (`_nextPull`,
`_burstShots`, `_burstFired`, `_switchUntil`, `_firing`, `_reloadPressed`, `_pickUpPressed`, `_error`,
`_groupTarget`) and the constants `BurstShotDelay`, `MaxBurst`; `_random` is the constructor's generator. The
only replacement is the hand-to-hand reach test inside the minimum distance, which read the sparring plans:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Simulation;

/// <summary>The gun body's settings: the difficulty column whose weapon-inaccuracy factor scales its aim (ai.md §4.5).</summary>
public sealed record GunSettings(DifficultyFactors Difficulty)
{
    public static readonly GunSettings Normal = new(DifficultyFactors.Normal);
}

/// <summary>
/// One AI's gun body (weapons.md §7 R-AIWeapon, moved unchanged from the sparring brain in 5b-4; ai.md §4.1): with a
/// drawn weapon it keeps the weapon's shooting band (closes in beyond its maximum, sprinting 60 units further out; backs
/// away inside half its minimum, or fights hand to hand there when one of its standing attacks reaches), aims at the
/// opponent's chest where it will be when the shot arrives, misses by its class's skill (BestAimingAngle + a shot-group
/// error that shrinks by ShotGroupDecay per pull, plus the fire spread's width), pulls in bursts of 1–3 for automatic
/// weapons with a short shot delay and waits Min–MaxShotDelay between pulls, reloads when empty with a spare, and leaves
/// the opponent to the melee body for a switcher weapon's fight timer. Unarmed next to a gun it picks it up. Its draws
/// come from the generator its owner gives it (a sparring brain's own, so the 4b numbers stay).
/// </summary>
public sealed class GunAi
{
    /// <summary>Automatic weapons whose shot delay is at most this (w1, w2, w4) fire bursts of 1 to <see cref="MaxBurst"/> shots per pull.</summary>
    public const int BurstShotDelay = 15;

    public const int MaxBurst = 3;

    /// <summary>The first moves of the sparring plans: their reach is what "one of its standing attacks reaches" means.</summary>
    private static readonly T[] FirstMoves = { T.Punch, T.Kick, T.PunchForward, T.KickForward, T.KickLow };

    private static readonly Dictionary<MovementSet, float> Reach = new();

    private readonly Random _random;
    private int _nextPull, _burstShots, _burstFired, _switchUntil;
    private bool _firing, _reloadPressed, _pickUpPressed;
    private float _error;
    private Fighter? _groupTarget;

    public GunAi(GunSettings settings, Random random)
    {
        Settings = settings;
        _random = random;
    }

    public GunSettings Settings { get; }

    /// <summary>What it is doing, for the overlay: <c>aim</c>, <c>fire</c>, <c>reload</c>, <c>keep distance</c>, <c>close in</c>, <c>get gun</c>.</summary>
    public string Activity { get; private set; } = "idle";

    /// <summary>A switcher weapon's fight timer runs: the opponent is the melee body's.</summary>
    public bool Switching(int tick) => tick < _switchUntil;

    /// <summary>
    /// Whether one of the standing attacks of <paramref name="self"/>'s class reaches <paramref name="distance"/>: the
    /// largest max reach of Punch, Kick, PunchForward, KickForward and KickLow from standing (combat varient) +
    /// <see cref="SparringBrain.TargetRadius"/>, as the sparring plans judged it.
    /// </summary>
    public static bool InAttackReach(Fighter self, float distance)
    {
        float reach;
        lock (Reach)
        {
            if (!Reach.TryGetValue(self.Moves, out reach))
            {
                reach = 0;
                foreach (var type in FirstMoves)
                {
                    var c = self.Moves.Candidates(S.Standing, type, AnimationVarient.Combat);
                    if (c.Count > 0) reach = MathF.Max(reach, c[0].Animation.MaxReach + SparringBrain.TargetRadius);
                }
                Reach[self.Moves] = reach;
            }
        }
        return reach > 0 && distance <= reach;
    }

    // Hold (was SparringBrain.Shoot): `if (Options(self).Any(o => o.Reach > 0 && distance <= o.Reach)) return null;`
    // becomes `if (InAttackReach(self, distance)) return null;` — every other line as it was.
    // Pull, EndGroup (public now), Switches, PickUpInReach (was GetGun), Predicted (public static), AimPoint: verbatim.

    public void Hash(StateHasher h)
    {
        h.Add(_nextPull);
        h.Add(_burstShots);
        h.Add(_burstFired);
        h.Add(_switchUntil);
        h.Add((_firing ? 1 : 0) | (_reloadPressed ? 2 : 0) | (_pickUpPressed ? 4 : 0));
        h.Add(_error);
        h.Add(_groupTarget?.Id ?? -1);
    }
}
```
(`InAttackReach` equals the old test: every sparring plan's reach is its first move's max reach + 3, and a single
Punch, Kick, PunchForward, KickForward or crouched KickLow plan exists whenever its first move does, so "any plan
reaches" = "the largest first-move reach reaches".)

- [ ] **Step 5: Delegate from `SparringBrain`**

In `src/OniNextgen.Simulation/SparringBrain.cs`: remove the moved members and fields; add
`private readonly GunAi _gun;` built in the constructor right after `_random` (`_gun = new GunAi(GunSettings.Normal, _random);`);
keep `public const int BurstShotDelay = GunAi.BurstShotDelay;` and `public const int MaxBurst = GunAi.MaxBurst;`;
`AimPoint` becomes `public static Vector3 AimPoint(Fighter self, Fighter target, Weapon weapon, OnccWeaponSkill skill, float error, Random random) => GunAi.AimPoint(self, target, weapon, skill, error, random);`.
The call sites:
```csharp
    public CombatIntent Think(CombatWorld world, Fighter self)
    {
        var intent = Decide(world, self);
        if (self.Armed && _gun.Switching(world.Tick)) Activity = "melee (switcher)";
        return intent;
    }
```
In `ThinkArmed`: `EndGroup()` → `_gun.EndGroup()`; `return Shoot(...)` →
```csharp
        var shot = _gun.Hold(self, target, world.Tick);
        if (shot is not null) Activity = _gun.Activity;
        return shot;
```
In `Decide`: `if (!Settings.Passive && GetGun(world, self) is { } pickUp) return pickUp;` →
```csharp
        if (!Settings.Passive && _gun.PickUpInReach(world, self) is { } pickUp)
        {
            Activity = _gun.Activity;
            return pickUp;
        }
```
`if (self.Armed && Shoot(self, target, distance, tick) is { } shot) return shot;` →
```csharp
        if (self.Armed && _gun.Hold(self, target, tick) is { } shot)
        {
            Activity = _gun.Activity;
            return shot;
        }
```
and the `EndGroup();` that follows → `_gun.EndGroup();`; `GetUp`'s `EndGroup()` calls → `_gun.EndGroup()`. The class
summary keeps its text and adds "its armed part is a <see cref="GunAi"/> on the same generator (5b-4)".

- [ ] **Step 6: Run the tests**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`
Expected: all pass, 3 more than before (GunAiTests), `ArmedSparringBrainTests` (10) and `RangeCheckTests` unchanged and green.

- [ ] **Step 7: The checks print what they printed**

```bash
dotnet build game/OniNextgen.Game.csproj
RANGE_HEADLESS=1 bash scripts/range-check.sh > "$SCRATCH/range-after.txt"
DUEL_HEADLESS=1 bash scripts/duel-check.sh > "$SCRATCH/duel-after.txt"
diff "$SCRATCH/range-before.txt" "$SCRATCH/range-after.txt" && diff "$SCRATCH/duel-before.txt" "$SCRATCH/duel-after.txt" && echo SAME
```
Expected: `SAME` (headless lines carry no FPS). Then the remaining checks of Global Constraints (walk, script,
playthrough, ai, menu; levels-check levels 1–2): exit 0, the ai and playthrough lines equal Step 1's (`ScriptedBrain`
still shoots through `SparringBrain.ThinkArmed`, which now calls the same code).

- [ ] **Step 8: Commit**

```bash
git add src/OniNextgen.Simulation/Ai/Combat/GunAi.cs src/OniNextgen.Simulation/SparringBrain.cs \
  tests/OniNextgen.Formats.Tests/Simulation/GunAiTests.cs docs/superpowers/plans/2026-11-03-milestone5b4-guns-alarms.md
git commit -m "5b-4 Task 1: R-AIWeapon moved into GunAi unchanged" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 2: The line of fire, the wild first shot and the difficulty factor

The three gun-handling rules of ai.md §4.1 that sit between "aim" and "pull": no pull through a friend or a wall
(glass is shot through), a startled first shot that goes wide, and the ONGS weapon-inaccuracy factor on the aim.

**Files:**
- Create: `src/OniNextgen.Simulation/Ai/Combat/GunSafety.cs`
- Modify: `src/OniNextgen.Simulation/Ai/Combat/GunAi.cs` (`LineOfFire`, `WildShotDue`, `AimPoint`'s inaccuracy, `Pulls`)
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/GunSafetyTests.cs`; extend `GunAiTests.cs`

**Interfaces:**
- Consumes: `ICollisionWorld.Cast`, `SurfaceHit.Piece`, `ParticleWorld.Environment` (`IEnvironmentDamage.IsBreakable(PieceKey)`), `LineOfSight.Pelvis`, `Teams.Friendly`, `OnccTargeting.StartleMissAngle/StartleMissDistance`, `OnwcFiringMode.NoWildShots`, `DifficultyFactors.WeaponInaccuracy`.
- Produces:
  - `static class GunSafety` — `const float FriendRadius = 4, FriendHeight = 8, GlassStep = 0.1f`; `static bool ClearShot(CombatWorld world, Fighter self, Fighter? target, Vector3 from, Vector3 to, out Fighter? friend)` (true: nothing stops the shot; `friend`: the friend in the way, null for a wall); `static Fighter? FriendInLine(CombatWorld world, Fighter self, Fighter? target, Vector3 from, Vector3 to)`; `static bool WallInLine(CombatWorld world, Vector3 from, Vector3 to)`.
  - `GunAi`: `Func<CombatWorld, Fighter, Fighter, Vector3, bool>? LineOfFire { get; set; }` (null: no gate — sparring and range partners keep 4b's behaviour; scripted AIs and `GunBrain` set `GunSafety.ClearShot`); `bool WildShotDue { get; set; }` (set by the owner; cleared at the first pull); `int Pulls { get; }` (pulls since construction); `int Blocked { get; }` (ticks a pull waited on the line of fire); `CombatWorld? World { get; set; }` (the world the gate asks; set by the owner); `static Vector3 AimPoint(Fighter self, Fighter target, Weapon weapon, OnccWeaponSkill skill, float error, Random random, float inaccuracy = 1)` (the miss cone angle × `inaccuracy`); `static Vector3 WildPoint(Fighter self, Vector3 aim, OnccTargeting targeting, Random random)`.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/GunSafetyTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The line of fire (ai.md §4.1; ruling "The line of fire"): walls, glass and friends.</summary>
public class GunSafetyTests
{
    private static (CombatDriver D, Fighter Shooter, Fighter Target) Pair(BoxCollisionWorld? level = null)
    {
        var d = new CombatDriver(level, null, WeaponClasses.Library());
        var target = d.Add(Vector3.Zero, 0, team: Teams.Konoko, setup: CombatDriver.KonokoArmed);
        var shooter = d.Add(new Vector3(0, 0, 100), MathF.PI, team: Teams.Syndicate, setup: CombatDriver.KonokoArmed);
        d.Run(1);
        return (d, shooter, target);
    }

    private static Vector3 Chest(Fighter f) => LineOfSight.Pelvis(f) + new Vector3(0, 4, 0);

    [Fact]
    public void A_friend_in_the_line_of_fire_holds_the_trigger_until_the_line_clears()
    {
        var (d, shooter, target) = Pair();
        var from = shooter.Grip().Translation;
        Assert.True(GunSafety.ClearShot(d.World, shooter, target, from, Chest(target), out var none));
        Assert.Null(none);
        var friend = d.Add(new Vector3(3, 0, 50), 0, team: Teams.Syndicate, setup: CombatDriver.KonokoArmed);
        d.Run(1);
        Assert.False(GunSafety.ClearShot(d.World, shooter, target, from, Chest(target), out var inWay));
        Assert.Same(friend, inWay);
        friend.Controller.Teleport(new Vector3(5, 0, 50));          // 5 units across: clear
        d.Run(1);
        Assert.True(GunSafety.ClearShot(d.World, shooter, target, from, Chest(target), out _));
        friend.Controller.Teleport(new Vector3(0, 0, 120));         // behind the shooter: clear
        d.Run(1);
        Assert.True(GunSafety.ClearShot(d.World, shooter, target, from, Chest(target), out _));
        // A neutral or hostile character in the line is no friend: the original holds only for friends.
        var other = d.Add(new Vector3(0, 0, 50), 0, team: Teams.Konoko, setup: CombatDriver.KonokoArmed);
        d.Run(1);
        Assert.True(GunSafety.ClearShot(d.World, shooter, target, from, Chest(target), out _));
        Assert.Equal(4f, GunSafety.FriendRadius);
        Assert.Equal(8f, GunSafety.FriendHeight);
    }

    [Fact]
    public void A_friend_far_below_or_above_the_line_does_not_hold_it()
    {
        var (d, shooter, target) = Pair();
        var friend = d.Add(new Vector3(0, -12, 50), 0, team: Teams.Syndicate, setup: CombatDriver.KonokoArmed);
        d.Run(1);
        var from = shooter.Grip().Translation;
        Assert.Null(GunSafety.FriendInLine(d.World, shooter, target, from, Chest(target)));
        friend.Controller.Teleport(new Vector3(0, 0, 50));
        d.Run(1);
        Assert.Same(friend, GunSafety.FriendInLine(d.World, shooter, target, from, Chest(target)));
    }

    [Fact]
    public void Breakable_glass_does_not_block_the_line_but_a_wall_and_a_closed_door_do()
    {
        var wall = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 49), new Vector3(50, 60, 51));
        var (d, shooter, target) = Pair(wall);
        Assert.False(GunSafety.ClearShot(d.World, shooter, target, shooter.Grip().Translation, Chest(target), out var friend));
        Assert.Null(friend);
        // The same slab as a breakable pane: the environment says it is glass, so the shot goes through; as a door
        // piece (not breakable) it blocks like the wall.
        var pane = new PieceKey(PieceKind.Glass, 7);
        var glass = BoxCollisionWorld.Flat().AddPiece(pane, new Box(new Vector3(-50, 0, 49), new Vector3(50, 60, 51)));
        (d, shooter, target) = Pair(glass);
        d.World.Particles.Environment = new Breakable(pane);
        Assert.True(GunSafety.ClearShot(d.World, shooter, target, shooter.Grip().Translation, Chest(target), out _));
        var door = new PieceKey(PieceKind.Door, 3);
        var shut = BoxCollisionWorld.Flat().AddPiece(door, new Box(new Vector3(-50, 0, 49), new Vector3(50, 60, 51)));
        (d, shooter, target) = Pair(shut);
        d.World.Particles.Environment = new Breakable(pane);
        Assert.False(GunSafety.ClearShot(d.World, shooter, target, shooter.Grip().Translation, Chest(target), out _));
    }

    /// <summary>An environment whose only breakable piece is <paramref name="pane"/>; damage does nothing.</summary>
    private sealed class Breakable(PieceKey pane) : IEnvironmentDamage
    {
        public bool IsBreakable(PieceKey piece) => piece == pane;
        public void Damage(PieceKey piece, Vector3 point, Vector3 direction) { }
        public void Blast(Vector3 center, float radius) { }
    }
}
```
(`BoxCollisionWorld.AddPiece(PieceKey, params Box[])` makes boxes that collide while the piece is solid and report the
piece in `SurfaceHit.Piece`; pieces start solid.)

Append to `GunAiTests.cs`:
```csharp
    [Fact]
    public void A_friend_in_the_line_holds_a_scripted_gun_and_it_fires_once_clear()
    {
        var gun = new GunAi(GunSettings.Normal, new Random(5)) { LineOfFire = GunSafety.ClearShot };
        var (d, k, p) = Range(WeaponClasses.Pistol(), 100, new BareGun(gun), Striker);
        gun.World = d.World;
        var friend = d.Add(new Vector3(0, 0, 50), 0, team: Teams.Syndicate, setup: CombatDriver.KonokoArmed);
        d.Run(300);
        Assert.Equal(0, p.Weapon!.ShotsFired);
        Assert.True(gun.Blocked > 200, $"blocked {gun.Blocked}");
        Assert.Equal("aim", gun.Activity);
        friend.Controller.Teleport(new Vector3(30, 0, 50));
        d.Run(120);
        Assert.True(p.Weapon.ShotsFired > 0);
    }

    [Fact]
    public void The_wild_first_shot_misses_by_the_startle_distance_and_only_once()
    {
        // StartleMissAngle 0.5 × distance, at most StartleMissDistance 25 (Konoko's targeting, ShooterStats.Default).
        var quiet = WeaponClasses.Make("pistol", 10, W.Automatic,
            new[] { WeaponClasses.Slot("pistol_e01", 3.37f, usedAmmo: 1, shotDelay: 12, triggeredBy: 0) },
            mode: WeaponClasses.Mode(spreadWidth: 0, maxInaccuracy: 0));
        var gun = new GunAi(GunSettings.Normal, new Random(5)) { WildShotDue = true };
        var (d, k, p) = Range(quiet, 30, new BareGun(gun), ShooterStats.NeutralSkill);
        var misses = new List<float>();
        bool held = false;
        d.Run(400, _ =>
        {
            if (p.Intent.Fire && !held) misses.Add(Vector3.Distance(p.Intent.AimPoint!.Value, GunAi.Predicted(p, k, p.Weapon!)));
            held = p.Intent.Fire;
        });
        Assert.True(misses.Count >= 3);
        Assert.InRange(misses[0], 0.5f * 30 - 1, 0.5f * 30 + 1);   // min(0.5 × 30, 25) = 15
        Assert.All(misses.Skip(1), m => Assert.True(m < 0.01f, $"miss {m}"));
        Assert.False(gun.WildShotDue);
        // Far away the miss is capped at 25; a NoWildShots mode never misses wide.
        var far = GunAi.WildPoint(p, Vector3.Zero + new Vector3(0, 0, -200), ShooterStats.Default.Targeting, new Random(1));
        Assert.InRange(Vector3.Distance(far, new Vector3(0, 0, -200)), 24.9f, 25.1f);
    }

    [Fact]
    public void The_difficulty_scales_the_miss_cone()
    {
        // Easy 1.2, Normal 1, Hard 0.6 (ONGS, ai.md §4.5): the same draws miss 1.2× / 0.6× as far, angle for angle.
        var (d, k, p) = Range(WeaponClasses.Pistol(), 200, IdleBrain.Instance);
        d.Run(1);
        var skill = new OnccWeaponSkill(0, 0.05f, 0, 0, 1, 10, 20);
        var quiet = WeaponClasses.Make("q", 10, W.Automatic,
            new[] { WeaponClasses.Slot("q_e01", 3.37f, usedAmmo: 1, shotDelay: 12, triggeredBy: 0) }, mode: WeaponClasses.Mode(spreadWidth: 0));
        p.Arm(new Weapon(quiet, 10));
        var centre = GunAi.Predicted(p, k, p.Weapon!);
        float Miss(float f) => Vector3.Distance(centre, GunAi.AimPoint(p, k, p.Weapon!, skill, 0, new Random(4), f));
        float normal = Miss(1);
        Assert.True(normal > 1);
        Assert.InRange(Miss(1.2f) / normal, 1.19f, 1.21f);
        Assert.InRange(Miss(0.6f) / normal, 0.59f, 0.61f);
        Assert.Equal(normal, Vector3.Distance(centre, SparringBrain.AimPoint(p, k, p.Weapon!, skill, 0, new Random(4))), 4);
    }
```
(The miss is `range × tan(angle × factor)`; at these small angles the ratio is the factor within 1 %.)

- [ ] **Step 2: Run them to see them fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~GunSafetyTests|FullyQualifiedName~GunAiTests"`
Expected: build errors (`GunSafety`, `LineOfFire`, `WildShotDue`, `WildPoint`, the `AimPoint` overload are missing).

- [ ] **Step 3: Write `GunSafety`**

```csharp
using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>
/// The AI's line of fire (ai.md §4.1 [L]; ruling "The line of fire"): before it pulls, the segment from its weapon hand
/// to its aim point must meet no level geometry but breakable glass (shooting treats glass as shoot-through, ai.md
/// §2.1) and pass no living friend of the shooter: one whose pelvis lies within <see cref="FriendRadius"/> units across
/// and <see cref="FriendHeight"/> up or down of the segment's nearest point (our reading of "4-unit radius, 8 high").
/// The shooter and its target are never in the way of themselves.
/// </summary>
public static class GunSafety
{
    public const float FriendRadius = 4, FriendHeight = 8;

    /// <summary>A cast that met glass goes on from this far behind it.</summary>
    public const float GlassStep = 0.1f;

    public static bool ClearShot(CombatWorld world, Fighter self, Fighter? target, Vector3 from, Vector3 to, out Fighter? friend)
    {
        friend = null;
        if (WallInLine(world, from, to)) return false;
        friend = FriendInLine(world, self, target, from, to);
        return friend is null;
    }

    /// <summary>The overload <see cref="GunAi.LineOfFire"/> takes.</summary>
    public static bool ClearShot(CombatWorld world, Fighter self, Fighter target, Vector3 to) =>
        ClearShot(world, self, target, self.Grip().Translation, to, out _);

    public static bool WallInLine(CombatWorld world, Vector3 from, Vector3 to)
    {
        var at = from;
        for (int i = 0; i < 8; i++)   // at most 8 panes in a row
        {
            if (world.Level.Cast(at, to) is not { } hit) return false;
            if (hit.Piece is not { } piece || world.Particles.Environment?.IsBreakable(piece) != true) return true;
            var d = to - at;
            float length = d.Length();
            if (length < 1e-3f) return false;
            at = hit.Point + d / length * GlassStep;
        }
        return true;
    }

    public static Fighter? FriendInLine(CombatWorld world, Fighter self, Fighter? target, Vector3 from, Vector3 to)
    {
        var line = to - from;
        float lengthSq = line.LengthSquared();
        Fighter? best = null;
        float bestT = float.MaxValue;
        foreach (var f in world.Fighters)
        {
            if (f == self || f == target || !f.Alive || !Teams.Friendly(self.Team, f.Team)) continue;
            var p = LineOfSight.Pelvis(f);
            float t = lengthSq < 1e-6f ? 0 : Math.Clamp(Vector3.Dot(p - from, line) / lengthSq, 0, 1);
            var near = from + line * t;
            var off = p - near;
            if (MathF.Abs(off.Y) > FriendHeight || new Vector2(off.X, off.Z).Length() > FriendRadius) continue;
            if (t < bestT || t == bestT && f.Id < best!.Id) (best, bestT) = (f, t);
        }
        return best;
    }
}
```
`Teams.Friendly` counts the same team and Switzerland as friends (`Teams.Of`), so a Syndicate gunman also holds for a
Switzerland character in its line (level 3's bomb-squad TCTF).

- [ ] **Step 4: The gate, the wild shot and the factor in `GunAi`**

In `GunAi`: add
```csharp
    /// <summary>The line-of-fire gate (null: none, 4b's sparring behaviour): asked with the pull's aim point before every pull and held shot.</summary>
    public Func<CombatWorld, Fighter, Fighter, Vector3, bool>? LineOfFire { get; set; }

    /// <summary>The world <see cref="LineOfFire"/> asks (set by the owner with the gate).</summary>
    public CombatWorld? World { get; set; }

    /// <summary>The next pull is the startled wild shot (ai.md §4.1; set by the owner, cleared by that pull).</summary>
    public bool WildShotDue { get; set; }

    /// <summary>Trigger pulls so far; ticks a pull waited on the line of fire.</summary>
    public int Pulls { get; private set; }
    public int Blocked { get; private set; }

    /// <summary>
    /// The wild shot (ai.md §4.1, weapons.md §6.2): <paramref name="aim"/> moved across the line of fire, left or right by
    /// one draw, by min(StartleMissAngle × distance, StartleMissDistance) units.
    /// </summary>
    public static Vector3 WildPoint(Fighter self, Vector3 aim, OnccTargeting targeting, Random random)
    {
        var from = self.Grip().Translation;
        var line = aim - from;
        float range = line.Length();
        if (range < 1e-4f) return aim;
        var side = Vector3.Cross(Vector3.UnitY, line / range);
        side = side.LengthSquared() > 1e-8f ? Vector3.Normalize(side) : Vector3.UnitX;
        float miss = MathF.Min(targeting.StartleMissAngle * range, targeting.StartleMissDistance);
        return aim + side * (random.Next(2) == 0 ? -miss : miss);
    }
```
`AimPoint` gains the parameter `float inaccuracy = 1` and its miss line becomes
`float miss = range * MathF.Tan(Math.Clamp((skill.BestAimingAngle + error) * inaccuracy, 0, 1.5f));` (with 1 the
value is the old one). In `Pull`, both `AimPoint(self, target, weapon, skill, _error, _random)` calls pass
`Settings.Difficulty.WeaponInaccuracy`, and every return that sets `Fire = true` goes through one helper:
```csharp
    /// <summary>A pull's (or held shot's) intent: the aim point (wild once when due), or a release when the line of fire is not clear.</summary>
    private CombatIntent Trigger(Fighter self, Fighter target, Weapon weapon, OnccWeaponSkill skill, OnwcFiringMode mode, CombatIntent aim, bool first)
    {
        var point = AimPoint(self, target, weapon, skill, _error, _random, Settings.Difficulty.WeaponInaccuracy);
        if (first && WildShotDue && !mode.NoWildShots) point = WildPoint(self, point, self.Setup.Shooter.Targeting, _random);
        if (LineOfFire is { } gate && World is { } world && !gate(world, self, target, point))
        {
            Blocked++;
            _firing = false;   // a held burst is released; the next pull waits for a clear line
            Activity = "aim";
            return aim;
        }
        if (first)
        {
            Pulls++;
            WildShotDue = false;
        }
        Activity = "fire";
        return aim with { Fire = true, AimPoint = point };
    }
```
`Pull`'s held-burst return becomes `return Trigger(self, target, weapon, skill, mode, aim, first: false);`, and its new
pull (after `_burstShots`, `_burstFired = 0`, `_firing = true`) becomes `return Trigger(..., first: true);`. Without
a gate and with `WildShotDue` false the draws and intents are exactly Task 1's (the factor is 1 for every sparring
partner), so `The_gun_body_pulls_on_the_same_ticks…` stays green. `Hash` adds `Pulls`, `Blocked`, `WildShotDue`.

- [ ] **Step 5: Run the tests**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`
Expected: all pass (3 + 3 new); `ArmedSparringBrainTests` unchanged.

- [ ] **Step 6: Checks**

Build the game; run the range, duel and walk checks. Expected: range and duel output equal to Task 1's
(`diff` against `$SCRATCH/range-after.txt` / `duel-after.txt`: no gate and no factor on sparring partners). Nothing
else is wired yet (scripted AIs still shoot through `SparringBrain.ThinkArmed`).

- [ ] **Step 7: Commit**

```bash
git add src/OniNextgen.Simulation/Ai/Combat/GunSafety.cs src/OniNextgen.Simulation/Ai/Combat/GunAi.cs \
  tests/OniNextgen.Formats.Tests/Simulation/GunSafetyTests.cs tests/OniNextgen.Formats.Tests/Simulation/GunAiTests.cs
git commit -m "5b-4 Task 2: The line of fire, the wild first shot and the difficulty factor" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 3: CMBT bands and behaviours: the gunman's combat body

Every 5 ticks the AI's CMBT profile picks the band (with retreat variants) and its behaviour; HoldAndFire shoots by
R-AIWeapon, FiringCharge runs in firing, Stare looks, Melee fights hand to hand; the melee switch is asked the way
the original asks it. `ScriptedBrain` shoots with its own `GunAi` (Task 1–2) instead of a sparring brain.

**Files:**
- Create: `src/OniNextgen.Simulation/Ai/Combat/CombatBands.cs`, `src/OniNextgen.Simulation/Ai/Combat/CombatChoice.cs`, `tests/OniNextgen.Formats.Tests/Support/AiFights.cs`, `tests/OniNextgen.Formats.Tests/Simulation/CombatChoiceTests.cs`
- Modify: `src/OniNextgen.Simulation/Ai/Combat/MeleeSwitch.cs` (`Says`, `Melee` removed), `src/OniNextgen.Simulation/Ai/Combat/GunAi.cs` (`Fire`, `Stare`, `BeginCharge`, `ChargeStop`), `src/OniNextgen.Simulation/Ai/AiBrain.cs` (`WildShotDue`), `src/OniNextgen.Simulation/Level/ScriptedBrain.cs` (combat body; `ScriptedBrains.CombatInterims`), `tests/OniNextgen.Formats.Tests/Simulation/MeleeSwitchTests.cs`, `ScriptedBrainTests.cs` (Brawler/Jab moved to `AiFights`; the punched test rewritten; new tests), `AiStartleTests.cs` (+1), `GunAiTests.cs` (+2), `docs/formats/ai.md` (§4.1 "The combat body" as built 5b-4)

**Interfaces:**
- Consumes: `CombatProfile.Behavior(CombatRange)`, `CombatProfile.ShortRange/MediumRange/MeleeOverride/NoGun`, `OnwcFiringMode.MinShootingDistance`, `AiBrain.SincePunched`, `AiBrain.CombatCheckPeriod`, the 5b-3 hand-to-hand path of `ScriptedBrain.Fight`.
- Produces:
  - `static class CombatBands` — `static CombatRange Plain(CombatProfile combat, float distance)`; `static CombatRange Next(CombatProfile combat, float distance, CombatRange? previous)`.
  - `enum CombatMode { Shoot, Charge, Stare, Melee, NoGun, RunForAlarm }`; `static class CombatChoice` — `static CombatMode Choose(CombatProfile combat, CombatRange band, bool usableGun, bool tooClose, int ticksSincePunched, out string? interim)` (interim: the behaviour's name for the boss behaviours, else null).
  - `MeleeSwitch.Says(CombatProfile combat, CombatRange band, int ticksSincePunched)` (the switch alone; `PunchedTicks`, `RouteBeyond`, `UsableGun` stay; `Melee(...)` is removed).
  - `GunAi`: `const float ChargeMin = 20, ChargeMax = 80`; `float ChargeStop { get; }`; `float BeginCharge(Fighter self)` (draws the stop, clamped up to the weapon's MinShootingDistance/2); `CombatIntent? Fire(Fighter self, Fighter target, int tick)` (Hold without the distance keeping); `CombatIntent Stare(Fighter self, Fighter target)`.
  - `AiBrain.WildShotDue { get; set; }` (set entering combat within `StartledTicks` of a startle, not for a forced target; cleared leaving combat).
  - `ScriptedBrain`: `const int GunSeedSalt = 0x5B4C`; `GunAi Gun { get; }`; `CombatRange? Band { get; }`; `CombatMode? Mode { get; }` (null outside combat); activities `fight <name>` (shooting), `charge <name>`, `stare <name>`, `close in <name>`, `fight <name> · <melee>`; `ScriptedBrains.CombatInterims` (`combat-interim <character> <behaviour>`, once per character; `MeleeInterims` stays until Task 5).
  - `AiFights` (tests): `static readonly MeleeProfile Brawl`; `Brawler(MeleeProfile? profile, Vector3 at, BoxCollisionWorld? collision = null, CombatProfile? combat = null, FighterSetup? setup = null, ParticleLibrary? particles = null, LevelNavigation? navigation = null, bool forced = true)`; `Gunman(CombatProfile combat, Vector3 at, WeaponClass? weapon = null, bool infinite = true, int spares = 0, MeleeProfile? melee = null, BoxCollisionWorld? collision = null, LevelNavigation? navigation = null, bool forced = true)`; `Jab(LevelWorld world, Fighter guard, float distance = 8)`; `Run(LevelWorld world, int ticks)`; `RunUntil(LevelWorld world, Func<bool> done, int limit = 3000)`.

- [ ] **Step 1: Move the level-world fight helpers to `AiFights`**

Create `tests/OniNextgen.Formats.Tests/Support/AiFights.cs` with `ScriptedBrainTests`'s `Brawl`, `Brawler` and
`Jab` moved verbatim (made `internal static`), `Run`/`RunUntil` copied from `ScriptedBrainTests`, `Brawler` gaining
`bool forced = true` (false: the script spawns the guard without `ai2_attack guard 0`; it must see her itself) and
`Jab` gaining `float distance = 8` (Konoko `distance` units in front of the guard), plus:
```csharp
    /// <summary>
    /// <see cref="Brawler"/> with an armed guard: CMBT 0 = <paramref name="combat"/>, Konoko's armed set, the weapon library,
    /// armed after the start with <paramref name="weapon"/> (default <see cref="WeaponClasses.Pistol"/>; full, infinite unless
    /// told) and <paramref name="spares"/> clips and cells.
    /// </summary>
    internal static (LevelWorld World, Fighter Guard, ScriptedBrain Brain) Gunman(CombatProfile combat, Vector3 at,
        WeaponClass? weapon = null, bool infinite = true, int spares = 0, MeleeProfile? melee = null,
        BoxCollisionWorld? collision = null, LevelNavigation? navigation = null, bool forced = true)
    {
        var (world, guard, brain) = Brawler(melee ?? Brawl, at, collision, combat with { Id = 0 }, CombatDriver.KonokoArmed,
            WeaponClasses.Library(), navigation, forced);
        var w = weapon ?? WeaponClasses.Pistol();
        guard.Arm(new Weapon(w, w.Data.MaxShots, infinite));
        guard.Inventory.Clips = guard.Inventory.Cells = spares;
        return (world, guard, brain);
    }
```
`ScriptedBrainTests` uses `AiFights.Brawler`, `AiFights.Jab`, `AiFights.Brawl` (its own copies are deleted). Run
`env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter FullyQualifiedName~ScriptedBrainTests`:
all pass (a pure move).

- [ ] **Step 2: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/CombatChoiceTests.cs`:
```csharp
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using B = OniNextgen.Formats.Templates.CombatBehavior;
using R = OniNextgen.Formats.Templates.CombatRange;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>CMBT bands and behaviours (ai.md §4.1; rulings "Bands", "Behaviours of the bands", "The melee switch as the original asks it").</summary>
public class CombatChoiceTests
{
    /// <summary>Short 40, medium 120, the behaviours in stored order (long, medium, short, medium retreat, long retreat).</summary>
    internal static CombatProfile Profile(B l, B m, B s, B mr, B lr, MeleeOverride when = MeleeOverride.None,
        NoGunBehavior noGun = NoGunBehavior.Melee) =>
        CombatProfile.BuiltIn with { Behaviors = new[] { l, m, s, mr, lr }, ShortRange = 40, MediumRange = 120, MeleeOverride = when, NoGun = noGun };

    /// <summary>CMBT 0 Stand_and_Fire, 6 Pursuit and 14 Alarm Guard as ai.md §4.1 / §8 give them.</summary>
    internal static readonly CombatProfile StandAndFire = Profile(B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, MeleeOverride.IfPunched);
    internal static readonly CombatProfile Pursuit = Profile(B.FiringCharge, B.FiringCharge, B.HoldAndFire, B.FiringCharge, B.FiringCharge);
    internal static readonly CombatProfile AlarmGuard = Profile(B.FiringCharge, B.HoldAndFire, B.Melee, B.HoldAndFire, B.FiringCharge);

    [Fact]
    public void Retreat_variants_apply_only_moving_outwards_and_bands_are_rechecked_every_5_ticks()
    {
        var p = StandAndFire;
        Assert.Equal(R.ShortRange, CombatBands.Next(p, 39.9f, null));
        Assert.Equal(R.MediumRange, CombatBands.Next(p, 40, null));
        Assert.Equal(R.MediumRange, CombatBands.Next(p, 119.9f, null));
        Assert.Equal(R.LongRange, CombatBands.Next(p, 120, null));
        Assert.Equal(R.MediumRetreat, CombatBands.Next(p, 60, R.ShortRange));
        Assert.Equal(R.MediumRetreat, CombatBands.Next(p, 60, R.MediumRetreat));
        Assert.Equal(R.LongRetreat, CombatBands.Next(p, 200, R.ShortRange));
        Assert.Equal(R.LongRetreat, CombatBands.Next(p, 200, R.MediumRange));
        Assert.Equal(R.LongRetreat, CombatBands.Next(p, 200, R.MediumRetreat));
        Assert.Equal(R.LongRetreat, CombatBands.Next(p, 200, R.LongRetreat));
        Assert.Equal(R.LongRange, CombatBands.Next(p, 200, R.LongRange));
        Assert.Equal(R.MediumRange, CombatBands.Next(p, 60, R.LongRetreat));    // coming nearer ends the retreat
        Assert.Equal(R.MediumRange, CombatBands.Next(p, 60, R.LongRange));
        Assert.Equal(R.ShortRange, CombatBands.Next(p, 30, R.MediumRetreat));
        Assert.Equal(AiBrain.CombatCheckPeriod, 5);
    }

    [Fact]
    public void The_band_behaviour_picks_the_mode_for_an_armed_ai()
    {
        int never = int.MaxValue;
        Assert.Equal(CombatMode.Shoot, CombatChoice.Choose(StandAndFire, R.LongRange, true, false, never, out var interim));
        Assert.Null(interim);
        Assert.Equal(CombatMode.Charge, CombatChoice.Choose(Pursuit, R.LongRange, true, false, never, out _));
        Assert.Equal(CombatMode.Shoot, CombatChoice.Choose(Pursuit, R.ShortRange, true, false, never, out _));
        Assert.Equal(CombatMode.Charge, CombatChoice.Choose(Pursuit, R.LongRetreat, true, false, never, out _));
        Assert.Equal(CombatMode.Melee, CombatChoice.Choose(AlarmGuard, R.ShortRange, true, false, never, out _));
        var stare = Profile(B.Stare, B.Stare, B.Stare, B.Stare, B.Stare);
        Assert.Equal(CombatMode.Stare, CombatChoice.Choose(stare, R.MediumRange, true, false, never, out _));
        var none = Profile(B.None, B.None, B.None, B.None, B.None);
        Assert.Equal(CombatMode.Stare, CombatChoice.Choose(none, R.MediumRange, true, false, never, out _));
        var alarm = Profile(B.RunForAlarm, B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, B.HoldAndFire);
        Assert.Equal(CombatMode.RunForAlarm, CombatChoice.Choose(alarm, R.LongRange, true, false, never, out _));
        var boss = Profile(B.BarabasShoot, B.BarabasShoot, B.BarabasMelee, B.BarabasShoot, B.BarabasShoot);
        Assert.Equal(CombatMode.Shoot, CombatChoice.Choose(boss, R.LongRange, true, false, never, out interim));
        Assert.Equal("BarabasShoot", interim);
        Assert.Equal(CombatMode.Melee, CombatChoice.Choose(boss, R.ShortRange, false, false, never, out interim));
        Assert.Equal("BarabasMelee", interim);
    }

    [Fact]
    public void An_armed_ai_asks_the_melee_switch_only_when_too_close_to_shoot()
    {
        // [L] the original asks it of an armed AI only when it stands too close to shoot.
        Assert.Equal(CombatMode.Shoot, CombatChoice.Choose(StandAndFire, R.ShortRange, true, tooClose: false, 0, out _));
        Assert.Equal(CombatMode.Melee, CombatChoice.Choose(StandAndFire, R.ShortRange, true, tooClose: true, 0, out _));
        Assert.Equal(CombatMode.Shoot, CombatChoice.Choose(StandAndFire, R.ShortRange, true, tooClose: true, MeleeSwitch.PunchedTicks, out _));
        var always = Profile(B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, MeleeOverride.AlwaysMelee);
        Assert.Equal(CombatMode.Shoot, CombatChoice.Choose(always, R.LongRange, true, false, int.MaxValue, out _));
        Assert.Equal(CombatMode.Melee, CombatChoice.Choose(always, R.LongRange, true, true, int.MaxValue, out _));
    }

    [Fact]
    public void An_ai_without_a_usable_gun_asks_the_switch_first_then_goes_to_its_no_gun_behaviour()
    {
        Assert.Equal(CombatMode.Melee, CombatChoice.Choose(StandAndFire, R.LongRange, false, false, 10, out _));      // punched
        Assert.Equal(CombatMode.NoGun, CombatChoice.Choose(StandAndFire, R.LongRange, false, false, int.MaxValue, out _));
        var retreat = Profile(B.Stare, B.Stare, B.Stare, B.Stare, B.Stare, noGun: NoGunBehavior.Retreat);
        Assert.Equal(CombatMode.NoGun, CombatChoice.Choose(retreat, R.ShortRange, false, false, int.MaxValue, out _));
        Assert.Equal(CombatMode.Melee, CombatChoice.Choose(AlarmGuard, R.ShortRange, false, false, int.MaxValue, out _)); // the band says Melee
        Assert.True(MeleeSwitch.Says(StandAndFire, R.LongRange, 0));
        Assert.False(MeleeSwitch.Says(StandAndFire, R.LongRange, 240));
        Assert.True(MeleeSwitch.Says(Profile(B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, MeleeOverride.MediumRange), R.MediumRetreat, int.MaxValue));
        Assert.False(MeleeSwitch.Says(Profile(B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, B.HoldAndFire, MeleeOverride.IfAttackOpportunity), R.ShortRange, 0));
    }
}
```

Append to `GunAiTests.cs`:
```csharp
    [Fact]
    public void A_charge_stops_between_20_and_80_units_and_never_inside_the_weapon_minimum()
    {
        var (d, k, p) = Range(WeaponClasses.Pistol(), 200, IdleBrain.Instance);
        var gun = new GunAi(GunSettings.Normal, new Random(11));
        var stops = Enumerable.Range(0, 400).Select(_ => gun.BeginCharge(p)).ToList();
        Assert.All(stops, s => Assert.InRange(s, GunAi.ChargeMin, GunAi.ChargeMax));
        Assert.True(stops.Min() < 25 && stops.Max() > 75, $"{stops.Min()}–{stops.Max()}");
        Assert.Equal(stops[^1], gun.ChargeStop);
        // A weapon whose minimum (half its MinShootingDistance) is beyond the draw: the stop is the minimum.
        var w9 = WeaponClasses.Make("cannon", 6, W.TwoHanded | W.Automatic,
            new[] { WeaponClasses.Slot("cannon_e01", 3.37f, usedAmmo: 1, shotDelay: 60, triggeredBy: 0) },
            mode: WeaponClasses.Mode(minDistance: 180));
        p.Arm(new Weapon(w9, 6));
        Assert.All(Enumerable.Range(0, 50).Select(_ => gun.BeginCharge(p)), s => Assert.InRange(s, 90, 90));
    }

    [Fact]
    public void Stare_aims_and_never_pulls_and_fire_pulls_without_keeping_distance()
    {
        var gun = new GunAi(GunSettings.Normal, new Random(2));
        var (d, k, p) = Range(WeaponClasses.Pistol(), 1000, IdleBrain.Instance);   // beyond w1's 900: Hold closes in
        d.Run(1);
        var stare = gun.Stare(p, k);
        Assert.False(stare.Fire);
        Assert.NotNull(stare.AimPoint);
        Assert.Equal(Vector2.Zero, stare.Move.Direction);
        Assert.Equal("stare", gun.Activity);
        Assert.True(gun.Hold(p, k, d.World.Tick)!.Value.Move.Moving);   // R-AIWeapon: close in
        var fire = gun.Fire(p, k, d.World.Tick)!.Value;                   // Fire: no movement, a pull
        Assert.False(fire.Move.Moving);
        Assert.True(fire.Fire);
    }
```

Append to `tests/OniNextgen.Formats.Tests/Simulation/AiStartleTests.cs`:
```csharp
    [Fact]
    public void A_startle_into_combat_makes_the_first_shot_wild_and_a_forced_target_does_not()
    {
        var (brain, guard, konoko, _) = AiBrainTests.Setup(AiBrainTests.Profile(CharacterAlert.Low));
        brain.CanPlay = _ => true;
        brain.Body = guard;
        brain.Tick();
        brain.See(konoko, Sighting.Sight, true);
        Assert.Equal(AiState.Combat, brain.State);
        Assert.True(brain.WildShotDue);
        var (forced, _, her, _) = AiBrainTests.Setup(AiBrainTests.Profile(CharacterAlert.Low));
        forced.CanPlay = _ => true;
        forced.Tick();
        forced.Force(her);
        Assert.False(forced.WildShotDue);
    }
```

Append to `ScriptedBrainTests.cs` (and replace `An_armed_guard_shoots_and_switches_to_melee_when_punched`):
```csharp
    [Fact]
    public void An_armed_guard_shoots_and_switches_to_melee_when_punched_inside_the_weapon_minimum()
    {
        // Ruling "The melee switch as the original asks it": CMBT 0 (melee if punched) with a pistol (minimum 6 units).
        // A jab from 8 units: it keeps shooting. A jab from 4 units: hand to hand for 240 ticks, then it shoots again.
        var combat = CombatProfile.BuiltIn with { MeleeOverride = MeleeOverride.IfPunched };
        var (world, guard, brain) = AiFights.Gunman(combat, new Vector3(0, 0, 100));
        AiFights.Run(world, 120);
        Assert.Equal("fight konoko", brain.Activity);
        Assert.Equal(CombatMode.Shoot, brain.Mode);
        Assert.True(guard.Weapon!.ShotsFired > 0);
        Assert.True(Punch(world, guard, 8), "a jab from 8 units should land");
        AiFights.Run(world, AiBrain.CombatCheckPeriod + 1);
        Assert.False(brain.HandToHand);
        Assert.True(Punch(world, guard, 4), "a jab from 4 units should land");
        AiFights.Run(world, AiBrain.CombatCheckPeriod + 1);
        Assert.True(brain.HandToHand);
        Assert.Equal(CombatMode.Melee, brain.Mode);
        AiFights.RunUntil(world, () => !brain.HandToHand, MeleeSwitch.PunchedTicks + 2 * AiBrain.CombatCheckPeriod);
        Assert.InRange(brain.Ai.SincePunched, MeleeSwitch.PunchedTicks, MeleeSwitch.PunchedTicks + AiBrain.CombatCheckPeriod);
    }

    /// <summary>Konoko jabs the guard from <paramref name="distance"/> units until one lands (six tries); true when it did.</summary>
    private static bool Punch(LevelWorld world, Fighter guard, float distance)
    {
        for (int i = 0; i < 6; i++)
        {
            AiFights.Jab(world, guard, distance);
            for (int t = 0; t < 40; t++)
            {
                world.Step();
                if (world.Combat.Hits.Any(h => h.Attacker == world.Player && h.Victim == guard && h.Damage > 0)) return true;
            }
        }
        return false;
    }

    [Fact]
    public void A_charging_guard_runs_in_firing_and_holds_between_20_and_80_units()
    {
        var (world, guard, brain) = AiFights.Gunman(CombatChoiceTests.Pursuit, new Vector3(0, 0, 300));
        world.Step();
        Assert.Equal(CombatRange.LongRange, brain.Band);
        Assert.Equal(CombatMode.Charge, brain.Mode);
        bool fired = false, charged = false;
        AiFights.RunUntil(world, () =>
        {
            fired |= guard.Intent.Fire && brain.Activity == "charge konoko";
            charged |= brain.Activity == "charge konoko";
            return brain.Activity == "fight konoko";
        }, 900);
        Assert.True(charged && fired, $"charged {charged}, fired while charging {fired}");
        float d = Vector2.Distance(guard.Ground, world.Player!.Ground);
        Assert.InRange(d, GunAi.ChargeMin - 3, GunAi.ChargeMax + 3);
        Assert.InRange(brain.Gun.ChargeStop, GunAi.ChargeMin, GunAi.ChargeMax);
    }

    [Fact]
    public void A_staring_guard_faces_its_target_and_never_fires()
    {
        var stare = CombatChoiceTests.Profile(CombatBehavior.Stare, CombatBehavior.Stare, CombatBehavior.Stare, CombatBehavior.Stare, CombatBehavior.Stare);
        var (world, guard, brain) = AiFights.Gunman(stare, new Vector3(0, 0, 100));
        AiFights.Run(world, 300);
        Assert.Equal("stare konoko", brain.Activity);
        Assert.Equal(0, guard.Weapon!.ShotsFired);
        Assert.True(guard.BearingTo(world.Player!) < 0.1f);
    }

    [Fact]
    public void Passivity_or_a_new_target_mid_burst_releases_the_trigger()
    {
        // Review Focus 1: an SMG burst; ai2_passive the next tick: no trigger; released, it shoots again; a new forced
        // target (the pal, made hostile) mid-burst starts a new shot group (the old burst is not carried over).
        var (world, guard, brain) = AiFights.Gunman(CombatProfile.BuiltIn, new Vector3(0, 0, 100), WeaponClasses.Smg());
        AiFights.RunUntil(world, () => guard.Intent.Fire, 300);
        world.Scripts.Execute("ai2_passive guard 1");
        world.Step();
        Assert.False(guard.Intent.Fire);
        Assert.Equal("passive", brain.Activity);
        world.Scripts.Execute("ai2_passive guard 0");
        AiFights.RunUntil(world, () => guard.Intent.Fire, 300);
        world.Scripts.Execute("ai2_attack guard pal");   // the pal is on Konoko's team: hostile to the guard
        world.Step();
        Assert.Equal("pal", world.NameOf(brain.Ai.CombatTarget!));
        Assert.NotEqual(world.Player!.Id, brain.Gun.GroupTargetId);   // the burst at her ended with the change
    }
```
(`GunAi.GroupTargetId` is added in Step 5; `world.Scripts.Execute(string)` runs one console line, as other tests do.)

- [ ] **Step 3: Run them to see them fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~CombatChoiceTests|FullyQualifiedName~GunAiTests|FullyQualifiedName~ScriptedBrainTests|FullyQualifiedName~AiStartleTests"`
Expected: build errors for the new members.

- [ ] **Step 4: `CombatBands`, `CombatChoice`, `MeleeSwitch.Says`**

```csharp
// src/OniNextgen.Simulation/Ai/Combat/CombatBands.cs
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// The CMBT range bands (ai.md §4.1; ruling "Bands"): short below the profile's short range, medium below its medium
/// range, else long; moving outwards from a nearer band gives the retreat variants (short → medium: MediumRetreat;
/// short, medium or MediumRetreat → long: LongRetreat), which last while the band does not change and end when the
/// target comes nearer. Re-evaluated every <see cref="AiBrain.CombatCheckPeriod"/> ticks by the body [L].
/// </summary>
public static class CombatBands
{
    public static CombatRange Plain(CombatProfile combat, float distance) =>
        distance < combat.ShortRange ? CombatRange.ShortRange
        : distance < combat.MediumRange ? CombatRange.MediumRange : CombatRange.LongRange;

    public static CombatRange Next(CombatProfile combat, float distance, CombatRange? previous)
    {
        var plain = Plain(combat, distance);
        return (plain, previous) switch
        {
            (CombatRange.MediumRange, CombatRange.ShortRange or CombatRange.MediumRetreat) => CombatRange.MediumRetreat,
            (CombatRange.LongRange, CombatRange.ShortRange or CombatRange.MediumRange or CombatRange.MediumRetreat
                or CombatRange.LongRetreat) => CombatRange.LongRetreat,
            _ => plain,
        };
    }
}
```
```csharp
// src/OniNextgen.Simulation/Ai/Combat/CombatChoice.cs
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>What the combat body does this check (ruling "Behaviours of the bands").</summary>
public enum CombatMode { Shoot, Charge, Stare, Melee, NoGun, RunForAlarm }

/// <summary>
/// The combat body's choice every <see cref="AiBrain.CombatCheckPeriod"/> ticks (ai.md §4.1): the band's behaviour
/// Melee fights hand to hand; with a usable gun, HoldAndFire shoots, FiringCharge charges, Stare and None stare,
/// RunForAlarm runs for an alarm, and the melee switch is asked only when it stands too close to shoot [L]; without one
/// the switch is asked first [L], else its no-gun chain (<see cref="CombatMode.NoGun"/>). Boss behaviours, which we do
/// not carry out, hold and fire (armed) or fight hand to hand, named in <c>interim</c>.
/// </summary>
public static class CombatChoice
{
    public static CombatMode Choose(CombatProfile combat, CombatRange band, bool usableGun, bool tooClose, int ticksSincePunched,
        out string? interim)
    {
        var behaviour = combat.Behavior(band);
        interim = behaviour is CombatBehavior.BarabasShoot or CombatBehavior.BarabasAdvance or CombatBehavior.BarabasMelee
            or CombatBehavior.SuperNinjaFireball or CombatBehavior.SuperNinjaAdvance or CombatBehavior.SuperNinjaMelee
            or CombatBehavior.MutantMuroMelee or CombatBehavior.MuroThunderbolt
            ? behaviour.ToString() : null;
        if (behaviour == CombatBehavior.Melee) return CombatMode.Melee;
        if (!usableGun)
        {
            if (interim is not null || MeleeSwitch.Says(combat, band, ticksSincePunched)) return CombatMode.Melee;
            return CombatMode.NoGun;
        }
        if (tooClose && MeleeSwitch.Says(combat, band, ticksSincePunched)) return CombatMode.Melee;
        return behaviour switch
        {
            CombatBehavior.FiringCharge => CombatMode.Charge,
            CombatBehavior.Stare or CombatBehavior.None => CombatMode.Stare,
            CombatBehavior.RunForAlarm => CombatMode.RunForAlarm,
            _ => CombatMode.Shoot,
        };
    }
}
```
`MeleeSwitch`: replace `Melee(...)` with
```csharp
    /// <summary>
    /// The CMBT melee switch alone (ai.md §4.1): AlwaysMelee; IfPunched: the target hit it in melee within
    /// <see cref="PunchedTicks"/>; ShortRange: in the short band; MediumRange: in the short or medium band (their retreat
    /// variants included); never for None and the unused IfAttackOpportunity [L].
    /// </summary>
    public static bool Says(CombatProfile combat, CombatRange band, int ticksSincePunched) => combat.MeleeOverride switch
    {
        MeleeOverride.AlwaysMelee => true,
        MeleeOverride.IfPunched => ticksSincePunched < PunchedTicks,
        MeleeOverride.ShortRange => band == CombatRange.ShortRange,
        MeleeOverride.MediumRange => band is CombatRange.ShortRange or CombatRange.MediumRange or CombatRange.MediumRetreat,
        _ => false,
    };
```
and update its summary ("asked by `CombatChoice`"). `MeleeSwitchTests` keeps its band and punch cases by calling
`CombatChoice.Choose(...)` with `CombatBands.Plain` (unarmed / armed-too-close) instead of `Melee(...)`, and drops the
interim assertions (CombatChoiceTests covers them).

- [ ] **Step 5: `GunAi.Fire`, `Stare`, the charge stop**

Split `Hold` into `Gun(self, target, tick, keepDistance)` (`Hold` = `Gun(..., true)`, `Fire` = `Gun(..., false)`: the
same body with the `near`/`far` block skipped when `keepDistance` is false; the draws of `Hold` are unchanged).
```csharp
    public const float ChargeMin = 20, ChargeMax = 80;

    /// <summary>Where the current charge stops (units from the target).</summary>
    public float ChargeStop { get; private set; } = ChargeMax;

    /// <summary>A new charge (ruling "Behaviours of the bands"): its stop drawn uniformly from [20, 80], at least half the weapon's MinShootingDistance.</summary>
    public float BeginCharge(Fighter self)
    {
        float near = self.Weapon is { } w ? w.Class.Data.FiringModes[0].MinShootingDistance / 2 : 0;
        ChargeStop = MathF.Max(ChargeMin + (float)_random.NextDouble() * (ChargeMax - ChargeMin), near);
        return ChargeStop;
    }

    /// <summary>Stare (and None): it faces the target, weapon aimed at its predicted chest, and never pulls.</summary>
    public CombatIntent Stare(Fighter self, Fighter target)
    {
        EndGroup();
        Activity = "stare";
        var point = self.Weapon is { } w ? Predicted(self, target, w) : LineOfSight.Pelvis(target);
        return new CombatIntent(MovementIntent.None, Target: target, AimPoint: point);
    }

    public int GroupTargetId => _groupTarget?.Id ?? -1;
```
`Hash` adds `ChargeStop`.

- [ ] **Step 6: `AiBrain.WildShotDue`**

In `AiBrain`: `public bool WildShotDue { get; set; }`; in `EnterCombat` after `State = AiState.Combat;`:
`WildShotDue = contact.Priority != ContactPriority.Forced && _startledAt >= 0 && Clock - _startledAt < StartledTicks;`;
`ReturnToJob`, `LostContact` (before `EnterPursuit`), `AfterDeath` (leaving combat) and `Reset` set it false; `Hash`
adds it (bit 64 of the flags word).

- [ ] **Step 7: The combat body in `ScriptedBrain`**

Fields: `private readonly Random _gunRandom; private CombatRange? _band; private CombatMode? _mode;`; the constructor,
after `Melee`:
```csharp
        // Ruling "Seeds": the gun body's generator, seeded without a draw from the AI's own.
        _gunRandom = new Random(Ai.Profile.Seed ^ GunSeedSalt);
        Gun = new GunAi(new GunSettings(world.Difficulty), _gunRandom) { LineOfFire = GunSafety.ClearShot, World = world.Combat };
```
`_fight` stays (`new SparringBrain(fight) { Candidate = _ => false }`) for the R-Getup get-up out of a fight only.
In `Think`: the passive branch adds `Gun.EndGroup(); Gun.WildShotDue = false;`; the non-fight path (after
`Melee.Leave(); Ai.InMelee = false;`) adds `_band = null; _mode = null; Gun.EndGroup(); Gun.WildShotDue = false;`; the
make-sure branch is unchanged here (Task 4 fires it). Replace `Fight` with:
```csharp
    /// <summary>
    /// Combat with <paramref name="target"/> (ai.md §4.1; rulings "Bands", "Behaviours of the bands", "The melee switch as
    /// the original asks it"): every <see cref="AiBrain.CombatCheckPeriod"/> ticks (a new target at once, restarting the
    /// bands and the shot group) the band and <see cref="CombatChoice"/> pick the mode; Shoot is R-AIWeapon
    /// (<see cref="GunAi.Hold"/>; where it would fight hand to hand, the melee body takes the tick), Charge runs in firing
    /// to the charge's stop, Stare aims, Melee and (until Task 5) NoGun fight hand to hand as in 5b-3.
    /// </summary>
    private CombatIntent Fight(CombatWorld world, Fighter self, Fighter target)
    {
        string name = _world.NameOf(target);
        float distance = Vector2.Distance(self.Ground, target.Ground);
        if (Ai.WildShotDue)
        {
            Gun.WildShotDue = true;
            Ai.WildShotDue = false;
        }
        if (_world.Tick >= _switchAt || target != _switchTarget)
        {
            if (target != _switchTarget)
            {
                _band = null;
                Gun.EndGroup();
            }
            _switchAt = _world.Tick + AiBrain.CombatCheckPeriod;
            _switchTarget = target;
            var combat = Ai.Profile.Combat;
            var band = CombatBands.Next(combat, distance, _band);
            bool usable = MeleeSwitch.UsableGun(self);
            bool tooClose = usable && distance < self.Weapon!.Class.Data.FiringModes[0].MinShootingDistance / 2;
            var mode = CombatChoice.Choose(combat, band, usable, tooClose, Ai.SincePunched, out string? interim);
            if (interim is not null) _world.Brains.ReportCombatInterim(Character, interim);
            if (mode == CombatMode.NoGun && combat.NoGun != NoGunBehavior.Melee)
                _world.Brains.ReportMeleeInterim(Character, combat.NoGun.ToString());   // until Task 5
            if (mode == CombatMode.Charge && (_mode != CombatMode.Charge || _band is null)) Gun.BeginCharge(self);
            (_band, _mode) = (band, mode);
            _melee = mode is CombatMode.Melee or CombatMode.NoGun;
        }
        switch (_mode)
        {
            case CombatMode.Shoot or CombatMode.RunForAlarm:   // RunForAlarm as a band: Task 7
                if (Shoot(self, target, name) is { } shot) return shot;
                break;
            case CombatMode.Charge:
                if (Charge(world, self, target, name, distance) is { } charge) return charge;
                break;
            case CombatMode.Stare:
                LeaveMelee();
                DropErrand();
                Activity = $"stare {name}";
                return Gun.Stare(self, target);
        }
        return HandToHand(world, self, target, name);
    }

    /// <summary>HoldAndFire: R-AIWeapon; null where it fights hand to hand this tick.</summary>
    private CombatIntent? Shoot(Fighter self, Fighter target, string name)
    {
        if (Gun.Hold(self, target, _world.Tick) is not { } shot) return null;
        LeaveMelee();
        DropErrand();
        Activity = $"fight {name}";
        return shot;
    }

    /// <summary>
    /// FiringCharge: beyond the charge's stop it runs at the target firing (by a route beyond
    /// <see cref="MeleeSwitch.RouteBeyond"/> or without a clear line, retried after <see cref="RouteRetryTicks"/> when the
    /// route ends without bringing it near), within it it holds and fires; null where it fights hand to hand this tick.
    /// </summary>
    private CombatIntent? Charge(CombatWorld world, Fighter self, Fighter target, string name, float distance)
    {
        if (distance <= Gun.ChargeStop) return Shoot(self, target, name);
        if (Gun.Fire(self, target, _world.Tick) is not { } fire) return null;
        LeaveMelee();
        MovementIntent move;
        if (distance > MeleeSwitch.RouteBeyond || !LineOfSight.Clear(world.Level, self, target))
        {
            move = _world.Tick >= _routeAt ? GoTo(self, target.Position, run: true) : MovementIntent.None;
            if (_errand is null) _routeAt = _world.Tick + RouteRetryTicks;
        }
        else
        {
            DropErrand();
            var to = target.Ground - self.Ground;
            move = new MovementIntent(to.LengthSquared() > 1e-6f ? Vector2.Normalize(to) : Vector2.Zero);
        }
        Activity = $"charge {name}";
        return fire with { Move = move };
    }

    /// <summary>Not fighting hand to hand: the melee body leaves its fight (token returned).</summary>
    private void LeaveMelee()
    {
        Melee.Leave();
        Ai.InMelee = false;
    }
```
`HandToHand(world, self, target, name)` is 5b-3's code from `Ai.InMelee = true;` to the end of the old `Fight`,
unchanged. Public members: `public GunAi Gun { get; }`, `public CombatRange? Band => _band;`,
`public CombatMode? Mode => _mode;`, `public const int GunSeedSalt = 0x5B4C;`. `ScriptedBrains` gains
`CombatInterims` and `ReportCombatInterim` (as `ReportMeleeInterim`, prefix `combat-interim`). The class summary's
"Combat (5b-3 …)" sentence is rewritten to describe the bands and modes.

- [ ] **Step 8: Run the tests**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`
Expected: all pass. A 5b-3 test that relied on the switch being asked of an armed AI at any distance fails only if it
is the punched test (replaced above); any other failure is a regression to fix, not to re-pin.

- [ ] **Step 9: Checks and the new baseline**

Build the game; run every check of Global Constraints plus `LEVELS_HEADLESS=1 LEVELS_LEVELS="1 2" bash scripts/levels-check.sh`.
Expected: all exit 0; range and duel output equal to Task 2's; ai-check and playthrough stages all finished — their
ticks may move (armed AIs' shots use a new generator and now hold for friends): record the new ticks in this plan
under "The playthrough stays green" ("Measured in Task 3"), with any cheat the ruling allows.

- [ ] **Step 10: Docs and commit**

ai.md §4.1: replace "The combat body (as built 5b-3 …)"'s sentences on the switch and R-AIWeapon with "as built
(5b-4, `CombatBands`, `CombatChoice`, `GunAi`)": the bands with retreat variants, the modes, the switch as the
original asks it, the charge's stop, Stare; keep the hand-to-hand part.
```bash
git add src/OniNextgen.Simulation/Ai/Combat/CombatBands.cs src/OniNextgen.Simulation/Ai/Combat/CombatChoice.cs \
  src/OniNextgen.Simulation/Ai/Combat/MeleeSwitch.cs src/OniNextgen.Simulation/Ai/Combat/GunAi.cs \
  src/OniNextgen.Simulation/Ai/AiBrain.cs src/OniNextgen.Simulation/Level/ScriptedBrain.cs \
  tests/OniNextgen.Formats.Tests/Support/AiFights.cs tests/OniNextgen.Formats.Tests/Simulation/CombatChoiceTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/MeleeSwitchTests.cs tests/OniNextgen.Formats.Tests/Simulation/ScriptedBrainTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/AiStartleTests.cs tests/OniNextgen.Formats.Tests/Simulation/GunAiTests.cs \
  docs/formats/ai.md docs/superpowers/plans/2026-11-03-milestone5b4-guns-alarms.md
git commit -m "5b-4 Task 3: CMBT bands and behaviours: the gunman's combat body" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 4: Target switching, losing the target (D9) and the make-sure shots

**Files:**
- Modify: `src/OniNextgen.Simulation/Ai/AiBrain.cs`, `src/OniNextgen.Simulation/Ai/AiSystem.cs` (damage dealt), `src/OniNextgen.Simulation/Level/ScriptedBrain.cs` (make-sure fires; "lost contact" faces)
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/TargetSwitchTests.cs`; extend `ScriptedBrainTests.cs`
- Docs: `docs/formats/ai.md` §4.1 ("Losing the target", "The dead target", target switching as built)

**Interfaces:**
- Consumes: `AiKnowledge.Contacts/Find`, `AiContact.Character/Strength/Priority/LastKnown` (internal set), `OnccAi.LostContactDelay`, `MeleeSwitch.UsableGun`, `CombatWorld.Hits/Shots`.
- Produces (`AiBrain`):
  - `const float SwitchCloser = 0.8f; const int SwitchUnhitTicks = 150, MeleePreferTicks = 90;`
  - `void Damaged(Fighter victim)` (this AI's hit or shot hurt `victim`; AiSystem calls it); `int LostSince { get; }` (−1: not losing); `Fighter? MeleeAttacker { get; }` (the last character that hit it in melee, while within `MeleePreferTicks`).
  - decisions: Combat with `Activity == "lost contact"` (no `Fight`, `Face` toward the last known position) during the delay.
- `AiSystem.Step` (Perception): `ai.Damaged(victim)` for every hit with `Attacker == self` and shot with `Owner == self`, damage > 0.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/TargetSwitchTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Target switching and losing the target (ai.md §4.1; rulings "Target switching", "Losing the target", D9).</summary>
public class TargetSwitchTests
{
    /// <summary>A Syndicate guard at the origin (the brain's body, armed when told) fighting Konoko 100 units ahead (−Z).</summary>
    private static (AiBrain Brain, Fighter Guard, Fighter Konoko, CombatDriver D) Fight(bool armed = false)
    {
        var (brain, guard, konoko, d) = AiBrainTests.Setup();
        brain.Body = guard;
        if (armed) guard.Arm(new Weapon(WeaponClasses.Pistol(), 10));
        brain.Tick();
        brain.See(konoko, Sighting.Sight, true);
        Assert.Equal(AiState.Combat, brain.State);
        Assert.Same(konoko, brain.CombatTarget);
        return (brain, guard, konoko, d);
    }

    private static void Ticks(AiBrain brain, Fighter self, int n)
    {
        for (int i = 0; i < n; i++)
        {
            brain.Tick();
            brain.Think(self, false, false);
        }
    }

    [Fact]
    public void A_nearer_definite_hostile_takes_over_below_0_8_of_the_distance()
    {
        var (brain, guard, konoko, d) = Fight();
        var other = d.Add(new Vector3(0, 0, -85), 0, team: Teams.Konoko);
        brain.See(other, Sighting.Sight, true);
        Ticks(brain, guard, AiBrain.CombatCheckPeriod);
        Assert.Same(konoko, brain.CombatTarget);                  // 85 > 0.8 × 100
        other.Controller.Teleport(new Vector3(0, 0, -79));
        brain.See(other, Sighting.Sight, true);
        Ticks(brain, guard, AiBrain.CombatCheckPeriod);
        Assert.Same(other, brain.CombatTarget);                    // 79 < 80
        Assert.Equal(AiState.Combat, brain.State);
    }

    [Fact]
    public void A_target_it_has_not_hurt_for_150_ticks_gives_way_to_a_nearer_one()
    {
        var (brain, guard, konoko, d) = Fight();
        var other = d.Add(new Vector3(0, 0, -95), 0, team: Teams.Konoko);
        for (int i = 0; i < AiBrain.SwitchUnhitTicks - 10; i++)
        {
            brain.Tick();
            if (i % 30 == 0) { brain.See(konoko, Sighting.Sight, true); brain.See(other, Sighting.Sight, true); }
            if (i % 60 == 0) brain.Damaged(konoko);
            brain.Think(guard, false, false);
        }
        Assert.Same(konoko, brain.CombatTarget);                  // hurt within the last 150 ticks
        for (int i = 0; i < AiBrain.SwitchUnhitTicks + AiBrain.CombatCheckPeriod; i++)
        {
            brain.Tick();
            if (i % 30 == 0) { brain.See(konoko, Sighting.Sight, true); brain.See(other, Sighting.Sight, true); }
            brain.Think(guard, false, false);
        }
        Assert.Same(other, brain.CombatTarget);                    // 150 ticks without hurting her, and the other is nearer
    }

    [Fact]
    public void A_gunman_prefers_its_melee_attacker_for_90_ticks()
    {
        var (brain, guard, konoko, d) = Fight(armed: true);
        var brawler = d.Add(new Vector3(0, 0, -200), 0, team: Teams.Konoko);   // farther than her
        brain.See(brawler, Sighting.Sight, true);
        brain.Hurt(brawler, melee: true);
        Ticks(brain, guard, AiBrain.CombatCheckPeriod);
        Assert.Same(brawler, brain.CombatTarget);
        // Unarmed, the same hit does not pull it over (only a gunman prefers its melee attacker).
        var (unarmed, guard2, _, d2) = Fight();
        var brawler2 = d2.Add(new Vector3(0, 0, -200), 0, team: Teams.Konoko);
        unarmed.See(brawler2, Sighting.Sight, true);
        unarmed.Hurt(brawler2, melee: true);
        Ticks(unarmed, guard2, AiBrain.CombatCheckPeriod);
        Assert.NotSame(brawler2, unarmed.CombatTarget);
    }

    [Fact]
    public void A_forced_target_is_never_switched()
    {
        var (brain, guard, konoko, d) = AiBrainTests.Setup();
        brain.Body = guard;
        brain.Tick();
        brain.Force(konoko);
        var other = d.Add(new Vector3(0, 0, -10), 0, team: Teams.Konoko);
        brain.See(other, Sighting.Sight, true);
        Ticks(brain, guard, 150);   // within the forced contact's 180 definite ticks
        Assert.Same(konoko, brain.CombatTarget);
    }

    [Fact]
    public void Losing_sight_waits_the_lost_contact_delay_then_pursues_from_where_the_target_is_now()
    {
        // D9 [L]: the definite contact decays after 180 ticks unseen; the AI waits LostContactDelay (180), then pursues
        // from her actual position, not from where it last saw her.
        var (brain, guard, konoko, _) = Fight();
        var seenAt = konoko.Position;
        Ticks(brain, guard, OnccAi.Default.ContactDefiniteTicks + 1);
        Assert.Equal(AiState.Combat, brain.State);
        Assert.True(brain.LostSince >= 0);
        Assert.Equal("lost contact", brain.Activity);
        konoko.Controller.Teleport(new Vector3(60, 0, -140));
        Ticks(brain, guard, OnccAi.Default.LostContactDelay - 2);
        Assert.Equal(AiState.Combat, brain.State);
        Ticks(brain, guard, 3);
        Assert.Equal(AiState.Pursuit, brain.State);
        Assert.Equal(konoko.Position, brain.Focus!.LastKnown);
        Assert.NotEqual(seenAt, brain.Focus.LastKnown);
    }

    [Fact]
    public void Seen_again_during_the_delay_it_fights_on()
    {
        var (brain, guard, konoko, _) = Fight();
        Ticks(brain, guard, OnccAi.Default.ContactDefiniteTicks + 30);
        Assert.True(brain.LostSince >= 0);
        brain.See(konoko, Sighting.Sight, true);
        Ticks(brain, guard, 1);
        Assert.Equal(-1, brain.LostSince);
        Assert.Equal("fight", brain.Activity);
        Ticks(brain, guard, OnccAi.Default.LostContactDelay);
        Assert.Equal(AiState.Combat, brain.State);
    }
}
```
(`OnccAi.Default`'s LostContactDelay and ContactDefiniteTicks are 180 each; `AiBrainTests.Setup()`'s profile uses it.)

Append to `ScriptedBrainTests.cs`:
```csharp
    [Fact]
    public void A_dead_target_is_made_sure_of_with_shots()
    {
        // ai.md §4.1 [L]: the original kept shooting the body for DeadMakeSureDelay (90); 5b-3 only aimed.
        var (world, guard, brain) = AiFights.Gunman(CombatProfile.BuiltIn, new Vector3(30, 0, 60));
        world.Scripts.Execute("ai2_attack guard pal");
        // Konoko out of its mind, so the pal's death leaves no other enemy to turn to.
        world.Scripts.Execute("ai2_makeignoreplayer guard 1");
        world.Scripts.Execute("ai2_forget guard 0");
        AiFights.RunUntil(world, () => guard.Weapon!.ShotsFired > 0, 300);
        world.Scripts.Execute("chr_set_health pal 0");
        int before = -1;
        AiFights.RunUntil(world, () =>
        {
            if (brain.Activity == "make sure pal" && before < 0) before = guard.Weapon!.ShotsFired;
            return before >= 0 && guard.Weapon!.ShotsFired > before;
        }, OnccAi.Default.DeadMakeSureDelay + 30);
        Assert.True(before >= 0, "it should make sure of the body");
    }
```
(The pal stands at (30, 0, 20): 40 units from the guard; it is passive and hostile to the guard. Without the two
lines on Konoko the guard, which still sees her, would turn to her when the pal dies: `TargetDied`'s "another
definite contact".)

- [ ] **Step 2: Run them to see them fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~TargetSwitchTests|FullyQualifiedName~ScriptedBrainTests"`
Expected: build errors (`Damaged`, `LostSince`, `SwitchUnhitTicks`), then the make-sure test fails (no shots).

- [ ] **Step 3: Target switching in `AiBrain`**

Fields `private int _hitTargetAt = int.MinValue, _targetSince, _meleeAt = int.MinValue; private Fighter? _meleeBy;`.
```csharp
    /// <summary>This AI's hit or shot hurt <paramref name="victim"/> (the AI system, Perception phase).</summary>
    public void Damaged(Fighter victim)
    {
        if (victim == CombatTarget) _hitTargetAt = Clock;
    }

    /// <summary>The character that last hit it in melee, while that was within <see cref="MeleePreferTicks"/>.</summary>
    public Fighter? MeleeAttacker => _meleeBy is { Alive: true } && Clock - _meleeAt < MeleePreferTicks ? _meleeBy : null;
```
`Hurt` adds `if (melee) (_meleeBy, _meleeAt) = (attacker, Clock);`. `EnterCombat` sets `_targetSince = Clock;
_hitTargetAt = int.MinValue; LostSince = -1;`. In `Tick`, after the `DeadTargetUntil` block:
```csharp
        if (State == AiState.Combat && LostSince >= 0) LosingTarget();
        else if (State == AiState.Combat && Clock % CombatCheckPeriod == 0) SwitchTarget();
```
```csharp
    /// <summary>
    /// Ruling "Target switching" [L]: not for a forced target, a dead one or one being lost. A gunman's melee attacker of
    /// the last <see cref="MeleePreferTicks"/> (seen for certain) first; else a definite hostile contact of at least the
    /// target's priority nearer than <see cref="SwitchCloser"/> × the target's distance, or merely nearer once this AI has
    /// not hurt its target for <see cref="SwitchUnhitTicks"/>; the nearest such, then the lower id.
    /// </summary>
    private void SwitchTarget()
    {
        if (Forced is not null || DeadTargetUntil >= 0 || CombatTarget is not { Alive: true } target || Focus is not { } current) return;
        AiContact? best = null;
        if (MeleeAttacker is { } m && m != target && Body is { } body && MeleeSwitch.UsableGun(body)
            && Knowledge.Find(m) is { Strength: ContactStrength.Definite } mc)
            best = mc;
        else
        {
            float d = Distance(target);
            bool stale = Clock - Math.Max(_hitTargetAt, _targetSince) >= SwitchUnhitTicks;
            float bestD = float.MaxValue;
            foreach (var c in Knowledge.Contacts)
            {
                if (c == current || c.Character is not { Alive: true } ch || c.Strength != ContactStrength.Definite
                    || c.Priority < current.Priority || c.Priority < ContactPriority.Hostile) continue;
                float dc = Distance(ch);
                if (!(dc < SwitchCloser * d || stale && dc < d)) continue;
                if (dc < bestD || dc == bestD && ch.Id < best!.Character!.Id) (best, bestD) = (c, dc);
            }
        }
        if (best is not null) EnterCombat(best);
    }

    private float Distance(Fighter f) => Vector2.Distance(new Vector2(Here.X, Here.Z), f.Ground);
```
(`EnterCombat` on an AI already fighting: no startle, no new combat script — `_fought` is already set.)

- [ ] **Step 4: The lost-contact delay**

`public int LostSince { get; private set; } = -1;`. `LostContact()` becomes:
```csharp
    /// <summary>
    /// The target is no longer definite [L]: another definite contact is fought at once; else the AI waits the class's
    /// LostContactDelay facing where it last saw the target (<see cref="LosingTarget"/>), then pursues it from where it
    /// actually is (D9).
    /// </summary>
    private void LostContact()
    {
        var target = Focus!;
        if (target.Priority != ContactPriority.Forced && Best(ContactStrength.Definite, target) is { } next)
        {
            EnterCombat(next);
            return;
        }
        if (Profile.Class.LostContactDelay > 0 && target.Character is { Alive: true })
        {
            LostSince = Clock;
            return;
        }
        Pursue(target);
    }

    /// <summary>During the delay: seen again, it fights on; another definite contact is fought; at its end, D9.</summary>
    private void LosingTarget()
    {
        var target = Focus!;
        if (target.Strength == ContactStrength.Definite)
        {
            LostSince = -1;
            return;
        }
        if (target.Priority != ContactPriority.Forced && Best(ContactStrength.Definite, target) is { } next)
        {
            EnterCombat(next);
            return;
        }
        if (Clock - LostSince < Profile.Class.LostContactDelay) return;
        LostSince = -1;
        if (target.Character is { Alive: true } where) target.LastKnown = where.Position;   // D9 [L]
        Pursue(target);
    }

    private void Pursue(AiContact target)
    {
        WildShotDue = false;
        Alert.LeaveCombat(Clock);
        State = AiState.Pursuit;
        EnterPursuit(target);
    }
```
In `Think`'s switch, before `AiState.Combat => …"fight"`: `AiState.Combat when LostSince >= 0 => new AiDecision(AiState.Combat, null, false, Toward(Focus!.LastKnown), null, null, "lost contact"),`.
`Degraded` in combat calls `LostContact()` only when `LostSince < 0` (a further decay during the delay is handled by
`LosingTarget`). `ReturnToJob`, `Reset`, `EnterCombat` set `LostSince = -1`. `Hash` adds `LostSince`, `_hitTargetAt`,
`_targetSince`, `_meleeAt`, `_meleeBy?.Id ?? -1`.

- [ ] **Step 5: Damage dealt, the make-sure shots**

`AiSystem.Step` (Perception), after the hurt loops:
```csharp
            foreach (var hit in _world.Combat.Hits)
                if (hit.Attacker == self && hit.Damage > 0) ai.Damaged(hit.Victim);
            foreach (var shot in _world.Combat.Shots)
                if (shot.Owner == self && shot.Damage > 0) ai.Damaged(shot.Victim);
```
`ScriptedBrain.Think`'s make-sure branch:
```csharp
        if (decision.Activity == "make sure" && Ai.DeadTarget is { } dead)
        {
            // [L] the original kept shooting the body for the class's DeadMakeSureDelay.
            Activity = $"make sure {_world.NameOf(dead)}";
            return Gun.Hold(self, dead, _world.Tick) ?? new CombatIntent(new MovementIntent(Vector2.Zero, Face: decision.Face));
        }
```
The "lost contact" decision has `Face` set and no `Fight`, so the existing face branch carries it out (Activity "lost
contact"); add `Gun.EndGroup();` there when `decision.State == AiState.Combat`.

- [ ] **Step 6: Run the tests**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`
Expected: all pass. 5b-1's tests that lost a combat target and expected an immediate pursuit now see it 180 ticks
later: fix such a test by adding `OnccAi.Default.LostContactDelay` ticks to its wait and note it in its comment
(the original's delay [L]); do not change the rule.

- [ ] **Step 7: Checks, docs, commit**

Build the game; every check of Global Constraints. Expected: exit 0; the ai-check's pursuit stages may finish later
(the delay): record the new ticks here ("Measured in Task 4"). ai.md §4.1: "Losing the target", "The dead target"
and target switching gain "As built (5b-4)" sentences with the constants and our readings.
```bash
git add src/OniNextgen.Simulation/Ai/AiBrain.cs src/OniNextgen.Simulation/Ai/AiSystem.cs src/OniNextgen.Simulation/Level/ScriptedBrain.cs \
  tests/OniNextgen.Formats.Tests/Simulation/TargetSwitchTests.cs tests/OniNextgen.Formats.Tests/Simulation/ScriptedBrainTests.cs \
  docs/formats/ai.md docs/superpowers/plans/2026-11-03-milestone5b4-guns-alarms.md
# plus any 5b-1 test file whose waits gained the delay
git commit -m "5b-4 Task 4: Target switching, losing the target (D9) and the make-sure shots" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 5: The no-gun chain: going for guns, retreat, running for an alarm, the out-of-ammo script

**Files:**
- Create: `src/OniNextgen.Simulation/Ai/Combat/GunSearch.cs`, `tests/OniNextgen.Formats.Tests/Simulation/GunSearchTests.cs`
- Modify: `src/OniNextgen.Simulation/Level/ScriptedBrain.cs` (`NoGun`, `Retreat`, the run pickup, `GoTo`'s path name; `ScriptedBrains.GunClaims`; `MeleeInterims` removed), `src/OniNextgen.Simulation/Ai/AiBrain.cs` (`RunForAlarm`, `OutOfAmmoRan`), `src/OniNextgen.Simulation/Ai/AiSystem.cs` (the out-of-ammo script), `tests/OniNextgen.Formats.Tests/Support/AiFights.cs` (`script` text, `setup` for the gunman), `tests/OniNextgen.Formats.Tests/Simulation/ScriptedBrainTests.cs`, `MeleeSwitchTests.cs` (interim asserts gone), `docs/formats/ai.md` (§4.1 no-gun chain as built, §1.1 scripts, §5 no-path script)

**Interfaces:**
- Consumes: `CombatWorld.Items`, `WorldItem` (`Weapon`, `Landed`, `Gone`, `Id`), `Pickups.HandlePoint/InReach/Nearest`, `Weapon.Empty/CanReload`, `Fighter.Inventory.Spares`, `OnccAi.GoForGunChance/RunPickupChance`, `NavSystem.PathDistance`, `IMeleeGround.Walkable`, `CombatProfile.NoGun/MediumRange`, `AiBrain.StartAlarm`, `CharacterScripts.OutOfAmmo`.
- Produces:
  - `sealed class GunSearch` — `const float SearchRadius = 200; const int GiveUpTicks = 600;` `GunSearch(Random random)`; `bool? Rolled`; `WorldItem? Item`; `int Since`; `bool Roll(int chance)` (once per combat); `void Take(WorldItem item, int tick)`; `void Drop()`; `void Reset()` (combat over: roll and item forgotten); `bool RunPickup(WorldItem item, int chance)` (once per item); `static bool Usable(Fighter self, Weapon weapon)`; `static WorldItem? Find(CombatWorld world, Fighter self, Func<Vector3, Vector3, float, float?>? pathDistance, Func<WorldItem, bool> claimed)`; `void Hash(StateHasher h)`.
  - `ScriptedBrain`: `const string GunPath = "getgun", RetreatPath = "retreat"; const float RetreatStep = 100, RetreatMax = 1000;` `GunSearch Search { get; }`; activities `get gun <weapon>#<id>`, `retreat <name>`; `static Vector3? RetreatGoal(IMeleeGround ground, Fighter self, Fighter target, float step = RetreatStep)`.
  - `ScriptedBrains.GunClaims` (`IReadOnlyDictionary<WorldItem, Fighter>`), `Claim(WorldItem, Fighter)`, `Release(Fighter)`; `MeleeInterims`/`ReportMeleeInterim` removed.
  - `AiBrain.RunForAlarm()` (`bool`: an alarm run started); `AiBrain.OutOfAmmoRan { get; set; }` (reset by `Reset`).

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/GunSearchTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The no-gun chain's gun search (ai.md §4.1; ruling "The no-gun chain").</summary>
public class GunSearchTests
{
    [Fact]
    public void The_roll_is_made_once_per_combat_on_the_ai_s_own_generator()
    {
        var search = new GunSearch(new Random(1));
        bool first = search.Roll(30);
        for (int i = 0; i < 20; i++) Assert.Equal(first, search.Roll(30));
        int wins = 0;
        for (int i = 0; i < 1000; i++)
        {
            search.Reset();
            if (search.Roll(30)) wins++;
        }
        Assert.InRange(wins, 300 - 58, 300 + 58);   // 4 σ of 1000 × 0.3
        search.Reset();
        Assert.False(search.Roll(0));
        search.Reset();
        Assert.True(search.Roll(100));
    }

    /// <summary>An unarmed guard at the origin and pistols lying at the given distances along +X (landed).</summary>
    private static (CombatDriver D, Fighter Guard, List<WorldItem> Items) Guns(params (float At, int Magazine)[] guns)
    {
        var d = new CombatDriver(null, null, WeaponClasses.Library());
        var guard = d.Add(Vector3.Zero, 0, team: Teams.Syndicate, setup: CombatDriver.KonokoArmed);
        var items = guns.Select(g => d.World.AddItem(new Weapon(WeaponClasses.Pistol(), g.Magazine), new Vector3(g.At, 2, 0))).ToList();
        d.Run(30);
        Assert.All(items, i => Assert.True(i.Landed));
        return (d, guard, items);
    }

    [Fact]
    public void Find_takes_the_nearest_usable_gun_within_200_and_skips_claimed_empty_and_far_ones()
    {
        var (d, guard, items) = Guns((50, 10), (80, 0), (120, 10), (250, 10), (10, 10));
        Assert.Same(items[4], GunSearch.Find(d.World, guard, null, _ => false));               // 10 units: counted (ruling: no 30 floor)
        Assert.Same(items[0], GunSearch.Find(d.World, guard, null, i => i == items[4]));      // claimed by another
        Assert.Same(items[2], GunSearch.Find(d.World, guard, null, i => i == items[4] || i == items[0]));   // 80 is empty, no spares
        guard.Inventory.Clips = 1;
        Assert.Same(items[1], GunSearch.Find(d.World, guard, null, i => i == items[4] || i == items[0]));   // now it can reload it
        Assert.Null(GunSearch.Find(d.World, guard, null, i => i != items[3]));                // only the one at 250 left: too far
        // By route: a path distance longer than the line decides.
        Assert.Same(items[2], GunSearch.Find(d.World, guard, (_, to, _) => to.X < 100 ? 500f : to.X, _ => false));
    }

    [Fact]
    public void Run_pickup_is_rolled_once_per_item()
    {
        var (_, _, items) = Guns((50, 10), (60, 10));
        var search = new GunSearch(new Random(3));
        Assert.True(search.RunPickup(items[0], 100));
        Assert.False(search.RunPickup(items[0], 100));   // rolled already
        Assert.False(search.RunPickup(items[1], 0));
        Assert.False(search.RunPickup(items[1], 100));   // rolled (and lost) already
    }
}
```
Extend `AiFights.Brawler`/`Gunman` with `string script = ""` (BSL appended after `main`) and
`CharacterScripts? scripts = null` (the guard placement's `Scripts`; default `CharacterScripts.None`), and `Gunman`
with `FighterSetup? setup = null` (default `CombatDriver.KonokoArmed`). Append to
`ScriptedBrainTests.cs`:
```csharp
    /// <summary>Konoko's armed set with the class AI's GoForGunChance and RunPickupChance set.</summary>
    private static FighterSetup Chances(int goForGun, int runPickup = 0) =>
        CombatDriver.KonokoArmed with { Ai = OnccAi.Default with { GoForGunChance = goForGun, RunPickupChance = runPickup } };

    /// <summary>Never punched into melee; medium range 200 (the guard 100 units away is in the medium band).</summary>
    private static readonly CombatProfile NoSwitch = CombatProfile.BuiltIn with { MeleeOverride = MeleeOverride.None };

    [Fact]
    public void An_unarmed_guard_that_wins_its_roll_runs_for_a_gun_picks_it_up_and_shoots()
    {
        var (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 100), combat: NoSwitch,
            setup: Chances(100), particles: WeaponClasses.Library());
        var gun = world.Combat.AddItem(new Weapon(WeaponClasses.Pistol(), 10), new Vector3(40, 2, 100));
        AiFights.Run(world, 10);
        Assert.StartsWith("get gun pistol#", brain.Activity);
        Assert.Same(guard, world.Brains.GunClaims[gun]);
        AiFights.RunUntil(world, () => guard.Armed, 600);
        Assert.True(gun.Gone);
        Assert.Empty(world.Brains.GunClaims);
        AiFights.RunUntil(world, () => guard.Weapon!.ShotsFired > 0, 300);
        Assert.Equal("fight konoko", brain.Activity);
    }

    [Fact]
    public void A_guard_that_loses_its_roll_fights_hand_to_hand_and_does_not_roll_again_this_combat()
    {
        var (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 100), combat: NoSwitch,
            setup: Chances(0), particles: WeaponClasses.Library());
        world.Combat.AddItem(new Weapon(WeaponClasses.Pistol(), 10), new Vector3(40, 2, 100));
        AiFights.Run(world, 300);
        Assert.False(brain.Search.Rolled!.Value);
        Assert.False(guard.Armed);
        Assert.Matches("^(close in|fight) konoko", brain.Activity);
    }

    [Fact]
    public void A_vanished_gun_ends_the_run_and_a_claimed_gun_is_not_chased()
    {
        var (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 100), combat: NoSwitch,
            setup: Chances(100), particles: WeaponClasses.Library());
        var gun = world.Combat.AddItem(new Weapon(WeaponClasses.Pistol(), 10), new Vector3(60, 2, 100));
        AiFights.Run(world, 10);
        Assert.Same(gun, brain.Search.Item);
        world.Combat.RemoveItem(gun);                      // Konoko took it, or it faded
        AiFights.Run(world, AiBrain.CombatCheckPeriod + 1);
        Assert.Null(brain.Search.Item);
        Assert.Empty(world.Brains.GunClaims);
        Assert.Matches("^(close in|fight) konoko", brain.Activity);
        // A gun claimed by someone else is not chased: the search finds nothing.
        var other = world.Combat.AddItem(new Weapon(WeaponClasses.Pistol(), 10), new Vector3(60, 2, 100));
        world.Brains.Claim(other, world.Player!);
        Assert.Null(GunSearch.Find(world.Combat, guard, null, i => world.Brains.GunClaims.ContainsKey(i)));
    }

    [Fact]
    public void An_empty_gun_without_spares_and_an_unreachable_gun_fall_back_to_the_no_gun_behaviour()
    {
        // Empty pistol, no spares, a gun 300 units away: it rolls (100), finds nothing within 200, fights hand to hand;
        // its out-of-ammo script runs once.
        var (world, guard, brain) = AiFights.Gunman(NoSwitch, new Vector3(0, 0, 100), infinite: false,
            script: "var int ooa = 0;\nfunc void out_of_ammo(string ai_name)\n{\nooa = ooa + 1\n}",
            scripts: CharacterScripts.None with { OutOfAmmo = "out_of_ammo" }, setup: Chances(100));
        guard.Arm(new Weapon(WeaponClasses.Pistol(), 0));
        world.Combat.AddItem(new Weapon(WeaponClasses.Pistol(), 10), new Vector3(300, 2, 100));
        AiFights.Run(world, 120);
        Assert.True(brain.Search.Rolled!.Value);
        Assert.Null(brain.Search.Item);
        Assert.Matches("^(close in|fight) konoko", brain.Activity);
        Assert.Equal(1, world.Variables["ooa"].Int);
        AiFights.Run(world, 300);
        Assert.Equal(1, world.Variables["ooa"].Int);
    }

    [Fact]
    public void A_retreating_ai_runs_away_until_beyond_its_medium_range_and_fights_when_cornered()
    {
        var civilian = CombatChoiceTests.Profile(CombatBehavior.Stare, CombatBehavior.Stare, CombatBehavior.Stare,
            CombatBehavior.Stare, CombatBehavior.Stare, noGun: NoGunBehavior.Retreat);
        var (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 30), combat: civilian,
            setup: Chances(0), particles: WeaponClasses.Library());
        AiFights.Run(world, 10);
        Assert.Equal("retreat konoko", brain.Activity);
        AiFights.RunUntil(world, () => Vector2.Distance(guard.Ground, world.Player!.Ground) >= 120, 900);
        AiFights.Run(world, 60);
        Assert.Equal("stare konoko", brain.Activity);
        // Walled in on three sides behind it: no walkable leg, so it fights her.
        var box = BoxCollisionWorld.Flat()
            .Add(new Vector3(-20, 0, 40), new Vector3(20, 60, 42))
            .Add(new Vector3(-20, 0, 10), new Vector3(-18, 60, 42))
            .Add(new Vector3(18, 0, 10), new Vector3(20, 60, 42));
        (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 30), box, civilian,
            Chances(0), WeaponClasses.Library());
        AiFights.Run(world, 10);
        Assert.Null(ScriptedBrain.RetreatGoal(new MeleeGround(world.Combat.Level, null), guard, world.Player!));
        Assert.StartsWith("fight konoko", brain.Activity);
    }
```
(`CharacterScripts` is a record: `with { OutOfAmmo = … }` works; `world.Variables[name].Int` reads a BSL global.)

- [ ] **Step 2: Run them to see them fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~GunSearchTests|FullyQualifiedName~ScriptedBrainTests"`
Expected: build errors (`GunSearch`, `Search`, `GunClaims`, `RetreatGoal`).

- [ ] **Step 3: `GunSearch`**

```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// The no-gun chain's search (ai.md §4.1 [L]; ruling "The no-gun chain"): GoForGunChance rolled once per combat on the
/// AI's own generator; the nearest usable weapon lying in the world (landed, not gone, not claimed by another AI, not
/// empty unless this AI has a spare of its kind, never a BarabbasWeapon) within <see cref="SearchRadius"/> units by
/// route (straight without navigation; ties: the nearer by line, then the lower id); RunPickupChance rolled once per
/// item that comes into reach while it runs. The weapons nearer than ai.md's 30 count too (ruling).
/// </summary>
public sealed class GunSearch(Random random)
{
    public const float SearchRadius = 200;

    /// <summary>A run for a gun that has not got it after this many ticks is given up (ours).</summary>
    public const int GiveUpTicks = 600;

    private readonly HashSet<int> _runRolled = new();

    /// <summary>This combat's GoForGunChance roll (null: not rolled yet).</summary>
    public bool? Rolled { get; private set; }

    /// <summary>The weapon it runs for (null: none); <see cref="Since"/>: the world tick the run began.</summary>
    public WorldItem? Item { get; private set; }
    public int Since { get; private set; }

    public bool Roll(int chance)
    {
        Rolled ??= random.Next(100) < chance;
        return Rolled.Value;
    }

    public void Take(WorldItem item, int tick) => (Item, Since) = (item, tick);
    public void Drop() => Item = null;

    public void Reset()
    {
        Rolled = null;
        Item = null;
    }

    public bool RunPickup(WorldItem item, int chance) => _runRolled.Add(item.Id) && random.Next(100) < chance;

    public static bool Usable(Fighter self, Weapon weapon) =>
        (weapon.Class.Data.Flags & WeaponFlags.BarabbasWeapon) == 0
        && (!weapon.Empty || weapon.CanReload(self.Inventory.Spares(weapon.Class.UsesCells)));

    public static WorldItem? Find(CombatWorld world, Fighter self, Func<Vector3, Vector3, float, float?>? pathDistance,
        Func<WorldItem, bool> claimed)
    {
        WorldItem? best = null;
        float bestPath = float.MaxValue, bestLine = float.MaxValue;
        foreach (var item in world.Items)
        {
            if (item.Weapon is not { } weapon || item.Gone || !item.Landed || claimed(item) || !Usable(self, weapon)) continue;
            var at = Pickups.HandlePoint(item);
            float line = Vector3.Distance(self.Position, at);
            if (line > SearchRadius) continue;
            float? path = pathDistance is null ? line : pathDistance(self.Position, at, SearchRadius);
            if (path is not { } p || p > SearchRadius) continue;
            if (p > bestPath || p == bestPath && (line > bestLine || line == bestLine && item.Id > best!.Id)) continue;
            (best, bestPath, bestLine) = (item, p, line);
        }
        return best;
    }

    public void Hash(StateHasher h)
    {
        h.Add(Rolled is null ? -1 : Rolled.Value ? 1 : 0);
        h.Add(Item?.Id ?? -1);
        h.Add(Since);
        h.Add(_runRolled.Count);
        foreach (int id in _runRolled.Order()) h.Add(id);
    }
}
```

- [ ] **Step 4: The chain in `ScriptedBrain`**

`Search = new GunSearch(_gunRandom);` in the constructor (after `Gun`). `GoTo` gains `string path = PursuitPath`: an
errand of another name is dropped first (`if (_errand is not null && _errand.Path.Name != path) DropErrand();`) and the
new errand's `PatrolPath` carries that name, so its path errors are logged `nopath <character> getgun #1` /
`… retreat #1`. In `Fight`'s mode recompute, `if (mode != CombatMode.NoGun) EndGunRun();` and the
`ReportMeleeInterim` line goes; the switch gains `case CombatMode.NoGun: return NoGun(world, self, target, name);` and
`case CombatMode.RunForAlarm: if (Ai.RunForAlarm()) return CombatIntent.None; break;` (none ready: shoot).
```csharp
    /// <summary>
    /// Ruling "The no-gun chain": a run for a claimed gun (picked up once in reach; given up when the gun is gone, no longer
    /// usable, unreachable — a path error — or after <see cref="GunSearch.GiveUpTicks"/>); else, once per combat,
    /// GoForGunChance and the search; else the CMBT no-gun behaviour: Melee (the melee body), Retreat
    /// (<see cref="Retreat"/>), RunForAlarm (an alarm run; none ready: the melee body).
    /// </summary>
    private CombatIntent NoGun(CombatWorld world, Fighter self, Fighter target, string name)
    {
        if (Search.Item is { } item)
        {
            if (item.Gone || !GunSearch.Usable(self, item.Weapon!) || _world.Tick - Search.Since > GunSearch.GiveUpTicks) EndGunRun();
            else if (Pickups.InReach(self, item))
            {
                DropErrand();
                Activity = $"get gun {item}";
                return Gun.PickUpInReach(world, self) ?? CombatIntent.None;
            }
            else
            {
                var move = GoTo(self, Pickups.HandlePoint(item), run: true, GunPath);
                if (_arrived && !Pickups.InReach(self, item)) EndGunRun();   // a path error ended the errand
                else
                {
                    LeaveMelee();
                    Activity = $"get gun {item}";
                    return new CombatIntent(move);
                }
            }
        }
        else if (Search.Rolled is null && Search.Roll(Ai.Profile.Class.GoForGunChance)
                 && GunSearch.Find(world, self, Ai.PathDistance, i => _world.Brains.GunClaims.TryGetValue(i, out var by) && by != self) is { } found)
        {
            _world.Brains.Claim(found, self);
            Search.Take(found, _world.Tick);
            return NoGun(world, self, target, name);
        }
        switch (Ai.Profile.Combat.NoGun)
        {
            case NoGunBehavior.Retreat:
                return Retreat(world, self, target, name);
            case NoGunBehavior.RunForAlarm when Ai.RunForAlarm():
                return CombatIntent.None;
        }
        return HandToHand(world, self, target, name);
    }

    private void EndGunRun()
    {
        if (Search.Item is not null) DropErrand();
        Search.Drop();
        _world.Brains.Release(Character.Fighter);
    }
```
Leaving combat (the non-fight path of `Think`) calls `EndGunRun(); Search.Reset(); _retreatFrom = null;`. `Restart`
and `DoPath` call `EndGunRun()` too. The run pickup wraps every intent whose movement comes from an errand in run
mode:
```csharp
    /// <summary>RunPickupChance [L]: running without a usable gun past a usable weapon in reach, once per item, it presses pickup.</summary>
    private CombatIntent RunPickup(CombatWorld world, Fighter self, CombatIntent intent)
    {
        if (!intent.Move.Moving || intent.Move.Walk || MeleeSwitch.UsableGun(self)) return intent;
        if (Pickups.Nearest(world, self) is not { Weapon: { } w } item || !GunSearch.Usable(self, w)
            || _world.Brains.GunClaims.TryGetValue(item, out var by) && by != self) return intent;
        return Search.RunPickup(item, Ai.Profile.Class.RunPickupChance) ? intent with { PickUp = true } : intent;
    }
```
applied to the results of `GoTo`-based returns in `Fight` (close in, charge, retreat, get gun) and the pursuit errand.
Retreat:
```csharp
    private Vector3? _retreatFrom, _retreatTo;

    /// <summary>
    /// Ruling "Retreat": legs of <see cref="RetreatStep"/> straight away from the target (else ±45°, else ±90°) while the
    /// target is within the profile's medium range, at most <see cref="RetreatMax"/> in all; beyond the medium range it
    /// faces the target; at the end, or cornered (no walkable leg), it fights hand to hand.
    /// </summary>
    private CombatIntent Retreat(CombatWorld world, Fighter self, Fighter target, string name)
    {
        _retreatFrom ??= self.Position;
        float distance = Vector2.Distance(self.Ground, target.Ground);
        if (_errand is { Path.Name: RetreatPath } && _retreatTo is { } to)
        {
            LeaveMelee();
            Activity = $"retreat {name}";
            return new CombatIntent(GoTo(self, to, run: true, RetreatPath));
        }
        if (Vector3.Distance(self.Position, _retreatFrom.Value) >= RetreatMax) return HandToHand(world, self, target, name);
        if (distance >= Ai.Profile.Combat.MediumRange)
        {
            LeaveMelee();
            Activity = $"stare {name}";
            var face = target.Ground - self.Ground;
            return new CombatIntent(new MovementIntent(Vector2.Zero, Face: face.LengthSquared() > 1e-6f ? Vector2.Normalize(face) : null));
        }
        if (RetreatGoal(Melee.Ground!, self, target) is not { } goal) return HandToHand(world, self, target, name);
        _retreatTo = goal;
        LeaveMelee();
        Activity = $"retreat {name}";
        return new CombatIntent(GoTo(self, goal, run: true, RetreatPath));
    }

    public static Vector3? RetreatGoal(IMeleeGround ground, Fighter self, Fighter target, float step = RetreatStep)
    {
        var away = self.Ground - target.Ground;
        float baseAngle = away.LengthSquared() > 1e-6f ? MathF.Atan2(away.X, away.Y) : self.Facing + MathF.PI;
        foreach (float turn in new[] { 0f, 45, -45, 90, -90 })
        {
            float a = baseAngle + turn * MathF.PI / 180;
            var to = self.Position + new Vector3(MathF.Sin(a), 0, MathF.Cos(a)) * step;
            if (ground.Walkable(self, self.Position, to)) return to;
        }
        return null;
    }
```
`ScriptedBrains`: `private readonly Dictionary<WorldItem, Fighter> _claims = new();`
`public IReadOnlyDictionary<WorldItem, Fighter> GunClaims => _claims;`
`public void Claim(WorldItem item, Fighter by) => _claims[item] = by;`
`public void Release(Fighter by) { foreach (var k in _claims.Where(c => c.Value == by).Select(c => c.Key).ToList()) _claims.Remove(k); }`;
a character removed from the world releases its claims (subscribe to `world.Characters.Removed` in the constructor);
`Hash` adds the claims ordered by item id (`item.Id`, `by.Id`) and each brain's `Search.Hash`. Delete
`MeleeInterims`/`ReportMeleeInterim` and their tests' assertions.

- [ ] **Step 5: `AiBrain.RunForAlarm`, the out-of-ammo script**

```csharp
    /// <summary>
    /// The no-gun behaviour (and band behaviour) RunForAlarm (ai.md §4.1, §4.4): an alarm run to the nearest ready console
    /// (<see cref="StartAlarm"/>); the fight is left for it, the target stays the focus. False: no console within reach.
    /// </summary>
    public bool RunForAlarm()
    {
        if (StartAlarm?.Invoke() != true) return false;
        Alert.LeaveCombat(Clock);
        State = AiState.Alarm;
        Mode = CharacterPursuit.None;
        Delay = VisionDelay = 0;
        AlarmRunning = true;
        CombatTarget = null;
        WildShotDue = false;
        return true;
    }

    /// <summary>The CHAR out-of-ammo script has run in this life (the AI system runs it once, ai.md §4.1).</summary>
    public bool OutOfAmmoRan { get; set; }
```
(`Reset` clears `OutOfAmmoRan`; `Hash` adds it.) In `AiSystem.Step` (Perception), after the combat script:
```csharp
            // ai.md §4.1: the out-of-ammo script, once per life, the first time its drawn gun is empty without a spare.
            if (!ai.OutOfAmmoRan && self is { Armed: true, Weapon: { Empty: true } w } && !w.CanReload(self.Inventory.Spares(w.Class.UsesCells)))
            {
                ai.OutOfAmmoRan = true;
                QueueScript(character, _world.ScriptsOf(self).OutOfAmmo, "outofammo");
            }
```
The no-path script stays unrun (ruling "Scripts"); ai.md §5's sentence gains "(5b-4: decided, original)".

- [ ] **Step 6: Run the tests**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`
Expected: all pass.

- [ ] **Step 7: Checks, docs, commit**

Build the game; every check of Global Constraints and `LEVELS_HEADLESS=1 LEVELS_LEVELS="1 2" bash scripts/levels-check.sh`.
Expected: exit 0. The level 1 and 2 thugs (CMBT 0, no gun → melee, IfPunched) now roll GoForGunChance once per fight
and may run for a gun lying within 200 units (level 1's training weapons, a dead striker's dropped gun): note in this
plan which ai-check or playthrough stage, if any, saw a `get gun` activity, and any new tick ("Measured in Task 5").
ai.md §4.1 "Without a usable gun…" gains "As built (5b-4, `GunSearch`, `ScriptedBrain.NoGun`)".
```bash
git add src/OniNextgen.Simulation/Ai/Combat/GunSearch.cs src/OniNextgen.Simulation/Level/ScriptedBrain.cs \
  src/OniNextgen.Simulation/Ai/AiBrain.cs src/OniNextgen.Simulation/Ai/AiSystem.cs \
  tests/OniNextgen.Formats.Tests/Simulation/GunSearchTests.cs tests/OniNextgen.Formats.Tests/Simulation/ScriptedBrainTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/MeleeSwitchTests.cs tests/OniNextgen.Formats.Tests/Support/AiFights.cs \
  docs/formats/ai.md docs/superpowers/plans/2026-11-03-milestone5b4-guns-alarms.md
git commit -m "5b-4 Task 5: The no-gun chain: going for guns, retreat, running for an alarm, the out-of-ammo script" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 6: Dodging fire and the projectiles' alert radius

**Files:**
- Create: `src/OniNextgen.Simulation/Ai/Combat/FireDodge.cs`, `tests/OniNextgen.Formats.Tests/Simulation/FireDodgeTests.cs`
- Modify: `src/OniNextgen.Simulation/Level/ScriptedBrain.cs` (the dodge before everything but a startle; shooting back), `src/OniNextgen.Simulation/Ai/AiSystem.cs` (alert radius), `src/OniNextgen.Simulation/Ai/AiNoise.cs` (`AiNoiseSource.Projectile`), `docs/formats/ai.md` (§4.3 as built, §8 the measured radii)

**Interfaces:**
- Consumes: `ParticleWorld.Particles`, `Particle` (`Id`, `Alive`, `IsSlot`, `Owner`, `Position`, `Velocity` — units per tick, `Class.Data.AIDodgeRadius/AIAlertRadius`), `Fighter.Barrel()` (`AimRay(Origin, Direction)`), `Weapon.Phase`, `OnwcFiringMode.SpreadLength/SpreadWidth/SpreadSkew`, `OnccAi.Flags/DodgeReactFrames/DodgeTimeScale`, `IMeleeGround.Walkable`, `LineOfSight.Pelvis`, `T.CrouchLeft/CrouchRight` (the side rolls, `MeleeMoveTable`).
- Produces:
  - `readonly record struct FireThreat(Fighter Shooter, Vector3 From, Vector3 Direction, bool Projectile, int Key)` (`Key`: the particle id, or −1 − the shooter's id for a spread).
  - `sealed class FireDodge(OnccAi ai, Random random)` — `const int LookaheadTicks = 30, RunTicks = 30, RollPressTicks = 10, ShootBackTicks = 90; const float BodyRadius = 3, RollProbe = 15;` `int Dodges`; `string Activity`; `Fighter? ShootBackAt(int tick)`; `int ReactTicks` (DodgeReactFrames × DodgeTimeScale, rounded); `static FireThreat? Threat(CombatWorld world, Fighter self, Func<Fighter, bool> hostile)`; `CombatIntent? Think(CombatWorld world, Fighter self, Func<Fighter, bool> hostile, bool handToHand, bool usableGun, IMeleeGround ground, int tick)` (null: no dodge this tick); `IReadOnlyList<Particle> NewAlerts(CombatWorld world, Fighter self, Func<Fighter, bool> perceives)` (particles newly within their AIAlertRadius, once each); `void Hash(StateHasher h)`.
  - `ScriptedBrain.Dodge` (`FireDodge`), activities `dodge <side>`, `shoot back <name>`.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/FireDodgeTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Dodging fire (ai.md §4.3, R-Dodge; ruling "Dodging fire").</summary>
public class FireDodgeTests
{
    private static readonly OnccAi Striker = OnccAi.Default;   // RunAwayDodge | EnableMeleeFireDodge, react 20, time scale 1
    private static readonly OnccAi Comguy = OnccAi.Default with { Flags = OnccAiFlags.ShootDodge, DodgeReactFrames = 15 };

    /// <summary>A bolt that flies straight for 2 s and carries its owner, with the given AI dodge and alert radii.</summary>
    private static ParticleClassRecord Bolt(string name, float dodge, float alert) => ParticleClasses.New(name)
        .Life(2)
        .Flags(ParticleFlags1.HasDamageOwner)
        .On(ParticleEvent.Update, ParticleActionType.MoveLine)
        .Build() with { AIDodgeRadius = dodge, AIAlertRadius = alert };

    /// <summary>The bolts' library: <c>dodge</c> (dodge radius 5) and <c>alert</c> (alert radius 50, no dodge radius).</summary>
    private static ParticleLibrary Bolts() => ParticleClasses.Library(Bolt("dodge", 5, 0), Bolt("alert", 0, 50));

    /// <summary>Konoko (the shooter) at the origin facing +Z, the AI 100 units ahead facing her (a flat floor unless given).</summary>
    private static (CombatDriver D, Fighter K, Fighter Ai) Line(ICollisionWorld? level = null, ParticleLibrary? particles = null)
    {
        var d = new CombatDriver(level, null, particles ?? Bolts());
        var k = d.Add(Vector3.Zero, 0, team: Teams.Konoko, setup: CombatDriver.KonokoArmed);
        var ai = d.Add(new Vector3(0, 0, 100), MathF.PI, team: Teams.Syndicate, setup: CombatDriver.KonokoArmed);
        d.Run(1);
        return (d, k, ai);
    }

    /// <summary>A bolt of <paramref name="cls"/> flying at 3 units per tick along +Z from <paramref name="at"/>, owned by <paramref name="owner"/>.</summary>
    private static Particle Shot(CombatDriver d, Fighter owner, Vector3 at, string cls = "dodge") =>
        d.World.Spawn(cls, at, new Vector3(0, 0, 3), owner: owner);

    private static bool Hostile(Fighter self, Fighter other) => Teams.Hostile(self.Team, other.Team) || Teams.Hostile(other.Team, self.Team);

    [Fact]
    public void Only_hostile_threats_through_its_body_start_a_dodge_after_the_react_frames()
    {
        var (d, k, ai) = Line();
        var dodge = new FireDodge(Striker, new Random(1));
        var ground = new MeleeGround(d.World.Level, null);
        Shot(d, k, new Vector3(0, 12, 40));                       // straight at it, 60 units away: 20 ticks out
        int started = -1;
        for (int t = 0; t < 40 && started < 0; t++)
        {
            if (dodge.Think(d.World, ai, f => Hostile(ai, f), false, false, ground, d.World.Tick) is not null) started = t;
            d.Run(1);
        }
        Assert.InRange(started, Striker.DodgeReactFrames, Striker.DodgeReactFrames + 1);
        Assert.Equal(1, dodge.Dodges);
        Assert.StartsWith("dodge ", dodge.Activity);

        // 10 units off the line (radius 5 + body 3 < 10): no threat. A friend's shot through it: none either.
        (d, k, ai) = Line();
        Shot(d, k, new Vector3(10, 12, 40));
        Assert.Null(FireDodge.Threat(d.World, ai, f => Hostile(ai, f)));
        (d, k, ai) = Line();
        var pal = d.Add(new Vector3(0, 0, -10), 0, team: Teams.Syndicate, setup: CombatDriver.KonokoArmed);
        Shot(d, pal, new Vector3(0, 12, 40));
        Assert.Null(FireDodge.Threat(d.World, ai, f => Hostile(ai, f)));
    }

    [Fact]
    public void A_threat_that_ends_before_the_react_frames_draws_no_dodge_and_one_threat_draws_one_dodge()
    {
        var (d, k, ai) = Line();
        var dodge = new FireDodge(Striker, new Random(1));
        var ground = new MeleeGround(d.World.Level, null);
        var p = Shot(d, k, new Vector3(0, 12, 40));
        for (int t = 0; t < Striker.DodgeReactFrames - 5; t++)
        {
            Assert.Null(dodge.Think(d.World, ai, f => Hostile(ai, f), false, false, ground, d.World.Tick));
            d.Run(1);
        }
        d.World.Particles.Kill(p, raiseDie: false);
        d.Run(30);
        Assert.Null(dodge.Think(d.World, ai, f => Hostile(ai, f), false, false, ground, d.World.Tick));
        Assert.Equal(0, dodge.Dodges);
    }

    [Fact]
    public void A_dodge_never_goes_into_a_wall_or_off_a_ledge()
    {
        // A wall on the AI's left (from facing her): it rolls right; walls on both sides: no dodge.
        var leftWall = BoxCollisionWorld.Flat().Add(new Vector3(8, 0, 80), new Vector3(10, 60, 120));
        var (d, k, ai) = Line(leftWall);
        var dodge = new FireDodge(Striker, new Random(1));
        var ground = new MeleeGround(d.World.Level, null);
        Shot(d, k, new Vector3(0, 12, 40));
        CombatIntent? intent = null;
        for (int t = 0; t < 30 && intent is null; t++)
        {
            intent = dodge.Think(d.World, ai, f => Hostile(ai, f), false, false, ground, d.World.Tick);
            d.Run(1);
        }
        Assert.NotNull(intent);
        Assert.True(intent!.Value.Move.Direction.X < -0.9f, $"move {intent.Value.Move.Direction}");   // away from the wall at +X
        Assert.True(intent.Value.Move.Crouch);                                                       // a roll

        var both = BoxCollisionWorld.Flat().Add(new Vector3(8, 0, 80), new Vector3(10, 60, 120)).Add(new Vector3(-10, 0, 80), new Vector3(-8, 60, 120));
        (d, k, ai) = Line(both);
        dodge = new FireDodge(Striker, new Random(1));
        ground = new MeleeGround(d.World.Level, null);
        Shot(d, k, new Vector3(0, 12, 40));
        for (int t = 0; t < 40; t++)
        {
            Assert.Null(dodge.Think(d.World, ai, f => Hostile(ai, f), false, false, ground, d.World.Tick));
            d.Run(1);
        }
    }

    [Fact]
    public void A_shoot_dodger_with_a_gun_turns_on_the_shooter_and_a_hand_to_hand_one_dodges_only_with_the_flag()
    {
        var (d, k, ai) = Line();
        var dodge = new FireDodge(Comguy, new Random(1));
        var ground = new MeleeGround(d.World.Level, null);
        Shot(d, k, new Vector3(0, 12, 40));
        for (int t = 0; t < 30; t++)
        {
            Assert.Null(dodge.Think(d.World, ai, f => Hostile(ai, f), false, usableGun: true, ground, d.World.Tick));
            d.Run(1);
        }
        Assert.Same(k, dodge.ShootBackAt(d.World.Tick));
        Assert.Null(dodge.ShootBackAt(d.World.Tick + FireDodge.ShootBackTicks));
        // Hand to hand: a class without EnableMeleeFireDodge does not dodge.
        (d, k, ai) = Line();
        var noMelee = new FireDodge(OnccAi.Default with { Flags = OnccAiFlags.RunAwayDodge }, new Random(1));
        Shot(d, k, new Vector3(0, 12, 40));
        for (int t = 0; t < 40; t++)
        {
            Assert.Null(noMelee.Think(d.World, ai, f => Hostile(ai, f), handToHand: true, false, new MeleeGround(d.World.Level, null), d.World.Tick));
            d.Run(1);
        }
    }

    [Fact]
    public void A_firing_spread_covers_who_stands_in_it()
    {
        // w1's spread: length 180, width 3, skew 0.105 (weapons.md §6.2); Konoko fires at the AI 100 units ahead.
        var (d, k, ai) = Line(particles: WeaponClasses.Library());
        k.Arm(new Weapon(WeaponClasses.Pistol(), 10, true));   // WeaponClasses.Mode's defaults are w1's spread
        d.Hold(k, new CombatIntent(MovementIntent.None, Fire: true, AimPoint: LineOfSight.Pelvis(ai)));
        d.RunUntil(() => k.Weapon!.Phase == WeaponPhase.Firing, 60);
        Assert.Equal(k, FireDodge.Threat(d.World, ai, f => Hostile(ai, f))!.Value.Shooter);
        ai.Controller.Teleport(new Vector3(40, 0, 100));   // 40 across at 100 along: outside 1.5 + 100 × 0.105 + 3
        d.Run(1);
        Assert.Null(FireDodge.Threat(d.World, ai, f => Hostile(ai, f)));
    }

    [Fact]
    public void A_projectile_passing_within_its_alert_radius_alerts_once()
    {
        var (d, k, ai) = Line();
        var dodge = new FireDodge(Striker, new Random(1));
        Shot(d, k, new Vector3(40, 12, 60), "alert");   // 40 across: within its alert radius 50
        Assert.Single(dodge.NewAlerts(d.World, ai, f => Hostile(ai, f)));
        d.Run(1);
        Assert.Empty(dodge.NewAlerts(d.World, ai, f => Hostile(ai, f)));
    }
}
```

- [ ] **Step 2: Run them to see them fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter FullyQualifiedName~FireDodgeTests`
Expected: build errors (`FireDodge`, `ParticleClasses.Projectile`).

- [ ] **Step 3: Write `FireDodge`**

```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Simulation;

/// <summary>A projectile or firing spread that would hit the AI (ai.md §4.3).</summary>
public readonly record struct FireThreat(Fighter Shooter, Vector3 From, Vector3 Direction, bool Projectile, int Key);

/// <summary>
/// Dodging fire (ai.md §4.3, R-Dodge; ruling "Dodging fire"): a hostile projectile (a particle class with an
/// AIDodgeRadius) whose straight path over the next <see cref="LookaheadTicks"/> passes within its dodge radius +
/// <see cref="BodyRadius"/> of the AI's pelvis, or a hostile weapon firing with the AI inside its spread (along the
/// barrel within SpreadLength, across within SpreadWidth/2 + along × SpreadSkew + <see cref="BodyRadius"/>), is a
/// threat; once a threat has lasted the class's DodgeReactFrames × DodgeTimeScale it dodges once for it: RunAwayDodge
/// rolls (crouch + side) or, without the roll, runs sideways for <see cref="RunTicks"/>, away from the line first, never
/// onto ground <see cref="IMeleeGround"/> refuses; ShootDodge with a usable gun turns on the shooter for
/// <see cref="ShootBackTicks"/> (<see cref="ShootBackAt"/>), else dodges as RunAwayDodge. Hand to hand only with
/// EnableMeleeFireDodge. DodgeWeightScale is read but not applied (no evidence how).
/// </summary>
public sealed class FireDodge(OnccAi ai, Random random)
{
    public const int LookaheadTicks = 30, RunTicks = 30, RollPressTicks = 10, ShootBackTicks = 90;
    public const float BodyRadius = 3, RollProbe = 15;

    private readonly HashSet<int> _alerted = new();
    private int _threatKey = int.MinValue, _threatSince = -1, _dodgedKey = int.MinValue, _until = -1, _side;
    private bool _roll, _shootBack;
    private Fighter? _shooter;
    private Vector2 _direction;

    public int Dodges { get; private set; }
    public string Activity { get; private set; } = "";
    public int ReactTicks => Math.Max(0, (int)MathF.Round(ai.DodgeReactFrames * ai.DodgeTimeScale));

    public Fighter? ShootBackAt(int tick) => _shootBack && tick < _until ? _shooter : null;

    public static FireThreat? Threat(CombatWorld world, Fighter self, Func<Fighter, bool> hostile)
    {
        var body = LineOfSight.Pelvis(self);
        FireThreat? best = null;
        float bestDistance = float.MaxValue;
        foreach (var p in world.Particles.Particles)
        {
            if (!p.Alive || p.IsSlot || p.Class.Data.AIDodgeRadius <= 0 || p.Owner is not { } owner || owner == self || !hostile(owner)) continue;
            var to = p.Position + p.Velocity * LookaheadTicks;
            if (Closest(p.Position, to, body) > p.Class.Data.AIDodgeRadius + BodyRadius) continue;
            float d = Vector3.Distance(p.Position, body);
            if (d < bestDistance) (best, bestDistance) = (new FireThreat(owner, p.Position, Vector3.Normalize(p.Velocity), true, p.Id), d);
        }
        if (best is not null) return best;
        foreach (var f in world.Fighters)
        {
            if (f == self || !f.Alive || !hostile(f) || f.Weapon is not { } w || w.Phase is not (WeaponPhase.Firing or WeaponPhase.Warmup)
                || f.Barrel() is not { } barrel) continue;
            var mode = w.Class.Data.FiringModes[0];
            var rel = body - barrel.Origin;
            float along = Vector3.Dot(rel, barrel.Direction);
            if (along < 0 || along > mode.SpreadLength) continue;
            float across = (rel - barrel.Direction * along).Length();
            if (across > mode.SpreadWidth / 2 + along * mode.SpreadSkew + BodyRadius) continue;
            if (along < bestDistance) (best, bestDistance) = (new FireThreat(f, barrel.Origin, barrel.Direction, false, -1 - f.Id), along);
        }
        return best;
    }

    public CombatIntent? Think(CombatWorld world, Fighter self, Func<Fighter, bool> hostile, bool handToHand, bool usableGun,
        IMeleeGround ground, int tick)
    {
        bool runAway = (ai.Flags & OnccAiFlags.RunAwayDodge) != 0, shootDodge = (ai.Flags & OnccAiFlags.ShootDodge) != 0;
        if (!runAway && !shootDodge || handToHand && (ai.Flags & OnccAiFlags.EnableMeleeFireDodge) == 0) return null;
        if (tick < _until && _direction != Vector2.Zero) return Carry(self, tick);
        if (Threat(world, self, hostile) is not { } threat)
        {
            _threatKey = int.MinValue;
            _threatSince = -1;
            return null;
        }
        if (threat.Key != _threatKey) (_threatKey, _threatSince) = (threat.Key, tick);
        if (tick - _threatSince < ReactTicks || _dodgedKey == threat.Key) return null;
        _dodgedKey = threat.Key;
        _shooter = threat.Shooter;
        if (shootDodge && usableGun)
        {
            Dodges++;
            (_until, _roll, _direction, _shootBack) = (tick + ShootBackTicks, false, Vector2.Zero, true);
            Activity = "shoot back";
            return null;
        }
        // Away from the line first: the side of the AI off the threat's line, then the other.
        var line = new Vector2(threat.Direction.X, threat.Direction.Z);
        var off = new Vector2(self.Position.X - threat.From.X, self.Position.Z - threat.From.Z);
        float cross = line.X * off.Y - line.Y * off.X;
        int first = cross > 0 ? 1 : cross < 0 ? -1 : random.Next(2) * 2 - 1;
        foreach (int side in new[] { first, -first })
        {
            var dir = Vector2.Normalize(new Vector2(-line.Y, line.X) * side);
            var to = self.Position + new Vector3(dir.X, 0, dir.Y) * RollProbe;
            if (!ground.Walkable(self, self.Position, to)) continue;
            bool canRoll = self.Moves.Candidates(self.Controller.State, side > 0 ? T.CrouchLeft : T.CrouchRight, self.Controller.Varient).Count > 0;
            Dodges++;
            (_until, _roll, _direction, _side, _shootBack) = (tick + (canRoll ? RollPressTicks : RunTicks), canRoll, dir, side, false);
            Activity = $"dodge {(side > 0 ? "left" : "right")}";
            return Carry(self, tick);
        }
        return null;
    }

    private CombatIntent Carry(Fighter self, int tick)
    {
        if (_roll && self.Controller.Animation.Type is T.CrouchLeft or T.CrouchRight) _until = tick;   // the roll started: let it play
        return new CombatIntent(new MovementIntent(_direction, Crouch: _roll), Target: _shooter);
    }

    public IReadOnlyList<Particle> NewAlerts(CombatWorld world, Fighter self, Func<Fighter, bool> perceives)
    {
        var body = LineOfSight.Pelvis(self);
        var found = new List<Particle>();
        foreach (var p in world.Particles.Particles)
        {
            if (!p.Alive || p.IsSlot || p.Class.Data.AIAlertRadius <= 0 || p.Owner is not { } owner || owner == self || !perceives(owner)) continue;
            if (Vector3.Distance(p.Position, body) <= p.Class.Data.AIAlertRadius && _alerted.Add(p.Id)) found.Add(p);
        }
        if (_alerted.Count > 256) _alerted.IntersectWith(world.Particles.Particles.Where(p => p.Alive).Select(p => p.Id));
        return found;
    }

    private static float Closest(Vector3 a, Vector3 b, Vector3 p)
    {
        var ab = b - a;
        float t = ab.LengthSquared() < 1e-8f ? 0 : Math.Clamp(Vector3.Dot(p - a, ab) / ab.LengthSquared(), 0, 1);
        return Vector3.Distance(a + ab * t, p);
    }

    public void Hash(StateHasher h)
    {
        h.Add(_threatKey);
        h.Add(_threatSince);
        h.Add(_dodgedKey);
        h.Add(_until);
        h.Add(_side | (_roll ? 4 : 0) | (_shootBack ? 8 : 0));
        h.Add(_direction.X);
        h.Add(_direction.Y);
        h.Add(_shooter?.Id ?? -1);
        h.Add(Dodges);
        foreach (int id in _alerted.Order()) h.Add(id);
    }
}
```
(The side rolls are relative to facing: the AI faces the shooter through `Target`, so "left" is the shooter's line's
left as the AI sees it; `side > 0` ↔ `CrouchLeft`. The test pins the direction against a wall; if the sign comes out
mirrored, swap the animation choice, not the walkable side test.)

- [ ] **Step 4: Wire it into `ScriptedBrain` and `AiSystem`**

`ScriptedBrain`: `public FireDodge Dodge { get; }` built after `Search`: `Dodge = new FireDodge(Ai.Profile.Class, _gunRandom);`.
In `Think`, right after the startle/taunt block (a startle plays out first) and before the job/fight dispatch:
```csharp
        // Ruling "Dodging fire": never while lying, attacking, reloading or panicking.
        bool free = decision.State != AiState.Panic && Reactions.StanceOf(self.Controller) != Stance.Fallen
                    && !MeleeAi.Attacking(self) && !self.Reloading;
        if (free && Dodge.Think(world, self, f => _world.Ai.Perceives(this, self, f), _melee && decision.Fight is not null,
                MeleeSwitch.UsableGun(self), Melee.Ground!, _world.Tick) is { } dodge)
        {
            Activity = Dodge.Activity;
            return dodge;
        }
        if (free && Dodge.ShootBackAt(_world.Tick) is { Alive: true } shooter && MeleeSwitch.UsableGun(self)
            && Gun.Hold(self, shooter, _world.Tick) is { } back)
        {
            Activity = $"shoot back {_world.NameOf(shooter)}";
            return back;
        }
```
(`_world.Ai` is the level's `AiSystem`; `Perceives` covers teams, the forced target and ignore-player.)
`AiSystem.Step` (Perception), after hearing:
```csharp
            // Ruling "Dodging fire": a hostile projectile within its AIAlertRadius is a danger noise, once per particle.
            foreach (var p in brain.Dodge.NewAlerts(_world.Combat, self, f => Perceives(brain, self, f)))
                ai.Hear(new HeardNoise(new AiNoise(AiSoundType.Danger, p.Position, p.Class.Data.AIAlertRadius, p.Owner, null, _world.Tick,
                    AiNoiseSource.Projectile), ContactKind.DangerSound, ContactStrength.Strong, p.Position, p.Owner), true);
```
(`AiNoiseSource` gains `Projectile`.) `ScriptedBrains.Hash` adds `brain.Dodge.Hash` (Task 8 completes the hash).

- [ ] **Step 5: Measure the data's radii**

Add a real-data assertion to `tests/OniNextgen.Formats.Tests/RealDataTests/AiDataRealDataTests.cs`:
```csharp
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Shot_particles_carry_their_ai_dodge_and_alert_radii()
    {
        // The projectile each level 1–3 enemy weapon's shot slot emits (its first emitter's class): its AI radii.
        var sets = new List<string>();
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            sets.Add(string.Join(", ", new[] { "w1_tap", "w2_sap", "w3_phr", "w7_scc" }.Select(name =>
            {
                var slot = armory.Find(name)!.Data.Slots.First(s => s.IsShot);
                var shot = armory.Particles.Find(armory.Particles.Find(slot.ClassName)!.Data.Emitters[0].ClassName)!.Data;
                return $"{shot.Name} {shot.AIDodgeRadius:0.##}/{shot.AIAlertRadius:0.##}";
            })));
        }
        Assert.Equal(sets[0], sets[^1]);   // AE = vanilla
        Assert.Equal("MEASURED", sets[0]);
    }
```
Run it with the data (`dotnet test --filter Shot_particles_carry`); it fails printing the actual string; put that
string in place of `MEASURED` (the four projectiles with their dodge/alert radii) and into ai.md §4.3 and §8.

- [ ] **Step 6: Run the tests and checks**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test` (with data).
Expected: all pass. Build the game; every check of Global Constraints: exit 0; the range lines are unchanged
(sparring partners have no `FireDodge`); record any ai-check or playthrough tick that moved ("Measured in Task 6").

- [ ] **Step 7: Docs and commit**

ai.md §4.3 gains "As built (5b-4, `FireDodge`)": the threat tests, react ticks per class, the roll/run, ShootDodge,
the alert noise, DodgeWeightScale unused, the measured radii.
```bash
git add src/OniNextgen.Simulation/Ai/Combat/FireDodge.cs src/OniNextgen.Simulation/Level/ScriptedBrain.cs \
  src/OniNextgen.Simulation/Ai/AiSystem.cs src/OniNextgen.Simulation/Ai/AiNoise.cs \
  tests/OniNextgen.Formats.Tests/Simulation/FireDodgeTests.cs tests/OniNextgen.Formats.Tests/Support/ParticleClasses.cs \
  tests/OniNextgen.Formats.Tests/RealDataTests/AiDataRealDataTests.cs docs/formats/ai.md \
  docs/superpowers/plans/2026-11-03-milestone5b4-guns-alarms.md
git commit -m "5b-4 Task 6: Dodging fire and the projectiles' alert radius" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 7: The alarm state: ignoring, fighting back, resuming, re-planning

**Files:**
- Modify: `src/OniNextgen.Simulation/Ai/AiBrain.cs` (`TookDamage`, `FightBack`, `AlarmFightUntil`; the 5b-1 stand-in removed), `src/OniNextgen.Simulation/Ai/AiSystem.cs` (damage taken), `src/OniNextgen.Simulation/Level/ScriptedBrain.cs` (the run survives the fight-back; re-plans; a console no longer ready; band RunForAlarm), `tests/OniNextgen.Formats.Tests/Simulation/AlarmTests.cs`, `docs/formats/ai.md` (§4.4 as built 5b-4, §3.1's `ai2_doalarm` row)
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/AlarmStateTests.cs`

**Interfaces:**
- Consumes: `CombatProfile.Alarm` (`EnemyIgnoreDistance`, `EnemyAttackDistance`, `DamageThreshold`, `FightTimer`), `ConsoleState.Ready`, `NavMover.State/Reset`, `PathFollower.Resume`.
- Produces:
  - `AiBrain`: `void TookDamage(Fighter attacker, int damage)`; `int AlarmFightUntil { get; }` (−1: not fighting back); `int AlarmDamage { get; }`.
  - `ScriptedBrain`: `const int AlarmRepaths = 3`; `int AlarmErrors { get; }`; the give-up clock paused while fighting back.

- [ ] **Step 1: Write the failing tests**

In `AlarmTests.cs`, `Runner` gains `CharacterTeam team = CharacterTeam.TCTF` (the placement's team) and becomes
`internal static`; `Rooms` and `TwoConsoles` become `internal static`. Create
`tests/OniNextgen.Formats.Tests/Simulation/AlarmStateTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The alarm state (ai.md §4.4, R-Alarm; ruling "The alarm state").</summary>
public class AlarmStateTests
{
    /// <summary>A 100 × 4-cell hall; alarm console 4 at x 380; a Syndicate runner at x 8 sent to it (Konoko far away, unseen).</summary>
    private static (LevelWorld World, ScriptedBrain Runner) Run()
    {
        var hall = NavWorlds.FromMap(4, Enumerable.Repeat(new string('.', 100), 4).ToArray());
        var console = ConsoleTests.Facing(7000, 4, 380, 12, ConsoleFlags.InitialActive | ConsoleFlags.IsAlarm, true);
        var (world, runner) = AlarmTests.Runner(hall, new Vector3(8, 0, 6), new[] { console }, team: CharacterTeam.Syndicate);
        Assert.True(world.Scripts.Execute("ai2_doalarm runner 4").Ok);
        world.Step();
        Assert.Equal(AiState.Alarm, runner.State);
        return (world, runner);
    }

    [Fact]
    public void Damage_past_the_threshold_fights_back_for_the_fight_timer_then_resumes_the_run()
    {
        var (world, runner) = Run();
        var her = world.Player!;
        her.Controller.Teleport(runner.Character.Fighter.Position + new Vector3(30, 0, 0));
        var alarm = runner.Ai.Profile.Combat.Alarm;
        Assert.Equal((80f, 0f, 30, 360), (alarm.EnemyIgnoreDistance, alarm.EnemyAttackDistance, alarm.DamageThreshold, alarm.FightTimer));
        runner.Ai.TookDamage(her, 10);
        runner.Ai.TookDamage(her, 10);
        world.Step();
        Assert.Equal(AiState.Alarm, runner.State);
        Assert.Equal(20, runner.Ai.AlarmDamage);
        runner.Ai.TookDamage(her, 10);
        world.Step();
        Assert.Equal(AiState.Combat, runner.State);
        Assert.Same(her, runner.Ai.CombatTarget);
        Assert.NotNull(runner.Alarm);                       // the run is kept
        Assert.True(runner.Ai.AlarmRunning);
        int fightEnds = runner.Ai.AlarmFightUntil;
        for (int i = 0; i < alarm.FightTimer - 5; i++) world.Step();
        Assert.Equal(AiState.Combat, runner.State);
        for (int i = 0; i < 10; i++) world.Step();
        Assert.Equal(AiState.Alarm, runner.State);
        Assert.Equal(0, runner.Ai.AlarmDamage);
        for (int i = 0; i < 1200 && runner.Alarm is not null; i++) world.Step();
        Assert.False(world.Consoles.WithId(4).Single().Ready);   // it got there and used it
    }

    [Fact]
    public void A_hostile_beyond_the_ignore_distance_changes_only_the_alert()
    {
        var (world, runner) = Run();
        var her = world.Player!;
        her.Controller.Teleport(runner.Character.Fighter.Position + new Vector3(150, 0, 0));
        for (int i = 0; i < 120; i++) world.Step();
        Assert.Equal(AiState.Alarm, runner.State);
        Assert.True(runner.Ai.Alert.Level >= CharacterAlert.High);
    }

    [Fact]
    public void Knocked_down_it_gets_up_and_runs_on()
    {
        var (world, runner) = Run();
        for (int i = 0; i < 30; i++) world.Step();
        var self = runner.Character.Fighter;
        self.Controller.TryStart(T.KnockdownHead, force: true);
        for (int i = 0; i < 600 && runner.Alarm is not null; i++) world.Step();
        Assert.Null(runner.Alarm);
        Assert.False(world.Consoles.WithId(4).Single().Ready);
    }

    [Fact]
    public void Three_path_errors_re_plan_and_the_fourth_gives_up()
    {
        // The door locks after the run starts: each plan fails at once; after two errors it opens again and the run goes on.
        var nav = NavWorlds.FromMap(4,
            "............D............",
            "............D............",
            "............D............",
            "............D............");
        var console = ConsoleTests.Facing(7000, 6, 88, 10, ConsoleFlags.InitialActive | ConsoleFlags.IsAlarm, true);
        var (world, runner) = AlarmTests.Runner(nav, new Vector3(8, 0, 6), new[] { console },
            new[] { NavWorlds.Door(1, new Vector3(48, 0, 6), yaw: 90, radius: 5) });
        world.Scripts.Execute("ai2_doalarm runner 6");
        world.Step();
        world.Scripts.Execute("door_lock 1");
        for (int i = 0; i < 60 && runner.AlarmErrors < 2; i++) world.Step();
        Assert.Equal(2, runner.AlarmErrors);
        Assert.NotNull(runner.Alarm);
        Assert.Empty(world.Brains.PathErrors);
        world.Scripts.Execute("door_unlock 1");
        for (int i = 0; i < 900 && runner.Alarm is not null; i++) world.Step();
        Assert.False(world.Consoles.WithId(6).Single().Ready);
        Assert.Empty(world.Brains.PathErrors);
    }

    [Fact]
    public void A_console_used_by_someone_else_ends_the_run()
    {
        var (world, runner) = Run();
        world.Consoles.Use(world.Player!, world.Consoles.WithId(4).Single());
        world.Step();
        world.Step();
        Assert.Null(runner.Alarm);
        Assert.Equal(AiState.Job, runner.State);
    }
}
```
5b-2's `A_path_error_gives_the_alarm_run_up` keeps its assertions with its loop limit raised from 30 to 120 ticks (four
failed plans now; still one `nopath runner alarm 6 #1` line). `ConsoleTests.Facing` and `NavWorlds.Door` are the
helpers `AlarmTests` already uses.

- [ ] **Step 2: Run them to see them fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~AlarmStateTests|FullyQualifiedName~AlarmTests"`
Expected: build errors (`TookDamage`, `AlarmDamage`, `AlarmFightUntil`, `AlarmErrors`).

- [ ] **Step 3: The alarm state in `AiBrain`**

```csharp
    /// <summary>The clock until which it fights back during an alarm run (−1: not fighting back) [L].</summary>
    public int AlarmFightUntil { get; private set; } = -1;

    /// <summary>Damage taken during the current alarm run since it last fought back.</summary>
    public int AlarmDamage { get; private set; }

    /// <summary>
    /// It took <paramref name="damage"/> from <paramref name="attacker"/> (a hit or a shot; the AI system). During an alarm
    /// run the damage adds up; at the CMBT damage threshold it fights back (ai.md §4.4 [L]).
    /// </summary>
    public void TookDamage(Fighter attacker, int damage)
    {
        if (State != AiState.Alarm || !AlarmRunning || damage <= 0) return;
        AlarmDamage += damage;
        if (AlarmDamage >= Profile.Combat.Alarm.DamageThreshold && attacker.Alive) FightBack(Knowledge.Find(attacker) ?? Knowledge.Hurt(attacker, true, Clock));
    }

    /// <summary>R-Alarm [L]: combat with <paramref name="contact"/> for the CMBT fight timer; the run is kept and resumed after.</summary>
    private void FightBack(AiContact contact)
    {
        AlarmDamage = 0;
        Alert.Raise(CharacterAlert.Combat, Clock);
        EnterCombat(contact);
        AlarmFightUntil = Clock + Profile.Combat.Alarm.FightTimer;
    }

    /// <summary>The fight-back is over (its time, or its target died or was lost): back to the alarm run.</summary>
    private void ResumeAlarm()
    {
        AlarmFightUntil = -1;
        AlarmDamage = 0;
        Alert.LeaveCombat(Clock);
        State = AiState.Alarm;
        CombatTarget = null;
        Focus = null;
        LostSince = DeadTargetUntil = -1;
        WildShotDue = false;
    }
```
`Notify`'s two `AiState.Alarm` cases become one:
```csharp
            case AiState.Alarm:
                // R-Alarm [L]: beyond the ignore distance only the alert; nearer than the attack distance (0 in every
                // profile) it fights back; damage past the threshold too (TookDamage).
                if (contact == Knowledge.Top) Alert.Raise(AiAlert.For(contact.Kind), Clock);
                if (contact.Character is { Alive: true } c && Distance(c) < Profile.Combat.Alarm.EnemyAttackDistance) FightBack(contact);
                break;
```
`Tick`, before `SwitchTarget`: `if (AlarmFightUntil >= 0 && (Clock >= AlarmFightUntil || !AlarmRunning || State != AiState.Combat)) { if (AlarmRunning) ResumeAlarm(); else AlarmFightUntil = -1; }`.
`TargetDied` and `LostContact` start with `if (AlarmFightUntil >= 0 && AlarmRunning) { ResumeAlarm(); return; }`.
`Reset` and `ReturnToJob` clear both. `Hash` adds them.
`AiSystem.Step` (Perception), in the hurt loops: `ai.TookDamage(hit.Attacker, hit.Damage)` and
`ai.TookDamage(owner, shot.Damage)` inside the existing loops, i.e. for the same hits and shots that are knowledge
(damage > 0, not by a friend, not ignored: a friend's stray shot never makes it fight that friend) — before `ai.Hurt`, so a hurt that starts the fight-back is not also a plain contact first.

- [ ] **Step 4: The run in `ScriptedBrain`**

- Fighting back keeps `Alarm`, `Current` (the alarm path) and `Ai.AlarmRunning`: nothing ends them on entering combat
  (check `Fight`, `LeaveMelee`, `DropErrand`: none touches `Current`).
- The give-up clock pauses: at the top of `Think`, `if (Alarm is not null && Ai.State == AiState.Combat) _alarmUntil++;`.
- Coming back: `if (decision.State is AiState.Job or AiState.Alarm && _last != decision.State) Current?.Resume(self.Ground);`
  (was Job only).
- Re-plans and a console no longer ready, in `Follow`:
```csharp
        if (Alarm is { Ready: false })
        {
            EndAlarm();   // R-Alarm: used or switched off by someone else
            StartJob();
            Activity = Current?.Activity ?? "idle";
            return CombatIntent.None;
        }
        var move = Current.Step(_world, self);
        if (Alarm is not null && Current.Nav is { State: NavMoveState.Failed } nav)
        {
            if (++AlarmErrors <= AlarmRepaths)
            {
                nav.Reset();   // R-Alarm [L]: re-plan from where it stands
                return CombatIntent.None;
            }
            _world.Brains.ReportPathError(Character, Current.Path, Current.Index);
            EndAlarm();
            StartJob();
            Activity = Current?.Activity ?? "idle";
            return CombatIntent.None;
        }
```
  (`AlarmErrors` is reset by `DoAlarm`.) If a reset mover does not plan again by itself on its next step, call
  `Current.Resume(self.Ground)` instead of `nav.Reset()` — the test pins the behaviour, not the call.
- `Fight`'s band mode `RunForAlarm` calls `Ai.RunForAlarm()` (Task 5) and returns `CombatIntent.None` when it starts.
- `Hash` (ScriptedBrains) adds `AlarmErrors` and `_alarmUntil`.

- [ ] **Step 5: Run the tests, checks, docs, commit**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`. Expected: all pass.
Build the game; every check of Global Constraints and `LEVELS_HEADLESS=1 LEVELS_LEVELS="1 2" bash scripts/levels-check.sh`.
Expected: exit 0; the ai-check's alarm stages (level 1 `Bay6_Striker_1b` to console 9, level 2 `hall_striker_2`)
finish as before (they ignore the player or are not hurt). ai.md §4.4 "As built (5b-4)": the state's rules, the
constants, damage from any attacker, the paused give-up, the re-plans; §3.1's `ai2_doalarm` row "done (5b-4)".
```bash
git add src/OniNextgen.Simulation/Ai/AiBrain.cs src/OniNextgen.Simulation/Ai/AiSystem.cs src/OniNextgen.Simulation/Level/ScriptedBrain.cs \
  tests/OniNextgen.Formats.Tests/Simulation/AlarmStateTests.cs tests/OniNextgen.Formats.Tests/Simulation/AlarmTests.cs \
  docs/formats/ai.md docs/superpowers/plans/2026-11-03-milestone5b4-guns-alarms.md
git commit -m "5b-4 Task 7: The alarm state: ignoring, fighting back, resuming, re-planning" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 8: Determinism, the overlay's gun line and the docs

**Files:**
- Modify: `src/OniNextgen.Simulation/Level/ScriptedBrain.cs` (`ScriptedBrains.Hash` complete; `RetreatState` exposed for the hash), `src/OniNextgen.Simulation/Level/CharacterLabel.cs` (`Gun`), `game/src/AiDebugOverlay.cs` (`Line`: the gun line), `tests/OniNextgen.Formats.Tests/Support/MeleeSamples.cs` (`Gang(…, weapon:)`), `tests/OniNextgen.Formats.Tests/Simulation/CheckpointTests.cs`, `CharacterLabelTests.cs`, `docs/formats/ai.md` (§6, §7 R-Combat / R-Dodge / R-Alarm / R-Difficulty "as built 5b-4", §9 overlay), `docs/formats/weapons.md` (§7 R-AIWeapon: "moved into `GunAi` in 5b-4, unchanged; scripted AIs add the line of fire, the wild shot and the difficulty factor"), `docs/viewer-checklist.md` (milestone 5b-4 section), `README.md` (F11 gun line)

**Interfaces:**
- Produces: `MeleeSamples.ArmedPistols` (tests); `static string? CharacterLabel.Gun(ScriptedBrain brain)` — null while it fights hand to hand or is dead; else `<weapon> <magazine>/<max> · <mode> · <gun activity> · pulls N · dodges D` (`none` for the weapon when unarmed; `get gun pistol#12` while it runs for one; `blocked` appended while the line of fire held the last pull); `MeleeSamples.Gang(int count, …, string weapon = "")` (the guards hold it, full, 3 spare clips).

- [ ] **Step 1: Write the failing tests**

Append to `CheckpointTests.cs`:
```csharp
    private static LevelWorld GunRetryLevel(ICheckpointStore store, int savePoint)
    {
        var world = LevelWorlds.World(MeleeSamples.Gang(3, before: "if (save_point eq 1)\n{\nrestore_game\n}\n",
                after: "if (save_point eq 0)\n{\nsleep 200\nsave_game 1 autosave\n}\n", armory: MeleeSamples.ArmedPistols, sounds: Sounds(),
                gameSounds: GameSounds(), text: Text(), weapon: "pistol"),
            new LevelWorldOptions { SavePoint = savePoint, Checkpoints = store });
        world.Start();
        return world;
    }

    [Fact]
    public void Retry_mid_firefight_equals_a_fresh_load_at_that_save_point()
    {
        // Review Focus 1 (5b-4): the level saves while three armed guards shoot Konoko (bursts in flight, shot groups and
        // charge stops drawn); a retry and a fresh load from a copy of the store stay hash-equal tick for tick (the hash
        // covers every gun body, gun search and dodge).
        var store = new JsonCheckpointStore();
        var first = GunRetryLevel(store, 0);
        for (int i = 0; i < 300 && store.Latest(1) != 1; i++) first.Step();
        Assert.Equal(1, store.Latest(1));
        Assert.Contains(first.Ai.Ais, a => a.Brain.Gun.Pulls > 0);
        var retry = GunRetryLevel(store, 1);
        var fresh = GunRetryLevel(JsonCheckpointStore.Parse(store.ToJson()), 1);
        Assert.Equal(fresh.StateHash(), retry.StateHash());
        for (int i = 0; i < 600; i++)
        {
            first.Step();
            retry.Step();
            fresh.Step();
            Assert.Equal(fresh.StateHash(), retry.StateHash());
        }
        Assert.Contains(retry.Ai.Ais, a => a.Brain.Gun.Pulls > 0);
        Assert.Equal(0, retry.Log.Errors);
    }

    [Fact]
    public void Two_runs_of_a_firefight_hash_alike_and_the_hash_sees_the_gun_state()
    {
        var a = GunRetryLevel(new JsonCheckpointStore(), 0);
        var b = GunRetryLevel(new JsonCheckpointStore(), 0);
        for (int i = 0; i < 400; i++)
        {
            a.Step();
            b.Step();
            Assert.Equal(a.StateHash(), b.StateHash());
        }
        var brain = a.Ai.Ais.First().Brain;
        brain.Gun.WildShotDue = !brain.Gun.WildShotDue;   // a gun body's state alone changes the hash
        Assert.NotEqual(a.StateHash(), b.StateHash());
    }
```
`MeleeSamples` gains `public static readonly Armory ArmedPistols = new(new Dictionary<string, WeaponClass> { ["pistol"] = WeaponClasses.Pistol() }, WeaponClasses.Library());`
(pistols whose shots fly) and `Gang` gains `string weapon = ""`: the guards' placements are
`new CharacterPlacement(…, weapon, …)` with `AmmoPercentage = 100, SpareClips = 3` when it is not empty. Append to `CharacterLabelTests.cs`:
```csharp
    [Fact]
    public void A_shooting_ai_s_label_has_a_gun_line()
    {
        var (world, guard, brain) = AiFights.Gunman(CombatProfile.BuiltIn, new Vector3(0, 0, 100), infinite: false);
        AiFights.RunUntil(world, () => brain.Gun.Pulls > 0, 300);
        var line = CharacterLabel.Gun(brain)!;
        Assert.Matches(@"^pistol \d+/10 · Shoot · (aim|fire) · pulls \d+ · dodges 0$", line);
        Assert.Contains($"gun: {line}", CharacterLabel.Text(world, guard));
        guard.SetHealth(0);
        Assert.Null(CharacterLabel.Gun(brain));
    }
```

- [ ] **Step 2: Run them to see them fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~CheckpointTests|FullyQualifiedName~CharacterLabelTests"`
Expected: build errors (`Gang(weapon:)`, `CharacterLabel.Gun`), then the hash test fails if any gun state is unhashed.

- [ ] **Step 3: The hash and the label**

`ScriptedBrains.Hash`, per brain after `brain.Melee.Hash(hasher)`:
```csharp
            brain.Gun.Hash(hasher);
            brain.Search.Hash(hasher);
            brain.Dodge.Hash(hasher);
            hasher.Add((int?)brain.Band ?? -1);
            hasher.Add((int?)brain.Mode ?? -1);
            hasher.Add(brain.AlarmErrors);
            hasher.Add(brain.RetreatFrom ?? new Vector3(float.NaN));
```
and once, after the loop, the claims: `foreach (var (item, by) in _claims.OrderBy(c => c.Key.Id)) { hasher.Add(item.Id); hasher.Add(by.Id); }`.
(`RetreatFrom` is `_retreatFrom` exposed read-only.) `CharacterLabel`:
```csharp
    /// <summary>
    /// A scripted AI's gun line (5b-4) while it fights and does not fight hand to hand: its weapon and magazine
    /// (<c>none</c> unarmed), the combat mode, the gun body's activity (or <c>get gun …</c>), pulls and dodges so far, and
    /// <c>blocked</c> when its line of fire held the last pull; null otherwise.
    /// </summary>
    public static string? Gun(ScriptedBrain brain)
    {
        var self = brain.Character.Fighter;
        if (!self.Alive || brain.Mode is not { } mode || brain.HandToHand && mode != CombatMode.NoGun) return null;
        string weapon = self.Weapon is { } w ? $"{w.Class.Name} {w.Magazine}/{w.Class.Data.MaxShots}" : "none";
        string doing = brain.Search.Item is { } item ? $"get gun {item}" : brain.Gun.Activity;
        string blocked = brain.Gun.Blocked > 0 && brain.Gun.Activity == "aim" ? " · blocked" : "";
        return $"{weapon} · {mode} · {doing} · pulls {brain.Gun.Pulls} · dodges {brain.Dodge.Dodges}{blocked}";
    }
```
`Text` adds `if (Gun(brain) is { } gun) lines.Add($"gun: {gun}");` after the melee line. `AiDebugOverlay.Line` builds
its own label; its last line becomes:
```csharp
        if (CharacterLabel.Melee(brain) is { } melee) line += $"\nmelee {melee}";
        return CharacterLabel.Gun(brain) is { } gun ? $"{line}\ngun {gun}" : line;
```
and its summary names the gun line.

- [ ] **Step 4: Docs**

ai.md: §6 "What our code has today" gains the 5b-4 items (`GunAi`, `CombatBands`, `CombatChoice`, `GunSafety`,
`GunSearch`, `FireDodge`, `GunBrain` from Task 9; the alarm state; "read but unused" now lists only DodgeWeightScale,
ThrowDanger and the boss behaviours); §7's R-Combat, R-Dodge, R-Alarm and R-Difficulty end with "As built (5b-4): …"
pointing at §4.1/§4.3/§4.4/§4.5; §4.5's last sentence becomes "the weapon inaccuracy factor scales the scripted AIs'
aim cone (5b-4, `GunAi`)". weapons.md §7 R-AIWeapon: one sentence as above. `docs/viewer-checklist.md` gains a
"Milestone 5b-4" section (what to look at: gun lines in F11, charging strikers in level 2, friends never shot,
dodges, alarm runners fighting back) with "Pending the user" (Task 12 completes it). README: the F11 overlay's `gun:`
line.

- [ ] **Step 5: Run the tests and checks; commit**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, `dotnet test`, build the game, every check.
Expected: all pass, exit 0.
```bash
git add src/OniNextgen.Simulation/Level/ScriptedBrain.cs src/OniNextgen.Simulation/Level/CharacterLabel.cs \
  tests/OniNextgen.Formats.Tests/Support/MeleeSamples.cs tests/OniNextgen.Formats.Tests/Simulation/CheckpointTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/CharacterLabelTests.cs docs/formats/ai.md docs/formats/weapons.md \
  docs/viewer-checklist.md README.md game/src/AiDebugOverlay.cs docs/superpowers/plans/2026-11-03-milestone5b4-guns-alarms.md
git commit -m "5b-4 Task 8: Determinism, the overlay's gun line and the docs" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 9: The range check's gun-AI lines (`--range-ai`)

A partner driven by the gun AI (its CMBT bands, the line of fire, dodging) in the range check, so the gun AI is
exercised against the real data of levels 1–3 every time the range check runs; the 22 sparring lines stay.

**Files:**
- Create: `src/OniNextgen.Simulation/Ai/Combat/GunBrain.cs`, `tests/OniNextgen.Formats.Tests/Simulation/GunBrainTests.cs`
- Modify: `src/OniNextgen.Simulation/RangeCheck.cs` (AI partner counts and rules), `game/src/ViewerArgs.cs` (`--range-ai=CLASS:CMBT`), `game/src/PlayMode.cs` (`StartRange(…, aiCombat)`; the AI partner; holding fire), `game/src/Main.cs` (the `range-ai` line), `scripts/range-check.sh` (the AI runs), `tests/OniNextgen.Formats.Tests/Simulation/RangeCheckTests.cs`, `README.md` (checks)

**Interfaces:**
- Consumes: `GunAi`, `FireDodge`, `MeleeAi`, `MeleeKits.For`, `MeleeBrain.ProfileFor`, `CombatBands`, `CombatChoice`, `LevelData.CombatProfile(int, Action<string>)`.
- Produces:
  - `sealed class GunBrain : IBrain` — `const float SightRange = 600`; `GunBrain(CombatProfile combat, MeleeKit? kit, int seed, DifficultyFactors difficulty)`; `CombatProfile Combat`; `GunAi Gun`; `MeleeAi Melee`; `FireDodge? Dodge` (made at the first think from the fighter's class AI); `bool HoldFire { get; set; }` (the range's hold until Konoko is engaged: it stares); `IReadOnlyDictionary<CombatMode, int> ModeTicks`; `string Activity`.
  - `RangeCheck`: `int AiPulls`, `int AiDodges`, `IReadOnlyDictionary<CombatMode, int> AiModes` (summed over `GunBrain` partners); `Failures` adds `AI partner pulled N < 3` and `no dodge` (for a partner class with RunAwayDodge or ShootDodge); `Summary` appends ` · ai pulls N · dodges D · modes Charge 80, Shoot 412` when a partner is a `GunBrain`.
  - Viewer: `--range-ai=CLASS:CMBT` (with `--weapon`; the partner holds `--partner-weapon`, else the weapon most of the class's armed placements in the level hold, ties by name); prints `range-ai level N 'CLASS0' W vs 1 × 'CLASS' PW (CMBT id name): …` and exits 0 or 7 like the range line.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Simulation/GunBrainTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The range check's gun-AI partner (5b-4 Task 9).</summary>
public class GunBrainTests
{
    private static (CombatDriver D, Fighter K, Fighter P, GunBrain Brain) Range(CombatProfile combat, float distance)
    {
        var brain = new GunBrain(combat, null, 3, DifficultyFactors.Normal);
        var (d, k, p) = GunAiTests.Range(WeaponClasses.Smg(), distance, brain, GunAiTests.Striker);
        return (d, k, p, brain);
    }

    [Fact]
    public void A_hold_and_fire_partner_shoots_and_a_charging_one_charges_then_holds()
    {
        var (d, _, _, brain) = Range(CombatChoiceTests.StandAndFire, 100);
        d.Run(300);
        Assert.True(brain.Gun.Pulls >= 3);
        Assert.True(brain.ModeTicks[CombatMode.Shoot] > 250);
        var (d2, k2, p2, charger) = Range(CombatChoiceTests.Pursuit, 300);
        d2.Run(600);
        Assert.True(charger.ModeTicks.GetValueOrDefault(CombatMode.Charge) > 0);
        Assert.InRange(Vector2.Distance(p2.Ground, k2.Ground), GunAi.ChargeMin - 3, GunAi.ChargeMax + 3);
    }

    [Fact]
    public void Holding_fire_it_stares_and_never_pulls()
    {
        var (d, _, p, brain) = Range(CombatChoiceTests.StandAndFire, 100);
        brain.HoldFire = true;
        d.Run(300);
        Assert.Equal(0, p.Weapon!.ShotsFired);
        Assert.Equal("stare", brain.Gun.Activity);
        brain.HoldFire = false;
        d.Run(120);
        Assert.True(p.Weapon.ShotsFired > 0);
    }
}
```
Append to `RangeCheckTests.cs`:
```csharp
    [Fact]
    public void An_ai_partner_s_pulls_modes_and_dodges_are_counted_and_judged()
    {
        var brain = new GunBrain(CombatChoiceTests.StandAndFire, null, 3, DifficultyFactors.Normal);
        var (d, k, p) = GunAiTests.Range(WeaponClasses.Smg(), 60, brain, GunAiTests.Striker);
        k.Arm(new Weapon(WeaponClasses.Pistol(), 10, true));
        var check = new RangeCheck(k, new[] { p });
        d.Run(400, w => check.Record(w));
        Assert.Equal(brain.Gun.Pulls, check.AiPulls);
        Assert.True(check.AiModes[CombatMode.Shoot] > 0);
        Assert.Contains(" · ai pulls ", check.Summary(false));
        // Fewer than 3 pulls fails the run.
        var idle = new GunBrain(CombatChoiceTests.StandAndFire, null, 3, DifficultyFactors.Normal) { HoldFire = true };
        var (d2, k2, p2) = GunAiTests.Range(WeaponClasses.Smg(), 60, idle, GunAiTests.Striker);
        var held = new RangeCheck(k2, new[] { p2 });
        d2.Run(100, w => held.Record(w));
        Assert.Contains(held.Failures(false), f => f.StartsWith("AI partner pulled 0", StringComparison.Ordinal));
    }
```
(`GunAiTests.Range` and `GunAiTests.Striker` are internal; the driver's `Run(n, afterEach)` passes the world.)

- [ ] **Step 2: Run them to see them fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter "FullyQualifiedName~GunBrainTests|FullyQualifiedName~RangeCheckTests"`
Expected: build errors (`GunBrain`, `AiPulls`).

- [ ] **Step 3: `GunBrain`**

```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// The range check's AI partner (5b-4 Task 9; ruling "The range check's gun-AI variant"): the nearest living hostile
/// within <see cref="SightRange"/>, fought by the CMBT profile's bands and behaviours (<see cref="CombatChoice"/>, every
/// <see cref="AiBrain.CombatCheckPeriod"/> ticks) with a gun body (line of fire on), a fire dodge from its class and a
/// melee body for Melee and no-gun modes (no gun search: the range has no guns lying about). No perception, no scripts.
/// </summary>
public sealed class GunBrain : IBrain
{
    public const float SightRange = 600;

    private readonly Random _random;
    private readonly Dictionary<CombatMode, int> _modeTicks = new();
    private CombatRange? _band;
    private CombatMode _mode = CombatMode.Shoot;
    private Fighter? _target;
    private int _checkAt;

    public GunBrain(CombatProfile combat, MeleeKit? kit, int seed, DifficultyFactors difficulty)
    {
        Combat = combat;
        _random = new Random(seed);
        Gun = new GunAi(new GunSettings(difficulty), _random) { LineOfFire = GunSafety.ClearShot };
        Melee = new MeleeAi(kit, new MeleeSettings(difficulty), new Random(unchecked(seed * 31 + 1)));
    }

    public CombatProfile Combat { get; }
    public GunAi Gun { get; }
    public MeleeAi Melee { get; }
    public FireDodge? Dodge { get; private set; }
    public bool HoldFire { get; set; }
    public IReadOnlyDictionary<CombatMode, int> ModeTicks => _modeTicks;
    public string Activity { get; private set; } = "idle";

    public CombatIntent Think(CombatWorld world, Fighter self)
    {
        Gun.World ??= world;
        Dodge ??= new FireDodge(self.Setup.Ai, _random);
        Melee.Tokens ??= world.MeleeTokens;
        Melee.Ground ??= new MeleeGround(world.Level, null);
        var target = world.Fighters.Where(f => f != self && f.Alive && Teams.Hostile(self.Team, f.Team)
                && Vector2.Distance(self.Ground, f.Ground) <= SightRange)
            .OrderBy(f => Vector2.Distance(self.Ground, f.Ground)).ThenBy(f => f.Id).FirstOrDefault();
        if (target is null)
        {
            Melee.Leave();
            Gun.EndGroup();
            Activity = "idle";
            return CombatIntent.None;
        }
        if (HoldFire)
        {
            Activity = "hold fire";
            return Gun.Stare(self, target);
        }
        bool usable = MeleeSwitch.UsableGun(self);
        if (Reactions.StanceOf(self.Controller) != Stance.Fallen && !MeleeAi.Attacking(self) && !self.Reloading
            && Dodge.Think(world, self, f => Teams.Hostile(self.Team, f.Team), _mode == CombatMode.Melee, usable, Melee.Ground, world.Tick) is { } dodge)
        {
            Activity = Dodge.Activity;
            return dodge;
        }
        float distance = Vector2.Distance(self.Ground, target.Ground);
        if (world.Tick >= _checkAt || target != _target)
        {
            if (target != _target) (_band, _target) = (null, target);
            _checkAt = world.Tick + AiBrain.CombatCheckPeriod;
            _band = CombatBands.Next(Combat, distance, _band);
            bool tooClose = usable && distance < self.Weapon!.Class.Data.FiringModes[0].MinShootingDistance / 2;
            var mode = CombatChoice.Choose(Combat, _band.Value, usable, tooClose, int.MaxValue, out _);
            if (mode == CombatMode.Charge && _mode != CombatMode.Charge) Gun.BeginCharge(self);
            _mode = mode;
        }
        _modeTicks[_mode] = _modeTicks.GetValueOrDefault(_mode) + 1;
        CombatIntent? intent = _mode switch
        {
            CombatMode.Shoot or CombatMode.RunForAlarm => Gun.Hold(self, target, world.Tick),
            CombatMode.Charge when distance <= Gun.ChargeStop => Gun.Hold(self, target, world.Tick),
            CombatMode.Charge => Gun.Fire(self, target, world.Tick) is { } fire
                ? fire with { Move = new MovementIntent(Vector2.Normalize(target.Ground - self.Ground)) } : null,
            CombatMode.Stare => Gun.Stare(self, target),
            _ => null,
        };
        if (intent is { } shooting)
        {
            Melee.Leave();
            Activity = $"{_mode} · {Gun.Activity}";
            return shooting;
        }
        Gun.EndGroup();
        Activity = $"melee · {Melee.Activity}";
        return Melee.Think(world, self, target);
    }
}
```

- [ ] **Step 4: `RangeCheck`**

In `Record(CombatWorld world)`: `AiPulls = Σ g.Gun.Pulls`, `AiDodges = Σ (g.Dodge?.Dodges ?? 0)`, `AiModes` = the
per-mode sum of `g.ModeTicks`, over the partners whose `Brain` is a `GunBrain g` (recomputed each tick; partners are
few). `Failures`, when any partner is a `GunBrain`: `if (AiPulls < 3) failures.Add($"AI partner pulled {AiPulls} < 3");`
and, when any partner's class has `RunAwayDodge` or `ShootDodge` (`p.Setup.Ai.Flags`), `if (AiDodges == 0) failures.Add("no dodge");`.
`Summary` appends
`$" · ai pulls {AiPulls} · dodges {AiDodges} · modes {string.Join(", ", AiModes.OrderBy(m => m.Key).Select(m => $"{m.Key} {m.Value}"))}"`
when any partner is a `GunBrain` (the sparring lines are unchanged).

- [ ] **Step 5: The viewer flag and Play**

`ViewerArgs`: `string? RangeAi` (`--range-ai=CLASS:CMBT`, parsed like `--duel-ai`; `--weapon` required as for
`--range`); its doc comment gets one sentence. `Main`, next to the `--range` start: `if (fromArgs && _args.RangeAi is { } rangeAi)`
splits `CLASS:CMBT` (`int.Parse` of the part after the colon) and calls
`_play.StartRange(cls, weapon, _args.PartnerWeapon, 1, aiCombat: id)`; `ReportWalkCheck` prints `range-ai level …`
instead of `range level …` when `_args.RangeAi` is set (same exit codes). `PlayMode.StartRange` gains
`int? aiCombat = null` (kept in `_pendingRange`); in `BeginRange`, with it, the partner weapon is `partnerWeapon ??`
the weapon most of the class's armed placements in the level hold (ties: the name), and after each `SpawnPartner`:
```csharp
            if (aiCombat is { } id)
            {
                var combat = _levelWorld!.Data.CombatProfile(id, message => GD.Print($"range-ai: {message}"));
                var melee = MeleeBrain.ProfileFor(_levelWorld.Data, className);
                var kit = melee is null ? null : MeleeKits.For(melee, partner.Moves, message => GD.Print($"range-ai: {message}"));
                partner.Brain = new GunBrain(combat, kit, Roster.NextSettings().Seed, _levelWorld.Difficulty) { HoldFire = _script is not null };
                GD.Print($"range-ai: '{className}' fights with CMBT {combat.Id} {combat.Name}");
            }
```
The hold-fire release (`if (_rangeHoldsFire && Range is { Engaged: true })`) also sets `HoldFire = false` on every
`GunBrain` partner. The AI partners keep `RangePartnerHealth` (500).

- [ ] **Step 6: `range-check.sh`**

Factor one run with its exit-134 retry into `run_one SET FOLDER PATTERN LABEL ARGS…` (greps the line matching
`PATTERN`, prints `[SET] LINE` or the failure, sets `status=1` on failure) and use it for the sparring runs (pattern
`^range level `) and, after them inside the per-set loop, for the AI runs:
```bash
  # The gun-AI partners (milestone 5b-4): level:class:cmbt:partner weapon; Konoko fires w1_tap.
  for run in ${RANGE_AI_RUNS:-1:striker_easy_1:0:w2_sap 2:striker_easy_1:6:w2_sap 3:striker_easy_1:2:w2_sap 2:comguy_1:0:w2_sap}; do
    IFS=: read -r n class cmbt pweapon <<< "$run"
    run_one "$set" "$folder" '^range-ai level ' "range-ai level $n $class:$cmbt" \
      --level="$n" --range-ai="$class:$cmbt" --weapon=w1_tap --partner-weapon="$pweapon" --input="$script" --settle=300
  done
```
(`<<<` works in bash 3.2.) The header comment gains the AI runs (levels 1–3, CMBT 0, 6 (Pursuit: charges), 2
(Shoot_and_Fight), and the ShootDodge comguy) and their extra pass rules.

- [ ] **Step 7: Run the tests and the checks**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`; build the game;
`RANGE_HEADLESS=1 bash scripts/range-check.sh > "$SCRATCH/range-ai.txt"; grep '^\[.*\] range level' "$SCRATCH/range-ai.txt" | diff - <(grep '^\[.*\] range level' "$SCRATCH/range-after.txt")`.
Expected: all pass; the 22 sparring lines identical; 8 `range-ai` lines `ok`, of the form
`[AE] range-ai level 2 'konoko_generic' w1_tap vs 1 × 'striker_easy_1' w2_sap (CMBT 6 Pursuit): ok · … · ai pulls N · dodges D · modes …`.
Write the eight lines' pulls/dodges/modes into this plan ("Measured in Task 9"). A failing run is investigated
(systematic debugging), never passed by loosening the rules. Windowed once (no `RANGE_HEADLESS`): FPS ≥ 60.

- [ ] **Step 8: Commit**

```bash
git add src/OniNextgen.Simulation/Ai/Combat/GunBrain.cs src/OniNextgen.Simulation/RangeCheck.cs game/src/ViewerArgs.cs \
  game/src/PlayMode.cs game/src/Main.cs scripts/range-check.sh tests/OniNextgen.Formats.Tests/Simulation/GunBrainTests.cs \
  tests/OniNextgen.Formats.Tests/Simulation/RangeCheckTests.cs README.md docs/superpowers/plans/2026-11-03-milestone5b4-guns-alarms.md
git commit -m "5b-4 Task 9: The range check's gun-AI lines (--range-ai)" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

### Task 10: The ai-check's gun stages (levels 1–2)

New playthrough conditions to watch the gun AI, the `friendlyfire` log, and gun stages in the ai-check's level 1 and
2 scenario files, on the levels' own armed placements.

**Files:**
- Modify: `src/OniNextgen.Simulation/Level/Playthrough.cs` (`wait gun`, `hold … friendlyfire none`, aware keyword `alarm`), `src/OniNextgen.Simulation/Level/ScriptedBrain.cs` (`ScriptedBrains.FriendlyFire`, `ReportFriendlyFire`; its `Step(Perception)`), `scripts/ai-check.sh` (prints `friendlyfire` lines), `scripts/ai-scenarios/level1.txt`, `scripts/ai-scenarios/level2.txt`, `tests/OniNextgen.Formats.Tests/Simulation/PlaythroughTests.cs`, `docs/formats/ai.md` (§2.4 "The ai-check" gains the 5b-4 stages)

**Interfaces:**
- Produces:
  - `Playthrough.GunKeywords = { "fired", "reloaded", "dodged", "armed", "unarmed", "shoot", "charge", "stare", "melee", "nogun", "getgun" }` — `wait gun CHARACTER KEYWORD [within T]`: `fired` / `reloaded` / `dodged`: its gun body pulled / its magazine was refilled / it dodged since the wait began; `armed` / `unarmed`: it holds a drawn weapon / none; `shoot`, `charge`, `stare`, `melee`, `nogun`: its combat mode is that now (`melee`: it fights hand to hand); `getgun`: it runs for a gun now. False while the character is gone, dead or not a scripted AI.
  - `hold CHARACTER friendlyfire none for TICKS`: fails on the first tick a shot of that character hurts a character friendly to it (the run fails naming the victim).
  - `AwareKeywords` gains `alarm` (the state is Alarm).
  - `ScriptedBrains.FriendlyFire` (lines `friendlyfire <shooter> <victim>`, once per pair) and `internal void ReportFriendlyFire(ScriptCharacter shooter, Fighter victim)`.

- [ ] **Step 1: Write the failing tests**

Append to `PlaythroughTests.cs`:
```csharp
    private static LevelWorld ArmedGang(int count)
    {
        var world = LevelWorlds.World(MeleeSamples.Gang(count, armory: MeleeSamples.ArmedPistols, weapon: "pistol"));
        world.Start();
        return world;
    }

    [Fact]
    public void Wait_gun_watches_the_gun_body_and_hold_friendlyfire_watches_its_shots()
    {
        // 5b-4 Task 10: an armed guard 40 units ahead of her shoots (fired), its mode is Shoot, it is armed.
        var run = Playthrough.Parse("stage gun\nwait gun g0 armed within 10\nwait gun g0 shoot within 30\nwait gun g0 fired within 600\n" +
                                    "hold g0 friendlyfire none for 300\nwait ticks 10");
        Drive(run, ArmedGang(1));
        Assert.True(run.Finished, run.Status);
        var never = Playthrough.Parse("stage gun\nwait gun g0 charge within 120");
        Drive(never, ArmedGang(1));
        Assert.Equal("line 2 (gun): wait gun g0 charge: timed out after 120 ticks at level 1 tick 120", never.Status);

        // Three guards in a row on her: g1 stands between g0's muzzle and her only if placed so; put g1 in g0's line and
        // the hold must still hold (the line of fire keeps g0's trigger), while a guard shot by g0 would break it.
        var line = ArmedGang(2);
        var g0 = line.Characters.Find(BslValue.Of("g0"))!.Fighter;
        var g1 = line.Characters.Find(BslValue.Of("g1"))!.Fighter;
        g1.Controller.Teleport(new Vector3(g0.Position.X / 2, 0, 20));
        var safe = Playthrough.Parse("stage line\nhold g0 friendlyfire none for 600\nwait ticks 10");
        Drive(safe, line);
        Assert.True(safe.Finished, safe.Status);
        Assert.Empty(line.Brains.FriendlyFire);
    }

    [Theory]
    [InlineData("wait gun g0", "playthrough line 1: wait gun needs a character and a keyword")]
    [InlineData("wait gun g0 sideways", "playthrough line 1: unknown gun keyword 'sideways' (known: fired, reloaded, dodged, armed, unarmed, shoot, charge, stare, melee, nogun, getgun)")]
    [InlineData("hold g0 friendlyfire some for 10", "playthrough line 1: unknown step 'hold g0 friendlyfire some for 10'")]
    public void Gun_steps_are_checked_when_parsed(string line, string message) =>
        Assert.Equal(message, Assert.Throws<FormatException>(() => Playthrough.Parse(line)).Message);
```
(The wording is the file's: `wait {condition} needs a character and a keyword` for two-argument conditions — `gun`
joins `aware` and `route` there —, `unknown … keyword '…' (known: …)`, and an unparsed `hold` is an unknown step.)

- [ ] **Step 2: Run them to see them fail**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test --filter FullyQualifiedName~PlaythroughTests`
Expected: the new cases fail (`unknown condition 'gun'`).

- [ ] **Step 3: The conditions**

In `Playthrough`: `"gun"` joins `Conditions` with two arguments (`"aware" or "route" or "gun" => 2`); parse checks the
keyword against `GunKeywords`. A wait on `gun` records, when it starts, the character's `Gun.Pulls`, its weapon's
magazine refill count and `Dodge.Dodges` (fields `_gunPulls`, `_gunDodges`, `_gunMagazine`, reset when a wait
starts, like `_pathErrorsBefore`). `Met`:
```csharp
            case "gun":
                return Gun(world, value, step.Args[2]);
```
```csharp
    /// <summary><c>wait gun</c> (5b-4): the scripted AI's gun body, combat mode and gun search (<see cref="GunKeywords"/>).</summary>
    private bool Gun(LevelWorld world, string name, string keyword)
    {
        if (world.Characters.Find(BslValue.Of(name)) is not { Brain: ScriptedBrain brain } c || !c.Fighter.Alive) return false;
        var self = c.Fighter;
        return keyword switch
        {
            "fired" => brain.Gun.Pulls > _gunPulls,
            "dodged" => brain.Dodge.Dodges > _gunDodges,
            "reloaded" => self.Weapon is { } w && w.Magazine > _gunMagazine && _gunMagazine >= 0,
            "armed" => self.Armed,
            "unarmed" => self.Weapon is null,
            "shoot" => brain.Mode == CombatMode.Shoot,
            "charge" => brain.Mode == CombatMode.Charge,
            "stare" => brain.Mode == CombatMode.Stare,
            "melee" => brain.HandToHand,
            "nogun" => brain.Mode == CombatMode.NoGun,
            "getgun" => brain.Search.Item is not null,
            _ => false,
        };
    }
```
(`_gunMagazine` is updated every tick of the wait to the lowest magazine seen, so "reloaded" means it went up after
going down.) `hold CHARACTER friendlyfire none for TICKS` parses as a `Hold` with `Args = [name, "friendlyfire"]`;
its per-tick check is `world.Brains.FriendlyFire.Any(l => l.StartsWith($"friendlyfire {name} ", StringComparison.Ordinal) && !_friendlyBefore.Contains(l))`
(`_friendlyBefore`: the lines at the hold's start) and its failure text names the victim. `AwareKeywords` gains
`"alarm"` (`brain.State == AiState.Alarm`).

`ScriptedBrains.Step(LevelPhase.Perception)`:
```csharp
        foreach (var shot in _world.Combat.Shots)
            if (shot.Damage > 0 && shot.Owner is { } owner && owner != shot.Victim && _world.Characters.Of(owner) is { Brain: ScriptedBrain } c
                && Teams.Friendly(owner.Team, shot.Victim.Team))
                ReportFriendlyFire(c, shot.Victim);
```
`ReportFriendlyFire` adds `friendlyfire <shooter> <victim name>` once per pair (as `ReportMeleeInterim` did).
`ai-check.sh` collects `^friendlyfire ` lines with the navigation lines (`grep -E '^(unstick|nopath|wallrun|friendlyfire) '`)
and prints them; they do not fail the check by themselves (an explosion's splash may reach a friend; the stages hold
`friendlyfire none` where it matters).

- [ ] **Step 4: The scenario stages**

Append to `scripts/ai-scenarios/level1.txt`:
```
stage gunman: a striker shoots, runs dry and goes on without a gun
# Milestone 5b-4. WH_Striker_D (striker_easy_1, CMBT 0 Stand_and_Fire, a plasma rifle w3_phr with 10 cells and no
# spare): it holds and fires until the rifle is empty, then the no-gun chain (its 30 % gun roll, else hand to hand)
console ai2_spawn WH_Striker_D
goto character WH_Striker_D
input back:90t
console ai2_attack WH_Striker_D 0
wait gun WH_Striker_D armed within 10
wait gun WH_Striker_D shoot within 30
wait gun WH_Striker_D fired within 600
wait gun WH_Striker_D nogun within 3000
console chr_delete WH_Striker_D

stage charger: a Pursuit striker charges and reloads
# Alarm_Bay4_Striker_1 (striker_easy_1, CMBT 6 Pursuit: FiringCharge outside the short band; w2_sap at 10 %: 3
# rounds, and one spare clip): it runs in firing, empties the magazine and reloads
console ai2_spawn Alarm_Bay4_Striker_1
goto character Alarm_Bay4_Striker_1
input back:150t
console ai2_attack Alarm_Bay4_Striker_1 0
wait gun Alarm_Bay4_Striker_1 charge within 300
wait gun Alarm_Bay4_Striker_1 fired within 600
wait gun Alarm_Bay4_Striker_1 reloaded within 1800
console chr_delete Alarm_Bay4_Striker_1
```
Append to `scripts/ai-scenarios/level2.txt`:
```
stage charge: an ambush striker charges down the hall
# Milestone 5b-4. ambush_striker_1 (CMBT 6 Pursuit, w2_sap at 50 %) at its placement; Konoko where ambush_striker_2
# stands (about 230 units along the same hall): the long band's FiringCharge brings it in firing
console ai2_spawn ambush_striker_2
goto character ambush_striker_2
console chr_delete ambush_striker_2
console ai2_spawn ambush_striker_1
console ai2_attack ambush_striker_1 0
wait gun ambush_striker_1 charge within 300
wait gun ambush_striker_1 fired within 900
hold ambush_striker_1 friendlyfire none for 600
wait gun ambush_striker_1 shoot within 1200   # it reached its charge stop and holds
console chr_delete ambush_striker_1
```
If the playthrough's `input back:Nt` cannot open the distance in the level's geometry (a wall), the implementer
replaces it by `goto point X Y Z` with a point read from the run's log (`--labels` screenshot) and records it here
("Measured in Task 10"); stage text and keywords stay.

- [ ] **Step 5: Run the tests and the ai-check**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`; build the game;
`AI_HEADLESS=1 bash scripts/ai-check.sh`.
Expected: all pass; level 1 has two stages more than Task 1's baseline and level 2 one more, every stage finished on
both sets (both sets alike), no `friendlyfire` line from the gun stages. Record T and what each stage saw (pulls, the reload
tick, the no-gun outcome: `getgun` or hand to hand) here ("Measured in Task 10"). Then every other check of Global
Constraints.

- [ ] **Step 6: Docs and commit**

ai.md §2.4 "The ai-check" gains the 5b-4 stages and the new conditions.
```bash
git add src/OniNextgen.Simulation/Level/Playthrough.cs src/OniNextgen.Simulation/Level/ScriptedBrain.cs scripts/ai-check.sh \
  scripts/ai-scenarios/level1.txt scripts/ai-scenarios/level2.txt tests/OniNextgen.Formats.Tests/Simulation/PlaythroughTests.cs \
  docs/formats/ai.md docs/superpowers/plans/2026-11-03-milestone5b4-guns-alarms.md
git commit -m "5b-4 Task 10: The ai-check's gun stages (levels 1-2)" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

**Measured in Task 10 (both sets):** level 1 stages 14/14 at tick 8722, level 2 7/7 at 10908 (AE), 10906 (vanilla: two ticks from the opening). `WH_Striker_D` pulls 10, shots 10 (w3_phr's 10 cells), 16 hits on her, then hand to hand; `Alarm_Bay4_Striker_1` 3 rounds, a reload of its spare clip, a charge; `ambush_striker_1` 8 pulls, 15 shots (its whole 50 % magazine in the first 170 ticks of the charge), 2–3 hits from 230 units in, then hand to hand. No friendlyfire in the gun stages. Amended: stages set up as measured: she stands up first (lying behind a crate she is not seen); the charger is passive while she steps back; level 2's opening keeps the two strikers passive, the charge stage comes first; Recep (walks into a shot in flight, the gate measured holding while she was within 4 units) leaves first; the charge ends dry, not at its stop. `MeleeSwitch.UsableGun` now counts a gun being reloaded: during a reload it was spending the roll and walking in hand to hand, and `shoot` covers a charge at its stop.

### Task 11: The level 3 gunfight and the gun scenario tests on real data

**Files:**
- Create: `scripts/ai-scenarios/level3.txt`, `tests/OniNextgen.Formats.Tests/RealDataTests/GunScenarioTests.cs`
- Modify: `scripts/ai-check.sh` (levels 1–3; level 3 from save point 2), `docs/formats/ai.md` (§4.1 / §4.3 / §4.5 "Measured (5b-4 Task 11)", §8 oracles, §2.4 the ai-check)

**Interfaces:**
- Consumes: everything of Tasks 1–10; `LevelDataLoader.Load`, `Armory.Load`, `LevelData.Setups/CombatProfiles/DifficultyColumns`, `GunBrain`, `GunAi.AimPoint`, `FireDodge`.
- Produces: the ai-check line `ai level 3 SET: stages S/S finished at tick T …` for both sets; `GunScenarioTests` (5 real-data facts).

- [ ] **Step 1: Write the real-data scenario tests**

Create `tests/OniNextgen.Formats.Tests/RealDataTests/GunScenarioTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// The gun scenario check (5b-4 Task 11; spec §4): the gun AI on levels 1 and 3's real classes, weapons and CMBT
/// profiles on a flat floor, compared with what the data predicts (ai.md §4.1, §4.3, §4.5, §8), both sets, fixed seeds;
/// statistical checks allow 4 binomial σ.
/// </summary>
public class GunScenarioTests(ITestOutputHelper output)
{
    private sealed record Level(IReadOnlyDictionary<string, FighterSetup> Setups, IReadOnlyDictionary<int, CombatProfile> Combat,
        IReadOnlyDictionary<Difficulty, DifficultyFactors> Columns, Armory Armory)
    {
        public FighterSetup Konoko => Setups["konoko_generic"];
    }

    private static Level Load(GameData data, int number)
    {
        var armory = Armory.Load(data);
        using var level = LevelDataLoader.Load(data, number, armory, new LevelDataOptions(Scripts: false));
        return new Level(level.Setups, level.CombatProfiles, level.DifficultyColumns, armory);
    }

    private const int Lasting = 100_000;

    /// <summary>
    /// Konoko at the origin facing +Z (driven by <paramref name="her"/>), a <paramref name="className"/> gunman with
    /// <paramref name="weapon"/> (infinite) and CMBT <paramref name="cmbt"/> at <paramref name="at"/> facing her, on the
    /// real particle classes; both with <see cref="Lasting"/> health.
    /// </summary>
    private static (CombatWorld World, Fighter Her, Fighter Ai, GunBrain Brain) Pair(Level l, string className, string weapon, int cmbt,
        Vector3 at, int seed, DifficultyFactors? difficulty = null, IBrain? her = null)
    {
        var world = new CombatWorld(BoxCollisionWorld.Flat(), null, l.Armory.Particles);
        var konoko = world.Spawn(l.Konoko, Vector3.Zero, 0, her ?? IdleBrain.Instance, team: 0, health: Lasting);
        var brain = new GunBrain(l.Combat[cmbt], null, seed, difficulty ?? DifficultyFactors.Normal);
        var ai = world.Spawn(l.Setups[className], at, MathF.Atan2(-at.X, -at.Z), brain, Teams.Syndicate, health: Lasting);
        var w = l.Armory.Find(weapon)!;
        ai.Arm(new Weapon(w, w.Data.MaxShots, infiniteAmmo: true));
        return (world, konoko, ai, brain);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_difficulty_scales_the_aim_and_harder_hits_more()
    {
        // ONGS weapon inaccuracy Easy 1.2 / Normal 1 / Hard 0.6 (ai.md §4.5): striker_easy_1's w2_sap skill at 150 units.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var l = Load(data, 1);
            Assert.Equal((1.2f, 1f, 0.6f), (l.Columns[Difficulty.Easy].WeaponInaccuracy, l.Columns[Difficulty.Normal].WeaponInaccuracy,
                l.Columns[Difficulty.Hard].WeaponInaccuracy));
            var (world, her, ai, _) = Pair(l, "striker_easy_1", "w2_sap", 0, new Vector3(0, 0, 150), 1);
            world.Step();
            var skill = ai.Setup.Shooter.SkillFor(ai.Weapon!.Class.Data.FiringModes[0]);
            var centre = GunAi.Predicted(ai, her, ai.Weapon);
            double Mean(float factor)
            {
                var random = new Random(7);
                return Enumerable.Range(0, 4000).Average(_ => Vector3.Distance(centre, GunAi.AimPoint(ai, her, ai.Weapon, skill,
                    skill.ShotGroupError * ai.Weapon.Class.Data.FiringModes[0].MaxInaccuracyAngle * MathF.PI / 180, random, factor)));
            }
            double easy = Mean(1.2f), normal = Mean(1), hard = Mean(0.6f);
            output.WriteLine($"{set}: mean aim miss at 150 units easy {easy:0.00} normal {normal:0.00} hard {hard:0.00}");
            Assert.True(easy > normal && normal > hard);
            // The miss cone's angle scales; the spread width (uniform ±1.5) does not: the ratio is near, not equal, to the factor.
            Assert.InRange(hard / normal, 0.55, 0.85);

            // In play: hits on her over 20 seeds × 900 ticks, Hard ≥ Normal ≥ Easy.
            int Hits(Difficulty d) => Enumerable.Range(0, 20).Sum(seed =>
            {
                var (w2, k2, a2, _) = Pair(l, "striker_easy_1", "w2_sap", 0, new Vector3(0, 0, 150), seed, l.Columns[d]);
                int hits = 0;
                for (int t = 0; t < 900; t++)
                {
                    w2.Step();
                    hits += w2.Shots.Count(s => s.Owner == a2 && s.Victim == k2);
                }
                return hits;
            });
            int e = Hits(Difficulty.Easy), n = Hits(Difficulty.Normal), h = Hits(Difficulty.Hard);
            output.WriteLine($"{set}: hits easy {e} normal {n} hard {h}");
            Assert.True(h >= n && n >= e, $"hard {h}, normal {n}, easy {e}");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_gunman_never_shoots_through_its_friend()
    {
        // Level 3's crossfire on a flat floor: striker_easy_1 with w2_sap (CMBT 0) 80 units from her; a thug walks
        // back and forth across its line of fire for 1800 ticks: the gunman pulls, but no shot of it hurts the friend.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var l = Load(data, 3);
            var (world, her, ai, brain) = Pair(l, "striker_easy_1", "w2_sap", 0, new Vector3(0, 0, 80), 3);
            int side = 1;
            var pacer = new DelegateBrain((w, self) =>
            {
                if (MathF.Abs(self.Position.X) > 20) side = -MathF.Sign(self.Position.X);
                return new CombatIntent(new MovementIntent(new Vector2(side, 0), Walk: true));
            });
            var friend = world.Spawn(l.Setups["striker_easy_1"], new Vector3(-20, 0, 40), MathF.PI / 2, pacer, Teams.Syndicate, health: Lasting);
            int friendHits = 0;
            for (int t = 0; t < 1800; t++)
            {
                world.Step();
                friendHits += world.Shots.Count(s => s.Owner == ai && s.Victim == friend);
            }
            output.WriteLine($"{set}: pulls {brain.Gun.Pulls}, held by the line of fire {brain.Gun.Blocked} ticks");
            Assert.True(brain.Gun.Pulls > 10);
            Assert.True(brain.Gun.Blocked > 0);
            Assert.Equal(0, friendHits);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Real_classes_dodge_her_fire_by_their_flags()
    {
        // striker_easy_1 (RunAwayDodge, react 20) rolls out of her w1 bursts; comguy_1 (ShootDodge, react 15) turns on
        // her and fires; thug_wh_1 (level 1; RunAwayDodge, react 30) dodges later than the striker.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var l1 = Load(data, 1);
            var l3 = Load(data, 3);
            foreach (var (l, cls) in new[] { (l1, "striker_easy_1"), (l1, "thug_wh_1"), (l3, "comguy_1") })
            {
                var shoot = new DelegateBrain((w, self) => new CombatIntent(MovementIntent.None, Fire: w.Tick % 30 < 20,
                    AimPoint: LineOfSight.Pelvis(w.Fighters.First(f => f != self))));
                var (world, her, ai, brain) = Pair(l, cls, "w2_sap", 0, new Vector3(0, 0, 60), 5, her: shoot);
                her.Arm(new Weapon(l.Armory.Find("w1_tap")!, 10, infiniteAmmo: true));
                for (int t = 0; t < 900; t++) world.Step();
                output.WriteLine($"{set} {cls}: dodges {brain.Dodge!.Dodges}, react {brain.Dodge.ReactTicks}");
                Assert.True(brain.Dodge.Dodges > 0, $"{cls} never dodged");
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Cmbt_bands_of_levels_1_to_3_drive_the_modes()
    {
        // CMBT 6 Pursuit (charge long and medium, hold short) and 2 Shoot_and_Fight (charge long only), medium 200 (§8):
        // from 300 units a Pursuit striker charges into its stop (20–80), a Shoot_and_Fight striker charges until 200.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var l = Load(data, 3);
            Assert.Equal(200f, l.Combat[6].MediumRange);
            var (w6, k6, a6, b6) = Pair(l, "striker_easy_1", "w2_sap", 6, new Vector3(0, 0, 300), 2);
            for (int t = 0; t < 900; t++) w6.Step();
            float d6 = Vector2.Distance(a6.Ground, k6.Ground);
            var (w2, k2, a2, b2) = Pair(l, "striker_easy_1", "w2_sap", 2, new Vector3(0, 0, 300), 2);
            for (int t = 0; t < 900; t++) w2.Step();
            float d2 = Vector2.Distance(a2.Ground, k2.Ground);
            output.WriteLine($"{set}: Pursuit ends {d6:0} units away ({string.Join(", ", b6.ModeTicks)}), Shoot_and_Fight {d2:0} ({string.Join(", ", b2.ModeTicks)})");
            Assert.InRange(d6, GunAi.ChargeMin - 3, GunAi.ChargeMax + 3);
            Assert.InRange(d2, 190, 210);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_class_gun_chances_are_the_data_s()
    {
        // ai.md §1.2: GoForGunChance / RunPickupChance 30/40 thugs and easy strikers, 50/35 comguys; rolled once per combat.
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var l1 = Load(data, 1);
            var l3 = Load(data, 3);
            Assert.Equal((30, 40), (l1.Setups["thug_wh_1"].Ai.GoForGunChance, l1.Setups["thug_wh_1"].Ai.RunPickupChance));
            Assert.Equal((30, 40), (l1.Setups["striker_easy_1"].Ai.GoForGunChance, l1.Setups["striker_easy_1"].Ai.RunPickupChance));
            Assert.Equal((50, 35), (l3.Setups["comguy_1"].Ai.GoForGunChance, l3.Setups["comguy_1"].Ai.RunPickupChance));
            int wins = Enumerable.Range(0, 400).Count(seed => new GunSearch(new Random(seed)).Roll(30));
            double sigma = Math.Sqrt(400 * 0.3 * 0.7);
            Assert.InRange(wins, 120 - 4 * sigma, 120 + 4 * sigma);
        }
    }
}
```
(`DelegateBrain` is Simulation's lambda brain, as `MeleeScenarioTests` uses it.)

- [ ] **Step 2: Run them**

Run: `dotnet test --filter FullyQualifiedName~GunScenarioTests --logger "console;verbosity=detailed"`
Expected: 5 passed on both sets. A failure is a bug in Tasks 2–6 (systematic debugging: reproduce it in a synthetic
unit test of the owning task first), not a tolerance to widen. Copy the printed numbers into ai.md §4.1 / §4.3 / §4.5
"Measured (5b-4 Task 11)" and this plan ("Measured in Task 11").

- [ ] **Step 3: The level 3 scenario**

Create `scripts/ai-scenarios/level3.txt`:
```
# Level 3 (lab) gun AI scenarios for scripts/ai-check.sh (milestone 5b-4, Task 11), run from save point 2 (its restore
# spawns the first floor's guards). Our own step file in the playthrough language (OniNextgen.Simulation.Playthrough):
# it names only the level's identifiers (characters) and points in Oni units, as level1.txt does.

stage opening
wait input within 1200
console chr_invincible 0 1

stage crossfire: a gunman never shoots through its friend
# Floor1_Striker_10 (striker_easy_1, CMBT 0, w2_sap) and Floor1_Striker_12 (comguy_2, unarmed, CMBT 0) are placed in a
# row along x at z -335; Konoko stands where Floor1_Striker_11 is placed, 33 units west of the gunman, facing it (+X):
# the comguy runs past the gunman at her, through its line of fire
console ai2_spawn Floor1_Striker_10
console ai2_spawn Floor1_Striker_12
goto point 774.581 27 -335.881 90
console ai2_attack Floor1_Striker_10 0
console ai2_attack Floor1_Striker_12 0
hold Floor1_Striker_10 friendlyfire none for 1500
wait gun Floor1_Striker_10 fired within 600
wait ticks 900

stage dodge: the gunman rolls out of her fire
# she draws her pistol and fires bursts at it (striker_easy_1: RunAwayDodge after 20 ticks in her spread)
console chr_delete Floor1_Striker_12
console chr_forceholster 0 0 1
input wait:30t,fire:20t,wait:10t,fire:20t,wait:10t,fire:20t,wait:10t,fire:20t,wait:10t,fire:20t,wait:10t
wait gun Floor1_Striker_10 dodged within 600
console chr_delete Floor1_Striker_10
```
`ai-check.sh`: `for level in 1 2 3`, `save=0`, `[ "$level" = "1" ] && save=4`, `[ "$level" = "3" ] && save=2`; its
header comment names level 3. If level 3's save point 2 opens with a cutscene, add `skip within 900` before
`wait input` (as level2.txt does); if `goto point … 90` does not face the gunman (the CHAR facing convention), use
the facing that does and say so in the comment ("Measured in Task 11").

- [ ] **Step 4: Run the ai-check**

Run: `AI_HEADLESS=1 bash scripts/ai-check.sh`
Expected: exit 0; six lines, the new ones `[AE] ai level 3 AE: stages 3/3 finished at tick T errors=0 …` and the
vanilla twin; level 3's own `nopath`/`unstick` lines, if any, are investigated: a line caused by the level's flow in
the original sense goes into the allow-list with its reason (as 5b-2 did), any other is a bug to fix. Record T.

- [ ] **Step 5: Frame rate in a gunfight (windowed)**

```bash
ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- --play --level=3 --from-save=2 --script-check=10 --settle=300 \
  --settings="$SCRATCH/settings.cfg" --save-root="$SCRATCH/saves"
```
Expected: `script level 3 …: … errors=0 … fps=F`, F ≥ 60. Then each check of Global Constraints.

- [ ] **Step 6: Docs and commit**

ai.md §2.4 "The ai-check" gains level 3; §8 gains the 5b-4 oracles (CMBT 2/5/6/10/14 behaviours and medium range 200,
the gun chances, the difficulty column, the measured aim and dodge numbers).
```bash
git add scripts/ai-scenarios/level3.txt scripts/ai-check.sh tests/OniNextgen.Formats.Tests/RealDataTests/GunScenarioTests.cs \
  docs/formats/ai.md docs/superpowers/plans/2026-11-03-milestone5b4-guns-alarms.md
git commit -m "5b-4 Task 11: The level 3 gunfight and the gun scenario tests on real data" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```

---

**Measured in Task 11 (both sets):** the numbers are in ai.md §4.1. ai level 3 stages 3/3 at tick 1501: `Floor1_Striker_10` pulls 34, shots 60, 47 hits on her, 2 dodges, no friendlyfire. Amended: she has no pistol after the crossfire (a knockdown dropped it) and lies flat, and a script's input cannot aim up and down: `chr_giveweapon`, `goto point`, the new `shoot character NAME for TICKS` (a pane's aiming, at a character); the striker gets 5000 health, a few aimed shots kill it inside its 20 ticks of reaction. The windowed FPS run of Step 5 is deferred to Task 12's load rule.

### Task 12: Levels 1–2 to the end, every check, the frame rate, the checklist

**Files:**
- Modify (only as the steps find): `scripts/playthroughs/level1.txt` (a cheat the ruling "The playthrough stays green" allows), `scripts/levels/expected.txt` (a stall that now ends), `docs/viewer-checklist.md` (milestone 5b-4 "Moments", "Findings", "Pending the user"), `docs/formats/ai.md` (§1 Done-when facts), this plan (the "Measured in Task 12" notes)

- [ ] **Step 1: The whole suite**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`, then `dotnet test`, then
`dotnet build game/OniNextgen.Game.csproj`.
Expected: all pass (record the counts); the game builds with 0 errors.

- [ ] **Step 2: Every check, sequentially**

```bash
for c in walk duel range script playthrough ai menu; do
  u=$(echo "$c" | tr a-z A-Z)
  env "${u}_HEADLESS=1" bash "scripts/$c-check.sh" > "$SCRATCH/$c-final.txt" 2>&1; echo "$c exit $?"
done
LEVELS_HEADLESS=1 bash scripts/levels-check.sh > "$SCRATCH/levels-final.txt" 2>&1; echo "levels exit $?"
```
Expected: every exit 0. walk 30 `ok`; duel 20 `ok`; range 22 `ok` (identical to Task 1's) + 8 `range-ai` `ok`;
script `errors=0` on every level line; playthrough both sets `stages 16/16 level 2 opening reached at tick T`; ai six
lines (levels 1–3, both sets) with every stage finished; menu green; levels-check: levels 1 and 2 still reach their
end (`ae/vanilla 1 last end`, `2 first end`, `2 last end`) and no run that was expected to end stalls. A run expected to
stall that now ends: update `scripts/levels/expected.txt` and say why in its commit. A level 1–2 run that now stalls is
a 5b-4 regression (an enemy the harness cannot get past: it charges, dodges or fights back during its alarm run):
debug it; the harness's own cheats (invincible player, `kills=`) are the allowed fix, as in the playthrough ruling.

- [ ] **Step 3: Level 2 to its end with the scripts and real AI**

The levels-check's level 2 `first` run is the "levels 1–2 playable to the end" evidence; check its line also shows
`errors=0` and `next=3`, and that its `kills=` count is not far above Task 1's run of the same check (more kills
would mean the harness had to fight enemies the gun AI made harder); record both lines here.

- [ ] **Step 4: Frame rate (windowed)**

For each set and N = 1 (`--from-save=5`), 2, 3, 4:
```bash
ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- --play --level=N --script-check=10 --settle=300 \
  --settings="$SCRATCH/settings.cfg" --save-root="$SCRATCH/saves"
```
Expected: `script level N …: errors=0 … fps=F` with F ≥ 60 on each. Run once more if another Godot process loads the
machine; record both.

- [ ] **Step 5: Screenshots of a gunfight (windowed)**

```bash
for T in 4 8; do
ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- --play --level=2 --ai-debug --labels \
  --settings="$SCRATCH/settings.cfg" --save-root="$SCRATCH/saves" \
  "--exec=1:chr_invincible 0 1" "--exec=1:ai2_spawn ambush_striker_1" "--exec=2:ai2_attack ambush_striker_1 0" \
  --input=wait:${T}s --settle=3 --screenshot="$SHOTS/t12-charge-${T}s.png"
done
```
Expected: `screenshot: …/t12-charge-4s.png` (and 8s), exit 0; the striker's overlay shows a `gun w2_sap …/30 · Charge …`
line at 4 s and `Shoot` once it holds. Note what is seen in the checklist's 5b-4 "Moments".

- [ ] **Step 6: The checklist and the user's part**

`docs/viewer-checklist.md` milestone 5b-4: "Moments" (the screenshots), "Findings" (frame rates, the range-ai lines,
the ai-check ticks, the scenario numbers), and:
```markdown
## Pending the user (needs a person at the keyboard)
- The feel test of level 1 and level 2's opening (spec §6 5b-4, Done-when 5): armed strikers hold and shoot from range,
  Pursuit strikers (level 1's alarm bay, level 2's ambushers) run in firing and stop 20–80 units away, none shoots
  through a friend, a startled first shot goes wide, they roll out of your bursts (strikers, thugs) or turn and fire
  back (comguys), a striker whose gun runs dry sometimes runs for a gun lying near, else fights hand to hand, and when
  you break line of sight they wait about three seconds and then come to where you are now. Alarm runners keep running
  unless you hurt them (30 damage), then fight back for six seconds and run on. F11 shows each gunman's gun line.

What you see → where to look:

| Seen in play | Owning task · file · test |
|---|---|
| A gunman that never shoots, or shoots through walls | Task 2/3 · `GunAi`, `GunSafety` · `GunSafetyTests`, `ScriptedBrainTests.An_armed_guard_shoots…` |
| Shots through a friend | Task 2 · `GunSafety.FriendInLine` · `GunScenarioTests.A_gunman_never_shoots_through_its_friend` |
| A charger that runs into you or never stops | Task 3 · `GunAi.BeginCharge`, `ScriptedBrain.Charge` · `ScriptedBrainTests.A_charging_guard…` |
| Too accurate / not accurate enough (by difficulty) | Task 2 · `GunAi.AimPoint` · `GunScenarioTests.The_difficulty_scales_the_aim…` |
| A gunman punched up close that keeps shooting (original) | Task 3 · `CombatChoice` · ruling "The melee switch as the original asks it" |
| Enemies that lose you at once, or never | Task 4 · `AiBrain.LosingTarget` · `TargetSwitchTests.Losing_sight…` |
| Enemies running for guns all the time, or never | Task 5 · `GunSearch` · `GunScenarioTests.The_class_gun_chances_are_the_data_s` |
| Rolling into walls, or never dodging | Task 6 · `FireDodge` · `FireDodgeTests`, `GunScenarioTests.Real_classes_dodge…` |
| An alarm runner that ignores a beating, or stops for good | Task 7 · `AiBrain.TookDamage` · `AlarmStateTests` |
| A retry that plays differently | Task 8 · `ScriptedBrains.Hash` · `CheckpointTests.Retry_mid_firefight…` |
| FPS < 60 in a firefight | Task 11/12 · windowed `--settle=300` runs |
```

- [ ] **Step 7: Commit**

```bash
git add docs/viewer-checklist.md docs/formats/ai.md docs/superpowers/plans/2026-11-03-milestone5b4-guns-alarms.md
# plus scripts/playthroughs/level1.txt and scripts/levels/expected.txt if Step 2 changed them
git commit -m "5b-4 Task 12: Levels 1-2 to the end, every check, the frame rate, the checklist" -m "Co-Authored-By: $COMMIT_MODEL <noreply@anthropic.com>"
```
The user's feel test stays pending (the checklist's "Pending the user").

> **Measured in Task 12:** see the ledger of this run and the checklist's Findings. The FPS step (4) is deferred under COMMON's load rule (load above 10); the user's feel test stays pending.

## Done when (spec §6, 5b-4)

1. The range check stays green: the 22 sparring lines print what they printed before Task 1; the 8 `range-ai` lines pass (pulls, dodges, both sides hit).
2. The new gun AI scenarios pass: `GunScenarioTests` (both sets) and the ai-check's gun stages on levels 1–2 and level 3's crossfire and dodge.
3. Levels 1–2 are playable to the end: the playthrough check (level 1 through to level 2's opening) and the levels check's level 1–2 runs reach their ends with the real gun AI.
4. Every rule of R-Combat (bands, behaviours, friend-safe line of fire, startle miss, target switching, lost contact at the current position, the no-gun chain, dead-target shots), R-Dodge, R-Alarm and the weapon part of R-Difficulty has tests against the ai.md §8 oracles.
5. Walk, duel, range, script, playthrough, ai, menu and levels checks green; FPS ≥ 60 after `--settle=300` in levels 1–4.
6. The user has played level 1 and level 2's opening and signed off the feel of the gun AI (pending the user).
