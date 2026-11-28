# BSL: the level scripting language and its command catalogue

Survey for milestone 5a (spec `docs/superpowers/specs/2026-10-20-milestone5a-scripting-design.md`, §3.1 and §5).
Camera, cutscene, fade, letterbox and portrait commands are described in `cutscenes.md`; character placements (CHAR,
including the eight script-function names a character carries) in `characters.md`; this page covers the language, how
scripts are loaded and scheduled, how the game calls into them, save points, and every command levels 1–2 use.

Evidence tags: **[W]** oni2.net wiki (BSL:Manual, BSL:Introduction, BSL:Functions, BSL:Variables; the signatures on
BSL:Functions are the engine's own `dump_docs` text), **[D]** measured on the data with a throwaway parser that
reproduces the original lexer and parser rules (scratchpad, not in the repo) over every `.bsl` of both sets,
**[B]** read from a level script, **[L]** behaviour read from the original engine (described in our own words),
**[R-…]** a rule we define. Units: 1 tick = 1/60 s.

**Data sets [D].** Vanilla `GameDataFolder/IGMD`: 14 level folders, **59 files**, 25,008 lines, 57,693 tokens,
1,495 functions, 146 global variables, 12,195 calls. AE `GameDataFolder/IGMD`: **58 files**. AE = vanilla for
level 1 (`EnvWarehouse`, byte-identical); level 2 (`manplant`) differs in two files (widescreen-fix package: a camera
orbit in the intro and an `env_show`). Two folders of the measured AE install hold **optional fan mods the user
picked in the AE installer**, not vanilla scripts (corrected 2026-11-23; earlier taken for mods AE bundles):
`roof` (package 90225 "Oni Master's Mukade Spasm": `spasm*.bsl`) and `neuro` (package 90226 "Truth of the Uncle":
`main/logic/cutscene/particle.bsl`). The installer's `Installation.log` lists them under "Selected mods", apart from
the core mods, and says it cleared those two targets for them; the game does not run them (§1, "AE installer mods").
They are the only files with string literals, `dmsg`, strings longer than 63 characters, a trailing
comment after an old-style call, and an unterminated string. All files are ASCII with CRLF line ends (3 AE files mix
CRLF and LF), tabs for indentation, no BOM; 24 vanilla files have no final newline.

## 1. Files, folders and loading [L, D]

- The level record (`ONLV`) names the script folder: `IGMD/<name>`. Level 1 → `EnvWarehouse`, level 2 →
  `manplant`, 3 `lab`, 4 `Airport`, 6 `Airport_III`, 8 `tctf`, 9 `power`, 10 `power_II`, 11 `state`, 12 `roof`,
  13 `dream_lab`, 14 `neuro`, 18 **`tctf_II`** (folder on disk: `tctf_ii`), 19 `compound` (both sets) [D]. The match
  must be case-insensitive.
- On level load the script database is wiped and **every `.bsl` file of that folder** is read (no subfolders, no
  shared/global folder in either data set), each file tokenised and parsed in turn. Parsing a file registers its
  functions and evaluates its global `var` declarations at once. If a file fails to parse, the loader **stops**:
  that file and every file after it in directory order are missing for the level [L]. Directory order is the OS
  listing order (alphabetical on the original platforms).
- **AE installer mods [D, R-AeScriptMods].** The AE installer (`AE/AEInstaller`) copies script packages into `IGMD`:
  the core "Vanilla BSL" package (05100, Bungie's scripts) into every folder, core add-ons (package number below 10000,
  `HasBsl -> Addon` in `Mod_Info.cfg`, e.g. 04000 Widescreen Fixes) over single files, and then each optional script
  mod the player selected (number 10000 and up, `HasBsl -> Yes`), which **clears** its level's folder first ("only the
  highest numbered mod that applies changes to a level will be used"). The original engine then plays the mod. Ours
  (`LevelScriptFiles`): when a package listed in `GameDataFolder/installed_mods.xml` is such an optional mod with a
  `bsl/common/<level>` folder, the level's story scripts are rebuilt from the installer's packages instead (the core
  whole-folder packages, then the core add-ons by file name, in number order) and the run logs `play: this install's
  IGMD/<level> holds the AE installer mod '<name>'`. The start-visibility scan (collision.md §4.1) uses the same files.
  Without the installer folder the installed `IGMD` folder runs as before. Original vs modern: the original runs the
  mod; we run the story, since a mod picked in the installer silently replaced a story level (level 12 started as
  Mukade Spasm's arena on the roof, level 14 would have been Truth of the Uncle).
- All files are loaded before the level's characters are created (so a character's spawn script exists when it
  spawns), and **`main`** (no arguments) is run once at the very end of the level load, before the first game tick
  [L]. Every folder in both sets has exactly one `main`, in the file whose name ends in `main.bsl` (`spasm.bsl` in
  the Mukade Spasm mod) [D].
- Names are global across the folder: a function or global defined twice is an error ("already declared") [L]; the
  data has no duplicates [D]. Functions and variables live in separate namespaces in the database, but lookups by
  name take the first symbol of any kind, so a variable named like a function would break calls; the data has no such
  clash, and no script function shadows an engine command [D].

Per level [D] (files / tokens / functions / globals):

| Folder | Vanilla | AE |
|---|---|---|
| EnvWarehouse (1) | 7 / 8,293 / 175 / 34 | same |
| manplant (2) | 5 / 3,821 / 90 / 9 | 5 / 3,852 / 90 / 9 |
| lab | 4 / 2,884 / 81 / 5 | same |
| Airport | 3 / 2,167 / 70 / 3 | same |
| Airport_III | 3 / 3,124 / 113 / 6 | same |
| tctf | 6 / 4,525 / 141 / 7 | same |
| power | 5 / 3,399 / 87 / 10 | same |
| power_II | 4 / 3,436 / 96 / 7 | same |
| state | 3 / 2,341 / 64 / 4 | same |
| roof | 4 / 4,306 / 123 / 11 | 3 / 2,289 / 51 / 2 (mod) |
| dream_lab | 4 / 3,136 / 103 / 8 | same |
| neuro | 4 / 5,037 / 107 / 7 | 4 / 4,401 / 120 / 9 (mod) |
| tctf_ii | 3 / 5,486 / 130 / 17 | 3 / 5,490 / 130 / 17 |
| compound | 4 / 5,738 / 115 / 18 | 4 / 5,741 / 115 / 18 |

Level 1 files: `warehouse_main` (main, 1 global), `warehouse_level_scripts` (61 functions, 9 globals),
`warehouse_training_scripts` (36, 14), `warehouse_train2` (45, 10), `warehouse_cutscene` (11), `warehouse_particles`
(16), `warehouse_anim_scripts` (5). Level 2: `manplant_main` (main, 7 globals), `manplant_level_logic` (74, 2),
`manplant_cutscene` (7), `manplant_anim_scripts` (6), `particle_scripts` (2).

## 2. Lexical structure [L, verified D]

The lexer works on raw bytes and produces a flat token list per file (limit 8,192 tokens per file; largest file:
`warehouse_training_scripts.bsl`, 2,655 tokens) [L, D].

- **Line ends**: `\n`, `\r`, `\r\n` and `\n\r` each count as one line end. A line end sets a **"newline follows"
  flag on the previous token**; the parser uses that flag as a statement terminator (§3.2). End of file sets it too.
- **Whitespace**: space, tab and other C whitespace separate tokens.
- **Comments**: `#` to end of line. The comment swallows its line end **without setting the newline flag** on the
  token before it [L]. A trailing comment after a statement that relies on the line end (old-style call, `x = 1`
  without `;`) therefore glues the next line onto it [W, L]. Data: never in vanilla; once in the AE roof mod [D].
- **Identifiers**: a letter or `_`, then letters, digits, `_`. Case-sensitive. Names may begin with an
  upper-case letter (`Kon`, `IntroKonoko01`) and contain digits anywhere after the first character. A name that is
  all digits is a number token, not a name.
- **Reserved words**: `func var if else return sleep fork schedule at repeat every iterate over using for` and the
  types `int float bool string void`; `true`/`false` become bool constants (1/0); `eq ne and or` are operators.
  A reserved word can never be an old-style argument (it would end the call with an error) — none is used so [D].
- **Numbers**: start with a digit, `.`, or `-` immediately followed by a digit; then any run of digits, `.` and
  `-`. With a `.` it is a float, else an int. The value is read C-`scanf` style from the start of the run, so
  `5-6` is the single int token **5** and `x -1` is `x` followed by the constant −1 (a syntax error) [L, W]. Leading
  dot is allowed: `.15` (137 uses) [D]. Negative literals: 5 (all `chr_animate … -1`) [D].
  **`f` followed by a digit** starts a number too: `f60` is the int 60 [L]. 520 uses, all as `sleep f60` [D].
- **Strings**: `"…"` on one line, no escapes, kept verbatim. An unterminated string logs a lexical error and ends at
  the line end; lexing continues [L]. Vanilla scripts contain **no string literals at all**: every string argument
  is a bare name (§3.3) [D]. AE mods: 68 literals, 20 longer than 63 characters, 1 unterminated
  (`roof/spasm.bsl` line 221).
- **Punctuation**: `( ) [ ] { } , ; : = + - | ! < > <= >=`. Anything else (`*`, `/`, `&`, `'`, `$`, `==`, `!=`, …)
  is an illegal character: lexical error, and the whole file fails to load [L]. None occurs [D].

## 3. Syntax

### 3.1 Grammar [L, verified D]

```
file        := { vardecl | funcdef } EOF
vardecl     := "var" type NAME [ "=" expr ] ";"                ; ';' always required
funcdef     := "func" [ type ] NAME [ "(" [ "void" | param { "," param } ] ")" ] "{" stmts "}"
param       := type NAME                                       ; at most 8
type        := "int" | "float" | "bool" | "string" | "void"
stmts       := stmt { stmt }                                   ; a stmt may be empty
stmt        := "{" stmts "}"
             | vardecl                                         ; local variable
             | expr END
             | "sleep" expr END
             | "fork" call END
             | "return" [ expr ] END
             | "if" "(" expr ")" stmt [ "else" stmt ]
             | "schedule" call ( "at" expr END | "repeat" expr "every" expr END | END )
             | "iterate" "over" NAME "using" NAME stmt
             | (empty)
expr        := operand { binop operand }
operand     := "(" expr ")" | "!" operand | call | NAME | INT | FLOAT | STRING | BOOL
call        := NAME "(" [ expr { "," expr } [ "," ] ] ")"     ; new style
             | NAME { NAME | INT | FLOAT | STRING | BOOL }     ; old style, ends at the token before a line end
binop       := "=" | "+" | "-" | "eq" | "ne" | "<" | ">" | "<=" | ">=" | "and" | "or"
END         := ";" , optional if the previous token is followed by a line end
```

- The return type, the parameter list and its parentheses may be omitted (`func music_force_stop {…}`): 12 vanilla
  functions omit the return type, 6 omit the parentheses (1 in level 2) [D]. 105 definitions put the name on the
  line after `func void`, some with `(void)` split over further lines (`func void⏎Kon(⏎void)`) [D].
- `else` exists and works [L, W] but is **never used**; nor are `return`, `schedule`, `iterate`, `for`, `and`,
  `or`, `!` [D]. All 1,495 vanilla functions are `void`; parameter types: `string` 2,225, `int` 19; no function
  has more than one parameter [D]. Globals: all `int`, initialised with an int constant or not at all [D]. Locals:
  13 declarations per set, 7 of them `var bool eggman;` [D].
- `if` bodies always use braces in the data (559 ifs, nesting up to 5) [D].

### 3.2 Statement ends, old-style and new-style calls [L, W]

A statement ends at `;` or, if the token before it has the newline flag, at the line end (a `;` is then optional).
Variable declarations always need `;`.

A call is **new style** when a name is followed by `(`. It is **old style** when a name is followed either by a line
end (no arguments) or by a name or constant (arguments): `sleep 60` is not a call (sleep is a statement keyword,
its argument an expression) but `door_lock 16`, `ai2_spawn A_t48`, `cm_reset` are. Old-style arguments are single
tokens up to and including the one before the line end; anything else on the line (`;`, `(`, an operator) is an
"illegal token in old style function" error [L]. Hence `dprint "x";` is an error [W].

The parser runs at load time to register functions and **again while executing**, and the old-style test differs:
at load any name qualifies; while executing, only a name that is a defined script function or engine command does
[L]. A lone name that is not a function is therefore evaluated as a variable and does nothing (§10). Data [D]:
vanilla calls are 11,301 old style and 894 new style; in level 1, 1,400 old / 83 new; level 2, 747 / 73.

### 3.3 Names as values [L, W]

- **Old-style arguments are never looked up**: a name argument is passed as the literal string of its spelling,
  even if a variable of that name exists. `dprint rating` prints "rating", not the score (8 such `dprint`s in level 1,
  10 name-equals-variable cases in vanilla) [D].
- **In an expression** (new-style arguments, conditions, assignments) a name is looked up: local → parameter →
  global → engine variable; if nothing is found the name **evaluates to its own spelling as a string**. That is how
  `trigvolume_enable(intro_enemies_tv, 0)`, `particle(lock1_locklight01, do, stop)`,
  `cinematic_start(KONnametag, 180, 180, 19, 7, 20, false)` and `chr_has_empty_weapon(char_0)` pass names [D]. If
  the name is a function, reading it as a value is an error [L]; no data case [D].

### 3.4 Types, values and conversions [L, W]

| Type | Default | Notes |
|---|---|---|
| `int` | 0 | 32-bit, wraps |
| `float` | 0.0 | 32-bit |
| `bool` | false | stored as one byte; `true`/`false` constants |
| `string` | "" (engine variables: 64-char buffer) | no operations; comparison unreliable |

Implicit conversions (assignment, declaration initialiser, passing to a script parameter): int→float, int→bool
(≠0), bool→int, float→int (truncate), float→bool; anything ↔ string is an "illegal type conversion" error. When an
argument is passed to a **command**, only bool→int, int→float and int→bool promotions are allowed (§5.2).

### 3.5 Operators [L, W, D]

| Operator | Precedence | Result | Original behaviour |
|---|---|---|---|
| `!` (prefix) | 255 | bool | on int or bool |
| `+` `-` | 20 | type of the **left** operand | the right operand's bits are reused unconverted (int + float gives garbage) |
| `eq ne < > <= >=` | 10 | int 0/1 | compares as ints if the left is int/bool, else as floats; strings compare pointer bits |
| `and` `or` | 5 | bool | both sides evaluated; int/bool only |
| `=` | 0 | assigned value | left side must be a variable; value converted to its type; works on engine variables |

Evaluation uses an operator stack per parenthesis level that pops **at most one** pending operator when a lower-or-
equal operator arrives, so mixed chains of three or more operators can associate oddly; `a eq b + c and d` becomes
`a eq ((b + c) and d)` [L]. Limits per function frame: 4 parenthesis levels (an expression and each new-style
argument open one implicitly), 4 pending operators per level, 16 values on the stack. **Vanilla uses only** `=`
(413 assignment statements), `eq` (483), `ne` (67), `-` (97), `+` (38), `<` (1), `>` (1); at most two operators and
two parenthesis levels per expression; no mixed int/float arithmetic [D].

## 4. Functions and calls

### 4.1 Script functions [L, W]

- Calling a script function runs it to completion before the caller continues (it may block: the caller's whole
  task then waits). Missing arguments get the type's default; **extra arguments are dropped silently**; a string
  given for a number (or vice versa) is an error and the call does not happen. 197 vanilla calls pass fewer
  arguments than declared, e.g. `level_start` (declared `string ai_name`) is called bare from `main` [D].
- **Call depth**: at most 6 frames per task, counting the frame a blocked command occupies; deeper calls fail
  ("recursion fails at ~5" [W]). Deepest chains [D]: level 1 depth 4 (`end_console → outro_start → outro_start2 →
  outro`), level 2 depth 5 (`main → func_start → brain_counter → brain_round_1 → save_point_4`). No recursion and no
  self-forking loops anywhere [D].
- A function that returns a value may not contain `sleep` (load error) and cannot be scheduled [L]. A `void`
  function in the original leaks the value of its last expression statement to its caller (the "dprint return value"
  bug [W]); no data case depends on it [D].

### 4.2 Commands (engine functions) [L, W]

About 300 engine commands are registered (with aliases such as `playback` = `chr_playback`, `playback_block` =
`chr_playback_block`), plus about 200 engine variables. Each command has a parameter specification like
`[ai_name:string | script_id:int] anim_name:string [num_frames:int | ] [interp_frames:int | ]`: alternatives with
`|`, optional groups `[x | ]`, legal values `{0 | 1}`, repeats `+` [L, W]. Some commands (e.g. `particle`,
`chr_wait_animtype`, `begin_cutscene`, `lock_keys`, `cutscene_sync`, `win`, `lose`) have none and read their
arguments themselves.

Argument matching [L]: every alternative is tried; a missing trailing argument is filled with the type default
(0, 0.0, false, "") — this applies to *any* parameter, not only bracketed ones; surplus arguments are discarded;
legal-value lists must match; only bool→int, int→float, int→bool promotions are allowed. The alternative with the
fewest discarded, then fewest filled, then fewest promoted arguments wins. No match → "parameter list does not match"
error and the command is not executed. Examples [D]: `fade_in` without a value = `fade_in 0` (7× in level 1);
`cm_interpolate KonCamFinish01` = 0 frames; `gs_farclipplane_set 5000` promotes to float; `ai2_dopath X Y 1` and
`console_activate 1 1` drop the extra argument; **level 2's `ai2_tripalarm konoko 1` matches nothing** (the alarm
number must come first) and does nothing (`manplant_cutscene.bsl` 280).

Character arguments (`ai_name | script_id`) accept a character name or a number; a string that reads as a number
(C `%d`) is a number. Konoko is `0` / `char_0` in the data [D] (`characters.md` covers name and index lookup).

**Return values**: commands that return a value push it into the expression (`trigvolume_count` int, `env_broken`
int, `chr_has_lsi` bool, `chr_has_empty_weapon` bool, `chr_is_player` bool, `did_kill_griffen` int, `difficulty`
int). Levels 1–2 use them only in `var int x = cmd(…);` and `if (cmd(…) eq n)` [D]. A command that fails reports an
error and the script continues with the next statement [L].

## 5. Execution model [L]

### 5.1 Tasks

A **task** is one running script call chain with its own call stack. Tasks are created by `main`, by `fork`, by
`schedule`, and by the engine when an event calls a script function (§6). A new task **runs immediately and
synchronously** from its first statement until it ends or blocks; only a blocked task is kept. Kept tasks live in a
table of **32 slots** (a new task takes the lowest free slot); when all 32 are taken the new task is silently lost
(console message only).

Blocking happens three ways:
- `sleep N`: the task wakes at game tick `T + N`, `T` = the tick in which the sleep ran (game time does not advance
  during a tick). Vanilla sleeps are 1 to 18,000 ticks, always an int constant [D].
- A command asks for a **stall**: the task is re-run every tick, re-calling *the same command with the same
  arguments*, until the command no longer stalls; then the statement after it runs in that same tick.
- A command asks for a **delay of N ticks** (only `playback_block`: the film's length): like `sleep N` placed after
  the command.

### 5.2 One game tick

Per tick, in this order: countdown timer (its script fires here) → player input → AI update (AI alarm/combat/out-of-
ammo/no-path scripts fire here) → **script scheduler** → doors → characters (trigger volumes, hurt/defeated/death
scripts, deferred to the end of each character pass) → mechanics, consoles, weapons, physics, particles, objects,
portraits, HUD → camera update → game time + 1. The first tick has game time 0; `main` runs before it.

The scheduler visits the 32 slots in index order once per tick: a sleeping task whose wake tick has come continues
from where it stopped; a stalled task re-calls its command. A task's first error deletes it and **skips the remaining
slots for that tick** [L] (a quirk we do not keep, R-BslErrors).

### 5.3 `fork`

`fork f(args)` / `fork f` evaluates the arguments in the caller, then starts `f` as a new task **immediately**: the
child runs until it blocks or ends, then the parent continues in the same tick [L, W]. A child that blocks gets a slot;
if that slot is after the parent's, it is not looked at again this tick (wake ticks are ≥ T+1 anyway). Data: 63
vanilla forks, all of script functions, all old style but one; level 1 has 12 (`do_alarm_sound` ×4, `Kon`, `lights`,
`encourage_dash`, `combo_wait`, `remove_reload_message`, `remove_reload_message2`, `pickup_powerup`,
`jumping_sounds`), level 2 one (`soundplay`) [D]. Forking a missing function is an error [L] (a crash per [W]).

### 5.4 `schedule` (unused) [L, W]

`schedule f(args) at N` runs `f` once N ticks later; `schedule f(args) repeat K every N` runs it K times every N
ticks (K = 0: forever). Unused in every level [D].

### 5.5 `if`, `return` and the original's scope quirks [L, W]

The interpreter walks over untaken branches instead of jumping. Two consequences in the original:
1. **`return` exits even from an untaken branch** (the manual's "return fires out of scope" [W]). `return` is never
   used [D].
2. **After a local `var` declaration executes, every expression for the rest of that run of the task is evaluated
   even inside untaken branches** (until the task next blocks): assignments in skipped branches happen; calls and
   sleeps in them do not [L] (the manual's `broken_if` [W]). In level 1 this hits `need_ammo`
   (`warehouse_train2.bsl`): after `var int empty_weapon = …` the skipped `already_reloaded = 0;` still executes, so
   the "reload" prompt logic is reset whenever that function runs with a non-empty weapon or is re-entered. The other
   level-1 local declarations (`checkLSI`, `t70`, `targets_gone`) have no assignment in a skipped branch [D].

`iterate over X using Y` needs an engine "iterator"; the engine registers none, so it can only fail [L, W].

### 5.6 Errors [L]

Errors print to the developer console (file, function, line) and never stop the game. A syntax error at load drops
the rest of the folder (§1). At run time: an unknown name in an expression becomes a string (§3.3); assigning to an
undeclared or read-only name or a type error prints an error and the statement continues or is skipped; a command
argument mismatch skips the command; a parse error while executing deletes the task. Only `script_reload` (console)
reloads a folder.

## 6. How the game calls scripts [L, W]

Every engine call passes **one string argument: the name of the character involved** (or `none`); functions
declared `(void)` simply drop it (§4.1). Event functions start as new tasks, run immediately (§5.1).

| Caller | Function name from | When | Phase |
|---|---|---|---|
| Level load | `main` | once, after loading | before tick 0 |
| Character (CHAR, `characters.md`) | spawn script | when the character is created (scheduled 1 tick later if created at game time 0) | spawn point |
| | die / hurt / defeated scripts | on death, on being hurt, on being defeated | end of the character pass |
| | alarm / combat / out-of-ammo / no-path scripts | AI events, **each at most once per character** | AI update |
| Trigger volume (TRGV) | entry / inside / exit scripts | character enters / is inside / leaves, per volume filters | end of the character pass |
| Console, door, laser trigger | the object's event list: "script" events (plus built-in door/console/trigger events) | console used, door event, laser tripped | end of that object's update |
| Patrol path waypoint | `patrolscript%04d` (e.g. `patrolscript0001`) | "trigger script" waypoint; the "play script" variant pauses the patrol until the task ends | AI update |
| `timer_start <seconds> <function>` | the named function, no argument | when the countdown reaches 0 | timer phase |
| Developer console | any line of script | — | — |

Trigger-volume, death/hurt/defeated and event-list calls are queued while the volumes/characters are processed and
run right after, in queue order, up to 128 per pass. An event naming a function that does not exist prints an error.

Level 1 defines 175 functions; **136 are never called from script text** (trigger volume, console, character,
path and timer entry points: `t01`…`t77`, `unlock1`…`unlock6`, `s2`…`s4`, `track1`…`track17`, `train_*`,
`patrolscript0001…0010`, `rat1…7`, `bug0…8`, `OutroLose` (timer), …). Level 2: 70 of 90 (incl.
`patrolscript0300`, `save_point_2/3`, `you_win`, `you_lose`) [D]. These names are the cross-check list for the
trigger-volume, console and character surveys.

## 7. Blocking commands [L]

Two different meanings of "blocking":

| Command | Waits for | Then |
|---|---|---|
| `sound_dialog_play_block <dlg>` | the dialogue line **already playing** to end (end = start tick + sound length in ticks, or 120 ticks if the sound is missing; the original also ended it early if the audio stopped first) | starts its line (and its subtitle) and **returns at once** |
| `sound_dialog_play <dlg>` | — | starts the line; **if a line is already playing, the new one is dropped** |
| `sound_dialog_play_interrupt <dlg>` | — | stops the current line, starts this one |
| `cm_interpolate_block`, `cm_anim_block`, `cm_orbit_block` | the camera to stop being busy | starts the move, returns at once (`cutscenes.md` §3) |
| `cm_wait` | the camera to stop being busy | — |
| `chr_animate_block` | the character's current scripted-animation lock to run out | starts the animation, returns at once |
| `chr_envanim_block` | the character's current environment animation to end | starts the new one |
| `env_anim_block`, `env_setanim_block` | the object's current animation to end | starts |
| `playback_block` | — | starts the film, then **sleeps for the film's length** |
| `chr_wait_animtype <chr> <type…>` (up to 16 types) | the character to be in one of the animation types (main or overlay) | — (no wait if the character is not active or no type is valid) |
| `chr_wait_animation <chr> <anim…>`, `chr_wait_animstate <chr> <state…>` | the character to play one of the animations / reach one of the states | — |
| `chr_wait_health <chr> <hp>` | health at or below the value | — |
| `text_console <name>`, `splash_screen <name>` | — | open a **modal** screen: the whole game is frozen until dismissed (`splash_screen` on the next drawn frame); no game time passes |

So a sequence of `sound_dialog_play_block` lines plays them back to back, and `sound_dialog_play_block pause` (a
silent dialogue sound named `pause`, 6× in level 1, 2× in level 2 [D]) is the idiom for "wait until the previous line
has finished". The function returns while its last line is still playing. Everything else in levels 1–2 is
non-blocking. Every wait above is measured in ticks except the modal screens.

## 8. Save points, restart and level flow

### 8.1 Engine side [L]

- `save_point` (engine int variable) = the save point the level was entered at: **0** for a fresh start,
  **K** when the player continues from save point K. It is set before the level loads, so `main` sees it.
- `save_game K [autosave]` records a **continue** for (level, K) in the persistent save file: Konoko's position,
  facing, hit points (plus any hypo still healing), maximum hit points, ammo clips, energy cells, hypos, shield and
  invisibility charge, keys, LSI flag, and the three weapon slots with each weapon's class and magazine. `autosave`
  also plays the autosave sound and shows the localised "autosave" message for 120 ticks. It sets `save_point` = K.
  At most 10 save points per level (0–9).
- `restore_game` applies the stored continue to Konoko (hit points scaled if the maximum differs; weapons rebuilt)
  — unless none is stored or it is marked "ignore". It does not move anyone else; the level script recreates the
  world state itself.
- **Level 1 save point 1 exists from the start**, flagged "ignore restore": it is the load-menu entry "Syndicate
  Warehouse" (skip the training) and its `restore_game` does nothing. Level 1's other points are listed as "Save
  Point K−1"; other levels' as "Save Point K".
- `win`: the level ends; the continue is cleared and the next level (number order 1, 2, 3, 4, 6, 8, …, 19) loads
  with `save_point` 0. `lose`: the level is lost (pause/fail screen; the player reloads a save point or restarts).

### 8.2 Script side [B, D]

Every level branches on the save point once, at load:

- **Level 1**: `main` sets fog and the far clip plane, hides group 2010, creates objects 20, then calls
  `level_start`. `level_start` disables four trigger volumes, starts a lock light, copies `save_point` into
  `my_save_point` and has one `if` per value 0–5. Point 0: allows the movement training (`can_train_movement = 1`)
  and shows `training_splash_screen`. Points 1–5: lock doors and stop lights already passed, spawn the enemies of that
  section (e.g. point 5: `WH_Thug_A`, `WH_Striker_B/C/D` with paths and job states), set the target, call
  `restore_game`, show `warehouse_splash_screen`; point 1 then plays `swing_cutscene` (the warehouse intro), point 5
  restarts the countdown (`train_timer`). The checkpoints are written by `s1`–`s4` → `save_game 2…5 autosave`
  (each only if `my_save_point` differs, so restarting at a point does not re-save it). `s1` is called at the end of
  `swing_cutscene`; `s2`–`s4` are trigger-volume functions.
- **Level 2**: `main` hides group 555, creates objects 1201–1208 and starts their animations, sets fog, calls
  `func_start`, then runs
  the intro cutscene `intro` only if `my_save_point` is 0. `func_start` reads `save_point` directly, with branches
  0–4 (spawns, door locks, `restore_game`, objectives; branch 1 sleeps 30 ticks inside `main`'s call). Save points
  1–4 are written by `save_point_1` (end of the intro), `save_point_2/3` (trigger volumes) and `save_point_4`
  (`save_game(4, autosave)`; point 3 is not an autosave).
- `how_far_along` (level 1) is **not** a save mechanism: it is a script global recording the training step (1 =
  movement … 7 = throws) that the training functions test; it starts at 0 and is reset by the cutscenes.

### 8.3 As built (milestone 5a Task 26)

`LevelFlow` keeps the continue the level was entered with (`LevelWorldOptions.Checkpoints.Get(level, save_point)`;
level 1's save point 1 has a built-in ignore continue) and `save_game` replaces it. A continue stores position,
facing, health + pending hypo (the pending part also on its own), the maximum, clips, cells, hypos, shields, cloaks,
the LSI, keys (always 0: no keys exist) and the one weapon our characters carry, with its magazine. `save_game K`
outside 0–9 warns and saves nothing; 0 warns and saves (as the original); `autosave` plays the event sound and shows
`autosave` for 120 ticks even then. `restore_game` always sets `TextState.RestoredAt` (objectives are silent for 300
ticks) and applies the continue unless there is none, its point is 0 or it is an ignore one: health (scaled by the
maximum's ratio), position and facing, the inventory, and the weapon rebuilt drawn. `win`/`lose` set the outcome once.
The countdown (`timer_start s f`) is round(s × 60) ticks, at most an hour, counted down in the Timer phase: the tick
sound on whole seconds above 10 s, the function `f` (no argument) when it reaches 0, issued on tick T it runs on tick
T + s × 60 before that tick's scripts, then 00:00 for 300 ticks; `timer_stop` plays the success sound if it ran. The
critical-time condition sound of the last 10 s is not reproduced. Measured on a box world (both sets): level 1 at save
point 5 spawns `WH_Thug_A`, `WH_Striker_B/C/D`, locks door 48, restores, opens `warehouse_splash_screen`, and 7 ticks
after the splash `train_timer` starts a 10,800-tick countdown to `OutroLose`; level 2 at point 0 begins its intro's
cutscene on tick 14; at point 1 no cutscene runs and `set_objective_1` prints on tick 30 (objective 1, silent after
the restore). Continues live in the game's `user://checkpoints-ae.json` or `user://checkpoints-vanilla.json`, one file per data set (`JsonCheckpointStore`); a retry or restart
builds a new world from the level data, so nothing of the old run survives (Review Focus 2's test).

**As built in Play (milestone 5a Tasks 30–31).** An interactive run reads its data set's checkpoint file once (a corrupt one
is a warning and no continues) and writes it after every `save_game` (a temporary file moved over the old one); unattended runs (checks, screenshots) keep continues in memory and never touch the file, so
`--from-save=K` in a check enters point K with no continue (the level's own `restore_game` then restores nothing and
Konoko stays at her placement). The death screen's Retry enters the level's latest stored point, Restart point 0;
`win` loads the next level of `LevelOrder` at point 0, nothing carried over (level 1's end gives level 2's Konoko her
own `w1_tap` and one clip). A death caused between ticks (a console line) or after the fight (a die script, the
countdown's function) runs its die script on the next tick. The level 1 playthrough reaches level 2 in 38,801 ticks
on both sets, its save points 2–5 stored on the way.

## 9. Engine variables levels 1–2 touch [D, W]

| Variable | Type | Level 1 | Level 2 | Meaning |
|---|---|---|---|---|
| `save_point` | int | read (`level_start`) | read ×5 (`func_start`) | entry save point (§8) |
| `gl_fog_red/green/blue` | float | `= .15` in `main` | `= .15` in `main`; `= 0` in the outro | fog colour |
| `gl_fog_start` | float | `= .99` | `= .98`; `.975` | fog start (fraction of the depth range) |
| `gl_fog_end` | float | — | `= .999`, `= 1` (outro) | fog end |
| `wp_disable_fade` | bool | 1 / 0 (firing range) | — | dropped weapons do not fade (`weapons.md`) |
| `ui_suppress_prompt` | bool | 1 / 0 (training) | — | hide the "press action" prompt |
| `invincible`, `omnipotent` | bool | 1 (only in the unused `cheater`) | — | cheats |
| `cm_distance` | float | — | AE only: 300 / 33 (intro orbit) | follow/orbit camera distance |

Also related: `gl_fog_start_changeto 0.92 60` (level 2 command, smooth fog change) and `gs_farclipplane_set 5000`
(both levels). Other levels also assign `marketing_line_off`, `chr_big_head`, `unstoppable`, `ai2_boss_battle`,
`ai2_ignore_player`, `gl_fog_end`. Default values after a level load are on BSL:Variables [W]. Assigning to a name
that is a command (`ai2_allpassive = 1`, compound and lab) or undeclared (`end_counter`, `final_count` in neuro) only
prints an error [L, D]; the task goes on with the next statement. Ours does the same since D3 (R-BslErrors), so lab's
`outro` reaches `win` (level-completion.md, blocker B2).

**R-BigHead [L].** `chr_big_head` (bool, false at every level load) draws every character with a big head: the head
part's matrix is scaled by `chr_big_head_amount` (float, 4 at start; the console's "Controls the size of the big head";
no script assigns it, so ours keeps 4 as a constant and adds no engine variable: a new one would change every capture's
bytes) about the head's own origin; the cheat `bighead` toggles the same flag. Level 13 (dream_lab, both sets) is its one use in
the data: the four `mini_strike` strikers' die scripts count `bighead_counter` down from 4, and the last runs `big_head`
(`sleep 200`, `chr_big_head = 1`, `timer_start 120 small_head`); `small_head` clears the flag when the countdown runs
out, and nothing stops it earlier. Ours (`LevelWorld.HeadScale`, read by the character views every frame; the hit
spheres keep their size): before this the flag was only stored, so the HUD countdown seemed to do nothing
(play-through 5, 2026-11-28). Tests: `BigHeadTests`, `DreamLabRealDataTests`.

## 10. Oddities found in the data [D]

- **No-op lines**: a lone name that is not a function at run time does nothing (§3.2): level 1
  `sound_dialog_play_pause` ×3 (no such command; the intended pause does not happen), `sleep7` (typo for `sleep 7`),
  `rating` (a variable); level 2 `dprint_disable_obj_trig_1_active`. Elsewhere: `TerminalTwo1`, `set_objective_5`,
  `save_game_2`, `cutscene_sync_mark` ×4, `outro` ×2 (compound defines `Outro`: **identifiers are case-sensitive**,
  so the call does nothing), AE mods `save_point_2`, `kerr_console_music_start`, `cutscene_start`.
- `dprint <variable name>` prints the name (§3.3).
- Level 2 `ai2_tripalarm konoko 1`: argument mismatch, not executed (§4.2).
- `need_ammo` assignment leak (§5.5).
- neuro (vanilla) `final_count`/`end_counter` are never declared: arithmetic on the name string, garbage.
- All 151 command names used anywhere exist in the engine; no data calls a command the engine lacks [D].
- Every sleep, timer and wait is in ticks; nothing waits on wall-clock time except the modal screens.

## 11. Command catalogue, levels 1 and 2

Counts are calls in script text (comments excluded) [D]: L1 = `EnvWarehouse`, L2 = vanilla `manplant` (AE value in
brackets when different). Signatures are the engine's `dump_docs` form [W, L]; `chr` = `[ai_name:string |
script_id:int]`. **Blk** = blocking (§7). **Needs** = data owned by another survey.

| Command | L1 | L2 | Signature | Meaning | Subsystem | Blk | Needs |
|---|---|---|---|---|---|---|---|
| `particle` | 161 | 70 | `tag cmd [event]` (no spec) | env particles with this tag: `create`, `kill`, `reset`, `do <event>` or `<event>` (`start`, `stop`, `pulse`, `explode`) | particles | | particles.md (tags, events) |
| `ai2_spawn` | 79 | 45 | `ai_name [force]` | create the named placed character (incl. not-initially-present) | chars | | characters.md |
| `trigvolume_enable` | 82 | 21 | `name enable:{0\|1} [all\|entry\|inside\|exit]` | switch a trigger volume (or one of its scripts) on/off | trigger volumes | | TRGV survey |
| `sound_dialog_play_block` | 107 | 44 | `name` | queue a dialogue line after the current one | sound | **yes** (§7) | sound survey (dialogue, subtitles) |
| `sound_dialog_play` | 47 | 54 | `name` | play a dialogue line now (dropped if one is playing) | sound | | sound survey |
| `sound_dialog_play_interrupt` | 4 | 1 | `name` | cut the current line, play this | sound | | sound survey |
| `dprint` | 72 | 71 | `astring:string` | developer-console line | debug | | — |
| `message` | 102 | 0 | `message:string [timer:int]` | on-screen text by tag from the level's subtitle/message text (tag tried as is, then without its first letter), optional duration | text | | sound/subtitle survey |
| `message_remove` | 75 | 0 | `[message:string]` | remove that message (or all) | text | | — |
| `text_console` | 13 | 5 | `name:string` | modal text-console pages (TXCA) | text/UI | modal | console/TXCA survey |
| `cm_interpolate` | 32 | 35 (34) | `cam_name:string num_frames:int` | camera blend to an OBAN's frame 0 | camera | | cutscenes.md |
| `cm_interpolate_block` | 10 | 13 | same | as above after the camera is free | camera | yes | cutscenes.md |
| `cm_anim` | 9 | 2 | `{move\|look\|both} anim_name` | play a camera animation | camera | | cutscenes.md |
| `cm_anim_block` | 4 | 0 | same | after the camera is free | camera | yes | cutscenes.md |
| `cm_reset` | 11 | 14 | `[maxspeed] [maxFocalAccel]` | back to the follow camera | camera | | cutscenes.md |
| `cm_wait` | 5 | 1 | — | wait while the camera is busy | camera | yes | — |
| `cm_jello` | 1 | 0 | `mode:{0\|1}` | camera wall see-through | camera | | — |
| `cm_orbit` | 1 | 0 (1) | `speed:float [stopangle:float]` | orbit the star character | camera | | cutscenes.md |
| `door_unlock` / `door_lock` | 28 / 14 | 21 / 22 | `door_id:int` | (un)lock a door by its id | doors | | door survey |
| `door_open` / `door_close` | 0 / 1 | 5 / 1 | `door_id:int` | force open/close ("may not stay") | doors | | door survey |
| `door_jam` / `door_unjam` | 0 | 5 / 2 | `door_id:int` | freeze/unfreeze a door in its state | doors | | door survey |
| `console_reset` | 10 | 17 | `console_id:int` | console back to its initial state | consoles | | console survey |
| `console_activate` / `_deactivate` | 5 / 5 | 1 / 6 | `console_id:int` | enable/disable a console | consoles | | console survey |
| `trigvolume_reset` | 20 | 5 | `name:string` | volume back to its load state | trigger volumes | | TRGV survey |
| `trigvolume_count` | 7 | 0 | `trig_id:int` → int | characters inside a volume | trigger volumes | | TRGV survey |
| `trig_activate` / `trig_deactivate` | 3 / 3 | 1 / 1 | `trigger_id:int` | laser trigger on/off | lasers (TRIG) | | trigger survey |
| `trig_show` / `trig_hide` | 0 | 11 / 25 | `trigger_id:int` | laser trigger visible/hidden | lasers | | trigger survey |
| `trig_speed` | 0 | 23 | `trigger_id:int volume:float` | laser sweep speed | lasers | | trigger survey |
| `turret_deactivate` | 0 | 4 | `turret_id:int` | turret off (also `turret_activate`, `turret_reset`, unused by these levels) | turrets | | level-objects.md §7.2 |
| `env_show` | 30 | 6 (7) | `gq_ref:int on_off:{0\|1}` | show/hide environment geometry by group id | scenery | | environment.md (gunk ids) |
| `env_anim` | 3 | 16 | `obj_id:int [obj_id:int]` | start scenery-object animation(s) for an id range | scenery | | object/OBAN survey |
| `env_setanim` | 16 | 0 | `obj_id:int object_name:string` | attach an OBAN to a scenery object | scenery | | object/OBAN survey |
| `env_broken` | 1 | 0 | `gq_ref [gq_endref]` → int | objects in a range whose glass is all broken | scenery/glass | | glass survey |
| `obj_create` | 4 | 1 | `obj_id:int [obj_id:int]` | create scenery objects of an id range | scenery | | object survey |
| `chr_animate` | 22 | 16 (17) | `chr anim_name [num_frames] [interp_frames]` | play an animation on a character (lock it N frames; −1 = its length) | chars/anim | | animations.md |
| `chr_animate_block` | 0 | 3 | same | after the current lock | chars/anim | yes | animations.md |
| `chr_envanim` | 3 | 10 (12) | `chr anim [norotation]` | drive a character by an OBAN | chars/anim | | cutscenes.md |
| `chr_wait_animtype` | 23 | 0 | `chr type…` (no spec) | wait for an animation type | chars/anim | **yes** | animations.md (type names) |
| `chr_wait_animation` | 3 | 0 | `chr anim…` | wait for one of the animations | chars/anim | **yes** | animations.md |
| `chr_wait_animstate` | 1 | 0 | `chr state…` | wait for a state (`run_slide`) | chars/anim | **yes** | animations.md |
| `playback` | 20 | 18 | `chr film [fromhere\|interp] [num_frames]` | play a recorded film on a character | films | | cutscenes.md |
| `playback_block` | 3 | 4 | same | and sleep for the film's length | films | **yes** | cutscenes.md |
| `ai2_dopath` | 42 | 7 | `chr path_name` | run a patrol path | AI | | path survey |
| `ai2_setjobstate` | 35 | 0 | `chr` | current state becomes the job | AI | | — |
| `ai2_makeignoreplayer` | 21 | 0 | `chr on_off` | AI ignores Konoko | AI | | — |
| `ai2_passive` / `ai2_allpassive` | 8 / 0 | 0 / 7 | `chr passive` / `passive` | AI stops thinking | AI | | — |
| `ai2_attack` | 3 | 4 | `chr target` | force an attack | AI | | — |
| `ai2_doalarm` | 6 | 2 | `chr [console_id]` | run to an alarm console | AI (5b) | | console survey |
| `ai2_tripalarm` | 0 | 3 | `alarm_id [chr]` | trip an alarm group | AI (5b) | | — |
| `ai2_setmovementmode` | 6 | 0 | `chr mode` | creep/walk/walk_noaim/run/run_noaim | AI | | — |
| `ai2_takecontrol` | 0 | 0 (2) | `on_off` | AI movement drives the player | AI | | — |
| `ai2_movetoflag` | 0 | 0 | `chr flag_id [setfacing]` | route to a flag (the player only under `ai2_takecontrol 1`) | AI (5b-2) | | ai.md §3.1 |
| `chr_delete` | 10 | 7 | `chr` | remove a character | chars | | — |
| `chr_teleport` | 5 | 0 | `chr flag_id:int` | move to a flag | chars | | flags (characters.md) |
| `chr_changeteam` | 7 | 0 | `chr team_name` | set team | chars | | — |
| `chr_invincible` | 6 | 0 | `chr [on_off]` | invulnerable | chars | | — |
| `chr_nocollision` | 6 | 0 | `chr on_off` | no collision | chars | | — |
| `chr_death_lock` | 2 | 0 | `chr [on_off]` | cannot die (health stops at 1) | chars | | — |
| `chr_lock_active` | 2 | 3 | `chr` | keep the character active (fully simulated) | chars | | — |
| `chr_set_health` / `chr_full_health` | 3 / 1 | 0 | `chr hit_points` / `chr` | set health | chars | | — |
| `chr_neutral` | 0 | 1 | `chr passive` | AI passive | chars | | — |
| `chr_create` | 0 | 1 | `script_id:int [start]` | create a character from its script id | chars | | characters.md |
| `chr_talk` | 0 | 1 | `chr sound pre post [priority]` | character speaks a line | sound | | sound survey |
| `chr_focus` | 0 | 0 (2) | `chr_index:int` | player controls another character | chars | | — |
| `chr_forceholster` | 4 | 1 | `chr holster [force_draw]` | holster/draw | weapons | | weapons.md |
| `chr_giveweapon` | 1 | 0 | `chr weapon_name` | give a weapon (ONWC name) | weapons | | weapons.md |
| `chr_inv_reset` | 2 | 0 | `chr` | clear inventory | inventory | | — |
| `chr_has_lsi` | 1 | 0 | `chr` → bool | carries the LSI | inventory | | — |
| `chr_has_empty_weapon` | 1 | 0 | `chr` → bool | holding an empty weapon | weapons | | — |
| `give_powerup` | 3 | 0 | `powerup_name [amount] [character]` | add ammo/cell/hypo/… to Konoko | inventory | | weapons.md |
| `weapon_spawn` / `powerup_spawn` | 2 / 4 | 0 | `type flag:int` | create a weapon/power-up at a flag | items | | weapons.md, flags |
| `input` | 21 | 20 | `on_off` | player input on/off | input | | — |
| `lock_keys` | 14 | 0 | `[key_name]` (no spec) | no argument: allow only escape/console/screenshot; with `keys_movement`, `keys_jump`, `keys_crouch`, `keys_attack`, `keys_pause`, `keys_action`, `keys_inventory`, `keys_walk`, `keys_hypo`, `keys_reload`, `keys_all`: **allow** that group too (it unlocks) | input | | throws-and-inputs.md |
| `begin_cutscene` / `end_cutscene` | 4 / 3 | 10 / 8 | `[flag…]` / — | cutscene state | cutscene | | cutscenes.md |
| `letterbox` | 6 | 2 | `start_stop` | bars only | cutscene | | cutscenes.md |
| `cinematic_start` | 14 | 20 | `bitmap w h start end velocity mirror` | portrait insert (not letterbox) | cutscene/UI | | cutscenes.md |
| `cinematic_stop` | 14 | 20 | `bitmap end velocity` | remove a portrait | cutscene/UI | | cutscenes.md |
| `cutscene_sync` | 9 | 0 | `mark\|on\|off` | frame-rate sync (no effect for us) | cutscene | | — |
| `fade_out` / `fade_in` | 18 / 11 | 3 / 1 | `[r g b] ticks` / `ticks` | screen fade | cutscene | | cutscenes.md |
| `splash_screen` | 7 | 0 | `texture` | modal splash (TXMB) | UI | modal | cutscenes.md |
| `objective_set` | 6 | 4 | `page:int [silent]` | current objective page; announced to the player unless `silent` or just after a restore | level flow | | objective text (OPge) |
| `target_set` | 23 | 15 | `flag_id:int min_distance:float` | compass target = flag (all new style) | level flow | | flags |
| `ui_show_element` / `ui_flash_element` | 4 / 4 | 0 | `left\|right\|… show` / `compass\|health… fill` | HUD parts on/off, flashing | UI | | — |
| `timer_start` / `timer_stop` | 1 / 2 | 0 | `seconds:float function` / — | countdown on the HUD, calls the function at 0 | level flow | | — |
| `save_game` / `restore_game` | 4 / 5 | 4 / 4 | `point [autosave]` / — | §8 | saves | | — |
| `win` / `lose` | 1 / 2 | 2 / 1 | — | end the level | level flow | | — |
| `sound_music_start` / `_stop` / `_volume` | 6 / 6 / 10 | 7 / 10 / 7 | `name [volume]` / `name` / `name volume [seconds]` | music by sound name, fades | sound | | sound survey |
| `sound_ambient_start` / `_stop` / `_volume` | 9 / 1 / 0 | 5 / 5 / 4 | same pattern | ambient loops | sound | | sound survey |
| `sound_impulse_play` | 2 | 0 | `name [volume]` | one-shot sound | sound | | sound survey |
| `gs_farclipplane_set` | 1 | 1 | `plane:float` | far clip distance (environment.md "Fog and draw distance") | graphics | | — |
| `gl_fog_start_changeto` | 0 | 1 | `start_val [frames]` | smooth fog change (environment.md "Fog and draw distance") | graphics | | — |

Level 1 uses **92** distinct commands in **1,429** calls; level 2 **70** in **791** (AE: 73 in 799, adding
`ai2_takecontrol`, `chr_focus`, `cm_orbit`). Script-function calls: level 1 54 (45 old style), level 2 29 [D].
Spelling variants in use: `playback`/`playback_block` (aliases of `chr_playback…`).

## 12. Command counts, all levels [D]

`name vanilla/AE (vanilla levels using it)`, sorted by vanilla count. 148 commands in vanilla (11,681 calls), 144 in
AE (11,013); the union is 151.

| | | | |
|---|---|---|---|
| `dprint` 1102/978 (14) | `particle` 1079/1037 (14) | `ai2_spawn` 1061/984 (14) | `trigvolume_enable` 458/423 (14) |
| `sound_dialog_play_block` 400/353 (14) | `sound_dialog_play` 395/336 (14) | `env_show` 377/362 (13) | `cm_interpolate` 371/329 (14) |
| `chr_delete` 337/284 (14) | `playback` 308/305 (14) | `ai2_dopath` 276/209 (14) | `chr_animate` 253/235 (14) |
| `door_unlock` 222/206 (13) | `target_set` 192/174 (13) | `trig_deactivate` 189/185 (6) | `input` 183/167 (13) |
| `ai2_setjobstate` 182/118 (11) | `cinematic_start` 162/179 (14) | `chr_envanim` 162/148 (14) | `env_setanim` 161/140 (9) |
| `cinematic_stop` 158/175 (14) | `door_lock` 151/131 (13) | `ai2_makeignoreplayer` 150/138 (7) | `cm_reset` 134/134 (14) |
| `cm_interpolate_block` 123/105 (14) | `sound_music_stop` 118/114 (14) | `sound_ambient_start` 115/105 (14) | `message` 102/102 (1) |
| `objective_set` 99/89 (14) | `sound_music_start` 98/100 (14) | `cm_anim` 97/88 (14) | `fade_out` 88/92 (14) |
| `console_reset` 84/78 (12) | `trig_activate` 81/81 (6) | `trig_hide` 80/80 (3) | `begin_cutscene` 79/73 (14) |
| `message_remove` 75/123 (1) | `env_anim` 72/66 (14) | `ai2_passive` 71/69 (11) | `cutscene_sync` 67/64 (10) |
| `end_cutscene` 64/59 (14) | `obj_create` 57/51 (14) | `text_console` 56/54 (12) | `fade_in` 54/58 (14) |
| `restore_game` 54/48 (14) | `save_game` 54/48 (14) | `sound_music_volume` 50/47 (10) | `cm_wait` 50/46 (14) |
| `trig_show` 49/49 (3) | `trig_speed` 49/49 (2) | `chr_nocollision` 45/43 (11) | `ai2_attack` 45/45 (10) |
| `obj_kill` 45/40 (11) | `console_deactivate` 44/39 (9) | `playback_block` 44/37 (11) | `trigvolume_count` 44/38 (10) |
| `chr_set_health` 41/55 (9) | `letterbox` 40/40 (11) | `chr_teleport` 31/33 (6) | `chr_create` 30/30 (9) |
| `cm_anim_block` 30/28 (8) | `ai2_allpassive` 29/49 (7) | `chr_invincible` 28/28 (8) | `trigvolume_reset` 28/27 (4) |
| `win` 25/25 (14) | `chr_wait_animtype` 24/23 (2) | `gs_farclipplane_set` 24/22 (14) | `ai2_takecontrol` 23/49 (6) |
| `door_open` 23/21 (8) | `ai2_setmovementmode` 22/20 (9) | `chr_lock_active` 21/21 (8) | `ai2_doalarm` 20/16 (9) |
| `ai2_tripalarm` 19/9 (4) | `console_activate` 19/19 (7) | `turret_deactivate` 18/16 (3) | `sound_ambient_stop` 18/17 (9) |
| `sound_ambient_volume` 18/15 (8) | `ai2_lookatme` 16/16 (4) | `ai2_forget` 16/0 (2) | `door_jam` 16/16 (5) |
| `chr_neutral` 15/14 (6) | `lose` 15/15 (14) | `sound_impulse_play` 14/12 (7) | `lock_keys` 14/14 (1) |
| `trig_reset` 13/13 (1) | `chr_unstoppable` 13/11 (7) | `timer_start` 12/17 (5) | `chr_envanim_block` 12/11 (5) |
| `ai2_kill` 12/11 (3) | `chr_boss_shield` 12/12 (3) | `powerup_spawn` 11/9 (3) | `ai2_setalert` 11/6 (2) |
| `chr_forceholster` 11/11 (7) | `ai2_movetoflag` 10/12 (5) | `chr_weapon_immune` 10/10 (1) | `env_shade` 9/8 (7) |
| `chr_animate_block` 9/9 (4) | `door_close` 9/8 (6) | `chr_has_lsi` 8/7 (5) | `door_unjam` 8/8 (4) |
| `ai2_followme` 8/8 (1) | `chr_giveweapon` 7/15 (2) | `obj_shade` 7/5 (5) | `cm_detach` 7/7 (7) |
| `chr_is_player` 7/7 (4) | `chr_changeteam` 7/11 (1) | `splash_screen` 7/7 (1) | `sound_dialog_play_interrupt` 6/6 (3) |
| `p3_removedangerous` 6/6 (1) | `trigvolume_corpse` 6/5 (3) | `gl_fog_start_changeto` 5/5 (2) | `ai2_lookatchar` 5/16 (3) |
| `cm_jello` 5/5 (4) | `give_powerup` 5/5 (2) | `chr_poison` 4/4 (3) | `ai2_neutralbehavior` 4/4 (2) |
| `chr_inv_reset` 4/4 (2) | `ai2_barabbas_retrievegun` 4/4 (1) | `did_kill_griffen` 4/4 (1) | `ai2_makeaware` 4/7 (2) |
| `ui_flash_element` 4/4 (1) | `ui_show_element` 4/4 (1) | `obj_force_draw` 3/3 (2) | `timer_stop` 3/8 (2) |
| `chr_wait_animation` 3/3 (1) | `chr_death_lock` 2/2 (1) | `weapon_spawn` 2/8 (1) | `chr_super` 2/2 (1) |
| `chr_shadow` 2/2 (1) | `killed_griffen` 2/2 (1) | `chr_peace` 2/2 (2) | `obj_show` 1/1 (1) |
| `chr_talk` 1/1 (1) | `chr_has_empty_weapon` 1/1 (1) | `particle_temp_stop` 1/0 (1) | `particle_temp_kill` 1/0 (1) |
| `chr_wait_health` 1/30 (1) | `trigvolume_kill` 1/1 (1) | `slowmo` 1/0 (1) | `ai2_makedeaf` 1/1 (1) |
| `cm_orbit` 1/4 (1) | `chr_full_health` 1/1 (1) | `particle_temp_start` 1/0 (1) | `chr_facetoflag` 1/0 (1) |
| `env_broken` 1/1 (1) | `chr_envanim_stop` 1/0 (1) | `ai2_makeblind` 1/1 (1) | `chr_wait_animstate` 1/1 (1) |
| `dmsg` 0/68 (0) | `chr_focus` 0/2 (0) | `ai2_idle` 0/2 (0) | |

Beyond levels 1–2 the frequent extras are laser triggers (`trig_*`, 6 levels), `obj_kill`, `chr_create`,
`chr_unstoppable`, `chr_boss_shield`, AI behaviour commands (`ai2_lookatme`, `ai2_forget`, `ai2_movetoflag`, …) and
turrets.

### 12.1 Status of the commands beyond levels 1–2 (demo D3)

Every command of §12 is registered; these were stubs until D3. **Assumed** = the docs record no original behaviour;
inferred from the name, the dump_docs signature and the level scripts' use [B].

| Command | Status | Behaviour |
|---|---|---|
| `ai2_kill`, `ai2_followme`, `ai2_lookatme`, `ai2_makeblind`, `ai2_makedeaf`, `ai2_makeaware`, `ai2_forget`, `ai2_idle` | done (partly assumed) | `ai.md` §3.2 |
| `ai2_neutralbehavior` | done (assumed for a name; data uses `none`) | `scripted-characters.md` §8.3 |
| `chr_unstoppable c [0/1]` | done (assumed) | hits and shots still hurt and kill, but no knockback, no hit reaction (flinch, stagger, stun, knockdown, blow-up), no broken attack or reload; it cannot be thrown (`Fighter.Unstoppable`). Cutscene actors (levels 3, 10, 12, 13, 14, 18), the roof's super ninjas |
| `chr_weapon_immune c` | done (assumed) | no effect at all from particles fired from a weapon (a particle with a shooter: `ShotDamage.FromWeapon`); melee, environment particles and scripts still hurt. Level 10's vat bots |
| `chr_poison c damage interval [initial]` | done (assumed) | the data calls it from fire and gas volumes' inside functions, every tick she is inside: on consecutive ticks the first damage comes after `initial` ticks, then every `interval`; a tick without the call ends it; damage without reaction (`Fighter.Poison`). Levels 4, 6, 8 |
| `chr_facetoflag c flag` | done | takes the flag's facing (level 12 teleports to the flag first) |
| `p3_removedangerous` | done | every particle fired from a weapon goes at once, without its die events (level 18, "kill all weapon particles") |
| `killed_griffen 0/1`, `did_kill_griffen()` | done | level 18's two outros set the Griffin choice (`grifdies` 1, `t35` 0); level 19's restore and intro read it to pick Mutant Muro (1) or Griffin's squad (0). A story flag kept with the continues (`ICheckpointStore.StoryFlag`; a save slot's file `"flags"`), written when set; never set: 0 (Griffin) |
| `chr_neutral` | done (5a) | as `ai2_passive` |
| `powerup_spawn`, `weapon_spawn` | done (5a) | an item at a flag |
| `chr_boss_shield c [0/1]`, `chr_super c [amount]` | done (hud.md §8) | R-BossShield, R-Daodan |
| `turret_activate`, `turret_deactivate`, `turret_reset` | done (level-objects.md §7.2) | turrets |
| `ai2_barabbas_retrievegun` | done (ai.md §4.6) | level 8's jet return |
| `chr_shadow c [0/1]` | done (characters.md "Shadow") | the blob; not in the state hash |
| `chr_peace 0` | stub | levels 6 and 19 in cutscenes; meaning unknown |
| `env_shade a b r g b`, `obj_shade a b r g b` | done (D6) | flat shades on quad groups / created objects, at once (level-objects.md R-Shade) |
| `obj_force_draw`, `cm_jello`, `slowmo`, `particle_temp_start/stop/kill` | stub | visual or debug only |

## 13. Rules for implementation

- **R-BslFolder.** Folder = `IGMD/<ONLV name>` matched case-insensitively; load every `*.bsl` (case-insensitive
  extension), sorted ordinal-ignore-case. A file that fails to parse is reported and **skipped alone** (the original
  also dropped the files after it; no data file fails). Wipe and reload on every level load and restart.
- **R-BslLex.** Exactly §2: newline flag on the previous token; `#` comments do **not** set it; numbers as described
  (`f60` = 60, `5-6` = 5, `.15`); strings without escapes; an unterminated string is a warning ending at the line
  end; other characters are errors that fail the file. Keep file and line on every token.
- **R-BslParse.** Grammar §3.1 with the END rule. Classify `NAME (` as a new-style call. Classify `NAME` followed by
  a line end, a name or a constant as an **old-style call** at parse time (so every file parses without knowing the
  command list); arguments are single tokens up to the line end, names becoming string constants. Resolve at run
  time (R-BslLoneName).
- **R-BslLoneName.** An old-style call with no arguments whose name is neither a script function nor a command
  evaluates the name as a variable (no effect); log it once per name at debug level, not as an error and not as an
  unknown command (the six level-1/2 lines were silent no-ops in the original). With arguments it is a run-time error
  for that statement (the original failed to parse it; never in the data).
- **R-BslNames.** Case-sensitive. Expression names: local → parameter → global → engine variable → else the
  spelling as a string. A script function or command name used as a value is an error.
- **R-BslTypes.** Types and conversions of §3.4; command and script-function argument rules of §4. Arithmetic: if
  either side is float the result is float (we do not reproduce the left-type bit reuse); comparisons numeric;
  `and`/`or`/`!` and `else` supported; string `eq`/`ne` compare text (the original compared pointers; never used).
- **R-BslPrecedence.** Ordinary precedence climbing with §3.5's levels, left-associative; the original's
  single-pop quirk is not reproduced (no data expression has more than two operators).
- **R-BslBranches.** Untaken branches never execute anything; `return` only returns when reached. We do not
  reproduce the assignment leak of §5.5 or the out-of-scope return. Open question 1 asks whether level 1's
  `need_ammo` needs the leak.
- **R-BslTask.** A task holds a call stack of frames (statement position, locals). Starting a task runs it
  synchronously until it ends or blocks. Kept tasks sit in a slot list: a new task takes the lowest free slot and the
  scheduler visits slots in ascending order once per tick in the script phase (§5.2). No 32-task limit: warn once
  if more than 32 are alive. Call depth: error past 16 frames (the original's limit is 6; the data needs 5).
- **R-BslSleep.** `sleep N` (N ≥ 1) resumes in the scheduler phase of tick `T + N`; N ≤ 0 resumes in the next
  scheduler phase. Tasks started at level load count from T = 0.
- **R-BslStall.** A blocking command returns `Stall`; the task stays on that statement and re-invokes the same
  command with the same (already evaluated) arguments every scheduler phase until it returns `Done`, then continues
  in the same tick. `playback_block` returns `Delay(film length)`. The §7 table is the list of stalling commands; the
  "start when free" commands check their resource **before** acting.
- **R-BslFork.** `fork` evaluates arguments in the parent, starts the child synchronously (R-BslTask), then the
  parent continues. Forking a missing function is a run-time error.
- **R-BslEvents.** The engine calls script functions only through one entry point "run function F with argument
  (character name or `none`)", creating a task (R-BslTask). Call sites and phases as in §6: trigger volumes, deaths,
  hurts, defeats and object event lists are queued during their update pass and run in queue order at its end;
  spawn scripts run at spawn (one tick late at game time 0); AI one-shot scripts in the AI phase; timer in the timer
  phase; `main` once after loading.
- **R-BslErrors.** Run-time errors log file, function and line and end that task only; other tasks still run this
  tick. Exception, as the original (§5.6): an **assignment** error — to an undeclared name or the name of a function
  or command (`ai2_allpassive = 1`), to a read-only engine variable, or of a value that does not convert to the
  variable's type — only logs: nothing is assigned and the task goes on with the next statement (demo D3, B2). Other
  type errors (a condition, an operator) still end the task: §5.6 does not say which statement they skip. Unknown commands (none in the data) warn once per name and return the type default.
- **R-BslModal.** `text_console` and `splash_screen` freeze the world (no ticks) until dismissed; in headless checks
  and cutscene skip they are dismissed automatically.
- **R-BslSave.** `save_point` engine variable set before `main`; `save_game` stores the §8.1 continue (level, point,
  position, facing, HP incl. pending hypo, inventory, three weapon slots with magazines); `restore_game` applies it;
  level 1 point 1 is a built-in "ignore" continue. Up to 10 points per level.
- **R-BslDebug.** `dprint` → debug overlay/log (one line); `dmsg` → on-screen text for 600 ticks; `--script-trace`
  logs task start/stop and every command call with evaluated arguments.

## 14. Test oracles

- Parse every file of both sets: 59 vanilla + 58 AE files, no load error, 1 warning (unterminated string,
  `AE/IGMD/roof/spasm.bsl` line 221). Totals (our lexer, EOF not counted): vanilla 57,693 tokens, 1,495 functions,
  146 globals; per level as in §1. Level 1: 7 files, tokens 33 / 2,207 / 2,655 / 1,991 / 1,143 / 176 / 88 (main,
  level_scripts, training_scripts, train2, cutscene, particles, anim_scripts), 175 functions, 34 globals.
- Level 1 statement counts: 302 `sleep`, 12 `fork`, 182 `if`, 0 `else`, 4 local `var`, 102 assignments,
  1,429 command calls (92 names), 54 script-function calls. Level 2: 111 `sleep`, 1 `fork`, 20 `if`, 791 command
  calls (70 names).
- Lexer: `sleep f60` → sleep 60; `5-6` → one int token 5; `.15` → float; `x -1` → name, int −1;
  `dmsg "a" # c⏎b = 1` → one statement error (the comment keeps the line open).
- Old-style vs value: with `var int rating = 3`, `dprint rating` prints `rating`; `dprint(rating)` is an argument
  mismatch (int for a string) and is not executed; `trigvolume_enable(intro_enemies_tv, 0)` passes the string
  `intro_enemies_tv`.
- Arguments: `fade_in` → ticks 0; `cm_interpolate X` → frames 0; `ai2_tripalarm konoko 1` → not executed;
  `level_start` declared `(string ai_name)` called bare → `ai_name = ""`.
- Scheduling: a task doing `sleep 1` in tick 5 resumes in tick 6's script phase; `fork f` where `f` prints then
  sleeps: the print precedes the parent's next statement; two `sound_dialog_play_block` lines of lengths 100 and 50
  ticks issued in tick 0: the first starts at once, the second when the first ends (tick 100), and the task continues
  right then (not at 150); `playback_block`
  of a 240-tick film resumes at tick +240; `cm_interpolate A 0` then `cm_interpolate_block B 300` → B starts the
  next tick (cutscenes.md).
- Lone names in level 1 (`sound_dialog_play_pause` ×3, `sleep7`, `rating`) produce no error and no delay.
- Save points: level 1 started with save point 5 spawns `WH_Thug_A`, `WH_Striker_B`, `WH_Striker_C`, `WH_Striker_D`,
  locks door 48, calls `restore_game`, shows `warehouse_splash_screen`, then `train_timer` after 7 ticks; level 2
  with save point 0 runs `intro`; with 1, `intro` does not run and `func_start` sleeps 30 ticks before
  `set_objective_1`.

## 15. Open questions

1. Reproduce the §5.5 assignment leak? It only changes when level 1's firing-range "reload" prompt reappears
   (`already_reloaded`); recommend no, confirm by playing the firing range. Answered (milestone 5a): not reproduced
   (the ruling "Original-engine bugs not copied"); the level 1 playthrough empties the pistol at the targets, picks up
   the clip the script spawns, reloads and finishes the range with 0 script errors.
2. AE runs on the Daodan DLL, which may patch BSL behaviour (it adds commands; none is used by levels 1–2); not
   checked.
3. Exact trigger-volume filter and "inside" repeat semantics, console/door event-list layouts: owned by the TRGV,
   console and door surveys.
4. Whether `chr_wait_animtype` on a character that is not "active" (far away, not simulated) ever matters in levels
   1–2 — the original returns at once; our characters are always simulated.

## Spec amendments (proposed)

1. **§2 counts** (comments excluded): `sleep` 302 (a statement, not a command), `sound_dialog_play_block` 107,
   `message`/`message_remove` 102/75, `trigvolume_enable` 82, `ai2_spawn` 79, `particle` 161, `ai2_dopath` 42,
   `ai2_setjobstate` 35, `cm_interpolate` 32 + 10 blocking, `env_show` 30, `door_unlock`/`lock` 28/14,
   `chr_animate` 22, `chr_wait_animtype` 23, `cinematic_start`/`stop` 14/14, `fade_in`/`out` 11/18, `lock_keys` 14,
   `fork` 12, `playback` 20, `cm_anim` 9, `cutscene_sync` 9. **There are no `dum_*` commands**: `dum_train_*`,
   `dum_hit_flash` are character names; the dummies are ordinary characters driven by `ai2_*`/`chr_*` commands, so
   §3.3's "scripted `dum_*` behaviour" is just those commands plus `chr_death_lock`.
2. **§3.1/§3.4/§3.5 "blocking"**: `*_block` commands (dialogue, camera, `chr_animate_block`, …) wait for the
   *previous* use of their resource to finish, then start and return — they do not wait for their own action.
   `sound_dialog_play_block` does **not** "wait for the line"; the line after it does. Only `playback_block` (film
   length), the `chr_wait_*`/`cm_wait` waits and the modal screens hold the task. Non-blocking
   `sound_dialog_play` drops its line while another plays.
3. **§3.1 language**: add old-style calls with the newline rule, `#` comments that do not end a line, bare names as
   string values, `f`-prefixed numbers, optional `;`, optional return type/parameter list; `else`, `return`,
   `and`/`or`/`!`, string literals, `schedule` are unused by vanilla but cheap (AE mods use string literals);
   `iterate` parse-only (it can never run).
4. **§3.1 scheduling**: replace "tasks are stepped in a fixed order once per world tick" by R-BslTask/R-BslEvents:
   a new task (fork, event, main) runs synchronously until it blocks; kept tasks resume in slot order in a script
   phase after the AI update and before doors/characters; trigger-volume/death/console calls run at the end of the
   character/object pass that raised them.
5. **§3.1 error policy / §1 Done-when 2**: no command used anywhere is unknown to the engine. What looks unknown in
   levels 1–2 are six lone names (`sound_dialog_play_pause` ×3, `sleep7`, `rating`,
   `dprint_disable_obj_trig_1_active`) which the original silently ignored — treat them as no-ops (R-BslLoneName),
   so the allow-list holds only commands we choose not to implement. Parser success on AE needs the lenient
   unterminated-string rule (one AE mod file).
6. **§3.6 checkpoints**: a continue stores position and facing, HP (+ pending hypo), all inventory counts, keys,
   LSI and the three weapon slots with magazines, not only health/weapon/ammo; `save_point` is an engine variable read
   by `main`; level 1 save point 1 ("Syndicate Warehouse", skip training) exists from the start and restores nothing.
   Level 2's `save_game 3` is not an autosave (no message).
7. **§3.6 level flow**: add the countdown timer (`timer_start 180 OutroLose`, level 1's end sequence: HUD countdown,
   tick sound, function call at 0), `lock_keys` (argument = keys to allow), `text_console` (modal pages) and
   `splash_screen` (modal) to the level-1 must-haves; the modal screens must auto-dismiss in headless checks and skip.
8. **§3.4**: `cinematic_start`/`stop` are portrait inserts; the letterbox/input lock come from `begin_cutscene`/
   `letterbox`/`input` (see `cutscenes.md`).
9. **§3.2 / IGMD lookup**: level 18's ONLV says `tctf_II`, the folder is `tctf_ii` — match case-insensitively. The
   AE set's `roof` and `neuro` scripts are plus-mods, not vanilla; "every other level loads and runs" should accept
   their script errors as data errors, or the check should run the vanilla scripts for those two levels.
