using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The pause menu (milestone 6, the ruling "Pause, Esc and Start"): over the frozen, dimmed game, a centred panel with
/// Resume, Restart from last autosave (with how long ago that autosave was taken), Earlier autosave (Main disables them with nothing to go back to), Objectives, the pages (Items, Weapons, Diary, Moves and Help: <see cref="PauseTabsScreen"/>),
/// Settings (disabled until Task 7) and Quit to main menu. Back (Esc, the pad's B) resumes: the page closes the menu; the pad's Start, which opened it, resumes too
/// (the modern convention; the final review). A challenge's pause menu (<see cref="ChallengeIds"/>) has Restart (the challenge
/// again) and none of the saves, objectives or pages of a story.
/// </summary>
public sealed partial class PauseMenu : MenuScreen
{
    private const float Width = 460, ButtonWidth = 380, ButtonHeight = 46, Step = 54, Top = 84;
    private static readonly string[] StoryIds = { "resume", "restart", "earlier", "objectives", "items", "weapons", "diary", "moves", "help", "settings", "quit" };

    /// <summary>A challenge's pause menu (challenge spec §4): no saves to go back to, so Restart starts the challenge again; no objectives, items or diary.</summary>
    public static readonly string[] ChallengeIds = { "resume", "restart_challenge", "moves", "help", "settings", "quit" };

    private readonly string[] _ids;

    /// <param name="ids">The items in order (<see cref="ChallengeIds"/>), or null for a story game's.</param>
    public PauseMenu(IReadOnlyList<string>? ids = null)
    {
        _ids = (ids ?? StoryIds).ToArray();
        var origin = new Vector2((MenuLayout.Width - Width) / 2, PanelTop);
        for (int i = 0; i < _ids.Length; i++)
        {
            string id = _ids[i];
            var button = Add(new MenuButton(id, "pause." + id, i),
                new Rect2(origin + new Vector2((Width - ButtonWidth) / 2, Top + i * Step), new Vector2(ButtonWidth, ButtonHeight)));
            button.Pressed += () => Chosen(id);
        }
        WidgetOf("settings")!.SetEnabled("settings", false);
    }

    private float PanelHeight => Top + _ids.Length * Step + 30;

    private float PanelTop => (MenuLayout.Height - PanelHeight) / 2;

    /// <summary>How long ago the autosave Restart goes back to was taken ("2 min ago", <see cref="Saves.SaveAge"/>), shown at the button's right end; null: nothing.</summary>
    public void SetRestartAge(string? age)
    {
        if (WidgetOf("restart") is MenuButton restart) restart.Detail = age;
    }

    public event Action? Resume, RestartFromAutosave, RestartChallenge, Earlier, Objectives, Help, Settings, QuitToMenu, Items, Weapons, Diary, Moves;

    public override bool ShowsBackground => false;

    public override MenuPage BuildPage() => Page("pause");

    /// <summary>The pad's Start (the fixed <see cref="PlayInput.Pause"/>; Esc is the menus' Back) while this menu is on top: resume.</summary>
    public override void _UnhandledInput(InputEvent e)
    {
        if (e is not InputEventJoypadButton || !e.IsActionPressed(PlayInput.Pause) || Canvas?.Top != this) return;
        GetViewport().SetInputAsHandled();
        UiSounds.Back();
        Resume?.Invoke();
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0.01f, 0.03f, 0.66f));
        var panel = ToWindow(new Rect2((MenuLayout.Width - Width) / 2, PanelTop, Width, PanelHeight));
        UiSkin.DrawPanel(this, panel, UiScale);
        UiSkin.DrawText(this, panel.Position + new Vector2(Width / 2, 22) * UiScale, Strings.Get("pause.title"), UiSkin.FontSize(32, UiScale),
            UiSkin.Text, HorizontalAlignment.Center, bold: true);
    }

    private void Chosen(string id)
    {
        var handler = id switch
        {
            "resume" => Resume,
            "restart" => RestartFromAutosave,
            "restart_challenge" => RestartChallenge,
            "earlier" => Earlier,
            "objectives" => Objectives,
            "items" => Items,
            "weapons" => Weapons,
            "diary" => Diary,
            "moves" => Moves,
            "help" => Help,
            "settings" => Settings,
            _ => QuitToMenu,
        };
        handler?.Invoke();
    }
}
