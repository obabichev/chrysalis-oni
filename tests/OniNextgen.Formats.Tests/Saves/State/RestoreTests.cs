using System.Numerics;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Simulation;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>
/// Spec §4.2, §8.3, §8.4 over whole worlds, with nothing pending. Each driver test holds her controls down, or has something for the driven fighter's own brain to do,
/// so a load that dropped the driver would part the worlds: a quiet scene proves nothing here.
/// </summary>
[Collection(StateManifestCollection.Name)]
public class RestoreTests
{
    private static Func<LevelWorld> Fresh(LevelWorld world, List<string>? log = null, Func<BoxCollisionWorld>? collision = null) => () =>
    {
        var twin = LevelWorlds.World(world.Data, world.Options, collision?.Invoke() ?? BoxCollisionWorld.Flat());
        twin.DebugPrinted += line => log?.Add($"{line} {twin.Tick}");
        return twin;
    };

    private static LevelWorld Restored(LevelWorld world, Func<LevelWorld>? fresh = null)
    {
        var twin = (fresh ?? Fresh(world))();
        twin.Restore(Snapshot.Parse(world.Capture("test").ToBytes()));
        return twin;
    }

    private static void StepUntil(LevelWorld world, Func<bool> done, int limit = 900, TwinRun.InputAt? input = null)
    {
        for (int i = 0; i < limit && !done(); i++) TwinRun.Steps(world, 1, input);
        Assert.True(done(), $"condition not reached in {limit} ticks");
    }

    private static readonly TwinRun.InputAt Forward = _ => new PlayerInput(1, 0, 0);

    [Fact]
    public void Nothing_is_pending()
    {
        Assert.Empty(StateManifest.PendingTypes.Keys);
        Assert.Empty(StateManifest.PendingFields.Keys);
    }

    /// <summary>The check of the check (audit §7): one changed value must be found, or the oracle is blind.</summary>
    [Fact]
    public void A_changed_byte_is_found_by_the_deep_compare()
    {
        var (world, _, _) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 30));
        TwinRun.Steps(world, 200);
        var s = world.Capture("test");
        var comb = (byte[])s.Section("COMB").Clone();
        comb[comb.Length / 2] ^= 0x01;
        var changed = new Snapshot
        {
            GameVersion = s.GameVersion, Level = s.Level, Edition = s.Edition, Tick = s.Tick,
            Sections = s.Sections.Select(x => x.Tag == "COMB" ? (x.Tag, comb) : x).ToArray(),
        };
        var twin = LevelWorlds.World(world.Data);
        try
        {
            twin.Restore(changed);
        }
        catch (SnapshotException)
        {
            return;   // a refused snapshot is found too
        }
        Assert.NotEmpty(DeepCompare.Diff(world, twin, world.GhostsNow()));
    }

    // ---- The five kinds of driver ----

    [Fact]
    public void A_console_hold_comes_back()
    {
        var (world, log) = ConsoleTests.World("", "func void unlock1(string ai_name)\n{\ndprint(ai_name)\n}",
            consoles: new[] { ConsoleTests.Facing(7000, 2, 0, 40, events: ConsoleTests.Script("unlock1")) });
        var konoko = world.Player!;
        var state = world.Consoles.All[0];
        ConsoleTests.Place(konoko, new Vector3(state.Console.Marker.X + 1, 0, state.Console.Marker.Z - 6), 0.3f);
        ConsoleTests.Step(world);
        TwinRun.InputAt held = w => new PlayerInput(1, 0, 0, Use: w.Tick < 4);   // forward all along: her driver is what ignores it
        TwinRun.Steps(world, 1, held);
        StepUntil(world, () => world.Consoles.Using(konoko), input: held);
        TwinRun.Steps(world, 3, held);
        Assert.Same(world.Consoles.HoldBrain, konoko.Driver);
        Assert.False(state.Used);
        var early = Restored(world, Fresh(world));
        Assert.Same(early.Consoles.HoldBrain, early.Player!.Driver);
        var twinLog = new List<string>();
        int before = log.Count;
        var twin = TwinRun.CheckNow(world, Fresh(world, twinLog), held, ticks: 120);
        Assert.True(state.Used);   // the use ended, and let go of her in both
        Assert.True(twin.Consoles.All[0].Used);
        Assert.Null(konoko.Driver);
        Assert.Null(twin.Player!.Driver);
        Assert.Equal(log.Skip(before), twinLog);
        Assert.Single(twinLog);
    }

    [Fact]
    public void A_film_driver_comes_back()
    {
        var film = FilmPlayerTests.Walk("walk", 120);
        var world = LevelWorlds.World(LevelWorlds.Data(new[] { "func void main(void)\n{\nplayback 0 walk\n}" }, objects: LevelWorlds.Objects(films: new[] { film })));
        world.DebugPrinted += _ => { };
        world.Start();
        var konoko = world.Player!;
        TwinRun.InputAt back = _ => new PlayerInput(-1, 0, 0);   // the film walks her forward; her own controls would walk her back
        TwinRun.Steps(world, 40, back);
        Assert.True(world.Overrides.FilmPlaying(konoko));
        var driver = Assert.IsAssignableFrom<IBrain>(konoko.Driver);
        Assert.True(world.Overrides.IsFilmDriver(konoko, driver));
        var early = Restored(world);
        Assert.True(early.Overrides.IsFilmDriver(early.Player!, early.Player!.Driver!));
        float z = konoko.Position.Z;
        var twin = TwinRun.CheckNow(world, Fresh(world), back, ticks: 80);
        Assert.True(konoko.Position.Z > z + 5);   // forward: by the film's input
        Assert.False(world.Overrides.FilmPlaying(konoko));
        Assert.False(twin.Overrides.FilmPlaying(twin.Player!));
        Assert.Null(konoko.Driver);
        Assert.Null(twin.Player!.Driver);   // the film's end let go of the driver the load made
    }

    private static (LevelWorld World, List<string> Log, ScriptCharacter Guide) Talk(float z = 30, params CharacterPlacement[] others)
    {
        const string After = "func void after(string ai_name)\n{\ndprint(ai_name)\n}";
        string spawn = string.Join("\n", others.Select(o => $"ai2_spawn {o.Name}"));
        var (world, log) = ConsoleTests.World($"chr_invincible 0 1\nai2_spawn guide\n{spawn}", After,
            placements: new[] { NeutralTalkTests.Guide() with { Position = new Vector3(0, 0, z) } }.Concat(others).ToList(), neutrals: new[]
            {
                NeutralTalkTests.Behavior(lines: new[] { new NeutralLine(0, 202, 0, "hello"), new NeutralLine(0, 202, 0, "thanks") }),
            });
        return (world, log, world.Characters.Find(BslValue.Of("guide"))!);
    }

    [Fact]
    public void A_neutrals_approach_comes_back()
    {
        var (world, _, guide) = Talk(z: 90);
        StepUntil(world, () => world.Neutrals.Partner is not null, 60);
        ConsoleTests.Steps(world, 3);
        Assert.False(world.Neutrals.Talking);
        Assert.True(world.Neutrals.IsNeutralDriver(guide.Fighter.Driver!));
        var early = Restored(world);
        Assert.True(early.Neutrals.IsNeutralDriver(early.Characters.Find(BslValue.Of("guide"))!.Fighter.Driver!));
        float z = guide.Fighter.Position.Z;
        var twin = TwinRun.CheckNow(world, Fresh(world), ticks: 40);
        Assert.True(guide.Fighter.Position.Z < z - 5);   // it came on towards her: its own brain has no reason to
        Assert.True(twin.Neutrals.Partner is { } partner && twin.Neutrals.IsNeutralDriver(partner.Fighter.Driver!));
    }

    /// <summary>A talk under way: she has accepted, the first line has been said.</summary>
    private static void Accept(LevelWorld world)
    {
        ConsoleTests.Step(world);
        ConsoleTests.Step(world, use: true);
        ConsoleTests.Steps(world, 3);
        Assert.True(world.Neutrals.Talking);
    }

    [Fact]
    public void A_player_in_conversation_comes_back()
    {
        var (world, log, guide) = Talk();
        Accept(world);
        var konoko = world.Player!;
        Assert.True(world.Neutrals.IsPlayerDriver(konoko.Driver!));
        Assert.True(world.Neutrals.IsNeutralDriver(guide.Fighter.Driver!));
        var early = Restored(world);
        Assert.True(early.Neutrals.IsPlayerDriver(early.Player!.Driver!));
        var at = konoko.Position;
        // Forward until the talk ends: without her driver she would walk off. Then still, so that the last assertion on where she is means something.
        TwinRun.InputAt keys = w => w.Neutrals.Talking ? new PlayerInput(1, 0, 0) : default;
        var twinLog = new List<string>();
        int before = log.Count;
        var twin = TwinRun.CheckNow(world, Fresh(world, twinLog), keys, ticks: 400);
        Assert.False(world.Neutrals.Talking);
        Assert.Equal(log.Skip(before), twinLog);
        Assert.Single(twinLog);   // both lines, then its end once, in both
        Assert.True(Vector3.Distance(at, konoko.Position) < 2);
        Assert.Null(konoko.Driver);
        Assert.Null(twin.Player!.Driver);   // the load's drivers are the session's: its end let go of them
        Assert.Null(guide.Fighter.Driver);
        Assert.Null(twin.Characters.Find(BslValue.Of("guide"))!.Fighter.Driver);
    }

    /// <summary>The closure's identity is what the session asks of the neutral every tick, so it must be made even when no fighter holds it at the save.</summary>
    [Fact]
    public void A_neutral_that_lost_its_driver_just_before_the_save_still_ends_its_talk()
    {
        var (world, _, guide) = Talk();
        Accept(world);
        guide.Fighter.Driver = null;   // what a film stopped by an event after the neutrals' step leaves
        var twin = TwinRun.CheckNow(world, Fresh(world), ticks: 5);
        Assert.Null(world.Neutrals.Partner);
        Assert.Null(twin.Neutrals.Partner);
    }

    [Fact]
    public void A_players_film_during_a_talk_outlives_the_talk_it_took_her_from()
    {
        // Her driver is not the session's at the save, and the session still holds its own: its end must not take the film's.
        var film = FilmPlayerTests.Walk("walk", 300);
        var data = LevelWorlds.Data(new[] { "func void main(void)\n{\nchr_invincible 0 1\nai2_spawn guide\n}\nfunc void after(string ai_name)\n{\n}" },
            placements: new[] { LevelWorlds.Player(), NeutralTalkTests.Guide() }, objects: LevelWorlds.Objects(films: new[] { film }), characters: Neutral(),
            sounds: ConsoleTests.Sounds(), gameSounds: ConsoleTests.GameSounds(), setups: new Dictionary<string, FighterSetup> { [LevelWorlds.PlayerClass] = ConsoleTests.Konoko });
        var world = LevelWorlds.World(data);
        world.DebugPrinted += _ => { };
        world.Start();
        Accept(world);
        Assert.True(world.Scripts.Execute("playback 0 walk").Ok);
        var konoko = world.Player!;
        Assert.True(world.Overrides.IsFilmDriver(konoko, konoko.Driver!));
        Assert.True(world.Neutrals.Talking);
        var twin = TwinRun.CheckNow(world, Fresh(world), ticks: 250);
        Assert.False(world.Neutrals.Talking);
        Assert.True(world.Overrides.IsFilmDriver(konoko, konoko.Driver!));
        Assert.True(twin.Overrides.IsFilmDriver(twin.Player!, twin.Player!.Driver!));
    }

    /// <summary>
    /// A_neutral_conversation_goes_on_from_its_line (SystemStateTests) has nothing near: with its driver dropped, the guide's own brain would stand there just the same. Here its
    /// brain has an enemy to see, at first beyond the range that aborts the talk, and she has her keys down; then the enemy comes within it, and the abort must be the same.
    /// </summary>
    [Fact]
    public void A_conversation_with_an_enemy_in_sight_and_her_keys_down_goes_on_and_ends_alike()
    {
        var thug = SpawnTests.Placement(4, "thug", team: CharacterTeam.Syndicate) with { Position = new Vector3(0, 0, -100), FacingDegrees = 0, Scripts = CharacterScripts.None };
        var (world, log, guide) = Talk(others: thug);
        Accept(world);
        var enemy = world.Characters.Find(BslValue.Of("thug"))!.Fighter;
        Assert.True(Teams.Hostile(guide.Fighter.Team, enemy.Team));
        Assert.True(enemy.Alive);
        Assert.True(Vector3.Distance(guide.Fighter.Position, enemy.Position) > world.Neutrals.BehaviorOf(guide)!.EnemyRange);
        Assert.True(world.Neutrals.Talking);
        int arrives = world.Tick + 60;
        TwinRun.InputAt keys = w =>
        {
            if (w.Tick == arrives) w.Characters.Find(BslValue.Of("thug"))!.Fighter.Controller.Teleport(guide.Fighter.Position with { Z = guide.Fighter.Position.Z - 60 });
            return new PlayerInput(1, 0, 0);
        };
        var twin = TwinRun.CheckNow(world, Fresh(world), keys, ticks: 120);
        Assert.False(world.Neutrals.Talking);   // aborted by the enemy, well before its two lines were over
        Assert.False(twin.Neutrals.Talking);
        Assert.Empty(log);   // so its end did not run
        Assert.Null(guide.Fighter.Driver);
        Assert.Null(twin.Characters.Find(BslValue.Of("guide"))!.Fighter.Driver);
    }

    /// <summary>A brain's constructor starts its job: what the load reads must replace that follower and that job, not be read into them (found by level 6's Roof3_Striker_1).</summary>
    [Fact]
    public void A_path_and_a_job_other_than_those_the_constructor_starts_come_back()
    {
        var job = PathFollowerTests.Path("job", 5, new PathPoint(PathPointType.Guard, Flag: 1, Frames: 0));
        var other = PathFollowerTests.Path("other", 6, new PathPoint(PathPointType.Guard, Flag: 2, Frames: 0));
        var flags = new[] { PathFollowerTests.Flag(1, 0, 150), PathFollowerTests.Flag(2, 40, 150) };
        var (world, walker, _) = PathFollowerTests.World(flags, new[] { job, other }, job: CharacterJob.Patrol, patrolId: 5);
        var brain = (ScriptedBrain)walker.Brain;
        Assert.True(world.Scripts.Execute("ai2_dopath walker other").Ok);
        TwinRun.Steps(world, 5);
        Assert.Equal("other", brain.Current!.Path.Name);
        Assert.Equal("job", brain.Job!.Name);
        var early = (ScriptedBrain)Restored(world).Characters.Find(BslValue.Of("walker"))!.Brain;
        Assert.Equal("other", early.Current!.Path.Name);
        Assert.Equal("job", early.Job!.Name);
        TwinRun.CheckNow(world, Fresh(world), ticks: 30);

        // ai2_setjobstate: what it walks now is its job from here on, and the constructor's is gone.
        Assert.True(world.Scripts.Execute("ai2_setjobstate walker").Ok);
        Assert.Equal("other", brain.Job!.Name);
        var later = (ScriptedBrain)Restored(world).Characters.Find(BslValue.Of("walker"))!.Brain;
        Assert.Equal("other", later.Job!.Name);
        TwinRun.CheckNow(world, Fresh(world), ticks: 30);
    }

    private static LevelCharacterData Neutral()
    {
        var e = LevelCharacterData.Empty;
        var b = NeutralTalkTests.Behavior(lines: new[] { new NeutralLine(0, 202, 0, "hello") });
        return new LevelCharacterData
        {
            PathsById = e.PathsById, PathsByName = e.PathsByName, LegacySetups = e.LegacySetups, Corpses = e.Corpses, Issues = e.Issues,
            Neutrals = new Dictionary<int, NeutralBehavior> { [b.NeutralId] = b },
        };
    }

    private static readonly FlagObject Goal = new(1, new Vector3(100, 0, 20), Vector3.Zero, 0, 1, "");

    /// <summary>Konoko on her errand along a hall to the flag, on a route; <paramref name="wall"/> stands across it, and the grid does not know it.</summary>
    private static LevelWorld Errand(bool wall = false)
    {
        var world = NavWorlds.World(NavWorlds.FromMap(4, Enumerable.Repeat(new string('.', 30), 12).ToArray()), new Vector3(8, 0, 20), flags: new[] { Goal },
            boxes: wall ? new[] { new Box(new Vector3(50, 0, -20), new Vector3(52, 40, 60)) } : null);
        world.DebugPrinted += _ => { };
        Assert.True(world.Scripts.Execute("ai2_takecontrol 1").Ok);
        Assert.True(world.Scripts.Execute("ai2_movetoflag 0 1").Ok);
        StepUntil(world, () => world.PlayerErrand?.Nav?.Route is not null, 30, Forward);
        Assert.NotNull(world.Player!.Driver);
        return world;
    }

    private static Func<LevelWorld> FreshNav(LevelWorld world, List<string>? log = null) => Fresh(world, log, () => NavWorlds.FreshCollision(world));

    [Fact]
    public void The_players_errand_comes_back_and_ends_as_it_should()
    {
        var world = Errand();
        TwinRun.Steps(world, 20, Forward);
        Assert.True(world.Player!.Position.X > 10);
        Assert.Equal(world.PlayerErrand!.Nav!.State, Restored(world, FreshNav(world)).PlayerErrand!.Nav!.State);

        // ai2_takecontrol 0 asks her driver by identity: the world's own closure, made by the load.
        var dropped = Restored(world, FreshNav(world));
        Assert.NotNull(dropped.Player!.Driver);
        Assert.True(dropped.Scripts.Execute("ai2_takecontrol 0").Ok);
        Assert.Null(dropped.PlayerErrand);
        Assert.Null(dropped.Player.Driver);

        // A new order replaces the errand and uses the same closure, which then saves as an errand.
        var again = Restored(world, FreshNav(world));
        Assert.True(again.Scripts.Execute("ai2_movetoflag 0 1").Ok);
        Assert.NotNull(again.Player!.Driver);
        Assert.NotNull(again.PlayerErrand);
        again.Capture("test");

        // Arrival: the same on the same tick, forward held all along.
        var twin = TwinRun.CheckNow(world, FreshNav(world), Forward, ticks: 900);
        Assert.Null(world.PlayerErrand);
        Assert.Null(twin.PlayerErrand);
        Assert.Null(world.Player.Driver);
        Assert.Null(twin.Player!.Driver);
        Assert.True(world.Player.Position.X > 90);
    }

    [Fact]
    public void An_unknown_driver_refuses_to_save()
    {
        var world = LevelWorlds.Box("func void main(void) { }");
        world.Start();
        world.Player!.Driver = new DelegateBrain((_, _) => CombatIntent.None);
        var e = Assert.Throws<SnapshotException>(() => world.Capture("test"));
        Assert.Contains("DriverKind", e.Message);
    }

    private static string RefusedLink(LevelWorld world, Fighter fighter, int kind)
    {
        var s = world.Capture("test");
        var link = s.Section("LINK").ToArray();
        Assert.Equal(4 * world.Combat.Fighters.Count, link.Length);
        BitConverter.TryWriteBytes(link.AsSpan(4 * world.Combat.Fighters.ToList().IndexOf(fighter)), kind);
        var bad = new Snapshot { GameVersion = "test", Level = s.Level, Edition = s.Edition, Tick = s.Tick, Sections = s.Sections.Select(x => x.Tag == "LINK" ? (x.Tag, link) : x).ToArray() };
        return Assert.Throws<SnapshotException>(() => Fresh(world)().Restore(Snapshot.Parse(bad.ToBytes()))).Message;
    }

    [Fact]
    public void A_driver_the_file_cannot_have_is_refused()
    {
        var world = LevelWorlds.Box("func void main(void) { }");
        world.Start();
        Assert.Contains("driver kind 6", RefusedLink(world, world.Player!, 6));
        Assert.Contains("driver kind -1", RefusedLink(world, world.Player!, -1));
        Assert.Contains("a film it does not have", RefusedLink(world, world.Player!, 2));
        Assert.Contains("without a conversation", RefusedLink(world, world.Player!, 3));
        Assert.Contains("without a conversation", RefusedLink(world, world.Player!, 4));
    }

    /// <summary>With every errand link live: what loads must step on, whatever the player's reference and the kinds of driver say.</summary>
    [Fact]
    public void A_changed_byte_in_the_links_or_the_worlds_own_fields_loads_or_is_refused()
    {
        var (talk, _, _) = Talk();
        Accept(talk);
        foreach (var (world, fresh) in new[] { (Errand(), (Func<LevelWorld, Func<LevelWorld>>)(w => FreshNav(w))), (talk, w => Fresh(w)) })
        {
            var s = world.Capture("test");
            var random = new Random(11);
            int refused = 0, loaded = 0;
            foreach (var section in s.Sections.Where(x => x.Tag is "LINK" or "CORE"))
            {
                for (int i = 0; i < 300; i++)
                {
                    var bytes = section.Bytes.ToArray();
                    bytes[random.Next(bytes.Length)] = random.Next(4) switch { 0 => 0xFF, 1 => 0x7F, 2 => 0, _ => (byte)random.Next(8) };
                    var bad = new Snapshot { GameVersion = "test", Level = s.Level, Edition = s.Edition, Tick = s.Tick, Sections = s.Sections.Select(x => x.Tag == section.Tag ? (x.Tag, bytes) : (x.Tag, x.Bytes)).ToList() };
                    var twin = fresh(world)();
                    try
                    {
                        twin.Restore(Snapshot.Parse(bad.ToBytes()));
                    }
                    catch (SnapshotException)
                    {
                        refused++;
                        continue;
                    }
                    loaded++;
                    for (int t = 0; t < 4; t++) twin.Step();
                }
            }
            Assert.True(refused > 0 && loaded > 0, $"{refused} refused, {loaded} loaded");
        }
    }

    // ---- Run time closures: after a restore the logs still hear them ----

    [Fact]
    public void A_followers_path_skip_after_a_restore_reaches_the_brains_log()
    {
        var world = Errand(wall: true);
        Assert.Empty(world.Brains.PathErrors);
        var twin = Restored(world, FreshNav(world));
        var lines = new List<string>();
        twin.Log.Output = lines.Add;
        for (int i = 0; i < 900 && world.Brains.PathErrors.Count == 0; i++)
        {
            world.Step();
            twin.Step();
        }
        string error = Assert.Single(world.Brains.PathErrors);   // NavMover.MaxPathErrors on the wall skip the point
        Assert.StartsWith("nopath ", error);
        Assert.Equal(world.Brains.PathErrors, twin.Brains.PathErrors);
        Assert.Contains(error, lines);
        Assert.Equal(world.StateHash(), twin.StateHash());
        Assert.Null(world.PlayerErrand);   // the skipped point was its last
        Assert.Null(twin.PlayerErrand);
        Assert.Null(twin.Player!.Driver);
    }

    [Fact]
    public void A_wall_run_after_a_restore_reaches_the_brains_log()
    {
        var world = Errand(wall: true);
        Assert.Empty(world.Brains.WallRuns);
        var twin = Restored(world, FreshNav(world));
        var lines = new List<string>();
        twin.Log.Output = lines.Add;
        for (int i = 0; i < 600 && world.Brains.WallRuns.Count == 0; i++)
        {
            world.Step();
            twin.Step();
        }
        string run = Assert.Single(world.Brains.WallRuns);   // Nav.WallRun, then follower.WallRun, then ReportWallRun
        Assert.Equal(world.Brains.WallRuns, twin.Brains.WallRuns);
        Assert.Contains(run, lines);
        Assert.Equal(world.StateHash(), twin.StateHash());
    }

    // ---- Side effects: spec §10's "a sound replays, a script fires" ----

    [Fact]
    public void Restoring_runs_no_script_and_changes_no_engine_variable_handler()
    {
        var (world, _, brain) = AiFights.Brawler(AiFights.Brawl, new Vector3(0, 0, 30), script: "func void beat(void)\n{\nsleep 10\nfork beat\n}");
        int entered = 0;
        world.Scripts.FunctionEntered += _ => entered++;
        Assert.True(world.Scripts.Execute("fork beat").Ok);
        TwinRun.Steps(world, 200);
        Assert.True(entered > 5);   // a script that really is running at the save
        Assert.True(brain.Melee.Current is not null || brain.Fighting);   // and an AI that really is fighting

        var twin = LevelWorlds.World(world.Data);
        int twinEntered = 0, changed = 0;
        twin.Scripts.FunctionEntered += _ => twinEntered++;
        twin.Variables.Changed += (_, _) => changed++;
        twin.Restore(Snapshot.Parse(world.Capture("test").ToBytes()));
        Assert.Equal(0, twinEntered);
        Assert.Equal(0, changed);

        // Both handlers can be heard, so the zeros above mean something: the task goes on by itself, a variable set fires its handler.
        TwinRun.Steps(twin, 30);
        Assert.True(twinEntered > 0);
        twin.Variables.Define("heard", BslValue.Of(0));
        Assert.True(twin.Variables.TrySet("heard", BslValue.Of(1), out _));
        Assert.Equal(1, changed);
    }

    [Fact]
    public void Restoring_queues_no_cue_and_leaves_none_from_the_build()
    {
        var world = SystemStateTests.Everything();
        Assert.Contains(world.Combat.Particles.Particles, p => p.Alive && p.Ambient is not null);
        var twin = Fresh(world)();
        Assert.NotEmpty(twin.Sound.Cues);   // the level's ambient particles, cued as the constructors made them: these belong to particles the rows replace
        var printed = new List<string>();
        twin.DebugPrinted += printed.Add;
        twin.Restore(Snapshot.Parse(world.Capture("test").ToBytes()));
        Assert.Empty(twin.Sound.Cues);
        Assert.Empty(printed);
    }

    [Fact]
    public void The_first_tick_after_a_restore_cues_what_the_original_cued_and_nothing_more()
    {
        var world = SystemStateTests.Hazards("trig_activate 1\nturret_activate 1", hum: "hum");
        TwinRun.Steps(world, 30);
        var twin = Restored(world);
        int heard = 0;
        for (int t = 0; t < 300; t++)
        {
            if (t % 40 == 20)
            {
                // The hum stops and starts, in both, so the equal lists are not all empty.
                string order = t % 80 == 20 ? "trig_deactivate 1" : "trig_activate 1";
                Assert.True(world.Scripts.Execute(order).Ok);
                Assert.True(twin.Scripts.Execute(order).Ok);
            }
            world.Step();
            twin.Step();
            Assert.Equal(world.Sound.Cues, twin.Sound.Cues);
            Assert.Equal(world.Sound.Events, twin.Sound.Events);
            heard += world.Sound.Cues.Count;
        }
        Assert.True(heard > 2);
        Assert.Equal(world.StateHash(), twin.StateHash());
    }

    [Fact]
    public void Resync_after_a_restore_starts_each_ambient_once()
    {
        var world = SystemStateTests.Everything();
        var ambients = world.Combat.Particles.Particles.Where(p => p.Alive && p.Ambient is not null).Select(p => SoundCue.ParticleSlotBase + p.Id).ToList();
        Assert.NotEmpty(ambients);
        var twin = Restored(world);
        Assert.Empty(twin.Sound.Cues);
        twin.ResyncSounds();
        var starts = twin.Sound.Cues.Where(c => c.Kind == SoundCueKind.AmbientStart).Select(c => c.Slot).ToList();
        Assert.Equal(starts.Distinct().Count(), starts.Count);   // each voice once
        Assert.Contains(SoundCue.LaserSlotBase, starts);
        Assert.Contains(SoundCue.TurretSlotBase, starts);
        Assert.All(ambients, slot => Assert.Contains(slot, starts));
        Assert.Equal(twin.Sound.Cues.Count, starts.Count);   // and nothing but starts
        // The next ticks are the original's again: the resync is one tick's output and changes no state; a positioned cue left among the events would be heard by the AIs.
        Assert.Equal(world.Capture("test").ToBytes(), twin.Capture("test").ToBytes());
        Assert.Equal(world.Sound.Events, twin.Sound.Events);
        for (int t = 0; t < 30; t++)
        {
            world.Step();
            twin.Step();
            // The host read them while the world settled (Task 10): the first tick's reader hears only that tick.
            Assert.Equal(world.Sound.Cues, twin.Sound.Cues);
            Assert.Equal(world.StateHash(), twin.StateHash());
        }
    }

    /// <summary>
    /// What <c>SoundPlayer.AfterTick</c> does with the cues, without Godot: it reads once per world tick and starts a voice per start. A voice
    /// started twice restarts its hum. The world holds no modal here; the next test does.
    /// </summary>
    private sealed class HostReader(LevelWorld world)
    {
        private int _lastTick = -1;

        public List<int> Started { get; } = new();

        public void AfterTick()
        {
            if (world.Tick == _lastTick) return;
            _lastTick = world.Tick;
            Started.AddRange(world.Sound.Cues.Where(c => c.Kind == SoundCueKind.AmbientStart).Select(c => c.Slot));
        }
    }

    [Fact]
    public void A_resync_read_while_the_world_settles_is_not_heard_again_after_the_first_step()
    {
        var world = SystemStateTests.Everything();
        var twin = Restored(world);
        var host = new HostReader(twin);
        twin.ResyncSounds();
        host.AfterTick();
        host.AfterTick();   // the second settle tick: the same world tick
        var heard = host.Started.ToList();
        Assert.Contains(SoundCue.LaserSlotBase, heard);   // the hum was live
        Assert.Contains(SoundCue.TurretSlotBase, heard);
        for (int t = 0; t < 5; t++)
        {
            twin.Step();
            host.AfterTick();
        }
        Assert.Equal(heard.Count, heard.Distinct().Count());
        Assert.Equal(host.Started.Count, host.Started.Distinct().Count());   // no voice was started twice
    }

    /// <summary>
    /// Carry-over: a save with a modal up. With <c>AutoDismissModals</c>, as batch runs have, a resumed task can open the next modal, so
    /// <c>Step</c> returns early and PlayMode still calls <c>AfterTicks</c> at the same tick; the next, real step must not hear them again.
    /// </summary>
    [Fact]
    public void A_resync_read_at_an_early_returning_step_is_not_heard_again_either()
    {
        var data = SystemStateTests.HumsAndConsoles("trig_activate 1\nturret_activate 1\nsleep 5\ntext_console level_1a\ntext_console level_1b");
        var world = LevelWorlds.World(data);
        world.DebugPrinted += _ => { };
        world.Start();
        TwinRun.Steps(world, 20);
        Assert.Equal("level_1a", world.Modal!.Name);
        var twin = LevelWorlds.World(data, new LevelWorldOptions { AutoDismissModals = true });
        twin.Restore(Snapshot.Parse(world.Capture("test").ToBytes()));
        Assert.Equal("level_1a", twin.Modal!.Name);
        var host = new HostReader(twin);
        twin.ResyncSounds();
        Assert.Contains(twin.Sound.Cues, c => c.Slot == SoundCue.LaserSlotBase);   // a hum to hear
        host.AfterTick();
        int tick = twin.Tick;
        twin.Step();   // dismisses the first; the task opens the second: no tick ran
        Assert.Equal(tick, twin.Tick);
        Assert.Equal("level_1b", twin.Modal!.Name);
        host.AfterTick();
        int heard = host.Started.Count;
        Assert.True(heard > 0);
        twin.Step();
        Assert.True(twin.Tick > tick);
        host.AfterTick();
        Assert.Equal(heard, host.Started.Count);
    }
}
