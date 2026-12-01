using System;
using Godot;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The main menu (milestone 6, spec §3.2): Continue (on top and focused when there is something to continue — the
/// modern convention), New Game, Chapter Select, Movies, Training Room, Challenges, Settings, Quit, in a panel at the left of the safe area
/// under our title and tagline, with the data set named at the bottom right and the build's version label at the bottom left (demo D1) above the disclaimer (the name Chrysalis, D8). Back never closes it. Continue,
/// Chapter Select, Movies, Training Room and Settings stay disabled until enabled (<see cref="SetAvailable"/>). The original save points' Load went with
/// them (mid-level saves spec §7).
/// </summary>
public sealed partial class MainMenu : MenuScreen
{
    private static readonly Rect2 PanelRect = new(72, 168, 440, 470);
    private const float ButtonX = 102, ButtonTop = 196, ButtonStep = 54, ButtonWidth = 380, ButtonHeight = 46;

    private readonly string _dataKey, _version;
    private string? _continueSummary;

    /// <param name="dataKey">The string key naming the data set (<c>menu.main.data_ae</c> or <c>menu.main.data_vanilla</c>).</param>
    /// <param name="version">The build's version label (<see cref="VersionLabel"/>).</param>
    public MainMenu(string dataKey, string version)
    {
        _dataKey = dataKey;
        _version = version;
        Button("continue", "menu.main.continue", 0, () => ContinueChosen?.Invoke(), enabled: false);
        Button("new_game", "menu.main.new_game", 1, () => NewGameChosen?.Invoke());
        Button("chapter", "menu.main.chapter", 2, () => ChapterChosen?.Invoke(), enabled: false);
        Button("movies", "menu.main.movies", 3, () => MoviesChosen?.Invoke(), enabled: false);
        Button("training", "menu.main.training", 4, () => TrainingChosen?.Invoke(), enabled: false);
        Button("challenges", "menu.main.challenges", 5, () => ChallengesChosen?.Invoke());
        Button("settings", "menu.main.settings", 6, () => SettingsChosen?.Invoke(), enabled: false);
        Button("quit", "menu.main.quit", 7, () => QuitChosen?.Invoke());
    }

    public event Action? NewGameChosen, ContinueChosen, ChapterChosen, MoviesChosen, TrainingChosen, ChallengesChosen, SettingsChosen, QuitChosen;

    /// <summary>Enables Continue (with its one-line summary under the panel), Chapter Select and Movies.</summary>
    public void SetAvailable(bool canContinue, string? continueSummary, bool canChapter, bool hasMovies)
    {
        _continueSummary = canContinue ? continueSummary : null;
        SetItemEnabled("continue", canContinue);
        SetItemEnabled("chapter", canChapter);
        SetItemEnabled("movies", hasMovies);
    }

    public override MenuPage BuildPage() => Page("main", backCloses: false);

    public override void _Draw()
    {
        float s = UiScale;
        UiSkin.DrawText(this, ToWindow(new Rect2(76, 54, 0, 0)).Position, Strings.Get("menu.main.title"), UiSkin.FontSize(60, s), UiSkin.Text, bold: true);
        UiSkin.DrawText(this, ToWindow(new Rect2(80, 124, 0, 0)).Position, Strings.Get("menu.main.tagline"), UiSkin.FontSize(18, s), UiSkin.Accent);
        UiSkin.DrawPanel(this, ToWindow(PanelRect), s);
        if (_continueSummary is not null)
            UiSkin.DrawText(this, ToWindow(new Rect2(ButtonX, PanelRect.End.Y + 14, 0, 0)).Position, _continueSummary, UiSkin.FontSize(16, s), UiSkin.Accent);
        UiSkin.DrawText(this, ToWindow(new Rect2(MenuLayout.Width - 48, MenuLayout.Height - 44, 0, 0)).Position, Strings.Get(_dataKey),
            UiSkin.FontSize(15, s), UiSkin.TextDisabled, HorizontalAlignment.Right);
        UiSkin.DrawText(this, ToWindow(new Rect2(48, MenuLayout.Height - 44, 0, 0)).Position, _version, UiSkin.FontSize(15, s), UiSkin.TextDisabled);
        UiSkin.DrawText(this, ToWindow(new Rect2(48, MenuLayout.Height - 22, 0, 0)).Position, Strings.Get("menu.main.disclaimer"), UiSkin.FontSize(12, s), UiSkin.TextDisabled);
    }

    private void Button(string id, string labelKey, int row, Action pressed, bool enabled = true)
    {
        var button = Add(new MenuButton(id, labelKey, row), new Rect2(ButtonX, ButtonTop + row * ButtonStep, ButtonWidth, ButtonHeight));
        button.SetEnabled(id, enabled);
        button.Pressed += pressed;
    }
}
