using OniNextgen.Game.Menus;

namespace OniNextgen.Formats.Tests.Menus;

/// <summary>The <c>--menu=SCREEN</c> names.</summary>
public class MenuScreenIdTests
{
    [Fact]
    public void Every_screen_name_round_trips()
    {
        foreach (var id in Enum.GetValues<MenuScreenId>())
        {
            string name = MenuScreenIds.Name(id);
            Assert.True(MenuScreenIds.TryParse(name, out var parsed, out int tab), name);
            Assert.Equal(id, parsed);
            Assert.Equal(0, tab);
        }
        Assert.Equal("confirm-delete", MenuScreenIds.Name(MenuScreenId.Confirm));
        Assert.Equal("new-game", MenuScreenIds.Name(MenuScreenId.NewGame));
    }

    [Theory]
    [InlineData("settings-controls", 0)]
    [InlineData("settings-audio", 1)]
    [InlineData("settings-gameplay", 2)]
    [InlineData("settings-video", 3)]
    public void Settings_tab_names_select_the_tab(string name, int expected)
    {
        Assert.True(MenuScreenIds.TryParse(name, out var id, out int tab));
        Assert.Equal(MenuScreenId.Settings, id);
        Assert.Equal(expected, tab);
        Assert.Equal(name, MenuScreenIds.Name(MenuScreenId.Settings, tab));
    }

    [Theory]
    [InlineData("")]
    [InlineData("settings")]
    [InlineData("settings-sound")]
    [InlineData("Main")]
    [InlineData("pause ")]
    public void Unknown_name_is_rejected(string name) => Assert.False(MenuScreenIds.TryParse(name, out _, out _));
}
