using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using T = OniNextgen.Formats.Templates.AnimationType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The alarm state (ai.md §4.4, R-Alarm; ruling "The alarm state").</summary>
public class AlarmStateTests
{
    /// <summary>A 100 × 4-cell hall; alarm console 4 at x 380; a Syndicate runner at x 8 sent to it (Konoko far away, unseen).</summary>
    private static (LevelWorld World, ScriptedBrain Runner) Run()
    {
        var hall = NavWorlds.FromMap(4, Enumerable.Repeat(new string('.', 100), 4).ToArray());
        var console = ConsoleTests.Facing(7000, 4, 380, 12, ConsoleFlags.InitialActive | ConsoleFlags.IsAlarm, true);
        var (world, runner) = AlarmTests.Runner(hall, new Vector3(8, 0, 6), new[] { console }, team: CharacterTeam.Syndicate);
        Assert.True(world.Scripts.Execute("ai2_doalarm runner 4").Ok);
        world.Step();
        Assert.Equal(AiState.Alarm, runner.State);
        return (world, runner);
    }

    /// <summary>The run has ended at the console: its use plays out (the console's hold), then the console is used.</summary>
    private static void AssertUsed(LevelWorld world, int id)
    {
        var console = world.Consoles.WithId(id).Single();
        for (int i = 0; i < 300 && console.Ready; i++) world.Step();
        Assert.False(console.Ready);
    }

    [Fact]
    public void Damage_past_the_threshold_fights_back_for_the_fight_timer_then_resumes_the_run()
    {
        var (world, runner) = Run();
        var her = world.Player!;
        her.Controller.Teleport(runner.Character.Fighter.Position + new Vector3(30, 0, 0));
        var alarm = runner.Ai.Profile.Combat.Alarm;
        Assert.Equal((80f, 0f, 30, 360), (alarm.EnemyIgnoreDistance, alarm.EnemyAttackDistance, alarm.DamageThreshold, alarm.FightTimer));
        runner.Ai.TookDamage(her, 10);
        runner.Ai.TookDamage(her, 10);
        world.Step();
        Assert.Equal(AiState.Alarm, runner.State);
        Assert.Equal(20, runner.Ai.AlarmDamage);
        runner.Ai.TookDamage(her, 10);
        world.Step();
        Assert.Equal(AiState.Combat, runner.State);
        Assert.Same(her, runner.Ai.CombatTarget);
        Assert.NotNull(runner.Alarm);                       // the run is kept
        Assert.True(runner.Ai.AlarmRunning);
        int fightEnds = runner.Ai.AlarmFightUntil;
        for (int i = 0; i < alarm.FightTimer - 5; i++) world.Step();
        Assert.Equal(AiState.Combat, runner.State);
        for (int i = 0; i < 10; i++) world.Step();
        Assert.Equal(AiState.Alarm, runner.State);
        Assert.Equal(0, runner.Ai.AlarmDamage);
        for (int i = 0; i < 1200 && runner.Alarm is not null; i++) world.Step();
        AssertUsed(world, 4);   // it got there and used it
    }

    [Fact]
    public void A_hostile_beyond_the_ignore_distance_changes_only_the_alert()
    {
        var (world, runner) = Run();
        var her = world.Player!;
        her.Controller.Teleport(runner.Character.Fighter.Position + new Vector3(150, 0, 0));
        for (int i = 0; i < 120; i++) world.Step();
        Assert.Equal(AiState.Alarm, runner.State);
        Assert.True(runner.Ai.Alert.Level >= CharacterAlert.High);
    }

    [Fact]
    public void Knocked_down_it_gets_up_and_runs_on()
    {
        var (world, runner) = Run();
        for (int i = 0; i < 30; i++) world.Step();
        var self = runner.Character.Fighter;
        self.Controller.TryStart(T.KnockdownHead, force: true);
        for (int i = 0; i < 600 && runner.Alarm is not null; i++) world.Step();
        Assert.Null(runner.Alarm);
        AssertUsed(world, 4);
    }

    [Fact]
    public void Three_path_errors_re_plan_and_the_fourth_gives_up()
    {
        // The door locks after the run starts: each plan fails at once; after two errors it opens again and the run goes on.
        var nav = NavWorlds.FromMap(4,
            "............D............",
            "............D............",
            "............D............",
            "............D............");
        var console = ConsoleTests.Facing(7000, 6, 88, 10, ConsoleFlags.InitialActive | ConsoleFlags.IsAlarm, true);
        var (world, runner) = AlarmTests.Runner(nav, new Vector3(8, 0, 6), new[] { console },
            new[] { NavWorlds.Door(1, new Vector3(48, 0, 6), yaw: 90, radius: 5) });
        world.Scripts.Execute("ai2_doalarm runner 6");
        world.Step();
        world.Scripts.Execute("door_lock 1");
        for (int i = 0; i < 2 * ScriptedBrain.RouteRetryTicks + 10 && runner.AlarmErrors < 2; i++) world.Step();
        Assert.Equal(2, runner.AlarmErrors);
        Assert.NotNull(runner.Alarm);
        Assert.Empty(world.Brains.PathErrors);
        world.Scripts.Execute("door_unlock 1");
        for (int i = 0; i < 900 && runner.Alarm is not null; i++) world.Step();
        AssertUsed(world, 6);
        Assert.Empty(world.Brains.PathErrors);
    }

    [Fact]
    public void A_console_used_by_someone_else_ends_the_run()
    {
        var (world, runner) = Run();
        world.Consoles.Activate(world.Consoles.WithId(4).Single(), world.Player);
        world.Step();
        world.Step();
        Assert.Null(runner.Alarm);
        Assert.Equal(AiState.Job, runner.State);
    }

    [Fact]
    public void A_no_gun_alarm_runner_fighting_back_does_not_run_off_at_once()
    {
        // No-gun RunForAlarm through the brain: its first run comes from its combat body; hurt, the fight lasts its timer
        // and does not start the run again.
        var profile = CombatProfile.BuiltIn with { NoGun = NoGunBehavior.RunForAlarm, MeleeOverride = MeleeOverride.None };
        var (world, guard, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 30), combat: profile, particles: WeaponClasses.Library());
        int runs = 0;
        brain.Ai.StartAlarm = () => ++runs > 0;
        world.Step();
        Assert.Equal((1, AiState.Alarm), (runs, brain.State));
        brain.Ai.TookDamage(world.Player!, 30);
        Assert.Equal(AiState.Combat, brain.State);
        for (int i = 0; i < 60; i++) world.Step();
        Assert.Equal((1, AiState.Combat), (runs, brain.State));
    }

    [Fact]
    public void A_real_hit_counts_towards_the_threshold_and_the_friend_s_does_not()
    {
        // AiSystem's wiring: a landed jab reaches TookDamage.
        var (world, runner) = Run();
        var self = runner.Character.Fighter;
        for (int i = 0; i < 6 && runner.Ai.AlarmDamage == 0; i++)
        {
            AiFights.Jab(world, self);
            for (int t = 0; t < 40 && runner.Ai.AlarmDamage == 0; t++) world.Step();
        }
        Assert.True(runner.Ai.AlarmDamage > 0);
    }

    [Fact]
    public void The_give_up_clock_counts_neither_a_fight_back_nor_passivity()
    {
        // Review M7: a run that stood passive, then fought for a while, still has its 1,200 ticks of running.
        var (world, runner) = Run();
        world.Scripts.Execute("ai2_passive runner 1");
        for (int i = 0; i < ScriptedBrain.AlarmGiveUpTicks + 10; i++) world.Step();
        world.Scripts.Execute("ai2_passive runner 0");
        world.Step();
        Assert.NotNull(runner.Alarm);
        var her = world.Player!;
        her.Controller.Teleport(runner.Character.Fighter.Position + new Vector3(30, 0, 0));
        runner.Ai.TookDamage(her, 30);
        for (int i = 0; i < ScriptedBrain.AlarmGiveUpTicks + 10 && runner.State == AiState.Combat; i++)
        {
            her.Controller.Teleport(runner.Character.Fighter.Position + new Vector3(30, 0, 0));
            world.Step();
        }
        Assert.NotNull(runner.Alarm);
    }

    [Fact]
    public void Path_errors_re_plan_three_times_a_while_apart_then_give_up()
    {
        // Review M6: not all at once, so a door shut for a moment does not end the run.
        var nav = NavWorlds.FromMap(4,
            "............D............",
            "............D............",
            "............D............",
            "............D............");
        var console = ConsoleTests.Facing(7000, 6, 88, 10, ConsoleFlags.InitialActive | ConsoleFlags.IsAlarm, true);
        var (world, runner) = AlarmTests.Runner(nav, new Vector3(8, 0, 6), new[] { console },
            new[] { NavWorlds.Door(1, new Vector3(48, 0, 6), yaw: 90, radius: 5) });
        world.Scripts.Execute("ai2_doalarm runner 6");
        world.Step();
        world.Scripts.Execute("door_lock 1");
        int at3 = -1, gave = -1;
        for (int i = 0; i < 400 && gave < 0; i++)
        {
            world.Step();
            if (at3 < 0 && runner.AlarmErrors == 3) at3 = i;
            if (runner.Alarm is null) gave = i;
        }
        Assert.True(at3 >= 2 * ScriptedBrain.RouteRetryTicks, $"third error at {at3}");
        Assert.True(gave >= at3 + ScriptedBrain.RouteRetryTicks, $"gave up at {gave}");
        Assert.Equal(new[] { "nopath runner alarm 6 #1" }, world.Brains.PathErrors);
    }
}
