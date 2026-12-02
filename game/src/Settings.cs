using System;
using System.Collections.Generic;
using Godot;
using OniNextgen.Game.Menus;

namespace OniNextgen.Game;

/// <summary>
/// Viewer settings in user://settings.cfg (the OS user-data folder, outside the repo): the data folder; the sound
/// volumes (0–2, multiplied into every voice's volume before R-SndVolume's conversion: master × the sound's bus);
/// subtitles and the objective target marker (on by default, R-SubtitlesOn); a text encoding overriding R-TextEncoding
/// (e.g. <c>windows-1252</c>; empty = detect); the HUD (docs/formats/hud.md): the dials' size (R-HudScale, 0.3–1.5 ×
/// the height / 480), the dials' sides swapped (R-HudSides), the enemies' awareness
/// marks (5b-1) and the classic bitmap font (R-OniFont); play: the original's automatic reload on a press on an empty
/// magazine (R-ManualReload), the original's melee press timing (<c>[play] original_melee_buffer</c>, R-PressWindow), and
/// unlock all levels in Load (demo D1).
/// Milestone 6: the menus' language (<c>[text] language</c>: <c>en</c>, <c>ru</c>, or empty to follow the OS); whether the
/// intro video has been seen (<c>[play] intro_seen</c>: it plays once); the subtitles' size (<c>[text] subtitle_size</c>,
/// 0.75–1.5); the video settings (<c>[video]</c>: <c>mode</c> windowed / borderless / fullscreen, <c>width</c> and
/// <c>height</c> of the window, 0 = the project's 1600 × 900, <c>vsync</c>, <c>max_fps</c>, 0 = no limit, and <c>fov</c>,
/// the gameplay camera's vertical field of view, 50–100°), applied in interactive runs only (VideoApplier), and
/// <c>show_holstered_weapons</c> (R-HolsterView, demo D6: off by default, the user's milestone 4b choice; no menu entry yet),
/// <c>fog</c> (original / modern / off) and <c>draw_distance</c> (1–4 × the level's far plane; both no menu entry yet).
/// The controls (<c>[controls]</c>): <c>mouse_sensitivity</c> (0.25–4 × the base mouse look), <c>invert_y</c>,
/// <c>barrel_camera</c> (R-BarrelFraming, on by default; no menu entry yet),
/// <c>pad_look_sensitivity</c> (the right stick's turn at full deflection, 0.5–6 rad/s) and the bindings
/// (<c>bind.&lt;action&gt; = "&lt;primary&gt;;&lt;secondary&gt;;&lt;pad&gt;"</c>, InputBindings' format; an action not
/// stored keeps its defaults).
/// <see cref="Save"/> raises <see cref="Changed"/>: the settings screen saves every change at once and Main applies it.
/// A run with <c>--settings=FILE</c> keeps them in that file; a batch run without it never writes (<see cref="Persist"/>).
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


    /// <summary>The awareness indicator (5b-1, the user's decision): "?" over a suspicious enemy, "!" over an alerted one.</summary>
    public bool AwarenessIndicator { get; set; } = true;

    /// <summary>R-OniFont: the decoded bitmap Tahoma even where the system has Tahoma.</summary>
    public bool ClassicBitmapFont { get; set; }

    /// <summary>
    /// R-ManualReload. Original: a press on an empty magazine reloads when a spare is carried (holding the trigger
    /// through the last round only clicks). Remaster (false, default): the player reloads with R only.
    /// </summary>
    public bool AutoReload { get; set; }

    /// <summary>
    /// R-PressWindow. Original: a punch or kick press during an attack's pause is dropped, as is a non-linked press
    /// waiting into one. Remaster (false, default): a press in the pause's last ticks is served when it ends. Both count
    /// presses only late in a busy animation.
    /// </summary>
    public bool OriginalMeleeBuffer { get; set; }

    /// <summary>
    /// The Developer tools switch (<c>[dev] developer_tools</c>; on by default for now, the user's decision: testers keep
    /// them, <see cref="BootFlow.DeveloperToolsDefault"/>): in a game from the menus, the debug overlay, Main's developer
    /// keys, F11's AI overlay and Shift+F9's grid. <c>--dev</c> and <c>--level</c> runs have them regardless.
    /// </summary>
    public bool DeveloperTools { get; set; } = BootFlow.DeveloperToolsDefault;

    /// <summary>
    /// Unlock all levels (<c>[play] unlock_all_levels</c>, demo D1's safety valve for testers): Load lists the start of
    /// every level of the data set in every slot, as the developer flag <c>--unlock-all</c> does. Off by default, on by
    /// default in a tester build (<see cref="BootFlow.UnlockAllLevelsDefault"/>).
    /// </summary>
    public bool UnlockAllLevels { get; set; } = UnlockAllLevelsDefault;

    /// <summary>An exported build with the <c>tester_build</c> feature (game/export_presets.cfg) opens every level by default.</summary>
    private static bool UnlockAllLevelsDefault => BootFlow.UnlockAllLevelsDefault(OS.HasFeature(BootFlow.TesterBuildFeature));

    /// <summary>The menus' language (milestone 6, the ruling "Language default"): <c>en</c>, <c>ru</c>, or <c>""</c> to follow the OS.</summary>
    public string Language { get; set; } = "";

    /// <summary>The intro video has played or been skipped once (milestone 6, the ruling "Boot flow"): it does not play again.</summary>
    public bool IntroSeen { get; set; }

    /// <summary>The subtitles' font size × this (the ruling "Subtitles": 0.75–1.5; messages and consoles keep theirs).</summary>
    public float SubtitleSize { get; set; } = 1;

    /// <summary>The ruling "Video": how the window is shown, its size (0 × 0 = the project default), vsync, the frame-rate limit (0 = none) and the gameplay FOV.</summary>
    public WindowModeSetting WindowMode { get; set; }

    public int WindowWidth { get; set; }

    public int WindowHeight { get; set; }

    public bool Vsync { get; set; } = true;

    public int MaxFps { get; set; }

    public float FieldOfView { get; set; } = VideoOptions.DefaultFov;

    /// <summary>R-HolsterView: draw a holstered weapon on the body (pistol at the right hip, rifle on the back); off = hidden.</summary>
    public bool ShowHolsteredWeapons { get; set; }

    /// <summary>
    /// The level's fog (<c>[video] fog</c>: <c>original</c>, the default, <c>modern</c> or <c>off</c>; FogMode, docs/formats/environment.md
    /// "Fog and draw distance"; no menu entry yet, Page Up in Play tries them for the run).
    /// </summary>
    public FogMode Fog { get; set; }

    /// <summary>
    /// The draw distance × the level's far plane (<c>[video] draw_distance</c>, 1–4; 1 = the original's, the default; the fog
    /// moves out with it; no menu entry yet, Page Down in Play tries 1, 2 and 4 for the run).
    /// </summary>
    public float DrawDistance { get; set; } = 1;

    /// <summary>The ruling "Mouse and pad look": the mouse look × this, the vertical look inverted (mouse and stick), the stick's speed in rad/s.</summary>
    public float MouseSensitivity { get; set; } = 1;

    public bool InvertY { get; set; }

    /// <summary>R-BarrelFraming: the view turns a little toward the barrel's hit point while aiming (<c>[controls] barrel_camera</c>).</summary>
    public bool BarrelCamera { get; set; } = true;

    public float PadLookSensitivity { get; set; } = DefaultPadLookSensitivity;

    /// <summary>The stored bindings, <c>bind.&lt;action&gt;</c> → its three slots (InputBindings.Save / Load); empty = every default.</summary>
    public IReadOnlyDictionary<string, string> Bindings { get; set; } = new Dictionary<string, string>();

    public const float MinMouseSensitivity = 0.25f, MaxMouseSensitivity = 4f;
    public const float DefaultPadLookSensitivity = 2.5f, MinPadLookSensitivity = 0.5f, MaxPadLookSensitivity = 6f;

    /// <summary>Raised by <see cref="Save"/> (also when nothing is written): whoever applies settings re-reads them.</summary>
    public event Action? Changed;

    /// <summary>The settings file (Godot path or absolute): <c>user://settings.cfg</c>, or <c>--settings=FILE</c>.</summary>
    public string Path { get; private set; } = FilePath;

    /// <summary><see cref="Save"/> writes the file (false: a batch run without <c>--settings</c>, which never touches the player's settings).</summary>
    public bool Persist { get; private set; } = true;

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

    public static Settings Load() => Load(null, persist: true);

    /// <summary>
    /// Reads <paramref name="path"/> (null: <c>user://settings.cfg</c>); <paramref name="persist"/> false makes <see cref="Save"/>
    /// write nothing. <paramref name="defaultMode"/> is the window mode when the file is missing or names none
    /// (<see cref="VideoOptions.DefaultMode"/>); a saved mode always wins.
    /// </summary>
    public static Settings Load(string? path, bool persist, WindowModeSetting defaultMode = WindowModeSetting.Windowed)
    {
        var settings = new Settings { Path = path ?? FilePath, Persist = persist, WindowMode = defaultMode };
        var config = new ConfigFile();
        if (config.Load(settings.Path) == Error.Ok)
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
            settings.AwarenessIndicator = config.GetValue("hud", "awareness_indicator", true).AsBool();
            settings.ClassicBitmapFont = config.GetValue("text", "classic_bitmap_font", false).AsBool();
            settings.AutoReload = config.GetValue("play", "auto_reload", false).AsBool();
            settings.OriginalMeleeBuffer = config.GetValue("play", "original_melee_buffer", false).AsBool();
            var encoding = config.GetValue("text", "text_encoding", "").AsString();
            settings.TextEncoding = encoding.Length > 0 ? encoding : null;
            var language = config.GetValue("text", "language", "").AsString().Trim().ToLowerInvariant();
            settings.Language = Localization.StringTable.ParseSetting(language) is null ? "" : language;
            settings.IntroSeen = config.GetValue("play", "intro_seen", false).AsBool();
            settings.DeveloperTools = config.GetValue("dev", "developer_tools", BootFlow.DeveloperToolsDefault).AsBool();
            settings.UnlockAllLevels = config.GetValue("play", "unlock_all_levels", UnlockAllLevelsDefault).AsBool();
            settings.SubtitleSize = VideoOptions.ClampSubtitleSize((float)config.GetValue("text", "subtitle_size", 1f).AsDouble());
            settings.WindowMode = VideoOptions.ParseMode(config.GetValue("video", "mode", VideoOptions.ModeName(defaultMode)).AsString());
            int width = config.GetValue("video", "width", 0).AsInt32(), height = config.GetValue("video", "height", 0).AsInt32();
            bool sized = width >= 320 && height >= 200 && width <= 16384 && height <= 16384;
            (settings.WindowWidth, settings.WindowHeight) = sized ? (width, height) : (0, 0);
            settings.Vsync = config.GetValue("video", "vsync", true).AsBool();
            settings.MaxFps = Math.Clamp(config.GetValue("video", "max_fps", 0).AsInt32(), 0, 1000);
            settings.FieldOfView = VideoOptions.ClampFov((float)config.GetValue("video", "fov", VideoOptions.DefaultFov).AsDouble());
            settings.ShowHolsteredWeapons = config.GetValue("video", "show_holstered_weapons", false).AsBool();
            settings.Fog = DepthFog.ParseMode(config.GetValue("video", "fog", "original").AsString());
            settings.DrawDistance = DepthFog.ClampDrawDistance(config.GetValue("video", "draw_distance", 1f).AsDouble());
            settings.MouseSensitivity = Clamped(config.GetValue("controls", "mouse_sensitivity", 1f).AsDouble(), MinMouseSensitivity, MaxMouseSensitivity, 1);
            settings.InvertY = config.GetValue("controls", "invert_y", false).AsBool();
            settings.BarrelCamera = config.GetValue("controls", "barrel_camera", true).AsBool();
            settings.PadLookSensitivity = Clamped(config.GetValue("controls", "pad_look_sensitivity", DefaultPadLookSensitivity).AsDouble(),
                MinPadLookSensitivity, MaxPadLookSensitivity, DefaultPadLookSensitivity);
            var bindings = new Dictionary<string, string>();
            if (config.HasSection("controls"))
                foreach (var key in config.GetSectionKeys("controls"))
                    if (key.StartsWith("bind.", StringComparison.Ordinal))
                        bindings[key] = config.GetValue("controls", key, "").AsString();
            settings.Bindings = bindings;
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
        config.SetValue("hud", "awareness_indicator", AwarenessIndicator);
        config.SetValue("play", "auto_reload", AutoReload);
        config.SetValue("play", "original_melee_buffer", OriginalMeleeBuffer);
        config.SetValue("text", "language", Language);
        config.SetValue("play", "intro_seen", IntroSeen);
        config.SetValue("dev", "developer_tools", DeveloperTools);
        config.SetValue("play", "unlock_all_levels", UnlockAllLevels);
        config.SetValue("text", "subtitle_size", SubtitleSize);
        config.SetValue("video", "mode", VideoOptions.ModeName(WindowMode));
        config.SetValue("video", "width", WindowWidth);
        config.SetValue("video", "height", WindowHeight);
        config.SetValue("video", "vsync", Vsync);
        config.SetValue("video", "max_fps", MaxFps);
        config.SetValue("video", "fov", FieldOfView);
        config.SetValue("video", "show_holstered_weapons", ShowHolsteredWeapons);
        config.SetValue("video", "fog", DepthFog.ModeName(Fog));
        config.SetValue("video", "draw_distance", DrawDistance);
        config.SetValue("controls", "mouse_sensitivity", MouseSensitivity);
        config.SetValue("controls", "invert_y", InvertY);
        config.SetValue("controls", "barrel_camera", BarrelCamera);
        config.SetValue("controls", "pad_look_sensitivity", PadLookSensitivity);
        foreach (var (key, value) in Bindings) config.SetValue("controls", key, value);
        if (Persist && config.Save(Path) is var error && error != Error.Ok) GD.PushWarning($"settings: {Path} not written: {error}");
        Changed?.Invoke();
    }

    /// <summary><paramref name="value"/> within <paramref name="min"/>–<paramref name="max"/> (a value that is not a number: <paramref name="fallback"/>).</summary>
    private static float Clamped(double value, float min, float max, float fallback) =>
        double.IsFinite(value) ? Math.Clamp((float)value, min, max) : fallback;

    private static float Volume(ConfigFile config, string key) => Mathf.Clamp((float)config.GetValue("audio", key, 1f).AsDouble(), 0, 2);
}
