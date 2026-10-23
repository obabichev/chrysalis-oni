using System.Collections.Generic;
using Godot;
using OniNextgen.Formats.Domain;
using SysVector2 = System.Numerics.Vector2;
using SysVector3 = System.Numerics.Vector3;

namespace OniNextgen.Game;

/// <summary>
/// The Shift+F9 / --nav-grid view (docs/formats/ai.md §5): every room's pathfinding grid as coloured cells just above
/// its floor, and the room connections as lines along their ghost quads' floor edges with a post at the midpoint.
/// Built once on first use: one mesh per room (cells merged into runs along X), one mesh for the connections.
/// A room draws only the cells whose centres lie in its own box (the two-cell margins overlap the neighbours);
/// stair rooms are drawn on their stair plane.
/// </summary>
public static class NavGridView
{
    /// <summary>Oni units above the floor (keeps the cells out of the floor's depth).</summary>
    private const float Lift = 0.6f;

    /// <summary>Cell colours by type (alpha = how strongly the cell covers the floor).</summary>
    public static Color ColorOf(NavCellType type) => type switch
    {
        NavCellType.Clear => new Color(0.2f, 0.85f, 0.3f, 0.22f),
        NavCellType.NearWall => new Color(1f, 0.95f, 0.2f, 0.55f),
        NavCellType.Border1 => new Color(1f, 0.75f, 0.35f, 0.4f),
        NavCellType.Border2 => new Color(1f, 0.65f, 0.3f, 0.45f),
        NavCellType.SemiPassable => new Color(1f, 0.45f, 0f, 0.65f),
        NavCellType.Border3 => new Color(1f, 0.55f, 0.25f, 0.5f),
        NavCellType.Border4 => new Color(1f, 0.45f, 0.2f, 0.55f),
        NavCellType.Stairs => new Color(0.2f, 0.5f, 1f, 0.7f),
        NavCellType.Danger => new Color(0.7f, 0.2f, 0.95f, 0.45f),
        _ => new Color(1f, 0.1f, 0.1f, 0.75f),
    };

    public static Color ColorOf(NavConnectionKind kind) => kind switch
    {
        NavConnectionKind.Door => new Color(0.2f, 1f, 1f),
        NavConnectionKind.Stairs => new Color(0.3f, 0.5f, 1f),
        _ => new Color(1f, 1f, 1f),
    };

    public static Node3D Build(LevelNavigation navigation)
    {
        var root = new Node3D { Name = "NavGridView", Visible = false };
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        foreach (var room in navigation.Rooms)
        {
            if (RoomMesh(room) is { } mesh)
            {
                mesh.SurfaceSetMaterial(0, material);
                root.AddChild(new MeshInstance3D { Mesh = mesh, Name = $"Room{room.Index}" });
            }
        }
        if (ConnectionMesh(navigation) is { } lines) root.AddChild(new MeshInstance3D { Mesh = lines, Name = "Connections" });
        return root;
    }

    private static ArrayMesh? RoomMesh(NavRoom room)
    {
        if (room.Grid is not { } grid) return null;
        var vertices = new List<Vector3>();
        var colors = new List<Color>();
        var indices = new List<int>();
        float half = grid.CellSize / 2;
        for (int z = 0; z < grid.Depth; z++)
        {
            var rowCentre = grid.CellCentre(0, z);
            if (rowCentre.Y < room.Min.Z || rowCentre.Y >= room.Max.Z) continue;
            int x = 0;
            while (x < grid.Width)
            {
                if (!Inside(grid.CellCentre(x, z).X, room.Min.X, room.Max.X)) { x++; continue; }
                var type = grid[x, z];
                int end = x + 1;
                while (end < grid.Width && grid[end, z] == type && Inside(grid.CellCentre(end, z).X, room.Min.X, room.Max.X)) end++;
                var a = grid.CellCentre(x, z) - new SysVector2(half, half);
                var b = grid.CellCentre(end - 1, z) + new SysVector2(half, half);
                AddRect(room, a, b, ColorOf(type), vertices, colors, indices);
                x = end;
            }
        }
        if (indices.Count == 0) return null;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = colors.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private static bool Inside(float v, float min, float max) => v >= min && v < max;

    private static void AddRect(NavRoom room, SysVector2 a, SysVector2 b, Color color, List<Vector3> vertices, List<Color> colors,
        List<int> indices)
    {
        int first = vertices.Count;
        foreach (var corner in new[] { a, new SysVector2(b.X, a.Y), b, new SysVector2(a.X, b.Y) })
        {
            vertices.Add(Engine(new SysVector3(corner.X, FloorY(room, corner) + Lift, corner.Y)));
            colors.Add(color);
        }
        indices.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
    }

    /// <summary>The floor height: the stair plane for stair rooms (clamped to the room), else the room's bottom.</summary>
    public static float FloorY(NavRoom room, SysVector2 point)
    {
        var plane = room.StairPlane;
        if (!room.IsStairs || System.MathF.Abs(plane.Y) < 1e-3f) return room.Min.Y;
        float y = -(plane.X * point.X + plane.Z * point.Y + plane.W) / plane.Y;
        return System.Math.Clamp(y, room.Min.Y, room.Max.Y);
    }

    private static ArrayMesh? ConnectionMesh(LevelNavigation navigation)
    {
        var vertices = new List<Vector3>();
        var colors = new List<Color>();
        var drawn = new HashSet<int>();
        foreach (var c in navigation.Connections)
        {
            // Each pair of rooms shares a quad in both directions; draw it once.
            if (!drawn.Add(c.Quad)) continue;
            var color = ColorOf(c.Kind);
            var lift = new SysVector3(0, Lift * 2, 0);
            Line(c.EdgeA + lift, c.EdgeB + lift, color, vertices, colors);
            Line(c.Midpoint + lift, c.Midpoint + new SysVector3(0, 15, 0), color, vertices, colors);
        }
        if (vertices.Count == 0) return null;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = colors.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Lines, arrays);
        mesh.SurfaceSetMaterial(0, new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
        });
        return mesh;
    }

    private static void Line(SysVector3 a, SysVector3 b, Color color, List<Vector3> vertices, List<Color> colors)
    {
        vertices.Add(Engine(a));
        vertices.Add(Engine(b));
        colors.Add(color);
        colors.Add(color);
    }

    private static Vector3 Engine(SysVector3 p)
    {
        var e = OniSpace.ToEngine(p);
        return new Vector3(e.X, e.Y, e.Z);
    }
}
