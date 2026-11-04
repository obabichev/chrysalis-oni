using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>A particle damage action's DamageType (docs/formats/particles.md §6.2); it picks the victim's reaction.</summary>
public enum ParticleDamageType { Normal, MinorStun, MajorStun, MinorKnockdown, MajorKnockdown, Blownup, Pickup }

/// <summary>
/// One particle's damage to one character, as read from its DamageChar or DamageBlast action (after the blast falloff):
/// hit points, stun ticks, knockback units, the type, and the direction of the shot (DamageChar: the particle's
/// velocity; DamageBlast: blast centre → victim), whose horizontal part decides knockback and "behind" (R-KBDir).
/// <see cref="FromWeapon"/>: the particle comes from a character's weapon (it has a shooter), which
/// <c>chr_weapon_immune</c> ignores.
/// </summary>
public readonly record struct ShotDamage(Fighter? Owner, string ParticleClass, float Damage, float StunDamage, float Knockback,
    ParticleDamageType Type, Vector3 Direction, bool FromWeapon = false);

/// <summary>
/// A character was shot (spec §7.9): the tick, the damage owner (null when it has none or left the world), the victim,
/// the particle class, the damage type, the hit points taken, the reaction animation started (null: none) and whether
/// the hit overlay played. Shots are not melee hits: they have no attack animation or part (<see cref="HitEvent"/>).
/// </summary>
public sealed record ShotEvent(int Tick, Fighter? Owner, Fighter Victim, string ParticleClass, ParticleDamageType Type,
    int Damage, AnimationType? Reaction, bool Overlay);

/// <summary>The fixed lengths of the shot reactions (particles.md §6.2).</summary>
public static class ShotReactions
{
    /// <summary>A MajorStun staggers for this many ticks before its stun loop.</summary>
    public const int MajorStunStagger = 30;

    /// <summary>A MinorKnockdown sum between the stagger and the fall thresholds staggers for this many ticks.</summary>
    public const int MinorKnockdownStagger = 22;
}

/// <summary>The damage actions (particles.md §6.1), applied at once through <see cref="Fighter.TakeShot"/>.</summary>
internal static class ParticleDamage
{
    /// <summary>
    /// DamageChar (Damage, StunDamage, KnockBack, DamageType, SelfImmune, CanHitMultiple): the character the particle
    /// hit this tick, along the particle's velocity; nothing without a character hit or when SelfImmune spares the shooter.
    /// Random parameters draw per hit (R-Draw). What it takes off shows at the hit point (R-HealthFlash).
    /// </summary>
    public static void Char(ParticleWorld w, Particle p, CompiledAction a)
    {
        if (p.LastHit is not { Victim: { } victim } hit) return;
        if (Read(w, p, a, 4) != 0 && victim == p.Shooter) return;
        float damage = Read(w, p, a, 0), stun = Read(w, p, a, 1), knockback = Read(w, p, a, 2);
        var direction = p.Velocity.LengthSquared() > 1e-12f ? p.Velocity : p.Forward;
        int before = victim.Health;
        victim.TakeShot(new ShotDamage(p.Owner, p.Class.Name, damage, stun, knockback, Type(w, p, a, 3), direction, p.Shooter is not null));
        HealthFlash.AfterShot(w, victim, before, hit.Point, hit.Normal);
    }

    /// <summary>
    /// DamageBlast (Damage, StunDamage, KnockBack, Radius, FallOff, DamageType, SelfImmune, DamageEnvironment): every
    /// living character whose nearest bone sphere surface is within Radius of the particle (R-BlastDist), in fighter
    /// order; FallOff scales damage, stun and knockback by (Radius − d) / Radius; knockback away from the centre. No
    /// line-of-sight test unless <see cref="CombatSettings.BlastLineOfSight"/> (R-BlastLOS). With DamageEnvironment set
    /// (read only when the world has an environment) every breakable pane within Radius breaks too (R-Glass); so does the
    /// blast of a placed particle's Explode list, the scripts' charges (R-ChargeGlass, inferred).
    /// </summary>
    public static void Blast(ParticleWorld w, Particle p, CompiledAction a)
    {
        float radius = Read(w, p, a, 3);
        bool falloff = Read(w, p, a, 4) != 0, selfImmune = Read(w, p, a, 6) != 0;
        var type = Type(w, p, a, 5);
        var centre = p.Position + p.Offset;
        var fighters = w.Fighters;
        for (int i = 0; i < fighters.Count; i++)
        {
            var f = fighters[i];
            if (!f.Alive || selfImmune && f == p.Shooter) continue;
            var (distance, nearest) = Nearest(centre, f.HitSpheres());
            if (distance > radius) continue;
            if (w.Settings.BlastLineOfSight && w.Level.Cast(centre, nearest) is not null) continue;
            float scale = falloff && radius > 0 ? (radius - distance) / radius : 1;
            var away = f.Position - centre;
            if (new Vector2(away.X, away.Z).LengthSquared() < 1e-8f) away = p.Velocity.LengthSquared() > 1e-12f ? p.Velocity : p.Forward;
            float damage = Read(w, p, a, 0) * scale, stun = Read(w, p, a, 1) * scale, knockback = Read(w, p, a, 2) * scale;
            int before = f.Health;
            f.TakeShot(new ShotDamage(p.Owner, p.Class.Name, damage, stun, knockback, type, away, p.Shooter is not null));
            HealthFlash.AfterShot(w, f, before, nearest, centre - nearest);
        }
        if (w.Environment is { } environment && (Read(w, p, a, 7) != 0 || IsCharge(p, a))) environment.Blast(centre, radius);
    }

    /// <summary>
    /// R-ChargeGlass: the blast is on the Explode list of a particle the level placed. In the data these are exactly
    /// <c>charge_small</c> and <c>charge_medium</c>, which the scripts set off to break glass and whose DamageEnvironment
    /// input is empty (level-objects.md §6).
    /// </summary>
    private static bool IsCharge(Particle p, CompiledAction a)
    {
        if (!p.Placed) return false;
        var (first, end) = p.Class.Range(ParticleEvent.Explode);
        return a.Index >= first && a.Index < end;
    }

    /// <summary>The distance from <paramref name="point"/> to the nearest sphere surface (0 inside) and that sphere's centre.</summary>
    private static (float Distance, Vector3 Centre) Nearest(Vector3 point, ReadOnlySpan<Sphere> spheres)
    {
        float best = float.PositiveInfinity;
        var centre = point;
        foreach (var s in spheres)
        {
            float d = MathF.Max(0, Vector3.Distance(point, s.Center) - s.Radius);
            if (d < best) (best, centre) = (d, s.Center);
        }
        return (best, centre);
    }

    private static float Read(ParticleWorld w, Particle p, CompiledAction a, int input) => a.In(input).Read(p, w.Random);

    /// <summary>The DamageType input; anything outside 0–5 (6 Pickup is not reached) counts as Normal.</summary>
    private static ParticleDamageType Type(ParticleWorld w, Particle p, CompiledAction a, int input) =>
        (int)MathF.Round(Read(w, p, a, input)) is var t && t is >= 0 and <= (int)ParticleDamageType.Blownup
            ? (ParticleDamageType)t : ParticleDamageType.Normal;
}
