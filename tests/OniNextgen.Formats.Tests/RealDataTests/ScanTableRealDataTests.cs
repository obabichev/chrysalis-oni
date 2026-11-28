using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// Play-through 5, level 14's scan (<c>doscanscene</c>): "Konoko always stands, but she should be lying on the table".
/// The scanner's chair, arms and tubes (OBOA script ids 51–59, <c>object_Scan_chair01</c>…) are objects without physics
/// and without an animation of their own; the scene creates them (<c>obj_create 51 59</c>) and animates them
/// (<c>env_setanim 53 Scan_chair01</c>…): we created only physics-3 objects, so every <c>env_setanim</c> warned "no object"
/// and the chair never tilted. And her boxes <c>ScanKonBox01</c>/<c>02</c> are played with their rotation (no
/// <c>norotation</c>): the box lays her back 60° with the chair (its up turns to (−0.87, 0.5, 0)); we kept only its yaw,
/// so she stood upright through the scan.
/// </summary>
public class ScanTableRealDataTests(ITestOutputHelper output)
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_scanners_objects_exist_and_her_box_lays_her_back_on_the_chair()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 14, Armory.Load(data));
            var floor = BoxCollisionWorld.Flat(-100);
            var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { Scripts = false });
            world.Start();
            var her = world.Player!;
            int missing = world.Log.MissingObjects.Values.Sum();
            Assert.True(world.Scripts.Execute("obj_create 51 59").Ok);
            Assert.Equal(9, world.Scenery.InRange(51, 59).Count());
            Assert.True(world.Scripts.Execute("env_setanim 53 Scan_chair0101").Ok);
            Assert.Equal(missing, world.Log.MissingObjects.Values.Sum());
            Assert.Equal("Scan_chair0101", world.Scenery.InRange(53, 53).Single().Player?.Animation.Name);

            Assert.True(world.Scripts.Execute("chr_envanim 0 ScanKonBox02").Ok);
            for (int i = 0; i < 3; i++) world.Step();
            var tilt = world.Overrides.BodyRotation(her);
            Assert.NotNull(tilt);
            var up = Vector3.Transform(Vector3.UnitY, tilt!.Value);
            output.WriteLine($"{set}: her up under ScanKonBox02 {up}, facing {her.Facing}");
            Assert.True(Vector3.Distance(up, new Vector3(-0.87f, 0.5f, 0)) < 0.05f, $"{set}: up {up}");

            // norotation boxes keep her upright, facing 0 (playtest 1).
            Assert.True(world.Scripts.Execute("chr_envanim 0 ScanKonBox02 norotation").Ok);
            world.Step();
            Assert.Null(world.Overrides.BodyRotation(her));
        }
    }
}
