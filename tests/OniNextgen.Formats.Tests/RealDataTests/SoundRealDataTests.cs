using System.Security.Cryptography;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>Samples and sound records of both sets against docs/formats/sound.md §10 (test oracles).</summary>
public class SoundRealDataTests
{
    private static readonly OniNextgen.Formats.Domain.LoadOptions Strict = new() { Strict = true };

    private static string PcmMd5(short[] pcm)
    {
        var bytes = new byte[pcm.Length * 2];
        Buffer.BlockCopy(pcm, 0, bytes, 0, bytes.Length);
        return Convert.ToHexString(MD5.HashData(bytes)).ToLowerInvariant();
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_samples_decode_to_the_surveyed_frames()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var library = SoundLibraryLoader.Load(data, 1, Strict);

            var info = library.SampleInfo("c00_01_01shinatama.aif")!;
            Assert.Equal((SoundFormat.MsAdpcm, 1, 22050, 512, 1012, 17489, 94),
                (info.Format, info.Channels, info.SampleRate, info.BlockAlign, info.SamplesPerBlock, info.DataSize, info.DurationTicks));
            Assert.Equal(SoundPayloads.StandardCoefficients, info.Coefficients);
            var shinatama = library.Sample("c00_01_01shinatama.aif")!;
            Assert.Equal(34_558, shinatama.Frames);
            Assert.Equal(Enumerable.Repeat((short)-84, 6), shinatama.Pcm[..6]);
            Assert.Equal(17796, shinatama.Pcm.Max(s => Math.Abs((int)s)));
            Assert.StartsWith("18399a8fd402", PcmMd5(shinatama.Pcm));

            Assert.Equal(new short[] { -921, -1995, -1870, -865, 78, 1133 }, library.Sample("ac2lp1.aif")!.Pcm[..6]);
            Assert.Equal(54_122, library.Sample("ac2lp1.aif")!.Frames);

            var atm = library.Sample("atm_low1_lp.aif")!;
            Assert.Equal((2, 22050, 76_252, 207), (atm.Channels, atm.SampleRate, atm.Frames, atm.DurationTicks));
            Assert.Equal(1024, library.SampleInfo("atm_low1_lp.aif")!.BlockAlign);
            Assert.Equal(new short[] { 1626, 522, 1506, 318, 1464, 179 }, atm.Pcm[..6]);

            var comguy = library.SampleInfo("c18_69_21comguy.aif")!;
            Assert.Equal((1, 44100, 1024, 2036, 20280, 54),
                (comguy.Channels, comguy.SampleRate, comguy.BlockAlign, comguy.SamplesPerBlock, comguy.DataSize, comguy.DurationTicks));
            Assert.Equal(40_320, library.Sample("c18_69_21comguy.aif")!.Frames);
            Assert.Empty(library.Warnings);
        }
    }

    [RealDataFact(RealData.AeVar)]
    public void Ae_level_14_adds_a_pcm_sample_and_replaces_the_gears_group()
    {
        using var data = GameData.Open(Environment.GetEnvironmentVariable(RealData.AeVar)!);
        using var library = SoundLibraryLoader.Load(data, 14, Strict);

        var gears = library.Sample("gears.aif")!;
        Assert.Equal((SoundFormat.Pcm, 1, 44100, 198_656, 270),
            (library.SampleInfo("gears.aif")!.Format, gears.Channels, gears.SampleRate, gears.Frames, gears.DurationTicks));
        var group = library.Group("gears")!;
        Assert.Equal((2f, "gears.aif"), (group.Volume, Assert.Single(group.Permutations).Sample));
        using var level1 = SoundLibraryLoader.Load(data, 1, Strict);
        Assert.False(level1.HasSample(level1.Group("gears")!.Permutations[0].Sample));
    }

    [RealDataFact(RealData.VanillaVar)]
    public void Vanilla_prefers_level0_copies_and_skips_the_empty_sample()
    {
        using var data = GameData.Open(Environment.GetEnvironmentVariable(RealData.VanillaVar)!);
        using var library = SoundLibraryLoader.Load(data, 1, Strict);

        Assert.Equal(140, library.SampleInfo("c00_01_29shinatama.aif")!.DurationTicks);
        Assert.False(library.HasSample("c00_01_45shinatama.wav"));
        Assert.True(library.HasSample("c00_01_45shinatama.aif"));
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_sample_header_stores_its_length_in_ticks()
    {
        var vanillaCounts = new Dictionary<int, int>
        {
            [0] = 796, [1] = 567, [2] = 432, [3] = 418, [4] = 423, [6] = 413, [8] = 529, [9] = 503, [10] = 597, [11] = 531,
            [12] = 263, [13] = 352, [14] = 575, [18] = 501, [19] = 529,
        };
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            int checkedCount = 0;
            foreach (int level in data.LevelNumbers.Prepend(0))
            {
                using var files = data.OpenFiles(level);
                var headers = files.Level.Instances.Where(d => d.Tag == Sndd.Id && !d.IsPlaceholder)
                    .Select(d => Sndd.Read(new InstanceRef(files.Level, d.Index))).ToList();
                int expected = set == "ae" ? level switch { 0 => 2393, 14 => 1, _ => 0 } : vanillaCounts[level];
                Assert.Equal(expected, headers.Count);
                foreach (var h in headers.Where(h => h.DataSize > 0))
                {
                    int frames = h.Format == SoundFormat.MsAdpcm
                        ? MsAdpcm.FrameCount(h.DataSize, h.Channels, h.BlockAlign, h.SamplesPerBlock)
                        : h.DataSize / (2 * h.Channels);
                    int ticks = (int)((long)frames * 60 / h.SampleRate);
                    Assert.True(ticks == h.DurationTicks || (h.Name == "c01_01_04griffin.aif" && ticks == h.DurationTicks - 1),
                        $"{set} level{level} {h.Name}: {frames} frames = {ticks} ticks, stored {h.DurationTicks}");
                    checkedCount++;
                }
            }
            // One empty sample in each set (c00_01_45shinatama.wav: AE level0, vanilla level1).
            Assert.Equal(set == "ae" ? 2393 : 7428, checkedCount);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level0_sound_records_parse_exactly_and_match_the_survey()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var records = Osbd.ReadAll(data.Globals);
            Assert.Equal((1005, 1415, 298), (records.OfType<AmbientSound>().Count(), records.OfType<SoundGroup>().Count(),
                records.OfType<ImpulseSound>().Count()));

            using var library = SoundLibraryLoader.Load(data, 1, Strict);
            var line = library.Ambient("c00_01_18shinatama")!;
            Assert.Equal((6, SoundPriority.Highest, AmbientFlags.InterruptTracksOnStop | AmbientFlags.PlayOnce, 10f),
                (line.Version, line.Priority, line.Flags, line.SphereRadius));
            Assert.Equal((0f, 0f, 10f, 50f, "c00_01_18shinatama", 3), (line.MinElapsed, line.MaxElapsed, line.MinDistance,
                line.MaxDistance, line.Base1, line.Threshold));

            var music = library.Ambient("mus_ambgrv1")!;
            Assert.Equal((4, SoundPriority.Normal, AmbientFlags.None), (music.Version, music.Priority, music.Flags));
            Assert.Equal(("mus_ambgrv1_in", "mus_ambgrv1", "mus_ambgrv1_out"), (music.In, music.Base1, music.Out));
            var segments = library.Group("mus_ambgrv1")!;
            Assert.Equal(2, segments.Channels);
            Assert.Equal(Enumerable.Range(1, 6).Select(i => $"mus_ambgrv1_{i}.aif"), segments.Permutations.Select(p => p.Sample));
            Assert.All(segments.Permutations, p => Assert.Equal(10, p.Weight));
            var closure = library.Closure(new[] { "mus_ambgrv1" }, Array.Empty<string>());
            // The in sound's group plays the first segment; then the six segments and the out sound.
            Assert.Equal(Enumerable.Range(1, 6).Select(i => $"mus_ambgrv1_{i}.aif").Append("mus_ambgrv1_out.aif"), closure);
            Assert.All(closure, s => Assert.True(library.HasSample(s), s));

            Assert.True(library.Group("mus_amasian")!.PreventRepeat);
            var alarm = library.Ambient("alarm_loop")!;
            Assert.Equal((AmbientFlags.InterruptTracksOnStop, 30f, 150f), (alarm.Flags, alarm.MinDistance, alarm.MaxDistance));
            var land = library.Impulse("kon_land_con")!;
            Assert.Equal((3, "kon_land_con", SoundPriority.Normal, 10f, 100f), (land.Version, land.Group, land.Priority,
                land.MinDistance, land.MaxDistance));

            Assert.Equal(94, library.DialogueTicks("c00_01_01shinatama"));
            Assert.Equal(library.DialogueTicks("c00_01_106shinatama"), library.DialogueTicks("c00_01_106Shinatama"));
        }
    }

    [FfmpegFact(RealData.AeVar, RealData.VanillaVar)]
    public void Our_decoder_equals_ffmpeg_adpcm_ms_bit_for_bit()
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var library = SoundLibraryLoader.Load(data, 1, Strict);
            using var temp = new TempDir();
            foreach (var name in new[] { "c00_01_01shinatama.aif", "atm_low1_lp.aif", "c18_69_21comguy.aif" })
            {
                var header = library.SampleInfo(name)!;
                var wav = temp.Write(name + ".wav", WavWriter.Write(header, library.SampleBytes(name)!));
                Assert.Equal(WavWriter.DecodeWithFfmpeg(wav), library.Sample(name)!.Pcm);
            }
        }
    }
}
