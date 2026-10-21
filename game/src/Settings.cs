using Godot;

namespace OniNextgen.Game;

/// <summary>
/// Viewer settings in user://settings.cfg (the OS user-data folder, outside the repo): the data folder; the sound
/// volumes (0–2, multiplied into every voice's volume before R-SndVolume's conversion: master × the sound's bus);
/// subtitles and the objective target marker (on by default, R-SubtitlesOn); a text encoding overriding R-TextEncoding
/// (e.g. <c>windows-1252</c>; empty = detect).
/// </summary>
public sealed class Settings
{
    private const string FilePath = "user://settings.cfg";

    public string? DataFolder { get; set; }
    public float MasterVolume { get; set; } = 1;
    public float EffectsVolume { get; set; } = 1;
    public float DialogueVolume { get; set; } = 1;
    public float MusicVolume { get; set; } = 1;
    public bool Subtitles { get; set; } = true;
    public bool TargetMarker { get; set; } = true;
    public string? TextEncoding { get; set; }

    public static Settings Load()
    {
        var settings = new Settings();
        var config = new ConfigFile();
        if (config.Load(FilePath) == Error.Ok)
        {
            var folder = config.GetValue("data", "folder", "").AsString();
            settings.DataFolder = folder.Length > 0 ? folder : null;
            settings.MasterVolume = Volume(config, "master");
            settings.EffectsVolume = Volume(config, "effects");
            settings.DialogueVolume = Volume(config, "dialogue");
            settings.MusicVolume = Volume(config, "music");
            settings.Subtitles = config.GetValue("text", "subtitles", true).AsBool();
            settings.TargetMarker = config.GetValue("hud", "target_marker", true).AsBool();
            var encoding = config.GetValue("text", "text_encoding", "").AsString();
            settings.TextEncoding = encoding.Length > 0 ? encoding : null;
        }
        return settings;
    }

    public void Save()
    {
        var config = new ConfigFile();
        config.SetValue("data", "folder", DataFolder ?? "");
        config.SetValue("audio", "master", MasterVolume);
        config.SetValue("audio", "effects", EffectsVolume);
        config.SetValue("audio", "dialogue", DialogueVolume);
        config.SetValue("audio", "music", MusicVolume);
        config.SetValue("text", "subtitles", Subtitles);
        config.SetValue("text", "text_encoding", TextEncoding ?? "");
        config.SetValue("hud", "target_marker", TargetMarker);
        config.Save(FilePath);
    }

    private static float Volume(ConfigFile config, string key) => Mathf.Clamp((float)config.GetValue("audio", key, 1f).AsDouble(), 0, 2);
}
