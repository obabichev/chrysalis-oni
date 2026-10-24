using System.Numerics;
using OniNextgen.Formats.Templates;
using G = OniNextgen.Simulation.CharacterController.StateGroup;

namespace OniNextgen.Simulation;

/// <summary>What every melee AI of a level shares: the difficulty's factors (ai.md §4.5; Normal = 1).</summary>
public sealed record MeleeSettings(DifficultyFactors Difficulty)
{
    public static readonly MeleeSettings Normal = new(DifficultyFactors.Normal);
}

/// <summary>
/// One AI's hand-to-hand body (ai.md §4.2 "Carrying out a technique", R-MeleeAI): whenever it is free (no attack of its
/// own playing, on the floor) it picks an action of its compiled kit by weight (<see cref="MeleeChooser"/>, among the
/// techniques whose local moves have walkable ground) and carries out its moves one after another through the same
/// inputs a player has: closing in by walking or running until the first damaging move reaches, attack presses (combo
/// steps inside the combo window, direction attacks with the direction held, low ones with crouch, running ones while
/// running, jump attacks in the air), throws on the named side, evades, and the maneuvers (pause, random stop, advance,
/// retreat, circle, taunt, crouch, jump). It faces its target throughout (side and back moves face away by their angle so
/// the target lies on the move's side). With nothing viable it walks towards the target, as the original did [L]; a
/// failed move aborts its technique (shunned for 60 ticks). Deterministic: its choices draw from the given generator.
/// </summary>
public sealed class MeleeAi
{
    /// <summary>A positioning move that has not brought the attack into reach within this many ticks gives up (the original's 120 [L]).</summary>
    public const int PositionTicks = 120;

    /// <summary>An attack press, jump or run-up that has not started its move within this many ticks gives up.</summary>
    public const int PressTicks = 90;

    /// <summary>Every local step is checked this far ahead (units; the original's 15 [L]).</summary>
    public const float LocalMoveDistance = 15;

    /// <summary>Closing in runs while more than this much run-in is left (units), and walks within it so a standing attack can follow.</summary>
    public const float RunBeyond = 20;

    /// <summary>An advance never comes nearer than this; with nothing to do the AI walks in no nearer either (units, the original's 8 [L]).</summary>
    public const float MinRange = 8;

    /// <summary>A retreat never goes farther than this (units; the original's 80 − 5 [L]).</summary>
    public const float MaxRetreat = 75;

    private readonly Random _random;
    private Fighter? _target;
    private int _tick, _moveStart, _pressTick = -1, _pressTransitions = -1, _maneuverEnd = -1;
    private bool _crouch;

    public MeleeAi(MeleeKit? kit, MeleeSettings settings, Random random)
    {
        Kit = kit;
        Settings = settings;
        _random = random;
    }

    /// <summary>The compiled profile; null for an AI without one (it faces its target and keeps its ground).</summary>
    public MeleeKit? Kit { get; }

    public MeleeSettings Settings { get; }

    /// <summary>Repeat delays, penalties and aborts of its techniques.</summary>
    public MeleeMemory Memory { get; } = new();

    /// <summary>Where local moves may go; null: anywhere.</summary>
    public IMeleeGround? Ground { get; set; }

    /// <summary>The technique being carried out, if any.</summary>
    public CompiledTechnique? Current { get; private set; }

    /// <summary>The current move's index in <see cref="Current"/>.</summary>
    public int MoveIndex { get; private set; }

    /// <summary>
    /// What it is doing, for the overlay: <c>"&lt;technique&gt; #&lt;move&gt;"</c> (1-based) while it presses or waits for a
    /// move, <c>"close in"</c>, the maneuvers (<c>"pause"</c>, <c>"advance"</c>, <c>"retreat"</c>, <c>"circle left"</c>,
    /// <c>"circle right"</c>, <c>"taunt"</c>, <c>"crouch"</c>, <c>"jump"</c>), <c>"recover"</c> (its last attack still
    /// plays), <c>"approach"</c> (nothing viable, walking in), <c>"no technique"</c>.
    /// </summary>
    public string Activity { get; private set; } = "no technique";

    /// <summary>
    /// This tick's input against <paramref name="target"/> (called once per tick by the AI's brain). A new target ends the
    /// technique in progress as an abort.
    /// </summary>
    public CombatIntent Think(CombatWorld world, Fighter self, Fighter target)
    {
        _tick = world.Tick;
        if (!ReferenceEquals(target, _target))
        {
            Abort();
            _target = target;
        }
        if (Kit is null)
        {
            Activity = "no technique";
            return Stand(target);
        }
        if (Reactions.StanceOf(self.Controller) is Stance.Fallen or Stance.Thrown && !self.Controller.Animation.Has(AnimationFlags.ThrowSource))
        {
            End();
            Activity = "down";
            return Stand(target);
        }
        // Every finished move hands on to the next in the same tick; a technique has at most this many.
        for (int step = 0; step < 32; step++)
        {
            if (Current is null)
            {
                if (Busy(self))
                {
                    Activity = "recover";
                    return Stand(target);
                }
                if (!Begin(self, target)) return Idle(self, target);
            }
            if (Carry(self, target) is { } intent) return intent;
        }
        return Stand(target);
    }

    /// <summary>
    /// Ends the technique in progress (an attack already playing finishes on its own), releases the held crouch and
    /// shuns the technique for <see cref="MeleeChooser.AbortShunTicks"/>.
    /// </summary>
    public void Abort()
    {
        if (Current is { } t) Memory.Aborted(t, _tick);
        End();
    }

    public void Hash(StateHasher h)
    {
        h.Add(Current?.Index ?? -1);
        h.Add(MoveIndex);
        h.Add(_target?.Id ?? 0);
        h.Add(_moveStart);
        h.Add(_pressTick);
        h.Add(_pressTransitions);
        h.Add(_maneuverEnd);
        h.Add(_crouch ? 1 : 0);
        Memory.Hash(h);
    }

    /// <summary>Picks the next action; false when nothing is viable.</summary>
    private bool Begin(Fighter self, Fighter target)
    {
        var kit = Kit!;
        var s = MeleeSituation.Of(self, target, hasToken: true, _tick);
        var viable = kit.Actions.Where(t => GroundAllows(t, self, target)).ToList();
        if (MeleeChooser.Pick(viable, s, kit.Profile, Memory, null, _random) is not { } picked) return false;
        Memory.Decay();
        Memory.Used(picked, _tick);
        Current = picked;
        MoveIndex = 0;
        StartMove();
        return true;
    }

    /// <summary>Nothing viable: walk towards the target while it is farther than <see cref="MinRange"/> and the ground allows, else stand.</summary>
    private CombatIntent Idle(Fighter self, Fighter target)
    {
        var to = target.Ground - self.Ground;
        float distance = to.Length();
        if (distance > MinRange && Clear(self, to / distance, Math.Min(distance - MinRange, LocalMoveDistance)))
        {
            Activity = "approach";
            return Move(target, to / distance, walk: distance <= RunBeyond + MinRange, face: to);
        }
        Activity = "no technique";
        return Stand(target);
    }

    /// <summary>Runs the current move; null when it finished (or the technique ended) this tick.</summary>
    private CombatIntent? Carry(Fighter self, Fighter target)
    {
        var t = Current!;
        var move = t.Moves[MoveIndex];
        return move.Source.Kind switch
        {
            MeleeMoveKind.Position => Position(self, target, t, move),
            MeleeMoveKind.Attack or MeleeMoveKind.Throw => Press(self, target, t, move),
            MeleeMoveKind.Evade => Evade(self, target, t, move),
            _ => Maneuver(self, target, t, move),
        };
    }

    /// <summary>
    /// A position move: Crouch / StartToCrouch hold crouch until crouched, Stand releases it until standing, JumpUp /
    /// JumpForward press jump until airborne; Close* walk (or run while more than <see cref="RunBeyond"/> is left) and
    /// Run* run towards the target, facing so it lies on the move's side, until the next damaging move would reach
    /// (RunJump* then jump). Gives up after <see cref="PositionTicks"/> or when the way is not walkable.
    /// </summary>
    private CombatIntent? Position(Fighter self, Fighter target, CompiledTechnique t, CompiledMove move)
    {
        MeleeMoveTable.IsPosition(move.Source.Type, out var side, out bool run, out bool crouch, out bool jump);
        var c = self.Controller;
        var to = Direction(self, target);
        if (crouch || move.Source.Name == "Stand")
        {
            _crouch = crouch;
            bool crouched = CharacterController.Group(c.State) == G.Crouched;
            if (crouched == crouch) return Next();
            if (_tick - _moveStart > PressTicks) return Fail();
            Activity = $"{t.Name} #{MoveIndex + 1}";
            return Stand(target);
        }
        bool airborne = !c.OnFloor;
        if (jump && (!run || airborne))
        {
            if (airborne) return Next();
            if (_tick - _moveStart > PressTicks) return Fail();
            Activity = "jump";
            var forward = side == MoveDirection.None ? Vector2.Zero : to;
            return Move(target, forward, face: Face(to, side), jump: (_tick - _moveStart) % 2 == 0);
        }
        if (t.FirstDamagingMove <= MoveIndex) return Next();   // nothing to close in for
        float gap = Gap(self, target, t);
        bool running = Running(c);
        if (gap <= 0 && (!run || running))
        {
            if (!jump) return Next();
            return Move(target, to, face: Face(to, side), jump: true);   // RunJump*: the jump, then the airborne case above
        }
        if (_tick - _moveStart > PositionTicks) return Fail();
        if (!Clear(self, to, Math.Clamp(gap, 1, LocalMoveDistance))) return Fail();
        Activity = "close in";
        return Move(target, to, walk: !run && gap <= RunBeyond, face: Face(to, side));
    }

    /// <summary>
    /// An attack or throw: when ready (standing still for a standing attack, running for a running one, airborne for
    /// a jump attack, on the named side of the target for a throw) it presses the button once with the move's direction
    /// and crouch, then waits until the move's animation starts. Combo steps are pressed as soon as the previous step
    /// started (inside the combo window); others wait in the input buffer until the previous attack ends (R-Buffer).
    /// A press that starts something else, is dropped, or waits more than <see cref="PressTicks"/> aborts the technique.
    /// </summary>
    private CombatIntent? Press(Fighter self, Fighter target, CompiledTechnique t, CompiledMove move)
    {
        var input = move.Input!.Value;
        var c = self.Controller;
        var to = Direction(self, target);
        var face = Face(to, input.Direction);
        var direction = input.Direction == MoveDirection.None ? Vector2.Zero : to;
        Activity = $"{t.Name} #{MoveIndex + 1}";
        if (_pressTransitions >= 0)
        {
            if (c.Transitions != _pressTransitions && Launched(c.Animation, move, input)) return Next();
            if (self.Attacks.Pending is null || _tick - _pressTick > PressTicks) return Fail();   // dropped, or something else began
            return Move(target, input.Run ? to : Vector2.Zero, face: face);
        }
        if (_tick - _moveStart > PressTicks) return Fail();
        bool inFront = target.BearingTo(self) * 180 / MathF.PI <= Throws.FrontDegrees;
        if (move.Source.Kind == MeleeMoveKind.Throw && move.Source.Name.Contains("_Behind", StringComparison.Ordinal) == inFront)
            return Fail();   // on the wrong side for this throw
        if (input.Jump && c.OnFloor) return Move(target, direction, face: face, jump: (_tick - _moveStart) % 2 == 0);
        if (input.Run && !Running(c)) return Move(target, to, face: face);
        // A standing attack stops a run first (pressed running it would be the running attack); a throw stops walking too
        // (R-Throw throws standing or from the first run step).
        bool stop = move.Source.Kind == MeleeMoveKind.Throw && !input.Run ? c.State is not (AnimationState.Standing or AnimationState.RunStart)
            : !input.Run && !input.Jump && Running(c);
        if (stop) return Move(target, Vector2.Zero, face: face);
        // A press is a change: a button still held from the last press is let go for a tick first.
        if (input.Kick ? self.Intent.Kick : self.Intent.Punch) return Move(target, input.Run ? to : Vector2.Zero, face: face);
        _pressTick = _tick;
        _pressTransitions = c.Transitions;
        var intent = Move(target, input.Run ? to : direction, face: face, crouch: input.Crouch);
        return intent with { Punch = !input.Kick, Kick = input.Kick };
    }

    /// <summary>An evade: the direction with crouch or jump (running for the running ones) until its animation starts.</summary>
    private CombatIntent? Evade(Fighter self, Fighter target, CompiledTechnique t, CompiledMove move)
    {
        var input = move.Input!.Value;
        var c = self.Controller;
        if (_tick > _moveStart && c.Animation.Type == input.Type && c.Transitions != _pressTransitions) return Next();
        if (_tick - _moveStart > PressTicks) return Fail();
        if (_pressTransitions < 0) _pressTransitions = c.Transitions;
        Activity = $"{t.Name} #{MoveIndex + 1}";
        var to = Direction(self, target);
        var world = Rotate(to, MeleeKit.DirectionDegrees(input.Direction));
        if (input.Run && !Running(c)) return Move(target, to, face: to);
        return Move(target, world, face: to, crouch: input.Crouch, jump: input.Jump);
    }

    /// <summary>
    /// A maneuver. RandomStop aborts the technique by its chance. The others last their duration (seconds × 60 ticks),
    /// counted from when no attack of the AI's plays and it is on the floor: Pause stands, Taunt presses the taunt,
    /// Crouch and Jump hold their key; Advance runs in until nearer than max(min range − threshold, 8), Retreat backs off
    /// until farther than min(max range + threshold, 75), a circle sidesteps around the target until (actions only)
    /// it leaves the circle's angle band. A moving maneuver whose way is not walkable aborts the technique.
    /// </summary>
    private CombatIntent? Maneuver(Fighter self, Fighter target, CompiledTechnique t, CompiledMove move)
    {
        var m = move.Source;
        string name = m.Name;
        if (name == "RandomStop") return _random.NextDouble() * 100 < m.P0 ? Fail() : Next();
        var c = self.Controller;
        if (_maneuverEnd < 0)
        {
            if (c.Animation.IsAttack || c.Animation.Has(AnimationFlags.ThrowSource) || !c.OnFloor)
            {
                Activity = "recover";
                return Stand(target);
            }
            _maneuverEnd = _tick + (int)MathF.Round(m.P0 * 60);
        }
        if (_tick >= _maneuverEnd) return Next();
        var to = Direction(self, target);
        float distance = Vector2.Distance(self.Ground, target.Ground);
        Activity = name switch
        {
            "CircleLeft" => "circle left",
            "CircleRight" => "circle right",
            "RandomStop" => "random stop",
            _ => name.ToLowerInvariant(),
        };
        switch (name)
        {
            case "Taunt":
                return Stand(target) with { Taunt = true };
            case "Crouch":
                return Move(target, Vector2.Zero, face: to, crouch: true);
            case "Jump":
                return Move(target, Vector2.Zero, face: to, jump: true);
            case "Advance":
                if (distance < Math.Max(m.P1 - m.P2, MinRange)) return Next();
                return Clear(self, to, LocalMoveDistance) ? Move(target, to, face: to) : Fail();
            case "Retreat":
                if (distance > Math.Min(m.P1 + m.P2, MaxRetreat)) return Next();
                return Clear(self, -to, LocalMoveDistance) ? Move(target, -to, face: to) : Fail();
            case "CircleLeft" or "CircleRight":
                bool left = name == "CircleLeft";
                if (t.List == MeleeList.Action && MeleeChooser.Maneuvers(t, MeleeSituation.Of(self, target, true, _tick)) <= 0) return Next();
                return Circles(self, target, left) ? Move(target, Rotate(to, left ? 90 : -90), face: to) : Fail();
            default:   // Pause; the get-ups standing
                return Stand(target);
        }
    }

    /// <summary>The move is done: the next one starts (this tick), or the technique ends after its last.</summary>
    private CombatIntent? Next()
    {
        MoveIndex++;
        if (MoveIndex >= Current!.Moves.Count) End();
        else StartMove();
        return null;
    }

    /// <summary>The move failed: the technique is aborted.</summary>
    private CombatIntent? Fail()
    {
        Abort();
        return null;
    }

    private void StartMove()
    {
        _moveStart = _tick;
        _pressTick = -1;
        _pressTransitions = -1;
        _maneuverEnd = -1;
    }

    private void End()
    {
        Current = null;
        MoveIndex = 0;
        _crouch = false;
        StartMove();
    }

    /// <summary>Its own attack or throw still plays (or waits in the input buffer), or it is in the air.</summary>
    private static bool Busy(Fighter self)
    {
        var c = self.Controller;
        return c.Animation.IsAttack || c.Animation.Has(AnimationFlags.ThrowSource) || !c.OnFloor
               || self.Attacks.LastAttack is not null || self.Attacks.Pending is not null;
    }

    private static bool Running(CharacterController c) =>
        CharacterController.Group(c.State) is G.Running or G.RunningBack or G.Sidestepping;

    /// <summary>The move started what it pressed for: the attack's type, or for a throw a throw of the named side's type.</summary>
    private static bool Launched(MoveAnimation a, CompiledMove move, MeleeInput input) =>
        a.Type == input.Type && (move.Source.Kind != MeleeMoveKind.Throw || a.Has(AnimationFlags.ThrowSource));

    /// <summary>How much run-in the technique's first damaging move still needs (≤ 0: in reach), as the connect test judges it.</summary>
    private static float Gap(Fighter self, Fighter target, CompiledTechnique t)
    {
        var s = MeleeSituation.Of(self, target, true, 0);
        return s.Distance - s.ClosingSpeed * t.FirstActiveFrame - t.IdealRange;
    }

    /// <summary>
    /// Whether every local move of <paramref name="t"/> has ground now: closing in towards the target (up to
    /// <see cref="LocalMoveDistance"/>), advancing, retreating, circling (along the arc), and evades (to where their root
    /// motion ends).
    /// </summary>
    private bool GroundAllows(CompiledTechnique t, Fighter self, Fighter target)
    {
        if (Ground is null) return true;
        var to = Direction(self, target);
        foreach (var move in t.Moves)
        {
            var m = move.Source;
            bool ok = m.Kind switch
            {
                MeleeMoveKind.Position when MeleeMoveTable.IsPosition(m.Type, out _, out _, out bool crouch, out bool jump) && !crouch && !jump
                                             && m.Name != "Stand" && t.FirstDamagingMove > 0 =>
                    Clear(self, to, Math.Clamp(Gap(self, target, t), 1, LocalMoveDistance)),
                MeleeMoveKind.Maneuver => m.Name switch
                {
                    "Advance" => Clear(self, to, LocalMoveDistance),
                    "Retreat" => Clear(self, -to, LocalMoveDistance),
                    "CircleLeft" => Circles(self, target, true),
                    "CircleRight" => Circles(self, target, false),
                    _ => true,
                },
                MeleeMoveKind.Evade when move.Animation is { } a => Clear(self, Rotate(to, MeleeKit.DirectionDegrees(move.Input!.Value.Direction)),
                    MathF.Max(a.Velocities.Aggregate(Vector2.Zero, (sum, v) => sum + v).Length(), 1)),
                _ => true,
            };
            if (!ok) return false;
        }
        return true;
    }

    /// <summary>The ground allows a straight step of <paramref name="length"/> along the world direction <paramref name="direction"/>.</summary>
    private bool Clear(Fighter self, Vector2 direction, float length)
    {
        if (Ground is null) return true;
        var to = self.Position + new Vector3(direction.X, 0, direction.Y) * length;
        return Ground.Walkable(self, self.Position, to);
    }

    /// <summary>
    /// The ground allows circling <see cref="LocalMoveDistance"/> around the target at the present distance, as
    /// <see cref="MeleeGround.CircleSteps"/> straight steps along the arc. Circling left (the AI's own left, facing the
    /// target) turns the target-to-AI offset clockwise.
    /// </summary>
    private bool Circles(Fighter self, Fighter target, bool left)
    {
        if (Ground is null) return true;
        var offset = self.Ground - target.Ground;
        float radius = offset.Length();
        if (radius < 1e-3f) return true;
        float step = LocalMoveDistance / radius / MeleeGround.CircleSteps * 180 / MathF.PI * (left ? -1 : 1);
        var from = self.Position;
        for (int i = 1; i <= MeleeGround.CircleSteps; i++)
        {
            var point = target.Ground + Rotate(offset, step * i);
            var to = new Vector3(point.X, from.Y, point.Y);
            if (!Ground.Walkable(self, from, to)) return false;
            from = to;
        }
        return true;
    }

    /// <summary>The unit world direction to the target (its facing when they stand on one spot).</summary>
    private static Vector2 Direction(Fighter self, Fighter target)
    {
        var to = target.Ground - self.Ground;
        return to.LengthSquared() > 1e-6f ? Vector2.Normalize(to) : self.Forward;
    }

    /// <summary>
    /// The facing that puts the target on <paramref name="side"/>: towards it for forward (and none), away for back,
    /// a quarter turn for left and right.
    /// </summary>
    private static Vector2 Face(Vector2 toTarget, MoveDirection side) => Rotate(toTarget, -MeleeKit.DirectionDegrees(side));

    /// <summary>Turns a world direction by <paramref name="degrees"/> towards the left (our facing angles: (sin a, cos a), + to the left).</summary>
    private static Vector2 Rotate(Vector2 v, float degrees)
    {
        float r = degrees * MathF.PI / 180, c = MathF.Cos(r), s = MathF.Sin(r);
        return new Vector2(v.X * c + v.Y * s, v.Y * c - v.X * s);
    }

    /// <summary>Standing still facing the target (crouched while a crouching position holds).</summary>
    private CombatIntent Stand(Fighter target) => Move(target, Vector2.Zero);

    /// <summary>Moving along the world <paramref name="direction"/> facing <paramref name="face"/> (else the target); crouch also while a crouching position holds.</summary>
    private CombatIntent Move(Fighter target, Vector2 direction, bool walk = false, Vector2? face = null, bool crouch = false,
        bool jump = false) =>
        new(new MovementIntent(direction, Walk: walk, Crouch: crouch || _crouch, Jump: jump, Face: face), Target: target);
}
