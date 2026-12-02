using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Game.Controls;
using OniNextgen.Game.Localization;
using OniNextgen.Game.Menus;
using OniNextgen.Game.Saves;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using OniTexture = OniNextgen.Formats.Domain.Texture;

namespace OniNextgen.Game;

/// <summary>
/// Viewer entry point: data folder → start screen (Levels or Characters) → background load → fly-through with debug
/// tools and placed characters, Play (Konoko under the movement controller, the level's scripts running), or the
/// Characters mode. Milestone 6 Task 6: a game from the menus plays from a save slot (<see cref="SaveSlotFiles"/>, three
/// per data set in <c>user://saves-ae/</c> or <c>saves-vanilla/</c>, or under <c>--save-root</c>), whose store holds the
/// continues and whose file is written on the tick a save point is reached and when a level is won; the 5a files
/// <c>checkpoints-ae.json</c> / <c>checkpoints-vanilla.json</c> are only read once, into slot 1. Developer runs
/// (<c>--level</c>, <c>--dev</c>) keep their continues in memory unless <c>--slot=K</c> names a slot; unattended runs
/// never touch the user's slots. The death screen retries from the level's latest save point or restarts it; a won level
/// loads the next one (<see cref="LevelOrder"/>) at save point 0 with nothing carried over. Milestone 6 Task 10: Movies
/// plays the data's videos and the openings of the levels reached, the Training Room a reached level without its scripts
/// (both at Normal with a memory store, writing nothing), and each returns to its list. Task 11: <c>--menu-input</c>
/// runs our own step file against the menus and Play (<see cref="MenuScript"/>, <c>scripts/menu-check.sh</c>).
/// </summary>
public partial class Main : Node3D
{
    /// <summary>
    /// Unattended runs (--exit-after-load, --screenshot, --print-levels) quit with exit code 4 after this long; a script
    /// check gets its game time on top (a window runs it in real time).
    /// </summary>
    private const double BatchTimeoutSeconds = 180;
    private FrameStats? _frameStats;
    private long _frameStamp = System.Diagnostics.Stopwatch.GetTimestamp();
    private bool _frameStatsPrinted;
    private bool _benched;

    private readonly Settings _settings;
    // The player's bindings (milestone 6 Task 9): the input map follows them; the Controls tab edits them.
    private InputBindings _bindings = InputBindings.Defaults();
    private readonly ViewerArgs _args = ViewerArgs.Parse(OS.GetCmdlineUserArgs());
    private readonly Bookmarks _bookmarks = new();
    private GameData? _data;
    private const int MenuOverPlayTick = 30;
    private PauseBook? _pauseBook;
    private GameData? _pauseBookData;
    private System.Text.Encoding? _pauseBookEncoding;
    // The data set's weapons, particle classes and impact tables with their Godot assets: loaded with the first Play.
    private WeaponAssets? _weapons;
    private LevelPicker _picker = null!;
    // The menus (milestone 6): hidden until a screen opens.
    private MenuCanvas _menu = null!;
    // The save slots of the loaded data set (read on first use) and their files (null: kept in memory only, e.g. a batch
    // run without --save-root).
    private SaveSlots? _slots;
    private SaveSlotFiles? _slotFiles;
    // What Play is for (a story game with its slot, a developer run…), the story game's slot, and whether the game came from
    // the menus (the pause menu, the death screen's Quit).
    private PlaySession? _session;
    private SaveSlot? _slot;
    // The story game's snapshot files (null: no slot, or the slots are in memory only); what is left to try of the order running now, the file being tried, the level
    // whose start comes after the last; the carry record and message for the next level's start (spec §6.1).
    private SnapshotFiles? _files;

    /// <summary>The snapshot folder of the last slot played (the menu steps <c>damage</c> and <c>expect autosave</c> reach it from the main menu too).</summary>
    private string? _lastSnapshotFolder;
    private readonly Queue<SnapshotEntry> _restoreTries = new();
    private SnapshotEntry? _restoreTry;
    private int _restoreLevel;
    private RestoreMoment _restoreMoment;
    private CarryRecord? _restoreStartCarry;

    /// <summary>
    /// Where the level played now was last started afresh in this session (not restored): its number and script save point. A death or Restart with no autosave
    /// of the level to go back to starts it there again: Chapter Select's "Syndicate Warehouse" (level 1 at save point 1) comes back to the warehouse, not to the training.
    /// </summary>
    private (int Level, int SavePoint)? _runStart;

    /// <summary>The order running now has handed a file to the world (<see cref="StartFromSnapshot"/>): the world she was in is gone or going.</summary>
    private bool _restoreLeftWorld;

    /// <summary>The file the world she is in was restored from, when the order running now began: a chosen autosave refused before she left it keeps it.</summary>
    private SnapshotEntry? _restoreTryBefore;

    /// <summary>The order running now stands in for a refused chosen autosave: the message follows where it ends (an autosave, or the level's start).</summary>
    private bool _afterChosen;

    /// <summary>The tick of the snapshot <see cref="_restoreTry"/> restored: a death or a loss soon after it makes it a bad restore (<see cref="RestoreChoice.BadRestore"/>).</summary>
    private int _restoredTick;

    /// <summary>The levels whose <c>level-NN</c> is queued in this session: the folder may not show it yet.</summary>
    private readonly HashSet<int> _levelStartsQueued = new();

    /// <summary>Files a bad restore passed over (<see cref="RestoreChoice.BadRestore"/>): no later order of this slot's session tries them.</summary>
    private readonly HashSet<string> _passedOver = new();

    /// <summary>The last file restored, for the menu run's <c>expect restored</c>.</summary>
    private SnapshotEntry? _lastRestored;
    private bool _blackAtStart;
    private CarryRecord? _nextCarry;
    private string? _nextNotice;
    private bool _menuGame;
    // The current main menu (its Continue and Load follow the slots).
    private MainMenu? _mainMenu;
    // --menu with --level: the screen opens over Play once, when the level first starts.
    private bool _menuArgApplied;
    private LoadingScreen _loading = null!;
    private DebugOverlay _overlay = null!;
    private FreeCamera _camera = null!;
    private CharacterMode _characters = null!;
    private PlayMode _play = null!;
    private SparringPanel _sparring = null!;
    private TrainingHint _trainingHint = null!;
    // The Movies entry and the training level last chosen (focused again when their list comes back).
    private string? _lastMovie;
    private int? _lastTraining;
    private bool _flying;
    private int _walkCountdown = -1;
    private readonly Stopwatch _batchClock = Stopwatch.StartNew();
    private BuiltLevel? _level;
    // What Play's level world reads (owns the level's sound file); disposed when Play stops.
    private LevelData? _levelData;
    private int _scriptCheckCountdown = -1;
    private string? _scriptLine;
    private IReadOnlyList<string> _scriptFailures = Array.Empty<string>();
    private LevelCharacterLayer? _levelCharacters;
    private int _levelNumber;
    private MaterialMode _mode = MaterialMode.Normal;
    private bool _charactersLit;
    private bool _startOnly;
    private int _screenshotCountdown = -1;
    // The continues of the development runs that enter a level through its save points (--from-save, --drive, --fights,
    // --saves; spec §7), and the story flags of Play without a slot: in memory, never written.
    private MemoryCheckpointStore? _memoryCheckpoints;
    // The per-run flags (--input, --exec, --spawn, --duel, --range, --script-check…) have been given to their level.
    private bool _argsApplied;
    // --playthrough: parsed with its level; it drives every level Play loads until it ends.
    private Playthrough? _playthrough;

    /// <summary>Levels loaded in this run (the menu step <c>expect loads</c>: a restore within the level loads nothing).</summary>
    private int _levelLoads;

    // The level load's background work and its cancellation (a quit waits for it: _ExitTree).
    private Task? _loadWork;
    private System.Threading.CancellationTokenSource? _loadCancel;

    /// <summary><c>--quit-after</c>: rendered frames since the level began (its world started, she stands in it).</summary>
    private int _framesRun;

    private string? _playthroughLine;
    private IReadOnlyList<string> _playthroughFailures = Array.Empty<string>();
    private int _playthroughCountdown = -1;

    /// <summary>A playthrough's wall-clock allowance on top of <see cref="BatchTimeoutSeconds"/> (it plays whole levels).</summary>
    private const double PlaythroughTimeoutSeconds = 1800;

    /// <summary>A fight sweep's allowance on top of that (it lets every fight of a level run, on a shared machine).</summary>
    private const double FightsTimeoutSeconds = 7200;

    // --menu-input (milestone 6 Task 11): the scripted menu run, the step it is on, the steps passed, the frames the
    // current step has waited, the save point its play step waits for, and its failure.
    private MenuScript? _menuScript;
    private int _menuStep, _menuPassed, _menuFrames;
    private readonly Stopwatch _menuStepClock = new();
    private (int Level, int Saves, Playthrough Run)? _menuPlay;
    private string? _menuFailure;

    /// <summary>A menu run's step (but <c>play</c>, which has the playthrough's allowance) must be done within this many seconds.</summary>
    private const double MenuStepTimeoutSeconds = 120;

    /// <summary>A menu run's expectation must hold within this many frames (a screen comes a frame later), else the step fails.</summary>
    private const int MenuExpectFrames = 120;

    /// <summary><c>wait autosave</c>'s limit: a safe tick can be a whole cutscene away.</summary>
    private const int MenuAutosaveFrames = 3600;
    // Uploads of the current level's characters; cleared and disposed when the level (or its characters) is unloaded.
    private Dictionary<OniTexture, ImageTexture> _characterTextures = new();

    /// <summary>
    /// The settings: <c>--settings=FILE</c>, else <c>user://settings.cfg</c>; a batch run without <c>--settings</c> reads
    /// the player's file but never writes it (milestone 6: checks and screenshots leave the player's settings alone).
    /// </summary>
    // The world environment: the background colour, or the level's sky (SkyView).
    private Godot.Environment _environment = null!;

    public Main() => _settings = Settings.Load(_args.SettingsFile, persist: _args.SettingsFile is not null || !_args.Batch,
        VideoOptions.DefaultMode(OS.HasFeature("template"), _args.Batch, _args.SettingsFile is not null, DisplayServer.GetName() == "headless"));

    public override void _Ready()
    {
        // The build first (demo D1): a log sent with a bug report names the version and commit it came from.
        GD.Print($"Chrysalis {BuildInfo.Label}, Godot {Engine.GetVersionInfo()["string"]}, {OS.GetName()}; log folder: {BuildInfo.LogFolder}");
        RenderingServer.SetDebugGenerateWireframes(true);
        // Our own text (milestone 6): --language for this run, else the [text] language setting, else the OS language.
        Strings.Load(_args.Language ?? _settings.Language);
        AddChild(new WorldEnvironment
        {
            Environment = _environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = SkyView.DefaultBackground,
                // Only lit materials (the characters' lighting toggle) use the ambient light; unshaded ones ignore it.
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.5f, 0.5f, 0.55f),
            },
        });
        _camera = new FreeCamera();
        AddChild(_camera);
        _characters = new CharacterMode();
        AddChild(_characters);
        _characters.ExitRequested += ShowStartScreen;
        _bindings = LoadBindings();
        PlayInput.Register(_bindings);
        MenuInput.Register();
        _play = new PlayMode { Name = GodotNames.Of("Play") };
        AddChild(_play);
        _play.ScriptFinished += OnScriptFinished;
        _play.DuelFailed += message => Fail($"Duel: {message}");
        SoundPlayer.CreateBuses(_args.Mute);
        UiSounds.Attach(this, _settings);
        _play.Sound.Settings = _settings;
        _play.Hud.Settings = _settings;
        // --classic-font and --hud-mirror override the settings for this run only (never saved).
        _settings.OverrideForRun(_args.ClassicFont, _args.HudMirror);
        UiFonts.Classic = _settings.ClassicBitmapFont;
        // The video settings (milestone 6): at start and on every change, in interactive runs only (batch runs keep the
        // project's window, vsync, no frame-rate limit and the 70° camera, so screenshots and FPS checks stay as they were).
        _settings.Changed += ApplySettings;
        ApplySettings();
        // Alt+Enter (fixed): the root's last child, so it sees the key before the menus and Play do (FullScreenKey).
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new FullScreenKey(ToggleFullScreen));
        _settings.Changed += ApplyControls;
        ApplyControls();
        _settings.Changed += ApplyGameplay;
        // Holstered weapons on the body (R-HolsterView): in every run, so a screenshot run's --settings can show them.
        _settings.Changed += () => WeaponView.ShowHolstered = _settings.ShowHolsteredWeapons;
        WeaponView.ShowHolstered = _settings.ShowHolsteredWeapons;
        // The level's fog and draw distance (docs/formats/environment.md "Fog and draw distance"): in every run too, so a
        // screenshot run's --settings can compare them.
        _play.WorldEnvironment = _environment;
        _ = System.Threading.Tasks.Task.Run(() => DepthFog.Shape(1));   // the fog fit's table, off the first level's start
        _settings.Changed += ApplyFog;
        ApplyFog();
        _play.Hud.HelpShown = _args.HudHelp;
        _play.ScreensChanged += UpdatePlayFocus;
        // A story game's death brings her back (spec §6); a developer run's death screen retries from the level's latest save point
        // (stored only with --from-save, --drive, --fights or --saves) or restarts it (a new level world either way).
        _play.DeathFaded += () => Callable.From(OnDeathFaded).CallDeferred();
        _play.Autosaved += OnAutosaved;
        _play.Restored += OnRestored;
        _play.RestoreFailed += failure =>
        {
            (string why, bool other) = (failure.Message, failure is SnapshotVersionException);
            Callable.From(() => OnRestoreFailed(why, other)).CallDeferred();
        };
        _play.DeathChosen += retry => _ = LoadLevelAsync(_levelNumber, play: true, retry ? ActiveCheckpoints.Latest(_levelNumber) ?? 0 : 0);
        _play.DeathQuitChosen += () => Callable.From(() => QuitToMainMenu()).CallDeferred();
        _play.PauseRequested += OpenPauseMenu;
        // A movie is over (its opening ended, or Esc): back to Movies, deferred out of Play's tick.
        _play.CutsceneEnded += () => Callable.From(() => QuitToMainMenu()).CallDeferred();
        _play.CheckpointSaved += OnCheckpointSaved;
        // Deferred: the level is replaced after Play's physics tick has finished with it.
        _play.LevelWon += () => Callable.From(OnLevelWon).CallDeferred();
        _play.PlaythroughEnded += OnPlaythroughEnded;
        _play.RangeFailed += message => Fail($"Range: {message}");
        _play.StartFailed += message => FailLevel(_levelNumber, $"Could not start level {_levelNumber}:\n\n{message}");

        var ui = new CanvasLayer();
        AddChild(ui);
        _overlay = new DebugOverlay
        {
            Camera = _camera, PlayCamera = _play.Camera, PlayStatus = () => _play.Active ? _play.Status : null,
            ScriptStatus = () => _play.Active ? _play.ScriptStatus : null,
        };
        ui.AddChild(_overlay);
        if (_args.NoOverlay) _overlay.Modulate = Colors.Transparent;   // --no-overlay: HUD screenshots
        _settings.Changed += ApplyDeveloperTools;
        _sparring = new SparringPanel { Name = GodotNames.Of("Sparring") };
        ui.AddChild(_sparring);
        _sparring.Bind(_play);
        _trainingHint = new TrainingHint { Name = GodotNames.Of("TrainingHint") };
        ui.AddChild(_trainingHint);
        _loading = new LoadingScreen();
        ui.AddChild(_loading);
        _picker = new LevelPicker();
        ui.AddChild(_picker);
        _picker.LevelChosen += number => _ = LoadLevelAsync(number, play: false);
        _picker.PlayChosen += number => _ = LoadLevelAsync(number, play: true);
        _picker.ChangeFolderRequested += AskForFolder;
        _picker.CharactersRequested += () => _ = EnterCharactersInteractivelyAsync();
        _menu = new MenuCanvas { Name = GodotNames.Of("Menus") };
        AddChild(_menu);
        _menu.Closed += OnMenuClosed;

        StartWithConfiguredFolder();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        // H (or its rebinding, also a pad button): the original HUD help pictures and labels.
        if (e.Hits(PlayInput.HudHelp) && _play.Active && !_picker.Visible && !_characters.Visible)
        {
            _play.Hud.HelpShown = !_play.Hud.HelpShown;
            GetViewport().SetInputAsHandled();
            return;
        }
        // F1 (or its rebinding): the info screen opens, and closes only if it opened this way (hud.md §3.5).
        if (e.Hits(PlayInput.Info))
        {
            if (_menu.Top is PauseTabsScreen { OpenedByInfoKey: true })
            {
                UiSounds.Back();
                _menu.CloseAll();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (InfoMayOpen)
            {
                OpenInfoScreen();
                GetViewport().SetInputAsHandled();
                return;
            }
        }
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (_characters.Visible && key.Keycode != Key.F12) return;   // the Characters mode handles its own keys
        // A game from the menus: the developer keys only with the Developer tools setting (Esc, F10's Training Room
        // panel and F12's screenshot always).
        if (!DeveloperToolsOn && key.Keycode is not (Key.Escape or Key.F10 or Key.F12)) return;
        switch (key.Keycode)
        {
            case Key.Escape when !_play.SkipInProgress && !_play.PauseMenuEnabled && !_menuGame:
                if (_data is not null && !_loading.Visible)
                {
                    _picker.Visible = !_picker.Visible;
                    UpdatePlayFocus();
                }
                break;
            case Key.F8 when _play.Active && !_picker.Visible:
                SetFlying(!_flying);
                break;
            case Key.F10 when _play.Active && !_picker.Visible && _play.SandboxKeys:
                _sparring.Visible = !_sparring.Visible;
                _sparring.Sync();
                UpdatePlayFocus();
                break;
            case Key.F2 when key.ShiftPressed:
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
            // Page Up / Page Down (no Play action uses them by default): the fog mode and the draw distance, for this run
            // (the settings stay; a settings change keeps them unless it is a change of those two settings).
            case Key.Pageup when _play.Active:
                _play.FogMode = DepthFog.Next(_play.FogMode);
                GD.Print($"fog: {DepthFog.ModeName(_play.FogMode)}");
                break;
            case Key.Pagedown when _play.Active:
                _play.DrawDistance = DepthFog.NextDrawDistance(_play.DrawDistance);
                GD.Print($"draw distance: x{_play.DrawDistance:0.#} (far plane {_play.Fog?.Far ?? 0:0} units)");
                break;
            case Key.F3:
                _mode = MaterialModes.Next(_mode);
                if (_level is not null) MaterialModes.Apply(_level.Slots, _mode);
                _overlay.SetMode(_mode);
                break;
            case Key.F4 when _levelCharacters is not null:
                _levelCharacters.SetEnabled(!_levelCharacters.Enabled);
                _overlay.SetCharacters(_levelCharacters.Summary);
                break;
            case Key.F5 when _levelCharacters is not null:
                _levelCharacters.SetLabels(!_levelCharacters.Labels);
                break;
            case Key.F6 when _levelCharacters is not null:
                _startOnly = !_startOnly;
                _levelCharacters.SetStartOnly(_startOnly);
                _overlay.SetCharacters(_levelCharacters.Summary);
                break;
            case Key.F7 when _levelCharacters is not null:
                _charactersLit = !_charactersLit;
                _levelCharacters.SetLit(_charactersLit);
                _play.SetLit(_charactersLit);
                break;
            case Key.F9 when key.ShiftPressed && _level is not null:
                _level.SetNavigationVisible(!_level.NavigationVisible);
                break;
            case Key.F9 when _level is not null:
                _level.SetCollisionVisible(!_level.CollisionVisible);
                _play.SetVolumesVisible(_level.CollisionVisible);   // with the trigger-volume boxes in Play (R-TrigVol)
                break;
            case Key.F11 when _play.Active && !_picker.Visible:
                _play.AiDebugVisible = !_play.AiDebugVisible;   // the AI debug overlay (milestone 5b-1)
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
        // ONI_DATA, then an Oni install around an exported build (the Windows test build is unzipped into the Oni
        // folder; editor runs skip this rule), then the remembered folder, then the picker (DataFolderLookup).
        string? buildFolder = OS.HasFeature("template") ? DataFolderLookup.BuildFolder(OS.GetExecutablePath()) : null;
        var choice = DataFolderLookup.Find(System.Environment.GetEnvironmentVariable("ONI_DATA"), buildFolder, _settings.DataFolder);
        switch (choice.Source)
        {
            case DataFolderSource.Environment:
                GD.Print($"data: from ONI_DATA: {choice.Folder}");
                break;
            case DataFolderSource.NextToExecutable:
                GD.Print($"data: found next to the game ({buildFolder}): {choice.Folder}");
                break;
            case DataFolderSource.Remembered:
                GD.Print($"data: the remembered folder: {choice.Folder}");
                break;
            default:
                GD.Print(buildFolder is null
                    ? "data: no ONI_DATA and no remembered folder"
                    : $"data: no ONI_DATA, no Oni data around the game ({buildFolder}) and no usable remembered folder");
                break;
        }
        if (choice.Folder is { } folder) OpenData(folder, remember: false);
        else if (choice.Message is { } message) Fail(message, AskForFolder);
        else AskForFolder();
    }

    private void AskForFolder()
    {
        if (_args.Batch)
        {
            Fail("No data folder: set ONI_DATA (or put the game into your Oni folder).");
            return;
        }
        GD.Print("data: no folder chosen yet, asking for it (the system's folder picker)");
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
        _weapons = null;
        // Each data set has its own slots and continues.
        _slots = null;
        _slotFiles = null;
        _memoryCheckpoints = null;
        if (remember)
        {
            _settings.DataFolder = folder;
            _settings.Save();
        }
        _overlay.SetData(data.Folder, data.Edition);
        GD.Print($"data: {data.Folder} ({data.Edition}), levels {string.Join(", ", data.LevelNumbers)}");
        _ = FillPickerAsync(data);
        void Continue()
        {
            if (_args.Character is not null) _ = RunCharacterArgsAsync();
            else if (_args.Challenge is { } challenge) StartChallengeFromArgs(challenge);
            else if (_args.Level is int number)
            {
                BeginArgsSession();
                _ = LoadLevelAsync(number, _args.Play, _args.FromSave ?? 0);
            }
            else if (BootFlow.Choose(_args) == StartScreen.MainMenu)
            {
                OpenMenuFromArgs();
                if (_args.MenuInput is not null) BeginMenuRun();
            }
        }
        // R-VIDEO: the intro plays once (milestone 6: [play] intro_seen; vanilla only; never in batch runs or with
        // --no-intro), then the start screen.
        if (!BootFlow.PlaysIntro(_args, _settings.IntroSeen)) Continue();
        else IntroVideo.PlayIfAvailable(this, data.Folder, () =>
        {
            if (File.Exists(Path.Combine(data.Folder, IntroVideo.BinkName)))
            {
                _settings.IntroSeen = true;
                _settings.Save();
            }
            Continue();
        });
    }

    private async Task FillPickerAsync(GameData data)
    {
        try
        {
            _picker.ShowReading(data.Edition);
            if (_menu.Open || BootFlow.Choose(_args) == StartScreen.MainMenu) _picker.Hide();
            var levels = await Task.Run(() => data.LevelNumbers.Select(n => new LevelEntry(n, ReadName(data, n))).ToList());
            if (!ReferenceEquals(data, _data)) return;
            _picker.SetLevels(levels, data.Edition);
            if (_menu.Open || BootFlow.Choose(_args) == StartScreen.MainMenu) _picker.Hide();
            if (_args.Character is not null) _picker.Hide();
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

    /// <summary>
    /// Loads level <paramref name="number"/> behind the loading screen and shows it, or plays it entered at save point
    /// <paramref name="savePoint"/> (the engine variable <c>save_point</c>; its stored continue, if any, is restored by
    /// the level's scripts).
    /// </summary>
    private async Task LoadLevelAsync(int number, bool play, int savePoint = 0, Snapshot? snapshot = null)
    {
        if (_data is not { } data || _loading.Visible) return;
        _picker.Hide();
        StopPlay();
        _levelLoads++;
        _loading.Begin(Strings.Format("loading.level", number));
        var clock = Stopwatch.StartNew();
        LevelData? levelData = null;
        var cancel = new System.Threading.CancellationTokenSource();
        _loadCancel = cancel;
        try
        {
            var armory = _weapons?.Armory;
            var armoryArt = _weapons?.ParticleArt;
            var work = Task.Run(() =>
            {
                // Play loads the data set's armory once, then the level with everything its level world reads (objects,
                // placements and their classes with animations, also the sparring partners', text, sounds and the
                // scripts; milestone 5a); the viewer loads the level only.
                (Armory Armory, IReadOnlyDictionary<string, ParticleArt> Art)? weapons = play && armory is null ? LoadArmory(data) : null;
                var progress = new LoadOptions
                {
                    Progress = p =>
                    {
                        cancel.Token.ThrowIfCancellationRequested();   // the game is quitting (_ExitTree): stop decoding
                        _loading.Report(0.8f * p);
                    },
                };
                var forPlay = play
                    ? LevelDataLoader.Load(data, number, weapons?.Armory ?? armory!, new LevelDataOptions(Scripts: !_args.NoScripts, TextEncoding: _settings.TextEncoding, Load: progress))
                    : null;
                try
                {
                    // The level's environment particle classes (forcefields, lock lights…) need their art too (milestone 5a).
                    var known = weapons?.Art ?? armoryArt;
                    Dictionary<string, ParticleArt>? levelArt = null;
                    if (forPlay?.Particles is { } library)
                    {
                        levelArt = new Dictionary<string, ParticleArt>(WeaponAssets.DecodeParticleArt(data, library, number, known), StringComparer.Ordinal);
                        // Power-up models the level file holds (level 1's LSI).
                        var looks = (weapons?.Armory ?? armory)?.PowerUps ?? Array.Empty<PowerUpLook>();
                        foreach (var (key, value) in WeaponAssets.DecodePowerUpArt(data, looks, number, known)) levelArt.TryAdd(key, value);
                    }
                    cancel.Token.ThrowIfCancellationRequested();
                    return (forPlay?.Level ?? LevelLoader.Load(data, number, progress), forPlay, LoadLevelCharacters(data, number), weapons,
                        levelArt);
                }
                catch
                {
                    forPlay?.Dispose();   // cancelled or failed: nobody gets the level data, so it is let go here
                    throw;
                }
            }, cancel.Token);
            _loadWork = work;
            var loadedAll = await work;
            var (level, loadedData, characters, loadedArmory, loadedLevelArt) = loadedAll;
            levelData = loadedData;
            if (loadedArmory is { } fresh && ReferenceEquals(data, _data)) _weapons = new WeaponAssets(fresh.Armory, fresh.Art);
            if (loadedLevelArt is not null) _weapons?.SetLevelParticleArt(loadedLevelArt);
            long decodeMs = clock.ElapsedMilliseconds;
            ShowLevel(level, characters);
            if (levelData is { Player: null }) throw new InvalidOperationException($"level {number} has no usable player start");
            if (levelData is not null)
            {
                _levelData = levelData;
                levelData = null;
                StartPlay(_levelData, savePoint, snapshot);
                OpenMenuOverPlay();
                // The ruling "Text from the user's files": every decoded string of the level must have its glyphs.
                var missing = UiFonts.Missing(_levelData.Text.AllText);
                GD.Print($"text glyphs missing: {missing.Count}{(missing.Count > 0 ? $" ({string.Concat(missing.Take(40))})" : "")} " +
                         $"({_levelData.Text.Encoding.WebName})");
                UiFonts.SetBitmapFamily(_levelData.Interface.Font, _levelData.Text.Encoding);
                GD.Print($"ui font: {UiFonts.Describe()}; interface: {_levelData.Interface.Art.Count} HUD textures, " +
                         $"{_levelData.Interface.Font.Fonts.Count} bitmap fonts, {_levelData.Interface.Dialogs.Count} dialogs, " +
                         $"{_levelData.Interface.Issues.Count} issues");
                foreach (var issue in _levelData.Interface.Issues) GD.PushWarning($"interface: {issue.Message}");
            }
            long totalMs = clock.ElapsedMilliseconds;

            int issues = level.Issues.Count + characters.Issues.Count;
            GD.Print($"level {number} '{level.Name}': {decodeMs} ms parse+decode, {totalMs} ms total, " +
                     $"{level.Geometry.Groups.Count} groups, {level.Geometry.TriangleCount} triangles, " +
                     $"{level.Textures.Count} textures ({level.Textures.Count(t => t is null)} missing), " +
                     $"{level.Collision.TriangleCount} collision triangles ({level.Collision.HiddenAtStart} quads hidden at start by " +
                     $"{(level.StartScript.SourcePath is { } script ? System.IO.Path.GetFileName(script) : "no start script")}), " +
                     $"{issues} issues, {level.UnresolvedPlaceholders.Count} unresolved placeholders, " +
                     $"{characters.Placements.Count} characters ({characters.Classes.Count} classes, {characters.Unresolved.Count} unresolved)");
            foreach (var issue in level.Issues.Concat(characters.Issues)) GD.PushWarning(issue.Message);
            _overlay.SetLevel(level, totalMs);
            if (_args.ExitAfterLoad) GetTree().Quit(issues == 0 ? 0 : 3);
            else if (_args.ScriptedPlay || _args.Playthrough is not null || _args.Drive is not null || _args.Fights is not null) { }   // the screenshot or the check follows when the run ends
            else if (_args.Screenshot is not null) _screenshotCountdown = _args.SettleFrames; // let rendering settle first
        }
        catch (OperationCanceledException)
        {
            // The game quits: nothing to show (the load's task let its level data go itself).
        }
        catch (Exception ex)
        {
            levelData?.Dispose();
            GD.PushError(ex.ToString());
            FailLevel(number, $"Could not load level {number}:\n\n{ex.Message}");
        }
        finally
        {
            _loadCancel = null;   // before the dispose: _ExitTree must not cancel a disposed source
            cancel.Dispose();
            _loading.End();
        }
    }

    /// <summary>
    /// The data set's weapons, the particle classes they reach and the impact tables (milestone 4b), and the particles'
    /// decoded textures and geometries, timed.
    /// </summary>
    private static (Armory Armory, IReadOnlyDictionary<string, ParticleArt> Art) LoadArmory(GameData data)
    {
        var clock = Stopwatch.StartNew();
        var armory = Armory.Load(data);
        var art = new Dictionary<string, ParticleArt>(WeaponAssets.DecodeParticleArt(data, armory.Particles), StringComparer.Ordinal);
        foreach (var (key, value) in WeaponAssets.DecodePowerUpArt(data, armory.PowerUps)) art.TryAdd(key, value);
        GD.Print($"armory: {armory.Weapons.Count} weapons, {armory.Particles.Classes.Count} particle classes, " +
                 $"{art.Count} particle and power-up textures and geometries in {clock.ElapsedMilliseconds} ms");
        // Expected (R-MissingClass): four classes the weapons name exist in neither data set; printed, not pushed.
        foreach (var warning in armory.Particles.Warnings) GD.Print($"armory: {warning}");
        return (armory, art);
    }

    /// <summary>Lenient: format errors become issues inside the loader; any other failure loses only the characters, never the level.</summary>
    private LevelCharacters LoadLevelCharacters(GameData data, int number)
    {
        try
        {
            return LevelCharactersLoader.Load(data, number, new LoadOptions { Progress = p => _loading.Report(0.8f + 0.2f * p) });
        }
        catch (Exception ex) when (ex is not ObjectDisposedException)
        {
            return EmptyCharacters(new LoadIssue($"level {number} characters: {ex.Message}"));
        }
    }

    /// <summary>No placed characters for the viewer's layer (a failed read; a challenge, whose enemies the director spawns).</summary>
    private static LevelCharacters EmptyCharacters(params LoadIssue[] issues) => new()
    {
        Placements = Array.Empty<CharacterPlacement>(),
        Classes = new Dictionary<string, Character>(),
        Unresolved = Array.Empty<CharacterPlacement>(),
        Issues = issues,
        UnresolvedPlaceholders = Array.Empty<string>(),
    };

    private void ShowLevel(Level level, LevelCharacters characters)
    {
        // Build into locals and swap only on success: a failed build keeps the previous level and its character layer
        // intact, so no field ever points at a freed node.
        var textures = new Dictionary<OniTexture, ImageTexture>();
        var builtLevel = LevelBuilder.Build(level);
        LevelCharacterLayer layer;
        try
        {
            layer = LevelCharacterLayer.Build(characters, textures);
        }
        catch
        {
            builtLevel.Root.QueueFree();
            foreach (var texture in textures.Values) texture.Dispose();
            throw;
        }

        _level?.Root.QueueFree();
        _levelCharacters?.Root.QueueFree();
        foreach (var texture in _characterTextures.Values) texture.Dispose();
        _characterTextures = textures;
        _level = builtLevel;
        _levelCharacters = layer;
        SkyView.Apply(_environment, level.Sky);
        AddChild(_level.Root);
        AddChild(_levelCharacters.Root);
        _levelCharacters.SetStartOnly(_startOnly);
        _levelCharacters.SetLit(_charactersLit);
        _overlay.SetCharacters(_levelCharacters.Summary);
        _levelNumber = level.Number;
        MaterialModes.Apply(_level.Slots, _mode);
        _camera.Frame(_level.Bounds);
        if (_args.Camera is [var x, var y, var z, var yaw, var pitch]) _camera.SetPose(new Vector3(x, y, z), yaw, pitch);
        if (_args.ShowCollision) _level.SetCollisionVisible(true);
        if (_args.ShowNavGrid) _level.SetNavigationVisible(true);
    }

    /// <summary>
    /// Plays the level (Konoko at the player start, armed as placed, the level's weapons and power-ups lying around, its
    /// scripts running unless --no-scripts) with its placed classes as sparring partners; scripted runs take their input
    /// from --input; --script-check records the script check.
    /// </summary>
    /// <param name="snapshot">Restored into the new world instead of starting the level (<see cref="PlayMode.StartRestored"/>).</param>
    private void StartPlay(LevelData data, int savePoint, Snapshot? snapshot = null)
    {
        // A new level (a win, a reload) ends any window the check had open in the world left behind: it cannot be replayed.
        _play.SaveCheck?.Abandon(_play.Level, null, line => GD.Print(line));
        // The per-run flags belong to the level --level names, the first time it starts (not to a level reached by win,
        // a retry or the picker).
        bool fromArgs = !_argsApplied && _args.Level == data.Number;
        _argsApplied |= fromArgs;
        if (fromArgs && _args.Playthrough is { } path)
        {
            try
            {
                _playthrough = Playthrough.Parse(File.ReadAllText(path));
                _playthrough.DataSet = data.Edition == DataEdition.AnniversaryEdition ? "ae" : "vanilla";
            }
            catch (Exception ex) when (ex is FormatException or IOException)
            {
                Fail($"Bad --playthrough: {ex.Message}");
                return;
            }
        }
        if (fromArgs && _args.Drive is { } which)
        {
            // The level completion harness (demo roadmap D2): its start save point, a continue where the scripts save
            // it when none is stored, and a one-step run whose drive plays the level.
            savePoint = ObjectiveDriver.StartSavePoint(data, which);
            if (savePoint > 0 && ActiveCheckpoints.Get(data.Number, savePoint) is null
                && ObjectiveDriver.SaveContinue(data, savePoint) is { } saved)
                ActiveCheckpoints.Put(saved);
            _playthrough = Playthrough.Parse(_args.Walk ? "stage drive\ndrive walk" : "stage drive\ndrive");
            _playthrough.DataSet = data.Edition == DataEdition.AnniversaryEdition ? "ae" : "vanilla";
        }
        if (fromArgs && _args.Fights is { } fightsPoint)
        {
            // The fight sweep: a save point as the harness makes it, the whole level from the start, a stretch from later points.
            savePoint = fightsPoint;
            if (savePoint > 0 && ActiveCheckpoints.Get(data.Number, savePoint) is null
                && ObjectiveDriver.SaveContinue(data, savePoint) is { } saved)
                ActiveCheckpoints.Put(saved);
            int limit = savePoint == 0 ? 90000 : 15000;
            _playthrough = Playthrough.Parse($"stage fights\nfights {limit}{(_args.FightsStand is { } stand ? $" {stand}" : "")}");
            _playthrough.DataSet = data.Edition == DataEdition.AnniversaryEdition ? "ae" : "vanilla";
        }
        InputScript? script = null;
        if (_args.ScriptedPlay && fromArgs)
        {
            try
            {
                script = InputScript.Parse(_args.Input!);
            }
            catch (FormatException ex)
            {
                Fail($"Bad --input: {ex.Message}");
                return;
            }
        }
        // What Play is for (milestone 6): the Training Room plays without the scripts; a movie dismisses the modal screens
        // itself (nobody is at the controls).
        var kind = _session?.Kind ?? PlayModeKind.Developer;
        var options = new LevelWorldOptions
        {
            SavePoint = savePoint, Scripts = !_args.NoScripts && kind is not (PlayModeKind.Training or PlayModeKind.Challenge), Trace = _args.ScriptTrace, Checkpoints = ActiveCheckpoints,
            // Spec §7: save_game stores a continue only for the runs that reach a level's late parts through its save points.
            // Never in a story game, even one a developer flag launched (--slot=K).
            ScriptSavePoints = kind != PlayModeKind.Story
                && (_args.FromSave is not null || _args.Drive is not null || _args.Fights is not null || _args.Saves is not null),
            StoryFlags = _slot ?? (IStoryFlags)ActiveCheckpoints,
            // Modal screens are shown and dismissed by the player; unattended runs dismiss them (unless --keep-modals).
            AutoDismissModals = _args.Batch && !_args.KeepModals || kind == PlayModeKind.Movie,
            Combat = new CombatSettings { DisableFade = !_args.WeaponFade }, FlipLift = _args.FlipLift,
            AutoReload = _settings.AutoReload, OriginalMeleeBuffer = _settings.OriginalMeleeBuffer,
            // R-Difficulty (milestone 6): the session's (a slot's), else --difficulty, else Normal.
            Difficulty = _session?.Difficulty ?? _args.Difficulty ?? Difficulty.Normal,
            // R-Class: a story game's costumes are its slot's (drawn at New Game); a developer run's the fixed seed, or --costume-seed.
            CostumeSeed = _session is { Kind: PlayModeKind.Story } && _slot is { } costumeSlot ? costumeSlot.CostumeSeed : _args.CostumeSeed ?? 0,
            PlayerStart = fromArgs && _args.Spawn is [var x, var y, var z, var degrees]
                ? (new System.Numerics.Vector3(x, y, z), Mathf.DegToRad(degrees))
                : null,
        };
        _play.SetArmory(_weapons ?? new WeaponAssets(Armory.Empty), data.Placements);
        _play.Kind = kind;
        if (snapshot is not null) _play.StartRestored(data, options, _characterTextures, _level, snapshot);
        else
        {
            _restoreTry = null;   // a start, not a restore: no quick death to watch for
            _runStart = (data.Number, savePoint);
            _play.Start(data, options, _characterTextures, script, _args.Play && fromArgs ? _args.Orbit : null, _level);
            _play.StartCarry = _nextCarry;
        }
        _nextCarry = null;
        if (kind != PlayModeKind.Challenge) _play.WarmCapture();   // behind the loading screen (spec §8.8); a challenge never captures (challenge spec §4)
        _play.WarmClasses();
        // She comes back out of the black, with no frames of the level without her.
        if (_blackAtStart) _play.HoldBlack();
        _blackAtStart = false;
        _play.SetClasses(data.Placements.Select(p => p.ClassName).Distinct(StringComparer.Ordinal)
            .Where(data.Classes.ContainsKey).Select(name => data.Classes[name]).ToList());
        if (fromArgs && _args.ScriptCheck is { } seconds)
            _play.ScriptCheck = new ScriptCheck(_play.Level!, seconds * 60, ScriptCheck.AllowedStubs, strict: true,
                ScriptCheck.IsModLevel(data.Edition, data.Number, data.ScriptsReplacedMod is not null));
        if (_args.Aggression is { } aggression) _play.Roster.SetAggression(aggression);
        if (_args.Passive) _play.Roster.SetPassive(true);
        _play.PartnerHealthPercent = fromArgs ? _args.PartnerHealth : null;
        _play.ImpactStormRate = fromArgs ? _args.ImpactStorm : 0;
        if (fromArgs && _args.Duel is { } duel) _play.StartDuel(duel);
        if (fromArgs && _args.DuelAi is { } duelAi) _play.StartDuel(duelAi, ai: true);
        if (fromArgs && _args.LayOutWeapons) _play.LayOutWeaponsWhenPlaced();
        if (fromArgs && _args.Range is { } range)
        {
            if (_args.Weapon is not { } weapon)
            {
                Fail("--range needs --weapon=NAME");
                return;
            }
            _play.StartRange(range, weapon, _args.PartnerWeapon, _args.Partners, _args.RangeAiCombat);
        }
        _play.Playthrough = _playthrough;
        _play.WalkTrace = _args.WalkTrace;
        _play.WalkStartOnly = _args.WalkStartOnly;
        if (fromArgs)
        {
            // Task 12: saves-check's run (--saves: the check rides along the sweep, and she accepts a neutral's talk), --save-every.
            _play.SaveCheck = _args.Saves is not null || _args.SavesCheck ? new SaveCheck(_args.SavesSeed, _args.SavesWindow) : null;
            // Developer's aids: ONI_SAVES_DUMP=DIR keeps both snapshots of a window that parted, to compare in a test (the deep compare says
            // where); ONI_SAVES_TRACE_TICK=T keeps both worlds after tick T too.
            if (_play.SaveCheck is { } traced && int.TryParse(System.Environment.GetEnvironmentVariable("ONI_SAVES_TRACE_TICK"), out int traceTick))
                traced.TraceTick = traceTick;
            if (_play.SaveCheck is { } check && System.Environment.GetEnvironmentVariable("ONI_SAVES_DUMP") is { Length: > 0 } dump)
                check.Mismatched = (window, run, replay) =>
                {
                    Directory.CreateDirectory(dump);
                    string name = $"level{data.Number}-{(data.Edition == DataEdition.AnniversaryEdition ? "ae" : "vanilla")}-s{_args.Saves}-{window}";
                    File.WriteAllBytes(Path.Combine(dump, name + "-run.snap"), run);
                    File.WriteAllBytes(Path.Combine(dump, name + "-replay.snap"), replay);
                };
            _play.SaveEvery = _args.SaveEvery;
            _play.ResetEvery = _args.ResetEvery;
            if (_playthrough is not null && _args.Saves is not null) _playthrough.AcceptTalks = true;
        }
        _play.ScriptedLook = fromArgs && _args.Look is [var lookX, var lookY] ? new Vector2(lookX, lookY) : null;
        _play.ExecLines = fromArgs ? _args.Exec : Array.Empty<(int, string)>();
        _play.KeepConsolesOnly = _args.KeepConsolesOnly;
        if (fromArgs && _args.Labels) _play.LabelsVisible = true;
        if (fromArgs && _args.AiDebug) _play.AiDebugVisible = true;
        // Play from the menus: Esc and the pad's Start open the pause menu, the death screen offers the main menu (a movie
        // has no pause menu: Esc leaves it).
        _play.PauseMenuEnabled = _play.OffersQuit = _menuGame;
        if (kind == PlayModeKind.Movie) _play.PauseMenuEnabled = false;
        ApplyDeveloperTools();
        GD.Print($"play: level {data.Number} at save point {savePoint}, {options.Difficulty}" +
                 (kind is PlayModeKind.Training or PlayModeKind.Movie or PlayModeKind.Challenge ? $", {kind}" : "") +
                 (ActiveCheckpoints.Latest(data.Number) is { } latest ? $" (latest stored: {latest})" : ""));
        _play.SetLit(_charactersLit);
        _levelCharacters?.SetPlayerHidden(true);
        // With scripts the world spawns the level's characters: the viewer's static placements would stand beside them
        // (F4 still shows them). The Training Room is an empty level: no statues either.
        if (!_args.NoScripts || kind is PlayModeKind.Training or PlayModeKind.Challenge) _levelCharacters?.SetEnabled(false);
        if (_levelCharacters is not null) _overlay.SetCharacters(_levelCharacters.Summary);
        _flying = false;
        _camera.Current = false;
        UpdatePlayFocus();
    }

    /// <summary>
    /// The data set's save slots, read on first use (the ruling "Slot file"): from <c>--save-root</c>, else from the
    /// game's user folder in an interactive run; a batch run without <c>--save-root</c> keeps three empty slots in memory
    /// and writes nothing, so no check touches the player's saves.
    /// </summary>
    private SaveSlots Slots
    {
        get
        {
            if (_slots is not null) return _slots;
            if (_data is null) return SaveSlots.None();
            string? root = _args.SaveRoot ?? (_args.Batch ? null : ProjectSettings.GlobalizePath("user://"));
            if (root is not null)
            {
                var files = new SaveSlotFiles(root, _data.Edition, w => GD.PushWarning(w));
                try
                {
                    _slots = files.LoadAll();
                    _slotFiles = files;
                    GD.Print($"slots: {files.Folder}: " + string.Join(", ", _slots.All.Select(s => $"{s.Number} {s.State}")));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    GD.PushWarning($"{files.Folder}: {ex.Message}; the slots stay in memory");
                }
            }
            return _slots ??= SaveSlots.None();
        }
    }

    /// <summary><c>save_game</c> stored a continue (development runs only: <see cref="LevelWorldOptions.ScriptSavePoints"/>).</summary>
    private void OnCheckpointSaved(Checkpoint saved) => GD.Print($"checkpoint: level {saved.Level} save point {saved.SavePoint}");

    /// <summary>
    /// The slot of the story game changed (an autosave, a won level, a story flag): the play time since the last write is
    /// added and its file is written. Nothing is written once the session has ended or when the slots are in memory only.
    /// </summary>
    private void WriteSlot(SaveSlot slot)
    {
        if (_session is not { WritesSlot: true } session || session.SlotNumber != slot.Number) return;
        slot.AddPlayTime(session.TakePlaySeconds());
        WriteSlotFile(slot);
    }

    private void WriteSlotFile(SaveSlot slot)
    {
        if (_slotFiles is null) return;
        try
        {
            _slotFiles.Write(slot);
            GD.Print($"slot {slot.Number}: written ({(slot.Last is { } last ? $"level {last}" : "nothing reached")}, " +
                     $"{slot.Difficulty}, {slot.PlaySeconds:0} s)");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            GD.PushWarning($"slot {slot.Number}: not written: {ex.Message}");
        }
    }

    /// <summary>
    /// A story game in slot <paramref name="number"/> from the menus (New Game, a level of Chapter Select in a new game): Play uses
    /// the slot's story flags and difficulty, and the slot is written as the game goes. The level starts from its start, or afresh at the script
    /// save point <paramref name="savePoint"/> (Chapter Select's "Syndicate Warehouse", <see cref="ChapterEntry.Warehouse"/>).
    /// </summary>
    private void StartStory(int number, int level, int savePoint = 0)
    {
        BeginStory(number);
        _ = LoadLevelAsync(level, play: true, savePoint);
    }

    private void BeginStory(int number)
    {
        BeginSlotSession(number);
        _menuGame = true;
        _overlay.SetHelpVisible(false);
        ApplyDeveloperTools();
        _menu.CloseAll();
    }

    private void BeginSlotSession(int number)
    {
        var slot = Slots[number];
        _runStart = null;
        _session = new PlaySession(PlayModeKind.Story, number, slot.Difficulty);
        SetSlot(slot);
        DropFiles();
        _files = _slotFiles is null ? null : new SnapshotFiles(_slotFiles.SnapshotFolder(number), m => GD.PushWarning(m));
        _lastSnapshotFolder = _files?.Folder;
        _files?.CleanUp();
    }

    /// <summary>The story game's slot (null: none); a story flag set in play writes its file at once (<see cref="SaveSlot.FlagChanged"/>).</summary>
    private void SetSlot(SaveSlot? slot)
    {
        if (_slot is not null) _slot.FlagChanged -= WriteSlot;
        _slot = slot;
        if (slot is not null) slot.FlagChanged += WriteSlot;
    }

    /// <summary>The slot's files go (a quit, another session): the writes queued so far reach the disk first, so none lands after the folder was cleared.</summary>
    private void DropFiles()
    {
        _files?.Flush();
        _files = null;
        _levelStartsQueued.Clear();
        _passedOver.Clear();
    }

    /// <summary>What is on disk now, the queued writes included; nothing without a slot.</summary>
    private IReadOnlyList<SnapshotEntry> SnapshotsNow()
    {
        if (_files is null) return Array.Empty<SnapshotEntry>();
        _files.Flush();
        return _files.List();
    }

    /// <summary>When she comes back, for what the order's tries may do: a death's (and Restart's) files must be of this level; Continue and Chapter Select ask before spec §6.1.</summary>
    private enum RestoreMoment { Death, Continue, Chapter, Chosen }

    /// <summary>Tries <paramref name="order"/> (<see cref="NextRestore"/>), and after the last the start of <paramref name="level"/>.</summary>
    /// <param name="afterChosen">The order stands in for a chosen Earlier autosave the world refused (<see cref="ChosenRefused"/>): where it ends, a message says so.</param>
    private void RunRestoreOrder(IReadOnlyList<SnapshotEntry> order, int level, RestoreMoment moment, CarryRecord? atStart = null, bool afterChosen = false)
    {
        _restoreTries.Clear();
        foreach (var entry in order) _restoreTries.Enqueue(entry);
        _restoreLevel = level;
        _restoreMoment = moment;
        _restoreStartCarry = atStart;
        _restoreLeftWorld = false;
        _restoreTryBefore = _restoreTry;
        _afterChosen = afterChosen;
        _nextCarry = null;
        _nextNotice = null;
        NextRestore();
    }

    /// <summary>
    /// The next file of the order: read, parsed, its game version in the log, then within the level <see cref="PlayMode.StartRestored"/>, which ends in
    /// <see cref="OnRestoreFailed"/> if the world refuses it. Another format version goes to spec §6.1. A file that does not read, or a death's file of another
    /// level, is warned about, kept and passed over.
    /// </summary>
    private void NextRestore()
    {
        _blackAtStart = true;
        while (_restoreTries.TryDequeue(out var entry))
        {
            _restoreTry = entry;
            try
            {
                var snapshot = Snapshot.Parse(File.ReadAllBytes(entry.Path));
                if (!_data!.LevelNumbers.Contains(snapshot.Level)) throw new SnapshotException($"it is of level {snapshot.Level}, which this data set lacks");
                if (_restoreMoment == RestoreMoment.Death && snapshot.Level != _restoreLevel)
                {
                    // A rolling save whose carry record was lost lists as level 0: a death must not send her to another level.
                    GD.PushWarning($"{entry.Path}: of level {snapshot.Level}, not {_restoreLevel}: passed over, kept on disk");
                    continue;
                }
                GD.Print($"restore: {Path.GetFileName(entry.Path)}, game version {snapshot.GameVersion}, level {snapshot.Level}, tick {snapshot.Tick}");
                _restoredTick = snapshot.Tick;
                StartFromSnapshot(snapshot);
                return;
            }
            catch (SnapshotVersionException e)
            {
                OlderVersion(entry, e.Message);
                return;
            }
            catch (Exception e) when (e is SnapshotException or IOException or UnauthorizedAccessException)
            {
                GD.PushWarning($"{entry.Path}: damaged, kept on disk: {e.Message}");
            }
        }
        _restoreTry = null;
        if (_restoreMoment == RestoreMoment.Chosen)
        {
            ChosenRefused();
            return;
        }
        // A death's (or Restart's) start is where this run of the level began (the warehouse, say); Continue's and Chapter Select's the level's start.
        int point = _restoreMoment == RestoreMoment.Death && _runStart is { } run && run.Level == _restoreLevel ? run.SavePoint : 0;
        GD.Print($"restore: level {_restoreLevel} from its start{(point > 0 ? $" at save point {point}" : "")}{(_restoreStartCarry is null ? "" : ", with what she carried")}");
        _nextCarry = _restoreStartCarry;
        // Every fallback of a refused chosen autosave failed too (review fix round 1): the message says the level starts again.
        if (_afterChosen) _nextNotice ??= "save.chosen_refused_start";
        _ = LoadLevelAsync(_restoreLevel, play: true, point);
    }

    /// <summary>The current level's restore reuses what is loaded, with no loading screen (the bench of the plan's slice: well under <see cref="PlayMode.RestoreTargetSeconds"/>); another level loads first.</summary>
    private void StartFromSnapshot(Snapshot snapshot)
    {
        _restoreLeftWorld = true;
        if (_play.Active && _levelData is { } data && data.Number == snapshot.Level && _level is not null) StartPlay(data, 0, snapshot);
        else _ = LoadLevelAsync(snapshot.Level, play: true, 0, snapshot);
    }

    /// <summary>
    /// Spec §6.1, a save of another format version: from the main menu (Continue, Chapter Select) the menu asks first, and No goes back to it; in play
    /// (a death, Restart) she starts at once and the menu says so after.
    /// </summary>
    private void OlderVersion(SnapshotEntry entry, string why)
    {
        _restoreTries.Clear();
        if (_restoreMoment is not (RestoreMoment.Continue or RestoreMoment.Chapter))
        {
            StartOlderVersion(entry, why, notice: true);
            return;
        }
        GD.PushWarning($"{entry.Path}: from another version: {why}; asking");
        _blackAtStart = false;
        _menu.Show(Confirm.Ask("save.older_title", CarryOf(entry) is null ? "save.older_version_nothing" : "save.older_version",
            () => StartOlderVersion(entry, why, notice: false), () => QuitToMainMenu()));
        UpdatePlayFocus();
    }

    /// <summary>The carry record of <paramref name="entry"/> if its level is in this data set.</summary>
    private CarryRecord? CarryOf(SnapshotEntry entry) => entry.Carry is { } read && _data!.LevelNumbers.Contains(read.Level) ? read : null;

    /// <summary>Spec §6.1: she starts the level she was on with the carry record's health and inventory; a suspend save is spent by it.</summary>
    private void StartOlderVersion(SnapshotEntry entry, string why, bool notice)
    {
        GD.PushWarning($"{entry.Path}: from another version, kept on disk: {why}");
        _menu.CloseAll();
        _blackAtStart = true;
        _restoreTries.Clear();
        _restoreTry = null;
        if (entry.Kind == SnapshotKind.Suspend) _files?.Delete(entry);
        var carry = CarryOf(entry);
        RestoreStoryFlags(entry.Carry);
        _nextCarry = carry;
        _nextNotice = !notice ? null : carry is null ? "save.older_notice_nothing" : "save.older_notice";
        _ = LoadLevelAsync(carry?.Level ?? _restoreLevel, play: true);
    }

    /// <summary>Spec §6.1's message (or a refused Earlier autosave's, <see cref="ChosenRefused"/>), once she stands in the level: a menu pauses Play, and the level must have begun behind it.</summary>
    private void ShowRestoreNotice()
    {
        if (_nextNotice is not { } notice || _play.Player is null || _loading.Visible || _menu.Open) return;
        _nextNotice = null;
        _menu.Show(Confirm.Tell(notice is "save.chosen_refused_notice" or "save.chosen_refused_start" ? "save.chosen_refused_title" : "save.older_title", notice));
        UpdatePlayFocus();
    }

    /// <summary>
    /// The world refused the file (<see cref="PlayMode.RestoreFailed"/>): as any other damaged file, or spec §6.1. It takes the message, not the
    /// exception: the warning prints its stack, and the checks fail a log line naming an exception type (found by Task 12's chapter-damaged run).
    /// </summary>
    private void OnRestoreFailed(string why, bool otherVersion)
    {
        if (otherVersion && _restoreTry is { } entry)
        {
            OlderVersion(entry, why);
            return;
        }
        GD.PushWarning($"{_restoreTry?.Path ?? "a snapshot"}: damaged, kept on disk: {why}");
        // Passed over for the rest of this slot's session too (final review I1): a death's or Restart's order does not try it again.
        if (_restoreTry is { } refused) _passedOver.Add(refused.Path);
        NextRestore();
    }

    /// <summary>
    /// An autosave chosen from Earlier autosave was refused (final review minor 5): never the level's start while her autosaves are there. Refused
    /// before the world was left (the file no longer reads, its level is not in the data set), she is back in the pause menu where she was, with a
    /// message; refused by the world (which was then left), the death order of the level she was in takes over, and a message says so.
    /// </summary>
    private void ChosenRefused()
    {
        if (!_restoreLeftWorld && _play.Active && _play.Player is not null)
        {
            GD.Print("restore: the chosen autosave was refused; back to the pause menu");
            _blackAtStart = false;
            _restoreTry = _restoreTryBefore;   // still the world's: a quick death after its restore is still one
            ShowPauseMenu();
            _menu.Push(Confirm.Tell("save.chosen_refused_title", "save.chosen_refused"));
            return;
        }
        var order = RestoreChoice.ForDeath(SnapshotsNow(), _restoreLevel, _passedOver);
        GD.Print($"restore: the chosen autosave was refused; {(order.Count == 0 ? "the level's start" : "her newest autosave")} instead");
        RunRestoreOrder(order, _restoreLevel, RestoreMoment.Death, afterChosen: true);
    }

    /// <summary>
    /// A save came back: the slot's story flags become those it recorded when it was made (its carry record; the user's ruling via review, 2026-11-13), so
    /// a flag of a timeline she left (level 18's Griffin choice before an earlier level-18 autosave) cannot pick level 19's ending. A carry record from
    /// before the flags, or one that does not read, recorded none: the flags stay, with a line in the log.
    /// </summary>
    private void RestoreStoryFlags(CarryRecord? carry)
    {
        if (_session is not { WritesSlot: true } || _slot is not { } slot) return;
        if (carry?.StoryFlags is not { } flags)
        {
            GD.Print("restore: the save recorded no story flags; the slot's stay");
            return;
        }
        if (!slot.RestoreStoryFlags(flags)) return;
        GD.Print($"restore: story flags set back to the save's ({(flags.Count == 0 ? "none" : string.Join(", ", flags.Select(f => $"{f.Key}={f.Value}")))})");
        WriteSlot(slot);
    }

    /// <summary>
    /// The world took the file (<see cref="PlayMode.Restored"/>): a suspend save is spent (spec §5.3). A chosen Earlier autosave becomes her retry point (the
    /// user's ruling, 2026-11-12, final review minor 6): the rolling autosaves newer than it, the timeline she chose to leave, are deleted, so a death, Restart
    /// and Continue go back to it, and the autosaves after it roll on as usual.
    /// </summary>
    private void OnRestored()
    {
        _lastRestored = _restoreTry;
        RestoreStoryFlags(_restoreTry?.Carry);
        // A refused chosen autosave's fallback took a file: shown once she stands in the level (ShowRestoreNotice).
        if (_afterChosen) _nextNotice ??= "save.chosen_refused_notice";
        if (_restoreMoment == RestoreMoment.Chosen && _restoreTry is { Kind: SnapshotKind.Rolling } chosen && _files is not null)
        {
            // Its level is the slot's last first (review fix round 1): with the newer files gone, Continue must come back to this level, not to one she left.
            if (_session is { WritesSlot: true } && _slot is { } slot && _play.Level is { } world)
            {
                slot.Reach(world.Data.Number, DateTimeOffset.UtcNow);
                WriteSlot(slot);
            }
            foreach (var left in RestoreChoice.LeftBehind(SnapshotsNow(), chosen))
            {
                _files.Delete(left);
                // Its name comes back with the next autosave (one past the chosen): a pass-over of the old file must not skip the new one.
                _passedOver.Remove(left.Path);
                GD.Print($"restore: {Path.GetFileName(left.Path)} deleted, newer than the chosen {Path.GetFileName(chosen.Path)}");
            }
        }
        if (_restoreTry is not { Kind: SnapshotKind.Suspend } suspend || _files is null) return;
        _files.Delete(suspend);
        GD.Print($"restore: {Path.GetFileName(suspend.Path)} deleted");
    }

    /// <summary>
    /// A story game's death has faded (spec §6): this level's newest autosave, older ones, its first, else its start. Lost within
    /// <see cref="RestoreChoice.QuickDeathTicks"/> of a restore, she is not sent back to the same file: the order goes on past it.
    /// </summary>
    private void OnDeathFaded()
    {
        if (!_play.Active) return;
        if (_session?.Kind == PlayModeKind.Challenge)
        {
            ShowChallengeResults();   // a challenge has no autosaves to go back to (challenge spec §4)
            return;
        }
        var all = SnapshotsNow();
        // The world stands still under the fade: its tick is the loss's.
        if (_restoreTry is { } restored && _play.Level is { } world && RestoreChoice.BadRestore(_restoredTick, _play.DiedAt, world.Tick))
        {
            GD.PushWarning($"{restored.Path}: {(_play.DiedAt is { } died ? $"she died {died - _restoredTick} ticks" : "she lived, but the level was lost")} " +
                           $"after it was restored (lost {world.Tick - _restoredTick} after): passed over for this session, kept on disk");
            _passedOver.Add(restored.Path);
            RunRestoreOrder(RestoreChoice.AfterQuickDeath(all, _levelNumber, restored, _passedOver), _levelNumber, RestoreMoment.Death);
            return;
        }
        RunRestoreOrder(RestoreChoice.ForDeath(all, _levelNumber, _passedOver), _levelNumber, RestoreMoment.Death);
    }

    /// <summary>
    /// A level of Chapter Select: its first autosave, else its start, in that slot's game. The slot's suspend save is spent, and the chosen level becomes
    /// the slot's last (play-through 6, level 19): she left that moment for another level, so Continue must bring her back to the level she plays now,
    /// not to the one she quit (a stale suspend save of level 18 waited behind level 19's play, and would have come back first once level 18 was last again).
    /// A row with a <paramref name="savePoint"/> (level 1's "Syndicate Warehouse", the original's load-menu entry) always starts the level afresh there, never
    /// from the kept first autosave; the slot's bookkeeping is the same.
    /// </summary>
    private void StartChapter(int number, int level, int savePoint = 0)
    {
        BeginStory(number);
        var all = SnapshotsNow();
        foreach (var suspend in all.Where(e => e.Kind == SnapshotKind.Suspend))
        {
            _files!.Delete(suspend);
            GD.Print($"chapter: {Path.GetFileName(suspend.Path)} of level {suspend.Level} deleted, superseded by level {level}");
        }
        if (_session is { WritesSlot: true } && _slot is { } slot && slot.Last != level)
        {
            slot.Reach(level, DateTimeOffset.UtcNow);
            WriteSlot(slot);
        }
        if (savePoint > 0)
        {
            _ = LoadLevelAsync(level, play: true, savePoint);
            return;
        }
        RunRestoreOrder(RestoreChoice.ForChapter(all, level), level, RestoreMoment.Chapter);
    }

    /// <summary>
    /// Spec §5: an autosave was captured. The level's first goes to <c>level-NN</c> too, kept for Chapter Select; every one rolls. The slot reaches the
    /// level (its <see cref="SaveSlot.Last"/>: Continue goes back to it) and is written, so Continue compares its time.
    /// </summary>
    private void OnAutosaved(Snapshot snapshot, AutosaveKind kind)
    {
        if (_files is null || _session is not { WritesSlot: true } || _slot is not { } slot || _play.Level is not { } world) return;
        var now = DateTimeOffset.UtcNow;
        int level = world.Data.Number;
        slot.Reach(level, now);
        WriteSlot(slot);
        var carry = CarryRecord.Of(world, BuildInfo.Label, slot.Difficulty, slot.PlaySeconds, now, slot.StoryFlags);
        byte[] bytes = snapshot.ToBytes();
        bool first = !_levelStartsQueued.Contains(level) && RestoreChoice.NeedsLevelStart(_files.List(), level, SnapshotFiles.Examine);
        if (!first) _levelStartsQueued.Add(level);   // a good (or damaged) one is there: not looked at again this session
        if (first)
        {
            WriteSnapshot(SnapshotKind.LevelStart, level, bytes, carry);
            _levelStartsQueued.Add(level);
        }
        WriteSnapshot(SnapshotKind.Rolling, level, bytes, carry);
        // A new retry point: a death from here on is not a quick death after the restore.
        _restoreTry = null;
        GD.Print($"autosave: {kind} queued, {bytes.Length / 1024} KiB{(first ? ", and as the level's first" : "")}");
    }

    /// <summary>
    /// Queues a snapshot file of the story game. A new retry point (<see cref="CheckpointNotice.ShowsFor"/>: not the suspend save) shows the
    /// checkpoint message once it is on disk: the writing task's callback is deferred to the main thread; a failed write shows nothing (its warning stays).
    /// </summary>
    private void WriteSnapshot(SnapshotKind kind, int level, byte[] bytes, CarryRecord carry)
    {
        var files = _files!;
        Action? written = CheckpointNotice.ShowsFor(kind) ? () => Callable.From(() => OnCheckpointWritten(files, kind, level)).CallDeferred() : null;
        files.Write(kind, level, bytes, carry, AutosaveRules.RollingCount, written);
    }

    /// <summary>A retry point is on disk: the message, unless that story game has ended meanwhile (a quit, another session).</summary>
    private void OnCheckpointWritten(SnapshotFiles files, SnapshotKind kind, int level)
    {
        if (!ReferenceEquals(files, _files) || !_play.Active || _play.Level?.Data.Number != level) return;
        _play.Hud.ShowCheckpoint();
        GD.Print($"autosave: checkpoint message shown ({kind}, level {level}, written)");
    }

    /// <summary>Spec §5.3: the pause menu's quit writes a suspend save when <see cref="PlayMode.CanSuspend"/>, and waits for it; the slot is written with it.</summary>
    private void WriteSuspend()
    {
        if (_files is null || _session is not { WritesSlot: true } || _slot is not { } slot || _play.Level is not { } world) return;
        if (!_play.CanSuspend)
        {
            GD.Print($"suspend: not written (a cutscene, screen, fade or skip): tick {world.Tick}, cutscene {world.Cutscene.InCutscene}, input {world.InputLock.InputEnabled}, modal {world.Modal?.Kind}, fading {world.Cutscene.Fading}, skip {_play.SkipInProgress}, alive {_play.Player?.Alive}, outcome {world.Outcome}");
            return;
        }
        var now = DateTimeOffset.UtcNow;
        slot.Reach(world.Data.Number, now);
        WriteSlot(slot);
        var snapshot = _play.CaptureNow();
        WriteSnapshot(SnapshotKind.Suspend, world.Data.Number, snapshot.ToBytes(), CarryRecord.Of(world, BuildInfo.Label, slot.Difficulty, slot.PlaySeconds, now, slot.StoryFlags));
        _files.Flush();
        GD.Print($"suspend: level {world.Data.Number} tick {world.Tick} written");
    }

    /// <summary>
    /// <c>--level</c>: a developer run in memory, or with <c>--slot=K</c> slot K's game (its autosaves, story flags and difficulty).
    /// </summary>
    private void BeginArgsSession()
    {
        _session = PlaySession.Developer(_args.Difficulty ?? Difficulty.Normal);
        SetSlot(null);
        DropFiles();
        if (_args.Slot is not { } number) return;
        if (Slots[number].State == SlotState.Ready) BeginSlotSession(number);
        else GD.PushWarning($"--slot={number}: slot {number} holds no game ({Slots[number].State}); playing without a slot");
    }

    /// <summary>
    /// The playthrough ended: its line is taken now (the FPS after --settle frames with a window); failures are a failed
    /// step, script errors, stubs outside <see cref="ScriptCheck.AllowedStubs"/> and, with a window, FPS below 60. With
    /// --screenshot a finished run saves the picture after --settle frames instead (exit 0, or 9 after script errors or
    /// stubs outside the allow-list, printed as failures).
    /// </summary>
    private void OnPlaythroughEnded()
    {
        if (_playthrough is null) return;   // a menu run's play step: it watches its playthrough itself
        var run = _playthrough;
        _playthrough = null;
        if (run.Driver is { } driver)
        {
            // The harness's run: its line and what a stall found; the check script judges them (exit 0).
            foreach (var detail in driver.Details) GD.Print($"levels detail {detail}");
            if (driver.Walk)
                foreach (var line in driver.WalkLines) GD.Print(line);
            if (driver is { Sweep: { } sweep, World: { } swept })
                foreach (var line in sweep.Lines(swept, driver))
                {
                    GD.Print(line);
                    // saves-check runs the later save points the sweep names, under the check's own name.
                    if (_args.Saves is not null && line.StartsWith("fights saves ", StringComparison.Ordinal)) GD.Print("saves points " + line["fights saves ".Length..]);
                }
            if (_play.SaveCheck is { } check) PrintSaveCheck(check, driver.DataSet, driver.Level, driver.StartPoint, driver.Ticks, driver.Errors);
            if (_args.SaveEvery is { } every) GD.Print($"saves every {every}: restores={_play.SaveEveryRestores}");
            _playthroughFailures = run.Failed ? new[] { run.Status } : Array.Empty<string>();
            _playthroughLine = driver.Line;
            _playthroughCountdown = DisplayServer.GetName() == "headless" ? 1 : _args.SettleFrames;
            return;
        }
        var failures = new List<string>();
        if (!run.Finished) failures.Add(run.Status);
        if (run.Errors > 0) failures.Add($"{run.Errors} script error(s)");
        if (run.StubsUsed.Where(s => !ScriptCheck.AllowedStubs.Contains(s)).Order(StringComparer.Ordinal).ToList() is { Count: > 0 } stubs)
            failures.Add("stubs outside the allow-list: " + string.Join(", ", stubs));
        _playthroughFailures = failures;
        if (_args.Screenshot is not null && run.Finished)
        {
            // A screenshot of where the route ends (Task 32's pictures): the world stands still, the view settles.
            GD.Print(run.Line);
            foreach (var failure in failures) GD.Print($"playthrough check failed: {failure}");
            _screenshotCountdown = _args.SettleFrames;
            return;
        }
        _playthroughLine = run.Line;
        foreach (var skip in run.Skips) GD.Print($"playthrough skip {skip}");
        // saves-check's scenes: the check rode a playthrough (--saves-check).
        if (_play.SaveCheck is { } scene) PrintSaveCheck(scene, run.DataSet, run.FirstLevel, _args.FromSave ?? 0, run.Ticks, run.Errors);
        _playthroughCountdown = DisplayServer.GetName() == "headless" ? 1 : _args.SettleFrames;
    }

    /// <summary>The check's lines (Task 12): what was live at its save moments, what capture and restore cost, and the run's totals.</summary>
    private void PrintSaveCheck(SaveCheck check, string set, int level, int start, int ticks, int errors)
    {
        foreach (var line in check.CoverLines(set, level, start)) GD.Print(line);
        var (capture, bytes, restore) = _play.SaveCosts;
        static double Median(List<double> values) => values.Count == 0 ? 0 : values.Order().ElementAt(values.Count / 2);
        GD.Print(string.Create(CultureInfo.InvariantCulture,
            $"saves frame {set} {level} start={start} capturemed={Median(capture):0.0} capturemax={(capture.Count == 0 ? 0 : capture.Max()):0.0} " +
            $"capturelater={(capture.Count < 2 ? 0 : capture.Skip(1).Max()):0.0} " +   // the first capture of a run pays for warming up
            $"maxkb={(bytes.Count == 0 ? 0 : bytes.Max() / 1024)} restoremed={Median(restore):0} restoremax={(restore.Count == 0 ? 0 : restore.Max()):0} captures={capture.Count} restores={restore.Count}"));
        GD.Print($"saves run {set} {level} start={start}: windows={check.Windows} ticks={ticks} mismatches={check.Mismatches} errors={errors} replayed={check.ReplayedTicks}");
    }

    /// <summary>Prints the playthrough line (with the FPS when windowed) and its failures, and quits: 0 passed, 9 failed.</summary>
    private void ReportPlaythrough()
    {
        double? fps = DisplayServer.GetName() == "headless" ? null : Engine.GetFramesPerSecond();
        var failures = _playthroughFailures.ToList();
        if (fps < 60) failures.Add($"fps {fps:0} below 60");
        GD.Print(_playthroughLine + (fps is { } f ? $" fps={f:0}" : ""));
        foreach (var failure in failures) GD.Print($"playthrough check failed: {failure}");
        GetTree().Quit(failures.Count == 0 ? 0 : 9);
    }

    /// <summary>
    /// The level was won (<c>win</c>): the next level of <see cref="LevelOrder"/> loads at save point 0, nothing carried
    /// over (bsl.md §8.1); after the last level, or when the data lacks the next one, Play ends at the level picker.
    /// </summary>
    private void OnLevelWon()
    {
        if (!_play.Active || _data is null) return;
        if (_session?.Kind == PlayModeKind.Challenge)
        {
            ShowChallengeResults();   // no next level: the win stands even if she died during the victory delay (ChallengeDirector freezes it)
            return;
        }
        int? next = LevelOrder.Next(_levelNumber);
        GD.Print($"level {_levelNumber} won at tick {_play.Level?.Tick ?? 0}; next: {(next is { } n ? $"level {n}" : "none")}");
        if (next is null && _playthrough?.Driver is not null)
        {
            // The harness drove the last level to its end: the game is over (from the menus, the main menu would follow).
            _playthrough.GameEnded();
            OnPlaythroughEnded();
            return;
        }
        if (next is { } number && _data.LevelNumbers.Contains(number))
        {
            // The slot reaches the next level's start (its Continue), written now, as the next level starts.
            if (_session is { WritesSlot: true } && _slot is { } slot)
            {
                slot.Reach(number, DateTimeOffset.UtcNow);
                WriteSlot(slot);
            }
            _ = LoadLevelAsync(number, play: true);
            return;
        }
        if (_menuGame)
        {
            QuitToMainMenu();   // after the last level, Play from the menus ends at the main menu
            return;
        }
        StopPlay();
        _picker.Show();
        UpdatePlayFocus();
    }

    private void StopPlay()
    {
        bool active = _play.Active;
        if (active) _play.Stop();
        _play.ChallengeCheck = null;   // the check belongs to the world it watched
        _levelData?.Dispose();
        _levelData = null;
        if (!active) return;
        _sparring.Visible = false;
        _trainingHint.Visible = false;
        _levelCharacters?.SetPlayerHidden(false);
        _levelCharacters?.SetEnabled(true);
        if (_levelCharacters is not null) _overlay.SetCharacters(_levelCharacters.Summary);
        _flying = false;
        _camera.Current = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    /// <summary>The continues of the development runs (in memory; spec §7), and the story flags of Play without a slot.</summary>
    private MemoryCheckpointStore ActiveCheckpoints => _memoryCheckpoints ??= new MemoryCheckpointStore();

    /// <summary>
    /// The menu at start (no launch flag, or <c>--menu=SCREEN</c>; <see cref="MenuScreenIds"/>): <c>main</c> (the
    /// default); over it <c>help</c>, <c>new-game</c> (the difficulty for slot 1 over the slot list), <c>slots</c> (the
    /// Chapter Select slot list), <c>chapter</c> (the Continue slot's levels, else the first slot with a game) and
    /// <c>confirm-delete</c> (deleting slot 1, over the slot list), <c>movies</c>, <c>training</c> and <c>challenges</c> (their lists);
    /// <c>test</c> (every widget); <c>pause</c> and <c>earlier</c> need a level in Play (<c>--level=N --play</c>, opened by
    /// <see cref="OpenMenuOverPlay"/>). A <c>--screenshot</c> is taken after <c>--settle</c> frames.
    /// </summary>
    private void OpenMenuFromArgs()
    {
        _picker.Hide();
        var id = MenuScreenId.Main;
        int tab = 0;
        if (_args.Menu is { } name && !MenuScreenIds.TryParse(name, out id, out tab))
            GD.PushWarning($"--menu={name}: no such screen; showing the main menu");
        if (id == MenuScreenId.Test) _menu.Show(new WidgetTestScreen());
        else ShowMainMenu();
        switch (id)
        {
            case MenuScreenId.Help:
                _menu.Push(new HelpScreen(overPlay: false, _bindings));
                break;
            case MenuScreenId.NewGame:
                _menu.Push(SlotList(SlotPurpose.NewGame));
                _menu.Push(DifficultyScreen(1));
                break;
            case MenuScreenId.Slots:
                _menu.Push(SlotList(SlotPurpose.Chapter));
                break;
            case MenuScreenId.Chapter:
                _menu.Push(SlotList(SlotPurpose.Chapter));
                if ((Slots.ContinueSlot(_data!.LevelNumbers) ?? Slots.All.FirstOrDefault(s => s.State == SlotState.Ready)) is { } chapterSlot)
                    _menu.Push(ChapterList(chapterSlot.Number));
                else GD.PushWarning("--menu=chapter: no slot holds a game; showing the slot list");
                break;
            case MenuScreenId.Confirm:
            {
                var slots = SlotList(SlotPurpose.Chapter);
                _menu.Push(slots);
                slots.AskDelete(1);
                break;
            }
            case MenuScreenId.Settings:
                _menu.Push(SettingsPage(tab, overPlay: false));
                break;
            case MenuScreenId.Movies:
                _menu.Push(MoviesPage());
                break;
            case MenuScreenId.Training:
                _menu.Push(TrainingPage());
                break;
            case MenuScreenId.Challenges:
                _menu.Push(ChallengesPage());
                break;
            case MenuScreenId.ChallengeResults:
                GD.PushWarning($"--menu={_args.Menu} needs a challenge played to its end");
                break;
            case MenuScreenId.Pause or MenuScreenId.PauseItems or MenuScreenId.PauseWeapons or MenuScreenId.PauseDiary or MenuScreenId.Earlier:
                GD.PushWarning($"--menu={_args.Menu} needs --level=N --play");
                break;
            case MenuScreenId.Loading:
                // The loading screen as a level load shows it, with its bar part way (scripts/menu-shots.sh).
                _loading.Begin(Strings.Format("loading.level", 1));
                _loading.Report(0.6f);
                _menu.CloseAll();
                break;
            case not (MenuScreenId.Main or MenuScreenId.Test):
                GD.PushWarning($"--menu={_args.Menu}: not built yet; showing the main menu");
                break;
        }
        if (_args.Screenshot is not null) _screenshotCountdown = _args.SettleFrames;
    }

    /// <summary><c>--menu=pause</c> or <c>--menu=help</c> with <c>--level=N --play</c>: that screen over the level, once it plays.</summary>
    private void OpenMenuOverPlay()
    {
        // A moment into the level: the scripts' main has run, so she holds what the pause screen's pages list.
        if (_menuArgApplied || _args.Menu is not { } name || !_play.Active || _play.Level is { Tick: < MenuOverPlayTick }) return;
        _menuArgApplied = true;
        if (!MenuScreenIds.TryParse(name, out var id, out int tab) || id is not (MenuScreenId.Pause or MenuScreenId.Help or MenuScreenId.Settings
                or MenuScreenId.PauseItems or MenuScreenId.PauseWeapons or MenuScreenId.PauseDiary or MenuScreenId.PauseMoves or MenuScreenId.Earlier))
        {
            GD.PushWarning($"--menu={name}: only pause, its pages and settings open over Play");
            return;
        }
        ShowPauseMenu();
        if (id == MenuScreenId.Help) _menu.Push(PauseTabs(PauseTabsScreen.HelpTab));
        if (id == MenuScreenId.PauseItems) _menu.Push(PauseTabs(PauseTabsScreen.ItemsTab));
        if (id == MenuScreenId.PauseWeapons) _menu.Push(PauseTabs(PauseTabsScreen.WeaponsTab));
        if (id == MenuScreenId.PauseDiary) _menu.Push(PauseTabs(PauseTabsScreen.DiaryTab));
        if (id == MenuScreenId.PauseMoves) _menu.Push(PauseTabs(PauseTabsScreen.MovesTab));
        if (id == MenuScreenId.Settings) _menu.Push(SettingsPage(tab, overPlay: true));
        if (id == MenuScreenId.Earlier) _menu.Push(EarlierPage());
    }

    /// <summary>The main menu: Continue, New Game, Chapter Select, Movies, Training Room, Challenges, Settings and Quit.</summary>
    private void ShowMainMenu()
    {
        _picker.Hide();
        var edition = _data?.Edition ?? DataEdition.AnniversaryEdition;
        var main = new MainMenu(edition == DataEdition.AnniversaryEdition ? "menu.main.data_ae" : "menu.main.data_vanilla", BuildInfo.Label);
        main.NewGameChosen += () => _menu.Push(SlotList(SlotPurpose.NewGame));
        main.ContinueChosen += ContinueGame;
        main.ChapterChosen += () => _menu.Push(SlotList(SlotPurpose.Chapter));
        main.MoviesChosen += () => _menu.Push(MoviesPage());
        main.SetItemEnabled("training", true);
        main.TrainingChosen += () => _menu.Push(TrainingPage());
        main.ChallengesChosen += () => _menu.Push(ChallengesPage());
        main.SetItemEnabled("settings", true);
        main.SettingsChosen += () =>
        {
            // Unlock all levels can enable Chapter Select: the main menu takes the slots' state again when the settings close.
            var settings = SettingsPage(0, overPlay: false);
            settings.TreeExiting += UpdateMainMenu;
            _menu.Push(settings);
        };
        main.QuitChosen += () => GetTree().Quit();
        // Continue and Chapter Select before the menu opens, so an enabled Continue takes the first focus.
        _mainMenu = main;
        UpdateMainMenu();
        _menu.Show(main);
    }

    /// <summary>
    /// Continue, Chapter Select and Movies follow the slots: Continue names the slot it starts (Review Focus 4: only a slot whose last
    /// level the data has); Movies is enabled when it has something to show.
    /// </summary>
    private void UpdateMainMenu()
    {
        if (_mainMenu is not { } main || !IsInstanceValid(main) || _data is null) return;   // freed once a game started
        var levels = _data.LevelNumbers;
        var next = Slots.ContinueSlot(levels);
        main.SetAvailable(next is not null, next is null ? null : SlotText.Summary(next), canChapter: Slots.CanChapter(levels, UnlockAll),
            hasMovies: Movies().Count > 0);
    }

    /// <summary>The Movies list of the loaded data set (<see cref="MovieCatalog"/>): its videos and the openings of the levels reached in any slot.</summary>
    private IReadOnlyList<MovieEntry> Movies()
    {
        if (_data is not { } data) return Array.Empty<MovieEntry>();
        return MovieCatalog.Build(Slots.LevelsReached, data.LevelNumbers, name => File.Exists(Path.Combine(data.Folder, name)));
    }

    private MoviesScreen MoviesPage()
    {
        var screen = new MoviesScreen(Movies(), _lastMovie);
        screen.Chosen += PlayMovie;
        return screen;
    }

    private TrainingScreen TrainingPage()
    {
        var screen = new TrainingScreen(TrainingRooms.Levels(Slots.LevelsReached, _data?.LevelNumbers ?? Array.Empty<int>()), _lastTraining);
        screen.Chosen += StartTraining;
        return screen;
    }

    /// <summary>
    /// A Movies entry: a video plays over the list (which stays, focused as it was); a level opening plays the level from
    /// save point 0 with its scripts and nobody at the controls until its opening is over (<see cref="PlayMode.CutsceneEnded"/>).
    /// </summary>
    private void PlayMovie(MovieEntry movie)
    {
        if (_data is null) return;
        _lastMovie = movie.Id;
        GD.Print($"movies: {movie.Id}");
        if (movie.Kind == MovieKind.Video)
        {
            IntroVideo.Play(this, _data.Folder, movie.Video!, () => GD.Print($"movies: {movie.Id} ended"));
            return;
        }
        BeginMenuSession(PlayModeKind.Movie);
        _ = LoadLevelAsync(movie.Level!.Value, play: true);
    }

    /// <summary>The Training Room in <paramref name="level"/>: no scripts, Normal, the sandbox keys; the pause menu's Quit returns to the list.</summary>
    private void StartTraining(int level)
    {
        _lastTraining = level;
        BeginMenuSession(PlayModeKind.Training);
        _ = LoadLevelAsync(level, play: true);
    }

    /// <summary>
    /// Play from the menus that is not a story game (the Training Room, a movie, a challenge): Normal unless a challenge's
    /// chosen difficulty is given, no slot (a fresh memory store, so <see cref="ActiveCheckpoints"/> writes nothing anywhere).
    /// </summary>
    private void BeginMenuSession(PlayModeKind kind, Difficulty difficulty = Difficulty.Normal)
    {
        _session = new PlaySession(kind, null, difficulty);
        _runStart = null;
        SetSlot(null);
        DropFiles();
        _memoryCheckpoints = new MemoryCheckpointStore();
        _menuGame = true;
        _overlay.SetHelpVisible(false);
        ApplyDeveloperTools();
        _menu.CloseAll();
    }

    /// <summary>
    /// The slot list of New Game or Chapter Select; deleting a slot removes its file at once. When the list closes, the main menu
    /// under it takes the slots' state again (Continue and Chapter Select).
    /// </summary>
    private SlotScreen SlotList(SlotPurpose purpose)
    {
        var screen = new SlotScreen(Slots, purpose, slot => Slots.Selectable(slot, _data!.LevelNumbers, UnlockAll));
        screen.TreeExiting += UpdateMainMenu;
        screen.Chosen += number => _menu.Push(purpose == SlotPurpose.NewGame ? DifficultyScreen(number)
            : Slots[number].State == SlotState.Empty ? UnlockedDifficultyScreen(number)
            : ChapterList(number));
        screen.DeleteConfirmed += number =>
        {
            try
            {
                _slotFiles?.Delete(number);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                GD.PushWarning($"slot {number}: not deleted: {ex.Message}");
                return;
            }
            Slots.Set(SaveSlot.Empty(number));
            GD.Print($"slot {number}: deleted");
            screen.Update();
        };
        return screen;
    }

    private NewGameScreen DifficultyScreen(int number)
    {
        var screen = new NewGameScreen(number);
        screen.Start += StartNewGame;
        return screen;
    }

    /// <summary>
    /// Chapter Select into an empty slot with Unlock all levels (demo D3, from a fresh install): New Game's difficulty, then the
    /// list of every level; the slot's game is made only when a level is chosen.
    /// </summary>
    private NewGameScreen UnlockedDifficultyScreen(int number)
    {
        var screen = new NewGameScreen(number);
        screen.Start += (slot, difficulty) => _menu.Push(ChapterList(slot, difficulty));
        return screen;
    }

    /// <param name="newGame">The difficulty of a new game in an empty slot (Unlock all levels), made when a level is chosen.</param>
    private ChapterSelectScreen ChapterList(int number, Difficulty? newGame = null)
    {
        var slot = Slots[number];
        var screen = new ChapterSelectScreen(slot, slot.ChapterList(_data!.LevelNumbers, UnlockAll), newGame ?? slot.Difficulty);
        screen.LevelChosen += (s, level, savePoint) =>
        {
            if (newGame is { } difficulty) StartUnlockedGame(s, difficulty, level, savePoint);
            else StartChapter(s, level, savePoint);
        };
        return screen;
    }

    /// <summary>A new game in the empty slot <paramref name="number"/> that starts at <paramref name="level"/> (Unlock all levels), at the row's <paramref name="savePoint"/>.</summary>
    private void StartUnlockedGame(int number, Difficulty difficulty, int level, int savePoint)
    {
        var now = DateTimeOffset.UtcNow;
        if (_slotFiles?.TryClearForNewGame(number, Slots[number].State, now) == false) return;
        var slot = SaveSlot.New(number, difficulty, now, SaveSlot.NewCostumeSeed(_args.CostumeSeed, _args.Batch, Random.Shared));
        slot.Reach(level, now);
        Slots.Set(slot);
        WriteSlotFile(slot);
        StartStory(number, level, savePoint);
    }

    /// <summary>
    /// New Game in slot <paramref name="number"/> at <paramref name="difficulty"/> (an old game there was confirmed away; a
    /// damaged file and its saves are set aside first, another game's saves deleted; if that fails nothing starts): the new slot is written at once with level 1
    /// reached and last, so a quit before the first autosave still continues there; then level 1 starts.
    /// </summary>
    private void StartNewGame(int number, Difficulty difficulty)
    {
        var now = DateTimeOffset.UtcNow;
        if (_slotFiles?.TryClearForNewGame(number, Slots[number].State, now) == false) return;
        // R-Class: each new game draws its own costumes; an unattended run keeps the fixed seed unless --costume-seed gives one.
        var slot = SaveSlot.New(number, difficulty, now, SaveSlot.NewCostumeSeed(_args.CostumeSeed, _args.Batch, Random.Shared));
        slot.Reach(LevelOrder.Numbers[0], now);
        Slots.Set(slot);
        WriteSlotFile(slot);
        StartStory(number, LevelOrder.Numbers[0]);
    }

    /// <summary>
    /// Continue (spec §5.3, §6): the most recently written playable slot, with its difficulty: its suspend save (spent once restored), its newest
    /// autosave of the last level, older ones, the level's first; if none restores, the level's start with what the first readable carry record says
    /// she carried. A slot with no autosave at all (a new game quit before the first, a slot from before them) starts its last level from the start.
    /// </summary>
    private void ContinueGame()
    {
        if (_data is null || Slots.ContinueSlot(_data.LevelNumbers) is not { Last: { } last } slot) return;
        BeginStory(slot.Number);
        var order = RestoreChoice.ForContinue(SnapshotsNow(), last);
        if (order.Count == 0)
        {
            _ = LoadLevelAsync(last, play: true);
            return;
        }
        RunRestoreOrder(order, last, RestoreMoment.Continue, order.Select(e => e.Carry).FirstOrDefault(c => c is not null && c.Level == last));
    }

    /// <summary>Esc or the pad's Start in Play from the menus (<see cref="PlayMode.PauseRequested"/>): the pause menu, when <see cref="PauseGate"/> allows it.</summary>
    private void OpenPauseMenu()
    {
        if (_menu.Open || !PauseGate.CanPause(_play.State with { Loading = _loading.Visible })) return;
        ShowPauseMenu();
    }

    /// <summary>
    /// F1 may open the info screen: free play only (<see cref="PauseGate.CanOpenInfo"/>), with no menu, level picker, Characters
    /// mode or free camera up.
    /// </summary>
    private bool InfoMayOpen => !_menu.Open && !_picker.Visible && !_characters.Visible && !_flying
        && PauseGate.CanOpenInfo(_play.State with { Loading = _loading.Visible });

    /// <summary>The pause screen's pages alone on the list of moves; closing them resumes Play as the pause menu's Resume does.</summary>
    private void OpenInfoScreen()
    {
        _menu.Show(PauseTabs(PauseTabsScreen.MovesTab, openedByInfoKey: true));
        UpdatePlayFocus();   // the world, its sound and films freeze; the mouse is freed
    }

    private void ShowPauseMenu()
    {
        if (_session?.Kind == PlayModeKind.Challenge)
        {
            ShowChallengePauseMenu();
            return;
        }
        var pause = new PauseMenu();
        pause.Resume += () => _menu.CloseAll();
        // No slot (the Training Room, a developer run) or no autosave of this level yet: nothing to go back to (spec §6).
        var all = SnapshotsNow();
        var rolling = all.Where(e => e.Kind == SnapshotKind.Rolling).ToList();
        var restart = RestoreChoice.ForDeath(all, _levelNumber, _passedOver);
        pause.SetItemEnabled("restart", restart.Count > 0);
        // The age of what Restart restores; one of another format version says so, as Earlier autosave's rows do.
        pause.SetRestartAge(restart.Count == 0 ? null
            : SnapshotFiles.Examine(restart[0].Path) == SnapshotCondition.OlderVersion ? Strings.Get("save.older_row") : AgeText(restart[0]));
        pause.SetItemEnabled("earlier", rolling.Count > 1);
        pause.RestartFromAutosave += () =>
        {
            // As a death's order: a damaged newest file falls to the one before, then the level's first (Task 10's review).
            _menu.CloseAll();
            RunRestoreOrder(RestoreChoice.ForDeath(SnapshotsNow(), _levelNumber, _passedOver), _levelNumber, RestoreMoment.Death);
        };
        pause.Earlier += () => _menu.Push(EarlierPage());
        pause.Objectives += () =>
        {
            _menu.CloseAll();
            _play.Level?.Text.ShowObjective();   // as the O key: the level's own objective text
        };
        pause.Items += () => _menu.Push(PauseTabs(PauseTabsScreen.ItemsTab));
        pause.Weapons += () => _menu.Push(PauseTabs(PauseTabsScreen.WeaponsTab));
        pause.Diary += () => _menu.Push(PauseTabs(PauseTabsScreen.DiaryTab));
        pause.Moves += () => _menu.Push(PauseTabs(PauseTabsScreen.MovesTab));
        pause.Help += () => _menu.Push(PauseTabs(PauseTabsScreen.HelpTab));
        pause.SetItemEnabled("settings", true);
        pause.Settings += () => _menu.Push(SettingsPage(0, overPlay: true));
        pause.QuitToMenu += () => _menu.Push(Confirm.Ask("pause.quit_title", "pause.quit_body", () => QuitToMainMenu(suspend: true)));
        _menu.Show(pause);
        UpdatePlayFocus();   // the world, its sound and films freeze; the mouse is freed
    }

    /// <summary>
    /// How long ago <paramref name="entry"/> was taken, in play time on her timeline (<see cref="SaveAge"/>: this level's saves by the world's ticks since
    /// theirs, so the one she was just brought back to is "just now"; another level's by the slot's play seconds): "just now", "2 min ago".
    /// </summary>
    private string AgeText(SnapshotEntry entry)
    {
        double playSeconds = (_slot?.PlaySeconds ?? 0) + (_session?.PendingSeconds ?? 0);
        var (key, count) = SaveAge.Of(SaveAge.SecondsOf(entry, _play.Level?.Data.Number ?? _levelNumber, _play.Level?.Tick ?? 0, playSeconds,
            DateTimeOffset.UtcNow));
        return key == SaveAge.Now ? Strings.Get(key) : Strings.Format(key, count);
    }

    /// <summary>"Earlier autosave": the rolling autosaves but the newest; the chosen one is restored.</summary>
    private EarlierAutosaveScreen EarlierPage()
    {
        var screen = new EarlierAutosaveScreen(_files?.Earlier() ?? Array.Empty<SnapshotEntry>(), AgeText);
        screen.Chosen += entry =>
        {
            _menu.CloseAll();
            RunRestoreOrder(new[] { entry }, _levelNumber, RestoreMoment.Chosen);
        };
        return screen;
    }

    /// <summary>The pause screen's pages on <paramref name="tab"/>, the pages read once per data set and text encoding.</summary>
    private PauseTabsScreen PauseTabs(int tab, bool openedByInfoKey = false)
    {
        var encoding = _play.Level?.Data.Text.Encoding ?? System.Text.Encoding.Latin1;
        if (_pauseBook is null || _pauseBookData != _data || _pauseBookEncoding != encoding)
        {
            _pauseBook = _data is null ? PauseBook.Empty : PauseBook.Load(_data, encoding);
            (_pauseBookData, _pauseBookEncoding) = (_data, encoding);
        }
        return new PauseTabsScreen(tab, _pauseBook, _play.Level, _bindings, _play.PadInUse, openedByInfoKey);
    }

    /// <summary>The settings screen on <paramref name="tab"/>; over a story game it shows that game's difficulty.</summary>
    private SettingsScreen SettingsPage(int tab, bool overPlay) =>
        new(_settings, _bindings, _play.Active && _session is { Kind: PlayModeKind.Story, SlotNumber: not null } session ? session.Difficulty : null, overPlay, tab);

    /// <summary>
    /// Alt+Enter: a window becomes borderless full screen, either full screen a window (<see cref="VideoOptions.Toggled"/>),
    /// saved and applied as the Settings screen's Video mode is (its Changed event; an open Settings screen shows the new mode).
    /// </summary>
    private void ToggleFullScreen()
    {
        _settings.WindowMode = VideoOptions.Toggled(_settings.WindowMode);
        GD.Print($"video: Alt+Enter, {VideoOptions.ModeName(_settings.WindowMode)}");
        _settings.Save();
    }

    /// <summary>
    /// A setting changed (or the settings were saved): the window, vsync, the frame-rate limit and the gameplay camera's
    /// field of view follow at once in an interactive run (volumes, subtitles and the HUD read the settings themselves).
    /// </summary>
    private void ApplySettings()
    {
        if (_args.Batch) return;
        VideoApplier.Apply(_settings);
        _play.Camera.FieldOfView = _settings.FieldOfView;
    }

    /// <summary>
    /// The player's bindings from the settings (milestone 6 Task 9; the ruling "Rebindable actions"): stored garbage is
    /// dropped with a warning; a required action left without a key (a crash in the middle of the Controls tab) gets its
    /// defaults back. Batch runs use the defaults, so the checks never depend on the player's keys.
    /// </summary>
    private InputBindings LoadBindings()
    {
        if (_args.Batch) return InputBindings.Defaults();
        var bindings = InputBindings.Load(_settings.Bindings, message => GD.PushWarning(message));
        foreach (var action in bindings.RestoreRequired()) GD.PushWarning($"controls: {action} had no key or mouse button; its defaults are back");
        return bindings;
    }

    private (FogMode Mode, float Distance)? _appliedFog;

    /// <summary>
    /// The fog mode and the draw distance from the settings, at start and when either setting changes; another setting's
    /// change (a volume slider) keeps what Page Up / Page Down chose for the run (review M4).
    /// </summary>
    private void ApplyFog()
    {
        var stored = (_settings.Fog, _settings.DrawDistance);
        if (_appliedFog == stored) return;
        _appliedFog = stored;
        _play.FogMode = stored.Fog;
        _play.DrawDistance = stored.DrawDistance;
    }

    /// <summary>The AutoReload and original melee timing switches apply at once to the level being played (the final review, Minor 4).</summary>
    private void ApplyGameplay()
    {
        if (_play.Level is { } world)
        {
            world.AutoReload = _settings.AutoReload;
            world.OriginalMeleeBuffer = _settings.OriginalMeleeBuffer;
        }
        UpdateMainMenu();
    }

    /// <summary>Load lists every level's start: the developer flag <c>--unlock-all</c> or the Unlock all levels setting (demo D1).</summary>
    private bool UnlockAll => _args.UnlockAll || _settings.UnlockAllLevels;

    /// <summary>The developer tools are on (<see cref="BootFlow.DeveloperTools"/>): outside the menus, or with the Developer tools setting.</summary>
    private bool DeveloperToolsOn => BootFlow.DeveloperTools(_menuGame, _settings.DeveloperTools);

    /// <summary>
    /// The debug overlay shows only with the developer tools (a game from the menus hides its FPS, data path, key help and
    /// the data's level name); switching them off over Play also ends the free camera, F11's AI overlay and F9's views.
    /// </summary>
    private void ApplyDeveloperTools()
    {
        bool on = DeveloperToolsOn;
        if (!_characters.Visible) _overlay.Visible = on;
        if (on || !_play.Active) return;
        if (_flying) SetFlying(false);
        _play.AiDebugVisible = false;
        if (_level is not null)
        {
            if (_level.CollisionVisible)
            {
                _level.SetCollisionVisible(false);
                _play.SetVolumesVisible(false);
            }
            if (_level.NavigationVisible) _level.SetNavigationVisible(false);
        }
    }

    /// <summary>
    /// A level failed to load or start: a game from the menus returns to the main menu (its session abandoned, nothing
    /// written) with a short message of ours (<see cref="BootFlow.AfterLoadFailure"/>); a developer run shows the error
    /// and then the level picker, as before; a batch run exits with 2.
    /// </summary>
    private void FailLevel(int number, string detail)
    {
        if (_args.Batch || BootFlow.AfterLoadFailure(_menuGame) != StartScreen.MainMenu)
        {
            Fail(detail, () => _picker.Show());
            return;
        }
        GD.PushError(detail);
        Callable.From(() =>
        {
            QuitToMainMenu();
            _menu.Push(Confirm.Tell("error.title", "error.level_load", number));
        }).CallDeferred();
    }

    /// <summary>
    /// The bindings into the input map, and the mouse and pad look into the play camera: at start and on every settings
    /// change (the Controls tab saves each change at once). Batch runs keep the 1× mouse, no inversion and 2.5 rad/s.
    /// </summary>
    private void ApplyControls()
    {
        InputMapAdapter.Apply(_bindings);
        if (_args.Batch) return;
        _play.Camera.Sensitivity = _settings.MouseSensitivity;
        _play.Camera.InvertY = _settings.InvertY;
        _play.Camera.FollowBarrel = _settings.BarrelCamera;
        _play.Camera.PadSpeed = _settings.PadLookSensitivity;
    }

    /// <summary>
    /// Quit to main menu (the pause menu, the death screen, the end of the last level, the end of a movie): Play stops (no
    /// sound, film, skip or screen survives), the level is unloaded, the session is abandoned (nothing is written: the slot
    /// holds the game up to its last save point), the main menu shows (with Movies or the Training Room over it when Play
    /// came from there).
    /// </summary>
    /// <param name="suspend">From the pause menu: a story game writes its suspend save first (spec §5.3).</param>
    private void QuitToMainMenu(bool suspend = false)
    {
        // The Training Room, Movies and the challenges return to their lists.
        var from = _session?.Kind;
        if (suspend) WriteSuspend();
        _menu.CloseAll();
        StopPlay();
        UnloadLevel();
        _session?.Abandon();
        _session = null;
        SetSlot(null);
        DropFiles();
        _restoreTries.Clear();
        _restoreTry = null;
        _blackAtStart = false;
        _nextCarry = null;
        _nextNotice = null;
        _menuGame = false;
        _overlay.SetHelpVisible(true);
        _play.PauseMenuEnabled = _play.OffersQuit = false;
        ApplyDeveloperTools();
        ShowMainMenu();
        if (from == PlayModeKind.Movie) _menu.Push(MoviesPage());
        else if (from == PlayModeKind.Training) _menu.Push(TrainingPage());
        else if (from == PlayModeKind.Challenge) _menu.Push(ChallengesPage());
    }

    /// <summary>Frees the shown level, its characters and their textures (the menu draws over nothing).</summary>
    private void UnloadLevel()
    {
        _level?.Root.QueueFree();
        _level = null;
        SkyView.Apply(_environment, null);
        _levelCharacters?.Root.QueueFree();
        _levelCharacters = null;
        foreach (var texture in _characterTextures.Values) texture.Dispose();
        _characterTextures = new Dictionary<OniTexture, ImageTexture>();
    }

    /// <summary>The last menu screen closed: Play takes the input back, or the level picker shows.</summary>
    private void OnMenuClosed()
    {
        if (!_play.Active && _data is not null && !_loading.Visible && BootFlow.Choose(_args) != StartScreen.MainMenu) _picker.Show();
        UpdatePlayFocus();
    }

    /// <summary>F8: the free camera takes over at the play camera's pose and the character freezes; F8 again resumes Play.</summary>
    private void SetFlying(bool flying)
    {
        _flying = flying;
        if (flying)
        {
            var view = _play.Camera.View.GlobalTransform;
            var euler = view.Basis.GetEuler();
            _camera.SetPose(view.Origin, euler.Y, euler.X);
        }
        _camera.Current = flying;
        _play.Camera.Current = !flying;
        UpdatePlayFocus();
    }

    /// <summary>
    /// Play runs and owns the mouse only while neither the picker nor the free camera is up. Unattended runs (scripts,
    /// screenshots, batch checks) never capture the mouse.
    /// </summary>
    private void UpdatePlayFocus()
    {
        if (!_play.Active) return;
        bool playing = !_picker.Visible && !_flying && !_menu.Open;
        _play.Paused = !playing;
        // A modal or death screen needs the mouse (its buttons) and has the keys.
        playing &= !_play.ScreenOpen;
        // The sparring panel keeps the fight going but needs the mouse: a world click must not take it back.
        _play.MouseFree = _sparring.Visible;
        _trainingHint.Visible = _play.Kind == PlayModeKind.Training && !_menu.Open && !_picker.Visible;
        if (!_args.Batch) Input.MouseMode = playing && !_sparring.Visible ? Input.MouseModeEnum.Captured : Input.MouseModeEnum.Visible;
    }

    /// <summary>
    /// The input script ended: freeze for the screenshot (the camera moved to --freeze-orbit when given), or let her
    /// settle and report the walk check.
    /// </summary>
    private void OnScriptFinished()
    {
        if (_args.Screenshot is not null)
        {
            _play.Paused = true;
            if (_args.FreezeOrbit is [var yaw, var pitch, var distance]) _play.OrbitPlayer(yaw, pitch, distance);
            _screenshotCountdown = _args.SettleFrames;
        }
        else
        {
            _play.Range?.BeginSettle();
            _walkCountdown = _args.SettleFrames;
        }
    }

    /// <summary>
    /// Prints the walk-check line and quits: 0 passed, 5 failed; a duel prints its duel-check line instead (<c>duel-ai</c>
    /// for an AI partner) and quits with 0 or 6, a range its range-check line and 0 or 7 (FPS is judged only with a window).
    /// </summary>
    private void ReportWalkCheck()
    {
        double? fps = DisplayServer.GetName() == "headless" ? null : Engine.GetFramesPerSecond();
        if (_play.Range is { } range)
        {
            bool windowed = fps is not null;
            string kind = _args.RangeAiCombat is null ? "range" : "range-ai";
            GD.Print($"{kind} level {_levelNumber} '{_play.Setup?.Character.ClassName}' {_args.Weapon} vs {_args.Partners} × " +
                     $"'{_args.Range}' {_play.RangePartnerWeapon ?? _args.PartnerWeapon ?? _args.Weapon}{range.AiCombatName}: {range.Summary(windowed)}");
            GetTree().Quit(range.Failures(windowed).Count == 0 ? 0 : 7);
            return;
        }
        if (_args.Range is not null)
        {
            Fail("Range: the partners never appeared");
            return;
        }
        if (_play.Duel is { } duel)
        {
            var partner = _play.World!.Fighters.FirstOrDefault(f => f != _play.Player)?.Name ?? "?";
            string kind = _args.DuelAi is not null ? "duel-ai" : "duel";
            GD.Print($"{kind} level {_levelNumber} '{_play.Setup?.Character.ClassName}' vs '{partner}': {duel.Summary(fps)}");
            GetTree().Quit(duel.Failures(fps).Count == 0 ? 0 : 6);
            return;
        }
        if (_args.Duel is not null || _args.DuelAi is not null)
        {
            Fail("Duel: the partner never appeared");
            return;
        }
        var check = _play.Check!;
        bool onFloor = _play.Controller!.OnFloor;
        GD.Print($"walk level {_levelNumber} '{_play.Setup?.Character.ClassName}': {check.Summary(onFloor, fps)}");
        GetTree().Quit(check.Failures(onFloor, fps).Count == 0 ? 0 : 5);
    }

    /// <summary>
    /// Prints the script check's line (taken when the check was done; with a window, the FPS after --settle frames is
    /// added and must be 60 or more) and its failures, and quits: 0 passed, 8 failed.
    /// </summary>
    private void ReportScriptCheck()
    {
        double? fps = DisplayServer.GetName() == "headless" ? null : Engine.GetFramesPerSecond();
        var failures = _scriptFailures.ToList();
        if (fps < 60) failures.Add($"fps {fps:0} below 60");
        if (_play.FogMismatch() is { } fog) failures.Add($"fog not drawn as the world says: {fog}");
        GD.Print(_scriptLine + (fps is { } f ? $" fps={f:0}" : ""));
        foreach (var failure in failures) GD.Print($"script check failed: {failure}");
        GetTree().Quit(failures.Count == 0 ? 0 : 8);
    }

    /// <summary>
    /// <c>--menu-input=FILE</c> (milestone 6 Task 11; the ruling "Scripted menu run"): the step file is read, and its
    /// steps run from the main menu one per frame (<see cref="StepMenuRun"/>).
    /// </summary>
    private void BeginMenuRun()
    {
        try
        {
            _menuScript = MenuScript.Parse(File.ReadAllText(_args.MenuInput!));
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
        {
            Fail($"Bad --menu-input: {ex.Message}");
            return;
        }
        _menuStepClock.Restart();
        GD.Print($"menu run: {_menuScript.Steps.Count} steps from {_args.MenuInput}");
    }

    /// <summary>
    /// One frame of the menu run: while a level loads or waits for its floor every step waits; a step that is done is
    /// printed and the next one runs on the next frame; a step that fails, throws or is not done within
    /// <see cref="MenuStepTimeoutSeconds"/> ends the run (<see cref="ReportMenuRun"/>), as does the last step.
    /// </summary>
    private void StepMenuRun()
    {
        var script = _menuScript!;
        if (_menuFailure is not null || _menuStep >= script.Steps.Count) return;
        var step = script.Steps[_menuStep];
        bool done = false;
        string? failure = null;
        try
        {
            if (!_loading.Visible && !(_play.Active && _play.Player is null)) (done, failure) = RunMenuStep(step);
        }
        catch (Exception ex)
        {
            failure = ex.ToString();
        }
        if (!done && failure is null && step is not PlayStep && _menuStepClock.Elapsed.TotalSeconds > MenuStepTimeoutSeconds)
            failure = $"not done within {MenuStepTimeoutSeconds} s";
        if (failure is not null)
        {
            _menuFailure = $"{script.Describe(step)}: {failure}";
            ReportMenuRun();
            return;
        }
        if (!done) return;
        GD.Print($"menu step {script.Describe(step)}: ok");
        _menuPassed++;
        _menuStep++;
        _menuFrames = 0;
        _menuStepClock.Restart();
        if (_menuStep == script.Steps.Count) ReportMenuRun();
    }

    /// <summary>Runs or checks one step: (true, null) done, (false, null) not yet, (false, why) failed.</summary>
    private (bool Done, string? Failure) RunMenuStep(MenuStep step)
    {
        switch (step)
        {
            case PressStep press:
                if (!_menu.Open) return (false, "no menu is open");
                _menu.Command(press.Command);
                return (true, null);
            case ChooseStep choose:
                if (_menu.Top is not { } top || _menu.Navigator.Top?.Find(choose.ItemId) is not { } item)
                    return Expect(false, $"no item '{choose.ItemId}' on {MenuRunScreen()}");
                if (!item.Enabled) return Expect(false, $"'{choose.ItemId}' is disabled on {MenuRunScreen()}");
                _menu.Click(top, choose.ItemId);
                return (true, null);
            case ExpectScreenStep expected:
                return Expect(ScreenOf(_menu.Top) is { } shown && shown.Id == expected.Screen
                              && (shown.Id != MenuScreenId.Settings || shown.Tab == expected.Tab), $"the screen is {MenuRunScreen()}");
            case ExpectFocusStep expected:
                return Expect(_menu.Top?.IsFocused(expected.ItemId) == true, $"the focus is on '{_menu.Navigator.Top?.Focus}' of {MenuRunScreen()}");
            case ExpectAbsentStep expected:
                return Expect(_menu.Open && _menu.Navigator.Top?.Find(expected.ItemId) is null, $"'{expected.ItemId}' is on {MenuRunScreen()}");
            case ExpectContinueStep expected:
                return Expect(_data is not null && Slots.ContinueSlot(_data.LevelNumbers) is { Last: { } last } slot && last == expected.Level
                              && slot.Difficulty == expected.Difficulty, $"Continue is {MenuRunContinue()}");
            case ExpectPlayStep expected:
            {
                var world = _play.Level;
                return Expect(world is not null && _session is { Kind: PlayModeKind.Story } && world.Data.Number == expected.Level
                              && world.Options.SavePoint == expected.SavePoint && world.Options.Difficulty == expected.Difficulty,
                    world is null
                        ? "nothing is played"
                        : $"Play runs level {world.Data.Number} at save point {world.Options.SavePoint}, {world.Options.Difficulty} ({_session?.Kind})");
            }
            case ExpectCutsceneStep:
                return Expect(_play.Level is { } level && (level.Cutscene.InCutscene || !level.InputLock.InputEnabled),
                    _play.Level is null ? "nothing is played" : "her input is on and no cutscene runs");
            case ExpectSlotStep expected:
                return Expect(Slots[expected.Slot].State == expected.State, $"slot {expected.Slot} is {Slots[expected.Slot].State}");
            case ExpectFpsStep expected:
            {
                // Judged at once (not retried): Godot's frame rate over the last second; a headless run has none.
                if (DisplayServer.GetName() == "headless") return (true, null);
                double fps = Engine.GetFramesPerSecond();
                GD.Print($"menu run: {fps:0} FPS");
                return fps >= expected.Minimum ? (true, null) : (false, $"fps {fps:0} below {expected.Minimum}");
            }
            case PlayStep play:
                return MenuRunPlay(play);
            case PauseStep:
                if (_play.Active && !_menu.Open) OpenPauseMenu();   // as the pad's Start: PauseGate decides
                return Expect(_menu.Top is PauseMenu, $"the pause menu did not open ({_play.State with { Loading = _loading.Visible }})");
            case WaitStep wait:
                return (++_menuFrames >= wait.Ticks, null);
            case WaitAutosaveStep:
                if (!_play.AutosavePending)
                {
                    _files?.Flush();
                    return (true, null);
                }
                return ++_menuFrames < MenuAutosaveFrames ? (false, null) : (false, "a script's save found no safe tick");
            case ExpectAutosavesStep expected:
                _files?.Flush();
                return Expect((_files?.Rolling().Count ?? 0) >= expected.Minimum, $"{_files?.Rolling().Count ?? 0} autosaves");
            case KeyStep key:
                if (!InputMap.HasAction(key.Action)) return (false, $"no input action '{key.Action}'");
                Input.ParseInputEvent(new InputEventAction { Action = key.Action, Pressed = true });
                Input.ParseInputEvent(new InputEventAction { Action = key.Action, Pressed = false });
                return (true, null);
            case AltEnterStep:
                foreach (bool pressed in new[] { true, false })
                    Input.ParseInputEvent(new InputEventKey { Keycode = Key.Enter, PhysicalKeycode = Key.Enter, AltPressed = true, Pressed = pressed });
                return (true, null);
            case ExpectModeStep expected:
            {
                var saved = Settings.Load(_settings.Path, persist: false).WindowMode;
                WindowModeSetting? onScreen = _menu.Top is SettingsScreen settingsScreen ? settingsScreen.ShownMode : null;
                return Expect(_settings.WindowMode == expected.Mode && saved == expected.Mode && (onScreen ?? expected.Mode) == expected.Mode,
                    $"the mode is {_settings.WindowMode}, {saved} in {_settings.Path}, {onScreen?.ToString() ?? "no Settings screen"} shown");
            }
            case ConsoleStep console:
            {
                if (_play.Level is not { } world) return (false, "no level is played");
                var (ok, error) = world.Scripts.Execute(console.Command);
                return (ok, ok ? null : error);
            }
            case ExpectObjectiveStep expected:
                return Expect(_play.Level?.Text.ObjectivePageOpen == expected.Open, $"the objective page is not {(expected.Open ? "open" : "closed")} (page {_play.Level?.Text.Objective}, looked at on tick {_play.Level?.Text.ObjectiveShownAt}, now {_play.Level?.Tick})");
            case ExpectPlayingStep:
                return Expect(_play.Active && !_menu.Open && !_play.Paused && !_play.ScreenOpen,
                    $"not playing (menu {MenuRunScreen()}, paused {_play.Paused}, screen {_play.ScreenOpen})");
            case ExpectPausedStep:
                return Expect(_play.Active && _play.Paused, $"the world runs (menu {MenuRunScreen()})");
            case ExpectNoMenuStep:
                return Expect(!_menu.Open, $"the screen is {MenuRunScreen()}");
            case ExpectModalStep:
                return Expect(_play.ScreenOpen, "no Play screen is up");
            case ExpectSuspendStep expected:
            {
                _files?.Flush();
                _ = Slots;   // after "restart" the slots, and their folder, are read again on first use
                bool present = _slotFiles is { } slotFiles
                               && new SnapshotFiles(slotFiles.SnapshotFolder(expected.Slot), _ => { }).List().Any(e => e.Kind == SnapshotKind.Suspend);
                return Expect(present == expected.Present, $"slot {expected.Slot} {(present ? "holds" : "holds no")} suspend save");
            }
            case ExpectRestoredStep expected:
            {
                _files?.Flush();
                var rolling = _files?.Rolling() ?? Array.Empty<SnapshotEntry>();
                int rank = _lastRestored is { Kind: SnapshotKind.Rolling } restored ? rolling.ToList().FindIndex(e => e.Path == restored.Path) + 1 : 0;
                if (expected.Rank == 0)
                    return Expect(_lastRestored is { Kind: SnapshotKind.LevelStart }, _lastRestored is null ? "nothing was restored" : $"the last restore was {Path.GetFileName(_lastRestored.Path)}");
                return Expect(rank == expected.Rank, _lastRestored is null ? "nothing was restored" : $"the last restore was {Path.GetFileName(_lastRestored.Path)}, rolling save {rank} of {rolling.Count}");
            }
            case DamageStep damage:
            {
                _files?.Flush();
                if (FileOf(damage.Kind, damage.Number) is not { } entry) return (false, $"no such save: {DescribeFile(damage.Kind, damage.Number)}");
                SnapshotDamages.Apply(entry.Path, damage.How);
                GD.Print($"menu run: {Path.GetFileName(entry.Path)} damaged ({damage.How})");
                return (true, null);
            }
            case DamageSlotStep damage:
            {
                _ = Slots;
                if (_slotFiles is null) return (false, "no save root");
                File.WriteAllText(_slotFiles.PathOf(damage.Slot), "{ not a slot");
                return (true, null);
            }
            case ExpectEnabledStep expected:
            {
                var found = _menu.Navigator.Top?.Find(expected.ItemId);
                return Expect(found is not null && found.Enabled == expected.Enabled,
                    found is null ? $"no item '{expected.ItemId}' on {MenuRunScreen()}" : $"'{expected.ItemId}' is {(found.Enabled ? "enabled" : "disabled")} on {MenuRunScreen()}");
            }
            case ExpectFlagStep expected:
                return Expect(_slot?.StoryFlag(expected.Name) == expected.Value, _slot is null ? "no story game" : $"{expected.Name} is {_slot.StoryFlag(expected.Name)}");
            case ExpectHealthStep expected:
            {
                int? has = expected.Hypos ? _play.Player?.Inventory.Hypos : _play.Player?.Health;
                return Expect(has == expected.Health, $"she has {(has?.ToString() ?? "nothing: no player")} {(expected.Hypos ? "hypos" : "health")}");
            }
            case ExpectFileStep expected:
            {
                _files?.Flush();
                var entry = FileOf(expected.Kind, expected.Number);
                var condition = entry is null ? (SnapshotCondition?)null : SnapshotFiles.Examine(entry.Path);
                return Expect(condition == expected.Condition, $"{DescribeFile(expected.Kind, expected.Number)} is {(condition?.ToString() ?? "not on disk")}");
            }
            case ExpectLoadsStep expected:
                return Expect(_levelLoads == expected.Loads, $"{_levelLoads} level loads");
            case ExpectSavesStep expected:
            {
                _files?.Flush();
                _ = Slots;
                int files = _slotFiles is { } slotFiles ? new SnapshotFiles(slotFiles.SnapshotFolder(expected.Slot), _ => { }).List().Count : -1;
                return Expect(files == expected.Files, $"slot {expected.Slot} holds {files} saves");
            }
            case ExpectAliveStep:
                return Expect(_play.Player is { Alive: true } && _play.Level is { Outcome: LevelOutcome.Playing },
                    _play.Level is not { } played ? "nothing is played" : $"she is {(_play.Player?.Alive == true ? "alive" : "dead")}, the level {played.Outcome}");
            case RestartStep:
                if (_play.Active) return (false, "Play runs (quit to the main menu first)");
                // As a fresh start: the slots in memory are dropped and read again from the save root.
                _slots = null;
                _slotFiles = null;
                GD.Print("menu run: restart: the slots are read again");
                ShowMainMenu();
                return (true, null);
            default:
                return (false, $"unknown step {step}");
        }
    }

    /// <summary>The story game's K-th newest rolling autosave, level K's first, or the suspend save (the menu steps <c>damage</c> and <c>expect autosave</c>).</summary>
    private SnapshotEntry? FileOf(SnapshotKind kind, int number)
    {
        var files = _files ?? (_lastSnapshotFolder is { } folder ? new SnapshotFiles(folder, _ => { }) : null);
        var all = files?.List() ?? Array.Empty<SnapshotEntry>();
        return kind switch
        {
            SnapshotKind.Rolling => all.Where(e => e.Kind == SnapshotKind.Rolling).ElementAtOrDefault(number - 1),
            SnapshotKind.LevelStart => all.FirstOrDefault(e => e.Kind == SnapshotKind.LevelStart && Path.GetFileName(e.Path) == $"level-{number:00}.snap"),
            _ => all.FirstOrDefault(e => e.Kind == SnapshotKind.Suspend),
        };
    }

    private static string DescribeFile(SnapshotKind kind, int number) => kind switch
    {
        SnapshotKind.Rolling => $"rolling autosave {number} (newest first)",
        SnapshotKind.LevelStart => $"level {number}'s first autosave",
        _ => "the suspend save",
    };

    /// <summary>An expectation: met, or not yet (the next frame looks again), or failed after <see cref="MenuExpectFrames"/> frames.</summary>
    private (bool Done, string? Failure) Expect(bool met, string otherwise) =>
        met ? (true, null) : ++_menuFrames < MenuExpectFrames ? (false, null) : (false, otherwise);

    /// <summary>
    /// <c>play FILE until saved K</c>: the playthrough (its path relative to the step file) gives the player's input from
    /// now on, as <c>--playthrough</c> does, until <c>save_game</c> has run K times in the level it started in (<see cref="LevelFlow.SavesMade"/>:
    /// the slot no longer records a save point, spec §7); then it stops (she is left without input; the next step pauses). Its end before that
    /// fails the step.
    /// </summary>
    private (bool Done, string? Failure) MenuRunPlay(PlayStep step)
    {
        if (_menuPlay is not { } watch)
        {
            if (!_play.Active || _slot is null || _data is null) return (false, "no story game is played");
            string path = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(_args.MenuInput!))!, step.PlaythroughFile);
            var run = Playthrough.Parse(File.ReadAllText(path));
            run.DataSet = _data.Edition == DataEdition.AnniversaryEdition ? "ae" : "vanilla";
            _play.Playthrough = run;
            _menuPlay = (_levelNumber, step.UntilSaved, run);
            GD.Print($"menu run: {Path.GetFileName(path)} plays level {_levelNumber} until save_game has run {step.UntilSaved} time(s)");
            return (false, null);
        }
        if (_play.Level is { } played && played.Data.Number == watch.Level && played.Flow.SavesMade >= watch.Saves)
        {
            _play.Playthrough = null;
            _menuPlay = null;
            GD.Print($"menu run: level {played.Data.Number} ran save_game {played.Flow.SavesMade} time(s) by tick {played.Tick}");
            return (true, null);
        }
        if (watch.Run.Finished || watch.Run.Failed)
        {
            _menuPlay = null;
            return (false, $"the playthrough ended before save_game ran {watch.Saves} time(s): {watch.Run.Status}");
        }
        return (false, null);
    }

    /// <summary>A menu screen as its <see cref="MenuScreenIds"/> id (with the settings tab); null when no menu is open.</summary>
    private (MenuScreenId Id, int Tab)? ScreenOf(MenuScreen? screen) => screen switch
    {
        null => null,
        MainMenu => (MenuScreenId.Main, 0),
        NewGameScreen => (MenuScreenId.NewGame, 0),
        SlotScreen => (MenuScreenId.Slots, 0),
        EarlierAutosaveScreen => (MenuScreenId.Earlier, 0),
        ChapterSelectScreen => (MenuScreenId.Chapter, 0),
        MoviesScreen => (MenuScreenId.Movies, 0),
        TrainingScreen => (MenuScreenId.Training, 0),
        SettingsScreen => (MenuScreenId.Settings, _menu.Navigator.Top?.Tab ?? 0),
        PauseMenu => (MenuScreenId.Pause, 0),
        HelpScreen => (MenuScreenId.Help, 0),
        PauseTabsScreen { Tab: PauseTabsScreen.ItemsTab } => (MenuScreenId.PauseItems, 0),
        PauseTabsScreen { Tab: PauseTabsScreen.WeaponsTab } => (MenuScreenId.PauseWeapons, 0),
        PauseTabsScreen { Tab: PauseTabsScreen.DiaryTab } => (MenuScreenId.PauseDiary, 0),
        PauseTabsScreen { Tab: PauseTabsScreen.MovesTab } => (MenuScreenId.PauseMoves, 0),
        PauseTabsScreen => (MenuScreenId.Help, 0),
        Confirm => (MenuScreenId.Confirm, 0),
        ChallengesScreen => (MenuScreenId.Challenges, 0),
        ChallengeResultsScreen => (MenuScreenId.ChallengeResults, 0),
        _ => (MenuScreenId.Test, 0),
    };

    private string MenuRunScreen() => ScreenOf(_menu.Top) is { } shown ? MenuScreenIds.Name(shown.Id, shown.Tab) : "no menu";

    /// <summary>What Continue starts: <c>slot=N level=L difficulty=D</c>, or dashes when there is nothing to continue.</summary>
    private string MenuRunContinue() => _data is not null && Slots.ContinueSlot(_data.LevelNumbers) is { Last: { } last } slot
        ? $"slot={slot.Number} level={last} difficulty={SlotJson.Name(slot.Difficulty)}"
        : "slot=- level=- difficulty=-";

    /// <summary>Prints the menu run's line (and its failure) and quits: 0 every step passed, 10 a step failed.</summary>
    private void ReportMenuRun()
    {
        string set = _data?.Edition == DataEdition.AnniversaryEdition ? "ae" : "vanilla";
        GD.Print($"menu {Path.GetFileNameWithoutExtension(_args.MenuInput!)} {set}: steps {_menuPassed}/{_menuScript!.Steps.Count} {MenuRunContinue()}");
        if (_menuFailure is not null) GD.Print($"menu run failed: {_menuFailure}");
        GetTree().Quit(_menuFailure is null ? 0 : 10);
    }

    private async Task EnterCharactersAsync()
    {
        if (_data is not { } data) return;
        StopPlay();
        _picker.Hide();
        _overlay.Hide();
        SetLevelVisible(false);
        _camera.Current = false;
        await _characters.OpenAsync(data);
    }

    private async Task EnterCharactersInteractivelyAsync()
    {
        try
        {
            await EnterCharactersAsync();
        }
        catch (Exception ex)
        {
            // The mode already shows the message in its info label; it stays open so Esc still goes back.
            GD.PushError(ex.ToString());
        }
    }

    private void ShowStartScreen()
    {
        _characters.Close();
        _overlay.Show();
        SetLevelVisible(true);
        _camera.Current = true;
        _picker.Show();
    }

    private void SetLevelVisible(bool visible)
    {
        if (_level is not null) _level.Root.Visible = visible;
        if (_levelCharacters is not null) _levelCharacters.Root.Visible = visible && _levelCharacters.Enabled;
    }

    /// <summary>--character=CLASS [--anim=NAME] [--frame=N] [--orbit=...], or --character=all (smoke run).</summary>
    private async Task RunCharacterArgsAsync()
    {
        try
        {
            await EnterCharactersAsync();
            if (_args.AllCharacters)
            {
                int built = 0;
                var failed = new List<string>();
                foreach (var entry in _characters.Catalog)
                    if (await _characters.ShowClassAsync(entry.Name)) built++;
                    else failed.Add(entry.Name);
                GD.Print($"characters: {built} built, {failed.Count} failed{(failed.Count > 0 ? ": " + string.Join(", ", failed) : "")}");
                if (_args.ExitAfterLoad) GetTree().Quit(failed.Count == 0 ? 0 : 3);
                return;
            }

            string name = _args.Character!;
            if (!await _characters.ShowClassAsync(name))
            {
                Fail($"Could not show character class '{name}'.");
                return;
            }
            if ((_args.Animation is not null || _args.Frame is not null) && !_characters.Play(_args.Animation, _args.Frame))
            {
                Fail($"No animation '{_args.Animation}' in {name}.");
                return;
            }
            if (_args.Orbit is [var yaw, var pitch, var distance]) _characters.SetOrbit(yaw, pitch, distance);
            if (_args.ExitAfterLoad) GetTree().Quit(0);
            else if (_args.Screenshot is not null) _screenshotCountdown = _args.SettleFrames;
        }
        catch (Exception ex)
        {
            GD.PushError(ex.ToString());
            Fail($"Characters mode failed:\n\n{ex.Message}");
        }
    }

    /// <summary>--frame-stats: one frame's real time, with what was on screen; quits when the span has been measured.</summary>
    private void StepFrameStats()
    {
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        double ms = System.Diagnostics.Stopwatch.GetElapsedTime(_frameStamp, now).TotalMilliseconds;
        _frameStamp = now;
        if (_args.FrameStats is not { } seconds || !_play.Active || _loading.Visible) return;
        _frameStats ??= new FrameStats(_args.SettleFrames, seconds);
        bool done = _frameStats.Frame(new FrameSample(ms, Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000,
            Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000, _play.World?.Particles.Particles.Count ?? 0,
            (int)Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)));
        if (_frameStats.TakeWindowLine() is { } line) GD.Print(line);
        if (done && !_frameStatsPrinted) GetTree().Quit(0);
        if (done) PrintFrameStats();
    }

    /// <summary>--restore-bench: at the asked tick the level starts again over the loaded data, timed up to the new world's first tick; quits once printed.</summary>
    private void StepRestoreBench()
    {
        if (_args.RestoreBench is not { } ticks) return;
        if (_benched)
        {
            if (_play.RestoreBenchClock is null) GetTree().Quit(0);
            return;
        }
        if (_play.Level is not { Tick: var t } || t < ticks) return;
        _benched = true;
        var clock = Stopwatch.StartNew();
        _play.RestoreBenchClock = clock;
        StartPlay(_play.Level!.Data, 0);   // Stop() + Start() over the loaded level
    }

    private void PrintFrameStats()
    {
        if (_frameStats is null || _frameStatsPrinted) return;
        _frameStatsPrinted = true;
        var window = DisplayServer.GetName() == "headless" ? Vector2I.Zero : DisplayServer.WindowGetSize();
        int screen = DisplayServer.GetName() == "headless" ? 0 : DisplayServer.WindowGetCurrentScreen();
#if DEBUG
        const string config = "debug";
#else
        const string config = "release";
#endif
        GD.Print($"{_frameStats.Summary()} level={_levelNumber} window={window.X}x{window.Y} scale={DisplayServer.ScreenGetScale(screen):0.0} " +
                 $"refresh={DisplayServer.ScreenGetRefreshRate(screen):0} vsync={DisplayServer.WindowGetVsyncMode()} csharp={config} " +
                 $"editor={OS.HasFeature("editor")} latency={System.Runtime.GCSettings.LatencyMode}");
    }

    public override void _ExitTree()
    {
        // A quit while a level loads: its decoding stops at its next step and is waited for, so no load thread makes Godot objects while
        // the engine shuts down (Task 12's fix round: two runs of the first whole saves-check crashed quitting right after a level start).
        _loadCancel?.Cancel();
        try
        {
            _loadWork?.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException)
        {
            // cancelled or failed: either way it has stopped
        }
        _files?.Flush();   // a quit while an autosave is being written
        PrintFrameStats();
    }   // a run that ends before its span has been measured

    public override void _Process(double delta)
    {
        // --quit-after=F: F frames after the first level began; --quit-after=L:F: F frames after level L's Play started (its world
        // made, not yet begun: the start waits a frame or more for the floor).
        bool counting = _args.QuitAfterLevel is { } quitLevel ? _play.Active && _levelNumber == quitLevel && !_loading.Visible : _play.Active && _play.Player is not null;
        if (_args.QuitAfter is { } quitAfter && counting && ++_framesRun == quitAfter)
        {
            GD.Print($"quit-after: quitting at frame {_framesRun} ({(_loading.Visible ? "a level loading" : _play.Active ? $"playing, tick {_play.Level?.Tick}" : "no level")})");
            GetTree().Quit(0);
        }
        StepFrameStats();
        StepRestoreBench();
        if (_play.ChallengeCheck is { Done: true } challengeCheck && !_challengeReported)
        {
            _challengeReported = true;
            GD.Print(challengeCheck.Line);
            GetTree().Quit(challengeCheck.Passed ? 0 : 11);
            return;
        }
        // Real time, not game time: with --fixed-fps a slow load would otherwise use up the budget in a few seconds.
        double timeout = BatchTimeoutSeconds + (_args.ScriptCheck ?? 0)
                         + (_args.Playthrough is null && _args.MenuInput is null && _args.Drive is null && _args.Fights is null ? 0 : PlaythroughTimeoutSeconds)
                         + (_args.Fights is null ? 0 : FightsTimeoutSeconds)
                         + (_args.ChallengeCheck is null ? 0 : PlaythroughTimeoutSeconds)
                         + (_args.Saves is null && _args.SaveEvery is null ? 0 : FightsTimeoutSeconds);   // the check's windows run twice
        if (_args.Batch && _batchClock.Elapsed.TotalSeconds > timeout)
        {
            GD.PushError($"batch run did not finish within {timeout} s");
            GetTree().Quit(4);
            return;
        }
        // Play time of a story game: real seconds while Play runs (not paused, not loading).
        _session?.Tick(delta, _play.Active && !_play.Paused && !_loading.Visible);
        ShowRestoreNotice();
        if (_menuScript is not null) StepMenuRun();
        if (_play.ScriptCheck is { Done: true } check && _scriptLine is null)
        {
            _scriptLine = check.Line;
            _scriptFailures = check.Failures;
            _scriptCheckCountdown = DisplayServer.GetName() == "headless" ? 1 : _args.SettleFrames;
        }
        if (_playthroughCountdown >= 0 && --_playthroughCountdown == 0)
        {
            _playthroughCountdown = -1;
            ReportPlaythrough();
            return;
        }
        if (_scriptCheckCountdown >= 0 && --_scriptCheckCountdown == 0)
        {
            _scriptCheckCountdown = -1;
            ReportScriptCheck();
            return;
        }
        if (_walkCountdown >= 0 && --_walkCountdown == 0)
        {
            _walkCountdown = -1;
            ReportWalkCheck();
            return;
        }
        OpenMenuOverPlay();
        if (_screenshotCountdown < 0 || --_screenshotCountdown > 0) return;
        _screenshotCountdown = -1;
        var path = _args.Screenshot!;
        var error = GetViewport().GetTexture().GetImage().SavePng(path);
        if (error != Error.Ok)
        {
            Fail($"Could not save screenshot to '{path}': {error}");
            return;
        }
        GD.Print($"screenshot: {path}" + (DisplayServer.GetName() == "headless" ? "" : $" fps={Engine.GetFramesPerSecond():0}"));
        GetTree().Quit(_playthroughFailures.Count == 0 ? 0 : 9);   // a playthrough's script errors still fail the run
    }

    private void SaveScreenshot()
    {
        var folder = ProjectSettings.GlobalizePath("user://screenshots");
        DirAccess.MakeDirRecursiveAbsolute(folder);
        var edition = _data?.Edition.ToString() ?? "none";
        string what = _characters.Visible ? _characters.Current?.Character.ClassName ?? "characters" : $"level{_levelNumber}";
        var path = Path.Combine(folder, $"{edition}-{what}-{DateTime.Now:yyyyMMdd-HHmmss}.png");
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
        var dialog = new AcceptDialog { Title = "Chrysalis", DialogText = message };
        dialog.Confirmed += () => { dialog.QueueFree(); then?.Invoke(); };
        dialog.Canceled += () => { dialog.QueueFree(); then?.Invoke(); };
        AddChild(dialog);
        dialog.PopupCentered();
    }
}
