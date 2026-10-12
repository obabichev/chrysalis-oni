# SDD ledger — plan: docs/superpowers/plans/2026-10-12-milestone3-movement.md
Spec: docs/superpowers/specs/2026-10-12-milestone3-movement-design.md
Branch m3-movement from main 6f7ad30 (created by controller, as the plan expects).
User input (2026-10-12): in the original, the level 1 hall ~7 m ahead of the start has moving lasers (scripted triggers).
Ruling: investigate quad 927 (AE/vanilla level 1) — flags, texture, location vs BINA trigger/laser objects (TRGV etc.) — and if it belongs to the laser/trigger setup rather than a physical wall, refine the collision rule with evidence; otherwise keep it and record why — user's memory of the original + spec §8.1 — costs one rule tweak or a documented blocker. Carried to Task 8.
Ruling: commit trailers name the model that writes the commit — honest attribution (as M2) — cosmetic.
Pre-flight scan: delegated table at preflight.md.
Pre-flight table: preflight.md (A 42, B 12, C 14, D 7; planner code applied in scratch: 12 tasks build, 326 tests pass). Rulings:
Ruling: C-1 Task 6 facing test must assert the wrapped (short-way) interpolation so a naive lerp fails — test asserting nothing — trivial.
Ruling: C-2 Task 4 buffer test also checks exactly 8 ticks (accepted) — comment/test mismatch — trivial.
Ruling: C-3 Task 10 UpdatePlayFocus must not capture the mouse in Batch/screenshot runs (check Batch, not only ScriptedPlay) — user's mouse grabbed during automated runs — one condition.
Ruling: C-4 Task 11 walk-check must fail on any exception/ERROR line in the Godot output, not only exit code — spec §5 "no exceptions" — grep in script.
Ruling: C-12 Task 11 walk-check retries a level once when Godot aborts (exit 134) after printing its result, and reports the retry — rare engine abort at exit, not our logic — costs masking a real crash-at-exit (retry logged).
Ruling: C-9 Task 12 collision.md section goes before "## Reproduce" — doc order — trivial.
Ruling: C-6 Task 12 uses explicit git add paths, never `git add -A` — never-commit-data constraint — trivial.
Ruling: C-5/C-10 plan's documented deviations (world-direction intent with tested camera conversion; run_rt oracle per R-ToState) accepted — evidence in plan — costs nothing visible.
Ruling: C-7/C-8 dead code (unused InternalsVisibleTo, write-only _shape, unread members) deferred to final review; implementers may drop members unused in their own task only if no later task uses them — plan pre-verified — minor.
Ruling: C-11 COMMIT_MODEL set by each implementer to its own model name — honest attribution — cosmetic.
Task 1: dispatched (BASE 6f7ad30, implementer sonnet)
Task 1: minor (deferred): duplicate shortcut from-states would double weight; Candidates allocates per call (cache if per-tick); unused InternalsVisibleTo
Task 1: complete (commits 6f7ad30..8220498, review clean)
Task 2: dispatched (BASE 8220498, implementer sonnet)
Task 2: minor (deferred): step-up snaps feet without headroom Fits check (head into low ceiling); RNG drawn on rejected interrupts; no same-animation restart guard; step-down untested; idle chaining test loose; BoxCollisionWorld passes through already-penetrating boxes
Task 2: complete (commits 8220498..b06c56f, review clean)
Task 3: dispatched (BASE b06c56f, implementer sonnet)
Task 3: minor (deferred): no test that walk modifier cancels sprint/latch, nor double-tap ignored outside Standing/RunStart/Running
Task 3: complete (commits b06c56f..7c7b3ae, review clean)
Task 4: dispatched (BASE 7c7b3ae, implementer sonnet, carries 8-tick buffer test)
Ruling: Task 4 jump buffer counts the press tick (InputBufferTicks+1) so an 8-tick-old press is served, matching R-Buffer's 8 ticks — test revealed off-by-one — costs one tick of extra buffer if wrong.
Ruling: Task 4 running-jump momentum must apply BodyScale (plan-mandated code omitted it) — R-Momentum continuity for scaled classes — one line + test.
Task 4: minor (deferred): InputBufferTicks doc comment off by one; stale walk-step jump press may fire late; FallGravity fields unused
Task 4: fix round 1/5 (1 addressed, 0 open — BodyScale momentum; commits a5a72f9..f77e1ca)
Task 4: complete (commits 7c7b3ae..f77e1ca, review clean after 1 fix round)
Task 5: dispatched (BASE f77e1ca, implementer sonnet, told to preserve Task 4 fixes)
Task 5: minor (deferred): crouch buffer lacks +1 (inconsistent with jump buffer); crouch buffer not cleared on plain Crouch start
Task 5: complete (commits f77e1ca..3818545, review clean)
Task 6: dispatched (BASE 3818545, implementer sonnet, carries facing-test ruling)
Task 6: minor (deferred): thin report; poser capture contract doc; garbled test comment; combined interpolation test
Task 6: complete (commits 3818545..7eb24c2, review clean)
Task 7: dispatched (BASE 7eb24c2, implementer sonnet)
Task 7: minor (deferred): hardcoded 28 needs comment; RealDataFact may run one set only; Settings allocates per call; no RED
Task 7: complete (commits 7eb24c2..2d62756, review clean)
Task 8: dispatched (BASE 2d62756, implementer opus, carries quad 927 laser investigation)
Ruling (Task 8, from user's laser report): invisible quads collide only with NoObjectCollision|Stairs|Impassable; bare Invisible|Vertical NONE-textured planes (219 in 14 levels, incl. L1 927, 3511, 241 at forcefields) don't — training script routes the player through them; lasers are TRIG emitters ~25 m further — costs a missing blocker if some such plane really blocks in the original (open question: what stops the player at forcefields before they drop).
Carry: Tasks 11/12 must use new counts (L1 23,075 quads / AE L1 41,821 tris; L19 23,939; L8 56,790 tris) instead of plan's 23,084/41,839/23,944/56,802.
Ruling (supersedes Task 8 R-BareInvisible): revert to spec §8.1 mask rule (Invisible stays in); read AKEV QuadGroupList/QuadGroupId (script id per quad); apply literal env_show <id> 0|1 statements found directly in func main() of the level's *_main.bsl (IGMD) as the level-start state, in order — minimal stopgap until M5's BSL interpreter; evidence: L1 927→2010 hidden by warehouse_main main(); 3511/241 = forcefields 2011/2012 (block until lessons end); ~203 untoggled invisible planes are real guards — costs a tiny script scan now; wrong main() parsing would leave a barrier on/off at level start.
Task 8: fix round 1/5 (3 addressed, 0 open — mask revert, AKEV quad groups, level-start env_show; commits fad8d5b..eb0bd66)
Task 8: minor (deferred): ReadQuadGroups overwrites duplicate quad memberships; start-state doesn't follow calls from main or env_anim (documented)
Task 8: complete (commits 2d62756..eb0bd66, review clean after 1 fix round)
Task 9: dispatched (BASE eb0bd66, implementer opus — adapts brief to Task 8's changed collision API)
Task 9: controller viewed t9 run (OK: Konoko from behind, open hall, 120 FPS) and wall shot (grey untextured legs-like shape near camera — asked reviewer to identify)
Task 9: grey shape = level console prop TXMP_CONSOLE_A_01 seen from behind (reviewer verified), not a defect. Run end z -299 (post-Task 8) accepted.
Task 9: minor (deferred): overlay '58 shown' ignores hidden player and not refreshed on Start/StopPlay; dead GodotCollisionWorld._shape; abs(normal.Y) with backfaces could accept a ceiling within 4 units as floor; brief's z -191 expectation stale
Task 9: complete (commits eb0bd66..5461507, review clean)
Task 10: dispatched (BASE 5461507, implementer opus, carries batch-no-capture, overlay summary/_shape fixes, simulated key verification)
Task 10: ⚠️ Batch covers ExitAfterLoad|PrintLevels|Screenshot|ScriptedPlay (controller checked ViewerArgs.cs:27)
Task 10: minor (deferred): built.Root leak if a statement after Instantiate throws; embedded-subwindow popup check broad; StopPlay sets mouse Visible unconditionally; overlay camera line stale in Play; picker off-centre (pre-existing)
Task 10: complete (commits 5461507..6de2ec1, review clean)
Task 11: dispatched (BASE 6de2ec1, implementer sonnet, carries ERROR-line failure, exit-134 retry, re-derived stair numbers)
Task 11: headless 779 vs windowed 629 ticks = frame-counted post-script settle (benign; reviewer derived 480+300*60/FPS).
Task 11: minor (deferred): settle counted in frames not ticks; level 11 28.6-unit fall unexplained (carried to Task 12: confirm legit ledge drop with screenshot); no UnsupportedTicks>0 unit test; watchdog can't fire during blocking load
Task 11: fix round 1/5 (1 addressed, 0 open — travel/jump thresholds; commits d55da3a..fb16871; implementer ran headless walk-check 30/30 ok after fix)
Task 11: complete (commits 6de2ec1..fb16871, review clean after 1 fix round)
Task 12: dispatched (BASE fb16871, implementer opus, carries docs-match-reality, level 11 fall check, FPS failure, README keys, checklist)
Task 12: minor (deferred): stray collision-view sentence in README roll/slide paragraph; crouch hold vs press wording; movement.md §10 parse
Task 12: complete (commits fb16871..c8a1360, review clean)
Final review: 1 Critical (start-script hiding removes collision from visible geometry re-shown by intro cutscenes, e.g. L8 doors 16 m from spawn), 2 Important (spring arm 60 Hz vs 120 Hz camera flicker into walls; crouch buffer +1/clear), must-fix minors (overlay speed line in Play, README stray sentence + crouch wording, unused InternalsVisibleTo).
Ruling: level-start env_show hiding applies to Invisible quads only (L1 927 + 5 in L19) — visible geometry re-shown by cutscenes before control must stay solid; rendering unchanged — costs: a visible quad hidden at start in the original would be solid in ours until M5 scripting.
Final fix wave: all addressed (commits c8a1360..e1beb99); re-review clean.
Final: minor (parked) — --look not limited to scripted runs and turns while paused; free-camera help line shown in Play — Ruling: can wait, cosmetic/debug-only — costs nothing for normal play.
