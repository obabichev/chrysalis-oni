using System.Globalization;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// A static map of a level's scripts (the level completion harness, demo roadmap D2): for every function, the
/// functions it calls (a call, <c>fork</c>, <c>schedule</c>, or a lone name that is a function) and those it only
/// names (a string argument that is a function's name, e.g. a trigger volume's new entry function or a timer's), and the
/// commands it calls. From it: which functions lead to a command (<see cref="Reaching"/>: <c>win</c> for the level's
/// end chain, <c>lose</c> for the volumes the harness avoids; <see cref="KillsCaller"/> for the functions that kill the
/// character they are called for, such as a pit's volume), and where each <c>save_game K</c> is (<see cref="SaveCalls"/>).
/// Nothing runs; the map reads only the syntax trees.
/// </summary>
public sealed class ScriptGraph
{
    private readonly Dictionary<string, FunctionDef> _functions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SortedSet<string>> _calls = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SortedSet<string>> _names = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SortedSet<string>> _commands = new(StringComparer.Ordinal);
    private readonly List<(int Point, string Function, SourcePos Pos)> _saves = new();
    private readonly Dictionary<(string Command, string First), SortedSet<string>> _uses = new();

    /// <summary>
    /// The pseudo-command a function "calls" when it sets the health of its own first parameter (<c>chr_set_health(who,
    /// 0)</c>: it kills whoever set it off, a pit's volume) or of the player (<c>chr_set_health 0 0</c>: a deadly fall) to 0.
    /// </summary>
    public const string KillsCaller = "<kills its caller or the player>";

    private ScriptGraph(IEnumerable<FunctionDef> functions)
    {
        foreach (var f in functions) _functions[f.Name] = f;
        foreach (var f in _functions.Values)
        {
            _calls[f.Name] = new SortedSet<string>(StringComparer.Ordinal);
            _names[f.Name] = new SortedSet<string>(StringComparer.Ordinal);
            _commands[f.Name] = new SortedSet<string>(StringComparer.Ordinal);
            Walk(f, f.Body);
        }
    }

    /// <summary>The map of loaded scripts (all files' functions; a later file's function of the same name wins, as when loading).</summary>
    public static ScriptGraph Of(IEnumerable<ScriptFile> files) => new(files.SelectMany(f => f.Functions));

    /// <summary>The map of the functions an engine has loaded.</summary>
    public static ScriptGraph Of(ScriptEngine engine) =>
        new(engine.FunctionNames.Order(StringComparer.Ordinal).Select(engine.Function).OfType<FunctionDef>());

    public IReadOnlyCollection<string> Functions => _functions.Keys;

    public bool HasFunction(string name) => _functions.ContainsKey(name);

    /// <summary>Where the function is defined (null when there is none).</summary>
    public SourcePos? PosOf(string function) => _functions.TryGetValue(function, out var f) ? f.Pos : null;

    /// <summary>The functions <paramref name="function"/> calls directly.</summary>
    public IReadOnlySet<string> CallsOf(string function) => _calls.GetValueOrDefault(function) ?? new SortedSet<string>();

    /// <summary>The functions <paramref name="function"/> names in a string argument (it hands them on, it does not call them).</summary>
    public IReadOnlySet<string> NamesOf(string function) => _names.GetValueOrDefault(function) ?? new SortedSet<string>();

    /// <summary>The commands <paramref name="function"/> calls directly.</summary>
    public IReadOnlySet<string> CommandsOf(string function) => _commands.GetValueOrDefault(function) ?? new SortedSet<string>();

    /// <summary>Every <c>save_game K</c> with a constant K: the save point, the function it is in and where.</summary>
    public IReadOnlyList<(int Point, string Function, SourcePos Pos)> SaveCalls => _saves;

    /// <summary>The highest save point a <c>save_game</c> stores (0 when the scripts save none).</summary>
    public int LastSavePoint => _saves.Count == 0 ? 0 : _saves.Max(s => s.Point);

    /// <summary>
    /// The functions that lead to <paramref name="command"/>: they call it, or call (with <paramref name="named"/> also
    /// name) a function that leads to it. With names the set is the level's chain toward the command, through the
    /// functions scripts hand to volumes, timers and characters; without, only what runs when the function runs.
    /// </summary>
    public IReadOnlySet<string> Reaching(string command, bool named)
    {
        var result = new SortedSet<string>(_functions.Keys.Where(f => _commands[f].Contains(command)), StringComparer.Ordinal);
        bool grew = true;
        while (grew)
        {
            grew = false;
            foreach (string f in _functions.Keys)
            {
                if (result.Contains(f)) continue;
                if (_calls[f].Overlaps(result) || named && _names[f].Overlaps(result))
                {
                    result.Add(f);
                    grew = true;
                }
            }
        }
        return result;
    }

    /// <summary>
    /// The functions that call <paramref name="command"/> with <paramref name="first"/> as its first argument (a name or a
    /// number), e.g. who spawns a character (<c>ai2_spawn</c>) or enables a volume (<c>trigvolume_enable</c>, only with 1).
    /// </summary>
    public IReadOnlySet<string> Using(string command, string first) =>
        _uses.GetValueOrDefault((command, first)) ?? new SortedSet<string>();

    /// <summary>The functions that call <paramref name="function"/> (directly or through others), it included.</summary>
    public IReadOnlySet<string> Callers(string function)
    {
        var result = new SortedSet<string>(StringComparer.Ordinal) { function };
        bool grew = true;
        while (grew)
        {
            grew = false;
            foreach (string f in _functions.Keys)
                if (!result.Contains(f) && _calls[f].Overlaps(result)) grew = result.Add(f);
        }
        return result;
    }

    /// <summary>
    /// The commands that run when <paramref name="function"/> runs (it and every function it calls, transitively),
    /// e.g. the stubs a stalled chain would need.
    /// </summary>
    public IReadOnlySet<string> CommandsReached(string function)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var commands = new SortedSet<string>(StringComparer.Ordinal);
        var stack = new Stack<string>();
        stack.Push(function);
        while (stack.Count > 0)
        {
            string f = stack.Pop();
            if (!seen.Add(f) || !_functions.ContainsKey(f)) continue;
            commands.UnionWith(_commands[f]);
            foreach (string g in _calls[f]) stack.Push(g);
        }
        return commands;
    }

    private void Walk(FunctionDef owner, Stmt stmt)
    {
        switch (stmt)
        {
            case BlockStmt b:
                foreach (var s in b.Body) Walk(owner, s);
                break;
            case VarDecl { Init: { } init }:
                Walk(owner, init);
                break;
            case ExprStmt e:
                Walk(owner, e.Expr);
                break;
            case SleepStmt s:
                Walk(owner, s.Ticks);
                break;
            case ForkStmt f:
                Walk(owner, f.Call);
                break;
            case ReturnStmt { Value: { } value }:
                Walk(owner, value);
                break;
            case IfStmt i:
                Walk(owner, i.Condition);
                Walk(owner, i.Then);
                if (i.Else is { } other) Walk(owner, other);
                break;
            case ScheduleStmt s:
                Walk(owner, s.Call);
                break;
            case IterateStmt it:
                if (_functions.ContainsKey(it.Using)) _calls[owner.Name].Add(it.Using);
                Walk(owner, it.Body);
                break;
        }
    }

    private void Walk(FunctionDef function, Expr expr)
    {
        string owner = function.Name;
        switch (expr)
        {
            case Call c:
                if (_functions.ContainsKey(c.Name)) _calls[owner].Add(c.Name);
                else _commands[owner].Add(c.Name);
                if (c.Name == "save_game" && c.Args.Count > 0 && Constant(c.Args[0]) is { } point) _saves.Add((point, owner, c.Pos));
                if (c.Name == "chr_set_health" && c.Args.Count == 2 && Constant(c.Args[1]) == 0
                    && (Constant(c.Args[0]) == 0 || function.Parameters.Count > 0 && NameIn(c.Args[0]) == function.Parameters[0].Name))
                    _commands[owner].Add(KillsCaller);
                if (c.Args.Count > 0 && (NameIn(c.Args[0]) ?? Constant(c.Args[0])?.ToString(CultureInfo.InvariantCulture)) is { } first
                    && (c.Name != "trigvolume_enable" || c.Args.Count > 1 && Constant(c.Args[1]) == 1))
                {
                    var key = (c.Name, first);
                    if (!_uses.TryGetValue(key, out var users)) _uses[key] = users = new SortedSet<string>(StringComparer.Ordinal);
                    users.Add(owner);
                }
                foreach (var a in c.Args) Walk(function, a);
                break;
            case NameRef n when _functions.ContainsKey(n.Name):
                _calls[owner].Add(n.Name);   // a lone name that is a function (R-BslLoneName)
                break;
            case Literal { Value.Type: BslType.String } l when l.Value.Text is { } text && _functions.ContainsKey(text):
                _names[owner].Add(text);
                break;
            case Unary u:
                Walk(function, u.Operand);
                break;
            case Binary b:
                Walk(function, b.Left);
                Walk(function, b.Right);
                break;
            case Assign a:
                Walk(function, a.Value);
                break;
        }
    }

    /// <summary>The name an argument spells: a name read as a value, or an old-style call's bare word.</summary>
    private static string? NameIn(Expr e) => e switch
    {
        NameRef n => n.Name,
        Literal { Value.Type: BslType.String } l => l.Value.Text,
        _ => null,
    };

    private static int? Constant(Expr e) => e switch
    {
        Literal { Value.Type: BslType.Int } l => l.Value.Int,
        Literal { Value.Type: BslType.String } l when int.TryParse(l.Value.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) => v,
        _ => null,
    };
}
