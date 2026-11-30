using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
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
        Assert.Equal("chapter", MenuScreenIds.Name(MenuScreenId.Chapter));
        Assert.Equal("challenges", MenuScreenIds.Name(MenuScreenId.Challenges));
        Assert.Equal("challenge-results", MenuScreenIds.Name(MenuScreenId.ChallengeResults));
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

    [Fact]
    public void Every_screen_id_has_a_menu_name_used_by_the_shots_script()
    {
        // scripts/menu-shots.sh photographs every --menu name (each settings tab) and the death screen; a new screen id
        // without a picture fails here.
        string script = File.ReadAllText(RepoPath("scripts", "menu-shots.sh"));
        var match = Regex.Match(script, "^ALL_SCREENS=\"([a-z -]+)\"$", RegexOptions.Multiline);
        Assert.True(match.Success, "menu-shots.sh has no ALL_SCREENS=\"…\" line");
        var listed = match.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var names = new List<string> { "death" };
        foreach (var id in Enum.GetValues<MenuScreenId>())
            if (id == MenuScreenId.Settings)
                names.AddRange(MenuScreenIds.SettingsTabs.Select((_, tab) => MenuScreenIds.Name(id, tab)));
            else names.Add(MenuScreenIds.Name(id));
        Assert.Equal(Array.Empty<string>(), names.Where(n => !listed.Contains(n)).ToArray());   // a screen without a picture
        Assert.Equal(Array.Empty<string>(), listed.Where(n => !names.Contains(n)).ToArray());   // a picture of no screen
        Assert.Equal("loading", MenuScreenIds.Name(MenuScreenId.Loading));
    }

    private static string RepoPath(params string[] parts) =>
        Path.GetFullPath(Path.Combine(new[] { Here(), "..", "..", ".." }.Concat(parts).ToArray()));

    private static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
}
