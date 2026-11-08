using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Game.Saves;

public enum SnapshotKind { Rolling, LevelStart, Suspend }

/// <summary>One save on disk. <see cref="Carry"/> null: the carry record is missing or does not read, and the snapshot may still load.</summary>
public sealed record SnapshotEntry(SnapshotKind Kind, string Path, CarryRecord? Carry, int Level, int Sequence);

/// <summary>What a look at a save's file finds: it loads, it is sound but of another format version (spec §6.1), or it does not read.</summary>
public enum SnapshotCondition { Good, OlderVersion, Damaged }

/// <summary>
/// A slot's snapshot files (plan, "File format"): the last rolling autosaves, each level's first, the suspend save. Writes are
/// atomic and on a background task; a failure warns and leaves what was there. A file that does not read is kept on disk for
/// the player to report, and passed over. Pure System.IO (no Godot types) so the tests can compile it.
/// </summary>
public sealed class SnapshotFiles(string folder, Action<string> warn)
{
    private const string Extension = ".snap", CarryExtension = ".carry.json", SuspendName = "suspend";
    private Task _writing = Task.CompletedTask;
    private readonly object _gate = new();

    public string Folder { get; } = folder;

    /// <summary>Removes what an interrupted write left. Call at the first read.</summary>
    public void CleanUp()
    {
        if (!Directory.Exists(Folder)) return;
        foreach (string temp in Directory.GetFiles(Folder, "*.tmp"))
        {
            try
            {
                File.Delete(temp);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                warn($"{temp}: {e.Message}");
            }
        }
    }

    /// <summary>Everything on disk, newest rolling first. A missing folder, or one that cannot be listed (with a warning), is no saves.</summary>
    public IReadOnlyList<SnapshotEntry> List()
    {
        if (!Directory.Exists(Folder)) return Array.Empty<SnapshotEntry>();
        string[] paths;
        try
        {
            paths = Directory.GetFiles(Folder, "*" + Extension);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A synced or external folder, a permissions change: as no saves (a death then goes to the level's start), never a stuck fade (final review minor 7).
            warn($"{Folder}: {e.Message}; listed as no saves");
            return Array.Empty<SnapshotEntry>();
        }
        var result = new List<SnapshotEntry>();
        foreach (string path in paths)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            var carry = ReadCarry(path);
            if (name == SuspendName) result.Add(new SnapshotEntry(SnapshotKind.Suspend, path, carry, carry?.Level ?? 0, 0));
            else if (name.StartsWith("auto-", StringComparison.Ordinal) && int.TryParse(name.AsSpan(5), NumberStyles.None, CultureInfo.InvariantCulture, out int seq))
                result.Add(new SnapshotEntry(SnapshotKind.Rolling, path, carry, carry?.Level ?? 0, seq));
            else if (name.StartsWith("level-", StringComparison.Ordinal) && int.TryParse(name.AsSpan(6), NumberStyles.None, CultureInfo.InvariantCulture, out int level))
                result.Add(new SnapshotEntry(SnapshotKind.LevelStart, path, carry, level, 0));
        }
        return result.OrderBy(e => e.Kind).ThenByDescending(e => e.Sequence).ThenBy(e => e.Level).ToList();
    }

    /// <summary>The rolling autosaves, newest first.</summary>
    public IReadOnlyList<SnapshotEntry> Rolling() => List().Where(e => e.Kind == SnapshotKind.Rolling).ToList();

    /// <summary>The pause menu's "Earlier autosave" (spec §6): the rolling autosaves but the newest, newest first.</summary>
    public IReadOnlyList<SnapshotEntry> Earlier() => Rolling().Skip(1).ToList();

    /// <summary>Reads and parses the file at <paramref name="path"/>; it stays as it is whatever it holds.</summary>
    public static SnapshotCondition Examine(string path)
    {
        try
        {
            Snapshot.Parse(File.ReadAllBytes(path));
            return SnapshotCondition.Good;
        }
        catch (SnapshotVersionException)
        {
            return SnapshotCondition.OlderVersion;
        }
        catch (Exception e) when (e is SnapshotException or IOException or UnauthorizedAccessException)
        {
            return SnapshotCondition.Damaged;
        }
    }

    /// <summary>
    /// Queues a write and returns at once; the capture was already made on the main thread (spec §8.8). <paramref name="written"/>
    /// is called once both files are on disk, on the writing task (never after a failure): the checkpoint message waits for it.
    /// </summary>
    public void Write(SnapshotKind kind, int level, byte[] snapshot, CarryRecord carry, int keepRolling, Action? written = null)
    {
        lock (_gate)
            _writing = _writing.ContinueWith(_ =>
            {
                if (WriteNow(kind, level, snapshot, carry, keepRolling)) written?.Invoke();
            }, TaskScheduler.Default);
    }

    /// <summary>Waits for the writes queued so far (quitting, and the tests).</summary>
    public void Flush()
    {
        Task pending;
        lock (_gate) pending = _writing;
        pending.Wait();
    }

    /// <summary>Removes a save, e.g. the suspend save Continue has restored; nothing there is no error.</summary>
    public void Delete(SnapshotEntry entry)
    {
        try
        {
            File.Delete(entry.Path);
            File.Delete(CarryPath(entry.Path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            warn($"{entry.Path}: {e.Message}");
        }
    }

    /// <returns>Whether both files were written.</returns>
    private bool WriteNow(SnapshotKind kind, int level, byte[] snapshot, CarryRecord carry, int keepRolling)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            string path = kind switch
            {
                SnapshotKind.Suspend => Path.Combine(Folder, SuspendName + Extension),
                SnapshotKind.LevelStart => Path.Combine(Folder, $"level-{level:00}{Extension}"),
                _ => Path.Combine(Folder, $"auto-{(Rolling().FirstOrDefault()?.Sequence ?? 0) + 1:0000}{Extension}"),
            };
            Atomic(path, f => File.WriteAllBytes(f, snapshot));
            Atomic(CarryPath(path), f => File.WriteAllText(f, carry.ToJson()));
            if (kind == SnapshotKind.Rolling)
                foreach (var old in Rolling().Skip(keepRolling)) Delete(old);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            warn($"a save could not be written: {e.Message}; the older ones stay");
            return false;
        }
    }

    private static void Atomic(string path, Action<string> write)
    {
        string temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            write(temp);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private static string CarryPath(string snapshotPath) => Path.ChangeExtension(snapshotPath, null) + CarryExtension;

    private CarryRecord? ReadCarry(string snapshotPath)
    {
        string path = CarryPath(snapshotPath);
        try
        {
            return File.Exists(path) ? CarryRecord.Parse(File.ReadAllText(path)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException)
        {
            warn($"{path}: {e.Message}");
            return null;
        }
    }
}
