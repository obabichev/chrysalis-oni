using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Challenges;

/// <summary>The headless check's driver (challenge spec §5): an invincible player; every enemy must spawn, reach her and die.</summary>
public class ChallengeCheckTests
{
    private static ChallengeCheck Run(string text, int waves, int waveLimit = ChallengeCheck.WaveLimitTicks, int maxTicks = 12000)
    {
        var world = ChallengeWorlds.World(ChallengeWorlds.Parse(text));
        world.AllPassive = true;   // they stand where they spawn
        var check = new ChallengeCheck("test", "unit", waves, waveLimit);
        while (!check.Done && world.Tick < maxTicks)
        {
            world.Step();
            check.AfterTick(world);
        }
        Assert.True(world.Player!.Invincible);
        return check;
    }

    [Fact]
    public void The_check_passes_when_each_enemy_reaches_her_and_dies()
    {
        var check = Run(ChallengeWorlds.Close, waves: 2);
        Assert.True(check.Passed, check.Line);
        Assert.Matches("^challenge test unit: waves=2/2 spawned=3 reached=3 killed=3 respawned=0 ticks=[0-9]+ hash=[0-9a-f]{16}$", check.Line);
    }

    [Fact]
    public void Asking_for_more_waves_than_the_level_has_passes_when_it_is_won()
    {
        var check = Run(ChallengeWorlds.Close, waves: 10);
        Assert.True(check.Done, "the check never finished");
        Assert.True(check.Passed, check.Line);
        Assert.Matches("^challenge test unit: waves=2/2 spawned=3 reached=3 killed=3 respawned=0 ticks=[0-9]+ hash=[0-9a-f]{16}$", check.Line);
    }

    [Fact]
    public void The_check_fails_naming_the_enemy_that_never_reached_her()
    {
        // One point 12 m away and nowhere else to go: the stuck rule cannot move it (spec issue 8), so the wave runs out.
        string far = ChallengeWorlds.Close.Replace("spawn near at=0,0,2", "spawn near at=0,0,-7").Replace("spawn b class=konoko_generic at=near\n", "");
        var check = Run(far, waves: 1, waveLimit: 2400);
        Assert.False(check.Passed);
        Assert.Contains("FAILED wave 1 took more than 2400 ticks: a never reached her", check.Line);
    }
}
