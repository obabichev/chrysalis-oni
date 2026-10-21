using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Domain;

public class SoundLibraryTests
{
    // One 10-byte mono block (8 frames) at 22.05 kHz; its stored duration is ⌊8 × 60 / 22050⌋ = 0, so tests pass their own.
    private static readonly byte[] Block = { 5, 16, 0, 0xD4, 0xFE, 0x9C, 0xFF, 0x7F, 0x08, 0x00 };

    /// <summary>
    /// level0: samples line.aif (90 ticks) and shared.aif (40 ticks), the line's ambient/group, a music ambient with in,
    /// base and out groups, an impulse with an alternate, and a group naming a missing sample.
    /// level1: its own copy of shared.aif (77 ticks, level0 must win), an empty sample, a PCM sample and a replacement
    /// for level0's group "gears".
    /// </summary>
    private static TempDir Folder()
    {
        var dir = new TempDir();
        var raw0 = new RawBlob();
        var g = new DatFileBuilder();
        g.Add("SNDD", "SNDDline.aif", SoundPayloads.SnddInstance(raw0, Block, SoundFormat.MsAdpcm, 1, 22050, 10, 8, 90));
        g.Add("SNDD", "SNDDshared.aif", SoundPayloads.SnddInstance(raw0, Block, SoundFormat.MsAdpcm, 1, 22050, 10, 8, 40));
        void Osbd(DatFileBuilder b, RawBlob raw, string name, byte[] blob) => b.Add("OSBD", name, SoundPayloads.OsbdInstance(raw, blob));
        Osbd(g, raw0, "OSBDc00_01_01Line.amb", SoundPayloads.Ambient(6, SoundPriority.Highest, AmbientFlags.PlayOnce, base1: "c00_01_01line"));
        Osbd(g, raw0, "OSBDc00_01_01line.grp", SoundPayloads.Group(6, 1, permutations: SoundPayloads.Permutation("line.aif")));
        Osbd(g, raw0, "OSBDmus_test.amb", SoundPayloads.Ambient(4, SoundPriority.Normal, AmbientFlags.None,
            inSound: "mus_test_in", base1: "mus_test", outSound: "mus_test_out"));
        Osbd(g, raw0, "OSBDmus_test_in.grp", SoundPayloads.Group(6, 2, permutations: SoundPayloads.Permutation("line.aif")));
        Osbd(g, raw0, "OSBDmus_test.grp", SoundPayloads.Group(6, 2, permutations: new[]
            { SoundPayloads.Permutation("shared.aif"), SoundPayloads.Permutation("nowhere.aif") }));
        Osbd(g, raw0, "OSBDmus_test_out.grp", SoundPayloads.Group(6, 2, permutations: SoundPayloads.Permutation("shared.aif")));
        Osbd(g, raw0, "OSBDkick.imp", SoundPayloads.Impulse(6, "kick", SoundPriority.Normal, alternateThreshold: 2, alternate: "kick_alt"));
        Osbd(g, raw0, "OSBDkick_alt.imp", SoundPayloads.Impulse(6, "kick_alt", SoundPriority.Normal));
        Osbd(g, raw0, "OSBDkick.grp", SoundPayloads.Group(6, 1, permutations: SoundPayloads.Permutation("line.aif")));
        Osbd(g, raw0, "OSBDkick_alt.grp", SoundPayloads.Group(6, 1, permutations: SoundPayloads.Permutation("alt.aif")));
        Osbd(g, raw0, "OSBDgears.grp", SoundPayloads.Group(6, 1, permutations: SoundPayloads.Permutation("missing_gears.aif")));

        var raw1 = new RawBlob();
        var l = new DatFileBuilder();
        l.Add("SNDD", "SNDDshared.aif", SoundPayloads.SnddInstance(raw1, Block, SoundFormat.MsAdpcm, 1, 22050, 10, 8, 77));
        l.Add("SNDD", "SNDDempty.wav", SoundPayloads.SnddInstance(raw1, Array.Empty<byte>(), SoundFormat.MsAdpcm, 1, 22050, 10, 8, 0));
        l.Add("SNDD", "SNDDgears.aif", SoundPayloads.SnddInstance(raw1, new byte[] { 1, 0, 2, 0, 3, 0 }, SoundFormat.Pcm, 1, 44100, 2, 0, 0));
        Osbd(l, raw1, "OSBDgears.grp", SoundPayloads.Group(6, 1, volume: 2, permutations: SoundPayloads.Permutation("gears.aif")));

        File.WriteAllBytes(Path.Combine(dir.Path, "level0_Final.dat"), g.Build());
        File.WriteAllBytes(Path.Combine(dir.Path, "level0_Final.raw"), raw0.ToArray());
        File.WriteAllBytes(Path.Combine(dir.Path, "level1_Final.dat"), l.Build());
        File.WriteAllBytes(Path.Combine(dir.Path, "level1_Final.raw"), raw1.ToArray());
        return dir;
    }

    [Fact]
    public void Records_are_found_ignoring_case_and_the_level_replaces_level0()
    {
        using var dir = Folder();
        using var data = GameData.Open(dir.Path);
        using var library = SoundLibraryLoader.Load(data, 1, new LoadOptions { Strict = true });

        Assert.Equal("c00_01_01Line", library.Ambient("C00_01_01LINE")?.Name);
        Assert.NotNull(library.Group("mus test_in"));                     // spaces read as underscores
        Assert.NotNull(library.Group("c00_01_01line"));
        Assert.Null(library.Impulse("c00_01_01line"));                   // kinds are separate
        Assert.Equal(2f, library.Group("gears")!.Volume);
        Assert.Equal((2, 7, 2), (library.AmbientCount, library.GroupCount, library.ImpulseCount));
    }

    [Fact]
    public void Level0_wins_duplicate_samples_and_empty_samples_are_skipped()
    {
        using var dir = Folder();
        using var data = GameData.Open(dir.Path);
        using var library = SoundLibraryLoader.Load(data, 1);

        Assert.Equal(40, library.SampleInfo("shared.aif")!.DurationTicks);
        Assert.False(library.HasSample("empty.wav"));
        Assert.True(library.HasSample("SHARED.AIF"));
        Assert.Equal(3, library.SampleCount);
    }

    [Fact]
    public void Samples_decode_lazily_once_and_missing_ones_warn_once()
    {
        using var dir = Folder();
        using var data = GameData.Open(dir.Path);
        using var library = SoundLibraryLoader.Load(data, 1);

        var line = library.Sample("line.aif")!;
        Assert.Same(line, library.Sample("line.aif"));
        Assert.Equal((1, 22050, 90, 8), (line.Channels, line.SampleRate, line.DurationTicks, line.Frames));
        Assert.Equal(new short[] { -100, -300, -345, -414, -463, -735, -944, -1099 }, line.Pcm);
        Assert.Equal(new short[] { 1, 2, 3 }, library.Sample("gears.aif")!.Pcm);

        Assert.Null(library.Sample("nowhere.aif"));
        Assert.Null(library.Sample("nowhere.aif"));
        Assert.Equal(new[] { "missing sample nowhere.aif" }, library.Warnings);
    }

    [Fact]
    public void Dialogue_length_is_the_stored_duration_of_base_track_1()
    {
        using var dir = Folder();
        using var data = GameData.Open(dir.Path);
        using var library = SoundLibraryLoader.Load(data, 1);

        Assert.Equal(90, library.DialogueTicks("c00_01_01line"));
        Assert.Equal(40, library.DialogueTicks("mus_test"));
        Assert.Equal(SoundLibrary.DefaultDialogueTicks, library.DialogueTicks("pause"));
        Assert.Equal(SoundLibrary.DefaultDialogueTicks, library.DialogueTicks("gears_amb"));
    }

    [Fact]
    public void The_closure_follows_ambients_impulses_and_alternates_to_sample_names()
    {
        using var dir = Folder();
        using var data = GameData.Open(dir.Path);
        using var library = SoundLibraryLoader.Load(data, 1);

        var closure = library.Closure(new[] { "mus_test", "C00_01_01LINE", "no_such_ambient" }, new[] { "kick", "kick" });

        Assert.Equal(new[] { "line.aif", "shared.aif", "nowhere.aif", "alt.aif" }, closure);
        Assert.Equal(new[] { "missing ambient sound no_such_ambient" }, library.Warnings);
        library.Preload(closure);
        Assert.Contains("missing sample nowhere.aif", library.Warnings);
        Assert.Contains("missing sample alt.aif", library.Warnings);
    }

    [Fact]
    public void The_empty_library_has_nothing_and_never_throws()
    {
        Assert.Null(SoundLibrary.Empty.Ambient("x"));
        Assert.Equal(SoundLibrary.DefaultDialogueTicks, SoundLibrary.Empty.DialogueTicks("x"));
        Assert.Empty(SoundLibrary.Empty.Closure(Array.Empty<string>(), Array.Empty<string>()));
    }
}
