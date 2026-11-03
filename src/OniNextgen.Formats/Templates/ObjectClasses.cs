using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;

namespace OniNextgen.Formats.Templates;

/// <summary>
/// A DOOR class (level0, docs/formats/level-objects.md §2.2): the panels' OBAN, the impulse sounds and the AI-noise
/// fields: the noise the door makes when it opens (<see cref="AiSoundType"/> null: none), which noises pass it while it
/// is not open, and how much it muffles them (<see cref="AiSoundAttenuation"/>, the muffle fraction 0–1).
/// </summary>
public sealed record DoorClass(string Name, ObjectAnimation? Animation, string OpenSound, string CloseSound,
    float AiSoundAttenuation, AiSoundType? AiSoundType = null, float AiSoundRadius = 0, DoorSoundAllow AiSoundAllow = DoorSoundAllow.Gunfire)
{
    /// <summary>Whether a noise of type <paramref name="type"/> passes the door while it is not open [L].</summary>
    public bool Passes(AiSoundType type) => AiSoundAllow switch
    {
        DoorSoundAllow.All => true,
        DoorSoundAllow.Shouting => type is Templates.AiSoundType.Danger or Templates.AiSoundType.Melee or Templates.AiSoundType.Gunshot,
        DoorSoundAllow.Gunfire => type == Templates.AiSoundType.Gunshot,
        _ => false,
    };

    /// <summary>
    /// What a passing noise's distance is multiplied by beyond the closed door [L]: 1 / (1 − muffle), so 0.5 doubles it;
    /// 1 with no muffle; null when the muffle (above 0.99) stops every noise.
    /// </summary>
    public float? AiSoundDistanceFactor => AiSoundAttenuation > 0.99f ? null
        : AiSoundAttenuation > 0 ? 1 / (1 - AiSoundAttenuation) : 1;
}

/// <summary>
/// A CONS class (level-objects.md §3.3): the action position and vector in console space, the alarm prompt flag, the
/// screen mesh (drawn at the console's transform with the state's texture) and the class default screen names.
/// </summary>
public sealed record ConsoleClass(string Name, Vector3 ActionPosition, Vector3 ActionVector, bool AlarmPrompt,
    SceneryMesh? Screen, IReadOnlyList<string> DefaultScreens);

/// <summary>
/// A TRIG class (level-objects.md §7): sounds, the beam texture (the global <c>TXMPlaser_contrail</c>; the beam is drawn
/// in the object's colour), the emitter mesh and its emit point and direction in trigger space (TRGE), the base mesh
/// and the sweep animation (OBAN).
/// </summary>
public sealed record LaserTriggerClass(string Name, string ActiveSound, string HitSound, Texture? Beam, SceneryMesh? Emitter,
    SceneryMesh? Base, Vector3 EmitterPosition, Vector3 EmitterDirection, ObjectAnimation? Animation);

/// <summary>
/// One particle slot of a TURR class (level-objects.md §7.2): the class name, the ticks between shots of a shot slot
/// (garbage 0xDEAD elsewhere), the firing-mode owner (0 the shot slot, −1 flash, shell and smoke, which follow every
/// shot) and the matrix in barrel space (rows = the particle's X, Y, Z axes and position, as an ONWC slot).
/// </summary>
public sealed record TurretSlot(string ClassName, int ShotDelay, int Owner, Matrix4x4 Transform);

/// <summary>
/// A TURR class (level0, level-objects.md §7.2). The base mesh is baked into the level, so only the arm (turns about Y)
/// and the barrel (tilts) are drawn. Angles in radians, speeds in radians per tick, <see cref="Timeout"/> in ticks. The
/// targeting block is the ONCC one and the skill block a single AIWeaponSkill (weapons.md §6.2). The class has no hit
/// points or any other damage field.
/// </summary>
public sealed record TurretClass(string Name, SceneryMesh? Arm, SceneryMesh? Barrel, Vector3 ArmTranslation, Vector3 BarrelTranslation,
    IReadOnlyList<TurretSlot> Slots, bool NoWildShots, float PredictionSpeed, float AimRadius, float AiSoundRadius,
    float StartleMissAngle, float StartleMissDistance, float PredictAmount, int PredictDelayFrames, int PredictVelocityFrames,
    float BestAimingAngle, int Timeout, float MinElevation, float MaxElevation, float MinAzimuth, float MaxAzimuth,
    float VerticalSpeed, float HorizontalSpeed, string ActiveSound);

public static class ObjectClasses
{
    public static readonly Tag DoorTag = Tag.Parse("DOOR"), ConsoleTag = Tag.Parse("CONS"), TriggerTag = Tag.Parse("TRIG"),
        EmitterTag = Tag.Parse("TRGE"), TurretTag = Tag.Parse("TURR");

    /// <summary>A TURR class holds room for this many particle slots (<see cref="TurretSlotSize"/> bytes each, from 0x94).</summary>
    public const int TurretSlotCapacity = 16, TurretSlotSize = 0x4C;

    /// <summary>The texture laser beams are drawn with (a contrail between the emitter and the hit point).</summary>
    public const string BeamTexture = "TXMPlaser_contrail";

    /// <summary>The DOOR class <c>DOOR&lt;name&gt;</c> (level file first, then level0); null when it does not exist.</summary>
    public static DoorClass? Door(LevelFiles files, string name)
    {
        if (Find(files, DoorTag, name) is not { } instance) return null;
        int animation;
        float muffle, aiRadius;
        uint allow, aiType;
        string open, close;
        {
            var r = new InstanceReader(instance, DoorTag);
            animation = r.ReadInt32(0x10);
            muffle = r.ReadSingle(0x14);
            allow = r.ReadUInt32(0x18);
            aiType = r.ReadUInt32(0x1C);
            aiRadius = r.ReadSingle(0x20);
            open = r.ReadFixedString(0x24, 32);
            close = r.ReadFixedString(0x44, 32);
        }
        // AI sound type 0xFFFFFFFF: the door makes no AI noise.
        return new DoorClass(name, Animation(files, instance, animation), open, close, muffle,
            aiType == uint.MaxValue ? null : (AiSoundType)aiType, aiRadius, (DoorSoundAllow)allow);
    }

    /// <summary>The CONS class <c>CONS&lt;name&gt;</c>; null when it does not exist.</summary>
    public static ConsoleClass? Console(LevelFiles files, string name)
    {
        if (Find(files, ConsoleTag, name) is not { } instance) return null;
        uint flags;
        Vector3 position, vector;
        int screen;
        string[] screens;
        {
            var r = new InstanceReader(instance, ConsoleTag);
            flags = r.ReadUInt32(0x08);
            position = r.ReadVector3(0x0C);
            vector = r.ReadVector3(0x18);
            screen = r.ReadInt32(0x28);
            screens = new[] { r.ReadFixedString(0x30, 32), r.ReadFixedString(0x50, 32), r.ReadFixedString(0x70, 32) };
        }
        var mesh = files.Resolve(instance, screen) is { } m3gm
            ? Oboa.LoadMesh(files, m3gm, new Dictionary<(string, int), Texture?>(), new List<LoadIssue>())
            : null;
        return new ConsoleClass(name, position, vector, (flags & 1) != 0, mesh, screens);
    }

    /// <summary>The TRIG class <c>TRIG&lt;name&gt;</c> with its emitter (TRGE); null when it does not exist.</summary>
    public static LaserTriggerClass? LaserTrigger(LevelFiles files, string name)
    {
        if (Find(files, TriggerTag, name) is not { } instance) return null;
        int baseMesh, emitter, animation;
        string active, hit;
        {
            var r = new InstanceReader(instance, TriggerTag);
            baseMesh = r.ReadInt32(0x18);
            emitter = r.ReadInt32(0x24);
            animation = r.ReadInt32(0x28);
            active = r.ReadFixedString(0x2C, 32);
            hit = r.ReadFixedString(0x4C, 32);
        }
        var textures = new Dictionary<(string, int), Texture?>();
        var issues = new List<LoadIssue>();
        Vector3 emitPosition = Vector3.Zero, emitDirection = -Vector3.UnitX;
        SceneryMesh? emitterMesh = null;
        if (files.Resolve(instance, emitter) is { } trge)
        {
            int geometry;
            {
                var r = new InstanceReader(trge, EmitterTag);
                emitPosition = r.ReadVector3(0x08);
                emitDirection = r.ReadVector3(0x14);
                geometry = r.ReadInt32(0x20);
            }
            if (files.Resolve(trge, geometry) is { } m3gm) emitterMesh = Oboa.LoadMesh(files, m3gm, textures, issues);
        }
        var baseGeometry = files.Resolve(instance, baseMesh) is { } b ? Oboa.LoadMesh(files, b, textures, issues) : null;
        Texture? beam = null;
        if (files.Globals.TryFind(BeamTexture, out int beamIndex)) beam = TextureLoader.Load(new InstanceRef(files.Globals, beamIndex));
        return new LaserTriggerClass(name, active, hit, beam, emitterMesh, baseGeometry, emitPosition, emitDirection,
            Animation(files, instance, animation));
    }

    /// <summary>The TURR class <c>TURR&lt;name&gt;</c> (level-objects.md §7.2); null when it does not exist.</summary>
    public static TurretClass? Turret(LevelFiles files, string name)
    {
        if (Find(files, TurretTag, name) is not { } instance) return null;
        var r = new InstanceReader(instance, TurretTag);
        int count = Math.Min((int)r.ReadUInt16(0x56), TurretSlotCapacity);
        var slots = new List<TurretSlot>(count);
        for (int i = 0; i < count; i++)
        {
            int at = 0x94 + i * TurretSlotSize;
            var m = new float[12];
            for (int k = 0; k < 12; k++) m[k] = r.ReadSingle(at + 0x18 + k * 4);
            slots.Add(new TurretSlot(r.ReadFixedString(at, 16), (short)r.ReadUInt16(at + 0x14), (short)r.ReadUInt16(at + 0x16), new Matrix4x4(
                m[0], m[1], m[2], 0, m[3], m[4], m[5], 0, m[6], m[7], m[8], 0, m[9], m[10], m[11], 1)));
        }
        var textures = new Dictionary<(string, int), Texture?>();
        var issues = new List<LoadIssue>();
        SceneryMesh? Mesh(int link) => files.Resolve(instance, link) is { } m3gm ? Oboa.LoadMesh(files, m3gm, textures, issues) : null;
        return new TurretClass(name, Mesh(r.ReadInt32(0x6C)), Mesh(r.ReadInt32(0x74)), r.ReadVector3(0x7C), r.ReadVector3(0x88), slots,
            (r.ReadUInt32(0x554) & 1) != 0, r.ReadSingle(0x5A0), r.ReadSingle(0x5A8), r.ReadSingle(0x5AC),
            r.ReadSingle(0x5D4), r.ReadSingle(0x5D8), r.ReadSingle(0x5DC), r.ReadInt32(0x5E4), r.ReadInt32(0x5E8),
            r.ReadSingle(0x5F4), r.ReadInt32(0x608), r.ReadSingle(0x60C), r.ReadSingle(0x610), r.ReadSingle(0x614), r.ReadSingle(0x618),
            r.ReadSingle(0x61C), r.ReadSingle(0x620), r.ReadFixedString(0x624, 32));
    }

    private static ObjectAnimation? Animation(LevelFiles files, InstanceRef from, int link) =>
        files.Resolve(from, link) is { } oban && Oban.Read(oban) is { Keys.Count: > 0 } record ? new ObjectAnimation(record) : null;

    private static InstanceRef? Find(LevelFiles files, Tag tag, string name)
    {
        string full = tag + name;
        if (files.Level.TryFind(full, out int i) && files.ResolvePlaceholder(new InstanceRef(files.Level, i)) is { } local)
            return local;
        if (files.Globals.TryFind(full, out int g)) return new InstanceRef(files.Globals, g);
        return null;
    }
}
