using System.Runtime.CompilerServices;

namespace OniNextgen.Formats.Tests.Menus;

/// <summary>
/// The HUD's skin seam (the ruling "The HUD's skin seam"): the HUD, its dials and marks, the text consoles and their
/// layout ask <c>UiSkin.Hud</c> for fonts, never <c>UiFonts.At</c> directly, so the asset milestone swaps one object.
/// </summary>
public class HudSeamTests
{
    [Fact]
    public void Hud_fonts_come_only_through_the_skin_seam()
    {
        string src = RepoPath("game", "src");
        var direct = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(f) is not ("UiFonts.cs" or "UiSkin.cs"))
            .SelectMany(f => File.ReadLines(f).Select((line, i) => (File: Path.GetRelativePath(src, f), Line: i + 1, Text: line)))
            .Where(l => l.Text.Contains("UiFonts.At(", StringComparison.Ordinal) && !l.Text.TrimStart().StartsWith("///", StringComparison.Ordinal))
            .Select(l => $"{l.File}:{l.Line}")
            .ToArray();
        Assert.Equal(Array.Empty<string>(), direct);
        foreach (var file in new[] { "HudLayer.cs", "HudDials.cs", "HudMarks.cs", "TextConsoleScreen.cs", "OniTextLayout.cs" })
            Assert.Contains("UiSkin.Hud.Get(", File.ReadAllText(Path.Combine(src, file)));
    }

    private static string RepoPath(params string[] parts) =>
        Path.GetFullPath(Path.Combine(new[] { Here(), "..", "..", ".." }.Concat(parts).ToArray()));

    private static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
}
