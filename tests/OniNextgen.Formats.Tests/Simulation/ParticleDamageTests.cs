using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ParticleClasses;
using A = OniNextgen.Formats.Templates.ParticleActionType;
using E = OniNextgen.Formats.Templates.ParticleEvent;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// Being shot (docs/formats/particles.md §6): DamageChar and DamageBlast through <c>Fighter.TakeShot</c>, damage factors,
/// the damage-type reactions (R-Overlay, R-KDSum), R-KBDir, R-BlastDist, R-NoBlock, ownership.
/// </summary>
public class ParticleDamageTests
{
    private const ParticleFlags1 Shots = ParticleFlags1.CollideWithWalls | ParticleFlags1.CollideWithChars | ParticleFlags1.HasDamageOwner;

    /// <summary>A bolt at 900 u/s whose HitCharacter list is one DamageChar, then Chop (w1_tap_p01-like).</summary>
    private static ParticleClassRecord Bolt(string name, ParticleValue damage, float stun, ParticleValue knockback,
        ParticleDamageType type, int selfImmune = 1) => New(name).Life(30).Flags(Shots)
        .On(E.Update, A.MoveLine)
        .On(E.HitWall, A.Chop)
        .On(E.HitCharacter, A.DamageChar, damage, F(stun), knockback, I((int)type), I(selfImmune))
        .On(E.HitCharacter, A.Chop)
        .Build();

    /// <summary>A pin that stays where it is made and damages what it touches; it lives on after a hit.</summary>
    private static ParticleClassRecord Pin(string name, int selfImmune, int canHitMultiple = 0) => New(name).Life(30)
        .Flags(ParticleFlags1.CollideWithChars | ParticleFlags1.HasDamageOwner)
        .On(E.HitCharacter, A.DamageChar, F(1), F(0), F(0), I(0), I(selfImmune), I(canHitMultiple))
        .Build();

    /// <summary>A bomb: on its first Update one DamageBlast (Damage 40, KnockBack 10, Radius 20, FallOff 1), then Die.</summary>
    private static ParticleClassRecord Bomb(string name, int selfImmune) => New(name).Life(30).Flags(ParticleFlags1.HasDamageOwner)
        .On(E.Update, A.DamageBlast, F(40), F(0), F(10), F(20), F(1), I((int)ParticleDamageType.Normal), I(selfImmune), I(0))
        .On(E.Update, A.Die)
        .Build();

    private static CombatDriver Range(params ParticleClassRecord[] classes) => new(null, null, Library(classes));

    /// <summary>Fires a particle at 15 units per tick from (x, 10, z) along +Z (or −Z).</summary>
    private static Particle Fire(CombatDriver d, string name, float x, float z = 0, Fighter? owner = null, bool backwards = false) =>
        d.World.Spawn(name, new Vector3(x, 10, z), velocity: new Vector3(0, 0, backwards ? -15 : 15), owner: owner);

    private static FighterSetup Setup(string name, MovementSet? moves = null, IReadOnlyList<float>? factors = null) => new()
    {
        Name = name, Moves = moves ?? CombatDriver.Konoko.Moves, Shape = StickHitShape.Instance,
        Shooter = factors is null ? ShooterStats.Default : ShooterStats.Default with { DamageFactors = factors },
    };

    /// <summary>Konoko's damage factors (MajorStun 0.5, MinorKnockdown 0.25; particles.md §6.1).</summary>
    private static readonly float[] KonokoFactors = { 0, 0, 0.5f, 0.25f, 0, 0, 0 };

    [Fact]
    public void Normal_hit_damages_knocks_back_and_plays_the_hit_overlay_only()
    {
        var d = Range(Bolt("tap", F(9), 0, F(1.2f), ParticleDamageType.Normal));
        var shooter = d.Add(Vector3.Zero, 0);
        var victim = d.Add(new Vector3(0, 0, 40), MathF.PI, team: Teams.Syndicate, health: 100);
        Fire(d, "tap", 0, owner: shooter);

        d.RunUntil(() => victim.LastShot is not null);
        var shot = victim.LastShot!;
        Assert.Equal((100 - 9, 9, ParticleDamageType.Normal, (T?)null, true), (victim.Health, shot.Damage, shot.Type, shot.Reaction, shot.Overlay));
        Assert.Equal((shooter, victim, "tap", d.World.Tick), (shot.Owner, shot.Victim, shot.ParticleClass, shot.Tick));
        Assert.Same(shot, Assert.Single(d.World.Shots));
        Assert.Same(shot, shooter.LastShot);
        Assert.Empty(d.World.Hits);
        Assert.Equal(T.HitOverlay, victim.Controller.Overlay(OverlaySlot.Hit).Animation!.Type);
        Assert.Equal(T.Stand, victim.Controller.Animation.Type);

        float z = victim.Position.Z;
        d.Run(8);   // R-KnockbackShared: 1.2 units along the shot over the next 8 ticks
        Assert.Equal(z + 1.2f, victim.Position.Z, 3);
        Assert.Empty(d.World.Shots);
        Assert.Equal(T.Stand, victim.Controller.Animation.Type);
    }

    [Fact]
    public void Fallen_victim_takes_a_normal_shot_as_damage_and_knockback_only()
    {
        var d = Range(Bolt("ko", F(1), 0, F(0), ParticleDamageType.MajorKnockdown), Bolt("tap", F(9), 0, F(1.2f), ParticleDamageType.Normal));
        var victim = d.Add(new Vector3(0, 0, 40), MathF.PI, team: Teams.Syndicate, health: 100);
        Fire(d, "ko", 0);
        d.RunUntil(() => victim.LastShot is not null).Run(30);
        Assert.Equal(Stance.Fallen, Reactions.StanceOf(victim.Controller));
        int health = victim.Health;
        float z = victim.Position.Z;

        Fire(d, "tap", 0);
        d.RunUntil(() => victim.LastShot!.ParticleClass == "tap");
        Assert.Equal((health - 9, false, (T?)null), (victim.Health, victim.LastShot!.Overlay, victim.LastShot.Reaction));
        Assert.False(victim.Controller.Overlay(OverlaySlot.Hit).Active);
        d.Run(8);
        Assert.True(victim.Position.Z > z + 0.5f);
    }

    [Fact]
    public void Airborne_victim_takes_a_normal_shot_as_damage_and_knockback_only()
    {
        var d = Range(Bolt("tap", F(9), 0, F(1.2f), ParticleDamageType.Normal));
        var victim = d.Add(new Vector3(0, 0, 40), MathF.PI, team: Teams.Syndicate, health: 100);
        d.Hold(victim, new CombatIntent(new MovementIntent(Vector2.Zero, Jump: true)));
        d.Run(10);
        d.Hold(victim, CombatIntent.None);
        Assert.False(victim.Controller.OnFloor);
        Fire(d, "tap", 0, victim.Position.Z - 40);

        d.RunUntil(() => victim.LastShot is not null);
        Assert.Equal((91, false, (T?)null), (victim.Health, victim.LastShot!.Overlay, victim.LastShot.Reaction));
        Assert.False(victim.Controller.Overlay(OverlaySlot.Hit).Active);
    }

    [Fact]
    public void Class_without_HitOverlay_takes_damage_and_knockback_only()
    {
        var plain = new MovementSet(MoveAnimations.KonokoAnimations().Concat(CombatAnimations.KonokoCombat().Where(a => a.Type != T.HitOverlay)));
        var d = Range(Bolt("tap", F(9), 0, F(1.2f), ParticleDamageType.Normal));
        var victim = d.Add(new Vector3(0, 0, 40), MathF.PI, team: Teams.Syndicate, health: 100, setup: Setup("plain", plain));
        Fire(d, "tap", 0);

        d.RunUntil(() => victim.LastShot is not null);
        Assert.Equal((91, false, (T?)null), (victim.Health, victim.LastShot!.Overlay, victim.LastShot.Reaction));
        Assert.False(victim.Controller.Overlay(OverlaySlot.Hit).Active);
        float z = victim.Position.Z;
        d.Run(8);
        Assert.Equal(z + 1.2f, victim.Position.Z, 3);
    }

    [Fact]
    public void MinorStun_stuns_for_StunDamage_ticks()
    {
        var d = Range(Bolt("stunner", F(1), 60, F(0), ParticleDamageType.MinorStun));
        var victim = d.Add(new Vector3(0, 0, 40), MathF.PI, team: Teams.Syndicate);
        Fire(d, "stunner", 0);

        d.RunUntil(() => victim.LastShot is not null);
        Assert.Equal(T.Stun, victim.LastShot!.Reaction);
        d.Run(59);
        Assert.Equal(T.Stun, victim.Controller.Animation.Type);
        d.Run(1);
        Assert.Equal(T.Stand, victim.Controller.Animation.Type);
    }

    [Fact]
    public void MajorStun_staggers_30_then_stuns()
    {
        // w6_vdg_p01 on Konoko: StunDamage 200 × (1 − 0.5) = 100 ticks, the first 30 of them staggering.
        var d = Range(Bolt("vdg", F(1), 200, F(0), ParticleDamageType.MajorStun));
        var victim = d.Add(new Vector3(0, 0, 40), MathF.PI, team: Teams.Syndicate, setup: Setup("konoko", factors: KonokoFactors));
        Fire(d, "vdg", 0);

        d.RunUntil(() => victim.LastShot is not null);
        Assert.Equal(T.Stagger, victim.LastShot!.Reaction);
        d.Run(29);
        Assert.Equal(T.Stagger, victim.Controller.Animation.Type);
        d.Run(1);
        Assert.Equal(T.Stun, victim.Controller.Animation.Type);
        d.Run(69);
        Assert.Equal(T.Stun, victim.Controller.Animation.Type);
        d.Run(1);
        Assert.Equal(T.Stand, victim.Controller.Animation.Type);
    }

    [Fact]
    public void MinorKnockdown_sums_and_decays()
    {
        // Three hits of knockback 1.5 on consecutive ticks: 1.5 (nothing), 1.5 × 0.95 + 1.5 = 2.925 (stagger), then ≥ 4.1 (knockdown).
        var d = Range(Bolt("psm", F(1), 0, F(1.5f), ParticleDamageType.MinorKnockdown));
        var victim = d.Add(new Vector3(0, 0, 40), MathF.PI, team: Teams.Syndicate);
        foreach (float z in new[] { 0f, -15f, -30f }) Fire(d, "psm", 0, z);
        var reactions = new List<T?>();
        var sums = new List<float>();
        d.Run(6, w =>
        {
            if (w.Shots.Count == 0) return;
            reactions.Add(w.Shots[0].Reaction);
            sums.Add(victim.KnockdownSum);
        });

        Assert.Equal(new T?[] { null, T.Stagger, T.KnockdownHead }, reactions);
        Assert.Equal(1.5f, sums[0], 4);
        Assert.Equal(2.925f, sums[1], 4);
        Assert.Equal(0f, sums[2]);   // the knockdown spends the sum

        var lone = Range(Bolt("psm", F(1), 0, F(2), ParticleDamageType.MinorKnockdown));
        var other = lone.Add(new Vector3(0, 0, 40), MathF.PI, team: Teams.Syndicate);
        Fire(lone, "psm", 0);
        lone.RunUntil(() => other.LastShot is not null).Run(10);
        Assert.Equal(2 * MathF.Pow(0.95f, 10), other.KnockdownSum, 4);
        Assert.Equal(T.Stand, other.Controller.Animation.Type);
    }

    [Fact]
    public void MajorKnockdown_and_Blownup_from_behind_by_shot_direction()
    {
        // The owner stands beyond the victims; the shots come from the other side. Victims facing +Z are hit in the back.
        var d = Range(Bolt("mbo", F(1), 0, F(0), ParticleDamageType.MajorKnockdown), Bolt("blast", F(1), 0, F(0), ParticleDamageType.Blownup));
        var owner = d.Add(new Vector3(0, 0, 80), MathF.PI, health: 100);
        var victims = new[] { (-30f, 0f, "mbo"), (-10f, MathF.PI, "mbo"), (10f, 0f, "blast"), (30f, MathF.PI, "blast") }
            .Select(v => (Fighter: d.Add(new Vector3(v.Item1, 0, 40), v.Item2, team: Teams.Syndicate), v.Item1, v.Item3)).ToList();
        foreach (var (_, x, name) in victims) Fire(d, name, x, owner: owner);

        d.Run(4);
        Assert.Equal(new T?[] { T.KnockdownHeadBehind, T.KnockdownHead, T.BlownupBehind, T.Blownup },
            victims.Select(v => v.Fighter.LastShot?.Reaction));
        Assert.Equal(100, owner.Health);
    }

    [Fact]
    public void Blast_falloff_scales_by_distance_to_the_nearest_sphere()
    {
        var d = Range(Bomb("bomb", selfImmune: 1));
        var near = d.Add(new Vector3(0, 0, 6.5f), MathF.PI, team: Teams.Syndicate, health: 100);
        var side = d.Add(new Vector3(12, 0, 0), -MathF.PI / 2, team: Teams.Syndicate, health: 100);
        var far = d.Add(new Vector3(0, 0, -25), 0, team: Teams.Syndicate, health: 100);
        d.Run(1);
        var centre = new Vector3(0, 10, 0);
        float Expected(Fighter f)
        {
            var spheres = new Sphere[Bones.Count];
            StickHitShape.Instance.Spheres(f.Controller, spheres);
            float distance = spheres.Min(s => Vector3.Distance(centre, s.Center) - s.Radius);
            return 40 * (20 - distance) / 20;
        }
        float nearZ = near.Position.Z;
        d.World.Spawn("bomb", centre);

        d.Run(1);
        Assert.Equal((int)MathF.Round(Expected(near)), 100 - near.Health);
        Assert.Equal((int)MathF.Round(Expected(side)), 100 - side.Health);
        Assert.InRange(100 - near.Health, 29, 31);   // about 5 units from the blast: 3/4 of the damage
        Assert.InRange(100 - side.Health, 18, 20);   // about 10.5 units: under half
        Assert.Equal(100, far.Health);               // 23.5 units: outside the radius
        Assert.Null(far.LastShot);
        d.Run(8);
        Assert.True(near.Position.Z > nearZ + 6, "pushed away from the blast centre");
    }

    [Fact]
    public void Not_self_immune_blasts_hurt_the_shooter()
    {
        var d = Range(Bomb("sbg", selfImmune: 0), Bomb("safe", selfImmune: 1));
        var reckless = d.Add(new Vector3(-100, 0, 0), 0, health: 100);
        var careful = d.Add(new Vector3(100, 0, 0), 0, health: 100);
        d.World.Spawn("sbg", new Vector3(-100, 10, 0), owner: reckless);
        d.World.Spawn("safe", new Vector3(100, 10, 0), owner: careful);

        d.Run(1);
        Assert.True(reckless.Health < 100);
        Assert.Same(reckless, reckless.LastShot!.Owner);
        Assert.Equal(100, careful.Health);
    }

    [Fact]
    public void Self_immune_shots_never_hit_their_owner_and_CanHitMultiple_hits_again()
    {
        var d = Range(Pin("immune", selfImmune: 1), Pin("open", selfImmune: 0), Pin("multi", selfImmune: 1, canHitMultiple: 1));
        var a = d.Add(new Vector3(-50, 0, 0), 0, health: 100);
        var b = d.Add(new Vector3(50, 0, 0), 0, health: 100);
        var c = d.Add(new Vector3(0, 0, 50), 0, team: Teams.Syndicate, health: 100);
        var immune = d.World.Spawn("immune", new Vector3(-50, 10, 0), owner: a);
        d.World.Spawn("open", new Vector3(50, 10, 0), owner: b);
        d.World.Spawn("multi", new Vector3(0, 10, 50));

        d.Run(10);
        Assert.Equal(100, a.Health);
        Assert.Null(immune.LastHit);
        Assert.Equal(99, b.Health);   // after R-OwnerSkip's 3 ticks, once (R-OncePerChar)
        Assert.Equal(90, c.Health);   // CanHitMultiple: every tick it is inside her
    }

    [Fact]
    public void Shots_cannot_be_blocked()
    {
        var d = Range(Bolt("tap", F(9), 0, F(0), ParticleDamageType.Normal));
        var victim = d.Add(new Vector3(0, 0, 40), MathF.PI, team: Teams.Syndicate, health: 100);
        d.Hold(victim, new CombatIntent(MovementIntent.None, Guard: true));
        d.Run(10);
        Assert.Equal(T.Block, victim.Controller.Animation.Type);
        Fire(d, "tap", 0);

        d.RunUntil(() => victim.LastShot is not null);
        Assert.Equal(91, victim.Health);
    }

    [Fact]
    public void Lethal_shot_kills_once()
    {
        var d = Range(Bolt("tap", F(9), 0, F(0), ParticleDamageType.Normal));
        var victim = d.Add(new Vector3(0, 0, 40), MathF.PI, team: Teams.Syndicate, health: 5);
        var first = Fire(d, "tap", 0);
        var second = Fire(d, "tap", 0, -15);
        var events = new List<ShotEvent>();

        d.Run(10, w => events.AddRange(w.Shots));
        var death = Assert.Single(events);
        Assert.Equal((0, 5, T.KnockdownHead), (victim.Health, death.Damage, death.Reaction));
        Assert.False(victim.Alive);
        Assert.False(first.Alive);
        Assert.True(second.Alive);   // the dead are not hit: it flies on
    }

    [Fact]
    public void Shots_of_a_removed_shooter_keep_flying_and_still_hit()
    {
        var d = Range(Bolt("tap", F(9), 0, F(0), ParticleDamageType.Normal));
        var shooter = d.Add(Vector3.Zero, 0);
        var victim = d.Add(new Vector3(0, 0, 40), MathF.PI, team: Teams.Syndicate, health: 100);
        var shot = Fire(d, "tap", 0, owner: shooter);
        d.Run(1);
        d.World.Remove(shooter);
        Assert.Null(shot.Owner);

        d.RunUntil(() => victim.LastShot is not null);
        Assert.Equal((91, (Fighter?)null), (victim.Health, victim.LastShot!.Owner));
        Assert.Null(shooter.LastShot);
    }
}
