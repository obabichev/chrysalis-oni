using System;
using Godot;
using OniNextgen.Formats.Templates;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// New Game's second step (milestone 6; spec §1 "Difficulty: chosen at New Game only, fixed for the slot"): the
/// difficulty for the slot chosen on the <see cref="SlotScreen"/> — Easy, Normal (focused) or Hard, the focused one
/// described at the right — then <see cref="Start"/>. Back returns to the slots; nothing is written before Start.
/// </summary>
public sealed partial class NewGameScreen : MenuScreen
{
    private static readonly Rect2 PanelRect = new(140, 110, 1000, 500);
    private static readonly (string Id, Difficulty Difficulty, string Label, string Body)[] Choices =
    {
        ("easy", Difficulty.Easy, "difficulty.easy", "difficulty.easy_body"),
        ("normal", Difficulty.Normal, "difficulty.normal", "difficulty.normal_body"),
        ("hard", Difficulty.Hard, "difficulty.hard", "difficulty.hard_body"),
    };

    private readonly int _slot;

    public NewGameScreen(int slot)
    {
        _slot = slot;
        for (int i = 0; i < Choices.Length; i++)
        {
            var choice = Choices[i];
            Add(new MenuButton(choice.Id, choice.Label, i), new Rect2(PanelRect.Position.X + 50, PanelRect.Position.Y + 110 + i * 62, 340, 50))
                .Pressed += () => Start?.Invoke(_slot, choice.Difficulty);
        }
        Add(new MenuButton("back", "menu.back", Choices.Length), new Rect2(PanelRect.Position.X + 50, PanelRect.End.Y - 84, 340, 46))
            .Pressed += () => Canvas?.Pop();
    }

    /// <summary>The slot and the difficulty of the new game.</summary>
    public event Action<int, Difficulty>? Start;

    public override string? InitialFocus => "normal";

    public override MenuPage BuildPage() => Page("new_game");

    public override void _Draw()
    {
        float s = UiScale;
        var panel = ToWindow(PanelRect);
        UiSkin.DrawPanel(this, panel, s);
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 26) * s, Strings.Format("difficulty.title", _slot),
            UiSkin.FontSize(30, s), UiSkin.Text, HorizontalAlignment.Center, bold: true);
        // The focused difficulty's description, line by line, at the right of the buttons.
        string? body = null;
        foreach (var choice in Choices)
            if (IsFocused(choice.Id)) body = Strings.Get(choice.Body);
        var lines = (body ?? "").Split('\n');
        for (int i = 0; i < lines.Length; i++)
            UiSkin.DrawText(this, ToWindow(new Rect2(PanelRect.Position.X + 440, PanelRect.Position.Y + 118 + i * 30, 0, 0)).Position, lines[i],
                UiSkin.FontSize(19, s), UiSkin.Accent);
        UiSkin.DrawText(this, ToWindow(new Rect2(PanelRect.Position.X + 440, PanelRect.End.Y - 76, 0, 0)).Position, Strings.Get("difficulty.note"),
            UiSkin.FontSize(16, s), UiSkin.TextDisabled);
    }
}
