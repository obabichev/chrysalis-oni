using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace OniNextgen.Game;

/// <summary>
/// The videos' ffmpeg conversion, without Godot (R-VIDEO, spec §7.23; <c>IntroVideo</c> plays the result; milestone 6:
/// the intro and the outro, each into its own cached file, <see cref="CacheName"/>):
/// ffmpeg writes a uniquely named temporary file next to the output, which is moved into place only when ffmpeg
/// succeeded, so a failed, killed or concurrent run never leaves a corrupt cached video. Its output is drained as it
/// comes (no pipe can fill up and stall it), and a run longer than <see cref="Timeout"/> is killed and given up (ours).
/// </summary>
public static class IntroConversion
{
    /// <summary>A conversion still running after this long is killed; the intro is skipped (ours; the file takes seconds).</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(120);

    /// <summary>The cached file of a data video (<c>intro.bik</c> → <c>intro.ogv</c>, <c>outro.bik</c> → <c>outro.ogv</c>).</summary>
    public static string CacheName(string binkName) => VideoName(binkName) + ".ogv";

    /// <summary>The video's name in the log lines (<c>intro</c>, <c>outro</c>): its file name without the extension, in lower case.</summary>
    public static string VideoName(string binkPath) => Path.GetFileNameWithoutExtension(binkPath).ToLowerInvariant();

    /// <summary>The ffmpeg arguments of the conversion (input, output).</summary>
    public static string[] Arguments(string input, string output) =>
        new[] { "-y", "-loglevel", "error", "-i", input, "-c:v", "libtheora", "-q:v", "7", "-c:a", "libvorbis", "-q:a", "5", output };

    /// <summary>A temporary file of its own next to <paramref name="output"/> (ending in <c>.ogv</c>, so ffmpeg picks the format).</summary>
    public static string TempPath(string output) => $"{output}.{Guid.NewGuid():N}.part.ogv";

    /// <summary>
    /// Converts <paramref name="input"/> into <paramref name="output"/> with <paramref name="ffmpeg"/>; false (and a
    /// <paramref name="log"/> line) when it cannot start, fails or times out.
    /// </summary>
    public static bool Run(string input, string output, Action<string> log, string ffmpeg = "ffmpeg", TimeSpan? timeout = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        string partial = TempPath(output);
        var errors = new List<string>();
        try
        {
            var start = new ProcessStartInfo(ffmpeg) { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false };
            foreach (string argument in Arguments(input, partial)) start.ArgumentList.Add(argument);
            using var process = new Process { StartInfo = start };
            process.OutputDataReceived += (_, _) => { };
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is not null)
                    lock (errors) errors.Add(e.Data);
            };
            if (!process.Start()) return false;
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            if (!process.WaitForExit(timeout ?? Timeout))
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit();
                log($"{VideoName(input)}: not played (ffmpeg took longer than {(timeout ?? Timeout).TotalSeconds:0} s)");
                return false;
            }
            process.WaitForExit();   // the output handlers have run
            if (process.ExitCode != 0 || !File.Exists(partial))
            {
                lock (errors) log($"{VideoName(input)}: not played (ffmpeg exit {process.ExitCode}{(errors.Count > 0 ? ": " + errors[^1] : "")})");
                return false;
            }
            File.Move(partial, output, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException
                                       or UnauthorizedAccessException)
        {
            log($"{VideoName(input)}: not played ({ex.Message})");
            return false;
        }
        finally
        {
            try
            {
                if (File.Exists(partial)) File.Delete(partial);
            }
            catch (IOException)
            {
                // A killed ffmpeg may still hold it on Windows: a stray temporary file, never the cached video.
            }
        }
    }
}
