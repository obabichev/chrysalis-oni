using System;
using System.Globalization;
using System.IO;
using System.Linq;
using OniNextgen.Formats.Container;
using OniNextgen.Simulation;

namespace OniNextgen.Game.Saves;

/// <summary>
/// The slot files of a data set (the rulings "Slot file", "Damaged slots", "Migration"): <c>&lt;root&gt;/saves-ae/</c> or
/// <c>saves-vanilla/</c> holds <c>slot-1.json</c> … <c>slot-3.json</c>, each written atomically (a temporary file moved
/// over the old one, as 5a's continue file); <c>&lt;root&gt;</c> is the game's user folder or <c>--save-root</c>. A file
/// that does not read is a damaged slot: it is never written over until <see cref="SetAsideDamaged"/> has renamed it
/// <c>slot-N.damaged-&lt;stamp&gt;.json</c>. Pure System.IO (no Godot types) so the tests can compile it.
/// </summary>
public sealed class SaveSlotFiles(string root, DataEdition edition, Action<string> warn)
{
    public string Folder { get; } = Path.Combine(root, edition == DataEdition.AnniversaryEdition ? "saves-ae" : "saves-vanilla");

    /// <summary>The data set's 5a continue file (<see cref="JsonCheckpointStore.FileName"/>), migrated into slot 1 once.</summary>
    public string LegacyPath { get; } = Path.Combine(root, JsonCheckpointStore.FileName(edition));

    public string PathOf(int number) => Path.Combine(Folder, $"slot-{number}.json");

    /// <summary>The folder of slot <paramref name="number"/>'s snapshots (<see cref="SnapshotFiles"/>).</summary>
    public string SnapshotFolder(int number) => Path.Combine(Folder, $"slot-{number}");

    /// <summary>
    /// The three slots: temporary files left by an interrupted write are deleted, the legacy file is migrated into slot 1
    /// the first time (<see cref="SlotMigration"/>), then each slot file is read (missing = empty, unreadable = damaged,
    /// with a warning). <paramref name="now"/> is written into the migration marker.
    /// </summary>
    public SaveSlots LoadAll(DateTimeOffset now)
    {
        Directory.CreateDirectory(Folder);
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
        Migrate(now);
        return new SaveSlots(Enumerable.Range(1, SaveSlots.Count).Select(Read).ToList());
    }

    /// <summary>Writes <paramref name="slot"/>'s file atomically.</summary>
    /// <exception cref="InvalidOperationException">The slot holds no game, or its file on disk is damaged and was not set aside.</exception>
    public void Write(SaveSlot slot)
    {
        string text = SlotJson.Write(slot);
        string path = PathOf(slot.Number);
        if (File.Exists(path) && Damage(path) is { } reason)
            throw new InvalidOperationException($"{path} is damaged ({reason}); set it aside before writing slot {slot.Number}");
        Directory.CreateDirectory(Folder);
        string temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temp, text);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    /// <summary>
    /// Renames slot <paramref name="number"/>'s file to <c>slot-N.damaged-yyyyMMdd-HHmmss.json</c> and its snapshots' folder to the same name without the
    /// extension (<c>-2</c>, <c>-3</c>… when taken), keeping their bytes. The folder first: a failure in between leaves the slot damaged, to be tried again.
    /// </summary>
    public void SetAsideDamaged(int number, DateTimeOffset now)
    {
        string stamp = now.ToUniversalTime().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        string folder = SnapshotFolder(number);
        if (Directory.Exists(folder))
        {
            string asideFolder = Path.Combine(Folder, $"slot-{number}.damaged-{stamp}");
            for (int k = 2; Directory.Exists(asideFolder); k++) asideFolder = Path.Combine(Folder, $"slot-{number}.damaged-{stamp}-{k}");
            Directory.Move(folder, asideFolder);
        }
        string path = PathOf(number);
        if (!File.Exists(path)) return;
        string aside = Path.Combine(Folder, $"slot-{number}.damaged-{stamp}.json");
        for (int k = 2; File.Exists(aside); k++) aside = Path.Combine(Folder, $"slot-{number}.damaged-{stamp}-{k}.json");
        File.Move(path, aside);
    }

    /// <summary>
    /// Before a new game in slot <paramref name="number"/>: a damaged slot's file and saves are set aside (the question asked said they are kept), any other's saves are
    /// deleted, so she can not come back to the old game. False, with a warning, when that failed: the new game must not start over what is left.
    /// </summary>
    public bool TryClearForNewGame(int number, SlotState state, DateTimeOffset now)
    {
        try
        {
            if (state == SlotState.Damaged) SetAsideDamaged(number, now);
            else DeleteSnapshots(number);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            warn($"slot {number}: not cleared for a new game: {e.Message}");
            return false;
        }
    }

    /// <summary>Deletes slot <paramref name="number"/>'s file and its snapshots (nothing there is no error).</summary>
    public void Delete(int number)
    {
        string path = PathOf(number);
        if (File.Exists(path)) File.Delete(path);
        DeleteSnapshots(number);
    }

    /// <summary>Deletes slot <paramref name="number"/>'s snapshots only: a new game over a used slot must not come back to the old game's saves.</summary>
    public void DeleteSnapshots(int number)
    {
        string folder = SnapshotFolder(number);
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    private SaveSlot Read(int number)
    {
        string path = PathOf(number);
        try
        {
            return File.Exists(path) ? SlotJson.Read(number, File.ReadAllText(path)) : SaveSlot.Empty(number);
        }
        catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException)
        {
            warn($"{path}: damaged: {e.Message}");
            return SaveSlot.Damaged(number, e.Message);
        }
    }

    /// <summary>Why the file at <paramref name="path"/> is not a slot, or null when it reads.</summary>
    private static string? Damage(string path)
    {
        try
        {
            SlotJson.Read(0, File.ReadAllText(path));
            return null;
        }
        catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException)
        {
            return e.Message;
        }
    }

    private void Migrate(DateTimeOffset now)
    {
        string marker = Path.Combine(Folder, SlotMigration.MarkerName);
        if (File.Exists(marker)) return;
        if (File.Exists(LegacyPath) && !File.Exists(PathOf(1)))
        {
            var legacy = JsonCheckpointStore.Load(LegacyPath, warn);
            if (SlotMigration.FromLegacy(legacy, new DateTimeOffset(File.GetLastWriteTimeUtc(LegacyPath), TimeSpan.Zero)) is { } slot) Write(slot);
        }
        File.WriteAllText(marker, $"slots of {LegacyPath} migrated at {SlotJson.Iso(now)}\n");
    }
}
