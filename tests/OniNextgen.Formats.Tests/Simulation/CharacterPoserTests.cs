using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.ControllerDriver;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

public class CharacterPoserTests
{
    /// <summary>A decoded, non-atomic 10-frame animation with a constant pelvis height and pelvis rotation about X (raw int16 angle).</summary>
    private static MoveAnimation Decoded(string name, T type, S from, S to, float height, short pelvisX)
    {
        var raw = new RawBlob();
        var b = new DatFileBuilder();
        var w = new TramWriter(10) { Type = type, FromState = from, ToState = to, Heights = Enumerable.Repeat(height, 10).ToArray() };
        w.EulerKeys(Bone.Pelvis, (0, pelvisX, 0, 0), (9, pelvisX, 0, 0)).U16(0x174, 1).U16(0x176, 0);   // not atomic
        b.Add("TRAM", "TRAM" + name, w.Build(raw));
        var file = InstanceFile.Parse("t.dat", b.Build(), raw.ToRawFile("t.raw"));
        return MoveAnimation.FromAnimation(AnimationLoader.Load(new InstanceRef(file, 0)), 100);
    }

    private static readonly Quaternion Bow = AnimationLoader.FromEuler(16384 * 360f / 65535f, 0, 0);

    private static (CharacterController Controller, CharacterPoser Poser) Setup()
    {
        var set = new MovementSet(new[]
        {
            Decoded("stand", T.Stand, S.Standing, S.Standing, 9, 0),
            Decoded("bow", T.Crouch, S.Standing, S.Crouch, 5, 16384),
            Decoded("bowing", T.Crouch, S.Crouch, S.Crouch, 5, 16384),
            Decoded("rise", T.Stand, S.Crouch, S.Standing, 9, 0),
        });
        var controller = new CharacterController(set, Vector3.Zero, 0);
        return (controller, new CharacterPoser(controller));
    }

    private static void Step(CharacterController c, CharacterPoser p, MovementIntent intent, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            c.Step(intent, BoxCollisionWorld.Flat());
            p.Update(c);
        }
    }

    private static void AssertRotation(Quaternion expected, Quaternion actual) =>
        Assert.True(MathF.Abs(Quaternion.Dot(expected, actual)) > 0.99999f, $"expected {expected}, got {actual}");

    [Fact]
    public void A_new_animation_blends_in_from_the_captured_pose_over_the_blend_length()
    {
        var (c, p) = Setup();
        Assert.Equal(9f, p.Current.Root.Y);
        Step(c, p, new MovementIntent(Vector2.Zero, Crouch: true), 1);
        Assert.Equal("bow", c.Animation.ShortName);
        Assert.Equal(8, c.BlendLength);
        Assert.Equal(9 + (5 - 9) / 8f, p.Current.Root.Y, 4);
        AssertRotation(PoseSampler.Nlerp(Quaternion.Identity, Bow, 1 / 8f), p.Current.Rotations[(int)Bone.Pelvis]);

        Step(c, p, new MovementIntent(Vector2.Zero, Crouch: true), 6);
        Assert.Equal(9 + (5 - 9) * 7 / 8f, p.Current.Root.Y, 4);
        Step(c, p, new MovementIntent(Vector2.Zero, Crouch: true), 1);
        Assert.Equal(5f, p.Current.Root.Y, 4);
        AssertRotation(Bow, p.Current.Rotations[(int)Bone.Pelvis]);
    }

    [Fact]
    public void A_transition_during_a_blend_starts_from_the_blended_pose()
    {
        var (c, p) = Setup();
        Step(c, p, new MovementIntent(Vector2.Zero, Crouch: true), 4);
        float halfway = p.Current.Root.Y;   // 9 − 4 × 4/8 = 7
        Assert.Equal(7f, halfway, 4);
        // Back to standing before the bow is over: "stand" has no (Crouch, Stand)… "rise" does, from the bow's to state.
        Step(c, p, MovementIntent.None, 1);
        Assert.Equal("rise", c.Animation.ShortName);
        Assert.Equal(halfway + (9 - halfway) / 8f, p.Current.Root.Y, 4);
    }

    [Fact]
    public void Rendering_interpolates_between_the_last_two_ticks()
    {
        var (c, p) = Setup();
        Step(c, p, new MovementIntent(Vector2.Zero, Crouch: true), 2);
        Assert.Equal((p.Previous.Root.Y + p.Current.Root.Y) / 2, p.Interpolated(0.5f).Root.Y, 4);
        Assert.Equal(p.Previous.Root.Y, p.Interpolated(-1).Root.Y, 4);

        var d = new ControllerDriver(MoveAnimations.Konoko()).Run(Move(North), 60);
        var mid = d.Controller.InterpolatedPosition(0.5f);
        Assert.Equal((d.Controller.PreviousPosition.Z + d.Controller.Position.Z) / 2, mid.Z, 4);
        d.Run(Move(West), 1);
        Assert.Equal(6 * MathF.PI / 180, d.Controller.InterpolatedFacing(0.5f), 4);
    }

    [Fact]
    public void Facing_interpolates_the_short_way_across_the_half_turn()
    {
        var d = new ControllerDriver(MoveAnimations.Konoko(), facing: MathF.PI - 0.05f).Run(Move(new Vector2(-0.2f, -1)), 1);
        float a = d.Controller.PreviousFacing, b = d.Controller.Facing;
        Assert.True(MathF.Abs(b - a) > MathF.PI);                      // wrapped across ±π
        float mid = d.Controller.InterpolatedFacing(0.5f);
        Assert.True(MathF.Abs(MathF.Sin(mid) - MathF.Sin(a)) < 0.2f);  // stays near the half turn, not through 0
        Assert.True(MathF.Abs(MathF.Cos(mid)) > 0.99f && MathF.Cos(mid) < 0);   // facing is about ±180°, not 0°
        Assert.True(MathF.Abs(mid) > MathF.PI - 0.2f);
        // Exact check: halfway along the short way is a + wrap(b − a) / 2.
        float shortDelta = b - a + (b < a ? 2 * MathF.PI : -2 * MathF.PI);
        float expected = a + shortDelta / 2;
        Assert.Equal(MathF.Sin(expected), MathF.Sin(mid), 4);
        Assert.Equal(MathF.Cos(expected), MathF.Cos(mid), 4);
        Assert.True(MathF.Abs(shortDelta) < 0.5f);
    }

    [Fact]
    public void Without_a_source_the_pose_is_the_rest_pose_at_the_animations_height()
    {
        var pose = CharacterPoser.Sample(MoveAnimations.Move("x", T.Stand, S.Standing, S.Standing, 3, height: 7), 2);
        Assert.Equal(new Vector3(0, 7, 0), pose.Root);
        Assert.All(pose.Rotations, q => Assert.Equal(Quaternion.Identity, q));
    }
}
