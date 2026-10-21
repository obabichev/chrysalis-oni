# SDD ledger — plan: docs/superpowers/plans/2026-10-20-milestone5a-scripting.md
Branch m5a in ~/dev/oni-nextgen-m5a from main f27fa7b. Method: each task replays its scratch reference commit (plan text is diff-equivalent; verified by git diff <ref> HEAD on task files), build+tests per task, then a task reviewer per task (parallel, read-only), fixes as follow-up commits, final opus review.
Task 1: complete (e6d8216) — review Approved C0 I0 M3
Task 4: complete (f9d1f0f) — review Approved C0 I0 M4
Task 7: complete (fff9181) — review Approved C0 I0 M6 (sound.md §4 minor fixed by Task 32)
Task 3: complete (a3df03d) — review Approved C0 I0 M5
Task 2: complete (8371842) — review Approved C0 I0 M7
Task 5: complete (a8316b4) — review Approved C0 I0 M6
Task 8: complete (c09c42b) — review Approved C0 I0 M4
Task 6: complete (3b2bdab) — review Approved C0 I0 M5
Task 10: complete (e0e49a6) — review Approved C0 I0 M4; RF1 pinned
Task 9: complete (a2d1043) — review Approved C0 I0 M5
Task 11: complete (e5efa69) — review Approved C0 I0 M5 (hurt/defeated sets removed in T13; dmsg moved in T22)
Task 13: complete (1622558) — review Approved C0 I0 M6. Parked: player body enters corpse ring (practically unreachable: player death ends the level via death screen); candidate for final fix wave
Task 12: complete (b17af5b) — review Approved C0 I0 M6
Task 16: complete (9181ab4) — review Approved C0 I0 M5; RF5 pinned
Task 15: complete (30ab25d) — review Approved C0 I0 M5; RF1 pinned
Task 14: complete (757187e) — review Approved C0 I0 M5
Task 18: review Needs fixes C0 I1 M5 — I1: PathFollower skip of stuck face/guard/fire point marks the NEXT point arrived (PathFollower.cs:369-372). Fix queued as follow-up commit after checks finish.
Task 20: complete (d16704a) — review Approved C0 I0 M5; RF4 pinned
Task 19: complete (d958702) — review Approved C0 I0 M4
Task 17: complete (13ae51b) — review Approved C0 I0 M6
Task 22: complete (3d3aac6) — review Approved C0 I0 M4
Task 24: complete (ecc05ba) — review Approved C0 I0 M6 (Clip minor worth a look)
Task 21: complete (4048736) — review Approved C0 I0 M5
Task 23: review Needs fixes C0 I1 M4 — I1: NeutralTalk treats SoundState.Say()==false (missing line) as "busy, wait" → neutral talk hangs forever with player input suspended. Fix queued.
Task 25: complete (ee07d63) — review Approved C0 I0 M5; RF3 pinned (modal/letterbox/death)
Task 26: complete (7530942) — review Approved C0 I0 M4; RF2 pinned. Fix-wave candidate: JsonCheckpointStore.Parse OverflowException on huge 'latest' (corrupt user file) — cheap, include.
Task 27: complete (b70e8dc) — review Approved C0 I0 M5
Task 28: complete (c060c75) — review Approved C0 I0 M7. Fix-wave candidate: script music slot not restarted after its voice is stolen (music could drop out).
Task 32: complete (d818cf6) — review Approved C0 I0 M4
Task 29: complete (d065791) — review Approved C0 I0 M8. Fix-wave candidate: intro ffmpeg conversion — possible pipe deadlock/no timeout (could hang first launch); temp-file race.
Task 31: complete (5cf426c) — review Approved C0 I0 M4. Fix-wave candidates: playthrough 'wait function' should clear _entered at wait start; playthrough-check.sh retry on Godot exit 134 like script-check.
Task 30: complete (aa38d9d) — review Approved C0 I0 M6. Fix-wave candidates: skip latched across modal; checkpoints.json non-atomic write and shared between AE/vanilla.
Fix wave 1 dispatched (opus) on branch m5a-fix in ~/dev/oni-nextgen-m5a-fix: 9 items, see fix-wave-1.md. After it: scoped re-review, ff m5a, final opus whole-branch review.
Fix wave 1: re-review Approved (item 2 ⚠️ accepted: missing neutral line loses its subtitle). Tasks 18 and 23: complete.
Final review: With fixes — C0 I2 M13 (sound plays while world frozen; X ClearPartners bypasses script delete). Final fix dispatch: I1, I2 + minors (interpreter non-script exception → script error, nesting limit, modal-close key leak, death→Lost test).
Merged into main c2380f9 (from m5a-fix 15d364f). Main: 1312 tests pass, game build 0/0. Worktrees removed; branches m5a/m5a-fix deleted; plan-m5a-scratch and plan-m5a-bsl branches kept.
