using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.PathFollowerTests;
using P = OniNextgen.Formats.Templates.PathPointType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>R-Path's states, the body of the AI (perception decides whom it fights), the path commands (scripted-characters.md §6.1, §16; spec §7.3, §7.15).</summary>
public class ScriptedBrainTests
{
    /// <summary>Flags 4 and 5 are 100 units behind and in front of a walker standing on flag 1 (which faces +X).</summary>
    private static readonly FlagObject[] Flags =
        { Flag(1, 0, 50, facing: 90), Flag(2, 0, 120), Flag(3, 0, 2000), Flag(4, -100, 50), Flag(5, 100, 50) };

    /// <summary>The job: guard flag 1 (where the walker stands) for ever.</summary>
    private static readonly PatrolPath Job = Path("job", 5, new PathPoint(P.Guard, Flag: 1, Frames: 0));

    /// <summary>An errand: run to flag 2, then the path ends.</summary>
    private static readonly PatrolPath Errand = Path("errand", 6, Mode(PathMovementMode.Run), new PathPoint(P.MoveToFlag, Flag: 2));

    private static (LevelWorld World, ScriptCharacter Walker, ScriptedBrain Brain) Patroller(CharacterTeam team = CharacterTeam.TCTF,
        BoxCollisionWorld? collision = null, params PatrolPath[] extra)
    {
        var (world, walker, _) = World(Flags, new[] { Job, Errand }.Concat(extra).ToList(), collision: collision,
            job: CharacterJob.Patrol, patrolId: 5, team: team);
        return (world, walker, Assert.IsType<ScriptedBrain>(walker.Brain));
    }

    private static void Run(LevelWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Step();
    }

    private static void RunUntil(LevelWorld world, Func<bool> done, int limit = 3000)
    {
        for (int i = 0; i < limit && !done(); i++) world.Step();
        Assert.True(done(), $"condition not reached in {limit} ticks");
    }

    [Fact]
    public void A_created_ai_starts_its_patrol_job_and_one_without_a_job_is_idle()
    {
        var (world, walker, brain) = Patroller();
        Assert.Same(Job, brain.Job);
        Assert.Same(Job, brain.Current!.Path);
        Assert.True(brain.OnJob);
        world.Step();
        Assert.Equal("path job #0", brain.Activity);

        var (_, idle, _) = World(Flags, new[] { Job });
        var idleBrain = Assert.IsType<ScriptedBrain>(idle.Brain);
        Assert.Null(idleBrain.Job);
        Assert.Null(idleBrain.Current);
        Assert.IsType<PlayerBrain>(walker.Fighter.World.Fighters[0].Brain);   // the player keeps her own brain
    }

    [Fact]
    public void Ai2_dopath_replaces_the_state_and_a_finished_errand_returns_to_the_job()
    {
        var (world, _, brain) = Patroller();
        world.Scripts.Execute("ai2_dopath walker errand");
        Assert.Same(Errand, brain.Current!.Path);
        Assert.False(brain.OnJob);
        Assert.Same(Job, brain.Job);

        RunUntil(world, () => brain.Current?.Path == Job);
        Assert.True(brain.OnJob);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Ai2_setjobstate_makes_the_errand_the_job_and_a_finished_job_leaves_it_idle()
    {
        var (world, walker, brain) = Patroller();
        world.Scripts.Execute("ai2_dopath walker errand");
        world.Scripts.Execute("ai2_setjobstate walker");
        Assert.Same(Errand, brain.Job);
        Assert.True(brain.OnJob);

        RunUntil(world, () => brain.Current is null);
        Assert.Equal("idle", brain.Activity);
        Assert.InRange(Vector2.Distance(walker.Fighter.Ground, new Vector2(0, 120)), 0, 12);   // it stays where the path ended
    }

    [Fact]
    public void A_passive_ai_refuses_ai2_dopath_and_halts_until_released()
    {
        var (world, walker, brain) = Patroller();
        world.Scripts.Execute("ai2_passive walker 1");
        world.Scripts.Execute("ai2_dopath walker errand");
        Assert.Same(Job, brain.Current!.Path);   // refused, with a warning
        Assert.Contains(world.Log.Diagnostics, d => d.Message.Contains("walker is passive"));

        world.Scripts.Execute("ai2_passive walker 0");
        world.Scripts.Execute("ai2_dopath walker errand");
        world.Scripts.Execute("chr_neutral walker 1");   // chr_neutral and chr_freeze are ai2_passive's other names
        var at = walker.Fighter.Position;
        Run(world, 60);
        Assert.Equal(at, walker.Fighter.Position);
        Assert.Equal("passive", brain.Activity);

        world.Scripts.Execute("chr_freeze walker 0");
        Run(world, 60);
        Assert.True(walker.Fighter.Position.Z > at.Z + 5);

        world.Scripts.Execute("ai2_allpassive 1");
        Assert.True(world.AllPassive);
        world.Step();
        Assert.Equal("passive", brain.Activity);
        world.Scripts.Execute("ai2_allpassive 0");
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void It_does_not_fight_a_hostile_it_has_not_perceived()
    {
        // A Syndicate guard facing +X; Konoko stands still 100 units behind it: unseen, unheard. In front of it she is seen.
        var (world, _, brain) = Patroller(CharacterTeam.Syndicate);
        world.Scripts.Execute("chr_invincible 0 1");
        world.Scripts.Execute("chr_teleport 0 4");
        Run(world, 600);
        Assert.False(brain.Fighting);
        Assert.Equal(AiState.Job, brain.State);
        Assert.Equal(AiAwareness.Unaware, brain.Awareness);
        Assert.Null(brain.Ai.Knowledge.Top);
        Assert.Equal("path job #0", brain.Activity);

        world.Scripts.Execute("chr_teleport 0 5");
        RunUntil(world, () => brain.Fighting, AiVision.LookPeriod + 2);
        Assert.Equal("close in konoko", brain.Activity);   // 5b-3: unarmed, 100 units away: by a route
        Assert.Equal(AiAwareness.Alerted, brain.Awareness);
        Assert.Equal(ContactKind.Sight, brain.Ai.Knowledge.Top!.Kind);
    }

    [Fact]
    public void It_does_not_see_a_hostile_behind_a_shut_door_until_the_door_opens()
    {
        // The same guard and Konoko 100 units in front of it, a shut door (a solid piece) across the line between them.
        var door = new PieceKey(PieceKind.Door, 7001);
        var collision = BoxCollisionWorld.Flat().AddPiece(door, new Box(new Vector3(60, 0, -100), new Vector3(62, 60, 200)));
        var (world, _, brain) = Patroller(CharacterTeam.Syndicate, collision);
        world.Scripts.Execute("chr_invincible 0 1");
        world.Scripts.Execute("chr_teleport 0 5");
        Run(world, 300);
        Assert.False(brain.Fighting);
        Assert.Equal("path job #0", brain.Activity);

        collision.SetPiece(door, false, false);   // the door opens
        RunUntil(world, () => brain.Fighting, AiVision.LookPeriod + 2);
        Assert.Equal("close in konoko", brain.Activity);
    }

    [Fact]
    public void Ai2_makeignoreplayer_and_a_lock_in_point_keep_it_from_fighting_the_player()
    {
        var (world, _, brain) = Patroller(CharacterTeam.Syndicate);
        world.Scripts.Execute("ai2_makeignoreplayer walker 1");
        Run(world, 30);
        Assert.False(brain.Fighting);
        Assert.Equal("path job #0", brain.Activity);

        var locked = Path("locked", 7, new PathPoint(P.IgnorePlayer, Value: 1), new PathPoint(P.Guard, Flag: 1, Frames: 0));
        var (world2, _, brain2) = Patroller(CharacterTeam.Syndicate, extra: locked);
        world2.Scripts.Execute("ai2_dopath walker locked");
        Run(world2, 30);
        Assert.False(brain2.Fighting);
        Assert.True(brain2.Current!.LockedIn);
    }

    /// <summary>A Syndicate walker with Konoko (invincible) in front of it, where it sees her within a look.</summary>
    private static (LevelWorld World, ScriptCharacter Walker, ScriptedBrain Brain) FacingKonoko(params PatrolPath[] extra)
    {
        var (world, walker, brain) = Patroller(CharacterTeam.Syndicate, extra: extra);
        world.Scripts.Execute("chr_invincible 0 1");
        world.Scripts.Execute("chr_teleport 0 5");
        return (world, walker, brain);
    }

    private static readonly PatrolPath EndsLocked = Path("ends_locked", 7, new PathPoint(P.IgnorePlayer, Value: 1), new PathPoint(P.MoveAndFaceFlag, Flag: 1));

    [Fact]
    public void A_job_path_that_ends_locked_in_keeps_the_ai_locked_in_while_it_stands_idle()
    {
        // Level 1's dum_hit_flash: its job is IgnorePlayer(1) + MoveAndFaceFlag, and ai2_makeignoreplayer comes only later.
        var (world, _, brain) = FacingKonoko(EndsLocked);
        world.Scripts.Execute("ai2_dopath walker ends_locked");
        world.Scripts.Execute("ai2_setjobstate walker");
        RunUntil(world, () => brain.Current is null);
        for (int i = 0; i < 4 * AiVision.LookPeriod; i++)
        {
            world.Step();
            Assert.Equal((AiState.Job, false), (brain.State, brain.Fighting));
        }
        Assert.True(brain.LockedIn);
        Assert.Equal("idle", brain.Activity);
    }

    [Fact]
    public void Another_path_ends_a_kept_lock_in_and_so_does_a_forced_target()
    {
        var (world, _, brain) = FacingKonoko(EndsLocked, Path("free", 8, new PathPoint(P.Guard, Flag: 1, Frames: 0)));
        world.Scripts.Execute("ai2_dopath walker ends_locked");
        world.Scripts.Execute("ai2_setjobstate walker");
        RunUntil(world, () => brain.Current is null);
        Run(world, 30);
        Assert.False(brain.Fighting);
        world.Scripts.Execute("ai2_dopath walker free");
        Assert.False(brain.LockedIn);
        RunUntil(world, () => brain.Fighting, 2 * AiVision.LookPeriod + 2);

        var (world2, _, brain2) = FacingKonoko(EndsLocked);
        world2.Scripts.Execute("ai2_dopath walker ends_locked");
        world2.Scripts.Execute("ai2_setjobstate walker");
        RunUntil(world2, () => brain2.Current is null);
        Run(world2, 30);
        world2.Scripts.Execute("ai2_attack walker 0");
        RunUntil(world2, () => brain2.Fighting, 5);
    }

    [Fact]
    public void A_path_that_releases_its_lock_at_the_end_leaves_the_ai_free_to_fight()
    {
        // 43 paths of the shipped levels end so (hostage_panic_1, Pod1_Alarm_A, patrol_39 ...).
        var released = Path("released", 7, new PathPoint(P.IgnorePlayer, Value: 1), new PathPoint(P.MoveAndFaceFlag, Flag: 1), new PathPoint(P.IgnorePlayer, Value: 0));
        var (world, _, brain) = FacingKonoko(released);
        world.Scripts.Execute("ai2_dopath walker released");
        world.Scripts.Execute("ai2_setjobstate walker");
        RunUntil(world, () => brain.Fighting, 400);
        Assert.Null(brain.Current);
    }

    [Fact]
    public void An_errand_that_ends_locked_in_returns_to_a_job_that_is_not()
    {
        // R-Path: the job replaces the errand, and with it its lock (level 13's mini_strike_flee_N, level 3's Lobby_Hurt_TCL_N).
        var (world, _, brain) = FacingKonoko(EndsLocked);
        world.Scripts.Execute("ai2_dopath walker ends_locked");
        Assert.Same(EndsLocked, brain.Current!.Path);
        RunUntil(world, () => brain.Fighting, 400);
        Assert.Same(Job, brain.Current!.Path);
    }

    [Fact]
    public void Ai2_dopath_ends_a_fight_and_the_ai_walks_its_path()
    {
        // Final review I2 [L]: ai2_dopath leaves the AI's current state — combat included — for the path, keeping what it
        // knows. The training's block lesson ends so: ignore the player, then a path. Here a Syndicate walker fights Konoko
        // (in front of it, invincible); the order sends it on the errand at once, and it does not fight her again.
        var (world, walker, brain) = Patroller(CharacterTeam.Syndicate);
        world.Scripts.Execute("chr_invincible 0 1");
        world.Scripts.Execute("chr_teleport 0 5");
        RunUntil(world, () => brain.Fighting, AiVision.LookPeriod + 2);
        Run(world, 60);
        Assert.True(brain.Fighting);

        world.Scripts.Execute("ai2_makeignoreplayer walker 1");
        world.Scripts.Execute("ai2_dopath walker errand");
        Assert.Equal(AiState.Job, brain.State);
        Assert.Same(Errand, brain.Current!.Path);
        Assert.NotNull(brain.Ai.Knowledge.Find(world.Player!));   // it still knows her
        var at = walker.Fighter.Ground;
        for (int i = 0; i < 120; i++)
        {
            world.Step();
            Assert.False(brain.Fighting);
            Assert.Null(brain.Melee.Target);
        }
        Assert.True(walker.Fighter.Ground.Y > at.Y + 30, $"{at} → {walker.Fighter.Ground} ({brain.Activity})");   // run towards flag 2
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Ai2_attack_forces_a_target_until_it_dies()
    {
        // The TCTF walker and a friendly Konoko-team "pal" 1000 units away: no fight, until ai2_attack forces one (a
        // forced contact: whatever the team and distance).
        var pal = SpawnTests.Placement(3, "pal", x: 1000, team: CharacterTeam.Konoko);
        var walker = SpawnTests.Placement(2, "walker", team: CharacterTeam.TCTF);
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void)\n{\nai2_spawn walker\nai2_spawn pal\n}" },
            placements: new[] { LevelWorlds.Player(), walker, pal }));
        world.Start();
        var brain = Assert.IsType<ScriptedBrain>(world.Characters.Find(BslValue.Of("walker"))!.Brain);
        world.Step();
        Assert.False(brain.Fighting);

        world.Scripts.Execute("ai2_attack walker pal");
        world.Step();
        Assert.Equal("close in pal", brain.Activity);   // 5b-3: hand to hand, 1000 units away: by a route

        world.Scripts.Execute("chr_set_health pal 0");
        world.Step();
        Assert.Null(brain.ForcedTarget);
        Assert.Equal("check body", brain.Activity);   // Task 11: a forced contact; a dead one is looked at, then the job
        world.Scripts.Execute("ai2_attack walker nobody");
        Assert.Equal(1, world.Log.MissingObjects["character nobody"]);
    }

    [Fact]
    public void Two_ais_of_hostile_teams_fight_once_they_see_each_other()
    {
        // TCTF against Syndicate far from Konoko, both facing +X: the cop sees the thug 40 units ahead and attacks; the
        // thug, its back to the cop, fights back once hit (the training's demo fight). 5b-3: both fight with a MELE
        // profile (a punch combo; without one an AI only faces its target).
        var cop = SpawnTests.Placement(2, "cop", x: 1000, team: CharacterTeam.TCTF) with { MeleeId = 39 };
        var thug = SpawnTests.Placement(3, "thug", x: 1040, team: CharacterTeam.Syndicate) with { MeleeId = 39 };
        var profile = MeleeSamples.Profile(MeleeSamples.Technique("Punch_Cmbo", 80, MeleeSamples.Close(), MeleeSamples.Attack("P"),
            MeleeSamples.Attack("PP"), MeleeSamples.Attack("PPP"), MeleeSamples.Pause(0.7f)));
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void)\n{\nai2_spawn cop\nai2_spawn thug\n}" },
            placements: new[] { LevelWorlds.Player(), cop, thug }, meleeProfiles: new Dictionary<int, MeleeProfile> { [39] = profile }));
        world.Start();
        var copBrain = (ScriptedBrain)world.Characters.Find(BslValue.Of("cop"))!.Brain;
        var thugBrain = (ScriptedBrain)world.Characters.Find(BslValue.Of("thug"))!.Brain;
        RunUntil(world, () => copBrain.Fighting, AiVision.LookPeriod + 2);
        Assert.StartsWith("fight thug · ", copBrain.Activity);
        Assert.False(thugBrain.Fighting);
        RunUntil(world, () => thugBrain.Fighting, 600);
        Assert.True(thugBrain.Ai.Knowledge.Find(world.Characters.Find(BslValue.Of("cop"))!.Fighter)!.HurtUs);
        int health = world.Characters.All.Where(c => c.Index > 0).Sum(c => c.Fighter.Health);
        Run(world, 900);
        Assert.True(world.Characters.All.Where(c => c.Index > 0).Sum(c => c.Fighter.Health) < health);   // more blows landed
    }

    [Fact]
    public void A_revived_character_starts_its_job_again()
    {
        var (world, walker, brain) = Patroller();
        world.Scripts.Execute("ai2_dopath walker errand");
        world.Scripts.Execute("chr_death_lock walker 1");
        world.Scripts.Execute("chr_set_health walker 0");
        Run(world, 10);
        Assert.Same(Errand, brain.Current!.Path);

        world.Scripts.Execute("chr_set_health walker 50");
        Assert.True(walker.Fighter.Alive);
        world.Step();
        Assert.Same(Job, brain.Current!.Path);
        Assert.True(brain.OnJob);
    }

    [Fact]
    public void Ai2_setmovementmode_sets_the_mode_and_an_unknown_mode_is_an_error()
    {
        var (world, _, brain) = Patroller();
        world.Scripts.Execute("ai2_setmovementmode walker creep");
        Assert.Equal(PathMovementMode.Creep, brain.Mode);
        Assert.Equal(PathMovementMode.Creep, brain.Current!.Mode);
        world.Scripts.Execute("ai2_dopath walker errand");
        Assert.Equal(PathMovementMode.Creep, brain.Current!.Mode);   // a new path starts in the character's mode
        world.Step();
        Assert.Equal(PathMovementMode.Run, brain.Mode);   // until a mode point changes it

        world.Scripts.Execute("ai2_setmovementmode walker sideways");
        Assert.Equal(1, world.Log.Errors);
        world.Scripts.Execute("ai2_setmovementmode 0 run");   // the player has no scripted brain: nothing happens
        Assert.Equal(1, world.Log.Errors);
    }

    [Fact]
    public void A_missing_path_is_a_missing_object_and_a_blocked_leg_is_logged_as_unstick()
    {
        var wall = BoxCollisionWorld.Flat().Add(new Vector3(-200, 0, 80), new Vector3(200, 40, 85));
        var (world, _, brain) = Patroller(collision: wall);
        var lines = new List<string>();
        world.Log.Output = lines.Add;
        world.Scripts.Execute("ai2_dopath walker nowhere");
        Assert.Equal(1, world.Log.MissingObjects["path nowhere"]);

        world.Scripts.Execute("ai2_dopath walker errand");
        RunUntil(world, () => brain.OnJob);
        Assert.Equal(new[] { "unstick walker errand #1" }, world.Brains.Unsticks);
        Assert.Contains("unstick walker errand #1", lines);
    }

    // ---- 5b-3: the combat body (ruling "Combat body"; ai.md §4.1, §4.2) ----

    [Fact]
    public void An_unarmed_guard_in_combat_fights_with_its_melee_profile()
    {
        var (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 20));
        Assert.Same(AiFights.Brawl, brain.Melee.Kit!.Profile);
        var activities = new HashSet<string>();
        bool attacked = false, held = false;
        int hits = 0;
        for (int i = 0; i < 600; i++)
        {
            world.Step();
            activities.Add(brain.Activity);
            attacked |= guard.Controller.Animation.Type is AnimationType.Punch or AnimationType.Punch2 or AnimationType.Punch3 or AnimationType.Kick;
            held |= world.Combat.MeleeTokens.Holds(guard);
            hits += world.Combat.Hits.Count(h => h.Attacker == guard);
        }
        Assert.Contains(activities, a => a.StartsWith("fight konoko · Punch_Cmbo #", StringComparison.Ordinal));
        Assert.Contains(activities, a => a.StartsWith("fight konoko · Kick #", StringComparison.Ordinal));
        Assert.True(attacked && held && hits > 0, $"attacked {attacked}, token {held}, {hits} hits");
        Assert.True(brain.HandToHand && brain.Ai.InMelee);
        Assert.Same(world.Player, world.Combat.MeleeTokens.TargetOf(guard));
    }

    [Fact]
    public void Beyond_40_units_or_out_of_sight_it_closes_in_by_route()
    {
        var (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 100));
        world.Step();
        Assert.Equal("close in konoko", brain.Activity);
        Assert.Equal(ScriptedBrain.PursuitPath, brain.Errand!.Path.Name);
        Assert.Null(world.Combat.MeleeTokens.TargetOf(guard));   // not in her fight while it runs there
        RunUntil(world, () => brain.Activity.StartsWith("fight konoko · ", StringComparison.Ordinal), 300);
        float distance = Vector2.Distance(guard.Ground, world.Player!.Ground);
        Assert.InRange(distance, 30, MeleeSwitch.RouteBeyond);
        Assert.Null(brain.Errand);
        Assert.Same(world.Player, world.Combat.MeleeTokens.TargetOf(guard));

        // 30 units away behind a wall: no clear line, so by a route.
        var wall = BoxCollisionWorld.Flat().Add(new Vector3(-50, 0, 14), new Vector3(50, 60, 16));
        (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 30), wall);
        world.Step();
        Assert.Equal("close in konoko", brain.Activity);

        // No route at all (two rooms with an impassable seam between and no connection, 70 units apart; no wall to the
        // eye): one path error, then it fights from where it is for RouteRetryTicks — it walks in up to the seam, where
        // the ground stops it, now within 40 units and in sight, so it does not try a route again.
        var rows = Enumerable.Range(0, 30).Select(r => r == 15 ? new string('=', 21) : new string('.', 21)).ToArray();
        (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 70), navigation: NavWorlds.FromMap(4, new Vector2(-40, -40), rows));
        world.Step();
        Assert.Equal("close in konoko", brain.Activity);
        RunUntil(world, () => world.Brains.PathErrors.Count > 0, 30);
        Assert.Equal(new[] { "nopath guard pursuit #1" }, world.Brains.PathErrors);
        world.Step();
        Assert.StartsWith("fight konoko · ", brain.Activity);
        Run(world, 600);
        Assert.Single(world.Brains.PathErrors);
        Assert.Equal("fight konoko · no technique", brain.Activity);
        Assert.InRange(Vector2.Distance(guard.Ground, world.Player!.Ground), 25, 35);   // one per try, about every 60 ticks
    }

    [Fact]
    public void Target_death_or_passivity_mid_technique_aborts_releases_the_guard_and_the_token()
    {
        // Review Focus 1. Mid-technique (a damaging one, its token held): ai2_passive, ai2_allpassive, the target's death.
        var (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 20));
        var tokens = world.Combat.MeleeTokens;
        bool MidTechnique() => brain.Melee.Current?.Has(TechniqueTraits.NeedsToken) == true && tokens.Holds(guard);
        void AssertLeft(string activity)
        {
            Assert.Null(brain.Melee.Current);
            Assert.False(tokens.Holds(guard));
            Assert.Null(tokens.TargetOf(guard));
            Assert.False(brain.Melee.Blocking);
            Assert.False(guard.Intent.Guard);
            Assert.Equal(activity, brain.Activity);
        }
        foreach (var (on, off) in new[] { ("ai2_passive guard 1", "ai2_passive guard 0"), ("ai2_allpassive 1", "ai2_allpassive 0") })
        {
            RunUntil(world, MidTechnique, 600);
            world.Scripts.Execute(on);
            world.Step();
            AssertLeft("passive");
            Assert.False(brain.Melee.BlockRoll(guard, world.Player!));   // a passive AI never blocks by roll
            world.Scripts.Execute(off);
        }

        world.Scripts.Execute("ai2_attack guard pal");
        var pal = world.Characters.Find(BslValue.Of("pal"))!.Fighter;
        RunUntil(world, () => MidTechnique() && tokens.TargetOf(guard) == pal, 900);
        var technique = brain.Melee.Current!;
        world.Scripts.Execute("chr_set_health pal 0");
        Run(world, 2);
        // Her fight ended with her (its token with it); the guard, which still knows Konoko for certain, takes her on
        // with a fresh choice.
        Assert.Equal(0, tokens.Attackers(pal));
        Assert.NotSame(technique, brain.Melee.Current);
        Assert.Same(world.Player, brain.Ai.CombatTarget);
        Assert.Same(world.Player, tokens.TargetOf(guard));
    }

    [Fact]
    public void A_new_forced_target_restarts_the_technique_choice()
    {
        var (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 20));
        RunUntil(world, () => brain.Melee.Current?.Has(TechniqueTraits.NeedsToken) == true, 600);
        var technique = brain.Melee.Current!;
        world.Scripts.Execute("ai2_attack guard pal");
        world.Step();
        var pal = world.Characters.Find(BslValue.Of("pal"))!.Fighter;
        Assert.NotSame(technique, brain.Melee.Current);
        Assert.True(brain.Melee.Memory.UsableAt(technique.Index) >= world.Combat.Tick + MeleeChooser.AbortShunTicks - 1);   // aborted
        Assert.Same(pal, world.Combat.MeleeTokens.TargetOf(guard));
        Assert.Equal(0, world.Combat.MeleeTokens.Attackers(world.Player!));
        Assert.StartsWith("fight pal · ", brain.Activity);
    }

    [Fact]
    public void An_unarmed_ai_without_a_melee_profile_faces_its_target_and_never_blocks()
    {
        // Review Focus 5: melee id −1. It turns to her, keeps its ground, and her jabs at its front all land.
        var (world, guard, brain) = AiFights.Brawler(null, new Vector3(0, 0, 20));
        Assert.Null(brain.Melee.Kit);
        var at = guard.Position;
        Run(world, 120);
        Assert.Equal("fight konoko · no technique", brain.Activity);
        Assert.True(Vector3.Distance(at, guard.Position) < 1, $"moved to {guard.Position}");
        Assert.True(guard.BearingTo(world.Player!) < 0.1f);
        var outcomes = new List<HitOutcome>();
        for (int i = 0; i < 5; i++)
        {
            AiFights.Jab(world, guard);
            for (int t = 0; t < 40; t++)
            {
                world.Step();
                outcomes.AddRange(world.Combat.Hits.Where(h => h.Victim == guard).Select(h => h.Outcome));
            }
        }
        Assert.NotEmpty(outcomes);
        Assert.All(outcomes, o => Assert.Equal(HitOutcome.Hit, o));
    }

    [Fact]
    public void An_armed_guard_shoots_and_switches_to_melee_when_punched_inside_the_weapon_minimum()
    {
        // Ruling "The melee switch as the original asks it": CMBT 0 (melee if punched) with a gun whose minimum is 12 units
        // (MinShootingDistance 24; Konoko's synthetic bodies push apart to about 7 units, so a pistol's 6 is never reached).
        // Punched, with her 20 units away: it keeps shooting. Punched and she is 8 units away: hand to hand until the
        // 240 ticks are over.
        var combat = CombatProfile.BuiltIn with { MeleeOverride = MeleeOverride.IfPunched };
        var gun = WeaponClasses.Make("pistol", 10, WeaponFlags.Automatic,
            new[] { WeaponClasses.Slot("pistol_e01", 3.37f, usedAmmo: 1, shotDelay: 12, triggeredBy: 0) }, mode: WeaponClasses.Mode(minDistance: 24));
        var (world, guard, brain) = AiFights.Gunman(combat, new Vector3(0, 0, 100), gun);
        AiFights.Run(world, 120);
        Assert.Equal("fight konoko", brain.Activity);
        Assert.Equal(CombatMode.Shoot, brain.FightMode);
        Assert.True(guard.Weapon!.ShotsFired > 0);
        Assert.True(Punch(world, guard, 8), "a jab from 8 units should land");
        var her = world.Player!;
        her.Controller.Teleport(guard.Position + new Vector3(guard.Forward.X, 0, guard.Forward.Y) * 20);
        AiFights.Run(world, AiBrain.CombatCheckPeriod + 1);
        Assert.True(brain.Ai.SincePunched < MeleeSwitch.PunchedTicks);
        Assert.False(brain.HandToHand);
        Assert.Equal("fight konoko", brain.Activity);
        her.Controller.Teleport(guard.Position + new Vector3(guard.Forward.X, 0, guard.Forward.Y) * 8);
        AiFights.Run(world, AiBrain.CombatCheckPeriod + 1);
        Assert.True(brain.HandToHand, $"{Vector2.Distance(guard.Ground, her.Ground):F1} units, {brain.FightMode}");
        Assert.Equal(CombatMode.Melee, brain.FightMode);
        // She stays 8 units in front of it (its own blows would knock her beyond the minimum, where it shoots again).
        AiFights.RunUntil(world, () =>
        {
            her.Controller.Teleport(guard.Position + new Vector3(guard.Forward.X, 0, guard.Forward.Y) * 8);
            return !brain.HandToHand;
        }, MeleeSwitch.PunchedTicks + 2 * AiBrain.CombatCheckPeriod);
        Assert.InRange(brain.Ai.SincePunched, MeleeSwitch.PunchedTicks, MeleeSwitch.PunchedTicks + AiBrain.CombatCheckPeriod);
    }

    /// <summary>Konoko jabs the guard from <paramref name="distance"/> units until one lands (six tries); true when it did.</summary>
    private static bool Punch(LevelWorld world, Fighter guard, float distance)
    {
        for (int i = 0; i < 6; i++)
        {
            AiFights.Jab(world, guard, distance);
            for (int t = 0; t < 40; t++)
            {
                world.Step();
                if (world.Combat.Hits.Any(h => h.Attacker == world.Player && h.Victim == guard && h.Damage > 0)) return true;
            }
        }
        return false;
    }

    [Fact]
    public void A_charging_guard_runs_in_firing_and_holds_between_20_and_80_units()
    {
        var (world, guard, brain) = AiFights.Gunman(CombatChoiceTests.Pursuit, new Vector3(0, 0, 300));
        world.Step();
        Assert.Equal(CombatRange.LongRange, brain.Band);
        Assert.Equal(CombatMode.Charge, brain.FightMode);
        bool fired = false, charged = false;
        AiFights.RunUntil(world, () =>
        {
            fired |= guard.Intent.Fire && brain.Activity == "charge konoko";
            charged |= brain.Activity == "charge konoko";
            return brain.Activity == "fight konoko";
        }, 900);
        Assert.True(charged && fired, $"charged {charged}, fired while charging {fired}");
        float d = Vector2.Distance(guard.Ground, world.Player!.Ground);
        Assert.InRange(d, GunAi.ChargeMin - 3, GunAi.ChargeMax + 3);
        Assert.InRange(brain.Gun.ChargeStop, GunAi.ChargeMin, GunAi.ChargeMax);
    }

    [Fact]
    public void A_staring_guard_faces_its_target_and_never_fires()
    {
        var stare = CombatChoiceTests.Profile(CombatBehavior.Stare, CombatBehavior.Stare, CombatBehavior.Stare, CombatBehavior.Stare, CombatBehavior.Stare);
        var (world, guard, brain) = AiFights.Gunman(stare, new Vector3(0, 0, 100));
        AiFights.Run(world, 300);
        Assert.Equal("stare konoko", brain.Activity);
        Assert.Equal(0, guard.Weapon!.ShotsFired);
        Assert.True(guard.BearingTo(world.Player!) < 0.1f);
    }

    [Fact]
    public void Passivity_or_a_new_target_mid_burst_releases_the_trigger()
    {
        // Review Focus 1: an SMG burst; ai2_passive the next tick: no trigger; released, it shoots again; a new forced
        // target (the pal, made hostile) mid-burst starts a new shot group (the old burst is not carried over).
        var (world, guard, brain) = AiFights.Gunman(CombatProfile.BuiltIn, new Vector3(0, 0, 100), WeaponClasses.Smg());
        AiFights.RunUntil(world, () => guard.Intent.Fire, 300);
        world.Scripts.Execute("ai2_passive guard 1");
        world.Step();
        Assert.False(guard.Intent.Fire);
        Assert.Equal("passive", brain.Activity);
        world.Scripts.Execute("ai2_passive guard 0");
        AiFights.RunUntil(world, () => guard.Intent.Fire, 300);
        world.Scripts.Execute("ai2_attack guard pal");   // the pal is on Konoko's team: hostile to the guard
        world.Step();
        Assert.Equal("pal", world.NameOf(brain.Ai.CombatTarget!));
        Assert.NotEqual(world.Player!.Id, brain.Gun.GroupTargetId);   // the burst at her ended with the change
        Assert.True(!guard.Intent.Fire || guard.Intent.Target != world.Player);   // no shot at her after the change
    }

    [Fact]
    public void A_charge_without_a_route_holds_fires_and_tries_again_without_spamming()
    {
        // Review Focus 4: two rooms with an impassable seam, the guard 110 units from her (beyond any charge stop).
        var rows = Enumerable.Range(0, 40).Select(r => r == 15 ? new string('=', 21) : new string('.', 21)).ToArray();
        var (world, guard, brain) = AiFights.Gunman(CombatChoiceTests.Pursuit, new Vector3(0, 0, 110),
            navigation: NavWorlds.FromMap(4, new Vector2(-40, -40), rows));
        AiFights.Run(world, 200);
        Assert.Equal(CombatMode.Charge, brain.FightMode);
        Assert.True(guard.Weapon!.ShotsFired > 0);
        Assert.InRange(world.Brains.PathErrors.Count, 2, 200 / ScriptedBrain.RouteRetryTicks + 1);
    }

    [Fact]
    public void A_guard_knocked_down_gets_up_into_the_no_gun_chain_and_a_burst_ends_when_it_goes_hand_to_hand()
    {
        var stare = CombatChoiceTests.Profile(CombatBehavior.Stare, CombatBehavior.Stare, CombatBehavior.Stare, CombatBehavior.Stare, CombatBehavior.Stare);
        var (world, guard, brain) = AiFights.Gunman(stare, new Vector3(0, 0, 100));
        AiFights.Run(world, 10);
        guard.Controller.TryStart(AnimationType.KnockdownHead, force: true);
        AiFights.RunUntil(world, () => Reactions.StanceOf(guard.Controller) == Stance.Fallen, 120);
        AiFights.RunUntil(world, () => Reactions.StanceOf(guard.Controller) != Stance.Fallen, 900);
        AiFights.Run(world, AiBrain.CombatCheckPeriod);
        Assert.False(MeleeSwitch.UsableGun(guard));         // a knockdown drops the gun: the no-gun chain at the next check
        Assert.Equal(CombatMode.NoGun, brain.FightMode);

        // CMBT with Melee at short range: an SMG burst at her from the medium band, then she is at short range.
        var (w2, g2, b2) = AiFights.Gunman(CombatChoiceTests.AlarmGuard, new Vector3(0, 0, 100), WeaponClasses.Smg());
        AiFights.RunUntil(w2, () => g2.Intent.Fire, 300);
        w2.Player!.Controller.Teleport(g2.Position + new Vector3(g2.Forward.X, 0, g2.Forward.Y) * 20);
        AiFights.RunUntil(w2, () => b2.FightMode == CombatMode.Melee, 2 * AiBrain.CombatCheckPeriod);
        w2.Step();
        Assert.Equal(-1, b2.Gun.GroupTargetId);
    }

    [Fact]
    public void A_dead_target_is_made_sure_of_with_shots()
    {
        // ai.md §4.1 [L]: the original kept shooting the body for DeadMakeSureDelay (90); 5b-3 only aimed.
        var (world, guard, brain) = AiFights.Gunman(CombatProfile.BuiltIn, new Vector3(30, 0, 60));
        world.Scripts.Execute("ai2_attack guard pal");
        // Konoko out of its mind, so the pal's death leaves no other enemy to turn to.
        world.Scripts.Execute("ai2_makeignoreplayer guard 1");
        world.Scripts.Execute("ai2_forget guard 0");
        AiFights.RunUntil(world, () => guard.Weapon!.ShotsFired > 0, 300);
        world.Scripts.Execute("chr_set_health pal 0");
        int before = -1;
        AiFights.RunUntil(world, () =>
        {
            if (brain.Activity == "make sure pal" && before < 0) before = guard.Weapon!.ShotsFired;
            return before >= 0 && guard.Weapon!.ShotsFired > before;
        }, OnccAi.Default.DeadMakeSureDelay + 30);
        Assert.True(before >= 0, "it should make sure of the body");
    }

    [Fact]
    public void The_make_sure_shots_keep_the_class_delays_between_pulls()
    {
        // One shot group at the body, not restarted every tick: a 30–45 tick wait between pulls holds, so at most
        // 90 / 30 + 1 pulls in the make-sure's 90 ticks.
        var slow = new FighterSetup
        {
            Name = "konoko", Moves = CombatDriver.KonokoArmed.Moves, Shape = StickHitShape.Instance,
            Shooter = ShooterStats.Default with { WeaponSkills = Enumerable.Repeat(GunAiTests.Striker, Oncc.WeaponSkillCount).ToArray() },
        };
        var (world, guard, brain) = AiFights.Gunman(CombatProfile.BuiltIn, new Vector3(30, 0, 60), setup: slow);
        world.Scripts.Execute("ai2_attack guard pal");
        world.Scripts.Execute("ai2_makeignoreplayer guard 1");
        world.Scripts.Execute("ai2_forget guard 0");
        AiFights.RunUntil(world, () => guard.Weapon!.ShotsFired > 0, 300);
        world.Scripts.Execute("chr_set_health pal 0");
        AiFights.RunUntil(world, () => brain.Activity == "make sure pal", 30);
        int pulls = brain.Gun.Pulls;
        AiFights.RunUntil(world, () => brain.Activity != "make sure pal", OnccAi.Default.DeadMakeSureDelay + 5);
        Assert.InRange(brain.Gun.Pulls - pulls, 1, OnccAi.Default.DeadMakeSureDelay / GunAiTests.Striker.MinShotDelay + 1);
    }

    /// <summary>
    /// A pistol lying on the floor before the fight: the guard is passive until it has landed, since the one roll and
    /// search of its combat would otherwise come while the gun still falls.
    /// </summary>
    private static WorldItem Lying(LevelWorld world, Vector3 at, int magazine = 10)
    {
        world.Scripts.Execute("ai2_passive guard 1");
        var item = world.Combat.AddItem(new Weapon(WeaponClasses.Pistol(), magazine), at);
        AiFights.RunUntil(world, () => item.Landed, 120);
        world.Scripts.Execute("ai2_passive guard 0");
        return item;
    }

    /// <summary>Konoko's armed set with the class AI's GoForGunChance and RunPickupChance set.</summary>
    private static FighterSetup Chances(int goForGun, int runPickup = 0) =>
        CombatDriver.KonokoArmed with { Ai = OnccAi.Default with { GoForGunChance = goForGun, RunPickupChance = runPickup } };

    /// <summary>Never punched into melee; medium range 200 (the guard 100 units away is in the medium band).</summary>
    private static readonly CombatProfile NoSwitch = CombatProfile.BuiltIn with { MeleeOverride = MeleeOverride.None };

    [Fact]
    public void An_unarmed_guard_that_wins_its_roll_runs_for_a_gun_picks_it_up_and_shoots()
    {
        var (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 100), combat: NoSwitch,
            setup: Chances(100), particles: WeaponClasses.Library());
        var gun = Lying(world, new Vector3(40, 2, 100));
        AiFights.Run(world, 10);
        Assert.StartsWith("get gun pistol#", brain.Activity);
        Assert.Same(guard, world.Brains.GunClaims[gun]);
        AiFights.RunUntil(world, () => guard.Armed, 600);
        Assert.True(gun.Gone);
        AiFights.Run(world, AiBrain.CombatCheckPeriod);   // the next check sees a usable gun and ends the run
        Assert.Empty(world.Brains.GunClaims);
        AiFights.RunUntil(world, () => guard.Weapon!.ShotsFired > 0, 300);
        Assert.Equal("fight konoko", brain.Activity);
    }

    [Fact]
    public void A_guard_that_loses_its_roll_fights_hand_to_hand_and_does_not_roll_again_this_combat()
    {
        var (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 100), combat: NoSwitch,
            setup: Chances(0), particles: WeaponClasses.Library());
        Lying(world, new Vector3(40, 2, 100));
        AiFights.Run(world, 300);
        Assert.False(brain.Search.Rolled!.Value);
        Assert.False(guard.Armed);
        Assert.Matches("^(close in|fight) konoko", brain.Activity);
    }

    [Fact]
    public void A_vanished_gun_ends_the_run_and_a_claimed_gun_is_not_chased()
    {
        var (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 100), combat: NoSwitch,
            setup: Chances(100), particles: WeaponClasses.Library());
        var gun = Lying(world, new Vector3(60, 2, 100));
        AiFights.Run(world, 10);
        Assert.Same(gun, brain.Search.Item);
        world.Combat.RemoveItem(gun);                      // Konoko took it, or it faded
        AiFights.Run(world, AiBrain.CombatCheckPeriod + 1);
        Assert.Null(brain.Search.Item);
        Assert.Empty(world.Brains.GunClaims);
        Assert.Matches("^(close in|fight) konoko", brain.Activity);
        // A gun claimed by someone else is not chased: the search finds nothing.
        var other = world.Combat.AddItem(new Weapon(WeaponClasses.Pistol(), 10), new Vector3(60, 2, 100));
        world.Brains.Claim(other, world.Player!);
        Assert.Null(GunSearch.Find(world.Combat, guard, null, i => world.Brains.GunClaims.ContainsKey(i)));
    }

    [Fact]
    public void An_empty_gun_without_spares_and_an_unreachable_gun_fall_back_to_the_no_gun_behaviour()
    {
        // Empty pistol, no spares, a gun 300 units away: it rolls (100), finds nothing within 200, fights hand to hand;
        // its out-of-ammo script runs once.
        var (world, guard, brain) = AiFights.Gunman(NoSwitch, new Vector3(0, 0, 100), infinite: false,
            script: "func void out_of_ammo(string ai_name)\n{\ndprint(ai_name)\n}",
            scripts: CharacterScripts.None with { OutOfAmmo = "out_of_ammo" }, setup: Chances(100));
        guard.Arm(new Weapon(WeaponClasses.Pistol(), 0));
        Lying(world, new Vector3(300, 2, 100));
        int scripts = 0;
        world.DebugPrinted += _ => scripts++;
        AiFights.Run(world, 120);
        Assert.True(brain.Search.Rolled!.Value);
        Assert.Null(brain.Search.Item);
        Assert.Matches("^(close in|fight) konoko", brain.Activity);
        Assert.Equal(1, scripts);
        AiFights.Run(world, 300);
        Assert.Equal(1, scripts);
    }

    [Fact]
    public void A_retreating_ai_runs_away_until_beyond_its_medium_range_and_fights_when_cornered()
    {
        var civilian = CombatChoiceTests.Profile(CombatBehavior.Stare, CombatBehavior.Stare, CombatBehavior.Stare,
            CombatBehavior.Stare, CombatBehavior.Stare, noGun: NoGunBehavior.Retreat);
        var (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 30), combat: civilian,
            setup: Chances(0), particles: WeaponClasses.Library());
        AiFights.Run(world, 10);
        Assert.Equal("retreat konoko", brain.Activity);
        AiFights.RunUntil(world, () => Vector2.Distance(guard.Ground, world.Player!.Ground) >= 120, 900);
        // It ran with its back to her and lost sight of her for a while: it turns, sees her again and stands staring.
        AiFights.RunUntil(world, () => brain.Activity == "stare konoko", 400);
        // Walled in on three sides behind it: no walkable leg, so it fights her.
        var box = BoxCollisionWorld.Flat()
            .Add(new Vector3(-20, 0, 40), new Vector3(20, 60, 42))
            .Add(new Vector3(-20, 0, 10), new Vector3(-18, 60, 42))
            .Add(new Vector3(18, 0, 10), new Vector3(20, 60, 42));
        (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 30), box, civilian,
            Chances(0), WeaponClasses.Library());
        AiFights.Run(world, 10);
        Assert.Null(ScriptedBrain.RetreatGoal(new MeleeGround(world.Combat.Level, null), guard, world.Player!));
        Assert.StartsWith("fight konoko", brain.Activity);
    }

    [Fact]
    public void An_ai_with_an_empty_gun_swaps_it_for_the_gun_it_runs_to()
    {
        // The pickup is pressed with the empty gun still in hand (R-Pickup's swap); it does not stand at the gun doing nothing.
        var (world, guard, brain) = AiFights.Gunman(NoSwitch, new Vector3(0, 0, 100), infinite: false, setup: Chances(100));
        guard.Arm(new Weapon(WeaponClasses.Pistol(), 0));
        var gun = Lying(world, new Vector3(40, 2, 100));
        AiFights.RunUntil(world, () => gun.Gone, 600);
        AiFights.RunUntil(world, () => brain.FightMode == CombatMode.Shoot, 2 * AiBrain.CombatCheckPeriod);
        Assert.False(guard.Weapon!.Empty);
    }

    [Fact]
    public void Knocked_down_on_its_run_for_a_gun_it_gets_up_and_runs_on()
    {
        var (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 100), combat: NoSwitch,
            setup: Chances(100), particles: WeaponClasses.Library());
        var gun = Lying(world, new Vector3(60, 2, 100));
        world.Step();   // the roll and the claim
        Assert.NotNull(brain.Search.Item);
        // The synthetic set has no knockdown from a run: it stops (driven idle for a moment), then goes down.
        guard.Driver = IdleBrain.Instance;
        AiFights.Run(world, 60);
        guard.Driver = null;
        guard.Controller.TryStart(AnimationType.KnockdownHead, force: true);
        AiFights.RunUntil(world, () => Reactions.StanceOf(guard.Controller) == Stance.Fallen, 120);
        AiFights.RunUntil(world, () => gun.Gone, GunSearch.GiveUpTicks);
    }

    [Fact]
    public void A_target_that_turns_friendly_is_dropped_and_the_trigger_released_the_same_tick()
    {
        // Review I2 (Review Focus 1): chr_changeteam mid-burst, not a forced target.
        var (world, guard, brain) = AiFights.Gunman(CombatProfile.BuiltIn, new Vector3(0, 0, 100), WeaponClasses.Smg(), forced: false);
        AiFights.RunUntil(world, () => guard.Intent.Fire, 300);
        world.Scripts.Execute("chr_changeteam 0 Syndicate");
        world.Step();
        Assert.False(guard.Intent.Fire);
        Assert.NotSame(world.Player, brain.Ai.CombatTarget);
        Assert.Null(brain.Ai.Knowledge.Find(world.Player!));
        // It may go on to the pal, still hostile; never again at her.
        for (int i = 0; i < 120; i++)
        {
            world.Step();
            Assert.False(guard.Intent.Fire && guard.Intent.Target == world.Player);
        }
    }

    [Fact]
    public void A_forced_target_or_a_neutral_attacker_stays_the_target_though_not_hostile()
    {
        // ai2_attack is the script's order, whatever the teams.
        var (world, _, brain) = AiFights.Gunman(CombatProfile.BuiltIn, new Vector3(0, 0, 100));
        world.Step();
        world.Scripts.Execute("chr_changeteam 0 Syndicate");
        AiFights.Run(world, 10);
        Assert.Same(world.Player, brain.Ai.CombatTarget);
        // One it may not count as hostile that hurt it (not friendly: AiSystem's Hurts): it fights back.
        (world, var guard, brain) = AiFights.Gunman(CombatProfile.BuiltIn, new Vector3(0, 0, 100), forced: false);
        world.Scripts.Execute("chr_changeteam guard TCTF");
        world.Scripts.Execute("chr_changeteam 0 Neutral");
        Assert.False(Teams.Hostile(guard.Team, world.Player!.Team) || Teams.Hostile(world.Player.Team, guard.Team));
        brain.Ai.Hurt(world.Player, melee: true);
        AiFights.Run(world, 10);
        Assert.Same(world.Player, brain.Ai.CombatTarget);
    }

    [Fact]
    public void A_pistol_guard_punched_at_contact_fights_hand_to_hand_and_one_punched_from_farther_keeps_shooting()
    {
        // Ruling "tooClose uses contact distance" (review I3): bodies stop at 7 units (3.5 + 3.5), outside a pistol's minimum of
        // 6. Measured: a jab from up to 8 leaves them at most 7.7 apart at the next check; a jab from 11 lands at 10.6.
        var combat = CombatProfile.BuiltIn with { MeleeOverride = MeleeOverride.IfPunched };
        var (world, guard, brain) = AiFights.Gunman(combat, new Vector3(0, 0, 100));
        AiFights.Run(world, 30);
        Assert.True(Punch(world, guard, 8), "a jab from 8 units should land");
        AiFights.Run(world, AiBrain.CombatCheckPeriod + 1);
        Assert.Equal(CombatMode.Melee, brain.FightMode);
        Assert.True(brain.HandToHand);

        (world, guard, brain) = AiFights.Gunman(combat, new Vector3(0, 0, 100));
        AiFights.Run(world, 30);
        Assert.True(Punch(world, guard, 11), "a jab from 11 units should land");
        AiFights.Run(world, AiBrain.CombatCheckPeriod + 1);
        Assert.Equal(CombatMode.Shoot, brain.FightMode);
        Assert.False(brain.HandToHand);

        // Not punched, at contact: the switch says no, it shoots.
        (world, guard, brain) = AiFights.Gunman(combat, new Vector3(0, 0, 8));
        AiFights.Run(world, AiBrain.CombatCheckPeriod + 1);
        Assert.Equal(CombatMode.Shoot, brain.FightMode);
        Assert.True(GunAi.TooClose(guard, world.Player!, 7.9f));
        Assert.False(GunAi.TooClose(guard, world.Player!, 7 + GunAi.ContactMargin + 0.01f));
    }

    [Fact]
    public void The_wild_shot_passes_to_the_gun_body_and_is_dropped_leaving_combat_or_for_a_forced_target()
    {
        // Review M1, M6: a staring guard never pulls, so the flag stays where the handover put it.
        var stare = CombatChoiceTests.Profile(CombatBehavior.Stare, CombatBehavior.Stare, CombatBehavior.Stare, CombatBehavior.Stare, CombatBehavior.Stare);
        var (world, _, brain) = AiFights.Gunman(stare, new Vector3(0, 0, 100), forced: false);
        AiFights.RunUntil(world, () => brain.Fighting, 120);
        brain.Ai.WildShotDue = true;
        world.Step();
        Assert.True(brain.Gun.WildShotDue);
        Assert.False(brain.Ai.WildShotDue);
        world.Scripts.Execute("ai2_forget guard");
        world.Step();
        Assert.False(brain.Gun.WildShotDue);
        // Pending at the gun when a script forces a target: that target never gets a wild shot.
        AiFights.RunUntil(world, () => brain.Fighting, 120);
        brain.Ai.WildShotDue = true;
        world.Step();
        Assert.True(brain.Gun.WildShotDue);
        world.Scripts.Execute("ai2_attack guard pal");
        world.Step();
        Assert.False(brain.Gun.WildShotDue);
    }

    [Fact]
    public void The_body_timing_is_in_the_hash()
    {
        // Review M4: a retry that differs only in the next check's tick must show in the hash.
        var (world, _, brain) = AiFights.Gunman(CombatProfile.BuiltIn, new Vector3(0, 0, 100));
        static ulong Of(ScriptedBrain b)
        {
            var h = new StateHasher();
            b.HashErrands(h);
            return h.Value;
        }
        world.Step();
        ulong first = Of(brain);
        AiFights.Run(world, AiBrain.CombatCheckPeriod);
        Assert.NotEqual(first, Of(brain));
    }

    [Fact]
    public void The_band_is_rechecked_every_5_ticks_by_the_body()
    {
        // Review M6: Pursuit: charge at long range, hold at short; she appears at short range right after a check.
        var (world, _, brain) = AiFights.Gunman(CombatChoiceTests.Pursuit, new Vector3(0, 0, 300));
        world.Step();
        Assert.Equal(CombatMode.Charge, brain.FightMode);
        world.Player!.Controller.Teleport(brain.Character.Fighter.Position + new Vector3(0, 0, -30));
        AiFights.Run(world, AiBrain.CombatCheckPeriod - 1);
        Assert.Equal(CombatMode.Charge, brain.FightMode);
        world.Step();
        Assert.Equal(CombatMode.Shoot, brain.FightMode);
    }

    [Fact]
    public void While_it_loses_its_target_it_faces_and_never_pulls()
    {
        // Review M6, at the body: blind, the forced contact decays; for the whole delay there is no shot.
        var (world, guard, brain) = AiFights.Gunman(CombatProfile.BuiltIn, new Vector3(0, 0, 100), WeaponClasses.Smg());
        world.Scripts.Execute("ai2_makeblind guard 1");
        AiFights.RunUntil(world, () => brain.Ai.LostSince >= 0, OnccAi.Default.ContactDefiniteTicks + 10);
        world.Step();
        Assert.Equal("lost contact", brain.Activity);
        for (int i = 0; i < OnccAi.Default.LostContactDelay - 2; i++)
        {
            world.Step();
            Assert.False(guard.Intent.Fire);
        }
    }

    [Fact]
    public void The_ai_system_tells_it_when_it_hurt_its_target()
    {
        // Review M6: the wiring behind "not hit for 150 ticks". The pal is passive and not invincible.
        var (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(30, 0, 30));
        world.Scripts.Execute("ai2_attack guard pal");
        Assert.Equal(int.MinValue, brain.Ai.HitTargetAt);
        AiFights.RunUntil(world, () => world.Combat.Hits.Any(h => h.Attacker == guard && h.Damage > 0), 900);
        var pal = brain.Ai.CombatTarget;
        AiFights.Run(world, 1);
        Assert.Same(pal, brain.Ai.CombatTarget);
        Assert.InRange(brain.Ai.HitTargetAt, brain.Ai.Clock - 2, brain.Ai.Clock);
    }

    [Theory]
    [InlineData(Difficulty.Easy, 1.2f)]
    [InlineData(Difficulty.Hard, 0.6f)]
    public void The_world_s_difficulty_reaches_the_gun_body(Difficulty difficulty, float factor)
    {
        // Review M6: the column's WeaponInaccuracy is what a pull uses.
        var guard = SpawnTests.Placement(2, "guard") with { Scripts = CharacterScripts.None };
        var columns = new Dictionary<Difficulty, DifficultyFactors> { [difficulty] = DifficultyFactors.Normal with { WeaponInaccuracy = factor } };
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void)\n{\nai2_spawn guard\n}" },
            placements: new[] { LevelWorlds.Player(), guard }, difficultyColumns: columns), options: new LevelWorldOptions { Difficulty = difficulty });
        world.Start();
        var brain = (ScriptedBrain)world.Characters.Find(BslValue.Of("guard"))!.Brain;
        Assert.Equal(factor, brain.Gun.Settings.Difficulty.WeaponInaccuracy);
    }

    // ---- Review of tasks 5-8 ----

    private static (LevelWorld World, Fighter Guard, ScriptedBrain Brain, WorldItem Gun) Runner(float gunX = 40)
    {
        var (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 100), combat: NoSwitch,
            setup: Chances(100), particles: WeaponClasses.Library());
        var gun = Lying(world, new Vector3(gunX, 2, 100));
        world.Step();
        Assert.Same(gun, brain.Search.Item);
        return (world, guard, brain, gun);
    }

    [Fact]
    public void A_claim_goes_with_a_dead_or_passive_claimant()
    {
        var (world, guard, brain, gun) = Runner();
        Assert.Same(guard, world.Brains.GunClaims[gun]);
        guard.SetHealth(0);
        AiFights.Run(world, 2);
        Assert.Empty(world.Brains.GunClaims);
        (world, guard, brain, gun) = Runner();
        world.Scripts.Execute("ai2_passive guard 1");
        AiFights.Run(world, 2);
        Assert.Empty(world.Brains.GunClaims);
        Assert.Null(brain.Search.Item);
    }

    [Fact]
    public void Losing_sight_on_its_run_keeps_the_run_and_the_one_roll()
    {
        // Review I5: 170 units at a run is longer than the 180 ticks of a definite contact; blind, it runs on.
        var (world, _, brain, gun) = Runner(gunX: 170);
        world.Scripts.Execute("ai2_makeblind guard 1");
        AiFights.RunUntil(world, () => gun.Gone, GunSearch.GiveUpTicks);
        Assert.NotNull(brain.Search.Rolled);
    }

    [Fact]
    public void A_lost_contact_does_not_restart_the_roll_or_the_retreat()
    {
        // Review I5: the roll is once per combat; lost contact is still combat.
        var (world, _, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 100), combat: NoSwitch,
            setup: Chances(0), particles: WeaponClasses.Library());
        AiFights.RunUntil(world, () => brain.Search.Rolled is not null, 30);
        world.Scripts.Execute("ai2_makeblind guard 1");
        AiFights.RunUntil(world, () => brain.Ai.LostSince >= 0, 300);
        AiFights.Run(world, 3);
        Assert.Equal(AiState.Combat, brain.State);
        Assert.NotNull(brain.Search.Rolled);
    }

    /// <summary>A guard in combat with Konoko, armed, told to shoot back at her for the coming ticks.</summary>
    private static (LevelWorld World, Fighter Guard, ScriptedBrain Brain) ShootingBack(bool forced = false)
    {
        var (world, guard, brain) = AiFights.Gunman(CombatProfile.BuiltIn, new Vector3(0, 0, 100), WeaponClasses.Smg(), forced: forced);
        AiFights.RunUntil(world, () => brain.Fighting, 120);
        brain.Dodge.StartShootBack(world.Player!, world.Tick);
        return (world, guard, brain);
    }

    [Fact]
    public void Shooting_back_stops_for_a_friend_a_path_a_deleted_shooter_and_a_forced_target()
    {
        // Review I4. The gate works: it shoots back while nothing stops it.
        var (world, guard, brain) = ShootingBack();
        world.Step();
        Assert.Equal("shoot back konoko", brain.Activity);
        // Turned friendly: the trigger is released this tick.
        world.Scripts.Execute("chr_changeteam 0 Syndicate");
        for (int i = 0; i < 60; i++)
        {
            world.Step();
            Assert.False(guard.Intent.Fire && guard.Intent.Target == world.Player);
            Assert.NotEqual("shoot back konoko", brain.Activity);
        }
        // ai2_dopath: it walks its path, and the shoot-back does not wait for it.
        (world, guard, brain) = ShootingBack();
        brain.DoPath(Path("errand", 6, Mode(PathMovementMode.Walk), new PathPoint(P.MoveToPoint, Point: new Vector3(0, 0, 200))));
        world.Step();
        Assert.Null(brain.Dodge.ShootBackAt(world.Tick));
        Assert.NotEqual("shoot back konoko", brain.Activity);
        // A shooter who left the world.
        (world, guard, brain) = ShootingBack();
        brain.Dodge.StartShootBack(world.Characters.Find(BslValue.Of("pal"))!.Fighter, world.Tick);
        world.Scripts.Execute("chr_delete pal");
        world.Step();
        Assert.NotEqual("shoot back pal", brain.Activity);
        // A forced target keeps its fire.
        (world, guard, brain) = ShootingBack(forced: true);
        world.Step();
        Assert.Equal("fight konoko", brain.Activity);
    }

    [Fact]
    public void A_retreat_leg_without_a_route_fights_on_and_tries_again_later()
    {
        // Review M1: the leg's ground is walkable to it but no route exists: not one path error every tick.
        var civilian = CombatChoiceTests.Profile(CombatBehavior.Stare, CombatBehavior.Stare, CombatBehavior.Stare,
            CombatBehavior.Stare, CombatBehavior.Stare, noGun: NoGunBehavior.Retreat);
        var rows = Enumerable.Range(0, 30).Select(r => new string('.', 21)).ToArray();
        var (world, _, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 30), combat: civilian, setup: Chances(0),
            particles: WeaponClasses.Library(), navigation: NavWorlds.FromMap(4, new Vector2(-40, -40), rows));
        brain.Melee.Ground = new Anywhere();
        AiFights.Run(world, 200);
        Assert.InRange(world.Brains.PathErrors.Count, 1, 200 / ScriptedBrain.RouteRetryTicks + 1);
        Assert.StartsWith("fight konoko", brain.Activity);
    }

    private sealed class Anywhere : IMeleeGround
    {
        public bool Walkable(Fighter self, Vector3 from, Vector3 to) => true;
    }

    [Fact]
    public void A_pickup_takes_the_claimed_gun_not_a_nearer_item()
    {
        // Review M8: an empty gun lies nearer at the claimed one: the claimed gun is taken.
        var (world, guard, brain, gun) = Runner(gunX: 20);
        var nearer = world.Combat.AddItem(new Weapon(WeaponClasses.Pistol(), 0), new Vector3(16, 2, 100));
        AiFights.RunUntil(world, () => nearer.Landed, 60);
        AiFights.RunUntil(world, () => guard.Weapon is not null, 300);
        Assert.Same(gun.Weapon, guard.Weapon);
        Assert.False(nearer.Gone);
    }

    [Fact]
    public void A_run_with_a_route_failure_is_logged_and_ended()
    {
        // Review Focus 3: the search's route answer was right, the plan then fails.
        var rows = Enumerable.Range(0, 30).Select(r => r == 15 ? new string('=', 21) : new string('.', 21)).ToArray();
        var (world, _, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 70), combat: NoSwitch, setup: Chances(100),
            particles: WeaponClasses.Library(), navigation: NavWorlds.FromMap(4, new Vector2(-40, -40), rows));
        var gun = Lying(world, new Vector3(0, 2, 0));
        brain.Ai.PathDistance = (_, _, _) => 50;
        AiFights.RunUntil(world, () => world.Brains.PathErrors.Count > 0, 60);
        Assert.Equal("nopath guard getgun #1", world.Brains.PathErrors[0]);
        Assert.Null(brain.Search.Item);
        Assert.Empty(world.Brains.GunClaims);
        Assert.False(gun.Gone);
    }

    [Fact]
    public void A_run_gives_up_after_600_ticks()
    {
        var (world, _, brain, gun) = Runner();
        brain.Search.Take(gun, world.Tick - GunSearch.GiveUpTicks - 1);
        world.Step();
        Assert.Null(brain.Search.Item);
        Assert.Empty(world.Brains.GunClaims);
    }

    [Fact]
    public void A_retreat_stops_after_1000_units_and_fights()
    {
        var civilian = CombatChoiceTests.Profile(CombatBehavior.Stare, CombatBehavior.Stare, CombatBehavior.Stare,
            CombatBehavior.Stare, CombatBehavior.Stare, noGun: NoGunBehavior.Retreat);
        var (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 30), combat: civilian,
            setup: Chances(0), particles: WeaponClasses.Library());
        var start = guard.Position;
        var her = world.Player!;
        for (int i = 0; i < 2400 && !brain.Activity.StartsWith("fight konoko", StringComparison.Ordinal); i++)
        {
            her.Controller.Teleport(guard.Position - new Vector3(0, 0, 30));   // she stays on its heels, known to it
            if (i % 60 == 0) brain.Ai.Force(her);
            world.Step();
        }
        Assert.StartsWith("fight konoko", brain.Activity);
        Assert.InRange(Vector3.Distance(start, guard.Position), ScriptedBrain.RetreatMax, ScriptedBrain.RetreatMax + 2 * ScriptedBrain.RetreatStep);
    }

    [Fact]
    public void Two_guards_and_one_gun_one_runs_for_it_and_the_other_fights()
    {
        var setup = Chances(100);
        var data = MeleeSamples.Gang(2, armory: MeleeSamples.ArmedPistols, setups: new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = setup });
        var world = LevelWorlds.World(data);
        world.Start();
        world.Scripts.Execute("ai2_passive g0 1");
        world.Scripts.Execute("ai2_passive g1 1");
        var gun = world.Combat.AddItem(new Weapon(WeaponClasses.Pistol(), 10), new Vector3(0, 2, 60));
        AiFights.RunUntil(world, () => gun.Landed, 120);
        world.Scripts.Execute("ai2_passive g0 0");
        world.Scripts.Execute("ai2_passive g1 0");
        world.Step();
        var brains = new[] { "g0", "g1" }.Select(n => (ScriptedBrain)world.Characters.Find(BslValue.Of(n))!.Brain).ToList();
        Assert.Single(brains, b => b.Search.Item == gun);
        Assert.Single(world.Brains.GunClaims);
        var runner = brains.Single(b => b.Search.Item == gun);
        var other = brains.Single(b => b != runner);
        AiFights.RunUntil(world, () => gun.Gone, 300);
        Assert.True(runner.Character.Fighter.Armed);
        Assert.False(other.Character.Fighter.Armed);
    }

    [Fact]
    public void A_gunman_reloading_stays_a_gunman()
    {
        // Measured on real data (Task 10): during its reload the gun counted as unusable, so it spent its one gun roll and
        // walked in to fight hand to hand with the reload running.
        var (world, guard, brain) = AiFights.Gunman(NoSwitch, new Vector3(0, 0, 100), infinite: false, spares: 1);
        guard.Arm(new Weapon(WeaponClasses.Pistol(), 0));
        guard.Inventory.Clips = 1;
        bool reloaded = false;
        for (int i = 0; i < 300 && !reloaded; i++)
        {
            world.Step();
            Assert.Equal(CombatMode.Shoot, brain.FightMode);
            Assert.Null(brain.Search.Rolled);
            reloaded = guard.Weapon!.Magazine > 0;
        }
        Assert.True(reloaded);
    }

    // ---- Review M5: a gunman at a ledge ----

    /// <summary>A platform (top at 0) for z above 40, a floor 40 below it elsewhere; navigation has no way down. Konoko below at the origin.</summary>
    internal static (BoxCollisionWorld Boxes, LevelNavigation Nav) Ledge()
    {
        var boxes = new BoxCollisionWorld().Add(new Vector3(-400, -50, -400), new Vector3(400, -40, 400))
            .Add(new Vector3(-400, -10, 40), new Vector3(400, 0, 400));
        var rows = Enumerable.Range(0, 60).Select(r => r == 19 ? new string('=', 41) : new string('.', 41)).ToArray();
        return (boxes, NavWorlds.FromMap(4, new Vector2(-80, -40), rows));
    }

    /// <summary>A w4-like gun: at most 50 units (w6's AI maximum), so beyond it R-AIWeapon closes in.</summary>
    private static WeaponClass ShortGun() => WeaponClasses.Make("short", 30, WeaponFlags.Automatic,
        new[] { WeaponClasses.Slot("pistol_e01", 3.37f, usedAmmo: 1, shotDelay: 12, triggeredBy: 0) }, mode: WeaponClasses.Mode(maxDistance: 50));

    [Fact]
    public void A_gunman_closing_in_does_not_walk_off_a_ledge()
    {
        var (boxes, nav) = Ledge();
        var (world, guard, _) = AiFights.Gunman(CombatProfile.BuiltIn, new Vector3(0, 0, 60), ShortGun(), collision: boxes, navigation: nav);
        world.Player!.Controller.Teleport(new Vector3(0, -40, -30));   // 50 units in, it would stand 20 beyond the edge
        AiFights.Run(world, 600);
        Assert.True(guard.Position.Y > -1, $"at {guard.Position}");
    }

    [Fact]
    public void A_gunman_backing_away_stops_at_a_ledge()
    {
        // Inside a long minimum distance it backs away; the ledge is behind it.
        var (boxes, nav) = Ledge();
        var gun = WeaponClasses.Make("long", 30, WeaponFlags.Automatic,
            new[] { WeaponClasses.Slot("pistol_e01", 3.37f, usedAmmo: 1, shotDelay: 12, triggeredBy: 0) }, mode: WeaponClasses.Mode(minDistance: 200));
        var (world, guard, brain) = AiFights.Gunman(CombatProfile.BuiltIn, new Vector3(0, 0, 50), gun, collision: boxes, navigation: nav);
        world.Player!.Controller.Teleport(new Vector3(0, 0, 90));   // on the platform, out of its attacks' reach, the drop behind the guard
        AiFights.Run(world, 300);
        Assert.True(guard.Position.Y > -1 && guard.Position.Z < 46, $"at {guard.Position}, {brain.Activity}, {brain.Gun.Activity}");   // it went to the edge
    }

    [Fact]
    public void A_charging_gunman_does_not_run_off_a_ledge()
    {
        // The fight sweep, level 3: a Pursuit gunman within sight of her across a vat charged straight over the edge.
        var (boxes, nav) = Ledge();
        var charge = CombatChoiceTests.Profile(CombatBehavior.FiringCharge, CombatBehavior.FiringCharge, CombatBehavior.FiringCharge, CombatBehavior.FiringCharge, CombatBehavior.FiringCharge);
        var (world, guard, brain) = AiFights.Gunman(charge, new Vector3(0, 0, 44), collision: boxes, navigation: nav);
        world.Player!.Controller.Teleport(new Vector3(0, -40, 10));   // below in plain sight: 34 units, close enough for the straight run
        bool charged = false;
        for (int i = 0; i < 300 && guard.Position.Y > -1; i++)
        {
            brain.Gun.ChargeStop = GunAi.ChargeMin;
            world.Step();
            charged |= brain.Activity == "charge konoko";
        }
        Assert.True(charged, $"never charged: {brain.Activity}, mode {brain.FightMode}");
        Assert.True(guard.Position.Y > -1, $"at {guard.Position}, {brain.Activity}");
    }

    /// <summary>A gunman 100 units from her and a friend of its standing between them.</summary>
    private static (LevelWorld World, Fighter Guard, ScriptedBrain Brain) BlockedByFriend(BoxCollisionWorld? collision = null)
    {
        var (world, guard, brain) = AiFights.Gunman(CombatProfile.BuiltIn, new Vector3(0, 0, 100), collision: collision);
        world.Player!.Controller.Teleport(Vector3.Zero);
        var pal = world.Characters.Find(BslValue.Of("pal"))!.Fighter;
        pal.Team = guard.Team;
        pal.Controller.Teleport(new Vector3(0, 0, 50));
        return (world, guard, brain);
    }

    [Fact]
    public void A_gunman_blocked_by_a_friend_steps_aside_after_two_seconds_and_fires()
    {
        var (world, guard, brain) = BlockedByFriend();
        AiFights.Run(world, ScriptedBrain.FriendSidestepAfter - 10);
        Assert.Equal(0, guard.Position.X, 1);
        Assert.Equal(0, brain.ShotsFired);
        AiFights.RunUntil(world, () => brain.ShotsFired > 0, ScriptedBrain.FriendSidestepTicks * 3);
        Assert.NotEqual(0, guard.Position.X, 0);
    }

    [Fact]
    public void A_gunman_blocked_by_a_friend_on_a_catwalk_stays_on_it()
    {
        var boxes = new BoxCollisionWorld().Add(new Vector3(-400, -50, -400), new Vector3(400, -40, 400))
            .Add(new Vector3(-6, -10, -400), new Vector3(6, 0, 400));
        var (world, guard, _) = BlockedByFriend(boxes);
        AiFights.Run(world, ScriptedBrain.FriendSidestepAfter + ScriptedBrain.FriendSidestepTicks * 2);
        Assert.True(guard.Position.Y > -1, $"fell to {guard.Position}");
    }

    [Fact]
    public void A_jump_attack_does_not_leave_a_ledge()
    {
        // The fight sweep, level 19: a ninja's jump technique carried it off a walkway to its death.
        var jumper = MeleeSamples.Profile(MeleeSamples.Technique("Jump kick", 100, MeleeSamples.Position("JumpForward"), MeleeSamples.Attack("JF_K")));
        var boxes = new BoxCollisionWorld().Add(new Vector3(-400, -50, -400), new Vector3(400, -40, 400))
            .Add(new Vector3(-400, -10, 40), new Vector3(400, 0, 400));
        var (world, guard, brain) = AiFights.Brawler(jumper, new Vector3(0, 0, 46), boxes);
        world.Player!.Controller.Teleport(new Vector3(0, -40, 38));   // just under the edge, within the technique's reach
        for (int i = 0; i < 300 && guard.Position.Y > -1; i++) world.Step();
        Assert.True(guard.Position.Y > -1, $"at {guard.Position}, {brain.Activity}");
    }

    /// <summary>A gun that keeps 35 units (w5's half minimum).</summary>
    private static WeaponClass KeepsAway() => WeaponClasses.Make("keeps", 30, WeaponFlags.Automatic,
        new[] { WeaponClasses.Slot("pistol_e01", 3.37f, usedAmmo: 1, shotDelay: 12, triggeredBy: 0) }, mode: WeaponClasses.Mode(minDistance: 70));

    [Fact]
    public void Shooting_back_and_making_sure_stop_at_a_ledge()
    {
        // Final review: both ask the gun body's Hold, which backs straight away inside its minimum.
        var (boxes, nav) = Ledge();
        var (world, guard, brain) = AiFights.Gunman(CombatProfile.BuiltIn, new Vector3(0, 0, 50), KeepsAway(), collision: boxes, navigation: nav, forced: false);
        var her = world.Player!;
        her.Controller.Teleport(new Vector3(0, 0, 75));
        AiFights.RunUntil(world, () => brain.Fighting, 120);
        brain.Dodge.StartShootBack(her, world.Tick);
        AiFights.Run(world, FireDodge.ShootBackTicks);
        Assert.True(guard.Position.Y > -1 && guard.Position.Z < 46, $"shoot-back: at {guard.Position}, {brain.Activity}");

        (world, guard, brain) = AiFights.Gunman(CombatProfile.BuiltIn, new Vector3(0, 0, 44), KeepsAway(), collision: boxes, navigation: nav);
        world.Scripts.Execute("ai2_attack guard pal");
        world.Scripts.Execute("ai2_makeignoreplayer guard 1");
        world.Scripts.Execute("ai2_forget guard 0");
        var pal = world.Characters.Find(BslValue.Of("pal"))!.Fighter;
        pal.Controller.Teleport(new Vector3(0, 0, 70));
        AiFights.RunUntil(world, () => brain.Ai.CombatTarget == pal, 30);
        world.Scripts.Execute("chr_set_health pal 0");
        AiFights.RunUntil(world, () => brain.Activity == "make sure pal", 30);
        AiFights.Run(world, OnccAi.Default.DeadMakeSureDelay - 2);
        Assert.True(guard.Position.Y > -1, $"make sure: at {guard.Position}, {brain.Activity}");
    }

    [Fact]
    public void A_gun_run_keeps_its_route_through_lost_contact()
    {
        // Final review: the errand was dropped and planned afresh every tick while it lost its target.
        var (world, _, brain, _) = Runner(gunX: 170);
        world.Scripts.Execute("ai2_makeblind guard 1");
        AiFights.RunUntil(world, () => brain.Ai.LostSince >= 0, 300);
        world.Step();
        var errand = brain.Errand;
        Assert.NotNull(errand);
        AiFights.Run(world, 5);
        Assert.Same(errand, brain.Errand);
    }
}
