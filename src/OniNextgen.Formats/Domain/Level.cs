namespace OniNextgen.Formats.Domain;

public sealed class LoadOptions
{
    /// <summary>Throw on any format problem instead of recording it as an issue. Unresolved placeholders never throw.</summary>
    public bool Strict { get; init; }

    /// <summary>Called with 0..1 from the loading thread.</summary>
    public Action<float>? Progress { get; init; }
}

public sealed record LoadIssue(string Message);

/// <summary>A level ready for rendering and collision. Texture slots match the level's TXMA; null = missing or undecodable.</summary>
public sealed class Level
{
    public required int Number { get; init; }
    public required string Name { get; init; }
    public required LevelGeometry Geometry { get; init; }
    public required IReadOnlyList<Texture?> Textures { get; init; }
    public required IReadOnlyList<string?> TextureNames { get; init; }
    public required IReadOnlyList<LoadIssue> Issues { get; init; }
    public required IReadOnlyList<string> UnresolvedPlaceholders { get; init; }

    /// <summary>What characters collide with (milestone 3); empty unless the loader built it.</summary>
    public LevelCollision Collision { get; init; } = LevelCollision.Empty;

    /// <summary>What shots collide with, with a texture name per triangle (milestone 4b); empty unless the loader built it.</summary>
    public ShotCollision ShotCollision { get; init; } = ShotCollision.Empty;

    /// <summary>What AI sight is stopped by (milestone 5b-1, R-SightGeometry); empty unless the loader built it.</summary>
    public SightCollision SightCollision { get; init; } = SightCollision.Empty;

    /// <summary>The env_show state the level starts with (<see cref="LevelStartScript"/>); None when no main script was found.</summary>
    public LevelStartScript StartScript { get; init; } = LevelStartScript.None;

    /// <summary>The switchable pieces (doors, script groups, breakable glass) whose quads the geometry and collision meshes keep apart.</summary>
    public LevelPieces Pieces { get; init; } = LevelPieces.Empty;

    /// <summary>The BNV rooms, their pathfinding grids and ghost-quad connections (docs/formats/ai.md §5).</summary>
    public LevelNavigation Navigation { get; init; } = LevelNavigation.Empty;

    /// <summary>The raw environment arrays (decals are projected onto them: <see cref="DecalProjector"/>).</summary>
    public EnvironmentData? Environment { get; init; }

    /// <summary>The level's own bounding box (AKEV 0x4C / 0x58, Oni units); zero for a level the loader did not read.</summary>
    public System.Numerics.Vector3 BoundsMin { get; init; }
    public System.Numerics.Vector3 BoundsMax { get; init; }

    /// <summary>The sky the level names (<see cref="SkyBoxLoader"/>); null for none.</summary>
    public SkyBox? Sky { get; init; }

    public Texture? TextureFor(int index) => (uint)index < (uint)Textures.Count ? Textures[index] : null;
}
