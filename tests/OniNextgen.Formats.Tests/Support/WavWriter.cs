using System.Diagnostics;
using System.Text;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// A WAVE file around a sample's stored bytes, with our own header built from the SNDD fields (WAVE_FORMAT_ADPCM with
/// the coefficient table, or 16-bit PCM). Used only as input for the ffmpeg oracle, in temporary files.
/// </summary>
public static class WavWriter
{
    public static byte[] Write(SnddRecord header, byte[] data)
    {
        var fmt = new BinaryWriter(new MemoryStream());
        bool adpcm = header.Format == SoundFormat.MsAdpcm;
        fmt.Write((ushort)header.Format);
        fmt.Write((ushort)header.Channels);
        fmt.Write(header.SampleRate);
        fmt.Write(adpcm ? (int)((long)header.SampleRate * header.BlockAlign / header.SamplesPerBlock) : header.SampleRate * header.BlockAlign);
        fmt.Write((ushort)header.BlockAlign);
        fmt.Write((ushort)(adpcm ? 4 : 16));
        if (adpcm)
        {
            fmt.Write((ushort)(4 + header.Coefficients.Length * 2));
            fmt.Write((ushort)header.SamplesPerBlock);
            fmt.Write((ushort)(header.Coefficients.Length / 2));
            foreach (var c in header.Coefficients) fmt.Write(c);
        }
        var fmtBytes = ((MemoryStream)fmt.BaseStream).ToArray();

        var w = new BinaryWriter(new MemoryStream());
        w.Write(Encoding.ASCII.GetBytes("RIFF"));
        w.Write(4 + 8 + fmtBytes.Length + 8 + data.Length + (data.Length & 1));
        w.Write(Encoding.ASCII.GetBytes("WAVE"));
        w.Write(Encoding.ASCII.GetBytes("fmt "));
        w.Write(fmtBytes.Length);
        w.Write(fmtBytes);
        w.Write(Encoding.ASCII.GetBytes("data"));
        w.Write(data.Length);
        w.Write(data);
        if ((data.Length & 1) != 0) w.Write((byte)0);
        return ((MemoryStream)w.BaseStream).ToArray();
    }

    /// <summary>The path of <c>ffmpeg</c> on PATH, or null.</summary>
    public static string? Ffmpeg { get; } = FindFfmpeg();

    /// <summary>Decodes a WAVE file with ffmpeg to interleaved 16-bit little-endian PCM at its own rate.</summary>
    public static short[] DecodeWithFfmpeg(string wavPath)
    {
        var start = new ProcessStartInfo(Ffmpeg ?? throw new InvalidOperationException("ffmpeg not found"))
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var a in new[] { "-v", "error", "-i", wavPath, "-f", "s16le", "-acodec", "pcm_s16le", "-" }) start.ArgumentList.Add(a);
        using var process = Process.Start(start)!;
        var output = new MemoryStream();
        var stderr = process.StandardError.ReadToEndAsync();
        process.StandardOutput.BaseStream.CopyTo(output);
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException($"ffmpeg failed: {stderr.Result}");
        var bytes = output.ToArray();
        var pcm = new short[bytes.Length / 2];
        Buffer.BlockCopy(bytes, 0, pcm, 0, pcm.Length * 2);
        return pcm;
    }

    private static string? FindFfmpeg()
    {
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            if (dir.Length == 0) continue;
            foreach (var name in new[] { "ffmpeg", "ffmpeg.exe" })
            {
                var path = Path.Combine(dir, name);
                if (File.Exists(path)) return path;
            }
        }
        return null;
    }
}

/// <summary>A real-data fact that is also skipped when <c>ffmpeg</c> is not on PATH.</summary>
public sealed class FfmpegFactAttribute : FactAttribute
{
    public FfmpegFactAttribute(params string[] requiredVariables)
    {
        var missing = requiredVariables.Where(v => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(v))).ToList();
        if (WavWriter.Ffmpeg is null) missing.Add("ffmpeg on PATH");
        if (missing.Count > 0) Skip = $"needs {string.Join(", ", missing)}";
    }
}
