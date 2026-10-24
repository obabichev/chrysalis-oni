using System.Numerics;
using OniNextgen.Game.Menus;

namespace OniNextgen.Formats.Tests.Menus;

/// <summary>The 1280 × 720 safe area fitted into the four window shapes of spec §4 (and a tiny one).</summary>
public class MenuLayoutTests
{
    [Fact]
    public void Sixteen_by_nine_scales_exactly()
    {
        Assert.Equal((1.5f, Vector2.Zero), MenuLayout.Fit(new Vector2(1920, 1080)));
        Assert.Equal((1f, Vector2.Zero), MenuLayout.Fit(new Vector2(1280, 720)));
    }

    [Fact]
    public void Four_by_three_centres_vertically()
    {
        var (scale, offset) = MenuLayout.Fit(new Vector2(1024, 768));
        Assert.Equal(0.8f, scale, 5);
        Assert.Equal(0, offset.X, 3);
        Assert.Equal(96, offset.Y, 3);
    }

    [Fact]
    public void Ultrawide_centres_horizontally()
    {
        Assert.Equal((1.5f, new Vector2(320, 0)), MenuLayout.Fit(new Vector2(2560, 1080)));
    }

    [Fact]
    public void Tiny_windows_clamp_to_min_scale()
    {
        var (scale, offset) = MenuLayout.Fit(new Vector2(320, 200));
        Assert.Equal(MenuLayout.MinScale, scale);
        Assert.Equal(new Vector2((320 - 640) / 2f, (200 - 360) / 2f), offset);   // the safe area overhangs, centred
    }

    [Fact]
    public void ToVirtual_maps_a_click_after_a_resize()
    {
        var click = new Vector2(400, 300);
        var before = MenuLayout.ToVirtual(click, new Vector2(1280, 720));
        var after = MenuLayout.ToVirtual(click, new Vector2(2560, 1080));
        Assert.Equal(click, before);
        Assert.Equal(new Vector2(80f / 1.5f, 200), after);
        Assert.NotEqual(before, after);
        foreach (var window in new[] { new Vector2(1280, 720), new Vector2(1920, 1080), new Vector2(1024, 768), new Vector2(2560, 1080) })
        {
            var centre = MenuLayout.ToVirtual(window / 2, window);
            Assert.Equal(640, centre.X, 3);
            Assert.Equal(360, centre.Y, 3);
            Assert.Equal(window / 2, MenuLayout.ToWindow(new Vector2(640, 360), window));
        }
    }
}
