using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// A challenge room's navigation (challenge spec §1): one room (a node of the path graph) over the floors' box with a grid
/// made the way ai.md §5 says the data's grids were. The grid has 4-unit cells, its origin two cells outside the box, and
/// one cell per corner rounded. Cells off every floor are danger and their clear neighbours four border rings inward;
/// cells within <see cref="Inflate"/> of a box higher than a step are impassable and their clear neighbours near wall. The
/// story's <see cref="RoomGridSearch"/>, <see cref="NavPlanner"/> and <see cref="NavSystem"/> run on it unchanged.
/// </summary>
public static class ChallengeNavBuilder
{
    public const float CellSize = 4;
    public const int OriginCells = 2;

    /// <summary>A box's footprint grows by half a cell (Oni units): the data's grids round corners to the nearest cell centre.</summary>
    public const float Inflate = 2;

    /// <summary>What a character steps onto without a jump (Oni units; <see cref="ControllerSettings.StepUp"/>'s default).</summary>
    public const float StepUp = 4;

    /// <summary>The room's height above the floor (Oni units): high enough for a jump off a platform.</summary>
    public const float RoomHeight = 300;

    public static LevelNavigation Build(ChallengeLevel level)
    {
        var floors = level.Shapes.Where(s => s.Kind == ChallengeShapeKind.Floor).ToList();
        if (floors.Count == 0) return LevelNavigation.Empty;
        float floorY = level.FloorTop;
        var min = new Vector3(floors.Min(f => f.Min.X), floorY, floors.Min(f => f.Min.Z));
        var max = new Vector3(floors.Max(f => f.Max.X), floorY + RoomHeight, floors.Max(f => f.Max.Z));
        int width = (int)MathF.Floor((max.X - min.X) / CellSize) + 1 + 2 * OriginCells;
        int depth = (int)MathF.Floor((max.Z - min.Z) / CellSize) + 1 + 2 * OriginCells;
        var origin = new Vector2(min.X - OriginCells * CellSize, min.Z - OriginCells * CellSize);
        var obstacles = level.Shapes.Where(s => s.Obstacle && s.Max.Y > floorY + StepUp).ToList();
        var cells = new NavCellType[width * depth];
        for (int z = 0; z < depth; z++)
        for (int x = 0; x < width; x++)
        {
            var c = origin + new Vector2(x * CellSize, z * CellSize);
            cells[z * width + x] = !floors.Any(f => Inside(f, c, 0)) ? NavCellType.Danger
                : obstacles.Any(o => Inside(o, c, Inflate)) ? NavCellType.Impassable
                : NavCellType.Clear;
        }
        Rings(cells, width, depth);
        var grid = new NavGrid(width, depth, CellSize, origin, cells);
        var room = new NavRoom(0, BnvFlags.Room, min, max, grid, Vector4.Zero, 0, Array.Empty<int>());
        return new LevelNavigation(new[] { room }, Array.Empty<NavConnection>());
    }

    private static bool Inside(ChallengeShape s, Vector2 c, float pad) =>
        c.X >= s.Min.X - pad && c.X <= s.Max.X + pad && c.Y >= s.Min.Z - pad && c.Y <= s.Max.Z + pad;

    /// <summary>Clear cells next to danger become border 4 → 1 (four rings, ai.md §5); then clear cells next to impassable ones become near wall.</summary>
    private static void Rings(NavCellType[] cells, int width, int depth)
    {
        var from = NavCellType.Danger;
        foreach (var ring in new[] { NavCellType.Border4, NavCellType.Border3, NavCellType.Border2, NavCellType.Border1 })
        {
            var marked = Enumerable.Range(0, cells.Length)
                .Where(i => cells[i] == NavCellType.Clear && Neighbours(i, width, depth).Any(n => cells[n] == from)).ToList();
            foreach (int i in marked) cells[i] = ring;
            from = ring;
        }
        var near = Enumerable.Range(0, cells.Length)
            .Where(i => cells[i] == NavCellType.Clear && Neighbours(i, width, depth).Any(n => cells[n] == NavCellType.Impassable)).ToList();
        foreach (int i in near) cells[i] = NavCellType.NearWall;
    }

    private static IEnumerable<int> Neighbours(int i, int width, int depth)
    {
        int x = i % width, z = i / width;
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
            if ((dx != 0 || dz != 0) && x + dx >= 0 && x + dx < width && z + dz >= 0 && z + dz < depth)
                yield return (z + dz) * width + x + dx;
    }
}
