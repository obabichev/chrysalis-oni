using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Templates;

/// <summary>The health ramp, the font-field inheritance and the part nine-slices of docs/formats/hud.md, without data.</summary>
public class InterfaceRecordTests
{
    [Theory]
    [InlineData(0f, 0xFFFF0000u)]
    [InlineData(-1f, 0xFFFF0000u)]
    [InlineData(0.66f, 0xFFFFFF00u)]
    [InlineData(0.98f, 0xFF13A12Bu)]
    [InlineData(1f, 0xFF00FF00u)]
    [InlineData(1.5f, 0xFF00FF00u)]
    [InlineData(0.5f, 0xFFFFC100u)]
    public void The_health_ramp_is_linear_between_its_points(float fraction, uint argb) =>
        Assert.Equal(argb, HealthSettings.Default.ColourAt(fraction));

    [Fact]
    public void A_third_of_health_is_orange()
    {
        uint c = HealthSettings.Default.ColourAt(0.33f);
        Assert.Equal(0xFF, (int)(c >> 16) & 0xFF);
        Assert.InRange((int)(c >> 8) & 0xFF, 0x7E, 0x80);
        Assert.Equal(0, (int)c & 0xFF);
    }

    [Fact]
    public void Font_fields_override_only_where_flagged()
    {
        var item = new FontInfo("TSFFTahoma", 1, 0xFFFF7F00, 7, FontInfoFields.Family | FontInfoFields.Style | FontInfoFields.Shade | FontInfoFields.Size);
        var heading = new FontInfo(null, 1, 0xFF74D0FF, 10, FontInfoFields.Style | FontInfoFields.Shade | FontInfoFields.Size);
        var body = new FontInfo(null, 0, 0, 0, FontInfoFields.None);
        Assert.Equal(item, item.Apply(body));
        var styled = item.Apply(heading);
        Assert.Equal(("TSFFTahoma", 1, 0xFF74D0FFu, 10), (styled.Family, styled.Style, styled.Shade, styled.Size));
        var plain = item.Apply(new FontInfo(null, 0, 0, 0, FontInfoFields.Style));
        Assert.Equal(("TSFFTahoma", 0, 0xFFFF7F00u, 7), (plain.Family, plain.Style, plain.Shade, plain.Size));
    }

    [Fact]
    public void A_single_cell_part_has_no_nine_slice()
    {
        var cells = new PartCell[9];
        cells[4] = new PartCell(18, 1, 31, 14);
        Assert.Null(new PartSpec("PSpcps_g206_close_idle", "TXMPg206_controls_128x64", cells).Slice());
    }
}
