using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Simulation;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>
/// Spec §8.5–§8.7 (Task 12): the check's tape, its harness actions and replay, its choice of save moments, and the harness
/// going on in a restored world. The Godot run (scripts/saves-check.sh) does the same with real collision; these pin the
/// logic on boxes.
/// </summary>
public class SaveCheckTests
{
    /// <summary>The synthetic driver level with a thug whose death runs a function that does not win: a kill, a console, a win.</summary>
    private static LevelWorld KillConsoleWin() => ObjectiveDriverTests.World(
        "func void boss_down(string who)\n{\n}\nfunc void watcher(void)\n{\nchr_wait_health konoko 0\n}\n" +
        "func void oops(void)\n{\nsleep 10\nno_such_command 3\n}\nfunc void doom(void)\n{\nsleep 400\nchr_set_health bystander 0\n}",
        ObjectiveDriverTests.Boss(), new CharacterPlacement(3, "thug", "bystander", "", new Vector3(400, 0, 400), 0, CharacterFlags.None, CharacterTeam.TCTF));

    private static LevelWorld Fresh(LevelWorld world) => LevelWorlds.World(world.Data);

    /// <summary>
    /// A host as Play is (one Step per frame, the check after it, the replay frame by frame), for <paramref name="frames"/> frames.
    /// <paramref name="harness"/> gives the frame's input and may act through <see cref="HarnessActions"/>; <paramref name="tamper"/>
    /// runs before a replayed frame (index) to change what the replay does. Returns the world the run ended in.
    /// </summary>
    private static LevelWorld Run(LevelWorld world, SaveCheck check, int frames, Func<LevelWorld, PlayerInput> harness, List<string> printed,
        Action<LevelWorld, int>? tamper = null)
    {
        int replay = 0;
        for (int frame = 0; frame < frames; frame++)
        {
            if (check.Replaying)
            {
                tamper?.Invoke(world, replay);
                check.ReplayFrame(world, replay);
                var w = world;
                if (check.AfterReplayTick(world, replay, () => w.Capture("test"), printed.Add)) replay = 0;
                else replay++;
                continue;
            }
            if (world.Tape is { } tape) tape.Frame = frame;
            world.PlayerBrain.Input = harness(world);
            world.Step();
            var current = world;
            if (check.AfterRunTick(world, () => current.Capture("test"), printed.Add) is { } saved)
            {
                var twin = Fresh(world);
                twin.Restore(Snapshot.Parse(saved.ToBytes()));
                world = twin;
            }
        }
        return world;
    }

    /// <summary>She walks back and forth; at 320 she is moved and turned, at 350 the thug is shot, at 360 made invincible and at 380 shot again, at 400 a console line activates console 7.</summary>
    private static PlayerInput Harness(LevelWorld world)
    {
        var her = world.Player!;
        var hands = HarnessActions.On(world);
        switch (world.Tick)
        {
            case 320:
                hands.Teleport(her, new Vector3(5, 1, 5));
                hands.Face(her, 1.2f);
                hands.Moved(her);
                break;
            case 350:
                hands.Shot(world.Characters.Find(BslValue.Of("boss"))!.Fighter, 10, Vector3.UnitZ);
                break;
            case 360:
                hands.Invincible(world.Characters.Find(BslValue.Of("boss"))!.Fighter, true);
                break;
            case 380:
                hands.Shot(world.Characters.Find(BslValue.Of("boss"))!.Fighter, 10, Vector3.UnitZ);   // it takes none now
                break;
            case 400:
                Assert.True(hands.Console("console_activate 7").Ok);
                break;
        }
        return new PlayerInput(world.Tick % 200 < 100 ? 1 : 0, 0, 0.3f);
    }

    [Fact]
    public void A_tape_replays_a_stretch_with_its_harness_actions_to_the_same_hash()
    {
        var world = KillConsoleWin();
        int health = world.Characters.Find(BslValue.Of("boss"))!.Fighter.Health;
        var check = new SaveCheck(1, 200);
        var printed = new List<string>();
        // The window opens at 300 (no row is live before), runs to 500, and is replayed into a world restored at 300.
        var end = Run(world, check, 300 + 200 + 200 + 5, Harness, printed);
        Assert.Equal(1, check.Windows);
        Assert.False(check.Replaying);
        Assert.Equal(0, check.Mismatches);
        Assert.Equal("saves open window=1 tick=300 live=-", printed[0]);
        Assert.DoesNotContain(printed, l => l.StartsWith("saves bad ", StringComparison.Ordinal));
        Assert.NotSame(world, end);
        // Live: the restored world was saved at 300, before the actions; only their replay can have done them.
        var boss = end.Characters.Find(BslValue.Of("boss"))!.Fighter;
        Assert.Equal(health - 10, boss.Health);
        Assert.True(end.Consoles.WithId(7).Single().Active);
    }

    [Fact]
    public void A_changed_replay_is_reported_with_its_tick()
    {
        var check = new SaveCheck(1, 200);
        var printed = new List<string>();
        // At the replay's 30th frame she is moved off the tape's path, as a restore that lost a field would leave her.
        Run(KillConsoleWin(), check, 705, Harness, printed, (w, index) =>
        {
            if (index == 30) w.Player!.Controller.Teleport(w.Player.Position + new Vector3(20, 0, 0));
        });
        Assert.True(check.Mismatches > 1);
        Assert.Equal("saves bad tick=331 window=1 at=30 reason=hash", printed.First(l => l.StartsWith("saves bad ", StringComparison.Ordinal)));
        Assert.Contains(printed, l => l.StartsWith("saves bad tick=500 window=1 at=end reason=bytes sections=", StringComparison.Ordinal) && l.Contains("COMB"));
    }

    [Fact]
    public void A_live_row_under_its_target_opens_a_window()
    {
        // No row live: the first window opens at the seeded 300.
        var quiet = new SaveCheck(1, 10);
        var world = KillConsoleWin();
        TwinRun.Steps(world, 1);
        // Nothing is live: the thug stands with no boss move under way (its last move's name stays, and once counted every AI).
        Assert.Empty(SaveCheck.Live(world));
        for (int t = 1; t < 299; t++)
        {
            TwinRun.Steps(world, 1);
            Assert.Null(quiet.AfterRunTick(world, () => world.Capture("test"), _ => { }));
            Assert.Null(quiet.Tape);
        }
        TwinRun.Steps(world, 1);
        quiet.AfterRunTick(world, () => world.Capture("test"), _ => { });
        Assert.NotNull(quiet.Tape);
        Assert.Same(quiet.Tape, world.Tape);

        // A stalled task is live at once: windows open at once until two saves had it, then only at the seeded moments.
        var check = new SaveCheck(1, 10);
        var stalled = KillConsoleWin();
        stalled.Scripts.Execute("fork watcher");
        Assert.Contains("stalled-task", SaveCheck.Live(stalled));
        var starts = new List<int>();
        Run(stalled, check, 3000, _ => default, new List<string>(), (w, index) =>
        {
            if (index == 0) starts.Add(w.Tick);
        });
        Assert.Equal(0, check.Mismatches);
        Assert.True(starts.Count >= 3, string.Join(",", starts));
        Assert.Equal(starts.Count, check.Cover["stalled-task"]);
        // The first two open on the first ticks they can (a window of 10 ticks is replayed between); the third waits for the
        // seeded moment, 600 or more after the second.
        Assert.Equal(new[] { 1, 12 }, starts.Take(2));
        Assert.True(starts[2] >= 12 + 600, string.Join(",", starts));
    }

    /// <summary>Runs a drive or a sweep as Play does; with <paramref name="every"/>, the world is captured and restored into a new one that often, and the run rebinds.</summary>
    private static (Playthrough Run, LevelWorld World, int Restores) Play(string step, int every, int limit = 20000)
    {
        var world = KillConsoleWin();
        world.Scripts.Execute("fork oops");   // a script error at tick 10, before the first restore: a restored world's log starts again
        world.Scripts.Execute("fork doom");   // the scripts kill an ally at 400: the sweep must still be watching then
        var run = Playthrough.Parse(step);
        int restores = 0;
        for (int i = 0; i < limit && !run.Finished && world.Outcome == LevelOutcome.Playing; i++)
        {
            var input = run.Next(world, 0);
            if (run.Finished) break;
            world.PlayerBrain.Input = input ?? new PlayerInput(0, 0, 0);
            world.Step();
            if (every > 0 && world.Tick % every == 0)
            {
                var twin = Fresh(world);
                twin.Restore(Snapshot.Parse(world.Capture("test").ToBytes()));
                world = twin;
                run.Rebind(world);
                restores++;
            }
        }
        run.Next(world, 0);   // she sees the outcome
        return (run, world, restores);
    }

    [Fact]
    public void The_harness_rebinds_to_a_new_world_and_finishes_as_an_uninterrupted_run_does()
    {
        var (plainRun, plainWorld, _) = Play("drive within 15000", 0);
        var (cutRun, cutWorld, restores) = Play("drive within 15000", 25);
        var plain = plainRun.Driver!;
        var cut = cutRun.Driver!;
        // Live: the plain run killed, used a console and won, and the other was restored many times on the way.
        Assert.Equal(LevelOutcome.Won, plainWorld.Outcome);
        Assert.Equal((1, 1, 1), (plain.Kills, plain.ConsolesUsed, plain.Errors));
        Assert.True(restores >= 3, $"{restores} restores");
        Assert.NotNull(cut.World);
        Assert.Same(cutWorld, cut.World);
        Assert.Equal(plain.Line, cut.Line);
        Assert.Equal(plainWorld.StateHash(), cutWorld.StateHash());
    }

    [Fact]
    public void The_sweep_rebinds_too_and_reports_the_same_fights()
    {
        var (plainRun, plainWorld, _) = Play("fights 20000", 0);
        var (cutRun, cutWorld, restores) = Play("fights 20000", 150);
        var plain = plainRun.Driver!;
        var cut = cutRun.Driver!;
        Assert.True(plain.EndReached);
        Assert.True(restores >= 5, $"{restores} restores");
        Assert.Equal((plain.Ticks, plain.Hash), (cut.Ticks, cut.Hash));
        // Every line but the run's tick costs is the same: the stop, the kill, the anomalies, the counts.
        static IEnumerable<string> Stable(IEnumerable<string> lines) => lines.Select(l => l.StartsWith("fights run ", StringComparison.Ordinal) ? l[..l.IndexOf(" tickmed=", StringComparison.Ordinal)] : l);
        Assert.Equal(Stable(plain.Sweep!.Lines(plainWorld, plain)), Stable(cut.Sweep!.Lines(cutWorld, cut)));
        Assert.Contains(plain.Sweep.Lines(plainWorld, plain), l => l.StartsWith("fights stop ", StringComparison.Ordinal));
        Assert.Contains(plain.Sweep.Lines(plainWorld, plain), l => l.StartsWith("fights death ? 1 save=0 bystander ", StringComparison.Ordinal) && l.Contains(" by=script "));
    }

    [Fact]
    public void A_capture_leaves_what_the_world_holds_in_place()
    {
        // Found by saves-check: a capture swapped the stored continue for an equal copy, so Play took every capture for a new
        // save point. A capture must not change the world, not even which object a field holds.
        var world = LevelWorlds.World(KillConsoleWin().Data, new LevelWorldOptions { ScriptSavePoints = true });   // a check's run: it stores continues
        world.Start();
        world.Scripts.Execute("save_game 3");
        var saved = world.Flow.Continue;
        Assert.NotNull(saved);
        world.Capture("test");
        world.FullHash();
        Assert.Same(saved, world.Flow.Continue);
    }

    [Fact]
    public void The_host_s_aim_query_leaves_the_world_as_it_was()
    {
        // Found by saves-check: the crosshair's ray (asked every rendered frame) posed the bone spheres of the fighters it
        // passed, a cache the snapshot holds, so a world's bytes depended on when the host drew. A look must change nothing.
        var world = KillConsoleWin();
        TwinRun.Steps(world, 120);
        var boss = world.Characters.Find(BslValue.Of("boss"))!.Fighter;
        var her = world.Player!;
        var before = world.Capture("test").ToBytes();
        var ray = new AimRay(her.Position + new Vector3(0, 15, 0), boss.Position + new Vector3(0, 10, 0) - (her.Position + new Vector3(0, 15, 0)));
        var looked = world.Combat.Aim(ray, her, look: true);
        world.Combat.AimArc(ray, 300, 1, her, look: true);
        Assert.Same(boss, looked.Character);   // live: the ray met the thug's spheres
        Assert.Equal(before, world.Capture("test").ToBytes());
        Assert.Same(boss, world.Combat.Aim(ray, her).Character);   // the simulation's own query finds the same

        // The fight sweep's watch asks where a gunman would aim at her: a look too.
        var (gunfight, guard, _) = AiFights.Gunman(CombatChoiceTests.StandAndFire, new Vector3(0, 0, 100));
        TwinRun.Steps(gunfight, 30);
        var target = gunfight.Player!;
        var armed = gunfight.Capture("test").ToBytes();
        var predicted = GunAi.Predicted(guard, target, guard.Weapon!, look: true);
        Assert.Equal(armed, gunfight.Capture("test").ToBytes());
        Assert.Equal(predicted, GunAi.Predicted(guard, target, guard.Weapon!));
    }

    /// <summary>Runs a check's first window (opening at the seeded tick 300) on <paramref name="world"/>, and returns the check.</summary>
    private static SaveCheck FirstWindow(LevelWorld world)
    {
        var check = new SaveCheck(1, 10);
        while (check.Tape is null && world.Tick < 400)
        {
            TwinRun.Steps(world, 1);
            check.AfterRunTick(world, () => world.Capture("test"), _ => { });
        }
        Assert.NotNull(check.Tape);
        return check;
    }

    [Fact]
    public void The_removed_fighter_row_counts_a_save_that_wrote_a_ghost_of_one()
    {
        // A partner spawned and removed with nothing naming it: a fighter has left, but the save holds no ghost of it.
        var plain = KillConsoleWin();
        TwinRun.Steps(plain, 1);
        var partner = plain.Combat.Spawn(plain.Player!.Setup, new Vector3(30, 0, 30), 0, new SparringBrain(new SparringSettings()), 2);
        plain.Combat.Remove(partner);   // before any tick: nothing has seen it
        Assert.True(plain.Combat.Removed > 0);
        Assert.Equal(0, plain.Capture("test").GhostFighters);
        Assert.Equal(0, FirstWindow(plain).Cover["removed-fighter"]);

        // The thug removed while the level still knows it by name: the save writes its ghost row.
        var named = KillConsoleWin();
        TwinRun.Steps(named, 1);
        named.Combat.Remove(named.Characters.Find(BslValue.Of("boss"))!.Fighter);
        Assert.Equal(1, named.Capture("test").GhostFighters);
        Assert.Equal(1, FirstWindow(named).Cover["removed-fighter"]);
    }

    [Fact]
    public void A_capture_after_the_first_gives_the_same_bytes_from_the_spare_buffer()
    {
        // The writers share one spare buffer (spec §8.8): a capture after another must not carry anything of the one before.
        var world = KillConsoleWin();
        TwinRun.Steps(world, 30);
        var first = world.Capture("test").ToBytes();
        var big = KillConsoleWin();
        TwinRun.Steps(big, 200);
        big.Capture("test");   // another world's, larger, through the same buffer
        Assert.Equal(first, world.Capture("test").ToBytes());
        var twin = Fresh(world);
        twin.Restore(Snapshot.Parse(first));
        Assert.Equal(first, twin.Capture("test").ToBytes());

        // Two writers at once (the spare is there after a capture): each has its own buffer.
        var tables = new StateTables(world);
        var a = new StateWriter(tables);
        var b = new StateWriter(tables);
        a.Int(1);
        b.Int(2);
        Assert.Equal(new byte[] { 1, 0, 0, 0 }, a.ToArray());
        Assert.Equal(new byte[] { 2, 0, 0, 0 }, b.ToArray());
    }
}
