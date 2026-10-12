# Task 10 report

Status: DONE

Implemented all files at the brief's paths (helpers, four OniSplit differential test classes, replaced SmokeTests and
SnapshotTests, make-reference.sh, regenerated snapshot, three format-note edits).

Controller addition: `OniSplitXml.Names<T>` now emits single-flag names lowest-bit first, so `BoneMask.All` prints the 19
bone names (not "All"). New unit test file `Support/OniSplitXmlTests.cs` (All -> 19 names, subset ordering, zero -> "").

Results (real-data env vars set): `dotnet test` 209 passed, 0 failed. Without env vars: 194 passed, 15 skipped.
`dotnet build game/OniNextgen.Game.csproj`: 0 warnings, 0 errors. Every differential passed first run with the brief's
tolerances unchanged (no loosening, no parser fixes needed). Reference data already existed; the script was not re-run
(only `bash -n` checked). Snapshot diff only added 30 lines (15 per set), numbers match the brief's examples.

Concern: none. Note `real-data.actual.txt` is git-ignored.

## Fix round 1 (absolute tolerances)

Change: `FlatComparison.Same` now compares `|a-b| <= tol` (absolute). All tolerances in `TramXmlProjection.Tolerance` follow
the notes' absolute values (EKey 1e-4 deg, QKey 1e-6, heights/velocities 1e-5, positions/extents 1e-4, MinY/MaxY 0.01).
With absolute comparison every field passed except `/FinalRotation` (144 TRAMs, 3 distinct values: ours 180 vs OniSplit
179.999985, 90 vs 89.99999, -90 vs -89.99999). Max diff 1.5e-5 degrees = one float32 step at 180; ours computes
rad*180/pi, OniSplit prints its own float. animations.md lists no tolerance for FinalRotation (my 1e-5 came from the plan).
Exception: `/FinalRotation` tolerance set to 2e-5 (absolute, ~1 float32 ulp at 180), commented in code. Everything else is
unchanged. Decision for the controller: keep, or add the value to the notes' table.
Commands: `dotnet test --filter "FullyQualifiedName~OniSplit"` -> 10 passed; full `dotnet test` with env -> 209 passed.
