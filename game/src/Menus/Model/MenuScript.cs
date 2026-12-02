using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using OniNextgen.Formats.Templates;
using OniNextgen.Game.Saves;

namespace OniNextgen.Game.Menus;

/// <summary>One step of a scripted menu run (<see cref="MenuScript"/>), with its line in the file.</summary>
public abstract record MenuStep(int Line);

/// <summary><c>press up|down|left|right|accept|back|next_tab|previous_tab</c>: the menu command, as if its input arrived.</summary>
public sealed record PressStep(int Line, MenuCommand Command) : MenuStep(Line);

/// <summary><c>choose ITEM</c>: the item of the top screen is clicked (it must be there and enabled).</summary>
public sealed record ChooseStep(int Line, string ItemId) : MenuStep(Line);

/// <summary><c>expect screen NAME</c>: the top screen (a <see cref="MenuScreenIds"/> name; a settings tab by its name).</summary>
public sealed record ExpectScreenStep(int Line, MenuScreenId Screen, int Tab) : MenuStep(Line);

/// <summary><c>expect focus ITEM</c>: the top screen's focus.</summary>
public sealed record ExpectFocusStep(int Line, string ItemId) : MenuStep(Line);

/// <summary><c>expect absent ITEM</c>: the top screen has no such item (a list's length).</summary>
public sealed record ExpectAbsentStep(int Line, string ItemId) : MenuStep(Line);

/// <summary><c>expect continue LEVEL DIFFICULTY</c>: what the main menu's Continue starts (the slot's last level; spec §7: no save point).</summary>
public sealed record ExpectContinueStep(int Line, int Level, Difficulty Difficulty) : MenuStep(Line);

/// <summary><c>expect play LEVEL POINT DIFFICULTY</c>: a story game plays that level, entered at that save point, at that difficulty.</summary>
public sealed record ExpectPlayStep(int Line, int Level, int SavePoint, Difficulty Difficulty) : MenuStep(Line);

/// <summary><c>expect cutscene</c>: Play runs and the scripts hold her control (a cutscene, or input off).</summary>
public sealed record ExpectCutsceneStep(int Line) : MenuStep(Line);

/// <summary><c>expect slot N empty|ready|damaged</c>: the state of save slot N as the game holds it.</summary>
public sealed record ExpectSlotStep(int Line, int Slot, SlotState State) : MenuStep(Line);

/// <summary>
/// <c>expect fps MINIMUM</c>: the frame rate (Godot's, over the last second) is at least MINIMUM now; judged only with a
/// window (a headless run has no frame rate to judge and passes it). Not retried. Milestone 6 Task 12.
/// </summary>
public sealed record ExpectFpsStep(int Line, int Minimum) : MenuStep(Line);

/// <summary>
/// <c>play FILE until saved K</c>: the playthrough FILE (path relative to the step file) drives the story game until
/// <c>save_game</c> has run K times in the level it started in (the level's <c>SavesMade</c>; the slot no longer records a
/// save point, mid-level saves spec §7).
/// </summary>
public sealed record PlayStep(int Line, string PlaythroughFile, int UntilSaved) : MenuStep(Line);

/// <summary><c>pause</c>: the pause menu opens as the pad's Start would open it (also during a skippable span).</summary>
public sealed record PauseStep(int Line) : MenuStep(Line);

/// <summary><c>wait N</c>: N frames pass (one world tick each in a run at a fixed 60 ticks per frame).</summary>
public sealed record WaitStep(int Line, int Ticks) : MenuStep(Line);

/// <summary><c>wait autosave</c>: frames pass until no script save is waiting for a safe tick and the writes queued so far are on disk.</summary>
public sealed record WaitAutosaveStep(int Line) : MenuStep(Line);

/// <summary><c>expect autosaves N</c>: the story game's slot holds at least N rolling autosaves. "At least": the level's start save and a script's may be one save or two.</summary>
public sealed record ExpectAutosavesStep(int Line, int Minimum) : MenuStep(Line);

/// <summary><c>restart</c>: every slot is dropped from memory and read again from the save root, and the main menu shows, as a fresh start would.</summary>
public sealed record RestartStep(int Line) : MenuStep(Line);

/// <summary><c>key ACTION</c>: the input action (<c>objective</c>, <c>pause</c>…) pressed and released, as Play gets it from the player.</summary>
public sealed record KeyStep(int Line, string Action) : MenuStep(Line);

/// <summary><c>console LINE…</c>: one line of BSL run in the level, as the script console does.</summary>
public sealed record ConsoleStep(int Line, string Command) : MenuStep(Line);

/// <summary><c>expect objective open|closed</c>: the level's objective page (R-ObjectiveClose).</summary>
public sealed record ExpectObjectiveStep(int Line, bool Open) : MenuStep(Line);

/// <summary><c>expect playing</c>: a level runs, no menu or Play screen is up and it is not paused.</summary>
public sealed record ExpectPlayingStep(int Line) : MenuStep(Line);

/// <summary><c>alt_enter</c>: Alt+Enter pressed and released as key events from the keyboard (the fixed full-screen switch).</summary>
public sealed record AltEnterStep(int Line) : MenuStep(Line);

/// <summary>
/// <c>expect mode windowed|borderless|fullscreen</c>: the window mode the settings hold, the one in their file, and the
/// one an open Settings screen shows.
/// </summary>
public sealed record ExpectModeStep(int Line, WindowModeSetting Mode) : MenuStep(Line);

/// <summary><c>expect paused</c>: the world is frozen (a menu, the picker, the free camera).</summary>
public sealed record ExpectPausedStep(int Line) : MenuStep(Line);

/// <summary><c>expect nomenu</c>: no menu screen is up.</summary>
public sealed record ExpectNoMenuStep(int Line) : MenuStep(Line);

/// <summary><c>expect modal</c>: a Play screen owns the input (text console, splash, death screen, script console).</summary>
public sealed record ExpectModalStep(int Line) : MenuStep(Line);

/// <summary><c>expect alive</c>: a level is played, she is alive in it and it is neither lost nor won (a death has been brought back).</summary>
public sealed record ExpectAliveStep(int Line) : MenuStep(Line);

/// <summary><c>expect restored K</c>: the last restore was of the K-th newest rolling autosave on disk (1: the newest); <c>expect restored level</c> (rank 0): of the level's first autosave.</summary>
public sealed record ExpectRestoredStep(int Line, int Rank) : MenuStep(Line);

/// <summary><c>expect suspend N yes|no</c>: slot N's folder holds a suspend save (spec §5.3), or none.</summary>
public sealed record ExpectSuspendStep(int Line, int Slot, bool Present) : MenuStep(Line);

/// <summary>
/// <c>damage autosave K HOW</c>, <c>damage level L HOW</c>, <c>damage suspend HOW</c> (Task 12): the K-th newest rolling autosave of the story
/// game's slot (1: the newest), its level L's first autosave, or its suspend save is spoiled on disk (<see cref="SnapshotDamage"/>:
/// <c>garbage</c>, <c>section</c>, <c>older</c>, <c>otherlevel</c>, <c>carry</c>), after the writes queued so far.
/// </summary>
public sealed record DamageStep(int Line, SnapshotKind Kind, int Number, SnapshotDamage How) : MenuStep(Line);

/// <summary><c>damage slot N</c>: slot N's own file does not read any more (the slot shows as damaged once read again).</summary>
public sealed record DamageSlotStep(int Line, int Slot) : MenuStep(Line);

/// <summary><c>expect enabled ITEM</c>, <c>expect disabled ITEM</c>: the top screen's item can, or cannot, be chosen.</summary>
public sealed record ExpectEnabledStep(int Line, string ItemId, bool Enabled) : MenuStep(Line);

/// <summary><c>expect flag NAME N</c>: the story game's slot holds story flag NAME at N (0: not set).</summary>
public sealed record ExpectFlagStep(int Line, string Name, int Value) : MenuStep(Line);

/// <summary><c>expect health N</c>, <c>expect hypos N</c>: what she has in the level played.</summary>
public sealed record ExpectHealthStep(int Line, int Health, bool Hypos) : MenuStep(Line);

/// <summary>
/// <c>expect autosave K good|damaged|older</c>, <c>expect level L good|damaged|older</c>: the story game's K-th newest rolling autosave (or level
/// L's first) is on disk and reads so (<see cref="SnapshotFiles.Examine"/>): a damaged file is kept, as it was.
/// </summary>
public sealed record ExpectFileStep(int Line, SnapshotKind Kind, int Number, SnapshotCondition Condition) : MenuStep(Line);

/// <summary><c>expect loads N</c>: levels were loaded N times in this run (a restore within the level loads nothing: no loading screen).</summary>
public sealed record ExpectLoadsStep(int Line, int Loads) : MenuStep(Line);

/// <summary><c>expect saves N M</c>: slot N's folder holds M snapshot files (autosaves, level starts, the suspend save).</summary>
public sealed record ExpectSavesStep(int Line, int Slot, int Files) : MenuStep(Line);

/// <summary>
/// The scripted menu run's step file (milestone 6, spec §4; the ruling "Scripted menu run"; <c>--menu-input=FILE</c>,
/// <c>scripts/menu-check.sh</c>): our own words, one step per line, <c>#</c> starts a comment. The steps drive the menus
/// by their item ids (the ids of <c>MainMenu</c>, <c>SlotScreen</c>, <c>NewGameScreen</c>, <c>ChapterSelectScreen</c>,
/// <c>PauseMenu</c>, <c>Confirm</c>…), play a level with a playthrough until its scripts have saved, and check the screens, the
/// focus, Continue, Play and the slots. Pure C# (no Godot types).
/// </summary>
public sealed class MenuScript
{
    private static readonly Regex ItemIdPattern = new("^[a-z0-9_.]+$", RegexOptions.CultureInvariant);

    private static readonly Dictionary<string, MenuCommand> Commands = new(StringComparer.Ordinal)
    {
        ["up"] = MenuCommand.Up, ["down"] = MenuCommand.Down, ["left"] = MenuCommand.Left, ["right"] = MenuCommand.Right,
        ["accept"] = MenuCommand.Accept, ["back"] = MenuCommand.Back, ["next_tab"] = MenuCommand.NextTab,
        ["previous_tab"] = MenuCommand.PreviousTab,
    };

    private readonly Dictionary<int, string> _text;

    private MenuScript(List<MenuStep> steps, Dictionary<int, string> text)
    {
        Steps = steps;
        _text = text;
    }

    public IReadOnlyList<MenuStep> Steps { get; }

    /// <summary>The step's line as written (without its comment): <c>line 7: choose slot0</c>.</summary>
    public string Describe(MenuStep step) => $"line {step.Line}: {_text.GetValueOrDefault(step.Line, step.GetType().Name)}";

    /// <summary>Parses a step file; a <see cref="FormatException"/> names the line and what is wrong with it.</summary>
    public static MenuScript Parse(string text)
    {
        var steps = new List<MenuStep>();
        var lines = new Dictionary<int, string>();
        string[] rows = text.Split('\n');
        for (int i = 0; i < rows.Length; i++)
        {
            int n = i + 1;
            string line = rows[i];
            int hash = line.IndexOf('#');
            if (hash >= 0) line = line[..hash];
            line = line.Trim();
            if (line.Length == 0) continue;
            string[] words = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            try
            {
                steps.Add(Step(n, words));
                lines[n] = string.Join(' ', words);
            }
            catch (FormatException ex)
            {
                throw new FormatException($"menu script line {n}: {ex.Message}");
            }
        }
        return new MenuScript(steps, lines);
    }

    private static MenuStep Step(int n, string[] words)
    {
        switch (words[0])
        {
            case "press":
                Count(words, 2, "press COMMAND");
                return Commands.TryGetValue(words[1], out var command)
                    ? new PressStep(n, command)
                    : throw new FormatException($"unknown command '{words[1]}' (known: {string.Join(", ", Commands.Keys)})");
            case "choose":
                Count(words, 2, "choose ITEM");
                return new ChooseStep(n, ItemId(words[1]));
            case "expect":
                return Expect(n, words);
            case "play":
                if (words.Length != 5 || words[2] != "until" || words[3] != "saved") throw new FormatException("expected 'play FILE until saved K'");
                return new PlayStep(n, words[1], Positive(words[4]));
            case "pause":
                Count(words, 1, "pause");
                return new PauseStep(n);
            case "wait":
                if (words is [_, "autosave"]) return new WaitAutosaveStep(n);
                Count(words, 2, "wait FRAMES");
                return new WaitStep(n, Positive(words[1]));
            case "restart":
                Count(words, 1, "restart");
                return new RestartStep(n);
            case "console":
                if (words.Length < 2) throw new FormatException("expected 'console LINE'");
                return new ConsoleStep(n, string.Join(' ', words[1..]));
            case "alt_enter":
                Count(words, 1, "alt_enter");
                return new AltEnterStep(n);
            case "key":
                Count(words, 2, "key ACTION");
                return new KeyStep(n, ItemId(words[1]));
            case "damage":
                return Damage(n, words);
            default:
                throw new FormatException($"unknown step '{string.Join(' ', words)}'");
        }
    }

    private static MenuStep Expect(int n, string[] words)
    {
        string what = words.Length > 1 ? words[1] : "";
        switch (what)
        {
            case "screen":
                Count(words, 3, "expect screen NAME");
                return MenuScreenIds.TryParse(words[2], out var screen, out int tab)
                    ? new ExpectScreenStep(n, screen, tab)
                    : throw new FormatException($"unknown screen '{words[2]}'");
            case "focus":
                Count(words, 3, "expect focus ITEM");
                return new ExpectFocusStep(n, ItemId(words[2]));
            case "absent":
                Count(words, 3, "expect absent ITEM");
                return new ExpectAbsentStep(n, ItemId(words[2]));
            case "continue":
                Count(words, 4, "expect continue LEVEL DIFFICULTY");
                return new ExpectContinueStep(n, Level(words[2]), DifficultyOf(words[3]));
            case "play":
                Count(words, 5, "expect play LEVEL POINT DIFFICULTY");
                return new ExpectPlayStep(n, Level(words[2]), SavePoint(words[3]), DifficultyOf(words[4]));
            case "objective":
                Count(words, 3, "expect objective open|closed");
                return words[2] is "open" or "closed"
                    ? new ExpectObjectiveStep(n, words[2] == "open")
                    : throw new FormatException($"expected 'open' or 'closed', not '{words[2]}'");
            case "mode":
                Count(words, 3, "expect mode windowed|borderless|fullscreen");
                return words[2] is "windowed" or "borderless" or "fullscreen"
                    ? new ExpectModeStep(n, VideoOptions.ParseMode(words[2]))
                    : throw new FormatException($"unknown window mode '{words[2]}' (windowed, borderless, fullscreen)");
            case "playing":
                Count(words, 2, "expect playing");
                return new ExpectPlayingStep(n);
            case "cutscene":
                Count(words, 2, "expect cutscene");
                return new ExpectCutsceneStep(n);
            case "paused":
                Count(words, 2, "expect paused");
                return new ExpectPausedStep(n);
            case "nomenu":
                Count(words, 2, "expect nomenu");
                return new ExpectNoMenuStep(n);
            case "modal":
                Count(words, 2, "expect modal");
                return new ExpectModalStep(n);
            case "alive":
                Count(words, 2, "expect alive");
                return new ExpectAliveStep(n);
            case "restored":
                Count(words, 3, "expect restored K|level");
                return new ExpectRestoredStep(n, words[2] == "level" ? 0 : Positive(words[2]));
            case "suspend":
            {
                Count(words, 4, "expect suspend N yes|no");
                int number = Int(words[2]);
                if (number is < 1 or > SaveSlots.Count) throw new FormatException($"bad slot '{words[2]}' (1–{SaveSlots.Count})");
                return new ExpectSuspendStep(n, number, words[3] switch
                {
                    "yes" => true,
                    "no" => false,
                    _ => throw new FormatException($"expect suspend: '{words[3]}' is not yes or no"),
                });
            }
            case "slot":
                Count(words, 4, "expect slot N empty|ready|damaged");
                int slot = Int(words[2]);
                if (slot is < 1 or > SaveSlots.Count) throw new FormatException($"bad slot '{words[2]}' (1–{SaveSlots.Count})");
                return new ExpectSlotStep(n, slot, words[3] switch
                {
                    "empty" => SlotState.Empty,
                    "ready" => SlotState.Ready,
                    "damaged" => SlotState.Damaged,
                    _ => throw new FormatException($"unknown slot state '{words[3]}' (empty, ready, damaged)"),
                });
            case "fps":
                Count(words, 3, "expect fps MINIMUM");
                return new ExpectFpsStep(n, Positive(words[2]));
            case "autosaves":
                Count(words, 3, "expect autosaves N");
                return new ExpectAutosavesStep(n, Positive(words[2]));
            case "enabled" or "disabled":
                Count(words, 3, $"expect {what} ITEM");
                return new ExpectEnabledStep(n, ItemId(words[2]), what == "enabled");
            case "flag":
                Count(words, 4, "expect flag NAME N");
                return new ExpectFlagStep(n, words[2], Int(words[3]));
            case "health" or "hypos":
                Count(words, 3, $"expect {what} N");
                return new ExpectHealthStep(n, Int(words[2]) is >= 0 and var amount ? amount : throw new FormatException($"bad number '{words[2]}'"), what == "hypos");
            case "autosave" or "level" when words.Length == 4:
                return new ExpectFileStep(n, what == "autosave" ? SnapshotKind.Rolling : SnapshotKind.LevelStart, Positive(words[2]), words[3] switch
                {
                    "good" => SnapshotCondition.Good,
                    "damaged" => SnapshotCondition.Damaged,
                    "older" => SnapshotCondition.OlderVersion,
                    _ => throw new FormatException($"expected good, damaged or older, not '{words[3]}'"),
                });
            case "loads":
                Count(words, 3, "expect loads N");
                return new ExpectLoadsStep(n, Int(words[2]) is >= 0 and var loads ? loads : throw new FormatException($"bad number '{words[2]}'"));
            case "saves":
            {
                Count(words, 4, "expect saves N M");
                int number = Int(words[2]);
                if (number is < 1 or > SaveSlots.Count) throw new FormatException($"bad slot '{words[2]}' (1–{SaveSlots.Count})");
                return new ExpectSavesStep(n, number, Int(words[3]) is >= 0 and var files ? files : throw new FormatException($"bad number '{words[3]}'"));
            }
            default:
                throw new FormatException($"unknown expectation '{what}' (screen, focus, absent, continue, play, cutscene, paused, nomenu, modal, slot, fps, autosaves, alive, suspend, restored, enabled, disabled, health, hypos, autosave, level, loads, saves)");
        }
    }

    /// <summary><c>damage autosave K HOW</c>, <c>damage level L HOW</c>, <c>damage suspend HOW</c>, <c>damage slot N</c>.</summary>
    private static MenuStep Damage(int n, string[] words)
    {
        if (words is ["damage", "slot", var slotWord])
        {
            int slot = Int(slotWord);
            return slot is >= 1 and <= SaveSlots.Count ? new DamageSlotStep(n, slot) : throw new FormatException($"bad slot '{slotWord}' (1–{SaveSlots.Count})");
        }
        static SnapshotDamage How(string word) => word switch
        {
            "garbage" => SnapshotDamage.Garbage,
            "section" => SnapshotDamage.Section,
            "older" => SnapshotDamage.Older,
            "otherlevel" => SnapshotDamage.OtherLevel,
            "carry" => SnapshotDamage.Carry,
            _ => throw new FormatException($"unknown damage '{word}' (garbage, section, older, otherlevel, carry)"),
        };
        return words switch
        {
            ["damage", "autosave", var k, var how] => new DamageStep(n, SnapshotKind.Rolling, Positive(k), How(how)),
            ["damage", "level", var l, var how] => new DamageStep(n, SnapshotKind.LevelStart, Level(l), How(how)),
            ["damage", "suspend", var how] => new DamageStep(n, SnapshotKind.Suspend, 1, How(how)),
            _ => throw new FormatException("expected 'damage autosave K HOW', 'damage level L HOW', 'damage suspend HOW' or 'damage slot N'"),
        };
    }

    /// <summary>Exactly <paramref name="count"/> words, as <paramref name="form"/> says.</summary>
    private static void Count(string[] words, int count, string form)
    {
        if (words.Length > count) throw new FormatException($"unexpected '{string.Join(' ', words.Skip(count))}' (expected '{form}')");
        if (words.Length < count) throw new FormatException($"expected '{form}'");
    }

    private static string ItemId(string word) =>
        ItemIdPattern.IsMatch(word) ? word : throw new FormatException($"bad item id '{word}' (lower-case letters, digits, '_' and '.')");

    private static int Int(string word) =>
        int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : -1;

    private static int Positive(string word) => Int(word) is > 0 and var value ? value : throw new FormatException($"bad number '{word}'");

    private static int Level(string word) => Int(word) is > 0 and var value ? value : throw new FormatException($"bad level '{word}'");

    private static int SavePoint(string word) => Int(word) is >= 0 and <= 9 and var value ? value : throw new FormatException($"bad save point '{word}' (0–9)");

    private static Difficulty DifficultyOf(string word) => word.ToLowerInvariant() switch
    {
        "easy" => Difficulty.Easy,
        "normal" => Difficulty.Normal,
        "hard" => Difficulty.Hard,
        _ => throw new FormatException($"unknown difficulty '{word}' (easy, normal, hard)"),
    };
}
