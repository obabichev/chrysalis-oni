using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// A lookup result. <see cref="ShortcutLength"/> is the shortcut's blend length when the key came from a shortcut, null
/// for the animation's primary from state.
/// </summary>
public sealed record MoveChoice(MoveAnimation Animation, int? ShortcutLength, bool ReplaceAtomic);

/// <summary>
/// A class's movement animations with Oni's (state, type, varient) lookup (docs/formats/movement.md §3): primary keys,
/// shortcut keys (weight 100, "Anything" matches every state), R-Varient filtering and preference, weighted random
/// choice with the caller's seeded RNG, and R-Hole-Type for the settle types.
/// </summary>
public sealed class MovementSet
{
    /// <summary>Blend length of a primary-key transition when the outgoing animation sets none [W: "about 8 frames"].</summary>
    public const int DefaultBlend = 8;

    /// <summary>Types the milestone 3 controller asks for (movement.md §1.2).</summary>
    public static readonly IReadOnlySet<AnimationType> MovementTypes = new HashSet<AnimationType>
    {
        AnimationType.Stand, AnimationType.StandingTurnLeft, AnimationType.StandingTurnRight,
        AnimationType.RunStart, AnimationType.Run, AnimationType.RunStop, AnimationType.OneStepStop,
        AnimationType.WalkStart, AnimationType.Walk, AnimationType.WalkStop,
        AnimationType.Jump, AnimationType.Fly, AnimationType.FallingFlail,
        AnimationType.Land, AnimationType.LandForward, AnimationType.LandHard,
        AnimationType.Crouch, AnimationType.CrouchRun, AnimationType.CrouchWalk,
        AnimationType.CrouchTurnLeft, AnimationType.CrouchTurnRight, AnimationType.CrouchForward,
    };

    /// <summary>Varient bits a candidate may carry beyond the active ones (R-Varient: Combat is always available).</summary>
    public const AnimationVarient Borrowable = AnimationVarient.Combat;

    private readonly List<Key> _keys = new();

    public MovementSet(IEnumerable<MoveAnimation> animations)
    {
        Animations = animations.ToList();
        foreach (var a in Animations)
        {
            if (a.FromState != AnimationState.None) _keys.Add(new Key(a.FromState, a, a.Weight, null, false));
            foreach (var s in a.Shortcuts)
                if (s.FromState != a.FromState) _keys.Add(new Key(s.FromState, a, 100, s.Length, s.ReplaceAtomic));
        }
    }

    public IReadOnlyList<MoveAnimation> Animations { get; }

    /// <summary>
    /// The candidates for (state, type) under the active varient, already narrowed by R-Varient: a candidate's varient must
    /// be a subset of active ∪ Combat; the most bits shared with active win, then the fewest bits outside active.
    /// </summary>
    public IReadOnlyList<MoveChoice> Candidates(AnimationState state, AnimationType type, AnimationVarient active) =>
        Best(Matching(state, type, active), active).Select(k => k.Choice).ToList();

    /// <summary>One candidate for (state, type), picked with probability weight / Σ weights; null when there is none (a hole).</summary>
    public MoveChoice? Choose(AnimationState state, AnimationType type, AnimationVarient active, Random random) =>
        Pick(Best(Matching(state, type, active), active), random)?.Choice;

    /// <summary>
    /// R-Hole-Type: an animation of <paramref name="type"/> ignoring the from state, preferring the type's own loop
    /// (from state = to state). It blends in over <see cref="DefaultBlend"/> frames like a primary key.
    /// </summary>
    public MoveChoice? ChooseIgnoringState(AnimationType type, AnimationVarient active, Random random)
    {
        var all = Animations.Where(a => a.Type == type && Allowed(a.Varient, active))
            .Select(a => new Key(a.FromState, a, a.Weight, null, false)).ToList();
        var loops = all.Where(k => k.Animation.FromState == k.Animation.ToState).ToList();
        return Pick(Best(loops.Count > 0 ? loops : all, active), random)?.Choice;
    }

    /// <summary>Blend length of a transition: the shortcut's own length, else the outgoing animation's end interpolation, else 8.</summary>
    public static int BlendLength(MoveChoice choice, MoveAnimation? outgoing) =>
        choice.ShortcutLength ?? (outgoing is { EndInterpolation: > 0 } o ? o.EndInterpolation : DefaultBlend);

    /// <summary>
    /// The class's movement animations from its merged collection (decodes each TRAM, so the collection's files must
    /// still be open). Overlays and varients with bits other than Sprint and Combat are left out.
    /// </summary>
    public static MovementSet Load(AnimationSet set)
    {
        var loaded = new Dictionary<string, Animation>(StringComparer.Ordinal);
        var moves = new List<MoveAnimation>();
        foreach (var entry in set.Entries)
        {
            if (!MovementTypes.Contains(entry.Type) || entry.IsOverlay) continue;
            if ((entry.Varient & ~(AnimationVarient.Sprint | AnimationVarient.Combat)) != 0) continue;
            if (!loaded.TryGetValue(entry.Name, out var animation))
                loaded[entry.Name] = animation = AnimationLoader.Load(entry.Instance);
            moves.Add(MoveAnimation.FromAnimation(animation, entry.Weight));
        }
        return new MovementSet(moves);
    }

    /// <summary>
    /// Keys for (state, type) whose varient is allowed. An "Anything" shortcut answers only when no key names the state
    /// itself (R-Anything): FlyingForward gets jump_fw_idle, not the generic jump_idle.
    /// </summary>
    private List<Key> Matching(AnimationState state, AnimationType type, AnimationVarient active)
    {
        var exact = _keys.Where(k => k.Animation.Type == type && k.State == state && Allowed(k.Animation.Varient, active)).ToList();
        return exact.Count > 0
            ? exact
            : _keys.Where(k => k.Animation.Type == type && k.State == AnimationState.Anything && Allowed(k.Animation.Varient, active)).ToList();
    }

    private static bool Allowed(AnimationVarient candidate, AnimationVarient active) =>
        (candidate & ~(active | Borrowable)) == 0;

    private static List<Key> Best(List<Key> keys, AnimationVarient active)
    {
        if (keys.Count <= 1) return keys;
        int Shared(Key k) => BitOperations.PopCount((uint)(k.Animation.Varient & active));
        int Extra(Key k) => BitOperations.PopCount((uint)(k.Animation.Varient & ~active));
        int bestShared = keys.Max(Shared);
        var tier = keys.Where(k => Shared(k) == bestShared).ToList();
        int fewestExtra = tier.Min(Extra);
        return tier.Where(k => Extra(k) == fewestExtra).ToList();
    }

    /// <summary>A single candidate always plays (even with weight 0) and draws no random number.</summary>
    private static Key? Pick(List<Key> keys, Random random)
    {
        if (keys.Count == 0) return null;
        if (keys.Count == 1) return keys[0];
        int total = keys.Sum(k => k.Weight);
        if (total <= 0) return keys[0];
        int roll = random.Next(total);
        foreach (var k in keys)
        {
            if (roll < k.Weight) return k;
            roll -= k.Weight;
        }
        return keys[^1];
    }

    private sealed record Key(AnimationState State, MoveAnimation Animation, int Weight, int? ShortcutLength, bool ReplaceAtomic)
    {
        public MoveChoice Choice => new(Animation, ShortcutLength, ReplaceAtomic);
    }
}
