using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>Where an ambient's playback is (sound.md §6.5).</summary>
public enum AmbientStage { In, Body, Out, Done }

/// <summary>
/// R-Ambient as pure logic for the sound player (sound.md §6.4, §6.5): which sample each track plays next. The in
/// sound plays once on track 1; the body loops base track 1 (and base track 2 on track 2), each segment a new weighted
/// pick (uniform integer in [0, total weight], the first permutation whose running weight reaches it; PreventRepeat
/// rolls again on the last pick, at most 10 rolls); with PlayOnce each base track plays one segment, then the out
/// sound; <see cref="Stop"/> ends the looping after the current segment (with InterruptTracksOnStop at once), then the
/// out sound plays on track 1. Detail sounds come every [min, max] seconds. The random numbers are the player's own
/// (R-SndRng): nothing here touches the world.
/// </summary>
public sealed class AmbientPlayback
{
    /// <summary>A PreventRepeat group rolls at most this many times [L].</summary>
    public const int MaxRolls = 10;

    private readonly SoundLibrary _library;
    private readonly Random _random;
    private readonly Dictionary<string, int> _lastPick = new(StringComparer.Ordinal);
    private bool _played1, _played2;

    public AmbientPlayback(AmbientSound ambient, SoundLibrary library, Random random)
    {
        Ambient = ambient;
        _library = library;
        _random = random;
        Stage = Group(ambient.In) is not null ? AmbientStage.In : AmbientStage.Body;
    }

    public AmbientSound Ambient { get; }
    public AmbientStage Stage { get; private set; }

    /// <summary>Stop was asked (the body is not looped any more).</summary>
    public bool Stopping { get; private set; }

    public bool Done => Stage == AmbientStage.Done;

    /// <summary>
    /// The sample track 1 or 2 plays next, as its current segment ends (null: the track has nothing more; a pick
    /// whose sample is missing plays nothing that time, R-SndMissing: the caller checks <see cref="SoundLibrary.HasSample"/>).
    /// </summary>
    public string? Next(int track)
    {
        if (track == 2)
        {
            if (Stage != AmbientStage.Body || Stopping || Ambient.Flags.HasFlag(AmbientFlags.PlayOnce) && _played2) return null;
            _played2 = true;
            return Pick(Ambient.Base2);
        }
        switch (Stage)
        {
            case AmbientStage.In:
                Stage = AmbientStage.Body;
                return Pick(Ambient.In);
            case AmbientStage.Body:
                bool once = Ambient.Flags.HasFlag(AmbientFlags.PlayOnce);
                if (!Stopping && !(once && _played1) && Group(Ambient.Base1) is not null)
                {
                    _played1 = true;
                    return Pick(Ambient.Base1);
                }
                return Out();
            case AmbientStage.Out:
                return Out();
            default:
                return null;
        }
    }

    /// <summary>The script's stop: the body ends after its segment (at once with InterruptTracksOnStop), then the out sound.</summary>
    public void Stop()
    {
        Stopping = true;
        if (Stage == AmbientStage.In || Ambient.Flags.HasFlag(AmbientFlags.InterruptTracksOnStop)) Stage = AmbientStage.Out;
    }

    /// <summary>Whether the body is cut at once by <see cref="Stop"/> (InterruptTracksOnStop).</summary>
    public bool CutsOnStop => Ambient.Flags.HasFlag(AmbientFlags.InterruptTracksOnStop);

    /// <summary>Seconds until the next detail sound, random in [min, max].</summary>
    public float NextDetailSeconds() =>
        Ambient.MinElapsed + (Ambient.MaxElapsed - Ambient.MinElapsed) * _random.NextSingle();

    /// <summary>A detail sound's sample (null: the ambient has none).</summary>
    public string? NextDetail() => Pick(Ambient.Detail);

    /// <summary>The weighted pick of a group's permutation (PreventRepeat rolls again on the last pick).</summary>
    public string? Pick(string? groupName)
    {
        if (Group(groupName) is not { Permutations.Count: > 0 } group) return null;
        int total = group.Permutations.Sum(p => p.Weight);
        int index = 0;
        for (int roll = 0; roll < MaxRolls; roll++)
        {
            int target = _random.Next(total + 1), sum = 0;
            index = group.Permutations.Count - 1;
            for (int i = 0; i < group.Permutations.Count; i++)
            {
                sum += group.Permutations[i].Weight;
                if (sum >= target)
                {
                    index = i;
                    break;
                }
            }
            if (!group.PreventRepeat || group.Permutations.Count < 2 || _lastPick.GetValueOrDefault(group.Name, -1) != index) break;
        }
        _lastPick[group.Name] = index;
        return group.Permutations[index].Sample;
    }

    private string? Out()
    {
        Stage = AmbientStage.Done;
        return Pick(Ambient.Out);
    }

    private SoundGroup? Group(string? name) => string.IsNullOrEmpty(name) ? null : _library.Group(name);
}
