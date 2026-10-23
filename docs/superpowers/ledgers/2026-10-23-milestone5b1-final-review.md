# Final review: milestone 5b-1 (perception, awareness and stealth)

Range main..HEAD (8209e20..9908ff2), 15 commits, 107 files. Reviewed in passes: the plan's header, Global Constraints,
Review Focus and Rulings; the integration code (AiSystem, AiBrain, AiKnowledge, AiHearing, AiNoiseChannel, AiProfile,
ScriptedBrain, LevelWorld's phase order, CombatWorld's hit and shot lists, ScriptCharacters' removal and revive); the
scenario files; the checkpoint retry test; and the fix commit 9908ff2 against the original's behaviour. The per-task
minors in task-*-review.md are not repeated. Focused tests run: AiBrainTests, CheckpointTests and AiCommandTests
(46 passed, synthetic data only). Godot and the check scripts were not run, as instructed.

## Strengths

- **Phase order is right and documented in one place.** `LevelWorld.Step` runs Perception after the input filters and
  before `Combat.Think` (LevelWorld.cs:352). `Combat.Hits` and `Combat.Shots` are cleared and refilled only in `Act`
  (CombatWorld.cs:243-261), so Perception on tick T+1 sees the hits and shots of tick T. The noise channel is added
  before `AiSystem` (LevelWorld.cs:159, 165), so its `Deliver` runs first in the same phase. Departed causes and
  victims are nulled at delivery (AiNoise.cs:139-151).
- **Determinism.**
  - Each AI has one `Random`, seeded from the level number and its placement id, else its script id, else its index
    (AiProfile.cs:36-41).
  - Nothing in Simulation reads a wall clock or uses an unseeded RNG; I grepped the diff for that.
  - Dictionaries are hashed in key or id order (AiHearing.cs:104, AiNoise.cs:110-118), and the knowledge sort ends on
    `Fighter.Id`, then age.
  - The AI state is hashed thoroughly (AiBrain.cs:412-438, AiSystem.cs:142-155).
  - Callouts go through the sound state, outside the hash.
- **Checkpoints and retry.** A retry builds a new `LevelWorld` (PlayMode.cs:299), and no AI type holds static mutable
  state, so AI state cannot leak into a retry. The revive path resets the AI (AiSystem.cs:50, AiBrain.cs:399-410), and
  removal makes every AI forget the character (AiSystem.cs:46-49). Review Focus 4 is pinned by
  `Retry_while_ais_pursue_equals_a_fresh_load_at_that_save_point`.
- **Cutscenes and passivity** are handled in one place:
  - `LevelWorld.AiPassive` covers `ai2_allpassive` and the cutscene flag.
  - `AiSystem.Step` returns before any clock tick (AiSystem.cs:120, 125), so contact, alert and state timers freeze.
  - `ScriptedBrain.Think` stands (ScriptedBrain.cs:188).
  - The gun-hit shout is suppressed while passive (AiNoise.cs:170).
  - A forced target set while passive fights on release.
- **Layering.** Simulation has no Godot reference (the only "Godot" hits in `src/` are comments in Formats). Presentation
  models live in `Simulation/Presentation`. `ViewerArgs` stays free of Godot types.
- **Assets and leak hygiene.**
  - No Bungie data, BSL text or subtitle text is in the diff.
  - The scenario files name only identifiers and use console lines.
  - No leaked identifiers, structures or file/line citations are in the repo; I grepped for `AI2*`/`UU*`/`ONr*`/`PHr*`
    and `.c:` patterns. [L] is cited in prose only.
- **Review Focus classes 1–5** each have their named test, and the tests exist and pass.
- **Performance.** Vision is staggered (index × 13) on the original's periods. The Task 14 measurement (median 0.2 ms,
  worst about 1.4 ms per tick with 38 AIs) is credible from the code: O(AIs × noises × doors) for hearing, and up to
  three sight rays per perceived character on a look tick.
- **Fix commit 9908ff2, finding 1 (lazy glance):** correct. `_turned` is recomputed against the glance direction when a
  lazy glance starts (AiBrain.cs:573-574), and `A_lazy_glance_does_not_look_until_the_body_has_turned` pins it.

## Issues

### Critical

None.

### Important

1. **9908ff2's same-focus rule is not the original's, and ai.md says the original could not be checked (it now can).**
   Locations: AiBrain.cs:511-529 and docs/formats/ai.md:212-215, pinned by
   `Two_gunshots_beyond_the_pursuit_distance_glance_and_return_to_the_job` (AiBrainTests.cs:154).

   What the original does [L], checked in the leaked source:
   - While it glances or pursues, every new (non-degrading) piece of knowledge runs the pursuit's knowledge handler.
   - The handler looks at the AI's best contact, not at the entry that changed:
     - If the best contact is still the pursuit target, that counts as new information about the target.
     - If the best contact is a different hostile, it becomes the new target.
   - In both cases one check decides: alert at least the investigate level, and pursuit distance 0 or the AI's path
     distance from where it stands back to its job location below the pursuit distance. That is the "change target"
     check, measured to the job, not to the contact.
   - If the check passes, the AI switches to GoTo at once, also in the middle of its first glance (lazy or not).
   - So in the original, a guard standing at its job and glancing at a gunshot beyond the pursuit distance goes there
     on the second shot (distance to its job: 0). The pre-fix code did exactly that. Task 9 review finding #2 was
     measured against the brief, not against the original.

   What 9908ff2 does instead:
   - (a) Only knowledge whose contact is the top contact counts.
   - (b) For the same focus there is no restart during the timed glance.
   - (c) Otherwise it restarts only when the contact is within the pursuit distance of where the AI stands.

   How each part compares with the original:
   - (a) Defensible as an "obvious flaw" fix: a weaker contact's update re-sending the AI after its focus.
   - (b) Deviates noticeably:
     - Repeated gunfire beyond the pursuit distance is never investigated. In level 2's hall, guards stay put where the
       original's came.
     - A 180-tick glimpse glance (or 300-tick alarm glance) ignores a following gunshot by the same character until the
       glance ends, up to about 3 s late.
   - (c) Removes the original's leash to the job during the look-around. An AI can chain hop after hop, each within the
     pursuit distance of where it stands, arbitrarily far from its job. The original measures to the job, and our own
     new-target and post-arrival checks do too.

   In addition, the ai.md text "our choice, as the original's rule for that case was not available to check [L]" is now
   false.

   Fix: this is an original-versus-modern decision for the controller or the user. Recommended: original behaviour.
   - For the same focus, restart GoTo when `DesirePursuit(Check.ChangeTarget)` passes, glances included.
   - Optionally keep (a) as a recorded fix of an obvious flaw.
   - Rewrite the ai.md §2.3 sentence to describe the original's rule [L] and any deliberate deviation.
   - Replace the two-gunshots test with one that pins the chosen rule: original, second shot → GoTo. Add a test that a
     look-around restart is limited by the distance to the job.
   - Expect level hashes to move again (level 10 changed with 9908ff2).

### Minor

1. **Stale hits from a removed attacker** (AiSystem.cs:128-131). A hurt or die script in tick T's CharacterEvents
   phase can `chr_delete` the attacker after its hit was recorded. Perception on T+1 then posts a definite contact on
   a fighter that has left the world, and it may enter combat with it: `Removed` has already fired, so nobody forgets
   it, and `Alive` is still true. It decays out after about 180 ticks. Fix: skip hits and shots whose attacker or
   owner is not in `Combat.Fighters`, as `AiNoiseChannel.Deliver` already does.
2. **ai.md §2.3 point 4 overstates the original's lazy glance.**
   - ai.md says the original made "no new sight checks until the head has turned".
   - In the original, the vision-delay timer only forces one look when the aim reaches the target or the timer runs
     out. Until then it falls through to the normal (glance-period) schedule [L], so its lazy glance did not actually
     suppress looks.
   - Our 9908ff2 behaviour follows the original's stated intent, which is fine. Record it as "the original's intent;
     its code still looked on schedule [L]: fixed" so the doc does not claim it as the original's observed behaviour.
3. **`AiHearing.Reach` runs the door loop before any range test** (AiHearing.cs:40-51). Door factors only lengthen the
   distance, so an early `distance > radius × acuity → null` before the loop is exact and skips the per-door
   segment tests for most AI × noise pairs (noise storms, Review Focus 3). Performance is within budget today.
4. **The retry test compares two newly built worlds** (CheckpointTests.cs, `Retry_while_ais_pursue…`). It cannot fail
   from leaked AI state, because nothing is shared. Its value is pinning that a restore starts every AI at its
   placement's state, which it does. It needs no change, but don't count it as a leak guard.
5. **`ScriptedBrains.Hash` omits `_errandTo`, `_arrived`, `_last` and `_restart`** (ScriptedBrain.cs:424-439). These
   follow from the hashed AI state today, so determinism is unaffected. Hashing `_errandTo` would make a divergence
   in the pursuit target visible one tick earlier.

## Declined to judge

- Whether `ai2_dopath` during a glance or pursuit should give way to the pursuit errand (the decision's MoveTo wins over
  the new path). It is 5a/5b-2 path semantics, not a 5b-1 rule, and no level 1–2 script hits it.
- The original's periodic re-notify loop. It appears to test the wrong character and an inverted time condition [L],
  so in effect it re-notifies only recently notified contacts. Our design has no re-notify, and copying a broken loop
  is not a requirement.
- The FPS and frame-time numbers and the check-script results. The instructions say not to run Godot or the checks; I
  took them from the Task 13/14 and fix reports.
- The CMBT and difficulty decoding details. Covered by the Task 1–3 reviews and the real-data tests.

## Assessment

**Ready to merge: With fixes.**

The integration is sound:
- the phase order, determinism and hashing;
- the retry isolation and the passivity freeze;
- the layering and asset hygiene.

One Important item is left. The fix commit replaced the original's pursuit-restart rule with our own, under a doc
claim that the original was unavailable. That needs a decision (recommended: the original's rule) and a doc
correction before merge.
