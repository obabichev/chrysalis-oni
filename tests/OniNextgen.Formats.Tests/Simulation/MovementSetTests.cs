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

    [Fact]
    public void Load_decodes_every_non_overlay_entry_of_a_merged_collection()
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
        int overlay = AnimationPayloads.AddTram(b, raw, "TRAMrecoil", T.Stand, flags: AnimationFlags.Overlay);
        int panic = AnimationPayloads.AddTram(b, raw, "TRAMpanic_idle", T.Stand, varient: AnimationVarient.Panic);
        int pistol = AnimationPayloads.AddTram(b, raw, "TRAMpistol_idle", T.Stand, varient: AnimationVarient.RightPistol);
        int sprint = AnimationPayloads.AddTram(b, raw, "TRAMsprint", T.Run, S.RunningLeftDown, S.RunningRightDown, varient: AnimationVarient.Sprint);
        int trac = AnimationPayloads.AddTrac(b, "TRACk", -1, (100, runIndex), (300, idle), (100, punch), (100, overlay),
            (100, panic), (100, pistol), (100, sprint));
        var file = InstanceFile.Parse("level0_Final.dat", b.Build(), raw.ToRawFile("level0_Final.raw"));
        var files = new LevelFiles(file, file);

        var set = MovementSet.Load(AnimationSetLoader.Load(files, new InstanceRef(file, trac)));

        Assert.Equal(new[] { "run", "idle", "punch", "sprint" }, set.Animations.Select(a => a.ShortName));   // no overlay, panic or weapon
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
