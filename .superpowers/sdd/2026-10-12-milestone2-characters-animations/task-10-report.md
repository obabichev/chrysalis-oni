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
