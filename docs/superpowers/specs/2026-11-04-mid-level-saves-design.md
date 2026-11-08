# Mid-level saves: design

- **Date:** 2026-11-04
- **Status:** Approved by the user, 2026-11-04. Implemented; the user played the autosaves and signed off the gate (§9), and the original saves were removed (§7, Task 13, 2026-11-07). The [plan](../plans/2026-11-04-mid-level-saves.md) records where the code differs from this text (its "Spec issues", including the size: about 8,000 lines with tests, not 3,500).
- **Replaces:** the save points and the Load list of [milestone 6](2026-10-23-milestone6-menus-saves-design.md), once the gate in §9 is passed.
- **Place in the demo:** the user wants this before the demo, in full, with no cheap version first (roadmap item D9).

## 1. What the user asked for

- Proper mid-level saves: "I would prefer to make proper save points." Rewriting how saves are stored is fine.
- No save or load on demand: "I definitely don't want user spam save/load, it will break immersion."
- Full snapshot of the level's state, restored exactly (approach A of three).
- "Remove original saves entierely when we see that new system works."
- A script system refactor is allowed if needed. It is not needed (§3), so it isn't part of this work.

**Assumptions, for the user to correct:** saving is fully automatic; dying brings her back quickly with no menu; saves from before this work need not load, since only the user has any; the three slots stay (§6).

## 2. Original and modern

| | Original Oni | This design |
|---|---|---|
| When | Only where a script calls `save_game` (2–5 points a level, after the start) | The same places, after each fight won, at each level's start, and on quit |
| What comes back | Konoko's own state; the script rebuilds the section from a `save_point` branch | The exact moment |
| Enemies she killed | Return | Stay dead |
| On death | A screen, then a reload | A short fade, then she's back |

## 3. What the audit found

A read-only audit of the code on 2026-11-04. Sizes are estimates; no game was run for it.

- **Scripts are the easy part.** The BSL interpreter is a tree walker with explicit frames, and tasks only wait at statement level, so a paused script saves as data. About 150 lines, no VM.
- **The volume is elsewhere.** About 45 owners of state and about 600 kinds of field.
- **`StateHash` can't prove a restore.** It covers about a third of that state. It misses all weapon state, every particle field except the count, the random generators, and script globals and locals.
- **`System.Random` can't be read.** Its state is private. Eight construction sites move to `SimRandom`, a port of the same algorithm.
- **Three traps the hash won't show:** last tick's `Hits`, `Shots` and `CharacterEvents` are read on the next tick; a rebuilt dictionary may enumerate in another order after a removal; some references still point at fighters who left the world.
- **Presentation is nearly all derived.** The exceptions are the camera's yaw and pitch (host truth, and an input to the simulation), piece and shade pushes, sound cues that fire on a change, and door interpolation.
- **Size:** about 350 KB raw for a big level when calm, 2.5 MB at worst.
- **Input replay is rejected:** about 3.6 minutes to restore 30 played minutes (13 on level 12), and any simulation fix breaks old tapes.

## 4. Architecture

### 4.1 One method per owner

Every owner of state gets one method:

```csharp
void State(IStateVisitor v);   // v.Int(ref _ticks); v.Fighter(ref _target); v.List(_shots, ...);
```

The visitor has three implementations: a writer, a reader and a strict hasher (`FullHash`). Saving, loading and comparing share one list of fields, so they can't disagree. `StateHash` stays as it is, because tests pin its details.

### 4.2 Restoring

Restore builds a new `LevelWorld` from the level data with the normal constructors, so closures and static data come back as usual, then overwrites its state from the snapshot.

- Load fires no events, cues or scripts.
- `Fighter.Driver` is the one closure needing a rewire (five kinds).
- Fighters, items and particles are referred to by id. A reference to someone who has left the world resolves through a ghost rule: a minimal stand-in that keeps the reference valid.
- The host pushes pieces, shades, camera, doors and current sounds once after load, then rebuilds its nodes as for a level load.

### 4.3 Random numbers

`SimRandom : Random` ports the algorithm .NET uses for a seeded `Random`. A test proves equal sequences for the methods the simulation calls (`Next`, `NextDouble`, `NextSingle`). Behaviour and the fight sweep's budgets must not change. If they do, the port is wrong.

### 4.4 File format

- A binary container: magic, format version, game version, level, data set (AE or vanilla), tick, then the sections.
- Beside it, a small readable **carry record**: level, health, inventory, keys, LSI, weapons, difficulty, play time. It stays readable across game versions.
- Atomic writes, as now. A corrupt file is shown as damaged and never silently overwritten.

## 5. When it saves

**Autosave moments (the user's question left open; recommended option taken, reversible):**
1. The first safe tick after a level starts playing.
2. Where a script calls `save_game` (it sets a "snapshot due" flag; the save happens after the tick ends).
3. After a fight is won (§5.2).
4. On quitting (§5.3).

**Rolling:** the last 3 autosaves per slot, at least 60 s apart, except script saves, which always save.

**Indicator:** a small "saving" mark in a corner of the screen, in our string table (English and Russian).

### 5.1 When saving is safe (`CanAutosave`)

All of: playing, no modal, no cutscene, fade or skip, input on, `Driver` null, on the floor, not script-locked, no attack pending, no dialogue, no hostile AI alerted or pursuing her, no hostile particle in flight, health at or above 25 % (ours), no countdown running.

A due save waits for the first safe tick. If a new due moment arrives first, only one save is made.

### 5.2 A fight won

A small `ILevelSystem`, stepping in the Presentation phase:
1. **Starts:** a hostile, non-passive, living AI is in Combat or Alarm, or she is in combat.
2. **Counts:** deaths of hostile fighters during it, whoever caused them.
3. **Won:** at least one such death or any damage dealt, no threat for 4 s (ours), she is alive, then the first `CanAutosave` tick.

Fleeing without a kill or a hit doesn't count.

### 5.3 Quitting

Quitting from the pause menu writes a **suspend save**, unless a cutscene, modal, fade or skip is on. Continue restores it, even mid-fight, and then deletes it. It never counts as a retry point, so a death after resuming goes to the last autosave and can't trap her at low health.

## 6. What the player sees

- **Death:** a short fade (about 1 s, ours), then the latest autosave. No death screen.
- **Restore time:** target at most 3 s on the largest level (ours, measured in the plan's first slice). If it's slower, a loading screen shows, and that is reported to the user.
- **Pause menu:** "Restart from last autosave", and "Earlier autosave" listing the other two, so a bad moment can't trap her. Nothing to save by hand.
- **Main menu:** Continue, New Game, Chapter Select (replacing Load).
- **Chapter Select:** every level the slot has reached. Each starts from that level's first autosave, kept permanently per level (autosave 1 in §5).
- **Slots:** the three slots stay; each holds a difficulty and its own saves. Fewer menus change, and two people can share a computer.

### 6.1 A save from another game version

A snapshot only loads in the same format version. After an update that changes the format:
- The menu says the save is from an older version.
- She restarts from the start of the level she was on, with the carry record's health and inventory.

This replaces the planned fallback to the original save points. While testers are on a shared build it should be rare. It costs at most one level.

## 7. Removing the original saves

Done in two steps, after the gate in §9.

1. **Player side, removed:** the save point list in Load, "Retry from last save point", the `checkpoints` store, `Checkpoint` in the slots, and the death screen's retry.
2. **`save_game` stays as a command**, because level data calls it, but it now means "autosave here". `save_point` reads 0 in play, so `main` always takes the level's start branch.

**Kept, for development only:** `--from-save=K` and `ObjectiveDriver.SaveContinue`. `levels-check` and `fights-check` use them to reach the late parts of each level, and the level data's `save_point` branches are still what they run. They never reach a player. If the user wants these gone too, those checks need another way in: snapshots made by an earlier run.

## 8. How it's verified

A forgotten field is a silent bug that appears 30 s later as a different fight, so this is most of the safety.

1. **Deep compare (tests only):** a reflection walk of two `LevelWorld` graphs, reporting a path such as `Combat._fighters[3].Controller._jumpBuffer`.
2. **Field guard:** a new field that is neither saved nor listed as static fails a test. It stops the gun, boss and AI code drifting away from saves.
3. **Bytes:** `Save(Load(s)) == s`, and two equal runs give equal bytes.
4. **Twin run (xUnit):** save at seeded random ticks, restore to a second world, step both with the same input for 600–1800 ticks, comparing `StateHash` each tick and bytes at the end.
5. **Godot headless check (`scripts/saves-check.sh`):** real collision, one physics space, so it runs a stretch, restores, replays the same input and compares.
6. **End to end:** `levels-check` and the fight sweep with a save and restore every N ticks. Each run's final `ticks=` and `hash=` must equal the uninterrupted run's.
7. **Coverage table:** printed by the check, showing what was live at save moments (throw, film, console use, neutral talk, alarm run, gun run, boss move, door moving, stalled task, modal, cutscene, countdown, particle with shooter, removed fighter). A row that stays at zero is a gap to close, not a pass.
8. **Frame cost:** taking a snapshot must not drop a frame on the largest level (the capture on the main thread, the write on another). Measured on an idle machine; if it fails, the capture is spread or the moment moved.

## 9. Done when

**New system works:**
1. All of §8 passes on both data sets, and the coverage table has no empty row without a written reason.
2. Dying, quitting, Continue, Chapter Select and earlier autosaves work in an exported build.
3. The moments feel right: **the user plays and says so.** This is the gate for §7.

**Then:** the original saves are removed (§7), and all checks pass again.

## 10. Risks

| Risk | What covers it |
|---|---|
| A missed field | Deep compare, field guard, end-to-end hashes |
| Dictionary order, references to removed fighters | Canonical order in the visitor, the ghost rule, the coverage table's "removed fighter" row |
| Side effects on load (a sound replays, a script fires) | Load path fires no events; twin run; a sound-cue test |
| A bad save (low health, about to die) | `CanAutosave`, rolling saves, earlier autosaves in the pause menu |
| Work on other items changes state while this is built | Field guard; other branches merged first (§11) |
| Restore too slow | Measured in the first slice, reported rather than hidden |
| Harness moves her and kills directly (`ObjectiveDriver`, `FightSweep`) | The checks log those actions and replay them with the input |

## 11. Order of work

About 12 tasks and 3,500 lines (estimate). Tasks 5–8 are mechanical and can run in parallel once 1–3 exist.

| # | Task |
|---|---|
| 1 | `SimRandom`, sequence test, swap the 8 sites |
| 2 | Deep compare and field guard |
| 3 | Visitor, container, id tables, ghost rule, canonical dictionaries |
| 4 | Script engine save and load |
| — | **Slice:** one simple level world round-trips, proving the shape and the restore time before the mechanical work |
| 5 | Fighter, controller, attacks, weapons, inventory, items, per-tick lists |
| 6 | Particles, emitters, attached tracks, slots |
| 7 | Brains, AI memory, melee, guns, bosses, dodge, nav, followers, tokens, noise |
| 8 | Doors through camera, text, cutscene, flow, sound state |
| 9 | `LevelWorld.Restore`, driver rewire, side-effect-free load |
| 10 | Host: restore path, pieces, camera, sound resync, slot files, menus, death flow |
| 11 | Autosave policy: `CanAutosave`, fight won, rolling saves, suspend save, version message |
| 12 | `scripts/saves-check.sh`, harness tape, coverage table |
| — | **Gate:** the user plays (§9) |
| 13 | Remove the original saves (§7) |

The open fixes (shield and door lights, Barabas, bomber, the freeze) are merged before task 5, so the field guard starts from their state.

## 12. Out of scope

Free quicksave; a timed autosave; cloud saves; saves across game versions beyond §6.1; a script VM. Script flexibility is worth its own design later.
