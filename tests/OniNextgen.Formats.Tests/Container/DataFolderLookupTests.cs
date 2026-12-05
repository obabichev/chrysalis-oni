using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Container;

public class DataFolderLookupTests
{
    private static readonly byte[] EmptyDat = new DatFileBuilder().Build();

    private static string Oni(TempDir dir, string gameData = "Oni/GameDataFolder")
    {
        dir.Write(Path.Combine(gameData, "level0_Final.dat"), EmptyDat);
        return Path.Combine(dir.Path, gameData);
    }

    private static string Folder(TempDir dir, string relative)
    {
        var full = Path.Combine(dir.Path, relative);
        Directory.CreateDirectory(full);
        return full;
    }

    [Fact]
    public void Environment_wins_over_everything()
    {
        using var dir = new TempDir();
        Oni(dir);
        var exe = Folder(dir, "Oni/OniNextgen");

        var choice = DataFolderLookup.Find("/somewhere/else", exe, dir.Path);

        Assert.Equal(DataFolderSource.Environment, choice.Source);
        Assert.Equal("/somewhere/else", choice.Folder);
    }

    [Fact]
    public void Build_unzipped_into_the_Oni_folder_finds_its_GameDataFolder()
    {
        using var dir = new TempDir();
        var data = Oni(dir);
        var exe = Folder(dir, "Oni/OniNextgen");

        var choice = DataFolderLookup.Find(null, exe, remembered: null);

        Assert.Equal(DataFolderSource.NextToExecutable, choice.Source);
        Assert.Equal(data, choice.Folder);
    }

    [Fact]
    public void Executable_beside_GameDataFolder_finds_it()
    {
        using var dir = new TempDir();
        var data = Oni(dir);

        Assert.Equal(data, DataFolderLookup.NearExecutable(Path.Combine(dir.Path, "Oni")));
    }

    [Fact]
    public void Two_levels_up_is_found_three_are_not()
    {
        using var dir = new TempDir();
        var data = Oni(dir);

        Assert.Equal(data, DataFolderLookup.NearExecutable(Folder(dir, "Oni/a/b")));
        Assert.Null(DataFolderLookup.NearExecutable(Folder(dir, "Oni/a/b/c")));
    }

    [Fact]
    public void Executable_inside_GameDataFolder_uses_it()
    {
        using var dir = new TempDir();
        var data = Oni(dir);

        Assert.Equal(data, DataFolderLookup.NearExecutable(Folder(dir, "Oni/GameDataFolder/OniNextgen")));
    }

    [Fact]
    public void Anniversary_Edition_layout_is_found()
    {
        using var dir = new TempDir();
        var data = Oni(dir, "Oni/AE/GameDataFolder");

        Assert.Equal(data, DataFolderLookup.NearExecutable(Folder(dir, "Oni/OniNextgen")));
    }

    [Fact]
    public void A_GameDataFolder_without_level0_does_not_count()
    {
        using var dir = new TempDir();
        dir.Write("Oni/GameDataFolder/readme.txt", "hi"u8.ToArray());
        var exe = Folder(dir, "Oni/OniNextgen");

        var choice = DataFolderLookup.Find(null, exe, remembered: null);

        Assert.Equal(DataFolderSource.Picker, choice.Source);
        Assert.Null(choice.Message);
    }

    [Fact]
    public void Executable_data_wins_over_the_remembered_folder()
    {
        using var dir = new TempDir();
        var data = Oni(dir);
        var other = Folder(dir, "Other");

        var choice = DataFolderLookup.Find("", Folder(dir, "Oni/OniNextgen"), other);

        Assert.Equal(DataFolderSource.NextToExecutable, choice.Source);
        Assert.Equal(data, choice.Folder);
    }

    [Fact]
    public void Editor_runs_pass_no_executable_folder_and_use_the_remembered_one()
    {
        using var dir = new TempDir();
        var remembered = Folder(dir, "Remembered");

        var choice = DataFolderLookup.Find(null, executableFolder: null, remembered);

        Assert.Equal(DataFolderSource.Remembered, choice.Source);
        Assert.Equal(remembered, choice.Folder);
    }

    [Fact]
    public void A_remembered_folder_that_is_gone_falls_through_to_the_picker_with_a_message()
    {
        using var dir = new TempDir();
        var gone = Path.Combine(dir.Path, "Gone");

        var choice = DataFolderLookup.Find(null, Folder(dir, "Build"), gone);

        Assert.Equal(DataFolderSource.Picker, choice.Source);
        Assert.Null(choice.Folder);
        Assert.Contains(gone, choice.Message);
    }

    [Fact]
    public void Nothing_at_all_asks_with_the_picker()
    {
        var choice = DataFolderLookup.Find(null, null, null);

        Assert.Equal(new DataFolderChoice(null, DataFolderSource.Picker), choice);
    }

    [Theory]
    [InlineData("/Games/Oni/OniNextgen/OniNextgen.exe", "/Games/Oni/OniNextgen")]
    [InlineData("/Games/Oni/OniNextgen/Oni Nextgen.app/Contents/MacOS/oni-nextgen", "/Games/Oni/OniNextgen")]
    [InlineData("/Games/MacOS/oni", "/Games/MacOS")]
    public void Build_folder_is_the_exe_folder_or_the_folder_holding_the_app_bundle(string exe, string expected)
    {
        Assert.Equal(expected, DataFolderLookup.BuildFolder(exe));
    }

    [Fact]
    public void App_bundle_carrying_the_data_finds_it_inside_itself()
    {
        using var dir = new TempDir();
        Oni(dir);   // an install around the bundle too: the bundle's own data wins
        var data = Oni(dir, "Oni/Chrysalis.app/Contents/Resources/GameDataFolder");
        var exe = Path.Combine(Folder(dir, "Oni/Chrysalis.app/Contents/MacOS"), "Chrysalis");

        var choice = DataFolderLookup.Find(null, DataFolderLookup.BuildFolder(exe), remembered: null);

        Assert.Equal(DataFolderSource.NextToExecutable, choice.Source);
        Assert.Equal(data, choice.Folder);
    }
}
