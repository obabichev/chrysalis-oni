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
    /// spot). Of one victim's throws the most specific target wins (R-DisarmHand: the one sharing more weapon bits, so a
    /// disarm over the plain throw), else the first. A disarm (a target with a weapon varient) needs a drawn weapon in
    /// the victim's hand and none in the thrower's (R-Disarm); the thrower then takes the weapon at its action frame
    /// (<see cref="Fighter.Disarming"/>). Starts both animations when it can; false otherwise (the press becomes the
    /// direction or running attack).
    /// </summary>
    public static bool TryThrow(Fighter thrower, bool kick, bool running)
    {
        var c = thrower.Controller;
        var world = thrower.World;
        if (!c.OnFloor) return false;
        (Fighter Victim, MoveChoice Throw, MoveChoice Target, Vector3 Spot, float Distance, bool Disarm)? best = null;
        foreach (var victim in world.Fighters)
        {
            if (victim == thrower || Teams.Friendly(thrower.Team, victim.Team) || !Throwable(victim)) continue;
            float distance = Vector2.Distance(thrower.Ground, victim.Ground);
            if (best is { } b && distance >= b.Distance) continue;
            if (thrower.BearingTo(victim) * 180f / MathF.PI > ConeDegrees) continue;
            if (MathF.Abs(victim.Position.Y - thrower.Position.Y) > MaxFloorDifference) continue;
            if (!LineOfSight.Clear(world.Level, thrower, victim)) continue;   // R-ClearLine: not through a wall or a shut door
            bool front = victim.BearingTo(thrower) * 180f / MathF.PI <= FrontDegrees;
            (MoveChoice Throw, MoveChoice Target, Vector3 Spot, int Weapon)? pick = null;
            foreach (var choice in c.Moves.Candidates(c.State, Kind(running, front, kick), c.Varient))
            {
                if (choice.Animation.Throw is not { } info || distance > info.Distance) continue;
                if (!c.CanInterrupt && !choice.ReplaceAtomic) continue;
                if (Target(c.Moves, victim, info.TargetType) is not { } target) continue;
                int weapon = WeaponBits(target.Animation.Varient);
                if (weapon > 0 && (!victim.Armed || thrower.Armed)) continue;   // R-Disarm
                if (pick is { } p && weapon <= p.Weapon) continue;
                var spot = Spot(thrower, info);
                if (!world.Level.Fits(spot, victim.Controller.Shape)) continue;   // R-ThrowSpace
                pick = (choice, target, spot, weapon);
            }
            if (pick is { } q) best = (victim, q.Throw, q.Target, q.Spot, distance, q.Weapon > 0);
        }
        if (best is not { } t) return false;
        thrower.Controller.Play(t.Throw.Animation, MovementSet.BlendLength(t.Throw, c.Animation));
        t.Victim.BeThrown(thrower, t.Target, thrower.Facing + t.Throw.Animation.Throw!.Angle, t.Spot);
        thrower.StartDisarm(t.Disarm ? t.Victim : null);
        thrower.EnterCombat();
        thrower.Attacks.Break();
        return true;
    }

    /// <summary>
    /// The victim's target animation of <paramref name="type"/> in the thrower's collection, looked up with the victim's
    /// varient and with its Left/Right weapon bits swapped (R-DisarmHand: every disarm target is Right*, a ninja holds
    /// its gun left); the one sharing more weapon bits wins, else the plain lookup's.
    /// </summary>
    private static MoveChoice? Target(MovementSet moves, Fighter victim, AnimationType type)
    {
        var state = victim.Controller.State;
        var varient = victim.Controller.Varient;
        var targets = moves.Candidates(state, type, varient);
        var best = targets.Count > 0 ? targets[0] : null;
        var mirror = WeaponVarients.Mirror(varient);
        if (mirror == varient || moves.Candidates(state, type, mirror) is not { Count: > 0 } mirrored) return best;
        return best is null || WeaponBits(mirrored[0].Animation.Varient) > WeaponBits(best.Animation.Varient) ? mirrored[0] : best;
    }

    private static int WeaponBits(AnimationVarient varient) => BitOperations.PopCount((uint)(varient & WeaponVarients.Mask));

    /// <summary>The victim's floor position at the start (R-ThrowPlace): the throw's x/z offset in the thrower's frame.</summary>
    public static Vector3 Spot(Fighter thrower, TramThrow info)
    {
        float sin = MathF.Sin(thrower.Facing), cos = MathF.Cos(thrower.Facing);
        var offset = new Vector2(info.Position.X * cos + info.Position.Z * sin, -info.Position.X * sin + info.Position.Z * cos)
                     * thrower.Controller.Settings.BodyScale;
        return thrower.Position + new Vector3(offset.X, 0, offset.Y);
    }

    internal static bool Throwable(Fighter f)
    {
        var a = f.Controller.Animation;
        return f.Alive && !f.Unstoppable && f.Controller.OnFloor && !f.Controller.Invulnerable
               && !a.Has(AnimationFlags.ThrowSource) && !a.Has(AnimationFlags.ThrowTarget);
    }
}
