using System;
using System.Collections.Generic;
using System.Globalization;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Game;

/// <summary>
/// User arguments after "--": --level=N loads that level at start; --exit-after-load quits after loading
/// (exit code 0 = no issues, 3 = issues, 2 = failure); --print-levels prints the level list and quits;
/// --camera=x,y,z,yaw,pitch sets the free camera pose after the level is framed (metres, radians);
/// --screenshot=PATH saves a PNG of the view to PATH and quits (needs a window, not --headless); --settle=N waits N frames
/// before taking it (default 30; use a few hundred to read a steady FPS in the overlay).
/// Characters: --character=CLASS opens the Characters mode on that class (--character=all with --exit-after-load builds
/// every class and quits); --anim=NAME picks an animation (default: the idle) and plays it; --frame=N shows that frame,
/// paused; --orbit=yaw,pitch,distance sets the orbit camera (degrees, degrees, metres; yaw 0 looks at the character's front).
/// Play (milestone 3): --play with --level=N plays that level from its player start; --input=SCRIPT drives Konoko with a
/// scripted input (see InputScript) and makes the run unattended: when the script ends it either takes the --screenshot
/// (the character freezes first) or reports the run, both after --settle frames. In Play, --orbit sets the play camera
/// relative to Konoko's facing (yaw 0 = behind her); --spawn=x,y,z,facing starts her elsewhere (Oni units, degrees),
/// e.g. at the foot of a staircase; --look=dx,dy turns the play camera every rendered frame by that much mouse motion
/// (pixels, through the same path as the mouse; for checking the camera against walls while it turns).
/// --collision shows the level's collision triangles (F9). --nav-grid shows the pathfinding grids and room connections
/// (Shift+F9; milestone 5b, docs/formats/ai.md §5). --flip-lift gives Konoko's jump flip extra lift (R-FlipPhysics
/// option, off by default).
/// Duels (milestone 4): --duel=CLASS with --play spawns a sparring partner of that placed class in front of Konoko at
/// the start; with --input the run reports a duel check (like the walk check) instead; --aggression=0..1 sets the
/// partners' aggression (default 0.5); --passive makes them passive (they face her and block, for screenshots);
/// --partner-health=PERCENT starts a duel or range partner at that share of its health (the hit flash's colours, R-HealthFlash).
/// --duel-ai=CLASS (milestone 5b-3) is --duel with an AI partner instead: the class's MELE profile in that level fights
/// her (techniques, reactions, block roll; docs/formats/ai.md §4.2), and the duel line counts its techniques.
/// Ranges (milestone 4b): --range=CLASS plays the level and gives Konoko --weapon=NAME (one shot short of full, 3
/// spares) against --partners=N (1–8, default 1) armed sparring partners of that placed class 40 units ahead, holding the
/// same weapon or --partner-weapon=NAME; with --input the run reports a range check (like the duel check) instead, its
/// partners holding their fire until she has reloaded and fired. --range-ai=CLASS:CMBT (milestone 5b-4) is --range with one
/// partner driven by the gun AI and that CMBT profile (its class's dodging and MELE profile, the weapon most of the
/// class's armed placements hold unless --partner-weapon names one); the line is <c>range-ai level …</c>. --freeze-orbit=yaw,pitch,distance: when a scripted run
/// freezes for its --screenshot, the play camera moves to that orbit around Konoko (as --orbit: degrees, degrees, metres,
/// yaw 0 = behind her), e.g. a side view of a scripted range, whose camera otherwise looks past her at the partner.
/// --weapon-fade turns the original fade of dropped weapons back on (R-Drop; by default they stay). --armory lays out the
/// weapon rack (B in Play: every real weapon with two spares, in a row in front of Konoko) once she stands on the floor.
/// Level scripts (milestone 5a): Play runs the level's BSL scripts; --no-scripts plays without them (no script engine:
/// nobody is spawned, triggers are inert, the sandbox of earlier milestones); --script-trace prints every task start and
/// end and every command call with its arguments; --from-save=K starts at save point K (the engine variable save_point);
/// --script-check=S plays the level for S seconds of game time and prints the script check's line (exit 0 passed, 8
/// failed; with a window, after --settle frames, with the FPS). --exec=T:LINE (repeatable) runs one line of BSL as a
/// console line before world tick T (0 = right after main), in the order given: a debug cheat for screenshots and checks
/// (e.g. --exec=0:trig_activate 3). Sound (milestone 5a): --mute plays nothing (the sound player still runs).
/// Presentation (milestone 5a): --no-intro skips the intro video (batch runs never play it); --keep-modals keeps a
/// batch run from dismissing the scripts' modal screens (text consoles, splash screens), e.g. to screenshot them;
/// --keep-modals=consoles keeps only the text consoles (the splash screens before them close at once).
/// Play tools (milestone 5a): --labels starts with the character labels shown (L toggles them); --ai-debug (milestone
/// 5b-1) starts with the AI debug overlay shown (F11 toggles it: vision cones, noise rings, AI lines). HUD screenshots:
/// --no-overlay hides the debug overlay, --hud-help starts with the original HUD help shown (H toggles it),
/// --classic-font and --hud-mirror switch the ClassicBitmapFont and HudMirror settings on for the run (not saved). A level's end (win)
/// loads the next level at save point 0; --input, --exec, --spawn, --duel, --range, --from-save and --script-check
/// apply only to the level named by --level, not to a level reached by win or a retry.
/// --playthrough=FILE (milestone 5a Task 31, implies --play, unattended): the step file (Playthrough) drives Konoko
/// through the level and on into the next one; the run prints the playthrough line and exits 0 (finished, no script
/// error, only allow-listed stubs, 60+ FPS with a window) or 9; with --screenshot a finished run saves the picture of
/// where it stopped instead (a route cut short is a way to picture a moment of the level).
/// --drive=first|last|N (demo roadmap D2, implies --play, unattended; scripts/levels-check.sh): the level completion
/// harness's player (ObjectiveDriver) plays the level from its start (first), from its highest save_game point (last;
/// without a stored continue she starts where the scripts save it) or from save point N, to its end and through the next level's opening; the
/// run prints the "levels level" line and the stall details and exits 0 (the check script judges the line). With --walk
/// (scripts/walk-levels-check.sh) she walks to each target with the player's controls instead of being moved there, and the
/// run also prints the "walk start", "walk gap" and "walk level" lines (ObjectiveDriver.Walk); --walk-trace adds a "walk
/// trace" line every 30 ticks of a walk; --walk-start ends the run once the level's start is checked.
/// Menus (milestone 6): --language=en|ru shows our own text in that language for this run (not saved); --menu=SCREEN
/// opens that menu screen at start (MenuScreenIds: main, help, confirm-delete, test…; pause and help with --level=N --play
/// open over Play), e.g. for --screenshot; --dev starts on the developer level picker (Esc in Play toggles it), as every
/// run did before milestone 6. A plain start shows the main menu; --level, --character, --print-levels and every batch
/// flag start directly as before (BootFlow). --difficulty=easy|normal|hard plays a --level run (and every batch run) at
/// that difficulty (default Normal; a game from the menus plays at its save slot's). --costume-seed=N (ai.md §1.3, R-Class): the game seed of the
/// random costumes for a --level run without --slot and for a New Game made in this run; without it such a --level run and every unattended run's
/// New Game use the fixed seed 0 (deterministic checks), a player's New Game draws one, and a story game (--level with --slot=K, the menus) uses
/// its slot's.
/// Save slots (milestone 6): --save-root=DIR keeps the slots (DIR/saves-ae/, DIR/saves-vanilla/) and reads the 5a continue
/// files from DIR instead of the game's user folder (checks and screenshots use a throw-away folder; a batch run without it
/// keeps the slots in memory and writes nothing); --slot=1..3 with --level plays from that slot's game (its continues, so
/// --from-save starts from them, its difficulty, and the slot is written as in a game from the menus); --unlock-all lists
/// the start of every level of the data set in Load (a debug aid).
/// Settings (milestone 6): --settings=FILE reads and writes the settings in FILE instead of the game's user://settings.cfg
/// (checks use a throw-away file); a batch run without it reads the user's settings but never writes them.
/// --fights=K [--fights-stand=N] (implies --play, unattended; scripts/fights-check.sh): the fight sweep (FightSweep) plays
/// the level from save point K, stopping to let the AIs fight her; with --fights-stand she stands, hurtable, from stop N on.
/// --frame-stats=S (a measuring tool, unattended, with --input or --fights): after --settle frames of Play, S real seconds of
/// frame times (FrameStats); prints "frame-stats window" lines, then the "frame-stats" line, and quits 0.
/// --restore-bench=TICKS (a measuring tool, unattended, with --level and --play): once the level has run TICKS ticks, it is
/// started again over the loaded data (Stop and Start, as a restore will) and the time to the new world's first tick is printed
/// as the "restore-bench" line; quits 0. Headless it has no GPU uploads in it: a floor.
/// --saves=K (mid-level saves Task 12; scripts/saves-check.sh): --fights=K with the save check (SaveCheck) on: at seeded ticks, and
/// whenever a coverage row is live with fewer than two saves behind it, the world is captured, --saves-window=N ticks (default
/// 900) run on taped, the snapshot is restored in place and the tape replayed, compared hash by hash and byte by byte;
/// --saves-seed=S (default 1) seeds the moments. --save-every=N (with --drive or --fights): the world is captured and restored
/// in place every N ticks, with no replay (spec §8.6: the run must end as the plain one does). --reset-every=N: the plain twin of
/// --save-every=N, for the check's plain runs: at the same moments the physics space is made anew and the restore's settle ticks
/// pass, as a restore's are, without a capture or restore (GodotCollisionWorld.ResetSpace: Godot's answers at ties depend on the
/// space's history, which no snapshot can hold). --saves-check: the same check riding
/// a --playthrough run (saves-check's scenes: the AI scenarios that bring the bosses' moves about).
/// --quit-after=FRAMES, --quit-after=LEVEL:FRAMES (a test tool, unattended): the game quits that many rendered frames after the
/// first level began (its world started, she stands in it), or after level LEVEL's Play started (e.g. the one a win loads; its world
/// made, not begun yet), while what the level start set going in the background may still run: a quit at a bad moment, as a player
/// closing the window may make.
/// --menu-input=FILE (milestone 6 Task 11; unattended, starts on the main menu): our own step file (MenuScript) drives
/// the menus and Play; the run prints its menu line and exits 0 (every step passed) or 10 (scripts/menu-check.sh).
/// Challenges (challenge spec §4, §5): --challenge=NAME plays game/challenges/NAME.level (a challenge, no slot, nothing
/// saved; at --difficulty, default Normal); --challenge-check=WAVES (unattended) runs the check driver (ChallengeCheck: she
/// stands invincible, every enemy must reach her and is then killed) for that many waves, prints its line and quits 0
/// (passed) or 11 (failed).
/// Pure C# (no Godot types) so the tests can compile it.
/// </summary>
public sealed record ViewerArgs(int? Level, bool ExitAfterLoad, bool PrintLevels, float[]? Camera = null, string? Screenshot = null,
    string? Character = null, string? Animation = null, int? Frame = null, float[]? Orbit = null, int SettleFrames = 30,
    bool ShowCollision = false, bool Play = false, string? Input = null, float[]? Spawn = null, float[]? Look = null,
    bool FlipLift = false, string? Duel = null, string? DuelAi = null, float? Aggression = null, bool Passive = false, string? Range = null,
    string? Weapon = null, string? PartnerWeapon = null, int Partners = 1, float[]? FreezeOrbit = null,
    bool WeaponFade = false, bool LayOutWeapons = false, bool NoScripts = false, bool ScriptTrace = false, int? FromSave = null,
    int? ScriptCheck = null, IReadOnlyList<(int Tick, string Line)>? Exec = null, bool Mute = false,
    bool NoIntro = false, bool KeepModals = false, bool Labels = false, string? Playthrough = null, bool NoOverlay = false,
    bool HudHelp = false, bool KeepConsolesOnly = false, bool ClassicFont = false, bool HudMirror = false, bool AiDebug = false,
    bool ShowNavGrid = false, string? Language = null, string? Menu = null, bool Dev = false, Difficulty? Difficulty = null,
    string? SaveRoot = null, int? Slot = null, bool UnlockAll = false, string? SettingsFile = null, string? MenuInput = null,
    string? Drive = null, int? RangeAiCombat = null, int? PartnerHealth = null, int ImpactStorm = 0, int? Fights = null, int? FightsStand = null, double? FrameStats = null, int? RestoreBench = null,
    int? Saves = null, int SavesSeed = 1, int SavesWindow = 900, int? SaveEvery = null, bool SavesCheck = false, int? QuitAfter = null, int? QuitAfterLevel = null, bool Walk = false, bool WalkTrace = false, bool WalkStartOnly = false, int? ResetEvery = null, int? CostumeSeed = null,
    string? Challenge = null, int? ChallengeCheck = null)
{
    /// <summary>--exec: BSL lines and the world tick before which each runs (never null after <see cref="Parse"/>).</summary>
    public IReadOnlyList<(int Tick, string Line)> Exec { get; init; } = Exec ?? Array.Empty<(int, string)>();

    /// <summary>Running unattended: never open dialogs, quit with an exit code instead.</summary>
    public bool Batch => ExitAfterLoad || PrintLevels || Screenshot is not null || ScriptedPlay || ScriptCheck is not null
                         || Playthrough is not null || MenuInput is not null || Drive is not null || Fights is not null || FrameStats is not null || RestoreBench is not null || QuitAfter is not null
                         || ChallengeCheck is not null;

    /// <summary>
    /// The menus show at start: <c>--menu</c> or <c>--menu-input</c> is given, or nothing else starts the run (no
    /// <c>--dev</c>, <c>--level</c>, <c>--challenge</c>, <c>--character</c>, <c>--print-levels</c> or batch flag).
    /// </summary>
    public bool ShowsMenu => Menu is not null || MenuInput is not null || (!Dev && Level is null && Challenge is null && Character is null && !PrintLevels && !Batch);

    /// <summary>--play with --input: an automated Play run.</summary>
    public bool ScriptedPlay => Play && Input is not null;

    /// <summary>--character=all: build every character class (with --exit-after-load, a smoke run).</summary>
    public bool AllCharacters => Character == "all";

    public static ViewerArgs Parse(string[] args)
    {
        int? level = null, frame = null;
        int settle = 30, partners = 1;
        bool exitAfterLoad = false, printLevels = false, collision = false, navGrid = false, play = false, flipLift = false, passive = false;
        bool weaponFade = false, layOutWeapons = false, noScripts = false, scriptTrace = false, mute = false;
        bool noIntro = false, keepModals = false, labels = false, noOverlay = false, hudHelp = false, consolesOnly = false, classicFont = false, hudMirror = false,
            aiDebug = false, dev = false, unlockAll = false;
        int? fromSave = null, scriptCheck = null, slot = null;
        float[]? camera = null, orbit = null, spawn = null, look = null, freezeOrbit = null;
        int? partnerHealth = null;
        int impactStorm = 0;
        double? frameStats = null;
        int? restoreBench = null;
        string? screenshot = null, character = null, animation = null, input = null, duel = null, duelAi = null;
        int? rangeAiCombat = null;
        string? range = null, weapon = null, partnerWeapon = null, playthrough = null, language = null, menu = null, saveRoot = null;
        Difficulty? difficulty = null;
        string? settingsFile = null, menuInput = null, drive = null;
        int? fights = null, fightsStand = null, saves = null, saveEvery = null, resetEvery = null, costumeSeed = null;
        int savesSeed = 1, savesWindow = 900;
        bool savesCheck = false, walk = false, walkTrace = false, walkStart = false;
        int? quitAfter = null, quitAfterLevel = null;
        float? aggression = null;
        string? challenge = null;
        int? challengeCheck = null;
        var exec = new List<(int Tick, string Line)>();
        foreach (var arg in args)
        {
            if (arg.StartsWith("--level=", StringComparison.Ordinal) && int.TryParse(arg["--level=".Length..], out int n))
                level = n;
            else if (arg == "--exit-after-load")
                exitAfterLoad = true;
            else if (arg == "--print-levels")
                printLevels = true;
            else if (arg.StartsWith("--camera=", StringComparison.Ordinal) && ParseFloats(arg["--camera=".Length..], 5) is { } pose)
                camera = pose;
            else if (arg.StartsWith("--screenshot=", StringComparison.Ordinal) && arg.Length > "--screenshot=".Length)
                screenshot = arg["--screenshot=".Length..];
            else if (arg.StartsWith("--character=", StringComparison.Ordinal) && arg.Length > "--character=".Length)
                character = arg["--character=".Length..];
            else if (arg.StartsWith("--anim=", StringComparison.Ordinal) && arg.Length > "--anim=".Length)
                animation = arg["--anim=".Length..];
            else if (arg.StartsWith("--frame=", StringComparison.Ordinal) && int.TryParse(arg["--frame=".Length..], out int f) && f >= 0)
                frame = f;
            else if (arg.StartsWith("--orbit=", StringComparison.Ordinal) && ParseFloats(arg["--orbit=".Length..], 3) is { } o)
                orbit = o;
            else if (arg.StartsWith("--settle=", StringComparison.Ordinal) && int.TryParse(arg["--settle=".Length..], out int s) && s > 0)
                settle = s;
            else if (arg == "--collision")
                collision = true;
            else if (arg == "--nav-grid")
                navGrid = true;
            else if (arg == "--play")
                play = true;
            else if (arg == "--flip-lift")
                flipLift = true;
            else if (arg == "--weapon-fade")
                weaponFade = true;
            else if (arg == "--armory")
                layOutWeapons = true;
            else if (arg.StartsWith("--input=", StringComparison.Ordinal) && arg.Length > "--input=".Length)
                input = arg["--input=".Length..];
            else if (arg.StartsWith("--spawn=", StringComparison.Ordinal) && ParseFloats(arg["--spawn=".Length..], 4) is { } at)
                spawn = at;
            else if (arg.StartsWith("--look=", StringComparison.Ordinal) && ParseFloats(arg["--look=".Length..], 2) is { } l)
                look = l;
            else if (arg == "--passive")
                passive = true;
            else if (arg.StartsWith("--duel=", StringComparison.Ordinal) && arg.Length > "--duel=".Length)
                duel = arg["--duel=".Length..];
            else if (arg.StartsWith("--duel-ai=", StringComparison.Ordinal) && arg.Length > "--duel-ai=".Length)
                duelAi = arg["--duel-ai=".Length..];
            else if (arg.StartsWith("--aggression=", StringComparison.Ordinal) && ParseFloats(arg["--aggression=".Length..], 1) is [var a] && a is >= 0 and <= 1)
                aggression = a;
            else if (arg.StartsWith("--range=", StringComparison.Ordinal) && arg.Length > "--range=".Length)
                range = arg["--range=".Length..];
            else if (arg.StartsWith("--range-ai=", StringComparison.Ordinal) && arg["--range-ai=".Length..].Split(':') is [var aiClass, var aiCombat]
                     && aiClass.Length > 0 && int.TryParse(aiCombat, CultureInfo.InvariantCulture, out int aiCombatId))
                (range, rangeAiCombat) = (aiClass, aiCombatId);
            else if (arg.StartsWith("--weapon=", StringComparison.Ordinal) && arg.Length > "--weapon=".Length)
                weapon = arg["--weapon=".Length..];
            else if (arg.StartsWith("--partner-weapon=", StringComparison.Ordinal) && arg.Length > "--partner-weapon=".Length)
                partnerWeapon = arg["--partner-weapon=".Length..];
            else if (arg.StartsWith("--partners=", StringComparison.Ordinal) && int.TryParse(arg["--partners=".Length..], out int count)
                     && count is >= 1 and <= 8)
                partners = count;
            else if (arg.StartsWith("--freeze-orbit=", StringComparison.Ordinal) && ParseFloats(arg["--freeze-orbit=".Length..], 3) is { } fo)
                freezeOrbit = fo;
            else if (arg == "--no-scripts")
                noScripts = true;
            else if (arg == "--script-trace")
                scriptTrace = true;
            else if (arg == "--mute")
                mute = true;
            else if (arg == "--no-intro")
                noIntro = true;
            else if (arg == "--keep-modals")
                keepModals = true;
            else if (arg == "--keep-modals=consoles")
                keepModals = consolesOnly = true;
            else if (arg == "--labels")
                labels = true;
            else if (arg == "--ai-debug")
                aiDebug = true;
            else if (arg == "--no-overlay")
                noOverlay = true;
            else if (arg == "--hud-help")
                hudHelp = true;
            else if (arg == "--classic-font")
                classicFont = true;
            else if (arg.StartsWith("--impact-storm=", StringComparison.Ordinal) && int.TryParse(arg["--impact-storm=".Length..], out int storm) && storm > 0)
                impactStorm = storm;
            else if (arg.StartsWith("--frame-stats=", StringComparison.Ordinal) && double.TryParse(arg["--frame-stats=".Length..], NumberStyles.Float, CultureInfo.InvariantCulture, out double statsSeconds) && statsSeconds > 0)
                frameStats = statsSeconds;
            else if (arg.StartsWith("--restore-bench=", StringComparison.Ordinal) && int.TryParse(arg["--restore-bench=".Length..], out int benchTicks) && benchTicks > 0)
                restoreBench = benchTicks;
            else if (arg == "--hud-mirror")
                hudMirror = true;
            else if (arg.StartsWith("--playthrough=", StringComparison.Ordinal) && arg.Length > "--playthrough=".Length)
                playthrough = arg["--playthrough=".Length..];
            else if (arg.StartsWith("--from-save=", StringComparison.Ordinal) && int.TryParse(arg["--from-save=".Length..], out int k) && k >= 0)
                fromSave = k;
            else if (arg.StartsWith("--script-check=", StringComparison.Ordinal) && int.TryParse(arg["--script-check=".Length..], out int seconds)
                     && seconds > 0)
                scriptCheck = seconds;
            else if (arg.StartsWith("--exec=", StringComparison.Ordinal) && arg["--exec=".Length..].Split(':', 2) is [var tick, var line]
                     && int.TryParse(tick, NumberStyles.None, CultureInfo.InvariantCulture, out int beforeTick) && line.Length > 0)
                exec.Add((beforeTick, line));
            else if (arg.StartsWith("--language=", StringComparison.Ordinal) && arg["--language=".Length..].ToLowerInvariant() is "en" or "ru")
                language = arg["--language=".Length..].ToLowerInvariant();
            else if (arg == "--dev")
                dev = true;
            else if (arg.StartsWith("--menu=", StringComparison.Ordinal) && arg.Length > "--menu=".Length)
                menu = arg["--menu=".Length..];
            else if (arg.StartsWith("--difficulty=", StringComparison.Ordinal))
                difficulty = arg["--difficulty=".Length..].ToLowerInvariant() switch
                {
                    "easy" => Formats.Templates.Difficulty.Easy,
                    "normal" => Formats.Templates.Difficulty.Normal,
                    "hard" => Formats.Templates.Difficulty.Hard,
                    _ => null,
                };
            else if (arg.StartsWith("--costume-seed=", StringComparison.Ordinal) && int.TryParse(arg["--costume-seed=".Length..], NumberStyles.AllowLeadingSign,
                         CultureInfo.InvariantCulture, out int gameSeed))
                costumeSeed = gameSeed;
            else if (arg.StartsWith("--save-root=", StringComparison.Ordinal) && arg.Length > "--save-root=".Length)
                saveRoot = arg["--save-root=".Length..];
            else if (arg.StartsWith("--slot=", StringComparison.Ordinal) && int.TryParse(arg["--slot=".Length..], NumberStyles.None,
                         CultureInfo.InvariantCulture, out int slotNumber) && slotNumber is >= 1 and <= 3)
                slot = slotNumber;
            else if (arg == "--unlock-all")
                unlockAll = true;
            else if (arg.StartsWith("--settings=", StringComparison.Ordinal) && arg.Length > "--settings=".Length)
                settingsFile = arg["--settings=".Length..];
            else if (arg.StartsWith("--menu-input=", StringComparison.Ordinal) && arg.Length > "--menu-input=".Length)
                menuInput = arg["--menu-input=".Length..];
            else if (arg.StartsWith("--fights=", StringComparison.Ordinal) && int.TryParse(arg["--fights=".Length..], out int fightsPoint) && fightsPoint >= 0)
                fights = fightsPoint;
            else if (arg.StartsWith("--saves=", StringComparison.Ordinal) && int.TryParse(arg["--saves=".Length..], NumberStyles.None, CultureInfo.InvariantCulture, out int savesPoint))
                saves = fights = savesPoint;   // a fight sweep from that save point, with the check
            else if (arg.StartsWith("--saves-seed=", StringComparison.Ordinal) && int.TryParse(arg["--saves-seed=".Length..], NumberStyles.None, CultureInfo.InvariantCulture, out int seed))
                savesSeed = seed;
            else if (arg.StartsWith("--saves-window=", StringComparison.Ordinal) && int.TryParse(arg["--saves-window=".Length..], NumberStyles.None, CultureInfo.InvariantCulture, out int window) && window > 0)
                savesWindow = window;
            else if (arg.StartsWith("--quit-after=", StringComparison.Ordinal) && arg["--quit-after=".Length..].Split(':') is var quitParts && quitParts.Length <= 2
                     && int.TryParse(quitParts[^1], NumberStyles.None, CultureInfo.InvariantCulture, out int quitFrames) && quitFrames > 0
                     && (quitParts.Length == 1 || int.TryParse(quitParts[0], NumberStyles.None, CultureInfo.InvariantCulture, out _)))
                (quitAfter, quitAfterLevel) = (quitFrames, quitParts.Length == 2 ? int.Parse(quitParts[0], CultureInfo.InvariantCulture) : null);
            else if (arg == "--saves-check")
                savesCheck = true;
            else if (arg.StartsWith("--save-every=", StringComparison.Ordinal) && int.TryParse(arg["--save-every=".Length..], NumberStyles.None, CultureInfo.InvariantCulture, out int everyTicks) && everyTicks > 0)
                saveEvery = everyTicks;
            else if (arg.StartsWith("--reset-every=", StringComparison.Ordinal) && int.TryParse(arg["--reset-every=".Length..], NumberStyles.None, CultureInfo.InvariantCulture, out int resetTicks) && resetTicks > 0)
                resetEvery = resetTicks;
            else if (arg.StartsWith("--fights-stand=", StringComparison.Ordinal) && int.TryParse(arg["--fights-stand=".Length..], out int fightsStop) && fightsStop >= 0)
                fightsStand = fightsStop;
            else if (arg is "--drive=first" or "--drive=last"
                     || arg.StartsWith("--drive=", StringComparison.Ordinal) && int.TryParse(arg["--drive=".Length..], NumberStyles.None, CultureInfo.InvariantCulture, out _))
                drive = arg["--drive=".Length..];
            else if (arg == "--walk")
                walk = true;
            else if (arg == "--walk-trace")
                walkTrace = true;
            else if (arg == "--walk-start")
                walkStart = true;
            else if (arg.StartsWith("--challenge=", StringComparison.Ordinal) && arg.Length > "--challenge=".Length)
                challenge = arg["--challenge=".Length..];
            else if (arg.StartsWith("--challenge-check=", StringComparison.Ordinal) && int.TryParse(arg["--challenge-check=".Length..], NumberStyles.None,
                         CultureInfo.InvariantCulture, out int challengeWaves) && challengeWaves > 0)
                challengeCheck = challengeWaves;
            else if (arg.StartsWith("--partner-health=", StringComparison.Ordinal) && int.TryParse(arg["--partner-health=".Length..], out int partnerPercent) && partnerPercent is > 0 and <= 100)
                partnerHealth = partnerPercent;
        }
        return new ViewerArgs(level, exitAfterLoad, printLevels, camera, screenshot, character, animation, frame, orbit, settle,
            collision, play || range is not null || scriptCheck is not null || playthrough is not null || drive is not null || fights is not null, input, spawn, look, flipLift,
            duel, duelAi, aggression, passive,
            range, weapon, partnerWeapon, partners, freezeOrbit, weaponFade, layOutWeapons, noScripts, scriptTrace, fromSave, scriptCheck,
            exec.Count == 0 ? null : exec, mute, noIntro, keepModals, labels, playthrough, noOverlay, hudHelp, consolesOnly, classicFont, hudMirror,
            aiDebug, navGrid, language, menu, dev, difficulty, saveRoot, slot, unlockAll, settingsFile, menuInput, drive, rangeAiCombat, partnerHealth, impactStorm, fights, fightsStand, frameStats, restoreBench,
            saves, savesSeed, savesWindow, saveEvery, savesCheck, quitAfter, quitAfterLevel, walk, walkTrace, walkStart, resetEvery, costumeSeed,
            challenge, challengeCheck);
    }

    private static float[]? ParseFloats(string text, int count)
    {
        var parts = text.Split(',');
        if (parts.Length != count) return null;
        var values = new float[count];
        for (int i = 0; i < count; i++)
            if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i])) return null;
        return values;
    }
}
