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

    [Fact]
    public void Pad_lost_in_play_requests_pause_only_when_the_pad_was_in_use()
    {
        Assert.True(PauseGate.PauseOnPadLost(Playing, padInUse: true));
        Assert.False(PauseGate.PauseOnPadLost(Playing, padInUse: false));   // she plays with the keyboard: nothing happens
        Assert.True(PauseGate.PauseOnPadLost(Playing with { SkipOffered = true }, padInUse: true));   // a skippable span pauses as Start would
        // Whatever refuses the pause refuses it here too (the screen or the skip has the input; nothing is playing).
        Assert.False(PauseGate.PauseOnPadLost(Playing with { ScreenOpen = true }, padInUse: true));
        Assert.False(PauseGate.PauseOnPadLost(Playing with { SkipRunning = true }, padInUse: true));
        Assert.False(PauseGate.PauseOnPadLost(Playing with { Loading = true }, padInUse: true));
        Assert.False(PauseGate.PauseOnPadLost(Playing with { Dying = true }, padInUse: true));
        Assert.False(PauseGate.PauseOnPadLost(Playing with { Active = false }, padInUse: true));
    }

    /// <summary>The info screen (F1, hud.md §3.5): as the pause, but never over a cutscene or a skip on offer.</summary>
    [Fact]
    public void The_info_screen_opens_only_in_free_play()
    {
        Assert.True(PauseGate.CanOpenInfo(Playing));
        Assert.False(PauseGate.CanOpenInfo(Playing with { Cutscene = true }));
        Assert.False(PauseGate.CanOpenInfo(Playing with { SkipOffered = true }));
        Assert.False(PauseGate.CanOpenInfo(Playing with { SkipRunning = true }));
        Assert.False(PauseGate.CanOpenInfo(Playing with { ScreenOpen = true }));
        Assert.False(PauseGate.CanOpenInfo(Playing with { Dying = true }));
        Assert.False(PauseGate.CanOpenInfo(Playing with { Loading = true }));
        Assert.False(PauseGate.CanOpenInfo(Playing with { Active = false }));
        Assert.True(PauseGate.CanPause(Playing with { Cutscene = true }));   // the pause menu still may: it freezes the film
    }
}
