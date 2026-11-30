using System.Numerics;
using System.Reflection;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Saves.State;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Game.Saves;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves;

public class AutosaveTests
{
    private static LevelWorld Calm()
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void) { }" }));
        world.Start();
        for (int i = 0; i < 5; i++) world.Step();
        return world;
    }

    [Fact]
    public void A_calm_world_can_autosave()
    {
        Assert.True(AutosaveRules.CanAutosave(Calm()));
    }

    /// <summary>Spec §5.1, one condition at a time: each must alone refuse. Each change is checked to have made its state, so a refusal is the condition's.</summary>
    [Fact]
    public void Each_condition_of_can_autosave_refuses_alone()
    {
        void Refuses(Action<LevelWorld> make)
        {
            var world = Calm();
            Assert.True(AutosaveRules.CanAutosave(world));
            make(world);
            Assert.False(AutosaveRules.CanAutosave(world));
        }
        void Run(LevelWorld w, string line) => Assert.True(w.Scripts.Execute(line).Ok, line);
        Refuses(w => w.Outcome = LevelOutcome.Lost);
        Refuses(w => w.OpenModal(new ModalScreen(ModalKind.Splash, "x", null)));
        Refuses(w =>
        {
            Run(w, "begin_cutscene");   // as the levels do it: with the letterbox and her input off as well
            Assert.True(w.Cutscene.InCutscene);
        });
        Refuses(w =>
        {
            // The cutscene flag alone: begin_cutscene also raises the letterbox and takes her input, which would refuse without it.
            Set(w.Cutscene, "InCutscene", true);
            Assert.False(w.Cutscene.LetterboxOn || w.Cutscene.Fading || w.Cutscene.Skipping || !w.InputLock.InputEnabled);
        });
        Refuses(w => Set(w.Cutscene, "Skipping", true));
        Refuses(w =>
        {
            // A neutral speaking to her (NeutralTalk's session at a line): no short script brings one about in this world.
            var session = typeof(NeutralTalk).GetNestedType("Session", BindingFlags.NonPublic)!;
            object talk = Activator.CreateInstance(session, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new object?[] { null, null, Vector2.Zero }, null)!;
            Set(talk, "Line", 0);
            Set(w.Neutrals, "_session", talk);
            Assert.True(w.Neutrals.Talking);
            Assert.False(w.Sound.DialoguePlaying);
        });
        Refuses(w =>
        {
            Run(w, "cutscene_sync mark");
            Run(w, "letterbox 1");
            Assert.True(w.Cutscene.LetterboxOn);
            Assert.False(w.Cutscene.InCutscene);
        });
        Refuses(w =>
        {
            Run(w, "fade_out 0 0 0 30");
            Assert.True(w.Cutscene.Fading);
        });
        Refuses(w => w.InputLock.InputEnabled = false);
        Refuses(w => w.TakeControl = true);
        Refuses(w => w.Player!.Driver = new DelegateBrain((_, _) => CombatIntent.None));
        Refuses(w => w.Player!.SetHealth((int)(w.Player!.MaxHealth * 0.24f)));
        Refuses(w =>
        {
            Run(w, "timer_start 30 nothing");
            Assert.NotNull(w.Flow.TimerTicksLeft);
        });
        Refuses(w => Set(w.Player!.Controller, "OnFloor", false));
        Refuses(w =>
        {
            Set(w.Player!.Controller, "ScriptLockLeft", 10);
            Assert.True(w.Player!.Controller.ScriptLocked);
        });
        Refuses(w => Set(w.Player!.Attacks, "Pending", new AttackPress(false, default, false, w.Tick)));
        Refuses(w =>
        {
            Set(w.Sound, "_line", "a line");
            Set(w.Sound, "_lineEnds", w.Tick + 600);
            Assert.True(w.Sound.DialoguePlaying);
        });
        Refuses(w =>
        {
            var enemy = w.Combat.Spawn(w.Data.Setups[LevelWorlds.PlayerClass], new Vector3(50, 0, 0), 0, IdleBrain.Instance, team: Teams.Syndicate);
            var cls = Shot();
            w.Combat.Particles.Allocate(99, cls, slot: false).Shooter = enemy;
        });

        Refuses(w =>
        {
            // Thrown: her animation a throw's target one (her own set has them), the thrower an enemy.
            var enemy = w.Combat.Spawn(w.Data.Setups[LevelWorlds.PlayerClass], new Vector3(50, 0, 0), 0, IdleBrain.Instance, team: Teams.Syndicate);
            var her = w.Player!;
            Set(her.Controller, "Animation", her.Moves.Animations.First(a => a.Has(AnimationFlags.ThrowTarget)));
            Set(her, "_thrownBy", enemy);
            Assert.Same(enemy, her.ThrownBy);
            Assert.True(her.Controller.OnFloor && !her.Controller.ScriptLocked && her.Attacks.Pending is null);
        });

        var (fight, _, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 30));
        for (int i = 0; i < 600 && brain.Ai.Awareness != AiAwareness.Alerted; i++) fight.Step();
        Assert.Equal(AiAwareness.Alerted, brain.Ai.Awareness);
        Assert.False(AutosaveRules.CanAutosave(fight));
        // The same guard made passive, with nothing else changed: it no longer refuses, so the refusal above was the threat's.
        Assert.True(fight.Scripts.Execute("ai2_passive guard 1").Ok);
        Assert.True(AutosaveRules.CanAutosave(fight));
    }

    /// <summary>An AI hunting her below Alerted (Pursuit, its focus on her, Suspicious): the threat's second branch. It comes about by itself when she leaves its sight.</summary>
    [Fact]
    public void An_ai_pursuing_her_below_alerted_refuses()
    {
        var (world, _, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 30));
        AiFights.RunUntil(world, () => brain.State == AiState.Combat, 600);
        world.Player!.Controller.Teleport(new Vector3(600, 0, -1400));
        AiFights.RunUntil(world, () => brain.State == AiState.Pursuit, 1200);
        Assert.Same(world.Player, brain.Ai.Focus?.Character);
        Assert.NotEqual(AiAwareness.Alerted, brain.Ai.Awareness);
        Assert.False(AutosaveRules.CanAutosave(world));
        Assert.True(world.Scripts.Execute("ai2_passive guard 1").Ok);
        Assert.True(AutosaveRules.CanAutosave(world));
    }

    /// <summary>Spec §5.1's "no hostile particle in flight" for turrets: their shots have no shooter, so an active turret on her refuses by itself.</summary>
    [Fact]
    public void A_turret_aiming_at_her_refuses()
    {
        var world = OniNextgen.Formats.Tests.Saves.State.SystemStateTests.Hazards("turret_activate 1");
        var turret = world.Turrets.All[0];
        AiFights.RunUntil(world, () => turret.Target == world.Player, 600);
        Assert.False(AutosaveRules.CanAutosave(world));
        // Each half alone: aimed at her not yet firing, and firing with no target of hers (at someone else, or a last burst).
        bool firing = turret.Firing;
        Set(turret, "Firing", false);
        Assert.False(AutosaveRules.CanAutosave(world));
        Set(turret, "Target", null);
        Set(turret, "Firing", true);
        Assert.False(AutosaveRules.CanAutosave(world));
        // Its shot still in flight once it neither aims at her nor fires: a turret's shots have no shooter. A damaging particle with no shooter that
        // is not a turret's (the levels' fire, a placed charge) does not refuse.
        Set(turret, "Firing", false);
        var hurts = ParticleClasses.Library(ParticleClasses.New("hurts").On(ParticleEvent.HitCharacter, ParticleActionType.DamageChar, ParticleClasses.I(10)).Build()).Find("hurts")!;
        var shot = world.Combat.Particles.Allocate(99, hurts, slot: false);
        Assert.Null(shot.Shooter);
        Assert.True(AutosaveRules.CanAutosave(world));
        Set(shot, "Parent", turret.Slots.First(p => p is not null));
        Assert.False(AutosaveRules.CanAutosave(world));
        Set(shot, "Parent", null);
        Set(turret, "Target", world.Player);
        Set(turret, "Firing", firing);
        Assert.True(world.Scripts.Execute("turret_deactivate 1").Ok);
        AiFights.RunUntil(world, () => AutosaveRules.CanAutosave(world), 600);
        Assert.False(turret.Active);
    }

    /// <summary>A shot of her own, or of a friend, is no threat: only a hostile shooter's particle refuses.</summary>
    [Fact]
    public void Her_own_particle_in_flight_does_not_refuse()
    {
        var world = Calm();
        var cls = Shot();
        world.Combat.Particles.Allocate(99, cls, slot: false).Shooter = world.Player;
        Assert.True(AutosaveRules.CanAutosave(world));
    }

    /// <summary>A mark a hostile shot left on a wall keeps its shooter for as long as it fades: it is not in flight, and must not refuse every save after it.</summary>
    [Fact]
    public void A_hostile_shot_s_decal_does_not_refuse()
    {
        var world = Calm();
        var enemy = world.Combat.Spawn(world.Data.Setups[LevelWorlds.PlayerClass], new Vector3(50, 0, 0), 0, IdleBrain.Instance, team: Teams.Syndicate);
        var cls = Shot();
        var decal = world.Combat.Particles.Allocate(99, cls, slot: false);
        decal.Shooter = enemy;
        Assert.False(AutosaveRules.CanAutosave(world));   // in flight, it refuses
        Set(decal, "IsImpactDecal", true);
        Assert.True(AutosaveRules.CanAutosave(world));
    }

    /// <summary>A class whose particle hurts a character it hits.</summary>
    private static ParticleClass Shot() =>
        ParticleClasses.Library(ParticleClasses.New("shot").On(ParticleEvent.HitCharacter, ParticleActionType.DamageChar, ParticleClasses.I(10)).Build()).Find("shot")!;

    /// <summary>
    /// Play-through 6, level 19: an enemy's harmless particle (its weapon's glow: no damage, no emitter that leads to any) does not refuse; it refused
    /// every save of the level while the Mercury Bow snipers lived. A harmless shell whose emitter makes a damaging particle still does.
    /// </summary>
    [Fact]
    public void A_hostile_s_harmless_particle_does_not_refuse_but_a_shell_of_a_shot_does()
    {
        var world = Calm();
        var enemy = world.Combat.Spawn(world.Data.Setups[LevelWorlds.PlayerClass], new Vector3(50, 0, 0), 0, IdleBrain.Instance, team: Teams.Syndicate);
        var library = ParticleClasses.Library(
            ParticleClasses.New("glow").Life(0.5f).Build(),
            ParticleClasses.New("shot").On(ParticleEvent.HitCharacter, ParticleActionType.DamageChar, ParticleClasses.I(10)).Build(),
            ParticleClasses.Shell("shell", "shot"));
        var glow = world.Combat.Particles.Allocate(99, library.Find("glow")!, slot: false);
        glow.Shooter = enemy;
        Assert.True(AutosaveRules.CanAutosave(world));
        var shell = world.Combat.Particles.Allocate(100, library.Find("shell")!, slot: false);
        shell.Shooter = enemy;
        Assert.Equal("shot", AutosaveRules.Refusal(world));
    }

    /// <summary>A private setter or field, for a state no short script brings about alone.</summary>
    private static void Set(object owner, string name, object? value)
    {
        const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        if (owner.GetType().GetProperty(name, All) is { } property) property.SetValue(owner, value);
        else owner.GetType().GetField(name, All)!.SetValue(owner, value);
    }

    [Fact]
    public void Exactly_a_quarter_of_her_health_may_save()
    {
        var world = Calm();
        world.Player!.SetHealth((int)MathF.Ceiling(world.Player.MaxHealth * AutosaveRules.HealthFloor));
        Assert.True(AutosaveRules.CanAutosave(world));
        world.Player!.SetHealth(world.Player.Health - 1);
        Assert.False(AutosaveRules.CanAutosave(world));
    }

    [Fact]
    public void The_first_safe_tick_is_the_level_start_save_and_only_once()
    {
        var p = new AutosavePolicy();
        Assert.Null(p.Ask(0, safe: false, won: false));
        Assert.Equal(AutosaveKind.LevelStart, p.Ask(1, safe: true, won: false));
        Assert.Null(p.Ask(2, safe: true, won: false));
    }

    [Fact]
    public void A_due_save_waits_for_a_safe_tick_and_two_dues_make_one_save()
    {
        var p = new AutosavePolicy();
        p.Ask(1, true, false);
        p.ScriptDue();
        Assert.Null(p.Ask(100, safe: false, won: true));
        Assert.Equal(AutosaveKind.Script, p.Ask(101, safe: true, won: true));
        Assert.Null(p.Ask(102, safe: true, won: false));
    }

    [Fact]
    public void Script_saves_ignore_the_sixty_seconds_and_a_won_fight_does_not()
    {
        var p = new AutosavePolicy();
        p.Ask(1, true, false);
        Assert.Null(p.Ask(2, safe: true, won: true));
        p.ScriptDue();
        Assert.Equal(AutosaveKind.Script, p.Ask(3, safe: true, won: false));
        Assert.Null(p.Ask(3 + AutosaveRules.MinTicksApart - 1, safe: true, won: true));
        Assert.Equal(AutosaveKind.FightWon, p.Ask(3 + AutosaveRules.MinTicksApart, safe: true, won: true));
    }

    [Fact]
    public void A_restore_makes_no_start_save_and_counts_the_distance_from_its_tick()
    {
        var p = new AutosavePolicy();
        p.Restored(5000);
        Assert.Null(p.Ask(5001, safe: true, won: true));
        Assert.Equal(AutosaveKind.FightWon, p.Ask(5000 + AutosaveRules.MinTicksApart, safe: true, won: true));
    }

    [Fact]
    public void A_save_due_when_the_level_ends_is_dropped()
    {
        var world = Calm();
        world.Outcome = LevelOutcome.Won;
        var p = new AutosavePolicy();
        p.ScriptDue();
        Assert.Null(p.Ask(world.Tick, AutosaveRules.CanAutosave(world), false));
    }

    /// <summary>The policy is per world: <c>PlayMode.Start</c> makes a new one. One kept for the session would save no later level's start.</summary>
    [Fact]
    public void A_new_level_gets_its_start_save_from_a_new_policy()
    {
        var session = new AutosavePolicy();
        Assert.Equal(AutosaveKind.LevelStart, session.Decide(Calm()));
        var next = Calm();
        Assert.Null(session.Decide(next));
        Assert.Equal(AutosaveKind.LevelStart, new AutosavePolicy().Decide(next));
    }

    [Fact]
    public void Decide_takes_a_script_save_from_the_level_and_spends_a_won_fight_only_on_a_save()
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void) { }" }));
        world.Start();
        for (int i = 0; i < 5; i++) world.Step();
        var policy = new AutosavePolicy();
        Assert.Equal(AutosaveKind.LevelStart, policy.Decide(world));
        Assert.Null(policy.Decide(world));
        world.Scripts.Execute("save_game 1");
        Assert.True(world.Flow.SaveDue);
        Assert.Equal(AutosaveKind.Script, policy.Decide(world));
        Assert.False(policy.ScriptPending);
        Assert.False(world.Flow.SaveDue);
    }

    /// <summary>A script's save at an unsafe moment waits, kept by the policy, for the first safe tick.</summary>
    [Fact]
    public void A_script_save_in_a_cutscene_waits_for_its_end()
    {
        var world = Calm();
        var policy = new AutosavePolicy();
        Assert.Equal(AutosaveKind.LevelStart, policy.Decide(world));
        Assert.True(world.Scripts.Execute("begin_cutscene").Ok);
        world.Scripts.Execute("save_game 1");
        world.Step();
        Assert.Null(policy.Decide(world));
        Assert.True(policy.ScriptPending);
        Assert.True(world.Flow.SaveDue);   // still the world's, and saved, until a save is taken
        Assert.True(world.Scripts.Execute("end_cutscene").Ok);
        world.Step();
        Assert.Equal(AutosaveKind.Script, policy.Decide(world));
        Assert.False(policy.ScriptPending);
    }

    /// <summary>A script's save still waiting when the world is saved (a quit's suspend save) is made after the restore: the due is the world's, and saved.</summary>
    [Fact]
    public void A_script_save_pending_at_a_suspend_save_is_made_after_continue()
    {
        var world = Calm();
        Assert.Equal(AutosaveKind.LevelStart, new AutosavePolicy().Decide(world));
        Assert.True(world.Scripts.Execute("begin_cutscene").Ok);
        world.Scripts.Execute("save_game 1");
        world.Step();
        var session = new AutosavePolicy();
        session.Restored(0);
        Assert.Null(session.Decide(world));   // refused: a cutscene
        var suspend = Snapshot.Parse(world.Capture("test").ToBytes());
        var continued = LevelWorlds.World(world.Data);
        continued.Restore(suspend);
        var policy = new AutosavePolicy();
        policy.Restored(continued.Tick);
        Assert.True(continued.Flow.SaveDue);
        Assert.True(continued.Scripts.Execute("end_cutscene").Ok);
        continued.InputLock.InputEnabled = true;
        continued.Step();
        Assert.Equal(AutosaveKind.Script, policy.Decide(continued));
        Assert.False(continued.Flow.SaveDue);
    }

    /// <summary>The watch's quiet count is in the hash: two worlds apart only there must hash apart.</summary>
    [Fact]
    public void The_watch_s_quiet_count_is_hashed()
    {
        var a = Calm();
        ulong before = a.StateHash();
        Set(Watch(a), "_quietFor", 7);
        Assert.NotEqual(before, a.StateHash());
    }

    // ---- A fight won (spec §5.2) ----

    private static FightWatch Watch(LevelWorld world) => world.System<FightWatch>();

    /// <summary>
    /// <see cref="AiFights.Brawler"/> with a guard that has no melee profile, so it never blocks and her jabs land; forced to attack her, stepped until it
    /// is in Combat and the watch has seen it: the fight has begun.
    /// </summary>
    private static (LevelWorld World, Fighter Guard) Fight()
    {
        var (world, guard, brain) = AiFights.Brawler(null, new Vector3(0, 0, 20));
        AiFights.RunUntil(world, () => brain.State == AiState.Combat && Fighting(world), 600);
        Assert.False(Watch(world).WonDue);
        return (world, guard);
    }

    /// <summary>The watch's own word that a fight is on: its private flag, read for liveness only.</summary>
    private static bool Fighting(LevelWorld world) => (bool)Private(Watch(world), "_fighting");

    /// <summary>The quiet ticks the watch has counted so far: its private count, for the test of the exact limit.</summary>
    private static int QuietCounted(LevelWorld world) => (int)Private(Watch(world), "_quietFor");

    private static object Private(object owner, string field) => owner.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner)!;

    /// <summary>
    /// The watch's count against the test's own reading of a threat after each step (<see cref="Threat"/>): they may differ by the one tick between the
    /// watch's phase and the end of the step, so a fight is won after <see cref="FightWatch.QuietTicks"/> quiet ticks give or take one.
    /// </summary>
    private static void WonAfterTheQuiet(int? quiet)
    {
        Assert.NotNull(quiet);
        Assert.InRange(quiet!.Value, FightWatch.QuietTicks - 1, FightWatch.QuietTicks + 1);
    }

    /// <summary>What <see cref="FightWatch"/> calls a threat, read after a step: she is in combat, or a hostile, non-passive, living AI is in Combat or Alarm.</summary>
    private static bool Threat(LevelWorld world)
    {
        var her = world.Player!;
        return her.InCombat || world.Ai.Ais.Any(a => a.Character.Fighter.Alive && !a.Brain.Passive && Teams.Hostile(a.Character.Fighter.Team, her.Team)
                                                     && a.Brain.State is AiState.Combat or AiState.Alarm);
    }

    /// <summary>Jabs until one of hers lands on <paramref name="guard"/> with damage; true if one did.</summary>
    private static bool LandHit(LevelWorld world, Fighter guard)
    {
        for (int i = 0; i < 10; i++)
        {
            AiFights.Jab(world, guard);
            for (int t = 0; t < 40; t++)
            {
                world.Step();
                if (world.Combat.Hits.Any(h => h.Attacker == world.Player && h.Victim == guard && h.Damage > 0)) return true;
            }
        }
        return false;
    }

    /// <summary>She leaves: far away, and the guard is made passive, so no threat is left.</summary>
    private static void Flee(LevelWorld world)
    {
        world.Player!.Controller.Teleport(new Vector3(-400, 0, -400));
        Assert.True(world.Scripts.Execute("ai2_passive guard 1").Ok);
    }

    /// <summary>
    /// Steps up to <paramref name="limit"/> ticks; returns how many quiet ticks in a row (no <see cref="Threat"/>) had passed at the step that first set
    /// <see cref="FightWatch.WonDue"/>, or null if none did; <paramref name="longestQuiet"/> is the longest quiet run seen.
    /// </summary>
    private static int? QuietWhenWon(LevelWorld world, int limit, out int longestQuiet)
    {
        int quiet = 0;
        longestQuiet = 0;
        for (int i = 0; i < limit; i++)
        {
            world.Step();
            quiet = Threat(world) ? 0 : quiet + 1;
            longestQuiet = Math.Max(longestQuiet, quiet);
            if (Watch(world).WonDue) return quiet;
        }
        return null;
    }

    [Fact]
    public void A_kill_then_quiet_is_a_fight_won()
    {
        var (world, guard) = Fight();
        guard.SetHealth(1);
        Assert.True(LandHit(world, guard));
        Assert.False(guard.Alive);
        Assert.False(Watch(world).WonDue);
        WonAfterTheQuiet(QuietWhenWon(world, 2000, out _));
    }

    [Fact]
    public void Damage_dealt_then_fleeing_out_of_the_fight_is_a_fight_won()
    {
        var (world, guard) = Fight();
        Assert.True(LandHit(world, guard));
        Assert.True(guard.Alive);
        Flee(world);
        WonAfterTheQuiet(QuietWhenWon(world, 2000, out _));
    }

    [Fact]
    public void Fleeing_without_a_kill_or_a_hit_is_not()
    {
        var (world, guard) = Fight();
        bool hers = false;
        for (int t = 0; t < 120; t++)
        {
            world.Step();
            hers |= world.Combat.Hits.Any(h => h.Attacker == world.Player) || world.Combat.Shots.Any(s => s.Owner == world.Player);
        }
        Assert.False(hers);
        Flee(world);
        Assert.Null(QuietWhenWon(world, 4 * FightWatch.QuietTicks, out int quiet));
        Assert.True(quiet >= FightWatch.QuietTicks + 1, $"only {quiet} quiet ticks: the fight never had the time to end");
        Assert.True(guard.Alive);
    }

    [Fact]
    public void A_script_killing_the_enemy_counts()
    {
        var (world, guard) = Fight();
        Assert.True(world.Scripts.Execute("chr_set_health guard 0").Ok);
        bool scripted = false;
        for (int t = 0; t < 3 && !scripted; t++)
        {
            world.Step();
            scripted = world.Combat.CharacterEvents.Any(e => e.Fighter == guard && e.Kind == CharacterEventKind.Died && e.Cause is null);
        }
        Assert.True(scripted, "no Died event without a cause");
        Assert.DoesNotContain(world.Combat.Hits, h => h.Attacker == world.Player);
        WonAfterTheQuiet(QuietWhenWon(world, 2000, out _));
    }

    [Fact]
    public void Quiet_for_one_tick_less_than_the_limit_is_not_yet()
    {
        var (world, guard) = Fight();
        guard.SetHealth(1);
        Assert.True(LandHit(world, guard));
        Assert.False(guard.Alive);
        AiFights.RunUntil(world, () => QuietCounted(world) == FightWatch.QuietTicks - 1, 2000);
        Assert.False(Watch(world).WonDue);
        world.Step();
        Assert.True(Watch(world).WonDue);
    }

    [Fact]
    public void Dying_ends_the_fight_unsaved()
    {
        var (world, guard) = Fight();
        Assert.True(LandHit(world, guard));
        Assert.True(world.Scripts.Execute("chr_set_health 0 0").Ok);
        world.Step();
        Assert.False(world.Player!.Alive);
        Flee(world);
        Assert.Null(QuietWhenWon(world, 4 * FightWatch.QuietTicks, out int quiet));
        Assert.True(quiet >= FightWatch.QuietTicks + 1, $"only {quiet} quiet ticks: the fight never had the time to end");
    }

    [Fact]
    public void The_watch_is_saved_so_a_restore_mid_fight_still_counts_it()
    {
        var (world, guard) = Fight();
        Assert.True(LandHit(world, guard));
        Flee(world);
        AiFights.RunUntil(world, () => QuietCounted(world) == FightWatch.QuietTicks / 2, 2000);
        Assert.False(Watch(world).WonDue);
        var twin = TwinRun.CheckNow(world, () => LevelWorlds.World(world.Data), ticks: FightWatch.QuietTicks);
        Assert.True(Watch(world).WonDue);
        Assert.True(Watch(twin).WonDue);
    }

    /// <summary>A fight won that the 60 s refuse keeps its due, and saves at the next allowed moment (the host's one way in, <see cref="AutosavePolicy.Decide"/>).</summary>
    [Fact]
    public void A_fight_won_too_soon_after_a_save_waits_and_keeps_its_due()
    {
        var (world, guard) = Fight();
        Assert.True(LandHit(world, guard));
        Flee(world);
        AiFights.RunUntil(world, () => Watch(world).WonDue, 2000);
        Assert.True(AutosaveRules.CanAutosave(world));
        var policy = new AutosavePolicy();
        policy.Restored(world.Tick);
        Assert.Null(policy.Decide(world));
        Assert.True(Watch(world).WonDue);
        TwinRun.Steps(world, AutosaveRules.MinTicksApart);
        Assert.Equal(AutosaveKind.FightWon, policy.Decide(world));
        Assert.False(Watch(world).WonDue);
    }

    // ---- What is tried, in order ----

    private static SnapshotEntry Entry(SnapshotKind kind, int level, int sequence = 0) => new(kind, $"{kind}-{level}-{sequence}", null, level, sequence);

    private static CarryRecord Carry() => new(8, 100, 200, 0, 0, 0, 0, 0, false, null, 0, "normal", 0, "test", 1, 10, DateTimeOffset.UnixEpoch);

    // Review Focus 1, against SnapshotFiles and the "Death" order.
    [Fact]
    public void Dying_after_a_suspend_goes_to_the_last_autosave_not_the_suspend()
    {
        var all = new[] { Entry(SnapshotKind.Rolling, 8, 6), Entry(SnapshotKind.Suspend, 8), Entry(SnapshotKind.LevelStart, 8), Entry(SnapshotKind.Rolling, 8, 7) };
        Assert.Equal(new[] { all[3], all[0], all[2] }, RestoreChoice.ForDeath(all, 8));
    }

    [Fact]
    public void Dying_with_no_autosave_restarts_the_level()
    {
        // Nothing to try, so Main starts the level. Another level's rolling save and the suspend save are not tried.
        Assert.Empty(RestoreChoice.ForDeath(new[] { Entry(SnapshotKind.Suspend, 8), Entry(SnapshotKind.Rolling, 3, 2), Entry(SnapshotKind.LevelStart, 3) }, 8));
    }

    [Fact]
    public void Rolling_autosaves_keep_the_last_three_so_a_bad_one_can_be_left()
    {
        using var dir = new TempDir();
        var files = new SnapshotFiles(dir.Path, _ => { });
        for (int i = 1; i <= 5; i++) files.Write(SnapshotKind.Rolling, 8, new[] { (byte)i }, Carry(), AutosaveRules.RollingCount);
        files.Flush();
        var order = RestoreChoice.ForDeath(files.List(), 8);
        Assert.Equal(new[] { 5, 4, 3 }, order.Select(e => e.Sequence));
        Assert.Equal(4, RestoreChoice.FirstGood(order, e => e.Sequence != 5)!.Sequence);
    }

    [Fact]
    public void Continue_takes_the_suspend_save_first_and_deletes_it()
    {
        using var dir = new TempDir();
        var files = new SnapshotFiles(dir.Path, _ => { });
        files.Write(SnapshotKind.Rolling, 8, new byte[] { 1 }, Carry(), AutosaveRules.RollingCount);
        files.Write(SnapshotKind.Suspend, 8, new byte[] { 2 }, Carry(), AutosaveRules.RollingCount);
        files.Flush();
        var first = RestoreChoice.ForContinue(files.List(), 8)[0];
        Assert.Equal(SnapshotKind.Suspend, first.Kind);
        files.Delete(first);
        Assert.Equal(SnapshotKind.Rolling, RestoreChoice.ForContinue(files.List(), 8)[0].Kind);
    }

    /// <summary>Review Focus 2: <c>Main</c> tries each file as this does, so a file that does not read is left on disk and the next is offered.</summary>
    [Fact]
    public void A_damaged_autosave_is_passed_over_and_kept_on_disk()
    {
        using var dir = new TempDir();
        var files = new SnapshotFiles(dir.Path, _ => { });
        byte[] good = Calm().Capture("test").ToBytes();
        files.Write(SnapshotKind.Rolling, 8, good, Carry(), AutosaveRules.RollingCount);
        files.Flush();
        string damaged = Path.Combine(dir.Path, "auto-0002.snap");
        File.WriteAllBytes(damaged, new byte[] { 9, 9, 9 });
        var chosen = RestoreChoice.FirstGood(RestoreChoice.ForDeath(files.List(), 8), e =>
        {
            try
            {
                Snapshot.Parse(File.ReadAllBytes(e.Path));
                return true;
            }
            catch (SnapshotException)
            {
                return false;
            }
        });
        Assert.Equal(1, chosen!.Sequence);
        Assert.True(File.Exists(damaged));
    }

    /// <summary>The death loop guard (Task 10's review): each quick death moves past the file it restored, and the last ends at the level's start.</summary>
    [Fact]
    public void A_quick_death_after_a_restore_moves_past_that_file()
    {
        var all = new[] { Entry(SnapshotKind.Rolling, 8, 6), Entry(SnapshotKind.Suspend, 8), Entry(SnapshotKind.LevelStart, 8), Entry(SnapshotKind.Rolling, 8, 7) };
        Assert.Equal(new[] { all[0], all[2] }, RestoreChoice.AfterQuickDeath(all, 8, all[3]));
        Assert.Equal(new[] { all[2] }, RestoreChoice.AfterQuickDeath(all, 8, all[0]));
        Assert.Empty(RestoreChoice.AfterQuickDeath(all, 8, all[2]));
        // The suspend save is no retry point: a quick death after it tries the whole order.
        Assert.Equal(RestoreChoice.ForDeath(all, 8), RestoreChoice.AfterQuickDeath(all, 8, all[1]));
    }

    [Fact]
    public void A_death_is_quick_within_the_limit_of_the_restored_tick()
    {
        int lostLater = 1000 + RestoreChoice.ScheduledLossTicks + 100;
        Assert.True(RestoreChoice.BadRestore(1000, 1000, lostLater));
        Assert.True(RestoreChoice.BadRestore(1000, 1000 + RestoreChoice.QuickDeathTicks, lostLater));
        Assert.False(RestoreChoice.BadRestore(1000, 1001 + RestoreChoice.QuickDeathTicks, lostLater));
        Assert.False(RestoreChoice.BadRestore(1000, 999, lostLater));
    }

    /// <summary>
    /// A loss the saved world had already set going (vanilla level 12's <c>kerr_died</c>, level 19's health 0 that leaves her standing): the level is
    /// lost within the die script's 480 ticks and a quick death's 60 of the restore, while she lives. The file is bad all the same.
    /// </summary>
    [Fact]
    public void A_loss_soon_after_a_restore_with_her_alive_is_a_bad_restore()
    {
        Assert.Equal(480 + RestoreChoice.QuickDeathTicks, RestoreChoice.ScheduledLossTicks);
        Assert.True(RestoreChoice.BadRestore(1000, null, 1000 + 481));
        Assert.True(RestoreChoice.BadRestore(1000, null, 1000 + RestoreChoice.ScheduledLossTicks));
        Assert.False(RestoreChoice.BadRestore(1000, null, 1001 + RestoreChoice.ScheduledLossTicks));
        // Her death 61 ticks after the restore is hers, not the file's: its loss comes 480 ticks later, past the limit.
        Assert.False(RestoreChoice.BadRestore(1000, 1061, 1061 + 480));
    }

    /// <summary>
    /// Final review minor 4: a suspend save of another level, left from before Chapter Select took her to an earlier one (and an autosave there made
    /// it her last level), is not what Continue restores: Continue names the last level and goes there. One whose carry record was lost (level 0) is
    /// still tried; the try finds out.
    /// </summary>
    [Fact]
    public void Continue_passes_over_a_suspend_save_of_another_level()
    {
        var all = new[] { Entry(SnapshotKind.Suspend, 9), Entry(SnapshotKind.Rolling, 3, 4), Entry(SnapshotKind.LevelStart, 3) };
        Assert.Equal(new[] { all[1], all[2] }, RestoreChoice.ForContinue(all, 3));
        var same = all.Select(e => e.Kind == SnapshotKind.Suspend ? e with { Level = 3 } : e).ToArray();
        Assert.Equal(same, RestoreChoice.ForContinue(same, 3));
        var lost = all[0] with { Level = 0 };
        Assert.Equal(lost, RestoreChoice.ForContinue(new[] { lost, all[1] }, 3)[0]);
    }

    /// <summary>A file passed over after a bad restore is left out of every later order of the session, not tried first again at the next death.</summary>
    [Fact]
    public void A_file_passed_over_is_not_tried_again_in_the_session()
    {
        var all = new[] { Entry(SnapshotKind.Rolling, 8, 6), Entry(SnapshotKind.LevelStart, 8), Entry(SnapshotKind.Rolling, 8, 7) };
        var bad = new HashSet<string> { all[2].Path };
        Assert.Equal(new[] { all[0], all[1] }, RestoreChoice.ForDeath(all, 8, bad));
        Assert.Equal(new[] { all[1] }, RestoreChoice.AfterQuickDeath(all, 8, all[0], bad));
        Assert.Equal(new[] { all[0], all[1] }, RestoreChoice.ForContinue(all, 8, bad));
    }

    [Fact]
    public void Chapter_select_tries_only_the_level_s_first_autosave()
    {
        var all = new[] { Entry(SnapshotKind.Rolling, 8, 6), Entry(SnapshotKind.Suspend, 8), Entry(SnapshotKind.LevelStart, 8), Entry(SnapshotKind.LevelStart, 3) };
        Assert.Equal(new[] { all[3] }, RestoreChoice.ForChapter(all, 3));
    }

    // Final review minor 6, the user's ruling (2026-11-12): a chosen Earlier autosave becomes her retry point.
    [Fact]
    public void A_chosen_earlier_autosave_leaves_the_newer_ones_behind_of_any_level()
    {
        var all = new[]
        {
            Entry(SnapshotKind.Rolling, 9, 7), Entry(SnapshotKind.Rolling, 8, 6), Entry(SnapshotKind.Rolling, 8, 5), Entry(SnapshotKind.LevelStart, 8),
            Entry(SnapshotKind.LevelStart, 9), Entry(SnapshotKind.Suspend, 9),
        };
        Assert.Equal(new[] { all[0], all[1] }, RestoreChoice.LeftBehind(all, all[2]));
        Assert.Empty(RestoreChoice.LeftBehind(all, all[0]));
        // Only a rolling autosave can be chosen; anything else leaves nothing behind.
        Assert.Empty(RestoreChoice.LeftBehind(all, all[3]));
    }

    [Fact]
    public void After_a_chosen_earlier_autosave_a_death_goes_back_to_it_and_new_autosaves_roll_on()
    {
        using var dir = new TempDir();
        var files = new SnapshotFiles(dir.Path, _ => { });
        for (int i = 1; i <= 3; i++) files.Write(SnapshotKind.Rolling, 8, new[] { (byte)i }, Carry(), AutosaveRules.RollingCount);
        files.Flush();
        var chosen = files.Earlier()[1];   // the oldest
        Assert.Equal(1, chosen.Sequence);
        // What Main does once the world took it.
        foreach (var left in RestoreChoice.LeftBehind(files.List(), chosen)) files.Delete(left);
        Assert.Equal(new[] { 1 }, RestoreChoice.ForDeath(files.List(), 8).Select(e => e.Sequence));
        Assert.Empty(files.Earlier());
        // The next autosaves roll on from it: a death takes the newest, and the chosen one rolls off in its turn.
        for (int i = 4; i <= 6; i++) files.Write(SnapshotKind.Rolling, 8, new[] { (byte)i }, Carry(), AutosaveRules.RollingCount);
        files.Flush();
        Assert.Equal(new[] { 4, 3, 2 }, RestoreChoice.ForDeath(files.List(), 8).Select(e => e.Sequence));
        Assert.Equal(new byte[] { 6 }, File.ReadAllBytes(RestoreChoice.ForDeath(files.List(), 8)[0].Path));
    }
}
