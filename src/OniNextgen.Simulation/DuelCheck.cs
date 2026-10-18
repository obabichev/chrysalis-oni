using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>
/// The automated duel check of a scripted Play run (milestone 4 spec §4): records every tick and decides whether the
/// duel passed. Pass: no fighter's capsule overlaps level geometry, no two colliding fighters overlap, both sides lost
/// health, and (when measured) the frame rate is at least 60.
/// </summary>
public sealed class DuelCheck
{
    public const float MinimumFps = 60;

    /// <summary>The overlap tests shrink capsules and cylinders this much, so resting contact does not count (units).</summary>
    public const float ContactTolerance = 0.1f;

    private readonly Fighter _player, _partner;
    private readonly int _playerStart, _partnerStart;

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

    /// <summary>Call after every world step.</summary>
    public void Record(CombatWorld world, ICollisionWorld level)
    {
        Ticks++;
        bool inside = false, overlap = false;
        var fighters = world.Fighters;
        for (int i = 0; i < fighters.Count; i++)
        {
            var c = fighters[i].Controller;
            var inner = new CharacterShape(c.Shape.Radius - ContactTolerance, c.Shape.Bottom + ContactTolerance, c.Shape.Top - ContactTolerance);
            inside |= !level.Fits(c.Position, inner);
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
        return failures;
    }

    public string Summary(double? fps)
    {
        var failures = Failures(fps);
        string verdict = failures.Count == 0 ? "ok" : "FAILED (" + string.Join("; ", failures) + ")";
        return $"{verdict} · {Ticks} ticks · {_player.Name} {_playerStart}→{_player.Health} · {_partner.Name} {_partnerStart}→{_partner.Health} · " +
               $"{Hits} hits, {Blocked} blocked, {Thrown} throw damage · {InsideTicks} inside · {OverlapTicks} overlapping · " +
               $"fps {(fps is { } v ? v.ToString("0") : "n/a")}";
    }
}
