using System;
using Godot;

namespace OniNextgen.Game;

/// <summary>
/// The splash screen (the ruling "Splash screens", cutscenes.md §4.7 simplified): the TXMB picture over black, keeping
/// its aspect, fading in over <see cref="FadeSeconds"/>; a key or a click after <see cref="MinSeconds"/>, or
/// <see cref="MaxSeconds"/> without one, fades it out, then <c>closed</c> runs. Real time, like every modal screen.
/// </summary>
public sealed partial class SplashScreen : Control
{
    public const double FadeSeconds = 0.5, MinSeconds = 0.5, MaxSeconds = 10;

    private readonly TextureRect _picture = new()
    {
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore,
    };
    private Action? _closed;
    private double _age;
    private bool _leaving;
    private double _leftAt;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        AddChild(new ColorRect { Color = Colors.Black, AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore });
        AddChild(_picture);
        Hide();
    }

    /// <summary>Shows <paramref name="texture"/> (null: black); <paramref name="closed"/> runs when it has faded out.</summary>
    public void Open(Texture2D? texture, Action closed)
    {
        _picture.Texture = texture;
        _closed = closed;
        _age = 0;
        _leaving = false;
        Modulate = new Color(1, 1, 1, 0);
        Show();
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        _age += delta;
        if (!_leaving && _age >= MaxSeconds) Leave();
        double alpha = _leaving ? 1 - (_age - _leftAt) / FadeSeconds : _age / FadeSeconds;
        Modulate = new Color(1, 1, 1, (float)Math.Clamp(alpha, 0, 1));
        if (_leaving && _age - _leftAt >= FadeSeconds)
        {
            Hide();
            var closed = _closed;
            _closed = null;
            closed?.Invoke();
        }
    }

    public override void _Input(InputEvent e)
    {
        if (!Visible || e is not (InputEventKey { Pressed: true, Echo: false } or InputEventMouseButton { Pressed: true } or InputEventJoypadButton { Pressed: true })) return;
        if (_age >= MinSeconds) Leave();
        GetViewport().SetInputAsHandled();
    }

    private void Leave()
    {
        if (_leaving) return;
        _leaving = true;
        _leftAt = _age;
    }
}
