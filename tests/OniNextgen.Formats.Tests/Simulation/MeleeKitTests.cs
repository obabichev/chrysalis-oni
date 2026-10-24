using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Support.MeleeSamples;
using S = OniNextgen.Formats.Templates.AnimationState;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The MELE move table and the compilation of a profile against a class's animations (ai.md §4.2; Review Focus 5).</summary>
public class MeleeKitTests
{
    private static MeleeInput? AttackInput(string name) => MeleeMoveTable.Attack(Attack(name).Type);
    private static MeleeInput? ThrowInput(string name) => MeleeMoveTable.Throw(Throw(name).Type);
    private static MeleeInput? EvadeInput(string name) => MeleeMoveTable.Evade(Evade(name).Type);

    private static MeleeInput In(T type, S from, bool kick = false, MoveDirection direction = MoveDirection.None, bool crouch = false,
        bool jump = false, bool run = false, bool combo = false) => new(type, from, kick, direction, crouch, jump, run, combo);

    [Fact]
    public void Attack_names_map_to_their_animation_types_and_inputs()
    {
        Assert.Equal(In(T.Punch, S.Standing), AttackInput("P"));
        Assert.Equal(In(T.Punch2, S.Standing, combo: true), AttackInput("PP"));
        Assert.Equal(In(T.Punch3, S.Standing, combo: true), AttackInput("PPP"));
        Assert.Equal(In(T.Kick2, S.Standing, kick: true, combo: true), AttackInput("KK"));
        Assert.Equal(In(T.KickForward, S.Standing, kick: true, direction: MoveDirection.Forward), AttackInput("KF"));
        Assert.Equal(In(T.PunchBack, S.Standing, direction: MoveDirection.Back), AttackInput("PB"));
        Assert.Equal(In(T.KickLow, S.Standing, kick: true, crouch: true), AttackInput("KD"));
        Assert.Equal(In(T.PunchLow, S.Standing, crouch: true), AttackInput("PD"));
        Assert.Equal(In(T.RunPunch, S.RunningLeftDown, direction: MoveDirection.Forward, run: true), AttackInput("R_P"));
        Assert.Equal(In(T.KickForward, S.Crouch, kick: true, direction: MoveDirection.Forward, crouch: true), AttackInput("C_KF"));
        Assert.Equal(In(T.Kick, S.Falling, kick: true, jump: true), AttackInput("J_K"));
        Assert.Equal(In(T.Kick, S.FallenBack, kick: true), AttackInput("GETUP_KF"));
        Assert.Equal(In(T.GetupKickBack, S.FallenBack, kick: true, direction: MoveDirection.Back), AttackInput("GETUP_KB"));
        Assert.Equal(In(T.Kick, S.CrouchStart, kick: true), AttackInput("CS_K"));
        Assert.Null(MeleeMoveTable.Attack(9));   // a type the data never uses

        // What the input path makes of them: the same types (R-AttackInput, R-ComboGrammar).
        foreach (var name in new[] { "P", "PF", "PL", "KB", "KD", "PD", "R_K", "RB_P", "RL_K", "C_PF", "C_K2", "GETUP_KB", "CS_P" })
        {
            var i = AttackInput(name)!.Value;
            Assert.Equal(i.Type, OniNextgen.Simulation.AttackInput.Basic(i.From, new AttackPress(i.Kick, i.Direction, i.Crouch, 0)));
        }
        Assert.Equal(T.Punch3, OniNextgen.Simulation.AttackInput.ComboStep(T.Punch2, new AttackPress(false, MoveDirection.None, false, 0)));
    }

    [Fact]
    public void Throw_names_pick_side_and_button()
    {
        Assert.Equal(In(T.ThrowForwardPunch, S.Standing, direction: MoveDirection.Forward), ThrowInput("P_Front"));
        Assert.Equal(In(T.ThrowForwardKick, S.Standing, kick: true, direction: MoveDirection.Forward), ThrowInput("K_Front"));
        Assert.Equal(In(T.ThrowBackwardPunch, S.Standing, direction: MoveDirection.Forward), ThrowInput("P_Behind"));
        Assert.Equal(In(T.ThrowBackwardKick, S.Standing, kick: true, direction: MoveDirection.Forward), ThrowInput("K_Behind"));
        Assert.Equal(In(T.RunThrowForwardPunch, S.RunningLeftDown, direction: MoveDirection.Forward, run: true), ThrowInput("RP_Front"));
        Assert.Equal(In(T.RunThrowBackwardKick, S.RunningLeftDown, kick: true, direction: MoveDirection.Forward, run: true), ThrowInput("RK_Behind"));
        Assert.Equal(In(T.ThrowForwardPunch, S.Standing, direction: MoveDirection.Forward), ThrowInput("P_FrontDisarm"));
        Assert.Equal(In(T.ThrowBackwardPunch, S.Standing, direction: MoveDirection.Forward), ThrowInput("P_BehindDisarm"));
        Assert.Null(MeleeMoveTable.Throw(9));
    }

    [Fact]
    public void Evade_names_map_to_rolls_and_run_jumps()
    {
        Assert.Equal(In(T.CrouchForward, S.Standing, direction: MoveDirection.Forward, crouch: true), EvadeInput("RollForward"));
        Assert.Equal(In(T.CrouchBack, S.Standing, direction: MoveDirection.Back, crouch: true), EvadeInput("RollBackward"));
        Assert.Equal(In(T.CrouchLeft, S.Standing, direction: MoveDirection.Left, crouch: true), EvadeInput("RollLeft"));
        Assert.Equal(In(T.CrouchRight, S.Standing, direction: MoveDirection.Right, crouch: true), EvadeInput("RollRight"));
        Assert.Equal(In(T.Jump, S.Standing, direction: MoveDirection.Back, jump: true), EvadeInput("JumpBack"));
        Assert.Equal(In(T.Jump, S.RunningLeftDown, direction: MoveDirection.Forward, jump: true, run: true), EvadeInput("RunJumpForward"));
        Assert.Equal(In(T.CrouchForward, S.RunningLeftDown, direction: MoveDirection.Forward, crouch: true, run: true), EvadeInput("SlideForward"));
        Assert.Null(EvadeInput("SlideLeft"));   // our controller has no side slide from a run

        Assert.Equal(T.Taunt, MeleeMoveTable.ManeuverAnimation(Taunt(1).Type));
        Assert.Null(MeleeMoveTable.ManeuverAnimation(Pause(1).Type));
        Assert.True(MeleeMoveTable.IsPosition(Close(side: "Back").Type, out var direction, out bool run, out bool crouch, out bool jump));
        Assert.Equal((MoveDirection.Back, false, false, false), (direction, run, crouch, jump));
        Assert.True(MeleeMoveTable.IsPosition(Position("RunJumpLeft").Type, out direction, out run, out crouch, out jump));
        Assert.Equal((MoveDirection.Left, true, false, true), (direction, run, crouch, jump));
        Assert.True(MeleeMoveTable.IsPosition(Position("Crouch").Type, out direction, out run, out crouch, out jump));
        Assert.Equal((MoveDirection.None, false, true, false), (direction, run, crouch, jump));
        Assert.False(MeleeMoveTable.IsPosition(6, out _, out _, out _, out _));
    }

    [Fact]
    public void Techniques_with_moves_the_class_cannot_perform_are_dropped_with_one_warning()
    {
        // Konoko's synthetic set has no Punch4 and, without its taunt, no Taunt; type 9 is no attack the table knows.
        var noTaunt = new MovementSet(CombatAnimations.Konoko().Animations.Where(a => a.Type != T.Taunt));
        var profile = Profile(
            Technique("Punch_Cmbo", 80, Close(), Attack("P"), Attack("PP"), Attack("PPP"), Pause(0.7f)),
            Technique("Four", 50, Close(), Attack("P"), Attack("PP"), Attack("PPP"), Attack("PPPP")),
            Technique("Taunt", 1, RandomStop(85), Taunt(1.1f)),
            Technique("Odd", 10, new MeleeMove(MeleeMoveKind.Attack, 9, 0, 0, 0)),
            Technique("Wave", 10, Move(MeleeMoveKind.Maneuver, "BarabasWave", 20)));
        var warnings = new List<string>();

        var kit = MeleeKit.Compile(profile, noTaunt, warnings.Add);

        Assert.Equal(new[] { "Punch_Cmbo" }, kit.Actions.Select(t => t.Name));
        Assert.Equal(4, kit.Dropped);
        Assert.Equal("melee profile 39 THUG_Wh: dropped 4 technique(s) the class cannot perform: 'Four' (PPPP), 'Taunt' (Taunt), 'Odd' (?9), 'Wave' (BarabasWave)",
            Assert.Single(warnings));
        Assert.Equal(new[] { "Punch_Cmbo", "Taunt" }, MeleeKit.Compile(profile, CombatAnimations.Konoko(), warnings.Add).Actions.Select(t => t.Name));
        Assert.Equal(2, warnings.Count);

        var clean = new List<string>();
        Assert.Equal(0, MeleeKit.Compile(Profile(profile.Actions[0]), noTaunt, clean.Add).Dropped);
        Assert.Empty(clean);
        Assert.Null(MeleeKit.None);
    }

    [Fact]
    public void Traits_come_from_the_animations()
    {
        var moves = CombatAnimations.KonokoArmed();
        var kit = MeleeKit.Compile(Profile(
            Technique("Combo", 80, Close(), Attack("P"), Attack("PP"), Attack("PPP")),
            Technique("Unblockable", 10, Attack("K"), Attack("KK"), Attack("KKKF")),
            Technique("Running kick", 10, Run(10, 25, 5), Attack("R_K")),
            Technique("Forward punch", 10, Close(), Attack("PF")),
            Technique("Jump kick", 10, Position("JumpForward"), Attack("JF_K")),
            Technique("Low kick", 10, Close(), Attack("KD")),
            Technique("Throw", 10, Close(0, 10, 4.5f), Throw("P_Front")),
            Technique("Suplex", 10, Close(0, 10, 4.5f), Throw("P_Behind")),
            Technique("Disarm", 10, Close(0, 10, 4.5f), Throw("P_FrontDisarm")),
            Technique("Getup", 10, Attack("GETUP_KF")),
            Technique("Circle", 10, Circle(true, 0.5f, 0, 90))) with
        {
            Reactions = new[] { Technique("Roll", 80, Evade("RollForward")), Technique("Hop", 50, Evade("JumpBack")) },
        }, moves);

        TechniqueTraits Of(string name) => kit.Actions.Concat(kit.Reactions).Single(t => t.Name == name).Traits;
        const TechniqueTraits D = TechniqueTraits.Damaging | TechniqueTraits.NeedsToken;
        Assert.Equal(D, Of("Combo"));
        Assert.Equal(D, Of("Unblockable"));   // the first damaging move (K) decides; KKKF is not first
        Assert.Equal(D | TechniqueTraits.Staggers, Of("Running kick"));
        Assert.Equal(D | TechniqueTraits.BlockStuns, Of("Forward punch"));
        Assert.Equal(D | TechniqueTraits.HitsHigh | TechniqueTraits.Jumps, Of("Jump kick"));
        Assert.Equal(D | TechniqueTraits.HitsLow, Of("Low kick"));
        Assert.Equal(TechniqueTraits.Throw | TechniqueTraits.ThrowFromFront | TechniqueTraits.NeedsToken, Of("Throw"));
        Assert.Equal(TechniqueTraits.Throw | TechniqueTraits.ThrowFromBehind | TechniqueTraits.NeedsToken, Of("Suplex"));
        Assert.Equal(TechniqueTraits.Throw | TechniqueTraits.ThrowFromFront | TechniqueTraits.Disarm | TechniqueTraits.NeedsToken, Of("Disarm"));
        Assert.Equal(D | TechniqueTraits.FromFallen, Of("Getup"));
        Assert.Equal(TechniqueTraits.None, Of("Circle"));
        Assert.Equal(TechniqueTraits.Dodge, Of("Roll"));
        Assert.Equal(TechniqueTraits.Dodge | TechniqueTraits.Jumps, Of("Hop"));

        var unblockable = MeleeKit.Compile(Profile(Technique("Kfw", 10, Attack("KKKF"))), moves).Actions[0];
        Assert.Equal(D | TechniqueTraits.Unblockable, unblockable.Traits);
        Assert.Equal(("KONCOMcomb_k_k_kfw", 10), (unblockable.Moves[0].Animation!.ShortName, unblockable.MaxDamage));
        var combo = kit.Actions[0];
        Assert.Equal((10, 1), (combo.MaxDamage, combo.FirstDamagingMove));   // comb_p_p_p's 10; the first damaging move follows the position
        Assert.Equal(new[] { null, "KONCOMcomb_p", "KONCOMcomb_p_p", "KONCOMcomb_p_p_p" }, combo.Moves.Select(m => m.Animation?.ShortName));
        Assert.Equal((MeleeList.Action, 0, MeleeList.Reaction, 11), (combo.List, combo.Index, kit.Reactions[0].List, kit.Reactions[0].Index));
        var thrown = kit.Actions.Single(t => t.Name == "Throw");
        Assert.Equal((12f, 12f, 20), (thrown.ThrowDistance, thrown.Reach, thrown.MaxDamage));   // KONCOMthrow_fw_p: range 12; the target takes 20
    }

    [Fact]
    public void Reach_lead_and_first_active_frame_come_from_root_motion_and_the_attack_ring()
    {
        var kit = MeleeKit.Compile(Profile(
            Technique("Punch", 80, Close(), Attack("P")),
            Technique("Run punch", 40, Run(10, 25, 5), Attack("R_P")),
            Technique("Side", 10, Attack("PL")),
            Technique("Late", 10, Close(), Attack("P"), Attack("PP"))), WithSidePunch());

        var punch = kit.Actions[0];   // KONCOMcomb_p: 16 frames, 3.5 forward, first part at frame 8, ring 13.8 all round
        Assert.Equal((8, 13.8f, 13.8f + SparringBrain.TargetRadius), (punch.FirstActiveFrame, punch.Reach, punch.IdealRange));
        Assert.Equal(1.75f, punch.LeadDistance, 4);
        var run = kit.Actions[1];   // KONOKOrun_punch: 48 frames, 30 forward, first part at 19, ring 30
        Assert.Equal((19, 30f), (run.FirstActiveFrame, run.Reach));
        Assert.Equal(19 * 30f / 48, run.LeadDistance, 4);
        var side = kit.Actions[2];   // a punch to the left whose ring reaches 11 only from 80° to 100°
        Assert.Equal(11f, side.Reach);
        Assert.Equal(0f, side.LeadDistance);
        Assert.Equal(punch.Reach, kit.Actions[3].Reach);   // the first damaging move decides

        var ring = Enumerable.Repeat(0f, 36).ToArray();
        ring[9] = 11;
        var forward = SidePunch(T.PunchForward, ring, maxReach: 12);
        Assert.Equal(12f, MeleeKit.RingReach(forward, 0));   // the ring misses its own direction: the max reach
        Assert.Equal(11f, MeleeKit.RingReach(forward, 80));
        Assert.Equal(11f, MeleeKit.RingReach(forward, 100));
        Assert.Equal(12f, MeleeKit.RingReach(forward, 120));
        Assert.Equal((0f, 90f, 180f, 270f), (MeleeKit.DirectionDegrees(MoveDirection.Forward), MeleeKit.DirectionDegrees(MoveDirection.Left),
            MeleeKit.DirectionDegrees(MoveDirection.Back), MeleeKit.DirectionDegrees(MoveDirection.Right)));
    }

    /// <summary>Konoko's set with her left punch replaced by one whose ring reaches 11 only from 80° to 100° (max reach 11).</summary>
    private static MovementSet WithSidePunch()
    {
        var ring = Enumerable.Repeat(0f, 36).ToArray();
        ring[8] = ring[9] = ring[10] = 11;
        return new MovementSet(CombatAnimations.Konoko().Animations.Where(a => a.Type != T.PunchLeft).Append(SidePunch(T.PunchLeft, ring, 11)));
    }

    private static MoveAnimation SidePunch(T type, float[] ring, float maxReach) => new()
    {
        Name = "TRAMTESTside_punch", Type = type, FromState = S.Standing, ToState = S.Standing, Varient = AnimationVarient.Combat,
        FrameCount = 20, Velocities = new Vector2[20], Heights = Enumerable.Repeat(8f, 20).ToArray(),
        Attacks = new[] { CombatAnimations.Part(6, 9, 10, T.HitHead) }, AttackRing = ring, MaxReach = maxReach,
    };

    [Fact]
    public void Tokens_are_needed_by_damaging_techniques_and_throws_only()
    {
        var kit = MeleeKit.Compile(Profile(
            Technique("Punch", 80, Close(), Attack("P")),
            Technique("Throw", 10, Close(0, 10, 4.5f), Throw("P_Front")),
            Technique("Circle", 40, Circle(false, 0.8f, 120, 0)),
            Technique("Taunt", 1, RandomStop(85), Taunt(1.1f)),
            Technique("Retreat", 20, Retreat(1, 30, 14.5f))) with { Reactions = new[] { Technique("Roll", 80, Evade("RollForward")) } },
            CombatAnimations.Konoko());

        Assert.Equal(new[] { true, true, false, false, false }, kit.Actions.Select(t => t.Has(TechniqueTraits.NeedsToken)));
        Assert.False(kit.Reactions[0].Has(TechniqueTraits.NeedsToken));
    }

    [Fact]
    public void A_profile_for_another_class_compiles_against_the_ai_s_own_moves()
    {
        // MELE 2 was made for striker_easy_1; a Konoko-class AI with it plays Konoko's animations (and a class whose
        // animations are renamed plays those).
        var profile = Profile(Technique("Close_Punch_Cmbo", 80, Close(0, 10, 5), Attack("P"), Attack("PP"))) with
        {
            Id = 2, Name = "STRIKER_Easy", ClassName = "striker_easy_1",
        };
        var konoko = MeleeKit.Compile(profile, CombatAnimations.Konoko());
        var renamed = new MovementSet(CombatAnimations.Konoko().Animations.Select(a => a.ShortName.StartsWith("KONCOMcomb_p", StringComparison.Ordinal)
            ? Rename(a, "STR" + a.ShortName[3..]) : a));
        var striker = MeleeKit.Compile(profile, renamed);

        Assert.Equal(new[] { "KONCOMcomb_p", "KONCOMcomb_p_p" }, konoko.Actions[0].Moves.Skip(1).Select(m => m.Animation!.ShortName));
        Assert.Equal(new[] { "STRCOMcomb_p", "STRCOMcomb_p_p" }, striker.Actions[0].Moves.Skip(1).Select(m => m.Animation!.ShortName));
        Assert.Same(profile, striker.Profile);
    }

    private static MoveAnimation Rename(MoveAnimation a, string shortName) => new()
    {
        Name = "TRAM" + shortName, Type = a.Type, FromState = a.FromState, ToState = a.ToState, Varient = a.Varient, Weight = a.Weight,
        FrameCount = a.FrameCount, AtomicStart = a.AtomicStart, AtomicEnd = a.AtomicEnd, Shortcuts = a.Shortcuts, Velocities = a.Velocities,
        Heights = a.Heights, Flags = a.Flags, Attacks = a.Attacks, DirectLinks = a.DirectLinks, MaxReach = a.MaxReach, AttackRing = a.AttackRing,
    };

    [Fact]
    public void Kits_are_cached_per_profile_and_move_set()
    {
        var profile = Profile(Technique("Punch", 80, Close(), Attack("P")), Technique("Four", 50, Attack("PPPP")));
        var konoko = CombatAnimations.Konoko();
        var other = CombatAnimations.Konoko();
        var warnings = new List<string>();

        var kit = MeleeKits.For(profile, konoko, warnings.Add);

        Assert.Same(kit, MeleeKits.For(profile, konoko, warnings.Add));
        Assert.Single(warnings);   // one warning per (profile, class)
        Assert.NotSame(kit, MeleeKits.For(profile, other, warnings.Add));
        Assert.Equal(2, warnings.Count);
        var copy = profile with { Name = "THUG_Wh" };   // an equal profile from another load is its own entry
        Assert.NotSame(kit, MeleeKits.For(copy, konoko));
        Assert.Equal((1, 1), (kit.Actions.Count, kit.Dropped));
    }

    [Fact]
    public void Ai_profiles_take_the_placement_s_melee_profile_else_the_class_default()
    {
        var thug = Profile(Technique("Punch", 80, Close(), Attack("P")));
        var striker = thug with { Id = 2, Name = "STRIKER_Easy" };
        var placements = new[]
        {
            SpawnTests.Placement(2, "thug") with { MeleeId = 39, Scripts = CharacterScripts.None },
            SpawnTests.Placement(3, "none", x: 20) with { MeleeId = -1, Scripts = CharacterScripts.None },
            SpawnTests.Placement(4, "unknown", x: 40) with { MeleeId = 77, Scripts = CharacterScripts.None },
        };
        var setup = new LegacySetup("", 1050, 0, 0, CharacterTeam.Syndicate, LevelWorlds.PlayerClass, CharacterScripts.None, "", 0);
        var characters = new LevelCharacterData
        {
            PathsByName = new Dictionary<string, PatrolPath>(), PathsById = new Dictionary<int, PatrolPath>(),
            Neutrals = new Dictionary<int, NeutralBehavior>(), LegacySetups = new Dictionary<int, LegacySetup> { [1050] = setup },
            Corpses = CorpseArray.Empty, Issues = Array.Empty<LoadIssue>(),
        };
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void)\n{\nai2_spawn thug\nai2_spawn none\nai2_spawn unknown\nchr_create 1050\n}" },
            placements: new[] { LevelWorlds.Player() }.Concat(placements).ToList(), characters: characters,
            objects: LevelWorlds.Objects(flags: new[] { new FlagObject(9000, new Vector3(30, 0, -20), Vector3.Zero, 0xFF00FF00, 0, "") }),
            meleeProfiles: new Dictionary<int, MeleeProfile> { [39] = thug, [2] = striker }));
        world.Start();
        MeleeProfile? Melee(string name) => ((ScriptedBrain)world.Characters.Find(BslValue.Of(name))!.Brain).Ai.Profile.Melee;

        Assert.Same(thug, Melee("thug"));
        Assert.Null(Melee("none"));
        Assert.Null(Melee("unknown"));
        Assert.Same(striker, Melee("1050"));   // no placement: the class's default melee id (2 in OnccAi.Default)
        Assert.Equal(new[] { "melee profile 77 does not exist; no melee profile" },
            world.Log.Diagnostics.Where(d => d.Message.Contains("melee profile")).Select(d => d.Message));
    }
}
