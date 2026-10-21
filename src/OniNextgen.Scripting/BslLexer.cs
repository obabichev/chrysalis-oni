using System.Globalization;

namespace OniNextgen.Scripting;

/// <summary>
/// The BSL lexer (docs/formats/bsl.md §2, R-BslLex). Line ends (<c>\n</c>, <c>\r</c>, <c>\r\n</c>, <c>\n\r</c>) set the
/// newline flag on the token before them; a <c>#</c> comment runs to the line end and swallows it without setting the
/// flag. Numbers start with a digit, a <c>.</c>, a <c>-</c> before a digit, or an <c>f</c> before a digit, and take the
/// whole run of digits, dots and minus signs; the value is read from the start of the run (<c>5-6</c> is 5, <c>f60</c>
/// is 60). Strings have no escapes; an unterminated one is a warning and ends at the line end. Any other character is
/// an error that fails the file.
/// </summary>
public static class BslLexer
{
    public static readonly IReadOnlySet<string> Keywords = new HashSet<string>(StringComparer.Ordinal)
    {
        "func", "var", "if", "else", "return", "sleep", "fork", "schedule", "at", "repeat", "every", "iterate", "over",
        "using", "for", "int", "float", "bool", "string", "void", "true", "false", "eq", "ne", "and", "or",
    };

    private const string SingleCharPunct = "()[]{},;:=+-|!<>";

    public static LexResult Lex(string text, string file)
    {
        var tokens = new List<Token>();
        var diagnostics = new List<BslDiagnostic>();
        int i = 0, line = 1, n = text.Length;

        void MarkNewline()
        {
            if (tokens.Count > 0) tokens[^1] = tokens[^1] with { NewlineAfter = true };
        }

        // Consumes one line end at text[i] (\n, \r, \r\n or \n\r).
        void SkipLineEnd()
        {
            char c = text[i++];
            if (i < n && (text[i] == '\r' || text[i] == '\n') && text[i] != c) i++;
            line++;
        }

        void Add(TokenKind kind, string lexeme, BslValue value) =>
            tokens.Add(new Token(kind, lexeme, value, false, new SourcePos(file, line)));

        while (i < n)
        {
            char c = text[i];
            if (c is '\n' or '\r')
            {
                SkipLineEnd();
                MarkNewline();
            }
            else if (c is ' ' or '\t' or '\v' or '\f')
            {
                i++;
            }
            else if (c == '#')
            {
                while (i < n && text[i] is not ('\n' or '\r')) i++;
                if (i < n) SkipLineEnd();
            }
            else if (char.IsAsciiDigit(c) || c == '.' || (c is '-' or 'f' && i + 1 < n && char.IsAsciiDigit(text[i + 1])))
            {
                int start = i;
                if (c == 'f') i++;
                int runStart = i;
                while (i < n && (char.IsAsciiDigit(text[i]) || text[i] is '.' or '-')) i++;
                string run = text[runStart..i];
                Add(run.Contains('.') ? TokenKind.Float : TokenKind.Int, text[start..i], NumberValue(run));
            }
            else if (char.IsAsciiLetter(c) || c == '_')
            {
                int start = i;
                while (i < n && (char.IsAsciiLetterOrDigit(text[i]) || text[i] == '_')) i++;
                string word = text[start..i];
                if (Keywords.Contains(word))
                    Add(TokenKind.Keyword, word, word switch { "true" => BslValue.Of(true), "false" => BslValue.Of(false), _ => BslValue.Void });
                else
                    Add(TokenKind.Name, word, BslValue.Void);
            }
            else if (c == '"')
            {
                int start = ++i;
                while (i < n && text[i] is not ('"' or '\n' or '\r')) i++;
                string value = text[start..i];
                if (i < n && text[i] == '"')
                    i++;
                else
                    diagnostics.Add(new BslDiagnostic(BslSeverity.Warning, new SourcePos(file, line), "unterminated string"));
                Add(TokenKind.String, value, BslValue.Of(value));
            }
            else if ((c is '<' or '>') && i + 1 < n && text[i + 1] == '=')
            {
                Add(TokenKind.Punct, text.Substring(i, 2), BslValue.Void);
                i += 2;
            }
            else if (SingleCharPunct.Contains(c))
            {
                Add(TokenKind.Punct, c.ToString(), BslValue.Void);
                i++;
            }
            else
            {
                diagnostics.Add(new BslDiagnostic(BslSeverity.Error, new SourcePos(file, line),
                    $"illegal character '{(char.IsControl(c) ? $"\\x{(int)c:x2}" : c)}'"));
                i++;
            }
        }
        MarkNewline();
        tokens.Add(new Token(TokenKind.End, "", BslValue.Void, true, new SourcePos(file, line)));
        return new LexResult(tokens, diagnostics);
    }

    /// <summary>The number at the start of a run of digits, dots and minus signs, read like C's scanf (0 if none).</summary>
    private static BslValue NumberValue(string run)
    {
        int end = 0;
        if (end < run.Length && run[end] == '-') end++;
        int digits = end;
        while (end < run.Length && char.IsAsciiDigit(run[end])) end++;
        bool hasDigits = end > digits;
        if (!run.Contains('.'))
            return BslValue.Of(hasDigits && int.TryParse(run[..end], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int v) ? v : 0);
        if (end < run.Length && run[end] == '.')
        {
            int fraction = ++end;
            while (end < run.Length && char.IsAsciiDigit(run[end])) end++;
            hasDigits |= end > fraction;
        }
        return BslValue.Of(hasDigits && float.TryParse(run[..end], NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : 0f);
    }
}
