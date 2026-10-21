using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-SndUnits, R-SndVolume, R-SndVoices, R-PlacedVolumes (sound.md §4, §6.1, §6.2).</summary>
public class SoundMathTests
{
    [Fact]
    public void The_distance_factor_is_linear_between_the_radii_in_feet_times_three()
    {
        Assert.Equal(1, SoundMath.DistanceFactor(30, 10, 50));
        Assert.Equal(0.5f, SoundMath.DistanceFactor(90, 10, 50), 5);
        Assert.Equal(0, SoundMath.DistanceFactor(150, 10, 50));
        Assert.Equal(0, SoundMath.DistanceFactor(400, 10, 50));
    }

    [Fact]
    public void Volume_becomes_decibels_as_the_windows_build_did()
    {
        Assert.Equal(-16.65f, SoundMath.ToDecibels(0.5f), 3);
        Assert.Equal(0, SoundMath.ToDecibels(1), 5);
        Assert.Equal(float.NegativeInfinity, SoundMath.ToDecibels(0.05f));
        Assert.Equal(float.NegativeInfinity, SoundMath.ToDecibels(0));
        Assert.Equal(6, SoundMath.ToDecibels(2));
    }

    [Fact]
    public void Voices_are_stolen_in_the_originals_order()
    {
        var pool = new VoicePool(3);
        Assert.Equal(0, pool.Take(SoundPriority.Normal, 1, 1));
        Assert.Equal(1, pool.Take(SoundPriority.Low, 1, 0.8f));
        Assert.Equal(2, pool.Take(SoundPriority.Highest, 2, 1));
        // Full: a Normal sound takes the Low voice (lower priority) first.
        Assert.Equal(1, pool.Take(SoundPriority.Normal, 1, 1));
        // Then an equal-priority voice that is quiet (≤ 0.1).
        pool.SetVolume(0, 0.05f);
        Assert.Equal(0, pool.Take(SoundPriority.Normal, 1, 1));
        // Then the quietest of lower-or-equal priority.
        pool.SetVolume(1, 0.5f);
        Assert.Equal(1, pool.Take(SoundPriority.Normal, 1, 1));
        // Nothing lower than Highest may take a Highest voice; a Low sound finds nothing.
        Assert.Null(pool.Take(SoundPriority.Low, 1, 1));
        pool.Release(2);
        Assert.Equal(2, pool.Take(SoundPriority.Low, 1, 1));
        Assert.Equal(3, pool.Busy);
        Assert.Equal(32, new VoicePool().Count);
    }

    [Fact]
    public void A_kept_voice_music_or_a_script_ambient_is_never_stolen()
    {
        var pool = new VoicePool(2);
        Assert.Equal(0, pool.Take(SoundPriority.Highest, 2, 0.05f, keep: true));
        Assert.Equal(1, pool.Take(SoundPriority.Highest, 1, 1));
        // A Highest line takes the other Highest voice, never the kept one (though quieter).
        Assert.Equal(1, pool.Take(SoundPriority.Highest, 1, 1));
        pool.Release(1);
        Assert.Equal(1, pool.Take(SoundPriority.Highest, 1, 1, keep: true));
        Assert.Null(pool.Take(SoundPriority.Highest, 1, 1));
        pool.Release(0);
        Assert.Equal(0, pool.Take(SoundPriority.Low, 1, 1));   // released, the voice is free again
    }

    private static PlacedSound Box(string ambient) =>
        new(1, new Vector3(100, 0, 0), Vector3.Zero, ambient, SoundVolumeShape.Box, new Vector3(-10, -10, -10), new Vector3(10, 10, 10), 0, 0, 1, 1);

    private static PlacedSound Sphere(string ambient, float volume = 1) =>
        new(2, new Vector3(-100, 0, 0), Vector3.Zero, ambient, SoundVolumeShape.Sphere, Vector3.Zero, Vector3.Zero, 10, 25, volume, 1);

    [Fact]
    public void A_box_fades_in_and_out_over_120_ticks_on_the_quadratic_curves()
    {
        var mixer = new PlacedVolumeMixer(new[] { Box("room") });
        var inside = new Vector3(105, 0, 0);
        float Level(Vector3 at) => mixer.Step(at, 0).SingleOrDefault().Volume;
        for (int t = 1; t < 60; t++) Level(inside);
        Assert.Equal(0.75f, Level(inside), 3);              // 1 − ((60 − 120)/120)²
        for (int t = 61; t < 120; t++) Level(inside);
        Assert.Equal(1, Level(inside), 3);
        Assert.Equal(1 - 1 / 14400f, Level(Vector3.Zero), 4);   // out: 1 − (1/120)²
        for (int t = 2; t < 60; t++) Level(Vector3.Zero);
        Assert.Equal(0.75f, Level(Vector3.Zero), 3);        // 1 − (60/120)²
        for (int t = 61; t <= 120; t++) Level(Vector3.Zero);
        Assert.Empty(mixer.Step(Vector3.Zero, 0));
    }

    [Fact]
    public void A_sphere_eases_toward_its_distance_volume_by_at_most_005_per_update()
    {
        var mixer = new PlacedVolumeMixer(new[] { Sphere("hum", volume: 0.5f) });
        var near = new Vector3(-100, 0, 0);
        Assert.Equal(0.025f, mixer.Step(near, 0).Single().Volume, 5);   // 0.05 × the object's 0.5
        for (int i = 0; i < 30; i++) mixer.Step(near, 0);
        Assert.Equal(0.5f, mixer.Step(near, 0).Single().Volume, 5);
        var halfway = new Vector3(-100 + 52.5f, 0, 0);                   // between 30 and 75 units: 0.5
        for (int i = 0; i < 20; i++) mixer.Step(halfway, 0);
        Assert.Equal(0.25f, mixer.Step(halfway, 0).Single().Volume, 4);
    }
}
