using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.PathFollowerTests;
using P = OniNextgen.Formats.Templates.PathPointType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Nav's local avoidance of other characters (ruling "Avoidance"; Review Focus 3).</summary>
public class NavAvoidanceTests
{
    private static readonly Vector3 Away = new(-400, 0, -400);

    /// <summary>A long open room: x 0..116, z 0..44.</summary>
    private static LevelNavigation Hall() => NavWorlds.FromMap(4, Enumerable.Repeat(new string('.', 30), 12).ToArray());

    /// <summary>
    /// Two rooms (x 0..44 and 52..96, z 0..44) joined by a ghost doorway 12 wide at x 48 (z 14..26): too narrow for two to
    /// pass in it; walls beside it ringed by near-wall cells.
    /// </summary>
    private static LevelNavigation Doorway()
    {
        var rows = new List<string>();
        for (int r = 0; r < 12; r++)
            rows.Add(r is >= 4 and <= 6 ? "............|............" : "...........,=,...........");
        return NavWorlds.FromMap(4, rows.ToArray());
    }

    private static CharacterPlacement Placement(uint id, string name, Vector3 at, CharacterTeam team = CharacterTeam.TCTF) =>
        SpawnTests.Placement(id, name, team: team) with { Position = at, Scripts = CharacterScripts.None };

    /// <summary>The named character follows a run to <paramref name="to"/> alone.</summary>
    private static PathFollower Send(LevelWorld world, string name, Vector3 to)
    {
        var c = world.Characters.Find(BslValue.Of(name))!;
        var follower = new PathFollower(Path(name, 1, PathFollowerTests.Mode(PathMovementMode.Run), new PathPoint(P.MoveToPoint, Point: to)),
            world.Data.Objects.Flags);
        c.Brain = new DelegateBrain((_, self) => new CombatIntent(follower.Step(world, self)));
        return follower;
    }

    private static Fighter Of(LevelWorld world, string name) => world.Characters.Find(BslValue.Of(name))!.Fighter;

    private static int RunUntil(LevelWorld world, Func<bool> done, int limit = 3000)
    {
        for (int i = 0; i < limit; i++)
        {
            if (done()) return i;
            world.Step();
        }
        throw new Xunit.Sdk.XunitException($"condition not reached in {limit} ticks");
    }

    private static float Flat(Fighter f, Vector3 point) => Vector2.Distance(f.Ground, new Vector2(point.X, point.Z));

    [Fact]
    public void A_standing_character_on_the_segment_is_side_stepped()
    {
        var goal = new Vector3(110, 0, 20);
        var world = NavWorlds.World(Hall(), Away, new[] { Placement(2, "walker", new Vector3(8, 0, 20)), Placement(3, "pal", Away + new Vector3(10, 0, 0)) });
        world.Scripts.Execute("ai2_passive pal 1");
        var walker = Of(world, "walker");
        var pal = Of(world, "pal");
        var follower = Send(world, "walker", goal);
        for (int i = 0; i < 5; i++) world.Step();
        pal.Controller.Teleport(new Vector3(60, 0, 20));   // on the planned straight line, after the plan: not in its grid search
        float closest = float.PositiveInfinity;
        RunUntil(world, () =>
        {
            closest = MathF.Min(closest, Vector2.Distance(walker.Ground, pal.Ground));
            Assert.NotEqual(NavMoveState.Yielding, follower.Nav!.State);
            return follower.Finished;
        }, 900);
        Assert.InRange(closest, 2 * walker.Controller.Shape.Radius, 9);   // round it, at about the side-step's distance
        Assert.InRange(Flat(walker, goal), 0, PathFollower.ArriveDistance + 2);
        Assert.InRange(Vector2.Distance(pal.Ground, new Vector2(60, 20)), 0, 1);   // not pushed aside
    }

    private static (LevelWorld World, PathFollower A, PathFollower B) HeadOn()
    {
        var world = NavWorlds.World(Doorway(), Away, new[]
        {
            Placement(2, "a", new Vector3(8, 0, 20)), Placement(3, "b", new Vector3(88, 0, 20)),
        });
        return (world, Send(world, "a", new Vector3(88, 0, 20)), Send(world, "b", new Vector3(8, 0, 20)));
    }

    [Fact]
    public void Two_ais_meeting_head_on_in_a_doorway_pass_within_60_ticks()
    {
        var (world, a, b) = HeadOn();
        var (fa, fb) = (Of(world, "a"), Of(world, "b"));
        Assert.True(fa.Id < fb.Id);
        int met = -1, passed = -1;
        bool yielded = false;
        RunUntil(world, () =>
        {
            float gap = fb.Position.X - fa.Position.X;
            if (met < 0 && gap < AvoidMeet) met = world.Tick;
            if (passed < 0 && gap < 0) passed = world.Tick;
            yielded |= b.Nav?.YieldingTo == fa;
            Assert.Null(a.Nav?.YieldingTo);   // the lower id never yields
            return a.Finished && b.Finished;
        }, 1500);
        Assert.InRange(passed - met, 0, NavMover.YieldTicks);
        Assert.True(yielded, "the higher id yields");
        // Both arrive (a run's stop slides up to about 10 units on).
        Assert.InRange(Flat(fa, new Vector3(88, 0, 20)), 0, 12);
        Assert.InRange(Flat(fb, new Vector3(8, 0, 20)), 0, 12);
    }

    /// <summary>When the two are this far apart along x, they have met (the look-ahead and both radii).</summary>
    private const float AvoidMeet = NavMover.AvoidLookahead;

    [Fact]
    public void A_blocked_corridor_replans_with_the_blocker_stamped()
    {
        // Two lanes (z 0..8 and z 20..28) round a wall ringed by near-wall cells; a friend steps into the first lane after the
        // walker planned its way along it.
        var nav = NavWorlds.FromMap(4,
            "..................",
            "..................",
            "..,,,,,,,,,,,,,,..",
            "..,############,..",
            "..,############,..",
            "..,,,,,,,,,,,,,,..",
            "..................",
            "..................");
        var goal = new Vector3(68, 0, 2);
        var world = NavWorlds.World(nav, Away, new[] { Placement(2, "walker", new Vector3(4, 0, 2)), Placement(3, "pal", Away + new Vector3(10, 0, 0)) });
        world.Scripts.Execute("ai2_passive pal 1");
        var walker = Of(world, "walker");
        var pal = Of(world, "pal");
        var follower = Send(world, "walker", goal);
        for (int i = 0; i < 5; i++) world.Step();
        pal.Controller.Teleport(new Vector3(36, 0, 4));   // across the lane: its stamp covers all three rows
        bool yielded = false, lower = false;
        int plans = 0;
        RunUntil(world, () =>
        {
            if (follower.Nav is { } m && !follower.Finished)
            {
                yielded |= m.YieldingTo == pal;
                plans = Math.Max(plans, m.Plans);
            }
            lower |= walker.Position.Z > 20;
            return follower.Finished;
        }, 1500);
        Assert.True(yielded);
        Assert.Equal(2, plans);
        Assert.True(lower, "round by the other lane");
        Assert.InRange(Flat(walker, goal), 0, PathFollower.ArriveDistance + 2);
    }

    [Fact]
    public void The_combat_or_pursuit_target_is_not_avoided()
    {
        var world = NavWorlds.World(Hall(), Away, new[] { Placement(2, "walker", new Vector3(8, 0, 20)), Placement(3, "target", new Vector3(60, 0, 20), CharacterTeam.Syndicate) });
        world.Scripts.Execute("ai2_passive target 1");
        var walker = world.Characters.Find(BslValue.Of("walker"))!;
        var target = Of(world, "target");
        var mover = new NavMover(world, walker.Fighter) { Ignore = target };
        var goal = new Vector3(110, 0, 20);
        walker.Brain = new DelegateBrain((_, _) => new CombatIntent(mover.Step(goal, 4, false, false)));
        float closest = float.PositiveInfinity;
        for (int i = 0; i < 200; i++)
        {
            world.Step();
            closest = MathF.Min(closest, Vector2.Distance(walker.Fighter.Ground, target.Ground));
            Assert.NotEqual(NavMoveState.Yielding, mover.State);
        }
        Assert.True(closest < 2 * walker.Fighter.Controller.Shape.Radius + 0.5f, $"{closest}: it closes in, as a fight does");
    }

    [Fact]
    public void Avoidance_is_deterministic()
    {
        var (one, _, _) = HeadOn();
        var (two, _, _) = HeadOn();
        for (int i = 0; i < 600; i++)
        {
            one.Step();
            two.Step();
            Assert.Equal(one.StateHash(), two.StateHash());
        }
    }
}
