using System.Numerics;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Domain;

/// <summary>A part's placement in the character frame: rotate the part's local geometry, then move it to Position.</summary>
public readonly record struct BoneTransform(Vector3 Position, Quaternion Rotation)
{
    public Vector3 Apply(Vector3 local) => Position + Vector3.Transform(local, Rotation);
}

/// <summary>
/// 19 local rotations (relative to the parent part) plus the pelvis position in the character frame
/// (Oni units: +Y up, +Z forward, +X to the character's left).
/// </summary>
public sealed class Pose
{
    public Pose(Quaternion[] rotations, Vector3 root)
    {
        if (rotations.Length != Bones.Count) throw new ArgumentException($"{rotations.Length} rotations", nameof(rotations));
        Rotations = rotations;
        Root = root;
    }

    /// <summary>No rotations, pelvis at the origin: the body's (unreadable) rest pose.</summary>
    public static Pose Rest => new(Enumerable.Repeat(Quaternion.Identity, Bones.Count).ToArray(), Vector3.Zero);

    public Quaternion[] Rotations { get; }
    public Vector3 Root { get; }

    /// <summary>
    /// Each part's transform in the character frame: World[i] = World[parent] · Translate(offset[i]) · Rotate(q[i]);
    /// the pelvis starts from Translate(Root).
    /// </summary>
    public BoneTransform[] World(Body body)
    {
        var world = new BoneTransform[Bones.Count];
        for (int i = 0; i < Bones.Count; i++)
        {
            var part = body.Parts[i];
            world[i] = part.Parent < 0
                ? new BoneTransform(Root + part.Offset, Rotations[i])
                : new BoneTransform(world[part.Parent].Apply(part.Offset), world[part.Parent].Rotation * Rotations[i]);
        }
        return world;
    }
}

/// <summary>Samples animations at any time (docs/formats/animations.md, spec §8.5–8.7).</summary>
public static class PoseSampler
{
    public const int FramesPerSecond = 60;

    /// <summary>The pose at <paramref name="seconds"/> (60 frames per second).</summary>
    public static Pose Sample(Animation animation, double seconds, bool loop = true, bool rootMotion = true) =>
        SampleFrame(animation, seconds * FramesPerSecond, loop, rootMotion);

    /// <summary>
    /// The pose at a fractional frame. An animation of N frames lasts N ticks: keys cover frames 0..N−1, and when looping
    /// the last tick blends from frame N−1 into frame 0 while the root keeps moving with the last velocity; each completed
    /// loop adds the whole travel. Without looping the frame is clamped to 0..N−1. With <paramref name="rootMotion"/> off,
    /// the pelvis keeps its height but stays at x = z = 0.
    /// </summary>
    public static Pose SampleFrame(Animation animation, double frame, bool loop = true, bool rootMotion = true)
    {
        int n = animation.FrameCount;
        double loops = 0;
        double f;
        if (loop)
        {
            loops = Math.Floor(frame / n);
            f = frame - loops * n;
            if (f >= n) { f = 0; loops += 1; }   // rounding reached the next loop boundary: it is frame 0 of the next loop
        }
        else
        {
            f = Math.Clamp(frame, 0, n - 1);
        }
        int i = (int)Math.Floor(f);
        float t = (float)(f - i);
        bool wrapping = i == n - 1 && t > 0;

        var rotations = new Quaternion[Bones.Count];
        for (int b = 0; b < Bones.Count; b++)
        {
            var track = animation.Tracks[b];
            rotations[b] = wrapping ? Nlerp(RotationAt(track, n - 1), RotationAt(track, 0), t) : RotationAt(track, f);
        }

        float height = 0;
        if (animation.Heights is { } h)
            height = wrapping ? Lerp(h[n - 1], h[0], t) : i < n - 1 ? Lerp(h[i], h[i + 1], t) : h[i];

        var travel = Vector2.Zero;
        if (rootMotion)
            travel = animation.RootTravel[i] + animation.Velocities[i] * t + animation.RootTravel[n] * (float)loops;

        return new Pose(rotations, new Vector3(travel.X, height, travel.Y));
    }

    /// <summary>
    /// Plays an overlay on top of a base pose: replaced bones take the overlay's rotation, used bones get the overlay's
    /// rotation applied after the base (base · overlay), other bones and the root keep the base pose.
    /// </summary>
    public static Pose ApplyOverlay(Pose basePose, Animation overlay, double frame, bool loop = true)
    {
        var sampled = SampleFrame(overlay, frame, loop, rootMotion: false);
        var rotations = (Quaternion[])basePose.Rotations.Clone();
        for (int b = 0; b < Bones.Count; b++)
        {
            if (overlay.Header.ReplacedBones.Contains(b)) rotations[b] = sampled.Rotations[b];
            else if (overlay.Header.UsedBones.Contains(b)) rotations[b] = Quaternion.Normalize(rotations[b] * sampled.Rotations[b]);
        }
        return new Pose(rotations, basePose.Root);
    }

    /// <summary>Normalized linear interpolation with hemisphere correction: normalize(a + (s·b − a)·t), s = sign(a·b).</summary>
    public static Quaternion Nlerp(Quaternion a, Quaternion b, float t)
    {
        if (Quaternion.Dot(a, b) < 0) b = -b;
        return Quaternion.Normalize(new Quaternion(
            a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t, a.W + (b.W - a.W) * t));
    }

    /// <summary>The track's rotation at a frame in 0..N−1, blending between the surrounding keys.</summary>
    private static Quaternion RotationAt(BoneTrack track, double frame)
    {
        int k = Array.BinarySearch(track.Frames, (int)Math.Floor(frame));
        if (k < 0) k = ~k - 1;
        if (k >= track.Frames.Length - 1) return Quaternion.Normalize(track.Rotations[^1]);
        float t = (float)((frame - track.Frames[k]) / (track.Frames[k + 1] - track.Frames[k]));
        return Nlerp(track.Rotations[k], track.Rotations[k + 1], t);
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
}
