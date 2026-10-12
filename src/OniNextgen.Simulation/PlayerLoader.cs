using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>Everything Play needs about a level's player start: where, which class, its moves and air constants.</summary>
public sealed class PlayerSetup
{
    public required CharacterPlacement Placement { get; init; }
    public required Character Character { get; init; }
    public required MovementSet Moves { get; init; }
    public required AirPhysics Air { get; init; }

    /// <summary>The placement's facing in radians (forward = (sin, 0, cos), like <see cref="CharacterPlacement.Forward"/>).</summary>
    public float Facing => Placement.FacingDegrees * MathF.PI / 180f;

    public ControllerSettings Settings => new() { Air = Air, BodyScale = Character.BodyScale };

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
    /// The level's player start (the CHAR placement with the IsPlayer flag) with its class, movement animations and air
    /// constants, loaded while the level's files are open. Null when the level has no player start or its class resolves
    /// nowhere. Format errors propagate (the caller decides whether Play is possible).
    /// </summary>
    public static PlayerSetup? Load(GameData data, int level, LoadOptions? options = null)
    {
        using var files = data.OpenLevel(level);
        var placement = PlacementLoader.Read(files.Level).FirstOrDefault(p => p.IsPlayer);
        if (placement is null) return null;
        if (CharacterLoader.Find(files, placement.ClassName) is not { } oncc) return null;
        var character = CharacterLoader.Load(files, oncc, options);
        return new PlayerSetup
        {
            Placement = placement,
            Character = character,
            Moves = MovementSet.Load(character.Animations),
            Air = AirPhysics.From(Oncc.ReadAir(oncc)),
        };
    }
}
