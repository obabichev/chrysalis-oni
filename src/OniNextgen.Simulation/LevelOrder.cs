namespace OniNextgen.Simulation;

/// <summary>The playable levels in the order <c>win</c> goes through them (bsl.md §8.1): level numbers, not chapter numbers.</summary>
public static class LevelOrder
{
    public static readonly IReadOnlyList<int> Numbers = new[] { 1, 2, 3, 4, 6, 8, 9, 10, 11, 12, 13, 14, 18, 19 };

    /// <summary>The level <c>win</c> loads after <paramref name="level"/> (the next number in <see cref="Numbers"/>); null after the last.</summary>
    public static int? Next(int level)
    {
        foreach (int n in Numbers)
            if (n > level) return n;
        return null;
    }
}
