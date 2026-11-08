using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>A weapon of a continue: its class (the ONWC name, e.g. <c>w1_tap</c>) and the shots in its magazine.</summary>
public sealed record WeaponSlot(string Class, int Magazine);

/// <summary>
/// A continue (R-BslSave; bsl.md §8.1): where the player stood at <c>save_game</c> and what she had. <see cref="Health"/>
/// already includes the hypo still healing (<see cref="PendingHypo"/>, kept for reference), as the original stored it;
/// <see cref="Keys"/> is kept for the format (our characters carry no keys). An <see cref="Ignore"/> continue restores
/// nothing (level 1's built-in save point 1).
/// </summary>
public sealed record Checkpoint(int Level, int SavePoint, Vector3 Position, float Facing, int Health, int MaxHealth, int PendingHypo,
    int Clips, int Cells, int Hypos, int Shields, int Cloaks, bool Lsi, int Keys, IReadOnlyList<WeaponSlot> Weapons, bool Ignore)
{
    /// <summary>The continue a level has before anything is saved: level 1's save point 1 ("skip the training") restores nothing [L].</summary>
    public static Checkpoint? BuiltIn(int level, int savePoint) => level == 1 && savePoint == 1
        ? new Checkpoint(1, 1, Vector3.Zero, 0, 0, 0, 0, 0, 0, 0, 0, 0, false, 0, Array.Empty<WeaponSlot>(), Ignore: true)
        : null;

    public bool Equals(Checkpoint? other) =>
        other is not null && (Level, SavePoint, Position, Facing, Health, MaxHealth, PendingHypo, Clips, Cells, Hypos, Shields, Cloaks, Lsi, Keys, Ignore)
            == (other.Level, other.SavePoint, other.Position, other.Facing, other.Health, other.MaxHealth, other.PendingHypo, other.Clips,
                other.Cells, other.Hypos, other.Shields, other.Cloaks, other.Lsi, other.Keys, other.Ignore)
        && Weapons.SequenceEqual(other.Weapons);

    public override int GetHashCode() => HashCode.Combine(Level, SavePoint, Position, Health);
}

/// <summary>
/// Where continues live (R-BslSave): one per level and save point, plus each level's latest save point. Development only since
/// the mid-level saves (spec §7): <c>--from-save</c>, <c>--drive</c>, <c>--fights</c> and <c>--saves</c> enter a level's late parts
/// through them (<see cref="LevelWorldOptions.ScriptSavePoints"/>); a story game keeps none.
/// </summary>
public interface ICheckpointStore
{
    Checkpoint? Get(int level, int savePoint);

    /// <summary>Stores (replaces) the continue of its level and save point, which becomes the level's latest.</summary>
    void Put(Checkpoint checkpoint);

    /// <summary>The save point stored last for the level (what a developer run's death screen retries from); null when none.</summary>
    int? Latest(int level);

    /// <summary>Forgets every continue of the level.</summary>
    void Clear(int level);
}

/// <summary>
/// Continues and story flags in memory (the default of <see cref="LevelWorldOptions.Checkpoints"/> and
/// <see cref="LevelWorldOptions.StoryFlags"/>; developer runs, tests).
/// </summary>
public sealed class MemoryCheckpointStore : ICheckpointStore, IStoryFlags
{
    private readonly SortedDictionary<(int Level, int SavePoint), Checkpoint> _points = new();
    private readonly SortedDictionary<int, int> _latest = new();
    private readonly SortedDictionary<string, int> _flags = new(StringComparer.Ordinal);

    public IEnumerable<Checkpoint> All => _points.Values;

    /// <summary>Every story flag set, by name.</summary>
    public IReadOnlyDictionary<string, int> StoryFlags => _flags;

    public int StoryFlag(string name) => _flags.GetValueOrDefault(name);

    public void SetStoryFlag(string name, int value) => _flags[name] = value;

    public IReadOnlyDictionary<int, int> LatestByLevel => _latest;

    public Checkpoint? Get(int level, int savePoint) => _points.GetValueOrDefault((level, savePoint));

    public void Put(Checkpoint checkpoint)
    {
        _points[(checkpoint.Level, checkpoint.SavePoint)] = checkpoint;
        _latest[checkpoint.Level] = checkpoint.SavePoint;
    }

    public int? Latest(int level) => _latest.TryGetValue(level, out int point) ? point : null;

    public void Clear(int level)
    {
        foreach (var key in _points.Keys.Where(k => k.Level == level).ToList()) _points.Remove(key);
        _latest.Remove(level);
    }
}
