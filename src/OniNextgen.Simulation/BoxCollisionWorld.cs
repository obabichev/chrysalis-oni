using System.Numerics;
using OniNextgen.Formats.Domain;

namespace OniNextgen.Simulation;

/// <summary>
/// An axis-aligned box of level geometry; its top is a floor. <see cref="Texture"/> is what <see cref="BoxCollisionWorld.Cast"/>
/// reports. A <see cref="SeeThrough"/> box (glass) stops characters and shots but not AI sight.
/// </summary>
public readonly record struct Box(Vector3 Min, Vector3 Max, string? Texture = null, bool SeeThrough = false);

/// <summary>
/// A collision world made of axis-aligned boxes, for unit tests (spec §3.1 "a fake implementation backs the unit tests").
/// The character is approximated by the box around its capsule; moves are swept one axis at a time (x, z, then y), which
/// slides along walls. Every box top is a walkable floor, every box stops shots (<see cref="Cast"/>) and every box but
/// the see-through ones stops AI sight (<see cref="CastSight"/>). Boxes added
/// with <see cref="AddPiece"/> belong to a switchable piece: they collide only while the piece is solid, and a cast
/// that hits one reports the piece.
/// </summary>
public sealed class BoxCollisionWorld : ICollisionWorld, ILevelPieces
{
    /// <summary>Half the side of the square at the feet that must touch a floor (Oni's 3×3-unit floor test).</summary>
    public const float FootHalfSize = 1.5f;

    private const float Epsilon = 1e-4f;

    private readonly Dictionary<PieceKey, (Box[] Boxes, bool Solid)> _pieces = new();

    public List<Box> Boxes { get; } = new();

    public BoxCollisionWorld Add(Vector3 min, Vector3 max, string? texture = null, bool seeThrough = false)
    {
        Boxes.Add(new Box(min, max, texture, seeThrough));
        return this;
    }

    /// <summary>Adds a piece made of <paramref name="boxes"/>; it starts solid.</summary>
    public BoxCollisionWorld AddPiece(PieceKey key, params Box[] boxes)
    {
        _pieces[key] = (boxes, true);
        return this;
    }

    public void SetPiece(PieceKey key, bool visible, bool solid)
    {
        if (_pieces.TryGetValue(key, out var piece)) _pieces[key] = (piece.Boxes, solid);
    }

    public bool IsSolid(PieceKey key) => _pieces.TryGetValue(key, out var piece) && piece.Solid;

    /// <summary>The boxes that collide now: the static ones, then those of every solid piece.</summary>
    private IEnumerable<(Box Box, PieceKey? Piece)> Active()
    {
        foreach (var b in Boxes) yield return (b, null);
        foreach (var (key, piece) in _pieces)
            if (piece.Solid)
                foreach (var b in piece.Boxes) yield return (b, key);
    }

    /// <summary>A world with one large floor slab whose top is at <paramref name="y"/>.</summary>
    public static BoxCollisionWorld Flat(float y = 0, float halfSize = 10000) =>
        new BoxCollisionWorld().Add(new Vector3(-halfSize, y - 10, -halfSize), new Vector3(halfSize, y, halfSize));

    public CollisionMove Move(Vector3 feet, Vector3 delta, CharacterShape shape)
    {
        var lo = new Vector3(feet.X - shape.Radius, feet.Y + shape.Bottom, feet.Z - shape.Radius);
        var hi = new Vector3(feet.X + shape.Radius, feet.Y + shape.Top, feet.Z + shape.Radius);
        float dx = Sweep(0, delta.X, lo, hi);
        lo.X += dx;
        hi.X += dx;
        float dz = Sweep(2, delta.Z, lo, hi);
        lo.Z += dz;
        hi.Z += dz;
        float dy = Sweep(1, delta.Y, lo, hi);
        bool blockedY = MathF.Abs(dy - delta.Y) > Epsilon;
        return new CollisionMove(feet + new Vector3(dx, dy, dz),
            HitWall: MathF.Abs(dx - delta.X) > Epsilon || MathF.Abs(dz - delta.Z) > Epsilon,
            HitCeiling: blockedY && delta.Y > 0,
            HitFloor: blockedY && delta.Y < 0);
    }

    public float? FindFloor(Vector3 feet, float above, float below)
    {
        float? best = null;
        foreach (var (b, _) in Active())
        {
            if (b.Max.X <= feet.X - FootHalfSize || b.Min.X >= feet.X + FootHalfSize) continue;
            if (b.Max.Z <= feet.Z - FootHalfSize || b.Min.Z >= feet.Z + FootHalfSize) continue;
            if (b.Max.Y < feet.Y - below - Epsilon || b.Max.Y > feet.Y + above + Epsilon) continue;
            if (best is null || b.Max.Y > best) best = b.Max.Y;
        }
        return best;
    }

    public bool Fits(Vector3 feet, CharacterShape shape)
    {
        var lo = new Vector3(feet.X - shape.Radius, feet.Y + shape.Bottom, feet.Z - shape.Radius);
        var hi = new Vector3(feet.X + shape.Radius, feet.Y + shape.Top, feet.Z + shape.Radius);
        return !Active().Any(a => Overlaps(a.Box, lo, hi, -1));
    }

    /// <summary>
    /// The nearest box the segment enters (slab test, no tunnelling at any length). A segment starting inside a box hits
    /// it at fraction 0 with the normal facing back along the segment.
    /// </summary>
    public SurfaceHit? Cast(Vector3 from, Vector3 to)
    {
        ShotCasts++;
        return Cast(from, to, sight: false);
    }

    /// <summary>How many times <see cref="Cast"/> was asked (the tests count the level's shot queries).</summary>
    public int ShotCasts { get; private set; }

    /// <summary>As <see cref="Cast"/>, passing see-through boxes.</summary>
    public SurfaceHit? CastSight(Vector3 from, Vector3 to) => Cast(from, to, sight: true);

    private SurfaceHit? Cast(Vector3 from, Vector3 to, bool sight)
    {
        var d = to - from;
        if (d.LengthSquared() < 1e-12f) return null;
        SurfaceHit? best = null;
        foreach (var (b, piece) in Active())
        {
            if (sight && b.SeeThrough) continue;
            float near = float.NegativeInfinity, far = float.PositiveInfinity;
            int nearAxis = -1;
            bool miss = false;
            for (int axis = 0; axis < 3 && !miss; axis++)
            {
                float o = Get(from, axis), v = Get(d, axis), lo = Get(b.Min, axis), hi = Get(b.Max, axis);
                if (MathF.Abs(v) < 1e-12f)
                {
                    miss = o < lo || o > hi;
                    continue;
                }
                float t1 = (lo - o) / v, t2 = (hi - o) / v;
                if (t1 > t2) (t1, t2) = (t2, t1);
                if (t1 > near) (near, nearAxis) = (t1, axis);
                far = MathF.Min(far, t2);
                miss = near > far || far < 0 || near > 1;
            }
            if (miss) continue;
            float fraction = MathF.Max(0, near);
            if (best is { } bh && bh.Fraction <= fraction) continue;
            var normal = near < 0 || nearAxis < 0
                ? -Vector3.Normalize(d)
                : Axis(nearAxis) * -MathF.Sign(Get(d, nearAxis));
            best = new SurfaceHit(from + d * fraction, normal, fraction, b.Texture, piece);
        }
        return best;
    }

    private static Vector3 Axis(int axis) => axis switch { 0 => Vector3.UnitX, 1 => Vector3.UnitY, _ => Vector3.UnitZ };

    /// <summary>How far the box [lo, hi] can move along <paramref name="axis"/> (0 x, 1 y, 2 z) before touching a box.</summary>
    private float Sweep(int axis, float d, Vector3 lo, Vector3 hi)
    {
        if (d == 0) return 0;
        foreach (var (b, _) in Active())
        {
            if (!Overlaps(b, lo, hi, axis)) continue;
            float bMin = Get(b.Min, axis), bMax = Get(b.Max, axis);
            if (d > 0 && bMin >= Get(hi, axis) - Epsilon) d = MathF.Min(d, MathF.Max(0, bMin - Get(hi, axis)));
            else if (d < 0 && bMax <= Get(lo, axis) + Epsilon) d = MathF.Max(d, MathF.Min(0, bMax - Get(lo, axis)));
        }
        return d;
    }

    /// <summary>Strict overlap on every axis except <paramref name="skip"/> (−1: all three).</summary>
    private static bool Overlaps(Box b, Vector3 lo, Vector3 hi, int skip)
    {
        for (int axis = 0; axis < 3; axis++)
        {
            if (axis == skip) continue;
            if (Get(b.Max, axis) <= Get(lo, axis) + Epsilon || Get(b.Min, axis) >= Get(hi, axis) - Epsilon) return false;
        }
        return true;
    }

    private static float Get(Vector3 v, int axis) => axis switch { 0 => v.X, 1 => v.Y, _ => v.Z };
}
