using OniNextgen.Game.Menus;

namespace OniNextgen.Formats.Tests.Menus;

/// <summary>The death screen's choices (the final review's fix list): R finds "Restart level" by its key, never by its place.</summary>
public class DeathChoicesTests
{
    [Fact]
    public void The_choices_are_retry_restart_and_quit_in_a_menu_game()
    {
        Assert.Equal(new[] { DeathChoices.Retry, DeathChoices.Restart }, DeathChoices.Keys(quit: false));
        Assert.Equal(new[] { DeathChoices.Retry, DeathChoices.Restart, DeathChoices.Quit }, DeathChoices.Keys(quit: true));
        Assert.Equal(("death.retry", "death.restart", "death.quit"), (DeathChoices.Retry, DeathChoices.Restart, DeathChoices.Quit));
    }

    [Fact]
    public void Restart_is_found_by_its_key_wherever_it_stands()
    {
        Assert.Equal(1, DeathChoices.RestartIndex(DeathChoices.Keys(quit: true)));
        Assert.Equal(0, DeathChoices.RestartIndex(new[] { DeathChoices.Restart, DeathChoices.Retry }));
        Assert.Equal(2, DeathChoices.RestartIndex(new[] { DeathChoices.Quit, DeathChoices.Retry, DeathChoices.Restart }));
        Assert.Equal(-1, DeathChoices.RestartIndex(new[] { DeathChoices.Retry, DeathChoices.Quit }));
    }
}
