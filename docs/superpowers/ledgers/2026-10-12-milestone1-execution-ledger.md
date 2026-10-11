# SDD ledger — plan: docs/superpowers/plans/2026-10-12-milestone1-formats-level-viewer.md

Spec: docs/superpowers/specs/2026-10-12-milestone1-formats-level-viewer-design.md (§8 amendments override).
Branch m1-formats-viewer created from main at f9dfbe2.

## Pre-flight scan
| Tasks | Shared file/interface | Producer vs consumer | Finding |
|---|---|---|---|
| 1→2..8 | Tag, OniFormatException | Message format "file #i TAG @0xOFF: msg" matches assertions in T2 (@0x0), T4 (@0x3C), T6 (#7 TXMP) | consistent |
| 2→3,4,5,6 | DatFileBuilder, PayloadWriter, Link.Encode | T3/T4/T6 use Add/AddPlaceholder/At/Int32/... as defined | consistent |
| 2→3 | InstanceFile.TryFind excludes placeholders | LevelFiles.ResolvePlaceholder relies on it | consistent |
| 3→6,7,8 | LevelFiles.LinkedDescriptor/Resolve, GameData.FilePath/Globals/OpenLevel | used with the same signatures | consistent |
| 4→6,7,8 | template readers, GunkQuad.Point/TexCoord/Color, GunkFlags names | LevelGeometryBuilder, Cli, OniSplit geometry test | consistent; flag names match OniSplit (survey) |
| 5→6,8 | TextureDecoder, Txmp.FormatOffset, TexturePixelFormat | TextureLoader, OniSplitTextureTests | consistent |
| 6→7,8,10 | Level, LoadOptions, SurfaceGroup, OniSpace.ToEngineUv, LevelLoader.ReadEnvironment | ObjWriter, Cli, real-data tests, LevelBuilder | consistent |
| 6→7 | SyntheticLevel | CliTests counts (10 instances, 2 of 3 textures, TXMP 1 + 2 placeholders) | consistent |
| 9→10 | Main.cs | T10 replaces T9's skeleton entirely (intended) | consistent |
| 10→11 | OniSpace, LevelBuilder.VertexLightScale | T11 changes values + adds pin test | consistent |
| T1 self | step 1 creates branch / installs tools | already done by controller | Ruling below |
| T1 self | test project references Tools (Program.cs `return 0;`) | compiles | consistent |
| T2..T8 self | tests vs code checked during plan writing (DXT1 palettes, BGR555 values, dump row, list format) | — | consistent |
| T9/T10 self | game csproj disables ImplicitUsings; files use explicit usings | — | consistent |
| T11 self | needs a human to judge visuals | user is away | Ruling below |

Ruling: Toolchain installed by controller: .NET 8.0.425 via dotnet-install.sh into ~/.dotnet (no sudo available for the dotnet-sdk cask), Godot via `brew install --cask --skip-cask-deps godot-mono`. Every dotnet/Godot command needs PATH/DOTNET_ROOT pointing at ~/.dotnet; Task 1's README gets a note about this. — Why: the cask's .pkg needs sudo, and the user is away. — If wrong: the user can later install the official .pkg and delete ~/.dotnet; nothing in the repo depends on the location.
Ruling: Task 1 step 1 (`git checkout -b`) is skipped because the controller already created the branch. — Why: avoids a failing command. — If wrong: nothing.
Ruling: Task 11 runs autonomously as far as possible. The controller extends ViewerArgs with a screenshot option, takes window screenshots, and judges orientation/winding/brightness itself by looking at them; the final visual sign-off in docs/viewer-checklist.md is marked "pending user review". — Why: the user is away and asked for autonomous progress. — If wrong: the user re-judges from the screenshots and flips at most four OniSpace/LevelBuilder constants.
Task 1: minor (deferred): OniNextgen.sln has CRLF+BOM (git normalizes); *.actual.txt landed under "# macOS" in .gitignore; no test for non-ASCII Tag.Parse; Tag.Parse(null) → NRE.
Task 1: complete (commits f9dfbe2..4a5dd29, review clean)
Ruling: Commit trailers stay "Co-Authored-By: Claude Opus 5.5" even when the implementer subagent runs on another model — Why: the plan and the controller attribution say so, and it keeps commits consistent — If wrong: cosmetic; trailers could be reworded before merge.
Task 2: minor (deferred): InstanceFile.Open leaks RawFile handle if Parse throws (Windows file lock) — worth fixing before merge; InstanceFile owns passed-in RawFile (document); RawFile.Read offset+count overflow near long.MaxValue; untested branches (bad signature, unterminated name, tables exceed size, Open with/without .raw); dat-container.md table has unescaped '|' breaking a cell.
Task 2: complete (commits 4a5dd29..0b94f46, review clean)
Task 3: ⚠️ resolved: InstanceFile._byName excludes placeholders (checked InstanceFile.cs constructor).
Task 3: minor (deferred): GameData regex \d matches Unicode digits; TempDir.Dispose doesn't catch UnauthorizedAccessException (Windows); AE detection only checks installed_mods.xml in the opened folder; no test for level-first precedence when both files hold the name.
Task 3: complete (commits 0b94f46..5892a05, review clean)
Task 4: ⚠️ resolved: the "Verified against AE and vanilla level1" doc claim is true. The controller verified the offsets in the pre-plan survey with hex dumps and the OniSplit XML flag-bit mapping, and Task 8 re-checks it.
Task 4: minor (deferred): InstanceReader.Slice int overflow on offset+length (unreachable today); ctor exceptions carry no offset; no tests for negative count/truncated fixed-size/unterminated fixed string.
Task 4: complete (commits 5892a05..21b10f8, review clean)
Task 5: minor (deferred): no multi-block DXT1 test (block order/stride); 4444/5551 tests don't vary channels/alpha (Task 8's OniSplit pixel comparison covers both); no guard on zero/negative size; int overflow on w*h*4 for 65535² (TextureLoader rejects 0 sizes; max realistic 1024²).
Task 5: complete (commits 21b10f8..a21a0dd, review clean)
Task 6: minor (deferred): TextureLoader re-wrap double-prefixes context in messages; vertices duplicated per quad (no dedupe); color alpha forced 255 undocumented; MirrorZ/ReverseWinding coupling undocumented (Task 11 table covers it); triangle test checks counts only; no out-of-range texcoord test; progress test weak; LinkedDescriptor+Resolve double lookup; lenient catches only OniFormatException (IOException from raw read would abort load).
Task 6: complete (commits a21a0dd..ccadb88, review clean)
Task 7: real-data note: AE level1 export: 55,285 triangles, 143 PNGs, no unresolved TXMA placeholders. The controller looked at TXMPCAUTION01/TXMPCONTA_FRONT PNGs: decoded correctly (Russian "ВНИМАНИЕ" sign, upright, correct colors).
Task 7: minor (deferred): Cli validates data before command name; Find numeric-first; ObjWriter texture names may collide case-insensitively (no index prefix) — fix before merge; PngWriter w*h*4 int overflow / zero dims; no export-obj CLI test or multi-group ObjWriter test; Program doesn't catch InvalidDataException.
Task 7: complete (commits ccadb88..b5049c2, review clean)
Task 8: oracle adjustments independently verified by the reviewer (Opus) against raw bytes: TGA name collision encoding, OniSplit's uncompressed TGAs stored top-down, XML omits alpha 255. All justified; none can mask decoder bugs.
Task 8: minor (deferred): TgaReader treats every type-2 TGA as top-down (only 10 observed); docs example %4Ceft vs code comment %6Ceft ordering unclear; unmatched reference TGAs never reported.
Task 8: complete (commits b5049c2..e0c34ee, review clean)
Ruling: Task 9/10 "verify manually" steps (clicking through the GUI) are replaced by headless checks plus controller screenshot inspection in Task 11. — Why: the user is away and subagents can't drive the GUI. — If wrong: the user re-runs the manual checklist steps when they return (5 minutes).
Ruling: Godot editor builds C# with /usr/local/share/dotnet (6.0) and ignores ~/.dotnet. Workflow: run `dotnet build game/OniNextgen.Game.csproj` before running Godot. The user should install the official .NET 8 SDK .pkg (needs admin) when back; the README must say so (final fix wave). — Why: no sudo available. — If wrong: in-editor builds fail until the pkg is installed; runtime works.
Task 9: deviation accepted: LayoutPresetMode.Minsize (GodotSharp 4.7.2 name); Godot import via `--headless --import` instead of --build-solutions (env issue).
Task 9: minor (deferred): Old GameData disposed while a background read may run (race); cancel on first-run dialog leaves "Reading levels…"; unused using Domain; sln Release→Debug mapping.
Ruling: Task 10's Main.cs (full replacement) wraps FillPickerAsync's body in try/catch(Exception) → Fail(...), so --print-levels can't hang on unexpected exceptions. — Why: the reviewer found the fire-and-forget hang, and Task 10 rewrites this file anyway. — If wrong: harmless extra catch.
Task 9: complete (commits e0c34ee..0b24be1, review clean)
Task 10: ⚠️ resolved: LevelPicker.SetLevels doesn't call Show (only ShowReading does, and that runs before the load hides the picker); the picker has no LineEdit.
Task 10: minor (deferred): empty SurfaceGroup would misassign materials; Bookmarks.TryGet unchecked array; SavePng error ignored; checkerboard always built; GameData dispose race (from T9); mouse stays captured on focus loss.
Task 10: real-data note: AE level1 165 ms total, 144 groups, 55,285 tris, 156 textures, 0 missing, 0 issues; vanilla level1 172 ms.
Task 10: complete (commits 0b24be1..d35685d, review clean)
Ruling: Task 11 visual verification is delegated to an Opus subagent that adds `--camera=x,y,z,yaw,pitch` and `--screenshot=<png>` viewer args, takes windowed screenshots, views them, and applies the plan's decision table. The user's sign-off is recorded as pending. — Why: the user is away; images can be inspected by the model. — If wrong: the user rejudges from the committed findings and screenshots (outside the repo) and flips constants.
Task 11: decisions: Scale 0.1 (doors 3.3 m, kept pending character-height check), MirrorZ false, ReverseWinding true, FlipV false, VertexLightScale 1. Ghost + StairsUp/StairsDown quads are skipped (blue-grid editor markers); the reviewer verified it with screenshots and snapshot arithmetic.
Ruling: StairsUp/StairsDown skip accepted, beyond the plan's Ghost row. — Why: the evidence is data-wide (all use BLUEGRID02/NONE) and the screenshots show real stairs (flag Stairs) kept. — If wrong: revert one flag in LevelGeometryBuilder.NotRendered.
Task 11: minor (deferred): --screenshot has no watchdog; hangs if no --level or with --headless; malformed --camera silently ignored; no ViewerArgs tests; checklist commit label; VertexLightScale not pinned by test.
Task 11: complete (commits d35685d..85976c4, review clean)
Final review: With fixes. Important: README viewer+dotnet caveat; .gitattributes for snapshot on Windows; OBJ winding inside-out; RawFile handle leak on Parse failure; case-sensitive .raw lookup. Fix wave dispatched with M1-M6 cheap minors (see final-fixes.md). Remaining minors: can-wait per final triage.
Final fix wave: re-review clean (I1–I5, M1–M6 addressed; commits 85976c4..20bb2d9).
