# Milestone 2: Characters & Animations Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Every Oni character class in both data sets is assembled, textured and animated from the player's own data, the viewer shows any class playing any animation and every level's placed characters in their idle pose, and the world scale is settled.

**Architecture:** `OniNextgen.Formats` grows the same three layers as milestone 1. **Templates** (one parser per tag: `M3GM`/`VCRA`/`IDXA`, `TRBS`/`TRCM`/`TRGA`/`TRTA`/`TRIA`/`TRMA`, `TRAM`, `TRAC`, `ONCC`, `BINA` → `OBJC` → `CHAR`) decode bytes into plain records. The **Domain** layer builds `Body` (19 rigid parts), `Animation` (quaternion keys, root motion, gameplay records), `AnimationSet` (merged collection chain), `Pose`/`PoseSampler` (nlerp, loops, root motion, overlays, world transforms), `Character` and `CharacterPlacement`, all in Oni units and without Godot types. `onitool` and the Godot viewer consume the domain; the viewer converts with `OniSpace` exactly like level geometry.

**Tech Stack:** C# 12 / .NET 8 (net8.0, any SDK ≥ 8), xUnit 2.9, Godot 4.7.2 .NET (`godot-mono`), Mono only to run OniSplit for reference exports, macOS dev machine (Apple M1 Max).

**Spec:** `docs/superpowers/specs/2026-10-12-milestone2-characters-animations-design.md`. Read §8 "Amendments after the format survey" first: it overrides earlier sections. The byte layouts are in `docs/formats/bodies.md`, `animations.md` and `characters.md`; this plan cites them instead of repeating them. Milestone 1's spec and `docs/formats/dat-container.md` still apply (placeholders, links, error format).

## Global Constraints

- Work on branch `m2-characters`, created from `main` in Task 1. Every commit message ends with a blank line and `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>` (use `git commit -m "<subject>" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"`).
- Shell setup for every task (the .NET SDK lives in `~/.dotnet`; Godot needs `DOTNET_ROOT` too):
  ```bash
  cd ~/dev/oni-nextgen
  export PATH="$HOME/.dotnet:$PATH" DOTNET_ROOT="$HOME/.dotnet"
  export ONI_DATA_AE="$HOME/dev/oni-legal-data/Oni/AE/GameDataFolder"
  export ONI_DATA_VANILLA="$HOME/dev/oni-legal-data/Oni/GameDataFolder"
  export ONI_REFERENCE="$HOME/dev/oni-legal-data/reference"
  export ONISPLIT="$HOME/dev/oni-legal-data/Oni/AE/Tools/OniSplit.exe"
  ```
  Unit-test runs that must not touch real data use `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`.
- The project must keep building after every task: `dotnet build game/OniNextgen.Game.csproj` (0 errors) and `dotnet test` (all pass; real-data tests skip without the env vars).
- `OniNextgen.Formats` never references Godot; it uses `System.Numerics` (`Vector2`, `Vector3`, `Quaternion`). Domain data stays in **raw Oni units and Oni winding**; only the viewer (and the OBJ exporters) convert, always through `OniSpace`.
- **Never commit** Bungie data (`*.dat`, `*.raw`, `*.sep`, `*.bik`, `*.oni`), OniSplit output, screenshots or anything from the leaked Oni source. The leak is not consulted for this milestone. Original files are opened read-only. Unit tests build synthetic data with `DatFileBuilder`/`PayloadWriter` (and the new `RawBlob`, `TramWriter`).
- Format errors are `OniFormatException` with the message shape `"<file> #<index> <TAG> @0x<offset>: <message>"`. Unresolved placeholders are never errors: they become `null` and are counted (spec M1 §8.1, M2 §8.2). Out-of-range links are errors.
- Field offsets **count from the instance start including the 8-byte header**, as in `docs/formats/`. `.raw` offsets in TRAM/BINA are absolute file offsets.
- Godot project: `ImplicitUsings` is off in `game/` (write explicit `using`s), `TreatWarningsAsErrors` is off there and on everywhere else. Files in `game/src` that have no Godot types (`ViewerArgs.cs`, `Playback.cs`) are compiled into the test project with `<Compile Include … Link=…>` so they get unit tests.
- Commands: `godot-mono` is Godot 4.7.2 .NET (`GODOT="${GODOT:-$(command -v godot-mono)}"`). Windowed screenshots need a display (not `--headless`).

## Review Focus

Five input classes the spec implies but does not spell out, most likely first. Each is pinned by a test in the owning task.

1. **A partial copy without `level0_Final.raw`** (AE keeps every character in level0). Expected: in lenient mode the class still loads, untextured and in its rest pose, with issues naming the missing `.raw`; strict loading fails with context. Task 7, `Without_level0_raw_a_class_loads_untextured_in_its_rest_pose_in_lenient_mode`.
2. **A placed class that exists but is corrupt** (truncated `ONCC`). Expected: the level and its other characters still load; the placement is counted as unresolved with an issue; strict loading fails. Task 8, `A_placed_class_that_fails_to_load_is_counted_in_lenient_mode_and_fatal_in_strict_mode`.
3. **A class without an idle** (vanilla level 18's `sniper_generic`, whose collection exists nowhere). Expected: `chars` shows `idle (none)`, `export-char` writes the rest pose and says so, the viewer shows the rest pose; nothing crashes. Task 7, `An_unresolved_collection_is_counted_and_not_fatal`; Task 9, `A_class_without_an_idle_exports_its_rest_pose`.
4. **Stepping before frame 0, playing past the end with loop off, out-of-range speeds.** Expected: looping wraps (frame −1 shows the last frame), non-looping clamps and stops, speed stays within 0.1×–2×. Task 11, `PlaybackTests`.
5. **The same class in several vanilla level files.** Expected: `onitool` uses the first file that has the class, `--level N` uses level N's copy and falls back to level0 like the game, and a class missing from both is a usage error, not a crash. Task 9, `Level_option_picks_a_level_copy_and_falls_back_to_level0`.

## Rulings made while planning (deviations from the spec, with evidence)

These were checked against the real data while writing this plan (all numbers below come from runs over both data sets).

- **Textures with an environment map keep a reflection mask in alpha, not transparency.** Konoko's face (`TXMPIteration001/KS_face`, BGRA4444, 92% of pixels with alpha < 128) vanished under alpha scissoring. Every character texture with alpha (167 AE, 668 vanilla links) has an environment map, none has alpha without one, and no level texture has an environment map. `Texture.AlphaIsOpacity` encodes the rule (Task 1); level rendering is unchanged by it.
- **Single-axis wrap.** `StandardMaterial3D` repeats or clamps both axes together, so a texture clamps only when both wrap flags are set; single-axis clamping (91 vanilla / 28 AE level textures, no character textures) keeps repeating until milestone 7's shaders (Task 1).
- **More expected-missing names.** Besides spec §8.2's two vanilla level 18 cases, nine `TRAM` placeholders listed in character collections exist in no file of either set (`KONPISrecoil_stand`, `KONCOMpunch_low_thw_tgt`, `KONCOMcrouch_block1`, `KONCOMthrow_rev`, `KONRIFturn_right`, `KONOKOlev18_ZomStand`, `KONOKOcorner_hide`, `KONPIScorner_hide`, `NINRIFturn_right`; OniSplit's log reports the same). They are counted, never fatal, and the real-data tests accept exactly these (Task 10).
- **Konoko's height.** Her idle frame 0 mesh spans 17.1 units from sole to crown (feet at y ≈ 0), i.e. 1.71 m at `OniSpace.Scale` 0.1. Spec §8.11's 18.3 is the TRAM position track's precomputed toe-to-head value (1.83 m). Both support Scale 0.1; the test pins the measured mesh (Task 10).
- **Collection merging** (spec §3.2, not verified in the engine): an ancestor's entry is dropped when a nearer collection already has an entry with the same (from state, type, varient); entries sharing a key within one collection are all kept (weighted choice) (Task 5).
- **Overlay composition** (spec §8.7 says "on top of the idle"): replaced bones take the overlay's rotation, used bones get `base · overlay`, the root stays the base's. Judged visually in Task 13 (Task 6).
- **OniSplit triangle corner order.** For triangles flipped by the face-normal rule, OniSplit starts at another corner of the same, equally wound triangle; the body differential compares triangles up to rotation (Task 10).
- **Task boundaries.** The `--character/--anim/--frame` viewer arguments (task list item 12) move to Task 11 so the
  Characters mode can be verified headlessly and by screenshot in its own task; Task 12 keeps the level characters, the
  batch watchdog and the smoke script. `--orbit` (orbit camera pose) and `--settle` (frames before a screenshot, for a
  steady FPS reading) are added for the visual checks. `onitool info` on `BINACJBOCharacter` lists the placements
  present at start (the player start) so screenshots can be aimed at them.
- **Body DAE for the per-frame oracle.** `-anim-body:` uses `TRBSkonoko_body_high.oni` in both sets (verified byte-identical to the AE `ONCC`-based export); this avoids exporting the class's dependencies (Task 10).

## File Structure

```
src/OniNextgen.Formats/
  Templates/InstanceReader.cs      + ReadByte, ReadArrayCount16 (uint16 counts)
  Templates/MeshTemplates.cs       VCRA, IDXA, M3GM (M3gmRecord)
  Templates/Bones.cs               Bone enum (19 parts), BoneMask flags, Bones.NodeNames
  Templates/BodyTemplates.cs       TRBS, TRCM (TrcmRecord), TRGA, TRTA, TRIA (TriaEntry), TRMA
  Templates/AnimationEnums.cs      AnimationType, AnimationState, AnimationFlags, AnimationVarient, AnimationDirection, AttackFlags, FootstepType
  Templates/Tram.cs                TramHeader, TramParts, TramRecord and the gameplay records; Tram.ReadHeader / Tram.Read
  Templates/Trac.cs                TRAC (TracRecord, TracEntry)
  Templates/Oncc.cs                ONCC (OnccRecord: body set, textures, size, collection, aiming screens, raw bytes)
  Templates/Bina.cs                BINA (record, .raw data, data tag)
  Templates/Objc.cs                OBJC object list (ObjcObject, ObjcList)
  Templates/CharObject.cs          CHAR object (CharObject) and its enums
  Domain/Texture.cs                + RepeatU/RepeatV, HasEnvironmentMap, AlphaIsOpacity
  Domain/OniSpace.cs               + ToEngineDirection, ToEngine(Quaternion)
  Domain/Required.cs               internal helper: a link that must resolve
  Domain/PartMesh.cs               PartMesh, EngineMesh, PartMeshBuilder (strips, winding fix), PartMeshLoader
  Domain/Body.cs                   BodyPart, Body, BodyLoader (slot 4, parents from child/sibling links)
  Domain/Animation.cs              BoneTrack, AnimationGameplay, Animation, AnimationLoader (Euler/quaternion keys)
  Domain/AnimationSet.cs           AnimationSetEntry, AnimationSet (merge, idle), AnimationSetLoader
  Domain/Pose.cs                   BoneTransform, Pose (world transforms), PoseSampler
  Domain/Character.cs              Character, CharacterLoadCache, CharacterLoader, CharacterClassEntry, CharacterCatalog
  Domain/Placements.cs             CharacterPlacement, PlacementLoader, LevelCharacters, LevelCharactersLoader
  Container/GameData.cs            + OpenFiles(0) for level0 on its own
  Container/LevelFiles.cs          Dispose leaves level0 open
  Export/CharacterObjWriter.cs     posed character → OBJ + MTL + PNG
src/OniNextgen.Tools/Cli.cs        + chars, anims, export-char; info for the new tags
tests/OniNextgen.Formats.Tests/
  Support/PayloadWriter.cs         + Int16, Byte
  Support/CharacterPayloads.cs     synthetic part meshes and bodies
  Support/RawBlob.cs               in-memory .raw
  Support/TramWriter.cs            synthetic TRAMs
  Support/AnimationPayloads.cs     synthetic TRAMs/TRACs in a .dat
  Support/SyntheticCharacters.cs   data folder with AE-style and vanilla-style classes
  Support/PlacementPayloads.cs     synthetic CHAR objects and BINACJBOCharacter
  Support/OniSplitXml.cs, FlatComparison.cs, TramXmlProjection.cs, OniSplitCollada.cs, ExpectedMissing.cs   real-data helpers
  Templates/MeshTemplateTests.cs, BodyTemplateTests.cs, TramTests.cs
  Domain/TextureFlagTests.cs, PartMeshTests.cs, BodyLoaderTests.cs, AnimationLoaderTests.cs, AnimationSetTests.cs,
         PoseSamplerTests.cs, CharacterLoaderTests.cs, PlacementTests.cs
  Tools/CharacterCliTests.cs
  Viewer/PlaybackTests.cs, ViewerArgsTests.cs      (compile game/src/Playback.cs and ViewerArgs.cs)
  RealDataTests/OniSplitBodyTests.cs, OniSplitAnimationTests.cs, OniSplitSampledFrameTests.cs, OniSplitCharacterTests.cs
  RealDataTests/SmokeTests.cs, SnapshotTests.cs    (extended)
  Snapshots/real-data.txt                          (regenerated: numbers only)
game/src/
  LevelBuilder.cs                  wrap flags, AlphaIsOpacity, public Checkerboard
  Playback.cs                      play head (pure C#)
  CharacterBuilder.cs              CharacterAssets, BuiltCharacter, CharacterBuilder
  OrbitCamera.cs                   orbit camera for the Characters mode
  CharacterMode.cs                 the Characters mode (stage, lists, controls, overlay)
  LevelCharacterLayer.cs           placed characters in a level
  LevelPicker.cs                   + Levels/Characters mode switch
  DebugOverlay.cs                  + characters line, F4–F7 help
  ViewerArgs.cs                    + --character, --anim, --frame, --orbit
  Main.cs                          modes, level characters, character arguments, batch watchdog
scripts/make-reference.sh          + level0 XML/DAE, per-frame animation samples, per-level CHAR/ONCC/TRMA XML
scripts/viewer-smoke.sh            + characters per level, all classes per data set
docs/formats/textures.md, bodies.md, animations.md, characters.md, environment.md   findings and rulings
docs/viewer-checklist.md           + milestone 2 character checklist
README.md                          new commands, viewer modes and keys
```

---

### Task 1: Texture wrap flags and environment-map alpha in the domain texture and level materials

**Files:**
- Modify: `src/OniNextgen.Formats/Domain/Texture.cs`
- Create: `tests/OniNextgen.Formats.Tests/Domain/TextureFlagTests.cs`
- Modify: `game/src/LevelBuilder.cs` (`CreateMaterial`, new `Repeats`)
- Modify: `docs/formats/textures.md` (section "Flags")

**Interfaces:**
- Consumes: `TextureLoader.Load(InstanceRef) → Texture`, `TxmpRecord.EnvironmentMap`, `TextureFlags.DisableUWrap/DisableVWrap` (milestone 1).
- Produces: `Texture(string? Name, int Width, int Height, byte[] Rgba, TextureFlags Flags, bool HasAlpha, bool HasEnvironmentMap = false)` with `bool RepeatU`, `bool RepeatV`, `bool AlphaIsOpacity`; `LevelBuilder.Repeats(OniTexture? source) → bool` (public static, reused by `CharacterBuilder` in Task 11).

- [ ] **Step 1: Create the branch**

```bash
git checkout main && git checkout -b m2-characters
```
Expected: `Switched to a new branch 'm2-characters'`.

- [ ] **Step 2: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Domain/TextureFlagTests.cs`:
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Formats.Textures;

namespace OniNextgen.Formats.Tests.Domain;

public class TextureFlagTests
{
    /// <summary>A 1x1 TXMP; format 0 (BGRA4444) with pixel 0x0F00 is red with alpha 0, format 1 (BGR555) 0x7C00 is opaque red.</summary>
    private static Texture Load(uint flags, uint format = 1, ushort pixel = 0x7C00, int environmentMap = 0)
    {
        var b = new DatFileBuilder();
        b.Add("TXMP", "TXMPt", new PayloadWriter().At(0x88).UInt32(flags).UInt16(1).UInt16(1).UInt32(format)
            .Int32(0).Int32(environmentMap).UInt32(0).UInt32(0).At(0xC0).ToArray());
        var raw = RawFile.FromBytes("t.raw", BitConverter.GetBytes(pixel));
        return TextureLoader.Load(new InstanceRef(InstanceFile.Parse("t.dat", b.Build(), raw), 0));
    }

    [Theory]
    [InlineData(0x1001u, true, true)]
    [InlineData(0x1005u, false, true)]
    [InlineData(0x1009u, true, false)]
    [InlineData(0x100Du, false, false)]
    public void Wrap_flags_reach_the_domain_texture(uint flags, bool repeatU, bool repeatV)
    {
        var texture = Load(flags);
        Assert.Equal((TextureFlags)flags, texture.Flags);
        Assert.Equal(repeatU, texture.RepeatU);
        Assert.Equal(repeatV, texture.RepeatV);
    }

    [Fact]
    public void Alpha_is_transparency_unless_the_texture_has_an_environment_map()
    {
        var plain = Load(0x1001, format: 0, pixel: 0x0F00);
        Assert.True(plain.HasAlpha);
        Assert.False(plain.HasEnvironmentMap);
        Assert.True(plain.AlphaIsOpacity);

        var shiny = Load(0x1211, format: 0, pixel: 0x0F00, environmentMap: Link.Encode(0));
        Assert.True(shiny.HasAlpha);
        Assert.True(shiny.HasEnvironmentMap);
        Assert.False(shiny.AlphaIsOpacity);

        Assert.False(Load(0x1001).AlphaIsOpacity);   // opaque pixels: nothing to cut out
    }
}
```

- [ ] **Step 3: Run them to verify they fail**

Run: `dotnet test --filter TextureFlagTests`
Expected: build FAILS with `CS1061` errors: `Texture` has no `RepeatU`, `RepeatV`, `HasEnvironmentMap`, `AlphaIsOpacity`.

- [ ] **Step 4: Implement**

Replace `src/OniNextgen.Formats/Domain/Texture.cs` with:
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Textures;

namespace OniNextgen.Formats.Domain;

/// <summary>A decoded texture: RGBA8, row 0 = top. <paramref name="HasEnvironmentMap"/>: the TXMP links an environment map.</summary>
public sealed record Texture(string? Name, int Width, int Height, byte[] Rgba, TextureFlags Flags, bool HasAlpha,
    bool HasEnvironmentMap = false)
{
    /// <summary>Repeats along U; false when the TXMP sets DisableUWrap (0x4), meaning clamp to edge.</summary>
    public bool RepeatU => (Flags & TextureFlags.DisableUWrap) == 0;

    /// <summary>Repeats along V; false when the TXMP sets DisableVWrap (0x8), meaning clamp to edge.</summary>
    public bool RepeatV => (Flags & TextureFlags.DisableVWrap) == 0;

    /// <summary>
    /// True when the alpha channel means transparency. A texture with an environment map keeps its reflection mask in
    /// alpha instead (all such textures are character textures, e.g. Konoko's face), so it renders opaque.
    /// </summary>
    public bool AlphaIsOpacity => HasAlpha && !HasEnvironmentMap;
}

public static class TextureLoader
{
    public static Texture Load(InstanceRef instance)
    {
        var txmp = Txmp.Read(instance);
        var file = instance.File.FileName;
        if (txmp.Width == 0 || txmp.Height == 0)
            throw new OniFormatException(file, $"empty texture {txmp.Width}x{txmp.Height}", instance.Index, instance.Tag, 0x8C);
        var raw = instance.File.Raw ?? throw new OniFormatException(file,
            $"texture pixels need {Path.ChangeExtension(file, ".raw")}, which is missing", instance.Index, instance.Tag);

        try
        {
            int size = TextureDecoder.DataSize(txmp.Format, txmp.Width, txmp.Height);
            var pixels = raw.Read(txmp.RawOffset, size);
            var rgba = TextureDecoder.Decode(txmp.Format, pixels, txmp.Width, txmp.Height);
            return new Texture(instance.Descriptor.Name, txmp.Width, txmp.Height, rgba, txmp.Flags,
                TextureDecoder.HasTransparency(rgba), txmp.EnvironmentMap != 0);
        }
        catch (NotSupportedException ex)
        {
            throw new OniFormatException(file, ex.Message, instance.Index, instance.Tag, Txmp.FormatOffset, ex);
        }
        catch (OniFormatException ex)
        {
            throw new OniFormatException(file, $"texture pixels: {ex.Message}", instance.Index, instance.Tag, 0x9C, ex);
        }
    }
}
```

- [ ] **Step 5: Run the tests**

Run: `dotnet test`
Expected: PASS (all tests).

- [ ] **Step 6: Honor the flags in level materials**

In `game/src/LevelBuilder.cs`, method `CreateMaterial`, add `TextureRepeat` as the last initializer of the `StandardMaterial3D`:
```csharp
            CullMode = key.TwoSided ? BaseMaterial3D.CullModeEnum.Disabled : BaseMaterial3D.CullModeEnum.Back,
            TextureRepeat = Repeats(source),
        };
```
In the same method replace `else if (source?.HasAlpha == true)` with:
```csharp
        else if (source?.AlphaIsOpacity == true)
```
Add this method above `private static ImageTexture Checkerboard()`:
```csharp
    /// <summary>
    /// TXMP wrap flags (docs/formats/textures.md). StandardMaterial3D can only repeat or clamp both axes together, so a
    /// texture clamps only when both DisableUWrap and DisableVWrap are set. Single-axis clamping (under 100 textures,
    /// all in level geometry) keeps repeating; exact per-axis wrap needs a custom shader (milestone 7).
    /// </summary>
    public static bool Repeats(OniTexture? source) => source is null || source.RepeatU || source.RepeatV;
```
Run: `dotnet build game/OniNextgen.Game.csproj`
Expected: `0 Error(s)`.

- [ ] **Step 7: Record the rules in the format notes**

In `docs/formats/textures.md`, append to the end of the "## Flags" section (after the line ending `(animation and effects, not needed in milestone 1).`):
```markdown

**Wrap (milestone 2).** A set `DisableUWrap`/`DisableVWrap` bit means clamp to edge along that axis (`Texture.RepeatU`,
`RepeatV`). Godot's `StandardMaterial3D` has one repeat switch for both axes, so the viewer clamps only when both bits
are set (2,745 vanilla / 900 AE textures); the 91 vanilla / 28 AE textures with a single bit keep repeating until
milestone 7 adds custom shaders. No texture linked from a `TRMA` sets either bit.

**Alpha of environment-mapped textures.** When a TXMP links an environment map (0x98), its alpha channel is the
reflection mask, not transparency: Konoko's face (`TXMPIteration001/KS_face`, BGRA4444) has alpha below 128 on 92% of
its pixels and disappears if alpha is treated as opacity. All 167 AE / 668 vanilla `TRMA` texture links with alpha have
an environment map (they also set flag `0x200`), none has alpha without one, and no level texture has an environment
map. Such textures render opaque (`Texture.AlphaIsOpacity` is false); reflections come with milestone 7.
```

- [ ] **Step 8: Commit**

```bash
git add -A
git commit -m "Carry TXMP wrap flags and environment-map alpha into textures and level materials" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 2: Mesh templates and the part mesh builder

Strip decoding, alternating winding, the face-normal flip and the engine conversion (docs/formats/bodies.md, "M3GM", "Arrays used by M3GM", "Triangle strips"; spec §8.4).

**Files:**
- Create: `src/OniNextgen.Formats/Templates/MeshTemplates.cs`, `src/OniNextgen.Formats/Domain/Required.cs`, `src/OniNextgen.Formats/Domain/PartMesh.cs`
- Modify: `src/OniNextgen.Formats/Domain/OniSpace.cs` (two methods at the end)
- Create: `tests/OniNextgen.Formats.Tests/Support/CharacterPayloads.cs`, `tests/OniNextgen.Formats.Tests/Templates/MeshTemplateTests.cs`, `tests/OniNextgen.Formats.Tests/Domain/PartMeshTests.cs`

**Interfaces:**
- Consumes: `InstanceReader`, `Pnta.Read → Vector3[]`, `Txca.Read → Vector2[]`, `LevelFiles.Resolve`, `OniSpace.ToEngine(Vector3)`, `OniSpace.ToEngineUv`, `OniSpace.ReverseWinding/MirrorZ` (milestone 1).
- Produces:
  - `Vcra.Read(InstanceRef) → Vector3[]`, `Idxa.Read(InstanceRef) → uint[]`, `M3gm.Read(InstanceRef) → M3gmRecord(int Points, int VertexNormals, int FaceNormals, int TexCoords, int TriangleStrips, int FaceNormalIndices, int Texture)`; each class has `static readonly Tag Id`.
  - `sealed record PartMesh(Vector3[] Positions, Vector3[] Normals, Vector2[] Uvs, int[] Triangles)` with `int TriangleCount` and `EngineMesh ToEngine()`; `sealed record EngineMesh(Vector3[] Positions, Vector3[] Normals, Vector2[] Uvs, int[] Indices)`.
  - `PartMeshBuilder.StripStart` (`0x80000000`), `PartMeshBuilder.Build(Vector3[] positions, Vector3[] normals, Vector2[] uvs, uint[] strips, Vector3[] faceNormals, uint[] faceNormalIndices, string context) → PartMesh`.
  - `PartMeshLoader.Load(LevelFiles files, InstanceRef geometry) → PartMesh`.
  - `internal static class Required` with `InstanceRef Link(LevelFiles files, InstanceRef from, int link, string what)` (error `"<what> link is missing or unresolved"`).
  - `OniSpace.ToEngineDirection(Vector3) → Vector3`, `OniSpace.ToEngine(Quaternion) → Quaternion`.
  - Test support: `CharacterPayloads.AddPartMesh(DatFileBuilder b, float length) → int` (M3GM index of a rectangle along +X, decoding to triangles `0,1,2, 2,1,3`).

- [ ] **Step 1: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Support/CharacterPayloads.cs` (Task 3 extends it):
```csharp
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Adds synthetic character data to a <see cref="DatFileBuilder"/>. Each method returns the index of the instance it adds last.</summary>
public static class CharacterPayloads
{
    /// <summary>
    /// A flat rectangle along +X from 0 to <paramref name="length"/> (Y from -0.5 to 0.5, Z = 0), facing +Z:
    /// PNTA, VCRA (vertex normals), VCRA (face normals), TXCA, IDXA (one strip 0 1 2 3), IDXA (face normal per
    /// triangle), then the M3GM. Decodes to triangles (0,1,2) and (2,1,3).
    /// </summary>
    public static int AddPartMesh(DatFileBuilder b, float length)
    {
        int points = b.Add("PNTA", null, new PayloadWriter().At(0x3C).Int32(4)
            .Vector3(0, -0.5f, 0).Vector3(length, -0.5f, 0).Vector3(0, 0.5f, 0).Vector3(length, 0.5f, 0).ToArray());
        int vertexNormals = b.Add("VCRA", null, new PayloadWriter().At(0x1C).Int32(4)
            .Vector3(0, 0, 1).Vector3(0, 0, 1).Vector3(0, 0, 1).Vector3(0, 0, 1).ToArray());
        int faceNormals = b.Add("VCRA", null, new PayloadWriter().At(0x1C).Int32(1).Vector3(0, 0, 1).ToArray());
        int texCoords = b.Add("TXCA", null, new PayloadWriter().At(0x1C).Int32(4)
            .Vector2(0, 0).Vector2(1, 0).Vector2(0, 1).Vector2(1, 1).ToArray());
        int strips = b.Add("IDXA", null, new PayloadWriter().At(0x1C).Int32(4)
            .UInt32(0x80000000).UInt32(1).UInt32(2).UInt32(3).ToArray());
        int faceIndices = b.Add("IDXA", null, new PayloadWriter().At(0x1C).Int32(2).UInt32(0).UInt32(0).ToArray());
        return b.Add("M3GM", null, new PayloadWriter().At(0x08).UInt32(0)
            .Int32(Link.Encode(points)).Int32(Link.Encode(vertexNormals)).Int32(Link.Encode(faceNormals))
            .Int32(Link.Encode(texCoords)).Int32(Link.Encode(strips)).Int32(Link.Encode(faceIndices))
            .Int32(0).Int32(0).At(0x40).ToArray());
    }
}
```

`tests/OniNextgen.Formats.Tests/Templates/MeshTemplateTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class MeshTemplateTests
{
    private static InstanceRef Instance(string tag, byte[] payload)
    {
        var b = new DatFileBuilder();
        b.Add(tag, null, payload);
        return new InstanceRef(InstanceFile.Parse("t.dat", b.Build()), 0);
    }

    [Fact]
    public void Vcra_reads_vectors()
    {
        var r = Instance("VCRA", new PayloadWriter().At(0x1C).Int32(2).Vector3(0, 1, 0).Vector3(0.6f, 0, -0.8f).ToArray());
        Assert.Equal(new[] { new Vector3(0, 1, 0), new Vector3(0.6f, 0, -0.8f) }, Vcra.Read(r));
    }

    [Fact]
    public void Idxa_keeps_the_strip_start_bit()
    {
        var r = Instance("IDXA", new PayloadWriter().At(0x1C).Int32(3).UInt32(0x80000005).UInt32(6).UInt32(7).ToArray());
        Assert.Equal(new uint[] { 0x80000005, 6, 7 }, Idxa.Read(r));
    }

    [Fact]
    public void M3gm_reads_its_links()
    {
        var payload = new PayloadWriter().At(0x08).UInt32(0)
            .Int32(Link.Encode(1)).Int32(Link.Encode(2)).Int32(Link.Encode(3)).Int32(Link.Encode(4))
            .Int32(Link.Encode(5)).Int32(Link.Encode(6)).Int32(0).Int32(0).At(0x40).ToArray();
        Assert.Equal(new M3gmRecord(Link.Encode(1), Link.Encode(2), Link.Encode(3), Link.Encode(4), Link.Encode(5),
            Link.Encode(6), 0), M3gm.Read(Instance("M3GM", payload)));
    }
}
```

`tests/OniNextgen.Formats.Tests/Domain/PartMeshTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Domain;

public class PartMeshTests
{
    // A unit square in the XY plane: 0 (0,0) 1 (1,0) 2 (0,1) 3 (1,1). Every triangle below faces +Z.
    private static readonly Vector3[] Square = { new(0, 0, 0), new(1, 0, 0), new(0, 1, 0), new(1, 1, 0) };
    private static readonly Vector3[] SquareNormals = Enumerable.Repeat(Vector3.UnitZ, 4).ToArray();
    private static readonly Vector2[] SquareUvs = { new(0, 0), new(1, 0), new(0, 1), new(1, 1) };
    private const uint S = PartMeshBuilder.StripStart;

    private static PartMesh Build(uint[] strips, Vector3[]? faceNormals = null, uint[]? faceIndices = null,
        Vector3[]? normals = null) =>
        PartMeshBuilder.Build(Square, normals ?? SquareNormals, SquareUvs, strips,
            faceNormals ?? new[] { Vector3.UnitZ }, faceIndices ?? new uint[] { 0, 0 }, "t.dat #9 M3GM");

    [Fact]
    public void One_strip_alternates_its_winding()
    {
        var mesh = Build(new uint[] { S | 0, 1, 2, 3 });
        Assert.Equal(new[] { 0, 1, 2, 2, 1, 3 }, mesh.Triangles);
        Assert.Equal(2, mesh.TriangleCount);
    }

    [Fact]
    public void Bit_31_starts_a_new_strip()
    {
        var mesh = Build(new uint[] { S | 0, 1, 2, S | 1, 3, 2 });
        Assert.Equal(new[] { 0, 1, 2, 1, 3, 2 }, mesh.Triangles);
    }

    [Fact]
    public void A_triangle_whose_face_normal_points_the_other_way_is_flipped()
    {
        var mesh = Build(new uint[] { S | 0, 1, 2, 3 }, new[] { Vector3.UnitZ, -Vector3.UnitZ }, new uint[] { 0, 1 });
        Assert.Equal(new[] { 0, 1, 2, 2, 3, 1 }, mesh.Triangles);
    }

    [Theory]
    [InlineData(new uint[] { 0x80000000, 1, 9 }, "vertex 9 out of range")]
    [InlineData(new uint[] { 0, 1, 2 }, "does not start a strip")]
    [InlineData(new uint[] { 0x80000000, 1, 0x80000002, 3, 1 }, "strip at entry 0 has fewer than 3 vertices")]
    [InlineData(new uint[] { 0x80000000, 1, 2, 0x80000003, 1 }, "strip at entry 3 has fewer than 3 vertices")]
    public void Malformed_strips_are_format_errors_with_context(uint[] strips, string message)
    {
        var ex = Assert.Throws<OniFormatException>(() => Build(strips, faceIndices: new uint[] { 0 }));
        Assert.StartsWith("t.dat #9 M3GM:", ex.Message);
        Assert.Contains(message, ex.Message);
    }

    [Fact]
    public void Face_normal_count_must_match_the_triangles()
    {
        var ex = Assert.Throws<OniFormatException>(() => Build(new uint[] { S | 0, 1, 2, 3 }, faceIndices: new uint[] { 0 }));
        Assert.Contains("2 triangles but 1 face normal indices", ex.Message);
        ex = Assert.Throws<OniFormatException>(() => Build(new uint[] { S | 0, 1, 2 }, faceIndices: new uint[] { 4 }));
        Assert.Contains("face normal 4 out of range", ex.Message);
    }

    [Fact]
    public void Vertex_arrays_must_have_the_same_length()
    {
        var ex = Assert.Throws<OniFormatException>(() => Build(new uint[] { S | 0, 1, 2 }, faceIndices: new uint[] { 0 },
            normals: new[] { Vector3.UnitZ }));
        Assert.Contains("4 points but 1 vertex normals", ex.Message);
    }

    [Fact]
    public void ToEngine_converts_like_level_geometry()
    {
        var mesh = new PartMesh(new[] { new Vector3(10, 20, 30), new Vector3(0, 0, 0), new Vector3(1, 0, 0) },
            new[] { Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ },
            new[] { new Vector2(0.25f, 0.75f), Vector2.Zero, Vector2.One }, new[] { 0, 1, 2 });

        var engine = mesh.ToEngine();

        Assert.Equal(OniSpace.ToEngine(new Vector3(10, 20, 30)), engine.Positions[0]);
        Assert.Equal(OniSpace.ToEngineDirection(Vector3.UnitZ), engine.Normals[0]);
        Assert.Equal(OniSpace.ToEngineUv(new Vector2(0.25f, 0.75f)), engine.Uvs[0]);
        Assert.Equal(OniSpace.ReverseWinding ? new[] { 0, 2, 1 } : new[] { 0, 1, 2 }, engine.Indices);
    }

    [Fact]
    public void Rotations_and_directions_follow_the_mirror_setting()
    {
        var q = Quaternion.CreateFromAxisAngle(Vector3.Normalize(new Vector3(1, 2, 3)), 0.7f);
        var d = new Vector3(0.6f, 0, -0.8f);
        // Mirroring Z would turn a rotation (x, y, z, w) into (-x, -y, z, w); Oni data is not mirrored (OniSpace.MirrorZ).
        Assert.Equal(OniSpace.MirrorZ ? new Quaternion(-q.X, -q.Y, q.Z, q.W) : q, OniSpace.ToEngine(q));
        Assert.Equal(OniSpace.MirrorZ ? new Vector3(0.6f, 0, 0.8f) : d, OniSpace.ToEngineDirection(d));
    }

    [Fact]
    public void Loader_follows_the_M3GM_links()
    {
        var b = new DatFileBuilder();
        int m3gm = CharacterPayloads.AddPartMesh(b, 3);
        var file = InstanceFile.Parse("t.dat", b.Build());

        var mesh = PartMeshLoader.Load(new LevelFiles(file, file), new InstanceRef(file, m3gm));

        Assert.Equal(new Vector3(3, 0.5f, 0), mesh.Positions[3]);
        Assert.Equal(new Vector2(1, 1), mesh.Uvs[3]);
        Assert.Equal(new[] { 0, 1, 2, 2, 1, 3 }, mesh.Triangles);
    }

    [Fact]
    public void Loader_reports_a_missing_array_link()
    {
        var b = new DatFileBuilder();
        b.Add("M3GM", null, new PayloadWriter().At(0x40).ToArray());
        var file = InstanceFile.Parse("t.dat", b.Build());
        var ex = Assert.Throws<OniFormatException>(() => PartMeshLoader.Load(new LevelFiles(file, file), new InstanceRef(file, 0)));
        Assert.Equal("t.dat #0 M3GM: points (PNTA) link is missing or unresolved", ex.Message);
    }
}
```

- [ ] **Step 2: Run them to verify they fail**

Run: `dotnet test --filter "MeshTemplateTests|PartMeshTests"`
Expected: build FAILS with `CS0103`/`CS0246` errors for `Vcra`, `Idxa`, `M3gm`, `PartMeshBuilder`, `PartMesh`, `PartMeshLoader` and `CS0117` for `OniSpace.ToEngineDirection`.

- [ ] **Step 3: Implement the templates**

`src/OniNextgen.Formats/Templates/MeshTemplates.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>Vector array (unit normals): count at 0x1C, Vector3 elements at 0x20.</summary>
public static class Vcra
{
    public static readonly Tag Id = Tag.Parse("VCRA");

    public static Vector3[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount(0x1C, 0x20, 12);
        var result = new Vector3[count];
        for (int i = 0; i < count; i++) result[i] = r.ReadVector3(0x20 + i * 12);
        return result;
    }
}

/// <summary>Index array: count at 0x1C, uint32 elements at 0x20 (triangle strips keep a start flag in bit 31).</summary>
public static class Idxa
{
    public static readonly Tag Id = Tag.Parse("IDXA");

    public static uint[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount(0x1C, 0x20, 4);
        var result = new uint[count];
        for (int i = 0; i < count; i++) result[i] = r.ReadUInt32(0x20 + i * 4);
        return result;
    }
}

/// <summary>Raw links of one M3GM geometry (resolve them through LevelFiles).</summary>
public sealed record M3gmRecord(
    int Points, int VertexNormals, int FaceNormals, int TexCoords, int TriangleStrips, int FaceNormalIndices, int Texture);

/// <summary>Geometry: PNTA, VCRA (vertex normals), VCRA (face normals), TXCA, IDXA (strips), IDXA (face normal per triangle), TXMP.</summary>
public static class M3gm
{
    public static readonly Tag Id = Tag.Parse("M3GM");

    public static M3gmRecord Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        return new M3gmRecord(
            Points: r.ReadInt32(0x0C),
            VertexNormals: r.ReadInt32(0x10),
            FaceNormals: r.ReadInt32(0x14),
            TexCoords: r.ReadInt32(0x18),
            TriangleStrips: r.ReadInt32(0x1C),
            FaceNormalIndices: r.ReadInt32(0x20),
            Texture: r.ReadInt32(0x24));
    }
}
```

- [ ] **Step 4: Implement the engine conversions**

Append to the class in `src/OniNextgen.Formats/Domain/OniSpace.cs`, after `ToEngineUv`:
```csharp

    /// <summary>A direction (normal) in engine space: mirrored like positions, not scaled.</summary>
    public static Vector3 ToEngineDirection(Vector3 d) => new(d.X, d.Y, MirrorZ ? -d.Z : d.Z);

    /// <summary>A rotation in engine space. Mirroring Z maps (x, y, z, w) to (-x, -y, z, w).</summary>
    public static Quaternion ToEngine(Quaternion q) => MirrorZ ? new Quaternion(-q.X, -q.Y, q.Z, q.W) : q;
```

- [ ] **Step 5: Implement the mesh builder and loader**

`src/OniNextgen.Formats/Domain/Required.cs`:
```csharp
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Domain;

internal static class Required
{
    /// <summary>Follows a link that must exist; a null link or an unresolved placeholder is a format error.</summary>
    public static InstanceRef Link(LevelFiles files, InstanceRef from, int link, string what) =>
        files.Resolve(from, link) ?? throw new OniFormatException(from.File.FileName,
            $"{what} link is missing or unresolved", from.Index, from.Tag);
}
```

`src/OniNextgen.Formats/Domain/PartMesh.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// One body part's mesh in the part's own frame: raw Oni units, Oni winding (counter-clockwise front faces).
/// Vertex k is Positions[k], Normals[k] and Uvs[k]; Triangles holds three vertex indices per triangle.
/// </summary>
public sealed record PartMesh(Vector3[] Positions, Vector3[] Normals, Vector2[] Uvs, int[] Triangles)
{
    public int TriangleCount => Triangles.Length / 3;

    /// <summary>The same mesh in engine space (<see cref="OniSpace"/>): scaled, engine winding, engine UVs.</summary>
    public EngineMesh ToEngine()
    {
        var indices = (int[])Triangles.Clone();
        if (OniSpace.ReverseWinding)
            for (int i = 0; i < indices.Length; i += 3)
                (indices[i + 1], indices[i + 2]) = (indices[i + 2], indices[i + 1]);
        return new EngineMesh(
            Positions.Select(OniSpace.ToEngine).ToArray(),
            Normals.Select(OniSpace.ToEngineDirection).ToArray(),
            Uvs.Select(OniSpace.ToEngineUv).ToArray(),
            indices);
    }
}

/// <summary>A mesh ready for the engine: engine-space positions and normals, engine UVs, engine winding.</summary>
public sealed record EngineMesh(Vector3[] Positions, Vector3[] Normals, Vector2[] Uvs, int[] Indices);

/// <summary>Turns M3GM arrays into a triangle list (docs/formats/bodies.md, "Triangle strips").</summary>
public static class PartMeshBuilder
{
    /// <summary>Bit 31 of a strip entry starts a new strip; the low 31 bits are the vertex index.</summary>
    public const uint StripStart = 0x80000000;

    public static PartMesh Build(Vector3[] positions, Vector3[] normals, Vector2[] uvs, uint[] strips,
        Vector3[] faceNormals, uint[] faceNormalIndices, string context)
    {
        if (normals.Length != positions.Length || uvs.Length != positions.Length)
            throw new OniFormatException(context,
                $"{positions.Length} points but {normals.Length} vertex normals and {uvs.Length} texture coordinates");

        var triangles = new List<int>(strips.Length * 3);
        int stripBegin = 0;
        for (int i = 0; i < strips.Length; i++)
        {
            uint entry = strips[i];
            int vertex = (int)(entry & ~StripStart);
            if (vertex >= positions.Length)
                throw new OniFormatException(context, $"strip entry {i}: vertex {vertex} out of range ({positions.Length} vertices)");
            if ((entry & StripStart) != 0)
            {
                if (i > 0 && i - stripBegin < 3)
                    throw new OniFormatException(context, $"strip at entry {stripBegin} has fewer than 3 vertices");
                stripBegin = i;
            }
            else if (i == 0)
            {
                throw new OniFormatException(context, "the first strip entry does not start a strip (bit 31 clear)");
            }

            int k = i - stripBegin;
            if (k < 2) continue;
            int a = (int)(strips[i - 2] & ~StripStart), b = (int)(strips[i - 1] & ~StripStart);
            if (k % 2 == 0) triangles.AddRange(new[] { a, b, vertex });
            else triangles.AddRange(new[] { b, a, vertex });
        }
        if (strips.Length > 0 && strips.Length - stripBegin < 3)
            throw new OniFormatException(context, $"strip at entry {stripBegin} has fewer than 3 vertices");

        int count = triangles.Count / 3;
        if (faceNormalIndices.Length != count)
            throw new OniFormatException(context, $"{count} triangles but {faceNormalIndices.Length} face normal indices");
        for (int t = 0; t < count; t++)
        {
            uint n = faceNormalIndices[t];
            if (n >= faceNormals.Length)
                throw new OniFormatException(context, $"triangle {t}: face normal {n} out of range ({faceNormals.Length})");
            Vector3 p0 = positions[triangles[3 * t]], p1 = positions[triangles[3 * t + 1]], p2 = positions[triangles[3 * t + 2]];
            // Some parts are stored with the opposite winding; the stored face normal says which side is the front.
            if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), faceNormals[n]) < 0)
                (triangles[3 * t + 1], triangles[3 * t + 2]) = (triangles[3 * t + 2], triangles[3 * t + 1]);
        }
        return new PartMesh(positions, normals, uvs, triangles.ToArray());
    }
}

public static class PartMeshLoader
{
    public static PartMesh Load(LevelFiles files, InstanceRef geometry)
    {
        var m = M3gm.Read(geometry);
        string context = $"{geometry.File.FileName} #{geometry.Index} {geometry.Tag}";
        return PartMeshBuilder.Build(
            Pnta.Read(Required.Link(files, geometry, m.Points, "points (PNTA)")),
            Vcra.Read(Required.Link(files, geometry, m.VertexNormals, "vertex normals (VCRA)")),
            Txca.Read(Required.Link(files, geometry, m.TexCoords, "texture coordinates (TXCA)")),
            Idxa.Read(Required.Link(files, geometry, m.TriangleStrips, "triangle strips (IDXA)")),
            Vcra.Read(Required.Link(files, geometry, m.FaceNormals, "face normals (VCRA)")),
            Idxa.Read(Required.Link(files, geometry, m.FaceNormalIndices, "face normal indices (IDXA)")),
            context);
    }
}
```

- [ ] **Step 6: Run the tests**

Run: `dotnet test`
Expected: PASS (all tests).

- [ ] **Step 7: Commit**

```bash
git add -A
git commit -m "Decode character part meshes: M3GM, VCRA, IDXA strips with the face-normal winding fix" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 3: Body templates and the domain `Body`

`TRBS` slot 4 → `TRCM` → `TRGA`/`TRTA`/`TRIA` from the same `TRCM`; parents from the child/sibling links; rest offsets
without rotations (docs/formats/bodies.md; spec §8.3). `TRMA` is parsed here too because it shares the per-part layout.

**Files:**
- Modify: `src/OniNextgen.Formats/Templates/InstanceReader.cs` (`ReadByte`, `ReadArrayCount16`)
- Create: `src/OniNextgen.Formats/Templates/Bones.cs`, `src/OniNextgen.Formats/Templates/BodyTemplates.cs`, `src/OniNextgen.Formats/Domain/Body.cs`
- Modify: `tests/OniNextgen.Formats.Tests/Support/PayloadWriter.cs` (`Int16`, `Byte`)
- Modify (replace): `tests/OniNextgen.Formats.Tests/Support/CharacterPayloads.cs`
- Create: `tests/OniNextgen.Formats.Tests/Templates/BodyTemplateTests.cs`, `tests/OniNextgen.Formats.Tests/Domain/BodyLoaderTests.cs`

**Interfaces:**
- Consumes: `PartMeshLoader.Load`, `PartMesh`, `Required.Link` (Task 2); `InstanceReader`, `LevelFiles` (milestone 1).
- Produces:
  - `InstanceReader.ReadByte(int offset) → byte`, `InstanceReader.ReadArrayCount16(int countOffset, int dataOffset, int elementSize) → int`.
  - `enum Bone { Pelvis, LeftThigh, …, RightFist }` (19, bone order), `[Flags] enum BoneMask : uint` (`1 << bone`, plus `All`), `Bones.Count` (19), `Bones.NodeNames` (OniSplit DAE node names), extension `BoneMask.Contains(int bone)`.
  - `Trbs.Read → int[5]` (`Trbs.DetailLevels`), `Trcm.Read → TrcmRecord(int PartCount, int Geometries, int Translations, int Hierarchy)`, `Trga.Read → int[]`, `Trta.Read → Vector3[]`, `Tria.Read → TriaEntry[]` with `readonly record struct TriaEntry(byte Parent, byte FirstChild, byte Sibling)`, `Trma.Read → int[]`.
  - `sealed record BodyPart(int Index, string Name, int Parent, Vector3 Offset, PartMesh Mesh)`; `sealed class Body(string name, IReadOnlyList<BodyPart> parts)` with `Name`, `Parts`, `TriangleCount`, `Vector3[] RestPositions()`; every parent index is lower than its child's.
  - `BodyLoader.DetailSlot` (4), `BodyLoader.Load(LevelFiles files, InstanceRef bodySet) → Body`, `BodyLoader.ParentsFromLinks(IReadOnlyList<TriaEntry> links, string context) → int[]`.
  - Test support: `PayloadWriter.Int16(short)`, `PayloadWriter.Byte(byte)`; `CharacterPayloads.StandardParents`, `StandardOffsets`, `AddBody(DatFileBuilder b, string name) → int` (TRBS index), `TriaPayload(int[] parents) → byte[]`.

- [ ] **Step 1: Extend the test payload writer**

In `tests/OniNextgen.Formats.Tests/Support/PayloadWriter.cs`, after the `UInt16` method add:
```csharp
    public PayloadWriter Int16(short value) => Append(BitConverter.GetBytes(value));
    public PayloadWriter Byte(byte value) => Append(new[] { value });
```

- [ ] **Step 2: Write the failing tests**

Replace `tests/OniNextgen.Formats.Tests/Support/CharacterPayloads.cs` with:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Adds synthetic character data to a <see cref="DatFileBuilder"/>. Each method returns the index of the instance it adds last.</summary>
public static class CharacterPayloads
{
    /// <summary>
    /// A flat rectangle along +X from 0 to <paramref name="length"/> (Y from -0.5 to 0.5, Z = 0), facing +Z:
    /// PNTA, VCRA (vertex normals), VCRA (face normals), TXCA, IDXA (one strip 0 1 2 3), IDXA (face normal per
    /// triangle), then the M3GM. Decodes to triangles (0,1,2) and (2,1,3).
    /// </summary>
    public static int AddPartMesh(DatFileBuilder b, float length)
    {
        int points = b.Add("PNTA", null, new PayloadWriter().At(0x3C).Int32(4)
            .Vector3(0, -0.5f, 0).Vector3(length, -0.5f, 0).Vector3(0, 0.5f, 0).Vector3(length, 0.5f, 0).ToArray());
        int vertexNormals = b.Add("VCRA", null, new PayloadWriter().At(0x1C).Int32(4)
            .Vector3(0, 0, 1).Vector3(0, 0, 1).Vector3(0, 0, 1).Vector3(0, 0, 1).ToArray());
        int faceNormals = b.Add("VCRA", null, new PayloadWriter().At(0x1C).Int32(1).Vector3(0, 0, 1).ToArray());
        int texCoords = b.Add("TXCA", null, new PayloadWriter().At(0x1C).Int32(4)
            .Vector2(0, 0).Vector2(1, 0).Vector2(0, 1).Vector2(1, 1).ToArray());
        int strips = b.Add("IDXA", null, new PayloadWriter().At(0x1C).Int32(4)
            .UInt32(0x80000000).UInt32(1).UInt32(2).UInt32(3).ToArray());
        int faceIndices = b.Add("IDXA", null, new PayloadWriter().At(0x1C).Int32(2).UInt32(0).UInt32(0).ToArray());
        return b.Add("M3GM", null, new PayloadWriter().At(0x08).UInt32(0)
            .Int32(Link.Encode(points)).Int32(Link.Encode(vertexNormals)).Int32(Link.Encode(faceNormals))
            .Int32(Link.Encode(texCoords)).Int32(Link.Encode(strips)).Int32(Link.Encode(faceIndices))
            .Int32(0).Int32(0).At(0x40).ToArray());
    }

    /// <summary>Parent of each part in the standard 19-part hierarchy (docs/formats/bodies.md); -1 for the pelvis.</summary>
    public static readonly int[] StandardParents = { -1, 0, 1, 2, 0, 4, 5, 0, 7, 8, 9, 9, 11, 12, 13, 9, 15, 16, 17 };

    /// <summary>Rest offsets of the synthetic body: hips at Z ±1, every other part 2 units along its parent's +X.</summary>
    public static readonly Vector3[] StandardOffsets = Enumerable.Range(0, 19).Select(i => i switch
    {
        0 => Vector3.Zero,
        1 => new Vector3(0, 0, 1),
        4 => new Vector3(0, 0, -1),
        _ => new Vector3(2, 0, 0),
    }).ToArray();

    /// <summary>
    /// A TRBS whose slot 4 is a complete body (TRCM → TRGA with 19 meshes of length 1, TRTA <see cref="StandardOffsets"/>,
    /// TRIA built from <see cref="StandardParents"/> as child/sibling links with a junk parent byte). Slots 0–3 point at a
    /// TRCM with null links, so loading any other slot fails.
    /// </summary>
    public static int AddBody(DatFileBuilder b, string name)
    {
        var meshes = Enumerable.Range(0, 19).Select(_ => AddPartMesh(b, 1)).ToArray();
        var trga = new PayloadWriter().At(0x1E).UInt16(19);
        foreach (int m in meshes) trga.Int32(Link.Encode(m));
        int geometries = b.Add("TRGA", null, trga.ToArray());

        var trta = new PayloadWriter().At(0x1E).UInt16(19);
        foreach (var o in StandardOffsets) trta.Vector3(o.X, o.Y, o.Z);
        int translations = b.Add("TRTA", null, trta.ToArray());
        int hierarchy = b.Add("TRIA", null, TriaPayload(StandardParents));

        int decoy = b.Add("TRCM", null, TrcmPayload(0, 0, 0));
        int body = b.Add("TRCM", null, TrcmPayload(geometries, translations, hierarchy));
        return b.Add("TRBS", name, new PayloadWriter().At(0x08)
            .Int32(Link.Encode(decoy)).Int32(Link.Encode(decoy)).Int32(Link.Encode(decoy)).Int32(Link.Encode(decoy))
            .Int32(Link.Encode(body)).At(0x20).ToArray());
    }

    /// <summary>TRIA elements (parent byte, first child, next sibling, unused) derived from a parent table; the parent byte is written as 0xDE.</summary>
    public static byte[] TriaPayload(int[] parents)
    {
        var firstChild = new byte[parents.Length];
        var sibling = new byte[parents.Length];
        for (int c = parents.Length - 1; c >= 1; c--)
        {
            int p = parents[c];
            sibling[c] = firstChild[p];
            firstChild[p] = (byte)c;
        }
        var w = new PayloadWriter().At(0x1E).UInt16((ushort)parents.Length);
        for (int i = 0; i < parents.Length; i++) w.Byte(0xDE).Byte(firstChild[i]).Byte(sibling[i]).Byte(0);
        return w.ToArray();
    }

    private static byte[] TrcmPayload(int geometries, int translations, int hierarchy) =>
        new PayloadWriter().At(0x0C).UInt16(19).At(0x5C)
            .Int32(geometries == 0 ? 0 : Link.Encode(geometries))
            .Int32(translations == 0 ? 0 : Link.Encode(translations))
            .Int32(hierarchy == 0 ? 0 : Link.Encode(hierarchy)).At(0x80).ToArray();
}
```

`tests/OniNextgen.Formats.Tests/Templates/BodyTemplateTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class BodyTemplateTests
{
    private static InstanceRef Instance(string tag, byte[] payload)
    {
        var b = new DatFileBuilder();
        b.Add(tag, null, payload);
        return new InstanceRef(InstanceFile.Parse("t.dat", b.Build()), 0);
    }

    [Fact]
    public void Trbs_reads_five_detail_links_lowest_first()
    {
        var payload = new PayloadWriter().At(0x08).Int32(Link.Encode(1)).Int32(Link.Encode(1)).Int32(Link.Encode(2))
            .Int32(Link.Encode(3)).Int32(Link.Encode(4)).At(0x20).ToArray();
        Assert.Equal(new[] { Link.Encode(1), Link.Encode(1), Link.Encode(2), Link.Encode(3), Link.Encode(4) },
            Trbs.Read(Instance("TRBS", payload)));
    }

    [Fact]
    public void Trcm_reads_count_and_links_after_the_source_name()
    {
        var payload = new PayloadWriter().At(0x0C).UInt16(19).UInt16(0xDEAD).FixedString("Kon002_xhigh.mme", 64)
            .UInt32(0xDEADDEAD).UInt32(0xDEADDEAD).UInt32(0xDEADDEAD)
            .Int32(Link.Encode(5)).Int32(Link.Encode(6)).Int32(Link.Encode(7)).At(0x80).ToArray();
        Assert.Equal(new TrcmRecord(19, Link.Encode(5), Link.Encode(6), Link.Encode(7)), Trcm.Read(Instance("TRCM", payload)));
    }

    [Fact]
    public void Per_part_arrays_have_a_uint16_count_at_0x1E()
    {
        var links = new PayloadWriter().At(0x1E).UInt16(2).Int32(Link.Encode(8)).Int32(0).ToArray();
        Assert.Equal(new[] { Link.Encode(8), 0 }, Trga.Read(Instance("TRGA", links)));
        Assert.Equal(new[] { Link.Encode(8), 0 }, Trma.Read(Instance("TRMA", links)));

        var offsets = new PayloadWriter().At(0x1E).UInt16(2).Vector3(0, 0, 0).Vector3(3.916f, 0, 0).ToArray();
        Assert.Equal(new[] { Vector3.Zero, new Vector3(3.916f, 0, 0) }, Trta.Read(Instance("TRTA", offsets)));

        var tria = new PayloadWriter().At(0x1E).UInt16(2).Byte(0).Byte(1).Byte(0).Byte(0xDE)
            .Byte(0).Byte(0).Byte(0).Byte(0xDE).ToArray();
        Assert.Equal(new[] { new TriaEntry(0, 1, 0), new TriaEntry(0, 0, 0) }, Tria.Read(Instance("TRIA", tria)));
    }

    [Fact]
    public void Per_part_count_beyond_the_instance_is_a_format_error()
    {
        var ex = Assert.Throws<OniFormatException>(() => Trta.Read(Instance("TRTA", new PayloadWriter().At(0x1E).UInt16(19).ToArray())));
        Assert.StartsWith("t.dat #0 TRTA @0x1E:", ex.Message);
    }
}
```

`tests/OniNextgen.Formats.Tests/Domain/BodyLoaderTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Domain;

public class BodyLoaderTests
{
    private static TriaEntry[] Links(int[] parents)
    {
        var payload = CharacterPayloads.TriaPayload(parents);
        var b = new DatFileBuilder();
        b.Add("TRIA", null, payload);
        return Tria.Read(new InstanceRef(InstanceFile.Parse("t.dat", b.Build()), 0));
    }

    [Fact]
    public void Parents_come_from_child_and_sibling_links_not_the_parent_byte()
    {
        var links = Links(CharacterPayloads.StandardParents);
        Assert.All(links, l => Assert.Equal(0xDE, l.Parent));
        Assert.Equal(CharacterPayloads.StandardParents, BodyLoader.ParentsFromLinks(links, "t"));
    }

    [Fact]
    public void Shoulders_hang_off_the_neck()
    {
        var parents = BodyLoader.ParentsFromLinks(Links(CharacterPayloads.StandardParents), "t");
        Assert.Equal((int)Bone.Neck, parents[(int)Bone.LeftShoulder]);
        Assert.Equal((int)Bone.Neck, parents[(int)Bone.RightShoulder]);
    }

    [Fact]
    public void A_part_that_is_never_linked_is_a_format_error()
    {
        var links = Links(CharacterPayloads.StandardParents);
        links[(int)Bone.Mid] = links[(int)Bone.Mid] with { FirstChild = 0 };   // cuts the chain at the abdomen
        var ex = Assert.Throws<OniFormatException>(() => BodyLoader.ParentsFromLinks(links, "t.dat #3 TRIA"));
        Assert.Equal("t.dat #3 TRIA: part 8 is not reachable from the pelvis", ex.Message);
    }

    [Fact]
    public void A_sibling_loop_is_a_format_error()
    {
        var links = Links(CharacterPayloads.StandardParents);
        links[(int)Bone.LeftFoot] = links[(int)Bone.LeftFoot] with { Sibling = (byte)Bone.LeftCalf };
        var ex = Assert.Throws<OniFormatException>(() => BodyLoader.ParentsFromLinks(links, "t"));
        Assert.Contains("linked more than once", ex.Message);
    }

    [Fact]
    public void Loads_the_highest_detail_slot_with_offsets_hierarchy_and_meshes()
    {
        var b = new DatFileBuilder();
        int trbs = CharacterPayloads.AddBody(b, "TRBStest_body");
        var file = InstanceFile.Parse("t.dat", b.Build());

        var body = BodyLoader.Load(new LevelFiles(file, file), new InstanceRef(file, trbs));

        Assert.Equal("TRBStest_body", body.Name);
        Assert.Equal(CharacterPayloads.StandardParents, body.Parts.Select(p => p.Parent));
        Assert.Equal(CharacterPayloads.StandardOffsets, body.Parts.Select(p => p.Offset));
        Assert.Equal("left_biceps", body.Parts[(int)Bone.LeftArm].Name);
        Assert.Equal(38, body.TriangleCount);
        var rest = body.RestPositions();
        Assert.Equal(new Vector3(4, 0, 1), rest[(int)Bone.LeftFoot]);
        Assert.Equal(new Vector3(8, 0, 0), rest[(int)Bone.Head]);
    }

    [Fact]
    public void A_missing_detail_slot_is_a_format_error()
    {
        var b = new DatFileBuilder();
        b.Add("TRBS", "TRBSempty", new PayloadWriter().At(0x20).ToArray());
        var file = InstanceFile.Parse("t.dat", b.Build());
        var ex = Assert.Throws<OniFormatException>(() => BodyLoader.Load(new LevelFiles(file, file), new InstanceRef(file, 0)));
        Assert.Equal("t.dat #0 TRBS: detail level 4 (TRCM) link is missing or unresolved", ex.Message);
    }
}
```

- [ ] **Step 3: Run them to verify they fail**

Run: `dotnet test --filter "BodyTemplateTests|BodyLoaderTests"`
Expected: build FAILS with `CS0246`/`CS0103` errors for `TriaEntry`, `Tria`, `Trbs`, `Trcm`, `Trga`, `Trta`, `Trma`, `Bone`, `BodyLoader`.

- [ ] **Step 4: Extend `InstanceReader`**

In `src/OniNextgen.Formats/Templates/InstanceReader.cs` add after `ReadUInt16`:
```csharp
    public byte ReadByte(int offset) => Slice(offset, 1)[0];
```
and before `public OniFormatException Error(int offset, string message)`:
```csharp
    /// <summary>Like <see cref="ReadArrayCount"/>, for arrays whose count is a uint16 (TRGA, TRTA, TRIA, TRMA, TRSC).</summary>
    public int ReadArrayCount16(int countOffset, int dataOffset, int elementSize)
    {
        int count = ReadUInt16(countOffset);
        if (dataOffset + (long)count * elementSize > _data.Length)
            throw Error(countOffset,
                $"array of {count} x {elementSize} bytes at 0x{dataOffset:X} exceeds instance size {_data.Length}");
        return count;
    }

```

- [ ] **Step 5: Implement the bone names and body templates**

`src/OniNextgen.Formats/Templates/Bones.cs`:
```csharp
namespace OniNextgen.Formats.Templates;

/// <summary>The 19 body parts (bones) in data order; names match OniSplit's TRAMBone enum.</summary>
public enum Bone
{
    Pelvis, LeftThigh, LeftCalf, LeftFoot, RightThigh, RightCalf, RightFoot, Mid, Chest, Neck, Head,
    LeftShoulder, LeftArm, LeftWrist, LeftFist, RightShoulder, RightArm, RightWrist, RightFist,
}

/// <summary>A set of bones, bit = 1 &lt;&lt; bone index; names match OniSplit's TRAMBoneFlags.</summary>
[Flags]
public enum BoneMask : uint
{
    None = 0,
    Pelvis = 1 << 0, LeftThigh = 1 << 1, LeftCalf = 1 << 2, LeftFoot = 1 << 3, RightThigh = 1 << 4,
    RightCalf = 1 << 5, RightFoot = 1 << 6, Mid = 1 << 7, Chest = 1 << 8, Neck = 1 << 9, Head = 1 << 10,
    LeftShoulder = 1 << 11, LeftArm = 1 << 12, LeftWrist = 1 << 13, LeftFist = 1 << 14, RightShoulder = 1 << 15,
    RightArm = 1 << 16, RightWrist = 1 << 17, RightFist = 1 << 18,
    All = (1 << 19) - 1,
}

public static class Bones
{
    public const int Count = 19;

    /// <summary>Part names as OniSplit's Collada export writes them (node ids), in bone order.</summary>
    public static readonly IReadOnlyList<string> NodeNames = new[]
    {
        "pelvis", "left_thigh", "left_calf", "left_foot", "right_thigh", "right_calf", "right_foot", "mid", "chest",
        "neck", "head", "left_shoulder", "left_biceps", "left_wrist", "left_handfist", "right_shoulder",
        "right_biceps", "right_wrist", "right_handfist",
    };

    public static bool Contains(this BoneMask mask, int bone) => ((uint)mask & (1u << bone)) != 0;
}
```

`src/OniNextgen.Formats/Templates/BodyTemplates.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>Body set: five raw TRCM links at 0x08, lowest detail first (0 xlow … 4 xhigh).</summary>
public static class Trbs
{
    public static readonly Tag Id = Tag.Parse("TRBS");
    public const int DetailLevels = 5;

    public static int[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        var result = new int[DetailLevels];
        for (int i = 0; i < DetailLevels; i++) result[i] = r.ReadInt32(0x08 + i * 4);
        return result;
    }
}

/// <summary>One body at one detail level. Link fields hold raw links.</summary>
public sealed record TrcmRecord(int PartCount, int Geometries, int Translations, int Hierarchy);

public static class Trcm
{
    public static readonly Tag Id = Tag.Parse("TRCM");

    public static TrcmRecord Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        return new TrcmRecord(r.ReadUInt16(0x0C), r.ReadInt32(0x5C), r.ReadInt32(0x60), r.ReadInt32(0x64));
    }
}

/// <summary>Per-part geometry: uint16 count at 0x1E, raw M3GM links at 0x20.</summary>
public static class Trga
{
    public static readonly Tag Id = Tag.Parse("TRGA");

    public static int[] Read(InstanceRef instance) => PerPart.ReadLinks(instance, Id);
}

/// <summary>Per-part rest offsets from the parent: uint16 count at 0x1E, Vector3 elements at 0x20.</summary>
public static class Trta
{
    public static readonly Tag Id = Tag.Parse("TRTA");

    public static Vector3[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount16(0x1E, 0x20, 12);
        var result = new Vector3[count];
        for (int i = 0; i < count; i++) result[i] = r.ReadVector3(0x20 + i * 12);
        return result;
    }
}

/// <summary>One TRIA element. Index 0 in <see cref="FirstChild"/> and <see cref="Sibling"/> means none.</summary>
public readonly record struct TriaEntry(byte Parent, byte FirstChild, byte Sibling);

/// <summary>Per-part hierarchy: uint16 count at 0x1E, 4-byte elements (parent, first child, next sibling, unused) at 0x20.</summary>
public static class Tria
{
    public static readonly Tag Id = Tag.Parse("TRIA");

    public static TriaEntry[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount16(0x1E, 0x20, 4);
        var result = new TriaEntry[count];
        for (int i = 0; i < count; i++)
            result[i] = new TriaEntry(r.ReadByte(0x20 + i * 4), r.ReadByte(0x21 + i * 4), r.ReadByte(0x22 + i * 4));
        return result;
    }
}

/// <summary>Per-part textures: uint16 count at 0x1E, raw TXMP links at 0x20 (index = body part).</summary>
public static class Trma
{
    public static readonly Tag Id = Tag.Parse("TRMA");

    public static int[] Read(InstanceRef instance) => PerPart.ReadLinks(instance, Id);
}

internal static class PerPart
{
    public static int[] ReadLinks(InstanceRef instance, Tag tag)
    {
        var r = new InstanceReader(instance, tag);
        int count = r.ReadArrayCount16(0x1E, 0x20, 4);
        var result = new int[count];
        for (int i = 0; i < count; i++) result[i] = r.ReadInt32(0x20 + i * 4);
        return result;
    }
}
```

- [ ] **Step 6: Implement the domain body**

`src/OniNextgen.Formats/Domain/Body.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <param name="Parent">Index of the parent part; -1 for the pelvis.</param>
/// <param name="Offset">Rest offset from the parent, in the parent's frame (Oni units). The rest pose has no rotations.</param>
public sealed record BodyPart(int Index, string Name, int Parent, Vector3 Offset, PartMesh Mesh);

/// <summary>A character body: 19 rigid parts in bone order (docs/formats/bodies.md). Every parent comes before its children.</summary>
public sealed class Body
{
    public Body(string name, IReadOnlyList<BodyPart> parts)
    {
        if (parts.Count != Bones.Count)
            throw new ArgumentException($"a body has {Bones.Count} parts, got {parts.Count}", nameof(parts));
        for (int i = 0; i < parts.Count; i++)
            if (parts[i].Index != i || (i == 0 ? parts[i].Parent != -1 : parts[i].Parent < 0 || parts[i].Parent >= i))
                throw new ArgumentException($"part {i} must have index {i} and a parent before it (pelvis: -1)", nameof(parts));
        Name = name;
        Parts = parts;
    }

    /// <summary>The TRBS instance name, e.g. TRBSkonoko_body_high.</summary>
    public string Name { get; }
    public IReadOnlyList<BodyPart> Parts { get; }

    public int TriangleCount => Parts.Sum(p => p.Mesh.TriangleCount);

    /// <summary>Where each part's origin sits in the rest pose (pelvis at the origin): the sum of offsets along the chain.</summary>
    public Vector3[] RestPositions()
    {
        var result = new Vector3[Parts.Count];
        for (int i = 0; i < Parts.Count; i++)
            result[i] = (Parts[i].Parent < 0 ? Vector3.Zero : result[Parts[i].Parent]) + Parts[i].Offset;
        return result;
    }
}

public static class BodyLoader
{
    /// <summary>The TRBS slot with the highest detail (docs/formats/bodies.md, spec §8.3).</summary>
    public const int DetailSlot = 4;

    /// <summary>Loads the highest-detail body of a TRBS. TRGA, TRTA and TRIA all come from the same TRCM.</summary>
    public static Body Load(LevelFiles files, InstanceRef bodySet)
    {
        var slots = Trbs.Read(bodySet);
        var trcmRef = Required.Link(files, bodySet, slots[DetailSlot], $"detail level {DetailSlot} (TRCM)");
        var trcm = Trcm.Read(trcmRef);
        if (trcm.PartCount != Bones.Count)
            throw new OniFormatException(trcmRef.File.FileName, $"{trcm.PartCount} parts, expected {Bones.Count}",
                trcmRef.Index, trcmRef.Tag, 0x0C);

        var trgaRef = Required.Link(files, trcmRef, trcm.Geometries, "geometries (TRGA)");
        var geometries = Trga.Read(trgaRef);
        var offsets = Trta.Read(Required.Link(files, trcmRef, trcm.Translations, "translations (TRTA)"));
        var hierarchy = Tria.Read(Required.Link(files, trcmRef, trcm.Hierarchy, "hierarchy (TRIA)"));
        string context = $"{trcmRef.File.FileName} #{trcmRef.Index} {trcmRef.Tag}";
        if (geometries.Length != Bones.Count || offsets.Length != Bones.Count || hierarchy.Length != Bones.Count)
            throw new OniFormatException(context,
                $"per-part arrays have {geometries.Length}/{offsets.Length}/{hierarchy.Length} entries, expected {Bones.Count}");

        var parents = ParentsFromLinks(hierarchy, context);
        var parts = new BodyPart[Bones.Count];
        for (int i = 0; i < Bones.Count; i++)
        {
            var mesh = PartMeshLoader.Load(files, Required.Link(files, trgaRef, geometries[i], $"part {i} geometry (M3GM)"));
            parts[i] = new BodyPart(i, Bones.NodeNames[i], parents[i], offsets[i], mesh);
        }
        return new Body(bodySet.Descriptor.Name ?? context, parts);
    }

    /// <summary>
    /// Parents from the first-child/next-sibling links (the parent byte is not trusted, see docs/formats/bodies.md).
    /// The pelvis (0) gets -1. Every other part must be reached exactly once, and after its parent.
    /// </summary>
    public static int[] ParentsFromLinks(IReadOnlyList<TriaEntry> links, string context)
    {
        var parents = Enumerable.Repeat(-2, links.Count).ToArray();
        parents[0] = -1;
        var pending = new Queue<int>();
        pending.Enqueue(0);
        while (pending.Count > 0)
        {
            int p = pending.Dequeue();
            for (int c = links[p].FirstChild; c != 0; c = links[c].Sibling)
            {
                if (c >= links.Count)
                    throw new OniFormatException(context, $"part {p}: link to part {c} out of range ({links.Count} parts)");
                if (parents[c] != -2)
                    throw new OniFormatException(context, $"part {c} is linked more than once");
                if (c < p)
                    throw new OniFormatException(context, $"part {c} comes before its parent {p}");
                parents[c] = p;
                pending.Enqueue(c);
            }
        }
        int orphan = Array.IndexOf(parents, -2);
        if (orphan >= 0)
            throw new OniFormatException(context, $"part {orphan} is not reachable from the pelvis");
        return parents;
    }
}
```

- [ ] **Step 7: Run the tests**

Run: `dotnet test`
Expected: PASS (all tests).

- [ ] **Step 8: Commit**

```bash
git add -A
git commit -m "Assemble character bodies: TRBS slot 4, TRCM arrays, hierarchy from child/sibling links" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 4: `TRAM` fully decoded, and the domain `Animation`

Header, rotation tracks in both key sizes, heights, velocities, the position track and every gameplay part as plain
records (docs/formats/animations.md, "TRAM header", "Rotations", "Root motion and heights", "Position track",
"Gameplay parts"). The domain converts keys to quaternions: Euler `q = qx·qy·qz`, stored quaternions conjugated (spec §8.5).

**Files:**
- Create: `src/OniNextgen.Formats/Templates/AnimationEnums.cs`, `src/OniNextgen.Formats/Templates/Tram.cs`, `src/OniNextgen.Formats/Domain/Animation.cs`
- Create: `tests/OniNextgen.Formats.Tests/Support/RawBlob.cs`, `tests/OniNextgen.Formats.Tests/Support/TramWriter.cs`
- Create: `tests/OniNextgen.Formats.Tests/Templates/TramTests.cs`, `tests/OniNextgen.Formats.Tests/Domain/AnimationLoaderTests.cs`

**Interfaces:**
- Consumes: `InstanceReader` (incl. `ReadByte`), `Bone`, `BoneMask`, `Bones.Count` (Task 3); `RawFile.Read`, `RawFile.FromBytes` (milestone 1).
- Produces:
  - Enums (names = OniSplit's): `AnimationType : ushort` (233 values, e.g. `Stand = 6`, `Run = 3`, `Idle = 93`), `AnimationState : ushort` (70, e.g. `Standing = 7`), `[Flags] AnimationFlags : uint` (`Overlay = 0x2000`, `RealWorld = 0x20000`, …), `[Flags] AnimationVarient : ushort` (`None = 0`, `Combat = 0x200`, …), `AnimationDirection : ushort`, `[Flags] AttackFlags : uint`, `[Flags] FootstepType : ushort`.
  - `Tram.Id`, `Tram.FrameRate` (60), `Tram.EulerKeySize` (6), `Tram.QuaternionKeySize` (16); `Tram.ReadHeader(InstanceRef) → TramHeader` (.dat only; validates frame rate 60, key size 6/16, 19 bones, ≥ 2 frames); `Tram.Read(InstanceRef) → TramRecord` (needs the `.raw`).
  - `TramHeader` (all .dat fields, see code; `bool IsOverlay`), `TramParts` (offsets and counts), `TramExtentInfo`, `TramKey(int Frame, float X, float Y, float Z, float W)` (Euler: degrees, W = 0; quaternion: stored floats), `TramPosition`, `TramAttack`, `TramSelfDamage`, `TramMotionBlur`, `TramShortcut`, `TramThrow`, `TramFootstep`, `TramParticle`, `TramSound`, `TramExtent`, `TramRecord(TramHeader Header, float[]? Heights, Vector2[] Velocities, TramPosition[] Positions, TramKey[][] Tracks, TramAttack[] Attacks, TramSelfDamage[] SelfDamage, TramMotionBlur[] MotionBlur, TramShortcut[] Shortcuts, TramThrow? Throw, TramFootstep[] Footsteps, TramParticle[] Particles, TramSound[] Sounds, TramExtent[] Extents)`.
  - `sealed record BoneTrack(int[] Frames, Quaternion[] Rotations)`; `sealed record AnimationGameplay(...)`; `sealed class Animation` with `Name`, `Header`, `FrameCount`, `FrameRate`, `Tracks` (19), `float[]? Heights`, `Vector2[] Velocities` (x, z), `Vector2[] RootTravel` (FrameCount + 1 running sums), `Gameplay`, `IsOverlay`, `BoneMask AnimatedBones`.
  - `AnimationLoader.Load(InstanceRef tram) → Animation`, `AnimationLoader.FromRecord(string name, TramRecord record) → Animation`, `AnimationLoader.FromEuler(float xDegrees, float yDegrees, float zDegrees) → Quaternion`, `AnimationLoader.FromStoredQuaternion(float x, float y, float z, float w) → Quaternion`.
  - Test support: `RawBlob` (`uint Add(byte[])`, `ToArray()`, `ToRawFile(string fileName = "t.raw")`; data starts at offset 16 because 0 means "absent"); `TramWriter(int frames = 3)` with init-setters `Type`, `FromState`, `ToState`, `Varient`, `Flags`, `UsedBones`, `ReplacedBones`, `Heights`, `Velocities`, fluent `EulerKeys(Bone, params (int Frame, short X, short Y, short Z)[])`, `QuaternionKeys(Bone, params (int Frame, float X, float Y, float Z, float W)[])`, `Part(int field, byte[] data)`, `U16/U32/F32/Byte/Text(int offset, …)` and `byte[] Build(RawBlob raw)`.

- [ ] **Step 1: Write the test support**

`tests/OniNextgen.Formats.Tests/Support/RawBlob.cs`:
```csharp
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>An in-memory .raw file. Offset 0 means "absent" in TRAM headers, so data starts at 16.</summary>
public sealed class RawBlob
{
    private readonly MemoryStream _bytes = new();

    public RawBlob() => _bytes.Write(new byte[16]);

    public long Length => _bytes.Length;

    /// <summary>Appends bytes and returns their absolute offset.</summary>
    public uint Add(byte[] bytes)
    {
        uint at = (uint)_bytes.Length;
        _bytes.Write(bytes);
        return at;
    }

    public byte[] ToArray() => _bytes.ToArray();

    public RawFile ToRawFile(string fileName = "t.raw") => RawFile.FromBytes(fileName, ToArray());
}
```

`tests/OniNextgen.Formats.Tests/Support/TramWriter.cs`:
```csharp
using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// Builds a synthetic TRAM: <see cref="Build"/> writes the variable parts into a <see cref="RawBlob"/> and returns the
/// .dat payload (without the 8-byte instance header) for <see cref="DatFileBuilder.Add"/>. Defaults: a 3-frame Stand
/// animation (Standing → Standing, no variant) at 60 fps with Euler keys, identity rotations, height 9 and no motion.
/// </summary>
public sealed class TramWriter
{
    private readonly byte[] _header = new byte[0x1A0 - 8];
    private readonly List<(int Field, byte[] Data)> _parts = new();
    private readonly (int Frame, short X, short Y, short Z)[]?[] _euler = new (int, short, short, short)[]?[19];
    private readonly (int Frame, float X, float Y, float Z, float W)[]?[] _quaternion = new (int, float, float, float, float)[]?[19];

    public TramWriter(int frames = 3)
    {
        Frames = frames;
        U16(0x15E, 60);
        U16(0x16A, 19);
        U16(0x16C, (ushort)frames);
        U16(0x16E, (ushort)frames);
        Type = AnimationType.Stand;
        FromState = AnimationState.Standing;
        ToState = AnimationState.Standing;
        Heights = Enumerable.Repeat(9f, frames).ToArray();
        Velocities = new Vector2[frames];
    }

    public int Frames { get; }
    public AnimationType Type { set => U16(0x162, (ushort)value); }
    public AnimationState FromState { set => U16(0x166, (ushort)value); }
    public AnimationState ToState { set => U16(0x168, (ushort)value); }
    public AnimationVarient Varient { set => U16(0x170, (ushort)value); }
    public AnimationFlags Flags { set => U32(0x3C, (uint)value); }
    public BoneMask UsedBones { set => U32(0x48, (uint)value); }
    public BoneMask ReplacedBones { set => U32(0x4C, (uint)value); }

    /// <summary>Null writes a 0 heights offset (RealWorld animations).</summary>
    public float[]? Heights { get; set; }
    public Vector2[] Velocities { get; set; }

    /// <summary>Euler keys of one bone as raw int16 angles (65535 = 360°). Frames must start at 0 and end at Frames − 1.</summary>
    public TramWriter EulerKeys(Bone bone, params (int Frame, short X, short Y, short Z)[] keys)
    {
        _euler[(int)bone] = keys;
        return this;
    }

    /// <summary>Quaternion keys of one bone as stored (x, y, z, w). Any quaternion key switches the TRAM to key size 16.</summary>
    public TramWriter QuaternionKeys(Bone bone, params (int Frame, float X, float Y, float Z, float W)[] keys)
    {
        _quaternion[(int)bone] = keys;
        return this;
    }

    /// <summary>Puts <paramref name="data"/> in the .raw and stores its offset in the header field at <paramref name="field"/>.</summary>
    public TramWriter Part(int field, byte[] data)
    {
        _parts.Add((field, data));
        return this;
    }

    public TramWriter U16(int offset, ushort value)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(_header.AsSpan(offset - 8), value);
        return this;
    }

    public TramWriter U32(int offset, uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(_header.AsSpan(offset - 8), value);
        return this;
    }

    public TramWriter F32(int offset, float value)
    {
        BinaryPrimitives.WriteSingleLittleEndian(_header.AsSpan(offset - 8), value);
        return this;
    }

    public TramWriter Byte(int offset, byte value)
    {
        _header[offset - 8] = value;
        return this;
    }

    public TramWriter Text(int offset, string text)
    {
        Encoding.Latin1.GetBytes(text).CopyTo(_header, offset - 8);
        return this;
    }

    public byte[] Build(RawBlob raw)
    {
        bool quaternions = _quaternion.Any(k => k is not null);
        U16(0x160, (ushort)(quaternions ? 16 : 6));
        if (Heights is not null) U32(0x0C, raw.Add(Floats(Heights)));
        U32(0x10, raw.Add(Floats(Velocities.SelectMany(v => new[] { v.X, v.Y }).ToArray())));
        U32(0x30, raw.Add(new byte[8 * Frames]));
        U32(0x34, raw.Add(Rotations(quaternions)));
        foreach (var (field, data) in _parts) U32(field, raw.Add(data));
        return (byte[])_header.Clone();
    }

    private byte[] Rotations(bool quaternions)
    {
        var tracks = new List<byte[]>();
        for (int bone = 0; bone < 19; bone++)
        {
            var w = new PayloadWriter();
            if (quaternions)
            {
                var keys = _quaternion[bone] ?? new[] { (0, 0f, 0f, 0f, 1f), (Frames - 1, 0f, 0f, 0f, 1f) };
                for (int k = 0; k < keys.Length; k++)
                {
                    if (k > 0) w.Byte((byte)(keys[k].Frame - keys[k - 1].Frame));
                    w.Single(keys[k].X).Single(keys[k].Y).Single(keys[k].Z).Single(keys[k].W);
                }
            }
            else
            {
                var keys = _euler[bone] ?? new[] { (0, (short)0, (short)0, (short)0), (Frames - 1, (short)0, (short)0, (short)0) };
                for (int k = 0; k < keys.Length; k++)
                {
                    if (k > 0) w.Byte((byte)(keys[k].Frame - keys[k - 1].Frame));
                    w.Int16(keys[k].X).Int16(keys[k].Y).Int16(keys[k].Z);
                }
            }
            tracks.Add(w.ToArray());
        }

        var table = new PayloadWriter();
        int at = 19 * 2;
        foreach (var t in tracks)
        {
            table.UInt16((ushort)at);
            at += t.Length;
        }
        return table.ToArray().Concat(tracks.SelectMany(t => t)).ToArray();
    }

    private static byte[] Floats(float[] values) => values.SelectMany(BitConverter.GetBytes).ToArray();
}
```

- [ ] **Step 2: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Templates/TramTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class TramTests
{
    private static InstanceRef Instance(TramWriter tram, bool withRaw = true)
    {
        var raw = new RawBlob();
        var b = new DatFileBuilder();
        b.Add("TRAM", "TRAMtest", tram.Build(raw));
        return new InstanceRef(InstanceFile.Parse("t.dat", b.Build(), withRaw ? raw.ToRawFile() : null), 0);
    }

    [Fact]
    public void Header_fields_come_from_their_documented_offsets()
    {
        var tram = new TramWriter(frames: 40)
        {
            Type = AnimationType.PunchHeavy, FromState = AnimationState.None, ToState = AnimationState.Standing,
            Varient = AnimationVarient.Combat, Flags = AnimationFlags.Attack | AnimationFlags.Atomic,
            UsedBones = BoneMask.Chest, ReplacedBones = BoneMask.Head | BoneMask.RightFist,
        };
        tram.U32(0x40, (uint)Link.Encode(3)).F32(0x50, MathF.PI).U16(0x54, 1).U16(0x56, 0xFFFF)
            .F32(0x58, 25.9f).F32(0x5C, 9.2f).F32(0x60, 24.6f).F32(0x64, 25.9f).F32(0xF0, 9.1f)
            .U16(0xF4, 5).Byte(0xF6, 1).Byte(0xF7, 2).F32(0xF8, 0.5f).F32(0x110, -0.25f)
            .Text(0x140, "konflash1").U16(0x150, 3).U16(0x152, 18).U16(0x164, (ushort)AnimationType.Punch)
            .U16(0x174, 1).U16(0x176, 0xFFFF).U16(0x178, 6).U16(0x17A, 0xFFFF).U16(0x17C, 12).U16(0x17E, 9)
            .Byte(0x180, 1).Byte(0x181, 28);

        var h = Tram.ReadHeader(Instance(tram));

        Assert.Equal(AnimationType.PunchHeavy, h.Type);
        Assert.Equal(AnimationType.Punch, h.AimingType);
        Assert.Equal(AnimationState.None, h.FromState);
        Assert.Equal(AnimationState.Standing, h.ToState);
        Assert.Equal(AnimationVarient.Combat, h.Varient);
        Assert.Equal(AnimationFlags.Attack | AnimationFlags.Atomic, h.Flags);
        Assert.False(h.IsOverlay);
        Assert.Equal(BoneMask.Chest, h.UsedBones);
        Assert.Equal(BoneMask.Head | BoneMask.RightFist, h.ReplacedBones);
        Assert.Equal(new[] { Link.Encode(3), 0 }, h.DirectAnimations);
        Assert.Equal(MathF.PI, h.FinalRotation);
        Assert.Equal(AnimationDirection.Forward, h.Direction);
        Assert.Equal(0xFFFF, h.Vocalization);
        Assert.Equal((25.9f, 9.2f, 24.6f), (h.AttackMaxReach, h.AttackMinY, h.AttackMaxY));
        Assert.Equal(36, h.AttackRing.Length);
        Assert.Equal(25.9f, h.AttackRing[0]);
        Assert.Equal(9.1f, h.AttackRing[35]);
        Assert.Equal(new TramExtentInfo(5, 1, 2, 0.5f, 0, 0, 0, 0, 0, -0.25f), h.FirstExtent);
        Assert.Equal("konflash1", h.ImpactParticle);
        Assert.Equal((3, 18), (h.HardPause, h.SoftPause));
        Assert.Equal((60, 6, 19, 40, 40), (h.FrameRate, h.KeySize, h.BoneCount, h.FrameCount, h.Duration));
        Assert.Equal((1, 0xFFFF, 6, 0xFFFF, 12, 9), (h.AtomicStart, h.AtomicEnd, h.EndInterpolation, h.MaxInterpolation,
            h.ActionFrame, h.FirstLevel));
        Assert.Equal((1, 28), (h.InvulnerableStart, h.InvulnerableEnd));
    }

    [Fact]
    public void Euler_keys_are_degrees_at_the_frames_their_intervals_reach()
    {
        var tram = new TramWriter(frames: 4).EulerKeys(Bone.Pelvis,
            (0, 16384, 0, -32768), (2, 0, -16384, 0), (3, 182, 0, 0));

        var r = Tram.Read(Instance(tram));

        var pelvis = r.Tracks[0];
        Assert.Equal(new[] { 0, 2, 3 }, pelvis.Select(k => k.Frame));
        Assert.Equal(16384 * 360f / 65535f, pelvis[0].X);
        Assert.Equal(-32768 * 360f / 65535f, pelvis[0].Z);
        Assert.Equal(-16384 * 360f / 65535f, pelvis[1].Y);
        Assert.Equal(182 * 360f / 65535f, pelvis[2].X, 5);
        Assert.Equal(19, r.Tracks.Length);
        Assert.Equal(new[] { 0, 3 }, r.Tracks[18].Select(k => k.Frame));
    }

    [Fact]
    public void Quaternion_keys_are_kept_as_stored()
    {
        var tram = new TramWriter(frames: 2) { Flags = AnimationFlags.Overlay }
            .QuaternionKeys(Bone.Chest, (0, 0.1f, 0.2f, 0.3f, 0.927362f), (1, 0, 0, 0, 1));

        var r = Tram.Read(Instance(tram));

        Assert.Equal(16, r.Header.KeySize);
        Assert.True(r.Header.IsOverlay);
        Assert.Equal(new TramKey(0, 0.1f, 0.2f, 0.3f, 0.927362f), r.Tracks[(int)Bone.Chest][0]);
        Assert.Equal(new TramKey(1, 0, 0, 0, 1), r.Tracks[0][1]);
    }

    [Fact]
    public void Heights_velocities_and_positions_have_one_entry_per_frame()
    {
        var tram = new TramWriter(frames: 3)
        {
            Heights = new[] { 9.3f, 9.4f, 9.5f },
            Velocities = new[] { new Vector2(0.5f, 1), new Vector2(0, 2), new Vector2(-1, 0) },
        };

        var r = Tram.Read(Instance(tram));

        Assert.Equal(new[] { 9.3f, 9.4f, 9.5f }, r.Heights);
        Assert.Equal(new[] { new Vector2(0.5f, 1), new Vector2(0, 2), new Vector2(-1, 0) }, r.Velocities);
        Assert.Equal(3, r.Positions.Length);
    }

    [Fact]
    public void RealWorld_animations_have_no_heights()
    {
        Assert.Null(Tram.Read(Instance(new TramWriter { Heights = null })).Heights);
    }

    [Fact]
    public void Gameplay_parts_decode_as_plain_records()
    {
        var tram = new TramWriter(frames: 20)
            .Byte(0x182, 1).Part(0x14, new PayloadWriter().UInt32((uint)(BoneMask.LeftFist | BoneMask.RightFist))
                .Single(8).UInt32(0x8).UInt16(20).UInt16(5).UInt16(15).UInt16((ushort)AnimationType.KnockdownBody)
                .UInt16(10).UInt16(11).UInt16(12).UInt16(13).UInt16(14).UInt16(0).ToArray())
            .Byte(0x183, 1).Part(0x18, new PayloadWriter().UInt16(20).UInt16(19).ToArray())
            .Byte(0x184, 1).Part(0x1C, new PayloadWriter().UInt32((uint)BoneMask.Chest).UInt16(5).UInt16(18)
                .Byte(6).Byte(128).Byte(2).Byte(0xDE).ToArray())
            .Byte(0x185, 1).Part(0x20, new PayloadWriter().UInt16((ushort)AnimationState.CrouchStart).UInt16(6).UInt32(1).ToArray())
            .Part(0x24, new PayloadWriter().Vector3(-0.67f, 1.4f, 9.76f).Single(MathF.PI).Single(12)
                .UInt16((ushort)AnimationType.Thrown1).UInt16(0).ToArray())
            .Byte(0x186, 1).Part(0x28, new PayloadWriter().UInt16(17).UInt16(3).ToArray())
            .Byte(0x187, 1).Part(0x2C, new PayloadWriter().UInt16(0).UInt16(19).UInt16((ushort)Bone.LeftWrist).UInt16(0)
                .FixedString("contrail", 16).ToArray())
            .U32(0x154, 1).Part(0x38, new PayloadWriter().FixedString("bdy_hvy", 32).UInt16(4).ToArray())
            .U32(0x138, 1).Part(0x13C, new PayloadWriter().UInt16(5).UInt16(16384).UInt16(751).UInt16(0)
                .Int16(929).Int16(-1174).ToArray());

        var r = Tram.Read(Instance(tram));

        Assert.Equal(new TramAttack(BoneMask.LeftFist | BoneMask.RightFist, 8, AttackFlags.HalfDamage, 20, 5, 15,
            AnimationType.KnockdownBody, 10, 11, 12, 13, 14), Assert.Single(r.Attacks));
        Assert.Equal(new TramSelfDamage(20, 19), Assert.Single(r.SelfDamage));
        Assert.Equal(new TramMotionBlur(BoneMask.Chest, 5, 18, 6, 128, 2), Assert.Single(r.MotionBlur));
        Assert.Equal(new TramShortcut(AnimationState.CrouchStart, 6, true), Assert.Single(r.Shortcuts));
        Assert.Equal(new TramThrow(new Vector3(-0.67f, 1.4f, 9.76f), MathF.PI, 12, AnimationType.Thrown1), r.Throw);
        Assert.Equal(new TramFootstep(17, FootstepType.Left | FootstepType.Right), Assert.Single(r.Footsteps));
        Assert.Equal(new TramParticle(0, 19, Bone.LeftWrist, "contrail"), Assert.Single(r.Particles));
        Assert.Equal(new TramSound("bdy_hvy", 4), Assert.Single(r.Sounds));
        var extent = Assert.Single(r.Extents);
        Assert.Equal(5, extent.Frame);
        Assert.Equal(16384 * 360f / 65535f, extent.Angle);
        Assert.Equal((7.51f, 9.29f, -11.74f), (extent.Length, extent.MinY, extent.MaxY));
    }

    [Fact]
    public void Absent_parts_are_empty()
    {
        var r = Tram.Read(Instance(new TramWriter()));
        Assert.Empty(r.Attacks);
        Assert.Empty(r.Sounds);
        Assert.Null(r.Throw);
    }

    [Theory]
    [InlineData(0x15E, 30, "@0x15E: frame rate 30, expected 60")]
    [InlineData(0x16A, 18, "@0x16A: 18 bones, expected 19")]
    [InlineData(0x16C, 1, "@0x16C: 1 frames, expected at least 2")]
    public void Impossible_header_values_are_format_errors(int offset, int value, string message)
    {
        var tram = new TramWriter().U16(offset, (ushort)value);
        var ex = Assert.Throws<OniFormatException>(() => Tram.ReadHeader(Instance(tram)));
        Assert.Equal($"t.dat #0 TRAM {message}", ex.Message);
    }

    [Fact]
    public void A_track_whose_intervals_overshoot_the_last_frame_is_a_format_error()
    {
        var tram = new TramWriter(frames: 4).EulerKeys(Bone.Neck, (0, 0, 0, 0), (5, 0, 0, 0));
        var ex = Assert.Throws<OniFormatException>(() => Tram.Read(Instance(tram)));
        Assert.StartsWith("t.dat #0 TRAM @0x34: rotations at .raw 0x", ex.Message);
        Assert.EndsWith("bone 9 keys run past frame 3", ex.Message);
    }

    [Fact]
    public void A_zero_key_interval_is_a_format_error()
    {
        var tram = new TramWriter(frames: 4).EulerKeys(Bone.Head, (0, 0, 0, 0), (0, 0, 0, 0), (3, 0, 0, 0));
        var ex = Assert.Throws<OniFormatException>(() => Tram.Read(Instance(tram)));
        Assert.Contains("bone 10 has a zero key interval at frame 0", ex.Message);
    }

    [Fact]
    public void A_count_without_data_is_a_format_error()
    {
        var ex = Assert.Throws<OniFormatException>(() => Tram.Read(Instance(new TramWriter().Byte(0x186, 2))));
        Assert.Equal("t.dat #0 TRAM @0x28: footsteps: 2 elements but no .raw offset", ex.Message);
    }

    [Fact]
    public void A_part_beyond_the_raw_file_is_a_format_error_naming_the_part()
    {
        var ex = Assert.Throws<OniFormatException>(() => Tram.Read(Instance(new TramWriter().U32(0x154, 9)
            .Part(0x38, new byte[34]))));
        Assert.StartsWith("t.dat #0 TRAM @0x38: sounds at .raw 0x", ex.Message);
    }

    [Fact]
    public void Decoding_needs_the_raw_file()
    {
        var ex = Assert.Throws<OniFormatException>(() => Tram.Read(Instance(new TramWriter(), withRaw: false)));
        Assert.Equal("t.dat #0 TRAM: animation data needs t.raw, which is missing", ex.Message);
    }
}
```

`tests/OniNextgen.Formats.Tests/Domain/AnimationLoaderTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Domain;

public class AnimationLoaderTests
{
    private static Animation Load(TramWriter tram)
    {
        var raw = new RawBlob();
        var b = new DatFileBuilder();
        b.Add("TRAM", "TRAMtest", tram.Build(raw));
        return AnimationLoader.Load(new InstanceRef(InstanceFile.Parse("t.dat", b.Build(), raw.ToRawFile()), 0));
    }

    private static void Near(Quaternion expected, Quaternion actual, float tolerance = 1e-6f)
    {
        if (Quaternion.Dot(expected, actual) < 0) actual = -actual;
        Assert.True(Vector4.Distance(new Vector4(expected.X, expected.Y, expected.Z, expected.W),
            new Vector4(actual.X, actual.Y, actual.Z, actual.W)) <= tolerance, $"expected {expected}, got {actual}");
    }

    [Fact]
    public void Euler_angles_compose_x_then_y_then_z_with_z_applied_first()
    {
        var q = AnimationLoader.FromEuler(90, 90, 0);
        // Rotating +Z by 90° about Y gives +X, then 90° about X keeps +X.
        Assert.True(Vector3.Distance(Vector3.UnitX, Vector3.Transform(Vector3.UnitZ, q)) < 1e-6f);
        var z = AnimationLoader.FromEuler(0, 0, 90);
        Assert.True(Vector3.Distance(Vector3.UnitY, Vector3.Transform(Vector3.UnitX, z)) < 1e-6f);
        Near(AnimationLoader.FromEuler(30, 0, 0) * AnimationLoader.FromEuler(0, 40, 0) * AnimationLoader.FromEuler(0, 0, 50),
            AnimationLoader.FromEuler(30, 40, 50));
    }

    [Fact]
    public void Stored_quaternions_are_conjugated()
    {
        Assert.Equal(new Quaternion(-0.1f, -0.2f, -0.3f, 0.9f), AnimationLoader.FromStoredQuaternion(0.1f, 0.2f, 0.3f, 0.9f));
    }

    [Fact]
    public void Tracks_become_quaternions_at_their_key_frames()
    {
        var animation = Load(new TramWriter(frames: 4).EulerKeys(Bone.LeftThigh, (0, 0, 0, 16384), (3, 0, 0, 0)));

        Assert.Equal("TRAMtest", animation.Name);
        Assert.Equal(4, animation.FrameCount);
        Assert.Equal(60, animation.FrameRate);
        var thigh = animation.Tracks[(int)Bone.LeftThigh];
        Assert.Equal(new[] { 0, 3 }, thigh.Frames);
        Near(AnimationLoader.FromEuler(0, 0, 16384 * 360f / 65535f), thigh.Rotations[0]);
        Near(Quaternion.Identity, thigh.Rotations[1]);
        Assert.Equal(BoneMask.All, animation.AnimatedBones);
    }

    [Fact]
    public void Root_travel_is_the_running_sum_of_velocities()
    {
        var animation = Load(new TramWriter(frames: 3)
        {
            Velocities = new[] { new Vector2(1, 2), new Vector2(0, 2), new Vector2(-1, 1) },
        });
        Assert.Equal(new[] { Vector2.Zero, new Vector2(1, 2), new Vector2(1, 4), new Vector2(0, 5) }, animation.RootTravel);
    }

    [Fact]
    public void An_overlay_animates_only_its_masked_bones()
    {
        var animation = Load(new TramWriter(frames: 2)
        {
            Flags = AnimationFlags.Overlay, UsedBones = BoneMask.Chest, ReplacedBones = BoneMask.Head,
        }.QuaternionKeys(Bone.Head, (0, 0.6f, 0, 0, 0.8f), (1, 0, 0, 0, 1)));

        Assert.True(animation.IsOverlay);
        Assert.Equal(BoneMask.Chest | BoneMask.Head, animation.AnimatedBones);
        Assert.Equal(new Quaternion(-0.6f, 0, 0, 0.8f), animation.Tracks[(int)Bone.Head].Rotations[0]);
    }
}
```

- [ ] **Step 3: Run them to verify they fail**

Run: `dotnet test --filter "TramTests|AnimationLoaderTests"`
Expected: build FAILS with `CS0246` errors for `AnimationType`, `AnimationState`, `AnimationFlags`, `Tram`, `TramKey`, `AnimationLoader`, … (the support files also need the enums).

- [ ] **Step 4: Implement the enums**

`src/OniNextgen.Formats/Templates/AnimationEnums.cs` (type and state names are OniSplit's, from `mono OniSplit.exe -help enums`; `Shoulder` = 0x400 is in the format notes but not in OniSplit's list):
```csharp
namespace OniNextgen.Formats.Templates;

// Names match OniSplit's enums (`OniSplit.exe -help enums`), so XML exports compare by name.

/// <summary>TRAM animation type (also used for attack hit types and throw targets).</summary>
public enum AnimationType : ushort
{
    None = 0, Anything = 1, Walk = 2, Run = 3, Slide = 4, Jump = 5, Stand = 6, StandingTurnLeft = 7,
    StandingTurnRight = 8, RunBackwards = 9, RunSidestepLeft = 10, RunSidestepRight = 11, Kick = 12,
    WalkSidestepLeft = 13, WalkSidestepRight = 14, WalkBackwards = 15, Stance = 16, Crouch = 17, JumpForward = 18,
    JumpBackward = 19, JumpLeft = 20, JumpRight = 21, Punch = 22, Block = 23, Land = 24, Fly = 25, KickForward = 26,
    KickLeft = 27, KickRight = 28, KickBack = 29, KickLow = 30, PunchForward = 31, PunchLeft = 32, PunchRight = 33,
    PunchBack = 34, PunchLow = 35, Kick2 = 36, Kick3 = 37, Punch2 = 38, Punch3 = 39, LandForward = 40,
    LandRight = 41, LandLeft = 42, LandBack = 43, PPK = 44, PKK = 45, PKP = 46, KPK = 47, KPP = 48, KKP = 49,
    PK = 50, KP = 51, PunchHeavy = 52, KickHeavy = 53, PunchForwardHeavy = 54, KickForwardHeavy = 55,
    AimingOverlay = 56, HitOverlay = 57, CrouchRun = 58, CrouchWalk = 59, CrouchRunBackwards = 60,
    CrouchWalkBackwards = 61, CrouchRunSidestepLeft = 62, CrouchRunSidestepRight = 63, CrouchWalkSidestepLeft = 64,
    CrouchWalkSidestepRight = 65, RunKick = 66, RunPunch = 67, RunBackPunch = 68, RunBackKick = 69,
    SidestepLeftKick = 70, SidestepLeftPunch = 71, SidestepRightKick = 72, SidestepRightPunch = 73, Prone = 74,
    Flip = 75, HitHead = 76, HitBody = 77, HitFoot = 78, KnockdownHead = 79, KnockdownBody = 80, KnockdownFoot = 81,
    HitCrouch = 82, KnockdownCrouch = 83, HitFallen = 84, HitHeadBehind = 85, HitBodyBehind = 86,
    HitFootBehind = 87, KnockdownHeadBehind = 88, KnockdownBodyBehind = 89, KnockdownFootBehind = 90,
    HitCrouchBehind = 91, KnockdownCrouchBehind = 92, Idle = 93, Taunt = 94, Throw = 95, Thrown1 = 96, Thrown2 = 97,
    Thrown3 = 98, Thrown4 = 99, Thrown5 = 100, Thrown6 = 101, Special1 = 102, Special2 = 103, Special3 = 104,
    Special4 = 105, ThrowForwardPunch = 106, ThrowForwardKick = 107, ThrowBackwardPunch = 108,
    ThrowBackwardKick = 109, RunThrowForwardPunch = 110, RunThrowBackwardPunch = 111, RunThrowForwardKick = 112,
    RunThrowBackwardKick = 113, Thrown7 = 114, Thrown8 = 115, Thrown9 = 116, Thrown10 = 117, Thrown11 = 118,
    Thrown12 = 119, StartleLeft = 120, StartleRight = 121, Sit = 122, StandSpecial = 123, Act = 124, Kick3Fw = 125,
    HitFootOuch = 126, HitJewels = 127, Thrown13 = 128, Thrown14 = 129, Thrown15 = 130, Thrown16 = 131,
    Thrown17 = 132, PPKK = 133, PPKKK = 134, PPKKKK = 135, LandHard = 136, LandHardForward = 137,
    LandHardRight = 138, LandHardLeft = 139, LandHardBack = 140, LandDead = 141, CrouchTurnLeft = 142,
    CrouchTurnRight = 143, CrouchForward = 144, CrouchBack = 145, CrouchLeft = 146, CrouchRight = 147,
    GetupKickBack = 148, AutopistolRecoil = 149, PhaseRifleRecoil = 150, PhaseStreamRecoil = 151,
    SuperballRecoil = 152, VandegrafRecoil = 153, ScramCannonRecoil = 154, MercuryBowRecoil = 155,
    ScreamerRecoil = 156, PickupObject = 157, PickupPistol = 158, PickupRifle = 159, Holster = 160,
    DrawPistol = 161, DrawRifle = 162, Punch4 = 163, ReloadPistol = 164, ReloadPhaseRifle = 165,
    ReloadPhaseStream = 166, ReloadSuperball = 167, ReloadVandegraf = 168, ReloadScramCannon = 169,
    ReloadMercuryBow = 170, ReloadScreamer = 171, PfPf = 172, PfPfPf = 173, PlPl = 174, PlPlPl = 175, PrPr = 176,
    PrPrPr = 177, PbPb = 178, PbPbPb = 179, PdPd = 180, PdPdPd = 181, KfKf = 182, KfKfKf = 183, KlKl = 184,
    KlKlKl = 185, KrKr = 186, KrKrKr = 187, KbKb = 188, KbKbKb = 189, KdKd = 190, KdKdKd = 191, StartleLt = 192,
    StartleRt = 193, StartleBk = 194, StartleFw = 195, Console = 196, ConsoleWalk = 197, Stagger = 198, Watch = 199,
    ActNo = 200, ActYes = 201, ActTalk = 202, ActShrug = 203, ActShout = 204, ActGive = 205, RunStop = 206,
    WalkStop = 207, RunStart = 208, WalkStart = 209, RunBackwardsStart = 210, WalkBackwardsStart = 211, Stun = 212,
    StaggerBehind = 213, Blownup = 214, BlownupBehind = 215, OneStepStop = 216, RunSidestepLeftStart = 217,
    RunSidestepRightStart = 218, Powerup = 219, FallingFlail = 220, ConsolePunch = 221, TeleportIn = 222,
    TeleportOut = 223, NinjaFireball = 224, NinjaInvisible = 225, PunchRifle = 226, PickupObjectMid = 227,
    PickupPistolMid = 228, PickupRifleMid = 229, Hail = 230, MuroThunderbolt = 231, HitOverlayAI = 232,
}

/// <summary>TRAM character state (from state, to state, shortcut state).</summary>
public enum AnimationState : ushort
{
    None = 0, Anything = 1, RunningLeftDown = 2, RunningRightDown = 3, Sliding = 4, WalkingLeftDown = 5,
    WalkingRightDown = 6, Standing = 7, RunStart = 8, RunAccel = 9, RunSidestepLeft = 10, RunSidestepRight = 11,
    RunSlide = 12, RunJump = 13, RunJumpLand = 14, RunBackStart = 15, RunningBackRightDown = 16,
    RunningBackLeftDown = 17, FallenBack = 18, Crouch = 19, RunningUpstairRightDown = 20,
    RunningUpstairLeftDown = 21, SidestepLeftLeftDown = 22, SidestepLeftRightDown = 23, SidestepRightLeftDown = 24,
    SidestepRightRightDown = 25, SidestepRightJump = 26, SidestepLeftJump = 27, JumpForward = 28, JumpUp = 29,
    RunBackSlide = 30, LieBack = 31, SsLtStart = 32, SsRtStart = 33, WalkingSidestepLeft = 34, CrouchWalk = 35,
    WalkingSidestepRight = 36, Flying = 37, Falling = 38, FlyingForward = 39, FallingForward = 40, FlyingBack = 41,
    FallingBack = 42, FlyingLeft = 43, FallingLeft = 44, FlyingRight = 45, FallingRight = 46, CrouchStart = 47,
    WalkingBackLeftDown = 48, WalkingBackRightDown = 49, FallenFront = 50, SidestepLeftStart = 51,
    SidestepRightStart = 52, Sit = 53, PunchLow = 54, StandSpecial = 55, Acting = 56, CrouchRunLeft = 57,
    CrouchRunRight = 58, CrouchRunBackLeft = 59, CrouchRunBackRight = 60, Blocking1 = 61, Blocking2 = 62,
    Blocking3 = 63, CrouchBlocking1 = 64, Gliding = 65, WatchIdle = 66, Stunned = 67, Powerup = 68,
    Thunderbolt = 69,
}

[Flags]
public enum AnimationFlags : uint
{
    None = 0,
    RuntimeLoaded = 0x1, Invulnerable = 0x2, BlockHigh = 0x4, BlockLow = 0x8, Attack = 0x10, DropWeapon = 0x20,
    InAir = 0x40, Atomic = 0x80, NoTurn = 0x100, AttackForward = 0x200, AttackLeft = 0x400, AttackRight = 0x800,
    AttackBackward = 0x1000, Overlay = 0x2000, DontInterpolateVelocity = 0x4000, ThrowSource = 0x8000,
    ThrowTarget = 0x10000, RealWorld = 0x20000, DoAim = 0x40000, DontAim = 0x80000, CanPickup = 0x100000,
    Aim360 = 0x200000, DisableShield = 0x400000, NoAIPickup = 0x800000,
}

/// <summary>Animation variant (OniSplit spells it "Varient"); None = the plain variant.</summary>
[Flags]
public enum AnimationVarient : ushort
{
    None = 0,
    Sprint = 0x100, Combat = 0x200, Shoulder = 0x400, RightPistol = 0x800, LeftPistol = 0x1000, RightRifle = 0x2000,
    LeftRifle = 0x4000, Panic = 0x8000,
}

public enum AnimationDirection : ushort
{
    None = 0, Forward = 1, Backward = 2, Left = 3, Right = 4,
}

[Flags]
public enum AttackFlags : uint
{
    None = 0, Unblockable = 0x1, High = 0x2, Low = 0x4, HalfDamage = 0x8,
}

[Flags]
public enum FootstepType : ushort
{
    None = 0, Left = 0x1, Right = 0x2,
}
```

- [ ] **Step 5: Implement the TRAM parser**

`src/OniNextgen.Formats/Templates/Tram.cs`:
```csharp
using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>First/farthest attack extent summary in the TRAM header (32 bytes at 0xF4 and 0x114).</summary>
public sealed record TramExtentInfo(ushort Frame, byte AttackIndex, byte FrameOffset,
    float PelvisX, float PelvisZ, float PelvisY, float Length, float MinY, float MaxY, float Angle);

/// <summary>Absolute .raw offsets (0 = absent) and element counts of the variable-length TRAM parts.</summary>
public sealed record TramParts(
    uint Heights, uint Velocities, uint Attacks, uint SelfDamage, uint MotionBlur, uint Shortcuts, uint Throw,
    uint Footsteps, uint Particles, uint Positions, uint Rotations, uint Sounds, uint Extents,
    int AttackCount, int SelfDamageCount, int MotionBlurCount, int ShortcutCount, int FootstepCount,
    int ParticleCount, int SoundCount, int ExtentCount);

/// <summary>Everything in the TRAM's .dat part (docs/formats/animations.md, "TRAM header"). Link fields hold raw links.</summary>
public sealed record TramHeader(
    AnimationFlags Flags, int[] DirectAnimations, BoneMask UsedBones, BoneMask ReplacedBones,
    float FinalRotation, AnimationDirection Direction, ushort Vocalization,
    float AttackMaxReach, float AttackMinY, float AttackMaxY, float[] AttackRing,
    TramExtentInfo FirstExtent, TramExtentInfo FarthestExtent, string ImpactParticle,
    ushort HardPause, ushort SoftPause, ushort FrameRate, ushort KeySize,
    AnimationType Type, AnimationType AimingType, AnimationState FromState, AnimationState ToState,
    ushort BoneCount, ushort FrameCount, ushort Duration, AnimationVarient Varient,
    ushort AtomicStart, ushort AtomicEnd, ushort EndInterpolation, ushort MaxInterpolation, ushort ActionFrame,
    ushort FirstLevel, byte InvulnerableStart, byte InvulnerableEnd, TramParts Parts)
{
    public bool IsOverlay => (Flags & AnimationFlags.Overlay) != 0;
}

/// <summary>
/// One rotation key as stored. Key size 6: X, Y, Z are Euler angles in degrees (int16 × 360 / 65535), W = 0.
/// Key size 16: the four stored quaternion floats x, y, z, w (conjugated relative to the Euler convention).
/// </summary>
public readonly record struct TramKey(int Frame, float X, float Y, float Z, float W);

/// <summary>Precomputed per-frame position (÷100 applied): root x/z, toe-to-head height, floor-to-toe offset.</summary>
public readonly record struct TramPosition(float X, float Z, float Height, float YOffset);

public sealed record TramAttack(BoneMask Bones, float Knockback, AttackFlags Flags, ushort Damage, ushort Start,
    ushort End, AnimationType HitType, ushort HitLength, ushort StunLength, ushort StaggerLength, ushort Precedence,
    ushort ExtentIndex);

public readonly record struct TramSelfDamage(ushort Damage, ushort Frame);

public readonly record struct TramMotionBlur(BoneMask Bones, ushort Start, ushort End, byte Lifetime, byte Alpha, byte Interval);

public readonly record struct TramShortcut(AnimationState FromState, ushort Length, bool ReplaceAtomic);

/// <summary>Throw pairing: target offset and turn (character frame, radians), maximum distance, target animation type.</summary>
public sealed record TramThrow(Vector3 Position, float Angle, float Distance, AnimationType TargetType);

public readonly record struct TramFootstep(ushort Frame, FootstepType Type);

public sealed record TramParticle(ushort Start, ushort End, Bone Bone, string Name);

public sealed record TramSound(string Name, ushort Frame);

/// <summary>Attack extent of one frame: angle in degrees, length/min Y/max Y in units (÷100 applied).</summary>
public readonly record struct TramExtent(ushort Frame, float Angle, float Length, float MinY, float MaxY);

/// <summary>A fully decoded TRAM. <see cref="Heights"/> is null for RealWorld animations. Tracks has one key list per bone.</summary>
public sealed record TramRecord(
    TramHeader Header, float[]? Heights, Vector2[] Velocities, TramPosition[] Positions, TramKey[][] Tracks,
    TramAttack[] Attacks, TramSelfDamage[] SelfDamage, TramMotionBlur[] MotionBlur, TramShortcut[] Shortcuts,
    TramThrow? Throw, TramFootstep[] Footsteps, TramParticle[] Particles, TramSound[] Sounds, TramExtent[] Extents);

/// <summary>Animation (docs/formats/animations.md). The header is in the .dat; every other part is in the .raw.</summary>
public static class Tram
{
    public static readonly Tag Id = Tag.Parse("TRAM");
    public const int FrameRate = 60;
    public const int EulerKeySize = 6;
    public const int QuaternionKeySize = 16;
    private const int RotationsHeaderSize = Bones.Count * 2;
    private const float AngleScale = 360f / 65535f;

    public static TramHeader ReadHeader(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        var ring = new float[36];
        for (int i = 0; i < ring.Length; i++) ring[i] = r.ReadSingle(0x64 + i * 4);
        var parts = new TramParts(
            Heights: r.ReadUInt32(0x0C), Velocities: r.ReadUInt32(0x10), Attacks: r.ReadUInt32(0x14),
            SelfDamage: r.ReadUInt32(0x18), MotionBlur: r.ReadUInt32(0x1C), Shortcuts: r.ReadUInt32(0x20),
            Throw: r.ReadUInt32(0x24), Footsteps: r.ReadUInt32(0x28), Particles: r.ReadUInt32(0x2C),
            Positions: r.ReadUInt32(0x30), Rotations: r.ReadUInt32(0x34), Sounds: r.ReadUInt32(0x38),
            Extents: r.ReadUInt32(0x13C),
            AttackCount: r.ReadByte(0x182), SelfDamageCount: r.ReadByte(0x183), MotionBlurCount: r.ReadByte(0x184),
            ShortcutCount: r.ReadByte(0x185), FootstepCount: r.ReadByte(0x186), ParticleCount: r.ReadByte(0x187),
            SoundCount: (int)Math.Min(r.ReadUInt32(0x154), int.MaxValue), ExtentCount: (int)Math.Min(r.ReadUInt32(0x138), int.MaxValue));

        var header = new TramHeader(
            Flags: (AnimationFlags)r.ReadUInt32(0x3C),
            DirectAnimations: new[] { r.ReadInt32(0x40), r.ReadInt32(0x44) },
            UsedBones: (BoneMask)r.ReadUInt32(0x48), ReplacedBones: (BoneMask)r.ReadUInt32(0x4C),
            FinalRotation: r.ReadSingle(0x50), Direction: (AnimationDirection)r.ReadUInt16(0x54),
            Vocalization: r.ReadUInt16(0x56),
            AttackMaxReach: r.ReadSingle(0x58), AttackMinY: r.ReadSingle(0x5C), AttackMaxY: r.ReadSingle(0x60),
            AttackRing: ring, FirstExtent: ReadExtentInfo(r, 0xF4), FarthestExtent: ReadExtentInfo(r, 0x114),
            ImpactParticle: r.ReadFixedString(0x140, 16),
            HardPause: r.ReadUInt16(0x150), SoftPause: r.ReadUInt16(0x152),
            FrameRate: r.ReadUInt16(0x15E), KeySize: r.ReadUInt16(0x160),
            Type: (AnimationType)r.ReadUInt16(0x162), AimingType: (AnimationType)r.ReadUInt16(0x164),
            FromState: (AnimationState)r.ReadUInt16(0x166), ToState: (AnimationState)r.ReadUInt16(0x168),
            BoneCount: r.ReadUInt16(0x16A), FrameCount: r.ReadUInt16(0x16C), Duration: r.ReadUInt16(0x16E),
            Varient: (AnimationVarient)r.ReadUInt16(0x170),
            AtomicStart: r.ReadUInt16(0x174), AtomicEnd: r.ReadUInt16(0x176),
            EndInterpolation: r.ReadUInt16(0x178), MaxInterpolation: r.ReadUInt16(0x17A),
            ActionFrame: r.ReadUInt16(0x17C), FirstLevel: r.ReadUInt16(0x17E),
            InvulnerableStart: r.ReadByte(0x180), InvulnerableEnd: r.ReadByte(0x181),
            Parts: parts);

        if (header.FrameRate != FrameRate) throw r.Error(0x15E, $"frame rate {header.FrameRate}, expected {FrameRate}");
        if (header.KeySize is not (EulerKeySize or QuaternionKeySize)) throw r.Error(0x160, $"unknown key size {header.KeySize}");
        if (header.BoneCount != Bones.Count) throw r.Error(0x16A, $"{header.BoneCount} bones, expected {Bones.Count}");
        if (header.FrameCount < 2) throw r.Error(0x16C, $"{header.FrameCount} frames, expected at least 2");
        return header;
    }

    public static TramRecord Read(InstanceRef instance)
    {
        var h = ReadHeader(instance);
        var p = h.Parts;
        var raw = instance.File.Raw ?? throw new OniFormatException(instance.File.FileName,
            $"animation data needs {Path.ChangeExtension(instance.File.FileName, ".raw")}, which is missing",
            instance.Index, instance.Tag);
        var parts = new PartReader(instance, raw);
        int frames = h.FrameCount;

        float[]? heights = p.Heights == 0 ? null : parts.Read(p.Heights, 0x0C, "heights", frames, 4, s => Float(s, 0));
        var velocities = parts.Read(Required(parts, p.Velocities, 0x10, "velocities"), 0x10, "velocities", frames, 8,
            s => new Vector2(Float(s, 0), Float(s, 4)));
        var positions = parts.Read(Required(parts, p.Positions, 0x30, "positions"), 0x30, "positions", frames, 8,
            s => new TramPosition(I16(s, 0) / 100f, I16(s, 2) / 100f, U16(s, 4) / 100f, I16(s, 6) / 100f));
        var tracks = ReadRotations(parts, Required(parts, p.Rotations, 0x34, "rotations"), h.KeySize, frames);

        var attacks = parts.Read(p.Attacks, 0x14, "attacks", p.AttackCount, 32, s => new TramAttack(
            (BoneMask)U32(s, 0), Float(s, 4), (AttackFlags)U32(s, 8), U16(s, 12), U16(s, 14), U16(s, 16),
            (AnimationType)U16(s, 18), U16(s, 20), U16(s, 22), U16(s, 24), U16(s, 26), U16(s, 28)));
        var selfDamage = parts.Read(p.SelfDamage, 0x18, "self-damage", p.SelfDamageCount, 4,
            s => new TramSelfDamage(U16(s, 0), U16(s, 2)));
        var blur = parts.Read(p.MotionBlur, 0x1C, "motion blur", p.MotionBlurCount, 12,
            s => new TramMotionBlur((BoneMask)U32(s, 0), U16(s, 4), U16(s, 6), s[8], s[9], s[10]));
        var shortcuts = parts.Read(p.Shortcuts, 0x20, "shortcuts", p.ShortcutCount, 8,
            s => new TramShortcut((AnimationState)U16(s, 0), U16(s, 2), U32(s, 4) != 0));
        var throwInfo = p.Throw == 0 ? null : parts.Read(p.Throw, 0x24, "throw", 1, 24, s => new TramThrow(
            new Vector3(Float(s, 0), Float(s, 4), Float(s, 8)), Float(s, 12), Float(s, 16), (AnimationType)U16(s, 20)))[0];
        var footsteps = parts.Read(p.Footsteps, 0x28, "footsteps", p.FootstepCount, 4,
            s => new TramFootstep(U16(s, 0), (FootstepType)U16(s, 2)));
        var particles = parts.Read(p.Particles, 0x2C, "particles", p.ParticleCount, 24,
            s => new TramParticle(U16(s, 0), U16(s, 2), (Bone)U16(s, 4), Text(s.Slice(8, 16))));
        var sounds = parts.Read(p.Sounds, 0x38, "sounds", p.SoundCount, 34, s => new TramSound(Text(s[..32]), U16(s, 32)));
        var extents = parts.Read(p.Extents, 0x13C, "extents", p.ExtentCount, 12, s => new TramExtent(
            U16(s, 0), U16(s, 2) * AngleScale, U16(s, 4) / 100f, I16(s, 8) / 100f, I16(s, 10) / 100f));

        return new TramRecord(h, heights, velocities, positions, tracks, attacks, selfDamage, blur, shortcuts,
            throwInfo, footsteps, particles, sounds, extents);
    }

    /// <summary>
    /// The rotation part: uint16 track offsets (relative to the part) for the 19 bones, then per bone
    /// key, interval, key, …, key with intervals summing to frames − 1.
    /// </summary>
    private static TramKey[][] ReadRotations(PartReader parts, uint offset, int keySize, int frames)
    {
        long longest = RotationsHeaderSize + (long)Bones.Count * frames * (keySize + 1);
        var data = parts.ReadUpTo(offset, longest, 0x34, "rotations");
        if (data.Length < RotationsHeaderSize)
            throw parts.Error(0x34, $"rotations at .raw 0x{offset:X}: {data.Length} bytes, too short for the track table");

        var tracks = new TramKey[Bones.Count][];
        for (int bone = 0; bone < Bones.Count; bone++)
        {
            int at = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(bone * 2));
            var keys = new List<TramKey>();
            int frame = 0;
            while (true)
            {
                if (at + keySize > data.Length)
                    throw parts.Error(0x34, $"rotations at .raw 0x{offset:X}: bone {bone} track runs past the data");
                var k = data.AsSpan(at, keySize);
                keys.Add(keySize == EulerKeySize
                    ? new TramKey(frame, I16(k, 0) * AngleScale, I16(k, 2) * AngleScale, I16(k, 4) * AngleScale, 0)
                    : new TramKey(frame, Float(k, 0), Float(k, 4), Float(k, 8), Float(k, 12)));
                at += keySize;
                if (frame >= frames - 1) break;
                if (at >= data.Length)
                    throw parts.Error(0x34, $"rotations at .raw 0x{offset:X}: bone {bone} track runs past the data");
                int interval = data[at++];
                if (interval == 0)
                    throw parts.Error(0x34, $"rotations at .raw 0x{offset:X}: bone {bone} has a zero key interval at frame {frame}");
                frame += interval;
                if (frame > frames - 1)
                    throw parts.Error(0x34, $"rotations at .raw 0x{offset:X}: bone {bone} keys run past frame {frames - 1}");
            }
            tracks[bone] = keys.ToArray();
        }
        return tracks;
    }

    private static TramExtentInfo ReadExtentInfo(InstanceReader r, int at) => new(
        r.ReadUInt16(at), r.ReadByte(at + 2), r.ReadByte(at + 3), r.ReadSingle(at + 4), r.ReadSingle(at + 8),
        r.ReadSingle(at + 12), r.ReadSingle(at + 16), r.ReadSingle(at + 20), r.ReadSingle(at + 24), r.ReadSingle(at + 28));

    private static uint Required(PartReader parts, uint offset, int headerOffset, string what) =>
        offset != 0 ? offset : throw parts.Error(headerOffset, $"{what}: no .raw offset");

    private static float Float(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadSingleLittleEndian(s[at..]);
    private static uint U32(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadUInt32LittleEndian(s[at..]);
    private static ushort U16(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadUInt16LittleEndian(s[at..]);
    private static short I16(ReadOnlySpan<byte> s, int at) => BinaryPrimitives.ReadInt16LittleEndian(s[at..]);

    private static string Text(ReadOnlySpan<byte> bytes)
    {
        int end = bytes.IndexOf((byte)0);
        return Encoding.Latin1.GetString(end < 0 ? bytes : bytes[..end]);
    }

    private delegate T ElementParser<out T>(ReadOnlySpan<byte> element);

    /// <summary>Reads TRAM parts from the .raw; errors name the TRAM instance, the header field and the .raw offset.</summary>
    private sealed class PartReader(InstanceRef instance, RawFile raw)
    {
        public T[] Read<T>(uint offset, int headerOffset, string what, int count, int size, ElementParser<T> parse)
        {
            if (count == 0) return Array.Empty<T>();
            if (offset == 0) throw Error(headerOffset, $"{what}: {count} elements but no .raw offset");
            byte[] bytes;
            try
            {
                bytes = raw.Read(offset, count * size);
            }
            catch (OniFormatException ex)
            {
                throw Error(headerOffset, $"{what} at .raw 0x{offset:X}: {ex.Message}", ex);
            }
            var result = new T[count];
            for (int i = 0; i < count; i++) result[i] = parse(bytes.AsSpan(i * size, size));
            return result;
        }

        /// <summary>Reads up to <paramref name="length"/> bytes, fewer when the .raw ends first.</summary>
        public byte[] ReadUpTo(uint offset, long length, int headerOffset, string what)
        {
            if (offset >= raw.Length)
                throw Error(headerOffset, $"{what} at .raw 0x{offset:X}: beyond the end of {raw.FileName} (0x{raw.Length:X})");
            return raw.Read(offset, (int)Math.Min(length, raw.Length - offset));
        }

        public OniFormatException Error(int headerOffset, string message, Exception? inner = null) =>
            new(instance.File.FileName, message, instance.Index, instance.Tag, headerOffset, inner);
    }
}
```

- [ ] **Step 6: Implement the domain animation**

`src/OniNextgen.Formats/Domain/Animation.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>Keyframes of one bone: rotations relative to the parent, at ascending frames from 0 to frames − 1.</summary>
public sealed record BoneTrack(int[] Frames, Quaternion[] Rotations);

/// <summary>Gameplay data of an animation, as decoded (not used for anything in milestone 2 besides display).</summary>
public sealed record AnimationGameplay(
    TramAttack[] Attacks, TramSelfDamage[] SelfDamage, TramMotionBlur[] MotionBlur, TramShortcut[] Shortcuts,
    TramThrow? Throw, TramFootstep[] Footsteps, TramParticle[] Particles, TramSound[] Sounds, TramExtent[] Extents,
    TramPosition[] Positions);

/// <summary>
/// A decoded animation (docs/formats/animations.md): 60 fps, 19 bone tracks, per-frame pelvis height and horizontal
/// root motion in the character frame (+Z forward, +X left), plus gameplay data.
/// </summary>
public sealed class Animation
{
    public Animation(string name, TramHeader header, BoneTrack[] tracks, float[]? heights, Vector2[] velocities,
        AnimationGameplay gameplay)
    {
        if (tracks.Length != Bones.Count) throw new ArgumentException($"{tracks.Length} tracks", nameof(tracks));
        if (velocities.Length != header.FrameCount || (heights is not null && heights.Length != header.FrameCount))
            throw new ArgumentException("heights and velocities need one entry per frame");
        Name = name;
        Header = header;
        Tracks = tracks;
        Heights = heights;
        Velocities = velocities;
        Gameplay = gameplay;
        RootTravel = new Vector2[velocities.Length + 1];
        for (int f = 0; f < velocities.Length; f++) RootTravel[f + 1] = RootTravel[f] + velocities[f];
    }

    /// <summary>The TRAM instance name, e.g. TRAMKONOKOidle1.</summary>
    public string Name { get; }
    public TramHeader Header { get; }
    public int FrameCount => Header.FrameCount;
    public int FrameRate => Header.FrameRate;
    public IReadOnlyList<BoneTrack> Tracks { get; }

    /// <summary>Absolute pelvis height above the character's floor point per frame; null for RealWorld animations.</summary>
    public float[]? Heights { get; }

    /// <summary>Horizontal pelvis move (x, z) from frame f to f + 1, in the character frame.</summary>
    public Vector2[] Velocities { get; }

    /// <summary>Running sum of <see cref="Velocities"/>: entry f is the root's x/z at frame f (FrameCount + 1 entries).</summary>
    public Vector2[] RootTravel { get; }

    public AnimationGameplay Gameplay { get; }

    public bool IsOverlay => Header.IsOverlay;

    /// <summary>The bones an overlay drives (used + replaced); all bones for a normal animation.</summary>
    public BoneMask AnimatedBones => IsOverlay ? Header.UsedBones | Header.ReplacedBones : BoneMask.All;
}

public static class AnimationLoader
{
    public static Animation Load(InstanceRef tram) =>
        FromRecord(tram.Descriptor.Name ?? $"{tram.File.FileName} #{tram.Index}", Tram.Read(tram));

    public static Animation FromRecord(string name, TramRecord record)
    {
        bool euler = record.Header.KeySize == Tram.EulerKeySize;
        var tracks = record.Tracks.Select(keys => new BoneTrack(
            keys.Select(k => k.Frame).ToArray(),
            keys.Select(k => euler ? FromEuler(k.X, k.Y, k.Z) : FromStoredQuaternion(k.X, k.Y, k.Z, k.W)).ToArray()))
            .ToArray();
        var gameplay = new AnimationGameplay(record.Attacks, record.SelfDamage, record.MotionBlur, record.Shortcuts,
            record.Throw, record.Footsteps, record.Particles, record.Sounds, record.Extents, record.Positions);
        return new Animation(name, record.Header, tracks, record.Heights, record.Velocities, gameplay);
    }

    /// <summary>Euler key in degrees → q = qx(X) · qy(Y) · qz(Z) (Hamilton product: Z applies first), spec §8.5.</summary>
    public static Quaternion FromEuler(float xDegrees, float yDegrees, float zDegrees)
    {
        const float toRadians = MathF.PI / 180f;
        return Quaternion.CreateFromAxisAngle(Vector3.UnitX, xDegrees * toRadians)
               * Quaternion.CreateFromAxisAngle(Vector3.UnitY, yDegrees * toRadians)
               * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, zDegrees * toRadians);
    }

    /// <summary>Quaternion keys are stored conjugated relative to the Euler convention: (x, y, z, w) → (−x, −y, −z, w).</summary>
    public static Quaternion FromStoredQuaternion(float x, float y, float z, float w) => new(-x, -y, -z, w);
}
```

- [ ] **Step 7: Run the tests**

Run: `dotnet test`
Expected: PASS (all tests).

- [ ] **Step 8: Commit**

```bash
git add -A
git commit -m "Decode TRAM animations completely: keys, root motion, heights and gameplay parts" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 5: `TRAC` and the merged `AnimationSet`

Collections are merged through the parent chain, child first; overlays are flagged; the idle is found by the rule of
spec §8.8 (docs/formats/animations.md, "TRAC"; docs/formats/characters.md, "Idle animation").

**Files:**
- Create: `src/OniNextgen.Formats/Templates/Trac.cs`, `src/OniNextgen.Formats/Domain/AnimationSet.cs`
- Create: `tests/OniNextgen.Formats.Tests/Support/AnimationPayloads.cs`, `tests/OniNextgen.Formats.Tests/Domain/AnimationSetTests.cs`
- Modify: `docs/formats/animations.md` (section "TRAC")

**Interfaces:**
- Consumes: `Tram.ReadHeader`, `TramHeader`, `AnimationType`, `AnimationState`, `AnimationVarient` (Task 4); `InstanceReader.ReadArrayCount16` (Task 3); `LevelFiles.Resolve(from, link, unresolved)` (milestone 1).
- Produces:
  - `readonly record struct TracEntry(ushort Weight, int Animation)`, `sealed record TracRecord(int Parent, TracEntry[] Entries)`, `Trac.Read(InstanceRef) → TracRecord`, `Trac.Id`.
  - `sealed record AnimationSetEntry(string Name, InstanceRef Instance, TramHeader Header, int Weight, string Collection, int Depth)` with `Type`, `FromState`, `ToState`, `Varient`, `IsOverlay`, `ShortName` (name without `TRAM`).
  - `sealed class AnimationSet` with `static AnimationSet Empty`, `IReadOnlyList<string> Collections`, `IReadOnlyList<AnimationSetEntry> Entries`, `static AnimationSet Merge(IReadOnlyList<(string Collection, IReadOnlyList<AnimationSetEntry> Entries)> chain)`, `AnimationSetEntry? FindIdle()`, `AnimationSetEntry? Find(string name)` (full or short name, case-insensitive).
  - `AnimationSetLoader.MaxChain` (16), `AnimationSetLoader.Load(LevelFiles files, InstanceRef collection, ICollection<string>? unresolved = null) → AnimationSet`.
  - Test support: `AnimationPayloads.AddTram(DatFileBuilder b, RawBlob raw, string name, AnimationType type, AnimationState from = Standing, AnimationState to = Standing, AnimationVarient varient = None, AnimationFlags flags = None, int frames = 3) → int`, `AnimationPayloads.AddTrac(DatFileBuilder b, string name, int parent, params (ushort Weight, int Tram)[] entries) → int` (`parent` −1 = none).

- [ ] **Step 1: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Support/AnimationPayloads.cs`:
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Adds synthetic TRAMs and TRACs to a <see cref="DatFileBuilder"/> whose .raw is <paramref name="raw"/>.</summary>
public static class AnimationPayloads
{
    public static int AddTram(DatFileBuilder b, RawBlob raw, string name, AnimationType type,
        AnimationState from = AnimationState.Standing, AnimationState to = AnimationState.Standing,
        AnimationVarient varient = AnimationVarient.None, AnimationFlags flags = AnimationFlags.None, int frames = 3)
    {
        var tram = new TramWriter(frames) { Type = type, FromState = from, ToState = to, Varient = varient, Flags = flags };
        return b.Add("TRAM", name, tram.Build(raw));
    }

    /// <summary>A TRAC with the given parent (index into the same file, or -1 for none) and (weight, TRAM index) entries.</summary>
    public static int AddTrac(DatFileBuilder b, string name, int parent, params (ushort Weight, int Tram)[] entries)
    {
        var w = new PayloadWriter().At(0x18).Int32(parent < 0 ? 0 : Link.Encode(parent)).UInt16(0)
            .UInt16((ushort)entries.Length);
        foreach (var (weight, tram) in entries) w.UInt16(weight).UInt16(0).UInt32(0).Int32(Link.Encode(tram));
        return b.Add("TRAC", name, w.ToArray());
    }
}
```

`tests/OniNextgen.Formats.Tests/Domain/AnimationSetTests.cs`:
```csharp
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using static OniNextgen.Formats.Tests.Support.AnimationPayloads;

namespace OniNextgen.Formats.Tests.Domain;

public class AnimationSetTests
{
    /// <summary>
    /// level0: TRACcore (root) with TRAMcore_idle (Stand), TRAMcore_run (Run), TRAMcore_run_combat (Run, Combat).
    /// level: TRACchild → placeholder TRACcore, entries TRAMchild_stand_combat (Stand, Combat), TRAMchild_idle1 (Stand,
    /// weight 300), TRAMchild_idle2 (Stand, weight 100), TRAMchild_fidget (Idle), TRAMchild_run (Run), placeholder TRAMgone.
    /// </summary>
    private static (LevelFiles Files, InstanceRef Child) Chain()
    {
        var raw0 = new RawBlob();
        var g = new DatFileBuilder();
        int coreIdle = AddTram(g, raw0, "TRAMcore_idle", AnimationType.Stand);
        int coreRun = AddTram(g, raw0, "TRAMcore_run", AnimationType.Run, AnimationState.RunStart);
        int coreRunCombat = AddTram(g, raw0, "TRAMcore_run_combat", AnimationType.Run, AnimationState.RunStart,
            varient: AnimationVarient.Combat);
        AddTrac(g, "TRACcore", -1, (100, coreIdle), (100, coreRun), (100, coreRunCombat));

        var raw1 = new RawBlob();
        var l = new DatFileBuilder();
        int combatStand = AddTram(l, raw1, "TRAMchild_stand_combat", AnimationType.Stand, varient: AnimationVarient.Combat);
        int idle1 = AddTram(l, raw1, "TRAMchild_idle1", AnimationType.Stand);
        int idle2 = AddTram(l, raw1, "TRAMchild_idle2", AnimationType.Stand);
        int fidget = AddTram(l, raw1, "TRAMchild_fidget", AnimationType.Idle);
        int run = AddTram(l, raw1, "TRAMchild_run", AnimationType.Run, AnimationState.RunStart);
        int gone = l.AddPlaceholder("TRAM", "TRAMgone");
        int core = l.AddPlaceholder("TRAC", "TRACcore");
        int child = AddTrac(l, "TRACchild", core, (100, combatStand), (300, idle1), (100, idle2), (100, fidget),
            (100, run), (100, gone));

        var globals = InstanceFile.Parse("level0_Final.dat", g.Build(), raw0.ToRawFile("level0_Final.raw"));
        var level = InstanceFile.Parse("level1_Final.dat", l.Build(), raw1.ToRawFile("level1_Final.raw"));
        return (new LevelFiles(level, globals), new InstanceRef(level, child));
    }

    [Fact]
    public void Trac_reads_parent_and_weighted_entries()
    {
        var b = new DatFileBuilder();
        AddTrac(b, "TRACx", 7, (100, 3), (900, 4));
        var trac = Trac.Read(new InstanceRef(InstanceFile.Parse("t.dat", b.Build()), 0));
        Assert.Equal(Link.Encode(7), trac.Parent);
        Assert.Equal(new[] { new TracEntry(100, Link.Encode(3)), new TracEntry(900, Link.Encode(4)) }, trac.Entries);
    }

    [Fact]
    public void Child_entries_come_first_and_replace_the_parents_group()
    {
        var (files, child) = Chain();
        var unresolved = new List<string>();

        var set = AnimationSetLoader.Load(files, child, unresolved);

        Assert.Equal(new[] { "TRACchild", "TRACcore" }, set.Collections);
        Assert.Equal(new[]
        {
            "TRAMchild_stand_combat", "TRAMchild_idle1", "TRAMchild_idle2", "TRAMchild_fidget", "TRAMchild_run",
            "TRAMcore_run_combat",
        }, set.Entries.Select(e => e.Name));
        Assert.Equal(new[] { 0, 0, 0, 0, 0, 1 }, set.Entries.Select(e => e.Depth));
        Assert.Equal(300, set.Entries[1].Weight);
        Assert.Equal("TRACcore", set.Entries[^1].Collection);
        Assert.Equal(new[] { "TRAMgone" }, unresolved);
    }

    [Fact]
    public void The_idle_is_the_first_plain_standing_stand()
    {
        var (files, child) = Chain();
        var idle = AnimationSetLoader.Load(files, child).FindIdle();
        Assert.Equal("TRAMchild_idle1", idle?.Name);
    }

    [Fact]
    public void A_set_without_a_plain_stand_has_no_idle()
    {
        var raw = new RawBlob();
        var b = new DatFileBuilder();
        int run = AddTram(b, raw, "TRAMrun", AnimationType.Run);
        int trac = AddTrac(b, "TRACx", -1, (100, run));
        var file = InstanceFile.Parse("t.dat", b.Build(), raw.ToRawFile());
        Assert.Null(AnimationSetLoader.Load(new LevelFiles(file, file), new InstanceRef(file, trac)).FindIdle());
        Assert.Null(AnimationSet.Empty.FindIdle());
    }

    [Fact]
    public void Entries_are_found_by_full_or_short_name()
    {
        var (files, child) = Chain();
        var set = AnimationSetLoader.Load(files, child);
        Assert.Equal("TRAMcore_run_combat", set.Find("core_run_combat")?.Name);
        Assert.Equal("child_run", set.Find("TRAMchild_run")?.ShortName);
        Assert.Null(set.Find("nothing"));
    }

    [Fact]
    public void An_unresolved_parent_ends_the_chain_and_is_counted()
    {
        var raw = new RawBlob();
        var b = new DatFileBuilder();
        int idle = AddTram(b, raw, "TRAMidle", AnimationType.Stand);
        int parent = b.AddPlaceholder("TRAC", "TRACTanker_animations");
        int trac = AddTrac(b, "TRACx", parent, (100, idle));
        var file = InstanceFile.Parse("t.dat", b.Build(), raw.ToRawFile());
        var unresolved = new List<string>();

        var set = AnimationSetLoader.Load(new LevelFiles(file, file), new InstanceRef(file, trac), unresolved);

        Assert.Equal(new[] { "TRACx" }, set.Collections);
        Assert.Equal(new[] { "TRACTanker_animations" }, unresolved);
    }

    [Fact]
    public void A_parent_loop_is_a_format_error()
    {
        var b = new DatFileBuilder();
        AddTrac(b, "TRACa", 1);
        AddTrac(b, "TRACb", 0);
        var file = InstanceFile.Parse("t.dat", b.Build());
        var ex = Assert.Throws<OniFormatException>(() => AnimationSetLoader.Load(new LevelFiles(file, file), new InstanceRef(file, 0)));
        Assert.Equal("t.dat #0 TRAC @0x18: animation collection parent chain loops", ex.Message);
    }
}
```

- [ ] **Step 2: Run them to verify they fail**

Run: `dotnet test --filter AnimationSetTests`
Expected: build FAILS with `CS0246`/`CS0103` errors for `Trac`, `TracEntry`, `AnimationSet`, `AnimationSetLoader`.

- [ ] **Step 3: Implement the template**

`src/OniNextgen.Formats/Templates/Trac.cs`:
```csharp
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>One collection entry: selection weight and a raw TRAM link.</summary>
public readonly record struct TracEntry(ushort Weight, int Animation);

/// <summary>Animation collection: raw parent TRAC link (0 = root) and entries.</summary>
public sealed record TracRecord(int Parent, TracEntry[] Entries);

/// <summary>Parent link at 0x18, uint16 entry count at 0x1E, 12-byte entries at 0x20 (weight, runtime, runtime, TRAM link).</summary>
public static class Trac
{
    public static readonly Tag Id = Tag.Parse("TRAC");

    public static TracRecord Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount16(0x1E, 0x20, 12);
        var entries = new TracEntry[count];
        for (int i = 0; i < count; i++) entries[i] = new TracEntry(r.ReadUInt16(0x20 + i * 12), r.ReadInt32(0x28 + i * 12));
        return new TracRecord(r.ReadInt32(0x18), entries);
    }
}
```

- [ ] **Step 4: Implement the merged set**

`src/OniNextgen.Formats/Domain/AnimationSet.cs`:
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// One animation of a class. <see cref="Instance"/> stays valid only while the files it came from are open;
/// decode it with <see cref="AnimationLoader.Load"/>.
/// </summary>
/// <param name="Depth">0 for the class's own collection, 1 for its parent, and so on.</param>
public sealed record AnimationSetEntry(string Name, InstanceRef Instance, TramHeader Header, int Weight,
    string Collection, int Depth)
{
    public AnimationType Type => Header.Type;
    public AnimationState FromState => Header.FromState;
    public AnimationState ToState => Header.ToState;
    public AnimationVarient Varient => Header.Varient;
    public bool IsOverlay => Header.IsOverlay;

    /// <summary>The name without the TRAM prefix, e.g. KONOKOidle1.</summary>
    public string ShortName => Name.StartsWith("TRAM", StringComparison.Ordinal) ? Name[4..] : Name;
}

/// <summary>A class's animations merged through the TRAC parent chain (child first; spec §3.2, docs/formats/animations.md).</summary>
public sealed class AnimationSet
{
    public static readonly AnimationSet Empty = new(Array.Empty<string>(), Array.Empty<AnimationSetEntry>());

    private AnimationSet(IReadOnlyList<string> collections, IReadOnlyList<AnimationSetEntry> entries)
    {
        Collections = collections;
        Entries = entries;
    }

    /// <summary>TRAC names from the class's own collection up to the root.</summary>
    public IReadOnlyList<string> Collections { get; }

    /// <summary>The class's own entries in collection order, then each ancestor's surviving entries.</summary>
    public IReadOnlyList<AnimationSetEntry> Entries { get; }

    /// <summary>
    /// Merges collections given child first. An ancestor's entry is dropped when a nearer collection already has an
    /// entry with the same (from state, type, varient): the child's group replaces the parent's whole group.
    /// </summary>
    public static AnimationSet Merge(IReadOnlyList<(string Collection, IReadOnlyList<AnimationSetEntry> Entries)> chain)
    {
        var merged = new List<AnimationSetEntry>();
        var taken = new HashSet<(AnimationState, AnimationType, AnimationVarient)>();
        foreach (var (_, entries) in chain)
        {
            var keys = new HashSet<(AnimationState, AnimationType, AnimationVarient)>();
            foreach (var entry in entries)
            {
                var key = (entry.FromState, entry.Type, entry.Varient);
                if (taken.Contains(key)) continue;
                merged.Add(entry);
                keys.Add(key);
            }
            taken.UnionWith(keys);
        }
        return new AnimationSet(chain.Select(c => c.Collection).ToList(), merged);
    }

    /// <summary>
    /// The class's standing idle (spec §8.8): the first entry with type Stand, from and to state Standing and no
    /// variant. Null when the set has none.
    /// </summary>
    public AnimationSetEntry? FindIdle() => Entries.FirstOrDefault(e =>
        e.Type == AnimationType.Stand && e.FromState == AnimationState.Standing && e.ToState == AnimationState.Standing
        && e.Varient == AnimationVarient.None);

    /// <summary>Finds an entry by full (TRAMKONOKOidle1) or short (KONOKOidle1) name, ignoring case.</summary>
    public AnimationSetEntry? Find(string name) => Entries.FirstOrDefault(e =>
        string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)
        || string.Equals(e.ShortName, name, StringComparison.OrdinalIgnoreCase));
}

public static class AnimationSetLoader
{
    /// <summary>Longest parent chain accepted; real chains have at most 4 collections.</summary>
    public const int MaxChain = 16;

    /// <summary>
    /// Follows the parent chain from <paramref name="collection"/>. Unresolved TRAM entries and parents are skipped and
    /// their names added to <paramref name="unresolved"/>; a parent loop is a format error.
    /// </summary>
    public static AnimationSet Load(LevelFiles files, InstanceRef collection, ICollection<string>? unresolved = null)
    {
        var chain = new List<(string, IReadOnlyList<AnimationSetEntry>)>();
        var seen = new HashSet<InstanceRef>();
        InstanceRef? current = collection;
        while (current is { } trac)
        {
            if (!seen.Add(trac) || chain.Count >= MaxChain)
                throw new OniFormatException(trac.File.FileName, "animation collection parent chain loops", trac.Index, trac.Tag, 0x18);
            var record = Trac.Read(trac);
            string name = trac.Descriptor.Name ?? $"{trac.File.FileName} #{trac.Index}";
            var entries = new List<AnimationSetEntry>();
            foreach (var e in record.Entries)
            {
                if (files.Resolve(trac, e.Animation, unresolved) is not { } tram) continue;
                if (tram.Tag != Tram.Id)
                    throw new OniFormatException(trac.File.FileName, $"entry links a {tram.Tag}, expected TRAM", trac.Index, trac.Tag);
                entries.Add(new AnimationSetEntry(tram.Descriptor.Name ?? $"{tram.File.FileName} #{tram.Index}", tram,
                    Tram.ReadHeader(tram), e.Weight, name, chain.Count));
            }
            chain.Add((name, entries));
            current = files.Resolve(trac, record.Parent, unresolved);
        }
        return AnimationSet.Merge(chain);
    }
}
```

- [ ] **Step 5: Run the tests**

Run: `dotnet test`
Expected: PASS (all tests).

- [ ] **Step 6: Record the merge rule**

In `docs/formats/animations.md`, section "## TRAC (animation collection)", append after the paragraph that starts `**Inheritance:**`:
```markdown

**Rule used by our loader (`AnimationSetLoader`, milestone 2).** The chain is merged child first. An ancestor's entry is
dropped when a nearer collection already has an entry with the same (from state, type, varient), so a child's group
replaces the parent's whole group; entries sharing a key inside one collection are all kept (the weighted choice).
First level is ignored. A parent loop is a format error; an unresolved parent ends the chain and is counted. With this
rule AE `konoko_generic` has 569 entries from `TRACkonoko_animations > TRACkonokolev1_animations >
TRACkonokocore_animations`. The engine's exact rule is still unverified; milestone 3's state machine may refine it.
```

- [ ] **Step 7: Commit**

```bash
git add -A
git commit -m "Merge animation collections through their parents and find each class's idle" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 6: `Pose` and `PoseSampler`

Normalized linear interpolation with hemisphere correction, the N-tick timeline with the last tick blending into frame
0 when looping, root motion accumulated per loop, overlays over a base pose, and world transforms down the hierarchy
(spec §8.5–8.7; docs/formats/animations.md, "Between keys", "Root motion and heights").

**Files:**
- Create: `src/OniNextgen.Formats/Domain/Pose.cs`
- Create: `tests/OniNextgen.Formats.Tests/Domain/PoseSamplerTests.cs`
- Modify: `docs/formats/animations.md` (new section "Sampling (our pose sampler)")

**Interfaces:**
- Consumes: `Animation` (`Tracks`, `Heights`, `Velocities`, `RootTravel`, `Header.UsedBones/ReplacedBones`, `FrameCount`), `AnimationLoader` (Task 4); `Body`, `BodyPart` (Task 3); `BoneMask.Contains`, `Bones.Count` (Task 3).
- Produces:
  - `readonly record struct BoneTransform(Vector3 Position, Quaternion Rotation)` with `Vector3 Apply(Vector3 local)`.
  - `sealed class Pose(Quaternion[] rotations, Vector3 root)` with `Rotations` (19, local), `Root` (pelvis position in the character frame, Oni units), `static Pose Rest`, `BoneTransform[] World(Body body)`.
  - `PoseSampler.FramesPerSecond` (60), `Sample(Animation, double seconds, bool loop = true, bool rootMotion = true) → Pose`, `SampleFrame(Animation, double frame, bool loop = true, bool rootMotion = true) → Pose`, `ApplyOverlay(Pose basePose, Animation overlay, double frame, bool loop = true) → Pose`, `Nlerp(Quaternion a, Quaternion b, float t) → Quaternion`.

- [ ] **Step 1: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Domain/PoseSamplerTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Domain;

public class PoseSamplerTests
{
    private const short Quarter = 16384;   // 90.0014° as an int16 Euler angle

    private static Animation Load(TramWriter tram)
    {
        var raw = new RawBlob();
        var b = new DatFileBuilder();
        b.Add("TRAM", "TRAMtest", tram.Build(raw));
        return AnimationLoader.Load(new InstanceRef(InstanceFile.Parse("t.dat", b.Build(), raw.ToRawFile()), 0));
    }

    private static Quaternion AboutZ(float degrees) => Quaternion.CreateFromAxisAngle(Vector3.UnitZ, degrees * MathF.PI / 180);

    private static void Near(Quaternion expected, Quaternion actual, float tolerance = 1e-5f)
    {
        if (Quaternion.Dot(expected, actual) < 0) actual = -actual;
        Assert.True(Vector4.Distance(new Vector4(expected.X, expected.Y, expected.Z, expected.W),
            new Vector4(actual.X, actual.Y, actual.Z, actual.W)) <= tolerance, $"expected {expected}, got {actual}");
    }

    private static void Near(Vector3 expected, Vector3 actual, float tolerance = 1e-5f) =>
        Assert.True(Vector3.Distance(expected, actual) <= tolerance, $"expected {expected}, got {actual}");

    /// <summary>3 frames; pelvis key 0 = identity, key 2 = 90° about Z.</summary>
    private static Animation Turn() =>
        Load(new TramWriter(frames: 3).EulerKeys(Bone.Pelvis, (0, 0, 0, 0), (2, 0, 0, Quarter)));

    [Fact]
    public void Integer_frames_hit_the_keys()
    {
        var turn = Turn();
        Near(Quaternion.Identity, PoseSampler.SampleFrame(turn, 0).Rotations[0]);
        Near(AboutZ(Quarter * 360f / 65535f), PoseSampler.SampleFrame(turn, 2).Rotations[0]);
    }

    [Fact]
    public void Between_keys_rotations_blend_by_normalized_linear_interpolation()
    {
        var pelvis = PoseSampler.SampleFrame(Turn(), 1).Rotations[0];
        Near(AboutZ(Quarter * 360f / 65535f / 2), pelvis);   // the midpoint of nlerp equals the midpoint of slerp
        var quarter = PoseSampler.SampleFrame(Turn(), 0.5).Rotations[0];
        Near(PoseSampler.Nlerp(Quaternion.Identity, AboutZ(Quarter * 360f / 65535f), 0.25f), quarter);
    }

    [Fact]
    public void Blending_takes_the_short_way_around()
    {
        var animation = Load(new TramWriter(frames: 3).EulerKeys(Bone.Pelvis, (0, 0, 0, 30946), (2, 0, 0, -30946)));
        var middle = PoseSampler.SampleFrame(animation, 1).Rotations[0];
        Near(new Vector3(-1, 0, 0), Vector3.Transform(Vector3.UnitX, middle), 1e-3f);   // 180°, not 0°
    }

    [Fact]
    public void The_last_tick_blends_into_frame_zero_only_when_looping()
    {
        var turn = Turn();
        Near(AboutZ(Quarter * 360f / 65535f / 2), PoseSampler.SampleFrame(turn, 2.5).Rotations[0]);
        Near(AboutZ(Quarter * 360f / 65535f), PoseSampler.SampleFrame(turn, 2.5, loop: false).Rotations[0]);
        Near(AboutZ(Quarter * 360f / 65535f), PoseSampler.SampleFrame(turn, 99, loop: false).Rotations[0]);
    }

    [Fact]
    public void Time_wraps_around_the_animation_length_and_runs_at_60_fps()
    {
        var turn = Turn();
        Near(PoseSampler.SampleFrame(turn, 1).Rotations[0], PoseSampler.SampleFrame(turn, 4).Rotations[0]);
        Near(PoseSampler.SampleFrame(turn, 1.5).Rotations[0], PoseSampler.Sample(turn, 1.5 / 60).Rotations[0]);
        Near(PoseSampler.SampleFrame(turn, 2).Rotations[0], PoseSampler.SampleFrame(turn, -1).Rotations[0]);
    }

    private static Animation Walk() => Load(new TramWriter(frames: 3)
    {
        Heights = new[] { 9f, 10f, 11f },
        Velocities = new[] { new Vector2(1, 0), new Vector2(0, 2), new Vector2(-1, 1) },
    });

    [Fact]
    public void Root_moves_by_the_velocities_and_follows_the_heights()
    {
        var walk = Walk();
        Assert.Equal(new Vector3(0, 9, 0), PoseSampler.SampleFrame(walk, 0).Root);
        Assert.Equal(new Vector3(1, 10.5f, 1), PoseSampler.SampleFrame(walk, 1.5).Root);
        Assert.Equal(new Vector3(0.5f, 10, 2.5f), PoseSampler.SampleFrame(walk, 2.5).Root);   // last tick: height blends to frame 0
    }

    [Fact]
    public void Root_motion_accumulates_over_loops()
    {
        Assert.Equal(new Vector3(1, 10.5f, 4), PoseSampler.SampleFrame(Walk(), 4.5).Root);
        Assert.Equal(new Vector3(1, 10.5f, 7), PoseSampler.SampleFrame(Walk(), 7.5).Root);
    }

    [Fact]
    public void Without_root_motion_only_the_height_moves()
    {
        Assert.Equal(new Vector3(0, 10.5f, 0), PoseSampler.SampleFrame(Walk(), 4.5, rootMotion: false).Root);
    }

    [Fact]
    public void A_RealWorld_animation_keeps_the_root_on_the_floor()
    {
        Assert.Equal(0, PoseSampler.SampleFrame(Load(new TramWriter { Heights = null }), 1).Root.Y);
    }

    private static Body Stick()
    {
        var empty = new PartMesh(Array.Empty<Vector3>(), Array.Empty<Vector3>(), Array.Empty<Vector2>(), Array.Empty<int>());
        return new Body("TRBSstick", Enumerable.Range(0, 19).Select(i => new BodyPart(i, Bones.NodeNames[i],
            CharacterPayloads.StandardParents[i], CharacterPayloads.StandardOffsets[i], empty)).ToArray());
    }

    [Fact]
    public void World_transforms_compose_down_the_hierarchy()
    {
        var rotations = Enumerable.Repeat(Quaternion.Identity, 19).ToArray();
        rotations[(int)Bone.Pelvis] = AboutZ(90);
        rotations[(int)Bone.LeftThigh] = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
        var world = new Pose(rotations, new Vector3(0, 9, 0)).World(Stick());

        Near(new Vector3(0, 9, 1), world[(int)Bone.LeftThigh].Position);        // hip offset (0,0,1), unchanged by Z
        Near(new Vector3(0, 11, 1), world[(int)Bone.LeftCalf].Position);        // (2,0,0) turned to +Y by the pelvis
        Near(rotations[0] * rotations[1], world[(int)Bone.LeftCalf].Rotation);
        Near(new Vector3(0, 12, 1), world[(int)Bone.LeftCalf].Apply(new Vector3(1, 0, 0)));
    }

    [Fact]
    public void The_rest_pose_puts_parts_at_the_body_rest_positions()
    {
        var body = Stick();
        Assert.Equal(body.RestPositions(), Pose.Rest.World(body).Select(w => w.Position));
    }

    [Fact]
    public void An_overlay_replaces_its_replaced_bones_and_adds_to_its_used_bones()
    {
        float s = MathF.Sqrt(0.5f);
        // Stored quaternions are conjugated: (-s, 0, 0, s) is +90° about X, (0, -s, 0, s) is +90° about Y.
        var overlay = Load(new TramWriter(frames: 2)
            {
                Flags = AnimationFlags.Overlay, ReplacedBones = BoneMask.Head, UsedBones = BoneMask.Chest,
            }
            .QuaternionKeys(Bone.Head, (0, -s, 0, 0, s), (1, -s, 0, 0, s))
            .QuaternionKeys(Bone.Chest, (0, 0, -s, 0, s), (1, 0, -s, 0, s)));
        var basePose = new Pose(Enumerable.Repeat(AboutZ(30), 19).ToArray(), new Vector3(1, 9, 2));

        var pose = PoseSampler.ApplyOverlay(basePose, overlay, 0.5);

        Near(Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2), pose.Rotations[(int)Bone.Head]);
        Near(AboutZ(30) * Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2), pose.Rotations[(int)Bone.Chest]);
        Near(AboutZ(30), pose.Rotations[(int)Bone.Pelvis]);
        Assert.Equal(new Vector3(1, 9, 2), pose.Root);
    }

    [Fact]
    public void Sampled_rotations_are_unit_length()
    {
        var turn = Turn();
        for (double f = -3; f < 6; f += 0.25)
            Assert.All(PoseSampler.SampleFrame(turn, f).Rotations, q => Assert.Equal(1f, q.Length(), 5));
    }
}
```

- [ ] **Step 2: Run them to verify they fail**

Run: `dotnet test --filter PoseSamplerTests`
Expected: build FAILS with `CS0103`/`CS0246` errors for `PoseSampler` and `Pose`.

- [ ] **Step 3: Implement**

`src/OniNextgen.Formats/Domain/Pose.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>A part's placement in the character frame: rotate the part's local geometry, then move it to Position.</summary>
public readonly record struct BoneTransform(Vector3 Position, Quaternion Rotation)
{
    public Vector3 Apply(Vector3 local) => Position + Vector3.Transform(local, Rotation);
}

/// <summary>
/// 19 local rotations (relative to the parent part) plus the pelvis position in the character frame
/// (Oni units: +Y up, +Z forward, +X to the character's left).
/// </summary>
public sealed class Pose
{
    public Pose(Quaternion[] rotations, Vector3 root)
    {
        if (rotations.Length != Bones.Count) throw new ArgumentException($"{rotations.Length} rotations", nameof(rotations));
        Rotations = rotations;
        Root = root;
    }

    /// <summary>No rotations, pelvis at the origin: the body's (unreadable) rest pose.</summary>
    public static Pose Rest => new(Enumerable.Repeat(Quaternion.Identity, Bones.Count).ToArray(), Vector3.Zero);

    public Quaternion[] Rotations { get; }
    public Vector3 Root { get; }

    /// <summary>
    /// Each part's transform in the character frame: World[i] = World[parent] · Translate(offset[i]) · Rotate(q[i]);
    /// the pelvis starts from Translate(Root).
    /// </summary>
    public BoneTransform[] World(Body body)
    {
        var world = new BoneTransform[Bones.Count];
        for (int i = 0; i < Bones.Count; i++)
        {
            var part = body.Parts[i];
            world[i] = part.Parent < 0
                ? new BoneTransform(Root + part.Offset, Rotations[i])
                : new BoneTransform(world[part.Parent].Apply(part.Offset), world[part.Parent].Rotation * Rotations[i]);
        }
        return world;
    }
}

/// <summary>Samples animations at any time (docs/formats/animations.md, spec §8.5–8.7).</summary>
public static class PoseSampler
{
    public const int FramesPerSecond = 60;

    /// <summary>The pose at <paramref name="seconds"/> (60 frames per second).</summary>
    public static Pose Sample(Animation animation, double seconds, bool loop = true, bool rootMotion = true) =>
        SampleFrame(animation, seconds * FramesPerSecond, loop, rootMotion);

    /// <summary>
    /// The pose at a fractional frame. An animation of N frames lasts N ticks: keys cover frames 0..N−1, and when looping
    /// the last tick blends from frame N−1 into frame 0 while the root keeps moving with the last velocity; each completed
    /// loop adds the whole travel. Without looping the frame is clamped to 0..N−1. With <paramref name="rootMotion"/> off,
    /// the pelvis keeps its height but stays at x = z = 0.
    /// </summary>
    public static Pose SampleFrame(Animation animation, double frame, bool loop = true, bool rootMotion = true)
    {
        int n = animation.FrameCount;
        double loops = 0;
        double f;
        if (loop)
        {
            loops = Math.Floor(frame / n);
            f = frame - loops * n;
            if (f >= n) f = 0;   // guards rounding at exact multiples
        }
        else
        {
            f = Math.Clamp(frame, 0, n - 1);
        }
        int i = (int)Math.Floor(f);
        float t = (float)(f - i);
        bool wrapping = i == n - 1 && t > 0;

        var rotations = new Quaternion[Bones.Count];
        for (int b = 0; b < Bones.Count; b++)
        {
            var track = animation.Tracks[b];
            rotations[b] = wrapping ? Nlerp(RotationAt(track, n - 1), RotationAt(track, 0), t) : RotationAt(track, f);
        }

        float height = 0;
        if (animation.Heights is { } h)
            height = wrapping ? Lerp(h[n - 1], h[0], t) : i < n - 1 ? Lerp(h[i], h[i + 1], t) : h[i];

        var travel = Vector2.Zero;
        if (rootMotion)
            travel = animation.RootTravel[i] + animation.Velocities[i] * t + animation.RootTravel[n] * (float)loops;

        return new Pose(rotations, new Vector3(travel.X, height, travel.Y));
    }

    /// <summary>
    /// Plays an overlay on top of a base pose: replaced bones take the overlay's rotation, used bones get the overlay's
    /// rotation applied after the base (base · overlay), other bones and the root keep the base pose.
    /// </summary>
    public static Pose ApplyOverlay(Pose basePose, Animation overlay, double frame, bool loop = true)
    {
        var sampled = SampleFrame(overlay, frame, loop, rootMotion: false);
        var rotations = (Quaternion[])basePose.Rotations.Clone();
        for (int b = 0; b < Bones.Count; b++)
        {
            if (overlay.Header.ReplacedBones.Contains(b)) rotations[b] = sampled.Rotations[b];
            else if (overlay.Header.UsedBones.Contains(b)) rotations[b] = Quaternion.Normalize(rotations[b] * sampled.Rotations[b]);
        }
        return new Pose(rotations, basePose.Root);
    }

    /// <summary>Normalized linear interpolation with hemisphere correction: normalize(a + (s·b − a)·t), s = sign(a·b).</summary>
    public static Quaternion Nlerp(Quaternion a, Quaternion b, float t)
    {
        if (Quaternion.Dot(a, b) < 0) b = -b;
        return Quaternion.Normalize(new Quaternion(
            a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t, a.W + (b.W - a.W) * t));
    }

    /// <summary>The track's rotation at a frame in 0..N−1, blending between the surrounding keys.</summary>
    private static Quaternion RotationAt(BoneTrack track, double frame)
    {
        int k = Array.BinarySearch(track.Frames, (int)Math.Floor(frame));
        if (k < 0) k = ~k - 1;
        if (k >= track.Frames.Length - 1) return Quaternion.Normalize(track.Rotations[^1]);
        float t = (float)((frame - track.Frames[k]) / (track.Frames[k + 1] - track.Frames[k]));
        return Nlerp(track.Rotations[k], track.Rotations[k + 1], t);
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
}
```

- [ ] **Step 4: Run the tests**

Run: `dotnet test`
Expected: PASS (all tests).

- [ ] **Step 5: Record the sampler's conventions**

In `docs/formats/animations.md`, insert before the section "## TRAS (aiming screen)":
```markdown
## Sampling (our pose sampler, milestone 2)

`PoseSampler.SampleFrame(animation, frame, loop, rootMotion)` takes a fractional frame (time × 60):
- Rotations: per bone, the keys around the frame are blended with the normalized linear interpolation above. When
  looping, the frame wraps by N; in the last tick (N−1 < f < N) every bone blends from frame N−1 to frame 0. Without
  looping the frame is clamped to 0..N−1.
- Root: `(RootTravel[i] + v[i]·t + loops · RootTravel[N]).x/z` and the height blended between frames (in the last tick
  towards frame 0). RealWorld animations have no heights; their root height is 0. Root motion off keeps the height only.
- World transforms: `World[i] = World[parent] · Translate(TRTA[i]) · Rotate(q[i])`, the pelvis starting from
  `Translate(root)`.
- Overlays (ruling, judged visually in milestone 2's checklist): the overlay is sampled like any animation; bones in
  its replaced mask take its rotation, bones only in its used mask get `base · overlay`, all other bones and the root
  keep the base pose (the viewer's base is the class's idle).
At integer frames this reproduces OniSplit's per-frame Collada samples (see "Measured agreement").

```

- [ ] **Step 6: Commit**

```bash
git add -A
git commit -m "Sample poses: nlerp between keys, looping, root motion, overlays and world transforms" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 7: `ONCC`, `Character` and loading classes through `GameData`

Classes resolve level file first, then level0 (AE keeps all 124 in level0; vanilla has 566 per-level copies), body
size is the midpoint of the range, unresolved placeholders are `null` and counted (spec §8.1, §8.2, §8.9;
docs/formats/characters.md, "ONCC").

**Files:**
- Modify: `src/OniNextgen.Formats/Container/LevelFiles.cs` (`Dispose`), `src/OniNextgen.Formats/Container/GameData.cs` (`OpenFiles`)
- Create: `src/OniNextgen.Formats/Templates/Oncc.cs`, `src/OniNextgen.Formats/Domain/Character.cs`
- Create: `tests/OniNextgen.Formats.Tests/Support/SyntheticCharacters.cs`, `tests/OniNextgen.Formats.Tests/Domain/CharacterLoaderTests.cs`
- Modify: `docs/formats/characters.md` (section "Idle animation (not in ONCC)")

**Interfaces:**
- Consumes: `BodyLoader.Load`, `Trma.Read`, `Bones.Count` (Task 3); `AnimationSetLoader.Load`, `AnimationSet.FindIdle` (Task 5); `AnimationLoader.Load` (Task 4); `Pose.Rest`, `PoseSampler.SampleFrame` (Task 6); `TextureLoader.Load`, `LoadOptions`, `LoadIssue`, `LevelFiles.LinkedDescriptor/Resolve`, `InstanceFile.TryFind` (milestone 1); `Required.Link` (Task 2).
- Produces:
  - `GameData.OpenFiles(int number) → LevelFiles` (0 gives level0 as both `Level` and `Globals`); `LevelFiles.Dispose()` no longer closes level0.
  - `sealed record OnccRecord(int BodySet, int BodyTextures, float MinBodySize, float MaxBodySize, int Animations, int AimingScreens, byte[] Raw)`, `Oncc.Read(InstanceRef) → OnccRecord`, `Oncc.Id`, `Oncc.MinSize` (0xC98).
  - `sealed class Character` (init-only): `ClassName`, `Source` (`InstanceRef` of the ONCC), `Body`, `Textures` (19, nullable), `TextureNames`, `Animations` (`AnimationSet`), `Idle` (`Animation?`), `BodyScale`, `Issues`, `UnresolvedPlaceholders`, `Pose IdlePose` (idle frame 0, or `Pose.Rest`).
  - `sealed class CharacterLoadCache` (shares bodies and textures within one load).
  - `CharacterLoader.ClassPrefix` ("ONCC"), `CharacterLoader.Find(LevelFiles files, string className) → InstanceRef?`, `CharacterLoader.ClassName(string instanceName) → string`, `CharacterLoader.Load(LevelFiles files, InstanceRef classInstance, LoadOptions? options = null, CharacterLoadCache? cache = null) → Character`.
  - `sealed record CharacterClassEntry(string Name, int Level)`, `CharacterCatalog.List(GameData data) → IReadOnlyList<CharacterClassEntry>` (each name once, from the first file: level0, then levels ascending; sorted by name).
  - Test support: `SyntheticCharacters.Write(string folder, uint headFormat = 1, Action<DatFileBuilder, RawBlob>? level1Extras = null)`, `SyntheticCharacters.ClassPayload(int bodySet, int textures, int collection, float minSize, float maxSize) → byte[]`.

- [ ] **Step 1: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Support/SyntheticCharacters.cs`:
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using static OniNextgen.Formats.Tests.Support.AnimationPayloads;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// A data folder with characters in both layouts.
/// level0 (AE layout): ONCCkonoko_generic → TRBSkonoko_body, TRMAkonoko (TXMPkonoko_skin, head: TXMPkonoko_head),
///   TRACkonoko_core [TRAMKONOKOidle1 (Stand), TRAMKONOKOrun (Run), TRAMKONOKOrecoil (Overlay)], body size 0.95..1.05.
/// level1 (vanilla layout): ONCCguard (local body/textures, TRAC placeholder → level0 TRACkonoko_core, size 1.7..1.8)
///   and ONCCsniper (TRAC placeholder TRACTanker_animations, which exists nowhere), plus a minimal ONLV/AKEV level.
/// <paramref name="level1Extras"/> may add instances to level1 (e.g. placements) before it is written.
/// </summary>
public static class SyntheticCharacters
{
    public static void Write(string folder, uint headFormat = 1, Action<DatFileBuilder, RawBlob>? level1Extras = null)
    {
        var raw0 = new RawBlob();
        var g = new DatFileBuilder();
        int body0 = CharacterPayloads.AddBody(g, "TRBSkonoko_body");
        int skin = g.Add("TXMP", "TXMPkonoko_skin", SyntheticLevel.TxmpPayload(1, 1, 1, raw0.Add(BitConverter.GetBytes((ushort)0x7C00))));
        int head = g.Add("TXMP", "TXMPkonoko_head", SyntheticLevel.TxmpPayload(1, 1, headFormat, raw0.Add(BitConverter.GetBytes((ushort)0x001F))));
        int trma0 = AddTextures(g, "TRMAkonoko", skin, head);
        int idle = AddTram(g, raw0, "TRAMKONOKOidle1", AnimationType.Stand);
        int run = AddTram(g, raw0, "TRAMKONOKOrun", AnimationType.Run, AnimationState.RunStart);
        int recoil = AddTram(g, raw0, "TRAMKONOKOrecoil", AnimationType.HitOverlay, AnimationState.Anything,
            AnimationState.Anything, flags: AnimationFlags.Overlay);
        int core = AddTrac(g, "TRACkonoko_core", -1, (100, idle), (100, run), (100, recoil));
        AddClass(g, "ONCCkonoko_generic", body0, trma0, core, 0.95f, 1.05f);

        var raw1 = new RawBlob();
        var l = new DatFileBuilder();
        l.Add("ONLV", "ONLVTest", new PayloadWriter().At(0x08).FixedString("Test", 64).Int32(Link.Encode(1)).ToArray());
        l.Add("AKEV", "AKEVTest", new PayloadWriter().At(0x80).ToArray());
        int body1 = CharacterPayloads.AddBody(l, "TRBSguard_body");
        int guardSkin = l.Add("TXMP", "TXMPguard_skin", SyntheticLevel.TxmpPayload(1, 1, 1, raw1.Add(BitConverter.GetBytes((ushort)0x03E0))));
        int trma1 = AddTextures(l, "TRMAguard", guardSkin, guardSkin);
        int coreHere = l.AddPlaceholder("TRAC", "TRACkonoko_core");
        int tanker = l.AddPlaceholder("TRAC", "TRACTanker_animations");
        AddClass(l, "ONCCguard", body1, trma1, coreHere, 1.7f, 1.8f);
        AddClass(l, "ONCCsniper", body1, trma1, tanker, 1, 1);
        level1Extras?.Invoke(l, raw1);

        File.WriteAllBytes(Path.Combine(folder, "level0_Final.dat"), g.Build());
        File.WriteAllBytes(Path.Combine(folder, "level0_Final.raw"), raw0.ToArray());
        File.WriteAllBytes(Path.Combine(folder, "level1_Final.dat"), l.Build());
        File.WriteAllBytes(Path.Combine(folder, "level1_Final.raw"), raw1.ToArray());
    }

    /// <summary>A TRMA with <paramref name="skin"/> on every part except the head (part 10).</summary>
    private static int AddTextures(DatFileBuilder b, string name, int skin, int head)
    {
        var w = new PayloadWriter().At(0x1E).UInt16(19);
        for (int i = 0; i < 19; i++) w.Int32(Link.Encode(i == (int)Bone.Head ? head : skin));
        return b.Add("TRMA", name, w.At(0x80).ToArray());
    }

    public static byte[] ClassPayload(int bodySet, int textures, int collection, float minSize, float maxSize) =>
        new PayloadWriter().At(0xC3C).Int32(Link.Encode(bodySet)).Int32(Link.Encode(textures))
            .At(0xC60).Single(minSize).Single(maxSize)
            .At(0xC88).Int32(collection < 0 ? 0 : Link.Encode(collection)).Int32(0).At(0xCA0).ToArray();

    private static void AddClass(DatFileBuilder b, string name, int bodySet, int textures, int collection, float min, float max) =>
        b.Add("ONCC", name, ClassPayload(bodySet, textures, collection, min, max));
}
```

`tests/OniNextgen.Formats.Tests/Domain/CharacterLoaderTests.cs`:
```csharp
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Domain;

public class CharacterLoaderTests
{
    private static Character Load(GameData data, int file, string className, bool strict = true)
    {
        using var files = data.OpenFiles(file);
        var oncc = CharacterLoader.Find(files, className) ?? throw new InvalidOperationException(className);
        return CharacterLoader.Load(files, oncc, new LoadOptions { Strict = strict });
    }

    [Fact]
    public void Oncc_reads_body_textures_size_and_collection()
    {
        var b = new DatFileBuilder();
        b.Add("ONCC", "ONCCx", SyntheticCharacters.ClassPayload(1, 2, 3, 1.74f, 1.75f));
        var oncc = Oncc.Read(new InstanceRef(InstanceFile.Parse("t.dat", b.Build()), 0));
        Assert.Equal((Link.Encode(1), Link.Encode(2), Link.Encode(3)), (oncc.BodySet, oncc.BodyTextures, oncc.Animations));
        Assert.Equal((1.74f, 1.75f), (oncc.MinBodySize, oncc.MaxBodySize));
        Assert.Equal(0xCA0, oncc.Raw.Length);
    }

    [Fact]
    public void A_short_class_is_a_format_error()
    {
        var b = new DatFileBuilder();
        b.Add("ONCC", "ONCCx", new byte[0x100]);
        var ex = Assert.Throws<OniFormatException>(() => Oncc.Read(new InstanceRef(InstanceFile.Parse("t.dat", b.Build()), 0)));
        Assert.Equal("t.dat #0 ONCC @0x0: instance is 264 bytes, expected at least 0xC98", ex.Message);
    }

    [Fact]
    public void Loads_a_level0_class_with_body_textures_animations_and_idle()
    {
        using var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path);
        using var data = GameData.Open(dir.Path);

        var konoko = Load(data, 0, "konoko_generic");

        Assert.Equal("konoko_generic", konoko.ClassName);
        Assert.Equal("TRBSkonoko_body", konoko.Body.Name);
        Assert.Equal(19, konoko.Textures.Count);
        Assert.Equal("TXMPkonoko_head", konoko.TextureNames[(int)Bone.Head]);
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, konoko.Textures[(int)Bone.Head]!.Rgba);
        Assert.Equal("TXMPkonoko_skin", konoko.TextureNames[(int)Bone.Pelvis]);
        Assert.Equal(new[] { "TRAMKONOKOidle1", "TRAMKONOKOrun", "TRAMKONOKOrecoil" }, konoko.Animations.Entries.Select(e => e.Name));
        Assert.True(konoko.Animations.Entries[2].IsOverlay);
        Assert.Equal("TRAMKONOKOidle1", konoko.Idle?.Name);
        Assert.Equal(1f, konoko.BodyScale, 5);
        Assert.Empty(konoko.Issues);
        Assert.Empty(konoko.UnresolvedPlaceholders);
    }

    [Fact]
    public void A_level_copy_finds_its_collection_in_level0_and_scales_by_the_size_midpoint()
    {
        using var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path);
        using var data = GameData.Open(dir.Path);

        var guard = Load(data, 1, "guard");

        Assert.Equal("TRBSguard_body", guard.Body.Name);
        Assert.Equal("TRAMKONOKOidle1", guard.Idle?.Name);
        Assert.Equal(1.75f, guard.BodyScale, 5);
        Assert.Empty(guard.UnresolvedPlaceholders);
    }

    [Fact]
    public void An_unresolved_collection_is_counted_and_not_fatal()
    {
        using var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path);
        using var data = GameData.Open(dir.Path);

        var sniper = Load(data, 1, "sniper", strict: true);

        Assert.Same(AnimationSet.Empty, sniper.Animations);
        Assert.Null(sniper.Idle);
        Assert.Equal(new[] { "TRACTanker_animations" }, sniper.UnresolvedPlaceholders);
        Assert.Equal(Pose.Rest.Rotations, sniper.IdlePose.Rotations);
    }

    [Fact]
    public void Undecodable_texture_is_an_issue_in_lenient_mode_and_an_error_in_strict_mode()
    {
        using var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path, headFormat: 3);
        using var data = GameData.Open(dir.Path);

        var konoko = Load(data, 0, "konoko_generic", strict: false);
        Assert.Null(konoko.Textures[(int)Bone.Head]);
        Assert.Contains(konoko.Issues, i => i.Message.Contains("pixel format 3"));

        Assert.Throws<OniFormatException>(() => Load(data, 0, "konoko_generic", strict: true));
    }

    [Fact]
    public void Find_looks_in_the_level_first_then_level0()
    {
        using var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path);
        using var data = GameData.Open(dir.Path);
        using var files = data.OpenFiles(1);

        Assert.Equal(files.Level, CharacterLoader.Find(files, "guard")?.File);
        Assert.Equal(files.Globals, CharacterLoader.Find(files, "konoko_generic")?.File);
        Assert.Null(CharacterLoader.Find(files, "striker_easy_1"));
    }

    [Fact]
    public void A_shared_cache_decodes_each_body_once()
    {
        using var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path);
        using var data = GameData.Open(dir.Path);
        using var files = data.OpenFiles(1);
        var cache = new CharacterLoadCache();

        var guard = CharacterLoader.Load(files, CharacterLoader.Find(files, "guard")!.Value, cache: cache);
        var sniper = CharacterLoader.Load(files, CharacterLoader.Find(files, "sniper")!.Value, cache: cache);

        Assert.Same(guard.Body, sniper.Body);
        Assert.Same(guard.Textures[0], sniper.Textures[0]);
    }

    [Fact]
    public void The_catalog_lists_each_class_once_from_its_first_file()
    {
        using var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path);
        using var data = GameData.Open(dir.Path);

        Assert.Equal(new[] { new CharacterClassEntry("guard", 1), new CharacterClassEntry("konoko_generic", 0),
            new CharacterClassEntry("sniper", 1) }, CharacterCatalog.List(data));
    }

    [Fact]
    public void Disposing_level0_files_leaves_level0_open()
    {
        using var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path);
        using var data = GameData.Open(dir.Path);

        using (var files = data.OpenFiles(0)) Assert.Same(files.Globals, files.Level);

        Assert.Equal("TRAMKONOKOidle1", Load(data, 0, "konoko_generic").Idle?.Name);   // level0.raw is still readable
    }

    [Fact]
    public void Without_level0_raw_a_class_loads_untextured_in_its_rest_pose_in_lenient_mode()
    {
        using var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path);
        File.Delete(Path.Combine(dir.Path, "level0_Final.raw"));
        using var data = GameData.Open(dir.Path);

        var konoko = Load(data, 0, "konoko_generic", strict: false);

        Assert.All(konoko.Textures, Assert.Null);
        Assert.Null(konoko.Idle);
        Assert.Contains(konoko.Issues, i => i.Message.Contains("level0_Final.raw"));
        Assert.Equal(Pose.Rest.Rotations, konoko.IdlePose.Rotations);
        Assert.Throws<OniFormatException>(() => Load(data, 0, "konoko_generic", strict: true));
    }
}
```

- [ ] **Step 2: Run them to verify they fail**

Run: `dotnet test --filter CharacterLoaderTests`
Expected: build FAILS with `CS0246`/`CS0103`/`CS1061` errors for `Oncc`, `Character`, `CharacterLoader`, `CharacterLoadCache`, `CharacterCatalog`, `CharacterClassEntry` and `GameData.OpenFiles`.

- [ ] **Step 3: Let level0 be opened on its own**

In `src/OniNextgen.Formats/Container/LevelFiles.cs` replace `public void Dispose() => Level.Dispose();` with:
```csharp
    /// <summary>Closes the level file. Level0 (<see cref="Globals"/>) belongs to <see cref="GameData"/> and stays open.</summary>
    public void Dispose()
    {
        if (!ReferenceEquals(Level, Globals)) Level.Dispose();
    }
```
In `src/OniNextgen.Formats/Container/GameData.cs` add before `public void Dispose() => Globals.Dispose();`:
```csharp
    /// <summary>
    /// Like <see cref="OpenLevel"/>, but 0 is allowed and gives level0 on its own (Level and Globals are both level0;
    /// disposing the result leaves level0 open). Characters live in level0 in AE and in the level files in vanilla.
    /// </summary>
    public LevelFiles OpenFiles(int number) => number == 0 ? new LevelFiles(Globals, Globals) : OpenLevel(number);

```

- [ ] **Step 4: Implement the class template**

`src/OniNextgen.Formats/Templates/Oncc.cs`:
```csharp
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>
/// Character class: only the fields milestone 2 needs (docs/formats/characters.md, "Fields"). Link fields hold raw
/// links. <see cref="Raw"/> keeps the whole instance (8-byte header included) for the fields not decoded yet.
/// </summary>
public sealed record OnccRecord(int BodySet, int BodyTextures, float MinBodySize, float MaxBodySize, int Animations,
    int AimingScreens, byte[] Raw);

public static class Oncc
{
    public static readonly Tag Id = Tag.Parse("ONCC");

    /// <summary>The last real field ends here; most instances are 0xCA0 bytes with padding.</summary>
    public const int MinSize = 0xC98;

    public static OnccRecord Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        if (r.Size < MinSize) throw r.Error(0, $"instance is {r.Size} bytes, expected at least 0x{MinSize:X}");
        return new OnccRecord(
            BodySet: r.ReadInt32(0xC3C),
            BodyTextures: r.ReadInt32(0xC40),
            MinBodySize: r.ReadSingle(0xC60),
            MaxBodySize: r.ReadSingle(0xC64),
            Animations: r.ReadInt32(0xC88),
            AimingScreens: r.ReadInt32(0xC8C),
            Raw: instance.Data.ToArray());
    }
}
```

- [ ] **Step 5: Implement the character loader and catalog**

`src/OniNextgen.Formats/Domain/Character.cs`:
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// A character class ready to show: body, one texture per part, merged animations and the idle. Textures may be null
/// (missing or undecodable); Idle is null when the collection is unresolved or has no standing idle.
/// </summary>
public sealed class Character
{
    /// <summary>The class name without the ONCC prefix, e.g. konoko_generic.</summary>
    public required string ClassName { get; init; }
    public required InstanceRef Source { get; init; }
    public required Body Body { get; init; }
    public required IReadOnlyList<Texture?> Textures { get; init; }
    public required IReadOnlyList<string?> TextureNames { get; init; }
    public required AnimationSet Animations { get; init; }
    public required Animation? Idle { get; init; }

    /// <summary>Uniform scale: the midpoint of the class's body size range (spec §8.9).</summary>
    public required float BodyScale { get; init; }

    public required IReadOnlyList<LoadIssue> Issues { get; init; }
    public required IReadOnlyList<string> UnresolvedPlaceholders { get; init; }

    /// <summary>The idle at frame 0, or the rest pose when there is no idle.</summary>
    public Pose IdlePose => Idle is null ? Pose.Rest : PoseSampler.SampleFrame(Idle, 0);
}

/// <summary>Shares decoded bodies and textures between the characters of one load (many classes reuse them).</summary>
public sealed class CharacterLoadCache
{
    private readonly Dictionary<InstanceRef, Body> _bodies = new();
    private readonly Dictionary<InstanceRef, Texture> _textures = new();

    internal Body Body(LevelFiles files, InstanceRef bodySet)
    {
        if (!_bodies.TryGetValue(bodySet, out var body)) _bodies[bodySet] = body = BodyLoader.Load(files, bodySet);
        return body;
    }

    internal Texture Texture(InstanceRef texture)
    {
        if (!_textures.TryGetValue(texture, out var decoded)) _textures[texture] = decoded = TextureLoader.Load(texture);
        return decoded;
    }
}

public static class CharacterLoader
{
    public const string ClassPrefix = "ONCC";

    /// <summary>The class instance by name (without prefix): first in the level file, then in level0.</summary>
    public static InstanceRef? Find(LevelFiles files, string className)
    {
        string name = ClassPrefix + className;
        if (files.Level.TryFind(name, out int i)) return new InstanceRef(files.Level, i);
        if (files.Globals.TryFind(name, out int g)) return new InstanceRef(files.Globals, g);
        return null;
    }

    public static string ClassName(string instanceName) =>
        instanceName.StartsWith(ClassPrefix, StringComparison.Ordinal) ? instanceName[ClassPrefix.Length..] : instanceName;

    /// <summary>
    /// Builds a character. A missing body is always a format error. Undecodable textures and animation data are issues
    /// in lenient mode and errors in strict mode. Unresolved placeholders (e.g. vanilla level 18's
    /// TRACTanker_animations) are counted, never errors.
    /// </summary>
    public static Character Load(LevelFiles files, InstanceRef classInstance, LoadOptions? options = null,
        CharacterLoadCache? cache = null)
    {
        options ??= new LoadOptions();
        cache ??= new CharacterLoadCache();
        var issues = new List<LoadIssue>();
        var unresolved = new List<string>();
        var record = Oncc.Read(classInstance);
        string className = ClassName(classInstance.Descriptor.Name ?? $"#{classInstance.Index}");

        var body = cache.Body(files, Required.Link(files, classInstance, record.BodySet, "body set (TRBS)"));

        var textureList = Required.Link(files, classInstance, record.BodyTextures, "body textures (TRMA)");
        var links = Trma.Read(textureList);
        if (links.Length != Bones.Count)
            Problem(new OniFormatException(textureList.File.FileName, $"{links.Length} textures, expected {Bones.Count}",
                textureList.Index, textureList.Tag, 0x1E));
        var textures = new Texture?[Bones.Count];
        var names = new string?[Bones.Count];
        for (int i = 0; i < Math.Min(links.Length, Bones.Count); i++)
        {
            names[i] = files.LinkedDescriptor(textureList, links[i])?.Name;
            if (files.Resolve(textureList, links[i], unresolved) is not { } texture) continue;
            try
            {
                textures[i] = cache.Texture(texture);
            }
            catch (OniFormatException ex) when (!options.Strict)
            {
                issues.Add(new LoadIssue(ex.Message));
            }
        }

        var animations = AnimationSet.Empty;
        Animation? idle = null;
        if (files.Resolve(classInstance, record.Animations, unresolved) is { } collection)
        {
            try
            {
                animations = AnimationSetLoader.Load(files, collection, unresolved);
                if (animations.FindIdle() is { } entry) idle = AnimationLoader.Load(entry.Instance);
                else issues.Add(new LoadIssue($"{classInstance}: no standing idle animation in {collection.Descriptor.Name}"));
            }
            catch (OniFormatException ex) when (!options.Strict)
            {
                issues.Add(new LoadIssue(ex.Message));
            }
        }
        else if (record.Animations == 0)
        {
            issues.Add(new LoadIssue($"{classInstance}: no animation collection"));
        }

        float scale = (record.MinBodySize + record.MaxBodySize) / 2;
        if (!float.IsFinite(scale) || scale <= 0)
        {
            Problem(new OniFormatException(classInstance.File.FileName,
                $"body size range {record.MinBodySize}..{record.MaxBodySize} is not positive", classInstance.Index,
                classInstance.Tag, 0xC60));
            scale = 1;
        }

        return new Character
        {
            ClassName = className,
            Source = classInstance,
            Body = body,
            Textures = textures,
            TextureNames = names,
            Animations = animations,
            Idle = idle,
            BodyScale = scale,
            Issues = issues,
            UnresolvedPlaceholders = unresolved.Distinct().ToList(),
        };

        void Problem(OniFormatException error)
        {
            if (options.Strict) throw error;
            issues.Add(new LoadIssue(error.Message));
        }
    }
}

/// <param name="Level">The file holding the class: 0 for level0_Final, otherwise the level number.</param>
public sealed record CharacterClassEntry(string Name, int Level);

public static class CharacterCatalog
{
    /// <summary>
    /// Every character class once, by name, from the first file that has it (level0 first, then levels in order).
    /// AE keeps all classes in level0; vanilla repeats them per level.
    /// </summary>
    public static IReadOnlyList<CharacterClassEntry> List(GameData data)
    {
        var result = new List<CharacterClassEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (int n in new[] { 0 }.Concat(data.LevelNumbers))
        {
            using var opened = n == 0 ? null : InstanceFile.Open(data.FilePath(n));
            var file = opened ?? data.Globals;
            foreach (var d in file.Instances.Where(d => d.Tag == Oncc.Id && !d.IsPlaceholder && d.Name is not null))
            {
                string name = CharacterLoader.ClassName(d.Name!);
                if (seen.Add(name)) result.Add(new CharacterClassEntry(name, n));
            }
        }
        return result.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
```

- [ ] **Step 6: Run the tests**

Run: `dotnet test`
Expected: PASS (all tests).

- [ ] **Step 7: Note how classes are loaded**

In `docs/formats/characters.md`, append to the section "### Idle animation (not in ONCC)":
```markdown

Our loader (`CharacterLoader`, milestone 2) applies this rule to the merged set (`AnimationSet.FindIdle`). A class whose
collection does not resolve (vanilla level 18 `sniper_generic` → `TRACTanker_animations`) has an empty set and no idle;
it is shown in its rest pose and the name is counted as unresolved. `CharacterCatalog` lists each class name once, from
the first file that has it (level0, then levels in order): 124 classes in AE, 123 distinct names among vanilla's 566
per-level copies. The body size scale is the midpoint of 0xC60..0xC64 and applies uniformly to the whole character,
root motion included.
```

- [ ] **Step 8: Commit**

```bash
git add -A
git commit -m "Load character classes: ONCC, textures, merged animations, idle and body size" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 8: Placements: `BINA` → `OBJC` → `CHAR`, and a level's characters

Positions are floor points in raw Oni units, only the Y rotation is used and forward is (sin Y, 0, cos Y); the player
is the placement with `IsPlayer`; 952 of 974 are not present at start (spec §8.10; docs/formats/characters.md,
"BINA", "OBJC object list", "CHAR object", "Coordinates and facing").

**Files:**
- Create: `src/OniNextgen.Formats/Templates/Bina.cs`, `src/OniNextgen.Formats/Templates/Objc.cs`, `src/OniNextgen.Formats/Templates/CharObject.cs`, `src/OniNextgen.Formats/Domain/Placements.cs`
- Create: `tests/OniNextgen.Formats.Tests/Support/PlacementPayloads.cs`, `tests/OniNextgen.Formats.Tests/Domain/PlacementTests.cs`

**Interfaces:**
- Consumes: `CharacterLoader.Find/Load/ClassPrefix`, `CharacterLoadCache`, `Character`, `SyntheticCharacters.Write(..., level1Extras)` (Task 7); `GameData.OpenLevel`, `InstanceFile.TryFind`, `RawFile.Read`, `Tag` (milestone 1).
- Produces:
  - `sealed record BinaRecord(int DataSize, uint DataOffset)`, `Bina.Read(InstanceRef) → BinaRecord`, `Bina.ReadData(InstanceRef) → byte[]`, `Bina.DataTag(ReadOnlySpan<byte>) → Tag`, `Bina.Id`.
  - `sealed record ObjcObject(Tag Type, uint Id, uint EditorFlags, Vector3 Position, Vector3 Rotation, byte[] Data)` (`Data` starts at the type tag), `sealed record ObjcList(uint Version, IReadOnlyList<ObjcObject> Objects)`, `Objc.Parse(byte[] block, string context) → ObjcList`, `Objc.Id`.
  - Enums `[Flags] CharacterFlags : uint` (`IsPlayer = 0x1`, `NotInitiallyPresent = 0x4`, …), `CharacterTeam : uint`, `CharacterJob : uint`, `CharacterAlert`, `CharacterPursuit`, `CharacterLostBehavior`.
  - `sealed record CharObject(uint Id, uint EditorFlags, Vector3 Position, Vector3 Rotation, CharacterFlags Flags, string ClassName, string Name, string Weapon, string[] Scripts, int AdditionalHealth, CharacterJob Job, short PatrolPath, short CombatId, short MeleeId, short NeutralId, ushort[] Inventory, CharacterTeam Team, uint AmmoPercentage, CharacterAlert[] Alert, uint AlarmGroups, CharacterPursuit[] Pursuit, CharacterLostBehavior LostContact)`, `CharObjects.Read(ObjcObject, string context) → CharObject`, `CharObjects.Id`, `CharObjects.Size` (0x220).
  - `sealed record CharacterPlacement(uint Id, string ClassName, string Name, string Weapon, Vector3 Position, float FacingDegrees, CharacterFlags Flags, CharacterTeam Team)` with `IsPlayer`, `InitiallyPresent`, `Quaternion Facing` (about +Y, Oni space), `Vector3 Forward`, `static From(CharObject)`.
  - `PlacementLoader.CharacterBinaryName` ("BINACJBOCharacter"), `PlacementLoader.Read(InstanceFile level) → IReadOnlyList<CharacterPlacement>`.
  - `sealed class LevelCharacters` (init-only): `Placements`, `Classes` (`IReadOnlyDictionary<string, Character>` by class name), `Unresolved` (placements whose class is missing or failed), `Issues`, `UnresolvedPlaceholders`, `Character? ClassOf(CharacterPlacement)`.
  - `LevelCharactersLoader.Load(GameData data, int level, LoadOptions? options = null) → LevelCharacters` (progress 0..1 per class).
  - Test support: `sealed record CharSpec(uint Id, string ClassName, string Name, Vector3 Position, float FacingDegrees, CharacterFlags Flags = None, CharacterTeam Team = Syndicate)`, `PlacementPayloads.CharObject(CharSpec) → byte[]`, `ObjectList(params byte[][]) → byte[]`, `AddCharacters(DatFileBuilder b, RawBlob raw, params CharSpec[]) → int`.

- [ ] **Step 1: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Support/PlacementPayloads.cs`:
```csharp
using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>One synthetic CHAR object.</summary>
public sealed record CharSpec(uint Id, string ClassName, string Name, Vector3 Position, float FacingDegrees,
    CharacterFlags Flags = CharacterFlags.None, CharacterTeam Team = CharacterTeam.Syndicate);

public static class PlacementPayloads
{
    /// <summary>A CHAR object as stored after its size field (544 bytes); unlisted fields get recognisable values.</summary>
    public static byte[] CharObject(CharSpec c)
    {
        var d = new byte[CharObjects.Size];
        var s = d.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(s, CharObjects.Id.Value);
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x04..], c.Id);
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x08..], 1);
        WriteVector(s, 0x0C, c.Position);
        WriteVector(s, 0x18, new Vector3(180, c.FacingDegrees, 180));   // X and Z are editor noise
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x24..], (uint)c.Flags);
        Encoding.Latin1.GetBytes(c.ClassName).CopyTo(d, 0x28);
        Encoding.Latin1.GetBytes(c.Name).CopyTo(d, 0x68);
        Encoding.Latin1.GetBytes("w1_tap").CopyTo(d, 0x88);
        Encoding.Latin1.GetBytes("you_lose").CopyTo(d, 0xC8 + 32);          // die script
        BinaryPrimitives.WriteInt32LittleEndian(s[0x1C8..], 50);
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x1CC..], (uint)CharacterJob.Patrol);
        BinaryPrimitives.WriteInt16LittleEndian(s[0x1D0..], 4);
        BinaryPrimitives.WriteInt16LittleEndian(s[0x1D2..], -1);
        BinaryPrimitives.WriteInt16LittleEndian(s[0x1D4..], 2);
        BinaryPrimitives.WriteInt16LittleEndian(s[0x1D6..], -1);
        BinaryPrimitives.WriteUInt16LittleEndian(s[0x1D8..], 3);             // ammo use
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x1F0..], (uint)c.Team);
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x1F4..], 100);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x1FC..], (int)CharacterAlert.Low);
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x208..], 0x5);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x20C..], (int)CharacterPursuit.Look);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x21C..], (int)CharacterLostBehavior.KeepLooking);
        return d;
    }

    /// <summary>An OBJC block: tag, size, version 39, size-prefixed objects, terminator.</summary>
    public static byte[] ObjectList(params byte[][] objects)
    {
        var body = new MemoryStream();
        foreach (var o in objects)
        {
            body.Write(BitConverter.GetBytes(o.Length));
            body.Write(o);
        }
        body.Write(BitConverter.GetBytes(0));
        var block = new MemoryStream();
        block.Write(BitConverter.GetBytes(Objc.Id.Value));
        block.Write(BitConverter.GetBytes((uint)(4 + body.Length)));
        block.Write(BitConverter.GetBytes(39u));
        block.Write(body.ToArray());
        return block.ToArray();
    }

    /// <summary>Adds BINACJBOCharacter wrapping an OBJC list of the given characters (data in <paramref name="raw"/>).</summary>
    public static int AddCharacters(DatFileBuilder b, RawBlob raw, params CharSpec[] characters)
    {
        var block = ObjectList(characters.Select(CharObject).ToArray());
        return b.Add("BINA", "BINACJBOCharacter",
            new PayloadWriter().At(0x08).Int32(block.Length).UInt32(raw.Add(block)).At(0x20).ToArray());
    }

    private static void WriteVector(Span<byte> s, int at, Vector3 v)
    {
        BinaryPrimitives.WriteSingleLittleEndian(s[at..], v.X);
        BinaryPrimitives.WriteSingleLittleEndian(s[(at + 4)..], v.Y);
        BinaryPrimitives.WriteSingleLittleEndian(s[(at + 8)..], v.Z);
    }
}
```

`tests/OniNextgen.Formats.Tests/Domain/PlacementTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Domain;

public class PlacementTests
{
    private static readonly CharSpec Player = new(3860, "konoko_generic", "char_0", new Vector3(-543.22f, 159, -630.1f), 90,
        CharacterFlags.IsPlayer, CharacterTeam.Konoko);
    private static readonly CharSpec Guard = new(7364, "guard", "IntroGuard", new Vector3(10, 0, 20), 270,
        CharacterFlags.NotInitiallyPresent);
    private static readonly CharSpec Ghost = new(7400, "striker_easy_1", "ghost", new Vector3(0, 0, 0), 0,
        CharacterFlags.NotInitiallyPresent);

    [Fact]
    public void Objc_lists_objects_with_their_header_fields()
    {
        var door = new byte[0x40];
        BitConverter.GetBytes(Tag.Parse("DOOR").Value).CopyTo(door, 0);
        BitConverter.GetBytes(77u).CopyTo(door, 4);

        var list = Objc.Parse(PlacementPayloads.ObjectList(PlacementPayloads.CharObject(Player), door), "t");

        Assert.Equal(39u, list.Version);
        Assert.Equal(new[] { "CHAR", "DOOR" }, list.Objects.Select(o => o.Type.ToString()));
        Assert.Equal(new Vector3(-543.22f, 159, -630.1f), list.Objects[0].Position);
        Assert.Equal(new Vector3(180, 90, 180), list.Objects[0].Rotation);
        Assert.Equal(77u, list.Objects[1].Id);
    }

    [Fact]
    public void Malformed_object_lists_are_format_errors()
    {
        var good = PlacementPayloads.ObjectList(PlacementPayloads.CharObject(Player));
        Assert.Contains("not an OBJC", Assert.Throws<OniFormatException>(() => Objc.Parse(new byte[16], "t")).Message);
        Assert.Contains("exceeds the data", Assert.Throws<OniFormatException>(() => Objc.Parse(good[..^4], "t")).Message);
        var unterminated = good[..^4];
        BitConverter.GetBytes(unterminated.Length - 8).CopyTo(unterminated, 4);
        Assert.Contains("no terminator", Assert.Throws<OniFormatException>(() => Objc.Parse(unterminated, "t")).Message);
        var oversized = (byte[])good.Clone();
        BitConverter.GetBytes(5000).CopyTo(oversized, 0x0C);
        Assert.Contains("size 5000 does not fit", Assert.Throws<OniFormatException>(() => Objc.Parse(oversized, "t")).Message);
    }

    [Fact]
    public void Char_objects_decode_every_field()
    {
        var o = Objc.Parse(PlacementPayloads.ObjectList(PlacementPayloads.CharObject(Guard)), "t").Objects[0];

        var c = CharObjects.Read(o, "t");

        Assert.Equal((7364u, 1u), (c.Id, c.EditorFlags));
        Assert.Equal(CharacterFlags.NotInitiallyPresent, c.Flags);
        Assert.Equal(("guard", "IntroGuard", "w1_tap"), (c.ClassName, c.Name, c.Weapon));
        Assert.Equal(new[] { "", "you_lose", "", "", "", "", "", "" }, c.Scripts);
        Assert.Equal((50, CharacterJob.Patrol, (short)4), (c.AdditionalHealth, c.Job, c.PatrolPath));
        Assert.Equal(((short)-1, (short)2, (short)-1), (c.CombatId, c.MeleeId, c.NeutralId));
        Assert.Equal(new ushort[] { 3, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, c.Inventory);
        Assert.Equal((CharacterTeam.Syndicate, 100u, 5u), (c.Team, c.AmmoPercentage, c.AlarmGroups));
        Assert.Equal(new[] { CharacterAlert.Lull, CharacterAlert.Low, CharacterAlert.Lull, CharacterAlert.Lull }, c.Alert);
        Assert.Equal(CharacterPursuit.Look, c.Pursuit[0]);
        Assert.Equal(CharacterLostBehavior.KeepLooking, c.LostContact);
    }

    [Fact]
    public void Placements_keep_only_the_facing_about_Y()
    {
        var p = CharacterPlacement.From(CharObjects.Read(
            Objc.Parse(PlacementPayloads.ObjectList(PlacementPayloads.CharObject(Player)), "t").Objects[0], "t"));

        Assert.Equal(90, p.FacingDegrees);
        Assert.True(p.IsPlayer);
        Assert.True(p.InitiallyPresent);
        Assert.True(Vector3.Distance(new Vector3(1, 0, 0), p.Forward) < 1e-6f);
        var zero = p with { FacingDegrees = 0 };
        Assert.True(Vector3.Distance(Vector3.UnitZ, zero.Forward) < 1e-6f);
    }

    private static TempDir LevelWithPlacements(params CharSpec[] characters)
    {
        var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path, level1Extras: (b, raw) => PlacementPayloads.AddCharacters(b, raw, characters));
        return dir;
    }

    [Fact]
    public void PlacementLoader_reads_the_character_list_of_a_level()
    {
        using var dir = LevelWithPlacements(Player, Guard);
        using var data = GameData.Open(dir.Path);
        using var files = data.OpenLevel(1);

        var placements = PlacementLoader.Read(files.Level);

        Assert.Equal(new[] { "char_0", "IntroGuard" }, placements.Select(p => p.Name));
        Assert.False(placements[1].InitiallyPresent);
    }

    [Fact]
    public void A_level_without_characters_has_no_placements()
    {
        using var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path);
        using var data = GameData.Open(dir.Path);
        using var files = data.OpenLevel(1);
        Assert.Empty(PlacementLoader.Read(files.Level));
    }

    [Fact]
    public void Level_characters_load_each_class_once_and_count_unresolved_classes()
    {
        using var dir = LevelWithPlacements(Player, Guard, Ghost, Guard with { Id = 7365, Name = "guard2" });
        using var data = GameData.Open(dir.Path);

        var level = LevelCharactersLoader.Load(data, 1, new LoadOptions { Strict = true });

        Assert.Equal(4, level.Placements.Count);
        Assert.Equal(new[] { "guard", "konoko_generic" }, level.Classes.Keys.OrderBy(k => k));
        Assert.Equal("TRAMKONOKOidle1", level.ClassOf(level.Placements[1])?.Idle?.Name);
        Assert.Equal(new[] { "ghost" }, level.Unresolved.Select(p => p.Name));
        Assert.Equal(new[] { "ONCCstriker_easy_1" }, level.UnresolvedPlaceholders);
        Assert.Empty(level.Issues);
    }

    [Fact]
    public void A_placed_class_that_fails_to_load_is_counted_in_lenient_mode_and_fatal_in_strict_mode()
    {
        using var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path, level1Extras: (b, raw) =>
        {
            b.Add("ONCC", "ONCCbroken", new byte[0x100]);   // too short to be a class
            PlacementPayloads.AddCharacters(b, raw, Player, Guard with { Id = 7366, ClassName = "broken", Name = "bad" });
        });
        using var data = GameData.Open(dir.Path);

        var level = LevelCharactersLoader.Load(data, 1);

        Assert.Equal(new[] { "konoko_generic" }, level.Classes.Keys);
        Assert.Equal(new[] { "bad" }, level.Unresolved.Select(p => p.Name));
        Assert.Contains(level.Issues, i => i.Message.Contains("ONCC") && i.Message.Contains("expected at least 0xC98"));
        Assert.Throws<OniFormatException>(() => LevelCharactersLoader.Load(data, 1, new LoadOptions { Strict = true }));
    }
}
```

- [ ] **Step 2: Run them to verify they fail**

Run: `dotnet test --filter PlacementTests`
Expected: build FAILS with `CS0246`/`CS0103` errors for `CharacterFlags`, `CharacterTeam`, `CharObjects`, `Objc`, `CharacterPlacement`, `PlacementLoader`, `LevelCharactersLoader`.

- [ ] **Step 3: Implement the BINA and OBJC templates**

`src/OniNextgen.Formats/Templates/Bina.cs`:
```csharp
using System.Buffers.Binary;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>Binary data wrapper: size at 0x08, .raw offset at 0x0C.</summary>
public sealed record BinaRecord(int DataSize, uint DataOffset);

public static class Bina
{
    public static readonly Tag Id = Tag.Parse("BINA");

    public static BinaRecord Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        return new BinaRecord(r.ReadInt32(0x08), r.ReadUInt32(0x0C));
    }

    /// <summary>The wrapped bytes from the .raw. Their first four bytes are a tag (OBJC, ONIE, PAR3, SABD, TMBD).</summary>
    public static byte[] ReadData(InstanceRef instance)
    {
        var record = Read(instance);
        var file = instance.File.FileName;
        if (record.DataSize < 4)
            throw new OniFormatException(file, $"data size {record.DataSize} is too small", instance.Index, instance.Tag, 0x08);
        var raw = instance.File.Raw ?? throw new OniFormatException(file,
            $"binary data needs {Path.ChangeExtension(file, ".raw")}, which is missing", instance.Index, instance.Tag);
        try
        {
            return raw.Read(record.DataOffset, record.DataSize);
        }
        catch (OniFormatException ex)
        {
            throw new OniFormatException(file, $"binary data: {ex.Message}", instance.Index, instance.Tag, 0x0C, ex);
        }
    }

    /// <summary>The tag in the first four bytes of the data (a little-endian uint32, like instance tags).</summary>
    public static Tag DataTag(ReadOnlySpan<byte> data) => new(BinaryPrimitives.ReadUInt32LittleEndian(data));
}
```

`src/OniNextgen.Formats/Templates/Objc.cs`:
```csharp
using System.Buffers.Binary;
using System.Numerics;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>
/// One object of an OBJC list. <see cref="Data"/> holds the object's bytes starting at its type tag (offset 0 in the
/// tables of docs/formats/characters.md); position in raw Oni units, rotation in degrees about X, Y, Z.
/// </summary>
public sealed record ObjcObject(Tag Type, uint Id, uint EditorFlags, Vector3 Position, Vector3 Rotation, byte[] Data);

public sealed record ObjcList(uint Version, IReadOnlyList<ObjcObject> Objects);

/// <summary>Object list inside a BINA: tag, size, version, then size-prefixed objects ended by a size of 0.</summary>
public static class Objc
{
    public static readonly Tag Id = Tag.Parse("OBJC");
    public const int ObjectHeaderSize = 0x24;

    public static ObjcList Parse(byte[] block, string context)
    {
        var span = block.AsSpan();
        if (block.Length < 0x10 || Bina.DataTag(span) != Id)
            throw new OniFormatException(context, "binary data is not an OBJC object list");
        uint declared = BinaryPrimitives.ReadUInt32LittleEndian(span[4..]);
        if (declared + 8L > block.Length)
            throw new OniFormatException(context, $"OBJC size {declared} exceeds the data ({block.Length} bytes)");
        uint version = BinaryPrimitives.ReadUInt32LittleEndian(span[8..]);

        var objects = new List<ObjcObject>();
        int at = 0x0C;
        while (true)
        {
            if (at + 4 > block.Length) throw new OniFormatException(context, $"OBJC object list has no terminator (offset 0x{at:X})");
            int size = BinaryPrimitives.ReadInt32LittleEndian(span[at..]);
            if (size == 0) break;
            if (size < ObjectHeaderSize || at + 4L + size > block.Length)
                throw new OniFormatException(context, $"OBJC object at 0x{at:X}: size {size} does not fit");
            var o = span.Slice(at + 4, size);
            objects.Add(new ObjcObject(
                new Tag(BinaryPrimitives.ReadUInt32LittleEndian(o)),
                BinaryPrimitives.ReadUInt32LittleEndian(o[4..]),
                BinaryPrimitives.ReadUInt32LittleEndian(o[8..]),
                ReadVector3(o, 0x0C), ReadVector3(o, 0x18), o.ToArray()));
            at += 4 + size;
        }
        return new ObjcList(version, objects);
    }

    internal static Vector3 ReadVector3(ReadOnlySpan<byte> s, int at) => new(
        BinaryPrimitives.ReadSingleLittleEndian(s[at..]), BinaryPrimitives.ReadSingleLittleEndian(s[(at + 4)..]),
        BinaryPrimitives.ReadSingleLittleEndian(s[(at + 8)..]));
}
```

- [ ] **Step 4: Implement the CHAR object**

`src/OniNextgen.Formats/Templates/CharObject.cs`:
```csharp
using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

// Names follow OniSplit's enums (CharacterFlags, CharacterTeam, ...), with two OniSplit typos fixed
// (its "TeamBatle" is TeamBattle here, "Glanc" is Glance).

[Flags]
public enum CharacterFlags : uint
{
    None = 0,
    IsPlayer = 0x1, RandomCostume = 0x2, NotInitiallyPresent = 0x4, NonCombatant = 0x8, CanSpawnMultiple = 0x10,
    Spawned = 0x20, Unkillable = 0x40, InfiniteAmmo = 0x80, Omniscient = 0x100, HasLSI = 0x200, Boss = 0x400,
    UpgradeDifficulty = 0x800, NoAutoDrop = 0x1000,
}

public enum CharacterTeam : uint
{
    Konoko, TCTF, Syndicate, Neutral, SecurityGuard, RogueKonoko, Switzerland, SyndicateAccessory,
}

public enum CharacterJob : uint
{
    None, Idle, Guard, Patrol, TeamBattle, Combat, Melee, Alarm, Neutral, Panic,
}

public enum CharacterAlert
{
    Lull, Low, Medium, High, Combat,
}

public enum CharacterPursuit
{
    None, Forget, GoTo, Wait, Look, Move, Hunt, Glance,
}

public enum CharacterLostBehavior
{
    ReturnToJob, KeepLooking, FindAlarm,
}

/// <summary>A CHAR object (docs/formats/characters.md, "CHAR object"). Names exclude the ONCC/ONWC prefixes.</summary>
public sealed record CharObject(
    uint Id, uint EditorFlags, Vector3 Position, Vector3 Rotation, CharacterFlags Flags, string ClassName, string Name,
    string Weapon, string[] Scripts, int AdditionalHealth, CharacterJob Job, short PatrolPath, short CombatId,
    short MeleeId, short NeutralId, ushort[] Inventory, CharacterTeam Team, uint AmmoPercentage, CharacterAlert[] Alert,
    uint AlarmGroups, CharacterPursuit[] Pursuit, CharacterLostBehavior LostContact);

public static class CharObjects
{
    public static readonly Tag Id = Tag.Parse("CHAR");

    /// <summary>Bytes from the type tag to the end of the last field.</summary>
    public const int Size = 0x220;

    public static CharObject Read(ObjcObject o, string context)
    {
        if (o.Type != Id) throw new OniFormatException(context, $"object {o.Id} is a {o.Type}, expected CHAR");
        if (o.Data.Length < Size)
            throw new OniFormatException(context, $"CHAR object {o.Id} has {o.Data.Length} bytes, expected {Size}");
        var d = o.Data;
        return new CharObject(
            Id: o.Id, EditorFlags: o.EditorFlags, Position: o.Position, Rotation: o.Rotation,
            Flags: (CharacterFlags)U32(d, 0x24),
            ClassName: Text(d, 0x28, 64), Name: Text(d, 0x68, 32), Weapon: Text(d, 0x88, 64),
            Scripts: Enumerable.Range(0, 8).Select(i => Text(d, 0xC8 + i * 32, 32)).ToArray(),
            AdditionalHealth: (int)U32(d, 0x1C8), Job: (CharacterJob)U32(d, 0x1CC),
            PatrolPath: I16(d, 0x1D0), CombatId: I16(d, 0x1D2), MeleeId: I16(d, 0x1D4), NeutralId: I16(d, 0x1D6),
            Inventory: Enumerable.Range(0, 10).Select(i => (ushort)I16(d, 0x1D8 + i * 2)).ToArray(),
            Team: (CharacterTeam)U32(d, 0x1F0), AmmoPercentage: U32(d, 0x1F4),
            Alert: Enumerable.Range(0, 4).Select(i => (CharacterAlert)(int)U32(d, 0x1F8 + i * 4)).ToArray(),
            AlarmGroups: U32(d, 0x208),
            Pursuit: Enumerable.Range(0, 4).Select(i => (CharacterPursuit)(int)U32(d, 0x20C + i * 4)).ToArray(),
            LostContact: (CharacterLostBehavior)(int)U32(d, 0x21C));
    }

    private static uint U32(byte[] d, int at) => BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(at));
    private static short I16(byte[] d, int at) => BinaryPrimitives.ReadInt16LittleEndian(d.AsSpan(at));

    private static string Text(byte[] d, int at, int length)
    {
        var bytes = d.AsSpan(at, length);
        int end = bytes.IndexOf((byte)0);
        return Encoding.Latin1.GetString(end < 0 ? bytes : bytes[..end]);
    }
}
```

- [ ] **Step 5: Implement placements and level characters**

`src/OniNextgen.Formats/Domain/Placements.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// A character placed by a level (spec §8.10). Position is the floor point under the feet (raw Oni units); only the Y
/// rotation is used. Flags such as NotInitiallyPresent are kept but not acted on (scripting is milestone 5).
/// </summary>
public sealed record CharacterPlacement(uint Id, string ClassName, string Name, string Weapon, Vector3 Position,
    float FacingDegrees, CharacterFlags Flags, CharacterTeam Team)
{
    public bool IsPlayer => (Flags & CharacterFlags.IsPlayer) != 0;
    public bool InitiallyPresent => (Flags & CharacterFlags.NotInitiallyPresent) == 0;

    /// <summary>Rotation of the character frame in Oni space: about +Y by the facing, so +Z (forward) turns to <see cref="Forward"/>.</summary>
    public Quaternion Facing => Quaternion.CreateFromAxisAngle(Vector3.UnitY, FacingDegrees * MathF.PI / 180f);

    /// <summary>(sin Y, 0, cos Y) in Oni coordinates.</summary>
    public Vector3 Forward => Vector3.Transform(Vector3.UnitZ, Facing);

    public static CharacterPlacement From(CharObject c) =>
        new(c.Id, c.ClassName, c.Name, c.Weapon, c.Position, c.Rotation.Y, c.Flags, c.Team);
}

public static class PlacementLoader
{
    /// <summary>The level BINA holding the CHAR object list (its name repeats the reversed OBJC tag).</summary>
    public const string CharacterBinaryName = "BINACJBOCharacter";

    /// <summary>The CHAR objects of a level file, in file order; empty when the level has none.</summary>
    public static IReadOnlyList<CharacterPlacement> Read(InstanceFile level)
    {
        if (!level.TryFind(CharacterBinaryName, out int index)) return Array.Empty<CharacterPlacement>();
        var bina = new InstanceRef(level, index);
        string context = $"{level.FileName} #{index} {bina.Tag}";
        var list = Objc.Parse(Bina.ReadData(bina), context);
        return list.Objects.Where(o => o.Type == CharObjects.Id)
            .Select(o => CharacterPlacement.From(CharObjects.Read(o, context))).ToList();
    }
}

/// <summary>A level's placed characters with their classes loaded (idle pose ready), spec §3.4 "Characters in levels".</summary>
public sealed class LevelCharacters
{
    public required IReadOnlyList<CharacterPlacement> Placements { get; init; }

    /// <summary>Loaded classes by class name (without the ONCC prefix).</summary>
    public required IReadOnlyDictionary<string, Character> Classes { get; init; }

    /// <summary>Placements whose class resolves nowhere (vanilla level 18: two striker_easy_1) or failed to load.</summary>
    public required IReadOnlyList<CharacterPlacement> Unresolved { get; init; }

    public required IReadOnlyList<LoadIssue> Issues { get; init; }
    public required IReadOnlyList<string> UnresolvedPlaceholders { get; init; }

    public Character? ClassOf(CharacterPlacement placement) => Classes.GetValueOrDefault(placement.ClassName);
}

public static class LevelCharactersLoader
{
    /// <summary>
    /// Reads the level's CHAR placements and loads each distinct class once (level file first, then level0).
    /// Strict mode throws on format errors; unresolved classes are always counted, never errors.
    /// </summary>
    public static LevelCharacters Load(GameData data, int level, LoadOptions? options = null)
    {
        options ??= new LoadOptions();
        using var files = data.OpenLevel(level);
        var placements = PlacementLoader.Read(files.Level);
        var classes = new Dictionary<string, Character>(StringComparer.Ordinal);
        var failed = new HashSet<string>(StringComparer.Ordinal);
        var issues = new List<LoadIssue>();
        var unresolved = new List<string>();
        var cache = new CharacterLoadCache();
        var names = placements.Select(p => p.ClassName).Distinct().ToList();
        for (int i = 0; i < names.Count; i++)
        {
            string name = names[i];
            if (CharacterLoader.Find(files, name) is not { } oncc)
            {
                failed.Add(name);
                unresolved.Add(CharacterLoader.ClassPrefix + name);
            }
            else
            {
                try
                {
                    var character = CharacterLoader.Load(files, oncc, options, cache);
                    classes[name] = character;
                    issues.AddRange(character.Issues);
                    unresolved.AddRange(character.UnresolvedPlaceholders);
                }
                catch (OniFormatException ex) when (!options.Strict)
                {
                    failed.Add(name);
                    issues.Add(new LoadIssue(ex.Message));
                }
            }
            options.Progress?.Invoke((i + 1f) / names.Count);
        }

        return new LevelCharacters
        {
            Placements = placements,
            Classes = classes,
            Unresolved = placements.Where(p => failed.Contains(p.ClassName)).ToList(),
            Issues = issues,
            UnresolvedPlaceholders = unresolved.Distinct().ToList(),
        };
    }
}
```

- [ ] **Step 6: Run the tests**

Run: `dotnet test`
Expected: PASS (all tests).

- [ ] **Step 7: Commit**

```bash
git add -A
git commit -m "Read level character placements from BINA/OBJC/CHAR and load their classes" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 9: `onitool` character commands and `info` for the new tags

`chars`, `anims <class>`, `export-char <class> <outDir> [--anim NAME] [--frame N] [--level N]` (idle frame 0 by
default, spec §8.3), and readable `info` for `VCRA`, `IDXA`, `M3GM`, `TRBS`, `TRCM`, `TRGA`, `TRTA`, `TRIA`, `TRMA`,
`TRAM`, `TRAC`, `ONCC` and `BINA` (spec §3.3).

**Files:**
- Create: `src/OniNextgen.Formats/Export/CharacterObjWriter.cs`
- Modify (replace): `src/OniNextgen.Tools/Cli.cs`
- Create: `tests/OniNextgen.Formats.Tests/Tools/CharacterCliTests.cs`

**Interfaces:**
- Consumes: everything from Tasks 2–8 (`CharacterCatalog`, `CharacterLoader`, `AnimationLoader`, `PoseSampler`, `Pose`, the template readers, `CharObjects`, `Objc`, `Bina`, `PartMeshBuilder.StripStart`); `PngWriter`, `FileNames.Safe`, `OniSpace` (milestone 1).
- Produces:
  - `CharacterObjWriter.Write(Character character, Pose pose, string outDir) → int` (triangles written; files `<class>.obj`, `<class>.mtl`, `textures/NN_<texture>.png`; engine units with the body scale, Oni (counter-clockwise) winding).
  - CLI commands as in `Cli.Usage`; `UsageException` for unknown classes/animations, bad `--frame`/`--level`. Class commands use `CharacterCatalog` (first file) unless `--level N` is given; output names the file the class came from (`ONCC` instance's file).

- [ ] **Step 1: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Tools/CharacterCliTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Tools;

namespace OniNextgen.Formats.Tests.Tools;

public class CharacterCliTests
{
    private static string Run(TempDir dir, params string[] args)
    {
        var output = new StringWriter();
        Assert.Equal(0, Cli.Run(new[] { "--data", dir.Path }.Concat(args).ToArray(), output));
        return output.ToString();
    }

    private static TempDir Synthetic()
    {
        var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path, level1Extras: (b, raw) => PlacementPayloads.AddCharacters(b, raw,
            new CharSpec(3860, "konoko_generic", "char_0", new Vector3(1, 2, 3), 90, CharacterFlags.IsPlayer)));
        return dir;
    }

    [Fact]
    public void Chars_lists_every_class_with_its_counts()
    {
        using var dir = Synthetic();
        var text = Run(dir, "chars");
        Assert.Matches(@"konoko_generic +level0_Final.dat +body TRBSkonoko_body \(38 triangles\), textures 19/19, animations 3, idle KONOKOidle1, scale 1", text);
        Assert.Matches(@"guard +level1_Final.dat .* idle KONOKOidle1, scale 1.75", text);
        Assert.Matches(@"sniper .*animations 0, idle \(none\), scale 1, unresolved 1", text);
        Assert.Contains("3 classes", text);
    }

    [Fact]
    public void Anims_lists_the_merged_set_and_marks_the_idle()
    {
        using var dir = Synthetic();
        var text = Run(dir, "anims", "konoko_generic");
        Assert.Contains("konoko_generic (level0_Final.dat): 3 animations from TRACkonoko_core", text);
        Assert.Matches(@"\* KONOKOidle1 +3 frames  Stand +Standing -> Standing", text);
        Assert.Matches(@"KONOKOrecoil .*overlay", text);
    }

    [Fact]
    public void Export_char_writes_the_idle_pose_by_default()
    {
        using var dir = Synthetic();
        var outDir = Path.Combine(dir.Path, "out");

        var text = Run(dir, "export-char", "konoko_generic", outDir);

        Assert.Contains("wrote konoko_generic.obj (38 triangles, KONOKOidle1 frame 0)", text);
        var obj = File.ReadAllLines(Path.Combine(outDir, "konoko_generic.obj"));
        Assert.Equal(76, obj.Count(l => l.StartsWith("v ")));
        Assert.Equal(38, obj.Count(l => l.StartsWith("f ")));
        Assert.Equal(19, File.ReadAllLines(Path.Combine(outDir, "konoko_generic.mtl")).Count(l => l.StartsWith("newmtl")));
        Assert.Equal(2, Directory.GetFiles(Path.Combine(outDir, "textures"), "*.png").Length);
    }

    [Fact]
    public void Export_char_takes_an_animation_and_frame()
    {
        using var dir = Synthetic();
        var text = Run(dir, "export-char", "guard", Path.Combine(dir.Path, "out"), "--anim", "KONOKOrun", "--frame", "2");
        Assert.Contains("KONOKOrun frame 2", text);
    }

    [Fact]
    public void Unknown_classes_animations_and_frames_are_usage_errors()
    {
        using var dir = Synthetic();
        var outDir = Path.Combine(dir.Path, "out");
        Assert.Contains("no character class 'nobody'", Assert.Throws<UsageException>(() => Run(dir, "anims", "nobody")).Message);
        Assert.Contains("no animation 'dance'", Assert.Throws<UsageException>(() =>
            Run(dir, "export-char", "konoko_generic", outDir, "--anim", "dance")).Message);
        Assert.Contains("frames 0..2", Assert.Throws<UsageException>(() =>
            Run(dir, "export-char", "konoko_generic", outDir, "--frame", "3")).Message);
        Assert.Contains("--frame needs a number", Assert.Throws<UsageException>(() =>
            Run(dir, "export-char", "konoko_generic", outDir, "--frame", "x")).Message);
    }

    [Fact]
    public void Info_reads_the_character_templates()
    {
        using var dir = Synthetic();
        Assert.Contains("3 frames at 60 fps, key size 6, type Stand", Run(dir, "info", "0", "TRAMKONOKOidle1"));
        Assert.Contains("parent (none), 3 entries", Run(dir, "info", "0", "TRACkonoko_core"));
        Assert.Contains("body size 0.95..1.05", Run(dir, "info", "0", "ONCCkonoko_generic"));
        Assert.Contains("#137 (unnamed)", Run(dir, "info", "0", "TRBSkonoko_body"));   // slot 4: the complete TRCM
        var bina = Run(dir, "info", "1", "BINACJBOCharacter");
        Assert.Contains("data tag OBJC", bina);
        Assert.Contains("CHAR 1", bina);
        Assert.Contains("#3860 konoko_generic 'char_0'", bina);
    }

    [Fact]
    public void A_class_without_an_idle_exports_its_rest_pose()
    {
        using var dir = Synthetic();
        var text = Run(dir, "export-char", "sniper", Path.Combine(dir.Path, "out"));
        Assert.Contains("rest pose: no idle", text);
    }

    [Fact]
    public void Level_option_picks_a_level_copy_and_falls_back_to_level0()
    {
        using var dir = Synthetic();
        Assert.Contains("konoko_generic (level0_Final.dat)", Run(dir, "anims", "konoko_generic", "--level", "1"));
        Assert.Contains("guard (level1_Final.dat)", Run(dir, "anims", "guard", "--level", "1"));
        Assert.Contains("no character class 'guard' in level 0",
            Assert.Throws<UsageException>(() => Run(dir, "anims", "guard", "--level", "0")).Message);
    }
}
```

- [ ] **Step 2: Run them to verify they fail**

Run: `dotnet test --filter CharacterCliTests`
Expected: FAIL. The tests compile, but every test throws `UsageException` ("invalid level 'konoko_generic'", "unknown command 'chars'", …) or misses the new `info` output.

- [ ] **Step 3: Implement the OBJ export of a posed character**

`src/OniNextgen.Formats/Export/CharacterObjWriter.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;

namespace OniNextgen.Formats.Export;

/// <summary>Writes a posed character as Wavefront OBJ + MTL with PNG textures (engine units, Oni winding).</summary>
public static class CharacterObjWriter
{
    /// <summary>Writes &lt;class&gt;.obj, &lt;class&gt;.mtl and textures/*.png to <paramref name="outDir"/>; returns the triangle count.</summary>
    public static int Write(Character character, Pose pose, string outDir)
    {
        Directory.CreateDirectory(Path.Combine(outDir, "textures"));
        string baseName = FileNames.Safe(character.ClassName);
        using var obj = new StreamWriter(Path.Combine(outDir, baseName + ".obj"));
        using var mtl = new StreamWriter(Path.Combine(outDir, baseName + ".mtl"));
        obj.WriteLine($"# {character.ClassName} ({character.Body.Name})");
        obj.WriteLine($"mtllib {baseName}.mtl");

        var world = pose.World(character.Body);
        var writtenTextures = new Dictionary<Texture, string>();
        int vertexBase = 1, triangles = 0;
        foreach (var part in character.Body.Parts)
        {
            string material = $"part{part.Index:D2}_{part.Name}";
            mtl.WriteLine($"newmtl {material}");
            if (character.Textures[part.Index] is { } texture)
            {
                if (!writtenTextures.TryGetValue(texture, out var file))
                {
                    file = $"textures/{writtenTextures.Count:D2}_{FileNames.Safe(texture.Name ?? material)}.png";
                    using (var png = File.Create(Path.Combine(outDir, file)))
                        PngWriter.Write(png, texture.Width, texture.Height, texture.Rgba);
                    writtenTextures[texture] = file;
                }
                mtl.WriteLine($"map_Kd {file}");
            }

            var mesh = part.Mesh;
            var transform = world[part.Index];
            obj.WriteLine($"o {part.Name}");
            obj.WriteLine($"usemtl {material}");
            foreach (var p in mesh.Positions)
            {
                var v = OniSpace.ToEngine(transform.Apply(p) * character.BodyScale);
                obj.WriteLine(FormattableString.Invariant($"v {v.X} {v.Y} {v.Z}"));
            }
            foreach (var t in mesh.Uvs)
            {
                var uv = OniSpace.ToEngineUv(t);
                obj.WriteLine(FormattableString.Invariant($"vt {uv.X} {1 - uv.Y}"));
            }
            foreach (var n in mesh.Normals)
            {
                var d = OniSpace.ToEngineDirection(Vector3.Transform(n, transform.Rotation));
                obj.WriteLine(FormattableString.Invariant($"vn {d.X} {d.Y} {d.Z}"));
            }
            for (int i = 0; i < mesh.Triangles.Length; i += 3)
            {
                int a = mesh.Triangles[i] + vertexBase, b = mesh.Triangles[i + 1] + vertexBase, c = mesh.Triangles[i + 2] + vertexBase;
                // OBJ front faces are counter-clockwise like Oni's; mirroring would reverse them.
                if (OniSpace.MirrorZ) (b, c) = (c, b);
                obj.WriteLine($"f {a}/{a}/{a} {b}/{b}/{b} {c}/{c}/{c}");
            }
            vertexBase += mesh.Positions.Length;
            triangles += mesh.TriangleCount;
        }
        return triangles;
    }
}
```

- [ ] **Step 4: Implement the commands**

Replace `src/OniNextgen.Tools/Cli.cs` with:
```csharp
using System.Text;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Export;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Tools;

public sealed class UsageException(string message) : Exception(message);

public static class Cli
{
    public const string Usage = """
        usage: onitool [--data <folder>] <command> [args]
          list <level> [--tag TAG]          instance counts per tag, or the instances of one tag
          info <level> <index|name>         parsed fields of one instance (#index or full name)
          dump <level> <index|name>         hex dump of one instance (offsets include the 8-byte header)
          export-textures <level> <outDir>  the level's environment textures as PNG
          export-obj <level> <outDir>       the level's geometry as OBJ + MTL + PNG
          chars                             character classes with body, texture and animation counts
          anims <class> [--level N]         the class's animations, merged through its collection's parents
          export-char <class> <outDir> [--anim NAME] [--frame N] [--level N]
                                            the posed character as OBJ + MTL + PNG (default: idle, frame 0)
        <level> is a level number; 0 means level0_Final (shared data; list/info/dump only).
        <class> is a class name without the ONCC prefix (e.g. konoko_generic). Classes are taken from the first file
        that has them (level0, then levels in order); --level N uses level N's copy instead (vanilla).
        --data defaults to the ONI_DATA environment variable.
        """;

    public static int Run(string[] args, TextWriter output)
    {
        var rest = args.ToList();
        string? folder = TakeOption(rest, "--data") ?? Environment.GetEnvironmentVariable("ONI_DATA");
        string? tag = TakeOption(rest, "--tag");
        string? anim = TakeOption(rest, "--anim");
        int? frame = ParseOptionalInt(TakeOption(rest, "--frame"), "--frame");
        int? classLevel = ParseOptionalInt(TakeOption(rest, "--level"), "--level");
        if (rest.Count < 1) throw new UsageException("missing command");
        if (string.IsNullOrWhiteSpace(folder)) throw new UsageException("no data folder: pass --data or set ONI_DATA");

        if (rest[0] is "chars" or "anims" or "export-char")
        {
            using var classes = GameData.Open(GameData.ResolveFolder(folder));
            if (classLevel is int l && l != 0 && !classes.LevelNumbers.Contains(l))
                throw new UsageException($"no level {l}; available: 0, {string.Join(", ", classes.LevelNumbers)}");
            switch (rest[0])
            {
                case "chars": Chars(classes, output); break;
                case "anims": Anims(classes, Arg(rest, 1, "<class>"), classLevel, output); break;
                default: ExportChar(classes, Arg(rest, 1, "<class>"), Arg(rest, 2, "<outDir>"), classLevel, anim, frame, output); break;
            }
            return 0;
        }

        if (rest.Count < 2) throw new UsageException("missing level");
        if (!int.TryParse(rest[1], out int level)) throw new UsageException($"invalid level '{rest[1]}'");

        using var data = GameData.Open(GameData.ResolveFolder(folder));
        if (level != 0 && !data.LevelNumbers.Contains(level))
            throw new UsageException($"no level {level}; available: 0, {string.Join(", ", data.LevelNumbers)}");

        switch (rest[0])
        {
            case "list": WithFile(data, level, file => List(file, tag, output)); break;
            case "info": WithFile(data, level, file => Info(file, Arg(rest, 2, "<index|name>"), output)); break;
            case "dump": WithFile(data, level, file => Dump(file, Arg(rest, 2, "<index|name>"), output)); break;
            case "export-textures": ExportTextures(data, RequireLevel(level), Arg(rest, 2, "<outDir>"), output); break;
            case "export-obj": ExportObj(data, RequireLevel(level), Arg(rest, 2, "<outDir>"), output); break;
            default: throw new UsageException($"unknown command '{rest[0]}'");
        }
        return 0;
    }

    private static void List(InstanceFile file, string? tag, TextWriter output)
    {
        if (tag is null)
        {
            foreach (var group in file.Instances.GroupBy(d => d.Tag).OrderBy(g => g.Key.ToString(), StringComparer.Ordinal))
            {
                int placeholders = group.Count(d => d.IsPlaceholder);
                output.WriteLine($"{group.Key} {group.Count() - placeholders,7}"
                                 + (placeholders > 0 ? $" (+{placeholders} placeholders)" : ""));
            }
            output.WriteLine($"{file.Instances.Count} instances in {file.FileName}");
            return;
        }

        var wanted = Tag.Parse(tag);
        foreach (var d in file.Instances.Where(d => d.Tag == wanted))
            output.WriteLine($"#{d.Index,-6} {d.Tag} {d.Size,9} {(d.IsPlaceholder ? "placeholder" : ""),-11} {d.Name}");
    }

    private static void Info(InstanceFile file, string which, TextWriter output)
    {
        var instance = Find(file, which);
        var d = instance.Descriptor;
        output.WriteLine($"{file.FileName} #{d.Index} {d.Tag} {d.Name ?? "(unnamed)"} size {d.Size} flags 0x{(uint)d.Flags:X}");
        if (d.IsPlaceholder)
        {
            output.WriteLine("placeholder: resolved by name (level, then level0) at load time");
            return;
        }

        switch (d.Tag.ToString())
        {
            case "TXMP": output.WriteLine(Txmp.Read(instance)); break;
            case "AKEV": output.WriteLine(Akev.Read(instance)); break;
            case "ONLV": output.WriteLine(Onlv.Read(instance)); break;
            case "PNTA": Preview(Pnta.Read(instance), output); break;
            case "TXCA": Preview(Txca.Read(instance), output); break;
            case "TXMA": Preview(Txma.Read(instance).Select(l => l == 0 ? "link 0x00000000 -> (none)" : $"link 0x{l:X8} -> #{(uint)l >> 8}").ToArray(), output); break;
            case "AGQR": Preview(Agqr.Read(instance), output); break;
            case "AGQG": Preview(Agqg.Read(instance), output); break;
            case "VCRA": Preview(Vcra.Read(instance), output); break;
            case "IDXA": Preview(Idxa.Read(instance).Select(e => e >= PartMeshBuilder.StripStart ? $"start {e & ~PartMeshBuilder.StripStart}" : $"{e}").ToArray(), output); break;
            case "M3GM": output.WriteLine(M3gm.Read(instance)); break;
            case "TRBS": Preview(Trbs.Read(instance).Select(l => LinkText(file, l)).ToArray(), output); break;
            case "TRCM": output.WriteLine(Trcm.Read(instance)); break;
            case "TRGA": Preview(Trga.Read(instance).Select(l => LinkText(file, l)).ToArray(), output); break;
            case "TRMA": Preview(Trma.Read(instance).Select(l => LinkText(file, l)).ToArray(), output); break;
            case "TRTA": Preview(Trta.Read(instance), output); break;
            case "TRIA": Preview(Tria.Read(instance), output); break;
            case "TRAM": TramInfo(instance, output); break;
            case "TRAC": TracInfo(instance, output); break;
            case "ONCC": OnccInfo(instance, output); break;
            case "BINA": BinaInfo(instance, output); break;
            default: output.WriteLine($"(no parser for {d.Tag} yet; use dump)"); break;
        }
    }

    private static void TramInfo(InstanceRef instance, TextWriter output)
    {
        var r = Tram.Read(instance);
        var h = r.Header;
        var file = instance.File;
        output.WriteLine($"{h.FrameCount} frames at {h.FrameRate} fps, key size {h.KeySize}, type {h.Type} (aiming {h.AimingType}), " +
                         $"{h.FromState} -> {h.ToState}, varient {h.Varient}, flags {h.Flags}");
        output.WriteLine($"used bones {h.UsedBones}, replaced bones {h.ReplacedBones}, final rotation {h.FinalRotation}, " +
                         $"direction {h.Direction}, vocalization {h.Vocalization}, first level {h.FirstLevel}");
        output.WriteLine($"atomic {h.AtomicStart}..{h.AtomicEnd}, invulnerable {h.InvulnerableStart}..{h.InvulnerableEnd}, " +
                         $"pauses hard {h.HardPause} soft {h.SoftPause}, interpolation end {h.EndInterpolation} max {h.MaxInterpolation}, " +
                         $"action frame {h.ActionFrame}, impact '{h.ImpactParticle}'");
        output.WriteLine($"direct animations: {string.Join(", ", h.DirectAnimations.Select(l => LinkText(file, l)))}");
        output.WriteLine($"heights {(r.Heights is null ? "none (RealWorld)" : r.Heights.Length.ToString())}, velocities {r.Velocities.Length}, " +
                         $"keys per bone {string.Join(" ", r.Tracks.Select(t => t.Length))}");
        output.WriteLine($"attacks {r.Attacks.Length}, self-damage {r.SelfDamage.Length}, motion blur {r.MotionBlur.Length}, " +
                         $"shortcuts {r.Shortcuts.Length}, throw {(r.Throw is null ? "no" : "yes")}, footsteps {r.Footsteps.Length}, " +
                         $"particles {r.Particles.Length}, sounds {r.Sounds.Length}, extents {r.Extents.Length}");
        foreach (var a in r.Attacks) output.WriteLine($"  {a}");
        foreach (var s in r.Shortcuts) output.WriteLine($"  {s}");
        if (r.Throw is { } t) output.WriteLine($"  {t}");
    }

    private static void TracInfo(InstanceRef instance, TextWriter output)
    {
        var trac = Trac.Read(instance);
        output.WriteLine($"parent {LinkText(instance.File, trac.Parent)}, {trac.Entries.Length} entries");
        Preview(trac.Entries.Select(e => $"weight {e.Weight,4} {LinkText(instance.File, e.Animation)}").ToArray(), output);
    }

    private static void OnccInfo(InstanceRef instance, TextWriter output)
    {
        var oncc = Oncc.Read(instance);
        var file = instance.File;
        output.WriteLine($"body set {LinkText(file, oncc.BodySet)}, textures {LinkText(file, oncc.BodyTextures)}");
        output.WriteLine($"animations {LinkText(file, oncc.Animations)}, aiming screens {LinkText(file, oncc.AimingScreens)}");
        output.WriteLine($"body size {oncc.MinBodySize}..{oncc.MaxBodySize} (scale {(oncc.MinBodySize + oncc.MaxBodySize) / 2})");
        output.WriteLine($"({oncc.Raw.Length} bytes; other fields are not decoded yet, see docs/formats/characters.md)");
    }

    private static void BinaInfo(InstanceRef instance, TextWriter output)
    {
        var bina = Bina.Read(instance);
        var bytes = Bina.ReadData(instance);
        var tag = Bina.DataTag(bytes);
        output.WriteLine($"{bina.DataSize} bytes at .raw 0x{bina.DataOffset:X}, data tag {tag}");
        if (tag != Objc.Id) return;
        var list = Objc.Parse(bytes, instance.ToString());
        output.WriteLine($"OBJC version {list.Version}, {list.Objects.Count} objects: " +
                         string.Join(", ", list.Objects.GroupBy(o => o.Type.ToString()).Select(g => $"{g.Key} {g.Count()}")));
        var placements = list.Objects.Where(o => o.Type == CharObjects.Id)
            .Select(o => CharacterPlacement.From(CharObjects.Read(o, instance.ToString()))).ToList();
        static string Describe(CharacterPlacement p) =>
            $"#{p.Id} {p.ClassName} '{p.Name}' at {p.Position} facing {p.FacingDegrees} {p.Flags}";
        output.WriteLine("present at start:");
        foreach (var p in placements.Where(p => p.InitiallyPresent)) output.WriteLine($"  {Describe(p)}");
        Preview(placements.Select(Describe).ToArray(), output);
    }

    private static string LinkText(InstanceFile file, int link)
    {
        if (link == 0) return "(none)";
        int index = (int)((uint)link >> 8);
        return index < file.Instances.Count ? $"#{index} {file.Instances[index].Name ?? "(unnamed)"}" : $"#{index} (out of range)";
    }

    private static void Chars(GameData data, TextWriter output)
    {
        var entries = CharacterCatalog.List(data);
        foreach (var group in entries.GroupBy(e => e.Level))
        {
            using var files = data.OpenFiles(group.Key);
            var cache = new CharacterLoadCache();
            foreach (var entry in group)
            {
                var c = CharacterLoader.Load(files, CharacterLoader.Find(files, entry.Name)!.Value, cache: cache);
                output.WriteLine($"{c.ClassName,-28} {c.Source.File.FileName,-18} body {c.Body.Name} ({c.Body.TriangleCount} triangles), " +
                                 $"textures {c.Textures.Count(t => t is not null)}/{c.Textures.Count}, " +
                                 $"animations {c.Animations.Entries.Count}, idle {ShortName(c.Idle?.Name)}, scale {c.BodyScale:0.###}" +
                                 (c.UnresolvedPlaceholders.Count > 0 ? $", unresolved {c.UnresolvedPlaceholders.Count}" : ""));
            }
        }
        output.WriteLine($"{entries.Count} classes");
    }

    private static void Anims(GameData data, string className, int? level, TextWriter output)
    {
        using var files = OpenClass(data, className, level, out var oncc);
        var c = CharacterLoader.Load(files, oncc);
        output.WriteLine($"{c.ClassName} ({c.Source.File.FileName}): {c.Animations.Entries.Count} animations from " +
                         string.Join(" > ", c.Animations.Collections));
        foreach (var e in c.Animations.Entries)
            output.WriteLine($"{(e.Name == c.Idle?.Name ? "*" : " ")} {e.ShortName,-32} {e.Header.FrameCount,4} frames  " +
                             $"{e.Type,-20} {e.FromState} -> {e.ToState}" +
                             (e.Varient == AnimationVarient.None ? "" : $"  [{e.Varient}]") +
                             (e.IsOverlay ? "  overlay" : "") + $"  weight {e.Weight}" + (e.Depth > 0 ? $"  from {e.Collection}" : ""));
        if (c.UnresolvedPlaceholders.Count > 0)
            output.WriteLine($"unresolved: {string.Join(", ", c.UnresolvedPlaceholders)}");
    }

    private static void ExportChar(GameData data, string className, string outDir, int? level, string? anim, int? frame,
        TextWriter output)
    {
        using var files = OpenClass(data, className, level, out var oncc);
        var c = CharacterLoader.Load(files, oncc);
        Animation? animation = c.Idle;
        if (anim is not null)
        {
            var entry = c.Animations.Find(anim)
                        ?? throw new UsageException($"no animation '{anim}' in {c.ClassName}; see 'onitool anims {c.ClassName}'");
            animation = AnimationLoader.Load(entry.Instance);
        }
        int at = frame ?? 0;
        if (animation is not null && (at < 0 || at >= animation.FrameCount))
            throw new UsageException($"frame {at} out of range: {ShortName(animation.Name)} has frames 0..{animation.FrameCount - 1}");
        var pose = animation is null ? Pose.Rest : PoseSampler.SampleFrame(animation, at, loop: false);
        int triangles = CharacterObjWriter.Write(c, pose, outDir);
        output.WriteLine($"wrote {FileNames.Safe(c.ClassName)}.obj ({triangles} triangles, " +
                         (animation is null ? "rest pose: no idle" : $"{ShortName(animation.Name)} frame {at}") + $") to {outDir}");
    }

    private static LevelFiles OpenClass(GameData data, string className, int? level, out InstanceRef oncc)
    {
        int file = level ?? CharacterCatalog.List(data).FirstOrDefault(e => e.Name == className)?.Level
            ?? throw new UsageException($"no character class '{className}'; see 'onitool chars'");
        var files = data.OpenFiles(file);
        if (CharacterLoader.Find(files, className) is { } found)
        {
            oncc = found;
            return files;
        }
        files.Dispose();
        throw new UsageException($"no character class '{className}' in level {file} or level0");
    }

    private static string ShortName(string? name) =>
        name is null ? "(none)" : name.StartsWith("TRAM", StringComparison.Ordinal) ? name[4..] : name;

    private static int? ParseOptionalInt(string? text, string option) =>
        text is null ? null
        : int.TryParse(text, out int value) ? value
        : throw new UsageException($"{option} needs a number, got '{text}'");

    private static void Dump(InstanceFile file, string which, TextWriter output)
    {
        var instance = Find(file, which);
        var data = instance.Data;
        output.WriteLine($"{instance} ({data.Length} bytes)");
        for (int offset = 0; offset < data.Length; offset += 16)
        {
            var line = new StringBuilder($"{offset:X4}:");
            for (int i = offset; i < Math.Min(offset + 16, data.Length); i++)
            {
                if ((i - offset) % 4 == 0) line.Append(' ');
                line.Append(data[i].ToString("x2"));
            }
            output.WriteLine(line);
        }
    }

    private static void ExportTextures(GameData data, int level, string outDir, TextWriter output)
    {
        var loaded = LevelLoader.Load(data, level);
        Directory.CreateDirectory(outDir);
        int written = 0;
        for (int i = 0; i < loaded.Textures.Count; i++)
        {
            if (loaded.Textures[i] is not { } texture) continue;
            using var stream = File.Create(Path.Combine(outDir, $"{i:D3}_{FileNames.Safe(texture.Name ?? "unnamed")}.png"));
            PngWriter.Write(stream, texture.Width, texture.Height, texture.Rgba);
            written++;
        }
        output.WriteLine($"wrote {written} of {loaded.Textures.Count} textures to {outDir}");
        ReportIssues(loaded, output);
    }

    private static void ExportObj(GameData data, int level, string outDir, TextWriter output)
    {
        var loaded = LevelLoader.Load(data, level);
        ObjWriter.Write(loaded, outDir);
        output.WriteLine($"wrote level{level}.obj ({loaded.Geometry.TriangleCount} triangles) to {outDir}");
        ReportIssues(loaded, output);
    }

    private static void ReportIssues(Level level, TextWriter output)
    {
        foreach (var issue in level.Issues) output.WriteLine($"issue: {issue.Message}");
        if (level.UnresolvedPlaceholders.Count > 0)
            output.WriteLine($"unresolved placeholders: {string.Join(", ", level.UnresolvedPlaceholders)}");
    }

    private static void Preview<T>(T[] items, TextWriter output)
    {
        output.WriteLine($"{items.Length} elements");
        foreach (var item in items.Take(8)) output.WriteLine($"  {item}");
        if (items.Length > 8) output.WriteLine("  ...");
    }

    private static InstanceRef Find(InstanceFile file, string which)
    {
        if (int.TryParse(which.TrimStart('#'), out int index))
            return index >= 0 && index < file.Instances.Count
                ? new InstanceRef(file, index)
                : throw new UsageException($"no instance #{index} in {file.FileName}");
        var match = file.Instances.FirstOrDefault(d => d.Name == which)
                    ?? throw new UsageException($"no instance named '{which}' in {file.FileName}");
        return new InstanceRef(file, match.Index);
    }

    private static void WithFile(GameData data, int level, Action<InstanceFile> action)
    {
        if (level == 0)
        {
            action(data.Globals);
            return;
        }
        using var files = data.OpenLevel(level);
        action(files.Level);
    }

    private static int RequireLevel(int level) =>
        level > 0 ? level : throw new UsageException("exports need a level number above 0");

    private static string Arg(List<string> args, int index, string name) =>
        index < args.Count ? args[index] : throw new UsageException($"missing {name}");

    private static string? TakeOption(List<string> args, string name)
    {
        int i = args.IndexOf(name);
        if (i < 0) return null;
        if (i + 1 >= args.Count) throw new UsageException($"{name} needs a value");
        var value = args[i + 1];
        args.RemoveRange(i, 2);
        return value;
    }
}
```

- [ ] **Step 5: Run the tests**

Run: `dotnet test`
Expected: PASS (all tests, including milestone 1's `CliTests`).

- [ ] **Step 6: Try it on your data**

```bash
dotnet run --project src/OniNextgen.Tools -- --data "$ONI_DATA_AE" chars | tail -2
dotnet run --project src/OniNextgen.Tools -- --data "$ONI_DATA_AE" anims konoko_generic | head -3
dotnet run --project src/OniNextgen.Tools -- --data "$ONI_DATA_AE" export-char konoko_generic out/konoko
dotnet run --project src/OniNextgen.Tools -- --data "$ONI_DATA_AE" info 0 TRAMKONCOMpunch_heavy | head -6
dotnet run --project src/OniNextgen.Tools -- --data "$ONI_DATA_VANILLA" chars | tail -1
```
Expected: `124 classes`; `konoko_generic (level0_Final.dat): 569 animations from TRACkonoko_animations > TRACkonokolev1_animations > TRACkonokocore_animations`; `wrote konoko_generic.obj (3294 triangles, KONOKOidle1 frame 0) to out/konoko` (`out/` is git-ignored; open the OBJ in Blender or Preview to see a standing Konoko); `80 frames at 60 fps, key size 6, type Punch (aiming Punch), None -> Standing, varient Combat, flags Attack, Atomic, DontAim`; `123 classes`.

- [ ] **Step 7: Commit**

```bash
git add -A
git commit -m "Add onitool chars, anims and export-char; info for the character templates" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 10: Real-data tests: smoke, snapshot and OniSplit differentials

Done-when 1–3 and 6 against the user's data (spec §5, §8.2, §8.11, §8.14). Every comparison tolerance comes from
docs/formats/animations.md "Measured agreement", bodies.md "OniSplit DAE" and characters.md "OniSplit quirks".

**Files:**
- Create: `tests/OniNextgen.Formats.Tests/Support/OniSplitXml.cs`, `FlatComparison.cs`, `TramXmlProjection.cs`, `OniSplitCollada.cs`, `ExpectedMissing.cs`
- Create: `tests/OniNextgen.Formats.Tests/RealDataTests/OniSplitBodyTests.cs`, `OniSplitAnimationTests.cs`, `OniSplitSampledFrameTests.cs`, `OniSplitCharacterTests.cs`
- Modify (replace): `tests/OniNextgen.Formats.Tests/RealDataTests/SmokeTests.cs`, `tests/OniNextgen.Formats.Tests/RealDataTests/SnapshotTests.cs`, `scripts/make-reference.sh`
- Regenerate: `tests/OniNextgen.Formats.Tests/Snapshots/real-data.txt`
- Modify: `docs/formats/characters.md`, `docs/formats/bodies.md`, `docs/formats/animations.md`

**Interfaces:**
- Consumes: all domain and template APIs of Tasks 2–8; `RealData`, `[RealDataFact]`, `GameData`, `LevelLoader` (milestone 1).
- Produces (test support only):
  - `OniSplitXml.FileFor(string folder, string instanceName) → string`, `Root(string path) → XElement`, `Flatten(XElement root, ISet<string> containers) → Dictionary<string, List<string>>`, `Floats(string) → float[]`, `Text(float) → string`, `Names<T>(T flags) → string`.
  - `FlatComparison.Differences(ours, theirs, Func<string, float?> tolerance, Func<string, bool> isFlagList) → IEnumerable<string>`.
  - `TramXmlProjection.Containers`, `Project(TramRecord, InstanceFile) → Dictionary<string, List<string>>`, `Tolerance(string path) → float?`, `IsFlagList(string path) → bool`.
  - `OniSplitCollada.Load(string path)`, `Array(string id) → float[]?`, `Nodes() → IReadOnlyDictionary<string, (Vector3 Translate, string? Parent)>`, `Corners(string node) → List<(Vector3 Position, Vector3 Normal, Vector2 TexCoord)>`.
  - `ExpectedMissing.CollectionAnimations` (9 TRAM names), `ExpectedMissing.VanillaSniperCollection`, `ExpectedMissing.VanillaLevel18Class`.
  - `OniSplitSampledFrameTests.Sampled` (the five per-frame animations).

- [ ] **Step 1: Extend the reference export script**

Replace `scripts/make-reference.sh` with (the commands are the ones recorded in docs/formats/bodies.md, animations.md and characters.md; the per-frame samples use `TRBSkonoko_body_high.oni` as the body in both sets):
```bash
#!/usr/bin/env bash
# Exports OniSplit reference data used by the real-data tests:
#   $ONI_REFERENCE/<ae|vanilla>/<levelN_Final>/tga/*.tga   every named texture of every file
#   $ONI_REFERENCE/<ae|vanilla>/level1_Final/xml/*.xml      all instances of level 1 (AKEV geometry etc.)
#   $ONI_REFERENCE/<ae|vanilla>/level0_Final/xml/*.xml      all instances of level0 (TRAM, TRAC, ONCC, TRMA, ...)
#   $ONI_REFERENCE/ae/level0_Final/dae/*.dae                every AE body and class as Collada (konoko_body_high.dae)
#   $ONI_REFERENCE/<ae|vanilla>/level0_Final/animdae/       five Konoko animations sampled per frame (Collada + XML)
#   $ONI_REFERENCE/<ae|vanilla>/levelN_Final/xml-chars/     BINACJBOCharacter.xml plus the level's ONCC/TRMA XML
# Output must stay OUTSIDE the repository. Needs mono and OniSplit.exe (ships with AE in AE/Tools).
set -euo pipefail
: "${ONI_DATA_AE:?set ONI_DATA_AE to the AE GameDataFolder}"
: "${ONI_DATA_VANILLA:?set ONI_DATA_VANILLA to the vanilla GameDataFolder}"
: "${ONI_REFERENCE:?set ONI_REFERENCE to an output folder outside the repo}"
: "${ONISPLIT:?set ONISPLIT to the path of OniSplit.exe}"

export_set() {
  local set="$1" src="$2"
  for dat in "$src"/level*_Final.dat; do
    local name out
    name="$(basename "$dat" .dat)"
    out="$ONI_REFERENCE/$set/$name/tga"
    rm -rf "$out" && mkdir -p "$out"
    echo "[$set] $name: textures"
    mono "$ONISPLIT" -extract:tga "$out" "$dat" > /dev/null
  done
  local xml="$ONI_REFERENCE/$set/level1_Final/xml"
  rm -rf "$xml" && mkdir -p "$xml"
  echo "[$set] level1_Final: xml"
  mono "$ONISPLIT" -extract:xml "$xml" "$src/level1_Final.dat" > /dev/null
}

# Milestone 2: characters and animations (commands from docs/formats/bodies.md, animations.md, characters.md).
# $3 is the file holding TRBSkonoko_body_high, the body the per-frame samples are posed on (vanilla level0 has none).
export_characters() {
  local set="$1" src="$2" bodyfile="$3"
  local base="$ONI_REFERENCE/$set/level0_Final"
  rm -rf "$base/xml" && mkdir -p "$base/xml"
  echo "[$set] level0_Final: xml"
  mono "$ONISPLIT" -extract:xml "$base/xml" "$src/level0_Final.dat" > /dev/null
  if [ "$set" = ae ]; then
    rm -rf "$base/dae" && mkdir -p "$base/dae"
    echo "[$set] level0_Final: dae"
    mono "$ONISPLIT" -extract:dae "$base/dae" "$src/level0_Final.dat" > /dev/null
  fi

  local oni="$base/oni" animdae="$base/animdae"
  rm -rf "$oni" "$animdae" && mkdir -p "$oni" "$animdae"
  echo "[$set] level0_Final: per-frame animation samples"
  mono "$ONISPLIT" -export:TRBSkonoko_body_high "$oni" "$bodyfile" > /dev/null
  for anim in KONOKOidle1 KONOKOrun_lt KONCOMpunch_heavy KONCOMthrow_fw_p KONCOMdraw_rif; do
    mono "$ONISPLIT" -export:"TRAM$anim" "$oni" "$src/level0_Final.dat" > /dev/null
    mono "$ONISPLIT" -extract:xml "$animdae" -anim-body:"$oni/TRBSkonoko_body_high.oni" "$oni/TRAM$anim.oni" > /dev/null
  done

  local tmp="$ONI_REFERENCE/$set/.xml-tmp"
  for dat in "$src"/level*_Final.dat; do
    local name out
    name="$(basename "$dat" .dat)"
    [ "$name" = level0_Final ] && continue
    out="$ONI_REFERENCE/$set/$name/xml-chars"
    rm -rf "$out" "$tmp" && mkdir -p "$out" "$tmp"
    echo "[$set] $name: characters"
    mono "$ONISPLIT" -extract:xml "$tmp" "$dat" > /dev/null
    find "$tmp" -maxdepth 1 \( -name 'BINACJBOCharacter.xml' -o -name 'ONCC*.xml' -o -name 'TRMA*.xml' \) -exec cp {} "$out" \;
  done
  rm -rf "$tmp"
}

export_set ae "$ONI_DATA_AE"
export_set vanilla "$ONI_DATA_VANILLA"
export_characters ae "$ONI_DATA_AE" "$ONI_DATA_AE/level0_Final.dat"
export_characters vanilla "$ONI_DATA_VANILLA" "$ONI_DATA_VANILLA/level1_Final.dat"
echo "done: $ONI_REFERENCE"
```
Run: `bash -n scripts/make-reference.sh && echo ok`
Expected: `ok`.

Then make sure the reference data exists. The format survey already produced it; check:
```bash
ls "$ONI_REFERENCE"/ae/level0_Final/animdae/TRAMKONOKOidle1.dae "$ONI_REFERENCE"/vanilla/level0_Final/animdae/TRAMKONCOMdraw_rif.dae \
   "$ONI_REFERENCE"/ae/level0_Final/dae/konoko_body_high.dae "$ONI_REFERENCE"/vanilla/level18_Final/xml-chars/BINACJBOCharacter.xml \
   "$ONI_REFERENCE"/vanilla/level0_Final/xml/TRAMKONOKOidle1.xml
```
Expected: all five paths listed. If any is missing, run `scripts/make-reference.sh` (it rewrites every reference folder; allow 10–20 minutes) and check again.

- [ ] **Step 2: Write the comparison helpers**

`tests/OniNextgen.Formats.Tests/Support/OniSplitXml.cs`:
```csharp
using System.Globalization;
using System.Xml.Linq;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Reads OniSplit XML exports (outside the repo) as flat path → values lists for comparison.</summary>
public static class OniSplitXml
{
    /// <summary>The XML file OniSplit writes for an instance name ('/' is percent-encoded).</summary>
    public static string FileFor(string folder, string instanceName) =>
        Path.Combine(folder, instanceName.Replace("/", "%2F") + ".xml");

    /// <summary>The first element under &lt;Oni&gt; (e.g. &lt;Animation&gt;, &lt;TRAC&gt;, &lt;ONCC&gt;).</summary>
    public static XElement Root(string path) => XDocument.Load(path).Root!.Elements().First();

    /// <summary>
    /// Every leaf element under <paramref name="root"/>, as "/Parent/Child" paths mapped to their trimmed texts in document
    /// order. Empty leaves whose path is in <paramref name="containers"/> (empty lists such as &lt;Sounds /&gt;) are skipped.
    /// </summary>
    public static Dictionary<string, List<string>> Flatten(XElement root, ISet<string> containers)
    {
        var result = new Dictionary<string, List<string>>();
        Walk(root, "");
        return result;

        void Walk(XElement element, string path)
        {
            foreach (var child in element.Elements())
            {
                string p = path + "/" + child.Name.LocalName;
                if (child.HasElements)
                {
                    Walk(child, p);
                    continue;
                }
                string text = child.Value.Trim();
                if (text.Length == 0 && containers.Contains(p)) continue;
                if (!result.TryGetValue(p, out var list)) result[p] = list = new List<string>();
                list.Add(text);
            }
        }
    }

    public static float[] Floats(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture)).ToArray();

    /// <summary>Formats a float the way the comparison reads it back (round-trip, invariant culture).</summary>
    public static string Text(float value) => value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>Space-separated flag names (OniSplit style) of a [Flags] enum value; empty for 0.</summary>
    public static string Names<T>(T value) where T : struct, Enum =>
        Convert.ToUInt64(value) == 0 ? "" : string.Join(" ", value.ToString().Split(", "));
}
```

`tests/OniNextgen.Formats.Tests/Support/FlatComparison.cs`:
```csharp
using System.Globalization;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Compares two path → values maps (ours vs OniSplit's) and describes every difference.</summary>
public static class FlatComparison
{
    /// <param name="tolerance">Allowed difference for numeric paths (relative to max(1, |value|)); null compares text exactly.</param>
    /// <param name="isFlagList">Paths whose values are space-separated names compared as sets.</param>
    public static IEnumerable<string> Differences(Dictionary<string, List<string>> ours, Dictionary<string, List<string>> theirs,
        Func<string, float?> tolerance, Func<string, bool> isFlagList)
    {
        foreach (string path in ours.Keys.Union(theirs.Keys).OrderBy(p => p, StringComparer.Ordinal))
        {
            var a = ours.GetValueOrDefault(path) ?? new List<string>();
            var b = theirs.GetValueOrDefault(path) ?? new List<string>();
            if (a.Count != b.Count)
            {
                yield return $"{path}: {a.Count} values, OniSplit {b.Count}";
                continue;
            }
            for (int i = 0; i < a.Count; i++)
                if (!Same(a[i], b[i], tolerance(path), isFlagList(path)))
                {
                    yield return $"{path}[{i}]: ours '{a[i]}', OniSplit '{b[i]}'";
                    break;
                }
        }
    }

    private static bool Same(string ours, string theirs, float? tolerance, bool flags)
    {
        if (flags)
            return ours.Split(' ', StringSplitOptions.RemoveEmptyEntries).OrderBy(x => x, StringComparer.Ordinal)
                .SequenceEqual(theirs.Split(' ', StringSplitOptions.RemoveEmptyEntries).OrderBy(x => x, StringComparer.Ordinal));
        if (tolerance is not float tol) return ours == theirs;
        var x = Numbers(ours);
        var y = Numbers(theirs);
        return x is not null && y is not null && x.Length == y.Length
               && x.Zip(y).All(p => Math.Abs(p.First - p.Second) <= tol * Math.Max(1, Math.Abs(p.Second)));
    }

    private static double[]? Numbers(string text)
    {
        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var result = new double[parts.Length];
        for (int i = 0; i < parts.Length; i++)
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out result[i])) return null;
        return result;
    }
}
```

`tests/OniNextgen.Formats.Tests/Support/TramXmlProjection.cs`:
```csharp
using System.Globalization;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// Renders a decoded TRAM in the shape of OniSplit's XML (&lt;Animation&gt;) as path → values, so the two can be compared
/// value by value (docs/formats/animations.md, "OniSplit XML").
/// </summary>
public static class TramXmlProjection
{
    /// <summary>XML lists that OniSplit writes as an empty element when they have no entries.</summary>
    public static readonly ISet<string> Containers = new HashSet<string>
    {
        "/Lookup/Shortcuts", "/Particles", "/MotionBlur", "/Footsteps", "/Sounds", "/Heights", "/ThrowSource",
        "/SelfDamage", "/Attacks/Attack/Extents",
    };

    public static Dictionary<string, List<string>> Project(TramRecord r, InstanceFile file)
    {
        var h = r.Header;
        var map = new Dictionary<string, List<string>>();
        void Add(string path, string value)
        {
            if (!map.TryGetValue(path, out var list)) map[path] = list = new List<string>();
            list.Add(value);
        }
        string I(int v) => v.ToString(CultureInfo.InvariantCulture);
        string F(float v) => OniSplitXml.Text(v);

        Add("/Lookup/Type", h.Type.ToString());
        Add("/Lookup/AimingType", h.AimingType.ToString());
        Add("/Lookup/FromState", h.FromState.ToString());
        Add("/Lookup/ToState", h.ToState.ToString());
        Add("/Lookup/Varient", OniSplitXml.Names(h.Varient));
        Add("/Lookup/FirstLevel", I(h.FirstLevel));
        foreach (var s in r.Shortcuts)
        {
            Add("/Lookup/Shortcuts/Shortcut/FromState", s.FromState.ToString());
            Add("/Lookup/Shortcuts/Shortcut/Length", I(s.Length));
            Add("/Lookup/Shortcuts/Shortcut/ReplaceAtomic", s.ReplaceAtomic ? "yes" : "no");
        }
        Add("/Flags", OniSplitXml.Names(h.Flags));
        Add("/Atomic/Start", I(h.AtomicStart));
        Add("/Atomic/End", I(h.AtomicEnd));
        Add("/Invulnerable/Start", I(h.InvulnerableStart));
        Add("/Invulnerable/End", I(h.InvulnerableEnd));
        Add("/Overlay/UsedBones", OniSplitXml.Names(h.UsedBones));
        Add("/Overlay/ReplacedBones", OniSplitXml.Names(h.ReplacedBones));
        foreach (int link in h.DirectAnimations) Add("/DirectAnimations/Link", LinkName(file, link));
        Add("/Pause/Hard", I(h.HardPause));
        Add("/Pause/Soft", I(h.SoftPause));
        Add("/Interpolation/End", I(h.EndInterpolation));
        Add("/Interpolation/Max", I(h.MaxInterpolation));
        Add("/FinalRotation", F(h.FinalRotation * 180f / MathF.PI));
        Add("/Direction", h.Direction.ToString());
        Add("/Vocalization", I(h.Vocalization));
        Add("/ActionFrame", I(h.ActionFrame));
        Add("/Impact", h.ImpactParticle);
        foreach (var p in r.Particles)
        {
            Add("/Particles/Particle/Start", I(p.Start));
            Add("/Particles/Particle/End", I(p.End));
            Add("/Particles/Particle/Bone", p.Bone.ToString());
            Add("/Particles/Particle/Name", p.Name);
        }
        foreach (var b in r.MotionBlur)
        {
            Add("/MotionBlur/MotionBlur/Bones", OniSplitXml.Names(b.Bones));
            Add("/MotionBlur/MotionBlur/Start", I(b.Start));
            Add("/MotionBlur/MotionBlur/End", I(b.End));
            Add("/MotionBlur/MotionBlur/Lifetime", I(b.Lifetime));
            Add("/MotionBlur/MotionBlur/Alpha", I(b.Alpha));
            Add("/MotionBlur/MotionBlur/Interval", I(b.Interval));
        }
        foreach (var f in r.Footsteps)
        {
            Add("/Footsteps/Footstep/Frame", I(f.Frame));
            Add("/Footsteps/Footstep/Type", OniSplitXml.Names(f.Type));
        }
        foreach (var s in r.Sounds)
        {
            Add("/Sounds/Sound/Name", s.Name);
            Add("/Sounds/Sound/Start", I(s.Frame));
        }
        foreach (float height in r.Heights ?? Array.Empty<float>()) Add("/Heights/Height", F(height));
        foreach (var v in r.Velocities) Add("/Velocities/Velocity", $"{F(v.X)} {F(v.Y)}");
        foreach (var track in r.Tracks)
            for (int k = 0; k < track.Length; k++)
            {
                // OniSplit writes each key with the interval to the next key, and 1 for the last key.
                int interval = k + 1 < track.Length ? track[k + 1].Frame - track[k].Frame : 1;
                if (h.KeySize == Tram.EulerKeySize)
                    Add("/Rotations/Bone/EKey", $"{interval} {F(track[k].X)} {F(track[k].Y)} {F(track[k].Z)}");
                else
                    Add("/Rotations/Bone/QKey", $"{interval} {F(track[k].X)} {F(track[k].Y)} {F(track[k].Z)} {F(track[k].W)}");
            }
        Add("/PositionOffset/X", F(r.Positions[0].X));
        Add("/PositionOffset/Z", F(r.Positions[0].Z));
        foreach (var p in r.Positions)
        {
            Add("/Positions/Position/Height", F(p.Height));
            Add("/Positions/Position/YOffset", F(p.YOffset));
        }
        if (r.Throw is { } t)
        {
            Add("/ThrowSource/TargetAdjustment/Position", $"{F(t.Position.X)} {F(t.Position.Y)} {F(t.Position.Z)}");
            Add("/ThrowSource/TargetAdjustment/Angle", F(t.Angle));
            Add("/ThrowSource/Distance", F(t.Distance));
            Add("/ThrowSource/TargetType", t.TargetType.ToString());
        }
        foreach (var d in r.SelfDamage)
        {
            Add("/SelfDamage/Damage/Points", I(d.Damage));
            Add("/SelfDamage/Damage/Frame", I(d.Frame));
        }
        foreach (var a in r.Attacks)
        {
            Add("/Attacks/Attack/Start", I(a.Start));
            Add("/Attacks/Attack/End", I(a.End));
            Add("/Attacks/Attack/Bones", OniSplitXml.Names(a.Bones));
            Add("/Attacks/Attack/Flags", OniSplitXml.Names(a.Flags));
            Add("/Attacks/Attack/Knockback", F(a.Knockback));
            Add("/Attacks/Attack/HitPoints", I(a.Damage));
            Add("/Attacks/Attack/HitType", a.HitType.ToString());
            Add("/Attacks/Attack/HitLength", I(a.HitLength));
            Add("/Attacks/Attack/StunLength", I(a.StunLength));
            Add("/Attacks/Attack/StaggerLength", I(a.StaggerLength));
            // OniSplit nests the extents of frames start..end (clipped to the last frame) under each attack.
            foreach (var e in r.Extents.Where(e => e.Frame >= a.Start && e.Frame <= Math.Min(a.End, h.FrameCount - 1)))
            {
                Add("/Attacks/Attack/Extents/Extent/Angle", F(e.Angle));
                Add("/Attacks/Attack/Extents/Extent/Length", F(e.Length));
                Add("/Attacks/Attack/Extents/Extent/MinY", F(e.MinY));
                Add("/Attacks/Attack/Extents/Extent/MaxY", F(e.MaxY));
            }
        }
        if (r.Attacks.Length > 0)
            foreach (float length in h.AttackRing) Add("/AttackRing/Length", F(length));
        return map;
    }

    /// <summary>Allowed difference per path (docs/formats/animations.md, "Measured agreement"); null = exact text.</summary>
    public static float? Tolerance(string path) => path switch
    {
        "/Rotations/Bone/EKey" => 1e-4f,
        "/Rotations/Bone/QKey" => 1e-6f,
        "/Heights/Height" or "/Velocities/Velocity" => 1e-5f,
        "/Attacks/Attack/Extents/Extent/MinY" or "/Attacks/Attack/Extents/Extent/MaxY" => 0.01f,
        _ when path.StartsWith("/Positions/", StringComparison.Ordinal) || path.StartsWith("/PositionOffset/", StringComparison.Ordinal)
               || path.StartsWith("/Attacks/Attack/Extents/", StringComparison.Ordinal) => 1e-4f,
        "/FinalRotation" or "/AttackRing/Length" or "/Attacks/Attack/Knockback" or "/ThrowSource/TargetAdjustment/Position"
            or "/ThrowSource/TargetAdjustment/Angle" or "/ThrowSource/Distance" => 1e-5f,
        _ => null,
    };

    /// <summary>Paths whose values are space-separated flag names (compared as sets).</summary>
    public static bool IsFlagList(string path) => path is "/Flags" or "/Lookup/Varient" or "/Overlay/UsedBones"
        or "/Overlay/ReplacedBones" or "/MotionBlur/MotionBlur/Bones" or "/Footsteps/Footstep/Type"
        or "/Attacks/Attack/Bones" or "/Attacks/Attack/Flags";

    private static string LinkName(InstanceFile file, int link)
    {
        if (link == 0) return "";
        return file.Instances[(int)((uint)link >> 8)].Name ?? "";
    }
}
```

`tests/OniNextgen.Formats.Tests/Support/OniSplitCollada.cs`:
```csharp
using System.Numerics;
using System.Xml.Linq;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Reads the parts of OniSplit's Collada (.dae) exports that the differential tests compare.</summary>
public sealed class OniSplitCollada
{
    private static readonly XNamespace Ns = "http://www.collada.org/2005/11/COLLADASchema";
    private readonly XDocument _doc;
    private readonly Dictionary<string, float[]> _arrays;

    private OniSplitCollada(XDocument doc)
    {
        _doc = doc;
        _arrays = doc.Descendants(Ns + "float_array")
            .ToDictionary(e => (string)e.Attribute("id")!, e => OniSplitXml.Floats(e.Value));
    }

    public static OniSplitCollada Load(string path) => new(XDocument.Load(path));

    /// <summary>A float_array by id, or null.</summary>
    public float[]? Array(string id) => _arrays.GetValueOrDefault(id);

    /// <summary>Each node id with its translate and the id of the node it is nested in (null at the top).</summary>
    public IReadOnlyDictionary<string, (Vector3 Translate, string? Parent)> Nodes() =>
        _doc.Descendants(Ns + "node").ToDictionary(n => (string)n.Attribute("id")!, n =>
        {
            var t = OniSplitXml.Floats(n.Element(Ns + "translate")!.Value);
            return (new Vector3(t[0], t[1], t[2]), (string?)n.Parent!.Attribute("id") is { } p && n.Parent.Name == Ns + "node" ? p : null);
        });

    /// <summary>
    /// The triangles of geometry "&lt;node&gt;_geometry" as corner values (position, normal, texcoord), in file order.
    /// Texcoords are as written by OniSplit, i.e. (u, 1 − v) of the data.
    /// </summary>
    public List<(Vector3 Position, Vector3 Normal, Vector2 TexCoord)> Corners(string node)
    {
        float[] p = Array($"{node}_position_array")!, n = Array($"{node}_normal_array")!, t = Array($"{node}_texcoord_array")!;
        var triangles = _doc.Descendants(Ns + "geometry").Single(g => (string)g.Attribute("id")! == $"{node}_geometry")
            .Descendants(Ns + "triangles").Single();
        var inputs = triangles.Elements(Ns + "input").ToDictionary(i => (string)i.Attribute("semantic")!, i => (int)i.Attribute("offset")!);
        int stride = inputs.Values.Max() + 1;
        var indices = triangles.Element(Ns + "p")!.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
        var result = new List<(Vector3, Vector3, Vector2)>();
        for (int c = 0; c < indices.Length; c += stride)
        {
            int vi = indices[c + inputs["VERTEX"]], ni = indices[c + inputs["NORMAL"]], ti = indices[c + inputs["TEXCOORD"]];
            result.Add((new Vector3(p[3 * vi], p[3 * vi + 1], p[3 * vi + 2]), new Vector3(n[3 * ni], n[3 * ni + 1], n[3 * ni + 2]),
                new Vector2(t[2 * ti], t[2 * ti + 1])));
        }
        return result;
    }
}
```

`tests/OniNextgen.Formats.Tests/Support/ExpectedMissing.cs`:
```csharp
namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// Names that resolve nowhere in the shipped data (spec §8.2, docs/formats/characters.md and animations.md). Real-data
/// tests accept exactly these as unresolved and nothing else.
/// </summary>
public static class ExpectedMissing
{
    /// <summary>TRAM placeholders listed in character collections that exist in no file (both data sets).</summary>
    public static readonly IReadOnlySet<string> CollectionAnimations = new HashSet<string>
    {
        "TRAMKONPISrecoil_stand", "TRAMKONCOMpunch_low_thw_tgt", "TRAMKONCOMcrouch_block1", "TRAMKONCOMthrow_rev",
        "TRAMKONRIFturn_right", "TRAMKONOKOlev18_ZomStand", "TRAMKONOKOcorner_hide", "TRAMKONPIScorner_hide",
        "TRAMNINRIFturn_right",
    };

    /// <summary>Vanilla level 18: ONCCsniper_generic's collection.</summary>
    public const string VanillaSniperCollection = "TRACTanker_animations";

    /// <summary>Vanilla level 18: the class of two placements (AE renamed them CopfemA1/CopfemA2).</summary>
    public const string VanillaLevel18Class = "striker_easy_1";
}
```

- [ ] **Step 3: Write the differential tests**

`tests/OniNextgen.Formats.Tests/RealDataTests/OniSplitBodyTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

public class OniSplitBodyTests
{
    /// <summary>
    /// Konoko's highest-detail body against OniSplit's Collada: AE level0 konoko_body_high.dae, and vanilla level1's
    /// TRBSkonoko_body_high_TRCM&lt;index&gt;.dae (named after the TRCM in slot 4, so the file name also checks the slot).
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Konoko_body_matches_OniSplit_dae()
    {
        var failures = new List<string>();
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var files = data.OpenFiles(set == "ae" ? 0 : 1);
            files.Level.TryFind("TRBSkonoko_body_high", out int index);
            var trbs = new InstanceRef(files.Level, index);
            var body = BodyLoader.Load(files, trbs);
            int trcm = (int)((uint)Trbs.Read(trbs)[BodyLoader.DetailSlot] >> 8);
            string dae = set == "ae"
                ? Path.Combine(RealData.Reference!, "ae", "level0_Final", "dae", "konoko_body_high.dae")
                : Path.Combine(RealData.Reference!, "vanilla", "level1_Final", "xml", $"TRBSkonoko_body_high_TRCM{trcm}.dae");
            var collada = OniSplitCollada.Load(dae);
            var nodes = collada.Nodes();

            foreach (var part in body.Parts)
            {
                var (translate, parent) = nodes[part.Name];
                if (Vector3.Distance(translate, part.Offset) > 2e-6f)
                    failures.Add($"{set} {part.Name}: offset {part.Offset} vs {translate}");
                string? ourParent = part.Parent < 0 ? null : body.Parts[part.Parent].Name;
                if (parent != ourParent) failures.Add($"{set} {part.Name}: parent {ourParent} vs {parent}");

                var corners = collada.Corners(part.Name);
                var mesh = part.Mesh;
                if (corners.Count != mesh.Triangles.Length)
                {
                    failures.Add($"{set} {part.Name}: {mesh.TriangleCount} triangles vs {corners.Count / 3}");
                    continue;
                }
                for (int t = 0; t < mesh.TriangleCount; t++)
                {
                    // Same triangle and winding; OniSplit may start a flipped triangle at another corner.
                    bool same = Enumerable.Range(0, 3).Any(r => Enumerable.Range(0, 3).All(k =>
                        Matches(mesh, mesh.Triangles[3 * t + (k + r) % 3], corners[3 * t + k])));
                    if (!same)
                    {
                        failures.Add($"{set} {part.Name} triangle {t}: ours " +
                                     string.Join(" ", Enumerable.Range(0, 3).Select(k => mesh.Positions[mesh.Triangles[3 * t + k]])) +
                                     ", OniSplit " + string.Join(" ", Enumerable.Range(0, 3).Select(k => corners[3 * t + k].Position)));
                        break;
                    }
                }
            }
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(30))}");
    }

    /// <summary>Position and normal within 1e-4 (spec §5), texcoord (u, 1 − v) within 0.005 (docs/formats/bodies.md).</summary>
    private static bool Matches(PartMesh mesh, int v, (Vector3 Position, Vector3 Normal, Vector2 TexCoord) corner) =>
        Vector3.Distance(corner.Position, mesh.Positions[v]) <= 1e-4f
        && Vector3.Distance(corner.Normal, mesh.Normals[v]) <= 1e-4f
        && Vector2.Distance(corner.TexCoord, new Vector2(mesh.Uvs[v].X, 1 - mesh.Uvs[v].Y)) <= 0.005f;
}
```

`tests/OniNextgen.Formats.Tests/RealDataTests/OniSplitAnimationTests.cs`:
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

public class OniSplitAnimationTests
{
    /// <summary>The files with OniSplit XML exports of every TRAM and TRAC: (set, level number, xml folder).</summary>
    private static IEnumerable<(string Set, GameData Data, InstanceFile File, string Xml)> ExportedFiles(List<IDisposable> open)
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            var data = GameData.Open(folder);
            open.Add(data);
            foreach (int n in set == "ae" ? new[] { 0 } : new[] { 0, 1 })
            {
                var file = n == 0 ? data.Globals : InstanceFile.Open(data.FilePath(n));
                if (n != 0) open.Add(file);
                yield return (set, data, file, Path.Combine(RealData.Reference!, set, $"level{n}_Final", "xml"));
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Every_TRAM_matches_OniSplit_xml()
    {
        var failures = new List<string>();
        var open = new List<IDisposable>();
        int compared = 0;
        try
        {
            foreach (var (set, _, file, xml) in ExportedFiles(open))
                foreach (var d in file.Instances.Where(d => d.Tag == Tram.Id && !d.IsPlaceholder))
                {
                    var path = OniSplitXml.FileFor(xml, d.Name!);
                    if (!File.Exists(path))
                    {
                        failures.Add($"{set} {file.FileName} {d.Name}: no reference file");
                        continue;
                    }
                    var ours = TramXmlProjection.Project(Tram.Read(new InstanceRef(file, d.Index)), file);
                    var theirs = OniSplitXml.Flatten(OniSplitXml.Root(path), TramXmlProjection.Containers);
                    failures.AddRange(FlatComparison.Differences(ours, theirs, TramXmlProjection.Tolerance, TramXmlProjection.IsFlagList)
                        .Select(f => $"{set} {file.FileName} {d.Name} {f}"));
                    compared++;
                }
        }
        finally
        {
            open.ForEach(o => o.Dispose());
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(40))}");
        Assert.True(compared > 4_500, $"only {compared} TRAMs compared");
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Every_TRAC_matches_OniSplit_xml()
    {
        var failures = new List<string>();
        var open = new List<IDisposable>();
        int compared = 0;
        try
        {
            foreach (var (set, _, file, xml) in ExportedFiles(open))
                foreach (var d in file.Instances.Where(d => d.Tag == Trac.Id && !d.IsPlaceholder))
                {
                    var root = OniSplitXml.Root(OniSplitXml.FileFor(xml, d.Name!));
                    var trac = Trac.Read(new InstanceRef(file, d.Index));
                    string Name(int link) => link == 0 ? "" : file.Instances[(int)((uint)link >> 8)].Name ?? "";
                    var ours = new[] { Name(trac.Parent) }.Concat(trac.Entries.Select(e => $"{e.Weight} {Name(e.Animation)}"));
                    var theirs = new[] { root.Element("ParentCollection")!.Value.Trim() }.Concat(
                        root.Element("Animations")!.Elements().Select(e =>
                            $"{e.Element("Weight")!.Value.Trim()} {e.Element("Animation")!.Value.Trim()}"));
                    if (!ours.SequenceEqual(theirs)) failures.Add($"{set} {file.FileName} {d.Name}: entries differ");
                    compared++;
                }
        }
        finally
        {
            open.ForEach(o => o.Dispose());
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(40))}");
        Assert.True(compared >= 23, $"only {compared} TRACs compared");
    }
}
```

`tests/OniNextgen.Formats.Tests/RealDataTests/OniSplitSampledFrameTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

public class OniSplitSampledFrameTests
{
    /// <summary>The animations exported per frame by scripts/make-reference.sh (docs/formats/animations.md).</summary>
    public static readonly string[] Sampled = { "KONOKOidle1", "KONOKOrun_lt", "KONCOMpunch_heavy", "KONCOMthrow_fw_p", "KONCOMdraw_rif" };

    /// <summary>
    /// Our sampler at every integer frame against OniSplit's per-frame Collada: each bone's rotation (rotX·rotY·rotZ in
    /// degrees) within 1e-4 per component (sign-insensitive), and the root x/z/height within 1e-4.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Sampled_frames_match_OniSplit_collada()
    {
        var failures = new List<string>();
        int frames = 0;
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (string name in Sampled)
            {
                data.Globals.TryFind("TRAM" + name, out int index);
                var animation = AnimationLoader.Load(new InstanceRef(data.Globals, index));
                var collada = OniSplitCollada.Load(Path.Combine(RealData.Reference!, set, "level0_Final", "animdae", $"TRAM{name}.dae"));
                for (int f = 0; f < animation.FrameCount; f++)
                {
                    var pose = PoseSampler.SampleFrame(animation, f, loop: false);
                    for (int b = 0; b < Bones.Count; b++)
                    {
                        string node = Bones.NodeNames[b];
                        if (collada.Array($"{node}_rotX_ANGLE_output_array") is not { } x) continue;   // overlays export masked bones only
                        var expected = AnimationLoader.FromEuler(x[f], collada.Array($"{node}_rotY_ANGLE_output_array")![f],
                            collada.Array($"{node}_rotZ_ANGLE_output_array")![f]);
                        var ours = pose.Rotations[b];
                        if (Quaternion.Dot(expected, ours) < 0) ours = -ours;
                        float error = MaxComponentDifference(expected, ours);
                        if (error > 1e-4f) failures.Add($"{set} {name} frame {f} {node}: off by {error}");
                    }
                    if (animation.IsOverlay) continue;
                    var root = pose.Root;
                    float rx = collada.Array("pelvis_pos_X_output_array")![f], ry = collada.Array("pelvis_pos_Y_output_array")![f],
                        rz = collada.Array("pelvis_pos_Z_output_array")![f];
                    if (Math.Abs(root.X - rx) > 1e-4f || Math.Abs(root.Y - ry) > 1e-4f || Math.Abs(root.Z - rz) > 1e-4f)
                        failures.Add($"{set} {name} frame {f}: root {root} vs ({rx}, {ry}, {rz})");
                    frames++;
                }
            }
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(30))}");
        Assert.True(frames > 400, $"only {frames} frames compared");
    }

    private static float MaxComponentDifference(Quaternion a, Quaternion b) =>
        new[] { a.X - b.X, a.Y - b.Y, a.Z - b.Z, a.W - b.W }.Max(Math.Abs);
}
```

`tests/OniNextgen.Formats.Tests/RealDataTests/OniSplitCharacterTests.cs`:
```csharp
using System.Globalization;
using System.Xml.Linq;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

public class OniSplitCharacterTests
{
    /// <summary>OniSplit names that differ from ours (typos in its enums).</summary>
    private static string Alias(string name) => name switch { "TeamBatle" => "TeamBattle", "Glanc" => "Glance", _ => name };

    /// <summary>Every CHAR object of every level against OniSplit's BINACJBOCharacter.xml (positions ±0.1, rotations ±0.01°).</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Placements_match_OniSplit_xml()
    {
        var failures = new List<string>();
        int compared = 0;
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int n in data.LevelNumbers)
            {
                using var file = InstanceFile.Open(data.FilePath(n));
                file.TryFind(PlacementLoader.CharacterBinaryName, out int index);
                var ours = Objc.Parse(Bina.ReadData(new InstanceRef(file, index)), file.FileName).Objects
                    .Where(o => o.Type == CharObjects.Id).Select(o => CharObjects.Read(o, file.FileName)).ToList();
                var xml = XDocument.Load(Path.Combine(RealData.Reference!, set, $"level{n}_Final", "xml-chars", "BINACJBOCharacter.xml"))
                    .Descendants("CHAR").ToList();
                if (ours.Count != xml.Count)
                {
                    failures.Add($"{set} level{n}: {ours.Count} CHAR objects, OniSplit {xml.Count}");
                    continue;
                }
                for (int i = 0; i < ours.Count; i++)
                {
                    string? problem = Compare(ours[i], xml[i]);
                    if (problem is not null) failures.Add($"{set} level{n} CHAR {ours[i].Id}: {problem}");
                    compared++;
                }
            }
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(30))}");
        Assert.Equal(2 * 974, compared);
    }

    private static string? Compare(CharObject c, XElement x)
    {
        string V(string path) => path.Split('/').Aggregate(x, (e, name) => e.Element(name)!).Value.Trim();
        string Names(string path) => string.Join(" ", V(path).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Alias)
            .OrderBy(s => s, StringComparer.Ordinal));
        string Sorted<T>(T value) where T : struct, Enum => string.Join(" ", OniSplitXml.Names(value).Split(' ',
            StringSplitOptions.RemoveEmptyEntries).OrderBy(s => s, StringComparer.Ordinal));

        var position = OniSplitXml.Floats(V("Header/Position"));
        var rotation = OniSplitXml.Floats(V("Header/Rotation"));
        if ((uint)(int)x.Attribute("Id")! != c.Id) return $"id {c.Id} vs {x.Attribute("Id")!.Value}";
        if ((c.EditorFlags == 1 ? "Locked" : c.EditorFlags == 0 ? "" : $"0x{c.EditorFlags:X}") != V("Header/Flags")) return "editor flags";
        if (Math.Abs(c.Position.X - position[0]) > 0.1 || Math.Abs(c.Position.Y - position[1]) > 0.1 || Math.Abs(c.Position.Z - position[2]) > 0.1)
            return $"position {c.Position} vs {V("Header/Position")}";
        if (Math.Abs(c.Rotation.X - rotation[0]) > 0.01 || Math.Abs(c.Rotation.Y - rotation[1]) > 0.01 || Math.Abs(c.Rotation.Z - rotation[2]) > 0.01)
            return $"rotation {c.Rotation} vs {V("Header/Rotation")}";

        var ours = new List<string>
        {
            Sorted(c.Flags), c.ClassName, c.Name, c.Weapon, string.Join("|", c.Scripts), I(c.AdditionalHealth), c.Job.ToString(),
            I(c.PatrolPath), I(c.CombatId), I(c.MeleeId), I(c.NeutralId), string.Join(" ", c.Inventory), c.Team.ToString(),
            I((int)c.AmmoPercentage), string.Join(" ", c.Alert), I((int)c.AlarmGroups), string.Join(" ", c.Pursuit),
            c.LostContact.ToString(),
        };
        var osd = x.Element("OSD")!;
        var theirs = new List<string>
        {
            Names("OSD/Flags"), V("OSD/Class"), V("OSD/Name"), V("OSD/Weapon"),
            string.Join("|", osd.Element("Scripts")!.Elements().Select(e => e.Value.Trim())), V("OSD/AdditionalHealth"),
            Alias(V("OSD/Job/Type")), V("OSD/Job/PatrolPathId"), V("OSD/Behaviors/CombatId"), V("OSD/Behaviors/MeleeId"),
            V("OSD/Behaviors/NeutralId"),
            string.Join(" ", osd.Element("Inventory")!.Elements().SelectMany(e => new[] { e.Element("Use")!.Value, e.Element("Drop")!.Value })),
            V("OSD/Team"), V("OSD/AmmoPercentage"), string.Join(" ", osd.Element("Alert")!.Elements().Select(e => e.Value.Trim())),
            V("OSD/AlarmGroups"),
            string.Join(" ", osd.Element("Pursuit")!.Elements().Take(4).Select(e => Alias(e.Value.Trim()))), V("OSD/Pursuit/Lost"),
        };
        int at = Enumerable.Range(0, ours.Count).FirstOrDefault(i => ours[i] != theirs[i], -1);
        return at < 0 ? null : $"field {at}: ours '{ours[at]}', OniSplit '{theirs[at]}'";
    }

    private static string I(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Every class's body set, textures, collection and size against OniSplit's ONCC and TRMA XML.</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Classes_match_OniSplit_xml()
    {
        var failures = new List<string>();
        int compared = 0;
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int n in set == "ae" ? new[] { 0 } : data.LevelNumbers.ToArray())
            {
                using var files = data.OpenFiles(n);
                string xml = Path.Combine(RealData.Reference!, set, $"level{n}_Final", n == 0 ? "xml" : "xml-chars");
                foreach (var d in files.Level.Instances.Where(d => d.Tag == Oncc.Id && !d.IsPlaceholder))
                {
                    var oncc = new InstanceRef(files.Level, d.Index);
                    var r = Oncc.Read(oncc);
                    var x = OniSplitXml.Root(OniSplitXml.FileFor(xml, d.Name!));
                    string Name(int link) => files.LinkedDescriptor(oncc, link)?.Name ?? "";
                    var ours = $"{Name(r.BodySet)} {Name(r.BodyTextures)} {Name(r.Animations)} {OniSplitXml.Text(r.MinBodySize)} {OniSplitXml.Text(r.MaxBodySize)}";
                    var theirs = $"{x.Element("BodySet")!.Value} {x.Element("BodyTextures")!.Value} {x.Element("Animations")!.Value} " +
                                 $"{x.Element("MinBodySizeFactor")!.Value} {x.Element("MaxBodySizeFactor")!.Value}";
                    if (ours != theirs) failures.Add($"{set} {files.Level.FileName} {d.Name}: ours '{ours}', OniSplit '{theirs}'");

                    var textures = files.Resolve(oncc, r.BodyTextures)!.Value;
                    var ourNames = Trma.Read(textures).Select(l => files.LinkedDescriptor(textures, l)?.Name ?? "");
                    var theirNames = OniSplitXml.Root(OniSplitXml.FileFor(xml, Name(r.BodyTextures))).Element("Textures")!
                        .Elements().Select(e => e.Value.Trim());
                    if (!ourNames.SequenceEqual(theirNames)) failures.Add($"{set} {files.Level.FileName} {d.Name}: texture names differ");
                    compared++;
                }
            }
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(30))}");
        Assert.Equal(124 + 566, compared);
    }
}
```

- [ ] **Step 4: Extend the smoke and snapshot tests**

Replace `tests/OniNextgen.Formats.Tests/RealDataTests/SmokeTests.cs` with (new: the character templates in the parse loop, every `TRBS` loaded as a body, and four tests for Done-when 1, 2 and 6 and the placements):
```csharp
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

public class SmokeTests
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_level_loads_strictly_in_both_data_sets()
    {
        var failures = new List<string>();
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int n in data.LevelNumbers)
            {
                try
                {
                    var level = LevelLoader.Load(data, n, new LoadOptions { Strict = true });
                    if (level.Geometry.TriangleCount == 0) failures.Add($"{set} level{n}: no geometry");
                }
                catch (Exception ex)
                {
                    failures.Add($"{set} level{n}: {ex.Message}");
                }
            }
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_supported_instance_in_every_file_parses()
    {
        var failures = new List<string>();
        int parsed = 0;
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int n in new[] { 0 }.Concat(data.LevelNumbers))
            {
                using var opened = n == 0 ? null : InstanceFile.Open(data.FilePath(n));
                var file = opened ?? data.Globals;
                foreach (var d in file.Instances.Where(d => !d.IsPlaceholder))
                {
                    var r = new InstanceRef(file, d.Index);
                    try
                    {
                        switch (d.Tag.ToString())
                        {
                            case "PNTA": Pnta.Read(r); break;
                            case "TXCA": Txca.Read(r); break;
                            case "TXMA": Txma.Read(r); break;
                            case "AGQR": Agqr.Read(r); break;
                            case "AGQG": Agqg.Read(r); break;
                            case "AKEV": Akev.Read(r); break;
                            case "ONLV": Onlv.Read(r); break;
                            case "TXMP": TextureLoader.Load(r); break;
                            case "M3GM": M3gm.Read(r); break;
                            case "VCRA": Vcra.Read(r); break;
                            case "IDXA": Idxa.Read(r); break;
                            case "TRBS": BodyLoader.Load(n == 0 ? new LevelFiles(file, file) : new LevelFiles(file, data.Globals), r); break;
                            case "TRCM": Trcm.Read(r); break;
                            case "TRGA": Trga.Read(r); break;
                            case "TRTA": Trta.Read(r); break;
                            case "TRIA": Tria.Read(r); break;
                            case "TRMA": Trma.Read(r); break;
                            case "TRAM": Tram.Read(r); break;
                            case "TRAC": Trac.Read(r); break;
                            case "ONCC": Oncc.Read(r); break;
                            case "BINA": Bina.ReadData(r); break;
                            default: continue;
                        }
                        parsed++;
                    }
                    catch (OniFormatException ex)
                    {
                        failures.Add($"{set}: {ex.Message}");
                    }
                }
            }
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(50))}");
        Assert.True(parsed > 10_000, $"only {parsed} instances parsed");
    }

    /// <summary>
    /// Done-when 1: every class copy in every file (124 in AE level0, 566 in the vanilla level files) builds strictly. The
    /// only unresolved names are <see cref="ExpectedMissing"/>, and every class has an idle except vanilla's level 18 sniper.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_character_class_builds_in_both_data_sets()
    {
        var failures = new List<string>();
        var counts = new Dictionary<string, int>();
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int n in new[] { 0 }.Concat(data.LevelNumbers))
            {
                using var files = data.OpenFiles(n);
                var cache = new CharacterLoadCache();
                foreach (var d in files.Level.Instances.Where(d => d.Tag == Oncc.Id && !d.IsPlaceholder))
                {
                    string where = $"{set} {files.Level.FileName} {d.Name}";
                    try
                    {
                        var c = CharacterLoader.Load(files, new InstanceRef(files.Level, d.Index), new LoadOptions { Strict = true }, cache);
                        counts[set] = counts.GetValueOrDefault(set) + 1;
                        bool sniper = set == "vanilla" && n == 18 && c.ClassName == "sniper_generic";
                        foreach (var name in c.UnresolvedPlaceholders)
                            if (!ExpectedMissing.CollectionAnimations.Contains(name) && !(sniper && name == ExpectedMissing.VanillaSniperCollection))
                                failures.Add($"{where}: unexpected unresolved {name}");
                        if (c.Idle is null != sniper) failures.Add($"{where}: idle {c.Idle?.Name ?? "missing"}");
                        failures.AddRange(c.Issues.Select(i => $"{where}: {i.Message}"));
                        if (c.Textures.Any(t => t is null)) failures.Add($"{where}: missing textures");
                    }
                    catch (Exception ex)
                    {
                        failures.Add($"{where}: {ex.Message}");
                    }
                }
            }
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(50))}");
        if (RealData.DataSets().Any(s => s.Set == "ae")) Assert.Equal(124, counts.GetValueOrDefault("ae"));
        if (RealData.DataSets().Any(s => s.Set == "vanilla")) Assert.Equal(566, counts.GetValueOrDefault("vanilla"));
    }

    /// <summary>Done-when 2: every TRAM decodes, and every pose sampled at whole and half frames is finite with unit rotations.</summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_animation_samples_finite_poses()
    {
        var failures = new List<string>();
        int animations = 0;
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int n in new[] { 0 }.Concat(data.LevelNumbers))
            {
                using var files = data.OpenFiles(n);
                foreach (var d in files.Level.Instances.Where(d => d.Tag == Tram.Id && !d.IsPlaceholder))
                {
                    try
                    {
                        var animation = AnimationLoader.Load(new InstanceRef(files.Level, d.Index));
                        for (double f = 0; f <= animation.FrameCount; f += 0.5)
                        {
                            var pose = PoseSampler.SampleFrame(animation, f);
                            bool finite = float.IsFinite(pose.Root.X) && float.IsFinite(pose.Root.Y) && float.IsFinite(pose.Root.Z)
                                          && pose.Rotations.All(q => float.IsFinite(q.X) && float.IsFinite(q.Y) && float.IsFinite(q.Z)
                                                                     && float.IsFinite(q.W) && Math.Abs(q.Length() - 1) < 1e-3f);
                            if (finite) continue;
                            failures.Add($"{set} {files.Level.FileName} {d.Name} frame {f}: not finite or not unit");
                            break;
                        }
                        animations++;
                    }
                    catch (OniFormatException ex)
                    {
                        failures.Add($"{set}: {ex.Message}");
                    }
                }
            }
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(50))}");
        Assert.True(animations > 2_600, $"only {animations} animations sampled");
    }

    /// <summary>
    /// Every level's CHAR placements load with their classes; the only unresolved placements are vanilla level 18's two
    /// striker_easy_1; each level has exactly one player start.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_level_places_its_characters()
    {
        var failures = new List<string>();
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            int total = 0;
            foreach (int n in data.LevelNumbers)
            {
                try
                {
                    var level = LevelCharactersLoader.Load(data, n, new LoadOptions { Strict = true });
                    total += level.Placements.Count;
                    var expectedUnresolved = set == "vanilla" && n == 18 ? 2 : 0;
                    if (level.Unresolved.Count != expectedUnresolved
                        || level.Unresolved.Any(p => p.ClassName != ExpectedMissing.VanillaLevel18Class))
                        failures.Add($"{set} level{n}: unresolved {string.Join(", ", level.Unresolved.Select(p => p.ClassName))}");
                    if (level.Placements.Count(p => p.IsPlayer) != 1) failures.Add($"{set} level{n}: not exactly one player");
                    failures.AddRange(level.Issues.Select(i => $"{set} level{n}: {i.Message}"));
                }
                catch (Exception ex)
                {
                    failures.Add($"{set} level{n}: {ex.Message}");
                }
            }
            if (total != 974) failures.Add($"{set}: {total} placements, expected 974");
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(50))}");
    }

    /// <summary>
    /// Done-when 6 (spec §8.11): Konoko's idle frame 0 mesh spans 17.1 units from sole to crown and her feet touch the
    /// floor point. At OniSpace.Scale 0.1 that is a 1.71 m woman next to 3.3 m doors (the TRAM position track's
    /// precomputed toe-to-head value, 18.31, gives 1.83 m); see docs/formats/environment.md, "Coordinates".
    /// </summary>
    [RealDataFact(RealData.AeVar)]
    public void Konoko_idle_is_about_17_units_tall()
    {
        using var data = GameData.Open(RealData.DataSets().First(s => s.Set == "ae").Folder);
        using var files = data.OpenFiles(0);
        var konoko = CharacterLoader.Load(files, CharacterLoader.Find(files, "konoko_generic")!.Value);
        var world = konoko.IdlePose.World(konoko.Body);
        var heights = konoko.Body.Parts.SelectMany(p => p.Mesh.Positions.Select(v => world[p.Index].Apply(v).Y)).ToList();
        float height = (heights.Max() - heights.Min()) * konoko.BodyScale;
        Assert.InRange(heights.Min(), -0.2f, 0.2f);
        Assert.InRange(height, 16.8f, 17.5f);
        Assert.InRange(height * OniSpace.Scale, 1.68f, 1.75f);
    }
}
```

Replace `tests/OniNextgen.Formats.Tests/RealDataTests/SnapshotTests.cs` with (new: placement counts per level and class totals per data set, numbers only):
```csharp
using System.Runtime.CompilerServices;
using System.Text;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>Pins instance counts and load statistics (numbers only, no game content) so parser changes show up as diffs.</summary>
public class SnapshotTests
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Real_data_matches_the_committed_snapshot()
    {
        string actual = BuildSnapshot();
        string path = SnapshotPath();
        string? expected = File.Exists(path) ? File.ReadAllText(path) : null;
        if (expected is not null && Normalize(expected) == Normalize(actual)) return;

        string actualPath = Path.ChangeExtension(path, ".actual.txt");
        File.WriteAllText(actualPath, actual);
        Assert.Fail(expected is null
            ? $"No snapshot yet. Review {actualPath} and rename it to {Path.GetFileName(path)}."
            : $"Snapshot differs. Diff {path} against {actualPath}; if the change is intended, replace the snapshot.");
    }

    private static string Normalize(string text) => text.Replace("\r\n", "\n");

    private static string BuildSnapshot()
    {
        var text = new StringBuilder("# Generated by SnapshotTests from the user's own Oni data. Numbers only.\n");
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            text.Append($"{set} edition={data.Edition}\n");
            foreach (int n in new[] { 0 }.Concat(data.LevelNumbers))
            {
                using var file = InstanceFile.Open(data.FilePath(n));
                foreach (var g in file.Instances.GroupBy(d => d.Tag).OrderBy(g => g.Key.ToString(), StringComparer.Ordinal))
                    text.Append($"{set} {file.FileName} {g.Key} {g.Count(d => !d.IsPlaceholder)} placeholders={g.Count(d => d.IsPlaceholder)}\n");
            }
            foreach (int n in data.LevelNumbers)
            {
                var level = LevelLoader.Load(data, n, new LoadOptions { Strict = true });
                text.Append($"{set} level{n} groups={level.Geometry.Groups.Count} triangles={level.Geometry.TriangleCount} " +
                            $"skippedInvisible={level.Geometry.SkippedInvisibleQuads} textures={level.Textures.Count} " +
                            $"missingTextures={level.Textures.Count(t => t is null)} unresolved={level.UnresolvedPlaceholders.Count}\n");
            }
            foreach (int n in data.LevelNumbers)
            {
                var chars = LevelCharactersLoader.Load(data, n, new LoadOptions { Strict = true });
                text.Append($"{set} level{n} placements={chars.Placements.Count} present={chars.Placements.Count(p => p.InitiallyPresent)} " +
                            $"players={chars.Placements.Count(p => p.IsPlayer)} classes={chars.Classes.Count} " +
                            $"unresolvedPlacements={chars.Unresolved.Count} unresolved={chars.UnresolvedPlaceholders.Count}\n");
            }
            int classes = 0, idles = 0, animations = 0, unresolvedNames = 0;
            foreach (int n in new[] { 0 }.Concat(data.LevelNumbers))
            {
                using var files = data.OpenFiles(n);
                var cache = new CharacterLoadCache();
                foreach (var d in files.Level.Instances.Where(d => d.Tag == Oncc.Id && !d.IsPlaceholder))
                {
                    var c = CharacterLoader.Load(files, new InstanceRef(files.Level, d.Index), new LoadOptions { Strict = true }, cache);
                    classes++;
                    idles += c.Idle is null ? 0 : 1;
                    animations += c.Animations.Entries.Count;
                    unresolvedNames += c.UnresolvedPlaceholders.Count;
                }
            }
            text.Append($"{set} characters classes={classes} idles={idles} setEntries={animations} unresolved={unresolvedNames}\n");
        }
        return text.ToString();
    }

    private static string SnapshotPath([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "Snapshots", "real-data.txt"));
}
```

- [ ] **Step 5: Verify the real-data tests skip without data**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`
Expected: PASS; the real-data tests (now 15) are reported as skipped.

- [ ] **Step 6: Run them against your data**

Run: `dotnet test --filter "FullyQualifiedName~RealData"`
Expected: everything PASSES except `SnapshotTests`, which FAILS with "Snapshot differs" (it gained lines; Step 7). The whole run takes about 20 s. Reference points: 4,628 TRAMs compared with OniSplit's XML (AE level0, vanilla level0 and level1) with no differences; every TRAC identical; Konoko's body equal to both DAEs; all 1,948 CHAR objects and 690 class copies equal to OniSplit's XML; 124 AE and 566 vanilla class copies build strictly; Konoko's idle mesh is 17.1 units (1.71 m) tall.

**If a test fails**, for each distinct failure:
1. Inspect the instance with `onitool info`/`dump` and the matching OniSplit XML/DAE under `$ONI_REFERENCE`.
2. Reproduce it in a **synthetic** unit test first (`TramWriter`, `CharacterPayloads`, `PlacementPayloads`), watch it fail, then fix the parser.
3. Record what you learned in `docs/formats/*.md`.
Do not loosen a tolerance unless the format notes explain why the difference is expected.

- [ ] **Step 7: Review and commit the snapshot**

```bash
diff tests/OniNextgen.Formats.Tests/Snapshots/real-data.txt tests/OniNextgen.Formats.Tests/Snapshots/real-data.actual.txt
mv tests/OniNextgen.Formats.Tests/Snapshots/real-data.actual.txt tests/OniNextgen.Formats.Tests/Snapshots/real-data.txt
dotnet test --filter "FullyQualifiedName~RealData"
```
Expected: the diff only **adds** lines, 15 per data set, numbers only, for example
`ae level1 placements=58 present=1 players=1 classes=18 unresolvedPlacements=0 unresolved=8`,
`vanilla level18 placements=91 present=1 players=1 classes=19 unresolvedPlacements=2 unresolved=9`,
`ae characters classes=124 idles=124 setEntries=65019 unresolved=234` and
`vanilla characters classes=566 idles=565 setEntries=292731 unresolved=897`. Then all real-data tests PASS.

- [ ] **Step 8: Record the findings in the format notes**

In `docs/formats/characters.md`, append to the end of the section "### Idle animation (not in ONCC)" (after the paragraph added in Task 7):
```markdown

**Expected-missing names** (the real-data tests accept exactly these as unresolved, `ExpectedMissing`): vanilla level 18
`TRACTanker_animations` (only `ONCCsniper_generic`) and the two `striker_easy_1` placements (spec §8.2), plus nine TRAM
placeholders that character collections list but no file contains, in both data sets: `TRAMKONPISrecoil_stand`,
`TRAMKONCOMpunch_low_thw_tgt`, `TRAMKONCOMcrouch_block1`, `TRAMKONCOMthrow_rev`, `TRAMKONRIFturn_right`,
`TRAMKONOKOlev18_ZomStand`, `TRAMKONOKOcorner_hide`, `TRAMKONPIScorner_hide`, `TRAMNINRIFturn_right` (OniSplit's DAE
export logs the same "Cannot find instance" names). They are skipped when collections are merged.
```

In `docs/formats/bodies.md`, section "## OniSplit DAE (differential-test reference)", replace the bullet
`- Triangle order is the strip order; winding is corrected per face normal as described above.` with:
```markdown
- Triangle order is the strip order; winding is corrected per face normal as described above. For a triangle flipped
  by that rule OniSplit may start at another corner (it writes b, c, a where we keep a, c, b): same triangle, same
  winding, so compare triangles up to a rotation of their corners.
```

In `docs/formats/animations.md`, section "## Reference exports (for differential tests)", replace the text from
``For vanilla use `-anim-body:TRBSkonoko_body_high.oni` `` up to `crashes on it).` (the next sentence, "The Collada files
are in …", stays) with:
```markdown
`scripts/make-reference.sh` uses `-anim-body:TRBSkonoko_body_high.oni` in both sets, exported from AE `level0_Final` and
vanilla `level1_Final` (the vanilla ONCC's body is a placeholder and OniSplit crashes on it; with the AE ONCC, OniSplit
also needs the TRBS/TRMA/TRAC `.oni` files next to it). The AE result is byte-identical to the ONCC-based export.
```

- [ ] **Step 9: Run everything and commit**

```bash
dotnet test
git add -A
git commit -m "Add real-data tests for characters: smoke, snapshot and OniSplit body, animation and placement comparisons" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```
Expected: all tests PASS (real-data tests included). The snapshot holds numbers only.

---

### Task 11: Viewer: `CharacterBuilder` and the Characters mode

A start-screen mode switch, a stage with a floor grid, plain lighting and an orbit camera, the class list, the class's
animations with a text filter, play/pause, frame step, speed 0.1×–2×, loop, root motion, a lighting toggle and an info
overlay; overlays play over the idle (spec §3.4, §8.3, §8.7). The `--character/--anim/--frame/--orbit` arguments are
added here rather than in Task 12 (deviation from the task list) so this task can be verified headlessly and by
screenshot; Task 12 adds the level characters, the batch watchdog and the smoke script.

**Files:**
- Create: `game/src/Playback.cs`, `tests/OniNextgen.Formats.Tests/Viewer/PlaybackTests.cs`
- Modify (replace): `game/src/ViewerArgs.cs`; Create: `tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs`
- Modify: `tests/OniNextgen.Formats.Tests/OniNextgen.Formats.Tests.csproj` (compile the two pure viewer files)
- Modify: `game/src/LevelBuilder.cs` (`Checkerboard` becomes public), `game/src/LevelPicker.cs` (mode switch)
- Create: `game/src/CharacterBuilder.cs`, `game/src/OrbitCamera.cs`, `game/src/CharacterMode.cs`
- Modify (replace): `game/src/Main.cs`

**Interfaces:**
- Consumes: `Character`, `CharacterCatalog`, `CharacterLoader`, `CharacterClassEntry`, `AnimationSetEntry`, `AnimationLoader`, `Animation`, `Pose`, `PoseSampler`, `PartMesh.ToEngine`, `OniSpace.ToEngine(Vector3/Quaternion)`, `GameData.OpenFiles` (Tasks 2–7); `LevelBuilder.Repeats`, `Texture.AlphaIsOpacity` (Task 1).
- Produces:
  - `Playback` (pure C#): `FramesPerSecond`, `MinSpeed` (0.1), `MaxSpeed` (2), `double Frame`, `int FrameCount`, `bool Playing`, `bool Loop`, `float Speed` (clamped), `int DisplayFrame`, `Reset(int frameCount, int frame = 0)`, `Advance(double seconds)`, `Step(int frames)`.
  - `ViewerArgs(int? Level, bool ExitAfterLoad, bool PrintLevels, float[]? Camera = null, string? Screenshot = null, string? Character = null, string? Animation = null, int? Frame = null, float[]? Orbit = null, int SettleFrames = 30)` with `Batch`, `AllCharacters`, `static Parse(string[])`.
  - `CharacterAssets` (`Character`, `Meshes`, `Materials`, `DimmedMaterials`, `SetLit(bool)`), `BuiltCharacter` (`Assets`, `Root`, `Parts`, `Instances`, `Label`, `Character`, `Apply(Pose)`, `PelvisPosition`, `SetDimmed(bool)`, internal `ToGodot(Vector3/Quaternion)`), `CharacterBuilder.DimmedBrightness`, `CharacterBuilder.Prepare(Character, Dictionary<OniTexture, ImageTexture>) → CharacterAssets`, `CharacterBuilder.Instantiate(CharacterAssets, bool dimmed = false) → BuiltCharacter` (idle pose applied).
  - `OrbitCamera : Camera3D` (`Target`, `YawDegrees`, `PitchDegrees`, `Distance`, `SetOrbit(yaw, pitch, distance)`; yaw 0 looks at the character's front, +Z).
  - `CharacterMode : Node3D` (`event Action? ExitRequested`, `Catalog`, `Current`, `Task OpenAsync(GameData)`, `Close()`, `Task<bool> ShowClassAsync(string className)`, `bool Play(string? name, int? frame = null)`, `SetOrbit(...)`).
  - `LevelPicker.CharactersRequested` event; `LevelBuilder.Checkerboard()` public.
  - Viewer arguments: `--character=CLASS` (`all` with `--exit-after-load`: build every class, print `characters: N built, M failed`), `--anim=NAME`, `--frame=N` (paused), `--orbit=yaw,pitch,distance`, `--settle=N`.

- [ ] **Step 1: Write the failing tests for the pure viewer logic**

In `tests/OniNextgen.Formats.Tests/OniNextgen.Formats.Tests.csproj`, add before the `ProjectReference` item group:
```xml
  <ItemGroup>
    <!-- Viewer logic without Godot types, compiled into the tests from the game project. -->
    <Compile Include="..\..\game\src\ViewerArgs.cs" Link="Viewer\ViewerArgs.cs" />
    <Compile Include="..\..\game\src\Playback.cs" Link="Viewer\Playback.cs" />
  </ItemGroup>
```

`tests/OniNextgen.Formats.Tests/Viewer/PlaybackTests.cs`:
```csharp
using OniNextgen.Game;

namespace OniNextgen.Formats.Tests.Viewer;

public class PlaybackTests
{
    [Fact]
    public void Advancing_one_second_at_normal_speed_moves_60_frames()
    {
        var p = new Playback();
        p.Reset(100);
        p.Advance(1);
        Assert.Equal(60, p.Frame, 6);
        p.Speed = 0.5f;
        p.Advance(1);
        Assert.Equal(90, p.Frame, 6);
    }

    [Fact]
    public void Looping_keeps_counting_and_wraps_the_display_frame()
    {
        var p = new Playback();
        p.Reset(40);
        p.Advance(1);
        Assert.Equal(60, p.Frame, 6);
        Assert.Equal(20, p.DisplayFrame);
        Assert.True(p.Playing);
    }

    [Fact]
    public void Without_looping_playback_stops_on_the_last_frame()
    {
        var p = new Playback { Loop = false };
        p.Reset(40);
        p.Advance(1);
        Assert.Equal(39, p.Frame);
        Assert.False(p.Playing);
    }

    [Fact]
    public void Stepping_pauses_and_moves_whole_frames()
    {
        var p = new Playback();
        p.Reset(10);
        p.Advance(0.05);   // frame 3
        p.Step(1);
        Assert.False(p.Playing);
        Assert.Equal(4, p.Frame);
        p.Reset(10);
        p.Step(-1);
        Assert.Equal(9, p.DisplayFrame);   // looping wraps backwards
        var once = new Playback { Loop = false };
        once.Reset(10);
        once.Step(-1);
        Assert.Equal(0, once.Frame);
    }

    [Fact]
    public void Speed_is_clamped_to_the_spec_range()
    {
        var p = new Playback { Speed = 5 };
        Assert.Equal(Playback.MaxSpeed, p.Speed);
        p.Speed = 0;
        Assert.Equal(Playback.MinSpeed, p.Speed);
    }

    [Fact]
    public void Reset_without_looping_clamps_the_start_frame()
    {
        var p = new Playback { Loop = false };
        p.Reset(10, frame: 25);
        Assert.Equal(9, p.Frame);
    }
}
```

`tests/OniNextgen.Formats.Tests/Viewer/ViewerArgsTests.cs`:
```csharp
using OniNextgen.Game;

namespace OniNextgen.Formats.Tests.Viewer;

public class ViewerArgsTests
{
    [Fact]
    public void Level_arguments_parse_as_in_milestone_1()
    {
        var args = ViewerArgs.Parse(new[] { "--level=3", "--exit-after-load", "--camera=1,2,3,0.5,-0.25", "--screenshot=/tmp/a.png" });
        Assert.Equal(3, args.Level);
        Assert.True(args.ExitAfterLoad);
        Assert.Equal(new[] { 1f, 2f, 3f, 0.5f, -0.25f }, args.Camera);
        Assert.Equal("/tmp/a.png", args.Screenshot);
        Assert.True(args.Batch);
        Assert.Null(args.Character);
        Assert.Equal(30, args.SettleFrames);
        Assert.Equal(300, ViewerArgs.Parse(new[] { "--settle=300" }).SettleFrames);
    }

    [Fact]
    public void Character_arguments_select_class_animation_frame_and_orbit()
    {
        var args = ViewerArgs.Parse(new[] { "--character=konoko_generic", "--anim=KONOKOrun_lt", "--frame=12", "--orbit=90,10,4.5" });
        Assert.Equal("konoko_generic", args.Character);
        Assert.Equal("KONOKOrun_lt", args.Animation);
        Assert.Equal(12, args.Frame);
        Assert.Equal(new[] { 90f, 10f, 4.5f }, args.Orbit);
        Assert.False(args.AllCharacters);
        Assert.False(args.Batch);
    }

    [Theory]
    [InlineData("--frame=-1")]
    [InlineData("--frame=x")]
    [InlineData("--orbit=1,2")]
    [InlineData("--camera=1,2,3")]
    [InlineData("--character=")]
    [InlineData("--settle=0")]
    public void Malformed_values_are_ignored(string arg)
    {
        var args = ViewerArgs.Parse(new[] { arg });
        Assert.Equal(new ViewerArgs(null, false, false), args);
    }

    [Fact]
    public void Character_all_is_the_smoke_run()
    {
        Assert.True(ViewerArgs.Parse(new[] { "--character=all", "--exit-after-load" }).AllCharacters);
    }
}
```

- [ ] **Step 2: Run them to verify they fail**

Run: `dotnet test --filter "PlaybackTests|ViewerArgsTests"`
Expected: build FAILS: `CS2001` (source file `game/src/Playback.cs` not found) and `CS1061`/`CS1739` for the new `ViewerArgs` members.

- [ ] **Step 3: Implement `Playback` and the new arguments**

`game/src/Playback.cs`:
```csharp
using System;

namespace OniNextgen.Game;

/// <summary>
/// The Characters mode's play head, in frames (60 per second). When looping, <see cref="Frame"/> keeps growing so root
/// motion accumulates over loops; <see cref="DisplayFrame"/> is the frame within the animation. Pure C# for the tests.
/// </summary>
public sealed class Playback
{
    public const int FramesPerSecond = 60;
    public const float MinSpeed = 0.1f;
    public const float MaxSpeed = 2f;

    private float _speed = 1f;

    public double Frame { get; private set; }
    public int FrameCount { get; private set; }
    public bool Playing { get; set; } = true;
    public bool Loop { get; set; } = true;

    public float Speed
    {
        get => _speed;
        set => _speed = Math.Clamp(value, MinSpeed, MaxSpeed);
    }

    /// <summary>The frame within the animation, 0..FrameCount − 1.</summary>
    public int DisplayFrame => FrameCount == 0 ? 0 : (int)(((long)Math.Floor(Frame) % FrameCount + FrameCount) % FrameCount);

    /// <summary>Starts a new animation at <paramref name="frame"/>.</summary>
    public void Reset(int frameCount, int frame = 0)
    {
        FrameCount = frameCount;
        Frame = Loop ? frame : Math.Clamp(frame, 0, Math.Max(0, frameCount - 1));
    }

    public void Advance(double seconds)
    {
        if (!Playing || FrameCount == 0) return;
        Frame += seconds * FramesPerSecond * Speed;
        if (!Loop && Frame >= FrameCount - 1)
        {
            Frame = FrameCount - 1;
            Playing = false;
        }
    }

    /// <summary>Pauses and moves to the next (or previous) whole frame.</summary>
    public void Step(int frames)
    {
        Playing = false;
        Frame = Math.Floor(Frame + 1e-6) + frames;
        if (!Loop) Frame = Math.Clamp(Frame, 0, Math.Max(0, FrameCount - 1));
    }
}
```

Replace `game/src/ViewerArgs.cs` with:
```csharp
using System;
using System.Globalization;

namespace OniNextgen.Game;

/// <summary>
/// User arguments after "--": --level=N loads that level at start; --exit-after-load quits after loading
/// (exit code 0 = no issues, 3 = issues, 2 = failure); --print-levels prints the level list and quits;
/// --camera=x,y,z,yaw,pitch sets the free camera pose after the level is framed (metres, radians);
/// --screenshot=PATH saves a PNG of the view to PATH and quits (needs a window, not --headless); --settle=N waits N frames
/// before taking it (default 30; use a few hundred to read a steady FPS in the overlay).
/// Characters: --character=CLASS opens the Characters mode on that class (--character=all with --exit-after-load builds
/// every class and quits); --anim=NAME picks an animation (default: the idle); --frame=N shows that frame, paused;
/// --orbit=yaw,pitch,distance sets the orbit camera (degrees, degrees, metres; yaw 0 looks at the character's front).
/// Pure C# (no Godot types) so the tests can compile it.
/// </summary>
public sealed record ViewerArgs(int? Level, bool ExitAfterLoad, bool PrintLevels, float[]? Camera = null, string? Screenshot = null,
    string? Character = null, string? Animation = null, int? Frame = null, float[]? Orbit = null, int SettleFrames = 30)
{
    /// <summary>Running unattended: never open dialogs, quit with an exit code instead.</summary>
    public bool Batch => ExitAfterLoad || PrintLevels || Screenshot is not null;

    /// <summary>--character=all: build every character class (with --exit-after-load, a smoke run).</summary>
    public bool AllCharacters => Character == "all";

    public static ViewerArgs Parse(string[] args)
    {
        int? level = null, frame = null;
        int settle = 30;
        bool exitAfterLoad = false, printLevels = false;
        float[]? camera = null, orbit = null;
        string? screenshot = null, character = null, animation = null;
        foreach (var arg in args)
        {
            if (arg.StartsWith("--level=", StringComparison.Ordinal) && int.TryParse(arg["--level=".Length..], out int n))
                level = n;
            else if (arg == "--exit-after-load")
                exitAfterLoad = true;
            else if (arg == "--print-levels")
                printLevels = true;
            else if (arg.StartsWith("--camera=", StringComparison.Ordinal) && ParseFloats(arg["--camera=".Length..], 5) is { } pose)
                camera = pose;
            else if (arg.StartsWith("--screenshot=", StringComparison.Ordinal) && arg.Length > "--screenshot=".Length)
                screenshot = arg["--screenshot=".Length..];
            else if (arg.StartsWith("--character=", StringComparison.Ordinal) && arg.Length > "--character=".Length)
                character = arg["--character=".Length..];
            else if (arg.StartsWith("--anim=", StringComparison.Ordinal) && arg.Length > "--anim=".Length)
                animation = arg["--anim=".Length..];
            else if (arg.StartsWith("--frame=", StringComparison.Ordinal) && int.TryParse(arg["--frame=".Length..], out int f) && f >= 0)
                frame = f;
            else if (arg.StartsWith("--orbit=", StringComparison.Ordinal) && ParseFloats(arg["--orbit=".Length..], 3) is { } o)
                orbit = o;
            else if (arg.StartsWith("--settle=", StringComparison.Ordinal) && int.TryParse(arg["--settle=".Length..], out int s) && s > 0)
                settle = s;
        }
        return new ViewerArgs(level, exitAfterLoad, printLevels, camera, screenshot, character, animation, frame, orbit, settle);
    }

    private static float[]? ParseFloats(string text, int count)
    {
        var parts = text.Split(',');
        if (parts.Length != count) return null;
        var values = new float[count];
        for (int i = 0; i < count; i++)
            if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i])) return null;
        return values;
    }
}
```

- [ ] **Step 4: Run the tests**

Run: `dotnet test`
Expected: PASS (all tests).

- [ ] **Step 5: Build characters as Godot nodes**

In `game/src/LevelBuilder.cs` change `private static ImageTexture Checkerboard()` to `public static ImageTexture Checkerboard()`.

`game/src/CharacterBuilder.cs`:
```csharp
using System.Collections.Generic;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniTexture = OniNextgen.Formats.Domain.Texture;
using OniQuaternion = System.Numerics.Quaternion;
using OniVector3 = System.Numerics.Vector3;

namespace OniNextgen.Game;

/// <summary>
/// Godot resources of one character class, shared by every instance: a mesh per body part and two material sets
/// (normal, and dimmed for characters that are not present at level start).
/// </summary>
public sealed class CharacterAssets
{
    public required Character Character { get; init; }
    public required ArrayMesh[] Meshes { get; init; }
    public required StandardMaterial3D[] Materials { get; init; }
    public required StandardMaterial3D[] DimmedMaterials { get; init; }

    /// <summary>Unshaded (textures as authored) or simple per-pixel lighting to judge the shape.</summary>
    public void SetLit(bool lit)
    {
        var mode = lit ? BaseMaterial3D.ShadingModeEnum.PerPixel : BaseMaterial3D.ShadingModeEnum.Unshaded;
        foreach (var m in Materials) m.ShadingMode = mode;
        foreach (var m in DimmedMaterials) m.ShadingMode = mode;
    }
}

/// <summary>
/// One character in the scene. <see cref="Root"/> is the character frame (placed and turned in the world, unscaled);
/// below it a node scaled by the body size holds the 19 part nodes, nested like the body hierarchy.
/// </summary>
public sealed class BuiltCharacter
{
    public required CharacterAssets Assets { get; init; }
    public required Node3D Root { get; init; }
    public required Node3D[] Parts { get; init; }
    public required MeshInstance3D[] Instances { get; init; }
    public Label3D? Label { get; set; }

    public Character Character => Assets.Character;

    /// <summary>Writes a pose to the part nodes: each part's local transform is Translate(offset) · Rotate(q), in engine space.</summary>
    public void Apply(Pose pose)
    {
        var parts = Character.Body.Parts;
        for (int i = 0; i < parts.Count; i++)
        {
            var offset = i == 0 ? pose.Root + parts[0].Offset : parts[i].Offset;
            Parts[i].Transform = new Transform3D(new Basis(ToGodot(OniSpace.ToEngine(pose.Rotations[i]))),
                ToGodot(OniSpace.ToEngine(offset)));
        }
    }

    /// <summary>The pelvis position in world space (engine units).</summary>
    public Vector3 PelvisPosition => Parts[0].GlobalPosition;

    public void SetDimmed(bool dimmed)
    {
        for (int i = 0; i < Instances.Length; i++)
            Instances[i].MaterialOverride = dimmed ? Assets.DimmedMaterials[i] : Assets.Materials[i];
    }

    internal static Vector3 ToGodot(OniVector3 v) => new(v.X, v.Y, v.Z);
    internal static Quaternion ToGodot(OniQuaternion q) => new(q.X, q.Y, q.Z, q.W);
}

/// <summary>Turns a domain <see cref="Character"/> into Godot meshes and materials, and instantiates it as nodes.</summary>
public static class CharacterBuilder
{
    /// <summary>Albedo multiplier for characters that are not present at level start.</summary>
    public const float DimmedBrightness = 0.35f;

    /// <param name="textures">Shared between classes so a texture used by many classes is uploaded once.</param>
    public static CharacterAssets Prepare(Character character, Dictionary<OniTexture, ImageTexture> textures)
    {
        int count = character.Body.Parts.Count;
        var meshes = new ArrayMesh[count];
        var materials = new StandardMaterial3D[count];
        var dimmed = new StandardMaterial3D[count];
        ImageTexture? checker = null;
        for (int i = 0; i < count; i++)
        {
            var mesh = character.Body.Parts[i].Mesh.ToEngine();
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = System.Array.ConvertAll(mesh.Positions, BuiltCharacter.ToGodot);
            arrays[(int)Mesh.ArrayType.Normal] = System.Array.ConvertAll(mesh.Normals, BuiltCharacter.ToGodot);
            arrays[(int)Mesh.ArrayType.TexUV] = System.Array.ConvertAll(mesh.Uvs, uv => new Vector2(uv.X, uv.Y));
            arrays[(int)Mesh.ArrayType.Index] = mesh.Indices;
            meshes[i] = new ArrayMesh();
            if (mesh.Indices.Length > 0) meshes[i].AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);

            var source = character.Textures[i];
            Texture2D albedo = source is null ? checker ??= LevelBuilder.Checkerboard() : Upload(textures, source);
            materials[i] = CreateMaterial(source, albedo, Colors.White);
            dimmed[i] = CreateMaterial(source, albedo, new Color(DimmedBrightness, DimmedBrightness, DimmedBrightness));
        }
        return new CharacterAssets { Character = character, Meshes = meshes, Materials = materials, DimmedMaterials = dimmed };
    }

    /// <summary>Creates the nodes of one character in its idle pose (rest pose when it has no idle).</summary>
    public static BuiltCharacter Instantiate(CharacterAssets assets, bool dimmed = false)
    {
        var character = assets.Character;
        var root = new Node3D { Name = character.ClassName };
        var scaled = new Node3D { Name = "Body", Scale = Vector3.One * character.BodyScale };
        root.AddChild(scaled);
        var parts = new Node3D[character.Body.Parts.Count];
        var instances = new MeshInstance3D[parts.Length];
        foreach (var part in character.Body.Parts)
        {
            parts[part.Index] = new Node3D { Name = part.Name };
            (part.Parent < 0 ? scaled : parts[part.Parent]).AddChild(parts[part.Index]);
            instances[part.Index] = new MeshInstance3D { Mesh = assets.Meshes[part.Index], Name = "Mesh" };
            parts[part.Index].AddChild(instances[part.Index]);
        }
        var built = new BuiltCharacter { Assets = assets, Root = root, Parts = parts, Instances = instances };
        built.SetDimmed(dimmed);
        built.Apply(character.IdlePose);
        return built;
    }

    private static ImageTexture Upload(Dictionary<OniTexture, ImageTexture> cache, OniTexture source)
    {
        if (cache.TryGetValue(source, out var existing)) return existing;
        var image = Image.CreateFromData(source.Width, source.Height, false, Image.Format.Rgba8, source.Rgba);
        image.GenerateMipmaps();
        return cache[source] = ImageTexture.CreateFromImage(image);
    }

    private static StandardMaterial3D CreateMaterial(OniTexture? source, Texture2D albedo, Color tint)
    {
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoTexture = albedo,
            AlbedoColor = tint,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            TextureRepeat = LevelBuilder.Repeats(source),
            CullMode = BaseMaterial3D.CullModeEnum.Back,
        };
        if (source?.AlphaIsOpacity == true)
        {
            material.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
            material.AlphaScissorThreshold = 0.5f;
        }
        return material;
    }
}
```

`game/src/OrbitCamera.cs`:
```csharp
using Godot;

namespace OniNextgen.Game;

/// <summary>Camera circling a target: hold the right mouse button and drag to orbit, wheel to zoom. Yaw 0 looks at the character's front (+Z).</summary>
public partial class OrbitCamera : Camera3D
{
    private bool _dragging;

    public Vector3 Target { get; set; } = new(0, 0.9f, 0);
    public float YawDegrees { get; set; }
    public float PitchDegrees { get; set; } = 10;
    public float Distance { get; set; } = 4;

    public override void _Ready()
    {
        Near = 0.05f;
        Far = 500f;
        Fov = 50f;
    }

    public void SetOrbit(float yawDegrees, float pitchDegrees, float distance)
    {
        YawDegrees = yawDegrees;
        PitchDegrees = Mathf.Clamp(pitchDegrees, -85, 85);
        Distance = Mathf.Clamp(distance, 0.5f, 100f);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Current) return;
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Right } button:
                _dragging = button.Pressed;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp, Pressed: true }:
                Distance = Mathf.Max(Distance / 1.15f, 0.5f);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelDown, Pressed: true }:
                Distance = Mathf.Min(Distance * 1.15f, 100f);
                break;
            case InputEventMouseMotion motion when _dragging:
                SetOrbit(YawDegrees - motion.Relative.X * 0.3f, PitchDegrees + motion.Relative.Y * 0.3f, Distance);
                break;
        }
    }

    public override void _Process(double delta)
    {
        float yaw = Mathf.DegToRad(YawDegrees), pitch = Mathf.DegToRad(PitchDegrees);
        var offset = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch)) * Distance;
        LookAtFromPosition(Target + offset, Target, Vector3.Up);
    }
}
```

- [ ] **Step 6: Write the Characters mode**

`game/src/CharacterMode.cs`:
```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniTexture = OniNextgen.Formats.Domain.Texture;
using OniAnimation = OniNextgen.Formats.Domain.Animation;

namespace OniNextgen.Game;

/// <summary>
/// The Characters mode (spec §3.4): a stage with a floor grid and an orbit camera, the class list, the class's animations
/// with a text filter, playback controls and an info overlay. Overlays play on top of the class's idle.
/// Keys: Space play/pause, Left/Right step a frame, L lighting, Esc back to the start screen.
/// </summary>
public partial class CharacterMode : Node3D
{
    private readonly Playback _playback = new();
    private readonly Dictionary<OniTexture, ImageTexture> _textures = new();
    private readonly List<AnimationSetEntry> _listed = new();
    private OrbitCamera _camera = null!;
    private CanvasLayer _ui = null!;
    private Label _info = null!;
    private ItemList _classes = null!;
    private ItemList _animations = null!;
    private LineEdit _filter = null!;
    private Button _play = null!;
    private HSlider _speed = null!;
    private Label _speedLabel = null!;
    private CheckBox _loop = null!;
    private CheckBox _rootMotion = null!;
    private CheckBox _lit = null!;
    private GameData? _data;
    private IReadOnlyList<CharacterClassEntry> _catalog = Array.Empty<CharacterClassEntry>();
    private LevelFiles? _files;
    private BuiltCharacter? _built;
    private OniAnimation? _animation;
    private bool _loading;

    /// <summary>Esc was pressed: the start screen should come back.</summary>
    public event Action? ExitRequested;

    public IReadOnlyList<CharacterClassEntry> Catalog => _catalog;
    public BuiltCharacter? Current => _built;

    public override void _Ready()
    {
        AddChild(FloorGrid());
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-50, 30, 0), LightEnergy = 1.1f });
        _camera = new OrbitCamera();
        AddChild(_camera);
        _ui = new CanvasLayer { Visible = false };
        AddChild(_ui);
        BuildUi();
        Visible = false;
    }

    /// <summary>Shows the mode and lists the classes of <paramref name="data"/> (read on a background thread).</summary>
    public async Task OpenAsync(GameData data)
    {
        Visible = true;
        _ui.Visible = true;
        _camera.Current = true;
        if (ReferenceEquals(data, _data) && _catalog.Count > 0) return;
        _data = data;
        _info.Text = "Reading character classes…";
        _catalog = await Task.Run(() => CharacterCatalog.List(data));
        _classes.Clear();
        foreach (var entry in _catalog)
            _classes.SetItemMetadata(_classes.AddItem(entry.Level == 0 ? entry.Name : $"{entry.Name}  (level {entry.Level})"), entry.Name);
        _info.Text = $"{_catalog.Count} character classes ({data.Edition}). Choose one on the left.";
    }

    public void Close()
    {
        Visible = false;
        _ui.Visible = false;
        _camera.Current = false;
    }

    /// <summary>Loads a class (background thread), shows it in its idle and lists its animations. Returns false if it failed.</summary>
    public async Task<bool> ShowClassAsync(string className)
    {
        if (_data is not { } data || _loading) return false;
        var entry = _catalog.FirstOrDefault(e => e.Name == className);
        if (entry is null)
        {
            _info.Text = $"No character class '{className}'.";
            return false;
        }
        _loading = true;
        _info.Text = $"Loading {className}…";
        try
        {
            var (files, character) = await Task.Run(() =>
            {
                var opened = data.OpenFiles(entry.Level);
                try
                {
                    var oncc = CharacterLoader.Find(opened, className) ?? throw new InvalidOperationException($"{className} not found");
                    return (opened, CharacterLoader.Load(opened, oncc));
                }
                catch
                {
                    opened.Dispose();
                    throw;
                }
            });
            _built?.Root.QueueFree();
            _files?.Dispose();
            _files = files;
            _built = CharacterBuilder.Instantiate(CharacterBuilder.Prepare(character, _textures));
            _built.Assets.SetLit(_lit.ButtonPressed);
            AddChild(_built.Root);
            _camera.SetOrbit(0, 10, 4 * character.BodyScale);
            ListAnimations();
            Play(character.Animations.FindIdle());
            GD.Print($"character {character.ClassName}: body {character.Body.Name}, {character.Animations.Entries.Count} animations, " +
                     $"idle {character.Idle?.Name ?? "none"}, {character.Issues.Count} issues, " +
                     $"{character.UnresolvedPlaceholders.Count} unresolved placeholders");
            foreach (var issue in character.Issues) GD.PushWarning(issue.Message);
            return true;
        }
        catch (Exception ex)
        {
            GD.PushError(ex.ToString());
            _info.Text = $"Could not load {className}:\n{ex.Message}";
            return false;
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>Plays an animation of the current class by full or short name; with a frame, shows that frame paused.</summary>
    public bool Play(string? name, int? frame = null)
    {
        if (_built is null) return false;
        var entry = name is null ? _built.Character.Animations.FindIdle() : _built.Character.Animations.Find(name);
        if (entry is null) return false;
        Play(entry, frame);
        return true;
    }

    public void SetOrbit(float yawDegrees, float pitchDegrees, float distance) => _camera.SetOrbit(yawDegrees, pitchDegrees, distance);

    public override void _Process(double delta)
    {
        if (_built is null || !Visible) return;
        _playback.Advance(delta);
        _built.Apply(CurrentPose());
        var pelvis = _built.PelvisPosition;
        _camera.Target = new Vector3(pelvis.X, 0.9f * _built.Character.BodyScale, pelvis.Z);
        _play.Text = _playback.Playing ? "Pause" : "Play";
        _info.Text = InfoText();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Visible || e is not InputEventKey { Pressed: true } key) return;
        switch (key.Keycode)
        {
            case Key.Escape when !key.Echo:
                ExitRequested?.Invoke();
                break;
            case Key.Space when !key.Echo:
                _playback.Playing = !_playback.Playing;
                break;
            case Key.Left:
                _playback.Step(-1);
                break;
            case Key.Right:
                _playback.Step(1);
                break;
            case Key.L when !key.Echo:
                _lit.ButtonPressed = !_lit.ButtonPressed;
                break;
            default:
                return;
        }
        GetViewport().SetInputAsHandled();
    }

    private Pose CurrentPose()
    {
        if (_animation is null) return Pose.Rest;
        if (!_animation.IsOverlay)
            return PoseSampler.SampleFrame(_animation, _playback.Frame, _playback.Loop, _rootMotion.ButtonPressed);
        // Overlays drive only some bones: play them over the idle, which loops underneath without moving.
        var idle = _built!.Character.Idle;
        var basePose = idle is null ? Pose.Rest : PoseSampler.SampleFrame(idle, _playback.Frame, loop: true, rootMotion: false);
        return PoseSampler.ApplyOverlay(basePose, _animation, _playback.Frame, _playback.Loop);
    }

    private void Play(AnimationSetEntry? entry, int? frame = null)
    {
        _animation = entry is null ? null : AnimationLoader.Load(entry.Instance);
        _playback.Reset(_animation?.FrameCount ?? 0, frame ?? 0);
        _playback.Playing = frame is null;
        int index = entry is null ? -1 : _listed.IndexOf(entry);
        if (index >= 0)
        {
            _animations.Select(index);
            _animations.EnsureCurrentIsVisible();
        }
    }

    private void ListAnimations()
    {
        _listed.Clear();
        _animations.Clear();
        if (_built is null) return;
        var character = _built.Character;
        string filter = _filter.Text.Trim();
        foreach (var entry in character.Animations.Entries)
        {
            if (filter.Length > 0 && !entry.ShortName.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
            _listed.Add(entry);
            string mark = entry.Name == character.Idle?.Name ? "* " : "  ";
            _animations.AddItem($"{mark}{entry.ShortName}  ({entry.Header.FrameCount}){(entry.IsOverlay ? "  [overlay]" : "")}");
        }
    }

    private string InfoText()
    {
        var c = _built!.Character;
        var text = $"{c.ClassName} · {c.Body.Name} · {c.Body.TriangleCount:N0} triangles · scale {c.BodyScale:0.###}" +
                   (c.UnresolvedPlaceholders.Count > 0 ? $" · {c.UnresolvedPlaceholders.Count} unresolved" : "") +
                   (c.Issues.Count > 0 ? $" · {c.Issues.Count} issues" : "");
        if (_animation is not { } a) return text + "\nno animation (rest pose)";
        var h = a.Header;
        return text +
               $"\n{a.Name[4..]} · frame {_playback.DisplayFrame} / {a.FrameCount} · {(_playback.Playing ? "playing" : "paused")} · " +
               $"speed {_playback.Speed:0.0}× · loop {(_playback.Loop ? "on" : "off")} · root motion {(_rootMotion.ButtonPressed ? "on" : "off")}" +
               $"\ntype {h.Type} · {h.FromState} → {h.ToState} · varient {h.Varient} · flags {h.Flags}" +
               (a.IsOverlay ? $"\noverlay over the idle · used bones {h.UsedBones} · replaced bones {h.ReplacedBones}" : "") +
               (a.Gameplay.Attacks.Length > 0 ? $"\n{a.Gameplay.Attacks.Length} attacks, first at frames {a.Gameplay.Attacks[0].Start}–{a.Gameplay.Attacks[0].End}" : "");
    }

    private void BuildUi()
    {
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(360, 0) };
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.LeftWide);
        _ui.AddChild(panel);
        var box = new VBoxContainer();
        panel.AddChild(box);

        box.AddChild(new Label { Text = "Characters (Esc: back)" });
        _classes = new ItemList { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _classes.ItemSelected += index => _ = ShowClassAsync(_classes.GetItemMetadata((int)index).AsString());
        box.AddChild(_classes);

        box.AddChild(new Label { Text = "Animations (* = idle)" });
        _filter = new LineEdit { PlaceholderText = "filter, e.g. run or punch" };
        _filter.TextChanged += _ => ListAnimations();
        box.AddChild(_filter);
        _animations = new ItemList { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _animations.ItemSelected += index => Play(_listed[(int)index]);
        box.AddChild(_animations);

        var buttons = new HBoxContainer();
        box.AddChild(buttons);
        var back = new Button { Text = "◀ frame" };
        back.Pressed += () => _playback.Step(-1);
        _play = new Button { Text = "Pause", CustomMinimumSize = new Vector2(80, 0) };
        _play.Pressed += () => _playback.Playing = !_playback.Playing;
        var forward = new Button { Text = "frame ▶" };
        forward.Pressed += () => _playback.Step(1);
        buttons.AddChild(back);
        buttons.AddChild(_play);
        buttons.AddChild(forward);

        var speedRow = new HBoxContainer();
        box.AddChild(speedRow);
        _speedLabel = new Label { Text = "speed 1.0×", CustomMinimumSize = new Vector2(90, 0) };
        _speed = new HSlider
        {
            MinValue = Playback.MinSpeed, MaxValue = Playback.MaxSpeed, Step = 0.1, Value = 1,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        _speed.ValueChanged += value =>
        {
            _playback.Speed = (float)value;
            _speedLabel.Text = $"speed {_playback.Speed:0.0}×";
        };
        speedRow.AddChild(_speedLabel);
        speedRow.AddChild(_speed);

        _loop = new CheckBox { Text = "Loop", ButtonPressed = true };
        _loop.Toggled += on => _playback.Loop = on;
        _rootMotion = new CheckBox { Text = "Root motion (character travels)", ButtonPressed = true };
        _lit = new CheckBox { Text = "Lighting (L)" };
        _lit.Toggled += on => _built?.Assets.SetLit(on);
        box.AddChild(_loop);
        box.AddChild(_rootMotion);
        box.AddChild(_lit);

        var infoMargin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        infoMargin.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide);
        infoMargin.AddThemeConstantOverride("margin_left", 380);
        infoMargin.AddThemeConstantOverride("margin_top", 8);
        _info = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
        infoMargin.AddChild(_info);
        _ui.AddChild(infoMargin);
    }

    /// <summary>A 10 m × 10 m grid of 0.5 m squares on the floor, with the +Z (character forward) axis in blue.</summary>
    private static MeshInstance3D FloorGrid()
    {
        var vertices = new List<Vector3>();
        var colors = new List<Color>();
        for (int i = -10; i <= 10; i++)
        {
            float at = i * 0.5f;
            var grey = i == 0 ? new Color(0.55f, 0.55f, 0.6f) : new Color(0.3f, 0.3f, 0.33f);
            vertices.Add(new Vector3(at, 0, -5));
            vertices.Add(new Vector3(at, 0, 5));
            colors.Add(i == 0 ? new Color(0.3f, 0.5f, 1f) : grey);
            colors.Add(i == 0 ? new Color(0.3f, 0.5f, 1f) : grey);
            vertices.Add(new Vector3(-5, 0, at));
            vertices.Add(new Vector3(5, 0, at));
            colors.Add(grey);
            colors.Add(grey);
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = colors.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Lines, arrays);
        mesh.SurfaceSetMaterial(0, new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true,
        });
        return new MeshInstance3D { Mesh = mesh, Name = "FloorGrid" };
    }
}
```

- [ ] **Step 7: Add the mode switch and wire the mode into `Main`**

In `game/src/LevelPicker.cs`:
- change the class summary to `/// <summary>The start screen: a Levels / Characters mode switch and the levels of the open data folder.</summary>`;
- add `public event Action? CharactersRequested;` after `public event Action? ChangeFolderRequested;`;
- in `_Ready`, replace `box.AddChild(_title);` with:
```csharp
        var modes = new HBoxContainer();
        box.AddChild(modes);
        modes.AddChild(new Button { Text = "Levels", ToggleMode = true, ButtonPressed = true, Disabled = true });
        var characters = new Button { Text = "Characters" };
        characters.Pressed += () => CharactersRequested?.Invoke();
        modes.AddChild(characters);
        box.AddChild(_title);
```

Replace `game/src/Main.cs` with:
```csharp
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;

namespace OniNextgen.Game;

/// <summary>
/// Viewer entry point: data folder → start screen (Levels or Characters) → background load → fly-through with debug
/// tools, or the Characters mode.
/// </summary>
public partial class Main : Node3D
{
    private readonly Settings _settings = Settings.Load();
    private readonly ViewerArgs _args = ViewerArgs.Parse(OS.GetCmdlineUserArgs());
    private readonly Bookmarks _bookmarks = new();
    private GameData? _data;
    private LevelPicker _picker = null!;
    private LoadingScreen _loading = null!;
    private DebugOverlay _overlay = null!;
    private FreeCamera _camera = null!;
    private CharacterMode _characters = null!;
    private BuiltLevel? _level;
    private int _levelNumber;
    private MaterialMode _mode = MaterialMode.Normal;
    private int _screenshotCountdown = -1;

    public override void _Ready()
    {
        RenderingServer.SetDebugGenerateWireframes(true);
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.08f, 0.09f, 0.11f),
                // Only lit materials (the characters' lighting toggle) use the ambient light; unshaded ones ignore it.
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.5f, 0.5f, 0.55f),
            },
        });
        _camera = new FreeCamera();
        AddChild(_camera);
        _characters = new CharacterMode();
        AddChild(_characters);
        _characters.ExitRequested += ShowStartScreen;

        var ui = new CanvasLayer();
        AddChild(ui);
        _overlay = new DebugOverlay { Camera = _camera };
        ui.AddChild(_overlay);
        _loading = new LoadingScreen();
        ui.AddChild(_loading);
        _picker = new LevelPicker();
        ui.AddChild(_picker);
        _picker.LevelChosen += number => _ = LoadLevelAsync(number);
        _picker.ChangeFolderRequested += AskForFolder;
        _picker.CharactersRequested += () => _ = EnterCharactersAsync();

        StartWithConfiguredFolder();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (_characters.Visible && key.Keycode != Key.F12) return;   // the Characters mode handles its own keys
        switch (key.Keycode)
        {
            case Key.Escape:
                if (_data is not null && !_loading.Visible) _picker.Visible = !_picker.Visible;
                break;
            case Key.F1:
                _overlay.ToggleHelp();
                break;
            case Key.F2:
            {
                var viewport = GetViewport();
                viewport.DebugDraw = viewport.DebugDraw == Viewport.DebugDrawEnum.Wireframe
                    ? Viewport.DebugDrawEnum.Disabled
                    : Viewport.DebugDrawEnum.Wireframe;
                break;
            }
            case Key.F3:
                _mode = MaterialModes.Next(_mode);
                if (_level is not null) MaterialModes.Apply(_level.Slots, _mode);
                _overlay.SetMode(_mode);
                break;
            case Key.F12:
                SaveScreenshot();
                break;
            case >= Key.Key1 and <= Key.Key4:
                UseBookmark((int)(key.Keycode - Key.Key1) + 1, store: key.ShiftPressed);
                break;
        }
    }

    private void StartWithConfiguredFolder()
    {
        var fromEnvironment = System.Environment.GetEnvironmentVariable("ONI_DATA");
        if (!string.IsNullOrWhiteSpace(fromEnvironment)) OpenData(fromEnvironment, remember: false);
        else if (_settings.DataFolder is { } saved) OpenData(saved, remember: false);
        else AskForFolder();
    }

    private void AskForFolder()
    {
        if (_args.Batch)
        {
            Fail("No data folder: set ONI_DATA.");
            return;
        }
        var dialog = new FileDialog
        {
            Title = "Choose your Oni folder (or its GameDataFolder)",
            FileMode = FileDialog.FileModeEnum.OpenDir,
            Access = FileDialog.AccessEnum.Filesystem,
            UseNativeDialog = true,
        };
        dialog.DirSelected += dir =>
        {
            dialog.QueueFree();
            OpenData(dir, remember: true);
        };
        dialog.Canceled += () =>
        {
            dialog.QueueFree();
            if (_data is null) _picker.ShowNoFolder();
        };
        AddChild(dialog);
        dialog.PopupCentered(new Vector2I(900, 600));
    }

    private void OpenData(string folder, bool remember)
    {
        GameData data;
        try
        {
            data = GameData.Open(GameData.ResolveFolder(folder));
        }
        catch (Exception ex) when (ex is OniFormatException or IOException or UnauthorizedAccessException)
        {
            Fail($"'{folder}' is not a usable Oni data folder:\n\n{ex.Message}", AskForFolder);
            return;
        }

        _data?.Dispose();
        _data = data;
        if (remember)
        {
            _settings.DataFolder = folder;
            _settings.Save();
        }
        _overlay.SetData(data.Folder, data.Edition);
        GD.Print($"data: {data.Folder} ({data.Edition}), levels {string.Join(", ", data.LevelNumbers)}");
        _ = FillPickerAsync(data);
        if (_args.Character is not null) _ = RunCharacterArgsAsync();
        else if (_args.Level is int number) _ = LoadLevelAsync(number);
    }

    private async Task FillPickerAsync(GameData data)
    {
        try
        {
            _picker.ShowReading(data.Edition);
            var levels = await Task.Run(() => data.LevelNumbers.Select(n => new LevelEntry(n, ReadName(data, n))).ToList());
            if (!ReferenceEquals(data, _data)) return;
            _picker.SetLevels(levels, data.Edition);
            if (_args.Character is not null) _picker.Hide();
            if (_args.PrintLevels)
            {
                foreach (var level in levels) GD.Print($"level {level.Number}: {level.Name}");
                GetTree().Quit();
            }
        }
        catch (Exception ex)
        {
            Fail($"Could not read the level list:\n\n{ex.Message}");
        }
    }

    private static string ReadName(GameData data, int number)
    {
        try
        {
            return LevelLoader.ReadName(data, number);
        }
        catch (Exception ex) when (ex is OniFormatException or IOException)
        {
            return $"(unreadable: {ex.Message})";
        }
    }

    private async Task LoadLevelAsync(int number)
    {
        if (_data is not { } data || _loading.Visible) return;
        _picker.Hide();
        _loading.Begin($"Loading level {number}…");
        var clock = Stopwatch.StartNew();
        try
        {
            var level = await Task.Run(() => LevelLoader.Load(data, number, new LoadOptions { Progress = _loading.Report }));
            long decodeMs = clock.ElapsedMilliseconds;
            ShowLevel(level);
            long totalMs = clock.ElapsedMilliseconds;

            GD.Print($"level {number} '{level.Name}': {decodeMs} ms parse+decode, {totalMs} ms total, " +
                     $"{level.Geometry.Groups.Count} groups, {level.Geometry.TriangleCount} triangles, " +
                     $"{level.Textures.Count} textures ({level.Textures.Count(t => t is null)} missing), " +
                     $"{level.Issues.Count} issues, {level.UnresolvedPlaceholders.Count} unresolved placeholders");
            foreach (var issue in level.Issues) GD.PushWarning(issue.Message);
            _overlay.SetLevel(level, totalMs);
            if (_args.ExitAfterLoad) GetTree().Quit(level.Issues.Count == 0 ? 0 : 3);
            else if (_args.Screenshot is not null) _screenshotCountdown = _args.SettleFrames; // let rendering settle first
        }
        catch (Exception ex)
        {
            GD.PushError(ex.ToString());
            Fail($"Could not load level {number}:\n\n{ex.Message}", () => _picker.Show());
        }
        finally
        {
            _loading.End();
        }
    }

    private void ShowLevel(Level level)
    {
        _level?.Root.QueueFree();
        _level = LevelBuilder.Build(level);
        AddChild(_level.Root);
        _levelNumber = level.Number;
        MaterialModes.Apply(_level.Slots, _mode);
        _camera.Frame(_level.Bounds);
        if (_args.Camera is [var x, var y, var z, var yaw, var pitch]) _camera.SetPose(new Vector3(x, y, z), yaw, pitch);
    }

    private async Task EnterCharactersAsync()
    {
        if (_data is not { } data) return;
        _picker.Hide();
        _overlay.Hide();
        SetLevelVisible(false);
        _camera.Current = false;
        await _characters.OpenAsync(data);
    }

    private void ShowStartScreen()
    {
        _characters.Close();
        _overlay.Show();
        SetLevelVisible(true);
        _camera.Current = true;
        _picker.Show();
    }

    private void SetLevelVisible(bool visible)
    {
        if (_level is not null) _level.Root.Visible = visible;
    }

    /// <summary>--character=CLASS [--anim=NAME] [--frame=N] [--orbit=...], or --character=all (smoke run).</summary>
    private async Task RunCharacterArgsAsync()
    {
        try
        {
            await EnterCharactersAsync();
            if (_args.AllCharacters)
            {
                int built = 0;
                var failed = new List<string>();
                foreach (var entry in _characters.Catalog)
                    if (await _characters.ShowClassAsync(entry.Name)) built++;
                    else failed.Add(entry.Name);
                GD.Print($"characters: {built} built, {failed.Count} failed{(failed.Count > 0 ? ": " + string.Join(", ", failed) : "")}");
                if (_args.ExitAfterLoad) GetTree().Quit(failed.Count == 0 ? 0 : 3);
                return;
            }

            string name = _args.Character!;
            if (!await _characters.ShowClassAsync(name))
            {
                Fail($"Could not show character class '{name}'.");
                return;
            }
            if ((_args.Animation is not null || _args.Frame is not null) && !_characters.Play(_args.Animation, _args.Frame ?? 0))
            {
                Fail($"No animation '{_args.Animation}' in {name}.");
                return;
            }
            if (_args.Orbit is [var yaw, var pitch, var distance]) _characters.SetOrbit(yaw, pitch, distance);
            if (_args.ExitAfterLoad) GetTree().Quit(0);
            else if (_args.Screenshot is not null) _screenshotCountdown = _args.SettleFrames;
        }
        catch (Exception ex)
        {
            GD.PushError(ex.ToString());
            Fail($"Characters mode failed:\n\n{ex.Message}");
        }
    }

    public override void _Process(double delta)
    {
        if (_screenshotCountdown < 0 || --_screenshotCountdown > 0) return;
        _screenshotCountdown = -1;
        var path = _args.Screenshot!;
        var error = GetViewport().GetTexture().GetImage().SavePng(path);
        if (error != Error.Ok)
        {
            Fail($"Could not save screenshot to '{path}': {error}");
            return;
        }
        GD.Print($"screenshot: {path}");
        GetTree().Quit(0);
    }

    private void SaveScreenshot()
    {
        var folder = ProjectSettings.GlobalizePath("user://screenshots");
        DirAccess.MakeDirRecursiveAbsolute(folder);
        var edition = _data?.Edition.ToString() ?? "none";
        string what = _characters.Visible ? _characters.Current?.Character.ClassName ?? "characters" : $"level{_levelNumber}";
        var path = Path.Combine(folder, $"{edition}-{what}-{DateTime.Now:yyyyMMdd-HHmmss}.png");
        GetViewport().GetTexture().GetImage().SavePng(path);
        GD.Print($"screenshot: {path}");
    }

    private void UseBookmark(int slot, bool store)
    {
        if (_level is null || _data is null) return;
        string key = $"{_data.Edition}-level{_levelNumber}";
        if (store)
        {
            _bookmarks.Store(key, slot, _camera.Position, _camera.Yaw, _camera.Pitch);
            GD.Print($"bookmark {slot} saved for {key}");
        }
        else if (_bookmarks.TryGet(key, slot, out var position, out float yaw, out float pitch))
        {
            _camera.SetPose(position, yaw, pitch);
        }
    }

    private void Fail(string message, Action? then = null)
    {
        GD.PushError(message);
        if (_args.Batch)
        {
            GetTree().Quit(2);
            return;
        }
        var dialog = new AcceptDialog { Title = "oni-nextgen", DialogText = message };
        dialog.Confirmed += () => { dialog.QueueFree(); then?.Invoke(); };
        dialog.Canceled += () => { dialog.QueueFree(); then?.Invoke(); };
        AddChild(dialog);
        dialog.PopupCentered();
    }
}
```

- [ ] **Step 8: Build and verify headless**

```bash
dotnet build game/OniNextgen.Game.csproj
ONI_DATA="$ONI_DATA_AE" godot-mono --headless --path game -- --character=all --exit-after-load 2>&1 | grep -E '^characters: '
ONI_DATA="$ONI_DATA_VANILLA" godot-mono --headless --path game -- --character=all --exit-after-load 2>&1 | grep -E '^characters: '
ONI_DATA="$ONI_DATA_AE" godot-mono --headless --path game -- --character=konoko_generic --anim=KONCOMpunch_heavy --frame=12 --exit-after-load 2>&1 | grep -E '^character '
ONI_DATA="$ONI_DATA_AE" godot-mono --headless --path game -- --level=1 --exit-after-load 2>&1 | grep -E '^level '
```
Expected: `0 Error(s)`; `characters: 124 built, 0 failed`; `characters: 123 built, 0 failed`;
`character konoko_generic: body TRBSkonoko_body_high, 569 animations, idle TRAMKONOKOidle1, 0 issues, 8 unresolved placeholders`;
the usual `level 1 'EnvWarehouse': … 0 issues …` line. (Building all classes takes about 3 s.)

- [ ] **Step 9: Look at Konoko**

Screenshots stay outside the repository:
```bash
mkdir -p ~/dev/oni-legal-data/screenshots/m2
for view in "0,10,2.5:front" "90,10,2.5:side" "180,10,2.5:back"; do
  ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- --character=konoko_generic --frame=0 --orbit="${view%%:*}" \
    --screenshot="$HOME/dev/oni-legal-data/screenshots/m2/konoko-idle-${view##*:}.png"
done
```
Open the three PNGs. Expected: the left panel lists the classes and Konoko's animations (`* KONOKOidle1 (70)` selected), the overlay reads `konoko_generic · TRBSkonoko_body_high · 3,294 triangles · scale 1 · 8 unresolved` and `KONOKOidle1 · frame 0 / 70 · paused …`. The front view shows her face and the TCTF chest plate with the knee pads towards the camera; the side view shows her facing screen-left (+Z); the back view shows the TCTF backpack. Her feet rest on the grid. If she faces away in the front view, or her limbs are twisted, stop and compare against the per-frame differential (Task 10) before changing anything.

- [ ] **Step 10: Commit**

```bash
git add -A
git commit -m "Add the viewer's Characters mode: class and animation lists, playback controls, orbit camera" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 12: Viewer: characters in levels, batch watchdog and smoke script

Every level shows its placed characters in their idle pose at their spot and facing, with a toggle, optional class
labels, dimmed "not present at start" characters, a "start only" filter, a lighting toggle and unresolved placements
counted in the overlay (spec §3.4, §8.10). Unattended runs can no longer hang (milestone 1 ledger minor).

**Files:**
- Create: `game/src/LevelCharacterLayer.cs`
- Modify: `game/src/DebugOverlay.cs` (help text, characters line)
- Modify (replace): `game/src/Main.cs`, `scripts/viewer-smoke.sh`

**Interfaces:**
- Consumes: `LevelCharactersLoader.Load`, `LevelCharacters`, `CharacterPlacement` (`Position`, `Facing`, `InitiallyPresent`, `IsPlayer`) (Task 8); `CharacterBuilder`, `CharacterAssets`, `BuiltCharacter` (Task 11).
- Produces:
  - `LevelCharacterLayer` (`Root`, `Source`, `static Build(LevelCharacters, Dictionary<OniTexture, ImageTexture>)`, `Enabled`/`SetEnabled(bool)`, `Labels`/`SetLabels(bool)`, `SetStartOnly(bool)`, `SetLit(bool)`, `Summary`).
  - `DebugOverlay.SetCharacters(string summary)`.
  - Keys in level mode: F4 characters on/off, F5 labels, F6 start only, F7 character lighting. The level log line ends with `, N characters (C classes, U unresolved)`. Batch runs quit with exit code 4 after 180 s.

- [ ] **Step 1: Write the level layer**

`game/src/LevelCharacterLayer.cs`:
```csharp
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Formats.Domain;
using OniTexture = OniNextgen.Formats.Domain.Texture;

namespace OniNextgen.Game;

/// <summary>
/// The characters a level places (spec §3.4), standing in their idle pose at their spot and facing. Characters that are
/// not present at level start are dimmed. Toggles: visibility, class-name labels, "start only", lighting.
/// </summary>
public sealed class LevelCharacterLayer
{
    private readonly List<(CharacterPlacement Placement, BuiltCharacter Built)> _placed = new();
    private readonly List<CharacterAssets> _assets = new();
    private bool _startOnly;

    private LevelCharacterLayer(LevelCharacters source) => Source = source;

    public Node3D Root { get; } = new() { Name = "Characters" };
    public LevelCharacters Source { get; }

    public static LevelCharacterLayer Build(LevelCharacters characters, Dictionary<OniTexture, ImageTexture> textures)
    {
        var layer = new LevelCharacterLayer(characters);
        var assets = characters.Classes.ToDictionary(c => c.Key, c => CharacterBuilder.Prepare(c.Value, textures));
        layer._assets.AddRange(assets.Values);
        foreach (var placement in characters.Placements)
        {
            if (!assets.TryGetValue(placement.ClassName, out var classAssets)) continue;   // unresolved: counted, not shown
            var built = CharacterBuilder.Instantiate(classAssets, dimmed: !placement.InitiallyPresent);
            built.Root.Name = $"{placement.Id}_{placement.ClassName}";
            built.Root.Position = BuiltCharacter.ToGodot(OniSpace.ToEngine(placement.Position));
            built.Root.Quaternion = BuiltCharacter.ToGodot(OniSpace.ToEngine(placement.Facing));
            built.Label = new Label3D
            {
                Text = placement.ClassName + (placement.IsPlayer ? " (player)" : placement.InitiallyPresent ? "" : " (not present at start)"),
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                NoDepthTest = true,
                FontSize = 48,
                PixelSize = 0.004f,
                Position = new Vector3(0, 2.0f * classAssets.Character.BodyScale, 0),
                Modulate = placement.IsPlayer ? new Color(1, 0.85f, 0.2f) : placement.InitiallyPresent ? Colors.White : new Color(0.6f, 0.6f, 0.6f),
                Visible = false,
            };
            built.Root.AddChild(built.Label);
            layer.Root.AddChild(built.Root);
            layer._placed.Add((placement, built));
        }
        return layer;
    }

    /// <summary>The F4 toggle; the root is also hidden while the Characters mode is shown.</summary>
    public bool Enabled { get; private set; } = true;

    public void SetEnabled(bool on)
    {
        Enabled = on;
        Root.Visible = on;
    }

    public bool Labels { get; private set; }

    public void SetLabels(bool on)
    {
        Labels = on;
        foreach (var (_, built) in _placed) built.Label!.Visible = on;
    }

    /// <summary>Shows only the characters present at level start (the player and a few others).</summary>
    public void SetStartOnly(bool on)
    {
        _startOnly = on;
        foreach (var (placement, built) in _placed) built.Root.Visible = !on || placement.InitiallyPresent;
    }

    public void SetLit(bool lit)
    {
        foreach (var assets in _assets) assets.SetLit(lit);
    }

    public string Summary
    {
        get
        {
            int notPresent = _placed.Count(p => !p.Placement.InitiallyPresent);
            int shown = _startOnly ? _placed.Count - notPresent : _placed.Count;
            return $"characters {(Enabled ? "on" : "off")}: {shown} shown of {Source.Placements.Count} placed " +
                   $"({notPresent} not present at start{(_startOnly ? ", hidden" : ", dimmed")}) · {Source.Unresolved.Count} unresolved" +
                   $" · {Source.Classes.Count} classes";
        }
    }
}
```

- [ ] **Step 2: Show the characters line in the overlay**

In `game/src/DebugOverlay.cs`:
- replace the second line of `HelpText` with
```csharp
        "Esc levels · F1 help · F2 wireframe · F3 material mode · F12 screenshot · 1-4 bookmark · Shift+1-4 save bookmark\n" +
        "F4 characters on/off · F5 labels · F6 start only · F7 character lighting";
```
- add the field `private string _characters = "";` after `private string _mode = MaterialMode.Normal.ToString();`;
- add after `SetMode`:
```csharp

    public void SetCharacters(string summary) => _characters = summary;
```
- in `_Process`, replace the last line of the `_stats.Text` expression, `$"camera {position.X:0.0} {position.Y:0.0} {position.Z:0.0}\n{_level}\n{_data}";`, with
```csharp
            $"camera {position.X:0.0} {position.Y:0.0} {position.Z:0.0}\n{_level}\n" +
            (_characters.Length > 0 ? _characters + "\n" : "") + _data;
```

- [ ] **Step 3: Load and show level characters in `Main`**

Replace `game/src/Main.cs` with:
```csharp
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniTexture = OniNextgen.Formats.Domain.Texture;

namespace OniNextgen.Game;

/// <summary>
/// Viewer entry point: data folder → start screen (Levels or Characters) → background load → fly-through with debug
/// tools and placed characters, or the Characters mode.
/// </summary>
public partial class Main : Node3D
{
    /// <summary>Unattended runs (--exit-after-load, --screenshot, --print-levels) quit with exit code 4 after this long.</summary>
    private const double BatchTimeoutSeconds = 180;

    private readonly Settings _settings = Settings.Load();
    private readonly ViewerArgs _args = ViewerArgs.Parse(OS.GetCmdlineUserArgs());
    private readonly Bookmarks _bookmarks = new();
    private GameData? _data;
    private LevelPicker _picker = null!;
    private LoadingScreen _loading = null!;
    private DebugOverlay _overlay = null!;
    private FreeCamera _camera = null!;
    private CharacterMode _characters = null!;
    private BuiltLevel? _level;
    private LevelCharacterLayer? _levelCharacters;
    private int _levelNumber;
    private MaterialMode _mode = MaterialMode.Normal;
    private bool _charactersLit;
    private bool _startOnly;
    private int _screenshotCountdown = -1;
    private readonly Dictionary<OniTexture, ImageTexture> _characterTextures = new();

    public override void _Ready()
    {
        RenderingServer.SetDebugGenerateWireframes(true);
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.08f, 0.09f, 0.11f),
                // Only lit materials (the characters' lighting toggle) use the ambient light; unshaded ones ignore it.
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.5f, 0.5f, 0.55f),
            },
        });
        _camera = new FreeCamera();
        AddChild(_camera);
        _characters = new CharacterMode();
        AddChild(_characters);
        _characters.ExitRequested += ShowStartScreen;

        var ui = new CanvasLayer();
        AddChild(ui);
        _overlay = new DebugOverlay { Camera = _camera };
        ui.AddChild(_overlay);
        _loading = new LoadingScreen();
        ui.AddChild(_loading);
        _picker = new LevelPicker();
        ui.AddChild(_picker);
        _picker.LevelChosen += number => _ = LoadLevelAsync(number);
        _picker.ChangeFolderRequested += AskForFolder;
        _picker.CharactersRequested += () => _ = EnterCharactersAsync();

        if (_args.Batch)
            GetTree().CreateTimer(BatchTimeoutSeconds).Timeout += () =>
            {
                GD.PushError($"batch run did not finish within {BatchTimeoutSeconds} s");
                GetTree().Quit(4);
            };
        StartWithConfiguredFolder();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (_characters.Visible && key.Keycode != Key.F12) return;   // the Characters mode handles its own keys
        switch (key.Keycode)
        {
            case Key.Escape:
                if (_data is not null && !_loading.Visible) _picker.Visible = !_picker.Visible;
                break;
            case Key.F1:
                _overlay.ToggleHelp();
                break;
            case Key.F2:
            {
                var viewport = GetViewport();
                viewport.DebugDraw = viewport.DebugDraw == Viewport.DebugDrawEnum.Wireframe
                    ? Viewport.DebugDrawEnum.Disabled
                    : Viewport.DebugDrawEnum.Wireframe;
                break;
            }
            case Key.F3:
                _mode = MaterialModes.Next(_mode);
                if (_level is not null) MaterialModes.Apply(_level.Slots, _mode);
                _overlay.SetMode(_mode);
                break;
            case Key.F4 when _levelCharacters is not null:
                _levelCharacters.SetEnabled(!_levelCharacters.Enabled);
                _overlay.SetCharacters(_levelCharacters.Summary);
                break;
            case Key.F5 when _levelCharacters is not null:
                _levelCharacters.SetLabels(!_levelCharacters.Labels);
                break;
            case Key.F6 when _levelCharacters is not null:
                _startOnly = !_startOnly;
                _levelCharacters.SetStartOnly(_startOnly);
                _overlay.SetCharacters(_levelCharacters.Summary);
                break;
            case Key.F7 when _levelCharacters is not null:
                _charactersLit = !_charactersLit;
                _levelCharacters.SetLit(_charactersLit);
                break;
            case Key.F12:
                SaveScreenshot();
                break;
            case >= Key.Key1 and <= Key.Key4:
                UseBookmark((int)(key.Keycode - Key.Key1) + 1, store: key.ShiftPressed);
                break;
        }
    }

    private void StartWithConfiguredFolder()
    {
        var fromEnvironment = System.Environment.GetEnvironmentVariable("ONI_DATA");
        if (!string.IsNullOrWhiteSpace(fromEnvironment)) OpenData(fromEnvironment, remember: false);
        else if (_settings.DataFolder is { } saved) OpenData(saved, remember: false);
        else AskForFolder();
    }

    private void AskForFolder()
    {
        if (_args.Batch)
        {
            Fail("No data folder: set ONI_DATA.");
            return;
        }
        var dialog = new FileDialog
        {
            Title = "Choose your Oni folder (or its GameDataFolder)",
            FileMode = FileDialog.FileModeEnum.OpenDir,
            Access = FileDialog.AccessEnum.Filesystem,
            UseNativeDialog = true,
        };
        dialog.DirSelected += dir =>
        {
            dialog.QueueFree();
            OpenData(dir, remember: true);
        };
        dialog.Canceled += () =>
        {
            dialog.QueueFree();
            if (_data is null) _picker.ShowNoFolder();
        };
        AddChild(dialog);
        dialog.PopupCentered(new Vector2I(900, 600));
    }

    private void OpenData(string folder, bool remember)
    {
        GameData data;
        try
        {
            data = GameData.Open(GameData.ResolveFolder(folder));
        }
        catch (Exception ex) when (ex is OniFormatException or IOException or UnauthorizedAccessException)
        {
            Fail($"'{folder}' is not a usable Oni data folder:\n\n{ex.Message}", AskForFolder);
            return;
        }

        _data?.Dispose();
        _data = data;
        if (remember)
        {
            _settings.DataFolder = folder;
            _settings.Save();
        }
        _overlay.SetData(data.Folder, data.Edition);
        GD.Print($"data: {data.Folder} ({data.Edition}), levels {string.Join(", ", data.LevelNumbers)}");
        _ = FillPickerAsync(data);
        if (_args.Character is not null) _ = RunCharacterArgsAsync();
        else if (_args.Level is int number) _ = LoadLevelAsync(number);
    }

    private async Task FillPickerAsync(GameData data)
    {
        try
        {
            _picker.ShowReading(data.Edition);
            var levels = await Task.Run(() => data.LevelNumbers.Select(n => new LevelEntry(n, ReadName(data, n))).ToList());
            if (!ReferenceEquals(data, _data)) return;
            _picker.SetLevels(levels, data.Edition);
            if (_args.Character is not null) _picker.Hide();
            if (_args.PrintLevels)
            {
                foreach (var level in levels) GD.Print($"level {level.Number}: {level.Name}");
                GetTree().Quit();
            }
        }
        catch (Exception ex)
        {
            Fail($"Could not read the level list:\n\n{ex.Message}");
        }
    }

    private static string ReadName(GameData data, int number)
    {
        try
        {
            return LevelLoader.ReadName(data, number);
        }
        catch (Exception ex) when (ex is OniFormatException or IOException)
        {
            return $"(unreadable: {ex.Message})";
        }
    }

    private async Task LoadLevelAsync(int number)
    {
        if (_data is not { } data || _loading.Visible) return;
        _picker.Hide();
        _loading.Begin($"Loading level {number}…");
        var clock = Stopwatch.StartNew();
        try
        {
            var (level, characters) = await Task.Run(() =>
            {
                var loaded = LevelLoader.Load(data, number, new LoadOptions { Progress = p => _loading.Report(0.8f * p) });
                var placed = LevelCharactersLoader.Load(data, number, new LoadOptions { Progress = p => _loading.Report(0.8f + 0.2f * p) });
                return (loaded, placed);
            });
            long decodeMs = clock.ElapsedMilliseconds;
            ShowLevel(level, characters);
            long totalMs = clock.ElapsedMilliseconds;

            int issues = level.Issues.Count + characters.Issues.Count;
            GD.Print($"level {number} '{level.Name}': {decodeMs} ms parse+decode, {totalMs} ms total, " +
                     $"{level.Geometry.Groups.Count} groups, {level.Geometry.TriangleCount} triangles, " +
                     $"{level.Textures.Count} textures ({level.Textures.Count(t => t is null)} missing), " +
                     $"{issues} issues, {level.UnresolvedPlaceholders.Count} unresolved placeholders, " +
                     $"{characters.Placements.Count} characters ({characters.Classes.Count} classes, {characters.Unresolved.Count} unresolved)");
            foreach (var issue in level.Issues.Concat(characters.Issues)) GD.PushWarning(issue.Message);
            _overlay.SetLevel(level, totalMs);
            if (_args.ExitAfterLoad) GetTree().Quit(issues == 0 ? 0 : 3);
            else if (_args.Screenshot is not null) _screenshotCountdown = _args.SettleFrames; // let rendering settle first
        }
        catch (Exception ex)
        {
            GD.PushError(ex.ToString());
            Fail($"Could not load level {number}:\n\n{ex.Message}", () => _picker.Show());
        }
        finally
        {
            _loading.End();
        }
    }

    private void ShowLevel(Level level, LevelCharacters characters)
    {
        _level?.Root.QueueFree();
        _levelCharacters?.Root.QueueFree();
        _characterTextures.Clear();
        _level = LevelBuilder.Build(level);
        AddChild(_level.Root);
        _levelCharacters = LevelCharacterLayer.Build(characters, _characterTextures);
        AddChild(_levelCharacters.Root);
        _levelCharacters.SetStartOnly(_startOnly);
        _levelCharacters.SetLit(_charactersLit);
        _overlay.SetCharacters(_levelCharacters.Summary);
        _levelNumber = level.Number;
        MaterialModes.Apply(_level.Slots, _mode);
        _camera.Frame(_level.Bounds);
        if (_args.Camera is [var x, var y, var z, var yaw, var pitch]) _camera.SetPose(new Vector3(x, y, z), yaw, pitch);
    }

    private async Task EnterCharactersAsync()
    {
        if (_data is not { } data) return;
        _picker.Hide();
        _overlay.Hide();
        SetLevelVisible(false);
        _camera.Current = false;
        await _characters.OpenAsync(data);
    }

    private void ShowStartScreen()
    {
        _characters.Close();
        _overlay.Show();
        SetLevelVisible(true);
        _camera.Current = true;
        _picker.Show();
    }

    private void SetLevelVisible(bool visible)
    {
        if (_level is not null) _level.Root.Visible = visible;
        if (_levelCharacters is not null) _levelCharacters.Root.Visible = visible && _levelCharacters.Enabled;
    }

    /// <summary>--character=CLASS [--anim=NAME] [--frame=N] [--orbit=...], or --character=all (smoke run).</summary>
    private async Task RunCharacterArgsAsync()
    {
        try
        {
            await EnterCharactersAsync();
            if (_args.AllCharacters)
            {
                int built = 0;
                var failed = new List<string>();
                foreach (var entry in _characters.Catalog)
                    if (await _characters.ShowClassAsync(entry.Name)) built++;
                    else failed.Add(entry.Name);
                GD.Print($"characters: {built} built, {failed.Count} failed{(failed.Count > 0 ? ": " + string.Join(", ", failed) : "")}");
                if (_args.ExitAfterLoad) GetTree().Quit(failed.Count == 0 ? 0 : 3);
                return;
            }

            string name = _args.Character!;
            if (!await _characters.ShowClassAsync(name))
            {
                Fail($"Could not show character class '{name}'.");
                return;
            }
            if ((_args.Animation is not null || _args.Frame is not null) && !_characters.Play(_args.Animation, _args.Frame ?? 0))
            {
                Fail($"No animation '{_args.Animation}' in {name}.");
                return;
            }
            if (_args.Orbit is [var yaw, var pitch, var distance]) _characters.SetOrbit(yaw, pitch, distance);
            if (_args.ExitAfterLoad) GetTree().Quit(0);
            else if (_args.Screenshot is not null) _screenshotCountdown = _args.SettleFrames;
        }
        catch (Exception ex)
        {
            GD.PushError(ex.ToString());
            Fail($"Characters mode failed:\n\n{ex.Message}");
        }
    }

    public override void _Process(double delta)
    {
        if (_screenshotCountdown < 0 || --_screenshotCountdown > 0) return;
        _screenshotCountdown = -1;
        var path = _args.Screenshot!;
        var error = GetViewport().GetTexture().GetImage().SavePng(path);
        if (error != Error.Ok)
        {
            Fail($"Could not save screenshot to '{path}': {error}");
            return;
        }
        GD.Print($"screenshot: {path}");
        GetTree().Quit(0);
    }

    private void SaveScreenshot()
    {
        var folder = ProjectSettings.GlobalizePath("user://screenshots");
        DirAccess.MakeDirRecursiveAbsolute(folder);
        var edition = _data?.Edition.ToString() ?? "none";
        string what = _characters.Visible ? _characters.Current?.Character.ClassName ?? "characters" : $"level{_levelNumber}";
        var path = Path.Combine(folder, $"{edition}-{what}-{DateTime.Now:yyyyMMdd-HHmmss}.png");
        GetViewport().GetTexture().GetImage().SavePng(path);
        GD.Print($"screenshot: {path}");
    }

    private void UseBookmark(int slot, bool store)
    {
        if (_level is null || _data is null) return;
        string key = $"{_data.Edition}-level{_levelNumber}";
        if (store)
        {
            _bookmarks.Store(key, slot, _camera.Position, _camera.Yaw, _camera.Pitch);
            GD.Print($"bookmark {slot} saved for {key}");
        }
        else if (_bookmarks.TryGet(key, slot, out var position, out float yaw, out float pitch))
        {
            _camera.SetPose(position, yaw, pitch);
        }
    }

    private void Fail(string message, Action? then = null)
    {
        GD.PushError(message);
        if (_args.Batch)
        {
            GetTree().Quit(2);
            return;
        }
        var dialog = new AcceptDialog { Title = "oni-nextgen", DialogText = message };
        dialog.Confirmed += () => { dialog.QueueFree(); then?.Invoke(); };
        dialog.Canceled += () => { dialog.QueueFree(); then?.Invoke(); };
        AddChild(dialog);
        dialog.PopupCentered();
    }
}
```

- [ ] **Step 4: Extend the smoke script**

Replace `scripts/viewer-smoke.sh` with:
```bash
#!/usr/bin/env bash
# Loads every level of both data sets in the headless viewer (geometry, textures and placed characters), then builds
# every character class in the Characters mode; prints one result line per level and one per data set.
set -euo pipefail
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
: "${ONI_DATA_AE:?set ONI_DATA_AE}"
: "${ONI_DATA_VANILLA:?set ONI_DATA_VANILLA}"
root="$(cd "$(dirname "$0")/.." && pwd)"
status=0

run() {
  local set="$1" folder="$2" label="$3" pattern="$4"
  shift 4
  local out code
  if out="$(ONI_DATA="$folder" "$GODOT" --headless --path "$root/game" -- "$@" 2>&1)"; then
    echo "[$set] $(echo "$out" | grep -E "$pattern" | tail -1)"
  else
    code=$?
    echo "[$set] $label FAILED (exit $code)"
    echo "$out" | tail -20
    status=1
  fi
}

for set in AE VANILLA; do
  var="ONI_DATA_$set"
  folder="${!var}"
  for dat in "$folder"/level*_Final.dat; do
    n="$(basename "$dat" | sed -E 's/^level([0-9]+)_Final\.dat$/\1/')"
    [ "$n" = "0" ] && continue
    run "$set" "$folder" "level $n" '^level [0-9]+ ' --level="$n" --exit-after-load
  done
  run "$set" "$folder" "characters" '^characters: ' --character=all --exit-after-load
done
exit $status
```

- [ ] **Step 5: Build and run the smoke script**

```bash
dotnet build game/OniNextgen.Game.csproj
scripts/viewer-smoke.sh
```
Expected: `0 Error(s)`, then 30 lines and exit 0: 14 per data set like
`[AE] level 8 'tctf': … 0 issues, 0 unresolved placeholders, 138 characters (36 classes, 0 unresolved)`
(vanilla level 18: `91 characters (19 classes, 2 unresolved)`), and `[AE] characters: 124 built, 0 failed`,
`[VANILLA] characters: 123 built, 0 failed`. Each level takes well under a second.

- [ ] **Step 6: Look at a level's player start**

The player start of AE level 1 is `#8658 konoko_generic 'char_0' at <-1100.9513, -340, -126.318726> facing 172.33698 IsPlayer`
(from `dotnet run --project src/OniNextgen.Tools -- --data "$ONI_DATA_AE" info 1 BINACJBOCharacter`, section "present at
start"). A free-camera pose looking at a character from 3 m in front of it is `x + 3·sin Y, y + 1.2, z + 3·cos Y, Y, -0.15`
with x, y, z the position × 0.1 and Y the facing in radians (the free camera looks along (−sin yaw, 0, −cos yaw)):
```bash
ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- --level=1 --camera=-109.69,-32.8,-15.61,3.0078,-0.15 \
  --screenshot="$HOME/dev/oni-legal-data/screenshots/m2/ae-level1-player.png"
```
Expected: Konoko stands on the warehouse floor facing the camera, undimmed (she is present at start), and the overlay
shows `characters on: 58 shown of 58 placed (57 not present at start, dimmed) · 0 unresolved · 18 classes`.

- [ ] **Step 7: Commit**

```bash
git add -A
git commit -m "Show placed characters in levels with labels, start-only filter and lighting; batch watchdog" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 13: Visual verification, the scale note and documentation

**Executed by an agent judging screenshots; the user's sign-off stays pending, as in milestone 1.** Done-when 4 ("the
motion looks right") and 5 (placed characters at the right spot and facing, 60+ FPS) are judged here, and Done-when 6
is written down.

**Files:**
- Modify: `docs/viewer-checklist.md` (append a milestone 2 section)
- Modify: `docs/formats/environment.md` ("Coordinates", the `Scale:` bullet), `src/OniNextgen.Formats/Domain/OniSpace.cs` (`Scale` comment)
- Modify (replace): `README.md`
- Modify only if the decision table in Step 4 requires it: `src/OniNextgen.Formats/Domain/Placements.cs`, `src/OniNextgen.Formats/Domain/Pose.cs`, `game/src/CharacterBuilder.cs`, with a synthetic test first

**Interfaces:**
- Consumes: everything above. Produces no new APIs.

- [ ] **Step 1: Baseline**

```bash
dotnet test
scripts/viewer-smoke.sh
```
Expected: all tests PASS (real-data tests included); 30 smoke lines, exit 0.

- [ ] **Step 2: Screenshot the fixed character poses**

All files go to `~/dev/oni-legal-data/screenshots/m2/` (outside the repository). Each line is `class|animation|frame|orbit|file`; an empty animation means the idle:
```bash
shots="$HOME/dev/oni-legal-data/screenshots/m2"; mkdir -p "$shots"
while IFS='|' read -r class anim frame orbit file; do
  args=(--character="$class" --frame="$frame" --orbit="$orbit" --screenshot="$shots/$file.png")
  [ -n "$anim" ] && args+=(--anim="$anim")
  ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- "${args[@]}" < /dev/null > /dev/null 2>&1 || echo "FAILED: $file"
done <<'EOF'
konoko_generic||0|0,10,2.5|ae-konoko-idle-front
konoko_generic||35|90,10,2.5|ae-konoko-idle-side-f35
konoko_generic|KONOKOrun_lt|10|90,10,3.5|ae-konoko-run-f10
konoko_generic|KONOKOwalk_lt|15|90,10,3.5|ae-konoko-walk-f15
konoko_generic|KONCOMpunch_heavy|12|60,10,3.5|ae-konoko-punch-heavy-f12
konoko_generic|KONCOMthrow_fw_p|40|60,10,4|ae-konoko-throw-fw-p-f40
konoko_generic|KONOKObullet_chest1|10|20,10,2.5|ae-konoko-overlay-bullet-chest1-f10
striker_easy_1||0|0,10,3|ae-striker-idle
ninja_med_1||0|0,10,3|ae-ninja-idle
mutantmuro||0|0,10,5|ae-mutantmuro-idle-scale-1.75
SH_dream_lab||0|0,10,25|ae-SH-dream-lab-idle-scale-7
striker_dream_lab||0|0,10,2|ae-striker-dream-lab-idle-scale-0.5
EOF
ONI_DATA="$ONI_DATA_VANILLA" godot-mono --path game -- --character=konoko_generic --frame=0 --orbit=0,10,2.5 \
  --screenshot="$shots/vanilla-konoko-idle-front.png"
```
Expected: 13 PNGs, no `FAILED` line.

- [ ] **Step 3: Screenshot every level's player start and measure FPS**

```bash
for set in AE VANILLA; do
  var="ONI_DATA_$set"; folder="${!var}"
  for n in 1 2 3 4 6 8 9 10 11 12 13 14 18 19; do
    line=$(dotnet run --project src/OniNextgen.Tools -- --data "$folder" info "$n" BINACJBOCharacter | grep -m1 'IsPlayer')
    cam=$(python3 -c "import re,math,sys; m=re.search(r'at <([-0-9.E]+), ([-0-9.E]+), ([-0-9.E]+)> facing ([-0-9.E]+)', sys.argv[1]); x,y,z,f=map(float,m.groups()); r=math.radians(f); print(f'{x*0.1+3*math.sin(r):.2f},{y*0.1+1.2:.2f},{z*0.1+3*math.cos(r):.2f},{r:.4f},-0.15')" "$line")
    ONI_DATA="$folder" godot-mono --path game -- --level="$n" --camera="$cam" \
      --screenshot="$shots/$(echo $set | tr A-Z a-z)-level$n-player.png" > /dev/null 2>&1 || echo "FAILED: $set $n"
  done
done
ONI_DATA="$ONI_DATA_AE" godot-mono --path game -- --level=8 --settle=300 --screenshot="$shots/ae-level8-fps.png"
ONI_DATA="$ONI_DATA_VANILLA" godot-mono --path game -- --level=18 --settle=300 --screenshot="$shots/vanilla-level18-fps.png"
```
Expected: 28 player-start PNGs and two FPS PNGs, no `FAILED` line. The camera stands 3 m in front of the player start,
1.2 m above the floor point, looking back at it (free-camera yaw equals the facing; see Task 12 Step 6).

- [ ] **Step 4: Judge the screenshots**

Open every PNG. For each, decide OK or not and apply this table. Change **only** what you observe, write a synthetic
test that pins the change first, rerun `dotnet test` and the affected screenshots, and record the before/after file names.

| What you see | Cause | Change |
|---|---|---|
| The player starts (or most placed characters) face the camera's back, i.e. away from the 3 m camera | facing sign | `CharacterPlacement.Facing`: use `-FacingDegrees`; update `Placements_keep_only_the_facing_about_Y` to the new forward |
| In the Characters mode the front view shows Konoko's back | engine conversion of the character frame | do not touch `OniSpace`; compare `BuiltCharacter.Apply` against `Pose.World` (the per-frame differential in Task 10 proves the pose itself) |
| Limbs twisted, elbows/knees bending the wrong way, although Task 10 passes | rotation conversion to Godot | check `BuiltCharacter.ToGodot(Quaternion)` argument order (`x, y, z, w`) |
| `bullet_chest1` bends the chest unnaturally (e.g. folds backwards) while the idle is fine | overlay composition ruling (Task 6) | try "used bones are replaced too" in `PoseSampler.ApplyOverlay` with a test, and keep whichever looks natural; record it in animations.md "Sampling" |
| A placed character floats above or sinks into the floor by more than a hand's width | root height or body scale | compare `IdlePose.Root.Y` with the TRAM height track; check `Instantiate` scales the `Body` node, not the root |
| Holes in a character texture | alpha rule | check `Texture.AlphaIsOpacity` for that texture (Task 1) |
| A texture on the wrong side (left/right) | TRMA order | compare with the sided names in docs/formats/characters.md "TRMA" |
| `SH_dream_lab` (scale 7) floats high above the floor | its mesh starts 2.3 units above its idle's floor; uniform scaling multiplies that | not a bug in milestone 2: note it as a finding (the giant appears only in the dream level) |
| FPS below 60 on level 8 | too many draw calls | note it; milestone 7 batches meshes (a `MultiMesh` per class and part) |

- [ ] **Step 5: Record the results in the checklist**

Append to `docs/viewer-checklist.md` (fill every `<…>` with what you saw; leave no placeholder):
```markdown

# Viewer checklist: milestone 2 (characters)

Visual judgments made by Claude from screenshots on <date>; pending user review.

Date: <date> · Machine: Apple M1 Max · Godot 4.7.2 · Commit: <sha>

Screenshots: `oni-legal-data/screenshots/m2/` (not committed). Numbers from `scripts/viewer-smoke.sh` and the real-data
tests: 124 AE and 566 vanilla class copies build, 974 placements per data set, 2 unresolved (vanilla level 18
`striker_easy_1`), every TRAM decodes and samples finitely, Konoko's body and five animations match OniSplit per frame.

## Characters mode
| Check | Result | Screenshot | Notes |
|---|---|---|---|
| Konoko assembled correctly (no overlapping or detached parts) | <OK/…> | ae-konoko-idle-front.png | |
| Textures on the right parts (face, sided shoulders, hands) | <OK/…> | ae-konoko-idle-front.png, ae-konoko-idle-side-f35.png | |
| Faces +Z (front view shows the face) | <OK/…> | ae-konoko-idle-front.png | |
| Idle looks natural | <OK/…> | ae-konoko-idle-side-f35.png | |
| Run looks natural, travels forward with root motion | <OK/…> | ae-konoko-run-f10.png | |
| Walk | <OK/…> | ae-konoko-walk-f15.png | |
| Punch (KONCOMpunch_heavy) | <OK/…> | ae-konoko-punch-heavy-f12.png | |
| Throw (KONCOMthrow_fw_p) | <OK/…> | ae-konoko-throw-fw-p-f40.png | |
| Overlay over the idle (KONOKObullet_chest1) | <OK/…> | ae-konoko-overlay-bullet-chest1-f10.png | |
| Other classes (striker, ninja) | <OK/…> | ae-striker-idle.png, ae-ninja-idle.png | |
| Body size (mutantmuro 1.75, SH_dream_lab 7, striker_dream_lab 0.5) | <OK/…> | ae-mutantmuro-idle-scale-1.75.png, … | |
| Vanilla Konoko identical to AE | <OK/…> | vanilla-konoko-idle-front.png | |
| Lighting toggle (L), play/pause, step, speed, loop, root motion, filter | pending user (needs interaction) | | |

## Characters in levels (player start, camera 3 m in front)
| Set | Level | Player stands on the floor | Faces the camera | Undimmed | Notes |
|---|---|---|---|---|---|
| AE | 1 | <…> | <…> | <…> | ae-level1-player.png |
| AE | 2 | <…> | <…> | <…> | |
| AE | 3 | <…> | <…> | <…> | |
| AE | 4 | <…> | <…> | <…> | |
| AE | 6 | <…> | <…> | <…> | |
| AE | 8 | <…> | <…> | <…> | |
| AE | 9 | <…> | <…> | <…> | |
| AE | 10 | <…> | <…> | <…> | |
| AE | 11 | <…> | <…> | <…> | |
| AE | 12 | <…> | <…> | <…> | |
| AE | 13 | <…> | <…> | <…> | |
| AE | 14 | <…> | <…> | <…> | |
| AE | 18 | <…> | <…> | <…> | |
| AE | 19 | <…> | <…> | <…> | |
| Vanilla | 1 | <…> | <…> | <…> | |
| Vanilla | 2 | <…> | <…> | <…> | |
| Vanilla | 3 | <…> | <…> | <…> | |
| Vanilla | 4 | <…> | <…> | <…> | |
| Vanilla | 6 | <…> | <…> | <…> | |
| Vanilla | 8 | <…> | <…> | <…> | |
| Vanilla | 9 | <…> | <…> | <…> | |
| Vanilla | 10 | <…> | <…> | <…> | |
| Vanilla | 11 | <…> | <…> | <…> | |
| Vanilla | 12 | <…> | <…> | <…> | |
| Vanilla | 13 | <…> | <…> | <…> | |
| Vanilla | 14 | <…> | <…> | <…> | |
| Vanilla | 18 | <…> | <…> | <…> | overlay: 2 unresolved |
| Vanilla | 19 | <…> | <…> | <…> | |

FPS with all placed characters (overlay after 300 frames): AE level 8 (138 characters) <…>, vanilla level 18 <…>.

## Findings
- <every deviation, fix (with before/after screenshot names) or note for a later milestone>
```

- [ ] **Step 6: Write the scale decision down**

In `docs/formats/environment.md`, section "Coordinates", append to the `- Scale:` bullet (after `so the round 0.1 stays.`):
```markdown
  **Settled in milestone 2 with Konoko** (spec §8.11): her idle frame 0 mesh spans 17.1 units from sole to crown with
  her feet on the floor point (`Konoko_idle_is_about_17_units_tall`), i.e. 1.71 m, and the TRAM position track's
  precomputed toe-to-head height is 18.31 units (1.83 m). A 1.7–1.8 m woman next to 3.3 m doors confirms 0.1.
```
In `src/OniNextgen.Formats/Domain/OniSpace.cs`, replace `/// <summary>Engine metres per Oni unit.</summary>` with:
```csharp
    /// <summary>Engine metres per Oni unit. Settled with Konoko (17.1 units → 1.71 m), docs/formats/environment.md.</summary>
```

- [ ] **Step 7: Update the README**

Replace `README.md` with:
````markdown
# oni-nextgen

A non-commercial, cross-platform engine remaster for Bungie's *Oni* (2001), built with Godot 4 and C#.
**No game data is included.** You need your own copy of Oni; the engine reads its `GameDataFolder`.

## Layout
- `src/OniNextgen.Formats`: reads Oni's `.dat`/`.raw` files: levels, textures, characters, animations (no Godot dependency)
- `src/OniNextgen.Tools`: `onitool`, a CLI for inspecting game data
- `tests/OniNextgen.Formats.Tests`: unit tests, plus real-data tests that run when the env vars below are set
- `game/`: the Godot 4 (.NET) project (currently a level and character viewer)
- `docs/`: specs, plans, format notes, viewer checklists

## Setup
- .NET SDK 8 or newer, Godot 4.7.2 .NET build (`brew install --cask godot-mono`), Rider.
- The .NET SDK may be installed without admin rights into `~/.dotnet`. In that case, `export PATH="$HOME/.dotnet:$PATH" DOTNET_ROOT="$HOME/.dotnet"` before running `dotnet` or Godot.
- Environment (adjust paths to your copy):
```bash
export ONI_DATA="$HOME/dev/oni-legal-data/Oni/AE/GameDataFolder"          # viewer + onitool
export ONI_DATA_AE="$HOME/dev/oni-legal-data/Oni/AE/GameDataFolder"       # real-data tests
export ONI_DATA_VANILLA="$HOME/dev/oni-legal-data/Oni/GameDataFolder"     # real-data tests
export ONI_REFERENCE="$HOME/dev/oni-legal-data/reference"                 # OniSplit exports (outside repo)
export ONISPLIT="$HOME/dev/oni-legal-data/Oni/AE/Tools/OniSplit.exe"      # needs mono
```

## Commands
```bash
dotnet test                                   # unit tests (+ real-data tests if env vars set)
scripts/make-reference.sh                     # one-time OniSplit reference export
dotnet run --project src/OniNextgen.Tools -- list 1
dotnet run --project src/OniNextgen.Tools -- export-char konoko_generic out/konoko
```

## Run the viewer
1. Build the C# first: `dotnet build game/OniNextgen.Game.csproj` (with the `~/.dotnet` PATH above if you use it).
2. Open `game/project.godot` in Godot .NET 4.7.2, or run `godot-mono --path game`.

On first run the viewer asks for your Oni folder (or its `GameDataFolder`) and remembers it. Set `ONI_DATA` to override the
saved folder, for example `ONI_DATA="$ONI_DATA_AE" godot-mono --path game`. Press F1 in the viewer for the controls.
A Godot launched from the macOS GUI does not see your shell's `ONI_DATA`, so the folder picker is used instead.

The start screen has two modes:
- **Levels**: fly through a level (WASD, Q/E, right mouse to look). Placed characters stand at their spots in their idle
  pose; characters that are not present at level start are dimmed. F4 characters on/off, F5 class labels, F6 only the
  characters present at start, F7 character lighting.
- **Characters**: pick a class and an animation (type in the filter box). Space play/pause, Left/Right step a frame,
  the slider sets the speed (0.1×–2×), Loop and Root motion check boxes, L lighting, right mouse drag orbits, the wheel
  zooms, Esc goes back. Overlay animations (recoils, hits) play on top of the idle.

Scripted runs (arguments after `--`): `--level=N`, `--exit-after-load`, `--print-levels`, `--camera=x,y,z,yaw,pitch`,
`--screenshot=PATH` (needs a window), `--settle=N` (frames before the screenshot), `--character=CLASS` (or `all` with
`--exit-after-load`), `--anim=NAME`, `--frame=N`, `--orbit=yaw,pitch,distance`. Unattended runs give up after 180 s.

Caveats:
- The Godot editor builds C# with the system dotnet (`/usr/local/share/dotnet`, currently 6.0) and ignores `~/.dotnet`.
  Either install the official .NET 8 SDK `.pkg` (needs admin), or always run `dotnet build game/OniNextgen.Game.csproj`
  before launching Godot.
- The scripts are bash. On Windows use Git Bash or WSL, or set variables in PowerShell: `$env:ONI_DATA="C:\path\to\GameDataFolder"`.

## Scripts
- `scripts/make-reference.sh`: one-time OniSplit reference export for the real-data tests (textures, level XML, level0
  XML and Collada, per-frame animation samples, per-level character XML)
- `scripts/viewer-smoke.sh`: loads every level of both data sets in the headless viewer (with their characters) and
  builds every character class, one result line each

## onitool commands
`dotnet run --project src/OniNextgen.Tools -- [--data <folder>] <command> [args]`
- `list <level> [--tag TAG]`: instance counts per tag, or the instances of one tag
- `info <level> <index|name>`: parsed fields of one instance (levels, textures, bodies, animations, classes, placements)
- `dump <level> <index|name>`: hex dump of one instance
- `export-textures <level> <outDir>`: the level's textures as PNG
- `export-obj <level> <outDir>`: the level's geometry as OBJ + MTL + PNG
- `chars`: the character classes with body, texture and animation counts
- `anims <class> [--level N]`: the class's animations, merged through its collection's parents (`*` marks the idle)
- `export-char <class> <outDir> [--anim NAME] [--frame N] [--level N]`: the posed character as OBJ + MTL + PNG (idle frame 0 by default)

`<level>` 0 means `level0_Final` (shared data; list/info/dump only). `<class>` has no `ONCC` prefix. `--data` defaults to `ONI_DATA`.

## Legal
Engine code only. Never commit Bungie data, OniSplit output, or code from leaked sources.
````

- [ ] **Step 8: Run everything and commit**

```bash
dotnet test
scripts/viewer-smoke.sh
git status --short    # only docs, README, OniSpace.cs (comment) and any table-driven fixes; no PNG, no game data
git add -A
git commit -m "Verify characters visually; settle the world scale with Konoko; update checklist and README" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```
Expected: all tests PASS, 30 smoke lines with exit 0, and milestone 2's Done-when list (spec §1) can be checked against
`docs/viewer-checklist.md`; items 4 and 5 stay "pending user review".
