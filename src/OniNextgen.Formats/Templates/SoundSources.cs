using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

// Where the data names game sounds besides the scripts (docs/formats/sound.md §4, §7): placed sound volumes (OBJC
// SNDG), the per-variant sound-animation tables (BINA SABD) and the game-settings event sounds (ONGS).

/// <summary>A placed sound volume's shape (sound.md §4).</summary>
public enum SoundVolumeShape
{
    Box,
    Sphere,
}

/// <summary>
/// A placed sound volume (SNDG, R-PlacedVolumes): plays <see cref="Ambient"/> while the listener is inside the box
/// (<see cref="BoxMin"/>..<see cref="BoxMax"/>, relative to <see cref="Position"/>, world units) or within the sphere's
/// outer radius (<see cref="InnerRadius"/>/<see cref="OuterRadius"/> in sound units: × 3 for world units).
/// </summary>
public sealed record PlacedSound(uint ObjectId, Vector3 Position, Vector3 Rotation, string Ambient, SoundVolumeShape Shape,
    Vector3 BoxMin, Vector3 BoxMax, float InnerRadius, float OuterRadius, float Volume, float Pitch);

public static class PlacedSounds
{
    public static readonly Tag Id = Tag.Parse("SNDG");
    public static readonly Tag BoxTag = Tag.Parse("VLME"), SphereTag = Tag.Parse("SPHR");

    /// <summary>The level BINA holding the SNDG object list.</summary>
    public const string BinaryName = "BINACJBOSound";

    /// <summary>Bytes from the type tag to the end of the parameters (the record is 0x68 bytes in all data).</summary>
    public const int Size = 0x68;

    /// <summary>
    /// Reads a SNDG object: char[32] ambient at 0x24, the shape tag at 0x44, then the shape (box: min and max, 24 bytes;
    /// sphere: inner and outer radius, 8 bytes) immediately followed by volume and pitch.
    /// </summary>
    public static PlacedSound Read(ObjcObject o, string context)
    {
        if (o.Type != Id) throw new OniFormatException(context, $"object {o.Id} is a {o.Type}, expected {Id}");
        if (o.Data.Length < Size)
            throw new OniFormatException(context, $"SNDG object {o.Id} has {o.Data.Length} bytes, expected at least {Size}");
        var d = o.Data.AsSpan();
        var bytes = d.Slice(0x24, 32);
        int end = bytes.IndexOf((byte)0);
        string ambient = Encoding.Latin1.GetString(end < 0 ? bytes : bytes[..end]);
        var shapeTag = new Tag(BinaryPrimitives.ReadUInt32LittleEndian(d[0x44..]));
        if (shapeTag == BoxTag)
            return new PlacedSound(o.Id, o.Position, o.Rotation, ambient, SoundVolumeShape.Box, Objc.ReadVector3(d, 0x48),
                Objc.ReadVector3(d, 0x54), 0, 0, F32(d, 0x60), F32(d, 0x64));
        if (shapeTag == SphereTag)
            return new PlacedSound(o.Id, o.Position, o.Rotation, ambient, SoundVolumeShape.Sphere, Vector3.Zero, Vector3.Zero,
                F32(d, 0x48), F32(d, 0x4C), F32(d, 0x50), F32(d, 0x54));
        throw new OniFormatException(context, $"SNDG object {o.Id} has an unknown volume type {shapeTag}");
    }

    private static float F32(ReadOnlySpan<byte> d, int at) => BinaryPrimitives.ReadSingleLittleEndian(d[at..]);

    /// <summary>Every SNDG object of a level file in file order; empty when the level has none.</summary>
    public static IReadOnlyList<PlacedSound> ReadAll(InstanceFile level)
    {
        if (!level.TryFind(BinaryName, out int index)) return Array.Empty<PlacedSound>();
        var bina = new InstanceRef(level, index);
        string context = $"{level.FileName} #{index} {bina.Tag} {BinaryName}";
        return Objc.Parse(Bina.ReadData(bina), context).Objects.Where(o => o.Type == Id).Select(o => Read(o, context)).ToList();
    }
}

/// <summary>
/// One sound-animation assignment (SASA): at <see cref="Frame"/> of an animation of sound type <see cref="Type"/>
/// (<c>Punch</c>, <c>Kick</c>, …, or <c>Animation</c> with the TRAM name in <see cref="Animation"/>) and modifier
/// <see cref="Modifier"/> (<c>Any</c>, <c>Heavy Damage</c>, …), play the impulse <see cref="Impulse"/>.
/// </summary>
public sealed record SoundAnimationEntry(int Frame, string Modifier, string Type, string Animation, string Impulse);

/// <summary>A character variant's sound-animation table (BINA SABD), named by the variant (<c>Konoko</c>, <c>Any</c>, …).</summary>
public sealed record SoundAnimationTable(string Variant, IReadOnlyList<SoundAnimationEntry> Entries);

/// <summary>
/// The sound-animation tables (sound.md §7): BINAs named <c>BINADBAS&lt;variant&gt;</c> whose data is a chunk list,
/// each chunk a 4-character tag and an int32 size: <c>DBAS</c> (the whole table), <c>SAFT</c> (int32 version),
/// <c>SAVT</c> (char[32] variant), then <c>SASA</c> chunks (int32 frame, char[32] modifier, type, animation, impulse).
/// The tags are stored as plain characters in that order.
/// </summary>
public static class Sabd
{
    /// <summary>The BINA name prefix of the tables.</summary>
    public const string BinaryPrefix = "BINADBAS";

    public static SoundAnimationTable Read(byte[] data, string context)
    {
        var d = data.AsSpan();
        int at = 0;
        Chunk(d, ref at, "DBAS", context);
        Chunk(d, ref at, "SAFT", context);
        at += 4;   // version
        Chunk(d, ref at, "SAVT", context);
        if (at + 32 > d.Length) throw new OniFormatException(context, "SABD variant name runs past the data");
        string variant = Text(d, at);
        at += 32;
        var entries = new List<SoundAnimationEntry>();
        while (at < d.Length)
        {
            Chunk(d, ref at, "SASA", context);
            if (at + 132 > d.Length) throw new OniFormatException(context, $"SABD assignment at 0x{at:X} runs past the data");
            entries.Add(new SoundAnimationEntry(BinaryPrimitives.ReadInt32LittleEndian(d[at..]), Text(d, at + 4),
                Text(d, at + 36), Text(d, at + 68), Text(d, at + 100)));
            at += 132;
        }
        return new SoundAnimationTable(variant, entries);
    }

    /// <summary>Every table of a file (level0), in instance order.</summary>
    public static IReadOnlyList<SoundAnimationTable> ReadAll(InstanceFile level0)
    {
        var result = new List<SoundAnimationTable>();
        foreach (var d in level0.Instances)
        {
            if (d.Tag != Bina.Id || d.IsPlaceholder || d.Name is null || !d.Name.StartsWith(BinaryPrefix, StringComparison.Ordinal)) continue;
            result.Add(Read(Bina.ReadData(new InstanceRef(level0, d.Index)), $"{level0.FileName} #{d.Index} {d.Name}"));
        }
        return result;
    }

    /// <summary>Checks the chunk tag at <paramref name="at"/> and steps over the tag and its size.</summary>
    private static void Chunk(ReadOnlySpan<byte> d, ref int at, string tag, string context)
    {
        if (at + 8 > d.Length) throw new OniFormatException(context, $"SABD ends at {d.Length} bytes, expected {tag}");
        string found = Encoding.Latin1.GetString(d.Slice(at, 4));
        if (found != tag) throw new OniFormatException(context, $"SABD has {found} at 0x{at:X}, expected {tag}");
        at += 8;
    }

    private static string Text(ReadOnlySpan<byte> d, int at)
    {
        var bytes = d.Slice(at, 32);
        int end = bytes.IndexOf((byte)0);
        return Encoding.Latin1.GetString(end < 0 ? bytes : bytes[..end]);
    }
}

/// <summary>
/// Character variants (ONCV: 0x08 link to the parent variant): the chain a character's sound-animation lookup walks
/// when its own variant's table has nothing (sound.md §7 "character sound rules").
/// </summary>
public static class CharacterVariants
{
    public static readonly Tag Id = Tag.Parse("ONCV");

    /// <summary>Every variant of a file by name without the ONCV prefix, with its parent's name (null for the root).</summary>
    public static IReadOnlyDictionary<string, string?> ReadParents(InstanceFile file)
    {
        var files = new LevelFiles(file, file);
        var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in file.Instances)
        {
            if (d.Tag != Id || d.IsPlaceholder || d.Name is not { Length: > 4 } name) continue;
            var instance = new InstanceRef(file, d.Index);
            var parent = files.LinkedDescriptor(instance, new InstanceReader(instance, Id).ReadInt32(0x08))?.Name;
            result.TryAdd(name[4..], parent is { Length: > 4 } ? parent[4..] : null);
        }
        return result;
    }

    /// <summary>ONCV instances end at 0x4C: the parent link at 0x08, the variant's name at 0x0C and its upgrade's at 0x2C.</summary>
    public const int Size = 0x4C;

    /// <summary>
    /// Every variant of a file that is not a placeholder (characters.md "ONCV"): its instance name without the prefix, its
    /// parent's, its own name (0x0C, OniSplit's CharacterClass; "striker_easy") and the name of the variant its classes
    /// become on Hard for UpgradeDifficulty placements (0x2C, OniSplit's CharacterClassHard; "striker_med", "" = none).
    /// </summary>
    public static IReadOnlyList<CharacterVariant> Read(InstanceFile file)
    {
        var files = new LevelFiles(file, file);
        var result = new List<CharacterVariant>();
        foreach (var d in file.Instances)
        {
            if (d.Tag != Id || d.IsPlaceholder || d.Name is not { Length: > 4 } name) continue;
            var instance = new InstanceRef(file, d.Index);
            var r = new InstanceReader(instance, Id);
            if (r.Size < Size) throw r.Error(0, $"instance is {r.Size} bytes, expected 0x{Size:X}");
            var parent = files.LinkedDescriptor(instance, r.ReadInt32(0x08))?.Name;
            result.Add(new CharacterVariant(name[4..], parent is { Length: > 4 } ? parent[4..] : null, r.ReadFixedString(0x0C, 32),
                r.ReadFixedString(0x2C, 32)));
        }
        return result;
    }
}

/// <summary>An ONCV character variant (<see cref="CharacterVariants.Read"/>); names without the ONCV prefix.</summary>
public sealed record CharacterVariant(string Name, string? Parent, string VariantName, string UpgradeName);

/// <summary>
/// The game events with a sound slot in ONGS (sound.md §7); the value is the slot. Door success, door unlock, health
/// full and the timer's tick and success have empty slots in both data sets.
/// </summary>
public enum GameSoundEvent
{
    DoorSuccess = 0, DoorFail = 1, DoorLock = 2, DoorUnlock = 3, UseHypo = 4, HealthFull = 5, InventoryFail = 6,
    ReceiveAmmo = 7, ReceiveCell = 8, ReceiveHypo = 9, ReceiveLsi = 10, Compass = 11, ObjectiveNew = 12,
    ObjectivePrompt = 13, ObjectiveComplete = 14, Autosave = 15, TimerTick = 16, TimerSuccess = 17,
}

/// <summary>The 18 event impulse names and 5 condition ambient names of the game settings, by slot ("" = none).</summary>
public sealed record GameEventSounds(IReadOnlyList<string> Events, IReadOnlyList<string> Conditions)
{
    public static readonly GameEventSounds Empty = new(Enumerable.Repeat("", 18).ToArray(), Enumerable.Repeat("", 5).ToArray());

    /// <summary>The impulse of an event; null when its slot is empty.</summary>
    public string? Of(GameSoundEvent e) => (int)e < Events.Count && Events[(int)e].Length > 0 ? Events[(int)e] : null;
}

public static class GameSettingsSounds
{
    public static readonly Tag Id = Tag.Parse("ONGS");

    /// <summary>The settings instance of level0.</summary>
    public const string InstanceName = "ONGSgame_settings";

    public const int EventCount = 18, ConditionCount = 5;

    /// <summary>Reads the event impulses (0x7D8, 18 × char[32]) and condition ambients (0xA18, 5 × char[32]).</summary>
    public static GameEventSounds Read(InstanceFile level0)
    {
        if (!level0.TryFind(InstanceName, out int index))
            throw new OniFormatException(level0.FileName, $"{InstanceName} is missing");
        var r = new InstanceReader(new InstanceRef(level0, index), Id);
        var events = new string[EventCount];
        for (int i = 0; i < EventCount; i++) events[i] = r.ReadFixedString(0x7D8 + i * 32, 32);
        var conditions = new string[ConditionCount];
        for (int i = 0; i < ConditionCount; i++) conditions[i] = r.ReadFixedString(0xA18 + i * 32, 32);
        return new GameEventSounds(events, conditions);
    }
}
