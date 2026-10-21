using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Simulation;
using OniTexture = OniNextgen.Formats.Domain.Texture;

namespace OniNextgen.Game;

/// <summary>
/// Viewer entry point: data folder → start screen (Levels or Characters) → background load → fly-through with debug
/// tools and placed characters, Play (Konoko under the movement controller, the level's scripts running), or the
/// Characters mode.
/// </summary>
public partial class Main : Node3D
{
    /// <summary>
    /// Unattended runs (--exit-after-load, --screenshot, --print-levels) quit with exit code 4 after this long; a script
    /// check gets its game time on top (a window runs it in real time).
    /// </summary>
    private const double BatchTimeoutSeconds = 180;

    private readonly Settings _settings = Settings.Load();
    private readonly ViewerArgs _args = ViewerArgs.Parse(OS.GetCmdlineUserArgs());
    private readonly Bookmarks _bookmarks = new();
    private GameData? _data;
    // The data set's weapons, particle classes and impact tables with their Godot assets: loaded with the first Play.
    private WeaponAssets? _weapons;
    private LevelPicker _picker = null!;
    private LoadingScreen _loading = null!;
    private DebugOverlay _overlay = null!;
    private FreeCamera _camera = null!;
    private CharacterMode _characters = null!;
    private PlayMode _play = null!;
    private SparringPanel _sparring = null!;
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
    // Uploads of the current level's characters; cleared and disposed when the level (or its characters) is unloaded.
    private Dictionary<OniTexture, ImageTexture> _characterTextures = new();

    public override void _Ready()
    {
        RenderingServer.SetDebugGenerateWireframes(true);
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.08f, 0.09f, 0.11f),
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
        PlayInput.Register();
        _play = new PlayMode { Name = "Play" };
        AddChild(_play);
        _play.ScriptFinished += OnScriptFinished;
        _play.DuelFailed += message => Fail($"Duel: {message}");
        SoundPlayer.CreateBuses(_args.Mute);
        _play.Sound.Settings = _settings;
        _play.Hud.Settings = _settings;
        _play.ScreensChanged += UpdatePlayFocus;
        // Until Task 30's checkpoints: both choices of the death screen restart the level.
        _play.DeathChosen += retry => { _ = LoadLevelAsync(_levelNumber, play: true); };
        _play.RangeFailed += message => Fail($"Range: {message}");

        var ui = new CanvasLayer();
        AddChild(ui);
        _overlay = new DebugOverlay
        {
            Camera = _camera, PlayCamera = _play.Camera, PlayStatus = () => _play.Active ? _play.Status : null,
            ScriptStatus = () => _play.Active ? _play.ScriptStatus : null,
        };
        ui.AddChild(_overlay);
        _sparring = new SparringPanel { Name = "Sparring" };
        ui.AddChild(_sparring);
        _sparring.Bind(_play);
        _loading = new LoadingScreen();
        ui.AddChild(_loading);
        _picker = new LevelPicker();
        ui.AddChild(_picker);
        _picker.LevelChosen += number => _ = LoadLevelAsync(number, play: false);
        _picker.PlayChosen += number => _ = LoadLevelAsync(number, play: true);
        _picker.ChangeFolderRequested += AskForFolder;
        _picker.CharactersRequested += () => _ = EnterCharactersInteractivelyAsync();

        StartWithConfiguredFolder();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (_characters.Visible && key.Keycode != Key.F12) return;   // the Characters mode handles its own keys
        switch (key.Keycode)
        {
            case Key.Escape:
                if (_data is not null && !_loading.Visible)
                {
                    _picker.Visible = !_picker.Visible;
                    UpdatePlayFocus();
                }
                break;
            case Key.F8 when _play.Active && !_picker.Visible:
                SetFlying(!_flying);
                break;
            case Key.F10 when _play.Active && !_picker.Visible:
                _sparring.Visible = !_sparring.Visible;
                _sparring.Sync();
                UpdatePlayFocus();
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
            case Key.F9 when _level is not null:
                _level.SetCollisionVisible(!_level.CollisionVisible);
                _play.SetVolumesVisible(_level.CollisionVisible);   // with the trigger-volume boxes in Play (R-TrigVol)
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
        _weapons = null;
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
            else if (_args.Level is int number) _ = LoadLevelAsync(number, _args.Play);
        }
        // R-VIDEO: the intro plays at start-up (vanilla only; never in batch runs or with --no-intro).
        if (_args.Batch || _args.NoIntro) Continue();
        else IntroVideo.PlayIfAvailable(this, data.Folder, Continue);
    }

    private async Task FillPickerAsync(GameData data)
    {
        try
        {
            _picker.ShowReading(data.Edition);
            var levels = await Task.Run(() => data.LevelNumbers.Select(n => new LevelEntry(n, ReadName(data, n))).ToList());
            if (!ReferenceEquals(data, _data)) return;
            _picker.SetLevels(levels, data.Edition);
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

    private async Task LoadLevelAsync(int number, bool play)
    {
        if (_data is not { } data || _loading.Visible) return;
        _picker.Hide();
        StopPlay();
        _loading.Begin($"Loading level {number}…");
        var clock = Stopwatch.StartNew();
        LevelData? levelData = null;
        try
        {
            var armory = _weapons?.Armory;
            var armoryArt = _weapons?.ParticleArt;
            (Level, LevelData?, LevelCharacters, (Armory Armory, IReadOnlyDictionary<string, ParticleArt> Art)?,
                IReadOnlyDictionary<string, ParticleArt>?) loadedAll = await Task.Run(() =>
            {
                // Play loads the data set's armory once, then the level with everything its level world reads (objects,
                // placements and their classes with animations, also the sparring partners', text, sounds and the
                // scripts; milestone 5a); the viewer loads the level only.
                (Armory Armory, IReadOnlyDictionary<string, ParticleArt> Art)? weapons = play && armory is null ? LoadArmory(data) : null;
                var progress = new LoadOptions { Progress = p => _loading.Report(0.8f * p) };
                var forPlay = play
                    ? LevelDataLoader.Load(data, number, weapons?.Armory ?? armory!, new LevelDataOptions(Scripts: !_args.NoScripts, TextEncoding: _settings.TextEncoding, Load: progress))
                    : null;
                // The level's environment particle classes (forcefields, lock lights…) need their art too (milestone 5a).
                var levelArt = forPlay?.Particles is { } library
                    ? WeaponAssets.DecodeParticleArt(data, library, number, weapons?.Art ?? armoryArt)
                    : null;
                return (forPlay?.Level ?? LevelLoader.Load(data, number, progress), forPlay, LoadLevelCharacters(data, number), weapons,
                    levelArt);
            });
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
                StartPlay(_levelData);
                // The ruling "Text from the user's files": every decoded string of the level must have its glyphs.
                var missing = UiFonts.Missing(_levelData.Text.AllText);
                GD.Print($"text glyphs missing: {missing.Count}{(missing.Count > 0 ? $" ({string.Concat(missing.Take(40))})" : "")} " +
                         $"({_levelData.Text.Encoding.WebName})");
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
            else if (_args.ScriptedPlay) { }   // the screenshot or the walk check follows when the script ends
            else if (_args.Screenshot is not null) _screenshotCountdown = _args.SettleFrames; // let rendering settle first
        }
        catch (Exception ex)
        {
            levelData?.Dispose();
            GD.PushError(ex.ToString());
            Fail($"Could not load level {number}:\n\n{ex.Message}", () => _picker.Show());
        }
        finally
        {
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
        var art = WeaponAssets.DecodeParticleArt(data, armory.Particles);
        GD.Print($"armory: {armory.Weapons.Count} weapons, {armory.Particles.Classes.Count} particle classes, " +
                 $"{art.Count} particle textures and geometries in {clock.ElapsedMilliseconds} ms");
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
            return new LevelCharacters
            {
                Placements = Array.Empty<CharacterPlacement>(),
                Classes = new Dictionary<string, Character>(),
                Unresolved = Array.Empty<CharacterPlacement>(),
                Issues = new[] { new LoadIssue($"level {number} characters: {ex.Message}") },
                UnresolvedPlaceholders = Array.Empty<string>(),
            };
        }
    }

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
    }

    /// <summary>
    /// Plays the level (Konoko at the player start, armed as placed, the level's weapons and power-ups lying around, its
    /// scripts running unless --no-scripts) with its placed classes as sparring partners; scripted runs take their input
    /// from --input; --script-check records the script check.
    /// </summary>
    private void StartPlay(LevelData data)
    {
        InputScript? script = null;
        if (_args.ScriptedPlay)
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
        var options = new LevelWorldOptions
        {
            SavePoint = _args.FromSave ?? 0, Scripts = !_args.NoScripts, Trace = _args.ScriptTrace,
            // Modal screens are shown and dismissed by the player; unattended runs dismiss them (unless --keep-modals).
            AutoDismissModals = _args.Batch && !_args.KeepModals,
            Combat = new CombatSettings { DisableFade = !_args.WeaponFade }, FlipLift = _args.FlipLift,
            PlayerStart = _args.Spawn is [var x, var y, var z, var degrees]
                ? (new System.Numerics.Vector3(x, y, z), Mathf.DegToRad(degrees))
                : null,
        };
        _play.SetArmory(_weapons ?? new WeaponAssets(Armory.Empty), data.Placements);
        _play.Start(data, options, _characterTextures, script, _args.Play ? _args.Orbit : null, _level);
        _play.SetClasses(data.Placements.Select(p => p.ClassName).Distinct(StringComparer.Ordinal)
            .Where(data.Classes.ContainsKey).Select(name => data.Classes[name]).ToList());
        if (_args.ScriptCheck is { } seconds)
            _play.ScriptCheck = new ScriptCheck(_play.Level!, seconds * 60, null, false, ScriptCheck.IsModLevel(data.Edition, data.Number));
        if (_args.Aggression is { } aggression) _play.Roster.SetAggression(aggression);
        if (_args.Passive) _play.Roster.SetPassive(true);
        if (_args.Duel is { } duel) _play.StartDuel(duel);
        if (_args.LayOutWeapons) _play.LayOutWeaponsWhenPlaced();
        if (_args.Range is { } range)
        {
            if (_args.Weapon is not { } weapon)
            {
                Fail("--range needs --weapon=NAME");
                return;
            }
            _play.StartRange(range, weapon, _args.PartnerWeapon, _args.Partners);
        }
        _play.ScriptedLook = _args.Look is [var lookX, var lookY] ? new Vector2(lookX, lookY) : null;
        _play.ExecLines = _args.Exec;
        _play.SetLit(_charactersLit);
        _levelCharacters?.SetPlayerHidden(true);
        if (_levelCharacters is not null) _overlay.SetCharacters(_levelCharacters.Summary);
        _flying = false;
        _camera.Current = false;
        UpdatePlayFocus();
    }

    private void StopPlay()
    {
        bool active = _play.Active;
        if (active) _play.Stop();
        _levelData?.Dispose();
        _levelData = null;
        if (!active) return;
        _sparring.Visible = false;
        _levelCharacters?.SetPlayerHidden(false);
        if (_levelCharacters is not null) _overlay.SetCharacters(_levelCharacters.Summary);
        _flying = false;
        _camera.Current = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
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
        bool playing = !_picker.Visible && !_flying;
        _play.Paused = !playing;
        // A modal or death screen needs the mouse (its buttons) and has the keys.
        playing &= !_play.ScreenOpen;
        // The sparring panel keeps the fight going but needs the mouse: a world click must not take it back.
        _play.MouseFree = _sparring.Visible;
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
    /// Prints the walk-check line and quits: 0 passed, 5 failed; a duel prints its duel-check line instead and quits with
    /// 0 or 6, a range its range-check line and 0 or 7 (FPS is judged only with a window).
    /// </summary>
    private void ReportWalkCheck()
    {
        double? fps = DisplayServer.GetName() == "headless" ? null : Engine.GetFramesPerSecond();
        if (_play.Range is { } range)
        {
            bool windowed = fps is not null;
            GD.Print($"range level {_levelNumber} '{_play.Setup?.Character.ClassName}' {_args.Weapon} vs {_args.Partners} × " +
                     $"'{_args.Range}' {_args.PartnerWeapon ?? _args.Weapon}: {range.Summary(windowed)}");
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
            GD.Print($"duel level {_levelNumber} '{_play.Setup?.Character.ClassName}' vs '{partner}': {duel.Summary(fps)}");
            GetTree().Quit(duel.Failures(fps).Count == 0 ? 0 : 6);
            return;
        }
        if (_args.Duel is not null)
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
        GD.Print(_scriptLine + (fps is { } f ? $" fps={f:0}" : ""));
        foreach (var failure in failures) GD.Print($"script check failed: {failure}");
        GetTree().Quit(failures.Count == 0 ? 0 : 8);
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

    public override void _Process(double delta)
    {
        // Real time, not game time: with --fixed-fps a slow load would otherwise use up the budget in a few seconds.
        double timeout = BatchTimeoutSeconds + (_args.ScriptCheck ?? 0);
        if (_args.Batch && _batchClock.Elapsed.TotalSeconds > timeout)
        {
            GD.PushError($"batch run did not finish within {timeout} s");
            GetTree().Quit(4);
            return;
        }
        if (_play.ScriptCheck is { Done: true } check && _scriptLine is null)
        {
            _scriptLine = check.Line;
            _scriptFailures = check.Failures;
            _scriptCheckCountdown = DisplayServer.GetName() == "headless" ? 1 : _args.SettleFrames;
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
        var dialog = new AcceptDialog { Title = "oni-nextgen", DialogText = message };
        dialog.Confirmed += () => { dialog.QueueFree(); then?.Invoke(); };
        dialog.Canceled += () => { dialog.QueueFree(); then?.Invoke(); };
        AddChild(dialog);
        dialog.PopupCentered();
    }
}
