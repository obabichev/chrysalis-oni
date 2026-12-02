using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using OniNextgen.Formats.Templates;
using OniNextgen.Game.Controls;
using OniNextgen.Game.Localization;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The settings screen (milestone 6, spec §3.5; the rulings "Video", "Subtitles", "Language default", "Rebindable
/// actions", "Mouse and pad look"): four tabs — Controls (the bindings, <see cref="ControlsTab"/>; mouse sensitivity,
/// the gamepad camera's speed, inverted vertical look, reset all with a confirmation), Audio (master, music, effects
/// and voice volumes, subtitles and their size), Gameplay (language, the slot's difficulty read-only beside Open log
/// folder, automatic reload beside Unlock all levels (demo D1), awareness marks, enemy bars, objective marker, mirrored
/// HUD beside the developer tools, HUD size) and Video (display mode, window size, vsync,
/// frame-rate limit, field of view). Every change is written to <see cref="Settings"/> and saved at once
/// (<see cref="Settings.Save"/> raises <see cref="Settings.Changed"/>, on which Main applies the video settings and the
/// controls); volumes, subtitles and the HUD read the settings live, and a language change switches every open screen.
/// Tab / Shift+Tab, the pad's LB / RB or a click on a tab switch tabs; Back (Esc, the pad's B, the Back button) returns
/// to the menu it came from. Over Play (from the pause menu) the frozen game shows dimmed behind it. A notice line above
/// Back tells what a rebinding did (a swap, a refused key, the capture's prompt, the required controls restored on
/// leaving the Controls tab).
/// </summary>
public sealed partial class SettingsScreen : MenuScreen
{
    private static readonly Rect2 PanelRect = new(100, 36, 1080, 648);
    private const float RowX = 170, RowWidth = 940, RowTop = 180, RowStep = 48, RowHeight = 40, TabTop = 96, TabHeight = 44;

    /// <summary>The Choice keys of <see cref="VideoOptions.FrameRateLimits"/>, in its order.</summary>
    private static readonly string[] FrameRateKeys =
    {
        "settings.video.fps_none", "settings.video.fps_60", "settings.video.fps_120", "settings.video.fps_144", "settings.video.fps_240",
    };

    /// <summary>The tabs' labels, in the order of <see cref="MenuScreenIds.SettingsTabs"/>.</summary>
    private static readonly string[] TabKeys = { "settings.tab.controls", "settings.tab.audio", "settings.tab.gameplay", "settings.tab.video" };

    private static readonly string[] LanguageSettings = { "", "en", "ru" };

    private readonly Settings _settings;
    private readonly ControlsTab _controls;
    private readonly bool _overPlay;
    private readonly List<MenuWidget>[] _tabs = { new(), new(), new(), new() };
    private readonly IReadOnlyList<(int Width, int Height)> _sizes;
    private readonly Choice _mode;
    private int _tab;
    private string? _notice;
    private bool _noticeDanger;

    /// <param name="bindings">The player's bindings (the Controls tab edits them; every change is stored in <paramref name="settings"/> and saved).</param>
    /// <param name="difficulty">The difficulty of the story game being played (shown read-only), or null outside one.</param>
    /// <param name="tab">The first tab (<see cref="MenuScreenIds.SettingsTabs"/>: 0 controls, 1 audio, 2 gameplay, 3 video).</param>
    public SettingsScreen(Settings settings, InputBindings bindings, Difficulty? difficulty, bool overPlay, int tab = 0)
    {
        _settings = settings;
        _overPlay = overPlay;
        var s = settings;

        // Controls: the bindings' grid, then two rows of two settings (navigation: rows 0–25, 40, 41, then Back).
        _controls = Place(0, new ControlsTab(bindings, 0, SetNotice, () => Save(() => s.Bindings = bindings.Save())),
            new Rect2(RowX, 160, RowWidth, ControlsTab.HeaderHeight + ControlsTab.VisibleRows * ControlsTab.RowHeight));
        const float half = (RowWidth - 16) / 2;
        Place(0, new Slider("mouse_sensitivity", "controls.mouse_sensitivity", 40, Settings.MinMouseSensitivity, Settings.MaxMouseSensitivity, 0.05f,
            s.MouseSensitivity, v => v.ToString("0.00", CultureInfo.InvariantCulture) + "×"), new Rect2(RowX, 434, half, 38)).Changed += v =>
            Save(() => s.MouseSensitivity = v);
        Place(0, new Slider("pad_sensitivity", "controls.pad_sensitivity", 40, Settings.MinPadLookSensitivity, Settings.MaxPadLookSensitivity, 0.25f,
            s.PadLookSensitivity, v => (v * 180 / MathF.PI).ToString("0", CultureInfo.InvariantCulture) + "°/s", column: 1),
            new Rect2(RowX + half + 16, 434, half, 38)).Changed += v => Save(() => s.PadLookSensitivity = v);
        Place(0, new Toggle("invert_y", "controls.invert_y", 41, s.InvertY), new Rect2(RowX, 478, half, 38)).Changed += v => Save(() => s.InvertY = v);
        Place(0, new MenuButton("reset_controls", "controls.reset_all", 41, 1), new Rect2(RowX + half + 16, 478, half, 38)).Pressed += () =>
            Canvas?.Push(Confirm.Ask("controls.reset_title", "controls.reset_body", () => _controls.ResetAll()));

        // Audio. The volumes keep the settings file's range (0–200 %, 100 % = the original's level).
        Volume("master", "settings.audio.master", 0, s.MasterVolume, v => s.MasterVolume = v);
        Volume("music", "settings.audio.music", 1, s.MusicVolume, v => s.MusicVolume = v);
        Volume("effects", "settings.audio.effects", 2, s.EffectsVolume, v => s.EffectsVolume = v);
        Volume("voice", "settings.audio.voice", 3, s.DialogueVolume, v => s.DialogueVolume = v);
        Switch(1, "subtitles", "settings.audio.subtitles", 4, s.Subtitles, v => s.Subtitles = v);
        Row(1, new Slider("subtitle_size", "settings.audio.subtitle_size", 5, VideoOptions.MinSubtitleSize, VideoOptions.MaxSubtitleSize, 0.05f,
            s.SubtitleSize)).Changed += v => Save(() => s.SubtitleSize = v);

        // Gameplay.
        Row(2, new Choice("language", "settings.gameplay.language", 0, new[] { "settings.language.auto", "settings.language.en", "settings.language.ru" },
            Math.Max(0, Array.IndexOf(LanguageSettings, s.Language)))).Changed += i => Save(() =>
        {
            s.Language = LanguageSettings[i];
            Strings.Current = StringTable.ParseSetting(s.Language) ?? StringTable.DefaultFor(OS.GetLocaleLanguage());
        });
        string difficultyKey = difficulty switch
        {
            Difficulty.Easy => "difficulty.easy",
            Difficulty.Normal => "difficulty.normal",
            Difficulty.Hard => "difficulty.hard",
            _ => "settings.gameplay.no_slot",
        };
        // Rows 1 to 3 hold two items each (demo D1): the difficulty beside Open log folder (which names the folder in the
        // notice line), automatic reload beside Unlock all levels, the awareness marks beside the original melee timing.
        const float halfRow = (RowWidth - 16) / 2;
        Place(2, new Choice("difficulty", "settings.gameplay.difficulty", 1, new[] { difficultyKey }, 0), new Rect2(RowX, RowTop + RowStep, halfRow, RowHeight))
            .SetEnabled("difficulty", false);
        Place(2, new MenuButton("log_folder", "settings.gameplay.log_folder", 1, 1), new Rect2(RowX + halfRow + 16, RowTop + RowStep, halfRow, RowHeight))
            .Pressed += () =>
        {
            string folder = BuildInfo.LogFolder;
            OS.ShellOpen(folder);
            SetNotice(Strings.Format("settings.gameplay.log_folder_notice", folder), false);
        };
        Place(2, new Toggle("auto_reload", "settings.gameplay.auto_reload", 2, s.AutoReload), new Rect2(RowX, RowTop + 2 * RowStep, halfRow, RowHeight))
            .Changed += v => Save(() => s.AutoReload = v);
        Place(2, new Toggle("unlock_all", "settings.gameplay.unlock_all", 2, s.UnlockAllLevels, column: 1),
            new Rect2(RowX + halfRow + 16, RowTop + 2 * RowStep, halfRow, RowHeight)).Changed += v => Save(() => s.UnlockAllLevels = v);
        Place(2, new Toggle("awareness", "settings.gameplay.awareness", 3, s.AwarenessIndicator), new Rect2(RowX, RowTop + 3 * RowStep, halfRow, RowHeight))
            .Changed += v => Save(() => s.AwarenessIndicator = v);
        Place(2, new Toggle("original_melee", "settings.gameplay.original_melee", 3, s.OriginalMeleeBuffer, column: 1),
            new Rect2(RowX + halfRow + 16, RowTop + 3 * RowStep, halfRow, RowHeight)).Changed += v => Save(() => s.OriginalMeleeBuffer = v);
        Switch(2, "target_marker", "settings.gameplay.target_marker", 4, s.TargetMarker, v => s.TargetMarker = v);
        Switch(2, "hud_mirror", "settings.gameplay.hud_mirror", 5, s.HudMirror, v => s.HudMirror = v);
        Switch(2, "developer_tools", "settings.gameplay.developer_tools", 6, s.DeveloperTools, v => s.DeveloperTools = v);
        Row(2, new Slider("hud_scale", "settings.gameplay.hud_scale", 7, Settings.MinHudScale, Settings.MaxHudScale, 0.05f, s.HudScale,
            v => v.ToString("0.00", CultureInfo.InvariantCulture))).Changed += v => Save(() => s.HudScale = v);

        // Video. The window size list holds the stored size (or the window's) even when the screen is smaller.
        _mode = Row(3, new Choice("mode", "settings.video.mode", 0, new[] { "settings.video.windowed", "settings.video.borderless", "settings.video.fullscreen" },
            (int)s.WindowMode));
        _mode.Changed += i => Save(() =>
        {
            s.WindowMode = (WindowModeSetting)i;
            SetItemEnabled("resolution", s.WindowMode == WindowModeSetting.Windowed);
        });
        var screen = DisplayServer.ScreenGetSize(DisplayServer.WindowGetCurrentScreen());
        var window = DisplayServer.WindowGetSize();
        (int Width, int Height) shown = s.WindowWidth > 0 ? (s.WindowWidth, s.WindowHeight)
            : window.X > 0 ? (window.X, window.Y) : (VideoOptions.DefaultWidth, VideoOptions.DefaultHeight);
        _sizes = VideoOptions.Resolutions(screen.X, screen.Y).Append(shown).Distinct().OrderBy(z => z.Width).ThenBy(z => z.Height).ToList();
        var resolution = Row(3, new Choice("resolution", "settings.video.resolution", 1,
            _sizes.Select(z => $"{z.Width} × {z.Height}").ToList(), _sizes.ToList().IndexOf(shown), optionsAreKeys: false));
        resolution.Changed += i => Save(() => (s.WindowWidth, s.WindowHeight) = _sizes[i]);
        resolution.SetEnabled("resolution", s.WindowMode == WindowModeSetting.Windowed);
        Switch(3, "vsync", "settings.video.vsync", 2, s.Vsync, v => s.Vsync = v);
        Row(3, new Choice("max_fps", "settings.video.max_fps", 3, FrameRateKeys, VideoOptions.FrameRateIndex(s.MaxFps))).Changed += i =>
            Save(() => s.MaxFps = VideoOptions.FrameRateLimits[i]);
        Row(3, new Slider("fov", "settings.video.fov", 4, VideoOptions.MinFov, VideoOptions.MaxFov, 5, s.FieldOfView,
            v => v.ToString("0", CultureInfo.InvariantCulture) + "°")).Changed += v => Save(() => s.FieldOfView = v);

        Add(new MenuButton("back", "menu.back", 100), new Rect2((MenuLayout.Width - 300) / 2, PanelRect.End.Y - 96, 300, 46)).Pressed += () => Canvas?.Pop();
        ShowTab(Math.Clamp(tab, 0, _tabs.Length - 1));
    }

    public override bool ShowsBackground => !_overPlay;

    /// <summary>The notice line's text (null: none shown).</summary>
    public string? Notice => _notice;

    public override MenuPage BuildPage()
    {
        var page = Page("settings", tabs: MenuScreenIds.SettingsTabs);
        page.Tab = _tab;
        return page;
    }

    public override void TabChanged(int tab)
    {
        // Leaving the Controls tab gives the required actions without a key their defaults back (Review Focus 2).
        SetNotice(_tab == 0 && tab != 0 ? _controls.Leave() : null, false);
        ShowTab(tab);
        ItemsChanged();
    }

    /// <summary>A capture runs: the Controls tab takes the input.</summary>
    public override bool Capture(InputEvent e) => _tab == 0 && _controls.Capture(e);

    public override void DeviceLost(bool pad, bool captureCancelled)
    {
        if (captureCancelled) SetNotice(Strings.Get("controls.notice.pad_lost"), true);
    }

    /// <summary>The window mode the Video tab shows (a menu check's <c>expect mode</c>).</summary>
    public WindowModeSetting ShownMode => (WindowModeSetting)_mode.Index;

    public override void _EnterTree() => _settings.Changed += ShowSettings;

    /// <summary>Closing the screen leaves the Controls tab too.</summary>
    public override void _ExitTree()
    {
        _settings.Changed -= ShowSettings;
        if (_tab == 0) _controls.Leave();
    }

    /// <summary>The settings changed outside the screen (Alt+Enter while it is open): the Video tab shows the new mode.</summary>
    private void ShowSettings()
    {
        _mode.Show((int)_settings.WindowMode);
        SetItemEnabled("resolution", _settings.WindowMode == WindowModeSetting.Windowed);
    }

    /// <summary>A click on a tab's header selects it (the keys and the pad cycle through <see cref="MenuCommand.NextTab"/>).</summary>
    public override void _GuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click) return;
        for (int i = 0; i < _tabs.Length; i++)
        {
            if (!ToWindow(TabRect(i)).HasPoint(click.Position) || i == _tab) continue;
            if (Canvas?.Top == this && Canvas.Navigator.Top is { } page) page.Tab = i;
            UiSounds.Focus();
            TabChanged(i);
            AcceptEvent();
            return;
        }
    }

    public override void _Draw()
    {
        float s = UiScale;
        if (_overPlay) DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0.01f, 0.03f, 0.75f));
        var panel = ToWindow(PanelRect);
        UiSkin.DrawPanel(this, panel, s);
        UiSkin.DrawText(this, panel.Position + new Vector2(PanelRect.Size.X / 2, 18) * s, Strings.Get("settings.title"), UiSkin.FontSize(30, s),
            UiSkin.Text, HorizontalAlignment.Center, bold: true);
        // The tabs: the shown one lit with an orange bar under it, the others darker (the focus marker stays on the rows).
        for (int i = 0; i < _tabs.Length; i++)
        {
            var rect = ToWindow(TabRect(i));
            UiSkin.DrawButton(this, rect, Strings.Get(TabKeys[i]), i == _tab ? UiSkin.ButtonLook.Normal : UiSkin.ButtonLook.Pressed, s);
            if (i == _tab) DrawRect(new Rect2(rect.Position.X + 12 * s, rect.End.Y + 4 * s, rect.Size.X - 24 * s, 3 * s), UiSkin.Text);
        }
        if (_notice is { } notice)
            UiSkin.DrawText(this, ToWindow(new Rect2(MenuLayout.Width / 2, PanelRect.End.Y - 124, 0, 0)).Position, notice,
                UiSkin.FitSize(notice, UiSkin.FontSize(17, s), RowWidth * s), _noticeDanger ? UiSkin.Danger : UiSkin.Accent, HorizontalAlignment.Center);
        string hint = Strings.Get(_tab == 0 ? "settings.controls.hint" : "settings.hint");
        UiSkin.DrawText(this, ToWindow(new Rect2(MenuLayout.Width / 2, PanelRect.End.Y - 38, 0, 0)).Position, hint,
            UiSkin.FitSize(hint, UiSkin.FontSize(14, s), RowWidth * s), UiSkin.TextDisabled, HorizontalAlignment.Center);
    }

    private static Rect2 TabRect(int i)
    {
        const float gap = 12;
        float width = (RowWidth - 3 * gap) / 4;
        return new Rect2(RowX + i * (width + gap), TabTop, width, TabHeight);
    }

    private void ShowTab(int tab)
    {
        _tab = tab;
        for (int i = 0; i < _tabs.Length; i++)
            foreach (var widget in _tabs[i])
                widget.Visible = i == tab;
        Redraw();
    }

    private void SetNotice(string? text, bool danger)
    {
        _notice = text;
        _noticeDanger = danger;
        Redraw();
    }

    private T Place<T>(int tab, T widget, Rect2 rect) where T : MenuWidget
    {
        Add(widget, rect);
        _tabs[tab].Add(widget);
        return widget;
    }

    private T Row<T>(int tab, T widget) where T : MenuWidget
    {
        Add(widget, new Rect2(RowX, RowTop + widget.Row * RowStep, RowWidth, RowHeight));
        _tabs[tab].Add(widget);
        return widget;
    }

    private void Volume(string id, string labelKey, int row, float value, Action<float> set) =>
        Row(1, new Slider(id, labelKey, row, 0, 2, 0.05f, value)).Changed += v => Save(() => set(v));

    private void Switch(int tab, string id, string labelKey, int row, bool value, Action<bool> set) =>
        Row(tab, new Toggle(id, labelKey, row, value)).Changed += v => Save(() => set(v));

    /// <summary>Applies a change to the settings and saves them (which raises <see cref="Settings.Changed"/>).</summary>
    private void Save(Action change)
    {
        change();
        _settings.Save();
        Redraw();
    }
}
