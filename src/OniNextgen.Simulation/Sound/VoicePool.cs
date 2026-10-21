using OniNextgen.Formats.Templates;

namespace OniNextgen.Simulation;

/// <summary>
/// R-SndVoices as pure logic for the sound player (sound.md §6.1): a fixed number of voices (32: modern hardware; the
/// original had about 16, split by channel count; ours is one pool). A new sound takes, in order: a free voice; the
/// voice playing the lowest priority below its own (stopping it); a voice of lower or equal priority whose volume is
/// at most 0.1; the quietest voice of lower or equal priority. Otherwise it does not play (null). Dialogue, music and
/// script ambients are asked for at Highest, so nothing lower ever takes their voice; music and script ambients also
/// keep theirs (<c>keep</c>: never taken while busy, ours), since the player does not restart a slot whose voice went.
/// </summary>
public sealed class VoicePool
{
    /// <summary>A voice this quiet may be taken by an equal priority [L].</summary>
    public const float QuietVolume = 0.1f;

    private readonly (bool Busy, SoundPriority Priority, int Channels, float Volume, bool Kept)[] _voices;

    public VoicePool(int voices = 32) => _voices = new (bool, SoundPriority, int, float, bool)[voices];

    public int Count => _voices.Length;

    /// <summary>The voices playing now.</summary>
    public int Busy => _voices.Count(v => v.Busy);

    /// <summary>
    /// A voice for a sound (the one it replaces, if any, must be stopped by the caller), or null; a <paramref name="keep"/>
    /// voice is never taken from its sound.
    /// </summary>
    public int? Take(SoundPriority priority, int channels, float volume, bool keep = false)
    {
        int? chosen = Free();
        chosen ??= Best(i => _voices[i].Priority < priority, (a, b) => _voices[a].Priority != _voices[b].Priority
            ? _voices[a].Priority < _voices[b].Priority
            : _voices[a].Volume < _voices[b].Volume);
        chosen ??= Best(i => _voices[i].Priority <= priority && _voices[i].Volume <= QuietVolume, (a, b) => _voices[a].Volume < _voices[b].Volume);
        chosen ??= Best(i => _voices[i].Priority <= priority, (a, b) => _voices[a].Volume < _voices[b].Volume);
        if (chosen is { } voice) _voices[voice] = (true, priority, channels, volume, keep);
        return chosen;
    }

    /// <summary>The voice's sound ended or was stopped.</summary>
    public void Release(int voice) => _voices[voice] = default;

    /// <summary>The voice's current volume changed (fades, distance).</summary>
    public void SetVolume(int voice, float volume)
    {
        if (_voices[voice].Busy) _voices[voice].Volume = volume;
    }

    public SoundPriority PriorityOf(int voice) => _voices[voice].Priority;

    private int? Free()
    {
        for (int i = 0; i < _voices.Length; i++)
            if (!_voices[i].Busy) return i;
        return null;
    }

    /// <summary>The busy voice passing <paramref name="allowed"/> that is <paramref name="better"/> than every other (first on ties).</summary>
    private int? Best(Func<int, bool> allowed, Func<int, int, bool> better)
    {
        int? best = null;
        for (int i = 0; i < _voices.Length; i++)
            if (_voices[i].Busy && !_voices[i].Kept && allowed(i) && (best is null || better(i, best.Value))) best = i;
        return best;
    }
}
