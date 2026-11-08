using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>
/// A way over the level's own geometry for the walk harness (<see cref="HarnessWalker"/>), where the AI navigation has none: an
/// A* search over floor spots <see cref="Step"/> units apart (eight directions), asking the collision world what a player's body
/// can do between two spots: walk (a rise up to her step height, a drop down to her safe fall), or jump up a rise of up to
/// <see cref="JumpRise"/> units (room for her body at the top of the jump, and on the way across). Spots in a drop that meets a
/// volume that kills are left out, and so are spots at an edge (<see cref="EdgeMargin"/>). Jumps cost <see cref="JumpCost"/> times a walk, drops deeper than a step
/// <see cref="DropCost"/> times, so the way walks where it can. No crouching (vents), no running jumps across gaps, no climbing:
/// what it does not find may still be a way for a player (level-completion.md §5.3). Bounded by <see cref="MaxExpanded"/> spots.
/// </summary>
public static class GeoRoute
{
    /// <summary>The spacing of the floor spots (units).</summary>
    public const float Step = 8;

    /// <summary>The highest rise a standing jump takes her up (units): about 18 with the jump key held (AirPhysics), less a margin.</summary>
    public const float JumpRise = 16;

    public const float JumpCost = 3, DropCost = 1.5f;

    /// <summary>The most spots one search looks at.</summary>
    public const int MaxExpanded = 30000;

    /// <summary>
    /// The spots of a way from <paramref name="from"/> (her feet) to within <paramref name="reach"/> units (and 12 up or down) of
    /// <paramref name="goal"/>, the last one first reached there; null when there is none within the bound.
    /// </summary>
    /// <param name="stepUp">The rise she walks up (her body's floating bottom).</param>
    /// <param name="safeDrop">The deepest drop she takes (her safe fall).</param>
    /// <param name="safe">Whether a spot is one she may stand on (no volume that kills below it).</param>
    public static List<Vector3>? Find(ICollisionWorld level, CharacterShape shape, float stepUp, float safeDrop, Vector3 from, Vector3 goal,
        float reach, Func<Vector3, bool> safe, out int expanded)
    {
        expanded = 0;
        var body = shape.Inset(0.25f);
        var nodes = new List<(Vector3 At, int Parent, float Cost)>();
        var index = new Dictionary<(int, int, int), int>();
        var open = new PriorityQueue<int, float>();
        var closed = new HashSet<int>();
        var origin = from;
        (int, int, int) Key(Vector3 p) => ((int)MathF.Round((p.X - origin.X) / Step), (int)MathF.Round((p.Z - origin.Z) / Step), (int)MathF.Round(p.Y / 4));
        float H(Vector3 p) => Vector3.Distance(p, goal);
        nodes.Add((from, -1, 0));
        index[Key(from)] = 0;
        open.Enqueue(0, H(from));
        while (open.TryDequeue(out int n, out _))
        {
            if (!closed.Add(n)) continue;
            var (at, _, cost) = nodes[n];
            if (new Vector2(at.X - goal.X, at.Z - goal.Z).Length() <= reach && MathF.Abs(at.Y - goal.Y) <= 12)
            {
                var way = new List<Vector3>();
                for (int k = n; k >= 0; k = nodes[k].Parent) way.Add(nodes[k].At);
                way.Reverse();
                return way;
            }
            if (++expanded > MaxExpanded) return null;
            for (int d = 0; d < 8; d++)
            {
                float a = d * MathF.PI / 4;
                var to = at + new Vector3(MathF.Round(MathF.Sin(a)) * Step, 0, MathF.Round(MathF.Cos(a)) * Step);
                foreach (var (next, factor) in Moves(level, body, stepUp, safeDrop, at, to))
                {
                    if (!safe(next + Vector3.UnitY)) continue;
                    var key = Key(next);
                    float c = cost + Vector3.Distance(at, next) * factor;
                    if (index.TryGetValue(key, out int seen))
                    {
                        if (closed.Contains(seen) || nodes[seen].Cost <= c) continue;
                        nodes[seen] = (next, n, c);
                        open.Enqueue(seen, c + H(next));
                        continue;
                    }
                    index[key] = nodes.Count;
                    nodes.Add((next, n, c));
                    open.Enqueue(nodes.Count - 1, c + H(next));
                }
            }
        }
        return null;
    }

    /// <summary>The spots she reaches from <paramref name="at"/> toward <paramref name="to"/>: a walk (or a drop), and a jump up, with their cost factors.</summary>
    private static IEnumerable<(Vector3 At, float Factor)> Moves(ICollisionWorld level, CharacterShape body, float stepUp, float safeDrop, Vector3 at, Vector3 to)
    {
        var flat = to - at;
        if (level.FindFloor(to with { Y = at.Y }, stepUp, safeDrop) is { } walk)
        {
            var spot = to with { Y = walk };
            // Her body crosses at her own height (a lower floor beyond is a drop she falls to) and stands there, not on an edge.
            if (Crosses(level, body, at, flat) && level.Fits(spot, body) && Standable(level, spot, stepUp))
                yield return (spot, walk < at.Y - stepUp ? DropCost : 1);
        }
        if (level.FindFloor(to with { Y = at.Y + JumpRise }, 0, JumpRise - stepUp) is { } up && up > at.Y + stepUp)
        {
            var spot = to with { Y = up };
            var top = at with { Y = up + 1 };
            // Room for her at the top of the jump, across at that height, and where she lands.
            if (level.Fits(top, body) && Crosses(level, body, top, flat) && level.Fits(spot, body) && Standable(level, spot, stepUp))
                yield return (spot, JumpCost);
        }
    }

    /// <summary>How far from a spot the floor must go on, every way (units): a spot at an edge is one she slides or steps off.</summary>
    public const float EdgeMargin = 4;

    /// <summary>Whether the floor at a spot goes on <see cref="EdgeMargin"/> units every way, within a step up or down.</summary>
    private static bool Standable(ICollisionWorld level, Vector3 spot, float stepUp)
    {
        foreach (var (dx, dz) in new[] { (1f, 0f), (-1f, 0f), (0f, 1f), (0f, -1f) })
            if (level.FindFloor(spot + new Vector3(dx * EdgeMargin, 0, dz * EdgeMargin), stepUp, stepUp) is null) return false;
        return true;
    }

    /// <summary>Whether her body moves the whole way (within a unit) from <paramref name="at"/> by <paramref name="delta"/> without a wall stopping it.</summary>
    private static bool Crosses(ICollisionWorld level, CharacterShape body, Vector3 at, Vector3 delta)
    {
        var moved = level.Move(at, delta, body);
        return Vector2.Distance(new Vector2(moved.Position.X, moved.Position.Z), new Vector2(at.X + delta.X, at.Z + delta.Z)) < 1;
    }
}
