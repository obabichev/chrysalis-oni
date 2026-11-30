using System.Numerics;
using OniNextgen.Formats.Templates;
using G = OniNextgen.Simulation.CharacterController.StateGroup;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Simulation;

/// <summary>A punch or kick press with the direction (relative to the facing) and crouch held when it was made.</summary>
public readonly record struct AttackPress(bool Kick, MoveDirection Direction, bool Crouch, int Tick);

/// <summary>Which attack type a press asks for (docs/formats/throws-and-inputs.md §3 and §4).</summary>
public static class AttackInput
{
    /// <summary>
    /// R-AttackInput: the type a press asks for in a lookup state, without combos or throws; null when no rule applies
    /// (the press is dropped, R-AttackHole). Start steps and walking ask like standing (R-DirFirst looks them up there).
    /// </summary>
    public static AnimationType? Basic(AnimationState state, AttackPress p)
    {
        T Pick(T punch, T kick) => p.Kick ? kick : punch;
        switch (CharacterController.Group(state))
        {
            case G.Standing or G.RunStart or G.BackStart or G.SideStart or G.Walking:
                if (p.Crouch) return Pick(T.PunchLow, T.KickLow);
                // Willow and Twister kicks: forward + kick out of the first back step or sidestep (§2.1).
                if (p.Kick && p.Direction == MoveDirection.Forward && state is S.RunBackStart or S.SidestepLeftStart or S.SidestepRightStart)
                    return T.KickForward;
                return p.Direction switch
                {
                    MoveDirection.Forward => Pick(T.PunchForward, T.KickForward),
                    MoveDirection.Back => Pick(T.PunchBack, T.KickBack),
                    MoveDirection.Left => Pick(T.PunchLeft, T.KickLeft),
                    MoveDirection.Right => Pick(T.PunchRight, T.KickRight),
                    _ => Pick(T.Punch, T.Kick),
                };
            case G.Crouched when state == S.CrouchStart:
                // Crouch held: the low attacks; crouch released while standing up: the heavy rising attacks.
                return p.Crouch ? Pick(T.PunchLow, T.KickLow) : Pick(T.Punch, T.Kick);
            case G.Crouched or G.CrouchMoving:
                return p.Direction == MoveDirection.Forward ? Pick(T.PunchForward, T.KickForward) : Pick(T.PunchLow, T.KickLow);
            case G.Running:
                return Pick(T.RunPunch, T.RunKick);
            case G.RunningBack:
                return Pick(T.RunBackPunch, T.RunBackKick);
            case G.Sidestepping:
                return state is S.SidestepLeftLeftDown or S.SidestepLeftRightDown
                    ? Pick(T.SidestepLeftPunch, T.SidestepLeftKick)
                    : Pick(T.SidestepRightPunch, T.SidestepRightKick);
            case G.Air:
                return p.Direction == MoveDirection.Back ? Pick(T.PunchBack, T.KickBack) : Pick(T.Punch, T.Kick);
            case G.Fallen:
                // Getting up with an attack (§2.5): back + kick turns round, otherwise the punch or kick get-up.
                return p.Kick && p.Direction == MoveDirection.Back ? T.GetupKickBack : Pick(T.Punch, T.Kick);
            default:
                return null;
        }
    }

    /// <summary>
    /// R-ComboGrammar: the next combo type after <paramref name="last"/> for a press without a direction (Kick3Fw: with
    /// forward), or null when the press starts a new chain. Only standing combos exist.
    /// </summary>
    public static AnimationType? ComboStep(AnimationType last, AttackPress p) => (last, p.Kick, p.Direction) switch
    {
        (T.Punch, false, MoveDirection.None) => T.Punch2,
        (T.Punch2, false, MoveDirection.None) => T.Punch3,
        (T.Punch2, true, MoveDirection.None) => T.PPK,
        (T.Punch3, false, MoveDirection.None) => T.Punch4,
        (T.PPK, true, MoveDirection.None) => T.PPKK,
        (T.PPKK, true, MoveDirection.None) => T.PPKKK,
        (T.PPKKK, true, MoveDirection.None) => T.PPKKKK,
        (T.Kick, true, MoveDirection.None) => T.Kick2,
        (T.Kick2, true, MoveDirection.None) => T.Kick3,
        (T.Kick2, true, MoveDirection.Forward) => T.Kick3Fw,
        _ => null,
    };
}

/// <summary>
/// A fighter's attack input over time (throws-and-inputs.md §3–4): finds punch and kick presses, keeps them buffered,
/// follows the combo tree, applies the pauses after attacks, and starts the attack animations on the controller.
/// </summary>
public sealed partial class AttackControl
{
    private readonly Fighter _fighter;
    private bool _punchHeld, _kickHeld, _crouchHeld;
    private int _crouchPressTick = int.MinValue / 2;
    private int _waited;
    private MoveAnimation? _attack;
    private int _attackTransitions = -1, _attackStart;
    private int _pauseUntil;
    private Vector2? _face;

    /// <summary>R-DiagonalRun this tick: a diagonal held turns her body off the camera heading, which every attack and throw starts from.</summary>
    private bool _diagonal;
    private bool _freeMove;
    private MoveDirection _heldDirection;
    private AnimationState _stepState;
    private int _stepTick = int.MinValue / 2;

    internal AttackControl(Fighter fighter) => _fighter = fighter;

    /// <summary>The press waiting to be served (R-Buffer), if any.</summary>
    public AttackPress? Pending { get; private set; }

    /// <summary>The attack type of the current chain while its animation plays or its pause lasts, else null.</summary>
    public AnimationType? LastAttack => InChain ? _attack!.Type : null;

    /// <summary>R-Pause: no new attack or movement until this tick (blocking still works).</summary>
    public bool Paused => _fighter.World.Tick < _pauseUntil;

    private CharacterController C => _fighter.Controller;
    private CombatSettings Settings => _fighter.World.Settings;
    private int Tick => _fighter.World.Tick;

    /// <summary>
    /// R-ComboWindow, the original player [L]: a combo press still counts this many ticks after the chain's attack ended
    /// (<see cref="MeleeBuffer.Original"/> and later modes; the AI keeps the chain only while the attack or its pause lasts).
    /// </summary>
    public const int ComboLateTicks = 10;

    /// <summary>
    /// The chain's attack still plays, or its pause lasts (up to and including the tick it ends), or (not for the AI)
    /// it ended at most <see cref="ComboLateTicks"/> ago.
    /// </summary>
    private bool InChain => _attack is not null
                            && (Playing || Tick <= _pauseUntil || (Mode != MeleeBuffer.Ai && Tick <= AttackEnd + ComboLateTicks));

    /// <summary>The chain's attack is the animation playing.</summary>
    private bool Playing => ReferenceEquals(C.Animation, _attack) && C.Transitions == _attackTransitions;

    /// <summary>The tick the chain's attack ends on (it plays one frame a tick from <see cref="_attackStart"/>).</summary>
    private int AttackEnd => _attackStart + _attack!.FrameCount;

    private MeleeBuffer Mode => _fighter.MeleeBuffer;

    /// <summary>R-PressWindow: a press made while she is busy counts when she is free again within this many ticks.</summary>
    private int PressWindow => C.Settings.InputBufferTicks + 1;

    /// <summary>Forgets the chain and any buffered press (the fighter was hit, thrown or died).</summary>
    public void Break()
    {
        Pending = null;
        _attack = null;
        _pauseUntil = 0;
    }

    /// <summary>Called once per tick before the controller moves: reads presses, ends attacks, serves the buffered press.</summary>
    internal void Update(CombatIntent intent, MovementIntent move)
    {
        _face = move.Face is { } f && f.LengthSquared() > 1e-8f ? f : null;
        _freeMove = move.FreeMove && _face is not null;
        _diagonal = move.Diagonal != DiagonalMode.Off && _face is { } heading && MoveDirections.TurnsBody(heading, move.Direction);
        TrackFirstStep(move);
        var early = ReadPresses(intent, move);
        EndAttack();
        Serve();
        if (early is { } e && Pending == e.Press) (Pending, _waited) = (e.Before, e.Waited);   // R-PressWindow: it could not start now: dropped
    }

    /// <summary>
    /// <see cref="FightMovement"/>: she no longer plays Oni's first back step or sidestep, so what forward + kick needs of
    /// it (the Willow and Twister kicks) is remembered: the direction was pressed from standing, and how long ago.
    /// </summary>
    private void TrackFirstStep(MovementIntent move)
    {
        var held = _freeMove ? MoveDirections.Of(move.Direction, MathF.Atan2(_face!.Value.X, _face.Value.Y)) : MoveDirection.None;
        if (held != _heldDirection && held is MoveDirection.Back or MoveDirection.Left or MoveDirection.Right
            && CharacterController.Group(C.State) is G.Standing or G.RunStart)
        {
            _stepState = held switch
            {
                MoveDirection.Back => S.RunBackStart,
                MoveDirection.Left => S.SidestepLeftStart,
                _ => S.SidestepRightStart,
            };
            _stepTick = Tick;
        }
        _heldDirection = held;
    }

    /// <summary>The first step she would still be taking, or null: its length is that of Oni's own (R-DirFirst).</summary>
    private AnimationState? FirstStep()
    {
        var type = _stepState switch
        {
            S.RunBackStart => T.RunBackwardsStart,
            S.SidestepLeftStart => T.RunSidestepLeftStart,
            _ => T.RunSidestepRightStart,
        };
        return C.Moves.Candidates(S.Standing, type, C.Varient) is { Count: > 0 } step && Tick - _stepTick <= step[0].Animation.FrameCount
            ? _stepState : null;
    }

    /// <summary>The lookup state a press asks from: <see cref="CharacterController.State"/>, or in free movement the stance state it stands for.</summary>
    private AnimationState StateFor(AttackPress p)
    {
        if (!_freeMove) return C.State;
        if (p is { Kick: true, Direction: MoveDirection.Forward } && !C.Animation.IsAttack
            && CharacterController.Group(C.State) is G.Standing or G.RunStart && FirstStep() is { } step)
            return step;
        float heading = MathF.Atan2(_face!.Value.X, _face.Value.Y);
        // In the air what counts is where she flies, as the jump she would have made does in the stance.
        return FightMovement.StanceState(C.State, C.OnFloor ? p.Direction : MoveDirections.Of(C.Momentum, heading));
    }

    /// <summary>
    /// Reads this tick's punch or kick press into <see cref="Pending"/>. A press too early for R-PressWindow is still
    /// looked up at once, as the original does: returned with the press it displaced, so that <see cref="Update"/> drops
    /// it again unless it started this tick (a shortcut that replaces the atomic animation: the throws from the first run
    /// step, level 18's ZomKonokoThrow).
    /// </summary>
    private (AttackPress Press, AttackPress? Before, int Waited)? ReadPresses(CombatIntent intent, MovementIntent move)
    {
        bool punch = intent.Punch && !_punchHeld, kick = intent.Kick && !_kickHeld;
        bool crouchPress = move.Crouch && !_crouchHeld;
        _punchHeld = intent.Punch;
        _kickHeld = intent.Kick;
        _crouchHeld = move.Crouch;
        if (crouchPress && CharacterController.Group(C.State) == CharacterController.StateGroup.Standing) _crouchPressTick = Tick;
        if (!punch && !kick) return null;
        // R-StanceInput: a direction counts relative to where she is turning to face (the combat stance's camera
        // heading, an AI's target), so a press does not depend on how far her turn has got.
        float facing = _face is { } face ? MathF.Atan2(face.X, face.Y) : C.Facing;
        var press = new AttackPress(Kick: kick && !punch, MoveDirections.Of(move.Direction, facing), move.Crouch, Tick);
        if (Mode == MeleeBuffer.Original && Paused) return null;   // the soft pause refuses every attack [L]
        (AttackPress, AttackPress?, int)? early = InPressWindow() ? null : (press, Pending, _waited);   // R-PressWindow: too early
        Pending = press;
        _waited = 0;
        return early;
    }

    /// <summary>
    /// R-PressWindow: whether a press made now is kept. The AI keeps every press. The player's counts only when she is
    /// free again within <see cref="PressWindow"/> ticks: the rest of an atomic animation, or a hold (block, stagger)
    /// (an earlier one is only tried at once, <see cref="ReadPresses"/>);
    /// <see cref="MeleeBuffer.Original"/> drops every attack press during a pause, as the original's soft pause refused
    /// attacks [L].
    /// </summary>
    private bool InPressWindow()
    {
        if (Mode == MeleeBuffer.Ai) return true;
        if (Mode == MeleeBuffer.Original && Paused) return false;
        int busy = Math.Max(C.HoldTicks, C.CanInterrupt ? 0 : C.Animation.FrameCount - C.Frame);
        return busy <= PressWindow;
    }

    /// <summary>
    /// The attack just ended: a buffered combo press that is a direct link follows at once (R-ComboLink); otherwise the
    /// pause applies first (R-Pause).
    /// </summary>
    private void EndAttack()
    {
        if (_attack is null || !ReferenceEquals(C.Animation, _attack) || C.Transitions != _attackTransitions) return;
        if (C.Frame < C.Animation.FrameCount || Paused) return;
        if (Pending is { } p && Next(p) is { } next && IsLink(next)) return;   // served below without a pause
        int pause = _attack.HardPause + _attack.SoftPause;
        if (pause <= 0) return;
        if (Mode == MeleeBuffer.Original) Pending = null;   // R-PressWindow: the soft pause refuses an attack that is not a link [L]
        _pauseUntil = Tick + pause;
        C.Hold(pause);
    }

    private void Serve()
    {
        if (Pending is not { } p || C.HoldTicks > 0 || !_fighter.Alive) return;   // held (pause, block, stagger): it waits
        if (Next(p) is not { } type)
        {
            Pending = null;   // R-AttackHole
            return;
        }
        var (from, blend) = (default(AnimationState?), default(int?));
        if (IsLink(type)) blend = Settings.LinkBlend;
        var state = StateFor(p);
        // R-Throw: forward + punch/kick standing (or in the first run step), or punch/kick while running, throws when it can.
        bool standingThrow = type is AnimationType.PunchForward or AnimationType.KickForward
                             && state is AnimationState.Standing or AnimationState.RunStart;
        bool runningThrow = type is AnimationType.RunPunch or AnimationType.RunKick;
        float wasFacing = C.Facing;
        // FightMovement, R-DiagonalRun: she may be running elsewhere; every attack starts from the camera heading.
        bool snaps = _freeMove || _diagonal;
        void FaceHeading()
        {
            if (snaps) C.SnapFacing(MathF.Atan2(_face!.Value.X, _face.Value.Y));
        }
        // A victim she is running at, or one ahead of the camera (a diagonal run's turned body counts for neither).
        if (standingThrow || runningThrow)
        {
            if (_diagonal) FaceHeading();
            bool thrown = Throws.TryThrow(_fighter, p.Kick, runningThrow);
            if (!thrown && _freeMove)
            {
                FaceHeading();
                thrown = Throws.TryThrow(_fighter, p.Kick, runningThrow);
            }
            if (thrown)
            {
                Pending = null;
                return;
            }
        }
        FaceHeading();
        bool crouchTiming = p.Tick - _crouchPressTick <= Settings.CrouchTimingTicks && type is AnimationType.PunchLow or AnimationType.KickLow;
        if (crouchTiming) from = AnimationState.Standing;   // R-CrouchTiming: served as standing with crouch held
        else if (state != C.State) from = state;
        // The first step she is not playing: replaced at once by the kick it leads to (not an attack: StateFor).
        bool firstStepKick = from is AnimationState.RunBackStart or AnimationState.SidestepLeftStart or AnimationState.SidestepRightStart
                             && type == T.KickForward;
        var started = C.TryStart(type, from, force: firstStepKick, blend: firstStepKick ? Settings.DirFirstBlend : blend);
        if (started is null && !crouchTiming && UsesDirFirst(state) && C.Moves.Candidates(state, type, C.Varient).Count == 0
            && C.Moves.Candidates(AnimationState.Standing, type, C.Varient).Count > 0)
            started = C.TryStart(type, AnimationState.Standing, force: true, blend: Settings.DirFirstBlend);   // R-DirFirst
        if (started is null)
        {
            if (snaps) C.SnapFacing(wasFacing);
            if (!C.CanInterrupt) return;   // busy in an atomic animation: the press waits for its end (R-ComboWindow)
            bool hole = C.Moves.Candidates(from ?? C.State, type, C.Varient).Count == 0;
            if (hole || ++_waited > C.Settings.InputBufferTicks) Pending = null;   // R-AttackHole, R-Buffer
            return;
        }
        Pending = null;
        _attack = started.Animation;
        _attackTransitions = C.Transitions;
        _attackStart = Tick;
        _pauseUntil = 0;
        // R-FaceSnap: an attack starts facing where she is turning to face (not the side attacks or throws, which cannot turn).
        if (_face is { } face && !started.Animation.Has(AnimationFlags.NoTurn) && !started.Animation.Has(AnimationFlags.ThrowSource))
            C.SetFacing(MathF.Atan2(face.X, face.Y));
    }

    /// <summary>
    /// The type a press asks for now: the combo step when the press belongs to the chain (R-ComboWindow), else
    /// R-AttackInput; with a drawn rifle a plain punch asks for the rifle-butt PunchRifle first (R-ArmedMelee).
    /// </summary>
    private AnimationType? Next(AttackPress p)
    {
        if (LastAttack is { } last && C.State == AnimationState.Standing && InWindow(p)
            && AttackInput.ComboStep(last, p) is { } step && C.Moves.Candidates(AnimationState.Standing, step, C.Varient).Count > 0)
            return step;
        var type = AttackInput.Basic(StateFor(p), p);
        if (type == T.Punch && _fighter is { Armed: true, Weapon.Class.IsRifle: true }
            && C.Moves.Candidates(C.State, T.PunchRifle, C.Varient).Count > 0)
            return T.PunchRifle;
        return type;
    }

    /// <summary>
    /// R-ComboWindow: the AI's press counts from 8 ticks before the chain's attack started until its last frame; the
    /// player's from <see cref="PressWindow"/> ticks before its end (R-PressWindow drops earlier ones) until
    /// <see cref="ComboLateTicks"/> after it.
    /// </summary>
    private bool InWindow(AttackPress p) => Mode == MeleeBuffer.Ai
        ? p.Tick >= _attackStart - C.Settings.InputBufferTicks && p.Tick <= AttackEnd - 1
        : p.Tick >= AttackEnd - PressWindow && p.Tick <= AttackEnd + ComboLateTicks;

    /// <summary>R-ComboLink: a direct link of the chain's attack, served at its end (a late combo step blends as usual).</summary>
    private bool IsLink(AnimationType type) =>
        LastAttack is not null && (Mode == MeleeBuffer.Ai || Tick <= AttackEnd) && C.Moves.Candidates(C.State, type, C.Varient).Any(c => _attack!.DirectLinks.Contains(c.Animation.ShortName));

    private static bool UsesDirFirst(AnimationState state) =>
        CharacterController.Group(state) is CharacterController.StateGroup.RunStart or CharacterController.StateGroup.BackStart
            or CharacterController.StateGroup.SideStart or CharacterController.StateGroup.Walking;
}
