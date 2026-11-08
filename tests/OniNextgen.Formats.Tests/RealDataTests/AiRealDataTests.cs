using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>The AIs of levels 1 and 2 with their real data on a flat floor (both sets).</summary>
public class AiRealDataTests(ITestOutputHelper output)
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_and_2_ais_get_profiles_without_warnings()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            foreach (int number in new[] { 1, 2 })
            {
                using var level = LevelDataLoader.Load(data, number, armory);
                var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
                var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { Scripts = false });
                world.Start();
                foreach (var p in level.Placements.Where(p => !p.IsPlayer)) world.Characters.Spawn(p.Name, force: true);
                var ais = world.Ai.Ais.ToList();
                Assert.Equal(number == 1 ? 57 : 38, ais.Count);
                foreach (var (c, brain) in ais)
                {
                    var profile = brain.Ai.Profile;
                    var p = c.Placement!;
                    Assert.Equal(p.CombatId, profile.Combat.Id == -1 ? -1 : profile.Combat.Id);
                    Assert.Equal((p.InitialAlert, p.MinimumAlert, p.InvestigateAlert, p.LostContact),
                        (profile.InitialAlert, profile.MinimumAlert, profile.InvestigateAlert, profile.Lost));
                    Assert.Same(c.Fighter.Setup.Ai, profile.Class);
                    Assert.Equal(unchecked(number * 1_000_003 + (int)p.Id), profile.Seed);
                    Assert.Equal((AiState.Job, profile.InitialAlert), (brain.State, brain.Ai.Alert.Level));
                }
                Assert.DoesNotContain(world.Log.Diagnostics, d => d.Message.Contains("combat profile"));
                output.WriteLine($"{set} level {number}: {ais.Count} AIs; combat ids " +
                                 string.Join(", ", ais.GroupBy(a => a.Brain.Ai.Profile.Combat.Id).OrderBy(g => g.Key).Select(g => $"{g.Key}×{g.Count()}")));
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_runs_600_ticks_of_scripts_with_ais_and_no_errors()
    {
        // From the save points whose first 600 ticks have AIs (the training's start has none): 2, 1, 2 and 4 of them; at
        // save point 2 the office thug A_t48 sees Konoko and fights her.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data));
            var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
            foreach (var (savePoint, count) in new[] { (1, 2), (2, 1), (3, 2), (5, 4) })
            {
                var world = new LevelWorld(level, collision, collision, new LevelWorldOptions
                {
                    AutoDismissModals = true, SavePoint = savePoint, Combat = new CombatSettings { FallDamage = false },   // one flat floor for all
                });
                world.Start();
                for (int i = 0; i < 600; i++) world.Step();
                var ais = world.Ai.Ais.ToList();
                output.WriteLine($"{set} save point {savePoint}: " +
                                 string.Join("; ", ais.Select(a => $"{a.Character.Name} {a.Brain.State} {a.Brain.Ai.Alert.Level} clock {a.Brain.Ai.Clock} '{a.Brain.Activity}'")));
                Assert.Equal(0, world.Log.Errors);
                Assert.Equal(count, ais.Count);
                // Kerr and Griffin stand passive at save point 1: their clocks are frozen (ruling "Passivity").
                Assert.All(ais, a => Assert.Equal(a.Brain.Activity == "passive" ? 0 : 600, a.Brain.Ai.Clock));
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Striker_startle_animations_exist_for_every_direction()
    {
        // R-Startle: the four startle types from standing, for the level 1 guards; and (R-Panic) the panic idles a
        // non-combatant plays, now that the panic varient is loaded (the civilians, thugs and Konoko have them; the
        // strikers have none).
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data), new LevelDataOptions(Scripts: false));
            foreach (string name in new[] { "striker_easy_1", "thug_wh_1" })
            {
                var moves = level.Setups[name].Moves;
                foreach (var type in new[] { AnimationType.StartleFw, AnimationType.StartleLt, AnimationType.StartleBk, AnimationType.StartleRt })
                    Assert.NotEmpty(moves.Candidates(AnimationState.Standing, type, AnimationVarient.None));
            }
            foreach (string name in new[] { "generic_male_2", "thug_wh_1", "konoko_generic" })
            {
                var idles = level.Setups[name].Moves.Candidates(AnimationState.Standing, AnimationType.Stand, AnimationVarient.Panic);
                Assert.NotEmpty(idles);
                Assert.All(idles, c => Assert.True((c.Animation.Varient & AnimationVarient.Panic) != 0, $"{set} {name} {c.Animation.Name}"));
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_callout_lines_resolve_in_the_sound_library()
    {
        // R-Callouts: every vocalisation line of every class level 1 loads is a dialogue-capable ambient of its library.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data), new LevelDataOptions(Scripts: false));
            var lines = level.Setups.Values.SelectMany(s => Enum.GetValues<AiVocalisation>().Select(v => s.Ai.Vocalisations.Line(v)))
                .Where(l => l.Length > 0).Distinct(StringComparer.Ordinal).ToList();
            output.WriteLine($"{set}: {level.Classes.Count} classes, {lines.Count} distinct lines");
            // AE's level0 adds the three medium strikers its six UpgradeDifficulty strikers become on Hard (R-Class); vanilla's level 1 has none.
            // (Setups also holds each Easy/Normal costume a placed class can wear: same AI blocks, so the same lines.)
            Assert.Equal(set == "ae" ? 21 : 18, level.Classes.Count);
            Assert.InRange(lines.Count, 10, 60);
            Assert.All(lines, l => Assert.NotNull(level.Sounds.Ambient(l)));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_console_6_alerts_its_two_group_4_placements()
    {
        // ai.md §8: console 6's events are the script alarm_trig and ActivateAlarm 4; its user (Konoko) is the cause, and
        // the two placements with alarm mask 16 (group 4) get a strong alarm contact on her and reach high alert.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 1, Armory.Load(data));
            var (world, group) = Alarmed(level, 4);
            Assert.Equal(2, group.Count);
            var console = world.Consoles.WithId(6).Single();
            Assert.Equal(new[] { ObjectEventType.Script, ObjectEventType.ActivateAlarm },
                console.Console.Object.Events.Select(e => e.Type));
            world.Scripts.Execute("console_activate 6");
            world.Consoles.Activate(console, world.Player);
            Report(set, 1, 4, group);
            Assert.All(group, a => Assert.Equal((world.Player, ContactKind.Alarm, CharacterAlert.High),
                (a.Brain.Ai.Knowledge.Top?.Character, a.Brain.Ai.Knowledge.Top?.Kind, a.Brain.Ai.Alert.Level)));
            Assert.All(world.Ai.Ais.Except(group), a => Assert.Null(a.Brain.Ai.Knowledge.Top));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_2_tripalarm_1_and_2_alert_the_mask_2_and_4_placements()
    {
        // ai.md §3.1: level 2's `ai2_tripalarm 1 0` and `2 0` trip groups 1 and 2 (masks 2 and 4: one placement each),
        // the player the cause.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 2, Armory.Load(data));
            foreach (int group in new[] { 1, 2 })
            {
                var (world, alarmed) = Alarmed(level, group);
                Assert.Single(alarmed);   // hall_striker_2 (mask 2), backup_thug_2 (mask 4)
                world.Scripts.Execute($"ai2_tripalarm {group} 0");
                Report(set, 2, group, alarmed);
                Assert.All(alarmed, a => Assert.Equal((world.Player, ContactKind.Alarm, CharacterAlert.High),
                    (a.Brain.Ai.Knowledge.Top?.Character, a.Brain.Ai.Knowledge.Top?.Kind, a.Brain.Ai.Alert.Level)));
                Assert.All(world.Ai.Ais.Except(alarmed), a => Assert.Null(a.Brain.Ai.Knowledge.Top));
                Assert.Equal(0, world.Log.Errors);
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_and_2_state_hash_is_reproducible_with_ais_routing_over_3000_ticks()
    {
        // Determinism (spec §3; 5b-2 ruling "Deterministic 60 Hz world"): level 1 from save point 5 and level 2 from its
        // start, scripts running, every placement spawned on a flat floor with the level's real navigation, Konoko
        // (invincible) running a square through them: the AIs route (jobs, pursuits, alarm runs) and two runs hash alike
        // every tick (the hash covers every mover's route state, the overlay and the search queue).
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            foreach (var (number, savePoint) in new[] { (1, 5), (2, 0) })
            {
                using var level = LevelDataLoader.Load(data, number, armory);
                var (a, b) = (Busy(level, savePoint), Busy(level, savePoint));
                var routed = new HashSet<Fighter>();
                int most = 0;
                for (int tick = 0; tick < 3000; tick++)
                {
                    foreach (var world in new[] { a, b })
                    {
                        world.PlayerBrain.Input = new PlayerInput(1, 0, tick / 300 * MathF.PI / 2);
                        world.Step();
                    }
                    Assert.Equal(a.StateHash(), b.StateHash());
                    var now = a.Ai.Ais.Select(x => x.Character.Fighter).Where(f => CharacterLabel.MoverOf(a, f) is { Route: not null }).ToList();
                    routed.UnionWith(now);
                    most = Math.Max(most, now.Count);
                }
                var states = a.Ai.Ais.GroupBy(x => x.Brain.State).OrderBy(g => g.Key).Select(g => $"{g.Key}×{g.Count()}");
                output.WriteLine($"{set} level {number}: {a.Ai.Ais.Count()} AIs after 3000 ticks: {string.Join(", ", states)}; " +
                                 $"{routed.Count} walked a route, at most {most} at once; overlay version {a.Nav.Version}; hash {a.StateHash():x16}");
                Assert.True(a.Nav.Available);
                Assert.NotEmpty(routed);
                Assert.Equal(0, a.Log.Errors);
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Perception_of_level_2_costs_under_1_ms_per_tick_on_a_box_world()
    {
        // Review Focus 3: all 38 AIs of level 2 on a flat floor around Konoko, who runs a square and fights whoever
        // engages her; the Perception phase (the noise channel's delivery, decay, hits, hearing, vision) is timed from the
        // end of the Timer phase to the end of the Perception phase by a system added last. Median over 600 ticks.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 2, Armory.Load(data));
            var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
            var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { Scripts = false });
            var clock = new PerceptionClock();
            world.Add(clock);
            world.Start();
            world.Player!.Invincible = true;
            foreach (var p in level.Placements.Where(p => !p.IsPlayer)) world.Characters.Spawn(p.Name, force: true);
            for (int tick = 0; tick < 660; tick++)
            {
                world.PlayerBrain.Input = new PlayerInput(1, 0, tick / 120 * MathF.PI / 2, Fire: tick % 90 == 0);
                world.Step();
            }
            var times = clock.Ticks.Skip(60).Order().ToList();   // the first second warms the JIT up
            double median = times[times.Count / 2], worst = times[^1];
            output.WriteLine($"{set}: {world.Ai.Ais.Count()} AIs, perception median {median:0.000} ms, worst {worst:0.000} ms per tick; " +
                             string.Join(", ", world.Ai.Ais.GroupBy(x => x.Brain.State).OrderBy(g => g.Key).Select(g => $"{g.Key}×{g.Count()}")));
            Assert.Equal(38, world.Ai.Ais.Count());
            Assert.True(median < 1, $"{set}: perception median {median:0.000} ms per tick");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1_and_2_with_melee_fights_hash_equally_twice()
    {
        // 5b-3 Task 9 (Global Constraints "Deterministic 60 Hz world"): level 1 from save point 5 and level 2 from save point
        // 1 (its start keeps the AIs passive through the opening cutscene), scripts running, every placement spawned on a
        // flat floor, Konoko (invincible) running a square through them: the thugs, strikers and cops fight her and each
        // other hand to hand (techniques, reactions, block rolls, dazes, tokens, never more than two tokens held on one
        // target) and two runs hash alike every tick.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            foreach (var (number, savePoint) in new[] { (1, 5), (2, 1) })
            {
                using var level = LevelDataLoader.Load(data, number, armory);
                var (a, b) = (Busy(level, savePoint), Busy(level, savePoint));
                var fought = new HashSet<string>();
                var techniques = new HashSet<string>();
                int most = 0;
                for (int tick = 0; tick < 3000; tick++)
                {
                    foreach (var world in new[] { a, b })
                    {
                        world.PlayerBrain.Input = new PlayerInput(1, 0, tick / 300 * MathF.PI / 2);
                        world.Step();
                    }
                    Assert.Equal(a.StateHash(), b.StateHash());
                    var melee = a.Ai.Ais.Where(x => x.Brain.Ai.InMelee).ToList();
                    fought.UnionWith(melee.Select(x => x.Character.Name));
                    techniques.UnionWith(melee.Where(x => x.Brain.Melee.Current is not null).Select(x => x.Brain.Melee.Current!.Name));
                    most = Math.Max(most, a.Combat.Fighters.Max(f => a.Combat.MeleeTokens.Holders(f).Count));
                }
                output.WriteLine($"{set} level {number}: {fought.Count} AIs fought hand to hand ({string.Join(", ", fought.Order())}); " +
                                 $"{techniques.Count} techniques; at most {most} tokens held on one target; blocks {a.Ai.Ais.Sum(x => x.Brain.Melee.Blocks)}, " +
                                 $"dodges {a.Ai.Ais.Sum(x => x.Brain.Melee.Dodges)}; hash {a.StateHash():x16}");
                Assert.NotEmpty(fought);
                Assert.True(techniques.Count >= 3, $"{set} level {number}: {string.Join(", ", techniques)}");
                Assert.InRange(most, 1, 2);
                Assert.Equal(0, a.Log.Errors);
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Melee_costs_little_per_tick()
    {
        // 5b-3 Task 9: the unarmed AIs of level 2 on a flat floor, all set on a standing, invincible Konoko (no scripts): the
        // brains' think (the melee bodies with their choices, reactions and ground checks, tokens) is timed from the end of
        // the Perception phase to the start of the Scripts phase. Median and worst over 600 ticks recorded, not asserted.
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, 2, Armory.Load(data));
            var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
            var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { Scripts = false });
            var clock = new BrainClock();
            world.Add(clock);
            world.Start();
            world.Player!.Invincible = true;
            foreach (var p in level.Placements.Where(p => !p.IsPlayer && p.Weapon.Length == 0))
            {
                world.Characters.Spawn(p.Name, force: true);
                world.Scripts.Execute($"ai2_attack {p.Name} 0");
            }
            int most = 0;
            for (int tick = 0; tick < 660; tick++)
            {
                world.Step();
                most = Math.Max(most, world.Ai.Ais.Count(x => x.Brain.Ai.InMelee));
            }
            var times = clock.Ticks.Skip(60).Order().ToList();   // the first second warms the JIT up
            double median = times[times.Count / 2], worst = times[^1];
            output.WriteLine($"{set}: {world.Ai.Ais.Count()} unarmed AIs, at most {most} hand to hand at once; brains median " +
                             $"{median:0.000} ms, worst {worst:0.000} ms per tick");
            Assert.True(most > 0);
        }
    }

    /// <summary>Times the brains' think: from the end of the Perception phase to the Scripts phase (no scripts run between).</summary>
    private sealed class BrainClock : ILevelSystem
    {
        private readonly System.Diagnostics.Stopwatch _watch = new();

        /// <summary>Each tick's think in milliseconds.</summary>
        public List<double> Ticks { get; } = new();

        public void Register(CommandRegistry commands) { }

        public void Step(LevelPhase phase)
        {
            if (phase == LevelPhase.Perception) _watch.Restart();
            else if (phase == LevelPhase.Scripts) Ticks.Add(_watch.Elapsed.TotalMilliseconds);
        }

        public void Hash(StateHasher hasher) { }
    }

    /// <summary>Level <paramref name="level"/> from <paramref name="savePoint"/> with scripts, every placement spawned on a flat floor, Konoko invincible.</summary>
    private static LevelWorld Busy(LevelData level, int savePoint)
    {
        var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
        var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { AutoDismissModals = true, SavePoint = savePoint });
        world.Start();
        world.Player!.Invincible = true;
        foreach (var p in level.Placements.Where(p => !p.IsPlayer)) world.Characters.Spawn(p.Name, force: true);
        return world;
    }

    /// <summary>Times the Perception phase: added last, it runs at the end of the Timer phase and of the Perception phase.</summary>
    private sealed class PerceptionClock : ILevelSystem
    {
        private readonly System.Diagnostics.Stopwatch _watch = new();

        /// <summary>Each tick's Perception phase in milliseconds.</summary>
        public List<double> Ticks { get; } = new();

        public void Register(CommandRegistry commands) { }

        public void Step(LevelPhase phase)
        {
            if (phase == LevelPhase.Timer) _watch.Restart();
            else if (phase == LevelPhase.Perception) Ticks.Add(_watch.Elapsed.TotalMilliseconds);
        }

        public void Hash(StateHasher hasher) { }
    }

    /// <summary>The level's every placement spawned on a flat floor without scripts; the AIs whose alarm groups have <paramref name="group"/>.</summary>
    private static (LevelWorld World, List<(ScriptCharacter Character, ScriptedBrain Brain)> Group) Alarmed(LevelData level, int group)
    {
        var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
        var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { Scripts = false });
        world.Start();
        foreach (var p in level.Placements.Where(p => !p.IsPlayer)) world.Characters.Spawn(p.Name, force: true);
        return (world, world.Ai.Ais.Where(a => a.Character.Placement!.InAlarmGroup(group)).ToList());
    }

    private void Report(string set, int level, int group, IEnumerable<(ScriptCharacter Character, ScriptedBrain Brain)> ais) =>
        output.WriteLine($"{set} level {level} group {group}: " +
                         string.Join(", ", ais.Select(a => $"{a.Character.Name} {a.Brain.Ai.Alert.Level} {a.Brain.State}")));
}
