namespace OniNextgen.Scripting;

public sealed partial class ScriptEngine
{
    /// <summary>Console lines by the function <see cref="Execute"/> parsed them into: a blocked console task is rebuilt from its text.</summary>
    private readonly Dictionary<FunctionDef, string> _consoleLines = new();

    /// <summary>
    /// The engine's state (mid-level saves spec §3, plan Task 4): slots in order, tasks with their frames, locals and
    /// cursors, globals, the schedule and the counters. An AST is never stored: a function goes by name, and a cursor by
    /// its <see cref="Cursor.Next"/> and whether it came from an <c>else</c>, since each cursor's statement list is reached
    /// from its parent's <c>Next - 1</c>. Loading fires no event and runs nothing. Call after <see cref="Load"/>.
    /// </summary>
    public void VisitState(IScriptStateVisitor v)
    {
        _nextTaskId = v.Int(_nextTaskId);
        var seen = new HashSet<int>();
        _step = v.Int(_step);
        _warnedSlots = v.Bool(_warnedSlots);
        Now = v.Int(Now);
        v.BslMap(_globals);
        int slots = v.Count(_slots.Count);
        if (v.Loading) _slots.Clear();
        for (int i = 0; i < slots; i++)
        {
            var task = v.Loading ? null : _slots[i];
            if (!v.Bool(task is not null))
            {
                if (v.Loading) _slots.Add(null);
                continue;
            }
            var kept = TaskState(v, task);
            if (v.Loading)
            {
                if (kept.Slot != i) throw new SnapshotException($"task {kept.Id} says slot {kept.Slot} but sits in slot {i}");
                if (kept.Id <= 0 || !seen.Add(kept.Id)) throw new SnapshotException($"task id {kept.Id} is not a fresh positive number");
                _slots.Add(kept);
            }
        }
        int scheduled = v.Count(_scheduled.Count);
        if (v.Loading) _scheduled.Clear();
        for (int i = 0; i < scheduled; i++)
        {
            var call = v.Loading ? null : _scheduled[i];
            var function = FunctionState(v, call?.Function);
            var args = ValuesState(v, call?.Args);
            int next = v.Int(call?.NextTick ?? 0), remaining = v.Int(call?.Remaining ?? 0), every = v.Int(call?.Every ?? 0);
            if (v.Loading && (remaining < 0 || every < 0)) throw new SnapshotException($"a scheduled call with {remaining} runs every {every}");
            if (v.Loading) _scheduled.Add(new ScheduledCall(function, args, next, remaining, every));
        }
    }

    private ScriptTask TaskState(IScriptStateVisitor v, ScriptTask? task)
    {
        int id = v.Int(task?.Id ?? 0);
        string function = v.Str(task?.Function) ?? "";
        string origin = v.Str(task?.Origin) ?? "";
        task ??= new ScriptTask(id, function, origin);
        task.Slot = v.Int(task.Slot);
        int state = v.Int((int)task.State);
        if (!Enum.IsDefined((ScriptTaskState)state)) throw new SnapshotException($"task {id} in unknown state {state}");
        task.State = (ScriptTaskState)state;
        task.WakeTick = v.Int(task.WakeTick);
        task.Pos = v.Pos(task.Pos);
        task.Error = v.Str(task.Error);
        task.AdmittedInStep = v.Int(task.AdmittedInStep);
        int frames = v.Count(task.Frames.Count);
        if (frames > MaxCallDepth) throw new SnapshotException($"task {id} has {frames} frames; the limit is {MaxCallDepth}");
        if (v.Loading) task.Frames.Clear();
        for (int i = 0; i < frames; i++)
        {
            var frame = v.Loading ? null : task.Frames[i];
            var fn = FunctionState(v, frame?.Function);
            frame ??= new Frame(fn);
            FrameState(v, frame);
            if (v.Loading) task.Frames.Add(frame);
        }
        task.Pending = PendingState(v, task.Pending);
        if (v.Loading && (task.State == ScriptTaskState.Stalled) != (task.Pending is not null))
            throw new SnapshotException($"task {id} is {task.State} with{(task.Pending is null ? "out" : "")} a pending command");
        return task;
    }

    private static void FrameState(IScriptStateVisitor v, Frame frame)
    {
        frame.Result = v.Bsl(frame.Result);
        v.BslMap(frame.Locals);
        int blocks = v.Count(frame.Blocks.Count);
        if (v.Loading) frame.Blocks.Clear();
        for (int i = 0; i < blocks; i++)
        {
            var cursor = v.Loading ? null : frame.Blocks[i];
            int next = v.Int(cursor?.Next ?? 0);
            bool otherwise = v.Bool(cursor?.Otherwise ?? false);
            if (!v.Loading) continue;
            if (i == 0 && otherwise) throw new SnapshotException("the outermost cursor of a function came from an else");
            var body = i == 0 ? frame.Function.Body.Body : ChildBody(frame.Blocks[i - 1], otherwise);
            if (next < 0 || next > body.Count) throw new SnapshotException($"a cursor at {next} of {body.Count} statements");
            frame.Blocks.Add(new Cursor(body) { Next = next, Otherwise = otherwise });
        }
    }

    /// <summary>The statement list a cursor's parent opened: its last statement (the one it is inside) was a block or an <c>if</c>.</summary>
    private static IReadOnlyList<Stmt> ChildBody(Cursor parent, bool otherwise)
    {
        if (parent.Next < 1 || parent.Next > parent.Body.Count) throw new SnapshotException($"a cursor at {parent.Next} of {parent.Body.Count} statements");
        switch (parent.Body[parent.Next - 1])
        {
            case BlockStmt b:
                if (otherwise) throw new SnapshotException($"an else cursor under the block at {b.Pos}");
                return b.Body;
            case IfStmt i:
                var branch = otherwise ? i.Else : i.Then;
                if (branch is null) throw new SnapshotException($"no else branch at {i.Pos}");
                return branch is BlockStmt block ? block.Body : new[] { branch };
            case var other:
                throw new SnapshotException($"a nested cursor under {other.GetType().Name} at {other.Pos}");
        }
    }

    private FunctionDef FunctionState(IScriptStateVisitor v, FunctionDef? function)
    {
        string? line = v.Str(function is not null ? _consoleLines.GetValueOrDefault(function) : null);
        string name = v.Str(function?.Name) ?? "";
        if (!v.Loading) return function!;
        if (line is not null) return ParseConsole(line) ?? throw new SnapshotException($"the console line '{line}' no longer parses");
        return _functions.GetValueOrDefault(name) ?? throw new SnapshotException($"no script function '{name}'");
    }

    private PendingCommand? PendingState(IScriptStateVisitor v, PendingCommand? pending)
    {
        if (!v.Bool(pending is not null)) return null;
        string name = v.Str(pending?.Info.Name) ?? "";
        int alternative = v.Int(pending?.Match.Alternative ?? 0);
        var values = ValuesState(v, pending?.Match.Values);
        int discarded = v.Int(pending?.Match.Discarded ?? 0), filled = v.Int(pending?.Match.Filled ?? 0), promoted = v.Int(pending?.Match.Promoted ?? 0);
        var pos = v.Pos(pending?.Pos ?? default);
        string? function = v.Str(pending?.Function);
        if (!v.Loading) return pending;
        var info = Commands.Find(name) ?? throw new SnapshotException($"no command '{name}'");
        int alternatives = info.Signature.IsRaw ? 1 : info.Signature.Alternatives.Count;
        if (alternative < 0 || alternative >= Math.Max(1, alternatives) || discarded < 0 || filled < 0 || promoted < 0)
            throw new SnapshotException($"a pending '{name}' matching alternative {alternative} of {alternatives}");
        return new PendingCommand(info, new CommandMatch(alternative, values, discarded, filled, promoted), pos, function);
    }

    private static IReadOnlyList<BslValue> ValuesState(IScriptStateVisitor v, IReadOnlyList<BslValue>? values)
    {
        int count = v.Count(values?.Count ?? 0);
        var result = v.Loading ? new BslValue[count] : null;
        for (int i = 0; i < count; i++)
        {
            var value = v.Bsl(v.Loading ? default : values![i]);
            if (result is not null) result[i] = value;
        }
        return result ?? values!;
    }

    private FunctionDef? ParseConsole(string line)
    {
        var parsed = BslParser.Parse($"func console\n{{\n{line}\n}}", "console");
        if (parsed.File is null) return null;
        var function = parsed.File.Functions[0];
        _consoleLines[function] = line;
        return function;
    }
}
