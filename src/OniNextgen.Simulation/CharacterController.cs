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
/// root motion through the collision world and keep the feet on the floor. Positions are the feet (floor point) in Oni
/// units; facing is radians about +Y with forward = (sin, 0, cos).
/// </summary>
public sealed class CharacterController
{
    private readonly Random _random;
    private Vector2 _lastVelocity;
    private Vector2 _blendFromVelocity;
    private bool _wasMoving;
    private int _moveReleasedTick = int.MinValue / 2;
    private bool _sprintLatched;

    public CharacterController(MovementSet moves, Vector3 position, float facing, ControllerSettings? settings = null)
    {
        Moves = moves;
        Settings = settings ?? new ControllerSettings();
        _random = new Random(Settings.Seed);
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

    public int Tick { get; private set; }

    /// <summary>Counts animation starts; a change tells the renderer to capture the pose for blending (R-Blend).</summary>
    public int Transitions { get; private set; }

    /// <summary>Blend length of the current animation's start, in ticks (R-Blend).</summary>
    public int BlendLength { get; private set; }

    public AnimationVarient Varient { get; private set; }
    public CharacterShape Shape { get; private set; }

    /// <summary>The last tick's horizontal move (world x, z per tick).</summary>
    public Vector2 Velocity { get; private set; }

    /// <summary>The lookup state: the current animation's to state, also mid-animation (R-ToState).</summary>
    public AnimationState State => Animation.ToState;

    public Vector3 Forward => new(MathF.Sin(Facing), 0, MathF.Cos(Facing));

    public MovementMode Mode
    {
        get
        {
            if (!OnFloor) return MovementMode.Airborne;
            if (Animation.Type == T.CrouchForward || State == S.RunSlide || Animation.FromState == S.RunSlide)
                return MovementMode.Sliding;
            return Group(State) switch
            {
                StateGroup.Crouched or StateGroup.CrouchMoving => MovementMode.Crouching,
                StateGroup.RunStart or StateGroup.Running or StateGroup.Walking => MovementMode.Moving,
                StateGroup.Air => MovementMode.Airborne,
                _ => MovementMode.Standing,
            };
        }
    }

    /// <summary>Puts the feet on the floor within <paramref name="below"/> (or the step-up height above); false when there is none.</summary>
    public bool PlaceOnFloor(ICollisionWorld world, float below)
    {
        if (world.FindFloor(Position, Settings.StepUp, below) is { } y)
        {
            Position = PreviousPosition = Position with { Y = y };
            OnFloor = true;
            return true;
        }
        OnFloor = false;
        return false;
    }

    /// <summary>Advances one 60 Hz tick. Deterministic: the same intents and world give the same result.</summary>
    public void Step(MovementIntent intent, ICollisionWorld world)
    {
        Tick++;
        PreviousPosition = Position;
        PreviousFacing = Facing;
        ReadInput(intent);
        ChooseAnimation(WantedType(intent));
        Turn(intent);
        if (OnFloor) MoveOnGround(world);
        Shape = ShapeFor(Animation.Heights[PoseFrame]);
        Velocity = new Vector2(Position.X - PreviousPosition.X, Position.Z - PreviousPosition.Z);
        Frame++;
    }

    private void ReadInput(MovementIntent intent)
    {
        bool moving = intent.Moving;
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
        Varient = (intent.Sprint || _sprintLatched) && moving && !intent.Walk ? AnimationVarient.Sprint : AnimationVarient.None;
    }

    /// <summary>
    /// A wanted type. Passive requests (nothing pressed: Stand, the crouch idle, Fly) only choose what follows an animation
    /// that has ended; active ones may interrupt (R-Passive).
    /// </summary>
    private readonly record struct Request(AnimationType Type, bool Passive = false)
    {
        public static implicit operator Request(AnimationType type) => new(type);
    }

    /// <summary>R-Input (movement.md §3.5): the type the input asks for in the current state.</summary>
    private Request WantedType(MovementIntent intent)
    {
        bool move = intent.Moving;
        switch (Group(State))
        {
            case StateGroup.Standing:
                if (!move) return new Request(T.Stand, Passive: true);
                return TurnInPlace(intent, T.StandingTurnLeft, T.StandingTurnRight) ?? (intent.Walk ? T.WalkStart : T.RunStart);
            case StateGroup.RunStart:
                return move ? T.Run : T.OneStepStop;
            case StateGroup.Running:
                if (!move) return T.RunStop;
                return intent.Walk ? T.Walk : T.Run;
            case StateGroup.Walking:
                if (!move) return T.WalkStop;
                return intent.Walk ? T.Walk : T.Run;
            default:
                return new Request(T.Stand, Passive: true);
        }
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
        if (Frame >= Animation.FrameCount)
        {
            var settle = SettleType(State);
            var next = Moves.Choose(State, wanted.Type, Varient, _random) ?? IgnoringState(wanted.Type)
                       ?? Moves.Choose(State, settle, Varient, _random) ?? IgnoringState(settle);
            Start(next ?? new MoveChoice(Animation, null, false));
            return;
        }

        if (wanted.Passive || wanted.Type == Animation.Type) return;
        var candidate = Moves.Choose(State, wanted.Type, Varient, _random);
        if (candidate is not null && (!Animation.IsAtomicAt(Frame) || candidate.ReplaceAtomic)) Start(candidate);
    }

    /// <summary>R-Hole-Type: only the settle types fall back to an entry of the type from another state.</summary>
    private MoveChoice? IgnoringState(AnimationType type) =>
        type is T.Stand or T.Crouch ? Moves.ChooseIgnoringState(type, Varient, _random) : null;

    private void Start(MoveChoice choice)
    {
        BlendLength = MovementSet.BlendLength(choice, Animation);
        _blendFromVelocity = _lastVelocity;
        Animation = choice.Animation;
        Frame = 0;
        Transitions++;
    }

    /// <summary>
    /// R-Turn: facing follows the input during locomotion and idles (not during jumps, landings, rolls, slides or a
    /// slide's follow-ups, and not in the air), at the standing rate while turning in place.
    /// </summary>
    private void Turn(MovementIntent intent)
    {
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

    private static bool Steers(MoveAnimation a) => SteeringTypes.Contains(a.Type) && a.FromState != S.RunSlide;

    private void MoveOnGround(ICollisionWorld world)
    {
        var v = Animation.Velocities[PoseFrame];
        if (Frame < BlendLength) v = Vector2.Lerp(_blendFromVelocity, v, (Frame + 1) / (float)BlendLength);   // R-Blend
        _lastVelocity = v;
        var step = Rotate(v * Settings.BodyScale);
        var moved = world.Move(Position, new Vector3(step.X, 0, step.Y), Shape);
        if (world.FindFloor(moved.Position, Settings.StepUp, Settings.StepDown) is { } floorY)
        {
            Position = moved.Position with { Y = floorY };
            return;
        }
        Position = moved.Position;
        OnFloor = false;   // walked off a ledge: falling comes with the air rules
    }

    private CharacterShape ShapeFor(float pelvisHeight)
    {
        float bottom = Settings.StepUp, radius = Settings.Radius;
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
        StateGroup.Crouched or StateGroup.CrouchMoving => T.Crouch,
        StateGroup.Air => T.Fly,
        _ => T.Stand,
    };

    private enum StateGroup { Other, Standing, RunStart, Running, Walking, Crouched, CrouchMoving, RunSlide, Air }

    private static StateGroup Group(AnimationState state) => state switch
    {
        S.Standing => StateGroup.Standing,
        S.RunStart => StateGroup.RunStart,
        S.RunningLeftDown or S.RunningRightDown => StateGroup.Running,
        S.WalkingLeftDown or S.WalkingRightDown => StateGroup.Walking,
        S.Crouch or S.CrouchStart => StateGroup.Crouched,
        S.CrouchWalk or S.CrouchRunLeft or S.CrouchRunRight => StateGroup.CrouchMoving,
        S.RunSlide => StateGroup.RunSlide,
        >= S.Flying and <= S.FallingRight => StateGroup.Air,
        _ => StateGroup.Other,
    };
}
