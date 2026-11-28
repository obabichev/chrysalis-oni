using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>A door with its class and its OBOA panels (the second only for double doors; level-objects.md §2).</summary>
public sealed record LevelDoor(DoorObject Object, DoorClass? Class, SceneryObject? Panel, SceneryObject? SecondPanel);

/// <summary>
/// A console with its class, its transform (position and the XYZ rotation of the object) and its action marker: the
/// point the character walks to and the facing she takes there (level-objects.md §3.4).
/// </summary>
public sealed record LevelConsole(ConsoleObject Object, ConsoleClass? Class, Matrix4x4 Transform, Vector3 Marker, float MarkerFacing);

/// <summary>A laser trigger with its class (level-objects.md §7).</summary>
public sealed record LevelLaserTrigger(LaserTriggerObject Object, LaserTriggerClass? Class);

/// <summary>A turret with its class (null: the class is missing) and its matrix (level-objects.md §7.2).</summary>
public sealed record LevelTurret(TurretObject Object, TurretClass? Class, Matrix4x4 Transform);

/// <summary>Everything scripts and the level systems need about a level's objects (milestone 5a).</summary>
public sealed class LevelObjects
{
    public required LevelObjectRecords Records { get; init; }
    public required IReadOnlyList<LevelDoor> Doors { get; init; }
    public required IReadOnlyList<LevelConsole> Consoles { get; init; }
    public required IReadOnlyList<LevelLaserTrigger> LaserTriggers { get; init; }
    public IReadOnlyList<LevelTurret> Turrets { get; init; } = Array.Empty<LevelTurret>();

    /// <summary>The animated scenery objects: OBOA slots in use with physics 3 (level-objects.md §5.1).</summary>
    public required IReadOnlyList<SceneryObject> Scenery { get; init; }

    /// <summary>Every OBOA slot, in order (door panels, scenery, unused slots).</summary>
    public required IReadOnlyList<SceneryObject> ObjectSlots { get; init; }

    /// <summary>The level's environment particles (ONLV ENVP: lock lights, lamps).</summary>
    public required IReadOnlyList<EnvParticle> EnvParticles { get; init; }

    public required IReadOnlyList<ObjectQuads> ObjectQuads { get; init; }

    /// <summary>FLAG objects by flag id.</summary>
    public required IReadOnlyDictionary<int, FlagObject> Flags { get; init; }

    /// <summary>Every OBAN of the level file by name without the OBAN prefix.</summary>
    public required IReadOnlyDictionary<string, ObjectAnimation> Animations { get; init; }

    /// <summary>Every FILM of the level file by name without the FILM prefix.</summary>
    public required IReadOnlyDictionary<string, FilmRecord> Films { get; init; }

    public required IReadOnlyList<LoadIssue> Issues { get; init; }

    public static LevelObjects Empty { get; } = new()
    {
        Records = LevelObjectRecords.Empty,
        Doors = Array.Empty<LevelDoor>(),
        Consoles = Array.Empty<LevelConsole>(),
        LaserTriggers = Array.Empty<LevelLaserTrigger>(),
        Scenery = Array.Empty<SceneryObject>(),
        ObjectSlots = Array.Empty<SceneryObject>(),
        EnvParticles = Array.Empty<EnvParticle>(),
        ObjectQuads = Array.Empty<ObjectQuads>(),
        Flags = new Dictionary<int, FlagObject>(),
        Animations = new Dictionary<string, ObjectAnimation>(),
        Films = new Dictionary<string, FilmRecord>(),
        Issues = Array.Empty<LoadIssue>(),
    };

    /// <summary>
    /// An OBJC object's matrix: rotations in degrees about X, then Y, then Z (static axes), then the translation; a +Y
    /// turn by θ takes +Z to (sin θ, 0, cos θ), the CHAR facing convention.
    /// </summary>
    public static Matrix4x4 Transform(Vector3 position, Vector3 rotationDegrees)
    {
        const float rad = MathF.PI / 180f;
        return Matrix4x4.CreateRotationX(rotationDegrees.X * rad) * Matrix4x4.CreateRotationY(rotationDegrees.Y * rad)
            * Matrix4x4.CreateRotationZ(rotationDegrees.Z * rad) * Matrix4x4.CreateTranslation(position);
    }

    /// <summary>
    /// A console's action marker (level-objects.md §3.4): transform × action position, and the facing atan2(−v.x, −v.z)
    /// of the turned action vector in [0, 2π).
    /// </summary>
    public static (Vector3 Marker, float Facing) ActionMarker(Matrix4x4 transform, Vector3 actionPosition, Vector3 actionVector)
    {
        var v = Vector3.TransformNormal(actionVector, transform);
        float facing = MathF.Atan2(-v.X, -v.Z);
        if (facing < 0) facing += 2 * MathF.PI;
        return (Vector3.Transform(actionPosition, transform), facing);
    }
}

public static class LevelObjectsLoader
{
    /// <summary>
    /// Reads the level's objects, the object array, environment particles, the object → quads map, the classes of its
    /// doors, consoles, laser triggers and turrets, and every OBAN and FILM of the level file. Lenient unless
    /// <see cref="LoadOptions.Strict"/>: whatever fails to load is an issue and is left out.
    /// </summary>
    public static LevelObjects Load(LevelFiles files, LoadOptions? options = null)
    {
        options ??= new LoadOptions();
        var issues = new List<LoadIssue>();
        var records = LevelObjectLists.Read(files.Level);
        issues.AddRange(records.Issues);

        T Lenient<T>(Func<T> read, T fallback, string what)
        {
            try
            {
                return read();
            }
            catch (Exception ex) when (!options.Strict && ex is OniFormatException or ArgumentException)
            {
                issues.Add(new LoadIssue($"{what}: {ex.Message}"));
                return fallback;
            }
        }

        var onlvIndex = files.Level.Instances.FirstOrDefault(d => d.Tag == Onlv.Id && !d.IsPlaceholder)?.Index;
        IReadOnlyList<SceneryObject> slots = Array.Empty<SceneryObject>();
        IReadOnlyList<EnvParticle> envParticles = Array.Empty<EnvParticle>();
        IReadOnlyList<ObjectQuads> objectQuads = Array.Empty<ObjectQuads>();
        if (onlvIndex is { } index)
        {
            var onlvRef = new InstanceRef(files.Level, index);
            var onlv = Onlv.Read(onlvRef);
            if (files.Resolve(onlvRef, onlv.ObjectArray) is { } oboa)
                slots = Lenient(() => Oboa.Read(oboa, files, issues), slots, "object array (OBOA)");
            if (files.Resolve(onlvRef, onlv.EnvParticles) is { } envp)
                envParticles = Lenient(() => Envp.Read(envp), envParticles, "environment particles (ENVP)");
            if (files.Resolve(onlvRef, onlv.ObjectQuads) is { } onoa)
                objectQuads = Lenient(() => Onoa.Read(onoa, files), objectQuads, "object quads (ONOA)");
        }

        var doorClasses = new Dictionary<string, DoorClass?>(StringComparer.Ordinal);
        var panels = slots.Where(s => s.InUse && s.Physics != SceneryObject.AnimatedPhysics)
            .GroupBy(s => s.DoorId).ToDictionary(g => g.Key, g => g.First());
        var doors = records.Doors.Select(d =>
        {
            if (!doorClasses.TryGetValue(d.ClassName, out var cls))
                doorClasses[d.ClassName] = cls = Lenient(() => ObjectClasses.Door(files, d.ClassName), null, $"door class {d.ClassName}");
            return new LevelDoor(d, cls, panels.GetValueOrDefault(d.DoorId), panels.GetValueOrDefault(d.DoorId + SceneryObject.SecondPanelId));
        }).ToList();

        var consoleClasses = new Dictionary<string, ConsoleClass?>(StringComparer.Ordinal);
        var consoles = records.Consoles.Select(c =>
        {
            if (!consoleClasses.TryGetValue(c.ClassName, out var cls))
                consoleClasses[c.ClassName] = cls = Lenient(() => ObjectClasses.Console(files, c.ClassName), null, $"console class {c.ClassName}");
            var transform = LevelObjects.Transform(c.Position, c.Rotation);
            var (marker, facing) = cls is null ? (c.Position, 0f) : LevelObjects.ActionMarker(transform, cls.ActionPosition, cls.ActionVector);
            return new LevelConsole(c, cls, transform, marker, facing);
        }).ToList();

        var triggerClasses = new Dictionary<string, LaserTriggerClass?>(StringComparer.Ordinal);
        var lasers = records.LaserTriggers.Select(t =>
        {
            if (!triggerClasses.TryGetValue(t.ClassName, out var cls))
                triggerClasses[t.ClassName] = cls = Lenient(() => ObjectClasses.LaserTrigger(files, t.ClassName), null, $"laser trigger class {t.ClassName}");
            return new LevelLaserTrigger(t, cls);
        }).ToList();

        var turretClasses = new Dictionary<string, TurretClass?>(StringComparer.Ordinal);
        var turrets = records.Turrets.Select(t =>
        {
            if (!turretClasses.TryGetValue(t.ClassName, out var cls))
                turretClasses[t.ClassName] = cls = Lenient(() => ObjectClasses.Turret(files, t.ClassName), null, $"turret class {t.ClassName}");
            return new LevelTurret(t, cls, LevelObjects.Transform(t.Position, t.Rotation));
        }).ToList();

        var animations = new Dictionary<string, ObjectAnimation>(StringComparer.Ordinal);
        var films = new Dictionary<string, FilmRecord>(StringComparer.Ordinal);
        foreach (var d in files.Level.Instances.Where(d => !d.IsPlaceholder && d.Name is not null))
        {
            var instance = new InstanceRef(files.Level, d.Index);
            if (d.Tag == Oban.Id)
            {
                var record = Lenient(() => Oban.Read(instance), null, d.Name!);
                if (record is { Keys.Count: > 0 }) animations[record.Name] = new ObjectAnimation(record);
            }
            else if (d.Tag == Film.Id && Lenient(() => Film.Read(instance, files), null, d.Name!) is { } film)
                films[film.Name] = film;
        }

        var flags = new Dictionary<int, FlagObject>();
        foreach (var f in records.Flags)
            if (!flags.TryAdd(f.FlagId, f)) issues.Add(new LoadIssue($"{files.Level.FileName}: duplicate flag id {f.FlagId}"));

        return new LevelObjects
        {
            Records = records,
            Doors = doors,
            Consoles = consoles,
            LaserTriggers = lasers,
            Turrets = turrets,
            Scenery = slots.Where(s => s.InUse && (s.Physics == SceneryObject.AnimatedPhysics || s.ScriptId != SceneryObject.DoorPanelScriptId)).ToList(),
            ObjectSlots = slots,
            EnvParticles = envParticles,
            ObjectQuads = objectQuads,
            Flags = flags,
            Animations = animations,
            Films = films,
            Issues = issues,
        };
    }
}
