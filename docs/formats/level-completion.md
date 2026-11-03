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

Both sets behave the same except AE levels 12 and 14 (bundled mods with their own scripts) [A]. 36 of 56 runs end and
load the next level. *First*/*last* give the start save point.

| # | Level | End condition [A, B] | First | Last | Blocker | Fixed by |
|---|---|---|---|---|---|---|
| 1 | EnvWarehouse | the warehouse's last fight, `end_console` (console 8) → `outro` → `win` | stall (0) | end (5) | First: the training lessons wait for her moves (`chr_wait_animtype` in `train_movement_internal`, `train_fighting`, `train_shoot`); the harness does not play lessons. Covered end to end by `scripts/playthrough-check.sh`. | none needed |
| 2 | manplant | the fourth brain round (`brain_round_4`) → `outro` → `win` | end (0) | end (4) | — (`turret_deactivate` stub called, not blocking) | — |
| 3 | lab | volume `outro_volume_1` → `outro` → `win` | stall (0) | stall (3) | **B2**: `outro` assigns to the command name `ai2_allpassive`; our interpreter ends the task at that error, so `win` is never reached. | D3 |
| 4 | Airport | volume → `you_win` → `win` | end (0) | end (3) | — | — |
| 6 | Airport_III | `rappel_point` → `lsi_check_2` (needs the LSI) → `rappel` → `you_win` | end (0) | end (5) | — (needs the LSI picked up) | — |
| 8 | tctf | the last attackers die (`tsh_60`) → helicopter, Barabas → `final` → `win` | end (0) | end (4) | — (`chr_boss_shield` stub called, not blocking; `ai2_followme` not called on the way the harness took) | — |
| 9 | power | the death counter (`check_death`) reaches 0 → `you_win` | end (0) | end (5) | — | — |
| 10 | power_II | volume → `you_win` → `outro` | end (0) | end (3) | — | — |
| 11 | state | `check_outro`: nobody left in volume 24 → `Cut_outro` enabled → `outro` | stall (0) | stall (2) | **B1**: `Cut_outro` admits only team RogueKonoko (mask 0x20); she is placed as RogueKonoko but we spawn her as Konoko, so it never fires. | D3 |
| 12 | roof | vanilla: `OutroNinja`'s death → `outro`; AE: the mod's own end | end (0) | end (4) | — (`chr_boss_shield` stub called) | — |
| 13 | dream_lab | `evilkonoko`'s death → `you_win` | stall (0) | stall (2) | **B1**: `room_2` (spawns `evilkonoko`) is set off by volume `room2_copy`, which admits only RogueKonoko. | D3 |
| 14 | neuro | vanilla: `check_outro` (`trigvolume_count`) → `ending` enabled → `end`; AE: mod, `labstage_4` → `win` | stall (0) | stall (4 / AE 2) | Vanilla, **B1**: `Setup_Final` (volume `trigger_volume_08`) and `tv_check_outro` admit only RogueKonoko. AE: `Pod3_1_0` waits for TCTF guard `Pod3_BOS_1`'s health to drop (`chr_wait_health`); as RogueKonoko TCTF would be her enemy and she would fight it, so this is most likely **B1** too. | D3 (re-run after) |
| 18 | tctf_II | volume `you_win` → `outro` (Griffin choice: `killed_griffen`) | end (0) | end (5) | — (`turret_deactivate` stub called) | — |
| 19 | compound | Muro (`check_death2`) and Mutant Muro (`Outro`) → `win` → main menu | stall (0) | end (4) → menu | First, **B3**: `unlock44` turns her input off and spawns `C_Er79`; its patrol `patrol_79` should reach `patrolscript0080`, which turns input back on, but it never leaves its first point: a soft lock. Last: Muro dies at once (no boss shield, `chr_boss_shield` stub) and the level ends; `did_kill_griffen` (level 18's choice, 0 when unset) picks the ending. | D3 (B3); D5 (boss) |

### 2.1 The blockers

- **B1, the player's team.** Levels 11, 13 and 14 place Konoko on team RogueKonoko (5) [H: her placement's team], as
  the story has turned TCTF against her. `LevelWorld.SpawnPlayer` always spawns her on team Konoko (0). Trigger volumes
  of those levels admit only team 5 (team mask 0x20), so their end chains never start; on team 0 TCTF characters are
  also her friends instead of her enemies. Fix: spawn her with her placement's team (and check the team table's
  RogueKonoko rows). Blocks 11, 13, 14 (6 vanilla and 6 AE runs).
- **B2, assigning to a command name.** `ai2_allpassive = 1` (lab `outro`, compound `mutant`) is an error the original
  only printed (bsl.md §9); our interpreter ends the task there. In level 3 the outro never reaches `win`. In level 19
  `mutant` would stop before its end too (the harness's level 19 runs end without needing it). Fix in the interpreter:
  report the error and go on with the next statement. Blocks level 3 (4 runs).
- **B3, a scripted patrol that does not move.** Level 19 from its start: during the `unlock44` cutscene `C_Er79`
  stays at point 0 of `patrol_79`; the patrol's script points (door 44, then the end of the cutscene with `input 1`)
  never run. Needs a look at why that patrol does not start (its first point, door 44 still locked, or the AI turning
  to fight her). Blocks level 19 first (2 runs).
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
  through `chr_set_health … 0` and the die function's `lose`. Lethal falls without such a volume still do not kill
  (`LethalFallHeight` unused, D3).
- **Fire and gas** (levels 4, 6, 8): `chr_poison` from a volume's inside function now hurts whoever stands in it (the
  harness's player cannot be hurt).
- **Level 19's skip**: one cutscene span after `unlock44` never ends, so a skip of it runs for ever (the harness caps it
  at 6,000 ticks; the game's own skip has no cap). Same cause as B3.

## 3. Determinism

The harness takes no random choices: targets are ordered by distance, then object order; the world is the
deterministic simulation at a fixed 60 ticks per second. The same run gives the same `ticks` and `hash`
(`ObjectiveDriverTests.The_drive_is_deterministic`; repeated real-data runs of levels 4, 8, 12 and 13 gave the same ticks, and level 12 the same hash).
