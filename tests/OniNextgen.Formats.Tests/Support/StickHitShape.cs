using System.Numerics;

using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Support;

/// <summary>
/// Bone spheres for synthetic fighters, whose animations have no bone tracks: a column of 19 spheres of radius 1.5 from
/// the feet up to the capsule's top. While an animation with attack parts plays, the bones of its parts stand in a line
/// from 2 units ahead to <see cref="MoveAnimation.MaxReach"/> ahead (at height 9, or 3 for Low parts) on every frame, so
/// only the active-frame rule decides when they hit, and anything up to reach + 3 units ahead is touched.
/// </summary>
public sealed class StickHitShape : IHitShape
{
    public const float Radius = 1.5f;
    public static readonly StickHitShape Instance = new();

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
