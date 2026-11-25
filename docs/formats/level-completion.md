# Level completion: the harness and what keeps each level from ending

Demo roadmap item D2 (`docs/superpowers/specs/2026-11-03-demo-roadmap.md`). The harness plays every level of both data
sets from its start and from its last save point toward the level's end, with only what a player could do, so each
level's own script chain runs. Where a level does not end, it says where the scripts wait. This page describes the
harness and lists, per level, the end condition, the status and what blocks it. It names functions, variables,
volumes and characters of the levels' scripts; it quotes no script text.

Evidence: **[H]** measured by the harness (`scripts/levels-check.sh`, 2026-11-03, both data sets, headless, 60 ticks
per second, Normal difficulty); **[B]** read in a level's BSL files; **[A]** the packaging and levels audit of
2026-11-03 (outside the repo).

## 1. The harness

### 1.1 Running it

`LEVELS_HEADLESS=1 scripts/levels-check.sh` runs 56 games: levels 1, 2, 3, 4, 6, 8, 9, 10, 11, 12, 13, 14, 18 and 19 of
the vanilla set, then the same of the AE set, each from `first` and from `last`. Each run is one Godot process,
`--level=N --drive=first|last` (the step `drive` of the playthrough language, `Playthrough`, run by
`ObjectiveDriver`). `LEVELS_JOBS` (default 4) runs that many at once; the whole check takes about 25 minutes with 6.
`LEVELS_LEVELS`, `LEVELS_STARTS` and `LEVELS_SETS` narrow it; `LEVELS_OUT=DIR` keeps each run's log.

- **first** is the level's start (save point 0), as a new game or the previous level's `win` enters it.
- **last** is the highest `save_game K` with a constant K in the level's scripts (`ScriptGraph.LastSavePoint`). With no
  continue stored for it, the harness makes one where the scripts save it: the floor of the first trigger volume
  whose entry or inside function leads (through calls) to that `save_game`. Only her position is restored; she carries
  nothing (`ObjectiveDriver.SaveContinue`). The level's `main` then rebuilds the world for that save point as usual.
- Since the mid-level saves (spec §7) a player never enters a level at a save point: `save_game` means "autosave here"
  and `save_point` reads 0 in play. The level data's save point branches are still what `--drive`, `--fights`,
  `--saves` and `--from-save=K` run: those runs set `LevelWorldOptions.ScriptSavePoints`, under which `save_game` stores
  a continue and sets `save_point` as the original did. They are development aids only; they let `levels-check`,
  `fights-check` and `saves-check` reach a level's late parts without playing up to them.

One line per run:

```
[SET] levels level N SET start=K: end=yes|no ticks=T next=M|menu|no errors=E known=D nexterrors=F stubs=a,b,…
      kills=… volumes=… consoles=… skips=… noroute=… cutscenefalls=F hash=H stall=…
```

`ticks` are the level's ticks until `win` or the stall; `next` is the level loaded after `win` (it runs 300 ticks of
its opening; `menu` after level 19, where the game ends); `errors` are script errors that are not known data errors
(`known`, ScriptCheck.KnownDataErrors), `nexterrors` those of the next level's opening; `stubs` are **all** stub
commands the level called in the whole run; `noroute` counts targets she was moved to without a walking route (a
locked door on the way, or a place the navigation does not reach); `cutscenefalls` counts touchdowns that would have
killed her (over her class's lethal fall height) while a cutscene held her or a skip ran it: the scripts' doing, never
hers, so each is a bug her invincibility hides (play-through, AE level 9's elevator: a `levels detail she fell …` line
says where); `hash` is the world's state hash at the end (the
same run gives the same hash). For a stall, the `levels detail` lines follow: every waiting script task, the script
errors, the end chain's ways in and their state, the volumes she avoided, the characters near her, the stubs called.

**Pass**: every run matches `scripts/levels/expected.txt` (`set level first|last end|stall`), no script error, no
exception, `cutscenefalls=0`. A run expected to `end` that stalls fails (a regression); a run expected to `stall` that now ends passes
and the check asks for the file to be updated. As D3–D5 fix blockers, their runs move from `stall` to `end`.

### 1.2 How she plays (R-Drive)

Every 20 ticks, while the scripts let her move (no cutscene, input on, no modal screen, not driven by the scripts,
not using a console), she takes the first action that applies:

1. A cutscene that offers a skip is skipped (as Esc). One skip runs at most 6,000 ticks; a cutscene that never ends is
   reported and the world goes on.
2. The nearest living character that is hostile to her (either way, by the team table) or fighting her, and has been
   in the world for 60 ticks, is killed: a shot of hers, fired from where she stands, takes all its health (moving her
   next to it got her knocked off roofs into deadly falls). It is damage, so its hurt, defeated and die
   functions run. An invincible character takes nothing and is left; an unkillable one is left at 1 health after its
   defeated function (one nothing ends is not unkillable, scripted-characters.md §10.4). A character whose death runs `lose` is left alone.
3. The LSI lying in the level is picked up: she stands on it and presses the pickup key.
4. The nearest console that is ready and not an alarm console is used: she is moved in front of it and presses the
   use key (three tries).
5. The nearest enabled trigger volume that admits her (team mask, player-only) and has an entry, inside or exit
   function she has not set off is entered: she is moved onto the highest floor inside it, at the spot nearest its
   middle from which her drop crosses no deadly volume. For an exit function she then goes back to where she was.
   After 600 ticks with nothing to do, she goes back into volumes she set off before (at most three times each) if
   something happened since (a kill, a console, the LSI, a new volume): their checks may pass now.

"Nearest" prefers a target with a walking route (the AI navigation with its door rules) among the eight nearest in a
straight line. **Deadly** functions are never set off: those that lead to `lose`, and those that set the health of the
character that set them off, or of the player, to 0 (pits, vats, deadly falls; `ScriptGraph.KillsCaller`). She cannot
be hurt: the harness's one cheat, as it tests the level's chain, not her survival. Moving her stands in for walking; the walk
check (§5) walks instead.

The run **stalls** when nothing is left to do for 7,200 ticks (a countdown counts as something going on), when the
scripts keep her from playing for 18,000 ticks in a row, when the level is lost, or after 108,000 ticks.

### 1.3 The stall report

The script map (`ScriptGraph`) reads every function's calls, the functions it hands on by name (to volumes, timers),
its commands, its `save_game` points, and who spawns a character or enables a volume. The **end chain** is every
function that leads to `win`, also through names handed on. Its **ways in** are the volumes, characters (die or
defeated function), consoles and countdown that run one. The `stall=` text gives, most telling first: a script error
in an end chain function (it ended that task); the tasks the scripts wait in (stalled commands with the state of the
character they name, sleeping loops); then the ways in that have not fired, each with what would enable or spawn it
and what sets that off. A stall while the scripts keep her input off names the functions started before it went off
and the characters created then; a deadly volume she got into (knocked into a pit) is reported with the tick.

## 2. Status by level [H]

Both sets behave the same except AE levels 12 and 14 (bundled mods with their own scripts) [A]. (2026-11-23: those were optional mods picked in the user's AE installer; the game now runs the story's scripts there, bsl.md §1, so the AE rows of 12 and 14 below predate that.) D2 measured 36 of 56
runs ending; since D3's fixes of B1–B3 (§2.1) **54 of 56** end and load the next level (re-measured 2026-11-03); only
level 1 from its start stalls, in the training lessons. *First*/*last* give the start save point.

| # | Level | End condition [A, B] | First | Last | Blocker | Fixed by |
|---|---|---|---|---|---|---|
| 1 | EnvWarehouse | the warehouse's last fight, `end_console` (console 8) → `outro` → `win` | stall (0) | end (5) | First: the training lessons wait for her moves (`chr_wait_animtype` in `train_movement_internal`, `train_fighting`, `train_shoot`); the harness does not play lessons. Covered end to end by `scripts/playthrough-check.sh`. | none needed |
| 2 | manplant | the fourth brain round (`brain_round_4`) → `outro` → `win` | end (0) | end (4) | — | — |
| 3 | lab | volume `outro_volume_1` → `outro` → `win` | end (0) | end (3) | — (was **B2**: `outro` assigns to the command name `ai2_allpassive`) | D3 (fixed) |
| 4 | Airport | volume → `you_win` → `win` | end (0) | end (3) | — | — |
| 6 | Airport_III | `rappel_point` → `lsi_check_2` (needs the LSI) → `rappel` → `you_win` | end (0) | end (5) | — (needs the LSI picked up) | — |
| 8 | tctf | the last attackers die (`tsh_60`) → helicopter, Barabas → `final` → `win` | end (0) | end (4) | — (`ai2_followme` not called on the way the harness took) | — |
| 9 | power | the death counter (`check_death`) reaches 0 → `you_win` | end (0) | end (5) | — | — |
| 10 | power_II | volume → `you_win` → `outro` | end (0) | end (3) | — | — |
| 11 | state | `check_outro`: nobody left in volume 24 → `Cut_outro` enabled → `outro` | end (0) | end (2) | — (was **B1**: `Cut_outro` admits only team RogueKonoko) | D3 (fixed) |
| 12 | roof | vanilla: `OutroNinja`'s death → `outro`; AE: the mod's own end | end (0) | end (4) | — | — |
| 13 | dream_lab | `evilkonoko`'s death → `you_win` | end (0) | end (2) | — (was **B1**: volume `room2_copy` admits only RogueKonoko; then `shinatama_1a`'s path script deleting her while her AI thought threw, fixed in `CombatWorld.Think`) | D3 (fixed) |
| 14 | neuro | vanilla: `check_outro` (`trigvolume_count`) → `ending` enabled → `end`; AE: mod, `labstage_4` → `win` | end (0) | end (4 / AE 2) | — (was **B1** in both: vanilla's RogueKonoko-only volumes; AE's TCTF guard `Pod3_BOS_1` she must fight) | D3 (fixed) |
| 18 | tctf_II | volume `you_win` → `outro` (Griffin choice) | end (0) | end (5) | — | — |
| 19 | compound | Muro (`check_death2`) and Mutant Muro (`Outro`) → `win` → main menu | end (0) → menu | end (4) → menu | First: was **B3** (`C_Er79` passive at point 0 of `patrol_79`). Both: Muro takes a run of her shots through his boss shield (hud.md §8; the harness keeps firing); `did_kill_griffen` (level 18's choice, 0 when unset) picks the ending. | D3 (B3 fixed); D5 (boss) |

### 2.1 The blockers

All three were fixed in D3 (each with a failing test first):

- **B1, the player's team.** Levels 11, 13 and 14 place Konoko on team RogueKonoko (5), as the story has turned TCTF
  against her; `LevelWorld.SpawnPlayer` spawned her on team Konoko (0), so their RogueKonoko-only volumes (team mask
  0x20) never admitted her and TCTF stayed friendly. **Fix**: she spawns (and respawns) on her placement's team; the
  enemy health factor (R-Difficulty) is judged against her team, not Konoko's. Everything else already used her team
  (`Teams.Hostile`/`Friendly` for the AI, friendly fire, the HUD's awareness marks and enemy bars, neutral talk, the
  harness), and `chr_changeteam char_0 …` still changes it. Tests: `DifficultyTests.A_player_placed_as_RogueKonoko_…`,
  `TriggerVolumeTests.A_player_placed_as_RogueKonoko_is_admitted_…`. Then level 13 reached `shinatama_1a`'s path
  script, which deletes her while her AI thinks; `CombatWorld.Think` now walks a copy of the fighter list
  (`CombatWorldTests.A_brain_may_delete_its_fighter_…`).
- **B2, assigning to a command name.** `ai2_allpassive = 1` (lab `outro`, compound `mutant`) is an error the original
  only printed (bsl.md §5.6, §9). **Fix**: an assignment error (undeclared or function/command name, read-only engine
  variable, a value that does not convert) is logged and the task goes on with the next statement (R-BslErrors); other
  run-time errors still end the task, as §5.6 does not say what they skip. It still counts as a known data error.
  Test: `ScriptErrorTests.An_assignment_error_is_printed_and_the_task_goes_on_…`.
- **B3, a scripted patrol that does not move.** Not the path: level 19's intro ends with `ai2_allpassive 1` just
  before `end_cutscene`. We kept the cutscene's AI passivity and the scripts' `ai2_allpassive` as two switches, so
  every AI of level 19 stayed passive after the intro (`C_Er79` included: it took one step and froze). In the original
  they are one switch: power's intro notes that `begin_cutscene` does a silent `ai2_allpassive 1` and turns it off
  inside its cutscene, and level 19's fights need its AIs active after the intro. **Fix**: `begin_cutscene` (without
  `ai`) sets `LevelWorld.AllPassive`, `end_cutscene` clears it (cutscenes.md §4.1–4.2). The never-ending skip after
  `unlock44` had the same cause. Tests: `CutsceneTests.Begin_and_end_cutscene_set_and_clear_…`,
  `CompoundPatrolRealDataTests` (real level 19: input is back about 1,500 ticks after `unlock44`).
- **Level 1's training** (2 runs) is not a blocker: the lessons wait for real moves, which `scripts/playthrough-check.sh`
  plays with the keys.

### 2.2 What did not block, but matters

- **Stubs called on the way** [H]: after D3 (the script commands of `bsl.md` §12.1) only these remain, none of them
  stalling a chain the harness reached: `chr_peace` (6, meaning unknown); the visual `cm_jello` (1, 4) (`env_shade` and `obj_shade`, called in 8, 10, 11, 12,
  18, 19 and AE 14, are done since D6, level-objects.md R-Shade). Before D3 the runs also called `chr_unstoppable`, `chr_poison`,
  `ai2_makeaware`, `ai2_kill`, `ai2_lookatme`, `ai2_neutralbehavior`, `ai2_makeblind`, `ai2_makedeaf`,
  `chr_weapon_immune`, `chr_facetoflag`, `killed_griffen`, `p3_removedangerous` and `did_kill_griffen`; their
  implementation changed no run's outcome (36 of 56 end, the same runs). `chr_neutral` (`ai2_passive`) and
  `ai2_followme` are implemented; the levels behind B1–B3 may call more of them.
- **Fights**: since D4 and D5 gunmen shoot, turrets fire and bosses have their shields. The harness's player cannot be
  hurt and kills by damage, so none of this shows as a stall; the fight sweep (§4) measures them.
- **Locked doors**: `noroute` (0–37 per run) counts targets she reached only by being moved, mostly through doors the
  scripts had not opened yet or places the navigation grid does not cover. A player could not always take that way;
  D8's play-through checks them by hand.
- **Deadly volumes** the harness avoids (vats in 3 and AE 14, falls in 12 and 19) behave as in the original: they kill
  through `chr_set_health … 0` and the die function's `lose`. Since D3 a fall from more than 135 units kills on its
  own, and one of more than 45 hurts (R-FallDamage, movement.md §5.4); the harness's player cannot be hurt, so falls
  do not change its runs.
- **Fire and gas** (levels 4, 6, 8): `chr_poison` from a volume's inside function now hurts whoever stands in it (the
  harness's player cannot be hurt).
- **Level 19's skip**: one cutscene span after `unlock44` never ended, so a skip of it ran for ever. Same cause as B3;
  fixed with it.

## 3. Determinism

The harness takes no random choices: targets are ordered by distance, then object order; the world is the
deterministic simulation at a fixed 60 ticks per second. The same run gives the same `ticks` and `hash`
(`ObjectiveDriverTests.The_drive_is_deterministic`; repeated real-data runs of levels 4, 8, 12 and 13 gave the same ticks, and level 12 the same hash).

## 4. The fight sweep [H]

Demo item D8. Until then gun AI had been measured only in levels 1–3. `FIGHTS_HEADLESS=1 scripts/fights-check.sh` runs every
level of both data sets from every save point: 127 runs and 28 stands, about 45 minutes with `FIGHTS_JOBS=5`. Measured
2026-11-04 at Normal. Levels and sets narrow with `FIGHTS_LEVELS`, `FIGHTS_SETS`, `FIGHTS_STAND=0`; `FIGHTS_OUT=DIR` keeps the logs.

### 4.1 What it does

The harness's player (§1.2) with `FightSweep` added. Before she kills a hostile character nobody has fought yet, she is moved to a floor
in its sight, 30–160 units away, preferring a spot with a walking route to it, and stays ten seconds: five standing, five
tapping a pistol at the nearest enemy, so dodges and shoot-backs happen. She is invincible and unstoppable and is put back if
pushed 12 units off her spot. What ends the level is left for last. Start point 0 runs up to 90,000 ticks and later points
15,000. The second pass replays point 0 to the stop with the most hits on her, then lets her be hurt and stand still,
unarmed in effect (she does nothing), for up to two minutes.

Each run prints per-character `fights char` lines (shots, hits on her, friends, neutrals, enemies, dodges, alarm and gun runs
with how they ended, falls, longest time seeing her doing nothing, what stood in the line of fire), `death`, `fall`, `stop`,
`teams`, `nopathwhy`, `storyhit`, `anomaly` (`undead NAME STATE/TYPE`: a body on a floor and not lying down 5 s after its death, scripted-characters.md R-DeadStaysDown) and the `run` totals with tick cost. `scripts/fights/expected.txt` holds budgets
per level and kind, shot floors and stand floors. Kinds get budgets rather than names, because a small simulation change
reshuffles who falls or stands blocked. Tick costs are shown, never judged. Everything is deterministic apart from the costs.
Release export against Debug (2026-11-04, headless, one job, levels 3, 6, 12, 19 of both sets): the slowest run's median 2.30 ms in vanilla level 12, p99
6.9 ms, the same hashes in both; a Debug build was 13-33% slower (save 0 of the four AE levels). The worst tick of nearly every run is tick 1 (35-104 ms, the level's first step). `--frame-stats=S` reads real frame times.

**Limits.** She appears by teleport, so routes and doors are not what a player meets (see `nopath` below), and she never
walks, flanks or uses cover. The levels' ending chains reach only part of each level: named fights per set and level are in
the table's *Fought* column against the placements. Levels 8, 13 and 19 are the thinnest, and they hold the bosses. The stand is a worst case,
not a difficulty measure.

### 4.2 By level

Totals over all of a level's save points, vanilla. AE differs in 12 and 14 (its own scripts: 12 fought, 304 shots; 25 fought, 337 shots) and in small
counts elsewhere. *Story* is hits on her with her input off or in a cutscene. Tick cost is the median in ms of the slowest run,
Debug build, load about 10.

| # | Level | Fought / placed | Shots | Hits on her | Friend hits | Dodges | Story hits | Median ms | Stand (s) | Who, at the stand |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | EnvWarehouse | 23 / 58 | 243 | 126 | 0 | 22 | 0 | 1.3 | lived | `WH_Striker_C`, hits stop |
| 2 | manplant | 25 / 39 | 761 | 765 | 1 | 50 | 503 | 1.5 | lived | `low_striker_2` |
| 3 | lab | 37 / 65 | 1125 | 435 | 35 | 59 | 1 | 1.7 | 14.2 | two lobby strikers, w2 |
| 4 | Airport | 28 / 50 | 461 | 376 | 18 | 69 | 0 | 2.2 | 7.9 | two strikers, w3 |
| 6 | Airport_III | 65 / 96 | 1475 | 943 | 8 | 123 | 0 | 2.4 | 6.3 | a tanker, w5 |
| 8 | tctf | 50 / 138 | 334 | 296 | 4 | 35 | 0 | 2.3 | 8.4 | Barabas's cannon |
| 9 | power | 42 / 76 | 1212 | 585 | 38 | 97 | 20 | 1.7 | lived | `F_blue1` |
| 10 | power_II | 36 / 63 | 910 | 388 | 5 | 88 | 0 | 4.1 | lived | `red_guard_1` |
| 11 | state | 44 / 55 | 205 | 225 | 2 | 63 | 0 | 1.6 | 8.1 | a striker w3, a guard w1 |
| 12 | roof | 41 / 54 | 778 | 337 | 17 | 55 | 0 | 7.2 | 9.8 (AE 34.6) | striker w2, ninja w3 |
| 13 | dream_lab | 11 / 31 | 4 | 4 | 0 | 7 | 0 | 0.7 | lived | nobody shoots |
| 14 | neuro | 34 / 68 | 802 | 612 | 13 | 51 | 8 | 2.4 | 5.0 (AE lived) | one w5 gunman |
| 18 | tctf_II | 61 / 91 | 70 | 628 | 7 | 28 | 119 | 2.4 | 2.5 | a w9 turret's flame |
| 19 | compound | 25 / 90 | 341 | 752 | 2 | 55 | 0 | 1.4 | 3.6 | turrets w2 (41 hits), `B_Eb16` |

"Lived" means two minutes standing with few hits (0–16): that stop's shooters had gone or stopped, not safety.
Worst single tick: about 50–190 ms at tick 1 of every run (the scripts' first run), and under 90 ms after that in a run that shows it (load about 10); the 99th
percentile at point 0 is 3–20 ms, highest in level 12 (19.5 ms at load 10). No frame-rate verdict comes from this: windowed checks judge that.

No exception and no script error in any run. Vanilla point-0 runs of 11 and 18 end without `win`, see §4.4.

### 4.3 Who is hostile to whom (RogueKonoko levels)

By the team table and what landed, team to team.

| # | Her team | Hostile to her | Friendly | Neutral | Hits seen (point 0) |
|---|---|---|---|---|---|
| 10 | RogueKonoko | Syndicate 42, TCTF 3 | RogueKonoko 4, Switzerland 2 | Neutral 9, Konoko 1, accessory 1 | Syndicate on her 103, Syndicate on neutrals 14, TCTF on her |
| 11 | RogueKonoko | TCTF 38, Syndicate 10, SecurityGuard 3 | none | Neutral 3 | TCTF on her 78, guards on her 8 |
| 13 | RogueKonoko | Syndicate 18 | RogueKonoko 11 (the ghosts) | Konoko 1 | none: its fighters are unarmed |
| 14 | RogueKonoko | TCTF 53 | RogueKonoko 2 | Neutral 12 | TCTF on her 233, TCTF on TCTF 7 |
| 18 | RogueKonoko | TCTF 76 | Switzerland 1 | Neutral 12, Konoko 1 | TCTF on her 75, TCTF on TCTF 7 |

This is the table as ruled (R-Teams): she is an enemy of TCTF there and they treat her so. Nobody friendly to her shot her.

### 4.4 Triage

**Fixed (each with a failing test first).**
- A charging gunman's straight run had no ledge test: at under 40 units it ran over the edge at her across a drop. Where the
  straight run has no ground it now goes by a route (`ScriptedBrain.Charge`; `A_charging_gunman_does_not_run_off_a_ledge`).
- A straight walk off the grid (a start outside every room) walked off ledges. It now stops at one on a level with navigation
  (`NavMover.Straight`; `A_straight_walk_outside_every_room_stops_at_a_ledge`).
- A jump technique took off with no ground to land on (level 19's `F_Nr60`, about 400 units to its death). It now needs 30 units of
  walkable ground, else the technique fails (`MeleeAi`; `A_jump_attack_does_not_leave_a_ledge`).

**Tried and undone.** A floor probe on every routed walk. Stopping at the edge sets off a stop animation that slides on, so
falls did not drop (102 to 109 over the sweep) and path errors rose 43 %. A body at run speed cannot stop within the probe.

**Original behaviour or data, kept.**
- *Slow guns look idle.* w9 waits 10 s and w8 5 s between shots, by their data. Those gunmen aim for that long.
- *Friendly fire* (0–38 hits per level, no deaths that matter): splash and friends walking into a shot, the [L] rule.
- *Deaths by the scripts* (level 8's waves, level 10's `TCTF1052`, level 1's end scene). *Allies killed by AIs*: level 2's partner
  cop, level 3's lobby TCTF and scientists, level 8's TCTF fodder, level 9's `F_friend`. None has a die function that loses; level 9's sets a flag its objective
  reads, and scripted `ai2_attack`s ask for level 2's cop and level 3's scientists. **No death that loses the level happened in any run.**
- *No route to her* (`pursuit` path errors, all levels; melee fighters standing "close in"): she was teleported somewhere its
  route cannot reach. A harness artefact in the main. An unarmed AI with no route stands and waits, as a gunman out of range does.
- *Scripted jumps* (level 10's `A2_r03`, `aerial_red_2`, level 6's `hangar1f_enemy_2`): films, slight fall damage.
- `neutral_6` (level 11) panics. Level 12's AE fighters in the mod's walking film are under a film, not idle.

**Harness artefacts.**
- Job-path `nopath` and failed alarm and gun runs (level 2's `bait_commguy_1` to console 15, level 8's `a_t05`, level 6 and 14's jobs):
  routes exist in a fresh level (planned on real data), so a door the scripts lock until later was in the way, because she skipped
  ahead. The AI goes on with its job. Inferred for those not planned one by one.
- Point-0 sweeps of levels 11 and 18 do not end, because she enters early volumes after the final ones. Level 11's `window_ninja` turns off the end
  volume `check_outro` just enabled; level 18's old volumes disable `trigger_volume_35`. A player would need to go back past them;
  `levels-check` reaches both ends. Inferred from the scripts [B]: a player able to backtrack that way could stall these levels, in the original too.
- A body she shot falling off a ledge (not counted).

**Known, left.** A strafing armed run moves a body up to about 35° off the line it asks for (the run animations), which can carry it off
a narrow catwalk (level 3's `Vat_Striker_2`, level 6's `alarm_striker_1`). About 30 falls of living characters per data set, over all save points. Die
scripts still run. The route's cells at an edge are passable by the data.

### 4.5 Decisions

The user chose on 2026-11-04: 1 modern, 2 modern, 3 leave it.

1. **Turrets and AIs hurt her during cutscenes.** Turrets have no passive state: level 2's scripts switch off only turret 20 for their
   cutscenes, and one she set off keeps firing into the next cutscene (about 500 hits over level 2's runs with her input off, 119–224 in level 18, 8–32 in level 14).
   Level 9's intro turns AI passivity off on purpose and `A1_s_blue01` then fires w7 at her at tick 201: 10 darts, 30 damage before the first camera cut.
   *Original:* cannot be settled from the data; level 2's script suggests turrets did fire on. *Modern:* she takes no damage while `begin_cutscene` holds. One condition.
   **Chosen: modern, as built:** no blow or shot takes health or shield while `begin_cutscene` holds or her input is off (`Fighter.Spared`; level 18's hits come with input off and no `begin_cutscene`). Falls and scripted damage still count, and reactions and knockback go on. The sweep still counts such hits as story hits.
2. **A gunman behind a friend does nothing.** Every long idle with a clear line to her is this (level 3's `Lobby_Striker_1` 10 s, level 12's `A_N8`,
   level 14's `Sec_BOL_1` 12 s, level 9's `A2_s_red03`), never a wall. They stand aiming until the friend moves. *Original:* the [L] friend rule; no movement
   is recorded. *Modern:* sidestep after 2 s blocked. **Chosen: modern, as built** (`ScriptedBrain.SidestepFriend`, ai.md §4.1).
3. **Falling off narrow catwalks while strafing.** Rare, and it costs the player nothing. *Modern:* run facing along the route while a drop is near (they stop aiming for a moment). **Chosen: leave it for now.**

### 4.6 What only a person can judge

Whether the stands that kill in 2–8 s are fair in play: level 18's and 19's turret spots, level 6's tanker and level 14's w5 gunman. How
a fight feels with her moving. The levels the sweep barely fights (13, 19, 8's later waves), with the boss fights looked at separately.

## 5. The walk check [H]

Demo item D8 (2026-11-08). `levels-check` moves her to each target, so it proves the scripts, not that a player can get
there. The walk check runs the same harness with her walking: every target the drive picks is reached with the player's own
controls, and what she cannot walk to is a **gap**, with where and why. It also checks every level's start.

### 5.1 Running it

`scripts/walk-levels-check.sh` runs `--level=N --drive=first --walk` for levels 1, 2, 3, 4, 6, 8, 9, 10, 11, 12, 13, 14, 18
and 19 of both sets, plus level 1 from save point 1 (`--drive=1`: the warehouse after the training, a start level 1's scripts
build in; the training's lessons wait for moves the harness does not make). Always headless; about 40 minutes with
`WALK_LEVELS_JOBS=6`. `WALK_LEVELS_LEVELS`, `WALK_LEVELS_SETS`, `WALK_LEVELS_STARTS` (`first last`), `WALK_LEVELS_EXTRA`
(`LEVEL:POINT` runs, default `1:1`) narrow or widen it; `WALK_LEVELS_OUT=DIR` keeps the logs; `WALK_LEVELS_TRACE=1` adds
trace lines (`--walk-trace`). Lines per run:

```
walk level N SET start=K: walked=W recovered=R gaps=G kinds=door:a,noroute:b,… turned=T
walk start N SET entry=new|win: ok=yes|no tick=T placement=NAME@x,y,z/facing at=x,y,z/facing moved=D floor=… fits=…
      deadly=… grid=yes|near D|no camera=clear|blocked arm=A/D (…) travel=U
walk gap N SET tick=T kind=noroute|stuck|door|fell|unreachable target=… from=… at=… goal=… detail=…
```

and the `levels level` line as in §1.1. **Pass**: each run ends and loads the next level where `levels-check` expects it to
(`scripts/levels/expected.txt`; a save point start must end), every start checked is ok (a `last` run's own start is the
harness's made-up continue, so only its next level's counts), no script error or exception. The findings listed in
`scripts/walk-levels/known.txt` (AE 14's camera at its start: §5.5) pass as known, and one that
goes away is reported so the file can shrink. Gaps do not fail the check:
they are its findings (§5.5); `WALK_LEVELS_MAX_GAPS=N` fails a run with more. With the trace, `walk trace` lines (every 30
ticks of a walk, and wherever she leaves the floor), `walk fn` (each script function entered), `walk map` (at a gap: the floor
heights around her and what rays at knee and chest height meet) and `walk console` (a console she did not get to use) follow.

### 5.2 How she walks

The drive's choices are §1.2's with one change: a target with a walking route comes first, of any kind (a console behind a
door the scripts have not opened yet waits while a volume on the way can be walked to, which is what a player does and what
opens the door); with none, the nearest target of any kind in a straight line (her move there is a gap, so a short one).
Enemies still die to one shot of hers (fights-check measures fights), and she cannot be knocked over either
(`unstoppable`: a knockdown off a catwalk is a fight's outcome, not the route's).

`HarnessWalker` gives her input for one target: the move keys relative to a camera turned along her way (at most 0.15 rad a
tick, as a mouse turns; she walks while the way is more than 0.6 rad off it), the walk key, jump, and the use key. It steers
along the AI navigation's route (`NavMover`, with its door rules: it waits at a closed door; it does not open Manual doors for
her, she presses the use key, also at a Manual door the route does not know). Where a drop deeper than her safe fall (45)
lies ahead, she walks and stops at it, also along her own motion. When she stops coming nearer (240 ticks, along the route
or in a straight line) she tries, in turn: a step back, a jump toward her next waypoint (neither over an edge), a new route,
a way over the level's geometry (below), and a straight run (stopping at edges, jumping when a wall stops her). Off the grid
she first runs to the nearest spot on it within 64 units. Arrival: inside the volume; within 4 units of the LSI (then the
pickup key); in front of the console, then she walks to 2 units behind its marker and turns the way it faces (the camera);
if her turn does not take within 40 ticks the harness turns her (`turned=T`: a mouse turn the walker does not manage).

**The way over the geometry** (`GeoRoute`): an A* over floor spots 8 units apart, asking the collision world what her body
can do between two: walk (up a step, down at most 45), or a standing jump up at most 16 units (room for her at the top and
across). It leaves out spots at an edge and spots whose drop meets a volume that kills. It does not crouch (vents), run-jump
across gaps or climb: what it misses may still be a way for a player. It is tried once per walk, when the navigation has no
route, her route's end is not inside the target, or she is stuck on the route.

**A gap**: she did not get there within 900 ticks plus 2.5 per unit of route, or ran out of recoveries, or fell. The kind:

| Kind | Means | Usually |
|---|---|---|
| `noroute` | no navigation route and no way over the geometry | a jump, drop or climb the walker does not make; or the scripts take her there (a cutscene) |
| `door` | the only route crosses a door she may not pass now (listed: id, locked or jammed), or she waited at a shut door | a target the drive picked before the scripts open the door; or a door that does not open |
| `stuck` | she walked a route and stopped coming nearer | geometry the navigation thinks passable (a lip, a railing, glass), or a jump |
| `fell` | a landing from higher than her lethal fall (135), into a volume that kills, or 3 s in the air | the route's cells at an edge (§4.4) |
| `unreachable` | she got to the spot and the target did not take | a volume above head height, a console she could not use |

Then she is moved there as `levels-check` moves her, so the rest of the level is still played; a walk that starts in the air
(she was moved onto a floor that is not there) first lets her land, and that fall is not counted.

### 5.3 The start check

Where a level starts her: the player placement (`LevelWorld.SpawnPlayer`: the level's `IsPlayer` character placement, its
position and facing; RogueKonoko's team in 11, 13 and 14), then whatever the opening's scripts and cutscenes do (films and
`chr_teleport` move her: `moved` is the distance from the placement). Once she has control (no cutscene, input on, no modal,
not driven) she stands 30 ticks and the check is taken: `floor` (on the floor, one within 2 units under her feet), `fits` (her
body, 0.1 smaller, overlaps no geometry), `deadly` (no volume that kills around her), `grid` (on the navigation grid, or how
near), `camera` (the host's probe: the arm's length against the wanted distance, and whether the segments from her chest to
the orbit point and from there to the camera cross shot geometry), and `travel`, how far she then walked from it (until the
harness first moved her). It is taken for the level's own start (a new game, `entry=new`) and for the next level as the win
loads it (`entry=win`; its cutscenes skipped until she has control).

### 5.4 Results by level

Measured 2026-11-08, both sets, headless, Normal, `--drive=first --walk` (level 1 also from save point 1). *Start*: the
level's own start (a new game) and the next level's as the win loads it; *walked*: targets reached on foot; *gaps* with
their kinds; *ends*: the level called `win` and the next level loaded. Vanilla and AE agree except where noted (AE 12 and
14 are the bundled mods).

| # | Start new / from win | Walked | Gaps (kinds) | Ends, next |
|---|---|---|---|---|
| 1 | ok / ok (from 1's warehouse run) | 70 (training) + 29 (warehouse) | 20 (16 door, 3 noroute, 1 stuck) + 2 (1 noroute, 1 stuck) | training: no (the timer lesson ran out: lessons wait for moves, §2); warehouse: yes, 2 |
| 2 | ok / ok | 37 | 4 (3 door, 1 noroute) | yes, 3 |
| 3 | ok / ok | 19 | 2 (door) | yes, 4 |
| 4 | ok / ok | 40 | 2 (stuck) | yes, 6 |
| 6 | ok / ok | 34 | 5 (3 door, 1 noroute, 1 stuck) | yes, 8 |
| 8 | ok / ok | 27 | 4 (2 noroute, 2 stuck) | yes, 9 |
| 9 | ok / ok | 25 | 6 (noroute) | yes, 10 |
| 10 | ok / ok | 38 | 10 (4 door, 6 noroute) | yes, 11 |
| 11 | ok / ok | 22 | 2 (1 noroute, 1 unreachable) | yes, 12 (with R-EndRecheck; before it: no, §5.7) |
| 12 | ok / ok | 30 (AE 14) | 17 noroute and 1 stuck (AE 22: 17 noroute, 3 stuck, 1 door, 1 fell) | yes, 13 |
| 13 | ok / ok | 15 | 4 (2 door, 2 stuck) | yes, 14 |
| 14 | ok, AE: camera / ok, AE: camera | 34 (AE 24) | 1 stuck (AE 1 door) | yes, 18 |
| 18 | ok / ok | 39 | 0 | yes, 19 |
| 19 | ok / ok | 19 | 8 (6 stuck, 1 door, 1 noroute) | yes, menu |

Every start is on a floor, fits, is clear of deadly volumes and has room to move; the camera is clear everywhere except AE
14 (a pipe between the orbit point and the camera, §5.5). 28 of the 30 runs end and load the next level: every first run
`levels-check` ends, and level 1 from the warehouse (level 11 since R-EndRecheck, §5.7); level 1's training does not end
(expected: §2).

### 5.5 What the gaps are

87 gaps in vanilla (AE: the same but 12 and 14), each looked at through its line and trace (`walk map`, `walk fn`, the level's scripts [B]). None is
a place where a player is stuck for good in a level that otherwise ends; all runs that end in `levels-check` end walking
level 11 too since R-EndRecheck (§5.7).

- **Door (31, 16 of them in level 1's training).** Every one names a door locked or jammed at that moment by the scripts
  (`door_unlock`, a console's UnlockDoor event, a save point's function), and the level went on to end: the drive picked a
  target before the script that opens the way. No door that may open stayed shut. Level 2's glass double door 27 (on no
  navigation connection, so the route runs into it) is locked until `save_point_4`; she presses the use key at it.
- **No route (38).** (a) *Elevators are cutscenes* in levels 8, 9, 10, 12 and 19 (`chr_envanim` rides [B]): a target
  on another floor picked before the ride has no way on foot, and the geometry search confirms it: it searched every spot she
  can reach from there (31 to 5,537) without finding one. (b) *Level 12's roofs* are joined by running jumps the walker does
  not make (16 of its 17 gaps, every search exhaustive). (c) Volumes above head height or under a walkway (level 1's
  `volume_02` at 79–100 over the floor, level 11's `trigger_volume_02` below the catwalk), reached by the story another way.
- **Stuck (17).** The navigation's cells pass where the collision has a wall, a step or glass (level 19's courtyard and
  the CMU wall near −940,45,380; level 4's payphone bank, whose volume is on top of
  it; level 8's ledges by the stacked doors 8 and 9, below). A player steers round these; they matter for AIs on those routes.
  **Correction (play-through 4):** level 13's first stuck gap (`trigger_volume_07`, at x 938 right after the intro) was not
  harmless: an invisible one-sided wall (quad 3704) stood across the room and the level was locked for a player too. It is a
  one-way gate she passes from behind (collision.md §4.4, R-OneWayWall); since then she walks through. Its other stuck gap,
  `thewall`, is the harness's: it kills the passive `IntroMuro` at once (`murodeath` drops walls 999 and 1010), then
  `trigger_volume_07` runs `murofog`, which raises 999 again with no Muro left to drop it; a player meets `murofog` first.
- **Fell (AE 12 only)** and **unreachable (level 11's volume 02)**: a roof edge, and a volume below her.

**Level 11 did not end walking, in both sets** (before R-EndRecheck, §5.7): the harness reached the roof's south part by a
teleport and shot the window ninja from afar, so `check_outro` turned the end on before the ninjas' ambush turned it off
for good. §5.7 has the measurement of whether a player can do the same, and our rule.

**Level 8's stacked doors.** Doors are linked to connections within half the connection's width in 3-D, as the original
does [L]; door 9 (y 120) is the first within reach of a wide connection on the floor below, where door 8 (y 60) stands. An AI
there waits for the door upstairs until its wait times out. The walker ignores a linked door on another floor
(`NavMover.IgnoresOtherFloorDoors`); AIs keep the rule. A candidate for the AI's own check.

### 5.6 For a person to walk

Only what automation could not settle (the screenshot command for later, windowed: `ONI_DATA=… godot-mono --path game --
--level=N --play --spawn=x,y,z,facing --input=wait:1s --screenshot=FILE --settings=FILE --save-root=DIR`).

1. **Level 11, the roof chase**: after the window ninja, break the window, jump to the roof, fight the ambush and finish:
   the outro should come as before (R-EndRecheck only acts when the order goes wrong; §5.7).
2. **Level 12, the roof jumps**: from the start roof (−1106,−12,−165) on, every roof-to-roof running jump: can each be made?
3. **Level 19, the compound**: from the start to console 1 (−657,45,−100) past the wall near −940,45,380; the courtyard steps
   from −260,44,280 to −100,45,390; the low passage near −200,−69,−1365 up to −180,16,−1545.
4. **Level 1, the warehouse crates**: up onto the crates to −340,79,−743 (`volume_02`) and to the middle stacks near 9,67,−5.
5. **AE level 14, the first view**: the camera starts with a pipe (`NLC_METTUBE_PAN`) between it and her; is the view clear?

### 5.7 Level 11's end race and R-EndRecheck (ours)

The level's end [B]: `Cut_outro` (entry `outro`, the end) is turned on only by `check_outro`, the inside function of
`tv_check_outro` (the whole roof, x 286–567, z −1050…−344): it turns its own volume off and, if volume 24
(`tv_count_ninjas`, the same roof, team mask Syndicate) is empty, turns `Cut_outro` on; else it turns its volume on again a
second later. `Cut_outro` is turned off by `window_ninja` (at its start) and by `FaceSet`, the entry
function of `FaceNinjaSet` (once), the ninjas' ambush, 60 ticks after it spawns them. The window ninja (`WindowNinjaRun`,
Syndicate) stands on the roof, counted, until `JumpNinja` (volume 27, in the passage past the roof's HVAC units, x 404–443)
deletes him. So the level cannot end any more if the roof is empty of Syndicate before the ambush has run.

**Measured** [H] (2026-11-08, both sets alike), from the moment her input returns after the window cutscene (tick 28921 of
the drive's run, at 161,96,−562 inside the window room), with the player's controls: the room's only way out toward the roof
is the window (the navigation has no route; the geometry search finds 499 spots she reaches, none outside). Breaking the
glass (30 ticks of punches), hopping the sill, running the outside ledge (x 197–257) and a running jump across the street
puts her on the roof at T0+255, running or sprinting (the jumps take the time). `window_ninja` turns `Cut_outro` off
only at its start, so the earlier reading of a 340-tick window after the cutscene was wrong: no late turn-off by the cutscene exists. The
real race is with the ambush: from the window she can land only on the roof's north part (the ledge ends at z ≈ −600;
farther south she falls to the street), which the HVAC units (32 units high, beyond a jump) close to the south from x 300
to 390; the only way on to volume 27 passes x 404–443, and `FaceNinjaSet` spans the north part from the HVAC wall to the
north wall (x 359–380), so she always walks through the ambush first (tested: no way past its end at the wall). Walking
back through it later does nothing (it fires once; tested: the end stays on and the level ends). What remains is killing
the window ninja before the ambush: he is in sight on the north part and in the passage from about T0+205 to T0+300, so
she would have about 45 ticks after landing to kill him from about 150 units, through the passage. Unlikely, but not ruled
out (a heavy weapon, a lucky angle), and the harness did reach the lock (by its teleport and its shot from afar).

**Original:** in that order the level can no longer end; the player must reload. **Modern (R-EndRecheck, ours, as
built):** when a script turns off an enabled volume whose functions lead to `win`, and every function of the scripts that
turns that volume on is the entry or inside function of a volume that is now off (its check ran and turned itself off),
and the script turning it off is not one of those checks or called by one, those check volumes are turned on again: the
check runs again while she is on the roof, waits for the ambush's ninjas and turns the end on once they are down
(`TriggerVolumes.RecheckEnd`, `LevelWorldOptions.EndRecheck`; a line `R-EndRecheck: …` in the log). It does nothing where
the end volume is off already (level 11's intended order: the ambush first), where a check could still run, or where
something else (main, a timer, a console) turns the end on; the level's script files are not changed. Tests:
`EndRecheckTests` (the pattern; the original stays locked, ours ends; the intended order untouched) and
`EndRecheckRealDataTests` (level 11 of both sets). Re-measured with it: `levels-check` 54/56 with no R-EndRecheck line in
any run; the walk check ends level 11 in both sets (the rule's one firing, after `FaceSet`) and changes no other run.
