using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// Point → room, the original's way (ruling "Room location", amended in Task 1) [L]. The point tested is the feet raised by
/// <see cref="Lift"/> (the original's pathfinding location). A room holds it when it lies in the room's volume (the BNV's
/// BSP, <see cref="NavVolumes"/>; a room without one is its box), or less than <see cref="OutsideAccept"/> units outside
/// a wall-like plane of it (one whose normal is less than <see cref="FlatNormal"/> vertical; never outside a floor or
/// ceiling); never when it is more than <see cref="OutsideAccept"/> below the room's box floor, and a straight-stair
/// room only between its stair plane and its stair height above it. Of the rooms that hold it, one it lies in beats one
/// it lies outside of, then a stair room beats another, then the smaller distance wins (how far outside plus the height
/// above or below the box floor); equal distances go to the smaller box, then the hint, then the lower index. Ours: a
/// point no room holds (the grids draw some floor just outside their volume) goes to a room whose box holds its (x, z)
/// with <see cref="Margin"/> of slack, whose floor (<see cref="NavGraph.FloorAt"/>) lies at most
/// <see cref="FloorAbove"/> above and <see cref="FloorBelow"/> below it and whose grid cell there is neither danger nor
/// impassable: the nearest floor, then the lower index.
/// </summary>
public sealed class NavLocator
{
    /// <summary>How far outside a room's wall a point may lie and still be in it (Oni units) [L].</summary>
    public const float OutsideAccept = 5f;

    /// <summary>A rejecting plane whose normal's Y is above this is a floor or ceiling (the walkable limit) [L].</summary>
    public const float FlatNormal = 0.5f;

    /// <summary>The feet are raised this much before the test, so a point on a floor is inside its room [L].</summary>
    public const float Lift = 0.5f;

    /// <summary>The fallback by box and grid: slack around the box, how far the floor may lie above and below the point.</summary>
    public const float Margin = 1f, FloorAbove = 8f, FloorBelow = 40f;

    private const float BucketSize = 64f;

    private readonly NavGraph _graph;
    private readonly Dictionary<(int, int), List<int>> _buckets = new();

    public NavLocator(NavGraph graph)
    {
        _graph = graph;
        for (int r = 0; r < graph.Rooms.Count; r++)
        {
            if (!graph.IsNode(r)) continue;
            var room = graph.Rooms[r];
            for (int bx = Bucket(room.Min.X - OutsideAccept); bx <= Bucket(room.Max.X + OutsideAccept); bx++)
                for (int bz = Bucket(room.Min.Z - OutsideAccept); bz <= Bucket(room.Max.Z + OutsideAccept); bz++)
                {
                    if (!_buckets.TryGetValue((bx, bz), out var list)) _buckets[(bx, bz)] = list = new List<int>();
                    list.Add(r);
                }
        }
    }

    private static int Bucket(float v) => (int)MathF.Floor(v / BucketSize);

    /// <summary>The room holding <paramref name="point"/> (Oni units, the feet); <paramref name="hint"/> breaks exact ties; −1: none.</summary>
    public int RoomAt(Vector3 point, int hint = -1)
    {
        if (!_buckets.TryGetValue((Bucket(point.X), Bucket(point.Z)), out var rooms)) return -1;
        point.Y += Lift;
        int best = -1;
        bool bestInside = false, bestStairs = false;
        float bestDistance = 0, bestVolume = 0;
        foreach (int r in rooms)
        {
            var room = _graph.Rooms[r];
            if (!Holds(room, point, out bool inside, out float distance)) continue;
            bool stairs = (room.Flags & BnvFlags.Stairs) != 0;
            var size = room.Max - room.Min;
            float volume = MathF.Abs(size.X * size.Y * size.Z);
            if (best >= 0)
            {
                if (inside != bestInside)
                {
                    if (!inside) continue;
                }
                else if (stairs != bestStairs)
                {
                    if (!stairs) continue;
                }
                else if (MathF.Abs(distance - bestDistance) <= 1e-3f)
                {
                    // Rooms come in index order: the lower index stays unless this one is smaller or the hint.
                    if (volume > bestVolume || volume == bestVolume && r != hint) continue;
                }
                else if (distance > bestDistance) continue;
            }
            (best, bestInside, bestStairs, bestDistance, bestVolume) = (r, inside, stairs, distance, volume);
        }
        return best >= 0 ? best : ByGrid(rooms, point - new Vector3(0, Lift, 0));
    }

    /// <summary>Ours, when no room holds the point: a room by box, floor and a passable grid cell; −1: none.</summary>
    private int ByGrid(List<int> rooms, Vector3 point)
    {
        int best = -1;
        float bestHeight = 0;
        foreach (int r in rooms)
        {
            var room = _graph.Rooms[r];
            if (point.X < room.Min.X - Margin || point.X > room.Max.X + Margin ||
                point.Z < room.Min.Z - Margin || point.Z > room.Max.Z + Margin) continue;
            var xz = new Vector2(point.X, point.Z);
            float height = point.Y - NavGraph.FloorAt(room, xz);
            if (height < -FloorAbove || height > FloorBelow) continue;
            if (room.Grid is not { } grid || !grid.TryCellAt(xz, out int x, out int z) ||
                grid[x, z] is NavCellType.Danger or NavCellType.Impassable) continue;
            if (best >= 0 && MathF.Abs(height) >= MathF.Abs(bestHeight)) continue;
            (best, bestHeight) = (r, height);
        }
        return best;
    }

    /// <summary>Whether the room holds the point (the feet) by the original's test (no preference among rooms, no fallback).</summary>
    public bool Contains(NavRoom room, Vector3 point) =>
        _graph.IsNode(room.Index) && Holds(room, point + new Vector3(0, Lift, 0), out _, out _);

    /// <summary>The room's test [L]: in it or just outside a wall, not under its floor, within a stair room's band.</summary>
    private bool Holds(NavRoom room, Vector3 point, out bool inside, out float distance)
    {
        distance = 0;
        inside = Inside(room, point, out float outside, out var normal);
        if (!inside && (outside >= OutsideAccept || MathF.Abs(normal.Y) > FlatNormal)) return false;
        float height = point.Y - room.Min.Y;
        if (height < -OutsideAccept) return false;
        if ((room.Flags & BnvFlags.Stairs) != 0)
        {
            var p = room.StairPlane;
            float above = p.X * point.X + p.Y * point.Y + p.Z * point.Z + p.W;
            if (above < 0 || above > room.StairHeight) return false;
        }
        distance = (inside ? 0 : outside) + MathF.Abs(height);
        return true;
    }

    /// <summary>The volume test: the BNV's BSP, else the box (outside by the largest excess, through that axis's face).</summary>
    private bool Inside(NavRoom room, Vector3 point, out float outside, out Vector3 normal)
    {
        var volumes = _graph.Navigation.Volumes;
        if (room.BspRoot >= 0 && room.BspRoot < volumes.NodeCount) return volumes.Contains(room.BspRoot, point, out outside, out normal);
        var below = room.Min - point;
        var above = point - room.Max;
        var excess = Vector3.Max(below, above);
        outside = MathF.Max(excess.X, MathF.Max(excess.Y, excess.Z));
        normal = outside == excess.Y ? Vector3.UnitY : outside == excess.X ? Vector3.UnitX : Vector3.UnitZ;
        return outside <= 0;
    }
}
