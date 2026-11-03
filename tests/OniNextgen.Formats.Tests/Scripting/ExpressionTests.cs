using OniNextgen.Scripting;

namespace OniNextgen.Formats.Tests.Scripting;

/// <summary>R-BslNames, R-BslTypes, R-BslPrecedence, R-BslBranches (docs/formats/bsl.md §3.3–§3.5, §5.5).</summary>
public class ExpressionTests
{
    /// <summary>The value of <paramref name="expr"/> returned from a function of type <paramref name="type"/>.</summary>
    private static BslValue Value(string expr, string type = "int", string globals = "")
    {
        var s = new TestScripts().Load($"{globals}\nfunc {type} f() {{ return {expr}; }}");
        var value = s.Engine.CallNow("f");
        Assert.Empty(s.Errors);
        return value;
    }

    private static BslDiagnostic Error(string body, string globals = "")
    {
        var s = new TestScripts().Load($"{globals}\nfunc f\n{{\n{body}\ndprint after\n}}");
        s.Engine.CallNow("f");
        Assert.DoesNotContain("dprint after", s.Calls);
        return Assert.Single(s.Errors);
    }

    private static BslDiagnostic AssignError(string body, string globals = "")
    {
        var s = new TestScripts().Load($"{globals}\nfunc f\n{{\n{body}\ndprint after\n}}");
        s.Engine.CallNow("f");
        Assert.Contains("dprint after", s.Calls);
        return Assert.Single(s.Errors);
    }

    [Fact]
    public void Int_plus_float_is_float_and_int_arithmetic_wraps()
    {
        Assert.Equal(BslValue.Of(3.5f), Value("1 + 2.5", "float"));
        Assert.Equal(BslValue.Of(-1), Value("2 - 3"));
        Assert.Equal(BslValue.Of(int.MinValue), Value("2147483647 + 1"));
        Assert.Equal(BslValue.Of(2), Value("true + 1"));
    }

    [Fact]
    public void Comparisons_are_numeric_and_strings_compare_by_text()
    {
        Assert.Equal(BslValue.Of(1), Value("2 eq 2.0"));
        Assert.Equal(BslValue.Of(1), Value("1 < 1.5"));
        Assert.Equal(BslValue.Of(0), Value("3 <= 2"));
        Assert.Equal(BslValue.Of(1), Value("s eq \"abc\"", globals: "var string s = \"abc\";"));
        Assert.Equal(BslValue.Of(1), Value("s ne \"ABC\"", globals: "var string s = \"abc\";"));
        Assert.Contains("'<'", Error("var int x = \"a\" < \"b\";").Message);
    }

    [Fact]
    public void Not_and_or_give_bools_and_evaluate_both_sides()
    {
        Assert.Equal(BslValue.Of(true), Value("!0", "bool"));
        Assert.Equal(BslValue.Of(false), Value("1 and 0", "bool"));
        Assert.Equal(BslValue.Of(true), Value("0 or 2", "bool"));
        var s = new TestScripts().Record("hit", "", BslType.Int, BslValue.Of(1))
            .Load("func f() { var bool b = 0 and hit(); }");
        s.Engine.CallNow("f");
        Assert.Equal(new[] { "hit" }, s.Calls);
    }

    [Fact]
    public void Precedence_is_ordinary()
    {
        // a eq b + c and d = (a eq (b + c)) and d; the original's single-pop quirk would give a eq ((b + c) and d).
        Assert.Equal(BslValue.Of(true), Value("a eq b + c and d", "bool", "var int a = 5; var int b = 2; var int c = 3; var int d = 1;"));
        Assert.Equal(BslValue.Of(4), Value("10 - 3 - 3"));
        Assert.Equal(BslValue.Of(true), Value("1 eq 1 and 2 eq 2", "bool"));
    }

    [Fact]
    public void Names_resolve_local_parameter_global_engine_variable_then_spelling()
    {
        var s = new TestScripts().Load("var int g = 7;\nvar int v = 1;\n" +
            "func f(string p) { dprint(p); dprint(nothing_here); var string g2 = g; }\n" +
            "func h(int g) { var int x = g; dprint(gl_fog); }\n" +
            "func k() { var string v = \"local\"; dprint(v); }");
        s.Variables.Define("gl_fog", BslValue.Of("fog"));
        s.Engine.CallNow("f", BslValue.Of("arg"));
        s.Engine.CallNow("h", BslValue.Of(3));
        s.Engine.CallNow("k");
        Assert.Equal(new[] { "dprint arg", "dprint nothing_here", "dprint fog", "dprint local" }, s.Calls);
        Assert.Single(s.Errors);
        Assert.Contains("illegal type conversion", s.Errors.Single().Message);
    }

    [Fact]
    public void A_function_or_command_used_as_a_value_is_an_error()
    {
        Assert.Contains("is a function", Error("var int x = g;", "func g() { }").Message);
        Assert.Contains("is a function", Error("var string x = dprint;").Message);
    }

    [Fact]
    public void Assignments_convert_to_the_variable_type()
    {
        Assert.Equal(BslValue.Of(2), Value("x", globals: "var int x = 2.9;"));
        Assert.Equal(BslValue.Of(true), Value("b", "bool", "var bool b = 5;"));
        Assert.Equal(BslValue.Of(3f), Value("y", "float", "var float y = 3;"));
        // An assignment error only prints (bsl.md §5.6); the task goes on (ScriptErrorTests).
        Assert.Contains("illegal type conversion", AssignError("x = \"a\"", "var int x;").Message);
        Assert.Contains("not a variable", AssignError("undeclared = 1").Message);
        var engine = new TestScripts();
        engine.Variables.Define("save_point", BslValue.Of(0), readOnly: true);
        engine.Variables.Define("gl_fog_red", BslValue.Of(0f));
        engine.Load("func f\n{\ngl_fog_red = 1\nsave_point = 2\ndprint after\n}");
        engine.Engine.CallNow("f");
        Assert.Equal(BslValue.Of(1f), engine.Variables["gl_fog_red"]);
        Assert.Contains("read-only", Assert.Single(engine.Errors).Message);
    }

    [Fact]
    public void Only_the_taken_branch_runs_and_return_returns_only_when_reached()
    {
        var s = new TestScripts().Load(
            "var int n = 0;\n" +
            "func f(int a)\n{\nif (a eq 1)\n{\ndprint one\n}\nelse\n{\ndprint other\n}\nif (a) dprint then\nelse dprint els\n" +
            "if (a eq 5)\n{\nreturn\n}\ndprint end\n}\n" +
            "func int g(int a) { if (a) { return 10; } return 20; }");
        s.Engine.CallNow("f", BslValue.Of(1));
        s.Engine.CallNow("f", BslValue.Of(5));
        Assert.Equal(new[] { "dprint one", "dprint then", "dprint end", "dprint other", "dprint then" }, s.Calls);
        Assert.Equal(BslValue.Of(10), s.Engine.CallNow("g", BslValue.Of(1)));
        Assert.Equal(BslValue.Of(20), s.Engine.CallNow("g", BslValue.Of(0)));
    }

    [Fact]
    public void An_assignment_in_an_untaken_branch_after_a_local_var_does_not_run()
    {
        // The need_ammo shape (bsl.md §5.5): the original evaluated the skipped assignment after a local declaration.
        var s = new TestScripts().Record("weapon_empty", "", BslType.Int, BslValue.Of(0)).Load(
            "var int already = 1;\n" +
            "func f\n{\nvar int empty = weapon_empty();\nif (empty eq 1)\n{\nalready = 0;\n}\n}");
        s.Engine.CallNow("f");
        Assert.True(s.Engine.TryGetGlobal("already", out var already));
        Assert.Equal(BslValue.Of(1), already);
    }

    [Fact]
    public void Strings_and_missing_values_are_not_conditions()
    {
        Assert.Contains("not a condition", Error("if (\"x\") { }").Message);
        Assert.Contains("not a condition", Error("if (g()) { }", "func g() { }").Message);
    }
}
