using System.Buffers.Binary;
using System.Text;
using OniNextgen.Formats.Container;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// A snapshot's container (spec §4.4; the plan's "File format"): magic, format version, game version, level, data set, tick,
/// then named sections, then a checksum of all of it. The bytes of two equal worlds are equal.
/// </summary>
public sealed class Snapshot
{
    /// <summary>Raise it whenever what any State writes changes (<c>Format_version_moves_with_the_field_list</c> reminds you). Older files then load by their carry record (spec §6.1).</summary>
    public const int FormatVersion = 7;

    /// <summary>
    /// The oldest format version a snapshot still restores from: 6 lacks only the bodies' rest (R-BodyRest, Fighter's still ticks), which
    /// reads as awake (<see cref="StateReader.Version"/>). Older files load by their carry record.
    /// </summary>
    public const int OldestReadable = 6;

    /// <summary>The file's format version (<see cref="FormatVersion"/> for a capture).</summary>
    public int Version { get; init; } = FormatVersion;

    private static readonly byte[] Magic = "ONISNAP\n"u8.ToArray();

    public required string GameVersion { get; init; }
    public required int Level { get; init; }
    public required DataEdition Edition { get; init; }
    public required int Tick { get; init; }

    /// <summary>
    /// Ghost rows of fighters the capture wrote (gone from the world, still named by something saved). Not in the file: a parsed snapshot says
    /// 0. saves-check counts its <c>removed-fighter</c> row by it.
    /// </summary>
    public int GhostFighters { get; init; }

    /// <summary>In file order; the tags are four characters.</summary>
    public required IReadOnlyList<(string Tag, byte[] Bytes)> Sections { get; init; }

    public byte[] Section(string tag)
    {
        foreach (var (t, bytes) in Sections)
            if (t == tag) return bytes;
        throw new SnapshotException($"no section {tag}");
    }

    /// <summary>The tags of the sections whose bytes differ from <paramref name="other"/>'s: where two worlds parted.</summary>
    public IEnumerable<string> DifferingSections(Snapshot other) =>
        Sections.Zip(other.Sections).Where(p => !p.First.Bytes.SequenceEqual(p.Second.Bytes)).Select(p => p.First.Tag);

    public byte[] ToBytes()
    {
        var o = new MemoryStream();
        var w = new BinaryWriter(o, Encoding.UTF8);
        w.Write(Magic);
        w.Write(Version);
        w.Write(GameVersion);
        w.Write(Level);
        w.Write((int)Edition);
        w.Write(Tick);
        w.Write(Sections.Count);
        foreach (var (tag, bytes) in Sections)
        {
            if (tag.Length != 4 || tag.Any(c => c is < ' ' or > '~')) throw new SnapshotException($"the section tag '{tag}' is not four ASCII characters");
            w.Write(Encoding.ASCII.GetBytes(tag));
            w.Write(bytes.Length);
            w.Write(bytes);
        }
        w.Flush();
        w.Write(Checksum(o.GetBuffer().AsSpan(0, (int)o.Length)));
        w.Flush();
        return o.ToArray();
    }

    /// <exception cref="SnapshotVersionException">A good file of another format version.</exception>
    /// <exception cref="SnapshotException">Anything else wrong with it: shown as damaged, never overwritten (spec §4.4).</exception>
    public static Snapshot Parse(byte[] file)
    {
        try
        {
            if (file.Length < Magic.Length + 8 + 8 || !file.AsSpan(0, Magic.Length).SequenceEqual(Magic)) throw new SnapshotException("not a snapshot");
            int version = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(Magic.Length));
            if (version is < OldestReadable or > FormatVersion) throw new SnapshotVersionException($"format {version}, this game reads {OldestReadable} to {FormatVersion}");
            int body = file.Length - 8;
            if (Checksum(file.AsSpan(0, body)) != BinaryPrimitives.ReadUInt64LittleEndian(file.AsSpan(body))) throw new SnapshotException("its checksum is wrong");
            var r = new BinaryReader(new MemoryStream(file, 0, body), Encoding.UTF8);
            r.ReadBytes(Magic.Length + 4);
            string game = r.ReadString();
            int level = r.ReadInt32();
            var edition = (DataEdition)r.ReadInt32();
            int tick = r.ReadInt32();
            int count = r.ReadInt32();
            // Each section takes at least 8 bytes, so a count the bytes cannot hold is a lie, and no list is sized by it.
            if (count < 0 || count > (body - r.BaseStream.Position) / 8) throw new SnapshotException($"{count} sections in {body - r.BaseStream.Position} bytes");
            var sections = new List<(string, byte[])>();
            for (int i = 0; i < count; i++)
            {
                var tagBytes = r.ReadBytes(4);
                if (tagBytes.Length != 4 || tagBytes.Any(b => b is < 32 or > 126)) throw new SnapshotException("a section tag is not four ASCII characters");
                int length = r.ReadInt32();
                if (length < 0 || length > body - r.BaseStream.Position) throw new SnapshotException($"a section of {length} bytes with {body - r.BaseStream.Position} left");
                sections.Add((Encoding.ASCII.GetString(tagBytes), r.ReadBytes(length)));
            }
            if (r.BaseStream.Position != body) throw new SnapshotException($"{body - r.BaseStream.Position} bytes after the last section");
            return new Snapshot { GameVersion = game, Level = level, Edition = edition, Tick = tick, Sections = sections, Version = version };
        }
        catch (Exception e) when (e is EndOfStreamException or ArgumentException or IOException or OverflowException or FormatException or OutOfMemoryException)
        {
            throw new SnapshotException($"it does not read: {e.Message}");
        }
    }

    private static ulong Checksum(ReadOnlySpan<byte> bytes)
    {
        ulong h = 14695981039346656037;
        foreach (byte b in bytes) h = (h ^ b) * 1099511628211;
        return h;
    }
}
