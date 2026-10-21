using OniNextgen.Scripting;

namespace OniNextgen.Formats.Tests.Scripting;

/// <summary>R-BslLex and the lexer oracles of docs/formats/bsl.md §14 (synthetic text only).</summary>
public class BslLexerTests
{
    private static IReadOnlyList<Token> Lex(string text)
    {
        var result = BslLexer.Lex(text, "t.bsl");
        Assert.False(result.Failed, string.Join("; ", result.Diagnostics));
        return result.Tokens;
    }

    private static string Kinds(string text) =>
        string.Join(" ", Lex(text).Select(t => t.Kind == TokenKind.End ? "End" : $"{t.Kind}:{t.Text}{(t.NewlineAfter ? "/nl" : "")}"));

    [Fact]
    public void An_f_before_a_digit_starts_a_number()
    {
        var tokens = Lex("sleep f60");
        Assert.Equal(TokenKind.Keyword, tokens[0].Kind);
        Assert.Equal(TokenKind.Int, tokens[1].Kind);
        Assert.Equal(BslValue.Of(60), tokens[1].Value);
        Assert.Equal("f60", tokens[1].Text);
        Assert.Equal(TokenKind.Name, Lex("foo")[0].Kind);
    }

    [Fact]
    public void A_number_takes_the_whole_run_but_its_value_is_read_from_the_start()
    {
        var tokens = Lex("5-6");
        Assert.Equal(2, tokens.Count);
        Assert.Equal(TokenKind.Int, tokens[0].Kind);
        Assert.Equal("5-6", tokens[0].Text);
        Assert.Equal(BslValue.Of(5), tokens[0].Value);
    }

    [Fact]
    public void Leading_dots_make_floats_and_a_minus_before_a_digit_makes_a_negative_number()
    {
        Assert.Equal(BslValue.Of(.15f), Lex(".15")[0].Value);
        Assert.Equal(TokenKind.Float, Lex(".15")[0].Kind);
        var tokens = Lex("x -1");
        Assert.Equal(TokenKind.Name, tokens[0].Kind);
        Assert.Equal(BslValue.Of(-1), tokens[1].Value);
        Assert.Equal("Name:a Punct:- Int:1/nl End", Kinds("a - 1"));
        Assert.Equal(BslValue.Of(2.5f), Lex("2.5")[0].Value);
    }

    [Fact]
    public void Each_kind_of_line_end_counts_once_and_flags_the_token_before_it()
    {
        foreach (var end in new[] { "\n", "\r", "\r\n", "\n\r" })
        {
            var tokens = Lex($"a{end}b{end}{end}c");
            Assert.Equal(new[] { 1, 2, 4 }, tokens.Take(3).Select(t => t.Pos.Line));
            Assert.All(tokens.Take(3), t => Assert.True(t.NewlineAfter));
        }
        Assert.Equal("Name:a Name:b/nl End", Kinds("a b"));
    }

    [Fact]
    public void A_comment_swallows_its_line_end_without_flagging_the_token_before_it()
    {
        Assert.Equal("Name:dmsg String:a Name:b Punct:= Int:1/nl End", Kinds("dmsg \"a\" # c\nb = 1"));
        Assert.Equal(2, Lex("dmsg \"a\" # c\nb = 1")[2].Pos.Line);
        Assert.Equal("Name:a/nl Name:b/nl End", Kinds("a\n# whole line\nb"));
    }

    [Fact]
    public void Keywords_operators_and_punctuation()
    {
        Assert.Equal("Keyword:if Punct:( Name:a Keyword:eq Keyword:true Keyword:and Punct:! Name:b Punct:<= Int:2 Punct:) Punct:{ Punct:}/nl End",
            Kinds("if (a eq true and !b <= 2) {}"));
        Assert.Equal(BslValue.Of(true), Lex("true")[0].Value);
        Assert.Equal("Punct:< Punct:> Punct:>= Punct:; Punct:, Punct:[ Punct:] Punct:: Punct:|/nl End", Kinds("< > >= ; , [ ] : |"));
    }

    [Fact]
    public void Names_are_case_sensitive_and_may_hold_digits_after_the_first_character()
    {
        Assert.Equal("Name:Kon Name:IntroKonoko01 Name:ai2_spawn Name:_x/nl End", Kinds("Kon IntroKonoko01 ai2_spawn _x"));
        Assert.Equal(TokenKind.Name, Lex("Func")[0].Kind);
    }

    [Fact]
    public void Strings_have_no_escapes_and_an_unterminated_one_warns_and_ends_at_the_line_end()
    {
        Assert.Equal(BslValue.Of("a\\b"), Lex("\"a\\b\"")[0].Value);
        var result = BslLexer.Lex("x \"open\ny", "t.bsl");
        Assert.False(result.Failed);
        var warning = Assert.Single(result.Diagnostics);
        Assert.Equal(BslSeverity.Warning, warning.Severity);
        Assert.Equal(new SourcePos("t.bsl", 1), warning.Pos);
        Assert.Equal(BslValue.Of("open"), result.Tokens[1].Value);
        Assert.True(result.Tokens[1].NewlineAfter);
        Assert.Equal("y", result.Tokens[2].Text);
    }

    [Theory]
    [InlineData("a * b")]
    [InlineData("a & b")]
    [InlineData("x = 'c'")]
    [InlineData("a / b")]
    public void Illegal_characters_fail_the_file(string text)
    {
        var result = BslLexer.Lex(text, "t.bsl");
        Assert.True(result.Failed);
        Assert.Null(BslParser.Parse(result, "t.bsl").File);
    }

    [Fact]
    public void The_end_of_the_file_flags_the_last_token_and_adds_an_end_token()
    {
        var tokens = Lex("a b");
        Assert.True(tokens[1].NewlineAfter);
        Assert.Equal(TokenKind.End, tokens[^1].Kind);
        Assert.Single(Lex(""));
    }
}
