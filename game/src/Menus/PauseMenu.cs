using System;
using Godot;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The pause menu (milestone 6, the ruling "Pause, Esc and Start"): over the frozen, dimmed game, a centred panel with
/// Resume, Restart from last save point, Objectives, Controls (the help page), Settings (disabled until Task 7) and Quit
/// to main menu. Back (Esc, the pad's B) resumes: the page closes the menu.
/// </summary>
public sealed partial class PauseMenu : MenuScreen
{
    private const float Width = 460, ButtonWidth = 380, ButtonHeight = 46, Step = 56, Top = 96;
    private static readonly string[] Ids = { "resume", "restart", "objectives", "help", "settings", "quit" };

    public PauseMenu()
    {
        var origin = new Vector2((MenuLayout.Width - Width) / 2, PanelTop);
        for (int i = 0; i < Ids.Length; i++)
        {
            string id = Ids[i];
            var button = Add(new MenuButton(id, "pause." + id, i),
                new Rect2(origin + new Vector2((Width - ButtonWidth) / 2, Top + i * Step), new Vector2(ButtonWidth, ButtonHeight)));
            button.Pressed += () => Chosen(id);
        }
        WidgetOf("settings")!.SetEnabled("settings", false);
    }

    private static float PanelHeight => Top + Ids.Length * Step + 30;

    private static float PanelTop => (MenuLayout.Height - PanelHeight) / 2;

    public event Action? Resume, RestartFromSave, Objectives, Help, Settings, QuitToMenu;

    public override bool ShowsBackground => false;

    public override MenuPage BuildPage() => Page("pause");

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0.01f, 0.03f, 0.66f));
        var panel = ToWindow(new Rect2((MenuLayout.Width - Width) / 2, PanelTop, Width, PanelHeight));
        UiSkin.DrawPanel(this, panel, UiScale);
        UiSkin.DrawText(this, panel.Position + new Vector2(Width / 2, 28) * UiScale, Strings.Get("pause.title"), UiSkin.FontSize(32, UiScale),
            UiSkin.Text, HorizontalAlignment.Center, bold: true);
    }

    private void Chosen(string id)
    {
        var handler = id switch
        {
            "resume" => Resume,
            "restart" => RestartFromSave,
            "objectives" => Objectives,
            "help" => Help,
            "settings" => Settings,
            _ => QuitToMenu,
        };
        handler?.Invoke();
    }
}
