# Mid-level saves: the file, the moments, the check

How a level in play is saved whole and brought back, and how we know it comes back exactly. Design:
`docs/superpowers/specs/2026-11-04-mid-level-saves-design.md`; plan: `docs/superpowers/plans/2026-11-04-mid-level-saves.md`.
This page is our own description; it quotes no script text.

Evidence: **[T]** a unit or real-data test; **[C]** `scripts/saves-check.sh` (Godot, headless, real collision, 60 ticks per
second, both data sets); **[M]** a menu run (`scripts/menu-check.sh`). Numbers in §6 were measured on a loaded machine and
say what a run cost there, not what a player's machine will.

## 1. What a snapshot is

A snapshot is the whole level world at a tick boundary: every fighter with its controller, attacks, weapon, inventory and
brain, the items, the particles, the script engine's tasks and their places in the code, every level system (doors,
consoles, trigger volumes, turrets, lasers, the camera director, text, sound state, the cutscene, the countdown), and what
links them. Level data is not in it: a restore builds a new world over the loaded level with the normal constructors and
then overwrites its state, so closures, classes and the script code come from the data as on any start.

Each owner of state has one method that lists its fields once, read by three visitors: a writer, a reader and a strict
hasher. Saving, loading and comparing therefore share one field list and cannot disagree. A test (the field guard) fails
on any field that is neither saved nor listed with a reason.

## 2. The file

| Part | Bytes |
|---|---|
| Magic | `ONISNAP` and a newline (8) |
| Format version | int32 (`Snapshot.FormatVersion`) |
| Game version | UTF-8 with .NET's 7-bit variable-length prefix (`BinaryWriter.Write(string)`; the build label) |
| Level, data set, tick | int32 each (AE or vanilla by number) |
| Sections | a count, then each: 4 ASCII characters, an int32 length, the bytes |
| Checksum | FNV-1a 64 over everything before it |

Sections, in reading order:

| Tag | Holds |
|---|---|
| `ROWS` | A fingerprint of the data (animation names, script sizes); what is needed to allocate the fighters, characters, items and particles, living and gone. Written last, placed first |
| `SCRP` | The script engine: tasks, frames, locals, cursors, globals, the schedule; the engine variables |
| `CORE` | The world's own fields, the piece switches, the input lock, the player's input |
| `COMB` | The fight: fighters, items, last tick's events, particles, melee tokens |
| `S000`… | One per level system, by its place in the world's list; each starts with its system's type name, so systems reordered between builds refuse by name |
| `LINK` | What can only be linked last: each fighter's driver (a console's hold, a film, a neutral's talk, an errand) |
| `HOST` | The host's own bytes (the camera); the simulation never reads them |

No compression. Writes are atomic (a temporary file, then a move); a file that does not read is shown as damaged and kept
on disk, with two exceptions: the next suspend save replaces a damaged `suspend.snap`, and a damaged rolling autosave is
deleted when it rolls off. A level's first autosave (`level-LL`) that is damaged is never replaced; one of another format
version is replaced by the level's next first autosave. Beside each snapshot a small carry record (`*.carry.json`: level, health, inventory, weapon, difficulty,
play time, versions, the slot's story flags) stays readable across game versions.

Folders, under a slot's `saves-ae/` or `saves-vanilla/`: `slot-N/auto-NNNN.snap` (the last three rolling autosaves),
`slot-N/level-LL.snap` (each level's first autosave, kept for Chapter Select), `slot-N/suspend.snap` (the quit save,
deleted when Continue restores it), each with its carry record.

### 2.1 Gone references (the ghost rule)

A saved reference may name a fighter, item, particle or character that has left the world: a particle's last victim, an
AI's last noise, last tick's events. The writer notes every reference; one to an object no longer in the world's lists is
saved as a ghost row holding only what code still reads through it (a fighter's id, team, health, position and facing; an
item's power-up and position; a particle's class, position and death tick). A ghost is never put back into a list of the
world. A dead task reads back as nothing.

### 2.2 Raising the format version

When what any owner writes changes (a field added, removed, retyped or moved), raise `Snapshot.FormatVersion`.
`StateFormatTests.Format_version_moves_with_the_field_list` hashes the saved field list with the version and fails with the
new value to paste when the list moves without it. `StateGoldenTests.Format_version_moves_with_the_bytes_of_a_capture` does the same for the bytes of a capture of one
synthetic fight (an order, an encoding or the systems' order changed without a bump). A file of another version does not load: the game restarts the level
she was on with its carry record's health and inventory, and says so (spec §6.1). Exception: a file from `Snapshot.OldestReadable` up restores when the newer
version only added fields that read as their defaults (`StateReader.Version`): format 7 added a body's rest (scripted-characters.md R-BodyRest), so a format 6
file restores with its bodies awake.

## 3. When it saves

A save moment is due at a level's first safe tick, where a script calls `save_game`, after a fight won, and on quitting
from the pause menu (the suspend save). A due save waits for the first tick at which saving is safe: no modal screen,
cutscene, fade or skip, her input on, her undriven and on a floor, no attack pending, no dialogue, no hostile AI alerted or
pursuing her, no turret aiming at her or firing, no hostile shot in flight, health at or above a quarter, no countdown.
Rolling autosaves are at least 60 seconds apart, except a script's, which always saves. The capture is taken on the main
thread between ticks; the write runs on a task.

A death fades for a second and restores this level's newest autosave, then older ones, then the level's first, then its
start. A restore she dies within a second of, or one whose level is lost within nine seconds, is taken as a bad moment:
that file is passed over for the session and the next is tried, so no file can trap her.

**A chosen Earlier autosave becomes her retry point** (the user's ruling, 2026-11-12; final review minor 6). The original had
no such menu; modern games make the chosen checkpoint the current one. Once the world has taken the chosen file, the rolling
autosaves newer than it (of any level: the timeline she chose to leave) are deleted, so a death, Restart and Continue all go
back to it, in this session and the next, and the autosaves after it roll on as usual. Each level's first (`level-LL`) stays.
Nothing is deleted before the restore has succeeded. Its level becomes the slot's `last` first (an autosave of an earlier
level, chosen from a later one, would otherwise leave Continue on the later level, whose rolling files are gone). The next
autosave takes the name one past the chosen file's, a deleted file's; a session's pass-over of that old file is dropped with
it. Known limits: the deletions are file by file, so a crash or a failed delete part-way leaves some of the newer files, and
a later death or Continue may go to one of them (the folder stays valid); damaged or refused files newer than the chosen one
are deleted too, though other damaged files are kept for reporting.

**Story flags follow the restored save** (review, 2026-11-13). Each autosave and the suspend save record the slot's story
flags as they were at that moment in the carry record (`storyFlags`; a level's first, `level-LL`, has them as at that level's
start). Every restore (a death, Restart, a chosen Earlier autosave, Continue, Chapter Select's first autosave, and spec §6.1's
start with another version's carry record) sets the slot's flags back to the save's and writes the slot, so a flag set in a
timeline she left (level 18's Griffin choice, read by level 19) is gone. A carry record from before this, or one that does
not read, recorded none: the flags stay, with a log line. A level started from its beginning with no file (no autosave of it
yet) keeps the slot's flags. **One the game refuses never restarts the level** (final review minor 5):
refused before she left the world she was in (the file no longer reads, or its level is not in the data set), she is back in
the pause menu where she was, with a message; refused by the world (which was then left), the death order of the level she was
in takes over (her newest autosave, then older ones, then the level's first, the start only if none loads) and a message says
so once she stands in the level: that she is back at an autosave, or, if every one failed too, that the level starts again. A file of another format version chosen there is still spec §6.1's, as its row says.

### 3.1 The original save points are gone (spec §7)

Since the user's sign-off (the gate, 2026-11-07) the autosaves are the only saves a player has:

- `save_game K` stays a command, since level data calls it, but means "autosave here": it marks a save due and counts
  `LevelFlow.SavesMade` (saved in the snapshot; a menu run's `play FILE until saved N` waits for it). In play it stores no
  continue and `save_point` reads 0, so a level's `main` always takes its start branch. The death screen, the Load list,
  "Retry from last save point", the continues in the slot file, the 5a continue file and its migration are gone.
- The Griffin choice (`killed_griffen` in level 18, `did_kill_griffen` in level 19) is a story flag of the slot
  (`IStoryFlags`, `LevelWorldOptions.StoryFlags`), written at once when it changes.
- The slot file is version 2: `{"version":2,"difficulty":…,"created":…,"written":…,"playSeconds":…,"costumeSeed":S,"last":L,"reached":[…],
  "flags":{…}}`. `costumeSeed` (2026-11-12, optional, written only when not 0) is the game's seed of the random costumes,
  drawn at New Game (ai.md §1.3); a file without it has the fixed seed 0. A snapshot needs no seed of its own: it holds the
  draws' stream, so a restore keeps the game's costumes and the draws to come; the slot's seed serves a level's start. `last` is the level Continue goes back to; an autosave, the suspend save, a won level and a new game set
  it. A version 1 file (milestone 6) still reads: its levels, last level and flags stay, its save points and continues are
  dropped, and the next write makes it version 2.
- **Kept, for development only:** `--from-save=K`, `--drive`, `--fights` and `--saves` set
  `LevelWorldOptions.ScriptSavePoints`, under which `save_game` stores a continue in memory and sets `save_point` as the
  original did, and `restore_game` applies it (`ObjectiveDriver.SaveContinue` makes one where none is stored). That is how
  `levels-check`, `fights-check` and `saves-check` reach a level's late parts. A developer run (`--level`) keeps the death
  screen, since no autosave system runs there.

### 3.2 What the player sees

Each rolling autosave shows "Checkpoint saved" with a small animated ring in the top-right corner for 3 s; the suspend
save shows nothing. The pause menu's "Restart from last autosave" and each Earlier autosave row say how long ago, in
play time on her timeline (a restored save reads "just now"), that save was taken. The message waits until the file is
on disk; a failed write shows none. Layout and timing: `docs/formats/hud.md` §9.

## 4. What the check checks (`scripts/saves-check.sh`)

Real collision means one physics space per game, so the check cannot step two worlds side by side. Instead, for every
level of both data sets and each of its save points, the harness's player (the fight sweep, `--saves=K`) plays and the
check rides along:

1. **A save moment** is chosen at seeded ticks (600 to 2,400 apart), and at once whenever a row of the coverage table is
   live with fewer than two saves behind it. Not during a skip's run.
2. **A window** of `SAVES_WINDOW` ticks (default 900) then runs on with its input taped: each tick's input, the host
   camera's follow pose the tick found, the physics frame it ran in, and every change the harness made to the world
   directly (moving her, a shot, a console line, a skip, arming her, her invincibility). The hash of the world is kept
   after every frame.
3. **The snapshot is restored in place**, as a death's restore is: a new world and a new collision world over the same
   built level, the pieces pushed, the settle ticks waited. Before it, every piece of the built level is made the opposite
   of what the world being left has, so the restore must push each one; after it, every piece must show and collide as the
   restored world says, and the camera must say back what it was given (its yaw, pitch, distance and aim blend exactly; its
   side offset no more than saved, since its arm is swept from where she stands and a wall may hold it shorter).
4. **The tape replays** frame by frame, the harness waiting. Each frame's hash must equal the run's, and at the end the
   bytes of both worlds must be equal; a difference prints the tick and the sections that parted.
5. **The run goes on** from the restored world: the harness takes it over (`Rebind`) as if nothing happened.

It also runs each level from its start with the plain drive and the fight sweep, once plainly and once with a capture and
an in-place restore every `SAVES_EVERY` ticks (default 3,600), and the final tick count and hash must be the same; each of
these runs must also exit 0 and log no error, exception or `saves bad` line. Each
restore's sound resync is counted at the real sound player: what was sounding starts once, on the restored tick, and none
of it starts again on the ticks after.

The coverage table counts, per data set, the save moments at which each state was live. A row that stays at zero fails the
check unless `scripts/saves/expected.txt` gives a reason.

| Row | Live when |
|---|---|
| throw | a fighter is being thrown |
| film | a film drives a character |
| console-use | someone uses a console |
| neutral-talk | a neutral is coming to talk or talking |
| alarm-run | an AI runs to an alarm |
| gun-run | an AI runs for a gun |
| boss-move | a boss's special move is under way |
| door-moving | a door opens or closes |
| stalled-task | a script task waits in a command |
| modal | a script's modal screen is up |
| cutscene | a cutscene runs |
| countdown | a countdown runs |
| particle-with-shooter | a shot whose shooter is a fighter is in flight |
| removed-fighter | the save wrote a ghost row of a fighter that has left the world |
| player-talk | her conversation with a neutral is running (ours) |
| console-hold | a console's hold drives her (ours) |
| turret-aiming | an active turret aims at someone (ours) |
| laser-on | an active laser shows its beam (ours) |
| ai-fighting | an AI is in combat with her (ours) |

### 4.1 What the check found

- **The host's camera is an input.** The follow camera's pose is reported into the world every rendered frame and is
  saved; it is now taped with the input.
- **A look changed the world.** The crosshair's ray, asked every frame, posed the bone spheres of the fighters it passed,
  and the snapshot holds them. The host now asks without posing.
- **A capture swapped an object.** Writing a nullable record handed back an equal copy, so every capture looked to the
  host like a new save point. Writing now hands back the object itself.
- **The boss-move row counted every AI.** A boss's last move name never went back to idle; the row now asks whether a
  move is under way.
- **Godot's physics remembers.** Where a ray meets two faces at one distance, or a move's contact recovery adds up its
  contacts, the answer depends on the order the physics space's broad phase holds the shapes in, and that order is the
  history of every move and switch since the space was made. A restored world, new to the space, then parted from the
  run at such an answer (AE level 9: one fighter's step 0.004 units off, then everything after; vanilla level 8: a shot
  reporting the other of two pieces it hit at the same point). A restore now puts the level's bodies and the query body
  into a new space of their own, and the check's run does the same at its save, so both answer alike. A plain run never
  does this: the levels and fight runs are unchanged. A death's restore gets its own space too, so after one the world
  can resolve such a tie otherwise than the uninterrupted game would have; nothing a player can see.
- **The query capsule remembered the one before.** Godot keeps a capsule's height at least twice its radius by moving
  the other value, so a shape shorter than its width came out differently by what was asked before. Making room first
  gives the same capsule every time.
- **A quit soon after a level start crashed.** Two runs of the first whole check quit right after the next level began
  and crashed on the way out (exit 139), Godot reporting leaked references to images. Every texture upload now lets go of
  its image at once, and quitting stops the level load's background work and waits for it. Made to happen at will it was
  not: 179 quits at such moments before the fix and 96 after all exited cleanly. Over whole checks it was 2 crashes in 126
  runs that went on to a next level before the fix, 0 in 128 after.
- **A warning named an exception.** A file the world refuses is warned about with its stack, and the stack's method took
  the exception: every check fails a log line naming an exception type. The warning's method now takes the message.

## 5. The menu runs

The game's own handling of saves on disk is driven by menu runs (`scripts/menu-runs/`), each on both data sets, with a
throw-away save root. The steps `damage autosave K HOW`, `damage level L HOW`, `damage suspend HOW` and `damage slot N`
spoil a file as a disk or another version would (garbage, a section a byte short in a good container, another format
version, another level with its carry record lost, a carry record that does not read); `expect autosave K
good|damaged|older`, `expect restored K|level`, `expect loads N`, `expect saves N M`, `expect enabled|disabled ITEM`,
`expect health N`, `expect hypos N` and `expect flag NAME N` check what the game did.

## 6. Measured

Taken by `scripts/saves-check.sh` on 2026-11-06, headless, 4 runs at once, on a machine shared with other work (load
average 6 to 17). The capture is the simulation's capture on the main thread; the restore is the in-place restore's work on
the main thread (the new world, the snapshot read into it, the scene rebuilt over the loaded level), with no GPU in it; the
size is the snapshot's sections. Per level, over every run of it (start, later save points, scenes): the median of the first
run, the largest capture, the largest after each run's first (the first pays for warming up), the largest snapshot, the
median and largest restore.

| Level | Capture median, ms | Capture max | Max after the first | KB max | Restore median, ms | Restore max |
|---|---|---|---|---|---|---|
| vanilla 1 | 2.7 | 190.9 | 14.6 | 355 | 38 | 54 |
| vanilla 2 | 2.8 | 64.3 | 21.5 | 234 | 25 | 40 |
| vanilla 3 | 3.4 | 61.5 | 13.5 | 346 | 37 | 54 |
| vanilla 4 | 4.7 | 66.9 | 12.7 | 510 | 40 | 49 |
| vanilla 6 | 4.4 | 59.6 | 18.9 | 476 | 53 | 71 |
| vanilla 8 | 6.1 | 69.4 | 15.8 | 529 | 66 | 79 |
| vanilla 9 | 3.7 | 73.7 | 13.9 | 433 | 48 | 74 |
| vanilla 10 | 4.3 | 88.6 | 11.4 | 403 | 42 | 55 |
| vanilla 11 | 3.5 | 60.1 | 13.3 | 393 | 47 | 62 |
| vanilla 12 | 5.1 | 63.0 | 22.3 | 500 | 35 | 40 |
| vanilla 13 | 2.2 | 60.7 | 12.8 | 182 | 16 | 24 |
| vanilla 14 | 2.7 | 61.7 | 18.6 | 561 | 33 | 45 |
| vanilla 18 | 3.1 | 60.7 | 23.2 | 864 | 54 | 74 |
| vanilla 19 | 4.4 | 83.7 | 15.8 | 701 | 78 | 96 |
| AE 1 | 3.6 | 68.9 | 14.0 | 355 | 41 | 56 |
| AE 2 | 3.1 | 63.2 | 21.0 | 237 | 25 | 42 |
| AE 3 | 3.5 | 61.9 | 13.7 | 346 | 38 | 57 |
| AE 4 | 4.0 | 62.3 | 12.8 | 510 | 37 | 58 |
| AE 6 | 3.4 | 98.1 | 18.7 | 476 | 50 | 69 |
| AE 8 | 5.6 | 72.8 | 15.9 | 545 | 64 | 76 |
| AE 9 | 3.9 | 74.3 | 15.0 | 433 | 47 | 73 |
| AE 10 | 4.5 | 62.4 | 11.6 | 403 | 43 | 53 |
| AE 11 | 3.7 | 62.8 | 11.5 | 393 | 45 | 61 |
| AE 12 | 4.7 | 62.3 | 11.4 | 1137 | 31 | 38 |
| AE 13 | 2.4 | 58.1 | 13.0 | 177 | 15 | 24 |
| AE 14 | 3.4 | 68.4 | 16.2 | 455 | 32 | 41 |
| AE 18 | 4.4 | 64.9 | 28.5 | 449 | 58 | 69 |
| AE 19 | 4.9 | 82.1 | 16.9 | 689 | 75 | 98 |

The table is from before the capture was warmed. Since Task 12's fix round a level's start makes two throw-away captures:
one of the world just built, behind the loading screen, and one of the begun world on its first frame (which builds the
level anyway). The writers keep one buffer between captures. On AE level 8 the largest capture in play went from 72.8 ms
(the first) and 15.9 ms (the others) to 17.3 ms (the largest of the run, headless on a loaded machine); on level 18 the others still reach 22 to 24 ms.

What these say: a capture usually costs 2 to 6 ms, but the first of a run costs 58 to 191 ms and later ones reach 11 to
29 ms, above a 60 Hz frame (16.6 ms) on 9 of the 28 levels of both sets. Whether that drops a frame on the player's machine is spec §8.8's
question, which needs a window and an idle machine: unverified here. Restores within a level cost tens of milliseconds of
CPU, far under the 3-second target; the GPU's share is not in them.

The check: 144 runs, 1,552 windows, 1,372,761 replayed ticks, every one equal by hash after each frame and by bytes at the
end of each window; 56 end-to-end pairs equal; 1,793 restores' sound resyncs, none heard twice. 82 minutes for the whole
check with 4 runs at once.

## 7. Not proved here

- **Nothing was seen or heard.** The check is headless: no frame was drawn, so neither the frame cost (§8.8) nor the GPU's
  share of a restore is measured, and sound starts are counted, not listened to.
- **The harness is not a player.** It teleports her, kills by a shot, accepts every talk and skips every cutscene. States
  it never brings about are not covered by the table; the rows say only what was live at save moments.
- **A death's restore is not compared with the game that would have gone on.** The check compares a restore with a run that
  took a fresh physics space at its save; a game that dies takes none, so after a restore it may resolve a physics tie
  otherwise than the uninterrupted game would have.
- **A save with a modal up** is checked for its state (the `modal` row), with the screens dismissed as an unattended run
  does; holding the screen open and closing it by a key is not run.
