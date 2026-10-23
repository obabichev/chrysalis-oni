using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

public class MovementSetTests
{
    private static readonly MovementSet Set = MoveAnimations.Konoko();
    private const AnimationVarient Plain = AnimationVarient.None;

    private static string? Pick(AnimationState state, AnimationType type, AnimationVarient active = Plain) =>
        Set.Choose(state, type, active, new Random(1))?.Animation.ShortName;

    [Fact]
    public void A_primary_key_is_the_animations_from_state()
    {
        var choice = Set.Choose(S.Standing, T.RunStart, Plain, new Random(1))!;
        Assert.Equal("KONOKOrun1stepa", choice.Animation.ShortName);
        Assert.Null(choice.ShortcutLength);
        Assert.False(choice.ReplaceAtomic);
        Assert.Equal("KONOKOrunstart", Pick(S.RunStart, T.Run));
        Assert.Equal("KONOKOrun_lt", Pick(S.RunningLeftDown, T.Run));
        Assert.Equal("KONOKOrun_rt", Pick(S.RunningRightDown, T.Run));
    }

    [Fact]
    public void A_shortcut_adds_a_key_with_its_own_length_and_replace_atomic_flag()
    {
        var stop = Set.Choose(S.RunningRightDown, T.RunStop, Plain, new Random(1))!;
        Assert.Equal("KONOKOrunstop", stop.Animation.ShortName);
        Assert.Equal(10, stop.ShortcutLength);
        Assert.False(stop.ReplaceAtomic);

        var walkToRun = Set.Choose(S.WalkingRightDown, T.Run, Plain, new Random(1))!;
        Assert.Equal("KONOKOrun_rt", walkToRun.Animation.ShortName);
        Assert.Equal(15, walkToRun.ShortcutLength);
        Assert.True(walkToRun.ReplaceAtomic);
    }

    [Fact]
    public void A_None_from_state_is_reachable_only_through_shortcuts()
    {
        Assert.Empty(Set.Candidates(S.None, T.RunStop, Plain));
        Assert.Empty(Set.Candidates(S.Standing, T.RunStop, Plain));
        Assert.Equal(new[] { "KONOKOjump_fw_start" },
            Set.Candidates(S.RunStart, T.Jump, Plain).Select(c => c.Animation.ShortName));
    }

    [Fact]
    public void An_Anything_shortcut_matches_every_state()
    {
        foreach (var state in new[] { S.Standing, S.RunningLeftDown, S.WalkingRightDown, S.Crouch, S.CrouchWalk, S.Falling })
        {
            var fly = Set.Choose(state, T.Fly, Plain, new Random(1))!;
            Assert.Equal("KONOKOjump_idle", fly.Animation.ShortName);
            Assert.Equal(6, fly.ShortcutLength);
        }
        // R-Anything: a key naming the state itself wins over the wildcard.
        Assert.Equal(new[] { "KONOKOjump_fw_idle" },
            Set.Candidates(S.FlyingForward, T.Fly, Plain).Select(c => c.Animation.ShortName));
    }

    [Fact]
    public void A_shortcut_from_the_primary_state_adds_no_second_key()
    {
        var set = new MovementSet(new[]
        {
            MoveAnimations.Move("a", T.Run, S.RunStart, S.RunningLeftDown, 5, shortcuts: MoveAnimations.Sc(S.RunStart, 4)),
        });
        var only = Assert.Single(set.Candidates(S.RunStart, T.Run, Plain));
        Assert.Null(only.ShortcutLength);
    }

    [Fact]
    public void R_Varient_prefers_plain_borrows_Combat_and_never_Panic()
    {
        for (int seed = 0; seed < 50; seed++)
            Assert.Contains(Set.Choose(S.Standing, T.Stand, Plain, new Random(seed))!.Animation.ShortName,
                new[] { "KONOKOidle1", "KONOKOidle2" });
        Assert.Equal("KONCOMidle1", Pick(S.Standing, T.Stand, AnimationVarient.Combat));
        Assert.Equal("KONCOMcrouch_fw", Pick(S.RunningLeftDown, T.CrouchForward));
        Assert.Equal("KONOKOrun_slide", Pick(S.RunningLeftDown, T.CrouchForward, AnimationVarient.Sprint));
        Assert.Equal("KONSPRrun_lt", Pick(S.RunningLeftDown, T.Run, AnimationVarient.Sprint));
        Assert.Equal("KONOKOrun1stepa", Pick(S.Standing, T.RunStart, AnimationVarient.Sprint));
        Assert.DoesNotContain(Set.Candidates(S.Standing, T.Stand, AnimationVarient.Combat), c => c.Animation.Varient == AnimationVarient.Panic);
    }

    [Fact]
    public void Weighted_choice_follows_the_weights_and_repeats_with_the_same_seed()
    {
        var set = new MovementSet(new[]
        {
            MoveAnimations.Move("heavy", T.Stand, S.Standing, S.Standing, 10, weight: 300),
            MoveAnimations.Move("light", T.Stand, S.Standing, S.Standing, 10, weight: 100),
        });
        var random = new Random(42);
        var picks = Enumerable.Range(0, 4000).Select(_ => set.Choose(S.Standing, T.Stand, Plain, random)!.Animation.ShortName).ToList();
        Assert.InRange(picks.Count(p => p == "heavy"), 2800, 3200);

        var again = new Random(42);
        Assert.Equal(picks, Enumerable.Range(0, 4000).Select(_ => set.Choose(S.Standing, T.Stand, Plain, again)!.Animation.ShortName));
    }

    [Fact]
    public void A_single_candidate_draws_no_random_number()
    {
        var used = new Random(7);
        var fresh = new Random(7);
        Assert.NotNull(Set.Choose(S.Standing, T.RunStart, Plain, used));
        Assert.Equal(fresh.Next(), used.Next());
    }

    [Fact]
    public void A_hole_has_no_candidate_and_R_Hole_Type_prefers_the_types_own_loop()
    {
        Assert.Null(Set.Choose(S.CrouchWalk, T.Crouch, Plain, new Random(1)));
        Assert.Null(Set.Choose(S.Crouch, T.Jump, Plain, new Random(1)));
        Assert.Equal("KONOKOcrouch_idle", Set.ChooseIgnoringState(T.Crouch, Plain, new Random(1))!.Animation.ShortName);
        Assert.Contains(Set.ChooseIgnoringState(T.Stand, Plain, new Random(1))!.Animation.ShortName, new[] { "KONOKOidle1", "KONOKOidle2" });
        Assert.Null(Set.ChooseIgnoringState(T.Slide, Plain, new Random(1)));
    }

    [Fact]
    public void Blend_length_is_the_shortcuts_else_the_outgoing_end_interpolation_else_8()
    {
        var roll = Set.Animations.Single(a => a.ShortName == "KONCOMcrouch_fw");
        var idle = Set.Animations.Single(a => a.ShortName == "KONOKOidle1");
        var viaShortcut = Set.Choose(S.RunningLeftDown, T.RunStop, Plain, new Random(1))!;
        var primary = Set.Choose(S.Standing, T.Stand, Plain, new Random(1))!;
        Assert.Equal(10, MovementSet.BlendLength(viaShortcut, roll));
        Assert.Equal(6, MovementSet.BlendLength(primary, roll));
        Assert.Equal(8, MovementSet.BlendLength(primary, idle));
        Assert.Equal(8, MovementSet.BlendLength(primary, null));
    }

    private const AnimationVarient Pistol = AnimationVarient.RightPistol;

    /// <summary>Konoko's set plus a pistol idle and run, the pistol recoil and reload overlays and a hit overlay.</summary>
    private static readonly MovementSet Armed = new(MoveAnimations.KonokoAnimations().Concat(new[]
    {
        MoveAnimations.Move("KONPISidle1", T.Stand, S.Standing, S.Standing, 70, varient: Pistol, flags: AnimationFlags.DoAim),
        MoveAnimations.Move("KONPISrun_lt", T.Run, S.RunningLeftDown, S.RunningRightDown, 19, 16.8f / 19, varient: Pistol),
        MoveAnimations.Move("KONRIFidle1", T.Stand, S.Standing, S.Standing, 60, varient: AnimationVarient.RightRifle),
        MoveAnimations.Move("KONPISrecoil_autopistol", T.AutopistolRecoil, S.Anything, S.Anything, 12, varient: Pistol,
            flags: AnimationFlags.Overlay),
        MoveAnimations.Move("KONPISreload_autopis_o", T.ReloadPistol, S.Standing, S.Anything, 70, varient: Pistol,
            flags: AnimationFlags.Overlay),
        MoveAnimations.Move("KONOKObullet_chest1", T.HitOverlay, S.Anything, S.None, 27, flags: AnimationFlags.Overlay),
    }));

    [Fact]
    public void Armed_varient_prefers_the_pistol_idle()
    {
        string? With(AnimationVarient active, S state = S.Standing, T type = T.Stand) =>
            Armed.Choose(state, type, active, new Random(1))?.Animation.ShortName;
        Assert.Equal("KONPISidle1", With(Pistol));
        Assert.Equal("KONPISidle1", With(Pistol | AnimationVarient.Combat));   // the weapon bit beats Combat
        Assert.Equal("KONRIFidle1", With(AnimationVarient.RightRifle | AnimationVarient.Combat));
        Assert.Equal("KONPISrun_lt", With(Pistol, S.RunningLeftDown, T.Run));
        Assert.Equal("KONOKOrunstart", With(Pistol, S.RunStart, T.Run));          // no pistol one: the plain one
        Assert.Equal("KONCOMcrouch_fw", With(Pistol, S.RunningLeftDown, T.CrouchForward));
    }

    [Fact]
    public void Unarmed_lookup_never_returns_a_weapon_animation()
    {
        var varients = new[] { Plain, AnimationVarient.Combat, AnimationVarient.Sprint, AnimationVarient.Sprint | AnimationVarient.Combat };
        foreach (var active in varients)
        foreach (var a in Armed.Animations)
        {
            Assert.All(Armed.Candidates(a.FromState, a.Type, active), c => Assert.Equal(0, (int)(c.Animation.Varient & WeaponVarients.Mask)));
            Assert.Equal(0, (int)((Armed.ChooseIgnoringState(a.Type, active, new Random(1))?.Animation.Varient ?? 0) & WeaponVarients.Mask));
        }
    }

    [Fact]
    public void Overlays_are_not_candidates_but_ChooseOverlay_finds_them()
    {
        Assert.Equal(new[] { "KONPISrecoil_autopistol", "KONPISreload_autopis_o", "KONOKObullet_chest1" },
            Armed.Overlays.Select(o => o.ShortName));
        Assert.All(Armed.Overlays, o => Assert.True(o.IsOverlay));
        Assert.DoesNotContain(Armed.Animations, a => a.IsOverlay);
        Assert.Empty(Armed.Candidates(S.Standing, T.AutopistolRecoil, Pistol));
        Assert.Null(Armed.ChooseIgnoringState(T.HitOverlay, Plain, new Random(1)));

        string? Overlay(T type, S state, AnimationVarient active) => Armed.ChooseOverlay(type, state, active, new Random(1))?.ShortName;
        Assert.Equal("KONPISrecoil_autopistol", Overlay(T.AutopistolRecoil, S.RunningLeftDown, Pistol));   // from Anything
        Assert.Equal("KONPISrecoil_autopistol", Overlay(T.AutopistolRecoil, S.Standing, Pistol | AnimationVarient.Combat));
        Assert.Null(Overlay(T.AutopistolRecoil, S.Standing, Plain));                                       // unarmed: no pistol overlay
        Assert.Equal("KONPISreload_autopis_o", Overlay(T.ReloadPistol, S.Standing, Pistol));
        Assert.Null(Overlay(T.ReloadPistol, S.RunningLeftDown, Pistol));                                   // only from Standing
        Assert.Equal("KONOKObullet_chest1", Overlay(T.HitOverlay, S.Falling, Pistol));
    }

    [Fact]
    public void Weapon_varients_follow_the_hand_and_the_kind()
    {
        Assert.Equal(AnimationVarient.RightPistol | AnimationVarient.LeftPistol | AnimationVarient.RightRifle | AnimationVarient.LeftRifle,
            WeaponVarients.Mask);
        Assert.Equal(AnimationVarient.RightPistol, WeaponVarients.For(rifle: false, leftHanded: false));
        Assert.Equal(AnimationVarient.LeftPistol, WeaponVarients.For(rifle: false, leftHanded: true));
        Assert.Equal(AnimationVarient.RightRifle, WeaponVarients.For(rifle: true, leftHanded: false));
        Assert.Equal(AnimationVarient.LeftRifle, WeaponVarients.For(rifle: true, leftHanded: true));
        Assert.Equal(AnimationVarient.RightPistol | AnimationVarient.Combat, WeaponVarients.Mirror(AnimationVarient.LeftPistol | AnimationVarient.Combat));
        Assert.Equal(AnimationVarient.LeftRifle, WeaponVarients.Mirror(AnimationVarient.RightRifle));
        Assert.Equal(AnimationVarient.Sprint, WeaponVarients.Mirror(AnimationVarient.Sprint));
        Assert.True(WeaponVarients.IsRifle(AnimationVarient.LeftRifle | AnimationVarient.Combat));
        Assert.False(WeaponVarients.IsRifle(AnimationVarient.RightPistol));
    }

    [Fact]
    public void Load_keeps_weapon_varients_and_puts_overlays_apart()
    {
        var raw = new RawBlob();
        var b = new DatFileBuilder();
        var run = new TramWriter(4) { Type = T.Run, FromState = S.RunningLeftDown, ToState = S.RunningRightDown };
        run.Velocities = Enumerable.Repeat(new System.Numerics.Vector2(0, 0.5f), 4).ToArray();
        run.Part(0x20, new PayloadWriter().UInt16((ushort)S.WalkingLeftDown).UInt16(15).UInt32(1).ToArray()).Byte(0x185, 1);
        run.U16(0x174, 0).U16(0x176, 0xFFFF).U16(0x178, 6);
        int runIndex = b.Add("TRAM", "TRAMrun", run.Build(raw));
        int idle = AnimationPayloads.AddTram(b, raw, "TRAMidle", T.Stand);
        int punch = AnimationPayloads.AddTram(b, raw, "TRAMpunch", T.Punch);
        var recoil = new TramWriter(12)
        {
            Type = T.AutopistolRecoil, FromState = S.Anything, ToState = S.Anything, Varient = AnimationVarient.RightPistol,
            Flags = AnimationFlags.Overlay, UsedBones = BoneMask.RightArm | BoneMask.RightWrist | BoneMask.RightFist,
        };
        int overlay = b.Add("TRAM", "TRAMrecoil", recoil.Build(raw));
        var reload = new TramWriter(70)
        {
            Type = T.ReloadPistol, ToState = S.Anything, Varient = AnimationVarient.RightPistol, Flags = AnimationFlags.Overlay,
            UsedBones = BoneMask.Chest, ReplacedBones = BoneMask.Head | BoneMask.RightArm, ActionFrame = 50,
        };
        int reloadIndex = b.Add("TRAM", "TRAMreload", reload.Build(raw));
        int panic = AnimationPayloads.AddTram(b, raw, "TRAMpanic_idle", T.Stand, varient: AnimationVarient.Panic);
        int pistol = AnimationPayloads.AddTram(b, raw, "TRAMpistol_idle", T.Stand, varient: AnimationVarient.RightPistol);
        int sprint = AnimationPayloads.AddTram(b, raw, "TRAMsprint", T.Run, S.RunningLeftDown, S.RunningRightDown, varient: AnimationVarient.Sprint);
        int trac = AnimationPayloads.AddTrac(b, "TRACk", -1, (100, runIndex), (300, idle), (100, punch), (100, overlay),
            (100, panic), (100, pistol), (100, sprint), (100, reloadIndex));
        var file = InstanceFile.Parse("level0_Final.dat", b.Build(), raw.ToRawFile("level0_Final.raw"));
        var files = new LevelFiles(file, file);

        var set = MovementSet.Load(AnimationSetLoader.Load(files, new InstanceRef(file, trac)));

        // No overlay; the panic idle since 5b-1 (R-Panic).
        Assert.Equal(new[] { "run", "idle", "punch", "panic_idle", "pistol_idle", "sprint" }, set.Animations.Select(a => a.ShortName));
        Assert.Equal(new[] { "recoil", "reload" }, set.Overlays.Select(a => a.ShortName));
        var loadedReload = set.Overlays[1];
        Assert.Equal((50, BoneMask.Chest, BoneMask.Head | BoneMask.RightArm), (loadedReload.ActionFrame, loadedReload.UsedBones, loadedReload.ReplacedBones));
        Assert.Equal(-1, set.Overlays[0].ActionFrame);                                                         // 0xFFFF: none
        Assert.Equal(-1, set.Animations[1].ActionFrame);
        var loadedRun = set.Animations[0];
        Assert.Equal(4, loadedRun.FrameCount);
        Assert.Equal(0.5f, loadedRun.Velocities[3].Y);
        Assert.Equal(9f, loadedRun.Heights[0]);
        Assert.True(loadedRun.IsAtomicAt(0) && loadedRun.IsAtomicAt(3));
        Assert.Equal(6, loadedRun.EndInterpolation);
        Assert.Equal(new TramShortcut(S.WalkingLeftDown, 15, true), Assert.Single(loadedRun.Shortcuts));
        Assert.NotNull(loadedRun.Source);
        Assert.Equal(300, set.Animations[1].Weight);
    }
}
