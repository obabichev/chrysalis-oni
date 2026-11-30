using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Scripting;

namespace OniNextgen.Simulation;

public sealed partial class LevelWorld
{
    /// <summary>
    /// The world at a tick boundary as a snapshot (spec §4.1). Only between <see cref="Step"/> calls. <paramref name="host"/> is the
    /// host's own section (its camera), kept as it is.
    /// </summary>
    public Snapshot Capture(string gameVersion, byte[]? host = null)
    {
        var tables = new StateTables(this);
        var sections = new List<(string, byte[])>();
        foreach (var (tag, body) in Sections())
        {
            var writer = new StateWriter(tables);
            body(writer);
            sections.Add((tag, writer.ToArray()));
            writer.Release();
        }
        var rows = new StateWriter(tables);
        tables.Rows(rows);
        sections.Insert(0, (RowsTag, rows.ToArray()));
        rows.Release();
        sections.Add((HostTag, host ?? Array.Empty<byte>()));
        return new Snapshot { GameVersion = gameVersion, Level = Data.Number, Edition = Data.Edition, Tick = Tick, Sections = sections, GhostFighters = tables.GhostFighters };
    }

    /// <summary>
    /// Instead of <see cref="Start"/> (spec §4.2): this new world, its constructors having made every closure and system,
    /// takes the snapshot's state. No event, cue or script fires. A snapshot of another level or other data throws and the
    /// world must be dropped.
    /// </summary>
    public void Restore(Snapshot snapshot)
    {
        if (_started) throw new InvalidOperationException("the level has already started");
        if (snapshot.Level != Data.Number || snapshot.Edition != Data.Edition) throw new SnapshotVersionException($"a snapshot of level {snapshot.Level}, this is level {Data.Number}");
        _started = true;
        if (Options.Scripts && Data.Scripts is { } load)
        {
            foreach (var d in load.Diagnostics) Log.Report(d);
            Scripts.Load(load.Files);
        }
        var tables = new StateTables(this);
        var rows = new StateReader(snapshot.Section(RowsTag), tables, snapshot.Version);
        tables.Rows(rows);
        if (!rows.AtEnd) throw new SnapshotException($"section {RowsTag} has bytes left: the rows read less than they write");
        tables.MakeBrains();
        foreach (var (tag, body) in Sections())
        {
            var reader = new StateReader(snapshot.Section(tag), tables, snapshot.Version);
            body(reader);
            if (!reader.AtEnd) throw new SnapshotException($"section {tag} has bytes left: a State reads less than it writes");
        }
        if (Player is { } player)
        {
            player.Spared = HasNoControl;   // as Start does
            player.ReloadRule = PlayerReloadRule;   // a setting: today's, not the save's
            player.MeleeBuffer = PlayerMeleeBuffer;
        }
        Pieces.MarkAllChanged();
    }

    /// <summary>After a restore: the cues a new sound player needs to hear what is already sounding (spec §4.2).</summary>
    public void ResyncSounds() => Sound.OutputOnly(() =>
    {
        GameSounds.Resync();
        Combat.Particles.ResyncSounds();
    });

    /// <summary>The strict hash of everything a save keeps (spec §4.1).</summary>
    public ulong FullHash() => FullWalk().Hash.Value;

    /// <summary>The strict hash per section, for telling where two worlds parted (the Godot check has no deep compare).</summary>
    public IReadOnlyList<(string Section, ulong Hash)> SectionHashes()
    {
        var tables = new StateTables(this);
        var result = new List<(string, ulong)>();
        foreach (var (tag, body) in Sections())
        {
            var hash = new StateHashVisitor(tables);
            body(hash);
            result.Add((tag, hash.Value));
        }
        return result;
    }

    /// <summary>The ghosts of this world right now (for the deep compare in tests).</summary>
    internal IEnumerable<object> GhostsNow() => FullWalk().Tables.Ghosts;

    private (StateTables Tables, StateHashVisitor Hash) FullWalk()
    {
        var tables = new StateTables(this);
        var hash = new StateHashVisitor(tables);
        foreach (var (_, body) in Sections()) body(hash);
        tables.Rows(hash);
        return (tables, hash);
    }

    private const string RowsTag = "ROWS", HostTag = "HOST";

    /// <summary>The sections in reading order; each is one walk. The scripts come first, since the others name their tasks.</summary>
    private IEnumerable<(string Tag, Action<IStateVisitor> Body)> Sections()
    {
        yield return ("SCRP", v =>
        {
            Scripts.VisitState(v);
            Variables.VisitState(v);
        });
        yield return ("CORE", VisitState);
        yield return ("COMB", Combat.VisitState);
        for (int i = 0; i < _systems.Count; i++)
        {
            var system = _systems[i];
            string tag = $"S{i:000}";
            yield return (tag, v =>
            {
                SystemName(v, tag, system);
                system.VisitState(v);
            });
        }
        yield return ("LINK", VisitLinks);
    }

    /// <summary>
    /// A system's section starts with its type's name (final review I2): sections are bound by place, so systems reordered between two builds
    /// refuse by name instead of reading one system's bytes as another's.
    /// </summary>
    private static void SystemName(IStateVisitor v, string tag, ILevelSystem system)
    {
        string name = system.GetType().Name;
        string? read = v.Str(name);
        if (v.Loading && read != name) throw new SnapshotException($"section {tag} holds the system {read}, this game has {name} there");
    }

    private const int DriverNone = 0, DriverHold = 1, DriverFilm = 2, DriverNeutral = 3, DriverTalk = 4, DriverErrand = 5;

    /// <summary>What can only be linked once every system is loaded: each fighter's driver.</summary>
    private void VisitLinks(IStateVisitor v) => VisitDrivers(v);

    private void VisitDrivers(IStateVisitor v)
    {
        // Before the fighters: a conversation asks by identity whether its neutral still has its driver, also when the fighter let go of it just before the save.
        if (v.Loading) Neutrals.RelinkSession();
        foreach (var f in Combat.Fighters)
        {
            int kind = v.Int(v.Loading ? 0 : DriverKind(f));
            if (!v.Loading) continue;
            f.Driver = kind switch
            {
                DriverNone => null,
                DriverHold => Consoles.HoldBrain,
                DriverFilm => Overrides.FilmDriverOf(f),
                DriverNeutral => Neutrals.RelinkNeutral(),
                DriverTalk => Neutrals.RelinkPlayer(),
                DriverErrand => ErrandDriver(),
                _ => throw new SnapshotException($"driver kind {kind}"),
            };
        }
    }

    /// <summary>What drives <paramref name="f"/>. A sixth kind added later refuses to save rather than coming back driverless.</summary>
    private int DriverKind(Fighter f)
    {
        if (f.Driver is not { } driver) return DriverNone;
        if (driver == Consoles.HoldBrain) return DriverHold;
        if (Overrides.IsFilmDriver(f, driver)) return DriverFilm;
        if (Neutrals.IsNeutralDriver(driver)) return DriverNeutral;
        if (Neutrals.IsPlayerDriver(driver)) return DriverTalk;
        if (driver == _errandDriver) return DriverErrand;
        throw new SnapshotException($"{f.Name} #{f.Id} has a driver of an unknown kind ({driver.GetType().Name}): add it to LevelWorld.DriverKind");
    }

    /// <summary>The world's own fields.</summary>
    private void VisitState(IStateVisitor v)
    {
        Tick = v.Int(Tick);
        Outcome = v.Enum(Outcome);
        Letterbox = v.Bool(Letterbox);
        AllPassive = v.Bool(AllPassive);
        TakeControl = v.Bool(TakeControl);
        Fog = StateCodecs.Fog(v, Fog);
        _fogTarget = v.Float(_fogTarget);
        _fogDelta = v.Float(_fogDelta);
        _fogTicks = v.Int(_fogTicks);
        _star = v.Fighter(_star);
        Player = v.Fighter(Player);
        DebugLine = v.Str(DebugLine) ?? "";
        v.Map(_characters, static (s, f) => s.Fighter(f)!, static (s, c) => (s.Str(c.Name) ?? "", StateCodecs.Scripts(s, c.Scripts)), StateOrder.Fighters);
        Pieces.VisitState(v);
        InputLock.VisitState(v);
        PlayerBrain.VisitState(v);
        VisitModal(v);
        VisitErrand(v);
    }

    /// <summary>Task 8.</summary>
    partial void VisitModal(IStateVisitor v);

    /// <summary>Only <see cref="MovePlayerTo"/> makes an errand, on a player there is; a respawn drops it first. So an errand with no player is a damaged file.</summary>
    private void VisitErrand(IStateVisitor v) =>
        PlayerErrand = v.Ref(PlayerErrand, (s, e) => PathFollower.Item(s, e, this, Player ?? throw new SnapshotException("an errand with no player"), WatchErrand));
}
