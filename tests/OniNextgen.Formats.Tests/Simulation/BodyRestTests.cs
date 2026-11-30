using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Tests.Saves.State;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// R-BodyRest: a dead body that has lain still on the floor for <see cref="Fighter.RestTicks"/> ticks stops its physics, and wakes when
/// disturbed (a knockback, its floor switched away); a skipped scene with resting bodies ends as the played one; a save keeps the rest.
/// </summary>
public class BodyRestTests
{
    private static readonly PieceKey Floor = new(PieceKind.Group, 50);

    /// <summary>
    /// The player on a static floor; <c>thug</c> at (0, 0, 50) on a switchable floor piece (group 50), killed by <c>main</c> at once,
    /// then <paramref name="main"/>. Started and stepped once.
    /// </summary>
    private static (LevelWorld World, Fighter Thug) World(string main = "")
    {
        var world = NewWorld(main);
        world.Start();
        world.Step();
        return (world, Thug(world));
    }

    private static LevelWorld NewWorld(string main = "")
    {
        var collision = new BoxCollisionWorld().Add(new Vector3(-60, -10, -60), new Vector3(60, 0, 20))
            .AddPiece(Floor, new Box(new Vector3(-60, -10, 20), new Vector3(60, 0, 100)));
        var faces = new[] { new Vector3(-60, 0, 20), new Vector3(60, 0, 20), new Vector3(0, 0, 100) }.Select(OniSpace.ToEngine).ToArray();
        var data = LevelWorlds.Data(new[] { $"func void main(void)\n{{\nai2_spawn thug\nchr_set_health thug 0\n{main}\n}}" },
            placements: new[] { LevelWorlds.Player(), SpawnTests.Placement(2, "thug") },
            pieces: new LevelPieces(new[] { new LevelPiece(Floor, new[] { 0 }, 50, true) }),
            collision: LevelCollision.Empty with { Pieces = new Dictionary<PieceKey, PieceFaces> { [Floor] = new(faces, new string?[1]) } });
        return LevelWorlds.World(data, collision: collision);
    }

    private static Fighter Thug(LevelWorld world) => world.Characters.Find(BslValue.Of("thug"), includeDead: true)!.Fighter;

    /// <summary>Steps until the body rests (at most 1,000 ticks); returns the ticks.</summary>
    private static int UntilResting(LevelWorld world, Fighter body)
    {
        int ticks = 0;
        while (!body.Resting && ticks < 1000)
        {
            world.Step();
            ticks++;
        }
        Assert.True(body.Resting, "the body never came to rest");
        return ticks;
    }

    [Fact]
    public void A_body_lying_still_for_120_ticks_stops_its_physics()
    {
        var (world, thug) = World();
        Assert.False(thug.Alive);
        Vector3 lay = default;
        int stillSince = -1;
        while (!thug.Resting && world.Tick < 1000)
        {
            world.Step();
            if (thug.Position != lay || !thug.Controller.OnFloor) (lay, stillSince) = (thug.Position, world.Tick);
        }
        Assert.True(thug.Resting);
        Assert.InRange(world.Tick - stillSince, Fighter.RestTicks - 1, Fighter.RestTicks + 1);   // it lay still for 120 ticks first
        var (tick, frame) = (thug.Controller.Tick, thug.Controller.Frame);
        for (int i = 0; i < 200; i++) world.Step();
        Assert.True(thug.Resting);
        Assert.Equal((tick, frame, lay), (thug.Controller.Tick, thug.Controller.Frame, thug.Position));   // its controller no longer steps
    }

    [Fact]
    public void A_knockback_wakes_a_resting_body()
    {
        var (world, thug) = World();
        UntilResting(world, thug);
        var lay = thug.Position;
        thug.Knock(new Vector2(1, 0), 10);
        world.Step();
        world.Step();
        Assert.False(thug.Resting);
        Assert.True(thug.Position.X > lay.X, "the knockback moves it");
        UntilResting(world, thug);   // and it comes to rest again
    }

    [Fact]
    public void A_resting_body_falls_when_its_floor_goes_away()
    {
        var (world, thug) = World();
        UntilResting(world, thug);
        float y = thug.Position.Y;
        world.Scripts.Execute("env_show 50 0");   // the piece under it hides: no collision
        Assert.False(thug.Resting);
        for (int i = 0; i < 30; i++) world.Step();
        Assert.True(thug.Position.Y < y - 5, $"it falls (y {thug.Position.Y})");
    }

    [Fact]
    public void A_script_that_moves_a_resting_body_wakes_it_and_one_that_does_not_move_it_does_not()
    {
        var (world, thug) = World();
        UntilResting(world, thug);
        thug.Controller.Teleport(thug.Position + new Vector3(0, 0, 0));   // no change: still resting next tick
        world.Step();
        Assert.True(thug.Resting);
        thug.Controller.Teleport(thug.Position + new Vector3(3, 0, 0));   // a script moves it: it wakes
        world.Step();
        Assert.False(thug.Resting);
    }

    private const string Scene = "sleep 10\nbegin_cutscene\nsleep 600\nend_cutscene";

    [Fact]
    public void A_skipped_scene_with_a_resting_body_ends_as_the_played_one()
    {
        var (played, _) = World(Scene);
        for (int i = 0; i < 700; i++) played.Step();

        var (skipped, _) = World(Scene);
        while (!skipped.Cutscene.CanSkip) skipped.Step();
        skipped.Step();
        Assert.True(skipped.Cutscene.RequestSkip());
        skipped.RunSkip(() => true);
        while (skipped.Tick < played.Tick) skipped.Step();

        Assert.True(Thug(played).Resting);
        Assert.Equal(played.StateHash(), skipped.StateHash());
    }

    [Fact]
    public void A_save_keeps_the_rest_and_the_restored_body_wakes_alike()
    {
        var (world, thug) = World();
        UntilResting(world, thug);
        var twin = TwinRun.CheckNow(world, () => NewWorld(), ticks: 30);
        Assert.True(Thug(twin).Resting);
        Thug(twin).Knock(new Vector2(0, 1), 8);
        thug.Knock(new Vector2(0, 1), 8);
        for (int i = 0; i < 20; i++)
        {
            world.Step();
            twin.Step();
        }
        Assert.Equal(world.StateHash(), twin.StateHash());
    }
}
