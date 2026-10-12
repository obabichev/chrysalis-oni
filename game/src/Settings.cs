using Godot;

namespace OniNextgen.Game;

/// <summary>Viewer settings in user://settings.cfg (the OS user-data folder, outside the repo).</summary>
public sealed class Settings
{
    private const string FilePath = "user://settings.cfg";

    public string? DataFolder { get; set; }

    public static Settings Load()
    {
        var settings = new Settings();
        var config = new ConfigFile();
        if (config.Load(FilePath) == Error.Ok)
        {
            var folder = config.GetValue("data", "folder", "").AsString();
            settings.DataFolder = folder.Length > 0 ? folder : null;
        }
        return settings;
    }

    public void Save()
    {
        var config = new ConfigFile();
        config.SetValue("data", "folder", DataFolder ?? "");
        config.Save(FilePath);
    }
}
