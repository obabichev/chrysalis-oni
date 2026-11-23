using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Simulation;
using NVector3 = System.Numerics.Vector3;

namespace OniNextgen.Game;

/// <summary>
/// Plays a <see cref="LevelWorld"/>'s sounds (milestone 5a spec §3.5, §7.24–§7.27; the ruling "Audio split";
/// sound.md §6, §9). It only reads the world: after every world tick (<see cref="AfterTick"/>) it realises the tick's
/// <see cref="SoundState.Cues"/> — impulses (the alternate-impulse rule, culled beyond the silent radius), dialogue
/// lines, laser and particle ambients — follows the script ambients and music of <see cref="SoundState.Ambients"/>
/// (started when a slot appears, stopped gracefully when it goes, their volume ramps read from the world) and steps the
/// placed sound volumes (<see cref="PlacedVolumeMixer"/>, R-PlacedVolumes) and ambient detail sounds in world ticks
/// (R-SndTicks). Every rendered frame (<see cref="Sync"/>) it moves the listener (R-Listener), feeds the ambients'
/// gapless tracks (R-Ambient: one <see cref="AudioStreamGenerator"/> per track, each segment queued right after the
/// last; a segment of another rate is resampled to the track's) and sets every voice's loudness: master × bus × call ×
/// permutation and group volume × our linear distance factor (R-SndUnits; Godot's own attenuation is off) through
/// R-SndVolume's decibels. At most <see cref="VoiceCount"/> voices with the original's stealing order
/// (<see cref="VoicePool"/>); dialogue, music and script ambients at Highest, placed volumes and detail sounds at Low.
/// Its random numbers are its own (R-SndRng). Silent cues (a skip, R-SKIP-SOUND) play nothing: when a skip begins the
/// dialogue and one-shots stop; music and ambients that started or stopped during it are put right from the world's
/// slots when it ends. The level's sample closure is decoded on a background thread when it attaches.
/// </summary>
public sealed partial class SoundPlayer : Node
{
    /// <summary>R-SndVoices: simultaneous voices.</summary>
    public const int VoiceCount = 32;

    /// <summary>R-Listener: Konoko's head, in units above her feet (times the body scale), while the camera follows her.</summary>
    public const float ListenerHeight = 15;

    /// <summary>How much audio an ambient track keeps queued, in seconds.</summary>
    public const float TrackBufferSeconds = 0.25f;

    /// <summary>The decibels of a silent voice (R-SndVolume's −∞).</summary>
    public const float SilentDb = -80;

    /// <summary>The buses (spec §3.5), each sending to Master.</summary>
    public static readonly IReadOnlyDictionary<SoundBus, string> BusNames = new Dictionary<SoundBus, string>
    {
        [SoundBus.Effects] = "Effects", [SoundBus.Dialogue] = "Dialogue", [SoundBus.Music] = "Music",
    };

    private readonly Random _random = new();
    private readonly VoicePool _pool = new(VoiceCount);
    private readonly Sound?[] _owners = new Sound?[VoiceCount];
    private readonly List<Sound> _oneShots = new();
    private readonly List<Ambient> _ambients = new();
    private readonly Dictionary<int, (string Name, Ambient? Ambient)> _scriptSlots = new();
    private readonly Dictionary<int, Ambient> _slots = new();
    private readonly Dictionary<int, Ambient> _callouts = new();
    private readonly Dictionary<string, Ambient> _placed = new(StringComparer.OrdinalIgnoreCase);
    private LevelWorld? _world;
    private GroupPicker _picker = null!;
    private PlacedVolumeMixer? _mixer;
    private Ambient? _dialogue;
    private AudioListener3D _ear = null!;
    private NVector3 _listener;
    private int _lastTick = -1;
    private bool _skipping;
    private Task? _preload;
    private int _impulses, _lines, _started;
    private bool _frozen;

    /// <summary>The volumes of the settings file.</summary>
    public Settings Settings { get; set; } = new();

    /// <summary>
    /// When set, every ambient started, as <c>SOURCE:NAME</c> (the world's cues: <c>dialogue</c>, <c>callout</c>, <c>slot</c> for lasers, particles and
    /// the game's sounds; <c>script</c> for the script slots; <c>placed</c> for the level's sound volumes, which follow the listener), with the world tick
    /// it started on: saves-check counts a restore's resync with it (Task 12).
    /// </summary>
    public List<(int Tick, string Name)>? Starts { get; set; }

    /// <summary>
    /// The world stands still (Esc's level picker, F8's free camera, a modal screen the scripts opened): every voice,
    /// music included, pauses where it is and no track is fed, so a dialogue line and its subtitle resume together.
    /// A cutscene skip is not a freeze (it silences its own span, R-SKIP-SOUND).
    /// </summary>
    public bool Frozen
    {
        get => _frozen;
        set
        {
            if (_frozen == value) return;
            _frozen = value;
            foreach (var sound in _oneShots) sound.Pause(value);
            foreach (var ambient in _ambients) ambient.Pause(value);
        }
    }

    /// <summary>Voices playing now.</summary>
    public int Playing => _pool.Busy;

    /// <summary>
    /// Creates the Effects, Dialogue and Music buses (once) sending to Master; <paramref name="mute"/> (--mute) mutes
    /// Master, so nothing is heard while the player still runs.
    /// </summary>
    public static void CreateBuses(bool mute)
    {
        foreach (string name in BusNames.Values)
        {
            if (AudioServer.GetBusIndex(name) >= 0) continue;
            int index = AudioServer.BusCount;
            AudioServer.AddBus(index);
            AudioServer.SetBusName(index, name);
            AudioServer.SetBusSend(index, "Master");
        }
        AudioServer.SetBusMute(0, mute);
    }

    public override void _Ready()
    {
        _ear = new AudioListener3D { Name = GodotNames.Of("Listener") };
        AddChild(_ear);
    }

    /// <summary>Starts playing <paramref name="world"/>'s sounds; its level's sample closure decodes in the background.</summary>
    public void Attach(LevelWorld world)
    {
        Detach();
        _world = world;
        _picker = new GroupPicker(world.Data.Sounds, _random);
        _mixer = new PlacedVolumeMixer(world.Data.GameSounds.Placed);
        _lastTick = -1;
        _skipping = false;
        _ear.MakeCurrent();
        var library = world.Data.Sounds;
        var (ambients, impulses) = SoundState.ScriptSounds(world.Data.Scripts);
        var sources = world.Data.GameSounds;
        // The classes' vocalisations too: a shout must not decode its sample in the middle of the blow it goes with.
        var lines = world.Data.Setups.Values.SelectMany(s => s.Ai.Vocalisations.Lines).Where(l => l.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase);
        var closure = library.Closure(ambients.Concat(sources.Placed.Select(p => p.Ambient)).Concat(sources.Ambients).Concat(lines),
            impulses.Concat(sources.Impulses).Concat(EmptyWeaponSounds(world.Data.Armory))).Where(library.HasSample).ToList();
        _preload = Task.Run(() =>
        {
            var clock = Stopwatch.StartNew();
            try
            {
                library.Preload(closure);
                GD.Print($"sound: {closure.Count} samples decoded in {clock.ElapsedMilliseconds} ms");
            }
            catch (ObjectDisposedException)
            {
                // The level was left while decoding.
            }
        });
    }

    /// <summary>The weapons' dry-fire clicks (ONWC EmptyWeaponSound, R-ManualReload): decoded with the level, not on the first click.</summary>
    private static IEnumerable<string> EmptyWeaponSounds(Armory armory) =>
        armory.Weapons.Values.Select(w => w.Data.EmptyWeaponSound).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>Stops every sound and forgets the world (before its level data is disposed).</summary>
    public void Detach()
    {
        if (_world is not null)
            GD.Print($"sound: {_impulses} one-shots, {_started} ambients ({_lines} dialogue lines) played, {_pool.Busy} voices at the end");
        _impulses = _lines = _started = 0;
        foreach (var sound in _oneShots.ToList()) sound.Stop();
        foreach (var ambient in _ambients.ToList()) ambient.Stop(hard: true);
        _oneShots.Clear();
        _ambients.Clear();
        _scriptSlots.Clear();
        _slots.Clear();
        _callouts.Clear();
        _placed.Clear();
        _dialogue = null;
        _world = null;
        _mixer = null;
        _frozen = false;
        _preload?.Wait();
        _preload = null;
        AudioCache.Clear();
    }

    public override void _ExitTree() => Detach();

    /// <summary>After every world tick: the tick's cues, the script ambients, the placed volumes and detail sounds.</summary>
    public void AfterTick()
    {
        if (_world is not { } world || world.Tick == _lastTick) return;
        _lastTick = world.Tick;
        bool skipping = world.Cutscene.Skipping;
        if (skipping && !_skipping)
        {
            // R-SKIP-SOUND: the line and the one-shots stop at once; nothing of the skipped span plays.
            _dialogue?.Stop(hard: true);
            _dialogue = null;
            foreach (var sound in _oneShots.ToList()) sound.Stop();
            foreach (var callout in _callouts.Values) callout.Stop(hard: true);
            _callouts.Clear();
        }
        _skipping = skipping;
        foreach (var cue in world.Sound.Cues)
        {
            if (cue.Silent) continue;
            switch (cue.Kind)
            {
                case SoundCueKind.Impulse:
                    PlayImpulse(cue.Name, cue.Position, cue.Volume);
                    break;
                case SoundCueKind.DialogueStart:
                    _dialogue?.Stop(hard: true);
                    _dialogue = StartAmbient(cue.Name, cue.Position, SoundBus.Dialogue, SoundPriority.Highest, cue.Volume, source: "dialogue");
                    if (_dialogue is not null) _lines++;
                    break;
                case SoundCueKind.DialogueStop:
                    _dialogue?.Stop(hard: true);
                    _dialogue = null;
                    break;
                case SoundCueKind.Callout:
                    // R-Callouts: an AI's line in its own voice per speaker, beside the dialogue line (never replacing it).
                    if (_callouts.Remove(cue.Slot, out var said)) said.Stop(hard: true);
                    if (StartAmbient(cue.Name, cue.Position, SoundBus.Dialogue, SoundPriority.High, cue.Volume, source: "callout") is { } callout)
                    {
                        _callouts[cue.Slot] = callout;
                        _lines++;
                    }
                    break;
                case SoundCueKind.AmbientStart when cue.Slot >= SoundCue.ScriptSlots:
                    if (_slots.Remove(cue.Slot, out var replaced)) replaced.Stop(hard: false);
                    if (StartAmbient(cue.Name, cue.Position, cue.Bus, null, cue.Volume, source: "slot") is { } started) _slots[cue.Slot] = started;
                    break;
                case SoundCueKind.AmbientStop when cue.Slot >= SoundCue.ScriptSlots:
                    if (_slots.Remove(cue.Slot, out var stopped)) stopped.Stop(hard: false);
                    break;
                case SoundCueKind.AmbientVolume when cue.Slot >= SoundCue.ScriptSlots:
                    if (_slots.TryGetValue(cue.Slot, out var changed)) changed.CallVolume = cue.Volume;
                    break;
            }
        }
        FollowScriptAmbients(world.Sound.Ambients, start: !skipping);
        StepPlacedVolumes(world.Tick);
        foreach (var ambient in _ambients.ToList()) ambient.StepDetail(world.Tick);
    }

    /// <summary>
    /// Every rendered frame: the listener (engine space: position and the basis whose −Z is the facing), the ambients'
    /// tracks, every voice's loudness; finished sounds give their voices back.
    /// </summary>
    public void Sync(Vector3 listener, Basis listenerBasis)
    {
        _ear.GlobalTransform = new Transform3D(listenerBasis.Orthonormalized(), listener);
        _listener = new NVector3(listener.X, listener.Y, listener.Z) / OniSpace.Scale;
        // Frozen: a paused player reports itself not playing, so nothing may be taken for finished; nothing is fed.
        if (_frozen) return;
        foreach (var ambient in _ambients.ToList())
        {
            ambient.Feed();
            if (ambient.Finished) ambient.Stop(hard: true);
            else ambient.Apply();
        }
        foreach (var sound in _oneShots.ToList())
        {
            if (sound.Finished) sound.Stop();
            else sound.Apply(sound.BaseVolume);
        }
    }

    /// <summary>Script ambients and music (slots 0–15) follow the world's slots: new ones start, gone ones stop, volumes ramp as there.</summary>
    private void FollowScriptAmbients(IReadOnlyList<ScriptAmbient> state, bool start)
    {
        foreach (var (slot, (name, ambient)) in _scriptSlots.ToList())
            if (!state.Any(a => a.Slot == slot && a.Name == name))
            {
                ambient?.Stop(hard: false);
                _scriptSlots.Remove(slot);
            }
        foreach (var a in state)
        {
            if (_scriptSlots.TryGetValue(a.Slot, out var playing))
            {
                if (playing.Ambient is { } ambient) ambient.CallVolume = a.Volume;
            }
            else if (start)
            {
                // Kept voices: nothing steals a slot's voice (a stolen one would not restart).
                _scriptSlots[a.Slot] = (a.Name, StartAmbient(a.Name, null, a.Bus, SoundPriority.Highest, a.Volume, keep: true, source: "script"));
            }
        }
    }

    /// <summary>R-PlacedVolumes: one voice per audible ambient name at its loudest volume; spheres are positioned at the object.</summary>
    private void StepPlacedVolumes(int tick)
    {
        if (_mixer is null) return;
        var loudest = new Dictionary<string, (PlacedSound Sound, float Volume)>(StringComparer.OrdinalIgnoreCase);
        foreach (var (sound, volume) in _mixer.Step(_listener, tick))
            if (!loudest.TryGetValue(sound.Ambient, out var known) || volume > known.Volume) loudest[sound.Ambient] = (sound, volume);
        foreach (string name in _placed.Keys.Where(n => !loudest.ContainsKey(n)).ToList())
        {
            _placed[name].Stop(hard: false);
            _placed.Remove(name);
        }
        foreach (var (name, (sound, volume)) in loudest)
        {
            if (!_placed.TryGetValue(name, out var ambient))
            {
                var at = sound.Shape == SoundVolumeShape.Sphere ? sound.Position : (NVector3?)null;
                if (StartAmbient(name, at, SoundBus.Effects, SoundPriority.Low, 1, distance: false, pitch: sound.Pitch, source: "placed") is not { } started)
                    continue;
                _placed[name] = ambient = started;
            }
            ambient.PlacedVolume = volume;
        }
    }

    /// <summary>An impulse (sound.md §6.4): the alternate impulse when its group plays often enough already; culled beyond the silent radius.</summary>
    private void PlayImpulse(string name, NVector3? at, float volume, int depth = 0)
    {
        var library = _world!.Data.Sounds;
        if (library.Impulse(name) is not { } impulse) return;
        if (at is { } p && NVector3.Distance(p, _listener) >= impulse.MaxDistance * SoundMath.UnitsPerFoot) return;
        if (impulse.AlternateThreshold > 0
            && _oneShots.Count(s => string.Equals(s.Group, impulse.Group, StringComparison.OrdinalIgnoreCase)) >= impulse.AlternateThreshold)
        {
            if (impulse.AlternateImpulse is { } alternate && depth < 4) PlayImpulse(alternate, at, volume, depth + 1);
            return;
        }
        PlayGroup(impulse.Group, at, volume, impulse.Priority, SoundBus.Effects, impulse.MinDistance, impulse.MaxDistance);
    }

    /// <summary>One permutation of a group as a one-shot (impulses, detail sounds); a missing sample plays nothing (R-SndMissing).</summary>
    private void PlayGroup(string group, NVector3? at, float volume, SoundPriority priority, SoundBus bus, float fullFeet, float silentFeet)
    {
        if (_picker.Pick(group) is not { } pick || _world!.Data.Sounds.Sample(pick.Permutation.Sample) is not { } sample) return;
        var sound = new Sound(this, group, bus, at, (fullFeet, silentFeet), volume * _picker.Volume(pick.Group, pick.Permutation));
        float loudness = sound.Loudness(sound.BaseVolume);
        if (_pool.Take(priority, sample.Channels, loudness) is not { } voice) return;
        sound.Begin(voice, AudioCache.Stream(sample), _picker.Pitch(pick.Group, pick.Permutation));
        _oneShots.Add(sound);
        _impulses++;
    }

    /// <summary>
    /// An ambient (dialogue, music, script, laser, particle, placed): null when it is unknown, refused by its threshold
    /// (sound.md §6.5) or gets no voice. <paramref name="priority"/> null = the record's.
    /// </summary>
    private Ambient? StartAmbient(string name, NVector3? at, SoundBus bus, SoundPriority? priority, float volume, bool distance = true,
        float pitch = 1, bool keep = false, string source = "")
    {
        var library = _world!.Data.Sounds;
        if (library.Ambient(name) is not { } record) return null;
        if (_ambients.Count(a => !a.Stopping && a.Record == record) >= Math.Max(1, record.Threshold)) return null;
        var ambient = new Ambient(this, record, new AmbientPlayback(record, library, _random), bus, priority ?? record.Priority, at, distance)
        {
            CallVolume = volume, Pitch = pitch, Keep = keep,
        };
        if (!ambient.Begin()) return null;
        _ambients.Add(ambient);
        _started++;
        Starts?.Add((_world.Tick, source + ":" + name));
        return ambient;
    }

    private float BusVolume(SoundBus bus) => Settings.MasterVolume * bus switch
    {
        SoundBus.Dialogue => Settings.DialogueVolume,
        SoundBus.Music => Settings.MusicVolume,
        _ => Settings.EffectsVolume,
    };

    /// <summary>
    /// One voice: a one-shot (<see cref="AudioStreamWav"/>) or an ambient's track (<see cref="AudioStreamGenerator"/>),
    /// unpositioned or at a point in the level.
    /// </summary>
    private sealed class Sound(SoundPlayer owner, string? group, SoundBus bus, NVector3? at, (float Full, float Silent)? feet, float baseVolume)
    {
        private Node? _node;
        private int _voice = -1;

        public string? Group { get; } = group;
        public float BaseVolume { get; set; } = baseVolume;
        public NVector3? At { get; } = at;
        public bool Started => _node is not null;

        /// <summary>The one-shot has played to its end.</summary>
        public bool Finished => _node switch
        {
            AudioStreamPlayer p => !p.Playing,
            AudioStreamPlayer3D p => !p.Playing,
            _ => true,
        };

        /// <summary>R-SndUnits, R-SndVolume's product: the bus volumes × <paramref name="volume"/> × the distance factor.</summary>
        public float Loudness(float volume)
        {
            float distance = At is { } p && feet is { } f ? SoundMath.DistanceFactor(NVector3.Distance(p, owner._listener), f.Full, f.Silent) : 1;
            return owner.BusVolume(bus) * volume * distance;
        }

        /// <summary>Plays <paramref name="stream"/> on <paramref name="voice"/> (already taken from the pool).</summary>
        public void Begin(int voice, AudioStream stream, float pitch)
        {
            // A stolen voice: its sound stops without giving the voice back (it is this sound's now).
            var stolen = owner._owners[voice];
            owner._owners[voice] = this;
            _voice = voice;
            stolen?.Stop();
            string busName = BusNames[bus];
            if (At is { } p)
            {
                var e = OniSpace.ToEngine(p);
                var player = new AudioStreamPlayer3D
                {
                    Stream = stream, Bus = GodotNames.Of(busName), PitchScale = Math.Max(0.01f, pitch),
                    AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.Disabled,
                    // 0: no limit (the distance factor is ours; a placed sphere's is in its volume).
                    MaxDistance = feet is { } f ? f.Silent * SoundMath.UnitsPerFoot * OniSpace.Scale + 1 : 0,
                };
                owner.AddChild(player);
                player.GlobalPosition = new Vector3(e.X, e.Y, e.Z);
                _node = player;
            }
            else
            {
                _node = new AudioStreamPlayer { Stream = stream, Bus = GodotNames.Of(busName), PitchScale = Math.Max(0.01f, pitch) };
                owner.AddChild(_node);
            }
            Apply(BaseVolume);
            if (_node is AudioStreamPlayer a) a.Play();
            else ((AudioStreamPlayer3D)_node).Play();
            if (owner._frozen) Pause(true);
        }

        /// <summary>Pauses or resumes the voice where it is (<see cref="Frozen"/>).</summary>
        public void Pause(bool paused)
        {
            if (_node is AudioStreamPlayer a) a.StreamPaused = paused;
            else if (_node is AudioStreamPlayer3D b) b.StreamPaused = paused;
        }

        /// <summary>The generator playback of an ambient track (null under a driver that makes none).</summary>
        public AudioStreamGeneratorPlayback? Generator => _node switch
        {
            AudioStreamPlayer p => p.GetStreamPlayback() as AudioStreamGeneratorPlayback,
            AudioStreamPlayer3D p => p.GetStreamPlayback() as AudioStreamGeneratorPlayback,
            _ => null,
        };

        /// <summary>Sets the voice's decibels from <paramref name="volume"/> (R-SndVolume).</summary>
        public void Apply(float volume)
        {
            float loudness = Loudness(volume);
            float db = SoundMath.ToDecibels(loudness);
            float value = float.IsNegativeInfinity(db) ? SilentDb : db;
            if (_node is AudioStreamPlayer a) a.VolumeDb = value;
            else if (_node is AudioStreamPlayer3D b) b.VolumeDb = value;
            if (_voice >= 0) owner._pool.SetVolume(_voice, loudness);
        }

        /// <summary>Stops the voice and gives it back.</summary>
        public void Stop()
        {
            _node?.QueueFree();
            _node = null;
            if (_voice >= 0)
            {
                if (owner._owners[_voice] == this)
                {
                    owner._owners[_voice] = null;
                    owner._pool.Release(_voice);
                }
                _voice = -1;
            }
            owner._oneShots.Remove(this);
        }
    }

    /// <summary>
    /// An ambient's playback (R-Ambient): <see cref="AmbientPlayback"/> decides the segments, two gapless tracks play
    /// them (base track 2 only when the ambient has one), detail sounds come every [min, max] seconds of world ticks.
    /// </summary>
    private sealed class Ambient(SoundPlayer owner, AmbientSound record, AmbientPlayback playback, SoundBus bus, SoundPriority priority,
        NVector3? at, bool distance)
    {
        private readonly Track?[] _tracks = new Track?[2];
        private float _pickVolume = 1;
        private int _nextDetail = -1;

        public AmbientSound Record { get; } = record;
        public SoundPlayer Owner => owner;
        public SoundBus Bus => bus;
        public SoundPriority Priority => priority;
        public NVector3? At => at;

        /// <summary>A script slot's music or ambient: its voices are never stolen (<see cref="VoicePool.Take"/>).</summary>
        public bool Keep { get; init; }

        /// <summary>The distance factor applies (not for placed volumes: the mixer's level has it).</summary>
        public bool UsesDistance => distance;

        /// <summary>The call's volume (script volume ramps, laser and particle cues).</summary>
        public float CallVolume { get; set; } = 1;

        /// <summary>A placed volume's level (box fades, sphere distance); 1 for every other ambient.</summary>
        public float PlacedVolume { get; set; } = 1;

        public float Pitch { get; set; } = 1;
        public bool Stopping => playback.Stopping;

        /// <summary>Both tracks have played out.</summary>
        public bool Finished => _tracks.All(t => t is null || t.Drained);

        /// <summary>Starts track 1 (and track 2 when the body has a second base track); false when nothing can play.</summary>
        public bool Begin()
        {
            _tracks[0] = Track.Start(this, 1);
            if (_tracks[0] is null) return false;
            if (!string.IsNullOrEmpty(Record.Base2)) _tracks[1] = Track.Start(this, 2);
            return true;
        }

        /// <summary>The next segment's sample of a track (a missing sample is skipped; null: the track ends).</summary>
        public SoundSample? Next(int track)
        {
            for (int tries = 0; tries < 8; tries++)
            {
                if (playback.Next(track) is not { } name) return null;
                if (playback.Picked is { } pick) _pickVolume = owner._picker.Volume(pick.Group, pick.Permutation);
                if (owner._world?.Data.Sounds.Sample(name) is { } sample) return sample;
            }
            return null;
        }

        /// <summary>Pauses or resumes both tracks (<see cref="Frozen"/>).</summary>
        public void Pause(bool paused)
        {
            foreach (var track in _tracks) track?.Voice.Pause(paused);
        }

        /// <summary>Queues audio on both tracks.</summary>
        public void Feed()
        {
            foreach (var track in _tracks) track?.Feed();
        }

        public void Apply()
        {
            float volume = CallVolume * PlacedVolume * _pickVolume;
            foreach (var track in _tracks) track?.Voice.Apply(volume);
        }

        /// <summary>A detail sound when its time has come (world ticks), at a random x/z offset within the sphere radius.</summary>
        public void StepDetail(int tick)
        {
            if (string.IsNullOrEmpty(Record.Detail) || Stopping) return;
            if (_nextDetail < 0)
            {
                _nextDetail = tick + Math.Max(1, (int)MathF.Round(playback.NextDetailSeconds() * 60));
                return;
            }
            if (tick < _nextDetail) return;
            _nextDetail = tick + Math.Max(1, (int)MathF.Round(playback.NextDetailSeconds() * 60));
            float radius = Record.SphereRadius * SoundMath.UnitsPerFoot;
            var centre = at ?? owner._listener;
            var spot = centre + new NVector3((owner._random.NextSingle() * 2 - 1) * radius, 0, (owner._random.NextSingle() * 2 - 1) * radius);
            owner.PlayGroup(Record.Detail, spot, CallVolume * PlacedVolume, SoundPriority.Low, bus, Record.MinDistance, Record.MaxDistance);
        }

        /// <summary>Stop: gracefully (the segment ends, then the out sound) or at once (dialogue interrupts, the level ends).</summary>
        public void Stop(bool hard)
        {
            playback.Stop();
            if (!hard && !playback.CutsOnStop)
            {
                return;
            }
            if (hard)
            {
                foreach (var track in _tracks) track?.Voice.Stop();
                Array.Clear(_tracks);
                owner._ambients.Remove(this);
                return;
            }
            // InterruptTracksOnStop: the body is cut; track 1 goes on with the out sound.
            _tracks[1]?.Voice.Stop();
            _tracks[1] = null;
            _tracks[0]?.Cut();
        }

        /// <summary>One gapless track: a generator voice fed with the ambient's segments back to back.</summary>
        private sealed class Track(Ambient ambient, int number, Sound voice, int rate)
        {
            private SoundSample? _segment;
            private double _position;
            private bool _ended;
            private int _capacity = -1;

            public Sound Voice { get; } = voice;

            /// <summary>No segment is left and everything queued has played.</summary>
            public bool Drained => !Voice.Started || _ended && (Voice.Generator is not { } g || _capacity < 0 || g.GetFramesAvailable() >= _capacity);

            public static Track? Start(Ambient ambient, int number)
            {
                if (ambient.Next(number) is not { } first) return null;
                var owner = ambient.Owner;
                var feet = ambient.UsesDistance ? (ambient.Record.MinDistance, ambient.Record.MaxDistance) : ((float, float)?)null;
                var sound = new Sound(owner, null, ambient.Bus, ambient.At, feet, 1);
                if (owner._pool.Take(ambient.Priority, first.Channels, sound.Loudness(1), ambient.Keep) is not { } index) return null;
                var stream = new AudioStreamGenerator { MixRate = first.SampleRate, BufferLength = TrackBufferSeconds };
                sound.Begin(index, stream, ambient.Pitch);
                var track = new Track(ambient, number, sound, first.SampleRate) { _segment = first };
                track.Feed();
                return track;
            }

            /// <summary>Drops the rest of the current segment (InterruptTracksOnStop); the next one is the out sound.</summary>
            public void Cut() => _segment = null;

            public void Feed()
            {
                if (Voice.Generator is not { } generator) return;
                int free = generator.GetFramesAvailable();
                if (_capacity < 0) _capacity = free;
                if (free <= 0 || _ended) return;
                var buffer = new Vector2[free];
                int n = 0;
                while (n < free)
                {
                    if (_segment is null)
                    {
                        _segment = ambient.Next(number);
                        _position = 0;
                        if (_segment is null)
                        {
                            _ended = true;
                            break;
                        }
                    }
                    var s = _segment;
                    int frames = s.Frames;
                    double step = (double)s.SampleRate / rate;
                    while (n < free && _position < frames)
                    {
                        int i = (int)_position;
                        float left = s.Pcm[i * s.Channels] / 32768f;
                        float right = s.Channels == 2 ? s.Pcm[i * 2 + 1] / 32768f : left;
                        buffer[n++] = new Vector2(left, right);
                        _position += step;
                    }
                    if (_position >= frames) _segment = null;
                }
                if (n == 0) return;
                generator.PushBuffer(n == free ? buffer : buffer[..n]);
            }
        }
    }
}
