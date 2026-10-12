# Final whole-branch review: milestone 2 (characters & animations)

Branch `m2-characters`, base a8e5144, head 58b22b8, 16 commits, 82 files, +6081/−61.
Reviewer: Claude (Opus 5.5), read-only, one person in several passes: Formats domain and templates, then the viewer, then tests and docs, then real-data checks.

## What I verified myself
- `dotnet test` with the real-data env vars: **226 passed, 0 failed, 0 skipped** (32 s). `dotnet build game/OniNextgen.Game.csproj`: 0 errors. `git status` stayed clean.
- **Body-size scaling and pose/root composition, measured with `onitool export-char`** (AE, idle frame 0, minimum vertex Y in metres, body scale applied):

  | Class | Body | Idle | Scale | Lowest point | Highest point |
  |---|---|---|---|---|---|
  | konoko_generic | konoko | KONOKOidle1 | 1 | 0.002 | 1.715 |
  | mutantmuro | mutantmuro | COMGUYidle1 | 1.745 | −0.012 | 3.30 |
  | striker_dream_lab | striker_10 | STRIKEidle1 | 0.5 | −0.001 | 0.99 |
  | striker_easy_1 | striker | STRIKEidle1 | ~1 | −0.002 | 1.98 |
  | **SH_generic** | **TRBSSH_body_high** | **KONOKOidle1** | **1** | **0.230** | 1.58 |
  | SH_dream_lab | TRBSSH_body_high | KONOKOidle1 | 7 | 1.611 (= 7.0 × 0.230) | 11.09 |

  Every class whose body matches its animations stands within 1.2 cm of the floor, whatever its scale (0.5, 1, 1.745). So scaling and composition are right.
  - The float comes from Shinatama's body playing Konoko's animations: the TRAM height track places the pelvis for Konoko's longer legs.
  - The checklist blames the scale. In fact the float exists at scale 1 too (23 cm), and the scale only multiplies it. See I-2.
- **Pose composition is consistent across the layers.**
  - `Pose.World`, `CharacterBuilder.Apply`/`Instantiate` and `CharacterObjWriter` all use Translate(offset)·Rotate(q), the pelvis gets Root + offset, and the uniform scale sits on a child of the placed root.
  - `OniSpace.ToEngine(Quaternion)` passes rotations through unchanged (MirrorZ is false).
  - The OniSplit differentials pin the local rotations and root track per frame, and the body offsets and hierarchy. Konoko's feet landing at y = 0.002 independently confirms the world composition.
- **Thread safety.**
  - `RawFile` reads with `RandomAccess` and states that it is thread-safe. `InstanceFile` keeps the `.dat` as an immutable `byte[]`.
  - So a background level load and a background class load can run concurrently without harm.
  - Disposal races, for example a folder change during a load, surface as `ObjectDisposedException`. Every background path catches it (`Exception` catch-alls in `LoadLevelAsync`, `ShowClassAsync` and `RunCharacterArgsAsync`).
  - Godot nodes are only touched on the main thread, after `await`.
- **Resource lifetimes.**
  - `LevelFiles.Dispose` no longer closes level0 when Level == Globals (`OpenFiles(0)`). This is correct and needed by every AE path.
  - `CharacterMode` keeps `_files` open while the class's `AnimationSetEntry.Instance` refs are used, and disposes it on class switch.
  - `LevelCharactersLoader` disposes its files after loading. The returned `Character`s still hold entries into the closed file, but the viewer uses only the pre-decoded idle (see m-4).
  - Texture uploads are scoped per class or per level and disposed on switch. Disposing the C# wrapper before `QueueFree` runs is safe because the materials still hold references.

## Strengths
- The format and domain layering is clean: no Godot in Formats, raw Oni units throughout, and conversion only through `OniSpace`. The viewer, OBJ export and tests all share one pose definition.
- The differential testing exceeds the spec:
  - every TRAM and TRAC in both sets against OniSplit XML, with absolute tolerances taken from the format notes;
  - Konoko's body against the DAE, in both sets;
  - 5 animations per frame against the Collada export, in both sets;
  - all 1,948 CHAR placements.
- Done-when 1 and 2 are covered exhaustively:
  - all 124 AE and 566 vanilla class copies build strictly, with an exact expected-missing list;
  - every TRAM samples finitely at half frames.
- Done-when 6 is pinned by `Konoko_idle_is_about_17_units_tall`.
- The error policy is mostly consistent:
  - unresolved names are collected, de-duplicated and surfaced (CLI `unresolved N`, viewer overlay and info line);
  - lenient and strict are honoured in `CharacterLoader` and `LevelCharactersLoader`;
  - `OniFormatException` carries file, index, tag and offset in the template code.
- The controller's rulings are carried through correctly: per-class texture cache, FreeCamera ignoring input when not current, F7 working in Levels mode, `--anim` playing by default, and the absolute tolerances.

## Issues

### Critical
None.

### Important

**I-1. A bad CHAR or BINA in lenient mode loses the whole level, not only its characters.**
- File: `src/OniNextgen.Formats/Domain/Placements.cs:71` (`PlacementLoader.Read` is unguarded). The viewer calls it from `game/src/Main.cs:238-243`, inside the same `Task.Run` as `LevelLoader.Load`.
- What happens: an `OniFormatException` from `Objc.Parse`, `CharObjects.Read` or `Bina.ReadData` propagates out of `LevelCharactersLoader.Load` even when `Strict` is false. `LoadLevelAsync` then shows "Could not load level N" and the level geometry is never shown.
- Why it matters: it breaks milestone 1's lenient policy ("log the issue and continue") and the spirit of spec §3.4, where character problems are counted and never fatal. Task 8 deferred this as "one bad CHAR loses the level's characters", but across tasks the impact is the whole level.
- Fix:
  - In `LevelCharactersLoader.Load`, wrap `PlacementLoader.Read` in `catch (OniFormatException ex) when (!options.Strict)`: add a `LoadIssue` and use empty placements.
  - Add a synthetic test with a truncated OBJC; `PlacementPayloads` already exists.
  - Optionally, also catch non-format exceptions from the character half in `LoadLevelAsync`, so the geometry still shows.

**I-2. The Shinatama float is misdiagnosed in the docs, and it affects placed characters (Done-when 5 evidence).**
- File: `docs/viewer-checklist.md:157-159` (Findings) and `:102` (Body size row).
- What's wrong: the docs say the float is a scale-7 effect and that "she appears only in the dream level". Measured:
  - `SH_generic` at scale 1 floats 0.23 m;
  - `SH_dream_lab` is placed in no level, since it is spawned by script;
  - `SH_generic` is placed in level 10 (`ShinShin`, flags `Spawned`, present at start) and 4 times in level 13, in both data sets.
- Root cause: Shinatama's body (`TRBSSH_body_high`) plays Konoko's animations (`KONOKOidle1`), so the height track lifts her pelvis for longer legs. This is not a defect in body-size scaling or in pose/root composition, and no code change is needed for milestone 2.
- Why it matters: Done-when 5 says "at the right spot". The checklist claims that every judged character stands on the floor, yet 5 placements per set float 23 cm, and the stated cause would send milestone 3 looking in the wrong place.
- Fix (docs only):
  - Correct the finding: body and animation leg-length mismatch, 0.23 m at scale 1, multiplied by scale.
  - List the affected placements.
  - Add an open question to `docs/formats/characters.md` (Body size / Idle) for milestone 3: how the engine grounds characters whose body differs from their animation set, for example foot-contact grounding or a per-class height correction.

**I-3. In the Characters mode the floor grid does not follow root motion.**
- File: `game/src/CharacterMode.cs:50` (grid created once at the origin) and `:163-171` (the camera follows the pelvis).
- What happens: with root motion on, a run leaves the 10 m grid after about 1 s, and the character then animates in a void.
- Why it matters: Done-when 4 is a user sign-off by eye, and root motion (travel speed against foot sliding) is exactly what the user must judge. Without a floor reference the root-motion option cannot be evaluated.
- Fix: keep a reference to the grid and, in `_Process`, set `grid.Position = new Vector3(Mathf.Snapped(pelvis.X, 0.5f), 0, Mathf.Snapped(pelvis.Z, 0.5f))`. The lines stay world-fixed, so the travel stays visible. About 3 lines.

**I-4. README regression: a fresh clone cannot run with `godot-mono --path game` alone.**
- File: `README.md`, section "Run the viewer" ("That is all you need to run it … run that build yourself only if you change code").
- What's wrong: `game/.godot/` and `bin/` are git-ignored, so a fresh clone has no compiled C#. Per the README's own caveat, the Godot editor builds with the system dotnet 6, which cannot build the net8 project. Milestone 1's README correctly said "build first".
- Fix: restore "run `dotnet build game/OniNextgen.Game.csproj` once after cloning and after every code change". Keep the new `--settle` and mode documentation.

### Minor
- **m-1. A process file is committed.** `.superpowers/sdd/2026-10-12-milestone2-characters-animations/task-10-report.md` was added in 65558e5 and amended in 247acc8. It is the only tracked file under `.superpowers/`; `.superpowers/sdd/.gitignore` ignores the rest. Fix: `git rm --cached` it before merge.
- **m-2. The loop rounding guard does not carry the loop over.** `src/OniNextgen.Formats/Domain/Pose.cs:73`: `if (f >= n) f = 0;` resets the frame but not `loops`, so for one sample the root jumps back by a whole loop's travel. This is Task 6's deferred minor. Fix: `{ f = 0; loops += 1; }`, plus a unit test at `frame = k·n − ε`. It is a one-line correctness fix in a domain API that milestone 3 builds on.
- **m-3. Overlay composition lives only in the viewer.**
  - `game/src/CharacterMode.cs:200-209` composes "overlay over the idle". `onitool export-char --anim <overlay>` (`src/OniNextgen.Tools/Cli.cs:231-247`) samples the overlay alone, so the bones it does not drive come out unrotated.
  - Recommend a domain helper (for example `Character.Sample(animation, frame, loop, rootMotion)` that applies `ApplyOverlay` over the idle), used by both the viewer and the CLI.
  - This can wait for milestone 3, which needs it anyway.
- **m-4. `Character` objects can outlive the files their animation entries point to.** The objects returned by `LevelCharactersLoader` hold `AnimationSetEntry.Instance` refs into a disposed `LevelFiles`. This is documented on `AnimationSetEntry` but easy to trip over in milestone 3. Can wait; add a sentence to the `LevelCharacters` summary.
- **m-5. `CharacterMode` keeps the previous data's state after a folder change.**
  - After a folder change, `_built`, `_files` and `_listed` still refer to the old, disposed `GameData`.
  - Clicking an old animation then throws `ObjectDisposedException` inside a signal handler. Godot logs it and nothing crashes.
  - Fix later: clear `_built`, `_files` and `_listed` in `OpenAsync` when `data` changes.
- **m-6. The level file is opened twice per level load.** `LevelCharactersLoader.Load` opens it a second time (`data.OpenLevel`) after `LevelLoader.Load` already did. It costs some I/O and is not a correctness problem. Can wait.
- **m-7. `onitool chars` stops at the first bad class and prints no issue counts.** Its lenient `Load` (`Cli.cs:206`) aborts the whole listing on one bad class and does not print issue counts, while the viewer and the overlay do. Can wait.

## Done-when evidence check
| # | Evidence | Verdict |
|---|---|---|
| 1 | `Every_character_class_builds_in_both_data_sets` (strict, 124/566, exact expected-missing list); the smoke script `--character=all` | Met |
| 2 | `Every_animation_samples_finite_poses` (>2,600 TRAMs, half frames, unit quaternions) | Met |
| 3 | Body DAE (both sets), every TRAM/TRAC XML, 5 animations per frame (both sets) | Met; exceeds spec §5 |
| 4 | Screenshots judged by the model; interactive controls unverified | **Pending user sign-off**; I-3 (and m-8 below) should be fixed before that session |
| 5 | 28 player starts, level 8 crowd, 120 FPS (vsync cap) everywhere | Met for the player starts and FPS. 5 SH_generic placements float 23 cm (I-2: document it). User sign-off pending |
| 6 | Konoko test, environment.md, OniSpace comment, spec §8.11 | Met |

## Triage of the deferred minors in the ledger

**Fix before merge:**
- Task 6, `Pose.cs:76` (now line 73) rounding guard not advancing `loops` → m-2. One line, a domain correctness fix.
- Task 8, `PlacementLoader.Read` not guarded in lenient mode → I-1. Across tasks, this loses the whole level in the viewer.
- Task 5, the doc line "First level is ignored" (`docs/formats/animations.md:211`) describes behaviour that does not exist in `AnimationSetLoader`. Delete or reword it. Trivial, and it misleads milestone 3.
- Task 13, stale milestone 1 checklist scale line (`docs/viewer-checklist.md:62-65`, "Recheck once characters are loaded"). Add "confirmed in milestone 2, see below". Trivial.
- Task 11, "Space/arrow focus conflicts" → **m-8**.
  - `CharacterMode._UnhandledInput` (`game/src/CharacterMode.cs:174`) only sees keys that the GUI did not consume.
  - After clicking an ItemList or a Button, Space is consumed as `ui_accept`/`ui_select` by the focused control, so play/pause stops working or a button fires instead. I expect Up/Down to move the list selection, which re-triggers `ItemSelected` and starts another animation. I did not run this interactively.
  - These are the exact controls the user must sign off for Done-when 4. Fix before the sign-off session:
    - handle Space, Left and Right in `_Input`, unless a `LineEdit` has focus;
    - or set `FocusMode = None` on the buttons and check boxes;
    - and release ItemList focus after a selection.

**Can wait (milestone 3 or later), with reason:**
- Task 1: `LevelBuilder.Repeats` has no unit test. A one-liner, visually verified.
- Task 2: weak face-normal unit cases. The OniSplit body differential covers all of Konoko's triangles in both sets.
- Task 3: `ParentsFromLinks` with an empty list throws IndexOutOfRange. It is unreachable through `BodyLoader`, which checks for 19 entries first. Error context names TRCM for TRIA/TRGA problems; cosmetic.
- Task 4: the overflow test asserts only the message prefix; the `PartReader` catch is mostly dead; the `Animation` arrays are mutable. Hardening and API polish only.
- Task 5: `AnimationSet.Merge` has no direct test (it is covered through the loader). The 569-entry count is now pinned via the CLI and real-data tests.
- Task 6:
  - Without looping, the clamp loses the last tick of root travel. That matters only for milestone 3's movement, where the transition rule will be decided.
  - `animations.md` has a markdown lazy continuation; cosmetic.
  - The rest-position test uses exact float equality; it passes deterministically.
- Task 7:
  - `CharacterLoadCache` caches only successful textures (duplicate issues in lenient mode only).
  - `CharacterCatalog` reads every vanilla level (background, about 1 s).
  - The null Animations link issue is untested.
  - The counts are pinned in Task 10.
- Task 8: OBJC loop bounded by block length rather than the declared size (still bounds-safe); enums cast without a range check (display only).
- Task 9: `--frame` ignored without `--anim` in onitool; options dropped on other commands; the "first file" test only checks level0 against level1; the unanchored `scale 1` regex. All are test or CLI ergonomics.
- Task 10:
  - The sampled-frame test skips bones without `rotX`. It still compares more than 400 frames, and non-overlay animations have all bones.
  - The body test ignores `TryFind` results.
  - The TRAC count check (`>=23`) is weak.
  - `Names` drops unnamed bits.
  - Level-wide unresolved names are not checked. The class-level check is exact, and the level-level check is a test gap only.
- Task 11:
  - The play/pause decision is untested in `Playback`.
  - Animation load errors have no UI (logged by Godot, real data never hits it).
  - The class list highlight desyncs while loading.
  - `--character=all` exits 0 despite issues (strict tests cover the data).
  - The panel layout cuts off the Lighting checkbox, and the `--character` class is not highlighted (cosmetic).
  - The camera target height is fixed (cosmetic).
- Task 12:
  - A failed `ShowLevel` leaves a stale `_levelCharacters`, so F4/F6 then hit a freed node. That needs a prior build failure; the exception is logged, with no crash. Two-line fix (null the fields before rebuilding), worth bundling with I-1.
  - One bad class aborts the level layer.
  - The summary says "N shown" while F4 is off; F5/F7 don't refresh the overlay. Cosmetic.
- Task 13: checklist commit and header wording; cosmetic.

**Task 13 findings:**
- **Dimming is a weak cue (0.32×).** Can wait. The spec only asks that these characters be "shown dimmed", which works. Labels (F5) say "not present at start", and F6 filters them out. A tint or desaturation is milestone 7 shading work.
- **SH_dream_lab floats 1.6–2 m.** Not a scale or composition defect (see the table above). Fix the docs now (I-2); the engine rule is for milestone 3.
- **The floor grid does not follow root motion.** Fix now (I-3). It blocks the Done-when 4 sign-off of root motion.
- **The uppercut fist is cut off.** Can wait (cosmetic; the wheel zooms out).
- **Interactive keys are unverified.** This belongs to the user's sign-off. Fix m-8 first so that the session is meaningful.

## Declined to judge
- Whether Oni's engine itself floats Shinatama, or grounds her by foot contact: unknowable without the original engine (the leak is not consulted, by policy). Left as an open question for milestone 3 (I-2).
- Whether weighted-random idle choice should replace "first match" (spec §8.8 chose determinism; plan ruling).
- Single-axis texture clamp being repeated: an explicit controller ruling (C-6) with milestone 7 follow-up.
- Unresolved placeholders inside a resolved class becoming `OniFormatException` (`Required.Link`): an explicit controller ruling (C-2).
- Commit trailer model names: an explicit ruling, cosmetic.
- Godot resource memory between GC cycles (meshes and materials of freed characters released by the finalizer): the same pattern as milestone 1, not observable at these sizes.
- The FPS evidence at the vsync cap (120): it meets the "60+" target. Uncapped headroom was not requested.

## Assessment
**Ready to merge: with fixes.** The format, domain and pose layers are correct and thoroughly differential-tested against OniSplit. The Task 13 float is not a scaling or composition bug. Before merging:
- fix I-1 and m-2 (small code fixes, each with a test);
- fix I-3 and m-8 (viewer usability that gates the user's Done-when 4 sign-off);
- correct I-2 and I-4 (docs);
- untrack m-1;
- make the two trivial doc fixes from the triage.

None of this changes the architecture.
