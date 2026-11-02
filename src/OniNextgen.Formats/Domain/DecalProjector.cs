using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>
/// A decal's triangles on the level (engine space, like <see cref="SurfaceGroup"/>): positions, texture coordinates over
/// the decal's rectangle (0..1), the baked vertex light of the surface under each corner (RGB, 0..1) and indices.
/// </summary>
public sealed record DecalMesh(Vector3[] Positions, Vector2[] Uvs, Vector3[] Light, int[] Indices)
{
    public static readonly DecalMesh Empty = new(Array.Empty<Vector3>(), Array.Empty<Vector2>(), Array.Empty<Vector3>(), Array.Empty<int>());

    public int TriangleCount => Indices.Length / 3;
}

/// <summary>
/// The quads a decal can lie on (drawn, not flagged NoDecals: <see cref="LevelGeometryBuilder.NotRendered"/>), with their
/// front normals and bounding boxes, in a uniform grid of <see cref="CellSize"/> units so a projection visits only the
/// quads near it. Build once per level.
/// </summary>
public sealed class DecalSurfaces
{
    public const float CellSize = 64;

    private readonly Dictionary<(int, int, int), List<int>> _cells = new();
    private readonly int[] _stamp;
    private int _query;

    private DecalSurfaces(EnvironmentData env)
    {
        Environment = env;
        Normals = new Vector3[env.Quads.Length];
        _stamp = new int[env.Quads.Length];
        for (int q = 0; q < env.Quads.Length; q++)
        {
            var quad = env.Quads[q];
            if ((quad.Flags & (LevelGeometryBuilder.NotRendered | GunkFlags.NoDecals)) != 0) continue;
            int corners = Corners(quad);
            bool inRange = true;
            for (int c = 0; c < corners; c++)
                inRange &= (uint)quad.Point(c) < (uint)env.Points.Length;
            if (!inRange) continue;
            var p0 = env.Points[quad.P0];
            var normal = Vector3.Cross(env.Points[quad.P1] - p0, env.Points[quad.P2] - p0);
            if (normal.LengthSquared() < 1e-12f) continue;
            Normals[q] = Vector3.Normalize(normal);
            var (min, max) = Bounds(env, quad, corners);
            var (lo, hi) = (Cell(min), Cell(max));
            for (int x = lo.X; x <= hi.X; x++)
            for (int y = lo.Y; y <= hi.Y; y++)
            for (int z = lo.Z; z <= hi.Z; z++)
            {
                if (!_cells.TryGetValue((x, y, z), out var list)) _cells[(x, y, z)] = list = new List<int>();
                list.Add(q);
            }
        }
    }

    public EnvironmentData Environment { get; }

    /// <summary>Each quad's front normal (counter-clockwise corners 0, 1, 2); zero for quads that take no decal.</summary>
    public Vector3[] Normals { get; }

    public static DecalSurfaces Build(EnvironmentData env) => new(env);

    internal static int Corners(GunkQuad quad) => (quad.Flags & GunkFlags.Triangle) != 0 ? 3 : 4;

    /// <summary>The decal-taking quads whose cells meet the box (each once).</summary>
    internal IEnumerable<int> Near(Vector3 min, Vector3 max)
    {
        int query = ++_query;
        var (lo, hi) = (Cell(min), Cell(max));
        for (int x = lo.X; x <= hi.X; x++)
        for (int y = lo.Y; y <= hi.Y; y++)
        for (int z = lo.Z; z <= hi.Z; z++)
        {
            if (!_cells.TryGetValue((x, y, z), out var list)) continue;
            foreach (int q in list)
            {
                if (_stamp[q] == query) continue;
                _stamp[q] = query;
                yield return q;
            }
        }
    }

    internal static (Vector3 Min, Vector3 Max) Bounds(EnvironmentData env, GunkQuad quad, int corners)
    {
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        for (int c = 0; c < corners; c++)
        {
            var p = env.Points[quad.Point(c)];
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
        return (min, max);
    }

    private static (int X, int Y, int Z) Cell(Vector3 p) =>
        ((int)MathF.Floor(p.X / CellSize), (int)MathF.Floor(p.Y / CellSize), (int)MathF.Floor(p.Z / CellSize));
}

/// <summary>
/// Projects a decal particle onto the level's quads (particles.md §13, R-Decal): the decal is a rectangle in its frame's
/// X–Z plane, <c>2·HalfSize.X</c> along X and <c>2·HalfSize.Y</c> along Z, laid along its −Y onto every quad
/// (<see cref="DecalSurfaces"/>) facing its +Y within the class's DecalWrapAngle, clipped to the rectangle and to
/// <see cref="Depth"/> × the larger half size in front of and behind it. The texture's U runs along −X and V (image
/// top → bottom) along −Z: seen from its +Y with its +Z up the image is upright and reads left to right, the opposite of
/// a Flat sprite (R-SpriteTexture); level 1's wall signs (<c>d_WH_DCTRCT6</c>, "6 БЛОКИ") read correctly only this way.
/// Each piece is lifted <see cref="Lift"/> units off its quad so it does not fight the surface for depth.
/// </summary>
public static class DecalProjector
{
    /// <summary>How far a decal reaches in front of and behind its plane, in multiples of its larger half size.</summary>
    public const float Depth = 1f;

    /// <summary>The lift off the surface, in Oni units (2.5 cm).</summary>
    public const float Lift = 0.25f;

    /// <param name="frame">The decal's level-space matrix (System.Numerics rows: X, Y, Z axes, then the position); a
    /// scale in the axes is ignored.</param>
    public static DecalMesh Project(DecalSurfaces surfaces, Matrix4x4 frame, Vector2 halfSize, float wrapAngleDegrees)
    {
        if (halfSize.X <= 0 || halfSize.Y <= 0) return DecalMesh.Empty;
        var env = surfaces.Environment;
        var origin = frame.Translation;
        var ax = Vector3.Normalize(new Vector3(frame.M11, frame.M12, frame.M13));
        var ay = Vector3.Normalize(new Vector3(frame.M21, frame.M22, frame.M23));
        var az = Vector3.Normalize(new Vector3(frame.M31, frame.M32, frame.M33));
        float depth = Depth * MathF.Max(halfSize.X, halfSize.Y);
        float reach = halfSize.Length() + depth;
        float minFacing = MathF.Cos(Math.Clamp(wrapAngleDegrees, 0, 180) * MathF.PI / 180f);

        var positions = new List<Vector3>();
        var uvs = new List<Vector2>();
        var light = new List<Vector3>();
        var indices = new List<int>();
        var polygon = new List<Corner>(8);
        var scratch = new List<Corner>(8);
        // Visited in quad order, so the mesh does not depend on the grid.
        var near = surfaces.Near(origin - new Vector3(reach), origin + new Vector3(reach)).ToList();
        near.Sort();
        foreach (int q in near)
        {
            var quad = env.Quads[q];
            var normal = surfaces.Normals[q];
            if (Vector3.Dot(normal, ay) < minFacing) continue;
            int corners = DecalSurfaces.Corners(quad);
            var (min, max) = DecalSurfaces.Bounds(env, quad, corners);
            if (Vector3.DistanceSquared(Vector3.Clamp(origin, min, max), origin) > reach * reach) continue;

            for (int t = 0; t < corners - 2; t++)
            {
                polygon.Clear();
                foreach (int c in t == 0 ? Triangle0 : Triangle1)
                {
                    var d = env.Points[quad.Point(c)] - origin;
                    polygon.Add(new Corner(new Vector3(Vector3.Dot(d, ax), Vector3.Dot(d, ay), Vector3.Dot(d, az)), Light(quad.Color(c))));
                }
                Clip(polygon, scratch, 0, halfSize.X);
                Clip(polygon, scratch, 2, halfSize.Y);
                Clip(polygon, scratch, 1, depth);
                if (polygon.Count < 3) continue;
                int first = positions.Count;
                foreach (var corner in polygon)
                {
                    var l = corner.Local;
                    var at = origin + ax * l.X + ay * l.Y + az * l.Z + normal * Lift;
                    positions.Add(OniSpace.ToEngine(at));
                    uvs.Add(new Vector2((1 - l.X / halfSize.X) / 2, (1 - l.Z / halfSize.Y) / 2));
                    light.Add(corner.Light);
                }
                for (int i = 1; i + 1 < polygon.Count; i++)
                {
                    int b = first + i, c = first + i + 1;
                    if (OniSpace.ReverseWinding) (b, c) = (c, b);
                    indices.Add(first);
                    indices.Add(b);
                    indices.Add(c);
                }
            }
        }
        return positions.Count == 0 ? DecalMesh.Empty : new DecalMesh(positions.ToArray(), uvs.ToArray(), light.ToArray(), indices.ToArray());
    }

    private static readonly int[] Triangle0 = { 0, 1, 2 }, Triangle1 = { 0, 2, 3 };

    private readonly record struct Corner(Vector3 Local, Vector3 Light);

    private static Vector3 Light(uint color) =>
        new(((color >> 16) & 0xFF) / 255f, ((color >> 8) & 0xFF) / 255f, (color & 0xFF) / 255f);

    /// <summary>Clips the polygon to −limit ≤ local[axis] ≤ limit (Sutherland–Hodgman, both sides), in place.</summary>
    private static void Clip(List<Corner> polygon, List<Corner> scratch, int axis, float limit)
    {
        ClipSide(polygon, scratch, axis, limit, 1);
        ClipSide(polygon, scratch, axis, limit, -1);
    }

    private static void ClipSide(List<Corner> polygon, List<Corner> scratch, int axis, float limit, float sign)
    {
        if (polygon.Count == 0) return;
        scratch.Clear();
        for (int i = 0; i < polygon.Count; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Count];
            float da = limit - sign * Get(a.Local, axis), db = limit - sign * Get(b.Local, axis);
            if (da >= 0) scratch.Add(a);
            if ((da >= 0) != (db >= 0))
            {
                float t = da / (da - db);
                scratch.Add(new Corner(Vector3.Lerp(a.Local, b.Local, t), Vector3.Lerp(a.Light, b.Light, t)));
            }
        }
        polygon.Clear();
        polygon.AddRange(scratch);
    }

    private static float Get(Vector3 v, int axis) => axis switch { 0 => v.X, 1 => v.Y, _ => v.Z };
}
