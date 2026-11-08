using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Simulation;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>
/// The plan's slice: one simple level world (Konoko walking, a door, a global, tasks asleep, fog on its way) round-trips, with
/// every owner in it saved and the rest of the world idle.
/// </summary>
public class SliceTests
{
    private const string Scripts = """
        var int beats = 0;
        func void beat(void)
        {
            beats = beats + 1;
            sleep 7;
            if (beats < 200) fork beat();
        }
        func void main(void)
        {
            fork beat();
            sleep 40;
            door_open(1);
            gl_fog_start_changeto(0.5, 200);
            sleep 300;
            door_close(1);
            door_lock(1);
        }
        """;

    /// <summary>A not yet started world on its own fresh collision over shared data.</summary>
    private static LevelWorld New(LevelData data)
    {
        var door = data.Objects.Doors[0];
        var box = BoxCollisionWorld.Flat();
        float x = door.Object.Position.X, z = door.Object.Position.Z;
        box.AddPiece(new PieceKey(PieceKind.Door, (int)door.Object.ObjectId), new Box(new Vector3(x - 10, 0, z - 0.5f), new Vector3(x + 10, 30, z + 0.5f)));
        return LevelWorlds.World(data, null, box);
    }

    private static LevelData Data()
    {
        var door = DoorTests.Door(1);
        var key = new PieceKey(PieceKind.Door, (int)door.Object.ObjectId);
        float x = door.Object.Position.X, z = door.Object.Position.Z;
        var corners = new[] { new Vector3(x - 10, 0, z), new Vector3(x + 10, 0, z), new Vector3(x + 10, 30, z), new Vector3(x - 10, 30, z) };
        var faces = new Dictionary<PieceKey, PieceFaces>
        {
            [key] = new(new[] { corners[0], corners[1], corners[2], corners[0], corners[2], corners[3] }.Select(c => c * OniSpace.Scale).ToArray(), new string?[2]),
        };
        return LevelWorlds.Data(new[] { Scripts }, objects: LevelWorlds.Objects(doors: new[] { door }),
            pieces: new LevelPieces(new[] { new LevelPiece(key, new[] { 0 }, null, true) }), collision: new LevelCollision(Array.Empty<Vector3>(), 0) { Pieces = faces });
    }

    /// <summary>The same input for the same tick in every run: she walks, turns, jumps, crouches and punches on a fixed pattern.</summary>
    private static PlayerInput Input(int tick)
    {
        var random = new Random(tick / 13);
        float yaw = (tick / 60) * 0.3f;
        return new PlayerInput(random.Next(3) - 1, random.Next(3) - 1, yaw, Sprint: random.Next(4) == 0, Jump: random.Next(9) == 0, Crouch: random.Next(9) == 0,
            Punch: random.Next(6) == 0 && tick % 13 == 0, Kick: random.Next(6) == 0 && tick % 13 == 1);
    }

    private static void Step(LevelWorld world)
    {
        world.PlayerBrain.Input = Input(world.Tick);
        world.Step();
    }

    private static void Steps(LevelWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) Step(world);
    }

    private static LevelWorld Copy(LevelWorld from, LevelData data, out Snapshot snapshot)
    {
        snapshot = Snapshot.Parse(from.Capture("test").ToBytes());
        var to = New(data);
        to.Restore(snapshot);
        return to;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(41)]
    [InlineData(100)]
    [InlineData(345)]
    [InlineData(900)]
    public void Saving_a_restored_world_gives_the_same_bytes(int at)
    {
        var data = Data();
        var a = New(data);
        a.Start();
        Steps(a, at);
        var b = Copy(a, data, out var snapshot);
        Assert.Equal(snapshot.ToBytes(), b.Capture("test").ToBytes());
    }

    [Fact]
    public void Two_equal_runs_give_equal_bytes()
    {
        var data = Data();
        var a = New(data);
        var b = New(data);
        a.Start();
        b.Start();
        Steps(a, 500);
        Steps(b, 500);
        Assert.Equal(a.Capture("test").ToBytes(), b.Capture("test").ToBytes());
    }

    [Fact]
    public void A_restored_world_compares_equal_field_by_field()
    {
        var data = Data();
        var a = New(data);
        a.Start();
        Steps(a, 345);
        var b = Copy(a, data, out _);
        var diffs = DeepCompare.Diff(a, b, a.GhostsNow());
        Assert.True(diffs.Count == 0, string.Join("\n", diffs));
        Assert.Equal(a.StateHash(), b.StateHash());
        Assert.Equal(a.FullHash(), b.FullHash());
    }

    /// <summary>The twin run (spec §8.4), at seeded ticks: 600 more ticks of the same input, hash by hash, then byte for byte.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void A_restored_world_runs_on_exactly_as_the_original(int seed)
    {
        var data = Data();
        var a = New(data);
        a.Start();
        TwinRun.Check(a, () => New(data), world => Input(world.Tick), seed);
    }

    [Fact]
    public void Restoring_fires_no_script_or_door_event()
    {
        var data = Data();
        var a = New(data);
        a.Start();
        Steps(a, 45);
        var snapshot = a.Capture("test");
        var b = New(data);
        int phases = 0, printed = 0;
        b.Doors.PhaseChanged += (_, _) => phases++;
        b.DebugPrinted += _ => printed++;
        b.Scripts.FunctionEntered += _ => throw new InvalidOperationException("a script ran during a restore");
        b.Restore(snapshot);
        Assert.Equal(0, phases);
        Assert.Equal(0, printed);
    }

    [Fact]
    public void After_a_restore_the_view_is_given_every_piece()
    {
        var data = Data();
        var a = New(data);
        a.Start();
        Steps(a, 45);
        a.Pieces.DrainChanged();
        var b = Copy(a, data, out _);
        Assert.Equal(a.Pieces.Pieces.All.Select(p => p.Key), b.Pieces.DrainChanged());
    }

    [Fact]
    public void A_snapshot_of_another_level_is_refused()
    {
        var data = Data();
        var a = New(data);
        a.Start();
        var s = a.Capture("test");
        var other = new Snapshot { GameVersion = "test", Level = 99, Edition = s.Edition, Tick = s.Tick, Sections = s.Sections };
        Assert.Throws<SnapshotVersionException>(() => New(data).Restore(other));
    }

    [Fact]
    public void Ghost_fighter_reference_resolves_to_a_stand_in_outside_the_world()
    {
        var data = Data();
        var world = New(data);
        world.Start();
        var gone = world.Combat.Spawn(data.Setups[LevelWorlds.PlayerClass], new Vector3(50, 0, 0), 0, IdleBrain.Instance, team: 3);
        gone.SetHealth(41);
        world.Combat.Remove(gone);
        world.CameraStar = gone;   // a reference to someone who left, as the audit found
        var copy = Copy(world, data, out _);
        var ghost = Assert.Single(copy.GhostsNow().OfType<Fighter>());
        Assert.Equal(gone.Id, ghost.Id);
        Assert.Equal(3, ghost.Team);
        Assert.Equal(41, ghost.Health);
        Assert.Equal(gone.Position, ghost.Position);
        Assert.DoesNotContain(ghost, copy.Combat.Fighters);
        Assert.Equal(world.Capture("test").ToBytes(), copy.Capture("test").ToBytes());
    }

    /// <summary>Review Focus 5: a setting is today's, not the save's.</summary>
    [Fact]
    public void A_setting_changed_since_the_save_wins_after_the_restore()
    {
        var data = Data();
        var a = LevelWorlds.World(data, new LevelWorldOptions { AutoReload = true }, null);
        a.Start();
        Steps(a, 5);
        var snapshot = a.Capture("test");
        var b = LevelWorlds.World(data, new LevelWorldOptions { AutoReload = false }, null);
        b.Restore(snapshot);
        Assert.Equal(ReloadRule.Manual, b.Player!.ReloadRule);
    }

    [Fact]
    public void Next_ids_continue_after_a_restore()
    {
        var data = Data();
        var a = New(data);
        a.Start();
        Steps(a, 10);
        var b = Copy(a, data, out _);
        var fa = a.Combat.Spawn(data.Setups[LevelWorlds.PlayerClass], Vector3.Zero, 0, IdleBrain.Instance);
        var fb = b.Combat.Spawn(data.Setups[LevelWorlds.PlayerClass], Vector3.Zero, 0, IdleBrain.Instance);
        Assert.Equal(fa.Id, fb.Id);
    }

    [Fact]
    public void This_small_world_saves_in_under_16_KB()
    {
        var data = Data();
        var a = New(data);
        a.Start();
        Steps(a, 100);
        Assert.True(a.Capture("test").ToBytes().Length < 16 * 1024);
    }

    /// <summary>The review left it open whether the guard reached the script engine while LevelWorld was pending: it does now.</summary>
    [Fact]
    public void The_field_guard_reaches_the_script_engine()
    {
        var owners = StateGraph.Owners();
        Assert.Contains(typeof(OniNextgen.Scripting.ScriptEngine), owners);
        Assert.Contains(typeof(OniNextgen.Scripting.EngineVariables), owners);
        Assert.Contains(typeof(Doors), owners);
        Assert.Contains(typeof(Fighter), owners);
    }

    /// <summary>A rows section longer than the rows read is as corrupt as a state section with bytes left.</summary>
    [Fact]
    public void A_rows_section_with_bytes_left_is_refused()
    {
        var data = Data();
        var a = New(data);
        a.Start();
        Steps(a, 5);
        var s = a.Capture("test");
        var sections = s.Sections.Select(x => x.Tag == "ROWS" ? (x.Tag, x.Bytes.Concat(new byte[] { 0 }).ToArray()) : (x.Tag, x.Bytes)).ToList();
        var bad = new Snapshot { GameVersion = "test", Level = s.Level, Edition = s.Edition, Tick = s.Tick, Sections = sections };
        var ex = Assert.Throws<OniNextgen.Scripting.SnapshotException>(() => New(data).Restore(Snapshot.Parse(bad.ToBytes())));
        Assert.Contains("ROWS", ex.Message);
    }
}
