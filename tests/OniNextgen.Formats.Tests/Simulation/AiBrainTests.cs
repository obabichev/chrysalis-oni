using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.PathFollowerTests;
using P = OniNextgen.Formats.Templates.PathPointType;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>
/// The AI's state machine (ai.md §2.3, §3; R-Knowledge, R-Alert, R-Investigate; rulings "Combat body", "Pursuit modes",
/// "Unimportant noises"): fed knowledge directly, with striker_easy_1's class AI (<see cref="OnccAi.Default"/>) and the
/// built-in combat profile (pursuit distance 200). A guard at the origin faces +Z; Konoko starts 100 units behind it.
/// </summary>
public class AiBrainTests
{
    internal static AiProfile Profile(CharacterAlert alert = CharacterAlert.Low, CharacterAlert investigate = CharacterAlert.Medium,
        IReadOnlyList<CharacterPursuit>? pursuit = null, CharacterLostBehavior lost = CharacterLostBehavior.ReturnToJob,
        float pursuitDistance = 200, bool nonCombatant = false, OnccAi? ai = null) =>
        new(ai ?? OnccAi.Default, CombatProfile.BuiltIn with { PursuitDistance = pursuitDistance }, alert, alert, CharacterAlert.Low,
            investigate, pursuit ?? CharacterPlacement.DefaultPursuit, lost, 0, nonCombatant, false, 7);

    internal static (AiBrain Brain, Fighter Guard, Fighter Konoko, CombatDriver D) Setup(AiProfile? profile = null)
    {
        var d = new CombatDriver();
        var guard = d.Add(Vector3.Zero, 0, team: Teams.Syndicate);
        var konoko = d.Add(new Vector3(0, 0, -100), 0, team: Teams.Konoko);
        return (new AiBrain(profile ?? Profile()), guard, konoko, d);
    }

    internal static HeardNoise Heard(AiSoundType type, Fighter cause, ContactStrength strength = ContactStrength.Strong) =>
        new(new AiNoise(type, cause.Position, 300, cause, null, 0, AiNoiseSource.Script), AiHearing.KindOf(type), strength,
            cause.Position, cause);

    /// <summary><paramref name="ticks"/> Perception phases, each followed by the brain's think; the last decision.</summary>
    internal static AiDecision Run(AiBrain brain, Fighter self, int ticks, bool lockedIn = false)
    {
        var decision = default(AiDecision);
        for (int i = 0; i < ticks; i++)
        {
            brain.Tick();
            decision = brain.Think(self, lockedIn, arrived: false);
        }
        return decision;
    }

    internal static AiDecision Arrive(AiBrain brain, Fighter self)
    {
        brain.Tick();
        return brain.Think(self, false, arrived: true);
    }

    [Fact]
    public void An_unimportant_noise_does_nothing_at_lull_and_draws_a_30_tick_glance_at_low()
    {
        // The original [L]: every heard unimportant noise is a strong contact; at lull alert nothing else happens.
        var (lull, guard, konoko, _) = Setup(Profile(CharacterAlert.Lull));
        lull.Hear(Heard(AiSoundType.Unimportant, konoko), true);
        Assert.Equal(ContactStrength.Strong, lull.Knowledge.Find(konoko)!.Strength);
        Assert.Equal((AiState.Job, CharacterAlert.Lull), (lull.State, lull.Alert.Level));
        Assert.Equal(AiState.Job, Run(lull, guard, 1).State);

        // At low alert it glances at it for 30 ticks without looking until it has turned, then (investigate: medium) forgets.
        var (low, guard2, konoko2, _) = Setup();
        low.Hear(Heard(AiSoundType.Unimportant, konoko2), true);
        Assert.Equal((AiState.Glance, CharacterPursuit.Glance, 30, 30), (low.State, low.Mode, low.Delay, low.VisionDelay));
        var glance = low.Think(guard2, false, false);
        Assert.Equal(0, glance.Face!.Value.X, 1e-5f);   // straight at the noise's cause, behind it
        Assert.Equal(-1, glance.Face.Value.Y, 1e-5f);
        Assert.Equal("glance 30", glance.Activity);
        Run(low, guard2, 29);
        Assert.Equal(AiState.Glance, low.State);
        Run(low, guard2, 1);
        Assert.Equal((AiState.Job, CharacterAlert.Low), (low.State, low.Alert.Level));
    }

    [Fact]
    public void Lull_alert_does_not_investigate()
    {
        // Unimportant noises leave a lull guard on its job however many come (the AI system promotes a run of them).
        var (brain, guard, konoko, _) = Setup(Profile(CharacterAlert.Lull));
        for (int i = 0; i < 10; i++)
        {
            brain.Hear(Heard(AiSoundType.Unimportant, konoko), true);
            Run(brain, guard, 10);
        }
        Assert.Equal((AiState.Job, CharacterAlert.Lull), (brain.State, brain.Alert.Level));
        brain.Hear(Heard(AiSoundType.Interesting, konoko), true);   // a promoted one
        Assert.Equal((AiState.Glance, CharacterAlert.Low), (brain.State, brain.Alert.Level));
    }

    [Fact]
    public void An_interesting_noise_glances_60_ticks_and_returns_to_the_job_at_low_alert()
    {
        var (brain, guard, konoko, _) = Setup(Profile(CharacterAlert.Lull));
        brain.Hear(Heard(AiSoundType.Interesting, konoko), true);
        Assert.Equal((AiState.Glance, 60, CharacterAlert.Low), (brain.State, brain.Delay, brain.Alert.Level));
        Run(brain, guard, 59);
        Assert.Equal(AiState.Glance, brain.State);
        Run(brain, guard, 1);
        Assert.Equal((AiState.Job, CharacterAlert.Low), (brain.State, brain.Alert.Level));
    }

    [Fact]
    public void A_gunshot_within_the_pursuit_distance_goes_there_at_once()
    {
        var (brain, guard, konoko, _) = Setup();
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo, CharacterAlert.High), (brain.State, brain.Mode, brain.Alert.Level));
        var d = brain.Think(guard, false, false);
        Assert.Equal((konoko.Position, true, "pursuit GoTo"), (d.MoveTo!.Value, d.Run, d.Activity));
        Assert.Equal(AiAwareness.Suspicious, brain.Awareness);
    }

    [Fact]
    public void A_gunshot_beyond_the_pursuit_distance_glances_120_and_returns_to_the_job()
    {
        // [L]: after the glance the distance is checked again from where it stands; still beyond 200, it forgets.
        var (brain, guard, konoko, _) = Setup();
        konoko.Controller.Teleport(new Vector3(0, 0, -250));
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Assert.Equal((AiState.Glance, 120, 0), (brain.State, brain.Delay, brain.VisionDelay));   // high alert: no lazy glance
        Run(brain, guard, 120);
        Assert.Equal((AiState.Job, CharacterAlert.High), (brain.State, brain.Alert.Level));
    }

    [Fact]
    public void A_lazy_glance_does_not_look_until_the_body_has_turned()
    {
        // ai.md §2.3: below medium alert no new looks until the body has turned to the glance direction. The order is
        // the AI system's: the noise is heard, then the look is asked for, in the same Perception phase.
        var (brain, guard, konoko, _) = Setup();
        Assert.Equal(AiState.Job, Run(brain, guard, 1).State);   // a job decision: nothing to turn to
        brain.Tick();
        brain.Hear(Heard(AiSoundType.Unimportant, konoko), true);
        Assert.Equal((AiState.Glance, 30), (brain.State, brain.VisionDelay));
        Assert.False(brain.WantsLook(0));   // the noise is behind it: not turned yet
        for (int i = 0; i < 5; i++)
        {
            brain.Think(guard, false, false);   // the body has not moved (nothing steps it here)
            brain.Tick();
            Assert.False(brain.WantsLook(0));
        }
        guard.Controller.SetFacing(MathF.PI);   // the body has turned to the noise
        brain.Think(guard, false, false);
        brain.Tick();
        Assert.True(brain.WantsLook(0));
        Assert.Equal(0, brain.VisionDelay);
    }

    [Fact]
    public void A_second_gunshot_from_the_target_sends_a_glancing_guard_there_at_once()
    {
        // [L]: new knowledge about the pursued contact goes there at once, mid-glance too, when the alert is high enough
        // and the AI is within the pursuit distance of its job (here: on it), however far the contact is.
        var (brain, guard, konoko, _) = Setup();
        konoko.Controller.Teleport(new Vector3(0, 0, -250));
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Assert.Equal((AiState.Glance, 120), (brain.State, brain.Delay));
        Run(brain, guard, 30);
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo), (brain.State, brain.Mode));
        var d = brain.Think(guard, false, false);
        Assert.Equal((konoko.Position, "pursuit GoTo"), (d.MoveTo!.Value, d.Activity));
    }

    [Fact]
    public void New_knowledge_beyond_the_pursuit_distance_from_the_job_does_not_move_it()
    {
        // [L]: the leash is the AI's distance from its job, not from where it stands. Pursuing a shot 190 units away it
        // has gone 250 from its job; a shot 150 units further on (400 from the job) leaves it looking around there.
        var (brain, guard, konoko, _) = Setup();
        konoko.Controller.Teleport(new Vector3(0, 0, -190));
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo), (brain.State, brain.Mode));
        guard.Controller.Teleport(new Vector3(0, 0, -250));
        Arrive(brain, guard);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.Look), (brain.State, brain.Mode));
        konoko.Controller.Teleport(new Vector3(0, 0, -400));
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.Look), (brain.State, brain.Mode));
        Assert.Equal("look around 599", Run(brain, guard, 1).Activity);   // the look-around goes on
    }

    [Fact]
    public void Knowledge_about_a_weaker_contact_does_not_restart_the_pursuit()
    {
        // Our fix of an obvious flaw: the original restarted the pursuit of its top contact on any new knowledge, also
        // about another character [L]. Here a guard glancing at Konoko's shot 250 away hears a weak noise of a second
        // enemy: its glance goes on.
        var (brain, guard, konoko, d) = Setup();
        var other = d.Add(new Vector3(50, 0, 0), 0, team: Teams.Konoko);
        konoko.Controller.Teleport(new Vector3(0, 0, -250));
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Run(brain, guard, 30);
        brain.Hear(Heard(AiSoundType.Gunshot, other, ContactStrength.Weak), true);
        Assert.Same(konoko, brain.Knowledge.Top!.Character);
        Assert.Equal((AiState.Glance, CharacterPursuit.Glance, 90), (brain.State, brain.Mode, brain.Delay));
        Assert.Same(konoko, brain.Focus!.Character);
    }

    [Fact]
    public void A_glimpse_glances_180_then_forgets_below_the_investigate_level()
    {
        var (brain, guard, konoko, _) = Setup();
        brain.See(konoko, Sighting.Glimpse, true);
        Assert.Equal((ContactStrength.Weak, CharacterAlert.Low), (brain.Knowledge.Find(konoko)!.Strength, brain.Alert.Level));
        Assert.Equal((AiState.Glance, 180, 180), (brain.State, brain.Delay, brain.VisionDelay));
        Run(brain, guard, 180);
        Assert.Equal(AiState.Job, brain.State);
    }

    [Fact]
    public void A_sight_goes_straight_to_combat()
    {
        var (brain, guard, konoko, _) = Setup(Profile(CharacterAlert.Lull));
        brain.See(konoko, Sighting.Sight, true);
        Assert.Equal((AiState.Combat, CharacterAlert.Combat), (brain.State, brain.Alert.Level));
        Assert.Same(konoko, brain.CombatTarget);
        var d = brain.Think(guard, false, false);
        Assert.Same(konoko, d.Fight);
        Assert.Equal(AiAwareness.Alerted, brain.Awareness);
        brain.See(konoko, Sighting.Sight, false);   // a friend is no knowledge in 5b-1
        Assert.Single(brain.Knowledge.Contacts);
    }

    [Fact]
    public void A_melee_hit_enters_combat_with_the_attacker()
    {
        var (brain, guard, konoko, _) = Setup(Profile(CharacterAlert.Lull));
        brain.Hurt(konoko, melee: true);
        Assert.Equal((AiState.Combat, ContactStrength.Definite), (brain.State, brain.Knowledge.Find(konoko)!.Strength));
        Assert.Same(konoko, brain.Think(guard, false, false).Fight);
    }

    [Fact]
    public void A_gun_hit_enters_combat_with_the_shooter()
    {
        var (brain, guard, konoko, _) = Setup(Profile(CharacterAlert.Lull));
        brain.Hurt(konoko, melee: false);
        Assert.Equal((AiState.Combat, ContactStrength.Strong), (brain.State, brain.Knowledge.Find(konoko)!.Strength));
        Assert.True(brain.Knowledge.Find(konoko)!.HurtUs);
        Assert.Same(konoko, brain.Think(guard, false, false).Fight);
    }

    [Fact]
    public void A_hit_during_a_glance_or_a_look_around_enters_combat_with_the_attacker_at_once()
    {
        // Review Focus 1: the glance or the look is dropped, not resumed.
        var (brain, guard, konoko, d) = Setup();
        brain.Hear(Heard(AiSoundType.Interesting, konoko), true);
        Run(brain, guard, 10);
        Assert.Equal(AiState.Glance, brain.State);
        var thug = d.Add(new Vector3(30, 0, 0), 0, team: Teams.Konoko);
        brain.Hurt(thug, melee: true);
        Assert.Equal((AiState.Combat, 0, 0, CharacterPursuit.None), (brain.State, brain.Delay, brain.VisionDelay, brain.Mode));
        Assert.Same(thug, brain.Think(guard, false, false).Fight);

        var (looker, guard2, konoko2, _) = Setup();
        looker.Hear(Heard(AiSoundType.Gunshot, konoko2), true);
        Arrive(looker, guard2);
        Assert.Equal("look around 600", looker.Think(guard2, false, false).Activity);
        looker.Hurt(konoko2, melee: false);
        Assert.Equal(AiState.Combat, looker.State);
        Run(looker, guard2, AiBrain.LookAroundTicks);
        Assert.Equal(AiState.Combat, looker.State);   // still fighting: the strong gun hit lasts 900 ticks
    }

    [Fact]
    public void An_ignore_player_lock_in_point_ignores_the_player()
    {
        var (brain, guard, konoko, _) = Setup();
        Run(brain, guard, 1, lockedIn: true);
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        brain.See(konoko, Sighting.Sight, true);
        Assert.Equal((AiState.Job, CharacterAlert.Low), (brain.State, brain.Alert.Level));
        Assert.Equal(ContactStrength.Definite, brain.Knowledge.Find(konoko)!.Strength);   // it knows, it does not react [L]
    }

    [Fact]
    public void Arrival_within_12_looks_around_600_ticks()
    {
        var (brain, guard, konoko, _) = Setup();
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        var look = Arrive(brain, guard);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.Look, 600), (brain.State, brain.Mode, brain.Delay));
        Assert.Equal("look around 600", look.Activity);
        var directions = new List<float>();
        for (int i = 0; i < 599; i++)
        {
            var d = Run(brain, guard, 1);
            directions.Add(MathF.Atan2(d.Face!.Value.X, d.Face.Value.Y));
            Assert.Null(d.MoveTo);
        }
        // Scans within ±70° of the direction it came for (straight back, −Z), changing every 100–200 ticks.
        Assert.All(directions, a => Assert.InRange(MathF.Abs(MathF.Abs(a) - MathF.PI), 0, AiBrain.LookAroundAngle * MathF.PI / 180 + 1e-4f));
        Assert.InRange(directions.Distinct().Count(), 3, 7);
        Run(brain, guard, 1);
        // Then the CHAR's mode for a strong contact at high alert (strong-seen: Look) takes over.
        Assert.Equal((AiState.Pursuit, CharacterPursuit.Look, 0), (brain.State, brain.Mode, brain.Delay));
        Assert.Equal("pursuit Look", brain.Think(guard, false, false).Activity);
    }

    [Fact]
    public void Pursuit_modes_follow_strength_and_alert()
    {
        // Strong-unseen Glance, weak-unseen Forget, strong-seen Hunt, weak-seen Look.
        var modes = new[] { CharacterPursuit.Glance, CharacterPursuit.Forget, CharacterPursuit.Hunt, CharacterPursuit.Look };

        // Seen (high alert): strong → Hunt (stands still); weak → Look (scans ±45°, 100–200 ticks a direction); forgotten → job.
        var (seen, guard, konoko, _) = Setup(Profile(pursuit: modes));
        seen.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Arrive(seen, guard);
        var hunt = Run(seen, guard, AiBrain.LookAroundTicks);
        Assert.Equal((CharacterPursuit.Hunt, (Vector3?)null, (Vector2?)null, "pursuit Hunt"), (seen.Mode, hunt.MoveTo, hunt.Face, hunt.Activity));
        int weakAt = seen.Knowledge.Find(konoko)!.ChangedAt + 900;
        Run(seen, guard, weakAt - seen.Clock);
        Assert.Equal((ContactStrength.Weak, CharacterPursuit.Look), (seen.Knowledge.Find(konoko)!.Strength, seen.Mode));
        var faces = new List<Vector2>();
        for (int i = 0; i < 400; i++) faces.Add(Run(seen, guard, 1).Face!.Value);
        Assert.All(faces, f => Assert.InRange(MathF.Abs(MathF.Abs(MathF.Atan2(f.X, f.Y)) - MathF.PI), 0, AiBrain.ScanAngle * MathF.PI / 180 + 1e-4f));
        Assert.InRange(faces.Distinct().Count(), 2, 5);
        Run(seen, guard, seen.Knowledge.Find(konoko)!.ChangedAt + 3600 - seen.Clock);
        Assert.Equal((AiState.Job, ContactStrength.Forgotten), (seen.State, seen.Knowledge.Find(konoko)!.Strength));

        // Unseen (investigate low, low alert): the glance, the walk there, the look-around, then strong → Glance (sweeps ±45°); weak → Forget.
        var (unseen, guard2, konoko2, _) = Setup(Profile(investigate: CharacterAlert.Low, pursuit: modes));
        unseen.Hear(Heard(AiSoundType.Interesting, konoko2), true);
        var walk = Run(unseen, guard2, 60);
        Assert.Equal((CharacterPursuit.GoTo, false), (unseen.Mode, walk.Run));   // below medium alert it walks
        Arrive(unseen, guard2);
        var glance = Run(unseen, guard2, AiBrain.LookAroundTicks);
        Assert.Equal((CharacterPursuit.Glance, "pursuit Glance"), (unseen.Mode, glance.Activity));
        Assert.NotNull(glance.Face);
        Run(unseen, guard2, unseen.Knowledge.Find(konoko2)!.ChangedAt + 900 - unseen.Clock);
        Assert.Equal(AiState.Job, unseen.State);

        // Wait and Move stand still too (the original never implemented Move and Hunt) [L].
        var (wait, guard3, konoko3, _) = Setup(Profile(pursuit: new[]
            { CharacterPursuit.Move, CharacterPursuit.Forget, CharacterPursuit.Wait, CharacterPursuit.Look }));
        wait.Hear(Heard(AiSoundType.Gunshot, konoko3), true);
        Arrive(wait, guard3);
        Assert.Equal("pursuit Wait", Run(wait, guard3, AiBrain.LookAroundTicks).Activity);
    }

    [Fact]
    public void A_forgotten_contact_returns_to_the_job_from_the_nearest_point()
    {
        // A Syndicate guard patrols (ReturnToNearest) from (0, 50) towards flag 6 at z 300, then flag 7 at z −300. A
        // gunshot at z −120 behind it draws it there; it looks around and keeps looking until the contact is forgotten
        // (900 + 3600 ticks), then goes on from flag 7, the movement point nearest to where it stands.
        var flags = new[] { Flag(1, 0, 50, facing: 90), Flag(3, 0, 2000), Flag(6, 0, 300), Flag(7, 0, -300), Flag(8, 0, -120) };
        var job = Path("job", 5, true, new PathPoint(P.MoveToFlag, Flag: 6), new PathPoint(P.MoveToFlag, Flag: 7), new PathPoint(P.Loop));
        var (world, walker, _) = World(flags, new[] { job }, job: CharacterJob.Patrol, patrolId: 5, team: CharacterTeam.Syndicate);
        var brain = (ScriptedBrain)walker.Brain;
        for (int i = 0; i < 20; i++) world.Step();
        Assert.Equal(0, brain.Current!.Index);
        world.Scripts.Execute("chr_teleport 0 8");
        world.Scripts.Execute("ai2_debug_makesound gunshot 300");
        world.Step();   // heard: the contact is where she is
        world.Scripts.Execute("chr_teleport 0 3");   // she leaves: 2000 units away, out of sight
        world.Step();
        Assert.Equal((AiState.Pursuit, "pursuit GoTo"), (brain.State, brain.Activity));
        for (int i = 0; i < 6000 && brain.State != AiState.Job; i++) world.Step();
        Assert.Equal(AiState.Job, brain.State);
        Assert.Equal(ContactStrength.Forgotten, brain.Ai.Knowledge.Find(world.Player)!.Strength);
        Assert.InRange(Vector2.Distance(walker.Fighter.Ground, new Vector2(0, -120)), 0, AiBrain.ArriveDistance + 2);
        Assert.Equal(1, brain.Current!.Index);
        world.Step();
        Assert.Equal("path job #1", brain.Activity);
        Assert.Equal(0, world.Log.Errors);
    }

    [Fact]
    public void Keep_looking_keeps_looking()
    {
        var (brain, guard, konoko, _) = Setup(Profile(lost: CharacterLostBehavior.KeepLooking));
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Arrive(brain, guard);
        Run(brain, guard, 900 + 3600 + AiBrain.LookAroundTicks);
        Assert.Equal(ContactStrength.Forgotten, brain.Knowledge.Find(konoko)!.Strength);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.Look), (brain.State, brain.Mode));
        Run(brain, guard, 1000);
        Assert.Equal(AiState.Pursuit, brain.State);
    }

    [Fact]
    public void Find_alarm_runs_to_the_nearest_ready_alarm_console_after_a_definite_contact_only()
    {
        // Only heard (never definite): back to the job when forgotten.
        int runs = 0;
        var (heard, guard, konoko, _) = Setup(Profile(lost: CharacterLostBehavior.FindAlarm));
        heard.StartAlarm = () => ++runs > 0;
        heard.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Arrive(heard, guard);
        Run(heard, guard, 900 + 3600 + AiBrain.LookAroundTicks);
        Assert.Equal((AiState.Job, 0), (heard.State, runs));

        // Seen: the fight is lost after 180 ticks unseen and the class's LostContactDelay [L], the pursuit forgets her, and it runs for the alarm.
        var (seen, guard2, konoko2, _) = Setup(Profile(lost: CharacterLostBehavior.FindAlarm));
        seen.StartAlarm = () => ++runs > 0;
        seen.See(konoko2, Sighting.Sight, true);
        Run(seen, guard2, 181 + OnccAi.Default.LostContactDelay);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo), (seen.State, seen.Mode));
        Arrive(seen, guard2);
        Run(seen, guard2, 900 + 3600 + AiBrain.LookAroundTicks);
        Assert.Equal((AiState.Alarm, 1, true), (seen.State, runs, seen.AlarmRunning));
        Assert.Equal(AiAwareness.Alerted, seen.Awareness);

        // The body: the scripted brain runs to the nearest ready alarm console, as ai2_doalarm 0 (ConsoleTests' world).
        var runner = SpawnTests.Placement(2, "runner", team: CharacterTeam.Konoko) with { Position = new Vector3(0, 0, -5), FacingDegrees = 0 };
        var (world, _) = ConsoleTests.World("ai2_spawn runner", consoles: new[]
        {
            ConsoleTests.Facing(7000, 4, 0, 40, ConsoleFlags.InitialActive | ConsoleFlags.IsAlarm, true),
            ConsoleTests.Facing(7001, 5, 0, 20, ConsoleFlags.IsAlarm, true),   // nearer, inactive
            ConsoleTests.Facing(7002, 6, 0, 10, ConsoleFlags.InitialActive),   // nearest, not an alarm console
        }, placements: new[] { runner });
        var body = (ScriptedBrain)world.Characters.Find(BslValue.Of("runner"))!.Brain;
        Assert.True(body.Ai.StartAlarm!());
        Assert.Equal((4, true), (body.Alarm!.Id, body.Ai.AlarmRunning));
        world.Step();
        Assert.Equal((AiState.Alarm, "path alarm 4 #1"), (body.State, body.Activity));
    }

    [Fact]
    public void Combat_ends_180_ticks_unseen_and_pursues_the_targets_actual_position()
    {
        // D9 [L]: in combat the target's position is tracked; 180 ticks unseen the contact is no longer definite; after the
        // class's LostContactDelay the alert drops to high and the pursuit goes to where she actually is.
        var (brain, guard, konoko, _) = Setup();
        brain.See(konoko, Sighting.Sight, true);
        Run(brain, guard, 100);
        var hiding = new Vector3(80, 0, -40);
        konoko.Controller.Teleport(hiding);
        Run(brain, guard, 79);
        Assert.Equal(AiState.Combat, brain.State);
        Assert.Equal("lost contact", Run(brain, guard, OnccAi.Default.LostContactDelay).Activity);
        var d = Run(brain, guard, 1);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo, CharacterAlert.High), (brain.State, brain.Mode, brain.Alert.Level));
        Assert.Equal(hiding, d.MoveTo);
        Assert.Equal(ContactStrength.Strong, brain.Knowledge.Find(konoko)!.Strength);
    }

    [Fact]
    public void A_contact_that_is_deleted_or_dies_mid_pursuit_ends_the_pursuit_the_original_way()
    {
        // Review Focus 4. Deleted: its contact goes and the AI returns to its job.
        var (brain, guard, konoko, _) = Setup();
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Run(brain, guard, 10);
        brain.Forget(konoko);
        Assert.Equal((AiState.Job, (AiContact?)null), (brain.State, brain.Knowledge.Find(konoko)));

        // Dead: it walks to the body, looks for the class's InvestigateBodyDelay (240) and returns to its job.
        var (seer, guard2, konoko2, _) = Setup();
        seer.See(konoko2, Sighting.Sight, true);
        Run(seer, guard2, 10);
        konoko2.SetHealth(0);
        var walk = Run(seer, guard2, 1);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo, "check body"), (seer.State, seer.Mode, walk.Activity));
        Assert.Equal(konoko2.Position, walk.MoveTo);
        Assert.Equal(CharacterAlert.High, seer.Alert.Level);
        Arrive(seer, guard2);
        Assert.Equal((CharacterPursuit.Look, OnccAi.Default.InvestigateBodyDelay), (seer.Mode, seer.Delay));
        Run(seer, guard2, OnccAi.Default.InvestigateBodyDelay - 1);
        Assert.Equal(AiState.Pursuit, seer.State);
        Run(seer, guard2, 1);
        Assert.Equal(AiState.Job, seer.State);
        Run(seer, guard2, 2000);
        Assert.Equal(AiState.Job, seer.State);   // it does not go back to the body
    }

    [Fact]
    public void A_revived_ai_starts_fresh()
    {
        var (brain, guard, konoko, _) = Setup();
        brain.See(konoko, Sighting.Sight, true);
        Run(brain, guard, 10);
        brain.Reset();
        Assert.Equal((AiState.Job, CharacterAlert.Low, 0), (brain.State, brain.Alert.Level, brain.Knowledge.Contacts.Count));
        Assert.Null(brain.CombatTarget);

        // In a level: chr_set_health on the dead guard (death lock) resets it through the AI system.
        var guardPlacement = SpawnTests.Placement(2, "guard", x: 0) with { FacingDegrees = 180 };
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void)\n{\nai2_spawn guard\n}" },
            placements: new[] { LevelWorlds.Player(), guardPlacement }));
        world.Start();
        world.Scripts.Execute("chr_invincible 0 1");
        var body = (ScriptedBrain)world.Characters.Find(BslValue.Of("guard"))!.Brain;
        for (int i = 0; i < 120 && !body.Fighting; i++) world.Step();
        Assert.True(body.Fighting);
        world.Scripts.Execute("chr_death_lock guard 1");
        world.Scripts.Execute("chr_set_health guard 0");
        world.Scripts.Execute("chr_set_health guard 50");
        Assert.Equal((AiState.Job, 0), (body.State, body.Ai.Knowledge.Contacts.Count));
    }

    [Fact]
    public void Awareness_is_suspicious_from_the_first_glance_until_back_on_the_job_and_alerted_in_combat()
    {
        var (brain, guard, konoko, _) = Setup();
        Assert.Equal(AiAwareness.Unaware, brain.Awareness);
        brain.Hear(Heard(AiSoundType.Interesting, konoko), true);
        Assert.Equal(AiAwareness.Suspicious, brain.Awareness);
        Run(brain, guard, 60);
        Assert.Equal(AiAwareness.Unaware, brain.Awareness);
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Assert.Equal(AiAwareness.Suspicious, brain.Awareness);
        brain.See(konoko, Sighting.Sight, true);
        Assert.Equal(AiAwareness.Alerted, brain.Awareness);
        Run(brain, guard, 180 + OnccAi.Default.LostContactDelay);   // the original's delay [L]
        Assert.Equal((AiState.Pursuit, AiAwareness.Suspicious), (brain.State, brain.Awareness));
    }

    [Fact]
    public void The_combat_script_runs_once_when_it_first_enters_combat()
    {
        // ai.md §1.1: the CHAR combat script, with the AI's name, in the Scripts phase of the tick it first fights; not
        // when it fights again in the same life.
        var guard = SpawnTests.Placement(2, "guard") with { FacingDegrees = 180, Scripts = CharacterScripts.None with { Combat = "fight_on" } };
        var world = LevelWorlds.World(LevelWorlds.Data(new[]
        {
            "func void main(void)\n{\nai2_spawn guard\nchr_invincible 0 1\n}\nfunc void fight_on(string ai_name)\n{\ndprint(ai_name)\n}",
        }, placements: new[] { LevelWorlds.Player(), guard }));
        var log = new List<string>();
        world.DebugPrinted += line => log.Add($"{line} {world.Tick}");
        world.Start();
        var brain = (ScriptedBrain)world.Characters.Find(BslValue.Of("guard"))!.Brain;
        int fought = -1;
        for (int i = 0; i < 120 && fought < 0; i++)
        {
            world.Step();
            if (brain.Fighting) fought = world.Tick - 1;
        }
        Assert.Equal(new[] { $"guard {fought}" }, log);
        // It forgets her (as when a contact leaves the world) and goes back to its job; it sees her again and fights again.
        brain.Ai.Forget(world.Player!);
        Assert.Equal(AiState.Job, brain.State);
        for (int i = 0; i < 120 && !brain.Fighting; i++) world.Step();
        Assert.True(brain.Fighting);
        Assert.Single(log);
    }

    [Fact]
    public void Brain_state_is_in_the_hash()
    {
        static ulong Hash(AiBrain b)
        {
            var h = new StateHasher();
            b.Hash(h);
            return h.Value;
        }

        var (brain, guard, konoko, _) = Setup();
        var (twin, guard2, konoko2, _) = Setup();
        Assert.Equal(Hash(brain), Hash(twin));
        brain.Tick();
        Assert.NotEqual(Hash(brain), Hash(twin));
        twin.Tick();
        Assert.Equal(Hash(brain), Hash(twin));
        brain.Hear(Heard(AiSoundType.Interesting, konoko), true);
        ulong glancing = Hash(brain);
        Assert.NotEqual(Hash(twin), glancing);
        twin.Hear(Heard(AiSoundType.Interesting, konoko2), true);
        Assert.Equal(glancing, Hash(twin));
        brain.Think(guard, false, false);
        twin.Think(guard2, true, false);   // locked in
        Assert.NotEqual(Hash(brain), Hash(twin));
    }

    // Ruling "Pursuit distance by path" [L]: the checks ask the body's route lengths (AiBrain.PathDistance; a fake here).

    [Fact]
    public void A_gunshot_with_no_route_to_it_glances_and_returns_to_the_job()
    {
        // 100 units away by line, but no route (a locked door): a glance of 120 ticks, the check again, the job.
        var (brain, guard, konoko, _) = Setup();
        var asked = new List<(Vector3 From, Vector3 To, float Limit)>();
        brain.PathDistance = (from, to, limit) =>
        {
            asked.Add((from, to, limit));
            return null;
        };
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Assert.Equal((AiState.Glance, 120, CharacterAlert.High), (brain.State, brain.Delay, brain.Alert.Level));
        Assert.Equal((Vector3.Zero, konoko.Position, 200f), asked[0]);
        Run(brain, guard, 120);
        Assert.Equal((AiState.Job, CharacterAlert.High), (brain.State, brain.Alert.Level));
        Assert.Equal(2, asked.Count);   // the initial check and the one after the glance
    }

    [Fact]
    public void A_gunshot_within_the_pursuit_distance_by_path_goes_there_at_once()
    {
        // A route of 150 (straight 100) is within 200: at once.
        var (brain, guard, konoko, _) = Setup();
        brain.PathDistance = (from, to, limit) => Vector3.Distance(from, to) * 1.5f is var d && d <= limit ? d : null;
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo), (brain.State, brain.Mode));
        Assert.Equal(konoko.Position, brain.Think(guard, false, false).MoveTo);
    }

    [Fact]
    public void A_contact_close_by_line_but_far_by_path_is_not_pursued()
    {
        // 100 by line but 300 round the wall: a glance, then (still 300) the job; by line alone it would have gone.
        var (brain, guard, konoko, _) = Setup();
        brain.PathDistance = (from, to, limit) => Vector3.Distance(from, to) * 3 is var d && d <= limit ? d : null;
        brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Assert.Equal((AiState.Glance, CharacterPursuit.Glance), (brain.State, brain.Mode));
        Run(brain, guard, 120);
        Assert.Equal(AiState.Job, brain.State);

        var (straight, guard2, konoko2, _) = Setup();
        straight.Hear(Heard(AiSoundType.Gunshot, konoko2), true);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo), (straight.State, straight.Mode));
    }

    [Fact]
    public void After_the_look_around_no_route_back_keeps_pursuing()
    {
        // [L]: after the look-around the leash is the route back to where it left its job: no route back pursues on (the
        // CHAR's Look for a strong contact at high alert), a route back of 250 (beyond 200) forgets and returns.
        foreach (float? back in new float?[] { null, 250 })
        {
            var (brain, guard, konoko, _) = Setup();
            brain.PathDistance = (from, to, limit) => to == Vector3.Zero ? back : Vector3.Distance(from, to);
            brain.Hear(Heard(AiSoundType.Gunshot, konoko), true);
            Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo), (brain.State, brain.Mode));
            guard.Controller.Teleport(konoko.Position);
            Arrive(brain, guard);
            Run(brain, guard, AiBrain.LookAroundTicks);
            if (back is null) Assert.Equal((AiState.Pursuit, CharacterPursuit.Look), (brain.State, brain.Mode));
            else Assert.Equal(AiState.Job, brain.State);
        }
    }

    [Fact]
    public void Pursuit_distance_0_and_forced_targets_still_always_pursue()
    {
        // No route anywhere: pursuit distance 0 still goes at once, and so does a forced target's pursuit once it is out
        // of sight (D9).
        var (always, _, konoko, _) = Setup(Profile(pursuitDistance: 0));
        always.PathDistance = (_, _, _) => null;
        always.Hear(Heard(AiSoundType.Gunshot, konoko), true);
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo), (always.State, always.Mode));

        var (brain, guard, target, _) = Setup();
        brain.PathDistance = (_, _, _) => null;
        brain.Force(target);
        Run(brain, guard, 100);
        var hiding = new Vector3(80, 0, -40);
        target.Controller.Teleport(hiding);
        Run(brain, guard, 180 + OnccAi.Default.LostContactDelay);   // the original's delay [L]
        Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo), (brain.State, brain.Mode));
        Assert.Equal(hiding, brain.Think(guard, false, false).MoveTo);
    }

    [Fact]
    public void After_the_target_dies_it_makes_sure_for_90_ticks_then_taunts_by_chance()
    {
        // [L] A guard with a loaded pistol that is not fighting hand to hand faces the dead target for DeadMakeSureDelay
        // (90) first; then the body flow (walk there, look InvestigateBodyDelay).
        var d = new CombatDriver(null, null, WeaponClasses.Library());
        var guard = d.Add(Vector3.Zero, 0, team: Teams.Syndicate, setup: CombatDriver.KonokoArmed);
        var konoko = d.Add(new Vector3(0, 0, -100), 0, team: Teams.Konoko);
        guard.Arm(new Weapon(WeaponClasses.Pistol(), WeaponClasses.Pistol().Data.MaxShots));
        var brain = new AiBrain(Profile()) { Body = guard };
        brain.Force(konoko);
        konoko.SetHealth(0);
        var decision = Run(brain, guard, 1);
        Assert.Equal((AiState.Combat, "make sure", (Fighter?)null), (decision.State, decision.Activity, decision.Fight));
        Assert.Same(konoko, brain.DeadTarget);
        Assert.True(decision.Face!.Value.Y < -0.99f);   // towards the body (−Z)
        Assert.Equal(brain.Clock + OnccAi.Default.DeadMakeSureDelay, brain.DeadTargetUntil);
        int sure = 1;
        while (Run(brain, guard, 1).Activity == "make sure") sure++;
        Assert.Equal(OnccAi.Default.DeadMakeSureDelay, sure);
        Assert.Equal(("check body", -1), (brain.Activity, brain.DeadTargetUntil));

        // Hand to hand (or without a gun) there is nothing to make sure of.
        (brain, guard, konoko, _) = Setup();
        brain.InMelee = true;
        brain.Force(konoko);
        konoko.SetHealth(0);
        Assert.Equal("check body", Run(brain, guard, 1).Activity);

        // A target it killed hand to hand: at the body, when it says its check-body line, it taunts by DeadTauntChance
        // (40 %): 400 seeds, within 4 σ; never without the kill.
        int taunts = 0, plain = 0;
        const int Seeds = 400;
        for (int seed = 0; seed < Seeds; seed++)
        {
            for (int killed = 0; killed < 2; killed++)
            {
                (brain, guard, konoko, _) = Setup(Profile() with { Seed = seed });
                brain.Force(konoko);
                brain.InMelee = true;
                if (killed == 1) brain.KilledInMelee();
                konoko.SetHealth(0);
                Run(brain, guard, 1);
                Arrive(brain, guard);
                bool taunted = false;
                for (int i = 0; i < OnccAi.Default.InvestigateBodyDelay; i++) taunted |= Run(brain, guard, 1).Play == AnimationType.Taunt;
                if (killed == 1 && taunted) taunts++;
                if (killed == 0 && taunted) plain++;
            }
        }
        double p = OnccAi.Default.DeadTauntChance / 100.0, sigma = Math.Sqrt(p * (1 - p) / Seeds);
        Assert.InRange(taunts / (double)Seeds, p - 4 * sigma, p + 4 * sigma);
        Assert.Equal(0, plain);
    }
}
