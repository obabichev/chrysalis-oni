using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>An aim direction relative to the character's facing, in radians: + yaw is to her left, + pitch is up.</summary>
public readonly record struct AimAngles(float Yaw, float Pitch);

/// <summary>
/// A class's aiming screens (docs/formats/weapons.md §3.2): the choice of a screen for the base animation and the bending
/// of a pose toward an aim direction. The grid frames are blended bilinearly at the aim's place in the grid and added to
/// the pose relative to the centre frame (pose · centre⁻¹ · aimed on every bone the screen uses), so aiming straight
/// ahead leaves the pose as it is.
/// </summary>
public sealed class AimingScreens
{
    public static readonly AimingScreens None = new(Array.Empty<AimingScreen>());

    public AimingScreens(IReadOnlyList<AimingScreen> screens) => Screens = screens;

    public IReadOnlyList<AimingScreen> Screens { get; }

    /// <summary>
    /// The screen for a base animation's aiming type under the active varient: screens of that type, else the Anything
    /// screens, narrowed by R-Varient (a screen's varient within active ∪ Combat; the most shared bits, a weapon bit
    /// counting twice; then the fewest extra bits); the first in TRSC order wins. Null for aiming type None or no screen.
    /// </summary>
    public AimingScreen? For(AnimationType aimingType, AnimationVarient active)
    {
        if (aimingType == AnimationType.None) return null;
        var allowed = Screens.Where(s => (s.Varient & ~(active | MovementSet.Borrowable)) == 0).ToList();
        var typed = allowed.Where(s => s.Type == aimingType).ToList();
        if (typed.Count == 0) typed = allowed.Where(s => s.Type == AnimationType.Anything).ToList();
        if (typed.Count == 0) return null;
        int Shared(AimingScreen s) => BitOperations.PopCount((uint)(s.Varient & active))
                                      + BitOperations.PopCount((uint)(s.Varient & active & WeaponVarients.Mask));
        int Extra(AimingScreen s) => BitOperations.PopCount((uint)(s.Varient & ~active));
        return typed.OrderByDescending(Shared).ThenBy(Extra).First();
    }

    /// <summary>The aim limited to the screen's range (pistol ±90° yaw, ±60° pitch; rifle ±90° yaw in two steps).</summary>
    public static AimAngles Clamp(AimingScreen screen, AimAngles aim) =>
        new(Math.Clamp(aim.Yaw, -screen.MaxRight, screen.MaxLeft), Math.Clamp(aim.Pitch, -screen.MaxDown, screen.MaxUp));

    /// <summary>The pose bent toward <paramref name="aim"/> (clamped) by the screen; bones the screen does not use stay.</summary>
    public static Pose Apply(Pose pose, AimingScreen screen, AimAngles aim)
    {
        aim = Clamp(screen, aim);
        float column = aim.Yaw >= 0
            ? screen.LeftFrames - (screen.LeftStep > 0 ? aim.Yaw / screen.LeftStep : 0)
            : screen.LeftFrames + (screen.RightStep > 0 ? -aim.Yaw / screen.RightStep : 0);
        float row = aim.Pitch >= 0
            ? screen.UpFrames - (screen.UpStep > 0 ? aim.Pitch / screen.UpStep : 0)
            : screen.UpFrames + (screen.DownStep > 0 ? -aim.Pitch / screen.DownStep : 0);
        int c0 = Math.Clamp((int)MathF.Floor(column), 0, screen.Columns - 1), c1 = Math.Min(c0 + 1, screen.Columns - 1);
        int r0 = Math.Clamp((int)MathF.Floor(row), 0, screen.Rows - 1), r1 = Math.Min(r0 + 1, screen.Rows - 1);
        float u = Math.Clamp(column - c0, 0, 1), v = Math.Clamp(row - r0, 0, 1);
        Pose Frame(int r, int c) => PoseSampler.SampleFrame(screen.Animation, screen.FrameAt(r, c), loop: false, rootMotion: false);
        var centre = Frame(screen.UpFrames, screen.LeftFrames);
        Pose p00 = Frame(r0, c0), p01 = Frame(r0, c1), p10 = Frame(r1, c0), p11 = Frame(r1, c1);
        var mask = screen.Animation.Header.UsedBones | screen.Animation.Header.ReplacedBones;

        var rotations = (Quaternion[])pose.Rotations.Clone();
        for (int b = 0; b < Bones.Count; b++)
        {
            if (!mask.Contains(b)) continue;
            var top = PoseSampler.Nlerp(p00.Rotations[b], p01.Rotations[b], u);
            var bottom = PoseSampler.Nlerp(p10.Rotations[b], p11.Rotations[b], u);
            var aimed = PoseSampler.Nlerp(top, bottom, v);
            rotations[b] = Quaternion.Normalize(pose.Rotations[b] * Quaternion.Conjugate(centre.Rotations[b]) * aimed);
        }
        return new Pose(rotations, pose.Root);
    }
}
