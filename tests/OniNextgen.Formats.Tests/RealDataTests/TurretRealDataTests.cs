using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>Level 2's turrets on the real data, both sets (level-objects.md §7.2).</summary>
public class TurretRealDataTests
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

            world.RunEvents(new[] { new Formats.Templates.ObjectEvent(Formats.Templates.ObjectEventType.ActivateTurret, null, 1) }, her, "test");
            Assert.True(turret.Active);
            for (int i = 0; i < 30; i++) world.Step();
            Assert.Null(turret.Target);
            for (int i = 0; i < turret.Class!.Timeout; i++) world.Step();
            Assert.False(turret.Active);
            Assert.Equal(0, turret.ShotsFired);
        }
    }
}
