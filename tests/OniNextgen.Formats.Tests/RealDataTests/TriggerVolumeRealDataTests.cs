using System.Numerics;
using OniNextgen.Formats.Container;
using OniNextgen.Formats.Templates;
using OniNextgen.Formats.Tests.Support;
using OniNextgen.Scripting;
using OniNextgen.Simulation;
using Xunit.Abstractions;

namespace OniNextgen.Formats.Tests.RealDataTests;

/// <summary>Trigger volumes and laser triggers of levels 1 and 2, both sets (level-objects.md §4, §7 and the script cross-check).</summary>
public class TriggerVolumeRealDataTests(ITestOutputHelper output)
{
    private static readonly string[] ByName = { "trigvolume_enable", "trigvolume_reset", "trigvolume_setscript", "trigvolume_trigger" };
    private static readonly string[] ById = { "trigvolume_count", "trigvolume_corpse", "trigvolume_kill" };

    private static IEnumerable<(string Set, LevelWorld World)> Worlds(int number)
    {
        foreach (var (set, folder) in RealData.DataSets())
        {
            using var data = GameData.Open(folder);
            using var level = LevelDataLoader.Load(data, number, Armory.Load(data));
            var collision = BoxCollisionWorld.Flat(level.Player!.Placement.Position.Y);
            yield return (set, new LevelWorld(level, collision, collision, new LevelWorldOptions { Scripts = false }));
        }
    }

    /// <summary>The first arguments of the trigger-volume commands in the level's scripts: names and ids.</summary>
    private static (IReadOnlySet<string> Names, IReadOnlySet<int> Ids) Used(LevelWorld world)
    {
        var calls = world.Data.Scripts!.Files.SelectMany(f => f.Functions).SelectMany(f => Calls(f.Body)).ToList();
        string First(Call c) => c.Args[0] switch { Literal l => l.Value.Text, NameRef n => n.Name, _ => "" };
        var names = calls.Where(c => ByName.Contains(c.Name) && c.Args.Count > 0).Select(First).ToHashSet(StringComparer.Ordinal);
        var ids = calls.Where(c => ById.Contains(c.Name) && c.Args.Count > 0).Select(c => CommandContext.ReadInt(First(c))).ToHashSet();
        return (names, ids);
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Every_volume_level_1_names_exists_and_level_2_lacks_two()
    {
        foreach (var (set, world) in Worlds(1))
        {
            var volumes = world.System<TriggerVolumes>();
            var (names, ids) = Used(world);
            Assert.Equal(43, names.Count);
            Assert.All(names, n => Assert.NotNull(volumes.Find(n)));
            Assert.Equal(new[] { 2, 63, 66, 70, 71, 76, 80 }, ids.Order());
            Assert.All(ids, id => Assert.NotNull(volumes.Find(id)));
            Assert.Equal(80, volumes.All.Count);
            output.WriteLine($"{set} level 1: {names.Count} names, ids {string.Join(" ", ids.Order())}");
        }
        foreach (var (set, world) in Worlds(2))
        {
            var volumes = world.System<TriggerVolumes>();
            var (names, _) = Used(world);
            Assert.Equal(new[] { "feb_tober2", "low_thug_1" }, names.Where(n => volumes.Find(n) is null).Order(StringComparer.Ordinal));
            Assert.NotNull(volumes.Find("febtober2"));
            output.WriteLine($"{set} level 2: {names.Count} names");
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Intro_enemies_tv_holds_a_character_standing_at_its_centre()
    {
        foreach (var (_, world) in Worlds(1))
        {
            var volume = world.System<TriggerVolumes>().Find("intro_enemies_tv")!;
            Assert.Equal((4, TriggerVolumeFlags.EntryOnce | TriggerVolumeFlags.PlayerOnly, 0xFFFFFF01u),
                (volume.Id, volume.Flags, volume.Object.TeamMask));
            var centre = Vector3.Transform(new Vector3(0.5f), volume.BoxToWorld);
            Assert.True(Vector3.Distance(new Vector3(-183.77f, 43, -652.69f), centre) < 0.01f, centre.ToString());
            var inside = world.Combat.Spawn(CombatDriver.Konoko, centre with { Y = 0 }, 0, IdleBrain.Instance, Teams.Konoko, floorSearch: null);
            Assert.True(volume.Contains(inside));
            Assert.True(volume.Admits(inside));
            inside.Team = Teams.Syndicate;
            Assert.False(volume.Admits(inside));
        }
    }

    [RealDataFact(RealData.AeVar, RealData.VanillaVar)]
    public void Level_1s_slide_lesson_lasers_sweep_red_beams()
    {
        foreach (var (set, world) in Worlds(1))
        {
            var lasers = world.System<LaserTriggers>().All;
            Assert.Equal(new[] { 1, 2, 3 }, lasers.Select(l => l.Id).Order());
            foreach (var laser in lasers)
            {
                var o = laser.Trigger.Object;
                Assert.Equal(("trigger_long", 0.5f, false, 0xFFFF0000u, 1, 101), (o.ClassName, o.Speed, laser.Active, o.LaserColor,
                    o.EmitterCount, laser.Trigger.Class?.Animation?.FrameCount));   // red, one emitter, a 101-frame sweep
                Assert.True((o.Flags & LaserTriggerFlags.PingPong) != 0);
                Assert.NotNull(laser.Trigger.Class?.Animation);
                output.WriteLine($"{set} laser {laser.Id}: colour {o.LaserColor:X8}, {o.EmitterCount} emitters, start {o.StartPosition}, " +
                                 $"sweep {laser.Trigger.Class!.Animation!.FrameCount} frames, flags {o.Flags}");
            }
            world.Start();
            world.Scripts.Execute("trig_activate 3");
            world.Step();
            var three = lasers.Single(l => l.Id == 3);
            Assert.NotEmpty(three.Beams);
            Assert.All(three.Beams, b => Assert.InRange(Vector3.Distance(b.From, b.To), 1, LaserTriggers.BeamLength));
        }
    }

    internal static IEnumerable<Call> Calls(Stmt statement) => statement switch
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

    internal static IEnumerable<Call> Calls(Expr expression) => expression switch
    {
        Call c => new[] { c }.Concat(c.Args.SelectMany(Calls)),
        Unary u => Calls(u.Operand),
        Binary b => Calls(b.Left).Concat(Calls(b.Right)),
        Assign a => Calls(a.Value),
        _ => Array.Empty<Call>(),
    };
}
