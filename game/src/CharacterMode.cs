using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniTexture = OniNextgen.Formats.Domain.Texture;
using OniAnimation = OniNextgen.Formats.Domain.Animation;

namespace OniNextgen.Game;

/// <summary>
/// The Characters mode (spec §3.4): a stage with a floor grid and an orbit camera, the class list, the class's animations
/// with a text filter, playback controls and an info overlay. Overlays play on top of the class's idle.
/// Keys: Space play/pause, Left/Right step a frame, L lighting, Esc back to the start screen.
/// </summary>
public partial class CharacterMode : Node3D
{
    private readonly Playback _playback = new();
    private readonly Dictionary<OniTexture, ImageTexture> _textures = new();
    private readonly List<AnimationSetEntry> _listed = new();
    private OrbitCamera _camera = null!;
    private MeshInstance3D _grid = null!;
    private CanvasLayer _ui = null!;
    private Label _info = null!;
    private ItemList _classes = null!;
    private ItemList _animations = null!;
    private LineEdit _filter = null!;
    private Button _play = null!;
    private HSlider _speed = null!;
    private Label _speedLabel = null!;
    private CheckBox _loop = null!;
    private CheckBox _rootMotion = null!;
    private CheckBox _lit = null!;
    private GameData? _data;
    private IReadOnlyList<CharacterClassEntry> _catalog = Array.Empty<CharacterClassEntry>();
    private LevelFiles? _files;
    private BuiltCharacter? _built;
    private OniAnimation? _animation;
    private bool _loading;

    /// <summary>Esc was pressed: the start screen should come back.</summary>
    public event Action? ExitRequested;

    public IReadOnlyList<CharacterClassEntry> Catalog => _catalog;
    public BuiltCharacter? Current => _built;

    public override void _Ready()
    {
        _grid = FloorGrid();
        AddChild(_grid);
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-50, 30, 0), LightEnergy = 1.1f });
        _camera = new OrbitCamera();
        AddChild(_camera);
        _ui = new CanvasLayer { Visible = false };
        AddChild(_ui);
        BuildUi();
        Visible = false;
    }

    /// <summary>Shows the mode and lists the classes of <paramref name="data"/> (read on a background thread).</summary>
    public async Task OpenAsync(GameData data)
    {
        Visible = true;
        _ui.Visible = true;
        _camera.Current = true;
        if (ReferenceEquals(data, _data) && _catalog.Count > 0) return;
        _data = data;
        _info.Text = "Reading character classes…";
        try
        {
            _catalog = await Task.Run(() => CharacterCatalog.List(data));
        }
        catch (Exception ex)
        {
            _data = null;   // so that opening the mode again retries
            GD.PushError(ex.ToString());
            _info.Text = $"Could not read the character classes:\n{ex.Message}";
            throw;
        }
        _classes.Clear();
        foreach (var entry in _catalog)
            _classes.SetItemMetadata(_classes.AddItem(entry.Level == 0 ? entry.Name : $"{entry.Name}  (level {entry.Level})"), entry.Name);
        _info.Text = $"{_catalog.Count} character classes ({data.Edition}). Choose one on the left.";
    }

    public void Close()
    {
        Visible = false;
        _ui.Visible = false;
        _camera.Current = false;
    }

    /// <summary>Loads a class (background thread), shows it in its idle and lists its animations. Returns false if it failed.</summary>
    public async Task<bool> ShowClassAsync(string className)
    {
        if (_data is not { } data || _loading) return false;
        var entry = _catalog.FirstOrDefault(e => e.Name == className);
        if (entry is null)
        {
            _info.Text = $"No character class '{className}'.";
            return false;
        }
        _loading = true;
        _info.Text = $"Loading {className}…";
        try
        {
            var (files, character) = await Task.Run(() =>
            {
                var opened = data.OpenFiles(entry.Level);
                try
                {
                    var oncc = CharacterLoader.Find(opened, className) ?? throw new InvalidOperationException($"{className} not found");
                    return (opened, CharacterLoader.Load(opened, oncc));
                }
                catch
                {
                    opened.Dispose();
                    throw;
                }
            });
            _built?.Root.QueueFree();
            // The texture cache lives for one class: its keys are per-load Texture objects and would never hit again.
            foreach (var texture in _textures.Values) texture.Dispose();
            _textures.Clear();
            _files?.Dispose();
            _files = files;
            _built = CharacterBuilder.Instantiate(CharacterBuilder.Prepare(character, _textures));
            _built.Assets.SetLit(_lit.ButtonPressed);
            AddChild(_built.Root);
            _camera.SetOrbit(0, 10, 4 * character.BodyScale);
            ListAnimations();
            Play(character.Animations.FindIdle());
            GD.Print($"character {character.ClassName}: body {character.Body.Name}, {character.Animations.Entries.Count} animations, " +
                     $"idle {character.Idle?.Name ?? "none"}, {character.Issues.Count} issues, " +
                     $"{character.UnresolvedPlaceholders.Count} unresolved placeholders");
            foreach (var issue in character.Issues) GD.PushWarning(issue.Message);
            return true;
        }
        catch (Exception ex)
        {
            GD.PushError(ex.ToString());
            _info.Text = $"Could not load {className}:\n{ex.Message}";
            return false;
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>Plays an animation of the current class by full or short name; with a frame, shows that frame paused.</summary>
    public bool Play(string? name, int? frame = null)
    {
        if (_built is null) return false;
        var entry = name is null ? _built.Character.Animations.FindIdle() : _built.Character.Animations.Find(name);
        if (entry is null) return false;
        Play(entry, frame);
        return true;
    }

    public void SetOrbit(float yawDegrees, float pitchDegrees, float distance) => _camera.SetOrbit(yawDegrees, pitchDegrees, distance);

    public override void _Process(double delta)
    {
        if (_built is null || !Visible) return;
        _playback.Advance(delta);
        _built.Apply(CurrentPose());
        var pelvis = _built.PelvisPosition;
        // The grid follows root motion in whole squares, so its lines stay fixed in the world and the travel stays visible.
        _grid.Position = new Vector3(Mathf.Snapped(pelvis.X, GridStep), 0, Mathf.Snapped(pelvis.Z, GridStep));
        _camera.Target = new Vector3(pelvis.X, 0.9f * _built.Character.BodyScale, pelvis.Z);
        _play.Text = _playback.Playing ? "Pause" : "Play";
        _info.Text = InfoText();
    }

    /// <summary>
    /// Playback keys are handled here, before the GUI sees them, so that a focused list or button cannot swallow Space
    /// (ui_accept/ui_select) or Left/Right. The filter field keeps them while it has focus, so typing still works, and an
    /// open popup (an error dialog) keeps them too.
    /// </summary>
    public override void _Input(InputEvent e)
    {
        if (!Visible || e is not InputEventKey { Pressed: true } key) return;
        if (GetViewport().GuiGetFocusOwner() is LineEdit || GetViewport().GetEmbeddedSubwindows().Count > 0) return;
        switch (key.Keycode)
        {
            case Key.Space when !key.Echo:
                _playback.Playing = !_playback.Playing;
                break;
            case Key.Left:
                _playback.Step(-1);
                break;
            case Key.Right:
                _playback.Step(1);
                break;
            default:
                return;
        }
        GetViewport().SetInputAsHandled();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Visible) return;
        // A click on the stage (not on the panel) takes keyboard focus away from the filter field.
        if (e is InputEventMouseButton { Pressed: true }) GetViewport().GuiReleaseFocus();
        if (e is not InputEventKey { Pressed: true } key) return;
        switch (key.Keycode)
        {
            case Key.Escape when !key.Echo:
                ExitRequested?.Invoke();
                break;
            case Key.L when !key.Echo:
                _lit.ButtonPressed = !_lit.ButtonPressed;
                break;
            default:
                return;
        }
        GetViewport().SetInputAsHandled();
    }

    private Pose CurrentPose()
    {
        if (_animation is null) return Pose.Rest;
        if (!_animation.IsOverlay)
            return PoseSampler.SampleFrame(_animation, _playback.Frame, _playback.Loop, _rootMotion.ButtonPressed);
        // Overlays drive only some bones: play them over the idle, which loops underneath without moving.
        var idle = _built!.Character.Idle;
        var basePose = idle is null ? Pose.Rest : PoseSampler.SampleFrame(idle, _playback.Frame, loop: true, rootMotion: false);
        return PoseSampler.ApplyOverlay(basePose, _animation, _playback.Frame, _playback.Loop);
    }

    private void Play(AnimationSetEntry? entry, int? frame = null)
    {
        _animation = entry is null ? null : AnimationLoader.Load(entry.Instance);
        _playback.Reset(_animation?.FrameCount ?? 0, frame ?? 0);
        _playback.Playing = frame is null;
        int index = entry is null ? -1 : _listed.IndexOf(entry);
        if (index >= 0)
        {
            _animations.Select(index);
            _animations.EnsureCurrentIsVisible();
        }
    }

    private void ListAnimations()
    {
        _listed.Clear();
        _animations.Clear();
        if (_built is null) return;
        var character = _built.Character;
        string filter = _filter.Text.Trim();
        foreach (var entry in character.Animations.Entries)
        {
            if (filter.Length > 0 && !entry.ShortName.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
            _listed.Add(entry);
            string mark = entry.Name == character.Idle?.Name ? "* " : "  ";
            _animations.AddItem($"{mark}{entry.ShortName}  ({entry.Header.FrameCount}){(entry.IsOverlay ? "  [overlay]" : "")}");
        }
    }

    private string InfoText()
    {
        var c = _built!.Character;
        var text = $"{c.ClassName} · {c.Body.Name} · {c.Body.TriangleCount:N0} triangles · scale {c.BodyScale:0.###}" +
                   (c.UnresolvedPlaceholders.Count > 0 ? $" · {c.UnresolvedPlaceholders.Count} unresolved" : "") +
                   (c.Issues.Count > 0 ? $" · {c.Issues.Count} issues" : "");
        if (_animation is not { } a) return text + "\nno animation (rest pose)";
        var h = a.Header;
        return text +
               $"\n{a.Name[4..]} · frame {_playback.DisplayFrame} / {a.FrameCount} · {(_playback.Playing ? "playing" : "paused")} · " +
               $"speed {_playback.Speed:0.0}× · loop {(_playback.Loop ? "on" : "off")} · root motion {(_rootMotion.ButtonPressed ? "on" : "off")}" +
               $"\ntype {h.Type} · {h.FromState} → {h.ToState} · varient {h.Varient} · flags {h.Flags}" +
               (a.IsOverlay ? $"\noverlay over the idle · used bones {h.UsedBones} · replaced bones {h.ReplacedBones}" : "") +
               (a.Gameplay.Attacks.Length > 0 ? $"\n{a.Gameplay.Attacks.Length} attacks, first at frames {a.Gameplay.Attacks[0].Start}–{a.Gameplay.Attacks[0].End}" : "");
    }

    private void BuildUi()
    {
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(360, 0) };
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.LeftWide);
        _ui.AddChild(panel);
        var box = new VBoxContainer();
        panel.AddChild(box);

        box.AddChild(new Label { Text = "Characters (Esc: back)" });
        _classes = new ItemList { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _classes.ItemSelected += index => _ = ShowClassAsync(_classes.GetItemMetadata((int)index).AsString());
        box.AddChild(_classes);

        box.AddChild(new Label { Text = "Animations (* = idle)" });
        _filter = new LineEdit { PlaceholderText = "filter, e.g. run or punch" };
        _filter.TextChanged += _ => ListAnimations();
        box.AddChild(_filter);
        _animations = new ItemList { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _animations.ItemSelected += index => Play(_listed[(int)index]);
        box.AddChild(_animations);

        var buttons = new HBoxContainer();
        box.AddChild(buttons);
        // Buttons, check boxes and the slider never take keyboard focus: they are mouse controls, and the keys belong to playback.
        var back = new Button { Text = "◀ frame", FocusMode = Control.FocusModeEnum.None };
        back.Pressed += () => _playback.Step(-1);
        _play = new Button { Text = "Pause", CustomMinimumSize = new Vector2(80, 0), FocusMode = Control.FocusModeEnum.None };
        _play.Pressed += () => _playback.Playing = !_playback.Playing;
        var forward = new Button { Text = "frame ▶", FocusMode = Control.FocusModeEnum.None };
        forward.Pressed += () => _playback.Step(1);
        buttons.AddChild(back);
        buttons.AddChild(_play);
        buttons.AddChild(forward);

        var speedRow = new HBoxContainer();
        box.AddChild(speedRow);
        _speedLabel = new Label { Text = "speed 1.0×", CustomMinimumSize = new Vector2(90, 0) };
        _speed = new HSlider
        {
            MinValue = Playback.MinSpeed, MaxValue = Playback.MaxSpeed, Step = 0.1, Value = 1,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, FocusMode = Control.FocusModeEnum.None,
        };
        _speed.ValueChanged += value =>
        {
            _playback.Speed = (float)value;
            _speedLabel.Text = $"speed {_playback.Speed:0.0}×";
        };
        speedRow.AddChild(_speedLabel);
        speedRow.AddChild(_speed);

        _loop = new CheckBox { Text = "Loop", ButtonPressed = true, FocusMode = Control.FocusModeEnum.None };
        _loop.Toggled += on => _playback.Loop = on;
        _rootMotion = new CheckBox { Text = "Root motion (character travels)", ButtonPressed = true, FocusMode = Control.FocusModeEnum.None };
        _lit = new CheckBox { Text = "Lighting (L)", FocusMode = Control.FocusModeEnum.None };
        _lit.Toggled += on => _built?.Assets.SetLit(on);
        box.AddChild(_loop);
        box.AddChild(_rootMotion);
        box.AddChild(_lit);

        var infoMargin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        infoMargin.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide);
        infoMargin.AddThemeConstantOverride("margin_left", 380);
        infoMargin.AddThemeConstantOverride("margin_top", 8);
        _info = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
        infoMargin.AddChild(_info);
        _ui.AddChild(infoMargin);
    }

    private const float GridStep = 0.5f;

    /// <summary>A 10 m × 10 m grid of 0.5 m squares on the floor, with the +Z (character forward) axis in blue.</summary>
    private static MeshInstance3D FloorGrid()
    {
        var vertices = new List<Vector3>();
        var colors = new List<Color>();
        for (int i = -10; i <= 10; i++)
        {
            float at = i * GridStep;
            var grey = i == 0 ? new Color(0.55f, 0.55f, 0.6f) : new Color(0.3f, 0.3f, 0.33f);
            vertices.Add(new Vector3(at, 0, -5));
            vertices.Add(new Vector3(at, 0, 5));
            colors.Add(i == 0 ? new Color(0.3f, 0.5f, 1f) : grey);
            colors.Add(i == 0 ? new Color(0.3f, 0.5f, 1f) : grey);
            vertices.Add(new Vector3(-5, 0, at));
            vertices.Add(new Vector3(5, 0, at));
            colors.Add(grey);
            colors.Add(grey);
        }
        var arrays = new Godot.Collections.Array();
        using var release = GodotPin.Scope(arrays);
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = colors.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Lines, arrays);
        mesh.SurfaceSetMaterial(0, new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true,
        });
        return new MeshInstance3D { Mesh = mesh, Name = "FloorGrid" };
    }
}
