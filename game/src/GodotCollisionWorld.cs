using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Simulation;
using OniVector3 = System.Numerics.Vector3;

namespace OniNextgen.Game;

/// <summary>
/// The controller's collision world on Godot physics (spec §3.2). Moves sweep a capsule body against the level's static
/// body and slide along what they hit; the floor is found with five downward rays over the 3×3-unit square at the feet
/// (Oni's floor test), accepting surfaces up to 60° steep (|normal.y| ≥ 0.5, the data's floor/wall split). The controller
/// works in Oni units; this class converts with <see cref="OniSpace.Scale"/> at the boundary.
/// </summary>
public sealed class GodotCollisionWorld : ICollisionWorld
{
    /// <summary>Physics layer of characters; level geometry is <see cref="LevelBuilder.LevelLayer"/>.</summary>
    public const uint CharacterLayer = 2;

    /// <summary>Normals with |y| at least this are floors (60° from horizontal).</summary>
    public const float FloorNormalY = 0.5f;

    private const int MaxSlides = 4;

    private readonly CharacterBody3D _body;
    private readonly CapsuleShape3D _capsule = new();
    private readonly CapsuleShape3D _probe = new();
    private readonly PhysicsShapeQueryParameters3D _fits = new() { CollisionMask = LevelBuilder.LevelLayer };

    /// <summary>Adds the character's collision body under <paramref name="parent"/>.</summary>
    public GodotCollisionWorld(Node parent)
    {
        _body = new CharacterBody3D
        {
            Name = "PlayerCollision",
            CollisionLayer = CharacterLayer,
            CollisionMask = LevelBuilder.LevelLayer,
            MotionMode = CharacterBody3D.MotionModeEnum.Floating,
        };
        _body.AddChild(new CollisionShape3D { Shape = _capsule, Name = "Capsule" });
        parent.AddChild(_body);
    }

    public CharacterBody3D Body => _body;

    /// <summary>
    /// Frees the body and releases the query shapes now: a query object left for the garbage collector can still hold its
    /// shape when Godot quits, which it reports as a leaked shape (an ERROR line that fails the automated checks).
    /// </summary>
    public void Free()
    {
        _body.QueueFree();
        _fits.Dispose();
        _probe.Dispose();
    }

    public CollisionMove Move(OniVector3 feet, OniVector3 delta, CharacterShape shape)
    {
        Configure(_capsule, shape);
        _body.GlobalPosition = Center(feet, shape);
        var motion = ToEngine(delta);
        bool wall = false, ceiling = false, floor = false;
        for (int i = 0; i < MaxSlides && motion.LengthSquared() > 1e-12f; i++)
        {
            var hit = _body.MoveAndCollide(motion);
            if (hit is null) break;
            var normal = hit.GetNormal();
            if (normal.Y <= -FloorNormalY) ceiling = true;
            else if (normal.Y >= FloorNormalY) floor = true;
            else wall = true;
            motion = hit.GetRemainder().Slide(normal);
        }
        return new CollisionMove(Feet(_body.GlobalPosition, shape), wall, ceiling, floor);
    }

    public float? FindFloor(OniVector3 feet, float above, float below)
    {
        var space = _body.GetWorld3D().DirectSpaceState;
        float half = BoxCollisionWorld.FootHalfSize;
        float? best = null;
        foreach (var (dx, dz) in new[] { (0f, 0f), (-half, -half), (half, -half), (-half, half), (half, half) })
        {
            var from = ToEngine(new OniVector3(feet.X + dx, feet.Y + above, feet.Z + dz));
            var to = ToEngine(new OniVector3(feet.X + dx, feet.Y - below, feet.Z + dz));
            var query = PhysicsRayQueryParameters3D.Create(from, to, LevelBuilder.LevelLayer);
            query.HitBackFaces = true;
            var hit = space.IntersectRay(query);
            if (hit.Count == 0) continue;
            var normal = (Vector3)hit["normal"];
            if (Mathf.Abs(normal.Y) < FloorNormalY) continue;
            float y = ((Vector3)hit["position"]).Y / OniSpace.Scale;
            if (best is null || y > best) best = y;
        }
        return best;
    }

    public bool Fits(OniVector3 feet, CharacterShape shape)
    {
        Configure(_probe, shape);
        _fits.Shape = _probe;
        _fits.Transform = new Transform3D(Basis.Identity, Center(feet, shape));
        return _body.GetWorld3D().DirectSpaceState.IntersectShape(_fits, 1).Count == 0;
    }

    private static void Configure(CapsuleShape3D capsule, CharacterShape shape)
    {
        float radius = shape.Radius * OniSpace.Scale, height = (shape.Top - shape.Bottom) * OniSpace.Scale;
        if (capsule.Radius != radius) capsule.Radius = radius;
        if (capsule.Height != height) capsule.Height = height;
    }

    private static Vector3 Center(OniVector3 feet, CharacterShape shape) =>
        ToEngine(feet) + new Vector3(0, (shape.Bottom + shape.Top) / 2 * OniSpace.Scale, 0);

    private static OniVector3 Feet(Vector3 center, CharacterShape shape)
    {
        var p = center - new Vector3(0, (shape.Bottom + shape.Top) / 2 * OniSpace.Scale, 0);
        return new OniVector3(p.X, p.Y, p.Z) / OniSpace.Scale;
    }

    private static Vector3 ToEngine(OniVector3 v)
    {
        var e = OniSpace.ToEngine(v);
        return new Vector3(e.X, e.Y, e.Z);
    }
}
