using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-BigHead: <c>chr_big_head</c> draws every head 4 times its size (the original's <c>chr_big_head_amount</c>) [L].</summary>
public class BigHeadTests
{
    [Fact]
    public void The_big_head_flag_scales_the_heads_four_times_until_it_is_cleared()
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void) { }" }));
        world.Start();
        Assert.Equal(1, world.HeadScale);

        Assert.True(world.Scripts.Execute("chr_big_head = 1").Ok);   // level 13's big_head assigns an int
        Assert.Equal(4, world.HeadScale);
        Assert.True(world.Scripts.Execute("chr_big_head = 0").Ok);
        Assert.Equal(1, world.HeadScale);
    }
}
