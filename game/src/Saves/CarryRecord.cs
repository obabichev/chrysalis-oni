using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text.Json;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;

namespace OniNextgen.Game.Saves;

/// <summary>
/// The small readable record beside a snapshot (spec §4.4): what she carried, so a save from another format version can still
/// start its level with them (§6.1), and what a menu row shows. Plain JSON that stays readable across game versions. Pure
/// C# (no Godot types) so the tests can compile it. <see cref="StoryFlags"/> (2026-11-13): the slot's story flags when the save was made, set back on
/// its restore so a flag of a timeline she left (level 18's Griffin choice) does not outlive it; null in a record from before them (the flags stay).
/// </summary>
public sealed record CarryRecord(int Level, int Health, int MaxHealth, int Clips, int Cells, int Hypos, int Shields, int Cloaks, bool Lsi, string? Weapon,
    int Magazine, string Difficulty, double PlaySeconds, string GameVersion, int FormatVersion, int Tick, DateTimeOffset Written,
    Dictionary<string, int>? StoryFlags = null)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <param name="storyFlags">The slot's story flags now (copied); null: none recorded.</param>
    public static CarryRecord Of(LevelWorld world, string gameVersion, Difficulty difficulty, double playSeconds, DateTimeOffset now,
        IReadOnlyDictionary<string, int>? storyFlags = null)
    {
        var p = world.Player ?? throw new InvalidOperationException("no player to carry");
        var i = p.Inventory;
        return new CarryRecord(world.Data.Number, p.Health + p.PendingHypo, p.MaxHealth, i.Clips, i.Cells, i.Hypos, i.Shields, i.Cloaks, i.Lsi, p.Weapon?.Class.Name,
            p.Weapon?.Magazine ?? 0, difficulty.ToString().ToLowerInvariant(), playSeconds, gameVersion, Snapshot.FormatVersion, world.Tick, now,
            storyFlags is null ? null : new Dictionary<string, int>(storyFlags, StringComparer.Ordinal));
    }

    /// <summary>What <see cref="LevelFlow.Apply"/> needs for spec §6.1: this health and inventory at <paramref name="position"/>, the level's own start.</summary>
    public Checkpoint AtStart(Vector3 position, float facing) => new(Level, 0, position, facing, Health, MaxHealth, 0, Clips, Cells, Hypos, Shields, Cloaks, Lsi, 0,
        Weapon is { } weapon ? new[] { new WeaponSlot(weapon, Magazine) } : Array.Empty<WeaponSlot>(), Ignore: false);

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <exception cref="FormatException">It does not read, or a required field is missing.</exception>
    public static CarryRecord Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) throw new FormatException("not an object");
            foreach (string required in new[] { "level", "health", "maxHealth", "gameVersion", "formatVersion", "written" })
                if (!doc.RootElement.TryGetProperty(required, out _)) throw new FormatException($"no {required}");
            return JsonSerializer.Deserialize<CarryRecord>(json, Json) ?? throw new FormatException("an empty carry record");
        }
        catch (JsonException e)
        {
            throw new FormatException(e.Message);
        }
    }
}
