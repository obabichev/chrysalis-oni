using System.Numerics;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>Plan Task 3: the writer, reader and hash agree, floats keep their bits, dictionaries have one order whatever their history.</summary>
public class StateVisitTests
{
    private static StateTables Tables() => new(LevelWorlds.World(LevelWorlds.Data()));

    private static T Round<T>(T value, Func<IStateVisitor, T, T> item)
    {
        var tables = Tables();
        var w = new StateWriter(tables);
        item(w, value);
        var r = new StateReader(w.ToArray(), tables);
        var back = item(r, default!);
        Assert.True(r.AtEnd);
        return back;
    }

    [Fact]
    public void Primitives_come_back()
    {
        Assert.True(Round(true, static (v, x) => v.Bool(x)));
        Assert.Equal(-7, Round(-7, static (v, x) => v.Int(x)));
        Assert.Equal(0xDEADBEEF, Round(0xDEADBEEF, static (v, x) => v.UInt(x)));
        Assert.Equal("Коноко", Round<string?>("Коноко", static (v, x) => v.Str(x)));
        Assert.Null(Round<string?>(null, static (v, x) => v.Str(x)));
        Assert.Equal("", Round<string?>("", static (v, x) => v.Str(x)));
        Assert.Equal(new Vector3(1, -2, 3), Round(new Vector3(1, -2, 3), static (v, x) => v.Vec3(x)));
        Assert.Equal(new Quaternion(1, 2, 3, 4), Round(new Quaternion(1, 2, 3, 4), static (v, x) => v.Quat(x)));
        Assert.Equal(Matrix4x4.CreateRotationY(1), Round(Matrix4x4.CreateRotationY(1), static (v, x) => v.Mat4(x)));
        Assert.Equal(BslValue.Of("x"), Round(BslValue.Of("x"), static (v, x) => v.Bsl(x)));
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(-0f)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(1e-45f)]
    public void Floats_keep_their_bits(float value)
    {
        float back = Round(value, static (v, x) => v.Float(x));
        Assert.Equal(BitConverter.SingleToInt32Bits(value), BitConverter.SingleToInt32Bits(back));
    }

    private enum Small : byte { A, B = 200 }

    private enum Medium : ushort { A, B = 60000 }

    [Flags]
    private enum Wide : uint { A = 1, B = 0x80000000 }

    [Fact]
    public void Enums_of_every_width_come_back()
    {
        Assert.Equal(Small.B, Round(Small.B, static (v, x) => v.Enum(x)));
        Assert.Equal(Medium.B, Round(Medium.B, static (v, x) => v.Enum(x)));
        Assert.Equal(Wide.A | Wide.B, Round(Wide.A | Wide.B, static (v, x) => v.Enum(x)));
    }

    [Fact]
    public void Nullable_values_come_back()
    {
        Assert.Null(Round<int?>(null, static (v, x) => v.OptInt(x)));
        Assert.Equal(5, Round<int?>(5, static (v, x) => v.OptInt(x)));
        Assert.Equal(new Vector3(1), Round<Vector3?>(new Vector3(1), static (v, x) => v.OptVec3(x)));
        Assert.Equal(Small.B, Round<Small?>(Small.B, static (v, x) => v.OptEnum(x)));
    }

    /// <summary>The trap of the audit: a removal leaves a hole the next insert takes, so the same contents enumerate differently.</summary>
    [Fact]
    public void A_dictionary_gives_the_same_bytes_whatever_its_history()
    {
        var plain = new Dictionary<int, int> { [1] = 10, [2] = 20, [3] = 30 };
        var holed = new Dictionary<int, int> { [1] = 10, [9] = 90, [2] = 20 };
        holed.Remove(9);
        holed[3] = 30;
        var other = new Dictionary<int, int> { [3] = 30, [8] = 80, [2] = 20, [1] = 10 };
        other.Remove(8);
        Assert.NotEqual(plain.Keys.ToArray(), other.Keys.ToArray());
        byte[] Bytes(Dictionary<int, int> map)
        {
            var w = new StateWriter(Tables());
            w.Map(map, static (s, k) => s.Int(k), static (s, x) => s.Int(x), StateOrder.Ints);
            return w.ToArray();
        }
        Assert.Equal(Bytes(plain), Bytes(holed));
        Assert.Equal(Bytes(plain), Bytes(other));
    }

    [Fact]
    public void A_short_or_lying_section_is_a_snapshot_error()
    {
        var tables = Tables();
        Assert.Throws<SnapshotException>(() => new StateReader(new byte[2], tables).Int(0));
        var w = new StateWriter(tables);
        w.Count(1000);
        Assert.Throws<SnapshotException>(() => new StateReader(w.ToArray(), tables).Count(0));
        var array = new float[3];
        var shorter = new StateWriter(tables);
        shorter.Floats(new float[2]);
        Assert.Throws<SnapshotException>(() => new StateReader(shorter.ToArray(), tables).Floats(array));
    }

    [Fact]
    public void A_plain_Random_refuses_to_be_saved()
    {
        Assert.Throws<SnapshotException>(() => new StateWriter(Tables()).Rng(new Random(1)));
    }

    [Fact]
    public void A_generator_continues_its_sequence_after_a_load()
    {
        var a = new SimRandom(5);
        for (int i = 0; i < 100; i++) a.Next();
        var tables = Tables();
        var w = new StateWriter(tables);
        w.Rng(a);
        var b = new SimRandom(1);
        new StateReader(w.ToArray(), tables).Rng(b);
        for (int i = 0; i < 1000; i++) Assert.Equal(a.Next(), b.Next());
    }

    /// <summary>The ghost rule (plan): a reference to someone who left comes back as a stand-in outside the world.</summary>
    [Fact]
    public void Ghost_rows_make_a_stand_in_outside_the_world()
    {
        var data = LevelWorlds.Data();
        var world = LevelWorlds.World(data);
        world.Start();
        var gone = world.Combat.Spawn(data.Setups[LevelWorlds.PlayerClass], new Vector3(50, 0, 0), 0, IdleBrain.Instance, team: 3);
        gone.SetHealth(41);
        gone.Controller.SetFacing(4f);
        world.Combat.Remove(gone);
        var tables = new StateTables(world);
        var body = new StateWriter(tables);
        body.Fighter(gone);
        body.Fighter(world.Player);
        body.Fighter(null);
        var rows = new StateWriter(tables);
        tables.Rows(rows);
        var fresh = LevelWorlds.World(data);
        var back = new StateTables(fresh);
        back.Rows(new StateReader(rows.ToArray(), back));
        var reader = new StateReader(body.ToArray(), back);
        var ghost = reader.Fighter(null)!;
        Assert.Equal(gone.Id, ghost.Id);
        Assert.Equal(3, ghost.Team);
        Assert.Equal(41, ghost.Health);
        Assert.Equal(gone.Position, ghost.Position);
        Assert.Equal(BitConverter.SingleToInt32Bits(gone.Controller.Facing), BitConverter.SingleToInt32Bits(ghost.Controller.Facing));
        Assert.Equal(gone.MaxHealth, ghost.MaxHealth);
        Assert.DoesNotContain(ghost, fresh.Combat.Fighters);
        Assert.Contains(reader.Fighter(null)!, fresh.Combat.Fighters);
        Assert.Null(reader.Fighter(null));
    }

    [Fact]
    public void A_reference_to_an_id_the_rows_do_not_have_is_a_snapshot_error()
    {
        var w = new StateWriter(Tables());
        w.Int(77);
        var tables = Tables();
        Assert.Throws<SnapshotException>(() => new StateReader(w.ToArray(), tables).Fighter(null));
    }

    /// <summary>Review Focus 5: a number only means something over the same data.</summary>
    [Fact]
    public void Data_of_another_shape_is_refused_as_an_older_version()
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void) { }" }));
        world.Start();
        var tables = new StateTables(world);
        var rows = new StateWriter(tables);
        tables.Rows(rows);
        var other = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void) { sleep 1; sleep 2; }" }));
        var back = new StateTables(other);
        Assert.Throws<SnapshotVersionException>(() => back.Rows(new StateReader(rows.ToArray(), back)));
    }

    [Fact]
    public void A_fighter_with_a_sparring_brain_cannot_be_saved()
    {
        var data = LevelWorlds.Data();
        var world = LevelWorlds.World(data);
        world.Start();
        world.Combat.Spawn(data.Setups[LevelWorlds.PlayerClass], new Vector3(50, 0, 0), 0, new SparringBrain(new SparringSettings()));
        var tables = new StateTables(world);
        Assert.Throws<SnapshotException>(() => tables.Rows(new StateWriter(tables)));
    }

    [Fact]
    public void Two_hashers_agree_on_the_same_values_and_part_on_different_ones()
    {
        var tables = Tables();
        var one = new StateHashVisitor(tables);
        var two = new StateHashVisitor(tables);
        one.Int(1);
        two.Int(1);
        Assert.Equal(one.Value, two.Value);
        two.Int(2);
        Assert.NotEqual(one.Value, two.Value);
    }

    // ---- Section contents that lie (review round 1): a refusal, never a crash or a hang. ----

    [Fact]
    public void A_length_near_the_int_limit_is_a_snapshot_error()
    {
        var tables = Tables();
        var w = new StateWriter(tables);
        w.Int(0);
        w.Int(int.MaxValue);
        var r = new StateReader(w.ToArray(), tables);
        r.Int(0);
        Assert.Throws<SnapshotException>(() => r.Str(null));
    }

    [Fact]
    public void A_door_or_console_place_out_of_range_is_a_snapshot_error()
    {
        var tables = Tables();
        var w = new StateWriter(tables);
        w.Int(999);
        w.Int(999);
        var r = new StateReader(w.ToArray(), tables);
        Assert.Throws<SnapshotException>(() => r.Door(null));
        Assert.Throws<SnapshotException>(() => r.Console(null));
    }

    /// <summary>The rows of a world with nothing in them, then what the test appends.</summary>
    private static (StateTables Tables, StateWriter Rows) EmptyRows()
    {
        var tables = Tables();
        var probe = new StateWriter(tables);
        tables.Rows(probe);
        var w = new StateWriter(tables);
        w.UInt(BitConverter.ToUInt32(probe.ToArray(), 0));
        return (tables, w);
    }

    private static void ReadRows(StateTables tables, StateWriter w)
    {
        var fresh = Tables();
        fresh.Rows(new StateReader(w.ToArray(), fresh));
    }

    [Fact]
    public void A_character_row_naming_a_placement_or_legacy_setup_that_is_not_there_is_a_snapshot_error()
    {
        foreach (var (placement, legacy, script) in new[] { (99, false, (int?)null), (-1, true, 99) })
        {
            var (tables, w) = EmptyRows();
            w.Count(0);                                  // fighters
            w.Count(0);                                  // ghost fighters
            w.Count(1);                                  // characters
            w.Int(0); w.Str("x"); w.Int(0); w.Int(placement); w.OptInt(script); w.Bool(legacy);
            Assert.Throws<SnapshotException>(() => ReadRows(tables, w));
        }
    }

    [Theory]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NaN)]
    [InlineData(1e30f)]
    public void A_ghost_row_with_a_facing_that_is_not_an_angle_is_a_snapshot_error(float facing)
    {
        var (tables, w) = EmptyRows();
        w.Count(0);
        w.Count(1);
        w.Int(5); w.Str(LevelWorlds.PlayerClass); w.Bool(false); w.Int(0); w.Int(100); w.Int(0);
        w.Int(3); w.Int(40); w.Vec3(Vector3.Zero); w.Float(facing);
        Assert.Throws<SnapshotException>(() => ReadRows(tables, w));
    }

    [Fact]
    public void Data_with_another_count_of_placements_is_refused_as_an_older_version()
    {
        var one = LevelWorlds.World(LevelWorlds.Data(placements: new[] { LevelWorlds.Player() }));
        var two = LevelWorlds.World(LevelWorlds.Data(placements: new[] { LevelWorlds.Player(), LevelWorlds.Player() }));
        var tables = new StateTables(one);
        var rows = new StateWriter(tables);
        tables.Rows(rows);
        var back = new StateTables(two);
        Assert.Throws<SnapshotVersionException>(() => back.Rows(new StateReader(rows.ToArray(), back)));
    }

    /// <summary>Review round 1: the hasher and the writer agree on what an animation is, and on one the level lacks.</summary>
    [Fact]
    public void An_animation_the_level_does_not_have_is_refused_by_the_hasher_as_by_the_writer()
    {
        var data = LevelWorlds.Data();
        var tables = new StateTables(LevelWorlds.World(data));
        var own = data.Setups[LevelWorlds.PlayerClass].Moves.Animations[0];
        var one = new StateHashVisitor(tables);
        var two = new StateHashVisitor(tables);
        one.Animation(own);
        two.Animation(data.Setups[LevelWorlds.PlayerClass].Moves.Animations[1]);
        Assert.NotEqual(one.Value, two.Value);
        var foreign = new MoveAnimation
        {
            Name = own.Name, Type = own.Type, FromState = own.FromState, ToState = own.ToState,
            FrameCount = 1, Velocities = new Vector2[1], Heights = new float[1],
        };
        Assert.Throws<SnapshotException>(() => new StateWriter(tables).Animation(foreign));
        Assert.Throws<SnapshotException>(() => new StateHashVisitor(tables).Animation(foreign));
    }
}
