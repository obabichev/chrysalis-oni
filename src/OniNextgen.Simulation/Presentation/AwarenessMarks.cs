namespace OniNextgen.Simulation.Presentation;

/// <summary>The awareness indicator's glyph: nothing, "?" (suspicious) or "!" (alerted).</summary>
public enum AwarenessGlyph { None, Question, Exclamation }

/// <summary>One glyph to draw and its alpha (0–1).</summary>
public readonly record struct AwarenessMark(AwarenessGlyph Glyph, float Alpha);

/// <summary>
/// The awareness indicator (the user's decision, spec §3; ruling "The awareness indicator") as the presentation tracks
/// it (no simulation state): over each enemy AI, "?" while it is suspicious (glancing, investigating), "!" while it is
/// alerted (fighting, panicking), nothing while unaware or not <c>shown</c> (dead, not hostile to the player, or a
/// cutscene runs). "!" announces the alert only (playtest 3, the user's decision): it shows for <see cref="HoldTicks"/>
/// (2 s) from the tick it is first shown in an alert, then fades out and stays hidden while the AI stays alerted (a
/// cutscene or being hidden does not renew it); the next alert (after the AI leaves the alerted state — loses her and
/// turns suspicious, or returns to its job — and is alerted again) shows it again. "?" shows for as long as the AI is
/// suspicious. A glyph fades in over <see cref="FadeTicks"/> world ticks (≈ 0.2 s) and out over the same; a change of
/// glyph cross-fades: the new one fades in (<see cref="Mark"/>) while the old one fades out (<see cref="Outgoing"/>),
/// each from the alpha it had.
/// </summary>
public sealed class AwarenessMarks<TKey> where TKey : notnull
{
    public const int FadeTicks = 12;

    /// <summary>How long "!" shows per alert, from the tick it is first shown (2 s; its fade-out follows).</summary>
    public const int HoldTicks = 120;

    private sealed class Entry
    {
        public AwarenessGlyph Glyph, Old;
        public float From, OldFrom;
        public int ChangedAt;

        /// <summary>The tick this alert's "!" was first shown; null outside an alert or before it was shown.</summary>
        public int? AlertShownAt;

        public float In(int tick) => Glyph == AwarenessGlyph.None ? 0 : Math.Min(1, From + Age(tick) / (float)FadeTicks);

        public float Out(int tick) => Old == AwarenessGlyph.None ? 0 : Math.Max(0, OldFrom - Age(tick) / (float)FadeTicks);

        private int Age(int tick) => Math.Max(0, tick - ChangedAt);
    }

    private readonly Dictionary<TKey, Entry> _entries = new();
    private readonly HashSet<TKey> _keep = new();
    private readonly List<TKey> _gone = new();

    /// <summary>The glyph for <paramref name="awareness"/> when shown.</summary>
    public static AwarenessGlyph GlyphOf(AiAwareness awareness) => awareness switch
    {
        AiAwareness.Suspicious => AwarenessGlyph.Question,
        AiAwareness.Alerted => AwarenessGlyph.Exclamation,
        _ => AwarenessGlyph.None,
    };

    /// <summary>
    /// Takes <paramref name="key"/>'s awareness at world tick <paramref name="tick"/> (call every frame or tick for every
    /// character); <paramref name="shown"/>: it is alive, hostile to the player, and no cutscene runs.
    /// </summary>
    public void Observe(int tick, TKey key, AiAwareness awareness, bool shown)
    {
        var glyph = shown ? GlyphOf(awareness) : AwarenessGlyph.None;
        _entries.TryGetValue(key, out var e);
        if (awareness != AiAwareness.Alerted)
        {
            if (e is not null) e.AlertShownAt = null;   // the alert is over: the next one shows "!" again
        }
        else if (glyph == AwarenessGlyph.Exclamation && e?.AlertShownAt is { } since && tick - since >= HoldTicks)
            glyph = AwarenessGlyph.None;   // this alert's "!" is spent
        if (e is null)
        {
            if (glyph != AwarenessGlyph.None)
                _entries[key] = new Entry
                {
                    Glyph = glyph, ChangedAt = tick, AlertShownAt = glyph == AwarenessGlyph.Exclamation ? tick : null,
                };
            return;
        }
        if (glyph == AwarenessGlyph.Exclamation) e.AlertShownAt ??= tick;
        if (glyph == e.Glyph) return;
        float current = e.In(tick), old = e.Out(tick);
        var (outGlyph, outAlpha) = e.Glyph != AwarenessGlyph.None ? (e.Glyph, current) : (e.Old, old);
        float from = glyph != AwarenessGlyph.None && glyph == e.Old ? old : 0;   // back to the glyph still fading out
        if (outGlyph == glyph) (outGlyph, outAlpha) = (AwarenessGlyph.None, 0);
        e.Glyph = glyph;
        e.From = from;
        e.Old = outGlyph;
        e.OldFrom = outAlpha;
        e.ChangedAt = tick;
    }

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

    /// <summary>The glyph <paramref name="key"/> shows at <paramref name="tick"/> (fading in); null when none.</summary>
    public AwarenessMark? Mark(TKey key, int tick) =>
        _entries.TryGetValue(key, out var e) && e.In(tick) is var a and > 0 ? new AwarenessMark(e.Glyph, a) : null;

    /// <summary>The glyph <paramref name="key"/> showed before its last change, while it fades out; null when none.</summary>
    public AwarenessMark? Outgoing(TKey key, int tick) =>
        _entries.TryGetValue(key, out var e) && e.Out(tick) is var a and > 0 ? new AwarenessMark(e.Old, a) : null;
}

/// <summary>What the indicator reads of a character: its AI's awareness and whether a mark may show over it.</summary>
public static class Awareness
{
    /// <summary>
    /// <paramref name="fighter"/>'s awareness (unaware without a scripted brain) and whether it may show: alive, hostile
    /// to the player (hostile AIs only), not the player, no cutscene running or being skipped (any cutscene, letterboxed
    /// or not, as the enemy bars).
    /// </summary>
    public static (AiAwareness Awareness, bool Shown) Of(LevelWorld world, Fighter fighter)
    {
        var awareness = world.Characters.Of(fighter)?.Brain is ScriptedBrain brain ? brain.Awareness : AiAwareness.Unaware;
        bool shown = world.Player is { } player && fighter != player && fighter.Alive && Teams.Hostile(fighter.Team, player.Team)
                     && HudVisibility.OutsideCutscene(world.Cutscene);
        return (awareness, shown);
    }
}
