using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

public sealed partial class CombatWorld
{
    internal void VisitState(IStateVisitor v)
    {
        _nextId = v.Int(_nextId);
        _nextItemId = v.Int(_nextItemId);
        Tick = v.Int(Tick);
        DisableFade = v.Bool(DisableFade);
        _acted = v.Bool(_acted);
        foreach (var f in _fighters) f.VisitState(v);
        VisitItemsAndEvents(v);
        VisitParticles(v);
        VisitTokens(v);
    }

    /// <summary>Task 5.</summary>
    partial void VisitItemsAndEvents(IStateVisitor v);

    /// <summary>Task 6.</summary>
    partial void VisitParticles(IStateVisitor v);

    /// <summary>Task 7.</summary>
    partial void VisitTokens(IStateVisitor v);
}

public sealed partial class Fighter
{
    internal void VisitState(IStateVisitor v)
    {
        Team = v.Int(Team);
        Invincible = v.Bool(Invincible);
        Unkillable = v.Bool(Unkillable);
        Unstoppable = v.Bool(Unstoppable);
        WeaponImmune = v.Bool(WeaponImmune);
        BossShield = v.Bool(BossShield);
        ScriptedSuper = v.Float(ScriptedSuper);
        ShieldHitAt = v.Int(ShieldHitAt);
        CloakedFor = v.Int(CloakedFor);
        DeathLocked = v.Bool(DeathLocked);
        ShadowOff = v.Bool(ShadowOff);
        NoCollision = v.Bool(NoCollision);
        HurtFired = v.Bool(HurtFired);
        DefeatedFired = v.Bool(DefeatedFired);
        LastStruck = v.Int(LastStruck);
        Health = v.Int(Health);
        LastShotFlashTick = v.OptInt(LastShotFlashTick);
        KnockdownSum = v.Float(KnockdownSum);
        Holstered = v.Bool(Holstered);
        PendingHypo = v.Int(PendingHypo);
        HolsterForced = v.Bool(HolsterForced);
        AimPoint = v.OptVec3(AimPoint);
        AimKick = v.Float(AimKick);
        Aim = v.Opt(Aim, StateCodecs.Aim);
        ReloadRule = v.Enum(ReloadRule);
        LastFire = StateCodecs.Fired(v, LastFire);
        Inaccuracy = v.Float(Inaccuracy);
        WantedPickUp = v.Item(WantedPickUp);
        Disarming = v.Fighter(Disarming);
        Intent = StateCodecs.Intent(v, Intent);
        Target = v.Fighter(Target);
        DownHitTaken = v.Bool(DownHitTaken);
        _move = StateCodecs.Move(v, _move);
        for (int i = 0; i < _spheres.Length; i++) _spheres[i] = StateCodecs.Ball(v, _spheres[i]);
        _spheresPosed = v.Bool(_spheresPosed);
        _combatUntil = v.Int(_combatUntil);
        _staggerUntil = v.Int(_staggerUntil);
        _poisonedAt = v.Int(_poisonedAt);
        _poisonIn = v.Int(_poisonIn);
        _stunAfterStagger = v.Int(_stunAfterStagger);
        v.List(_knocks, static (s, k) =>
        {
            var push = s.Vec2(k.Item1);
            float amount = s.Float(k.Item2);
            return (push, amount, s.Int(k.Item3));
        });
        _thrownBy = v.Fighter(_thrownBy);
        _slide = v.Vec2(_slide);
        _slideTicks = v.Int(_slideTicks);
        _selfDamageTransitions = v.Int(_selfDamageTransitions);
        _selfDamageFrame = v.Int(_selfDamageFrame);
        _handBone = v.Int(_handBone);
        _weaponVarient = v.Enum(_weaponVarient);
        _reloadOverlay = v.Animation(_reloadOverlay);
        _reloadStarted = v.Bool(_reloadStarted);
        _reloadHeld = v.Bool(_reloadHeld);
        _pickUpHeld = v.Bool(_pickUpHeld);
        _holsterHeld = v.Bool(_holsterHeld);
        _dropHeld = v.Bool(_dropHeld);
        _hypoHeld = v.Bool(_hypoHeld);
        _heldEmpty = v.Bool(_heldEmpty);
        _tauntHeld = v.Bool(_tauntHeld);
        _healthAtShoot = v.Int(_healthAtShoot);
        _hypoTimer = v.Int(_hypoTimer);
        _pickup = v.Item(_pickup);
        _pickupAnimation = v.Animation(_pickupAnimation);
        _holsterAnimation = v.Animation(_holsterAnimation);
        _actionTransitions = v.Int(_actionTransitions);
        _drawing = v.Bool(_drawing);
        _disarmAnimation = v.Animation(_disarmAnimation);
        _disarmTransitions = v.Int(_disarmTransitions);
        _dropTransitions = v.Int(_dropTransitions);
        Controller.VisitState(v);
        Attacks.VisitState(v);
        Inventory.VisitState(v);
        VisitWeaponAndHits(v);
        VisitBrain(v);
    }

    /// <summary>Task 5.</summary>
    partial void VisitWeaponAndHits(IStateVisitor v);

    /// <summary>Task 7.</summary>
    partial void VisitBrain(IStateVisitor v);
}

public sealed partial class CharacterController
{
    internal void VisitState(IStateVisitor v)
    {
        v.Rng(_random);
        _forced = v.OptEnum(_forced);
        _forcedFrom = v.OptEnum(_forcedFrom);
        _atomicRelease = v.Int(_atomicRelease);
        _previousVarient = v.Enum(_previousVarient);
        _lastVelocity = v.Vec2(_lastVelocity);
        _blendFromVelocity = v.Vec2(_blendFromVelocity);
        _jumpBuffer = v.Int(_jumpBuffer);
        _crouchBuffer = v.Int(_crouchBuffer);
        _jumpWasHeld = v.Bool(_jumpWasHeld);
        _crouchWasHeld = v.Bool(_crouchWasHeld);
        _wasMoving = v.Bool(_wasMoving);
        _moveReleasedTick = v.Int(_moveReleasedTick);
        _sprintLatched = v.Bool(_sprintLatched);
        _carryMomentum = v.Bool(_carryMomentum);
        _jetpack = v.Bool(_jetpack);
        _freeFace = v.OptFloat(_freeFace);
        _airTicks = v.Int(_airTicks);
        _flipLifted = v.Bool(_flipLifted);
        foreach (var overlay in _overlays) overlay.VisitState(v);
        Position = v.Vec3(Position);
        Facing = v.Float(Facing);
        PreviousPosition = v.Vec3(PreviousPosition);
        PreviousFacing = v.Float(PreviousFacing);
        Animation = v.Animation(Animation)!;
        Frame = v.Int(Frame);
        OnFloor = v.Bool(OnFloor);
        VerticalVelocity = v.Float(VerticalVelocity);
        Momentum = v.Vec2(Momentum);
        ApexY = v.Float(ApexY);
        LastFallHeight = v.Float(LastFallHeight);
        JustLanded = v.Bool(JustLanded);
        Tick = v.Int(Tick);
        Transitions = v.Int(Transitions);
        BlendLength = v.Int(BlendLength);
        Varient = v.Enum(Varient);
        WeaponVarient = v.Enum(WeaponVarient);
        PanicVarient = v.Bool(PanicVarient);
        Shape = StateCodecs.Shape(v, Shape);
        LastMove = StateCodecs.Moved(v, LastMove);
        Velocity = v.Vec2(Velocity);
        InCombat = v.Bool(InCombat);
        HoldTicks = v.Int(HoldTicks);
        HoldType = v.Enum(HoldType);
        if (v.Bool(LandAs.HasValue))
        {
            var (type, from) = LandAs.GetValueOrDefault();
            var t = v.Enum(type);
            LandAs = (t, v.OptEnum(from));
        }
        else LandAs = null;
        TransitionTurn = v.Float(TransitionTurn);
        ScriptLockLeft = v.Int(ScriptLockLeft);
        Driven = v.Bool(Driven);
        _wedgedTicks = v.Int(_wedgedTicks);
    }
}

public sealed partial class OverlayPlayer
{
    internal void VisitState(IStateVisitor v)
    {
        Animation = v.Animation(Animation);
        Frame = v.Int(Frame);
        ActionNow = v.Bool(ActionNow);
        EndedNow = v.Bool(EndedNow);
    }
}

public sealed partial class AttackControl
{
    internal void VisitState(IStateVisitor v)
    {
        _punchHeld = v.Bool(_punchHeld);
        _kickHeld = v.Bool(_kickHeld);
        _crouchHeld = v.Bool(_crouchHeld);
        _crouchPressTick = v.Int(_crouchPressTick);
        _waited = v.Int(_waited);
        _attack = v.Animation(_attack);
        _attackTransitions = v.Int(_attackTransitions);
        _attackStart = v.Int(_attackStart);
        _pauseUntil = v.Int(_pauseUntil);
        _face = v.OptVec2(_face);
        _freeMove = v.Bool(_freeMove);
        _heldDirection = v.Enum(_heldDirection);
        _stepState = v.Enum(_stepState);
        _stepTick = v.Int(_stepTick);
        Pending = v.Opt(Pending, StateCodecs.Press);
    }
}

public sealed partial class Inventory
{
    internal void VisitState(IStateVisitor v)
    {
        Clips = v.Int(Clips);
        Cells = v.Int(Cells);
        Hypos = v.Int(Hypos);
        Shields = v.Int(Shields);
        Cloaks = v.Int(Cloaks);
        Lsi = v.Bool(Lsi);
        Uncapped = v.Bool(Uncapped);
    }
}

public sealed partial class PlayerBrain
{
    internal void VisitState(IStateVisitor v)
    {
        _stanceUntil = v.Int(_stanceUntil);
        _swapHeld = v.Bool(_swapHeld);
        _fireHeld = v.Bool(_fireHeld);
        _fireBuffered = v.Bool(_fireBuffered);
        _fireBlocked = v.Int(_fireBlocked);
        Input = StateCodecs.Input(v, Input);
        InStance = v.Bool(InStance);
        AimTarget = v.Fighter(AimTarget);
    }
}

public sealed partial class InputLock
{
    internal void VisitState(IStateVisitor v)
    {
        _yaw = v.Float(_yaw);
        Allowed = v.Enum(Allowed);
        InputEnabled = v.Bool(InputEnabled);
    }
}

public sealed partial class ScriptCharacters
{
    public void VisitState(IStateVisitor v)
    {
        _nextIndex = v.Int(_nextIndex);
        v.List(_all, static (s, c) => s.Character(c)!);
        v.List(_startScripts, static (s, c) => s.Character(c)!);
        var placements = _world.Data.Placements;
        var tables = v.Tables;
        v.Set(_created, (s, p) => placements[s.Int(p is null ? -1 : s.Tables.PlaceOf(placements, p))],
            Comparer<CharacterPlacement>.Create((a, b) => tables.PlaceOf(placements, a).CompareTo(tables.PlaceOf(placements, b))));
    }
}

public sealed partial class Doors
{
    public void VisitState(IStateVisitor v)
    {
        foreach (var door in _all) door.VisitState(v);
    }
}

public sealed partial class DoorState
{
    internal void VisitState(IStateVisitor v)
    {
        Phase = v.Enum(Phase);
        Frame = v.Int(Frame);
        HeldTicks = v.Int(HeldTicks);
        Locked = v.Bool(Locked);
        Jammed = v.Bool(Jammed);
    }
}

public sealed partial class PieceSwitch
{
    /// <summary>Every piece's hide reasons; in the reader they go to the collision at once and the view at the next drain.</summary>
    internal void VisitState(IStateVisitor v)
    {
        v.Map(_reasons, static (s, k) => s.Piece(k), static (s, r) => s.Enum(r), StateOrder.Pieces);
        if (!v.Loading) return;
        foreach (var (key, reasons) in _reasons) _target.SetPiece(key, Visible(reasons), Solid(reasons));
    }

    /// <summary>After a restore the view takes every piece, not only the changed ones (spec §4.2).</summary>
    internal void MarkAllChanged()
    {
        _changed.Clear();
        _pending.Clear();
        foreach (var key in _reasons.Keys.OrderBy(k => k, StateOrder.Pieces))
        {
            _changed.Add(key);
            _pending.Add(key);
        }
    }
}

public sealed partial class AiNoiseChannel
{
    public void VisitState(IStateVisitor v)
    {
        v.List(_pending, StateCodecs.Noise);
        v.List(_heard, StateCodecs.Noise);
        v.Map(_halfway, static (s, f) => s.Fighter(f)!, static (s, n) => s.Int(n), StateOrder.Fighters);
        v.Map(_thrown, static (s, f) => s.Fighter(f)!, static (s, f) => s.Fighter(f)!, StateOrder.Fighters);
    }
}
