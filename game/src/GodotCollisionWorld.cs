using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Simulation;
using OniVector3 = System.Numerics.Vector3;

namespace OniNextgen.Game;

/// <summary>
/// The controller's collision world on Godot physics (spec §3.2). Moves sweep a capsule body against the level's static
/// body and slide along what they hit; the floor is found with five downward rays over the 3×3-unit square at the feet
/// (Oni's floor test), accepting surfaces up to 60° steep (|normal.y| ≥ 0.5, the data's floor/wall split). Shots cast
/// rays against the level's shot body only (<see cref="LevelBuilder.ShotLayer"/>); the hit shape names the switchable
/// piece and the hit face index the texture (<see cref="BuiltLevel.ShotShapes"/>); AI sight casts rays against the sight
/// body only (<see cref="LevelBuilder.SightLayer"/>, <see cref="BuiltLevel.SightShapes"/>). Pieces are switched by
/// enabling and disabling their shapes on all three bodies (<see cref="SetPiece"/>). The controller works in Oni units; this class
/// converts with <see cref="OniSpace.Scale"/> at the boundary.
/// </summary>
public sealed class GodotCollisionWorld : ICollisionWorld, ILevelPieces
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

    /// <summary>Adds the character's collision body under <paramref name="parent"/>; <paramref name="level"/> is the built level it collides with.</summary>
    public GodotCollisionWorld(Node parent, BuiltLevel? level = null)
    {
        Level = level;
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

    /// <summary>The level whose shapes this world switches and whose shot shapes name the hit piece and texture; null: hits carry neither.</summary>
    public BuiltLevel? Level { get; }

    /// <summary>Enables or disables the piece's collision shapes; drawing is the view's business.</summary>
    public void SetPiece(PieceKey key, bool visible, bool solid) => Level?.SetSolid(key, solid);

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
            using var query = PhysicsRayQueryParameters3D.Create(from, to, LevelBuilder.LevelLayer);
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

    public SurfaceHit? Cast(OniVector3 from, OniVector3 to) => Ray(from, to, LevelBuilder.ShotLayer);

    /// <summary>As <see cref="Cast"/> on the sight body; the hit names its piece but no texture.</summary>
    public SurfaceHit? CastSight(OniVector3 from, OniVector3 to) => Ray(from, to, LevelBuilder.SightLayer);

    private SurfaceHit? Ray(OniVector3 from, OniVector3 to, uint layer)
    {
        var start = ToEngine(from);
        var end = ToEngine(to);
        if (start.DistanceSquaredTo(end) < 1e-12f) return null;
        using var query = PhysicsRayQueryParameters3D.Create(start, end, layer);
        query.HitBackFaces = true;
        var hit = _body.GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count == 0) return null;
        var position = (Vector3)hit["position"];
        var normal = (Vector3)hit["normal"];
        var direction = end - start;
        if (normal.Dot(direction) > 0) normal = -normal;   // face the segment's start
        int face = hit.TryGetValue("face_index", out var index) ? (int)index : -1;
        PieceKey? piece;
        string? texture = null;
        if (layer == LevelBuilder.ShotLayer)
        {
            (piece, var textures) = Shape(hit) is { } node && Level!.ShotShapes.TryGetValue(node, out var found)
                ? found
                : (null, System.Array.Empty<string?>());
            texture = (uint)face < (uint)textures.Length ? textures[face] : null;
        }
        else
        {
            piece = Shape(hit) is { } node && Level!.SightShapes.TryGetValue(node, out var key) ? key : null;
        }
        float fraction = Mathf.Clamp(start.DistanceTo(position) / direction.Length(), 0, 1);
        return new SurfaceHit(new OniVector3(position.X, position.Y, position.Z) / OniSpace.Scale,
            new OniVector3(normal.X, normal.Y, normal.Z), fraction, texture, piece);
    }

    /// <summary>The level shape a ray hit (the "collider" body and its "shape" index); null without a level.</summary>
    private CollisionShape3D? Shape(Godot.Collections.Dictionary hit)
    {
        if (Level is null || !hit.TryGetValue("collider", out var collider) || !hit.TryGetValue("shape", out var shape))
            return null;
        if (collider.AsGodotObject() is not CollisionObject3D body) return null;
        uint owner = body.ShapeFindOwner((int)shape);
        return body.ShapeOwnerGetOwner(owner) as CollisionShape3D;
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
