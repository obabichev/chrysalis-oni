using System.Numerics;
using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;

namespace OniNextgen.Formats.Tests.Templates;

public class TramTests
{
    private static InstanceRef Instance(TramWriter tram, bool withRaw = true)
    {
        var raw = new RawBlob();
        var b = new DatFileBuilder();
        b.Add("TRAM", "TRAMtest", tram.Build(raw));
        return new InstanceRef(InstanceFile.Parse("t.dat", b.Build(), withRaw ? raw.ToRawFile() : null), 0);
    }

    [Fact]
    public void Header_fields_come_from_their_documented_offsets()
    {
        var tram = new TramWriter(frames: 40)
        {
            Type = AnimationType.PunchHeavy, FromState = AnimationState.None, ToState = AnimationState.Standing,
            Varient = AnimationVarient.Combat, Flags = AnimationFlags.Attack | AnimationFlags.Atomic,
            UsedBones = BoneMask.Chest, ReplacedBones = BoneMask.Head | BoneMask.RightFist,
        };
        tram.U32(0x40, (uint)Link.Encode(3)).F32(0x50, MathF.PI).U16(0x54, 1).U16(0x56, 0xFFFF)
            .F32(0x58, 25.9f).F32(0x5C, 9.2f).F32(0x60, 24.6f).F32(0x64, 25.9f).F32(0xF0, 9.1f)
            .U16(0xF4, 5).Byte(0xF6, 1).Byte(0xF7, 2).F32(0xF8, 0.5f).F32(0x110, -0.25f)
            .Text(0x140, "konflash1").U16(0x150, 3).U16(0x152, 18).U16(0x164, (ushort)AnimationType.Punch)
            .U16(0x174, 1).U16(0x176, 0xFFFF).U16(0x178, 6).U16(0x17A, 0xFFFF).U16(0x17C, 12).U16(0x17E, 9)
            .Byte(0x180, 1).Byte(0x181, 28);

        var h = Tram.ReadHeader(Instance(tram));

        Assert.Equal(AnimationType.PunchHeavy, h.Type);
        Assert.Equal(AnimationType.Punch, h.AimingType);
        Assert.Equal(AnimationState.None, h.FromState);
        Assert.Equal(AnimationState.Standing, h.ToState);
        Assert.Equal(AnimationVarient.Combat, h.Varient);
        Assert.Equal(AnimationFlags.Attack | AnimationFlags.Atomic, h.Flags);
        Assert.False(h.IsOverlay);
        Assert.Equal(BoneMask.Chest, h.UsedBones);
        Assert.Equal(BoneMask.Head | BoneMask.RightFist, h.ReplacedBones);
        Assert.Equal(new[] { Link.Encode(3), 0 }, h.DirectAnimations);
        Assert.Equal(MathF.PI, h.FinalRotation);
        Assert.Equal(AnimationDirection.Forward, h.Direction);
        Assert.Equal(0xFFFF, h.Vocalization);
        Assert.Equal((25.9f, 9.2f, 24.6f), (h.AttackMaxReach, h.AttackMinY, h.AttackMaxY));
        Assert.Equal(36, h.AttackRing.Length);
        Assert.Equal(25.9f, h.AttackRing[0]);
        Assert.Equal(9.1f, h.AttackRing[35]);
        Assert.Equal(new TramExtentInfo(5, 1, 2, 0.5f, 0, 0, 0, 0, 0, -0.25f), h.FirstExtent);
        Assert.Equal("konflash1", h.ImpactParticle);
        Assert.Equal((3, 18), (h.HardPause, h.SoftPause));
        Assert.Equal((60, 6, 19, 40, 40), (h.FrameRate, h.KeySize, h.BoneCount, h.FrameCount, h.Duration));
        Assert.Equal((1, 0xFFFF, 6, 0xFFFF, 12, 9), (h.AtomicStart, h.AtomicEnd, h.EndInterpolation, h.MaxInterpolation,
            h.ActionFrame, h.FirstLevel));
        Assert.Equal((1, 28), (h.InvulnerableStart, h.InvulnerableEnd));
    }

    [Fact]
    public void Euler_keys_are_degrees_at_the_frames_their_intervals_reach()
    {
        var tram = new TramWriter(frames: 4).EulerKeys(Bone.Pelvis,
            (0, 16384, 0, -32768), (2, 0, -16384, 0), (3, 182, 0, 0));

        var r = Tram.Read(Instance(tram));

        var pelvis = r.Tracks[0];
        Assert.Equal(new[] { 0, 2, 3 }, pelvis.Select(k => k.Frame));
        Assert.Equal(16384 * 360f / 65535f, pelvis[0].X);
        Assert.Equal(-32768 * 360f / 65535f, pelvis[0].Z);
        Assert.Equal(-16384 * 360f / 65535f, pelvis[1].Y);
        Assert.Equal(182 * 360f / 65535f, pelvis[2].X, 5);
        Assert.Equal(19, r.Tracks.Length);
        Assert.Equal(new[] { 0, 3 }, r.Tracks[18].Select(k => k.Frame));
    }

    [Fact]
    public void Quaternion_keys_are_kept_as_stored()
    {
        var tram = new TramWriter(frames: 2) { Flags = AnimationFlags.Overlay }
            .QuaternionKeys(Bone.Chest, (0, 0.1f, 0.2f, 0.3f, 0.927362f), (1, 0, 0, 0, 1));

        var r = Tram.Read(Instance(tram));

        Assert.Equal(16, r.Header.KeySize);
        Assert.True(r.Header.IsOverlay);
        Assert.Equal(new TramKey(0, 0.1f, 0.2f, 0.3f, 0.927362f), r.Tracks[(int)Bone.Chest][0]);
        Assert.Equal(new TramKey(1, 0, 0, 0, 1), r.Tracks[0][1]);
    }

    [Fact]
    public void Heights_velocities_and_positions_have_one_entry_per_frame()
    {
        var tram = new TramWriter(frames: 3)
        {
            Heights = new[] { 9.3f, 9.4f, 9.5f },
            Velocities = new[] { new Vector2(0.5f, 1), new Vector2(0, 2), new Vector2(-1, 0) },
        };

        var r = Tram.Read(Instance(tram));

        Assert.Equal(new[] { 9.3f, 9.4f, 9.5f }, r.Heights);
        Assert.Equal(new[] { new Vector2(0.5f, 1), new Vector2(0, 2), new Vector2(-1, 0) }, r.Velocities);
        Assert.Equal(3, r.Positions.Length);
    }

    [Fact]
    public void RealWorld_animations_have_no_heights()
    {
        Assert.Null(Tram.Read(Instance(new TramWriter { Heights = null })).Heights);
    }

    [Fact]
    public void Gameplay_parts_decode_as_plain_records()
    {
        var tram = new TramWriter(frames: 20)
            .Byte(0x182, 1).Part(0x14, new PayloadWriter().UInt32((uint)(BoneMask.LeftFist | BoneMask.RightFist))
                .Single(8).UInt32(0x8).UInt16(20).UInt16(5).UInt16(15).UInt16((ushort)AnimationType.KnockdownBody)
                .UInt16(10).UInt16(11).UInt16(12).UInt16(13).UInt16(14).UInt16(0).ToArray())
            .Byte(0x183, 1).Part(0x18, new PayloadWriter().UInt16(20).UInt16(19).ToArray())
            .Byte(0x184, 1).Part(0x1C, new PayloadWriter().UInt32((uint)BoneMask.Chest).UInt16(5).UInt16(18)
                .Byte(6).Byte(128).Byte(2).Byte(0xDE).ToArray())
            .Byte(0x185, 1).Part(0x20, new PayloadWriter().UInt16((ushort)AnimationState.CrouchStart).UInt16(6).UInt32(1).ToArray())
            .Part(0x24, new PayloadWriter().Vector3(-0.67f, 1.4f, 9.76f).Single(MathF.PI).Single(12)
                .UInt16((ushort)AnimationType.Thrown1).UInt16(0).ToArray())
            .Byte(0x186, 1).Part(0x28, new PayloadWriter().UInt16(17).UInt16(3).ToArray())
            .Byte(0x187, 1).Part(0x2C, new PayloadWriter().UInt16(0).UInt16(19).UInt16((ushort)Bone.LeftWrist).UInt16(0)
                .FixedString("contrail", 16).ToArray())
            .U32(0x154, 1).Part(0x38, new PayloadWriter().FixedString("bdy_hvy", 32).UInt16(4).ToArray())
            .U32(0x138, 1).Part(0x13C, new PayloadWriter().UInt16(5).UInt16(16384).UInt16(751).UInt16(0)
                .Int16(929).Int16(-1174).ToArray());

        var r = Tram.Read(Instance(tram));

        Assert.Equal(new TramAttack(BoneMask.LeftFist | BoneMask.RightFist, 8, AttackFlags.HalfDamage, 20, 5, 15,
            AnimationType.KnockdownBody, 10, 11, 12, 13, 14), Assert.Single(r.Attacks));
        Assert.Equal(new TramSelfDamage(20, 19), Assert.Single(r.SelfDamage));
        Assert.Equal(new TramMotionBlur(BoneMask.Chest, 5, 18, 6, 128, 2), Assert.Single(r.MotionBlur));
        Assert.Equal(new TramShortcut(AnimationState.CrouchStart, 6, true), Assert.Single(r.Shortcuts));
        Assert.Equal(new TramThrow(new Vector3(-0.67f, 1.4f, 9.76f), MathF.PI, 12, AnimationType.Thrown1), r.Throw);
        Assert.Equal(new TramFootstep(17, FootstepType.Left | FootstepType.Right), Assert.Single(r.Footsteps));
        Assert.Equal(new TramParticle(0, 19, Bone.LeftWrist, "contrail"), Assert.Single(r.Particles));
        Assert.Equal(new TramSound("bdy_hvy", 4), Assert.Single(r.Sounds));
        var extent = Assert.Single(r.Extents);
        Assert.Equal(5, extent.Frame);
        Assert.Equal(16384 * 360f / 65535f, extent.Angle);
        Assert.Equal((7.51f, 9.29f, -11.74f), (extent.Length, extent.MinY, extent.MaxY));
    }

    [Fact]
    public void Absent_parts_are_empty()
    {
        var r = Tram.Read(Instance(new TramWriter()));
        Assert.Empty(r.Attacks);
        Assert.Empty(r.Sounds);
        Assert.Null(r.Throw);
    }

    [Theory]
    [InlineData(0x15E, 30, "@0x15E: frame rate 30, expected 60")]
    [InlineData(0x16A, 18, "@0x16A: 18 bones, expected 19")]
    [InlineData(0x16C, 1, "@0x16C: 1 frames, expected at least 2")]
    public void Impossible_header_values_are_format_errors(int offset, int value, string message)
    {
        var tram = new TramWriter().U16(offset, (ushort)value);
        var ex = Assert.Throws<OniFormatException>(() => Tram.ReadHeader(Instance(tram)));
        Assert.Equal($"t.dat #0 TRAM {message}", ex.Message);
    }

    [Fact]
    public void A_track_whose_intervals_overshoot_the_last_frame_is_a_format_error()
    {
        var tram = new TramWriter(frames: 4).EulerKeys(Bone.Neck, (0, 0, 0, 0), (5, 0, 0, 0));
        var ex = Assert.Throws<OniFormatException>(() => Tram.Read(Instance(tram)));
        Assert.StartsWith("t.dat #0 TRAM @0x34: rotations at .raw 0x", ex.Message);
        Assert.EndsWith("bone 9 keys run past frame 3", ex.Message);
    }

    [Fact]
    public void A_zero_key_interval_is_a_format_error()
    {
        var tram = new TramWriter(frames: 4).EulerKeys(Bone.Head, (0, 0, 0, 0), (0, 0, 0, 0), (3, 0, 0, 0));
        var ex = Assert.Throws<OniFormatException>(() => Tram.Read(Instance(tram)));
        Assert.Contains("bone 10 has a zero key interval at frame 0", ex.Message);
    }

    [Fact]
    public void A_count_without_data_is_a_format_error()
    {
        var ex = Assert.Throws<OniFormatException>(() => Tram.Read(Instance(new TramWriter().Byte(0x186, 2))));
        Assert.Equal("t.dat #0 TRAM @0x28: footsteps: 2 elements but no .raw offset", ex.Message);
    }

    [Fact]
    public void A_part_beyond_the_raw_file_is_a_format_error_naming_the_part()
    {
        var ex = Assert.Throws<OniFormatException>(() => Tram.Read(Instance(new TramWriter().U32(0x154, 9)
            .Part(0x38, new byte[34]))));
        Assert.StartsWith("t.dat #0 TRAM @0x38: sounds at .raw 0x", ex.Message);
    }

    [Fact]
    public void A_count_whose_byte_size_overflows_int32_is_a_format_error()
    {
        // 126,322,568 * 34 wraps to 16 in int32.
        var ex = Assert.Throws<OniFormatException>(() => Tram.Read(Instance(new TramWriter().U32(0x154, 126_322_568)
            .Part(0x38, new byte[34]))));
        Assert.StartsWith("t.dat #0 TRAM @0x38: sounds at .raw 0x", ex.Message);
    }

    [Fact]
    public void Decoding_needs_the_raw_file()
    {
        var ex = Assert.Throws<OniFormatException>(() => Tram.Read(Instance(new TramWriter(), withRaw: false)));
        Assert.Equal("t.dat #0 TRAM: animation data needs t.raw, which is missing", ex.Message);
    }
}
