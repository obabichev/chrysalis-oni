using System.Numerics;
using OniNextgen.Formats.Domain;

namespace OniNextgen.Simulation;

/// <summary>
/// Where a melee AI may move locally (ruling "Movement in a fight", ai.md §4.2 "Carrying out a technique"): every
/// closing, circling, retreating or advancing step is asked before it is weighed and while it runs.
/// </summary>
public interface IMeleeGround
{
    /// <summary>True when <paramref name="self"/> may walk the straight segment from <paramref name="from"/> to <paramref name="to"/> (feet positions).</summary>
    bool Walkable(Fighter self, Vector3 from, Vector3 to);
}

/// <summary>
/// The level's ground for melee moves: the segment (extended by the body's radius) must not cross solid geometry at
/// knee height (walls, closed doors, crates), must have a floor within a step all along (no ledge), and, where the
/// level has navigation and the start lies in a room, every point must lie in a room on a cell that is neither
/// impassable nor danger (the grids mark walls, drops and danger; ai.md §5). The original looks 50 units around with
/// its local path finder [L]; we use the grids and the collision world.
/// </summary>
public sealed class MeleeGround(ICollisionWorld collision, NavSystem? nav) : IMeleeGround
{
    /// <summary>A circle is checked as this many straight steps along its arc (<see cref="MeleeAi"/>).</summary>
    public const int CircleSteps = 3;

    /// <summary>Points along a segment are checked at most this far apart (units; one grid cell is 4).</summary>
    public const float SampleSpacing = 2f;

    /// <summary>The wall ray runs this high above the feet (over a step, under a table's edge).</summary>
    public const float RayHeight = 6f;

    public bool Walkable(Fighter self, Vector3 from, Vector3 to)
    {
        var flat = new Vector2(to.X - from.X, to.Z - from.Z);
        float length = flat.Length();
        if (length < 1e-3f) return true;
        var direction = new Vector3(flat.X / length, 0, flat.Y / length);
        float radius = self.Controller.Shape.Radius;
        var end = to + direction * radius;
        var up = new Vector3(0, RayHeight, 0);
        if (collision.Cast(from + up, end + up) is not null) return false;

        var settings = self.Controller.Settings;
        int hint = -1;
        bool grids = nav is { Available: true } && (hint = nav.Locator.RoomAt(from)) >= 0;
        int samples = Math.Max(1, (int)MathF.Ceiling((length + radius) / SampleSpacing));
        float y = from.Y;
        for (int i = 1; i <= samples; i++)
        {
            var point = Vector3.Lerp(from, end, i / (float)samples) with { Y = y };
            if (collision.FindFloor(point, settings.StepUp, settings.StepDown) is not { } floor) return false;   // a ledge
            y = floor;
            if (grids && !Passable(point with { Y = y }, ref hint)) return false;
        }
        return true;
    }

    /// <summary>The point lies in a room on a cell that is neither impassable nor danger.</summary>
    private bool Passable(Vector3 point, ref int hint)
    {
        int room = nav!.Locator.RoomAt(point, hint);
        if (room < 0) return false;
        hint = room;
        if ((nav.GridFor(room) ?? nav.Graph.Rooms[room].Grid) is not { } grid) return true;
        if (!grid.TryCellAt(new Vector2(point.X, point.Z), out int x, out int z)) return false;
        return grid[x, z] is not (NavCellType.Impassable or NavCellType.Danger);
    }
}
