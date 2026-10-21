using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>
/// The sparring partners' class list and settings (spec §3.2): which class the next partner is (cycled with keys), its
/// passive mode, aggression and weapon, and where in front of the player it can stand.
/// </summary>
public sealed class SparringRoster
{
    /// <summary>A partner appears this far in front of the player (units), or as far as there is room.</summary>
    public const float SpawnDistance = 25f;

    /// <summary>Nobody may stand within this distance of the spawn spot (units).</summary>
    public const float ClearRadius = 8f;

    /// <summary>
    /// How far below her feet the floor at a spawn spot may be (units): the controller's step-down, so a partner stands
    /// only where she could walk (not on the floor below a railing or ledge).
    /// </summary>
    public static float MaxDrop(Fighter player) => player.Controller.Settings.StepDown;

    private int _spawned;

    /// <param name="classNames">The level's placed classes, in placement order.</param>
    /// <param name="playerClass">The player's class: the list starts at the first other class.</param>
    /// <param name="weapons">The weapon classes a partner may be given (Play passes the ten real ones).</param>
    public SparringRoster(IReadOnlyList<string> classNames, string? playerClass = null, IReadOnlyList<string>? weapons = null)
    {
        ClassNames = classNames;
        int first = classNames.ToList().FindIndex(n => n != playerClass);
        Index = first < 0 ? 0 : first;
        Weapons = new[] { NoWeapon }.Concat(weapons ?? Array.Empty<string>()).ToList();
    }

    /// <summary>
    /// The sparring partners among <paramref name="fighters"/> (debug key X clears them): fighters with a
    /// <see cref="SparringBrain"/> of their own that are neither the player nor known to the scripts. Level and script
    /// characters stay, so clearing never removes a character a script may still wait on.
    /// </summary>
    public static IReadOnlyList<Fighter> Partners(IEnumerable<Fighter> fighters, Fighter? player, Func<Fighter, bool> scriptKnown) =>
        fighters.Where(f => f != player && f.Brain is SparringBrain && !scriptKnown(f)).ToList();

    /// <summary>The weapon choice that leaves a partner unarmed.</summary>
    public const string NoWeapon = "none";

    public IReadOnlyList<string> ClassNames { get; }

    /// <summary>The weapons a partner can be given: <see cref="NoWeapon"/> first, then the weapon class names.</summary>
    public IReadOnlyList<string> Weapons { get; }
    public int Index { get; private set; }
    public string? Selected => ClassNames.Count == 0 ? null : ClassNames[Index];
    public SparringSettings Settings { get; private set; } = new();

    /// <summary>Steps through the class list, wrapping at both ends.</summary>
    public void Next(int step)
    {
        if (ClassNames.Count == 0) return;
        Index = ((Index + step) % ClassNames.Count + ClassNames.Count) % ClassNames.Count;
    }

    public bool Select(string name)
    {
        int i = ClassNames.ToList().IndexOf(name);
        if (i < 0) return false;
        Index = i;
        return true;
    }

    public void SetPassive(bool passive) => Settings = Settings with { Passive = passive };

    /// <summary>
    /// Steps the partner's weapon through the class's own weapon (null), then <see cref="Weapons"/> in order, wrapping
    /// at both ends.
    /// </summary>
    public void NextWeapon(int step)
    {
        int count = Weapons.Count + 1;
        int at = Settings.Weapon is { } name ? Weapons.ToList().IndexOf(name) + 1 : 0;
        int next = ((at + step) % count + count) % count;
        Settings = Settings with { Weapon = next == 0 ? null : Weapons[next - 1] };
    }

    /// <summary>Chooses the partner's weapon: null for the class's own, else one of <see cref="Weapons"/> (false: unknown, unchanged).</summary>
    public bool SetWeapon(string? name)
    {
        if (name is not null && !Weapons.Contains(name)) return false;
        Settings = Settings with { Weapon = name };
        return true;
    }

    public void SetAggression(float aggression) => Settings = Settings with { Aggression = MathF.Round(Math.Clamp(aggression, 0, 1), 2) };

    /// <summary>The settings of the next partner: the current ones with a fresh seed (deterministic, one per spawn).</summary>
    public SparringSettings NextSettings() => Settings with { Seed = Settings.Seed + ++_spawned };

    /// <summary>
    /// A floor spot for a new partner: <see cref="SpawnDistance"/> in front of <paramref name="player"/>, else to her
    /// left, right or back, else at 60% of the distance; it must be reachable (a capsule sweep from her to the spot is not
    /// blocked), have a floor within <see cref="MaxDrop"/> below her feet, room for a standing character, and nobody within <see cref="ClearRadius"/>. Null when there is no such spot.
    /// </summary>
    public static Vector3? SpawnPoint(CombatWorld world, Fighter player, float distance = SpawnDistance)
    {
        var shape = player.Controller.Shape with { Top = MathF.Max(player.Controller.Shape.Top, 17.5f) };
        foreach (float scale in new[] { 1f, 0.6f })
        foreach (float turn in new[] { 0f, MathF.PI / 2, -MathF.PI / 2, MathF.PI })
        {
            float angle = player.Facing + turn;
            var flat = player.Ground + new Vector2(MathF.Sin(angle), MathF.Cos(angle)) * distance * scale;
            var above = new Vector3(flat.X, player.Position.Y, flat.Y);
            var reach = world.Level.Move(player.Position, above - player.Position, shape);
            if (Vector2.Distance(new Vector2(reach.Position.X, reach.Position.Z), flat) > 0.01f) continue;
            if (world.Level.FindFloor(above, player.Controller.Settings.StepUp, MaxDrop(player)) is not { } floor) continue;
            var spot = above with { Y = floor };
            if (!world.Level.Fits(spot, shape)) continue;
            if (world.Fighters.Any(f => Vector2.Distance(f.Ground, flat) < ClearRadius)) continue;
            return spot;
        }
        return null;
    }
}
