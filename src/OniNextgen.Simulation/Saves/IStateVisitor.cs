using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// The visitor every owner of state takes (mid-level saves spec §4.1). Implementations: <see cref="StateWriter"/>,
/// <see cref="StateReader"/>, <see cref="StateHashVisitor"/>. References go by id through <see cref="Tables"/>; the plan's
/// ghost rule covers someone who has left the world. The composite values are in <see cref="StateVisit"/>.
/// </summary>
public interface IStateVisitor : IScriptStateVisitor
{
    /// <summary>The world's id tables and static lookups (doors, classes, animations).</summary>
    StateTables Tables { get; }

    Fighter? Fighter(Fighter? fighter);
    WorldItem? Item(WorldItem? item);
    Particle? Particle(Particle? particle);
    ScriptCharacter? Character(ScriptCharacter? character);

    /// <summary>A kept task by id; a task no longer alive reads back as null.</summary>
    ScriptTask? Task(ScriptTask? task);

    /// <summary>Any fighter's animation, base, overlay or script, by its place in <see cref="StateTables"/>.</summary>
    MoveAnimation? Animation(MoveAnimation? animation);

    /// <summary>A generator's whole state, in place. A plain <see cref="Random"/> here is a bug: a construction site was missed.</summary>
    void Rng(Random random);
}
