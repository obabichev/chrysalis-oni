using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using L = OniNextgen.Formats.Templates.LaserTriggerFlags;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Laser triggers (level-objects.md §7): the sweep, the beams, the player-only trip, the commands and event lists.</summary>
public class LaserTriggerTests
{
    private static readonly IBrain Idle = new DelegateBrain((_, _) => CombatIntent.None);

    /// <summary>A sweep of 41 frames moving the emitter from z 0 to z −40 (one unit per frame) in the trigger's frame.</summary>
    private static readonly ObjectAnimation Sweep = new(new ObanRecord("sweep", ObanFlags.None, Matrix4x4.Identity, Matrix4x4.Identity, 1, 41, 0,
        new[] { new ObanKey(Quaternion.Identity, Vector3.Zero, 0), new ObanKey(Quaternion.Identity, new Vector3(0, 0, -40), 40) }));

    /// <summary>
    /// Trigger <paramref name="id"/> at (−50, 0, 60): one emitter at height 10 shooting along +X, swept from z 60 to z 20 and
    /// back (ping-pong) at <paramref name="speed"/> frames per tick; its event list runs <c>tripped</c> and the given events.
    /// </summary>
    private static LevelLaserTrigger Laser(int id, L flags = L.InitiallyActive | L.PingPong, float speed = 0.5f, int emitters = 1,
        int timeOn = 0, int timeOff = 0, params ObjectEvent[] events) =>
        new(new LaserTriggerObject((uint)(7000 + id), new Vector3(-50, 0, 60), Vector3.Zero, "trigger_test", id, flags, 0xFFFF0000,
                0, speed, emitters, timeOn, timeOff, new[] { new ObjectEvent(ObjectEventType.Script, "tripped", 0) }.Concat(events).ToList()),
            new LaserTriggerClass("trigger_test", "", "", null, null, null, new Vector3(0, 10, 0), Vector3.UnitX, Sweep));

    private static (LevelWorld World, List<string> Log) World(params LevelLaserTrigger[] lasers)
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void tripped(string who) { dprint(who); }" },
            objects: LevelWorlds.Objects(lasers: lasers)));
        var log = new List<string>();
        world.DebugPrinted += log.Add;
        world.Start();
        return (world, log);
    }

    [Fact]
    public void A_ping_pong_beam_trips_once_each_time_it_crosses_the_player()
    {
        var (world, log) = World(Laser(1));
        var player = world.Player!;
        player.Controller.Push(new Vector2(0, 40), world.Combat.Level);   // she stands at z 40, under the sweep
        var lasers = world.System<LaserTriggers>();
        var trips = new List<int>();
        lasers.Tripped += _ => trips.Add(world.Tick);
        var laser = lasers.All[0];
        world.Step();
        var beam = Assert.Single(laser.Beams);
        Assert.Equal(new Vector3(-50, 10, 60), beam.From);   // frame 0.5 poses as frame 0
        Assert.Equal(new Vector3(450, 10, 60), beam.To);     // nothing in the way: 500 units
        Assert.Equal(0.5f, laser.Sweep);

        for (int i = 0; i < 160; i++) world.Step();
        // Forward over her (frame 18: the beam at z 42 touches her body), back over her on the return: two trips, one
        // name each; in between the beam lies on her for several ticks and fires nothing more.
        Assert.Equal(new[] { 37, 118 }, trips);
        Assert.Equal(new[] { "konoko", "konoko" }, log);
    }

    [Fact]
    public void An_ai_does_not_trip_a_laser_and_a_hidden_or_inactive_one_casts_nothing()
    {
        var (world, log) = World(Laser(1), Laser(2, L.PingPong));
        world.Player!.Controller.Push(new Vector2(-300, 0), world.Combat.Level);
        world.Combat.Spawn(CombatDriver.Konoko, new Vector3(0, 0, 40), 0, Idle, Teams.Syndicate);
        var lasers = world.System<LaserTriggers>();
        for (int i = 0; i < 200; i++) world.Step();
        Assert.Empty(log);
        Assert.Empty(lasers.All[1].Beams);   // not initially active

        world.Scripts.Execute("trig_hide 1");
        world.Step();
        Assert.Empty(lasers.All[0].Beams);
        world.Scripts.Execute("trig_show 1");
        world.Scripts.Execute("trig_activate 2");
        world.Step();
        Assert.Equal((1, 1), (lasers.All[0].Beams.Count, lasers.All[1].Beams.Count));
        world.Scripts.Execute("trig_deactivate 2");
        world.Step();
        Assert.Empty(lasers.All[1].Beams);
    }

    [Fact]
    public void A_wall_stops_the_beam_and_hides_her_behind_it()
    {
        var level = BoxCollisionWorld.Flat().Add(new Vector3(-20, 0, -100), new Vector3(-10, 50, 100));   // a wall across x −20…−10
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void tripped(string who) { dprint(who); }" },
            objects: LevelWorlds.Objects(lasers: new[] { Laser(1) })), collision: level);
        var log = new List<string>();
        world.DebugPrinted += log.Add;
        world.Start();
        world.Player!.Controller.Push(new Vector2(0, 40), level);
        for (int i = 0; i < 120; i++) world.Step();
        Assert.Empty(log);
        Assert.InRange(world.System<LaserTriggers>().All[0].Beams[0].To.X, -20.01f, -19.99f);
    }

    [Fact]
    public void Speed_reset_blinking_and_the_trigger_events_of_an_event_list()
    {
        var (world, _) = World(Laser(1, events: new ObjectEvent(ObjectEventType.ActivateTrigger, null, 2)),
            Laser(2, L.PingPong), Laser(3, timeOn: 3, timeOff: 2));
        var lasers = world.System<LaserTriggers>();
        world.Scripts.Execute("trig_speed 1 2.0");
        world.Step();
        Assert.Equal((1.0f, 1.0f), (lasers.All[0].Speed, lasers.All[0].Sweep));

        // The blink: on for 3 ticks, off for 2.
        var on = new List<bool>();
        for (int i = 0; i < 10; i++)
        {
            on.Add(lasers.All[2].Beams.Count > 0);
            world.Step();
        }
        // TimeOn 3 / TimeOff 2 [L]: a period ends one tick after its count runs out (the first on-period started counting at load).
        Assert.Equal(new[] { true, true, true, false, false, false, true, true, true, true }, on);

        world.Scripts.Execute("trig_reset 1");
        Assert.Equal((0.5f, 0f, false), (lasers.All[0].Speed, lasers.All[0].Sweep, lasers.All[0].Tripped));

        // Tripping laser 1 runs its event list: the script and ActivateTrigger 2.
        Assert.False(lasers.All[1].Active);
        world.Player!.Controller.Push(new Vector2(0, 60), world.Combat.Level);
        world.Step();
        Assert.True(lasers.All[0].Tripped);
        Assert.True(lasers.All[1].Active);
        world.Scripts.Execute("trig_activate 9");
        Assert.Equal(1, world.Log.MissingObjects["laser trigger 9"]);
    }

    [Fact]
    public void Emitters_spread_over_the_sweep_and_reverse_runs_backwards()
    {
        var (world, _) = World(Laser(1, L.InitiallyActive, emitters: 4), Laser(2, L.InitiallyActive | L.Reverse, speed: 1));
        var lasers = world.System<LaserTriggers>();
        Assert.Equal(new[] { 0f, 10.25f, 20.5f, 30.75f }, lasers.All[0].EmitterFrames);   // 41 frames / 4 emitters apart
        world.Step();
        Assert.Equal(40f, lasers.All[1].Sweep);   // 0 − 1 wraps to the last frame without ping-pong
        Assert.Equal(4, lasers.All[0].Beams.Count);
    }

    /// <summary>
    /// A skipped cutscene (40 ticks in, to its <c>end_cutscene</c>) over laser 1 sweeping across her, in the open or with a wall
    /// between them: the trips, their ticks and the world's state are the played ones, and while the skip runs the level is
    /// asked about a beam only on the ticks it may touch her (it is drawn by no one then).
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_skip_casts_only_the_beams_that_may_touch_her_and_trips_as_played(bool wall)
    {
        (LevelWorld World, BoxCollisionWorld Level, List<int> Trips) Run()
        {
            var level = BoxCollisionWorld.Flat();
            if (wall) level.Add(new Vector3(-20, 0, -100), new Vector3(-10, 50, 100));
            var world = LevelWorlds.World(LevelWorlds.Data(new[]
                {
                    "func void tripped(string who) { dprint(who); }",
                    "func void main(void)\n{\nsleep 5\nbegin_cutscene\nsleep 400\nend_cutscene\n}",
                },
                objects: LevelWorlds.Objects(lasers: new[] { Laser(1) })), collision: level);
            var trips = new List<int>();
            world.System<LaserTriggers>().Tripped += _ => trips.Add(world.Tick);
            world.Start();
            world.Player!.Controller.Push(new Vector2(0, 40), level);   // under the sweep
            return (world, level, trips);
        }

        var (played, _, playedTrips) = Run();
        while (!played.Cutscene.InCutscene) played.Step();
        while (played.Cutscene.InCutscene) played.Step();

        var (skipped, level, skippedTrips) = Run();
        while (skipped.Tick < 45) skipped.Step();
        Assert.True(skipped.Cutscene.RequestSkip());
        int before = level.ShotCasts;
        int ticks = skipped.RunSkip(() => true);
        int casts = level.ShotCasts - before;

        Assert.Equal("end_cutscene", skipped.Cutscene.SkipStoppedBy);
        Assert.Equal(played.Tick, skipped.Tick);
        Assert.Equal(playedTrips, skippedTrips);
        Assert.Equal(wall ? 0 : 5, skippedTrips.Count);
        Assert.Equal(played.StateHash(), skipped.StateHash());
        Assert.InRange(casts, 1, ticks / 4);   // the ticks the beam lies on or near her, not every tick
    }
}
