using System.Text;

namespace OniNextgen.Formats.Domain;

/// <summary>A run of text with an optional colour letter (r, y, b, u, g, l, o, c; null = the default colour).</summary>
public readonly record struct TextSpan(string Text, char? Colour);

/// <summary>
/// R-TextMarkup (docs/formats/sound.md §5.4): <c>[</c>, zero or more colour letters, <c>.</c>, the text, <c>]</c>.
/// Letters outside the colour set are ignored (the last known letter wins); a <c>[</c> that does not open such a span,
/// or a span that is never closed, is kept as plain text.
/// </summary>
public static class TextMarkup
{
    /// <summary>The colour letters: red, yellow, light blue, orange-brown, light green, lavender, orange, cyan.</summary>
    public const string ColourLetters = "rybugloc";

    public static IReadOnlyList<TextSpan> Parse(string text)
    {
        var spans = new List<TextSpan>();
        var plain = new StringBuilder();
        int at = 0;
        while (at < text.Length)
        {
            if (text[at] == '[' && TryOpen(text, at, out int bodyStart, out char? colour))
            {
                int close = text.IndexOf(']', bodyStart);
                if (close >= 0)
                {
                    if (plain.Length > 0)
                    {
                        spans.Add(new TextSpan(plain.ToString(), null));
                        plain.Clear();
                    }
                    if (close > bodyStart) spans.Add(new TextSpan(text[bodyStart..close], colour));
                    at = close + 1;
                    continue;
                }
            }
            plain.Append(text[at++]);
        }
        if (plain.Length > 0) spans.Add(new TextSpan(plain.ToString(), null));
        return spans;
    }

    /// <summary>The text without markup.</summary>
    public static string Plain(string text) => string.Concat(Parse(text).Select(s => s.Text));

    /// <summary>A span opens at <paramref name="at"/> when <c>[</c> is followed by letters and a <c>.</c>.</summary>
    private static bool TryOpen(string text, int at, out int bodyStart, out char? colour)
    {
        colour = null;
        int i = at + 1;
        while (i < text.Length && char.IsAsciiLetterLower(text[i]))
        {
            if (ColourLetters.Contains(text[i])) colour = text[i];
            i++;
        }
        bodyStart = i + 1;
        return i < text.Length && text[i] == '.';
    }
}
