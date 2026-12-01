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

    /// <summary>A living enemy neither within <see cref="ReachDistance"/> of her nor hurting her for this long (30 s) is re-spawned (spec §2).</summary>
    public const int StuckTicks = 1800;

    /// <summary>Near enough to fight her (Oni units, flat): 4 m.</summary>
    public const float ReachDistance = 40;

    /// <summary>A spawn point within this of her eyes with a clear sight line is in her sight (Oni units, 30 m).</summary>
    public const float SightRange = 300, EyeHeight = 15;

    private readonly LevelWorld _world;
    private readonly List<WaveEnemy> _enemies = new();
    private ChallengePhase _phase = ChallengePhase.Starting;
    private ChallengeEnd _end;
    private ChallengeBannerKind _bannerKind;
    private int _wave = -1, _phaseTick, _kills, _respawns, _cleared, _endTick = -1, _bannerTick = -1;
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

    /// <summary>
    /// Spec §2, "out of the player's sight where the layout allows": the named point when it is free and she cannot see
    /// it; else the free point she cannot see nearest the named one (the file's order breaks ties); else the named one
    /// when free; else null (try again next tick).
    /// </summary>
    private ChallengePoint? ChooseSpawn(string wanted, Fighter player)
    {
        var named = Level.SpawnPoint(wanted);
        if (Free(named) && !SeenBy(player, named)) return named;
        ChallengePoint? best = null;
        foreach (var p in Level.SpawnPoints)
            if (Free(p) && !SeenBy(player, p) && (best is null || Vector3.DistanceSquared(p.At, named.At) < Vector3.DistanceSquared(best.At, named.At)))
                best = p;
        return best ?? (Free(named) ? named : null);
    }

    /// <summary>
    /// Spec §2, "the nearest free spawn point": of the free points at least <see cref="ReachDistance"/> from where it
    /// got stuck, the one nearest her that she cannot see, else the nearest; the file's order breaks ties. An armed enemy
    /// first takes the nearest with a clear line of fire to her (<see cref="InLineOfFire"/>): the gun AI holds its fire,
    /// and stands, while the line is blocked (ai.md §4.1, HoldAndFire), so a hidden point would only stall it again.
    /// </summary>
    private ChallengePoint? ChooseRespawn(Fighter player, Vector3 stuckAt, bool armed)
    {
        ChallengePoint? hidden = null, any = null, lined = null;
        foreach (var p in Level.SpawnPoints)
        {
            if (!Free(p) || Vector3.Distance(p.At, stuckAt) < ReachDistance) continue;
            float d = Vector3.DistanceSquared(p.At, player.Position);
            if (any is null || d < Vector3.DistanceSquared(any.At, player.Position)) any = p;
            if (!SeenBy(player, p) && (hidden is null || d < Vector3.DistanceSquared(hidden.At, player.Position))) hidden = p;
            if (armed && InLineOfFire(player, p) && (lined is null || d < Vector3.DistanceSquared(lined.At, player.Position))) lined = p;
        }
        return lined ?? hidden ?? any;
    }

    /// <summary>The stuck rule (spec §2): the character leaves (R-Delete: no drops) and the same placement comes back at the chosen point with its health; nowhere free: next tick.</summary>
    private void Respawn(WaveEnemy e, Fighter player)
    {
        var c = e.Character!;
        if (ChooseRespawn(player, c.Fighter.Position, armed: c.Fighter.Weapon is not null) is not { } point) return;
        int health = c.Fighter.Health;
        _world.Characters.Delete(c);
        e.Respawns++;
        _respawns++;
        Spawn(e, point, player, health);
    }

    private bool SeenBy(Fighter player, ChallengePoint p)
    {
        var eye = player.Position + new Vector3(0, EyeHeight, 0);
        var at = p.At + new Vector3(0, EyeHeight, 0);
        return Vector3.Distance(eye, at) <= SightRange && _world.Combat.Level.CastSight(eye, at) is null;
    }

    /// <summary>A shot from a gun held at eye height on <paramref name="p"/> would reach her pelvis with nothing solid in between.</summary>
    private bool InLineOfFire(Fighter player, ChallengePoint p) =>
        _world.Combat.Level.Cast(p.At + new Vector3(0, EyeHeight, 0), LineOfSight.Pelvis(player)) is null;

    /// <summary>
    /// Fighting her now: within <see cref="ReachDistance"/> (flat), or this tick it hurt her, hit her with a shot (an
    /// invincible player's hits count too), or fired at her (its AI's target is her: a gunman 30 m out that misses is
    /// still fighting her).
    /// </summary>
    public bool Engaged(Fighter enemy, Fighter player)
    {
        if (Vector2.Distance(enemy.Ground, player.Ground) <= ReachDistance) return true;
        if (enemy.LastFire.Shots > 0 && enemy.Brain is ScriptedBrain { Ai.CombatTarget: { } target } && target == player) return true;
        foreach (var ev in _world.Combat.CharacterEvents)
            if (ev.Kind == CharacterEventKind.Hurt && ev.Fighter == player && ev.Cause == enemy) return true;
        foreach (var shot in _world.Combat.Shots)
            if (shot.Owner == enemy && shot.Victim == player) return true;
        return false;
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
        foreach (var e in _enemies.ToList())
        {
            if (e.Dead || e.Character is not { } c) continue;
            if (!c.Fighter.Alive)
            {
                e.Dead = true;
                _kills++;
                continue;
            }
            e.Quiet = Engaged(c.Fighter, player) ? 0 : e.Quiet + 1;
            if (e.Quiet >= StuckTicks || OutOfBounds(c.Fighter.Position)) Respawn(e, player);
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
