using System;
using System.Collections.Generic;
using Godot;
using OniNextgen.Simulation;

namespace OniNextgen.Game;

/// <summary>
/// The script console (spec §3.1 Debug; the ruling "Other keys"): backquote in Play opens a line at the bottom of the
/// screen; Enter runs it as one line of BSL in the level world (<see cref="Scripting.ScriptEngine.Execute"/>, the same
/// path as <c>--exec</c>: a new task that runs until it blocks) and shows <c>ok</c> or the error; Up and Down walk
/// through the lines typed before; backquote or Esc close it. The world keeps running while it is open, without the
/// player's keys.
/// </summary>
public sealed partial class ScriptConsole : Control
{
    /// <summary>How many lines of output stay on screen.</summary>
    public const int OutputLines = 8;

    private readonly LineEdit _line = new() { PlaceholderText = "BSL, e.g. chr_set_health 0 200 — Enter runs, ` or Esc closes" };
    private readonly Label _output = new() { VerticalAlignment = VerticalAlignment.Bottom };
    private readonly List<string> _history = new(), _shown = new();
    private int _historyAt;

    /// <summary>The level world the lines run in (null: nothing runs).</summary>
    public Func<LevelWorld?> World { get; set; } = () => null;

    /// <summary>Raised when the console opens or closes.</summary>
    public event Action? Toggled;

    public override void _Ready()
    {
        AnchorLeft = 0;
        AnchorRight = 1;
        AnchorTop = 1;
        AnchorBottom = 1;
        OffsetTop = -220;
        MouseFilter = MouseFilterEnum.Stop;
        AddChild(new ColorRect { Color = new Color(0, 0, 0, 0.75f), AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore });
        var column = new VBoxContainer { AnchorRight = 1, AnchorBottom = 1, OffsetLeft = 12, OffsetRight = -12, OffsetTop = 8, OffsetBottom = -8 };
        AddChild(column);
        _output.SizeFlagsVertical = SizeFlags.ExpandFill;
        _output.AddThemeFontOverride("font", UiFonts.Default);
        _output.AddThemeFontSizeOverride("font_size", 16);
        _line.AddThemeFontOverride("font", UiFonts.Default);
        _line.AddThemeFontSizeOverride("font_size", 18);
        column.AddChild(_output);
        column.AddChild(_line);
        _line.TextSubmitted += Run;
        Hide();
    }

    public void Open()
    {
        if (Visible) return;
        Show();
        _historyAt = _history.Count;
        _line.Clear();
        _line.GrabFocus();
        Toggled?.Invoke();
    }

    public void Close()
    {
        if (!Visible) return;
        _line.ReleaseFocus();
        Hide();
        Toggled?.Invoke();
    }

    public override void _Input(InputEvent e)
    {
        if (!Visible || e is not InputEventKey { Pressed: true } key) return;
        if (key.PhysicalKeycode is Key.Quoteleft or Key.Escape) Close();
        else if (key.Keycode == Key.Up && _history.Count > 0) Recall(_historyAt - 1);
        else if (key.Keycode == Key.Down && _history.Count > 0) Recall(_historyAt + 1);
        else return;
        GetViewport().SetInputAsHandled();
    }

    private void Recall(int index)
    {
        _historyAt = Math.Clamp(index, 0, _history.Count);
        _line.Text = _historyAt < _history.Count ? _history[_historyAt] : "";
        _line.CaretColumn = _line.Text.Length;
    }

    private void Run(string line)
    {
        line = line.Trim();
        _line.Clear();
        if (line.Length == 0) return;
        _history.Add(line);
        _historyAt = _history.Count;
        string result;
        if (World() is not { } world) result = "no level is playing";
        else if (!world.Options.Scripts) result = "scripts are off (--no-scripts)";
        else
        {
            var (ok, error) = world.Scripts.Execute(line);
            result = ok ? "ok" : $"error: {error}";
        }
        GD.Print($"console tick {World()?.Tick ?? 0}: {line}: {result}");
        AddOutput($"> {line}");
        AddOutput(result);
    }

    private void AddOutput(string text)
    {
        _shown.Add(text);
        if (_shown.Count > OutputLines) _shown.RemoveAt(0);
        _output.Text = string.Join("\n", _shown);
    }
}
