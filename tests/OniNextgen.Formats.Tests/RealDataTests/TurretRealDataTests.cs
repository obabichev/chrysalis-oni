using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>Level 2's turrets on the real data, both sets (level-objects.md §7.2).</summary>
public class TurretRealDataTests(ITestOutputHelper output)
{
    /// <summary>Level 2 on a flat floor just under its turrets at the laser rooms (Y 68 and 74), so her pelvis is in their arc.</summary>
    private const float Floor = 48;

    private static IEnumerable<LevelWorld> Worlds(int number)
    {
        foreach (var (_, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, number, Armory.Load(data));
            var collision = BoxCollisionWorld.Flat(Floor);
            var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { Scripts = false });
            world.Start();
            yield return world;
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_2_classes_read_as_the_data_has_them()
    {
        foreach (var world in Worlds(2))
        {
            var turrets = world.Turrets.All;
            Assert.Equal(7, turrets.Count);
            Assert.All(turrets, t => Assert.NotNull(t.Class));
            Assert.Equal(3, turrets.Count(t => t.Active));
            var sap = turrets.First(t => t.Id == 3).Class!;
            Assert.Equal("sap_turret_wall", sap.Name);
            Assert.Equal(("w2_sap_e01", 5, 0), (sap.Slots[0].ClassName, sap.Slots[0].ShotDelay, sap.Slots[0].Owner));
            Assert.Equal(-1, sap.Slots[1].Owner);
            Assert.Equal(900, sap.Timeout);
            Assert.Equal(1.22173f, sap.MaxAzimuth, 4);
            Assert.Equal(-0.7854f, sap.MinElevation, 4);
            Assert.Equal(0.01454f, sap.HorizontalSpeed, 4);
            Assert.Equal("turret_active", sap.ActiveSound);
            Assert.NotNull(sap.Arm);
            Assert.NotNull(sap.Barrel);
            // The shot slot's +Y is the barrel's +Z, as an ONWC shot slot's is the firing direction.
            Assert.True(sap.Slots[0].Transform.M23 > 0.99f);
            Assert.NotNull(world.Combat.Particles.Library.Find("w2_sap_e01"));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_level_2_turret_notices_konoko_fires_and_stops_when_deactivated()
    {
        foreach (var world in Worlds(2))
        {
            var turret = world.Turrets.All.First(t => t.Id == 3);
            var her = world.Player!;
            her.Invincible = true;
            var ahead = Vector3.Transform(new Vector3(30, 0, 100), turret.Transform);
            her.Controller.Teleport(ahead with { Y = Floor });
            Assert.True(turret.Active);

            for (int i = 0; i < 300 && turret.ShotsFired < 3; i++) world.Step();
            Assert.Same(her, turret.Target);
            Assert.True(turret.ShotsFired >= 3, $"fired {turret.ShotsFired}");
            Assert.NotEqual(0, turret.Azimuth);

            world.Scripts.Execute("turret_deactivate 3");
            int fired = turret.ShotsFired;
            for (int i = 0; i < 120; i++) world.Step();
            Assert.False(turret.Active);
            Assert.Null(turret.Target);
            Assert.Equal(fired, turret.ShotsFired);
            Assert.Equal(0, turret.Azimuth);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Behind_its_limits_it_sees_nobody_and_the_laser_event_times_out()
    {
        foreach (var world in Worlds(2))
        {
            var turret = world.Turrets.All.First(t => t.Id == 1);
            var her = world.Player!;
            her.Invincible = true;
            her.Controller.Teleport(Vector3.Transform(new Vector3(0, 0, -100), turret.Transform) with { Y = Floor });
            Assert.False(turret.Active);
            for (int i = 0; i < 30; i++) world.Step();
            Assert.Equal(0, turret.ShotsFired);

            int byOne = world.Turrets.All.Where(t => t.Id == 1).Sum(t => t.ShotsFired);
            world.RunEvents(new[] { new Formats.Templates.ObjectEvent(Formats.Templates.ObjectEventType.ActivateTurret, null, 1) }, her, "test");
            Assert.True(turret.Active);
            for (int i = 0; i < 30; i++) world.Step();
            Assert.Null(turret.Target);
            for (int i = 0; i < turret.Class!.Timeout; i++) world.Step();
            Assert.False(turret.Active);
            Assert.Equal(0, turret.ShotsFired);
        }
    }

    /// <summary>
    /// Play-through 5, level 14: "right after the cutscene, in the room with lasers, the guns start shooting me at once,
    /// before I move". Her start (k4_A) is in sight of the InitialActive mercury bow turrets 1 and 4, which aim at her team
    /// (RogueKonoko); the intro keeps her there for some 1100 ticks, then moves her through the security room and ends
    /// with her at the room's door, in front of turret 1. The room's lasers (TRIG 1, 4) set those turrets off
    /// (ActivateTurret), so they are meant to be off until she breaks a beam: R-TurretCutscene (a cutscene's turrets see
    /// nobody) and R-TurretTimeout (an InitialActive turret's timeout runs from the level's start) leave them off.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_14s_start_room_turrets_hold_through_the_intro_and_stay_off_until_a_laser_sets_them_off()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 14, Armory.Load(data));
            // The ledge she crouches on in the intro (138.97) and the floor of the rooms below it (72).
            var floor = new BoxCollisionWorld()
                .Add(new Vector3(-40, 130, -458), new Vector3(15, 138.97287f, -440))
                .Add(new Vector3(-3000, 60, -3000), new Vector3(3000, 72, 3000));
            var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { AutoDismissModals = true });
            world.Start();
            var her = world.Player!;
            int Hits() => world.Combat.Shots.Count(s => s.Victim == her);
            int during = 0, after = 0;
            for (int i = 0; i < 4000 && (world.Tick < 100 || world.Cutscene.InCutscene); i++)
            {
                world.Step();
                during += Hits();
            }
            Assert.False(world.Cutscene.InCutscene);
            int end = world.Tick;
            var start = world.Turrets.All.Where(t => t.Id is 1 or 4).ToList();
            output.WriteLine($"{set}: the intro ends at tick {end}, she is at {her.Position}; {during} hits on her during it; " +
                             $"turrets 1, 4 on: {start.Count(t => t.Active)} of {start.Count}");
            Assert.Equal(0, during);
            Assert.All(start, t => Assert.False(t.Active, $"{set}: turret {t.Id} at {t.Transform.Translation} is on when she gets control"));

            int fired = world.Turrets.All.Sum(t => t.ShotsFired);
            for (int i = 0; i < 600; i++)
            {
                world.Step();
                after += Hits();
            }
            Assert.Equal(0, after);
            Assert.Equal(fired, world.Turrets.All.Sum(t => t.ShotsFired));

            // A broken laser of the room (TRIG 1's event) sets turret 1 off, and it fires at her where the intro left her.
            int byOne = world.Turrets.All.Where(t => t.Id == 1).Sum(t => t.ShotsFired);
            world.RunEvents(new[] { new Formats.Templates.ObjectEvent(Formats.Templates.ObjectEventType.ActivateTurret, null, 1) }, her, "test");
            her.Invincible = true;
            for (int i = 0; i < 300 && world.Turrets.All.Where(t => t.Id == 1).Sum(t => t.ShotsFired) == byOne; i++) world.Step();
            Assert.True(world.Turrets.All.Where(t => t.Id == 1).Sum(t => t.ShotsFired) > byOne, $"{set}: turret 1 did not fire once set off");
        }
    }
}
