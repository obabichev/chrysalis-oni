using System.Globalization;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>Compares two path → values maps (ours vs OniSplit's) and describes every difference.</summary>
public static class FlatComparison
{
    /// <param name="tolerance">Allowed difference for numeric paths (relative to max(1, |value|)); null compares text exactly.</param>
    /// <param name="isFlagList">Paths whose values are space-separated names compared as sets.</param>
    public static IEnumerable<string> Differences(Dictionary<string, List<string>> ours, Dictionary<string, List<string>> theirs,
        Func<string, float?> tolerance, Func<string, bool> isFlagList)
    {
        foreach (string path in ours.Keys.Union(theirs.Keys).OrderBy(p => p, StringComparer.Ordinal))
        {
            var a = ours.GetValueOrDefault(path) ?? new List<string>();
            var b = theirs.GetValueOrDefault(path) ?? new List<string>();
            if (a.Count != b.Count)
            {
                yield return $"{path}: {a.Count} values, OniSplit {b.Count}";
                continue;
            }
            for (int i = 0; i < a.Count; i++)
                if (!Same(a[i], b[i], tolerance(path), isFlagList(path)))
                {
                    yield return $"{path}[{i}]: ours '{a[i]}', OniSplit '{b[i]}'";
                    break;
                }
        }
    }

    private static bool Same(string ours, string theirs, float? tolerance, bool flags)
    {
        if (flags)
            return ours.Split(' ', StringSplitOptions.RemoveEmptyEntries).OrderBy(x => x, StringComparer.Ordinal)
                .SequenceEqual(theirs.Split(' ', StringSplitOptions.RemoveEmptyEntries).OrderBy(x => x, StringComparer.Ordinal));
        if (tolerance is not float tol) return ours == theirs;
        var x = Numbers(ours);
        var y = Numbers(theirs);
        return x is not null && y is not null && x.Length == y.Length
               && x.Zip(y).All(p => Math.Abs(p.First - p.Second) <= tol * Math.Max(1, Math.Abs(p.Second)));
    }

    private static double[]? Numbers(string text)
    {
        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var result = new double[parts.Length];
        for (int i = 0; i < parts.Length; i++)
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out result[i])) return null;
        return result;
    }
}
