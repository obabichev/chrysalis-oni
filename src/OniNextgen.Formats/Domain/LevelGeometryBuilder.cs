using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>Turns Oni quads into indexed triangle groups, one group per <see cref="MaterialKey"/>.</summary>
public static class LevelGeometryBuilder
{
    /// <summary>
    /// Quads the game never draws. Besides Invisible, Ghost and StairsUp/StairsDown quads are editor/AI marker panels
    /// (always textured BLUEGRID02 or NONE in the shipped levels); verified in the viewer, see docs/formats/environment.md.
    /// </summary>
    public const GunkFlags NotRendered = GunkFlags.Invisible | GunkFlags.Ghost | GunkFlags.StairsUp | GunkFlags.StairsDown;

    public static LevelGeometry Build(EnvironmentData env, string context)
    {
        if (env.QuadTextures.Length != env.Quads.Length)
            throw new OniFormatException(context,
                $"{env.Quads.Length} quads but {env.QuadTextures.Length} quad texture entries");

        var groups = new Dictionary<MaterialKey, GroupBuilder>();
        int skipped = 0;
        for (int q = 0; q < env.Quads.Length; q++)
        {
            var quad = env.Quads[q];
            if ((quad.Flags & NotRendered) != 0)
            {
                skipped++;
                continue;
            }

            var key = new MaterialKey(env.QuadTextures[q],
                (quad.Flags & GunkFlags.Transparent) != 0,
                (quad.Flags & GunkFlags.TwoSided) != 0);
            if (!groups.TryGetValue(key, out var group))
                groups[key] = group = new GroupBuilder();

            int corners = (quad.Flags & GunkFlags.Triangle) != 0 ? 3 : 4;
            int first = group.Positions.Count;
            for (int c = 0; c < corners; c++)
            {
                int p = quad.Point(c), t = quad.TexCoord(c);
                if ((uint)p >= (uint)env.Points.Length)
                    throw new OniFormatException(context,
                        $"quad {q} corner {c}: point index {p} out of range ({env.Points.Length} points)");
                if ((uint)t >= (uint)env.TexCoords.Length)
                    throw new OniFormatException(context,
                        $"quad {q} corner {c}: texture coordinate index {t} out of range ({env.TexCoords.Length})");

                group.Positions.Add(OniSpace.ToEngine(env.Points[p]));
                group.Uvs.Add(OniSpace.ToEngineUv(env.TexCoords[t]));
                uint color = quad.Color(c);
                group.Colors.Add((byte)(color >> 16));
                group.Colors.Add((byte)(color >> 8));
                group.Colors.Add((byte)color);
                group.Colors.Add(255);
            }

            AddTriangle(group, first, 0, 1, 2);
            if (corners == 4) AddTriangle(group, first, 0, 2, 3);
        }

        var result = groups
            .OrderBy(g => g.Key.TextureIndex).ThenBy(g => g.Key.Transparent).ThenBy(g => g.Key.TwoSided)
            .Select(g => new SurfaceGroup(g.Key, g.Value.Positions.ToArray(), g.Value.Uvs.ToArray(),
                g.Value.Colors.ToArray(), g.Value.Indices.ToArray()))
            .ToList();
        return new LevelGeometry(result, skipped);
    }

    private static void AddTriangle(GroupBuilder group, int first, int a, int b, int c)
    {
        if (OniSpace.ReverseWinding) (b, c) = (c, b);
        group.Indices.Add(first + a);
        group.Indices.Add(first + b);
        group.Indices.Add(first + c);
    }

    private sealed class GroupBuilder
    {
        public readonly List<Vector3> Positions = new();
        public readonly List<Vector2> Uvs = new();
        public readonly List<byte> Colors = new();
        public readonly List<int> Indices = new();
    }
}
