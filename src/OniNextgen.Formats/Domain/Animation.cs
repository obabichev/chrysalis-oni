using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>Keyframes of one bone: rotations relative to the parent, at ascending frames from 0 to frames − 1.</summary>
public sealed record BoneTrack(int[] Frames, Quaternion[] Rotations);

/// <summary>Gameplay data of an animation, as decoded (not used for anything in milestone 2 besides display).</summary>
public sealed record AnimationGameplay(
    TramAttack[] Attacks, TramSelfDamage[] SelfDamage, TramMotionBlur[] MotionBlur, TramShortcut[] Shortcuts,
    TramThrow? Throw, TramFootstep[] Footsteps, TramParticle[] Particles, TramSound[] Sounds, TramExtent[] Extents,
    TramPosition[] Positions);

/// <summary>
/// A decoded animation (docs/formats/animations.md): 60 fps, 19 bone tracks, per-frame pelvis height and horizontal
/// root motion in the character frame (+Z forward, +X left), plus gameplay data.
/// </summary>
public sealed class Animation
{
    public Animation(string name, TramHeader header, BoneTrack[] tracks, float[]? heights, Vector2[] velocities,
        AnimationGameplay gameplay)
    {
        if (tracks.Length != Bones.Count) throw new ArgumentException($"{tracks.Length} tracks", nameof(tracks));
        if (velocities.Length != header.FrameCount || (heights is not null && heights.Length != header.FrameCount))
            throw new ArgumentException("heights and velocities need one entry per frame");
        Name = name;
        Header = header;
        Tracks = tracks;
        Heights = heights;
        Velocities = velocities;
        Gameplay = gameplay;
        RootTravel = new Vector2[velocities.Length + 1];
        for (int f = 0; f < velocities.Length; f++) RootTravel[f + 1] = RootTravel[f] + velocities[f];
    }

    /// <summary>The TRAM instance name, e.g. TRAMKONOKOidle1.</summary>
    public string Name { get; }
    public TramHeader Header { get; }
    public int FrameCount => Header.FrameCount;
    public int FrameRate => Header.FrameRate;
    public IReadOnlyList<BoneTrack> Tracks { get; }

    /// <summary>Absolute pelvis height above the character's floor point per frame; null for RealWorld animations.</summary>
    public float[]? Heights { get; }

    /// <summary>Horizontal pelvis move (x, z) from frame f to f + 1, in the character frame.</summary>
    public Vector2[] Velocities { get; }

    /// <summary>Running sum of <see cref="Velocities"/>: entry f is the root's x/z at frame f (FrameCount + 1 entries).</summary>
    public Vector2[] RootTravel { get; }

    public AnimationGameplay Gameplay { get; }

    public bool IsOverlay => Header.IsOverlay;

    /// <summary>The bones an overlay drives (used + replaced); all bones for a normal animation.</summary>
    public BoneMask AnimatedBones => IsOverlay ? Header.UsedBones | Header.ReplacedBones : BoneMask.All;
}

public static class AnimationLoader
{
    public static Animation Load(InstanceRef tram) =>
        FromRecord(tram.Descriptor.Name ?? $"{tram.File.FileName} #{tram.Index}", Tram.Read(tram));

    public static Animation FromRecord(string name, TramRecord record)
    {
        bool euler = record.Header.KeySize == Tram.EulerKeySize;
        var tracks = record.Tracks.Select(keys => new BoneTrack(
            keys.Select(k => k.Frame).ToArray(),
            keys.Select(k => euler ? FromEuler(k.X, k.Y, k.Z) : FromStoredQuaternion(k.X, k.Y, k.Z, k.W)).ToArray()))
            .ToArray();
        var gameplay = new AnimationGameplay(record.Attacks, record.SelfDamage, record.MotionBlur, record.Shortcuts,
            record.Throw, record.Footsteps, record.Particles, record.Sounds, record.Extents, record.Positions);
        return new Animation(name, record.Header, tracks, record.Heights, record.Velocities, gameplay);
    }

    /// <summary>Euler key in degrees → q = qx(X) · qy(Y) · qz(Z) (Hamilton product: Z applies first), spec §8.5.</summary>
    public static Quaternion FromEuler(float xDegrees, float yDegrees, float zDegrees)
    {
        const float toRadians = MathF.PI / 180f;
        return Quaternion.CreateFromAxisAngle(Vector3.UnitX, xDegrees * toRadians)
               * Quaternion.CreateFromAxisAngle(Vector3.UnitY, yDegrees * toRadians)
               * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, zDegrees * toRadians);
    }

    /// <summary>Quaternion keys are stored conjugated relative to the Euler convention: (x, y, z, w) → (−x, −y, −z, w).</summary>
    public static Quaternion FromStoredQuaternion(float x, float y, float z, float w) => new(-x, -y, -z, w);
}
