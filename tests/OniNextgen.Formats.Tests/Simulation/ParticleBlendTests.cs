using System.Diagnostics;
using OniNextgen.Formats.Textures;
using OniNextgen.Simulation.Presentation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The blend a particle's texture asks for and the order alpha quads are drawn in (particles.md R-Blend).</summary>
public class ParticleBlendTests(ITestOutputHelper output)
{
    [Fact]
    public void The_texture_flag_chooses_the_mode()
    {
        Assert.Equal(ParticleBlendMode.Additive, ParticleBlend.Of(TextureFlags.AdditiveBlend | TextureFlags.HasMipMaps));
        Assert.Equal(ParticleBlendMode.Alpha, ParticleBlend.Of(TextureFlags.HasMipMaps | TextureFlags.DisableUWrap));
        Assert.Equal(ParticleBlendMode.Alpha, ParticleBlend.Of(TextureFlags.None));
    }

    [Fact]
    public void A_missing_texture_stays_additive()
    {
        Assert.Equal(ParticleBlendMode.Additive, ParticleBlend.Of(null));
    }

    [Fact]
    public void Alpha_quads_are_ordered_farthest_first()
    {
        var depths = new[] { 5f, 20f, -3f, 12f, 99f };
        var order = new int[5];
        ParticleBlend.BackToFront(depths, order, 4);   // the fifth is past the count
        Assert.Equal(new[] { 1, 3, 0, 2 }, order[..4]);
    }

    [Fact]
    public void Alpha_is_drawn_before_additive()
    {
        Assert.True(ParticleBlend.AlphaPriority < ParticleBlend.AdditivePriority);
        Assert.True(ParticleBlend.AlphaPriority > 0);   // after the level's see-through surfaces and decals (priority 0)
    }

    [Fact]
    public void A_farther_batch_gets_the_lower_sorting_offset()
    {
        // Godot's depth is the plane distance minus the offset: the farther batch must come out with the greater depth.
        Assert.True(ParticleBlend.SortingOffset(30) < ParticleBlend.SortingOffset(10));
        Assert.True(0 - ParticleBlend.SortingOffset(30) > 0 - ParticleBlend.SortingOffset(10));
    }

    /// <summary>The known heavy case (particles.md R-ImpactDecal) if every particle were alpha: reported, a generous bound only.</summary>
    [Fact]
    public void Sorting_the_heavy_case_is_cheap()
    {
        const int count = 2900;
        var random = new Random(1);
        var source = Enumerable.Range(0, count).Select(_ => random.NextSingle() * 100).ToArray();
        var depths = new float[count];
        var order = new int[count];
        var watch = new Stopwatch();
        for (int i = 0; i < 200; i++)
        {
            Array.Copy(source, depths, count);
            watch.Start();
            ParticleBlend.BackToFront(depths, order, count);
            watch.Stop();
        }
        double ms = watch.Elapsed.TotalMilliseconds / 200;
        output.WriteLine($"{count} quads sorted in {ms:F3} ms");
        Assert.True(ms < 10, $"{ms} ms");
    }
}
