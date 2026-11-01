# SDD ledger — plan: docs/superpowers/plans/2026-10-24-milestone5b3-melee-ai.md
Mode: built+verified by plan writers in ~/dev/oni-nextgen-m5b3-scratch (from 132a50b), replayed by an agent onto main 924d11a (M6 + playtest 3), scratch-only 2b149eb dropped; conflicts: LevelData.LoadAiSettings returns (combat, melee, columns); LevelWorlds.Data keeps difficultyColumns + meleeProfiles; checklist sections; ViewerArgs duelAi. Tip: 2100 tests, walk 32, duel 12+8 duel-ai, range 22, script errors=0, playthrough 38894 both, ai 12/12 6/6, menu ok.
T1 base=924d11a head=bb83f49 pkg=review-924d11a..bb83f49.diff
T2 base=bb83f49 head=a469ddd pkg=review-bb83f49..a469ddd.diff
T3 base=a469ddd head=c153790 pkg=review-a469ddd..c153790.diff
T4 base=c153790 head=73f0b94 pkg=review-c153790..73f0b94.diff
T5 base=73f0b94 head=7e0b9ad pkg=review-73f0b94..7e0b9ad.diff
T6 base=7e0b9ad head=5f514ec pkg=review-7e0b9ad..5f514ec.diff
T7 base=5f514ec head=e6b7749 pkg=review-5f514ec..e6b7749.diff
T8 base=e6b7749 head=72a2154 pkg=review-e6b7749..72a2154.diff
T9 base=72a2154 head=d993ee7 pkg=review-72a2154..d993ee7.diff
T10 base=d993ee7 head=f7744f3 pkg=review-d993ee7..f7744f3.diff
T11 base=f7744f3 head=4f820ba pkg=review-f7744f3..4f820ba.diff
Task 1: review Approved, Minors parked (AE/vanilla identity test compares names only; uint wrap in msg; unknown flags cast). Task 1: complete
Task 9: review Approved (real-data tests covered by replay agent's full suite with data: 2100 pass). Task 9: complete
Task 10: review Approved (duel-ai 8 lines verified by replay agent's headless duel-check). Task 10: complete
Task 2: review Approved, Minors parked. Task 2: complete
Task 11: review Approved, Minors parked (Attackers hold passes if character gone; 80% connect floor vs spec 90% — ruled gap, user feel test). Task 11: complete
Task 6: review Approved, 7 Minors parked. Task 6: complete
Task 5: review Approved, 4 Minors parked. Task 5: complete
Task 3: review Approved, 5 Minors parked. Task 3: complete
Task 7: review Approved, 5 Minors parked. Task 7: complete
Task 4: review Approved, 7 Minors parked. Task 4: complete
Task 8: review Approved, 8 Minors parked (stale flags e.g. _tauntBody). Task 8: complete
All 11 reviews done; final review dispatched.
Final review: ready after fixes. I1 Press without state/facing checks (wrong move launched; ~1/3 of connect misses); I2 DoPath doesn't end combat (original does) -> dum_train_block workaround. (a) narrow lying rule (Low-first allowed). All three fixed in final round (dispatched).
Final fixes f501b3a, c858830, c9db614, 59fe43d: 2105 tests; walk 32, duel 12+8, range 22, script errors=0, playthrough 38894 both (get-up input stays), ai L1 12/12 @7320, L2 6/6, menu ok. Connect: thug 82.6%, striker 88.1% (floor stays 80%, gap recorded). Merge.
