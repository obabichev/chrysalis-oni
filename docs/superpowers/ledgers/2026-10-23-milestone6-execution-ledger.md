# SDD ledger — plan: docs/superpowers/plans/2026-10-23-milestone6-menus-saves.md
Mode: code built+verified by plan writers in ~/dev/oni-nextgen-m6-scratch (from e75f50e), replayed by cherry-pick onto m6-menus from main 64f.. (5b-2 merged); conflicts resolved: LevelWorlds.Data params (navigation + difficultyColumns), viewer-checklist (kept both sections). Combined build ok, 1965 tests pass with data.
T1 base=e1654d7 head=8d9c162 pkg=review-e1654d7..8d9c162.diff
T2 base=8d9c162 head=3d90429 pkg=review-8d9c162..3d90429.diff
T3 base=3d90429 head=034472d pkg=review-3d90429..034472d.diff
T4 base=034472d head=4314bfb pkg=review-034472d..4314bfb.diff
T5 base=4314bfb head=8ddd41b pkg=review-4314bfb..8ddd41b.diff
T6 base=8ddd41b head=2a1d58e pkg=review-8ddd41b..2a1d58e.diff
T7 base=2a1d58e head=c8ecd31 pkg=review-2a1d58e..c8ecd31.diff
T8 base=c8ecd31 head=515c539 pkg=review-c8ecd31..515c539.diff
T9 base=515c539 head=c21ac76 pkg=review-515c539..c21ac76.diff
T10 base=c21ac76 head=ec6e889 pkg=review-c21ac76..ec6e889.diff
T11 base=ec6e889 head=451e134 pkg=review-ec6e889..451e134.diff
T12 base=451e134 head=deac358 pkg=review-451e134..deac358.diff
T13 base=deac358 head=b8b6902 pkg=review-deac358..b8b6902.diff
Task 5: review Approved. Task 5: complete
Task 13: review Approved, Minors: cutscenes.md old intro text not marked superseded (fix in final round), long line. Task 13: complete
Task 12: review Approved, Minors parked. Task 12: complete
Task 8: review Approved, Minors parked; ⚠️ RestoreRequired after Load verified at Main.cs:1171. Task 8: complete
Task 7: review Approved, Minors parked (save on every slider step; VideoApplier first call forces windowed; no clamp tests). Task 7: complete
Task 1: review Approved; Minors — to fix in final round: Strings.Load uses System.IO on res:// (breaks exported builds; cross-platform is core) -> use Godot FileAccess; DeathScreen R key chooses index 1 (fragile) -> choose by key "restart". Task 1: complete
Task 11: review Approved, Minors parked (Main.cs grows ~200 lines; menu-check Exception grep broad). Task 11: complete
Task 10: review Approved; Minors — fix in final round: F5/F8 still act during a movie (gate them); parked: unused CachePath, silent conversion failure. Task 10: complete
Task 4: review Approved, 7 Minors parked; ⚠️ LoadAll exception handling verified at Main.cs:698-708 (falls back to in-memory SaveSlots.None). Task 4: complete
Task 2: review Approved. Task 2: complete
Task 6: review Approved (test evidence = writer's recorded runs + combined-branch full suite 1965 pass). Task 6: complete
Task 3: review Approved. Task 3: complete
Task 9: review Approved; to fix in final round: fixed dev keys (B,G,X,P,...) bindable to rebindable actions -> both fire (refuse as reserved, Task 8 ActionCatalog); look stick has no dead zone (real pads drift). Task 9: complete
All 13 task reviews done. Final review dispatched.
Final review: ready with fixes; Important: load failure strands player in dev picker; dev overlay over story play (shows Bungie level name, paths); fonts also read res:// via System.IO. Ruling: Gameplay setting [dev] developer_tools (default off) gates overlay/dev keys/F11/Shift+F9 in menu games — user still has AI overlay for testing — cost if wrong: one toggle. Final fix dispatched.
Combined (M6 on 5b-2) headless checks at b8b6902: walk, duel, range, script, playthrough, ai (10/10, 6/6), menu — all exit 0.
Final fix ce45fb4: 8 fixes; 1973 tests; walk 30, duel 12, range 22, script errors=0, playthrough 38801 both, ai 10/10 6/6, menu all; user folder untouched. Parked: silent failed slot write; stick moves Movies list behind video. Merge.
