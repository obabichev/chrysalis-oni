using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Container;

/// <summary>Which scripts a level's story runs when the AE installer put an optional script mod in its IGMD folder (bsl.md §1).</summary>
public class LevelScriptFilesTests
{
    private static readonly byte[] Main = "func void main(void)\n{\nenv_show 7 0\n}\n"u8.ToArray();

    /// <summary>An AE install: GameDataFolder with installed_mods.xml, AEInstaller/packages beside it.</summary>
    private static TempDir AeInstall(string mods)
    {
        var dir = new TempDir();
        dir.Write("GameDataFolder/installed_mods.xml", System.Text.Encoding.ASCII.GetBytes(
            $"<?xml version=\"1.0\" ?><MIL><mods>{mods}</mods><affectedLevels><string>level0_final</string></affectedLevels></MIL>"));
        dir.Write("GameDataFolder/IGMD/roof/spasm.bsl", "func main\n{\n}\n"u8.ToArray());
        dir.Write("GameDataFolder/IGMD/state/state_main.bsl", Main);
        dir.Write("AEInstaller/packages/05100Vanilla_BSL/Mod_Info.cfg", "NameOfMod -> Vanilla BSL\n"u8.ToArray());
        dir.Write("AEInstaller/packages/05100Vanilla_BSL/bsl/common/roof/roof_main.bsl", Main);
        dir.Write("AEInstaller/packages/05100Vanilla_BSL/bsl/common/roof/roof.bsl", "func a\n{\n}\n"u8.ToArray());
        dir.Write("AEInstaller/packages/05100Vanilla_BSL/bsl/common/state/state_main.bsl", Main);
        dir.Write("AEInstaller/packages/04000Widescreen_Fixes/Mod_Info.cfg", "NameOfMod -> Widescreen Fixes\nHasBSL -> Addon\n"u8.ToArray());
        dir.Write("AEInstaller/packages/04000Widescreen_Fixes/bsl/common/roof/roof.bsl", "func b\n{\n}\n"u8.ToArray());
        dir.Write("AEInstaller/packages/90225Spasm/Mod_Info.cfg", "NameOfMod -> Oni Master's Mukade Spasm\nHasBsl -> Yes\n"u8.ToArray());
        dir.Write("AEInstaller/packages/90225Spasm/bsl/common/roof/spasm.bsl", "func main\n{\n}\n"u8.ToArray());
        return dir;
    }

    [Fact]
    public void A_level_an_installed_optional_mod_replaced_runs_the_core_packages_scripts()
    {
        using var dir = AeInstall("<int>4000</int><int>5100</int><int>90225</int>");
        string data = Path.Combine(dir.Path, "GameDataFolder");
        var roof = LevelScriptFiles.Find(data, "ROOF")!;
        Assert.Equal("roof", roof.Label);
        Assert.Equal("Oni Master's Mukade Spasm", roof.ReplacedMod);
        var packages = Path.Combine(dir.Path, "AEInstaller", "packages");
        Assert.Equal(new[]
        {
            Path.Combine(packages, "04000Widescreen_Fixes", "bsl", "common", "roof", "roof.bsl"),   // the core add-on on top
            Path.Combine(packages, "05100Vanilla_BSL", "bsl", "common", "roof", "roof_main.bsl"),
        }, roof.Files);
        Assert.Equal(new[] { 7 }, LevelStartScript.Find(data, "roof").HiddenGroups);

        var state = LevelScriptFiles.Find(data, "state")!;   // not modded: the installed folder
        Assert.Null(state.ReplacedMod);
        Assert.Equal(new[] { Path.Combine(data, "IGMD", "state", "state_main.bsl") }, state.Files);
        Assert.Null(LevelScriptFiles.Find(data, "neuro"));
    }

    [Fact]
    public void Without_the_mod_installed_or_the_installer_folder_the_installed_scripts_run()
    {
        using var dir = AeInstall("<int>4000</int><int>5100</int>");   // the package is in the cache, not installed
        string data = Path.Combine(dir.Path, "GameDataFolder");
        Assert.Equal(new[] { Path.Combine(data, "IGMD", "roof", "spasm.bsl") }, LevelScriptFiles.Find(data, "roof")!.Files);

        using var bare = new TempDir();   // vanilla: no installed_mods.xml, no installer
        bare.Write("IGMD/roof/roof_main.bsl", Main);
        var files = LevelScriptFiles.Find(bare.Path, "roof")!;
        Assert.Null(files.ReplacedMod);
        Assert.Equal(new[] { Path.Combine(bare.Path, "IGMD", "roof", "roof_main.bsl") }, files.Files);
    }

    /// <summary>
    /// The user's AE install has the optional mods "Mukade Spasm" (roof, level 12) and "Truth of the Uncle" (neuro, level 14);
    /// the story runs the vanilla scripts the installer keeps in its "Vanilla BSL" package, the same bytes as vanilla's.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Aes_modded_roof_and_neuro_run_the_vanilla_story_scripts()
    {
        string ae = Environment.GetEnvironmentVariable(RealData.AeVar)!;
        string vanilla = Environment.GetEnvironmentVariable(RealData.VanillaVar)!;
        foreach (var level in new[] { "roof", "neuro" })
        {
            var files = LevelScriptFiles.Find(ae, level)!;
            Assert.NotNull(files.ReplacedMod);
            var story = LevelScriptFiles.Find(vanilla, level)!;
            Assert.Equal(story.Files.Select(Path.GetFileName), files.Files.Select(Path.GetFileName));
            foreach (var (a, v) in files.Files.Zip(story.Files)) Assert.Equal(File.ReadAllBytes(v), File.ReadAllBytes(a));
        }
        foreach (var level in new[] { "EnvWarehouse", "manplant", "state", "compound" })
            Assert.Null(LevelScriptFiles.Find(ae, level)!.ReplacedMod);
    }
}
