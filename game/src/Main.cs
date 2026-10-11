using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;

namespace OniNextgen.Game;

/// <summary>Viewer entry point: data folder → level list. Loading levels arrives in Task 10.</summary>
public partial class Main : Node3D
{
    private readonly Settings _settings = Settings.Load();
    private readonly ViewerArgs _args = ViewerArgs.Parse(OS.GetCmdlineUserArgs());
    private GameData? _data;
    private LevelPicker _picker = null!;

    public override void _Ready()
    {
        var ui = new CanvasLayer();
        AddChild(ui);
        _picker = new LevelPicker();
        ui.AddChild(_picker);
        _picker.LevelChosen += number => GD.Print($"level {number} chosen");
        _picker.ChangeFolderRequested += AskForFolder;
        StartWithConfiguredFolder();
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
        dialog.Canceled += () => dialog.QueueFree();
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
        GD.Print($"data: {data.Folder} ({data.Edition}), levels {string.Join(", ", data.LevelNumbers)}");
        _ = FillPickerAsync(data);
    }

    private async Task FillPickerAsync(GameData data)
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
