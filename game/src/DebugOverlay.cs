using System;
using System.Linq;
using Godot;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;

namespace OniNextgen.Game;

public partial class DebugOverlay : MarginContainer
{
    /// <summary>The free camera's keys, left out while the play camera is the view.</summary>
    private const string FreeCameraHelp = "hold RMB look · WASD move · Q/E down/up · Shift fast · wheel speed\n";

    private const string HelpText =
        "Esc levels · F1 moves (play) · Shift+F2 this help · F2 wireframe · F3 material mode · F12 screenshot · 1-4 bookmark · Shift+1-4 save bookmark\n" +
        "F4 characters on/off · F5 labels (free view) · F6 start only · F7 character lighting · F9 collision · Shift+F9 nav grid\n" +
        "Play: WASD move (camera-relative; with a target in front: toward/around/away from it) · F punch · right click kick\n" +
        "left click fire (punch when unarmed) · middle click fire2 · R reload · Q pick up, else holster/draw · E drop\n" +
        "B lay out every weapon (full, two spares each) in front of her; again replaces the row\n" +
        "mouse look (aims) · wheel zoom · Shift/C crouch (in the air: flip) · double-tap W or Caps Lock sprint · Alt walk · Space jump · F5 respawn · F8 free camera\n" +
        "Ctrl use (console, talk, door) · Tab hypo · O objective · Esc/Enter skip a cutscene · ` script console · L character labels\n" +
        "F11 AI debug (vision cones, noise rings, alert · state · contact · clock) · Shift+F3 fog original/modern/off · Ctrl+F3 draw distance ×1/×2/×4\n" +
        "Sparring: G spawn a partner · [ ] partner class · P passive · −/= aggression · X clear · F10 settings panel";

    private readonly Label _stats = new();
    private readonly Label _help = new() { Text = FreeCameraHelp + HelpText };
    private double _sinceUpdate;
    private string _data = "";
    private string _level = "no level loaded";
    private string _mode = MaterialMode.Normal.ToString();
    private string _characters = "";

    public FreeCamera? Camera { get; set; }

    /// <summary>Play's camera: while it is the current view the camera line shows it, and the free camera's speed is left out.</summary>
    public PlayCamera? PlayCamera { get; set; }

    /// <summary>The Play line (movement state, animation, floor, speed), or null when not playing.</summary>
    public Func<string?>? PlayStatus { get; set; }

    /// <summary>The level scripts' line (tick, tasks, errors, stubs, the last dprint), or null when not playing.</summary>
    public Func<string?>? ScriptStatus { get; set; }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("margin_left", 12);
        AddThemeConstantOverride("margin_top", 8);
        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddChild(_stats);
        box.AddChild(_help);
        AddChild(box);
    }

    public void SetData(string folder, DataEdition edition) => _data = $"{edition}: {folder}";

    public void SetLevel(Level level, long loadMs) =>
        _level = $"level {level.Number} '{level.Name}' · loaded in {loadMs} ms · {level.Geometry.TriangleCount:N0} triangles · " +
                 $"{level.Textures.Count(t => t is null)} missing textures · {level.Issues.Count} issues";

    public void SetMode(MaterialMode mode) => _mode = mode.ToString();

    public void SetCharacters(string summary) => _characters = summary;

    public void ToggleHelp() => _help.Visible = !_help.Visible;

    /// <summary>Shows or folds the key help (a game from the menus starts folded: Shift+F2 opens it, the tools being on by default).</summary>
    public void SetHelpVisible(bool visible) => _help.Visible = visible;

    public override void _Process(double delta)
    {
        _sinceUpdate += delta;
        if (_sinceUpdate < 0.25) return;
        _sinceUpdate = 0;
        // In Play her speed is on the play line; the free camera's speed would read as a second, contradicting one.
        bool playView = PlayCamera is { Current: true };
        var position = playView ? PlayCamera!.View.GlobalPosition : Camera?.GlobalPosition ?? Vector3.Zero;
        string speed = playView ? "" : $"speed {Camera?.Speed ?? 0:0.0} m/s · ";
        _help.Text = (playView ? "" : FreeCameraHelp) + HelpText;
        _stats.Text =
            $"{Performance.GetMonitor(Performance.Monitor.TimeFps):0} FPS · " +
            $"{Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame):N0} primitives · " +
            $"{Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame):N0} draw calls · " +
            $"{speed}mode {_mode}\n" +
            $"{(playView ? "play camera" : "camera")} {position.X:0.0} {position.Y:0.0} {position.Z:0.0}\n{_level}\n" +
            (_characters.Length > 0 ? _characters + "\n" : "") +
            (PlayStatus?.Invoke() is { Length: > 0 } play ? play + "\n" : "") +
            (ScriptStatus?.Invoke() is { Length: > 0 } scripts ? scripts + "\n" : "") + _data;
    }
}
