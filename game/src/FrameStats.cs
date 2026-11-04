using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace OniNextgen.Game;

/// <summary>One rendered frame: its real time (ms, start of frame to start of frame), Godot's physics and process times, what was live.</summary>
public readonly record struct FrameSample(double Ms, double PhysicsMs, double ProcessMs, int Particles, int DrawCalls);

/// <summary>
/// --frame-stats=S: frame times over S real seconds after the first settle frames, read with a clock rather than from Godot's
/// delta (its delta smoothing snaps to the display) or its FPS (an average over a second, which hides a single long frame).
/// A window line every 5 seconds says where in the run a bad spot was. It also watches the collector: pauses of every
/// collection seen while measuring. Pure C# so the tests can compile it.
/// </summary>
public sealed class FrameStats
{
    private const double WindowSeconds = 5;
    private readonly int _settle;
    private readonly double _seconds;
    private int _seen;
    private readonly List<FrameSample> _frames = new();
    private readonly List<FrameSample> _window = new();
    private readonly Queue<double> _lastSecond = new();
    private double _elapsedMs, _windowStartMs, _lastSecondMs, _worstSecondFps = double.MaxValue, _worstSecondAt;
    private string? _windowLine;
    private int _collections = -1;
    private readonly int[] _startCounts = new int[3];
    private double _worstPauseMs;
    private TimeSpan _startPause;

    public FrameStats(int settleFrames, double seconds)
    {
        _settle = settleFrames;
        _seconds = seconds;
    }

    /// <summary>One frame; true once the span has been measured.</summary>
    public bool Frame(FrameSample frame)
    {
        if (++_seen <= _settle) return false;
        if (_frames.Count == 0)
        {
            for (int generation = 0; generation < 3; generation++) _startCounts[generation] = GC.CollectionCount(generation);
            _startPause = GC.GetTotalPauseDuration();
        }
        WatchCollector();
        _frames.Add(frame);
        _window.Add(frame);
        _elapsedMs += frame.Ms;
        _lastSecond.Enqueue(frame.Ms);
        _lastSecondMs += frame.Ms;
        while (_lastSecondMs > 1000 && _lastSecond.Count > 1) _lastSecondMs -= _lastSecond.Dequeue();
        if (_elapsedMs >= 1000 && _lastSecond.Count / (_lastSecondMs / 1000) < _worstSecondFps)
        {
            _worstSecondFps = _lastSecond.Count / (_lastSecondMs / 1000);
            _worstSecondAt = _elapsedMs / 1000;
        }
        if (_elapsedMs - _windowStartMs >= WindowSeconds * 1000)
        {
            _windowLine = Line("frame-stats window", _window, (_elapsedMs - _windowStartMs) / 1000) + $" t={Number(_elapsedMs / 1000, 0)}";
            _window.Clear();
            _windowStartMs = _elapsedMs;
        }
        return _elapsedMs >= _seconds * 1000;
    }

    /// <summary>The latest finished window's line, once.</summary>
    public string? TakeWindowLine()
    {
        string? line = _windowLine;
        _windowLine = null;
        return line;
    }

    /// <summary>The whole span.</summary>
    public string Summary()
    {
        string gc = string.Join("/", Enumerable.Range(0, 3).Select(g => GC.CollectionCount(g) - _startCounts[g]));
        return Line("frame-stats", _frames, _elapsedMs / 1000) +
               $" worstsecond={Number(_worstSecondFps == double.MaxValue ? 0 : _worstSecondFps, 0)}@{Number(_worstSecondAt, 0)}" +
               $" gc={gc} gcpause={Number((GC.GetTotalPauseDuration() - _startPause).TotalMilliseconds, 1)} gcworst={Number(_worstPauseMs, 1)}";
    }

    /// <summary>A collection's info is an allocation, so it is read only when the counts moved.</summary>
    private void WatchCollector()
    {
        int collections = GC.CollectionCount(0);   // a collection of any generation counts here too
        if (collections == _collections) return;
        bool first = _collections < 0;
        _collections = collections;
        if (first) return;
        var info = GC.GetGCMemoryInfo(GCKind.Any);
        foreach (var pause in info.PauseDurations) _worstPauseMs = Math.Max(_worstPauseMs, pause.TotalMilliseconds);
    }

    private static string Line(string name, List<FrameSample> frames, double seconds)
    {
        if (frames.Count == 0) return $"{name} frames=0";
        var ms = frames.Select(f => f.Ms).Order().ToList();
        var physics = frames.Select(f => f.PhysicsMs).Order().ToList();
        var process = frames.Select(f => f.ProcessMs).Order().ToList();
        return $"{name} seconds={Number(seconds, 1)} frames={frames.Count} fps={Number(frames.Count / Math.Max(seconds, 0.001), 1)} " +
               $"ms: med={Number(ms[ms.Count / 2], 1)} p99={Number(ms[ms.Count * 99 / 100], 1)} worst={Number(ms[^1], 1)} over16.7={ms.Count(m => m > 1000.0 / 60)} " +
               $"physics: med={Number(physics[physics.Count / 2], 1)} worst={Number(physics[^1], 1)} " +
               $"process: med={Number(process[process.Count / 2], 1)} worst={Number(process[^1], 1)} " +
               $"particles={frames.Max(f => f.Particles)} draws={frames.Max(f => f.DrawCalls)}";
    }

    private static string Number(double value, int decimals) => value.ToString("F" + decimals, CultureInfo.InvariantCulture);
}
