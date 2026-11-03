using OniNextgen.Game.Menus;

namespace OniNextgen.Formats.Tests.Menus;

public class VersionLabelTests
{
    [Fact]
    public void An_export_names_the_version_and_its_stamp()
    {
        Assert.Equal("v0.1.0 (1a2b3c4)", VersionLabel.Format("0.1.0", "1a2b3c4\n"));
        Assert.Equal("v0.1.0 (1a2b3c4+)", VersionLabel.Format(" 0.1.0 ", "  1a2b3c4+\r\nsecond line"));
    }

    [Fact]
    public void A_run_without_a_stamp_says_dev()
    {
        Assert.Equal("v0.1.0 (dev)", VersionLabel.Format("0.1.0", null));
        Assert.Equal("v0.1.0 (dev)", VersionLabel.Format("0.1.0", "  \n"));
        Assert.Equal("v0.0.0 (dev)", VersionLabel.Format(null, ""));
    }
}
