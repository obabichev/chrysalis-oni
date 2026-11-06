# Mid-Level Saves Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

> **Status: plan, with the pre-flight scan's rulings applied. `main` is `1ab1438`, and the branch starts there.** As this text now has them, the code of Tasks 1–4 and the slice, `CarryRecord`, `SnapshotFiles`, `ChapterList`, `AutosaveRules`, `RestoreChoice`, the two new menu steps and their tests were compiled and run against `1ab1438` in a throw-away copy (2,307 tests passed; the only 4 failures were tests that read files the copy left out), and so was the slice's real-data test on both data sets. The bodies Task 11 gives as comments passed by being empty there. The worked examples of Tasks 5–8 were compiled at `ed09dba`; of their new code, the generator's and texture clock's lines, `PathFollower.Item`, `Firing`, `GameSounds`' cue methods and `Resync`, and Task 9's errand code were compiled at `1ab1438`. `scripts/saves-check.sh` passed `bash -n` and ran with a stand-in for Godot. The rest of Tasks 9–13 was checked against the code by reading, not by building. Nothing in the repository was changed but this plan. An implementer who has to change an interface or a ruling edits this plan in place and records it under the ruling as "Amended in Task N" or "Measured in Task N".

**Goal:** Full snapshots of a level, saved at script save points, after fights won, at each level's start and on quit, restored exactly, with dying bringing her back after a short fade; the original save points are removed once the user has played it and said it works.

**Architecture:** Every owner of state gets one `VisitState(IStateVisitor v)` that lists its fields once; a writer, a reader and a strict hasher walk the same list, so saving, loading and comparing cannot disagree. A restore builds a new `LevelWorld` with the normal constructors (closures and static data come back as usual), allocates every fighter, item, particle and character from the snapshot's rows, overwrites their state, and links what only exists afterwards. A field guard reads the compiled `VisitState` methods and fails on any field that is neither saved nor listed with a reason; a deep compare, byte equality, twin runs and a Godot headless check prove the result.

**Tech Stack:** C# 12 / .NET 8 (net8.0), xUnit 2.9, Godot 4.7.2 .NET (`godot-mono`), bash 3.2+ (macOS `/bin/bash`), macOS dev machine.

**Spec:** `docs/superpowers/specs/2026-11-04-mid-level-saves-design.md` (user-approved, binding). The audit behind it is `save-audit.md` in the session scratchpad; this plan repeats whatever it needs from there.

## Spec issues for the controller

None of these changes the design. Each is what the plan does where the spec's wording cannot be built as written, or where it is silent. Items 1–5 are decided here because later code depends on them; say if you want otherwise.

1. **`v.Int(ref _ticks)` (§4.1) cannot compile for properties.** 379 of the 969 fields of state owners are settable auto-properties (`Fighter.Health`, `Particle.Position`…), and C# has no `ref` to a property. Turning them into fields would churn every owner, including the in-flight files. **The plan's API returns the value:** `Health = v.Int(Health);`, for fields and properties alike. The guard fails `v.Int(Health);` without the assignment, which is the one new way to get it wrong.
2. **The method name `State` (§4.1) collides** with a member named `State` on five owners: `CharacterController`, `AiBrain`, `ScriptedBrain`, `NavMover`, `ScriptTask`. **The plan names it `VisitState`.**
3. **`IStateVisitor` cannot be one interface.** `OniNextgen.Scripting` references nothing of ours, so `ScriptEngine` cannot see `Fighter`. **The plan splits it:** `IScriptStateVisitor` (values) in Scripting, `IStateVisitor : IScriptStateVisitor` (adds references) in Simulation.
4. **"Eight construction sites" (§3, §11) is twelve, and the methods are five, not three.** On `main`: `ParticleWorld`, `CharacterController`, `SparringBrain`, `MeleeBrain`, `AiBrain`, `ScriptedBrain` ×3, `GunBrain` ×2, `Turrets`, `GameSounds` (`_shoutRolls`, written `new(ShoutSeed)`). `ImpactStorm`'s `new(4242)` is a stress tool in the host and stays. Only the `new` sites change: fields stay typed `Random`, so no signature or test moves. The sequence test covers `Next()`, `Next(max)`, `Next(min,max)`, `NextDouble`, `NextSingle`.
5. **"`Fighter.Driver` is the one closure needing a rewire" (§4.2) is short by a few.** Also wired at run time: each `PathFollower`'s `Unstuck`, `PathSkipped`, `WallRun` (job, errand and lead followers, the player's errand), each `NavMover.WallRun`, and `Fighter.Spared` on the player. Task 9 relinks all of them, and an unknown driver refuses to save, so a sixth kind added later fails loudly.
6. **"`StateHash` stays as it is" (§4.1) needs one small exception.** `NavSystem.Hash`, `NeutralTalk.Hash` and `TextState.Hash` enumerate dictionaries in insertion order, which a restore cannot reproduce. Task 3 sorts those loops. What is hashed stays the same; a hash's value may change once, no test pins a value, and no behaviour depends on it.
7. **The size estimate is low, by more than half.** Reflection over a build of `main` finds **83 owners with 969 fields (27 more are delegates) and 34 immutable value records with 191 fields**, against "about 45 owners and about 600 kinds". The audit missed, among others, `HitTest._done`, `Fighter._spheres` and `CombatWorld._itemEvents`. Tasks 1–4 and the slice alone came to about 3,100 lines including tests, where the audit's table has 920. **Honest total: about 8,000 lines including tests** (spec: 3,500), still 13 tasks and a slice. Most of the growth is tests and the mechanical owners. The approach is not in doubt: the slice's twin runs passed at the first full try.
8. **Removing `checkpoints` from the slots (§7) would lose the Griffin choice.** `killed_griffen` is written in level 18 and read in 19, and it lives in the checkpoint store's story flags. Task 13 moves story flags into the slot itself.
9. **A death with no autosave yet is not covered (§6).** It can happen before the first safe tick of a level. **Ruling:** the level restarts from its start, which is what the level's first autosave would nearly be. Task 11 tests it.
10. **The container needs a data fingerprint (§4.4 lists only the version).** A cursor and an animation number only mean something over identical scripts and data, and a tester's data folder can differ with the same game version. The `ROWS` section starts with a fingerprint of the animation names and script sizes; a mismatch takes the "older version" path of §6.1. The audit recommended this; it costs 4 bytes.
11. **Suspend saves can hold a line of dialogue (§5.3), and a voice cannot seek.** **Ruling:** she hears nothing until the line's end time; the subtitle stays and the world is exact. Autosaves never hold one (§5.1).
12. **Measured while planning, for §3 and §6.** On a flat floor after 300 ticks with every placement spawned, AE and vanilla: 421–843 live particles (the audit's guess was 500), capture 3–30 ms and 66–134 KB with only the slice's owners saved, `new LevelWorld` plus reading it back under 40 ms, `LevelData` load 0.5–0.7 s. So the simulation will not be what threatens the 3 s target; the unmeasured part is rebuilding the scene, which the slice measures. These numbers cover a third of the fields and no real collision: treat them as a floor. The first capture was the 30 ms one: Task 11 builds the animation table at level start.
13. **`save_point` in play (§7).** 6 `main`s and 9 other functions in the AE scripts read it, and those 9 are named `level_start`, `start` or `func_start`. So reading 0 in play looks safe, as §7 says; Task 13's `levels-check` run proves it for the harness, the user's play for the story.
14. **The script's own "autosave" message stays until the user judges it.** `save_game K autosave` still shows the data's `autosave` line and plays its sound, beside the new "saving" mark (§5). Removing it is one line. The user decides at the gate.
15. **The carry record has no "keys" or "weapons" (§4.4 lists both).** `Checkpoint.cs` says our characters carry no keys, and she holds one weapon, so `CarryRecord` has `Weapon` and `Magazine` and no list. The omission is right.
16. **Tasks 5–8 run in order, not in parallel (§11).** §11's "can run in parallel" is an allowance, so this breaks nothing there: each of these tasks needs another's state for its tests, so they run as Task 5, Task 6, Task 8, Task 7.

## Global Constraints

- Work happens on branch `mid-level-saves` in the worktree `~/dev/oni-nextgen-saves`, created from `main`. No task creates or switches branches. **Never touch `main` or another worktree; commit on the branch; the controller merges.**
- Shell setup for every task. **Run every snippet with `bash`**, not zsh:
  ```bash
  cd ~/dev/oni-nextgen-saves
  export PATH="$HOME/.dotnet:$PATH" DOTNET_ROOT="$HOME/.dotnet"
  export ONI_DATA_AE="$HOME/dev/oni-legal-data/Oni/AE/GameDataFolder" ONI_DATA_VANILLA="$HOME/dev/oni-legal-data/Oni/GameDataFolder"
  export ONI_REFERENCE="$HOME/dev/oni-legal-data/reference"
  SCRATCH="${SCRATCH:-$TMPDIR/saves}"; mkdir -p "$SCRATCH"
  T=tests/OniNextgen.Formats.Tests/OniNextgen.Formats.Tests.csproj
  unit() { env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test "$T" "$@"; }
  real() { dotnet test "$T" "$@"; }
  ```
  Godot hangs without `DOTNET_ROOT`.
- Commit messages end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`, as `git commit -m "<subject>" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"`. `git add` explicit paths only, never `-A` or `.`.
- Never commit Bungie data, OniSplit output, screenshots, script text, sound or subtitle text. The leaked original source is not available and is never searched for. Never run `strings`, a disassembler or any analysis tool on `Oni.exe` or the game's binaries.
- Layering: `OniNextgen.Formats` and `OniNextgen.Scripting` reference nothing of ours; `OniNextgen.Simulation` references both, never Godot; `game/` references all three. `game/` has `ImplicitUsings` off and explicit `using`s. `game/src/Saves/**` and `game/src/Menus/Model/**` stay free of Godot types: the tests compile them.
- `TreatWarningsAsErrors` is on outside `game/`. The simulation is deterministic at 60 Hz: no wall clock, no unseeded `Random`.
- **Behaviour must not change.** `SimRandom` draws what `Random` draws (spec §4.3); no `VisitState` is called during a normal tick; the fight sweep's budgets in `scripts/fights/expected.txt` and the levels in `scripts/levels/expected.txt` stay as they are. If they move, the port or a canonical dictionary is wrong: find out why, do not edit the budget.
- Every game run uses --headless. Never open a game window: if a step needs a window (a screenshot), skip it, say it is unverified, and give the exact command in your report.
- Automated runs never capture the mouse. Any non-batch game run passes `--settings="$SCRATCH/settings.cfg" --save-root="$SCRATCH/saves"`; the user's `~/Library/Application Support/Godot/app_userdata/oni-nextgen` stays untouched.
- Leave other agents' processes alone; kill only what you started. Run check scripts one at a time. **Windowed FPS and frame-cost numbers need a window, so workers never take them:** report them as unverified, with the command, instead of passing or failing them.
- After every task that touches `game/` or Simulation, rebuild the game: `dotnet build game/OniNextgen.Game.csproj` (0 errors), so the user only runs `godot-mono`.
- Code on `main` is referred to by symbol, never by line. State goes in partial-class files under `src/OniNextgen.Simulation/Saves/`; an owner's own file gets the word `partial` and nothing else, unless the task's text names another edit there.
- Where the original and the modern convention differ, the spec has already chosen; report anything new as an option with a recommendation rather than deciding it.

## Review Focus

Five input classes the spec implies but no rule of it states, most likely first. Each is pinned by a test in the owning task.

1. **A bad moment to be restored into.** She dies again at once after each restore; she has only a low-health or about-to-die autosave; she dies before any autosave exists; the suspend save put her mid-fight and she dies. Expected: never a loop she cannot leave: dying goes to the newest autosave, the two earlier ones stay reachable from the pause menu, a suspend save is never a retry point, and with no autosave the level restarts. Task 11: `Dying_after_a_suspend_goes_to_the_last_autosave_not_the_suspend`, `Dying_with_no_autosave_restarts_the_level`, `Rolling_autosaves_keep_the_last_three_so_a_bad_one_can_be_left`.
2. **The disk says no.** Full disk, read-only folder, a file locked by an antivirus, a truncated or flipped-bit file, a save folder deleted mid-session. Expected: play goes on with a warning in the log, older autosaves survive, a damaged file is shown as damaged and kept on disk, the next good one is offered. Task 10: `A_failed_write_keeps_the_older_autosaves_and_does_not_throw`, `A_damaged_autosave_stays_listed_and_on_disk`, `A_missing_folder_is_no_autosaves`. Task 11: `A_damaged_autosave_is_passed_over_and_kept_on_disk`.
3. **The game stops mid-save.** The window is closed or the machine dies while the writer thread runs, or a crash happens between the snapshot and its carry record. Expected: the previous autosaves are intact, leftover temporaries are removed at the next start, a snapshot without its carry record still lists, and quitting waits for the writer. Task 10: `Temporaries_of_an_interrupted_write_are_removed`, `Quitting_waits_for_a_write_in_progress`, `A_snapshot_without_a_carry_record_still_lists`.
4. **The level ends on the save's tick.** `win` or `lose` on the tick a save is due; a due save still waiting when the level ends; a script save during a cutscene that leads straight to `win`. Expected: no save of a world that has ended; the next level's start save happens as usual; a restore never lands on an ended world. Task 11: `A_save_due_when_the_level_ends_is_dropped`, `A_due_save_waits_for_a_safe_tick_and_two_dues_make_one_save`.
5. **Things that changed since the save.** The AutoReload setting, the language, the input bindings, a new data folder, a level the data set does not have. Expected: settings are today's, not the save's; a snapshot of other data takes the "older version" path instead of misreading; a level missing from the data set is greyed out as today. The slice: `A_setting_changed_since_the_save_wins_after_the_restore`; Task 3: `Data_of_another_shape_is_refused_as_an_older_version`; Task 10: `A_level_the_data_set_lacks_is_not_offered`.

---

## Definitions (binding on every task)

### The visitor API

Defined once, in Task 3. Three implementations: `StateWriter`, `StateReader`, `StateHashVisitor`.

| Member | On | What it does |
|---|---|---|
| `bool Loading` | `IScriptStateVisitor` | True only in the reader |
| `Bool`, `Int`, `UInt`, `Float`, `Str`, `Count` | `IScriptStateVisitor` | The primitives. `Count` is a length, checked by the reader |
| `Bsl`, `Pos` | `ScriptStateVisit` (extensions) | `BslValue`, `SourcePos` |
| `BslMap` | `ScriptStateVisit` | A string-to-`BslValue` dictionary in ordinal order |
| `Fighter`, `Item`, `Particle`, `Character`, `Task`, `Animation` | `IStateVisitor` | References by id; see the ghost rule |
| `Rng(Random)` | `IStateVisitor` | A generator's whole state, in place. Throws on a plain `Random` |
| `Tables` | `IStateVisitor` | The `StateTables` of this save or load |
| `Vec2`, `Vec3`, `Quat`, `Mat4`, `Enum<T>`, `Piece` | `StateVisit` (extensions) | Composite values |
| `OptInt`, `OptFloat`, `OptVec2`, `OptVec3`, `OptEnum<T>` | `StateVisit` | Nullable values |
| `Opt<T>(value, codec)` | `StateVisit` | A nullable struct through a codec |
| `Ref<T>(value, codec)` | `StateVisit` | A nullable object through a codec that makes it when loading |
| `List`, `Queue` | `StateVisit` | In their order |
| `Map`, `Set` | `StateVisit` | In a canonical order given by an `IComparer` |
| `Floats`, `UInts`, `Ints`, `Bools` | `StateVisit` | Arrays of a length the constructor fixed, in place |
| `ParticleClass`, `WeaponClass`, `Door`, `Console` | `StateVisit` | Level data by name or place |

**Five rules for writing a `VisitState`:**

1. One line per field, the same in all three visitors: `X = v.Method(X);`. The order of the lines is the file format.
2. **Never branch on the old value.** In the reader the values passed in mean nothing. Branch on what the visitor returns: `if (v.Bool(Struck is not null)) …`.
3. **Never dereference what may be null while loading:** `v.Int(e?.Tick ?? 0)`. A codec gets `default` in the reader.
4. Call `v.Rng` once per generator, in the owner that made it. A body that was handed a shared generator lists its field in `SavedElsewhere`.
5. Loading sets fields directly. Never call a method that fires an event, cues a sound, starts a task or draws a random number.

An owner's method is `internal void VisitState(IStateVisitor v)`; a system's is `public`, because `ILevelSystem` declares it with a default empty body.

### Canonical dictionary order

A `Dictionary` enumerates by entry slot, and a removal leaves a hole the next insert reuses, so a rebuilt dictionary can enumerate differently after a load. Two measures, both needed:

- **In the bytes:** `v.Map` and `v.Set` write in the order of an explicit comparer from `StateOrder`. The bytes never depend on a dictionary's history.
- **At run time:** a dictionary whose enumeration reaches the simulation or `StateHash` must not depend on history either. Such a field is a `SortedDictionary` with a `StateOrder` comparer, or its hash loop sorts.

The field guard fails any `Dictionary` or `HashSet` field (`UNORDERED`) that is neither sorted nor listed in `StateManifest.LookupOnly` with a reason. Every such field on `main`, by reading each use:

| Field | Ruling |
|---|---|
| `Consoles._uses`, `CharacterOverrides._all`, `AnimationParticles._tracks`, `AnimationParticles.Track.Live`, `DaodanParticles._live` | Logic enumerates them, and for three of them each step sends particle events that draw numbers: **`SortedDictionary` at run time (Task 3)** |
| `NavSystem._hints`, `_shunned`, `_targets`; `NeutralTalk._assigned`, `_memory`; `TextState._shown`, `_flashing` | Only `Hash` enumerates them: **the hash loop sorts (Task 3)**, the field stays; `LookupOnly` in Task 7 or 8 |
| `ScriptEngine._globals`, `Frame.Locals`, `EngineVariables._variables`, `LevelWorld._characters`, `PieceSwitch._reasons`, `ScriptCharacters._created`, `AiNoiseChannel._halfway`, `_thrown` | Looked up, or removed from in an order-independent loop: `LookupOnly`, in the slice |
| `HitTest._done`, `MeleeTokens._entries`, `ScriptedBrains._claims`, `_onPlayer`, `NavSystem._plans`, `TriggerVolumes._inside`, `GameSounds._tracks`, `_humming`, `_turretHum`, `UnimportantCounter._runs`, `FireDodge._alerted`, `GunSearch._runRolled`, `AnimationParticles.Track.Tried`, `Scenery._hiddenGroups`, `_groupShades`, `NavSystem._patched` | Same: `LookupOnly` in their tasks. Each worker re-reads the uses, because in-flight code may have added a loop |

### The ghost rule

A saved reference can name someone who has left the world: `Particle.Struck`, `ParticleHit.Victim`, `AiNoise.Cause`, last tick's events, `Fighter.LastHit`, `ScriptCharacter.Fighter` after a delete; a dead `Particle.Parent` or `EmitterState.LastEmitted`; a gone `WorldItem`.

- **When:** the writer notes every reference. One to an object outside `Combat.Fighters`, `Combat.Items`, `Particles.Particles` or `Characters.All` makes a ghost.
- **What is kept:** only what the code still reads through such a reference.

  | Ghost | Row holds | Why |
  |---|---|---|
  | `Fighter` | `Id`, setup, max health, `Team`, `Health`, `Position`, `Facing` | Team and aliveness checks, positions in events |
  | `WorldItem` | `Id`, `PowerUp`, `Position`; `Gone` is true; no weapon | The pickup and gun-search checks ask `Gone` |
  | `Particle` | `Id`, class, `Position`, `Offset`, `Attractor`, `DiedTick`; `Alive` is false | `ParticleActions` reads `p.Parent?.Attractor`; emitter links read `Alive` and `Position + Offset`; `ParticleWorld.Held` (R-BeamHold) reads `DiedTick` of a dead end reached through `Link`, `BrokenLink` or `EmittedLink`, so a held beam keeps its end after a load |
  | `ScriptCharacter` | The same row as a living one, its fighter a ghost | `NeutralTalk._memory` keys, `AiSystem._scripts` |

- **Where it stays:** in the rows and every reference, never in a list of the world.
- **Compare and bytes:** ghosts sort by id, so bytes stay equal. The deep compare looks at `StateManifest.GhostFields` only, for the objects `LevelWorld.GhostsNow()` names.
- **Tasks are not ghosts:** a reference to a task no longer alive reads back as null (`v.Task`), because a dead task's only use is `Alive`.
- **Coverage:** the check's `removed-fighter` row (§8.7) proves one was live at a save.

### What the deep compare ignores, and how the list is kept

`StateManifest` (tests only) is the one list the guard and the compare share. Every entry has a reason, and an entry naming a field that no longer exists fails the guard (`STALE`).

| List | Guard | Compare | For |
|---|---|---|---|
| `Static`, `StaticKeys` | Stops there | Same object, or `Equals`, or the same key | Level data, classes, the AST |
| `Ignored` | Skips | Skips | Derived values, wiring, caches, presentation, debug logs |
| `SavedElsewhere` | Skips | **Compares** | Rows and constructor arguments, shared generators |
| `PendingTypes`, `PendingFields` | Skips | Skips | Waiting for a later task. **Empty from Task 9** (`Nothing_is_pending`) |
| `Values`, `InlinedIn` | Checks the codec or host | Compares | Immutable records, nested helpers |
| `LookupOnly` | Allows the hash order | Compares in key order | See above |
| `CopiedByValue` | | No identity check | One event in several fields comes back as copies |
| `GhostFields` | | Ghosts by these only | See the ghost rule |

Delegates are never compared or guarded: Task 9's rewire tests cover them. Adding to `Ignored` needs the reason to hold up in review: "it is hard to save" is not one. A value is only derived if recomputing it gives the same bits at every tick boundary.

### The field guard

`FieldGuardTests.Every_field_of_every_state_owner_is_saved_or_listed` walks every type reachable from `LevelWorld` by instance fields (and every implementation of an interface it meets), reads the IL of each owner's `VisitState` and everything it calls within that type, and prints one line per problem. The exact words, pinned by `A_sample_owner_gets_its_three_kinds_of_message`:

```text
State field guard: 3 problem(s). See the plan's "Field guard" section.
  UNSAVED Fighter._poisonIn (Int32): Fighter.VisitState neither reads nor writes it. Add `_poisonIn = v.Int(_poisonIn);` (the method for its type), or list it in StateManifest.Ignored or SavedElsewhere with a reason.
  NOT LOADED Fighter.Health (Int32): Fighter.VisitState reads it but never assigns it, so a load loses it. Write `Health = v.Int(Health);`, not `v.Int(Health);`.
  UNORDERED Consoles._uses (Dictionary<Fighter,ConsoleUse>): its enumeration order depends on its history. Make it a SortedDictionary or SortedSet, or if the code only looks things up and removes, add it to StateManifest.LookupOnly with a reason.
```

Two more kinds exist, pinned by `An_owner_without_a_VisitState_is_reported` and `A_manifest_line_naming_nothing_is_stale`. A type the walk newly reaches, and a dead entry:

```text
  NO STATE AiAlert: 6 field(s) and no way to save them. Give it `void VisitState(IStateVisitor v)`, a codec in StateManifest.Values, a StateManifest.InlinedIn line, or StateManifest.Static.
  STALE Fighter._gone: StateManifest.Ignored names a field that does not exist. Remove the line.
```

**How a worker uses it:** remove your owner from `PendingTypes`, run the test, and work down the lines until it is green. A readonly or get-only field passes if it is read (it is mutated in place or passed to a constructor), so whether it comes back right is the deep compare's job, not the guard's. **A codec in `StateManifest.Values` must read every field of its record:** its `new X(...)` runs the constructor, whose writes do not count, so an optional parameter the codec leaves out prints `UNSAVED` (pinned by `A_value_codec_must_read_every_field`).

### File format

**One snapshot file:**

| Field | Bytes |
|---|---|
| Magic | `ONISNAP\n` (8) |
| Format version | int32, `Snapshot.FormatVersion`. Raised whenever what any `VisitState` writes changes |
| Game version | Length-prefixed UTF-8 (`BuildInfo.Label`) |
| Level, data set, tick | int32 ×3 (`DataEdition` as its number) |
| Section count, then each | 4 ASCII characters, int32 length, bytes |
| Checksum | FNV-1a 64 over everything before it |

**Sections, in reading order:**

| Tag | Holds |
|---|---|
| `ROWS` | Data fingerprint; fighters (living, ghosts), characters, items, particles: what is needed to allocate them. Written last, placed first |
| `SCRP` | `ScriptEngine` (slots, tasks, frames, locals, cursors, globals, schedule), `EngineVariables` |
| `CORE` | `LevelWorld`'s own fields, `PieceSwitch`, `InputLock`, `PlayerBrain` |
| `COMB` | `CombatWorld`: fighters with their controllers, attacks, inventory, weapons and brains; items; last tick's events; particles; tokens |
| `S000`… | One per `ILevelSystem`, by its place in `_systems` |
| `LINK` | What can only be linked last: each fighter's driver |
| `HOST` | The host's own bytes: the camera. Opaque to the simulation |

No compression: at the measured sizes all the files of a slot stay under about 20 MB, and a restore should not pay for it.

**Beside it, a carry record** (`*.carry.json`, readable across game versions, spec §4.4): `{"level":8,"health":120,"maxHealth":200,"clips":2,"cells":0,"hypos":1,"shields":0,"cloaks":0,"lsi":false,"weapon":"w1_tap","magazine":12,"difficulty":"normal","playSeconds":3120.5,"gameVersion":"v0.1.0 (1a2b3c4)","formatVersion":1,"tick":48211,"written":"2026-11-04T18:00:00.0000000Z"}`.

**Folders**, under the slot's existing `saves-ae/` or `saves-vanilla/`:

```text
slot-1.json                   the slot, as today
slot-1/auto-0007.snap         rolling autosaves: the last three (AutosaveRules.RollingCount)
slot-1/auto-0007.carry.json
slot-1/level-08.snap          each level's first autosave, kept for Chapter Select (spec §6)
slot-1/level-08.carry.json
slot-1/suspend.snap           the quit save, deleted when Continue restores it (spec §5.3)
slot-1/suspend.carry.json
```

Writes are atomic as today (temporary file, then a move). Files are written snapshot first, carry record second. A corrupt file is shown as damaged and never overwritten.

### Named constants (spec's "ours")

| Constant | Value | Where (task) |
|---|---|---|
| `AutosaveRules.HealthFloor` | `0.25f` | `Saves/AutosaveRules.cs` (11) |
| `FightWatch.QuietTicks` | `4 * 60` | `Saves/AutosaveRules.cs` (11) |
| `AutosaveRules.MinTicksApart` | `60 * 60` | `Saves/AutosaveRules.cs` (11) |
| `AutosaveRules.RollingCount` | `3` | `Saves/AutosaveRules.cs` (11) |
| `PlayMode.DeathFadeSeconds` | `1f` | `game/src/PlayMode.cs` (10) |
| `PlayMode.RestoreTargetSeconds` | `3.0` | `game/src/PlayMode.cs` (slice, reported by the bench) |
| `PlayMode.RestoreSettleTicks` | `2` | `game/src/PlayMode.cs` (10) |

### Tasks 5–8: how the mechanical work goes

**Order: Task 5, Task 6, Task 8, Task 7. One branch, one task at a time, never in parallel.** Spec §11's "can run in parallel" is an allowance. Each of these needs another's state for its tests: Task 5's three armed tests need Task 6's particles, and are written in Task 5 and pass at the end of Task 6. Task 8's turret shots need Task 6. Task 7's gunfight and gun claims need Tasks 5 and 6, and its alarm run needs Task 8's consoles. Task 8's `A_neutral_conversation_goes_on_from_its_line` may need Task 7's brains, so it is written in Task 8 and finishes in Task 7. Do not skip or weaken a test to reach a green your task cannot reach alone; the task's text names the only ones allowed to stay red.

**Files.** Each task creates its own state file, edits its own `StateManifest.X.cs`, fills only its own hooks, and removes its own `Pending(...)` lines from `StateManifest.Lists.cs`. The owner of a type writes its codec (the tables say who): a codec from an earlier task is there. If you need one from a later task, ask the controller; do not write a second one.

**The loop every owner goes through:**

1. Add `partial` to the class, in its own file (all of them, nested types too when you add a `VisitState` to them).
2. Write `VisitState` in your state file, walking the class's fields top to bottom, one line each, following the five rules.
3. Remove the owner from `PendingTypes` in your manifest file.
4. Run `unit --filter "FullyQualifiedName~FieldGuardTests"` and work down the lines. New types the walk now reaches print as `NO STATE`: the task's table says what each is.
5. Add a twin-run test that makes the owner's state live (each task names them), and run it. A deep-compare path tells you what you got wrong. The compare skips pending owners and fields silently, so a difference in one shows only as a parted hash, with no path.

**Done when:** the task's owners are gone from `PendingTypes` and `PendingFields`, the guard is green, the task's tests pass. **The guard is what proves a field list complete, so do not count fields by hand.** Reading the class is still your job for one thing the guard cannot see: a field that is read and assigned but through the wrong method, such as an int cast through a float.

**A test written as `[Fact] public void Name() { /* … */ }` in this plan is a test to write, not a stub to leave:** the name says what it pins and the comment how to bring it about, from the existing tests it names. Empty bodies fail review.

**Twin scenes available:** `AiFights.Brawler` (a forced melee guard), `AiFights.Gunman` (an armed one), `AiFights.Jab`, `NavWorlds`, `AiWorlds.TwoRoomsWithDoor`, `LevelWorlds.Data` with `objects:`, `DoorTests.Door`, `WeaponClasses.Library()`. A test builds a second, unstarted world over the same `world.Data` with a fresh `BoxCollisionWorld`, and passes that as `fresh` to `TwinRun.Check`. **`AiFights.Gunman` arms a weapon the data's armory lacks,** so `v.WeaponClass` would refuse it: Task 5 adds an `armory:` parameter to `AiFights.Brawler` and `Gunman` and passes the library's armory.

## Rulings

Decided here so the tasks agree. Each is cheap to reverse.

- **Tasks 5–8 run as Task 5, Task 6, Task 8, Task 7, on one branch, never in parallel.** See "Tasks 5–8: how the mechanical work goes".
- **Sections, not a single stream, in the file.** A Godot check has no deep compare, so `LevelWorld.SectionHashes()` tells it which system parted. Cost if wrong: none; the bytes are the same either way.
- **`ScriptedBrain`s are rebuilt by the level's own `BrainFactory`, then overwritten.** Its constructor draws from its generators and starts a job; the load overwrites both. It may report a missing path to the log again: harmless. Cost if wrong: a constructor split.
- **Only story brains can be saved.** `SparringBrain` as a top-level brain, `GunBrain` and `MeleeBrain` exist only in the Training Room and developer tools, where nothing is saved. `StateTables.BrainKind` refuses them. A `SparringBrain` inside a `ScriptedBrain` (`_fight`) is saved by its owner.
- **Message text is saved as resolved (`ShownText.Text`, `Spans`).** Language lives in the data's `GameText`, not in our string table, so nothing changes between a save and its load on one install. The audit's "re-resolve" is not needed. Cost if wrong: a message in the old language for a few seconds.
- **The harness's references become ids (Task 12)** rather than a rebind pass over objects: `ObjectiveDriver`'s and `FightSweep`'s `Fighter`, `WorldItem`, `ConsoleState` and `TriggerVolumeState` keys are the ids they already have.
- **Restore time.** Death and "Restart from last autosave" within one level reuse the loaded `LevelData` and `BuiltLevel`; Continue and Chapter Select load the level first. Only the first is held to `RestoreTargetSeconds`; the other already shows a loading screen.
  - **Measured in the slice** (fix round 1; load 5-7, indicative). Simulation half, level 8, slice owners only (particles, weapons, AI and systems pending): capture 6-7 ms, restore total 30-32 ms, 135 KB. Scene half, `--restore-bench`, headless: `Stop()`, `Start()`, every placed character spawned, every piece given to the Godot collision and the built level, the clock stopped after the new world's first tick and its first `SyncViews`. Level 8: `scene_ms` 223 (AE), 208 (vanilla), with 139 views, 38 classes prepared (`CharacterBuilder.Prepare`), 197 pieces. Level 12: 111 and 93 ms (58 views, 25 classes, 10 pieces); level 1: 124 and 125 ms (58 views, 19 classes, 134 pieces). **What the number means:** it is a floor for the scene's CPU work only. Still excluded: GPU uploads (textures, meshes, materials, shader compiles on first draw, which headless never does), the first rendered frame, the snapshot's file read, the parts of the simulation still pending, and the sound and HUD rebuilds. Sum on level 8 so far is about 0.25 s, but no verdict against `RestoreTargetSeconds` (3.0) is given: the missing GPU cost is the part most likely to be large, and only the windowed run (command in the Task 0 report) can show it.
  - **Amended in the slice:** `Fighter._healthAtShoot` (new on main since the brief) joins `Fighter.VisitState`. `ManifestScope.Cleared()` lets the three sample-world guard tests run on an empty manifest, since the real lists are now full.

## Spec coverage

| Spec | Tasks |
|---|---|
| §4.1 one method per owner, writer, reader, `FullHash` | 3, 4, slice, 5–8 |
| §4.2 restoring, no events, drivers, ghost rule, host push | 3, slice, 9, 10 |
| §4.3 `SimRandom` | 1 |
| §4.4 container, carry record, atomic writes, damaged files | 3, 10 |
| §5 moments, rolling, indicator | 11 |
| §5.1 `CanAutosave` | 11 |
| §5.2 a fight won | 11 |
| §5.3 quitting, suspend save | 10, 11 |
| §6 death, restore time, pause menu, main menu, Chapter Select, slots | slice (time), 10, 11 |
| §6.1 another game version | 3, 10, 11 |
| §7 removal, `save_game` kept | 13 |
| §8.1 deep compare, §8.2 field guard | 2 |
| §8.3 bytes, §8.4 twin run | slice, 9 |
| §8.5 Godot check, §8.6 end to end, §8.7 coverage, §8.8 frame cost | 12 |
| §9 done when, gate | 12, gate, 13 |
| §10 risks | Field guard (2); canonical order, ghosts (3); side effects (slice, 9); bad saves (11); harness (12) |

## File structure

```text
src/OniNextgen.Scripting/
  IScriptStateVisitor.cs            (3) the value half of the visitor, ScriptStateVisit, SnapshotException
  ScriptEngine.State.cs             (4) tasks, frames, cursors, globals, schedule
  ScriptEngine.cs, ScriptTask.cs, EngineVariables.cs     (3, 4) small edits
src/OniNextgen.Simulation/Saves/
  SimRandom.cs                      (1)
  IStateVisitor.cs, StateVisit.cs   (3) the visitor, composite values, StateOrder
  StateWriter.cs, StateReader.cs, StateHashVisitor.cs    (3)
  StateTables.cs, Allocation.cs     (3) rows, ghosts, static lookups
  Snapshot.cs                       (3) the container
  LevelWorld.State.cs               (slice, 9) Capture, Restore, FullHash, Sections
  StateCodecs.cs                    (slice) the slice's immutable records; partial: each group adds its own
  FighterState.cs                   (slice, 5) fighter, controller, attacks, inventory, weapon, items, events
  ParticleState.cs                  (6)
  AiState.cs                        (7)
  SystemState.cs                    (8)
  AutosaveRules.cs                  (11) CanAutosave, FightWatch, AutosavePolicy, SaveCoverage
  SaveTape.cs, HarnessActions.cs, SaveCheck.cs           (12)
tests/OniNextgen.Formats.Tests/Saves/State/
  IlScan.cs, StateGraph.cs, FieldGuard.cs, DeepCompare.cs, StateManifest.cs   (2)
  StateManifest.Lists.cs            (slice) the core lines
  StateManifest.Fighters.cs, .Particles.cs, .Ai.cs, .Systems.cs   (slice; 5, 6, 8, 7 edit one each)
  DeepCompareTests.cs, FieldGuardTests.cs    (2)
  StateVisitTests.cs, SnapshotTests.cs       (3)
  ScriptStateVisitors.cs            (4)
  TwinRun.cs, SliceTests.cs, SliceRealDataTests.cs       (slice)
  FighterStateTests.cs (5), ParticleStateTests.cs (6), AiStateTests.cs (7), SystemStateTests.cs (8)
  RestoreTests.cs, RestoreRealDataTests.cs   (9)
  StateFormatTests.cs, SaveCheckTests.cs     (12)
tests/OniNextgen.Formats.Tests/
  Simulation/SimRandomTests.cs      (1)
  Scripting/ScriptEngineStateTests.cs        (4)
  Saves/SnapshotFilesTests.cs, CarryRecordTests.cs       (10)
  Saves/AutosaveTests.cs            (11)
game/src/
  Saves/SnapshotFiles.cs, Saves/CarryRecord.cs           (10)
  Saves/RestoreChoice.cs            (11) what is tried, in which order
  Menus/ChapterSelectScreen.cs, Menus/EarlierAutosaveScreen.cs   (10)
  PlayMode.cs, PlayCamera.cs, LevelObjectsView.cs, SoundPlayer.cs, Main.cs, HudLayer.cs, ViewerArgs.cs   (slice, 10, 11, 12)
  Menus/MainMenu.cs, Menus/PauseMenu.cs, Menus/Model/MenuScreenIds.cs   (10)
game/text/strings.tsv               (10, 11, 13) English and Russian
scripts/saves-check.sh, scripts/saves/expected.txt       (12)
scripts/menu-runs/chapter-select.txt   (10, 11); autosave-death.txt, suspend-continue.txt   (11)
docs/formats/saves.md               (12) the format, the rules, measured numbers
```

## Which checks each task runs

The rows are in the order the tasks run. Workers run only what their change touches. The full round runs at the slice, before the gate, and after removal.

| Task | `dotnet test` | Scripts |
|---|---|---|
| 1 | All | `levels-check` levels 1, 2 and `fights-check` levels 1, 3: **hashes diffed against the baseline** |
| 2 | All | None (tests only) |
| 3 | All | `walk`, `duel`, `script`, `levels-check` levels 1, 2 (dictionaries changed) |
| 4 | Scripting, all | `script-check` |
| **Slice** | All, real data | **Full round** |
| 5 | State, fighter, combat | `walk`, `duel`, `range` |
| 6 | State, particle, fighter | `range` |
| 8 | State, level systems | `script-check` |
| 7 | State, AI, level systems | `ai-check` |
| 9 | All, real data | `levels-check` levels 1, 2 |
| 10 | All | `menu-check` |
| 11 | All | `menu-check` |
| 12 | All | `saves-check` narrowed, then in full (its Step 6) |
| **Before the gate** | All, real data | **Full round**, with `saves-check` in full |
| 13 | All | `menu-check`, `script-check` |
| **After removal** | All, real data | **Full round** |

**The full round**, one script at a time:

```bash
dotnet build game/OniNextgen.Game.csproj
real
WALK_HEADLESS=1 bash scripts/walk-check.sh
DUEL_HEADLESS=1 bash scripts/duel-check.sh
RANGE_HEADLESS=1 bash scripts/range-check.sh
SCRIPT_HEADLESS=1 bash scripts/script-check.sh
PLAYTHROUGH_HEADLESS=1 bash scripts/playthrough-check.sh
AI_HEADLESS=1 bash scripts/ai-check.sh
MENU_HEADLESS=1 bash scripts/menu-check.sh
LEVELS_HEADLESS=1 bash scripts/levels-check.sh
FIGHTS_HEADLESS=1 bash scripts/fights-check.sh      # about 45 minutes
SAVES_HEADLESS=1 bash scripts/saves-check.sh        # from Task 12 on
```

All must exit 0. The fight sweep's budgets and `scripts/levels/expected.txt` must not be edited to pass.

---

### Task 1: `SimRandom`, its sequence test, the twelve sites

A seeded `Random` whose state can be read, proven equal to `System.Random` **before any site changes**.

**Files:**
- Create: `src/OniNextgen.Simulation/Saves/SimRandom.cs`
- Test (create): `tests/OniNextgen.Formats.Tests/Simulation/SimRandomTests.cs`
- Modify (the `new` becomes `new SimRandom(`, nothing else): `src/OniNextgen.Simulation/ParticleWorld.cs` (ctor), `CharacterController.cs` (ctor), `SparringBrain.cs` (ctor), `Ai/Combat/MeleeBrain.cs` (ctor), `Ai/AiBrain.cs` (ctor), `Level/ScriptedBrain.cs` (ctor, three: `Melee`, `_gunRandom`, `Boss`), `Ai/Combat/GunBrain.cs` (ctor, two), `Level/Turrets.cs` (`TurretState` ctor), `Sound/GameSounds.cs` (the field `_shoutRolls`, written `new(ShoutSeed)`)

**Interfaces:**
- Consumes: nothing.
- Produces: `public sealed class SimRandom : Random` with `SimRandom(int seed)`; `internal int[] SeedArray` (56 words), `internal int Inext { get; set; }`, `internal int Inextp { get; set; }`. Fields keep the type `Random`, so no signature changes and tests may still pass a plain `Random` to `GunAi`, `MeleeAi` and the like. Only `IStateVisitor.Rng` (Task 3) asks for the real type.

- [ ] **Step 1: Record the baseline the swap must keep**

```bash
dotnet build game/OniNextgen.Game.csproj
LEVELS_HEADLESS=1 LEVELS_LEVELS="1 2" LEVELS_OUT="$SCRATCH/levels-before" bash scripts/levels-check.sh
FIGHTS_HEADLESS=1 FIGHTS_LEVELS="1 3" FIGHTS_STAND=0 FIGHTS_OUT="$SCRATCH/fights-before" bash scripts/fights-check.sh
```
Expected: both exit 0. Their logs hold each run's `hash=`.

- [ ] **Step 2: Write the failing test**

Create `tests/OniNextgen.Formats.Tests/Simulation/SimRandomTests.cs`:
```csharp
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Mid-level saves spec §4.3: <see cref="SimRandom"/> draws exactly what <see cref="Random"/> draws for the same seed.</summary>
public class SimRandomTests
{
    /// <summary>The seeds the simulation derives (small, negative, xor'd with salts) and the edges of the seed's handling.</summary>
    public static readonly TheoryData<int> Seeds = new()
    {
        0, 1, -1, 2, 7919, 0x5B4C, 0x5B4C ^ 17, int.MaxValue, int.MinValue, int.MinValue + 1, 161803398, -161803398, 123456789,
    };

    private const int Draws = 200_000;

    [Theory, MemberData(nameof(Seeds))]
    public void Next_equals_System_Random(int seed)
    {
        Random a = new(seed), b = new SimRandom(seed);
        for (int i = 0; i < Draws; i++) Assert.Equal(a.Next(), b.Next());
    }

    [Theory, MemberData(nameof(Seeds))]
    public void Next_with_a_maximum_equals_System_Random(int seed)
    {
        Random a = new(seed), b = new SimRandom(seed);
        int[] limits = { 0, 1, 2, 3, 7, 100, 101, 1000, 65536, int.MaxValue };
        for (int i = 0; i < Draws; i++)
        {
            int max = limits[i % limits.Length];
            Assert.Equal(a.Next(max), b.Next(max));
        }
    }

    [Theory, MemberData(nameof(Seeds))]
    public void Next_with_a_range_equals_System_Random(int seed)
    {
        Random a = new(seed), b = new SimRandom(seed);
        (int Min, int Max)[] ranges =
        {
            (0, 0), (0, 1), (-1, 1), (5, 6), (-100, 100), (20, 80), (0, int.MaxValue),
            (int.MinValue, int.MaxValue), (int.MinValue, 0), (-1, int.MaxValue), (int.MinValue / 2, int.MaxValue / 2 + 2),
        };
        for (int i = 0; i < Draws; i++)
        {
            var (min, max) = ranges[i % ranges.Length];
            Assert.Equal(a.Next(min, max), b.Next(min, max));
        }
    }

    [Theory, MemberData(nameof(Seeds))]
    public void NextDouble_equals_System_Random_bit_for_bit(int seed)
    {
        Random a = new(seed), b = new SimRandom(seed);
        for (int i = 0; i < Draws; i++) Assert.Equal(BitConverter.DoubleToInt64Bits(a.NextDouble()), BitConverter.DoubleToInt64Bits(b.NextDouble()));
    }

    [Theory, MemberData(nameof(Seeds))]
    public void NextSingle_equals_System_Random_bit_for_bit(int seed)
    {
        Random a = new(seed), b = new SimRandom(seed);
        for (int i = 0; i < Draws; i++) Assert.Equal(BitConverter.SingleToInt32Bits(a.NextSingle()), BitConverter.SingleToInt32Bits(b.NextSingle()));
    }

    /// <summary>The way the simulation really draws: the methods interleaved on one generator.</summary>
    [Theory, MemberData(nameof(Seeds))]
    public void Interleaved_draws_equal_System_Random(int seed)
    {
        Random a = new(seed), b = new SimRandom(seed);
        for (int i = 0; i < Draws; i++)
        {
            switch (i % 5)
            {
                case 0: Assert.Equal(a.Next(), b.Next()); break;
                case 1: Assert.Equal(a.Next(100), b.Next(100)); break;
                case 2: Assert.Equal(a.Next(-3, 40), b.Next(-3, 40)); break;
                case 3: Assert.Equal(a.NextDouble(), b.NextDouble()); break;
                default: Assert.Equal(a.NextSingle(), b.NextSingle()); break;
            }
        }
    }

    [Fact]
    public void Bad_arguments_throw_as_System_Random_does()
    {
        var r = new SimRandom(1);
        Assert.Throws<ArgumentOutOfRangeException>(() => r.Next(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => r.Next(2, 1));
    }

    [Fact]
    public void Methods_the_simulation_never_calls_refuse_rather_than_draw_from_a_hidden_generator()
    {
        var r = new SimRandom(1);
        Assert.Throws<NotSupportedException>(() => r.NextInt64());
        Assert.Throws<NotSupportedException>(() => r.NextBytes(new byte[1]));
    }
}
```

- [ ] **Step 3: Run it to verify it fails**

Run: `unit --filter "FullyQualifiedName~SimRandomTests"`
Expected: build error, `SimRandom` not found.

- [ ] **Step 4: Write the generator**

Create `src/OniNextgen.Simulation/Saves/SimRandom.cs`:
```csharp
namespace OniNextgen.Simulation;

/// <summary>
/// A seeded <see cref="Random"/> whose state can be saved (mid-level saves spec §4.3): a port of the subtractive generator
/// .NET uses for <c>new Random(seed)</c> (Knuth's, "Net5CompatSeedImpl"), drawing the same sequence for the same seed.
/// Every method of <see cref="Random"/> the simulation calls is overridden; the sequence test
/// (<c>SimRandomTests</c>) proves them equal to <see cref="Random"/>. Anything else throws: it would silently draw from the
/// base class's own generator, which the snapshot cannot see.
/// </summary>
public sealed class SimRandom : Random
{
    private const int Size = 56;
    private const int Mbig = int.MaxValue;
    private const int Mseed = 161803398;

    private readonly int[] _seedArray = new int[Size];
    private int _inext;
    private int _inextp;

    public SimRandom(int seed) : base(seed)
    {
        int subtraction = seed == int.MinValue ? int.MaxValue : Math.Abs(seed);
        int mj = Mseed - subtraction;
        _seedArray[Size - 1] = mj;
        int mk = 1, ii = 0;
        for (int i = 1; i < Size - 1; i++)
        {
            if ((ii += 21) >= Size - 1) ii -= Size - 1;
            _seedArray[ii] = mk;
            mk = mj - mk;
            if (mk < 0) mk += Mbig;
            mj = _seedArray[ii];
        }
        for (int k = 1; k < 5; k++)
        {
            for (int i = 1; i < Size; i++)
            {
                int n = i + 30;
                if (n >= Size - 1) n -= Size - 1;
                _seedArray[i] = unchecked(_seedArray[i] - _seedArray[1 + n]);
                if (_seedArray[i] < 0) _seedArray[i] += Mbig;
            }
        }
        _inext = 0;
        _inextp = 21;
    }

    /// <summary>The generator's position: 56 words and two indices, for the snapshot's <see cref="IStateVisitor.Rng"/>.</summary>
    internal int[] SeedArray => _seedArray;

    internal int Inext { get => _inext; set => _inext = value; }

    internal int Inextp { get => _inextp; set => _inextp = value; }

    public override int Next() => InternalSample();

    public override int Next(int maxValue)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxValue);
        return (int)(Sample() * maxValue);
    }

    public override int Next(int minValue, int maxValue)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(minValue, maxValue);
        long range = (long)maxValue - minValue;
        return range <= int.MaxValue
            ? (int)(Sample() * range) + minValue
            : (int)((long)(LargeRangeSample() * range) + minValue);
    }

    public override double NextDouble() => Sample();

    public override float NextSingle() => (float)Sample();

    public override long NextInt64() => throw new NotSupportedException("SimRandom does not port NextInt64: the simulation never calls it");

    public override long NextInt64(long maxValue) => throw new NotSupportedException("SimRandom does not port NextInt64: the simulation never calls it");

    public override long NextInt64(long minValue, long maxValue) => throw new NotSupportedException("SimRandom does not port NextInt64: the simulation never calls it");

    public override void NextBytes(byte[] buffer) => throw new NotSupportedException("SimRandom does not port NextBytes: the simulation never calls it");

    public override void NextBytes(Span<byte> buffer) => throw new NotSupportedException("SimRandom does not port NextBytes: the simulation never calls it");

    protected override double Sample() => InternalSample() * (1.0 / Mbig);

    private double LargeRangeSample()
    {
        int result = InternalSample();
        bool negative = InternalSample() % 2 == 0;
        if (negative) result = -result;
        double d = result;
        d += Mbig - 1;
        d /= 2u * Mbig - 1;
        return d;
    }

    private int InternalSample()
    {
        int next = _inext, nextp = _inextp;
        if (++next >= Size) next = 1;
        if (++nextp >= Size) nextp = 1;
        int value = unchecked(_seedArray[next] - _seedArray[nextp]);
        if (value == Mbig) value--;
        if (value < 0) value += Mbig;
        _seedArray[next] = value;
        _inext = next;
        _inextp = nextp;
        return value;
    }
}
```

- [ ] **Step 5: Run the test**

Run: `unit --filter "FullyQualifiedName~SimRandomTests"`
Expected: 80 passed. **Stop here if any fails. No site changes until this is green.**

- [ ] **Step 6: Swap the twelve sites**

```bash
sed -i '' 's/new Random(settings\.ParticleSeed)/new SimRandom(settings.ParticleSeed)/' src/OniNextgen.Simulation/ParticleWorld.cs
sed -i '' 's/new Random(Settings\.Seed)/new SimRandom(Settings.Seed)/' src/OniNextgen.Simulation/CharacterController.cs src/OniNextgen.Simulation/SparringBrain.cs
sed -i '' 's/new Random(seed)/new SimRandom(seed)/' src/OniNextgen.Simulation/Ai/Combat/MeleeBrain.cs
sed -i '' 's/new Random(profile\.Seed)/new SimRandom(profile.Seed)/' src/OniNextgen.Simulation/Ai/AiBrain.cs
sed -i '' 's/new Random(Ai\.Random\.Next())/new SimRandom(Ai.Random.Next())/; s/new Random(Ai\.Profile\.Seed/new SimRandom(Ai.Profile.Seed/g' src/OniNextgen.Simulation/Level/ScriptedBrain.cs
sed -i '' 's/new Random(seed)/new SimRandom(seed)/; s/new Random(unchecked(seed/new SimRandom(unchecked(seed/' src/OniNextgen.Simulation/Ai/Combat/GunBrain.cs
sed -i '' 's/new Random((int)turret\.Object\.ObjectId)/new SimRandom((int)turret.Object.ObjectId)/' src/OniNextgen.Simulation/Level/Turrets.cs
sed -i '' 's/private readonly Random _shoutRolls = new(ShoutSeed);/private readonly Random _shoutRolls = new SimRandom(ShoutSeed);/' src/OniNextgen.Simulation/Sound/GameSounds.cs
grep -rnE "new Random\(|Random +[A-Za-z_]+ *= *new\(" src/ game/src/ | grep -v "SoundPlayer\|ImpactStorm\|///"
```
Expected of the `grep`: no line. The pattern sees a target-typed `new(` as well, which a plain `new Random(` misses. (`ImpactStorm`'s `new(4242)` and `SoundPlayer`'s are the host's and stay.)

- [ ] **Step 7: Verify nothing moved**

```bash
unit
dotnet build game/OniNextgen.Game.csproj
LEVELS_HEADLESS=1 LEVELS_LEVELS="1 2" LEVELS_OUT="$SCRATCH/levels-after" bash scripts/levels-check.sh
FIGHTS_HEADLESS=1 FIGHTS_LEVELS="1 3" FIGHTS_STAND=0 FIGHTS_OUT="$SCRATCH/fights-after" bash scripts/fights-check.sh
for d in levels fights; do
  diff <(cat "$SCRATCH/$d-before"/*.log | grep -E '^(levels level|fights run)' | sed -E 's/ tick(med|p99|worst)=[^ ]*//g' | sort) \
       <(cat "$SCRATCH/$d-after"/*.log | grep -E '^(levels level|fights run)' | sed -E 's/ tick(med|p99|worst)=[^ ]*//g' | sort) && echo "$d: same"
done
```
Expected: tests pass; both checks exit 0; **`levels: same` and `fights: same`**: every run's `ticks=` and `hash=` is identical. A difference means the port is wrong (spec §4.3); go back to Step 5 and add the draw that differs to the test.

- [ ] **Step 8: Commit**

```bash
git add src/OniNextgen.Simulation/Saves/SimRandom.cs tests/OniNextgen.Formats.Tests/Simulation/SimRandomTests.cs \
  src/OniNextgen.Simulation/ParticleWorld.cs src/OniNextgen.Simulation/CharacterController.cs src/OniNextgen.Simulation/SparringBrain.cs \
  src/OniNextgen.Simulation/Ai/Combat/MeleeBrain.cs src/OniNextgen.Simulation/Ai/AiBrain.cs src/OniNextgen.Simulation/Level/ScriptedBrain.cs \
  src/OniNextgen.Simulation/Ai/Combat/GunBrain.cs src/OniNextgen.Simulation/Level/Turrets.cs src/OniNextgen.Simulation/Sound/GameSounds.cs
git commit -m "SimRandom: a seeded Random whose state can be saved, drawing what System.Random draws" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 2: Deep compare and field guard

The oracles, before anything they judge exists. The guard starts with `LevelWorld` itself pending, so it passes on nothing and tightens as owners arrive.

**Files (all created, in `tests/OniNextgen.Formats.Tests/Saves/State/`):** `IlScan.cs`, `StateGraph.cs`, `StateManifest.cs`, `StateManifest.Lists.cs`, `FieldGuard.cs`, `DeepCompare.cs`, `DeepCompareTests.cs`, `FieldGuardTests.cs`

**Interfaces:**
- Consumes: `LevelWorld`, `ScriptEngine` as roots (`InternalsVisibleTo` already lets the tests see internals of Simulation and Scripting).
- Produces, all `internal`, namespace `OniNextgen.Formats.Tests.Saves.State`:
  - `DeepCompare.Diff(object a, object b, IEnumerable<object>? ghostsOfA = null, int limit = 20)` returns `IReadOnlyList<string>` of `path: a != b`.
  - `FieldGuard.Problems()`, `FieldGuard.ProblemsOf(Type, codec)`, `FieldGuard.StaleLines(list, keys, known)`, `FieldGuard.Report(problems)`.
  - `StateManifest`: `Static`, `StaticKeys`, `Ignored`, `SavedElsewhere`, `PendingTypes`, `PendingFields`, `Values`, `InlinedIn`, `LookupOnly`, `CopiedByValue`, `GhostFields` (see "What the deep compare ignores").
  - `StateGraph.Owners()`, `StateGraph.FieldsOf(Type)`, `StateGraph.Key(FieldInfo)`.
  - **The convention the guard looks for:** a method named `VisitState`, whatever its parameters.

- [ ] **Step 1: Write the failing tests**

Create `DeepCompareTests.cs`:
```csharp
using System.Numerics;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>The oracle itself: it must find what it is there to find (spec §8.1).</summary>
public class DeepCompareTests
{
    private sealed class Inner { public int Value; public float Real; public Inner? Next; }

    private sealed class Outer
    {
        public int Number { get; set; }
        public readonly List<Inner> Items = new();
        public readonly Dictionary<int, Inner> ById = new();
        public readonly HashSet<string> Names = new();
        public Inner? A, B;
        public Vector3 At;
        public Action? Wired;
    }

    private static IReadOnlyList<string> Diff(Outer a, Outer b) => DeepCompare.Diff(a, b);

    [Fact]
    public void Equal_graphs_have_no_differences()
    {
        Outer Make()
        {
            var o = new Outer { Number = 3, At = new Vector3(1, 2, 3) };
            o.Items.Add(new Inner { Value = 1 });
            o.ById[5] = new Inner { Value = 2 };
            o.Names.Add("x");
            return o;
        }
        Assert.Empty(Diff(Make(), Make()));
    }

    [Fact]
    public void A_difference_is_reported_by_its_path_through_properties_lists_and_dictionaries()
    {
        var a = new Outer { Number = 1 };
        var b = new Outer { Number = 2 };
        a.Items.Add(new Inner { Value = 1 });
        b.Items.Add(new Inner { Value = 9 });
        a.ById[5] = new Inner { Next = new Inner { Value = 7 } };
        b.ById[5] = new Inner { Next = new Inner { Value = 8 } };
        var diffs = Diff(a, b);
        Assert.Contains("Number: 1 != 2", diffs);
        Assert.Contains("Items[0].Value: 1 != 9", diffs);
        Assert.Contains("ById[00000000005].Next.Value: 7 != 8", diffs);
    }

    [Fact]
    public void Floats_compare_by_their_bits()
    {
        Assert.Empty(Diff(new Outer { A = new Inner { Real = float.NaN } }, new Outer { A = new Inner { Real = float.NaN } }));
        Assert.NotEmpty(Diff(new Outer { A = new Inner { Real = 0f } }, new Outer { A = new Inner { Real = -0f } }));
    }

    [Fact]
    public void Lists_differ_by_order_and_sets_do_not()
    {
        var a = new Outer();
        var b = new Outer();
        a.Items.Add(new Inner { Value = 1 });
        a.Items.Add(new Inner { Value = 2 });
        b.Items.Add(new Inner { Value = 2 });
        b.Items.Add(new Inner { Value = 1 });
        Assert.NotEmpty(Diff(a, b));
        var c = new Outer();
        var d = new Outer();
        c.Names.Add("x");
        c.Names.Add("y");
        d.Names.Add("y");
        d.Names.Add("x");
        Assert.Empty(Diff(c, d));
    }

    /// <summary>Three bodies share one generator in the game: two copies that compare equal are still a different world.</summary>
    [Fact]
    public void A_shared_object_on_one_side_only_is_a_difference()
    {
        var shared = new Inner();
        var a = new Outer { A = shared, B = shared };
        var b = new Outer { A = new Inner(), B = new Inner() };
        Assert.Contains(Diff(a, b), d => d.StartsWith("B: this Inner is shared", StringComparison.Ordinal));
    }

    [Fact]
    public void Delegates_are_not_compared()
    {
        Assert.Empty(Diff(new Outer { Wired = () => { } }, new Outer { Wired = () => { } }));
    }

    [Fact]
    public void Cycles_end()
    {
        var a = new Inner { Value = 1 };
        a.Next = a;
        var b = new Inner { Value = 1 };
        b.Next = b;
        Assert.Empty(DeepCompare.Diff(a, b));
    }
}
```

Create `FieldGuardTests.cs`:
```csharp
#pragma warning disable CS0169, CS0649   // the samples exist to be looked at, not run

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>Spec §8.2. A failure prints every unsaved field and what to do about it.</summary>
public class FieldGuardTests
{
    private sealed class Pretend
    {
        public int Int(int value) => value;
    }

    private sealed class Sample
    {
        private int _saved, _lost, _notLoaded;
        private readonly List<int> _inPlace = new();
        public int Auto { get; private set; }
        public Action? Wired;
        private Dictionary<int, int> _unordered = new();

        public void VisitState(Pretend v)
        {
            _saved = v.Int(_saved);
            v.Int(_notLoaded);
            Auto = v.Int(Auto);
            v.Int(_inPlace.Count);
            Helper(v);
            _unordered = _unordered.Count > v.Int(0) ? _unordered : _unordered;
        }

        private void Helper(Pretend v) { }

        public int Lost => _lost;
    }

    private readonly record struct SampleValue(int Kept, int Dropped = 0);

    private static class SampleCodecs
    {
        public static SampleValue Codec(Pretend v, SampleValue s) => new(v.Int(s.Kept));
    }

    /// <summary>The guard's words are what a worker reads: they are pinned here and quoted in the plan.</summary>
    [Fact]
    public void A_sample_owner_gets_its_three_kinds_of_message()
    {
        var problems = FieldGuard.ProblemsOf(typeof(Sample));
        string name = $"{nameof(FieldGuardTests)}.{nameof(Sample)}";
        Assert.Contains(problems, p => p.StartsWith($"UNSAVED {name}._lost (Int32): {name}.VisitState neither reads nor writes it.", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.StartsWith($"NOT LOADED {name}._notLoaded (Int32): {name}.VisitState reads it but never assigns it", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.StartsWith($"UNORDERED {name}._unordered (Dictionary<Int32,Int32>):", StringComparison.Ordinal));
        Assert.DoesNotContain(problems, p => p.Contains("._saved") || p.Contains(".Auto") || p.Contains("._inPlace") || p.Contains("Wired"));
    }

    [Fact]
    public void An_owner_without_a_VisitState_is_reported()
    {
        var problems = FieldGuard.ProblemsOf(typeof(Pretend2));
        Assert.StartsWith($"NO STATE {nameof(FieldGuardTests)}.{nameof(Pretend2)}: 1 field(s)", Assert.Single(problems));
    }

    private sealed class Pretend2
    {
        public int Field;
    }

    /// <summary>Spec §8.2: <c>new SampleValue(...)</c> writes every field through the constructor, so only a read shows the codec saved it.</summary>
    [Fact]
    public void A_value_codec_must_read_every_field()
    {
        string name = $"{nameof(FieldGuardTests)}.{nameof(SampleValue)}";
        var problems = FieldGuard.ProblemsOf(typeof(SampleValue), (typeof(SampleCodecs), nameof(SampleCodecs.Codec)));
        Assert.StartsWith($"UNSAVED {name}.Dropped (Int32): the codec {nameof(SampleCodecs)}.{nameof(SampleCodecs.Codec)} never reads it", Assert.Single(problems));
    }

    [Fact]
    public void A_manifest_line_naming_nothing_is_stale()
    {
        var problems = FieldGuard.StaleLines("Ignored", new[] { "NoSuchOwner._gone", "NoSuchOwner.Here" }, new HashSet<string> { "NoSuchOwner.Here" });
        Assert.Equal("STALE NoSuchOwner._gone: StateManifest.Ignored names a field that does not exist. Remove the line.", Assert.Single(problems));
    }

    [Fact]
    public void Every_field_of_every_state_owner_is_saved_or_listed()
    {
        var problems = FieldGuard.Problems();
        Assert.True(problems.Count == 0, FieldGuard.Report(problems));
    }
}
```

- [ ] **Step 2: Run them to verify they fail**

Run: `unit --filter "FullyQualifiedName~DeepCompareTests|FullyQualifiedName~FieldGuardTests"`
Expected: build errors, `DeepCompare` and `FieldGuard` not found.

- [ ] **Step 3: Write the IL scan and the type walk**

Create `IlScan.cs`:
```csharp
using System.Reflection;
using System.Reflection.Emit;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>Which fields a method and the helpers and lambdas it calls read and write: the field guard's eyes (no source files are read).</summary>
internal static class IlScan
{
    private static readonly Dictionary<short, OpCode> Codes = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)!)
        .ToDictionary(o => o.Value);

    /// <summary>What <paramref name="entries"/> touch, following calls for which <paramref name="follow"/> says yes.</summary>
    public static (HashSet<FieldInfo> Reads, HashSet<FieldInfo> Writes) Touched(IEnumerable<MethodBase> entries, Func<MethodBase, bool> follow)
    {
        var reads = new HashSet<FieldInfo>();
        var writes = new HashSet<FieldInfo>();
        var seen = new HashSet<MethodBase>();
        var todo = new Stack<MethodBase>(entries);
        while (todo.TryPop(out var method))
        {
            if (!seen.Add(method) || method.GetMethodBody() is not { } body) continue;
            byte[] il = body.GetILAsByteArray()!;
            var type = method.DeclaringType;
            var typeArgs = type is { IsGenericType: true } ? type.GetGenericArguments() : null;
            var methodArgs = method is MethodInfo { IsGenericMethod: true } ? method.GetGenericArguments() : null;
            for (int at = 0; at < il.Length;)
            {
                short code = il[at++];
                if (code == 0xFE) code = (short)(0xFE00 | il[at++]);
                var op = Codes[code];
                int operand = OperandSize(op, il, at);
                if (op.OperandType is OperandType.InlineField or OperandType.InlineMethod or OperandType.InlineTok)
                {
                    var member = method.Module.ResolveMember(BitConverter.ToInt32(il, at), typeArgs, methodArgs);
                    if (member is FieldInfo field)
                    {
                        if (op == OpCodes.Ldfld || op == OpCodes.Ldflda) reads.Add(field);
                        if (op == OpCodes.Stfld || op == OpCodes.Ldflda) writes.Add(field);
                    }
                    else if (member is MethodBase callee && (op == OpCodes.Call || op == OpCodes.Callvirt || op == OpCodes.Ldftn || op == OpCodes.Newobj) && follow(callee))
                    {
                        todo.Push(callee);
                    }
                }
                at += operand;
            }
        }
        return (reads, writes);
    }

    private static int OperandSize(OpCode op, byte[] il, int at) => op.OperandType switch
    {
        OperandType.InlineNone => 0,
        OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
        OperandType.InlineVar => 2,
        OperandType.InlineI8 or OperandType.InlineR => 8,
        OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, at),
        _ => 4,
    };
}
```

Create `StateGraph.cs`:
```csharp
using System.Reflection;
using System.Runtime.CompilerServices;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>Every type of ours reachable from a level world by its instance fields: the owners of state.</summary>
internal static class StateGraph
{
    public const BindingFlags Declared = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    private static readonly Assembly SimulationAssembly = typeof(LevelWorld).Assembly, ScriptingAssembly = typeof(ScriptEngine).Assembly;

    public static bool Ours(Type t) => t.Assembly == SimulationAssembly || t.Assembly == ScriptingAssembly;

    /// <summary>"Fighter" or "Consoles.ConsoleUse": what the manifest and the messages call a type.</summary>
    public static string TypeName(Type t) => t.IsNested ? $"{TypeName(t.DeclaringType!)}.{Bare(t)}" : Bare(t);

    private static string Bare(Type t) => t.Name.Split('`')[0];

    /// <summary>"Health" for an auto-property's backing field, "random" for a primary constructor's captured parameter, else the field's name.</summary>
    public static string FieldName(FieldInfo f)
    {
        string n = f.Name;
        if (n.StartsWith('<'))
        {
            int end = n.IndexOf('>');
            return n[1..end];
        }
        return n;
    }

    public static string Key(FieldInfo f) => $"{TypeName(f.DeclaringType!)}.{FieldName(f)}";

    public static IEnumerable<FieldInfo> FieldsOf(Type t)
    {
        for (var c = t; c is not null && c != typeof(object) && (Ours(c) || c.Assembly == typeof(StateGraph).Assembly); c = c.BaseType)
            foreach (var f in (c.IsGenericType ? c.GetGenericTypeDefinition() : c).GetFields(Declared)) yield return f;
    }

    public static IReadOnlyCollection<Type> Owners()
    {
        var all = SimulationAssembly.GetTypes().Concat(ScriptingAssembly.GetTypes()).ToArray();
        var seen = new HashSet<Type>();
        var todo = new Queue<Type>();
        void Add(Type t)
        {
            if (t.IsGenericType && !t.IsGenericTypeDefinition) t = t.GetGenericTypeDefinition();
            if (!Ours(t) || t.IsEnum || StateManifest.Static.ContainsKey(t) || StateManifest.StaticKeys.ContainsKey(t)) return;
            if (seen.Add(t)) todo.Enqueue(t);
        }
        Add(typeof(LevelWorld));
        while (todo.TryDequeue(out var t))
        {
            if (t.IsInterface || t.IsAbstract)
                foreach (var impl in all.Where(x => !x.IsAbstract && t.IsAssignableFrom(x) && !x.IsDefined(typeof(CompilerGeneratedAttribute)))) Add(impl);
            if (StateManifest.PendingTypes.ContainsKey(t)) continue;
            foreach (var f in FieldsOf(t))
            {
                if (typeof(Delegate).IsAssignableFrom(f.FieldType) || StateManifest.Ignored.ContainsKey(Key(f)) || StateManifest.PendingFields.ContainsKey(Key(f))) continue;
                foreach (var part in Parts(f.FieldType)) Add(part);
            }
        }
        return seen;
    }

    private static IEnumerable<Type> Parts(Type t)
    {
        if (t.IsArray) return Parts(t.GetElementType()!);
        if (t.IsGenericType) return t.GetGenericArguments().SelectMany(Parts).Append(t);
        return new[] { t };
    }
}
```

- [ ] **Step 4: Write the manifest**

Create `StateManifest.cs`:
```csharp
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>
/// What is NOT saved field by field, with the reason: the one list the field guard and the deep compare share (plan,
/// "What the deep compare ignores"). Edit it when the guard tells you to; every line carries why. A line naming a field or
/// type that no longer exists fails the guard, so the list cannot rot.
/// </summary>
internal static partial class StateManifest
{
    /// <summary>Whole types that never change in play (level data, classes, the AST), or are made anew by the constructors. Neither walked nor checked; the compare asks for the same object.</summary>
    public static readonly Dictionary<Type, string> Static = new();

    /// <summary>Static types compared by a key, because each world makes its own copy.</summary>
    public static readonly Dictionary<Type, Func<object, object>> StaticKeys = new();

    /// <summary>"Type.Field" neither saved nor compared: derived, closure wiring, caches, presentation, debug. The value is the reason.</summary>
    public static readonly Dictionary<string, string> Ignored = new();

    /// <summary>"Type.Field" saved outside the owner's VisitState (the allocation table, a constructor argument): the guard skips it, the compare still compares it.</summary>
    public static readonly Dictionary<string, string> SavedElsewhere = new();

    /// <summary>Owners whose tasks (5–8) have not come yet: skipped by guard and compare. Empty from Task 9 on (<c>Nothing_is_pending</c>).</summary>
    public static readonly Dictionary<Type, string> PendingTypes = new();

    /// <summary>"Type.Field" of a finished owner still waiting for a later task.</summary>
    public static readonly Dictionary<string, string> PendingFields = new();

    /// <summary>Immutable records and structs written by a codec: the method (in <see cref="Type"/> and name) must read every field.</summary>
    public static readonly Dictionary<Type, (Type Holder, string Method)> Values = new();

    /// <summary>Types without a VisitState of their own, saved inside another's: the guard looks in that owner's VisitState.</summary>
    public static readonly Dictionary<Type, Type> InlinedIn = new();

    /// <summary>
    /// "Type.Field" of hash-ordered collections (Dictionary, HashSet) the code only looks things up in or removes from (it
    /// never lets their order reach the simulation or a hash). Anything else must be a SortedDictionary at run time.
    /// </summary>
    public static readonly Dictionary<string, string> LookupOnly = new();

    /// <summary>The objects whose identity means nothing (the same event in several fields comes back as copies): compared by value.</summary>
    public static readonly HashSet<Type> CopiedByValue = new();

    /// <summary>Ghosts (a reference to someone who left the world) keep only these fields (plan, "The ghost rule"); the compare looks at no others.</summary>
    public static readonly Dictionary<Type, string[]> GhostFields = new();
}
```

Create `StateManifest.Lists.cs`, which the slice replaces:
```csharp
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

internal static partial class StateManifest
{
    static StateManifest() => PendingTypes[typeof(LevelWorld)] = "the slice: everything hangs off the world";
}
```

- [ ] **Step 5: Write the guard and the compare**

Create `FieldGuard.cs`:
```csharp
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>
/// The field guard (spec §8.2): every instance field of every owner of state is saved by its owner's <c>VisitState</c> or listed in
/// <see cref="StateManifest"/>. A problem reads <c>KIND Owner.Field (Type): what to do</c>, and <see cref="Report"/> is what the failing test prints.
/// </summary>
internal static class FieldGuard
{
    public static IReadOnlyList<string> Problems()
    {
        var problems = new List<string>();
        var owners = StateGraph.Owners();
        foreach (var type in owners.OrderBy(StateGraph.TypeName, StringComparer.Ordinal))
        {
            if (type.IsInterface || StateManifest.PendingTypes.ContainsKey(type)) continue;
            var fields = StateGraph.FieldsOf(type).Where(f => !typeof(Delegate).IsAssignableFrom(f.FieldType)).ToList();
            if (fields.Count == 0) continue;
            CheckOwner(type, fields, problems);
        }
        Stale(owners, problems);
        return problems;
    }

    /// <summary>One type's problems (the guard's own tests); <paramref name="codec"/> judges it as a value, without a line in the manifest.</summary>
    public static IReadOnlyList<string> ProblemsOf(Type type, (Type Holder, string Method)? codec = null)
    {
        var problems = new List<string>();
        CheckOwner(type, StateGraph.FieldsOf(type).Where(f => !typeof(Delegate).IsAssignableFrom(f.FieldType)).ToList(), problems, codec);
        return problems;
    }

    /// <summary>What the failing test prints: a headline, then one problem per line.</summary>
    public static string Report(IReadOnlyList<string> problems)
    {
        var text = new StringBuilder($"State field guard: {problems.Count} problem(s). See the plan's \"Field guard\" section.\n");
        foreach (string p in problems) text.Append("  ").Append(p).Append('\n');
        return text.ToString();
    }

    private static void CheckOwner(Type type, List<FieldInfo> fields, List<string> problems, (Type Holder, string Method)? codec = null)
    {
        string name = StateGraph.TypeName(type);
        codec ??= StateManifest.Values.TryGetValue(type, out var listed) ? listed : null;
        var entries = Entries(type, codec, out var host, out string howToAdd);
        if (entries.Count == 0)
        {
            problems.Add($"NO STATE {name}: {fields.Count} field(s) and no way to save them. Give it `void VisitState(IStateVisitor v)`, a codec in StateManifest.Values, a StateManifest.InlinedIn line, or StateManifest.Static.");
            return;
        }
        var (reads, writes) = IlScan.Touched(entries, m => Follow(m, type, host));
        bool value = codec is not null;
        foreach (var f in fields)
        {
            string key = StateGraph.Key(f);
            string shown = $"{key} ({Short(f.FieldType)})";
            if (StateManifest.Ignored.ContainsKey(key) || StateManifest.SavedElsewhere.ContainsKey(key) || StateManifest.PendingFields.ContainsKey(key)) continue;
            string field = StateGraph.FieldName(f);
            bool read = reads.Contains(f), written = writes.Contains(f);
            if (value ? !read : !read && !written)   // a codec's new X(...) writes every field through the constructor, so only a read counts
                problems.Add(value
                    ? $"UNSAVED {shown}: {howToAdd} never reads it, so a load loses it. Read it there and pass it to the constructor, or list it in StateManifest.Ignored or SavedElsewhere with a reason."
                    : $"UNSAVED {shown}: {howToAdd} neither reads nor writes it. Add `{field} = v.Int({field});` (the method for its type), or list it in StateManifest.Ignored or SavedElsewhere with a reason.");
            else if (!value && !f.IsInitOnly && !written)
                problems.Add($"NOT LOADED {shown}: {howToAdd} reads it but never assigns it, so a load loses it. Write `{field} = v.Int({field});`, not `v.Int({field});`.");
            if (HashOrdered(f.FieldType) && !StateManifest.LookupOnly.ContainsKey(key))
                problems.Add($"UNORDERED {shown}: its enumeration order depends on its history. Make it a SortedDictionary or SortedSet, or if the code only looks things up and removes, add it to StateManifest.LookupOnly with a reason.");
        }
    }

    private static List<MethodBase> Entries(Type type, (Type Holder, string Method)? value, out Type? host, out string how)
    {
        host = null;
        if (value is { } codec)
        {
            host = codec.Holder;
            how = $"the codec {codec.Holder.Name}.{codec.Method}";
            return codec.Holder.GetMethods(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(m => m.Name == codec.Method).Cast<MethodBase>().ToList();
        }
        var owner = StateManifest.InlinedIn.GetValueOrDefault(type) ?? type;
        host = owner;
        how = $"{StateGraph.TypeName(owner)}.VisitState";
        return owner.GetMethods(StateGraph.Declared).Where(m => m.Name == "VisitState").Cast<MethodBase>().ToList();
    }

    /// <summary>A VisitState's reach: its own type's methods and accessors, its nested types and lambdas, and the holder's helpers.</summary>
    private static bool Follow(MethodBase callee, Type owner, Type? host)
    {
        var declaring = callee.DeclaringType;
        if (declaring is null) return false;
        if (declaring.IsGenericType) declaring = declaring.GetGenericTypeDefinition();
        return Within(declaring, owner) || (host is not null && Within(declaring, host));
    }

    private static bool Within(Type t, Type outer)
    {
        for (var c = t; c is not null; c = c.DeclaringType)
            if (c == outer) return true;
        return false;
    }

    private static bool HashOrdered(Type t) =>
        t.IsGenericType && (t.GetGenericTypeDefinition() == typeof(Dictionary<,>) || t.GetGenericTypeDefinition() == typeof(HashSet<>));

    private static string Short(Type t) => t.IsGenericType
        ? $"{t.Name.Split('`')[0]}<{string.Join(",", t.GetGenericArguments().Select(Short))}>"
        : t.Name;

    private static void Stale(IReadOnlyCollection<Type> owners, List<string> problems)
    {
        var known = new HashSet<string>(owners.SelectMany(StateGraph.FieldsOf).Select(StateGraph.Key));
        foreach (var (list, keys) in new (string, IEnumerable<string>)[]
                 {
                     ("Ignored", StateManifest.Ignored.Keys), ("SavedElsewhere", StateManifest.SavedElsewhere.Keys),
                     ("PendingFields", StateManifest.PendingFields.Keys), ("LookupOnly", StateManifest.LookupOnly.Keys),
                 })
            problems.AddRange(StaleLines(list, keys, known));
    }

    /// <summary>One line per key of <paramref name="list"/> that names no known field.</summary>
    public static IEnumerable<string> StaleLines(string list, IEnumerable<string> keys, IReadOnlySet<string> known) =>
        keys.Where(k => !known.Contains(k) && !OwnerGone(k)).Select(k => $"STALE {k}: StateManifest.{list} names a field that does not exist. Remove the line.");

    /// <summary>A line about a type the walk stopped before (a pending owner's field) is not stale.</summary>
    private static bool OwnerGone(string key)
    {
        string typeName = key[..key.LastIndexOf('.')];
        return StateManifest.PendingTypes.Keys.Any(t => StateGraph.TypeName(t) == typeName);
    }
}
```

Create `DeepCompare.cs`:
```csharp
using System.Collections;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>
/// Compares two object graphs field by field (spec §8.1) and reports where they differ, as a path such as
/// <c>Combat._fighters[3].Controller._jumpBuffer: 2 != 0</c>. What it skips is <see cref="StateManifest"/>; floats compare by their
/// bits. Identity counts: where one side shares an object between two places (a shared generator), the other must too.
/// </summary>
internal sealed class DeepCompare
{
    private readonly List<string> _diffs = new();
    private readonly Dictionary<object, object> _seen = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<object> _ghosts = new(ReferenceEqualityComparer.Instance);
    private readonly int _limit;

    private DeepCompare(int limit) => _limit = limit;

    /// <summary>The differences, at most <paramref name="limit"/>; <paramref name="ghostsOfA"/> are objects of <paramref name="a"/>'s graph compared by their ghost fields only.</summary>
    public static IReadOnlyList<string> Diff(object a, object b, IEnumerable<object>? ghostsOfA = null, int limit = 20)
    {
        var compare = new DeepCompare(limit);
        foreach (var g in ghostsOfA ?? Array.Empty<object>()) compare._ghosts.Add(g);
        compare.Visit("", a, b, a.GetType());
        return compare._diffs;
    }

    private void Report(string path, string what)
    {
        if (_diffs.Count < _limit) _diffs.Add($"{(path.Length == 0 ? "(root)" : path)}: {what}");
    }

    private void Visit(string path, object? a, object? b, Type declared)
    {
        if (_diffs.Count >= _limit) return;
        if (a is null || b is null)
        {
            if (a is not null || b is not null) Report(path, $"{Show(a)} != {Show(b)}");
            return;
        }
        var type = a.GetType();
        if (type != b.GetType())
        {
            Report(path, $"{type.Name} != {b.GetType().Name}");
            return;
        }
        if (a is Delegate) return;
        if (a is float x)
        {
            if (BitConverter.SingleToInt32Bits(x) != BitConverter.SingleToInt32Bits((float)b)) Report(path, $"{x:R} != {(float)b:R}");
            return;
        }
        if (a is double dx)
        {
            if (BitConverter.DoubleToInt64Bits(dx) != BitConverter.DoubleToInt64Bits((double)b)) Report(path, $"{dx:R} != {(double)b:R}");
            return;
        }
        if (type.IsPrimitive || type.IsEnum || a is string || a is decimal)
        {
            if (!a.Equals(b)) Report(path, $"{Show(a)} != {Show(b)}");
            return;
        }
        if (StateManifest.StaticKeys.TryGetValue(type, out var key))
        {
            if (!key(a).Equals(key(b))) Report(path, $"{key(a)} != {key(b)}");
            return;
        }
        if (StateManifest.Static.ContainsKey(type))
        {
            if (!ReferenceEquals(a, b) && !a.Equals(b)) Report(path, $"a different {type.Name}");
            return;
        }
        if (!type.IsValueType)
        {
            if (ReferenceEquals(a, b)) return;
            if (!StateManifest.CopiedByValue.Contains(type))
            {
                if (_seen.TryGetValue(a, out var partner))
                {
                    if (!ReferenceEquals(partner, b)) Report(path, $"this {type.Name} is shared with another place on one side only");
                    return;
                }
                _seen[a] = b;
            }
        }
        if (a is IDictionary da)
        {
            Dictionaries(path, da, (IDictionary)b);
            return;
        }
        if (a is not string && a is IEnumerable ea && (type.IsArray || IsCollection(type)))
        {
            Sequences(path, ea, (IEnumerable)b, IsHashSet(type));
            return;
        }
        Fields(path, a, b, type);
    }

    private void Fields(string path, object a, object b, Type type)
    {
        if (StateManifest.PendingTypes.ContainsKey(type)) return;
        bool ghost = _ghosts.Contains(a);
        var only = ghost ? StateManifest.GhostFields[type] : null;
        for (var c = type; c is not null && c != typeof(object) && c != typeof(ValueType); c = c.BaseType)
            foreach (var f in c.GetFields(StateGraph.Declared))
            {
                string name = StateGraph.FieldName(f);
                if (only is not null && !only.Contains(name)) continue;
                if (StateGraph.Ours(c))
                {
                    string k = StateGraph.Key(f);
                    if (StateManifest.Ignored.ContainsKey(k) || StateManifest.PendingFields.ContainsKey(k)) continue;
                }
                Visit(path.Length == 0 ? name : $"{path}.{name}", f.GetValue(a), f.GetValue(b), f.FieldType);
            }
    }

    private void Sequences(string path, IEnumerable a, IEnumerable b, bool unordered)
    {
        var la = a.Cast<object?>().ToList();
        var lb = b.Cast<object?>().ToList();
        if (unordered)
        {
            la = la.OrderBy(SortKey, StringComparer.Ordinal).ToList();
            lb = lb.OrderBy(SortKey, StringComparer.Ordinal).ToList();
        }
        if (la.Count != lb.Count)
        {
            Report(path, $"{la.Count} items != {lb.Count} items");
            return;
        }
        for (int i = 0; i < la.Count; i++) Visit($"{path}[{i}]", la[i], lb[i], typeof(object));
    }

    private void Dictionaries(string path, IDictionary a, IDictionary b)
    {
        if (a.Count != b.Count) Report(path, $"{a.Count} entries != {b.Count} entries");
        var ka = a.Keys.Cast<object>().OrderBy(SortKey, StringComparer.Ordinal).ToList();
        var kb = b.Keys.Cast<object>().OrderBy(SortKey, StringComparer.Ordinal).ToList();
        for (int i = 0; i < Math.Min(ka.Count, kb.Count); i++)
        {
            string shown = SortKey(ka[i]);
            Visit($"{path}[{shown}].key", ka[i], kb[i], typeof(object));
            Visit($"{path}[{shown}]", a[ka[i]], b[kb[i]], typeof(object));
        }
    }

    /// <summary>What orders the entries of a dictionary or set for the comparison: an id where the key has one.</summary>
    private static string SortKey(object? key)
    {
        switch (key)
        {
            case null: return "";
            case int i: return i.ToString("D11");
        }
        foreach (string id in new[] { "Id", "Index" })
            if (key.GetType().GetProperty(id, BindingFlags.Public | BindingFlags.Instance)?.GetValue(key) is int n)
                return n.ToString("D11");
        return key.ToString() ?? "";
    }

    private static bool IsCollection(Type t) =>
        t.IsGenericType && t.GetGenericTypeDefinition() is var d && (d == typeof(List<>) || d == typeof(Queue<>) || IsHashSet(t) || d == typeof(SortedSet<>));

    private static bool IsHashSet(Type t) => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(HashSet<>);

    private static string Show(object? v) => v is null ? "null" : v.GetType().IsPrimitive || v is string || v.GetType().IsEnum ? v.ToString()! : v.GetType().Name;
}
```

- [ ] **Step 6: Run the tests**

Run: `unit --filter "FullyQualifiedName~DeepCompareTests|FullyQualifiedName~FieldGuardTests"`
Expected: 12 passed. `Every_field_of_every_state_owner_is_saved_or_listed` passes because the world is pending; say so in your report.

- [ ] **Step 7: Run everything, then commit**

```bash
unit
git add tests/OniNextgen.Formats.Tests/Saves/State/IlScan.cs tests/OniNextgen.Formats.Tests/Saves/State/StateGraph.cs \
  tests/OniNextgen.Formats.Tests/Saves/State/StateManifest.cs tests/OniNextgen.Formats.Tests/Saves/State/StateManifest.Lists.cs \
  tests/OniNextgen.Formats.Tests/Saves/State/FieldGuard.cs tests/OniNextgen.Formats.Tests/Saves/State/DeepCompare.cs \
  tests/OniNextgen.Formats.Tests/Saves/State/DeepCompareTests.cs tests/OniNextgen.Formats.Tests/Saves/State/FieldGuardTests.cs
git commit -m "Deep compare and field guard for saved state: paths to a difference, and no field unsaved or unexplained" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 3: Visitor, container, id tables, ghost rule, canonical dictionaries

**Files:**
- Create: `src/OniNextgen.Scripting/IScriptStateVisitor.cs`; in `src/OniNextgen.Simulation/Saves/`: `IStateVisitor.cs`, `StateVisit.cs`, `StateWriter.cs`, `StateReader.cs`, `StateHashVisitor.cs`, `StateTables.cs`, `Allocation.cs`, `Snapshot.cs`
- Test (create): `tests/OniNextgen.Formats.Tests/Saves/State/StateVisitTests.cs`, `SnapshotTests.cs`
- Modify: `src/OniNextgen.Scripting/ScriptEngine.cs` (`TaskById`); `src/OniNextgen.Simulation/Level/LevelWorld.cs` (`ILevelSystem.VisitState`); the word `partial` on `CombatWorld`, `Fighter`, `ScriptCharacters`, `WorldItem`, `Weapon`, `Particle`, `ParticleWorld`; the dictionaries: `Level/Consoles.cs`, `Level/CharacterOverrides.cs`, `MeleeEffects.cs`; the hash loops: `Nav/NavSystem.cs`, `Level/NeutralTalk.cs`, `Level/TextState.cs`

**Interfaces:**
- Consumes: `SimRandom` (Task 1).
- Produces: everything in "The visitor API" above, plus:
  - `StateTables(LevelWorld world)`: `World`; `FighterById`, `ItemById`, `ParticleById`, `CharacterByIndex`; `PlaceOf<T>(IReadOnlyList<T>, T)`; `AnimationPlace`, `AnimationAt`; `Ghosts`; `internal Note(...)`, `Rows(IStateVisitor)`, `MakeBrains()`.
  - `Snapshot` with `FormatVersion`, `GameVersion`, `Level`, `Edition`, `Tick`, `Sections`, `Section(tag)`, `DifferingSections(other)`, `ToBytes()`, `static Parse(byte[])`.
  - `SnapshotException` (Scripting), `SnapshotVersionException : SnapshotException` (Simulation).
  - `ILevelSystem` gains `void VisitState(IStateVisitor v) { }`.
  - `CombatWorld.Allocate(id, setup, controllerSeed, maxHealth, inWorld)`, `CombatWorld.AllocateItem(id, weapon, powerUp)`, `Fighter.Ghost(team, health, position, facing)`, `ScriptCharacters.AdoptRow(character)`, `WorldItem.Ghost(id, powerUp, position)`, `Weapon.Allocate(v, w)`, `Particle.Ghost(id, cls, position, offset, attractor)`, `ParticleWorld.Allocate(id, cls, slot)`.

- [ ] **Step 1: Write the failing tests**

Create `StateVisitTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>Plan Task 3: the writer, reader and hash agree, floats keep their bits, dictionaries have one order whatever their history.</summary>
public class StateVisitTests
{
    private static StateTables Tables() => new(LevelWorlds.World(LevelWorlds.Data()));

    private static T Round<T>(T value, Func<IStateVisitor, T, T> item)
    {
        var tables = Tables();
        var w = new StateWriter(tables);
        item(w, value);
        var r = new StateReader(w.ToArray(), tables);
        var back = item(r, default!);
        Assert.True(r.AtEnd);
        return back;
    }

    [Fact]
    public void Primitives_come_back()
    {
        Assert.True(Round(true, static (v, x) => v.Bool(x)));
        Assert.Equal(-7, Round(-7, static (v, x) => v.Int(x)));
        Assert.Equal(0xDEADBEEF, Round(0xDEADBEEF, static (v, x) => v.UInt(x)));
        Assert.Equal("Коноко", Round<string?>("Коноко", static (v, x) => v.Str(x)));
        Assert.Null(Round<string?>(null, static (v, x) => v.Str(x)));
        Assert.Equal("", Round<string?>("", static (v, x) => v.Str(x)));
        Assert.Equal(new Vector3(1, -2, 3), Round(new Vector3(1, -2, 3), static (v, x) => v.Vec3(x)));
        Assert.Equal(new Quaternion(1, 2, 3, 4), Round(new Quaternion(1, 2, 3, 4), static (v, x) => v.Quat(x)));
        Assert.Equal(Matrix4x4.CreateRotationY(1), Round(Matrix4x4.CreateRotationY(1), static (v, x) => v.Mat4(x)));
        Assert.Equal(BslValue.Of("x"), Round(BslValue.Of("x"), static (v, x) => v.Bsl(x)));
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(-0f)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(1e-45f)]
    public void Floats_keep_their_bits(float value)
    {
        float back = Round(value, static (v, x) => v.Float(x));
        Assert.Equal(BitConverter.SingleToInt32Bits(value), BitConverter.SingleToInt32Bits(back));
    }

    private enum Small : byte { A, B = 200 }

    private enum Medium : ushort { A, B = 60000 }

    [Flags]
    private enum Wide : uint { A = 1, B = 0x80000000 }

    [Fact]
    public void Enums_of_every_width_come_back()
    {
        Assert.Equal(Small.B, Round(Small.B, static (v, x) => v.Enum(x)));
        Assert.Equal(Medium.B, Round(Medium.B, static (v, x) => v.Enum(x)));
        Assert.Equal(Wide.A | Wide.B, Round(Wide.A | Wide.B, static (v, x) => v.Enum(x)));
    }

    [Fact]
    public void Nullable_values_come_back()
    {
        Assert.Null(Round<int?>(null, static (v, x) => v.OptInt(x)));
        Assert.Equal(5, Round<int?>(5, static (v, x) => v.OptInt(x)));
        Assert.Equal(new Vector3(1), Round<Vector3?>(new Vector3(1), static (v, x) => v.OptVec3(x)));
        Assert.Equal(Small.B, Round<Small?>(Small.B, static (v, x) => v.OptEnum(x)));
    }

    /// <summary>The trap of the audit: a removal leaves a hole the next insert takes, so the same contents enumerate differently.</summary>
    [Fact]
    public void A_dictionary_gives_the_same_bytes_whatever_its_history()
    {
        var plain = new Dictionary<int, int> { [1] = 10, [2] = 20, [3] = 30 };
        var holed = new Dictionary<int, int> { [1] = 10, [9] = 90, [2] = 20 };
        holed.Remove(9);
        holed[3] = 30;
        var other = new Dictionary<int, int> { [3] = 30, [8] = 80, [2] = 20, [1] = 10 };
        other.Remove(8);
        Assert.NotEqual(plain.Keys.ToArray(), other.Keys.ToArray());
        byte[] Bytes(Dictionary<int, int> map)
        {
            var w = new StateWriter(Tables());
            w.Map(map, static (s, k) => s.Int(k), static (s, x) => s.Int(x), StateOrder.Ints);
            return w.ToArray();
        }
        Assert.Equal(Bytes(plain), Bytes(holed));
        Assert.Equal(Bytes(plain), Bytes(other));
    }

    [Fact]
    public void A_short_or_lying_section_is_a_snapshot_error()
    {
        var tables = Tables();
        Assert.Throws<SnapshotException>(() => new StateReader(new byte[2], tables).Int(0));
        var w = new StateWriter(tables);
        w.Count(1000);
        Assert.Throws<SnapshotException>(() => new StateReader(w.ToArray(), tables).Count(0));
        var array = new float[3];
        var shorter = new StateWriter(tables);
        shorter.Floats(new float[2]);
        Assert.Throws<SnapshotException>(() => new StateReader(shorter.ToArray(), tables).Floats(array));
    }

    [Fact]
    public void A_plain_Random_refuses_to_be_saved()
    {
        Assert.Throws<SnapshotException>(() => new StateWriter(Tables()).Rng(new Random(1)));
    }

    [Fact]
    public void A_generator_continues_its_sequence_after_a_load()
    {
        var a = new SimRandom(5);
        for (int i = 0; i < 100; i++) a.Next();
        var tables = Tables();
        var w = new StateWriter(tables);
        w.Rng(a);
        var b = new SimRandom(1);
        new StateReader(w.ToArray(), tables).Rng(b);
        for (int i = 0; i < 1000; i++) Assert.Equal(a.Next(), b.Next());
    }

    /// <summary>The ghost rule (plan): a reference to someone who left comes back as a stand-in outside the world.</summary>
    [Fact]
    public void Ghost_rows_make_a_stand_in_outside_the_world()
    {
        var data = LevelWorlds.Data();
        var world = LevelWorlds.World(data);
        world.Start();
        var gone = world.Combat.Spawn(data.Setups[LevelWorlds.PlayerClass], new Vector3(50, 0, 0), 0, IdleBrain.Instance, team: 3);
        gone.SetHealth(41);
        world.Combat.Remove(gone);
        var tables = new StateTables(world);
        var body = new StateWriter(tables);
        body.Fighter(gone);
        body.Fighter(world.Player);
        body.Fighter(null);
        var rows = new StateWriter(tables);
        tables.Rows(rows);
        var fresh = LevelWorlds.World(data);
        var back = new StateTables(fresh);
        back.Rows(new StateReader(rows.ToArray(), back));
        var reader = new StateReader(body.ToArray(), back);
        var ghost = reader.Fighter(null)!;
        Assert.Equal(gone.Id, ghost.Id);
        Assert.Equal(3, ghost.Team);
        Assert.Equal(41, ghost.Health);
        Assert.Equal(gone.Position, ghost.Position);
        Assert.DoesNotContain(ghost, fresh.Combat.Fighters);
        Assert.Contains(reader.Fighter(null)!, fresh.Combat.Fighters);
        Assert.Null(reader.Fighter(null));
    }

    [Fact]
    public void A_reference_to_an_id_the_rows_do_not_have_is_a_snapshot_error()
    {
        var w = new StateWriter(Tables());
        w.Int(77);
        var tables = Tables();
        Assert.Throws<SnapshotException>(() => new StateReader(w.ToArray(), tables).Fighter(null));
    }

    /// <summary>Review Focus 5: a number only means something over the same data.</summary>
    [Fact]
    public void Data_of_another_shape_is_refused_as_an_older_version()
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void) { }" }));
        world.Start();
        var tables = new StateTables(world);
        var rows = new StateWriter(tables);
        tables.Rows(rows);
        var other = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void) { sleep 1; sleep 2; }" }));
        var back = new StateTables(other);
        Assert.Throws<SnapshotVersionException>(() => back.Rows(new StateReader(rows.ToArray(), back)));
    }

    [Fact]
    public void A_fighter_with_a_sparring_brain_cannot_be_saved()
    {
        var data = LevelWorlds.Data();
        var world = LevelWorlds.World(data);
        world.Start();
        world.Combat.Spawn(data.Setups[LevelWorlds.PlayerClass], new Vector3(50, 0, 0), 0, new SparringBrain(new SparringSettings()));
        var tables = new StateTables(world);
        Assert.Throws<SnapshotException>(() => tables.Rows(new StateWriter(tables)));
    }

    [Fact]
    public void Two_hashers_agree_on_the_same_values_and_part_on_different_ones()
    {
        var tables = Tables();
        var one = new StateHashVisitor(tables);
        var two = new StateHashVisitor(tables);
        one.Int(1);
        two.Int(1);
        Assert.Equal(one.Value, two.Value);
        two.Int(2);
        Assert.NotEqual(one.Value, two.Value);
    }
}
```

Create `SnapshotTests.cs`:
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>Spec §4.4: the container keeps its sections, refuses damage and tells an old format from a broken file.</summary>
public class SnapshotTests
{
    private static Snapshot Sample() => new()
    {
        GameVersion = "v0.1.0 (test)", Level = 8, Edition = DataEdition.AnniversaryEdition, Tick = 1234,
        Sections = new[] { ("ROWS", new byte[] { 1, 2, 3 }), ("HOST", Array.Empty<byte>()) },
    };

    [Fact]
    public void A_file_reads_back_as_it_was()
    {
        byte[] file = Sample().ToBytes();
        var back = Snapshot.Parse(file);
        Assert.Equal(("v0.1.0 (test)", 8, DataEdition.AnniversaryEdition, 1234), (back.GameVersion, back.Level, back.Edition, back.Tick));
        Assert.Equal(new byte[] { 1, 2, 3 }, back.Section("ROWS"));
        Assert.Equal(file, back.ToBytes());
    }

    [Fact]
    public void Damage_is_refused()
    {
        byte[] good = Sample().ToBytes();
        for (int at = 0; at < good.Length; at++)
        {
            if (at is >= 8 and < 12) continue;   // the version field has its own answer, below
            var flipped = (byte[])good.Clone();
            flipped[at] ^= 0x40;
            Assert.Throws<SnapshotException>(() => Snapshot.Parse(flipped));
        }
        for (int length = 0; length < good.Length; length++)
            Assert.Throws<SnapshotException>(() => Snapshot.Parse(good[..length]));
    }

    [Fact]
    public void Another_format_version_is_told_apart_from_damage()
    {
        byte[] file = Sample().ToBytes();
        BitConverter.TryWriteBytes(file.AsSpan(8), Snapshot.FormatVersion + 1);
        Assert.Throws<SnapshotVersionException>(() => Snapshot.Parse(file));
    }

    [Fact]
    public void A_missing_section_is_refused()
    {
        Assert.Throws<SnapshotException>(() => Sample().Section("NOPE"));
    }

    [Fact]
    public void Two_snapshots_name_the_sections_where_they_differ()
    {
        var other = new Snapshot
        {
            GameVersion = "v0.1.0 (test)", Level = 8, Edition = DataEdition.AnniversaryEdition, Tick = 1234,
            Sections = new[] { ("ROWS", new byte[] { 1, 2, 4 }), ("HOST", Array.Empty<byte>()) },
        };
        Assert.Equal(new[] { "ROWS" }, Sample().DifferingSections(other));
    }
}
```

- [ ] **Step 2: Run them to verify they fail**

Run: `unit --filter "FullyQualifiedName~StateVisitTests|FullyQualifiedName~SnapshotTests"`
Expected: build errors, `StateTables`, `StateWriter`, `Snapshot` not found.

- [ ] **Step 3: The value half of the visitor, in Scripting**

Create `src/OniNextgen.Scripting/IScriptStateVisitor.cs`:
```csharp
namespace OniNextgen.Scripting;

/// <summary>
/// One walk over state, for saving, loading and the strict hash alike (mid-level saves spec §4.1). Each method takes the
/// current value and returns the value to keep: a writer or hasher returns what it was given, a reader what the snapshot
/// holds, so <c>_ticks = v.Int(_ticks);</c> is the whole of saving and loading that field, for fields and properties alike.
/// This part is what the script engine needs; the simulation's <c>IStateVisitor</c> extends it with references.
/// </summary>
public interface IScriptStateVisitor
{
    /// <summary>True in the reader: the values passed in mean nothing and nothing may be dereferenced from them.</summary>
    bool Loading { get; }

    bool Bool(bool value);
    int Int(int value);
    uint UInt(uint value);

    /// <summary>By its bits: NaN and −0 come back as they went in.</summary>
    float Float(float value);

    /// <summary>Null stays null.</summary>
    string? Str(string? value);

    /// <summary>A collection's length; the reader refuses a negative one or one longer than the bytes left.</summary>
    int Count(int count);
}

/// <summary>A snapshot that cannot be read into this world: a broken file, or one made by other data or code.</summary>
public class SnapshotException(string message) : Exception(message);

public static class ScriptStateVisit
{
    public static BslValue Bsl(this IScriptStateVisitor v, BslValue value)
    {
        var type = (BslType)v.Int((int)value.Type);
        int i = v.Int(value.Int);
        float f = v.Float(value.Float);
        string? s = v.Str(value.String);
        return new BslValue(type, i, f, s);
    }

    public static SourcePos Pos(this IScriptStateVisitor v, SourcePos value)
    {
        string file = v.Str(value.File) ?? "";
        return new SourcePos(file, v.Int(value.Line));
    }

    /// <summary>
    /// A string-keyed map in ordinal key order. The reader adds to the map as it is (after <see cref="Dictionary{TKey,TValue}.Clear"/>).
    /// Use only for maps the code looks up and never enumerates (the rule in the plan's "Canonical dictionary order").
    /// </summary>
    public static void BslMap(this IScriptStateVisitor v, Dictionary<string, BslValue> map)
    {
        int count = v.Count(map.Count);
        if (v.Loading)
        {
            map.Clear();
            for (int i = 0; i < count; i++)
            {
                string key = v.Str(null) ?? throw new SnapshotException("a null variable name");
                map[key] = v.Bsl(default);
            }
            return;
        }
        foreach (var (key, value) in map.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            v.Str(key);
            v.Bsl(value);
        }
    }
}
```

In `src/OniNextgen.Scripting/ScriptEngine.cs`, before the `Start` method's summary, add:
```csharp
    /// <summary>The kept task with this id (a reference saved as a number); null for 0 or when it no longer runs.</summary>
    public ScriptTask? TaskById(int id) => id == 0 ? null : _slots.FirstOrDefault(t => t?.Id == id);
```

- [ ] **Step 4: The visitor and its three implementations**

Create `src/OniNextgen.Simulation/Saves/IStateVisitor.cs`:
```csharp
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// The visitor every owner of state takes (mid-level saves spec §4.1). Implementations: <see cref="StateWriter"/>,
/// <see cref="StateReader"/>, <see cref="StateHashVisitor"/>. References go by id through <see cref="Tables"/>; the plan's
/// ghost rule covers someone who has left the world. The composite values are in <see cref="StateVisit"/>.
/// </summary>
public interface IStateVisitor : IScriptStateVisitor
{
    /// <summary>The world's id tables and static lookups (doors, classes, animations).</summary>
    StateTables Tables { get; }

    Fighter? Fighter(Fighter? fighter);
    WorldItem? Item(WorldItem? item);
    Particle? Particle(Particle? particle);
    ScriptCharacter? Character(ScriptCharacter? character);

    /// <summary>A kept task by id; a task no longer alive reads back as null.</summary>
    ScriptTask? Task(ScriptTask? task);

    /// <summary>Any fighter's animation, base, overlay or script, by its place in <see cref="StateTables"/>.</summary>
    MoveAnimation? Animation(MoveAnimation? animation);

    /// <summary>A generator's whole state, in place. A plain <see cref="Random"/> here is a bug: a construction site was missed.</summary>
    void Rng(Random random);
}
```

Create `StateVisit.cs`:
```csharp
using System.Numerics;
using System.Runtime.CompilerServices;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>Composite values, built on the visitor's primitives, so the three visitors cannot disagree about them.</summary>
public static class StateVisit
{
    public static Vector2 Vec2(this IScriptStateVisitor v, Vector2 value)
    {
        float x = v.Float(value.X);
        return new Vector2(x, v.Float(value.Y));
    }

    public static Vector3 Vec3(this IScriptStateVisitor v, Vector3 value)
    {
        float x = v.Float(value.X), y = v.Float(value.Y);
        return new Vector3(x, y, v.Float(value.Z));
    }

    public static Quaternion Quat(this IScriptStateVisitor v, Quaternion value)
    {
        float x = v.Float(value.X), y = v.Float(value.Y), z = v.Float(value.Z);
        return new Quaternion(x, y, z, v.Float(value.W));
    }

    public static Matrix4x4 Mat4(this IScriptStateVisitor v, Matrix4x4 m)
    {
        var r = new Matrix4x4();
        r.M11 = v.Float(m.M11); r.M12 = v.Float(m.M12); r.M13 = v.Float(m.M13); r.M14 = v.Float(m.M14);
        r.M21 = v.Float(m.M21); r.M22 = v.Float(m.M22); r.M23 = v.Float(m.M23); r.M24 = v.Float(m.M24);
        r.M31 = v.Float(m.M31); r.M32 = v.Float(m.M32); r.M33 = v.Float(m.M33); r.M34 = v.Float(m.M34);
        r.M41 = v.Float(m.M41); r.M42 = v.Float(m.M42); r.M43 = v.Float(m.M43); r.M44 = v.Float(m.M44);
        return r;
    }

    /// <summary>Any enum of up to 32 bits.</summary>
    public static T Enum<T>(this IScriptStateVisitor v, T value) where T : struct, Enum
    {
        int raw = Unsafe.SizeOf<T>() switch
        {
            1 => Unsafe.As<T, byte>(ref value),
            2 => Unsafe.As<T, ushort>(ref value),
            4 => Unsafe.As<T, int>(ref value),
            _ => throw new NotSupportedException($"{typeof(T).Name} is wider than 32 bits"),
        };
        raw = v.Int(raw);
        switch (Unsafe.SizeOf<T>())
        {
            case 1:
                byte b = (byte)raw;
                return Unsafe.As<byte, T>(ref b);
            case 2:
                ushort s = (ushort)raw;
                return Unsafe.As<ushort, T>(ref s);
            default:
                return Unsafe.As<int, T>(ref raw);
        }
    }

    /// <summary>A nullable value through its codec: a presence flag, then the value. The codec gets <c>default</c> in the reader.</summary>
    public static T? Opt<T>(this IStateVisitor v, T? value, Func<IStateVisitor, T, T> item) where T : struct =>
        v.Bool(value.HasValue) ? item(v, value.GetValueOrDefault()) : null;

    public static int? OptInt(this IScriptStateVisitor v, int? value) => v.Bool(value.HasValue) ? v.Int(value.GetValueOrDefault()) : null;
    public static float? OptFloat(this IScriptStateVisitor v, float? value) => v.Bool(value.HasValue) ? v.Float(value.GetValueOrDefault()) : null;
    public static Vector2? OptVec2(this IScriptStateVisitor v, Vector2? value) => v.Bool(value.HasValue) ? v.Vec2(value.GetValueOrDefault()) : null;
    public static Vector3? OptVec3(this IScriptStateVisitor v, Vector3? value) => v.Bool(value.HasValue) ? v.Vec3(value.GetValueOrDefault()) : null;
    public static T? OptEnum<T>(this IScriptStateVisitor v, T? value) where T : struct, Enum => v.Bool(value.HasValue) ? v.Enum(value.GetValueOrDefault()) : null;

    /// <summary>A nullable object through its codec. In the reader the codec gets null and makes it.</summary>
    public static T? Ref<T>(this IStateVisitor v, T? value, Func<IStateVisitor, T?, T> item) where T : class =>
        v.Bool(value is not null) ? item(v, value) : null;

    /// <summary>A list in its order: the reader clears it and adds. The item codec gets <c>default</c> in the reader.</summary>
    public static void List<T>(this IStateVisitor v, List<T> list, Func<IStateVisitor, T, T> item)
    {
        int count = v.Count(list.Count);
        if (v.Loading) list.Clear();
        for (int i = 0; i < count; i++)
        {
            var value = item(v, v.Loading ? default! : list[i]);
            if (v.Loading) list.Add(value);
        }
    }

    public static void Queue<T>(this IStateVisitor v, Queue<T> queue, Func<IStateVisitor, T, T> item)
    {
        int count = v.Count(queue.Count);
        if (v.Loading)
        {
            queue.Clear();
            for (int i = 0; i < count; i++) queue.Enqueue(item(v, default!));
            return;
        }
        foreach (var value in queue) item(v, value);
    }

    /// <summary>
    /// A dictionary in the canonical order <paramref name="order"/> (plan, "Canonical dictionary order"): the bytes do not
    /// depend on its history. The reader clears it and adds in that order.
    /// </summary>
    public static void Map<K, V>(this IStateVisitor v, IDictionary<K, V> map, Func<IStateVisitor, K, K> key, Func<IStateVisitor, V, V> value, IComparer<K> order)
        where K : notnull
    {
        int count = v.Count(map.Count);
        if (v.Loading)
        {
            map.Clear();
            for (int i = 0; i < count; i++)
            {
                var k = key(v, default!);
                map[k] = value(v, default!);
            }
            return;
        }
        foreach (var (k, val) in map.OrderBy(e => e.Key, order))
        {
            key(v, k);
            value(v, val);
        }
    }

    /// <summary>A set in the canonical order, as <see cref="Map"/>.</summary>
    public static void Set<T>(this IStateVisitor v, ISet<T> set, Func<IStateVisitor, T, T> item, IComparer<T> order)
    {
        int count = v.Count(set.Count);
        if (v.Loading)
        {
            set.Clear();
            for (int i = 0; i < count; i++) set.Add(item(v, default!));
            return;
        }
        foreach (var value in set.OrderBy(x => x, order)) item(v, value);
    }

    /// <summary>An array whose length the constructor fixed: the reader refuses another length.</summary>
    public static void Floats(this IScriptStateVisitor v, float[] values)
    {
        v.Length(values.Length);
        for (int i = 0; i < values.Length; i++) values[i] = v.Float(values[i]);
    }

    public static void UInts(this IScriptStateVisitor v, uint[] values)
    {
        v.Length(values.Length);
        for (int i = 0; i < values.Length; i++) values[i] = v.UInt(values[i]);
    }

    public static void Ints(this IScriptStateVisitor v, int[] values)
    {
        v.Length(values.Length);
        for (int i = 0; i < values.Length; i++) values[i] = v.Int(values[i]);
    }

    public static void Bools(this IScriptStateVisitor v, bool[] values)
    {
        v.Length(values.Length);
        for (int i = 0; i < values.Length; i++) values[i] = v.Bool(values[i]);
    }

    private static void Length(this IScriptStateVisitor v, int length)
    {
        int stored = v.Count(length);
        if (stored != length) throw new SnapshotException($"an array of {stored} for one of {length}");
    }

    public static PieceKey Piece(this IScriptStateVisitor v, PieceKey key)
    {
        var kind = v.Enum(key.Kind);
        return new PieceKey(kind, v.Int(key.Id));
    }

    // ---- Static data by name or place. A name the level lacks refuses the snapshot. ----

    public static ParticleClass ParticleClass(this IStateVisitor v, ParticleClass? c)
    {
        string name = v.Str(c?.Name) ?? "";
        return c ?? v.Tables.World.Combat.Particles.Library.Find(name) ?? throw new SnapshotException($"no particle class '{name}'");
    }

    public static WeaponClass WeaponClass(this IStateVisitor v, WeaponClass? c)
    {
        string name = v.Str(c?.Name) ?? "";
        return c ?? v.Tables.World.Data.Armory.Find(name) ?? throw new SnapshotException($"no weapon class '{name}'");
    }

    public static DoorState? Door(this IStateVisitor v, DoorState? door)
    {
        var all = v.Tables.World.Doors.All;
        int at = v.Int(door is null ? -1 : v.Tables.PlaceOf(all, door));
        return at < 0 ? null : all[at];
    }

    public static ConsoleState? Console(this IStateVisitor v, ConsoleState? console)
    {
        var all = v.Tables.World.Consoles.All;
        int at = v.Int(console is null ? -1 : v.Tables.PlaceOf(all, console));
        return at < 0 ? null : all[at];
    }
}

/// <summary>The canonical orders of keys: by the id they already have, never by reference or hash.</summary>
public static class StateOrder
{
    public static readonly IComparer<Fighter> Fighters = Comparer<Fighter>.Create((a, b) => a.Id.CompareTo(b.Id));
    public static readonly IComparer<WorldItem> Items = Comparer<WorldItem>.Create((a, b) => a.Id.CompareTo(b.Id));
    public static readonly IComparer<ScriptCharacter> Characters = Comparer<ScriptCharacter>.Create((a, b) => a.Index.CompareTo(b.Index));
    public static readonly IComparer<int> Ints = Comparer<int>.Default;
    public static readonly IComparer<string> Strings = StringComparer.Ordinal;
    public static readonly IComparer<PieceKey> Pieces = Comparer<PieceKey>.Create((a, b) =>
        a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Id.CompareTo(b.Id));
}
```

Create `StateWriter.cs`:
```csharp
using System.Buffers.Binary;
using System.Text;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>Writes state to bytes: little-endian, floats by their bits, references by id (0 or −1: none).</summary>
public sealed class StateWriter(StateTables tables) : IStateVisitor
{
    private byte[] _bytes = new byte[4096];
    private int _length;

    public bool Loading => false;
    public StateTables Tables { get; } = tables;

    public byte[] ToArray() => _bytes.AsSpan(0, _length).ToArray();

    private Span<byte> Take(int count)
    {
        if (_length + count > _bytes.Length) Array.Resize(ref _bytes, Math.Max(_bytes.Length * 2, _length + count));
        var span = _bytes.AsSpan(_length, count);
        _length += count;
        return span;
    }

    public bool Bool(bool value)
    {
        Take(1)[0] = value ? (byte)1 : (byte)0;
        return value;
    }

    public int Int(int value)
    {
        BinaryPrimitives.WriteInt32LittleEndian(Take(4), value);
        return value;
    }

    public uint UInt(uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(Take(4), value);
        return value;
    }

    public float Float(float value)
    {
        BinaryPrimitives.WriteInt32LittleEndian(Take(4), BitConverter.SingleToInt32Bits(value));
        return value;
    }

    public string? Str(string? value)
    {
        if (value is null)
        {
            Int(-1);
            return null;
        }
        int count = Encoding.UTF8.GetByteCount(value);
        Int(count);
        Encoding.UTF8.GetBytes(value, Take(count));
        return value;
    }

    public int Count(int count) => Int(count);

    public Fighter? Fighter(Fighter? fighter)
    {
        if (fighter is not null) Tables.Note(fighter);
        Int(fighter?.Id ?? 0);
        return fighter;
    }

    public WorldItem? Item(WorldItem? item)
    {
        if (item is not null) Tables.Note(item);
        Int(item?.Id ?? 0);
        return item;
    }

    public Particle? Particle(Particle? particle)
    {
        if (particle is not null) Tables.Note(particle);
        Int(particle?.Id ?? 0);
        return particle;
    }

    public ScriptCharacter? Character(ScriptCharacter? character)
    {
        if (character is not null) Tables.Note(character);
        Int(character?.Index ?? -1);
        return character;
    }

    public ScriptTask? Task(ScriptTask? task)
    {
        Int(task is { Alive: true } ? task.Id : 0);
        return task;
    }

    public MoveAnimation? Animation(MoveAnimation? animation)
    {
        Int(animation is null ? -1 : Tables.AnimationPlace(animation));
        return animation;
    }

    public void Rng(Random random)
    {
        var r = random as SimRandom ?? throw new SnapshotException("a plain Random in the simulation: its state cannot be saved");
        foreach (int word in r.SeedArray) Int(word);
        Int(r.Inext);
        Int(r.Inextp);
    }
}
```

Create `StateReader.cs`:
```csharp
using System.Buffers.Binary;
using System.Text;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>Reads what <see cref="StateWriter"/> wrote; running out of bytes or a bad length is a <see cref="SnapshotException"/>.</summary>
public sealed class StateReader(byte[] bytes, StateTables tables) : IStateVisitor
{
    private int _at;

    public bool Loading => true;
    public StateTables Tables { get; } = tables;

    /// <summary>Every byte was read (the sections know their ends: a reader that stops early is a code bug).</summary>
    public bool AtEnd => _at == bytes.Length;

    private ReadOnlySpan<byte> Take(int count)
    {
        if (count < 0 || _at + count > bytes.Length) throw new SnapshotException($"the snapshot ends early ({count} bytes wanted at {_at} of {bytes.Length})");
        var span = bytes.AsSpan(_at, count);
        _at += count;
        return span;
    }

    public bool Bool(bool value) => Take(1)[0] != 0;
    public int Int(int value) => BinaryPrimitives.ReadInt32LittleEndian(Take(4));
    public uint UInt(uint value) => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
    public float Float(float value) => BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(Take(4)));

    public string? Str(string? value)
    {
        int count = Int(0);
        return count < 0 ? null : Encoding.UTF8.GetString(Take(count));
    }

    public int Count(int count)
    {
        int stored = Int(0);
        if (stored < 0 || stored > bytes.Length - _at) throw new SnapshotException($"a length of {stored} with {bytes.Length - _at} bytes left");
        return stored;
    }

    public Fighter? Fighter(Fighter? fighter) => Tables.FighterById(Int(0));
    public WorldItem? Item(WorldItem? item) => Tables.ItemById(Int(0));
    public Particle? Particle(Particle? particle) => Tables.ParticleById(Int(0));
    public ScriptCharacter? Character(ScriptCharacter? character) => Tables.CharacterByIndex(Int(0));
    public ScriptTask? Task(ScriptTask? task) => Tables.World.Scripts.TaskById(Int(0));

    public MoveAnimation? Animation(MoveAnimation? animation)
    {
        int place = Int(0);
        return place < 0 ? null : Tables.AnimationAt(place);
    }

    public void Rng(Random random)
    {
        var r = random as SimRandom ?? throw new SnapshotException("a plain Random in the simulation: its state cannot be loaded");
        var words = r.SeedArray;
        for (int i = 0; i < words.Length; i++) words[i] = Int(0);
        r.Inext = Int(0);
        r.Inextp = Int(0);
    }
}
```

Create `StateHashVisitor.cs`:
```csharp
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// The strict hash (<see cref="LevelWorld.FullHash"/>, spec §4.1): the same walk as saving, into a 64-bit FNV-1a. Unlike
/// <see cref="LevelWorld.StateHash"/> it misses nothing a save would keep.
/// </summary>
public sealed class StateHashVisitor(StateTables tables) : IStateVisitor
{
    private readonly StateHasher _hash = new();

    public bool Loading => false;
    public StateTables Tables { get; } = tables;
    public ulong Value => _hash.Value;

    public bool Bool(bool value)
    {
        _hash.Add(value ? 1 : 0);
        return value;
    }

    public int Int(int value)
    {
        _hash.Add(value);
        return value;
    }

    public uint UInt(uint value)
    {
        _hash.Add(unchecked((int)value));
        return value;
    }

    public float Float(float value)
    {
        _hash.Add(value);
        return value;
    }

    public string? Str(string? value)
    {
        _hash.Add(value);
        return value;
    }

    public int Count(int count) => Int(count);

    public Fighter? Fighter(Fighter? fighter)
    {
        if (fighter is not null) Tables.Note(fighter);
        _hash.Add(fighter?.Id ?? 0);
        return fighter;
    }

    public WorldItem? Item(WorldItem? item)
    {
        if (item is not null) Tables.Note(item);
        _hash.Add(item?.Id ?? 0);
        return item;
    }

    public Particle? Particle(Particle? particle)
    {
        if (particle is not null) Tables.Note(particle);
        _hash.Add(particle?.Id ?? 0);
        return particle;
    }

    public ScriptCharacter? Character(ScriptCharacter? character)
    {
        if (character is not null) Tables.Note(character);
        _hash.Add(character?.Index ?? -1);
        return character;
    }

    public ScriptTask? Task(ScriptTask? task)
    {
        _hash.Add(task is { Alive: true } ? task.Id : 0);
        return task;
    }

    public MoveAnimation? Animation(MoveAnimation? animation)
    {
        _hash.Add(animation?.Name);
        return animation;
    }

    public void Rng(Random random)
    {
        var r = random as SimRandom ?? throw new SnapshotException("a plain Random in the simulation");
        foreach (int word in r.SeedArray) _hash.Add(word);
        _hash.Add(r.Inext);
        _hash.Add(r.Inextp);
    }
}
```

- [ ] **Step 5: The tables, the ghost rule and allocation**

Create `StateTables.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// One save's or load's identity tables (plan, "The ghost rule"): every fighter, item, particle and script character by
/// id, the living ones and the ghosts: someone a saved reference still names after they left the world. A ghost keeps its
/// id and the few fields the code reads from such a reference, and stays out of every list of the world.
/// <see cref="Rows"/> is written first in a file and read first, so everything exists before anything links to it.
/// </summary>
public sealed class StateTables(LevelWorld world)
{
    private const int BrainIdle = 0, BrainPlayer = 1, BrainScripted = 2;

    private readonly Dictionary<int, Fighter> _fighters = new();
    private readonly Dictionary<int, WorldItem> _items = new();
    private readonly Dictionary<int, Particle> _particles = new();
    private readonly Dictionary<int, ScriptCharacter> _characters = new();
    private readonly SortedDictionary<int, Fighter> _ghostFighters = new();
    private readonly SortedDictionary<int, WorldItem> _ghostItems = new();
    private readonly SortedDictionary<int, Particle> _ghostParticles = new();
    private readonly SortedDictionary<int, ScriptCharacter> _ghostCharacters = new();

    // The living, as sets: a particle world's references are noted thousands of times per snapshot.
    private readonly HashSet<Fighter> _liveFighters = new(world.Combat.Fighters);
    private readonly HashSet<WorldItem> _liveItems = new(world.Combat.Items);
    private readonly HashSet<Particle> _liveParticles = new(world.Combat.Particles.Particles);
    private readonly HashSet<ScriptCharacter> _liveCharacters = new(world.Characters.All);

    public LevelWorld World { get; } = world;

    // ---- What the writer and the hasher note on the way ----

    /// <summary>A reference to a fighter who is not in the fight: a ghost. Called by the writer and the hasher.</summary>
    internal void Note(Fighter fighter)
    {
        if (!_liveFighters.Contains(fighter)) _ghostFighters[fighter.Id] = fighter;
    }

    internal void Note(WorldItem item)
    {
        if (!_liveItems.Contains(item)) _ghostItems[item.Id] = item;
    }

    internal void Note(Particle particle)
    {
        if (!_liveParticles.Contains(particle)) _ghostParticles[particle.Id] = particle;
    }

    internal void Note(ScriptCharacter character)
    {
        if (!_liveCharacters.Contains(character)) _ghostCharacters[character.Index] = character;
    }

    /// <summary>The ghosts noted so far (the deep compare looks only at their ghost fields).</summary>
    public IEnumerable<object> Ghosts => _ghostFighters.Values.Cast<object>().Concat(_ghostItems.Values).Concat(_ghostParticles.Values);

    // ---- What the reader resolves ----

    public Fighter? FighterById(int id) => id == 0 ? null : _fighters.GetValueOrDefault(id) ?? throw new SnapshotException($"no fighter {id}");
    public WorldItem? ItemById(int id) => id == 0 ? null : _items.GetValueOrDefault(id) ?? throw new SnapshotException($"no item {id}");
    public Particle? ParticleById(int id) => id == 0 ? null : _particles.GetValueOrDefault(id) ?? throw new SnapshotException($"no particle {id}");
    public ScriptCharacter? CharacterByIndex(int index) => index < 0 ? null : _characters.GetValueOrDefault(index) ?? throw new SnapshotException($"no script character {index}");

    // ---- Static data by place ----

    /// <summary>The index of <paramref name="item"/> in a fixed list of the level (doors, consoles, …).</summary>
    public int PlaceOf<T>(IReadOnlyList<T> all, T item) where T : class
    {
        for (int i = 0; i < all.Count; i++)
            if (ReferenceEquals(all[i], item)) return i;
        throw new SnapshotException($"a {typeof(T).Name} that is not in the level's list");
    }

    private List<MoveAnimation>? _animations;
    private Dictionary<MoveAnimation, int>? _animationPlace;

    private void BuildAnimations()
    {
        if (_animations is not null) return;
        _animations = new List<MoveAnimation>();
        _animationPlace = new Dictionary<MoveAnimation, int>(ReferenceEqualityComparer.Instance);
        void Add(MoveAnimation a)
        {
            if (_animationPlace.TryAdd(a, _animations.Count)) _animations.Add(a);
        }
        var data = World.Data;
        foreach (var (_, setup) in data.Setups.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            foreach (var a in setup.Moves.Animations) Add(a);
            foreach (var a in setup.Moves.Overlays) Add(a);
        }
        foreach (var (_, a) in data.ScriptAnimations.OrderBy(e => e.Key, StringComparer.Ordinal)) Add(a);
    }

    public int AnimationPlace(MoveAnimation animation)
    {
        BuildAnimations();
        return _animationPlace!.TryGetValue(animation, out int at) ? at : throw new SnapshotException($"the animation {animation.Name} is not in the level's data");
    }

    public MoveAnimation AnimationAt(int place)
    {
        BuildAnimations();
        return place >= 0 && place < _animations!.Count ? _animations[place] : throw new SnapshotException($"no animation {place}");
    }

    // ---- The rows: one code path for all three visitors ----

    /// <summary>
    /// Every fighter, script character, item and particle, living and ghost: what is needed to allocate them. The writer
    /// calls this after every other section, when the ghosts are known; the reader first. The levels' scripts and data
    /// are checked first: a snapshot of other data is refused.
    /// </summary>
    internal void Rows(IStateVisitor v)
    {
        BuildAnimations();
        uint fingerprint = v.UInt(DataFingerprint());
        if (v.Loading && fingerprint != DataFingerprint()) throw new SnapshotVersionException("the level's data or scripts changed since this snapshot");
        var combat = World.Combat;
        if (!v.Loading) CloseGhosts();
        var live = combat.Fighters;
        int fighters = v.Count(live.Count);
        for (int i = 0; i < fighters; i++) FighterRow(v, v.Loading ? null : live[i], ghost: false);
        int ghosts = v.Count(_ghostFighters.Count);
        var ghostFighters = v.Loading ? null : _ghostFighters.Values.ToArray();
        for (int i = 0; i < ghosts; i++) FighterRow(v, ghostFighters?[i], ghost: true);
        var characters = World.Characters.All;
        int count = v.Count(characters.Count);
        for (int i = 0; i < count; i++)
        {
            var row = CharacterRow(v, v.Loading ? null : characters[i]);
            if (v.Loading) World.Characters.AdoptRow(row!);
        }
        count = v.Count(_ghostCharacters.Count);
        var ghostCharacters = v.Loading ? null : _ghostCharacters.Values.ToArray();
        for (int i = 0; i < count; i++) CharacterRow(v, ghostCharacters?[i]);
        count = v.Count(combat.Items.Count);
        for (int i = 0; i < count; i++) ItemRow(v, v.Loading ? null : combat.Items[i], ghost: false);
        count = v.Count(_ghostItems.Count);
        var ghostItems = v.Loading ? null : _ghostItems.Values.ToArray();
        for (int i = 0; i < count; i++) ItemRow(v, ghostItems?[i], ghost: true);
        var particles = combat.Particles.Particles;
        count = v.Count(particles.Count);
        for (int i = 0; i < count; i++) ParticleRow(v, v.Loading ? null : particles[i], ghost: false);
        count = v.Count(_ghostParticles.Count);
        var ghostParticles = v.Loading ? null : _ghostParticles.Values.ToArray();
        for (int i = 0; i < count; i++) ParticleRow(v, ghostParticles?[i], ghost: true);
    }

    /// <summary>A ghost's own references may name further ghosts.</summary>
    private void CloseGhosts()
    {
        foreach (var p in _ghostParticles.Values.ToArray())
            if (p.Attractor is { } a) Note(a);
        foreach (var c in _ghostCharacters.Values.ToArray()) Note(c.Fighter);
        foreach (var c in World.Characters.All) Note(c.Fighter);
    }

    /// <summary>What must match for a cursor or an animation number to mean the same: the scripts' sizes and the animations' names.</summary>
    private uint DataFingerprint()
    {
        uint h = 2166136261;
        void Add(string s)
        {
            foreach (char c in s) h = (h ^ c) * 16777619;
        }
        foreach (var a in _animations!) Add(a.Name);
        if (World.Data.Scripts is { } load)
            foreach (var file in load.Files)
            {
                Add(file.Path);
                Add(file.TokenCount.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        return h;
    }

    private void FighterRow(IStateVisitor v, Fighter? f, bool ghost)
    {
        int id = v.Int(f?.Id ?? 0);
        string key = v.Str(f is null ? null : SetupKey(f.Setup)) ?? "";
        bool flip = v.Bool(f?.Setup.Settings.FlipLift ?? false);
        int seed = v.Int(f?.Controller.Settings.Seed ?? 0);
        int maxHealth = v.Int(f?.MaxHealth ?? 0);
        int brain = v.Int(f is null ? 0 : BrainKind(f, ghost));
        int team = 0, health = 0;
        Vector3 position = default;
        float facing = 0;
        if (ghost)
        {
            team = v.Int(f?.Team ?? 0);
            health = v.Int(f?.Health ?? 0);
            position = v.Vec3(f?.Position ?? default);
            facing = v.Float(f?.Facing ?? 0);
        }
        if (!v.Loading) return;
        var setup = World.Data.Setups.GetValueOrDefault(key) ?? throw new SnapshotException($"no fighter setup '{key}'");
        if (flip) setup = setup with { Settings = setup.Settings with { FlipLift = true } };
        var made = World.Combat.Allocate(id, setup, seed, maxHealth, inWorld: !ghost);
        _fighters[id] = made;
        _pendingBrains[made] = brain;
        if (ghost) made.Ghost(team, health, position, facing);
    }

    private readonly Dictionary<Fighter, int> _pendingBrains = new();

    /// <summary>After the characters exist: each fighter's brain is made as the level would make it, then its State overwrites it.</summary>
    internal void MakeBrains()
    {
        foreach (var (fighter, kind) in _pendingBrains.OrderBy(e => e.Key.Id))
            fighter.Brain = kind switch
            {
                BrainPlayer => World.PlayerBrain,
                BrainScripted => World.Characters.BrainFactory(World.Characters.Of(fighter) ?? throw new SnapshotException($"fighter {fighter.Id} has a scripted brain and no character")),
                _ => IdleBrain.Instance,
            };
    }

    private static int BrainKind(Fighter f, bool ghost) => f.Brain switch
    {
        _ when ghost => BrainIdle,
        PlayerBrain => BrainPlayer,
        ScriptedBrain => BrainScripted,
        IdleBrain => BrainIdle,
        var other => throw new SnapshotException($"{f.Name} #{f.Id} has a {other.GetType().Name}: only story characters can be saved"),
    };

    private string SetupKey(FighterSetup setup)
    {
        foreach (var (key, s) in World.Data.Setups.OrderBy(e => e.Key, StringComparer.Ordinal))
            if (ReferenceEquals(s.Moves, setup.Moves) && s.Name == setup.Name) return key;
        throw new SnapshotException($"the setup {setup.Name} is not in the level's data");
    }

    private ScriptCharacter? CharacterRow(IStateVisitor v, ScriptCharacter? c)
    {
        int index = v.Int(c?.Index ?? 0);
        string name = v.Str(c?.Name) ?? "";
        int fighter = v.Fighter(c?.Fighter)?.Id ?? 0;
        var placements = World.Data.Placements;
        int placement = v.Int(c?.Placement is { } p ? v.Tables.PlaceOf(placements, p) : -1);
        int? scriptId = v.OptInt(c?.ScriptId);
        bool legacy = v.Bool(c?.Setup is not null);
        if (!v.Loading) return null;
        var setup = legacy && scriptId is { } sid ? World.Data.Characters.LegacySetups[sid] : null;
        return _characters[index] = new ScriptCharacter(FighterById(fighter)!, name, index, placement >= 0 ? placements[placement] : null, setup, scriptId);
    }

    private void ItemRow(IStateVisitor v, WorldItem? item, bool ghost)
    {
        int id = v.Int(item?.Id ?? 0);
        var powerUp = v.OptEnum(item?.PowerUp);
        var weapon = ghost ? null : v.Ref(item?.Weapon, static (s, w) => Weapon.Allocate(s, w));
        if (ghost)
        {
            var at = v.Vec3(item?.Position ?? default);
            if (v.Loading) _items[id] = WorldItem.Ghost(id, powerUp, at);
        }
        else if (v.Loading) _items[id] = World.Combat.AllocateItem(id, weapon, powerUp);
    }

    private void ParticleRow(IStateVisitor v, Particle? p, bool ghost)
    {
        int id = v.Int(p?.Id ?? 0);
        var cls = v.ParticleClass(p?.Class);
        bool slot = v.Bool(p?.IsSlot ?? false);
        if (ghost)
        {
            var at = v.Vec3(p?.Position ?? default);
            var offset = v.Vec3(p?.Offset ?? default);
            var attractor = v.Fighter(p?.Attractor);
            if (v.Loading) _particles[id] = Simulation.Particle.Ghost(id, cls, at, offset, attractor);
        }
        else if (v.Loading) _particles[id] = World.Combat.Particles.Allocate(id, cls, slot);
    }
}

/// <summary>A snapshot from another format version or other data: not damaged, but it cannot load (spec §6.1).</summary>
public sealed class SnapshotVersionException(string message) : SnapshotException(message);
```

Create `Allocation.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

// What StateTables needs to make the objects a snapshot names: each owner's constructors stay private to it.

public sealed partial class CombatWorld
{
    /// <summary>A snapshot's fighter (<see cref="StateTables"/>): made as <see cref="Spawn"/> makes it, without placing it; <paramref name="inWorld"/> false: a ghost, in no list.</summary>
    internal Fighter Allocate(int id, FighterSetup setup, int controllerSeed, int maxHealth, bool inWorld)
    {
        var settings = setup.Settings with { Seed = controllerSeed };
        var controller = new CharacterController(setup.Moves, Vector3.Zero, 0, settings);
        var fighter = new Fighter(this, id, setup, controller, IdleBrain.Instance, 0, maxHealth);
        if (inWorld) _fighters.Add(fighter);
        return fighter;
    }

    internal WorldItem AllocateItem(int id, Weapon? weapon, PowerUpKind? powerUp)
    {
        var item = new WorldItem(id, weapon, powerUp, Vector3.Zero, float.PositiveInfinity);
        _items.Add(item);
        return item;
    }
}

public sealed partial class Fighter
{
    /// <summary>A ghost (plan, "The ghost rule"): what the code still reads through a reference to someone who left.</summary>
    internal void Ghost(int team, int health, Vector3 position, float facing)
    {
        Team = team;
        Health = health;
        Controller.Teleport(position);
        Controller.SetFacing(facing);
    }
}

public sealed partial class ScriptCharacters
{
    /// <summary>A snapshot's living character (<see cref="StateTables"/>): it is known before the brains are made.</summary>
    internal void AdoptRow(ScriptCharacter character) => _all.Add(character);
}

public sealed partial class WorldItem
{
    internal static WorldItem Ghost(int id, PowerUpKind? powerUp, Vector3 position) =>
        new(id, null, powerUp, position, 0) { Gone = true };
}

public sealed partial class Weapon
{
    /// <summary>A snapshot's weapon: its class and what its constructor takes; <see cref="State"/> does the rest.</summary>
    internal static Weapon Allocate(IStateVisitor v, Weapon? w)
    {
        var cls = v.WeaponClass(w?.Class);
        int magazine = v.Int(w?.Magazine ?? 0);
        bool infinite = v.Bool(w?.InfiniteAmmo ?? false);
        return w ?? new Weapon(cls, magazine, infinite);
    }
}

public sealed partial class Particle
{
    internal static Particle Ghost(int id, ParticleClass cls, Vector3 position, Vector3 offset, Fighter? attractor) =>
        new(id, cls, position, Quaternion.Identity, Vector3.Zero, null, null, false) { Alive = false, Offset = offset, Attractor = attractor };
}

public sealed partial class ParticleWorld
{
    internal Particle Allocate(int id, ParticleClass cls, bool slot)
    {
        var p = new Particle(id, cls, Vector3.Zero, Quaternion.Identity, Vector3.Zero, null, null, slot);
        _particles.Add(p);
        return p;
    }
}
```

Add the word `partial` to each class's own declaration, and give systems their method:
```bash
cd src/OniNextgen.Simulation
sed -i '' 's/^public sealed class CombatWorld$/public sealed partial class CombatWorld/' CombatWorld.cs
sed -i '' 's/^public sealed class Fighter$/public sealed partial class Fighter/' Fighter.cs
sed -i '' 's/^public sealed class ScriptCharacters : ILevelSystem$/public sealed partial class ScriptCharacters : ILevelSystem/' Level/ScriptCharacters.cs
sed -i '' 's/^public sealed class WorldItem$/public sealed partial class WorldItem/' Items.cs
sed -i '' 's/^public sealed class Weapon$/public sealed partial class Weapon/' Weapon.cs
sed -i '' 's/^public sealed class Particle$/public sealed partial class Particle/' Particle.cs
sed -i '' 's/^public sealed class ParticleWorld$/public sealed partial class ParticleWorld/' ParticleWorld.cs
cd ../..
```

In `src/OniNextgen.Simulation/Level/LevelWorld.cs`, in `ILevelSystem`, after `void Hash(StateHasher hasher);`:
```csharp

    /// <summary>The system's state for saving, loading and the strict hash (spec §4.1); the field guard fails a system with state and no VisitState.</summary>
    void VisitState(IStateVisitor v) { }
```

- [ ] **Step 6: The container**

Create `Snapshot.cs`:
```csharp
using System.Buffers.Binary;
using System.Text;
using OniNextgen.Formats.Container;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// A snapshot's container (spec §4.4; the plan's "File format"): magic, format version, game version, level, data set, tick,
/// then named sections, then a checksum of all of it. The bytes of two equal worlds are equal.
/// </summary>
public sealed class Snapshot
{
    /// <summary>Raise it whenever what any State writes changes (<c>Format_version_moves_with_the_field_list</c> reminds you). Older files then load by their carry record (spec §6.1).</summary>
    public const int FormatVersion = 1;

    private static readonly byte[] Magic = "ONISNAP\n"u8.ToArray();

    public required string GameVersion { get; init; }
    public required int Level { get; init; }
    public required DataEdition Edition { get; init; }
    public required int Tick { get; init; }

    /// <summary>In file order; the tags are four characters.</summary>
    public required IReadOnlyList<(string Tag, byte[] Bytes)> Sections { get; init; }

    public byte[] Section(string tag)
    {
        foreach (var (t, bytes) in Sections)
            if (t == tag) return bytes;
        throw new SnapshotException($"no section {tag}");
    }

    /// <summary>The tags of the sections whose bytes differ from <paramref name="other"/>'s: where two worlds parted.</summary>
    public IEnumerable<string> DifferingSections(Snapshot other) =>
        Sections.Zip(other.Sections).Where(p => !p.First.Bytes.SequenceEqual(p.Second.Bytes)).Select(p => p.First.Tag);

    public byte[] ToBytes()
    {
        var o = new MemoryStream();
        var w = new BinaryWriter(o, Encoding.UTF8);
        w.Write(Magic);
        w.Write(FormatVersion);
        w.Write(GameVersion);
        w.Write(Level);
        w.Write((int)Edition);
        w.Write(Tick);
        w.Write(Sections.Count);
        foreach (var (tag, bytes) in Sections)
        {
            w.Write(Encoding.ASCII.GetBytes(tag));
            w.Write(bytes.Length);
            w.Write(bytes);
        }
        w.Flush();
        w.Write(Checksum(o.GetBuffer().AsSpan(0, (int)o.Length)));
        w.Flush();
        return o.ToArray();
    }

    /// <exception cref="SnapshotVersionException">A good file of another format version.</exception>
    /// <exception cref="SnapshotException">Anything else wrong with it: shown as damaged, never overwritten (spec §4.4).</exception>
    public static Snapshot Parse(byte[] file)
    {
        try
        {
            if (file.Length < Magic.Length + 8 + 8 || !file.AsSpan(0, Magic.Length).SequenceEqual(Magic)) throw new SnapshotException("not a snapshot");
            int version = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(Magic.Length));
            if (version != FormatVersion) throw new SnapshotVersionException($"format {version}, this game reads {FormatVersion}");
            int body = file.Length - 8;
            if (Checksum(file.AsSpan(0, body)) != BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan(body))) throw new SnapshotException("its checksum is wrong");
            var r = new BinaryReader(new MemoryStream(file, 0, body), Encoding.UTF8);
            r.ReadBytes(Magic.Length + 4);
            string game = r.ReadString();
            int level = r.ReadInt32();
            var edition = (DataEdition)r.ReadInt32();
            int tick = r.ReadInt32();
            int count = r.ReadInt32();
            var sections = new List<(string, byte[])>();
            for (int i = 0; i < count; i++)
            {
                string tag = Encoding.ASCII.GetString(r.ReadBytes(4));
                sections.Add((tag, r.ReadBytes(r.ReadInt32())));
            }
            return new Snapshot { GameVersion = game, Level = level, Edition = edition, Tick = tick, Sections = sections };
        }
        catch (Exception e) when (e is EndOfStreamException or ArgumentException or IOException or OverflowException)
        {
            throw new SnapshotException($"it does not read: {e.Message}");
        }
    }

    private static ulong Checksum(ReadOnlySpan<byte> bytes)
    {
        ulong h = 14695981039346656037;
        foreach (byte b in bytes) h = (h ^ b) * 1099511628211;
        return h;
    }
}
```

- [ ] **Step 7: Canonical dictionaries**

The rulings are in "Canonical dictionary order". The enumerating ones become sorted at run time:
```bash
cd src/OniNextgen.Simulation
sed -i '' 's/private readonly Dictionary<Fighter, ConsoleUse> _uses = new();/private readonly SortedDictionary<Fighter, ConsoleUse> _uses = new(StateOrder.Fighters);/' Level/Consoles.cs
sed -i '' 's/private readonly Dictionary<Fighter, CharacterOverride> _all = new();/private readonly SortedDictionary<Fighter, CharacterOverride> _all = new(StateOrder.Fighters);/' Level/CharacterOverrides.cs
sed -i '' 's/private readonly Dictionary<Fighter, Track> _tracks = new();/private readonly SortedDictionary<Fighter, Track> _tracks = new(StateOrder.Fighters);/' MeleeEffects.cs
sed -i '' 's/public readonly Dictionary<int, Particle> Live = new();/public readonly SortedDictionary<int, Particle> Live = new();/' MeleeEffects.cs
sed -i '' 's/private readonly Dictionary<Fighter, List<(int Bone, Particle Particle)>> _live = new();/private readonly SortedDictionary<Fighter, List<(int Bone, Particle Particle)>> _live = new(StateOrder.Fighters);/' MeleeEffects.cs
sed -i '' 's/foreach (var (who, room) in _hints)/foreach (var (who, room) in _hints.OrderBy(e => e.Key.Id))/; s/foreach (var (who, doors) in _shunned)/foreach (var (who, doors) in _shunned.OrderBy(e => e.Key.Id))/; s/foreach (var (who, target) in _targets)/foreach (var (who, target) in _targets.OrderBy(e => e.Key.Id))/' Nav/NavSystem.cs
sed -i '' 's/foreach (var (c, b) in _assigned)/foreach (var (c, b) in _assigned.OrderBy(e => e.Key.Index))/; s/foreach (var (c, m) in _memory)/foreach (var (c, m) in _memory.OrderBy(e => e.Key.Index))/' Level/NeutralTalk.cs
sed -i '' 's/foreach (var (name, on) in _shown.Concat(_flashing))/foreach (var (name, on) in _shown.OrderBy(e => e.Key, StringComparer.Ordinal).Concat(_flashing.OrderBy(e => e.Key, StringComparer.Ordinal)))/' Level/TextState.cs
cd ../..
git diff --stat -- src/OniNextgen.Simulation/Level/Consoles.cs src/OniNextgen.Simulation/Level/CharacterOverrides.cs src/OniNextgen.Simulation/MeleeEffects.cs src/OniNextgen.Simulation/Nav/NavSystem.cs src/OniNextgen.Simulation/Level/NeutralTalk.cs src/OniNextgen.Simulation/Level/TextState.cs
```
Expected of the `diff --stat`: 6 files, with 1, 1, 3, 3, 2 and 1 lines changed. If a count is off, the code moved: make the edit by hand.

- [ ] **Step 8: Run the tests**

Run: `unit --filter "FullyQualifiedName~StateVisitTests|FullyQualifiedName~SnapshotTests"`
Expected: all passed.

- [ ] **Step 9: Verify the sorted dictionaries changed nothing**

```bash
unit
dotnet build game/OniNextgen.Game.csproj
WALK_HEADLESS=1 bash scripts/walk-check.sh
DUEL_HEADLESS=1 bash scripts/duel-check.sh
SCRIPT_HEADLESS=1 bash scripts/script-check.sh
LEVELS_HEADLESS=1 LEVELS_LEVELS="1 2" bash scripts/levels-check.sh
```
Expected: tests pass, all exit 0. `hash=` may differ from Task 1's where a hash loop now sorts; `ticks=` must not. If a level's ticks moved, two consoles or films ran at once in an order that mattered: report it to the controller, with the level.

- [ ] **Step 10: Commit**

```bash
git add src/OniNextgen.Scripting/IScriptStateVisitor.cs src/OniNextgen.Scripting/ScriptEngine.cs src/OniNextgen.Simulation/Saves/ \
  src/OniNextgen.Simulation/Level/LevelWorld.cs src/OniNextgen.Simulation/CombatWorld.cs src/OniNextgen.Simulation/Fighter.cs \
  src/OniNextgen.Simulation/Level/ScriptCharacters.cs src/OniNextgen.Simulation/Items.cs src/OniNextgen.Simulation/Weapon.cs \
  src/OniNextgen.Simulation/Particle.cs src/OniNextgen.Simulation/ParticleWorld.cs src/OniNextgen.Simulation/Level/Consoles.cs \
  src/OniNextgen.Simulation/Level/CharacterOverrides.cs src/OniNextgen.Simulation/MeleeEffects.cs src/OniNextgen.Simulation/Nav/NavSystem.cs \
  src/OniNextgen.Simulation/Level/NeutralTalk.cs src/OniNextgen.Simulation/Level/TextState.cs \
  tests/OniNextgen.Formats.Tests/Saves/State/StateVisitTests.cs tests/OniNextgen.Formats.Tests/Saves/State/SnapshotTests.cs
git commit -m "State visitor, snapshot container, id tables with ghosts, and dictionaries that do not depend on their history" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 4: Script engine save and load

A paused script is data: tasks only wait at statement level, on an explicit frame stack. An AST is never stored. A function goes by name, and each cursor's statement list is reached from its parent's `Next - 1`.

**Files:**
- Create: `src/OniNextgen.Scripting/ScriptEngine.State.cs`
- Modify: `src/OniNextgen.Scripting/ScriptEngine.cs` (`partial`; `Execute` keeps the line; the `if` records which arm), `ScriptTask.cs` (`Cursor.Otherwise`), `EngineVariables.cs` (`VisitState`)
- Test (create): `tests/OniNextgen.Formats.Tests/Scripting/ScriptEngineStateTests.cs`, `tests/OniNextgen.Formats.Tests/Saves/State/ScriptStateVisitors.cs`

**Interfaces:**
- Consumes: `IScriptStateVisitor`, `ScriptStateVisit`, `SnapshotException`, `ScriptEngine.TaskById` (Task 3).
- Produces: `ScriptEngine.VisitState(IScriptStateVisitor v)`, to be called after `Load`; `EngineVariables.VisitState(IScriptStateVisitor v)`, raising no `Changed`; `Cursor.Otherwise`. `ScriptEngine.ScheduledCall` becomes `internal` so the manifest can name it.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Saves/State/ScriptStateVisitors.cs`:
```csharp
using OniNextgen.Scripting;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>Plain bytes for testing the script engine's state without the simulation's writer (Task 4 uses the real ones through this interface only).</summary>
internal sealed class ListVisitor : IScriptStateVisitor
{
    private readonly List<object?> _values;
    private int _next;

    public ListVisitor() => _values = new List<object?>();

    public ListVisitor(ListVisitor written)
    {
        _values = written._values;
        Loading = true;
    }

    public bool Loading { get; }
    public IReadOnlyList<object?> Values => _values;

    private T Pass<T>(T value)
    {
        if (Loading) return (T)_values[_next++]!;
        _values.Add(value);
        return value;
    }

    public bool Bool(bool value) => Pass(value);
    public int Int(int value) => Pass(value);
    public uint UInt(uint value) => Pass(value);
    public float Float(float value) => Pass(value);
    public string? Str(string? value)
    {
        if (Loading) return (string?)_values[_next++];
        _values.Add(value);
        return value;
    }
    public int Count(int count) => Pass(count);
}
```

Create `tests/OniNextgen.Formats.Tests/Scripting/ScriptEngineStateTests.cs`:
```csharp
using OniNextgen.Formats.Tests.Saves.State;
using OniNextgen.Scripting;

namespace OniNextgen.Formats.Tests.Scripting;

/// <summary>Mid-level saves plan Task 4: a paused script is data; saved and loaded into a fresh engine it runs on as the original does.</summary>
public class ScriptEngineStateTests
{
    private sealed class Log : IScriptLog
    {
        public readonly List<string> Lines = new();
        public bool Tracing => false;
        public void Report(BslDiagnostic d) => Lines.Add(d.ToString());
        public void Trace(string line) { }
        public void Unknown(string name, SourcePos pos) => Lines.Add("unknown " + name);
        public void Stub(string name, SourcePos pos) { }
        public void Lone(string name, SourcePos pos) { }
        public void Missing(string kind, string name, SourcePos pos) { }
    }

    /// <summary>An engine over <paramref name="source"/> with the commands the tests use; <c>say x</c> appends to <paramref name="said"/>.</summary>
    private static ScriptEngine Engine(string source, List<string> said, Func<bool>? gate = null)
    {
        var commands = new CommandRegistry();
        commands.Register("say", "[x:string | x:int | x:float]", c =>
        {
            said.Add(c.Args[0].Text);
            return CommandResult.Done();
        });
        commands.Register("hold", "x:int", c => gate?.Invoke() == true ? CommandResult.Done() : CommandResult.Stall);
        var variables = new EngineVariables();
        variables.Define("save_point", BslValue.Of(0));
        var parsed = BslParser.Parse(source, "t.bsl");
        Assert.True(parsed.File is not null, string.Join("; ", parsed.Diagnostics));
        var engine = new ScriptEngine(commands, variables, new Log());
        engine.Load(new[] { parsed.File! });
        return engine;
    }

    private static ScriptEngine Copy(ScriptEngine from, string source, List<string> said, Func<bool>? gate = null)
    {
        var written = new ListVisitor();
        from.VisitState(written);
        var to = Engine(source, said, gate);
        to.VisitState(new ListVisitor(written));
        return to;
    }

    private static void Run(ScriptEngine e, int fromTick, int toTick)
    {
        for (int t = fromTick; t < toTick; t++)
        {
            e.Now = t;
            e.Step();
        }
    }

    /// <summary>Saved at every tick of a script that sleeps in nested blocks, branches, both arms of an if and a called function: the same lines at the same ticks.</summary>
    [Fact]
    public void A_task_saved_at_any_tick_says_the_same_as_the_one_that_ran_on()
    {
        const string source = """
            var int g = 2;
            func int twice(int x) { return x + x; }
            func inner(string who, int n)
            {
                var int local = n + 1;
                say(who);
                sleep 3;
                if (local eq 2) say("then"); else { sleep 2; say("else"); }
                sleep 1;
                say(local);
            }
            func main
            {
                var int i = twice(g);
                { sleep 2; { say(i); sleep 2; } }
                inner("a", 1);
                if (i ne 4) { say("no"); } else { sleep 1; inner("b", 5); }
                g = 9;
                sleep 1;
                say(g);
            }
            """;
        var baseline = new List<string>();
        var run = Engine(source, baseline);
        run.Start("main");
        Run(run, 0, 40);
        Assert.NotEmpty(baseline);
        for (int at = 0; at < 30; at++)
        {
            var saidBefore = new List<string>();
            var a = Engine(source, saidBefore);
            a.Start("main");
            Run(a, 0, at);
            var saidAfter = new List<string>();
            var b = Copy(a, source, saidAfter);
            Run(b, at, 40);
            Assert.Equal(baseline, saidBefore.Concat(saidAfter));
        }
    }

    [Fact]
    public void Saving_a_loaded_engine_gives_the_same_values()
    {
        const string source = "var int g = 1;\nfunc f(int a) { var string s = \"x\"; sleep 5; say(s); }\nfunc main { fork f(1); fork f(2); sleep 9; }";
        var said = new List<string>();
        var a = Engine(source, said);
        a.Start("main");
        Run(a, 0, 3);
        var first = new ListVisitor();
        a.VisitState(first);
        var b = Engine(source, said);
        b.VisitState(new ListVisitor(first));
        var second = new ListVisitor();
        b.VisitState(second);
        Assert.Equal(first.Values, second.Values);
    }

    /// <summary>The argument values survive; a command that stalls is asked again with them, by name.</summary>
    [Fact]
    public void A_stalled_command_is_called_again_with_its_arguments_after_a_load()
    {
        const string source = "func main { hold(7); say(\"done\"); }";
        bool open = false;
        var said = new List<string>();
        var a = Engine(source, said, () => open);
        var task = a.Start("main")!;
        Run(a, 0, 3);
        Assert.Equal(ScriptTaskState.Stalled, task.State);
        var b = Copy(a, source, said, () => open);
        var copy = Assert.Single(b.Tasks);
        Assert.Equal(task.Id, copy.Id);
        Assert.Equal("hold 7", copy.StalledOn);
        Run(b, 3, 5);
        Assert.Empty(said);
        open = true;
        Run(b, 5, 6);
        Assert.Equal(new[] { "done" }, said);
    }

    [Fact]
    public void Slots_keep_their_order_and_holes_and_new_tasks_take_the_lowest_free_slot()
    {
        const string source = "func w(int n) { sleep n; }\nfunc main { fork w(1); fork w(50); fork w(50); }";
        var said = new List<string>();
        var a = Engine(source, said);
        a.Start("main");
        Run(a, 0, 3);   // the first ended: slot 0 is a hole
        var b = Copy(a, source, said);
        Assert.Equal(a.Tasks.Select(t => (t.Id, t.Slot)), b.Tasks.Select(t => (t.Id, t.Slot)));
        var next = b.Start("w", null);
        Assert.Equal(0, next!.Slot);
        var original = a.Start("w", null);
        Assert.Equal(original!.Id, next.Id);
    }

    [Fact]
    public void A_blocked_console_line_survives_a_load()
    {
        const string source = "func main { }";
        var said = new List<string>();
        var a = Engine(source, said);
        var (ok, _) = a.Execute("sleep 2\nsay(\"typed\")");
        Assert.True(ok);
        var b = Copy(a, source, said);
        Run(b, 0, 5);
        Assert.Equal(new[] { "typed" }, said);
    }

    [Fact]
    public void A_function_the_scripts_no_longer_have_refuses_the_snapshot()
    {
        var said = new List<string>();
        var a = Engine("func main { sleep 9; }", said);
        a.Start("main");
        var written = new ListVisitor();
        a.VisitState(written);
        var b = Engine("func other { }", said);
        Assert.Throws<SnapshotException>(() => b.VisitState(new ListVisitor(written)));
    }

    [Fact]
    public void Variables_load_without_raising_their_change_event()
    {
        var variables = new EngineVariables();
        variables.Define("fog", BslValue.Of(1f));
        variables.TrySet("fog", BslValue.Of(2f), out _);
        var written = new ListVisitor();
        variables.VisitState(written);
        var fresh = new EngineVariables();
        fresh.Define("fog", BslValue.Of(1f));
        int raised = 0;
        fresh.Changed += (_, _) => raised++;
        fresh.VisitState(new ListVisitor(written));
        Assert.Equal(2f, fresh["fog"].Float);
        Assert.Equal(0, raised);
    }
}
```

- [ ] **Step 2: Run them to verify they fail**

Run: `unit --filter "FullyQualifiedName~ScriptEngineStateTests"`
Expected: build errors, no `VisitState` on `ScriptEngine` or `EngineVariables`.

- [ ] **Step 3: Small edits to the engine**

In `src/OniNextgen.Scripting/ScriptEngine.cs`: declare `public sealed partial class ScriptEngine(CommandRegistry commands, EngineVariables variables, IScriptLog log)`; make `ScheduledCall` `internal sealed class`. In `Execute`, right before its `StartTask` call:
```csharp
        _consoleLines[parsed.File.Functions[0]] = line;
```
In `Execute(ScriptTask, Frame, Stmt)`, the `IfStmt` case becomes:
```csharp
            case IfStmt i:
            {
                // R-BslBranches: only the taken branch runs.
                bool truth = Truth(Eval(task, frame, i.Condition), i.Pos);
                var branch = truth ? i.Then : i.Else;
                if (branch is not null) frame.Blocks.Add(new Cursor(branch is BlockStmt bb ? bb.Body : new[] { branch }) { Otherwise = !truth });
                return false;
            }
```

In `ScriptTask.cs`, in `Cursor`, after `Next`:
```csharp

    /// <summary>Opened by an <c>if</c>'s else branch (what a snapshot keeps to find this list again).</summary>
    public bool Otherwise { get; init; }
```

In `EngineVariables.cs`, after `Names`:
```csharp

    /// <summary>
    /// The values, in ordinal name order (mid-level saves): loading overwrites a defined variable's value and read-only
    /// flag directly and never raises <see cref="Changed"/>, whose targets (the fog, the flags) are saved by their owners.
    /// </summary>
    public void VisitState(IScriptStateVisitor v)
    {
        int count = v.Count(_variables.Count);
        var names = v.Loading ? null : _variables.Keys.Order(StringComparer.Ordinal).ToArray();
        for (int i = 0; i < count; i++)
        {
            string name = v.Str(names?[i]) ?? throw new SnapshotException("a null variable name");
            var current = v.Loading ? default : _variables[name];
            var value = v.Bsl(current.Value);
            bool readOnly = v.Bool(current.ReadOnly);
            if (v.Loading)
            {
                if (!_variables.ContainsKey(name)) throw new SnapshotException($"no engine variable '{name}'");
                _variables[name] = (value, readOnly);
            }
        }
    }
```

- [ ] **Step 4: Save and load**

Create `src/OniNextgen.Scripting/ScriptEngine.State.cs`:
```csharp
namespace OniNextgen.Scripting;

public sealed partial class ScriptEngine
{
    /// <summary>Console lines by the function <see cref="Execute"/> parsed them into: a blocked console task is rebuilt from its text.</summary>
    private readonly Dictionary<FunctionDef, string> _consoleLines = new();

    /// <summary>
    /// The engine's state (mid-level saves spec §3, plan Task 4): slots in order, tasks with their frames, locals and
    /// cursors, globals, the schedule and the counters. An AST is never stored: a function goes by name, and a cursor by
    /// its <see cref="Cursor.Next"/> and whether it came from an <c>else</c>, since each cursor's statement list is reached
    /// from its parent's <c>Next - 1</c>. Loading fires no event and runs nothing. Call after <see cref="Load"/>.
    /// </summary>
    public void VisitState(IScriptStateVisitor v)
    {
        _nextTaskId = v.Int(_nextTaskId);
        _step = v.Int(_step);
        _warnedSlots = v.Bool(_warnedSlots);
        Now = v.Int(Now);
        v.BslMap(_globals);
        int slots = v.Count(_slots.Count);
        if (v.Loading) _slots.Clear();
        for (int i = 0; i < slots; i++)
        {
            var task = v.Loading ? null : _slots[i];
            if (!v.Bool(task is not null))
            {
                if (v.Loading) _slots.Add(null);
                continue;
            }
            var kept = TaskState(v, task);
            if (v.Loading) _slots.Add(kept);
        }
        int scheduled = v.Count(_scheduled.Count);
        if (v.Loading) _scheduled.Clear();
        for (int i = 0; i < scheduled; i++)
        {
            var call = v.Loading ? null : _scheduled[i];
            var function = FunctionState(v, call?.Function);
            var args = ValuesState(v, call?.Args);
            int next = v.Int(call?.NextTick ?? 0), remaining = v.Int(call?.Remaining ?? 0), every = v.Int(call?.Every ?? 0);
            if (v.Loading) _scheduled.Add(new ScheduledCall(function, args, next, remaining, every));
        }
    }

    private ScriptTask TaskState(IScriptStateVisitor v, ScriptTask? task)
    {
        int id = v.Int(task?.Id ?? 0);
        string function = v.Str(task?.Function) ?? "";
        string origin = v.Str(task?.Origin) ?? "";
        task ??= new ScriptTask(id, function, origin);
        task.Slot = v.Int(task.Slot);
        task.State = (ScriptTaskState)v.Int((int)task.State);
        task.WakeTick = v.Int(task.WakeTick);
        task.Pos = v.Pos(task.Pos);
        task.Error = v.Str(task.Error);
        task.AdmittedInStep = v.Int(task.AdmittedInStep);
        int frames = v.Count(task.Frames.Count);
        if (v.Loading) task.Frames.Clear();
        for (int i = 0; i < frames; i++)
        {
            var frame = v.Loading ? null : task.Frames[i];
            var fn = FunctionState(v, frame?.Function);
            frame ??= new Frame(fn);
            FrameState(v, frame);
            if (v.Loading) task.Frames.Add(frame);
        }
        task.Pending = PendingState(v, task.Pending);
        return task;
    }

    private static void FrameState(IScriptStateVisitor v, Frame frame)
    {
        frame.Result = v.Bsl(frame.Result);
        v.BslMap(frame.Locals);
        int blocks = v.Count(frame.Blocks.Count);
        if (v.Loading) frame.Blocks.Clear();
        for (int i = 0; i < blocks; i++)
        {
            var cursor = v.Loading ? null : frame.Blocks[i];
            int next = v.Int(cursor?.Next ?? 0);
            bool otherwise = v.Bool(cursor?.Otherwise ?? false);
            if (!v.Loading) continue;
            var body = i == 0 ? frame.Function.Body.Body : ChildBody(frame.Blocks[i - 1], otherwise);
            frame.Blocks.Add(new Cursor(body) { Next = next, Otherwise = otherwise });
        }
    }

    /// <summary>The statement list a cursor's parent opened: its last statement (the one it is inside) was a block or an <c>if</c>.</summary>
    private static IReadOnlyList<Stmt> ChildBody(Cursor parent, bool otherwise)
    {
        if (parent.Next < 1 || parent.Next > parent.Body.Count) throw new SnapshotException($"a cursor at {parent.Next} of {parent.Body.Count} statements");
        switch (parent.Body[parent.Next - 1])
        {
            case BlockStmt b:
                return b.Body;
            case IfStmt i:
                var branch = otherwise ? i.Else : i.Then;
                if (branch is null) throw new SnapshotException($"no else branch at {i.Pos}");
                return branch is BlockStmt block ? block.Body : new[] { branch };
            case var other:
                throw new SnapshotException($"a nested cursor under {other.GetType().Name} at {other.Pos}");
        }
    }

    private FunctionDef FunctionState(IScriptStateVisitor v, FunctionDef? function)
    {
        string? line = v.Str(function is not null ? _consoleLines.GetValueOrDefault(function) : null);
        string name = v.Str(function?.Name) ?? "";
        if (!v.Loading) return function!;
        if (line is not null) return ParseConsole(line) ?? throw new SnapshotException($"the console line '{line}' no longer parses");
        return _functions.GetValueOrDefault(name) ?? throw new SnapshotException($"no script function '{name}'");
    }

    private PendingCommand? PendingState(IScriptStateVisitor v, PendingCommand? pending)
    {
        if (!v.Bool(pending is not null)) return null;
        string name = v.Str(pending?.Info.Name) ?? "";
        int alternative = v.Int(pending?.Match.Alternative ?? 0);
        var values = ValuesState(v, pending?.Match.Values);
        int discarded = v.Int(pending?.Match.Discarded ?? 0), filled = v.Int(pending?.Match.Filled ?? 0), promoted = v.Int(pending?.Match.Promoted ?? 0);
        var pos = v.Pos(pending?.Pos ?? default);
        string? function = v.Str(pending?.Function);
        if (!v.Loading) return pending;
        var info = Commands.Find(name) ?? throw new SnapshotException($"no command '{name}'");
        return new PendingCommand(info, new CommandMatch(alternative, values, discarded, filled, promoted), pos, function);
    }

    private static IReadOnlyList<BslValue> ValuesState(IScriptStateVisitor v, IReadOnlyList<BslValue>? values)
    {
        int count = v.Count(values?.Count ?? 0);
        var result = v.Loading ? new BslValue[count] : null;
        for (int i = 0; i < count; i++)
        {
            var value = v.Bsl(v.Loading ? default : values![i]);
            if (result is not null) result[i] = value;
        }
        return result ?? values!;
    }

    private FunctionDef? ParseConsole(string line)
    {
        var parsed = BslParser.Parse($"func console\n{{\n{line}\n}}", "console");
        if (parsed.File is null) return null;
        var function = parsed.File.Functions[0];
        _consoleLines[function] = line;
        return function;
    }
}
```

- [ ] **Step 5: Run the tests**

Run: `unit --filter "FullyQualifiedName~ScriptEngineStateTests"`
Expected: 7 passed. `A_task_saved_at_any_tick_says_the_same_as_the_one_that_ran_on` saves at each of 30 ticks across nested blocks, both arms of an `if` and a called function.

- [ ] **Step 6: Verify and commit**

```bash
unit
dotnet build game/OniNextgen.Game.csproj
SCRIPT_HEADLESS=1 bash scripts/script-check.sh
git add src/OniNextgen.Scripting/ScriptEngine.State.cs src/OniNextgen.Scripting/ScriptEngine.cs src/OniNextgen.Scripting/ScriptTask.cs \
  src/OniNextgen.Scripting/EngineVariables.cs tests/OniNextgen.Formats.Tests/Scripting/ScriptEngineStateTests.cs \
  tests/OniNextgen.Formats.Tests/Saves/State/ScriptStateVisitors.cs
git commit -m "Script engine saves and loads: tasks, frames, locals and cursors as data, no AST stored" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 0: the slice's marker for `task-brief` (it runs after Task 4 and before Task 5; no task is renumbered)

### The slice: one simple level world round-trips

Proves the shape and the restore time before the mechanical work (spec §11). The world: Konoko walking, turning, jumping and punching on a fixed pattern; a door that opens, closes and locks; a script global, forked tasks asleep, fog on its way. Saved: everything in that world. Still pending and idle in it: particles, AI, items, level systems other than doors.

**Files:**
- Create in `src/OniNextgen.Simulation/Saves/`: `LevelWorld.State.cs`, `StateCodecs.cs`, `FighterState.cs`
- Modify: the word `partial` on `LevelWorld`, `CharacterController`, `OverlayPlayer`, `AttackControl`, `Inventory`, `PlayerBrain`, `InputLock`, `Doors`, `DoorState`, `PieceSwitch`, `AiNoiseChannel`
- Test (create) in `tests/OniNextgen.Formats.Tests/Saves/State/`: `TwinRun.cs`, `SliceTests.cs`, `SliceRealDataTests.cs`, `StateManifest.Fighters.cs`, `.Particles.cs`, `.Ai.cs`, `.Systems.cs`; replace `StateManifest.Lists.cs`
- Modify: `game/src/ViewerArgs.cs` (`--restore-bench=TICKS`), `game/src/PlayMode.cs` (`RestoreTargetSeconds`, the bench), `game/src/Main.cs`

**Interfaces:**
- Consumes: Tasks 1–4.
- Produces:
  - `LevelWorld.Capture(string gameVersion, byte[]? host = null)` returns `Snapshot`; `LevelWorld.Restore(Snapshot)` instead of `Start`; `LevelWorld.FullHash()`; `LevelWorld.SectionHashes()` returns `(string Section, ulong Hash)` per section; `internal LevelWorld.GhostsNow()`.
  - `public static partial class StateCodecs`.
  - **Partial-method hooks later tasks fill, so that no two tasks edit one file:** `CombatWorld.VisitItemsAndEvents` (Task 5), `VisitParticles` (6), `VisitTokens` (7); `Fighter.VisitWeaponAndHits` (5), `VisitBrain` (7); `LevelWorld.VisitModal` (8), `VisitErrand` (9), `VisitDrivers` (9).
  - `PieceSwitch.MarkAllChanged()`; test helper `TwinRun.Check(world, fresh, input, seed, windows, ticks, maxGap)`.

- [ ] **Step 1: Write the failing tests**

Create `TwinRun.cs`:
```csharp
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>
/// Spec §8.4: a world saved at seeded ticks is restored to a second world, both step with the same input, and they are compared
/// by <see cref="LevelWorld.StateHash"/> every tick and by bytes at the end. On a difference the deep compare says where.
/// </summary>
internal static class TwinRun
{
    public delegate PlayerInput InputAt(LevelWorld world);

    /// <param name="world">Started, stepped as far as the test wants.</param>
    /// <param name="fresh">A new world over the same data on its own fresh collision; not started.</param>
    /// <param name="input">Her controls for the world's current tick; the same for both worlds.</param>
    public static void Check(LevelWorld world, Func<LevelWorld> fresh, InputAt? input = null, int seed = 1, int windows = 3, int ticks = 600, int maxGap = 500)
    {
        var random = new Random(seed);
        for (int window = 0; window < windows; window++)
        {
            Steps(world, random.Next(1, maxGap), input);
            var snapshot = Snapshot.Parse(world.Capture("test").ToBytes());
            var twin = fresh();
            twin.Restore(snapshot);
            Assert.True(snapshot.ToBytes().SequenceEqual(twin.Capture("test").ToBytes()), $"tick {world.Tick}: saving the restored world gave other bytes ({Parts(snapshot, twin)})");
            Same(world, twin, "right after the restore");
            for (int t = 0; t < ticks; t++)
            {
                Steps(world, 1, input);
                Steps(twin, 1, input);
                if (world.StateHash() != twin.StateHash()) Same(world, twin, $"the hash parted at tick {world.Tick}, {t + 1} after the restore");
            }
            Assert.True(world.Capture("test").ToBytes().SequenceEqual(twin.Capture("test").ToBytes()), $"tick {world.Tick}: other bytes after {ticks} ticks ({Parts(world.Capture("test"), twin)})");
        }
    }

    public static void Steps(LevelWorld world, int ticks, InputAt? input = null)
    {
        for (int i = 0; i < ticks; i++)
        {
            world.PlayerBrain.Input = input?.Invoke(world) ?? default;
            world.Step();
        }
    }

    private static void Same(LevelWorld a, LevelWorld b, string when)
    {
        var diffs = DeepCompare.Diff(a, b, a.GhostsNow());
        Assert.True(diffs.Count == 0 && a.StateHash() == b.StateHash(),
            $"{when}: StateHash {a.StateHash():x16} / {b.StateHash():x16}\n{string.Join("\n", diffs)}");
    }

    private static string Parts(Snapshot s, LevelWorld twin)
    {
        var other = twin.Capture("test");
        return string.Join(", ", s.DifferingSections(other));
    }
}
```

Create `SliceTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Simulation;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>
/// The plan's slice: one simple level world (Konoko walking, a door, a global, tasks asleep, fog on its way) round-trips, with
/// every owner in it saved and the rest of the world idle.
/// </summary>
public class SliceTests
{
    private const string Scripts = """
        var int beats = 0;
        func void beat(void)
        {
            beats = beats + 1;
            sleep 7;
            if (beats < 200) fork beat();
        }
        func void main(void)
        {
            fork beat();
            sleep 40;
            door_open(1);
            gl_fog_start_changeto(0.5, 200);
            sleep 300;
            door_close(1);
            door_lock(1);
        }
        """;

    /// <summary>A not yet started world on its own fresh collision over shared data.</summary>
    private static LevelWorld New(LevelData data)
    {
        var door = data.Objects.Doors[0];
        var box = BoxCollisionWorld.Flat();
        float x = door.Object.Position.X, z = door.Object.Position.Z;
        box.AddPiece(new PieceKey(PieceKind.Door, (int)door.Object.ObjectId), new Box(new Vector3(x - 10, 0, z - 0.5f), new Vector3(x + 10, 30, z + 0.5f)));
        return LevelWorlds.World(data, null, box);
    }

    private static LevelData Data()
    {
        var door = DoorTests.Door(1);
        var key = new PieceKey(PieceKind.Door, (int)door.Object.ObjectId);
        float x = door.Object.Position.X, z = door.Object.Position.Z;
        var corners = new[] { new Vector3(x - 10, 0, z), new Vector3(x + 10, 0, z), new Vector3(x + 10, 30, z), new Vector3(x - 10, 30, z) };
        var faces = new Dictionary<PieceKey, PieceFaces>
        {
            [key] = new(new[] { corners[0], corners[1], corners[2], corners[0], corners[2], corners[3] }.Select(c => c * OniSpace.Scale).ToArray(), new string?[2]),
        };
        return LevelWorlds.Data(new[] { Scripts }, objects: LevelWorlds.Objects(doors: new[] { door }),
            pieces: new LevelPieces(new[] { new LevelPiece(key, new[] { 0 }, null, true) }), collision: new LevelCollision(Array.Empty<Vector3>(), 0) { Pieces = faces });
    }

    /// <summary>The same input for the same tick in every run: she walks, turns, jumps, crouches and punches on a fixed pattern.</summary>
    private static PlayerInput Input(int tick)
    {
        var random = new Random(tick / 13);
        float yaw = (tick / 60) * 0.3f;
        return new PlayerInput(random.Next(3) - 1, random.Next(3) - 1, yaw, Sprint: random.Next(4) == 0, Jump: random.Next(9) == 0, Crouch: random.Next(9) == 0,
            Punch: random.Next(6) == 0 && tick % 13 == 0, Kick: random.Next(6) == 0 && tick % 13 == 1);
    }

    private static void Step(LevelWorld world)
    {
        world.PlayerBrain.Input = Input(world.Tick);
        world.Step();
    }

    private static void Steps(LevelWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) Step(world);
    }

    private static LevelWorld Copy(LevelWorld from, LevelData data, out Snapshot snapshot)
    {
        snapshot = Snapshot.Parse(from.Capture("test").ToBytes());
        var to = New(data);
        to.Restore(snapshot);
        return to;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(41)]
    [InlineData(100)]
    [InlineData(345)]
    [InlineData(900)]
    public void Saving_a_restored_world_gives_the_same_bytes(int at)
    {
        var data = Data();
        var a = New(data);
        a.Start();
        Steps(a, at);
        var b = Copy(a, data, out var snapshot);
        Assert.Equal(snapshot.ToBytes(), b.Capture("test").ToBytes());
    }

    [Fact]
    public void Two_equal_runs_give_equal_bytes()
    {
        var data = Data();
        var a = New(data);
        var b = New(data);
        a.Start();
        b.Start();
        Steps(a, 500);
        Steps(b, 500);
        Assert.Equal(a.Capture("test").ToBytes(), b.Capture("test").ToBytes());
    }

    [Fact]
    public void A_restored_world_compares_equal_field_by_field()
    {
        var data = Data();
        var a = New(data);
        a.Start();
        Steps(a, 345);
        var b = Copy(a, data, out _);
        var diffs = DeepCompare.Diff(a, b, a.GhostsNow());
        Assert.True(diffs.Count == 0, string.Join("\n", diffs));
        Assert.Equal(a.StateHash(), b.StateHash());
        Assert.Equal(a.FullHash(), b.FullHash());
    }

    /// <summary>The twin run (spec §8.4), at seeded ticks: 600 more ticks of the same input, hash by hash, then byte for byte.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void A_restored_world_runs_on_exactly_as_the_original(int seed)
    {
        var data = Data();
        var a = New(data);
        a.Start();
        TwinRun.Check(a, () => New(data), world => Input(world.Tick), seed);
    }

    [Fact]
    public void Restoring_fires_no_script_or_door_event()
    {
        var data = Data();
        var a = New(data);
        a.Start();
        Steps(a, 45);
        var snapshot = a.Capture("test");
        var b = New(data);
        int phases = 0, printed = 0;
        b.Doors.PhaseChanged += (_, _) => phases++;
        b.DebugPrinted += _ => printed++;
        b.Scripts.FunctionEntered += _ => throw new InvalidOperationException("a script ran during a restore");
        b.Restore(snapshot);
        Assert.Equal(0, phases);
        Assert.Equal(0, printed);
    }

    [Fact]
    public void After_a_restore_the_view_is_given_every_piece()
    {
        var data = Data();
        var a = New(data);
        a.Start();
        Steps(a, 45);
        a.Pieces.DrainChanged();
        var b = Copy(a, data, out _);
        Assert.Equal(a.Pieces.Pieces.All.Select(p => p.Key), b.Pieces.DrainChanged());
    }

    [Fact]
    public void A_snapshot_of_another_level_is_refused()
    {
        var data = Data();
        var a = New(data);
        a.Start();
        var s = a.Capture("test");
        var other = new Snapshot { GameVersion = "test", Level = 99, Edition = s.Edition, Tick = s.Tick, Sections = s.Sections };
        Assert.Throws<SnapshotVersionException>(() => New(data).Restore(other));
    }

    [Fact]
    public void Ghost_fighter_reference_resolves_to_a_stand_in_outside_the_world()
    {
        var data = Data();
        var world = New(data);
        world.Start();
        var gone = world.Combat.Spawn(data.Setups[LevelWorlds.PlayerClass], new Vector3(50, 0, 0), 0, IdleBrain.Instance, team: 3);
        gone.SetHealth(41);
        world.Combat.Remove(gone);
        world.CameraStar = gone;   // a reference to someone who left, as the audit found
        var copy = Copy(world, data, out _);
        var ghost = Assert.Single(copy.GhostsNow().OfType<Fighter>());
        Assert.Equal(gone.Id, ghost.Id);
        Assert.Equal(3, ghost.Team);
        Assert.Equal(41, ghost.Health);
        Assert.Equal(gone.Position, ghost.Position);
        Assert.DoesNotContain(ghost, copy.Combat.Fighters);
        Assert.Equal(world.Capture("test").ToBytes(), copy.Capture("test").ToBytes());
    }

    /// <summary>Review Focus 5: a setting is today's, not the save's.</summary>
    [Fact]
    public void A_setting_changed_since_the_save_wins_after_the_restore()
    {
        var data = Data();
        var a = LevelWorlds.World(data, new LevelWorldOptions { AutoReload = true }, null);
        a.Start();
        Steps(a, 5);
        var snapshot = a.Capture("test");
        var b = LevelWorlds.World(data, new LevelWorldOptions { AutoReload = false }, null);
        b.Restore(snapshot);
        Assert.Equal(ReloadRule.Manual, b.Player!.ReloadRule);
    }

    [Fact]
    public void Next_ids_continue_after_a_restore()
    {
        var data = Data();
        var a = New(data);
        a.Start();
        Steps(a, 10);
        var b = Copy(a, data, out _);
        var fa = a.Combat.Spawn(data.Setups[LevelWorlds.PlayerClass], Vector3.Zero, 0, IdleBrain.Instance);
        var fb = b.Combat.Spawn(data.Setups[LevelWorlds.PlayerClass], Vector3.Zero, 0, IdleBrain.Instance);
        Assert.Equal(fa.Id, fb.Id);
    }

    [Fact]
    public void This_small_world_saves_in_under_16_KB()
    {
        var data = Data();
        var a = New(data);
        a.Start();
        Steps(a, 100);
        Assert.True(a.Capture("test").ToBytes().Length < 16 * 1024);
    }
}
```

Create `SliceRealDataTests.cs`. It measures, and asserts that every section but `ROWS` reads back to the same bytes. `ROWS` differs here, by measurement: a real level's restored world holds more particles than the original while particle and weapon state are pending (551 against 1015 on level 1). Task 9, with nothing pending, tightens this to every byte:
```csharp
using System.Diagnostics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.Saves.State;

public class SliceRealDataTests(ITestOutputHelper output)
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Restore_cost_on_the_largest_level_is_measured()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            foreach (int number in new[] { 1, 8, 12 })
            {
                var load = Stopwatch.StartNew();
                using var level = LevelDataLoader.Load(data, number, armory);
                double loadMs = load.Elapsed.TotalMilliseconds;
                var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
                var world = new LevelWorld(level, collision, collision, new LevelWorldOptions());
                world.Start();
                foreach (var p in level.Placements.Where(p => !p.IsPlayer)) world.Characters.Spawn(p.Name, force: true);
                for (int i = 0; i < 300; i++) world.Step();
                var capture = Stopwatch.StartNew();
                var snapshot = world.Capture("test");
                double captureMs = capture.Elapsed.TotalMilliseconds;
                byte[] bytes = snapshot.ToBytes();
                var restore = Stopwatch.StartNew();
                var b = new LevelWorld(level, collision, collision, new LevelWorldOptions());
                double ctorMs = restore.Elapsed.TotalMilliseconds;
                b.Restore(Snapshot.Parse(bytes));
                double restoreMs = restore.Elapsed.TotalMilliseconds;
                Assert.DoesNotContain(snapshot.DifferingSections(b.Capture("test")), tag => tag != "ROWS");
                output.WriteLine($"{set} level {number}: load {loadMs:0} ms, fighters {world.Combat.Fighters.Count}, particles {world.Combat.Particles.Particles.Count}, capture {captureMs:0.0} ms, {bytes.Length / 1024} KB (slice owners only), new world {ctorMs:0} ms, restore total {restoreMs:0} ms");
            }
        }
    }
}
```

- [ ] **Step 2: Run them to verify they fail**

Run: `unit --filter "FullyQualifiedName~SliceTests"`
Expected: build errors, no `Capture`, `Restore`, `FullHash`.

- [ ] **Step 3: The world's half**

Add `partial` (the classes' own files):
```bash
cd src/OniNextgen.Simulation
sed -i '' 's/^public sealed class LevelWorld$/public sealed partial class LevelWorld/' Level/LevelWorld.cs
sed -i '' 's/^public sealed class CharacterController$/public sealed partial class CharacterController/' CharacterController.cs
sed -i '' 's/^public sealed class OverlayPlayer$/public sealed partial class OverlayPlayer/' Overlays.cs
sed -i '' 's/^public sealed class AttackControl$/public sealed partial class AttackControl/' AttackInput.cs
sed -i '' 's/^public sealed class Inventory$/public sealed partial class Inventory/' Inventory.cs
sed -i '' 's/^public sealed class PlayerBrain : IBrain$/public sealed partial class PlayerBrain : IBrain/' PlayerBrain.cs
sed -i '' 's/^public sealed class InputLock$/public sealed partial class InputLock/' Level/ScriptCharacters.cs
sed -i '' 's/^public sealed class Doors : ILevelSystem$/public sealed partial class Doors : ILevelSystem/; s/^public sealed class DoorState$/public sealed partial class DoorState/' Level/Doors.cs
sed -i '' 's/^public sealed class PieceSwitch$/public sealed partial class PieceSwitch/' LevelPieceSwitch.cs
sed -i '' 's/^public sealed class AiNoiseChannel/public sealed partial class AiNoiseChannel/' Ai/AiNoise.cs
cd ../..
```

Create `src/OniNextgen.Simulation/Saves/LevelWorld.State.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

public sealed partial class LevelWorld
{
    /// <summary>
    /// The world at a tick boundary as a snapshot (spec §4.1). Only between <see cref="Step"/> calls. <paramref name="host"/> is the
    /// host's own section (its camera), kept as it is.
    /// </summary>
    public Snapshot Capture(string gameVersion, byte[]? host = null)
    {
        var tables = new StateTables(this);
        var sections = new List<(string, byte[])>();
        foreach (var (tag, body) in Sections())
        {
            var writer = new StateWriter(tables);
            body(writer);
            sections.Add((tag, writer.ToArray()));
        }
        var rows = new StateWriter(tables);
        tables.Rows(rows);
        sections.Insert(0, (RowsTag, rows.ToArray()));
        sections.Add((HostTag, host ?? Array.Empty<byte>()));
        return new Snapshot { GameVersion = gameVersion, Level = Data.Number, Edition = Data.Edition, Tick = Tick, Sections = sections };
    }

    /// <summary>
    /// Instead of <see cref="Start"/> (spec §4.2): this new world, its constructors having made every closure and system,
    /// takes the snapshot's state. No event, cue or script fires. A snapshot of another level or other data throws and the
    /// world must be dropped.
    /// </summary>
    public void Restore(Snapshot snapshot)
    {
        if (_started) throw new InvalidOperationException("the level has already started");
        if (snapshot.Level != Data.Number || snapshot.Edition != Data.Edition) throw new SnapshotVersionException($"a snapshot of level {snapshot.Level}, this is level {Data.Number}");
        _started = true;
        if (Options.Scripts && Data.Scripts is { } load)
        {
            foreach (var d in load.Diagnostics) Log.Report(d);
            Scripts.Load(load.Files);
        }
        var tables = new StateTables(this);
        var rows = new StateReader(snapshot.Section(RowsTag), tables);
        tables.Rows(rows);
        tables.MakeBrains();
        foreach (var (tag, body) in Sections())
        {
            var reader = new StateReader(snapshot.Section(tag), tables);
            body(reader);
            if (!reader.AtEnd) throw new SnapshotException($"section {tag} has bytes left: a State reads less than it writes");
        }
        if (Player is { } player)
        {
            player.Spared = HasNoControl;   // as Start does
            player.ReloadRule = PlayerReloadRule;   // a setting: today's, not the save's
        }
        Pieces.MarkAllChanged();
    }

    /// <summary>The strict hash of everything a save keeps (spec §4.1).</summary>
    public ulong FullHash() => FullWalk().Hash.Value;

    /// <summary>The strict hash per section, for telling where two worlds parted (the Godot check has no deep compare).</summary>
    public IReadOnlyList<(string Section, ulong Hash)> SectionHashes()
    {
        var tables = new StateTables(this);
        var result = new List<(string, ulong)>();
        foreach (var (tag, body) in Sections())
        {
            var hash = new StateHashVisitor(tables);
            body(hash);
            result.Add((tag, hash.Value));
        }
        return result;
    }

    /// <summary>The ghosts of this world right now (for the deep compare in tests).</summary>
    internal IEnumerable<object> GhostsNow() => FullWalk().Tables.Ghosts;

    private (StateTables Tables, StateHashVisitor Hash) FullWalk()
    {
        var tables = new StateTables(this);
        var hash = new StateHashVisitor(tables);
        foreach (var (_, body) in Sections()) body(hash);
        tables.Rows(hash);
        return (tables, hash);
    }

    private const string RowsTag = "ROWS", HostTag = "HOST";

    /// <summary>The sections in reading order; each is one walk. The scripts come first, since the others name their tasks.</summary>
    private IEnumerable<(string Tag, Action<IStateVisitor> Body)> Sections()
    {
        yield return ("SCRP", v =>
        {
            Scripts.VisitState(v);
            Variables.VisitState(v);
        });
        yield return ("CORE", VisitState);
        yield return ("COMB", Combat.VisitState);
        for (int i = 0; i < _systems.Count; i++) yield return ($"S{i:000}", _systems[i].VisitState);
        yield return ("LINK", VisitLinks);
    }

    /// <summary>What can only be linked once every system is loaded (Task 9: each fighter's driver).</summary>
    private void VisitLinks(IStateVisitor v) => VisitDrivers(v);

    /// <summary>Task 9.</summary>
    partial void VisitDrivers(IStateVisitor v);

    /// <summary>The world's own fields.</summary>
    private void VisitState(IStateVisitor v)
    {
        Tick = v.Int(Tick);
        Outcome = v.Enum(Outcome);
        Letterbox = v.Bool(Letterbox);
        AllPassive = v.Bool(AllPassive);
        TakeControl = v.Bool(TakeControl);
        Fog = StateCodecs.Fog(v, Fog);
        _fogTarget = v.Float(_fogTarget);
        _fogDelta = v.Float(_fogDelta);
        _fogTicks = v.Int(_fogTicks);
        _star = v.Fighter(_star);
        Player = v.Fighter(Player);
        DebugLine = v.Str(DebugLine) ?? "";
        v.Map(_characters, static (s, f) => s.Fighter(f)!, static (s, c) => (s.Str(c.Name) ?? "", StateCodecs.Scripts(s, c.Scripts)), StateOrder.Fighters);
        Pieces.VisitState(v);
        InputLock.VisitState(v);
        PlayerBrain.VisitState(v);
        VisitModal(v);
        VisitErrand(v);
    }

    /// <summary>Task 8.</summary>
    partial void VisitModal(IStateVisitor v);

    /// <summary>Task 9.</summary>
    partial void VisitErrand(IStateVisitor v);
}
```

Create `StateCodecs.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>The immutable records of the state, field by field. Each reads every field of its type (the field guard checks) and returns a new one in the reader.</summary>
public static partial class StateCodecs
{
    public static FogState Fog(IStateVisitor v, FogState f)
    {
        var color = v.Vec3(f.Color);
        float start = v.Float(f.Start), end = v.Float(f.End);
        return new FogState(color, start, end, v.Float(f.FarClip));
    }

    public static CharacterScripts Scripts(IStateVisitor v, CharacterScripts? s)
    {
        string S(string? x) => v.Str(x) ?? "";
        return new CharacterScripts(S(s?.Spawn), S(s?.Die), S(s?.Combat), S(s?.Alarm), S(s?.Hurt), S(s?.Defeated), S(s?.OutOfAmmo), S(s?.NoPath));
    }

    public static MovementIntent Move(IStateVisitor v, MovementIntent m)
    {
        var direction = v.Vec2(m.Direction);
        bool walk = v.Bool(m.Walk), sprint = v.Bool(m.Sprint), jump = v.Bool(m.Jump), crouch = v.Bool(m.Crouch);
        var face = v.OptVec2(m.Face);
        bool mouse = v.Bool(m.MouseTurn), free = v.Bool(m.FreeMove), anySide = v.Bool(m.AnySideStart);
        return new MovementIntent(direction, walk, sprint, jump, crouch, face, mouse, free, anySide);
    }

    public static CombatIntent Intent(IStateVisitor v, CombatIntent i)
    {
        var move = Move(v, i.Move);
        bool punch = v.Bool(i.Punch), kick = v.Bool(i.Kick);
        var target = v.Fighter(i.Target);
        bool guard = v.Bool(i.Guard), fire = v.Bool(i.Fire), alt = v.Bool(i.AltFire), reload = v.Bool(i.Reload), pickUp = v.Bool(i.PickUp),
            holster = v.Bool(i.Holster), drop = v.Bool(i.Drop);
        var aim = v.OptVec3(i.AimPoint);
        bool use = v.Bool(i.Use), hypo = v.Bool(i.Hypo), taunt = v.Bool(i.Taunt);
        return new CombatIntent(move, punch, kick, target, guard, fire, alt, reload, pickUp, holster, drop, aim, use, hypo, taunt);
    }

    public static AimRay Ray(IStateVisitor v, AimRay r)
    {
        var origin = v.Vec3(r.Origin);
        return new AimRay(origin, v.Vec3(r.Direction));
    }

    public static PlayerInput Input(IStateVisitor v, PlayerInput i)
    {
        float forward = v.Float(i.Forward), right = v.Float(i.Right), yaw = v.Float(i.CameraYaw);
        bool walk = v.Bool(i.Walk), sprint = v.Bool(i.Sprint), jump = v.Bool(i.Jump), crouch = v.Bool(i.Crouch), punch = v.Bool(i.Punch), kick = v.Bool(i.Kick),
            fire = v.Bool(i.Fire), alt = v.Bool(i.AltFire), reload = v.Bool(i.Reload), swap = v.Bool(i.Swap), drop = v.Bool(i.DropWeapon);
        var aim = v.Opt(i.Aim, Ray);
        bool use = v.Bool(i.Use), hypo = v.Bool(i.Hypo), face = v.Bool(i.FaceCamera), block = v.Bool(i.Block), look = v.Bool(i.LookMode), mouse = v.Bool(i.MouseTurn);
        return new PlayerInput(forward, right, yaw, walk, sprint, jump, crouch, punch, kick, fire, alt, reload, swap, drop, aim, use, hypo, face, block, look, mouse);
    }

    public static CollisionMove Moved(IStateVisitor v, CollisionMove m)
    {
        var at = v.Vec3(m.Position);
        bool wall = v.Bool(m.HitWall), ceiling = v.Bool(m.HitCeiling), floor = v.Bool(m.HitFloor);
        return new CollisionMove(at, wall, ceiling, floor);
    }

    public static CharacterShape Shape(IStateVisitor v, CharacterShape s)
    {
        float radius = v.Float(s.Radius), bottom = v.Float(s.Bottom);
        return new CharacterShape(radius, bottom, v.Float(s.Top));
    }

    public static AttackPress Press(IStateVisitor v, AttackPress p)
    {
        bool kick = v.Bool(p.Kick);
        var direction = v.Enum(p.Direction);
        bool crouch = v.Bool(p.Crouch);
        return new AttackPress(kick, direction, crouch, v.Int(p.Tick));
    }

    public static WeaponTick Fired(IStateVisitor v, WeaponTick t)
    {
        int shots = v.Int(t.Shots), ammo = v.Int(t.AmmoUsed);
        bool started = v.Bool(t.StartedFiring), stopped = v.Bool(t.StoppedFiring), dry = v.Bool(t.Dry);
        return new WeaponTick(shots, ammo, started, stopped, dry, v.Int(t.Mode));
    }

    public static AimAngles Aim(IStateVisitor v, AimAngles a)
    {
        float yaw = v.Float(a.Yaw);
        return new AimAngles(yaw, v.Float(a.Pitch));
    }

    public static AiNoise Noise(IStateVisitor v, AiNoise n)
    {
        var type = v.Enum(n.Type);
        var at = v.Vec3(n.Position);
        float radius = v.Float(n.Radius);
        var cause = v.Fighter(n.Cause);
        var victim = v.Fighter(n.Victim);
        int tick = v.Int(n.Tick);
        return new AiNoise(type, at, radius, cause, victim, tick, v.Enum(n.Source));
    }

    public static Sphere Ball(IStateVisitor v, Sphere s)
    {
        var center = v.Vec3(s.Center);
        return new Sphere(center, v.Float(s.Radius));
    }
}
```

Create `FighterState.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

public sealed partial class CombatWorld
{
    internal void VisitState(IStateVisitor v)
    {
        _nextId = v.Int(_nextId);
        _nextItemId = v.Int(_nextItemId);
        Tick = v.Int(Tick);
        DisableFade = v.Bool(DisableFade);
        _acted = v.Bool(_acted);
        foreach (var f in _fighters) f.VisitState(v);
        VisitItemsAndEvents(v);
        VisitParticles(v);
        VisitTokens(v);
    }

    /// <summary>Task 5.</summary>
    partial void VisitItemsAndEvents(IStateVisitor v);

    /// <summary>Task 6.</summary>
    partial void VisitParticles(IStateVisitor v);

    /// <summary>Task 7.</summary>
    partial void VisitTokens(IStateVisitor v);
}

public sealed partial class Fighter
{
    internal void VisitState(IStateVisitor v)
    {
        Team = v.Int(Team);
        Invincible = v.Bool(Invincible);
        Unkillable = v.Bool(Unkillable);
        Unstoppable = v.Bool(Unstoppable);
        WeaponImmune = v.Bool(WeaponImmune);
        BossShield = v.Bool(BossShield);
        ScriptedSuper = v.Float(ScriptedSuper);
        ShieldHitAt = v.Int(ShieldHitAt);
        CloakedFor = v.Int(CloakedFor);
        DeathLocked = v.Bool(DeathLocked);
        ShadowOff = v.Bool(ShadowOff);
        NoCollision = v.Bool(NoCollision);
        HurtFired = v.Bool(HurtFired);
        DefeatedFired = v.Bool(DefeatedFired);
        LastStruck = v.Int(LastStruck);
        Health = v.Int(Health);
        LastShotFlashTick = v.OptInt(LastShotFlashTick);
        KnockdownSum = v.Float(KnockdownSum);
        Holstered = v.Bool(Holstered);
        PendingHypo = v.Int(PendingHypo);
        HolsterForced = v.Bool(HolsterForced);
        AimPoint = v.OptVec3(AimPoint);
        AimKick = v.Float(AimKick);
        Aim = v.Opt(Aim, StateCodecs.Aim);
        ReloadRule = v.Enum(ReloadRule);
        LastFire = StateCodecs.Fired(v, LastFire);
        Inaccuracy = v.Float(Inaccuracy);
        WantedPickUp = v.Item(WantedPickUp);
        Disarming = v.Fighter(Disarming);
        Intent = StateCodecs.Intent(v, Intent);
        Target = v.Fighter(Target);
        DownHitTaken = v.Bool(DownHitTaken);
        _move = StateCodecs.Move(v, _move);
        for (int i = 0; i < _spheres.Length; i++) _spheres[i] = StateCodecs.Ball(v, _spheres[i]);
        _spheresPosed = v.Bool(_spheresPosed);
        _combatUntil = v.Int(_combatUntil);
        _staggerUntil = v.Int(_staggerUntil);
        _poisonedAt = v.Int(_poisonedAt);
        _poisonIn = v.Int(_poisonIn);
        _stunAfterStagger = v.Int(_stunAfterStagger);
        v.List(_knocks, static (s, k) =>
        {
            var push = s.Vec2(k.Item1);
            float amount = s.Float(k.Item2);
            return (push, amount, s.Int(k.Item3));
        });
        _thrownBy = v.Fighter(_thrownBy);
        _slide = v.Vec2(_slide);
        _slideTicks = v.Int(_slideTicks);
        _selfDamageTransitions = v.Int(_selfDamageTransitions);
        _selfDamageFrame = v.Int(_selfDamageFrame);
        _handBone = v.Int(_handBone);
        _weaponVarient = v.Enum(_weaponVarient);
        _reloadOverlay = v.Animation(_reloadOverlay);
        _reloadStarted = v.Bool(_reloadStarted);
        _reloadHeld = v.Bool(_reloadHeld);
        _pickUpHeld = v.Bool(_pickUpHeld);
        _holsterHeld = v.Bool(_holsterHeld);
        _dropHeld = v.Bool(_dropHeld);
        _hypoHeld = v.Bool(_hypoHeld);
        _heldEmpty = v.Bool(_heldEmpty);
        _tauntHeld = v.Bool(_tauntHeld);
        _hypoTimer = v.Int(_hypoTimer);
        _pickup = v.Item(_pickup);
        _pickupAnimation = v.Animation(_pickupAnimation);
        _holsterAnimation = v.Animation(_holsterAnimation);
        _actionTransitions = v.Int(_actionTransitions);
        _drawing = v.Bool(_drawing);
        _disarmAnimation = v.Animation(_disarmAnimation);
        _disarmTransitions = v.Int(_disarmTransitions);
        _dropTransitions = v.Int(_dropTransitions);
        Controller.VisitState(v);
        Attacks.VisitState(v);
        Inventory.VisitState(v);
        VisitWeaponAndHits(v);
        VisitBrain(v);
    }

    /// <summary>Task 5.</summary>
    partial void VisitWeaponAndHits(IStateVisitor v);

    /// <summary>Task 7.</summary>
    partial void VisitBrain(IStateVisitor v);
}

public sealed partial class CharacterController
{
    internal void VisitState(IStateVisitor v)
    {
        v.Rng(_random);
        _forced = v.OptEnum(_forced);
        _forcedFrom = v.OptEnum(_forcedFrom);
        _atomicRelease = v.Int(_atomicRelease);
        _previousVarient = v.Enum(_previousVarient);
        _lastVelocity = v.Vec2(_lastVelocity);
        _blendFromVelocity = v.Vec2(_blendFromVelocity);
        _jumpBuffer = v.Int(_jumpBuffer);
        _crouchBuffer = v.Int(_crouchBuffer);
        _jumpWasHeld = v.Bool(_jumpWasHeld);
        _crouchWasHeld = v.Bool(_crouchWasHeld);
        _wasMoving = v.Bool(_wasMoving);
        _moveReleasedTick = v.Int(_moveReleasedTick);
        _sprintLatched = v.Bool(_sprintLatched);
        _carryMomentum = v.Bool(_carryMomentum);
        _jetpack = v.Bool(_jetpack);
        _freeFace = v.OptFloat(_freeFace);
        _airTicks = v.Int(_airTicks);
        _flipLifted = v.Bool(_flipLifted);
        foreach (var overlay in _overlays) overlay.VisitState(v);
        Position = v.Vec3(Position);
        Facing = v.Float(Facing);
        PreviousPosition = v.Vec3(PreviousPosition);
        PreviousFacing = v.Float(PreviousFacing);
        Animation = v.Animation(Animation)!;
        Frame = v.Int(Frame);
        OnFloor = v.Bool(OnFloor);
        VerticalVelocity = v.Float(VerticalVelocity);
        Momentum = v.Vec2(Momentum);
        ApexY = v.Float(ApexY);
        LastFallHeight = v.Float(LastFallHeight);
        JustLanded = v.Bool(JustLanded);
        Tick = v.Int(Tick);
        Transitions = v.Int(Transitions);
        BlendLength = v.Int(BlendLength);
        Varient = v.Enum(Varient);
        WeaponVarient = v.Enum(WeaponVarient);
        PanicVarient = v.Bool(PanicVarient);
        Shape = StateCodecs.Shape(v, Shape);
        LastMove = StateCodecs.Moved(v, LastMove);
        Velocity = v.Vec2(Velocity);
        InCombat = v.Bool(InCombat);
        HoldTicks = v.Int(HoldTicks);
        HoldType = v.Enum(HoldType);
        if (v.Bool(LandAs.HasValue))
        {
            var (type, from) = LandAs.GetValueOrDefault();
            var t = v.Enum(type);
            LandAs = (t, v.OptEnum(from));
        }
        else LandAs = null;
        TransitionTurn = v.Float(TransitionTurn);
        ScriptLockLeft = v.Int(ScriptLockLeft);
        Driven = v.Bool(Driven);
        _wedgedTicks = v.Int(_wedgedTicks);
    }
}

public sealed partial class OverlayPlayer
{
    internal void VisitState(IStateVisitor v)
    {
        Animation = v.Animation(Animation);
        Frame = v.Int(Frame);
        ActionNow = v.Bool(ActionNow);
        EndedNow = v.Bool(EndedNow);
    }
}

public sealed partial class AttackControl
{
    internal void VisitState(IStateVisitor v)
    {
        _punchHeld = v.Bool(_punchHeld);
        _kickHeld = v.Bool(_kickHeld);
        _crouchHeld = v.Bool(_crouchHeld);
        _crouchPressTick = v.Int(_crouchPressTick);
        _waited = v.Int(_waited);
        _attack = v.Animation(_attack);
        _attackTransitions = v.Int(_attackTransitions);
        _attackStart = v.Int(_attackStart);
        _pauseUntil = v.Int(_pauseUntil);
        _face = v.OptVec2(_face);
        _freeMove = v.Bool(_freeMove);
        _heldDirection = v.Enum(_heldDirection);
        _stepState = v.Enum(_stepState);
        _stepTick = v.Int(_stepTick);
        Pending = v.Opt(Pending, StateCodecs.Press);
    }
}

public sealed partial class Inventory
{
    internal void VisitState(IStateVisitor v)
    {
        Clips = v.Int(Clips);
        Cells = v.Int(Cells);
        Hypos = v.Int(Hypos);
        Shields = v.Int(Shields);
        Cloaks = v.Int(Cloaks);
        Lsi = v.Bool(Lsi);
        Uncapped = v.Bool(Uncapped);
    }
}

public sealed partial class PlayerBrain
{
    internal void VisitState(IStateVisitor v)
    {
        _stanceUntil = v.Int(_stanceUntil);
        _swapHeld = v.Bool(_swapHeld);
        _fireHeld = v.Bool(_fireHeld);
        _fireBuffered = v.Bool(_fireBuffered);
        _fireBlocked = v.Int(_fireBlocked);
        Input = StateCodecs.Input(v, Input);
        InStance = v.Bool(InStance);
        AimTarget = v.Fighter(AimTarget);
    }
}

public sealed partial class InputLock
{
    internal void VisitState(IStateVisitor v)
    {
        _yaw = v.Float(_yaw);
        Allowed = v.Enum(Allowed);
        InputEnabled = v.Bool(InputEnabled);
    }
}

public sealed partial class ScriptCharacters
{
    public void VisitState(IStateVisitor v)
    {
        _nextIndex = v.Int(_nextIndex);
        v.List(_all, static (s, c) => s.Character(c)!);
        v.List(_startScripts, static (s, c) => s.Character(c)!);
        var placements = _world.Data.Placements;
        var tables = v.Tables;
        v.Set(_created, (s, p) => placements[s.Int(p is null ? -1 : s.Tables.PlaceOf(placements, p))],
            Comparer<CharacterPlacement>.Create((a, b) => tables.PlaceOf(placements, a).CompareTo(tables.PlaceOf(placements, b))));
    }
}

public sealed partial class Doors
{
    public void VisitState(IStateVisitor v)
    {
        foreach (var door in _all) door.VisitState(v);
    }
}

public sealed partial class DoorState
{
    internal void VisitState(IStateVisitor v)
    {
        Phase = v.Enum(Phase);
        Frame = v.Int(Frame);
        HeldTicks = v.Int(HeldTicks);
        Locked = v.Bool(Locked);
        Jammed = v.Bool(Jammed);
    }
}

public sealed partial class PieceSwitch
{
    /// <summary>Every piece's hide reasons; in the reader they go to the collision at once and the view at the next drain.</summary>
    internal void VisitState(IStateVisitor v)
    {
        v.Map(_reasons, static (s, k) => s.Piece(k), static (s, r) => s.Enum(r), StateOrder.Pieces);
        if (!v.Loading) return;
        foreach (var (key, reasons) in _reasons) _target.SetPiece(key, Visible(reasons), Solid(reasons));
    }

    /// <summary>After a restore the view takes every piece, not only the changed ones (spec §4.2).</summary>
    internal void MarkAllChanged()
    {
        _changed.Clear();
        _pending.Clear();
        foreach (var key in _reasons.Keys.OrderBy(k => k, StateOrder.Pieces))
        {
            _changed.Add(key);
            _pending.Add(key);
        }
    }
}

public sealed partial class AiNoiseChannel
{
    public void VisitState(IStateVisitor v)
    {
        v.List(_pending, StateCodecs.Noise);
        v.List(_heard, StateCodecs.Noise);
        v.Map(_halfway, static (s, f) => s.Fighter(f)!, static (s, n) => s.Int(n), StateOrder.Fighters);
        v.Map(_thrown, static (s, f) => s.Fighter(f)!, static (s, f) => s.Fighter(f)!, StateOrder.Fighters);
    }
}
```

- [ ] **Step 4: The manifest's first real lines**

Replace `StateManifest.Lists.cs`:
```csharp
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

// The slice's lines. Tasks 5, 6, 8 and 7, in that order, each edit their own file (StateManifest.Fighters.cs, .Particles.cs, .Systems.cs, .Ai.cs) and remove their own Pending lines here.
internal static partial class StateManifest
{
    static StateManifest()
    {
        Core();
        Fighters();
        Particles();
        Ai();
        Systems();
    }

    private static void Ignore(string reason, params string[] keys)
    {
        foreach (string key in keys) Ignored[key] = reason;
    }

    private static void Elsewhere(string reason, params string[] keys)
    {
        foreach (string key in keys) SavedElsewhere[key] = reason;
    }

    private static void Pending(string task, params string[] keys)
    {
        foreach (string key in keys) PendingFields[key] = task;
    }

    private static void Core()
    {
        foreach (var t in new[]
                 {
                     typeof(LevelData), typeof(LevelWorldOptions), typeof(CombatSettings), typeof(FighterSetup), typeof(MovementSet), typeof(MoveAnimation),
                     typeof(ParticleClass), typeof(ControllerSettings),
                 })
            Static[t] = "level data: made by the loader, never changed in play";
        StaticKeys[typeof(FunctionDef)] = o => ((FunctionDef)o).Name;
        StaticKeys[typeof(CommandInfo)] = o => ((CommandInfo)o).Name;

        Pending("Task 5", "Fighter.Weapon", "Fighter.LastHit", "Fighter.LastShot", "CombatWorld._hits", "CombatWorld._shots", "CombatWorld._events", "CombatWorld._itemEvents", "CombatWorld._late", "CombatWorld._items", "CombatWorld._hitTest");
        Pending("Task 6", "CombatWorld.Particles", "CombatWorld.AnimationParticles", "CombatWorld.DaodanParticles");
        Pending("Task 7", "CombatWorld.MeleeTokens");
        Pending("Task 8", "LevelWorld.Modal");
        Pending("Task 9", "LevelWorld.PlayerErrand", "Fighter.Driver", "LevelWorld._errandDriver");

        Ignore("level data or options: the constructors bring them", "LevelWorld.Data", "LevelWorld.Options", "LevelWorld.Difficulty", "CombatWorld.Settings", "CharacterController.Moves",
            "DoorState._blockingFrames", "DoorState.Door", "DoorState.Piece", "DoorState.BoundsMin", "DoorState.BoundsMax", "DoorState.Normal", "PieceSwitch._pieces");
        Ignore("wiring the constructors make", "LevelWorld._eventHandlers", "LevelWorld.Commands", "CombatWorld.Level", "Fighter.World", "AttackControl._fighter",
            "ScriptCharacters._world", "Doors._world", "AiNoiseChannel._world", "PieceSwitch._target", "ScriptEngine.Commands", "ScriptEngine.Variables", "ScriptEngine.Log", "ScriptEngine._functions");
        Ignore("a setting: the host's today, not the save's", "LevelWorld._autoReload", "PlayerBrain.MoveFreelyInFight");
        Ignore("true in any world that exists between ticks", "LevelWorld._started", "ScriptEngine._stepping");
        Ignore("empty between ticks: Think fills and clears it, Act clears it", "CombatWorld._thinking", "CombatWorld._intents");
        Ignore("debug log: never read by the simulation", "LevelWorld.Log", "AiNoiseChannel._recent", "ScriptEngine._warned");
        Ignore("the host's drain queue: a restore fills it with every piece", "PieceSwitch._changed", "PieceSwitch._pending");
        Ignore("rebuilt from the frame's function and each parent's Next: ScriptEngine.ChildBody", "Cursor.Body");
        Ignore("parse results of console lines: written as text beside the function", "ScriptEngine._consoleLines");

        Elsewhere("saved in its own section: LevelWorld.Sections", "LevelWorld.Combat", "LevelWorld.Variables", "LevelWorld.Scripts");
        // Walked and compared, not ignored: TriggerVolumes, LaserTriggers and FightWatch have no LevelWorld property, so this list is the only way the guard and the compare reach them.
        Elsewhere("each system is a section of its own: LevelWorld.Sections", "LevelWorld._systems");
        Elsewhere("a system: LevelWorld.Sections visits _systems", "LevelWorld.Turrets", "LevelWorld.Lifecycle", "LevelWorld.Sound", "LevelWorld.GameSounds", "LevelWorld.Consoles", "LevelWorld.Neutrals",
            "LevelWorld.Use", "LevelWorld.Camera", "LevelWorld.Text", "LevelWorld.Cutscene", "LevelWorld.Flow", "LevelWorld.EnvironmentParticles", "LevelWorld.Scenery", "LevelWorld.Doors", "LevelWorld.Nav",
            "LevelWorld.Noise", "LevelWorld.Characters", "LevelWorld.Brains", "LevelWorld.Ai", "LevelWorld.Overrides");
        Elsewhere("the rows: StateTables.FighterRow", "Fighter.Id", "Fighter.MaxHealth", "Fighter.Setup", "Fighter.Brain", "CharacterController.Settings");

        InlinedIn[typeof(ScriptTask)] = typeof(ScriptEngine);
        InlinedIn[typeof(Frame)] = typeof(ScriptEngine);
        InlinedIn[typeof(Cursor)] = typeof(ScriptEngine);
        InlinedIn[typeof(PendingCommand)] = typeof(ScriptEngine);
        InlinedIn[typeof(CommandMatch)] = typeof(ScriptEngine);
        InlinedIn[typeof(ScriptEngine.ScheduledCall)] = typeof(ScriptEngine);

        Values[typeof(BslValue)] = (typeof(ScriptStateVisit), nameof(ScriptStateVisit.Bsl));
        Values[typeof(SourcePos)] = (typeof(ScriptStateVisit), nameof(ScriptStateVisit.Pos));
        Values[typeof(ScriptCharacter)] = (typeof(StateTables), "CharacterRow");
        Values[typeof(FogState)] = (typeof(StateCodecs), nameof(StateCodecs.Fog));
        Values[typeof(MovementIntent)] = (typeof(StateCodecs), nameof(StateCodecs.Move));
        Values[typeof(CombatIntent)] = (typeof(StateCodecs), nameof(StateCodecs.Intent));
        Values[typeof(AimRay)] = (typeof(StateCodecs), nameof(StateCodecs.Ray));
        Values[typeof(PlayerInput)] = (typeof(StateCodecs), nameof(StateCodecs.Input));
        Values[typeof(CollisionMove)] = (typeof(StateCodecs), nameof(StateCodecs.Moved));
        Values[typeof(CharacterShape)] = (typeof(StateCodecs), nameof(StateCodecs.Shape));
        Values[typeof(AttackPress)] = (typeof(StateCodecs), nameof(StateCodecs.Press));
        Values[typeof(WeaponTick)] = (typeof(StateCodecs), nameof(StateCodecs.Fired));
        Values[typeof(AimAngles)] = (typeof(StateCodecs), nameof(StateCodecs.Aim));
        Values[typeof(Sphere)] = (typeof(StateCodecs), nameof(StateCodecs.Ball));
        Values[typeof(AiNoise)] = (typeof(StateCodecs), nameof(StateCodecs.Noise));

        LookupOnly["ScriptEngine._globals"] = "looked up by name; ordered when saved";
        LookupOnly["Frame.Locals"] = "looked up by name; ordered when saved";
        LookupOnly["EngineVariables._variables"] = "looked up by name; Names is sorted by its one enumerating reader, StateHash";
        LookupOnly["LevelWorld._characters"] = "looked up by fighter";
        LookupOnly["PieceSwitch._reasons"] = "looked up by key";
        LookupOnly["ScriptCharacters._created"] = "asked Contains only";
        LookupOnly["AiNoiseChannel._halfway"] = "removals and a sorted hash only";
        LookupOnly["AiNoiseChannel._thrown"] = "removals and a sorted hash only";

        GhostFields[typeof(Fighter)] = new[] { "Id", "Team", "Health", "MaxHealth" };
        GhostFields[typeof(WorldItem)] = new[] { "Id", "PowerUp", "Position", "Gone" };
        GhostFields[typeof(Particle)] = new[] { "Id", "Class", "Alive", "Position", "Offset", "Attractor" };   // Task 6 adds "DiedTick" (R-BeamHold), with Particle.Ghost
    }
}
```

Create the four files the mechanical tasks will edit, one each, so they never collide:
```csharp
// StateManifest.Fighters.cs
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

internal static partial class StateManifest
{
    private static void Fighters()
    {
        foreach (var t in new[] { typeof(Weapon), typeof(WorldItem), typeof(HitTest), typeof(HitEvent), typeof(ShotEvent), typeof(ItemEvent), typeof(CharacterEvent) })
            PendingTypes[t] = "Task 5";
    }
}
```
```csharp
// StateManifest.Particles.cs
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

internal static partial class StateManifest
{
    private static void Particles()
    {
        foreach (var t in new[] { typeof(ParticleWorld), typeof(Particle), typeof(EmitterState), typeof(AnimationParticles), typeof(DaodanParticles) })
            PendingTypes[t] = "Task 6";
    }
}
```
```csharp
// StateManifest.Ai.cs
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

internal static partial class StateManifest
{
    private static void Ai()
    {
        foreach (var t in new[] { typeof(MeleeTokens), typeof(ScriptedBrain), typeof(ScriptedBrains), typeof(SparringBrain), typeof(AiBrain), typeof(MeleeBrain), typeof(GunBrain), typeof(DelegateBrain), typeof(IdleBrain), typeof(PathFollower), typeof(NavMover), typeof(NavSystem), typeof(AiSystem) })
            PendingTypes[t] = "Task 7";
    }
}
```
```csharp
// StateManifest.Systems.cs
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

internal static partial class StateManifest
{
    private static void Systems()
    {
        foreach (var t in new[] { typeof(CharacterLifecycle), typeof(CharacterOverrides), typeof(TriggerVolumes), typeof(LaserTriggers), typeof(Turrets), typeof(Consoles), typeof(NeutralTalk), typeof(UseAction), typeof(Scenery), typeof(EnvironmentParticles), typeof(TextState), typeof(Cutscene), typeof(CameraDirector), typeof(LevelFlow), typeof(SoundState), typeof(GameSounds) })
            PendingTypes[t] = "Task 8";
    }
}
```

- [ ] **Step 5: Run the tests**

Run: `unit --filter "FullyQualifiedName~SliceTests|FullyQualifiedName~FieldGuardTests"`
Expected: all passed. The guard now really checks 30-odd owners.

The twin run is the point of the slice. If `A_restored_world_runs_on_exactly_as_the_original` fails, its message names the first tick and the path of the difference. If it fails with an empty path, the difference is in a pending owner: that is how `AiNoiseChannel` got into this slice (the world's footsteps and door noises are heard). Move that owner into the slice rather than weakening the test, and record it here as "Amended in the slice".

- [ ] **Step 6: Measure the simulation's half on real data**

```bash
uptime
real --filter "FullyQualifiedName~SliceRealDataTests" --logger "console;verbosity=detailed" 2>&1 | grep -E 'level [0-9]+:'
```
Expected: one line per set and level, with `capture` and `restore total` in ms and KB. The numbers planning saw are under "Spec issues", item 12.

- [ ] **Step 7: Measure the scene's half: the bench**

The restore path of Task 10 will be `PlayMode.Stop()` + `Start(...)` over the loaded `LevelData` and `BuiltLevel`, then the first physics tick. The bench times exactly that today, with `Start()` standing in for `Restore`.

In `game/src/ViewerArgs.cs`: add `int? RestoreBench = null` to the record, parse `--restore-bench=N` as the other integer flags are, document it in the class comment, and add `|| RestoreBench is not null` to the `Batch` expression.

In `game/src/PlayMode.cs`:
```csharp
    /// <summary>Ours (spec §6): a restore within a level should take at most this; above it a loading screen shows, and that is reported to the user.</summary>
    public const double RestoreTargetSeconds = 3.0;

    /// <summary>
    /// <c>--restore-bench</c>: how long one rebuild of the scene over the loaded level takes, up to the first tick of the new world.
    /// Set before <see cref="Start"/>; the line is printed from <see cref="BeginLevel"/>.
    /// </summary>
    public Stopwatch? RestoreBenchClock { get; set; }
```
At the end of `BeginLevel`, before `return true;`:
```csharp
        if (RestoreBenchClock is { } bench)
        {
            GD.Print($"restore-bench level={data.Number} scene_ms={bench.Elapsed.TotalMilliseconds:0} fighters={_world!.Fighters.Count} target_s={RestoreTargetSeconds}");
            RestoreBenchClock = null;
        }
```
In `game/src/Main.cs`, in `_Process` where the batch runs are watched: when `_args.RestoreBench is { } ticks && _play.Level is { Tick: var t } && t >= ticks && !_benched`, set `_benched = true`, and:
```csharp
            var clock = Stopwatch.StartNew();
            _play.RestoreBenchClock = clock;
            StartPlay(_play.Level!.Data, 0);   // Stop() + Start() over the loaded level
```
Then quit after the line is printed (`GetTree().Quit(0)` when `_benched && _play.RestoreBenchClock is null`).

Run on the largest level, headless:
```bash
uptime
dotnet build game/OniNextgen.Game.csproj
for set in AE VANILLA; do
  var="ONI_DATA_$set"
  ONI_DATA="${!var}" godot-mono --headless --path game -- --level=8 --play --restore-bench=300 --no-intro \
    --settings="$SCRATCH/settings.cfg" --save-root="$SCRATCH/saves" 2>&1 | grep restore-bench
done
```
Expected: `restore-bench level=8 scene_ms=…`. **This number has no GPU uploads in it, so it is a floor.** The real cost needs a window (Global Constraints): do not run it. Say in your report that the windowed number is unverified, and give this command, for an idle machine:
```bash
for set in AE VANILLA; do var="ONI_DATA_$set"; ONI_DATA="${!var}" godot-mono --path game -- --level=8 --play --restore-bench=300 --no-intro --settings="$SCRATCH/settings.cfg" --save-root="$SCRATCH/saves" 2>&1 | grep restore-bench; done
```

- [ ] **Step 8: Record the numbers and judge**

Write under the ruling "Restore time" as `Measured in the slice`: level, data set, `scene_ms` (headless, a floor), `restore total`, KB. **Their sum plus Task 7's and 8's share (assume the same again until measured) against `RestoreTargetSeconds`:** if it is over, report it to the controller now, because spec §6 then wants a loading screen and the user should hear it before Task 5, not after Task 12.

- [ ] **Step 9: The full round, then commit**

Run **the full round** (see "Which checks each task runs"; no `saves-check` yet).
Expected: all exit 0, the sweep inside its budgets.

```bash
git add src/OniNextgen.Simulation/Saves/ src/OniNextgen.Simulation/Level/LevelWorld.cs src/OniNextgen.Simulation/CharacterController.cs \
  src/OniNextgen.Simulation/Overlays.cs src/OniNextgen.Simulation/AttackInput.cs src/OniNextgen.Simulation/Inventory.cs \
  src/OniNextgen.Simulation/PlayerBrain.cs src/OniNextgen.Simulation/Level/ScriptCharacters.cs src/OniNextgen.Simulation/Level/Doors.cs \
  src/OniNextgen.Simulation/LevelPieceSwitch.cs src/OniNextgen.Simulation/Ai/AiNoise.cs tests/OniNextgen.Formats.Tests/Saves/State/ \
  game/src/ViewerArgs.cs game/src/PlayMode.cs game/src/Main.cs docs/superpowers/plans/2026-11-04-mid-level-saves.md
git commit -m "The save slice: a simple level world round-trips, twin runs agree, and the restore time is measured" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

**The controller reviews the slice before Tasks 5–8 start**, and reports its restore time to the user.

---

### Task 5: Fighter, controller, attacks, weapons, inventory, items, per-tick lists

**Order: Task 5, Task 6, Task 8, Task 7, on one branch, one at a time. This is the first of them.** Follow "Tasks 5–8: how the mechanical work goes" in the Definitions.

The slice saved `Fighter` (but for three fields), `CharacterController`, `OverlayPlayer`, `AttackControl`, `Inventory`. This task finishes the combat core.

**Files:**
- Modify: `src/OniNextgen.Simulation/Saves/FighterState.cs` (add to it); `partial` on `HitTest`; `tests/OniNextgen.Formats.Tests/Saves/State/StateManifest.Fighters.cs`; `tests/OniNextgen.Formats.Tests/Support/AiFights.cs` (`armory:`)
- Test (create): `tests/OniNextgen.Formats.Tests/Saves/State/FighterStateTests.cs`

**Interfaces:**
- Consumes: the hooks `Fighter.VisitWeaponAndHits`, `CombatWorld.VisitItemsAndEvents`; `Weapon.Allocate`.
- Produces: `Weapon.VisitState(v)`, `WorldItem.VisitState(v)`, `HitTest.VisitState(v)`; codecs `StateCodecs.Part`, `Hit`, `Contact`, `Shot`, `CharEvent`, `ItemEvent`.

**Owners:**

| Owner | File | Fields needing care |
|---|---|---|
| `Fighter` (finish) | `Fighter.cs` | `Weapon`: inline, see below; `LastHit`, `LastShot`: `v.Ref` with a codec. `Driver` stays pending for Task 9 |
| `CombatWorld` (finish) | `CombatWorld.cs` | `_hits`, `_shots`, `_events`, `_itemEvents`, `_late`: **per-tick lists, state at a boundary**: `AiSystem`'s Perception phase and `MeleeAi` read last tick's next tick. `_items`: list order is in `ROWS`; here visit each item. `_hitTest` |
| `Weapon` | `Weapon.cs` | **Get-only:** `Class`, `InfiniteAmmo` come from `Weapon.Allocate` (`SavedElsewhere`). **References:** `_slots` by `v.Particle`, in place. `_particles` is a bool: attached means `Tables.World.Combat.Particles`; it is the one field not to `Attach()`, which would make new slot particles. `_started` by `v.Bools`. No id: a weapon lives inline in its one holder  **Held beam (R-HeldBeam, merged from main):** `HoldSustains` is set on every `Fighter.Shoot` from the class and who holds it: derived, `Ignored` with that reason, only if the twin proves it (a save between two `Shoot`s of a held beam); `_sustaining` (the `SustainedBeam` it holds, with that class's own fields) is state: save it, and give the class a `VisitState` or an `InlinedIn` line. Add a twin-run row with the wave motion cannon held down across a save. |
| `WorldItem` | `Items.cs` | **Get-only:** `Id`, `PowerUp` from `ROWS` (`SavedElsewhere`); `Weapon` from `ROWS`, then its state here. `FadeLeft` may be `+∞`: `Float` keeps it. A gone item is a ghost, not visited |
| `HitTest` | `HitTest.cs` | `_done`: **a dictionary of a tuple with a set**, see below. `_attacker`, `_victim`: scratch filled per call: `Ignored` |
| `HitEvent` | `HitTest.cs` | Record, **shared between fields** (`attacker.LastHit = victim.LastHit = hit`; `_hits`): `CopiedByValue`. `Part` is a `TramAttack`: **inline, because `CombatWorld.Act` makes a synthetic one for throws** |
| `ShotEvent` | `ShotDamage.cs` | Record: `CopiedByValue`. `Owner` may be null |
| `CharacterEvent`, `ItemEvent` | `CombatWorld.cs` | Structs. `Fighter` may be a ghost, as may `Cause` |
| `MeleeContact` | `HitTest.cs` | Struct |
| `TramAttack` | `src/OniNextgen.Formats/Templates/Tram.cs` | Our codec for a Formats record. Every field is `ushort`: cast through `v.Int` |

**Worked examples.** A weapon held by a fighter is inline, allocated by the row's same helper:
```csharp
public sealed partial class Fighter
{
    partial void VisitWeaponAndHits(IStateVisitor v)
    {
        Weapon = v.Ref(Weapon, static (s, w) =>
        {
            var held = Weapon.Allocate(s, w);
            held.VisitState(s);
            return held;
        });
        LastHit = v.Ref(LastHit, StateCodecs.Hit);
        LastShot = v.Ref(LastShot, StateCodecs.Shot);
    }
}

public sealed partial class Weapon
{
    internal void VisitState(IStateVisitor v)
    {
        bool attached = v.Bool(_particles is not null);
        if (v.Loading) _particles = attached ? v.Tables.World.Combat.Particles : null;
        for (int i = 0; i < _slots.Length; i++) _slots[i] = v.Particle(_slots[i]);
        v.Bools(_started);
        _wantLive = v.Bool(_wantLive);
        // … _live, _delay, _shotThisPull, _putAway, _wasFire, _wasAltFire, _mode, _cooldown, _firingTicks, _releaseLeft, _phaseTicks, _pullTicks
        Magazine = v.Int(Magazine);
        // … Recoil, RecoilScale, RecoilRaisesAim, RecoilKick, Phase (v.Enum), ShotsFired
    }
}
```

An inline record of a Formats type, and a record holding it:
```csharp
public static partial class StateCodecs
{
    public static TramAttack Part(IStateVisitor v, TramAttack? p)
    {
        var bones = v.Enum(p?.Bones ?? default);
        float knockback = v.Float(p?.Knockback ?? 0);
        var flags = v.Enum(p?.Flags ?? default);
        ushort U(ushort? x) => (ushort)v.Int(x ?? 0);
        ushort damage = U(p?.Damage), start = U(p?.Start), end = U(p?.End);
        var hitType = v.Enum(p?.HitType ?? default);
        ushort hit = U(p?.HitLength), stun = U(p?.StunLength), stagger = U(p?.StaggerLength), precedence = U(p?.Precedence), extent = U(p?.ExtentIndex);
        return new TramAttack(bones, knockback, flags, damage, start, end, hitType, hit, stun, stagger, precedence, extent);
    }

    public static HitEvent Hit(IStateVisitor v, HitEvent? e)
    {
        int tick = v.Int(e?.Tick ?? 0);
        var attacker = v.Fighter(e?.Attacker)!;
        var victim = v.Fighter(e?.Victim)!;
        var attack = v.Animation(e?.Attack)!;
        var part = Part(v, e?.Part);
        int frame = v.Int(e?.Frame ?? 0);
        var outcome = v.Enum(e?.Outcome ?? default);
        int damage = v.Int(e?.Damage ?? 0);
        var reaction = v.OptEnum(e?.Reaction);
        var contact = v.Opt(e?.Contact, Contact);
        return new HitEvent(tick, attacker, victim, attack, part, frame, outcome, damage, reaction, contact);
    }

    public static MeleeContact Contact(IStateVisitor v, MeleeContact c)
    {
        int attacker = v.Int(c.AttackerBone), victim = v.Int(c.VictimBone);
        return new MeleeContact(attacker, victim, v.Vec3(c.Point));
    }
}
```

A dictionary of a tuple holding a set:
```csharp
public sealed partial class HitTest
{
    internal void VisitState(IStateVisitor v) =>
        v.Map(_done, static (s, f) => s.Fighter(f)!, static (s, d) =>
        {
            int transitions = s.Int(d.Transitions);
            var done = d.Done ?? new HashSet<(int, int)>();
            s.Set(done, static (t, x) =>
            {
                int victim = t.Int(x.Item1);
                return (victim, t.Int(x.Item2));
            }, Comparer<(int, int)>.Default);
            return (transitions, done);
        }, StateOrder.Fighters);
}
```

**Manifest lines:** remove the Fighters group's types from `PendingTypes`, and the Task 5 `Pending(...)` lines from `StateManifest.Lists.cs` (that one edit to a shared file: keep it to those lines), then:
```csharp
Elsewhere("the rows: Weapon.Allocate", "Weapon.Class", "Weapon.InfiniteAmmo");
Elsewhere("the rows: StateTables.ItemRow", "WorldItem.Id", "WorldItem.PowerUp");
Ignore("scratch, filled per call", "HitTest._attacker", "HitTest._victim");
LookupOnly["HitTest._done"] = "looked up by attacker; its inner set asked Add and Contains";
CopiedByValue.Add(typeof(HitEvent));
CopiedByValue.Add(typeof(ShotEvent));
Values[typeof(HitEvent)] = (typeof(StateCodecs), nameof(StateCodecs.Hit));
Values[typeof(ShotEvent)] = (typeof(StateCodecs), nameof(StateCodecs.Shot));
Values[typeof(CharacterEvent)] = (typeof(StateCodecs), nameof(StateCodecs.CharEvent));
Values[typeof(ItemEvent)] = (typeof(StateCodecs), nameof(StateCodecs.ItemEvent));
Values[typeof(MeleeContact)] = (typeof(StateCodecs), nameof(StateCodecs.Contact));
```

- [ ] **Step 1: Check the start**

The open items of spec §11 are in `main`, and the branch started from it at `1ab1438`.
```bash
git merge-base --is-ancestor main HEAD && echo "main is in this branch"
unit --filter "FullyQualifiedName~FieldGuardTests"
```
Expected: `main is in this branch`, and the guard green. If that line does not print, `main` has moved: stop and ask the controller. On its word run `git merge main`, then add any `UNSAVED` fields the guard prints to `Saves/FighterState.cs` before anything else.

- [ ] **Step 2: Write the failing tests**

Create `FighterStateTests.cs`. Each test uses a two-fighter world on a flat floor (`LevelWorlds.Data` with a `Weapon` library armory), brings the state about by its normal path, then calls `TwinRun.Check(world, Fresh, Input, windows: 1, ticks: 300, maxGap: 1)`:
```csharp
[Fact] public void A_gun_in_mid_cycle_comes_back_with_its_cooldown_and_magazine() { /* hold Fire on a pistol; save between two shots */ }
[Fact] public void A_reload_in_progress_finishes_on_the_same_tick() { /* press Reload on an empty magazine; save at the overlay's frame 5 */ }
[Fact] public void A_dropped_weapon_still_falling_lands_on_the_same_tick() { /* DropWeapon, save at once */ }
[Fact] public void A_power_up_a_body_dropped_is_there_after_a_load() { /* kill a fighter with a shield */ }
[Fact] public void Last_ticks_hits_and_events_are_there_on_the_next_tick() { /* save on the tick a punch lands: Combat.Hits is not empty, and equal after */ }
[Fact] public void A_throw_in_progress_keeps_its_synthetic_attack() { /* AttackTests' throw; save mid-throw; Combat.Hits' Part equals */ }
[Fact] public void A_half_finished_attack_hits_each_victim_only_once_after_a_load() { /* HitTest._done: save between two parts of one attack */ }
[Fact] public void A_late_event_from_a_console_line_is_kept() { /* Scripts.Execute("chr_set_health 0 0") between ticks; _late carries it */ }
```
Write each body with the existing helpers `CombatDriver`, `CombatAnimations`, `WeaponClasses`: the comment says what to bring about; `AttackTests`, `ArmedFighterTests`, `PickupTests` show how.

**Three of these are armed: `A_gun_in_mid_cycle_comes_back_with_its_cooldown_and_magazine`, `A_reload_in_progress_finishes_on_the_same_tick`, `A_dropped_weapon_still_falling_lands_on_the_same_tick`.** `WeaponClasses.Armory()` has particles, and particle state arrives in Task 6. Write them in full now. They stay red until the end of Task 6; do not skip or weaken them.

- [ ] **Step 3: Run them to verify they fail**

Run: `unit --filter "FullyQualifiedName~FighterStateTests"`
Expected: fail: `TwinRun` parts at the first shot or punch. The deep compare skips pending fields silently, so `Fighter.Weapon` is not named: expect a parted hash with an empty list of paths.

- [ ] **Step 4: Implement, following the loop.** Hooks in `FighterState.cs`:
```csharp
public sealed partial class CombatWorld
{
    partial void VisitItemsAndEvents(IStateVisitor v)
    {
        foreach (var item in _items) item.VisitState(v);
        v.List(_hits, static (s, e) => StateCodecs.Hit(s, e));
        v.List(_shots, static (s, e) => StateCodecs.Shot(s, e));
        v.List(_events, StateCodecs.CharEvent);
        v.List(_itemEvents, StateCodecs.ItemEvent);
        v.List(_late, StateCodecs.CharEvent);
        _hitTest.VisitState(v);
    }
}
```

- [ ] **Step 5: Run the guard and the tests until green**

Run: `unit --filter "FullyQualifiedName~FieldGuardTests|FullyQualifiedName~FighterStateTests|FullyQualifiedName~SliceTests"`
Expected: all passed but the three armed tests, which fail because particles are pending. Any other failure is yours to fix.

- [ ] **Step 6: Check, then commit**

```bash
unit
dotnet build game/OniNextgen.Game.csproj
WALK_HEADLESS=1 bash scripts/walk-check.sh
DUEL_HEADLESS=1 bash scripts/duel-check.sh
RANGE_HEADLESS=1 bash scripts/range-check.sh
git add src/OniNextgen.Simulation/Saves/FighterState.cs src/OniNextgen.Simulation/HitTest.cs tests/OniNextgen.Formats.Tests/Saves/State/ tests/OniNextgen.Formats.Tests/Support/AiFights.cs
git commit -m "Saves: weapons, items, the hit test and last tick's events" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```
Expected of `unit`: only the three armed tests fail, and the scripts exit 0. Say so in your report: the next task, Task 6, makes them pass.

---

### Task 6: Particles, emitters, attached tracks, slots

**Order: Task 5, Task 6, Task 8, Task 7, on one branch, one at a time. This is the second: Task 5 is done, and its three armed tests are still red. They must pass at the end of this task.** Follow "Tasks 5–8: how the mechanical work goes" in the Definitions.

**Files:**
- Create: `src/OniNextgen.Simulation/Saves/ParticleState.cs`
- Modify: `partial` on `EmitterState`, `AnimationParticles`, `DaodanParticles`; `tests/OniNextgen.Formats.Tests/Saves/State/StateManifest.Particles.cs`
- Test (create): `tests/OniNextgen.Formats.Tests/Saves/State/ParticleStateTests.cs`

**Interfaces:**
- Consumes: hook `CombatWorld.VisitParticles`; `v.Particle`, `v.ParticleClass`, `Particle.Ghost`, `ParticleWorld.Allocate` (Task 3).
- Produces: `ParticleWorld.VisitState`, `Particle.VisitState`, `EmitterState.VisitState`, `AnimationParticles.VisitState`, `DaodanParticles.VisitState`; codec `StateCodecs.ParticleHit`.

**Owners:**

| Owner | File | Fields needing care |
|---|---|---|
| `ParticleWorld` | `ParticleWorld.cs` | `_particles`: order and existence from `ROWS`; here `foreach (var p in _particles) p.VisitState(v)`. `_withAiRadius`, `_impactDecals`: lists of `v.Particle`. `Random`: **one generator for all particles,** `v.Rng`. `_live`, `_depth`, `_nextId`, `_stopList`, `Dropped`, `Created`: ints and a bool. **`Ticks` is a `long` and the visitor has no long: `Ticks = v.Int((int)Ticks);`.** An int lasts over a year at 60 Hz. It is not `Ignored`: the host's animated textures run by it, so unsaved it restarts every video wall and blinking console at each restore. `_stepping`: `Ignored`, false between ticks. `_warnings`, `Library`, `Level`, `Fighters`, `Settings`, `Environment`, `Sounds`, `Noise`: `Ignored`, wired by constructors  **R-BeamHold:** the world's tick counter `Ticks` (`DiedTick` is compared with it by `Held`) is state: save it. |
| `Particle` | `Particle.cs`, by symbol | `TextureTickAge`: `v.Int`. **Get-only:** `Id`, `Class`, `IsSlot` from `ROWS`; `Floats`, `Colors`, `Off`, `EnableBelow`, `DisableBelow` in place by `v.Floats`, `v.UInts`, `v.Bools`, whose length the constructor fixes from the class; `Emitters` in place, one `VisitState` each. **References:** `Owner`, `Shooter`, `Attractor`, `EmittedTowards` by `v.Fighter`; `Link`, `Parent` by `v.Particle`. `Struck`: **null until the first hit,** see below. `LastHit`: `v.Opt` with a codec. `DecalPiece`: `v.Opt` with `Piece`. `StartSweepAt`, `SweepOrigin`: `v.OptVec3`. `LifeLeft` may be `+∞`. **`Flare*` four fields:** written by the host, read by nothing in the simulation: `Ignored`. New fields from the texture and blend work: the guard will say  **R-BeamHold:** `DiedTick` (long) and `BrokenLink` (`v.Particle`, may be a ghost) are state; `Particle.Ghost` takes `DiedTick`, the ghost row and `GhostFields[typeof(Particle)]` (`StateManifest.Lists.cs`) gain `"DiedTick"`. |
| `EmitterState` | `ParticleEmitters.cs` | `LastEmitted` by `v.Particle`, may be a dead one (a ghost). `NextInterval` may be NaN: `Float` keeps its bits |
| `ParticleHit` | `ParticleCollision.cs` | Struct. `Victim` may be a ghost. `Piece` nullable |
| `AnimationParticles`, its `Track` | `MeleeEffects.cs` | `_tracks`, `Track.Live` are `SortedDictionary` since Task 3. `Track.Tried`: `v.Set`, `LookupOnly` |
| `DaodanParticles` | `MeleeEffects.cs` | `_live`: a `SortedDictionary` of a list of tuples |

**Environment particles:** `EnvironmentParticle.Live` and turrets' slots are references to particles and are visited by their owners in Task 8. Nothing here may drop a particle: all draw from one generator (audit §4).

**Worked examples:**
```csharp
public sealed partial class Particle
{
    internal void VisitState(IStateVisitor v)
    {
        Placed = v.Bool(Placed);
        TextureTickAge = v.Int(TextureTickAge);
        Position = v.Vec3(Position);
        Orientation = v.Quat(Orientation);
        Owner = v.Fighter(Owner);
        Link = v.Particle(Link);
        DecalPiece = v.Opt(DecalPiece, static (s, k) => s.Piece(k));
        LastHit = v.Opt(LastHit, StateCodecs.ParticleHit);
        if (v.Bool(Struck is not null))
        {
            Struck ??= new List<Fighter>();
            v.List(Struck, static (s, f) => s.Fighter(f)!);
        }
        else Struck = null;
        v.Floats(Floats);
        v.UInts(Colors);
        v.Bools(Off);
        v.Floats(EnableBelow);
        v.Floats(DisableBelow);
        foreach (var e in Emitters) e.VisitState(v);
        // … and the rest of the fields, top to bottom
    }
}

public sealed partial class AnimationParticles
{
    internal void VisitState(IStateVisitor v) =>
        v.Map(_tracks, static (s, f) => s.Fighter(f)!, static (s, t) =>
        {
            t ??= new Track();
            t.Transitions = s.Int(t.Transitions);
            s.Map(t.Live, static (u, k) => u.Int(k), static (u, p) => u.Particle(p)!, StateOrder.Ints);
            s.Set(t.Tried, static (u, k) => u.Int(k), StateOrder.Ints);
            return t;
        }, StateOrder.Fighters);
}
```

The hook:
```csharp
public sealed partial class CombatWorld
{
    partial void VisitParticles(IStateVisitor v)
    {
        Particles.VisitState(v);
        AnimationParticles.VisitState(v);
        DaodanParticles.VisitState(v);
    }
}
```

**Manifest lines:** remove the group from `PendingTypes` and the Task 6 `Pending(...)` line from `StateManifest.Lists.cs`; also:
```csharp
Elsewhere("the rows: StateTables.ParticleRow", "Particle.Id", "Particle.Class", "Particle.IsSlot");
Ignore("written by the host, read by nothing in the simulation (R-Flare)", "Particle.FlareVisibility", "Particle.FlareTested", "Particle.FlareNextTest", "Particle.FlareSeen");
Ignore("wired by the constructors", "ParticleWorld.Library", "ParticleWorld.Level", "ParticleWorld.Fighters", "ParticleWorld.Settings", "ParticleWorld.Environment", "ParticleWorld.Sounds", "ParticleWorld.Noise");
Ignore("false between ticks", "ParticleWorld._stepping");
Ignore("a log for developers", "ParticleWorld._warnings");
LookupOnly["AnimationParticles.Track.Tried"] = "asked Add and Contains only";
Values[typeof(ParticleHit)] = (typeof(StateCodecs), nameof(StateCodecs.ParticleHit));
```
The class types the walk now reaches through `ParticleClass` are static already. `Weapon._slots` starts working here, on a library that has particles, so Task 5's three armed tests must pass by the end of this task.

- [ ] **Step 1: Write the failing tests**

Create `ParticleStateTests.cs`, with `ParticleClasses` and `WeaponClasses.Library()`; each builds the state and calls `TwinRun.Check`:
```csharp
[Fact] public void A_shot_in_flight_lands_on_the_same_tick_with_the_same_numbers() { /* fire, save after 3 ticks */ }
[Fact] public void An_emitter_between_two_emissions_emits_on_the_same_tick() { /* a Continuous and a Random-rate emitter class */ }
[Fact] public void A_particle_whose_parent_has_died_still_inherits_its_attractor() { /* the ghost: ParticleActions' p.Parent?.Attractor */ }
[Fact] public void A_held_beam_whose_end_has_just_died_keeps_it_across_a_save() { /* R-BeamHold: a ribbon with a dead Link / BrokenLink / LastEmitted; save within RibbonHoldTicks of the death, twin-run past it; the end must be a ghost with DiedTick, and the ribbon must reach the same place on the same ticks */ }
[Fact] public void A_link_to_a_dead_particle_clears_as_before() { /* Link to a killed one; save before StepParticle clears it */ }
[Fact] public void A_weapons_slot_particles_are_the_same_objects_the_weapon_and_the_world_hold() { /* deep compare's identity check */ }
[Fact] public void Struck_keeps_a_character_who_has_left_the_world() { /* R-OncePerChar + Combat.Remove */ }
[Fact] public void An_attached_bone_particle_is_released_on_the_same_tick_after_a_load() { /* AnimationParticles over a transition */ }
[Fact] public void Random_draws_continue_where_they_stopped() { /* a Bounce class that draws on every hit */ }
```

- [ ] **Step 2: Run them to verify they fail**

Run: `unit --filter "FullyQualifiedName~ParticleStateTests"`
Expected: fail: particles are pending, so the twin parts.

- [ ] **Step 3: Implement, following the loop**

- [ ] **Step 4: Run the guard and the tests until green**

Run: `unit --filter "FullyQualifiedName~FieldGuardTests|FullyQualifiedName~ParticleStateTests|FullyQualifiedName~FighterStateTests|FullyQualifiedName~SliceTests"`
Expected: all passed, Task 5's `A_gun_in_mid_cycle…`, `A_reload…` and `A_dropped_weapon…` among them.

- [ ] **Step 5: Check, then commit**

```bash
unit
dotnet build game/OniNextgen.Game.csproj
RANGE_HEADLESS=1 bash scripts/range-check.sh
git add src/OniNextgen.Simulation/Saves/ParticleState.cs src/OniNextgen.Simulation/ParticleEmitters.cs src/OniNextgen.Simulation/MeleeEffects.cs tests/OniNextgen.Formats.Tests/Saves/State/
git commit -m "Saves: particles, emitters, attached particles and the particle generator" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```
Expected of `unit`: all passed.

---

### Task 8: Doors through camera, text, cutscene, flow, sound state

**Order: Task 5, Task 6, Task 8, Task 7, on one branch, one at a time. This is the third: Tasks 5 and 6 are done, so turret shots are saved. Task 7 comes after this one.** Follow "Tasks 5–8: how the mechanical work goes" in the Definitions.

Every level system left. Doors and `PieceSwitch` were done in the slice. `LevelWorld._systems` is walked since the slice, so the guard and the compare reach `TriggerVolumes` and `LaserTriggers`, which have no property on `LevelWorld`: a `STALE` line on either means a misspelled key, not a dead one.

**Files:**
- Create: `src/OniNextgen.Simulation/Saves/SystemState.cs`
- Modify: `partial` on each owner below; `Sound/GameSounds.cs` (the cue methods, below); `tests/OniNextgen.Formats.Tests/Saves/State/StateManifest.Systems.cs`
- Test (create): `tests/OniNextgen.Formats.Tests/Saves/State/SystemStateTests.cs`

**Interfaces:**
- Consumes: hook `LevelWorld.VisitModal`.
- Produces: `VisitState` on each system; `StateVisit.Laser`, `Turret`, `Volume`, `Character`-keyed helpers as you need them, in this task's file; `GameSounds.Resync()` and `ParticleWorld.ResyncSounds()`, which Task 9's `LevelWorld.ResyncSounds` calls; codec `StateCodecs.Modal`, `Shown`, `Span`, `Ambient`, `Cue`, `SoundEvent`, `Checkpoint`, `Pose`, `UsePrompt`.

**Owners:**

| Owner | File | Fields needing care |
|---|---|---|
| `CharacterLifecycle`, `CorpseRing` | `Level/CharacterLifecycle.cs`, by symbol | `_deleting`: `List` of `(v.Fighter, Int)` (bomber's). `Ring`: `_bodies` `List` of `v.Fighter`; `LastRecycled`: `v.Fighter`, usually a ghost. `Slots`: `Ignored`, constructor |
| `CharacterOverrides` | `Level/CharacterOverrides.cs` | `_all`: a `SortedDictionary` since Task 3; `_lessonTick`. A film's driver is relinked in Task 9 |
| `CharacterOverride` | same | Get-only `Character`: from `v.Character`, the map's value codec makes it. `Animation`: `v.Animation`. `EnvAnim`: `v.Ref`, by `ObjectAnimation` name in `Data.Objects.Animations`. `Film`: `v.Ref`, `FilmRecord` by name in `Data.Objects.Films`. `FilmBrain`: in place, `PlayerBrain.VisitState` |
| `FilmPlayer` | `FilmPlayer.cs` | Get-only `Film`, `Mode`, `InterpTicks` go first, as constructor arguments. `_key` and the rest plain |
| `ObjectAnimationPlayer` | `Level/Scenery.cs` | Get-only `Animation`: constructor. `_step`, `Frame`, `Playing`, `Done` |
| `TriggerVolumes`, `TriggerVolumeState` | `Level/TriggerVolumes.cs` | `_all`: in place: `Flags`, `Entry`, `Inside`, `Exit`. `Parent`: `Ignored`, the constructor links it. `_inside`: a `Map` of fighter to a list by place, see below, `LookupOnly`. **`_calls`: empty between ticks:** queued and run in one `Step`: `Ignored`; confirm by reading `Step` |
| `LaserTriggers`, `LaserTriggerState` | `Level/LaserTriggers.cs` | `Frames`, `Steps`: in place. `ChangeIn`, `Active`, `Visible`, `LaserOn`, `Speed`, `Tripped`. `_beams`: rebuilt from `Frames` per step: `Ignored` if `Step` rebuilds it before any read, else `List`. `Transform`, `Trigger`: `Ignored` |
| `Turrets`, `TurretState` | `Level/Turrets.cs` | `Random`: `v.Rng`. `Slots`: `v.Particle`, in place. `Seen`: `Queue` of `Vec3`. `Target`: `v.Fighter`. `AimPoint`: `OptVec3`. The rest plain |
| `Consoles`, `ConsoleState`, `ConsoleUse` | `Level/Consoles.cs` | `_all`: in place. `_uses`: `Map` with an allocating codec, see below. `Console` get-only: constructor, by place. **Expose `internal IBrain HoldBrain => Hold;`** for Task 9 |
| `NeutralTalk`, `Memory`, `Session` | `Level/NeutralTalk.cs` | `_memory`, `_assigned` keyed by `v.Character`, may be a ghost. `Behavior`: `NeutralBehavior` by `(c.Placement…)` as `BehaviorOf` finds it; `_assigned`'s values by `NeutralId` in the data. `_session`: `v.Ref`. `TriggeredAt` get-only: constructor. `NeutralDriver`, `PlayerDriver`: `Ignored`; Task 9 links them |
| `UseAction` | `Level/UseAction.cs` | `_held`. `Prompt`, `LastUse`: derived each Objects phase, but the HUD reads `Prompt` right after a restore: save it with the codec `StateCodecs.UsePrompt` |
| `Scenery`, `SceneryInstance` | `Level/Scenery.cs` | `_objects`: in place. `Player`: `v.Ref`, may be replaced at run time by `env_setanim`, so by animation name. `Visible`, `Shade`. `_hiddenGroups`: `Set`, `LookupOnly`. `_groupShades`: `Map`, `LookupOnly`. `ShadeVersion`: **bump it once in the reader** so the host re-applies shades (spec §3). `_brokenThisTick`: per tick, cleared in Timer, read by a later phase and host: save it. `_glass`, `_pieces`: `Ignored` |
| `EnvironmentParticles`, `EnvironmentParticle` | `Level/EnvironmentParticles.cs` | By list place, in place. `Transform`: an object's pose moves it: `Mat4`. `Created`. `Live`: `v.Particle`. `Owner`, `Local`, `DecalScale`, `CreatedAtStart`: `Ignored` |
| `TextState` | `Level/TextState.cs` | `_messages`: `List` with `StateCodecs.Shown`. `Subtitle`: `v.Ref`. `_shown`, `_flashing`: `LookupOnly`, hash sorted in Task 3. **`_modalTask`: `v.Task`.** `Target`: `OptVec3`. `_calloutShown`, `_objective`, `_promptPending`, `_promptImmediate`, `_lastPrompt`, `_restoredAt`, `ObjectiveChangedAt`, `ObjectiveShownAt`, `TargetMinDistance`: plain |
| `ShownText`, `TextSpan` | `Level/TextState.cs`, `Formats/Domain/TextMarkup.cs` | Records. `Spans`: a list by value; `Colour` is `char?`: `OptInt` through a cast |
| `Cutscene`, `Insert` | `Level/Cutscene.cs` | `_inserts`, see below. `_stopEvent`: `Str`. `_fadeColor`: `Vec3`. `Flags`: `v.Enum`. The rest plain |
| `CameraDirector` | `CameraDirector.cs` | **`Pose`, `_follow`, `_from`, `_to`: `CameraPose`, a Formats struct or record: write `StateCodecs.Pose`.** `_animation`: `ObjectAnimation` by name. `CutThisTick`: per tick, read by the host right after: `Ignored` |
| `LevelFlow` | `Level/LevelFlow.cs` | `_timer`: a private enum, `v.Enum`. `Continue`: `v.Ref` with `StateCodecs.Checkpoint`; it stays saved after Task 13, for the development path. `TimerFunction`: `Str` |
| `SoundState` | `Sound/SoundState.cs` | `_slots`: array of `ScriptAmbient?`, in place with `v.Ref`. `_line`, `_lineEnds`, `Silent`. **`_events` (`SoundEvent`): `RemoveAll(Tick < now)` in Timer, read by others: save it.** `_cues`: the host's per-tick output: `Ignored` |
| `GameSounds`, `Tracks` | `Sound/GameSounds.cs` | **`_shoutRolls`: `v.Rng`, here, once.** It is not `Ignored`: unsaved, a cue-by-cue comparison parts at the first shout after a restore. `_tracks`: `Map` by fighter, `LookupOnly`. `Tracks.Overlays`: array of `(v.Animation, Int)`, in place. `_humming`: `Map` keyed by laser place; `_turretHum`: by turret place. `_conditions`: `v.Bools`. **Why at all:** a lost edge re-fires wrongly (audit §1). `_assigned`: `Ignored`, constructor |
| `ModalScreen` | `Level/LevelWorld.cs` | Record, on `LevelWorld.Modal`. `Task`: `v.Task`. `Console`: `TextConsole` by name, through the lookup in `Data.Text` that `TextState`'s command uses. Fill the hook: `partial void VisitModal(IStateVisitor v) => Modal = v.Ref(Modal, StateCodecs.Modal);`. Autosaves never hold one (§5.1), the check's `modal` row does |
| `Checkpoint`, `WeaponSlot` | `Level/LevelFlow.cs`'s neighbours | Records; by value |

**Worked examples.** A nested private type with primary-constructor arguments:
```csharp
public sealed partial class Cutscene
{
    private void VisitInserts(IStateVisitor v) => v.List(_inserts, static (s, i) => Insert.Item(s, i));

    private sealed partial class Insert
    {
        internal static Insert Item(IStateVisitor v, Insert? i)
        {
            string texture = v.Str(i?.Texture) ?? "";
            var size = v.Vec2(i?.SizeNow ?? default);
            bool mirror = v.Bool(i?.MirrorNow ?? false);
            i ??= new Insert(texture, size, mirror);
            i.Position = v.Vec2(i.Position);
            // … Steps, From, To, Leaving, Deleted, _delta, _speed, _atEnd
            return i;
        }

        private Vector2 SizeNow => size;
        private bool MirrorNow => mirror;
    }
}
```
A map whose value is a list of objects by their place in a fixed list:
```csharp
public sealed partial class TriggerVolumes
{
    public void VisitState(IStateVisitor v)
    {
        foreach (var volume in _all)
        {
            volume.Flags = v.Enum(volume.Flags);
            volume.Entry = v.Str(volume.Entry) ?? "";
            volume.Inside = v.Str(volume.Inside) ?? "";
            volume.Exit = v.Str(volume.Exit) ?? "";
        }
        v.Map(_inside, static (s, f) => s.Fighter(f)!, (s, list) =>
        {
            list ??= new List<TriggerVolumeState>();
            s.List(list, (t, volume) => _all[t.Int(volume is null ? -1 : t.Tables.PlaceOf(_all, volume))]);
            return list;
        }, StateOrder.Fighters);
    }
}
```
A value that allocates, keyed by something with no id of its own:
```csharp
public sealed partial class Consoles
{
    internal IBrain HoldBrain => Hold;

    public void VisitState(IStateVisitor v)
    {
        foreach (var c in _all)
        {
            c.Active = v.Bool(c.Active);
            c.Used = v.Bool(c.Used);
        }
        v.Map(_uses, static (s, f) => s.Fighter(f)!, static (s, u) =>
        {
            var console = s.Console(u?.Console)!;
            int slide = s.Int(u?.SlideLeft ?? 0);
            u ??= new ConsoleUse(console, slide);
            u.SlideLeft = slide;
            u.Animation = s.Animation(u.Animation);
            return u;
        }, StateOrder.Fighters);
    }
}

public sealed partial class GameSounds
{
    public void VisitState(IStateVisitor v)
    {
        v.Rng(_shoutRolls);
        var lasers = _world.System<LaserTriggers>().All;
        v.Map(_humming, (s, l) => lasers[s.Int(l is null ? -1 : s.Tables.PlaceOf(lasers, l))], static (s, on) => s.Bool(on),
            Comparer<LaserTriggerState>.Create((a, b) => a.Id.CompareTo(b.Id)));
        v.Bools(_conditions);
        // … _tracks, _turretHum
    }
}
```
**`GameSounds.Resync()`** (Task 9 calls it): a hum saved as on has no voice in a new `SoundPlayer`, and `_humming` says it need not start one. Both paths use one method for each start cue. In `Sound/GameSounds.cs`, the laser and turret loops of its step and `Condition` become:
```csharp
                string name = laser.Trigger.Class!.ActiveSound;
                if (hum) CueLaserHum(laser, index);
                else Sound.Cue(SoundCue.AmbientStop(name, SoundCue.LaserSlotBase + index));
```
```csharp
                string name = turret.Class!.ActiveSound;
                if (hum) CueTurretHum(turret, index);
                else Sound.Cue(SoundCue.AmbientStop(name, SoundCue.TurretSlotBase + index));
```
```csharp
    private void Condition(int index, bool on)
    {
        if (_conditions[index] == on) return;
        _conditions[index] = on;
        string name = ConditionName(index);
        if (name.Length == 0) return;
        if (on) CueCondition(index);
        else Sound.Cue(SoundCue.AmbientStop(name, ConditionSlotBase + index));
    }

    private string ConditionName(int index)
    {
        var names = _world.Data.GameSounds.Events.Conditions;
        return index < names.Count ? names[index] : "";
    }

    private void CueCondition(int index) => Sound.Cue(SoundCue.AmbientStart(ConditionName(index), null, ConditionSlotBase + index));

    private void CueLaserHum(LaserTriggerState laser, int index) =>
        Sound.Cue(SoundCue.AmbientStart(laser.Trigger.Class!.ActiveSound, laser.Transform.Translation, SoundCue.LaserSlotBase + index));

    private void CueTurretHum(TurretState turret, int index) =>
        Sound.Cue(SoundCue.AmbientStart(turret.Class!.ActiveSound, turret.Transform.Translation, SoundCue.TurretSlotBase + index));

    /// <summary>After a restore: the hums and conditions on now cue their start once; the new sound player has no voices (spec §4.2).</summary>
    internal void Resync()
    {
        int index = 0;
        foreach (var laser in _world.System<LaserTriggers>().All)
        {
            if (_humming.GetValueOrDefault(laser)) CueLaserHum(laser, index);
            index++;
        }
        index = 0;
        foreach (var turret in _world.Turrets.All)
        {
            if (_turretHum.GetValueOrDefault(turret)) CueTurretHum(turret, index);
            index++;
        }
        for (int i = 0; i < _conditions.Length; i++)
            if (_conditions[i] && ConditionName(i).Length > 0) CueCondition(i);
    }
```
Particles' ambients have the same need: `Particle.Ambient` non-null means a voice is wanted. `ParticleActions` cues it at its `AmbientSound` action: **`ParticleWorld.ResyncSounds()` cues it again for each living particle with one.** Add that in this task's file, called by the same path.

**Manifest lines:** the table's `Ignored` and `LookupOnly` entries; remove the group and `LevelWorld.Modal`.

- [ ] **Step 1: Write the failing tests**

Create `SystemStateTests.cs`. Each brings the state about through its script commands, as the system's own tests do (`ConsoleTests`, `LaserTriggerTests`, `CutsceneTests`, `TextState` via `ObjectiveTests`, `SceneryTests`, `FilmPlayerTests`, `NeutralTalkTests`, `LevelFlowTests`), then `TwinRun.Check` with `windows: 1, maxGap: 1`:
```csharp
[Fact] public void A_body_counting_down_to_its_delete_is_deleted_on_the_same_tick() { /* a DeleteDelay class: _deleting */ }
[Fact] public void A_console_use_finishes_on_the_same_tick() { /* ConsoleTests: she uses a console; save while SlideLeft > 0 */ }
[Fact] public void A_film_keeps_playing_from_its_frame() { /* FilmPlayerTests: a character plays a film; save between two of its keys */ }
[Fact] public void An_env_animation_runs_on_and_gives_her_facing_back() { /* EnvAnimTests: env_setanim moves her; save mid-animation; compare Frame and her facing at its end */ }
[Fact] public void A_trigger_volume_she_stands_in_does_not_fire_its_entry_again() { /* R-TrigVol: the key one */ }
[Fact] public void A_laser_cycle_and_a_turrets_aim_and_shots_are_the_same() { /* LaserTriggerTests: trig_activate, save mid-cycle; TurretTests: turret_activate with a target, save between two shots */ }
[Fact] public void A_neutral_conversation_goes_on_from_its_line() { /* NeutralTalkTests: save between two lines. It may need Task 7's brains: write it in full here; if it stays red, it finishes in Task 7 */ }
[Fact] public void Messages_subtitles_and_the_objective_are_there_after_a_load() { /* TextStateTests, ObjectiveTests: message with time left, a subtitle, objective_set; compare what the HUD reads */ }
[Fact] public void A_fade_a_letterbox_and_a_portrait_insert_continue() { /* CutsceneTests: fade_out, letterbox, cinematic_start; save during all three */ }
[Fact] public void A_camera_blend_and_an_orbit_continue() { /* CameraDirectorTests: cm_interpolate, save mid-blend; cm_orbit, save mid-orbit; compare Pose every tick */ }
[Fact] public void A_countdown_ends_on_the_same_tick_and_runs_its_function_once() { /* LevelFlowTests: timer_start with a function that counts; save before its end; the count is 1 in both worlds */ }
[Fact] public void A_modal_screen_stays_and_its_task_goes_on_when_it_is_dismissed() { /* TextStateTests: splash_screen stalls a task; save it open, dismiss in both, the task runs on the same tick */ }
[Fact] public void An_ambient_and_a_line_of_dialogue_in_progress_are_kept_and_the_cue_list_starts_clean() { /* GameSoundTests: an ambient, a line through chr_talk; after Restore, Sound.Cues is empty and DialogueEndsAt equal */ }
[Fact] public void A_hum_edge_does_not_fire_twice_after_a_load() { /* a side-effect test: count AmbientStart cues */ }
[Fact] public void Glass_a_shot_broke_stays_broken_and_its_piece_is_told_to_the_collision() { /* SceneryTests: env_broken; after Restore the box collision has the piece off */ }
[Fact] public void Resync_cues_every_hum_that_is_on_exactly_once() { /* LaserTriggerTests, TurretTests: a laser and a turret with ActiveSound and a condition on; Resync; one AmbientStart per slot */ }
```
Empty bodies fail review: each comment says how to bring it about, from the tests it names.

- [ ] **Step 2: Run them to verify they fail**

Run: `unit --filter "FullyQualifiedName~SystemStateTests"`
Expected: fail: the systems are pending.

- [ ] **Step 3: Implement, following the loop**

- [ ] **Step 4: Run the guard and the tests until green**

Run: `unit --filter "FullyQualifiedName~FieldGuardTests|FullyQualifiedName~SystemStateTests|FullyQualifiedName~SliceTests"`
Expected: all passed. `A_neutral_conversation_goes_on_from_its_line` alone may stay red, if what it fails on is a brain; Task 7 finishes it. Say so in your report.

- [ ] **Step 5: Check, then commit**

```bash
unit
dotnet build game/OniNextgen.Game.csproj
SCRIPT_HEADLESS=1 bash scripts/script-check.sh
git add src/OniNextgen.Simulation/Saves/SystemState.cs src/OniNextgen.Simulation/Level/ src/OniNextgen.Simulation/Sound/ src/OniNextgen.Simulation/CameraDirector.cs src/OniNextgen.Simulation/FilmPlayer.cs \
  tests/OniNextgen.Formats.Tests/Saves/State/
git commit -m "Saves: every level system, from trigger volumes to the camera, text, cutscene and sound state" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 7: Brains, AI memory, melee, guns, bosses, dodge, nav, followers, tokens, noise

**Order: Task 5, Task 6, Task 8, Task 7, on one branch, one at a time. This is the last: Tasks 5, 6 and 8 are done, so guns, particles and consoles are all saved, and Task 8's neutral conversation test finishes here.** Follow "Tasks 5–8: how the mechanical work goes" in the Definitions.

The largest task, about 300 fields. `AiNoiseChannel` was done in the slice.

**Files:**
- Create: `src/OniNextgen.Simulation/Saves/AiState.cs`
- Modify: `partial` on each owner below; `tests/OniNextgen.Formats.Tests/Saves/State/StateManifest.Ai.cs`
- Test (create): `tests/OniNextgen.Formats.Tests/Saves/State/AiStateTests.cs`

**Interfaces:**
- Consumes: hooks `Fighter.VisitBrain`, `CombatWorld.VisitTokens`; `v.Door`, `v.Console`.
- Produces: `VisitState` on each owner; codecs `StateCodecs.Path`, `Point`, `Route`, `Leg`, `Stamp`, `Request`; `ScriptedBrains.VisitState`, `AiSystem.VisitState`, `NavSystem.VisitState`. **`PathFollower.Item(IStateVisitor v, PathFollower? f, LevelWorld world, Fighter self, Action<PathFollower> wire)`**, the one follower codec (Task 9 uses it for the player's errand), and `PathFollower.VisitState(IStateVisitor v, LevelWorld world, Fighter self)`.

**Owners:**

| Owner | File | Fields needing care |
|---|---|---|
| `ScriptedBrains` | `Level/ScriptedBrain.cs` | `_claims`: `Map` from `v.Item` to `v.Fighter`, `StateOrder.Items`, `LookupOnly` (its loops only remove). `_unsticks`, `_pathErrors`, `_wallRuns`, `_friendlyFire`, `_gunStats`: log strings the checks read: `List` of `Str`. `_onPlayer`: `Map`. `_pathErrorWhy`: `Ignored`, a debug note |
| `ScriptedBrain` | `Level/ScriptedBrain.cs`, by symbol | **Saved by `Fighter.VisitBrain`.** `_fight`, `Ai`, `Melee`, `Gun`, `Boss`, `Search`, `Dodge`: readonly, `VisitState` each. **`_gunRandom`: `v.Rng` here, once;** `Gun`, `Search`, `Dodge` share it and list theirs in `SavedElsewhere`. `Boss`'s own generator is the primary-constructor parameter `random`: `v.Rng(random)` inside `BossMoves`. `Current`, `_errand`, `_lead`: `v.Ref` with `FollowerState`, see below. `Job`: `v.Ref` with `StateCodecs.Path`. `Alarm`: `v.Console`. `_switchTarget`, `Leader`, `_jobLeader`: `v.Fighter`. `_panicAnimations`: derived in the constructor: `Ignored`. `Character`: constructor (`SavedElsewhere`). `_flagPull`, `_flagAngle`: plain (`v.Bool`, `v.Float`). Counters (`AlarmRuns`, `ShotsFired`, …): plain ints |
| `SparringBrain` | `SparringBrain.cs` | **Its own generator `_random`, and `_gun` shares it.** `_presses`: `Queue` of a tuple. `Forced`: `v.Fighter`. `Settings`: static. `_options`: a cache by `MovementSet`: `Ignored`. `Candidate`: delegate |
| `AiBrain` | `Ai/AiBrain.cs` | `Random`: `v.Rng`. `Knowledge`, `Alert`, `Unimportant`, in place. **`Focus`: must stay the object in `Knowledge`'s list,** see below. `Body`, `CombatTarget`, `Forced`, `LookAt`, `_meleeBy`: `v.Fighter`. `Profile`, `Callouts`, `_timers`: `Ignored`, the constructor makes them. `_jobLocation`, `_play`: `OptVec3`, `OptEnum`. Delegates: skipped |
| `AiKnowledge`, `AiContact` | `Ai/AiKnowledge.cs` | `_contacts`: `List` allocating by `Character` and `FirstPostedAt`. `_timers`, `_omniscient`: `Ignored` |
| `AiAlert` | `Ai/AiAlert.cs` | `_minimum`, `_timers`: `Ignored`. Plain otherwise |
| `UnimportantCounter` | `Ai/AiHearing.cs` | `_runs`: `Map` of int to a tuple, `LookupOnly` |
| `MeleeAi` | `Ai/Combat/MeleeAi.cs` | `_random`: `v.Rng`. `Current`: by list and index in `Kit`, see below. `_self`, `_target`: `v.Fighter`. `Memory`, in place. `LastReaction`: `v.Enum`. `Kit`, `Settings`, `Ground`, `Tokens`: `Ignored`, constructor |
| `MeleeMemory` | `Ai/Combat/MeleeChooser.cs` | `_usableAt`, `_penalty`: already `SortedDictionary` |
| `MeleeTokens`, `Fight`, `Entry` | `Ai/Combat/MeleeTokens.cs` | Via `CombatWorld.VisitTokens`. `_fights`: `Map`. **`_entries[attacker]` points at its `Fight`:** save entries as `(fighter, target id, holds, expires)` and resolve the `Fight` from `_fights` when loading. `Entry.Fight` and `Fight.Target`: get-only, constructor. `_entries`: `LookupOnly` |
| `GunAi` | `Ai/Combat/GunAi.cs` | `_random`: **`SavedElsewhere`, shared.** `_groupTarget`: `v.Fighter`. `Settings`, `World`, `LineOfFire`: `Ignored`, constructor |
| `GunSearch` | `Ai/Combat/GunSearch.cs` | Primary-constructor `random`: `SavedElsewhere`, shared. `Item`: `v.Item` (a ghost when gone). `_runRolled`: `Set`, `LookupOnly`. `Rolled`: `bool?`: `Opt` by hand with `v.Bool` twice |
| `FireDodge` | `Ai/Combat/FireDodge.cs` | `random`: shared; `ai`: `Ignored`. `_shooter`: `v.Fighter`. `_alerted`: `Set`, `LookupOnly` |
| `BossMoves` | `Ai/Combat/BossMoves.cs` | `random`: **its own**, `v.Rng`. `_move`: a private enum, `v.Enum`. `_healAt` etc. plain |
| `PathFollower` | `Level/PathFollower.cs` | **Allocated at run time, closures wired there,** see below. `Path` private set, inline. `_task`: `v.Task`. `Nav`: `v.Ref`. **`Firing`, a `(Vector3 At, float Spread)?`: by hand, see below;** it is not empty between ticks, so it is not derived. `_flags`: `Ignored`, constructor. `_best` may be `+∞` |
| `NavMover` | `Nav/NavMover.cs` | `_world`, `_self`, `_ground`: `Ignored`, constructor. `_waypoints`: `List` of `Vec2`. `Route`: `v.Ref` with `StateCodecs.Route`. `WaitingFor`: `v.Door`. `YieldingTo`, `_ignore`: `v.Fighter` |
| `NavRoute`, `NavLeg` | `Nav/NavPlanner.cs` | Records. `Legs`: rebuild a list |
| `NavSystem` | `Nav/NavSystem.cs` | `_lets`, `_roomVersion`: in place. `_stamps`: `List` with `CellStamp`, which holds `Who`. `_queue`: `List` with `Request`. `_footprints[i].Solid`: in place, a fixed list. `_hints`, `_shunned`, `_targets`, `_plans`: `Map`, `LookupOnly`. `_granted`: `v.Fighter`. **`_patched` (`Dictionary<int, NavGrid>`): rebuilt, see below.** `Graph`, `Locator`, `Planner`, `Search`, `Available`, `_warned`: `Ignored` |
| `AiSystem` | `Ai/AiSystem.cs` | `_scripts`: `List` of `(v.Character, Str, Str)`. **`_fields`, `_fieldsTick`, `_acuity`:** a per-tick cache keyed on `Tick`: `Ignored` |
| `AiCallouts`, `AiTimers`, `AiProfile`, `MeleeKit`, `CompiledTechnique`, `CompiledMove`, `MeleeSettings`, `GunSettings`, `SparringSettings`, `SparringBrain.Plan`, `NavGraph`, `NavLocator`, `NavPlanner`, `RoomGridSearch`, `NavSoundField`, `MeleeGround`, `StaticNavOverlay` | | **`Static`:** data or scratch made by constructors, unchanged by a load |
| `MeleeBrain`, `GunBrain` | `Ai/Combat/` | **`Static`, reason "never in a story world: StateTables.BrainKind refuses it".** A check that needs them saved does not exist |

**Worked examples.** A follower: the constructor argument first, the closures as `Watch` wires them, then the state.
```csharp
public sealed partial class ScriptedBrain
{
    internal void VisitState(IStateVisitor v)
    {
        v.Rng(_gunRandom);
        // … every field, top to bottom
        Current = v.Ref(Current, FollowerState);
        _errand = v.Ref(_errand, FollowerState);
        _lead = v.Ref(_lead, FollowerState);
    }

    private PathFollower FollowerState(IStateVisitor v, PathFollower? f) => PathFollower.Item(v, f, _world, Character.Fighter, Watch);
}

public sealed partial class PathFollower
{
    /// <summary>A follower by value: its path, then, when loading, a new one wired by <paramref name="wire"/>, then its state.</summary>
    internal static PathFollower Item(IStateVisitor v, PathFollower? f, LevelWorld world, Fighter self, Action<PathFollower> wire)
    {
        var path = StateCodecs.Path(v, f?.Path);
        if (f is null)
        {
            f = new PathFollower(path, world.Data.Objects.Flags);
            wire(f);
        }
        f.VisitState(v, world, self);
        return f;
    }

    internal void VisitState(IStateVisitor v, LevelWorld world, Fighter self)
    {
        _wait = v.Int(_wait);
        // … _started, _arrived, _turned, _best, _stuck, Index, Finished, LockedIn, Mode (v.Enum)
        if (v.Bool(Firing.HasValue))
        {
            var at = v.Vec3(Firing.GetValueOrDefault().At);
            Firing = (at, v.Float(Firing.GetValueOrDefault().Spread));
        }
        else Firing = null;
        _task = v.Task(_task);
        Nav = v.Ref(Nav, (s, n) =>
        {
            if (n is null)
            {
                n = new NavMover(world, self);
                n.WallRun += () => WallRun?.Invoke();   // as Step's first use wires it
            }
            n.VisitState(s);
            return n;
        });
    }
}
```

A path can be made on the fly (`FlagPath`, an errand's), so it goes by value:
```csharp
public static partial class StateCodecs
{
    public static PatrolPath Path(IStateVisitor v, PatrolPath? p)
    {
        uint id = v.UInt(p?.ObjectId ?? 0);
        string name = v.Str(p?.Name) ?? "";
        int patrol = v.Int(p?.PatrolId ?? 0);
        bool nearest = v.Bool(p?.ReturnToNearest ?? false);
        var points = new List<PathPoint>(p?.Points ?? Array.Empty<PathPoint>());
        v.List(points, Point);
        return p ?? new PatrolPath(id, name, patrol, nearest, points);
    }

    public static PathPoint Point(IStateVisitor v, PathPoint p)
    {
        var type = v.Enum(p.Type);
        int flag = v.Int(p.Flag), frames = v.Int(p.Frames);
        float distance = v.Float(p.Distance), angle = v.Float(p.Angle);
        var point = v.Vec3(p.Point);
        return new PathPoint(type, flag, frames, distance, angle, point, v.Int(p.Value));
    }
}
```

Identity with a list, and an object by its place in static data:
```csharp
public sealed partial class AiContact
{
    internal static AiContact Item(IStateVisitor v, AiContact? c)
    {
        var character = v.Fighter(c?.Character);
        int first = v.Int(c?.FirstPostedAt ?? 0);
        c ??= new AiContact(character, first);
        c.LastKnown = v.Vec3(c.LastKnown);
        c.Strength = v.Enum(c.Strength);
        // … Highest, Kind, Priority, ChangedAt, EverDefinite, HurtUs, HurtAt
        return c;
    }
}

public sealed partial class AiBrain
{
    private void VisitFocus(IStateVisitor v)
    {
        // The focus is one of the contacts, unless it was just forgotten: then it is kept by value.
        int place = v.Int(Focus is null ? -1 : Knowledge.PlaceOf(Focus) is >= 0 and var at ? at : -2);
        Focus = place switch
        {
            -1 => null,
            -2 => AiContact.Item(v, Focus),
            _ => Knowledge.Contacts[place],
        };
    }
}

public sealed partial class MeleeAi
{
    private void VisitCurrent(IStateVisitor v)
    {
        int list = v.Int(Current is null ? -1 : (int)Current.List);
        int index = v.Int(Current?.Index ?? 0);
        if (!v.Loading) return;
        var all = (MeleeList)list switch { MeleeList.Action => Kit!.Actions, MeleeList.Reaction => Kit!.Reactions, _ => Kit!.Spacing };
        Current = list < 0 ? null : all.First(t => t.Index == index);
    }
}
```

`_patched`: `NavSystem` re-derives a room's patched grid from its footprints when one changes (the private method that writes `_patched[room]`). **In `VisitState`'s reader path, after `_footprints`, call that method for every room that has a footprint.** The deep compare compares `_patched` by value, so a wrong rebuild shows. (If the method turns out to compare against old state, save `_patched` by listing its rooms and rebuilding each, and record "Amended in Task 7".)

**Manifest lines:** remove the group from `PendingTypes` and the Task 7 `Pending(...)` line. The `SavedElsewhere` lines that carry the shared generator are the ones to get right:
```csharp
Elsewhere("shared: ScriptedBrain._gunRandom, or SparringBrain._random", "GunAi._random", "GunSearch.random", "FireDodge.random");
Elsewhere("the constructor: ScriptedBrain's character", "ScriptedBrain.Character");
```
The deep compare's identity check proves the sharing survives: three bodies with one generator on one side and three copies on the other is a difference.

- [ ] **Step 1: Write the failing tests**

Create `AiStateTests.cs`. Each brings a scene about with `AiFights`, `NavWorlds`, `AiWorlds`, then `TwinRun.Check`:
```csharp
[Fact] public void A_melee_fight_runs_on_blow_for_blow() { /* Brawler: 3 windows over a fight of 1800 ticks */ }
[Fact] public void A_gunfight_runs_on_shot_for_shot() { /* Gunman */ }
[Fact] public void The_three_gun_bodies_still_share_one_generator() { /* the deep compare on a fresh restore, no stepping */ }
[Fact] public void A_patrol_on_a_route_through_a_door_runs_on() { /* NavWorlds: a follower, a route, waiting at a door */ }
[Fact] public void An_alarm_run_keeps_its_console_and_its_fight_back() { /* AlarmStateTests' scene */ }
[Fact] public void A_boss_move_in_progress_finishes_on_the_same_tick() { /* BossMoves with a charged move */ }
[Fact] public void An_ai_that_saw_her_remembers_the_contact_and_its_focus_is_the_same_object() { /* Assert.Same(brain.Ai.Focus, brain.Ai.Knowledge.Contacts[0]) after */ }
[Fact] public void Attack_tokens_are_held_by_the_same_attackers_after_a_load() { /* two brawlers on one target */ }
[Fact] public void A_gun_claim_on_an_item_keeps_it_claimed() { /* GunSearchTests' scene, save mid-run */ }
[Fact] public void A_task_a_path_waits_on_is_the_same_task_after_a_load() { /* a WaitScript point; PathFollower._task */ }
[Fact] public void A_brain_constructor_during_a_restore_leaves_no_trace() { /* the deep compare right after Restore, with a job path */ }
[Fact] public void A_gunner_at_a_fire_point_keeps_its_aim_and_spread() { /* a FaceToFlagAndFire point of a path: save on a tick PathFollower.Firing is set; the deep compare and the next shot agree */ }
```

- [ ] **Step 2: Run them to verify they fail**

Run: `unit --filter "FullyQualifiedName~AiStateTests"`
Expected: fail: a brain's state is not saved, so `A_melee_fight…` parts on the first decision.

- [ ] **Step 3: Implement, following the loop.** The hooks:
```csharp
public sealed partial class Fighter
{
    partial void VisitBrain(IStateVisitor v)
    {
        if (Brain is ScriptedBrain scripted) scripted.VisitState(v);
    }
}

public sealed partial class CombatWorld
{
    partial void VisitTokens(IStateVisitor v) => MeleeTokens.VisitState(v);
}
```

- [ ] **Step 4: Run the guard and the tests until green**

Run: `unit --filter "FullyQualifiedName~FieldGuardTests|FullyQualifiedName~AiStateTests|FullyQualifiedName~SystemStateTests|FullyQualifiedName~SliceTests"`
Expected: all passed, Task 8's `A_neutral_conversation_goes_on_from_its_line` among them.

- [ ] **Step 5: Check, then commit**

```bash
unit
dotnet build game/OniNextgen.Game.csproj
AI_HEADLESS=1 bash scripts/ai-check.sh
git add src/OniNextgen.Simulation/Saves/AiState.cs src/OniNextgen.Simulation/Level/ScriptedBrain.cs src/OniNextgen.Simulation/SparringBrain.cs \
  src/OniNextgen.Simulation/Ai/ src/OniNextgen.Simulation/Level/PathFollower.cs src/OniNextgen.Simulation/Nav/NavMover.cs src/OniNextgen.Simulation/Nav/NavSystem.cs \
  tests/OniNextgen.Formats.Tests/Saves/State/
git commit -m "Saves: brains, AI memory, melee, guns, bosses, dodges, routes, followers and tokens" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 9: `LevelWorld.Restore`, driver rewire, side-effect-free load

Nothing is pending from here on. This task links what only exists after every system is loaded, and proves a whole level round-trips.

**Files:**
- Modify: `src/OniNextgen.Simulation/Saves/LevelWorld.State.cs`, `SystemState.cs`; `tests/OniNextgen.Formats.Tests/Saves/State/StateManifest.Lists.cs`; `Level/CharacterOverrides.cs`, `Level/NeutralTalk.cs`, `Level/LevelWorld.cs` (extract the closures into methods, below)
- Test (create): `tests/OniNextgen.Formats.Tests/Saves/State/RestoreTests.cs`, `RestoreRealDataTests.cs`

**Interfaces:**
- Consumes: everything so far; `Consoles.HoldBrain`, `ScriptedBrain.Watch`, `PathFollower.Item`.
- Produces: `LevelWorld.VisitDrivers`, `VisitErrand`; `LevelWorld.ResyncSounds()` (called by the host); `CharacterOverrides.FilmDriverOf(Fighter)`, `IsFilmDriver(Fighter, IBrain)`; `NeutralTalk.RelinkNeutral()`, `RelinkPlayer()`, `IsNeutralDriver(IBrain)`, `IsPlayerDriver(IBrain)`: the relink methods return the `IBrain` today's code builds inline, and keep it where today's code keeps it.

**The five kinds of driver** (`Fighter.Driver`), today's sites by symbol:

| Kind | Made in | Relinked as |
|---|---|---|
| 0 none | | `null` |
| 1 console hold | `Consoles.Use` (`Hold`) | `Consoles.HoldBrain` |
| 2 film | `CharacterOverrides.Play` | `Overrides.FilmDriverOf(f)`, the delegate over `ThinkFilm` |
| 3 neutral's approach | `NeutralTalk.Begin` | `Neutrals.RelinkNeutral()`, also stored in `session.NeutralDriver` |
| 4 player in conversation | `NeutralTalk.StepSession` | `Neutrals.RelinkPlayer()`, also stored in `session.PlayerDriver` |
| 5 player's errand | `LevelWorld.MovePlayerTo` | `ErrandDriver()`, the one place it is made |

**Code:**
```csharp
public sealed partial class LevelWorld
{
    private const int DriverNone = 0, DriverHold = 1, DriverFilm = 2, DriverNeutral = 3, DriverTalk = 4, DriverErrand = 5;

    partial void VisitDrivers(IStateVisitor v)
    {
        foreach (var f in Combat.Fighters)
        {
            int kind = v.Int(v.Loading ? 0 : DriverKind(f));
            if (!v.Loading) continue;
            f.Driver = kind switch
            {
                DriverNone => null,
                DriverHold => Consoles.HoldBrain,
                DriverFilm => Overrides.FilmDriverOf(f),
                DriverNeutral => Neutrals.RelinkNeutral(),
                DriverTalk => Neutrals.RelinkPlayer(),
                DriverErrand => ErrandDriver(),
                _ => throw new SnapshotException($"driver kind {kind}"),
            };
        }
    }

    /// <summary>What drives <paramref name="f"/>. A sixth kind added later refuses to save rather than coming back driverless.</summary>
    private int DriverKind(Fighter f)
    {
        if (f.Driver is not { } driver) return DriverNone;
        if (driver == Consoles.HoldBrain) return DriverHold;
        if (Overrides.IsFilmDriver(f, driver)) return DriverFilm;
        if (Neutrals.IsNeutralDriver(driver)) return DriverNeutral;
        if (Neutrals.IsPlayerDriver(driver)) return DriverTalk;
        if (driver == _errandDriver) return DriverErrand;
        throw new SnapshotException($"{f.Name} #{f.Id} has a driver of an unknown kind ({driver.GetType().Name}): add it to LevelWorld.DriverKind");
    }

    partial void VisitErrand(IStateVisitor v) =>
        PlayerErrand = v.Ref(PlayerErrand, (s, e) => PathFollower.Item(s, e, this, Player!, WatchErrand));

    /// <summary>After a restore: the cues a new sound player needs to hear what is already sounding (spec §4.2).</summary>
    public void ResyncSounds()
    {
        GameSounds.Resync();
        Combat.Particles.ResyncSounds();
    }
}
```
In `Level/LevelWorld.cs`, `MovePlayerTo` becomes the following; its `if` with the two `errand.X +=` lines moves into `WatchErrand`, because they close over `character`:
```csharp
    public void MovePlayerTo(FlagObject flag, bool face)
    {
        DropPlayerErrand();
        if (Player is not { } player || player.Driver is not null) return;
        var errand = new PathFollower(ScriptedBrain.FlagPath(flag, face), Data.Objects.Flags);
        WatchErrand(errand);
        PlayerErrand = errand;
        player.Driver = ErrandDriver();
    }

    private void WatchErrand(PathFollower errand)
    {
        if (Player is { } player && Characters.Of(player) is { } character)
        {
            errand.PathSkipped += (path, index) => Brains.ReportPathError(character, path, index);
            errand.WallRun += () => Brains.ReportWallRun(character, errand.Activity);
        }
    }

    private IBrain ErrandDriver() => _errandDriver ??= new DelegateBrain((_, self) => PlayerErrandIntent(self));
```
In `Level/CharacterOverrides.cs`, `Play`'s delegate moves to `FilmDriverOf(f)`, which keeps what it makes in a new `CharacterOverride.Driver` field so `IsFilmDriver(f, driver)` can ask its identity. In `Level/NeutralTalk.cs`, `Begin`'s and `StepSession`'s delegates move to `RelinkNeutral()` and `RelinkPlayer()`, which build over `_session` and store in it; `IsNeutralDriver` and `IsPlayerDriver` compare with `_session`.

**Amended in Task 9:** `NeutralTalk.RelinkSession()`, called first in `VisitDrivers`, makes a running session's drivers whoever holds them at the save, since `StepSession` asks by identity; `RelinkNeutral` and `RelinkPlayer` keep what exists (`??=`). `ResyncSounds` goes through `SoundState.OutputOnly`, because `Cue` also adds a saved `SoundEvent`. `StateVisit.Ref` now passes `default` in the reader, as its summary always said.

**Order in the file:** `LINK` comes after every system (the slice's `Sections`), so `Overrides._all` and `Neutrals._session` exist when it reads.

**Manifest:** empty `PendingTypes` and `PendingFields`. `Fighter.Driver` goes in `SavedElsewhere` ("the LINK section: LevelWorld.VisitDrivers"); `LevelWorld._errandDriver` (made lazily by `MovePlayerTo`; `DropPlayerErrand` compares `player.Driver == _errandDriver`) leaves `PendingFields` here too: `VisitDrivers` must link `Driver` to the world's own `_errandDriver` (made on load when a fighter's kind is `DriverErrand`), and a test must show `DropPlayerErrand` clears it after a load, then it is `Ignored` ("the one closure, made by ErrandDriver()"); `NeutralTalk.Session.NeutralDriver`, `PlayerDriver` and `CharacterOverride.Driver` in `Ignored` ("made again by the LINK section").

- [ ] **Step 1: Write the failing tests**

Create `RestoreTests.cs`:
```csharp
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>Spec §4.2, §8.3, §8.4 over whole worlds, with nothing pending.</summary>
public class RestoreTests
{
    [Fact]
    public void Nothing_is_pending()
    {
        Assert.Empty(StateManifest.PendingTypes.Keys);
        Assert.Empty(StateManifest.PendingFields.Keys);
    }

    /// <summary>The check of the check (audit §7): one changed value must be found, or the oracle is blind.</summary>
    [Fact]
    public void A_changed_byte_is_found_by_the_deep_compare()
    {
        var (world, _, _) = AiFights.Brawler(AiFights.Brawl, new System.Numerics.Vector3(0, 0, 30));
        TwinRun.Steps(world, 200);
        var s = world.Capture("test");
        var comb = (byte[])s.Section("COMB").Clone();
        comb[comb.Length / 2] ^= 0x01;
        var changed = new Snapshot
        {
            GameVersion = s.GameVersion, Level = s.Level, Edition = s.Edition, Tick = s.Tick,
            Sections = s.Sections.Select(x => x.Tag == "COMB" ? (x.Tag, comb) : x).ToArray(),
        };
        var twin = LevelWorlds.World(world.Data);
        try
        {
            twin.Restore(changed);
        }
        catch (OniNextgen.Scripting.SnapshotException)
        {
            return;   // a refused snapshot is found too
        }
        Assert.NotEmpty(DeepCompare.Diff(world, twin, world.GhostsNow()));
    }

    // One test per driver kind: bring it about, restore, assert f.Driver is not null and the fighter still does what the
    // driver says, then TwinRun.Check.
    [Fact] public void A_console_hold_comes_back() { /* Consoles.Use, as ConsoleTests */ }
    [Fact] public void A_film_driver_comes_back() { /* CharacterOverrides.Play, as FilmPlayerTests */ }
    [Fact] public void A_neutrals_approach_comes_back() { /* NeutralTalk.Begin, as NeutralTalkTests */ }
    [Fact] public void A_player_in_conversation_comes_back() { /* StepSession's close case */ }
    [Fact] public void The_players_errand_comes_back_and_ends_as_it_should() { /* ai2_takecontrol 1; ai2_movetoflag; DropPlayerErrand clears the same driver */ }
    [Fact] public void An_unknown_driver_refuses_to_save() { /* f.Driver = new DelegateBrain(...): SnapshotException naming DriverKind */ }

    // Run time closures: after a restore the logs still hear them.
    [Fact] public void A_followers_path_skip_after_a_restore_reaches_the_brains_log() { /* NavMover.MaxPathErrors in a walled room; Brains.PathErrors grows in both */ }
    [Fact] public void A_wall_run_after_a_restore_reaches_the_brains_log() { /* Nav.WallRun → follower.WallRun → ReportWallRun */ }

    // Side effects: spec §10's "a sound replays, a script fires".
    [Fact] public void Restoring_runs_no_script_and_changes_no_engine_variable_handler() { /* FunctionEntered and Variables.Changed count 0, on a world mid-AI */ }
    [Fact] public void The_first_tick_after_a_restore_cues_what_the_original_cued_and_nothing_more() { /* compare Sound.Cues of both twins, every tick, over 300 ticks */ }
    [Fact] public void Resync_after_a_restore_starts_each_ambient_once() { /* a laser hum and a particle ambient */ }
}
```
Fill each stub body as its comment says, from the tests it names; every one ends in `TwinRun.Check` or an assertion on the same quantity, in both worlds. Empty bodies fail review.

Create `RestoreRealDataTests.cs`:
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>Every level of both sets on a flat floor: real classes, real scripts, real particles (spec §8.3, §8.4). Real collision is scripts/saves-check.sh's.</summary>
public class RestoreRealDataTests(ITestOutputHelper output)
{
    private static readonly int[] Levels = { 1, 2, 3, 4, 6, 8, 9, 10, 11, 12, 13, 14, 18, 19 };

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_level_restores_and_runs_on_equal()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            foreach (int number in Levels.Where(data.LevelNumbers.Contains))
            {
                using var level = LevelDataLoader.Load(data, number, armory);
                var options = new LevelWorldOptions { AutoDismissModals = true };
                BoxCollisionWorld Floor() => BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
                var floor = Floor();
                var world = new LevelWorld(level, floor, floor, options);
                world.Start();
                foreach (var p in level.Placements.Where(p => !p.IsPlayer)) world.Characters.Spawn(p.Name, force: true);
                LevelWorld Fresh()
                {
                    var box = Floor();
                    return new LevelWorld(level, box, box, options);
                }
                TwinRun.Check(world, Fresh, seed: number, windows: 2, ticks: 600, maxGap: 300);
                var bytes = world.Capture("test").ToBytes();
                output.WriteLine($"{set} level {number}: ticks {world.Tick}, {world.Combat.Fighters.Count} fighters, {world.Combat.Particles.Particles.Count} particles, {bytes.Length / 1024} KB");
            }
        }
    }
}
```

- [ ] **Step 2: Run them to verify they fail**

Run: `unit --filter "FullyQualifiedName~RestoreTests"`
Expected: `Nothing_is_pending` fails on `Fighter.Driver`, `LevelWorld.PlayerErrand`, `LevelWorld._errandDriver`.

- [ ] **Step 3: Implement** the code above and the extractions; empty the manifest's pending lists. With nothing pending, tighten the slice's real-data test: in `SliceRealDataTests.cs`, replace `Assert.DoesNotContain(snapshot.DifferingSections(b.Capture("test")), tag => tag != "ROWS");` with `Assert.Equal(bytes, b.Capture("test").ToBytes());`.

- [ ] **Step 4: Run the unit tests**

Run: `unit --filter "FullyQualifiedName~FieldGuardTests|FullyQualifiedName~RestoreTests|FullyQualifiedName~SliceTests|FullyQualifiedName~StateTests"`
Expected: all passed.

- [ ] **Step 5: Run the real data**

Run: `real --filter "FullyQualifiedName~RestoreRealDataTests|FullyQualifiedName~SliceRealDataTests" --logger "console;verbosity=detailed"`
Expected: pass on every level of both sets. A failure's message gives the first tick and the path. **This is where a missed trap shows up:** fix the owner, do not add it to `Ignored` unless its value is truly derived, and add a unit test that reproduces the path.

- [ ] **Step 6: Check, then commit**

```bash
unit
dotnet build game/OniNextgen.Game.csproj
LEVELS_HEADLESS=1 LEVELS_LEVELS="1 2" bash scripts/levels-check.sh
git add src/OniNextgen.Simulation/Saves/ src/OniNextgen.Simulation/Level/LevelWorld.cs src/OniNextgen.Simulation/Level/CharacterOverrides.cs src/OniNextgen.Simulation/Level/NeutralTalk.cs tests/OniNextgen.Formats.Tests/Saves/State/
git commit -m "Saves: a whole level restores: drivers and run-time closures relinked, every level of both sets runs on equal" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 10: Host: restore path, pieces, camera, sound resync, slot files, menus, death flow

**Files:**
- Create: `game/src/Saves/SnapshotFiles.cs`, `game/src/Saves/CarryRecord.cs` (pure C#; the test project compiles `game/src/Saves/**`); `game/src/Menus/ChapterSelectScreen.cs`, `game/src/Menus/EarlierAutosaveScreen.cs`; `scripts/menu-runs/chapter-select.txt`
- Modify: `game/src/PlayMode.cs`, `PlayCamera.cs`, `LevelObjectsView.cs`, `SoundPlayer.cs` (no change if the cues suffice), `Main.cs`; `game/src/Menus/MainMenu.cs`, `SlotScreen.cs`, `PauseMenu.cs`, `Menus/Model/MenuScreenIds.cs`; `game/src/Saves/SaveSlot.cs` (`ChapterEntry`, `ChapterList`), `SaveSlots.cs`, `SaveSlotFiles.cs` (`SnapshotFolder`, `Delete`); `game/text/strings.tsv`
- Test (create): `tests/OniNextgen.Formats.Tests/Saves/SnapshotFilesTests.cs`, `CarryRecordTests.cs`; (modify) `tests/OniNextgen.Formats.Tests/Saves/SaveSlotTests.cs`, `tests/OniNextgen.Formats.Tests/Menus/MenuScreenIdTests.cs`

**Autosaves first exist in Task 11.** So in this task every snapshot list is empty and a death lands on the level's start. Continue stays as it is today, and `autosave-death.txt` and the autosave steps of `chapter-select.txt` belong to Task 11. `load` stays on the main menu beside `chapter` until Task 13 (spec §7: it goes after the gate).

**Interfaces:**
- Consumes: `LevelWorld.Capture`, `Restore`, `ResyncSounds`; `Snapshot`.
- Produces (namespace `OniNextgen.Game.Saves`):
  - `sealed record CarryRecord(int Level, int Health, int MaxHealth, int Clips, int Cells, int Hypos, int Shields, int Cloaks, bool Lsi, string? Weapon, int Magazine, string Difficulty, double PlaySeconds, string GameVersion, int FormatVersion, int Tick, DateTimeOffset Written)` with `static CarryRecord Of(LevelWorld world, string gameVersion, Difficulty d, double playSeconds, DateTimeOffset now)`, `string ToJson()`, `static CarryRecord Parse(string)`, which throws `FormatException`.
  - `sealed class SnapshotFiles(string slotFolder, Action<string> warn)`, below.
  - `enum SnapshotKind { Rolling, LevelStart, Suspend }`; `sealed record SnapshotEntry(SnapshotKind Kind, string Path, CarryRecord? Carry, int Level, int Sequence)`.
  - `PlayMode.StartRestored(LevelData data, LevelWorldOptions options, Dictionary<OniTexture, ImageTexture> textures, BuiltLevel? level, Snapshot snapshot)`; `PlayMode.CaptureNow()` returns `Snapshot`; `event Action? PlayMode.DeathFaded`; `event Action<SnapshotException>? PlayMode.RestoreFailed`; `const float DeathFadeSeconds = 1f`; `const int RestoreSettleTicks = 2`.
  - `PlayCamera.HostState()` returns `byte[]`; `PlayCamera.RestoreHost(byte[])`.
  - `LevelObjectsView.SnapAll()`.
  - `sealed record ChapterEntry(int Level, bool Available, string? UnavailableKey)`; `SaveSlot.ChapterList(IReadOnlyCollection<int> levelsInData, bool unlockAll)`; `SaveSlotFiles.SnapshotFolder(int number)`; `MenuScreenId.Chapter`, named `chapter`; `SlotPurpose.Chapter`.

**`CarryRecord`, in full:**
```csharp
using System;
using System.Text.Json;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;

namespace OniNextgen.Game.Saves;

/// <summary>
/// The small readable record beside a snapshot (spec §4.4): what she carried, so a save from another format version can still
/// start its level with them (§6.1), and what a menu row shows. Plain JSON that stays readable across game versions. Pure
/// C# (no Godot types) so the tests can compile it.
/// </summary>
public sealed record CarryRecord(int Level, int Health, int MaxHealth, int Clips, int Cells, int Hypos, int Shields, int Cloaks, bool Lsi, string? Weapon,
    int Magazine, string Difficulty, double PlaySeconds, string GameVersion, int FormatVersion, int Tick, DateTimeOffset Written)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static CarryRecord Of(LevelWorld world, string gameVersion, Difficulty difficulty, double playSeconds, DateTimeOffset now)
    {
        var p = world.Player ?? throw new InvalidOperationException("no player to carry");
        var i = p.Inventory;
        return new CarryRecord(world.Data.Number, p.Health + p.PendingHypo, p.MaxHealth, i.Clips, i.Cells, i.Hypos, i.Shields, i.Cloaks, i.Lsi, p.Weapon?.Class.Name,
            p.Weapon?.Magazine ?? 0, difficulty.ToString().ToLowerInvariant(), playSeconds, gameVersion, Snapshot.FormatVersion, world.Tick, now);
    }

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <exception cref="FormatException">It does not read, or a required field is missing.</exception>
    public static CarryRecord Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            foreach (string required in new[] { "level", "health", "maxHealth", "gameVersion", "formatVersion", "written" })
                if (!doc.RootElement.TryGetProperty(required, out _)) throw new FormatException($"no {required}");
            return JsonSerializer.Deserialize<CarryRecord>(json, Json) ?? throw new FormatException("an empty carry record");
        }
        catch (JsonException e)
        {
            throw new FormatException(e.Message);
        }
    }
}
```

**`SnapshotFiles`, in full** (spec §4.4; Review Focus 2 and 3):
```csharp
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace OniNextgen.Game.Saves;

public enum SnapshotKind { Rolling, LevelStart, Suspend }

/// <summary>One save on disk. <see cref="Carry"/> null: the carry record is missing or does not read, and the snapshot may still load.</summary>
public sealed record SnapshotEntry(SnapshotKind Kind, string Path, CarryRecord? Carry, int Level, int Sequence);

/// <summary>
/// A slot's snapshot files (plan, "File format"): the last rolling autosaves, each level's first, the suspend save. Writes are
/// atomic and on a background task; a failure warns and leaves what was there. A file that does not read is kept on disk for
/// the player to report, and passed over. Pure System.IO (no Godot types) so the tests can compile it.
/// </summary>
public sealed class SnapshotFiles(string folder, Action<string> warn)
{
    private const string Extension = ".snap", CarryExtension = ".carry.json", SuspendName = "suspend";
    private Task _writing = Task.CompletedTask;
    private readonly object _gate = new();

    public string Folder { get; } = folder;

    /// <summary>Removes what an interrupted write left. Call at the first read.</summary>
    public void CleanUp()
    {
        if (!Directory.Exists(Folder)) return;
        foreach (string temp in Directory.GetFiles(Folder, "*.tmp"))
        {
            try
            {
                File.Delete(temp);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                warn($"{temp}: {e.Message}");
            }
        }
    }

    /// <summary>Everything on disk, newest rolling first. A missing folder is no saves.</summary>
    public IReadOnlyList<SnapshotEntry> List()
    {
        if (!Directory.Exists(Folder)) return Array.Empty<SnapshotEntry>();
        var result = new List<SnapshotEntry>();
        foreach (string path in Directory.GetFiles(Folder, "*" + Extension))
        {
            string name = Path.GetFileNameWithoutExtension(path);
            var carry = ReadCarry(path);
            if (name == SuspendName) result.Add(new SnapshotEntry(SnapshotKind.Suspend, path, carry, carry?.Level ?? 0, 0));
            else if (name.StartsWith("auto-", StringComparison.Ordinal) && int.TryParse(name.AsSpan(5), NumberStyles.None, CultureInfo.InvariantCulture, out int seq))
                result.Add(new SnapshotEntry(SnapshotKind.Rolling, path, carry, carry?.Level ?? 0, seq));
            else if (name.StartsWith("level-", StringComparison.Ordinal) && int.TryParse(name.AsSpan(6), NumberStyles.None, CultureInfo.InvariantCulture, out int level))
                result.Add(new SnapshotEntry(SnapshotKind.LevelStart, path, carry, level, 0));
        }
        return result.OrderBy(e => e.Kind).ThenByDescending(e => e.Sequence).ThenBy(e => e.Level).ToList();
    }

    /// <summary>The rolling autosaves, newest first.</summary>
    public IReadOnlyList<SnapshotEntry> Rolling() => List().Where(e => e.Kind == SnapshotKind.Rolling).ToList();

    /// <summary>Queues a write and returns at once; the capture was already made on the main thread (spec §8.8).</summary>
    public void Write(SnapshotKind kind, int level, byte[] snapshot, CarryRecord carry, int keepRolling)
    {
        lock (_gate)
            _writing = _writing.ContinueWith(_ => WriteNow(kind, level, snapshot, carry, keepRolling), TaskScheduler.Default);
    }

    /// <summary>Waits for the writes queued so far (quitting, and the tests).</summary>
    public void Flush()
    {
        Task pending;
        lock (_gate) pending = _writing;
        pending.Wait();
    }

    /// <summary>Removes a save, e.g. the suspend save Continue has restored; nothing there is no error.</summary>
    public void Delete(SnapshotEntry entry)
    {
        try
        {
            File.Delete(entry.Path);
            File.Delete(CarryPath(entry.Path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            warn($"{entry.Path}: {e.Message}");
        }
    }

    private void WriteNow(SnapshotKind kind, int level, byte[] snapshot, CarryRecord carry, int keepRolling)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            string path = kind switch
            {
                SnapshotKind.Suspend => Path.Combine(Folder, SuspendName + Extension),
                SnapshotKind.LevelStart => Path.Combine(Folder, $"level-{level:00}{Extension}"),
                _ => Path.Combine(Folder, $"auto-{(Rolling().FirstOrDefault()?.Sequence ?? 0) + 1:0000}{Extension}"),
            };
            Atomic(path, f => File.WriteAllBytes(f, snapshot));
            Atomic(CarryPath(path), f => File.WriteAllText(f, carry.ToJson()));
            if (kind == SnapshotKind.Rolling)
                foreach (var old in Rolling().Skip(keepRolling)) Delete(old);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            warn($"a save could not be written: {e.Message}; the older ones stay");
        }
    }

    private static void Atomic(string path, Action<string> write)
    {
        string temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            write(temp);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private static string CarryPath(string snapshotPath) => Path.ChangeExtension(snapshotPath, null) + CarryExtension;

    private CarryRecord? ReadCarry(string snapshotPath)
    {
        string path = CarryPath(snapshotPath);
        try
        {
            return File.Exists(path) ? CarryRecord.Parse(File.ReadAllText(path)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException)
        {
            warn($"{path}: {e.Message}");
            return null;
        }
    }
}
```
A `SnapshotKind.LevelStart` write is skipped by the caller when that level's file exists: "kept permanently" (spec §6). `SaveSlotFiles.SnapshotFolder(number)` is `Path.Combine(Folder, $"slot-{number}")`, and `SaveSlotFiles.Delete` also deletes that folder. `Main` keeps `private SnapshotFiles? _files;`: `BeginSlotSession` sets it to `new SnapshotFiles(_slotFiles.SnapshotFolder(number), m => GD.PushWarning(m))` and calls `CleanUp()`, or to null when `_slotFiles` is null (slots in memory only).

**What loads what** (`Main`, a new private `RestoreOrder`; Task 11 moves it to the pure `RestoreChoice` and adds Continue's row):

| Moment | Order of tries |
|---|---|
| Death | Newest rolling (never the suspend save), `level-NN`, the level's start (spec item 9) |
| "Restart from last autosave" | Newest rolling |
| "Earlier autosave" | The chosen one of the other two |
| Chapter Select | That level's `level-NN`, else the level's start |

Each try: `File.ReadAllBytes`, `Snapshot.Parse`, `GameVersion` shown in the log, then within the level `Restore`. `SnapshotVersionException` goes straight to spec §6.1: the menu says "older version" and the level's start with the carry record's health and inventory (`LevelFlow.Apply`, with `Ignore` false and the current player start as position). Any other `SnapshotException` (`SnapshotException` from `Parse` or from `Restore`): warn, treat that file as damaged, keep it, next in the order.

**Restore path in `PlayMode`:**
```csharp
    private Snapshot? _restoring;
    private int _settleTicks;

    /// <summary>
    /// As <see cref="Start"/>, then the first physics tick restores <paramref name="snapshot"/> instead of starting the level (spec §4.2):
    /// the pieces are pushed, the doors snapped, the camera put back and what was sounding cued. <see cref="RestoreSettleTicks"/> ticks
    /// then pass with the world still, so the shapes the pieces switched reach the physics space.
    /// </summary>
    public void StartRestored(LevelData data, LevelWorldOptions options, Dictionary<OniTexture, ImageTexture> textures, BuiltLevel? level, Snapshot snapshot)
    {
        Start(data, options, textures, null, null, level);
        _restoring = snapshot;
    }

    public Snapshot CaptureNow() => _levelWorld!.Capture(BuildInfo.Label, _camera.HostState());
```
In `BeginLevel`, replace the `_levelWorld!.Start();` in the `try` with:
```csharp
            if (_restoring is { } snapshot)
            {
                _levelWorld!.Restore(snapshot);
                _restoring = null;
                _camera.RestoreHost(snapshot.Section("HOST"));
                _levelWorld.ResyncSounds();
                _settleTicks = RestoreSettleTicks;
            }
            else _levelWorld!.Start();
```
and after `SyncPieces();` in the same method: `_objects?.SnapAll(); foreach view: Snap the fighter view's interpolation`. In `_PhysicsProcess`, right after `if (_player is null) return;`:
```csharp
        if (_settleTicks > 0)
        {
            _settleTicks--;
            return;
        }
```
A `Restore` that throws lands in `BeginLevel`'s existing `catch`, which raises `StartFailed`: `Main` must treat it as a damaged file, not a level failure, so before the general one add `catch (SnapshotException e) { _player = null; RestoreFailed?.Invoke(e); return false; }`. `Main` handles `RestoreFailed` as any other damaged file: warn, keep it, next in the order, and the level's start after the last. **In `Stop()`, add `_restoring = null; _settleTicks = 0;`:** a restore must not outlive the world it was for. (`StartRestored` sets `_restoring` after `Start`, whose `Stop` runs first, so it is not lost.) The settle count is a guess until measured: the audit could not determine how soon a disabled shape reaches physics queries. **`saves-check` measures it (Task 12):** a mismatch in the first ticks after a restore means more settling.

`PlayCamera`:
```csharp
    /// <summary>What only the camera knows and the simulation depends on (spec §3): its orbit and framing.</summary>
    public byte[] HostState()
    {
        var o = new System.IO.MemoryStream();
        var w = new System.IO.BinaryWriter(o);
        foreach (float value in new[] { Yaw, Pitch, Distance, _aimBlend, _side }) w.Write(value);
        return o.ToArray();
    }

    public void RestoreHost(byte[] state)
    {
        if (state.Length < 20) return;
        var r = new System.IO.BinaryReader(new System.IO.MemoryStream(state));
        float yaw = r.ReadSingle(), pitch = r.ReadSingle(), distance = r.ReadSingle();
        _aimBlend = r.ReadSingle();
        _side = r.ReadSingle();
        Orbit(yaw, pitch, distance);
    }
```
`LevelObjectsView.SnapAll()` calls each `DoorView.Snap()` and whichever other views interpolate (consoles, lasers, turrets, scenery as `AfterTick` reads them).

**Amended in Task 10 (the sound resync):** `SoundState.OutputOnly` stamps a resync's cues as the tick before. The host reads them once on the first settle tick (with `SyncListener(1)` first: nothing has rendered yet), and the first step's `LevelPhase.Timer` then drops them. Stamped with the current tick they survive that `Timer` (`c.Tick < Tick` is false), so a read during the settle ticks starts every hum again on the first step, and without a settle read a batch run's early-returning `Step` reads them too. Measured in a temporary probe in the real game, both data sets.

**Amended in Task 10 (beside the code above):** `BeginLevel` on a restore also calls `_camera.Reset` at where she stands before `RestoreHost` (Start left the pivot at the player start), and `SyncViews`, since a save with a modal runs no tick to make the other fighters' views. `FighterView.Snap`. `PlayMode.StartCarry` holds the carry record for spec §6.1 (`CarryRecord.AtStart` makes the checkpoint). `SnapshotFiles.Earlier`, `Examine`, `SnapshotCondition`: an older-version file in "Earlier autosave" is not damaged and can be chosen. `SaveSlotFiles.TryClearForNewGame`: a new game over a used slot deletes the old game's saves, over a damaged slot `SetAsideDamaged` renames them to `slot-N.damaged-<stamp>/` beside its file, and a failure stops the new game. `PlayMode.HoldBlack`: every start from a restore order stays black until the world has begun and settled. `SaveSlots.cs` needed no change; `CarryRecord.Parse` also refuses JSON that is not an object. `scripts/menu-runs/death-restart.txt` is new; `info-screen.txt` looks at F1 within the fade, since a story game has no death screen to look at it over.

**Death flow (spec §6):** in a story session (`Kind == PlayModeKind.Story`), `AfterTicks`'s `Outcome == Lost` no longer opens `_deathScreen`: it starts a fade over `_skipFade` for `DeathFadeSeconds`, and at its end raises `DeathFaded`, on which `Main` runs the "Death" order above. Developer runs keep the death screen, for good (Task 13). The world stands still during the fade, as it does with a modal.

**Same-level restore reuses what is loaded:** `Main` keeps the last `LevelData` it gave `StartPlay` (`_levelData`); death and pause choices call `_play.StartRestored(_levelData, optionsOf(_levelData), _characterTextures, _level, snapshot)` with no `LoadLevelAsync` and no loading screen, as long as the snapshot's level is the current one. Another level goes through `LoadLevelAsync` first. If the slice measured over `RestoreTargetSeconds`, the same-level path shows `_loading` too: decided by the numbers recorded in the slice.

**Menus (spec §6):**
- `MainMenu`: **add `chapter` beside `load`,** which stays until Task 13: `Button("chapter", "menu.main.chapter", 3, () => ChapterChosen?.Invoke(), enabled: false);`, string `menu.main.chapter` ("Chapter Select", "Выбор главы"). `movies`, `training`, `settings` and `quit` move down one row (4 to 7), and `PanelRect` becomes `new(72, 168, 440, 528)` to hold the eighth button. `SetAvailable` gains `bool canChapter`, and `UpdateMainMenu` passes `canLoad` for it: enabled when any level is reached, or with Unlock all levels. `ContinueChosen` stays as today: **the Continue order and the rewrite of `new-game-continue.txt` go together, in Task 11.**
- `SlotPurpose.Chapter`, over the same slot list as `SlotPurpose.Load`: `main.ChapterChosen += () => _menu.Push(SlotList(SlotPurpose.Chapter));`. Its `Chosen` pushes `ChapterList(number)`, or for an empty slot under Unlock all levels New Game's difficulty, then `ChapterList(slot, difficulty)`, as `UnlockedDifficultyScreen` does for `LoadList`. `Main.ChapterList(int number, Difficulty? newGame = null)` mirrors `LoadList`: a chosen level with `newGame` is `StartUnlockedGame(s, difficulty, level, 0)`, else the "Chapter Select" order.
- `ChapterSelectScreen` has the same shape as `LoadScreen`, with one row per `ChapterEntry`, ids `entry0`, `entry1`…, and raises `event Action<int, int>? LevelChosen` (slot, level). `MenuScreenId.Chapter`, its name `chapter` in `MenuScreenIds.TryParse` and `Name`, and `ChapterSelectScreen => (MenuScreenId.Chapter, 0)` in `Main.ScreenOf`. A level the data set lacks is greyed out with `load.missing_level`. The rows, in `game/src/Saves/SaveSlot.cs`:
```csharp
/// <summary>One row of Chapter Select: a level reached in the slot; <paramref name="Available"/> false, with the string key saying why, when the data set lacks it (Review Focus 5).</summary>
public sealed record ChapterEntry(int Level, bool Available, string? UnavailableKey);
```
```csharp
    /// <summary>Chapter Select's rows: every level reached, in the game's order; <paramref name="unlockAll"/> adds every level of the data set.</summary>
    public IReadOnlyList<ChapterEntry> ChapterList(IReadOnlyCollection<int> levelsInData, bool unlockAll)
    {
        var levels = new SortedSet<int>(_reached.Keys);
        if (unlockAll) levels.UnionWith(LevelOrder.Numbers.Where(levelsInData.Contains));
        return levels.OrderBy(Order)
            .Select(level => levelsInData.Contains(level) ? new ChapterEntry(level, true, null) : new ChapterEntry(level, false, "load.missing_level"))
            .ToList();
    }
```
- `PauseMenu`: `restart` becomes "Restart from last autosave" (`pause.restart`, changed text, disabled with no rolling save); add `earlier` ("Earlier autosave", "Более раннее автосохранение"), pushing `EarlierAutosaveScreen`, listing the other two by level and time, disabled if none.
- Quitting from the pause menu writes the suspend save, in Task 11, with the rest of the policy.
- A damaged slot file keeps today's handling. `EarlierAutosaveScreen` tries `Snapshot.Parse` on each row as it opens: a file that fails is shown as `load.damaged` ("Damaged", "Повреждено") and cannot be chosen.
- Strings go in `game/text/strings.tsv`, English and Russian, in our own words. `StringTableTests.Every_key_used_in_game_code_exists` catches a missing one.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Saves/CarryRecordTests.cs`:
```csharp
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Game.Saves;

namespace OniNextgen.Formats.Tests.Saves;

/// <summary>Spec §4.4, §6.1: readable across game versions.</summary>
public class CarryRecordTests
{
    private static readonly CarryRecord Sample = new(8, 120, 200, 2, 0, 1, 0, 0, true, "w1_tap", 12, "normal", 3120.5, "v0.1.0 (1a2b3c4)", 1, 48211, DateTimeOffset.UnixEpoch);

    [Fact]
    public void Round_trips_through_its_json() => Assert.Equal(Sample, CarryRecord.Parse(Sample.ToJson()));

    [Fact]
    public void An_unknown_field_is_ignored_and_a_missing_one_is_a_format_error()
    {
        string extra = Sample.ToJson().Insert(1, "\"fromTheFuture\":1,");
        Assert.Equal(Sample, CarryRecord.Parse(extra));
        Assert.Throws<FormatException>(() => CarryRecord.Parse("{\"level\":8}"));
        Assert.Throws<FormatException>(() => CarryRecord.Parse("not json"));
    }

    [Fact]
    public void Of_takes_health_inventory_and_weapon_from_the_player()
    {
        var world = LevelWorlds.World(LevelWorlds.Data());
        world.Start();
        world.Player!.Inventory.Hypos = 3;
        world.Player.SetHealth(40);
        var carry = CarryRecord.Of(world, "test", Difficulty.Hard, 12, DateTimeOffset.UnixEpoch);
        Assert.Equal((world.Data.Number, 40, 3, "hard"), (carry.Level, carry.Health, carry.Hypos, carry.Difficulty));
        Assert.Null(carry.Weapon);
    }
}
```

Create `tests/OniNextgen.Formats.Tests/Saves/SnapshotFilesTests.cs`, with `TempDir` from `Support`:
```csharp
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Game.Saves;

namespace OniNextgen.Formats.Tests.Saves;

/// <summary>Spec §4.4 and Review Focus 2 and 3: atomic, rolling, and a bad disk costs nothing but a warning.</summary>
public class SnapshotFilesTests
{
    private static CarryRecord Carry(int level = 1) => new(level, 100, 200, 0, 0, 0, 0, 0, false, null, 0, "normal", 0, "test", 1, 10, DateTimeOffset.UnixEpoch);

    [Fact]
    public void Rolling_autosaves_keep_the_last_three()
    {
        using var dir = new TempDir();
        var files = new SnapshotFiles(dir.Path, _ => { });
        for (int i = 1; i <= 5; i++) files.Write(SnapshotKind.Rolling, 1, new[] { (byte)i }, Carry(), keepRolling: 3);
        files.Flush();
        var rolling = files.Rolling();
        Assert.Equal(new[] { 5, 4, 3 }, rolling.Select(e => e.Sequence));
        Assert.Equal(new byte[] { 5 }, File.ReadAllBytes(rolling[0].Path));
    }

    [Fact]
    public void A_level_start_save_and_a_suspend_save_do_not_count_as_rolling()
    {
        using var dir = new TempDir();
        var files = new SnapshotFiles(dir.Path, _ => { });
        files.Write(SnapshotKind.LevelStart, 8, new byte[] { 1 }, Carry(8), 3);
        files.Write(SnapshotKind.Suspend, 8, new byte[] { 2 }, Carry(8), 3);
        files.Flush();
        Assert.Empty(files.Rolling());
        Assert.Contains(files.List(), e => e is { Kind: SnapshotKind.LevelStart, Level: 8 });
        Assert.Contains(files.List(), e => e is { Kind: SnapshotKind.Suspend });
    }

    [Fact]
    public void A_failed_write_keeps_the_older_autosaves_and_does_not_throw()
    {
        using var dir = new TempDir();
        var warnings = new List<string>();
        var files = new SnapshotFiles(dir.Path, warnings.Add);
        files.Write(SnapshotKind.Rolling, 1, new byte[] { 1 }, Carry(), 3);
        files.Flush();
        Directory.CreateDirectory(Path.Combine(dir.Path, "auto-0002.snap"));   // the next save's name is taken by something it cannot replace
        files.Write(SnapshotKind.Rolling, 1, new byte[] { 2 }, Carry(), 3);
        files.Flush();
        Assert.NotEmpty(warnings);
        Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(Assert.Single(files.Rolling()).Path));
        Assert.Empty(Directory.GetFiles(dir.Path, "*.tmp"));
    }

    [Fact]
    public void A_missing_folder_is_no_autosaves()
    {
        using var dir = new TempDir();
        Assert.Empty(new SnapshotFiles(Path.Combine(dir.Path, "never"), _ => { }).List());
    }

    [Fact]
    public void Temporaries_of_an_interrupted_write_are_removed()
    {
        using var dir = new TempDir();
        string temp = Path.Combine(dir.Path, "auto-0001.snap.abc.tmp");
        File.WriteAllBytes(temp, new byte[] { 1 });
        new SnapshotFiles(dir.Path, _ => { }).CleanUp();
        Assert.False(File.Exists(temp));
    }

    [Fact]
    public void A_snapshot_without_a_carry_record_still_lists()
    {
        using var dir = new TempDir();
        File.WriteAllBytes(Path.Combine(dir.Path, "auto-0004.snap"), new byte[] { 1 });
        var entry = Assert.Single(new SnapshotFiles(dir.Path, _ => { }).Rolling());
        Assert.Equal(4, entry.Sequence);
        Assert.Null(entry.Carry);
    }

    [Fact]
    public void Quitting_waits_for_a_write_in_progress()
    {
        using var dir = new TempDir();
        var files = new SnapshotFiles(dir.Path, _ => { });
        files.Write(SnapshotKind.Rolling, 1, new byte[1024 * 1024], Carry(), 3);
        files.Flush();
        Assert.Equal(1024 * 1024, new FileInfo(Assert.Single(files.Rolling()).Path).Length);
    }

    /// <summary>Passing it over is <c>RestoreChoice</c>'s, Task 11: <c>A_damaged_autosave_is_passed_over_and_kept_on_disk</c>.</summary>
    [Fact]
    public void A_damaged_autosave_stays_listed_and_on_disk()
    {
        using var dir = new TempDir();
        string path = Path.Combine(dir.Path, "auto-0002.snap");
        File.WriteAllBytes(path, new byte[] { 9, 9, 9 });
        var entry = Assert.Single(new SnapshotFiles(dir.Path, _ => { }).Rolling());
        Assert.Throws<OniNextgen.Scripting.SnapshotException>(() => OniNextgen.Simulation.Snapshot.Parse(File.ReadAllBytes(entry.Path)));
        Assert.True(File.Exists(path));
    }
}
```
Add to `tests/OniNextgen.Formats.Tests/Saves/SaveSlotTests.cs`:
```csharp
    /// <summary>Review Focus 5: a slot's level the data set lacks is listed greyed out, and a chosen row must be Available.</summary>
    [Fact]
    public void A_level_the_data_set_lacks_is_not_offered()
    {
        var slot = SaveSlot.New(1, Difficulty.Normal, DateTimeOffset.UnixEpoch);
        slot.Reach(1, 0, DateTimeOffset.UnixEpoch);
        slot.Reach(3, 0, DateTimeOffset.UnixEpoch);
        Assert.Equal(new[] { new ChapterEntry(1, true, null), new ChapterEntry(3, false, "load.missing_level") }, slot.ChapterList(new[] { 1, 2 }, unlockAll: false));
        Assert.Equal(new[] { new ChapterEntry(1, true, null), new ChapterEntry(2, true, null), new ChapterEntry(3, false, "load.missing_level") }, slot.ChapterList(new[] { 1, 2 }, unlockAll: true));
    }
```

- [ ] **Step 2: Run them to verify they fail**

Run: `unit --filter "FullyQualifiedName~SnapshotFilesTests|FullyQualifiedName~CarryRecordTests|FullyQualifiedName~SaveSlotTests"`
Expected: build errors: `SnapshotFiles`, `CarryRecord`, `ChapterEntry` not found.

- [ ] **Step 3: Implement `CarryRecord`, `SnapshotFiles` and `ChapterList`**, as above. Run: `unit --filter "FullyQualifiedName~SnapshotFilesTests|FullyQualifiedName~CarryRecordTests|FullyQualifiedName~SaveSlotTests"`. Expected: all passed.

- [ ] **Step 4: Implement the host path:** `PlayMode`, `PlayCamera`, `LevelObjectsView`, `Main`. `dotnet build game/OniNextgen.Game.csproj`: 0 errors.

- [ ] **Step 5: Implement the menus and strings**, then `unit`: all passed (the string-table tests read `game/text/strings.tsv`).

- [ ] **Step 6: A menu run for Chapter Select**

Create `scripts/menu-runs/chapter-select.txt`; Task 11 adds its autosave steps:
```text
# Chapter Select beside Load (spec §6): a slot that reached level 1 offers level 1 alone, and with no autosave yet the level
# starts from its start. Our own step file for scripts/menu-check.sh.
choose new_game
choose slot0
choose hard
wait 60
pause
choose quit
choose yes
expect screen main
choose chapter
expect screen slots
choose slot0
expect screen chapter
expect focus entry0
expect absent entry1
choose entry0
expect play 1 0 hard
```
Run: `MENU_HEADLESS=1 bash scripts/menu-check.sh`
Expected: exit 0, the new run and the old alike: `load-and-delete` and `unlock-all` still pass, because Load stays until Task 13, and `new-game-continue` still passes, because Continue changes in Task 11.

- [ ] **Step 7: The look of the menu is unverified**

Seeing it needs a window (Global Constraints), so do not run this. Say in your report that the look of the main menu with Chapter Select is unverified, and give this command:
```bash
ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- --menu=main --screenshot="$HOME/dev/oni-legal-data/screenshots/saves/main.png" --settle=30 \
  --settings="$SCRATCH/settings.cfg" --save-root="$SCRATCH/saves"
```

- [ ] **Step 8: Commit**

```bash
git add game/src/Saves/SnapshotFiles.cs game/src/Saves/CarryRecord.cs game/src/Saves/SaveSlot.cs game/src/Saves/SaveSlots.cs game/src/Saves/SaveSlotFiles.cs game/src/PlayMode.cs game/src/PlayCamera.cs game/src/LevelObjectsView.cs game/src/Main.cs \
  game/src/Menus/ChapterSelectScreen.cs game/src/Menus/EarlierAutosaveScreen.cs game/src/Menus/MainMenu.cs game/src/Menus/SlotScreen.cs game/src/Menus/PauseMenu.cs game/src/Menus/Model/ game/text/strings.tsv \
  scripts/menu-runs/chapter-select.txt tests/OniNextgen.Formats.Tests/Saves/ tests/OniNextgen.Formats.Tests/Menus/
git commit -m "Restoring in the game: snapshot files, the camera, pieces, sounds; a death goes back to the last autosave; Chapter Select" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 11: Autosave policy: `CanAutosave`, fight won, rolling saves, suspend save, version message

**Files:**
- Create: `src/OniNextgen.Simulation/Saves/AutosaveRules.cs`; `game/src/Saves/RestoreChoice.cs`; `scripts/menu-runs/autosave-death.txt`, `scripts/menu-runs/suspend-continue.txt`
- Modify: `src/OniNextgen.Simulation/Level/LevelWorld.cs` (add `FightWatch` after `Cutscene`), `Level/LevelFlow.cs` (`save_game` raises the due), `Level/LevelData.cs` (`AnimationTable`), `CombatWorld.cs` (`Removed`), `Saves/StateTables.cs` (the table moves), `Saves/SystemState.cs` (`SaveDue`), `Saves/FighterState.cs` (`Removed`), `game/src/PlayMode.cs`, `game/src/Main.cs`, `game/src/HudLayer.cs` (the mark), `game/src/Saves/SaveSlot.cs` (`MarkLevelReached`), `game/src/Menus/Model/MenuScript.cs` (two steps), `game/text/strings.tsv`; `scripts/menu-runs/chapter-select.txt`, `new-game-continue.txt`
- Test (create): `tests/OniNextgen.Formats.Tests/Saves/AutosaveTests.cs`; (modify) `tests/OniNextgen.Formats.Tests/Saves/State/StateManifest.Lists.cs`, `tests/OniNextgen.Formats.Tests/Saves/SaveSlotTests.cs`, `tests/OniNextgen.Formats.Tests/Menus/MenuScriptTests.cs`

**Interfaces:**
- Consumes: `SnapshotFiles`, `CarryRecord`, `PlayMode.CaptureNow`.
- Produces: `AutosaveRules.CanAutosave(LevelWorld)`, `HealthFloor`, `MinTicksApart`, `RollingCount`; `FightWatch : ILevelSystem` with `WonDue`, `TakeDue()`, `QuietTicks`; `AutosavePolicy` with `ScriptDue()`, `ScriptPending`, `Restored(int tick)`, `Ask(int tick, bool safe, bool won)` and `Decide(LevelWorld world)`, each returning `AutosaveKind?`; `RestoreChoice.ForDeath`, `ForContinue`, `ForChapter`, `FirstGood`; `SaveSlot.MarkLevelReached(int level, DateTimeOffset now)`; `CombatWorld.Removed`; `PlayMode.AutosavePending`; menu steps `wait autosave`, `expect autosaves N`; `enum AutosaveKind { LevelStart, Script, FightWon }`; `LevelFlow.SaveDue` (a bool, saved) and `TakeSaveDue()`; `SaveCoverage` is here too, for Task 12; `event Action<Snapshot, AutosaveKind>? PlayMode.Autosaved`.

**`AutosaveRules.cs`, in full:**
```csharp
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>When saving is safe (spec §5.1) and the numbers the spec calls ours.</summary>
public static class AutosaveRules
{
    /// <summary>Ours (spec §5.1): no autosave below a quarter of her health.</summary>
    public const float HealthFloor = 0.25f;

    /// <summary>Ours (spec §5): rolling autosaves at least this far apart, script saves excepted (60 s).</summary>
    public const int MinTicksApart = 60 * 60;

    /// <summary>Spec §5: rolling autosaves kept per slot.</summary>
    public const int RollingCount = 3;

    /// <summary>All of spec §5.1, at a tick boundary.</summary>
    public static bool CanAutosave(LevelWorld world)
    {
        if (world.Outcome != LevelOutcome.Playing || world.Modal is not null || world.Player is not { Alive: true } her) return false;
        var cutscene = world.Cutscene;
        if (cutscene.InCutscene || cutscene.LetterboxOn || cutscene.Fading || cutscene.Skipping) return false;
        if (!world.InputLock.InputEnabled || world.TakeControl || her.Driver is not null) return false;
        var c = her.Controller;
        if (!c.OnFloor || c.ScriptLocked || her.Attacks.Pending is not null || her.ThrownBy is not null) return false;
        if (world.Sound.DialoguePlaying || world.Neutrals.Talking) return false;
        if (her.Health < HealthFloor * her.MaxHealth) return false;
        if (world.Flow.TimerTicksLeft is not null) return false;
        foreach (var (character, brain) in world.Ai.Ais)
            if (Threat(character.Fighter, brain, her)) return false;
        foreach (var p in world.Combat.Particles.Particles)
            if (!p.IsSlot && p.Shooter is { } shooter && shooter != her && Teams.Hostile(shooter.Team, her.Team)) return false;
        return true;
    }

    /// <summary>A hostile, non-passive, living AI alerted to or pursuing her.</summary>
    internal static bool Threat(Fighter ai, ScriptedBrain brain, Fighter her) =>
        ai.Alive && !brain.Passive && Teams.Hostile(ai.Team, her.Team)
        && (brain.Ai.Awareness == AiAwareness.Alerted || brain.State == AiState.Pursuit && brain.Ai.Focus?.Character == her);
}

/// <summary>
/// "A fight won" (spec §5.2): starts when a hostile, non-passive, living AI is in Combat or Alarm or she is in combat; counts hostile
/// deaths and damage she dealt during it; won after <see cref="QuietTicks"/> without a threat with her alive and a kill or a
/// hit to show for it. The host then saves at the first <see cref="AutosaveRules.CanAutosave"/> tick. Steps last, reads only.
/// </summary>
public sealed class FightWatch(LevelWorld world) : ILevelSystem
{
    /// <summary>Ours (spec §5.2): 4 s without a threat.</summary>
    public const int QuietTicks = 4 * 60;

    private bool _fighting, _earned;
    private int _quietFor;

    /// <summary>A fight has been won since the host last took this.</summary>
    public bool WonDue { get; private set; }

    /// <summary>The host saved: the fight's due is spent.</summary>
    public void TakeDue() => WonDue = false;

    public void Register(CommandRegistry commands) { }

    public void Step(LevelPhase phase)
    {
        if (phase != LevelPhase.Presentation || world.Player is not { } her) return;
        bool threat = her.InCombat;
        foreach (var (character, brain) in world.Ai.Ais)
        {
            var ai = character.Fighter;
            if (ai.Alive && !brain.Passive && Teams.Hostile(ai.Team, her.Team) && brain.State is AiState.Combat or AiState.Alarm) threat = true;
        }
        if (threat) _fighting = true;
        if (!_fighting) return;
        foreach (var e in world.Combat.CharacterEvents)
            if (e.Kind == CharacterEventKind.Died && Teams.Hostile(e.Fighter.Team, her.Team)) _earned = true;
        foreach (var hit in world.Combat.Hits)
            if (hit.Attacker == her && hit.Damage > 0) _earned = true;
        foreach (var shot in world.Combat.Shots)
            if (shot.Owner == her && shot.Damage > 0) _earned = true;
        _quietFor = threat ? 0 : _quietFor + 1;
        if (_quietFor < QuietTicks) return;
        if (_earned && her.Alive) WonDue = true;
        _fighting = _earned = false;
        _quietFor = 0;
    }

    public void Hash(StateHasher hasher) => hasher.Add((_fighting ? 1 : 0) | (_earned ? 2 : 0) | (WonDue ? 4 : 0));

    public void VisitState(IStateVisitor v)
    {
        _fighting = v.Bool(_fighting);
        _earned = v.Bool(_earned);
        _quietFor = v.Int(_quietFor);
        WonDue = v.Bool(WonDue);
    }
}

/// <summary>
/// Which moment is due (spec §5, §5.1): at most one save when several moments wait, script saves ignore the distance, the
/// others wait <see cref="AutosaveRules.MinTicksApart"/>. Pure: the host asks once a tick and writes on a yes.
/// </summary>
public sealed class AutosavePolicy
{
    private bool _start = true, _script;
    private int _lastSave = int.MinValue / 2;

    /// <summary>A script called <c>save_game</c>.</summary>
    public void ScriptDue() => _script = true;

    /// <summary>A script's save still waits for a safe tick.</summary>
    public bool ScriptPending => _script;

    /// <summary>The tick of a save restored from: the distance counts from it, and no start save follows a restore.</summary>
    public void Restored(int tick)
    {
        _start = false;
        _lastSave = tick;
    }

    /// <summary>What to save now, if anything. <paramref name="safe"/>: <see cref="AutosaveRules.CanAutosave"/> this tick. <paramref name="won"/>: a fight was won.</summary>
    public AutosaveKind? Ask(int tick, bool safe, bool won)
    {
        if (!safe) return null;
        AutosaveKind? kind = null;
        if (_start) kind = AutosaveKind.LevelStart;
        else if (_script) kind = AutosaveKind.Script;
        else if (won && tick - _lastSave >= AutosaveRules.MinTicksApart) kind = AutosaveKind.FightWon;
        if (kind is null) return null;
        _start = _script = false;
        _lastSave = tick;
        return kind;
    }

    /// <summary>
    /// What <paramref name="world"/> should save after this tick: takes the script's due, asks, and spends a won fight's due on a yes.
    /// The host's one way in, and the tests': a fight won that the spacing refuses keeps its due, and saves at the next allowed moment.
    /// </summary>
    public AutosaveKind? Decide(LevelWorld world)
    {
        if (world.Flow.TakeSaveDue()) ScriptDue();
        var watch = world.System<FightWatch>();
        if (Ask(world.Tick, AutosaveRules.CanAutosave(world), watch.WonDue) is not { } kind) return null;
        watch.TakeDue();
        return kind;
    }
}

/// <summary>What made an autosave. <see cref="LevelStart"/> is kept for good for Chapter Select (spec §6); the others roll.</summary>
public enum AutosaveKind { LevelStart, Script, FightWon }

/// <summary>Spec §8.7: what was live at a save moment; a row that stays at zero is a gap.</summary>
public static class SaveCoverage
{
    public static readonly IReadOnlyList<string> Rows = new[]
    {
        "throw", "film", "console-use", "neutral-talk", "alarm-run", "gun-run", "boss-move", "door-moving", "stalled-task", "modal", "cutscene",
        "countdown", "particle-with-shooter", "removed-fighter",
    };

    /// <summary>The rows live in <paramref name="world"/> now. Cheap enough to ask every tick of a check: no row walks the world's state.</summary>
    public static IEnumerable<string> Live(LevelWorld world)
    {
        var fighters = world.Combat.Fighters;
        if (fighters.Any(f => f.ThrownBy is not null)) yield return "throw";
        if (fighters.Any(world.Overrides.FilmPlaying)) yield return "film";
        if (fighters.Any(world.Consoles.Using)) yield return "console-use";
        if (world.Neutrals.Partner is not null) yield return "neutral-talk";
        if (world.Ai.Ais.Any(a => a.Brain.State == AiState.Alarm)) yield return "alarm-run";
        if (world.Ai.Ais.Any(a => a.Brain.Search.Item is not null)) yield return "gun-run";
        if (world.Ai.Ais.Any(a => a.Brain.Boss.Activity is { Length: > 0 })) yield return "boss-move";
        if (world.Doors.All.Any(d => d.Phase is DoorPhase.Opening or DoorPhase.Closing)) yield return "door-moving";
        if (world.Scripts.Tasks.Any(t => t.State == ScriptTaskState.Stalled)) yield return "stalled-task";
        if (world.Modal is not null) yield return "modal";
        if (world.Cutscene.InCutscene) yield return "cutscene";
        if (world.Flow.TimerTicksLeft is not null) yield return "countdown";
        if (world.Combat.Particles.Particles.Any(p => !p.IsSlot && p.Shooter is not null)) yield return "particle-with-shooter";
        if (world.Combat.Removed > 0) yield return "removed-fighter";
    }
}
```

**`CombatWorld.Removed`:** `public int Removed { get; private set; }`, with `Removed++;` in `CombatWorld.Remove` and `Removed = v.Int(Removed);` after `_acted` in `CombatWorld.VisitState` (`Saves/FighterState.cs`). It is not in `StateHash`. Coverage asks this and not `GhostsNow()`, which builds a `StateTables` and walks the world at 3–30 ms a walk.

`save_game` still works as it does until Task 13, and **also** sets the due: in `LevelFlow.Save`, first line after the point checks: `SaveDue = true;`. Add `public bool SaveDue { get; private set; }`, `public bool TakeSaveDue()`, and `SaveDue = v.Bool(SaveDue);` to `LevelFlow.VisitState`. `save_game` runs inside a script mid-tick, so the host looks after `Step()` returns (spec §5).

**In `PlayMode`,** at the end of `AfterTicks`, only in a story session:
```csharp
    private AutosavePolicy _autosave = new();

    /// <summary>A script's save has not been taken yet (the menu run's <c>wait autosave</c>).</summary>
    public bool AutosavePending => _levelWorld is { Flow.SaveDue: true } || _autosave.ScriptPending;

    /// <summary>Spec §5: the moments that are due and the first safe tick. The capture is here, on the main thread; the write is Main's, on a task (§8.8).</summary>
    private void Autosave(LevelWorld world)
    {
        if (_autosave.Decide(world) is not { } kind) return;
        var clock = Stopwatch.StartNew();
        var snapshot = CaptureNow();
        GD.Print($"autosave: {kind} level {world.Data.Number} tick {world.Tick}, capture {clock.Elapsed.TotalMilliseconds:0.0} ms");
        _hudLayer.ShowSaving();
        Autosaved?.Invoke(snapshot, kind);
    }
```
A `FightWon` not allowed by the 60 s spacing leaves `WonDue` set, so it saves at the next allowed moment; `Ask` returning null does not take it. **One policy per world:** the first line after `Stop();` in `PlayMode.Start` is `_autosave = new AutosavePolicy();`. Kept for the session, it would make no start save after the first level, and a fight won would wait until the tick count passed the old level's. In `BeginLevel`'s restore branch, right after `_levelWorld!.Restore(snapshot);`, add `_autosave.Restored(_levelWorld.Tick);`. `StartRestored` runs `Start` first, so `Restored` lands on the new policy. **Build the animation table at level start,** so the first capture costs no more than the others: at the end of `LevelWorld.Start` and `Restore`, `new StateTables(this).AnimationPlace(...)` is not reachable as it is per-tables; move the built table to a lazily filled field on `LevelData` (`LevelData.AnimationTable`) and touch it in `Start`.

**`Main`:** `_play.Autosaved += (s, kind) => …`: `SnapshotKind.LevelStart` if the level's file does not yet exist, writing **also** a rolling one for `AutosaveKind.LevelStart`; else `Rolling`; `slot.MarkLevelReached(level, now)` and `WriteSlot`, so `Written` goes on meaning what Continue compares. **Not `Reach(level, 0, now)`:** that would set `Last.SavePoint` to 0 in the same `AfterTicks` that records save point 2, and `until saved` and `expect continue` read that field. `Last` stays the checkpoint store's until Task 13. In `game/src/Saves/SaveSlot.cs`:
```csharp
    /// <summary>An autosave in <paramref name="level"/>: Chapter Select offers it. <see cref="Last"/> stays what it was.</summary>
    public void MarkLevelReached(int level, DateTimeOffset now)
    {
        MarkReached(level, 0);
        Written = now;
    }
``` Play time goes in the carry record and the slot file, as now (`PlaySession.TakePlaySeconds`).

**Suspend save (§5.3):** `QuitToMainMenu`, when it comes from the pause menu of a story session: unless `Cutscene.InCutscene`, `Modal`, `Cutscene.Fading` or `SkipInProgress`, write `SnapshotKind.Suspend`, then `_files.Flush()`. `ContinueGame` restores it and deletes it (the "Continue" order, below). **Never in the "Death" order.** Also `_files.Flush()` on `_ExitTree`.

**Continue (§5.3, §6) changes here, with the rewrite of `new-game-continue.txt` below:** its order is the suspend save (then delete it), newest rolling, the slot's last level's `level-NN`, the level's start with the carry record. `ContinueGame` keeps its `Slots.ContinueSlot(...)` guard, then tries `RestoreChoice.ForContinue(_files.List(), last.Level)`. A restored world's `Options.SavePoint` is 0: nothing re-enters a save point, and `save_point` comes back with the engine's variables.

**Version message (§6.1):** a `SnapshotVersionException` on Continue pushes `Confirm`-style screen `save.older_version` ("This save is from an older version. Restart this level with what she carried?"), and on yes starts the level at its start and `Flow.Apply(CheckpointFromCarry)` after `BeginLevel` (`Ignore: false`, the placement's position). The carry record's level says which; its weapon and magazine come back by `Armory`. A carry record that does not read either: the level's start with nothing carried, and the message says so.

**The indicator (§5):** `HudLayer.ShowSaving()`: `hud.saving` ("Saving", "Сохранение"), small, in a corner, 90 ticks, in the HUD's own style. Not in a modal or cutscene: `CanAutosave` already forbids those.

- [ ] **Step 1: Write the failing tests**

Create `tests/OniNextgen.Formats.Tests/Saves/AutosaveTests.cs` (`LevelWorlds`, `AiFights`). What needs a world calls `AutosavePolicy.Decide`, the one method `PlayMode.Autosave` calls, so no test repeats the host's lines. A test written with a comment is a test to write: empty bodies fail review, and Step 4's "all passed" means nothing over them.
```csharp
using System.Numerics;
using System.Reflection;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Game.Saves;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves;

public class AutosaveTests
{
    private static LevelWorld Calm()
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void) { }" }));
        world.Start();
        for (int i = 0; i < 5; i++) world.Step();
        return world;
    }

    [Fact]
    public void A_calm_world_can_autosave()
    {
        Assert.True(AutosaveRules.CanAutosave(Calm()));
    }

    /// <summary>Spec §5.1, one condition at a time: each must alone refuse.</summary>
    [Fact]
    public void Each_condition_of_can_autosave_refuses_alone()
    {
        void Refuses(Action<LevelWorld> make)
        {
            var world = Calm();
            make(world);
            Assert.False(AutosaveRules.CanAutosave(world));
        }
        Refuses(w => w.Outcome = LevelOutcome.Lost);
        Refuses(w => w.OpenModal(new ModalScreen(ModalKind.Splash, "x", null)));
        Refuses(w => w.Scripts.Execute("begin_cutscene"));
        Refuses(w => w.InputLock.InputEnabled = false);
        Refuses(w => w.TakeControl = true);
        Refuses(w => w.Player!.Driver = new DelegateBrain((_, _) => CombatIntent.None));
        Refuses(w => w.Player!.SetHealth((int)(w.Player!.MaxHealth * 0.24f)));
        Refuses(w => w.Scripts.Execute("timer_start 30 nothing"));
        Refuses(w => Set(w.Player!.Controller, "OnFloor", false));
        Refuses(w => Set(w.Player!.Controller, "ScriptLockLeft", 10));
        Refuses(w => Set(w.Player!.Attacks, "Pending", new AttackPress(false, default, false, w.Tick)));
        Refuses(w =>
        {
            Set(w.Sound, "_line", "a line");
            Set(w.Sound, "_lineEnds", w.Tick + 600);
        });
        Refuses(w =>
        {
            var enemy = w.Combat.Spawn(w.Data.Setups[LevelWorlds.PlayerClass], new Vector3(50, 0, 0), 0, IdleBrain.Instance, team: Teams.Syndicate);
            var cls = ParticleClasses.Library(ParticleClasses.New("shot").Build()).Find("shot")!;
            w.Combat.Particles.Allocate(99, cls, slot: false).Shooter = enemy;
        });

        var (fight, _, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 30));
        for (int i = 0; i < 600 && brain.Ai.Awareness != AiAwareness.Alerted; i++) fight.Step();
        Assert.Equal(AiAwareness.Alerted, brain.Ai.Awareness);
        Assert.False(AutosaveRules.CanAutosave(fight));
    }

    /// <summary>A private setter or field, for a state no short script brings about alone.</summary>
    private static void Set(object owner, string name, object? value)
    {
        const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        if (owner.GetType().GetProperty(name, All) is { } property) property.SetValue(owner, value);
        else owner.GetType().GetField(name, All)!.SetValue(owner, value);
    }

    [Fact]
    public void Exactly_a_quarter_of_her_health_may_save()
    {
        var world = Calm();
        world.Player!.SetHealth((int)MathF.Ceiling(world.Player.MaxHealth * AutosaveRules.HealthFloor));
        Assert.True(AutosaveRules.CanAutosave(world));
    }

    [Fact]
    public void The_first_safe_tick_is_the_level_start_save_and_only_once()
    {
        var p = new AutosavePolicy();
        Assert.Null(p.Ask(0, safe: false, won: false));
        Assert.Equal(AutosaveKind.LevelStart, p.Ask(1, safe: true, won: false));
        Assert.Null(p.Ask(2, safe: true, won: false));
    }

    [Fact]
    public void A_due_save_waits_for_a_safe_tick_and_two_dues_make_one_save()
    {
        var p = new AutosavePolicy();
        p.Ask(1, true, false);
        p.ScriptDue();
        Assert.Null(p.Ask(100, safe: false, won: true));
        Assert.Equal(AutosaveKind.Script, p.Ask(101, safe: true, won: true));
        Assert.Null(p.Ask(102, safe: true, won: false));
    }

    [Fact]
    public void Script_saves_ignore_the_sixty_seconds_and_a_won_fight_does_not()
    {
        var p = new AutosavePolicy();
        p.Ask(1, true, false);
        Assert.Null(p.Ask(2, safe: true, won: true));
        p.ScriptDue();
        Assert.Equal(AutosaveKind.Script, p.Ask(3, safe: true, won: false));
        Assert.Null(p.Ask(3 + AutosaveRules.MinTicksApart - 1, safe: true, won: true));
        Assert.Equal(AutosaveKind.FightWon, p.Ask(3 + AutosaveRules.MinTicksApart, safe: true, won: true));
    }

    [Fact]
    public void A_restore_makes_no_start_save_and_counts_the_distance_from_its_tick()
    {
        var p = new AutosavePolicy();
        p.Restored(5000);
        Assert.Null(p.Ask(5001, safe: true, won: true));
        Assert.Equal(AutosaveKind.FightWon, p.Ask(5000 + AutosaveRules.MinTicksApart, safe: true, won: true));
    }

    [Fact]
    public void A_save_due_when_the_level_ends_is_dropped()
    {
        var world = Calm();
        world.Outcome = LevelOutcome.Won;
        var p = new AutosavePolicy();
        p.ScriptDue();
        Assert.Null(p.Ask(world.Tick, AutosaveRules.CanAutosave(world), false));
    }

    /// <summary>The policy is per world: <c>PlayMode.Start</c> makes a new one. One kept for the session would save no later level's start.</summary>
    [Fact]
    public void A_new_level_gets_its_start_save_from_a_new_policy()
    {
        var session = new AutosavePolicy();
        Assert.Equal(AutosaveKind.LevelStart, session.Decide(Calm()));
        var next = Calm();
        Assert.Null(session.Decide(next));
        Assert.Equal(AutosaveKind.LevelStart, new AutosavePolicy().Decide(next));
    }

    [Fact]
    public void Decide_takes_a_script_save_from_the_level_and_spends_a_won_fight_only_on_a_save()
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void) { }" }));
        world.Start();
        for (int i = 0; i < 5; i++) world.Step();
        var policy = new AutosavePolicy();
        Assert.Equal(AutosaveKind.LevelStart, policy.Decide(world));
        Assert.Null(policy.Decide(world));
        world.Scripts.Execute("save_game 1");
        Assert.Equal(AutosaveKind.Script, policy.Decide(world));
        Assert.False(policy.ScriptPending);
        Assert.False(world.Flow.SaveDue);
    }

    // A fight won (spec §5.2), on AiFights.Brawler with a weak guard: bring the fight about, end it as named, count 240 quiet ticks, then read world.System<FightWatch>().WonDue.
    [Fact] public void A_kill_then_quiet_is_a_fight_won() { /* her punches kill the guard: WonDue after QuietTicks */ }
    [Fact] public void Damage_dealt_then_fleeing_out_of_the_fight_is_a_fight_won() { /* one hit lands, then teleport her far away and the guard goes passive: WonDue after QuietTicks */ }
    [Fact] public void Fleeing_without_a_kill_or_a_hit_is_not() { /* no hit lands; teleport her away, the guard goes passive: WonDue false after 2 * QuietTicks */ }
    [Fact] public void A_script_killing_the_enemy_counts() { /* chr_set_health on the guard during the fight: a Died event with Cause null, and WonDue after QuietTicks */ }
    [Fact] public void Quiet_for_one_tick_less_than_the_limit_is_not_yet() { /* as the kill above: WonDue false at QuietTicks - 1 quiet ticks, true one tick later */ }
    [Fact] public void Dying_ends_the_fight_unsaved() { /* chr_set_health on her during the fight: WonDue false after QuietTicks */ }
    [Fact] public void The_watch_is_saved_so_a_restore_mid_fight_still_counts_it() { /* TwinRun.Check over a Brawler fight, the save between the hit and the end of the quiet */ }

    private static SnapshotEntry Entry(SnapshotKind kind, int level, int sequence = 0) => new(kind, $"{kind}-{level}-{sequence}", null, level, sequence);

    private static CarryRecord Carry() => new(8, 100, 200, 0, 0, 0, 0, 0, false, null, 0, "normal", 0, "test", 1, 10, DateTimeOffset.UnixEpoch);

    // Review Focus 1, against SnapshotFiles and the "Death" order.
    [Fact]
    public void Dying_after_a_suspend_goes_to_the_last_autosave_not_the_suspend()
    {
        var all = new[] { Entry(SnapshotKind.Rolling, 8, 6), Entry(SnapshotKind.Suspend, 8), Entry(SnapshotKind.LevelStart, 8), Entry(SnapshotKind.Rolling, 8, 7) };
        Assert.Equal(new[] { all[3], all[0], all[2] }, RestoreChoice.ForDeath(all, 8));
    }

    [Fact]
    public void Dying_with_no_autosave_restarts_the_level()
    {
        // Nothing to try, so Main starts the level. Another level's rolling save and the suspend save are not tried.
        Assert.Empty(RestoreChoice.ForDeath(new[] { Entry(SnapshotKind.Suspend, 8), Entry(SnapshotKind.Rolling, 3, 2), Entry(SnapshotKind.LevelStart, 3) }, 8));
    }

    [Fact]
    public void Rolling_autosaves_keep_the_last_three_so_a_bad_one_can_be_left()
    {
        using var dir = new TempDir();
        var files = new SnapshotFiles(dir.Path, _ => { });
        for (int i = 1; i <= 5; i++) files.Write(SnapshotKind.Rolling, 8, new[] { (byte)i }, Carry(), AutosaveRules.RollingCount);
        files.Flush();
        var order = RestoreChoice.ForDeath(files.List(), 8);
        Assert.Equal(new[] { 5, 4, 3 }, order.Select(e => e.Sequence));
        Assert.Equal(4, RestoreChoice.FirstGood(order, e => e.Sequence != 5)!.Sequence);
    }

    [Fact]
    public void Continue_takes_the_suspend_save_first_and_deletes_it()
    {
        using var dir = new TempDir();
        var files = new SnapshotFiles(dir.Path, _ => { });
        files.Write(SnapshotKind.Rolling, 8, new byte[] { 1 }, Carry(), AutosaveRules.RollingCount);
        files.Write(SnapshotKind.Suspend, 8, new byte[] { 2 }, Carry(), AutosaveRules.RollingCount);
        files.Flush();
        var first = RestoreChoice.ForContinue(files.List(), 8)[0];
        Assert.Equal(SnapshotKind.Suspend, first.Kind);
        files.Delete(first);
        Assert.Equal(SnapshotKind.Rolling, RestoreChoice.ForContinue(files.List(), 8)[0].Kind);
    }

    /// <summary>Review Focus 2: <c>Main</c> tries each file as this does, so a file that does not read is left on disk and the next is offered.</summary>
    [Fact]
    public void A_damaged_autosave_is_passed_over_and_kept_on_disk()
    {
        using var dir = new TempDir();
        var files = new SnapshotFiles(dir.Path, _ => { });
        byte[] good = Calm().Capture("test").ToBytes();
        files.Write(SnapshotKind.Rolling, 8, good, Carry(), AutosaveRules.RollingCount);
        files.Flush();
        string damaged = Path.Combine(dir.Path, "auto-0002.snap");
        File.WriteAllBytes(damaged, new byte[] { 9, 9, 9 });
        var chosen = RestoreChoice.FirstGood(RestoreChoice.ForDeath(files.List(), 8), e =>
        {
            try
            {
                Snapshot.Parse(File.ReadAllBytes(e.Path));
                return true;
            }
            catch (SnapshotException)
            {
                return false;
            }
        });
        Assert.Equal(1, chosen!.Sequence);
        Assert.True(File.Exists(damaged));
    }
}
```

Add to `tests/OniNextgen.Formats.Tests/Saves/SaveSlotTests.cs`:
```csharp
    /// <summary>An autosave must not move Last: <c>until saved</c> and <c>expect continue</c> read it until Task 13.</summary>
    [Fact]
    public void Marking_a_level_reached_keeps_the_last_save_point()
    {
        var slot = SaveSlot.New(1, Difficulty.Normal, DateTimeOffset.UnixEpoch);
        slot.Reach(1, 2, DateTimeOffset.UnixEpoch);
        var later = DateTimeOffset.UnixEpoch.AddHours(1);
        slot.MarkLevelReached(3, later);
        Assert.Equal(new SavePointRef(1, 2), slot.Last);
        Assert.Equal(later, slot.Written);
        Assert.Contains(3, slot.Reached.Keys);
    }
```

**Move the order table from Task 10 into a pure class, which `Main` uses:** `tryRestore` reads and restores one entry, returning false for a damaged file after a warning; a `SnapshotVersionException` goes through it to the version message.

Create `game/src/Saves/RestoreChoice.cs`:
```csharp
using System;
using System.Collections.Generic;
using System.Linq;

namespace OniNextgen.Game.Saves;

/// <summary>
/// What is tried, in order, when she comes back (plan Task 10, "What loads what"; spec §5.3, §6). A suspend save is never a retry
/// point. An entry of level 0 lost its carry record and may be of any level; the try finds out. Pure C# (no Godot types).
/// </summary>
public static class RestoreChoice
{
    public static IReadOnlyList<SnapshotEntry> ForDeath(IReadOnlyList<SnapshotEntry> all, int level) => Autosaves(all, level).ToList();

    public static IReadOnlyList<SnapshotEntry> ForContinue(IReadOnlyList<SnapshotEntry> all, int level) =>
        all.Where(e => e.Kind == SnapshotKind.Suspend).Concat(Autosaves(all, level)).ToList();

    public static IReadOnlyList<SnapshotEntry> ForChapter(IReadOnlyList<SnapshotEntry> all, int level) =>
        all.Where(e => e.Kind == SnapshotKind.LevelStart && e.Level == level).ToList();

    /// <summary>The first entry <paramref name="tryRestore"/> accepts; null: the caller starts the level. Refused files stay on disk.</summary>
    public static SnapshotEntry? FirstGood(IEnumerable<SnapshotEntry> order, Func<SnapshotEntry, bool> tryRestore) => order.FirstOrDefault(tryRestore);

    private static IEnumerable<SnapshotEntry> Autosaves(IReadOnlyList<SnapshotEntry> all, int level) =>
        all.Where(e => e.Kind == SnapshotKind.Rolling && (e.Level == level || e.Level == 0)).OrderByDescending(e => e.Sequence)
            .Concat(all.Where(e => e.Kind == SnapshotKind.LevelStart && e.Level == level));
}
```

- [ ] **Step 2: Run them to verify they fail**

Run: `unit --filter "FullyQualifiedName~AutosaveTests"`
Expected: build errors: `AutosaveRules` not found.

- [ ] **Step 3: Implement** `AutosaveRules.cs`; `Add(new FightWatch(this))` after `Add(Cutscene = …)` in the `LevelWorld` constructor, `SaveDue`, `Removed`, `MarkLevelReached`, `RestoreChoice`. `LevelWorld._systems` is walked, so the guard reaches `FightWatch` and prints `UNSAVED FightWatch.world`. In `StateManifest.Lists.cs`, in `Core()`, add `Ignore("wiring the constructors make", "FightWatch.world");`.

- [ ] **Step 4: Run the tests**

Run: `unit --filter "FullyQualifiedName~AutosaveTests|FullyQualifiedName~FieldGuardTests|FullyQualifiedName~SaveSlotTests"`
Expected: all passed, with no empty body left. The guard is green because `FightWatch`, `SaveDue` and `Removed` are in `VisitState` and `FightWatch.world` is listed.

- [ ] **Step 5: Implement the host:** `PlayMode.Autosave`, `Main`'s handlers, Continue's order, the suspend save, the message, the mark. Then:
```bash
dotnet build game/OniNextgen.Game.csproj
grep -n "_autosave = new AutosavePolicy();" game/src/PlayMode.cs
```
Expected: 0 errors, and one line, inside `Start`.

- [ ] **Step 6: The step language and the menu runs**

In `game/src/Menus/Model/MenuScript.cs`, two steps:
```csharp
/// <summary><c>wait autosave</c>: frames pass until no script save is waiting for a safe tick and the writes queued so far are on disk.</summary>
public sealed record WaitAutosaveStep(int Line) : MenuStep(Line);

/// <summary><c>expect autosaves N</c>: the story game's slot holds at least N rolling autosaves. "At least": the level's start save and a script's may be one save or two.</summary>
public sealed record ExpectAutosavesStep(int Line, int Minimum) : MenuStep(Line);
```
In `Step`, the `wait` case becomes:
```csharp
            case "wait":
                if (words is [_, "autosave"]) return new WaitAutosaveStep(n);
                Count(words, 2, "wait FRAMES");
                return new WaitStep(n, Positive(words[1]));
```
In `Expect`, before `default`, and add `autosaves` to the `default` message's list:
```csharp
            case "autosaves":
                Count(words, 3, "expect autosaves N");
                return new ExpectAutosavesStep(n, Positive(words[2]));
```
In `Main`'s step switch, with `private const int MenuAutosaveFrames = 3600;` (a safe tick can be a whole cutscene away):
```csharp
            case WaitAutosaveStep:
                if (!_play.AutosavePending)
                {
                    _files?.Flush();
                    return (true, null);
                }
                return ++_menuFrames < MenuAutosaveFrames ? (false, null) : (false, "a script's save found no safe tick");
            case ExpectAutosavesStep expected:
                _files?.Flush();
                return Expect((_files?.Rolling().Count ?? 0) >= expected.Minimum, $"{_files?.Rolling().Count ?? 0} autosaves");
```
Add to `tests/OniNextgen.Formats.Tests/Menus/MenuScriptTests.cs`:
```csharp
    [Fact]
    public void Parses_the_autosave_steps()
    {
        Assert.Equal(new MenuStep[] { new WaitAutosaveStep(1), new ExpectAutosavesStep(2, 3) }, MenuScript.Parse("wait autosave\nexpect autosaves 3").Steps);
        Assert.Throws<FormatException>(() => MenuScript.Parse("expect autosaves none"));
    }
```

Create `scripts/menu-runs/autosave-death.txt`:
```text
# Death goes back to the last autosave without a screen (spec §6): our own step file for scripts/menu-check.sh. The wait
# outlasts the fade, so "expect playing" looks at the restored world; a death screen would fail it.
expect screen main
choose new_game
expect screen slots
choose slot0
expect screen new-game
choose normal
play ../playthroughs/level1.txt until saved 2
wait autosave
expect autosaves 1
console chr_set_health 0 0
wait 120
expect playing
expect slot 1 ready
```

Create `scripts/menu-runs/suspend-continue.txt`:
```text
# Quitting writes a suspend save, and Continue restores it and deletes it (spec §5.3): our own step file for
# scripts/menu-check.sh. The second quit writes a new one, so Continue finds a suspend save again.
choose new_game
choose slot0
choose normal
play ../playthroughs/level1.txt until saved 2
pause
choose quit
choose yes
restart
expect focus continue
choose continue
expect playing
pause
choose quit
choose yes
restart
choose continue
expect playing
```

Replace `scripts/menu-runs/chapter-select.txt`:
```text
# Chapter Select beside Load (spec §6): a slot that reached level 1 offers level 1 alone and starts it from the level's first
# autosave, kept for good, even after another slot was played. Our own step file for scripts/menu-check.sh.
choose new_game
choose slot0
choose hard
play ../playthroughs/level1.txt until saved 2
wait autosave
expect autosaves 1
pause
choose quit
choose yes
expect screen main
choose new_game
expect screen slots
choose slot1
choose normal
wait 60
pause
choose quit
choose yes
expect screen main
choose chapter
expect screen slots
choose slot0
expect screen chapter
expect focus entry0
expect absent entry1
choose entry0
expect play 1 0 hard
expect playing
```

Replace `scripts/menu-runs/new-game-continue.txt`:
```text
# New Game, the first save point, Quit to main menu, Continue (milestone 6 spec Done-when 1, mid-level saves spec §5.3): our
# own step file for scripts/menu-check.sh (the step language is documented on OniNextgen.Game.Menus.MenuScript). A new game on
# Hard in slot 1 plays level 1 with the playthrough route until the slot records save point 2 (the first the route reaches,
# after the swing cutscene), quits from the pause menu, and after a fresh start (the slots read again from the save root)
# Continue restores what the quit saved, on Hard. A restored world is entered at no save point, so "expect play" says 0.
expect screen main
expect focus new_game                  # a fresh save root: nothing to continue
choose new_game
expect screen slots
choose slot0
expect screen new-game
expect focus normal
choose hard
play ../playthroughs/level1.txt until saved 2
pause
expect screen pause
expect focus resume
choose quit
expect focus no                        # "Quit to the main menu?" asks first, No focused
choose yes
expect screen main
expect focus continue
restart
expect continue 1 2 hard
expect focus continue
choose continue
expect play 1 0 hard
expect playing
```

Run:
```bash
unit --filter "FullyQualifiedName~MenuScriptTests"
MENU_HEADLESS=1 bash scripts/menu-check.sh
```
Expected: tests pass, exit 0, for these runs and the old ones. `load-and-delete` and `unlock-all` still pass: Load stays until Task 13.

- [ ] **Step 7: Commit**

```bash
git add src/OniNextgen.Simulation/Saves/AutosaveRules.cs src/OniNextgen.Simulation/Level/LevelWorld.cs src/OniNextgen.Simulation/Level/LevelFlow.cs src/OniNextgen.Simulation/Level/LevelData.cs src/OniNextgen.Simulation/CombatWorld.cs \
  src/OniNextgen.Simulation/Saves/SystemState.cs src/OniNextgen.Simulation/Saves/StateTables.cs src/OniNextgen.Simulation/Saves/FighterState.cs \
  game/src/Saves/RestoreChoice.cs game/src/Saves/SaveSlot.cs game/src/Menus/Model/MenuScript.cs game/src/PlayMode.cs game/src/Main.cs game/src/HudLayer.cs game/text/strings.tsv \
  scripts/menu-runs/autosave-death.txt scripts/menu-runs/suspend-continue.txt scripts/menu-runs/chapter-select.txt scripts/menu-runs/new-game-continue.txt \
  tests/OniNextgen.Formats.Tests/Saves/AutosaveTests.cs tests/OniNextgen.Formats.Tests/Saves/SaveSlotTests.cs tests/OniNextgen.Formats.Tests/Saves/State/StateManifest.Lists.cs tests/OniNextgen.Formats.Tests/Menus/MenuScriptTests.cs
git commit -m "Autosaves: when it is safe, after a fight won, at script save points and level starts; the suspend save on quit" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

**Amended in Task 11:**
- `Snapshot.FormatVersion` is 2: `FightWatch` is a new system section, and `LevelFlow.SaveDue` and `CombatWorld.Removed` are new fields (the rule in "File format").
- Her death does not end a level by itself: the levels' die script `you_lose` loses it 480 ticks after (scripted-characters.md §10.3). So `autosave-death.txt` waits 530 frames, not 120, and checks with the new step `expect alive` that she is back; as the brief had it, the run passed with her lying dead. It also kills her again at once after the restore, which must restore the next older file (the death loop, below).
- The death loop guard: `RestoreChoice.QuickDeathTicks` = 60 (ours). `PlayMode.DownAt` is the first tick this world found her dead or the level lost; if that is within 60 ticks of the restored snapshot's tick, `Main` takes the "Death" order past that file (`RestoreChoice.AfterQuickDeath`). It counts her death, not the loss, because of the 480 ticks above. A new autosave clears it.
- The pause menu's "Restart from last autosave" uses the "Death" order, so a damaged newest file falls to the older ones and then `level-NN`. A death's files (and Restart's) must be of this level: `NextRestore` passes over a snapshot of another level and keeps the file.
- `CanSuspend` also refuses while her input is off or the letterbox is up (level 1's opening has no `begin_cutscene`), and when she is dead. New step `expect suspend N yes|no`; `quit-in-cutscene.txt` checks no suspend save is written there, and `suspend-continue.txt` and `new-game-continue.txt` use `wait autosave` before quitting. Level 1's save point 2 is inside the swing cutscene, which does not end until the script save at tick 29,081, so a quit at the save point writes no suspend save and Continue would go back to the autosave before it.
- Every autosave writes a rolling one. The level's first also goes to `level-NN`, whatever its kind; a `level-NN` queued but not yet on disk counts.
- Spec §6.1's message: from the main menu (Continue, Chapter Select) `Confirm.Ask` with `save.older_version` or `save.older_version_nothing` (questions); No returns to the main menu. In play (a death, Restart) Task 10's notice stays, under the keys `save.older_notice` and `save.older_notice_nothing`. A suspend save is deleted once restored (`PlayMode.Restored`), or once its older-version restart is accepted.
- Continue on a slot with no snapshot at all (from before autosaves) starts at its last save point, as before. If every file fails, the level's start with the first carry record of that level.
- `pause.quit_body` now says Continue brings her back here or to the last autosave.
- The xUnit collection `StateManifestCollection` holds `FieldGuardTests`, `DeepCompareTests` and `RestoreTests`.

**Amended in Task 11, fix round 1:**
- `CanAutosave` also refuses while an active turret aims at her or fires. It also refuses for a damaging particle with no shooter that came from a turret's slot: turret slots have no owner, so their shots have none. It does not refuse for every damaging particle with no shooter: fire, power arcs and placed charges would refuse every save on levels 3, 8, 9, 10, 11 and 18 (measured). `ParticleClass.Damages`.
- A bad restore is `RestoreChoice.BadRestore`: she dies within `QuickDeathTicks` (60) of it, or the level is lost within `ScheduledLossTicks` (480 + 60) with her alive or not. That covers a loss the saved world had already set going. `PlayMode.DiedAt` replaces `DownAt`. A file passed over is left out of every later "Death" and Restart order of the slot's session (`passedOver`; a Continue starts a new session).
- The script's due stays `LevelFlow.SaveDue`, which is saved, until a save is taken, so a suspend save or a restore keeps it.
- `FightWatch.Hash` adds `_quietFor`.
- New step `expect restored K`: the last restore was of the K-th newest rolling save. `autosave-death.txt` uses it to check the quick death, the session's memory, and a loss with her alive.

### Task 12: `scripts/saves-check.sh`, harness tape, coverage table

Real collision, one physics space, so no twin worlds: a stretch runs, its input is taped, the snapshot is restored, the tape replays, and hash and bytes are compared (spec §8.5). Then the same levels run end to end with a save and restore every N ticks (§8.6). A coverage table says what was live at save moments (§8.7).

**Files:**
- Create: `src/OniNextgen.Simulation/Saves/SaveTape.cs`, `HarnessActions.cs`, `SaveCheck.cs`; `scripts/saves-check.sh`, `scripts/saves/expected.txt`; `docs/formats/saves.md`
- Modify: `src/OniNextgen.Simulation/Level/LevelWorld.cs` (`Tape` in `Step`), `Level/ObjectiveDriver.cs`, `Level/FightSweep.cs`, `Level/Playthrough.cs` (actions through `HarnessActions`, ids for references, `Rebind`), `game/src/ViewerArgs.cs`, `game/src/PlayMode.cs`, `game/src/Main.cs`; `scripts/levels-check.sh`, `scripts/fights-check.sh` (one pass-through variable each)
- Test (create): `tests/OniNextgen.Formats.Tests/Saves/State/SaveCheckTests.cs`, `StateFormatTests.cs`

**Interfaces:**
- Consumes: `PlayMode.StartRestored`, `CaptureNow`; `SaveCoverage`; `LevelWorld.SectionHashes`.
- Produces:
  - `sealed class SaveTape`: `int Frame { get; set; }` (the host's physics frame), `Record(int tick, PlayerInput input)`, `Log(HarnessAction)`, `IReadOnlyList<(int Tick, int Frame, PlayerInput Input)> Inputs`, `IReadOnlyList<HarnessAction> Actions`.
  - `readonly record struct HarnessAction(int Tick, HarnessKind Kind, int Fighter, Vector3 At, float Value, string? Text)`; `enum HarnessKind { Teleport, Face, Moved, SetHealth, Invincible, Unstoppable, Shot, Arm, Skip, Console, Dismiss }`.
  - `sealed class HarnessActions(LevelWorld world, SaveTape? tape)`: one method per kind, each doing the action and logging it; `static void Replay(LevelWorld world, HarnessAction a)`.
  - `sealed class SaveCheck(int seed, int windowTicks)`: below.
  - `LevelWorld.Tape` (`SaveTape?`); in `Step`, first line: `Tape?.Record(Tick, PlayerBrain.Input);`. In `StateManifest.Lists.cs`, in `Core()`: `Ignore("the check's tape: only a check sets it, and no save holds it", "LevelWorld.Tape");`.
  - `ObjectiveDriver.Rebind(LevelWorld)`, `FightSweep.Rebind(LevelWorld)`, `Playthrough.Rebind(LevelWorld)`.
  - Flags: `--saves=K` (a run from save point K: as `--fights=K`, with `SaveCheck` on, implies `--play`, batch), `--saves-seed=S`, `--saves-window=N`, `--save-every=N` (with `--drive` or `--fights`: capture and restore in place every N ticks).

**The harness (spec §10, last row).** Its direct changes to the world go through `HarnessActions`, so a stretch can replay them. Every one on `main`, by symbol:

| Where | Today | Through |
|---|---|---|
| `ObjectiveDriver.Next` | `her.Invincible = …`, `her.Unstoppable = true` | `Invincible`, `Unstoppable` |
| `ObjectiveDriver` | `Controller.Teleport` + `Moved` (LSI, consoles, volumes, `_before`), `SetFacing` | `Teleport`, `Face`, `Moved` |
| `ObjectiveDriver` | `victim.Fighter.TakeShot(shot)` | `Shot` (fighter, damage) |
| `ObjectiveDriver`, `Playthrough` | `Cutscene.RequestSkip()` | `Skip` |
| `FightSweep.Begin`, `Tick` | `Teleport`, `Moved`, `Unstoppable = false`, `SetHealth`, `her.Arm(Armory.Create(Pistol, infiniteAmmo: true))` | `Teleport`, `Moved`, `Unstoppable`, `SetHealth`, `Arm` |
| `Playthrough` | `Scripts.Execute(line)`, `DismissModal`, `Teleport` of characters and of the player, `SetFacing` | `Console`, `Dismiss`, `Teleport`, `Face` |

**Its references become ids:** `ObjectiveDriver._firstSeen`, `_spent` (by `Fighter.Id`), `_item`, `_triedItems` (`WorldItem.Id`), `_console`, `_consoleTries` (`ConsoleState.Id`), `_volume` (`TriggerVolumeState.Id`); `FightSweep._fought`, `_focus`, `_deadSince` (`Fighter.Id`; `_deadSince` becomes a `Dictionary<int, int>`: keyed by the object, it restarts the 300-tick undead clock at each restore, and `--save-every` runs below that spacing never report an undead body). `FightSweep._undead` is strings and stays. `Rebind(world)` sets `_world`, re-attaches `FightSweep`'s `world.Stepped`, and does not run `Enter`.

**`SaveCheck`, the state machine,** driven by `PlayMode._PhysicsProcess` after each `Step()`:
```csharp
/// <summary>
/// Spec §8.5, §8.7: chooses save moments (seeded, and any coverage row live with fewer than RowTarget saves), runs a window
/// taping the input, then asks the host to restore and replay it, comparing hash by hash and bytes at the end.
/// </summary>
public sealed class SaveCheck(int seed, int windowTicks)
{
    public const int RowTarget = 2;

    private readonly Random _random = new(seed);
    private readonly Dictionary<string, int> _cover = SaveCoverage.Rows.ToDictionary(r => r, _ => 0);
    private readonly List<ulong> _hashes = new();
    private int _nextAt = 300, _windows, _mismatches;
    private Snapshot? _saved;
    private byte[]? _endBytes;

    public SaveTape? Tape { get; private set; }
    public bool Replaying { get; private set; }
    public IReadOnlyDictionary<string, int> Cover => _cover;
    public int Windows => _windows;
    public int Mismatches => _mismatches;

    /// <summary>After a tick of the run: opens a window at a save moment, or closes one and returns the snapshot to restore.</summary>
    public Snapshot? AfterRunTick(LevelWorld world, Func<Snapshot> capture, Action<string> print)
    {
        if (Tape is null)
        {
            var live = SaveCoverage.Live(world).ToList();
            bool wanted = live.Any(r => _cover[r] < RowTarget) || world.Tick >= _nextAt;
            if (!wanted || !AutosaveFree(world)) return null;
            foreach (string row in live) _cover[row]++;
            _saved = capture();
            Tape = new SaveTape();
            world.Tape = Tape;
            _hashes.Clear();
            _nextAt = world.Tick + _random.Next(600, 2400);
            return null;
        }
        _hashes.Add(world.StateHash());
        if (_hashes.Count < windowTicks) return null;
        world.Tape = null;
        _endBytes = capture().ToBytes();
        Replaying = true;
        _windows++;
        return _saved;
    }

    /// <summary>After each replayed tick; true when the window is done and the run goes on from the restored world.</summary>
    public bool AfterReplayTick(LevelWorld world, int index, Func<Snapshot> capture, Action<string> print)
    {
        if (world.StateHash() != _hashes[index])
        {
            _mismatches++;
            print($"saves bad tick={world.Tick} window={_windows} at={index} reason=hash");
        }
        if (index + 1 < _hashes.Count) return false;
        var bytes = capture().ToBytes();
        if (!bytes.SequenceEqual(_endBytes!))
        {
            _mismatches++;
            var a = Snapshot.Parse(_endBytes!);
            var b = Snapshot.Parse(bytes);
            string parts = string.Join(",", a.DifferingSections(b));
            print($"saves bad tick={world.Tick} window={_windows} at=end reason=bytes sections={parts}");
        }
        Tape = null;
        Replaying = false;
        return true;
    }

    /// <summary>Not during a skip's run: the host's tick count there is not one per frame.</summary>
    private static bool AutosaveFree(LevelWorld world) => !world.Cutscene.Skipping;
}
```
`PlayMode` sets `Tape.Frame` to its physics frame number. It replays all a frame's entries in one physics frame, so a skip's many ticks in one frame stay many ticks in one frame, and door shapes reach physics as they did. Replay, per physics frame: apply the `Actions` of the tick (`HarnessActions.Replay`), set `PlayerBrain.Input`, `Step()`, `AfterReplayTick`. Then `Playthrough.Rebind(_levelWorld)` and the run goes on. The `Stop()` inside `StartRestored` keeps `Playthrough` when `Main` hands it back in.

Modals: the check runs with `AutoDismissModals` (batch), so a modal is live only on a boundary tick, which is enough for its row: a save taken there must keep it.

**Lines the run prints** (each line starts at column 0):
```text
saves bad tick=T window=W at=I reason=hash
saves bad tick=T window=W at=end reason=bytes sections=COMB,S012
saves points SET LEVEL save=K points=K,L
saves cover SET LEVEL start=K row=throw count=2
saves frame SET LEVEL start=K capturemed=2.1 capturemax=4.8 maxkb=412 restoremed=210 restoremax=344
saves run SET LEVEL start=K: windows=W ticks=T mismatches=M errors=E
```
`SET` is `ae` or `vanilla`. `saves points` is `FightSweep`'s `fights saves` line under the check's own name, since the script's later runs depend on it: where `Main` prints the sweep's `Lines`, with `--saves` also print `"saves points " + line["fights saves ".Length..]` for the line that starts `fights saves `.

**`scripts/saves-check.sh`, in full:**
```bash
#!/usr/bin/env bash
# Saves check (mid-level saves spec §8.5–§8.8). For every level of both data sets, with real collision and so one physics
# space: the harness's player (--saves=K, ObjectiveDriver with FightSweep) plays from each save point; at seeded ticks, and
# whenever a coverage row is live with fewer than two saves behind it, the world is captured and a stretch of SAVES_WINDOW
# ticks runs on, its input and the harness's own actions taped. The snapshot is then restored in place, the tape replays,
# and hash by hash, then byte by byte, the replay must equal the first run; the harness then goes on from the restored world.
# Each run prints: "saves bad ..." (the first tick and section that differ), "saves cover ... row=R count=N" (what was live
# at save moments), "saves frame ..." (capture and restore cost, size) and "saves run ...: windows=W ticks=T mismatches=M errors=E".
# End to end (SAVES_E2E, default on): each level's --drive=first and --fights=0, plain and with --save-every=SAVES_EVERY; the
# final ticks= and hash= must be equal (spec §8.6).
# Judged: an exception, a script error, a mismatch, an end-to-end difference, a level's start run with no "saves points" line
# (its later save points would silently not run), or a coverage row at zero for a set without a "gap SET ROW reason" line in
# scripts/saves/expected.txt fails. Tick and frame costs are shown; capturemax is judged only windowed (it proves nothing on a
# loaded machine: see uptime first).
# Pass: exit 0. SAVES_HEADLESS=1 runs headless; otherwise windowed. SAVES_LEVELS="3 8", SAVES_SETS="VANILLA" narrow the runs;
# SAVES_JOBS (default 4) runs that many at once; SAVES_OUT=DIR keeps every log; SAVES_WINDOW (default 900, spec: 600–1800);
# SAVES_EVERY (default 3600); SAVES_SEED (default 1). A run Godot aborts (exit 134) is retried once, and says so.
# Works with macOS's bash 3.2.
set -euo pipefail
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
root="$(cd "$(dirname "$0")/.." && pwd)"

# One run (through xargs): NAME SET LEVEL ARG...; writes $SAVES_RUN_DIR/NAME.log and .code.
if [ "${1:-}" = "--one" ]; then
  name="$2" set_name="$3" level="$4"
  shift 4
  var="ONI_DATA_$set_name"
  folder="${!var}"
  display=()
  [ "${SAVES_HEADLESS:-0}" = "1" ] && display=(--headless)
  log="$SAVES_RUN_DIR/$name.log"
  for try in 1 2; do
    code=0
    ONI_DATA="$folder" "$GODOT" ${display[@]+"${display[@]}"} --fixed-fps 60 --path "$root/game" -- --level="$level" "$@" --no-intro > "$log" 2>&1 || code=$?
    if [ "$code" -eq 134 ] && [ "$try" = 1 ]; then
      echo "aborted (exit 134), retried once" > "$SAVES_RUN_DIR/$name.note"
      continue
    fi
    break
  done
  echo "$code" > "$SAVES_RUN_DIR/$name.code"
  exit 0
fi

: "${ONI_DATA_AE:?set ONI_DATA_AE}"
: "${ONI_DATA_VANILLA:?set ONI_DATA_VANILLA}"
expected="$root/scripts/saves/expected.txt"
levels="${SAVES_LEVELS:-1 2 3 4 6 8 9 10 11 12 13 14 18 19}"
sets="${SAVES_SETS:-VANILLA AE}"
jobs="${SAVES_JOBS:-4}"
window="${SAVES_WINDOW:-900}"
every="${SAVES_EVERY:-3600}"
seed="${SAVES_SEED:-1}"
rows="throw film console-use neutral-talk alarm-run gun-run boss-move door-moving stalled-task modal cutscene countdown particle-with-shooter removed-fighter"
if [ -n "${SAVES_OUT:-}" ]; then
  out="$SAVES_OUT"
  mkdir -p "$out"
else
  out="$(mktemp -d)"
  trap 'rm -rf "$out"' EXIT
fi
run_all() { [ -z "$1" ] || printf '%s' "$1" | SAVES_RUN_DIR="$out" xargs -P "$jobs" -L 1 "$0" --one; }
saves_args="--saves-seed=$seed --saves-window=$window"

# The start of every level, then the other save points those runs name.
first=""
for set in $sets; do for n in $levels; do first="$first$set-$n-0 $set $n --saves=0 $saves_args
"; done; done
run_all "$first"
status=0
later=""
for set in $sets; do
  lower="$(echo "$set" | tr '[:upper:]' '[:lower:]')"
  for n in $levels; do
    points="$(grep -E "^saves points $lower $n " "$out/$set-$n-0.log" 2>/dev/null | tail -1 || true)"
    if [ -z "$points" ]; then
      echo "[$set-$n-0] FAILED: no \"saves points\" line, so its later save points cannot run"
      status=1
      continue
    fi
    for k in $(echo "$points" | sed -E 's/.*points=//' | tr ',' ' '); do
      later="$later$set-$n-$k $set $n --saves=$k $saves_args
"
    done
  done
done
run_all "$later"

cover="$(mktemp)"
trap 'rm -f "$cover"; [ -n "${SAVES_OUT:-}" ] || rm -rf "$out"' EXIT
while read -r name set n rest; do
  [ -z "$name" ] && continue
  log="$out/$name.log"
  code="$(cat "$out/$name.code" 2>/dev/null || echo missing)"
  line="$(grep -E '^saves run ' "$log" 2>/dev/null | tail -1 || true)"
  errors="$(grep -E '^(ERROR|SCRIPT ERROR|USER ERROR)|Exception' "$log" 2>/dev/null | head -5 || true)"
  if [ "$code" != "0" ] || [ -z "$line" ] || [ -n "$errors" ]; then
    echo "[$name] FAILED (exit $code) $line"
    [ -n "$errors" ] && echo "$errors" | sed "s/^/[$name]   /"
    [ -z "$line" ] && tail -20 "$log" 2>/dev/null | sed "s/^/[$name]   /"
    status=1
    continue
  fi
  echo "$line$( [ -f "$out/$name.note" ] && echo " ($(cat "$out/$name.note"))" )"
  grep -E '^saves frame ' "$log" | sed 's/^saves //' || true
  mismatches="$(echo "$line" | sed -E 's/.* mismatches=([0-9]+).*/\1/')"
  if [ "$mismatches" != "0" ]; then
    echo "[$name] FAILED: $mismatches mismatches"
    grep -E '^saves bad ' "$log" | head -5 | sed "s/^/[$name]   /" || true
    status=1
  fi
  grep -E '^saves cover ' "$log" >> "$cover" || true
done <<EOF_RUNS
$first$later
EOF_RUNS

# The coverage table (spec §8.7): a row at zero for a set is a gap to close, or to explain in expected.txt.
printf 'coverage: %-24s' row
for set in $sets; do printf ' %8s' "$(echo "$set" | tr '[:upper:]' '[:lower:]')"; done
echo
for row in $rows; do
  printf 'coverage: %-24s' "$row"
  for set in $sets; do
    lower="$(echo "$set" | tr '[:upper:]' '[:lower:]')"
    count="$(awk -v s="$lower" -v r="row=$row" '$3==s && $6==r { split($7,c,"="); n+=c[2] } END { print n+0 }' "$cover")"
    printf ' %8s' "$count"
    if [ "$count" = 0 ] && ! grep -qE "^gap $lower $row " "$expected" 2>/dev/null; then
      gaps="${gaps:-}$lower $row
"
    fi
  done
  echo
done
if [ -n "${gaps:-}" ]; then
  printf '%s' "$gaps" | while read -r s r; do echo "[$s] FAILED: row $r is empty, with no reason in scripts/saves/expected.txt"; done
  status=1
fi

# End to end (spec §8.6): the same run, plain and with a save and restore every SAVES_EVERY ticks.
if [ "${SAVES_E2E:-1}" = "1" ]; then
  e2e=""
  for set in $sets; do for n in $levels; do
    e2e="$e2e$set-$n-drive $set $n --drive=first
$set-$n-drive-every $set $n --drive=first --save-every=$every
$set-$n-fights $set $n --fights=0
$set-$n-fights-every $set $n --fights=0 --save-every=$every
"
  done; done
  run_all "$e2e"
  field() { echo "$1" | sed -E "s/.* $2=([^ ]*).*/\1/"; }
  for set in $sets; do for n in $levels; do for what in drive:levels\ level fights:fights\ run; do
    kind="${what%%:*}"; pattern="${what#*:}"
    plain="$(grep -E "^$pattern " "$out/$set-$n-$kind.log" 2>/dev/null | tail -1 || true)"
    cut="$(grep -E "^$pattern " "$out/$set-$n-$kind-every.log" 2>/dev/null | tail -1 || true)"
    if [ -z "$plain" ] || [ -z "$cut" ]; then
      echo "[$set] level $n $kind FAILED: a run printed no line"
      status=1
    elif [ "$(field "$plain" ticks)" != "$(field "$cut" ticks)" ] || [ "$(field "$plain" hash)" != "$(field "$cut" hash)" ]; then
      echo "[$set] level $n $kind FAILED: ticks=$(field "$plain" ticks) hash=$(field "$plain" hash), with saves ticks=$(field "$cut" ticks) hash=$(field "$cut" hash)"
      status=1
    else
      echo "e2e: $set $n $kind same ticks=$(field "$plain" ticks) hash=$(field "$plain" hash)"
    fi
  done; done; done
fi
echo "saves check: $([ "$status" = 0 ] && echo passed || echo FAILED)"
exit $status
```

`scripts/levels-check.sh` and `scripts/fights-check.sh` each gain one line in their `--one` branch: `every=(); [ -n "${LEVELS_SAVE_EVERY:-}" ] && every=(--save-every="$LEVELS_SAVE_EVERY")`, passed to Godot (`FIGHTS_SAVE_EVERY` likewise). Unset, they behave as today. Both still judge against their expectations, which is more than §8.6 asks.

**`scripts/saves/expected.txt`** starts empty but for its comment. A row may be listed only with a written reason (spec §9.1), one line each: `gap vanilla modal the harness dismisses before any save tick, found by the AE run`.

**The table it prints:**
```text
coverage: row                      vanilla   ae
coverage: throw                         14   18
coverage: film                           6    6
coverage: console-use                    9   11
coverage: neutral-talk                   2    2
coverage: alarm-run                      5    7
coverage: gun-run                        3    4
coverage: boss-move                      4    4
coverage: door-moving                   22   25
coverage: stalled-task                  40   44
coverage: modal                          2    2
coverage: cutscene                      17   19
coverage: countdown                      1    2
coverage: particle-with-shooter         31   38
coverage: removed-fighter               12   15
```
(The numbers above show the shape, not a measurement.) If a row stays at zero: it is a gap to close by a scripted scene (a `SAVES_LEVELS` stretch that forces it, or an `Exec` line), or a line in `expected.txt` with its reason. A row zero on one set only is still a row to explain.

**`StateFormatTests`, and §6.1's discipline:**
```csharp
public class StateFormatTests
{
    /// <summary>When this fails: the state's fields changed. Raise Snapshot.FormatVersion and set this to the value the test prints.</summary>
    private const string Expected = "set this from the message of the first run, then commit";

    [Fact]
    public void Format_version_moves_with_the_field_list()
    {
        var keys = StateGraph.Owners().SelectMany(StateGraph.FieldsOf)
            .Where(f => !StateManifest.Ignored.ContainsKey(StateGraph.Key(f)) && !typeof(Delegate).IsAssignableFrom(f.FieldType))
            .Select(f => $"{StateGraph.Key(f)}:{f.FieldType.Name}").Order(StringComparer.Ordinal);
        ulong h = 14695981039346656037;
        foreach (char c in string.Join('\n', keys)) h = (h ^ c) * 1099511628211;
        string actual = $"{Snapshot.FormatVersion}:{h:x16}";
        Assert.True(actual == Expected, $"the saved fields changed. Raise Snapshot.FormatVersion, then set StateFormatTests.Expected to the new value (this version's is {actual}). Older saves then restart from their carry record (spec §6.1).");
    }
}
```
Set `Expected` from the first run's message in this task, and commit it. **It is the last thing every later worker sees when they add a field:** that is its job.

- [ ] **Step 1: Write the failing tests**

Create `SaveCheckTests.cs`: `A_tape_replays_a_stretch_with_its_harness_actions_to_the_same_hash` (`LevelWorld`s on boxes, `HarnessActions` doing a teleport, a shot and a console line, replay into a restored world, `SaveCheck` reports zero mismatches); `A_changed_replay_is_reported_with_its_tick`; `A_live_row_under_its_target_opens_a_window`; `The_harness_rebinds_to_a_new_world_and_finishes_as_an_uninterrupted_run_does` (`ObjectiveDriver` on a small synthetic level with a kill, a console and a win, with a restore every 200 ticks: `ticks=` and `hash=` equal the run without). Create `StateFormatTests.cs` as above. Add to `tests/.../Viewer/ViewerArgsTests.cs`: the new flags parse.

- [ ] **Step 2: Run them to verify they fail**

Run: `unit --filter "FullyQualifiedName~SaveCheckTests|FullyQualifiedName~StateFormatTests"`
Expected: build errors.

- [ ] **Step 3: Implement** `SaveTape`, `HarnessActions`, `SaveCheck`; route the harness through them and to ids; `Rebind`.

- [ ] **Step 4: Prove the harness unchanged**

```bash
unit
dotnet build game/OniNextgen.Game.csproj
LEVELS_HEADLESS=1 LEVELS_LEVELS="1 2" LEVELS_OUT="$SCRATCH/levels-harness" bash scripts/levels-check.sh
FIGHTS_HEADLESS=1 FIGHTS_LEVELS="1 3" FIGHTS_STAND=0 bash scripts/fights-check.sh
```
Expected: exit 0, and the same `ticks=` as Task 11's branch: moving the harness's actions must not move a thing.

- [ ] **Step 5: Host and script**

Implement the flags, `PlayMode`'s window driving, `Main`'s lines. `chmod +x scripts/saves-check.sh`. Then narrow runs:
```bash
bash -n scripts/saves-check.sh
SAVES_HEADLESS=1 SAVES_LEVELS="1" SAVES_SETS="VANILLA" SAVES_E2E=0 bash scripts/saves-check.sh
```
Expected: a `saves points` line in the run's log, a `saves run` line with `mismatches=0`, a table. **Failures in the first ticks after a restore point at `RestoreSettleTicks` or a missed push:** `reason=hash at=0` right after a door moved is physics; record what you find under the ruling "Restore time" or in the constant's comment.

- [ ] **Step 6: The whole check**

```bash
uptime
SAVES_HEADLESS=1 SAVES_OUT="$SCRATCH/saves-out" bash scripts/saves-check.sh 2>&1 | tee "$SCRATCH/saves-check.txt"
```
Expected: exit 0; every level's end-to-end line `same`. For each empty row: close it, or write its reason in `scripts/saves/expected.txt`. Long; run it once, late.

- [ ] **Step 7: Frame cost (spec §8.8)**

The judgment needs a window (Global Constraints), so do not make it. Take the headless number, which is the simulation's capture on the main thread:
```bash
uptime
SAVES_HEADLESS=1 SAVES_LEVELS="8" SAVES_SETS="AE" SAVES_E2E=0 bash scripts/saves-check.sh | grep -E '^frame '
```
Expected: a `frame` line with `capturemed` and `capturemax`. Report them with `uptime`'s load. A `capturemax` above 16.6 ms on an idle machine is already a finding: pool the writers' buffers and drop per-section allocations first (one section per frame is not an option, the world must be one tick), or move the moment, and report to the controller.

Say in your report that spec §8.8 is unverified, since no frame was drawn, and give this command, for an idle machine; there `capturemax` must be below 16.6 ms:
```bash
SAVES_LEVELS="8" SAVES_SETS="AE" SAVES_E2E=0 bash scripts/saves-check.sh | grep -E '^frame '
```

- [ ] **Step 8: Write the format doc**

Create `docs/formats/saves.md`: the file format, the sections, the ghost rule, what a save moment is, what the check checks, the measured numbers (sizes, capture and restore times per level), both data sets, and how to raise the format version. Our own words; no script text.

- [ ] **Step 9: Commit**

```bash
git add src/OniNextgen.Simulation/Saves/ src/OniNextgen.Simulation/Level/LevelWorld.cs src/OniNextgen.Simulation/Level/ObjectiveDriver.cs src/OniNextgen.Simulation/Level/FightSweep.cs src/OniNextgen.Simulation/Level/Playthrough.cs \
  game/src/ViewerArgs.cs game/src/PlayMode.cs game/src/Main.cs scripts/saves-check.sh scripts/saves/expected.txt scripts/levels-check.sh scripts/fights-check.sh \
  docs/formats/saves.md tests/OniNextgen.Formats.Tests/Saves/State/ tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs
git commit -m "scripts/saves-check.sh: save, restore and replay under real collision, end to end runs, and the coverage table" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

**Task 12 ends here.** A "Gate" section may follow in your copy of this text: it is the controller's, not this task's. Do not run it.

---

**Amended in Task 12:**
- The tape also holds, for each tick, the host camera's follow pose the tick found: the host reports it every rendered frame (`CameraDirector.ReportFollowPose`) and it is saved, so it is an input. `SaveTape.Record(tick, input, follow)`, `SaveTape.Follows`; `SaveCheck.ReplayFrame(world, i)` replays a frame (actions, input, follow pose, step) and `ReplayFrames` counts them. `LevelWorld.RunSkip` logs a skip it stops at a modal (`HarnessKind.Skip`, text `modal`): no tick runs there, so the replay must do it too.
- The window's end compares the world's sections only: the `HOST` section (the camera) follows rendered frames, which a replay does not repeat. The world after the window's first tick is kept, so a replay that parts at once names its sections (`saves bad ... at=0 reason=hash sections=...`). `saves open window=W tick=T live=ROWS` is printed when a window opens. `ONI_SAVES_DUMP=DIR` keeps both snapshots of a window that parted (`SaveCheck.Mismatched`), `ONI_SAVES_TRACE_TICK=T` both worlds after tick T, for a deep compare in a test.
- Rows beside spec §8.7's, judged alike (`SaveCheck.ExtraRows`): `player-talk`, `console-hold`, `turret-aiming`, `laser-on`, `ai-fighting`. The `boss-move` row counted every AI (`BossMoves.Activity` names the last move and never goes back to idle); it now asks `BossMoves.Moving`.
- The check takes a window only while the level plays (a won or lost world is never restored). `--saves=K` sets `Fights` too; `--save-every=N` restores through the bytes (`Snapshot.Parse(capture.ToBytes())`). With `--saves` the drive accepts a neutral's conversation (`ObjectiveDriver.AcceptTalks`: she waits for it at most 600 ticks, faces it and presses use), so one is live at a save on a real level; no other run does.
- The harness's consoles and volumes are kept by their place in the level's list, not `ConsoleState.Id` and `TriggerVolumeState.Id`: those ids repeat (level 1 has two consoles 7), and a dictionary by id would have merged their tries. Fighters and items by `Id`, as planned. `Rebind` also carries the script errors, stubs and missing objects of the world it leaves (a restored world's log starts again).
- `PlayMode`'s `--exec` lines go through `HarnessActions.Console`, so a check's replay does them too.
- Found by the check and fixed: a capture swapped a nullable record for an equal copy (`StateVisit.Ref` returned the codec's result when writing), so every capture looked to Play like a new save point; the crosshair's ray (`CombatWorld.Aim`, `AimArc`, `look: true`) and the fight sweep's watch (`GunAi.Predicted`, `look: true`) posed the fighters' bone spheres, a cache the snapshot holds (`Fighter.LookSpheres`); the query capsule depended on the one before when a shape is shorter than its width (`GodotCollisionWorld.Configure`); Godot's answers at ties and in a move's contact recovery depend on the physics space's history, so a restore, and the check's run at its save, put the level's bodies and the query body into a new space of their own (`GodotCollisionWorld.ResetSpace`; the camera's sweep and the HUD's occlusion ask that space). A plain run never resets, so the levels and fight runs are as before.
- `Main.OnRestoreFailed` takes the message, not the exception: the warning's stack named `SnapshotException`, and every check fails a log line naming an exception.
- Menu steps for saves on disk: `damage autosave K|level L|suspend garbage|section|older|otherlevel|carry`, `damage slot N`, `expect autosave K|level L good|damaged|older`, `expect restored level`, `expect loads N`, `expect saves N M`, `expect enabled|disabled ITEM`, `expect health N`, `expect hypos N` (`SnapshotDamages` in `game/src/Saves/SnapshotDamage.cs`). New menu runs: `restore-damaged`, `earlier-damaged`, `older-version`, `chapter-damaged`, `slot-files`, `death-restored`.
- Each in-place restore reports what the real sound player started (`SoundPlayer.Starts`, `saves sound ... resync=N next=M again=A stale=S`); the check fails on `again` or `stale` above 0.
- **Measured in Task 12:** `RestoreSettleTicks`: 0 settle ticks gave no first-tick parting in 109 windows of vanilla levels 3 and 8 (21 saved with a door moving); 4 changed nothing; but with 0 the sound resync is never read. Kept at 2 (option: 1). Her death to the level's loss: 480 or 481 ticks on every level of both sets in free play (`DeathLossRealDataTests`).

**Amended in Task 12, fix round 1:**
- The end-to-end runs are judged as the check runs are: an exit other than 0, an error or exception line, or a `saves bad` line fails.
- A quit soon after a level start: every texture upload disposes its `Image`; `Main._ExitTree` cancels the level load's background work and waits up to 5 s for it. `--quit-after=[LEVEL:]FRAMES` quits at such a moment (a test tool). `Main.OnLevelWon` loads the next level for a sweep run again, as before Task 12. Its own commit.
- The check's in-place restores first make every piece of the built level the opposite of the world left behind, then check that every piece shows and collides as the restored world says (`saves bad ... reason=pieces`), and that the camera says back its saved state (`reason=host`: yaw, pitch, distance, aim blend exactly; the side offset no more than saved). A restore syncs the pieces before it puts the camera back.
- `removed-fighter` is live at a save that wrote a ghost row of a fighter (`Snapshot.GhostFighters`, not in the file), not whenever one ever left.
- Spec §8.8: `PlayMode.WarmCapture` at a level's start behind the loading screen and once more on the begun world's first frame; `StateWriter` keeps one spare buffer per thread (`Release`).

### Gate: the user plays (spec §9)

- [ ] **Step 1: The full round**, with `saves-check` in full, on both data sets. Everything green; the coverage table has no empty row without a written reason.

- [ ] **Step 2: An exported build**

```bash
bash scripts/export-demo.sh
```
Run the macOS build headless only, by `--menu-input`, each run with a throw-away save root (never the user's save folder), for each of `autosave-death.txt`, `suspend-continue.txt`, `chapter-select.txt`:
```bash
app="$(ls -d "${ONI_BUILDS:-$HOME/dev/oni-builds}"/*/oni-nextgen-*-macos | sort | tail -1)/Oni Nextgen.app/Contents/MacOS/oni-nextgen"
for run in autosave-death suspend-continue chapter-select; do
  saves="$(mktemp -d)"
  ONI_DATA="$ONI_DATA_AE" "$app" --headless --fixed-fps 60 -- --menu-input="$PWD/scripts/menu-runs/$run.txt" --save-root="$saves" --settings="$saves/settings.cfg"
  echo "$run: exit $?"
  rm -rf "$saves"
done
```
Expected: `exit 0` for each. An earlier autosave and everything that needs seeing cannot be tried without a window: report them as unverified, for the user's play, with this command:
```bash
"$app" -- --save-root="$SCRATCH/saves" --settings="$SCRATCH/settings.cfg"
```

- [ ] **Step 3: Report to the controller, for the user:** what to play (level 1's opening fights for "fight won", level 3 for gunfights, any level's quit-mid-fight), the numbers (restore time, sizes, capture), the options still open: the script's "autosave" message beside the new mark (spec issue 14), the 60 s spacing, the 4 s quiet.

- [ ] **Step 4: Stop.** Task 13 does not start until **the user has played and said so.** No agent's message counts for this.

---

### Task 13: Remove the original saves (spec §7)

**Only after the gate.**

**Files:**
- Create: `src/OniNextgen.Simulation/Level/IStoryFlags.cs`
- Delete: `game/src/Menus/LoadScreen.cs`, `game/src/Saves/SlotCheckpointStore.cs`, `game/src/Saves/SlotMigration.cs`, `scripts/menu-runs/load-and-delete.txt`, and their tests (`tests/.../Saves/SlotMigrationTests.cs`; the slot-store parts of `SaveSlotTests.cs`, `SaveSlotFilesTests.cs`)
- Modify: `game/src/Saves/SaveSlot.cs` (no `Checkpoints`, `Reach` loses the save point, no `LoadList`; **`StoryFlags` move here**), `SlotJson.cs` (reads and writes the flags; the format goes to `Version = 2`; a version 1 slot still reads, its continues dropped), `SaveSlots.cs`, `SaveSlotFiles.cs` (no legacy file, no marker), `game/src/Main.cs`, `game/src/PlayMode.cs`, `game/src/Menus/MainMenu.cs` and `SlotScreen.cs` (**`load` goes**: `chapter` to row 2, the rows below it up one, `PanelRect` back to `new(72, 168, 440, 470)`; `LoadChosen`, `canLoad`, `SlotPurpose.Load` go, and `--menu=slots` uses `SlotPurpose.Chapter`), `game/src/Menus/Model/` (`MenuScreenId.Load` goes; `MenuScript`'s `until saved N` counts saves, `expect continue` as `LEVEL DIFFICULTY`), `game/text/strings.tsv`, `src/OniNextgen.Simulation/Level/LevelFlow.cs`, `Level/LevelWorld.cs` (`LevelWorldOptions`), `Level/Checkpoint.cs` (`JsonCheckpointStore` goes), `Saves/SystemState.cs` (`SavesMade`); `scripts/menu-runs/*.txt`, `docs/viewer-checklist.md`, `README.md`
- **Keep, for developer runs:** `game/src/DeathScreen.cs`, `game/src/Menus/Model/DeathChoices.cs`, `tests/.../Menus/DeathChoicesTests.cs`, and the strings `death.retry`, `death.restart`, `death.quit`.

**Interfaces:**
- Consumes: `SnapshotFiles`, `RestoreChoice`.
- Produces: `LevelWorldOptions.ScriptSavePoints` (`bool`, default **false**): true only for `--from-save`, `--drive`, `--fights` and `--saves`; `ICheckpointStore` stays in the simulation for them; a new `IStoryFlags` with `StoryFlag`, `SetStoryFlag`, implemented by the slot and by `MemoryCheckpointStore`; `LevelWorldOptions.StoryFlags` (`IStoryFlags`), defaulting to a new `MemoryCheckpointStore`; `LevelFlow.SavesMade` (an int, saved).

**The split (§7):**

| Removed from the player's side | Kept, development only |
|---|---|
| The save point list in Load, `LoadEntry`, `SaveSlot.LoadList`, `LoadScreen` | `--from-save=K`, `ObjectiveDriver.SaveContinue`, `MemoryCheckpointStore`, `Checkpoint`, `LevelFlow.Capture`, `Apply`, `restore_game` |
| "Retry from last save point" in story play | `levels-check`, `fights-check`, `saves-check` through `ScriptSavePoints` |
| `SaveSlot.Checkpoints`, `SlotCheckpointStore`, `Checkpoint` in the slot file, `JsonCheckpointStore`, `SlotMigration` | The level data's `save_point` branches |
| The death screen in story play | The death screen in a developer run: `F5` and "Quit" need something when no autosave system runs. **Keep `DeathScreen`, `DeathChoices`, `PlayMode.DeathChosen` and the `death.*` strings for `PlayModeKind.Developer` only** |

**`save_game` from here on:**
```csharp
    private void Save(CommandContext call, int point, bool autosave)
    {
        if (autosave)
        {
            _world.Sound.Event(GameSoundEvent.Autosave);
            _world.Text.ShowMessage(AutosaveMessage, AutosaveMessageTicks);
        }
        if (point is < 0 or > MaxSavePoint)
        {
            call.Warn($"save point {point} is not 0–{MaxSavePoint}");
            return;
        }
        if (point == 0) call.Warn("invalid save point 0");
        SaveDue = true;   // spec §7: it now means "autosave here"
        SavesMade++;      // the menu runs' "until saved": the slot no longer records a save point
        if (!_world.Options.ScriptSavePoints) return;   // save_point stays 0 in play: main takes the level's start branch
        if (Capture(point) is not { } checkpoint) return;
        Continue = checkpoint;
        _world.Options.Checkpoints.Put(checkpoint);
        _world.Variables.TrySet("save_point", BslValue.Of(point), out _);
    }
```
`public int SavesMade { get; private set; }`, with `SavesMade = v.Int(SavesMade);` in `LevelFlow.VisitState` (`Saves/SystemState.cs`). `LevelFlow.Continue` stays saved in `VisitState` for the development path; it is null in play, a byte. **The saved fields changed, so `Format_version_moves_with_the_field_list` fails:** raise `Snapshot.FormatVersion` to 2 and set `StateFormatTests.Expected` as its message says. The field guard runs with `unit`. `Options.SavePoint` is 0 in play, so `save_point` reads 0 in `main`.

**The Griffin choice (spec issue 8):** `killed_griffen`'s writer and `did_kill_griffen`'s reader go to `Options.StoryFlags`. In story play that's the slot, saved at once, as today. **A version 1 slot's flags are read over.**

- [ ] **Step 1: Write the failing tests**

In `tests/.../Simulation/LevelFlowTests.cs`:
```csharp
[Fact] public void In_play_save_game_means_autosave_here_and_save_point_stays_0() { /* ScriptSavePoints false: SaveDue set, SavesMade 1, Variables["save_point"] 0, Continue null, the store untouched */ }
[Fact] public void For_the_checks_save_game_still_stores_a_continue() { /* ScriptSavePoints true: as today */ }
[Fact] public void The_griffin_flag_outlives_the_level_in_the_slot() { /* killed_griffen 1 in one world, did_kill_griffen in another over the same store */ }
```
In `tests/.../Saves/SaveSlotTests.cs`: `A_slot_keeps_its_story_flags`, `A_version_1_slot_reads_and_keeps_its_flags_and_drops_its_continues`, in the existing style.

- [ ] **Step 2: Run them to verify they fail**

Run: `unit --filter "FullyQualifiedName~LevelFlowTests|FullyQualifiedName~SaveSlotTests"`
Expected: build errors: `ScriptSavePoints` not found.

- [ ] **Step 3: Implement the simulation side**, and set `ScriptSavePoints` in `Main.StartPlay`'s options from `_args.FromSave is not null || _args.Drive is not null || _args.Fights is not null || _args.Saves is not null`.

- [ ] **Step 4: Remove the player's side**, top to bottom of the table, and `load` from the main menu. `grep -rn "Checkpoints\|SlotCheckpointStore\|LoadScreen\|LoadEntry\|death.retry" game/src/` shows only the developer path.

- [ ] **Step 5: Update the runs and the docs**

**`until saved` now counts.** `play FILE until saved N` waits until `save_game` has run N times in the level, because the slot no longer records a save point. `PlayStep`'s comment says so, and `Main.MenuRunPlay`'s test becomes:
```csharp
        if (_play.Level is { } played && played.Data.Number == watch.Level && played.Flow.SavesMade >= watch.SavePoint)
```
Save point 2 is the first the route reaches, so `until saved 2` is now `until saved 1`. `expect continue` loses its point:
```bash
git rm scripts/menu-runs/load-and-delete.txt
sed -i '' 's/until saved 2/until saved 1/' scripts/menu-runs/*.txt
sed -i '' -E 's/^expect continue ([0-9]+) [0-9]+ /expect continue \1 /' scripts/menu-runs/*.txt
grep -n "until saved\|expect continue" scripts/menu-runs/*.txt
```
Expected of the `grep`: every `until saved 1`, and `expect continue 1 hard` in `new-game-continue.txt`. In `new-game-continue.txt`'s and `MenuScriptTests`' comments and lines, say the same. **Rewrite `scripts/menu-runs/unlock-all.txt` on Chapter Select,** since `LoadScreen` is gone:
```text
# Unlock all levels (demo D1, D3). From a fresh save root (no game anywhere) the Gameplay setting Unlock all levels
# enables Chapter Select: an empty slot asks for the difficulty as New Game does, then lists every level, and the chosen
# level starts a new game in that slot. Then, with the setting off, a slot that reached only level 1 lists level 1 alone;
# with it on again, Chapter Select lists every level and starts level 2.
expect slot 2 empty
choose settings
press next_tab
press next_tab
expect screen settings-gameplay
choose unlock_all                      # on
press back
expect screen main
choose chapter
expect screen slots
choose slot1                           # slot 2, empty
expect screen new-game
choose hard
expect screen chapter
choose entry2                          # level 3
expect play 3 0 hard
expect slot 2 ready
pause
choose quit
choose yes
expect screen main
choose settings
press next_tab
press next_tab
expect screen settings-gameplay
choose unlock_all                      # off again
press back
choose new_game
choose slot0
choose normal
wait 60
pause
choose quit
choose yes
choose chapter
choose slot0
expect screen chapter
expect absent entry1
press back
press back
choose settings
press next_tab
press next_tab
expect screen settings-gameplay
choose unlock_all
press back
expect screen main
choose chapter
choose slot0
expect screen chapter
choose entry1                          # level 2, unlocked
expect play 2 0 normal
```
Update `docs/viewer-checklist.md`, `README.md`, `docs/formats/level-completion.md` (what `--from-save` is now for), and the spec's Status line.

- [ ] **Step 6: Run the tests and the two scripts**

```bash
unit
dotnet build game/OniNextgen.Game.csproj
SCRIPT_HEADLESS=1 bash scripts/script-check.sh
MENU_HEADLESS=1 bash scripts/menu-check.sh
```
Expected: all pass, 0 errors.

- [ ] **Step 7: Commit**

```bash
git add -u game/src tests/OniNextgen.Formats.Tests src/OniNextgen.Simulation scripts docs README.md
git add game/text/strings.tsv src/OniNextgen.Simulation/Level/IStoryFlags.cs
git commit -m "The original saves are gone: no save point list, no checkpoints in the slots; save_game means autosave here" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```
(`git add -u` here stages tracked changes only, on paths named: this task deletes files, which the explicit-path rule cannot name one by one otherwise. Check `git status` first.)

- [ ] **Step 8: The full round**, with `saves-check`, on both data sets. All exit 0. `levels-check` and `fights-check` still reach the late parts of each level through `--from-save`.

- [ ] **Step 9: Report to the controller:** the numbers, the tests, the options, what the user should re-test: Continue from an old slot file, the level 18 to 19 Griffin choice.
