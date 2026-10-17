using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>What a fighter is made of: its animations, combat numbers and controller settings.</summary>
public sealed class FighterSetup
{
    public required string Name { get; init; }
    public required MovementSet Moves { get; init; }
    public CombatStats Stats { get; init; } = CombatStats.Konoko;
    public ControllerSettings Settings { get; init; } = new();

    /// <summary>The bone spheres the hit test uses (R-HitTest).</summary>
    public required IHitShape Shape { get; init; }

    public static FighterSetup From(CombatClass c) => new()
    {
        Name = c.Name, Moves = c.Moves, Stats = c.Stats, Settings = c.Settings,
        Shape = new PosedHitShape(c.Character.Body, c.Character.BodyScale),
    };
}

/// <summary>
/// One character in a <see cref="CombatWorld"/> (spec §3.1): a movement controller plus health, team, brain and the
/// combat state the world's rules keep. Positions are feet positions in Oni units.
/// </summary>
public sealed class Fighter
{
    internal Fighter(CombatWorld world, int id, FighterSetup setup, CharacterController controller, IBrain brain, int team, int health)
    {
        World = world;
        Id = id;
        Setup = setup;
        Controller = controller;
        Brain = brain;
        Team = team;
        Health = MaxHealth = health;
        Attacks = new AttackControl(this);
    }

    public CombatWorld World { get; }

    /// <summary>Unique within its world, in spawn order.</summary>
    public int Id { get; }
    public FighterSetup Setup { get; }
    public string Name => Setup.Name;
    public CombatStats Stats => Setup.Stats;
    public CharacterController Controller { get; }
    public MovementSet Moves => Controller.Moves;
    public IHitShape Shape => Setup.Shape;
    public IBrain Brain { get; set; }

    /// <summary>Fighters of the same team never attack each other on purpose (brains use it; hits ignore it).</summary>
    public int Team { get; }

    public int Health { get; internal set; }
    public int MaxHealth { get; }
    public bool Alive => Health > 0;

    /// <summary>Punch and kick presses, combos and pauses.</summary>
    public AttackControl Attacks { get; }

    /// <summary>The last hit this fighter dealt or took, for the overlay and the hit flash.</summary>
    public HitEvent? LastHit { get; internal set; }

    /// <summary>The intent of the last tick, and the soft-lock target it named (living, not itself).</summary>
    public CombatIntent Intent { get; private set; }
    public Fighter? Target { get; private set; }

    public Vector3 Position => Controller.Position;
    public float Facing => Controller.Facing;
    public Vector2 Ground => new(Position.X, Position.Z);
    public Vector2 Forward => new(MathF.Sin(Facing), MathF.Cos(Facing));

    /// <summary>Character collision (vertical cylinders): living fighters collide; the dead do not (R-Death).</summary>
    public bool Collides => Alive;

    /// <summary>The horizontal direction from this fighter to <paramref name="other"/> (not normalised).</summary>
    public Vector2 Toward(Fighter other) => other.Ground - Ground;

    /// <summary>Angle (radians, 0..π) between this fighter's facing and the direction to <paramref name="other"/>.</summary>
    public float BearingTo(Fighter other)
    {
        var to = Toward(other);
        if (to.LengthSquared() < 1e-8f) return 0;
        return MathF.Acos(Math.Clamp(Vector2.Dot(Vector2.Normalize(to), Forward), -1, 1));
    }

    private MovementIntent _move;

    /// <summary>First phase of a tick: take the intent (facing the target when it has one) and serve attack input.</summary>
    internal void Prepare(CombatIntent intent)
    {
        Intent = intent;
        Target = intent.Target is { } t && t != this && t.Alive ? t : null;
        _move = intent.Move;
        if (Target is { } target && _move.Face is null) _move = _move with { Face = Toward(target) };
        Attacks.Update(intent, _move);
    }

    /// <summary>Second phase: the controller moves the fighter through the level.</summary>
    internal void Move() => Controller.Step(_move, World.Level);

    public override string ToString() => $"{Name}#{Id}";
}
