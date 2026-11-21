using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// A lookup result. <see cref="ShortcutLength"/> is the shortcut's blend length when the key came from a shortcut, null
/// for the animation's primary from state.
/// </summary>
public sealed record MoveChoice(MoveAnimation Animation, int? ShortcutLength, bool ReplaceAtomic);

/// <summary>
/// A class's animations (movement, combat and armed) with Oni's (state, type, varient) lookup (docs/formats/movement.md §3): primary keys,
/// shortcut keys (weight 100, "Anything" matches every state), R-Varient filtering and preference, weighted random
/// choice with the caller's seeded RNG, and R-Hole-Type for the settle types. Overlays (recoil, reload, holster, draw,
/// HitOverlay) are kept apart in <see cref="Overlays"/> and found with <see cref="ChooseOverlay"/> by the same rules.
/// </summary>
public sealed class MovementSet
{
    /// <summary>Blend length of a primary-key transition when the outgoing animation sets none [W: "about 8 frames"].</summary>
    public const int DefaultBlend = 8;

    /// <summary>Varient bits a candidate may carry beyond the active ones (R-Varient: Combat is always available).</summary>
    public const AnimationVarient Borrowable = AnimationVarient.Combat;

    private readonly List<Key> _keys;
    private readonly List<Key> _overlayKeys;

    /// <summary>Overlays among <paramref name="animations"/> go to <see cref="Overlays"/>, the rest to <see cref="Animations"/>.</summary>
    public MovementSet(IEnumerable<MoveAnimation> animations)
    {
        var all = animations.ToList();
        Animations = all.Where(a => !a.IsOverlay).ToList();
        Overlays = all.Where(a => a.IsOverlay).ToList();
        _keys = KeysOf(Animations);
        _overlayKeys = KeysOf(Overlays);
    }

    /// <summary>The base animations: everything but overlays.</summary>
    public IReadOnlyList<MoveAnimation> Animations { get; }

    /// <summary>Overlay animations; never candidates of <see cref="Choose"/>.</summary>
    public IReadOnlyList<MoveAnimation> Overlays { get; }

    /// <summary>
    /// A base animation by its TRAM name, with or without the <c>TRAM</c> prefix, ignoring case (<c>chr_animate</c>,
    /// R-Animate); null when the class has none.
    /// </summary>
    public MoveAnimation? Find(string name)
    {
        string full = name.StartsWith("TRAM", StringComparison.OrdinalIgnoreCase) ? name : "TRAM" + name;
        return Animations.FirstOrDefault(a => string.Equals(a.Name, full, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The candidates for (state, type) under the active varient, already narrowed by R-Varient: a candidate's varient must
    /// be a subset of active ∪ Combat; the most bits shared with active win, then the fewest bits outside active.
    /// </summary>
    public IReadOnlyList<MoveChoice> Candidates(AnimationState state, AnimationType type, AnimationVarient active) =>
        Best(Matching(_keys, state, type, active), active).Select(k => k.Choice).ToList();

    /// <summary>One candidate for (state, type), picked with probability weight / Σ weights; null when there is none (a hole).</summary>
    public MoveChoice? Choose(AnimationState state, AnimationType type, AnimationVarient active, Random random) =>
        Pick(Best(Matching(_keys, state, type, active), active), random)?.Choice;

    /// <summary>
    /// An overlay of <paramref name="type"/> for a character in <paramref name="state"/>, by the same rules as
    /// <see cref="Choose"/> (primary and shortcut keys, Anything, R-Varient, weights); null when there is none.
    /// </summary>
    public MoveAnimation? ChooseOverlay(AnimationType type, AnimationState state, AnimationVarient active, Random random) =>
        Pick(Best(Matching(_overlayKeys, state, type, active), active), random)?.Animation;

    /// <summary>
    /// R-Hole-Type: an animation of <paramref name="type"/> ignoring the from state, preferring the type's own loop
    /// (from state = to state = the type's home state, <see cref="HomeState"/>), then any loop of the type. It blends in
    /// over <see cref="DefaultBlend"/> frames like a primary key. R-CutsceneStand: the lying loops (<c>KONCOMfallen_back</c>,
    /// <c>_front</c>) are Combat Stand loops too, but not the Stand's own: in combat mode a stand from a run drew them
    /// as often as the combat idles.
    /// </summary>
    public MoveChoice? ChooseIgnoringState(AnimationType type, AnimationVarient active, Random random)
    {
        var all = Animations.Where(a => a.Type == type && Allowed(a.Varient, active))
            .Select(a => new Key(a.FromState, a, a.Weight, null, false)).ToList();
        var loops = all.Where(k => k.Animation.FromState == k.Animation.ToState).ToList();
        var home = HomeState(type) is { } state ? loops.Where(k => k.Animation.ToState == state).ToList() : new List<Key>();
        return Pick(Best(home.Count > 0 ? home : loops.Count > 0 ? loops : all, active), random)?.Choice;
    }

    /// <summary>The state a settle type's own loop stays in: Standing for Stand, Crouch for Crouch; null for other types.</summary>
    public static AnimationState? HomeState(AnimationType type) => type switch
    {
        AnimationType.Stand => AnimationState.Standing,
        AnimationType.Crouch => AnimationState.Crouch,
        _ => null,
    };

    /// <summary>Blend length of a transition: the shortcut's own length, else the outgoing animation's end interpolation, else 8.</summary>
    public static int BlendLength(MoveChoice choice, MoveAnimation? outgoing) =>
        choice.ShortcutLength ?? (outgoing is { EndInterpolation: > 0 } o ? o.EndInterpolation : DefaultBlend);

    /// <summary>
    /// Varient bits an animation may carry to be loaded: Sprint, Combat, the four weapon bits and (since 5b-1, R-Panic) Panic;
    /// not Shoulder.
    /// </summary>
    public const AnimationVarient Loaded = AnimationVarient.Sprint | AnimationVarient.Combat | WeaponVarients.Mask | AnimationVarient.Panic;

    /// <summary>
    /// The class's animations from its merged collection (decodes each TRAM, so the collection's files must still be
    /// open): every type, movement, combat and armed alike, overlays included (they go to <see cref="Overlays"/>).
    /// Varients with bits outside <see cref="Loaded"/> (shoulder) are left out. <paramref name="cache"/> shares
    /// decoded animations between the classes of one load.
    /// </summary>
    public static MovementSet Load(AnimationSet set, IDictionary<InstanceRef, Animation>? cache = null)
    {
        cache ??= new Dictionary<InstanceRef, Animation>();
        var moves = new List<MoveAnimation>();
        foreach (var entry in set.Entries)
        {
            if ((entry.Varient & ~Loaded) != 0) continue;
            if (!cache.TryGetValue(entry.Instance, out var animation))
                cache[entry.Instance] = animation = AnimationLoader.Load(entry.Instance);
            moves.Add(MoveAnimation.FromAnimation(animation, entry.Weight, LinkNames(entry.Instance, entry.Header.DirectAnimations)));
        }
        return new MovementSet(moves);
    }

    /// <summary>The short names a TRAM's raw direct links point at (placeholders keep their names).</summary>
    private static IReadOnlyList<string> LinkNames(InstanceRef tram, int[] links)
    {
        var names = new List<string>();
        foreach (int link in links)
        {
            if (link == 0 || (link & 0xFF) != 1) continue;
            int index = (int)((uint)link >> 8);
            if (index >= tram.File.Instances.Count || tram.File.Instances[index].Name is not { } name) continue;
            names.Add(name.StartsWith("TRAM", StringComparison.Ordinal) ? name[4..] : name);
        }
        return names;
    }

    private static List<Key> KeysOf(IEnumerable<MoveAnimation> animations)
    {
        var keys = new List<Key>();
        foreach (var a in animations)
        {
            if (a.FromState != AnimationState.None) keys.Add(new Key(a.FromState, a, a.Weight, null, false));
            foreach (var s in a.Shortcuts)
                if (s.FromState != a.FromState) keys.Add(new Key(s.FromState, a, 100, s.Length, s.ReplaceAtomic));
        }
        return keys;
    }

    /// <summary>
    /// Keys for (state, type) whose varient is allowed. An "Anything" shortcut answers only when no key names the state
    /// itself (R-Anything): FlyingForward gets jump_fw_idle, not the generic jump_idle.
    /// </summary>
    private static List<Key> Matching(List<Key> keys, AnimationState state, AnimationType type, AnimationVarient active)
    {
        var exact = keys.Where(k => k.Animation.Type == type && k.State == state && Allowed(k.Animation.Varient, active)).ToList();
        return exact.Count > 0
            ? exact
            : keys.Where(k => k.Animation.Type == type && k.State == AnimationState.Anything && Allowed(k.Animation.Varient, active)).ToList();
    }

    private static bool Allowed(AnimationVarient candidate, AnimationVarient active) =>
        (candidate & ~(active | Borrowable)) == 0;

    /// <summary>
    /// R-Varient's preference. A shared weapon bit counts twice (R-WeaponVarient): an armed fighter in combat mode
    /// (RightPistol | Combat) takes KONPISidle1 over KONCOMidle1, and Combat moves only where no armed one exists.
    /// </summary>
    private static List<Key> Best(List<Key> keys, AnimationVarient active)
    {
        if (keys.Count <= 1) return keys;
        int Shared(Key k) => BitOperations.PopCount((uint)(k.Animation.Varient & active))
                             + BitOperations.PopCount((uint)(k.Animation.Varient & active & WeaponVarients.Mask));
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

/// <summary>
/// The four weapon varient bits (docs/formats/weapons.md §2.1, §3): a pistol or rifle in the right or the left hand.
/// Only ninjas hold weapons in the left hand.
/// </summary>
public static class WeaponVarients
{
    public const AnimationVarient Mask = AnimationVarient.RightPistol | AnimationVarient.LeftPistol
                                         | AnimationVarient.RightRifle | AnimationVarient.LeftRifle;

    /// <summary>The varient bit of a weapon kind held in the class's weapon hand.</summary>
    public static AnimationVarient For(bool rifle, bool leftHanded) => (rifle, leftHanded) switch
    {
        (false, false) => AnimationVarient.RightPistol,
        (false, true) => AnimationVarient.LeftPistol,
        (true, false) => AnimationVarient.RightRifle,
        _ => AnimationVarient.LeftRifle,
    };

    /// <summary>Swaps the Left and Right weapon bits, keeping the others (R-DisarmHand: every disarm target is Right*).</summary>
    public static AnimationVarient Mirror(AnimationVarient varient)
    {
        var rest = varient & ~Mask;
        if ((varient & AnimationVarient.RightPistol) != 0) rest |= AnimationVarient.LeftPistol;
        if ((varient & AnimationVarient.LeftPistol) != 0) rest |= AnimationVarient.RightPistol;
        if ((varient & AnimationVarient.RightRifle) != 0) rest |= AnimationVarient.LeftRifle;
        if ((varient & AnimationVarient.LeftRifle) != 0) rest |= AnimationVarient.RightRifle;
        return rest;
    }

    public static bool IsRifle(AnimationVarient varient) =>
        (varient & (AnimationVarient.RightRifle | AnimationVarient.LeftRifle)) != 0;
}
