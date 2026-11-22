using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// Demo roadmap D3: the script commands of levels 3–19 that were stubs and act on gameplay or the story — <c>ai2_kill</c>,
/// <c>ai2_followme</c>, <c>ai2_idle</c>, <c>ai2_lookatme</c>, <c>ai2_forget</c>, <c>ai2_makeblind</c> / <c>makedeaf</c> /
/// <c>makeaware</c>, <c>ai2_neutralbehavior</c>, <c>chr_unstoppable</c>, <c>chr_weapon_immune</c>, <c>chr_poison</c>,
/// <c>chr_facetoflag</c>, <c>p3_removedangerous</c> and the Griffin choice (<c>killed_griffen</c>,
/// <c>did_kill_griffen</c>).
/// </summary>
public class StoryCommandTests
{
    /// <summary>A started level: Konoko at the origin and the given placements spawned; <c>died</c> logs the name.</summary>
    private static (LevelWorld World, List<string> Log) Level(IReadOnlyList<CharacterPlacement> placements, string main = "",
        LevelWorldOptions? options = null, IReadOnlyList<FlagObject>? flags = null, LevelCharacterData? characters = null)
    {
        var spawns = string.Concat(placements.Select(p => $"ai2_spawn {p.Name}\n"));
        var world = LevelWorlds.World(LevelWorlds.Data(new[]
        {
            $"func void main(void)\n{{\n{spawns}{main}\n}}",
            "func void died(string who) { dprint(who); }",
            "func void spawned(string who) { }",
        }, placements: new[] { LevelWorlds.Player() }.Concat(placements).ToList(), objects: LevelWorlds.Objects(flags: flags),
            characters: characters), options);
        var log = new List<string>();
        world.DebugPrinted += log.Add;
        world.Start();
        return (world, log);
    }

    private static CharacterPlacement Guard(uint id, string name, float x = 0, float z = 50, CharacterTeam team = CharacterTeam.Syndicate) =>
        SpawnTests.Placement(id, name, x: x, team: team) with { Position = new Vector3(x, 0, z) };

    private static ScriptedBrain Brain(LevelWorld world, string name) => (ScriptedBrain)world.Characters.Find(BslValue.Of(name))!.Brain;

    private static void Step(LevelWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Step();
    }

    [Fact]
    public void Ai2_kill_kills_one_ai_by_name_or_every_ai_without_an_argument_never_the_player()
    {
        var (world, log) = Level(new[] { Guard(2, "a"), Guard(3, "b", x: 40), Guard(4, "c", x: -40) });
        world.Scripts.Execute("chr_invincible a 1");   // whatever its flags, as chr_set_health 0
        world.Scripts.Execute("ai2_kill a");
        Step(world, 1);
        Assert.Equal(new[] { "a" }, log);   // its die function ran
        Assert.False(world.Characters.Find(BslValue.Of("a"), includeDead: true)!.Fighter.Alive);
        world.Scripts.Execute("ai2_kill");
        Step(world, 1);
        Assert.Equal(new[] { "a", "b", "c" }, log);
        Assert.True(world.Player!.Alive);
        world.Scripts.Execute("ai2_kill 0");   // the player is no AI
        Assert.True(world.Player.Alive);
        world.Scripts.Execute("ai2_kill nobody");
        Assert.Equal(1, world.Log.MissingObjects["character nobody"]);
        Assert.Equal((0, 0), (world.Log.Errors, world.Log.StubsUsed.Count));
    }

    [Fact]
    public void Ai2_followme_brings_the_ai_to_her_stops_close_and_ends_with_a_path_or_ai2_idle()
    {
        // A friend 200 units away: it comes (running, then walking) and stops within the follow distance.
        var (world, _) = Level(new[] { Guard(2, "cop", z: 200, team: CharacterTeam.Konoko) },
            flags: new[] { new FlagObject(9, new Vector3(-100, 0, 150), Vector3.Zero, 0, 9, "") });
        world.Scripts.Execute("ai2_ignore_player = 1");
        var cop = Brain(world, "cop");
        var body = cop.Character.Fighter;
        world.Scripts.Execute("ai2_followme cop");
        Assert.Same(world.Player, cop.Leader);
        Step(world, 600);
        float near = Vector2.Distance(body.Ground, world.Player!.Ground);
        Assert.True(near <= ScriptedBrain.FollowStart, $"{near}");
        Assert.Equal("follow konoko", cop.Activity);

        // She moves away: it follows again.
        world.Player.Controller.Teleport(new Vector3(0, 0, -150));
        Step(world, 600);
        Assert.True(Vector2.Distance(body.Ground, world.Player.Ground) <= ScriptedBrain.FollowStart);

        // ai2_idle ends it: it stays where it is when she moves.
        world.Scripts.Execute("ai2_idle cop");
        Assert.Null(cop.Leader);
        var at = body.Position;
        world.Player.Controller.Teleport(new Vector3(0, 0, 150));
        Step(world, 120);
        Assert.True(Vector3.Distance(at, body.Position) < 1);
        Assert.Equal("idle", cop.Activity);

        // ai2_setjobstate makes following the job: a path ends, and the job (following) comes back.
        world.Scripts.Execute("ai2_followme cop");
        world.Scripts.Execute("ai2_setjobstate cop");
        world.Scripts.Execute("ai2_setmovementmode cop run");
        world.Scripts.Execute("ai2_movetoflag cop 9");
        Assert.Null(cop.Leader);
        Step(world, 900);
        Assert.True(Vector2.Distance(body.Ground, world.Player.Ground) <= ScriptedBrain.FollowStart, $"{cop.Activity} {body.Position} {world.Player.Position}");
        Assert.Same(world.Player, cop.Leader);
        Assert.Equal((0, 0), (world.Log.Errors, world.Log.StubsUsed.Count));
    }

    [Fact]
    public void A_follower_whose_leader_dies_stands_idle()
    {
        var (world, _) = Level(new[] { Guard(2, "cop", z: 200, team: CharacterTeam.Konoko) });
        world.Scripts.Execute("ai2_ignore_player = 1");
        var cop = Brain(world, "cop");
        world.Scripts.Execute("ai2_followme cop");
        Step(world, 10);
        world.Player!.SetHealth(0);
        Step(world, 2);
        Assert.Null(cop.Leader);
        Assert.Equal("idle", cop.Activity);
    }

    [Fact]
    public void Ai2_makeblind_hides_what_it_would_see_and_ai2_makedeaf_what_it_would_hear()
    {
        // Konoko 100 units in front of the guard (it faces +X): blind, it never sees her; cleared, it fights.
        var (world, _) = Level(new[] { Guard(2, "guard") with { Scripts = CharacterScripts.None } });
        world.Scripts.Execute("chr_invincible 0 1");
        var guard = Brain(world, "guard");
        world.Player!.Controller.Teleport(new Vector3(100, 0, 50));
        world.Scripts.Execute("ai2_makeblind guard 1");
        Step(world, 300);
        Assert.Null(guard.Ai.Knowledge.Top);
        world.Scripts.Execute("ai2_makeblind guard 0");
        Step(world, AiVision.LookPeriod + 2);
        Assert.True(guard.Fighting);

        // A gunshot behind it (Konoko out of sight): deaf, it learns nothing; hearing again, it does.
        var (world2, _) = Level(new[] { Guard(2, "guard") with { Scripts = CharacterScripts.None } });
        var deaf = Brain(world2, "guard");
        var konoko = world2.Player!;
        konoko.Controller.Teleport(new Vector3(-100, 0, 50));
        world2.Scripts.Execute("ai2_makedeaf guard 1");
        world2.Noise.Noise(new AiNoise(AiSoundType.Gunshot, konoko.Position, 300, konoko, null, 0, AiNoiseSource.Gunfire));
        Step(world2, 3);
        Assert.Null(deaf.Ai.Knowledge.Find(konoko));
        world2.Scripts.Execute("ai2_makedeaf guard 0");
        world2.Noise.Noise(new AiNoise(AiSoundType.Gunshot, konoko.Position, 300, konoko, null, 0, AiNoiseSource.Gunfire));
        Step(world2, 3);
        Assert.NotNull(deaf.Ai.Knowledge.Find(konoko));
        Assert.Equal(0, world2.Log.Errors);
    }

    [Fact]
    public void Ai2_makeaware_gives_a_sighting_of_an_enemy_and_ai2_forget_takes_everything_away()
    {
        var (world, _) = Level(new[] { Guard(2, "guard") with { Scripts = CharacterScripts.None }, Guard(3, "pal", x: 60) });
        world.Scripts.Execute("chr_invincible 0 1");
        var guard = Brain(world, "guard");
        var konoko = world.Player!;
        konoko.Controller.Teleport(new Vector3(-150, 0, 50));   // behind it, out of sight
        world.Scripts.Execute("ai2_makeaware guard pal");   // a friend: nothing
        Assert.Null(guard.Ai.Knowledge.Top);
        world.Scripts.Execute("ai2_makeaware guard char_0");
        Assert.Equal(1, world.Log.MissingObjects["character char_0"]);   // no character of that name here
        world.Scripts.Execute("ai2_makeaware guard 0");
        Assert.Equal((ContactKind.Sight, ContactStrength.Definite), (guard.Ai.Knowledge.Find(konoko)!.Kind, guard.Ai.Knowledge.Find(konoko)!.Strength));
        Step(world, 5);
        Assert.NotEqual(AiState.Job, guard.State);

        world.Scripts.Execute("ai2_makeignoreplayer guard 1");   // so it does not learn of her again at once
        world.Scripts.Execute("ai2_forget guard");
        Assert.Null(guard.Ai.Knowledge.Top);
        Assert.Equal(AiState.Job, guard.State);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Ai2_lookatme_turns_it_to_the_player_on_its_job()
    {
        var (world, _) = Level(new[] { Guard(2, "guard") with { Scripts = CharacterScripts.None } });
        world.Scripts.Execute("ai2_ignore_player = 1");
        world.Scripts.Execute("ai2_lookatme guard");
        Step(world, 60);
        var guard = Brain(world, "guard");
        Assert.Equal("look at", guard.Activity);
        Assert.Equal(MathF.PI, MathF.Abs(guard.Character.Fighter.Facing), 0.1f);   // toward −Z, where she stands
    }

    /// <summary>
    /// [L] <c>ai2_lookatme</c> only sets the AI's aiming mode; its job path goes on. Level 10's <c>p1</c> spawns
    /// <c>A1_sr01</c> and <c>A1_t02</c> behind doors 2 and 1 with it and locks the doors 120 ticks later: their patrols
    /// must bring them out first, or the doors stay locked for good (their deaths are what open them again).
    /// </summary>
    [Fact]
    public void Ai2_lookatme_does_not_stop_its_job_path_and_it_turns_to_the_player_where_the_path_stands()
    {
        var flags = new[] { PathFollowerTests.Flag(1, 0, 250) };
        var job = PathFollowerTests.Path("job", 1, new PathPoint(PathPointType.MoveToFlag, Flag: 1));
        var walker = Guard(2, "walker") with { Scripts = CharacterScripts.None, Job = CharacterJob.Patrol, PatrolId = 1 };
        var (world, _) = Level(new[] { walker }, flags: flags, characters: PathFollowerTests.Paths(job));
        world.Scripts.Execute("ai2_ignore_player = 1");
        world.Scripts.Execute("ai2_lookatme walker");
        var brain = Brain(world, "walker");
        var body = brain.Character.Fighter;
        Step(world, 60);
        Assert.True(body.Position.Z > 60, $"still at {body.Position}: {brain.Activity}");
        Step(world, 1800);
        Assert.True(body.Position.Z > 230, $"{body.Position}");   // arrived: the path is done and it stands
        Assert.Equal("look at", brain.Activity);
        Assert.Equal(MathF.PI, MathF.Abs(body.Facing), 0.1f);   // toward −Z, where she stands
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Ai2_neutralbehavior_none_takes_the_talk_away_and_a_name_gives_one()
    {
        var neutrals = new[] { NeutralTalkTests.Behavior(), NeutralTalkTests.Behavior() with { NeutralId = 19, Name = "Other_Talk" } };
        var empty = LevelCharacterData.Empty;
        var characters = new LevelCharacterData
        {
            PathsById = empty.PathsById, PathsByName = empty.PathsByName, LegacySetups = empty.LegacySetups,
            Corpses = empty.Corpses, Issues = empty.Issues, Neutrals = neutrals.ToDictionary(n => n.NeutralId),
        };
        var guide = NeutralTalkTests.Guide();
        var (world, _) = Level(new[] { guide }, characters: characters);
        var c = world.Characters.Find(BslValue.Of("guide"))!;
        Assert.Equal("Talk_Test", world.Neutrals.BehaviorOf(c)!.Name);
        world.Scripts.Execute("ai2_neutralbehavior guide none");
        Assert.Null(world.Neutrals.BehaviorOf(c));
        Step(world, 60);
        Assert.Null(world.Neutrals.Partner);   // no talk starts
        world.Scripts.Execute("ai2_neutralbehavior guide other_talk");
        Assert.Equal(19, world.Neutrals.BehaviorOf(c)!.NeutralId);
        Step(world, 60);
        Assert.Same(c, world.Neutrals.Partner);
        world.Scripts.Execute("ai2_neutralbehavior guide none");   // during the approach: it ends
        Assert.Null(world.Neutrals.Partner);
        Assert.Null(c.Fighter.Driver);
        world.Scripts.Execute("ai2_neutralbehavior guide nothing");
        Assert.Equal(1, world.Log.MissingObjects["neutral behavior nothing"]);
        Assert.Equal((0, 0), (world.Log.Errors, world.Log.StubsUsed.Count));
    }

    [Fact]
    public void Chr_unstoppable_takes_damage_without_knockback_or_reaction_and_cannot_be_thrown()
    {
        var d = new CombatDriver();
        var shooter = d.Add(Vector3.Zero, 0);
        var victim = d.Add(new Vector3(0, 0, 40), MathF.PI, team: Teams.Syndicate, health: 100);
        victim.Unstoppable = true;
        var shot = victim.TakeShot(new ShotDamage(shooter, "ko", 10, 30, 20, ParticleDamageType.MajorKnockdown, Vector3.UnitZ, FromWeapon: true))!;
        Assert.Equal((90, (AnimationType?)null), (victim.Health, shot.Reaction));
        var part = new TramAttack(default, 20, AttackFlags.None, 10, 0, 10, AnimationType.KnockdownHead, 10, 0, 0, 0, 0);
        var (damage, reaction) = victim.TakeHit(shooter, part);
        Assert.Equal((10, (AnimationType?)null), (damage, reaction));
        d.Run(20);
        Assert.True(Vector2.Distance(new Vector2(0, 40), new Vector2(victim.Position.X, victim.Position.Z)) < 0.5f);
        Assert.False(Throws.Throwable(victim));
        victim.TakeShot(new ShotDamage(shooter, "ko", 100, 0, 0, ParticleDamageType.Normal, Vector3.UnitZ));
        Assert.False(victim.Alive);   // it still dies

        // Not unstoppable: the same shot knocks down.
        var other = d.Add(new Vector3(60, 0, 40), MathF.PI, team: Teams.Syndicate, health: 100);
        Assert.NotNull(other.TakeShot(new ShotDamage(shooter, "ko", 10, 30, 20, ParticleDamageType.MajorKnockdown, Vector3.UnitZ))!.Reaction);
    }

    [Fact]
    public void Chr_weapon_immune_ignores_weapon_shots_only()
    {
        var (world, _) = Level(new[] { Guard(2, "bot") });
        world.Scripts.Execute("chr_weapon_immune(bot);");
        var bot = world.Characters.Find(BslValue.Of("bot"))!.Fighter;
        int health = bot.Health;
        Assert.Null(bot.TakeShot(new ShotDamage(world.Player, "w1", 30, 0, 5, ParticleDamageType.Normal, Vector3.UnitZ, FromWeapon: true)));
        Assert.Equal(health, bot.Health);
        bot.TakeShot(new ShotDamage(null, "fire", 5, 0, 0, ParticleDamageType.Normal, Vector3.UnitZ));   // an environment particle
        Assert.Equal(health - 5, bot.Health);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Chr_poison_hurts_after_its_initial_interval_then_every_interval_while_called_every_tick()
    {
        // The data's fire volumes: chr_poison (ai_name, 5, 30, 30) from an inside function, every tick she is inside.
        var (world, log) = Level(new[] { Guard(2, "victim") });
        var victim = world.Characters.Find(BslValue.Of("victim"))!.Fighter;
        int health = victim.Health;
        var taken = new List<int>();
        for (int t = 0; t < 90; t++)
        {
            world.Scripts.Execute("chr_poison (victim, 5, 30, 30);");
            world.Scripts.Execute("chr_poison (victim, 5, 30, 30);");   // a second call on the tick changes nothing
            if (victim.Health != health - 5 * taken.Count) taken.Add(t);
            world.Step();
        }
        Assert.Equal(new[] { 29, 59, 89 }, taken);
        world.Step();   // a tick without the call: it starts over
        world.Scripts.Execute("chr_poison (victim, 5, 30, 10);");
        for (int t = 1; t < 10; t++)
        {
            world.Step();
            world.Scripts.Execute("chr_poison (victim, 5, 30, 10);");
        }
        Assert.Equal(health - 20, victim.Health);
        world.Scripts.Execute("chr_set_health victim 3");
        for (int t = 0; t < 31; t++)
        {
            world.Scripts.Execute("chr_poison (victim, 5, 30, 30);");
            world.Step();
        }
        Assert.False(victim.Alive);
        Assert.Equal(new[] { "victim" }, log);
    }

    [Fact]
    public void Chr_facetoflag_takes_the_flags_facing()
    {
        var flag = new FlagObject(1, new Vector3(10, 0, 10), new Vector3(0, 90, 0), 0, 600, "");
        var (world, _) = Level(new[] { Guard(2, "ninja") }, flags: new[] { flag });
        world.Scripts.Execute("chr_facetoflag ninja 600");
        Assert.Equal(MathF.PI / 2, world.Characters.Find(BslValue.Of("ninja"))!.Fighter.Facing, 0.001f);
        world.Scripts.Execute("chr_facetoflag ninja 601");
        Assert.Equal(1, world.Log.MissingObjects["flag 601"]);
    }

    [Fact]
    public void P3_removedangerous_removes_the_particles_fired_from_weapons()
    {
        var bolt = ParticleClasses.New("bolt").Life(30).Flags(ParticleFlags1.HasDamageOwner).Build();
        var data = LevelWorlds.Data(new[] { "func void main(void) { }" }, particles: ParticleClasses.Library(bolt));
        var world = LevelWorlds.World(data);
        world.Start();
        var fired = world.Combat.Spawn("bolt", owner: world.Player);
        var ambient = world.Combat.Spawn("bolt");
        world.Scripts.Execute("p3_removedangerous");
        Assert.False(fired.Alive);
        Assert.True(ambient.Alive);
    }

    [Fact]
    public void The_griffin_choice_set_in_one_level_is_read_in_a_later_one_and_is_0_unset()
    {
        var store = new MemoryCheckpointStore();
        var options = new LevelWorldOptions { StoryFlags = store };
        int Choice(LevelWorld world)
        {
            world.Scripts.Execute("k = did_kill_griffen()");
            Assert.True(world.Scripts.TryGetGlobal("k", out var k));
            return k.Int;
        }
        LevelWorld Start(string main)
        {
            var world = LevelWorlds.World(LevelWorlds.Data(new[] { $"var int k = 7;\nfunc void main(void)\n{{\n{main}\n}}" }), options);
            world.Start();
            return world;
        }
        Assert.Equal(0, Choice(Start("")));
        var level18 = Start("killed_griffen 1");
        Assert.Equal(1, store.StoryFlag(LevelFlow.GriffinFlag));
        var level19 = Start("");
        Assert.Equal(1, Choice(level19));
        level19.Scripts.Execute("killed_griffen 0");
        Assert.Equal(0, Choice(level19));
        Assert.Equal((0, 0), (level18.Log.Errors + level19.Log.Errors, level18.Log.StubsUsed.Count + level19.Log.StubsUsed.Count));
    }
}
