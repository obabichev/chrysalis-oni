using OniNextgen.Formats.Domain;

namespace OniNextgen.Formats.Tests.Domain;

public class TextMarkupTests
{
    [Theory]
    [InlineData('r')]
    [InlineData('y')]
    [InlineData('b')]
    [InlineData('u')]
    [InlineData('g')]
    [InlineData('l')]
    [InlineData('o')]
    [InlineData('c')]
    public void Each_colour_letter_opens_a_coloured_span(char colour)
    {
        var spans = TextMarkup.Parse($"Press [{colour}.Ctrl] to use");

        Assert.Equal(new[] { new TextSpan("Press ", null), new TextSpan("Ctrl", colour), new TextSpan(" to use", null) }, spans);
        Assert.Equal("Press Ctrl to use", TextMarkup.Plain($"Press [{colour}.Ctrl] to use"));
    }

    [Fact]
    public void Unknown_letters_are_ignored_and_the_last_known_letter_wins()
    {
        Assert.Equal(new[] { new TextSpan("a", null) }, TextMarkup.Parse("[x.a]"));
        Assert.Equal(new[] { new TextSpan("a", 'c') }, TextMarkup.Parse("[xc.a]"));
        Assert.Equal(new[] { new TextSpan("a", 'o') }, TextMarkup.Parse("[co.a]"));
        Assert.Equal(new[] { new TextSpan("a", null) }, TextMarkup.Parse("[.a]"));
    }

    [Fact]
    public void An_unclosed_span_or_a_bracket_without_a_dot_is_plain_text()
    {
        Assert.Equal(new[] { new TextSpan("see [c.this", null) }, TextMarkup.Parse("see [c.this"));
        Assert.Equal(new[] { new TextSpan("[1] and [ok]", null) }, TextMarkup.Parse("[1] and [ok]"));
        Assert.Equal(new[] { new TextSpan("x", 'y'), new TextSpan(" [", null) }, TextMarkup.Parse("[y.x] ["));
        Assert.Empty(TextMarkup.Parse("[c.]"));
        Assert.Equal("", TextMarkup.Plain(""));
    }
}
