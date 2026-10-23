using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// What a hearer made of a noise (R-Hearing): the contact it posts, of <see cref="Kind"/> and <see cref="Strength"/>, at
/// <see cref="Where"/>, about <see cref="About"/> (null: the anonymous sound contact).
/// </summary>
public readonly record struct HeardNoise(AiNoise Noise, ContactKind Kind, ContactStrength Strength, Vector3 Where, Fighter? About);

/// <summary>
/// R-Hearing with the interim rule (ruling "Interim hearing", ai.md §2.2; 5b-2 swaps in the room-graph path distance).
/// A noise reaches a hearer when the straight distance from the noise to its feet, multiplied by the distance factor of
/// every closed door (<see cref="DoorState.Closed"/>) the segment from the noise to its eye crosses, is at most the
/// noise's radius × the hearer's acuity; walls do not block. A closed door whose class does not let the noise's type
/// through (every door class of levels 1–4: gunshots only, at double length) stops it. A heard noise posts up to two
/// contacts [L]: on its cause at the cause's place (definite for a melee or gunshot noise within
/// <see cref="AiKnowledge.DefiniteSoundDistance"/> of the hearer's eye, else strong; anonymous at the noise when it has no
/// cause or the cause left the world), and a strong one on its second character (the victim) at the victim's place. The
/// hearer never posts a contact on itself, and nobody on a dead character [L]. Which of these contacts the AI then
/// cares about (hostility, ignore-player, the 6-in-240 promotion of unimportant noises, <see cref="UnimportantCounter"/>)
/// is the AI system's business.
/// </summary>
public static class AiHearing
{
    /// <summary>The contact kind of a noise type.</summary>
    public static ContactKind KindOf(AiSoundType type) => type switch
    {
        AiSoundType.Unimportant => ContactKind.UnimportantSound,
        AiSoundType.Interesting => ContactKind.InterestingSound,
        AiSoundType.Danger => ContactKind.DangerSound,
        AiSoundType.Melee => ContactKind.MeleeSound,
        _ => ContactKind.GunshotSound,
    };

    /// <summary>
    /// The noise's effective distance to <paramref name="hearer"/>: from the noise to its feet, times the distance factor
    /// of each closed door between the noise and its eye; null when such a door stops the noise.
    /// </summary>
    public static float? Reach(AiNoise noise, Fighter hearer, IReadOnlyList<DoorState> doors)
    {
        float distance = Vector3.Distance(noise.Position, hearer.Position);
        var eye = AiVision.Eye(hearer);
        foreach (var door in doors)
        {
            if (!door.Closed || !door.Crosses(noise.Position, eye)) continue;
            if (door.Door.Class is not { } doorClass || !doorClass.Passes(noise.Type)) return null;
            if (doorClass.AiSoundDistanceFactor is not { } factor) return null;
            distance *= factor;
        }
        return distance;
    }

    /// <summary>The contacts <paramref name="hearer"/> (of acuity <paramref name="acuity"/>) gets from the noise, cause first; empty when unheard.</summary>
    public static IReadOnlyList<HeardNoise> Hear(AiNoise noise, Fighter hearer, float acuity, IReadOnlyList<DoorState> doors)
    {
        bool cause = noise.Cause != hearer && noise.Cause is not { Alive: false };
        bool victim = noise.Victim is { Alive: true } v && v != hearer && v != noise.Cause;
        if (!cause && !victim) return Array.Empty<HeardNoise>();
        if (Reach(noise, hearer, doors) is not { } reach || reach > noise.Radius * acuity) return Array.Empty<HeardNoise>();

        var kind = KindOf(noise.Type);
        var heard = new HeardNoise[(cause ? 1 : 0) + (victim ? 1 : 0)];
        int n = 0;
        if (cause)
        {
            bool close = noise.Type is AiSoundType.Melee or AiSoundType.Gunshot
                         && Vector3.Distance(noise.Position, AiVision.Eye(hearer)) < AiKnowledge.DefiniteSoundDistance;
            heard[n++] = new HeardNoise(noise, kind, close ? ContactStrength.Definite : ContactStrength.Strong,
                noise.Cause?.Position ?? noise.Position, noise.Cause);
        }
        if (victim) heard[n] = new HeardNoise(noise, kind, ContactStrength.Strong, noise.Victim!.Position, noise.Victim);
        return heard;
    }
}

/// <summary>
/// R-Hearing's promotion of unimportant noises, per hearer: a run of unimportant noises from one cause (null: noises
/// without a cause), each made within <c>ticks</c> of the one before, becomes one interesting noise on the noise that
/// makes the run <c>count</c> long; then the run starts again. The BSL variables <c>ai2_stopignoring_count</c> (6) and
/// <c>ai2_stopignoring_time</c> (240) give the numbers [L]. (The original counts the gaps, so its promotion comes one
/// noise later, and any other contact on the cause restarts its run [L].)
/// </summary>
public sealed class UnimportantCounter
{
    public const int DefaultCount = 6, DefaultTicks = 240;

    private readonly Dictionary<int, (int Last, int Run)> _runs = new();

    /// <summary>Counts an unimportant noise of <paramref name="cause"/> at <paramref name="clock"/>; true when it is promoted.</summary>
    public bool Count(Fighter? cause, int clock, int count, int ticks)
    {
        int key = cause?.Id ?? -1;
        int run = _runs.TryGetValue(key, out var r) && clock - r.Last < ticks ? r.Run + 1 : 1;
        bool promoted = run >= count;
        _runs[key] = (clock, promoted ? 0 : run);
        return promoted;
    }

    public void Hash(StateHasher hasher)
    {
        hasher.Add(_runs.Count);
        foreach (var (key, (last, run)) in _runs.OrderBy(e => e.Key))
        {
            hasher.Add(key);
            hasher.Add(last);
            hasher.Add(run);
        }
    }
}
