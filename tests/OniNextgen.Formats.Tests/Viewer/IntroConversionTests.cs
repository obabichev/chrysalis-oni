using OniNextgen.Formats.Tests.Support;
using OniNextgen.Game;

namespace OniNextgen.Formats.Tests.Viewer;

/// <summary>The videos' conversion (R-VIDEO; milestone 6: the intro and the outro): its arguments, its files, failures and the timeout.</summary>
public class IntroConversionTests
{
    [Fact]
    public void The_arguments_convert_to_theora_and_vorbis_into_the_given_file()
    {
        var args = IntroConversion.Arguments("in.bik", "out.ogv");
        Assert.Equal(new[] { "-i", "in.bik" }, args.SkipWhile(a => a != "-i").Take(2));
        Assert.Contains("libtheora", args);
        Assert.Contains("libvorbis", args);
        Assert.Equal("out.ogv", args[^1]);
    }

    [Fact]
    public void Each_run_writes_its_own_temporary_ogv_file_next_to_the_output()
    {
        string a = IntroConversion.TempPath("/x/video/intro.ogv"), b = IntroConversion.TempPath("/x/video/intro.ogv");
        Assert.NotEqual(a, b);
        Assert.StartsWith("/x/video/intro.ogv.", a);
        Assert.EndsWith(".ogv", a);
    }

    [Fact]
    public void Every_video_has_its_own_cache_file_and_log_name()
    {
        Assert.Equal("intro.ogv", IntroConversion.CacheName("intro.bik"));
        Assert.Equal("outro.ogv", IntroConversion.CacheName("outro.bik"));
        Assert.Equal("outro.ogv", IntroConversion.CacheName("OUTRO.BIK"));
        Assert.Equal("intro", IntroConversion.VideoName("/data/GameDataFolder/intro.bik"));
        Assert.Equal("outro", IntroConversion.VideoName("outro.bik"));
    }

    /// <summary>A stand-in for ffmpeg: a shell script that runs <paramref name="body"/> with ffmpeg's arguments.</summary>
    private static string FakeFfmpeg(TempDir dir, string body)
    {
        string path = dir.Write("ffmpeg.sh", System.Text.Encoding.ASCII.GetBytes("#!/bin/sh\n" + body + "\n"));
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return path;
    }

    [Fact]
    public void A_successful_run_moves_the_file_into_place_and_a_failed_one_leaves_nothing()
    {
        if (OperatingSystem.IsWindows()) return;
        using var dir = new TempDir();
        string output = Path.Combine(dir.Path, "video", "intro.ogv");
        var log = new List<string>();
        // The last argument is the output; lots of stderr must not stall the run.
        string ok = FakeFfmpeg(dir, "for a; do out=$a; done\ni=0; while [ $i -lt 2000 ]; do echo 'noise noise noise noise noise noise' >&2; i=$((i+1)); done\necho video > \"$out\"");
        Assert.True(IntroConversion.Run("in.bik", output, log.Add, ok));
        Assert.Equal("video\n", File.ReadAllText(output));
        Assert.Equal(new[] { output }, Directory.GetFiles(Path.GetDirectoryName(output)!));

        File.Delete(output);
        string failing = FakeFfmpeg(dir, "for a; do out=$a; done\necho half > \"$out\"\necho broken >&2\nexit 1");
        Assert.False(IntroConversion.Run("in.bik", output, log.Add, failing));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(output)!));
        Assert.Contains("broken", log[^1]);
        Assert.False(IntroConversion.Run("in.bik", output, log.Add, Path.Combine(dir.Path, "no-such-ffmpeg")));
    }

    [Fact]
    public void A_run_past_the_timeout_is_killed_and_given_up()
    {
        if (OperatingSystem.IsWindows()) return;
        using var dir = new TempDir();
        string output = Path.Combine(dir.Path, "video", "intro.ogv");
        var log = new List<string>();
        string slow = FakeFfmpeg(dir, "for a; do out=$a; done\necho half > \"$out\"\nexec sleep 30");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.False(IntroConversion.Run("in.bik", output, log.Add, slow, TimeSpan.FromMilliseconds(500)));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(output)!));
        Assert.Contains("longer than", log[^1]);
    }
}
