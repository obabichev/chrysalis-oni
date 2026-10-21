using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using OniNextgen.Formats.Container;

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

/// <summary>Where continues live (R-BslSave): one per level and save point, plus each level's latest save point.</summary>
public interface ICheckpointStore
{
    Checkpoint? Get(int level, int savePoint);

    /// <summary>Stores (replaces) the continue of its level and save point, which becomes the level's latest.</summary>
    void Put(Checkpoint checkpoint);

    /// <summary>The save point stored last for the level (what "Retry from last save point" loads); null when none.</summary>
    int? Latest(int level);

    /// <summary>Forgets every continue of the level.</summary>
    void Clear(int level);
}

/// <summary>Continues in memory (the default of <see cref="LevelWorldOptions.Checkpoints"/>; tests).</summary>
public sealed class MemoryCheckpointStore : ICheckpointStore
{
    private readonly SortedDictionary<(int Level, int SavePoint), Checkpoint> _points = new();
    private readonly SortedDictionary<int, int> _latest = new();

    public IEnumerable<Checkpoint> All => _points.Values;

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

    /// <summary>Sets a level's latest save point without a new continue (reading a store back).</summary>
    internal void SetLatest(int level, int savePoint) => _latest[level] = savePoint;
}

/// <summary>
/// Continues as JSON text (spec §7.30), one file per data set (<see cref="FileName"/>, in the game's user folder) so the
/// Anniversary Edition and vanilla continues never mix:
/// <c>{"version":1,"latest":{"1":5},"checkpoints":[{"level":1,"savePoint":5,"position":[x,y,z],…}]}</c>. A corrupt file
/// loads as no continues (a warning); a save writes a temporary file and moves it over the old one.
/// </summary>
public sealed class JsonCheckpointStore : ICheckpointStore
{
    public const int Version = 1;

    private readonly MemoryCheckpointStore _store = new();

    public Checkpoint? Get(int level, int savePoint) => _store.Get(level, savePoint);

    public void Put(Checkpoint checkpoint) => _store.Put(checkpoint);

    public int? Latest(int level) => _store.Latest(level);

    public void Clear(int level) => _store.Clear(level);

    /// <summary>The continue file of a data set: <c>checkpoints-ae.json</c> or <c>checkpoints-vanilla.json</c>.</summary>
    public static string FileName(DataEdition edition) =>
        edition == DataEdition.AnniversaryEdition ? "checkpoints-ae.json" : "checkpoints-vanilla.json";

    /// <summary>
    /// Reads the continue file at <paramref name="path"/>: none there is an empty store; an unreadable or corrupt one is
    /// an empty store and a <paramref name="warn"/>ing (the next save replaces it).
    /// </summary>
    public static JsonCheckpointStore Load(string path, Action<string> warn)
    {
        try
        {
            return File.Exists(path) ? Parse(File.ReadAllText(path)) : new JsonCheckpointStore();
        }
        catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException)
        {
            warn($"{path}: {e.Message}; starting without stored continues");
            return new JsonCheckpointStore();
        }
    }

    /// <summary>
    /// Writes the store to <paramref name="path"/> atomically: a uniquely named temporary file next to it, moved over the
    /// old file only once complete (a failed or concurrent save never leaves a half-written file).
    /// </summary>
    public void Save(string path)
    {
        string temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temp, ToJson());
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    /// <summary>Reads stored continues; an empty text is an empty store.</summary>
    /// <exception cref="FormatException">The text is not a continue file (anything malformed, e.g. a level number out of range).</exception>
    public static JsonCheckpointStore Parse(string json)
    {
        var store = new JsonCheckpointStore();
        if (string.IsNullOrWhiteSpace(json)) return store;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.GetProperty("version").GetInt32() != Version) throw new FormatException("unknown checkpoint file version");
            foreach (var c in root.GetProperty("checkpoints").EnumerateArray())
            {
                var p = c.GetProperty("position");
                store._store.Put(new Checkpoint(
                    c.GetProperty("level").GetInt32(), c.GetProperty("savePoint").GetInt32(),
                    new Vector3(p[0].GetSingle(), p[1].GetSingle(), p[2].GetSingle()), c.GetProperty("facing").GetSingle(),
                    c.GetProperty("health").GetInt32(), c.GetProperty("maxHealth").GetInt32(), c.GetProperty("pendingHypo").GetInt32(),
                    c.GetProperty("clips").GetInt32(), c.GetProperty("cells").GetInt32(), c.GetProperty("hypos").GetInt32(),
                    c.GetProperty("shields").GetInt32(), c.GetProperty("cloaks").GetInt32(), c.GetProperty("lsi").GetBoolean(),
                    c.GetProperty("keys").GetInt32(),
                    c.GetProperty("weapons").EnumerateArray()
                        .Select(w => new WeaponSlot(w.GetProperty("class").GetString() ?? "", w.GetProperty("magazine").GetInt32())).ToList(),
                    c.GetProperty("ignore").GetBoolean()));
            }
            foreach (var latest in root.GetProperty("latest").EnumerateObject())
                store._store.SetLatest(int.Parse(latest.Name, CultureInfo.InvariantCulture), latest.Value.GetInt32());
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException
                                       or IndexOutOfRangeException or OverflowException or ArgumentException)
        {
            throw new FormatException($"not a checkpoint file: {e.Message}", e);
        }
        return store;
    }

    /// <summary>The store as indented JSON.</summary>
    public string ToJson()
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartObject();
            w.WriteNumber("version", Version);
            w.WriteStartObject("latest");
            foreach (var (level, point) in _store.LatestByLevel) w.WriteNumber(level.ToString(CultureInfo.InvariantCulture), point);
            w.WriteEndObject();
            w.WriteStartArray("checkpoints");
            foreach (var c in _store.All)
            {
                w.WriteStartObject();
                w.WriteNumber("level", c.Level);
                w.WriteNumber("savePoint", c.SavePoint);
                w.WriteStartArray("position");
                w.WriteNumberValue(c.Position.X);
                w.WriteNumberValue(c.Position.Y);
                w.WriteNumberValue(c.Position.Z);
                w.WriteEndArray();
                w.WriteNumber("facing", c.Facing);
                w.WriteNumber("health", c.Health);
                w.WriteNumber("maxHealth", c.MaxHealth);
                w.WriteNumber("pendingHypo", c.PendingHypo);
                w.WriteNumber("clips", c.Clips);
                w.WriteNumber("cells", c.Cells);
                w.WriteNumber("hypos", c.Hypos);
                w.WriteNumber("shields", c.Shields);
                w.WriteNumber("cloaks", c.Cloaks);
                w.WriteBoolean("lsi", c.Lsi);
                w.WriteNumber("keys", c.Keys);
                w.WriteStartArray("weapons");
                foreach (var slot in c.Weapons)
                {
                    w.WriteStartObject();
                    w.WriteString("class", slot.Class);
                    w.WriteNumber("magazine", slot.Magazine);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                w.WriteBoolean("ignore", c.Ignore);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
