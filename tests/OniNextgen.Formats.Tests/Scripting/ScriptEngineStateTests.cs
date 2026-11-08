using OniNextgen.Formats.Tests.Saves.State;
using OniNextgen.Scripting;

namespace OniNextgen.Formats.Tests.Scripting;

/// <summary>Mid-level saves plan Task 4: a paused script is data; saved and loaded into a fresh engine it runs on as the original does.</summary>
public class ScriptEngineStateTests
{
    private sealed class Log : IScriptLog
    {
        public readonly List<string> Lines = new();
        public bool Tracing => false;
        public void Report(BslDiagnostic d) => Lines.Add(d.ToString());
        public void Trace(string line) { }
        public void Unknown(string name, SourcePos pos) => Lines.Add("unknown " + name);
        public void Stub(string name, SourcePos pos) { }
        public void Lone(string name, SourcePos pos) { }
        public void Missing(string kind, string name, SourcePos pos) { }
    }

    /// <summary>An engine over <paramref name="source"/> with the commands the tests use; <c>say x</c> appends to <paramref name="said"/>.</summary>
    private static ScriptEngine Engine(string source, List<string> said, Func<bool>? gate = null, Func<int>? clock = null)
    {
        var commands = new CommandRegistry();
        commands.Register("say", "[x:string | x:int | x:float]", c =>
        {
            said.Add(clock is null ? c.Args[0].Text : $"{clock()}:{c.Args[0].Text}");
            return CommandResult.Done();
        });
        commands.Register("hold", "x:int", c => gate?.Invoke() == true ? CommandResult.Done() : CommandResult.Stall);
        var variables = new EngineVariables();
        variables.Define("save_point", BslValue.Of(0));
        var parsed = BslParser.Parse(source, "t.bsl");
        Assert.True(parsed.File is not null, string.Join("; ", parsed.Diagnostics));
        var engine = new ScriptEngine(commands, variables, new Log());
        engine.Load(new[] { parsed.File! });
        return engine;
    }

    private static ScriptEngine Copy(ScriptEngine from, string source, List<string> said, Func<bool>? gate = null, Func<int>? clock = null)
    {
        var written = new ListVisitor();
        from.VisitState(written);
        var to = Engine(source, said, gate, clock);
        to.VisitState(new ListVisitor(written));
        return to;
    }

    private static void Run(ScriptEngine e, int fromTick, int toTick)
    {
        for (int t = fromTick; t < toTick; t++)
        {
            e.Now = t;
            e.Step();
        }
    }

    /// <summary>Saved at every tick of a script that sleeps in nested blocks, branches, both arms of an if and a called function: the same lines at the same ticks.</summary>
    [Fact]
    public void A_task_saved_at_any_tick_says_the_same_as_the_one_that_ran_on()
    {
        const string source = """
            var int g = 2;
            func int twice(int x) { return x + x; }
            func inner(string who, int n)
            {
                var int local = n + 1;
                say(who);
                sleep 3;
                if (local eq 2) say("then"); else { sleep 2; say("else"); }
                sleep 1;
                say(local);
            }
            func main
            {
                var int i = twice(g);
                { sleep 2; { say(i); sleep 2; } }
                inner("a", 1);
                if (i ne 4) { say("no"); } else { sleep 1; inner("b", 5); }
                g = 9;
                sleep 1;
                say(g);
            }
            """;
        var baseline = new List<string>();
        var run = default(ScriptEngine)!;
        run = Engine(source, baseline, clock: () => run.Now);
        run.Start("main");
        Run(run, 0, 40);
        Assert.NotEmpty(baseline);
        for (int at = 0; at < 30; at++)
        {
            var saidBefore = new List<string>();
            var a = default(ScriptEngine)!;
            a = Engine(source, saidBefore, clock: () => a.Now);
            a.Start("main");
            Run(a, 0, at);
            var saidAfter = new List<string>();
            var b = default(ScriptEngine)!;
            b = Copy(a, source, saidAfter, clock: () => b.Now);
            Run(b, at, 40);
            Assert.Equal(baseline, saidBefore.Concat(saidAfter));
        }
    }

    [Fact]
    public void Saving_a_loaded_engine_gives_the_same_values()
    {
        const string source = "var int g = 1;\nfunc f(int a) { var string s = \"x\"; sleep 5; say(s); }\nfunc main { fork f(1); fork f(2); sleep 9; }";
        var said = new List<string>();
        var a = Engine(source, said);
        a.Start("main");
        Run(a, 0, 3);
        var first = new ListVisitor();
        a.VisitState(first);
        var b = Engine(source, said);
        b.VisitState(new ListVisitor(first));
        var second = new ListVisitor();
        b.VisitState(second);
        Assert.Equal(first.Values, second.Values);
    }

    /// <summary>The argument values survive; a command that stalls is asked again with them, by name.</summary>
    [Fact]
    public void A_stalled_command_is_called_again_with_its_arguments_after_a_load()
    {
        const string source = "func main { hold(7); say(\"done\"); }";
        bool open = false;
        var said = new List<string>();
        var a = Engine(source, said, () => open);
        var task = a.Start("main")!;
        Run(a, 0, 3);
        Assert.Equal(ScriptTaskState.Stalled, task.State);
        var b = Copy(a, source, said, () => open);
        var copy = Assert.Single(b.Tasks);
        Assert.Equal(task.Id, copy.Id);
        Assert.Equal("hold 7", copy.StalledOn);
        Run(b, 3, 5);
        Assert.Empty(said);
        open = true;
        Run(b, 5, 6);
        Assert.Equal(new[] { "done" }, said);
    }

    [Fact]
    public void Slots_keep_their_order_and_holes_and_new_tasks_take_the_lowest_free_slot()
    {
        const string source = "func w(int n) { sleep n; }\nfunc main { fork w(1); fork w(50); fork w(50); }";
        var said = new List<string>();
        var a = Engine(source, said);
        a.Start("main");
        Run(a, 0, 3);   // the first ended: slot 0 is a hole
        var b = Copy(a, source, said);
        Assert.Equal(a.Tasks.Select(t => (t.Id, t.Slot)), b.Tasks.Select(t => (t.Id, t.Slot)));
        var next = b.Start("w", null);
        Assert.Equal(0, next!.Slot);
        var original = a.Start("w", null);
        Assert.Equal(original!.Id, next.Id);
    }

    [Fact]
    public void A_blocked_console_line_survives_a_load()
    {
        const string source = "func main { }";
        var said = new List<string>();
        var a = Engine(source, said);
        var (ok, _) = a.Execute("sleep 2\nsay(\"typed\")");
        Assert.True(ok);
        var b = Copy(a, source, said);
        Run(b, 0, 5);
        Assert.Equal(new[] { "typed" }, said);
    }

    [Fact]
    public void A_function_the_scripts_no_longer_have_refuses_the_snapshot()
    {
        var said = new List<string>();
        var a = Engine("func main { sleep 9; }", said);
        a.Start("main");
        var written = new ListVisitor();
        a.VisitState(written);
        var b = Engine("func other { }", said);
        Assert.Throws<SnapshotException>(() => b.VisitState(new ListVisitor(written)));
    }

    [Fact]
    public void Variables_load_without_raising_their_change_event()
    {
        var variables = new EngineVariables();
        variables.Define("fog", BslValue.Of(1f));
        variables.TrySet("fog", BslValue.Of(2f), out _);
        var written = new ListVisitor();
        variables.VisitState(written);
        var fresh = new EngineVariables();
        fresh.Define("fog", BslValue.Of(1f));
        int raised = 0;
        fresh.Changed += (_, _) => raised++;
        fresh.VisitState(new ListVisitor(written));
        Assert.Equal(2f, fresh["fog"].Float);
        Assert.Equal(0, raised);
    }

    /// <summary>The state of a script asleep in <c>main</c>, as plain values: [10] slot, [11] state, [17] frame count, [26] cursor position, [27] cursor from else.</summary>
    private static (ListVisitor Written, List<object?> Values) Sleeper()
    {
        var a = Engine("func main { sleep 9; }", new List<string>());
        a.Start("main");
        var written = new ListVisitor();
        a.VisitState(written);
        var values = (List<object?>)written.Values;
        Assert.Equal(0, values[10]);
        Assert.Equal((int)ScriptTaskState.Sleeping, values[11]);
        Assert.Equal(1, values[17]);
        Assert.Equal(1, values[26]);
        return (written, values);
    }

    [Theory]
    [InlineData(10, 3)]                                 // a slot the task does not sit in
    [InlineData(11, 99)]                                // a state that does not exist
    [InlineData(11, (int)ScriptTaskState.Stalled)]      // stalled with nothing to call
    [InlineData(17, ScriptEngine.MaxCallDepth + 1)]     // more frames than a task can have
    [InlineData(26, 5)]                                 // a cursor past its statements
    [InlineData(26, -1)]                                // a cursor before them
    public void A_corrupt_task_refuses_the_snapshot_and_nothing_else(int index, int value)
    {
        var (written, values) = Sleeper();
        values[index] = value;
        var b = Engine("func main { sleep 9; }", new List<string>());
        Assert.Throws<SnapshotException>(() => b.VisitState(new ListVisitor(written)));
    }

    [Fact]
    public void A_cursor_claiming_to_come_from_an_else_refuses_the_snapshot()
    {
        var (written, values) = Sleeper();
        values[27] = true;
        var b = Engine("func main { sleep 9; }", new List<string>());
        Assert.Throws<SnapshotException>(() => b.VisitState(new ListVisitor(written)));
    }
}
