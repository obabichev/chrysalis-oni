using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// The strict hash (<see cref="LevelWorld.FullHash"/>, spec §4.1): the same walk as saving, into a 64-bit FNV-1a. Unlike
/// <see cref="LevelWorld.StateHash"/> it misses nothing a save would keep.
/// </summary>
public sealed class StateHashVisitor(StateTables tables) : IStateVisitor
{
    private readonly StateHasher _hash = new();

    public bool Loading => false;
    public StateTables Tables { get; } = tables;
    public ulong Value => _hash.Value;

    public bool Bool(bool value)
    {
        _hash.Add(value ? 1 : 0);
        return value;
    }

    public int Int(int value)
    {
        _hash.Add(value);
        return value;
    }

    public uint UInt(uint value)
    {
        _hash.Add(unchecked((int)value));
        return value;
    }

    public float Float(float value)
    {
        _hash.Add(value);
        return value;
    }

    public string? Str(string? value)
    {
        _hash.Add(value);
        return value;
    }

    public int Count(int count) => Int(count);

    public Fighter? Fighter(Fighter? fighter)
    {
        if (fighter is not null) Tables.Note(fighter);
        _hash.Add(fighter?.Id ?? 0);
        return fighter;
    }

    public WorldItem? Item(WorldItem? item)
    {
        if (item is not null) Tables.Note(item);
        _hash.Add(item?.Id ?? 0);
        return item;
    }

    public Particle? Particle(Particle? particle)
    {
        if (particle is not null) Tables.Note(particle);
        _hash.Add(particle?.Id ?? 0);
        return particle;
    }

    public ScriptCharacter? Character(ScriptCharacter? character)
    {
        if (character is not null) Tables.Note(character);
        _hash.Add(character?.Index ?? -1);
        return character;
    }

    public ScriptTask? Task(ScriptTask? task)
    {
        _hash.Add(task is { Alive: true } ? task.Id : 0);
        return task;
    }

    public MoveAnimation? Animation(MoveAnimation? animation)
    {
        _hash.Add(animation is null ? -1 : Tables.AnimationPlace(animation));
        return animation;
    }

    public void Rng(Random random)
    {
        var r = random as SimRandom ?? throw new SnapshotException("a plain Random in the simulation");
        foreach (int word in r.SeedArray) _hash.Add(word);
        _hash.Add(r.Inext);
        _hash.Add(r.Inextp);
    }
}
