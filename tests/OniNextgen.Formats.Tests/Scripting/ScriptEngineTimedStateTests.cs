using OniNextgen.Formats.Tests.Saves.State;
using OniNextgen.Scripting;

namespace OniNextgen.Formats.Tests.Scripting;

/// <summary>Mid-level saves plan Task 4: scheduled calls, forks, delays, stalls and a console task resume on the same ticks, and a load runs and announces nothing.</summary>
public class ScriptEngineTimedStateTests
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

    private sealed class Rig
    {
        public int Tick;
        public readonly List<string> Said;
        public readonly ScriptEngine E;
        public readonly List<string> Entered = new();
        public readonly Log L = new();
        public int Holds;
        public readonly EngineVariables Variables;

        public Rig(string source, List<string> said)
        {
            Said = said;
            var commands = new CommandRegistry();
            commands.Register("say", "[x:string | x:int | x:float]", c => { Said.Add($"{Tick}:{c.Args[0].Text}"); return CommandResult.Done(); });
            commands.Register("hold", "x:int", c => { Holds++; return Tick >= c.Args[0].Int ? CommandResult.Done() : CommandResult.Stall; });
            commands.Register("delay", "x:int", c => CommandResult.Delay(c.Args[0].Int));
            var variables = new EngineVariables();
            variables.Define("fog", BslValue.Of(1));
            var parsed = BslParser.Parse(source, "t.bsl");
            Assert.True(parsed.File is not null, string.Join("; ", parsed.Diagnostics));
            Variables = variables;
            E = new ScriptEngine(commands, variables, L);
            E.Load(new[] { parsed.File! });
            E.FunctionEntered += n => Entered.Add(n);
        }

        public void Run(int from, int to)
        {
            for (int t = from; t < to; t++)
            {
                Tick = t;
                E.Now = t;
                E.Step();
            }
        }
    }

    private const string Source = """
        var int g = 2;
        func worker(string who, int n) { var int k = n; sleep 2; say(who); k = k + 1; delay(3); say(k); g = g + k; hold(25); say(g); }
        func tick(string who) { say(who); }
        func chain(int n) { sleep 1; say(n); if (n > 0) { fork chain(n - 1); } else if (n eq 0) { sleep 2; say("zero"); } else say("neg"); }
        func deep(int n) { if (n > 0) { sleep 1; deep(n - 1); say(n); } else { hold(12); } }
        func main
        {
            schedule tick("once") at 7;
            schedule tick("rep") repeat 3 every 4;
            schedule tick("forever") repeat 0 every 9;
            fork worker("w1", 1);
            fork worker("w2", 10);
            fork chain(3);
            deep(4);
            { { if (g eq 0) say("g0"); else { { sleep 3; say(g); } } } }
            fog = 7;
            sleep 1;
            say(fog);
        }
        """;

    private static Rig Started(List<string> said)
    {
        var r = new Rig(Source, said);
        r.E.Start("main");
        r.E.Execute("sleep 4\nsay(\"typed\")");
        return r;
    }

    private static List<string> Baseline()
    {
        var said = new List<string>();
        Started(said).Run(0, 60);
        return said;
    }

    private static Rig Move(Rig a, List<string> said)
    {
        var written = new ListVisitor();
        a.E.VisitState(written);
        a.Variables.VisitState(written);
        var b = new Rig(Source, said);
        int changed = 0;
        b.Variables.Changed += (_, _) => changed++;
        int holds = b.Holds, entered = b.Entered.Count, logged = b.L.Lines.Count, count = said.Count;
        var read = new ListVisitor(written);
        b.E.VisitState(read);
        b.Variables.VisitState(read);
        Assert.Equal(entered, b.Entered.Count);
        Assert.Equal(holds, b.Holds);
        Assert.Equal(logged, b.L.Lines.Count);
        Assert.Equal(count, said.Count);
        Assert.Equal(0, changed);
        return b;
    }

    /// <summary>Guards the scenario itself: the scheduled calls, the forks, the delay and the console task all say something.</summary>
    [Fact]
    public void The_scenario_exercises_schedules_forks_delays_and_the_console()
    {
        var text = string.Join(" ", Baseline());
        foreach (var part in new[] { ":once", ":rep", ":forever", ":w1", ":w2", ":zero", ":typed" })
            Assert.Contains(part, text);
    }

    [Fact]
    public void Every_tick_same_lines_same_ticks()
    {
        var baseline = Baseline();
        for (int at = 0; at <= 45; at++)
        {
            var said = new List<string>();
            var a = Started(said);
            a.Run(0, at);
            var b = Move(a, said);
            b.Run(at, 60);
            Assert.Equal(baseline, said);
        }
    }

    [Fact]
    public void Saved_twice_same_lines_same_ticks()
    {
        var baseline = Baseline();
        for (int at = 0; at <= 30; at++)
        {
            var said = new List<string>();
            var a = Started(said);
            a.Run(0, at);
            var b = Move(a, said);
            b.Run(at, at + 3);
            var c = Move(b, said);
            c.Run(at + 3, 60);
            Assert.Equal(baseline, said);
        }
    }

    [Fact]
    public void Resave_gives_equal_values_with_a_console_task()
    {
        var said = new List<string>();
        var a = Started(said);
        a.Run(0, 3);
        var w1 = new ListVisitor();
        a.E.VisitState(w1);
        var b = new Rig(Source, said);
        b.E.VisitState(new ListVisitor(w1));
        var w2 = new ListVisitor();
        b.E.VisitState(w2);
        Assert.Equal(w1.Values, w2.Values);
    }
}
