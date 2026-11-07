using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

// Task 8: every level system left, from the lifecycle through the camera, text, cutscene, flow and sound state. The visit
// order of each class is the file format (plan, "The visitor API").

public static partial class StateVisit
{
    /// <summary>An item of a fixed list of the level by its place; null for none (−1). A place the list lacks refuses the snapshot.</summary>
    internal static T? Place<T>(this IStateVisitor v, IReadOnlyList<T> all, T? item, string what) where T : class
    {
        int at = v.Int(item is null ? -1 : v.Tables.PlaceOf(all, item));
        return InRange(at, all.Count, what) ? all[at] : null;
    }

    public static TriggerVolumeState? Volume(this IStateVisitor v, TriggerVolumeState? volume) =>
        v.Place(v.Tables.World.System<TriggerVolumes>().All, volume, "trigger volume");

    public static LaserTriggerState? Laser(this IStateVisitor v, LaserTriggerState? laser) =>
        v.Place(v.Tables.World.System<LaserTriggers>().All, laser, "laser trigger");

    public static TurretState? Turret(this IStateVisitor v, TurretState? turret) =>
        v.Place(v.Tables.World.Turrets.All, turret, "turret");

    /// <summary>An object animation (a camera move, an environment animation) by its name; null for none.</summary>
    public static ObjectAnimation? Oban(this IStateVisitor v, ObjectAnimation? animation)
    {
        string? name = v.Str(animation?.Name);
        if (name is null) return null;
        return v.Tables.World.Data.Objects.Animations.GetValueOrDefault(name) ?? throw new SnapshotException($"no object animation '{name}'");
    }

    /// <summary>An enum whose every value is named (an index or a switch depends on it): the reader refuses any other.</summary>
    internal static T Known<T>(this IStateVisitor v, T value) where T : struct, Enum
    {
        value = v.Enum(value);
        return v.Loading && !System.Enum.IsDefined(value) ? throw new SnapshotException($"{value} is not a {typeof(T).Name}") : value;
    }

    /// <summary>A count the code indexes or loops by: the reader refuses one outside <paramref name="min"/>…<paramref name="max"/>.</summary>
    internal static int Within(this IStateVisitor v, int value, int min, int max, string what)
    {
        value = v.Int(value);
        return v.Loading && (value < min || value > max) ? throw new SnapshotException($"{what} is {value}, not {min}…{max}") : value;
    }
}

public static partial class StateCodecs
{
    public static ModalScreen Modal(IStateVisitor v, ModalScreen? m)
    {
        var kind = v.Known(m?.Kind ?? default);
        string name = v.Str(m?.Name) ?? "";
        var task = v.Task(m?.Task);
        string? console = v.Str(m?.Console?.Name);
        string? texture = v.Str(m?.Texture);
        var screen = console is null ? null : v.Tables.World.Data.Text.Console(console) ?? throw new SnapshotException($"no text console '{console}'");
        if (v.Loading && (kind == ModalKind.TextConsole) != (screen is not null)) throw new SnapshotException("a modal screen and its console disagree");
        return new ModalScreen(kind, name, task, screen, texture);
    }

    public static ShownText Shown(IStateVisitor v, ShownText? s)
    {
        string key = v.Str(s?.Key) ?? "";
        string text = v.Str(s?.Text) ?? "";
        var spans = s is null ? new List<TextSpan>() : s.Spans.ToList();
        v.List(spans, static (u, span) => Span(u, span));
        int start = v.Int(s?.StartTick ?? 0), end = v.Int(s?.EndTick ?? 0), fade = v.Int(s?.FadeFrom ?? 0);
        var area = v.Known(s?.Area ?? default);
        return new ShownText(key, text, spans, start, end, fade, area);
    }

    public static TextSpan Span(IStateVisitor v, TextSpan s)
    {
        string text = v.Str(s.Text) ?? "";
        int? colour = v.OptInt(s.Colour is { } c ? c : null);
        if (v.Loading && colour is < 0 or > char.MaxValue) throw new SnapshotException($"a text colour of {colour}");
        return new TextSpan(text, colour is { } k ? (char)k : null);
    }

    public static ScriptAmbient Ambient(IStateVisitor v, ScriptAmbient? a)
    {
        int slot = v.Within(a?.Slot ?? 0, 0, SoundCue.ScriptSlots - 1, "an ambient slot");   // StopAmbient indexes the slots by it
        string name = v.Str(a?.Name) ?? "";
        var bus = v.Known(a?.Bus ?? default);
        float volume = v.Float(a?.Volume ?? 0), target = v.Float(a?.Target ?? 0);
        return new ScriptAmbient(slot, name, bus, volume, target, v.Int(a?.RampEndsAt ?? 0));
    }

    public static SoundCue Cue(IStateVisitor v, SoundCue c)
    {
        var kind = v.Known(c.Kind);
        string name = v.Str(c.Name) ?? "";
        var position = v.OptVec3(c.Position);
        float volume = v.Float(c.Volume), fade = v.Float(c.FadeSeconds);
        var bus = v.Known(c.Bus);
        int slot = v.Int(c.Slot), tick = v.Int(c.Tick);
        return new SoundCue(kind, name, position, volume, fade, bus, slot, tick, v.Bool(c.Silent));
    }

    public static SoundEvent SoundEvent(IStateVisitor v, SoundEvent e)
    {
        var at = v.Vec3(e.Position);
        float radius = v.Float(e.Radius);
        int tick = v.Int(e.Tick);
        return new SoundEvent(at, radius, tick, v.Str(e.Name) ?? "");
    }

    public static WeaponSlot Slot(IStateVisitor v, WeaponSlot? w)
    {
        string cls = v.Str(w?.Class) ?? "";
        return new WeaponSlot(cls, v.Int(w?.Magazine ?? 0));
    }

    public static Checkpoint Checkpoint(IStateVisitor v, Checkpoint? c)
    {
        int level = v.Int(c?.Level ?? 0), point = v.Int(c?.SavePoint ?? 0);
        var position = v.Vec3(c?.Position ?? default);
        float facing = v.Float(c?.Facing ?? 0);
        int health = v.Int(c?.Health ?? 0), max = v.Int(c?.MaxHealth ?? 0), hypo = v.Int(c?.PendingHypo ?? 0);
        int clips = v.Int(c?.Clips ?? 0), cells = v.Int(c?.Cells ?? 0), hypos = v.Int(c?.Hypos ?? 0), shields = v.Int(c?.Shields ?? 0), cloaks = v.Int(c?.Cloaks ?? 0);
        bool lsi = v.Bool(c?.Lsi ?? false);
        int keys = v.Int(c?.Keys ?? 0);
        var weapons = c is null ? new List<WeaponSlot>() : c.Weapons.ToList();
        v.List(weapons, static (u, w) => Slot(u, w));
        bool ignore = v.Bool(c?.Ignore ?? false);
        return new Checkpoint(level, point, position, facing, health, max, hypo, clips, cells, hypos, shields, cloaks, lsi, keys, weapons, ignore);
    }

    public static CameraPose Pose(IStateVisitor v, CameraPose p)
    {
        var location = v.Vec3(p.Location);
        var view = v.Vec3(p.View);
        return new CameraPose(location, view, v.Vec3(p.Up));
    }

    public static UsePrompt UsePrompt(IStateVisitor v, UsePrompt p)
    {
        var kind = v.Known(p.Kind);
        return new UsePrompt(kind, v.Str(p.MessageKey) ?? "");
    }
}

public sealed partial class LevelWorld
{
    partial void VisitModal(IStateVisitor v) => Modal = v.Ref(Modal, StateCodecs.Modal);
}

public sealed partial class ParticleWorld
{
    /// <summary>
    /// After a restore (Task 9's <c>LevelWorld.ResyncSounds</c>): a living particle with an ambient sound wants a voice, and the
    /// new sound player has none, so the <c>AmbientSound</c> action's cue is made again for each, as it made it.
    /// </summary>
    internal void ResyncSounds()
    {
        if (Sounds is not { } sink) return;
        foreach (var p in _particles)
            if (p.Alive && p.Ambient is { } ambient)
                sink.Cue(SoundCue.AmbientStart(ambient, p.Position + p.Offset, SoundCue.ParticleSlotBase + p.Id));
    }
}

// ---- Lifecycle ----

public sealed partial class CorpseRing
{
    internal void VisitState(IStateVisitor v)
    {
        v.List(_bodies, static (s, f) => s.Fighter(f) ?? throw new SnapshotException("the corpse ring holds no body"));
        LastRecycled = v.Fighter(LastRecycled);
    }
}

public sealed partial class CharacterLifecycle
{
    public void VisitState(IStateVisitor v)
    {
        Ring.VisitState(v);
        v.List(_deleting, static (s, e) =>
        {
            var body = s.Fighter(e.Body) ?? throw new SnapshotException("a body counting down to its delete is no one");
            return (body, s.Int(e.At));
        });
    }
}

// ---- Overrides, films, environment animations ----

public sealed partial class CharacterOverrides
{
    public void VisitState(IStateVisitor v)
    {
        _lessonTick = v.Int(_lessonTick);
        v.Map(_all, static (s, f) => s.Fighter(f) ?? throw new SnapshotException("an override for no fighter"), static (s, o) => CharacterOverride.Item(s, o), StateOrder.Fighters);
    }
}

public sealed partial class CharacterOverride
{
    internal static CharacterOverride Item(IStateVisitor v, CharacterOverride? o)
    {
        var character = v.Character(o?.Character) ?? throw new SnapshotException("an override for no character");
        o ??= new CharacterOverride(character);
        o.VisitState(v);
        return o;
    }

    private void VisitState(IStateVisitor v)
    {
        Animation = v.Animation(Animation);
        EnvAnim = v.Ref(EnvAnim, static (s, p) => ObjectAnimationPlayer.Item(s, p, static (u, name) => u.Tables.World.Data.Objects.Animations.GetValueOrDefault(name)));
        EnvAnimNoRotation = v.Bool(EnvAnimNoRotation);
        EnvAnimFacing = v.Float(EnvAnimFacing);
        Film = v.Ref(Film, static (s, f) => FilmPlayer.Item(s, f));
        FilmBrain.VisitState(v);
    }
}

public sealed partial class FilmPlayer
{
    internal static FilmPlayer Item(IStateVisitor v, FilmPlayer? f)
    {
        string name = v.Str(f?.Film.Name) ?? "";
        var mode = v.Known(f?.Mode ?? default);
        int interp = v.Int(f?.InterpTicks ?? 1);
        var film = v.Tables.World.Data.Objects.Films.GetValueOrDefault(name) ?? throw new SnapshotException($"no film '{name}'");
        f = v.Loading ? new FilmPlayer(film, mode, interp) : f!;
        f.VisitState(v);
        return f;
    }

    private void VisitState(IStateVisitor v)
    {
        _key = v.Within(_key, -1, Film.Keys.Count - 1, "a film's key");   // Next reads the keys by it
        Frame = v.Within(Frame, 0, Film.FrameCount, "a film's frame");
        Yaw = v.Float(Yaw);
        AimLeftRight = v.Float(AimLeftRight);
        AimUpDown = v.Float(AimUpDown);
        GlideStep = v.Vec3(GlideStep);
        GlideLeft = v.Within(GlideLeft, 0, InterpTicks, "a film's glide");
    }
}

public sealed partial class ObjectAnimationPlayer
{
    /// <summary>A player by its animation's name (<paramref name="find"/> says where the level keeps it); a new one in the reader.</summary>
    internal static ObjectAnimationPlayer Item(IStateVisitor v, ObjectAnimationPlayer? p, Func<IStateVisitor, string, ObjectAnimation?> find)
    {
        string name = v.Str(p?.Animation.Name) ?? "";
        p = v.Loading ? new ObjectAnimationPlayer(find(v, name) ?? throw new SnapshotException($"no object animation '{name}'")) : p!;
        p.VisitState(v);
        return p;
    }

    private void VisitState(IStateVisitor v)
    {
        _step = v.Int(_step);
        Frame = v.Within(Frame, 0, Math.Max(0, Animation.FrameCount - 1), "an animation's frame");
        Playing = v.Bool(Playing);
        Done = v.Bool(Done);
        if (v.Loading && _step is not (1 or -1)) throw new SnapshotException($"an animation steps by {_step}");
    }
}

// ---- Trigger volumes, lasers, turrets ----

public sealed partial class TriggerVolumes
{
    public void VisitState(IStateVisitor v)
    {
        foreach (var volume in _all) volume.VisitState(v);
        v.Map(_inside, static (s, f) => s.Fighter(f) ?? throw new SnapshotException("a volume remembers no one"), (s, list) =>
        {
            list ??= new List<TriggerVolumeState>();
            s.List(list, static (t, volume) => t.Volume(volume) ?? throw new SnapshotException("a character is in no volume"));
            if (s.Loading && list.Count > MaxRemembered) throw new SnapshotException($"a character remembers {list.Count} volumes");
            return list;
        }, StateOrder.Fighters);
    }
}

public sealed partial class TriggerVolumeState
{
    internal void VisitState(IStateVisitor v)
    {
        Flags = v.Enum(Flags);
        Entry = v.Str(Entry) ?? "";
        Inside = v.Str(Inside) ?? "";
        Exit = v.Str(Exit) ?? "";
    }
}

public sealed partial class LaserTriggers
{
    public void VisitState(IStateVisitor v)
    {
        foreach (var s in _all) s.VisitState(v);
    }
}

public sealed partial class LaserTriggerState
{
    internal void VisitState(IStateVisitor v)
    {
        v.Floats(Frames);
        v.Ints(Steps);
        ChangeIn = v.Int(ChangeIn);
        Active = v.Bool(Active);
        Visible = v.Bool(Visible);
        LaserOn = v.Bool(LaserOn);
        Speed = v.Float(Speed);
        Tripped = v.Bool(Tripped);
        // This tick's beams: the host draws them before the next Cast makes them again.
        v.List(_beams, static (s, b) =>
        {
            var from = s.Vec3(b.From);
            return (from, s.Vec3(b.To));
        });
    }
}

public sealed partial class Turrets
{
    public void VisitState(IStateVisitor v)
    {
        foreach (var s in _all) s.VisitState(v);
    }
}

public sealed partial class TurretState
{
    internal void VisitState(IStateVisitor v)
    {
        v.Rng(Random);
        int slots = v.Count(Slots.Length);
        if (slots != Slots.Length) throw new SnapshotException($"a turret with {slots} particle slots for one of {Slots.Length}");
        for (int i = 0; i < Slots.Length; i++) Slots[i] = v.Particle(Slots[i]);
        v.Queue(Seen, static (s, p) => s.Vec3(p));
        TimerRunning = v.Bool(TimerRunning);
        WildShotDue = v.Bool(WildShotDue);
        Active = v.Bool(Active);
        Azimuth = v.Float(Azimuth);
        Elevation = v.Float(Elevation);
        Target = v.Fighter(Target);
        AimPoint = v.OptVec3(AimPoint);
        Firing = v.Bool(Firing);
        Cooldown = v.Int(Cooldown);
        TimeLeft = v.Int(TimeLeft);
        ShotsFired = v.Int(ShotsFired);
    }
}

// ---- Consoles, neutrals, the use key ----

public sealed partial class Consoles
{
    internal IBrain HoldBrain => Hold;

    public void VisitState(IStateVisitor v)
    {
        foreach (var c in _all)
        {
            c.Active = v.Bool(c.Active);
            c.Used = v.Bool(c.Used);
        }
        v.Map(_uses, static (s, f) => s.Fighter(f) ?? throw new SnapshotException("a console use by no one"), static (s, u) =>
        {
            var console = s.Console(u?.Console) ?? throw new SnapshotException("a console use of no console");
            int slide = s.Within(u?.SlideLeft ?? 0, 0, MaxSlideTicks, "a console slide");
            u ??= new ConsoleUse(console, slide);
            u.SlideLeft = slide;
            u.Animation = s.Animation(u.Animation);
            return u;
        }, StateOrder.Fighters);
    }
}

public sealed partial class NeutralTalk
{
    public void VisitState(IStateVisitor v)
    {
        var neutrals = _world.Data.Characters.Neutrals;
        v.Map(_assigned, static (s, c) => s.Character(c) ?? throw new SnapshotException("a neutral behaviour for no character"), (s, b) =>
        {
            bool has = s.Bool(b is not null);
            int id = s.Int(b?.NeutralId ?? 0);
            return has ? neutrals.GetValueOrDefault(id) ?? throw new SnapshotException($"no neutral behaviour {id}") : null;
        }, StateOrder.Characters);
        v.Map(_memory, static (s, c) => s.Character(c) ?? throw new SnapshotException("a neutral memory of no character"), static (s, m) =>
        {
            m ??= new Memory();
            m.NextCheck = s.Int(m.NextCheck);
            m.DisabledUntil = s.Int(m.DisabledUntil);
            m.ResumeLine = s.Int(m.ResumeLine);
            m.Done = s.Bool(m.Done);
            return m;
        }, StateOrder.Characters);
        _session = v.Ref(_session, (s, x) =>
        {
            var neutral = s.Character(x?.Neutral) ?? throw new SnapshotException("a conversation with no one");
            int id = s.Int(x?.Behavior.NeutralId ?? 0);
            var triggeredAt = s.Vec2(x?.TriggeredAt ?? default);
            x ??= new Session(neutral, neutrals.GetValueOrDefault(id) ?? throw new SnapshotException($"no neutral behaviour {id}"), triggeredAt);
            x.Accepted = s.Bool(x.Accepted);
            x.GiveUp = s.Int(x.GiveUp);
            x.LastEnemyCheck = s.Int(x.LastEnemyCheck);
            x.Line = s.Int(x.Line);
            x.LinePlayed = s.Bool(x.LinePlayed);
            return x;
        });
    }
}

public sealed partial class UseAction
{
    public void VisitState(IStateVisitor v)
    {
        _held = v.Bool(_held);
        Prompt = StateCodecs.UsePrompt(v, Prompt);   // the HUD reads it right after a restore, before the next Objects phase
        LastUse = v.Known(LastUse);
    }
}

// ---- Scenery and the environment's particles ----

public sealed partial class SceneryInstance
{
    internal static SceneryInstance Item(IStateVisitor v, SceneryInstance? i)
    {
        var all = v.Tables.World.Data.Objects.Scenery;
        var obj = v.Place(all, i?.Object, "scenery object") ?? throw new SnapshotException("a scenery instance of no object");
        if (v.Loading && v.Tables.World.Scenery.Objects.Any(o => o.Object == obj)) throw new SnapshotException($"the scenery object {obj.Index} twice");
        i = v.Loading ? new SceneryInstance(obj) : i!;
        i.VisitState(v);
        v.Tables.World.EnvironmentParticles.VisitOwned(v, i);
        return i;
    }

    private void VisitState(IStateVisitor v)
    {
        // The animation may have been replaced at run time (env_setanim): by name, in the level's animations or the object's own.
        Player = v.Ref(Player, (s, p) => ObjectAnimationPlayer.Item(s, p, (u, name) =>
            Object.Animation is { } own && own.Name == name ? own : u.Tables.World.Data.Objects.Animations.GetValueOrDefault(name)));
        Visible = v.Bool(Visible);
        Shade = v.OptVec3(Shade);
    }
}

public sealed partial class Scenery
{
    public void VisitState(IStateVisitor v)
    {
        v.Set(_hiddenGroups, static (s, g) => s.Int(g), StateOrder.Ints);
        v.Map(_groupShades, static (s, g) => s.Int(g), static (s, c) => s.Vec3(c), StateOrder.Ints);
        v.List(_objects, static (s, o) => SceneryInstance.Item(s, o));
        v.List(_brokenThisTick, static (s, e) =>
        {
            var piece = s.Piece(e.Item1);
            return (piece, s.Int(e.Item2));
        });
        // The host re-applies every shade when this counter moves (spec §3): the reader moves it. It is not saved: a
        // restored world's count is its own.
        if (v.Loading) ShadeVersion++;
    }
}

public sealed partial class EnvironmentParticle
{
    internal void VisitState(IStateVisitor v)
    {
        Transform = v.Mat4(Transform);   // an animated object's pose moves it
        Created = v.Bool(Created);
        Live = v.Particle(Live);
    }
}

public sealed partial class EnvironmentParticles
{
    /// <summary>
    /// The level's own particles, in the list's order: the constructor made them (and their particles, which the rows replace).
    /// A created object's particles are saved by its <see cref="Scenery"/> instance, which makes them again (<see cref="VisitOwned"/>).
    /// </summary>
    public void VisitState(IStateVisitor v)
    {
        foreach (var p in _all)
            if (p.Owner is null) p.VisitState(v);
    }

    /// <summary>A created object's particles, in the place <see cref="Add"/> gave them: made without being created in the reader, then their state.</summary>
    internal void VisitOwned(IStateVisitor v, SceneryInstance owner)
    {
        if (v.Loading)
            foreach (var e in owner.Object.Particles)
                _all.Add(new EnvironmentParticle(e.Tag, e.ClassName, e.Transform * owner.Transform, e.DecalScale, true, owner, e.Transform));
        foreach (var p in _all)
            if (p.Owner == owner) p.VisitState(v);
    }
}

// ---- Text ----

public sealed partial class TextState
{
    public void VisitState(IStateVisitor v)
    {
        v.List(_messages, static (s, m) => StateCodecs.Shown(s, m));
        if (v.Loading && _messages.Count > MaxMessages) throw new SnapshotException($"{_messages.Count} messages on screen");
        Subtitle = v.Ref(Subtitle, static (s, t) => StateCodecs.Shown(s, t));
        VisitSwitches(v, _shown, SideElements);
        VisitSwitches(v, _flashing, FlashElements);
        _modalTask = v.Task(_modalTask);
        _calloutShown = v.Bool(_calloutShown);
        _objective = v.Int(_objective);   // objective_set clamps above only: -1 is a legal page (none)
        if (v.Loading && _objective > (Pages?.Pages.Count ?? 0)) throw new SnapshotException($"the objective page {_objective}");
        _promptPending = v.Bool(_promptPending);
        _promptImmediate = v.Bool(_promptImmediate);
        _lastPrompt = v.Int(_lastPrompt);
        _restoredAt = v.Int(_restoredAt);
        ObjectiveChangedAt = v.Int(ObjectiveChangedAt);
        ObjectiveShownAt = v.Int(ObjectiveShownAt);
        Target = v.OptVec3(Target);
        TargetMinDistance = v.Float(TargetMinDistance);
    }

    /// <summary>The HUD switches by name: the names are the constructor's, so a file with others is refused.</summary>
    private static void VisitSwitches(IStateVisitor v, Dictionary<string, bool> switches, IReadOnlyList<string> names)
    {
        v.Map(switches, static (s, k) => s.Str(k) ?? "", static (s, on) => s.Bool(on), StateOrder.Strings);
        if (v.Loading && (switches.Count != names.Count || names.Any(n => !switches.ContainsKey(n)))) throw new SnapshotException("the HUD switches are not the game's");
    }
}

// ---- Cutscene, camera, flow ----

public sealed partial class Cutscene
{
    public void VisitState(IStateVisitor v)
    {
        v.List(_inserts, static (s, i) => Insert.Item(s, i));
        _letterboxTicks = v.Within(_letterboxTicks, 0, LetterboxTicks, "the letterbox");
        _fading = v.Bool(_fading);
        _fadeColor = v.Vec3(_fadeColor);
        _fadeFrom = v.Float(_fadeFrom);
        _fadeTo = v.Float(_fadeTo);
        _fadeStart = v.Int(_fadeStart);
        _fadeEnd = v.Int(_fadeEnd);
        _cinematicHolster = v.Bool(_cinematicHolster);
        _spanStart = v.Int(_spanStart);
        _inSpan = v.Bool(_inSpan);
        _stopEvent = v.Str(_stopEvent);
        InCutscene = v.Bool(InCutscene);
        Flags = v.Enum(Flags);
        LetterboxOn = v.Bool(LetterboxOn);
        Skipping = v.Bool(Skipping);
        SkipStoppedBy = v.Str(SkipStoppedBy);
    }

    private sealed partial class Insert
    {
        internal static Insert Item(IStateVisitor v, Insert? i)
        {
            string texture = v.Str(i?.Texture) ?? "";
            var size = v.Vec2(i?.SizeNow ?? default);
            bool mirror = v.Bool(i?.MirrorNow ?? false);
            i ??= new Insert(texture, size, mirror);
            i.Position = v.Vec2(i.Position);
            i.Steps = v.Within(i.Steps, 0, int.MaxValue, "an insert's steps");
            i.From = v.Within(i.From, 0, MaxInsertPosition, "an insert's start");   // Corner indexes the position codes by it
            i.To = v.Within(i.To, 0, MaxInsertPosition, "an insert's end");
            i.Leaving = v.Bool(i.Leaving);
            i.Deleted = v.Bool(i.Deleted);
            i._delta = v.Vec2(i._delta);
            i._speed = v.Float(i._speed);
            i._atEnd = v.Bool(i._atEnd);
            return i;
        }

        private Vector2 SizeNow => size;
        private bool MirrorNow => mirror;
    }
}

public sealed partial class CameraDirector
{
    /// <summary>The host's last follow pose (<see cref="ReportFollowPose"/>): saves-check tapes it as an input (Task 12).</summary>
    internal CameraPose FollowPose => _follow;

    public void VisitState(IStateVisitor v)
    {
        _follow = StateCodecs.Pose(v, _follow);
        _from = StateCodecs.Pose(v, _from);
        _to = StateCodecs.Pose(v, _to);
        _k = v.Int(_k);
        _n = v.Int(_n);
        _animation = v.Oban(_animation);
        _frame = v.Int(_frame);
        _speed = v.Float(_speed);
        _angle = v.Float(_angle);
        _stop = v.Float(_stop);
        _cut = v.Bool(_cut);
        Mode = v.Known(Mode);
        Busy = v.Bool(Busy);
        Pose = StateCodecs.Pose(v, Pose);
    }
}

public sealed partial class LevelFlow
{
    public void VisitState(IStateVisitor v)
    {
        _timer = v.Known(_timer);
        _timerTicks = v.Int(_timerTicks);
        TimerFunction = v.Str(TimerFunction);
        Continue = v.Ref(Continue, static (s, c) => StateCodecs.Checkpoint(s, c));
        SaveDue = v.Bool(SaveDue);
        SavesMade = v.Int(SavesMade);
    }
}

// ---- Sound ----

public sealed partial class SoundState
{
    /// <summary>
    /// What <paramref name="cues"/> cues reaches the host only: a voice that has been sounding since before the save is no new sound to hear, so it makes no
    /// <see cref="SoundEvent"/>. The events are saved state the AIs read: one more would part this world from the one that was saved.
    /// The cues are stamped as the tick before: the host reads them once before the next step, whose <see cref="LevelPhase.Timer"/> then drops them. Stamped
    /// with this tick they would stay for the first step's reader too, and every hum would start twice.
    /// </summary>
    internal void OutputOnly(Action cues)
    {
        int first = _cues.Count, events = _events.Count;
        cues();
        _events.RemoveRange(events, _events.Count - events);
        for (int i = first; i < _cues.Count; i++) _cues[i] = _cues[i] with { Tick = _world.Tick - 1 };
    }

    public void VisitState(IStateVisitor v)
    {
        int slots = v.Count(_slots.Length);
        if (slots != _slots.Length) throw new SnapshotException($"{slots} ambient slots for {_slots.Length}");
        for (int i = 0; i < _slots.Length; i++)
        {
            _slots[i] = v.Ref(_slots[i], static (s, a) => StateCodecs.Ambient(s, a));
            if (v.Loading && _slots[i] is { } a && a.Slot != i) throw new SnapshotException($"an ambient of slot {a.Slot} in slot {i}");
        }
        _line = v.Str(_line);
        _lineEnds = v.Int(_lineEnds);
        Silent = v.Bool(Silent);
        v.List(_events, static (s, e) => StateCodecs.SoundEvent(s, e));
        // The cues are the host's output for the tick just stepped; a new world has made some while it was built (the
        // environment's ambient particles), and none of them is the saved world's.
        if (v.Loading) _cues.Clear();
    }
}

public sealed partial class GameSounds
{
    public void VisitState(IStateVisitor v)
    {
        v.Rng(_shoutRolls);
        var lasers = _world.System<LaserTriggers>().All;
        var turrets = _world.Turrets.All;
        v.Map(_tracks, static (s, f) => s.Fighter(f) ?? throw new SnapshotException("sound tracks of no fighter"), static (s, t) =>
        {
            t ??= new Tracks();
            t.VisitState(s);
            return t;
        }, StateOrder.Fighters);
        v.Map(_humming, (s, l) => s.Laser(l) ?? throw new SnapshotException("a hum of no laser"), static (s, on) => s.Bool(on),
            Comparer<LaserTriggerState>.Create((a, b) => IndexOf(lasers, a).CompareTo(IndexOf(lasers, b))));
        v.Map(_turretHum, (s, t) => s.Turret(t) ?? throw new SnapshotException("a hum of no turret"), static (s, on) => s.Bool(on),
            Comparer<TurretState>.Create((a, b) => IndexOf(turrets, a).CompareTo(IndexOf(turrets, b))));
        v.Bools(_conditions);
    }

    private static int IndexOf<T>(IReadOnlyList<T> all, T item) where T : class
    {
        for (int i = 0; i < all.Count; i++)
            if (ReferenceEquals(all[i], item)) return i;
        return -1;
    }

    private sealed partial class Tracks
    {
        internal void VisitState(IStateVisitor v)
        {
            Transitions = v.Int(Transitions);
            Frame = v.Within(Frame, -1, int.MaxValue, "a heard frame");   // Animations loops from it to the pose frame
            PainLeft = v.Int(PainLeft);
            PainKind = v.Int(PainKind);
            PainQuiet = v.Int(PainQuiet);
            for (int i = 0; i < Overlays.Length; i++)
            {
                var animation = v.Animation(Overlays[i].Animation);
                Overlays[i] = (animation, v.Within(Overlays[i].Frame, -1, int.MaxValue, "a heard overlay frame"));
            }
        }
    }
}
