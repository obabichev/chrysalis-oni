using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The turret object's team mask (level-objects.md §7.2): one bit per team number.</summary>
public class TurretTests
{
    [Theory]
    [InlineData(1u, Teams.Konoko, true)]
    [InlineData(1u, Teams.RogueKonoko, false)]
    [InlineData(33u, Teams.RogueKonoko, true)]
    [InlineData(33u, Teams.Syndicate, false)]
    [InlineData(32u, Teams.Konoko, false)]
    [InlineData(0xFFFFFFFFu, -1, false)]
    public void The_mask_has_one_bit_per_team(uint mask, int team, bool targeted) => Assert.Equal(targeted, Turrets.Targets(mask, team));
}
