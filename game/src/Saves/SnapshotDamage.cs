using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using OniNextgen.Simulation;

namespace OniNextgen.Game.Saves;

/// <summary>
/// What a menu run does to a save on disk to see the game cope (Task 12; the menu step <c>damage</c>): the ways a file goes bad
/// that the game must survive (spec §4.4, §6, §6.1).
/// </summary>
public enum SnapshotDamage
{
    /// <summary>Not a snapshot at all: a disk error, a truncated copy.</summary>
    Garbage,

    /// <summary>A good container and checksum, one section a byte short: it parses, and the world refuses it.</summary>
    Section,

    /// <summary>Another format version (spec §6.1): the carry record is what is left of it.</summary>
    Older,

    /// <summary>A good snapshot of another level whose carry record is lost (it lists as level 0).</summary>
    OtherLevel,

    /// <summary>The carry record does not read; the snapshot is good.</summary>
    Carry,
}

/// <summary>Applies a <see cref="SnapshotDamage"/> to a save's files. Pure file work, no Godot types: the tests use it too.</summary>
public static class SnapshotDamages
{
    /// <summary>The carry record beside a snapshot (as <see cref="SnapshotFiles"/> names it).</summary>
    public static string CarryPath(string snapshotPath) => Path.ChangeExtension(snapshotPath, null) + ".carry.json";

    public static void Apply(string path, SnapshotDamage damage)
    {
        switch (damage)
        {
            case SnapshotDamage.Garbage:
                File.WriteAllBytes(path, Enumerable.Repeat((byte)0x5A, 64).ToArray());
                break;
            case SnapshotDamage.Section:
            {
                var s = Snapshot.Parse(File.ReadAllBytes(path));
                // The first section after the rows that has bytes loses its last one: the reader runs out inside it.
                int at = s.Sections.Select((x, i) => (x, i)).First(p => p.x.Tag != "ROWS" && p.x.Bytes.Length > 0).i;
                var sections = s.Sections.Select((x, i) => i == at ? (x.Tag, x.Bytes[..^1]) : x).ToList();
                File.WriteAllBytes(path, new Snapshot { GameVersion = s.GameVersion, Level = s.Level, Edition = s.Edition, Tick = s.Tick, Sections = sections, Version = s.Version }.ToBytes());
                break;
            }
            case SnapshotDamage.Older:
            {
                var bytes = File.ReadAllBytes(path);
                // The version follows the 8-byte magic; the reader asks it before the checksum.
                BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), Snapshot.OldestReadable - 1);
                File.WriteAllBytes(path, bytes);
                break;
            }
            case SnapshotDamage.OtherLevel:
            {
                var s = Snapshot.Parse(File.ReadAllBytes(path));
                File.WriteAllBytes(path, new Snapshot { GameVersion = s.GameVersion, Level = s.Level == 1 ? 2 : s.Level - 1, Edition = s.Edition, Tick = s.Tick, Sections = s.Sections, Version = s.Version }.ToBytes());
                File.Delete(CarryPath(path));
                break;
            }
            case SnapshotDamage.Carry:
                File.WriteAllText(CarryPath(path), "{\"level\": ");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(damage), damage, null);
        }
    }
}
