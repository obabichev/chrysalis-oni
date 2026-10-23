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

public static class ObjectClasses
{
    public static readonly Tag DoorTag = Tag.Parse("DOOR"), ConsoleTag = Tag.Parse("CONS"), TriggerTag = Tag.Parse("TRIG"),
        EmitterTag = Tag.Parse("TRGE");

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
