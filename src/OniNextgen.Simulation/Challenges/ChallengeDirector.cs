using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

public enum ChallengePhase { Starting, Fighting, Pause, Won, Lost }

public enum ChallengeEnd { Playing, Victory, Died, OutOfBounds }

public enum ChallengeBannerKind { Wave, Cleared, Victory }

/// <summary>What the HUD shows over the level for <see cref="ChallengeDirector.BannerTicks"/> ticks: "Wave 3 of 10", "Wave cleared", "All waves cleared".</summary>
public readonly record struct ChallengeBanner(ChallengeBannerKind Kind, int Wave, int Waves);

/// <summary>The results screen's numbers (challenge spec §4): how it ended, waves cleared of all, the ticks it took, enemies killed, re-spawns.</summary>
public sealed record ChallengeSummary(ChallengeEnd End, int WavesCleared, int Waves, int Ticks, int Kills, int Respawns);

/// <summary>One enemy of the wave being fought: its file line, its placement id, the character it is now (re-spawns make new ones) and its state.</summary>
public sealed class WaveEnemy(ChallengeEnemy definition, uint id)
{
    public ChallengeEnemy Definition { get; } = definition;
    public uint Id { get; } = id;
    public ScriptCharacter? Character { get; internal set; }

    /// <summary>Not spawned yet: its point is taken (someone stands within <see cref="SparringRoster.ClearRadius"/>); tried every tick.</summary>
    public bool Pending { get; internal set; } = true;

    public bool Dead { get; internal set; }

    /// <summary>Ticks since it was last near her or hurt her (Task 7's stuck rule).</summary>
    public int Quiet { get; internal set; }

    public int Respawns { get; internal set; }
}

/// <summary>
/// The wave director of a challenge level (challenge spec §2): our own code where a story level runs BSL, a level system
/// stepped in the world's tick and hashed in <see cref="LevelWorld.StateHash"/>, never saved (a challenge has no saves).
/// <list type="bullet">
/// <item>Starting: <see cref="StartTicks"/> after the start, wave 1 begins.</item>
/// <item>A wave (Scripts phase, where <c>ai2_spawn</c> spawns): its banner, then each enemy as a run-time placement at its
/// spawn point (<see cref="Placement"/>: Syndicate, omniscient, hunting, its class's CMBT and MELE ids unless the file
/// gives them, its weapon with spare magazines, the hypo as death candy), forced onto her as <c>ai2_attack</c> does. An
/// enemy whose point is taken waits a tick.</item>
/// <item>The CharacterEvents phase: her being outside the play area loses at once, her death after
/// <see cref="DefeatDelayTicks"/>; dead enemies are counted; when all of a wave are dead it is cleared: the restock spots
/// get their power-ups (all but the last wave), then its pause, in ticks, then the next wave; after the last,
/// <c>win</c> after <see cref="VictoryDelayTicks"/>.</item>
/// </list>
/// Health does not regenerate: only hypos heal, as in the story (nothing here heals).
/// </summary>
public sealed class ChallengeDirector : ILevelSystem
{
    public const int StartTicks = 120, BannerTicks = 180, DefeatDelayTicks = 90, VictoryDelayTicks = 180;

    /// <summary>Spare clips and cells an armed enemy carries (R-AIWeapon reloads with them).</summary>
    public const int SpareMagazines = 3;

    /// <summary>The play area: the room's box plus this sideways, down to this under its floor (Oni units).</summary>
    public const float BoundsMargin = 20, FallMargin = 50;

    /// <summary>A restock spot gets nothing while a power-up of its kind lies within this (Oni units).</summary>
    public const float RestockClear = 10;

    private readonly LevelWorld _world;
    private readonly List<WaveEnemy> _enemies = new();
    private ChallengePhase _phase = ChallengePhase.Starting;
    private ChallengeEnd _end;
    private ChallengeBannerKind _bannerKind;
    private int _wave = -1, _phaseTick, _kills, _respawns = 0, _cleared, _endTick = -1, _bannerTick = -1;
    private bool _ended;

    public ChallengeDirector(LevelWorld world, ChallengeLevel level)
    {
        _world = world;
        Level = level;
        if (level.Fog is { } fog) world.Fog = world.Fog with { Color = fog };
    }

    public ChallengeLevel Level { get; }
    public ChallengePhase Phase => _phase;

    /// <summary>The wave being fought, or the last one fought (1-based; 0 before the first).</summary>
    public int Wave => _wave + 1;

    public int Waves => Level.Waves.Count;
    public int WavesCleared => _cleared;
    public int Kills => _kills;
    public int Respawns => _respawns;
    public IReadOnlyList<WaveEnemy> Enemies => _enemies;

    /// <summary>Enemies of the wave still to beat: alive or not spawned yet.</summary>
    public int Alive
    {
        get
        {
            int n = 0;
            foreach (var e in _enemies) if (!e.Dead) n++;
            return n;
        }
    }

    public ChallengeBanner? Banner => _bannerTick >= 0 && _world.Tick - _bannerTick < BannerTicks ? new ChallengeBanner(_bannerKind, Wave, Waves) : null;

    public ChallengeSummary Summary => new(_end, _cleared, Waves, _endTick < 0 ? _world.Tick : _endTick, _kills, _respawns);

    public void Register(CommandRegistry commands)
    {
    }

    public void Step(LevelPhase phase)
    {
        if (phase == LevelPhase.Scripts) Direct();
        else if (phase == LevelPhase.CharacterEvents) Watch();
    }

    private void Direct()
    {
        if (_world.Player is not { } player) return;
        int t = _world.Tick;
        switch (_phase)
        {
            case ChallengePhase.Starting when t - _phaseTick >= StartTicks:
            case ChallengePhase.Pause when t - _phaseTick >= Level.Waves[_wave].PauseTicks:
                BeginWave(_wave + 1);
                break;
            case ChallengePhase.Won when !_ended && t - _endTick >= VictoryDelayTicks:
                _ended = true;
                _world.Flow.Win();
                break;
            case ChallengePhase.Lost when !_ended && t - _endTick >= DefeatDelayTicks:
                _ended = true;
                _world.Flow.Lose();
                break;
        }
        if (_phase == ChallengePhase.Fighting) SpawnPending(player);
    }

    private void BeginWave(int index)
    {
        _wave = index;
        _phase = ChallengePhase.Fighting;
        _phaseTick = _world.Tick;
        _enemies.Clear();
        var wave = Level.Waves[index];
        for (int i = 0; i < wave.Enemies.Count; i++) _enemies.Add(new WaveEnemy(wave.Enemies[i], (uint)(1000 + index * 100 + i)));
        ShowBanner(ChallengeBannerKind.Wave);
    }

    private void SpawnPending(Fighter player)
    {
        foreach (var e in _enemies)
            if (e.Pending && ChooseSpawn(e.Definition.SpawnPoint, player) is { } point) Spawn(e, point, player, health: null);
    }

    private void Spawn(WaveEnemy e, ChallengePoint point, Fighter player, int? health)
    {
        e.Pending = false;
        e.Quiet = 0;
        if (!_world.Data.Setups.TryGetValue(e.Definition.ClassName, out var setup)
            || _world.Characters.SpawnPlacement(Placement(e.Definition, point, setup, e.Id)) is not { } c)
        {
            // A class the loader could not stand in for never reaches here (ChallengeClasses.Resolve); a missing setup counts as beaten, so the wave never hangs.
            _world.Log.Missing("character class", e.Definition.ClassName, new SourcePos("challenge", e.Definition.Line));
            e.Dead = true;
            return;
        }
        e.Character = c;
        if (health is { } h) c.Fighter.SetHealth(h);
        if (c.Brain is ScriptedBrain brain) brain.Ai.Force(player);   // ai2_attack: hostile and hunting her at once
    }

    /// <summary>Task 6: the named point when it is free; Task 7 prefers one she cannot see.</summary>
    private ChallengePoint? ChooseSpawn(string wanted, Fighter player)
    {
        var named = Level.SpawnPoint(wanted);
        return Free(named) ? named : null;
    }

    private bool Free(ChallengePoint p)
    {
        foreach (var f in _world.Combat.Fighters)
            if (f.Alive && Vector2.Distance(f.Ground, new Vector2(p.At.X, p.At.Z)) < SparringRoster.ClearRadius) return false;
        return true;
    }

    private void Watch()
    {
        if (_phase is ChallengePhase.Won or ChallengePhase.Lost || _world.Player is not { } player) return;
        if (OutOfBounds(player.Position))
        {
            End(ChallengeEnd.OutOfBounds);
            _ended = true;
            _world.Flow.Lose();
            return;
        }
        if (!player.Alive)
        {
            End(ChallengeEnd.Died);
            return;
        }
        if (_phase != ChallengePhase.Fighting) return;
        foreach (var e in _enemies)
        {
            if (e.Dead || e.Character is not { } c) continue;
            if (!c.Fighter.Alive)
            {
                e.Dead = true;
                _kills++;
            }
        }
        foreach (var e in _enemies) if (!e.Dead) return;
        WaveCleared();
    }

    private void WaveCleared()
    {
        _cleared++;
        if (_wave == Level.Waves.Count - 1)
        {
            End(ChallengeEnd.Victory);
            ShowBanner(ChallengeBannerKind.Victory);
            return;
        }
        Restock();
        _phase = ChallengePhase.Pause;
        _phaseTick = _world.Tick;
        ShowBanner(ChallengeBannerKind.Cleared);
    }

    private void Restock()
    {
        foreach (var spot in Level.Restock)
        {
            var kind = ChallengeData.Kind(spot.Kind);
            bool lying = _world.Combat.Items.Any(i => !i.Gone && i.PowerUp == kind && Vector3.Distance(i.Position, spot.At) < RestockClear);
            if (!lying) _world.Combat.AddItem(kind, spot.At);
        }
    }

    private void End(ChallengeEnd end)
    {
        _end = end;
        _endTick = _world.Tick;
        _phase = end == ChallengeEnd.Victory ? ChallengePhase.Won : ChallengePhase.Lost;
    }

    private void ShowBanner(ChallengeBannerKind kind)
    {
        _bannerKind = kind;
        _bannerTick = _world.Tick;
    }

    private bool OutOfBounds(Vector3 p)
    {
        var min = _world.Data.Level.BoundsMin;
        var max = _world.Data.Level.BoundsMax;
        return p.X < min.X - BoundsMargin || p.X > max.X + BoundsMargin || p.Z < min.Z - BoundsMargin || p.Z > max.Z + BoundsMargin
               || p.Y < Level.FloorTop - FallMargin;
    }

    /// <summary>The run-time placement of a wave enemy (spec §2): hostile, omniscient (its contacts never decay), hunting her on every contact, with the class's CMBT and MELE ids unless the file names others, its weapon full with spares, and the wave's hypo as death candy.</summary>
    public static CharacterPlacement Placement(ChallengeEnemy e, ChallengePoint at, FighterSetup setup, uint id) =>
        new(id, e.ClassName, e.Name, e.Weapon ?? "", at.At, at.FacingDegrees, CharacterFlags.NotInitiallyPresent | CharacterFlags.Omniscient,
            CharacterTeam.Syndicate)
        {
            AdditionalHealth = e.ExtraHealth,
            AmmoPercentage = 100,
            SpareClips = e.Weapon is null ? 0 : SpareMagazines,
            SpareCells = e.Weapon is null ? 0 : SpareMagazines,
            Drops = new CharacterDrops(0, 0, e.Hypo ? 1 : 0, 0, 0),
            CombatId = e.CombatId ?? setup.Ai.DefaultCombatId,
            MeleeId = e.MeleeId ?? setup.Ai.DefaultMeleeId,
            Alert = new[] { CharacterAlert.High, CharacterAlert.High, CharacterAlert.High, CharacterAlert.High },
            Pursuit = new[] { CharacterPursuit.Hunt, CharacterPursuit.Hunt, CharacterPursuit.Hunt, CharacterPursuit.Hunt },
            LostContact = CharacterLostBehavior.KeepLooking,
            Job = CharacterJob.Idle,
        };

    public void Hash(StateHasher h)
    {
        h.Add((int)_phase);
        h.Add(_wave);
        h.Add(_phaseTick);
        h.Add(_kills);
        h.Add(_respawns);
        h.Add(_cleared);
        h.Add(_endTick);
        h.Add((int)_end);
        h.Add(_ended ? 1 : 0);
        h.Add(_bannerTick);
        h.Add((int)_bannerKind);
        foreach (var e in _enemies)
        {
            h.Add((int)e.Id);
            h.Add(e.Character?.Fighter.Id ?? -1);
            h.Add(e.Pending ? 1 : 0);
            h.Add(e.Dead ? 1 : 0);
            h.Add(e.Quiet);
            h.Add(e.Respawns);
        }
    }
}
