using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The sound player's group picks: weights, PreventRepeat, volume and pitch per play (sound.md §6.2, §6.4; R-SndRng).</summary>
public class GroupPickerTests
{
    private static readonly SoundGroup Loud = new("loud", 6, 3, 0.5f, true, 1, new[]
    {
        new SoundPermutation(10, 0.5f, 1, 0.8f, 1.2f, "a.aif"), new SoundPermutation(10, 2.5f, 3, 1, 1, "b.aif"),
    });

    [Fact]
    public void A_pick_names_the_group_and_permutation_and_never_repeats_with_prevent_repeat()
    {
        var picker = new GroupPicker(SoundLibraries.Of(new SoundRecord[] { Loud }), new Random(5));
        var picks = Enumerable.Range(0, 200).Select(_ => picker.Pick("LOUD")).ToList();
        Assert.All(picks, p => Assert.Same(Loud, p!.Value.Group));
        Assert.All(picks.Zip(picks.Skip(1)), pair => Assert.NotEqual(pair.First!.Value.Permutation, pair.Second!.Value.Permutation));
        Assert.Null(picker.Pick("missing"));
        Assert.Null(picker.Pick(null));
    }

    [Fact]
    public void Volume_and_pitch_are_random_in_the_permutation_range_times_the_group_each_factor_at_most_2()
    {
        var picker = new GroupPicker(SoundLibraries.Of(new SoundRecord[] { Loud }), new Random(6));
        var quiet = Loud.Permutations[0];
        var volumes = Enumerable.Range(0, 500).Select(_ => picker.Volume(Loud, quiet)).ToList();
        Assert.All(volumes, v => Assert.InRange(v, 0.5f * 2, 1 * 2));   // the group's 3 counts as 2
        Assert.True(volumes.Max() - volumes.Min() > 0.5f);
        Assert.All(Enumerable.Range(0, 100).Select(_ => picker.Volume(Loud, Loud.Permutations[1])), v => Assert.Equal(4, v, 3));
        var pitches = Enumerable.Range(0, 500).Select(_ => picker.Pitch(Loud, quiet)).ToList();
        Assert.All(pitches, p => Assert.InRange(p, 0.8f * 0.5f, 1.2f * 0.5f));
    }

    [Fact]
    public void Ambient_playback_tells_which_group_and_permutation_it_picked_last()
    {
        var music = SoundLibraries.Music("loud");
        var p = new AmbientPlayback(music, SoundLibraries.Of(new SoundRecord[] { music, Loud }), new Random(7));
        string? sample = p.Next(1);
        Assert.Equal(sample, p.Picked!.Value.Permutation.Sample);
        Assert.Same(Loud, p.Picked.Value.Group);
    }
}
