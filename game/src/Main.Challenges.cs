using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Game.Localization;
using OniNextgen.Game.Menus;
using OniNextgen.Game.Saves;
using OniNextgen.Simulation;

namespace OniNextgen.Game;

/// <summary>
/// The challenge levels in the game (challenge spec §4): a challenge is loaded from <c>res://challenges/NAME.level</c>
/// over the player's data and played with no slot. There are no autosaves, no Continue and no suspend save, and the slot
/// system is never touched. The difficulty is asked when the challenge is chosen from the Challenges list (Easy, Normal
/// or Hard; from the command line: <c>--difficulty</c>, else Normal), and Restart and Again keep it.
/// </summary>
public partial class Main
{
    private string? _challengeName;
    private bool _challengeReported;

    private static string ChallengePath(string name) => $"res://challenges/{name}.level";

    /// <summary>A challenge from the menus at the chosen difficulty: a session with no slot (a fresh memory store), Play from the menus.</summary>
    private void StartChallenge(string name, Difficulty difficulty)
    {
        BeginMenuSession(PlayModeKind.Challenge, difficulty);
        _ = LoadChallengeAsync(name);
    }

    /// <summary><c>--challenge=NAME</c>: a challenge session with no slot at <c>--difficulty</c> (Normal by default), outside the menus.</summary>
    private void StartChallengeFromArgs(string name)
    {
        _session = new PlaySession(PlayModeKind.Challenge, null, _args.Difficulty ?? Difficulty.Normal);
        SetSlot(null);
        DropFiles();
        _ = LoadChallengeAsync(name);
    }

    private async Task LoadChallengeAsync(string name)
    {
        if (_data is not { } data || _loading.Visible) return;
        _picker.Hide();
        StopPlay();
        _levelLoads++;
        _challengeName = name;
        _challengeReported = false;
        _loading.Begin(Strings.Format("loading.challenge", Strings.Get(ChallengeCatalog.TitleKey(name))));
        var clock = Stopwatch.StartNew();
        LevelData? levelData = null;
        var cancel = new System.Threading.CancellationTokenSource();
        _loadCancel = cancel;
        try
        {
            string path = ChallengePath(name);
            string text = Godot.FileAccess.GetFileAsString(path);
            if (Godot.FileAccess.GetOpenError() != Error.Ok) throw new System.IO.IOException($"{path}: {Godot.FileAccess.GetOpenError()}");
            var challenge = ChallengeParser.Parse(text, name + ".level");
            var armory = _weapons?.Armory;
            var armoryArt = _weapons?.ParticleArt;
            var work = Task.Run(() =>
            {
                (Armory Armory, IReadOnlyDictionary<string, ParticleArt> Art)? fresh = armory is null ? LoadArmory(data) : null;
                var load = new LoadOptions
                {
                    Progress = p =>
                    {
                        cancel.Token.ThrowIfCancellationRequested();   // the game is quitting (_ExitTree): stop decoding
                        _loading.Report(0.9f * p);
                    },
                };
                var loaded = ChallengeDataLoader.Load(data, challenge, fresh?.Armory ?? armory!, line => GD.Print(line), _settings.TextEncoding, load);
                try
                {
                    var known = fresh?.Art ?? armoryArt;
                    var art = new Dictionary<string, ParticleArt>(StringComparer.Ordinal);
                    if (loaded.Particles is { } library)
                        foreach (var (key, value) in WeaponAssets.DecodeParticleArt(data, library, challenge.HostLevel, known)) art.TryAdd(key, value);
                    // Power-up models the host level file holds (level 1's LSI), as LoadLevelAsync decodes them.
                    var looks = (fresh?.Armory ?? armory)?.PowerUps ?? Array.Empty<PowerUpLook>();
                    foreach (var (key, value) in WeaponAssets.DecodePowerUpArt(data, looks, challenge.HostLevel, known)) art.TryAdd(key, value);
                    cancel.Token.ThrowIfCancellationRequested();
                    return (loaded, fresh, art);
                }
                catch
                {
                    loaded.Dispose();   // cancelled or failed: nobody gets the level data
                    throw;
                }
            }, cancel.Token);
            _loadWork = work;
            var (built, freshArmory, levelArt) = await work;
            levelData = built;
            if (freshArmory is { } f && ReferenceEquals(data, _data)) _weapons = new WeaponAssets(f.Armory, f.Art);
            _weapons?.SetLevelParticleArt(levelArt);
            ShowLevel(levelData.Level, EmptyCharacters());
            // The background where no fog colour is set (Play's fog view paints its colour over it).
            _environment.BackgroundMode = Godot.Environment.BGMode.Color;
            _environment.BackgroundColor = new Color(challenge.Sky.X, challenge.Sky.Y, challenge.Sky.Z);
            _levelData = levelData;
            levelData = null;
            StartPlay(_levelData, 0);
            if (_args.ChallengeCheck is { } waves && _args.Challenge == name)
                _play.ChallengeCheck = new ChallengeCheck(name, data.Edition == DataEdition.AnniversaryEdition ? "ae" : "vanilla", waves);
            // --exec lines, as a --level run has them (scripts/menu-shots.sh's results picture: --exec=0:lose); a restart has none.
            if (!_menuGame && _args.Challenge == name) _play.ExecLines = _args.Exec;
            UiFonts.SetBitmapFamily(_levelData.Interface.Font, _levelData.Text.Encoding);
            var level = _levelData.Level;
            GD.Print($"challenge {name}: {clock.ElapsedMilliseconds} ms, {level.Geometry.TriangleCount} triangles, {level.Textures.Count} textures " +
                     $"({level.Textures.Count(t => ReferenceEquals(t, ChallengeRoomBuilder.Neutral))} neutral), {level.Collision.TriangleCount} collision triangles, " +
                     $"{level.Navigation.CellCount} nav cells, {_levelData.Classes.Count} classes");
            _overlay.SetLevel(level, clock.ElapsedMilliseconds);
            if (_args.ExitAfterLoad) GetTree().Quit(0);
            else if (_args.Screenshot is not null) _screenshotCountdown = _args.SettleFrames;   // let rendering settle first
        }
        catch (OperationCanceledException)
        {
            // The game quits: nothing to show.
        }
        catch (Exception ex)
        {
            levelData?.Dispose();
            GD.PushError(ex.ToString());
            Fail($"Could not load the challenge '{name}':\n\n{ex.Message}", LeaveChallenge);
        }
        finally
        {
            _loadCancel = null;   // before the dispose: _ExitTree must not cancel a disposed source
            cancel.Dispose();
            _loading.End();
        }
    }

    /// <summary>The pause menu's Restart and the results' Again: a new world over the loaded level (Stop, then Start, as --restore-bench does).</summary>
    private void RestartChallenge()
    {
        if (_levelData?.Challenge is null) return;
        _menu.CloseAll();
        GD.Print($"challenge {_challengeName}: restart");
        StartPlay(_levelData, 0);
        UpdatePlayFocus();
    }

    /// <summary>The Challenges list (the main menu's Challenges, and where Quit returns), focused on the challenge last played.</summary>
    private ChallengesScreen ChallengesPage()
    {
        var screen = new ChallengesScreen(ChallengeCatalog.All, _challengeName);
        screen.Chosen += id => _menu.Push(ChallengeDifficultyPage(id));
        return screen;
    }

    /// <summary>A challenge's difficulty, asked at each start (the user's ruling): New Game's three buttons, Normal focused, under the challenge's title.</summary>
    private NewGameScreen ChallengeDifficultyPage(string id)
    {
        var screen = new NewGameScreen(0, "challenge.difficulty_title", Strings.Get(ChallengeCatalog.TitleKey(id)), "challenge.difficulty_note");
        screen.Start += (_, difficulty) => StartChallenge(id, difficulty);
        return screen;
    }

    /// <summary>Esc or Start in a challenge (challenge spec §4): Resume, Restart, Moves, Help, Settings, Quit to menu (no save options).</summary>
    private void ShowChallengePauseMenu()
    {
        var pause = new PauseMenu(PauseMenu.ChallengeIds);
        pause.Resume += () => _menu.CloseAll();
        pause.RestartChallenge += RestartChallenge;
        pause.Moves += () => _menu.Push(PauseTabs(PauseTabsScreen.MovesTab));
        pause.Help += () => _menu.Push(PauseTabs(PauseTabsScreen.HelpTab));
        pause.SetItemEnabled("settings", true);
        pause.Settings += () => _menu.Push(SettingsPage(0, overPlay: true));
        pause.QuitToMenu += () => _menu.Push(Confirm.Ask("challenge.quit_title", "challenge.quit_body", LeaveChallenge));
        _menu.Show(pause);
        UpdatePlayFocus();   // the world, its sound and films freeze; the mouse is freed
    }

    /// <summary>
    /// The challenge ended (its death has faded, or it was won): the results over the frozen world. The director froze the
    /// outcome, so a death during the victory delay still ends as a win. Again starts it afresh at the same difficulty; Menu
    /// leaves it (to the Challenges list from the menus).
    /// </summary>
    private void ShowChallengeResults()
    {
        if (_play.Level?.Challenge is not { } director)
        {
            LeaveChallenge();
            return;
        }
        var r = director.Summary;
        GD.Print($"challenge {_challengeName}: {r.End}, waves {r.WavesCleared}/{r.Waves}, {r.Ticks} ticks, {r.Kills} kills, {r.Respawns} respawned");
        var screen = new ChallengeResultsScreen(r);
        screen.Again += RestartChallenge;
        screen.ToMenu += LeaveChallenge;
        _menu.Show(screen);
        UpdatePlayFocus();
    }

    /// <summary>Out of a challenge: from the menus to the Challenges list over the main menu (nothing written), else to the level picker.</summary>
    private void LeaveChallenge()
    {
        if (_menuGame)
        {
            QuitToMainMenu();
            return;
        }
        StopPlay();
        _picker.Show();
        UpdatePlayFocus();
    }
}
