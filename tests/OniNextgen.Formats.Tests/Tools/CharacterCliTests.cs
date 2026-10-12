using System.Numerics;
using OniNextgen.Formats.Container;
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

    private static TempDir Synthetic(bool level1CopyOfKonoko = true)
    {
        var dir = new TempDir();
        SyntheticCharacters.Write(dir.Path, level1CopyOfKonoko: level1CopyOfKonoko, level1Extras: (b, raw) => PlacementPayloads.AddCharacters(b, raw,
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
        using (var globals = InstanceFile.Open(Path.Combine(dir.Path, "level0_Final.dat")))
        {
            // slot 4: the complete TRCM
            int trcm = globals.Instances.Where(d => d.Tag.ToString() == "TRCM").Select(d => d.Index).Max();
            Assert.Contains($"#{trcm} (unnamed)", Run(dir, "info", "0", "TRBSkonoko_body"));
        }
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
        using var dir = Synthetic(level1CopyOfKonoko: false);   // konoko_generic exists only in level0 here
        Assert.Contains("konoko_generic (level0_Final.dat)", Run(dir, "anims", "konoko_generic", "--level", "1"));
        Assert.Contains("guard (level1_Final.dat)", Run(dir, "anims", "guard", "--level", "1"));
        Assert.Contains("no character class 'guard' in level 0",
            Assert.Throws<UsageException>(() => Run(dir, "anims", "guard", "--level", "0")).Message);
    }

    [Fact]
    public void A_class_in_two_level_files_comes_from_the_first_unless_level_is_given()
    {
        using var dir = Synthetic();

        // Without --level: level0's copy (body size 1, TRBSkonoko_body)...
        Assert.Contains("konoko_generic (level0_Final.dat)", Run(dir, "anims", "konoko_generic"));
        Assert.Matches(@"konoko_generic +level0_Final.dat +body TRBSkonoko_body .*scale 1$", Run(dir, "chars").Split('\n').First(l => l.StartsWith("konoko_generic")).TrimEnd());
        var first = Path.Combine(dir.Path, "first");
        Assert.Contains("wrote konoko_generic.obj", Run(dir, "export-char", "konoko_generic", first));
        Assert.Contains("(TRBSkonoko_body)", File.ReadLines(Path.Combine(first, "konoko_generic.obj")).First());

        // ...with --level 1: level1's copy (guard's body, scale 2).
        Assert.Contains("konoko_generic (level1_Final.dat)", Run(dir, "anims", "konoko_generic", "--level", "1"));
        var second = Path.Combine(dir.Path, "second");
        Run(dir, "export-char", "konoko_generic", second, "--level", "1");
        Assert.Contains("(TRBSguard_body)", File.ReadLines(Path.Combine(second, "konoko_generic.obj")).First());
        Assert.True(MaxExtent(Path.Combine(second, "konoko_generic.obj")) > 1.9f * MaxExtent(Path.Combine(first, "konoko_generic.obj")) / 1.05f);
    }

    private static float MaxExtent(string objFile) =>
        File.ReadLines(objFile).Where(l => l.StartsWith("v ")).SelectMany(l => l.Split(' ').Skip(1))
            .Max(c => Math.Abs(float.Parse(c, System.Globalization.CultureInfo.InvariantCulture)));
}
