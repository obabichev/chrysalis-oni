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
