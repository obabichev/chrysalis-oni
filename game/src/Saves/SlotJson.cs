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
/// A slot file (the ruling "Slot file"): <c>{"version":1,"difficulty":"normal","created":ISO,"written":ISO,
/// "playSeconds":n,"last":{"level":L,"savePoint":K},"reached":{"1":[0,1,2]},"latest":{"1":2},"checkpoints":[…],
/// "flags":{"killed_griffen":1}}</c> ("flags" only when a story flag is set; optional when read), the
/// continues in the 5a format (<see cref="CheckpointJson"/>), times in UTC ISO 8601. Reading checks everything: a level
/// outside <see cref="LevelOrder.Numbers"/>, a save point outside 0–<see cref="LevelFlow.MaxSavePoint"/>, a last point
/// never reached, an unknown version or difficulty make the file damaged (Review Focus 1). Pure C# (no Godot types) so
/// the tests can compile it.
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
            if (slot.Last is { } last)
            {
                w.WriteStartObject("last");
                w.WriteNumber("level", last.Level);
                w.WriteNumber("savePoint", last.SavePoint);
                w.WriteEndObject();
            }
            else w.WriteNull("last");
            w.WriteStartObject("reached");
            foreach (var (level, points) in slot.Reached.OrderBy(kv => kv.Key))
            {
                w.WriteStartArray(level.ToString(CultureInfo.InvariantCulture));
                foreach (int point in points.Order()) w.WriteNumberValue(point);
                w.WriteEndArray();
            }
            w.WriteEndObject();
            w.WriteStartObject("latest");
            foreach (var (level, point) in slot.Checkpoints.LatestByLevel) w.WriteNumber(level.ToString(CultureInfo.InvariantCulture), point);
            w.WriteEndObject();
            w.WriteStartArray("checkpoints");
            foreach (var c in slot.Checkpoints.All) CheckpointJson.Write(w, c);
            w.WriteEndArray();
            if (slot.Checkpoints.StoryFlags.Count > 0)
            {
                w.WriteStartObject("flags");
                foreach (var (name, value) in slot.Checkpoints.StoryFlags) w.WriteNumber(name, value);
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

    /// <summary>A level of the game (<see cref="LevelOrder.Numbers"/>) and a save point 0–<see cref="LevelFlow.MaxSavePoint"/>.</summary>
    public static bool IsValid(int level, int savePoint) => LevelOrder.Numbers.Contains(level) && savePoint is >= 0 and <= LevelFlow.MaxSavePoint;

    public static string Name(Difficulty difficulty) => difficulty.ToString().ToLowerInvariant();

    /// <summary>A time in UTC ISO 8601 with a <c>Z</c> (no <c>+00:00</c>, which the JSON writer would escape).</summary>
    public static string Iso(DateTimeOffset time) => time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);

    private static SaveSlot Read(int number, JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) throw new FormatException("not a JSON object");
        int version = Field(root, "version").GetInt32();
        if (version != SaveSlot.Version) throw new FormatException($"version {version} is not supported");
        string difficultyName = Field(root, "difficulty").GetString() ?? "";
        var difficulty = Enum.GetValues<Difficulty>().Where(d => Name(d) == difficultyName).Select(d => (Difficulty?)d).FirstOrDefault()
            ?? throw new FormatException($"unknown difficulty '{difficultyName}'");
        var slot = SaveSlot.New(number, difficulty, Time(root, "created"));
        slot.Written = Time(root, "written");
        double seconds = Field(root, "playSeconds").GetDouble();
        if (seconds < 0 || !double.IsFinite(seconds)) throw new FormatException($"play time {seconds} is invalid");
        slot.PlaySeconds = seconds;
        foreach (var level in Field(root, "reached").EnumerateObject())
        {
            int levelNumber = LevelNumber(level.Name);
            foreach (var point in level.Value.EnumerateArray())
            {
                int savePoint = point.GetInt32();
                Check(levelNumber, savePoint);
                slot.MarkReached(levelNumber, savePoint);
            }
        }
        int index = 0;
        foreach (var element in Field(root, "checkpoints").EnumerateArray())
        {
            Checkpoint checkpoint;
            try
            {
                checkpoint = CheckpointJson.Read(element);
            }
            catch (FormatException e)
            {
                throw new FormatException($"checkpoint {index}: {e.Message}", e);
            }
            Check(checkpoint.Level, checkpoint.SavePoint);
            slot.Checkpoints.Put(checkpoint);
            index++;
        }
        foreach (var latest in Field(root, "latest").EnumerateObject())
        {
            int level = LevelNumber(latest.Name), point = latest.Value.GetInt32();
            Check(level, point);
            slot.Checkpoints.SetLatest(level, point);
        }
        // The story flags (killed_griffen) came later: a file without them has none set.
        if (root.TryGetProperty("flags", out var flags))
            foreach (var flag in flags.EnumerateObject()) slot.Checkpoints.SetStoryFlag(flag.Name, flag.Value.GetInt32());
        var last = Field(root, "last");
        if (last.ValueKind != JsonValueKind.Null)
        {
            var at = new SavePointRef(Field(last, "level").GetInt32(), Field(last, "savePoint").GetInt32());
            Check(at.Level, at.SavePoint);
            if (!slot.Reached.TryGetValue(at.Level, out var points) || !points.Contains(at.SavePoint))
                throw new FormatException($"the last save point {at.Level}:{at.SavePoint} was not reached");
            slot.Last = at;
        }
        return slot;
    }

    private static JsonElement Field(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : throw new FormatException($"{name} is missing");

    private static DateTimeOffset Time(JsonElement root, string name) =>
        DateTimeOffset.TryParse(Field(root, name).GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time)
            ? time
            : throw new FormatException($"{name} is not a date");

    private static int LevelNumber(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int level) ? level : throw new FormatException($"'{text}' is not a level number");

    private static void Check(int level, int savePoint)
    {
        if (!LevelOrder.Numbers.Contains(level)) throw new FormatException($"level {level} is not a level of the game");
        if (savePoint is < 0 or > LevelFlow.MaxSavePoint) throw new FormatException($"save point {savePoint} is not 0–{LevelFlow.MaxSavePoint}");
    }
}
