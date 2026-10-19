using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// Bone spheres for synthetic fighters, whose animations have no bone tracks: a column of 19 spheres of radius 1.5 from
/// the feet up to the capsule's top. While an animation with attack parts plays, the bones of its parts stand in a line
/// from 2 units ahead to <see cref="MoveAnimation.MaxReach"/> ahead (at height 9, or 3 for Low parts) on every frame, so
/// only the active-frame rule decides when they hit, and anything up to reach + 3 units ahead is touched. The fists'
/// <see cref="BoneTransform"/> is Konoko's right fist in <c>KONPISidle1</c> frame 0 (docs/formats/weapons.md §8 grip
/// oracle: at (−2.07, 13.16, 4.54), X forward, Z up; the left fist mirrored), whatever the pose; the other bones sit at
/// their spheres, unrotated.
/// </summary>
public sealed class StickHitShape : IHitShape
{
    public const float Radius = 1.5f;
    public static readonly StickHitShape Instance = new();

    /// <summary>The right fist of the grip oracle in the character frame: position, X, Y and Z axes.</summary>
    public static readonly (Vector3 Position, Vector3 X, Vector3 Y, Vector3 Z) RightFist =
        (new Vector3(-2.07f, 13.16f, 4.54f), new Vector3(0, 0.01f, 1), new Vector3(0.98f, -0.2f, 0), new Vector3(0.2f, 0.98f, -0.01f));

    public Matrix4x4 BoneTransform(CharacterController c, Pose pose, int bone)
    {
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, c.Facing);
        Vector3 Turn(Vector3 v) => Vector3.Transform(v, turn);
        if (bone is (int)Bone.RightFist or (int)Bone.LeftFist)
        {
            var (p, x, y, z) = RightFist;
            if (bone == (int)Bone.LeftFist) (p, y, z) = (p with { X = -p.X }, y with { Y = -y.Y }, z with { X = -z.X });
            var (wx, wy, wz, wp) = (Turn(x), Turn(y), Turn(z), c.Position + Turn(p));
            return new Matrix4x4(wx.X, wx.Y, wx.Z, 0, wy.X, wy.Y, wy.Z, 0, wz.X, wz.Y, wz.Z, 0, wp.X, wp.Y, wp.Z, 1);
        }
        Span<Sphere> spheres = stackalloc Sphere[Bones.Count];
        Spheres(c, spheres);
        return Matrix4x4.CreateFromQuaternion(turn) * Matrix4x4.CreateTranslation(spheres[bone].Center);
    }

    public void Spheres(CharacterController c, Span<Sphere> world)
    {
        var a = c.Animation;
        var attacking = BoneMask.None;
        bool low = false;
        foreach (var part in a.Attacks)
        {
            attacking |= part.Bones;
            low |= (part.Flags & AttackFlags.Low) != 0;
        }
        float top = MathF.Max(c.Shape.Top - Radius, Radius);
        var forward = new Vector3(MathF.Sin(c.Facing), 0, MathF.Cos(c.Facing));
        int count = BitOperations.PopCount((uint)attacking), k = 0;
        for (int i = 0; i < Bones.Count; i++)
        {
            if (attacking.Contains(i))
            {
                float along = count == 1 ? a.MaxReach : 2 + (a.MaxReach - 2) * k++ / (count - 1);
                world[i] = new Sphere(c.Position + forward * along + new Vector3(0, low ? 3 : 9, 0), Radius);
            }
            else
            {
                world[i] = new Sphere(c.Position + new Vector3(0, Radius + (top - Radius) * i / (Bones.Count - 1), 0), Radius);
            }
        }
    }
}
