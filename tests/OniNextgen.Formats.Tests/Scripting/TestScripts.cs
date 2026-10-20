using OniNextgen.Scripting;

namespace OniNextgen.Formats.Tests.Scripting;

/// <summary>An interpreter over synthetic BSL with recording commands (every call is written to <see cref="Calls"/>).</summary>
internal sealed class TestScripts
{
    public TestScripts()
    {
        Engine = new ScriptEngine(Commands, Variables, Log);
        Record("dprint", "astring:string");
    }

    public CommandRegistry Commands { get; } = new();
    public EngineVariables Variables { get; } = new();
    public ScriptLog Log { get; } = new();
    public ScriptEngine Engine { get; }

    /// <summary>One line per command call: the name and the matched arguments' text.</summary>
    public List<string> Calls { get; } = new();

    /// <summary>Registers a command that records its call and returns <paramref name="value"/> (or its type's default).</summary>
    public TestScripts Record(string name, string signature, BslType returns = BslType.Void, BslValue? value = null)
    {
        Commands.Register(name, signature, c =>
        {
            Calls.Add(string.Join(" ", new[] { c.Name }.Concat(c.Args.Select(a => a.Text))));
            return CommandResult.Done(value);
        }, returns);
        return this;
    }

    /// <summary>Parses and loads the texts as files <c>f0.bsl</c>, <c>f1.bsl</c>, …; any parse error fails the test.</summary>
    public TestScripts Load(params string[] texts)
    {
        var files = texts.Select((t, i) =>
        {
            var result = BslParser.Parse(t, $"f{i}.bsl");
            Assert.True(result.File is not null, string.Join("; ", result.Diagnostics));
            return result.File!;
        }).ToArray();
        Engine.Load(files);
        return this;
    }

    public IEnumerable<BslDiagnostic> Errors => Log.Diagnostics.Where(d => d.Severity == BslSeverity.Error);
}
