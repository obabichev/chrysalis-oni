using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using static OniNextgen.Formats.Tests.Simulation.TriggerVolumeTests;

namespace OniNextgen.Formats.Tests.Simulation;

/// <summary>The playthrough step file and its runner (spec Done-when 3; the ruling "Playthrough route").</summary>
public class PlaythroughTests
{
    /// <summary>
    /// A level with two volumes (<c>hall</c> over x 0…20, z 30…50, calling <c>hall_in</c>; <c>yard</c> over x 100…120,
    /// calling <c>yard_in</c>, which sets objective 2 of <see cref="TextStateTests.Text"/>) and console 7 at (0, 0, −60) whose use runs <c>console_used</c>
    /// (which wins the level after 30 ticks).
    /// </summary>
    private static LevelWorld World()
    {
        var hall = Volume(1, "hall", entry: "hall_in", inside: "", exit: "");
        var yard = Volume(2, "yard", corner: new Vector3(100, 0, 30), entry: "yard_in", inside: "", exit: "");
        var console = ConsoleTests.Facing(9100, 7, 0, -60, events: ConsoleTests.Script("console_used"));
        var objects = LevelWorlds.Objects(volumes: new[] { hall, yard }, consoles: new[] { console });
        var data = LevelWorlds.Data(new[]
        {
            "func void main(void)\n{\ndprint(\"main\")\n}\n" +
            "func void hall_in(string who)\n{\ndprint(\"hall\")\n}\n" +
            "func void yard_in(string who)\n{\nobjective_set 2 silent\n}\n" +
            "func void console_used(string who)\n{\nsleep 30\nwin\n}",
        }, objects: objects, sounds: ConsoleTests.Sounds(), gameSounds: ConsoleTests.GameSounds(), text: TextStateTests.Text(),
            setups: new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = ConsoleTests.Konoko });
        var world = LevelWorlds.World(data);
        world.Start();
        return world;
    }

    /// <summary>Runs <paramref name="run"/> on <paramref name="world"/> as Play does: its input, then a step, until it ends (or 5,000 ticks).</summary>
    private static int Drive(Playthrough run, LevelWorld world)
    {
        int ticks = 0;
        for (; ticks < 5000; ticks++)
        {
            var input = run.Next(world, 0);
            if (run.Finished || run.Failed) break;
            world.PlayerBrain.Input = input ?? new PlayerInput(0, 0, 0);
            world.Step();
        }
        return ticks;
    }

    [Theory]
    [InlineData("stage a\nwait volume hall\nfly away", "playthrough line 3: unknown step 'fly away'")]
    [InlineData("wait sunrise", "playthrough line 1: unknown wait condition 'sunrise'")]
    [InlineData("# a comment\n\nwait objective", "playthrough line 3: wait objective needs a value")]
    [InlineData("wait ticks x", "playthrough line 1: bad number 'x'")]
    [InlineData("wait modal soon", "playthrough line 1: unexpected 'soon' (only 'within TICKS' may follow)")]
    [InlineData("input fly:1s", "playthrough line 1: unknown action 'fly' in step 'fly:1s' (known: wait, forward, back, left, right, walk, sprint, jump, crouch, punch, kick, fire, fire2, reload, swap, drop, use, hypo, skip, objective)")]
    [InlineData("goto flag x", "playthrough line 1: unknown step 'goto flag x'")]
    [InlineData("stage", "playthrough line 1: a stage needs a name")]
    public void Parse_errors_name_the_line(string text, string message)
    {
        var ex = Assert.Throws<FormatException>(() => Playthrough.Parse(text));
        Assert.Equal(message, ex.Message);
    }

    [Fact]
    public void A_wait_that_times_out_fails_naming_its_line_and_stage()
    {
        var run = Playthrough.Parse("stage opening\nwait ticks 5\nstage objective\nwait objective 5 within 30\nwait ticks 10");
        Assert.Equal(2, run.Stages);
        var world = World();
        Drive(run, world);
        Assert.True(run.Failed);
        Assert.False(run.Finished);
        Assert.Equal(1, run.StagesDone);
        Assert.Equal("line 4 (objective): wait objective 5: timed out after 30 ticks at level 1 tick 35", run.Status);
        Assert.StartsWith("playthrough level 1 ?: stages 1/2 FAILED line 4 (objective)", run.Line);
        Assert.Null(run.Next(world, 0));
    }

    [Fact]
    public void A_route_walks_volumes_and_uses_a_console_to_the_level_end()
    {
        var run = Playthrough.Parse(
            "stage hall\ngoto volume hall\nwait function hall_in\n" +
            "stage yard\ngoto volume yard   # the entry script sets the objective\nwait volume yard\nwait objective 2\n" +
            "stage console\ngoto console 7\nuse\nwait function console_used within 120\nwait ticks 40\nconsole dprint(\"cheat\")");
        run.DataSet = "test";
        var world = World();
        var lines = new List<string>();
        world.DebugPrinted += lines.Add;
        int ticks = Drive(run, world);
        Assert.True(run.Finished, run.Status);
        Assert.False(run.Failed);
        Assert.Equal((3, 3), (run.StagesDone, run.Stages));
        Assert.Equal(LevelOutcome.Won, world.Outcome);
        Assert.Equal(new[] { "hall", "cheat" }, lines);
        Assert.Equal(2, world.Text.Objective);
        Assert.True(world.Consoles.WithId(7).Single().Used);
        Assert.Equal(ticks, run.Ticks);
        Assert.Equal($"playthrough level 1 test: stages 3/3 level 1 opening reached at tick {ticks} errors=0 stubs=- missing=-", run.Line);
    }

    [Fact]
    public void A_function_wait_counts_entries_since_the_previous_wait_only()
    {
        // hall_in and yard_in run during the gotos: the function waits right after them see them (one after the other);
        // behind a wait on something else it is stale.
        var fresh = Playthrough.Parse("goto volume hall\ngoto volume yard\nwait function hall_in within 30\nwait function yard_in within 30");
        Drive(fresh, World());
        Assert.True(fresh.Finished, fresh.Status);

        var stale = Playthrough.Parse("goto volume hall\nwait ticks 5\nwait function hall_in within 30");
        Drive(stale, World());
        Assert.True(stale.Failed);
        Assert.Contains("wait function hall_in: timed out", stale.Status);
    }

    [Fact]
    public void A_failing_console_line_fails_the_run_and_input_steps_face_her_way()
    {
        var run = Playthrough.Parse("input forward:30t\nconsole chr_set_health(\n");
        var world = World();
        var player = world.Player!;
        player.Controller.SetFacing(MathF.PI / 2);   // facing +X: "forward" runs along +X, whatever the host camera
        Drive(run, world);
        Assert.True(player.Position.X > 5, $"ran to {player.Position}");
        Assert.True(MathF.Abs(player.Position.Z) < 1, $"ran to {player.Position}");
        Assert.True(run.Failed);
        Assert.StartsWith("line 2 (start): console chr_set_health(: console line failed: ", run.Status);
    }

    [Fact]
    public void Lesson_waits_need_a_new_stall_turns_turn_her_under_locked_keys_and_gotos_reach_characters_and_points()
    {
        var hall = Volume(1, "hall", entry: "", inside: "", exit: "");
        var console = ConsoleTests.Facing(9100, 7, 0, -60, flags: ConsoleFlags.None);
        var walker = SpawnTests.Placement(2, "walker", team: CharacterTeam.TCTF);
        var world = LevelWorlds.World(LevelWorlds.Data(new[]
        {
            "func void main(void)\n{\nai2_spawn walker\nlock_keys\ntrigvolume_enable hall 0\n}\n" +
            "func void spawned(string who) { }\n" +
            "func void lesson(void)\n{\nchr_wait_animtype 0 standing_turn_left standing_turn_right\ndprint(\"one\")\nsleep 20\n" +
            "lock_keys keys_crouch\nchr_wait_animtype 0 crouch\ndprint(\"two\")\nconsole_activate 7\ntrigvolume_enable hall 1\n}",
        }, placements: new[] { LevelWorlds.Player(), walker }, objects: LevelWorlds.Objects(volumes: new[] { hall }, consoles: new[] { console }),
            sounds: ConsoleTests.Sounds(), gameSounds: ConsoleTests.GameSounds(),
            setups: new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = ConsoleTests.Konoko }));
        world.Start();
        world.Scripts.Execute("lesson");
        var lines = new List<string>();
        world.DebugPrinted += lines.Add;
        var run = Playthrough.Parse(
            "wait stalled chr_wait_animtype\nturn 90\nwait stalled chr_wait_animtype within 120\ninput crouch:20t\n" +
            "wait active 7 within 120\nwait enabled hall\ngoto character walker\nwait ticks 2\ngoto point 30 5 -20 90\nwait ticks 1");
        var konoko = world.Player!;
        var them = world.Characters.Find(BslValue.Of("walker"))!.Fighter;
        int ticks = 0;
        for (; ticks < 1000 && !run.Finished && !run.Failed; ticks++)
        {
            var input = run.Next(world, 0);
            if (run.Status.Contains("wait ticks 2") && konoko.Controller.OnFloor)
            {
                // goto character: CharacterDistance in front of it, facing it.
                var ahead = new Vector3(MathF.Sin(them.Facing), 0, MathF.Cos(them.Facing));
                var spot = them.Position + ahead * Playthrough.CharacterDistance;
                Assert.True(Vector2.Distance(konoko.Ground, new Vector2(spot.X, spot.Z)) < 1, $"at {konoko.Position}, not {spot}");
                Assert.Equal(them.Facing + MathF.PI, konoko.Facing + (konoko.Facing < 0 ? 2 * MathF.PI : 0), 3);
            }
            world.PlayerBrain.Input = input ?? new PlayerInput(0, 0, 0);
            world.Step();
        }
        Assert.True(run.Finished, run.Status);
        Assert.Equal(new[] { "one", "two" }, lines);   // the second wait needed the second stall, not the first again
        Assert.Equal(30, konoko.Position.X, 3);
        Assert.Equal(-20, konoko.Position.Z, 3);
        Assert.Equal(MathF.PI / 2, konoko.Facing, 3);   // the point's facing, in degrees
    }

    /// <summary>A started level with Konoko (invincible) at the origin and a Syndicate guard at (0, 0, 50) facing +X.</summary>
    private static LevelWorld GuardWorld()
    {
        var guard = SpawnTests.Placement(2, "guard") with { Scripts = CharacterScripts.None };
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void)\n{\nai2_spawn guard\n}" },
            placements: new[] { LevelWorlds.Player(), guard }));
        world.Start();
        world.Scripts.Execute("chr_invincible 0 1");
        return world;
    }

    [Fact]
    public void Wait_aware_parses_and_waits_for_awareness_alert_or_state()
    {
        // Alert levels are "at least", states "is"; suspicious is any mark ("?" or "!"); ai2_attack makes the guard fight
        // at once.
        var run = Playthrough.Parse(
            "stage calm\nwait aware guard unaware within 5\nwait aware guard job within 5\nwait aware guard lull within 5\n" +
            "stage told\nconsole ai2_setalert guard medium\nwait aware guard low within 5\nwait aware guard medium within 5\n" +
            "stage attacked\nconsole ai2_attack guard konoko\nwait aware guard alerted within 10\nwait aware guard combat within 10\n" +
            "wait aware guard suspicious within 1\nwait aware guard high within 10");
        var world = GuardWorld();
        var guard = (ScriptedBrain)world.Characters.Find(BslValue.Of("guard"))!.Brain;
        Assert.Equal((AiAwareness.Unaware, AiState.Job, CharacterAlert.Low), (guard.Awareness, guard.State, guard.Ai.Alert.Level));
        Drive(run, world);
        Assert.True(run.Finished, run.Status);
        Assert.Equal((3, 3), (run.StagesDone, run.Stages));
        Assert.Equal((AiAwareness.Alerted, AiState.Combat), (guard.Awareness, guard.State));

        // A state it is not in times out (a panic is for non-combatants), and so does a missing character.
        var never = Playthrough.Parse("wait aware guard panic within 20");
        Drive(never, GuardWorld());
        Assert.Equal("line 1 (start): wait aware guard panic: timed out after 20 ticks at level 1 tick 20", never.Status);
        var nobody = Playthrough.Parse("wait aware nobody job within 20");
        Drive(nobody, GuardWorld());
        Assert.True(nobody.Failed);
    }

    [Fact]
    public void Hold_fails_the_stage_when_the_condition_breaks()
    {
        // A hold watches while the steps after it run; the run ends only after it has held its ticks. Konoko is in the
        // guard's peripheral view (it glances at her 13 ticks in), so it ignores her here.
        var quiet = Playthrough.Parse("console ai2_makeignoreplayer guard 1\nhold guard unaware for 120\nwait ticks 10");
        int ticks = Drive(quiet, GuardWorld());
        Assert.True(quiet.Finished, quiet.Status);
        Assert.Equal(120, ticks);

        // ai2_attack alerts the guard 20 ticks in: the hold fails at once, naming its line and stage.
        var broken = Playthrough.Parse("stage sneak\nconsole ai2_makeignoreplayer guard 1\nhold guard unaware for 600\nwait ticks 20\n" +
                                       "console ai2_attack guard konoko\nwait ticks 100");
        var world = GuardWorld();
        ticks = Drive(broken, world);
        Assert.True(broken.Failed);
        Assert.Equal(0, broken.StagesDone);
        Assert.Equal("line 3 (sneak): hold guard unaware for 600: broke at level 1 tick 21 (alerted, combat, alert combat)", broken.Status);
        Assert.Equal(21, ticks);
    }

    /// <summary>A started <see cref="MeleeSamples.Gang"/> level (Konoko invincible, the guards set on her).</summary>
    private static LevelWorld GangWorld(int count, MeleeProfile? profile = null)
    {
        var world = LevelWorlds.World(MeleeSamples.Gang(count, profile: profile));
        world.Start();
        return world;
    }

    [Fact]
    public void Hold_attackers_counts_the_ais_attacking_the_character_and_wait_thrown_waits_for_a_throw()
    {
        // 5b-3 Task 11 (the ai-check's melee stages): three guards on Konoko share her two attack tokens, so a hold of at
        // most two attackers holds; at most one breaks, naming the count. A guard whose profile throws throws her.
        var two = Playthrough.Parse("stage gang\nhold 0 attackers at most 2 for 900\nwait ticks 10");
        var world = GangWorld(3);
        int ticks = Drive(two, world);
        Assert.True(two.Finished, two.Status);
        Assert.Equal(900, ticks);
        Assert.Equal(0, world.Brains.Attackers(world.Characters.Find(BslValue.Of("g0"))!.Fighter));   // nobody attacks the guards

        var one = Playthrough.Parse("stage gang\nhold 0 attackers at most 1 for 900\nwait ticks 10");
        Drive(one, GangWorld(3));
        Assert.True(one.Failed);
        Assert.Matches(@"^line 2 \(gang\): hold 0 attackers at most 1 for 900: broke at level 1 tick \d+ \(2 attackers\)$", one.Status);

        var thrower = MeleeSamples.Profile(MeleeSamples.Technique("Throw", 80, MeleeSamples.Close(0, 10, 4.5f), MeleeSamples.Throw("P_Front")));
        var thrown = Playthrough.Parse("stage throw\nwait thrown 0 within 600");
        Drive(thrown, GangWorld(1, thrower));
        Assert.True(thrown.Finished, thrown.Status);
        var never = Playthrough.Parse("stage throw\nwait thrown 0 within 300");
        Drive(never, GangWorld(1));   // punches and kicks only
        Assert.Equal("line 2 (throw): wait thrown 0: timed out after 300 ticks at level 1 tick 300", never.Status);
    }

    [Fact]
    public void A_brawl_fails_at_once_when_she_dies()
    {
        // Play-through 3: knocked off level 8's roof, the landing killed her (lethal for anyone, R-FallDamage), and the brawl
        // went on for 80,000 ticks with her body put back on the roof, reported as "still has 224 health".
        var world = GangWorld(1);
        var her = world.Player!;
        her.Invincible = false;
        var run = Playthrough.Parse("stage fight\nbrawl character g0 for 3000");
        run.Next(world, 0);
        world.Step();
        her.SetHealth(0);
        Drive(run, world);
        Assert.True(run.Failed);
        Assert.Matches(@"^line 2 \(fight\): brawl character g0 for 3000: she died at level 1 tick \d+ ", run.Status);
    }

    [Fact]
    public void Knocked_off_the_roof_in_a_brawl_she_is_put_back_where_she_stood_before_she_lands()
    {
        // Play-through 3: off level 8's roof she was only put back once she had landed 750 units down, which kills anyone.
        var roof = BoxCollisionWorld.Flat().Add(new Vector3(500, 0, -100), new Vector3(700, 300, 100));
        var world = LevelWorlds.World(MeleeSamples.Gang(1), collision: roof);
        world.Start();
        world.Step();
        var her = world.Player!;
        var foe = world.Characters.Find(BslValue.Of("g0"))!.Fighter;
        foe.Controller.Teleport(new Vector3(620, 300, 0));
        foe.Invincible = true;   // her blows neither end the brawl nor knock it off for good
        her.Controller.Teleport(new Vector3(600, 300, 0));
        var run = Playthrough.Parse("stage fight\nbrawl character g0 for 3000");
        void Tick()
        {
            world.PlayerBrain.Input = run.Next(world, 0) ?? new PlayerInput(0, 0, 0);
            world.Step();
        }
        for (int i = 0; i < 20; i++) Tick();
        her.Controller.Teleport(new Vector3(760, 300, 0));   // over the edge
        float lowest = float.MaxValue;
        for (int i = 0; i < 300 && !run.Failed && !run.Finished; i++)
        {
            Tick();
            lowest = MathF.Min(lowest, her.Position.Y);
        }
        Assert.False(run.Failed, run.Status);
        Assert.InRange(lowest, 300 - 60, 301);
        Assert.False(run.Finished, run.Status);
        Assert.InRange(her.Position.X, 500, 700);
        Assert.True(her.Controller.OnFloor);
        Assert.Equal(300, her.Position.Y, 1);
    }

    [Fact]
    public void While_waiting_for_a_throw_she_gets_up_when_knocked_down()
    {
        // Final review (a): low-first techniques may now reach her lying, so a striker can keep her down. While `wait
        // thrown` waits she faces the AI fighting her and presses forward when she lies on the floor, as a player would,
        // so the throw can still come: knocked down at the start, a throwing guard throws her once she is up.
        var thrower = MeleeSamples.Profile(MeleeSamples.Technique("Throw", 80, MeleeSamples.Close(0, 10, 4.5f), MeleeSamples.Throw("P_Front")));
        var world = GangWorld(1, thrower);
        world.Player!.Controller.TryStart(AnimationType.KnockdownHead, force: true);
        var run = Playthrough.Parse("stage throw\nwait thrown 0 within 1200");
        Drive(run, world);
        Assert.True(run.Finished, run.Status);
    }

    /// <summary>
    /// Two rooms, 4-unit cells: room 0 (x 0..44) and room 1 (x 52..96), z 0..16, a door frame at x 48 with door 1 in it;
    /// the guard (TCTF; Konoko is far outside every room) at (8, 0, 6), flag 1 at (88, 0, 6) beyond the door, flag 2 at
    /// (16, 0, 6) back in room 0.
    /// </summary>
    private static LevelWorld RouteWorld()
    {
        var guard = SpawnTests.Placement(2, "guard", team: CharacterTeam.TCTF) with { Position = new Vector3(8, 0, 6), Scripts = CharacterScripts.None };
        return NavWorlds.World(NavWorlds.FromMap(4,
                "............D............",
                "............D............",
                "............D............",
                "............D............"), new Vector3(-400, 0, -400), new[] { guard },
            new[] { NavWorlds.Door(1, new Vector3(48, 0, 6), yaw: 90, radius: 12) },
            flags: new[] { PathFollowerTests.Flag(1, 88, 6), PathFollowerTests.Flag(2, 16, 6) }, doorHalfWidth: 8);
    }

    [Fact]
    public void Wait_route_waits_for_an_order_to_be_walked_or_to_end_in_a_path_error()
    {
        // Milestone 5b-2: done once the order is walked (through the door), nopath once the order ends in a path error
        // (the door locked behind it: no route back, four errors skip the point).
        var run = Playthrough.Parse("stage through\nconsole ai2_movetoflag guard 1\nwait route guard done within 900\n" +
                                    "stage locked\nconsole door_lock 1\nconsole ai2_movetoflag guard 2\nwait route guard nopath within 600");
        var world = RouteWorld();
        Drive(run, world);
        Assert.True(run.Finished, run.Status);
        Assert.Equal(new[] { "nopath guard movetoflag 2 #0" }, world.Brains.PathErrors);

        // A path error is not done: the wait times out.
        var never = Playthrough.Parse("console door_lock 1\nconsole ai2_movetoflag guard 1\nwait route guard done within 400");
        Drive(never, RouteWorld());
        Assert.Equal("line 3 (start): wait route guard done: timed out after 400 ticks at level 1 tick 400", never.Status);
    }

    [Theory]
    [InlineData("wait route guard soon", "playthrough line 1: unknown route keyword 'soon' (known: done, nopath)")]
    [InlineData("wait route guard", "playthrough line 1: wait route needs a character and a keyword")]
    [InlineData("wait aware guard sleepy", "playthrough line 1: unknown awareness keyword 'sleepy' (known: unaware, suspicious, alerted, lull, low, medium, high, combat, job, glance, pursuit, panic, alarm)")]
    [InlineData("wait aware guard", "playthrough line 1: wait aware needs a character and a keyword")]
    [InlineData("hold guard dozing for 60", "playthrough line 1: unknown awareness keyword 'dozing' (known: unaware, suspicious, alerted, lull, low, medium, high, combat, job, glance, pursuit, panic, alarm)")]
    [InlineData("hold guard job", "playthrough line 1: unknown step 'hold guard job'")]
    [InlineData("hold guard job for x", "playthrough line 1: unknown step 'hold guard job for x'")]
    [InlineData("hold 0 attackers at most two for 60", "playthrough line 1: unknown step 'hold 0 attackers at most two for 60'")]
    [InlineData("wait thrown", "playthrough line 1: wait thrown needs a value")]
    [InlineData("wait aware guard job within", "playthrough line 1: unexpected 'within' (only 'within TICKS' may follow)")]
    public void Unknown_keyword_is_a_parse_error(string text, string message)
    {
        var ex = Assert.Throws<FormatException>(() => Playthrough.Parse(text));
        Assert.Equal(message, ex.Message);
    }

    [Fact]
    public void A_skip_step_waits_for_its_span_and_runs_it_unseen()
    {
        var world = LevelWorlds.World(LevelWorlds.Data(new[]
        {
            "func void main(void)\n{\nsleep 20\nbegin_cutscene\nsleep 300\nend_cutscene\ndprint(\"after\")\n}",
        }));
        world.Start();
        var run = Playthrough.Parse("skip within 100\nwait ticks 1");
        var lines = new List<string>();
        world.DebugPrinted += lines.Add;
        Drive(run, world);
        Assert.True(run.Finished, run.Status);
        Assert.Equal(new[] { "after" }, lines);
        Assert.Single(run.Skips);
        Assert.EndsWith("stopped by end_cutscene", run.Skips[0]);
        Assert.True(world.Tick >= 320);
    }

    private static LevelWorld ArmedGang(int count)
    {
        var world = LevelWorlds.World(MeleeSamples.Gang(count, armory: MeleeSamples.ArmedPistols, weapon: "pistol"));
        world.Start();
        return world;
    }

    [Fact]
    public void Wait_gun_watches_the_gun_body_and_hold_friendlyfire_watches_its_shots()
    {
        // 5b-4 Task 10: an armed guard 40 units ahead of her shoots (fired), its mode is Shoot, it is armed.
        var run = Playthrough.Parse("stage gun\nwait gun g0 armed within 10\nwait gun g0 shoot within 30\nwait gun g0 fired within 600\n" +
                                    "hold g0 friendlyfire none for 300\nwait ticks 10");
        Drive(run, ArmedGang(1));
        Assert.True(run.Finished, run.Status);
        var never = Playthrough.Parse("stage gun\nwait gun g0 charge within 120");
        Drive(never, ArmedGang(1));
        Assert.StartsWith("line 2 (gun): wait gun g0 charge: timed out after 120 ticks at level 1 tick 120 (fight konoko; ", never.Status);

        // Three guards in a row on her: g1 stands between g0's muzzle and her only if placed so; put g1 in g0's line and
        // the hold must still hold (the line of fire keeps g0's trigger), while a guard shot by g0 would break it.
        var line = ArmedGang(2);
        var g0 = line.Characters.Find(BslValue.Of("g0"))!.Fighter;
        var g1 = line.Characters.Find(BslValue.Of("g1"))!.Fighter;
        g1.Controller.Teleport(new Vector3(g0.Position.X / 2, 0, 20));
        var safe = Playthrough.Parse("stage line\nhold g0 friendlyfire none for 600\nwait ticks 10");
        Drive(safe, line);
        Assert.True(safe.Finished, safe.Status);
        Assert.Empty(line.Brains.FriendlyFire);
    }

    [Theory]
    [InlineData("wait gun g0", "playthrough line 1: wait gun needs a character and a keyword")]
    [InlineData("wait gun g0 sideways", "playthrough line 1: unknown gun keyword 'sideways' (known: fired, reloaded, dodged, armed, unarmed, shoot, charge, stare, melee, nogun, getgun, shell, advance, stomp, thunderbolt, fireball, teleport, hurther)")]
    [InlineData("hold g0 friendlyfire some for 10", "playthrough line 1: unknown step 'hold g0 friendlyfire some for 10'")]
    public void Gun_steps_are_checked_when_parsed(string line, string message) =>
        Assert.Equal(message, Assert.Throws<FormatException>(() => Playthrough.Parse(line)).Message);

    [Fact]
    public void A_gunman_leaving_the_world_reports_what_it_did()
    {
        // 5b-4 Task 10: the numbers of a scenario's gunman: the line when it leaves, or every line at the end of a test.
        var world = ArmedGang(1);
        for (int i = 0; i < 600; i++) world.Step();
        var lines = new List<string>();
        world.Log.Output = lines.Add;
        var line = world.Brains.GunStat(world.Characters.Find(BslValue.Of("g0"))!);
        Assert.Matches(@"^gunstat g0 pulls [1-9]\d* shots [1-9]\d* hits \d+ damage \d+ dodges \d+ alarms 0 mode \w+$", line);
        world.Scripts.Execute("chr_delete g0");
        Assert.Single(lines, l => l.StartsWith("gunstat g0 ", StringComparison.Ordinal));
    }

    [Fact]
    public void Wait_gun_reloaded_sees_the_magazine_rise_and_shoot_a_charge_at_its_stop()
    {
        var (world, guard, _) = AiFights.Gunman(CombatProfile.BuiltIn, new Vector3(0, 0, 100), infinite: false, spares: 1);
        guard.Arm(new Weapon(WeaponClasses.Pistol(), 0));
        guard.Inventory.Clips = 1;
        var run = Playthrough.Parse("stage reload\nwait gun guard reloaded within 300");
        Drive(run, world);
        Assert.True(run.Finished, run.Status);
        var (w2, _, _) = AiFights.Gunman(CombatChoiceTests.Pursuit, new Vector3(0, 0, 300));
        var charge = Playthrough.Parse("stage charge\nwait gun guard charge within 30\nwait gun guard shoot within 900");
        Drive(charge, w2);
        Assert.True(charge.Finished, charge.Status);
    }

    [Fact]
    public void Shoot_character_aims_at_it_and_fires()
    {
        var world = ArmedGang(1);
        var her = world.Player!;
        var pistol = WeaponClasses.Pistol();
        her.Arm(new Weapon(pistol, pistol.Data.MaxShots, true));
        var run = Playthrough.Parse("stage shoot\nshoot character g0 for 200");
        Drive(run, world);
        Assert.True(run.Finished, run.Status);   // that it fires is the level 3 ai-check's: the synthetic barrel has no aim to settle
    }
}
