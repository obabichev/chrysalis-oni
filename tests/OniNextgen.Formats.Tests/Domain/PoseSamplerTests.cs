using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Domain;

public class PoseSamplerTests
{
    private const short Quarter = 16384;   // 90.0014° as an int16 Euler angle

    private static Animation Load(TramWriter tram)
    {
        var raw = new RawBlob();
        var b = new DatFileBuilder();
        b.Add("TRAM", "TRAMtest", tram.Build(raw));
        return AnimationLoader.Load(new InstanceRef(InstanceFile.Parse("t.dat", b.Build(), raw.ToRawFile()), 0));
    }

    private static Quaternion AboutZ(float degrees) => Quaternion.CreateFromAxisAngle(Vector3.UnitZ, degrees * MathF.PI / 180);

    private static void Near(Quaternion expected, Quaternion actual, float tolerance = 1e-5f)
    {
        if (Quaternion.Dot(expected, actual) < 0) actual = -actual;
        Assert.True(Vector4.Distance(new Vector4(expected.X, expected.Y, expected.Z, expected.W),
            new Vector4(actual.X, actual.Y, actual.Z, actual.W)) <= tolerance, $"expected {expected}, got {actual}");
    }

    private static void Near(Vector3 expected, Vector3 actual, float tolerance = 1e-5f) =>
        Assert.True(Vector3.Distance(expected, actual) <= tolerance, $"expected {expected}, got {actual}");

    /// <summary>3 frames; pelvis key 0 = identity, key 2 = 90° about Z.</summary>
    private static Animation Turn() =>
        Load(new TramWriter(frames: 3).EulerKeys(Bone.Pelvis, (0, 0, 0, 0), (2, 0, 0, Quarter)));

    [Fact]
    public void Integer_frames_hit_the_keys()
    {
        var turn = Turn();
        Near(Quaternion.Identity, PoseSampler.SampleFrame(turn, 0).Rotations[0]);
        Near(AboutZ(Quarter * 360f / 65535f), PoseSampler.SampleFrame(turn, 2).Rotations[0]);
    }

    [Fact]
    public void Between_keys_rotations_blend_by_normalized_linear_interpolation()
    {
        var pelvis = PoseSampler.SampleFrame(Turn(), 1).Rotations[0];
        Near(AboutZ(Quarter * 360f / 65535f / 2), pelvis);   // the midpoint of nlerp equals the midpoint of slerp
        var quarter = PoseSampler.SampleFrame(Turn(), 0.5).Rotations[0];
        Near(PoseSampler.Nlerp(Quaternion.Identity, AboutZ(Quarter * 360f / 65535f), 0.25f), quarter);
    }

    [Fact]
    public void Blending_takes_the_short_way_around()
    {
        var animation = Load(new TramWriter(frames: 3).EulerKeys(Bone.Pelvis, (0, 0, 0, 30946), (2, 0, 0, -30946)));
        var middle = PoseSampler.SampleFrame(animation, 1).Rotations[0];
        Near(new Vector3(-1, 0, 0), Vector3.Transform(Vector3.UnitX, middle), 1e-3f);   // 180°, not 0°
    }

    [Fact]
    public void The_last_tick_blends_into_frame_zero_only_when_looping()
    {
        var turn = Turn();
        Near(AboutZ(Quarter * 360f / 65535f / 2), PoseSampler.SampleFrame(turn, 2.5).Rotations[0]);
        Near(AboutZ(Quarter * 360f / 65535f), PoseSampler.SampleFrame(turn, 2.5, loop: false).Rotations[0]);
        Near(AboutZ(Quarter * 360f / 65535f), PoseSampler.SampleFrame(turn, 99, loop: false).Rotations[0]);
    }

    [Fact]
    public void Time_wraps_around_the_animation_length_and_runs_at_60_fps()
    {
        var turn = Turn();
        Near(PoseSampler.SampleFrame(turn, 1).Rotations[0], PoseSampler.SampleFrame(turn, 4).Rotations[0]);
        Near(PoseSampler.SampleFrame(turn, 1.5).Rotations[0], PoseSampler.Sample(turn, 1.5 / 60).Rotations[0]);
        Near(PoseSampler.SampleFrame(turn, 2).Rotations[0], PoseSampler.SampleFrame(turn, -1).Rotations[0]);
    }

    private static Animation Walk() => Load(new TramWriter(frames: 3)
    {
        Heights = new[] { 9f, 10f, 11f },
        Velocities = new[] { new Vector2(1, 0), new Vector2(0, 2), new Vector2(-1, 1) },
    });

    [Fact]
    public void Root_moves_by_the_velocities_and_follows_the_heights()
    {
        var walk = Walk();
        Assert.Equal(new Vector3(0, 9, 0), PoseSampler.SampleFrame(walk, 0).Root);
        Assert.Equal(new Vector3(1, 10.5f, 1), PoseSampler.SampleFrame(walk, 1.5).Root);
        Assert.Equal(new Vector3(0.5f, 10, 2.5f), PoseSampler.SampleFrame(walk, 2.5).Root);   // last tick: height blends to frame 0
    }

    [Fact]
    public void Root_motion_accumulates_over_loops()
    {
        Assert.Equal(new Vector3(1, 10.5f, 4), PoseSampler.SampleFrame(Walk(), 4.5).Root);
        Assert.Equal(new Vector3(1, 10.5f, 7), PoseSampler.SampleFrame(Walk(), 7.5).Root);
    }

    [Fact]
    public void A_frame_that_rounds_up_to_a_loop_boundary_carries_the_loop_over()
    {
        // -1e-17 / 3 floors to loop -1, and -1e-17 + 3 rounds to exactly 3: the sample is frame 0 of loop 0, so the
        // root must sit at the start, not one loop's travel behind it.
        var walk = Walk();
        var atBoundary = PoseSampler.SampleFrame(walk, -1e-17).Root;
        Assert.Equal(PoseSampler.SampleFrame(walk, 0).Root, atBoundary);
        Near(new Vector3(0, 9, 0), atBoundary);
    }

    [Fact]
    public void Without_root_motion_only_the_height_moves()
    {
        Assert.Equal(new Vector3(0, 10.5f, 0), PoseSampler.SampleFrame(Walk(), 4.5, rootMotion: false).Root);
    }

    [Fact]
    public void A_RealWorld_animation_keeps_the_root_on_the_floor()
    {
        Assert.Equal(0, PoseSampler.SampleFrame(Load(new TramWriter { Heights = null }), 1).Root.Y);
    }

    private static Body Stick()
    {
        var empty = new PartMesh(Array.Empty<Vector3>(), Array.Empty<Vector3>(), Array.Empty<Vector2>(), Array.Empty<int>());
        return new Body("TRBSstick", Enumerable.Range(0, 19).Select(i => new BodyPart(i, Bones.NodeNames[i],
            CharacterPayloads.StandardParents[i], CharacterPayloads.StandardOffsets[i], empty)).ToArray());
    }

    [Fact]
    public void World_transforms_compose_down_the_hierarchy()
    {
        var rotations = Enumerable.Repeat(Quaternion.Identity, 19).ToArray();
        rotations[(int)Bone.Pelvis] = AboutZ(90);
        rotations[(int)Bone.LeftThigh] = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
        var world = new Pose(rotations, new Vector3(0, 9, 0)).World(Stick());

        Near(new Vector3(0, 9, 1), world[(int)Bone.LeftThigh].Position);        // hip offset (0,0,1), unchanged by Z
        Near(new Vector3(0, 11, 1), world[(int)Bone.LeftCalf].Position);        // (2,0,0) turned to +Y by the pelvis
        Near(rotations[0] * rotations[1], world[(int)Bone.LeftCalf].Rotation);
        Near(new Vector3(0, 12, 1), world[(int)Bone.LeftCalf].Apply(new Vector3(1, 0, 0)));
    }

    [Fact]
    public void The_rest_pose_puts_parts_at_the_body_rest_positions()
    {
        var body = Stick();
        Assert.Equal(body.RestPositions(), Pose.Rest.World(body).Select(w => w.Position));
    }

    [Fact]
    public void An_overlay_replaces_its_replaced_bones_and_adds_to_its_used_bones()
    {
        float s = MathF.Sqrt(0.5f);
        // Stored quaternions are conjugated: (-s, 0, 0, s) is +90° about X, (0, -s, 0, s) is +90° about Y.
        var overlay = Load(new TramWriter(frames: 2)
            {
                Flags = AnimationFlags.Overlay, ReplacedBones = BoneMask.Head, UsedBones = BoneMask.Chest,
            }
            .QuaternionKeys(Bone.Head, (0, -s, 0, 0, s), (1, -s, 0, 0, s))
            .QuaternionKeys(Bone.Chest, (0, 0, -s, 0, s), (1, 0, -s, 0, s)));
        var basePose = new Pose(Enumerable.Repeat(AboutZ(30), 19).ToArray(), new Vector3(1, 9, 2));

        var pose = PoseSampler.ApplyOverlay(basePose, overlay, 0.5);

        Near(Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2), pose.Rotations[(int)Bone.Head]);
        Near(AboutZ(30) * Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2), pose.Rotations[(int)Bone.Chest]);
        Near(AboutZ(30), pose.Rotations[(int)Bone.Pelvis]);
        Assert.Equal(new Vector3(1, 9, 2), pose.Root);
    }

    [Fact]
    public void Sampled_rotations_are_unit_length()
    {
        var turn = Turn();
        for (double f = -3; f < 6; f += 0.25)
            Assert.All(PoseSampler.SampleFrame(turn, f).Rotations, q => Assert.Equal(1f, q.Length(), 5));
    }
}
