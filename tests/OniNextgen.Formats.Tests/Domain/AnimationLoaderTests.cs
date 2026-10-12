using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Domain;

public class AnimationLoaderTests
{
    private static Animation Load(TramWriter tram)
    {
        var raw = new RawBlob();
        var b = new DatFileBuilder();
        b.Add("TRAM", "TRAMtest", tram.Build(raw));
        return AnimationLoader.Load(new InstanceRef(InstanceFile.Parse("t.dat", b.Build(), raw.ToRawFile()), 0));
    }

    private static void Near(Quaternion expected, Quaternion actual, float tolerance = 1e-6f)
    {
        if (Quaternion.Dot(expected, actual) < 0) actual = -actual;
        Assert.True(Vector4.Distance(new Vector4(expected.X, expected.Y, expected.Z, expected.W),
            new Vector4(actual.X, actual.Y, actual.Z, actual.W)) <= tolerance, $"expected {expected}, got {actual}");
    }

    [Fact]
    public void Euler_angles_compose_x_then_y_then_z_with_z_applied_first()
    {
        var q = AnimationLoader.FromEuler(90, 90, 0);
        // Rotating +Z by 90° about Y gives +X, then 90° about X keeps +X.
        Assert.True(Vector3.Distance(Vector3.UnitX, Vector3.Transform(Vector3.UnitZ, q)) < 1e-6f);
        var z = AnimationLoader.FromEuler(0, 0, 90);
        Assert.True(Vector3.Distance(Vector3.UnitY, Vector3.Transform(Vector3.UnitX, z)) < 1e-6f);
        Near(AnimationLoader.FromEuler(30, 0, 0) * AnimationLoader.FromEuler(0, 40, 0) * AnimationLoader.FromEuler(0, 0, 50),
            AnimationLoader.FromEuler(30, 40, 50));
    }

    [Fact]
    public void Stored_quaternions_are_conjugated()
    {
        Assert.Equal(new Quaternion(-0.1f, -0.2f, -0.3f, 0.9f), AnimationLoader.FromStoredQuaternion(0.1f, 0.2f, 0.3f, 0.9f));
    }

    [Fact]
    public void Tracks_become_quaternions_at_their_key_frames()
    {
        var animation = Load(new TramWriter(frames: 4).EulerKeys(Bone.LeftThigh, (0, 0, 0, 16384), (3, 0, 0, 0)));

        Assert.Equal("TRAMtest", animation.Name);
        Assert.Equal(4, animation.FrameCount);
        Assert.Equal(60, animation.FrameRate);
        var thigh = animation.Tracks[(int)Bone.LeftThigh];
        Assert.Equal(new[] { 0, 3 }, thigh.Frames);
        Near(AnimationLoader.FromEuler(0, 0, 16384 * 360f / 65535f), thigh.Rotations[0]);
        Near(Quaternion.Identity, thigh.Rotations[1]);
        Assert.Equal(BoneMask.All, animation.AnimatedBones);
    }

    [Fact]
    public void Root_travel_is_the_running_sum_of_velocities()
    {
        var animation = Load(new TramWriter(frames: 3)
        {
            Velocities = new[] { new Vector2(1, 2), new Vector2(0, 2), new Vector2(-1, 1) },
        });
        Assert.Equal(new[] { Vector2.Zero, new Vector2(1, 2), new Vector2(1, 4), new Vector2(0, 5) }, animation.RootTravel);
    }

    [Fact]
    public void An_overlay_animates_only_its_masked_bones()
    {
        var animation = Load(new TramWriter(frames: 2)
        {
            Flags = AnimationFlags.Overlay, UsedBones = BoneMask.Chest, ReplacedBones = BoneMask.Head,
        }.QuaternionKeys(Bone.Head, (0, 0.6f, 0, 0, 0.8f), (1, 0, 0, 0, 1)));

        Assert.True(animation.IsOverlay);
        Assert.Equal(BoneMask.Chest | BoneMask.Head, animation.AnimatedBones);
        Assert.Equal(new Quaternion(-0.6f, 0, 0, 0.8f), animation.Tracks[(int)Bone.Head].Rotations[0]);
    }
}
