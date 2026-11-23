using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace OniNextgen.Formats.Tests.Viewer;

/// <summary>
/// The game's code must not leave Godot containers, StringNames or Variants owning native values to .NET's finalizer
/// thread: it destroys them through an unpinned pointer while the game allocates, which crashed headless checks with
/// "Bus error: 10" (SIGBUS in the finalizer thread; see GodotPin, SurfaceArrays, GodotNames). The patterns below each made
/// one such object per call, thousands a minute in a fight; they go through the kept-name and surface helpers instead.
/// </summary>
public class FinalizerLeakTests
{
    private static readonly (Regex Pattern, string Why)[] Leaks =
    {
        (new Regex(@"\bAddSurfaceFromArrays\("), "use SurfaceArrays (a Variant per array, an Array and Dictionary per call)"),
        (new Regex(@"\bName\s*=(?![=>])(?!\s*GodotNames\.Of\()"), "use GodotNames.Of (a StringName per node name)"),
        (new Regex(@"\bBus\s*=(?![=>])(?!\s*GodotNames\.Of\()"), "use GodotNames.Of (a StringName per sound)"),
        (new Regex(@"\bSetShaderParameter\(\s*\$?"""), "use GodotNames.SetShader (a StringName per call)"),
    };

    [Fact]
    public void GameCodeLeavesNoGodotValuesToTheFinalizer()
    {
        string src = RepoPath("game", "src");
        var found = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(f) is not ("SurfaceArrays.cs" or "GodotNames.cs"))
            .SelectMany(f => File.ReadLines(f).Select((line, i) => (File: Path.GetRelativePath(src, f), Line: i + 1, Text: line.Trim())))
            .Where(l => !l.Text.StartsWith("//"))
            .SelectMany(l => Leaks.Where(k => k.Pattern.IsMatch(l.Text) && IsGodotLine(l.Text)).Select(k => $"{l.File}:{l.Line}: {k.Why}: {l.Text}"))
            .ToList();
        Assert.Empty(found);
    }

    // Plain C# records and options also have Name properties; only Godot node initialisers and assignments count.
    private static bool IsGodotLine(string text) =>
        !Regex.IsMatch(text, @"\bName\s*=") || Regex.IsMatch(text, @"new\s+\w*(Node|Instance|Layer|Body|Shape|Player|Camera|Light|Control|Listener|Canvas|View|Mode|Screen|Panel|Hint|Overlay|Labels|Console|Decal)\w*\b|\.Name\s*=|^Name\s*=|new\(\)\s*\{");

    private static string RepoPath(params string[] parts) =>
        Path.GetFullPath(Path.Combine(new[] { Here(), "..", "..", ".." }.Concat(parts).ToArray()));

    private static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
}
