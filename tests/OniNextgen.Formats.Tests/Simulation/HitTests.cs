using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-HitTest (combat.md §3) with the stick bodies of <see cref="StickHitShape"/>.</summary>
public class HitTests
{
    private static List<HitEvent> Collect(CombatDriver d, int ticks)
    {
        var hits = new List<HitEvent>();
        d.Run(ticks, w => hits.AddRange(w.Hits));
        return hits;
    }

    [Fact]
    public void A_jab_hits_once_on_its_first_active_frame_within_reach_for_its_damage()
    {
        var (d, a, b) = CombatDriver.Duel(12);
        d.Press(a, punch: true);
        var hit = Assert.Single(Collect(d, 40));
        Assert.Equal((a, b, 8, 4, HitOutcome.Hit), (hit.Attacker, hit.Victim, hit.Frame, hit.Damage, hit.Outcome));
        Assert.Equal(8, hit.Tick);                      // started on tick 1, frame 8 is shown after tick 8
        Assert.Equal("KONCOMcomb_p", hit.Attack.ShortName);
        Assert.Equal(196, b.Health);
        Assert.Same(hit, a.LastHit);
        Assert.Same(hit, b.LastHit);
    }

    [Fact]
    public void Out_of_reach_or_behind_nothing_is_hit()
    {
        var (far, a, b) = CombatDriver.Duel(23);
        far.Press(a, punch: true);
        Assert.Empty(Collect(far, 40));

        var (behind, c, e) = CombatDriver.Duel(-12);
        behind.Press(c, punch: true);
        Assert.Empty(Collect(behind, 40));
        Assert.Equal(200, e.Health);
    }

    [Fact]
    public void A_shut_door_between_them_stops_the_hit_and_an_open_one_does_not()
    {
        var door = new PieceKey(PieceKind.Door, 7001);
        foreach (bool shut in new[] { true, false })
        {
            var level = BoxCollisionWorld.Flat().AddPiece(door, new Box(new Vector3(-20, 0, 5.75f), new Vector3(20, 40, 6.25f)));
            level.SetPiece(door, true, shut);
            var (d, a, b) = CombatDriver.Duel(12, level);
            Assert.Equal(!shut, LineOfSight.Clear(level, a, b));
            d.Press(a, punch: true);
            Assert.Equal(shut ? 0 : 1, Collect(d, 40).Count);   // R-ClearLine
            Assert.Equal(shut ? 200 : 196, b.Health);
        }
    }

    [Fact]
    public void Two_parts_hit_twice_only_when_their_frames_overlap()
    {
        var twin = CombatAnimations.Anim("twin", T.Special1, S.Standing, S.Standing, 30, reach: 13,
            attacks: new[] { CombatAnimations.Part(5, 10, 3, T.HitBody), CombatAnimations.Part(8, 12, 3, T.HitBody) });
        var setup = new FighterSetup
        {
            Name = "twin", Moves = new MovementSet(MoveAnimations.KonokoAnimations().Concat(CombatAnimations.KonokoCombat()).Append(twin)),
            Shape = StickHitShape.Instance,
        };
        var d = new CombatDriver();
        var a = d.Add(Vector3.Zero, 0, setup: setup);
        var b = d.Add(new Vector3(0, 0, 12), MathF.PI, team: Teams.Syndicate);
        a.Controller.TryStart(T.Special1, force: true);
        Assert.Equal(2, Collect(d, 30).Count);
        Assert.Equal(194, b.Health);

        // Rising Fury's two parts (5–15, 36–48) do not overlap: one hit per animation.
        var (h, k, v) = CombatDriver.Duel(24);
        k.Controller.TryStart(T.Punch, S.CrouchStart, force: true);
        var hit = Assert.Single(Collect(h, 80));
        Assert.Equal(5, hit.Part.Start);
    }

    [Fact]
    public void Invulnerable_victims_and_teammates_are_not_hit()
    {
        var (d, a, b) = CombatDriver.Duel(12);
        b.Controller.TryStart(T.KnockdownHead, force: true);   // Konoko's knockdowns are invulnerable
        d.Press(a, punch: true);
        Assert.Empty(Collect(d, 20));

        var mates = new CombatDriver();
        var x = mates.Add(Vector3.Zero, 0, team: Teams.TCTF);
        var y = mates.Add(new Vector3(0, 0, 12), MathF.PI, team: Teams.TCTF);
        mates.Press(x, punch: true);
        Assert.Empty(Collect(mates, 30));
        Assert.Equal(200, y.Health);
    }

    [Fact]
    public void Simultaneous_hits_all_apply()
    {
        var (d, a, b) = CombatDriver.Duel(12);
        d.Press(a, punch: true).Press(b, punch: true);
        var hits = Collect(d, 30);
        Assert.Equal(2, hits.Count);
        Assert.All(hits, h => Assert.Equal(8, h.Tick));
        Assert.Equal((196, 196), (a.Health, b.Health));
    }

    [Fact]
    public void Posed_spheres_are_bone_bounds_moved_by_the_pose_the_body_size_and_the_facing()
    {
        var mesh = new PartMesh(new[] { new Vector3(0, -0.5f, -0.5f), new Vector3(1, 0.5f, 0.5f) },
            new Vector3[2], new Vector2[2], Array.Empty<int>());
        var body = new Body("stick", Enumerable.Range(0, 19)
            .Select(i => new BodyPart(i, $"part{i}", CharacterPayloads.StandardParents[i], CharacterPayloads.StandardOffsets[i], mesh)).ToList());
        var shape = new PosedHitShape(body, 2);
        Assert.Equal(new Vector3(0.5f, 0, 0), shape.Local[0].Center);
        Assert.Equal(MathF.Sqrt(0.75f), shape.Local[0].Radius, 5);

        var c = new CharacterController(MoveAnimations.Konoko(), new Vector3(10, 0, 0), MathF.PI / 2);   // rest pose, pelvis 9.32 high
        var spheres = new Sphere[19];
        shape.Spheres(c, spheres);
        // The pelvis sphere: centre (0.5, 9.32, 0) in the character frame, doubled, turned 90° left: +X goes to −Z.
        Assert.True(Vector3.Distance(new Vector3(10, 18.64f, -1), spheres[0].Center) < 1e-3f, $"{spheres[0].Center}");
        Assert.Equal(2 * MathF.Sqrt(0.75f), spheres[0].Radius, 4);
        // The mid part hangs 2 units along the pelvis's +X: centre (2.5, 9.32, 0) → (10, 18.64, −5).
        Assert.True(Vector3.Distance(new Vector3(10, 18.64f, -5), spheres[7].Center) < 1e-3f, $"{spheres[7].Center}");
    }
}
