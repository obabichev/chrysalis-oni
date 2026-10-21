using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;

namespace OniNextgen.Formats.Tests.Domain;

public class ObjectAnimationTests
{
    private static ObjectAnimation Anim(ObanFlags flags, Matrix4x4? baseTransform, params ObanKey[] keys) =>
        new(new ObanRecord("test", flags, Matrix4x4.Identity, baseTransform ?? Matrix4x4.Identity, 1,
            keys[^1].Frame + 1, 0, keys));

    private static Quaternion AboutY(float degrees) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, degrees * MathF.PI / 180f);

    private static void Near(Vector3 expected, Vector3 actual, float tolerance = 1e-5f) =>
        Assert.True(Vector3.Distance(expected, actual) <= tolerance, $"expected {expected}, got {actual}");

    [Fact]
    public void Keys_are_used_on_their_frame_and_translation_is_linear_between()
    {
        var a = Anim(ObanFlags.None, null,
            new ObanKey(Quaternion.Identity, new Vector3(0, 0, 0), 0),
            new ObanKey(Quaternion.Identity, new Vector3(10, 20, 0), 4),
            new ObanKey(Quaternion.Identity, new Vector3(10, 20, 40), 8));

        Near(new Vector3(10, 20, 0), a.Pose(4).Translation);
        Near(new Vector3(2.5f, 5, 0), a.Pose(1).Translation);
        Near(new Vector3(10, 20, 30), a.Pose(7).Translation);
        Near(Vector3.Zero, a.Pose(-3).Translation);
        Near(new Vector3(10, 20, 40), a.Pose(99).Translation);
        Assert.Equal((9, false), (a.FrameCount, a.Loops));
    }

    [Fact]
    public void Rotation_is_a_normalized_lerp_that_takes_the_short_way()
    {
        // 0° and −(90°): the second key is stored negated; without the sign flip the lerp would pass through 180°.
        var q90 = AboutY(90);
        var a = Anim(ObanFlags.None, null,
            new ObanKey(Quaternion.Identity, Vector3.Zero, 0),
            new ObanKey(Quaternion.Negate(q90), Vector3.Zero, 2));

        var view = a.Camera(1).View;
        // Halfway is 45° (conjugated: −45° about Y); −Z turned by −45° about Y = (sin 45°, 0, −cos 45°).
        Near(new Vector3(MathF.Sqrt(0.5f), 0, -MathF.Sqrt(0.5f)), view);
        Assert.Equal(1f, a.Pose(1).GetDeterminant(), 5);
    }

    [Fact]
    public void The_stored_quaternion_is_conjugated()
    {
        var a = Anim(ObanFlags.None, null, new ObanKey(AboutY(90), new Vector3(1, 2, 3), 0));

        var camera = a.Camera(0);

        // R = conjugate = −90° about Y: −Z goes to +X (without the conjugate it would go to −X).
        Near(new Vector3(1, 0, 0), camera.View);
        Near(Vector3.UnitY, camera.Up);
        Near(new Vector3(1, 2, 3), camera.Location);
        Near(new Vector3(1, 0, 0), Vector3.TransformNormal(-Vector3.UnitZ, a.Pose(0)));
    }

    [Fact]
    public void The_matrix_is_translate_rotate_base_with_base_applied_first()
    {
        // R = conjugate of −90° = +90° about Y: +X goes to −Z. Base scales x by 2.
        var a = Anim(ObanFlags.None, Matrix4x4.CreateScale(2, 1, 1), new ObanKey(AboutY(-90), new Vector3(10, 0, 0), 0));

        Near(new Vector3(10, 0, -2), Vector3.Transform(Vector3.UnitX, a.Pose(0)));
    }

    [Fact]
    public void Only_local_animations_are_converted_from_the_z_up_frame()
    {
        var key = new ObanKey(Quaternion.Identity, new Vector3(0, 5, 0), 0);
        var plain = Anim(ObanFlags.Loop, null, key);
        var local = Anim(ObanFlags.Local, null, key);

        Near(new Vector3(0, 5, 0), plain.Pose(0).Translation);
        Near(new Vector3(0, 0, 5), local.Pose(0).Translation);
        Near(new Vector3(0, 0, 1), Vector3.TransformNormal(Vector3.UnitY, local.Pose(0)));
        Assert.True(plain.Loops);
        Assert.True(local.Local);
    }

    [Fact]
    public void Pose_in_an_object_applies_the_object_transform_last()
    {
        var a = Anim(ObanFlags.None, null, new ObanKey(Quaternion.Identity, new Vector3(3, 0, 0), 0));
        var objectTransform = Matrix4x4.CreateRotationY(MathF.PI / 2) * Matrix4x4.CreateTranslation(100, 0, 0);

        // The animation moves +3 along the object's x; the object turns x to −z and moves it to x = 100.
        Near(new Vector3(100, 0, -3), a.PoseIn(objectTransform, 0).Translation);
    }

    [Fact]
    public void A_console_marker_is_the_turned_action_position_facing_the_console()
    {
        // A console turned 180° about Y: its action point 3 units along its +z ends up at world −z of it, and the
        // character standing there faces +z, toward the console: atan2(−v.x, −v.z) of the turned vector (0, 0, −1) = 0.
        var transform = LevelObjects.Transform(new Vector3(10, 50, 20), new Vector3(0, 180, 0));
        var (marker, facing) = LevelObjects.ActionMarker(transform, new Vector3(0, 11, 3), Vector3.UnitZ);

        Near(new Vector3(10, 61, 17), marker, 1e-4f);
        Assert.Equal(0f, facing, 4);

        var (_, quarter) = LevelObjects.ActionMarker(LevelObjects.Transform(Vector3.Zero, new Vector3(0, 90, 0)), Vector3.Zero, Vector3.UnitZ);
        Assert.Equal(3 * MathF.PI / 2, quarter, 4);
        Near(new Vector3(1, 0, 0), Vector3.TransformNormal(Vector3.UnitZ, LevelObjects.Transform(Vector3.Zero, new Vector3(0, 90, 0))));
    }
}
