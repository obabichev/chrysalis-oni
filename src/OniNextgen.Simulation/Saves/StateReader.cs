using System.Buffers.Binary;
using System.Text;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>Reads what <see cref="StateWriter"/> wrote; running out of bytes or a bad length is a <see cref="SnapshotException"/>.</summary>
public sealed class StateReader(byte[] bytes, StateTables tables, int version = Snapshot.FormatVersion) : IStateVisitor
{
    private int _at;

    /// <summary>The format version of the bytes (<see cref="Snapshot.OldestReadable"/> up): what an older file lacks reads as its default.</summary>
    public int Version { get; } = version;

    public bool Loading => true;
    public StateTables Tables { get; } = tables;

    /// <summary>Every byte was read (the sections know their ends: a reader that stops early is a code bug).</summary>
    public bool AtEnd => _at == bytes.Length;

    private ReadOnlySpan<byte> Take(int count)
    {
        if (count < 0 || count > bytes.Length - _at) throw new SnapshotException($"the snapshot ends early ({count} bytes wanted at {_at} of {bytes.Length})");
        var span = bytes.AsSpan(_at, count);
        _at += count;
        return span;
    }

    public bool Bool(bool value) => Take(1)[0] != 0;
    public int Int(int value) => BinaryPrimitives.ReadInt32LittleEndian(Take(4));
    public uint UInt(uint value) => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
    public float Float(float value) => BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(Take(4)));

    public string? Str(string? value)
    {
        int count = Int(0);
        return count < 0 ? null : Encoding.UTF8.GetString(Take(count));
    }

    public int Count(int count)
    {
        int stored = Int(0);
        if (stored < 0 || stored > bytes.Length - _at) throw new SnapshotException($"a length of {stored} with {bytes.Length - _at} bytes left");
        return stored;
    }

    public Fighter? Fighter(Fighter? fighter) => Tables.FighterById(Int(0));
    public WorldItem? Item(WorldItem? item) => Tables.ItemById(Int(0));
    public Particle? Particle(Particle? particle) => Tables.ParticleById(Int(0));
    public ScriptCharacter? Character(ScriptCharacter? character) => Tables.CharacterByIndex(Int(0));
    public ScriptTask? Task(ScriptTask? task) => Tables.World.Scripts.TaskById(Int(0));

    public MoveAnimation? Animation(MoveAnimation? animation)
    {
        int place = Int(0);
        return place < 0 ? null : Tables.AnimationAt(place);
    }

    public void Rng(Random random)
    {
        var r = random as SimRandom ?? throw new SnapshotException("a plain Random in the simulation: its state cannot be loaded");
        var words = r.SeedArray;
        for (int i = 0; i < words.Length; i++) words[i] = Int(0);
        int inext = Int(0), inextp = Int(0);
        // Its draws index the words by the two cursors and add words that are never negative: a state that breaks either is no generator's.
        if ((uint)inext >= (uint)words.Length || (uint)inextp >= (uint)words.Length || words.Any(w => w < 0))
            throw new SnapshotException("a generator's state is out of range");
        r.Inext = inext;
        r.Inextp = inextp;
    }
}
