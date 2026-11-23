using OniNextgen.Formats.Container;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// The script check (spec §1 Done-when 2, §4): a level runs its scripts for <c>ticks</c> ticks, then the log is judged.
/// Interpreter errors fail every level, except the data's own bugs the original reported too (<see cref="KnownDataErrors"/>,
/// counted as <c>known</c>); unknown commands fail levels 1 and 2; with <c>strict</c>, a stub outside
/// <c>allowedStubs</c> fails levels 1 and 2 (the frozen allow-list of Task 31); a mod level (an AE installer mod's roof
/// or neuro) is only reported. Missing objects and lone names are counted, never failed (R-MissingIds, R-BslLoneName).
/// </summary>
public sealed class ScriptCheck(LevelWorld world, int ticks, IReadOnlySet<string>? allowedStubs, bool strict, bool modLevel)
{
    /// <summary>
    /// Errors the data itself causes (bsl.md §9, §10): vanilla neuro assigns the undeclared <c>end_counter</c> and
    /// <c>final_count</c>, compound and lab assign the command <c>ai2_allpassive</c>. The original printed them too.
    /// </summary>
    public static readonly IReadOnlyList<string> KnownDataErrors = new[]
    {
        "'end_counter' is not a variable", "'final_count' is not a variable", "'ai2_allpassive' is not a variable",
    };

    /// <summary>
    /// The stub commands levels 1 and 2 may call (the frozen allow-list; measured by the level 1 playthrough, which
    /// reaches every part of level 1 and level 2's opening): any other stub fails them.
    /// </summary>
    public static readonly IReadOnlySet<string> AllowedStubs = new HashSet<string>(StringComparer.Ordinal)
    {
        "cm_jello",   // level 1's Chung cutscene (the camera wobble is not reproduced)
    };

    /// <summary>
    /// A level that runs an AE installer mod's scripts (spec §7.7; bsl.md §1): reported, never failed. AE levels 12
    /// (roof) and 14 (neuro) are the ones the optional mods "Mukade Spasm" and "Truth of the Uncle" replace; when the
    /// story's scripts were rebuilt from the installer's packages (<paramref name="storyRestored"/>,
    /// <see cref="LevelData.ScriptsReplacedMod"/> set) the level runs the story and is judged as any other.
    /// </summary>
    public static bool IsModLevel(DataEdition edition, int level, bool storyRestored = false) =>
        !storyRestored && edition == DataEdition.AnniversaryEdition && level is 12 or 14;

    /// <summary>Call after every step; the check is done once the world has run its ticks.</summary>
    public void Record() => Done = world.Tick >= ticks;

    public bool Done { get; private set; }

    public bool Passed => Done && Failures.Count == 0;

    public IReadOnlyList<string> Failures
    {
        get
        {
            var failures = new List<string>();
            if (modLevel) return failures;
            var log = world.Log;
            bool firstLevels = world.Data.Number is 1 or 2;
            if (Errors > 0) failures.Add($"{Errors} interpreter error(s)");
            if (firstLevels && log.UnknownCommands.Count > 0)
                failures.Add("unknown commands: " + string.Join(", ", log.UnknownCommands.Keys.Order(StringComparer.Ordinal)));
            if (firstLevels && strict && log.StubsUsed.Keys.Where(s => allowedStubs?.Contains(s) != true).Order(StringComparer.Ordinal).ToList()
                    is { Count: > 0 } stubs)
                failures.Add("stubs outside the allow-list: " + string.Join(", ", stubs));
            return failures;
        }
    }

    /// <summary>The interpreter errors that are not known data bugs.</summary>
    public int Errors => world.Log.Errors - Known;

    /// <summary>The errors of <see cref="KnownDataErrors"/>.</summary>
    public int Known => world.Log.Diagnostics.Count(d => d.Severity == BslSeverity.Error && KnownDataErrors.Any(d.Message.Contains));

    /// <summary>
    /// <c>script level N SET: ticks=T tasks=K errors=E known=D unknown=U stubs=a,b missing=M lone=L hash=H</c>.
    /// </summary>
    public string Line
    {
        get
        {
            var log = world.Log;
            string set = world.Data.Edition == DataEdition.AnniversaryEdition ? "ae" : "vanilla";
            string stubs = log.StubsUsed.Count == 0 ? "-" : string.Join(",", log.StubsUsed.Keys.Order(StringComparer.Ordinal));
            return $"script level {world.Data.Number} {set}: ticks={world.Tick} tasks={world.Scripts.Tasks.Count} errors={Errors} known={Known} " +
                   $"unknown={log.UnknownCommands.Count} stubs={stubs} missing={log.MissingObjects.Count} lone={log.LoneNames.Count} " +
                   $"hash={world.StateHash():x16}";
        }
    }
}
