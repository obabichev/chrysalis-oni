using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Textures;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ParticleClasses;
using A = OniNextgen.Formats.Templates.ParticleActionType;
using E = OniNextgen.Formats.Templates.ParticleEvent;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Which frame of an animated texture shows (docs/formats/textures.md, Animation; particles.md R-TextureFrame).</summary>
public class TextureFrameTests
{
    private static TextureAnimation Anim(int ticks, int frames, TextureFlags flags = TextureFlags.None) => new(ticks, frames, flags);

    private static int[] Frames(TextureAnimation a, int ticks, uint seed = 0)
    {
        var frames = new int[ticks];
        for (int t = 0; t < ticks; t++) frames[t] = a.Frame(t, seed);
        return frames;
    }

    [Fact]
    public void A_plain_animation_loops_at_its_ticks_per_frame()
    {
        Assert.Equal(new[] { 0, 0, 1, 1, 2, 2, 0, 0 }, Frames(Anim(2, 3), 8));
    }

    [Fact]
    public void Ping_pong_plays_forward_then_back_without_doubling_its_ends()
    {
        Assert.Equal(new[] { 0, 1, 2, 3, 2, 1, 0, 1 }, Frames(Anim(1, 4, TextureFlags.AnimPingPong), 8));
        Assert.Equal(new[] { 0, 1, 0, 1 }, Frames(Anim(1, 2, TextureFlags.AnimPingPong), 4));
    }

    [Fact]
    public void Random_start_shifts_the_cycle_by_the_seed_and_keeps_its_order()
    {
        var a = Anim(1, 4, TextureFlags.AnimRandomStart);
        Assert.Equal(new[] { 2, 3, 0, 1 }, Frames(a, 4, seed: 2));
        Assert.Equal(new[] { 3, 0, 1, 2 }, Frames(a, 4, seed: 7));
    }

    [Fact]
    public void Dont_animate_holds_frame_zero_and_with_random_start_one_frame_per_seed()
    {
        Assert.All(Frames(Anim(1, 4, TextureFlags.AnimDontAnimate), 20, seed: 3), f => Assert.Equal(0, f));
        var chosen = Anim(1, 4, TextureFlags.AnimDontAnimate | TextureFlags.AnimRandomStart);
        Assert.All(Frames(chosen, 20, seed: 3), f => Assert.Equal(3, f));
        Assert.Equal(new[] { 0, 1, 2, 3 }, Enumerable.Range(0, 4).Select(s => chosen.Frame(100, (uint)s)).ToArray());
    }

    [Fact]
    public void Random_order_holds_a_frame_for_its_ticks_and_repeats_for_the_same_seed_and_time()
    {
        var a = Anim(3, 15, TextureFlags.AnimRandomOrder);
        var frames = Frames(a, 300, seed: 5);
        Assert.Equal(frames, Frames(a, 300, seed: 5));
        Assert.All(frames, f => Assert.InRange(f, 0, 14));
        for (int t = 0; t < 297; t += 3) Assert.True(frames[t] == frames[t + 1] && frames[t] == frames[t + 2]);
        Assert.True(frames.Distinct().Count() > 5, "the frames should scatter");
        Assert.NotEqual(Frames(a, 3 * 40), Frames(Anim(3, 15, TextureFlags.AnimRandomOrder | TextureFlags.AnimRandomStart), 3 * 40, seed: 5));
    }

    [Fact]
    public void Time_before_the_start_and_odd_data_stay_in_range()
    {
        Assert.Equal(0, Anim(0, 4).Frame(0, 0));
        Assert.Equal(0, Anim(1, 1, TextureFlags.AnimRandomStart | TextureFlags.AnimPingPong).Frame(99, 9));
        Assert.Equal(0, Anim(2, 4).Frame(-5, 0));
    }

    private static CombatWorld LocalClock(string name = "fx") =>
        World(New(name).Life(100).Flags(ParticleFlags1.HasTextureStartTick | ParticleFlags1.HasTextureTick).Build());

    [Fact]
    public void A_class_with_a_texture_start_tick_plays_from_its_birth()
    {
        var a = Anim(2, 8);
        var world = LocalClock();
        world.Run(5);
        var p = world.Spawn("fx");
        Assert.Equal(0, world.Particles.TextureFrame(p, a));
        world.Run(6);
        Assert.Equal(3, world.Particles.TextureFrame(p, a));
    }

    [Fact]
    public void A_class_without_one_follows_the_shared_clock_so_all_of_them_agree()
    {
        var a = Anim(1, 7);
        var world = World(New("fx").Life(100).Build());
        world.Run(5);
        var first = world.Spawn("fx");
        world.Run(3);
        var second = world.Spawn("fx");
        Assert.Equal(8 % 7, world.Particles.TextureFrame(first, a));
        Assert.Equal(world.Particles.TextureFrame(first, a), world.Particles.TextureFrame(second, a));
    }

    [Fact]
    public void Random_start_differs_between_particles_of_one_class_and_is_stable_for_each()
    {
        var a = Anim(6600, 4, TextureFlags.AnimDontAnimate | TextureFlags.AnimRandomStart);
        var world = LocalClock();
        var shards = Enumerable.Range(0, 40).Select(_ => world.Spawn("fx")).ToList();
        var chosen = shards.Select(p => world.Particles.TextureFrame(p, a)).ToList();
        Assert.Equal(4, chosen.Distinct().Count());
        world.Run(30);
        Assert.Equal(chosen, shards.Select(p => world.Particles.TextureFrame(p, a)));
    }

    [Fact]
    public void SetTextureTick_jumps_as_if_the_texture_had_run_that_long_and_runs_on()
    {
        var a = Anim(1, 100);
        var world = World(New("fx").Life(100).Flags(ParticleFlags1.HasTextureStartTick)
            .On(E.Create, A.SetTextureTick, F(40)).Build());
        var p = world.Spawn("fx");
        Assert.Equal(40, world.Particles.TextureFrame(p, a));
        world.Run(3);
        Assert.Equal(43, world.Particles.TextureFrame(p, a));
    }

    [Fact]
    public void Choosing_frames_draws_no_random_numbers_and_changes_no_simulation()
    {
        static CombatWorld Fire(bool look)
        {
            var world = World(New("fx").Life(100).Flags(ParticleFlags1.HasTextureStartTick).Var("v", F(0))
                .On(E.Update, A.AnimateRandom, new[] { "v" }, F(0), F(1), F(60)).Build());
            var p = world.Spawn("fx");
            for (int t = 0; t < 30; t++)
            {
                world.Run(1);
                if (look) world.Particles.TextureFrame(p, new TextureAnimation(1, 4, TextureFlags.AnimRandomOrder | TextureFlags.AnimRandomStart));
            }
            return world;
        }
        var a = Fire(false).Particles.Particles[0];
        var b = Fire(true).Particles.Particles[0];
        Assert.Equal(a.Float("v"), b.Float("v"));
    }
}
