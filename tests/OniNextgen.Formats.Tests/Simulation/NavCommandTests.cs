using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.PathFollowerTests;
using P = OniNextgen.Formats.Templates.PathPointType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// The script users of navigation (ruling "<c>ai2_movetoflag</c>", "Path errors"; ai.md §3.1 [L]): <c>ai2_movetoflag</c>
/// for AIs and, under <c>ai2_takecontrol</c>, for the player; the patrol's 4-error skip.
/// </summary>
public class NavCommandTests
{
    /// <summary>Where the player waits: outside every room, far from everything.</summary>
    private static readonly Vector3 Away = new(-400, 0, -400);

    /// <summary>
    /// Two rooms, 4-unit cells: room 0 (x 0..44) and room 1 (x 52..96), a wall at x 48 (z −2..30, ringed by near-wall
    /// cells) and a ghost doorway below it at z 30..42: the straight line from (8, 8) to (88, 8) runs into the wall.
    /// </summary>
    private static LevelNavigation WallAndGap() => NavWorlds.FromMap(4,
        "...........,=,...........",
        "...........,=,...........",
        "...........,=,...........",
        "...........,=,...........",
        "...........,=,...........",
        "...........,=,...........",
        "...........,=,...........",
        "...........,=,...........",
        "............|............",
        "............|............",
        "............|............");

    /// <summary>Flag 1 in room 1 at (88, 0, 8) facing 90°; flag 2 in room 0 at (16, 0, 8).</summary>
    private static readonly FlagObject[] Flags = { Flag(1, 88, 8, facing: 90), Flag(2, 16, 8) };

    /// <summary>
    /// The walker (team TCTF, no CHAR scripts but <paramref name="scripts"/>) at (8, 0, 8) in room 0; its job, when
    /// <paramref name="job"/> is given, is that path (patrol id 5).
    /// </summary>
    private static (LevelWorld World, ScriptedBrain Brain) World(PatrolPath? job = null, Vector3? player = null,
        CharacterScripts? scripts = null, string main = "", LevelNavigation? nav = null)
    {
        var walker = SpawnTests.Placement(2, "walker", team: CharacterTeam.TCTF) with
        {
            Position = new Vector3(8, 0, 8), Scripts = scripts ?? CharacterScripts.None,
            Job = job is null ? CharacterJob.None : CharacterJob.Patrol, PatrolId = job?.PatrolId ?? 0,
        };
        var world = NavWorlds.World(nav ?? WallAndGap(), player ?? Away, new[] { walker }, flags: Flags,
            characters: Paths(job is null ? Array.Empty<PatrolPath>() : new[] { job }), main: main);
        return (world, AiWorlds.Brain(world, "walker"));
    }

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
    public void Ai2_movetoflag_routes_an_ai_to_the_flag_and_returns_it_to_its_job()
    {
        // Its job: walk to flag 2 and stand. Sent to flag 1 behind the wall, it goes round through the doorway, arrives,
        // and the job starts again from its first point.
        var (world, brain) = World(Path("post", 5, new PathPoint(P.MoveToFlag, Flag: 2)));
        var self = brain.Character.Fighter;
        RunUntil(world, () => brain.Current is null, 300);   // at flag 2 the job is done: it stands
        Assert.True(world.Scripts.Execute("ai2_movetoflag walker 1").Ok);
        world.Step();
        Assert.Equal(("movetoflag 1", "path movetoflag 1 #0"), (brain.Current!.Path.Name, brain.Activity));
        float deepest = 0;
        RunUntil(world, () =>
        {
            deepest = MathF.Max(deepest, self.Position.Z);
            return brain.Current?.Path.Name == "post";
        }, 900);
        Assert.InRange(Flat(self, Flags[0].Position), 0, PathFollower.ArriveDistance + 3);
        Assert.InRange(deepest, 28, 44);   // round through the doorway at z 30..42
        RunUntil(world, () => Flat(self, Flags[1].Position) < PathFollower.ArriveDistance + 3, 900);
        Assert.Equal((0, 0, 0), (world.Brains.PathErrors.Count, world.Brains.WallRuns.Count, world.Brains.Unsticks.Count));
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Ai2_movetoflag_with_setfacing_turns_to_the_flags_facing()
    {
        // [L] "setfacing": on arrival it turns to the flag's facing (90°: +X); without it it keeps the facing it arrived with.
        foreach (bool face in new[] { false, true })
        {
            var (world, brain) = World();
            var self = brain.Character.Fighter;
            Assert.True(world.Scripts.Execute(face ? "ai2_movetoflag walker 1 setfacing" : "ai2_movetoflag walker 1").Ok);
            world.Step();
            Assert.Equal(face ? P.MoveAndFaceFlag : P.MoveToFlag, brain.Current!.Path.Points[0].Type);
            RunUntil(world, () => brain.Current is null, 900);
            Assert.InRange(Flat(self, Flags[0].Position), 0, PathFollower.ArriveDistance + 3);
            if (face) Assert.Equal(MathF.PI / 2, self.Facing, 2);
        }
    }

    [Fact]
    public void Ai2_movetoflag_on_the_player_drives_her_only_under_takecontrol()
    {
        // [L] Without ai2_takecontrol 1 the order is refused (a console line); under it the player follows a route of
        // her own to the flag, and her controls do nothing meanwhile; on arrival the errand ends (the takeover stays).
        var (world, _) = World(player: new Vector3(8, 0, 20));
        var lines = new List<string>();
        world.Log.Output = lines.Add;
        var konoko = world.Player!;
        Assert.True(world.Scripts.Execute("ai2_movetoflag 0 1").Ok);
        Assert.Null(world.PlayerErrand);
        Assert.Contains(lines, l => l.Contains("ai2_takecontrol", StringComparison.Ordinal));
        for (int i = 0; i < 30; i++) world.Step();
        Assert.InRange(Flat(konoko, new Vector3(8, 0, 20)), 0, 1);

        Assert.True(world.Scripts.Execute("ai2_takecontrol 1").Ok);
        Assert.True(world.Scripts.Execute("ai2_movetoflag 0 1").Ok);
        Assert.NotNull(world.PlayerErrand);
        float deepest = 0;
        RunUntil(world, () =>
        {
            world.PlayerBrain.Input = new PlayerInput(1, 0, 0);   // pressed forward: ignored under the takeover
            deepest = MathF.Max(deepest, konoko.Position.Z);
            return world.PlayerErrand is null;
        }, 900);
        Assert.InRange(Flat(konoko, Flags[0].Position), 0, PathFollower.ArriveDistance + 3);
        Assert.InRange(deepest, 28, 44);
        Assert.Null(konoko.Driver);
        Assert.True(world.TakeControl);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Takecontrol_off_drops_the_player_errand()
    {
        var (world, _) = World(player: new Vector3(8, 0, 20));
        world.Scripts.Execute("ai2_takecontrol 1");
        world.Scripts.Execute("ai2_movetoflag 0 1");
        for (int i = 0; i < 20; i++) world.Step();
        var konoko = world.Player!;
        Assert.NotNull(konoko.Driver);
        Assert.True(world.Scripts.Execute("ai2_takecontrol 0").Ok);
        Assert.Null(world.PlayerErrand);
        Assert.Null(konoko.Driver);
        world.PlayerBrain.Input = new PlayerInput(0, 0, 0);
        for (int i = 0; i < 60; i++) world.Step();
        var at = konoko.Position;
        for (int i = 0; i < 30; i++) world.Step();
        Assert.InRange(Vector3.Distance(at, konoko.Position), 0, 0.5f);   // she stands: nothing drives her any more
    }

    [Fact]
    public void A_missing_flag_is_a_missing_object_warning()
    {
        var (world, brain) = World();
        Assert.True(world.Scripts.Execute("ai2_movetoflag walker 77").Ok);
        Assert.Equal((1, 0), (world.Log.MissingObjects.GetValueOrDefault("flag 77"), world.Log.Errors));
        Assert.Null(brain.Current);
        world.Scripts.Execute("ai2_takecontrol 1");
        Assert.True(world.Scripts.Execute("ai2_movetoflag 0 77").Ok);
        Assert.Null(world.PlayerErrand);
        Assert.True(world.Scripts.Execute("ai2_movetoflag nobody 1").Ok);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Four_path_errors_skip_a_patrol_point_with_a_nopath_line_and_no_nopath_script()
    {
        // Flag 1 lies in a room without a way in (the seam is all wall): four failed plans skip the point, logged once.
        // The CHAR's NoPath script ("lost", a function the level lacks) is never run: the original has the runner but
        // nothing ever asks for it [L].
        var island = NavWorlds.FromMap(4,
            "...........,=,...........",
            "...........,=,...........",
            "...........,=,...........",
            "...........,=,...........");
        var job = Path("patrol", 5, new PathPoint(P.MoveToFlag, Flag: 1), new PathPoint(P.MoveToFlag, Flag: 2));
        var (world, brain) = World(job, scripts: CharacterScripts.None with { NoPath = "lost" }, nav: island);
        RunUntil(world, () => brain.Current?.Index == 1, 600);
        Assert.Equal(new[] { "nopath walker patrol #0" }, world.Brains.PathErrors);
        Assert.DoesNotContain(world.Log.MissingObjects.Keys, k => k.Contains("lost", StringComparison.Ordinal));   // run, it would be missing
        Assert.Empty(world.Brains.Unsticks);
    }
}
