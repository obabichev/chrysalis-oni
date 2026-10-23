using System.Buffers.Binary;
using System.Text;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

// The impact tables of level0 (docs/formats/particles.md §1.6, §7): impact types (Impt) and materials (Mtrl) with
// their parent links, the impact-effect table (BINA EINO = ONIE) and the texture → material table (BINA DBMT = TMBD).

/// <summary>An impact type: identity is its name; +0x10 links the parent impact (w1_tap → Bullet → Projectile → Damaging).</summary>
public static class Impt
{
    public static readonly Tag Id = Tag.Parse("Impt");

    /// <summary>The raw link to the parent impact (0 = none).</summary>
    public static int ReadParent(InstanceRef instance) => new InstanceReader(instance, Id).ReadInt32(0x10);
}

/// <summary>A material: identity is its name; +0x10 links the parent material (Metal → Hard → Solid → Default).</summary>
public static class Mtrl
{
    public static readonly Tag Id = Tag.Parse("Mtrl");

    /// <summary>The raw link to the parent material (0 = none).</summary>
    public static int ReadParent(InstanceRef instance) => new InstanceReader(instance, Id).ReadInt32(0x10);
}

public enum ImpactComponent { Impact, Damage, Projectile }

/// <summary>Effect modifiers; an action's ImpactModifier parameter uses the same numbers.</summary>
public enum ImpactModifier { Any, Heavy, Medium, Light }

/// <summary>
/// One particle of an impact effect. Orientation 0 unchanged, 1 reversed, 2 reflected, 3 along the surface normal
/// (R-ImpactOrient); Location 0 impact point, 1 point + normal × <see cref="Offset"/>, 3 find wall, 4 decal (Decal1/2),
/// 5 attached to the character hit.
/// </summary>
public sealed record ImpactEffectParticle(string ClassName, int Orientation, int Location, float Offset, bool Decal1, bool Decal2);

/// <summary>
/// An effect of the table: indices into <see cref="ImpactEffectTable.Impacts"/> and <see cref="ImpactEffectTable.Materials"/>;
/// Sound null when the entry has no sound record ("" when its record names no sound); <see cref="AiSound"/> the
/// record's AI noise when its AI-can-hear flag is set (an entry may make an AI noise and no audible sound: most
/// footsteps).
/// </summary>
public sealed record ImpactEffect(int Impact, int Material, ImpactComponent Component, ImpactModifier Modifier,
    string? Sound, IReadOnlyList<ImpactEffectParticle> Particles, AiSoundSpec? AiSound = null);

public sealed record ImpactEffectTable(IReadOnlyList<string> Impacts, IReadOnlyList<string> Materials,
    IReadOnlyList<ImpactEffect> Effects);

/// <summary>The impact-effect table (BINA EINO "impact_effects").</summary>
public static class Onie
{
    /// <summary>The data tag (bytes "EINO" on disk).</summary>
    public static readonly Tag DataTag = Tag.Parse("ONIE");

    private const int HeaderSize = 0x24, NameSize = 132, LookupSize = 8, ParticleSize = 84, SoundSize = 48,
        EffectSize = 20, NodeSize = 8;

    /// <summary>The sound-record flag that makes the entry an AI noise.</summary>
    public const ushort AiCanHear = 0x1;

    /// <summary>
    /// Header: tag, size, version, then counts of impacts, materials, particles, sounds, effects and material nodes;
    /// then the tables in that order (the impact lookup and material nodes are indexes we do not need).
    /// </summary>
    public static ImpactEffectTable Read(byte[] data, string context)
    {
        var d = data.AsSpan();
        if (data.Length < HeaderSize || Bina.DataTag(d) != DataTag)
            throw new OniFormatException(context, $"not a {DataTag} impact-effect table");
        var counts = new int[6];
        for (int i = 0; i < 6; i++) counts[i] = BinaryPrimitives.ReadInt32LittleEndian(d[(0x0C + 4 * i)..]);
        int impacts = counts[0], materials = counts[1], particles = counts[2], sounds = counts[3], effects = counts[4];
        long size = HeaderSize + (long)impacts * (NameSize + LookupSize) + (long)materials * NameSize +
                    (long)particles * ParticleSize + (long)sounds * SoundSize + (long)effects * EffectSize +
                    (long)counts[5] * NodeSize;
        if (counts.Any(c => c < 0) || size > data.Length)
            throw new OniFormatException(context, $"impact-effect table counts {string.Join("/", counts)} need {size} bytes, data has {data.Length}");

        int at = HeaderSize;
        var impactNames = new string[impacts];
        for (int i = 0; i < impacts; i++, at += NameSize) impactNames[i] = Text(d, at, 128);
        var materialNames = new string[materials];
        for (int i = 0; i < materials; i++, at += NameSize) materialNames[i] = Text(d, at, 128);
        at += impacts * LookupSize;
        var particleList = new ImpactEffectParticle[particles];
        for (int i = 0; i < particles; i++, at += ParticleSize)
        {
            int location = BinaryPrimitives.ReadInt32LittleEndian(d[(at + 0x48)..]);
            particleList[i] = new ImpactEffectParticle(Text(d, at, 64),
                BinaryPrimitives.ReadInt32LittleEndian(d[(at + 0x44)..]), location,
                location == 1 ? BinaryPrimitives.ReadSingleLittleEndian(d[(at + 0x4C)..]) : 0,
                location == 4 && d[at + 0x4C] != 0, location == 4 && d[at + 0x4D] != 0);
        }
        // A sound record: char[32] name, 8 bytes of run-time data, uint16 flags (0x1 AI can hear), uint16 AI sound type,
        // float AI sound radius.
        var soundNames = new string[sounds];
        var aiSounds = new AiSoundSpec?[sounds];
        for (int i = 0; i < sounds; i++, at += SoundSize)
        {
            soundNames[i] = Text(d, at, 32);
            if ((BinaryPrimitives.ReadUInt16LittleEndian(d[(at + 0x28)..]) & AiCanHear) != 0)
                aiSounds[i] = new AiSoundSpec((AiSoundType)BinaryPrimitives.ReadUInt16LittleEndian(d[(at + 0x2A)..]),
                    BinaryPrimitives.ReadSingleLittleEndian(d[(at + 0x2C)..]));
        }
        var effectList = new ImpactEffect[effects];
        for (int i = 0; i < effects; i++, at += EffectSize)
        {
            int impact = BinaryPrimitives.ReadInt16LittleEndian(d[at..]);
            int material = BinaryPrimitives.ReadInt16LittleEndian(d[(at + 2)..]);
            int count = BinaryPrimitives.ReadInt16LittleEndian(d[(at + 8)..]);
            int sound = BinaryPrimitives.ReadInt32LittleEndian(d[(at + 12)..]);
            int first = BinaryPrimitives.ReadInt32LittleEndian(d[(at + 16)..]);
            if (impact < 0 || impact >= impacts || material < 0 || material >= materials || sound < -1 || sound >= sounds ||
                count < 0 || (count > 0 && (first < 0 || first + count > particles)))
                throw new OniFormatException(context, $"impact effect {i} has an index out of range", offset: at);
            effectList[i] = new ImpactEffect(impact, material,
                (ImpactComponent)BinaryPrimitives.ReadInt16LittleEndian(d[(at + 4)..]),
                (ImpactModifier)BinaryPrimitives.ReadInt16LittleEndian(d[(at + 6)..]),
                sound < 0 ? null : soundNames[sound], count == 0 ? Array.Empty<ImpactEffectParticle>() : particleList[first..(first + count)],
                sound < 0 ? null : aiSounds[sound]);
        }
        return new ImpactEffectTable(impactNames, materialNames, effectList);
    }

    internal static string Text(ReadOnlySpan<byte> d, int at, int length)
    {
        var bytes = d.Slice(at, length);
        int end = bytes.IndexOf((byte)0);
        return Encoding.Latin1.GetString(end < 0 ? bytes : bytes[..end]);
    }
}

/// <summary>The texture → material table (BINA DBMT "TextureMaterials").</summary>
public static class Tmbd
{
    /// <summary>The data tag (bytes "DBMT" on disk).</summary>
    public static readonly Tag DataTag = Tag.Parse("TMBD");

    /// <summary>
    /// Tag, size, version (1), count, then count × (char[32] material, char[32] texture). Texture names are matched
    /// exactly: 258 names occur twice in different case with different materials (COVCRATE_4 Soft, covcrate_4 Cloth),
    /// and the level TXMP names use the table's spelling.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Read(byte[] data, string context)
    {
        var d = data.AsSpan();
        if (data.Length < 0x10 || Bina.DataTag(d) != DataTag)
            throw new OniFormatException(context, $"not a {DataTag} texture-material table");
        int count = BinaryPrimitives.ReadInt32LittleEndian(d[0x0C..]);
        if (count < 0 || 0x10 + count * 64L > data.Length)
            throw new OniFormatException(context, $"texture-material table of {count} entries exceeds the data ({data.Length} bytes)");
        var result = new Dictionary<string, string>(count, StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
            result[Onie.Text(d, 0x10 + 64 * i + 32, 32)] = Onie.Text(d, 0x10 + 64 * i, 32);
        return result;
    }
}

/// <summary>A class's body-part materials (CBPM, linked from ONCC 0xC44): 19 Mtrl links in bone order at 0x08.</summary>
public static class Cbpm
{
    public static readonly Tag Id = Tag.Parse("CBPM");

    /// <summary>The 19 material names (without the Mtrl prefix) in <see cref="Bone"/> order; a null link reads as Default.</summary>
    public static IReadOnlyList<string> ReadMaterials(LevelFiles files, InstanceRef cbpm)
    {
        var r = new InstanceReader(cbpm, Id);
        if (r.Size < 0x08 + 4 * Bones.Count) throw r.Error(0, $"instance is {r.Size} bytes, expected {0x08 + 4 * Bones.Count}");
        var names = new string[Bones.Count];
        for (int i = 0; i < Bones.Count; i++)
        {
            string? name = files.LinkedDescriptor(cbpm, r.ReadInt32(0x08 + 4 * i))?.Name;
            names[i] = name is null ? "Default" : name.StartsWith("Mtrl", StringComparison.Ordinal) ? name[4..] : name;
        }
        return names;
    }
}
