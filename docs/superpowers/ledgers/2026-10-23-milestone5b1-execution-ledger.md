# SDD ledger — plan: docs/superpowers/plans/2026-10-23-milestone5b1-perception.md
Mode: code built+verified by plan writers in plan-m5b1-scratch, replayed by cherry-pick onto m5b1-perception (plan text diff-equivalent). Ruling: replay instead of re-transcribing — the commits ARE the plan's code, verified with all checks — cost if wrong: none beyond review catching what writers missed. Reviews dispatched in parallel (read-only), fixes applied in task order afterwards.
T1 base=8209e20 head=ef50a36 pkg=review-8209e20..ef50a36.diff
T2 base=ef50a36 head=a1497c0 pkg=review-ef50a36..a1497c0.diff
T3 base=a1497c0 head=c82cede pkg=review-a1497c0..c82cede.diff
T4 base=c82cede head=70a21de pkg=review-c82cede..70a21de.diff
T5 base=70a21de head=10860ce pkg=review-70a21de..10860ce.diff
T6 base=10860ce head=6d5e47f pkg=review-10860ce..6d5e47f.diff
T7 base=6d5e47f head=8cc23a0 pkg=review-6d5e47f..8cc23a0.diff
T8 base=8cc23a0 head=4798cbb pkg=review-8cc23a0..4798cbb.diff
T9 base=4798cbb head=f3db085 pkg=review-4798cbb..f3db085.diff
T10 base=f3db085 head=b96b0a1 pkg=review-f3db085..b96b0a1.diff
T11 base=b96b0a1 head=d1f36b9 pkg=review-b96b0a1..d1f36b9.diff
T12 base=d1f36b9 head=5545784 pkg=review-d1f36b9..5545784.diff
T13 base=5545784 head=116363a pkg=review-5545784..116363a.diff
T14 base=116363a head=7af8b47 pkg=review-116363a..7af8b47.diff
Task 2: review Approved, 4 Minor (parked: enum range casts, _unknownCombatIds mutable, catch only OniFormatException, blank line). Task 2: complete
Task 1: review Approved, 4 Minor parked (shared static arrays as IReadOnlyList, record list equality by ref, zeroed AI block vision 0, hard-coded survey numbers). Task 1: complete
Task 3: review Approved, Minors parked (task-3-review.md). Task 3: complete
Task 4: review Approved, Minors parked (task-4-review.md). Task 4: complete
Task 5: review Approved, Minors parked (task-5-review.md). Task 5: complete
Task 6: review Approved, Minors parked (task-6-review.md). Task 6: complete
Task 7: review Approved, Minors parked (task-7-review.md). Task 7: complete
Task 8: review Approved, Minors parked (task-8-review.md). Task 8: complete
Task 11: review Approved, Minors parked (task-11-review.md). Task 11: complete
Task 12: review Approved, Minors parked (task-12-review.md). Task 12: complete
Task 13: review Approved, Minors parked (task-13-review.md). Task 13: complete
Task 14: review Approved, Minors parked (task-14-review.md). Task 14: complete
Task 10: review Approved. Task 10: complete
Task 9: review Needs fixes — 2 Important (lazy glance looks at once via stale _turned; NotifyPursuit not limited to top contact + ChangeTarget used for same focus). Fix round 1 dispatched as a fix commit on top of HEAD 7af8b47 (later tasks build on Task 9).
Task 12 ⚠️ resolved: DrawAwareness is called only from DrawMarks, gated by MarksShown (HudVisibility.Marks: no cutscene/modal) at HudLayer.cs:96. Full test suite with real data on 7af8b47: 1585 passed, 0 skipped.
Task 9 fix round 1: 9908ff2 (1587 tests; walk 30, duel 12, script errors=0 (L10 hash changed), playthrough 16/16 both sets tick 38801, ai-check all stages). Ruling: same-focus knowledge -> no restart during timed glance, else Initial distance from where AI stands (leak dir empty; fallback). Scoped re-review folded into final review.
Final review: ready with fixes; 1 Important (fix 2 of 9908ff2 diverged from original pursuit restart). Ruling: revert to original rule (new knowledge about target -> GoTo even mid-glance, leash from job), keep top-contact limit as flaw fix — user rule 'original fixing obvious flaws'; repeated gunfire must be investigated — cost if wrong: guards chase more eagerly. Plus minor: no contact from deleted attacker. Final fix dispatched.
Final fix: e7ba247 (1590 tests; walk 30, duel 12, script errors=0 (L10 hash back to 0363795dd817c951), playthrough + ai-check unchanged). Controller re-review of diff: OK. Final review: resolved. Merge.
