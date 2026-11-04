using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// The automated range check of a scripted Play run (milestone 4b spec §4): Konoko reloads her weapon and fires it at
/// armed sparring partners who shoot back; every tick is recorded. Pass: she fired, the ammo spent is her shots × the primary
/// mode's UsedAmmo, she reloaded at least once (unless the weapon cannot reload: BarabbasWeapon), both sides took shot
/// damage, no wall-colliding particle crossed level geometry without a hit, no particle was dropped by the cap
/// (R-ParticleCap), a heavy-fire run reached <see cref="HeavyFireParticles"/> live particles, and (when windowed) the frame
/// rate did not stay below 60 for 120 consecutive frames while that many lived, and averaged 60 or more over the settle frames.
/// </summary>
public sealed class RangeCheck
{
    public const float MinimumFps = 60;

    /// <summary>
    /// Consecutive frames below <see cref="MinimumFps"/> while heavy fire lived that fail a run: Godot's frame rate is a
    /// one-second average, so one stall of half a second reads low for dozens of frames, but a real shortfall lasts.
    /// </summary>
    public const int SustainedFrames = 120;

    /// <summary>Live particles from which the frame rate counts as measured under heavy fire.</summary>
    public const int HeavyFireParticles = 200;

    private readonly Fighter _player;
    private readonly IReadOnlyList<Fighter> _partners;
    private readonly int _playerStart, _partnersStart;
    private readonly bool _canReload;
    private readonly Dictionary<Particle, Vector3> _last = new();
    private Weapon? _weapon;
    private int _magazine, _expectedAmmo;
    private int _lowRun;
    private bool _settling;
    private double _settleSum;
    private int _settleFrames;

    /// <param name="heavyFire">The run must reach <see cref="HeavyFireParticles"/> live particles (the heavy-fire runs).</param>
    public RangeCheck(Fighter player, IReadOnlyList<Fighter> partners, bool heavyFire = false)
    {
        _player = player;
        _partners = partners;
        _playerStart = player.Health;
        _partnersStart = partners.Sum(p => p.Health);
        _canReload = player.Weapon is { } w && (w.Class.Data.Flags & WeaponFlags.BarabbasWeapon) == 0;
        HeavyFire = heavyFire;
        _weapon = player.Weapon;
        _magazine = _weapon?.Magazine ?? 0;
    }

    public bool HeavyFire { get; }

    /// <summary>Trigger pulls of the <see cref="GunBrain"/> partners (5b-4).</summary>
    public int AiPulls { get; private set; }

    /// <summary>Dodges of the <see cref="GunBrain"/> partners.</summary>
    public int AiDodges { get; private set; }

    /// <summary>Ticks of the <see cref="GunBrain"/> partners in each combat mode.</summary>
    public IReadOnlyDictionary<CombatMode, int> AiModes { get; private set; } = new Dictionary<CombatMode, int>();

    /// <summary>The <see cref="GunBrain"/> partner's profile for the range line: <c> (CMBT 6 Pursuit)</c>; empty without one.</summary>
    public string AiCombatName => GunBrains.FirstOrDefault() is { } g ? $" (CMBT {g.Combat.Id} {g.Combat.Name})" : "";

    private IEnumerable<GunBrain> GunBrains => _partners.Select(p => p.Brain).OfType<GunBrain>();

    /// <summary>
    /// Konoko has completed a reload (unless her weapon cannot reload) and fired: a scripted range's partners hold their
    /// fire until then, so a stun, a knockdown or a blast from the first shots cannot keep her from the reload and fire
    /// cycle (and a blast of her own does not take her gun before she reloaded).
    /// </summary>
    public bool Engaged => (Reloads > 0 || !_canReload) && Shots > 0;

    public int Ticks { get; private set; }

    /// <summary>Konoko's shots (Pulses of a shot slot; a DrainAmmo weapon's shot ticks).</summary>
    public int Shots { get; private set; }

    /// <summary>The ammo her weapon reported spent.</summary>
    public int AmmoUsed { get; private set; }

    /// <summary>Reloads she completed (her magazine refilled).</summary>
    public int Reloads { get; private set; }

    /// <summary>Shot damage Konoko took.</summary>
    public int PlayerDamage { get; private set; }

    /// <summary>Shot damage the partners took.</summary>
    public int PartnerDamage { get; private set; }

    /// <summary>Particle ticks in which a wall-colliding particle crossed level geometry without hitting it.</summary>
    public int Tunnelled { get; private set; }

    /// <summary>Particles the cap dropped (R-ParticleCap), over the run.</summary>
    public int Dropped { get; private set; }

    /// <summary>The most particles alive at once.</summary>
    public int PeakParticles { get; private set; }

    /// <summary>The lowest frame rate read while <see cref="HeavyFireParticles"/> or more particles lived; null when never.</summary>
    public double? HeavyFireFps { get; private set; }

    /// <summary>
    /// The frame rate at the end: the average of the readings since <see cref="BeginSettle"/> (the settle frames), or the
    /// latest reading before it; null when never read (headless).
    /// </summary>
    public double? Fps => _settleFrames > 0 ? _settleSum / _settleFrames : _latest;

    private double? _latest;

    /// <summary>The longest run of consecutive frames below <see cref="MinimumFps"/> while heavy fire lived.</summary>
    public int LowFpsFrames { get; private set; }

    /// <summary>The script ended: the readings from here on are averaged into <see cref="Fps"/>.</summary>
    public void BeginSettle() => _settling = true;

    /// <summary>Call after every world step.</summary>
    public void Record(CombatWorld world)
    {
        Ticks++;
        var particles = world.Particles;
        Dropped = particles.Dropped;
        PeakParticles = Math.Max(PeakParticles, particles.Particles.Count);
        RecordWeapon();
        foreach (var shot in world.Shots)
        {
            if (shot.Victim == _player) PlayerDamage += shot.Damage;
            else if (_partners.Contains(shot.Victim)) PartnerDamage += shot.Damage;
        }
        RecordParticles(world);
        if (GunBrains.Any())
        {
            AiPulls = GunBrains.Sum(g => g.Gun.Pulls);
            AiDodges = GunBrains.Sum(g => g.Dodge?.Dodges ?? 0);
            AiModes = GunBrains.SelectMany(g => g.ModeTicks).GroupBy(m => m.Key).ToDictionary(m => m.Key, m => m.Sum(e => e.Value));
        }
    }

    /// <summary>Call once per rendered frame with the frame rate and the live particle count (windowed runs only).</summary>
    public void RecordFps(double fps, int liveParticles)
    {
        _latest = fps;
        if (_settling)
        {
            _settleSum += fps;
            _settleFrames++;
        }
        if (liveParticles >= HeavyFireParticles) HeavyFireFps = Math.Min(HeavyFireFps ?? double.MaxValue, fps);
        _lowRun = liveParticles >= HeavyFireParticles && fps < MinimumFps ? _lowRun + 1 : 0;
        LowFpsFrames = Math.Max(LowFpsFrames, _lowRun);
    }

    /// <summary>Why the run failed; empty when it passed. The frame rate is judged only when <paramref name="windowed"/>.</summary>
    public IReadOnlyList<string> Failures(bool windowed)
    {
        var failures = new List<string>();
        if (Ticks == 0) failures.Add("no ticks ran");
        if (_weapon is null && Shots == 0) failures.Add($"{_player.Name} has no weapon");
        else if (Shots == 0) failures.Add($"{_player.Name} fired no shot");
        if (AmmoUsed != _expectedAmmo) failures.Add($"ammo used {AmmoUsed}, shots × UsedAmmo {_expectedAmmo}");
        if (_canReload && Reloads == 0) failures.Add($"{_player.Name} never reloaded");
        if (PlayerDamage == 0) failures.Add($"{_player.Name} took no shot damage");
        if (PartnerDamage == 0) failures.Add("the partners took no shot damage");
        if (Tunnelled > 0) failures.Add($"{Tunnelled} particles crossed a wall without a hit");
        if (Dropped > 0) failures.Add($"{Dropped} particles dropped");
        if (HeavyFire && PeakParticles < HeavyFireParticles) failures.Add($"heavy fire peaked at {PeakParticles} particles");
        if (GunBrains.Any())
        {
            if (AiPulls < 3) failures.Add($"AI partner pulled {AiPulls} < 3");
            if (AiDodges == 0 && _partners.Any(p => p.Brain is GunBrain && (p.Setup.Ai.Flags & (OnccAiFlags.RunAwayDodge | OnccAiFlags.ShootDodge)) != 0))
                failures.Add("no dodge");
        }
        if (windowed)
        {
            if (LowFpsFrames >= SustainedFrames)
                failures.Add($"{HeavyFireFps:0} FPS for {LowFpsFrames} frames during heavy fire");
            else if (HeavyFire && HeavyFireFps is null) failures.Add("no FPS read during heavy fire");
            if (Fps is { } f && f < MinimumFps) failures.Add($"{f:0} FPS");
        }
        return failures;
    }

    public string Summary(bool windowed)
    {
        var failures = Failures(windowed);
        string verdict = failures.Count == 0 ? "ok" : "FAILED (" + string.Join("; ", failures) + ")";
        int partnersNow = _partners.Sum(p => Math.Max(p.Health, 0));
        return $"{verdict} · {Ticks} ticks · {Shots} shots, {AmmoUsed} ammo, {Reloads} reloads · " +
               $"{_player.Name} {_playerStart}→{_player.Health} ({PlayerDamage} shot damage) · " +
               $"{_partners.Count} partners {_partnersStart}→{partnersNow} ({PartnerDamage} shot damage) · " +
               $"peak {PeakParticles} particles · {Tunnelled} tunnelled · {Dropped} dropped · " +
               $"fps {Format(Fps)} (heavy fire {Format(HeavyFireFps)})" +
               (GunBrains.Any() ? $" · ai pulls {AiPulls} · dodges {AiDodges} · modes {string.Join(", ", AiModes.OrderBy(m => m.Key).Select(m => $"{m.Key} {m.Value}"))}" : "");
    }

    private static string Format(double? fps) => fps is { } v ? v.ToString("0") : "n/a";

    /// <summary>Her shots and ammo this tick; a refilled magazine of the same weapon is a reload.</summary>
    private void RecordWeapon()
    {
        var weapon = _player.Weapon;
        if (weapon is not null && weapon == _weapon && weapon.Magazine > _magazine) Reloads++;
        _weapon = weapon ?? _weapon;
        if (weapon is null) return;
        _magazine = weapon.Magazine;
        var fired = _player.LastFire;
        Shots += fired.Shots;
        AmmoUsed += fired.AmmoUsed;
        if (!weapon.InfiniteAmmo) _expectedAmmo += fired.Shots * Weapon.UsedAmmo(weapon.Class.Data, 0);
    }

    /// <summary>
    /// The tunnel test: a wall-colliding particle that hit no wall this tick must not have crossed level geometry on its way
    /// from where it was drawn last tick to where it is now. Weapon slots (placed at the grip) and particles locked to
    /// their link (moved to it before their sweep) are skipped; a new particle counts from its next tick.
    /// </summary>
    private void RecordParticles(CombatWorld world)
    {
        var seen = new HashSet<Particle>();
        foreach (var p in world.Particles.Particles)
        {
            if (!p.Alive || p.IsSlot || !p.Class.CollidesWithWalls) continue;
            var now = p.Position + p.Offset;
            seen.Add(p);
            bool locked = p.Link is not null && (p.Class.Data.Flags2 & ParticleFlags2.LockPositionToLink) != 0;
            if (_last.TryGetValue(p, out var was) && !locked && p.LastHit is not { Victim: null }
                && Vector3.DistanceSquared(was, now) > 1e-6f && world.Level.Cast(was, now) is not null)
                Tunnelled++;
            _last[p] = now;
        }
        if (_last.Count > seen.Count)
            foreach (var gone in _last.Keys.Where(p => !seen.Contains(p)).ToList()) _last.Remove(gone);
    }
}
