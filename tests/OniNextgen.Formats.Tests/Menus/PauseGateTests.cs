using OniNextgen.Game.Menus;

namespace OniNextgen.Formats.Tests.Menus;

/// <summary>When Esc and the pad's Start may open the pause menu (the ruling "Pause, Esc and Start"; Review Focus 3).</summary>
public class PauseGateTests
{
    private static readonly PlayState Playing = new(Active: true, Loading: false, SkipOffered: false, SkipRunning: false, ScreenOpen: false, Dying: false);

    [Fact]
    public void Pause_opens_only_when_no_play_screen_or_skip_owns_escape()
    {
        Assert.True(PauseGate.CanPause(Playing));
        Assert.True(PauseGate.CanPause(Playing with { SkipOffered = true }));      // the pad's Start during a skippable span
        Assert.False(PauseGate.CanPause(Playing with { SkipRunning = true }));     // the skip fades or runs
        Assert.False(PauseGate.CanPause(Playing with { ScreenOpen = true }));      // a text console, splash, death screen, script console
        Assert.False(PauseGate.CanPause(Playing with { SkipOffered = true, ScreenOpen = true }));
        Assert.False(PauseGate.CanPause(Playing with { Active = false }));
    }

    [Fact]
    public void Pause_is_refused_while_loading_or_dying()
    {
        Assert.False(PauseGate.CanPause(Playing with { Loading = true }));
        Assert.False(PauseGate.CanPause(Playing with { Dying = true }));
        Assert.False(PauseGate.EscapeSkips(Playing with { Loading = true, SkipOffered = true }));
    }

    [Fact]
    public void Escape_skips_when_a_skip_is_offered_and_pauses_otherwise()
    {
        var offered = Playing with { SkipOffered = true };
        Assert.True(PauseGate.EscapeSkips(offered));
        Assert.False(PauseGate.EscapeSkips(Playing));
        Assert.True(PauseGate.CanPause(Playing));
        Assert.False(PauseGate.EscapeSkips(offered with { SkipRunning = true }));   // Esc does nothing while the skip runs
        Assert.False(PauseGate.CanPause(offered with { SkipRunning = true }));
        Assert.False(PauseGate.EscapeSkips(offered with { ScreenOpen = true }));     // the screen has Esc
    }
}
