using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>What a challenge shape is (challenge spec §1). Every one is an axis-aligned box.</summary>
public enum ChallengeShapeKind { Floor, Wall, Box, Pillar, LowCover, Platform }

/// <summary>
/// One box of a challenge room, in Oni units (the file's metres × 10). <see cref="At"/> is the centre of its bottom face,
/// <see cref="Size"/> its full extent, <see cref="Texture"/> a TXMP name without the prefix (from the player's data) and
/// <see cref="UvScale"/> the texture's repeats per metre.
/// </summary>
public sealed record ChallengeShape(ChallengeShapeKind Kind, Vector3 At, Vector3 Size, string Texture, float UvScale, int Line)
{
    public Vector3 Min => new(At.X - Size.X / 2, At.Y, At.Z - Size.Z / 2);
    public Vector3 Max => new(At.X + Size.X / 2, At.Y + Size.Y, At.Z + Size.Z / 2);

    /// <summary>Walls, crates, pillars, low cover and platforms stand on the floor and block walking; floors are walked on.</summary>
    public bool Obstacle => Kind != ChallengeShapeKind.Floor;
}

public enum ChallengeLightKind { Ambient, Point, Sun }

/// <summary>
/// A light baked into the room's vertex colours: ambient (its colour), point (position and range in Oni units) or sun
/// (the unit direction it shines along). Colours are 0–1 per channel; their sum is clamped.
/// </summary>
public sealed record ChallengeLight(ChallengeLightKind Kind, Vector3 Color, Vector3 At, Vector3 Direction, float Range, int Line);

/// <summary>A named spot on the floor (Oni units) and a facing in degrees, as CHAR objects face (0: +Z).</summary>
public sealed record ChallengePoint(string Name, Vector3 At, float FacingDegrees, int Line);

public enum ChallengeItemKind { Weapon, Ammo, Cell, Hypo, Shield }

/// <summary>An item lying at the start (<c>item</c>) or put down after each wave (<c>restock</c>); <see cref="Weapon"/> names a weapon class.</summary>
public sealed record ChallengeItem(ChallengeItemKind Kind, string? Weapon, Vector3 At, float FacingDegrees, int Line);

/// <summary>
/// One enemy of a wave: its name (unique in the wave), class, spawn point, weapon (null: none), whether it carries the
/// wave's hypo, its CMBT and MELE ids (null: the class's defaults) and extra health.
/// </summary>
public sealed record ChallengeEnemy(string Name, string ClassName, string SpawnPoint, string? Weapon, bool Hypo, int? CombatId,
    int? MeleeId, int ExtraHealth, int Line);

/// <summary>A wave: its enemies (exactly one carries the hypo once parsed) and the pause after it, in 60 Hz ticks.</summary>
public sealed record ChallengeWave(int Number, IReadOnlyList<ChallengeEnemy> Enemies, int PauseTicks, int Line);

/// <summary>
/// A challenge level (challenge spec §1–§3), read by <see cref="ChallengeParser"/> from our own text file: the room's
/// boxes and lights, the spawn points, her start, the items, the restock spots and the waves. <see cref="HostLevel"/> is
/// the level file the textures are looked up in (then level0); <see cref="Number"/> (90 and up) seeds the AI as a level
/// number would.
/// </summary>
public sealed record ChallengeLevel(string Name, int Number, int HostLevel, Vector3 Sky, Vector3? Fog, IReadOnlyList<ChallengeShape> Shapes,
    IReadOnlyList<ChallengeLight> Lights, IReadOnlyList<ChallengePoint> SpawnPoints, ChallengePoint PlayerStart, IReadOnlyList<ChallengeItem> Items,
    IReadOnlyList<ChallengeItem> Restock, IReadOnlyList<ChallengeWave> Waves)
{
    /// <summary>Konoko's class: she starts as every story level's player does.</summary>
    public const string PlayerClass = "konoko_generic";

    /// <summary>Challenge numbers start here, past the story's levels 1–19.</summary>
    public const int FirstNumber = 90;

    /// <summary>The pause after a wave when its <c>pause</c> line is missing: 5 s (spec §2).</summary>
    public const int DefaultPauseTicks = 300;

    public ChallengePoint SpawnPoint(string name) => SpawnPoints.First(p => p.Name == name);

    /// <summary>The highest floor top (Oni units): the room's ground.</summary>
    public float FloorTop => Shapes.Where(s => s.Kind == ChallengeShapeKind.Floor).Max(s => s.Max.Y);
}
