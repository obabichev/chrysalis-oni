using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// Play-through 5, level 14's end: "I can't get through because the door is locked. A soldier ran out of it first; he's
/// dead, but the door is still locked." <c>Sec_Ambush_1</c> unlocks door 36 and spawns two ambushers behind it
/// (<c>Sec_Ambush_BOS_1</c>, <c>Sec_Ambush_BOL_1</c>); the first of them to enter <c>trigger_volume_08_copy</c> (team mask
/// TCTF: theirs) runs <c>closethedoor</c>, which locks door 36 again while it is open; the door unlocks when both have
/// died (<c>nextwave_1</c>/<c>_2</c>, <c>ambush_counter</c> 2). Our planner refused a locked door even while it stood open,
/// so the second ambusher, still behind it, found no route to her ("nopath Sec_Ambush_BOL_1 pursuit" in the user's log),
/// stayed there when it shut, and never died: the door stayed locked. An open door lets a route through (R-OpenDoorLets).
/// </summary>
public class AmbushDoorRealDataTests(ITestOutputHelper output)
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_door_locked_while_open_still_lets_the_second_ambusher_route_through_until_it_shuts()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 14, Armory.Load(data));
            var floor = BoxCollisionWorld.Flat(72);
            var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { AutoDismissModals = true });
            world.Start();
            for (int i = 0; i < 3000 && (world.Tick < 100 || world.Cutscene.InCutscene); i++) world.Step();
            var her = world.Player!;
            her.Invincible = true;
            her.Controller.Teleport(new Vector3(250, 72, -415));
            Assert.True(world.Scripts.Execute("Sec_Ambush_1").Ok);
            var bol = world.Characters.Find(BslValue.Of("Sec_Ambush_BOL_1"))!.Fighter;
            var door = world.Doors.All.Single(d => d.Door.Object.DoorId == 36);
            for (int i = 0; i < 300 && door.Phase != DoorPhase.Open; i++) world.Step();
            Assert.Equal(DoorPhase.Open, door.Phase);
            Assert.True(world.Scripts.Execute("closethedoor").Ok);
            Assert.True(door.Locked);
            world.Step();
            var open = world.Nav.PathDistance(bol.Position, her.Position, 5000, bol);
            output.WriteLine($"{set}: door 36 open and locked, his route to her {open}");
            Assert.NotNull(open);
            for (int i = 0; i < 600 && door.Phase != DoorPhase.Closed; i++) world.Step();
            Assert.Equal(DoorPhase.Closed, door.Phase);
            if (Vector3.Distance(bol.Position, new Vector3(434, 72, -393)) < 20)
                Assert.Null(world.Nav.PathDistance(bol.Position, her.Position, 5000, bol));   // shut and locked: no way through
        }
    }
}
