using System.Numerics;

namespace OniNextgen.Simulation;

/// <summary>The mixer bus a sound plays on (spec §3.5; the volumes in the settings file).</summary>
public enum SoundBus { Effects, Dialogue, Music }

/// <summary>
/// What a <see cref="SoundCue"/> asks the sound player to do. <see cref="Callout"/>: an AI's vocalisation line (R-Callouts),
/// on the dialogue bus in a voice of its own per speaker (<see cref="SoundCue.Slot"/>: the speaker's fighter id).
/// </summary>
public enum SoundCueKind { Impulse, AmbientStart, AmbientStop, AmbientVolume, DialogueStart, DialogueStop, Callout }

/// <summary>
/// One sound request of a tick (the ruling "Audio split", R-SndRng, R-SndTicks): the world only says what starts,
/// stops or changes; Godot realises it (permutations, pitch, voices, segments) with its own random numbers.
/// <see cref="Name"/> is an impulse or ambient record name; <see cref="Position"/> is world space in Oni units (null:
/// unpositioned); <see cref="Volume"/> the call's volume (for AmbientVolume the target); <see cref="FadeSeconds"/> the
/// ramp of an AmbientVolume (0: at once). <see cref="Slot"/> names the playing thing a later cue refers to: script
/// ambient slots 0–15, a laser trigger's hum <see cref="LaserSlotBase"/> + index, a particle's ambient
/// <see cref="ParticleSlotBase"/> + its id, −1 for impulses and dialogue. <see cref="Tick"/> is the world tick it was
/// cued on; <see cref="Silent"/> marks cues of a skipped span (R-SKIP-SOUND: they change state but play nothing).
/// </summary>
public readonly record struct SoundCue(SoundCueKind Kind, string Name, Vector3? Position, float Volume, float FadeSeconds,
    SoundBus Bus, int Slot, int Tick, bool Silent)
{
    /// <summary>Script ambient and music slots (sound.md §6.5).</summary>
    public const int ScriptSlots = 16;

    public const int LaserSlotBase = 1000;

    /// <summary>A turret's hum: this + its index.</summary>
    public const int TurretSlotBase = 2000;
    public const int ParticleSlotBase = 1 << 20;

    /// <summary>An unpositioned or positioned one-shot on the effects bus.</summary>
    public static SoundCue Impulse(string name, Vector3? at, float volume = 1) =>
        new(SoundCueKind.Impulse, name, at, volume, 0, SoundBus.Effects, -1, 0, false);

    /// <summary>A looping ambient started in <paramref name="slot"/>.</summary>
    public static SoundCue AmbientStart(string name, Vector3? at, int slot, float volume = 1, SoundBus bus = SoundBus.Effects) =>
        new(SoundCueKind.AmbientStart, name, at, volume, 0, bus, slot, 0, false);

    /// <summary>The ambient in <paramref name="slot"/> stops (its segment ends, then the out sound plays).</summary>
    public static SoundCue AmbientStop(string name, int slot, SoundBus bus = SoundBus.Effects) =>
        new(SoundCueKind.AmbientStop, name, null, 0, 0, bus, slot, 0, false);
}

/// <summary>
/// R-SoundEvents: a positional sound started somewhere (its silent radius in world units) on a tick: what 5b's AI
/// hearing will listen to. Nothing reads it in 5a.
/// </summary>
public readonly record struct SoundEvent(Vector3 Position, float Radius, int Tick, string Name);

/// <summary>Where the fight and the particles send their sound requests (the level's <see cref="SoundState"/>).</summary>
public interface ISoundSink
{
    /// <summary>Takes a cue; the sink stamps its tick and silence.</summary>
    void Cue(SoundCue cue);
}
