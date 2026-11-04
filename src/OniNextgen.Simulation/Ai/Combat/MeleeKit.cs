using System.Runtime.CompilerServices;
using OniNextgen.Formats.Templates;
using S = OniNextgen.Formats.Templates.AnimationState;

namespace OniNextgen.Simulation;

/// <summary>What a compiled technique is, from its moves and their animations (ai.md §4.2 "Compiling a profile").</summary>
[Flags]
public enum TechniqueTraits
{
    None = 0,
    Damaging = 1,
    Throw = 2,
    Dodge = 4,
    Unblockable = 8,
    Staggers = 16,
    BlockStuns = 32,
    HitsHigh = 64,
    HitsLow = 128,
    ThrowFromFront = 256,
    ThrowFromBehind = 512,
    Disarm = 1024,
    NeedsToken = 2048,
    FromFallen = 4096,
    Jumps = 8192,
}

/// <summary>The MELE list a technique came from: actions (OniSplit's Attacks), reactions (Evades), spacing (Maneuvers).</summary>
public enum MeleeList { Action, Reaction, Spacing }

/// <summary>One move compiled against a class: its input (null: plain movement) and the animation the lookup finds (null: none needed).</summary>
public sealed record CompiledMove(MeleeMove Source, MeleeInput? Input, MoveAnimation? Animation)
{
    public override string ToString() => Source.ToString();
}

/// <summary>
/// One technique compiled against a class (ai.md §4.2 "Compiling a profile"). <see cref="Index"/> is its place in the
/// profile's techniques taken in list order (actions, reactions, spacing), unique within the profile. The figures
/// describe its first damaging move (the first attack move with damage, or the first throw): <see cref="Reach"/> the
/// attack ring's reach towards the attack's direction (throws: the throw distance), <see cref="IdealRange"/> the
/// distance from the target at which that move should start (reach + <see cref="SparringBrain.TargetRadius"/>;
/// throws: the throw distance), <see cref="FirstActiveFrame"/> its first active frame, <see cref="LeadDistance"/> its
/// forward root motion up to that frame (already inside the ring's reach, which is measured from where the animation
/// starts, combat.md §2), <see cref="ThrowDistance"/> the range of its throw move, if any, wherever it stands (0: none);
/// <see cref="MaxDamage"/> is the largest part
/// damage of all its attack moves, or a throw's damage to the target.
/// </summary>
public sealed record CompiledTechnique(MeleeTechnique Source, int Index, MeleeList List, TechniqueTraits Traits,
    IReadOnlyList<CompiledMove> Moves, int MaxDamage, float Reach, float IdealRange, int FirstActiveFrame, float LeadDistance,
    float ThrowDistance)
{
    public string Name => Source.Name;

    public bool Has(TechniqueTraits trait) => (Traits & trait) != 0;

    /// <summary>The index of the first damaging move (an attack with damage or a throw), −1 when none.</summary>
    public int FirstDamagingMove
    {
        get
        {
            for (int i = 0; i < Moves.Count; i++)
                if (IsDamaging(Moves[i])) return i;
            return -1;
        }
    }

    internal static bool IsDamaging(CompiledMove m) =>
        m.Source.Kind == MeleeMoveKind.Throw
        || ((m.Source.Kind == MeleeMoveKind.Attack || IsWave(m)) && m.Animation is { } a && a.Attacks.Any(p => p.Damage > 0));

    /// <summary>A BarabasWave maneuver: an attack in all but its kind (its P0 is the range it is used within).</summary>
    internal static bool IsWave(CompiledMove m) => m.Source.Kind == MeleeMoveKind.Maneuver && m.Source.Name == "BarabasWave";

    public override string ToString() => Name;
}

/// <summary>
/// One MELE profile compiled against one class's animations (ai.md §4.2 "Compiling a profile"): every technique whose
/// moves the class can perform, in profile order, with its traits and figures; a technique with a move the class
/// cannot perform (or a move the table does not know) is dropped. <see cref="None"/> stands for an AI without a profile.
/// </summary>
public sealed class MeleeKit
{
    /// <summary>The kit of an AI without a melee profile (melee id −1 or unknown): none.</summary>
    public static readonly MeleeKit? None = null;

    private MeleeKit(MeleeProfile profile, IReadOnlyList<CompiledTechnique> actions, IReadOnlyList<CompiledTechnique> reactions,
        IReadOnlyList<CompiledTechnique> spacing, int dropped)
    {
        Profile = profile;
        Actions = actions;
        Reactions = reactions;
        Spacing = spacing;
        Dropped = dropped;
    }

    public MeleeProfile Profile { get; }
    public IReadOnlyList<CompiledTechnique> Actions { get; }
    public IReadOnlyList<CompiledTechnique> Reactions { get; }
    public IReadOnlyList<CompiledTechnique> Spacing { get; }

    /// <summary>How many techniques were dropped because the class cannot perform one of their moves.</summary>
    public int Dropped { get; }

    /// <summary>
    /// Compiles <paramref name="profile"/> against <paramref name="moves"/> (the AI's own class, whatever class the profile
    /// was made for). The techniques it drops are named in one warning (each with its first move the class cannot
    /// perform); no warning when nothing is dropped.
    /// </summary>
    public static MeleeKit Compile(MeleeProfile profile, MovementSet moves, Action<string>? warn = null)
    {
        var lists = new[] { (profile.Actions, MeleeList.Action), (profile.Reactions, MeleeList.Reaction), (profile.Spacing, MeleeList.Spacing) };
        var compiled = new List<CompiledTechnique>[3];
        var dropped = new List<string>();
        int index = 0;
        for (int l = 0; l < lists.Length; l++)
        {
            compiled[l] = new List<CompiledTechnique>();
            foreach (var technique in lists[l].Item1)
            {
                var (t, broken) = CompileTechnique(technique, index++, lists[l].Item2, moves);
                if (t is not null) compiled[l].Add(t);
                else dropped.Add($"'{technique.Name}' ({broken})");
            }
        }
        if (dropped.Count > 0)
            warn?.Invoke($"melee profile {profile.Id} {profile.Name}: dropped {dropped.Count} technique(s) the class cannot perform: {string.Join(", ", dropped)}");
        return new MeleeKit(profile, compiled[0], compiled[1], compiled[2], dropped.Count);
    }

    private static (CompiledTechnique?, string Broken) CompileTechnique(MeleeTechnique technique, int index, MeleeList list, MovementSet set)
    {
        var moves = new List<CompiledMove>();
        if (technique.Moves.Count == 0) return (null, "no moves");   // MURO_Final's "Untitled Technique": there is nothing to carry out
        foreach (var move in technique.Moves)
        {
            var input = MeleeMoveTable.Required(move, out bool known);
            if (!known) return (null, move.Name);
            MoveAnimation? animation = null;
            if (input is { } i && (animation = Lookup(set, i)) is null) return (null, move.Name);
            moves.Add(new CompiledMove(move, input, animation));
        }
        return (Describe(technique, index, list, moves, set), "");
    }

    /// <summary>The animation the controller's lookup finds for <paramref name="input"/> (the first candidate), null when none.</summary>
    private static MoveAnimation? Lookup(MovementSet set, MeleeInput input)
    {
        var candidates = set.Candidates(input.From, input.Type, AnimationVarient.Combat);
        if (candidates.Count == 0 && input.From == S.FallenBack) candidates = set.Candidates(S.FallenFront, input.Type, AnimationVarient.Combat);
        return candidates.Count > 0 ? candidates[0].Animation : null;
    }

    private static CompiledTechnique Describe(MeleeTechnique technique, int index, MeleeList list, List<CompiledMove> moves, MovementSet set)
    {
        var traits = TechniqueTraits.None;
        int maxDamage = 0;
        foreach (var m in moves)
        {
            switch (m.Source.Kind)
            {
                case MeleeMoveKind.Attack or MeleeMoveKind.Maneuver when m.Animation is { } a && (m.Source.Kind == MeleeMoveKind.Attack || CompiledTechnique.IsWave(m)):
                    if (a.Attacks.Any(p => p.Damage > 0))
                    {
                        traits |= TechniqueTraits.Damaging;
                        maxDamage = Math.Max(maxDamage, a.Attacks.Max(p => p.Damage));
                    }
                    break;
                case MeleeMoveKind.Throw:
                    traits |= TechniqueTraits.Throw;
                    string name = m.Source.Name;
                    if (name.Contains("_Front", StringComparison.Ordinal)) traits |= TechniqueTraits.ThrowFromFront;
                    if (name.Contains("_Behind", StringComparison.Ordinal)) traits |= TechniqueTraits.ThrowFromBehind;
                    if (name.Contains("Disarm", StringComparison.Ordinal)) traits |= TechniqueTraits.Disarm;
                    maxDamage = Math.Max(maxDamage, ThrowDamage(set, m.Animation));
                    break;
                case MeleeMoveKind.Evade:
                    traits |= TechniqueTraits.Dodge;
                    break;
            }
            if (m.Input is { } i && (i.Jump || CharacterController.Group(i.From) == CharacterController.StateGroup.Air)) traits |= TechniqueTraits.Jumps;
        }
        if (moves.Count > 0 && moves[0].Input is { From: S.FallenBack }) traits |= TechniqueTraits.FromFallen;
        if ((traits & (TechniqueTraits.Damaging | TechniqueTraits.Throw)) != 0) traits |= TechniqueTraits.NeedsToken;

        float reach = 0, ideal = 0, lead = 0;
        int firstActive = 0;
        float throwDistance = moves.FirstOrDefault(m => m.Source.Kind == MeleeMoveKind.Throw)?.Animation?.Throw?.Distance ?? 0;
        var first = moves.FirstOrDefault(CompiledTechnique.IsDamaging);
        if (first is { Source.Kind: MeleeMoveKind.Throw }) reach = ideal = throwDistance;
        else if (first is { Animation: { } attack, Input: { } input })
        {
            var parts = attack.Attacks.Where(p => p.Damage > 0).ToList();
            if (parts.Any(p => (p.Flags & AttackFlags.Unblockable) != 0)) traits |= TechniqueTraits.Unblockable;
            if (parts.Any(p => p.StaggerLength > 0)) traits |= TechniqueTraits.Staggers;
            if (parts.Any(p => p.StunLength >= BlockStunLength)) traits |= TechniqueTraits.BlockStuns;
            if (parts.Any(p => (p.Flags & AttackFlags.High) != 0)) traits |= TechniqueTraits.HitsHigh;
            if (parts.Any(p => (p.Flags & AttackFlags.Low) != 0)) traits |= TechniqueTraits.HitsLow;
            firstActive = parts.Min(p => p.Start);
            for (int f = 0; f < Math.Min(firstActive, attack.Velocities.Length); f++) lead += attack.Velocities[f].Y;
            reach = CompiledTechnique.IsWave(first) ? first.Source.P0 : RingReach(attack, DirectionDegrees(input.Direction));
            ideal = reach + SparringBrain.TargetRadius;
        }
        return new CompiledTechnique(technique, index, list, traits, moves, maxDamage, reach, ideal, firstActive, lead, throwDistance);
    }

    /// <summary>A blocked part's stun of at least this many frames is "block stun" (combat.md §1, the profiles' BlockedButHasBlockstun).</summary>
    public const int BlockStunLength = 15;

    /// <summary>The ring direction (degrees, counter-clockwise from the front, combat.md §2) of a facing-relative attack direction.</summary>
    public static float DirectionDegrees(MoveDirection direction) => direction switch
    {
        MoveDirection.Left => 90,
        MoveDirection.Back => 180,
        MoveDirection.Right => 270,
        _ => 0,
    };

    /// <summary>
    /// The attack ring's reach towards <paramref name="degrees"/>: the largest of the three 10° sectors around it; the
    /// max reach when the ring is empty or those sectors are (an attack whose ring misses its own direction).
    /// </summary>
    public static float RingReach(MoveAnimation attack, float degrees)
    {
        var ring = attack.AttackRing;
        if (ring.Count != 36) return attack.MaxReach;
        int centre = (int)MathF.Round(degrees / 10) % 36;
        float best = 0;
        for (int d = -1; d <= 1; d++) best = Math.Max(best, ring[(centre + d + 36) % 36]);
        return best > 0 ? best : attack.MaxReach;
    }

    /// <summary>A throw's damage: the self-damage of the target animation the thrower's set holds for it (the largest of its candidates).</summary>
    private static int ThrowDamage(MovementSet set, MoveAnimation? thrower)
    {
        if (thrower?.Throw is not { } info) return 0;
        return set.Candidates(S.Standing, info.TargetType, AnimationVarient.Combat)
            .Select(c => c.Animation.SelfDamage.Sum(d => d.Damage)).DefaultIfEmpty(0).Max();
    }
}

/// <summary>
/// Compiled kits shared per (profile, class move set) for the life of the move set (ai.md §4.2): every AI of one class
/// with one profile uses the same kit, and the compile warning is given once per pair.
/// </summary>
public static class MeleeKits
{
    private static readonly ConditionalWeakTable<MovementSet, Dictionary<MeleeProfile, MeleeKit>> Cache = new();

    public static MeleeKit For(MeleeProfile profile, MovementSet moves, Action<string>? warn = null)
    {
        var kits = Cache.GetValue(moves, _ => new Dictionary<MeleeProfile, MeleeKit>(ReferenceEqualityComparer.Instance));
        lock (kits)
        {
            if (!kits.TryGetValue(profile, out var kit)) kits[profile] = kit = MeleeKit.Compile(profile, moves, warn);
            return kit;
        }
    }
}
