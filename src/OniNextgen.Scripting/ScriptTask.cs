namespace OniNextgen.Scripting;

public enum ScriptTaskState { Running, Sleeping, Stalled, Delayed, Finished, Failed }

/// <summary>
/// One running script call chain (R-BslTask): an explicit stack of frames, each with its function, its locals and
/// parameters, and a stack of statement cursors (the blocks it is inside). A task runs until it ends or blocks; a
/// blocked task keeps its frames and continues from the statement after the blocking one.
/// </summary>
public sealed class ScriptTask
{
    internal ScriptTask(int id, string function, string origin)
    {
        Id = id;
        Function = function;
        Origin = origin;
    }

    public int Id { get; }

    /// <summary>The scheduler slot of a kept task (R-BslTask: the lowest free one); -1 before it blocks the first time.</summary>
    public int Slot { get; internal set; } = -1;

    /// <summary>The function the task started with.</summary>
    public string Function { get; }

    /// <summary>Who started it: <c>main</c>, <c>fork</c>, an event source, <c>console</c>, …</summary>
    public string Origin { get; }

    public ScriptTaskState State { get; internal set; } = ScriptTaskState.Running;

    /// <summary>The tick whose scheduler phase continues a sleeping or delayed task.</summary>
    public int WakeTick { get; internal set; }

    /// <summary>The statement the task is at (the blocking one while it waits).</summary>
    public SourcePos Pos { get; internal set; }

    /// <summary>For a stalled task: the command and its first argument (<c>chr_wait_animtype 0</c>).</summary>
    public string? StalledOn => Pending is { } p ? (p.Match.Values.Count > 0 ? $"{p.Info.Name} {p.Match.Values[0].Text}" : p.Info.Name) : null;

    /// <summary>Function names from the task's first function to the innermost call.</summary>
    public IReadOnlyList<string> CallStack => Frames.Select(f => f.Function.Name).ToArray();

    /// <summary>The run-time error that ended the task (state <see cref="ScriptTaskState.Failed"/>).</summary>
    public string? Error { get; internal set; }

    public bool Alive => State is ScriptTaskState.Running or ScriptTaskState.Sleeping or ScriptTaskState.Stalled or ScriptTaskState.Delayed;

    internal List<Frame> Frames { get; } = new();

    /// <summary>The command a stalled task calls again, with its already matched arguments (R-BslStall).</summary>
    internal PendingCommand? Pending { get; set; }

    /// <summary>The scheduler phase the task was given its slot in; that phase does not visit it again.</summary>
    internal int AdmittedInStep { get; set; } = -1;

    public override string ToString() => $"task {Id} {Function} ({Origin}) {State.ToString().ToLowerInvariant()} at {Pos}";
}

/// <summary>One function call of a task: locals and parameters (each holds its declared type) and statement cursors.</summary>
internal sealed class Frame(FunctionDef function)
{
    public FunctionDef Function { get; } = function;
    public Dictionary<string, BslValue> Locals { get; } = new(StringComparer.Ordinal);
    public List<Cursor> Blocks { get; } = new();

    /// <summary>The value a <c>return</c> gave (the return type's default otherwise).</summary>
    public BslValue Result { get; set; }
}

/// <summary>A position in a statement list.</summary>
internal sealed class Cursor(IReadOnlyList<Stmt> body)
{
    public IReadOnlyList<Stmt> Body { get; } = body;
    public int Next { get; set; }

    /// <summary>Opened by an <c>if</c>'s else branch (what a snapshot keeps to find this list again).</summary>
    public bool Otherwise { get; init; }
}

internal sealed record PendingCommand(CommandInfo Info, CommandMatch Match, SourcePos Pos, string? Function);
