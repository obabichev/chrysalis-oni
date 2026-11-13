using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;

namespace OniNextgen.Game.Saves;

/// <summary>
/// A slot file (the ruling "Slot file"; mid-level saves spec §7): <c>{"version":2,"difficulty":"normal","created":ISO,
/// "written":ISO,"playSeconds":n,"costumeSeed":S,"last":L,"reached":[1,2],"flags":{"killed_griffen":1}}</c> ("flags" only when a story flag
/// is set, "costumeSeed" only when not 0; both optional when read), times in UTC ISO 8601. A version 1 file (milestone 6: <c>"last":{"level":L,"savePoint":K}</c>,
/// <c>"reached":{"1":[0,1,2]}</c>, the continues in <c>"latest"</c> and <c>"checkpoints"</c>) still reads: its levels, last level
/// and flags are kept, its save points and continues dropped (the next write makes it version 2). Reading checks everything: a
/// level outside <see cref="LevelOrder.Numbers"/>, a save point outside 0–<see cref="LevelFlow.MaxSavePoint"/> (version 1), a
/// last level never reached, an unknown version or difficulty make the file damaged (Review Focus 1). Pure C# (no Godot types)
/// so the tests can compile it.
/// </summary>
public static class SlotJson
{
    public static string Write(SaveSlot slot)
    {
        if (slot.State != SlotState.Ready) throw new InvalidOperationException($"slot {slot.Number} holds no game to write");
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartObject();
            w.WriteNumber("version", SaveSlot.Version);
            w.WriteString("difficulty", Name(slot.Difficulty));
            w.WriteString("created", Iso(slot.Created));
            w.WriteString("written", Iso(slot.Written));
            w.WriteNumber("playSeconds", slot.PlaySeconds);
            if (slot.CostumeSeed != 0) w.WriteNumber("costumeSeed", slot.CostumeSeed);
            if (slot.Last is { } last) w.WriteNumber("last", last);
            else w.WriteNull("last");
            w.WriteStartArray("reached");
            foreach (int level in slot.Reached) w.WriteNumberValue(level);
            w.WriteEndArray();
            if (slot.StoryFlags.Count > 0)
            {
                w.WriteStartObject("flags");
                foreach (var (name, value) in slot.StoryFlags) w.WriteNumber(name, value);
                w.WriteEndObject();
            }
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Slot <paramref name="number"/> from its file's text.</summary>
    /// <exception cref="FormatException">The text is not a valid slot file; the message is the reason (shown with "Damaged").</exception>
    public static SaveSlot Read(int number, string json)
    {
        if (string.IsNullOrWhiteSpace(json)) throw new FormatException("the file is empty");
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException e)
        {
            throw new FormatException($"not valid JSON: {e.Message}", e);
        }
        using (doc)
        {
            try
            {
                return Read(number, doc.RootElement);
            }
            catch (Exception e) when (e is InvalidOperationException or OverflowException)
            {
                throw new FormatException($"a value of the wrong kind: {e.Message}", e);
            }
        }
    }

    public static string Name(Difficulty difficulty) => difficulty.ToString().ToLowerInvariant();

    /// <summary>A time in UTC ISO 8601 with a <c>Z</c> (no <c>+00:00</c>, which the JSON writer would escape).</summary>
    public static string Iso(DateTimeOffset time) => time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);

    private static SaveSlot Read(int number, JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) throw new FormatException("not a JSON object");
        int version = Field(root, "version").GetInt32();
        if (version is not (1 or SaveSlot.Version)) throw new FormatException($"version {version} is not supported");
        string difficultyName = Field(root, "difficulty").GetString() ?? "";
        var difficulty = Enum.GetValues<Difficulty>().Where(d => Name(d) == difficultyName).Select(d => (Difficulty?)d).FirstOrDefault()
            ?? throw new FormatException($"unknown difficulty '{difficultyName}'");
        var slot = SaveSlot.New(number, difficulty, Time(root, "created"));
        slot.Written = Time(root, "written");
        double seconds = Field(root, "playSeconds").GetDouble();
        if (seconds < 0 || !double.IsFinite(seconds)) throw new FormatException($"play time {seconds} is invalid");
        slot.PlaySeconds = seconds;
        if (version == 1) ReadVersion1(slot, root);
        else
        {
            foreach (var level in Field(root, "reached").EnumerateArray()) slot.MarkReached(Check(level.GetInt32()));
            var last = Field(root, "last");
            if (last.ValueKind != JsonValueKind.Null) slot.Last = Check(last.GetInt32());
        }
        // The game's costume seed came later in version 2: a file without it has the fixed seed (0).
        if (root.TryGetProperty("costumeSeed", out var costumeSeed)) slot.CostumeSeed = costumeSeed.GetInt32();
        // The story flags (killed_griffen) came later in version 1: a file without them has none set.
        if (root.TryGetProperty("flags", out var flags))
            foreach (var flag in flags.EnumerateObject()) slot.ReadStoryFlag(flag.Name, flag.Value.GetInt32());
        if (slot.Last is { } at && !slot.Reached.Contains(at)) throw new FormatException($"the last level {at} was not reached");
        return slot;
    }

    /// <summary>
    /// A milestone 6 slot: the levels of <c>"reached"</c> (their save points checked, then dropped) and the level of <c>"last"</c>. Its continues
    /// (<c>"latest"</c>, <c>"checkpoints"</c>) are not read: the original save points are gone (spec §7).
    /// </summary>
    private static void ReadVersion1(SaveSlot slot, JsonElement root)
    {
        foreach (var level in Field(root, "reached").EnumerateObject())
        {
            int levelNumber = Check(LevelNumber(level.Name));
            foreach (var point in level.Value.EnumerateArray()) CheckPoint(point.GetInt32());
            slot.MarkReached(levelNumber);
        }
        var last = Field(root, "last");
        if (last.ValueKind == JsonValueKind.Null) return;
        int lastLevel = Check(Field(last, "level").GetInt32());
        CheckPoint(Field(last, "savePoint").GetInt32());
        slot.Last = lastLevel;
    }

    private static JsonElement Field(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : throw new FormatException($"{name} is missing");

    private static DateTimeOffset Time(JsonElement root, string name) =>
        DateTimeOffset.TryParse(Field(root, name).GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time)
            ? time
            : throw new FormatException($"{name} is not a date");

    private static int LevelNumber(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int level) ? level : throw new FormatException($"'{text}' is not a level number");

    private static int Check(int level) =>
        LevelOrder.Numbers.Contains(level) ? level : throw new FormatException($"level {level} is not a level of the game");

    private static void CheckPoint(int savePoint)
    {
        if (savePoint is < 0 or > LevelFlow.MaxSavePoint) throw new FormatException($"save point {savePoint} is not 0–{LevelFlow.MaxSavePoint}");
    }
}
