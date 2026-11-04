using System.Buffers.Binary;
using System.Text;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>Writes state to bytes: little-endian, floats by their bits, references by id (0 or −1: none).</summary>
public sealed class StateWriter(StateTables tables) : IStateVisitor
{
    private byte[] _bytes = new byte[4096];
    private int _length;

    public bool Loading => false;
    public StateTables Tables { get; } = tables;

    public byte[] ToArray() => _bytes.AsSpan(0, _length).ToArray();

    private Span<byte> Take(int count)
    {
        if (_length + count > _bytes.Length) Array.Resize(ref _bytes, Math.Max(_bytes.Length * 2, _length + count));
        var span = _bytes.AsSpan(_length, count);
        _length += count;
        return span;
    }

    public bool Bool(bool value)
    {
        Take(1)[0] = value ? (byte)1 : (byte)0;
        return value;
    }

    public int Int(int value)
    {
        BinaryPrimitives.WriteInt32LittleEndian(Take(4), value);
        return value;
    }

    public uint UInt(uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(Take(4), value);
        return value;
    }

    public float Float(float value)
    {
        BinaryPrimitives.WriteInt32LittleEndian(Take(4), BitConverter.SingleToInt32Bits(value));
        return value;
    }

    public string? Str(string? value)
    {
        if (value is null)
        {
            Int(-1);
            return null;
        }
        int count = Encoding.UTF8.GetByteCount(value);
        Int(count);
        Encoding.UTF8.GetBytes(value, Take(count));
        return value;
    }

    public int Count(int count) => Int(count);

    public Fighter? Fighter(Fighter? fighter)
    {
        if (fighter is not null) Tables.Note(fighter);
        Int(fighter?.Id ?? 0);
        return fighter;
    }

    public WorldItem? Item(WorldItem? item)
    {
        if (item is not null) Tables.Note(item);
        Int(item?.Id ?? 0);
        return item;
    }

    public Particle? Particle(Particle? particle)
    {
        if (particle is not null) Tables.Note(particle);
        Int(particle?.Id ?? 0);
        return particle;
    }

    public ScriptCharacter? Character(ScriptCharacter? character)
    {
        if (character is not null) Tables.Note(character);
        Int(character?.Index ?? -1);
        return character;
    }

    public ScriptTask? Task(ScriptTask? task)
    {
        Int(task is { Alive: true } ? task.Id : 0);
        return task;
    }

    public MoveAnimation? Animation(MoveAnimation? animation)
    {
        Int(animation is null ? -1 : Tables.AnimationPlace(animation));
        return animation;
    }

    public void Rng(Random random)
    {
        var r = random as SimRandom ?? throw new SnapshotException("a plain Random in the simulation: its state cannot be saved");
        foreach (int word in r.SeedArray) Int(word);
        Int(r.Inext);
        Int(r.Inextp);
    }
}
