using OniNextgen.Formats;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using static OniNextgen.Formats.Tests.Support.AnimationPayloads;

namespace OniNextgen.Formats.Tests.Domain;

public class AnimationSetTests
{
    /// <summary>
    /// level0: TRACcore (root) with TRAMcore_idle (Stand), TRAMcore_run (Run), TRAMcore_run_combat (Run, Combat).
    /// level: TRACchild → placeholder TRACcore, entries TRAMchild_stand_combat (Stand, Combat), TRAMchild_idle1 (Stand,
    /// weight 300), TRAMchild_idle2 (Stand, weight 100), TRAMchild_fidget (Idle), TRAMchild_run (Run), placeholder TRAMgone.
    /// </summary>
    private static (LevelFiles Files, InstanceRef Child) Chain()
    {
        var raw0 = new RawBlob();
        var g = new DatFileBuilder();
        int coreIdle = AddTram(g, raw0, "TRAMcore_idle", AnimationType.Stand);
        int coreRun = AddTram(g, raw0, "TRAMcore_run", AnimationType.Run, AnimationState.RunStart);
        int coreRunCombat = AddTram(g, raw0, "TRAMcore_run_combat", AnimationType.Run, AnimationState.RunStart,
            varient: AnimationVarient.Combat);
        AddTrac(g, "TRACcore", -1, (100, coreIdle), (100, coreRun), (100, coreRunCombat));

        var raw1 = new RawBlob();
        var l = new DatFileBuilder();
        int combatStand = AddTram(l, raw1, "TRAMchild_stand_combat", AnimationType.Stand, varient: AnimationVarient.Combat);
        int idle1 = AddTram(l, raw1, "TRAMchild_idle1", AnimationType.Stand);
        int idle2 = AddTram(l, raw1, "TRAMchild_idle2", AnimationType.Stand);
        int fidget = AddTram(l, raw1, "TRAMchild_fidget", AnimationType.Idle);
        int run = AddTram(l, raw1, "TRAMchild_run", AnimationType.Run, AnimationState.RunStart);
        int gone = l.AddPlaceholder("TRAM", "TRAMgone");
        int core = l.AddPlaceholder("TRAC", "TRACcore");
        int child = AddTrac(l, "TRACchild", core, (100, combatStand), (300, idle1), (100, idle2), (100, fidget),
            (100, run), (100, gone));

        var globals = InstanceFile.Parse("level0_Final.dat", g.Build(), raw0.ToRawFile("level0_Final.raw"));
        var level = InstanceFile.Parse("level1_Final.dat", l.Build(), raw1.ToRawFile("level1_Final.raw"));
        return (new LevelFiles(level, globals), new InstanceRef(level, child));
    }

    [Fact]
    public void Trac_reads_parent_and_weighted_entries()
    {
        var b = new DatFileBuilder();
        AddTrac(b, "TRACx", 7, (100, 3), (900, 4));
        var trac = Trac.Read(new InstanceRef(InstanceFile.Parse("t.dat", b.Build()), 0));
        Assert.Equal(Link.Encode(7), trac.Parent);
        Assert.Equal(new[] { new TracEntry(100, Link.Encode(3)), new TracEntry(900, Link.Encode(4)) }, trac.Entries);
    }

    [Fact]
    public void Child_entries_come_first_and_replace_the_parents_group()
    {
        var (files, child) = Chain();
        var unresolved = new List<string>();

        var set = AnimationSetLoader.Load(files, child, unresolved);

        Assert.Equal(new[] { "TRACchild", "TRACcore" }, set.Collections);
        Assert.Equal(new[]
        {
            "TRAMchild_stand_combat", "TRAMchild_idle1", "TRAMchild_idle2", "TRAMchild_fidget", "TRAMchild_run",
            "TRAMcore_run_combat",
        }, set.Entries.Select(e => e.Name));
        Assert.Equal(new[] { 0, 0, 0, 0, 0, 1 }, set.Entries.Select(e => e.Depth));
        Assert.Equal(300, set.Entries[1].Weight);
        Assert.Equal("TRACcore", set.Entries[^1].Collection);
        Assert.Equal(new[] { "TRAMgone" }, unresolved);
    }

    [Fact]
    public void The_idle_is_the_first_plain_standing_stand()
    {
        var (files, child) = Chain();
        var idle = AnimationSetLoader.Load(files, child).FindIdle();
        Assert.Equal("TRAMchild_idle1", idle?.Name);
    }

    [Fact]
    public void A_set_without_a_plain_stand_has_no_idle()
    {
        var raw = new RawBlob();
        var b = new DatFileBuilder();
        int run = AddTram(b, raw, "TRAMrun", AnimationType.Run);
        int trac = AddTrac(b, "TRACx", -1, (100, run));
        var file = InstanceFile.Parse("t.dat", b.Build(), raw.ToRawFile());
        Assert.Null(AnimationSetLoader.Load(new LevelFiles(file, file), new InstanceRef(file, trac)).FindIdle());
        Assert.Null(AnimationSet.Empty.FindIdle());
    }

    [Fact]
    public void Entries_are_found_by_full_or_short_name()
    {
        var (files, child) = Chain();
        var set = AnimationSetLoader.Load(files, child);
        Assert.Equal("TRAMcore_run_combat", set.Find("core_run_combat")?.Name);
        Assert.Equal("child_run", set.Find("TRAMchild_run")?.ShortName);
        Assert.Null(set.Find("nothing"));
    }

    [Fact]
    public void An_unresolved_parent_ends_the_chain_and_is_counted()
    {
        var raw = new RawBlob();
        var b = new DatFileBuilder();
        int idle = AddTram(b, raw, "TRAMidle", AnimationType.Stand);
        int parent = b.AddPlaceholder("TRAC", "TRACTanker_animations");
        int trac = AddTrac(b, "TRACx", parent, (100, idle));
        var file = InstanceFile.Parse("t.dat", b.Build(), raw.ToRawFile());
        var unresolved = new List<string>();

        var set = AnimationSetLoader.Load(new LevelFiles(file, file), new InstanceRef(file, trac), unresolved);

        Assert.Equal(new[] { "TRACx" }, set.Collections);
        Assert.Equal(new[] { "TRACTanker_animations" }, unresolved);
    }

    private static int AddThrow(DatFileBuilder b, RawBlob raw, string name, AnimationType type, AnimationType target)
    {
        var tram = new TramWriter(4)
        {
            Type = type, Varient = AnimationVarient.Combat, Flags = AnimationFlags.ThrowSource | AnimationFlags.Atomic,
        }.Throw(new System.Numerics.Vector3(-1, 0, 11.7f), MathF.PI, 15, target);
        return b.Add("TRAM", name, tram.Build(raw));
    }

    /// <summary>
    /// R-ThrowMerge chain. level0: TRACcore with TRAMcore_throw (ThrowForwardPunch → Thrown1), TRAMcore_disarm
    /// (ThrowForwardPunch → Thrown11), TRAMcore_kick (ThrowForwardKick → Thrown2) and TRAMcore_punch (Punch); level:
    /// TRACchild → TRACcore with TRAMchild_throw (ThrowForwardPunch → Thrown1) and TRAMchild_punch (Punch). All Combat.
    /// </summary>
    private static AnimationSet ThrowChain()
    {
        var raw0 = new RawBlob();
        var g = new DatFileBuilder();
        int coreThrow = AddThrow(g, raw0, "TRAMcore_throw", AnimationType.ThrowForwardPunch, AnimationType.Thrown1);
        int coreDisarm = AddThrow(g, raw0, "TRAMcore_disarm", AnimationType.ThrowForwardPunch, AnimationType.Thrown11);
        int coreKick = AddThrow(g, raw0, "TRAMcore_kick", AnimationType.ThrowForwardKick, AnimationType.Thrown2);
        int corePunch = AddTram(g, raw0, "TRAMcore_punch", AnimationType.Punch, varient: AnimationVarient.Combat);
        AddTrac(g, "TRACcore", -1, (100, coreThrow), (100, coreDisarm), (100, coreKick), (100, corePunch));

        var raw1 = new RawBlob();
        var l = new DatFileBuilder();
        int childThrow = AddThrow(l, raw1, "TRAMchild_throw", AnimationType.ThrowForwardPunch, AnimationType.Thrown1);
        int childPunch = AddTram(l, raw1, "TRAMchild_punch", AnimationType.Punch, varient: AnimationVarient.Combat);
        int core = l.AddPlaceholder("TRAC", "TRACcore");
        int child = AddTrac(l, "TRACchild", core, (100, childThrow), (100, childPunch));

        var globals = InstanceFile.Parse("level0_Final.dat", g.Build(), raw0.ToRawFile("level0_Final.raw"));
        var level = InstanceFile.Parse("level1_Final.dat", l.Build(), raw1.ToRawFile("level1_Final.raw"));
        return AnimationSetLoader.Load(new LevelFiles(level, globals), new InstanceRef(level, child));
    }

    [Fact]
    public void Throw_entries_with_different_targets_are_both_kept()
    {
        var set = ThrowChain();
        Assert.Equal(AnimationType.Thrown1, set.Find("child_throw")!.ThrowTarget);
        var disarm = set.Find("core_disarm")!;
        Assert.Equal((AnimationType?)AnimationType.Thrown11, disarm.ThrowTarget);
        Assert.Equal(1, disarm.Depth);
    }

    [Fact]
    public void A_nearer_throw_with_the_same_target_hides_the_ancestor()
    {
        var set = ThrowChain();
        Assert.Null(set.Find("core_throw"));
        Assert.Equal(new[] { "TRAMchild_throw", "TRAMchild_punch", "TRAMcore_disarm", "TRAMcore_kick" }, set.Entries.Select(e => e.Name));
    }

    [Fact]
    public void Non_throw_merge_is_unchanged()
    {
        var set = ThrowChain();
        Assert.Null(set.Find("core_punch"));                                   // hidden by the child's (Standing, Punch, Combat)
        Assert.Null(set.Find("child_punch")!.ThrowTarget);
        Assert.Equal(AnimationType.Thrown2, set.Find("core_kick")!.ThrowTarget);
        var (files, child) = Chain();
        Assert.All(AnimationSetLoader.Load(files, child).Entries, e => Assert.Null(e.ThrowTarget));
    }

    [Fact]
    public void A_parent_loop_is_a_format_error()
    {
        var b = new DatFileBuilder();
        AddTrac(b, "TRACa", 1);
        AddTrac(b, "TRACb", 0);
        var file = InstanceFile.Parse("t.dat", b.Build());
        var ex = Assert.Throws<OniFormatException>(() => AnimationSetLoader.Load(new LevelFiles(file, file), new InstanceRef(file, 0)));
        Assert.Equal("t.dat #0 TRAC @0x18: animation collection parent chain loops", ex.Message);
    }
}
