using OniNextgen.Formats.Templates;
using OniNextgen.Simulation.Presentation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The blob under a character by its height above the floor (characters.md "Shadow").</summary>
public class CharacterShadowTests
{
    private static readonly OnccShadow Data = new(1, 12, 8, 6, 4.5f, 3, 48, 48);

    [Fact]
    public void On_the_floor_it_has_the_full_size_and_alpha()
    {
        var s = CharacterShadow.At(Data, 0);
        Assert.Equal((6f, 48 / 255f), (s!.Value.Size, s.Value.Alpha));
    }

    [Fact]
    public void It_shrinks_to_the_fade_size_at_the_fade_height_keeping_the_fade_alpha()
    {
        var mid = CharacterShadow.At(Data, 4)!.Value;
        Assert.Equal((5.25f, 48 / 255f), (mid.Size, mid.Alpha));
        var fade = CharacterShadow.At(Data, 8)!.Value;
        Assert.Equal((4.5f, 48 / 255f), (fade.Size, fade.Alpha));
    }

    [Fact]
    public void Above_the_fade_height_it_fades_out_toward_the_minimum_size()
    {
        var s = CharacterShadow.At(Data, 10)!.Value;
        Assert.Equal(3.75f, s.Size);
        Assert.Equal(24 / 255f, s.Alpha, 5);
    }

    [Theory]
    [InlineData(12)]
    [InlineData(40)]
    public void At_the_maximum_height_and_above_there_is_none(float height) => Assert.Null(CharacterShadow.At(Data, height));

    [Fact]
    public void A_character_below_the_floor_point_counts_as_on_it() =>
        Assert.Equal(CharacterShadow.At(Data, 0), CharacterShadow.At(Data, -2));

    [Fact]
    public void A_class_without_a_texture_or_heights_has_none()
    {
        Assert.Null(CharacterShadow.At(Data with { Texture = 0 }, 0));
        Assert.Null(CharacterShadow.At(OnccShadow.None, 0));
    }
}
