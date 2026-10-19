using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// The pose a controller shows (docs/formats/movement.md §4, R-Blend). After each tick, <see cref="Update"/> samples the
/// current animation at the controller's frame and layers its active overlays on top (<see cref="Frame"/>,
/// R-OverlayPose); when an animation has just started, the pose shown on the previous tick is captured and blended into
/// the new one over the transition's blend length. With an aim (<see cref="Update"/>'s second argument) and the class's
/// aiming screens, the animation frame is first bent toward the aim (weapons.md §3.2). <see cref="Interpolated"/> gives
/// the pose between the last two ticks for rendering at any frame rate. Poses carry rotations and the pelvis height;
/// the controller's position places the character (root motion is never sampled here).
/// </summary>
public sealed class CharacterPoser
{
    private readonly AimingScreens _screens;
    private Pose? _captured;
    private int _transitions;

    public CharacterPoser(CharacterController controller, AimingScreens? screens = null)
    {
        _screens = screens ?? AimingScreens.None;
        Current = Previous = Frame(controller, _screens);
        _transitions = controller.Transitions;
    }

    /// <summary>The pose after the last tick.</summary>
    public Pose Current { get; private set; }

    /// <summary>The pose after the tick before.</summary>
    public Pose Previous { get; private set; }

    /// <summary>Call once after every <see cref="CharacterController.Step"/>; <paramref name="aim"/> null: no aiming.</summary>
    public void Update(CharacterController controller, AimAngles? aim = null)
    {
        Previous = Current;
        if (controller.Transitions != _transitions)
        {
            // A final rotation turned the character frame: keep the captured body where it was in the world.
            _captured = controller.TransitionTurn == 0 ? Current : Turned(Current, -controller.TransitionTurn);
            Previous = controller.TransitionTurn == 0 ? Previous : Turned(Previous, -controller.TransitionTurn);
            _transitions = controller.Transitions;
        }
        var target = Frame(controller, _screens, aim);
        int ticks = controller.Frame;   // ticks since the animation started
        if (_captured is not null && ticks < controller.BlendLength)
        {
            Current = Blend(_captured, target, ticks / (float)controller.BlendLength);
            return;
        }
        _captured = null;
        Current = target;
    }

    /// <summary>The pose between the previous tick (<paramref name="alpha"/> 0) and the last one (1).</summary>
    public Pose Interpolated(float alpha) => Blend(Previous, Current, Math.Clamp(alpha, 0, 1));

    /// <summary>
    /// The controller's pose without the transition blend: the animation frame, bent toward <paramref name="aim"/> by its
    /// aiming screen when the animation has DoAim and not DontAim and a screen answers its aiming type and the varient
    /// (with the weapon bit), then the weapon overlay and the hit overlay layered on top. The weapon grip and the muzzles
    /// use it (it agrees with the shown pose except during blends).
    /// </summary>
    public static Pose Frame(CharacterController controller, AimingScreens? screens = null, AimAngles? aim = null)
    {
        var animation = controller.Animation;
        var pose = Sample(animation, controller.PoseFrame);
        if (aim is { } a && screens is not null && animation.Has(AnimationFlags.DoAim) && !animation.Has(AnimationFlags.DontAim)
            && screens.For(animation.AimingType, (controller.Varient & ~WeaponVarients.Mask) | controller.WeaponVarient) is { } screen)
            pose = AimingScreens.Apply(pose, screen, a);
        foreach (var slot in new[] { OverlaySlot.Weapon, OverlaySlot.Hit })
            if (controller.Overlay(slot) is { Animation: { } overlay } track) pose = Layer(pose, overlay, track.Frame);
        return pose;
    }

    /// <summary>
    /// R-OverlayPose: the overlay's replaced bones take its rotation at <paramref name="frame"/>; its used (not replaced)
    /// bones add its rotation relative to its first frame (base · first⁻¹ · frame, in the bone's own frame); every other
    /// bone and the pelvis position stay as they are.
    /// </summary>
    public static Pose Layer(Pose pose, MoveAnimation overlay, int frame)
    {
        if ((overlay.UsedBones | overlay.ReplacedBones) == BoneMask.None) return pose;
        var at = Sample(overlay, frame);
        var first = Sample(overlay, 0);
        var rotations = (Quaternion[])pose.Rotations.Clone();
        for (int b = 0; b < Bones.Count; b++)
        {
            if (overlay.ReplacedBones.Contains(b)) rotations[b] = at.Rotations[b];
            else if (overlay.UsedBones.Contains(b))
                rotations[b] = Quaternion.Normalize(pose.Rotations[b] * Quaternion.Conjugate(first.Rotations[b]) * at.Rotations[b]);
        }
        return new Pose(rotations, pose.Root);
    }

    /// <summary>An animation's pose at a frame, without root motion; the rest pose at the frame's height when it has no source.</summary>
    public static Pose Sample(MoveAnimation animation, int frame)
    {
        if (animation.Source is { } source) return PoseSampler.SampleFrame(source, frame, loop: false, rootMotion: false);
        return new Pose(Enumerable.Repeat(Quaternion.Identity, Bones.Count).ToArray(),
            new Vector3(0, animation.Heights[Math.Clamp(frame, 0, animation.FrameCount - 1)], 0));
    }

    /// <summary>The pose turned about +Y by <paramref name="radians"/> (the pelvis carries the turn, the rest is relative).</summary>
    public static Pose Turned(Pose pose, float radians)
    {
        var rotations = (Quaternion[])pose.Rotations.Clone();
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, radians);
        rotations[0] = Quaternion.Normalize(turn * rotations[0]);
        return new Pose(rotations, Vector3.Transform(pose.Root, turn));
    }

    /// <summary>Per-bone nlerp and a linear root between two poses.</summary>
    public static Pose Blend(Pose from, Pose to, float t)
    {
        var rotations = new Quaternion[Bones.Count];
        for (int b = 0; b < Bones.Count; b++) rotations[b] = PoseSampler.Nlerp(from.Rotations[b], to.Rotations[b], t);
        return new Pose(rotations, Vector3.Lerp(from.Root, to.Root, t));
    }
}
