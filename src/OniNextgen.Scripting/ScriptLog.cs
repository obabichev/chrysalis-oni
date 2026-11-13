namespace OniNextgen.Scripting;

/// <summary>Where the interpreter reports (R-BslErrors, R-BslLoneName, R-MissingIds, R-BslDebug).</summary>
public interface IScriptLog
{
    void Report(BslDiagnostic d);

    /// <summary>A trace line (task start and end, every command call); only called while <see cref="Tracing"/>.</summary>
    void Trace(string line);

    bool Tracing { get; }

    /// <summary>A stub command was called (warn once per name).</summary>
    void Stub(string name, SourcePos pos);

    /// <summary>A call to a name that is neither a script function nor a command (warn once per name).</summary>
    void Unknown(string name, SourcePos pos);

    /// <summary>A lone name on a line by itself that is not a function: a silent no-op (debug once per name).</summary>
    void Lone(string name, SourcePos pos);

    /// <summary>A script refers to an object the level lacks (warn once per kind and name).</summary>
    void Missing(string kind, string name, SourcePos pos);
}

/// <summary>
/// The usual <see cref="IScriptLog"/>: keeps every diagnostic, counts errors, stubs, unknown commands, lone names and
/// missing objects separately (the script check's pass rules read them), and echoes lines to <see cref="Output"/>.
/// </summary>
public sealed class ScriptLog : IScriptLog
{
    private readonly List<BslDiagnostic> _diagnostics = new();
    private readonly Dictionary<string, int> _unknown = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _stubs = new(StringComparer.Ordinal);
    private readonly HashSet<string> _lone = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _missing = new(StringComparer.Ordinal);

    public IReadOnlyList<BslDiagnostic> Diagnostics => _diagnostics;
    public int Errors { get; private set; }
    public IReadOnlyDictionary<string, int> UnknownCommands => _unknown;
    public IReadOnlyDictionary<string, int> StubsUsed => _stubs;
    public IReadOnlyCollection<string> LoneNames => _lone;

    /// <summary>Calls per missing object, keyed <c>"kind name"</c> (e.g. <c>"door 16"</c>).</summary>
    public IReadOnlyDictionary<string, int> MissingObjects => _missing;

    public bool Tracing { get; set; }

    /// <summary>Receives every diagnostic and trace line as text.</summary>
    public Action<string>? Output { get; set; }

    public void Report(BslDiagnostic d)
    {
        _diagnostics.Add(d);
        if (d.Severity == BslSeverity.Error) Errors++;
        Output?.Invoke(d.ToString());
    }

    public void Trace(string line)
    {
        if (Tracing) Output?.Invoke("trace " + line);
    }

    /// <summary>A line for the game's log whether or not tracing is on (e.g. what a cutscene did to the player).</summary>
    public void Note(string line) => Output?.Invoke(line);

    public void Stub(string name, SourcePos pos)
    {
        if (Count(_stubs, name) == 1) Report(new BslDiagnostic(BslSeverity.Warning, pos, $"stub command '{name}' does nothing"));
    }

    public void Unknown(string name, SourcePos pos)
    {
        if (Count(_unknown, name) == 1) Report(new BslDiagnostic(BslSeverity.Warning, pos, $"unknown command '{name}'"));
    }

    public void Lone(string name, SourcePos pos)
    {
        if (_lone.Add(name)) Report(new BslDiagnostic(BslSeverity.Debug, pos, $"lone name '{name}' does nothing"));
    }

    public void Missing(string kind, string name, SourcePos pos)
    {
        if (Count(_missing, $"{kind} {name}") == 1) Report(new BslDiagnostic(BslSeverity.Warning, pos, $"no {kind} '{name}' in this level"));
    }

    private static int Count(Dictionary<string, int> counts, string key) => counts[key] = counts.GetValueOrDefault(key) + 1;
}
