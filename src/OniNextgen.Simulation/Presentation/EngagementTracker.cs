namespace OniNextgen.Simulation.Presentation;

/// <summary>
/// What the tracker reads of one character on one frame: whether it is the player, alive, hostile to her, its health
/// and maximum, and the last world tick it hurt her or she hurt it (null: never, as far as the last events show).
/// </summary>
public readonly record struct EngagementSample(bool IsPlayer, bool Alive, bool Hostile, int Health, int MaxHealth,
    int? HurtByPlayerAt, int? HurtPlayerAt);

/// <summary>One enemy bar to draw: the fighter's health fraction (up to 2), the after-shadow fraction and the bar's alpha.</summary>
public readonly record struct EnemyBarState(float Health, float Shadow, float Alpha);

/// <summary>
/// R-EnemyBar [R, modern]: which characters show a health bar, tracked by the presentation (no simulation state). A
/// character is engaged when the player hurt it (a hit or shot of hers on it) or it hurt her; only enemies (hostile to
/// her) count — never the player herself, never a friend or neutral, even one whose stray shot hurt her. The bar stays while the last engagement is at most
/// <see cref="StayTicks"/> old, then fades over <see cref="FadeTicks"/>; after a death it stays <see cref="DeathHoldTicks"/>
/// (the shadow drains) and fades over <see cref="FadeTicks"/>. The white after-shadow drains by maximum / 180 per tick.
/// </summary>
public sealed class EngagementTracker<TKey> where TKey : notnull
{
    /// <summary>R-EnemyBar: 4 calm seconds, then half a second of fading; after a death half a second, then the fade.</summary>
    public const int StayTicks = 240, FadeTicks = 30, DeathHoldTicks = 30, DrainTicks = 180;

    private sealed class Entry
    {
        public int EngagedAt = int.MinValue;
        public int? DiedAt;
        public float Shadow;
        public int LastTick = int.MinValue;
        public float Health;
    }

    private readonly Dictionary<TKey, Entry> _entries = new();

    /// <summary>Takes <paramref name="key"/>'s state at world tick <paramref name="tick"/> (call every frame or tick for every character).</summary>
    public void Observe(int tick, TKey key, EngagementSample sample)
    {
        if (sample.IsPlayer)
        {
            _entries.Remove(key);
            return;
        }
        if (!_entries.TryGetValue(key, out var entry)) _entries[key] = entry = new Entry();
        float health = Math.Clamp(sample.Health / (float)Math.Max(1, sample.MaxHealth), 0, 2);
        int steps = entry.LastTick == int.MinValue || tick < entry.LastTick ? 0 : Math.Min(tick - entry.LastTick, DrainTicks * 2);
        entry.Shadow = entry.LastTick == int.MinValue ? health : MathF.Max(health, entry.Shadow - steps / (float)DrainTicks);
        entry.LastTick = tick;
        entry.Health = health;

        // Enemies only (the brief): a friend or neutral never gets a bar, not even after friendly fire.
        int? engaged = null;
        if (sample.Hostile && sample.HurtPlayerAt is { } hurt) engaged = hurt;
        if (sample.Hostile && sample.HurtByPlayerAt is { } hit) engaged = Math.Max(engaged ?? int.MinValue, hit);
        if (engaged is { } at && at > entry.EngagedAt && at <= tick) entry.EngagedAt = at;
        if (!sample.Alive) entry.DiedAt ??= tick;
        else entry.DiedAt = null;
    }

    private readonly HashSet<TKey> _keep = new();
    private readonly List<TKey> _gone = new();

    /// <summary>Forgets characters no longer in the world (no allocation once warmed up).</summary>
    public void Retain(IReadOnlyList<TKey> present)
    {
        _keep.Clear();
        for (int i = 0; i < present.Count; i++) _keep.Add(present[i]);
        _gone.Clear();
        foreach (var key in _entries.Keys)
            if (!_keep.Contains(key)) _gone.Add(key);
        foreach (var key in _gone) _entries.Remove(key);
    }

    public void Clear() => _entries.Clear();

    /// <summary>The bar of <paramref name="key"/> at <paramref name="tick"/>; null when it shows nothing.</summary>
    public EnemyBarState? Bar(TKey key, int tick)
    {
        if (!_entries.TryGetValue(key, out var entry) || entry.EngagedAt == int.MinValue) return null;
        float alpha = Fade(tick - entry.EngagedAt, StayTicks);
        if (entry.DiedAt is { } died) alpha = MathF.Min(alpha, Fade(tick - died, DeathHoldTicks));
        return alpha > 0 ? new EnemyBarState(entry.Health, entry.Shadow, alpha) : null;
    }

    private static float Fade(int age, int stay) => Math.Clamp(1 - (age - stay) / (float)FadeTicks, 0, 1);
}

/// <summary>The engagement sample of a <see cref="Fighter"/> against the player, from the fighters' last hit and shot events.</summary>
public static class Engagement
{
    public static EngagementSample Sample(Fighter fighter, Fighter player)
    {
        if (fighter == player) return new EngagementSample(true, player.Alive, false, player.Health, player.MaxHealth, null, null);
        int? hurtByPlayer = Latest(
            fighter.LastHit is { } h && h.Attacker == player && h.Victim == fighter ? h.Tick : null,
            fighter.LastShot is { } s && s.Owner == player && s.Victim == fighter ? s.Tick : null);
        // Both participants keep the last event: her record may already be overwritten by another exchange in the same
        // tick, the attacker's own record still holds the blow it dealt her.
        int? hurtPlayer = Latest(Latest(
            player.LastHit is { } ph && ph.Attacker == fighter && ph.Victim == player ? ph.Tick : null,
            player.LastShot is { } ps && ps.Owner == fighter && ps.Victim == player ? ps.Tick : null), Latest(
            fighter.LastHit is { } fh && fh.Attacker == fighter && fh.Victim == player ? fh.Tick : null,
            fighter.LastShot is { } fs && fs.Owner == fighter && fs.Victim == player ? fs.Tick : null));
        return new EngagementSample(false, fighter.Alive, Teams.Hostile(fighter.Team, player.Team), fighter.Health, fighter.MaxHealth,
            hurtByPlayer, hurtPlayer);
    }

    private static int? Latest(int? a, int? b) => a is null ? b : b is null ? a : Math.Max(a.Value, b.Value);
}
