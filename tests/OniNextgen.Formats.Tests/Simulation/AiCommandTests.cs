using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.AiBrainTests;
using static OniNextgen.Formats.Tests.Simulation.AiStartleTests;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// The scripts' AI hooks (ai.md §3.1; ruling "Passivity"; Review Focus 2 and 5): <c>ai2_attack</c> as a forced
/// contact, <c>ai2_setalert</c>, <c>ai2_lookatchar</c>, the variable <c>ai2_ignore_player</c>, and passivity freezing an
/// AI. Brain-level parts use <see cref="AiBrainTests"/>' guard at the origin facing +Z with Konoko 100 units behind it;
/// level parts a Syndicate guard at (0, 0, 50) facing +X and Konoko at the origin.
/// </summary>
public class AiCommandTests
{
    /// <summary>A started level with Konoko and a Syndicate guard (script id 2) at (0, 0, 50) facing +X, plus <paramref name="extra"/>.</summary>
    private static (LevelWorld World, ScriptedBrain Guard) Level(params CharacterPlacement[] extra)
    {
        var guard = SpawnTests.Placement(2, "guard") with { Scripts = CharacterScripts.None };
        var spawns = string.Concat(new[] { guard }.Concat(extra).Select(p => $"ai2_spawn {p.Name}\n"));
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { $"func void main(void)\n{{\n{spawns}}}" },
            placements: new[] { LevelWorlds.Player(), guard }.Concat(extra).ToList()));
        world.Start();
        world.Scripts.Execute("chr_invincible 0 1");
        return (world, (ScriptedBrain)world.Characters.Find(BslValue.Of("guard"))!.Brain);
    }

    private static void Step(LevelWorld world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Step();
    }

    [Fact]
    public void Ai2_attack_on_an_unaware_locked_in_or_passive_guard_fights_without_startle_and_falls_back_after()
    {
        // Unaware and facing away: a forced definite contact, combat at once, no startle (only the startle line, as any
        // rise to combat says it), the target the most important contact.
        var (brain, guard, konoko, said) = Speaker();
        brain.Force(konoko);
        var d = brain.Think(guard, false, false);
        Assert.Equal((AiState.Combat, (AnimationType?)null), (d.State, d.Play));
        Assert.Same(konoko, d.Fight);
        Assert.Same(konoko, brain.Forced);
        Assert.Equal((ContactKind.Forced, ContactStrength.Definite, ContactPriority.Forced),
            (brain.Knowledge.Top!.Kind, brain.Knowledge.Top.Strength, brain.Knowledge.Top.Priority));
        Assert.Equal(CharacterAlert.Combat, brain.Alert.Level);
        Assert.Equal(new[] { "startle 0" }, said);

        // Locked into an IgnorePlayer point: a sight changes nothing, the order does.
        var (locked, guard2, konoko2, _) = Setup();
        konoko2.Controller.Teleport(new Vector3(0, 0, 50));
        locked.Think(guard2, true, false);
        locked.See(konoko2, Sighting.Sight, true);
        Assert.Equal(AiState.Job, Run(locked, guard2, 1, lockedIn: true).State);
        locked.Force(konoko2);
        Assert.Same(konoko2, Run(locked, guard2, 1, lockedIn: true).Fight);

        // Its own team, then a second order: the new target takes over, the old one becomes an ordinary contact.
        var (loyal, guard3, konoko3, d3) = Setup();
        var pal = d3.Add(new Vector3(30, 0, 0), 0, team: Teams.Syndicate);
        loyal.Force(konoko3);
        loyal.Force(pal);
        Assert.Equal((AiState.Combat, pal), (loyal.State, loyal.CombatTarget));
        Assert.Equal((pal, ContactPriority.Forced), (loyal.Knowledge.Top!.Character, loyal.Knowledge.Top.Priority));
        Assert.Equal(ContactPriority.Hostile, loyal.Knowledge.Find(konoko3)!.Priority);

        // The forced target dies: back to its knowledge (Konoko, still definite) ...
        pal.SetHealth(0);
        Run(loyal, guard3, 1);
        Assert.Null(loyal.Forced);
        Assert.Equal((AiState.Combat, konoko3), (loyal.State, loyal.CombatTarget));
        Assert.Equal(ContactPriority.Hostile, loyal.Knowledge.Find(pal)!.Priority);

        // ... or, knowing nobody else, to its job by way of the body (look InvestigateBodyDelay).
        var (lone, guard4, konoko4, _) = Setup();
        lone.Force(konoko4);
        konoko4.SetHealth(0);
        Assert.Equal("check body", Run(lone, guard4, 1).Activity);
        Arrive(lone, guard4);
        Run(lone, guard4, OnccAi.Default.InvestigateBodyDelay);
        Assert.Equal(AiState.Job, lone.State);

        // A non-combatant only takes note [L].
        var (civilian, guard5, konoko5, _) = Setup(Profile(nonCombatant: true));
        civilian.Force(konoko5);
        Assert.Equal((AiState.Job, (Fighter?)null), (civilian.State, civilian.Forced));
        Assert.Equal(ContactStrength.Definite, civilian.Knowledge.Find(konoko5)!.Strength);

        // In a level: a passive guard that ignores the player takes the order, stands while passive (frozen) and fights
        // once released; Konoko stays perceived though it ignores her.
        var (world, body) = Level();
        world.Scripts.Execute("ai2_makeignoreplayer guard 1");
        world.Scripts.Execute("ai2_passive guard 1");
        world.Scripts.Execute("ai2_attack guard 0");
        Assert.Equal((AiState.Combat, world.Player), (body.State, body.ForcedTarget));
        var at = body.Character.Fighter.Position;
        Step(world, 60);
        Assert.Equal((at, "passive", 0), (body.Character.Fighter.Position, body.Activity, body.Ai.Clock));
        world.Scripts.Execute("ai2_passive guard 0");
        Step(world, 300);
        Assert.Equal("fight konoko · no technique", body.Activity);   // 5b-3: hand to hand, without a MELE profile
        Assert.Equal(ContactStrength.Definite, body.Ai.Knowledge.Find(world.Player!)!.Strength);
        world.Scripts.Execute("ai2_attack guard nobody");
        Assert.Equal(1, world.Log.MissingObjects["character nobody"]);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Ai2_setalert_sets_and_an_unknown_level_is_an_error()
    {
        var (world, guard) = Level();
        world.Scripts.Execute("ai2_setalert guard high");
        Assert.Equal(CharacterAlert.High, guard.Ai.Alert.Level);
        world.Scripts.Execute("ai2_setalert guard lull");   // below the minimum is allowed [L]
        Assert.Equal(CharacterAlert.Lull, guard.Ai.Alert.Level);
        world.Scripts.Execute("ai2_setalert guard combat");
        Assert.Equal((CharacterAlert.Combat, AiState.Job), (guard.Ai.Alert.Level, guard.State));   // no contact: no fight
        Assert.Equal(0, world.Log.Errors);

        world.Scripts.Execute("ai2_setalert guard alarmed");
        Assert.Equal(1, world.Log.Errors);
        Assert.Contains(world.Log.Diagnostics, d => d.Message.Contains("could not find alert status 'alarmed'"));
        Assert.Equal(CharacterAlert.Combat, guard.Ai.Alert.Level);
        world.Scripts.Execute("ai2_setalert nobody high");
        Assert.Equal(1, world.Log.MissingObjects["character nobody"]);
        Assert.Equal(new[] { "lull", "low", "medium", "high", "combat" }, AiSystem.AlertNames);
    }

    [Fact]
    public void Ai2_setalert_high_makes_a_later_interesting_noise_draw_it_at_once()
    {
        // At low alert an interesting noise draws a 60-tick glance; set to high, the AI goes there at once, and the set
        // itself startles nobody.
        var (low, _, konoko, _) = Setup();
        low.Hear(Heard(AiSoundType.Interesting, konoko), true);
        Assert.Equal(AiState.Glance, low.State);

        var (high, guard, konoko2, said) = Speaker();
        high.SetAlert(CharacterAlert.High);
        Assert.Equal((AiState.Job, (AnimationType?)null), (high.State, high.Think(guard, false, false).Play));
        high.Hear(Heard(AiSoundType.Interesting, konoko2), true);
        var d = high.Think(guard, false, false);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo, (AnimationType?)null), (high.State, high.Mode, d.Play));
        Assert.Equal(konoko2.Position, d.MoveTo);
        Assert.Empty(said);
    }

    [Fact]
    public void Ai2_lookatchar_turns_it_to_the_target_until_it_leaves_its_job()
    {
        // A friend 100 units behind the guard (-X; Konoko ignored): it turns to it and stands; the command needs both
        // characters [L].
        var pal = SpawnTests.Placement(3, "pal", x: -100) with { Scripts = CharacterScripts.None };
        var (world, guard) = Level(pal);
        world.Scripts.Execute("ai2_ignore_player = 1");
        world.Scripts.Execute("ai2_lookatchar guard pal");
        Step(world, 60);
        Assert.Equal("look at", guard.Activity);
        Assert.Equal(-MathF.PI / 2, guard.Character.Fighter.Facing, 0.1f);
        world.Scripts.Execute("ai2_lookatchar guard nobody");
        Assert.Equal(1, world.Log.MissingObjects["character nobody"]);
        Assert.Equal(0, world.Log.Errors);

        // Leaving the job (a gunshot) ends it: back on the job it no longer turns to it.
        var (brain, self, konoko, d) = Setup(Profile(alert: CharacterAlert.High));
        var friend = d.Add(new Vector3(100, 0, 0), 0, team: Teams.Syndicate);
        brain.LookAt = friend;
        var look = brain.Think(self, false, false);
        Assert.Equal((AiState.Job, "look at"), (look.State, look.Activity));
        Assert.Equal(new Vector2(1, 0), look.Face);
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        brain.Think(self, false, false);
        Assert.Null(brain.LookAt);
        brain.Forget(konoko);
        Assert.Equal((AiState.Job, (Vector2?)null), (brain.State, brain.Think(self, false, false).Face));
    }

    [Fact]
    public void Ai2_ignore_player_variable_hides_the_player_from_every_ai()
    {
        // Konoko 100 units in front of the guard: unseen while the variable is set, seen at once when it is cleared.
        var (world, guard) = Level();
        world.Player!.Controller.Teleport(new Vector3(100, 0, 50));
        world.Scripts.Execute("ai2_ignore_player = 1");
        Step(world, 300);
        Assert.Equal((AiState.Job, (AiContact?)null), (guard.State, guard.Ai.Knowledge.Top));
        world.Scripts.Execute("ai2_ignore_player = 0");
        Step(world, AiVision.LookPeriod + 2);
        Assert.True(guard.Fighting);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Passivity_during_a_pursuit_freezes_it_and_it_continues_after_release()
    {
        // Review Focus 5: a gunshot 150 units behind the guard sends it there; each kind of passivity (ai2_passive,
        // ai2_allpassive, a cutscene) freezes it where it is (no perception, clock, decay or movement) for 300 ticks; after
        // release it goes on with the same pursuit, its timers where they were.
        foreach (var (on, off) in new[]
                 {
                     ("ai2_passive guard 1", "ai2_passive guard 0"), ("ai2_allpassive 1", "ai2_allpassive 0"),
                     ("begin_cutscene", "end_cutscene"),
                 })
        {
            var (world, guard) = Level();
            world.Scripts.Execute("ai2_makeignoreplayer guard 1");   // it does not see her on its way
            var konoko = world.Player!;
            konoko.Controller.Teleport(new Vector3(-150, 0, 50));
            guard.Ai.Hear(Heard(AiSoundType.Gunshot, konoko), true);
            Step(world, 30);
            Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo), (guard.State, guard.Ai.Mode));
            var contact = guard.Ai.Knowledge.Find(konoko)!;
            var before = (guard.Ai.Clock, contact.Strength, contact.ChangedAt, guard.Ai.Alert.Level, guard.Ai.Alert.DecayTicks);

            world.Scripts.Execute(on);
            Step(world, 30);   // the run comes to a stop
            var at = guard.Character.Fighter.Position;
            Step(world, 270);
            Assert.Equal(before, (guard.Ai.Clock, contact.Strength, contact.ChangedAt, guard.Ai.Alert.Level, guard.Ai.Alert.DecayTicks));
            Assert.Equal((at, "passive", AiState.Pursuit), (guard.Character.Fighter.Position, guard.Activity, guard.State));

            world.Scripts.Execute(off);
            Step(world, 10);
            Assert.Equal((before.Clock + 10, AiState.Pursuit, CharacterPursuit.GoTo), (guard.Ai.Clock, guard.State, guard.Ai.Mode));
            Assert.Equal("pursuit GoTo", guard.Activity);
            Assert.True(guard.Character.Fighter.Position.X < at.X - 1, on);
            Assert.Equal(0, world.Log.Errors);
        }
    }

    [Fact]
    public void A_hit_by_an_attacker_deleted_before_perception_posts_no_contact()
    {
        // A hit is perceived in the next tick's Perception phase; an attacker that left the world in between (a hurt
        // script's chr_delete, here a console line) is not posted: nobody would forget it any more.
        var ally = SpawnTests.Placement(3, "ally", x: -12, team: CharacterTeam.Konoko) with { Scripts = CharacterScripts.None };
        var (world, guard) = Level(ally);
        world.Scripts.Execute("ai2_passive ally 1");
        world.Scripts.Execute("ai2_makeignoreplayer guard 1");   // it does not see her
        var attacker = world.Characters.Find(BslValue.Of("ally"))!.Fighter;
        world.Scripts.Execute("chr_animate ally KONCOMcomb_p_p_k");
        int ticks = 0;
        while (!world.Combat.Hits.Any(h => h.Attacker == attacker && h.Victim == guard.Character.Fighter && h.Damage > 0))
        {
            Assert.True(++ticks < 60, "no hit");
            world.Step();
        }
        world.Scripts.Execute("chr_delete ally");
        Step(world, 1);
        Assert.Null(guard.Ai.Knowledge.Find(attacker));
        Assert.NotEqual(AiState.Combat, guard.State);
        Assert.Equal(0, world.Log.Errors);
    }
    [Fact]
    public void A_hit_by_the_player_on_an_ai_that_ignores_her_posts_no_contact()
    {
        // Playtest 4: the level 1 hit-flash dummy (ai2_makeignoreplayer 1) fought back when Konoko hit it. The flag
        // filters every new event about the player, being hurt by her included [L]; another attacker is still felt.
        var (world, guard) = Level();
        world.Scripts.Execute("ai2_makeignoreplayer guard 1");
        var konoko = world.Player!;
        var target = guard.Character.Fighter;
        konoko.Controller.Teleport(new Vector3(-12, 0, 50));
        konoko.Controller.SetFacing(target.Controller.Facing);
        world.Scripts.Execute("chr_animate 0 KONCOMcomb_p_p_k");
        int ticks = 0;
        while (!world.Combat.Hits.Any(h => h.Attacker == konoko && h.Victim == target && h.Damage > 0))
        {
            Assert.True(++ticks < 60, "no hit");
            world.Step();
        }
        Step(world, 120);
        Assert.Null(guard.Ai.Knowledge.Find(konoko));
        Assert.Equal(AiState.Job, guard.State);
        Assert.False(guard.Fighting);
        Assert.Equal(0, world.Log.Errors);
    }
}
