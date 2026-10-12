using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;

namespace OniNextgen.Game;

/// <summary>Viewer entry point: data folder → level list → background load → fly-through with debug tools.</summary>
public partial class Main : Node3D
{
    private readonly Settings _settings = Settings.Load();
    private readonly ViewerArgs _args = ViewerArgs.Parse(OS.GetCmdlineUserArgs());
    private readonly Bookmarks _bookmarks = new();
    private GameData? _data;
    private LevelPicker _picker = null!;
    private LoadingScreen _loading = null!;
    private DebugOverlay _overlay = null!;
    private FreeCamera _camera = null!;
    private BuiltLevel? _level;
    private int _levelNumber;
    private MaterialMode _mode = MaterialMode.Normal;
    private int _screenshotCountdown = -1;

    public override void _Ready()
    {
        RenderingServer.SetDebugGenerateWireframes(true);
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.08f, 0.09f, 0.11f),
            },
        });
        _camera = new FreeCamera();
        AddChild(_camera);

        var ui = new CanvasLayer();
        AddChild(ui);
        _overlay = new DebugOverlay { Camera = _camera };
        ui.AddChild(_overlay);
        _loading = new LoadingScreen();
        ui.AddChild(_loading);
        _picker = new LevelPicker();
        ui.AddChild(_picker);
        _picker.LevelChosen += number => _ = LoadLevelAsync(number);
        _picker.ChangeFolderRequested += AskForFolder;

        StartWithConfiguredFolder();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
        switch (key.Keycode)
        {
            case Key.Escape:
                if (_data is not null && !_loading.Visible) _picker.Visible = !_picker.Visible;
                break;
            case Key.F1:
                _overlay.ToggleHelp();
                break;
            case Key.F2:
            {
                var viewport = GetViewport();
                viewport.DebugDraw = viewport.DebugDraw == Viewport.DebugDrawEnum.Wireframe
                    ? Viewport.DebugDrawEnum.Disabled
                    : Viewport.DebugDrawEnum.Wireframe;
                break;
            }
            case Key.F3:
                _mode = MaterialModes.Next(_mode);
                if (_level is not null) MaterialModes.Apply(_level.Slots, _mode);
                _overlay.SetMode(_mode);
                break;
            case Key.F12:
                SaveScreenshot();
                break;
            case >= Key.Key1 and <= Key.Key4:
                UseBookmark((int)(key.Keycode - Key.Key1) + 1, store: key.ShiftPressed);
                break;
        }
    }

    private void StartWithConfiguredFolder()
    {
        var fromEnvironment = System.Environment.GetEnvironmentVariable("ONI_DATA");
        if (!string.IsNullOrWhiteSpace(fromEnvironment)) OpenData(fromEnvironment, remember: false);
        else if (_settings.DataFolder is { } saved) OpenData(saved, remember: false);
        else AskForFolder();
    }

    private void AskForFolder()
    {
        if (_args.Batch)
        {
            Fail("No data folder: set ONI_DATA.");
            return;
        }
        var dialog = new FileDialog
        {
            Title = "Choose your Oni folder (or its GameDataFolder)",
            FileMode = FileDialog.FileModeEnum.OpenDir,
            Access = FileDialog.AccessEnum.Filesystem,
            UseNativeDialog = true,
        };
        dialog.DirSelected += dir =>
        {
            dialog.QueueFree();
            OpenData(dir, remember: true);
        };
        dialog.Canceled += () =>
        {
            dialog.QueueFree();
            if (_data is null) _picker.ShowNoFolder();
        };
        AddChild(dialog);
        dialog.PopupCentered(new Vector2I(900, 600));
    }

    private void OpenData(string folder, bool remember)
    {
        GameData data;
        try
        {
            data = GameData.Open(GameData.ResolveFolder(folder));
        }
        catch (Exception ex) when (ex is OniFormatException or IOException or UnauthorizedAccessException)
        {
            Fail($"'{folder}' is not a usable Oni data folder:\n\n{ex.Message}", AskForFolder);
            return;
        }

        _data?.Dispose();
        _data = data;
        if (remember)
        {
            _settings.DataFolder = folder;
            _settings.Save();
        }
        _overlay.SetData(data.Folder, data.Edition);
        GD.Print($"data: {data.Folder} ({data.Edition}), levels {string.Join(", ", data.LevelNumbers)}");
        _ = FillPickerAsync(data);
        if (_args.Level is int number) _ = LoadLevelAsync(number);
    }

    private async Task FillPickerAsync(GameData data)
    {
        try
        {
            _picker.ShowReading(data.Edition);
            var levels = await Task.Run(() => data.LevelNumbers.Select(n => new LevelEntry(n, ReadName(data, n))).ToList());
            if (!ReferenceEquals(data, _data)) return;
            _picker.SetLevels(levels, data.Edition);
            if (_args.PrintLevels)
            {
                foreach (var level in levels) GD.Print($"level {level.Number}: {level.Name}");
                GetTree().Quit();
            }
        }
        catch (Exception ex)
        {
            Fail($"Could not read the level list:\n\n{ex.Message}");
        }
    }

    private static string ReadName(GameData data, int number)
    {
        try
        {
            return LevelLoader.ReadName(data, number);
        }
        catch (Exception ex) when (ex is OniFormatException or IOException)
        {
            return $"(unreadable: {ex.Message})";
        }
    }

    private async Task LoadLevelAsync(int number)
    {
        if (_data is not { } data || _loading.Visible) return;
        _picker.Hide();
        _loading.Begin($"Loading level {number}…");
        var clock = Stopwatch.StartNew();
        try
        {
            var level = await Task.Run(() => LevelLoader.Load(data, number, new LoadOptions { Progress = _loading.Report }));
            long decodeMs = clock.ElapsedMilliseconds;
            ShowLevel(level);
            long totalMs = clock.ElapsedMilliseconds;

            GD.Print($"level {number} '{level.Name}': {decodeMs} ms parse+decode, {totalMs} ms total, " +
                     $"{level.Geometry.Groups.Count} groups, {level.Geometry.TriangleCount} triangles, " +
                     $"{level.Textures.Count} textures ({level.Textures.Count(t => t is null)} missing), " +
                     $"{level.Issues.Count} issues, {level.UnresolvedPlaceholders.Count} unresolved placeholders");
            foreach (var issue in level.Issues) GD.PushWarning(issue.Message);
            _overlay.SetLevel(level, totalMs);
            if (_args.ExitAfterLoad) GetTree().Quit(level.Issues.Count == 0 ? 0 : 3);
            else if (_args.Screenshot is not null) _screenshotCountdown = 30; // let rendering settle first
        }
        catch (Exception ex)
        {
            GD.PushError(ex.ToString());
            Fail($"Could not load level {number}:\n\n{ex.Message}", () => _picker.Show());
        }
        finally
        {
            _loading.End();
        }
    }

    private void ShowLevel(Level level)
    {
        _level?.Root.QueueFree();
        _level = LevelBuilder.Build(level);
        AddChild(_level.Root);
        _levelNumber = level.Number;
        MaterialModes.Apply(_level.Slots, _mode);
        _camera.Frame(_level.Bounds);
        if (_args.Camera is [var x, var y, var z, var yaw, var pitch]) _camera.SetPose(new Vector3(x, y, z), yaw, pitch);
    }

    public override void _Process(double delta)
    {
        if (_screenshotCountdown < 0 || --_screenshotCountdown > 0) return;
        _screenshotCountdown = -1;
        var path = _args.Screenshot!;
        var error = GetViewport().GetTexture().GetImage().SavePng(path);
        if (error != Error.Ok)
        {
            Fail($"Could not save screenshot to '{path}': {error}");
            return;
        }
        GD.Print($"screenshot: {path}");
        GetTree().Quit(0);
    }

    private void SaveScreenshot()
    {
        var folder = ProjectSettings.GlobalizePath("user://screenshots");
        DirAccess.MakeDirRecursiveAbsolute(folder);
        var edition = _data?.Edition.ToString() ?? "none";
        var path = Path.Combine(folder, $"{edition}-level{_levelNumber}-{DateTime.Now:yyyyMMdd-HHmmss}.png");
        GetViewport().GetTexture().GetImage().SavePng(path);
        GD.Print($"screenshot: {path}");
    }

    private void UseBookmark(int slot, bool store)
    {
        if (_level is null || _data is null) return;
        string key = $"{_data.Edition}-level{_levelNumber}";
        if (store)
        {
            _bookmarks.Store(key, slot, _camera.Position, _camera.Yaw, _camera.Pitch);
            GD.Print($"bookmark {slot} saved for {key}");
        }
        else if (_bookmarks.TryGet(key, slot, out var position, out float yaw, out float pitch))
        {
            _camera.SetPose(position, yaw, pitch);
        }
    }

    private void Fail(string message, Action? then = null)
    {
        GD.PushError(message);
        if (_args.Batch)
        {
            GetTree().Quit(2);
            return;
        }
        var dialog = new AcceptDialog { Title = "oni-nextgen", DialogText = message };
        dialog.Confirmed += () => { dialog.QueueFree(); then?.Invoke(); };
        dialog.Canceled += () => { dialog.QueueFree(); then?.Invoke(); };
        AddChild(dialog);
        dialog.PopupCentered();
    }
}
