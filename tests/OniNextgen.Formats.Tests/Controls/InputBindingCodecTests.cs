using OniNextgen.Game.Controls;

namespace OniNextgen.Formats.Tests.Controls;

/// <summary>One stored input of <c>[controls] bind.*</c> (the ruling "Rebindable actions": <c>key:</c>, <c>mouse:</c>, <c>padbutton:</c>, <c>padaxis:</c>, empty).</summary>
public class InputBindingCodecTests
{
    [Fact]
    public void Encodes_and_decodes_every_kind()
    {
        var cases = new (InputBinding Binding, string Text)[]
        {
            (InputBinding.OfKey(87), "key:87"),
            (InputBinding.OfKey(ActionCatalog.KeyCapslock), "key:4194329"),
            (InputBinding.OfMouse(ActionCatalog.MouseRight), "mouse:2"),
            (InputBinding.OfPadButton(ActionCatalog.PadA), "padbutton:0"),
            (InputBinding.OfPadAxis(ActionCatalog.AxisTriggerRight, 1), "padaxis:5:+1"),
        };
        foreach (var (binding, text) in cases)
        {
            Assert.Equal(text, binding.Encode());
            Assert.Equal(binding, InputBinding.Decode(text));
        }
        Assert.Equal(InputBinding.OfKey(70), InputBinding.Decode("  key:70 "));
    }

    [Fact]
    public void Axis_sign_is_kept()
    {
        var up = InputBinding.OfPadAxis(ActionCatalog.AxisLeftY, -1);
        Assert.Equal("padaxis:1:-1", up.Encode());
        Assert.Equal(-1, InputBinding.Decode("padaxis:1:-1").AxisSign);
        Assert.Equal(1, InputBinding.Decode("padaxis:1:1").AxisSign);
        Assert.NotEqual(InputBinding.Decode("padaxis:1:-1"), InputBinding.Decode("padaxis:1:+1"));
        Assert.Equal(1, InputBinding.OfPadAxis(3, 7).AxisSign);    // any positive sign is +1
        Assert.Equal(0, InputBinding.OfKey(87).AxisSign);
    }

    [Fact]
    public void None_encodes_empty()
    {
        Assert.Equal("", InputBinding.None.Encode());
        Assert.Equal(InputBinding.None, InputBinding.Decode(""));
        Assert.Equal(InputBinding.None, InputBinding.Decode("   "));
        Assert.True(InputBinding.None.IsNone);
        Assert.False(InputBinding.None.IsPad);
        Assert.True(InputBinding.OfPadButton(0).IsPad);
        Assert.True(InputBinding.OfPadAxis(0, -1).IsPad);
        Assert.False(InputBinding.OfMouse(1).IsPad);
        Assert.False(InputBinding.OfKey(32).IsNone);
    }

    [Theory]
    [InlineData("w")]
    [InlineData("key")]
    [InlineData("key:")]
    [InlineData("key:W")]
    [InlineData("key:0")]
    [InlineData("key:-5")]
    [InlineData("key:87:1")]
    [InlineData("mouse:0")]
    [InlineData("joy:1")]
    [InlineData("padbutton:")]
    [InlineData("padbutton:-1")]
    [InlineData("padaxis:1")]
    [InlineData("padaxis:1:0")]
    [InlineData("padaxis:1:2")]
    [InlineData("padaxis:x:+1")]
    [InlineData("KEY:87")]
    public void Malformed_text_throws_format_exception(string text)
    {
        Assert.Throws<FormatException>(() => InputBinding.Decode(text));
    }
}
