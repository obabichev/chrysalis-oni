using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// A particle's hit this tick: the point and the surface normal (facing the particle), the hit material (the wall
/// texture's through the texture → material table, or the hit bone's), the character hit (null for walls) and its bone
/// (−1 for walls).
/// </summary>
public readonly record struct ParticleHit(Vector3 Point, Vector3 Normal, string Material, Fighter? Victim, int Bone);

/// <summary>
/// Collision of particles with the level and the effects of hits (docs/formats/particles.md §4, §7). R-PartCollide: a
/// particle that collides with walls sweeps the segment from where it was (drawn and collided, with its spiral offset)
/// to where it is now, never samples; every reached wall-colliding class has CollisionRadius 0, so the sweep is a ray
/// (<see cref="ICollisionWorld.Cast"/> against the shot geometry, R-ShotGeometry). At the first hit the particle moves to
/// the hit point (a hair off the surface) and runs HitWall, or Explode when it is primed (R-Prime).
/// </summary>
public static class ParticleCollision
{
    /// <summary>How far off the surface a hit particle is put, so its next sweep starts in front of the wall.</summary>
    public const float SurfaceGap = 0.05f;

    internal static void Sweep(ParticleWorld w, Particle p, Vector3 from)
    {
        if (!p.Class.CollidesWithWalls) return;
        var to = p.Position + p.Offset;
        if (Vector3.DistanceSquared(from, to) < 1e-10f || w.Level.Cast(from, to) is not { } hit) return;
        p.Position = hit.Point + hit.Normal * SurfaceGap - p.Offset;
        p.LastHit = new ParticleHit(hit.Point, hit.Normal, w.Library.Impacts.MaterialOf(hit.Texture), null, -1);
        Raise(w, p, ParticleEvent.HitWall);
    }

    /// <summary>Runs a hit event, or Explode instead when the particle is primed (once).</summary>
    internal static void Raise(ParticleWorld w, Particle p, ParticleEvent e)
    {
        if (p.Primed)
        {
            p.Primed = false;
            e = ParticleEvent.Explode;
        }
        w.Send(p, e);
    }

    /// <summary>R-Bounce: the velocity reflected about the hit normal, its normal part × ElasticDirect, its tangential part × ElasticGlancing.</summary>
    internal static void Bounce(Particle p, float direct, float glancing)
    {
        if (p.LastHit is not { } hit) return;
        float into = Vector3.Dot(p.Velocity, hit.Normal);
        if (into >= 0) return;
        var normal = into * hit.Normal;
        p.Velocity = -normal * direct + (p.Velocity - normal) * glancing;
    }

    /// <summary>CollisionEffect: the Effect class at the hit point pushed WallOffset off the surface, oriented by Orientation (R-ImpactOrient).</summary>
    internal static void CollisionEffect(ParticleWorld w, Particle p, ParticleClass? effect, float wallOffset, int orientation)
    {
        if (effect is null) return;
        var (point, normal) = Where(p);
        // Attach: walls do not move, so an effect on a wall stays put; 4b never attaches effects to characters.
        w.Create(effect, point + normal * wallOffset, Orient(orientation, p, normal), Vector3.Zero,
            effect.HasDamageOwner ? p.Owner : null, null, slot: false, parent: p);
    }

    /// <summary>
    /// ImpactEffect: the impact table's particles for (ImpactType, the hit material, ImpactModifier) (R-Impact per
    /// component), each at the hit point (Location 1: pushed Offset off the surface) and oriented by its Orientation.
    /// Without a hit this tick (a Lifetime explosion) the material is Default and the point is the particle's.
    /// </summary>
    internal static void ImpactEffect(ParticleWorld w, Particle p, string impact, ImpactModifier modifier)
    {
        var (point, normal) = Where(p);
        string material = p.LastHit?.Material ?? ImpactData.DefaultMaterial;
        foreach (var e in w.Library.ImpactParticles(impact, material, modifier))
        {
            if (w.Library.Find(e.ClassName) is not { } cls) continue;
            var position = e.Location == 1 ? point + normal * e.Offset : point;
            w.Create(cls, position, Orient(e.Orientation, p, normal), Vector3.Zero, cls.HasDamageOwner ? p.Owner : null,
                null, slot: false, parent: p);
        }
    }

    /// <summary>The hit point and normal this tick, else the particle's place with world up.</summary>
    private static (Vector3 Point, Vector3 Normal) Where(Particle p) =>
        p.LastHit is { } hit ? (hit.Point, hit.Normal) : (p.Position + p.Offset, Vector3.UnitY);

    /// <summary>
    /// R-ImpactOrient (OBD:BINA/ONIE's reading): 0 the particle's own frame, 1 reversed (facing back along its travel),
    /// 2 its travel reflected about the surface, 3 along the surface normal.
    /// </summary>
    private static Quaternion Orient(int code, Particle p, Vector3 normal)
    {
        var travel = (p.LastHit is { } hit ? hit.Point : p.Position) - p.PreviousPosition;
        var direction = travel.LengthSquared() > 1e-10f ? Vector3.Normalize(travel)
            : p.Velocity.LengthSquared() > 1e-12f ? Vector3.Normalize(p.Velocity) : p.Forward;
        return code switch
        {
            1 => ParticleMath.Frame(-direction, Vector3.UnitY),
            2 => ParticleMath.Frame(Vector3.Reflect(direction, normal), Vector3.UnitY),
            3 => ParticleMath.Frame(normal, Vector3.UnitY),
            _ => p.Orientation,
        };
    }
}
