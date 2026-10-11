# Milestone 1: Formats Library & Level Viewer Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A pure C# library that reads Oni's PC `.dat`/`.raw` level files (geometry and textures), a CLI to inspect them, and a Godot 4 viewer that flies through any level of the user's own AE or vanilla data.

**Architecture:** `OniNextgen.Formats` (net8.0, no Godot dependency) has three layers. The **Container** layer handles instance files, links and placeholder resolution through `level0`. The **Templates** layer has one parser per 4-char tag. The **Domain** layer produces decoded RGBA textures and triangle groups per material. `OniNextgen.Tools` (`onitool`) and the Godot C# project in `game/` both consume the domain layer. Real-data tests compare against OniSplit exports kept outside the repo.

**Tech Stack:** C# 12 / .NET 8 (net8.0 TFM, any SDK ≥ 8), xUnit 2.9, Godot 4.7.2 .NET build, Mono (only to run OniSplit for reference data), macOS dev machine (Apple M1 Max).

**Spec:** `docs/superpowers/specs/2026-10-12-milestone1-formats-level-viewer-design.md`. Read §8 "Amendments" first, since it overrides earlier sections.

## Global Constraints

- All projects target `net8.0`. `Directory.Build.props` sets `Nullable=enable`, `ImplicitUsings=enable`, `TreatWarningsAsErrors=true` (the Godot project overrides the last two), and `RollForward=Major`.
- `OniNextgen.Formats` must never reference Godot. Use `System.Numerics.Vector2`/`Vector3` there.
- The `Godot.NET.Sdk/<version>` in `game/OniNextgen.Game.csproj` must equal the installed Godot .NET editor version exactly (`4.7.2`).
- **Never commit** Bungie data (`*.dat`, `*.raw`, `*.sep`, `*.bik`, `*.oni`), OniSplit output, or anything from the leaked source. Original files are opened **read-only**.
- Data locations come only from environment variables or viewer settings: `ONI_DATA` (tool/viewer), `ONI_DATA_AE`, `ONI_DATA_VANILLA`, `ONI_REFERENCE`, `ONISPLIT` (tests and scripts).
- Format errors are `OniFormatException` with the message shape `"<file> #<index> <TAG> @0x<offset>: <message>"` (index, tag and offset only when known).
- Unresolved placeholders are **not** errors (spec §8.1). Out-of-range links **are** errors.
- Windows and macOS are required, Linux is a bonus. No OS-specific code in `Formats`/`Tools`; always use `Path.Combine`.
- Work on branch `m1-formats-viewer`. Every commit message ends with a blank line and `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- Field offsets throughout this plan **count from the start of the instance, including its 8-byte header**, so the first real field is at `0x08`. These offsets match the hex dumps in `docs/formats/`.

## Review Focus

These are five input classes the spec implies but doesn't spell out. Each is pinned by a test in the owning task.

1. **The user picks the Oni root folder (or `Oni/AE`) instead of a `GameDataFolder`.** Expected: the folder is found automatically, preferring `AE/GameDataFolder`. Covered in Task 3, `ResolveFolder_*`.
2. **The folder has no `level0_Final.dat`, or its header is corrupt.** Expected: a clear error naming the problem, no crash; the viewer asks again. Covered in Task 3, `Open_without_level0_*` and `Open_rejects_corrupt_level0`.
3. **A level `.dat` exists but its `.raw` is missing (partial copy).** Expected: lenient loading continues with missing textures and records an issue; strict loading fails with context. Covered in Task 6, `Missing_raw_file_*`.
4. **File names in a different case** (case-sensitive Linux filesystems, Mac retail naming). Expected: levels are still discovered. Covered in Task 3, `Open_discovers_levels_case_insensitively_and_sorts`.
5. **A quad references a texture slot beyond the texture list, or an unresolved placeholder.** Expected: it renders as a missing texture (checkerboard), no crash, and an issue is recorded. Covered in Task 6, `Quad_texture_index_beyond_texture_list_*` and `Loads_name_textures_and_geometry`.

## File Structure

```
Directory.Build.props                      shared C# settings
OniNextgen.sln                             Formats + Tools + Tests (not the Godot project)
README.md                                  setup, env vars, commands, legal note
scripts/make-reference.sh                  OniSplit reference export (output outside repo)
scripts/viewer-smoke.sh                    headless "load every level" run of the viewer
docs/formats/dat-container.md              header, descriptors, links, placeholders
docs/formats/environment.md                ONLV, AKEV, PNTA, TXCA, AGQG, AGQR, TXMA, coordinates
docs/formats/textures.md                   TXMP, pixel formats, flags, decoding rules
docs/viewer-checklist.md                   per-level visual verification results

src/OniNextgen.Formats/
  OniNextgen.Formats.csproj
  OniFormatException.cs                    contextual format error
  Container/Tag.cs                         4-char template tag
  Container/InstanceFlags.cs
  Container/InstanceDescriptor.cs
  Container/InstanceFile.cs                one .dat file (+ its RawFile)
  Container/RawFile.cs                     lazy random access to .raw
  Container/Link.cs                        link encoding helpers
  Container/InstanceRef.cs                 (file, index) handle
  Container/LevelFiles.cs                  level file + level0, link/placeholder resolution
  Container/GameData.cs                    data folder discovery, edition, level list
  Templates/InstanceReader.cs              bounds-checked field reads
  Templates/ArrayTemplates.cs              PNTA, TXCA, TXMA, AGQR
  Templates/Agqg.cs                        GunkQuad, GunkFlags, AGQG
  Templates/Akev.cs                        AKEV record
  Templates/Onlv.cs                        ONLV record
  Templates/Txmp.cs                        TXMP record
  Textures/TexturePixelFormat.cs
  Textures/TextureFlags.cs
  Textures/TextureDecoder.cs               5 pixel formats → RGBA8
  Domain/OniSpace.cs                       Oni → engine coordinate conventions
  Domain/LevelGeometry.cs                  MaterialKey, SurfaceGroup, LevelGeometry, EnvironmentData
  Domain/LevelGeometryBuilder.cs           quads → triangle groups
  Domain/Texture.cs                        decoded texture + TextureLoader
  Domain/Level.cs                          Level, LoadOptions, LoadIssue
  Domain/LevelLoader.cs                    ONLV → AKEV → arrays → Level
  Export/PngWriter.cs                      dependency-free PNG encoder
  Export/ObjWriter.cs                      OBJ + MTL + PNG export
  Export/FileNames.cs                      safe file names

src/OniNextgen.Tools/
  OniNextgen.Tools.csproj                  AssemblyName "onitool"
  Program.cs
  Cli.cs                                   list / info / dump / export-textures / export-obj

tests/OniNextgen.Formats.Tests/
  OniNextgen.Formats.Tests.csproj
  Support/DatFileBuilder.cs                writes synthetic .dat files
  Support/PayloadWriter.cs                 writes instance payloads at instance offsets
  Support/TempDir.cs
  Support/SyntheticLevel.cs                complete tiny level0 + level1 on disk
  Support/RealData.cs                      env vars + [RealDataFact]
  Support/TgaReader.cs                     reads OniSplit TGA exports
  Support/OniSplitEnvironmentXml.cs        streams OniSplit AKEV XML
  Container/TagTests.cs, InstanceFileTests.cs, LevelFilesTests.cs, GameDataTests.cs
  Templates/TemplateTests.cs, TxmpTests.cs
  Textures/TextureDecoderTests.cs
  Domain/LevelGeometryBuilderTests.cs, LevelLoaderTests.cs
  Export/PngWriterTests.cs, ObjWriterTests.cs
  Tools/CliTests.cs
  RealDataTests/SmokeTests.cs, SnapshotTests.cs, OniSplitTextureTests.cs, OniSplitGeometryTests.cs
  Snapshots/real-data.txt                  numbers only, generated then committed

game/
  project.godot
  OniNextgen.Game.csproj, OniNextgen.Game.sln
  scenes/Main.tscn
  src/Main.cs                              startup flow, loading, key handling
  src/ViewerArgs.cs                        --level=N, --exit-after-load
  src/Settings.cs                          user://settings.cfg
  src/LevelPicker.cs                       level list UI
  src/LoadingScreen.cs                     progress bar
  src/LevelBuilder.cs                      Level → meshes, textures, materials
  src/MaterialModes.cs                     normal / vertex colors only / highlight missing
  src/FreeCamera.cs
  src/DebugOverlay.cs
  src/Bookmarks.cs                         fixed camera positions per level
```

---

### Task 1: Toolchain, solution scaffold, `Tag` and `OniFormatException`

**Files:**
- Create: `Directory.Build.props`, `OniNextgen.sln`, `README.md`
- Create: `src/OniNextgen.Formats/OniNextgen.Formats.csproj`, `src/OniNextgen.Formats/OniFormatException.cs`, `src/OniNextgen.Formats/Container/Tag.cs`
- Create: `src/OniNextgen.Tools/OniNextgen.Tools.csproj`, `src/OniNextgen.Tools/Program.cs` (placeholder `return 0;`, replaced in Task 7)
- Create: `tests/OniNextgen.Formats.Tests/OniNextgen.Formats.Tests.csproj`, `tests/OniNextgen.Formats.Tests/Container/TagTests.cs`
- Modify: `.gitignore` (add `*.actual.txt`)

**Interfaces:**
- Produces: `OniNextgen.Formats.Container.Tag` (`readonly record struct Tag(uint Value)`, `static Tag Parse(string)`, `ToString()`). `OniNextgen.Formats.OniFormatException(string file, string message, int? instance = null, Tag? tag = null, long? offset = null, Exception? inner = null)` with properties `File`, `Instance`, `Tag`, `Offset`.

- [ ] **Step 1: Create the feature branch and check the toolchain**

```bash
cd ~/dev/oni-nextgen && git checkout -b m1-formats-viewer
dotnet --list-sdks          # need an 8.0.x or newer SDK
```
If no SDK ≥ 8 is listed, install the .NET 8 SDK (macOS Arm64 installer from https://dotnet.microsoft.com/download/dotnet/8.0) or the newest SDK (`brew install --cask dotnet-sdk`); either works because of `RollForward=Major`. Then install Godot .NET:
```bash
brew install --cask godot-mono
GODOT="$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)"; "$GODOT" --version
```
Expected: a version starting `4.7.2.stable.mono`. If the version differs, use that exact `X.Y.Z` wherever this plan says `4.7.2`.

- [ ] **Step 2: Write the shared build settings and project files**

`Directory.Build.props`:
```xml
<Project>
  <PropertyGroup>
    <LangVersion>latest</LangVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <RollForward>Major</RollForward>
  </PropertyGroup>
</Project>
```

`src/OniNextgen.Formats/OniNextgen.Formats.csproj`:
```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <RootNamespace>OniNextgen.Formats</RootNamespace>
  </PropertyGroup>
</Project>
```

`src/OniNextgen.Tools/OniNextgen.Tools.csproj`:
```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net8.0</TargetFramework>
    <AssemblyName>onitool</AssemblyName>
    <RootNamespace>OniNextgen.Tools</RootNamespace>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\OniNextgen.Formats\OniNextgen.Formats.csproj" />
  </ItemGroup>
</Project>
```

`src/OniNextgen.Tools/Program.cs` (temporary):
```csharp
return 0;
```

`tests/OniNextgen.Formats.Tests/OniNextgen.Formats.Tests.csproj`:
```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <IsPackable>false</IsPackable>
    <IsTestProject>true</IsTestProject>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.11.1" />
    <PackageReference Include="xunit" Version="2.9.2" />
    <PackageReference Include="xunit.runner.visualstudio" Version="2.8.2" />
  </ItemGroup>
  <ItemGroup>
    <Using Include="Xunit" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include="..\..\src\OniNextgen.Formats\OniNextgen.Formats.csproj" />
    <ProjectReference Include="..\..\src\OniNextgen.Tools\OniNextgen.Tools.csproj" />
  </ItemGroup>
</Project>
```

Create the solution. If `dotnet --version` is ≥ 9.0.200, add `--format sln` to the first command:
```bash
dotnet new sln -n OniNextgen
dotnet sln OniNextgen.sln add src/OniNextgen.Formats/OniNextgen.Formats.csproj src/OniNextgen.Tools/OniNextgen.Tools.csproj tests/OniNextgen.Formats.Tests/OniNextgen.Formats.Tests.csproj
echo '*.actual.txt' >> .gitignore
```

- [ ] **Step 3: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Container/TagTests.cs`:
```csharp
using System.Buffers.Binary;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Tests.Container;

public class TagTests
{
    [Fact]
    public void Parse_and_ToString_round_trip() =>
        Assert.Equal("TXMP", Tag.Parse("TXMP").ToString());

    [Fact]
    public void Value_matches_little_endian_read_of_reversed_bytes_on_disk()
    {
        // .dat files store the tag "AKEV" as the bytes 'V','E','K','A'.
        var tag = new Tag(BinaryPrimitives.ReadUInt32LittleEndian("VEKA"u8));
        Assert.Equal(Tag.Parse("AKEV"), tag);
    }

    [Theory]
    [InlineData("TXM")]
    [InlineData("TXMPX")]
    public void Parse_rejects_wrong_length(string text) =>
        Assert.Throws<ArgumentException>(() => Tag.Parse(text));

    [Fact]
    public void OniFormatException_message_carries_full_context()
    {
        var ex = new OniFormatException("level3_Final.dat", "unknown pixel format 15", 1234, Tag.Parse("TXMP"), 0x5A10);
        Assert.Equal("level3_Final.dat #1234 TXMP @0x5A10: unknown pixel format 15", ex.Message);
    }

    [Fact]
    public void OniFormatException_message_omits_unknown_parts() =>
        Assert.Equal("level0_Final.dat: bad header", new OniFormatException("level0_Final.dat", "bad header").Message);
}
```

- [ ] **Step 4: Run the tests to verify they fail**

Run: `dotnet test`
Expected: build FAILS with `The type or namespace name 'Tag' could not be found`.

- [ ] **Step 5: Implement `Tag` and `OniFormatException`**

`src/OniNextgen.Formats/Container/Tag.cs`:
```csharp
namespace OniNextgen.Formats.Container;

/// <summary>
/// Four-character template tag such as "TXMP". Files store it as a little-endian uint32,
/// so the bytes on disk are reversed ("PMXT").
/// </summary>
public readonly record struct Tag(uint Value)
{
    public static Tag Parse(string text)
    {
        if (text.Length != 4 || text.Any(c => c > 0x7F))
            throw new ArgumentException($"Tag must be 4 ASCII characters: '{text}'", nameof(text));
        return new Tag((uint)(text[0] << 24 | text[1] << 16 | text[2] << 8 | text[3]));
    }

    public override string ToString() =>
        string.Create(4, Value, static (span, v) =>
        {
            span[0] = (char)(v >> 24);
            span[1] = (char)(v >> 16 & 0xFF);
            span[2] = (char)(v >> 8 & 0xFF);
            span[3] = (char)(v & 0xFF);
        });
}
```

`src/OniNextgen.Formats/OniFormatException.cs`:
```csharp
using System.Text;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats;

/// <summary>Malformed or unsupported Oni data. The message always says where: file, instance, tag, offset.</summary>
public sealed class OniFormatException : Exception
{
    public OniFormatException(string file, string message, int? instance = null, Tag? tag = null,
        long? offset = null, Exception? inner = null)
        : base(Describe(file, message, instance, tag, offset), inner)
    {
        File = file;
        Instance = instance;
        Tag = tag;
        Offset = offset;
    }

    public string File { get; }
    public int? Instance { get; }
    public Tag? Tag { get; }
    public long? Offset { get; }

    private static string Describe(string file, string message, int? instance, Tag? tag, long? offset)
    {
        var text = new StringBuilder(file);
        if (instance is int index) text.Append(" #").Append(index);
        if (tag is Tag t) text.Append(' ').Append(t);
        if (offset is long at) text.Append(" @0x").Append(at.ToString("X"));
        return text.Append(": ").Append(message).ToString();
    }
}
```

- [ ] **Step 6: Run the tests to verify they pass**

Run: `dotnet test`
Expected: PASS, 6 tests.

- [ ] **Step 7: Write the README**

`README.md`:
````markdown
# oni-nextgen

A non-commercial, cross-platform engine remaster for Bungie's *Oni* (2001), built with Godot 4 and C#.
**No game data is included.** You need your own copy of Oni; the engine reads its `GameDataFolder`.

## Layout
- `src/OniNextgen.Formats`: reads Oni's `.dat`/`.raw` files (no Godot dependency)
- `src/OniNextgen.Tools`: `onitool`, a CLI for inspecting game data
- `tests/OniNextgen.Formats.Tests`: unit tests, plus real-data tests that run when the env vars below are set
- `game/`: the Godot 4 (.NET) project (currently a level viewer)
- `docs/`: specs, plans, format notes

## Setup
- .NET SDK 8 or newer, Godot 4.7.2 .NET build (`brew install --cask godot-mono`), Rider.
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
```

## Legal
Engine code only. Never commit Bungie data, OniSplit output, or code from leaked sources.
````

- [ ] **Step 8: Commit**

```bash
git add -A
git commit -m "Scaffold solution with Tag and OniFormatException" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 2: `InstanceFile` and `RawFile`, the `.dat` container

**Files:**
- Create: `src/OniNextgen.Formats/Container/InstanceFlags.cs`, `InstanceDescriptor.cs`, `Link.cs`, `RawFile.cs`, `InstanceFile.cs`
- Create: `tests/OniNextgen.Formats.Tests/Support/DatFileBuilder.cs`, `Support/PayloadWriter.cs`
- Create: `tests/OniNextgen.Formats.Tests/Container/InstanceFileTests.cs`
- Create: `docs/formats/dat-container.md`

**Interfaces:**
- Consumes: `Tag`, `OniFormatException` (Task 1).
- Produces:
  - `[Flags] enum InstanceFlags : uint { None = 0, Unnamed = 0x1, Placeholder = 0x2 }`
  - `sealed record InstanceDescriptor(int Index, Tag Tag, string? Name, int DataStart, int Size, InstanceFlags Flags)` with `bool IsPlaceholder`
  - `static class Link { int Encode(int index); }`
  - `sealed class RawFile : IDisposable { static RawFile Open(string path); static RawFile FromBytes(string fileName, byte[] bytes); string FileName; long Length; byte[] Read(long offset, int count); }`
  - `sealed class InstanceFile : IDisposable { const ulong PcTemplateChecksum; const uint VersionVR31; const ulong Signature; static InstanceFile Open(string datPath); static InstanceFile Parse(string fileName, byte[] bytes, RawFile? raw = null); string FileName; IReadOnlyList<InstanceDescriptor> Instances; RawFile? Raw; bool TryFind(string fullName, out int index); ReadOnlySpan<byte> GetData(int index); }`
  - Test support: `DatFileBuilder` (`int Add(string tag, string? name, byte[] payload)`, `int AddPlaceholder(string tag, string name)`, `ulong TemplateChecksum`, `uint Version`, `byte[] Build()`) and `PayloadWriter` (`At`, `Int32`, `UInt32`, `UInt16`, `Single`, `Vector2`, `Vector3`, `FixedString`, `ToArray`).

- [ ] **Step 1: Write the test support classes**

`tests/OniNextgen.Formats.Tests/Support/PayloadWriter.cs`:
```csharp
using System.Text;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// Builds an instance payload. Offsets passed to <see cref="At"/> are instance offsets, which count the
/// 8-byte instance header written by <see cref="DatFileBuilder"/>; payload position = offset - 8.
/// </summary>
public sealed class PayloadWriter
{
    private readonly List<byte> _bytes = new();

    public PayloadWriter At(int instanceOffset)
    {
        int target = instanceOffset - 8;
        if (target < _bytes.Count) throw new InvalidOperationException($"cannot move back to 0x{instanceOffset:X}");
        while (_bytes.Count < target) _bytes.Add(0);
        return this;
    }

    public PayloadWriter Int32(int value) => Append(BitConverter.GetBytes(value));
    public PayloadWriter UInt32(uint value) => Append(BitConverter.GetBytes(value));
    public PayloadWriter UInt16(ushort value) => Append(BitConverter.GetBytes(value));
    public PayloadWriter Single(float value) => Append(BitConverter.GetBytes(value));
    public PayloadWriter Vector2(float x, float y) => Single(x).Single(y);
    public PayloadWriter Vector3(float x, float y, float z) => Single(x).Single(y).Single(z);

    public PayloadWriter FixedString(string text, int length)
    {
        var bytes = new byte[length];
        Encoding.Latin1.GetBytes(text).CopyTo(bytes, 0);
        return Append(bytes);
    }

    public byte[] ToArray() => _bytes.ToArray();

    private PayloadWriter Append(byte[] bytes)
    {
        _bytes.AddRange(bytes);
        return this;
    }
}
```

`tests/OniNextgen.Formats.Tests/Support/DatFileBuilder.cs`:
```csharp
using System.Buffers.Binary;
using System.Text;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Writes a minimal but structurally valid PC .dat file (header, tables, data, names).</summary>
public sealed class DatFileBuilder
{
    private readonly List<(Tag Tag, string? Name, byte[]? Payload, InstanceFlags Flags)> _instances = new();

    public ulong TemplateChecksum { get; set; } = InstanceFile.PcTemplateChecksum;
    public uint Version { get; set; } = InstanceFile.VersionVR31;

    /// <summary>Adds an instance; <paramref name="payload"/> excludes the 8-byte instance header. Returns its index.</summary>
    public int Add(string tag, string? name, byte[] payload)
    {
        _instances.Add((Tag.Parse(tag), name, payload, name is null ? InstanceFlags.Unnamed : InstanceFlags.None));
        return _instances.Count - 1;
    }

    public int AddPlaceholder(string tag, string name)
    {
        _instances.Add((Tag.Parse(tag), name, null, InstanceFlags.Placeholder));
        return _instances.Count - 1;
    }

    public byte[] Build()
    {
        var names = new MemoryStream();
        var data = new MemoryStream();
        var descriptors = new List<(Tag Tag, int DataOffset, int NameOffset, int Size, InstanceFlags Flags)>();
        for (int i = 0; i < _instances.Count; i++)
        {
            var (tag, name, payload, flags) = _instances[i];
            int nameOffset = 0;
            if (name is not null)
            {
                nameOffset = (int)names.Length;
                names.Write(Encoding.Latin1.GetBytes(name));
                names.WriteByte(0);
            }

            int dataOffset = 0, size = 0;
            if (payload is not null)
            {
                int start = (int)data.Length;
                data.Write(BitConverter.GetBytes(Link.Encode(i)));
                data.Write(BitConverter.GetBytes(0x02000001));
                data.Write(payload);
                while (data.Length % 4 != 0) data.WriteByte(0);
                dataOffset = start + 8;
                size = 8 + payload.Length;
            }
            descriptors.Add((tag, dataOffset, nameOffset, size, flags));
        }

        var named = _instances.Select((x, i) => (x, i)).Where(p => p.x.Name is not null).Select(p => p.i).ToList();
        var templates = _instances.GroupBy(x => x.Tag).Select(g => (Tag: g.Key, Count: g.Count())).ToList();
        int tablesEnd = 0x40 + descriptors.Count * 20 + named.Count * 8 + templates.Count * 16;
        int dataTableOffset = Align(tablesEnd);
        int nameTableOffset = Align(dataTableOffset + (int)data.Length);
        var file = new byte[nameTableOffset + (int)names.Length];
        var s = file.AsSpan();

        BinaryPrimitives.WriteUInt64LittleEndian(s, TemplateChecksum);
        BinaryPrimitives.WriteUInt32LittleEndian(s[0x08..], Version);
        BinaryPrimitives.WriteUInt64LittleEndian(s[0x0C..], InstanceFile.Signature);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x14..], descriptors.Count);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x18..], named.Count);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x1C..], templates.Count);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x20..], dataTableOffset);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x24..], (int)data.Length);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x28..], nameTableOffset);
        BinaryPrimitives.WriteInt32LittleEndian(s[0x2C..], (int)names.Length);

        int at = 0x40;
        foreach (var d in descriptors)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(s[at..], d.Tag.Value);
            BinaryPrimitives.WriteInt32LittleEndian(s[(at + 4)..], d.DataOffset);
            BinaryPrimitives.WriteInt32LittleEndian(s[(at + 8)..], d.NameOffset);
            BinaryPrimitives.WriteInt32LittleEndian(s[(at + 12)..], d.Size);
            BinaryPrimitives.WriteUInt32LittleEndian(s[(at + 16)..], (uint)d.Flags);
            at += 20;
        }
        foreach (int index in named)
        {
            BinaryPrimitives.WriteInt32LittleEndian(s[at..], index);
            at += 8;
        }
        foreach (var t in templates)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(s[(at + 8)..], t.Tag.Value);
            BinaryPrimitives.WriteInt32LittleEndian(s[(at + 12)..], t.Count);
            at += 16;
        }

        data.ToArray().CopyTo(file, dataTableOffset);
        names.ToArray().CopyTo(file, nameTableOffset);
        return file;
    }

    private static int Align(int value) => (value + 31) & ~31;
}
```

- [ ] **Step 2: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Container/InstanceFileTests.cs`:
```csharp
using System.Buffers.Binary;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Container;

public class InstanceFileTests
{
    private static (DatFileBuilder Builder, byte[] Payload) ThreeInstances()
    {
        var b = new DatFileBuilder();
        var payload = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 };
        b.Add("TXMP", "TXMPfoo", payload);
        b.Add("PNTA", null, new byte[4]);
        b.AddPlaceholder("ONCC", "ONCCbar");
        return (b, payload);
    }

    [Fact]
    public void Parses_tags_names_and_flags()
    {
        var file = InstanceFile.Parse("test.dat", ThreeInstances().Builder.Build());

        Assert.Equal(3, file.Instances.Count);
        Assert.Equal(new[] { "TXMP", "PNTA", "ONCC" }, file.Instances.Select(d => d.Tag.ToString()));
        Assert.Equal(new[] { "TXMPfoo", null, "ONCCbar" }, file.Instances.Select(d => d.Name));
        Assert.True(file.Instances[2].IsPlaceholder);
        Assert.False(file.Instances[0].IsPlaceholder);
    }

    [Fact]
    public void GetData_returns_instance_header_followed_by_payload()
    {
        var (builder, payload) = ThreeInstances();
        var file = InstanceFile.Parse("test.dat", builder.Build());

        var data = file.GetData(0);
        Assert.Equal(8 + payload.Length, data.Length);
        Assert.Equal(Link.Encode(0), BinaryPrimitives.ReadInt32LittleEndian(data));
        Assert.Equal(payload, data[8..].ToArray());
    }

    [Fact]
    public void Placeholder_has_no_data() =>
        Assert.True(InstanceFile.Parse("test.dat", ThreeInstances().Builder.Build()).GetData(2).IsEmpty);

    [Fact]
    public void TryFind_finds_named_instances_but_not_placeholders()
    {
        var file = InstanceFile.Parse("test.dat", ThreeInstances().Builder.Build());

        Assert.True(file.TryFind("TXMPfoo", out int index));
        Assert.Equal(0, index);
        Assert.False(file.TryFind("ONCCbar", out _));
    }

    [Fact]
    public void Rejects_wrong_template_checksum()
    {
        var b = ThreeInstances().Builder;
        b.TemplateChecksum = 0x123;
        var ex = Assert.Throws<OniFormatException>(() => InstanceFile.Parse("level9_Final.dat", b.Build()));
        Assert.StartsWith("level9_Final.dat @0x0: unsupported template checksum", ex.Message);
    }

    [Fact]
    public void Rejects_wrong_version()
    {
        var b = ThreeInstances().Builder;
        b.Version = 0x56523330;
        var ex = Assert.Throws<OniFormatException>(() => InstanceFile.Parse("x.dat", b.Build()));
        Assert.Contains("unsupported version", ex.Message);
    }

    [Fact]
    public void Rejects_truncated_file()
    {
        var bytes = ThreeInstances().Builder.Build()[..0x20];
        var ex = Assert.Throws<OniFormatException>(() => InstanceFile.Parse("x.dat", bytes));
        Assert.Contains("too small", ex.Message);
    }

    [Fact]
    public void Rejects_instance_data_outside_data_table()
    {
        var bytes = ThreeInstances().Builder.Build();
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(0x40 + 12), 0x7FFFFF00); // size of instance 0
        var ex = Assert.Throws<OniFormatException>(() => InstanceFile.Parse("x.dat", bytes));
        Assert.StartsWith("x.dat #0 TXMP", ex.Message);
    }

    [Fact]
    public void Rejects_name_offset_outside_name_table()
    {
        var bytes = ThreeInstances().Builder.Build();
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(0x40 + 8), 0x100000); // name offset of instance 0
        var ex = Assert.Throws<OniFormatException>(() => InstanceFile.Parse("x.dat", bytes));
        Assert.Contains("name offset", ex.Message);
    }

    [Fact]
    public void RawFile_reads_ranges_and_rejects_reads_past_the_end()
    {
        using var raw = RawFile.FromBytes("x.raw", new byte[] { 10, 20, 30, 40 });
        Assert.Equal(new byte[] { 20, 30 }, raw.Read(1, 2));
        var ex = Assert.Throws<OniFormatException>(() => raw.Read(3, 2));
        Assert.StartsWith("x.raw @0x3:", ex.Message);
    }
}
```

- [ ] **Step 3: Run the tests to verify they fail**

Run: `dotnet test --filter InstanceFileTests`
Expected: build FAILS: `InstanceFile`, `InstanceFlags`, `Link`, `RawFile` not found.

- [ ] **Step 4: Implement the container types**

`src/OniNextgen.Formats/Container/InstanceFlags.cs`:
```csharp
namespace OniNextgen.Formats.Container;

/// <summary>Descriptor flags we understand. Vanilla files also set 0x8 and high bits; their meaning is unknown and ignored.</summary>
[Flags]
public enum InstanceFlags : uint
{
    None = 0,
    Unnamed = 0x1,
    Placeholder = 0x2,
}
```

`src/OniNextgen.Formats/Container/InstanceDescriptor.cs`:
```csharp
namespace OniNextgen.Formats.Container;

/// <param name="DataStart">Absolute file offset of the instance's 8-byte header; 0 when <paramref name="Size"/> is 0.</param>
/// <param name="Size">Bytes including the 8-byte instance header; 0 for placeholders.</param>
public sealed record InstanceDescriptor(int Index, Tag Tag, string? Name, int DataStart, int Size, InstanceFlags Flags)
{
    public bool IsPlaceholder => (Flags & InstanceFlags.Placeholder) != 0;
}
```

`src/OniNextgen.Formats/Container/Link.cs`:
```csharp
namespace OniNextgen.Formats.Container;

/// <summary>Links are int32 values: 0 = none, otherwise (index &lt;&lt; 8) | 1 into the same file.</summary>
public static class Link
{
    public static int Encode(int index) => (index << 8) | 1;
}
```

`src/OniNextgen.Formats/Container/RawFile.cs`:
```csharp
using Microsoft.Win32.SafeHandles;

namespace OniNextgen.Formats.Container;

/// <summary>Random read access to a .raw file without loading it (AE level0_Final.raw is ~170 MB). Thread-safe.</summary>
public sealed class RawFile : IDisposable
{
    private readonly SafeFileHandle? _handle;
    private readonly byte[]? _bytes;

    private RawFile(string fileName, SafeFileHandle? handle, byte[]? bytes, long length)
    {
        FileName = fileName;
        _handle = handle;
        _bytes = bytes;
        Length = length;
    }

    public string FileName { get; }
    public long Length { get; }

    public static RawFile Open(string path)
    {
        var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return new RawFile(Path.GetFileName(path), handle, null, RandomAccess.GetLength(handle));
    }

    public static RawFile FromBytes(string fileName, byte[] bytes) => new(fileName, null, bytes, bytes.Length);

    public byte[] Read(long offset, int count)
    {
        if (offset < 0 || count < 0 || offset + count > Length)
            throw new OniFormatException(FileName,
                $"read of {count} bytes exceeds file length 0x{Length:X}", offset: offset);

        var buffer = new byte[count];
        if (_bytes is not null)
        {
            _bytes.AsSpan((int)offset, count).CopyTo(buffer);
            return buffer;
        }

        int done = 0;
        while (done < count)
        {
            int n = RandomAccess.Read(_handle!, buffer.AsSpan(done), offset + done);
            if (n == 0) throw new OniFormatException(FileName, "unexpected end of file", offset: offset + done);
            done += n;
        }
        return buffer;
    }

    public void Dispose() => _handle?.Dispose();
}
```

`src/OniNextgen.Formats/Container/InstanceFile.cs`:
```csharp
using System.Buffers.Binary;
using System.Text;

namespace OniNextgen.Formats.Container;

/// <summary>One parsed .dat instance file (PC format, version VR31). Immutable and thread-safe after parsing.</summary>
public sealed class InstanceFile : IDisposable
{
    public const ulong PcTemplateChecksum = 0x0003BCDF33DC271FUL;
    public const uint VersionVR31 = 0x56523331;
    public const ulong Signature = 0x0008001000140040UL;

    private const int HeaderSize = 0x40;
    private const int DescriptorSize = 20;
    private const int NameDescriptorSize = 8;
    private const int TemplateDescriptorSize = 16;
    private const int InstanceHeaderSize = 8;

    private readonly byte[] _bytes;
    private readonly Dictionary<string, int> _byName = new(StringComparer.Ordinal);

    private InstanceFile(string fileName, byte[] bytes, InstanceDescriptor[] instances, RawFile? raw)
    {
        FileName = fileName;
        _bytes = bytes;
        Instances = instances;
        Raw = raw;
        foreach (var d in instances)
            if (d.Name is not null && !d.IsPlaceholder)
                _byName.TryAdd(d.Name, d.Index);
    }

    public string FileName { get; }
    public IReadOnlyList<InstanceDescriptor> Instances { get; }

    /// <summary>The matching .raw file, or null if it is missing.</summary>
    public RawFile? Raw { get; }

    public static InstanceFile Open(string datPath)
    {
        var bytes = File.ReadAllBytes(datPath);
        var rawPath = Path.ChangeExtension(datPath, ".raw");
        var raw = File.Exists(rawPath) ? RawFile.Open(rawPath) : null;
        return Parse(Path.GetFileName(datPath), bytes, raw);
    }

    public static InstanceFile Parse(string fileName, byte[] bytes, RawFile? raw = null)
    {
        if (bytes.Length < HeaderSize)
            throw new OniFormatException(fileName, $"file too small for header ({bytes.Length} bytes)");

        var span = bytes.AsSpan();
        ulong checksum = BinaryPrimitives.ReadUInt64LittleEndian(span);
        uint version = BinaryPrimitives.ReadUInt32LittleEndian(span[0x08..]);
        ulong signature = BinaryPrimitives.ReadUInt64LittleEndian(span[0x0C..]);
        int instanceCount = BinaryPrimitives.ReadInt32LittleEndian(span[0x14..]);
        int nameCount = BinaryPrimitives.ReadInt32LittleEndian(span[0x18..]);
        int templateCount = BinaryPrimitives.ReadInt32LittleEndian(span[0x1C..]);
        int dataTableOffset = BinaryPrimitives.ReadInt32LittleEndian(span[0x20..]);
        int dataTableSize = BinaryPrimitives.ReadInt32LittleEndian(span[0x24..]);
        int nameTableOffset = BinaryPrimitives.ReadInt32LittleEndian(span[0x28..]);
        int nameTableSize = BinaryPrimitives.ReadInt32LittleEndian(span[0x2C..]);

        if (checksum != PcTemplateChecksum)
            throw new OniFormatException(fileName,
                $"unsupported template checksum 0x{checksum:X16} (expected PC retail 0x{PcTemplateChecksum:X16})", offset: 0);
        if (version != VersionVR31)
            throw new OniFormatException(fileName, $"unsupported version 0x{version:X8} (expected VR31)", offset: 0x08);
        if (signature != Signature)
            throw new OniFormatException(fileName, $"bad header signature 0x{signature:X16}", offset: 0x0C);

        long tablesEnd = HeaderSize + (long)instanceCount * DescriptorSize + (long)nameCount * NameDescriptorSize
                         + (long)templateCount * TemplateDescriptorSize;
        if (instanceCount < 0 || nameCount < 0 || templateCount < 0 || tablesEnd > bytes.Length)
            throw new OniFormatException(fileName, "descriptor tables exceed file size", offset: 0x14);
        CheckTable(fileName, "data table", dataTableOffset, dataTableSize, bytes.Length, 0x20);
        CheckTable(fileName, "name table", nameTableOffset, nameTableSize, bytes.Length, 0x28);

        var names = span.Slice(nameTableOffset, nameTableSize);
        var instances = new InstanceDescriptor[instanceCount];
        for (int i = 0; i < instanceCount; i++)
        {
            int at = HeaderSize + i * DescriptorSize;
            var tag = new Tag(BinaryPrimitives.ReadUInt32LittleEndian(span[at..]));
            int dataOffset = BinaryPrimitives.ReadInt32LittleEndian(span[(at + 4)..]);
            int nameOffset = BinaryPrimitives.ReadInt32LittleEndian(span[(at + 8)..]);
            int size = BinaryPrimitives.ReadInt32LittleEndian(span[(at + 12)..]);
            var flags = (InstanceFlags)BinaryPrimitives.ReadUInt32LittleEndian(span[(at + 16)..]);

            string? name = (flags & InstanceFlags.Unnamed) != 0
                ? null
                : ReadName(fileName, names, nameOffset, i, tag, at);

            int dataStart = 0;
            if (size != 0)
            {
                long start = (long)dataTableOffset + dataOffset - InstanceHeaderSize;
                if (size < InstanceHeaderSize || dataOffset < InstanceHeaderSize
                    || start + size > (long)dataTableOffset + dataTableSize)
                    throw new OniFormatException(fileName,
                        $"instance data (offset 0x{dataOffset:X}, size {size}) outside the data table", i, tag, at);
                dataStart = (int)start;
            }
            instances[i] = new InstanceDescriptor(i, tag, name, dataStart, size, flags);
        }

        return new InstanceFile(fileName, bytes, instances, raw);
    }

    public bool TryFind(string fullName, out int index) => _byName.TryGetValue(fullName, out index);

    /// <summary>The instance's bytes including its 8-byte header; empty for placeholders.</summary>
    public ReadOnlySpan<byte> GetData(int index)
    {
        var d = Instances[index];
        return d.Size == 0 ? ReadOnlySpan<byte>.Empty : _bytes.AsSpan(d.DataStart, d.Size);
    }

    public void Dispose() => Raw?.Dispose();

    private static void CheckTable(string fileName, string what, int offset, int size, int fileLength, int headerOffset)
    {
        if (offset < 0 || size < 0 || (long)offset + size > fileLength)
            throw new OniFormatException(fileName, $"{what} (0x{offset:X}, {size} bytes) outside the file", offset: headerOffset);
    }

    private static string ReadName(string fileName, ReadOnlySpan<byte> names, int nameOffset, int index, Tag tag, int at)
    {
        if (nameOffset < 0 || nameOffset >= names.Length)
            throw new OniFormatException(fileName, $"name offset 0x{nameOffset:X} outside the name table", index, tag, at);
        var rest = names[nameOffset..];
        int end = rest.IndexOf((byte)0);
        if (end < 0)
            throw new OniFormatException(fileName, "unterminated name", index, tag, at);
        return Encoding.Latin1.GetString(rest[..end]);
    }
}
```

- [ ] **Step 5: Run the tests to verify they pass**

Run: `dotnet test`
Expected: PASS (16 tests).

- [ ] **Step 6: Write the format notes**

`docs/formats/dat-container.md`:
```markdown
# `.dat` instance files (PC, version VR31)

Sources: the oni.bungie.org wiki (OBD pages), OniSplit exports, and our own survey of the PC retail
(Buka) and AE data on 2026-10-12. Written in our own words. All integers are little-endian.

## Header (0x40 bytes)

| Offset | Type   | Meaning |
|--------|--------|---------|
| 0x00   | uint64 | template checksum; PC retail and AE = `0x0003BCDF33DC271F` |
| 0x08   | uint32 | version `VR31` = `0x56523331` |
| 0x0C   | uint64 | signature `0x0008001000140040` |
| 0x14   | int32  | instance count |
| 0x18   | int32  | name descriptor count |
| 0x1C   | int32  | template descriptor count |
| 0x20   | int32  | data table offset |
| 0x24   | int32  | data table size |
| 0x28   | int32  | name table offset |
| 0x2C   | int32  | name table size |
| 0x30   | 16 B   | unused by us (non-zero in vanilla, zero in AE) |

After the header come the instance descriptors (20 bytes each), then the name descriptors (8 bytes each;
first int32 is an instance index), then the template descriptors (16 bytes: uint64 checksum, uint32 tag,
int32 instance count). Only the instance descriptors are needed. The data table starts at the next
32-byte boundary.

## Instance descriptor (20 bytes)

| Offset | Type   | Meaning |
|--------|--------|---------|
| +0x00  | uint32 | tag. A little-endian read gives `'T'<<24 | 'X'<<16 | 'M'<<8 | 'P'`; bytes on disk are reversed |
| +0x04  | int32  | data offset relative to the data table, pointing **8 bytes past** the instance start |
| +0x08  | int32  | name offset relative to the name table (unused when Unnamed) |
| +0x0C  | int32  | size in bytes **including** the 8-byte instance header; 0 for placeholders |
| +0x10  | uint32 | flags: `0x1` Unnamed, `0x2` Placeholder. Vanilla also sets `0x8` and `0x100000`/`0x200000` (unknown, ignored) |

## Instance data

An instance starts at `dataTableOffset + dataOffset - 8`. Its first 8 bytes are int32 (own link value)
and int32 (file id, `0x02000001` in the PC data). **Every field offset in these notes counts from the
instance start including those 8 bytes**, so the first real field is at `0x08`.

## Names

Null-terminated Latin-1 strings that begin with the tag, for example `TXMPwh_1` or `TXMP_DOOR _WH_1DBL`
(spaces occur).

## Links

int32 value: `0` means no link. Otherwise it is `(index << 8) | 1`, where `index` points into the
**same file's** instance descriptors.

## Placeholders and level0

A placeholder (flag `0x2`, size 0) stands for an instance stored elsewhere. It is resolved by **full name**,
first in the level file and then in `level0_Final`. Placeholders inside level0 resolve against the level
being loaded. Some placeholders exist in no file, for example `ONCCstriker_generic`, `TXMPCOLLISION` and
door textures. The original engine treats these as missing, and so do we: they are not errors.

## Observed numbers

| File | Instances | Placeholders |
|------|-----------|--------------|
| vanilla `level1_Final.dat` | 9,361 | 39 |
| AE `level1_Final.dat` | 1,528 | 10 |
| AE `level0_Final.dat` | 30,369 | 44 |
```

- [ ] **Step 7: Commit**

```bash
git add -A
git commit -m "Parse .dat instance files and add lazy .raw access" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 3: Link resolution, `LevelFiles` and `GameData`

**Files:**
- Create: `src/OniNextgen.Formats/Container/InstanceRef.cs`, `LevelFiles.cs`, `GameData.cs`
- Create: `tests/OniNextgen.Formats.Tests/Support/TempDir.cs`
- Create: `tests/OniNextgen.Formats.Tests/Container/LevelFilesTests.cs`, `GameDataTests.cs`

**Interfaces:**
- Consumes: `InstanceFile`, `InstanceDescriptor`, `Link`, `OniFormatException`, `DatFileBuilder` (Task 2).
- Produces:
  - `readonly record struct InstanceRef(InstanceFile File, int Index)` with `InstanceDescriptor Descriptor`, `Tag Tag`, `ReadOnlySpan<byte> Data`
  - `sealed class LevelFiles : IDisposable { LevelFiles(InstanceFile level, InstanceFile globals); InstanceFile Level; InstanceFile Globals; InstanceDescriptor? LinkedDescriptor(InstanceRef from, int rawLink); InstanceRef? Resolve(InstanceRef from, int rawLink, ICollection<string>? unresolved = null); InstanceRef? ResolvePlaceholder(InstanceRef instance, ICollection<string>? unresolved = null); }`. `Dispose` disposes `Level` only.
  - `enum DataEdition { Vanilla, AnniversaryEdition }`
  - `sealed class GameData : IDisposable { static string ResolveFolder(string path); static GameData Open(string folder); string Folder; DataEdition Edition; IReadOnlyList<int> LevelNumbers /* excludes 0 */; InstanceFile Globals; string FilePath(int number /* 0 allowed */); LevelFiles OpenLevel(int number /* ≥ 1 */); }`
  - Test support: `TempDir` (`string Path`, `string Write(string relativePath, byte[] bytes)`).

- [ ] **Step 1: Write `TempDir` and the failing tests**

`tests/OniNextgen.Formats.Tests/Support/TempDir.cs`:
```csharp
namespace OniNextgen.Formats.Tests.Support;

public sealed class TempDir : IDisposable
{
    public string Path { get; } =
        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "oni-tests-" + Guid.NewGuid().ToString("N"));

    public TempDir() => Directory.CreateDirectory(Path);

    public string Write(string relativePath, byte[] bytes)
    {
        var full = System.IO.Path.Combine(Path, relativePath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, bytes);
        return full;
    }

    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); }
        catch (IOException) { /* best effort */ }
    }
}
```

`tests/OniNextgen.Formats.Tests/Container/LevelFilesTests.cs`:
```csharp
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Container;

public class LevelFilesTests
{
    // level: 0 TXMA (links to 1, 2, 3), 1 TXMPlocal, 2 placeholder TXMPshared, 3 placeholder TXMPmissing
    // globals: 0 TXMPshared, 1 placeholder TXMPlocal (level0 placeholder that lives in the level)
    private static LevelFiles Create()
    {
        var level = new DatFileBuilder();
        level.Add("TXMA", null, new PayloadWriter().At(0x1C).Int32(3)
            .Int32(Link.Encode(1)).Int32(Link.Encode(2)).Int32(Link.Encode(3)).ToArray());
        level.Add("TXMP", "TXMPlocal", new byte[8]);
        level.AddPlaceholder("TXMP", "TXMPshared");
        level.AddPlaceholder("TXMP", "TXMPmissing");

        var globals = new DatFileBuilder();
        globals.Add("TXMP", "TXMPshared", new byte[8]);
        globals.AddPlaceholder("TXMP", "TXMPlocal");

        return new LevelFiles(InstanceFile.Parse("level1_Final.dat", level.Build()),
            InstanceFile.Parse("level0_Final.dat", globals.Build()));
    }

    [Fact]
    public void Zero_link_resolves_to_null()
    {
        var files = Create();
        Assert.Null(files.Resolve(new InstanceRef(files.Level, 0), 0));
    }

    [Fact]
    public void Link_to_regular_instance_resolves_in_same_file()
    {
        var files = Create();
        var target = files.Resolve(new InstanceRef(files.Level, 0), Link.Encode(1));
        Assert.Equal(new InstanceRef(files.Level, 1), target);
    }

    [Fact]
    public void Placeholder_resolves_by_name_in_globals()
    {
        var files = Create();
        var target = files.Resolve(new InstanceRef(files.Level, 0), Link.Encode(2));
        Assert.Equal(new InstanceRef(files.Globals, 0), target);
    }

    [Fact]
    public void Placeholder_in_globals_resolves_against_the_level()
    {
        var files = Create();
        var target = files.ResolvePlaceholder(new InstanceRef(files.Globals, 1));
        Assert.Equal(new InstanceRef(files.Level, 1), target);
    }

    [Fact]
    public void Unresolved_placeholder_returns_null_and_records_its_name()
    {
        var files = Create();
        var unresolved = new List<string>();
        Assert.Null(files.Resolve(new InstanceRef(files.Level, 0), Link.Encode(3), unresolved));
        Assert.Equal(new[] { "TXMPmissing" }, unresolved);
    }

    [Fact]
    public void LinkedDescriptor_returns_the_placeholder_itself()
    {
        var files = Create();
        Assert.Equal("TXMPmissing", files.LinkedDescriptor(new InstanceRef(files.Level, 0), Link.Encode(3))?.Name);
    }

    [Fact]
    public void Out_of_range_link_throws_with_context()
    {
        var files = Create();
        var ex = Assert.Throws<OniFormatException>(() => files.Resolve(new InstanceRef(files.Level, 0), Link.Encode(99)));
        Assert.StartsWith("level1_Final.dat #0 TXMA", ex.Message);
        Assert.Contains("#99", ex.Message);
    }

    [Fact]
    public void Malformed_link_throws()
    {
        var files = Create();
        Assert.Throws<OniFormatException>(() => files.Resolve(new InstanceRef(files.Level, 0), 0x0102));
    }
}
```

`tests/OniNextgen.Formats.Tests/Container/GameDataTests.cs`:
```csharp
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Container;

public class GameDataTests
{
    private static readonly byte[] EmptyDat = new DatFileBuilder().Build();

    [Fact]
    public void Open_discovers_levels_case_insensitively_and_sorts()
    {
        using var dir = new TempDir();
        dir.Write("level0_Final.dat", EmptyDat);
        dir.Write("LEVEL2_FINAL.DAT", EmptyDat);
        dir.Write("level10_Final.dat", EmptyDat);
        dir.Write("level1_Final.dat", EmptyDat);
        dir.Write("level1_Final.dat.bak", EmptyDat);

        using var data = GameData.Open(dir.Path);

        Assert.Equal(new[] { 1, 2, 10 }, data.LevelNumbers);
        Assert.EndsWith("LEVEL2_FINAL.DAT", data.FilePath(2));
        Assert.Equal(DataEdition.Vanilla, data.Edition);
    }

    [Fact]
    public void Detects_AE_by_installed_mods_xml()
    {
        using var dir = new TempDir();
        dir.Write("level0_Final.dat", EmptyDat);
        dir.Write("installed_mods.xml", "<MIL/>"u8.ToArray());

        using var data = GameData.Open(dir.Path);

        Assert.Equal(DataEdition.AnniversaryEdition, data.Edition);
    }

    [Fact]
    public void Open_without_level0_explains_what_is_missing()
    {
        using var dir = new TempDir();
        dir.Write("readme.txt", "hi"u8.ToArray());

        var ex = Assert.Throws<OniFormatException>(() => GameData.Open(dir.Path));
        Assert.Contains("level0_Final.dat", ex.Message);
    }

    [Fact]
    public void Open_rejects_corrupt_level0()
    {
        using var dir = new TempDir();
        dir.Write("level0_Final.dat", new byte[100]);

        var ex = Assert.Throws<OniFormatException>(() => GameData.Open(dir.Path));
        Assert.StartsWith("level0_Final.dat", ex.Message);
    }

    [Fact]
    public void ResolveFolder_prefers_AE_GameDataFolder_under_the_Oni_root()
    {
        using var dir = new TempDir();
        dir.Write(Path.Combine("GameDataFolder", "level0_Final.dat"), EmptyDat);
        dir.Write(Path.Combine("AE", "GameDataFolder", "level0_Final.dat"), EmptyDat);

        Assert.Equal(Path.Combine(dir.Path, "AE", "GameDataFolder"), GameData.ResolveFolder(dir.Path));
    }

    [Fact]
    public void ResolveFolder_finds_vanilla_GameDataFolder_and_accepts_the_folder_itself()
    {
        using var dir = new TempDir();
        var gdf = Path.Combine(dir.Path, "GameDataFolder");
        dir.Write(Path.Combine("GameDataFolder", "level0_Final.dat"), EmptyDat);

        Assert.Equal(gdf, GameData.ResolveFolder(dir.Path));
        Assert.Equal(gdf, GameData.ResolveFolder(gdf));
    }

    [Fact]
    public void ResolveFolder_explains_when_nothing_is_found()
    {
        using var dir = new TempDir();
        var ex = Assert.Throws<OniFormatException>(() => GameData.ResolveFolder(dir.Path));
        Assert.Contains("level0_Final.dat", ex.Message);
    }

    [Fact]
    public void OpenLevel_rejects_level0()
    {
        using var dir = new TempDir();
        dir.Write("level0_Final.dat", EmptyDat);
        using var data = GameData.Open(dir.Path);

        Assert.Throws<ArgumentOutOfRangeException>(() => data.OpenLevel(0));
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter "LevelFilesTests|GameDataTests"`
Expected: build FAILS: `InstanceRef`, `LevelFiles`, `GameData`, `DataEdition` not found.

- [ ] **Step 3: Implement**

`src/OniNextgen.Formats/Container/InstanceRef.cs`:
```csharp
namespace OniNextgen.Formats.Container;

/// <summary>Handle to one instance in one file.</summary>
public readonly record struct InstanceRef(InstanceFile File, int Index)
{
    public InstanceDescriptor Descriptor => File.Instances[Index];
    public Tag Tag => Descriptor.Tag;
    public ReadOnlySpan<byte> Data => File.GetData(Index);

    public override string ToString() => $"{File.FileName} #{Index} {Tag} {Descriptor.Name}";
}
```

`src/OniNextgen.Formats/Container/LevelFiles.cs`:
```csharp
namespace OniNextgen.Formats.Container;

/// <summary>
/// A level file together with level0_Final (shared data). Links are file-local; placeholders are
/// resolved by full name, first in the level, then in level0.
/// </summary>
public sealed class LevelFiles : IDisposable
{
    public LevelFiles(InstanceFile level, InstanceFile globals)
    {
        Level = level;
        Globals = globals;
    }

    public InstanceFile Level { get; }
    public InstanceFile Globals { get; }

    /// <summary>The descriptor a link points at in <paramref name="from"/>'s file (placeholders not followed).</summary>
    public InstanceDescriptor? LinkedDescriptor(InstanceRef from, int rawLink)
    {
        if (rawLink == 0) return null;
        if ((rawLink & 0xFF) != 1)
            throw new OniFormatException(from.File.FileName, $"malformed link 0x{rawLink:X8}", from.Index, from.Tag);
        int index = (int)((uint)rawLink >> 8);
        if (index >= from.File.Instances.Count)
            throw new OniFormatException(from.File.FileName,
                $"link to #{index} out of range ({from.File.Instances.Count} instances)", from.Index, from.Tag);
        return from.File.Instances[index];
    }

    /// <summary>Follows a link; returns null for "no link" and for unresolved placeholders (whose names go into <paramref name="unresolved"/>).</summary>
    public InstanceRef? Resolve(InstanceRef from, int rawLink, ICollection<string>? unresolved = null)
    {
        var target = LinkedDescriptor(from, rawLink);
        return target is null ? null : ResolvePlaceholder(new InstanceRef(from.File, target.Index), unresolved);
    }

    public InstanceRef? ResolvePlaceholder(InstanceRef instance, ICollection<string>? unresolved = null)
    {
        if (!instance.Descriptor.IsPlaceholder) return instance;
        var name = instance.Descriptor.Name;
        if (name is not null)
        {
            if (Level.TryFind(name, out int i)) return new InstanceRef(Level, i);
            if (Globals.TryFind(name, out int g)) return new InstanceRef(Globals, g);
        }
        unresolved?.Add(name ?? $"{instance.File.FileName} #{instance.Index}");
        return null;
    }

    public void Dispose() => Level.Dispose();
}
```

`src/OniNextgen.Formats/Container/GameData.cs`:
```csharp
using System.Text.RegularExpressions;

namespace OniNextgen.Formats.Container;

public enum DataEdition
{
    Vanilla,
    AnniversaryEdition,
}

/// <summary>An Oni GameDataFolder: discovers levelN_Final.dat files and keeps level0_Final open.</summary>
public sealed class GameData : IDisposable
{
    private static readonly Regex LevelFile =
        new(@"^level(\d+)_final\.dat$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private readonly Dictionary<int, string> _files;

    private GameData(string folder, DataEdition edition, Dictionary<int, string> files, InstanceFile globals)
    {
        Folder = folder;
        Edition = edition;
        _files = files;
        Globals = globals;
        LevelNumbers = files.Keys.Where(n => n != 0).OrderBy(n => n).ToList();
    }

    public string Folder { get; }
    public DataEdition Edition { get; }
    public IReadOnlyList<int> LevelNumbers { get; }
    public InstanceFile Globals { get; }

    /// <summary>Accepts a GameDataFolder, or an Oni root containing AE/GameDataFolder (preferred) or GameDataFolder.</summary>
    public static string ResolveFolder(string path)
    {
        foreach (var candidate in new[] { path, Path.Combine(path, "AE", "GameDataFolder"), Path.Combine(path, "GameDataFolder") })
            if (Directory.Exists(candidate) && FindLevelFiles(candidate).ContainsKey(0))
                return candidate;
        throw new OniFormatException(path,
            "no level0_Final.dat here or in AE/GameDataFolder or GameDataFolder; choose your Oni folder or its GameDataFolder");
    }

    public static GameData Open(string folder)
    {
        if (!Directory.Exists(folder))
            throw new OniFormatException(folder, "folder does not exist");
        var files = FindLevelFiles(folder);
        if (!files.TryGetValue(0, out var level0))
            throw new OniFormatException(folder, "level0_Final.dat not found; this is not an Oni GameDataFolder");
        var globals = InstanceFile.Open(level0);
        bool ae = Directory.EnumerateFiles(folder).Any(f =>
            string.Equals(Path.GetFileName(f), "installed_mods.xml", StringComparison.OrdinalIgnoreCase));
        return new GameData(folder, ae ? DataEdition.AnniversaryEdition : DataEdition.Vanilla, files, globals);
    }

    public string FilePath(int number) =>
        _files.TryGetValue(number, out var path)
            ? path
            : throw new ArgumentOutOfRangeException(nameof(number), number, "no such level file");

    public LevelFiles OpenLevel(int number)
    {
        if (number == 0)
            throw new ArgumentOutOfRangeException(nameof(number), "level0 holds shared data, not a level");
        return new LevelFiles(InstanceFile.Open(FilePath(number)), Globals);
    }

    public void Dispose() => Globals.Dispose();

    private static Dictionary<int, string> FindLevelFiles(string folder)
    {
        var result = new Dictionary<int, string>();
        foreach (var file in Directory.EnumerateFiles(folder))
        {
            var match = LevelFile.Match(Path.GetFileName(file));
            if (match.Success && int.TryParse(match.Groups[1].Value, out int n))
                result.TryAdd(n, file);
        }
        return result;
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test`
Expected: PASS (all tests).

- [ ] **Step 5: Commit**

```bash
git add -A
git commit -m "Resolve links and placeholders across level and level0; discover data folders" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---
### Task 4: Environment templates (`PNTA`, `TXCA`, `TXMA`, `AGQR`, `AGQG`, `AKEV`, `ONLV`)

**Files:**
- Create: `src/OniNextgen.Formats/Templates/InstanceReader.cs`, `ArrayTemplates.cs`, `Agqg.cs`, `Akev.cs`, `Onlv.cs`
- Create: `tests/OniNextgen.Formats.Tests/Templates/TemplateTests.cs`
- Create: `docs/formats/environment.md`

**Interfaces:**
- Consumes: `InstanceRef`, `Tag`, `Link`, `OniFormatException` (Tasks 1–3); `DatFileBuilder`, `PayloadWriter` (Task 2).
- Produces (namespace `OniNextgen.Formats.Templates`):
  - `readonly ref struct InstanceReader(InstanceRef instance, Tag expected)` with `int Size`, `ReadInt32`, `ReadUInt32`, `ReadUInt16`, `ReadSingle`, `ReadVector2`, `ReadVector3`, `ReadFixedString(int offset, int length)`, `ReadArrayCount(int countOffset, int dataOffset, int elementSize)` and `OniFormatException Error(int offset, string message)`
  - `Pnta.Read → Vector3[]`, `Txca.Read → Vector2[]`, `Txma.Read → int[]` (raw links), `Agqr.Read → ushort[]`, `Agqg.Read → GunkQuad[]`, `Akev.Read → AkevRecord`, `Onlv.Read → OnlvRecord`. Each class has `static readonly Tag Id`.
  - `[Flags] enum GunkFlags : uint` (21 named bits, see code)
  - `readonly record struct GunkQuad(int P0..P3, int T0..T3, uint C0..C3, GunkFlags Flags, int ObjectId)` with `Point(int corner)`, `TexCoord(int corner)`, `Color(int corner)`. Colors are `0x00RRGGBB`.
  - `sealed record AkevRecord(int Points, int Planes, int TexCoords, int Quads, int QuadTextures, int Textures, Vector3 BoundsMin, Vector3 BoundsMax)` (link fields are raw links)
  - `sealed record OnlvRecord(string Name, int Environment)`

- [ ] **Step 1: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Templates/TemplateTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class TemplateTests
{
    private static InstanceRef Instance(string tag, byte[] payload)
    {
        var b = new DatFileBuilder();
        b.Add(tag, null, payload);
        return new InstanceRef(InstanceFile.Parse("t.dat", b.Build()), 0);
    }

    [Fact]
    public void Pnta_reads_positions_after_the_bounds_header()
    {
        var r = Instance("PNTA", new PayloadWriter().At(0x3C).Int32(2).Vector3(1, 2, 3).Vector3(-4, 5.5f, 6).ToArray());
        Assert.Equal(new[] { new Vector3(1, 2, 3), new Vector3(-4, 5.5f, 6) }, Pnta.Read(r));
    }

    [Fact]
    public void Txca_reads_texture_coordinates()
    {
        var r = Instance("TXCA", new PayloadWriter().At(0x1C).Int32(2).Vector2(0, 1).Vector2(1.25f, 0.5f).ToArray());
        Assert.Equal(new[] { new Vector2(0, 1), new Vector2(1.25f, 0.5f) }, Txca.Read(r));
    }

    [Fact]
    public void Txma_reads_raw_links()
    {
        var r = Instance("TXMA", new PayloadWriter().At(0x1C).Int32(2).Int32(Link.Encode(36)).Int32(0).ToArray());
        Assert.Equal(new[] { Link.Encode(36), 0 }, Txma.Read(r));
    }

    [Fact]
    public void Agqr_reads_texture_index_from_low_16_bits()
    {
        var r = Instance("AGQR", new PayloadWriter().At(0x1C).Int32(2).UInt32(0x79).UInt32(0x75).ToArray());
        Assert.Equal(new ushort[] { 121, 117 }, Agqr.Read(r));
    }

    [Fact]
    public void Agqg_reads_quads_exactly_like_the_first_AE_warehouse_quad()
    {
        // Bytes as found in AE level1_Final.dat; OniSplit shows the same values.
        var payload = new PayloadWriter().At(0x1C).Int32(1)
            .Int32(0).Int32(1).Int32(2).Int32(3)
            .Int32(14740).Int32(14741).Int32(14737).Int32(14732)
            .UInt32(0x0087897B).UInt32(0x0085877A).UInt32(0x0085877A).UInt32(0x0086897B)
            .UInt32(0x02100000).Int32(-1)
            .ToArray();

        var quad = Assert.Single(Agqg.Read(Instance("AGQG", payload)));

        Assert.Equal(new GunkQuad(0, 1, 2, 3, 14740, 14741, 14737, 14732,
            0x0087897B, 0x0085877A, 0x0085877A, 0x0086897B,
            GunkFlags.Vertical | GunkFlags.ProjectionBit0, -1), quad);
        Assert.Equal(2, quad.Point(2));
        Assert.Equal(14732, quad.TexCoord(3));
        Assert.Equal(0x0085877Au, quad.Color(1));
    }

    [Fact]
    public void Akev_reads_links_and_bounds()
    {
        var payload = new PayloadWriter().At(0x08)
            .Int32(Link.Encode(1)).Int32(Link.Encode(2)).Int32(Link.Encode(3)).Int32(Link.Encode(4))
            .Int32(Link.Encode(5)).Int32(Link.Encode(6)).Int32(Link.Encode(7)).Int32(Link.Encode(8))
            .At(0x4C).Vector3(-2148, -400, -1638).Vector3(1053, 540, 1563)
            .At(0x80).ToArray();

        var akev = Akev.Read(Instance("AKEV", payload));

        Assert.Equal(new AkevRecord(Link.Encode(1), Link.Encode(2), Link.Encode(3), Link.Encode(4), Link.Encode(5),
            Link.Encode(8), new Vector3(-2148, -400, -1638), new Vector3(1053, 540, 1563)), akev);
    }

    [Fact]
    public void Onlv_reads_name_and_environment_link()
    {
        var payload = new PayloadWriter().At(0x08).FixedString("EnvWarehouse", 64).Int32(Link.Encode(271)).ToArray();
        Assert.Equal(new OnlvRecord("EnvWarehouse", Link.Encode(271)), Onlv.Read(Instance("ONLV", payload)));
    }

    [Fact]
    public void Array_count_beyond_instance_size_throws_with_context()
    {
        var r = Instance("PNTA", new PayloadWriter().At(0x3C).Int32(1000).ToArray());
        var ex = Assert.Throws<OniFormatException>(() => Pnta.Read(r));
        Assert.StartsWith("t.dat #0 PNTA @0x3C:", ex.Message);
    }

    [Fact]
    public void Reading_with_the_wrong_parser_throws()
    {
        var r = Instance("TXCA", new PayloadWriter().At(0x1C).Int32(0).ToArray());
        var ex = Assert.Throws<OniFormatException>(() => Pnta.Read(r));
        Assert.Contains("expected PNTA, found TXCA", ex.Message);
    }

    [Fact]
    public void Reading_a_placeholder_throws()
    {
        var b = new DatFileBuilder();
        b.AddPlaceholder("PNTA", "PNTAx");
        var r = new InstanceRef(InstanceFile.Parse("t.dat", b.Build()), 0);
        var ex = Assert.Throws<OniFormatException>(() => Pnta.Read(r));
        Assert.Contains("placeholder", ex.Message);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter TemplateTests`
Expected: build FAILS: namespace `OniNextgen.Formats.Templates` not found.

- [ ] **Step 3: Implement**

`src/OniNextgen.Formats/Templates/InstanceReader.cs`:
```csharp
using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>Bounds-checked reads from one instance. Offsets count from the instance start (8-byte header included).</summary>
public readonly ref struct InstanceReader
{
    private readonly ReadOnlySpan<byte> _data;
    private readonly InstanceRef _instance;

    public InstanceReader(InstanceRef instance, Tag expected)
    {
        if (instance.Tag != expected)
            throw new OniFormatException(instance.File.FileName, $"expected {expected}, found {instance.Tag}",
                instance.Index, instance.Tag);
        if (instance.Descriptor.IsPlaceholder)
            throw new OniFormatException(instance.File.FileName, "placeholder has no data; resolve it first",
                instance.Index, instance.Tag);
        _instance = instance;
        _data = instance.Data;
    }

    public int Size => _data.Length;

    public int ReadInt32(int offset) => BinaryPrimitives.ReadInt32LittleEndian(Slice(offset, 4));
    public uint ReadUInt32(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(Slice(offset, 4));
    public ushort ReadUInt16(int offset) => BinaryPrimitives.ReadUInt16LittleEndian(Slice(offset, 2));
    public float ReadSingle(int offset) => BinaryPrimitives.ReadSingleLittleEndian(Slice(offset, 4));
    public Vector2 ReadVector2(int offset) => new(ReadSingle(offset), ReadSingle(offset + 4));
    public Vector3 ReadVector3(int offset) => new(ReadSingle(offset), ReadSingle(offset + 4), ReadSingle(offset + 8));

    public string ReadFixedString(int offset, int length)
    {
        var bytes = Slice(offset, length);
        int end = bytes.IndexOf((byte)0);
        return Encoding.Latin1.GetString(end < 0 ? bytes : bytes[..end]);
    }

    /// <summary>Reads an int32 element count and checks that count × elementSize fits after dataOffset.</summary>
    public int ReadArrayCount(int countOffset, int dataOffset, int elementSize)
    {
        int count = ReadInt32(countOffset);
        if (count < 0 || dataOffset + (long)count * elementSize > _data.Length)
            throw Error(countOffset,
                $"array of {count} x {elementSize} bytes at 0x{dataOffset:X} exceeds instance size {_data.Length}");
        return count;
    }

    public OniFormatException Error(int offset, string message) =>
        new(_instance.File.FileName, message, _instance.Index, _instance.Tag, offset);

    private ReadOnlySpan<byte> Slice(int offset, int length)
    {
        if (offset < 0 || offset + length > _data.Length)
            throw Error(offset, $"read of {length} bytes beyond instance size {_data.Length}");
        return _data.Slice(offset, length);
    }
}
```

`src/OniNextgen.Formats/Templates/ArrayTemplates.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>Point array: bounding box and sphere (unused), count at 0x3C, Vector3 elements at 0x40.</summary>
public static class Pnta
{
    public static readonly Tag Id = Tag.Parse("PNTA");

    public static Vector3[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount(0x3C, 0x40, 12);
        var result = new Vector3[count];
        for (int i = 0; i < count; i++) result[i] = r.ReadVector3(0x40 + i * 12);
        return result;
    }
}

/// <summary>Texture coordinate array: count at 0x1C, Vector2 elements at 0x20.</summary>
public static class Txca
{
    public static readonly Tag Id = Tag.Parse("TXCA");

    public static Vector2[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount(0x1C, 0x20, 8);
        var result = new Vector2[count];
        for (int i = 0; i < count; i++) result[i] = r.ReadVector2(0x20 + i * 8);
        return result;
    }
}

/// <summary>Texture list: count at 0x1C, raw links to TXMP at 0x20.</summary>
public static class Txma
{
    public static readonly Tag Id = Tag.Parse("TXMA");

    public static int[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount(0x1C, 0x20, 4);
        var result = new int[count];
        for (int i = 0; i < count; i++) result[i] = r.ReadInt32(0x20 + i * 4);
        return result;
    }
}

/// <summary>Per-quad render info: count at 0x1C, 4-byte elements at 0x20; low 16 bits = index into the level's TXMA.</summary>
public static class Agqr
{
    public static readonly Tag Id = Tag.Parse("AGQR");

    public static ushort[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount(0x1C, 0x20, 4);
        var result = new ushort[count];
        for (int i = 0; i < count; i++) result[i] = r.ReadUInt16(0x20 + i * 4);
        return result;
    }
}
```

`src/OniNextgen.Formats/Templates/Agqg.cs`:
```csharp
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>Level quad flags; names match OniSplit's XML export.</summary>
[Flags]
public enum GunkFlags : uint
{
    None = 0,
    DoorFrame = 0x1,
    Ghost = 0x2,
    StairsUp = 0x4,
    StairsDown = 0x8,
    Stairs = 0x10,
    Triangle = 0x40,
    Transparent = 0x80,
    TwoSided = 0x200,
    NoCollision = 0x800,
    Invisible = 0x2000,
    NoObjectCollision = 0x4000,
    NoCharacterCollision = 0x8000,
    NoOcclusion = 0x10000,
    Horizontal = 0x80000,
    Vertical = 0x100000,
    NoDecals = 0x800000,
    Furniture = 0x1000000,
    ProjectionBit0 = 0x2000000,
    ProjectionBit1 = 0x4000000,
    SoundTransparent = 0x8000000,
    Impassable = 0x10000000,
}

/// <summary>
/// One level quad. P = indices into the PNTA, T = indices into the TXCA, C = baked vertex light as 0x00RRGGBB.
/// Triangles (flag Triangle) repeat the third corner in P3/T3.
/// </summary>
public readonly record struct GunkQuad(
    int P0, int P1, int P2, int P3,
    int T0, int T1, int T2, int T3,
    uint C0, uint C1, uint C2, uint C3,
    GunkFlags Flags, int ObjectId)
{
    public int Point(int corner) => corner switch
    {
        0 => P0, 1 => P1, 2 => P2, 3 => P3,
        _ => throw new ArgumentOutOfRangeException(nameof(corner)),
    };

    public int TexCoord(int corner) => corner switch
    {
        0 => T0, 1 => T1, 2 => T2, 3 => T3,
        _ => throw new ArgumentOutOfRangeException(nameof(corner)),
    };

    public uint Color(int corner) => corner switch
    {
        0 => C0, 1 => C1, 2 => C2, 3 => C3,
        _ => throw new ArgumentOutOfRangeException(nameof(corner)),
    };
}

/// <summary>Level quads: count at 0x1C, 56-byte quads at 0x20.</summary>
public static class Agqg
{
    public static readonly Tag Id = Tag.Parse("AGQG");
    private const int QuadSize = 56;

    public static GunkQuad[] Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        int count = r.ReadArrayCount(0x1C, 0x20, QuadSize);
        var result = new GunkQuad[count];
        for (int i = 0; i < count; i++)
        {
            int b = 0x20 + i * QuadSize;
            result[i] = new GunkQuad(
                r.ReadInt32(b), r.ReadInt32(b + 4), r.ReadInt32(b + 8), r.ReadInt32(b + 12),
                r.ReadInt32(b + 16), r.ReadInt32(b + 20), r.ReadInt32(b + 24), r.ReadInt32(b + 28),
                r.ReadUInt32(b + 32), r.ReadUInt32(b + 36), r.ReadUInt32(b + 40), r.ReadUInt32(b + 44),
                (GunkFlags)r.ReadUInt32(b + 48), r.ReadInt32(b + 52));
        }
        return result;
    }
}
```

`src/OniNextgen.Formats/Templates/Akev.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>Level environment. Link fields hold raw links (resolve via LevelFiles). Only what rendering needs.</summary>
public sealed record AkevRecord(
    int Points, int Planes, int TexCoords, int Quads, int QuadTextures, int Textures,
    Vector3 BoundsMin, Vector3 BoundsMax);

public static class Akev
{
    public static readonly Tag Id = Tag.Parse("AKEV");

    public static AkevRecord Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        return new AkevRecord(
            Points: r.ReadInt32(0x08),
            Planes: r.ReadInt32(0x0C),
            TexCoords: r.ReadInt32(0x10),
            Quads: r.ReadInt32(0x14),
            QuadTextures: r.ReadInt32(0x18),
            Textures: r.ReadInt32(0x24),
            BoundsMin: r.ReadVector3(0x4C),
            BoundsMax: r.ReadVector3(0x58));
    }
}
```

`src/OniNextgen.Formats/Templates/Onlv.cs`:
```csharp
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

/// <summary>Level descriptor: 64-byte name at 0x08, AKEV link at 0x48.</summary>
public sealed record OnlvRecord(string Name, int Environment);

public static class Onlv
{
    public static readonly Tag Id = Tag.Parse("ONLV");

    public static OnlvRecord Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        return new OnlvRecord(r.ReadFixedString(0x08, 64), r.ReadInt32(0x48));
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test`
Expected: PASS (all tests).

- [ ] **Step 5: Write the format notes**

`docs/formats/environment.md`:
```markdown
# Level environment (ONLV, AKEV and its arrays)

Offsets count from the instance start, including the 8-byte instance header. Verified against AE and
vanilla `level1_Final.dat` and OniSplit's XML export (2026-10-12).

## ONLV: level descriptor (one per level file; none in level0)
| Offset | Type | Meaning |
|---|---|---|
| 0x08 | char[64] | level name, e.g. `EnvWarehouse` |
| 0x48 | link | AKEV |

## AKEV: environment (one per level file)
| Offset | Type | Meaning |
|---|---|---|
| 0x08 | link | PNTA points |
| 0x0C | link | PLEA planes |
| 0x10 | link | TXCA texture coordinates |
| 0x14 | link | AGQG quads |
| 0x18 | link | AGQR quad render info |
| 0x1C | link | AGQC quad collision (unused) |
| 0x20 | link | AGDB debug (unused) |
| 0x24 | link | TXMA textures |
| 0x4C | float[3] | bounding box min |
| 0x58 | float[3] | bounding box max |
Later fields (BNV, BSP, octree, door frames) are not needed for rendering.

## Arrays
| Tag | Count at | Data at | Element |
|---|---|---|---|
| PNTA | 0x3C | 0x40 | float[3] position (bounding box and sphere before the count are unused) |
| TXCA | 0x1C | 0x20 | float[2] UV |
| TXMA | 0x1C | 0x20 | link to TXMP (often a placeholder resolved in level0) |
| AGQR | 0x1C | 0x20 | uint16 index into TXMA + uint16 (always 0 so far) |
| AGQG | 0x1C | 0x20 | 56-byte quad, below |

## AGQG quad (56 bytes)
| +Offset | Type | Meaning |
|---|---|---|
| 0x00 | int32[4] | PNTA indices |
| 0x10 | int32[4] | TXCA indices |
| 0x20 | uint32[4] | baked vertex light, `0x00RRGGBB` (OniSplit prints "R G B 0") |
| 0x30 | uint32 | flags (below) |
| 0x34 | int32 | object id (-1 = none) |

Triangles have flag `Triangle` and repeat the third corner in the fourth slot. Render corners 0,1,2 only.
Quads are split into (0,1,2) and (0,2,3).

### Flags (bit → OniSplit name)
`0x1` DoorFrame · `0x2` Ghost · `0x4` StairsUp · `0x8` StairsDown · `0x10` Stairs · `0x40` Triangle ·
`0x80` Transparent · `0x200` TwoSided · `0x800` NoCollision · `0x2000` Invisible · `0x4000` NoObjectCollision ·
`0x8000` NoCharacterCollision · `0x10000` NoOcclusion · `0x80000` Horizontal · `0x100000` Vertical ·
`0x800000` NoDecals · `0x1000000` Furniture · `0x2000000` ProjectionBit0 · `0x4000000` ProjectionBit1 ·
`0x8000000` SoundTransparent · `0x10000000` Impassable.
The viewer skips `Invisible` quads. `Transparent` maps to alpha blending and `TwoSided` disables culling.

## Coordinates
Oni is Y-up; level bounds in the AE warehouse are roughly -2148..1053 (X), -400..540 (Y), -1638..1563 (Z).
Handedness, winding and scale are settled in the viewer (Task 10) and recorded here.
```

- [ ] **Step 6: Commit**

```bash
git add -A
git commit -m "Parse level environment templates" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 5: Textures: `TXMP` and the pixel decoders

**Files:**
- Create: `src/OniNextgen.Formats/Textures/TexturePixelFormat.cs`, `TextureFlags.cs`, `TextureDecoder.cs`
- Create: `src/OniNextgen.Formats/Templates/Txmp.cs`
- Create: `tests/OniNextgen.Formats.Tests/Templates/TxmpTests.cs`, `tests/OniNextgen.Formats.Tests/Textures/TextureDecoderTests.cs`
- Create: `docs/formats/textures.md`

**Interfaces:**
- Consumes: `InstanceReader`, `InstanceRef`, `Tag` (Tasks 1–4).
- Produces:
  - `enum TexturePixelFormat : uint { Bgra4444 = 0, Bgr555 = 1, Bgra5551 = 2, Bgrx8888 = 8, Dxt1 = 9 }`
  - `[Flags] enum TextureFlags : uint { None = 0, HasMipMaps = 0x1, DisableUWrap = 0x4, DisableVWrap = 0x8, AdditiveBlend = 0x400 }`
  - `sealed record TxmpRecord(TextureFlags Flags, int Width, int Height, TexturePixelFormat Format, int Animation, int EnvironmentMap, uint RawOffset)`; `static class Txmp { Tag Id; const int FormatOffset = 0x90; TxmpRecord Read(InstanceRef) }`
  - `static class TextureDecoder { int DataSize(TexturePixelFormat, int width, int height); byte[] Decode(TexturePixelFormat, ReadOnlySpan<byte> source, int width, int height) /* RGBA8, row 0 = top */; bool HasTransparency(ReadOnlySpan<byte> rgba); }`. `DataSize` and `Decode` throw `NotSupportedException` for unknown formats; `Decode` throws `ArgumentException` for short input.

- [ ] **Step 1: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Templates/TxmpTests.cs`:
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Formats.Textures;

namespace OniNextgen.Formats.Tests.Templates;

public class TxmpTests
{
    [Fact]
    public void Reads_header_fields_like_TXMP330BINSIDE01()
    {
        var payload = new PayloadWriter().At(0x88)
            .UInt32(0x1001).UInt16(128).UInt16(64).UInt32(1)
            .Int32(Link.Encode(3)).Int32(0).UInt32(0x6CC040).UInt32(0)
            .At(0xC0).ToArray();
        var b = new DatFileBuilder();
        b.Add("TXMP", "TXMP330BINSIDE01", payload);

        var txmp = Txmp.Read(new InstanceRef(InstanceFile.Parse("t.dat", b.Build()), 0));

        Assert.Equal(new TxmpRecord((TextureFlags)0x1001, 128, 64, TexturePixelFormat.Bgr555,
            Link.Encode(3), 0, 0x6CC040), txmp);
        Assert.True(txmp.Flags.HasFlag(TextureFlags.HasMipMaps));
    }
}
```

`tests/OniNextgen.Formats.Tests/Textures/TextureDecoderTests.cs`:
```csharp
using OniNextgen.Formats.Textures;

namespace OniNextgen.Formats.Tests.Textures;

public class TextureDecoderTests
{
    private static byte[] Px16(int value) => BitConverter.GetBytes((ushort)value);

    [Fact]
    public void Bgr555_expands_with_bit_replication_and_is_opaque() =>
        Assert.Equal(new byte[] { 255, 0, 132, 255 },
            TextureDecoder.Decode(TexturePixelFormat.Bgr555, Px16(0x7C10), 1, 1));

    [Theory]
    [InlineData(0xFC00, 255)]
    [InlineData(0x7C00, 0)]
    public void Bgra5551_uses_the_top_bit_as_alpha(int value, int alpha) =>
        Assert.Equal(new byte[] { 255, 0, 0, (byte)alpha },
            TextureDecoder.Decode(TexturePixelFormat.Bgra5551, Px16(value), 1, 1));

    [Fact]
    public void Bgra4444_expands_each_nibble() =>
        Assert.Equal(new byte[] { 136, 68, 204, 255 },
            TextureDecoder.Decode(TexturePixelFormat.Bgra4444, Px16(0xF84C), 1, 1));

    [Fact]
    public void Bgrx8888_swaps_to_rgba_and_ignores_the_fourth_byte() =>
        // First pixel of TXMPafternoon_back (vanilla level1); OniSplit exports (237, 205, 199, 255).
        Assert.Equal(new byte[] { 237, 205, 199, 255 },
            TextureDecoder.Decode(TexturePixelFormat.Bgrx8888, new byte[] { 0xC7, 0xCD, 0xED, 0x00 }, 1, 1));

    [Fact]
    public void Dxt1_four_color_block()
    {
        // c0 = red (0xF800) > c1 = blue (0x001F); pixels 0..3 use palette entries 0..3, the rest entry 0.
        var block = new byte[] { 0x00, 0xF8, 0x1F, 0x00, 0xE4, 0x00, 0x00, 0x00 };
        var rgba = TextureDecoder.Decode(TexturePixelFormat.Dxt1, block, 4, 4);

        Assert.Equal(new byte[] { 255, 0, 0, 255 }, rgba[0..4]);
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, rgba[4..8]);
        Assert.Equal(new byte[] { 170, 0, 85, 255 }, rgba[8..12]);
        Assert.Equal(new byte[] { 85, 0, 170, 255 }, rgba[12..16]);
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, rgba[60..64]);
    }

    [Fact]
    public void Dxt1_three_color_block_has_transparent_black()
    {
        // c0 = blue (0x001F) <= c1 = red (0xF800): entry 2 = average, entry 3 = transparent black.
        var block = new byte[] { 0x1F, 0x00, 0x00, 0xF8, 0b11_10_00_00, 0x00, 0x00, 0x00 };
        var rgba = TextureDecoder.Decode(TexturePixelFormat.Dxt1, block, 4, 4);

        Assert.Equal(new byte[] { 127, 0, 127, 255 }, rgba[8..12]);
        Assert.Equal(new byte[] { 0, 0, 0, 0 }, rgba[12..16]);
        Assert.True(TextureDecoder.HasTransparency(rgba));
    }

    [Fact]
    public void Dxt1_smaller_than_a_block_is_cropped()
    {
        var block = new byte[] { 0x00, 0xF8, 0x1F, 0x00, 0xE4, 0x00, 0x00, 0x00 };
        var rgba = TextureDecoder.Decode(TexturePixelFormat.Dxt1, block, 2, 2);

        Assert.Equal(16, rgba.Length);
        Assert.Equal(new byte[] { 255, 0, 0, 255, 0, 0, 255, 255, 255, 0, 0, 255, 255, 0, 0, 255 }, rgba);
    }

    [Theory]
    [InlineData(TexturePixelFormat.Bgr555, 4, 2, 16)]
    [InlineData(TexturePixelFormat.Bgra4444, 1, 1, 2)]
    [InlineData(TexturePixelFormat.Bgrx8888, 2, 2, 16)]
    [InlineData(TexturePixelFormat.Dxt1, 8, 8, 32)]
    [InlineData(TexturePixelFormat.Dxt1, 2, 2, 8)]
    [InlineData(TexturePixelFormat.Dxt1, 6, 6, 32)]
    public void DataSize_matches_format(TexturePixelFormat format, int width, int height, int expected) =>
        Assert.Equal(expected, TextureDecoder.DataSize(format, width, height));

    [Fact]
    public void Decode_rejects_short_input() =>
        Assert.Throws<ArgumentException>(() => TextureDecoder.Decode(TexturePixelFormat.Bgr555, new byte[3], 2, 1));

    [Fact]
    public void Unknown_format_is_not_supported() =>
        Assert.Throws<NotSupportedException>(() => TextureDecoder.Decode((TexturePixelFormat)3, new byte[16], 2, 2));

    [Fact]
    public void HasTransparency_is_false_for_opaque_pixels() =>
        Assert.False(TextureDecoder.HasTransparency(new byte[] { 1, 2, 3, 255, 4, 5, 6, 255 }));
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter "TxmpTests|TextureDecoderTests"`
Expected: build FAILS: namespace `OniNextgen.Formats.Textures` not found.

- [ ] **Step 3: Implement**

`src/OniNextgen.Formats/Textures/TexturePixelFormat.cs`:
```csharp
namespace OniNextgen.Formats.Textures;

/// <summary>TXMP pixel formats seen in PC retail and AE data (0x90 in TXMP).</summary>
public enum TexturePixelFormat : uint
{
    Bgra4444 = 0,
    Bgr555 = 1,
    Bgra5551 = 2,
    Bgrx8888 = 8,
    Dxt1 = 9,
}
```

`src/OniNextgen.Formats/Textures/TextureFlags.cs`:
```csharp
namespace OniNextgen.Formats.Textures;

/// <summary>TXMP flags we use. Other bits occur (0x10, 0x40, 0x100, 0x200, 0x1000 on almost all, ...) and are ignored.</summary>
[Flags]
public enum TextureFlags : uint
{
    None = 0,
    HasMipMaps = 0x1,
    DisableUWrap = 0x4,
    DisableVWrap = 0x8,
    AdditiveBlend = 0x400,
}
```

`src/OniNextgen.Formats/Templates/Txmp.cs`:
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Textures;

namespace OniNextgen.Formats.Templates;

/// <summary>Texture header. Pixels live in the .raw file at RawOffset (top mip level first).</summary>
public sealed record TxmpRecord(
    TextureFlags Flags, int Width, int Height, TexturePixelFormat Format,
    int Animation, int EnvironmentMap, uint RawOffset);

public static class Txmp
{
    public static readonly Tag Id = Tag.Parse("TXMP");
    public const int FormatOffset = 0x90;

    public static TxmpRecord Read(InstanceRef instance)
    {
        var r = new InstanceReader(instance, Id);
        return new TxmpRecord(
            Flags: (TextureFlags)r.ReadUInt32(0x88),
            Width: r.ReadUInt16(0x8C),
            Height: r.ReadUInt16(0x8E),
            Format: (TexturePixelFormat)r.ReadUInt32(FormatOffset),
            Animation: r.ReadInt32(0x94),
            EnvironmentMap: r.ReadInt32(0x98),
            RawOffset: r.ReadUInt32(0x9C));
    }
}
```

`src/OniNextgen.Formats/Textures/TextureDecoder.cs`:
```csharp
using System.Buffers.Binary;

namespace OniNextgen.Formats.Textures;

/// <summary>Decodes the top mip level of an Oni texture to RGBA8 (row 0 = top). Channels expand by bit replication.</summary>
public static class TextureDecoder
{
    public static int DataSize(TexturePixelFormat format, int width, int height) => format switch
    {
        TexturePixelFormat.Bgra4444 or TexturePixelFormat.Bgr555 or TexturePixelFormat.Bgra5551 => width * height * 2,
        TexturePixelFormat.Bgrx8888 => width * height * 4,
        TexturePixelFormat.Dxt1 => Math.Max(1, (width + 3) / 4) * Math.Max(1, (height + 3) / 4) * 8,
        _ => throw new NotSupportedException($"unsupported pixel format {(uint)format}"),
    };

    public static byte[] Decode(TexturePixelFormat format, ReadOnlySpan<byte> source, int width, int height)
    {
        int needed = DataSize(format, width, height);
        if (source.Length < needed)
            throw new ArgumentException($"{format} {width}x{height} needs {needed} bytes, got {source.Length}", nameof(source));

        var rgba = new byte[width * height * 4];
        if (format == TexturePixelFormat.Dxt1)
            DecodeDxt1(source, width, height, rgba);
        else
            for (int i = 0; i < width * height; i++)
                DecodePixel(format, source, i, rgba.AsSpan(i * 4, 4));
        return rgba;
    }

    public static bool HasTransparency(ReadOnlySpan<byte> rgba)
    {
        for (int i = 3; i < rgba.Length; i += 4)
            if (rgba[i] != 255) return true;
        return false;
    }

    private static void DecodePixel(TexturePixelFormat format, ReadOnlySpan<byte> src, int i, Span<byte> px)
    {
        if (format == TexturePixelFormat.Bgrx8888)
        {
            px[0] = src[i * 4 + 2];
            px[1] = src[i * 4 + 1];
            px[2] = src[i * 4];
            px[3] = 255;
            return;
        }

        int v = BinaryPrimitives.ReadUInt16LittleEndian(src[(i * 2)..]);
        switch (format)
        {
            case TexturePixelFormat.Bgra4444:
                px[0] = Expand4(v >> 8); px[1] = Expand4(v >> 4); px[2] = Expand4(v); px[3] = Expand4(v >> 12);
                break;
            case TexturePixelFormat.Bgr555:
                px[0] = Expand5(v >> 10); px[1] = Expand5(v >> 5); px[2] = Expand5(v); px[3] = 255;
                break;
            case TexturePixelFormat.Bgra5551:
                px[0] = Expand5(v >> 10); px[1] = Expand5(v >> 5); px[2] = Expand5(v);
                px[3] = (v & 0x8000) != 0 ? (byte)255 : (byte)0;
                break;
        }
    }

    private static void DecodeDxt1(ReadOnlySpan<byte> src, int width, int height, byte[] rgba)
    {
        Span<byte> palette = stackalloc byte[16];
        int blocksX = Math.Max(1, (width + 3) / 4);
        int blocksY = Math.Max(1, (height + 3) / 4);
        for (int by = 0; by < blocksY; by++)
        for (int bx = 0; bx < blocksX; bx++)
        {
            var block = src.Slice((by * blocksX + bx) * 8, 8);
            int c0 = BinaryPrimitives.ReadUInt16LittleEndian(block);
            int c1 = BinaryPrimitives.ReadUInt16LittleEndian(block[2..]);
            uint bits = BinaryPrimitives.ReadUInt32LittleEndian(block[4..]);

            Rgb565(c0, palette[..4]);
            Rgb565(c1, palette.Slice(4, 4));
            for (int ch = 0; ch < 3; ch++)
            {
                int a = palette[ch], b = palette[4 + ch];
                if (c0 > c1)
                {
                    palette[8 + ch] = (byte)((2 * a + b) / 3);
                    palette[12 + ch] = (byte)((a + 2 * b) / 3);
                }
                else
                {
                    palette[8 + ch] = (byte)((a + b) / 2);
                    palette[12 + ch] = 0;
                }
            }
            palette[11] = 255;
            palette[15] = c0 > c1 ? (byte)255 : (byte)0;

            for (int p = 0; p < 16; p++)
            {
                int x = bx * 4 + p % 4, y = by * 4 + p / 4;
                if (x >= width || y >= height) continue;
                int entry = (int)(bits >> (2 * p)) & 3;
                palette.Slice(entry * 4, 4).CopyTo(rgba.AsSpan((y * width + x) * 4, 4));
            }
        }
    }

    private static void Rgb565(int c, Span<byte> px)
    {
        px[0] = Expand5(c >> 11);
        px[1] = Expand6(c >> 5);
        px[2] = Expand5(c);
        px[3] = 255;
    }

    private static byte Expand4(int v) { v &= 0xF; return (byte)(v << 4 | v); }
    private static byte Expand5(int v) { v &= 0x1F; return (byte)(v << 3 | v >> 2); }
    private static byte Expand6(int v) { v &= 0x3F; return (byte)(v << 2 | v >> 4); }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test`
Expected: PASS (all tests).

- [ ] **Step 5: Write the format notes**

`docs/formats/textures.md`:
```markdown
# Textures (TXMP)

Offsets count from the instance start including the 8-byte header. A TXMP instance is 192 bytes.

| Offset | Type | Meaning |
|---|---|---|
| 0x08 | 128 B | unused here (zero in the data we have) |
| 0x88 | uint32 | flags |
| 0x8C | uint16 | width |
| 0x8E | uint16 | height |
| 0x90 | uint32 | pixel format |
| 0x94 | link | TXAN animation (frames), 0 = none |
| 0x98 | link | environment map TXMP, 0 = none |
| 0x9C | uint32 | offset of the pixels in the `.raw` file |
| 0xA0 | uint32 | offset in `.sep` (0 in all PC data; Mac only) |

Pixels: the top mip level comes first, followed by smaller levels when `HasMipMaps` is set. We decode only the
top level and let the engine generate mipmaps.

## Pixel formats (counts across both data sets)
| Value | Name | Bytes/pixel | Decoding |
|---|---|---|---|
| 0 | BGRA4444 | 2 | b = bits 0–3, g = 4–7, r = 8–11, a = 12–15 |
| 1 | BGR555 | 2 | b = 0–4, g = 5–9, r = 10–14, opaque (bit 15 ignored) |
| 2 | BGRA5551 | 2 | like BGR555, bit 15 = alpha (0 or 255) |
| 8 | BGRX8888 | 4 | bytes B, G, R, X; X ignored, opaque |
| 9 | DXT1 | 0.5 | standard BC1, including 3-colour + transparent-black blocks |
Most common: BGR555 (~10,600), then BGRA4444 (~1,800). DXT1 and 32-bit are rare (sky boxes and a few others).

## Channel expansion
We use bit replication (`v5 << 3 | v5 >> 2`, `v4 << 4 | v4`), so full intensity is 255. OniSplit shifts only
(`v5 << 3`), giving 248 at most. The differential test therefore compares 16-bit formats at source
precision, 32-bit exactly, and DXT1 within ±8.

## Flags
`0x1` HasMipMaps · `0x4` DisableUWrap · `0x8` DisableVWrap · `0x400` AdditiveBlend. `0x1000` is set on almost
every texture (meaning unknown). Other bits seen: `0x10, 0x40, 0x100, 0x200, 0x4000, 0x8000, 0x10000, 0x20000`
(animation and effects, not needed in milestone 1).
```

- [ ] **Step 6: Commit**

```bash
git add -A
git commit -m "Decode TXMP textures (BGRA4444, BGR555, BGRA5551, BGRX8888, DXT1)" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---
### Task 6: Domain model: geometry builder, texture loader, level loader

**Files:**
- Create: `src/OniNextgen.Formats/Domain/OniSpace.cs`, `LevelGeometry.cs`, `LevelGeometryBuilder.cs`, `Texture.cs`, `Level.cs`, `LevelLoader.cs`
- Create: `tests/OniNextgen.Formats.Tests/Support/SyntheticLevel.cs`
- Create: `tests/OniNextgen.Formats.Tests/Domain/LevelGeometryBuilderTests.cs`, `LevelLoaderTests.cs`

**Interfaces:**
- Consumes: everything from Tasks 1–5.
- Produces (namespace `OniNextgen.Formats.Domain`):
  - `static class OniSpace { static readonly float Scale; static readonly bool MirrorZ; static readonly bool ReverseWinding; static readonly bool FlipV; Vector3 ToEngine(Vector3); Vector2 ToEngineUv(Vector2); }`
  - `sealed record EnvironmentData(Vector3[] Points, Vector2[] TexCoords, GunkQuad[] Quads, ushort[] QuadTextures)`
  - `readonly record struct MaterialKey(int TextureIndex, bool Transparent, bool TwoSided)`
  - `sealed record SurfaceGroup(MaterialKey Material, Vector3[] Positions, Vector2[] Uvs, byte[] Colors /* RGBA8 per vertex */, int[] Indices)`
  - `sealed record LevelGeometry(IReadOnlyList<SurfaceGroup> Groups, int SkippedInvisibleQuads)` with `int TriangleCount`
  - `static class LevelGeometryBuilder { LevelGeometry Build(EnvironmentData env, string context); }`
  - `sealed record Texture(string? Name, int Width, int Height, byte[] Rgba, TextureFlags Flags, bool HasAlpha)` and `static class TextureLoader { Texture Load(InstanceRef txmp); }`
  - `sealed class LoadOptions { bool Strict; Action<float>? Progress; }`, `sealed record LoadIssue(string Message)`
  - `sealed class Level { int Number; string Name; LevelGeometry Geometry; IReadOnlyList<Texture?> Textures; IReadOnlyList<string?> TextureNames; IReadOnlyList<LoadIssue> Issues; IReadOnlyList<string> UnresolvedPlaceholders; Texture? TextureFor(int index); }` (all `required init`)
  - `sealed record EnvironmentSource(string Name, InstanceRef Environment, AkevRecord Akev, EnvironmentData Data, InstanceRef TextureList, int[] TextureLinks)`
  - `static class LevelLoader { EnvironmentSource ReadEnvironment(LevelFiles files, ICollection<string>? unresolved = null); Level Load(GameData data, int number, LoadOptions? options = null); string ReadName(GameData data, int number); }`
  - Test support: `SyntheticLevel.Write(string folder, ushort[]? quadTextures = null, uint wallFormat = 1)` and `SyntheticLevel.TxmpPayload(int width, int height, uint format, uint rawOffset)`

- [ ] **Step 1: Write the synthetic level helper**

`tests/OniNextgen.Formats.Tests/Support/SyntheticLevel.cs`:
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// A complete tiny data folder.
/// level1: #0 ONLV "EnvTest" → #1 AKEV → #2 PNTA, #3 TXCA, #4 AGQG (a quad + a transparent triangle), #5 AGQR, #6 TXMA
///         → [#7 TXMPwall (2x2 BGR555 red, in level1_Final.raw), #8 placeholder TXMPshared, #9 placeholder TXMPmissing]
/// level0: #0 TXMPshared (1x1 BGRA4444 opaque blue, in level0_Final.raw)
/// </summary>
public static class SyntheticLevel
{
    public static void Write(string folder, ushort[]? quadTextures = null, uint wallFormat = 1)
    {
        quadTextures ??= new ushort[] { 0, 1 };

        var level = new DatFileBuilder();
        level.Add("ONLV", "ONLVEnvTest",
            new PayloadWriter().At(0x08).FixedString("EnvTest", 64).Int32(Link.Encode(1)).ToArray());
        level.Add("AKEV", "AKEVEnvTest", new PayloadWriter().At(0x08)
            .Int32(Link.Encode(2)).Int32(0).Int32(Link.Encode(3)).Int32(Link.Encode(4))
            .Int32(Link.Encode(5)).Int32(0).Int32(0).Int32(Link.Encode(6))
            .At(0x4C).Vector3(0, 0, 0).Vector3(10, 10, 0).At(0x80).ToArray());
        level.Add("PNTA", null, new PayloadWriter().At(0x3C).Int32(4)
            .Vector3(0, 0, 0).Vector3(10, 0, 0).Vector3(10, 10, 0).Vector3(0, 10, 0).ToArray());
        level.Add("TXCA", null, new PayloadWriter().At(0x1C).Int32(4)
            .Vector2(0, 0).Vector2(1, 0).Vector2(1, 1).Vector2(0, 1).ToArray());
        level.Add("AGQG", null, new PayloadWriter().At(0x1C).Int32(2)
            .Int32(0).Int32(1).Int32(2).Int32(3).Int32(0).Int32(1).Int32(2).Int32(3)
            .UInt32(0x00FF0000).UInt32(0x00FF0000).UInt32(0x00FF0000).UInt32(0x00FF0000)
            .UInt32((uint)GunkFlags.Vertical).Int32(-1)
            .Int32(0).Int32(1).Int32(2).Int32(2).Int32(0).Int32(1).Int32(2).Int32(2)
            .UInt32(0x0000FF00).UInt32(0x0000FF00).UInt32(0x0000FF00).UInt32(0x0000FF00)
            .UInt32((uint)(GunkFlags.Triangle | GunkFlags.Transparent)).Int32(-1)
            .ToArray());
        var agqr = new PayloadWriter().At(0x1C).Int32(quadTextures.Length);
        foreach (var t in quadTextures) agqr.UInt32(t);
        level.Add("AGQR", null, agqr.ToArray());
        level.Add("TXMA", null, new PayloadWriter().At(0x1C).Int32(3)
            .Int32(Link.Encode(7)).Int32(Link.Encode(8)).Int32(Link.Encode(9)).ToArray());
        level.Add("TXMP", "TXMPwall", TxmpPayload(2, 2, wallFormat, rawOffset: 0));
        level.AddPlaceholder("TXMP", "TXMPshared");
        level.AddPlaceholder("TXMP", "TXMPmissing");

        var globals = new DatFileBuilder();
        globals.Add("TXMP", "TXMPshared", TxmpPayload(1, 1, 0, rawOffset: 0));

        File.WriteAllBytes(Path.Combine(folder, "level1_Final.dat"), level.Build());
        File.WriteAllBytes(Path.Combine(folder, "level1_Final.raw"),
            Enumerable.Repeat(BitConverter.GetBytes((ushort)0x7C00), 4).SelectMany(b => b).ToArray());
        File.WriteAllBytes(Path.Combine(folder, "level0_Final.dat"), globals.Build());
        File.WriteAllBytes(Path.Combine(folder, "level0_Final.raw"), BitConverter.GetBytes((ushort)0xF00F));
    }

    public static byte[] TxmpPayload(int width, int height, uint format, uint rawOffset) =>
        new PayloadWriter().At(0x88).UInt32(0x1001).UInt16((ushort)width).UInt16((ushort)height).UInt32(format)
            .Int32(0).Int32(0).UInt32(rawOffset).UInt32(0).At(0xC0).ToArray();
}
```

- [ ] **Step 2: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Domain/LevelGeometryBuilderTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Domain;

public class LevelGeometryBuilderTests
{
    private static readonly Vector3[] Points = { new(0, 0, 0), new(10, 0, 0), new(10, 10, 0), new(0, 10, 0) };
    private static readonly Vector2[] Uvs = { new(0, 0), new(1, 0), new(1, 1), new(0, 1) };

    private static GunkQuad Quad(GunkFlags flags = GunkFlags.None, uint color = 0x0087897B) =>
        new(0, 1, 2, 3, 0, 1, 2, 3, color, color, color, color, flags, -1);

    private static GunkQuad Triangle() =>
        new(0, 1, 2, 2, 0, 1, 2, 2, 0, 0, 0, 0, GunkFlags.Triangle, -1);

    private static LevelGeometry Build(GunkQuad[] quads, ushort[] textures) =>
        LevelGeometryBuilder.Build(new EnvironmentData(Points, Uvs, quads, textures), "test");

    [Fact]
    public void Quad_becomes_two_triangles_with_converted_positions_uvs_and_colors()
    {
        var group = Assert.Single(Build(new[] { Quad() }, new ushort[] { 5 }).Groups);

        Assert.Equal(new MaterialKey(5, false, false), group.Material);
        Assert.Equal(Points.Select(OniSpace.ToEngine), group.Positions);
        Assert.Equal(Uvs.Select(OniSpace.ToEngineUv), group.Uvs);
        Assert.Equal(new byte[] { 135, 137, 123, 255 }, group.Colors[..4]);
        int[] expected = OniSpace.ReverseWinding ? new[] { 0, 2, 1, 0, 3, 2 } : new[] { 0, 1, 2, 0, 2, 3 };
        Assert.Equal(expected, group.Indices);
    }

    [Fact]
    public void Triangle_flag_emits_one_triangle_from_the_first_three_corners()
    {
        var group = Assert.Single(Build(new[] { Triangle() }, new ushort[] { 0 }).Groups);
        Assert.Equal(3, group.Positions.Length);
        Assert.Equal(3, group.Indices.Length);
    }

    [Fact]
    public void Quads_are_grouped_by_texture_and_material_flags()
    {
        var geometry = Build(
            new[] { Quad(), Quad(GunkFlags.Transparent), Quad(), Quad(GunkFlags.TwoSided), Quad() },
            new ushort[] { 5, 5, 7, 5, 5 });

        Assert.Equal(new[]
        {
            new MaterialKey(5, false, false), new MaterialKey(5, false, true),
            new MaterialKey(5, true, false), new MaterialKey(7, false, false),
        }, geometry.Groups.Select(g => g.Material));
        Assert.Equal(8, geometry.Groups[0].Positions.Length);
        Assert.Equal(10, geometry.TriangleCount);
    }

    [Fact]
    public void Invisible_quads_are_skipped_and_counted()
    {
        var geometry = Build(new[] { Quad(GunkFlags.Invisible), Quad() }, new ushort[] { 1, 1 });
        Assert.Equal(1, geometry.SkippedInvisibleQuads);
        Assert.Equal(2, geometry.TriangleCount);
    }

    [Fact]
    public void Out_of_range_point_index_throws_with_quad_context()
    {
        var bad = Quad() with { P2 = 99 };
        var ex = Assert.Throws<OniFormatException>(() => Build(new[] { Quad(), bad }, new ushort[] { 0, 0 }));
        Assert.Contains("quad 1 corner 2", ex.Message);
    }

    [Fact]
    public void Quad_texture_count_must_match_quad_count() =>
        Assert.Throws<OniFormatException>(() => Build(new[] { Quad() }, Array.Empty<ushort>()));
}
```

`tests/OniNextgen.Formats.Tests/Domain/LevelLoaderTests.cs`:
```csharp
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Domain;

public class LevelLoaderTests
{
    private static Level Load(TempDir dir, bool strict = false)
    {
        using var data = GameData.Open(dir.Path);
        return LevelLoader.Load(data, 1, new LoadOptions { Strict = strict });
    }

    [Fact]
    public void Loads_name_textures_and_geometry()
    {
        using var dir = new TempDir();
        SyntheticLevel.Write(dir.Path);

        var level = Load(dir, strict: true);

        Assert.Equal(1, level.Number);
        Assert.Equal("EnvTest", level.Name);
        Assert.Equal(new string?[] { "TXMPwall", "TXMPshared", "TXMPmissing" }, level.TextureNames);
        var wall = level.Textures[0]!;
        Assert.Equal("TXMPwall", wall.Name);
        Assert.Equal(2, wall.Width);
        Assert.Equal(2, wall.Height);
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, wall.Rgba[..4]);
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, level.Textures[1]!.Rgba);   // from level0
        Assert.Null(level.Textures[2]);
        Assert.Equal(new[] { "TXMPmissing" }, level.UnresolvedPlaceholders);
        Assert.Equal(2, level.Geometry.Groups.Count);
        Assert.Equal(3, level.Geometry.TriangleCount);
        Assert.Empty(level.Issues);
    }

    [Fact]
    public void Undecodable_texture_is_an_issue_in_lenient_mode()
    {
        using var dir = new TempDir();
        SyntheticLevel.Write(dir.Path, wallFormat: 3);

        var level = Load(dir);

        Assert.Null(level.Textures[0]);
        var issue = Assert.Single(level.Issues);
        Assert.Contains("#7 TXMP", issue.Message);
        Assert.Contains("pixel format 3", issue.Message);
    }

    [Fact]
    public void Undecodable_texture_fails_strict_loading()
    {
        using var dir = new TempDir();
        SyntheticLevel.Write(dir.Path, wallFormat: 3);
        Assert.Throws<OniFormatException>(() => Load(dir, strict: true));
    }

    [Fact]
    public void Missing_raw_file_is_an_issue_in_lenient_mode_and_an_error_in_strict_mode()
    {
        using var dir = new TempDir();
        SyntheticLevel.Write(dir.Path);
        File.Delete(Path.Combine(dir.Path, "level1_Final.raw"));

        var level = Load(dir);
        Assert.Null(level.Textures[0]);
        Assert.NotNull(level.Textures[1]);
        Assert.Contains(level.Issues, i => i.Message.Contains("level1_Final.raw"));

        Assert.Throws<OniFormatException>(() => Load(dir, strict: true));
    }

    [Fact]
    public void Quad_texture_index_beyond_texture_list_is_an_issue_and_renders_as_missing()
    {
        using var dir = new TempDir();
        SyntheticLevel.Write(dir.Path, quadTextures: new ushort[] { 0, 9 });

        var level = Load(dir);
        Assert.Contains(level.Issues, i => i.Message.Contains("quad texture index 9"));
        Assert.Null(level.TextureFor(9));
        Assert.Equal(2, level.Geometry.Groups.Count);

        Assert.Throws<OniFormatException>(() => Load(dir, strict: true));
    }

    [Fact]
    public void ReadName_returns_the_level_name()
    {
        using var dir = new TempDir();
        SyntheticLevel.Write(dir.Path);
        using var data = GameData.Open(dir.Path);
        Assert.Equal("EnvTest", LevelLoader.ReadName(data, 1));
    }

    [Fact]
    public void Progress_rises_monotonically_to_one()
    {
        using var dir = new TempDir();
        SyntheticLevel.Write(dir.Path);
        using var data = GameData.Open(dir.Path);
        var reports = new List<float>();

        LevelLoader.Load(data, 1, new LoadOptions { Progress = reports.Add });

        Assert.Equal(1f, reports[^1]);
        Assert.Equal(reports.OrderBy(x => x), reports);
    }
}
```

- [ ] **Step 3: Run the tests to verify they fail**

Run: `dotnet test --filter "LevelGeometryBuilderTests|LevelLoaderTests"`
Expected: build FAILS: namespace `OniNextgen.Formats.Domain` not found.

- [ ] **Step 4: Implement**

`src/OniNextgen.Formats/Domain/OniSpace.cs`:
```csharp
using System.Numerics;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// How Oni coordinates map to engine coordinates. The values are the starting assumptions; Task 11 checks
/// them visually in the viewer and pins the final values with a test.
/// </summary>
public static class OniSpace
{
    /// <summary>Engine metres per Oni unit.</summary>
    public static readonly float Scale = 0.1f;

    /// <summary>Negate Z (needed if Oni is left-handed; Godot is right-handed, Y-up).</summary>
    public static readonly bool MirrorZ = false;

    /// <summary>Godot treats clockwise triangles as front faces; Oni is assumed counter-clockwise.</summary>
    public static readonly bool ReverseWinding = true;

    /// <summary>Use (u, 1 - v) if textures turn out upside down.</summary>
    public static readonly bool FlipV = false;

    public static Vector3 ToEngine(Vector3 p) => new(p.X * Scale, p.Y * Scale, (MirrorZ ? -p.Z : p.Z) * Scale);

    public static Vector2 ToEngineUv(Vector2 uv) => FlipV ? new Vector2(uv.X, 1 - uv.Y) : uv;
}
```

`src/OniNextgen.Formats/Domain/LevelGeometry.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>Raw environment arrays as stored in the level.</summary>
public sealed record EnvironmentData(Vector3[] Points, Vector2[] TexCoords, GunkQuad[] Quads, ushort[] QuadTextures);

/// <summary>What makes two quads share a material: the TXMA slot and the quad's own render flags.</summary>
public readonly record struct MaterialKey(int TextureIndex, bool Transparent, bool TwoSided);

/// <summary>Triangles sharing one material. Positions are engine-space (see <see cref="OniSpace"/>); Colors is RGBA8 per vertex.</summary>
public sealed record SurfaceGroup(MaterialKey Material, Vector3[] Positions, Vector2[] Uvs, byte[] Colors, int[] Indices);

public sealed record LevelGeometry(IReadOnlyList<SurfaceGroup> Groups, int SkippedInvisibleQuads)
{
    public int TriangleCount => Groups.Sum(g => g.Indices.Length) / 3;
}

/// <summary>Everything read from a level's ONLV/AKEV chain, before textures are decoded.</summary>
public sealed record EnvironmentSource(
    string Name, InstanceRef Environment, AkevRecord Akev, EnvironmentData Data,
    InstanceRef TextureList, int[] TextureLinks);
```

`src/OniNextgen.Formats/Domain/LevelGeometryBuilder.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>Turns Oni quads into indexed triangle groups, one group per <see cref="MaterialKey"/>.</summary>
public static class LevelGeometryBuilder
{
    public static LevelGeometry Build(EnvironmentData env, string context)
    {
        if (env.QuadTextures.Length != env.Quads.Length)
            throw new OniFormatException(context,
                $"{env.Quads.Length} quads but {env.QuadTextures.Length} quad texture entries");

        var groups = new Dictionary<MaterialKey, GroupBuilder>();
        int skipped = 0;
        for (int q = 0; q < env.Quads.Length; q++)
        {
            var quad = env.Quads[q];
            if ((quad.Flags & GunkFlags.Invisible) != 0)
            {
                skipped++;
                continue;
            }

            var key = new MaterialKey(env.QuadTextures[q],
                (quad.Flags & GunkFlags.Transparent) != 0,
                (quad.Flags & GunkFlags.TwoSided) != 0);
            if (!groups.TryGetValue(key, out var group))
                groups[key] = group = new GroupBuilder();

            int corners = (quad.Flags & GunkFlags.Triangle) != 0 ? 3 : 4;
            int first = group.Positions.Count;
            for (int c = 0; c < corners; c++)
            {
                int p = quad.Point(c), t = quad.TexCoord(c);
                if ((uint)p >= (uint)env.Points.Length)
                    throw new OniFormatException(context,
                        $"quad {q} corner {c}: point index {p} out of range ({env.Points.Length} points)");
                if ((uint)t >= (uint)env.TexCoords.Length)
                    throw new OniFormatException(context,
                        $"quad {q} corner {c}: texture coordinate index {t} out of range ({env.TexCoords.Length})");

                group.Positions.Add(OniSpace.ToEngine(env.Points[p]));
                group.Uvs.Add(OniSpace.ToEngineUv(env.TexCoords[t]));
                uint color = quad.Color(c);
                group.Colors.Add((byte)(color >> 16));
                group.Colors.Add((byte)(color >> 8));
                group.Colors.Add((byte)color);
                group.Colors.Add(255);
            }

            AddTriangle(group, first, 0, 1, 2);
            if (corners == 4) AddTriangle(group, first, 0, 2, 3);
        }

        var result = groups
            .OrderBy(g => g.Key.TextureIndex).ThenBy(g => g.Key.Transparent).ThenBy(g => g.Key.TwoSided)
            .Select(g => new SurfaceGroup(g.Key, g.Value.Positions.ToArray(), g.Value.Uvs.ToArray(),
                g.Value.Colors.ToArray(), g.Value.Indices.ToArray()))
            .ToList();
        return new LevelGeometry(result, skipped);
    }

    private static void AddTriangle(GroupBuilder group, int first, int a, int b, int c)
    {
        if (OniSpace.ReverseWinding) (b, c) = (c, b);
        group.Indices.Add(first + a);
        group.Indices.Add(first + b);
        group.Indices.Add(first + c);
    }

    private sealed class GroupBuilder
    {
        public readonly List<Vector3> Positions = new();
        public readonly List<Vector2> Uvs = new();
        public readonly List<byte> Colors = new();
        public readonly List<int> Indices = new();
    }
}
```

`src/OniNextgen.Formats/Domain/Texture.cs`:
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Textures;

namespace OniNextgen.Formats.Domain;

/// <summary>A decoded texture: RGBA8, row 0 = top.</summary>
public sealed record Texture(string? Name, int Width, int Height, byte[] Rgba, TextureFlags Flags, bool HasAlpha);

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
                TextureDecoder.HasTransparency(rgba));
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

`src/OniNextgen.Formats/Domain/Level.cs`:
```csharp
namespace OniNextgen.Formats.Domain;

public sealed class LoadOptions
{
    /// <summary>Throw on any format problem instead of recording it as an issue. Unresolved placeholders never throw.</summary>
    public bool Strict { get; init; }

    /// <summary>Called with 0..1 from the loading thread.</summary>
    public Action<float>? Progress { get; init; }
}

public sealed record LoadIssue(string Message);

/// <summary>A level ready for rendering. Texture slots match the level's TXMA; null = missing or undecodable.</summary>
public sealed class Level
{
    public required int Number { get; init; }
    public required string Name { get; init; }
    public required LevelGeometry Geometry { get; init; }
    public required IReadOnlyList<Texture?> Textures { get; init; }
    public required IReadOnlyList<string?> TextureNames { get; init; }
    public required IReadOnlyList<LoadIssue> Issues { get; init; }
    public required IReadOnlyList<string> UnresolvedPlaceholders { get; init; }

    public Texture? TextureFor(int index) => (uint)index < (uint)Textures.Count ? Textures[index] : null;
}
```

`src/OniNextgen.Formats/Domain/LevelLoader.cs`:
```csharp
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

public static class LevelLoader
{
    public static EnvironmentSource ReadEnvironment(LevelFiles files, ICollection<string>? unresolved = null)
    {
        var onlvRef = FindSingle(files.Level, Onlv.Id);
        var onlv = Onlv.Read(onlvRef);
        var akevRef = Require(files.Resolve(onlvRef, onlv.Environment, unresolved), onlvRef, "environment (AKEV)");
        var akev = Akev.Read(akevRef);
        var data = new EnvironmentData(
            Pnta.Read(Require(files.Resolve(akevRef, akev.Points, unresolved), akevRef, "points (PNTA)")),
            Txca.Read(Require(files.Resolve(akevRef, akev.TexCoords, unresolved), akevRef, "texture coordinates (TXCA)")),
            Agqg.Read(Require(files.Resolve(akevRef, akev.Quads, unresolved), akevRef, "quads (AGQG)")),
            Agqr.Read(Require(files.Resolve(akevRef, akev.QuadTextures, unresolved), akevRef, "quad textures (AGQR)")));
        var txmaRef = Require(files.Resolve(akevRef, akev.Textures, unresolved), akevRef, "texture list (TXMA)");
        return new EnvironmentSource(onlv.Name, akevRef, akev, data, txmaRef, Txma.Read(txmaRef));
    }

    public static Level Load(GameData gameData, int number, LoadOptions? options = null)
    {
        options ??= new LoadOptions();
        var issues = new List<LoadIssue>();
        var unresolved = new List<string>();
        using var files = gameData.OpenLevel(number);

        var env = ReadEnvironment(files, unresolved);
        options.Progress?.Invoke(0.05f);

        int count = env.TextureLinks.Length;
        var textures = new Texture?[count];
        var names = new string?[count];
        for (int i = 0; i < count; i++)
        {
            names[i] = files.LinkedDescriptor(env.TextureList, env.TextureLinks[i])?.Name;
            if (files.Resolve(env.TextureList, env.TextureLinks[i], unresolved) is { } texture)
            {
                try
                {
                    textures[i] = TextureLoader.Load(texture);
                }
                catch (OniFormatException ex) when (!options.Strict)
                {
                    issues.Add(new LoadIssue(ex.Message));
                }
            }
            options.Progress?.Invoke(0.05f + 0.85f * (i + 1) / count);
        }

        foreach (int index in env.Data.QuadTextures.Where(t => t >= count).Select(t => (int)t).Distinct())
        {
            var error = new OniFormatException(files.Level.FileName, $"quad texture index {index} out of range ({count} textures)");
            if (options.Strict) throw error;
            issues.Add(new LoadIssue(error.Message));
        }

        var geometry = LevelGeometryBuilder.Build(env.Data, files.Level.FileName);
        options.Progress?.Invoke(1f);

        return new Level
        {
            Number = number,
            Name = env.Name,
            Geometry = geometry,
            Textures = textures,
            TextureNames = names,
            Issues = issues,
            UnresolvedPlaceholders = unresolved.Distinct().ToList(),
        };
    }

    public static string ReadName(GameData gameData, int number)
    {
        using var files = gameData.OpenLevel(number);
        return Onlv.Read(FindSingle(files.Level, Onlv.Id)).Name;
    }

    private static InstanceRef FindSingle(InstanceFile file, Tag tag)
    {
        var matches = file.Instances.Where(d => d.Tag == tag && !d.IsPlaceholder).ToList();
        if (matches.Count != 1)
            throw new OniFormatException(file.FileName, $"expected exactly one {tag}, found {matches.Count}");
        return new InstanceRef(file, matches[0].Index);
    }

    private static InstanceRef Require(InstanceRef? target, InstanceRef from, string what) =>
        target ?? throw new OniFormatException(from.File.FileName, $"{what} link is missing or unresolved",
            from.Index, from.Tag);
}
```

- [ ] **Step 5: Run the tests to verify they pass**

Run: `dotnet test`
Expected: PASS (all tests).

- [ ] **Step 6: Commit**

```bash
git add -A
git commit -m "Build levels: geometry groups, decoded textures, lenient and strict loading" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 7: Exporters and the `onitool` CLI

**Files:**
- Create: `src/OniNextgen.Formats/Export/FileNames.cs`, `PngWriter.cs`, `ObjWriter.cs`
- Create: `src/OniNextgen.Tools/Cli.cs`
- Modify: `src/OniNextgen.Tools/Program.cs` (replace the placeholder)
- Create: `tests/OniNextgen.Formats.Tests/Export/PngWriterTests.cs`, `ObjWriterTests.cs`, `tests/OniNextgen.Formats.Tests/Tools/CliTests.cs`

**Interfaces:**
- Consumes: `GameData`, `InstanceFile`, `InstanceRef`, template readers, `LevelLoader`, `Level`, `Texture` (Tasks 2–6); `SyntheticLevel`, `TempDir` (tests).
- Produces:
  - `static class FileNames { string Safe(string name); }`
  - `static class PngWriter { void Write(Stream output, int width, int height, ReadOnlySpan<byte> rgba); }`
  - `static class ObjWriter { void Write(Level level, string outDir); }` → `level{N}.obj`, `level{N}.mtl`, `textures/<name>.png`
  - `OniNextgen.Tools.Cli { const string Usage; int Run(string[] args, TextWriter output); }` and `UsageException`

- [ ] **Step 1: Write the failing tests**

`tests/OniNextgen.Formats.Tests/Export/PngWriterTests.cs`:
```csharp
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using OniNextgen.Formats.Export;

namespace OniNextgen.Formats.Tests.Export;

public class PngWriterTests
{
    [Fact]
    public void Writes_signature_header_pixels_and_end_chunk()
    {
        var rgba = new byte[] { 255, 0, 0, 255, 0, 255, 0, 128, 0, 0, 255, 255, 1, 2, 3, 4 };
        using var stream = new MemoryStream();

        PngWriter.Write(stream, 2, 2, rgba);
        var png = stream.ToArray();

        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, png[..8]);
        Assert.Equal("IHDR", Encoding.ASCII.GetString(png, 12, 4));
        Assert.Equal(2, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)));
        Assert.Equal(2, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)));
        Assert.Equal(8, png[24]);   // bit depth
        Assert.Equal(6, png[25]);   // RGBA
        Assert.Equal(new byte[] { 0, 0, 0, 0, 0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82 }, png[^12..]);

        int idatLength = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(33));
        Assert.Equal("IDAT", Encoding.ASCII.GetString(png, 37, 4));
        using var inflater = new ZLibStream(new MemoryStream(png, 41, idatLength), CompressionMode.Decompress);
        using var pixels = new MemoryStream();
        inflater.CopyTo(pixels);
        Assert.Equal(new byte[] { 0, 255, 0, 0, 255, 0, 255, 0, 128, 0, 0, 0, 255, 255, 1, 2, 3, 4 }, pixels.ToArray());
    }

    [Fact]
    public void Rejects_a_pixel_buffer_of_the_wrong_size() =>
        Assert.Throws<ArgumentException>(() => PngWriter.Write(new MemoryStream(), 2, 2, new byte[8]));
}
```

`tests/OniNextgen.Formats.Tests/Export/ObjWriterTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Export;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Formats.Textures;

namespace OniNextgen.Formats.Tests.Export;

public class ObjWriterTests
{
    [Fact]
    public void Writes_vertices_uvs_faces_materials_and_textures()
    {
        using var dir = new TempDir();
        var group = new SurfaceGroup(new MaterialKey(0, false, false),
            new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 1, 0) },
            new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1) },
            new byte[12], new[] { 0, 1, 2 });
        var level = new Level
        {
            Number = 7,
            Name = "EnvTest",
            Geometry = new LevelGeometry(new[] { group }, 0),
            Textures = new Texture?[] { new("TXMP/wall", 1, 1, new byte[] { 1, 2, 3, 255 }, TextureFlags.None, false) },
            TextureNames = new string?[] { "TXMP/wall" },
            Issues = Array.Empty<LoadIssue>(),
            UnresolvedPlaceholders = Array.Empty<string>(),
        };

        ObjWriter.Write(level, dir.Path);

        var obj = File.ReadAllLines(Path.Combine(dir.Path, "level7.obj"));
        Assert.Contains("mtllib level7.mtl", obj);
        Assert.Contains("usemtl tex0", obj);
        Assert.Contains("v 1 0 0", obj);
        Assert.Contains("vt 0 1", obj);          // OBJ's v axis points up: v' = 1 - v
        Assert.Contains("f 1/1 2/2 3/3", obj);
        var mtl = File.ReadAllLines(Path.Combine(dir.Path, "level7.mtl"));
        Assert.Contains("newmtl tex0", mtl);
        Assert.Contains("map_Kd textures/TXMP_wall.png", mtl);
        Assert.True(File.Exists(Path.Combine(dir.Path, "textures", "TXMP_wall.png")));
    }
}
```

`tests/OniNextgen.Formats.Tests/Tools/CliTests.cs`:
```csharp
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Tools;

namespace OniNextgen.Formats.Tests.Tools;

public class CliTests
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
        SyntheticLevel.Write(dir.Path);
        return dir;
    }

    [Fact]
    public void List_prints_counts_per_tag_with_placeholders()
    {
        using var dir = Synthetic();
        var text = Run(dir, "list", "1");
        Assert.Matches(@"TXMP +1 \(\+2 placeholders\)", text);
        Assert.Contains("10 instances in level1_Final.dat", text);
    }

    [Fact]
    public void List_with_tag_prints_instances()
    {
        using var dir = Synthetic();
        var text = Run(dir, "list", "1", "--tag", "TXMP");
        Assert.Contains("TXMPwall", text);
        Assert.Contains("placeholder", text);
        Assert.DoesNotContain("AKEV", text);
    }

    [Fact]
    public void Info_prints_parsed_fields()
    {
        using var dir = Synthetic();
        Assert.Contains("Width = 2", Run(dir, "info", "1", "TXMPwall"));
        Assert.Contains("placeholder", Run(dir, "info", "1", "TXMPmissing"));
        Assert.Contains("EnvTest", Run(dir, "info", "1", "#0"));
    }

    [Fact]
    public void Dump_prints_hex_rows_at_instance_offsets()
    {
        using var dir = Synthetic();
        Assert.Contains("0080: 00000000 00000000 01100000 02000200", Run(dir, "dump", "1", "TXMPwall"));
    }

    [Fact]
    public void Export_textures_writes_one_png_per_decoded_texture()
    {
        using var dir = Synthetic();
        var outDir = Path.Combine(dir.Path, "out");
        Assert.Contains("wrote 2 of 3 textures", Run(dir, "export-textures", "1", outDir));
        Assert.Equal(2, Directory.GetFiles(outDir, "*.png").Length);
    }

    [Fact]
    public void Unknown_command_and_unknown_level_are_usage_errors()
    {
        using var dir = Synthetic();
        Assert.Throws<UsageException>(() => Run(dir, "frobnicate", "1"));
        var ex = Assert.Throws<UsageException>(() => Run(dir, "list", "42"));
        Assert.Contains("available", ex.Message);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter "PngWriterTests|ObjWriterTests|CliTests"`
Expected: build FAILS: `OniNextgen.Formats.Export` and `OniNextgen.Tools.Cli` not found.

- [ ] **Step 3: Implement the exporters**

`src/OniNextgen.Formats/Export/FileNames.cs`:
```csharp
namespace OniNextgen.Formats.Export;

public static class FileNames
{
    private static readonly HashSet<char> Invalid =
        Path.GetInvalidFileNameChars().Concat(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' }).ToHashSet();

    /// <summary>Replaces characters that are invalid in file names on any supported OS with '_'.</summary>
    public static string Safe(string name) => new(name.Select(c => Invalid.Contains(c) ? '_' : c).ToArray());
}
```

`src/OniNextgen.Formats/Export/PngWriter.cs`:
```csharp
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace OniNextgen.Formats.Export;

/// <summary>Minimal dependency-free PNG encoder (8-bit RGBA, no filtering).</summary>
public static class PngWriter
{
    private static readonly uint[] CrcTable = BuildCrcTable();

    public static void Write(Stream output, int width, int height, ReadOnlySpan<byte> rgba)
    {
        if (rgba.Length != width * height * 4)
            throw new ArgumentException($"expected {width * height * 4} bytes for {width}x{height}, got {rgba.Length}", nameof(rgba));

        output.Write([137, 80, 78, 71, 13, 10, 26, 10]);

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;  // bit depth
        header[9] = 6;  // colour type RGBA
        WriteChunk(output, "IHDR", header);

        using var compressed = new MemoryStream();
        using (var deflater = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            for (int y = 0; y < height; y++)
            {
                deflater.WriteByte(0); // filter: none
                deflater.Write(rgba.Slice(y * width * 4, width * 4));
            }
        }
        WriteChunk(output, "IDAT", compressed.ToArray());
        WriteChunk(output, "IEND", Array.Empty<byte>());
    }

    private static void WriteChunk(Stream output, string type, byte[] data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        output.Write(number);
        var typeBytes = Encoding.ASCII.GetBytes(type);
        output.Write(typeBytes);
        output.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(number, Crc(typeBytes, data));
        output.Write(number);
    }

    private static uint Crc(byte[] type, byte[] data)
    {
        uint c = 0xFFFFFFFFu;
        foreach (byte b in type) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        foreach (byte b in data) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[n] = c;
        }
        return table;
    }
}
```

`src/OniNextgen.Formats/Export/ObjWriter.cs`:
```csharp
using OniNextgen.Formats.Domain;

namespace OniNextgen.Formats.Export;

/// <summary>Writes a level as Wavefront OBJ + MTL with PNG textures, for inspection in Blender and similar tools.</summary>
public static class ObjWriter
{
    public static void Write(Level level, string outDir)
    {
        Directory.CreateDirectory(Path.Combine(outDir, "textures"));
        string baseName = $"level{level.Number}";
        using var obj = new StreamWriter(Path.Combine(outDir, baseName + ".obj"));
        using var mtl = new StreamWriter(Path.Combine(outDir, baseName + ".mtl"));
        obj.WriteLine($"# {level.Name}");
        obj.WriteLine($"mtllib {baseName}.mtl");

        var written = new HashSet<int>();
        int vertexBase = 1;
        foreach (var group in level.Geometry.Groups)
        {
            string material = $"tex{group.Material.TextureIndex}";
            if (written.Add(group.Material.TextureIndex))
            {
                mtl.WriteLine($"newmtl {material}");
                if (level.TextureFor(group.Material.TextureIndex) is { } texture)
                {
                    string file = $"textures/{FileNames.Safe(texture.Name ?? material)}.png";
                    using (var png = File.Create(Path.Combine(outDir, file)))
                        PngWriter.Write(png, texture.Width, texture.Height, texture.Rgba);
                    mtl.WriteLine($"map_Kd {file}");
                }
            }

            obj.WriteLine($"usemtl {material}");
            foreach (var p in group.Positions) obj.WriteLine(FormattableString.Invariant($"v {p.X} {p.Y} {p.Z}"));
            foreach (var t in group.Uvs) obj.WriteLine(FormattableString.Invariant($"vt {t.X} {1 - t.Y}"));
            for (int i = 0; i < group.Indices.Length; i += 3)
            {
                int a = group.Indices[i] + vertexBase, b = group.Indices[i + 1] + vertexBase, c = group.Indices[i + 2] + vertexBase;
                obj.WriteLine($"f {a}/{a} {b}/{b} {c}/{c}");
            }
            vertexBase += group.Positions.Length;
        }
    }
}
```

- [ ] **Step 4: Implement the CLI**

`src/OniNextgen.Tools/Cli.cs`:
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
        usage: onitool [--data <folder>] <command> <level> [args]
          list <level> [--tag TAG]          instance counts per tag, or the instances of one tag
          info <level> <index|name>         parsed fields of one instance (#index or full name)
          dump <level> <index|name>         hex dump of one instance (offsets include the 8-byte header)
          export-textures <level> <outDir>  the level's environment textures as PNG
          export-obj <level> <outDir>       the level's geometry as OBJ + MTL + PNG
        <level> is a level number; 0 means level0_Final (shared data; list/info/dump only).
        --data defaults to the ONI_DATA environment variable.
        """;

    public static int Run(string[] args, TextWriter output)
    {
        var rest = args.ToList();
        string? folder = TakeOption(rest, "--data") ?? Environment.GetEnvironmentVariable("ONI_DATA");
        string? tag = TakeOption(rest, "--tag");
        if (rest.Count < 2) throw new UsageException("missing command or level");
        if (string.IsNullOrWhiteSpace(folder)) throw new UsageException("no data folder: pass --data or set ONI_DATA");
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
            case "TXMA": Preview(Txma.Read(instance).Select(l => $"link 0x{l:X8} -> #{(uint)l >> 8}").ToArray(), output); break;
            case "AGQR": Preview(Agqr.Read(instance), output); break;
            case "AGQG": Preview(Agqg.Read(instance), output); break;
            default: output.WriteLine($"(no parser for {d.Tag} yet; use dump)"); break;
        }
    }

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

`src/OniNextgen.Tools/Program.cs` (replace entirely):
```csharp
using OniNextgen.Formats;
using OniNextgen.Tools;

try
{
    return Cli.Run(args, Console.Out);
}
catch (UsageException ex)
{
    Console.Error.WriteLine(ex.Message);
    Console.Error.WriteLine(Cli.Usage);
    return 1;
}
catch (OniFormatException ex)
{
    Console.Error.WriteLine($"format error: {ex.Message}");
    return 2;
}
catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
{
    Console.Error.WriteLine(ex.Message);
    return 3;
}
```

- [ ] **Step 5: Run the tests to verify they pass**

Run: `dotnet test`
Expected: PASS (all tests).

- [ ] **Step 6: Try the tool on the real data**

```bash
export ONI_DATA="$HOME/dev/oni-legal-data/Oni/AE/GameDataFolder"
dotnet run --project src/OniNextgen.Tools -- list 1 --tag AKEV
dotnet run --project src/OniNextgen.Tools -- info 1 AKEVEnvWarehouse
dotnet run --project src/OniNextgen.Tools -- dump 1 AKEVEnvWarehouse
dotnet run --project src/OniNextgen.Tools -- export-obj 1 "$HOME/dev/oni-legal-data/out/level1"
```
Expected:
- `#271   AKEV       128             AKEVEnvWarehouse`.
- `AkevRecord { ..., BoundsMin = <-2148, -400, -1638>, BoundsMax = <1053, 540, 1563> }`.
- The dump's first row starts `0000: 010f0100 01000002 01e30500`.
- The export reports roughly 50,000 triangles plus a list of unresolved placeholders, with no `issue:` lines.

Open the OBJ in any viewer (Blender, or macOS Preview/Quick Look) and confirm the warehouse is recognizable. **The output folder is outside the repo; never commit it.**

- [ ] **Step 7: Commit**

```bash
git add -A
git commit -m "Add PNG/OBJ exporters and the onitool CLI" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 8: Real-data tests: smoke test, snapshot, and OniSplit comparison

**Files:**
- Create: `scripts/make-reference.sh`
- Create: `tests/OniNextgen.Formats.Tests/Support/RealData.cs`, `TgaReader.cs`, `OniSplitEnvironmentXml.cs`
- Create: `tests/OniNextgen.Formats.Tests/RealDataTests/SmokeTests.cs`, `SnapshotTests.cs`, `OniSplitTextureTests.cs`, `OniSplitGeometryTests.cs`
- Create (generated, then reviewed): `tests/OniNextgen.Formats.Tests/Snapshots/real-data.txt`

**Interfaces:**
- Consumes: `GameData`, `InstanceFile`, `InstanceRef`, all template readers, `TextureLoader`, `LevelLoader` (incl. `ReadEnvironment`), `TexturePixelFormat`, `GunkFlags`.
- Produces: `RealData` (`AeVar`, `VanillaVar`, `ReferenceVar` constants; `Reference`; `DataSets()` yielding `(string Set, string Folder)` with sets `"ae"` and `"vanilla"`), `[RealDataFact(params string[] requiredVariables)]`, `TgaReader.Read(string path) → (int Width, int Height, byte[] Rgba)`, `OniSplitEnvironmentXml.Read(string path)`.

- [ ] **Step 1: Write the reference export script**

`scripts/make-reference.sh`:
```bash
#!/usr/bin/env bash
# Exports OniSplit reference data used by the real-data tests:
#   $ONI_REFERENCE/<ae|vanilla>/<levelN_Final>/tga/*.tga   every named texture of every file
#   $ONI_REFERENCE/<ae|vanilla>/level1_Final/xml/*.xml      all instances of level 1 (AKEV geometry etc.)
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

export_set ae "$ONI_DATA_AE"
export_set vanilla "$ONI_DATA_VANILLA"
echo "done: $ONI_REFERENCE"
```
Run:
```bash
chmod +x scripts/make-reference.sh
export ONI_DATA_AE="$HOME/dev/oni-legal-data/Oni/AE/GameDataFolder"
export ONI_DATA_VANILLA="$HOME/dev/oni-legal-data/Oni/GameDataFolder"
export ONI_REFERENCE="$HOME/dev/oni-legal-data/reference"
export ONISPLIT="$HOME/dev/oni-legal-data/Oni/AE/Tools/OniSplit.exe"
scripts/make-reference.sh
```
Expected: one line per file and set, then `done:`. `ls $ONI_REFERENCE/vanilla/level1_Final/tga | wc -l` prints about 416, and `ls $ONI_REFERENCE/ae/level1_Final/xml/AKEV*` shows `AKEVEnvWarehouse.xml`.

- [ ] **Step 2: Write the test support**

`tests/OniNextgen.Formats.Tests/Support/RealData.cs`:
```csharp
namespace OniNextgen.Formats.Tests.Support;

/// <summary>Locations of the user's own Oni data, from environment variables. Never part of the repo.</summary>
public static class RealData
{
    public const string AeVar = "ONI_DATA_AE";
    public const string VanillaVar = "ONI_DATA_VANILLA";
    public const string ReferenceVar = "ONI_REFERENCE";

    public static string? Reference => Get(ReferenceVar);

    public static IEnumerable<(string Set, string Folder)> DataSets()
    {
        if (Get(AeVar) is { } ae) yield return ("ae", ae);
        if (Get(VanillaVar) is { } vanilla) yield return ("vanilla", vanilla);
    }

    private static string? Get(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}

/// <summary>A fact that is skipped unless all the given environment variables are set.</summary>
public sealed class RealDataFactAttribute : FactAttribute
{
    public RealDataFactAttribute(params string[] requiredVariables)
    {
        var missing = requiredVariables
            .Where(v => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(v))).ToArray();
        if (missing.Length > 0) Skip = $"set {string.Join(", ", missing)} to run real-data tests";
    }
}
```

`tests/OniNextgen.Formats.Tests/Support/TgaReader.cs`:
```csharp
namespace OniNextgen.Formats.Tests.Support;

/// <summary>Reads the 24/32-bit, raw or RLE TGA files OniSplit writes. Returns RGBA8 with row 0 = top.</summary>
public static class TgaReader
{
    public static (int Width, int Height, byte[] Rgba) Read(string path)
    {
        var t = File.ReadAllBytes(path);
        int idLength = t[0], colorMapType = t[1], imageType = t[2];
        if (colorMapType != 0 || (imageType != 2 && imageType != 10))
            throw new NotSupportedException($"{path}: TGA image type {imageType}");
        int width = BitConverter.ToUInt16(t, 12), height = BitConverter.ToUInt16(t, 14);
        int bpp = t[16], descriptor = t[17];
        if (bpp is not (24 or 32)) throw new NotSupportedException($"{path}: {bpp} bits per pixel");
        int bytesPerPixel = bpp / 8;

        var pixels = new byte[width * height * bytesPerPixel];
        int src = 18 + idLength;
        if (imageType == 2)
        {
            Array.Copy(t, src, pixels, 0, pixels.Length);
        }
        else
        {
            int dst = 0;
            while (dst < pixels.Length)
            {
                int packet = t[src++];
                int count = (packet & 0x7F) + 1;
                if ((packet & 0x80) != 0)
                {
                    for (int i = 0; i < count; i++, dst += bytesPerPixel) Array.Copy(t, src, pixels, dst, bytesPerPixel);
                    src += bytesPerPixel;
                }
                else
                {
                    Array.Copy(t, src, pixels, dst, count * bytesPerPixel);
                    src += count * bytesPerPixel;
                    dst += count * bytesPerPixel;
                }
            }
        }

        var rgba = new byte[width * height * 4];
        bool topDown = (descriptor & 0x20) != 0;
        for (int y = 0; y < height; y++)
        {
            int row = topDown ? y : height - 1 - y;
            for (int x = 0; x < width; x++)
            {
                int s = (row * width + x) * bytesPerPixel, d = (y * width + x) * 4;
                rgba[d] = pixels[s + 2];
                rgba[d + 1] = pixels[s + 1];
                rgba[d + 2] = pixels[s];
                rgba[d + 3] = bytesPerPixel == 4 ? pixels[s + 3] : (byte)255;
            }
        }
        return (width, height, rgba);
    }
}
```

`tests/OniNextgen.Formats.Tests/Support/OniSplitEnvironmentXml.cs`:
```csharp
using System.Globalization;
using System.Numerics;
using System.Xml;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Streams the parts of OniSplit's AKEV*.xml export that milestone 1 parses (the file is ~60 MB).</summary>
public sealed class OniSplitEnvironmentXml
{
    public List<Vector3> Points { get; } = new();
    public List<Vector2> TexCoords { get; } = new();
    public List<Quad> Quads { get; } = new();
    public List<int> QuadTextures { get; } = new();
    public List<string> TextureNames { get; } = new();

    public sealed class Quad
    {
        public List<int> Points { get; } = new();
        public List<int> TexCoords { get; } = new();
        public List<string> Colors { get; } = new();
        public string[] Flags { get; set; } = Array.Empty<string>();
    }

    public static OniSplitEnvironmentXml Read(string path)
    {
        var result = new OniSplitEnvironmentXml();
        using var reader = XmlReader.Create(path, new XmlReaderSettings { IgnoreWhitespace = true });
        string section = "", list = "";
        Quad? quad = null;
        while (!reader.EOF)
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                reader.Read();
                continue;
            }

            string name = reader.Name;
            if (reader.Depth == 1)
            {
                section = name;
                reader.Read();
                continue;
            }

            switch (section, name)
            {
                case ("PNTA", "Vector3"):
                    var p = Floats(reader.ReadElementContentAsString());
                    result.Points.Add(new Vector3(p[0], p[1], p[2]));
                    continue;
                case ("TXCA", "Vector2"):
                    var t = Floats(reader.ReadElementContentAsString());
                    result.TexCoords.Add(new Vector2(t[0], t[1]));
                    continue;
                case ("AGQG", "AGQGQuad"):
                    quad = new Quad();
                    result.Quads.Add(quad);
                    break;
                case ("AGQG", "Points" or "TextureCoordinates"):
                    list = name;
                    break;
                case ("AGQG", "Int32"):
                    (list == "Points" ? quad!.Points : quad!.TexCoords)
                        .Add(int.Parse(reader.ReadElementContentAsString(), CultureInfo.InvariantCulture));
                    continue;
                case ("AGQG", "Color"):
                    quad!.Colors.Add(reader.ReadElementContentAsString().Trim());
                    continue;
                case ("AGQG", "Flags"):
                    quad!.Flags = reader.ReadElementContentAsString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    continue;
                case ("AGQR", "Texture"):
                    result.QuadTextures.Add(int.Parse(reader.ReadElementContentAsString(), CultureInfo.InvariantCulture));
                    continue;
                case ("TXMA", "Link"):
                    result.TextureNames.Add(reader.ReadElementContentAsString().Trim());
                    continue;
            }
            reader.Read();
        }
        return result;
    }

    private static float[] Floats(string text) =>
        text.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture)).ToArray();
}
```

- [ ] **Step 3: Write the real-data tests**

`tests/OniNextgen.Formats.Tests/RealDataTests/SmokeTests.cs`:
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
}
```

`tests/OniNextgen.Formats.Tests/RealDataTests/SnapshotTests.cs`:
```csharp
using System.Runtime.CompilerServices;
using System.Text;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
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
        if (expected == actual) return;

        string actualPath = Path.ChangeExtension(path, ".actual.txt");
        File.WriteAllText(actualPath, actual);
        Assert.Fail(expected is null
            ? $"No snapshot yet. Review {actualPath} and rename it to {Path.GetFileName(path)}."
            : $"Snapshot differs. Diff {path} against {actualPath}; if the change is intended, replace the snapshot.");
    }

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
        }
        return text.ToString();
    }

    private static string SnapshotPath([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "Snapshots", "real-data.txt"));
}
```

`tests/OniNextgen.Formats.Tests/RealDataTests/OniSplitTextureTests.cs`:
```csharp
using System.Text;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Formats.Textures;

namespace OniNextgen.Formats.Tests.RealDataTests;

public class OniSplitTextureTests
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Decoded_textures_match_OniSplit_exports()
    {
        var failures = new List<string>();
        int compared = 0;
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int n in new[] { 0 }.Concat(data.LevelNumbers))
            {
                var path = data.FilePath(n);
                using var file = InstanceFile.Open(path);
                var tgaDir = Path.Combine(RealData.Reference!, set, Path.GetFileNameWithoutExtension(path), "tga");
                foreach (var d in file.Instances.Where(d => d.Tag == Txmp.Id && !d.IsPlaceholder && d.Name is not null))
                {
                    var tga = Path.Combine(tgaDir, OniSplitFileName(d.Name!) + ".tga");
                    if (!File.Exists(tga))
                    {
                        failures.Add($"{set} {file.FileName} {d.Name}: no reference file {tga}");
                        continue;
                    }

                    var instance = new InstanceRef(file, d.Index);
                    var ours = TextureLoader.Load(instance);
                    var format = Txmp.Read(instance).Format;
                    var (width, height, theirs) = TgaReader.Read(tga);
                    if (width != ours.Width || height != ours.Height)
                    {
                        failures.Add($"{set} {file.FileName} {d.Name}: {ours.Width}x{ours.Height} vs OniSplit {width}x{height}");
                        continue;
                    }

                    int at = FirstMismatch(format, ours.Rgba, theirs);
                    if (at >= 0)
                        failures.Add($"{set} {file.FileName} {d.Name} ({format}) pixel {at / 4 % width},{at / 4 / width}: " +
                                     $"ours {Pixel(ours.Rgba, at)} OniSplit {Pixel(theirs, at)}");
                    compared++;
                }
            }
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(50))}");
        Assert.True(compared > 2_000, $"only {compared} textures compared");
    }

    /// <summary>OniSplit percent-encodes characters that cannot appear in file names ('/' becomes %2F).</summary>
    private static string OniSplitFileName(string name)
    {
        var text = new StringBuilder();
        foreach (char c in name)
            text.Append(c is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|' or '%' ? $"%{(int)c:X2}" : c.ToString());
        return text.ToString();
    }

    /// <summary>Compares at source precision (see docs/formats/textures.md). Returns the byte index of the first bad pixel or -1.</summary>
    private static int FirstMismatch(TexturePixelFormat format, byte[] ours, byte[] theirs)
    {
        for (int i = 0; i < ours.Length; i += 4)
        for (int c = 0; c < 4; c++)
        {
            int o = ours[i + c], t = theirs[i + c];
            bool same = format switch
            {
                TexturePixelFormat.Bgr555 or TexturePixelFormat.Bgra5551 => c == 3 ? o == t : o >> 3 == t >> 3,
                TexturePixelFormat.Bgra4444 => o >> 4 == t >> 4,
                TexturePixelFormat.Dxt1 => c == 3 ? o == t : Math.Abs(o - t) <= 8,
                _ => o == t,
            };
            if (!same) return i;
        }
        return -1;
    }

    private static string Pixel(byte[] rgba, int at) => $"({rgba[at]},{rgba[at + 1]},{rgba[at + 2]},{rgba[at + 3]})";
}
```

`tests/OniNextgen.Formats.Tests/RealDataTests/OniSplitGeometryTests.cs`:
```csharp
using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

public class OniSplitGeometryTests
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar, RealData.ReferenceVar)]
    public void Level1_environment_matches_OniSplit_xml()
    {
        var failures = new List<string>();
        foreach (var (set, folder) in RealData.DataSets())
        {
            var xmlDir = Path.Combine(RealData.Reference!, set, "level1_Final", "xml");
            var expected = OniSplitEnvironmentXml.Read(Directory.GetFiles(xmlDir, "AKEV*.xml").Single());
            using var data = GameData.Open(folder);
            using var files = data.OpenLevel(1);
            var env = LevelLoader.ReadEnvironment(files);
            var d = env.Data;

            Check(failures, set, "point count", expected.Points.Count, d.Points.Length);
            for (int i = 0; i < Math.Min(expected.Points.Count, d.Points.Length); i++)
                if (!Close(expected.Points[i], d.Points[i])) failures.Add($"{set} point {i}: {d.Points[i]} vs {expected.Points[i]}");

            Check(failures, set, "texcoord count", expected.TexCoords.Count, d.TexCoords.Length);
            for (int i = 0; i < Math.Min(expected.TexCoords.Count, d.TexCoords.Length); i++)
                if (!Close(expected.TexCoords[i], d.TexCoords[i])) failures.Add($"{set} texcoord {i}: {d.TexCoords[i]} vs {expected.TexCoords[i]}");

            Check(failures, set, "quad count", expected.Quads.Count, d.Quads.Length);
            for (int q = 0; q < Math.Min(expected.Quads.Count, d.Quads.Length); q++)
            {
                var e = expected.Quads[q];
                var a = d.Quads[q];
                string ours = $"{Join(a.P0, a.P1, a.P2, a.P3)} / {Join(a.T0, a.T1, a.T2, a.T3)} / " +
                              $"{string.Join(",", Enumerable.Range(0, 4).Select(c => ColorText(a.Color(c))))} / {FlagText(a.Flags)}";
                string theirs = $"{string.Join(",", e.Points)} / {string.Join(",", e.TexCoords)} / " +
                                $"{string.Join(",", e.Colors)} / {string.Join(" ", e.Flags.OrderBy(x => x, StringComparer.Ordinal))}";
                if (ours != theirs) failures.Add($"{set} quad {q}: ours [{ours}] OniSplit [{theirs}]");
            }

            if (!expected.QuadTextures.SequenceEqual(d.QuadTextures.Select(t => (int)t)))
                failures.Add($"{set}: quad texture indices differ");
            var names = env.TextureLinks.Select(l => files.LinkedDescriptor(env.TextureList, l)?.Name ?? "").ToList();
            if (!expected.TextureNames.SequenceEqual(names))
                failures.Add($"{set}: texture names differ: ours [{string.Join(",", names.Take(5))}...] OniSplit [{string.Join(",", expected.TextureNames.Take(5))}...]");
        }
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(30))}");
    }

    private static void Check(List<string> failures, string set, string what, int expected, int actual)
    {
        if (expected != actual) failures.Add($"{set} {what}: ours {actual}, OniSplit {expected}");
    }

    private static bool Close(Vector3 a, Vector3 b) => Close(a.X, b.X) && Close(a.Y, b.Y) && Close(a.Z, b.Z);
    private static bool Close(Vector2 a, Vector2 b) => Close(a.X, b.X) && Close(a.Y, b.Y);
    private static bool Close(float a, float b) => Math.Abs(a - b) <= 1e-5f * Math.Max(1f, Math.Abs(a));
    private static string Join(params int[] values) => string.Join(",", values);
    private static string ColorText(uint c) => $"{(c >> 16) & 255} {(c >> 8) & 255} {c & 255} {c >> 24}";

    private static string FlagText(GunkFlags flags) =>
        flags == GunkFlags.None
            ? ""
            : string.Join(" ", flags.ToString().Split(", ").OrderBy(x => x, StringComparer.Ordinal));
}
```

- [ ] **Step 4: Verify the real-data tests skip without data**

Run: `env -u ONI_DATA_AE -u ONI_DATA_VANILLA -u ONI_REFERENCE dotnet test`
Expected: PASS. The five real-data tests are reported as **skipped** with "set ONI_DATA_AE, ... to run real-data tests".

- [ ] **Step 5: Run the real-data tests against your data**

Run (with the four variables from Step 1 exported): `dotnet test --filter "FullyQualifiedName~RealData"`
Expected: `SmokeTests` and both `OniSplit*Tests` PASS. `SnapshotTests` FAILS with "No snapshot yet" (this is expected, see Step 6).

**If any other test fails, follow this procedure for each distinct failure:**
1. Look at the instance named in the message with `onitool info` / `onitool dump` (Task 7).
2. Compare it with OniSplit's XML (`mono "$ONISPLIT" -extract:xml <dir> <file.dat>`) or a TGA in `$ONI_REFERENCE`.
3. Reproduce it in a **synthetic** unit test first (DatFileBuilder/PayloadWriter), watch that test fail, then fix the parser.
4. Record what you learned in `docs/formats/*.md`.

Do **not** loosen a comparison rule to make a test pass unless `docs/formats/textures.md` explains why the difference is expected.

- [ ] **Step 6: Review and commit the snapshot**

```bash
cat tests/OniNextgen.Formats.Tests/Snapshots/real-data.actual.txt | head -40
mv tests/OniNextgen.Formats.Tests/Snapshots/real-data.actual.txt tests/OniNextgen.Formats.Tests/Snapshots/real-data.txt
dotnet test --filter "FullyQualifiedName~RealData"
```
Check: the file contains **only tags, file names and numbers**. Examples: `ae level1_Final.dat AKEV 1 placeholders=0`, `vanilla level1_Final.dat TXMP 569 placeholders=4`, and `ae level1 groups=... missingTextures=...`. All real-data tests PASS.

- [ ] **Step 7: Commit**

```bash
git add -A
git commit -m "Add real-data smoke, snapshot and OniSplit comparison tests" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---
### Task 9: Godot project skeleton: data folder and level list

**Files:**
- Create: `game/project.godot`, `game/OniNextgen.Game.csproj`, `game/OniNextgen.Game.sln`, `game/scenes/Main.tscn`
- Create: `game/src/Main.cs` (skeleton; replaced in Task 10), `game/src/ViewerArgs.cs`, `game/src/Settings.cs`, `game/src/LevelPicker.cs`

**Interfaces:**
- Consumes: `GameData`, `DataEdition`, `LevelLoader.ReadName`, `OniFormatException` (Formats).
- Produces (namespace `OniNextgen.Game`):
  - `sealed record ViewerArgs(int? Level, bool ExitAfterLoad, bool PrintLevels)` with `bool Batch` and `static ViewerArgs Parse(string[] args)`
  - `sealed class Settings { string? DataFolder; static Settings Load(); void Save(); }`
  - `sealed record LevelEntry(int Number, string Name)`
  - `partial class LevelPicker : PanelContainer` with `event Action<int>? LevelChosen`, `event Action? ChangeFolderRequested`, `void ShowReading(DataEdition)` and `void SetLevels(IReadOnlyList<LevelEntry>, DataEdition)`

There are no xUnit tests in the Godot project. Its logic lives in `OniNextgen.Formats`, and this task is verified by headless runs and one manual run.

- [ ] **Step 1: Write the project files**

`game/project.godot`:
```ini
; Engine configuration file.
config_version=5

[application]

config/name="oni-nextgen"
run/main_scene="res://scenes/Main.tscn"
config/features=PackedStringArray("4.7", "C#", "Forward Plus")

[display]

window/size/viewport_width=1600
window/size/viewport_height=900

[dotnet]

project/assembly_name="OniNextgen.Game"
```

`game/OniNextgen.Game.csproj` (the SDK version must equal `"$GODOT" --version`):
```xml
<Project Sdk="Godot.NET.Sdk/4.7.2">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <EnableDynamicLoading>true</EnableDynamicLoading>
    <RootNamespace>OniNextgen.Game</RootNamespace>
    <!-- Godot and System both define Environment, Range, etc.; keep usings explicit. -->
    <ImplicitUsings>disable</ImplicitUsings>
    <TreatWarningsAsErrors>false</TreatWarningsAsErrors>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\src\OniNextgen.Formats\OniNextgen.Formats.csproj" />
  </ItemGroup>
</Project>
```

`game/scenes/Main.tscn`:
```
[gd_scene load_steps=2 format=3]

[ext_resource type="Script" path="res://src/Main.cs" id="1"]

[node name="Main" type="Node3D"]
script = ExtResource("1")
```

Create the Godot solution. If `dotnet --version` is ≥ 9.0.200, add `--format sln` to the first command, because Godot expects a classic `.sln`:
```bash
dotnet new sln -n OniNextgen.Game -o game
dotnet sln game/OniNextgen.Game.sln add game/OniNextgen.Game.csproj src/OniNextgen.Formats/OniNextgen.Formats.csproj
```

- [ ] **Step 2: Write the viewer skeleton**

`game/src/ViewerArgs.cs`:
```csharp
using System;

namespace OniNextgen.Game;

/// <summary>
/// User arguments after "--": --level=N loads that level at start; --exit-after-load quits after loading
/// (exit code 0 = no issues, 3 = issues, 2 = failure); --print-levels prints the level list and quits.
/// </summary>
public sealed record ViewerArgs(int? Level, bool ExitAfterLoad, bool PrintLevels)
{
    /// <summary>Running unattended: never open dialogs, quit with an exit code instead.</summary>
    public bool Batch => ExitAfterLoad || PrintLevels;

    public static ViewerArgs Parse(string[] args)
    {
        int? level = null;
        bool exitAfterLoad = false, printLevels = false;
        foreach (var arg in args)
        {
            if (arg.StartsWith("--level=", StringComparison.Ordinal) && int.TryParse(arg["--level=".Length..], out int n))
                level = n;
            else if (arg == "--exit-after-load")
                exitAfterLoad = true;
            else if (arg == "--print-levels")
                printLevels = true;
        }
        return new ViewerArgs(level, exitAfterLoad, printLevels);
    }
}
```

`game/src/Settings.cs`:
```csharp
using Godot;

namespace OniNextgen.Game;

/// <summary>Viewer settings in user://settings.cfg (the OS user-data folder, outside the repo).</summary>
public sealed class Settings
{
    private const string FilePath = "user://settings.cfg";

    public string? DataFolder { get; set; }

    public static Settings Load()
    {
        var settings = new Settings();
        var config = new ConfigFile();
        if (config.Load(FilePath) == Error.Ok)
        {
            var folder = config.GetValue("data", "folder", "").AsString();
            settings.DataFolder = folder.Length > 0 ? folder : null;
        }
        return settings;
    }

    public void Save()
    {
        var config = new ConfigFile();
        config.SetValue("data", "folder", DataFolder ?? "");
        config.Save(FilePath);
    }
}
```

`game/src/LevelPicker.cs`:
```csharp
using System;
using System.Collections.Generic;
using Godot;
using OniNextgen.Formats.Container;

namespace OniNextgen.Game;

public sealed record LevelEntry(int Number, string Name);

/// <summary>Centered panel listing the levels of the open data folder.</summary>
public partial class LevelPicker : PanelContainer
{
    private readonly Label _title = new() { Text = "Reading levels…" };
    private readonly ItemList _list = new() { SizeFlagsVertical = SizeFlags.ExpandFill };

    public event Action<int>? LevelChosen;
    public event Action? ChangeFolderRequested;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(560, 600);
        SetAnchorsAndOffsetsPreset(LayoutPreset.Center, LayoutPresetMode.MinSize);

        var box = new VBoxContainer();
        AddChild(box);
        box.AddChild(_title);
        box.AddChild(_list);
        _list.ItemActivated += index => Choose((int)index);

        var buttons = new HBoxContainer();
        box.AddChild(buttons);
        var open = new Button { Text = "Open level" };
        open.Pressed += () =>
        {
            var selected = _list.GetSelectedItems();
            if (selected.Length > 0) Choose(selected[0]);
        };
        buttons.AddChild(open);
        var folder = new Button { Text = "Change data folder…" };
        folder.Pressed += () => ChangeFolderRequested?.Invoke();
        buttons.AddChild(folder);
    }

    public void ShowReading(DataEdition edition)
    {
        _title.Text = $"Reading levels ({edition})…";
        _list.Clear();
        Show();
    }

    public void SetLevels(IReadOnlyList<LevelEntry> levels, DataEdition edition)
    {
        _title.Text = $"Choose a level ({edition}): Enter or double-click opens it";
        _list.Clear();
        foreach (var level in levels)
        {
            int index = _list.AddItem($"Level {level.Number,2}   {level.Name}");
            _list.SetItemMetadata(index, level.Number);
        }
        if (levels.Count > 0)
        {
            _list.Select(0);
            _list.GrabFocus();
        }
    }

    private void Choose(int index) => LevelChosen?.Invoke(_list.GetItemMetadata(index).AsInt32());
}
```

`game/src/Main.cs` (skeleton for this task):
```csharp
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;

namespace OniNextgen.Game;

/// <summary>Viewer entry point: data folder → level list. Loading levels arrives in Task 10.</summary>
public partial class Main : Node3D
{
    private readonly Settings _settings = Settings.Load();
    private readonly ViewerArgs _args = ViewerArgs.Parse(OS.GetCmdlineUserArgs());
    private GameData? _data;
    private LevelPicker _picker = null!;

    public override void _Ready()
    {
        var ui = new CanvasLayer();
        AddChild(ui);
        _picker = new LevelPicker();
        ui.AddChild(_picker);
        _picker.LevelChosen += number => GD.Print($"level {number} chosen");
        _picker.ChangeFolderRequested += AskForFolder;
        StartWithConfiguredFolder();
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
        dialog.Canceled += () => dialog.QueueFree();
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
        GD.Print($"data: {data.Folder} ({data.Edition}), levels {string.Join(", ", data.LevelNumbers)}");
        _ = FillPickerAsync(data);
    }

    private async Task FillPickerAsync(GameData data)
    {
        _picker.ShowReading(data.Edition);
        var levels = await Task.Run(() => data.LevelNumbers.Select(n => new LevelEntry(n, ReadName(data, n))).ToList());
        if (!ReferenceEquals(data, _data)) return;
        _picker.SetLevels(levels, data.Edition);
        if (_args.PrintLevels)
        {
            foreach (var level in levels) GD.Print($"level {level.Number}: {level.Name}");
            GetTree().Quit();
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

- [ ] **Step 3: Build and import**

```bash
dotnet build game/OniNextgen.Game.csproj
"$GODOT" --headless --path game --build-solutions --quit
```
Expected: `Build succeeded` with 0 errors. Then Godot imports the project and exits 0, creating `game/.godot/` (git-ignored) and `*.uid` files next to the scripts. **Commit the `.uid` files.** If Godot complains about the C# SDK version, set the csproj `Sdk` to the exact version printed by `"$GODOT" --version`.

- [ ] **Step 4: Verify headless**

```bash
ONI_DATA="$ONI_DATA_AE" "$GODOT" --headless --path game -- --print-levels; echo "exit $?"
ONI_DATA="/tmp" "$GODOT" --headless --path game -- --print-levels; echo "exit $?"
```
Expected:
- **First command:** `data: …/AE/GameDataFolder (AnniversaryEdition), levels 1, 2, 3, 4, 6, 8, 9, 10, 11, 12, 13, 14, 18, 19`, then 14 lines starting `level 1: EnvWarehouse`, then `exit 0`.
- **Second command:** an error mentioning `level0_Final.dat`, then `exit 2`.

- [ ] **Step 5: Verify manually**

Run `"$GODOT" --path game` with `ONI_DATA` unset and no saved setting. To clear a saved setting, delete `~/Library/Application Support/Godot/app_userdata/oni-nextgen/settings.cfg`.

Expected:
1. A native folder picker opens.
2. Choosing `~/dev/oni-legal-data/Oni` (the root) shows the level list titled "(AnniversaryEdition)".
3. Double-clicking a level prints `level N chosen`.
4. After restarting, the list appears straight away because the folder was remembered.

- [ ] **Step 6: Commit**

```bash
git add -A
git commit -m "Add Godot viewer skeleton: data folder selection and level list" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 10: The viewer: loading, meshes, materials, camera and debug tools

**Files:**
- Create: `game/src/LevelBuilder.cs`, `MaterialModes.cs`, `LoadingScreen.cs`, `FreeCamera.cs`, `DebugOverlay.cs`, `Bookmarks.cs`
- Modify: `game/src/Main.cs` (replace entirely)

**Interfaces:**
- Consumes: `Level`, `SurfaceGroup`, `MaterialKey`, `Texture` (as `OniTexture`), `TextureFlags`, `LevelLoader.Load`, `LoadOptions` (Formats); `ViewerArgs`, `Settings`, `LevelPicker`, `LevelEntry` (Task 9).
- Produces:
  - `LevelBuilder.Build(Level) → BuiltLevel { Node3D Root; Aabb Bounds; IReadOnlyList<MaterialSlot> Slots }`, plus `LevelBuilder.VertexLightScale`
  - `sealed record MaterialSlot(StandardMaterial3D Material, Texture2D Texture, bool Missing)`
  - `enum MaterialMode { Normal, VertexLightOnly, HighlightMissing }` and `MaterialModes.Next`/`Apply`
  - `FreeCamera` (`Speed`, `Yaw`, `Pitch`, `Frame(Aabb)`, `SetPose(Vector3, float, float)`)
  - `DebugOverlay` (`Camera`, `SetData`, `SetLevel`, `SetMode`, `ToggleHelp`)
  - `LoadingScreen` (`Begin`, `Report` (thread-safe), `End`)
  - `Bookmarks` (`Store`, `TryGet`)

- [ ] **Step 1: Write the rendering side**

`game/src/LevelBuilder.cs`:
```csharp
using System.Collections.Generic;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Textures;
using OniTexture = OniNextgen.Formats.Domain.Texture;

namespace OniNextgen.Game;

/// <summary>One material per surface group. Texture is what Normal mode shows (a checkerboard when Missing).</summary>
public sealed record MaterialSlot(StandardMaterial3D Material, Texture2D Texture, bool Missing);

public sealed class BuiltLevel
{
    public required Node3D Root { get; init; }
    public required Aabb Bounds { get; init; }
    public required IReadOnlyList<MaterialSlot> Slots { get; init; }
}

/// <summary>Turns a decoded level into Godot meshes and unshaded materials showing texture × baked vertex light.</summary>
public static class LevelBuilder
{
    /// <summary>Multiplier for Oni's baked vertex light. Task 11 checks whether the original used 2x modulation.</summary>
    public const float VertexLightScale = 1f;

    private const int SurfacesPerMesh = 200; // Godot allows at most 256 surfaces per mesh

    public static BuiltLevel Build(Level level)
    {
        var root = new Node3D { Name = $"Level{level.Number}" };
        var textures = new Dictionary<int, ImageTexture>();
        var checker = Checkerboard();
        var slots = new List<MaterialSlot>();
        Aabb? bounds = null;
        ArrayMesh? mesh = null;

        foreach (var group in level.Geometry.Groups)
        {
            if (mesh is null || mesh.GetSurfaceCount() >= SurfacesPerMesh)
            {
                mesh = new ArrayMesh();
                root.AddChild(new MeshInstance3D { Mesh = mesh, Name = $"Environment{root.GetChildCount()}" });
            }

            var vertices = new Vector3[group.Positions.Length];
            var uvs = new Vector2[group.Positions.Length];
            var colors = new Color[group.Positions.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                var p = group.Positions[i];
                vertices[i] = new Vector3(p.X, p.Y, p.Z);
                uvs[i] = new Vector2(group.Uvs[i].X, group.Uvs[i].Y);
                colors[i] = Color.Color8(group.Colors[i * 4], group.Colors[i * 4 + 1], group.Colors[i * 4 + 2], group.Colors[i * 4 + 3]);
                bounds = bounds is { } b ? b.Expand(vertices[i]) : new Aabb(vertices[i], Vector3.Zero);
            }

            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = vertices;
            arrays[(int)Mesh.ArrayType.TexUV] = uvs;
            arrays[(int)Mesh.ArrayType.Color] = colors;
            arrays[(int)Mesh.ArrayType.Index] = group.Indices;
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);

            var source = level.TextureFor(group.Material.TextureIndex);
            Texture2D albedo = source is null ? checker : GetTexture(textures, group.Material.TextureIndex, source);
            var material = CreateMaterial(group.Material, source, albedo);
            mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
            slots.Add(new MaterialSlot(material, albedo, source is null));
        }

        return new BuiltLevel { Root = root, Bounds = bounds ?? new Aabb(), Slots = slots };
    }

    private static ImageTexture GetTexture(Dictionary<int, ImageTexture> cache, int index, OniTexture source)
    {
        if (cache.TryGetValue(index, out var existing)) return existing;
        var image = Image.CreateFromData(source.Width, source.Height, false, Image.Format.Rgba8, source.Rgba);
        image.GenerateMipmaps();
        return cache[index] = ImageTexture.CreateFromImage(image);
    }

    private static StandardMaterial3D CreateMaterial(MaterialKey key, OniTexture? source, Texture2D albedo)
    {
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            VertexColorIsSrgb = true,
            AlbedoTexture = albedo,
            AlbedoColor = new Color(VertexLightScale, VertexLightScale, VertexLightScale),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
            CullMode = key.TwoSided ? BaseMaterial3D.CullModeEnum.Disabled : BaseMaterial3D.CullModeEnum.Back,
        };

        bool additive = source is not null && (source.Flags & TextureFlags.AdditiveBlend) != 0;
        if (additive)
        {
            material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
            material.BlendMode = BaseMaterial3D.BlendModeEnum.Add;
        }
        else if (key.Transparent)
        {
            material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        }
        else if (source?.HasAlpha == true)
        {
            material.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
            material.AlphaScissorThreshold = 0.5f;
        }
        return material;
    }

    private static ImageTexture Checkerboard()
    {
        var image = Image.CreateEmpty(64, 64, false, Image.Format.Rgba8);
        for (int y = 0; y < 64; y++)
        for (int x = 0; x < 64; x++)
            image.SetPixel(x, y, (x / 8 + y / 8) % 2 == 0 ? new Color(1, 0, 1) : new Color(0, 0, 0));
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }
}
```

`game/src/MaterialModes.cs`:
```csharp
using System.Collections.Generic;
using Godot;

namespace OniNextgen.Game;

public enum MaterialMode
{
    Normal,
    VertexLightOnly,
    HighlightMissing,
}

/// <summary>F3 debug views: textures + light, baked light only, or everything grey except missing textures.</summary>
public static class MaterialModes
{
    public static MaterialMode Next(MaterialMode mode) => (MaterialMode)(((int)mode + 1) % 3);

    public static void Apply(IEnumerable<MaterialSlot> slots, MaterialMode mode)
    {
        var light = new Color(LevelBuilder.VertexLightScale, LevelBuilder.VertexLightScale, LevelBuilder.VertexLightScale);
        foreach (var slot in slots)
        {
            var material = slot.Material;
            switch (mode)
            {
                case MaterialMode.Normal:
                    material.AlbedoTexture = slot.Texture;
                    material.VertexColorUseAsAlbedo = true;
                    material.AlbedoColor = light;
                    break;
                case MaterialMode.VertexLightOnly:
                    material.AlbedoTexture = null;
                    material.VertexColorUseAsAlbedo = true;
                    material.AlbedoColor = light;
                    break;
                case MaterialMode.HighlightMissing:
                    material.AlbedoTexture = slot.Missing ? slot.Texture : null;
                    material.VertexColorUseAsAlbedo = !slot.Missing;
                    material.AlbedoColor = slot.Missing ? Colors.White : new Color(0.25f, 0.25f, 0.25f);
                    break;
            }
        }
    }
}
```

- [ ] **Step 2: Write the UI and camera**

`game/src/LoadingScreen.cs`:
```csharp
using Godot;

namespace OniNextgen.Game;

public partial class LoadingScreen : CenterContainer
{
    private readonly Label _label = new();
    private readonly ProgressBar _bar = new()
    {
        MinValue = 0, MaxValue = 1, Step = 0.001, CustomMinimumSize = new Vector2(480, 24),
    };
    private volatile float _progress;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        var box = new VBoxContainer();
        box.AddChild(_label);
        box.AddChild(_bar);
        AddChild(box);
        Hide();
    }

    public void Begin(string text)
    {
        _label.Text = text;
        _progress = 0;
        _bar.Value = 0;
        Show();
    }

    /// <summary>Safe to call from the loading thread.</summary>
    public void Report(float progress) => _progress = progress;

    public void End() => Hide();

    public override void _Process(double delta)
    {
        if (Visible) _bar.Value = _progress;
    }
}
```

`game/src/FreeCamera.cs`:
```csharp
using Godot;

namespace OniNextgen.Game;

/// <summary>Fly camera: hold the right mouse button to look, WASD to move, Q/E down/up, Shift faster, wheel changes speed.</summary>
public partial class FreeCamera : Camera3D
{
    private bool _looking;

    public float Speed { get; private set; } = 10f;
    public float Yaw { get; private set; }
    public float Pitch { get; private set; }

    public override void _Ready()
    {
        Near = 0.05f;
        Far = 2000f;
        Fov = 70f;
        Current = true;
    }

    public void Frame(Aabb bounds) =>
        SetPose(bounds.GetCenter() + new Vector3(0, bounds.Size.Y * 0.25f, 0), 0, -0.3f);

    public void SetPose(Vector3 position, float yaw, float pitch)
    {
        Position = position;
        Yaw = yaw;
        Pitch = pitch;
        Rotation = new Vector3(Pitch, Yaw, 0);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Right } button:
                _looking = button.Pressed;
                Input.MouseMode = _looking ? Input.MouseModeEnum.Captured : Input.MouseModeEnum.Visible;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp, Pressed: true }:
                Speed = Mathf.Min(Speed * 1.25f, 500f);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelDown, Pressed: true }:
                Speed = Mathf.Max(Speed / 1.25f, 0.5f);
                break;
            case InputEventMouseMotion motion when _looking:
                SetPose(Position, Yaw - motion.Relative.X * 0.003f,
                    Mathf.Clamp(Pitch - motion.Relative.Y * 0.003f, -1.55f, 1.55f));
                break;
        }
    }

    public override void _Process(double delta)
    {
        var direction = Vector3.Zero;
        if (Input.IsKeyPressed(Key.W)) direction -= Basis.Z;
        if (Input.IsKeyPressed(Key.S)) direction += Basis.Z;
        if (Input.IsKeyPressed(Key.A)) direction -= Basis.X;
        if (Input.IsKeyPressed(Key.D)) direction += Basis.X;
        if (Input.IsKeyPressed(Key.E)) direction += Vector3.Up;
        if (Input.IsKeyPressed(Key.Q)) direction -= Vector3.Up;
        if (direction == Vector3.Zero) return;
        float speed = Speed * (Input.IsKeyPressed(Key.Shift) ? 4f : 1f);
        Position += direction.Normalized() * speed * (float)delta;
    }
}
```

`game/src/DebugOverlay.cs`:
```csharp
using System.Linq;
using Godot;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;

namespace OniNextgen.Game;

public partial class DebugOverlay : MarginContainer
{
    private const string HelpText =
        "hold RMB look · WASD move · Q/E down/up · Shift fast · wheel speed\n" +
        "Esc levels · F1 help · F2 wireframe · F3 material mode · F12 screenshot · 1-4 bookmark · Shift+1-4 save bookmark";

    private readonly Label _stats = new();
    private readonly Label _help = new() { Text = HelpText };
    private double _sinceUpdate;
    private string _data = "";
    private string _level = "no level loaded";
    private string _mode = MaterialMode.Normal.ToString();

    public FreeCamera? Camera { get; set; }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("margin_left", 12);
        AddThemeConstantOverride("margin_top", 8);
        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddChild(_stats);
        box.AddChild(_help);
        AddChild(box);
    }

    public void SetData(string folder, DataEdition edition) => _data = $"{edition}: {folder}";

    public void SetLevel(Level level, long loadMs) =>
        _level = $"level {level.Number} '{level.Name}' · loaded in {loadMs} ms · {level.Geometry.TriangleCount:N0} triangles · " +
                 $"{level.Textures.Count(t => t is null)} missing textures · {level.Issues.Count} issues";

    public void SetMode(MaterialMode mode) => _mode = mode.ToString();

    public void ToggleHelp() => _help.Visible = !_help.Visible;

    public override void _Process(double delta)
    {
        _sinceUpdate += delta;
        if (_sinceUpdate < 0.25) return;
        _sinceUpdate = 0;
        var position = Camera?.GlobalPosition ?? Vector3.Zero;
        float speed = Camera?.Speed ?? 0;
        _stats.Text =
            $"{Performance.GetMonitor(Performance.Monitor.TimeFps):0} FPS · " +
            $"{Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame):N0} primitives · " +
            $"{Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame):N0} draw calls · " +
            $"speed {speed:0.0} m/s · mode {_mode}\n" +
            $"camera {position.X:0.0} {position.Y:0.0} {position.Z:0.0}\n{_level}\n{_data}";
    }
}
```

`game/src/Bookmarks.cs`:
```csharp
using Godot;

namespace OniNextgen.Game;

/// <summary>Saved camera poses per level in user://bookmarks.cfg, for repeatable before/after screenshots.</summary>
public sealed class Bookmarks
{
    private const string FilePath = "user://bookmarks.cfg";
    private readonly ConfigFile _config = new();

    public Bookmarks() => _config.Load(FilePath);

    public void Store(string level, int slot, Vector3 position, float yaw, float pitch)
    {
        _config.SetValue(level, $"slot{slot}", new Godot.Collections.Array { position, yaw, pitch });
        _config.Save(FilePath);
    }

    public bool TryGet(string level, int slot, out Vector3 position, out float yaw, out float pitch)
    {
        position = Vector3.Zero;
        yaw = pitch = 0;
        if (!_config.HasSectionKey(level, $"slot{slot}")) return false;
        var values = _config.GetValue(level, $"slot{slot}").AsGodotArray();
        position = values[0].AsVector3();
        yaw = values[1].AsSingle();
        pitch = values[2].AsSingle();
        return true;
    }
}
```

- [ ] **Step 3: Replace `Main.cs` with the full viewer**

`game/src/Main.cs`:
```csharp
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;

namespace OniNextgen.Game;

/// <summary>Viewer entry point: data folder → level list → background load → fly-through with debug tools.</summary>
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
    private BuiltLevel? _level;
    private int _levelNumber;
    private MaterialMode _mode = MaterialMode.Normal;

    public override void _Ready()
    {
        RenderingServer.SetDebugGenerateWireframes(true);
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.08f, 0.09f, 0.11f),
            },
        });
        _camera = new FreeCamera();
        AddChild(_camera);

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

        StartWithConfiguredFolder();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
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
        dialog.Canceled += () => dialog.QueueFree();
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
        if (_args.Level is int number) _ = LoadLevelAsync(number);
    }

    private async Task FillPickerAsync(GameData data)
    {
        _picker.ShowReading(data.Edition);
        var levels = await Task.Run(() => data.LevelNumbers.Select(n => new LevelEntry(n, ReadName(data, n))).ToList());
        if (!ReferenceEquals(data, _data)) return;
        _picker.SetLevels(levels, data.Edition);
        if (_args.PrintLevels)
        {
            foreach (var level in levels) GD.Print($"level {level.Number}: {level.Name}");
            GetTree().Quit();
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
    }

    private void SaveScreenshot()
    {
        var folder = ProjectSettings.GlobalizePath("user://screenshots");
        DirAccess.MakeDirRecursiveAbsolute(folder);
        var edition = _data?.Edition.ToString() ?? "none";
        var path = Path.Combine(folder, $"{edition}-level{_levelNumber}-{DateTime.Now:yyyyMMdd-HHmmss}.png");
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

- [ ] **Step 4: Build and verify headless**

```bash
dotnet build game/OniNextgen.Game.csproj
ONI_DATA="$ONI_DATA_AE" "$GODOT" --headless --path game -- --level=1 --exit-after-load; echo "exit $?"
```
Expected: `Build succeeded`, then a line like `level 1 'EnvWarehouse': … ms parse+decode, … ms total, … groups, ~50,000 triangles, 156 textures (… missing), 0 issues, … unresolved placeholders`, then `exit 0`.

- [ ] **Step 5: Verify manually**

Run `ONI_DATA="$ONI_DATA_AE" "$GODOT" --path game`, then open level 1.

Expected: the loading bar fills, the warehouse appears, and the overlay shows FPS, triangle/draw-call counts and the camera position. Check each control:
- RMB-look and WASD/QE/Shift/wheel move the camera.
- F2 toggles wireframe.
- F3 cycles Normal → VertexLightOnly → HighlightMissing.
- F12 prints a screenshot path.
- Shift+1 then 1 returns to the saved pose.
- Esc shows the level list; picking another level replaces the current one.

Orientation, winding or brightness may still be wrong at this point; Task 11 settles them.

- [ ] **Step 6: Commit**

```bash
git add -A
git commit -m "Render levels in the viewer with free camera, overlay, material modes and bookmarks" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

---

### Task 11: Visual verification, coordinate conventions and the milestone checklist

**Needs the user.** They judge what Oni should look like. Use screenshots from the original game, or run it on the other laptop.

**Files:**
- Create: `scripts/viewer-smoke.sh`, `docs/viewer-checklist.md`
- Modify: `src/OniNextgen.Formats/Domain/OniSpace.cs` and `game/src/LevelBuilder.cs` (`VertexLightScale`), only as the decision table below requires
- Modify: `tests/OniNextgen.Formats.Tests/Domain/LevelGeometryBuilderTests.cs` (add the pinning test)
- Modify: `docs/formats/environment.md` ("Coordinates" section)

**Interfaces:**
- Consumes: everything above. Produces no new APIs; it pins the `OniSpace` values and `LevelBuilder.VertexLightScale`.

- [ ] **Step 1: Write the headless all-levels script and run it**

`scripts/viewer-smoke.sh`:
```bash
#!/usr/bin/env bash
# Loads every level of both data sets in the headless viewer; prints one result line per level.
set -euo pipefail
GODOT="${GODOT:-$(command -v godot-mono || echo /Applications/Godot_mono.app/Contents/MacOS/Godot)}"
: "${ONI_DATA_AE:?set ONI_DATA_AE}"
: "${ONI_DATA_VANILLA:?set ONI_DATA_VANILLA}"
root="$(cd "$(dirname "$0")/.." && pwd)"
status=0
for set in AE VANILLA; do
  var="ONI_DATA_$set"
  folder="${!var}"
  for dat in "$folder"/level*_Final.dat; do
    n="$(basename "$dat" | sed -E 's/^level([0-9]+)_Final\.dat$/\1/')"
    [ "$n" = "0" ] && continue
    if out="$(ONI_DATA="$folder" "$GODOT" --headless --path "$root/game" -- --level="$n" --exit-after-load 2>&1)"; then
      echo "[$set] $(echo "$out" | grep -E '^level [0-9]+ ' | tail -1)"
    else
      code=$?
      echo "[$set] level $n FAILED (exit $code)"
      echo "$out" | tail -20
      status=1
    fi
  done
done
exit $status
```
Run: `chmod +x scripts/viewer-smoke.sh && scripts/viewer-smoke.sh`
Expected: 28 result lines (14 levels × 2 sets), each with `0 issues`, and exit 0. Note the "ms total" values: any level above about 5,000 ms goes into the checklist as a milestone 7 cache candidate (spec §5.3).

- [ ] **Step 2: Settle the coordinate conventions on AE level 1 with the user**

Run `ONI_DATA="$ONI_DATA_AE" "$GODOT" --path game`, open level 1 (the warehouse) and look around. Use this table and change **only** what you observe:

| What you see | Cause | Change |
|---|---|---|
| Walls and floors are invisible from inside rooms but visible from outside (or the reverse) | winding | flip `OniSpace.ReverseWinding` |
| The layout is a mirror image of the original; text on signs reads mirrored | handedness | set `OniSpace.MirrorZ = true` **and** flip `ReverseWinding` (mirroring also reverses winding) |
| Textures are upside down (text upside down but not mirrored) | V origin | set `OniSpace.FlipV = true` |
| Everything is much darker than the original; lit areas never reach white | 2× light modulation | set `LevelBuilder.VertexLightScale = 2f` |
| A doorway is far from about 2 m tall (check with the overlay's camera Y while flying from floor to lintel) | units | adjust `OniSpace.Scale` |
| Flat panels float in mid-air or block doorways | ghost/trigger quads rendered | skip `GunkFlags.Ghost` quads in `LevelGeometryBuilder`, with a unit test like `Invisible_quads_are_skipped_and_counted` |

After each change, rerun `dotnet test`. The builder tests read the `OniSpace` values, so they stay green. Then add this test to `LevelGeometryBuilderTests`, **writing the values you actually settled on**:
```csharp
    [Fact]
    public void OniSpace_conventions_are_the_visually_verified_ones()
    {
        // Verified in the viewer against AE level 1; see docs/formats/environment.md, "Coordinates".
        Assert.Equal(0.1f, OniSpace.Scale);
        Assert.False(OniSpace.MirrorZ);
        Assert.True(OniSpace.ReverseWinding);
        Assert.False(OniSpace.FlipV);
    }
```
Run: `dotnet test --filter LevelGeometryBuilderTests`. Expected: PASS.

Replace the last paragraph of `docs/formats/environment.md` ("Coordinates") with the verified facts. Use this template:
```markdown
## Coordinates (verified in the viewer, <date>)
- Up axis: Y. Handedness: <right/left>-handed → `OniSpace.MirrorZ = <value>`.
- Winding: front faces are <clockwise/counter-clockwise> in Oni data → `OniSpace.ReverseWinding = <value>` for Godot.
- Texture V: <top/bottom> origin → `OniSpace.FlipV = <value>`.
- Scale: 1 Oni unit ≈ <x> m (a doorway is ~<n> units tall) → `OniSpace.Scale = <value>`.
- Baked vertex light is applied ×<1/2> (`LevelBuilder.VertexLightScale`).
```

- [ ] **Step 3: Walk every level with the checklist**

Create `docs/viewer-checklist.md` and fill it in together with the user. For each level, use Esc to switch levels and F3 → HighlightMissing to spot checkerboards. Save 1–2 bookmarks at landmark spots (Shift+1, Shift+2) and take an F12 screenshot at each. Screenshots go to the user-data folder and are **not committed**.
```markdown
# Viewer checklist: milestone 1

Date: <date> · Machine: Apple M1 Max · Godot 4.7.2 · Commit: <sha>

Columns: loads without issues · orientation correct · textures sit right · transparency and two-sided surfaces right ·
no checkerboards (note known-missing placeholders) · FPS ≥ 60 · load time (from scripts/viewer-smoke.sh).

| Set | Level | Name | Loads | Orientation | Textures | Transparency | Checkerboards | FPS | Load ms | Notes |
|---|---|---|---|---|---|---|---|---|---|---|
| AE | 1 | | | | | | | | | |
| AE | 2 | | | | | | | | | |
| AE | 3 | | | | | | | | | |
| AE | 4 | | | | | | | | | |
| AE | 6 | | | | | | | | | |
| AE | 8 | | | | | | | | | |
| AE | 9 | | | | | | | | | |
| AE | 10 | | | | | | | | | |
| AE | 11 | | | | | | | | | |
| AE | 12 | | | | | | | | | |
| AE | 13 | | | | | | | | | |
| AE | 14 | | | | | | | | | |
| AE | 18 | | | | | | | | | |
| AE | 19 | | | | | | | | | |
| Vanilla | 1 | | | | | | | | | |
| Vanilla | 2 | | | | | | | | | |
| Vanilla | 3 | | | | | | | | | |
| Vanilla | 4 | | | | | | | | | |
| Vanilla | 6 | | | | | | | | | |
| Vanilla | 8 | | | | | | | | | |
| Vanilla | 9 | | | | | | | | | |
| Vanilla | 10 | | | | | | | | | |
| Vanilla | 11 | | | | | | | | | |
| Vanilla | 12 | | | | | | | | | |
| Vanilla | 13 | | | | | | | | | |
| Vanilla | 14 | | | | | | | | | |
| Vanilla | 18 | | | | | | | | | |
| Vanilla | 19 | | | | | | | | | |

## Findings
- <anything odd, with level, camera position and screenshot file name>
```
Every visual problem found here becomes either a fix (synthetic test first, then the change, with a note in `docs/formats/`) or a written finding for a later milestone. Examples of the latter: animated or environment-mapped textures, which spec §7 defers to milestone 7.

- [ ] **Step 4: Run everything and commit**

```bash
dotnet test
scripts/viewer-smoke.sh
git add -A
git commit -m "Verify level rendering visually; pin coordinate conventions; add viewer checklist" -m "Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```
Expected: all tests PASS (real-data tests included, since the env vars are set), and all 28 smoke lines show `0 issues`. Milestone 1's "done when" criteria (spec §2) can now be checked against `docs/viewer-checklist.md`.
