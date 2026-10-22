using System.Buffers.Binary;
using System.Text;
using OniNextgen.Formats.Container;

namespace OniNextgen.Formats.Templates;

// Particle classes (BINA 3RAP = PAR3), docs/formats/particles.md §1. Enum names and numbers follow OniSplit's
// Oni.Particles enums, with its spelling fixed where it is a typo (Continous, TurnOffAtTreshold). All values are raw:
// times in seconds, rates per second, angles in degrees (particles.md §2.1); the simulation converts them at load.

public enum ParticleValueKind
{
    Variable = 0, Int16 = 1, Int16Random = 2, Float = 3, FloatRandom = 4, FloatBellCurve = 5, InstanceName = 6,
    Color = 7, ColorRandom = 8, ColorBellCurve = 9, Int32 = 10, TimeCycle = 11,
}

/// <summary>
/// A parameter value (28 bytes, particles.md §1.3). Floats and integers are in A (Int32 and Int16 values are exact
/// there), ranges and bell curves in A/B (min/max, mean/stddev), TimeCycle in A/B (length, scale); colours are
/// uint32 0xAARRGGBB in ColorA/ColorB; Name holds a variable reference or an instance name. A Variable with an empty
/// name means "no value" (<see cref="None"/>); so do the Int16 kinds, which the decoder reads as <see cref="None"/>.
/// </summary>
public readonly record struct ParticleValue(ParticleValueKind Kind, float A, float B, uint ColorA, uint ColorB, string? Name)
{
    public static ParticleValue None => default;

    public bool IsNone => Kind == ParticleValueKind.Variable && string.IsNullOrEmpty(Name);

    public static ParticleValue Float(float value) => new(ParticleValueKind.Float, value, 0, 0, 0, null);
    public static ParticleValue Int(int value) => new(ParticleValueKind.Int32, value, 0, 0, 0, null);
    public static ParticleValue Random(float min, float max) => new(ParticleValueKind.FloatRandom, min, max, 0, 0, null);
    public static ParticleValue BellCurve(float mean, float stdDev) => new(ParticleValueKind.FloatBellCurve, mean, stdDev, 0, 0, null);
    public static ParticleValue Color(uint argb) => new(ParticleValueKind.Color, 0, 0, argb, 0, null);
    public static ParticleValue Variable(string name) => new(ParticleValueKind.Variable, 0, 0, 0, 0, name);
    public static ParticleValue Instance(string name) => new(ParticleValueKind.InstanceName, 0, 0, 0, 0, name);
}

public enum ParticleVariableType : uint { Float = 2, Color = 8, PingPongState = 0x1000 }

/// <summary>A per-particle variable, initialised from <see cref="Initial"/> when the particle is created.</summary>
public sealed record ParticleVariable(string Name, ParticleVariableType Type, ParticleValue Initial);

/// <summary>Event types in OniSplit's order; the index is the slot of the class's action-range table.</summary>
public enum ParticleEvent
{
    Update, Pulse, Start, Stop, BackgroundFxStart, BackgroundFxStop, HitWall, HitCharacter, Lifetime, Explode,
    BrokenLink, Create, Die, NewAttractor, DelayStart, DelayStop,
}

/// <summary>An event's actions: the half-open slice [First, End) of the class's action array.</summary>
public readonly record struct ParticleEventRange(ParticleEvent Event, int First, int End);

/// <summary>Action types with OniSplit's numbers (particles.md §3); the gaps are unnamed in the data.</summary>
public enum ParticleActionType
{
    AnimateLinear = 0, AnimateAccelerated = 1, AnimateRandom = 2, AnimatePingPong = 3, AnimateLoop = 4,
    AnimateToValue = 5, ColorInterpolate = 6, FadeOut = 8, EnableAtTime = 9, DisableAtTime = 10, Die = 11,
    SetLifetime = 12, EmitActivate = 13, EmitDeactivate = 14, EmitParticles = 15, ChangeClass = 16,
    KillLastEmitted = 17, ExplodeLastEmitted = 18, AmbientSound = 20, EndAmbientSound = 21, XXSoundVolume = 22,
    ImpulseSound = 23, DamageChar = 26, DamageBlast = 27, Explode = 28, DamageEnvironment = 29, GlassCharge = 30,
    Stop = 31, RotateX = 33, RotateY = 34, RotateZ = 35, FindAttractor = 37, AttractGravity = 38, AttractHoming = 39,
    AttractSpring = 40, MoveLine = 47, MoveGravity = 48, MoveSpiral = 49, MoveResistance = 50, MoveDrift = 51,
    SetVelocity = 52, SpiralTangent = 53, KillBeyondPoint = 54, CollisionEffect = 55, StickToWall = 56, Bounce = 57,
    XXXCreateDecal = 58, Chop = 59, ImpactEffect = 60, Show = 62, Hide = 63, SetTextureTick = 64,
    RandomTextureFrame = 65, SetVariable = 70, RecalculateAll = 71, EnableAbove = 72, EnableBelow = 73,
    EnableNow = 74, DisableNow = 75, SuperBallTrigger = 77, StopIfBreakable = 78, AvoidWalls = 79, RandomSwirl = 80,
    FloatAbovePlayer = 81, StopIfSlow = 82, SuperParticle = 83, StopLink = 84, CheckLink = 85, BreakLink = 86,
}

/// <summary>
/// One action (424 bytes): its variable-reference outputs (e.g. AnimateToValue's Target) and then its inputs, both in
/// the per-type parameter order of particles.md §3. An input may itself be a variable reference.
/// </summary>
public sealed record ParticleAction(ParticleActionType Type, IReadOnlyList<string> Outputs, IReadOnlyList<ParticleValue> Inputs);

[Flags]
public enum EmitterFlags : uint
{
    None = 0,
    InitiallyOn = 0x1, IncreaseParticleCount = 0x2, TurnOffAtThreshold = 0x4, EmitWithParentVelocity = 0x10,
    Unknown0020 = 0x20, OrientToVelocity = 0x40, InheritTint = 0x80, OnePerAttractor = 0x100, AtLeastOne = 0x200,
    CycleAttractors = 0x400,
}

public enum EmitterRate { Continuous, Random, Instant, Distance, Attractor }
public enum EmitterPosition { Point, Line, Circle, Sphere, Offset, Cylinder, BodySurface, BodyBones }
public enum EmitterDirection { Straight, Random, Cone, Ring, Offset, Inaccurate, Attractor }
public enum EmitterSpeed { Uniform, Stratified }

public enum EmitterOrientation
{
    LocalPosX, LocalNegX, LocalPosY, LocalNegY, LocalPosZ, LocalNegZ, WorldPosX, WorldNegX, WorldPosY, WorldNegY,
    WorldPosZ, WorldNegZ, Velocity = 12, ReverseVelocity, TowardsEmitter, AwayFromEmitter,
}

public enum EmitterLinkKind { None, This, Link, Emitter }

/// <summary>What an emitted particle is linked to: nothing, its emitter particle, the emitter's own link, or the particle last emitted by emitter #<see cref="Emitter"/>.</summary>
public readonly record struct EmitterLink(EmitterLinkKind Kind, int Emitter);

/// <summary>
/// An emitter (444 bytes, particles.md §1.5, §5). Probability is 0..1 (stored × 65535). Parameters p0–p11 are slotted
/// by the shape codes: rate p0–p1, position p2–p4, direction p5–p7, speed p8–p9.
/// </summary>
public sealed record ParticleEmitter(string ClassName, EmitterFlags Flags, short TurnOffThreshold, float Probability,
    float Copies, EmitterLink LinkTo, EmitterRate Rate, EmitterPosition Position, EmitterDirection Direction,
    EmitterSpeed Speed, EmitterOrientation Orientation, EmitterOrientation OrientationUp,
    IReadOnlyList<ParticleValue> Parameters);

public enum AttractorTarget { None, Link, Class, Tag, Characters, Hostiles, EmittedTowards, ParentAttractor, AllCharacters }
public enum AttractorSelector { Distance, Angle }

/// <summary>The class's attractor block (0x228): what FindAttractor looks for and how it picks one. Angles in degrees.</summary>
public sealed record ParticleAttractor(AttractorTarget Target, AttractorSelector Selector, string ClassName,
    ParticleValue MaxDistance, ParticleValue MaxAngle, ParticleValue AngleSelectMin, ParticleValue AngleSelectMax,
    ParticleValue AngleSelectWeight);

/// <summary>Flags at 0x0C (particles.md §1.2). Bits 5–7 are the sprite mode (<see cref="ParticleClassRecord.DisplayType"/>).</summary>
[Flags]
public enum ParticleFlags1 : uint
{
    None = 0,
    Decorative = 0x1, UseSeparateYScale = 0x8, Geometry = 0x100, CollideWithWalls = 0x200, CollideWithChars = 0x400,
    ScaleToVelocity = 0x800, HasVelocity = 0x1000, HasOrientation = 0x2000, HasPositionOffset = 0x4000,
    HasAttachmentMatrix = 0x8000, HasUnknown = 0x10000, HasDecalState = 0x20000, HasTextureStartTick = 0x40000,
    HasTextureTick = 0x80000, HasDamageOwner = 0x100000, HasContrailData = 0x200000, HasLensFlareState = 0x400000,
    HasAttractor = 0x800000, HasCollisionCache = 0x1000000,
    SpriteModeMask = 0xE0,
}

/// <summary>Flags at 0x10 (particles.md §1.2). Bits 5–6 are the detail level below which the class is skipped.</summary>
[Flags]
public enum ParticleFlags2 : uint
{
    None = 0,
    UseSpecialTint = 0x1, DontAttractThroughWalls = 0x2, ExpireOnCutscene = 0x8, DieOnCutscene = 0x10,
    DrawAsSky = 0x100000, DecalFullBrightness = 0x200000, Decal = 0x800000, InitiallyHidden = 0x1000000,
    Invisible = 0x2000000, FadeOutOnEdge = 0x4000000, Vector = 0x8000000, LockPositionToLink = 0x10000000,
    IsContrailEmitter = 0x20000000, LensFlare = 0x40000000, OneSidedEdgeFade = 0x80000000,
    DisableDetailLevelMask = 0x60,
}

/// <summary>How a particle is drawn; the first eight are the sprite modes of flags1 bits 5–7.</summary>
public enum ParticleDisplayType
{
    Sprite, RotatedSprite, Beam, Arrow, Flat, OrientedContrail, Contrail, Discus, Vector, Geometry, Decal,
}

/// <summary>
/// A decoded particle class (raw data units). <see cref="Events"/> lists only the events that have actions, in event
/// order; their ranges index <see cref="Actions"/>.
/// </summary>
public sealed record ParticleClassRecord(string Name, ParticleFlags1 Flags1, ParticleFlags2 Flags2,
    ParticleValue Lifetime, ParticleValue CollisionRadius, float AIDodgeRadius, float AIAlertRadius,
    string FlyBySound, ParticleValue Scale, ParticleValue YScale, ParticleValue Rotation, ParticleValue Alpha,
    string TexGeom, ParticleValue XOffset, ParticleValue XShorten, ParticleValue Tint, ParticleValue EdgeFadeMin,
    ParticleValue EdgeFadeMax, ParticleValue MaxContrailDistance, ParticleValue LensFlareDistance,
    short LensFlareFadeInFrames, short LensFlareFadeOutFrames, short MaxDecals, short DecalFadeFrames,
    ParticleValue DecalWrapAngle, ParticleAttractor Attractor, IReadOnlyList<ParticleVariable> Variables,
    IReadOnlyList<ParticleAction> Actions, IReadOnlyList<ParticleEventRange> Events,
    IReadOnlyList<ParticleEmitter> Emitters)
{
    /// <summary>Geometry if flags1 0x100; else Vector, else Decal (flags2); else the sprite mode (flags1 bits 5–7).</summary>
    public ParticleDisplayType DisplayType =>
        (Flags1 & ParticleFlags1.Geometry) != 0 ? ParticleDisplayType.Geometry
        : (Flags2 & ParticleFlags2.Vector) != 0 ? ParticleDisplayType.Vector
        : (Flags2 & ParticleFlags2.Decal) != 0 ? ParticleDisplayType.Decal
        : (ParticleDisplayType)(((uint)Flags1 >> 5) & 7);

    /// <summary>
    /// The action mask at 0x14: bit <i>i</i> set = Update action <i>i</i> starts switched off in every new particle of
    /// the class [L] (EnableNow/DisableNow and the *AtTime actions then switch it). The lock lights' red/green rides on
    /// it (particles.md §1.2).
    /// </summary>
    public uint ActionMask { get; init; }

    /// <summary>The actions an event runs, in order; empty when the class does not handle the event.</summary>
    public IEnumerable<ParticleAction> ActionsOf(ParticleEvent e)
    {
        foreach (var range in Events)
            if (range.Event == e)
                for (int i = range.First; i < range.End; i++) yield return Actions[i];
    }
}

public static class Par3
{
    /// <summary>The data tag (bytes "3RAP" on disk).</summary>
    public static readonly Tag DataTag = Tag.Parse("PAR3");

    public const int Version = 18;

    public const int HeaderSize = 0x30C, ValueSize = 28, VariableSize = 52, ActionSize = 424, EmitterSize = 444;
    public const int EventCount = 16, ActionReferenceSlots = 8, ActionValueSlots = 8, EmitterParameters = 12;

    /// <summary>Decodes the raw block of a BINA 3RAP (starting at its tag). <paramref name="context"/> names it in errors.</summary>
    public static ParticleClassRecord Read(byte[] data, string name, string context)
    {
        var d = data.AsSpan();
        if (data.Length < HeaderSize || Bina.DataTag(d) != DataTag)
            throw new OniFormatException(context, $"particle class {name}: not a {DataTag} block");
        int version = U16(d, 0x0A);
        if (version != Version)
            throw new OniFormatException(context, $"particle class {name}: version {version}, expected {Version}", offset: 0x0A);
        int variables = U16(d, 0x18), actions = U16(d, 0x1A), emitters = U16(d, 0x1C);
        long end = HeaderSize + (long)variables * VariableSize + (long)actions * ActionSize + (long)emitters * EmitterSize;
        if (end > data.Length)
            throw new OniFormatException(context,
                $"particle class {name}: {variables} variables, {actions} actions and {emitters} emitters need {end} bytes, block has {data.Length}");

        var events = new List<ParticleEventRange>();
        for (int e = 0; e < EventCount; e++)
        {
            int first = U16(d, 0x20 + 4 * e), last = U16(d, 0x22 + 4 * e);
            if (first > last || last > actions)
                throw new OniFormatException(context,
                    $"particle class {name}: event {(ParticleEvent)e} range {first}..{last} outside {actions} actions", offset: 0x20 + 4 * e);
            if (first < last) events.Add(new ParticleEventRange((ParticleEvent)e, first, last));
        }

        int at = HeaderSize;
        var variableList = new ParticleVariable[variables];
        for (int i = 0; i < variables; i++, at += VariableSize)
            variableList[i] = new ParticleVariable(Text(d, at, 16), (ParticleVariableType)U32(d, at + 16), Value(d, at + 24, name, context));
        var actionList = new ParticleAction[actions];
        for (int i = 0; i < actions; i++, at += ActionSize) actionList[i] = Action(d, at, name, context);
        var emitterList = new ParticleEmitter[emitters];
        for (int i = 0; i < emitters; i++, at += EmitterSize) emitterList[i] = Emitter(d, at, name, context);

        ParticleValue V(int offset) => Value(data, offset, name, context);
        return new ParticleClassRecord(
            Name: name, Flags1: (ParticleFlags1)U32(d, 0x0C), Flags2: (ParticleFlags2)U32(d, 0x10),
            Lifetime: V(0x60), CollisionRadius: V(0x7C), AIDodgeRadius: F(d, 0x98), AIAlertRadius: F(d, 0x9C),
            FlyBySound: Text(d, 0xA0, 16),
            Scale: V(0xB0), YScale: V(0xB0 + ValueSize), Rotation: V(0xB0 + 2 * ValueSize), Alpha: V(0xB0 + 3 * ValueSize),
            TexGeom: Text(d, 0x120, 32),
            XOffset: V(0x140), XShorten: V(0x140 + ValueSize), Tint: V(0x140 + 2 * ValueSize),
            EdgeFadeMin: V(0x140 + 3 * ValueSize), EdgeFadeMax: V(0x140 + 4 * ValueSize),
            MaxContrailDistance: V(0x140 + 5 * ValueSize), LensFlareDistance: V(0x140 + 6 * ValueSize),
            LensFlareFadeInFrames: I16(d, 0x204), LensFlareFadeOutFrames: I16(d, 0x206), MaxDecals: I16(d, 0x208),
            DecalFadeFrames: I16(d, 0x20A), DecalWrapAngle: V(0x20C),
            Attractor: new ParticleAttractor((AttractorTarget)I32(d, 0x228), (AttractorSelector)I32(d, 0x22C),
                Text(d, 0x234, 64), V(0x274), V(0x274 + ValueSize), V(0x274 + 2 * ValueSize), V(0x274 + 3 * ValueSize),
                V(0x274 + 4 * ValueSize)),
            Variables: variableList, Actions: actionList, Events: events, Emitters: emitterList) { ActionMask = U32(d, 0x14) };
    }

    // int32 type, 4 runtime bytes, 8 reference slots (char[16] + 8 runtime) at +0x08, 8 values at +0xC8.
    private static ParticleAction Action(ReadOnlySpan<byte> d, int at, string name, string context)
    {
        var outputs = new List<string>();
        for (int i = 0; i < ActionReferenceSlots; i++)
        {
            string reference = Text(d, at + 0x08 + 24 * i, 16);
            if (reference.Length == 0) continue;
            if (outputs.Count != i) throw Gap(context, name, at, "variable reference", i);
            outputs.Add(reference);
        }
        var inputs = new List<ParticleValue>();
        for (int i = 0; i < ActionValueSlots; i++)
        {
            var value = Value(d, at + 0xC8 + ValueSize * i, name, context);
            if (value.IsNone) continue;
            if (inputs.Count != i) throw Gap(context, name, at, "value", i);
            inputs.Add(value);
        }
        return new ParticleAction((ParticleActionType)I32(d, at), outputs, inputs);
    }

    private static OniFormatException Gap(string context, string name, int at, string what, int slot) =>
        new(context, $"particle class {name}: action at 0x{at:X} has an empty {what} slot before slot {slot}", offset: at);

    private static ParticleEmitter Emitter(ReadOnlySpan<byte> d, int at, string name, string context)
    {
        int link = I32(d, at + 0x50);
        var linkTo = link switch
        {
            0 => new EmitterLink(EmitterLinkKind.None, -1),
            1 => new EmitterLink(EmitterLinkKind.This, -1),
            10 => new EmitterLink(EmitterLinkKind.Link, -1),
            >= 2 and <= 9 => new EmitterLink(EmitterLinkKind.Emitter, link - 2),
            _ => throw new OniFormatException(context, $"particle class {name}: emitter link code {link}", offset: at + 0x50),
        };
        var parameters = new ParticleValue[EmitterParameters];
        for (int i = 0; i < EmitterParameters; i++) parameters[i] = Value(d, at + 0x6C + ValueSize * i, name, context);
        return new ParticleEmitter(Text(d, at, 64), (EmitterFlags)U32(d, at + 0x44), I16(d, at + 0x48),
            U16(d, at + 0x4A) / 65535f, F(d, at + 0x4C), linkTo,
            (EmitterRate)I32(d, at + 0x54), (EmitterPosition)I32(d, at + 0x58), (EmitterDirection)I32(d, at + 0x5C),
            (EmitterSpeed)I32(d, at + 0x60), (EmitterOrientation)I32(d, at + 0x64), (EmitterOrientation)I32(d, at + 0x68),
            parameters);
    }

    private static ParticleValue Value(ReadOnlySpan<byte> d, int at, string name, string context)
    {
        var kind = (ParticleValueKind)I32(d, at);
        return kind switch
        {
            ParticleValueKind.Variable => Text(d, at + 4, 16) is { Length: > 0 } v ? ParticleValue.Variable(v) : ParticleValue.None,
            ParticleValueKind.InstanceName => ParticleValue.Instance(Text(d, at + 4, 16)),
            // Int16 kinds occur only as zero filler after an action's last input (2705 slots); OniSplit drops them too.
            ParticleValueKind.Int16 or ParticleValueKind.Int16Random => ParticleValue.None,
            ParticleValueKind.Float => new(kind, F(d, at + 4), 0, 0, 0, null),
            ParticleValueKind.FloatRandom or ParticleValueKind.FloatBellCurve or ParticleValueKind.TimeCycle =>
                new(kind, F(d, at + 4), F(d, at + 8), 0, 0, null),
            ParticleValueKind.Color => new(kind, 0, 0, U32(d, at + 4), 0, null),
            ParticleValueKind.ColorRandom or ParticleValueKind.ColorBellCurve => new(kind, 0, 0, U32(d, at + 4), U32(d, at + 8), null),
            ParticleValueKind.Int32 => new(kind, I32(d, at + 4), 0, 0, 0, null),
            _ => throw new OniFormatException(context, $"particle class {name}: value type {(int)kind} at 0x{at:X}", offset: at),
        };
    }

    private static int U16(ReadOnlySpan<byte> d, int at) => BinaryPrimitives.ReadUInt16LittleEndian(d[at..]);
    private static short I16(ReadOnlySpan<byte> d, int at) => BinaryPrimitives.ReadInt16LittleEndian(d[at..]);
    private static uint U32(ReadOnlySpan<byte> d, int at) => BinaryPrimitives.ReadUInt32LittleEndian(d[at..]);
    private static int I32(ReadOnlySpan<byte> d, int at) => BinaryPrimitives.ReadInt32LittleEndian(d[at..]);
    private static float F(ReadOnlySpan<byte> d, int at) => BinaryPrimitives.ReadSingleLittleEndian(d[at..]);

    private static string Text(ReadOnlySpan<byte> d, int at, int length)
    {
        var bytes = d.Slice(at, length);
        int end = bytes.IndexOf((byte)0);
        return Encoding.Latin1.GetString(end < 0 ? bytes : bytes[..end]);
    }
}
