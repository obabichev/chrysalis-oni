using OniNextgen.Game;

namespace OniNextgen.Formats.Tests.Viewer;

/// <summary>R-OniFont: the system Tahoma check (with fake lookup results) and the bitmap fallback.</summary>
public class FontChoiceTests
{
    [Theory]
    [InlineData("/System/Library/Fonts/Supplemental/Tahoma.ttf", true)]
    [InlineData(@"C:\Windows\Fonts\tahoma.ttf", true)]
    [InlineData("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf", false)]   // fontconfig's substitute on Linux
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_a_real_tahoma_file_counts(string? lookup, bool tahoma) => Assert.Equal(tahoma, FontChoice.IsTahoma(lookup));

    [Fact]
    public void The_bitmap_font_draws_without_tahoma_or_when_chosen_if_the_data_has_one()
    {
        Assert.False(FontChoice.UsesBitmap(classic: false, systemTahoma: true, bitmapFonts: 15));
        Assert.True(FontChoice.UsesBitmap(classic: false, systemTahoma: FontChoice.IsTahoma("/usr/share/fonts/DejaVuSans.ttf"), bitmapFonts: 15));
        Assert.True(FontChoice.UsesBitmap(classic: true, systemTahoma: true, bitmapFonts: 15));
        Assert.False(FontChoice.UsesBitmap(classic: true, systemTahoma: false, bitmapFonts: 0));
    }
}
