using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// A sound group's pick for the sound player (sound.md §6.2, §6.4; R-SndRng): a permutation by weight (uniform integer
/// in [0, total weight], the first permutation whose running weight reaches it; PreventRepeat rolls again on the
/// group's previous pick, at most <see cref="AmbientPlayback.MaxRolls"/> rolls), then its volume (random in the
/// permutation's range × the group's volume) and pitch (random in range × the group's pitch), each factor clamped to
/// [0, 2]. The random numbers are the player's own; nothing here touches the world.
/// </summary>
public sealed class GroupPicker(SoundLibrary library, Random random)
{
    private readonly Dictionary<string, int> _lastPick = new(StringComparer.Ordinal);

    /// <summary>The group of that name (case ignored), null for none or a missing one.</summary>
    public SoundGroup? Group(string? name) => string.IsNullOrEmpty(name) ? null : library.Group(name);

    /// <summary>A weighted pick of the named group (null: no such group or no permutation).</summary>
    public (SoundGroup Group, SoundPermutation Permutation)? Pick(string? groupName)
    {
        if (Group(groupName) is not { Permutations.Count: > 0 } group) return null;
        int total = group.Permutations.Sum(p => p.Weight);
        int index = 0;
        for (int roll = 0; roll < AmbientPlayback.MaxRolls; roll++)
        {
            int target = random.Next(total + 1), sum = 0;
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
        return (group, group.Permutations[index]);
    }

    /// <summary>The volume of one play of the permutation: random in its range × the group's volume (each at most 2).</summary>
    public float Volume(SoundGroup group, SoundPermutation permutation) =>
        Factor(Between(permutation.MinVolume, permutation.MaxVolume)) * Factor(group.Volume);

    /// <summary>The pitch of one play of the permutation: random in its range × the group's pitch (each at most 2).</summary>
    public float Pitch(SoundGroup group, SoundPermutation permutation) =>
        Factor(Between(permutation.MinPitch, permutation.MaxPitch)) * Factor(group.Pitch);

    private float Between(float min, float max) => max <= min ? min : min + (max - min) * random.NextSingle();

    private static float Factor(float value) => Math.Clamp(value, 0, 2);
}
