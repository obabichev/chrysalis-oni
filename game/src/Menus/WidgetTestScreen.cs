using Godot;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// Every widget on one page (<c>--menu=test</c>; <c>--menu=test-confirm</c> with its confirmation dialog open): a
/// developer screen for checking the skin, the layout at any window shape and the inputs. Not reachable from the menus.
/// </summary>
public sealed partial class WidgetTestScreen : MenuScreen
{
    private static readonly Rect2 PanelRect = new(140, 40, 1000, 640);

    public WidgetTestScreen()
    {
        float x = 240, w = 800;
        Add(new MenuButton("button", "menu.test.button", 0), new Rect2(x, 120, 380, 46));
        Add(new MenuButton("disabled", "menu.test.disabled", 0, 1), new Rect2(x + 420, 120, 380, 46)).SetEnabled("disabled", false);
        Add(new Slider("slider", "menu.test.slider", 1, 0, 1, 0.05f, 0.8f), new Rect2(x, 186, w, 40));
        Add(new Toggle("toggle", "menu.test.toggle", 2, true), new Rect2(x, 232, w, 40));
        Add(new Choice("choice", "menu.test.choice", 3, new[] { "menu.test.option_a", "menu.test.option_b", "menu.test.option_c" }, 1),
            new Rect2(x, 278, w, 40));
        Add(new KeyBindRow("keys", "menu.test.keys", 4, new[] { "Space", "", "A" }), new Rect2(x, 324, w, 40));
        var list = Add(new MenuList("row", 5, 4), new Rect2(x, 384, w, 176));
        list.Rows = new (string, string?, bool)[]
        {
            ("1", "Easy", true), ("2", "Normal", true), ("3", null, false), ("4", "Hard", true), ("5", "—", true), ("6", "…", true),
        };
        Add(new MenuButton("ask", "menu.test.ask", 20), new Rect2(x + 210, 584, 380, 46)).Pressed += () =>
            Canvas?.Push(Confirm.Ask("menu.test.confirm_title", "menu.test.confirm_body", () => GD.Print("menu test: yes"), () => GD.Print("menu test: no")));
    }

    public override MenuPage BuildPage() => Page("test");

    public override void _Draw()
    {
        var panel = ToWindow(PanelRect);
        UiSkin.DrawPanel(this, panel, UiScale);
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 22) * UiScale, Strings.Get("menu.test.title"),
            UiSkin.FontSize(30, UiScale), UiSkin.Text, HorizontalAlignment.Center, bold: true);
    }
}
