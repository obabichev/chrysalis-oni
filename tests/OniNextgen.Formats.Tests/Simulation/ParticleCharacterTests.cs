using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ParticleClasses;
using A = OniNextgen.Formats.Templates.ParticleActionType;
using E = OniNextgen.Formats.Templates.ParticleEvent;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Particles against the characters' bone spheres (docs/formats/particles.md §4: R-PartCollide, R-OwnerSkip, R-OncePerChar).</summary>
public class ParticleCharacterTests
{
    private const ParticleFlags1 Walls = ParticleFlags1.CollideWithWalls;
    private const ParticleFlags1 Chars = ParticleFlags1.CollideWithChars;

    /// <summary>A dart: MoveLine; counts its wall and character hits (+1 each) and is chopped by either.</summary>
    private static ParticleClassRecord Dart(string name = "dart") => New(name).Life(30).Flags(Walls | Chars)
        .Var("walls", F(0)).Var("bodies", F(0))
        .On(E.Update, A.MoveLine)
        .On(E.HitWall, A.AnimateLinear, new[] { "walls" }, F(60))
        .On(E.HitWall, A.Chop)
        .On(E.HitCharacter, A.AnimateLinear, new[] { "bodies" }, F(60))
        .On(E.HitCharacter, A.Chop)
        .Build();

    /// <summary>A pin: counts its character hits and lives on; it moves only when <paramref name="moves"/>.</summary>
    private static ParticleClassRecord Pin(string name = "pin", float radius = 0, float life = 30, bool moves = false,
        ParticleFlags2 flags2 = ParticleFlags2.None)
    {
        var pin = New(name).Life(life).Radius(radius).Flags(Chars).Flags2(flags2).Var("bodies", F(0));
        if (moves) pin.On(E.Update, A.MoveLine);
        return pin.On(E.HitCharacter, A.AnimateLinear, new[] { "bodies" }, F(60)).Build();
    }

    /// <summary>Synthetic Konoko fighters (a column of 19 spheres of radius 1.5 from the feet up) running these classes.</summary>
    private static CombatDriver Range(ICollisionWorld? level, params ParticleClassRecord[] classes) =>
        new(level, null, Library(classes));

    [Fact]
    public void A_bolt_at_15_units_per_tick_hits_a_fighter_it_would_skip_by_sampling()
    {
        var d = Range(null, Dart());
        var victim = d.Add(new Vector3(0, 0, 40), MathF.PI, team: Teams.Syndicate);
        var dart = d.World.Spawn("dart", new Vector3(0, 10, 0), velocity: new Vector3(0, 0, 15));

        d.Run(2);
        Assert.True(dart.Alive);
        Assert.Equal(30f, dart.Position.Z, 3);
        d.Run(1);   // 30 → 45: both ends are more than 1.5 units from the column at z 40
        Assert.False(dart.Alive);
        Assert.Equal(1f, dart.Float("bodies"));
        var hit = dart.LastHit!.Value;
        Assert.Same(victim, hit.Victim);
        Assert.InRange(hit.Point.Z, 38.5f, 40f);
        Assert.Equal(hit.Point, dart.Position);
        Assert.True(hit.Normal.Z < -0.5f, $"normal {hit.Normal} faces the shot");
        Assert.InRange(hit.Bone, 0, Bones.Count - 1);
    }

    [Fact]
    public void Wall_before_the_character_wins()
    {
        // A wall from z 35 to 36 between the shooter and a fighter at z 40: the segment 30 → 45 crosses both.
        var level = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 35), new Vector3(50, 50, 36));
        var d = Range(level, Dart());
        d.Add(new Vector3(0, 0, 40), MathF.PI, team: Teams.Syndicate);
        var blocked = d.World.Spawn("dart", new Vector3(0, 10, 0), velocity: new Vector3(0, 0, 15));
        // The same fighter seen from behind the wall: the fighter comes first.
        var free = d.World.Spawn("dart", new Vector3(0, 10, 55), velocity: new Vector3(0, 0, -15));

        d.Run(3);
        Assert.Equal((1f, 0f), (blocked.Float("walls"), blocked.Float("bodies")));
        Assert.Null(blocked.LastHit!.Value.Victim);
        Assert.Equal(35f, blocked.LastHit!.Value.Point.Z, 3);
        Assert.Equal((0f, 1f), (free.Float("walls"), free.Float("bodies")));
        Assert.NotNull(free.LastHit!.Value.Victim);
    }

    [Fact]
    public void Owner_is_skipped_for_its_first_3_ticks()
    {
        var d = Range(null, Pin());
        var owner = d.Add(Vector3.Zero, 0);
        var pin = d.World.Spawn("pin", new Vector3(0, 10, 0), owner: owner);   // made inside its owner's spheres

        d.Run(3);
        Assert.Equal(0f, pin.Float("bodies"));
        d.Run(1);
        Assert.Equal(1f, pin.Float("bodies"));
        Assert.Same(owner, pin.LastHit!.Value.Victim);
    }

    [Fact]
    public void Shots_without_a_damage_owner_still_skip_their_shooter()
    {
        // w11_ba1_p01, w12_ba2_p01 and the w9_scr puffs have no HasDamageOwner: R-OwnerSkip keys on the shooter, passed down.
        var stray = New("stray").Life(30).Flags(Chars).Var("bodies", F(0))
            .On(E.HitCharacter, A.AnimateLinear, new[] { "bodies" }, F(60)).Build();
        var immune = New("immune").Life(30).Flags(Chars).Var("bodies", F(0))
            .On(E.HitCharacter, A.AnimateLinear, new[] { "bodies" }, F(60))
            .On(E.HitCharacter, A.DamageChar, F(1), F(0), F(0), I(0), I(1)).Build();
        var d = Range(null, stray, immune, Shell("shell", "stray", speed: 0), Shell("immune shell", "immune", speed: 0));
        var shooter = d.Add(Vector3.Zero, 0);
        var children = new[] { "shell", "immune shell" }.Select(name =>
        {
            var shell = d.World.Spawn(name, new Vector3(0, 10, 0), forward: Vector3.UnitZ, owner: shooter, slot: true);
            d.World.Particles.Send(shell, E.Pulse);
            return d.World.Particles.Particles.Last();
        }).ToList();
        Assert.All(children, c => Assert.Equal(((Fighter?)null, shooter), (c.Owner, c.Shooter)));

        d.Run(3);
        Assert.All(children, c => Assert.Equal(0f, c.Float("bodies")));
        d.Run(5);
        Assert.Equal(1f, children[0].Float("bodies"));   // after the skip it may hit its shooter, once
        Assert.Equal(0f, children[1].Float("bodies"));   // self-immune: never
        Assert.Equal(200, shooter.Health);
    }

    [Fact]
    public void Same_character_is_hit_only_once()
    {
        // A slow pin passes through two fighters, several ticks inside each: one hit on each.
        var d = Range(null, Pin("drifter", moves: true));
        var first = d.Add(new Vector3(0, 0, 40), MathF.PI, team: Teams.Syndicate);
        var second = d.Add(new Vector3(0, 0, 60), MathF.PI, team: Teams.Syndicate);
        var drifter = d.World.Spawn("drifter", new Vector3(0, 10, 30), velocity: new Vector3(0, 0, 1));
        var victims = new List<Fighter>();

        d.Run(40, _ => { if (drifter.LastHit?.Victim is { } v) victims.Add(v); });
        Assert.True(drifter.Alive);
        Assert.Equal(2f, drifter.Float("bodies"));
        Assert.Equal(new[] { first, second }, victims);
    }

    [Fact]
    public void Hidden_particles_and_the_dead_are_not_hit()
    {
        var d = Range(null, Pin(), Pin("hidden", flags2: ParticleFlags2.InitiallyHidden));
        d.Add(new Vector3(0, 0, 40), MathF.PI, team: Teams.Syndicate);
        d.Add(new Vector3(30, 0, 0), 0, team: Teams.Syndicate, health: 0);   // dead from the start
        var hidden = d.World.Spawn("hidden", new Vector3(0, 10, 40));
        var onTheDead = d.World.Spawn("pin", new Vector3(30, 10, 0));

        d.Run(10);
        Assert.Equal(0f, hidden.Float("bodies"));
        Assert.Equal(0f, onTheDead.Float("bodies"));
    }

    [Fact]
    public void Proximity_puff_hits_by_sphere_overlap()
    {
        // w9_scr_p02a: radius 20, 0.05 s (3 ticks), never moves: a fighter 15 units away is hit, one 30 away is not.
        var d = Range(null, Pin("puff", radius: 20, life: 0.05f));
        var near = d.Add(new Vector3(0, 0, 15), MathF.PI, team: Teams.Syndicate);
        d.Add(new Vector3(0, 0, -30), 0, team: Teams.Syndicate);
        var puff = d.World.Spawn("puff", new Vector3(0, 10, 0));

        d.Run(1);
        Assert.Same(near, puff.LastHit!.Value.Victim);
        d.Run(5);
        Assert.False(puff.Alive);
        Assert.Equal(1f, puff.Float("bodies"));
    }

    [Fact]
    public void Hit_bone_material_comes_from_the_class()
    {
        var materials = Enumerable.Range(0, Bones.Count).Select(i => $"m{i}").ToArray();
        var armoured = new FighterSetup
        {
            Name = "armoured", Moves = CombatDriver.Konoko.Moves, Shape = StickHitShape.Instance,
            Shooter = ShooterStats.Default with { BodyMaterials = materials },
        };
        var d = Range(null, Dart());
        var victim = d.Add(new Vector3(0, 0, 40), MathF.PI, team: Teams.Syndicate, setup: armoured);
        d.Run(1);
        var spheres = new Sphere[Bones.Count];
        StickHitShape.Instance.Spheres(victim.Controller, spheres);
        var dart = d.World.Spawn("dart", new Vector3(0, spheres[10].Center.Y, 0), velocity: new Vector3(0, 0, 15));

        d.Run(3);
        var hit = dart.LastHit!.Value;
        Assert.Equal((10, "m10"), (hit.Bone, hit.Material));
        Assert.Equal(new Vector3(0, spheres[10].Center.Y, 38.5f), hit.Point, new Vector3Comparer(1e-3f));
        Assert.Equal(-Vector3.UnitZ, hit.Normal, new Vector3Comparer(1e-4f));
    }
}
