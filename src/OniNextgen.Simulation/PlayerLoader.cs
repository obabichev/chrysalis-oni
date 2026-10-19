using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>Everything Play needs about a level's player start: where, which class, its moves, air and combat numbers.</summary>
public sealed class PlayerSetup
{
    public required CharacterPlacement Placement { get; init; }
    public required CombatClass Class { get; init; }

    /// <summary>The level's placed weapons (WEAP) and power-ups (PWRU), for <see cref="LevelItems.Populate"/>.</summary>
    public IReadOnlyList<WeaponPlacement> Weapons { get; init; } = Array.Empty<WeaponPlacement>();
    public IReadOnlyList<PowerUpPlacement> PowerUps { get; init; } = Array.Empty<PowerUpPlacement>();

    public Character Character => Class.Character;
    public MovementSet Moves => Class.Moves;
    public AirPhysics Air => Class.Air;

    /// <summary>The placement's facing in radians (forward = (sin, 0, cos), like <see cref="CharacterPlacement.Forward"/>).</summary>
    public float Facing => Placement.FacingDegrees * MathF.PI / 180f;

    public ControllerSettings Settings => Class.Settings;

    /// <summary>The player's starting health: the class's base health plus the placement's extra health.</summary>
    public int Health => Class.Stats.Health + Placement.AdditionalHealth;

    /// <summary>
    /// A controller at the player start, or at <paramref name="position"/> facing <paramref name="facing"/> (radians) when given;
    /// the caller puts it on the floor (<see cref="CharacterController.PlaceOnFloor"/>).
    /// </summary>
    public CharacterController CreateController(System.Numerics.Vector3? position = null, float? facing = null) =>
        new(Moves, position ?? Placement.Position, facing ?? Facing, Settings);
}

public static class PlayerLoader
{
    /// <summary>
    /// The level's player start (the CHAR placement with the IsPlayer flag) with its class, animations, air constants and
    /// combat numbers, and the level's placed weapons and power-ups, loaded while the level's files are open. Null when
    /// the level has no player start or its class resolves nowhere. Format errors propagate (the caller decides whether
    /// Play is possible).
    /// </summary>
    public static PlayerSetup? Load(GameData data, int level, LoadOptions? options = null)
    {
        using var files = data.OpenLevel(level);
        var placement = PlacementLoader.Read(files.Level).FirstOrDefault(p => p.IsPlayer);
        if (placement is null) return null;
        if (CharacterLoader.Find(files, placement.ClassName) is not { } oncc) return null;
        return new PlayerSetup
        {
            Placement = placement, Class = CombatClassLoader.Load(files, oncc, options),
            Weapons = PlacementLoader.ReadWeapons(files.Level), PowerUps = PlacementLoader.ReadPowerUps(files.Level),
        };
    }
}
