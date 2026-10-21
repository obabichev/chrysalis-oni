using System;
using Godot;

namespace OniNextgen.Game;

/// <summary>
/// The death screen (spec §7.17; the ruling "Checkpoints and level flow"): shown when the level is lost (after the
/// scripts' own fade), it offers "Retry from last save point" and "Restart level"; Enter retries, R restarts.
/// </summary>
public sealed partial class DeathScreen : Control
{
    private readonly Button _retry = new() { Text = "Retry from last save point" }, _restart = new() { Text = "Restart level" };
    private Action? _onRetry, _onRestart;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        AddChild(new ColorRect { Color = new Color(0, 0, 0, 0.7f), AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore });
        var centre = new CenterContainer { AnchorRight = 1, AnchorBottom = 1 };
        AddChild(centre);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 16);
        centre.AddChild(column);
        var title = new Label { Text = "Konoko is dead", HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeFontOverride("font", UiFonts.Bold);
        title.AddThemeFontSizeOverride("font_size", 40);
        column.AddChild(title);
        foreach (var button in new[] { _retry, _restart })
        {
            button.AddThemeFontOverride("font", UiFonts.Default);
            button.AddThemeFontSizeOverride("font_size", 24);
            column.AddChild(button);
        }
        _retry.Pressed += () => Choose(_onRetry);
        _restart.Pressed += () => Choose(_onRestart);
        Hide();
    }

    /// <summary>Shows the choices; the chosen callback runs once (the screen hides).</summary>
    public void Open(Action retry, Action restart)
    {
        _onRetry = retry;
        _onRestart = restart;
        Show();
        _retry.GrabFocus();
    }

    public override void _Input(InputEvent e)
    {
        if (!Visible || e is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (key.Keycode is Key.Enter or Key.KpEnter) Choose(_onRetry);
        else if (key.Keycode == Key.R) Choose(_onRestart);
        else return;
        GetViewport().SetInputAsHandled();
    }

    private void Choose(Action? action)
    {
        if (!Visible) return;
        Hide();
        _onRetry = _onRestart = null;
        action?.Invoke();
    }
}
