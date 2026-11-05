using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>
/// Spec §8.4: a world saved at seeded ticks is restored to a second world, both step with the same input, and they are compared
/// by <see cref="LevelWorld.StateHash"/> every tick and by bytes at the end. On a difference the deep compare says where.
/// </summary>
internal static class TwinRun
{
    public delegate PlayerInput InputAt(LevelWorld world);

    /// <param name="world">Started, stepped as far as the test wants.</param>
    /// <param name="fresh">A new world over the same data on its own fresh collision; not started.</param>
    /// <param name="input">Her controls for the world's current tick; the same for both worlds.</param>
    public static void Check(LevelWorld world, Func<LevelWorld> fresh, InputAt? input = null, int seed = 1, int windows = 3, int ticks = 600, int maxGap = 500)
    {
        var random = new Random(seed);
        for (int window = 0; window < windows; window++)
        {
            Steps(world, random.Next(1, maxGap), input);
            CheckNow(world, fresh, input, ticks);
        }
    }

    /// <summary>The check from the world's current tick, without stepping first: for a state that exists only between two ticks. Returns the twin, stepped as far as the world, for what a test wants to ask both.</summary>
    public static LevelWorld CheckNow(LevelWorld world, Func<LevelWorld> fresh, InputAt? input = null, int ticks = 600)
    {
        var snapshot = Snapshot.Parse(world.Capture("test").ToBytes());
        var twin = fresh();
        twin.Restore(snapshot);
        Assert.True(snapshot.ToBytes().SequenceEqual(twin.Capture("test").ToBytes()), $"tick {world.Tick}: saving the restored world gave other bytes ({Parts(snapshot, twin)})\n{string.Join("\n", DeepCompare.Diff(world, twin, world.GhostsNow()))}");
        Same(world, twin, "right after the restore");
        for (int t = 0; t < ticks; t++)
        {
            Steps(world, 1, input);
            Steps(twin, 1, input);
            if (world.StateHash() != twin.StateHash()) Same(world, twin, $"the hash parted at tick {world.Tick}, {t + 1} after the restore");
        }
        Assert.True(world.Capture("test").ToBytes().SequenceEqual(twin.Capture("test").ToBytes()), $"tick {world.Tick}: other bytes after {ticks} ticks ({Parts(world.Capture("test"), twin)})");
        return twin;
    }

    public static void Steps(LevelWorld world, int ticks, InputAt? input = null)
    {
        for (int i = 0; i < ticks; i++)
        {
            world.PlayerBrain.Input = input?.Invoke(world) ?? default;
            world.Step();
        }
    }

    private static void Same(LevelWorld a, LevelWorld b, string when)
    {
        var diffs = DeepCompare.Diff(a, b, a.GhostsNow());
        Assert.True(diffs.Count == 0 && a.StateHash() == b.StateHash(),
            $"{when}: StateHash {a.StateHash():x16} / {b.StateHash():x16}\n{string.Join("\n", diffs)}");
    }

    private static string Parts(Snapshot s, LevelWorld twin)
    {
        var other = twin.Capture("test");
        return string.Join(", ", s.DifferingSections(other).Select(tag =>
        {
            byte[] a = s.Section(tag), b = other.Section(tag);
            int first = Enumerable.Range(0, Math.Min(a.Length, b.Length)).FirstOrDefault(i => a[i] != b[i], -1);
            return $"{tag}: {a.Length} / {b.Length} bytes, first difference at {first}";
        }));
    }
}
