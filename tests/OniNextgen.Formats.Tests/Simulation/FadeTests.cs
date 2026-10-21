using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Screen fades in game ticks with the t^1.9 weight (R-FADE; cutscenes.md §4.5, §8).</summary>
public class FadeTests
{
    private static LevelWorld World(string main)
    {
        var world = LevelWorlds.Box($"func void main(void)\n{{\n{main}\n}}");
        world.Start();
        return world;
    }

    private static void Run(LevelWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Step();
    }

    [Fact]
    public void Fade_out_reaches_half_time_at_alpha_one_half_to_the_power_1_9()
    {
        var world = LevelWorlds.Box("func void main(void)\n{\nfade_out 0 0 0 30\n}");
        world.Start();
        Assert.Equal(0f, world.Cutscene.Fade.Alpha);
        Run(world, 15);
        Assert.Equal(MathF.Pow(0.5f, 1.9f), world.Cutscene.Fade.Alpha, 5);
        Assert.Equal(0.268f, world.Cutscene.Fade.Alpha, 3);
        Run(world, 15);
        Assert.Equal(1f, world.Cutscene.Fade.Alpha);
        Run(world, 100);
        Assert.Equal(1f, world.Cutscene.Fade.Alpha);   // it stays black until a fade-in
        Assert.Equal(Vector3.Zero, world.Cutscene.Fade.Color);
    }

    [Fact]
    public void Fade_in_runs_back_from_the_end_alpha_and_then_the_fade_is_over()
    {
        var world = World("fade_out 1 0.5 0 0\nsleep 10\nfade_in 20");
        Run(world, 1);
        Assert.Equal(new FadeState(new Vector3(1, 0.5f, 0), 1), world.Cutscene.Fade);
        Run(world, 19);   // after tick 19: half of the fade-in (issued on tick 10)
        Assert.Equal(1 - MathF.Pow(0.5f, 1.9f), world.Cutscene.Fade.Alpha, 5);
        Run(world, 10);
        Assert.Equal(0f, world.Cutscene.Fade.Alpha);
        Assert.False(world.Cutscene.Fading);
    }

    [Fact]
    public void A_bare_fade_in_is_instant_and_a_fade_in_without_a_fade_does_nothing()
    {
        Assert.False(World("fade_in 30").Cutscene.Fading);
        var world = World("fade_out 0 0 0 0\nsleep 5\nfade_in");
        Run(world, 1);
        Assert.Equal(1f, world.Cutscene.Fade.Alpha);
        Run(world, 5);
        Assert.Equal(0f, world.Cutscene.Fade.Alpha);
        Assert.False(world.Cutscene.Fading);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Colour_components_are_clamped_and_ints_are_allowed()
    {
        var world = World("fade_out 2 1 -1 0");
        Run(world, 1);
        Assert.Equal(new Vector3(1, 1, 0), world.Cutscene.Fade.Color);
    }

    [Fact]
    public void The_fade_is_part_of_the_state_hash()
    {
        var one = World("fade_out 0 0 0 30");
        var two = World("fade_out 0 0 0 31");
        Run(one, 3);
        Run(two, 3);
        Assert.NotEqual(one.StateHash(), two.StateHash());
    }
}
