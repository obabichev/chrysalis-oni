using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

/// <summary>
/// One trigger volume in play (level-objects.md §4): its authored record, its current flags and functions (scripts change
/// them; <c>trigvolume_reset</c> restores them), and its box: <see cref="BoxToWorld"/> maps the unit cube [0, 1]³ to
/// the level (corner + [0, size] along the axes turned by the rotation).
/// </summary>
public sealed partial class TriggerVolumeState
{
    private readonly Matrix4x4 _toLocal;

    internal TriggerVolumeState(TriggerVolumeObject obj)
    {
        Object = obj;
        var transform = LevelObjects.Transform(obj.Corner, obj.Rotation);
        BoxToWorld = Matrix4x4.CreateScale(obj.Size) * transform;
        Matrix4x4.Invert(transform, out _toLocal);
        Reset();
    }

    public TriggerVolumeObject Object { get; }
    public string Name => Object.Name;
    public int Id => Object.VolumeId;
    public TriggerVolumeFlags Flags { get; internal set; }
    public string Entry { get; internal set; } = "";
    public string Inside { get; internal set; } = "";
    public string Exit { get; internal set; } = "";
    public bool Enabled => (Flags & TriggerVolumeFlags.Disabled) == 0;
    public Matrix4x4 BoxToWorld { get; }

    /// <summary>The volume whose functions and team mask a child volume uses too (null without a parent).</summary>
    public TriggerVolumeState? Parent { get; internal set; }

    /// <summary>
    /// R-TrigVol: the vertical segment from the character's feet to the top of its body crosses the box, or the feet are
    /// inside it.
    /// </summary>
    public bool Contains(Fighter fighter)
    {
        var feet = Vector3.Transform(fighter.Position, _toLocal);
        var top = Vector3.Transform(fighter.Position + new Vector3(0, fighter.Controller.Shape.Top, 0), _toLocal);
        return SegmentHitsBox(feet, top, Object.Size);
    }

    /// <summary>Whether the segment <paramref name="from"/>→<paramref name="to"/> crosses the box (or lies in it).</summary>
    public bool Crosses(Vector3 from, Vector3 to) =>
        SegmentHitsBox(Vector3.Transform(from, _toLocal), Vector3.Transform(to, _toLocal), Object.Size);

    /// <summary>Whether bit <c>team</c> of the team mask (the parent's for a child, unless <paramref name="own"/>) admits the character.</summary>
    public bool Admits(Fighter fighter, bool own = false) =>
        fighter.Team is >= 0 and < 32 && ((own ? this : Parent ?? this).Object.TeamMask & (1u << fighter.Team)) != 0;

    /// <summary>The authored flags and functions again.</summary>
    internal void Reset()
    {
        Flags = Object.Flags;
        Entry = Object.Entry;
        Inside = Object.Inside;
        Exit = Object.Exit;
    }

    /// <summary>Whether the segment a→b meets the box [0, size] (slab test; a point inside counts).</summary>
    private static bool SegmentHitsBox(Vector3 a, Vector3 b, Vector3 size)
    {
        float t0 = 0, t1 = 1;
        var d = b - a;
        for (int axis = 0; axis < 3; axis++)
        {
            float origin = axis == 0 ? a.X : axis == 1 ? a.Y : a.Z;
            float delta = axis == 0 ? d.X : axis == 1 ? d.Y : d.Z;
            float max = axis == 0 ? size.X : axis == 1 ? size.Y : size.Z;
            if (MathF.Abs(delta) < 1e-9f)
            {
                if (origin < 0 || origin > max) return false;
                continue;
            }
            float near = (0 - origin) / delta, far = (max - origin) / delta;
            if (near > far) (near, far) = (far, near);
            t0 = MathF.Max(t0, near);
            t1 = MathF.Min(t1, far);
            if (t0 > t1) return false;
        }
        return true;
    }
}

/// <summary>
/// The level's trigger volumes (R-TrigVol, level-objects.md §4), tested once per tick in the Volumes phase (before the
/// characters move), volume by volume in object order, against every character of the fight in order (the dead too, as
/// the original; <c>trigvolume_count</c> skips them) that the volume admits: not Disabled, PlayerOnly admits only the
/// player, and the team mask (a child volume uses its parent's). Each character remembers up to
/// <see cref="MaxRemembered"/> volumes it is in: entering one it does not remember (with room left) remembers it and
/// fires entry; every tick inside fires inside (the entry tick too); leaving forgets it and fires exit. A child volume
/// fires its parent's functions as well. A function fires unless its Disabled bit is set and sets that bit after firing
/// when its Once bit is set. The calls of a volume's pass run at its end, with the character's name (R-BslEvents).
/// Disabling a volume makes every character forget it, so enabling it again while inside fires entry again.
/// </summary>
public sealed partial class TriggerVolumes : ILevelSystem
{
    /// <summary>How many volumes a character remembers at once (the original's limit).</summary>
    public const int MaxRemembered = 4;

    private const TriggerVolumeFlags AllFunctions =
        TriggerVolumeFlags.EntryDisabled | TriggerVolumeFlags.InsideDisabled | TriggerVolumeFlags.ExitDisabled;

    private readonly LevelWorld _world;
    private readonly List<TriggerVolumeState> _all = new();
    private readonly Dictionary<Fighter, List<TriggerVolumeState>> _inside = new();
    private readonly List<(string Function, Fighter Who, string Origin)> _calls = new();

    public TriggerVolumes(LevelWorld world)
    {
        _world = world;
        foreach (var v in world.Data.Objects.Records.TriggerVolumes) _all.Add(new TriggerVolumeState(v));
        foreach (var v in _all)
            if (v.Object.ParentId != 0) v.Parent = Find(v.Object.ParentId);
    }

    public IReadOnlyList<TriggerVolumeState> All => _all;

    /// <summary>The first volume of that name (names are case-sensitive).</summary>
    public TriggerVolumeState? Find(string name) => _all.FirstOrDefault(v => v.Name == name);

    public TriggerVolumeState? Find(int id) => _all.FirstOrDefault(v => v.Id == id);

    /// <summary>The volumes a character remembers being in.</summary>
    public IReadOnlyList<TriggerVolumeState> VolumesOf(Fighter fighter) =>
        _inside.TryGetValue(fighter, out var list) ? list : Array.Empty<TriggerVolumeState>();

    /// <summary><c>trigvolume_count</c>: the living characters inside volume <paramref name="id"/> that its own team mask admits.</summary>
    public int Count(int id) =>
        Find(id) is { } v ? _world.Combat.Fighters.Count(f => f.Alive && v.Admits(f, own: true) && v.Contains(f)) : 0;

    /// <summary>A character that left the world without dying (deleted): every volume forgets it, no exit fires.</summary>
    public void Forget(Fighter fighter) => _inside.Remove(fighter);

    /// <summary>Every character forgets the volume (disabling it).</summary>
    public void ForgetVolume(TriggerVolumeState volume)
    {
        foreach (var list in _inside.Values) list.Remove(volume);
    }

    public void Register(CommandRegistry commands)
    {
        commands.Register("trigvolume_enable", "name:string enable:int{0 | 1} [type:string{\"all\" | \"entry\" | \"inside\" | \"exit\"} | ]",
            c => Each(c, v =>
            {
                bool was = v.Enabled;
                string type = c.Has(2) ? c.Str(2) : "all";
                Enable(v, c.Int(1) > 0, type);
                if (was && !v.Enabled && type == "all") RecheckEnd(v, c.Function);
            }));
        commands.Register("trigvolume_reset", "name:string", c => Each(c, v => v.Reset()));
        commands.Register("trigvolume_setscript", "name:string script:string type:string{\"entry\" | \"inside\" | \"exit\"}",
            c => Each(c, v =>
            {
                switch (c.Str(2))
                {
                    case "entry": v.Entry = c.Str(1); break;
                    case "inside": v.Inside = c.Str(1); break;
                    default: v.Exit = c.Str(1); break;
                }
            }));
        commands.Register("trigvolume_trigger", "name:string type:string{\"entry\" | \"inside\" | \"exit\"} [ai_name:string | script_id:int | ]",
            c =>
            {
                var who = c.Has(2) ? _world.Characters.Find(c.Arg(2))?.Fighter : _world.Player;
                if (who is null)
                {
                    c.Missing("character", c.Str(2));
                    return CommandResult.Done();
                }
                var result = Each(c, v => Queue(v, c.Str(1), who));   // this volume's function only
                RunCalls();
                return result;
            });
        commands.Register("trigvolume_count", "trig_id:int", c =>
        {
            if (Find(c.Int(0)) is null) c.Missing("trigger volume", c.Int(0).ToString());
            return CommandResult.Done(BslValue.Of(Count(c.Int(0))));
        }, BslType.Int);
        commands.Register("trigvolume_corpse", "trig_id:int", c => Remove(c, f => !f.Alive && !f.DeathLocked));
        commands.Register("trigvolume_kill", "trig_id:int", c => Remove(c, f => f != _world.Player));
    }

    public void Step(LevelPhase phase)
    {
        if (phase != LevelPhase.Volumes) return;
        foreach (var v in _all)
        {
            foreach (var f in _world.Combat.Fighters)
            {
                if (!v.Enabled || (v.Flags & TriggerVolumeFlags.PlayerOnly) != 0 && f != _world.Player) continue;
                var remembered = _inside.TryGetValue(f, out var list) && list.Contains(v);
                if (v.Admits(f) && v.Contains(f))
                {
                    if (!remembered && (list?.Count ?? 0) < MaxRemembered)
                    {
                        if (list is null) _inside[f] = list = new List<TriggerVolumeState>();
                        list.Add(v);
                        Fire(v, "entry", f);
                    }
                    Fire(v, "inside", f);
                }
                else if (remembered)
                {
                    list!.Remove(v);
                    Fire(v, "exit", f);
                }
            }
            RunCalls();
        }
    }

    public void Hash(StateHasher hasher)
    {
        foreach (var v in _all)
        {
            hasher.Add((int)v.Flags);
            hasher.Add(v.Entry);
            hasher.Add(v.Inside);
            hasher.Add(v.Exit);
        }
        foreach (var (fighter, list) in _inside.OrderBy(kv => kv.Key.Id))
        {
            hasher.Add(fighter.Id);
            foreach (var v in list) hasher.Add(v.Id);
        }
    }

    /// <summary><c>trigvolume_enable name 0|1 [all|entry|inside|exit]</c>.</summary>
    private void Enable(TriggerVolumeState v, bool enable, string type)
    {
        var bit = type switch
        {
            "entry" => TriggerVolumeFlags.EntryDisabled,
            "inside" => TriggerVolumeFlags.InsideDisabled,
            "exit" => TriggerVolumeFlags.ExitDisabled,
            _ => TriggerVolumeFlags.Disabled,
        };
        if (!enable && bit == TriggerVolumeFlags.Disabled) ForgetVolume(v);
        v.Flags = enable ? v.Flags & ~bit : v.Flags | bit;
    }

    /// <summary>Queues one of the volume's functions (and its parent's) for <paramref name="who"/>, honouring Disabled and Once.</summary>
    private void Fire(TriggerVolumeState v, string kind, Fighter who)
    {
        Queue(v, kind, who);
        if (v.Parent is { } parent) Queue(parent, kind, who);
    }

    private void Queue(TriggerVolumeState v, string kind, Fighter who)
    {
        var (function, disabled, once) = kind switch
        {
            "entry" => (v.Entry, TriggerVolumeFlags.EntryDisabled, TriggerVolumeFlags.EntryOnce),
            "inside" => (v.Inside, TriggerVolumeFlags.InsideDisabled, TriggerVolumeFlags.InsideOnce),
            _ => (v.Exit, TriggerVolumeFlags.ExitDisabled, TriggerVolumeFlags.ExitOnce),
        };
        if (function.Length == 0 || (v.Flags & disabled) != 0) return;
        if ((v.Flags & once) != 0) v.Flags |= disabled;
        _calls.Add((function, who, v.Name));
    }

    private void RunCalls()
    {
        var calls = _calls.ToList();
        _calls.Clear();
        foreach (var (function, who, origin) in calls) _world.RunEvent(function, who, origin);
    }

    /// <summary>Applies the command to every volume of the name; a name the level lacks is a missing object (R-MissingIds).</summary>
    private CommandResult Each(CommandContext call, Action<TriggerVolumeState> action)
    {
        var volumes = _all.Where(v => v.Name == call.Str(0)).ToList();
        if (volumes.Count == 0) call.Missing("trigger volume", call.Str(0));
        foreach (var v in volumes) action(v);
        return CommandResult.Done();
    }

    /// <summary>
    /// <c>trigvolume_corpse</c> / <c>trigvolume_kill</c>: the characters inside volume id (any team) that
    /// <paramref name="which"/> selects leave the world at once (no scripts, no drops; R-Delete).
    /// </summary>
    private CommandResult Remove(CommandContext call, Func<Fighter, bool> which)
    {
        if (Find(call.Int(0)) is not { } v)
        {
            call.Missing("trigger volume", call.Int(0).ToString());
            return CommandResult.Done();
        }
        foreach (var f in _world.Combat.Fighters.Where(f => which(f) && v.Contains(f)).ToList()) _world.Characters.Delete(f);
        return CommandResult.Done();
    }
}
