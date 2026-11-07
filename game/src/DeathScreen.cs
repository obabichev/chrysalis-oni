using System;
using System.Collections.Generic;
using Godot;
using OniNextgen.Game.Localization;
using OniNextgen.Game.Menus;

namespace OniNextgen.Game;

/// <summary>
/// The death screen (spec §7.17; the ruling "Checkpoints and level flow"), in developer runs only (a story game's death brings her back,
/// mid-level saves spec §6, §7): shown when the level is lost (after the
/// scripts' own fade), it offers "Retry from last save point" and "Restart level" (and "Quit to main menu" in Play from
/// the menus, milestone 6); Enter retries, R restarts.
/// Milestone 6: drawn from our own skin (<see cref="UiSkin"/>, PT Sans) with our own text (<see cref="Strings"/>),
/// centred in the 1280 × 720 safe area at any window size; the arrow keys or the D-pad move the focus, Enter, Space or
/// the pad's A choose it, the mouse focuses and clicks.
/// </summary>
public sealed partial class DeathScreen : Control
{
    private const float PanelWidth = 600, ButtonWidth = 480, ButtonHeight = 46, ButtonGap = 14, TitleHeight = 96;

    private readonly List<(string Key, Action Choose)> _choices = new();
    private readonly List<Rect2> _buttons = new();
    private int _focus;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        Strings.Changed += QueueRedraw;
        Resized += QueueRedraw;
        Hide();
    }

    public override void _ExitTree() => Strings.Changed -= QueueRedraw;

    /// <summary>Shows the choices (<paramref name="quit"/>: "Quit to main menu" too); the chosen callback runs once (the screen hides).</summary>
    public void Open(Action retry, Action restart, Action? quit = null)
    {
        _choices.Clear();
        foreach (string key in DeathChoices.Keys(quit is not null))
            _choices.Add((key, key switch { DeathChoices.Retry => retry, DeathChoices.Restart => restart, _ => quit! }));
        _focus = 0;
        Show();
        QueueRedraw();
    }

    public override void _Draw()
    {
        float scale = UiSkin.ScaleFor(Size);
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0, 0.62f));
        float height = TitleHeight + _choices.Count * (ButtonHeight + ButtonGap) + 30;
        var panel = new Rect2((Size - new Vector2(PanelWidth, height) * scale) / 2, new Vector2(PanelWidth, height) * scale);
        UiSkin.DrawPanel(this, panel, scale);
        UiSkin.DrawText(this, new Vector2(panel.Position.X + panel.Size.X / 2, panel.Position.Y + 30 * scale), Strings.Get("death.title"),
            UiSkin.FontSize(32, scale), UiSkin.Text, HorizontalAlignment.Center, bold: true);
        _buttons.Clear();
        for (int i = 0; i < _choices.Count; i++)
        {
            var at = panel.Position + new Vector2((PanelWidth - ButtonWidth) / 2, TitleHeight + i * (ButtonHeight + ButtonGap)) * scale;
            var rect = new Rect2(at, new Vector2(ButtonWidth, ButtonHeight) * scale);
            _buttons.Add(rect);
            UiSkin.DrawButton(this, rect, Strings.Get(_choices[i].Key), i == _focus ? UiSkin.ButtonLook.Focused : UiSkin.ButtonLook.Normal, scale);
        }
    }

    public override void _Input(InputEvent e)
    {
        if (!Visible || _choices.Count == 0) return;
        if (e.IsActionPressed("ui_up", allowEcho: true)) Move(-1);
        else if (e.IsActionPressed("ui_down", allowEcho: true)) Move(1);
        else if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.R }) Choose(DeathChoices.RestartIndex(_choices.ConvertAll(c => c.Key)));
        else if (e.IsActionPressed("ui_accept")) Choose(_focus);
        else return;
        GetViewport().SetInputAsHandled();
    }

    public override void _GuiInput(InputEvent e)
    {
        int over = e is InputEventMouse mouse ? _buttons.FindIndex(r => r.HasPoint(mouse.Position)) : -1;
        if (over < 0) return;
        if (e is InputEventMouseMotion && over != _focus)
        {
            _focus = over;
            UiSounds.Focus();
            QueueRedraw();
        }
        else if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            Choose(over);
        }
    }

    private void Move(int step)
    {
        _focus = (_focus + step + _choices.Count) % _choices.Count;
        UiSounds.Focus();
        QueueRedraw();
    }

    private void Choose(int index)
    {
        if (!Visible || index < 0 || index >= _choices.Count) return;
        var action = _choices[index].Choose;
        Hide();
        _choices.Clear();
        UiSounds.Accept();
        action();
    }
}
