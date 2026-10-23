using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>What an AI's look found of a character (R-Vision): nothing, a peripheral glimpse (weak) or a central sight (definite).</summary>
public enum Sighting { None, Glimpse, Sight }

/// <summary>
/// R-Vision (ai.md §2.1) as pure rules. A target point is classified against the class's vision cone around the view
/// axis: a point whose elevation over the axis's horizontal plane has a sine above <see cref="OnccVision.VerticalRange"/>
/// (the stored cos 40° compared with a sine [L]: ±50°; only checked beyond <see cref="VerticalSkipDistance"/>) or that is
/// farther than the central distance is unseen; within the central range angle a sight reaches the central
/// distance, out to the central max angle that distance shrinks to 0 linearly in the cosine; the peripheral distance
/// holds out to the peripheral range angle and shrinks to 0 at the peripheral max angle (115°) the same way. Closer
/// than the central limit is a <see cref="Sighting.Sight"/>, else closer than the peripheral limit a
/// <see cref="Sighting.Glimpse"/>. A target the AI already holds as definite stays a sight anywhere within the
/// peripheral max angle and the central distance [L]. A character is seen when one of its three target points is so
/// classified and the sight ray from the eye to it is clear (<see cref="ICollisionWorld.CastSight"/>: walls and closed
/// doors stop it, glass and invisible barriers do not; characters never); the best such point counts. Vision uses no
/// randomness. AIs look on a staggered schedule (<see cref="LooksThisTick"/>).
/// <para>The eye and the target points are estimated from the controller's capsule (ruling "Eye, view axis and target
/// points"): no posing in perception. The eye is <see cref="EyeBelowTop"/> under the capsule top (striker_easy_1 idle:
/// within 3 units of its head bone, ai.md §2.1); the view axis is the aim direction while the character aims a drawn
/// weapon, else its facing, horizontal.</para>
/// </summary>
public static class AiVision
{
    /// <summary>Ticks between two looks of an AI on its job (about once a second) [L].</summary>
    public const int LookPeriod = 59;

    /// <summary>Ticks between looks while startled and not fighting, while pursuing, and while glancing [L].</summary>
    public const int StartledPeriod = 4, PursuitPeriod = 15, GlancePeriod = 15;

    /// <summary>The AIs' looks are spread over the period by their index times this (prime to every period) [L].</summary>
    public const int StaggerFactor = 13;

    /// <summary>Within this distance of the eye the vertical limit is skipped (a target right overhead or underfoot) [L].</summary>
    public const float VerticalSkipDistance = 20;

    /// <summary>The eye is this far below the capsule top; the lowest target point this far above the feet.</summary>
    public const float EyeBelowTop = 2, FeetPointHeight = 2;

    /// <summary>How far a central sight reaches at an angle whose cosine to the view axis is <paramref name="cosAngle"/>.</summary>
    public static float CentralLimit(OnccVision cone, float cosAngle) =>
        cosAngle >= cone.CentralRange ? cone.CentralDistance
        : cosAngle >= cone.CentralMax ? cone.CentralDistance * (cosAngle - cone.CentralMax) / (cone.CentralRange - cone.CentralMax)
        : 0;

    /// <summary>How far a peripheral glimpse reaches at an angle whose cosine to the view axis is <paramref name="cosAngle"/>.</summary>
    public static float PeripheralLimit(OnccVision cone, float cosAngle) =>
        cosAngle >= cone.PeripheralRange ? cone.PeripheralDistance
        : cosAngle >= cone.PeripheralMax
            ? cone.PeripheralDistance * (cosAngle - cone.PeripheralMax) / (cone.PeripheralRange - cone.PeripheralMax)
            : 0;

    /// <summary>
    /// The cone test of one target point seen from <paramref name="eye"/> along the unit <paramref name="axis"/>; no line
    /// of sight. <paramref name="alreadyDefinite"/>: the looker holds a definite contact on the target.
    /// </summary>
    public static Sighting Classify(OnccVision cone, Vector3 eye, Vector3 axis, Vector3 target, bool alreadyDefinite)
    {
        var to = target - eye;
        float distance = to.Length();
        if (distance > cone.CentralDistance) return Sighting.None;
        if (distance < 1e-4f) return Sighting.Sight;
        if (distance > VerticalSkipDistance && MathF.Abs(Vector3.Dot(to, Up(axis))) / distance > cone.VerticalRange)
            return Sighting.None;
        float cos = Vector3.Dot(to, axis) / distance;
        if (cos < cone.PeripheralMax) return Sighting.None;
        if (alreadyDefinite) return Sighting.Sight;
        if (distance < CentralLimit(cone, cos)) return Sighting.Sight;
        return distance < PeripheralLimit(cone, cos) ? Sighting.Glimpse : Sighting.None;
    }

    /// <summary>
    /// Whether the AI with this <paramref name="index"/> looks on this tick of its <paramref name="clock"/> when it looks
    /// every <paramref name="period"/> ticks: once per period, AIs spread over it by index.
    /// </summary>
    public static bool LooksThisTick(int clock, int index, int period) =>
        Mod((long)index * StaggerFactor, period) == Mod(clock, period);

    /// <summary>The eye: the feet raised to <see cref="EyeBelowTop"/> under the capsule top.</summary>
    public static Vector3 Eye(Fighter f) => f.Position + new Vector3(0, f.Controller.Shape.Top - EyeBelowTop, 0);

    /// <summary>The unit view axis: the aim direction while aiming (yaw from the facing, pitch), else the facing.</summary>
    public static Vector3 Axis(Fighter f)
    {
        if (f.Aim is not { } aim) return new Vector3(MathF.Sin(f.Facing), 0, MathF.Cos(f.Facing));
        float heading = f.Facing + aim.Yaw, cosPitch = MathF.Cos(aim.Pitch);
        return new Vector3(MathF.Sin(heading) * cosPitch, MathF.Sin(aim.Pitch), MathF.Cos(heading) * cosPitch);
    }

    /// <summary>The points a looker tries to see: the feet raised by <see cref="FeetPointHeight"/>, the pelvis, the eye height.</summary>
    public static IReadOnlyList<Vector3> TargetPoints(Fighter f) => new[]
    {
        f.Position + new Vector3(0, FeetPointHeight, 0), LineOfSight.Pelvis(f), Eye(f),
    };

    /// <summary>
    /// What <paramref name="looker"/> sees of <paramref name="target"/> now: the best classification among the target
    /// points whose sight ray from the eye is clear (a ray is cast only for a point that would improve the result).
    /// </summary>
    public static Sighting Look(ICollisionWorld level, Fighter looker, OnccVision cone, Fighter target, bool alreadyDefinite)
    {
        var eye = Eye(looker);
        var axis = Axis(looker);
        var best = Sighting.None;
        foreach (var point in TargetPoints(target))
        {
            var seen = Classify(cone, eye, axis, point, alreadyDefinite);
            if (seen > best && level.CastSight(eye, point) is null) best = seen;
            if (best == Sighting.Sight) break;
        }
        return best;
    }

    /// <summary>The axis's up: perpendicular to it in the vertical plane through it (world up for a horizontal axis).</summary>
    private static Vector3 Up(Vector3 axis)
    {
        var right = new Vector3(-axis.Z, 0, axis.X);
        if (right.LengthSquared() < 1e-12f) return Vector3.UnitZ;
        return Vector3.Normalize(Vector3.Cross(right, axis));
    }

    private static int Mod(long value, int period) => (int)(((value % period) + period) % period);
}
