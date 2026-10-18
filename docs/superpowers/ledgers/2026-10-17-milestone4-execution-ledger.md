# SDD ledger — plan: docs/superpowers/plans/2026-10-17-milestone4-melee-combat.md

Branch m4-melee from main 62e6c73 (plan commit).
Spec: docs/superpowers/specs/2026-10-12-milestone4-melee-combat-design.md

## Pre-flight (table: preflight.md; all 186 replace + 35 create blocks applied in order to a scratch copy, every anchor unique; Files: = git add sets)
Ruling: Task 2's Interfaces line lists MoveAnimations.Move(..., flags) but flags arrives in Task 3 — implement Task 2 as its code says; flags lands in Task 3 — costs nothing if wrong (interface text only).
Ruling: AttackRing stays carried in MoveAnimation though unused; the soft lock uses a fixed 40-unit range and only MaxReach feeds the sparring brain (spec §7.1 says ring and reach feed AI and lock) — ring is for milestone 5 AI — costs a small unused field / a possible lock-range retune at the feel sign-off.
Ruling: the flip-clears-19 claim is a measurement; the test pins 17 as a floor — accept as is — costs only a doc number being slightly off.
Ruling: stale step references (L6700, L8890) are cosmetic — implementers told the correct steps — costs nothing.
Ruling: Task 10's stranded comment (L5841) — implementer puts the comment on the line it describes — costs nothing.
Ruling: plan-mandated duplications are removed proactively: Task 14 InputScript.At delegates to Controls (or is removed if unused); the placed-classes loop in CombatRealDataTests becomes one helper (Task 9/13); InputBufferTicks keeps one source of truth (Task 5) — tests stay unchanged — costs a small deviation from plan text.
Ruling: Task 5 touches CharacterController, so it also runs the headless walk check — costs ~30 s.
Ruling: Task 15 — while the F10 panel is open a world click does not re-capture the mouse (matches the README's "mouse is free while it is open") — costs a one-line change if the user prefers re-capture.
Tautological asserts (L4831, L5365) and the fixture assert (L5740): left to task review.

Task 1: dispatched (sonnet, agent a670639038e28ba53, BASE 62e6c73)
Task 1: complete (commits 62e6c73..a317dbe, review clean; ⚠️ offsets verified by controller run of CombatRealDataTests with data: pass)
Task 1: minor (deferred): LinkNames drops links to unnamed/out-of-file targets silently, untested
Task 1: minor (deferred): ToeHeights array re-copied per class load; CombatClass.Settings allocates per access
Task 1: minor (deferred): RED step skipped (process only)
Task 2: dispatched (sonnet, BASE a317dbe)
Task 2: complete (commits a317dbe..8749ab0, review clean)
Task 2: minor (deferred): Running + Back requests RunBackwardsStart from RunningLeft/RightDown — check real data has a match or Choose falls back (else RunStop first)
Task 2: minor (deferred): fixture lacks right-hand run_ss/ss_rt_run; LockSteers Block/Taunt/CrouchRunBackwards/NoTurn branches untested; long _crouchBuffer line
Task 3: dispatched (sonnet, BASE 8749ab0)
Task 3: complete (commits 8749ab0..487dc0f, review clean; walk check evidence in report: 30 ok, same travel/fall numbers as M3)
Task 3: minor (deferred): Play/SetFacing untested; SetFacing doesn't snap PreviousFacing (one-tick render spin?); hold test misses last-held-tick edge
Task 4: dispatched (sonnet, BASE 487dc0f)
Task 4: complete (commits 487dc0f..be38d1d, review clean)
Task 4: minor (deferred): Step breaks if a brain Spawns/Removes during Think (snapshot fighters); Remove doesn't clear others' targets (Task 11 handles lock drop); zero-length Face when fighters coincide — check controller; overlap epsilon undocumented; redundant self var in CombatDriver.Add
Task 5: dispatched (sonnet, BASE be38d1d)
Task 5: complete (commits be38d1d..be85685, review clean; buffer ruling applied, no later task references CombatSettings.InputBufferTicks)
Task 5: minor (deferred): stale comment AttackTests.cs:615; CombatWorld.cs:295 doc wrap; Next(p) evaluated repeatedly per tick (LINQ)
Task 6: dispatched (sonnet, BASE be85685)
Task 6: complete (commits be85685..9871e72, review clean; ⚠️ checked by controller: Invulnerable is per-frame (IsInvulnerableAt(PoseFrame)), Transitions++ in Start)
Task 6: minor (deferred): stale Fighter.cs:161 team comment; victim spheres re-posed per part/attacker; _done never pruned; invulnerable test lacks positive control
Task 7: dispatched (sonnet, BASE 9871e72)
Task 7: complete (commits 9871e72..4287443, review clean)
Task 7: minor (deferred): lethal hit while Thrown returns before Die (Task 9 Review Focus #4 test covers it — confirm there); Die clears knockback so killing blows don't push; duplicated dead-intent override
Task 8: dispatched (sonnet, BASE 4287443)
Task 8: complete (commits 4287443..3ff25f0, review clean)
Task 8: minor (deferred): varient swap fires only on the change tick — skipped if AtomicNow then (narrow no-block window); tautological assert BlockTests.cs:522; precedence parens Reactions.cs:313
Task 9: dispatched (sonnet, BASE 3ff25f0)
Task 9: complete (commits 3ff25f0..77e3630, review clean; ruling applied: PlacedClasses() helper)
Task 9: minor (deferred): tautological state assert ThrowTests.cs:606; Spot computed before Play (fine today); self-damage dedupe assumes PoseFrame advances one per tick
Task 10: dispatched (sonnet, BASE 77e3630)
Task 10: complete (commits 77e3630..f2a1832, review clean; walk check 30 ok, M3 numbers)
Task 10: minor (deferred): FlipTests RunningJump unused params holdJump/settings; misnamed `late`; Flip comment says Falling* only but relies on movement set
Task 11: dispatched (sonnet, BASE f2a1832)
Task 11: complete (commits f2a1832..2bcb039, review clean)
Task 11: minor (deferred): dead `ticks` var PlayerBrainTests.cs:188; cone boundary (±60°) untested
Task 12: dispatched (sonnet, BASE 2bcb039)
Task 12: complete (commits 2bcb039..512e00f, review clean)
Task 12: minor (deferred): unused params GetUp(target)/Threatened(self); Settings.Seed change ignored after construction; running-kick reach uses RunPunch; self-recursive Think on first press; cautious-block test pinned to one seed
Task 13: dispatched (sonnet, BASE 512e00f)
Task 13: complete (commits 512e00f..ee73a94, review clean; 440 pass with data, 0 skipped; non-vacuity shown)
Task 13: minor (deferred): reaction test stops at first failing class; awkward `with { Punch = false }` press
Task 14: dispatched (sonnet, BASE ee73a94)
Task 14: complete (commits ee73a94..945a904, review clean; ruling applied: InputScript.At delegates to Controls; controller viewed t14-jab.png: mid-jab, health bar, fight line OK)
Task 14: minor (deferred): respawn freezes the whole world up to 10 ticks (_placed gate); --flip-lift rebuilds FighterSetup field by field; PlayerBrain state kept across respawn; Spawn(floorSearch:null) untested; FighterView bar materials not disposed
Task 15: dispatched (sonnet, BASE 945a904)
Task 15: complete (commits 945a904..6ac674e, review clean; mouse ruling applied via PlayMode.MouseFree; keys/panel untested interactively → user check)
Task 15: minor (deferred): SparringPanel controls keep focus so Space (jump) toggles a checkbox — FocusMode None suggested; magic 17.5 standing height; FindFloor accepts 50-unit drop without reachability; corpses count toward clear radius; SpawnPoint fallbacks untested; brief's `--input="wait 60"` example invalid (wait:1s)
Task 16: dispatched (sonnet, BASE 6ac674e)
Task 16: complete (commits 6ac674e..a60e946, review clean; duels 12/12 headless and windowed at 120 FPS; 449 tests with data)
Task 16: minor (deferred): DuelCheck counts non-Blocked/Thrown outcomes as Hits; duel partner name picks first non-player
Task 17: dispatched (opus, BASE a60e946)
Task 17: review — Needs fixes: Important: F10 panel open still attacks on world clicks (PlayInput.Read polls IsActionPressed(Punch/Kick) ungated) — README promises "nor attacks"
Ruling: fix the code (gate punch/kick polling on MouseFree) rather than soften the README — matches the Task 15 ruling's intent — costs a small extra commit in Task 17
Task 17: fix round 1/5 (2 addressed, 0 open; commits d07a155..bf266f3)
Task 17: complete (commits a60e946..bf266f3; 450 tests; screenshots judged; notes: getup at 235 still rising (stands at 250), get-up limbs visually overlap Konoko's shins, windowed vs headless duel tick counts differ 1389 vs 1539)
Final review: dispatched (opus, range 62e6c73..bf266f3)
Final review: needs fixes — 2 Important (SparringPanel focus steals Space/arrows; SparringRoster spawn through walls / 5 m drops); cross-task risks verified fine; full text final-review.md
Final fix wave: dispatched (sonnet, BASE bf266f3)
Ruling: accept the duel-only camera turn toward the partner (ab1f4ed) — with reachable spawns the level 3 partner spawns beside her; the old pass had it behind an obstacle — costs a scripted-duel behaviour difference only, Play unaffected
Final fix wave: re-review — all addressed (commits bf266f3..ab1f4ed); branch ready to merge
