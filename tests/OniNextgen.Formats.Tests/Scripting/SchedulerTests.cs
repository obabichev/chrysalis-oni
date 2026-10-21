using OniNextgen.Scripting;

namespace OniNextgen.Formats.Tests.Scripting;

/// <summary>R-BslTask, R-BslSleep, R-BslStall, R-BslFork, R-BslEvents and the scheduling oracles of docs/formats/bsl.md §14.</summary>
public class SchedulerTests
{
    /// <summary>
    /// Synthetic commands that record <c>"tick text"</c>: <c>say</c> (any arguments); <c>dlg name length</c>, a
    /// "start when free" dialogue line that waits for the previous line to end (R-BslStall); <c>film length</c>, which
    /// delays its task by the length (<c>playback_block</c>); <c>cam name frames</c> and <c>cam_block name frames</c>,
    /// a camera that stays busy until the camera phase of tick start + frames; <c>hold name</c>, which stalls until
    /// the test releases that name.
    /// </summary>
    private sealed class World
    {
        public readonly TestScripts S = new();
        public readonly HashSet<string> Released = new(StringComparer.Ordinal);
        public readonly List<(string Name, bool Retry, ScriptTask? Task)> Holds = new();
        private int _dialogueEnd, _cameraEnd = -1;

        public World(string bsl)
        {
            S.Commands.Register("say", "*", c => Say(string.Join(" ", c.Args.Select(a => a.Text))));
            S.Commands.Register("dlg", "name:string length:int", c =>
            {
                if (S.Engine.Now < _dialogueEnd) return CommandResult.Stall;
                _dialogueEnd = S.Engine.Now + c.Int(1);
                return Say("start " + c.Str(0));
            });
            S.Commands.Register("film", "length:int", c =>
            {
                Say("film");
                return CommandResult.Delay(c.Int(0));
            });
            CommandResult Camera(CommandContext c, bool block)
            {
                if (block && S.Engine.Now <= _cameraEnd) return CommandResult.Stall;
                _cameraEnd = S.Engine.Now + c.Int(1);
                return Say("cam " + c.Str(0));
            }
            S.Commands.Register("cam", "name:string frames:int", c => Camera(c, false));
            S.Commands.Register("cam_block", "name:string frames:int", c => Camera(c, true));
            S.Commands.Register("hold", "name:string", c =>
            {
                Holds.Add((c.Str(0), c.IsRetry, c.Task));
                return Released.Contains(c.Str(0)) ? Say("done " + c.Str(0)) : CommandResult.Stall;
            });
            S.Load(bsl);
        }

        public ScriptEngine Engine => S.Engine;
        public List<string> Lines => S.Calls;

        private CommandResult Say(string text)
        {
            S.Calls.Add($"{S.Engine.Now} {text}");
            return CommandResult.Done();
        }

        /// <summary>Runs the scheduler phases of ticks <paramref name="from"/> to <paramref name="to"/> inclusive.</summary>
        public void Ticks(int from, int to)
        {
            for (int t = from; t <= to; t++)
            {
                Engine.Now = t;
                Engine.Step();
            }
        }
    }

    [Fact]
    public void Sleep_1_in_tick_5_resumes_in_tick_6s_scheduler_phase()
    {
        var w = new World("func f\n{\nsay a\nsleep 1\nsay b\nsleep 0\nsay c\n}");
        w.Engine.Now = 5;
        var task = w.Engine.Start("f");
        Assert.NotNull(task);
        Assert.Equal((ScriptTaskState.Sleeping, 6), (task!.State, task.WakeTick));
        w.Ticks(5, 8);
        Assert.Equal(new[] { "5 a", "6 b", "7 c" }, w.Lines);
        Assert.Equal(ScriptTaskState.Finished, task.State);
        Assert.Empty(w.Engine.Tasks);
    }

    [Fact]
    public void Main_runs_before_tick_0_and_counts_its_sleeps_from_0()
    {
        var w = new World("func main\n{\nsay start\nsleep 10\nsay woke\n}");
        Assert.NotNull(w.Engine.RunMain());
        w.Ticks(0, 12);
        Assert.Equal(new[] { "0 start", "10 woke" }, w.Lines);
    }

    [Fact]
    public void A_forked_child_runs_until_it_blocks_before_the_parent_continues()
    {
        var w = new World("func child(string who)\n{\nsay(\"child\", who)\nsleep 5\nsay child again\n}\n" +
                          "func main\n{\nsay parent\nfork child me\nsay parent again\n}");
        Assert.Null(w.Engine.RunMain());
        Assert.Equal(new[] { "0 parent", "0 child me", "0 parent again" }, w.Lines);
        var child = Assert.Single(w.Engine.Tasks);
        Assert.Equal(("child", "fork", 0), (child.Function, child.Origin, child.Slot));
        w.Ticks(1, 5);
        Assert.Equal("5 child again", w.Lines[^1]);
    }

    [Fact]
    public void A_blocking_line_waits_for_the_previous_one_and_the_task_continues_when_it_starts()
    {
        var w = new World("func f\n{\ndlg a 100\ndlg b 50\nsay after\n}");
        var task = w.Engine.Start("f");
        Assert.Equal(ScriptTaskState.Stalled, task!.State);
        Assert.Equal("dlg b", task.StalledOn);
        w.Ticks(0, 160);
        Assert.Equal(new[] { "0 start a", "100 start b", "100 after" }, w.Lines);
    }

    [Fact]
    public void A_delaying_command_resumes_its_task_after_the_delay()
    {
        var w = new World("func f\n{\nfilm 240\nsay after\n}");
        w.Engine.Now = 3;
        var task = w.Engine.Start("f");
        Assert.Equal((ScriptTaskState.Delayed, 243), (task!.State, task.WakeTick));
        w.Ticks(3, 250);
        Assert.Equal(new[] { "3 film", "243 after" }, w.Lines);
    }

    [Fact]
    public void A_blocking_camera_move_after_a_zero_frame_cut_starts_the_next_tick()
    {
        var w = new World("func f\n{\ncam A 0\ncam_block B 300\nsay after\n}");
        w.Engine.Start("f");
        w.Ticks(0, 3);
        Assert.Equal(new[] { "0 cam A", "1 cam B", "1 after" }, w.Lines);
    }

    [Fact]
    public void A_stalled_command_is_called_again_with_the_same_arguments()
    {
        var w = new World("var string who = \"first\";\nfunc f\n{\nhold(who)\nsay after\n}");
        var task = w.Engine.Start("f");
        Assert.Equal((true, null), w.Engine.Execute("who = \"second\""));
        w.Ticks(0, 2);
        w.Released.Add("first");
        w.Ticks(3, 3);
        Assert.Equal(new[] { ("first", false), ("first", true), ("first", true), ("first", true), ("first", true) },
            w.Holds.Select(h => (h.Name, h.Retry)));
        Assert.All(w.Holds, h => Assert.Same(task, h.Task));
        Assert.Equal(new[] { "3 done first", "3 after" }, w.Lines);
    }

    [Fact]
    public void An_event_function_fired_again_while_its_previous_run_sleeps_runs_twice_independently()
    {
        var w = new World("var int fired = 0;\nvar int once = 0;\n" +
                          "func regen(string ai_name)\n{\nvar int mine = fired;\nfired = fired + 1\n" +
                          "if (once eq 0)\n{\nonce = 1\nsay first\n}\nsleep 10\nsay(ai_name, mine)\nhold(ai_name)\nsay(ai_name, mine, fired)\n}");
        var first = w.Engine.Start("regen", "dum_a", "die");
        w.Ticks(0, 0);
        var second = w.Engine.Start("regen", "dum_b", "die");
        Assert.Equal((0, 1), (first!.Slot, second!.Slot));
        w.Ticks(1, 10);
        Assert.Equal(new[] { "0 first", "10 dum_a 0", "10 dum_b 1" }, w.Lines);
        w.Released.Add("dum_b");
        w.Ticks(11, 12);
        w.Released.Add("dum_a");
        w.Ticks(13, 13);
        Assert.Equal(new[] { "0 first", "10 dum_a 0", "10 dum_b 1", "11 done dum_b", "11 dum_b 1 2", "13 done dum_a", "13 dum_a 0 2" }, w.Lines);
        Assert.True(w.Engine.TryGetGlobal("once", out var once));
        Assert.Equal(BslValue.Of(1), once);
        Assert.Empty(w.Engine.Tasks);
    }

    [Fact]
    public void Kept_tasks_take_the_lowest_free_slot_and_run_in_slot_order()
    {
        var w = new World("func s(int n)\n{\nsleep(n)\nsay(n)\nsleep 100\nsay(n)\n}\nfunc late\n{\nsleep 3\nsay late\n}");
        foreach (var n in new[] { 5, 2, 9 }) w.Engine.Execute($"s({n})");
        Assert.Equal(new[] { 0, 1, 2 }, w.Engine.Tasks.Select(t => t.Slot));
        w.Ticks(0, 102);
        Assert.Equal(new[] { 0, 2 }, w.Engine.Tasks.Select(t => t.Slot));
        var late = w.Engine.Start("late");
        Assert.Equal(1, late!.Slot);
        w.Ticks(103, 110);
        Assert.Equal(new[] { "2 2", "5 5", "9 9", "102 2", "105 5", "105 late", "109 9" }, w.Lines);
    }

    [Fact]
    public void Events_pass_one_name_that_parameterless_functions_drop()
    {
        var w = new World("func a(string who)\n{\nsay(who)\n}\nfunc b(void)\n{\nsay b\n}\nfunc c\n{\nsay c\n}\nfunc d(int n)\n{\nsay(n)\n}");
        Assert.Null(w.Engine.Start("a", "char_0", "trigger"));
        Assert.Null(w.Engine.Start("b", "none"));
        Assert.Null(w.Engine.Start("c", "none"));
        Assert.Null(w.Engine.Start("d", "none"));
        Assert.Equal(new[] { "0 char_0", "0 b", "0 c" }, w.Lines);
        Assert.Contains("argument mismatch calling 'd'", Assert.Single(w.S.Errors).Message);
    }

    [Fact]
    public void Resume_continues_a_stalled_task_at_once()
    {
        var w = new World("func f\n{\nhold page\nsay after\n}");
        w.Ticks(0, 6);
        w.Engine.Now = 7;
        var task = w.Engine.Start("f");
        w.Released.Add("page");
        w.Engine.Resume(task!);
        Assert.Equal(new[] { "7 done page", "7 after" }, w.Lines);
        Assert.Equal(ScriptTaskState.Finished, task!.State);
        Assert.Empty(w.Engine.Tasks);
        w.Engine.Resume(task);
        Assert.Equal(2, w.Lines.Count);
    }

    [Fact]
    public void More_than_32_live_tasks_warn_once()
    {
        var w = new World("func f\n{\nsleep 10\n}");
        for (int i = 0; i < 34; i++) w.Engine.Start("f");
        Assert.Equal(34, w.Engine.Tasks.Count);
        Assert.Single(w.S.Log.Diagnostics, d => d.Severity == BslSeverity.Warning && d.Message.Contains("32"));
        w.Ticks(1, 10);
        Assert.Empty(w.Engine.Tasks);
    }

    [Fact]
    public void Schedule_starts_a_call_later_or_repeatedly()
    {
        var w = new World("func f(string n)\n{\nsay(n)\n}\nfunc main\n{\nschedule f(once) at 5\nschedule f(rep) repeat 3 every 10\n}");
        w.Engine.RunMain();
        w.Ticks(0, 45);
        Assert.Equal(new[] { "5 once", "10 rep", "20 rep", "30 rep" }, w.Lines);
    }

    [Fact]
    public void A_console_line_runs_as_a_new_task()
    {
        var w = new World("var int g = 0;\nfunc f\n{\nsay f\n}");
        Assert.Equal((true, null), w.Engine.Execute("say(hi); f"));
        Assert.Equal((true, null), w.Engine.Execute("sleep 5; say later"));
        Assert.Single(w.Engine.Tasks);
        Assert.Equal("console", w.Engine.Tasks[0].Origin);
        var (ok, error) = w.Engine.Execute("say(");
        Assert.False(ok);
        Assert.Contains("expected", error);
        (ok, error) = w.Engine.Execute("nope 1");
        Assert.False(ok);
        Assert.Contains("'nope'", error);
        w.Ticks(0, 5);
        Assert.Equal(new[] { "0 hi", "0 f", "5 later" }, w.Lines);
    }

    [Fact]
    public void Clear_drops_every_task_and_scheduled_call()
    {
        var w = new World("func f\n{\nsleep 3\nsay late\n}\nfunc main\n{\nschedule f() at 2\nfork f\n}");
        w.Engine.RunMain();
        Assert.Single(w.Engine.Tasks);
        w.Engine.Clear();
        w.Ticks(0, 10);
        Assert.Empty(w.Lines);
        Assert.Empty(w.Engine.Tasks);
    }

    [Fact]
    public void Tracing_logs_task_starts_ends_and_command_calls()
    {
        var w = new World("func f\n{\nsay a\nsleep 1\n}");
        var lines = new List<string>();
        w.S.Log.Output = lines.Add;
        w.S.Log.Tracing = true;
        var task = w.Engine.Start("f", "none", "trigger");
        w.Ticks(1, 1);
        Assert.Equal(new[]
        {
            $"trace start task {task!.Id} f (trigger) none",
            "trace f0.bsl:3 say(\"a\")",
            $"trace end task {task.Id} f",
        }, lines);
    }
}
