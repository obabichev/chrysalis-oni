# Milestone 1: Formats Library & Level Viewer — Design

- **Date:** 2026-10-12
- **Status:** Draft, awaiting review
- **Project:** oni-nextgen (working name)

## 1. Project context

oni-nextgen is a non-commercial, cross-platform **remaster** of Bungie's *Oni* (2001). It keeps the original levels and story and freely modernizes controls, camera, graphics and UI for new players.

### Agreed principles

- **Engine:** Godot 4 (.NET build). All code is C#.
- **Platforms:** Windows and macOS are required. Linux is optional but welcome.
- **Hybrid assets:** the engine loads the player's own original Oni files. Modern replacement asset packs override originals over time. A standalone release (no original files needed) is a separate decision for much later.
- **Clean code base:** all engine code is written from scratch. The leaked Oni source (hogsy/OniFoxed) is never copied into this repository. It may be consulted outside the repo as a behavior reference, and findings are described in our own words. Community documentation (oni.bungie.org wiki, OniSplit) is the preferred reference.
- **No Bungie data in the repo or builds.** Game files are supplied by the user at runtime.
- **Non-commercial.** A public release gets its own name and is described as "an engine for Oni". Proposed license is GPLv3; the repo stays private until the name and license are decided.

### Roadmap (each milestone gets its own spec, plan and build)

1. **Formats library and level viewer** (this document)
2. Characters: models and animations
3. Movement: third-person controller, camera, collision
4. Combat: melee combos, firearms, hit reactions
5. AI and BSL scripting: playable levels from start to finish
6. UI, menus, saves
7. Graphics remaster: PBR, lighting, post-processing, replacement packs (including the converted-asset cache)

## 2. Goal and scope of milestone 1

**Goal:** point the app at an Oni data folder, choose a level, and fly through it with a free camera, with level geometry and textures shown correctly.

| In scope | Out of scope |
|---|---|
| Reading `.dat` instance files and `.raw` files (`.sep` supported only as far as needed to be format-complete; PC data uses `.dat` + `.raw`) | Characters, animations |
| Cross-file links through `level0_Final` | Movable objects (doors, consoles, furniture) |
| Level environment geometry and its textures | Sound, AI, BSL scripting, collision |
| Level picker, free-fly camera, debug overlay | Lighting/graphics remaster, converted-asset cache |
| `onitool` CLI for inspecting and dumping data | Any modification of original files |

### Done when

1. Every level in **both** reference data sets (AE and vanilla, see §3) loads in the viewer without errors.
2. Level geometry has the correct orientation, and textures sit correctly on it, including transparent and two-sided surfaces. No missing-texture checkerboards appear for valid data.
3. The viewer runs smoothly (target 60+ FPS) on the reference Mac (Apple M1 Max).
4. The real-data test suite (§6.2) passes against both data sets.

## 3. Reference data

The user's copy is the Buka (Russian) PC retail release with the Anniversary Edition (AE) installed. It is extracted locally at `~/dev/oni-legal-data/Oni/`, outside the repo.

| Data set | Path | Notes |
|---|---|---|
| **AE (primary target)** | `Oni/AE/GameDataFolder/` | AE-rebuilt levels with mods 50–6000. Shared data moved into a large `level0_Final` (≈170 MB `.raw`). `level1_Final.dat` has 1,528 instances. |
| **Vanilla (secondary)** | `Oni/GameDataFolder/` | Original retail levels. `level1_Final.dat` has 9,361 instances. |

Both data sets use the identical PC format: template checksum `0x0003BCDF33DC271F`, version tag `VR31`, little-endian. Levels present: 0–4, 6, 8–14, 18, 19.

**Reference tool:** `Oni/AE/Tools/OniSplit.exe` runs on macOS under Mono. It is used **only** as a local test reference (§6.2). It is never bundled, copied into the repo or used at runtime.

## 4. Repository layout and tools

```
oni-nextgen/
  OniNextgen.sln
  src/
    OniNextgen.Formats/        pure .NET class library, no Godot dependency
    OniNextgen.Tools/          console app "onitool"
  tests/
    OniNextgen.Formats.Tests/  xUnit
  game/                        Godot 4 C# project (viewer for now, the game later)
  scripts/                     dev scripts (e.g. OniSplit reference export)
  docs/
    formats/                   format notes in our own words, with links to sources
    superpowers/specs/         design specs
    superpowers/plans/         implementation plans
```

- **Game data location:** set by the `ONI_DATA` environment variable or, in the viewer, a saved setting. It is never committed. `.gitignore` excludes `*.dat`, `*.raw`, `*.sep`, `*.bik` and local reference/output folders.
- **Tools to install:**
  - Godot 4.7 .NET build (`brew install --cask godot-mono`), alongside the existing standard build.
  - .NET 8 SDK or newer. Only 6.0 is currently installed, which is too old.
  - JetBrains Rider.
  - git, with a private GitHub repository.
- **Target framework:** whatever the Godot 4.7 .NET build requires (net8.0 minimum). `OniNextgen.Formats` targets the same version so the game can reference it directly.

## 5. Architecture

### 5.1 `OniNextgen.Formats`: three layers

Each layer depends only on the layer below it.

```
3. Domain      Level, Texture, Mesh, Material
                 clean C# objects: decoded RGBA8 pixels, triangle lists, material flags
                        ▲
2. Templates   one parser class per 4-char tag (TXMP, TXMA, AKEV, AGQG, AGQR, PNTA, …)
                 a registry maps tag → parser; links become typed references
                        ▲
1. Container   InstanceFile, RawFile, SepFile, GameData
                 headers, descriptor/name tables, lazy byte access,
                 cross-file link resolution (level N → level0)
```

#### Layer 1: Container

- `InstanceFile` opens a `.dat` file and reads only the header, instance descriptors, name table and template table. It checks the template checksum and version, and rejects unknown formats with a clear error.
- Instance data is read lazily on first access. Large binary data in `.raw`/`.sep` is read by offset through `RawFile`/`SepFile`.
- `GameData` represents a data folder. It discovers the level files, opens `level0_Final` as the shared base, and resolves links from level N into level0.
- Everything is read-only. Original files are never written.

#### Layer 2: Templates

- One small parser class per template tag. A registry maps tags to parsers. Tags without a parser are still listed with their raw size, but aren't parsed.
- Links between instances are exposed as typed references that resolve through `GameData`.
- Milestone 1 implements only the templates needed for level geometry and textures. These are expected to be the environment (`AKEV`) and its geometry/render data (`AGQG`, `AGQR`), the point, vector and texture-coordinate arrays it references, and textures (`TXMP`, `TXMA`). The exact list is confirmed during implementation against the format documentation and OniSplit XML, and is recorded in `docs/formats/`.

#### Layer 3: Domain

- `Texture` is fully decoded into RGBA8 regardless of the source pixel format. The formats to support are the 16-bit variants (BGR555, BGRA5551, BGRA4444), 32-bit (BGR/BGRA), and DXT1. It also carries metadata: size, wrap flags, mipmap presence, and an animated/environment-map reference if present.
- `Level` holds the environment geometry as triangle lists **grouped by texture/material**, plus a material description for each group (texture reference, transparent, two-sided, additive).
- Domain objects have no Godot types, so they are fully testable without the engine.

#### Error handling

- Parse failures throw a format exception that includes context: file, instance ID, tag and byte offset. For example: `level3_Final.dat #1234 TXMP @0x5A10: unknown pixel format 0x0F`.
- Broken links name both the source instance and the missing target.
- Consumers decide the policy: the **viewer** logs the error, substitutes a missing-texture checkerboard or skips the broken piece, and continues; the **tests** treat any error as a failure.

### 5.2 `OniNextgen.Tools` (`onitool`)

The CLI is our microscope for reverse engineering and debugging. It has four commands:

- `onitool list <level>`: instance counts per tag, or a filtered list of instances (ID, tag, name, size).
- `onitool info <level> <instance>`: the parsed fields of one instance, including resolved links.
- `onitool dump <level> <instance>`: a hex dump of the raw instance data.
- `onitool export <level> ...`: decoded textures as PNG, and level geometry as glTF or OBJ for viewing in other tools.

### 5.3 Godot viewer (`game/`)

**Startup flow:**

1. **Choose the data folder.** On first launch a folder picker appears, and the choice is saved to `user://settings.cfg`. `ONI_DATA` overrides it. The folder is checked by reading the header, and the viewer shows whether it detected AE or vanilla.
2. **Level picker.** A list of the level files found, using the level names stored in the data where available.
3. **Loading.** Parsing and building run on a background thread. A progress bar is shown and the window never blocks.

**`LevelBuilder`** (plain C# that only uses Godot types for its output):

- Each texture group in a domain `Level` becomes one `ArrayMesh` surface. Positions, normals and UVs are converted to Godot's coordinate system.
- The handedness and unit conversion is determined during implementation by comparing against what appears on screen, then documented in `docs/formats/`.
- Each texture becomes an `ImageTexture` with mipmaps. Material flags map to `StandardMaterial3D` settings: transparency mode, cull mode, blend mode.
- The first rendering is **unshaded**, showing textures as authored to verify correctness. Lighting belongs to milestone 7.

**Free camera and debug tools:**

- WASD plus mouse look, Q/E down/up, Shift to move faster, mouse wheel to change speed.
- An overlay showing FPS, triangle count, draw-call count and camera position.
- Toggles for wireframe, textures off, and highlighting missing textures.

**Deliberately deferred:** the on-disk cache of converted Godot resources. Load time per level is measured and logged. The cache is added in milestone 7 together with replacement packs, or earlier only if loading proves slow (more than about 5 seconds per level on the reference Mac).

## 6. Testing and verification

The process is TDD for the formats library. The viewer's logic lives in plain C# with tests; only the final visuals are checked by eye.

### 6.1 Unit tests with synthetic data (always run)

- A test helper, `DatFileBuilder`, builds tiny `.dat`/`.raw` files in memory with a header, instances, names and links. This keeps unit tests independent of Bungie data.
- Unit tests cover:
  - header and table parsing;
  - lazy instance access;
  - link resolution, including across files into level0;
  - each template parser;
  - `LevelBuilder`'s grouping by texture.
- The texture decoders get one test per pixel format, using hand-calculated pixel values.
- Corrupt input (truncated files, offsets out of range, broken links, unknown pixel formats) must produce the contextual errors from §5.1, never crashes, hangs or silent garbage.

### 6.2 Tests against the real data (run when `ONI_DATA` is set, skipped otherwise)

- **Smoke test.** For every level in both data sets: open it, parse every instance of every supported template, resolve every link, and build the domain `Level`. The pass condition is zero errors.
- **Differential test against OniSplit:**
  - A one-time script (`scripts/make-reference.sh`) runs OniSplit under Mono to export XML (`-extract:xml`) and PNG textures (`-extract:png`) into a local reference folder outside the repo, for example `~/dev/oni-legal-data/reference/`.
  - Tests compare our parsed fields with the XML for the supported templates.
  - Decoded textures must match OniSplit's PNGs **pixel for pixel**.
- **Snapshot of the data.** Instance counts per template per level, for both data sets, are stored in the repo as a small text file. It contains numbers only, no game content. Any change in parsing shows up as a diff.

### 6.3 Visual check (manual)

- A checklist for each level in `docs/`:
  - it loads;
  - orientation is correct;
  - textures sit correctly on surfaces;
  - transparency and two-sided surfaces look right;
  - there are no checkerboards;
  - FPS is acceptable.
- Screenshots from fixed camera positions at a few landmark spots are captured from the viewer into a local folder outside the repo. They're used to compare before and after renderer changes.

## 7. Risks and open questions

| Risk | Mitigation |
|---|---|
| The documented format differs from the AE data, since AE rebuilt levels | OniSplit, which built the AE data, is our reference; differential tests catch mismatches. |
| Handedness or UV-orientation mistakes | Settled once against the viewer, documented, and covered by a `LevelBuilder` test. |
| Some textures depend on rendering features we don't have yet (environment maps, animated textures) | Decode them correctly now, but render only the base texture; full support comes in milestone 7. |
| Large AE `level0` (170 MB `.raw`) makes loading slow | Lazy loading, so only data the level references is read. Load time is measured. |
| Godot .NET export on macOS (code signing, notarization) | Not needed for milestone 1, which runs from the editor or local builds. It's addressed before any public release. |
| Legal exposure | The principles in §1: clean code, no Bungie data in the repo or builds, non-commercial, separate name. |

## 8. Amendments after the format survey (2026-10-12)

Before planning, the binary layouts were checked against the reference data and OniSplit's XML and TGA exports. The findings below take precedence over earlier sections where they differ.

1. **Placeholders that don't resolve are normal, not errors.** Both data sets contain placeholder instances (flag `0x2`, no data) that exist in no file, for example `ONCCstriker_generic` or `TXMPCOLLISION`. The original engine resolves or ignores them at runtime. Placeholders resolve **by full name**, first in the level file and then in `level0_Final`. Placeholders inside `level0` are resolved the same way, against the level being loaded. An unresolved placeholder becomes `null` and is counted in load statistics and the data snapshot. It never fails strict loading. A link whose index is **out of range** is still a format error.
2. **No `.sep` support in milestone 1.** Neither PC data set uses `.sep` files: every TXMP's sep offset is 0. `SepFile` is deferred until Mac data is needed.
3. **Baked lighting.** Every level quad has four per-vertex colors (`AGQG`), which hold Oni's baked lighting. The unshaded first rendering (§5.3) shows **texture × vertex color**, which is how the original looks.
4. **Texture comparison precision.** OniSplit expands 4- and 5-bit channels by shifting (`v << 3`). We expand with bit replication (`v << 3 | v >> 2`) so full intensity maps to 255. The differential test (§6.2) therefore compares 16-bit formats **at source precision** (equal after shifting both values back down). 32-bit textures compare exactly, and DXT1 within ±8 per channel because of interpolation rounding. OniSplit exports only **named** textures; unnamed ones are covered by the smoke test.
5. **`onitool export` writes OBJ only** (no glTF) in milestone 1, and the test suite reads OniSplit's reference images as TGA.
6. **Detailed layouts** (header, descriptors, links, TXMP, AKEV, AGQG, AGQR, PNTA, TXCA, TXMA, ONLV) are recorded in `docs/formats/` as part of the implementation plan.
