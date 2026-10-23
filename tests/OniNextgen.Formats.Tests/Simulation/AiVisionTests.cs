using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Vision (ai.md §2.1, oracles §8): the cone function, the look schedule, the eye, axis and target points, LOS.</summary>
public class AiVisionTests
{
    /// <summary>striker_easy_1's cone (ai.md §8): 475 / 150, vertical 40°, central 35°–55°, peripheral 80°–115°.</summary>
    private static readonly OnccVision Cone = new(475, 150, 0.766044438f, 0.819152057f, 0.57357645f, 0.1736482f, -0.42261824f);

    /// <summary>A point <paramref name="distance"/> from the origin, <paramref name="degrees"/> off +Z in the horizontal plane.</summary>
    private static Vector3 At(float degrees, float distance)
    {
        float r = degrees * MathF.PI / 180;
        return new Vector3(MathF.Sin(r) * distance, 0, MathF.Cos(r) * distance);
    }

    /// <summary>A point <paramref name="distance"/> from the origin straight ahead (+Z), <paramref name="degrees"/> up.</summary>
    private static Vector3 Up(float degrees, float distance)
    {
        float r = degrees * MathF.PI / 180;
        return new Vector3(0, MathF.Sin(r) * distance, MathF.Cos(r) * distance);
    }

    private static float Cos(float degrees) => MathF.Cos(degrees * MathF.PI / 180);

    private static Sighting See(Vector3 target, bool definite = false) =>
        AiVision.Classify(Cone, Vector3.Zero, Vector3.UnitZ, target, definite);

    [Fact]
    public void Thirty_degrees_off_at_400_is_a_sight()
    {
        Assert.Equal(Sighting.Sight, See(At(30, 400)));
        Assert.Equal(Sighting.Sight, See(At(0, 474)));
        Assert.Equal(Sighting.None, See(At(0, 476)));     // beyond the central distance
        Assert.Equal(475f, AiVision.CentralLimit(Cone, Cos(30)));
    }

    [Fact]
    public void Forty_five_degrees_off_limits_central_sight_to_258_3()
    {
        Assert.Equal(258.3f, AiVision.CentralLimit(Cone, Cos(45)), 0.1f);
        Assert.Equal(150f, AiVision.PeripheralLimit(Cone, Cos(45)));
        Assert.Equal(Sighting.Sight, See(At(45, 200)));
        Assert.Equal(Sighting.None, See(At(45, 300)));    // beyond the 150 glimpse range too
        Assert.Equal(0f, AiVision.CentralLimit(Cone, Cos(56)));
    }

    [Fact]
    public void Seventy_degrees_off_at_100_is_a_glimpse()
    {
        Assert.Equal(Sighting.Glimpse, See(At(70, 100)));
        Assert.Equal(Sighting.Glimpse, See(At(-70, 100)));
        Assert.Equal(Sighting.None, See(At(70, 151)));
        Assert.Equal(0f, AiVision.CentralLimit(Cone, Cos(70)));
    }

    [Fact]
    public void A_hundred_degrees_off_limits_the_glimpse_to_62_6()
    {
        Assert.Equal(62.6f, AiVision.PeripheralLimit(Cone, Cos(100)), 0.1f);
        Assert.Equal(Sighting.None, See(At(100, 100)));
        Assert.Equal(Sighting.Glimpse, See(At(100, 60)));
    }

    [Fact]
    public void Straight_overhead_within_20_units_skips_the_vertical_limit()
    {
        // 90° off the view axis: the peripheral limit is 106.3, so a target 10 units overhead is glimpsed.
        Assert.Equal(106.3f, AiVision.PeripheralLimit(Cone, 0), 0.1f);
        Assert.Equal(Sighting.Glimpse, See(new Vector3(0, 10, 0)));
        Assert.Equal(Sighting.Glimpse, See(new Vector3(0, -20, 0)));
        Assert.Equal(Sighting.None, See(new Vector3(0, 21, 0)));   // beyond 20 units the vertical limit applies
    }

    [Fact]
    public void Beyond_50_degrees_vertically_is_unseen()
    {
        // The stored 0.766 (cos 40°) is compared with the sine of the elevation [L], so the limit is ±50° (ai.md §2.1).
        Assert.Equal(Sighting.Sight, See(Up(41, 100)));
        Assert.Equal(Sighting.Sight, See(Up(49, 100)));
        Assert.Equal(Sighting.None, See(Up(51, 100)));
        Assert.Equal(Sighting.None, See(Up(-51, 100)));
        Assert.Equal(Sighting.None, See(Up(51, 100), definite: true));   // also for a known target
    }

    [Fact]
    public void Beyond_115_degrees_is_unseen()
    {
        Assert.Equal(Sighting.None, See(At(116, 3)));
        Assert.Equal(Sighting.None, See(At(180, 3)));
        Assert.Equal(Sighting.None, See(At(116, 100), definite: true));
        Assert.Equal(0f, AiVision.PeripheralLimit(Cone, Cos(116)));
    }

    [Fact]
    public void An_already_definite_target_stays_seen_to_115_degrees_and_475()
    {
        Assert.Equal(Sighting.None, See(At(110, 400)));
        Assert.Equal(Sighting.Sight, See(At(110, 400), definite: true));
        Assert.Equal(Sighting.Sight, See(At(-114, 474), definite: true));
        Assert.Equal(Sighting.None, See(At(0, 476), definite: true));
        Assert.Equal(Sighting.Sight, See(At(70, 100), definite: true));   // a glimpse for a new contact
    }

    [Fact]
    public void View_axis_is_the_aim_while_aiming_else_the_facing()
    {
        var d = new CombatDriver(null, null, WeaponClasses.Library());
        var k = d.Add(Vector3.Zero, 0, setup: CombatDriver.KonokoArmed);
        var turned = d.Add(new Vector3(50, 0, 0), MathF.PI / 2);
        k.Arm(new Weapon(WeaponClasses.Pistol(), 10));
        d.Run(1);
        Assert.Null(k.Aim);
        Assert.Equal(Vector3.UnitZ, AiVision.Axis(k), new Vector3Comparer(1e-5f));
        Assert.Equal(Vector3.UnitX, AiVision.Axis(turned), new Vector3Comparer(1e-5f));

        // Aiming at a point far to her left (+X) and level with her weapon hand: the axis follows the aim.
        var hand = k.Grip().Translation;
        d.Hold(k, new CombatIntent(MovementIntent.None, AimPoint: hand + new Vector3(1000, 0, 0)));
        d.Run(1);
        Assert.NotNull(k.Aim);
        Assert.Equal(Vector3.UnitX, AiVision.Axis(k), new Vector3Comparer(0.01f));
        Assert.Equal(0f, k.Facing);

        // Aiming up 45° ahead: the axis rises with the aim.
        d.Hold(k, new CombatIntent(MovementIntent.None, AimPoint: hand + new Vector3(0, 500, 500)));
        d.Run(1);
        var up = AiVision.Axis(k);
        Assert.Equal(1f, up.Length(), 1e-5f);
        Assert.Equal(MathF.Sqrt(0.5f), up.Y, 0.01f);
        Assert.Equal(MathF.Sqrt(0.5f), up.Z, 0.01f);
    }

    [Fact]
    public void Crouching_lowers_the_target_points()
    {
        var d = new CombatDriver();
        var k = d.Add(Vector3.Zero, 0);
        d.Run(1);
        float top = k.Controller.Shape.Top;
        Assert.Equal(1.85f * 9.32f, top, 0.01f);    // the stick Konoko's capsule: R-Capsule at pelvis 9.32
        Assert.Equal(new Vector3(0, top - 2, 0), AiVision.Eye(k));
        var standing = AiVision.TargetPoints(k);
        Assert.Equal(new[] { new Vector3(0, 2, 0), LineOfSight.Pelvis(k), new Vector3(0, top - 2, 0) }, standing);
        Assert.Equal(9.32f, standing[1].Y, 0.01f);

        d.Hold(k, new CombatIntent(new MovementIntent(Vector2.Zero, Crouch: true)));
        d.Run(30);
        var crouching = AiVision.TargetPoints(k);
        Assert.Equal(11f, k.Controller.Shape.Top, 0.01f);   // floor of the capsule: the step-up 4 + its 7 diameter
        Assert.Equal(2f, crouching[0].Y);
        Assert.True(crouching[1].Y < standing[1].Y - 3);
        Assert.Equal(9f, crouching[2].Y, 0.01f);
        Assert.Equal(crouching[2], AiVision.Eye(k));
    }

    /// <summary>A guard at the origin facing +Z and a target 100 units ahead facing it, in <paramref name="level"/>.</summary>
    private static (Fighter Guard, Fighter Target) Pair(ICollisionWorld level, float distance = 100)
    {
        var d = new CombatDriver(level);
        var guard = d.Add(Vector3.Zero, 0);
        var target = d.Add(new Vector3(0, 0, distance), MathF.PI, team: Teams.Syndicate);
        d.Run(1);
        return (guard, target);
    }

    [Fact]
    public void A_wall_hides_all_three_points_but_glass_does_not()
    {
        var open = BoxCollisionWorld.Flat();
        var (g0, t0) = Pair(open);
        Assert.Equal(Sighting.Sight, AiVision.Look(open, g0, Cone, t0, false));

        var wall = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 50), new Vector3(50, 40, 51));
        var (g1, t1) = Pair(wall);
        Assert.Equal(Sighting.None, AiVision.Look(wall, g1, Cone, t1, false));
        Assert.Equal(Sighting.None, AiVision.Look(wall, g1, Cone, t1, true));

        var glass = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 50), new Vector3(50, 40, 51), "glass", seeThrough: true);
        var (g2, t2) = Pair(glass);
        Assert.Equal(Sighting.Sight, AiVision.Look(glass, g2, Cone, t2, false));
        Assert.NotNull(glass.Cast(AiVision.Eye(g2), AiVision.Eye(t2)));   // the glass still stops shots
    }

    [Fact]
    public void One_visible_point_is_enough()
    {
        // The eye is 15.24 up. Half-way to a target 100 ahead, the ray to its feet point passes 8.6 up, to its pelvis
        // 12.3, to its eye height 15.2.
        var low = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 50), new Vector3(50, 14, 51));       // hides feet and pelvis
        var (g1, t1) = Pair(low);
        Assert.Equal(Sighting.Sight, AiVision.Look(low, g1, Cone, t1, false));

        var bar = BoxCollisionWorld.Flat().Add(new Vector3(-50, 10, 50), new Vector3(50, 40, 51));      // hides pelvis and head
        var (g2, t2) = Pair(bar);
        Assert.Equal(Sighting.Sight, AiVision.Look(bar, g2, Cone, t2, false));

        var high = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 50), new Vector3(50, 16, 51));      // hides all three
        var (g3, t3) = Pair(high);
        Assert.Equal(Sighting.None, AiVision.Look(high, g3, Cone, t3, false));

        // Glimpsed at 70° the best point is still only a glimpse.
        var side = BoxCollisionWorld.Flat();
        var d = new CombatDriver(side);
        var g4 = d.Add(Vector3.Zero, 0);
        var t4 = d.Add(At(70, 100), 0, team: Teams.Syndicate);
        d.Run(1);
        Assert.Equal(Sighting.Glimpse, AiVision.Look(side, g4, Cone, t4, false));
        Assert.Equal(Sighting.Sight, AiVision.Look(side, g4, Cone, t4, true));
    }

    [Fact]
    public void Looks_are_staggered_by_index_every_59_ticks_and_faster_when_startled_pursuing_or_glancing()
    {
        Assert.Equal((59, 4, 15, 15), (AiVision.LookPeriod, AiVision.StartledPeriod, AiVision.PursuitPeriod, AiVision.GlancePeriod));

        // Every AI looks once in any 59 consecutive ticks, and 59 AIs look on 59 different ticks.
        var first = new HashSet<int>();
        for (int index = 0; index < 59; index++)
        {
            var ticks = Enumerable.Range(1000, 59).Where(c => AiVision.LooksThisTick(c, index, AiVision.LookPeriod)).ToList();
            Assert.Single(ticks);
            Assert.True(AiVision.LooksThisTick(ticks[0] + 59, index, AiVision.LookPeriod));
            Assert.False(AiVision.LooksThisTick(ticks[0] + 1, index, AiVision.LookPeriod));
            first.Add(ticks[0] % 59);
        }
        Assert.Equal(59, first.Count);
        Assert.True(AiVision.LooksThisTick(0, 0, AiVision.LookPeriod));
        Assert.True(AiVision.LooksThisTick(13, 1, AiVision.LookPeriod));   // spread by 13 ticks per index

        foreach (int period in new[] { AiVision.StartledPeriod, AiVision.PursuitPeriod, AiVision.GlancePeriod })
            for (int index = 0; index < 5; index++)
                Assert.Equal(60 / period, Enumerable.Range(0, 60).Count(c => AiVision.LooksThisTick(c, index, period)));
    }

    [Fact]
    public void Vision_is_deterministic()
    {
        // Two identical worlds give the same sightings while the target circles the guard behind a pillar; the same world
        // asked twice gives the same answer (vision draws no random numbers and changes nothing).
        List<Sighting> Run()
        {
            var level = BoxCollisionWorld.Flat().Add(new Vector3(30, 0, 30), new Vector3(40, 40, 40));
            var d = new CombatDriver(level);
            var guard = d.Add(Vector3.Zero, 0);
            var target = d.Add(new Vector3(0, 0, 120), 0, team: Teams.Syndicate);
            var seen = new List<Sighting>();
            for (int step = 0; step < 72; step++)
            {
                target.Controller.Teleport(At(step * 5, 60 + step));
                d.Run(1);
                var a = AiVision.Look(level, guard, Cone, target, false);
                Assert.Equal(a, AiVision.Look(level, guard, Cone, target, false));
                seen.Add(a);
            }
            return seen;
        }
        var first = Run();
        Assert.Equal(first, Run());
        Assert.Contains(Sighting.Sight, first);
        Assert.Contains(Sighting.Glimpse, first);
        Assert.Contains(Sighting.None, first);
    }
}
