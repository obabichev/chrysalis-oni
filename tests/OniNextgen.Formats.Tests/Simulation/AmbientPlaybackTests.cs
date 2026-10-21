using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Ambient as pure logic: stages, segment picks, PreventRepeat, stop and detail timing (sound.md §6.4, §6.5).</summary>
public class AmbientPlaybackTests
{
    private static SoundLibrary Library(params SoundRecord[] records) => SoundLibraries.Of(records);

    private static readonly SoundGroup In = SoundLibraries.Group("m_in", "m_in.aif");
    private static readonly SoundGroup Out = SoundLibraries.Group("m_out", "m_out.aif");
    private static readonly SoundGroup Body = SoundLibraries.Group("m", true, "m1.aif", "m2.aif", "m3.aif");

    [Fact]
    public void Music_plays_in_then_loops_the_body_then_after_stop_finishes_the_segment_and_plays_out()
    {
        var music = SoundLibraries.Music("m", "m_in", "m_out");
        var p = new AmbientPlayback(music, Library(music, In, Out, Body), new Random(1));
        Assert.Equal(AmbientStage.In, p.Stage);
        Assert.Equal("m_in.aif", p.Next(1));
        var body = Enumerable.Range(0, 40).Select(_ => p.Next(1)).ToList();
        Assert.All(body, s => Assert.StartsWith("m", s));
        Assert.Equal(3, body.Distinct().Count());
        Assert.All(body.Zip(body.Skip(1)), pair => Assert.NotEqual(pair.First, pair.Second));   // PreventRepeat
        Assert.Null(p.Next(2));                                   // no base track 2
        p.Stop();
        Assert.Equal(AmbientStage.Body, p.Stage);                 // the current segment finishes first
        Assert.Equal("m_out.aif", p.Next(1));
        Assert.True(p.Done);
        Assert.Null(p.Next(1));
    }

    [Fact]
    public void Play_once_plays_one_segment_per_track_and_interrupt_on_stop_goes_to_the_out_sound_at_once()
    {
        var line = SoundLibraries.Music("m", outSound: "m_out", flags: AmbientFlags.PlayOnce, base2: "m_in");
        var p = new AmbientPlayback(line, Library(line, In, Out, Body), new Random(2));
        Assert.Equal(AmbientStage.Body, p.Stage);
        Assert.NotNull(p.Next(1));
        Assert.Equal("m_in.aif", p.Next(2));
        Assert.Null(p.Next(2));
        Assert.Equal("m_out.aif", p.Next(1));
        Assert.True(p.Done);

        var cut = SoundLibraries.Music("m", outSound: "m_out", flags: AmbientFlags.InterruptTracksOnStop);
        var q = new AmbientPlayback(cut, Library(cut, Out, Body), new Random(3));
        q.Next(1);
        q.Stop();
        Assert.True(q.CutsOnStop);
        Assert.Equal(AmbientStage.Out, q.Stage);
        Assert.Equal("m_out.aif", q.Next(1));
    }

    [Fact]
    public void Picks_follow_the_weights_and_detail_sounds_wait_between_min_and_max_seconds()
    {
        var weighted = new SoundGroup("w", 6, 1, 1, false, 1, new[]
        {
            new SoundPermutation(30, 1, 1, 1, 1, "often.aif"), new SoundPermutation(10, 1, 1, 1, 1, "rare.aif"),
        });
        var ambient = SoundLibraries.Music("w", detail: "w", minElapsed: 2, maxElapsed: 5);
        var p = new AmbientPlayback(ambient, Library(ambient, weighted), new Random(4));
        var picks = Enumerable.Range(0, 4000).Select(_ => p.Pick("w")).ToList();
        Assert.InRange(picks.Count(s => s == "often.aif") / 4000f, 0.70f, 0.80f);
        Assert.All(Enumerable.Range(0, 100).Select(_ => p.NextDetailSeconds()), s => Assert.InRange(s, 2, 5));
        Assert.NotNull(p.NextDetail());
        Assert.Null(p.Pick("nothing"));
    }
}
