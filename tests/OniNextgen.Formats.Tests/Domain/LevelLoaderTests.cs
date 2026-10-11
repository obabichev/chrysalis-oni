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
    public void Quad_with_out_of_range_point_is_skipped_with_an_issue_in_lenient_mode_and_an_error_in_strict_mode()
    {
        using var dir = new TempDir();
        SyntheticLevel.Write(dir.Path, firstQuadPoint2: 99);

        var level = Load(dir);
        Assert.Contains(level.Issues, i => i.Message.Contains("quad 0 corner 2"));
        Assert.Equal(1, level.Geometry.TriangleCount);   // only the triangle survives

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
