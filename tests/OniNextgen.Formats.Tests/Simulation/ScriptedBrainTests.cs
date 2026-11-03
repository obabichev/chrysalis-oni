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

    /// <summary>MELE 39's numbers with a punch combo and a kick (Konoko's synthetic set).</summary>
    private static readonly MeleeProfile Brawl = MeleeSamples.Profile(
        MeleeSamples.Technique("Punch_Cmbo", 80, MeleeSamples.Close(), MeleeSamples.Attack("P"), MeleeSamples.Attack("PP"),
            MeleeSamples.Attack("PPP"), MeleeSamples.Pause(0.7f)),
        MeleeSamples.Technique("Kick", 60, MeleeSamples.Close(), MeleeSamples.Attack("K"), MeleeSamples.Pause(0.5f)));

    /// <summary>
    /// Konoko (invincible) at the origin facing +Z; a Syndicate guard at <paramref name="at"/> with <paramref name="profile"/>
    /// as MELE 39 (null: melee id −1) and CMBT 0 = <paramref name="combat"/> (default: the built-in settings), forced to
    /// attack her; a passive Konoko-team "pal" at (30, 0, 20) without a profile. Classes: <paramref name="setup"/>
    /// (default Konoko's set). Started, not stepped.
    /// </summary>
    private static (LevelWorld World, Fighter Guard, ScriptedBrain Brain) Brawler(MeleeProfile? profile, Vector3 at,
        BoxCollisionWorld? collision = null, CombatProfile? combat = null, FighterSetup? setup = null, ParticleLibrary? particles = null,
        LevelNavigation? navigation = null)
    {
        var guard = SpawnTests.Placement(2, "guard") with
        {
            Position = at, FacingDegrees = 180, MeleeId = profile is null ? -1 : 39, CombatId = 0, Scripts = CharacterScripts.None,
        };
        var pal = SpawnTests.Placement(3, "pal", team: CharacterTeam.Konoko) with { Position = new Vector3(30, 0, 20), Scripts = CharacterScripts.None };
        var data = LevelWorlds.Data(
            new[] { "func void main(void)\n{\nai2_spawn guard\nai2_spawn pal\nai2_passive pal 1\nchr_invincible 0 1\nai2_attack guard 0\n}" },
            placements: new[] { LevelWorlds.Player(), guard, pal },
            meleeProfiles: profile is null ? null : new Dictionary<int, MeleeProfile> { [39] = profile },
            combatProfiles: new Dictionary<int, CombatProfile> { [0] = combat ?? CombatProfile.BuiltIn },
            setups: setup is null ? null : new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = setup },
            particles: particles, navigation: navigation);
        var world = LevelWorlds.World(data, collision: collision);
        world.Start();
        var c = world.Characters.Find(BslValue.Of("guard"))!;
        return (world, c.Fighter, (ScriptedBrain)c.Brain);
    }

    /// <summary>Konoko 8 units in front of <paramref name="guard"/> facing it, starting a jab.</summary>
    private static void Jab(LevelWorld world, Fighter guard)
    {
        var her = world.Player!;
        her.Controller.Teleport(guard.Position + new Vector3(guard.Forward.X, 0, guard.Forward.Y) * 8);
        her.Controller.SetFacing(guard.Facing + MathF.PI);
        her.Controller.TryStart(AnimationType.Punch, force: true);
    }

    [Fact]
    public void An_unarmed_guard_in_combat_fights_with_its_melee_profile()
    {
        var (world, guard, brain) = Brawler(Brawl, new Vector3(0, 0, 20));
        Assert.Same(Brawl, brain.Melee.Kit!.Profile);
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
        var (world, guard, brain) = Brawler(Brawl, new Vector3(0, 0, 100));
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
        (world, guard, brain) = Brawler(Brawl, new Vector3(0, 0, 30), wall);
        world.Step();
        Assert.Equal("close in konoko", brain.Activity);

        // No route at all (two rooms with an impassable seam between and no connection, 70 units apart; no wall to the
        // eye): one path error, then it fights from where it is for RouteRetryTicks — it walks in up to the seam, where
        // the ground stops it, now within 40 units and in sight, so it does not try a route again.
        var rows = Enumerable.Range(0, 30).Select(r => r == 15 ? new string('=', 21) : new string('.', 21)).ToArray();
        (world, guard, brain) = Brawler(Brawl, new Vector3(0, 0, 70), navigation: NavWorlds.FromMap(4, new Vector2(-40, -40), rows));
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
    public void An_armed_guard_shoots_and_switches_to_melee_when_punched()
    {
        // CMBT 0 with "melee if punched": a guard 100 units away with a pistol shoots; a jab that lands makes it fight
        // hand to hand for 240 ticks (closing in by a route once she is far again), then it shoots again.
        var combat = CombatProfile.BuiltIn with { Id = 0, MeleeOverride = MeleeOverride.IfPunched };
        var (world, guard, brain) = Brawler(Brawl, new Vector3(0, 0, 100), combat: combat, setup: CombatDriver.KonokoArmed,
            particles: WeaponClasses.Library());
        guard.Arm(new Weapon(WeaponClasses.Pistol(), WeaponClasses.Pistol().Data.MaxShots, true));
        Run(world, 120);
        Assert.Equal("fight konoko", brain.Activity);
        Assert.False(brain.HandToHand);
        Assert.True(guard.Weapon!.ShotsFired > 0);

        int punched = -1;
        for (int i = 0; i < 6 && punched < 0; i++)
        {
            Jab(world, guard);
            for (int t = 0; t < 40 && punched < 0; t++)
            {
                world.Step();
                if (world.Combat.Hits.Any(h => h.Attacker == world.Player && h.Victim == guard && h.Damage > 0)) punched = world.Tick;
            }
        }
        Assert.True(punched > 0, "a jab should land");
        Run(world, AiBrain.CombatCheckPeriod + 1);
        Assert.True(brain.HandToHand);
        Assert.InRange(brain.Ai.SincePunched, 1, AiBrain.CombatCheckPeriod + 2);
        world.Player!.Controller.Teleport(Vector3.Zero);
        Run(world, 2);
        Assert.Equal("close in konoko", brain.Activity);
        RunUntil(world, () => !brain.HandToHand, MeleeSwitch.PunchedTicks + 2 * AiBrain.CombatCheckPeriod);
        Assert.InRange(brain.Ai.SincePunched, MeleeSwitch.PunchedTicks, MeleeSwitch.PunchedTicks + AiBrain.CombatCheckPeriod);
        world.Step();
        Assert.Equal("fight konoko", brain.Activity);
    }

    [Fact]
    public void Target_death_or_passivity_mid_technique_aborts_releases_the_guard_and_the_token()
    {
        // Review Focus 1. Mid-technique (a damaging one, its token held): ai2_passive, ai2_allpassive, the target's death.
        var (world, guard, brain) = Brawler(Brawl, new Vector3(0, 0, 20));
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
        var (world, guard, brain) = Brawler(Brawl, new Vector3(0, 0, 20));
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
        var (world, guard, brain) = Brawler(null, new Vector3(0, 0, 20));
        Assert.Null(brain.Melee.Kit);
        var at = guard.Position;
        Run(world, 120);
        Assert.Equal("fight konoko · no technique", brain.Activity);
        Assert.True(Vector3.Distance(at, guard.Position) < 1, $"moved to {guard.Position}");
        Assert.True(guard.BearingTo(world.Player!) < 0.1f);
        var outcomes = new List<HitOutcome>();
        for (int i = 0; i < 5; i++)
        {
            Jab(world, guard);
            for (int t = 0; t < 40; t++)
            {
                world.Step();
                outcomes.AddRange(world.Combat.Hits.Where(h => h.Victim == guard).Select(h => h.Outcome));
            }
        }
        Assert.NotEmpty(outcomes);
        Assert.All(outcomes, o => Assert.Equal(HitOutcome.Hit, o));
    }
}
