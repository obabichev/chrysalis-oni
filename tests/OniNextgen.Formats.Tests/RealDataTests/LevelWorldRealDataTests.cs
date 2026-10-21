using OniNextgen.Formats.Container;
using OniNextgen.Formats.Domain;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>Levels 1 and 2 of both sets in a level world on a flat floor with their scripts (spec §7.5, §7.7).</summary>
public class LevelWorldRealDataTests(ITestOutputHelper output)
{
    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Levels_1_and_2_run_main_and_600_ticks_without_an_interpreter_error()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            var armory = Armory.Load(data);
            foreach (int number in new[] { 1, 2 })
            {
                using var level = LevelDataLoader.Load(data, number, armory);
                var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
                var world = new LevelWorld(level, collision, collision, new LevelWorldOptions { AutoDismissModals = true });   // level 1 opens its training splash
                world.Start();
                for (int i = 0; i < 600; i++) world.Step();
                var log = world.Log;
                output.WriteLine($"{set} level {number}: tasks {world.Scripts.Tasks.Count} errors {log.Errors} " +
                                 $"unknown {log.UnknownCommands.Count} stubs {log.StubsUsed.Count} missing {log.MissingObjects.Count} " +
                                 $"lone {log.LoneNames.Count} modal {world.Modal?.Name}");
                output.WriteLine("  stubs: " + string.Join(", ", log.StubsUsed.Keys.Order(StringComparer.Ordinal)));
                foreach (var d in log.Diagnostics.Where(d => d.Severity == BslSeverity.Error)) output.WriteLine("  " + d);
                Assert.Equal(0, log.Errors);
                Assert.Empty(log.UnknownCommands);
                Assert.Equal(600, world.Tick);
                Assert.Equal(number == 1 ? "char_0" : "konoko", world.NameOf(world.Player!));
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_event_function_named_by_the_level_data_takes_a_name_or_nothing()
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            foreach (int number in data.LevelNumbers)
            {
                using var files = data.OpenLevel(number);
                var name = LevelLoader.ReadName(data, number);
                if (ScriptFolder.Find(data.Folder, name) is not { } scripts) continue;
                var functions = ScriptFolder.Load(scripts).Files.SelectMany(f => f.Functions)
                    .GroupBy(f => f.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
                var objects = LevelObjectLists.Read(files.Level);
                var named = PlacementLoader.Read(files.Level).SelectMany(p => new[] { p.Scripts.Spawn, p.Scripts.Die, p.Scripts.Hurt, p.Scripts.Defeated })
                    .Concat(objects.TriggerVolumes.SelectMany(t => new[] { t.Entry, t.Inside, t.Exit }))
                    .Concat(objects.Doors.SelectMany(d => d.Events).Concat(objects.Consoles.SelectMany(c => c.Events))
                        .Concat(objects.LaserTriggers.SelectMany(t => t.Events))
                        .Where(e => e.Type == ObjectEventType.Script).Select(e => e.Function ?? ""))
                    .Where(f => f.Length > 0).Distinct(StringComparer.Ordinal).ToList();
                var mismatched = named.Where(f => functions.TryGetValue(f, out var fn) && fn.Parameters.Count > 0 && fn.Parameters[0].Type != BslType.String)
                    .ToList();
                var missing = named.Where(f => !functions.ContainsKey(f)).ToList();
                output.WriteLine($"{set} level {number} {name}: {named.Count} event functions, missing [{string.Join(", ", missing)}]");
                Assert.Empty(mismatched);
                // Named by the data, defined nowhere: a missing object when it fires (R-MissingIds).
                if (number is 1 or 2)
                {
                    Assert.Equal(number == 1 ? 114 : 58, named.Count);
                    Assert.Equal(new[] { number == 1 ? "spawn_dummy2" : "hall_thug2_var" }, missing);
                }
            }
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_command_the_scripts_call_is_registered()
    {
        var registry = new CommandRegistry();
        CommandStubs.Register(registry);
        foreach (var (set, folder) in RealData.DataSets())
        {
            var igmd = Path.Combine(folder, "IGMD");
            var lone = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var dir in Directory.GetDirectories(igmd))
            {
                var files = ScriptFolder.Load(dir).Files;
                var functions = files.SelectMany(f => f.Functions).Select(f => f.Name).ToHashSet(StringComparer.Ordinal);
                foreach (var call in files.SelectMany(f => f.Functions).SelectMany(f => Calls(f.Body)))
                {
                    if (functions.Contains(call.Name) || registry.Contains(call.Name)) continue;
                    Assert.True(call.OldStyle && call.Args.Count == 0, $"{set} {call.Pos}: '{call.Name}' is not registered");
                    lone.Add(call.Name);
                }
            }
            output.WriteLine($"{set}: lone names {string.Join(", ", lone)}");
            // R-BslLoneName: argument-less old-style calls of names that are neither functions nor commands (level 1's
            // sound_dialog_play_pause, sleep7 and rating among them); AE adds three in its bundled mods.
            var expected = new[]
            {
                "TerminalTwo1", "cutscene_sync_mark", "dprint_disable_obj_trig_1_active", "outro", "rating", "save_game_2",
                "save_point", "set_objective_5", "sleep7", "sound_dialog_play_pause",
            };
            Assert.Equal(set == "ae" ? expected.Concat(new[] { "cutscene_start", "kerr_console_music_start", "save_point_2" })
                .Order(StringComparer.Ordinal) : expected.Order(StringComparer.Ordinal), lone);
        }
    }

    private static IEnumerable<Call> Calls(Stmt statement) => statement switch
    {
        BlockStmt b => b.Body.SelectMany(Calls),
        VarDecl { Init: { } init } => Calls(init),
        ExprStmt e => Calls(e.Expr),
        SleepStmt s => Calls(s.Ticks),
        ForkStmt f => Calls(f.Call),
        ReturnStmt { Value: { } value } => Calls(value),
        IfStmt i => Calls(i.Condition).Concat(Calls(i.Then)).Concat(i.Else is { } e ? Calls(e) : Array.Empty<Call>()),
        ScheduleStmt s => Calls(s.Call),
        IterateStmt i => Calls(i.Body),
        _ => Array.Empty<Call>(),
    };

    private static IEnumerable<Call> Calls(Expr expression) => expression switch
    {
        Call c => new[] { c }.Concat(c.Args.SelectMany(Calls)),
        Unary u => Calls(u.Operand),
        Binary b => Calls(b.Left).Concat(Calls(b.Right)),
        Assign a => Calls(a.Value),
        _ => Array.Empty<Call>(),
    };
}
