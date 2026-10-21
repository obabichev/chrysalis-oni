using OniNextgen.Scripting;

namespace OniNextgen.Formats.Tests.Scripting;

/// <summary>R-BslParse: grammar, END rule, old- and new-style calls (docs/formats/bsl.md §3, §14; synthetic text only).</summary>
public class BslParserTests
{
    private static ScriptFile Parse(string text)
    {
        var result = BslParser.Parse(text, "t.bsl");
        Assert.True(result.File is not null, string.Join("; ", result.Diagnostics));
        return result.File!;
    }

    private static IReadOnlyList<Stmt> Body(string body) => Parse($"func f\n{{\n{body}\n}}").Functions[0].Body.Body;

    private static BslDiagnostic Fails(string text)
    {
        var result = BslParser.Parse(text, "t.bsl");
        Assert.Null(result.File);
        return Assert.Single(result.Diagnostics, d => d.Severity == BslSeverity.Error);
    }

    [Fact]
    public void Sleep_takes_an_f_number()
    {
        var sleep = Assert.IsType<SleepStmt>(Assert.Single(Body("sleep f60")));
        Assert.Equal(BslValue.Of(60), Assert.IsType<Literal>(sleep.Ticks).Value);
    }

    [Fact]
    public void A_name_followed_by_names_or_constants_is_an_old_style_call_whose_names_are_strings()
    {
        var stmts = Body("door_lock 16\nai2_spawn A_t48\ncm_reset\nplayback Kon IntroKon01 1.5 true");
        var calls = stmts.Select(s => Assert.IsType<Call>(Assert.IsType<ExprStmt>(s).Expr)).ToArray();
        Assert.All(calls, c => Assert.True(c.OldStyle));
        Assert.Equal(new[] { "door_lock", "ai2_spawn", "cm_reset", "playback" }, calls.Select(c => c.Name));
        Assert.Equal(BslValue.Of(16), ((Literal)calls[0].Args[0]).Value);
        Assert.Equal(BslValue.Of("A_t48"), ((Literal)calls[1].Args[0]).Value);
        Assert.Empty(calls[2].Args);
        Assert.Equal(new[] { BslValue.Of("Kon"), BslValue.Of("IntroKon01"), BslValue.Of(1.5f), BslValue.Of(true) },
            calls[3].Args.Select(a => ((Literal)a).Value));
        Assert.Equal(new[] { 3, 4, 5, 6 }, calls.Select(c => c.Pos.Line));
    }

    [Fact]
    public void A_name_followed_by_a_parenthesis_is_a_new_style_call_with_expression_arguments()
    {
        var call = Assert.IsType<Call>(Assert.IsType<ExprStmt>(Assert.Single(Body("trigvolume_enable(intro_tv, 0);"))).Expr);
        Assert.False(call.OldStyle);
        Assert.Equal("intro_tv", Assert.IsType<NameRef>(call.Args[0]).Name);
        Assert.Equal(BslValue.Of(0), Assert.IsType<Literal>(call.Args[1]).Value);
        Assert.Empty(Assert.IsType<Call>(Assert.IsType<ExprStmt>(Assert.Single(Body("cm_wait()"))).Expr).Args);
    }

    [Fact]
    public void A_semicolon_is_optional_only_at_a_line_end()
    {
        Assert.Equal(3, Body("a = 1; b = 2\nc = 3;").Count);
        var error = Fails("func f\n{\na = 1 b = 2\n}");
        Assert.Equal(3, error.Pos.Line);
        Assert.Contains("';'", error.Message);
        Assert.Equal("f", error.Function);
    }

    [Fact]
    public void Old_style_arguments_are_single_tokens_up_to_the_line_end()
    {
        Assert.Contains("old-style", Fails("func f\n{\ndprint \"x\";\n}").Message);
        Assert.Contains("old-style", Fails("func f\n{\ndoor_lock 1 + 2\n}").Message);
    }

    [Fact]
    public void A_comment_after_an_old_style_call_keeps_its_line_open()
    {
        var error = Fails("func f\n{\ndmsg \"a\" # c\nb = 1\n}");
        Assert.Equal(4, error.Pos.Line);
        var glued = Assert.IsType<Call>(Assert.IsType<ExprStmt>(Assert.Single(Body("playback A B # c\nplayback A B"))).Expr);
        Assert.Equal(5, glued.Args.Count);
    }

    [Fact]
    public void Definitions_may_omit_the_return_type_and_parameter_list_and_split_over_lines()
    {
        var file = Parse("func void\nKon(\nvoid)\n{\n}\nfunc music_stop {\n}\nfunc int score(string ai_name, int n) { return n; }\nfunc g() { }");
        Assert.Equal(new[] { "Kon", "music_stop", "score", "g" }, file.Functions.Select(f => f.Name));
        Assert.All(file.Functions.Take(2), f => Assert.Equal(BslType.Void, f.ReturnType));
        Assert.Empty(file.Functions[0].Parameters);
        Assert.Equal(1, file.Functions[0].Pos.Line);
        Assert.Equal(BslType.Int, file.Functions[2].ReturnType);
        Assert.Equal(new[] { new Parameter(BslType.String, "ai_name"), new Parameter(BslType.Int, "n") }, file.Functions[2].Parameters);
        Assert.Empty(file.Functions[3].Parameters);
    }

    [Fact]
    public void Globals_need_a_semicolon_and_keep_their_initialiser()
    {
        var file = Parse("var int a = 3;\nvar float b;\nvar bool c = true;\nvar string d = \"x\";");
        Assert.Equal(new[] { "a", "b", "c", "d" }, file.Globals.Select(g => g.Name));
        Assert.Equal(new[] { BslType.Int, BslType.Float, BslType.Bool, BslType.String }, file.Globals.Select(g => g.Type));
        Assert.Null(file.Globals[1].Init);
        Fails("var int a = 3\n");
        Fails("var void a;");
    }

    [Fact]
    public void If_takes_a_braceless_statement_and_an_else()
    {
        var stmt = Assert.IsType<IfStmt>(Assert.Single(Body("if (a eq 1) b = 2\nelse { c = 3; }")));
        Assert.IsType<ExprStmt>(stmt.Then);
        Assert.IsType<BlockStmt>(stmt.Else);
        var nested = Assert.IsType<IfStmt>(Assert.Single(Body("if (a) if (b) x = 1\nelse x = 2")));
        Assert.Null(nested.Else);
        Assert.NotNull(Assert.IsType<IfStmt>(nested.Then).Else);
    }

    [Fact]
    public void Precedence_is_ordinary_and_left_associative()
    {
        var e = Assert.IsType<ExprStmt>(Assert.Single(Body("x = a eq b + c and d;"))).Expr;
        var assign = Assert.IsType<Assign>(e);
        var and = Assert.IsType<Binary>(assign.Value);
        Assert.Equal("and", and.Op);
        var eq = Assert.IsType<Binary>(and.Left);
        Assert.Equal("eq", eq.Op);
        Assert.Equal("+", Assert.IsType<Binary>(eq.Right).Op);
        var minus = Assert.IsType<Binary>(Assert.IsType<Assign>(Assert.IsType<ExprStmt>(Assert.Single(Body("x = a - b - c;"))).Expr).Value);
        Assert.Equal("c", Assert.IsType<NameRef>(minus.Right).Name);
        Assert.Equal("-", Assert.IsType<Binary>(minus.Left).Op);
        var not = Assert.IsType<Binary>(Assert.IsType<Assign>(Assert.IsType<ExprStmt>(Assert.Single(Body("x = !a or (b);"))).Expr).Value);
        Assert.IsType<Unary>(not.Left);
    }

    [Fact]
    public void A_name_at_a_line_end_is_an_argument_less_old_style_call_until_run_time()
    {
        var assign = Assert.IsType<Assign>(Assert.IsType<ExprStmt>(Assert.Single(Body("x = y"))).Expr);
        var call = Assert.IsType<Call>(assign.Value);
        Assert.True(call.OldStyle);
        Assert.Empty(call.Args);
        Assert.Contains("variable", Fails("func f\n{\n3 = x\n}").Message);
    }

    [Fact]
    public void Fork_return_schedule_and_iterate()
    {
        var stmts = Body("fork Kon\nfork f(1);\nreturn\nreturn 3;\nschedule f(1) at 30;\nschedule g() repeat 2 every 10\niterate over a using b { }");
        Assert.Equal("Kon", Assert.IsType<ForkStmt>(stmts[0]).Call.Name);
        Assert.False(Assert.IsType<ForkStmt>(stmts[1]).Call.OldStyle);
        Assert.Null(Assert.IsType<ReturnStmt>(stmts[2]).Value);
        Assert.NotNull(Assert.IsType<ReturnStmt>(stmts[3]).Value);
        var at = Assert.IsType<ScheduleStmt>(stmts[4]);
        Assert.Equal(BslValue.Of(30), Assert.IsType<Literal>(at.At).Value);
        var repeat = Assert.IsType<ScheduleStmt>(stmts[5]);
        Assert.Equal(BslValue.Of(2), Assert.IsType<Literal>(repeat.Repeat).Value);
        Assert.Equal(BslValue.Of(10), Assert.IsType<Literal>(repeat.Every).Value);
        var iterate = Assert.IsType<IterateStmt>(stmts[6]);
        Assert.Equal(("a", "b"), (iterate.Over, iterate.Using));
    }

    [Fact]
    public void Local_declarations_blocks_and_empty_statements()
    {
        var stmts = Body("var int n = 2;\n{ a = 1; }\n;");
        Assert.Equal("n", Assert.IsType<VarDecl>(stmts[0]).Name);
        Assert.IsType<BlockStmt>(stmts[1]);
        Assert.Equal(2, stmts.Count);
    }

    [Fact]
    public void Every_node_keeps_its_file_and_line()
    {
        var file = Parse("var int a;\n\nfunc f\n{\n\tif (a)\n\t{\n\t\tdprint x\n\t}\n}");
        Assert.Equal(new SourcePos("t.bsl", 1), file.Globals[0].Pos);
        var stmt = Assert.IsType<IfStmt>(file.Functions[0].Body.Body[0]);
        Assert.Equal(5, stmt.Pos.Line);
        var call = (Call)((ExprStmt)((BlockStmt)stmt.Then).Body[0]).Expr;
        Assert.Equal(7, call.Pos.Line);
        Assert.Equal(7, call.Args[0].Pos.Line);
        Assert.Equal(16, file.TokenCount);
    }

    [Fact]
    public void Syntax_errors_name_the_line_and_fail_the_file()
    {
        var error = Fails("func f\n{\nif a eq 1 { }\n}");
        Assert.Equal(new SourcePos("t.bsl", 3), error.Pos);
        Fails("func f\n{\n");
        Fails("x = 1;");
    }

    [Fact]
    public void Nesting_deeper_than_the_limit_is_a_parse_error_not_a_stack_overflow()
    {
        string Blocks(int n) => $"func f\n{{\n{string.Concat(Enumerable.Repeat("if (1) {\n", n))}a = 1\n{new string('}', n)}\n}}";
        Assert.NotNull(BslParser.Parse(Blocks(50), "t.bsl").File);
        Assert.Contains("nested too deeply", Fails(Blocks(20000)).Message);
        string Parens(int n) => $"func f\n{{\na = {new string('(', n)}1{new string(')', n)}\n}}";
        Assert.NotNull(BslParser.Parse(Parens(50), "t.bsl").File);
        Assert.Contains("nested too deeply", Fails(Parens(20000)).Message);
        Assert.Contains("nested too deeply", Fails($"func f\n{{\na = {new string('!', 20000)}1\n}}").Message);
    }
}
