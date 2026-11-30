using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using OniNextgen.Simulation.Presentation;
using static OniNextgen.Formats.Tests.Support.ParticleClasses;
using A = OniNextgen.Formats.Templates.ParticleActionType;
using E = OniNextgen.Formats.Templates.ParticleEvent;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The decals impacts leave (particles.md §13, R-ImpactDecal) and lens flares (§8, R-Flare).</summary>
public class ImpactDecalTests
{
    private static ParticleClassRecord Hole(short max = 3, short fade = 10, float life = 0) =>
        New("hole").Life(life).Flags2(ParticleFlags2.Decal).Build() with { MaxDecals = max, DecalFadeFrames = fade };

    private static (CombatWorld World, ParticleClassRecord[] Records) Range(ParticleClassRecord hole, CombatSettings? settings = null)
    {
        var table = new ImpactEffectTable(new[] { "shot" }, new[] { "Default" }, new[]
        {
            new ImpactEffect(0, 0, ImpactComponent.Damage, ImpactModifier.Any, null,
                new[] { new ImpactEffectParticle(hole.Name, 0, 4, 0, false, true) }),
        });
        var impacts = new ImpactData(table, new Dictionary<string, string?> { ["shot"] = null },
            new Dictionary<string, string?> { ["Default"] = null }, new Dictionary<string, string>());
        var bullet = New("bullet").Life(30).Flags(ParticleFlags1.CollideWithWalls)
            .On(E.Update, A.MoveLine)
            .On(E.HitWall, A.ImpactEffect, N("shot"), I(0))
            .On(E.HitWall, A.Chop).Build();
        var level = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 100), new Vector3(50, 50, 102));
        var records = new[] { bullet, hole };
        return (new CombatWorld(level, settings, Library(impacts, records)), records);
    }

    private static void Shoot(CombatWorld world, int shots)
    {
        for (int i = 0; i < shots; i++)
        {
            world.Spawn("bullet", new Vector3(i % 40 - 20, 10, 90), velocity: new Vector3(0, 0, 15));
            world.Run(1);
        }
    }

    private static IReadOnlyList<Particle> Decals(CombatWorld world) => world.Particles.ImpactDecals;

    private sealed class Pieces(PieceKey hidden) : IEnvironmentDamage
    {
        public bool IsBreakable(PieceKey piece) => false;
        public void Damage(PieceKey piece, Vector3 point, Vector3 direction) { }
        public void Blast(Vector3 center, float radius, float? push = null) { }
        public bool IsShown(PieceKey piece) => piece != hidden;
    }

    [Fact]
    public void A_bullet_leaves_a_decal_on_the_wall_facing_out_whatever_the_entrys_orientation()
    {
        var (world, _) = Range(Hole());
        Shoot(world, 1);
        var decal = Assert.Single(Decals(world));
        Assert.True(decal.IsImpactDecal);
        Assert.Equal(100, decal.Position.Z, 3);
        Assert.Equal(-1, decal.Forward.Z, 3);
        Assert.Equal(1, decal.Up.Y, 3);   // upright on a wall, as R-Decal reads it
    }

    [Fact]
    public void Past_MaxDecals_the_oldest_fades_over_DecalFadeFrames_and_goes()
    {
        var (world, _) = Range(Hole(max: 3, fade: 10));
        Shoot(world, 3);
        Assert.All(Decals(world), d => Assert.Equal(1, world.Particles.DecalLook(d).Alpha, 3));
        Shoot(world, 1);
        var oldest = Decals(world)[0];
        Assert.Equal(4, Decals(world).Count);
        world.Run(5);
        Assert.Equal(0.5f, world.Particles.DecalLook(oldest).Alpha, 1);
        Assert.Equal(1, world.Particles.DecalLook(Decals(world)[1]).Alpha, 3);
        world.Run(6);
        Assert.False(oldest.Alive);
        Assert.Equal(3, Decals(world).Count);
    }

    [Fact]
    public void Live_decals_never_pass_the_cap_however_long_their_fade()
    {
        // Fades as long as d__PHASEBURN's (6000 frames) would pile up under steady fire.
        var (world, _) = Range(Hole(max: 2, fade: 6000), new CombatSettings { MaxImpactDecals = 8 });
        for (int i = 0; i < 100; i++)
        {
            Shoot(world, 1);
            Assert.True(Decals(world).Count <= 8);
        }
        Assert.Equal(8, Decals(world).Count);
        Assert.Equal(8, world.Particles.Particles.Count);   // none left behind in the world
    }

    [Fact]
    public void A_decal_with_a_lifetime_fades_when_it_ends()
    {
        var (world, _) = Range(Hole(fade: 10, life: 0.5f));   // d__BULLETMBO: 0.8 s, then 60 frames
        Shoot(world, 1);
        var decal = Decals(world)[0];
        world.Run(35);
        Assert.True(decal.Alive);
        Assert.InRange(world.Particles.DecalLook(decal).Alpha, 0.01f, 0.9f);
        world.Run(10);
        Assert.False(decal.Alive);
    }

    [Fact]
    public void A_decal_on_a_piece_goes_when_the_piece_is_hidden_and_others_stay()
    {
        var (world, records) = Range(Hole());
        var door = new PieceKey(PieceKind.Door, 7);
        var cls = world.Particles.Library.Find(records[1].Name)!;
        var on = world.Particles.CreateImpactDecal(cls, Vector3.Zero, Quaternion.Identity, null, door)!;
        var off = world.Particles.CreateImpactDecal(cls, Vector3.Zero, Quaternion.Identity, null, null)!;
        world.Run(1);
        Assert.True(on.Alive);
        world.Particles.Environment = new Pieces(door);
        world.Run(1);
        Assert.False(on.Alive);
        Assert.True(off.Alive);
    }

    /// <summary>A 200 × 100 wall at z = 100 facing −Z toward the shots, lit grey.</summary>
    private static DecalSurfaces Wall()
    {
        var points = new[] { new Vector3(-100, 0, 100), new Vector3(-100, 100, 100), new Vector3(100, 100, 100), new Vector3(100, 0, 100) };
        uint grey = 0x808080;
        var quad = new GunkQuad(0, 1, 2, 3, 0, 1, 2, 3, grey, grey, grey, grey, GunkFlags.None, -1);
        var uvs = new[] { Vector2.Zero, Vector2.UnitX, Vector2.One, Vector2.UnitY };
        return DecalSurfaces.Build(new EnvironmentData(points, uvs, new[] { quad }, new ushort[] { 0 }));
    }

    [Fact]
    public void Decals_merge_into_one_mesh_rebuilt_only_when_it_changes()
    {
        var (world, _) = Range(Hole(max: 3, fade: 640));
        var model = new ImpactDecals(world.Particles, Wall());
        Shoot(world, 3);
        model.Sync();
        var group = Assert.Single(model.Groups);
        Assert.True(group.Dirty);
        Assert.Equal(3, model.Shown);
        Assert.Equal(6, group.Indices.Count / 3);   // two triangles a decal, one draw call
        Assert.All(group.Colours, c => Assert.Equal(0x80 / 255f, c.X, 3));   // the wall's baked light
        group.Dirty = false;

        world.Run(1);
        model.Sync();
        Assert.False(group.Dirty);   // nothing changed

        Shoot(world, 1);             // the oldest starts fading
        model.Sync();
        Assert.True(group.Dirty);
        group.Dirty = false;
        world.Run(4);
        model.Sync();
        Assert.False(group.Dirty);   // a 640-frame fade moves a step every 10 ticks
        world.Run(10);
        model.Sync();
        Assert.True(group.Dirty);
        Assert.Contains(group.Colours, c => c.W < 1);
    }

    [Fact]
    public void A_burst_is_projected_over_several_frames()
    {
        var (world, _) = Range(Hole(max: 100));
        var model = new ImpactDecals(world.Particles, Wall());
        Shoot(world, 20);
        model.Sync();
        Assert.Equal(ImpactDecals.MaxProjectionsPerSync, model.Shown);
        model.Sync();
        model.Sync();
        Assert.Equal(20, model.Shown);
    }

    [Fact]
    public void A_decal_gone_leaves_the_mesh_and_a_cleared_world_empties_it()
    {
        var (world, _) = Range(Hole(max: 100));
        var model = new ImpactDecals(world.Particles, Wall());
        Shoot(world, 2);
        model.Sync();
        world.Particles.Clear();
        model.Sync();
        Assert.Equal(0, model.Shown);
        Assert.Empty(Assert.Single(model.Groups).Indices);
    }

    private static CombatWorld FlareWorld(short fadeIn, short fadeOut, float distance, out BoxCollisionWorld level)
    {
        level = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 50), new Vector3(50, 50, 52));
        var flare = New("flare").Flags2(ParticleFlags2.LensFlare).Build() with
        {
            LensFlareFadeInFrames = fadeIn, LensFlareFadeOutFrames = fadeOut, LensFlareDistance = F(distance),
        };
        return new CombatWorld(level, null, Library(flare));
    }

    private static float Frames(LensFlares flares, Particle p, Vector3 eye, int frames)
    {
        float v = 0;
        for (int i = 0; i < frames; i++)
        {
            flares.BeginFrame();
            v = flares.Visibility(p, p.Position, eye, 1);
        }
        return v;
    }

    [Fact]
    public void A_flare_behind_a_wall_is_not_drawn_and_fades_as_sight_changes()
    {
        var world = FlareWorld(fadeIn: 8, fadeOut: 16, distance: 0, out var level);
        var flares = new LensFlares(level);
        var p = world.Spawn("flare", new Vector3(0, 10, 100));
        Vector3 behind = new(0, 10, 0), front = new(0, 10, 80);

        flares.BeginFrame();
        Assert.Equal(0, flares.Visibility(p, p.Position, behind, 1));   // starts hidden, no fade from nothing
        // Seen: fades in over 8 frames (the test comes round within TestInterval).
        Assert.Equal(1, Frames(flares, p, front, 8 + LensFlares.TestInterval), 3);
        // Sight lost: gone only after 16 more.
        float partly = Frames(flares, p, behind, LensFlares.TestInterval + 4);
        Assert.InRange(partly, 0.01f, 0.99f);
        Assert.Equal(0, Frames(flares, p, behind, 16), 3);
    }

    [Fact]
    public void LensFlareDistance_lets_a_flare_sit_inside_its_lamp()
    {
        var world = FlareWorld(0, 0, distance: 5, out var level);
        var flares = new LensFlares(level);
        var inside = world.Spawn("flare", new Vector3(0, 10, 51));      // inside the wall, 1 unit deep
        var far = world.Spawn("flare", new Vector3(0, 10, 100));
        var eye = new Vector3(0, 10, 0);
        flares.BeginFrame();
        Assert.Equal(1, flares.Visibility(inside, inside.Position, eye, 1));
        Assert.Equal(0, flares.Visibility(far, far.Position, eye, 1));
    }

    [Fact]
    public void A_flare_is_tested_as_the_eye_sees_so_a_wall_turned_away_hides_nothing()
    {
        // Level 3's "tophint" console shot stands behind a wall and looks through its culled back at the lock lights:
        // the sight cast (AI sight, two-sided) stops at that wall, the view cast (back faces pass) does not.
        var world = FlareWorld(0, 0, 0, out var level);
        var flares = new LensFlares(new BackFacing(level));
        var p = world.Spawn("flare", new Vector3(0, 10, 100));
        flares.BeginFrame();
        Assert.Equal(1, flares.Visibility(p, p.Position, new Vector3(0, 10, 0), 1));
    }

    /// <summary>A world whose one wall turns its back to the eye: AI sight stops at it, the view passes it.</summary>
    private sealed class BackFacing(BoxCollisionWorld inner) : ICollisionWorld
    {
        public CollisionMove Move(Vector3 feet, Vector3 delta, CharacterShape shape) => inner.Move(feet, delta, shape);
        public float? FindFloor(Vector3 feet, float above, float below) => inner.FindFloor(feet, above, below);
        public bool Fits(Vector3 feet, CharacterShape shape) => inner.Fits(feet, shape);
        public SurfaceHit? Cast(Vector3 from, Vector3 to) => inner.Cast(from, to);
        public SurfaceHit? CastView(Vector3 from, Vector3 to) => null;
    }

    /// <summary>
    /// Play-through 6 (level 18, "three consoles with red circles; their indication on the door works incorrectly"): the
    /// consoles' shot of the last door (<c>lastdoor_cam</c>) stands 0.13 units in front of another door's closed face. The
    /// view's near plane clips that face, so the picture looks through it, but the sight ray met it and none of the
    /// door's six lock lights ever showed (red, then green, light by light). Nothing nearer than the near plane is drawn,
    /// so nothing there hides a flare; a wall past the near plane still does, and so does one off the view axis whose
    /// distance along the ray is longer than the near plane's.
    /// </summary>
    [Fact]
    public void A_surface_nearer_than_the_near_plane_hides_no_flare()
    {
        var world = FlareWorld(0, 0, 0, out _);
        var level = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 50), new Vector3(50, 50, 50.1f));   // a door's face
        var p = world.Spawn("flare", new Vector3(0, 10, 100));
        const float Near = 0.5f;
        float Seen(Vector3 eye, Vector3 forward)
        {
            var flares = new LensFlares(level);
            (p.FlareTested, p.FlareNextTest) = (false, 0);
            flares.BeginFrame();
            return flares.Visibility(p, p.Position, eye, 1, forward, Near);
        }
        Assert.Equal(1, Seen(new Vector3(0, 10, 49.87f), Vector3.UnitZ));          // the wall 0.13 units ahead: clipped
        Assert.Equal(0, Seen(new Vector3(0, 10, 49), Vector3.UnitZ));              // 1 unit ahead: drawn, it hides
        Assert.Equal(0, Seen(new Vector3(0, 10, 40), Vector3.UnitZ));
        // Looking 60° away from the ray, the near plane lies 1 unit along it: a wall 0.6 units along the ray is clipped.
        var aside = Vector3.Normalize(new Vector3(MathF.Sqrt(3), 0, 1));
        Assert.Equal(1, Seen(new Vector3(0, 10, 49.4f), aside));
        Assert.Equal(0, Seen(new Vector3(0, 10, 48.8f), aside));
        // No near plane given: every surface counts, as before.
        var plain = new LensFlares(level);
        (p.FlareTested, p.FlareNextTest) = (false, 0);
        plain.BeginFrame();
        Assert.Equal(0, plain.Visibility(p, p.Position, new Vector3(0, 10, 49.87f), 1, Vector3.UnitZ));
    }

    [Fact]
    public void A_flare_behind_the_eye_costs_no_ray()
    {
        var world = FlareWorld(0, 0, 0, out var level);
        var flares = new LensFlares(level);
        var p = world.Spawn("flare", new Vector3(0, 10, -20));
        flares.BeginFrame();
        flares.Visibility(p, p.Position, new Vector3(0, 10, 0), 1, Vector3.UnitZ);
        Assert.Equal(0, flares.Tests);
    }

    [Fact]
    public void The_rays_of_a_frame_are_capped()
    {
        var world = FlareWorld(0, 0, 0, out var level);
        var flares = new LensFlares(level);
        var many = Enumerable.Range(0, LensFlares.MaxTestsPerFrame * 3).Select(i => world.Spawn("flare", new Vector3(i, 10, 10))).ToList();
        flares.BeginFrame();
        foreach (var p in many) flares.Visibility(p, p.Position, Vector3.Zero, 1);
        Assert.Equal(LensFlares.MaxTestsPerFrame, flares.Tests);
        // The ones left over come next, ahead of a retest: everyone is tested within a few frames.
        flares.BeginFrame();
        foreach (var p in many) flares.Visibility(p, p.Position, Vector3.Zero, 1);
        flares.BeginFrame();
        foreach (var p in many) flares.Visibility(p, p.Position, Vector3.Zero, 1);
        Assert.All(many, p => Assert.True(p.FlareTested));
    }

    /// <summary>Level 3 has 390 flares, 297 in front of an eye in its top room: the ones late in the list must get their turn too.</summary>
    [Fact]
    public void However_many_flares_are_in_front_the_cap_starves_none_and_they_keep_being_retested()
    {
        var world = FlareWorld(0, 0, 0, out var level);
        var flares = new LensFlares(level);
        var many = Enumerable.Range(0, LensFlares.MaxTestsPerFrame * LensFlares.TestInterval * 3).Select(i => world.Spawn("flare", new Vector3(i, 10, 10))).ToList();
        for (int frame = 0; frame < LensFlares.TestInterval * 3 + 2; frame++)
        {
            flares.BeginFrame();
            foreach (var p in many) flares.Visibility(p, p.Position, Vector3.Zero, 1);
            Assert.True(flares.Tests <= LensFlares.MaxTestsPerFrame);
        }
        Assert.All(many, p => Assert.True(p.FlareTested));
        var next = many.Select(p => p.FlareNextTest).ToList();
        for (int frame = 0; frame < LensFlares.TestInterval * 3 + 2; frame++)
        {
            flares.BeginFrame();
            foreach (var p in many) flares.Visibility(p, p.Position, Vector3.Zero, 1);
        }
        Assert.All(many.Zip(next), pair => Assert.True(pair.First.FlareNextTest > pair.Second));
    }
}

/// <summary>R-MotionBlur (animations.md).</summary>
public class MotionBlurTrailTests
{
    [Fact]
    public void Copies_are_left_every_interval_inside_the_range()
    {
        var record = new TramMotionBlur(BoneMask.RightFist, 10, 22, 30, 127, 6);
        var frames = Enumerable.Range(0, 40).Where(f => MotionBlurTrail.Due(record, f));
        Assert.Equal(new[] { 10, 16 }, frames);
    }

    [Fact]
    public void A_copys_opacity_falls_from_alpha_to_nothing_over_its_lifetime()
    {
        var record = new TramMotionBlur(BoneMask.RightFist, 0, 5, 6, 153, 1);
        Assert.Equal(0.6f, MotionBlurTrail.Opacity(record, 0), 3);
        Assert.Equal(0.3f, MotionBlurTrail.Opacity(record, 3), 3);
        Assert.Equal(0, MotionBlurTrail.Opacity(record, 6));
    }
}
