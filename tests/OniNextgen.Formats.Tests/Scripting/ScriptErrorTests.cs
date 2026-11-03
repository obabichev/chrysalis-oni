using OniNextgen.Scripting;

namespace OniNextgen.Formats.Tests.Scripting;

/// <summary>R-BslErrors in tasks: an error logs file, function and line and ends only its own task (docs/formats/bsl.md §5.6).</summary>
public class ScriptErrorTests
{
    private static TestScripts Scripts(string bsl)
    {
        var s = new TestScripts();
        s.Commands.Register("say", "*", c =>
        {
            s.Calls.Add($"{s.Engine.Now} {string.Join(" ", c.Args.Select(a => a.Text))}");
            return CommandResult.Done();
        });
        s.Commands.Register("wait_here", "", _ => CommandResult.Stall);
        return s.Load(bsl);
    }

    private static void Tick(TestScripts s, int tick)
    {
        s.Engine.Now = tick;
        s.Engine.Step();
    }

    [Fact]
    public void An_error_in_one_slot_does_not_stop_the_later_slots_that_tick()
    {
        var s = Scripts("func bad\n{\nsleep 1\nif (\"x\") { }\nsay never\n}\nfunc good\n{\nsleep 1\nsay good\n}");
        var bad = s.Engine.Start("bad");
        var good = s.Engine.Start("good");
        Assert.Equal((0, 1), (bad!.Slot, good!.Slot));
        Tick(s, 1);
        Assert.Equal(new[] { "1 good" }, s.Calls);
        Assert.Equal(ScriptTaskState.Failed, bad.State);
        Assert.Equal("string \"x\" is not a condition", bad.Error);
        var error = Assert.Single(s.Errors);
        Assert.Equal((new SourcePos("f0.bsl", 4), "bad"), (error.Pos, error.Function));
        Assert.Empty(s.Engine.Tasks);
    }

    [Fact]
    public void An_assignment_error_is_printed_and_the_task_goes_on_with_the_next_statement()
    {
        // bsl.md §5.6: assigning to a command name (lab's and compound's outro: ai2_allpassive = 1), an undeclared or
        // read-only name, or a value of the wrong type only prints an error in the original; nothing is assigned.
        var s = Scripts("var int n = 4;\nfunc outro\n{\nsay start\nsay = 1\nundeclared = 1\nn = \"text\"\nsave_point = 3\nsleep 1\nsay(n)\n}");
        s.Variables.Define("save_point", BslValue.Of(0), readOnly: true);
        var task = s.Engine.Start("outro");
        Tick(s, 1);
        Assert.Equal(new[] { "0 start", "1 4" }, s.Calls);
        Assert.Equal(ScriptTaskState.Finished, task!.State);
        Assert.Equal(new[] { 5, 6, 7, 8 }, s.Errors.Select(e => e.Pos.Line));
        Assert.All(s.Errors, e => Assert.Equal("outro", e.Function));
        Assert.Equal(BslValue.Of(0), s.Variables["save_point"]);
    }

    [Fact]
    public void Forking_a_missing_function_is_an_error_that_ends_the_parent()
    {
        var s = Scripts("func main\n{\nsay before\nfork nobody\nsay after\n}");
        Assert.Null(s.Engine.RunMain());
        Assert.Equal(new[] { "0 before" }, s.Calls);
        var error = Assert.Single(s.Errors);
        Assert.Equal(("fork: no script function 'nobody'", 4, "main"), (error.Message, error.Pos.Line, error.Function));
    }

    [Fact]
    public void A_failing_child_does_not_stop_its_parent()
    {
        var s = Scripts("func child\n{\nsay child\nfork nobody\n}\nfunc main\n{\nfork child\nsay parent\n}");
        s.Engine.RunMain();
        Assert.Equal(new[] { "0 child", "0 parent" }, s.Calls);
        Assert.Equal("child", Assert.Single(s.Errors).Function);
    }

    [Fact]
    public void Starting_a_missing_function_is_an_error()
    {
        var s = Scripts("func f\n{\n}");
        Assert.Null(s.Engine.Start("t77", "char_0", "trigger"));
        Assert.Null(s.Engine.RunMain());
        Assert.Equal(new[] { "no script function 't77' (trigger)", "no script function 'main' (main)" }, s.Errors.Select(e => e.Message));
    }

    [Fact]
    public void An_error_deep_in_a_call_chain_names_the_innermost_function_and_ends_the_whole_task()
    {
        var s = Scripts("func inner\n{\nsleep 2\nsay inner\nif (\"x\") { }\n}\nfunc outer\n{\ninner\nsay outer\n}");
        var task = s.Engine.Start("outer");
        Assert.Equal(new[] { "outer", "inner" }, task!.CallStack);
        Assert.Equal(new SourcePos("f0.bsl", 3), task.Pos);
        Tick(s, 2);
        Assert.Equal(new[] { "2 inner" }, s.Calls);
        var error = Assert.Single(s.Errors);
        Assert.Equal(("inner", 5), (error.Function, error.Pos.Line));
        Assert.Empty(task.CallStack);
    }

    [Fact]
    public void Waiting_inside_an_expression_fails_the_task()
    {
        var s = Scripts("func int v()\n{\nwait_here\nreturn 1;\n}\nfunc f\n{\nvar int x = v();\nsay never\n}\nfunc g\n{\nsay(wait_here())\n}");
        Assert.Null(s.Engine.Start("f"));
        Assert.Null(s.Engine.Start("g"));
        Assert.Empty(s.Calls);
        Assert.Equal(new[] { "'v' cannot wait inside an expression", "'wait_here' cannot wait inside an expression" },
            s.Errors.Select(e => e.Message));
    }

    [Fact]
    public void Iterate_fails_when_it_runs_and_only_then()
    {
        var s = Scripts("func f(int n)\n{\nif (n)\n{\niterate over chars using c { }\n}\nsay done\n}");
        s.Engine.Execute("f(0)");
        s.Engine.Execute("f(1)");
        Assert.Equal(new[] { "0 done" }, s.Calls);
        Assert.Contains("iterate", Assert.Single(s.Errors).Message);
    }

    [Fact]
    public void A_command_that_reports_an_error_on_its_retry_lets_the_task_continue()
    {
        int calls = 0;
        var s = Scripts("func f\n{\nflaky\nsay never\n}\nfunc g\n{\nsleep 1\nsay g\n}");
        s.Commands.Register("flaky", "", c =>
        {
            if (++calls < 2) return CommandResult.Stall;
            c.Error("gave up");
            return CommandResult.Done();
        });
        var f = s.Engine.Start("f");
        s.Engine.Start("g");
        Tick(s, 1);
        Assert.Equal(new[] { "1 never", "1 g" }, s.Calls);
        Assert.Equal(("flaky: gave up", "f"), (Assert.Single(s.Errors).Message, s.Errors.Single().Function));
        Assert.Equal(ScriptTaskState.Finished, f!.State);
    }

    [Fact]
    public void A_command_handler_that_throws_ends_only_its_task_with_a_script_error_naming_the_command()
    {
        int calls = 0;
        var s = Scripts("func f\n{\nsay f\nboom\nsay never\n}\nfunc g\n{\nsleep 1\nboom_later\nsay never\n}\n"
            + "func h\n{\nsleep 1\nsay h\n}\nfunc main\n{\nfork f\nfork g\nfork h\nsay main\n}");
        s.Commands.Register("boom", "", _ => throw new InvalidOperationException("handler bug"));
        s.Commands.Register("boom_later", "", _ => ++calls < 2 ? CommandResult.Stall : throw new KeyNotFoundException("gone"));
        s.Engine.RunMain();
        Assert.Equal(new[] { "0 f", "0 main" }, s.Calls);
        Tick(s, 1);
        Tick(s, 2);
        Assert.Equal(new[] { "0 f", "0 main", "1 h" }, s.Calls);
        Assert.Equal(new[] { ("boom: internal error InvalidOperationException: handler bug", "f", 4),
                ("boom_later: internal error KeyNotFoundException: gone", "g", 10) },
            s.Errors.Select(e => (e.Message, e.Function!, e.Pos.Line)));
        Assert.Empty(s.Engine.Tasks);
    }
}

