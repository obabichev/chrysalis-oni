using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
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
            if (door.Phase == DoorPhase.Closed && bol.Alive && bol.Position.X > 403)
                Assert.Null(world.Nav.PathDistance(bol.Position, her.Position, 5000, bol));   // shut and locked: no way through
            // (R-LockedDoorKeepsFight: it shuts on him only once he no longer fights or pursues her.)
        }
    }

    /// <summary>
    /// Level 14 from save point 4 on a floor shaped like the ambush's way: room 74 behind door 36 at 72, the ramp of room 67 down
    /// to the corridor at 12 in 1-unit steps, door 36's frame as two walls and the door as its piece. She cannot be hurt; she
    /// steps into Ambush_Trigger_1, which runs Sec_Ambush_1, and then stands at <paramref name="waits"/>.
    /// </summary>
    private static (LevelWorld World, DoorState Door, Fighter[] Ambushers) Ambush(LevelData level, Vector3 waits)
    {
        var world36 = level.Objects.Doors.Single(d => d.Object.DoorId == 36);
        var floor = new BoxCollisionWorld()
            .Add(new Vector3(400, 62, -1000), new Vector3(1000, 72, 0))      // room 74's floor behind the door
            .Add(new Vector3(-400, 2, -1000), new Vector3(100, 12, 0));      // the corridor at the ramp's foot
        for (int x = 100; x < 400; x += 5)                                   // room 67, the ramp: 1-unit steps down to the west
            floor.Add(new Vector3(x, 2, -1000), new Vector3(x + 5, 12 + (x + 5 - 100) / 5, 0));
        floor
            .Add(new Vector3(401, 72, -400), new Vector3(405, 140, -291))     // the frame's wall north of the doorway
            .Add(new Vector3(401, 72, -539), new Vector3(405, 140, -430))     // and south of it
            .AddPiece(new PieceKey(PieceKind.Door, (int)world36.Object.ObjectId), new Box(new Vector3(402.6f, 72, -430), new Vector3(403.4f, 105, -400)));
        var world = new LevelWorld(level, floor, floor, new LevelWorldOptions { AutoDismissModals = true, SavePoint = 4 });
        world.Start();
        var her = world.Player!;
        her.Invincible = true;
        her.Controller.Teleport(new Vector3(0, 12, -415));
        for (int i = 0; i < 600 && (world.Tick < 30 || world.Cutscene.InCutscene); i++) world.Step();
        her.Controller.Teleport(new Vector3(-70, 12, -415));   // in Ambush_Trigger_1: it runs Sec_Ambush_1
        for (int i = 0; i < 10 && world.Characters.Find(BslValue.Of("Sec_Ambush_BOL_1")) is null; i++) world.Step();
        if (waits != her.Position) her.Controller.Teleport(waits);
        var door = world.Doors.All.Single(d => d.Id == 36);
        var ambushers = new[] { "Sec_Ambush_BOS_1", "Sec_Ambush_BOL_1" }.Select(n => world.Characters.Find(BslValue.Of(n))!.Fighter).ToArray();
        return (world, door, ambushers);
    }

    /// <summary>
    /// Play-through 5, again: "The second enemy doesn't come out ... he is pushing into the wall from the inside." The second
    /// ambusher, Sec_Ambush_BOL_1, spawns 23 units north of door 36's 30-unit doorway and closes in on her by a route with his gun
    /// up (beyond its range). His body faced her, nearly due west, so the run forward took him straight west and the route's
    /// southward part was dropped (R-CloseInFacing): he ran into the wall beside the doorway, slid along it, and the door the first
    /// one had locked shut in front of him. She waits far down the ramp, in the trigger. Both must come out, and the door shuts
    /// behind them.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Both_ambushers_come_out_of_door_36_before_it_shuts_locked()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 14, Armory.Load(data));
            var (world, door, ambushers) = Ambush(level, new Vector3(-70, 12, -415));
            int errors = world.Brains.PathErrors.Count, walls = world.Brains.WallRuns.Count;
            var against = new int[ambushers.Length];
            float? atFrame = null;   // his z where he comes up to the frame (x 409.5: 4.5 from its east face)
            for (int i = 0; i < 900 && !(door.Locked && door.Phase == DoorPhase.Closed); i++)
            {
                world.Step();
                for (int k = 0; k < ambushers.Length; k++)
                    if (ambushers[k].Controller.LastMove.HitWall && Math.Abs(ambushers[k].Position.X - 403) < 12) against[k]++;
                if (atFrame is null && ambushers[1].Position.X < 409.5f) atFrame = ambushers[1].Position.Z;
            }
            output.WriteLine($"{set}: door 36 {door.Phase} locked {door.Locked} at tick {world.Tick}; " +
                             string.Join(", ", ambushers.Select(f => $"{world.NameOf(f)} at {f.Position.X:0},{f.Position.Z:0}")) +
                             $"; ticks against the frame {string.Join("/", against)}, BOL_1 at the frame at z {atFrame:0.0}; {string.Join(" ", world.Brains.PathErrors.Skip(errors).Concat(world.Brains.WallRuns.Skip(walls)))}");
            Assert.True(door.Locked && door.Phase == DoorPhase.Closed, "door 36 shut locked behind them");
            foreach (var f in ambushers) Assert.True(f.Position.X < 395, $"{world.NameOf(f)} still behind door 36 at {f.Position}");
            Assert.DoesNotContain(world.Brains.WallRuns.Skip(walls), l => l.Contains("Sec_Ambush"));
            Assert.True(atFrame < -398, $"Sec_Ambush_BOL_1 came up to the frame at z {atFrame}, north of the doorway (z -400 to -430)");
            Assert.All(against, n => Assert.True(n < 30, $"{n} ticks pushing into the door frame"));   // a graze of the frame's corner, not a wall run (130+)
        }
    }

    /// <summary>
    /// The same ambush with her up the ramp, 100 units from the door: the second ambusher has her in range and in sight through
    /// the open doorway, so he stands inside and fires; the first runs into trigger_volume_08_copy, closethedoor locks door 36,
    /// and once its hold was over it shut on him (measured in the game: he stayed behind it, the level blocked). A locked door
    /// that stands open does not shut on a fight through it (R-LockedDoorKeepsFight): he is never shut in alive, and the door
    /// shuts once nobody fights her from behind it.
    /// </summary>
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Door_36_does_not_shut_locked_on_an_ambusher_still_fighting_her_from_behind_it()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 14, Armory.Load(data));
            var (world, door, ambushers) = Ambush(level, new Vector3(300, 53, -415));
            var bol = ambushers[1];
            int lockedAt = -1, shutOnHim = -1;
            for (int i = 0; i < 2400; i++)
            {
                world.Step();
                if (lockedAt < 0 && door.Locked) lockedAt = world.Tick;
                if (shutOnHim < 0 && door.Locked && door.Phase == DoorPhase.Closed && bol.Alive && bol.Position.X > 403) shutOnHim = world.Tick;
            }
            output.WriteLine($"{set}: locked at {lockedAt}, door {door.Phase}, shut on him at {shutOnHim}; " +
                             string.Join(", ", ambushers.Select(f => $"{world.NameOf(f)} at {f.Position.X:0},{f.Position.Z:0} {CharacterLabel.Activity(world, f)}")));
            Assert.True(lockedAt >= 0, "closethedoor ran");
            Assert.Equal(-1, shutOnHim);
        }
    }
}
