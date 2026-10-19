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

/// <summary>Overlay tracks in the controller and their layering in the pose (R-OverlayPose, R-ReloadMove, docs/formats/weapons.md §3.1).</summary>
public class OverlayTests
{
    private const AnimationVarient Pistol = AnimationVarient.RightPistol;

    private static ControllerDriver Armed(AnimationVarient weapon = Pistol)
    {
        var d = new ControllerDriver(MoveAnimations.KonokoArmed());
        d.Controller.WeaponVarient = weapon;
        d.Idle(2);
        return d;
    }

    [Fact]
    public void An_overlay_plays_on_top_without_changing_the_base_animation()
    {
        var plain = Armed();
        var d = Armed();
        var recoil = d.Controller.StartOverlay(T.AutopistolRecoil, OverlaySlot.Weapon);
        Assert.Equal("KONPISrecoil_autopistol", recoil!.ShortName);
        var overlay = d.Controller.Overlay(OverlaySlot.Weapon);
        Assert.True(overlay.Active);
        Assert.Equal(0, overlay.Frame);

        var frames = new List<int>();
        for (int i = 0; i < 40; i++)
        {
            plain.Run(Move(North), 1);
            d.Run(Move(North), 1);
            if (overlay.Active) frames.Add(overlay.Frame);
            Assert.Equal(plain.Controller.Animation.ShortName, d.Controller.Animation.ShortName);
            Assert.Equal(plain.Controller.Position, d.Controller.Position);
        }
        Assert.Equal(Enumerable.Range(1, 11), frames);                    // 12 frames: 0 at the start, 1…11, then it ends
        Assert.False(overlay.Active);
        Assert.Null(overlay.Animation);
        Assert.Equal(plain.Played, d.Played);
        Assert.Contains("KONPISrun_rt", d.Played);                          // the pistol run after the plain start
    }

    [Fact]
    public void Action_frame_is_reported_once()
    {
        var d = Armed();
        Assert.Equal(50, d.Controller.StartOverlay(T.ReloadPistol, OverlaySlot.Weapon)!.ActionFrame);
        var overlay = d.Controller.Overlay(OverlaySlot.Weapon);
        var actions = new List<int>();
        var ends = new List<int>();
        for (int tick = 1; tick <= 100; tick++)
        {
            d.Idle(1);
            if (overlay.ActionNow) actions.Add(tick);
            if (overlay.EndedNow) ends.Add(tick);
        }
        Assert.Equal(new[] { 50 }, actions);
        Assert.Equal(new[] { 70 }, ends);
        Assert.False(overlay.Active);

        d.Controller.StartOverlay(T.ReloadPistol, OverlaySlot.Weapon);
        d.Idle(10);
        overlay.Stop();                                                    // cancelled: no action, no end
        Assert.False(overlay.Active || overlay.ActionNow || overlay.EndedNow);
        d.Idle(60);
        Assert.False(overlay.ActionNow || overlay.EndedNow);
    }

    [Fact]
    public void A_recoil_restarts_on_a_new_shot_and_never_replaces_a_reload()
    {
        var d = Armed();
        var c = d.Controller;
        var overlay = c.Overlay(OverlaySlot.Weapon);
        c.StartOverlay(T.AutopistolRecoil, OverlaySlot.Weapon);
        d.Idle(5);
        Assert.Equal(5, overlay.Frame);
        Assert.Equal("KONPISrecoil_autopistol", c.StartOverlay(T.AutopistolRecoil, OverlaySlot.Weapon)!.ShortName);
        Assert.Equal(0, overlay.Frame);                                    // restarted
        d.Idle(3);
        Assert.Equal("KONPISrecoil_autopistol", c.StartOverlay(T.AutopistolRecoil, OverlaySlot.Weapon, restart: false)!.ShortName);
        Assert.Equal(3, overlay.Frame);                                    // kept

        Assert.Equal("KONPISreload_autopis_o", c.StartOverlay(T.ReloadPistol, OverlaySlot.Weapon)!.ShortName);   // replaces the recoil
        d.Idle(4);
        Assert.Null(c.StartOverlay(T.AutopistolRecoil, OverlaySlot.Weapon));
        Assert.Equal(("KONPISreload_autopis_o", 4), (overlay.Animation!.ShortName, overlay.Frame));
        Assert.Null(c.StartOverlay(T.PhaseRifleRecoil, OverlaySlot.Weapon));                                     // not for a pistol
    }

    [Fact]
    public void Reload_overlay_from_Standing_plays_while_running()
    {
        var d = Armed();
        d.Run(Move(North), 40);
        Assert.Equal(S.RunningLeftDown, d.Controller.State is S.RunningRightDown ? S.RunningLeftDown : d.Controller.State);
        Assert.Equal("KONPISreload_autopis_o", d.Controller.StartOverlay(T.ReloadPistol, OverlaySlot.Weapon)!.ShortName);
        var overlay = d.Controller.Overlay(OverlaySlot.Weapon);
        d.Run(Move(North), 69);
        Assert.Equal(69, overlay.Frame);
        Assert.StartsWith("KONPISrun", d.Controller.Animation.ShortName);   // she kept running
        d.Run(Move(North), 1);
        Assert.True(overlay.EndedNow);

        // A rifle reload from Anything is found in the air too; one only from Standing is not looked up from Anything.
        var r = Armed(AnimationVarient.RightRifle);
        r.Run(Move(North, jump: true), 12);
        Assert.False(r.Controller.OnFloor);
        Assert.Equal("KONRIFreload_scram_o", r.Controller.StartOverlay(T.ReloadScramCannon, OverlaySlot.Weapon)!.ShortName);
        Assert.Null(r.Controller.StartOverlay(T.ReloadPistol, OverlaySlot.Weapon));
    }

    /// <summary>A decoded 10-frame animation (identity bones unless keyed), so the pose sampler has rotations to layer.</summary>
    private static MoveAnimation Decoded(string name, Action<TramWriter> setup)
    {
        var raw = new RawBlob();
        var b = new DatFileBuilder();
        var w = new TramWriter(10);
        w.U16(0x174, 1).U16(0x176, 0);   // not atomic
        setup(w);
        b.Add("TRAM", "TRAM" + name, w.Build(raw));
        var file = InstanceFile.Parse("t.dat", b.Build(), raw.ToRawFile("t.raw"));
        return MoveAnimation.FromAnimation(AnimationLoader.Load(new InstanceRef(file, 0)), 100);
    }

    private static float Angle(short raw) => raw * 360f / 65535f;

    private static void AssertRotation(Quaternion expected, Quaternion actual) =>
        Assert.True(MathF.Abs(Quaternion.Dot(Quaternion.Normalize(expected), Quaternion.Normalize(actual))) > 0.99999f,
            $"expected {expected}, got {actual}");

    // Base: chest bent 30° about X, head 20°. Overlay: chest (used) from 10° to 40°, head (replaced) turned 45° about Y.
    private static readonly MoveAnimation Base = Decoded("stand", w => w.EulerKeys(Bone.Chest, (0, 5461, 0, 0), (9, 5461, 0, 0))
        .EulerKeys(Bone.Head, (0, 3641, 0, 0), (9, 3641, 0, 0)));

    private static readonly MoveAnimation Flinch = Decoded("flinch", w =>
    {
        w.Type = T.HitOverlay;
        w.FromState = S.Anything;
        w.ToState = S.None;
        w.Flags = AnimationFlags.Overlay;
        w.UsedBones = BoneMask.Chest | BoneMask.Mid;
        w.ReplacedBones = BoneMask.Head;
        w.EulerKeys(Bone.Chest, (0, 1820, 0, 0), (9, 7282, 0, 0)).EulerKeys(Bone.Head, (0, 0, 8192, 0), (9, 0, 8192, 0));
    });

    [Fact]
    public void Replaced_bones_take_the_overlay_and_used_bones_add_it()
    {
        var basePose = CharacterPoser.Sample(Base, 3);
        var layered = CharacterPoser.Layer(basePose, Flinch, 9);
        AssertRotation(AnimationLoader.FromEuler(Angle(5461) + Angle(7282) - Angle(1820), 0, 0), layered.Rotations[(int)Bone.Chest]);
        AssertRotation(AnimationLoader.FromEuler(0, Angle(8192), 0), layered.Rotations[(int)Bone.Head]);
        AssertRotation(basePose.Rotations[(int)Bone.Mid], layered.Rotations[(int)Bone.Mid]);       // used, but the overlay does not move it
        for (int b = 0; b < Bones.Count; b++)
            if (b is not ((int)Bone.Chest or (int)Bone.Head or (int)Bone.Mid)) Assert.Equal(basePose.Rotations[b], layered.Rotations[b]);
        Assert.Equal(basePose.Root, layered.Root);
        AssertRotation(basePose.Rotations[(int)Bone.Chest], CharacterPoser.Layer(basePose, Flinch, 0).Rotations[(int)Bone.Chest]);  // first frame: no change

        // In the controller: the poser shows the animation frame with the overlay layered on top.
        var c = new CharacterController(new MovementSet(new[] { Base, Flinch }), Vector3.Zero, 0);
        var poser = new CharacterPoser(c);
        c.StartOverlay(T.HitOverlay, OverlaySlot.Hit);
        for (int i = 0; i < 9; i++)
        {
            c.Step(MovementIntent.None, BoxCollisionWorld.Flat());
            poser.Update(c);
        }
        var hit = c.Overlay(OverlaySlot.Hit);
        Assert.Equal(9, hit.Frame);
        var expected = CharacterPoser.Layer(CharacterPoser.Sample(c.Animation, c.PoseFrame), Flinch, 9);
        var frame = CharacterPoser.Frame(c);
        for (int b = 0; b < Bones.Count; b++)
        {
            AssertRotation(expected.Rotations[b], frame.Rotations[b]);
            AssertRotation(expected.Rotations[b], poser.Current.Rotations[b]);
        }
    }

    [Fact]
    public void Frame_is_the_pose_without_the_transition_blend()
    {
        var bow = Decoded("bow", w =>
        {
            w.Type = T.Crouch;
            w.ToState = S.Crouch;
            w.Heights = Enumerable.Repeat(5f, 10).ToArray();
            w.EulerKeys(Bone.Pelvis, (0, 16384, 0, 0), (9, 16384, 0, 0));
        });
        var c = new CharacterController(new MovementSet(new[] { Base, bow }), Vector3.Zero, 0);
        var poser = new CharacterPoser(c);
        c.Step(new MovementIntent(Vector2.Zero, Crouch: true), BoxCollisionWorld.Flat());
        poser.Update(c);
        Assert.Equal("bow", c.Animation.ShortName);
        Assert.Equal(9 + (5 - 9) / 8f, poser.Current.Root.Y, 4);                   // blending in
        Assert.Equal(5f, CharacterPoser.Frame(c).Root.Y, 4);                         // the frame itself
        AssertRotation(AnimationLoader.FromEuler(Angle(16384), 0, 0), CharacterPoser.Frame(c).Rotations[(int)Bone.Pelvis]);
    }

    [Fact]
    public void Weapon_varient_selects_armed_idles_at_once()
    {
        var d = new ControllerDriver(MoveAnimations.KonokoArmed());
        d.Idle(5);
        Assert.StartsWith("KONOKOidle", d.Controller.Animation.ShortName);
        d.Controller.WeaponVarient = Pistol;
        Assert.Equal(AnimationVarient.None, d.Controller.Varient);                   // read on the next tick
        d.Idle(1);
        Assert.Equal(("KONPISidle1", Pistol), (d.Controller.Animation.ShortName, d.Controller.Varient));
        d.Controller.InCombat = true;
        d.Idle(1);
        Assert.Equal(("KONPISidle1", Pistol | AnimationVarient.Combat), (d.Controller.Animation.ShortName, d.Controller.Varient));
        d.Controller.WeaponVarient = AnimationVarient.RightRifle;
        d.Idle(1);
        Assert.Equal("KONRIFidle1", d.Controller.Animation.ShortName);
        d.Controller.WeaponVarient = AnimationVarient.None;
        d.Idle(1);
        Assert.Equal("KONCOMidle1", d.Controller.Animation.ShortName);
    }

    [Fact]
    public void Hit_overlay_and_weapon_overlay_play_together()
    {
        var d = Armed();
        var c = d.Controller;
        c.StartOverlay(T.ReloadPistol, OverlaySlot.Weapon);
        d.Idle(10);
        Assert.Equal("KONOKObullet_chest1", c.StartOverlay(T.HitOverlay, OverlaySlot.Hit)!.ShortName);
        d.Idle(5);
        Assert.Equal((15, 5), (c.Overlay(OverlaySlot.Weapon).Frame, c.Overlay(OverlaySlot.Hit).Frame));
        Assert.Equal("KONOKObullet_chest1", c.StartOverlay(T.HitOverlay, OverlaySlot.Hit)!.ShortName);   // a second hit restarts the flinch
        Assert.Equal((15, 0), (c.Overlay(OverlaySlot.Weapon).Frame, c.Overlay(OverlaySlot.Hit).Frame));
        d.Idle(27);
        Assert.False(c.Overlay(OverlaySlot.Hit).Active);
        Assert.Equal(42, c.Overlay(OverlaySlot.Weapon).Frame);
    }
}
