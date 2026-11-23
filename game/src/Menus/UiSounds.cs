using System;
using Godot;
using OniNextgen.Simulation;

namespace OniNextgen.Game.Menus;

/// <summary>
/// The menus' sounds (the ruling "Menu sounds"): three short tones synthesised at start-up, nothing from the data — a
/// 25 ms tick when the focus moves, a 60 ms rising click on accept and a 50 ms falling one on back. They play on the
/// Effects bus at the effects volume × the master volume of <see cref="Settings"/>, read on every play (so a change
/// applies at once); <c>--mute</c> mutes them with everything else.
/// </summary>
public static class UiSounds
{
    private const int MixRate = 22050;

    private static AudioStreamPlayer? _focus, _accept, _back;
    private static Settings? _settings;

    /// <summary>Creates the players under <paramref name="parent"/>; until then every sound is a no-op.</summary>
    public static void Attach(Node parent, Settings settings)
    {
        _settings = settings;
        string bus = SoundPlayer.BusNames[SoundBus.Effects];
        AudioStreamPlayer Make(string name, AudioStreamWav stream)
        {
            var player = new AudioStreamPlayer { Name = GodotNames.Of(name), Stream = stream, Bus = GodotNames.Of(bus) };
            parent.AddChild(player);
            return player;
        }
        _focus = Make("UiFocus", Tone(0.025f, 2400, 2000, 0.22f));
        _accept = Make("UiAccept", Tone(0.06f, 880, 1320, 0.3f));
        _back = Make("UiBack", Tone(0.05f, 700, 440, 0.26f));
    }

    public static void Focus() => Play(_focus);

    public static void Accept() => Play(_accept);

    public static void Back() => Play(_back);

    private static void Play(AudioStreamPlayer? player)
    {
        if (player is null || _settings is null || !player.IsInsideTree()) return;
        float volume = _settings.MasterVolume * _settings.EffectsVolume;
        if (volume <= 0) return;
        player.VolumeDb = Mathf.LinearToDb(volume);
        player.Play();
    }

    /// <summary>A sine gliding from <paramref name="startHz"/> to <paramref name="endHz"/> with a 2 ms attack and an exponential decay; 16-bit mono.</summary>
    private static AudioStreamWav Tone(float seconds, float startHz, float endHz, float amplitude)
    {
        int count = (int)(seconds * MixRate);
        var data = new byte[count * 2];
        double phase = 0;
        for (int i = 0; i < count; i++)
        {
            double t = (double)i / count;
            phase += 2 * Math.PI * (startHz + (endHz - startHz) * t) / MixRate;
            double envelope = Math.Min(1, i / (0.002 * MixRate)) * Math.Exp(-4 * t);
            short sample = (short)(Math.Sin(phase) * envelope * amplitude * short.MaxValue);
            data[2 * i] = (byte)sample;
            data[2 * i + 1] = (byte)(sample >> 8);
        }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = MixRate, Stereo = false, Data = data };
    }
}
