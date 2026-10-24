using Godot;

namespace OniNextgen.Game;

/// <summary>
/// Viewer settings in user://settings.cfg (the OS user-data folder, outside the repo): the data folder; the sound
/// volumes (0–2, multiplied into every voice's volume before R-SndVolume's conversion: master × the sound's bus);
/// subtitles and the objective target marker (on by default, R-SubtitlesOn); a text encoding overriding R-TextEncoding
/// (e.g. <c>windows-1252</c>; empty = detect); the HUD (docs/formats/hud.md): the dials' size (R-HudScale, 0.3–1.5 ×
/// the height / 480), the dials' sides swapped (R-HudSides), the enemy health bars (R-EnemyBar), the enemies' awareness
/// marks (5b-1) and the classic bitmap font (R-OniFont); play: the original's automatic reload on a press on an empty
/// magazine (R-ManualReload).
/// Milestone 6: the menus' language (<c>[text] language</c>: <c>en</c>, <c>ru</c>, or empty to follow the OS); whether the
/// intro video has been seen (<c>[play] intro_seen</c>: it plays once).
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

    /// <summary>R-HudScale: the dials are 128 × this × (window height / 480) pixels (0.6: 173 px at 1080p).</summary>
    public float HudScale { get; set; } = DefaultHudScale;

    /// <summary>R-HudSides: health on the left, the weapon on the right (the original: weapon left, health right).</summary>
    public bool HudMirror { get; set; }

    /// <summary>R-EnemyBar: health bars over engaged enemies.</summary>
    public bool EnemyBars { get; set; } = true;

    /// <summary>The awareness indicator (5b-1, the user's decision): "?" over a suspicious enemy, "!" over an alerted one.</summary>
    public bool AwarenessIndicator { get; set; } = true;

    /// <summary>R-OniFont: the decoded bitmap Tahoma even where the system has Tahoma.</summary>
    public bool ClassicBitmapFont { get; set; }

    /// <summary>
    /// R-ManualReload. Original: a press on an empty magazine reloads when a spare is carried (holding the trigger
    /// through the last round only clicks). Remaster (false, default): the player reloads with R only.
    /// </summary>
    public bool AutoReload { get; set; }

    /// <summary>The menus' language (milestone 6, the ruling "Language default"): <c>en</c>, <c>ru</c>, or <c>""</c> to follow the OS.</summary>
    public string Language { get; set; } = "";

    /// <summary>The intro video has played or been skipped once (milestone 6, the ruling "Boot flow"): it does not play again.</summary>
    public bool IntroSeen { get; set; }

    public const float DefaultHudScale = 0.6f, MinHudScale = 0.3f, MaxHudScale = 1.5f;

    private bool? _savedClassic, _savedMirror;

    /// <summary>Switches the classic font and the mirrored HUD on for this run only (<c>--classic-font</c>, <c>--hud-mirror</c>): <see cref="Save"/> keeps the stored values.</summary>
    public void OverrideForRun(bool classicFont, bool hudMirror)
    {
        if (classicFont)
        {
            _savedClassic ??= ClassicBitmapFont;
            ClassicBitmapFont = true;
        }
        if (hudMirror)
        {
            _savedMirror ??= HudMirror;
            HudMirror = true;
        }
    }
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
            settings.HudScale = Mathf.Clamp((float)config.GetValue("hud", "scale", DefaultHudScale).AsDouble(), MinHudScale, MaxHudScale);
            settings.HudMirror = config.GetValue("hud", "mirror", false).AsBool();
            settings.EnemyBars = config.GetValue("hud", "enemy_bars", true).AsBool();
            settings.AwarenessIndicator = config.GetValue("hud", "awareness_indicator", true).AsBool();
            settings.ClassicBitmapFont = config.GetValue("text", "classic_bitmap_font", false).AsBool();
            settings.AutoReload = config.GetValue("play", "auto_reload", false).AsBool();
            var encoding = config.GetValue("text", "text_encoding", "").AsString();
            settings.TextEncoding = encoding.Length > 0 ? encoding : null;
            var language = config.GetValue("text", "language", "").AsString().Trim().ToLowerInvariant();
            settings.Language = Localization.StringTable.ParseSetting(language) is null ? "" : language;
            settings.IntroSeen = config.GetValue("play", "intro_seen", false).AsBool();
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
        config.SetValue("text", "classic_bitmap_font", _savedClassic ?? ClassicBitmapFont);
        config.SetValue("hud", "target_marker", TargetMarker);
        config.SetValue("hud", "scale", HudScale);
        config.SetValue("hud", "mirror", _savedMirror ?? HudMirror);
        config.SetValue("hud", "enemy_bars", EnemyBars);
        config.SetValue("hud", "awareness_indicator", AwarenessIndicator);
        config.SetValue("play", "auto_reload", AutoReload);
        config.SetValue("text", "language", Language);
        config.SetValue("play", "intro_seen", IntroSeen);
        config.Save(FilePath);
    }

    private static float Volume(ConfigFile config, string key) => Mathf.Clamp((float)config.GetValue("audio", key, 1f).AsDouble(), 0, 2);
}
