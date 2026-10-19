using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

public readonly record struct Sphere(Vector3 Center, float Radius)
{
    public bool Touches(Sphere other) => Vector3.DistanceSquared(Center, other.Center) <= (Radius + other.Radius) * (Radius + other.Radius);
}

/// <summary>Where a fighter's 19 bones are, as spheres in the world, for the hit test (combat.md §3, R-HitTest).</summary>
public interface IHitShape
{
    /// <summary>Fills <paramref name="world"/> (19 entries, bone order) for the controller's current animation frame and place.</summary>
    void Spheres(CharacterController controller, Span<Sphere> world);

    /// <summary>
    /// A bone's world transform in <paramref name="pose"/> at the controller's place and facing (row-vector: rows = the
    /// bone's X, Y, Z axes scaled by the body size, then its position): the weapon hand's fist is the grip (R-Grip).
    /// </summary>
    Matrix4x4 BoneTransform(CharacterController controller, Pose pose, int bone);
}

/// <summary>
/// R-HitTest: one sphere per bone, centred on the bone mesh's bounding box with the farthest vertex as radius, posed at
/// the current animation frame (no transition blend: the hit test sees the animation's own frame), scaled by the body
/// size and placed at the feet with the facing.
/// </summary>
public sealed class PosedHitShape : IHitShape
{
    private readonly Body _body;
    private readonly Sphere[] _local;
    private readonly float _scale;

    public PosedHitShape(Body body, float scale)
    {
        _body = body;
        _scale = scale;
        _local = body.Parts.Select(p => Bound(p.Mesh.Positions)).ToArray();
    }

    /// <summary>The bone spheres in each part's own frame (unscaled).</summary>
    public IReadOnlyList<Sphere> Local => _local;

    public void Spheres(CharacterController controller, Span<Sphere> world)
    {
        var pose = CharacterPoser.Sample(controller.Animation, controller.PoseFrame);
        var bones = pose.World(_body);
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, controller.Facing);
        for (int i = 0; i < Bones.Count; i++)
        {
            var centre = bones[i].Apply(_local[i].Center) * _scale;
            world[i] = new Sphere(controller.Position + Vector3.Transform(centre, turn), _local[i].Radius * _scale);
        }
    }

    public Matrix4x4 BoneTransform(CharacterController controller, Pose pose, int bone)
    {
        var b = pose.World(_body)[bone];
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, controller.Facing);
        return Matrix4x4.CreateScale(_scale) * Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(turn * b.Rotation))
               * Matrix4x4.CreateTranslation(controller.Position + Vector3.Transform(b.Position * _scale, turn));
    }

    private static Sphere Bound(Vector3[] points)
    {
        if (points.Length == 0) return new Sphere(Vector3.Zero, 0);
        var min = points.Aggregate(Vector3.Min);
        var max = points.Aggregate(Vector3.Max);
        var centre = (min + max) / 2;
        return new Sphere(centre, points.Max(p => Vector3.Distance(p, centre)));
    }
}
