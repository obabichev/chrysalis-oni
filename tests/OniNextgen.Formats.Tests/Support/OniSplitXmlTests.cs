using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Support;

public class OniSplitXmlTests
{
    [Fact]
    public void Names_lists_all_19_bones_for_the_combined_All_mask()
    {
        var names = OniSplitXml.Names(BoneMask.All).Split(' ');
        Assert.Equal(19, names.Length);
        Assert.DoesNotContain("All", names);
        Assert.Equal("Pelvis", names[0]);
        Assert.Equal("RightFist", names[^1]);
    }

    [Fact]
    public void Names_lists_set_flags_lowest_first_and_nothing_for_zero()
    {
        Assert.Equal("Pelvis Head", OniSplitXml.Names(BoneMask.Head | BoneMask.Pelvis));
        Assert.Equal("", OniSplitXml.Names(BoneMask.None));
    }
}
