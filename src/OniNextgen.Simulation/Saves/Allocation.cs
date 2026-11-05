using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

// What StateTables needs to make the objects a snapshot names: each owner's constructors stay private to it.

public sealed partial class CombatWorld
{
    /// <summary>A snapshot's fighter (<see cref="StateTables"/>): made as <see cref="Spawn"/> makes it, without placing it; <paramref name="inWorld"/> false: a ghost, in no list.</summary>
    internal Fighter Allocate(int id, FighterSetup setup, int controllerSeed, int maxHealth, bool inWorld, Vector3 position = default, float facing = 0)
    {
        var settings = setup.Settings with { Seed = controllerSeed };
        var controller = new CharacterController(setup.Moves, position, facing, settings);
        var fighter = new Fighter(this, id, setup, controller, IdleBrain.Instance, 0, maxHealth);
        if (inWorld) _fighters.Add(fighter);
        return fighter;
    }

    internal WorldItem AllocateItem(int id, Weapon? weapon, PowerUpKind? powerUp)
    {
        var item = new WorldItem(id, weapon, powerUp, Vector3.Zero, float.PositiveInfinity);
        _items.Add(item);
        return item;
    }
}

public sealed partial class Fighter
{
    /// <summary>A ghost (plan, "The ghost rule"): what the code still reads through a reference to someone who left. Position and facing went to the controller's constructor in <see cref="CombatWorld.Allocate"/>: the constructor keeps a facing as given, where SetFacing would wrap it and change its bits.</summary>
    internal void Ghost(int team, int health)
    {
        Team = team;
        Health = health;
    }
}

public sealed partial class ScriptCharacters
{
    /// <summary>A snapshot's living character (<see cref="StateTables"/>): it is known before the brains are made.</summary>
    internal void AdoptRow(ScriptCharacter character) => _all.Add(character);
}

public sealed partial class WorldItem
{
    internal static WorldItem Ghost(int id, PowerUpKind? powerUp, Vector3 position) =>
        new(id, null, powerUp, position, 0) { Gone = true };
}

public sealed partial class Weapon
{
    /// <summary>A snapshot's weapon: its class and what its constructor takes; <see cref="State"/> does the rest.</summary>
    internal static Weapon Allocate(IStateVisitor v, Weapon? w)
    {
        var cls = v.WeaponClass(w?.Class);
        int magazine = v.Int(w?.Magazine ?? 0);
        bool infinite = v.Bool(w?.InfiniteAmmo ?? false);
        return w ?? new Weapon(cls, magazine, infinite);
    }
}

public sealed partial class Particle
{
    internal static Particle Ghost(int id, ParticleClass cls, Vector3 position, Vector3 offset, Fighter? attractor, long diedTick) =>
        new(id, cls, position, Quaternion.Identity, Vector3.Zero, null, null, false) { Alive = false, Offset = offset, Attractor = attractor, DiedTick = diedTick };
}

public sealed partial class ParticleWorld
{
    internal Particle Allocate(int id, ParticleClass cls, bool slot)
    {
        var p = new Particle(id, cls, Vector3.Zero, Quaternion.Identity, Vector3.Zero, null, null, slot);
        _particles.Add(p);
        return p;
    }
}
