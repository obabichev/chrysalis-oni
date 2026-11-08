using System.Globalization;

namespace OniNextgen.Simulation;

/// <summary>
/// Spec §8.5, §8.7: chooses save moments (seeded, and any coverage row live with fewer than RowTarget saves), runs a window
/// taping the input, then asks the host to restore and replay it, comparing hash by hash and bytes at the end.
/// </summary>
/// <remarks>
/// The host (Play) calls <see cref="AfterRunTick"/> after every physics frame that stepped the world, and while
/// <see cref="Replaying"/> replays the tape frame by frame instead of running the harness, calling <see cref="AfterReplayTick"/>
/// after each. The replay's frame <c>i</c> must give the hash the run's frame <c>i</c> gave, and the last the same bytes.
/// </remarks>
public sealed class SaveCheck(int seed, int windowTicks)
{
    public const int RowTarget = 2;

    private const string RemovedFighter = "removed-fighter";

    /// <summary>
    /// Ours, beside spec §8.7's rows: states the carried review items ask to see live at a save on a real level, counted and
    /// judged as the rows are. <c>player-talk</c>: her conversation with a neutral is running (lines, she is driven);
    /// <c>console-hold</c>: the console's hold drives her; <c>turret-aiming</c>: an active turret aims at someone;
    /// <c>laser-on</c>: an active laser trigger shows its beam; <c>ai-fighting</c>: a scripted AI is in combat with her.
    /// </summary>
    public static readonly IReadOnlyList<string> ExtraRows = new[] { "player-talk", "console-hold", "turret-aiming", "laser-on", "ai-fighting" };

    /// <summary>Every row of the table: spec §8.7's, then <see cref="ExtraRows"/>.</summary>
    public static IReadOnlyList<string> AllRows { get; } = SaveCoverage.Rows.Concat(ExtraRows).ToList();

    private readonly Random _random = new(seed);
    private readonly Dictionary<string, int> _cover = AllRows.ToDictionary(r => r, _ => 0);
    private readonly List<ulong> _hashes = new();
    private int _nextAt = 300, _windows, _mismatches;
    private Snapshot? _saved;
    private byte[]? _endBytes, _firstBytes;
    // The window's frames as runs of the tape's inputs (start, count), and the next action to replay.
    private readonly List<(int Start, int Count)> _frames = new();
    private int _nextAction;

    public SaveTape? Tape { get; private set; }

    /// <summary>
    /// A window parted: a name for it (<c>w12-end</c>, <c>w12-first</c>), the run's snapshot and the replay's, without the host section (a host may keep
    /// them to compare in a test).
    /// </summary>
    public Action<string, byte[], byte[]>? Mismatched { get; set; }

    /// <summary>A developer's aid: the world's bytes after this tick, in the run and in its replay, go to <see cref="Mismatched"/> (named <c>tTICK</c>).</summary>
    public int? TraceTick { get; set; }

    private byte[]? _traceBytes;
    public bool Replaying { get; private set; }
    public IReadOnlyDictionary<string, int> Cover => _cover;
    public int Windows => _windows;
    public int Mismatches => _mismatches;

    /// <summary>The ticks the windows replayed, all of them (the run line's <c>ticks</c> is the harness's).</summary>
    public int ReplayedTicks { get; private set; }

    /// <summary>The rows live in <paramref name="world"/> now: spec §8.7's and ours.</summary>
    public static IEnumerable<string> Live(LevelWorld world) => SaveCoverage.Live(world).Concat(LiveExtra(world));

    private static IEnumerable<string> LiveExtra(LevelWorld world)
    {
        if (world.Neutrals.Talking) yield return "player-talk";
        if (world.Player is { Driver: { } driver } && driver == world.Consoles.HoldBrain) yield return "console-hold";
        if (world.Turrets.All.Any(t => t.Active && t.Target is not null)) yield return "turret-aiming";
        if (world.System<LaserTriggers>().All.Any(l => l.Active && l.LaserOn)) yield return "laser-on";
        if (world.Player is { } her && world.Ai.Ais.Any(a => a.Brain.State == AiState.Combat && a.Brain.Ai.CombatTarget == her)) yield return "ai-fighting";
    }

    /// <summary>
    /// After a tick of the run: opens a window at a save moment, or closes one and returns the snapshot to restore. <paramref name="last"/>: the
    /// run ends with this tick (its level was won or lost): an open window closes now, shorter, rather than going unchecked; none opens.
    /// </summary>
    public Snapshot? AfterRunTick(LevelWorld world, Func<Snapshot> capture, Action<string> print, bool last = false)
    {
        if (Tape is null && last) return null;
        if (Tape is null)
        {
            // removed-fighter: not "a fighter has ever left" (that stays true for the rest of the level), but the save wrote a ghost of one.
            var live = Live(world).Where(r => r != RemovedFighter).ToList();
            bool wanted = live.Any(r => _cover[r] < RowTarget) || world.Tick >= _nextAt;
            if (!wanted || !AutosaveFree(world)) return null;
            _saved = capture();
            if (_saved.GhostFighters > 0) live.Add(RemovedFighter);
            foreach (string row in live) _cover[row]++;
            print($"saves open window={_windows + 1} tick={world.Tick} live={(live.Count == 0 ? "-" : string.Join(",", live))}");
            Tape = new SaveTape();
            world.Tape = Tape;
            _hashes.Clear();
            _nextAt = world.Tick + _random.Next(600, 2400);
            return null;
        }
        _hashes.Add(world.StateHash());
        if (world.Tick == TraceTick) _traceBytes = WorldBytes(capture());
        // The world after the window's first tick, kept whole: a replay that parts at once (a missed push, the settling) says where.
        if (_hashes.Count == 1) _firstBytes = WorldBytes(capture());
        if (_hashes.Count < windowTicks && !last) return null;
        world.Tape = null;
        _endBytes = WorldBytes(capture());
        Replaying = true;
        _windows++;
        _frames.Clear();
        _nextAction = 0;
        var inputs = Tape.Inputs;
        for (int i = 0; i < inputs.Count; i++)
            if (i == 0 || inputs[i].Frame != inputs[i - 1].Frame) _frames.Add((i, 1));
            else _frames[^1] = (_frames[^1].Start, _frames[^1].Count + 1);
        if (_frames.Count != _hashes.Count)
            throw new InvalidOperationException($"the tape has {_frames.Count} frames of ticks, the window {_hashes.Count}: the host stepped a frame without telling the check");
        return _saved;
    }

    /// <summary>
    /// The replay's frame <paramref name="index"/> on the restored world: before each taped tick, the harness's actions of that
    /// tick, then the tick's input and the host camera's follow pose, and the step. All of one run frame's ticks (a skip's) run in one call, as they did.
    /// </summary>
    public void ReplayFrame(LevelWorld world, int index)
    {
        var tape = Tape!;
        var (start, count) = _frames[index];
        for (int i = start; i < start + count; i++)
        {
            var (tick, _, input) = tape.Inputs[i];
            if (world.Tick != tick) throw new InvalidOperationException($"the replay is at tick {world.Tick}, the tape at {tick}");
            while (_nextAction < tape.Actions.Count && tape.Actions[_nextAction].Tick <= tick)
                HarnessActions.Replay(world, tape.Actions[_nextAction++]);
            world.PlayerBrain.Input = input;
            world.Camera.ReportFollowPose(tape.Follows[i]);   // the host's camera, as the run's tick found it
            world.Step();
        }
    }

    /// <summary>The frames the replay of the closed window has (<see cref="ReplayFrame"/>).</summary>
    public int ReplayFrames => _frames.Count;

    /// <summary>After each replayed tick; true when the window is done and the run goes on from the restored world.</summary>
    public bool AfterReplayTick(LevelWorld world, int index, Func<Snapshot> capture, Action<string> print)
    {
        ReplayedTicks++;
        if (world.Tick == TraceTick && _traceBytes is not null) Mismatched?.Invoke($"t{TraceTick}", _traceBytes, WorldBytes(capture()));
        if (world.StateHash() != _hashes[index])
        {
            _mismatches++;
            string where = "";
            if (index == 0 && _firstBytes is not null)
            {
                var first = WorldBytes(capture());
                where = " sections=" + string.Join(",", Snapshot.Parse(_firstBytes).DifferingSections(Snapshot.Parse(first)));
                Mismatched?.Invoke($"w{_windows}-first", _firstBytes, first);
            }
            print($"saves bad tick={world.Tick} window={_windows} at={index} reason=hash{where}");
        }
        if (index + 1 < _hashes.Count) return false;
        var bytes = WorldBytes(capture());
        if (!bytes.SequenceEqual(_endBytes!))
        {
            _mismatches++;
            var a = Snapshot.Parse(_endBytes!);
            var b = Snapshot.Parse(bytes);
            string parts = string.Join(",", a.DifferingSections(b));
            print($"saves bad tick={world.Tick} window={_windows} at=end reason=bytes sections={parts}");
            Mismatched?.Invoke($"w{_windows}-end", _endBytes!, bytes);
        }
        Tape = null;
        Replaying = false;
        return true;
    }

    /// <summary>A part of the restore the host checks itself (its camera) came back otherwise: a mismatch the host has printed.</summary>
    public void CountMismatch() => _mismatches++;

    /// <summary>
    /// The window cannot be finished: the restore failed, or the run left the world (the level ended). A failed restore is a
    /// mismatch; a window the run outlived is dropped.
    /// </summary>
    public void Abandon(LevelWorld? world, string? failure, Action<string> print)
    {
        if (world is not null) world.Tape = null;
        if (failure is not null)
        {
            _mismatches++;
            print($"saves bad window={_windows} at=restore reason={failure}");
        }
        Tape = null;
        Replaying = false;
    }

    /// <summary>The run's coverage lines: <c>saves cover SET LEVEL start=K row=R count=N</c>, one per row.</summary>
    public IEnumerable<string> CoverLines(string set, int level, int start) =>
        AllRows.Select(r => string.Create(CultureInfo.InvariantCulture, $"saves cover {set} {level} start={start} row={r} count={_cover[r]}"));

    /// <summary>
    /// The snapshot's bytes without its host section: the camera's own state follows rendered frames, which a replay does not repeat; the world's
    /// sections are what must be equal. (A death's restore puts the camera back from it; the check does not judge it.)
    /// </summary>
    private static byte[] WorldBytes(Snapshot s) =>
        new Snapshot { GameVersion = s.GameVersion, Level = s.Level, Edition = s.Edition, Tick = s.Tick, Sections = s.Sections.Where(x => x.Tag != "HOST").ToList() }.ToBytes();

    /// <summary>Not during a skip's run: the host's tick count there is not one per frame.</summary>
    private static bool AutosaveFree(LevelWorld world) => !world.Cutscene.Skipping;
}
