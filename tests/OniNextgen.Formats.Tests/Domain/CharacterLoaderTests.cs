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
