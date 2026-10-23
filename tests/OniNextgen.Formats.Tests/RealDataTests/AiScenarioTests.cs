using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Simulation;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>
/// Stealth, hearing and pursuit scenarios (spec §4) on box worlds with level 1's real classes (Konoko, striker_easy_1),
/// CMBT 0 and the real impact-effect AI sounds, both sets. Konoko starts at the origin facing +Z.
/// </summary>
public class AiScenarioTests(ITestOutputHelper output)
{
    private const string Striker = "striker_easy_1";

    private static IEnumerable<(string Set, AiClasses Classes)> Sets()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            yield return (set, AiWorlds.Classes(data));
        }
    }

    private static string Trace(ScriptedBrain b) =>
        $"{b.State} {b.Awareness} alert {b.Ai.Alert.Level} top {b.Ai.Knowledge.Top?.Kind}/{b.Ai.Knowledge.Top?.Strength} '{b.Activity}'";

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_guard_facing_away_does_not_notice_Konoko_walking_up_to_30_units_behind()
    {
        foreach (var (set, classes) in Sets())
        {
            var world = AiWorlds.World(classes, AiWorlds.Room(), new[] { AiWorlds.Guard(2, "guard", Striker, new Vector3(0, 0, 200), 0) });
            var guard = AiWorlds.Brain(world, "guard");
            int reached = -1;
            for (int i = 0; reached < 0 || world.Tick < reached + 600; i++)
            {
                AiWorlds.StepToward(world, new Vector3(0, 0, 170), walk: true);
                if (reached < 0 && world.Player!.Position.Z >= 169) reached = world.Tick;
                Assert.True(i < 2000, "she never got there");
                Assert.True(guard.Ai.Knowledge.Find(world.Player)?.Strength is null or <= ContactStrength.Weak, $"{set} {i}: {Trace(guard)}");
            }
            output.WriteLine($"{set}: konoko at {world.Player!.Position.Z:F1} from tick {reached}; {Trace(guard)}");
            Assert.InRange(world.Player!.Position.Z, 169, 171);
            Assert.Equal((AiState.Job, AiAwareness.Unaware, CharacterAlert.Low), (guard.State, guard.Awareness, guard.Ai.Alert.Level));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Walking_up_to_20_units_behind_is_safe_at_a_lull_guard_and_draws_a_glance_then_combat_at_a_low_guard()
    {
        // The original [L]: each footstep heard is a strong unimportant contact; at lull alert nothing happens (a run of
        // six would be interesting: she stops before), at low alert the guard glances, turns and sees her.
        foreach (var (set, classes) in Sets())
        foreach (var alert in new[] { CharacterAlert.Lull, CharacterAlert.Low })
        {
            var world = AiWorlds.World(classes, AiWorlds.Room(),
                new[] { AiWorlds.Guard(2, "guard", Striker, new Vector3(0, 0, 200), 0, alert) });
            world.Scripts.Execute("chr_invincible 0 1");
            var guard = AiWorlds.Brain(world, "guard");
            int glanced = -1, fought = -1, heard = 0;
            for (int i = 0; i < 900; i++)
            {
                AiWorlds.StepToward(world, new Vector3(0, 0, 180), walk: true);
                heard += world.Noise.Heard.Count(n => n.Source == AiNoiseSource.Footstep && Vector3.Distance(n.Position, guard.Character.Fighter.Position) <= 25);
                if (glanced < 0 && guard.State == AiState.Glance) glanced = world.Tick;
                if (fought < 0 && guard.State == AiState.Combat) fought = world.Tick;
            }
            output.WriteLine($"{set} {alert}: heard {heard} footsteps, glance at {glanced}, combat at {fought}; {Trace(guard)}");
            if (alert == CharacterAlert.Lull)
            {
                Assert.InRange(heard, 1, UnimportantCounter.DefaultCount - 1);
                Assert.Equal((-1, -1), (glanced, fought));
                Assert.Equal((AiState.Job, CharacterAlert.Lull), (guard.State, guard.Ai.Alert.Level));
                Assert.Equal((ContactKind.UnimportantSound, ContactStrength.Strong),
                    (guard.Ai.Knowledge.Find(world.Player)!.Kind, guard.Ai.Knowledge.Find(world.Player)!.Strength));
            }
            else
            {
                Assert.True(glanced > 0 && fought > glanced, $"{set}: glance {glanced} combat {fought}");
                Assert.Equal(AiState.Combat, guard.State);
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Sprinting_up_behind_a_guard_draws_a_glance_and_then_combat()
    {
        foreach (var (set, classes) in Sets())
        {
            var world = AiWorlds.World(classes, AiWorlds.Room(), new[] { AiWorlds.Guard(2, "guard", Striker, new Vector3(0, 0, 200), 0) });
            world.Scripts.Execute("chr_invincible 0 1");
            var guard = AiWorlds.Brain(world, "guard");
            int glanced = -1, fought = -1;
            for (int i = 0; i < 600 && fought < 0; i++)
            {
                AiWorlds.StepToward(world, new Vector3(0, 0, 140), sprint: true);
                if (glanced < 0 && guard.State == AiState.Glance)
                {
                    glanced = world.Tick;
                    Assert.Equal((ContactKind.InterestingSound, AiAwareness.Suspicious), (guard.Ai.Knowledge.Top!.Kind, guard.Awareness));
                }
                if (guard.State == AiState.Combat) fought = world.Tick;
            }
            output.WriteLine($"{set}: glance at {glanced}, combat at {fought}, konoko at {world.Player!.Position.Z:F1}; {Trace(guard)}");
            Assert.True(glanced > 0 && fought > glanced && fought - glanced <= 120, $"{set}: glance {glanced} combat {fought}");
            Assert.Equal(AiAwareness.Alerted, guard.Awareness);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_shot_in_the_next_room_draws_it_through_the_closed_door_but_running_and_fighting_do_not()
    {
        // A locked door in a wall at z 100; the guard 30 units behind it, its back to the door; Konoko runs back and forth
        // between z 50 and 90 (footsteps 80: within reach but for the door) and makes melee and danger noises; then a shot.
        foreach (var (set, classes) in Sets())
        foreach (bool open in new[] { false, true })
        {
            var door = DoorTests.Door(1, z: 100);
            var (collision, pieces, faces) = AiWorlds.TwoRoomsWithDoor(door, 100);
            var world = AiWorlds.World(classes, collision, new[] { AiWorlds.Guard(2, "guard", Striker, new Vector3(0, 0, 130), 0) },
                open ? "" : "door_lock 1", new[] { door }, pieces, faces);
            if (open)
            {
                world.Scripts.Execute("door_open 1");
                for (int i = 0; i < 120; i++) world.Step();
            }
            Assert.Equal(!open, world.Doors.All[0].Closed);
            var guard = AiWorlds.Brain(world, "guard");
            int heardAt = -1;
            for (int i = 0; i < 600 && heardAt < 0; i++)
            {
                AiWorlds.StepToward(world, new Vector3(0, 0, i / 60 % 2 == 0 ? 90 : 50));
                if (i % 100 == 50) world.Scripts.Execute("ai2_debug_makesound melee 150");
                if (i % 100 == 75) world.Scripts.Execute("ai2_debug_makesound danger 150");
                if (guard.Ai.Knowledge.Top is not null) heardAt = world.Tick;
            }
            output.WriteLine($"{set} door {(open ? "open" : "closed")}: heard at {heardAt}; {Trace(guard)}");
            if (open)
            {
                Assert.True(heardAt > 0);
                continue;
            }
            Assert.Equal(-1, heardAt);
            Assert.Equal((AiState.Job, AiAwareness.Unaware), (guard.State, guard.Awareness));

            world.PlayerBrain.Input = AiWorlds.Move(Vector2.Zero);
            world.Scripts.Execute("ai2_debug_makesound gunshot 300");
            world.Step();
            // Startled (Task 10): the animation plays before it runs to the door.
            Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo, CharacterAlert.High, "startle"),
                (guard.State, guard.Ai.Mode, guard.Ai.Alert.Level, guard.Activity));
            Assert.Equal(ContactKind.GunshotSound, guard.Ai.Knowledge.Top!.Kind);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void It_investigates_a_shot_looks_around_600_ticks_and_returns_to_its_job_when_the_contact_is_forgotten()
    {
        foreach (var (set, classes) in Sets())
        {
            var world = AiWorlds.World(classes, AiWorlds.Room(), new[] { AiWorlds.Guard(2, "guard", Striker, new Vector3(0, 0, 150), 0) });
            var guard = AiWorlds.Brain(world, "guard");
            world.Scripts.Execute("ai2_debug_makesound gunshot 300");
            world.Step();
            world.Player!.Controller.Teleport(new Vector3(0, 0, -3000));   // she is gone
            Assert.Equal((AiState.Pursuit, CharacterPursuit.GoTo), (guard.State, guard.Ai.Mode));
            int arrived = -1, back = -1;
            for (int i = 0; i < 6000 && back < 0; i++)
            {
                world.Step();
                if (arrived < 0 && guard.Activity.StartsWith("look around", StringComparison.Ordinal)) arrived = world.Tick;
                if (guard.State == AiState.Job) back = world.Tick;
            }
            var forgotten = guard.Ai.Knowledge.Find(world.Player);
            output.WriteLine($"{set}: arrived at {arrived}, back on the job at {back}, guard at {guard.Character.Fighter.Position}; {Trace(guard)}");
            Assert.InRange(arrived, 100, 400);
            Assert.InRange(Vector2.Distance(guard.Character.Fighter.Ground, Vector2.Zero), 0, AiBrain.ArriveDistance + 2);
            Assert.Equal(arrived + 900 + 3600, back);   // strong 900, weak 3600; the decay paused on the way there
            Assert.Equal((ContactStrength.Forgotten, CharacterAlert.High), (forgotten!.Strength, guard.Ai.Alert.Level));
            Assert.Empty(world.Brains.Unsticks);
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void A_guard_sees_Konoko_through_glass()
    {
        // Two guards facing Konoko 150 units away: a glass pane between her and the first, a wall between her and the second.
        foreach (var (set, classes) in Sets())
        {
            var collision = AiWorlds.Room()
                .Add(new Vector3(-60, 0, 74), new Vector3(-20, 60, 76), seeThrough: true)
                .Add(new Vector3(20, 0, 74), new Vector3(60, 60, 76));
            var world = AiWorlds.World(classes, collision, new[]
            {
                AiWorlds.Guard(2, "glass", Striker, new Vector3(-40, 0, 150), 180),
                AiWorlds.Guard(3, "wall", Striker, new Vector3(40, 0, 150), 180),
            });
            world.Player!.Controller.Teleport(new Vector3(0, 0, 0));
            var glass = AiWorlds.Brain(world, "glass");
            var wall = AiWorlds.Brain(world, "wall");
            for (int i = 0; i < AiVision.LookPeriod + 2; i++) world.Step();
            output.WriteLine($"{set}: glass {Trace(glass)}; wall {Trace(wall)}");
            Assert.Equal(AiState.Combat, glass.State);
            Assert.Equal((AiState.Job, (AiContact?)null), (wall.State, wall.Ai.Knowledge.Top));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Scenarios_are_tick_for_tick_reproducible()
    {
        foreach (var (set, classes) in Sets())
        {
            var runs = new List<ulong>[2];
            for (int r = 0; r < 2; r++)
            {
                var world = AiWorlds.World(classes, AiWorlds.Room(), new[]
                {
                    AiWorlds.Guard(2, "guard", Striker, new Vector3(0, 0, 200), 0),
                    AiWorlds.Guard(3, "other", Striker, new Vector3(60, 0, 260), 270, CharacterAlert.Lull),
                });
                runs[r] = new List<ulong>();
                for (int i = 0; i < 900; i++)
                {
                    AiWorlds.StepToward(world, new Vector3(0, 0, 140), sprint: true);
                    runs[r].Add(world.StateHash());
                }
                Assert.Equal(AiState.Combat, AiWorlds.Brain(world, "guard").State);
            }
            Assert.Equal(runs[0], runs[1]);
            output.WriteLine($"{set}: {runs[0].Count} hashes equal, last {runs[0][^1]:x16}");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void The_startle_animation_plays_out_before_the_fight()
    {
        // R-Startle: a shot behind a low guard startles it (STARTLE back, high alert); Konoko then stands in front of it.
        // The animation plays out ("startle"), then the guard fights her, without a second startle.
        foreach (var (set, classes) in Sets())
        {
            var world = AiWorlds.World(classes, AiWorlds.Room(), new[] { AiWorlds.Guard(2, "guard", Striker, new Vector3(0, 0, 100), 0) });
            world.Scripts.Execute("chr_invincible 0 1");
            var guard = AiWorlds.Brain(world, "guard");
            var body = guard.Character.Fighter;
            world.Scripts.Execute("ai2_debug_makesound gunshot 300");
            world.Step();
            world.Step();
            Assert.Equal((AnimationType.StartleBk, "startle", CharacterAlert.High), (body.Controller.Animation.Type, guard.Activity, guard.Ai.Alert.Level));
            world.Player!.Controller.Teleport(new Vector3(0, 0, 150));
            int startles = 1, startleTicks = 1, fought = -1;
            var last = body.Controller.Animation;
            for (int i = 0; i < 300 && fought < 0; i++)
            {
                world.Step();
                var a = body.Controller.Animation;
                if (a != last && a.Type is AnimationType.StartleFw or AnimationType.StartleLt or AnimationType.StartleBk or AnimationType.StartleRt)
                    startles++;
                last = a;
                if (guard.Activity == "startle") startleTicks++;
                else if (guard.Activity.StartsWith("fight", StringComparison.Ordinal)) fought = world.Tick;
            }
            output.WriteLine($"{set}: startle for {startleTicks} ticks ({last.Name}), then '{guard.Activity}' from tick {fought}");
            Assert.Equal(1, startles);
            Assert.True(fought > 0 && startleTicks > 10);
            Assert.Equal(AiState.Combat, guard.State);
        }
    }
}
