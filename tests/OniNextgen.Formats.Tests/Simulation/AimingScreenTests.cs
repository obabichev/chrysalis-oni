using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>Aiming screens: choice by aiming type and varient, grid lookup, clamping and pose bending (weapons.md §3.2).</summary>
public class AimingScreenTests
{
    private const short Quarter = 16384, Eighth = 8192, Sixth = 10923;   // 90°, 45° and 60° as raw int16 angles

    private static Animation Decode(TramWriter w, string name)
    {
        var raw = new RawBlob();
        var b = new DatFileBuilder();
        b.Add("TRAM", "TRAM" + name, w.Build(raw));
        var file = InstanceFile.Parse("t.dat", b.Build(), raw.ToRawFile("t.raw"));
        return AnimationLoader.Load(new InstanceRef(file, 0));
    }

    /// <summary>
    /// A screen whose chest key of each grid frame is (pitch of its row, yaw of its column, 0): rows up, level, down;
    /// columns from the leftmost (+yaw) to the rightmost; the last frame repeats.
    /// </summary>
    private static AimingScreen Screen(short[] yaws, string name = "stand_fire_arc", AnimationVarient varient = AnimationVarient.RightPistol)
    {
        var pitches = new[] { Sixth, (short)0, (short)-Sixth };
        int frames = yaws.Length * 3 + 1;
        var keys = Enumerable.Range(0, frames).Select(f =>
        {
            int g = Math.Min(f, frames - 2);
            return (f, pitches[g / yaws.Length], yaws[g % yaws.Length], (short)0);
        }).ToArray();
        var w = new TramWriter(frames)
        {
            Type = T.Anything, FromState = S.None, ToState = S.None, Varient = varient,
            Flags = AnimationFlags.Overlay | AnimationFlags.DoAim, UsedBones = BoneMask.Chest, Heights = null,
        };
        w.EulerKeys(Bone.Chest, keys);
        int side = yaws.Length / 2;
        float step = MathF.PI / 2 / side;
        return new AimingScreen(Decode(w, name), T.Anything, varient, step, step, side, side, MathF.PI / 3, MathF.PI / 3, 1, 1);
    }

    private static readonly AimingScreen Pistol = Screen(new[] { Quarter, (short)0, (short)-Quarter });
    private static readonly AimingScreen Rifle = Screen(new[] { Quarter, Eighth, (short)0, (short)-Eighth, (short)-Quarter }, "rifle_fire_arc",
        AnimationVarient.RightRifle);

    private static float Angle(short raw) => raw * 360f / 65535f;

    private static Quaternion Chest(short pitch, short yaw) => AnimationLoader.FromEuler(Angle(pitch), Angle(yaw), 0);

    private static void AssertRotation(Quaternion expected, Quaternion actual) =>
        Assert.True(MathF.Abs(Quaternion.Dot(Quaternion.Normalize(expected), Quaternion.Normalize(actual))) > 0.99999f,
            $"expected {expected}, got {actual}");

    private static Quaternion Aimed(AimingScreen screen, float yaw, float pitch, Pose? pose = null) =>
        AimingScreens.Apply(pose ?? Pose.Rest, screen, new AimAngles(yaw, pitch)).Rotations[(int)Bone.Chest];

    [Fact]
    public void Centre_aim_gives_the_centre_frame()
    {
        Assert.Equal((4, 3, 3), (Pistol.CentreFrame, Pistol.Columns, Pistol.Rows));
        Assert.Equal((7, 5), (Rifle.CentreFrame, Rifle.Columns));
        AssertRotation(Quaternion.Identity, Aimed(Pistol, 0, 0));
        var bent = new Pose(Enumerable.Range(0, Bones.Count).Select(b => b == (int)Bone.Chest ? Chest(5461, 0) : Quaternion.Identity).ToArray(),
            new Vector3(0, 9, 0));
        var applied = AimingScreens.Apply(bent, Pistol, new AimAngles(0, 0));
        AssertRotation(bent.Rotations[(int)Bone.Chest], applied.Rotations[(int)Bone.Chest]);   // straight ahead: unchanged
        Assert.Equal(bent.Root, applied.Root);
        Assert.Equal(Quaternion.Identity, applied.Rotations[(int)Bone.Head]);                 // a bone the screen does not use
    }

    [Fact]
    public void Full_left_yaw_gives_the_left_column()
    {
        AssertRotation(Chest(0, Quarter), Aimed(Pistol, MathF.PI / 2, 0));                     // frame 3: left
        AssertRotation(Chest(Sixth, Quarter), Aimed(Pistol, MathF.PI / 2, MathF.PI / 3));      // frame 0: high-left
        AssertRotation(Chest(-Sixth, -Quarter), Aimed(Pistol, -MathF.PI / 2, -MathF.PI / 3));  // frame 8: low-right
        AssertRotation(Chest(Sixth, 0), Aimed(Pistol, 0, MathF.PI / 3));                       // frame 1: high
        AssertRotation(PoseSampler.Nlerp(Quaternion.Identity, Chest(0, Quarter), 0.5f), Aimed(Pistol, MathF.PI / 4, 0));

        // Rifle: 5 columns, π/4 apart.
        AssertRotation(Chest(0, Eighth), Aimed(Rifle, MathF.PI / 4, 0));                       // frame 6
        AssertRotation(Chest(0, Quarter), Aimed(Rifle, MathF.PI / 2, 0));                      // frame 5
        AssertRotation(Chest(0, -Quarter), Aimed(Rifle, -MathF.PI / 2, 0));                    // frame 9
        AssertRotation(Chest(-Sixth, -Eighth), Aimed(Rifle, -MathF.PI / 4, -MathF.PI / 3));    // frame 13
    }

    [Fact]
    public void Aim_beyond_the_range_is_clamped()
    {
        Assert.Equal(new AimAngles(MathF.PI / 2, MathF.PI / 3), AimingScreens.Clamp(Pistol, new AimAngles(2, 1.5f)));
        Assert.Equal(new AimAngles(-MathF.PI / 2, -MathF.PI / 3), AimingScreens.Clamp(Rifle, new AimAngles(-3, -2)));
        Assert.Equal(new AimAngles(0.3f, -0.2f), AimingScreens.Clamp(Pistol, new AimAngles(0.3f, -0.2f)));
        AssertRotation(Chest(Sixth, Quarter), Aimed(Pistol, 2, 1.5f));
        AssertRotation(Chest(-Sixth, -Quarter), Aimed(Rifle, -3, -2));
    }

    /// <summary>A standing animation with the given flags and aiming type, decoded (so the poser samples it).</summary>
    private static MoveAnimation Base(AnimationFlags flags, T aimingType)
    {
        var w = new TramWriter(10) { Flags = flags };
        w.U16(0x174, 1).U16(0x176, 0).U16(0x164, (ushort)aimingType);   // not atomic; aiming type
        return MoveAnimation.FromAnimation(Decode(w, "stand"), 100);
    }

    [Fact]
    public void DontAim_animations_are_not_bent()
    {
        var screens = new AimingScreens(new[] { Pistol });
        var aim = new AimAngles(MathF.PI / 2, 0);
        Quaternion FrameChest(AnimationFlags flags, T aimingType)
        {
            var c = new CharacterController(new MovementSet(new[] { Base(flags, aimingType) }), Vector3.Zero, 0) { WeaponVarient = AnimationVarient.RightPistol };
            Assert.Equal(aimingType, c.Animation.AimingType);
            return CharacterPoser.Frame(c, screens, aim).Rotations[(int)Bone.Chest];
        }
        AssertRotation(Chest(0, Quarter), FrameChest(AnimationFlags.DoAim, T.Stand));
        AssertRotation(Quaternion.Identity, FrameChest(AnimationFlags.DoAim | AnimationFlags.DontAim, T.Stand));
        AssertRotation(Quaternion.Identity, FrameChest(AnimationFlags.None, T.Stand));
        AssertRotation(Quaternion.Identity, FrameChest(AnimationFlags.DoAim, T.None));

        // Unarmed (no pistol bit, no plain screen) and without an aim: not bent either.
        var unarmed = new CharacterController(new MovementSet(new[] { Base(AnimationFlags.DoAim, T.Stand) }), Vector3.Zero, 0);
        AssertRotation(Quaternion.Identity, CharacterPoser.Frame(unarmed, screens, aim).Rotations[(int)Bone.Chest]);

        // The poser bends its pose when given an aim.
        var armed = new CharacterController(new MovementSet(new[] { Base(AnimationFlags.DoAim, T.Stand) }), Vector3.Zero, 0) { WeaponVarient = AnimationVarient.RightPistol };
        var poser = new CharacterPoser(armed, screens);
        armed.Step(MovementIntent.None, BoxCollisionWorld.Flat());
        poser.Update(armed, aim);
        AssertRotation(Chest(0, Quarter), poser.Current.Rotations[(int)Bone.Chest]);
        armed.Step(MovementIntent.None, BoxCollisionWorld.Flat());
        poser.Update(armed);
        AssertRotation(Quaternion.Identity, poser.Current.Rotations[(int)Bone.Chest]);
    }

    [Fact]
    public void Screen_is_chosen_by_aiming_type_and_varient()
    {
        var animation = Pistol.Animation;
        AimingScreen Make(T type, AnimationVarient varient) => Pistol with { Type = type, Varient = varient };
        var plain = Make(T.Anything, AnimationVarient.None);
        var pistol = Make(T.Anything, AnimationVarient.RightPistol);
        var pistolRun = Make(T.Run, AnimationVarient.RightPistol);
        var combat = Make(T.Anything, AnimationVarient.Combat);
        var rifleCrouch = Make(T.Crouch, AnimationVarient.RightRifle);
        var screens = new AimingScreens(new[] { pistolRun, plain, pistol, combat, rifleCrouch });

        Assert.Same(plain, screens.For(T.Stand, AnimationVarient.None));
        Assert.Same(pistol, screens.For(T.Stand, AnimationVarient.RightPistol));
        Assert.Same(pistol, screens.For(T.Stand, AnimationVarient.RightPistol | AnimationVarient.Combat));   // the weapon bit wins
        Assert.Same(pistolRun, screens.For(T.Run, AnimationVarient.RightPistol));
        Assert.Same(plain, screens.For(T.Run, AnimationVarient.None));                                       // no plain run screen: Anything
        Assert.Same(combat, screens.For(T.Stand, AnimationVarient.Combat));
        Assert.Same(pistol, screens.For(T.Crouch, AnimationVarient.RightPistol));                           // the rifle one is not allowed
        Assert.Same(rifleCrouch, screens.For(T.Crouch, AnimationVarient.RightRifle));
        Assert.Null(screens.For(T.None, AnimationVarient.RightPistol));
        Assert.Null(AimingScreens.None.For(T.Stand, AnimationVarient.None));
        Assert.Same(animation, screens.For(T.Stand, AnimationVarient.RightPistol)!.Animation);
    }
}
