using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;

namespace OniNextgen.Formats.Tests.Scripting;

/// <summary>Calls, arguments, names, lone names, errors and loading (docs/formats/bsl.md §1, §3.3, §4, §10, §14).</summary>
public class ScriptEngineTests
{
    private static TestScripts Run(string body, string globals = "", Action<TestScripts>? setup = null)
    {
        var s = new TestScripts();
        setup?.Invoke(s);
        s.Load($"{globals}\nfunc f\n{{\n{body}\n}}");
        s.Engine.CallNow("f");
        return s;
    }

    [Fact]
    public void Old_style_arguments_are_never_looked_up_but_new_style_ones_are()
    {
        var s = Run("dprint rating\ndprint(rating)\ndprint(label)\ndprint done", "var int rating = 3;\nvar string label = \"x\";");
        Assert.Equal(new[] { "dprint rating", "dprint x", "dprint done" }, s.Calls);
        Assert.Contains("argument mismatch", Assert.Single(s.Errors).Message);
    }

    [Fact]
    public void An_unknown_name_in_an_expression_passes_its_spelling()
    {
        var s = Run("trigvolume_enable(intro_enemies_tv, 0)", setup: t => t.Record("trigvolume_enable", "name:string enable:int{0 | 1}"));
        Assert.Equal(new[] { "trigvolume_enable intro_enemies_tv 0" }, s.Calls);
    }

    [Fact]
    public void Commands_fill_drop_and_promote_arguments()
    {
        var s = Run("fade_in\ncm_interpolate KonCam01\ngs_farclipplane_set 5000\nai2_dopath A patrol_1 1\nai2_tripalarm konoko 1\ndprint done",
            setup: t => t.Record("fade_in", "ticks:int").Record("cm_interpolate", "cam_name:string num_frames:int")
                .Record("gs_farclipplane_set", "plane:float").Record("ai2_dopath", "[ai_name:string | script_id:int] path_name:string")
                .Record("ai2_tripalarm", "alarm_id:int [ai_name:string | script_id:int]"));
        Assert.Equal(new[] { "fade_in 0", "cm_interpolate KonCam01 0", "gs_farclipplane_set 5000", "ai2_dopath A patrol_1", "dprint done" }, s.Calls);
        Assert.Contains("ai2_tripalarm", Assert.Single(s.Errors).Message);
    }

    [Fact]
    public void A_handler_sees_promoted_values()
    {
        BslValue seen = default;
        var s = new TestScripts();
        s.Commands.Register("gs_farclipplane_set", "plane:float", c =>
        {
            seen = c.Args[0];
            return CommandResult.Done();
        });
        s.Load("func f\n{\ngs_farclipplane_set 5000\n}").Engine.CallNow("f");
        Assert.Equal(BslValue.Of(5000f), seen);
    }

    [Fact]
    public void Script_functions_fill_missing_parameters_and_drop_extra_ones()
    {
        var s = Run("level_start\ntwo a\ntwo(\"x\", 2, 3)\nnum \"x\"\ndprint done", "func level_start(string ai_name)\n{\ndprint(ai_name)\ndprint end\n}\n" +
            "func two(string a, int n)\n{\ndprint(a)\n}\nfunc num(int n) { }");
        Assert.Equal(new[] { "dprint ", "dprint end", "dprint a", "dprint x", "dprint done" }, s.Calls);
        Assert.Contains("argument mismatch calling 'num'", Assert.Single(s.Errors).Message);
    }

    [Fact]
    public void Lone_names_are_silent_no_ops_logged_once()
    {
        var s = Run("sound_dialog_play_pause\nsleep7\nrating\nsound_dialog_play_pause\ndprint_disable_obj_trig_1_active\ndprint done", "var int rating = 1;");
        Assert.Equal(new[] { "dprint done" }, s.Calls);
        Assert.Empty(s.Errors);
        Assert.Empty(s.Log.UnknownCommands);
        Assert.Equal(new[] { "dprint_disable_obj_trig_1_active", "rating", "sleep7", "sound_dialog_play_pause" }, s.Log.LoneNames.Order(StringComparer.Ordinal));
        Assert.Equal(4, s.Log.Diagnostics.Count(d => d.Severity == BslSeverity.Debug));
    }

    [Fact]
    public void A_lone_name_with_arguments_is_an_error_that_ends_the_task()
    {
        var s = Run("no_such_command 1 2\ndprint after");
        Assert.Empty(s.Calls);
        var error = Assert.Single(s.Errors);
        Assert.Equal(new SourcePos("f0.bsl", 4), error.Pos);
        Assert.Equal("f", error.Function);
    }

    [Fact]
    public void Names_are_case_sensitive()
    {
        var s = Run("outro\ndprint done", "func Outro()\n{\ndprint outro_ran\n}");
        Assert.Equal(new[] { "dprint done" }, s.Calls);
        Assert.Contains("outro", s.Log.LoneNames);
    }

    [Fact]
    public void An_unknown_new_style_command_warns_once_and_gives_no_value()
    {
        var s = Run("mystery(1)\nmystery(2)\ndprint done");
        Assert.Equal(new[] { "dprint done" }, s.Calls);
        Assert.Equal(2, s.Log.UnknownCommands["mystery"]);
        Assert.Single(s.Log.Diagnostics, d => d.Severity == BslSeverity.Warning);
    }

    [Fact]
    public void Stubs_warn_once_and_return_their_default_until_a_system_registers_the_command()
    {
        var s = new TestScripts();
        s.Commands.Stub("chr_has_lsi", "[ai_name:string | script_id:int]", BslType.Bool);
        s.Commands.Stub("cm_jello");
        s.Commands.Alias("playback", "chr_playback");
        s.Commands.Stub("chr_playback");
        s.Load("func bool f()\n{\ncm_jello 1\ncm_jello 0\nplayback A film\nreturn chr_has_lsi(0);\n}");
        Assert.Equal(BslValue.Of(false), s.Engine.CallNow("f"));
        Assert.Equal(2, s.Log.StubsUsed["cm_jello"]);
        Assert.Equal(1, s.Log.StubsUsed["chr_playback"]);
        Assert.Equal(3, s.Log.Diagnostics.Count(d => d.Severity == BslSeverity.Warning));
        s.Record("chr_playback", "[ai_name:string | script_id:int] film_name:string");
        Assert.Equal(CommandKind.Implemented, s.Commands.Find("playback")!.Kind);
        s.Engine.CallNow("f");
        Assert.Contains("chr_playback A film", s.Calls);
        Assert.Throws<InvalidOperationException>(() => s.Record("chr_playback", ""));
        Assert.True(s.Commands.Contains("playback"));
        Assert.Contains("playback", s.Commands.Names);
    }

    [Fact]
    public void Handlers_warn_once_report_missing_objects_and_errors_that_do_not_end_the_task()
    {
        var s = new TestScripts();
        s.Commands.Register("door_lock", "door_id:int", c =>
        {
            c.Warn("doors are not simulated");
            if (c.Int(0) > 10) c.Missing("door", c.Str(0));
            if (c.Int(0) < 0) c.Error("negative id");
            return CommandResult.Done();
        });
        s.Load("func f\n{\ndoor_lock 1\ndoor_lock 16\ndoor_lock 16\ndoor_lock -1\ndprint done\n}").Engine.CallNow("f");
        Assert.Equal(new[] { "dprint done" }, s.Calls);
        Assert.Equal(2, s.Log.MissingObjects["door 16"]);
        var error = Assert.Single(s.Errors);
        Assert.Equal(("door_lock: negative id", 6, "f"), (error.Message, error.Pos.Line, error.Function));
        Assert.Equal(2, s.Log.Diagnostics.Count(d => d.Severity == BslSeverity.Warning));
    }

    [Fact]
    public void Context_arguments_convert_like_the_engine()
    {
        var context = new List<(int, float, string, bool)>();
        var s = new TestScripts();
        s.Commands.Register("probe", "*", c =>
        {
            for (int i = 0; i < c.Args.Count; i++) context.Add((c.Int(i), c.Float(i), c.Str(i), c.Bool(i)));
            Assert.False(c.Has(c.Args.Count));
            return CommandResult.Done();
        });
        s.Load("func f\n{\nprobe(\"12abc\", char_0, 2.5, true, -3)\n}").Engine.CallNow("f");
        Assert.Equal(new[] { (12, 12f, "12abc", true), (0, 0f, "char_0", true), (2, 2.5f, "2.5", true), (1, 1f, "true", true), (-3, -3f, "-3", true) },
            context);
    }

    [Fact]
    public void Calls_deeper_than_16_frames_fail()
    {
        string chain = string.Concat(Enumerable.Range(1, 17).Select(i => $"func c{i}\n{{\ndprint c{i}\n{(i < 17 ? $"c{i + 1}" : "")}\n}}\n"));
        var s = new TestScripts().Load(chain);
        s.Engine.CallNow("c1");
        Assert.Equal(16, s.Calls.Count);
        Assert.Contains("call depth", Assert.Single(s.Errors).Message);
        Assert.Equal("c16", s.Errors.Single().Function);
    }

    [Fact]
    public void Globals_are_initialised_in_file_order()
    {
        var s = new TestScripts().Record("difficulty", "", BslType.Int, BslValue.Of(2))
            .Load("var int a = 1;\nvar int d = difficulty();", "var int b = a + d;\nvar float c;");
        Assert.True(s.Engine.TryGetGlobal("b", out var b));
        Assert.Equal(BslValue.Of(3), b);
        Assert.True(s.Engine.TryGetGlobal("c", out var c));
        Assert.Equal(BslValue.Of(0f), c);
        Assert.False(s.Engine.TryGetGlobal("e", out _));
    }

    [Fact]
    public void A_second_definition_is_a_load_error_and_the_first_one_stays()
    {
        var s = new TestScripts().Load("func f() { dprint(\"first\"); }\nvar int g;", "func f() { dprint(\"second\"); }\nvar int g = 2;");
        Assert.Equal(2, s.Errors.Count());
        Assert.Equal(new SourcePos("f1.bsl", 1), s.Errors.First().Pos);
        s.Engine.CallNow("f");
        Assert.Equal(new[] { "dprint first" }, s.Calls);
        Assert.True(s.Engine.HasFunction("f"));
        Assert.Equal("f0.bsl", s.Engine.Function("f")!.Pos.File);
    }

    [Fact]
    public void Calling_now_cannot_wait()
    {
        var s = new TestScripts();
        s.Commands.Register("cm_wait", "", _ => CommandResult.Stall);
        s.Load("func a\n{\nsleep 5\n}\nfunc b\n{\ncm_wait\n}\nfunc c() { var int x = d(); }\nfunc int d() { cm_wait(); return 1; }");
        s.Engine.CallNow("a");
        s.Engine.CallNow("b");
        s.Engine.CallNow("c");
        Assert.Equal(BslValue.Void, s.Engine.CallNow("missing"));
        Assert.Equal(4, s.Errors.Count());
        Assert.Contains("no script function 'missing'", s.Errors.Last().Message);
    }

    [Fact]
    public void Iterate_fails_at_run_time()
    {
        var s = new TestScripts().Load("func f\n{\niterate over a using b { }\n}");
        s.Engine.CallNow("f");
        Assert.Contains("iterate", Assert.Single(s.Errors).Message);
    }

    [Fact]
    public void The_log_echoes_every_line_and_traces_only_when_asked()
    {
        var lines = new List<string>();
        var s = new TestScripts();
        s.Log.Output = lines.Add;
        s.Load("func f\n{\ndprint a\nnope 1\n}");
        s.Engine.CallNow("f");
        s.Log.Tracing = true;
        s.Engine.CallNow("f");
        Assert.Equal(new[]
        {
            "error f0.bsl:4 (f): 'nope' is not a script function or command",
            "trace f0.bsl:3 dprint(\"a\")",
            "error f0.bsl:4 (f): 'nope' is not a script function or command",
            "trace fail task 2 f",
        }, lines);
        Assert.Equal(2, s.Log.Errors);
    }

    [Fact]
    public void The_script_folder_is_found_case_insensitively_and_a_failing_file_is_skipped_alone()
    {
        using var dir = new TempDir();
        dir.Write("IGMD/tctf_ii/b_main.bsl", "func main\n{\nlevel_start\n}\n"u8.ToArray());
        dir.Write("IGMD/tctf_ii/A_bad.bsl", "func broken\n{\nx = 1 *\n}\n"u8.ToArray());
        dir.Write("IGMD/tctf_ii/c_more.BSL", "func level_start() { }\nvar int n = 1;"u8.ToArray());
        dir.Write("IGMD/tctf_ii/notes.txt", "func x"u8.ToArray());
        string? folder = ScriptFolder.Find(dir.Path, "tctf_II");
        Assert.Equal(Path.Combine(dir.Path, "IGMD", "tctf_ii"), folder);
        Assert.Null(ScriptFolder.Find(dir.Path, "manplant"));
        Assert.Null(ScriptFolder.Find(Path.Combine(dir.Path, "nowhere"), "tctf_II"));
        var load = ScriptFolder.Load(folder!);
        Assert.Equal(new[] { "tctf_ii/b_main.bsl", "tctf_ii/c_more.BSL" }, load.Files.Select(f => f.Path));
        var error = Assert.Single(load.Diagnostics);
        Assert.Equal(new SourcePos("tctf_ii/A_bad.bsl", 3), error.Pos);
    }
}
