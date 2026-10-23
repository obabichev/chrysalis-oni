using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-DoorTiming, R-DoorPanels, R-DoorQuads, R-DoorClear (level-objects.md §2.6): the door cycle, locks, jams, the use key, the commands.</summary>
public class DoorTests
{
    private static readonly IBrain Idle = new DelegateBrain((_, _) => CombatIntent.None);

    /// <summary>
    /// The class animation: 101 frames, open at 50, the panel slides 30 units along x and back (not Local, so a panel
    /// at the identity moves by the key's translation).
    /// </summary>
    private static readonly ObjectAnimation Slide = new(new ObanRecord("slide", ObanFlags.None, Matrix4x4.Identity,
        Matrix4x4.Identity, 1, 101, 50, new[]
        {
            new ObanKey(Quaternion.Identity, Vector3.Zero, 0),
            new ObanKey(Quaternion.Identity, new Vector3(30, 0, 0), 50),
            new ObanKey(Quaternion.Identity, Vector3.Zero, 100),
        }));

    /// <summary>
    /// Door <paramref name="id"/> (object 7000 + id) at (x, 0, z) facing +Z, radius 30, its panel at (x, 15, z); its
    /// quads are a 20 × 30 wall across the doorway in the plane z (default 40).
    /// </summary>
    internal static LevelDoor Door(int id, DoorFlags flags = DoorFlags.InDoorFrame, float x = 0, bool animated = true, float z = 40)
    {
        var obj = new DoorObject((uint)(7000 + id), new Vector3(x, 0, z), Vector3.Zero, "test_door", id, 0, flags,
            new Vector3(x, 16.5f, z), 900, "", "", Array.Empty<ObjectEvent>());
        var panel = new SceneryObject(id, $"object_door_{id}", SceneryFlags.InUse, 0, id, 0, 65535,
            Matrix4x4.CreateTranslation(x, 15, z), Array.Empty<SceneryMesh>(), null, Array.Empty<EnvParticle>());
        return new LevelDoor(obj, new DoorClass("test_door", animated ? Slide : null, "door2_shrt", "door2_shrt", 0.5f), panel, null);
    }

    private static PieceKey Key(LevelDoor door) => new(PieceKind.Door, (int)door.Object.ObjectId);

    /// <summary>A level with the doors (their pieces as boxes and as collision triangles), started; scripts optional.</summary>
    internal static LevelWorld World(LevelWorldOptions? options = null, params LevelDoor[] doors)
    {
        var box = BoxCollisionWorld.Flat();
        var faces = new Dictionary<PieceKey, PieceFaces>();
        foreach (var d in doors)
        {
            float x = d.Object.Position.X, z = d.Object.Position.Z;
            box.AddPiece(Key(d), new Box(new Vector3(x - 10, 0, z - 0.5f), new Vector3(x + 10, 30, z + 0.5f)));
            var corners = new[] { new Vector3(x - 10, 0, z), new Vector3(x + 10, 0, z), new Vector3(x + 10, 30, z), new Vector3(x - 10, 30, z) };
            faces[Key(d)] = new PieceFaces(new[] { corners[0], corners[1], corners[2], corners[0], corners[2], corners[3] }
                .Select(c => c * OniSpace.Scale).ToArray(), new string?[2]);
        }
        var pieces = new LevelPieces(doors.Select((d, i) => new LevelPiece(Key(d), new[] { i }, null, true)));
        var data = LevelWorlds.Data(new[] { "func void main(void) { }" }, objects: LevelWorlds.Objects(doors: doors),
            pieces: pieces, collision: new LevelCollision(Array.Empty<Vector3>(), 0) { Pieces = faces });
        var world = LevelWorlds.World(data, options, box);
        world.Start();
        return world;
    }

    private static void MoveTo(LevelWorld world, Fighter f, Vector3 at) =>
        f.Controller.Push(new Vector2(at.X - f.Position.X, at.Z - f.Position.Z), world.Combat.Level);

    private static void Steps(LevelWorld world, int n)
    {
        for (int i = 0; i < n; i++) world.Step();
    }

    [Fact]
    public void A_door_opens_in_50_ticks_is_held_180_and_closes_in_50()
    {
        var door = Door(1);
        var world = World(null, door);
        var state = world.Doors.All.Single();
        var phases = new List<(int Tick, DoorPhase Phase)>();
        world.Doors.PhaseChanged += (_, p) => phases.Add((world.Tick, p));
        Assert.Equal((DoorPhase.Closed, PieceHide.None), (state.Phase, world.Pieces.Reasons(state.Piece)));
        Assert.True(world.Pieces.Solid(state.Piece));
        world.Step();
        Assert.Equal(DoorPhase.Closed, state.Phase);   // Konoko at the origin is 40 units away

        MoveTo(world, world.Player!, new Vector3(0, 0, 20));
        world.Step();   // tick 1: she is within 30 units
        Assert.Equal((DoorPhase.Opening, 0), (state.Phase, state.Frame));
        Assert.False(world.Pieces.Visible(state.Piece));
        Assert.True(world.Pieces.Solid(state.Piece));   // R-DoorBlock: the panel still fills the doorway
        Steps(world, 25);
        Assert.Equal(25, state.Frame);
        Assert.False(world.Pieces.Solid(state.Piece));
        Assert.Equal(15f, state.PanelPose.Translation.X, 3);   // R-DoorPanels: halfway out
        Assert.Null(state.SecondPanelPose);
        Steps(world, 25);
        Assert.Equal((DoorPhase.Open, 50, 0), (state.Phase, state.Frame, state.HeldTicks));

        MoveTo(world, world.Player!, new Vector3(0, 0, -40));
        Steps(world, 179);
        Assert.Equal((DoorPhase.Open, 179), (state.Phase, state.HeldTicks));
        world.Step();
        Assert.Equal((DoorPhase.Closing, 50), (state.Phase, state.Frame));
        Assert.False(world.Pieces.Solid(state.Piece));
        Steps(world, 49);
        Assert.Equal((DoorPhase.Closing, 99), (state.Phase, state.Frame));
        Assert.False(world.Pieces.Visible(state.Piece));
        Assert.True(world.Pieces.Solid(state.Piece));
        world.Step();
        Assert.Equal((DoorPhase.Closed, 0), (state.Phase, state.Frame));
        Assert.True(world.Pieces.Visible(state.Piece));
        Assert.True(world.Pieces.Solid(state.Piece));
        Assert.Equal(new[] { (1, DoorPhase.Opening), (51, DoorPhase.Open), (231, DoorPhase.Closing), (281, DoorPhase.Closed) }, phases);
    }

    [Fact]
    public void A_moving_door_blocks_until_its_panel_has_slid_half_way()
    {
        var world = World(null, Door(1));
        var state = world.Doors.All.Single();
        // The panel slides 30 units over frames 0..50 and back over 50..100: half its travel is frame 25 (and 75).
        Assert.Equal(Enumerable.Range(0, 101).Where(f => f < 25 || f > 75), Enumerable.Range(0, 101).Where(state.BlocksAt));

        var konoko = world.Player!;
        MoveTo(world, konoko, new Vector3(0, 0, 20));
        world.Step();
        Assert.Equal(DoorPhase.Opening, state.Phase);
        konoko.Controller.Push(new Vector2(0, 30), world.Combat.Level);   // straight into the doorway
        Assert.True(konoko.Position.Z < 40, $"walked through a shut panel to z = {konoko.Position.Z}");
        Steps(world, 24);
        Assert.Equal((24, true), (state.Frame, world.Pieces.Solid(state.Piece)));
        world.Step();
        Assert.Equal((25, false), (state.Frame, world.Pieces.Solid(state.Piece)));
        konoko.Controller.Push(new Vector2(0, 30), world.Combat.Level);
        Assert.True(konoko.Position.Z > 40);

        world.Scripts.Execute("door_close 1");   // reversal from the mirrored frame 75: passable, then blocking
        Assert.Equal((DoorPhase.Closing, 75, false), (state.Phase, state.Frame, world.Pieces.Solid(state.Piece)));
        MoveTo(world, konoko, new Vector3(0, 0, 80));
        world.Step();
        Assert.Equal((76, true), (state.Frame, world.Pieces.Solid(state.Piece)));
        world.Scripts.Execute("door_open 1");
        Assert.Equal((DoorPhase.Opening, 24, true), (state.Phase, state.Frame, world.Pieces.Solid(state.Piece)));
    }

    [Fact]
    public void A_door_stays_open_while_someone_is_near_and_closes_the_first_tick_after()
    {
        var world = World(null, Door(1));
        var state = world.Doors.All.Single();
        MoveTo(world, world.Player!, new Vector3(0, 0, 20));
        Steps(world, 400);
        Assert.Equal(DoorPhase.Open, state.Phase);
        MoveTo(world, world.Player!, new Vector3(0, 0, -40));
        world.Step();
        Assert.Equal(DoorPhase.Closing, state.Phase);
    }

    [Fact]
    public void Reversal_continues_from_the_mirrored_frame()
    {
        var world = World(null, Door(1));
        var state = world.Doors.All.Single();
        world.Scripts.Execute("door_open 1");
        Assert.Equal((DoorPhase.Opening, 0), (state.Phase, state.Frame));
        Steps(world, 20);
        world.Scripts.Execute("door_close 1");
        Assert.Equal((DoorPhase.Closing, 80), (state.Phase, state.Frame));
        Steps(world, 10);
        world.Scripts.Execute("door_open 1");
        Assert.Equal((DoorPhase.Opening, 10), (state.Phase, state.Frame));
        Steps(world, 40);
        Assert.Equal((DoorPhase.Open, 50), (state.Phase, state.Frame));
        Assert.False(world.Pieces.Solid(state.Piece));
    }

    [Fact]
    public void A_manual_door_ignores_proximity_and_opens_with_the_use_key_when_faced()
    {
        var manual = Door(1, DoorFlags.InDoorFrame | DoorFlags.Manual);
        var world = World(null, manual);
        var state = world.Doors.All.Single();
        var used = new List<bool>();
        world.Doors.ManualUsed += (_, ok) => used.Add(ok);
        var konoko = world.Player!;
        MoveTo(world, konoko, new Vector3(0, 0, 20));
        Steps(world, 100);
        Assert.Equal(DoorPhase.Closed, state.Phase);

        konoko.Controller.SetFacing(MathF.PI);   // her back to the door
        Assert.Null(world.Doors.ManualDoorFor(konoko));
        konoko.Controller.SetFacing(0.3f);
        Assert.Same(state, world.Doors.ManualDoorFor(konoko));
        Assert.True(world.Doors.TryOpenManual(konoko, state));
        Assert.Equal(DoorPhase.Opening, state.Phase);
        Assert.Null(world.Doors.ManualDoorFor(konoko));   // opening doors are not candidates
        Assert.Equal(new[] { true }, used);
    }

    [Fact]
    public void The_use_key_prefers_a_door_it_can_open_and_fails_on_a_locked_one()
    {
        var locked = Door(1, DoorFlags.InDoorFrame | DoorFlags.InitialLocked, x: 0);   // straight ahead, but locked
        var manual = Door(2, DoorFlags.InDoorFrame | DoorFlags.Manual, x: 12);
        var world = World(null, locked, manual);
        var konoko = world.Player!;
        MoveTo(world, konoko, new Vector3(0, 0, 20));
        world.Step();
        var used = new List<(int, bool)>();
        world.Doors.ManualUsed += (d, ok) => used.Add((d.Id, ok));
        Assert.Equal(2, world.Doors.ManualDoorFor(konoko)!.Id);

        world.Scripts.Execute("door_lock 2");
        var target = world.Doors.ManualDoorFor(konoko)!;
        Assert.Equal(1, target.Id);   // both locked: the most frontal
        Assert.False(world.Doors.TryOpenManual(konoko, target));
        Assert.Equal(DoorPhase.Closed, target.Phase);
        Assert.Equal(new[] { (1, false) }, used);
    }

    [Fact]
    public void A_jammed_door_never_moves_by_itself()
    {
        var world = World(null, Door(1), Door(2, x: 100));
        var (open, shut) = (world.Doors.All[0], world.Doors.All[1]);
        world.Scripts.Execute("door_open 1");
        world.Scripts.Execute("door_jam 1");
        world.Scripts.Execute("door_close 2");
        world.Scripts.Execute("door_jam 2");
        MoveTo(world, world.Player!, new Vector3(100, 0, 20));   // near door 2, far from door 1
        Steps(world, 600);
        Assert.Equal((DoorPhase.Open, 50), (open.Phase, open.Frame));
        Assert.Equal(DoorPhase.Closed, shut.Phase);

        world.Scripts.Execute("door_unjam 2");
        world.Step();
        Assert.Equal(DoorPhase.Opening, shut.Phase);
        world.Scripts.Execute("door_unjam 1");
        world.Step();
        Assert.Equal(DoorPhase.Closing, open.Phase);
    }

    [Fact]
    public void Locking_does_not_close_an_open_door_but_it_closes_when_its_hold_ends()
    {
        var world = World(null, Door(1));
        var state = world.Doors.All.Single();
        var locks = new List<bool>();
        world.Doors.LockChanged += (_, l) => locks.Add(l);
        MoveTo(world, world.Player!, new Vector3(0, 0, 20));
        Steps(world, 60);
        world.Scripts.Execute("door_lock 1");
        world.Scripts.Execute("door_lock 1");   // already locked: no change
        Assert.True(state.Locked);
        Assert.Equal(DoorPhase.Open, state.Phase);
        Steps(world, 170);   // the hold ends at tick 231 although she stands near
        Assert.Equal(DoorPhase.Open, state.Phase);
        world.Step();
        Assert.Equal(DoorPhase.Closing, state.Phase);
        Steps(world, 300);
        Assert.Equal(DoorPhase.Closed, state.Phase);   // and stays shut for her
        Assert.Equal(new[] { true }, locks);
    }

    [Fact]
    public void Unlock_65535_unlocks_every_door_and_missing_ids_are_warnings()
    {
        var world = World(null, Door(1, DoorFlags.InDoorFrame | DoorFlags.InitialLocked),
            Door(2, DoorFlags.InDoorFrame | DoorFlags.InitialLocked, x: 100));
        Assert.All(world.Doors.All, d => Assert.True(d.Locked));
        Assert.Equal(2, world.Doors.WithId(Doors.AllDoors).Count());
        world.Scripts.Execute("door_unlock 65535");
        Assert.All(world.Doors.All, d => Assert.False(d.Locked));
        world.Scripts.Execute("door_lock 65535");
        Assert.All(world.Doors.All, d => Assert.True(d.Locked));
        world.Scripts.Execute("door_open 7");
        world.Scripts.Execute("door_unlock 7");
        Assert.Equal((0, 2), (world.Log.Errors, world.Log.MissingObjects["door 7"]));
    }

    [Fact]
    public void Lock_and_unlock_events_of_object_event_lists_reach_the_doors()
    {
        var world = World(null, Door(1, DoorFlags.InDoorFrame | DoorFlags.InitialLocked), Door(2, x: 100));
        world.RunEvents(new[] { new ObjectEvent(ObjectEventType.UnlockDoor, null, 1), new ObjectEvent(ObjectEventType.LockDoor, null, 2) },
            world.Player, "console 1");
        Assert.Equal((false, true), (world.Doors.All[0].Locked, world.Doors.All[1].Locked));
    }

    [Fact]
    public void Without_scripts_every_door_starts_unlocked()
    {
        var world = World(new LevelWorldOptions { Scripts = false }, Door(1, DoorFlags.InDoorFrame | DoorFlags.InitialLocked));
        var state = world.Doors.All.Single();
        Assert.False(state.Locked);
        MoveTo(world, world.Player!, new Vector3(0, 0, 20));
        world.Step();
        Assert.Equal(DoorPhase.Opening, state.Phase);
    }

    [Fact]
    public void A_door_without_an_animation_never_opens()
    {
        var world = World(null, Door(1, animated: false));
        MoveTo(world, world.Player!, new Vector3(0, 0, 20));
        world.Scripts.Execute("door_open 1");
        Steps(world, 10);
        Assert.Equal(DoorPhase.Closed, world.Doors.All.Single().Phase);
        Assert.True(world.Pieces.Solid(world.Doors.All.Single().Piece));
    }

    [Fact]
    public void A_door_locked_with_someone_in_the_doorway_waits_until_clear()
    {
        // Review Focus 5 (R-DoorClear): the closing door holds at its open frame with its quads hidden while a living
        // character stands in the doorway, then closes; nobody ends inside the solid quads. A jammed door closed by a
        // script waits the same way and then never opens again by itself.
        var world = World(null, Door(1));
        var state = world.Doors.All.Single();
        var konoko = world.Player!;
        MoveTo(world, konoko, new Vector3(0, 0, 20));
        Steps(world, 60);
        MoveTo(world, konoko, new Vector3(0, 0, 40));   // in the doorway
        world.Scripts.Execute("door_lock 1");
        Steps(world, 400);
        Assert.Equal((DoorPhase.Closing, 50), (state.Phase, state.Frame));
        Assert.False(world.Pieces.Solid(state.Piece));

        MoveTo(world, konoko, new Vector3(0, 0, 60));   // through to the other side
        Assert.Equal(new Vector3(0, 0, 60), konoko.Position);
        Steps(world, 50);
        Assert.Equal(DoorPhase.Closed, state.Phase);
        Assert.True(world.Pieces.Solid(state.Piece));
        Assert.True(world.Combat.Level.Fits(konoko.Position, konoko.Controller.Shape));

        // An AI in the doorway of a door a script closes and jams.
        world.Scripts.Execute("door_unlock 1");
        world.Scripts.Execute("door_open 1");
        Steps(world, 60);
        var guard = world.Combat.Spawn(CombatDriver.Konoko, new Vector3(0, 0, 40), 0, Idle, Teams.Syndicate);
        MoveTo(world, konoko, new Vector3(0, 0, 200));
        world.Scripts.Execute("door_close 1");
        world.Scripts.Execute("door_jam 1");
        Steps(world, 300);
        Assert.Equal((DoorPhase.Closing, 50), (state.Phase, state.Frame));
        MoveTo(world, guard, new Vector3(0, 0, 20));
        Steps(world, 50);
        Assert.Equal(DoorPhase.Closed, state.Phase);
        Assert.True(world.Combat.Level.Fits(guard.Position, guard.Controller.Shape));
        Steps(world, 300);   // the guard stands within 30 units, but the door is jammed
        Assert.Equal(DoorPhase.Closed, state.Phase);
    }

    [Fact]
    public void A_closed_door_stops_shots_and_an_open_one_lets_them_through()
    {
        var world = World(null, Door(1));
        var state = world.Doors.All.Single();
        var hit = world.Combat.Level.Cast(new Vector3(0, 10, 0), new Vector3(0, 10, 80));
        Assert.Equal(state.Piece, hit?.Piece);
        world.Scripts.Execute("door_open 1");
        Assert.NotNull(world.Combat.Level.Cast(new Vector3(0, 10, 0), new Vector3(0, 10, 80)));   // R-DoorBlock
        Steps(world, 25);
        Assert.Null(world.Combat.Level.Cast(new Vector3(0, 10, 0), new Vector3(0, 10, 80)));
    }

    [Fact]
    public void The_door_state_is_part_of_the_state_hash()
    {
        var a = World(null, Door(1));
        var b = World(null, Door(1));
        Assert.Equal(a.StateHash(), b.StateHash());
        b.Scripts.Execute("door_lock 1");
        Assert.NotEqual(a.StateHash(), b.StateHash());
    }

    [Fact]
    public void Closed_means_shut_or_blocking()
    {
        // R-HearingInterim: a door counts as closed for noises while shut, or opening or closing while its panels still
        // fill the doorway (R-DoorBlock: frames below 25 and above 75 of the test slide).
        var world = World(null, Door(1));
        var state = world.Doors.All.Single();
        Assert.True(state.Closed);
        world.Scripts.Execute("door_open 1");
        Assert.Equal((DoorPhase.Opening, 0, true), (state.Phase, state.Frame, state.Closed));
        Steps(world, 24);
        Assert.Equal((24, true), (state.Frame, state.Closed));
        world.Step();
        Assert.Equal((25, false), (state.Frame, state.Closed));
        Steps(world, 25);
        Assert.Equal((DoorPhase.Open, false), (state.Phase, state.Closed));
        world.Scripts.Execute("door_close 1");
        Assert.Equal((DoorPhase.Closing, 50, false), (state.Phase, state.Frame, state.Closed));
        Steps(world, 26);
        Assert.Equal((76, true), (state.Frame, state.Closed));
        for (int i = 0; i < 30 && state.Phase != DoorPhase.Closed; i++)
        {
            world.Step();
            Assert.True(state.Closed);
        }
        Assert.Equal((DoorPhase.Closed, true), (state.Phase, state.Closed));
    }

    [Fact]
    public void Crosses_tests_the_inflated_bounds()
    {
        // The door's quads span x −10..10, y 0..30 in the plane z = 40; Crosses inflates that box by 1 unit.
        var state = World(null, Door(1)).Doors.All.Single();
        Assert.True(state.Crosses(new Vector3(0, 10, 0), new Vector3(0, 10, 80)));
        Assert.True(state.Crosses(new Vector3(0, 10, 80), new Vector3(0, 10, 0)));
        Assert.True(state.Crosses(new Vector3(10.5f, 30.5f, 0), new Vector3(10.5f, 30.5f, 80)));
        Assert.False(state.Crosses(new Vector3(11.5f, 10, 0), new Vector3(11.5f, 10, 80)));
        Assert.False(state.Crosses(new Vector3(0, 31.5f, 0), new Vector3(0, 31.5f, 80)));
        Assert.False(state.Crosses(new Vector3(0, 10, 0), new Vector3(0, 10, 38.5f)));
        Assert.True(state.Crosses(new Vector3(0, 10, 0), new Vector3(0, 10, 39.5f)));
        Assert.True(state.Crosses(new Vector3(-30, 10, 0), new Vector3(30, 10, 80)));   // diagonally through the middle
        Assert.False(state.Crosses(new Vector3(-30, 10, 0), new Vector3(-30, 10, 80)));  // beside the door: walls do not count
    }
}
