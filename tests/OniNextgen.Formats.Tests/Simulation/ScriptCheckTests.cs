using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The script check (spec §1 Done-when 2): its pass rules and its report line.</summary>
public class ScriptCheckTests
{
    private static (LevelWorld World, ScriptCheck Check) Run(string script, int number = 1, int ticks = 10,
        IReadOnlySet<string>? allowed = null, bool strict = false, bool modLevel = false)
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { script }, number: number), new LevelWorldOptions { AutoDismissModals = true });
        var check = new ScriptCheck(world, ticks, allowed, strict, modLevel);
        world.Start();
        while (!check.Done)
        {
            world.Step();
            check.Record();
        }
        return (world, check);
    }

    [Fact]
    public void A_clean_run_passes_and_reports_its_line()
    {
        var (world, check) = Run("func void main(void) { sleep 5; dprint(\"x\"); sleep 100; }");
        Assert.True(check.Passed);
        Assert.Empty(check.Failures);
        Assert.Equal(10, world.Tick);
        Assert.Equal(
            $"script level 1 vanilla: ticks=10 tasks=1 errors=0 known=0 unknown=0 stubs=- missing=0 lone=0 hash={world.StateHash():x16}",
            check.Line);
    }

    [Fact]
    public void It_is_done_after_its_ticks_and_not_before()
    {
        var world = LevelWorlds.Box("func void main(void) { }");
        var check = new ScriptCheck(world, 3, null, false, false);
        world.Start();
        for (int i = 0; i < 2; i++)
        {
            world.Step();
            check.Record();
        }
        Assert.False(check.Done);
        Assert.False(check.Passed);
        world.Step();
        check.Record();
        Assert.True(check.Done);
        Assert.True(check.Passed);
    }

    [Fact]
    public void Interpreter_errors_fail_every_level_but_a_mod()
    {
        const string script = "var int n = 0;\nfunc void main(void) { n = \"text\"; }";
        foreach (int level in new[] { 1, 2, 9 })
        {
            var (_, check) = Run(script, level);
            Assert.False(check.Passed);
            Assert.Equal(new[] { "1 interpreter error(s)" }, check.Failures);
            Assert.Contains("errors=1", check.Line);
        }
        Assert.True(Run(script, 12, modLevel: true).Check.Passed);
    }

    [Fact]
    public void The_datas_own_assignment_errors_are_known_not_failed()
    {
        var (world, check) = Run("func void main(void) { end_counter = 0; }\nfunc void other(void) { ai2_allpassive = 1; }", 14);
        world.Scripts.Start("other");
        Assert.Equal(2, world.Log.Errors);
        Assert.True(check.Passed);
        Assert.Contains("errors=0 known=2", check.Line);
        Assert.True(ScriptCheck.IsModLevel(Formats.Container.DataEdition.AnniversaryEdition, 12));
        Assert.True(ScriptCheck.IsModLevel(Formats.Container.DataEdition.AnniversaryEdition, 14));
        Assert.False(ScriptCheck.IsModLevel(Formats.Container.DataEdition.Vanilla, 14));
        Assert.False(ScriptCheck.IsModLevel(Formats.Container.DataEdition.AnniversaryEdition, 12, storyRestored: true));
    }

    [Fact]
    public void Unknown_commands_fail_levels_1_and_2_only()
    {
        const string script = "func void main(void) { no_such_command(1); }";
        Assert.Equal(new[] { "unknown commands: no_such_command" }, Run(script, 1).Check.Failures);
        Assert.Equal(new[] { "unknown commands: no_such_command" }, Run(script, 2).Check.Failures);
        var other = Run(script, 3).Check;
        Assert.True(other.Passed);
        Assert.Contains("unknown=1", other.Line);
    }

    [Fact]
    public void Stubs_outside_the_allow_list_fail_levels_1_and_2_only_when_strict()
    {
        const string script = "func void main(void) { cm_jello 1\nobj_force_draw konoko\n}";
        var allowed = new HashSet<string> { "cm_jello" };
        var strict = Run(script, 1, allowed: allowed, strict: true).Check;
        Assert.Equal(new[] { "stubs outside the allow-list: obj_force_draw" }, strict.Failures);
        Assert.Contains("stubs=cm_jello,obj_force_draw", strict.Line);
        Assert.True(Run(script, 1, allowed: allowed).Check.Passed);
        Assert.True(Run(script, 4, allowed: allowed, strict: true).Check.Passed);
        Assert.True(Run(script, 2, allowed: new HashSet<string> { "cm_jello", "obj_force_draw" }, strict: true).Check.Passed);
    }

    [Fact]
    public void Missing_objects_and_lone_names_are_counted_not_failed()
    {
        var (world, check) = Run("func void main(void) { sleep7\nrating\n}");
        world.RunEvent("spawn_dummy2", null);
        Assert.True(check.Passed);
        Assert.Contains("missing=1 lone=2", check.Line);
    }
}
