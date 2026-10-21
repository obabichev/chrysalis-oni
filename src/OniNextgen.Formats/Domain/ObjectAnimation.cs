using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>A camera pose in Oni space: location, unit view direction and unit up direction.</summary>
public readonly record struct CameraPose(Vector3 Location, Vector3 View, Vector3 Up);

/// <summary>
/// An OBAN played one frame per tick (R-OBAN, docs/formats/cutscenes.md §2.2, level-objects.md §2.3). Matrices are
/// System.Numerics row-vector matrices: a point p goes to <c>Vector3.Transform(p, m)</c>.
/// </summary>
public sealed class ObjectAnimation
{
    /// <summary>The modelling tool's Z-up frame turned to Oni's Y-up one (+90° about X), applied after the frame's matrix.</summary>
    private static readonly Matrix4x4 FromMax = Matrix4x4.CreateRotationX(MathF.PI / 2);

    public ObjectAnimation(ObanRecord data)
    {
        if (data.Keys.Count == 0) throw new ArgumentException($"OBAN {data.Name} has no keys", nameof(data));
        Data = data;
    }

    public ObanRecord Data { get; }
    public string Name => Data.Name;
    public int FrameCount => Data.FrameCount;

    /// <summary>The door's open frame (50 for every door animation).</summary>
    public int HalfStopFrame => Data.HalfStopFrame;

    public bool Loops => (Data.Flags & (ObanFlags.Loop | ObanFlags.PingPong)) != 0;
    public bool Local => (Data.Flags & ObanFlags.Local) != 0;

    /// <summary>
    /// The animation's matrix at a frame: the key on that frame, or between the two keys around it a linear translation
    /// and a normalized linear quaternion (the second negated when the dot product is negative); the stored quaternion
    /// is conjugated; translate · rotate · base (base applied first); a Local animation is then converted from the Z-up
    /// frame. Frames outside the keys clamp to the first or last key.
    /// </summary>
    public Matrix4x4 Pose(int frame)
    {
        var (rotation, translation) = Sample(frame);
        var m = Data.BaseTransform * Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(translation);
        return Local ? m * FromMax : m;
    }

    /// <summary>The frame's matrix applied in an object's frame (OBOA <c>Transform</c>): world = object · animation.</summary>
    public Matrix4x4 PoseIn(Matrix4x4 objectTransform, int frame) => Pose(frame) * objectTransform;

    /// <summary>A camera at a frame: location = the translation, view = R·(0, 0, −1), up = R·(0, 1, 0) (R-OBAN).</summary>
    public CameraPose Camera(int frame)
    {
        var (rotation, translation) = Sample(frame);
        return new CameraPose(translation, Vector3.Normalize(Vector3.Transform(-Vector3.UnitZ, rotation)),
            Vector3.Normalize(Vector3.Transform(Vector3.UnitY, rotation)));
    }

    /// <summary>The rotation (already conjugated) and translation at a frame.</summary>
    private (Quaternion Rotation, Vector3 Translation) Sample(int frame)
    {
        var keys = Data.Keys;
        if (frame <= keys[0].Frame) return (Quaternion.Conjugate(keys[0].Rotation), keys[0].Translation);
        for (int i = 1; i < keys.Count; i++)
        {
            var b = keys[i];
            if (b.Frame < frame) continue;
            if (b.Frame == frame) return (Quaternion.Conjugate(b.Rotation), b.Translation);
            var a = keys[i - 1];
            float t = (float)(frame - a.Frame) / (b.Frame - a.Frame);
            var to = Quaternion.Dot(a.Rotation, b.Rotation) < 0 ? Quaternion.Negate(b.Rotation) : b.Rotation;
            var q = Quaternion.Normalize(a.Rotation * (1 - t) + to * t);
            return (Quaternion.Conjugate(q), Vector3.Lerp(a.Translation, b.Translation, t));
        }
        var last = keys[^1];
        return (Quaternion.Conjugate(last.Rotation), last.Translation);
    }
}
