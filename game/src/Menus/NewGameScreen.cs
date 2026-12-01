using System;
using Godot;
using OniNextgen.Formats.Templates;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// New Game's second step (milestone 6; spec §1 "Difficulty: chosen at New Game only, fixed for the slot"): the
/// difficulty for the slot chosen on the <see cref="SlotScreen"/> — Easy, Normal (focused) or Hard, the focused one
/// described at the right — then <see cref="Start"/>. Back returns to the slots; nothing is written before Start. A challenge
/// asks its difficulty with the same three buttons (challenge spec §4, the user's ruling), under its own title and note.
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
    private readonly string _titleKey, _noteKey;
    private readonly object? _titleArg;

    /// <param name="slot">The slot of the new game (0 for a challenge, which has none).</param>
    /// <param name="titleKey">The heading's string key, formatted with <paramref name="titleArg"/>, else the slot's number.</param>
    /// <param name="noteKey">The note under the description.</param>
    public NewGameScreen(int slot, string titleKey = "difficulty.title", object? titleArg = null, string noteKey = "difficulty.note")
    {
        _slot = slot;
        _titleKey = titleKey;
        _titleArg = titleArg;
        _noteKey = noteKey;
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
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 26) * s, Strings.Format(_titleKey, _titleArg ?? _slot),
            UiSkin.FontSize(30, s), UiSkin.Text, HorizontalAlignment.Center, bold: true);
        // The focused difficulty's description, line by line, at the right of the buttons.
        string? body = null;
        foreach (var choice in Choices)
            if (IsFocused(choice.Id)) body = Strings.Get(choice.Body);
        var lines = (body ?? "").Split('\n');
        for (int i = 0; i < lines.Length; i++)
            UiSkin.DrawText(this, ToWindow(new Rect2(PanelRect.Position.X + 440, PanelRect.Position.Y + 118 + i * 30, 0, 0)).Position, lines[i],
                UiSkin.FontSize(19, s), UiSkin.Accent);
        UiSkin.DrawText(this, ToWindow(new Rect2(PanelRect.Position.X + 440, PanelRect.End.Y - 76, 0, 0)).Position, Strings.Get(_noteKey),
            UiSkin.FontSize(16, s), UiSkin.TextDisabled);
    }
}
