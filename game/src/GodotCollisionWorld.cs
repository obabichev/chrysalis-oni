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
/// <para>These queries run thousands of times a second, so they leave nothing for the garbage collector: one reused query
/// object per world (a <c>PhysicsRayQueryParameters3D.Create</c> also makes a finalizable exclude array each call), every
/// returned collision object, dictionary and array disposed at once (containers through <see cref="GodotPin"/>), the
/// dictionary keys cached. A container left behind is released by .NET's finalizer thread, unpinned, while the game
/// allocates and so triggers the collections that can move it (see <see cref="GodotPin"/>).</para>
/// </summary>
public sealed class GodotCollisionWorld : ICollisionWorld, ILevelPieces
{
    /// <summary>Physics layer of characters; level geometry is <see cref="LevelBuilder.LevelLayer"/>.</summary>
    public const uint CharacterLayer = 2;

    /// <summary>Normals with |y| at least this are floors (60° from horizontal).</summary>
    public const float FloorNormalY = 0.5f;

    private const int MaxSlides = 4;

    private static readonly Variant PositionKey = "position", NormalKey = "normal", FaceKey = "face_index",
        ColliderIdKey = "collider_id", ShapeKey = "shape";

    /// <summary>The floor test's ray offsets at the feet: the centre, then the corners.</summary>
    private static readonly (float X, float Z)[] FootRays =
    {
        (0f, 0f), (-BoxCollisionWorld.FootHalfSize, -BoxCollisionWorld.FootHalfSize), (BoxCollisionWorld.FootHalfSize, -BoxCollisionWorld.FootHalfSize),
        (-BoxCollisionWorld.FootHalfSize, BoxCollisionWorld.FootHalfSize), (BoxCollisionWorld.FootHalfSize, BoxCollisionWorld.FootHalfSize),
    };

    private readonly CharacterBody3D _body;
    private readonly Rid _worldSpace;
    private Rid _space;
    private readonly CapsuleShape3D _capsule = new();
    private readonly CapsuleShape3D _probe = new();
    private readonly PhysicsShapeQueryParameters3D _fits = new() { CollisionMask = LevelBuilder.LevelLayer };
    private readonly PhysicsRayQueryParameters3D _ray = new() { HitBackFaces = true };

    /// <summary>Adds the character's collision body under <paramref name="parent"/>; <paramref name="level"/> is the built level it collides with.</summary>
    public GodotCollisionWorld(Node parent, BuiltLevel? level = null)
    {
        Level = level;
        _body = new CharacterBody3D
        {
            Name = GodotNames.Of("PlayerCollision"),
            CollisionLayer = CharacterLayer,
            CollisionMask = LevelBuilder.LevelLayer,
            MotionMode = CharacterBody3D.MotionModeEnum.Floating,
        };
        _body.AddChild(new CollisionShape3D { Shape = _capsule, Name = GodotNames.Of("Capsule") });
        parent.AddChild(_body);
        _worldSpace = _body.GetWorld3D().Space;
    }

    /// <summary>
    /// The physics space the queries ask: this world's own after <see cref="ResetSpace"/>, else the scene's. The camera's sweep and the HUD's
    /// occlusion ask it too, since the level's bodies are in it.
    /// </summary>
    public PhysicsDirectSpaceState3D Direct => _space.IsValid ? PhysicsServer3D.SpaceGetDirectState(_space) : _body.GetWorld3D().DirectSpaceState;

    /// <summary>
    /// Puts the level's three bodies and this world's body into a new physics space of their own, in that order (Task 12). Godot's answer to
    /// a query that ties (two faces at one distance) or sums contacts (a move's recovery) depends on the order its broad phase holds the shapes
    /// in, which is the history of every move and switch since the space was made. saves-check found restored worlds parting from the run
    /// at such answers (AE level 9: one fighter's step 0.004 units off, then all that followed); a new space for both, at the save moment and
    /// at the restore, answers alike. Called when a snapshot is restored and when saves-check takes its save; a plain run never calls it.
    /// </summary>
    public void ResetSpace()
    {
        _floors.Clear();
        var space = PhysicsServer3D.SpaceCreate();
        PhysicsServer3D.SpaceSetActive(space, true);
        foreach (var body in LevelBodies()) PhysicsServer3D.BodySetSpace(body, space);
        PhysicsServer3D.BodySetSpace(_body.GetRid(), space);
        if (_space.IsValid) PhysicsServer3D.FreeRid(_space);
        _space = space;
    }

    private Rid[] LevelBodies() => Level is { } level ? new[] { level.Collision.GetRid(), level.ShotCollision.GetRid(), level.SightCollision.GetRid() } : System.Array.Empty<Rid>();

    public CharacterBody3D Body => _body;

    /// <summary>The level whose shapes this world switches and whose shot shapes name the hit piece and texture; null: hits carry neither.</summary>
    public BuiltLevel? Level { get; }

    /// <summary>Enables or disables the piece's collision shapes; drawing is the view's business.</summary>
    public void SetPiece(PieceKey key, bool visible, bool solid)
    {
        _floors.Clear();
        Level?.SetSolid(key, solid);
    }

    /// <summary>
    /// While a skip runs ticks unseen (PlayMode sets it): <see cref="FindFloor"/> answers a question it was asked before
    /// from memory, until a piece is switched or the space is made anew; off, the memory is dropped. The floor rays ask the
    /// level's static bodies only (this world's moving body is on another layer), so the same question has the same
    /// answer; idle characters ask it every tick (half the floor tests of level 14's scan scene, a fifth of its skip).
    /// </summary>
    public bool RememberFloors
    {
        get => _rememberFloors;
        set
        {
            _rememberFloors = value;
            if (!value) _floors.Clear();
        }
    }

    private bool _rememberFloors;
    private readonly System.Collections.Generic.Dictionary<(OniVector3 Feet, float Above, float Below), float?> _floors = new();

    /// <summary>At most this many floor answers are remembered; a full memory starts again.</summary>
    private const int MaxFloors = 4096;

    /// <summary>
    /// Frees the body and releases the query shapes now: a query object left for the garbage collector can still hold its
    /// shape when Godot quits, which it reports as a leaked shape (an ERROR line that fails the automated checks).
    /// </summary>
    public void Free()
    {
        if (_space.IsValid)
        {
            // The level's bodies go back to the scene's space for the next world (and the free viewer). Play stops before the host lets go of a
            // level (a win's next level, a reload), so they are always there here.
            foreach (var body in LevelBodies()) PhysicsServer3D.BodySetSpace(body, _worldSpace);
            PhysicsServer3D.BodySetSpace(_body.GetRid(), _worldSpace);
            PhysicsServer3D.FreeRid(_space);
            _space = default;
        }
        _body.QueueFree();
        _fits.Dispose();
        _ray.Dispose();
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
            using var hit = _body.MoveAndCollide(motion);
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
        if (!_rememberFloors) return CastFloor(feet, above, below);
        if (_floors.TryGetValue((feet, above, below), out var known)) return known;
        if (_floors.Count >= MaxFloors) _floors.Clear();
        return _floors[(feet, above, below)] = CastFloor(feet, above, below);
    }

    private float? CastFloor(OniVector3 feet, float above, float below)
    {
        var space = Direct;
        float? best = null;
        _ray.CollisionMask = LevelBuilder.LevelLayer;
        foreach (var (dx, dz) in FootRays)
        {
            _ray.From = ToEngine(new OniVector3(feet.X + dx, feet.Y + above, feet.Z + dz));
            _ray.To = ToEngine(new OniVector3(feet.X + dx, feet.Y - below, feet.Z + dz));
            var hit = space.IntersectRay(_ray);
            using var release = GodotPin.Scope(hit);
            if (hit.Count == 0) continue;
            var normal = (Vector3)hit[NormalKey];
            if (Mathf.Abs(normal.Y) < FloorNormalY) continue;
            float y = ((Vector3)hit[PositionKey]).Y / OniSpace.Scale;
            if (best is null || y > best) best = y;
        }
        return best;
    }

    public bool Fits(OniVector3 feet, CharacterShape shape)
    {
        Configure(_probe, shape);
        _fits.Shape = _probe;
        _fits.Transform = new Transform3D(Basis.Identity, Center(feet, shape));
        var hits = (Godot.Collections.Array)Direct.IntersectShape(_fits, 1);
        using var release = GodotPin.Scope(hits);
        return hits.Count == 0;
    }

    public SurfaceHit? Cast(OniVector3 from, OniVector3 to) => Ray(from, to, LevelBuilder.ShotLayer);

    /// <summary>As <see cref="Cast"/> on the sight body; the hit names its piece but no texture.</summary>
    public SurfaceHit? CastSight(OniVector3 from, OniVector3 to) => Ray(from, to, LevelBuilder.SightLayer);

    /// <summary>As <see cref="CastSight"/>, but the back faces of the sight body's triangles are passed (R-Flare).</summary>
    public SurfaceHit? CastView(OniVector3 from, OniVector3 to)
    {
        _ray.HitBackFaces = false;
        try { return Ray(from, to, LevelBuilder.SightLayer); }
        finally { _ray.HitBackFaces = true; }
    }

    private SurfaceHit? Ray(OniVector3 from, OniVector3 to, uint layer)
    {
        var start = ToEngine(from);
        var end = ToEngine(to);
        if (start.DistanceSquaredTo(end) < 1e-12f) return null;
        _ray.From = start;
        _ray.To = end;
        _ray.CollisionMask = layer;
        var hit = Direct.IntersectRay(_ray);
        using var release = GodotPin.Scope(hit);
        if (hit.Count == 0) return null;
        var position = (Vector3)hit[PositionKey];
        var normal = (Vector3)hit[NormalKey];
        var direction = end - start;
        if (normal.Dot(direction) > 0) normal = -normal;   // face the segment's start
        int face = hit.TryGetValue(FaceKey, out var index) ? (int)index : -1;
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

    /// <summary>The level shape a ray hit (the collider's id, not the "collider" entry, whose <see cref="Variant"/> needs disposing, and its "shape" index); null without a level.</summary>
    private CollisionShape3D? Shape(Godot.Collections.Dictionary hit)
    {
        if (Level is null || !hit.TryGetValue(ColliderIdKey, out var id) || !hit.TryGetValue(ShapeKey, out var shape)) return null;
        if (GodotObject.InstanceFromId((ulong)id) is not CollisionObject3D body) return null;
        uint owner = body.ShapeFindOwner((int)shape);
        return body.ShapeOwnerGetOwner(owner) as CollisionShape3D;
    }

    /// <summary>
    /// The capsule for <paramref name="shape"/>. Godot keeps a capsule's height at least twice its radius by moving the other value, so setting
    /// the two in turn gave a capsule that depended on the one before whenever the shape is shorter than its width (found by saves-check, Task 12:
    /// a restored world's fresh capsule then collided otherwise). Making room first gives the same capsule whatever came before: the shape's
    /// radius and height, or, for a shape shorter than its width, half its height as the radius.
    /// </summary>
    private static void Configure(CapsuleShape3D capsule, CharacterShape shape)
    {
        float radius = shape.Radius * OniSpace.Scale, height = (shape.Top - shape.Bottom) * OniSpace.Scale;
        if (capsule.Radius == Mathf.Min(radius, height / 2) && capsule.Height == height) return;
        capsule.Height = Mathf.Max(height, 2 * radius);
        capsule.Radius = radius;
        capsule.Height = height;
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
