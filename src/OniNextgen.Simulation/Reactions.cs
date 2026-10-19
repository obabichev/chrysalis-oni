using OniNextgen.Formats.Templates;
using G = OniNextgen.Simulation.CharacterController.StateGroup;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Simulation;

/// <summary>How a fighter stands when a hit lands; it decides the reaction (combat.md §4.2).</summary>
public enum Stance { Standing, Crouching, Fallen, Airborne, Thrown }

/// <summary>The reaction rules of combat.md §4 (R-React, R-Behind, R-KDResist, R-Death) as pure functions.</summary>
public static class Reactions
{
    /// <summary>R-Behind: the attacker is more than this far (degrees) from the victim's facing.</summary>
    public const float BehindAngle = 90f;

    /// <summary>R-Stagger: a light hit longer than this staggers instead.</summary>
    public const int StaggerHitLength = 20;

    /// <summary>R-Stagger: a stagger lasts at least this long.</summary>
    public const int MinimumStagger = 30;

    public static Stance StanceOf(CharacterController c)
    {
        var a = c.Animation;
        if (a.Has(AnimationFlags.ThrowSource) || a.Has(AnimationFlags.ThrowTarget)) return Stance.Thrown;
        if (!c.OnFloor || CharacterController.Group(c.State) == G.Air) return Stance.Airborne;
        if (a.FromState is S.FallenBack or S.FallenFront || CharacterController.Group(c.State) == G.Fallen) return Stance.Fallen;
        if (CharacterController.Group(c.State) is G.Crouched or G.CrouchMoving || c.State == S.CrouchBlocking1) return Stance.Crouching;
        return Stance.Standing;
    }

    /// <summary>
    /// R-Block (combat.md §5): the hit is blocked when the part is not unblockable; the victim stands or crouches, is not
    /// hit-stunned, staggered or in its own attack's active frames; its animation gives it a block stance (BlockHigh /
    /// BlockLow, or the crouch idle in combat mode, R-CrouchStance) that matches the part's height (High parts get
    /// through to a low stance, Low parts to a high one); and the attacker stands within the block angle of its facing.
    /// </summary>
    public static bool Blocks(Fighter victim, Fighter attacker, TramAttack part, float blockAngleDegrees)
    {
        if ((part.Flags & AttackFlags.Unblockable) != 0) return false;
        var c = victim.Controller;
        var stance = StanceOf(c);
        if (stance is not (Stance.Standing or Stance.Crouching) || c.HoldTicks > 0 && !IsBlock(c.Animation)) return false;
        if (c.Animation.Type is T.Stagger or T.StaggerBehind || IsReaction(c.Animation.Type) && !c.CanInterrupt) return false;
        if (c.Animation.Attacks.Any(a => c.PoseFrame >= a.Start && c.PoseFrame <= a.End)) return false;
        bool high = c.Animation.Has(AnimationFlags.BlockHigh);
        bool low = c.Animation.Has(AnimationFlags.BlockLow)
                   || (victim.InCombat && c.State == S.Crouch && c.Animation.Type == T.Crouch);
        bool stanceMatches = (high && (part.Flags & AttackFlags.Low) == 0) || (low && (part.Flags & AttackFlags.High) == 0);
        return stanceMatches && victim.BearingTo(attacker) * 180f / MathF.PI <= blockAngleDegrees;
    }

    internal static bool IsBlock(MoveAnimation a) => a.Type == T.Block || CharacterController.Group(a.ToState) == G.Blocking;

    private static bool IsReaction(T type) => type is T.HitHead or T.HitBody or T.HitFoot or T.HitHeadBehind or T.HitBodyBehind
        or T.HitFootBehind or T.HitJewels or T.HitFootOuch or T.HitCrouch or T.HitFallen;

    /// <summary>
    /// R-FireGate: the animation keeps her from using a weapon: a stun, stagger, knockdown, blow-up or dead landing, or
    /// a hit reaction until its hit stun ends.
    /// </summary>
    public static bool Disables(CharacterController c) => c.Animation.Type switch
    {
        T.Stun or T.Stagger or T.StaggerBehind or T.Blownup or T.BlownupBehind or T.LandDead => true,
        T.KnockdownHead or T.KnockdownBody or T.KnockdownFoot or T.KnockdownCrouch => true,
        T.KnockdownHeadBehind or T.KnockdownBodyBehind or T.KnockdownFootBehind or T.KnockdownCrouchBehind => true,
        var t => (IsReaction(t) || t == T.HitCrouchBehind) && !c.CanInterrupt,
    };

    public static bool FromBehind(Fighter victim, Fighter attacker) => victim.BearingTo(attacker) * 180f / MathF.PI > BehindAngle;

    public static bool IsKnockdown(T type) => type is T.KnockdownHead or T.KnockdownBody or T.KnockdownFoot;

    /// <summary>R-KDResist: a knockdown becomes the light hit of its zone.</summary>
    public static T Light(T type) => type switch
    {
        T.KnockdownHead => T.HitHead,
        T.KnockdownBody => T.HitBody,
        T.KnockdownFoot => T.HitFoot,
        _ => type,
    };

    /// <summary>R-Death: the knockdown of a hit's zone (jewels count as body, the foot-ouch as foot).</summary>
    public static T Heavy(T type) => type switch
    {
        T.HitHead => T.KnockdownHead,
        T.HitBody or T.HitJewels => T.KnockdownBody,
        T.HitFoot or T.HitFootOuch => T.KnockdownFoot,
        _ => type,
    };

    /// <summary>The Behind variant of a hit, knockdown, stagger or blow-up (the special hits use their zone's).</summary>
    public static T Behind(T type) => type switch
    {
        T.HitHead => T.HitHeadBehind,
        T.HitBody or T.HitJewels => T.HitBodyBehind,
        T.HitFoot or T.HitFootOuch => T.HitFootBehind,
        T.KnockdownHead => T.KnockdownHeadBehind,
        T.KnockdownBody => T.KnockdownBodyBehind,
        T.KnockdownFoot => T.KnockdownFootBehind,
        T.Stagger => T.StaggerBehind,
        T.Blownup => T.BlownupBehind,
        _ => type,
    };

    /// <summary>
    /// The types to try, in order, for a reaction: the wanted one, then (from behind) the front one, then for the
    /// special hits their zone's plain hit (R-HitFallback).
    /// </summary>
    public static IEnumerable<T> Candidates(T type, bool behind)
    {
        if (behind) yield return Behind(type);
        yield return type;
        if (type == T.HitJewels) yield return T.HitBody;
        if (type == T.HitFootOuch) yield return T.HitFoot;
    }
}
