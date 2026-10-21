# Milestone 5a — final whole-branch review (main f27fa7b .. m5a-fix be522ff)

Reviewer scope: cross-task seams first (tick order and system interplay, character lifecycle, Play integration, error
policy, legal), then a sample of the rest. Per-task reviews and the fix wave were read, and their findings are not
repeated unless they still matter at branch level.

Verification done here, in a temporary worktree at be522ff (since removed):
- `dotnet test OniNextgen.sln` with both data sets: 1294 passed, 14 skipped (the OniSplit reference tests, because `ONI_REFERENCE` was not set), 0 failed.
- A throw-away real-data probe (not committed) killed Konoko with `chr_set_health 0 0` in levels 1 and 2 of both sets, at
  tick 700 and at tick 5000. In every case her die script `you_lose` ran and the level was `Lost` 481 ticks later, with 0 script errors. The death flow works end to end in the world.
- A throw-away fuzz harness (not committed) ran 200k random token streams through parse → load → `main` → 5 steps, and fed 20k random byte files to the parser. No exceptions escaped. Very deep nesting does overflow the stack (see Minor 7).
- Legal greps over the whole diff, excluding the plan:
  - No leaked-source identifiers (`ONr…`, `AI2r…`, `SLr…` and similar), no `.c`/`.h` file:line citations, no "OniFoxed".
  - The only Cyrillic is synthetic test text we wrote ourselves.
  - No binary or data files were added.
  - The playthrough route names only identifiers.
- Godot was not launched, and no Godot process is left running.

### Strengths

- **The tick order is real code, not a comment.** `LevelWorld.Step` (LevelWorld.cs:322–352) follows R-LevelOrder
  exactly. Systems step in registration order, and the order is chosen on purpose and commented: sound clears cues first, text comes after game sounds, and the cutscene comes last so a skip that stops gives its sound back after every system has cued. Events raised after `Act` roll into the next tick (`CombatWorld.RecordEvent`, `_late`), which closes the "die script lost" class of bug.
- **Determinism discipline holds.**
  - No wall clock, unseeded `Random` or `Parallel` anywhere in Simulation or Scripting.
  - Audio realisation is cleanly split into `game/`.
  - Hash iteration only walks insertion-ordered collections or ordered views.
  - The retry-equals-fresh-load test (Review Focus 2) exists and holds.
- **Character lifecycle is handled consistently across systems.** Delete goes through one path that touches the fight, the ring, the volumes and the name map, and raises `Removed`. Overrides, brains (forced targets) and the camera star all react to it. Every holder of a fighter reference re-checks membership before acting on it: consoles (`StepUse`), neutral talk (`StepSession`) and `CameraStar`. Name lookup never returns a deleted fighter.
- **The error policy is implemented as specified.** Script errors end only their task. Stubs warn once. Missing objects are counted separately. A parse failure drops one file. Level-data failures surface as load issues or the "Could not load level" dialog, never as a crash. Checkpoint JSON parsing is defensive and writes are atomic.
- **The Play integration is careful.**
  - The skip is a clean state machine with a wall-clock budget, and the latch is cleared across modal screens.
  - Per-run flags apply only to the first level.
  - Checkpoint files are separate per data set, and unattended runs never touch them.
  - Text-console BBCode escapes `[` (TextConsoleScreen.cs:149), so Oni's own markup survives.
- **The tests are strong.** The 1308-test suite includes oracles on both data sets for the five Review Focus classes, and the automation (`--script-check`, `--playthrough`) gives a reproducible level-1-to-level-2 acceptance run.

### Issues

#### Critical

None.

#### Important

1. **Audio keeps playing while the world is frozen.**
   - Where: game/src/SoundPlayer.cs:204–219 (`Sync`), called every frame from PlayMode.cs:956 (`Render`), which runs even when `Paused` (PlayMode.cs:782) or while a modal screen holds the world (PlayMode.cs:617–623).
   - What happens: Esc (level picker), F8 (free camera) and an open text console all freeze the world, but `Sync` keeps feeding the generator voices and players. A dialogue line therefore runs to its end while its subtitle stays frozen on screen. When the world resumes, it still waits out the line's remaining ticks, in silence. Music and one-shots also carry on through "pause".
   - Why it matters to a player: pausing in the middle of Griffin's training lines desynchronises voice and subtitle, and Esc does not actually pause the game's sound, which every player expects.
   - Fix: give `SoundPlayer` a `Frozen` flag. PlayMode sets it while `Paused`, `ShowModal()` is true or a skip is fading out. While it is set, `Sync` sets `StreamPaused = true` on every one-shot and ambient player and stops feeding the generators, then resumes on clear. Music may stay live in a modal if preferred (decide original vs modern). This is not unit-testable (Godot types); check it by ear.

2. **Debug key X (`ClearPartners`) deletes script characters behind the scripts' back.**
   - Where: game/src/PlayMode.cs:366–370 and 869 (`ClearPartners` removes every non-player fighter with `CombatWorld.Remove`).
   - What happens: in a scripted level this also removes the level's AIs and training dummies, but not through `ScriptCharacters.Delete`. They stay in `ScriptCharacters.All`, still `Alive`. `Find` keeps returning them (exactly what Review Focus 4 forbids). `Removed` is never raised, so their films, overrides and forced targets stay. Trigger volumes and the ring keep them. Any task waiting on their death or animation now waits for ever.
   - Why it matters: X is live in normal Play and advertised on the overlay ("X clear"). One key press during level 1 can silently soft-lock the training or a fight. A similar but milder problem: `G` partners are unregistered fighters that can fire non-PlayerOnly trigger volumes with their class name as the character name.
   - Fix (small): limit `ClearPartners` to fighters `Level.Characters.Of(f)` does not know (true sparring partners). If clearing script characters is wanted, route them through `Characters.Delete(ScriptCharacter)`. Optionally keep G partners out of trigger volumes.

#### Minor

1. **Unexpected exceptions from command handlers escape the interpreter.** ScriptEngine.cs:259–277 and 528–533 catch only `ScriptError`.
   - What happens: any other exception from a handler (a bug, or an unforeseen user-data shape) unwinds out of `LevelWorld.Step`. The tick is left half-run and the task is stuck in `Running` (never due, never freed).
   - During `main` it is worse. PlayMode.cs:498–503 never sets `_started`, so the next physics tick calls `LevelWorld.Start` again. That throws "already started" every tick: the level stays frozen with log spam and no error dialog.
   - No concrete trigger was found: the fuzzing and all-level script checks are clean. Still, this is the one place where the spec's "errors end only their task" relies on every handler being bug-free.
   - Fix:
     - In `Invoke`, convert a non-`ScriptError` exception into `ScriptError(pos, $"{info.Name}: internal error {e.GetType().Name}: {e.Message}")` and log the stack once.
     - In `BeginLevel`, set `_started` before `Start()`, or catch and `Fail()` with the message.
2. **A recycled body is not fully forgotten.**
   - Where: ScriptCharacters.cs:136–139 (`Recycled` → `Drop`) vs `Delete` at 238–246.
   - What happens: a body the corpse ring recycles raises `Removed`, but is not unregistered from `LevelWorld._characters` and not forgotten by `TriggerVolumes._inside`.
   - Impact: harmless today (Volumes iterates `Combat.Fighters`; the hash just carries stale ids), but it is a slow per-level leak and an inconsistency between the two "leave the world" paths.
   - Fix: share one `Forget(Fighter)` between Delete and Recycled.
3. **Input bleeds through when a screen is dismissed.**
   - Where: TextConsoleScreen.cs:83 closes on Space and Right; SplashScreen.cs:61–63 closes on any key or click; PlayInput.Read is polled at PlayMode.cs:606.
   - What happens: the key that closes the screen is usually still held on the next physics ticks. Konoko can then jump (Space), strafe (Right), or punch or fire (a click on the splash) the moment the world resumes, unless `lock_keys` happens to mask it.
   - Fix: after any screen closes, ignore the polled controls until every game action has been released once (a "swallow held keys" latch in PlayMode).
4. **F5 is advertised for the dead, but with scripts on it does not cancel the death.** PlayMode.cs:916 says "dead: F5 respawns", but LevelWorld.cs:310–319 does not cancel the running `you_lose` task, so the death screen still opens up to 8 s after the respawn. The old body also leaves without `Removed` (its overrides stay). Fix: with scripts on, drop the hint (the death screen is the flow), or have `RespawnPlayer` go through the delete path and end the player's die-script tasks.
5. **The text-encoding override has no fallback.** GameText.cs:20–23 (`TextEncodings.Detect`): a typo in the settings file's `text_encoding` throws `ArgumentException` from `Encoding.GetEncoding`, so every level fails to load (with a dialog, not a crash). Fix: catch it, warn, and fall back to detection.
6. **Checkpoint files accept a dangling `latest`.** Checkpoint.cs:164–165: `latest` may name a save point with no stored continue. Retry then enters point K with `Continue == null`, so `restore_game` warns and Konoko stays at her placement while the scripts build save point K's world. This was raised in the Task 26 review and only arises from a hand-edited file. Fix: drop dangling `latest` entries in `Parse`.
7. **Pathological script nesting can overflow the stack.** BslParser.cs:20–36 and the recursive `Eval`/`Run`: about 10k nested `if` blocks overflow the stack (measured on an 8 MB main thread). Level data loads on a thread-pool thread, which has a smaller stack. A stack overflow kills the process and cannot be caught. Only crafted or corrupted `.bsl` files reach it. Fix: a nesting limit (for example 256) that raises a `SyntaxError`.
8. **The sound preload task has two loose ends** (SoundPlayer.cs:114–125, 145):
   - `catch (ObjectDisposedException)` is dead code, because `Parallel.ForEach` wraps exceptions in `AggregateException`.
   - `Detach()` calls `_preload.Wait()` on the main thread. A faulted preload would rethrow there and abort `PlayMode.Stop()` halfway. A quick death-retry or level exit also blocks the frame until decoding finishes.
   - Fix: catch `AggregateException` inside the task. Optionally pass a cancellation token so `Detach` does not wait for the whole closure.
9. **The death screen always says "Konoko is dead".** DeathScreen.cs:25: a countdown loss (level 1's `OutroLose` timer) shows the same title. Fix: use a neutral title ("Mission failed"), or pass the cause.
10. **The state hash misses some future-deciding state.** LevelWorld.cs:442–485 does not hash `_star` (`chr_focus`), the fog ramp (`_fogTicks`, `_fogDelta`, `_fogTarget`), `TakeControl`, or `InputLock`'s frozen yaw. The oracle is weaker than it claims, though no behaviour is wrong. Fix: add them.
11. **Tidiness and per-frame allocations** (measured FPS is 119, so none of this threatens the 60-FPS floor):
    - LevelWorld.cs:430–431 has a duplicated `<summary>`.
    - Per-tick or per-frame `ToList()` and LINQ allocations: `TriggerVolumes.RunCalls` (once per volume per tick, about 80 in level 1), `RunCharacterEvents`, `Cutscene.Inserts`, `SoundState.Ambients`, `SoundPlayer.Sync`/`AfterTick`, `PlayMode.SyncViews` (O(n²) `All`), and `CharacterLabels.Sync` even when hidden.
    - Fix: worth one pass with reusable scratch lists before 5b adds AI load.
12. **Platform note (macOS, the user's platform), not verified.** Godot's macOS backend appears to turn Ctrl+left-click into a right-click, which is the kick. With Ctrl as the use key, a player who holds Ctrl while clicking may kick instead of firing or punching. The impact is small (use is a tap). This is worth a manual check during the next feel test.
13. **No real-data test that Konoko's death loses the level.** The probe above shows it works, but no committed test pins "player death → `you_lose` → `Lost`" on levels 1 and 2 of both sets, even though the death screen is a Done-when item. Fix: add the cheap test (kill at a fixed tick, assert `Lost` within 600 ticks and 0 errors).

### Declined to judge

- Feel of the skip fades, R-MouseTurn and R-LessonControls in the training, and cutscene framing: these need the user's feel test, not code review.
- Audio mixing, gapless ambients and pitch and volume picks: by ear only, and Godot was not launched here.
- The windowed 60-FPS floor and the windowed playthrough: not run (no windowed Godot allowed); the reported 119 FPS was taken as given.
- Whether the [L]-derived constants match the original engine (for example 300 quiet ticks after a restore, the 2.5× hypo drain, the corpse ring): the leaked source was not consulted, by policy.
- Godot exiting with 134 (SIGABRT) during shutdown, which the check scripts retry on: this predates the branch (walk check, milestone 4). Its cause belongs in a separate investigation.
- Whether level geometry snapshot changes (groups 143→125 and similar in real-data.txt) are correct: they are intended by Task 3's piece split, and their own task review covered them.

### Recommendations

1. Before or right after merge: fix Important 1 (freeze audio with the world) and Important 2 (X clears only sparring partners). Both are small, and only the first needs an ear check.
2. Fold Minor 1 (the catch-all at the command boundary and the `BeginLevel` guard) into the same follow-up. It is the cheapest insurance for 5b, when the AI commands add many new handlers.
3. Add the death-flow real-data test (Minor 13) and a nesting limit (Minor 7) when next touching those files.
4. Before 5b raises per-tick load, do the allocation pass (Minor 11).

### Assessment

**Ready to merge? With fixes**

The branch meets the milestone. Level 1 plays to level 2's opening on both sets, the full suite passes, and the
cross-system seams the per-task reviews could not see are mostly solid. Tick order, determinism, the lifecycle
invariants inside the simulation, the checkpoint store and the error policy all hold under probing and fuzzing.

The two Important items are both at the Godot integration seam. Pausing does not pause the sound, which desyncs
dialogue in normal play. A debug key can break the scripts' character invariants and soft-lock a level. Each is a
small, local fix. Neither threatens data, determinism or the acceptance checks, so merging first and fixing
immediately after is also defensible if the user prefers. Everything else is Minor.
