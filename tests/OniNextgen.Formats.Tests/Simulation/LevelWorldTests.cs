using System.Numerics;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The level world (R-LevelOrder, R-BslModal, R-BslEvents, R-Hurt): tick order, the script host, events, modals and the state hash.</summary>
public class LevelWorldTests
{
    private static readonly string[] Phases =
        { "Timer", "Perception", "Scripts", "Doors", "Volumes", "CharacterEvents", "Objects", "Camera", "Presentation" };

    /// <summary>A fighter that punches on the given combat ticks and otherwise stands.</summary>
    private static IBrain Puncher(params int[] ticks) =>
        new DelegateBrain((w, _) => ticks.Contains(w.Tick) ? new CombatIntent(MovementIntent.None, Punch: true) : CombatIntent.None);

    private static readonly IBrain Idle = new DelegateBrain((_, _) => CombatIntent.None);

    [Fact]
    public void Phases_run_in_the_ruled_order_with_the_brains_before_the_scripts()
    {
        var log = new List<string>();
        var world = LevelWorlds.Box("func void main(void) { note(\"main\"); sleep 1; note(\"woke\"); }");
        world.Add(new RecordingSystem(log));
        world.Start();
        world.Combat.Spawn(CombatDriver.Konoko, new Vector3(100, 0, 0), 0,
            new DelegateBrain((_, _) => { log.Add("think"); return CombatIntent.None; }));
        Assert.Equal(new[] { "note main" }, log);

        world.Step();
        world.Step();
        var expected = new List<string> { "note main", "Timer", "Perception", "think" };
        expected.AddRange(Phases.Skip(2));
        expected.AddRange(new[] { "Timer", "Perception", "think", "note woke" });
        expected.AddRange(Phases.Skip(2));
        // Two fighters think each tick (the player and the logger); only the logger writes.
        Assert.Equal(expected, log);
        Assert.Equal(2, world.Tick);
    }

    [Fact]
    public void Perception_runs_after_input_and_before_the_brains_think()
    {
        var log = new List<string>();
        var world = LevelWorlds.Box();
        world.Add(new RecordingSystem(log));
        world.Add(new PerceptionProbe(world, log));
        world.Start();
        world.Combat.Spawn(CombatDriver.Konoko, new Vector3(100, 0, 0), 0,
            new DelegateBrain((_, _) => { log.Add("think"); return CombatIntent.None; }));
        // ai2_takecontrol, the last input filter, has dropped her input when the AIs perceive; a noise made between
        // ticks is handed over to them first.
        world.TakeControl = true;
        world.PlayerBrain.Input = new PlayerInput(1, 0, 0.5f);
        world.Noise.Noise(new AiNoise(AiSoundType.Gunshot, Vector3.Zero, 300, null, null, 0, AiNoiseSource.Script));
        world.Step();
        Assert.Equal(new[] { "Timer", "Perception", "input 0 heard 1", "think" }, log.Take(4));
        Assert.Equal(Phases.Skip(2), log.Skip(4));
    }

    [Fact]
    public void Main_runs_before_tick_0_at_game_time_0_and_the_player_stands_at_the_start()
    {
        var log = new List<string>();
        var world = LevelWorlds.Box("func void main(void) { note(\"main\"); }");
        world.Add(new RecordingSystem(log));
        world.Commands.Register("now", "", _ =>
        {
            log.Add($"now {world.Scripts.Now} tick {world.Tick} player {world.Player?.Name}");
            return CommandResult.Done();
        });
        world.Start();
        Assert.Equal(new[] { "note main" }, log);
        world.Scripts.Execute("now");
        Assert.Equal("now 0 tick 0 player konoko", log[^1]);

        var player = world.Player!;
        Assert.Equal((Vector3.Zero, 0f, 200, (int)CharacterTeam.Konoko), (player.Position, player.Facing, player.Health, player.Team));
        Assert.Same(world.PlayerBrain, player.Brain);
        Assert.Equal("konoko", world.NameOf(player));
        Assert.Empty(world.Scripts.Tasks);
    }

    [Fact]
    public void The_player_start_can_be_moved()
    {
        var world = LevelWorlds.World(LevelWorlds.Data(), new LevelWorldOptions { PlayerStart = (new Vector3(40, 30, -20), 1.5f) });
        world.Start();
        Assert.Equal((new Vector3(40, 0, -20), 1.5f), (world.Player!.Position, world.Player.Facing));   // put on the floor
    }

    [Fact]
    public void A_death_in_the_act_half_runs_the_hurt_and_die_scripts_in_the_character_events_phase_with_the_name()
    {
        var log = new List<string>();
        var world = LevelWorlds.Box(
            "func void hurt(string who) { note(\"hurt\"); note(who); }",
            "func void died(string who) { note(\"died\"); note(who); }");
        world.Add(new RecordingSystem(log));
        world.Start();
        world.Combat.Spawn(CombatDriver.Konoko, new Vector3(100, 0, 0), 0, Puncher(1));
        var victim = world.Combat.Spawn(CombatDriver.Konoko, new Vector3(100, 0, 12), MathF.PI, Idle, team: Teams.Syndicate, health: 4);
        world.Register(victim, "dummy", CharacterScripts.None with { Hurt = "hurt", Die = "died" });

        int steps = 0;
        while (victim.Alive && steps < 40)
        {
            log.Clear();
            world.Step();
            steps++;
        }
        Assert.Equal(8, steps);   // the jab lands on its 8th frame (HitTests)
        var expected = Phases.Take(5).Concat(new[] { "note hurt", "note dummy", "note died", "note dummy" }).Concat(Phases.Skip(5));
        Assert.Equal(expected, log);
        Assert.Equal(new[] { CharacterEventKind.Hurt, CharacterEventKind.Died }, world.Combat.CharacterEvents.Select(e => e.Kind));
        Assert.All(world.Combat.CharacterEvents, e => Assert.Same(victim, e.Fighter));

        log.Clear();
        world.Step();
        Assert.Empty(world.Combat.CharacterEvents);   // cleared by the next tick's think
        Assert.Equal(Phases, log);
    }

    [Fact]
    public void A_death_between_ticks_or_after_the_fight_runs_its_die_script_on_the_next_tick()
    {
        // A console line (or --exec) between ticks, a countdown function or a die script can kill: the death is not
        // lost with the next tick's think but handled in that tick's character events.
        var first = SpawnTests.Placement(2, "first") with { Scripts = CharacterScripts.None with { Die = "died_first" } };
        var second = SpawnTests.Placement(3, "second", x: 40) with { Scripts = CharacterScripts.None with { Die = "died_second" } };
        var log = new List<string>();
        var world = LevelWorlds.World(LevelWorlds.Data(new[]
        {
            "func void main(void)\n{\nai2_spawn first\nai2_spawn second\n}\n" +
            "func void died_first(string who)\n{\nnote(who)\nchr_set_health second 0\n}\n" +
            "func void died_second(string who)\n{\nnote(who)\n}",
        }, placements: new[] { LevelWorlds.Player(), first, second }));
        world.Add(new RecordingSystem(log, "-"));
        world.Start();
        world.Step();
        world.Scripts.Execute("chr_set_health first 0");
        Assert.DoesNotContain("note first", log);
        world.Step();
        Assert.Contains("note first", log);
        Assert.DoesNotContain("note second", log);
        Assert.False(world.Characters.Find(BslValue.Of("second"), includeDead: true)!.Fighter.Alive);
        world.Step();
        Assert.Contains("note second", log);
        Assert.Equal(new[] { CharacterEventKind.Died }, world.Combat.CharacterEvents.Select(e => e.Kind));
        world.Step();
        Assert.Empty(world.Combat.CharacterEvents);
        Assert.Single(log, l => l == "note first");
        Assert.Single(log, l => l == "note second");
    }

    [Fact]
    public void The_hurt_script_runs_once_per_character()
    {
        var log = new List<string>();
        var world = LevelWorlds.Box("func void hurt(string who) { note(who); }");
        world.Add(new RecordingSystem(log, "-"));
        world.Start();
        world.Combat.Spawn(CombatDriver.Konoko, new Vector3(100, 0, 0), 0, Puncher(1));
        var victim = world.Combat.Spawn(CombatDriver.Konoko, new Vector3(100, 0, 12), MathF.PI, Idle, team: Teams.Syndicate);
        world.Combat.Spawn(CombatDriver.Konoko, new Vector3(100, 0, 24), MathF.PI, Puncher(30), team: Teams.TCTF);
        world.Register(victim, "dummy", CharacterScripts.None with { Hurt = "hurt" });
        int hurts = 0;
        for (int i = 0; i < 120; i++)
        {
            world.Step();
            hurts += world.Combat.CharacterEvents.Count(e => e.Kind == CharacterEventKind.Hurt);
        }
        Assert.Equal((1, 192), (hurts, victim.Health));   // two hits, one Hurt event (the fighter raises it once, R-Hurt)
        Assert.Single(log, l => l == "note dummy");
    }

    [Fact]
    public void Events_pass_the_name_or_none_and_a_function_whose_parameter_is_not_a_string_does_not_run()
    {
        var log = new List<string>();
        var world = LevelWorlds.Box(
            "func void named(string who) { note(who); }",
            "func void by_index(int char_index) { note(\"ran\"); }",
            "func void bare(void) { note(\"bare\"); }");
        world.Add(new RecordingSystem(log));
        world.Start();
        world.RunEvent("named", world.Player);
        world.RunEvent("named", null);
        world.RunEvent("bare", world.Player);
        world.RunEvent("", world.Player);   // no script set: nothing
        Assert.Equal(new[] { "note konoko", "note none", "note bare" }, log);
        Assert.Equal(0, world.Log.Errors);

        // you_win(int char_index) in ten level folders: an event's name does not match an int, so it does not run.
        world.RunEvent("by_index", world.Player);
        Assert.Equal(3, log.Count);
        Assert.Equal(1, world.Log.Errors);

        // A function the data names but the scripts lack is a missing object, not an error (R-MissingIds).
        world.RunEvent("missing", null);
        Assert.Equal(1, world.Log.Errors);
        Assert.Equal(1, world.Log.MissingObjects["function missing"]);
    }

    [Fact]
    public void While_a_modal_screen_is_open_nothing_steps_and_dismissing_it_resumes_its_task_at_once()
    {
        var log = new List<string>();
        var world = LevelWorlds.Box("func void main(void) { note(\"a\"); show(\"page\"); note(\"b\"); sleep 1; note(\"c\"); }");
        world.Add(new RecordingSystem(log));
        world.Commands.Register("show", "name:string", c =>
        {
            if (c.IsRetry) return CommandResult.Done();
            world.OpenModal(new ModalScreen(ModalKind.TextConsole, c.Str(0), c.Task));
            return CommandResult.Stall;
        });
        world.Start();
        Assert.Equal(new[] { "note a" }, log);
        Assert.Equal((ModalKind.TextConsole, "page"), (world.Modal!.Kind, world.Modal.Name));

        var hash = world.StateHash();
        for (int i = 0; i < 5; i++) world.Step();
        Assert.Equal((0, 1), (world.Tick, log.Count));
        Assert.Equal(hash, world.StateHash());

        world.DismissModal();
        Assert.Null(world.Modal);
        Assert.Equal(new[] { "note a", "note b" }, log);
        world.Step();
        world.Step();   // main ran at game time 0: its sleep 1 ends in tick 1
        Assert.Equal(new[] { "note a", "note b" }.Concat(Phases).Concat(new[] { "Timer", "Perception", "note c" }).Concat(Phases.Skip(2)), log);
        Assert.Equal(2, world.Tick);
    }

    [Fact]
    public void Auto_dismissed_modals_resume_their_task_at_the_next_step()
    {
        var log = new List<string>();
        var world = LevelWorlds.World(
            LevelWorlds.Data(new[] { "func void main(void) { show(\"page\"); note(\"after\"); }" }),
            new LevelWorldOptions { AutoDismissModals = true });
        world.Add(new RecordingSystem(log));
        world.Commands.Register("show", "name:string", c =>
        {
            if (c.IsRetry) return CommandResult.Done();
            world.OpenModal(new ModalScreen(ModalKind.Splash, c.Str(0), c.Task));
            return CommandResult.Stall;
        });
        world.Start();
        Assert.NotNull(world.Modal);
        world.Step();
        Assert.Null(world.Modal);
        Assert.Equal(new[] { "note after" }.Concat(Phases), log);
        Assert.Equal(1, world.Tick);
    }

    [Fact]
    public void Without_scripts_neither_main_nor_events_run()
    {
        var log = new List<string>();
        var world = LevelWorlds.World(
            LevelWorlds.Data(new[] { "func void main(void) { note(\"main\"); }", "func void named(string who) { note(who); }" }),
            new LevelWorldOptions { Scripts = false });
        world.Add(new RecordingSystem(log));
        world.Start();
        world.RunEvent("named", world.Player);
        world.Step();
        Assert.Equal(Phases, log);
        Assert.Empty(world.Scripts.Tasks);
        Assert.Empty(world.Scripts.FunctionNames);
        Assert.NotNull(world.Player);
    }

    [Fact]
    public void The_state_hash_repeats_for_identical_runs_and_changes_with_one_input()
    {
        const string script = "var int n = 0;\nfunc void main(void) { sleep 10; n = 1; }";
        ulong Run(PlayerInput? first)
        {
            var world = LevelWorlds.Box(script);
            world.Start();
            for (int i = 0; i < 30; i++)
            {
                world.PlayerBrain.Input = i == 0 && first is { } input ? input : default;
                world.Step();
            }
            return world.StateHash();
        }

        Assert.Equal(Run(null), Run(null));
        Assert.NotEqual(Run(null), Run(new PlayerInput(1, 0, 0)));

        var a = LevelWorlds.Box(script);
        a.Start();
        var before = a.StateHash();
        for (int i = 0; i < 10; i++) a.Step();
        Assert.NotEqual(before, a.StateHash());   // the tick and the sleeping task's state are in it
    }

    [Fact]
    public void State_hash_covers_melee_state_and_tokens()
    {
        // 5b-3 (Global Constraints "Deterministic 60 Hz world"): two guards fight Konoko hand to hand; two identical runs hash
        // alike, and worlds that differ only in one AI's melee memory (a technique's repeat timer) or only in the attack
        // tokens hash differently.
        LevelWorld Fight()
        {
            var world = LevelWorlds.World(MeleeSamples.Gang(2));
            world.Start();
            for (int i = 0; i < 240; i++) world.Step();
            return world;
        }
        var (a, b) = (Fight(), Fight());
        Assert.Equal(a.StateHash(), b.StateHash());
        var brain = (ScriptedBrain)b.Characters.Find(BslValue.Of("g0"))!.Brain;
        Assert.True(brain.Ai.InMelee);
        brain.Melee.Memory.Aborted(brain.Melee.Kit!.Actions[1], b.Tick + 1000);
        Assert.NotEqual(a.StateHash(), b.StateHash());

        var (c, d) = (Fight(), Fight());
        d.Combat.MeleeTokens.Join(d.Player!, d.Characters.Find(BslValue.Of("g1"))!.Fighter);
        Assert.NotEqual(c.StateHash(), d.StateHash());
    }

    [Fact]
    public void Think_then_act_is_one_combat_step()
    {
        var (one, a1, b1) = CombatDriver.Duel(12);
        var (two, a2, b2) = CombatDriver.Duel(12);
        one.Press(a1, punch: true);
        two.Press(a2, punch: true);
        for (int i = 0; i < 40; i++)
        {
            one.World.Step();
            two.World.Think();
            two.World.Act();
        }
        Assert.Equal((a1.Position, b1.Position, b1.Health), (a2.Position, b2.Position, b2.Health));
        Assert.Equal(196, b2.Health);
    }

    [Fact]
    public void A_fighter_added_between_think_and_act_waits_for_its_first_think()
    {
        var d = new CombatDriver();
        d.World.Think();
        var late = d.Add(Vector3.Zero, 0);
        d.Hold(late, new CombatIntent(new MovementIntent(new Vector2(0, 1))));
        d.World.Act();
        Assert.Equal(Vector3.Zero, late.Position);
        d.World.Step();
        Assert.NotEqual(Vector3.Zero, late.Position);
    }

    [Fact]
    public void Systems_are_found_by_type_and_hashed()
    {
        var world = LevelWorlds.Box();
        var log = new List<string>();
        var system = new RecordingSystem(log);
        world.Add(system);
        Assert.Same(system, world.System<RecordingSystem>());
        Assert.Contains(system, world.Systems);
        Assert.Throws<InvalidOperationException>(() => world.System<OtherSystem>());
    }

    [Fact]
    public void Navigation_steps_right_after_the_doors()
    {
        var world = LevelWorlds.Box();
        var systems = world.Systems.ToList();
        Assert.Same(world.Nav, world.System<NavSystem>());
        Assert.Equal(systems.IndexOf(world.Doors) + 1, systems.IndexOf(world.Nav));
    }

    /// <summary>Logs the player's input and the noises handed over, in the Perception phase.</summary>
    private sealed class PerceptionProbe(LevelWorld world, List<string> log) : ILevelSystem
    {
        public void Register(CommandRegistry commands) { }

        public void Step(LevelPhase phase)
        {
            if (phase == LevelPhase.Perception) log.Add($"input {world.PlayerBrain.Input.Forward} heard {world.Noise.Heard.Count}");
        }

        public void Hash(StateHasher hasher) { }
    }

    private sealed class OtherSystem : ILevelSystem
    {
        public void Register(CommandRegistry commands) { }
        public void Step(LevelPhase phase) { }
        public void Hash(StateHasher hasher) { }
    }
}
