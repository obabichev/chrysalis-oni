using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Domain;

/// <summary>ONCV records and the class-by-variant table R-Class draws from (characters.md "ONCV", ai.md §1.3).</summary>
public class ClassVariantsTests
{
    private static byte[] Variant(int parentLink, string name, string upgrade) =>
        new PayloadWriter().At(0x08).Int32(parentLink).FixedString(name, 32).FixedString(upgrade, 32).ToArray();

    private static byte[] Class(int variantLink) => new PayloadWriter().At(0x434).Int32(variantLink).At(Oncc.MinSize).ToArray();

    private static CharacterPlacement Placed(string className, CharacterFlags flags) =>
        new(1, className, "p", "none", Vector3.Zero, 0, flags, CharacterTeam.Syndicate);

    /// <summary>level0: easy (upgrade med), med (upgrade hard, named by its own name in another case), hard; classes easy_1, easy_2, med_1, hard_1. The level: its own easy_3 and a copy of easy_2 linked to a placeholder.</summary>
    private static (InstanceFile Level, InstanceFile Globals) Files()
    {
        var g = new DatFileBuilder();
        int any = g.Add("ONCV", "ONCVany", Variant(0, "Any", ""));
        int easy = g.Add("ONCV", "ONCVstriker_easy", Variant(Link.Encode(any), "striker_easy", "striker_med"));
        int med = g.Add("ONCV", "ONCVstriker_med", Variant(Link.Encode(any), "striker_med", "STRIKER_HARD"));
        int hard = g.Add("ONCV", "ONCVstriker_hard", Variant(Link.Encode(any), "striker_hard", ""));
        g.Add("ONCC", "ONCCstriker_easy_1", Class(Link.Encode(easy)));
        g.Add("ONCC", "ONCCstriker_easy_2", Class(Link.Encode(easy)));
        g.Add("ONCC", "ONCCstriker_med_1", Class(Link.Encode(med)));
        g.Add("ONCC", "ONCCstriker_hard_1", Class(Link.Encode(hard)));
        g.Add("ONCC", "ONCCloner", Class(0));
        var l = new DatFileBuilder();
        int easyHere = l.AddPlaceholder("ONCV", "ONCVstriker_easy");
        l.Add("ONCC", "ONCCstriker_easy_3", Class(Link.Encode(easyHere)));
        l.Add("ONCC", "ONCCstriker_easy_2", Class(Link.Encode(easyHere)));
        return (InstanceFile.Parse("level1_Final.dat", l.Build()), InstanceFile.Parse("level0_Final.dat", g.Build()));
    }

    [Fact]
    public void Variant_records_read_parent_name_and_upgrade()
    {
        var (level, globals) = Files();
        using var _ = level;
        using var __ = globals;
        var easy = CharacterVariants.Read(globals).Single(v => v.Name == "striker_easy");
        Assert.Equal(new CharacterVariant("striker_easy", "any", "striker_easy", "striker_med"), easy);
        Assert.Empty(CharacterVariants.Read(level));   // placeholders are not records
    }

    [Fact]
    public void Classes_group_by_variant_level_file_first_and_upgrades_resolve_by_name()
    {
        var (level, globals) = Files();
        using var files = new LevelFiles(level, globals);
        var v = ClassVariants.Load(files);
        Assert.Equal(new[] { "striker_easy_3", "striker_easy_2", "striker_easy_1" }, v.ClassesOf("STRIKER_EASY"));
        Assert.Equal("striker_easy", v.VariantOf("striker_easy_1"));
        Assert.Null(v.VariantOf("loner"));
        Assert.Equal("striker_med", v.UpgradeOf("striker_easy"));
        Assert.Equal("striker_hard", v.UpgradeOf("striker_med"));
        Assert.Null(v.UpgradeOf("striker_hard"));
    }

    [Fact]
    public void A_placement_draws_from_its_variant_for_a_costume_and_from_the_upgrade_only_on_hard()
    {
        var (level, globals) = Files();
        using var files = new LevelFiles(level, globals);
        var v = ClassVariants.Load(files);
        var costume = Placed("striker_easy_1", CharacterFlags.RandomCostume);
        var upgrade = Placed("striker_easy_1", CharacterFlags.UpgradeDifficulty);
        var both = Placed("striker_easy_1", CharacterFlags.RandomCostume | CharacterFlags.UpgradeDifficulty);
        var top = Placed("striker_hard_1", CharacterFlags.UpgradeDifficulty);
        Assert.Equal(("striker_easy", "striker_easy"), (v.DrawFrom(costume, hard: false), v.DrawFrom(costume, hard: true)));
        Assert.Equal((null, "striker_med"), (v.DrawFrom(upgrade, hard: false), v.DrawFrom(upgrade, hard: true)));
        Assert.Equal(("striker_easy", "striker_med"), (v.DrawFrom(both, hard: false), v.DrawFrom(both, hard: true)));
        Assert.Null(v.DrawFrom(top, hard: true));   // no upgrade: the placed class
        Assert.Null(v.DrawFrom(Placed("loner", CharacterFlags.RandomCostume), hard: true));
        Assert.Equal(new[] { "striker_easy_1", "striker_easy_3", "striker_easy_2", "striker_easy_1", "striker_med_1" }, v.Candidates(both));
    }
}
