using System.Numerics;
using OniNextgen.Formats.Templates;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Simulation;

/// <summary>
/// The target's guard as the weights see it (ai.md §4.2 "Choosing a technique"): <see cref="Open"/> — it holds no block
/// stance (or cannot block now); <see cref="MustChangeStance"/> — it holds a block stance but this AI is outside its
/// block angle, so it would have to turn to block; <see cref="Guarding"/> — a block stance facing this AI.
/// </summary>
public enum TargetGuard { Open, MustChangeStance, Guarding }

/// <summary>
/// What the choice reads of one moment (ai.md §4.2): the ground distance to the target, the target's bearing from this
/// AI's facing (degrees, + to the left, −180..180), the angle of this AI seen from the target's facing (degrees,
/// 0 = in front of it, 180 = right behind it), the target's closing speed (units per tick, + when it comes nearer),
/// its guard and crouch, who holds a drawn gun, whether the target can be thrown now, whether this AI holds an attack
/// token, whether it lies on the floor, and the clock tick. <see cref="Around"/> is where this AI stands around the
/// target: degrees from the target's facing, −180..180, + on the target's right (the original's sign for the circles'
/// angle bands [L]; added in Task 4). <see cref="TargetFallen"/>: the target lies on the floor (added in Task 11).
/// </summary>
public readonly record struct MeleeSituation(float Distance, float Bearing, float BehindAngle, float ClosingSpeed, TargetGuard Guard,
    bool TargetCrouched, bool TargetArmed, bool SelfArmed, bool TargetThrowable, bool HasToken, bool Fallen, int Tick, float Around = 0,
    bool TargetFallen = false)
{
    /// <summary>The situation of <paramref name="self"/> against <paramref name="target"/> now.</summary>
    public static MeleeSituation Of(Fighter self, Fighter target, bool hasToken, int tick)
    {
        var to = target.Ground - self.Ground;
        float distance = to.Length();
        float bearing = distance < 1e-4f ? 0 : Wrap(MathF.Atan2(to.X, to.Y) * 180 / MathF.PI - self.Facing * 180 / MathF.PI);
        float behind = target.BearingTo(self) * 180 / MathF.PI;
        float closing = distance < 1e-4f ? 0 : Vector2.Dot(target.Controller.Velocity, -to / distance);
        float around = distance < 1e-4f ? 0 : Wrap((target.Facing - MathF.Atan2(-to.X, -to.Y)) * 180 / MathF.PI);
        var c = target.Controller;
        var stance = Reactions.StanceOf(c);
        return new MeleeSituation(distance, bearing, behind, closing, GuardOf(target, self), stance == Stance.Crouching, target.Armed,
            self.Armed, Throws.Throwable(target), hasToken, Reactions.StanceOf(self.Controller) == Stance.Fallen, tick, around,
            stance == Stance.Fallen);
    }

    /// <summary>
    /// The target's guard against <paramref name="attacker"/>: a block stance (an animation with BlockHigh or BlockLow, or
    /// the crouch idle in combat, R-CrouchStance) while standing or crouching and free to block (not held by a hit or a
    /// pause, not staggered, not inside its own attack's active frames; combat.md §5), then the block angle.
    /// </summary>
    public static TargetGuard GuardOf(Fighter target, Fighter attacker)
    {
        var c = target.Controller;
        var a = c.Animation;
        if (Reactions.StanceOf(c) is not (Stance.Standing or Stance.Crouching)) return TargetGuard.Open;
        if (c.HoldTicks > 0 && !Reactions.IsBlock(a) || a.Type is T.Stagger or T.StaggerBehind) return TargetGuard.Open;
        if (a.Attacks.Any(p => c.PoseFrame >= p.Start && c.PoseFrame <= p.End)) return TargetGuard.Open;
        bool stance = a.Has(AnimationFlags.BlockHigh) || a.Has(AnimationFlags.BlockLow)
                      || (target.InCombat && c.State == S.Crouch && a.Type == T.Crouch);
        if (!stance) return TargetGuard.Open;
        return target.BearingTo(attacker) * 180 / MathF.PI <= target.World.Settings.BlockAngle ? TargetGuard.Guarding : TargetGuard.MustChangeStance;
    }

    internal static float Wrap(float degrees)
    {
        degrees %= 360;
        if (degrees > 180) degrees -= 360;
        if (degrees <= -180) degrees += 360;
        return degrees;
    }
}

/// <summary>
/// One AI's memory of its techniques (by <see cref="CompiledTechnique.Index"/>): the tick from which each may be chosen
/// again (its repeat delay after a start, 60 ticks after an abort) and an action's repeat penalty (+0.4 per use up to
/// 0.8, × 0.6 at every pick).
/// </summary>
public sealed partial class MeleeMemory
{
    private readonly SortedDictionary<int, int> _usableAt = new();
    private readonly SortedDictionary<int, float> _penalty = new();

    /// <summary>The first tick the technique may be chosen again (<see cref="int.MinValue"/>: any time).</summary>
    public int UsableAt(int index) => _usableAt.TryGetValue(index, out int at) ? at : int.MinValue;

    public float Penalty(int index) => _penalty.TryGetValue(index, out float p) ? p : 0;

    /// <summary>
    /// The technique starts at <paramref name="tick"/>: it waits its repeat delay and, for an action, its penalty grows
    /// (reactions and spacing techniques carry none [L]; Task 7).
    /// </summary>
    public void Used(CompiledTechnique t, int tick)
    {
        _usableAt[t.Index] = Math.Max(UsableAt(t.Index), tick + t.Source.RepeatDelay);
        if (t.List == MeleeList.Action)
            _penalty[t.Index] = Math.Min(Penalty(t.Index) + MeleeChooser.RepeatPenalty, MeleeChooser.MaxPenalty);
    }

    /// <summary>The technique was given up at <paramref name="tick"/>: shunned for <see cref="MeleeChooser.AbortShunTicks"/>.</summary>
    public void Aborted(CompiledTechnique t, int tick) =>
        _usableAt[t.Index] = Math.Max(UsableAt(t.Index), tick + MeleeChooser.AbortShunTicks);

    /// <summary>A pick was made: every penalty fades (× <see cref="MeleeChooser.PenaltyDecay"/>).</summary>
    public void Decay()
    {
        foreach (int index in _penalty.Keys.ToList()) _penalty[index] *= MeleeChooser.PenaltyDecay;
    }

    public void Clear()
    {
        _usableAt.Clear();
        _penalty.Clear();
    }

    public void Hash(StateHasher h)
    {
        h.Add(_usableAt.Count);
        foreach (var (index, at) in _usableAt)
        {
            h.Add(index);
            h.Add(at);
        }
        h.Add(_penalty.Count);
        foreach (var (index, p) in _penalty)
        {
            h.Add(index);
            h.Add(p);
        }
    }
}

/// <summary>
/// The technique weights and the weighted pick (ai.md §4.2 "Choosing a technique", R-MeleeAI): weight = base × guard
/// multiplier × direction × connect × maneuvers × (1 − repeat penalty), ×2 for the current technique when it is interruptible;
/// 0 inside the repeat delay or an abort's shunning, without a token for techniques that need one, for disarms unless
/// the target holds a drawn gun and this AI none, for throws when the target cannot be thrown, and for techniques that
/// do not start from where the AI is (lying down: only get-up techniques). Pure: the caller records uses and decay.
/// </summary>
public static class MeleeChooser
{
    public const float RepeatPenalty = 0.4f, MaxPenalty = 0.8f, PenaltyDecay = 0.6f, CurrentBonus = 2f;
    public const int AbortShunTicks = 60;

    /// <summary>Direction fades: plain attacks 45°–60° off their line, GenerousDirection ones 70°–110°; throws 30° past the side.</summary>
    public const float DirectionFull = 45, DirectionZero = 60, GenerousFull = 70, GenerousZero = 110, ThrowFade = 30;

    /// <summary>A turn of more than a standing turn (90°) before the attack weighs less, down to half for a full about-turn.</summary>
    public const float TurnFree = 90;

    /// <summary>The run-in tolerance of a technique whose first damaging move has no positioning move before it.</summary>
    public const float NoPositionTolerance = 2;

    /// <summary>A circle weighs less within this many degrees of its angle band's edge (added in Task 4).</summary>
    public const float CircleTolerance = 10;

    /// <summary>A spacing advance or retreat fades over at least this tolerance (units) [L].</summary>
    public const float SpacingMinTolerance = 5;

    /// <summary>Other attackers within this distance difference count as at the same distance (units) [L].</summary>
    public const float SpacingSameDistance = 10;

    /// <summary>Others at another distance are ignored within this angle (nearly in line) (degrees) [L].</summary>
    public const float SpacingSameAngle = 20;

    /// <summary>Others within this angle ahead or behind count fully (degrees) [L].</summary>
    public const float SpacingUrgentAngle = 30;

    /// <summary>
    /// The guard multiplier (one of the profile's six): an open target → NotBlocked; a target that would have to turn to
    /// block → MustChangeStance; a guarding one → MustChangeStance when the attack's height needs the other stance (Low
    /// against a standing guard, High against a crouching one), else BlockedButUnblockable (unblockable parts, throws),
    /// BlockedButHasStagger, BlockedButHasBlockstun or Blocked. 1 for techniques that neither hit nor throw.
    /// </summary>
    public static float Guard(CompiledTechnique t, MeleeSituation s, MeleeWeights w)
    {
        if (!t.Has(TechniqueTraits.Damaging) && !t.Has(TechniqueTraits.Throw)) return 1;
        if (s.Guard == TargetGuard.Open) return w.NotBlocked;
        if (s.Guard == TargetGuard.MustChangeStance) return w.MustChangeStance;
        bool throws = t.Moves[t.FirstDamagingMove].Source.Kind == MeleeMoveKind.Throw;
        if (throws) return w.BlockedButUnblockable;
        bool low = t.Has(TechniqueTraits.HitsLow) && !t.Has(TechniqueTraits.HitsHigh);
        bool high = t.Has(TechniqueTraits.HitsHigh) && !t.Has(TechniqueTraits.HitsLow);
        if ((low && !s.TargetCrouched) || (high && s.TargetCrouched)) return w.MustChangeStance;
        if (t.Has(TechniqueTraits.Unblockable)) return w.BlockedButUnblockable;
        if (t.Has(TechniqueTraits.Staggers)) return w.BlockedButHasStagger;
        if (t.Has(TechniqueTraits.BlockStuns)) return w.BlockedButHasBlockstun;
        return w.Blocked;
    }

    /// <summary>
    /// The direction factor. A throw from the front needs this AI within 60° of the target's facing (fading to 0 at the
    /// side, 90°), from behind beyond 120° (fading to 0 at 90°). An attack is judged by how far the target is off the
    /// attack's own line (forward, left, back, right of this AI's facing): straight away, 1 within 45° fading to 0 at 60°
    /// (GenerousDirection 70°–110°); after a positioning move, during which the AI turns, 1 up to a 90° turn falling to 0.5
    /// for an about-turn. 1 for techniques that neither hit nor throw.
    /// </summary>
    public static float Direction(CompiledTechnique t, MeleeSituation s)
    {
        int first = t.FirstDamagingMove;
        if (first < 0) return 1;
        var move = t.Moves[first];
        if (move.Source.Kind == MeleeMoveKind.Throw)
        {
            float side = Throws.FrontDegrees;
            return t.Has(TechniqueTraits.ThrowFromBehind)
                ? Fade(s.BehindAngle - side, 0, ThrowFade)
                : Fade(side - s.BehindAngle, 0, ThrowFade);
        }
        float off = MathF.Abs(MeleeSituation.Wrap(s.Bearing - MeleeKit.DirectionDegrees(move.Input!.Value.Direction)));
        if (PositionBefore(t, first) is not null) return off <= TurnFree ? 1 : 1 - 0.5f * (off - TurnFree) / (180 - TurnFree);
        return t.Source.Has(MeleeTechniqueFlags.GenerousDirection)
            ? Fade(GenerousZero - off, 0, GenerousZero - GenerousFull)
            : Fade(DirectionZero - off, 0, DirectionZero - DirectionFull);
    }

    /// <summary>
    /// Our connect test (ruling "The connect test"): the target's predicted distance when the first damaging move becomes
    /// active (now − its closing speed × the first active frame) less the move's coverage (ideal range: ring reach +
    /// target radius; throws the throw distance) is how far this AI must still run in. A Close/Run/RunJump positioning
    /// move before it allows a run-in within its min–max band: 1 inside, falling linearly to 0 over its tolerance
    /// outside, 0 beyond; without one the target must already be in reach (tolerance 2). 1 for techniques that neither
    /// hit nor throw. A target lying on the floor is reached by no technique whose first damaging move has no Low part,
    /// and by no throw (measured in Task 11: the standing attacks pass over it): 0. The original's volume test rejects
    /// attacks wholly above a lying body's height but lets low ones reach it [L], so Low-first techniques are judged as
    /// against a standing target (R-FallenOnce then decides what their blow does).
    /// </summary>
    public static float Connects(CompiledTechnique t, MeleeSituation s)
    {
        int first = t.FirstDamagingMove;
        if (first < 0) return 1;
        if (s.TargetFallen && !t.Has(TechniqueTraits.HitsLow)) return 0;
        float predicted = s.Distance - s.ClosingSpeed * t.FirstActiveFrame;
        float runIn = Math.Max(predicted - t.IdealRange, 0);
        return PositionBefore(t, first) is { } p ? Band(runIn, p.P0, p.P1, p.P2) : Band(runIn, 0, 0, NoPositionTolerance);
    }

    /// <summary>
    /// The maneuver factor of an action (added in Task 4; ai.md §4.2 "Carrying out a technique" [L]), the product over its
    /// maneuver moves up to a RandomStop: Advance (duration, min range, threshold) is 0 unless the target is farther than
    /// min range + threshold and fades in over the threshold beyond; Retreat (duration, max range, threshold) is 0 unless
    /// nearer than max range + threshold, fading in over the threshold below; a circle (duration, two angles) is 0 unless
    /// <see cref="MeleeSituation.Around"/> lies between its angles, fading in over <see cref="CircleTolerance"/> from either
    /// edge. 1 for reactions and spacing techniques (their parameters mean something else).
    /// </summary>
    public static float Maneuvers(CompiledTechnique t, MeleeSituation s)
    {
        if (t.List != MeleeList.Action) return 1;
        float factor = 1;
        foreach (var move in t.Moves)
        {
            var m = move.Source;
            if (m.Kind != MeleeMoveKind.Maneuver) continue;
            float edge;
            switch (m.Name)
            {
                case "RandomStop":
                    return factor;
                case "Advance":
                    edge = s.Distance - m.P1 - m.P2;
                    break;
                case "Retreat":
                    edge = m.P1 + m.P2 - s.Distance;
                    break;
                case "CircleLeft" or "CircleRight":
                    edge = Math.Min(s.Around - Math.Min(m.P1, m.P2), Math.Max(m.P1, m.P2) - s.Around);
                    if (edge < 0) return 0;
                    factor *= Math.Min(edge / CircleTolerance, 1);
                    continue;
                default:
                    continue;
            }
            if (edge < 0) return 0;
            if (edge < m.P2) factor *= edge / m.P2;
        }
        return factor;
    }

    /// <summary>
    /// The spacing factor of a technique of the spacing list (added in Task 7; ai.md §4.2 "Tokens and spacing" [L]),
    /// multiplying its <see cref="Weight"/> for an AI without a token. 0 for techniques that need a token or contain an
    /// attack, position or throw. Then the product over its maneuvers up to a RandomStop (in the spacing list Advance and
    /// Retreat read (duration, target range, tolerance), a circle (duration, closeness angle)): Advance (distance − range)
    /// / max(tolerance, <see cref="SpacingMinTolerance"/>), 0 when nearer than the range; Retreat (range − distance) /
    /// the same, 0 when farther; a circle 1 + the pull of the other attackers of the fight in <paramref name="others"/>
    /// (their distance to the target, their angle round the target from this AI towards where CircleRight goes, whether
    /// they hold a token), 0 when that is ≤ 0. An other farther than this AI by more than <see cref="SpacingSameDistance"/>
    /// that holds a token, or outside the closeness angle, does not count; one ahead in the circle's direction (beyond
    /// <see cref="SpacingSameAngle"/> when their distances differ by <see cref="SpacingSameDistance"/> or more) takes 1
    /// away within <see cref="SpacingUrgentAngle"/>, fading to 0 at the closeness angle; one behind adds the same.
    /// Evades are judged by their ground (the caller's); the other maneuvers count 1.
    /// </summary>
    public static float SpacingWeight(CompiledTechnique t, MeleeSituation s, IReadOnlyList<(float Distance, float Angle, bool Holder)> others)
    {
        if (t.Has(TechniqueTraits.NeedsToken)) return 0;
        float factor = 1;
        foreach (var move in t.Moves)
        {
            var m = move.Source;
            switch (m.Kind)
            {
                case MeleeMoveKind.Attack or MeleeMoveKind.Position or MeleeMoveKind.Throw:
                    return 0;
                case MeleeMoveKind.Maneuver:
                    switch (m.Name)
                    {
                        case "RandomStop":
                            return factor;
                        case "Advance":
                            if (s.Distance < m.P1) return 0;
                            factor *= (s.Distance - m.P1) / Math.Max(m.P2, SpacingMinTolerance);
                            break;
                        case "Retreat":
                            if (s.Distance > m.P1) return 0;
                            factor *= (m.P1 - s.Distance) / Math.Max(m.P2, SpacingMinTolerance);
                            break;
                        case "CircleLeft" or "CircleRight":
                            float pull = 1 + Crowding(m.Name == "CircleLeft", m.P1, s, others);
                            if (pull <= 0) return 0;
                            factor *= pull;
                            break;
                    }
                    break;
            }
        }
        return factor;
    }

    /// <summary>The circle's pull from the other attackers (− for those ahead, + for those behind), see <see cref="SpacingWeight"/>.</summary>
    private static float Crowding(bool left, float comfort, MeleeSituation s, IReadOnlyList<(float Distance, float Angle, bool Holder)> others)
    {
        float pull = 0;
        foreach (var (distance, angle, holder) in others)
        {
            float apart = distance - s.Distance;
            if (apart > SpacingSameDistance && holder) continue;   // behind us, attacking: out of the way
            if (MathF.Abs(angle) > comfort) continue;
            float ahead = left ? -angle : angle;
            float ignore = MathF.Abs(apart) < SpacingSameDistance ? 0 : SpacingSameAngle;
            float fade = comfort > SpacingUrgentAngle ? comfort - SpacingUrgentAngle : 1;
            if (ahead > ignore) pull -= ahead < SpacingUrgentAngle ? 1 : 1 - (ahead - SpacingUrgentAngle) / fade;
            else if (ahead < 0) pull += -ahead < SpacingUrgentAngle ? 1 : 1 - (-ahead - SpacingUrgentAngle) / fade;
        }
        return pull;
    }

    /// <summary>The weight of <paramref name="t"/> now (0: not a candidate).</summary>
    public static float Weight(CompiledTechnique t, MeleeSituation s, MeleeProfile p, MeleeMemory m, CompiledTechnique? current)
    {
        if (m.UsableAt(t.Index) > s.Tick) return 0;
        if (s.Fallen != t.Has(TechniqueTraits.FromFallen)) return 0;
        if (t.Has(TechniqueTraits.NeedsToken) && !s.HasToken) return 0;
        if (t.Has(TechniqueTraits.Disarm) && !(s.TargetArmed && !s.SelfArmed)) return 0;
        if (t.Has(TechniqueTraits.Throw) && !s.TargetThrowable) return 0;
        float w = t.Source.Weight * Guard(t, s, p.Weights) * Direction(t, s) * Connects(t, s) * Maneuvers(t, s) * (1 - m.Penalty(t.Index));
        if (w > 0 && ReferenceEquals(t, current) && t.Source.Has(MeleeTechniqueFlags.Interruptible)) w *= CurrentBonus;
        return Math.Max(w, 0);
    }

    /// <summary>
    /// A weighted random pick from <paramref name="list"/> with one draw of <paramref name="random"/> (each technique's
    /// share is its weight over the sum; the draw is laid out in list order, so equal weights go by order); null when
    /// every weight is 0 (no draw then).
    /// </summary>
    public static CompiledTechnique? Pick(IReadOnlyList<CompiledTechnique> list, MeleeSituation s, MeleeProfile p, MeleeMemory m,
        CompiledTechnique? current, Random random) => Pick(list, s, p, m, current, random, _ => 1);

    /// <summary>
    /// <see cref="Pick(IReadOnlyList{CompiledTechnique}, MeleeSituation, MeleeProfile, MeleeMemory, CompiledTechnique?, Random)"/>
    /// with every non-zero weight multiplied by <paramref name="factor"/> (asked only for those; added in Task 5: an
    /// evade's way out and its ground).
    /// </summary>
    public static CompiledTechnique? Pick(IReadOnlyList<CompiledTechnique> list, MeleeSituation s, MeleeProfile p, MeleeMemory m,
        CompiledTechnique? current, Random random, Func<CompiledTechnique, float> factor)
    {
        var weights = new float[list.Count];
        double total = 0;
        for (int i = 0; i < list.Count; i++)
        {
            float w = Weight(list[i], s, p, m, current);
            total += weights[i] = w > 0 ? w * Math.Max(factor(list[i]), 0) : 0;
        }
        if (total <= 0) return null;
        double roll = random.NextDouble() * total;
        CompiledTechnique? last = null;
        for (int i = 0; i < list.Count; i++)
        {
            if (weights[i] <= 0) continue;
            last = list[i];
            if (roll < weights[i]) return list[i];
            roll -= weights[i];
        }
        return last;
    }

    /// <summary>The Close/Run/RunJump positioning move (with its run-in band) before move <paramref name="first"/>, if any.</summary>
    private static MeleeMove? PositionBefore(CompiledTechnique t, int first)
    {
        for (int i = first - 1; i >= 0; i--)
        {
            var m = t.Moves[i].Source;
            if (m.Kind == MeleeMoveKind.Position && (m.Name.StartsWith("Close", StringComparison.Ordinal) || m.Name.StartsWith("Run", StringComparison.Ordinal)))
                return m;
        }
        return null;
    }

    /// <summary>1 inside [min, max]; outside, falling linearly to 0 over <paramref name="tolerance"/>; 0 beyond.</summary>
    internal static float Band(float value, float min, float max, float tolerance)
    {
        if (value >= min && value <= max) return 1;
        if (tolerance <= 0) return 0;
        float outside = value < min ? min - value : value - max;
        return Math.Clamp(1 - outside / tolerance, 0, 1);
    }

    /// <summary>0 at <paramref name="zero"/>, 1 from <paramref name="zero"/> + <paramref name="width"/> on, linear between.</summary>
    private static float Fade(float value, float zero, float width) => Math.Clamp((value - zero) / width, 0, 1);
}
