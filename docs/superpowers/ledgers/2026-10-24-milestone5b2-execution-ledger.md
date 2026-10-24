# SDD ledger — plan: docs/superpowers/plans/2026-10-24-milestone5b2-navigation.md
Mode: code built+verified by plan writers in /Users/olegbabichev/dev/oni-nextgen-m5b2-scratch, replayed by cherry-pick onto m5b2-navigation (plan text diff-equivalent). Reviews in parallel (read-only), fixes in task order after.
T1 base=55343c0 head=b4bd5a0 pkg=review-55343c0..b4bd5a0.diff
T2 base=b4bd5a0 head=973f4fd pkg=review-b4bd5a0..973f4fd.diff
T3 base=973f4fd head=dba0837 pkg=review-973f4fd..dba0837.diff
T4 base=dba0837 head=a7c78aa pkg=review-dba0837..a7c78aa.diff
T5 base=a7c78aa head=2d2389e pkg=review-a7c78aa..2d2389e.diff
T6 base=2d2389e head=de64844 pkg=review-2d2389e..de64844.diff
T7 base=de64844 head=1b7108a pkg=review-de64844..1b7108a.diff
T8 base=1b7108a head=da7b783 pkg=review-1b7108a..da7b783.diff
T9 base=da7b783 head=e18649e pkg=review-da7b783..e18649e.diff
T10 base=e18649e head=f5c19ae pkg=review-e18649e..f5c19ae.diff
T11 base=f5c19ae head=dbb5ada pkg=review-f5c19ae..dbb5ada.diff
Task 10: review Approved, Minors parked (wall-clock median assert may flake, weak overrun assert, long README line). Task 10: complete
Task 2: review Approved, 4 Minors parked. Task 2: complete
Task 9: review Approved. Task 9: complete
Task 8: review Approved, Minors parked (PlayerErrand stale if film takes driver; long doc line). Task 8: complete
Task 11: review Approved, Minors parked (allow-list single entry/shared; wait route done may pass on first tick). Task 11: complete
Task 4: review Approved; Minors parked — NOTE for final review: RoomOf writes room hints into state hash (non-sim caller could change hash); Step returns early w/o nav before clearing granted search. Task 4: complete
Task 1: review Approved, Minors parked (task-1-review.md). Task 1: complete
Task 3: review Approved, Minors parked (task-3-review.md). Task 3: complete
Task 5: review Approved, Minors parked (task-5-review.md). Task 5: complete
Task 6: review Approved, Minors parked (task-6-review.md). Task 6: complete
Task 7: review Approved, Minors parked (task-7-review.md). Task 7: complete
Full suite at dbb5ada with real data: 1721 passed. Final review dispatched.
Final review: ready after one fix. Important: DropErrand doesn't clear given-up doors/chase target. Minors (a) RoomOf public writes hash hints, (b) near-wall goal re-plans each tick — fixed in same round (cheap, behaviour-relevant). Final fix dispatched.
Final fix f8e9e3f: 1723 tests, walk 30, duel 12, range 22, script errors=0 (hashes L2,3,4,6,10,12 changed by near-wall fix, explained), playthrough 38801 both, ai-check 10/10 @5318, 6/6 @10826. Controller read diff: OK. Merge.
