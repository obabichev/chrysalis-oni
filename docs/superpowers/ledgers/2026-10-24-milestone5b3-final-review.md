# Final whole-branch review: milestone 5b-3 (melee AI), 924d11a..4f820ba

Reviewer: final reviewer (read-only). 63 files, about 7,100 lines added. I reviewed it in passes: the plan header, constraints,
review focus and rulings; MeleeAi / MeleeChooser / MeleeTokens / MeleeBrain in full; the CombatWorld, Fighter, LevelWorld,
ScriptedBrain, PlayMode and Main diffs; the scenario tests; and the per-task review minors. I checked behaviour against the
original's behaviour [L] and against the level 1 training BSL. Both were read locally and nothing from them is quoted here.
I ran one focused test, `The_connect_test_agrees_with_landed_hits` (real data, both sets). It passed, and I used its
miss breakdown below. I did not run Godot or the check scripts.

## Strengths

- The layering is clean. `MeleeChooser` is pure, `MeleeAi` is one component used by both `ScriptedBrain` and `MeleeBrain`,
  and the tokens live on `CombatWorld`. Simulation has no Godot references. Every move goes through player inputs, and
  no animation is started directly.
- Determinism is well covered. `MeleeAi.Hash` covers the technique, the move, the timers, the reaction state, the daze
  and the memory (`SortedDictionary`). `MeleeTokens.Hash` is in `LevelWorld.StateHash`. The melee generator is seeded
  with one draw of `AiBrain.Random`, so the AI's other draws keep their sequence. The retry-equals-fresh-load test runs
  three fighting thugs for 600 ticks.
- The token lifecycle is solid. `Join`/`Leave`/`Request`/`Release` are short. `CombatWorld.Remove` calls
  `MeleeTokens.Leave`, and `Step` drops dead or removed attackers and targets, so no token can leak when an AI dies or is
  deleted mid-fight.
- The block roll hook (`Reactions.Blocks(...) && BlockFilter?.Invoke(...) != false`) leaves the player and sparring
  paths byte-identical.
- The rulings record every deviation with a measurement: the daze override that is never applied, the retreat cap, the
  token semantics and the switch timing.
- The repository is clean. I found no Bungie data, no script or subtitle text, and no leaked identifiers in the diff
  (searched for AI2/ONc/TRr/UUc/c00_ names and file:line patterns). `ai2_spacing_*` are public BSL variable names.

## Issues

### Critical

None.

### Important

1. **The melee body presses attacks from the wrong state, so the wrong animation launches.**
   `src/OniNextgen.Simulation/Ai/Combat/MeleeAi.cs:632-663` (`Press`). The press checks only for running (`stop`, :654)
   and for a jump on the floor. It does not check that the controller is in the move's `From` state, or that the facing
   has reached `face` for a direction attack. (`Evade` already checks the state group.) In the connect test's miss list
   I found these mismatches:
   - `Punch_Cmbo/PunchLow` ×4 (thug): P was pressed while still crouched, probably after a low block. P is a standing
     punch (MELE 39: CloseForward, P, PP, PPP).
   - `Kick_Back/Kick`, `Punch Back/Punch`, `Punch Back/PunchLow` (striker): KB or PB was pressed before the turn away
     took effect, or while crouched.
   - `Jump Kick/Kick` ×5 (striker): J_K was pressed after landing, so it became a standing Kick.

   Each mismatch fails `Launched`, aborts the technique and shuns it for 60 ticks. So in play the AI swings the wrong
   blow and then drops a good technique for a second. These are 4 of the 27 thug misses and 8 of the 23 striker misses.
   - **Fix:** in `Press`, before pressing, release crouch until the state group matches `input.From`. Hold the facing
     until `|facing − face|` is a few degrees. For a jump attack, press only while airborne and before the apex window
     closes; otherwise fail the move without swinging.
   - **Test side:** in the connect test, count only attacks whose `Animation.Type == move.Input.Type`. Report mismatches
     separately.

2. **`ai2_dopath` does not end a fight. This is why the blocking dummy needs `ai2_passive` in the playthrough.**
   `src/OniNextgen.Simulation/Level/ScriptedBrain.cs:157-163`, and `scripts/playthroughs/level1.txt:120`.
   - **The original [L]:** `ai2_dopath` exits the AI's current state, combat included, and starts the patrol.
     `ai2_makeignoreplayer` only filters new knowledge events about the player. The training script ends the block
     lesson with makeignoreplayer 1 + dopath + setjobstate, so the original dummy disengages and walks back.
   - **Ours:** `DoPath` only replaces the path. `AiBrain` stays in Combat on its existing contact, which `Perceives` no
     longer refreshes. By my reading of the code, the dummy keeps fighting until that contact decays. (I did not run it;
     the playthrough fix suggests it does.)
   - **Status:** this gap is from before 5b-3 (5a/5b-1), but 5b-3 made it visible because the dummy now really fights.
     The playthrough line hides it.
   - **Fix:** `DoPath` (and the `MoveToFlag`/`DoAlarm` errands) should take the AI out of Combat/Pursuit into the
     errand's state, keeping its knowledge, and call `Melee.Leave()`. Then drop `console ai2_passive dum_train_block 1`.
     Keep `input forward:3t,wait:90t` only if she still lies there when the lesson ends. This can be a follow-up task if
     you don't want to reopen 5a's path semantics on this branch, but record it.

### Minor (new or combined; per-task minors are not repeated)

3. **The `TargetFallen` rule is broader than the original, and its doc citation overstates [L].**
   `src/OniNextgen.Simulation/Ai/Combat/MeleeChooser.cs:221,227`, `docs/formats/ai.md:577`. See (a) below. Narrow it to
   techniques whose first damaging move has no Low part (`!t.Has(TechniqueTraits.HitsLow)`). Reword the citation: the
   original's volume test misses a lying body with standing or high attacks, not with low ones.
4. **`Activity` is used as logic.** `MeleeAi.Down` branches on `Activity.StartsWith("getting up")`, and `Activity` is not
   hashed. It is deterministic today and a retry rebuilds the brains, but a presentation string now drives behaviour.
   A private flag would be safer.
5. **Revive does not clear the melee memory.** `ScriptedBrain` `_restart` calls `Melee.Leave()` but not
   `Melee.Memory.Clear()`, so a revived AI keeps its repeat delays and penalties. This is harmless at the current
   timescales, but it is inconsistent with "starts its job again".
6. **A technique picked before the target falls still runs.** `Position`/`Gap` and `Press` do not re-check
   `TargetFallen`, so the AI runs in and swings at a target that has just fallen. R-FallenOnce limits the damage. To
   fix, abort at the next free moment when the target falls and the next damaging move is not Low.
7. **The connect test counts soft picks as predictions.** A technique chosen at a band-edge weight (connect factor
   0.1, say) counts as "predicted to connect" exactly like one chosen at factor 1. Optionally record the connect factor
   at pick time and score only factor ≥ 0.5.

## Answers to the specific questions

**(a) "A lying target is unreachable."** This is mostly a fix for an obvious flaw, but it is broader than the original.
- **What the original did [L]:** it asks the full animation-volume test against the target's current pose height
  (toe-to-head per frame). An attack whose extents lie wholly above a lying body's height is rejected. So the original
  AI never chose standing punches or kicks against a knocked-down Konoko, but low attacks (KD, crouch kicks, sweeps)
  could pass the test and be used on her.
- **What R-FallenOnce changes:** it is our rule (from user memory) and has no code basis. It decides what happens when
  a blow lands on her, not what the AI chooses.
- **The flaw:** our connect test has no height, so without the rule the AIs whiffed standing blows at her. This is the
  65.4 % striker figure.
- **Recommendation:** keep the rule (do not revert), but exempt techniques whose first damaging move hits Low, and
  correct the [L] wording.
- **Consequence:** reverting would drop the connect rate back to about 65 % (striker). Narrowing barely moves it: the low
  techniques are rare (weights 1–10). Against a lying target their first blow lands under R-FallenOnce, and a glance
  counts as blocked, so it scores as "landed".

**(b) The 83–84 % gap.** About a quarter to a third of the misses come from carrying the attack out, not from the connect
test: wrong-state presses (Important 1). Discounting them gives thug 136/159 = 85.5 % and striker 122/137 = 89.1 %. The
rest belong to the connect test itself:
- `Punch_Cmbo/Punch` ×13 (thug): the linear closing-speed extrapolation over `FirstActiveFrame`. The duel script's
  Konoko starts and stops, and the AI commits at the edge of reach (ideal range = ring reach + 3).
- Jump attacks: the airtime is not modelled in `FirstActiveFrame`.

So the cause is both, roughly 1:2 between carrying out and prediction. Fix Important 1 first. Then fit the target-radius
margin (the measured 79.5/92.0 % trade-off) during the feel test.

**(c) `dum_train_block` fighting back.** During the block lesson it is the original's behaviour: the script turns its
ignore-player off at the start of the lesson so it attacks her. After the lesson, a dummy that keeps fighting is our bug:
`ai2_dopath` does not exit combat (Important 2). The `ai2_passive` line is a legitimate workaround of the first allowed
kind, but it covers that divergence. Fix `DoPath` and remove it, or record it as a known follow-up.

**(d) The 400 health of the AI duel partners.** It does not leak into play. `PlayMode.DuelAiHealth`
(`game/src/PlayMode.cs:126`) is used only at :732, inside the `_pendingDuel` spawn. `_pendingDuelAi` is set only by
`StartDuel(.., ai: true)`, which `Main.cs:654` calls only for the `--duel-ai` launch flag, and `Stop()` resets it. Normal
play, the roster, `--duel` and the level's own characters never take that path. Simulation has no 400 constant.

**(e) Integration.** Each item below is fine as built:
- The state hash covers both the melee state and the tokens.
- A retry rebuilds the brains and equals a fresh load (tested).
- Tokens return on death or removal in `CombatWorld.Remove` and `MeleeTokens.Step`.
- Passive or allpassive AIs `Leave()` and never block by roll.
- Close-in uses 5b-2's pursuit errand beyond 40 units or without line of sight, with a 60-tick retry after a no-route.
- Local moves are checked by `MeleeGround` against the nav grid and the collision cast.
- Difficulty comes from M6's `LevelWorld.Difficulty` at construction.
- Per-tick cost is small. The LINQ work runs at choice time, and the `Defend`/`Down` scans run only while blocking or
  lying. The cost test records the figures but does not assert them.

## Declined to judge

- Whether `ThinkArmed` (gun AI) behaviour is right: 5b-4 scope and unchanged here.
- The AI duel FPS numbers and the checklist screenshots: not measurable without Godot (instructed not to run it).
- Whether the R-FallenOnce rule itself is right: an M4 ruling from the user's memory, outside this branch.
- The interim no-gun Retreat/RunForAlarm fighting hand to hand: recorded as an interim until 5b-4.
- Block rolls per landing part rather than per attack: consistent with the ruling's "per hit" wording; I found no [L]
  contradiction in the parts I read.

## Recommended final fix list

1. `MeleeAi.Press`: match the state and facing before pressing; press a jump attack only while airborne. In the connect
   test, count only matching launches. Re-measure, expecting about 86–89 %.
2. `MeleeChooser.Connects`: exempt Low-hitting first moves from `TargetFallen`, and fix the [L] wording in
   MeleeChooser.cs:221 and ai.md:577.
3. `ScriptedBrain.DoPath`: leave combat as the original does, then remove the `ai2_passive dum_train_block` playthrough
   line. If you defer this, record it as a known divergence in the plan's ruling "The playthrough stays green".
4. Optional: the minors 4–6 (the Activity-as-logic flag, clearing memory on revive, aborting on a target's fall).

## Assessment

**Ready to merge: With fixes.** Items 1–2 are small and local. Item 3 can be deferred if it is recorded. The
architecture, determinism, tokens and layering are sound, and no Critical issue was found.
