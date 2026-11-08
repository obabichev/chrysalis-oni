using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// A script ambient or music track in one of the 16 slots (sound.md §6.5): its bus, its current volume and the target a
/// linear ramp moves it to by the end of tick <see cref="RampEndsAt"/> − 1.
/// </summary>
public sealed record ScriptAmbient(int Slot, string Name, SoundBus Bus, float Volume, float Target, int RampEndsAt);

/// <summary>
/// The sound state scripts can observe (the ruling "Audio split"; sound.md §6.5; R-Dialogue, R-DialoguePause,
/// R-SndTicks, R-SoundEvents; spec §7.24, §7.25, §7.29) and the tick's sound requests for Godot:
/// <list type="bullet">
/// <item>Dialogue, one line at a time: <c>sound_dialog_play</c> drops its line while one plays,
/// <c>sound_dialog_play_block</c> first waits (stalls) for the current line to end, <c>sound_dialog_play_interrupt</c>
/// cuts it. A line plays from its start tick for the stored <c>Duration</c> of its sample (120 ticks when unknown,
/// <see cref="SoundLibrary.DialogueTicks"/>); a name without an ambient (the scripts' <c>pause</c>) starts nothing.
/// <c>sound_dialog_play_pause</c> is a no-op (the original never registered it). <see cref="Say"/> is the same line
/// for neutral talk and <c>chr_talk</c>, positioned at the speaker.</item>
/// <item>Music is an ambient (<c>sound_music_*</c> = <c>sound_ambient_*</c> on the music bus): 16 slots; start takes
/// the first free one, stop and volume act on the first slot with the name (case ignored); a volume change ramps
/// linearly over the given seconds in ticks; a stop does not fade.</item>
/// <item><c>sound_impulse_play</c>, <see cref="Impulse"/> and <see cref="Event"/> (the game-settings event sounds) cue
/// one-shots; every positioned start is also a <see cref="SoundEvent"/> for 5b's hearing.</item>
/// <item>The AIs' callouts (<see cref="Callout"/>, R-Callouts) are cues only: no state, never in the dialogue slot.</item>
/// </list>
/// Unknown ambient and impulse names do nothing but warn once in the sound library (R-SndMissing). Every timer counts
/// world ticks; <see cref="Silent"/> (the skip) keeps them running and only marks the cues silent. Cues and events
/// are those of the last tick stepped (and of commands run since, e.g. <c>main</c> before tick 0).
/// </summary>
public sealed partial class SoundState : ILevelSystem, ISoundSink
{
    private readonly LevelWorld _world;
    private readonly List<SoundCue> _cues = new();
    private readonly List<SoundEvent> _events = new();
    private readonly ScriptAmbient?[] _slots = new ScriptAmbient?[SoundCue.ScriptSlots];
    private string? _line;
    private int _lineEnds;

    public SoundState(LevelWorld world) => _world = world;

    private SoundLibrary Library => _world.Data.Sounds;

    /// <summary>The dialogue line playing now (null: none).</summary>
    public string? DialogueLine => DialoguePlaying ? _line : null;

    /// <summary>The tick at which the current (or last) line stops counting as playing.</summary>
    public int DialogueEndsAt => _lineEnds;

    public bool DialoguePlaying => _line is not null && _world.Tick < _lineEnds;

    /// <summary>The cues of the last tick stepped and of the commands run since.</summary>
    public IReadOnlyList<SoundCue> Cues => _cues;

    /// <summary>The positional sounds started in the last tick (R-SoundEvents).</summary>
    public IReadOnlyList<SoundEvent> Events => _events;

    /// <summary>The script ambients and music playing, in slot order.</summary>
    public IReadOnlyList<ScriptAmbient> Ambients => _slots.OfType<ScriptAmbient>().ToList();

    /// <summary>R-SKIP-SOUND: cues are marked silent (state and timers go on).</summary>
    public bool Silent { get; set; }

    public void Cue(SoundCue cue)
    {
        var stamped = cue with { Tick = _world.Tick, Silent = Silent };
        _cues.Add(stamped);
        if (stamped.Position is not { } at || stamped.Kind is not (SoundCueKind.Impulse or SoundCueKind.AmbientStart)) return;
        float radius = stamped.Kind == SoundCueKind.Impulse
            ? Library.Impulse(stamped.Name)?.MaxDistance ?? 0
            : Library.Ambient(stamped.Name)?.MaxDistance ?? 0;
        _events.Add(new SoundEvent(at, radius * SoundMath.UnitsPerFoot, stamped.Tick, stamped.Name));
    }

    /// <summary>An impulse sound (unpositioned when <paramref name="at"/> is null); an unknown name warns once and plays nothing.</summary>
    public void Impulse(string name, Vector3? at, float volume = 1)
    {
        if (name.Length == 0) return;
        if (Library.Impulse(name) is null)
        {
            Library.Warn($"missing impulse sound {name}");
            return;
        }
        Cue(SoundCue.Impulse(name, at, volume));
    }

    /// <summary>A game-settings event sound (door fail and lock, pickups, objectives, autosave); empty slots play nothing.</summary>
    public void Event(GameSoundEvent e, Vector3? at = null)
    {
        if (_world.Data.GameSounds.Events.Of(e) is { } name) Impulse(name, at);
    }

    /// <summary>
    /// R-SndDecode's closure: the sound names the scripts' starting sound commands name (dialogue, music and ambient
    /// starts, impulses: a literal first argument; <c>chr_talk</c>: the second), distinct ignoring case: ambients and
    /// impulses. Stops and volume changes start nothing (level 2 stops <c>atm_cl11</c>, which it never starts).
    /// </summary>
    public static (IReadOnlyList<string> Ambients, IReadOnlyList<string> Impulses) ScriptSounds(ScriptLoad? scripts)
    {
        var ambients = new List<string>();
        var impulses = new List<string>();
        var seenAmbients = new HashSet<string>(StringComparer.Ordinal);
        var seenImpulses = new HashSet<string>(StringComparer.Ordinal);
        foreach (var call in (scripts?.Files ?? Array.Empty<ScriptFile>()).SelectMany(f => f.Functions).SelectMany(f => LevelDataLoader.Calls(f.Body)))
        {
            bool impulse = call.Name == "sound_impulse_play";
            int arg = call.Name == "chr_talk" ? 1 : 0;
            if (!impulse && call.Name is not ("chr_talk" or "sound_music_start" or "sound_ambient_start")
                && !call.Name.StartsWith("sound_dialog_play", StringComparison.Ordinal))
                continue;
            if (call.Args.Count <= arg) continue;
            string name = call.Args[arg] switch { Literal l => l.Value.Text, NameRef n => n.Name, _ => "" };
            if (name.Length == 0) continue;
            if (impulse ? seenImpulses.Add(SoundLibrary.Key(name)) : seenAmbients.Add(SoundLibrary.Key(name)))
                (impulse ? impulses : ambients).Add(name);
        }
        return (ambients, impulses);
    }

    /// <summary>The sound library has <paramref name="line"/> (else <see cref="Say"/> never starts it).</summary>
    public bool HasLine(string line) => Library.Ambient(line) is not null;

    /// <summary>R-Dialogue: a line at <paramref name="at"/> unless one is playing (then false, the line dropped).</summary>
    public bool Say(string line, Vector3? at)
    {
        if (DialoguePlaying) return false;
        return StartLine(line, at);
    }

    /// <summary>
    /// R-Callouts (D11): an AI's vocalisation <paramref name="line"/> at <paramref name="at"/>, said by
    /// <paramref name="speaker"/> (a <see cref="SoundCueKind.Callout"/> cue). It never occupies the dialogue slot, so a
    /// script's line is never dropped or delayed by it; while a dialogue line plays it is skipped (false), as is a line
    /// the sound library lacks. Its subtitle shows through the text state.
    /// </summary>
    public bool Callout(string line, Vector3 at, Fighter speaker)
    {
        if (DialoguePlaying || Library.Ambient(line) is null) return false;
        Cue(new SoundCue(SoundCueKind.Callout, line, at, 1, 0, SoundBus.Dialogue, speaker.Id, 0, false));
        return true;
    }

    public void Register(CommandRegistry commands)
    {
        commands.Register("sound_dialog_play", "name:string", c =>
        {
            Say(c.Str(0), null);
            return CommandResult.Done();
        });
        commands.Register("sound_dialog_play_block", "name:string", c =>
        {
            if (DialoguePlaying) return CommandResult.Stall;
            StartLine(c.Str(0), null);
            return CommandResult.Done();
        });
        commands.Register("sound_dialog_play_interrupt", "name:string", c =>
        {
            StopLine();
            StartLine(c.Str(0), null);
            return CommandResult.Done();
        });
        commands.Register("sound_dialog_play_pause", "*", _ => CommandResult.Done());
        foreach (var (prefix, bus) in new[] { ("sound_music", SoundBus.Music), ("sound_ambient", SoundBus.Effects) })
        {
            commands.Register($"{prefix}_start", "name:string [volume:float | ]", c =>
            {
                StartAmbient(c.Str(0), c.Has(1) ? c.Float(1) : 1, bus);
                return CommandResult.Done();
            });
            commands.Register($"{prefix}_stop", "name:string", c =>
            {
                StopAmbient(c.Str(0));
                return CommandResult.Done();
            });
            commands.Register($"{prefix}_volume", "name:string volume:float [time:float | ]", c =>
            {
                SetVolume(c.Str(0), c.Float(1), c.Has(2) ? c.Float(2) : 0);
                return CommandResult.Done();
            });
        }
        commands.Register("sound_impulse_play", "name:string [volume:float | ]", c =>
        {
            Impulse(c.Str(0), null, c.Has(1) ? c.Float(1) : 1);
            return CommandResult.Done();
        });
        commands.Register("chr_talk", "[ai_name:string | script_id:int] sound_name:string [pre_pause:int | ] [post_pause:int | ] [priority:int | ]", c =>
        {
            if (_world.Characters.Find(c.Arg(0)) is { } ch) Say(c.Str(1), ch.Fighter.Position);
            else c.Missing("character", c.Str(0));
            return CommandResult.Done();
        });
    }

    public void Step(LevelPhase phase)
    {
        switch (phase)
        {
            case LevelPhase.Timer:
                _cues.RemoveAll(c => c.Tick < _world.Tick);
                _events.RemoveAll(e => e.Tick < _world.Tick);
                break;
            case LevelPhase.Presentation:
                // Linear ramps: the rest of the way in equal steps, one per tick, reaching the target on the last.
                for (int i = 0; i < _slots.Length; i++)
                {
                    if (_slots[i] is not { } a || a.RampEndsAt <= _world.Tick) continue;
                    _slots[i] = a with { Volume = a.Volume + (a.Target - a.Volume) / (a.RampEndsAt - _world.Tick) };
                }
                break;
        }
    }

    public void Hash(StateHasher hasher)
    {
        hasher.Add(_line);
        hasher.Add(_lineEnds);
        foreach (var a in _slots)
        {
            hasher.Add(a?.Name);
            hasher.Add(a?.Volume ?? 0);
            hasher.Add(a?.Target ?? 0);
            hasher.Add(a?.RampEndsAt ?? 0);
        }
    }

    /// <summary>Starts a line (a name without an ambient starts nothing); its end is the start tick + its stored duration.</summary>
    private bool StartLine(string line, Vector3? at)
    {
        if (Library.Ambient(line) is null) return false;
        _line = line;
        _lineEnds = _world.Tick + Library.DialogueTicks(line);
        Cue(new SoundCue(SoundCueKind.DialogueStart, line, at, 1, 0, SoundBus.Dialogue, -1, 0, false));
        return true;
    }

    private void StopLine()
    {
        if (!DialoguePlaying) return;
        Cue(new SoundCue(SoundCueKind.DialogueStop, _line!, null, 0, 0, SoundBus.Dialogue, -1, 0, false));
        _lineEnds = _world.Tick;
    }

    private void StartAmbient(string name, float volume, SoundBus bus)
    {
        if (Library.Ambient(name) is null)
        {
            Library.Warn($"missing ambient sound {name}");
            return;
        }
        int slot = Array.IndexOf(_slots, null);
        if (slot < 0)
        {
            Library.Warn($"no free ambient slot for {name}");
            return;
        }
        _slots[slot] = new ScriptAmbient(slot, name, bus, volume, volume, 0);
        Cue(SoundCue.AmbientStart(name, null, slot, volume, bus));
    }

    private void StopAmbient(string name)
    {
        if (Find(name) is not { } a) return;
        _slots[a.Slot] = null;
        Cue(SoundCue.AmbientStop(a.Name, a.Slot, a.Bus));
    }

    private void SetVolume(string name, float volume, float seconds)
    {
        if (Find(name) is not { } a) return;
        int ticks = Math.Max(0, (int)MathF.Round(seconds * 60));
        _slots[a.Slot] = ticks == 0
            ? a with { Volume = volume, Target = volume, RampEndsAt = 0 }
            : a with { Target = volume, RampEndsAt = _world.Tick + ticks };
        Cue(new SoundCue(SoundCueKind.AmbientVolume, a.Name, null, volume, seconds, a.Bus, a.Slot, 0, false));
    }

    private ScriptAmbient? Find(string name) =>
        _slots.FirstOrDefault(a => a is not null && SoundLibrary.Key(a.Name) == SoundLibrary.Key(name));
}
