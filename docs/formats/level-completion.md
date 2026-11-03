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

One line per run:

```
[SET] levels level N SET start=K: end=yes|no ticks=T next=M|menu|no errors=E known=D nexterrors=F stubs=a,b,…
      kills=… volumes=… consoles=… skips=… noroute=… hash=H stall=…
```

`ticks` are the level's ticks until `win` or the stall; `next` is the level loaded after `win` (it runs 300 ticks of
its opening; `menu` after level 19, where the game ends); `errors` are script errors that are not known data errors
(`known`, ScriptCheck.KnownDataErrors), `nexterrors` those of the next level's opening; `stubs` are **all** stub
commands the level called in the whole run; `noroute` counts targets she was moved to without a walking route (a
locked door on the way, or a place the navigation does not reach); `hash` is the world's state hash at the end (the
same run gives the same hash). For a stall, the `levels detail` lines follow: every waiting script task, the script
errors, the end chain's ways in and their state, the volumes she avoided, the characters near her, the stubs called.

**Pass**: every run matches `scripts/levels/expected.txt` (`set level first|last end|stall`), no script error, no
exception. A run expected to `end` that stalls fails (a regression); a run expected to `stall` that now ends passes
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
   defeated function. A character whose death runs `lose` is left alone.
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
be hurt: the harness's one cheat, as it tests the level's chain, not her survival. Moving her stands in for walking.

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

Both sets behave the same except AE levels 12 and 14 (bundled mods with their own scripts) [A]. D2 measured 36 of 56
runs ending; since D3's fixes of B1–B3 (§2.1) **54 of 56** end and load the next level (re-measured 2026-11-03); only
level 1 from its start stalls, in the training lessons. *First*/*last* give the start save point.

| # | Level | End condition [A, B] | First | Last | Blocker | Fixed by |
|---|---|---|---|---|---|---|
| 1 | EnvWarehouse | the warehouse's last fight, `end_console` (console 8) → `outro` → `win` | stall (0) | end (5) | First: the training lessons wait for her moves (`chr_wait_animtype` in `train_movement_internal`, `train_fighting`, `train_shoot`); the harness does not play lessons. Covered end to end by `scripts/playthrough-check.sh`. | none needed |
| 2 | manplant | the fourth brain round (`brain_round_4`) → `outro` → `win` | end (0) | end (4) | — (`turret_deactivate` stub called, not blocking) | — |
| 3 | lab | volume `outro_volume_1` → `outro` → `win` | end (0) | end (3) | — (was **B2**: `outro` assigns to the command name `ai2_allpassive`) | D3 (fixed) |
| 4 | Airport | volume → `you_win` → `win` | end (0) | end (3) | — | — |
| 6 | Airport_III | `rappel_point` → `lsi_check_2` (needs the LSI) → `rappel` → `you_win` | end (0) | end (5) | — (needs the LSI picked up) | — |
| 8 | tctf | the last attackers die (`tsh_60`) → helicopter, Barabas → `final` → `win` | end (0) | end (4) | — (`chr_boss_shield` stub called, not blocking; `ai2_followme` not called on the way the harness took) | — |
| 9 | power | the death counter (`check_death`) reaches 0 → `you_win` | end (0) | end (5) | — | — |
| 10 | power_II | volume → `you_win` → `outro` | end (0) | end (3) | — | — |
| 11 | state | `check_outro`: nobody left in volume 24 → `Cut_outro` enabled → `outro` | end (0) | end (2) | — (was **B1**: `Cut_outro` admits only team RogueKonoko) | D3 (fixed) |
| 12 | roof | vanilla: `OutroNinja`'s death → `outro`; AE: the mod's own end | end (0) | end (4) | — (`chr_boss_shield` stub called) | — |
| 13 | dream_lab | `evilkonoko`'s death → `you_win` | end (0) | end (2) | — (was **B1**: volume `room2_copy` admits only RogueKonoko; then `shinatama_1a`'s path script deleting her while her AI thought threw, fixed in `CombatWorld.Think`) | D3 (fixed) |
| 14 | neuro | vanilla: `check_outro` (`trigvolume_count`) → `ending` enabled → `end`; AE: mod, `labstage_4` → `win` | end (0) | end (4 / AE 2) | — (was **B1** in both: vanilla's RogueKonoko-only volumes; AE's TCTF guard `Pod3_BOS_1` she must fight) | D3 (fixed) |
| 18 | tctf_II | volume `you_win` → `outro` (Griffin choice) | end (0) | end (5) | — (`turret_deactivate` stub called) | — |
| 19 | compound | Muro (`check_death2`) and Mutant Muro (`Outro`) → `win` → main menu | end (0) → menu | end (4) → menu | First: was **B3** (`C_Er79` passive at point 0 of `patrol_79`). Both: Muro dies at once (no boss shield, `chr_boss_shield` stub); `did_kill_griffen` (level 18's choice, 0 when unset) picks the ending. | D3 (B3 fixed); D5 (boss) |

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
  stalling a chain the harness reached: `turret_deactivate` (2, 18) and `chr_boss_shield` (8, 12, 19), `chr_super`
  (19 first) for D5; `chr_peace` (6, meaning unknown); the visual `cm_jello` (1, 4) and `chr_shadow` (18) (`env_shade` and `obj_shade`, called in 8, 10, 11, 12,
  18, 19 and AE 14, are done since D6, level-objects.md R-Shade). Before D3 the runs also called `chr_unstoppable`, `chr_poison`,
  `ai2_makeaware`, `ai2_kill`, `ai2_lookatme`, `ai2_neutralbehavior`, `ai2_makeblind`, `ai2_makedeaf`,
  `chr_weapon_immune`, `chr_facetoflag`, `killed_griffen`, `p3_removedangerous` and `did_kill_griffen`; their
  implementation changed no run's outcome (36 of 56 end, the same runs). `chr_neutral` (`ai2_passive`) and
  `ai2_followme` are implemented; the levels behind B1–B3 may call more of them.
- **Fights are hollow**: bosses die to one shot (no boss shield), gunmen never shoot (D4), turrets do nothing (D5).
  The harness kills by damage, so these do not show as stalls; they are for D4, D5 and D8.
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
