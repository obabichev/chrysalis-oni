using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// A particle's hit this tick: the point and the surface normal (facing the particle), the hit material (the wall
/// texture's through the texture → material table, or the hit bone's), the character hit (null for walls) and its bone
/// (−1 for walls), and the switchable piece a wall hit belongs to (a glass pane, a door; null for static geometry).
/// </summary>
public readonly record struct ParticleHit(Vector3 Point, Vector3 Normal, string Material, Fighter? Victim, int Bone,
    PieceKey? Piece = null);

/// <summary>
/// Swept spheres against a segment (R-PartCollide): the first sphere a sphere of <c>radius</c> touches while it moves
/// from <c>from</c> to <c>to</c>, and the fraction of the segment where it first touches (0 when it touches already at
/// the start: a proximity puff that never moves hits by overlap).
/// </summary>
public static class SweptSpheres
{
    public static (float Fraction, int Index)? First(Vector3 from, Vector3 to, float radius, ReadOnlySpan<Sphere> spheres)
    {
        var d = to - from;
        float a = d.LengthSquared();
        (float Fraction, int Index)? best = null;
        for (int i = 0; i < spheres.Length; i++)
        {
            float r = spheres[i].Radius + radius;
            var m = from - spheres[i].Center;
            float c = m.LengthSquared() - r * r;
            float t;
            if (c <= 0) t = 0;   // touching at the start
            else
            {
                float b = Vector3.Dot(m, d);
                if (a < 1e-12f || b >= 0) continue;   // not moving, or moving away
                float disc = b * b - a * c;
                if (disc < 0) continue;
                t = (-b - MathF.Sqrt(disc)) / a;
                if (t > 1) continue;
            }
            if (best is null || t < best.Value.Fraction) best = (t, i);
        }
        return best;
    }
}

/// <summary>
/// Collision of particles with the level and the characters, and the effects of hits (docs/formats/particles.md §4,
/// §7). R-PartCollide: a particle sweeps the segment from where it was (drawn and collided, with its spiral offset) to
/// where it is now, never samples. Walls: every reached wall-colliding class has CollisionRadius 0, so the sweep is a
/// ray (<see cref="ICollisionWorld.Cast"/> against the shot geometry, R-ShotGeometry). Characters: a sphere of
/// CollisionRadius swept against every other living fighter's bone spheres, unless the particle is hidden; its shooter
/// is skipped during its first ticks, and for good when its damage is self-immune (R-OwnerSkip), and a character it hit
/// once is never hit again unless its DamageChar has CanHitMultiple (R-OncePerChar).
/// The earliest hit along the segment wins (a wall on a tie): the particle moves to the hit point (a hair off a wall)
/// and runs HitWall or HitCharacter, or Explode when it is primed (R-Prime).
/// </summary>
public static class ParticleCollision
{
    /// <summary>How far off the surface a hit particle is put, so its next sweep starts in front of the wall.</summary>
    public const float SurfaceGap = 0.05f;

    internal static void Sweep(ParticleWorld w, Particle p, Vector3 from)
    {
        var to = p.Position + p.Offset;
        var wall = p.Class.CollidesWithWalls && Vector3.DistanceSquared(from, to) >= 1e-10f ? w.Level.Cast(from, to) : null;
        var body = p.Class.CollidesWithCharacters && !p.Hidden ? FirstCharacter(w, p, from, to) : null;
        if (body is { } b && (wall is not { } first || b.Fraction < first.Fraction))
        {
            var point = Vector3.Lerp(from, to, b.Fraction);
            var away = point - b.Victim.HitSpheres()[b.Bone].Center;
            var normal = away.LengthSquared() > 1e-10f ? Vector3.Normalize(away)
                : Vector3.DistanceSquared(from, to) > 1e-10f ? Vector3.Normalize(from - to) : Vector3.UnitY;
            var materials = b.Victim.Setup.Shooter.BodyMaterials;
            p.Position = point - p.Offset;
            p.LastHit = new ParticleHit(point, normal, b.Victim.ImpactMaterial(b.Bone < materials.Count ? materials[b.Bone] : ImpactData.DefaultMaterial),
                b.Victim, b.Bone);
            (p.Struck ??= new List<Fighter>()).Add(b.Victim);
            Raise(w, p, ParticleEvent.HitCharacter);
            return;
        }
        if (wall is not { } hit) return;
        p.Position = hit.Point + hit.Normal * SurfaceGap - p.Offset;
        p.LastHit = new ParticleHit(hit.Point, hit.Normal, w.Library.Impacts.MaterialOf(hit.Texture), null, -1, hit.Piece);
        Raise(w, p, ParticleEvent.HitWall);
    }

    /// <summary>The first character the particle's sphere touches along the segment (fighter order breaks ties).</summary>
    private static (float Fraction, Fighter Victim, int Bone)? FirstCharacter(ParticleWorld w, Particle p, Vector3 from, Vector3 to)
    {
        float radius = MathF.Max(0, p.Class.CollisionRadius.Read(p, w.Random));
        (float Fraction, Fighter Victim, int Bone)? best = null;
        foreach (var f in w.Fighters)
        {
            if (!f.Alive || !p.Class.CanHitMultiple && p.Struck is { } struck && struck.Contains(f)) continue;   // the dead; R-OncePerChar
            if (f == p.Shooter && (p.Class.SelfImmune || p.Age <= w.Settings.OwnerSkipTicks)) continue;        // R-OwnerSkip
            if (SweptSpheres.First(from, to, radius, f.HitSpheres()) is { } hit && (best is null || hit.Fraction < best.Value.Fraction))
                best = (hit.Fraction, f, hit.Index);
        }
        return best;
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
    /// Without a hit this tick (a Lifetime explosion) the material is Default and the point is the particle's. The
    /// effect's sounds play at the point (<see cref="ImpactData.Sounds"/>).
    /// </summary>
    internal static void ImpactEffect(ParticleWorld w, Particle p, string impact, ImpactModifier modifier)
    {
        var (point, normal) = Where(p);
        string material = p.LastHit?.Material ?? ImpactData.DefaultMaterial;
        if (w.Sounds is { } sink)
            foreach (var sound in w.Library.Impacts.Sounds(impact, material, modifier)) sink.Cue(SoundCue.Impulse(sound, point));
        // R-Hearing [L]: the entry's AI noise at the impact, the particle's damage owner as its cause.
        if (w.Noise is { } ears)
            foreach (var noise in w.Library.Impacts.AiSounds(impact, material, modifier))
                ears.Noise(new AiNoise(noise.Type, point, noise.Radius, p.Owner, null, 0, AiNoiseSource.Impact));
        foreach (var e in w.Library.ImpactParticles(impact, material, modifier))
        {
            if (w.Library.Find(e.ClassName) is not { } cls) continue;
            if (cls.Display == ParticleDisplayType.Decal)
            {
                // R-ImpactDecal: lies on the surface that was hit whatever the entry's Orientation and Location (all are
                // 0 and 4, but w7_scc's on Unbreak_Glass); nothing to lie on without a wall hit or on a character.
                if (p.LastHit is { Victim: null } wall)
                    w.CreateImpactDecal(cls, point, ParticleMath.Frame(normal, Vector3.UnitY), p, wall.Piece);
                continue;
            }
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
