using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using E = OniNextgen.Formats.Templates.ParticleEvent;

namespace OniNextgen.Simulation;

/// <summary>
/// R-HeldBeam (ours; the user's ruling, from their memory of the original): while the player holds fire1 the wave motion
/// cannon's beam stays on (weapons.md §7). The data has no sustained beam. Other holders keep the data's single beam.
/// False brings the data's behaviour back in her hands too.
/// </summary>
public static class SustainedBeam
{
    /// <summary>The ruling's switch.</summary>
    public const bool Enabled = true;

    /// <summary>Ours: the beam's Lifetime timer is held at this many ticks while the trigger keeps it on (any value over the one tick a step takes).</summary>
    public const float KeepAliveTicks = 2;

    /// <summary>The classes it applies to: AutoRelease, the flag of the one self-stopping firing mode in the data (w11_ba1).</summary>
    public static bool Applies(WeaponClass weaponClass) => Enabled && (weaponClass.Data.Flags & WeaponFlags.AutoRelease) != 0;
}

/// <summary>One tick of a weapon's triggers: fire1 (primary) and fire2 (the secondary mode, only with SecondaryFire).</summary>
public readonly record struct WeaponInput(bool Fire, bool AltFire = false);

/// <summary>
/// What a weapon did in one tick: shots (Pulses of a shot slot; a DrainAmmo weapon's shot ticks), ammo spent, whether
/// firing started or stopped (Start/Stop sent), a dry pull (a trigger pressed without the ammo for a shot) and the
/// firing mode that shot (0 primary, 1 secondary; −1 when nothing was shot).
/// </summary>
public readonly record struct WeaponTick(int Shots, int AmmoUsed, bool StartedFiring, bool StoppedFiring, bool Dry, int Mode = -1);

/// <summary>
/// Where a weapon is in its cycle: ready, warming up (DelayBeforeFiring), firing (trigger held, release delay, active
/// frames), cooling down (shot delay), the pause before a reload, the reload itself (until the fighter's reload overlay
/// reaches its action frame) and the pause after it.
/// </summary>
public enum WeaponPhase { Ready, Warmup, Firing, Cooldown, ReloadPause, Reloading, AfterReload }

/// <summary>
/// A weapon's state (docs/formats/weapons.md §1, §7; particles.md §2.4). Attached to a particle world it holds one
/// persistent slot particle per used ONWC slot (null when the slot's class is missing, R-MissingClass) and drives them
/// by events (R-WeaponParticles): each shot sends Pulse to the slots of the firing mode (TriggeredBy = the mode or −1);
/// a slot gets Start when firing begins plus its own DelayBeforeFiring (so the wave motion cannon's charge slot starts
/// at the pull and its beam 75 ticks later) and Stop when firing ends; BackgroundFxStart/Stop when the weapon becomes
/// live (drawn with ammo) or stops being live (holstered, dropped, empty); DelayStart/DelayStop when a shot's cooldown
/// or a reload begins and ends, DelayStop only while live (R-HolsteredFx). Events go to the slot particles only: what they emitted runs on its own (R-Orphans).
/// Firing follows R-Fire: fire1 down (held, for Automatic and DrainAmmo weapons) starts firing when ready and loaded;
/// the shot slot fires every ShotDelay ticks while active (held, ReleaseDelay ticks after release with HasReleaseDelay,
/// at least ActiveFrames ticks, exactly ActiveFrames with AutoRelease when the mode has them); non-automatic weapons fire once per pull.
/// R-HeldBeam: with <see cref="HoldSustains"/> a held trigger keeps a self-stopping mode's beam on.
/// R-Recoil and R-Magazine as weapons.md §7.
/// </summary>
public sealed partial class Weapon
{
    /// <summary>
    /// R-AiAimTurn: an AI holder's shot slot turns toward its aim point only when it is ahead of the muzzle within this
    /// angle (radians). The player's shots leave along the barrel (R-AimPoint).
    /// </summary>
    public const float MaxAimTurn = MathF.PI / 4;

    private readonly Particle?[] _slots;
    private readonly bool[] _started;
    private ParticleWorld? _particles;
    private bool _wantLive, _live, _delay, _shotThisPull, _putAway;
    private bool _wasFire, _wasAltFire;
    private int _mode = -1, _cooldown, _firingTicks, _releaseLeft, _phaseTicks, _pullTicks;
    private bool _sustaining;
    private float _beamTicks, _paidUntil;

    public Weapon(WeaponClass weaponClass, int magazine, bool infiniteAmmo = false)
    {
        Class = weaponClass;
        Magazine = Math.Clamp(magazine, 0, weaponClass.Data.MaxShots);
        InfiniteAmmo = infiniteAmmo;
        _slots = new Particle?[weaponClass.Data.Slots.Count];
        _started = new bool[_slots.Length];
    }

    public WeaponClass Class { get; }
    private OnwcRecord Data => Class.Data;

    /// <summary>Rounds left, in ammo units (MaxShots full).</summary>
    public int Magazine { get; private set; }

    /// <summary>The magazine never decrements (CHAR flag InfiniteAmmo).</summary>
    public bool InfiniteAmmo { get; }

    /// <summary>
    /// R-Recoil: the recoil angle (radians), climbing per shot and returning per tick; it pitches the barrel up (the shots,
    /// the laser and the crosshair with it) unless <see cref="RecoilRaisesAim"/>.
    /// </summary>
    public float Recoil { get; private set; }

    /// <summary>R-Recoil: the holder's share of each shot's RecoilBase (1; an AI's 1 − RecoilCompensation).</summary>
    public float RecoilScale { get; set; } = 1;

    /// <summary>
    /// R-Recoil with RecoilAffectsAiming in the player's hands: each shot's climb goes into her aim
    /// (<see cref="RecoilKick"/>, the host raises the camera by it for good) instead of pitching the barrel.
    /// </summary>
    public bool RecoilRaisesAim { get; set; }

    /// <summary>R-Recoil: how much the recoil angle climbed with the shots of the last <see cref="Step"/> (radians).</summary>
    public float RecoilKick { get; private set; }

    /// <summary>
    /// R-HeldBeam: this holder's held trigger keeps the beam of a self-stopping firing mode on (the fighter sets it each
    /// tick: the player, <see cref="SustainedBeam.Applies"/>). Off, the weapon fires as the data says.
    /// </summary>
    public bool HoldSustains { get; set; }

    /// <summary>R-HeldBeam: the beam of a <see cref="HoldSustains"/> pull is on (the charge before it does not count).</summary>
    public bool BeamOn => Beams(_mode) && Phase == WeaponPhase.Firing && BarrelSlot is var slot && slot >= 0 && _slots[slot] is { Hidden: false };

    public WeaponPhase Phase { get; private set; }

    /// <summary>In the hand, drawn and loaded (BackgroundFxStart sent).</summary>
    public bool Live => _live;

    /// <summary>Not enough ammo for a primary shot.</summary>
    public bool Empty => !HasAmmo(0);

    /// <summary>Shots fired since the weapon was made.</summary>
    public int ShotsFired { get; private set; }

    /// <summary>The persistent slot particle of each ONWC slot while attached (null: missing class, or detached).</summary>
    public IReadOnlyList<Particle?> SlotParticles => _slots;

    /// <summary>The particle world the slots live in (null when detached).</summary>
    public ParticleWorld? Particles => _particles;

    /// <summary>
    /// The last pull is still under way: firing (warm-up, release delay, active frames) or a shot's cooldown that does not
    /// end on the next tick, so a trigger pressed next tick would not fire (R-SemiAuto buffers the press until it clears).
    /// </summary>
    public bool TriggerBusy => _mode >= 0 || _cooldown > 1;

    /// <summary>The pause before the reload is over: the fighter may start the reload overlay.</summary>
    public bool ReloadPauseOver => Phase == WeaponPhase.Reloading;

    /// <summary>
    /// R-Magazine: a character's weapon starts at MaxShots × AmmoPercentage / 100, rounded down to a multiple of the
    /// primary shot's UsedAmmo; 100 (a placed or spawned weapon, R-PlacedAmmo) is full.
    /// </summary>
    public static int StartingMagazine(OnwcRecord data, uint ammoPercentage)
    {
        if (ammoPercentage >= 100) return data.MaxShots;
        int rounds = (int)(data.MaxShots * (long)ammoPercentage / 100);
        int used = UsedAmmo(data, 0);
        return used > 1 ? rounds / used * used : rounds;
    }

    /// <summary>Creates the slot particles in <paramref name="particles"/>, owned by <paramref name="owner"/>; not live yet.</summary>
    public void Attach(ParticleWorld particles, Fighter? owner)
    {
        if (_particles is not null) Detach();
        _particles = particles;
        _putAway = false;
        for (int i = 0; i < _slots.Length; i++)
        {
            var cls = particles.Library.Find(Data.Slots[i].ClassName);
            _slots[i] = cls is null ? null : particles.Create(cls, Vector3.Zero, Quaternion.Identity, Vector3.Zero, owner, slot: true);
        }
    }

    /// <summary>
    /// Takes the slot particles away (Chop, after Stop when firing and BackgroundFxStop when live); the weapon keeps its
    /// magazine. Firing, warm-up and any reload are cancelled.
    /// </summary>
    public void Detach()
    {
        if (_particles is null) return;
        if (_mode >= 0) StopFiring();
        if (InReload) EndPause();
        _wantLive = false;
        UpdateLive();
        foreach (var slot in _slots)
            if (slot is not null) _particles.Kill(slot, raiseDie: false);
        Array.Clear(_slots);
        _particles = null;
        _wasFire = _wasAltFire = false;
    }

    /// <summary>
    /// The holder drew it (true) or put it away (false): BackgroundFxStart/Stop when that makes it live or not. Put away
    /// when it was not live (empty, or attached holstered), it still gets BackgroundFxStop once: slots that show from
    /// their creation hide, and a timer its reload's DelayStart set stops (R-HolsteredFx).
    /// </summary>
    public void SetLive(bool live)
    {
        if (!live && _mode >= 0) StopFiring();   // a cinematic holster, without the holster animation's trigger gate
        bool wasLive = _live;
        _wantLive = live;
        UpdateLive();
        if (!live && !wasLive && !_putAway) Send(E.BackgroundFxStop, -1);
        _putAway = !live;
    }

    /// <summary>
    /// A slot's world transform (row-vector: rows = the particle's X, Y, Z axes, then the position): the slot transform
    /// in the grip (R-Grip); a shot slot leaves along the barrel (its +Y, R-AimPoint) or, given an AI's
    /// <paramref name="aimPoint"/>, is turned so its +Y points there (R-AiAimTurn; not when the point is behind the
    /// muzzle or more than <see cref="MaxAimTurn"/> off the barrel), then pitched up by the recoil (R-Recoil).
    /// </summary>
    public Matrix4x4 SlotWorld(int slot, Matrix4x4 grip, Vector3? aimPoint = null)
    {
        var s = Data.Slots[slot];
        var world = s.Transform * grip;
        if (!s.IsShot) return world;
        var position = world.Translation;
        var y = Vector3.Normalize(new Vector3(world.M21, world.M22, world.M23));
        var direction = y;
        if (aimPoint is { } aim && aim - position is var to && to.LengthSquared() > 1e-6f)
        {
            var wanted = Vector3.Normalize(to);
            if (Vector3.Dot(wanted, y) >= MathF.Cos(MaxAimTurn)) direction = wanted;
        }
        if (Recoil > 0 && !RecoilRaisesAim)
        {
            var axis = Vector3.Cross(direction, Vector3.UnitY);
            if (axis.LengthSquared() > 1e-8f)
                direction = Vector3.Transform(direction, Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), Recoil));
        }
        return Turned(world, y, direction);
    }

    /// <summary>
    /// The slot whose ray is the weapon's barrel (R-AimPoint, R-LaserSight): the first shot slot fire1 triggers (else the
    /// first shot slot); −1 when it has none.
    /// </summary>
    public int BarrelSlot
    {
        get
        {
            int first = -1;
            for (int i = 0; i < Data.Slots.Count; i++)
            {
                if (!Data.Slots[i].IsShot) continue;
                if (Data.Slots[i].TriggeredBy is 0 or -1) return i;
                if (first < 0) first = i;
            }
            return first;
        }
    }

    /// <summary>
    /// R-AimPoint, R-LaserSight: the barrel ray in the grip <paramref name="grip"/>: the <see cref="BarrelSlot"/>'s world
    /// position and its +Y, recoil included: exactly where the player's shot leaves and goes, and where the laser and the
    /// crosshair are drawn. Null without a shot slot.
    /// </summary>
    public AimRay? Barrel(Matrix4x4 grip)
    {
        if (BarrelSlot is var slot && slot < 0) return null;
        var m = SlotWorld(slot, grip);
        return new AimRay(m.Translation, Vector3.Normalize(new Vector3(m.M21, m.M22, m.M23)));
    }

    /// <summary>
    /// One tick: the slots are placed in the grip, the recoil returns, the cooldown and the reload pauses count down, then
    /// the triggers: Start (after each slot's DelayBeforeFiring), Pulse with every shot, Stop when firing ends.
    /// <paramref name="inaccuracy"/> is the shooter's multiplier for Inaccurate emitters, passed on to the shots.
    /// </summary>
    public WeaponTick Step(WeaponInput input, Matrix4x4 grip, Vector3? aimPoint, float inaccuracy = 1)
    {
        bool fire = input.Fire, alt = input.AltFire && Data.FiringModes.Count > 1 && (Data.Flags & WeaponFlags.SecondaryFire) != 0;
        bool firePressed = fire && !_wasFire, altPressed = alt && !_wasAltFire;
        _wasFire = fire;
        _wasAltFire = alt;
        Place(grip, aimPoint, inaccuracy);
        RecoilKick = 0;
        Recoil = MathF.Max(0, Recoil - (Phase == WeaponPhase.Firing ? Data.RecoilFiringReturnSpeed : Data.RecoilReturnSpeed));
        if (_cooldown > 0 && --_cooldown == 0 && _delay && !InReload)
        {
            _delay = false;
            if (_live) Send(E.DelayStop, -1);   // R-HolsteredFx: not while holstered or empty, the Van de Graaff's would switch its arcs on
        }

        int shots = 0, used = 0, shotMode = -1;
        bool started = false, stopped = false, dry = false;
        switch (Phase)
        {
            case WeaponPhase.ReloadPause:
                if (++_phaseTicks >= Data.PauseBeforeReload) Phase = WeaponPhase.Reloading;
                return default;
            case WeaponPhase.Reloading:
                return default;
            case WeaponPhase.AfterReload:
                if (++_phaseTicks < Data.PauseAfterReload) return default;
                EndPause();
                break;
        }

        if (_mode < 0)
        {
            bool automatic = (Data.Flags & (WeaponFlags.Automatic | WeaponFlags.DrainAmmo)) != 0;
            int mode = firePressed || fire && (automatic || Beams(0)) ? 0 : altPressed || alt && automatic ? 1 : -1;   // R-HeldBeam: held through the wait, it pulls
            if (mode >= 0 && _cooldown == 0)
            {
                if (!HasAmmo(mode)) dry = mode == 0 ? firePressed : altPressed;
                else
                {
                    _mode = mode;
                    _pullTicks = _firingTicks = 0;
                    _shotThisPull = false;
                    _releaseLeft = 0;
                    Array.Clear(_started);
                    Phase = WeaponPhase.Warmup;
                    started = true;
                }
            }
        }

        if (_mode >= 0)
        {
            for (int i = 0; i < _slots.Length; i++)
                if (!_started[i] && InMode(i, _mode) && _pullTicks >= Data.Slots[i].DelayBeforeFiring)
                {
                    _started[i] = true;
                    Send(E.Start, i);
                }
            if (Phase == WeaponPhase.Warmup && _pullTicks >= DelayBeforeFiring(_mode)) Phase = WeaponPhase.Firing;
            if (Phase == WeaponPhase.Firing && Beams(_mode))
            {
                if (!_shotThisPull)
                {
                    used = Shoot(_mode);
                    shots = 1;
                    shotMode = _mode;
                    BeginBeam();
                }
                used += StepBeam(fire, ref stopped);
            }
            else if (Phase == WeaponPhase.Firing)
            {
                bool held = _mode == 0 ? fire : alt;
                if (held && (Data.Flags & WeaponFlags.HasReleaseDelay) != 0) _releaseLeft = Data.ReleaseDelay;
                else if (!held && _releaseLeft > 0) _releaseLeft--;
                int activeFrames = ActiveFrames(_mode);
                bool active = (Data.Flags & WeaponFlags.AutoRelease) != 0 && activeFrames > 0
                    ? _firingTicks < activeFrames
                    : held || _releaseLeft > 0 || _firingTicks < activeFrames;
                bool repeats = (Data.Flags & (WeaponFlags.Automatic | WeaponFlags.DrainAmmo)) != 0;
                if (active && _cooldown == 0 && (repeats || !_shotThisPull) && HasAmmo(_mode))
                {
                    used = Shoot(_mode);
                    shots = 1;
                    shotMode = _mode;
                }
                _firingTicks++;
                if (!active || !HasAmmo(_mode))
                {
                    StopFiring();
                    stopped = true;
                }
            }
            if (_mode >= 0) _pullTicks++;
        }
        else if (Phase == WeaponPhase.Cooldown && _cooldown == 0) Phase = WeaponPhase.Ready;
        return new WeaponTick(shots, used, started, stopped, dry, shotMode);
    }

    /// <summary>Whether a reload may begin with <paramref name="spares"/> clips or cells: not a BarabbasWeapon, not full, not already reloading.</summary>
    public bool CanReload(int spares) =>
        spares > 0 && (Data.Flags & WeaponFlags.BarabbasWeapon) == 0 && Magazine < Data.MaxShots
        && !InReload;

    /// <summary>
    /// R-Reload: firing stops and the pause before the reload begins (DelayStart); after PauseBeforeReload ticks
    /// <see cref="ReloadPauseOver"/> holds until <see cref="CompleteReload"/> or <see cref="CancelReload"/>. False when
    /// no reload may begin (spares are the fighter's business).
    /// </summary>
    public bool BeginReload()
    {
        if (!CanReload(1)) return false;
        if (_mode >= 0) StopFiring();
        Phase = Data.PauseBeforeReload == 0 ? WeaponPhase.Reloading : WeaponPhase.ReloadPause;
        _phaseTicks = 0;
        _delay = true;
        Send(E.DelayStart, -1);
        return true;
    }

    /// <summary>The reload overlay reached its action frame: the magazine is full (what was left is wasted), the pause after it begins.</summary>
    public void CompleteReload()
    {
        if (Phase is not (WeaponPhase.ReloadPause or WeaponPhase.Reloading)) return;
        Magazine = Data.MaxShots;
        Phase = WeaponPhase.AfterReload;
        _phaseTicks = 0;
        UpdateLive();
    }

    /// <summary>R-ReloadCancel: a reload interrupted before its action frame ends with the magazine unchanged.</summary>
    public void CancelReload()
    {
        if (Phase is WeaponPhase.ReloadPause or WeaponPhase.Reloading) EndPause();
    }

    /// <summary>R-HeldBeam: firing mode <paramref name="mode"/> is a beam this holder sustains (one with ActiveFrames, not fire2).</summary>
    private bool Beams(int mode) => HoldSustains && mode >= 0 && (Data.Flags & WeaponFlags.AutoRelease) != 0 && ActiveFrames(mode) > 0;

    /// <summary>R-HeldBeam: the shot's Start set the beam's length, from data (w12_ba2_e02: 0.71 s); its cost pays for that long.</summary>
    private void BeginBeam()
    {
        float life = BarrelSlot is var slot && slot >= 0 && _slots[slot] is { } beam ? beam.LifeLeft : float.PositiveInfinity;
        _beamTicks = float.IsFinite(life) && life > 0 ? life : ActiveFrames(_mode);
        _paidUntil = _beamTicks;
        _sustaining = false;
    }

    /// <summary>
    /// R-HeldBeam, a tick of the beam: until its length is up it runs as a tap's. Held at that point it stays on: its timer
    /// is kept from running out and each further cell buys the data's time (length / UsedAmmo). Released, or out of cells, it stops.
    /// Unheld it ends as the data says, ActiveFrames after the shot. Returns the cells spent.
    /// </summary>
    private int StepBeam(bool held, ref bool stopped)
    {
        int spent = 0;
        if (held && _firingTicks + 1 >= _beamTicks && _slots[BarrelSlot] is { Hidden: false }) _sustaining = true;   // not once it has ended
        bool over = _sustaining ? !held : _firingTicks >= ActiveFrames(_mode);
        while (_sustaining && !over && _firingTicks >= _paidUntil)
        {
            if (!InfiniteAmmo && Magazine == 0) over = true;
            else
            {
                if (!InfiniteAmmo)
                {
                    Magazine--;
                    spent++;
                }
                _paidUntil += _beamTicks / Math.Max(1, UsedAmmo(Data, _mode));
            }
        }
        if (spent > 0) UpdateLive();
        _firingTicks++;
        if (over)
        {
            StopFiring();
            stopped = true;
        }
        else if (_sustaining && _slots[BarrelSlot] is { } beam) beam.LifeLeft = MathF.Max(beam.LifeLeft, SustainedBeam.KeepAliveTicks);
        return spent;
    }

    private bool InReload => Phase is WeaponPhase.ReloadPause or WeaponPhase.Reloading or WeaponPhase.AfterReload;

    /// <summary>The ammo one shot of firing mode <paramref name="mode"/> spends: the UsedAmmo of its shot slots.</summary>
    public static int UsedAmmo(OnwcRecord data, int mode) =>
        data.Slots.Where(s => s.IsShot && (s.TriggeredBy == mode || s.TriggeredBy == -1)).Sum(s => s.UsedAmmo);

    private bool InMode(int slot, int mode) => Data.Slots[slot].TriggeredBy is var t && (t == mode || t == -1);

    private bool HasAmmo(int mode) => InfiniteAmmo || Magazine >= Math.Max(1, UsedAmmo(Data, mode));

    private int ShotDelay(int mode) => ShotSlots(mode).Select(s => (int)s.ShotDelay).DefaultIfEmpty(0).Max();
    private int ActiveFrames(int mode) => ShotSlots(mode).Select(s => (int)s.ActiveFrames).DefaultIfEmpty(0).Max();
    private int DelayBeforeFiring(int mode) => ShotSlots(mode).Select(s => (int)s.DelayBeforeFiring).DefaultIfEmpty(0).Max();

    private IEnumerable<OnwcParticleSlot> ShotSlots(int mode) =>
        Data.Slots.Where(s => s.IsShot && (s.TriggeredBy == mode || s.TriggeredBy == -1));

    /// <summary>A shot: Pulse to the mode's slots, the ammo, the cooldown (DelayStart) and the recoil.</summary>
    private int Shoot(int mode)
    {
        int used = UsedAmmo(Data, mode);
        if (!InfiniteAmmo) Magazine = Math.Max(0, Magazine - used);
        ShotsFired++;
        _shotThisPull = true;
        float before = Recoil;
        Recoil = MathF.Min(Data.RecoilMax, Recoil + Data.RecoilBase * RecoilScale);
        RecoilKick += MathF.Max(0, Recoil - before);
        for (int i = 0; i < _slots.Length; i++)
            if (InMode(i, mode)) Send(E.Pulse, i);
        _cooldown = ShotDelay(mode);
        if (_cooldown > 0)
        {
            _delay = true;
            Send(E.DelayStart, -1);
        }
        UpdateLive();
        return InfiniteAmmo ? 0 : used;
    }

    /// <summary>
    /// R-FireGate: the shooter cannot use the weapon (stunned, hit, thrown, attacking): firing under way stops at once,
    /// with no release-delay tail, minimum active frames or warm-up left to run; the cooldown goes on.
    /// </summary>
    public void Interrupt()
    {
        if (_mode >= 0) StopFiring();
    }

    /// <summary>Firing ends: Stop to the slots that were started; cooling down or ready.</summary>
    private void StopFiring()
    {
        if (_sustaining)
        {
            // R-HeldBeam (ours, from the data): the gap after a beam is the tap's, ShotDelay less the beam's length.
            _sustaining = false;
            int recovery = (int)MathF.Round(ShotDelay(_mode) - _beamTicks);
            if (recovery > _cooldown)
            {
                if (_cooldown == 0)
                {
                    _delay = true;
                    Send(E.DelayStart, -1);
                }
                _cooldown = recovery;
            }
        }
        for (int i = 0; i < _slots.Length; i++)
            if (_started[i])
            {
                _started[i] = false;
                Send(E.Stop, i);
            }
        _mode = -1;
        Phase = _cooldown > 0 ? WeaponPhase.Cooldown : WeaponPhase.Ready;
    }

    /// <summary>A reload pause ends (done or cancelled): DelayStop unless a shot's cooldown still runs.</summary>
    private void EndPause()
    {
        Phase = _cooldown > 0 ? WeaponPhase.Cooldown : WeaponPhase.Ready;
        if (_delay && _cooldown == 0)
        {
            _delay = false;
            if (_live) Send(E.DelayStop, -1);   // R-HolsteredFx
        }
    }

    private void UpdateLive()
    {
        bool live = _wantLive && _particles is not null && !Empty;
        if (live == _live) return;
        _live = live;
        Send(live ? E.BackgroundFxStart : E.BackgroundFxStop, -1);
    }

    /// <summary>Sends an event to one slot particle, or to all of them (<paramref name="slot"/> −1).</summary>
    private void Send(E e, int slot)
    {
        if (_particles is null) return;
        if (slot >= 0)
        {
            if (_slots[slot] is { } p) _particles.Send(p, e);
            return;
        }
        foreach (var p in _slots)
            if (p is not null) _particles.Send(p, e);
    }

    private void Place(Matrix4x4 grip, Vector3? aimPoint, float inaccuracy)
    {
        if (_particles is null) return;
        for (int i = 0; i < _slots.Length; i++)
        {
            if (_slots[i] is not { Alive: true } p) continue;
            var m = SlotWorld(i, grip, aimPoint);
            var y = new Vector3(m.M21, m.M22, m.M23);
            var z = new Vector3(m.M31, m.M32, m.M33);
            _particles.Place(p, m.Translation, ParticleMath.Frame(y, z));
            p.Inaccuracy = inaccuracy;
            p.SweepOrigin = grip.Translation;   // R-MuzzleSweep
        }
    }

    /// <summary>The frame turned by the shortest rotation that takes <paramref name="from"/> to <paramref name="to"/> (position kept).</summary>
    internal static Matrix4x4 Turned(Matrix4x4 m, Vector3 from, Vector3 to)
    {
        float dot = Math.Clamp(Vector3.Dot(from, to), -1, 1);
        var axis = Vector3.Cross(from, to);
        if (axis.LengthSquared() < 1e-12f) return m;
        var q = Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Acos(dot));
        var x = Vector3.Transform(new Vector3(m.M11, m.M12, m.M13), q);
        var y = Vector3.Transform(new Vector3(m.M21, m.M22, m.M23), q);
        var z = Vector3.Transform(new Vector3(m.M31, m.M32, m.M33), q);
        return new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, m.M41, m.M42, m.M43, 1);
    }
}
