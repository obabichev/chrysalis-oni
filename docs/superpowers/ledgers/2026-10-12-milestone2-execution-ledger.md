# SDD ledger — plan: docs/superpowers/plans/2026-10-12-milestone2-characters-animations.md
Spec: docs/superpowers/specs/2026-10-12-milestone2-characters-animations-design.md
Branch m2-characters from main a8e5144 (created by controller).
Ruling: controller created branch m2-characters before Task 1 (Task 1 step 1 is then a no-op) — workspace must exist before dispatch — costs nothing if wrong.
Pre-flight scan: delegated table at preflight.md (Sonnet), rulings below.
Pre-flight table: preflight.md (A 47 rows, B 13, C 20, D 17; planner's code applied+built in scratch: 205 pass). Rulings:
Ruling: B-1 skip Task 1's `git checkout -b` (branch exists) — controller made it — costs nothing.
Ruling: A43 `--anim` without `--frame` PLAYS; only `--frame` pauses (code changed to match doc) — doc'd intent, matches viewer use — costs one flag default.
Ruling: B-13 Task 13 shell snippets run under `bash` explicitly, vars set in the same invocation — zsh incompatibility — costs nothing.
Ruling: A45/C-4 F7 lighting must work in Levels mode too: the directional light must not be parented under the hidden CharacterMode (Task 12 fixes) — spec §3.4 lit toggle — costs a small node move.
Ruling: C-5 FPS < 60 in Task 13 is a FAILURE to report, not a note — spec Done-when 5 — costs nothing.
Ruling: C-6 keep plan's both-axes-clamp rule for wrap flags — Godot StandardMaterial3D can't clamp one axis; documented deviation from spec §8.12 — costs 91/28 level textures repeating on one axis until M7.
Ruling: C-7 spec §8.2 "AE has none" superseded by plan's nine expected-missing TRAM names (both sets) — measured data — spec text to be amended in Task 13 docs — costs nothing.
Ruling: C-1 commit trailer stays "Claude Opus 5.5" — session attribution instruction says Opus 5.5 — cosmetic.
Ruling: C-8 PartReader must compute sizes in long and throw OniFormatException when out of range (Task 4) — spec §5 never crash — costs a few lines.
Ruling: C-2 keep plan: a missing (unresolved) body set / texture list inside a resolved class is an OniFormatException in strict mode — real data never hits it; a class without body can't be built — costs: a modded file with such a placeholder fails strict load (lenient still counts it).
Ruling: C-3 error messages follow OniFormatException's existing shape where file/index/tag/offset are known; ad-hoc contexts acceptable where the plan's tests pin text — low value, avoids churn — cosmetic.
Ruling: B-7/B-9/C-18 Task 9 adds a synthetic class present in two levels to pin "--level N uses level N's copy vs first file"; Review Focus #3 prose about real `chars` is inaccurate, behaviour pinned by synthetic tests — test gap closed — small test cost.
Ruling: C-9 BoneMask printing: Names() must list bone names even when all 19 bits set (Task 10) — latent bug — trivial.
Ruling: C-10..C-16 (duplication, brittle/tautological tests, test-only members, FreeCamera input in Characters mode) deferred as minors to final review; implementers may share helpers within their own task — plan was built+verified as-is — costs some duplication.
Ruling: C-16 FreeCamera must ignore input when not current (Task 11) — user-visible bug (hidden camera moves, mouse captured) — few lines.
Task 1: dispatched (BASE a8e5144, implementer sonnet)
Ruling: commit trailers name the model that actually wrote the commit (Sonnet/Opus 5.5) — honest attribution beats the plan's uniform Opus line — cosmetic.
Task 1: minor (deferred): LevelBuilder.Repeats has no unit test (game project not in test project)
Task 1: complete (commits a8e5144..5ff0f08, review clean)
Task 2: dispatched (BASE 5ff0f08, implementer sonnet)
Ruling: implementers transcribing plan code verified in a scratch build may skip the RED run — the planner proved red/green when drafting — costs weaker TDD evidence only.
Task 2: ⚠️ M3GM offsets checked by controller vs bodies.md (match); real-data body diff lands in Task 10
Task 2: minor (deferred): face-normal flip only tested on 2nd triangle; no zero-area case; MirrorZ-branching test only asserts identity
Task 2: complete (commits 5ff0f08..6926ffe, review clean)
Task 3: dispatched (BASE 6926ffe, implementer sonnet)
Task 3: minor (deferred): ParentsFromLinks empty list -> IndexOutOfRange (public); error context names TRCM for TRIA/TRGA problems
Task 3: complete (commits 6926ffe..770c7f1, review clean)
Task 4: dispatched (BASE 770c7f1, implementer sonnet, carries C-8 PartReader ruling)
Task 4: minor (deferred): overflow test asserts prefix only; PartReader catch now mostly dead; Animation arrays mutable (plan shape)
Task 4: complete (commits 770c7f1..2d5f8dd, review clean)
Task 5: dispatched (BASE 2d5f8dd, implementer sonnet)
Task 5: minor (deferred): doc says 'First level is ignored' (not implemented, reword); AnimationSet.Merge public w/o direct test
Task 5: fix round 1/5 (2 addressed, 0 open — Trac.cs path; 569 verified by throwaway real-data run; commits ed6ab04..abc1fcd)
Task 5: minor (deferred): 569 konoko_generic entry count has no committed test (Task 10 may pin)
Task 5: complete (commits 2d5f8dd..abc1fcd, review clean after 1 fix round)
Task 6: dispatched (BASE abc1fcd, implementer sonnet)
Task 6: minor (deferred): Pose.cs:76 rounding guard f>=n resets f but not loops (root jumps one loop near-epsilon); non-looping clamp loses last tick root travel; md lazy continuation in animations.md Sampling; exact float equality in rest-position test
Task 6: ⚠️ 'reproduces OniSplit per-frame Collada' claim — confirm Task 10 oracle covers it
Task 6: complete (commits abc1fcd..fb7de9b, review clean)
Task 7: dispatched (BASE fb7de9b, implementer sonnet)
Task 7: minor (deferred): CharacterLoadCache caches only successful textures (duplicate issues/decodes); CharacterCatalog opens every vanilla level fully; null Animations link issue untested; 124/123 counts pinned later (Task 10)
Task 7: complete (commits fb7de9b..190e171, review clean)
Task 8: dispatched (BASE 190e171, implementer sonnet)
Task 8: ⚠️ CHAR offsets — pinned by Task 10 CHAR XML differential (all 1,948 placements)
Task 8: minor (deferred): PlacementLoader.Read not guarded in lenient mode (one bad CHAR loses the level's characters); OBJC loop bounded by block length not declared size; enums cast without range check
Task 8: complete (commits 190e171..1fc2b70, review clean)
Task 9: dispatched (BASE 1fc2b70, implementer sonnet, carries two-level class test ruling)
Task 9: minor (deferred): --frame silently ignored without animation; --level/--anim/--frame silently dropped on other commands; 'first file' test only level0-vs-level1; unanchored 'scale 1' regex
Task 9: complete (commits 1fc2b70..6b8c1e6, review clean)
Task 10: dispatched (BASE 6b8c1e6, implementer sonnet, carries BoneMask Names ruling)
Ruling: Task 10 FlatComparison relative tolerance (plan-mandated) -> switch to absolute tolerances from docs/formats/animations.md — format notes/spec §5 are binding and measured maxima fit — costs a failing test if some field needs relative tolerance (implementer reports evidence).
Task 10: minor (deferred): sampled-frame test skips bones w/o rotX (could pass on root only) - assert min rotation comparisons; body test ignores TryFind/19 parts; TRAC >=23 weak; Names drops unnamed bits; level-wide unresolved names not checked
Ruling: Task 10 /FinalRotation absolute tolerance 2e-5 deg (one float32 step at 180) — OniSplit prints 179.999985 vs our 180; notes give no value — costs nothing material.
Task 10: fix round 1/5 (1 addressed, 0 open — absolute tolerances; commits 65558e5..247acc8)
Task 10: complete (commits 6b8c1e6..247acc8, review clean after 1 fix round)
Task 11: dispatched (BASE 247acc8, implementer sonnet, carries --anim plays + FreeCamera input rulings)
Task 11: controller viewed konoko-idle-front.png: assembled, textured, upright, TCTF reads correctly (no mirror)
Ruling: Task 11 texture cache (plan-mandated) keyed by Texture record never hits across classes and grows unbounded -> make it per-class: free/clear when the class changes — bounded GPU memory beats unproven sharing — costs re-uploading shared textures on class switch.
Ruling: Task 11 interactive EnterCharactersAsync swallows exceptions (plan-mandated) -> catch, show in UI + log — spec error policy: viewer logs and continues — few lines.
Task 11: minor (deferred): play/pause decision untested in Playback; animation load errors no UI; class list highlight desync while loading/refiltering; exit code 0 despite character issues; Space/arrow focus conflicts; panel layout cut off Lighting checkbox, --character class not highlighted; fixed camera target height
Task 11: fix round 1/5 (2 addressed, 0 open — per-class texture cache; interactive error catch; commits a67f522..02d8067)
Task 11: complete (commits 247acc8..02d8067, review clean after 1 fix round)
Task 12: dispatched (BASE 02d8067, implementer sonnet, carries F7-in-levels ruling + preserve Task 11 fixes + batch texture cache)
Task 12: ⚠️ 3 FPS = 30-frame settle artefact (no per-frame layer work, per reviewer); Done-when 5 FPS with characters in view and dimming A/B carried to Task 13
Task 12: minor (deferred): failed ShowLevel leaves stale _levelCharacters ref (ObjectDisposed on F4/F6) and one bad class aborts the level; summary says N shown when F4 off; F5/F7 don't refresh overlay
Task 12: complete (commits 02d8067..227dad9, review clean)
Task 13: dispatched (BASE 227dad9, implementer opus, carries bash/FPS-failure/dimming A/B/overlay judgment/spec §8.2 amend/README rulings)
Task 13: findings: dimming weak cue (0.32x); SH_dream_lab (scale 7) floats 1.6-2 m; floor grid doesn't follow root motion in Characters mode; uppercut fist cut off; interactive keys unverified. FPS 120 (vsync cap) everywhere incl level 8 crowd.
Task 13: minor (deferred): stale M1 checklist scale line; checklist commit/header wording
Task 13: complete (commits 227dad9..58b22b8, review clean)
Final review: 0 Critical, 4 Important (lenient placement guard; SH float misdiagnosis in checklist — real cause SH body on Konoko idle height track, no code change; grid follows root motion; README build-once note) + must-fix minors (Pose loop guard; animations.md 'First level is ignored'; M1 checklist scale line; Space/arrow focus; untrack task-10-report.md). Dispatching ONE fix wave (BASE 58b22b8).
Final fix wave: re-review all 9 addressed (commits 58b22b8..8c1a01f).
Final: minor (parked) — failed LevelCharacterLayer.Build leaves half-built layer root unfreed; Space/arrows captured in Characters mode even if a popup is open — Ruling: can wait, failure path only/no popups in the mode today — costs a small leak on a failing level load.
