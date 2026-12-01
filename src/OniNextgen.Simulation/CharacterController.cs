using System.Numerics;
using OniNextgen.Formats.Templates;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Simulation;

/// <summary>What the character is doing, for the overlay and the camera (spec §3.1).</summary>
public enum MovementMode { Standing, Moving, Airborne, Crouching, Sliding }

/// <summary>
/// One character's movement (spec §3.1, docs/formats/movement.md). <see cref="Step"/> advances exactly one 60 Hz tick:
/// read the input, choose the next animation (state/type lookup, R-Interrupt), turn toward the input (R-Turn), move by
/// root motion or air physics through the collision world, and update the capsule (R-Capsule). Positions are the feet
/// (floor point) in Oni units; facing is radians about +Y with forward = (sin, 0, cos).
/// </summary>
public sealed partial class CharacterController
{
    private readonly Random _random;
    private AnimationType? _forced;
    private AnimationState? _forcedFrom;
    private int _atomicRelease = int.MaxValue;
    private AnimationVarient _previousVarient;
    private Vector2 _lastVelocity;
    private Vector2 _blendFromVelocity;
    private int _jumpBuffer, _crouchBuffer;
    private bool _jumpWasHeld, _crouchWasHeld, _wasMoving;
    private int _moveReleasedTick = int.MinValue / 2;
    private bool _sprintLatched;
    private bool _carryMomentum;
    private bool _jetpack;
    private float? _freeFace;

    /// <summary>The original's air-frame counter on the first tick the hold-lift is checked (movement.md "Jump height").</summary>
    private const int JetpackCounterStart = 2;
    private int _airTicks;
    private bool _flipLifted;
    private readonly OverlayPlayer[] _overlays = { new(), new() };

    public CharacterController(MovementSet moves, Vector3 position, float facing, ControllerSettings? settings = null)
    {
        Moves = moves;
        Settings = settings ?? new ControllerSettings();
        _random = new SimRandom(Settings.Seed);
        var idle = moves.Choose(S.Standing, T.Stand, AnimationVarient.None, _random)
                   ?? throw new ArgumentException("the movement set has no standing idle (Standing, Stand)", nameof(moves));
        Animation = idle.Animation;
        Position = PreviousPosition = position;
        Facing = PreviousFacing = facing;
        Shape = ShapeFor(Animation.Heights[0]);
    }

    public MovementSet Moves { get; }
    public ControllerSettings Settings { get; }

    public Vector3 Position { get; private set; }
    public float Facing { get; private set; }

    /// <summary>Position and facing before the last tick, for render interpolation.</summary>
    public Vector3 PreviousPosition { get; private set; }
    public float PreviousFacing { get; private set; }

    public MoveAnimation Animation { get; private set; }

    /// <summary>Ticks played of the current animation (0 right after it starts; equals FrameCount when it has ended).</summary>
    public int Frame { get; private set; }

    /// <summary>The animation frame shown after the last tick.</summary>
    public int PoseFrame => Math.Min(Frame, Animation.FrameCount - 1);

    public bool OnFloor { get; private set; } = true;
    public float VerticalVelocity { get; private set; }

    /// <summary>Horizontal velocity carried through the air (world x, z per tick; R-Momentum).</summary>
    public Vector2 Momentum { get; private set; }

    /// <summary>The highest feet height since leaving the ground (R-Hard).</summary>
    public float ApexY { get; private set; }

    /// <summary>Height of the last fall, apex to floor (for the hard-landing check, fall damage and the walk checks).</summary>
    public float LastFallHeight { get; private set; }

    /// <summary>The last <see cref="Step"/> touched down (its fall is <see cref="LastFallHeight"/>; R-FallDamage).</summary>
    public bool JustLanded { get; private set; }

    public int Tick { get; private set; }

    /// <summary>Counts animation starts; a change tells the renderer to capture the pose for blending (R-Blend).</summary>
    public int Transitions { get; private set; }

    /// <summary>Blend length of the current animation's start, in ticks (R-Blend).</summary>
    public int BlendLength { get; private set; }

    public AnimationVarient Varient { get; private set; }

    /// <summary>
    /// The held weapon's varient bit (<see cref="WeaponVarients.For"/>; None when unarmed or holstered), set from outside
    /// and OR-ed into <see cref="Varient"/> on every tick: armed idles replace plain ones at once (R-VarientSwitch).
    /// </summary>
    public AnimationVarient WeaponVarient { get; set; }

    /// <summary>
    /// R-Panic: the character panics (a non-combatant AI): <see cref="AnimationVarient.Panic"/> is OR-ed into
    /// <see cref="Varient"/> on every tick like <see cref="WeaponVarient"/>, so its panic idles and moves are chosen.
    /// </summary>
    public bool PanicVarient { get; set; }

    public CharacterShape Shape { get; private set; }

    /// <summary>The feet's last collision move (on the ground or in the air) and what it hit (the ruling "Wall runs").</summary>
    public CollisionMove LastMove { get; private set; }

    /// <summary>The last tick's horizontal move (world x, z per tick).</summary>
    public Vector2 Velocity { get; private set; }

    /// <summary>The lookup state: the current animation's to state, also mid-animation (R-ToState).</summary>
    public AnimationState State => Animation.ToState;

    /// <summary>Combat mode (combat.md §4.2): lookups use the Combat varient, e.g. the combat idles that can block.</summary>
    public bool InCombat { get; set; }

    /// <summary>
    /// R-Hold: ticks left in which only <see cref="HoldType"/> plays as a passive request: no movement, no steering
    /// (pauses, blocks, staggers, lying down, death). <see cref="int.MaxValue"/> holds for ever.
    /// </summary>
    public int HoldTicks { get; private set; }
    public AnimationType HoldType { get; private set; } = T.Stand;

    /// <summary>The landing to play instead of the normal one at the next touchdown, looked up from From (or the air state).</summary>
    public (AnimationType Type, AnimationState? From)? LandAs { get; set; }

    /// <summary>She touched down this tick and her landing starts in the next step (<see cref="LandAs"/> or the normal one).</summary>
    public bool LandingPending => _forced is not null;

    /// <summary>The facing change (radians) applied by the last transition: the ended animation's final rotation, else 0.</summary>
    public float TransitionTurn { get; private set; }

    /// <summary>
    /// R-Animate: ticks left of a <c>chr_animate</c> lock (0: none). While it lasts the scripted animation repeats, input
    /// cannot replace it, she neither turns nor steers; when it runs out she goes to Stand. A forced animation (a hit
    /// reaction, a throw) ends it.
    /// </summary>
    public int ScriptLockLeft { get; private set; }

    public bool ScriptLocked => ScriptLockLeft > 0;

    /// <summary>
    /// <c>chr_envanim</c> drives her (<see cref="Place"/>): <see cref="Step"/> still plays animations but neither moves
    /// nor turns her, and she does not fall.
    /// </summary>
    public bool Driven { get; set; }

    /// <summary>
    /// R-NoCollision (<c>chr_nocollision c 1</c>): the level does not collide with her and gravity does not pull her [L].
    /// <see cref="Step"/> moves her by the animation's travel (and, in the air, her momentum and the upward part of her
    /// vertical speed, which still loses gravity: a jump rises to its peak and hangs there) straight through walls and
    /// floors; she neither follows the floor nor falls nor lands. Level 11's outro jump onto
    /// the wall (<c>KONOKOlev11_jump</c>) travels through the wall's face this way. A fighter sets it from
    /// <see cref="Fighter.NoCollision"/> before each step.
    /// </summary>
    public bool PassThrough { get; set; }

    /// <summary>The pelvis height of the shown frame, in units (where the feet are below an environment animation's point).</summary>
    public float PelvisHeight => Animation.Heights[PoseFrame] * Settings.BodyScale;

    /// <summary>The current frame is invulnerable (flag or frame range, combat.md §3).</summary>
    public bool Invulnerable => Animation.IsInvulnerableAt(PoseFrame);

    /// <summary>A new animation may replace the current one now: it has ended, or the frame is outside its atomic range.</summary>
    public bool CanInterrupt => Frame >= Animation.FrameCount || !AtomicNow;

    private bool AtomicNow => Animation.IsAtomicAt(Frame) && Frame < _atomicRelease;

    public Vector3 Forward => new(MathF.Sin(Facing), 0, MathF.Cos(Facing));

    public MovementMode Mode
    {
        get
        {
            if (!OnFloor) return MovementMode.Airborne;
            if (Animation.Type is T.CrouchForward or T.CrouchBack or T.CrouchLeft or T.CrouchRight || State == S.RunSlide
                || Animation.FromState == S.RunSlide)
                return MovementMode.Sliding;
            return Group(State) switch
            {
                StateGroup.Crouched or StateGroup.CrouchMoving => MovementMode.Crouching,
                StateGroup.RunStart or StateGroup.Running or StateGroup.Walking or StateGroup.BackStart or StateGroup.RunningBack
                    or StateGroup.SideStart or StateGroup.Sidestepping => MovementMode.Moving,
                StateGroup.Air => MovementMode.Airborne,
                StateGroup.Blocking when State == S.CrouchBlocking1 => MovementMode.Crouching,
                _ => MovementMode.Standing,
            };
        }
    }

    /// <summary>The feet position between the previous tick (<paramref name="alpha"/> 0) and the last one (1), for rendering.</summary>
    public Vector3 InterpolatedPosition(float alpha) => Vector3.Lerp(PreviousPosition, Position, Math.Clamp(alpha, 0, 1));

    /// <summary>The facing between the previous tick and the last one, along the shorter way round.</summary>
    public float InterpolatedFacing(float alpha) => PreviousFacing + Wrap(Facing - PreviousFacing) * Math.Clamp(alpha, 0, 1);

    /// <summary>Puts the feet on the floor within <paramref name="below"/> (or the step-up height above); false leaves her airborne.</summary>
    public bool PlaceOnFloor(ICollisionWorld world, float below)
    {
        if (world.FindFloor(Position, Settings.StepUp, below) is { } y)
        {
            Position = PreviousPosition = Position with { Y = y };
            OnFloor = true;
            return true;
        }
        LeaveGround();
        _forced = T.Fly;
        return false;
    }

    /// <summary>Advances one 60 Hz tick. Deterministic: the same intents and world give the same result.</summary>
    public void Step(MovementIntent intent, ICollisionWorld world)
    {
        Tick++;
        JustLanded = false;
        PreviousPosition = Position;
        PreviousFacing = Facing;
        if (ScriptLockLeft > 0 && --ScriptLockLeft == 0) EndScriptLock();
        if (ScriptLocked) intent = MovementIntent.None;
        _freeFace = intent is { FreeMove: true, Face: { } free } ? MathF.Atan2(free.X, free.Y) : null;
        ReadInput(intent);
        if (!Driven) TakeOffIfReady();
        ChooseAnimation(WantedType(intent));
        if (!Driven)
        {
            Turn(intent);
            if (PassThrough) MoveThrough(intent);
            else if (OnFloor) MoveOnGround(world);
            else MoveInAir(world, intent);
        }
        UpdateShape(world);
        Velocity = new Vector2(Position.X - PreviousPosition.X, Position.Z - PreviousPosition.Z);
        Frame++;
        foreach (var overlay in _overlays) overlay.Step();
        if (HoldTicks is > 0 and < int.MaxValue) HoldTicks--;
    }

    /// <summary>The overlay track of a slot.</summary>
    public OverlayPlayer Overlay(OverlaySlot slot) => _overlays[(int)slot];

    /// <summary>
    /// Starts an overlay of <paramref name="type"/> on a track, looked up with the current varient and the weapon bit from
    /// the lookup state, else (on the floor) from Standing (R-ReloadMove: standing reloads play while walking or running),
    /// with Anything keys answering both lookups. A recoil never replaces another weapon overlay (a reload, holster or
    /// draw); every other overlay replaces what the track plays. With <paramref name="restart"/> off, an overlay of the
    /// same type already playing goes on. Returns the overlay the track plays for this request, null when there is none
    /// or it was refused.
    /// </summary>
    public MoveAnimation? StartOverlay(AnimationType type, OverlaySlot slot, bool restart = true)
    {
        var track = Overlay(slot);
        if (track.Animation is { } playing)
        {
            if (!restart && playing.Type == type) return playing;
            if (OverlayPlayer.IsRecoil(type) && !OverlayPlayer.IsRecoil(playing.Type)) return null;
        }
        var varient = (Varient & ~WeaponVarients.Mask) | WeaponVarient;
        var overlay = Moves.ChooseOverlay(type, State, varient, _random)
                      ?? (OnFloor ? Moves.ChooseOverlay(type, S.Standing, varient, _random) : null);
        if (overlay is null) return null;
        track.Start(overlay);
        return overlay;
    }

    /// <summary>
    /// Starts an animation of <paramref name="type"/> looked up from <paramref name="from"/> (default: the lookup state)
    /// when the current one may be replaced: it has ended, the frame is outside its atomic range, or the candidate comes
    /// through a replace-atomic shortcut (R-Interrupt). <paramref name="force"/> goes through any atomic range and a
    /// pending landing (reactions, R-ForceReaction). <paramref name="blend"/> overrides the blend length. Null: no
    /// candidate, or not allowed now.
    /// </summary>
    public MoveChoice? TryStart(AnimationType type, AnimationState? from = null, bool force = false, int? blend = null)
    {
        if (!force && (_forced is not null || ScriptLocked)) return null;
        var choice = Moves.Choose(from ?? State, type, Varient, _random);
        if (choice is null || (!force && !CanInterrupt && !choice.ReplaceAtomic)) return null;
        ScriptLockLeft = 0;
        _forced = null;
        _forcedFrom = null;
        Start(choice, blend);
        return choice;
    }

    /// <summary>Plays <paramref name="animation"/> at once, from any collection (a throw victim plays the thrower's).</summary>
    public void Play(MoveAnimation animation, int blend)
    {
        _forced = null;
        _forcedFrom = null;
        ScriptLockLeft = 0;
        Start(new MoveChoice(animation, blend, true), blend);
    }

    /// <summary>
    /// R-Animate (<c>chr_animate</c>): plays <paramref name="animation"/> at once, blending over <paramref name="interp"/>
    /// ticks (negative: the usual blend). <paramref name="frames"/> &gt; 0 locks it for that many ticks, repeating it,
    /// then she goes to Stand; −1 locks it for one play; 0 plays it once and the normal transitions follow.
    /// </summary>
    public void PlayScripted(MoveAnimation animation, int frames, int interp)
    {
        Play(animation, interp >= 0 ? interp : MovementSet.BlendLength(new MoveChoice(animation, null, true), Animation));
        // The engine counts one tick more than asked (the tick of the command itself) [L].
        ScriptLockLeft = frames > 0 ? frames + 1 : frames < 0 ? animation.FrameCount + 1 : 0;
    }

    /// <summary>
    /// <c>chr_envanim</c>: the feet go to <paramref name="position"/> (and the facing to <paramref name="facing"/>) for
    /// this tick, keeping the render interpolation from the last one; she counts as on the floor and has no momentum.
    /// </summary>
    public void Place(Vector3 position, float? facing)
    {
        Position = position;
        if (facing is { } f) Facing = Wrap(f);
        OnFloor = true;
        VerticalVelocity = 0;
        Momentum = Vector2.Zero;
    }

    /// <summary>R-Hold: for <paramref name="ticks"/> ticks only <paramref name="loop"/> plays, passively; 0 releases.</summary>
    public void Hold(int ticks, AnimationType loop = T.Stand)
    {
        HoldTicks = Math.Max(0, ticks);
        HoldType = loop;
    }

    /// <summary>
    /// <c>begin_cutscene</c> (R-CUTSCENE): on the floor, and unless a scripted animation holds her, she loses her momentum
    /// and stands at once (from wherever she is when no transition leads to a stand). Fallen (knocked down or lying), she
    /// is put in a standing idle at once: the Stand from a fallen state is the lying loop (R-CutsceneStand).
    /// </summary>
    public void ForceStand()
    {
        if (!OnFloor || ScriptLocked) return;
        Momentum = Vector2.Zero;
        bool fallen = Group(State) == StateGroup.Fallen;
        if (!fallen && (Animation.Type == T.Stand || TryStart(T.Stand, force: true) is not null)) return;
        // From a fallen pose a cut (no blend): a blend would slide her on with the knockdown's motion.
        if (Moves.ChooseIgnoringState(T.Stand, Varient, _random) is { } stand) Play(stand.Animation, fallen ? 0 : MovementSet.DefaultBlend);
    }

    /// <summary>R-HitStun: the current animation's atomic range stops holding at <paramref name="frame"/>.</summary>
    public void ReleaseAtomicAt(int frame) => _atomicRelease = frame;

    public void SetFacing(float radians) => Facing = Wrap(radians);

    /// <summary>
    /// <see cref="FightMovement"/>: turns her at once and keeps the speed being blended from going the same way in the
    /// world, so an attack started after running elsewhere does not lurch the wrong way while it blends in.
    /// </summary>
    public void SnapFacing(float radians)
    {
        var world = Rotate(_lastVelocity);
        Facing = Wrap(radians);
        float sin = MathF.Sin(Facing), cos = MathF.Cos(Facing);
        _lastVelocity = new Vector2(world.X * cos - world.Y * sin, world.X * sin + world.Y * cos);
    }

    /// <summary>
    /// <c>chr_teleport</c>: the feet go to <paramref name="position"/> at once (no render interpolation, facing kept,
    /// momentum stopped); the next step finds the floor as usual. A fall starts again there: a teleport out of the air
    /// does not count the height it had (R-FallDamage).
    /// </summary>
    public void Teleport(Vector3 position)
    {
        Position = PreviousPosition = position;
        Momentum = Vector2.Zero;
        ApexY = position.Y;
    }

    /// <summary>
    /// R-AirKD: a blow that will knock her down when she lands shows at once: her flail plays (the class's FallingFlail, or
    /// its None to Falling Fly: the strikers' <c>jump_flail</c> is typed Fly [D]). In the air only; false without one.
    /// </summary>
    public bool Flail()
    {
        if (OnFloor) return false;
        if (Animation.FromState == S.None && Animation.ToState == S.Falling) return true;   // flailing already
        var flail = Moves.Animations.FirstOrDefault(a => a is { FromState: S.None, ToState: S.Falling, Type: T.FallingFlail or T.Fly });
        if (flail is null) return false;
        Play(flail, MovementSet.DefaultBlend);
        return true;
    }

    /// <summary>The touchdown of this step plays <paramref name="type"/> instead (a lethal fall's dead landing).</summary>
    public void ReplaceLanding(AnimationType type)
    {
        if (!JustLanded) return;
        _forced = type;
        _forcedFrom = null;
    }

    /// <summary>A film's <c>interp</c> glide: the feet move by <paramref name="delta"/>, ignoring collision (R-FILM-PLAY).</summary>
    public void Shift(Vector3 delta) => Position += delta;

    /// <summary>A film starts: no sprint, and no earlier tap counts toward one (R-FILM-PLAY) [L].</summary>
    public void ClearSprint()
    {
        _sprintLatched = false;
        _moveReleasedTick = int.MinValue / 2;
    }

    /// <summary>
    /// Moves the feet sideways by <paramref name="delta"/> (world x, z) through the level, keeping her on the floor
    /// (knockback, characters pushing each other, a throw victim sliding into place). Off a ledge she falls. Where the
    /// sweep would leave her inside the level (it can slip a little into a corner), she moves only as far as she fits.
    /// </summary>
    public void Push(Vector2 delta, ICollisionWorld world)
    {
        if (delta.LengthSquared() < 1e-10f) return;
        var (target, floorY) = PushTarget(delta, world);
        var inner = Shape.Inset(PushContactTolerance);
        if (!world.Fits(target, inner) && world.Fits(Position, inner))
        {
            float fits = 0, fails = 1;
            (Vector3, float?)? best = null;
            for (int i = 0; i < PushRefineSteps; i++)
            {
                float f = (fits + fails) / 2;
                var candidate = PushTarget(delta * f, world);
                if (world.Fits(candidate.Target, inner)) (fits, best) = (f, candidate);
                else fails = f;
            }
            if (best is not { } b) return;
            (target, floorY) = b;
        }
        Position = target;
        if (!OnFloor || floorY is not null) return;
        Momentum = Vector2.Zero;
        _carryMomentum = false;
        LeaveGround();
        _forced = T.Fly;
    }

    /// <summary>A push may end touching the level (the sweep stops in contact); deeper than this counts as inside.</summary>
    private const float PushContactTolerance = 0.05f;

    /// <summary>Halvings of a push that would end inside the level (6: within 1/64 of it).</summary>
    private const int PushRefineSteps = 6;

    private (Vector3 Target, float? FloorY) PushTarget(Vector2 delta, ICollisionWorld world)
    {
        var moved = world.Move(Position, new Vector3(delta.X, 0, delta.Y), Shape).Position;
        float? floorY = OnFloor ? world.FindFloor(moved, Settings.StepUp, Settings.StepDown) : null;
        return (floorY is { } y ? moved with { Y = y } : moved, floorY);
    }

    private void ReadInput(MovementIntent intent)
    {
        bool moving = intent.Moving;
        bool jumpPressed = intent.Jump && !_jumpWasHeld;
        bool crouchPressed = intent.Crouch && !_crouchWasHeld;
        _jumpWasHeld = intent.Jump;
        _crouchWasHeld = intent.Crouch;
        // R-Buffer: a press made up to InputBufferTicks ticks before an animation ends is still served (the press tick itself counts as one more).
        _jumpBuffer = jumpPressed ? Settings.InputBufferTicks + 1 : Math.Max(0, _jumpBuffer - 1);
        _crouchBuffer = crouchPressed ? Settings.InputBufferTicks + 1 : Math.Max(0, _crouchBuffer - 1);

        // R-Sprint: a direction released and pressed again quickly while standing or running starts a dash.
        var group = Group(State);
        if (moving && !_wasMoving && Tick - _moveReleasedTick <= Settings.SprintTapTicks
            && group is StateGroup.Standing or StateGroup.RunStart or StateGroup.Running)
            _sprintLatched = true;
        if (!moving && _wasMoving)
        {
            _moveReleasedTick = Tick;
            _sprintLatched = false;
        }
        if (intent.Walk) _sprintLatched = false;
        _wasMoving = moving;
        _previousVarient = Varient;
        Varient = ((intent.Sprint || _sprintLatched) && moving && !intent.Walk ? AnimationVarient.Sprint : AnimationVarient.None)
                  | (InCombat ? AnimationVarient.Combat : AnimationVarient.None) | WeaponVarient
                  | (PanicVarient ? AnimationVarient.Panic : AnimationVarient.None);
    }

    /// <summary>
    /// A wanted type. Passive requests (nothing pressed: Stand, the crouch idle, Fly) only choose what follows an animation
    /// that has ended; active ones may interrupt (R-Passive).
    /// </summary>
    /// <remarks><paramref name="From"/>: looked up from that state, through an atomic range. <paramref name="SnapTo"/>: starts facing that heading (the camera's, radians).</remarks>
    private readonly record struct Request(AnimationType Type, bool Passive = false, AnimationState? From = null, float? SnapTo = null)
    {
        public static implicit operator Request(AnimationType type) => new(type);
    }

    /// <summary>R-Input (movement.md §3.5): the type the input asks for in the current state.</summary>
    private Request WantedType(MovementIntent intent)
    {
        bool move = intent.Moving;
        bool jump = _jumpBuffer > 0;
        bool crouchPressed = _crouchBuffer > 0;
        if (!OnFloor)
        {
            if (crouchPressed)   // the jump flip (movement.md §1.2, throws-and-inputs.md §6): only from Falling*
            {
                if (_freeFace is not { } air) return T.Flip;
                var flipFrom = FightMovement.StanceState(State, MoveDirections.Of(Momentum, air));
                return flipFrom == State ? T.Flip : new Request(T.Flip, From: flipFrom, SnapTo: air);
            }
            return VerticalVelocity < 0 && ApexY - Position.Y > Settings.Air.SafeFallHeight
                ? T.FallingFlail
                : new Request(T.Fly, Passive: true);
        }
        if (HoldTicks > 0) return new Request(HoldType, Passive: true);
        if (_freeFace is not null && move)
        {
            if (FreeMoveType(intent, jump, crouchPressed) is { } free) return free;
        }
        else if (intent.Face is not null && FacingType(intent, jump, crouchPressed) is { } facing) return facing;
        switch (Group(State))
        {
            case StateGroup.Standing:
                if (jump) return T.Jump;
                if (crouchPressed && move) return T.CrouchForward;
                if (intent.Crouch) return T.Crouch;
                if (!move) return new Request(T.Stand, Passive: true);
                return TurnInPlace(intent, T.StandingTurnLeft, T.StandingTurnRight) ?? (intent.Walk ? T.WalkStart : T.RunStart);
            case StateGroup.RunStart:
                if (jump) return T.Jump;
                if (crouchPressed) return T.CrouchForward;
                return move ? T.Run : T.OneStepStop;
            case StateGroup.Running:
                if (jump) return T.Jump;
                if (crouchPressed) return T.CrouchForward;
                if (!move) return T.RunStop;
                if (intent.Crouch) return T.CrouchRun;
                return intent.Walk ? T.Walk : T.Run;
            case StateGroup.Walking:
                if (intent.Crouch || !move) return T.WalkStop;   // R-Hole: no crouch from a walk step; stop first
                return intent.Walk ? T.Walk : T.Run;
            case StateGroup.Crouched:
                if (!intent.Crouch) return T.Stand;
                if (!move) return new Request(T.Crouch, Passive: true);
                return TurnInPlace(intent, T.CrouchTurnLeft, T.CrouchTurnRight) ?? (intent.Walk ? T.CrouchWalk : T.CrouchRun);
            case StateGroup.CrouchMoving:
                if (!intent.Crouch) return move ? T.Run : T.Crouch;   // R-Hole: settle into the crouch, then stand
                if (!move) return T.Crouch;
                return intent.Walk ? T.CrouchWalk : T.CrouchRun;
            case StateGroup.RunSlide:
                if (intent.Crouch) return T.Crouch;
                return move ? T.Run : new Request(T.Stand, Passive: true);
            case StateGroup.Fallen:
                return GetUp(intent);
            case StateGroup.Blocking:
                return State == S.CrouchBlocking1 ? T.Crouch : T.Stand;   // the hold is over: the block's own exit, at once
            case StateGroup.BackStart or StateGroup.SideStart:
                return T.OneStepStop;   // the facing is gone: finish the step, then move as in milestone 3
            case StateGroup.RunningBack or StateGroup.Sidestepping:
                return T.RunStop;
            case StateGroup.Air:
                return new Request(Animation.Type, Passive: true);   // a jump start on the ground: take-off follows at its end
            default:
                return new Request(T.Stand, Passive: true);
        }
    }

    /// <summary>
    /// R-FaceMove (combat stance, spec §8): she keeps facing the camera heading (an AI: its target), so the move direction relative to her facing picks
    /// Oni's own families: forward runs, backward runs, sidesteps, and their starts and stops. Null: no rule for this
    /// state, use the milestone 3 one. Walking backward or sideways is not offered (the walk modifier only walks forward).
    /// </summary>
    private Request? FacingType(MovementIntent intent, bool jump, bool crouchPressed)
    {
        // R-DiagonalRun: a roll, cartwheel, side escape or slide counts from the camera heading and starts facing it, as
        // before her body turned toward a diagonal run.
        float basis = Facing;
        float? snap = null;
        if (crouchPressed && intent.Diagonal != DiagonalMode.Off && intent.Face is { } camera && MoveDirections.TurnsBody(camera, intent.Direction))
        {
            basis = MathF.Atan2(camera.X, camera.Y);
            if (MathF.Abs(Wrap(basis - Facing)) > 1e-3f) snap = basis;
        }
        Request Roll(AnimationType type) => new(type, SnapTo: snap);
        // A class with no slide from this state keeps the old answer (carries on, or stops) rather than waiting on one.
        bool CanSlide() => Moves.Candidates(State, T.Slide, Varient).Count > 0;
        var dir = MoveDirections.Of(intent.Direction, basis);
        switch (Group(State))
        {
            case StateGroup.Standing:
                if (jump) return T.Jump;
                if (crouchPressed && dir != MoveDirection.None) return Roll(Escape(dir));
                if (intent.Crouch) return T.Crouch;
                return dir switch
                {
                    MoveDirection.Forward => intent.Walk ? T.WalkStart : T.RunStart,
                    MoveDirection.Back => T.RunBackwardsStart,
                    MoveDirection.Left => SideFirstStep(intent, left: true),
                    MoveDirection.Right => SideFirstStep(intent, left: false),
                    _ => MouseTurnType(intent) ?? new Request(T.Stand, Passive: true),
                };
            case StateGroup.RunStart:
                if (jump) return T.Jump;
                if (crouchPressed) return Roll(T.CrouchForward);
                return dir == MoveDirection.Forward ? T.Run : T.OneStepStop;
            case StateGroup.Running:
                if (jump) return T.Jump;
                if (crouchPressed) return Roll(T.CrouchForward);
                return dir switch
                {
                    MoveDirection.Forward => intent.Crouch ? T.CrouchRun : intent.Walk ? T.Walk : T.Run,
                    MoveDirection.Back => T.RunBackwardsStart,
                    MoveDirection.Left => T.RunSidestepLeft,
                    MoveDirection.Right => T.RunSidestepRight,
                    _ => T.RunStop,
                };
            case StateGroup.BackStart:
                if (jump) return T.JumpBackward;
                if (crouchPressed) return Roll(T.CrouchBack);
                return dir == MoveDirection.Back ? T.RunBackwards : T.OneStepStop;
            case StateGroup.RunningBack:
                if (jump) return T.JumpBackward;
                if (crouchPressed && dir != MoveDirection.None && CanSlide()) return T.Slide;   // KONOKOrun_bk_slide (§6.3)
                return dir switch
                {
                    MoveDirection.Back => T.RunBackwards,
                    MoveDirection.Left => T.RunSidestepLeft,
                    MoveDirection.Right => T.RunSidestepRight,
                    MoveDirection.Forward => T.RunStart,
                    _ => T.RunStop,
                };
            case StateGroup.SideStart:
            {
                bool left = State == S.SidestepLeftStart;
                if (jump) return T.Jump;
                // Ruling "armed side roll" (modern): the original has no move from the first step; the side escape
                // (or roll, cartwheel) as from standing, as free movement does in its first step.
                if (crouchPressed && dir != MoveDirection.None && Moves.Candidates(S.Standing, Escape(dir), Varient).Count > 0)
                    return new Request(Escape(dir), From: S.Standing, SnapTo: snap);
                var same = left ? MoveDirection.Left : MoveDirection.Right;
                var other = left ? MoveDirection.Right : MoveDirection.Left;
                if (dir == same) return left ? T.RunSidestepLeft : T.RunSidestepRight;
                if (dir == other) return left ? T.RunSidestepRightStart : T.RunSidestepLeftStart;
                return T.OneStepStop;
            }
            case StateGroup.Sidestepping:
            {
                bool left = State is S.SidestepLeftLeftDown or S.SidestepLeftRightDown;
                if (jump) return T.Jump;
                if (crouchPressed && dir != MoveDirection.None && CanSlide()) return T.Slide;   // KONOKOss_lt/rt_slide (§6.3)
                return dir switch
                {
                    MoveDirection.Left => left ? T.RunSidestepLeft : SideFirstStep(intent, left: true),
                    MoveDirection.Right => left ? SideFirstStep(intent, left: false) : T.RunSidestepRight,
                    MoveDirection.Forward => T.Run,
                    _ => T.RunStop,   // back, or released: stop first
                };
            }
            case StateGroup.Crouched:
                if (!intent.Crouch) return T.Stand;
                return dir switch
                {
                    MoveDirection.Forward => intent.Walk ? T.CrouchWalk : T.CrouchRun,
                    MoveDirection.Back => T.CrouchRunBackwards,
                    _ => new Request(T.Crouch, Passive: true),
                };
            case StateGroup.CrouchMoving:
                if (!intent.Crouch) return dir == MoveDirection.Forward ? T.Run : T.Crouch;
                return dir switch
                {
                    MoveDirection.Forward => intent.Walk ? T.CrouchWalk : T.CrouchRun,
                    MoveDirection.Back => T.CrouchRunBackwards,
                    _ => T.Crouch,
                };
            default:
                return null;
        }
    }

    /// <summary>
    /// R-SideStart: the type that starts a sidestep from this state. Konoko's set starts with a one-step type into a start state;
    /// the other classes have no such type, their <c>ss_*_start</c> is the sidestep type itself, from Standing into the run.
    /// Only a <see cref="MovementIntent.AnySideStart"/> move takes that; with neither from this state (the other way, in a
    /// sidestep) it stops first, or it would carry on the way it was going.
    /// </summary>
    private AnimationType SideFirstStep(MovementIntent intent, bool left)
    {
        var start = left ? T.RunSidestepLeftStart : T.RunSidestepRightStart;
        if (!intent.AnySideStart || Moves.Candidates(State, start, Varient).Count > 0) return start;
        var plain = left ? T.RunSidestepLeft : T.RunSidestepRight;
        return Moves.Candidates(State, plain, Varient).Count > 0 ? plain : T.RunStop;
    }

    /// <summary>
    /// <see cref="FightMovement"/>: moving in the fight stance is the milestone 3 movement (null) with Oni's stance moves
    /// on top: crouch pressed with a direction from standing or in the first step is the roll, back cartwheel or side
    /// escape toward that direction from the camera heading (forward in the first step is the ordinary roll), and the
    /// back run and sidestep that a back or side attack ended in go straight into the run.
    /// </summary>
    private Request? FreeMoveType(MovementIntent intent, bool jump, bool crouchPressed)
    {
        var dir = MoveDirections.Of(intent.Direction, _freeFace!.Value);
        switch (Group(State))
        {
            case StateGroup.Standing when !jump && crouchPressed:
                return new Request(Escape(dir), SnapTo: _freeFace);
            case StateGroup.RunStart when !jump && crouchPressed && dir != MoveDirection.Forward:
                return new Request(Escape(dir), From: S.Standing, SnapTo: _freeFace);
            case StateGroup.RunningBack:
                return jump ? T.JumpBackward : T.RunStart;
            case StateGroup.Sidestepping:
                return jump ? T.Jump : T.Run;
            default:
                return null;
        }
    }

    /// <summary>
    /// Lying down (throws-and-inputs.md §2.5): a direction relative to the facing gets up that way (forward = Run, back
    /// = RunBackwards, sides = the standing turns; with crouch held, forward and back get up crouched); nothing: lie still.
    /// </summary>
    private Request GetUp(MovementIntent intent) => MoveDirections.Of(intent.Direction, Facing) switch
    {
        MoveDirection.Forward => intent.Crouch ? T.CrouchWalk : T.Run,
        MoveDirection.Back => intent.Crouch ? T.CrouchWalkBackwards : T.RunBackwards,
        MoveDirection.Left => T.StandingTurnLeft,
        MoveDirection.Right => T.StandingTurnRight,
        _ => new Request(T.Stand, Passive: true),
    };

    /// <summary>Crouch pressed with a direction: the roll, back cartwheel or side escapes (movement.md §6).</summary>
    private static AnimationType Escape(MoveDirection dir) => dir switch
    {
        MoveDirection.Back => T.CrouchBack,
        MoveDirection.Left => T.CrouchLeft,
        MoveDirection.Right => T.CrouchRight,
        _ => T.CrouchForward,
    };

    /// <summary>
    /// R-MouseTurn: standing still with <see cref="MovementIntent.MouseTurn"/>, the standing turn toward the facing while
    /// it is more than <see cref="ControllerSettings.MouseTurnAngle"/> away (the facing itself turns at the face rate).
    /// </summary>
    private AnimationType? MouseTurnType(MovementIntent intent)
    {
        if (!intent.MouseTurn || intent.Face is not { } face) return null;
        float diff = Degrees(AngleTo(face));
        return MathF.Abs(diff) > Settings.MouseTurnAngle ? diff > 0 ? T.StandingTurnLeft : T.StandingTurnRight : null;
    }

    /// <summary>R-Turn: the turn-in-place type while the wanted direction is far off, null once she can set off.</summary>
    private AnimationType? TurnInPlace(MovementIntent intent, AnimationType left, AnimationType right)
    {
        float diff = Degrees(AngleTo(intent.Direction));
        bool turning = Animation.Type == left || Animation.Type == right;
        if (MathF.Abs(diff) > Settings.TurnInPlaceAngle || (turning && MathF.Abs(diff) > Settings.StartAngle))
            return diff > 0 ? left : right;
        return null;
    }

    /// <summary>R-Interrupt (movement.md §3.2).</summary>
    private void ChooseAnimation(Request wanted)
    {
        if (ScriptLocked)
        {
            // R-Animate: a locked scripted animation starts again when it ends.
            if (Frame >= Animation.FrameCount) Start(new MoveChoice(Animation, 0, false), 0);
            return;
        }
        if (_forced is { } forced)
        {
            var from = _forcedFrom ?? State;
            _forced = null;
            _forcedFrom = null;
            var choice = Moves.Choose(from, forced, Varient, _random)
                         ?? (forced is T.LandHard or T.LandForward ? Moves.Choose(State, T.Land, Varient, _random) : null);
            if (choice is not null)
            {
                Start(choice);
                return;
            }
        }

        if (Frame >= Animation.FrameCount)
        {
            var settle = SettleType(State);
            var asked = Moves.Choose(wanted.From ?? State, wanted.Type, Varient, _random);
            if (asked is not null && wanted.SnapTo is { } snapTo) SnapFacing(snapTo);
            var next = asked ?? IgnoringState(wanted.Type)
                       ?? Moves.Choose(State, settle, Varient, _random) ?? IgnoringState(settle);
            Start(next ?? new MoveChoice(Animation, null, false));
            return;
        }

        // R-VarientSwitch: entering or leaving combat mode swaps an idle for the other varient's at once (the combat
        // idles can block), instead of waiting for the old idle to end.
        if (wanted.Passive && wanted.Type == Animation.Type && Varient != _previousVarient && !AtomicNow
            && Moves.Candidates(State, wanted.Type, Varient) is { Count: > 0 } better && better.All(c => c.Animation != Animation))
        {
            Start(Moves.Choose(State, wanted.Type, Varient, _random)!);
            return;
        }
        if (wanted.Passive || wanted.Type == Animation.Type) return;
        var candidate = Moves.Choose(wanted.From ?? State, wanted.Type, Varient, _random);
        if (candidate is null || !(!AtomicNow || candidate.ReplaceAtomic || wanted.From is not null)) return;
        if (wanted.SnapTo is { } snap) SnapFacing(snap);
        Start(candidate);
    }

    /// <summary>R-Hole-Type: only the settle types fall back to an entry of the type from another state.</summary>
    private MoveChoice? IgnoringState(AnimationType type) =>
        type is T.Stand or T.Crouch ? Moves.ChooseIgnoringState(type, Varient, _random) : null;

    private void Start(MoveChoice choice, int? blend = null)
    {
        // An animation that ran to its end leaves the facing turned by its final rotation (e.g. the back get-up kick).
        TransitionTurn = Frame >= Animation.FrameCount ? Animation.FinalRotation : 0;
        if (TransitionTurn != 0)
        {
            Facing = Wrap(Facing + TransitionTurn);
            PreviousFacing = Wrap(PreviousFacing + TransitionTurn);
        }
        _atomicRelease = int.MaxValue;
        var type = choice.Animation.Type;
        if (type is T.Jump or T.JumpBackward)
        {
            _jumpBuffer = 0;
            // R-Momentum: from a moving state the running speed carries through the jump; from standing the start plays.
            _carryMomentum = Group(State) != StateGroup.Standing;
            Momentum = _carryMomentum ? Rotate(_lastVelocity * Settings.BodyScale) : Vector2.Zero;
        }
        if (type is T.CrouchForward or T.CrouchBack or T.CrouchLeft or T.CrouchRight or T.Crouch or T.Flip or T.Slide) _crouchBuffer = 0;   // a plain crouch or a slide uses up the press (no late roll)
        if (type == T.Flip && Settings.FlipLift && !_flipLifted)
        {
            // R-FlipPhysics option: the flip restarts the jump-hold lift once per jump (off by default).
            _flipLifted = true;
            _airTicks = 0;
            _jetpack = true;
        }
        if (type is T.Crouch or T.CrouchRun or T.CrouchWalk) _sprintLatched = false;
        BlendLength = blend ?? MovementSet.BlendLength(choice, Animation);
        _blendFromVelocity = _lastVelocity;
        Animation = choice.Animation;
        Frame = 0;
        Transitions++;
    }

    /// <summary>The <c>chr_animate</c> lock ran out: Stand from her state, else from standing, at once [L].</summary>
    private void EndScriptLock()
    {
        if (TryStart(T.Stand, force: true) is null) TryStart(T.Stand, S.Standing, force: true);
    }

    /// <summary>R-Takeoff: when a jump start ends on the ground, she leaves it with the jump velocity.</summary>
    private void TakeOffIfReady()
    {
        if (!OnFloor || Frame < Animation.FrameCount || Group(State) != StateGroup.Air) return;
        if (!_carryMomentum) Momentum = Rotate(Animation.Velocities[^1] * Settings.BodyScale);
        LeaveGround();
        VerticalVelocity = Settings.Air.JumpVelocity;
        _jetpack = true;
    }

    private void LeaveGround()
    {
        OnFloor = false;
        _flipLifted = false;
        ApexY = Position.Y;
        VerticalVelocity = 0;
        _airTicks = 0;
        _wedgedTicks = 0;
        _jetpack = false;
    }

    /// <summary>
    /// R-Turn: facing follows the input during locomotion and idles (not during jumps, landings, rolls, slides or a
    /// slide's follow-ups, and not in the air), at the standing rate while turning in place.
    /// </summary>
    private void Turn(MovementIntent intent)
    {
        if (HoldTicks > 0) return;
        if (intent.Face is { } face && !(intent.FreeMove && intent.Moving))
        {
            // R-FaceTurn: with a facing she turns toward it in every idle, locomotion or block animation, moving or not.
            if (!OnFloor || !FaceSteers(Animation)) return;
            if (intent.FreeMove && Animation.Type is T.RunStop or T.OneStepStop or T.WalkStop) return;   // the stop runs out as out of the stance
            float faceRate = Radians(Settings.FaceTurnRate);
            var toward = face;
            if (intent.Diagonal == DiagonalMode.Run && intent.Moving) toward = MoveDirections.DiagonalFacing(face, intent.Direction);
            // R-DiagonalRun: the trigger held, she stands on the camera heading at once out of a diagonal turn (a wider
            // gap, a fast mouse turn, still turns at the usual rate).
            else if (intent.Diagonal == DiagonalMode.Hold && MathF.Abs(AngleTo(face)) <= MoveDirections.MaxDiagonalTurn + faceRate)
                faceRate = MathF.PI;
            Facing = Wrap(Facing + Math.Clamp(AngleTo(toward), -faceRate, faceRate));
            return;
        }
        if (!OnFloor || !intent.Moving || !Steers(Animation)) return;
        bool inPlace = Animation.Type is T.Stand or T.StandingTurnLeft or T.StandingTurnRight or T.Crouch
            or T.CrouchTurnLeft or T.CrouchTurnRight;
        float rate = Radians(inPlace ? Settings.TurnRateStanding : Settings.TurnRateMoving);
        Facing = Wrap(Facing + Math.Clamp(AngleTo(intent.Direction), -rate, rate));
    }

    private static readonly HashSet<AnimationType> SteeringTypes = new()
    {
        T.Stand, T.StandingTurnLeft, T.StandingTurnRight, T.RunStart, T.Run, T.RunStop, T.OneStepStop,
        T.WalkStart, T.Walk, T.WalkStop, T.Crouch, T.CrouchRun, T.CrouchWalk, T.CrouchTurnLeft, T.CrouchTurnRight,
    };

    private static bool Steers(MoveAnimation a) => SteeringTypes.Contains(a.Type) && !FixedFrom(a.FromState);

    /// <summary>Animations from these states keep the facing (a slide's follow-ups, get-ups).</summary>
    private static bool FixedFrom(AnimationState from) => from is S.RunSlide or S.FallenBack or S.FallenFront;

    private static readonly HashSet<AnimationType> FaceSteeringTypes = new(SteeringTypes)
    {
        T.RunBackwardsStart, T.RunBackwards, T.RunSidestepLeftStart, T.RunSidestepRightStart, T.RunSidestepLeft,
        T.RunSidestepRight, T.CrouchRunBackwards, T.Block, T.Taunt,
    };

    private static bool FaceSteers(MoveAnimation a) =>
        FaceSteeringTypes.Contains(a.Type) && !FixedFrom(a.FromState) && !a.Has(AnimationFlags.NoTurn);

    /// <summary>
    /// R-NoCollision: the tick's travel with no collision and no gravity (on the floor the animation's, as
    /// <see cref="MoveOnGround"/> takes it). In the air the flight goes on as in <see cref="MoveInAir"/> (momentum, the
    /// Fly drift, the vertical speed losing gravity each tick, the jetpack), but only its upward part moves her: the
    /// original drops the downward part of a non-colliding character's move [L], so a jump rises to its peak and she
    /// hangs there, drifting on (level 13's <c>shinatama_nograv</c> fly-by).
    /// </summary>
    private void MoveThrough(MovementIntent intent)
    {
        var v = Animation.Velocities[PoseFrame];
        if (OnFloor && Frame < BlendLength) v = Vector2.Lerp(_blendFromVelocity, v, (Frame + 1) / (float)BlendLength);   // R-Blend
        var step = Rotate(v * Settings.BodyScale);
        if (OnFloor)
        {
            _lastVelocity = v;
            Position += new Vector3(step.X, 0, step.Y);
        }
        else
        {
            step += Momentum;
            float vy = VerticalVelocity;
            Position += new Vector3(step.X, MathF.Max(vy, 0), step.Y);
            ApexY = MathF.Max(ApexY, Position.Y);
            _lastVelocity = Vector2.Zero;
            var air = Settings.Air;
            bool jetpack = _jetpack && intent.Jump && _airTicks + JetpackCounterStart < air.JetpackTicks;
            VerticalVelocity = MathF.Max(vy - air.Gravity + (jetpack ? air.JetpackAcceleration : 0), air.MaxFallSpeed);
            _airTicks++;
        }
        LastMove = new CollisionMove(Position, false, false, false);
    }

    private void MoveOnGround(ICollisionWorld world)
    {
        var v = Animation.Velocities[PoseFrame];
        if (Frame < BlendLength) v = Vector2.Lerp(_blendFromVelocity, v, (Frame + 1) / (float)BlendLength);   // R-Blend
        _lastVelocity = v;
        var step = _carryMomentum && Animation.Type is T.Jump or T.JumpBackward ? Momentum : Rotate(v * Settings.BodyScale);
        var moved = world.Move(Position, new Vector3(step.X, 0, step.Y), Shape);
        LastMove = moved;
        if (world.FindFloor(moved.Position, Settings.StepUp, Settings.StepDown) is { } floorY)
        {
            Position = moved.Position with { Y = floorY };
            return;
        }
        if (FallIsCaught(world, moved.Position, step)) return;
        // Walked off a ledge (movement.md §5.2.5): fall with the current speed; the Fly request interrupts anything.
        Position = moved.Position;
        Momentum = step;
        _carryMomentum = false;
        LeaveGround();
        _forced = T.Fly;
    }

    /// <summary>
    /// R-EdgeGap: the floor ends, but the fall from here would be caught on the way down before it reaches a floor
    /// (the gap beside a crate pushed against a wall is narrower than she is, or narrows further down): the fall is
    /// followed tick by tick as <see cref="MoveInAir"/> would make it (the step's speed kept, gravity, the capsule
    /// sliding off whatever it touches), and it is caught when the capsule comes to rest with no floor under the foot
    /// square, where R-Perch would step her back onto an edge. She stays where she stood, as at a wall, instead of
    /// stepping off only to hang there or to be stepped back onto the edge and walk off again.
    /// </summary>
    private bool FallIsCaught(ICollisionWorld world, Vector3 from, Vector2 step)
    {
        var air = Settings.Air;
        var at = from;
        float vy = 0;
        for (int tick = 0; tick < GapFallTicks && from.Y - at.Y < GapDropProbe; tick++)
        {
            var moved = world.Move(at, new Vector3(step.X, vy, step.Y), Shape);
            float startY = at.Y;
            at = moved.Position;
            float fallen = vy;
            vy = MathF.Max(vy - air.Gravity, air.MaxFallSpeed);
            if (fallen >= 0) continue;
            float above = MathF.Max(MathF.Max(startY - at.Y, Settings.LandReach), moved.HitFloor ? Shape.Bottom : 0);
            if (world.FindFloor(at, above, 0) is not null) return false;                   // lands
            if ((moved.HitFloor || moved.HitWall) && at.Y - startY > fallen / 2) return true;   // caught (R-Perch)
        }
        return false;   // still falling: a fall, not a gap
    }

    /// <summary>How far down and how many ticks R-EdgeGap follows a fall before calling it a fall, not a gap.</summary>
    private const float GapDropProbe = 60;
    private const int GapFallTicks = 60;

    private void MoveInAir(ICollisionWorld world, MovementIntent intent)
    {
        // R-Air: y += vy, then vy += −gravity (+ jetpack while jump is held early in a jump), clamped to the fall speed.
        var air = Settings.Air;
        var drift = Rotate(Animation.Velocities[PoseFrame] * Settings.BodyScale);
        var step = Momentum + drift;
        float vy = VerticalVelocity, startY = Position.Y;
        var moved = world.Move(Position, new Vector3(step.X, vy, step.Y), Shape);
        LastMove = moved;
        Position = moved.Position;
        _lastVelocity = Vector2.Zero;
        if (moved.HitCeiling && vy > 0) vy = 0;
        ApexY = MathF.Max(ApexY, Position.Y);
        // The original's air-frame counter is already 2 when the first lift is due (1 on the take-off tick, 2 after its
        // move), and must be below the timer [L]: JetpackTimer 20 gives 18 ticks of lift.
        bool jetpack = _jetpack && intent.Jump && _airTicks + JetpackCounterStart < air.JetpackTicks;
        VerticalVelocity = MathF.Max(vy - air.Gravity + (jetpack ? air.JetpackAcceleration : 0), air.MaxFallSpeed);
        _airTicks++;
        if (vy > 0) return;
        // Landing (R-LandReach): a floor under the foot square between where the feet were and where they are now, or
        // up to the land reach above them [L]; when the capsule came to rest on something (a ledge cleared with the
        // feet tucked up, R-FlipPhysics), a floor up to its bottom.
        float above = MathF.Max(MathF.Max(startY - Position.Y, Settings.LandReach), moved.HitFloor ? Shape.Bottom : 0);
        if (world.FindFloor(Position, above, 0) is { } floorY)
        {
            Land(floorY, intent);
            return;
        }
        // R-Perch: the fall was stopped by an edge that the capsule rests on but the foot square misses (a crate's
        // edge reached with the feet below its top; a gap beside a crate narrower than the capsule, the rounded body
        // wedged in it so steeply that the contact counts as a wall). She steps onto the nearest floor and lands,
        // rather than hang or ride the edge in the air.
        bool stopped = (moved.HitFloor || moved.HitWall) && vy < 0 && Position.Y - startY > vy / 2;
        if (stopped && FindSupport(world) is { } support)
        {
            Position = support;
            Land(support.Y, intent);
            return;
        }
        // R-Unwedge: stopped with no floor in reach (wedged deep in a shaft that narrows below her) for a few ticks,
        // she is moved to the nearest spot from which the fall goes on to a floor (or keeps going), so she never hangs.
        _wedgedTicks = stopped ? _wedgedTicks + 1 : 0;
        if (_wedgedTicks >= WedgedTicks && FindWayOut(world) is { } free)
        {
            Position = free;
            _wedgedTicks = 0;
        }
    }

    private int _wedgedTicks;

    /// <summary>R-Unwedge: ticks a stopped fall is left alone before she is moved out.</summary>
    private const int WedgedTicks = 5;

    /// <summary>
    /// R-Unwedge: the nearest spot (rings of half a unit out to twice the capsule radius, sixteen directions, at her
    /// height and up to the capsule radius higher) where the capsule fits and a fall from it is not caught (R-EdgeGap).
    /// </summary>
    private Vector3? FindWayOut(ICollisionWorld world)
    {
        const float step = 0.5f;
        for (float distance = step; distance <= 2 * Shape.Radius + 1e-3f; distance += step)
            for (float rise = 0; rise <= Shape.Radius + 1e-3f; rise += Shape.Radius / 2)
                for (int i = 0; i < 16; i++)
                {
                    float angle = i * MathF.PI / 8;
                    var at = Position + new Vector3(MathF.Sin(angle) * distance, rise, MathF.Cos(angle) * distance);
                    if (world.Fits(at, Shape) && !FallIsCaught(world, at, Vector2.Zero)) return at;
                }
        return null;
    }

    /// <summary>
    /// R-Perch: the nearest spot within the capsule's radius (half-unit steps, eight directions) where the foot square
    /// finds a floor between the feet and the capsule's lowest point and the capsule fits; null when there is none.
    /// </summary>
    private Vector3? FindSupport(ICollisionWorld world)
    {
        const float step = 0.5f;
        float reach = Shape.Bottom + Shape.Radius;
        for (float distance = step; distance <= Shape.Radius + 1e-3f; distance += step)
            for (int i = 0; i < 8; i++)
            {
                float angle = i * MathF.PI / 4;
                var at = Position + new Vector3(MathF.Sin(angle) * distance, 0, MathF.Cos(angle) * distance);
                if (world.FindFloor(at, reach, 0) is { } y && world.Fits(at with { Y = y }, Shape)) return at with { Y = y };
            }
        return null;
    }

    /// <summary>R-Land and R-Hard (movement.md §5.3–5.4).</summary>
    private void Land(float floorY, MovementIntent intent)
    {
        LastFallHeight = ApexY - floorY;
        JustLanded = true;
        Position = Position with { Y = floorY };
        OnFloor = true;
        VerticalVelocity = 0;
        Momentum = Vector2.Zero;
        _carryMomentum = false;
        _sprintLatched = false;
        _forced = LastFallHeight > Settings.Air.SafeFallHeight ? T.LandHard : intent.Moving ? T.LandForward : T.Land;
        if (LandAs is { } instead)
        {
            (_forced, _forcedFrom) = instead;
            LandAs = null;
        }
    }

    /// <summary>
    /// R-Capsule: the capsule's top follows the pelvis height; in the air its bottom follows the feet (R-FlipPhysics: the
    /// flip tucks them up). It grows back (top up, bottom down) only where it fits.
    /// </summary>
    private void UpdateShape(ICollisionWorld world)
    {
        var wanted = ShapeFor(Animation.Heights[PoseFrame], OnFloor ? 0 : Animation.ToeHeightAt(PoseFrame));
        if ((wanted.Top <= Shape.Top && wanted.Bottom >= Shape.Bottom) || world.Fits(Position, wanted)) Shape = wanted;
    }

    private CharacterShape ShapeFor(float pelvisHeight, float toeHeight = 0)
    {
        float bottom = MathF.Max(Settings.StepUp, toeHeight * Settings.BodyScale), radius = Settings.Radius;
        float top = MathF.Max(bottom + 2 * radius, Settings.HeightPerPelvis * pelvisHeight * Settings.BodyScale);
        return new CharacterShape(radius, bottom, top);
    }

    /// <summary>A character-frame vector (x left, y forward) in world x, z.</summary>
    private Vector2 Rotate(Vector2 local)
    {
        float sin = MathF.Sin(Facing), cos = MathF.Cos(Facing);
        return new Vector2(local.X * cos + local.Y * sin, -local.X * sin + local.Y * cos);
    }

    /// <summary>Signed angle from the facing to a world direction, radians in (−π, π]; positive turns left.</summary>
    private float AngleTo(Vector2 direction) => Wrap(MathF.Atan2(direction.X, direction.Y) - Facing);

    private static float Wrap(float radians)
    {
        while (radians > MathF.PI) radians -= 2 * MathF.PI;
        while (radians <= -MathF.PI) radians += 2 * MathF.PI;
        return radians;
    }

    private static float Radians(float degrees) => degrees * MathF.PI / 180f;
    private static float Degrees(float radians) => radians * 180f / MathF.PI;

    private static AnimationType SettleType(AnimationState state) => Group(state) switch
    {
        StateGroup.Blocking => state == S.CrouchBlocking1 ? T.Crouch : T.Stand,
        StateGroup.Crouched or StateGroup.CrouchMoving => T.Crouch,
        StateGroup.Air => T.Fly,
        _ => T.Stand,
    };

    /// <summary>What a lookup state means for the rules (movement and combat).</summary>
    public enum StateGroup
    {
        Other, Standing, RunStart, Running, Walking, Crouched, CrouchMoving, RunSlide, Air, BackStart, RunningBack,
        SideStart, Sidestepping, Fallen, Blocking,
    }

    public static StateGroup Group(AnimationState state) => state switch
    {
        S.Standing => StateGroup.Standing,
        S.RunStart => StateGroup.RunStart,
        S.RunningLeftDown or S.RunningRightDown => StateGroup.Running,
        S.WalkingLeftDown or S.WalkingRightDown => StateGroup.Walking,
        S.Crouch or S.CrouchStart => StateGroup.Crouched,
        S.CrouchWalk or S.CrouchRunLeft or S.CrouchRunRight or S.CrouchRunBackLeft or S.CrouchRunBackRight => StateGroup.CrouchMoving,
        S.RunBackStart => StateGroup.BackStart,
        S.RunningBackLeftDown or S.RunningBackRightDown => StateGroup.RunningBack,
        S.SidestepLeftStart or S.SidestepRightStart => StateGroup.SideStart,
        S.SidestepLeftLeftDown or S.SidestepLeftRightDown or S.SidestepRightLeftDown or S.SidestepRightRightDown => StateGroup.Sidestepping,
        S.RunSlide => StateGroup.RunSlide,
        S.FallenBack or S.FallenFront or S.LieBack => StateGroup.Fallen,   // LieBack: where the striker classes' forward throw leaves the thrower
        S.Blocking1 or S.Blocking2 or S.Blocking3 or S.CrouchBlocking1 => StateGroup.Blocking,
        >= S.Flying and <= S.FallingRight => StateGroup.Air,
        _ => StateGroup.Other,
    };
}
