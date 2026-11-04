namespace OniNextgen.Scripting;

/// <summary>
/// The BSL interpreter (docs/formats/bsl.md §3–§6). It holds the loaded functions and globals, evaluates expressions
/// (R-BslNames, R-BslTypes, R-BslPrecedence, R-BslBranches), calls script functions and commands (bsl.md §4) and runs
/// tasks statement by statement over an explicit frame stack, so a task can stop at a blocking statement and continue
/// later. Errors (R-BslErrors) are logged with file, function and line: an argument mismatch or a command's own error
/// skips that call; any other run-time error ends its task only. Kept tasks sit in slots that <see cref="Step"/> visits
/// once per game tick in ascending order (R-BslTask, R-BslSleep, R-BslStall, R-BslFork, R-BslEvents).
/// </summary>
public sealed partial class ScriptEngine(CommandRegistry commands, EngineVariables variables, IScriptLog log)
{
    /// <summary>Frames per task (R-BslTask; the original allowed 6, the data needs 5).</summary>
    public const int MaxCallDepth = 16;

    /// <summary>The original's task table size; more live tasks only warn once (R-BslTask).</summary>
    public const int SlotWarning = 32;

    private static readonly SourcePos EnginePos = new("engine", 0);

    private readonly Dictionary<string, FunctionDef> _functions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BslValue> _globals = new(StringComparer.Ordinal);
    private readonly HashSet<string> _warned = new(StringComparer.Ordinal);
    private readonly List<ScriptTask?> _slots = new();
    private readonly List<ScheduledCall> _scheduled = new();
    private int _nextTaskId = 1;
    private int _step;
    private bool _stepping;
    private bool _warnedSlots;

    public CommandRegistry Commands { get; } = commands;
    public EngineVariables Variables { get; } = variables;
    public IScriptLog Log { get; } = log;

    /// <summary>The current game tick (set by the host before each scheduler phase).</summary>
    public int Now { get; set; }

    public IReadOnlyCollection<string> FunctionNames => _functions.Keys;

    public bool HasFunction(string name) => _functions.ContainsKey(name);

    /// <summary>Raised with the function's name whenever a script function starts: as a task or called by another (the playthrough's waits).</summary>
    public event Action<string>? FunctionEntered;

    public FunctionDef? Function(string name) => _functions.GetValueOrDefault(name);

    public bool TryGetGlobal(string name, out BslValue value) => _globals.TryGetValue(name, out value);

    /// <summary>The kept (blocked) tasks in slot order.</summary>
    public IReadOnlyList<ScriptTask> Tasks => _slots.OfType<ScriptTask>().ToArray();

    /// <summary>The kept task with this id (a reference saved as a number); null for 0 or when it no longer runs.</summary>
    public ScriptTask? TaskById(int id) => id == 0 ? null : _slots.FirstOrDefault(t => t?.Id == id);

    /// <summary>
    /// Starts <paramref name="function"/> as a new task (R-BslEvents): the engine's one entry point for <c>main</c>,
    /// events and the console. The single string argument (a character name or <c>none</c>) goes to the first
    /// parameter; functions without parameters drop it. The task runs at once until it ends or blocks; a blocked task
    /// takes the lowest free slot and is returned, a finished or failed one gives null. A missing function is an error.
    /// </summary>
    public ScriptTask? Start(string function, string? argument = null, string origin = "script")
    {
        if (!_functions.TryGetValue(function, out var fn))
        {
            Log.Report(new BslDiagnostic(BslSeverity.Error, EnginePos, $"no script function '{function}' ({origin})"));
            return null;
        }
        var args = argument is null ? Array.Empty<BslValue>() : new[] { BslValue.Of(argument) };
        var task = StartTask(fn, args, fn.Pos, origin, caller: null);
        return task is { Alive: true } ? task : null;
    }

    /// <summary>Runs <c>main</c> once (after loading, before the first tick).</summary>
    public ScriptTask? RunMain() => Start("main", origin: "main");

    /// <summary>
    /// One scheduler phase at <see cref="Now"/>: due <c>schedule</c> calls start, then every slot in ascending order:
    /// a sleeping or delayed task whose wake tick has come continues; a stalled task calls its command again with the
    /// same arguments and continues in this phase once it is done. A task that got its slot during this phase is not
    /// visited again in it. An error ends only its own task.
    /// </summary>
    public void Step()
    {
        _step++;
        _stepping = true;
        try
        {
            StartScheduled();
            for (int i = 0; i < _slots.Count; i++)
            {
                var task = _slots[i];
                if (task is null || task.AdmittedInStep == _step) continue;
                bool due = task.State switch
                {
                    ScriptTaskState.Sleeping or ScriptTaskState.Delayed => task.WakeTick <= Now,
                    ScriptTaskState.Stalled => true,
                    _ => false,
                };
                if (!due) continue;
                Continue(task);
                if (!task.Alive) _slots[i] = null;
            }
        }
        finally
        {
            _stepping = false;
        }
    }

    /// <summary>Calls a stalled task's command again at once and continues it (a modal screen was dismissed).</summary>
    public void Resume(ScriptTask task)
    {
        if (task.State != ScriptTaskState.Stalled) return;
        Continue(task);
        if (!task.Alive && task.Slot >= 0 && task.Slot < _slots.Count && _slots[task.Slot] == task) _slots[task.Slot] = null;
    }

    /// <summary>Runs one line of script typed at the console as a new task; the error of a line that does not parse or fails.</summary>
    public (bool Ok, string? Error) Execute(string line)
    {
        var parsed = BslParser.Parse($"func console\n{{\n{line}\n}}", "console");
        if (parsed.File is null)
        {
            var error = parsed.Diagnostics.First(d => d.Severity == BslSeverity.Error);
            return (false, error.Message);
        }
        _consoleLines[parsed.File.Functions[0]] = line;
        var task = StartTask(parsed.File.Functions[0], Array.Empty<BslValue>(), EnginePos, "console", caller: null);
        return task?.State == ScriptTaskState.Failed ? (false, task.Error) : (true, null);
    }

    /// <summary>Drops every task and pending <c>schedule</c> call (level restart).</summary>
    public void Clear()
    {
        _slots.Clear();
        _scheduled.Clear();
        _warnedSlots = false;
    }

    /// <summary>
    /// Replaces the loaded scripts (R-BslFolder): file by file, its functions are registered (a second definition of a
    /// name is an error and is dropped) and its globals evaluated in order (a second declaration is an error).
    /// </summary>
    public void Load(IReadOnlyList<ScriptFile> files)
    {
        _functions.Clear();
        _globals.Clear();
        foreach (var file in files)
        {
            foreach (var fn in file.Functions)
            {
                if (_functions.TryGetValue(fn.Name, out var first))
                    Log.Report(new BslDiagnostic(BslSeverity.Error, fn.Pos, $"function '{fn.Name}' is already defined at {first.Pos}", fn.Name));
                else
                    _functions[fn.Name] = fn;
            }
            foreach (var g in file.Globals)
            {
                if (_globals.ContainsKey(g.Name))
                {
                    Log.Report(new BslDiagnostic(BslSeverity.Error, g.Pos, $"variable '{g.Name}' is already declared"));
                    continue;
                }
                var value = BslValue.Default(g.Type);
                if (g.Init is { } init)
                {
                    var task = NewTask("<globals>", "load");
                    try
                    {
                        value = Convert(Eval(task, null, init), g.Type, g.Pos, $"variable '{g.Name}'");
                    }
                    catch (ScriptError e)
                    {
                        Log.Report(new BslDiagnostic(BslSeverity.Error, e.Pos, e.Message));
                    }
                }
                _globals[g.Name] = value;
            }
        }
    }

    /// <summary>
    /// Runs a script function to its end at once and returns its value (the return type's default after an error).
    /// Nothing here may wait: a sleep or a blocking command is an error.
    /// </summary>
    public BslValue CallNow(string function, params BslValue[] args)
    {
        if (!_functions.TryGetValue(function, out var fn))
        {
            Log.Report(new BslDiagnostic(BslSeverity.Error, EnginePos, $"no script function '{function}'"));
            return BslValue.Void;
        }
        var task = NewTask(function, "engine");
        var frame = Bind(fn, args, fn.Pos);
        if (frame is null) return BslValue.Default(fn.ReturnType);
        try
        {
            Push(task, frame, fn.Pos);
            if (Run(task, 0)) throw new ScriptError(task.Pos, $"'{function}' cannot wait here (called from the engine)");
            task.State = ScriptTaskState.Finished;
            return frame.Result;
        }
        catch (ScriptError e)
        {
            Fail(task, e);
            return BslValue.Default(fn.ReturnType);
        }
    }

    /// <summary>Implicit conversions of assignments and script parameters (bsl.md §3.4); strings never convert.</summary>
    public static bool TryConvert(BslValue value, BslType type, out BslValue result)
    {
        result = (value.Type, type) switch
        {
            var (from, to) when from == to => value,
            (BslType.Int, BslType.Float) => BslValue.Of((float)value.Int),
            (BslType.Int, BslType.Bool) or (BslType.Float, BslType.Bool) => BslValue.Of(value.AsBool),
            (BslType.Bool, BslType.Int) => BslValue.Of(value.Int),
            (BslType.Float, BslType.Int) => BslValue.Of((int)value.Float),
            _ => BslValue.Void,
        };
        return result.Type == type && type != BslType.Void;
    }

    // ---- Tasks and frames ----

    internal ScriptTask NewTask(string function, string origin) => new(_nextTaskId++, function, origin);

    /// <summary>R-BslTask: a new task runs at once until it ends or blocks; only a blocked task is kept. Null when the
    /// arguments do not match the function's parameters (the call does not happen).</summary>
    private ScriptTask? StartTask(FunctionDef fn, IReadOnlyList<BslValue> args, SourcePos pos, string origin, string? caller)
    {
        var task = NewTask(fn.Name, origin);
        var frame = Bind(fn, args, pos, caller);
        if (frame is null) return null;
        task.Frames.Add(frame);
        task.Pos = fn.Pos;
        if (Log.Tracing) Log.Trace($"start task {task.Id} {fn.Name} ({origin}){(args.Count > 0 ? $" {args[0].Text}" : "")}");
        Continue(task);
        if (task.Alive) Admit(task);
        return task;
    }

    private void Admit(ScriptTask task)
    {
        int slot = _slots.IndexOf(null);
        if (slot < 0)
        {
            slot = _slots.Count;
            _slots.Add(null);
        }
        _slots[slot] = task;
        task.Slot = slot;
        task.AdmittedInStep = _stepping ? _step : -1;
        if (!_warnedSlots && _slots.Count(t => t is not null) > SlotWarning)
        {
            _warnedSlots = true;
            Log.Report(new BslDiagnostic(BslSeverity.Warning, task.Pos, $"more than {SlotWarning} script tasks are alive", task.Function));
        }
    }

    /// <summary>Continues a task until it ends, blocks or fails; a stalled one first calls its command again.</summary>
    private void Continue(ScriptTask task)
    {
        task.State = ScriptTaskState.Running;
        try
        {
            if (task.Pending is { } pending)
            {
                task.Pending = null;
                task.Pos = pending.Pos;
                var result = Invoke(pending.Info, pending.Match, pending.Pos, pending.Function, task, isRetry: true);
                if (Await(task, result, pending)) return;
            }
            if (Run(task, 0)) return;
            task.State = ScriptTaskState.Finished;
            if (Log.Tracing) Log.Trace($"end task {task.Id} {task.Function}");
        }
        catch (ScriptError e)
        {
            Fail(task, e);
        }
    }

    /// <summary>Applies a command's outcome to its task (R-BslStall); true when the task now waits.</summary>
    private bool Await(ScriptTask task, CommandResult result, PendingCommand pending)
    {
        switch (result.Outcome)
        {
            case CommandOutcome.Stall:
                task.Pending = pending;
                task.State = ScriptTaskState.Stalled;
                return true;
            case CommandOutcome.Delay:
                task.WakeTick = Now + Math.Max(1, result.Ticks);
                task.State = ScriptTaskState.Delayed;
                return true;
            default:
                task.State = ScriptTaskState.Running;
                return false;
        }
    }

    /// <summary><c>schedule f(args) at N</c> / <c>repeat K every N</c> (bsl.md §5.4; unused by the data).</summary>
    internal sealed class ScheduledCall(FunctionDef function, IReadOnlyList<BslValue> args, int nextTick, int remaining, int every)
    {
        public FunctionDef Function { get; } = function;
        public IReadOnlyList<BslValue> Args { get; } = args;
        public int NextTick { get; set; } = nextTick;

        /// <summary>Runs still to start; 0 = forever.</summary>
        public int Remaining { get; set; } = remaining;

        public int Every { get; } = every;
    }

    private void StartScheduled()
    {
        foreach (var call in _scheduled.Where(c => c.NextTick <= Now).ToArray())
        {
            if (call.Remaining == 1) _scheduled.Remove(call);
            else
            {
                if (call.Remaining > 1) call.Remaining--;
                call.NextTick = Now + call.Every;
            }
            StartTask(call.Function, call.Args, call.Function.Pos, "schedule", caller: null);
        }
    }

    private void Schedule(ScriptTask task, Frame frame, ScheduleStmt s)
    {
        var fn = ForkTarget(s.Call, "schedule");
        if (fn.ReturnType != BslType.Void) throw new ScriptError(s.Pos, $"'{fn.Name}' returns a value and cannot be scheduled");
        var args = EvalArgs(task, frame, s.Call);
        int Ticks(Expr? e, string what) => e is null ? 0 : Convert(Eval(task, frame, e), BslType.Int, s.Pos, what).Int;
        if (s.Repeat is not null)
        {
            int every = Math.Max(1, Ticks(s.Every, "every"));
            _scheduled.Add(new ScheduledCall(fn, args, Now + every, Math.Max(0, Ticks(s.Repeat, "repeat")), every));
        }
        else
        {
            _scheduled.Add(new ScheduledCall(fn, args, Now + Math.Max(1, Ticks(s.At, "at")), 1, 0));
        }
    }

    /// <summary>R-BslFork: the arguments are evaluated in the parent, the child runs at once until it ends or blocks.</summary>
    private void Fork(ScriptTask task, Frame frame, Call call)
    {
        var fn = ForkTarget(call, "fork");
        StartTask(fn, EvalArgs(task, frame, call), call.Pos, "fork", frame.Function.Name);
    }

    private FunctionDef ForkTarget(Call call, string what) =>
        _functions.TryGetValue(call.Name, out var fn)
            ? fn
            : throw new ScriptError(call.Pos, $"{what}: no script function '{call.Name}'");

    private sealed class ScriptError(SourcePos pos, string message) : Exception(message)
    {
        public SourcePos Pos { get; } = pos;
    }

    /// <summary>Ends a task after a run-time error (R-BslErrors).</summary>
    private void Fail(ScriptTask task, ScriptError e)
    {
        string? function = task.Frames.Count > 0 ? task.Frames[^1].Function.Name : null;
        Log.Report(new BslDiagnostic(BslSeverity.Error, e.Pos, e.Message, function));
        if (Log.Tracing) Log.Trace($"fail task {task.Id} {task.Function}");
        task.Error = e.Message;
        task.State = ScriptTaskState.Failed;
        task.Frames.Clear();
        task.Pending = null;
    }

    /// <summary>A frame for a call with these arguments: missing ones get their type's default, extra ones are dropped;
    /// an argument that does not convert is an error and the call does not happen (null).</summary>
    private Frame? Bind(FunctionDef fn, IReadOnlyList<BslValue> args, SourcePos pos, string? caller = null)
    {
        var frame = new Frame(fn) { Result = BslValue.Default(fn.ReturnType) };
        for (int i = 0; i < fn.Parameters.Count; i++)
        {
            var p = fn.Parameters[i];
            var value = BslValue.Default(p.Type);
            if (i < args.Count && !TryConvert(args[i], p.Type, out value))
            {
                Log.Report(new BslDiagnostic(BslSeverity.Error, pos,
                    $"argument mismatch calling '{fn.Name}': {Describe(args[i])} for {Name(p.Type)} '{p.Name}'", caller));
                return null;
            }
            frame.Locals[p.Name] = value;
        }
        frame.Blocks.Add(new Cursor(fn.Body.Body));
        FunctionEntered?.Invoke(fn.Name);
        return frame;
    }

    private static void Push(ScriptTask task, Frame frame, SourcePos pos)
    {
        if (task.Frames.Count >= MaxCallDepth)
            throw new ScriptError(pos, $"call depth over {MaxCallDepth} calling '{frame.Function.Name}'");
        task.Frames.Add(frame);
    }

    /// <summary>
    /// Runs statements until the task's frame stack is back to <paramref name="baseDepth"/> frames (false) or a
    /// statement blocks (true; the task's state says how).
    /// </summary>
    private bool Run(ScriptTask task, int baseDepth)
    {
        while (task.Frames.Count > baseDepth)
        {
            var frame = task.Frames[^1];
            if (frame.Blocks.Count == 0)
            {
                task.Frames.RemoveAt(task.Frames.Count - 1);
                continue;
            }
            var cursor = frame.Blocks[^1];
            if (cursor.Next >= cursor.Body.Count)
            {
                frame.Blocks.RemoveAt(frame.Blocks.Count - 1);
                continue;
            }
            var stmt = cursor.Body[cursor.Next++];
            task.Pos = stmt.Pos;
            if (Execute(task, frame, stmt)) return true;
        }
        return false;
    }

    /// <summary>One statement; true when it blocks the task.</summary>
    private bool Execute(ScriptTask task, Frame frame, Stmt stmt)
    {
        switch (stmt)
        {
            case BlockStmt b:
                frame.Blocks.Add(new Cursor(b.Body));
                return false;
            case VarDecl v:
                frame.Locals[v.Name] = v.Init is null
                    ? BslValue.Default(v.Type)
                    : Convert(Eval(task, frame, v.Init), v.Type, v.Pos, $"variable '{v.Name}'");
                return false;
            case IfStmt i:
            {
                // R-BslBranches: only the taken branch runs.
                bool truth = Truth(Eval(task, frame, i.Condition), i.Pos);
                var branch = truth ? i.Then : i.Else;
                if (branch is not null) frame.Blocks.Add(new Cursor(branch is BlockStmt bb ? bb.Body : new[] { branch }) { Otherwise = !truth });
                return false;
            }
            case ExprStmt { Expr: Call call }:
                return CallStatement(task, frame, call);
            case ExprStmt e:
                Eval(task, frame, e.Expr);
                return false;
            case SleepStmt s:
            {
                // R-BslSleep: N ≥ 1 continues in the scheduler phase of tick Now + N; N ≤ 0 in the next one.
                int ticks = Convert(Eval(task, frame, s.Ticks), BslType.Int, s.Pos, "sleep").Int;
                task.WakeTick = Now + Math.Max(1, ticks);
                task.State = ScriptTaskState.Sleeping;
                return true;
            }
            case ReturnStmt r:
            {
                var value = r.Value is null ? BslValue.Void : Eval(task, frame, r.Value);
                var type = frame.Function.ReturnType;
                frame.Result = type == BslType.Void || r.Value is null
                    ? BslValue.Default(type)
                    : Convert(value, type, r.Pos, $"the return value of '{frame.Function.Name}'");
                frame.Blocks.Clear();
                return false;
            }
            case ForkStmt f:
                Fork(task, frame, f.Call);
                return false;
            case ScheduleStmt s:
                Schedule(task, frame, s);
                return false;
            case IterateStmt it:
                throw new ScriptError(it.Pos, "iterate: the engine has no iterators");
            default:
                throw new ScriptError(stmt.Pos, $"unknown statement {stmt.GetType().Name}");
        }
    }

    /// <summary>
    /// A call that is a whole statement: a script function becomes a new frame of this task (so it may block); a
    /// command may stall or delay the task; a lone name does nothing (R-BslLoneName).
    /// </summary>
    private bool CallStatement(ScriptTask task, Frame frame, Call call)
    {
        if (_functions.TryGetValue(call.Name, out var fn))
        {
            var callee = Bind(fn, EvalArgs(task, frame, call), call.Pos, frame.Function.Name);
            if (callee is not null) Push(task, callee, call.Pos);
            return false;
        }
        if (Commands.Find(call.Name) is { } info)
        {
            var match = MatchCommand(info, EvalArgs(task, frame, call), call.Pos, frame.Function.Name);
            if (match is null) return false;
            var result = Invoke(info, match, call.Pos, frame.Function.Name, task, isRetry: false);
            return Await(task, result, new PendingCommand(info, match, call.Pos, frame.Function.Name));
        }
        if (call.OldStyle && call.Args.Count == 0)
        {
            Log.Lone(call.Name, call.Pos);
            return false;
        }
        return UnknownCall(call);
    }

    private bool UnknownCall(Call call)
    {
        if (call.OldStyle) throw new ScriptError(call.Pos, $"'{call.Name}' is not a script function or command");
        Log.Unknown(call.Name, call.Pos);
        return false;
    }

    private CommandMatch? MatchCommand(CommandInfo info, IReadOnlyList<BslValue> args, SourcePos pos, string? function)
    {
        var match = info.Signature.Match(args);
        if (match is null)
            Log.Report(new BslDiagnostic(BslSeverity.Error, pos,
                $"argument mismatch: {info.Name}({string.Join(", ", args.Select(Describe))}) does not match '{info.Signature}'", function));
        return match;
    }

    private CommandResult Invoke(CommandInfo info, CommandMatch match, SourcePos pos, string? function, ScriptTask? task, bool isRetry)
    {
        if (Log.Tracing) Log.Trace($"{pos} {info.Name}({string.Join(", ", match.Values)}){(isRetry ? " again" : "")}");
        if (info.Kind == CommandKind.Stub) Log.Stub(info.Name, pos);
        try
        {
            return info.Handler(new CommandContext(info.Name, match, pos, this, function, task, isRetry));
        }
        catch (Exception e) when (e is not ScriptError)
        {
            // A handler bug must not unwind out of the tick (R-BslErrors: an error ends only its own task). The stack
            // goes to the log once per command, as a debug line.
            if (_warned.Add(info.Name + "\ninternal"))
                Log.Report(new BslDiagnostic(BslSeverity.Debug, pos, $"{info.Name}: internal error\n{e}", function));
            throw new ScriptError(pos, $"{info.Name}: internal error {e.GetType().Name}: {e.Message}");
        }
    }

    internal void WarnOnce(CommandContext call, string message)
    {
        if (_warned.Add(call.Name + "\n" + message))
            Log.Report(new BslDiagnostic(BslSeverity.Warning, call.Pos, $"{call.Name}: {message}", call.Function));
    }

    // ---- Expressions ----

    private List<BslValue> EvalArgs(ScriptTask task, Frame? frame, Call call) =>
        call.Args.Select(a => Eval(task, frame, a)).ToList();

    private BslValue Eval(ScriptTask task, Frame? frame, Expr expr) => expr switch
    {
        Literal l => l.Value,
        NameRef n => Lookup(frame, n.Name, n.Pos),
        Call c => EvalCall(task, frame, c),
        Unary u => BslValue.Of(!Truth(Eval(task, frame, u.Operand), u.Pos)),
        Binary b => Operate(b, Eval(task, frame, b.Left), Eval(task, frame, b.Right)),
        Assign a => AssignTo(frame, a.Name, Eval(task, frame, a.Value), a.Pos),
        _ => throw new ScriptError(expr.Pos, $"unknown expression {expr.GetType().Name}"),
    };

    /// <summary>R-BslNames: local or parameter, global, engine variable, else the spelling as a string; a function or
    /// command name is not a value.</summary>
    private BslValue Lookup(Frame? frame, string name, SourcePos pos)
    {
        if (frame is not null && frame.Locals.TryGetValue(name, out var local)) return local;
        if (_globals.TryGetValue(name, out var global)) return global;
        if (Variables.TryGet(name, out var variable)) return variable;
        if (_functions.ContainsKey(name) || Commands.Contains(name))
            throw new ScriptError(pos, $"'{name}' is a function, not a value");
        return BslValue.Of(name);
    }

    /// <summary>A call inside an expression: it runs to its end at once; waiting there is an error.</summary>
    private BslValue EvalCall(ScriptTask task, Frame? frame, Call call)
    {
        string? caller = frame?.Function.Name;
        if (_functions.TryGetValue(call.Name, out var fn))
        {
            var callee = Bind(fn, EvalArgs(task, frame, call), call.Pos, caller);
            if (callee is null) return BslValue.Default(fn.ReturnType);
            int depth = task.Frames.Count;
            Push(task, callee, call.Pos);
            if (Run(task, depth)) throw new ScriptError(task.Pos, $"'{call.Name}' cannot wait inside an expression");
            task.State = ScriptTaskState.Running;
            return callee.Result;
        }
        if (Commands.Find(call.Name) is { } info)
        {
            var match = MatchCommand(info, EvalArgs(task, frame, call), call.Pos, caller);
            if (match is null) return BslValue.Default(info.Returns);
            var result = Invoke(info, match, call.Pos, caller, task, isRetry: false);
            if (result.Outcome != CommandOutcome.Done)
                throw new ScriptError(call.Pos, $"'{call.Name}' cannot wait inside an expression");
            if (info.Returns == BslType.Void) return BslValue.Void;
            return TryConvert(result.Value, info.Returns, out var value) ? value : BslValue.Default(info.Returns);
        }
        if (call.OldStyle && call.Args.Count == 0) return Lookup(frame, call.Name, call.Pos);
        UnknownCall(call);
        return BslValue.Void;
    }

    /// <summary>
    /// An assignment. Its errors (an undeclared name or one of a function or command, as lab's and compound's
    /// <c>ai2_allpassive = 1</c>; a read-only engine variable; a value that does not convert) only print, as in the
    /// original (bsl.md §5.6): nothing is assigned, the expression gives the variable's value (the assigned one for a
    /// name that is no variable) and the task goes on.
    /// </summary>
    private BslValue AssignTo(Frame? frame, string name, BslValue value, SourcePos pos)
    {
        if (frame is not null && frame.Locals.TryGetValue(name, out var local))
            return TryConvert(value, local.Type, out var converted)
                ? frame.Locals[name] = converted
                : AssignError(frame, pos, ConversionError(value, local.Type, $"variable '{name}'"), local);
        if (_globals.TryGetValue(name, out var global))
            return TryConvert(value, global.Type, out var converted)
                ? _globals[name] = converted
                : AssignError(frame, pos, ConversionError(value, global.Type, $"variable '{name}'"), global);
        if (Variables.Contains(name))
            return Variables.TrySet(name, value, out var error) ? Variables[name] : AssignError(frame, pos, error!, Variables[name]);
        return AssignError(frame, pos, $"'{name}' is not a variable", value);
    }

    private BslValue AssignError(Frame? frame, SourcePos pos, string message, BslValue result)
    {
        Log.Report(new BslDiagnostic(BslSeverity.Error, pos, message, frame?.Function.Name));
        return result;
    }

    private static string ConversionError(BslValue value, BslType type, string what) =>
        $"illegal type conversion: {Describe(value)} for the {Name(type)} {what}";

    private static BslValue Convert(BslValue value, BslType type, SourcePos pos, string what) =>
        TryConvert(value, type, out var result)
            ? result
            : throw new ScriptError(pos, ConversionError(value, type, what));

    private static bool Truth(BslValue value, SourcePos pos) =>
        value.Type is BslType.Void or BslType.String ? throw new ScriptError(pos, $"{Describe(value)} is not a condition") : value.AsBool;

    private static bool IsNumber(BslValue v) => v.Type is BslType.Int or BslType.Float or BslType.Bool;

    private static float AsFloat(BslValue v) => v.Type == BslType.Float ? v.Float : v.Int;

    /// <summary>R-BslTypes: arithmetic is float if either side is; comparisons numeric (strings: <c>eq</c>/<c>ne</c> by
    /// text); <c>and</c>/<c>or</c> on numbers and bools, both sides evaluated.</summary>
    private static BslValue Operate(Binary b, BslValue left, BslValue right)
    {
        if (b.Op is "eq" or "ne" && left.Type == BslType.String && right.Type == BslType.String)
            return BslValue.Of(string.Equals(left.String, right.String, StringComparison.Ordinal) == (b.Op == "eq") ? 1 : 0);
        if (!IsNumber(left) || !IsNumber(right))
            throw new ScriptError(b.Pos, $"'{b.Op}' cannot take {Describe(left)} and {Describe(right)}");
        bool asFloat = left.Type == BslType.Float || right.Type == BslType.Float;
        switch (b.Op)
        {
            case "+":
                return asFloat ? BslValue.Of(AsFloat(left) + AsFloat(right)) : BslValue.Of(unchecked(left.Int + right.Int));
            case "-":
                return asFloat ? BslValue.Of(AsFloat(left) - AsFloat(right)) : BslValue.Of(unchecked(left.Int - right.Int));
            case "and":
                return BslValue.Of(left.AsBool && right.AsBool);
            case "or":
                return BslValue.Of(left.AsBool || right.AsBool);
        }
        int order = asFloat ? AsFloat(left).CompareTo(AsFloat(right)) : left.Int.CompareTo(right.Int);
        bool result = b.Op switch
        {
            "eq" => order == 0,
            "ne" => order != 0,
            "<" => order < 0,
            ">" => order > 0,
            "<=" => order <= 0,
            ">=" => order >= 0,
            _ => throw new ScriptError(b.Pos, $"unknown operator '{b.Op}'"),
        };
        return BslValue.Of(result ? 1 : 0);
    }

    private static string Name(BslType type) => type.ToString().ToLowerInvariant();

    private static string Describe(BslValue v) => v.Type == BslType.Void ? "no value" : $"{Name(v.Type)} {v}";
}
