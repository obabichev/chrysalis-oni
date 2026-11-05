using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// A class's melee effect tables (characters.md "Melee effects"): its body-part impacts (CBPI: per attacking bone the
/// impact type of a hit, a blocked hit and a killing hit), its named impacts (ONIA: an attack's impact name → impact
/// type and modifier) and its particles (ONCP: the names animations attach to bones → particle classes). Names are
/// looked up ignoring case (the TRAMs write <c>Eliflash1</c> for ONIA's <c>eliflash1</c>).
/// </summary>
public sealed record CharacterEffects(BodyImpacts Body, IReadOnlyDictionary<string, NamedImpact> Named,
    IReadOnlyDictionary<string, CharacterParticle> Particles)
{
    public static readonly CharacterEffects None = new(BodyImpacts.None,
        new Dictionary<string, NamedImpact>(StringComparer.OrdinalIgnoreCase),
        new Dictionary<string, CharacterParticle>(StringComparer.OrdinalIgnoreCase));

    /// <summary>The class's tables; a missing link gives an empty table.</summary>
    public static CharacterEffects Load(LevelFiles files, InstanceRef oncc)
    {
        var (particles, named, body) = Oncc.ReadEffectLinks(oncc);
        var namedTable = new Dictionary<string, NamedImpact>(StringComparer.OrdinalIgnoreCase);
        if (files.Resolve(oncc, named) is { } onia)
            foreach (var n in Onia.Read(onia)) namedTable.TryAdd(n.Name, n);
        var particleTable = new Dictionary<string, CharacterParticle>(StringComparer.OrdinalIgnoreCase);
        if (files.Resolve(oncc, particles) is { } oncp)
            foreach (var p in Oncp.Read(oncp)) particleTable.TryAdd(p.Name, p);
        var bodyImpacts = files.Resolve(oncc, body) is { } cbpi ? Cbpi.Read(files, cbpi) : BodyImpacts.None;
        return new CharacterEffects(bodyImpacts, namedTable, particleTable);
    }

    /// <summary>
    /// Every particle class these tables can spawn: the ONCP classes and, for each impact type the CBPI and ONIA name,
    /// the impact table's particles of that type and its parents (any material, any modifier).
    /// </summary>
    public IEnumerable<string> ClassNames(ImpactData impacts)
    {
        foreach (var p in Particles.Values) yield return p.ClassName;
        var types = Body.Hit.Concat(Body.Blocked).Concat(Body.Killed).Concat(Named.Values.Select(n => n.Impact))
            .Append(MeleeImpacts.ThrowKilledImpact).Append(MeleeImpacts.ThrowImpact).Append(HealthFlash.Impact).Where(t => t.Length > 0).Distinct(StringComparer.Ordinal);
        foreach (var type in types)
        {
            var chain = new HashSet<string>(StringComparer.Ordinal);
            for (string? n = type; n is not null && chain.Add(n); n = impacts.ImpactParents.GetValueOrDefault(n)) { }
            foreach (var e in impacts.Table.Effects)
                if (chain.Contains(impacts.Table.Impacts[e.Impact]))
                    foreach (var p in e.Particles) yield return p.ClassName;
        }
    }
}

/// <summary>
/// The look and sound of a landed melee hit (R-MeleeImpact, characters.md "Melee effects", combat.md §5.4): the impact
/// type comes from the attacker's tables — a blocked hit its CBPI blocked impact of the touching bone (an attack with a
/// named impact and HalfDamage its named impact instead, combat.md §1), a killing hit its killed impact, any other hit
/// the attack's named impact (ONIA) when it has one, else its CBPI hit impact; the modifier is the named impact's, else
/// the part's damage (&lt; 10 light, ≥ 10 medium, ≥ 15 heavy, as the AI noise). The impact table (ImpactData, R-Impact
/// per component) with the victim's material at the touched bone (CBPM) gives the particles, created at the contact
/// point facing back toward the attacking bone, and the sounds, cued there. A throw that kills plays
/// <see cref="ThrowKilledImpact"/> at the victim's pelvis, any other throw damage <see cref="ThrowImpact"/>. The flash
/// shows the victim's health by colour (<see cref="HealthFlash"/>). AI noises of melee hits stay the noise channel's (ai.md §2.2).
/// </summary>
public static class MeleeImpacts
{
    /// <summary>The impact of a throw's killing damage (its table entry: the KO flash).</summary>
    public const string ThrowKilledImpact = "Self_Damage_Killed";

    /// <summary>The impact of a throw's damage that does not kill (its table entry: the health flash, no sound).</summary>
    public const string ThrowImpact = "Self_Damage";

    /// <summary>The impact type and modifier of a hit (R-MeleeImpact); null when the tables name none.</summary>
    public static (string Impact, ImpactModifier Modifier)? Choose(HitEvent hit)
    {
        var fx = hit.Attacker.Setup.Effects;
        var modifier = hit.Part.Damage >= AiNoiseChannel.HeavyHitDamage ? ImpactModifier.Heavy
            : hit.Part.Damage >= AiNoiseChannel.MediumHitDamage ? ImpactModifier.Medium : ImpactModifier.Light;
        if (hit.Outcome == HitOutcome.Thrown)
            return (hit.Victim.Alive ? ThrowImpact : ThrowKilledImpact, modifier);
        if (hit.Contact is not { } contact) return null;
        int bone = contact.AttackerBone;
        NamedImpact? named = hit.Attack.ImpactName.Length > 0 && fx.Named.TryGetValue(hit.Attack.ImpactName, out var n) ? n : null;
        string impact;
        if (hit.Outcome == HitOutcome.Blocked)
        {
            if (named is not null && (hit.Part.Flags & AttackFlags.HalfDamage) != 0) return (named.Impact, named.Modifier);
            impact = fx.Body.Blocked[bone];
        }
        else if (!hit.Victim.Alive) impact = fx.Body.Killed[bone];
        else if (named is not null) return (named.Impact, named.Modifier);
        else impact = fx.Body.Hit[bone];
        return impact.Length > 0 ? (impact, modifier) : null;
    }

    /// <summary>Spawns the hit's particles and cues its sounds (R-MeleeImpact).</summary>
    public static void Apply(ParticleWorld world, HitEvent hit)
    {
        if (Choose(hit) is not var (impact, modifier)) return;
        var materials = hit.Victim.Setup.Shooter.BodyMaterials;
        Vector3 point, facing;
        string material;
        if (hit.Contact is { } c)
        {
            point = c.Point;
            material = c.VictimBone < materials.Count ? materials[c.VictimBone] : ImpactData.DefaultMaterial;
            var spheres = hit.Victim.HitSpheres();
            facing = c.VictimBone < spheres.Length ? point - spheres[c.VictimBone].Center : Vector3.Zero;
        }
        else
        {
            var spheres = hit.Victim.HitSpheres();
            point = spheres.Length > 0 ? spheres[(int)Bone.Pelvis].Center : hit.Victim.Position;
            material = materials.Count > 0 ? materials[(int)Bone.Pelvis] : ImpactData.DefaultMaterial;
            facing = Vector3.UnitY;
        }
        material = hit.Victim.ImpactMaterial(material, weapon: false);   // R-Shield, R-BossShield
        if (facing.LengthSquared() < 1e-8f) facing = new Vector3(hit.Attacker.Position.X - hit.Victim.Position.X, 0,
            hit.Attacker.Position.Z - hit.Victim.Position.Z);
        var normal = facing.LengthSquared() > 1e-8f ? Vector3.Normalize(facing) : Vector3.UnitY;
        var impacts = world.Library.Impacts;
        if (world.Sounds is { } sink)
            foreach (var sound in impacts.Sounds(impact, material, modifier)) sink.Cue(SoundCue.Impulse(sound, point));
        var frame = ParticleMath.Frame(normal, Vector3.UnitY);
        uint health = HealthFlash.Colour(world, hit.Victim);
        bool shown = false;
        foreach (var e in world.Library.ImpactParticles(impact, material, modifier))
        {
            if (world.Library.Find(e.ClassName) is not { } cls) continue;
            var position = e.Location == 1 ? point + normal * e.Offset : point;
            bool tinted = HealthFlash.Tinted(cls);
            shown |= tinted;
            world.Create(cls, position, frame, Vector3.Zero, cls.HasDamageOwner ? hit.Attacker : null, null, slot: false, parent: null,
                tint: tinted ? health : null);
        }
        // The attacker's ONCP entry for a killing impact (`snap`, characters.md): at the contact, its Start event emits it (inferred).
        if (!hit.Victim.Alive && hit.Outcome != HitOutcome.Blocked)
            foreach (var entry in hit.Attacker.Setup.Effects.Particles.Values)
                if (entry.BodyPart == Oncp.KillImpact && world.Library.Find(entry.ClassName) is { } snap
                    && world.Create(snap, point, frame, Vector3.Zero, null) is { } created)
                    world.Send(created, ParticleEvent.Start);
        // A named impact's own flash has fixed colours (h2h_konflash_e01): the health flash joins it (inferred).
        if (!shown && hit.Outcome != HitOutcome.Blocked && hit.Victim.Alive) HealthFlash.Spawn(world, hit.Victim, point, frame);
    }
}

/// <summary>
/// R-HealthFlash (combat.md §11): a hit's flash shows the victim's health after the hit by the game settings' colour ramp
/// (hud.md §1.1). From the data: <c>h2h_flash_e01</c>, the melee hit flash, is a UseSpecialTint class and passes its tint on
/// over an InheritTint emitter to its burst of 20 <c>h2h_flash_p03</c> shards; a blocked hit (<c>h2h_block_e01</c>) and a kill
/// (<c>h2h_ko_e01</c>) have their own fixed colours. Inferred from the training's lesson, the data being silent: gunshots
/// and named impacts (<c>h2h_konflash_e01</c>) have fixed flashes too, so they get this flash on top at the hit point, and
/// a gunshot that kills the kill flash.
/// </summary>
public static class HealthFlash
{
    /// <summary>The impact table's health flash (any entry: Punch_Hit on Character).</summary>
    public const string Impact = "Punch_Hit";

    public const string FlashClass = "h2h_flash_e01", KillClass = "h2h_ko_e01";

    /// <summary>Shots show at most one health flash per victim in this many ticks (a stream of small hits would drown it).</summary>
    public const int ShotInterval = 12;

    /// <summary>The ramp's colour (ARGB) for the fighter's health now; the ramp's end colours beyond it (over-health is green).</summary>
    public static uint Colour(ParticleWorld world, Fighter victim) =>
        world.Library.Impacts.Health.ColourAt(victim.MaxHealth > 0 ? victim.Health / (float)victim.MaxHealth : 0);

    /// <summary>A class that takes the engine's tint and shows it: UseSpecialTint, and an emitter that passes it on.</summary>
    internal static bool Tinted(ParticleClass cls) => (cls.Data.Flags2 & ParticleFlags2.UseSpecialTint) != 0
        && cls.Data.Emitters.Any(e => (e.Flags & EmitterFlags.InheritTint) != 0);

    /// <summary>The health flash at <paramref name="point"/>, in the victim's colour.</summary>
    internal static void Spawn(ParticleWorld world, Fighter victim, Vector3 point, Quaternion frame)
    {
        if (world.Library.Find(FlashClass) is { } cls)
            world.Create(cls, point, frame, Vector3.Zero, null, null, slot: false, parent: null, tint: Colour(world, victim));
    }

    /// <summary>
    /// After a shot of a particle (inferred, see above): nothing unless it took health (<paramref name="healthBefore"/>); a
    /// killing shot plays the kill flash, any other the health flash, at most once in <see cref="ShotInterval"/> ticks.
    /// </summary>
    internal static void AfterShot(ParticleWorld world, Fighter victim, int healthBefore, Vector3 point, Vector3 normal)
    {
        if (victim.Health >= healthBefore) return;
        var frame = ParticleMath.Frame(normal.LengthSquared() > 1e-8f ? Vector3.Normalize(normal) : Vector3.UnitY, Vector3.UnitY);
        if (!victim.Alive)
        {
            if (world.Library.Find(KillClass) is { } kill) world.Create(kill, point, frame, Vector3.Zero, null);
            return;
        }
        int tick = victim.World.Tick;
        if (victim.LastShotFlashTick is { } last && tick - last < ShotInterval) return;
        victim.LastShotFlashTick = tick;
        Spawn(world, victim, point, frame);
    }
}

/// <summary>
/// R-AnimParticles (animations.md particle list, characters.md "Melee effects"): while a fighter's main animation is
/// inside a TRAM particle's frame range, the class particle of that name (ONCP) is attached to the named bone: created
/// at the bone when the range starts (its Start event runs: trail and glow emitters switch on), placed at the bone
/// every tick, and on leaving the range (or the animation, or dying) sent Stop and removed; what it emitted lives on.
/// Overlays attach nothing. A name the class does not have, or a class the library lacks, attaches nothing.
/// </summary>
public sealed partial class AnimationParticles
{
    private readonly SortedDictionary<Fighter, Track> _tracks = new(StateOrder.Fighters);

    /// <summary>Particles attached now (for tests and the debug overlay).</summary>
    public int Attached => _tracks.Values.Sum(t => t.Live.Count);

    internal void Step(ParticleWorld world, IReadOnlyList<Fighter> fighters)
    {
        foreach (var gone in _tracks.Keys.Where(f => !fighters.Contains(f)).ToList())
        {
            Release(world, _tracks[gone], keep: null);
            _tracks.Remove(gone);
        }
        foreach (var f in fighters)
        {
            var c = f.Controller;
            var animation = c.Animation;
            bool any = f.Alive && animation.Particles.Count > 0;
            if (!_tracks.TryGetValue(f, out var t))
            {
                if (!any) continue;
                _tracks[f] = t = new Track();
            }
            if (t.Transitions != c.Transitions)
            {
                Release(world, t, keep: null);
                t.Transitions = c.Transitions;
            }
            if (!any)
            {
                Release(world, t, keep: null);
                continue;
            }
            int frame = c.PoseFrame;
            var active = new HashSet<int>();
            for (int i = 0; i < animation.Particles.Count; i++)
            {
                var tp = animation.Particles[i];
                if (frame >= tp.Start && frame <= tp.End) active.Add(i);
            }
            Release(world, t, active);
            if (active.Count == 0) continue;
            var pose = CharacterPoser.Frame(c);
            foreach (int i in active)
            {
                var tp = animation.Particles[i];
                int bone = (int)tp.Bone;
                if (bone < 0 || bone >= Bones.Count) continue;
                var m = f.Shape.BoneTransform(c, pose, bone);
                var (position, orientation) = (m.Translation, Rotation(m));
                if (t.Live.TryGetValue(i, out var p))
                {
                    if (p.Alive) world.Place(p, position, orientation);
                    continue;
                }
                if (t.Tried.Contains(i)) continue;
                t.Tried.Add(i);
                if (!f.Setup.Effects.Particles.TryGetValue(tp.Name, out var entry) || world.Library.Find(entry.ClassName) is not { } cls)
                    continue;
                if (world.Create(cls, position, orientation, Vector3.Zero, f) is not { } created) continue;
                world.Send(created, ParticleEvent.Start);
                if (created.Alive && (cls.Data.Flags1 & ParticleFlags1.Decorative) == 0) ParticleEmitters.PrimeContinuous(world, created);
                if (created.Alive) t.Live[i] = created;
            }
        }
    }

    /// <summary>Stops and removes the attached particles not in <paramref name="keep"/> (all when null).</summary>
    private static void Release(ParticleWorld world, Track t, HashSet<int>? keep)
    {
        foreach (var i in t.Live.Keys.Where(i => keep is null || !keep.Contains(i)).ToList())
        {
            var p = t.Live[i];
            t.Live.Remove(i);
            if (!p.Alive) continue;
            world.Send(p, ParticleEvent.Stop);
            world.Kill(p, raiseDie: false);
        }
        if (keep is null) t.Tried.Clear();
        else t.Tried.RemoveWhere(i => !keep.Contains(i));
    }

    /// <summary>The bone's rotation without its scale (body scale).</summary>
    internal static Quaternion Rotation(Matrix4x4 m)
    {
        var x = Vector3.Normalize(new Vector3(m.M11, m.M12, m.M13));
        var y = Vector3.Normalize(new Vector3(m.M21, m.M22, m.M23));
        var z = Vector3.Normalize(new Vector3(m.M31, m.M32, m.M33));
        var r = new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1);
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(r));
    }

    private sealed partial class Track
    {
        public int Transitions = -1;
        public readonly SortedDictionary<int, Particle> Live = new();
        public readonly HashSet<int> Tried = new();
    }
}

/// <summary>
/// R-Daodan (characters.md "Melee effects"): while a fighter's <see cref="Fighter.SuperAmount"/> is above 0 (or a super
/// shield class has its boss shield on: Mutant Muro's <c>super_glow</c>, <c>super_attractor</c>, assumed), the ONCP particles that name a bone (Konoko's <c>super_glow</c> on the pelvis, <c>super_l_hand</c> and <c>super_r_hand</c> on the
/// fists; Muro's own) are attached to their bones: created with Start, placed every tick, sent Stop and removed when the
/// amount reaches 0 or she dies. What they emit lives on, and how much they emit follows the amount (R-SuperParticle).
/// </summary>
public sealed partial class DaodanParticles
{
    private readonly SortedDictionary<Fighter, List<(int Bone, Particle Particle)>> _live = new(StateOrder.Fighters);

    /// <summary>Particles attached now (for tests).</summary>
    public int Attached => _live.Values.Sum(l => l.Count);

    internal void Step(ParticleWorld world, IReadOnlyList<Fighter> fighters)
    {
        foreach (var gone in _live.Keys.Where(f => !fighters.Contains(f)).ToList()) Release(world, gone);
        foreach (var f in fighters)
        {
            if (f.SuperAmount <= 0 && !(f.Alive && f.BossShield && f.Stats.SuperShield))
            {
                if (_live.ContainsKey(f)) Release(world, f);
                continue;
            }
            var pose = CharacterPoser.Frame(f.Controller);
            if (!_live.TryGetValue(f, out var live))
            {
                _live[f] = live = new List<(int, Particle)>();
                foreach (var entry in f.Setup.Effects.Particles.Values)
                {
                    if (entry.BodyPart < 0 || entry.BodyPart >= Bones.Count || world.Library.Find(entry.ClassName) is not { } cls) continue;
                    var at = f.Shape.BoneTransform(f.Controller, pose, entry.BodyPart);
                    if (world.Create(cls, at.Translation, AnimationParticles.Rotation(at), Vector3.Zero, f) is not { } created) continue;
                    world.Send(created, ParticleEvent.Start);
                    if (created.Alive) live.Add((entry.BodyPart, created));
                }
                continue;
            }
            foreach (var (bone, p) in live)
            {
                if (!p.Alive) continue;
                var m = f.Shape.BoneTransform(f.Controller, pose, bone);
                world.Place(p, m.Translation, AnimationParticles.Rotation(m));
            }
        }
    }

    private void Release(ParticleWorld world, Fighter f)
    {
        foreach (var (_, p) in _live[f])
        {
            if (!p.Alive) continue;
            world.Send(p, ParticleEvent.Stop);
            world.Kill(p, raiseDie: false);
        }
        _live.Remove(f);
    }
}
