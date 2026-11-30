namespace OniNextgen.Simulation;

/// <summary>
/// The headless challenge check's driver (challenge spec §5; <c>--challenge-check=WAVES</c>, scripts/challenges-check.sh).
/// The player stands invincible at her start. Each wave enemy must spawn, reach her and die. Reaching her is
/// <see cref="ChallengeDirector.Engaged"/>: within 4 m, or hurting her, or a shot of its own hitting her, so a gunman
/// or sniper that keeps its distance reaches her by shooting her. The check kills each enemy <see cref="FightTicks"/>
/// after it reached her. Done when <c>WAVES</c> waves are cleared, or the challenge is won when it has fewer (passed if every enemy that spawned reached her), when
/// the challenge is lost, or when a wave runs longer than its limit (failed, naming the enemies that never reached her).
/// Called after each world step (Play: <c>PlayMode.AfterTicks</c>, one tick a physics frame).
/// </summary>
public sealed class ChallengeCheck(string challenge, string set, int waves, int waveLimit = ChallengeCheck.WaveLimitTicks)
{
    /// <summary>Two minutes of game time a wave.</summary>
    public const int WaveLimitTicks = 7200;

    /// <summary>How long an enemy fights her before the check kills it.</summary>
    public const int FightTicks = 30;

    private readonly HashSet<WaveEnemy> _spawned = new();
    private readonly HashSet<WaveEnemy> _killed = new();
    private readonly Dictionary<WaveEnemy, int> _reachedAt = new();
    private int _wave, _waveStart = -1;

    public bool Done { get; private set; }
    public bool Passed { get; private set; }
    public string Line { get; private set; } = "";
    public string? Failure { get; private set; }

    public void AfterTick(LevelWorld world)
    {
        if (Done || world.Challenge is not { } director || world.Player is not { } player) return;
        player.Invincible = true;
        if (director.Phase == ChallengePhase.Fighting && director.Wave != _wave)
        {
            _wave = director.Wave;
            _waveStart = world.Tick;
        }
        foreach (var e in director.Enemies)
        {
            if (e.Character is not { } c) continue;
            _spawned.Add(e);
            if (!c.Fighter.Alive) continue;
            if (!_reachedAt.ContainsKey(e) && director.Engaged(c.Fighter, player)) _reachedAt[e] = world.Tick;
            if (_reachedAt.TryGetValue(e, out int at) && world.Tick - at >= FightTicks && _killed.Add(e)) c.Fighter.SetHealth(0);
        }
        if (director.WavesCleared >= Math.Min(waves, director.Waves) || director.Phase == ChallengePhase.Won) Finish(world, director, null);
        else if (director.Phase == ChallengePhase.Lost) Finish(world, director, $"the challenge was lost ({director.Summary.End})");
        else if (_waveStart >= 0 && director.Phase == ChallengePhase.Fighting && world.Tick - _waveStart > waveLimit)
            Finish(world, director, $"wave {director.Wave} took more than {waveLimit} ticks: " + string.Join(", ",
                director.Enemies.Where(e => !_reachedAt.ContainsKey(e)).Select(e => $"{e.Definition.Name} never reached her")));
    }

    /// <summary>The waves the check asks for, at most the level's own (a won challenge is a pass however many were asked for).</summary>
    private int Target(ChallengeDirector director) => Math.Min(waves, director.Waves);

    private void Finish(LevelWorld world, ChallengeDirector director, string? failure)
    {
        Done = true;
        Failure = failure ?? (_reachedAt.Count == _spawned.Count ? null : $"{_spawned.Count - _reachedAt.Count} enemies died before they reached her");
        Passed = Failure is null;
        Line = $"challenge {challenge} {set}: waves={Math.Min(director.WavesCleared, Target(director))}/{Target(director)} spawned={_spawned.Count} reached={_reachedAt.Count} " +
               $"killed={_killed.Count} respawned={director.Respawns} ticks={world.Tick} hash={world.StateHash():x16}" + (Failure is null ? "" : $" FAILED {Failure}");
    }
}
