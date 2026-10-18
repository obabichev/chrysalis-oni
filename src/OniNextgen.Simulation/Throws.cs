using System.Numerics;
using OniNextgen.Formats.Templates;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Simulation;

/// <summary>Throw selection and placement (docs/formats/throws-and-inputs.md §5, R-Throw, R-ThrowPlace, R-ThrowSpace).</summary>
public static class Throws
{
    /// <summary>R-ThrowCone: the victim must be within this many degrees of the thrower's facing.</summary>
    public const float ConeDegrees = 45f;

    /// <summary>R-ThrowSide: the thrower within this many degrees of the victim's facing throws it from the front.</summary>
    public const float FrontDegrees = 90f;

    /// <summary>Both fighters stand on floors at most this far apart in height (the step height).</summary>
    public const float MaxFloorDifference = 4f;

    /// <summary>The standing or running throw type for a side and button.</summary>
    public static T Kind(bool running, bool front, bool kick) => (running, front, kick) switch
    {
        (false, true, false) => T.ThrowForwardPunch,
        (false, true, true) => T.ThrowForwardKick,
        (false, false, false) => T.ThrowBackwardPunch,
        (false, false, true) => T.ThrowBackwardKick,
        (true, true, false) => T.RunThrowForwardPunch,
        (true, true, true) => T.RunThrowForwardKick,
        (true, false, false) => T.RunThrowBackwardPunch,
        _ => T.RunThrowBackwardKick,
    };

    /// <summary>
    /// R-Throw: tries to throw the nearest opponent that the data allows (range, front/back, cone, floor, the victim's
    /// state having a target animation in the thrower's collection, not invulnerable, room for the victim at its start
    /// spot). Starts both animations when it can; false otherwise (the press becomes the direction or running attack).
    /// </summary>
    public static bool TryThrow(Fighter thrower, bool kick, bool running)
    {
        var c = thrower.Controller;
        var world = thrower.World;
        if (!c.OnFloor) return false;
        (Fighter Victim, MoveChoice Throw, MoveChoice Target, Vector3 Spot, float Distance)? best = null;
        foreach (var victim in world.Fighters)
        {
            if (victim == thrower || victim.Team == thrower.Team || !Throwable(victim)) continue;
            float distance = Vector2.Distance(thrower.Ground, victim.Ground);
            if (best is { } b && distance >= b.Distance) continue;
            if (thrower.BearingTo(victim) * 180f / MathF.PI > ConeDegrees) continue;
            if (MathF.Abs(victim.Position.Y - thrower.Position.Y) > MaxFloorDifference) continue;
            bool front = victim.BearingTo(thrower) * 180f / MathF.PI <= FrontDegrees;
            foreach (var choice in c.Moves.Candidates(c.State, Kind(running, front, kick), c.Varient))
            {
                if (choice.Animation.Throw is not { } info || distance > info.Distance) continue;
                if (!c.CanInterrupt && !choice.ReplaceAtomic) continue;
                var targets = c.Moves.Candidates(victim.Controller.State, info.TargetType, victim.Controller.Varient);
                if (targets.Count == 0) continue;
                var spot = Spot(thrower, info);
                if (!world.Level.Fits(spot, victim.Controller.Shape)) continue;   // R-ThrowSpace
                best = (victim, choice, targets[0], spot, distance);
                break;
            }
        }
        if (best is not { } t) return false;
        thrower.Controller.Play(t.Throw.Animation, MovementSet.BlendLength(t.Throw, c.Animation));
        t.Victim.BeThrown(thrower, t.Target, thrower.Facing + t.Throw.Animation.Throw!.Angle, t.Spot);
        thrower.EnterCombat();
        thrower.Attacks.Break();
        return true;
    }

    /// <summary>The victim's floor position at the start (R-ThrowPlace): the throw's x/z offset in the thrower's frame.</summary>
    public static Vector3 Spot(Fighter thrower, TramThrow info)
    {
        float sin = MathF.Sin(thrower.Facing), cos = MathF.Cos(thrower.Facing);
        var offset = new Vector2(info.Position.X * cos + info.Position.Z * sin, -info.Position.X * sin + info.Position.Z * cos)
                     * thrower.Controller.Settings.BodyScale;
        return thrower.Position + new Vector3(offset.X, 0, offset.Y);
    }

    private static bool Throwable(Fighter f)
    {
        var a = f.Controller.Animation;
        return f.Alive && f.Controller.OnFloor && !f.Controller.Invulnerable
               && !a.Has(AnimationFlags.ThrowSource) && !a.Has(AnimationFlags.ThrowTarget);
    }
}
