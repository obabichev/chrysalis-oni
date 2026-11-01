using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// The automated duel check of a scripted Play run (milestone 4 spec §4): records every tick and decides whether the
/// duel passed. Pass: no fighter's capsule overlaps level geometry, no two colliding fighters overlap, both sides lost
/// health, and (when measured) the frame rate is at least 60. An AI partner (5b-3 Task 10, <c>--duel-ai</c>: a
/// <see cref="MeleeBrain"/>) must also start at least <see cref="MinimumDistinctTechniques"/> distinct techniques, all of
/// its profile, and react to her attacks at least once with a block (its guard raised) or a dodge.
/// </summary>
public sealed class DuelCheck
{
    public const float MinimumFps = 60;

    /// <summary>The overlap tests shrink capsules and cylinders this much, so resting contact does not count (units).</summary>
    public const float ContactTolerance = 0.1f;

    /// <summary>The distinct techniques an AI partner must start (ruling "Duel check").</summary>
    public const int MinimumDistinctTechniques = 3;

    private readonly Fighter _player, _partner;
    private readonly int _playerStart, _partnerStart;
    private readonly HashSet<string> _techniques = new(StringComparer.Ordinal);
    private CompiledTechnique? _technique;
    private int _move;
    private bool _ai;

    public DuelCheck(Fighter player, Fighter partner)
    {
        _player = player;
        _partner = partner;
        _playerStart = player.Health;
        _partnerStart = partner.Health;
    }

    public int Ticks { get; private set; }

    /// <summary>Ticks in which some fighter's capsule overlapped level geometry.</summary>
    public int InsideTicks { get; private set; }

    /// <summary>Ticks in which two colliding fighters overlapped.</summary>
    public int OverlapTicks { get; private set; }

    public int Hits { get; private set; }
    public int Blocked { get; private set; }
    public int Thrown { get; private set; }

    /// <summary>The MELE profile the AI partner should fight with (null: its own kit's).</summary>
    public MeleeProfile? Profile { get; init; }

    /// <summary>Techniques the AI partner started (a new technique, or the same one begun again).</summary>
    public int TechniquesStarted { get; private set; }

    /// <summary>The distinct names among <see cref="TechniquesStarted"/>.</summary>
    public int DistinctTechniques => _techniques.Count;

    /// <summary>Started techniques that are not of <see cref="Profile"/> (must be 0).</summary>
    public int Foreign { get; private set; }

    /// <summary>The AI partner's block reactions: the guard raised against an attack of hers it noticed (its melee body's).</summary>
    public int PartnerBlocks { get; private set; }

    /// <summary>Attacks of the player the AI partner dodged (its melee body's evades).</summary>
    public int PartnerDodges { get; private set; }

    /// <summary>Samples an AI partner's melee body (called by <see cref="Record"/> for a <see cref="MeleeBrain"/> partner).</summary>
    public void Techniques(MeleeAi ai)
    {
        _ai = true;
        var t = ai.Current;
        if (t is not null && (!ReferenceEquals(t, _technique) || ai.MoveIndex < _move))
        {
            TechniquesStarted++;
            _techniques.Add(t.Name);
            var profile = Profile ?? ai.Kit?.Profile;
            if (profile is null || !profile.Actions.Concat(profile.Reactions).Concat(profile.Spacing).Contains(t.Source)) Foreign++;
        }
        _technique = t;
        _move = ai.MoveIndex;
        PartnerBlocks = ai.Blocks;
        PartnerDodges = ai.Dodges;
    }

    /// <summary>Call after every world step.</summary>
    public void Record(CombatWorld world, ICollisionWorld level)
    {
        Ticks++;
        bool inside = false, overlap = false;
        var fighters = world.Fighters;
        for (int i = 0; i < fighters.Count; i++)
        {
            var c = fighters[i].Controller;
            inside |= !level.Fits(c.Position, c.Shape.Inset(ContactTolerance));
            for (int j = i + 1; j < fighters.Count; j++)
                if (fighters[i].Collides && fighters[j].Collides && CombatWorld.Overlap(fighters[i], fighters[j]) is > ContactTolerance)
                    overlap = true;
        }
        if (inside) InsideTicks++;
        if (overlap) OverlapTicks++;
        foreach (var hit in world.Hits)
        {
            if (hit.Outcome == HitOutcome.Blocked) Blocked++;
            else if (hit.Outcome == HitOutcome.Thrown) Thrown++;
            else Hits++;
        }
        if (_partner.Brain is MeleeBrain brain) Techniques(brain.Melee);
    }

    /// <summary>Why the duel failed; empty when it passed. <paramref name="fps"/> null means not measured (headless).</summary>
    public IReadOnlyList<string> Failures(double? fps)
    {
        var failures = new List<string>();
        if (Ticks == 0) failures.Add("no ticks ran");
        if (InsideTicks > 0) failures.Add($"inside level geometry for {InsideTicks} ticks");
        if (OverlapTicks > 0) failures.Add($"fighters overlapped for {OverlapTicks} ticks");
        if (_player.Health >= _playerStart) failures.Add($"{_player.Name} lost no health");
        if (_partner.Health >= _partnerStart) failures.Add($"{_partner.Name} lost no health");
        if (fps is { } f && f < MinimumFps) failures.Add($"{f:0} FPS");
        if (_ai)
        {
            if (DistinctTechniques < MinimumDistinctTechniques) failures.Add($"fewer than {MinimumDistinctTechniques} distinct techniques");
            if (PartnerBlocks + PartnerDodges == 0) failures.Add("no block or dodge");
            if (Foreign > 0) failures.Add("technique outside the profile");
        }
        return failures;
    }

    public string Summary(double? fps)
    {
        var failures = Failures(fps);
        string verdict = failures.Count == 0 ? "ok" : "FAILED (" + string.Join("; ", failures) + ")";
        return $"{verdict} · {Ticks} ticks · {_player.Name} {_playerStart}→{_player.Health} · {_partner.Name} {_partnerStart}→{_partner.Health} · " +
               $"{Hits} hits, {Blocked} blocked, {Thrown} throw damage · {InsideTicks} inside · {OverlapTicks} overlapping · " +
               $"fps {(fps is { } v ? v.ToString("0") : "n/a")}" +
               (_ai ? $" · techniques {TechniquesStarted} ({DistinctTechniques} distinct) · blocks {PartnerBlocks} · dodges {PartnerDodges}" : "");
    }
}
